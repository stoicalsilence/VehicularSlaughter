using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Bounded, terrain-conforming scorch decals in one dynamic mesh per source.
/// No colliders, projector, per-mark GameObjects, or terrain texture edits.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class SolarScorchMarks : MonoBehaviour
{
    private const int Grid = 7;
    private const int VerticesPerMark = Grid * Grid;
    private const int IndicesPerMark = (Grid - 1) * (Grid - 1) * 6;
    private sealed class Stamp
    {
        public readonly Vector3[] points = new Vector3[VerticesPerMark];
        public Vector3 center;
        public float expires, fade, opacity;
        public bool active;
        public TerrainCollider terrain;
    }
    private Stamp[] stamps;
    private List<Vector3> vertices;
    private List<Vector2> uv;
    private List<Color32> colors;
    private List<int> indices;
    private HordeManager horde;
    private PlayerHealth player;
    private Mesh mesh;
    private MeshRenderer meshRenderer;
    private Material material;
    private bool released, dirty;
    private float nextRefresh;
    private int cursor;

    public void Initialize(HordeManager manager, PlayerHealth target, Shader shader, int capacity)
    {
        horde = manager; player = target;
        capacity = Mathf.Clamp(capacity, 8, 256);
        stamps = new Stamp[capacity];
        for (int i = 0; i < capacity; i++) stamps[i] = new Stamp();
        vertices = new List<Vector3>(capacity * VerticesPerMark);
        uv = new List<Vector2>(capacity * VerticesPerMark);
        colors = new List<Color32>(capacity * VerticesPerMark);
        indices = new List<int>(capacity * IndicesPerMark);
        mesh = new Mesh { name = "Solar scorch decals" };
        mesh.MarkDynamic();
        GetComponent<MeshFilter>().sharedMesh = mesh;
        material = new Material(shader) { name = "Solar scorch runtime material" };
        meshRenderer = GetComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = material;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        meshRenderer.enabled = false;
    }

    public void TryStamp(TerrainCollider terrain, Vector3 hit, float radius, float opacity,
        float spacing, float lifetime, float fadeSeconds)
    {
        if (stamps == null || released || terrain == null || terrain.terrainData == null) return;
        float now = Time.time;
        float spacingSquared = Mathf.Max(.1f, spacing) * Mathf.Max(.1f, spacing);
        int free = -1;
        for (int i = 0; i < stamps.Length; i++)
        {
            Stamp s = stamps[i];
            if (!s.active || s.expires <= now || s.terrain == null)
            { if (free < 0) free = i; continue; }
            if (s.terrain != terrain) continue;
            Vector3 offset = s.center - hit; offset.y = 0f;
            // Avoid repeatedly painting a stationary endpoint darker and darker.
            if (offset.sqrMagnitude < spacingSquared) return;
        }
        TerrainData data = terrain.terrainData;
        Vector3 origin = terrain.transform.position;
        Vector3 size = data.size;
        radius = Mathf.Clamp(radius, .25f, 4f);
        if (size.x <= 0f || size.z <= 0f) return;
        // A rotated square must fit completely on this terrain tile.
        float margin = radius * 1.415f;
        Vector3 local = hit - origin;
        if (local.x < margin || local.z < margin || local.x > size.x - margin || local.z > size.z - margin) return;
        int slot = free >= 0 ? free : cursor;
        cursor = (slot + 1) % stamps.Length;
        Stamp stamp = stamps[slot];
        // Local deterministic variation avoids changing the horde's gameplay RNG.
        float angle = (slot * 2.39996323f + hit.x * .71f + hit.z * .37f) % (Mathf.PI * 2f);
        float sin = Mathf.Sin(angle), cos = Mathf.Cos(angle);
        for (int z = 0; z < Grid; z++)
        for (int x = 0; x < Grid; x++)
        {
            float dx = (x / (float)(Grid - 1) * 2f - 1f) * radius;
            float dz = (z / (float)(Grid - 1) * 2f - 1f) * radius;
            float wx = hit.x + dx * cos - dz * sin;
            float wz = hit.z + dx * sin + dz * cos;
            float u = (wx - origin.x) / size.x, v = (wz - origin.z) / size.z;
            float y = origin.y + data.GetInterpolatedHeight(u, v) + .045f;
            stamp.points[z * Grid + x] = new Vector3(wx, y, wz);
        }
        stamp.center = hit;
        stamp.terrain = terrain;
        stamp.opacity = Mathf.Clamp01(opacity);
        stamp.expires = now + Mathf.Max(1f, lifetime);
        stamp.fade = Mathf.Clamp(fadeSeconds, 0f, Mathf.Max(1f, lifetime));
        stamp.active = true;
        dirty = true;
    }

    public void ReleaseSource() { released = true; }

    private void LateUpdate()
    {
        if (stamps == null) return;
        if (horde == null || !horde.IsRunning || player == null || player.CurrentHealth <= 0f)
        { Destroy(gameObject); return; }
        float now = Time.time;
        if (now < nextRefresh && !dirty) return;
        nextRefresh = now + .1f;
        bool fading = false;
        int count = 0;
        for (int i = 0; i < stamps.Length; i++)
        {
            Stamp s = stamps[i];
            if (!s.active) continue;
            if (s.terrain == null || !s.terrain.enabled || !s.terrain.gameObject.activeInHierarchy || s.expires <= now)
            { s.active = false; dirty = true; continue; }
            count++;
            if (s.fade > 0f && s.expires - now < s.fade) fading = true;
        }
        if (released && count == 0) { Destroy(gameObject); return; }
        if (!dirty && !fading) return;
        dirty = false;
        vertices.Clear(); uv.Clear(); colors.Clear(); indices.Clear();
        for (int i = 0; i < stamps.Length; i++)
        {
            Stamp s = stamps[i];
            if (!s.active) continue;
            float alpha = s.opacity * (s.fade > 0f ? Mathf.Clamp01((s.expires - now) / s.fade) : 1f);
            Color32 tint = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            int start = vertices.Count;
            for (int z = 0; z < Grid; z++)
            for (int x = 0; x < Grid; x++)
            {
                vertices.Add(s.points[z * Grid + x]);
                uv.Add(new Vector2(x / (float)(Grid - 1), z / (float)(Grid - 1)));
                colors.Add(tint);
            }
            for (int z = 0; z < Grid - 1; z++)
            for (int x = 0; x < Grid - 1; x++)
            {
                int a = start + z * Grid + x, b = a + 1, c = a + Grid, d = c + 1;
                indices.Add(a); indices.Add(c); indices.Add(b);
                indices.Add(b); indices.Add(c); indices.Add(d);
            }
        }
        mesh.Clear(false);
        if (vertices.Count > 0)
        {
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0, true);
        }
        meshRenderer.enabled = vertices.Count > 0;
    }
    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
        if (material != null) Destroy(material);
    }
}
