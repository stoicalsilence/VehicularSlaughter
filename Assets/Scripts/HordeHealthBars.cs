using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>One batched world-space mesh for wounded horde enemies. No per-enemy UI objects.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(HordeManager))]
[DefaultExecutionOrder(110)]
public sealed class HordeHealthBars : MonoBehaviour
{
    [Header("Shader")]
    [Tooltip("Assign HordeHealthBars.shader directly. If empty, falls back to Resources/HordeHealthBars.")]
    [SerializeField] private Shader healthBarShader;

    [Header("Visibility")]
    [SerializeField] private PlayerVehicleInteractor viewSource;
    [SerializeField, Min(1f)] private float maximumDistance = 70f;
    [SerializeField, Range(0f, .9f)] private float distanceFadeFraction = .25f;
    [SerializeField, Min(.01f)] private float width = 1.15f;
    [SerializeField, Min(.01f)] private float height = .105f;
    [SerializeField, Min(0f)] private float paddingAboveCollider = .32f;
    [SerializeField, Min(1f)] private float eliteSizeMultiplier = 1.3f;
    [Header("Appearance")]
    [SerializeField] private Color healthColor = new Color(.92f, .70f, .29f, 1f);
    [SerializeField] private Color trailColor = new Color(.93f, .32f, .12f, 1f);
    [SerializeField] private Color trackColor = new Color(.065f, .07f, .06f, .95f);
    [SerializeField] private Color borderColor = new Color(.48f, .45f, .36f, .9f);
    [SerializeField, Range(.02f, .3f)] private float borderFraction = .12f;
    [SerializeField, Min(0f)] private float trailDelay = .22f;
    [SerializeField, Min(.01f)] private float trailDrainPerSecond = .8f;

    private struct Entry
    {
        public HordeEnemy enemy;
        public CapsuleCollider collider;
        public uint generation;
        public float trail;
        public float holdUntil;
    }

    private readonly List<Entry> entries = new List<Entry>(512);
    private readonly Dictionary<HordeEnemy, int> indices = new Dictionary<HordeEnemy, int>(512);
    private readonly List<Vector3> vertices = new List<Vector3>(8192);
    private readonly List<Color32> colors = new List<Color32>(8192);
    private readonly List<int> triangles = new List<int>(12288);
    private HordeManager manager;
    private GameObject renderObject;
    private Mesh mesh;
    private MeshRenderer meshRenderer;
    private Material material;

    /// <summary>Called only for surviving damage recipients, after health is reduced.</summary>
    internal static void NotifyDamage(HordeEnemy enemy, CapsuleCollider collider, float beforeFraction)
    {
        HordeManager horde = HordeManager.Instance;
        if (horde == null || !horde.IsRunning || enemy == null || enemy.IsDead ||
            !enemy.isActiveAndEnabled || enemy.CurrentHealth >= enemy.MaxHealth) return;
        HordeHealthBars bars = horde.GetComponent<HordeHealthBars>();
        if (bars == null) bars = horde.gameObject.AddComponent<HordeHealthBars>();
        if (bars.isActiveAndEnabled && bars.mesh != null)
            bars.Record(enemy, collider, beforeFraction);
    }

    private void Awake()
    {
        manager = GetComponent<HordeManager>();
        if (viewSource == null) viewSource = FindObjectOfType<PlayerVehicleInteractor>();
        Shader shader = healthBarShader != null
            ? healthBarShader
            : Resources.Load<Shader>("HordeHealthBars");
        if (shader == null)
        {
            Debug.LogError("HordeHealthBars: Assign HordeHealthBars.shader in the Inspector, or place it in a Resources folder.", this);
            enabled = false;
            return;
        }
        material = new Material(shader) { name = "Horde health bars (runtime)" };
        mesh = new Mesh { name = "Horde health bars (batched)", indexFormat = IndexFormat.UInt32 };
        mesh.MarkDynamic();
        renderObject = new GameObject("Horde health bars (runtime)", typeof(MeshFilter), typeof(MeshRenderer));
        renderObject.transform.SetParent(transform, false);
        renderObject.layer = 0;
        renderObject.GetComponent<MeshFilter>().sharedMesh = mesh;
        meshRenderer = renderObject.GetComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = material;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        meshRenderer.enabled = false;
    }

    private void Record(HordeEnemy enemy, CapsuleCollider collider, float beforeFraction)
    {
        if (!indices.TryGetValue(enemy, out int index))
        {
            index = entries.Count;
            indices.Add(enemy, index);
            entries.Add(default(Entry));
        }
        Entry entry = entries[index];
        if (entry.enemy != enemy || entry.generation != enemy.SpawnGeneration)
        {
            entry = new Entry
            {
                enemy = enemy,
                collider = collider,
                generation = enemy.SpawnGeneration,
                trail = Mathf.Clamp01(beforeFraction)
            };
        }
        entry.trail = Mathf.Max(entry.trail, Mathf.Clamp01(beforeFraction));
        entry.holdUntil = Time.time + trailDelay;
        entries[index] = entry;
    }

    private void RemoveAt(int index)
    {
        int last = entries.Count - 1;
        HordeEnemy removed = entries[index].enemy;
        if (!object.ReferenceEquals(removed, null)) indices.Remove(removed);
        if (index != last)
        {
            Entry moved = entries[last];
            entries[index] = moved;
            indices[moved.enemy] = index;
        }
        entries.RemoveAt(last);
    }

    private void LateUpdate()
    {
        if (mesh == null) return;
        if (manager == null || !manager.IsRunning)
        {
            ClearEntries();
            return;
        }
        if (entries.Count == 0) { meshRenderer.enabled = false; return; }
        Camera cam = viewSource != null ? viewSource.ActiveViewCamera : Camera.main;
        bool canRender = cam != null && cam.isActiveAndEnabled;
        vertices.Clear(); colors.Clear(); triangles.Clear();
        float far = Mathf.Max(1f, maximumDistance);
        float farSqr = far * far;
        float fadeStart = far * (1f - distanceFadeFraction);
        Vector3 cameraPosition = canRender ? cam.transform.position : Vector3.zero;
        Vector3 right = canRender ? cam.transform.right : Vector3.right;
        Vector3 up = canRender ? cam.transform.up : Vector3.up;
        Matrix4x4 toLocal = renderObject.transform.worldToLocalMatrix;
        float now = Time.time;
        float dt = Time.deltaTime;
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            Entry entry = entries[i];
            HordeEnemy enemy = entry.enemy;
            if (enemy == null || enemy.IsDead || !enemy.isActiveAndEnabled ||
                enemy.SpawnGeneration != entry.generation || enemy.CurrentHealth >= enemy.MaxHealth)
            {
                RemoveAt(i);
                continue;
            }
            float hp = Mathf.Clamp01(enemy.CurrentHealth / enemy.MaxHealth);
            if (now >= entry.holdUntil)
                entry.trail = Mathf.MoveTowards(entry.trail, hp, trailDrainPerSecond * dt);
            entry.trail = Mathf.Max(entry.trail, hp);
            entries[i] = entry;
            if (!canRender) continue;
            Vector3 position = enemy.transform.position + Vector3.up * (2f + paddingAboveCollider);
            if (entry.collider != null && entry.collider.enabled)
            {
                Bounds bounds = entry.collider.bounds;
                position = new Vector3(bounds.center.x, bounds.max.y + paddingAboveCollider, bounds.center.z);
            }
            float distanceSqr = (position - cameraPosition).sqrMagnitude;
            if (distanceSqr >= farSqr) continue;
            Vector3 viewport = cam.WorldToViewportPoint(position);
            if (viewport.z <= cam.nearClipPlane || viewport.x < -.05f || viewport.x > 1.05f ||
                viewport.y < -.05f || viewport.y > 1.05f) continue;
            float alpha = distanceFadeFraction > 0f
                ? 1f - Mathf.InverseLerp(fadeStart, far, Mathf.Sqrt(distanceSqr)) : 1f;
            float size = enemy.IsElite ? eliteSizeMultiplier : 1f;
            float w = width * size, h = height * size;
            float inset = Mathf.Min(w * .25f, h * borderFraction);
            // All four quads lie in the same billboard plane, in back-to-front order.
            AddQuad(toLocal, position, right, up, -w * .5f, w * .5f, -h * .5f, h * .5f, borderColor, alpha);
            float left = -w * .5f + inset, innerW = w - 2f * inset;
            float bottom = -h * .5f + inset, top = h * .5f - inset;
            AddQuad(toLocal, position, right, up, left, left + innerW, bottom, top, trackColor, alpha);
            AddQuad(toLocal, position, right, up, left, left + innerW * entry.trail, bottom, top, trailColor, alpha);
            AddQuad(toLocal, position, right, up, left, left + innerW * hp, bottom, top, healthColor, alpha);
        }
        meshRenderer.enabled = vertices.Count > 0;
        if (!meshRenderer.enabled) return;
        mesh.Clear(false);
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0, true);
    }

    private void AddQuad(Matrix4x4 toLocal, Vector3 center, Vector3 right, Vector3 up,
        float left, float rightEdge, float bottom, float top, Color color, float alpha)
    {
        if (rightEdge <= left || top <= bottom) return;
        int start = vertices.Count;
        vertices.Add(toLocal.MultiplyPoint3x4(center + right * left + up * bottom));
        vertices.Add(toLocal.MultiplyPoint3x4(center + right * left + up * top));
        vertices.Add(toLocal.MultiplyPoint3x4(center + right * rightEdge + up * top));
        vertices.Add(toLocal.MultiplyPoint3x4(center + right * rightEdge + up * bottom));
        color.a *= alpha;
        Color32 c = color;
        colors.Add(c); colors.Add(c); colors.Add(c); colors.Add(c);
        triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
        triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
    }

    private void ClearEntries()
    {
        entries.Clear(); indices.Clear();
        if (meshRenderer != null) meshRenderer.enabled = false;
    }

    private void OnDisable() { ClearEntries(); }
    private void OnDestroy()
    {
        if (renderObject != null) Destroy(renderObject);
        if (mesh != null) Destroy(mesh);
        if (material != null) Destroy(material);
    }
}
