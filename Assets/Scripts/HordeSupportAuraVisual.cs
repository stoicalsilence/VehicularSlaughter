using UnityEngine;
using UnityEngine.Rendering;

/// <summary>One mesh, one material instance per banner; no colliders or particle prefabs.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class HordeSupportAuraVisual : MonoBehaviour
{
    private const int Segments = 48;
    private const int GroundRows = 3;
    private const int Rows = 5; // ground inner/middle/edge, curtain base/top
    private const int Stride = Segments + 1;
    private readonly Vector3[] vertices = new Vector3[Rows * Stride];
    private readonly Vector2[] uv = new Vector2[Rows * Stride];
    private readonly Vector2[] uv2 = new Vector2[Rows * Stride];
    private readonly Vector2[] directions = new Vector2[Stride];
    private Transform owner;
    private Mesh mesh;
    private Material material;
    private float anchorY;
    private float phase;
    private CapsuleCollider ownerCollider;
    private static readonly int ColorId = Shader.PropertyToID("_AuraColor");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int PhaseId = Shader.PropertyToID("_Phase");

    internal void Initialize(Transform banner, Material source, Shader shader)
    {
        owner = banner;
        ownerCollider = owner.GetComponent<CapsuleCollider>();
        anchorY = owner.position.y;
        phase = Random.Range(0f, 20f);
        material = source != null ? new Material(source) : new Material(shader);
        material.name = "Support Aura (runtime)";
        material.SetFloat(PhaseId, phase);
        MeshRenderer renderer = GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        mesh = new Mesh { name = "Support Aura Ring and Curtain" };
        mesh.MarkDynamic();
        GetComponent<MeshFilter>().sharedMesh = mesh;
        for (int i = 0; i <= Segments; i++)
        {
            float angle = i == Segments ? 0f : i * Mathf.PI * 2f / Segments;
            directions[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            for (int row = 0; row < Rows; row++)
            {
                int index = row * Stride + i;
                uv[index] = new Vector2(i / (float)Segments, row < GroundRows ? row * 0.5f : row - 3f);
                uv2[index] = new Vector2(row < GroundRows ? 0f : 1f, 0f);
            }
        }
        // Separate the vertical curtain from the ground strips so shader modes
        // do not interpolate between them across a triangle.
        int[] triangles = new int[Segments * 3 * 6];
        int t = 0;
        for (int row = 0; row < Rows - 1; row++)
        {
            if (row == 2) continue;
            for (int i = 0; i < Segments; i++)
            {
                int a = row * Stride + i, b = a + 1, c = a + Stride, d = c + 1;
                triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
            }
        }
        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.uv2 = uv2;
        mesh.triangles = triangles;
    }

    internal void Rebuild(float radius, float width, float height, float clearance,
        Color color, float intensity, LayerMask groundLayers)
    {
        if (owner == null || mesh == null) return;
        Vector3 center = owner.position;
        float fallback = ownerCollider != null ? ownerCollider.bounds.min.y : center.y - 0.8f;
        anchorY = GroundY(center.x, center.z, center.y, fallback, groundLayers);
        float inner = Mathf.Max(0.05f, radius - Mathf.Min(width, radius * 0.65f));
        float middle = (inner + radius) * 0.5f;
        // Sample both edges. Interpolate the middle strip. 96 terrain-only
        // raycasts per refresh per banner, no physics queries per recipient.
        for (int i = 0; i < Segments; i++)
        {
            Vector2 dir = directions[i];
            float innerY = GroundY(center.x + dir.x * inner, center.z + dir.y * inner,
                center.y, anchorY, groundLayers) - anchorY + clearance;
            float outerY = GroundY(center.x + dir.x * radius, center.z + dir.y * radius,
                center.y, anchorY, groundLayers) - anchorY + clearance;
            vertices[i] = Point(dir, inner, innerY);
            vertices[Stride + i] = Point(dir, middle, (innerY + outerY) * 0.5f);
            vertices[2 * Stride + i] = Point(dir, radius, outerY);
            vertices[3 * Stride + i] = Point(dir, radius, outerY);
            vertices[4 * Stride + i] = Point(dir, radius, outerY + height);
        }
        for (int row = 0; row < Rows; row++) vertices[row * Stride + Segments] = vertices[row * Stride];
        mesh.vertices = vertices;
        mesh.RecalculateBounds();
        material.SetColor(ColorId, color);
        material.SetFloat(IntensityId, Mathf.Max(0f, intensity));
        AlignToWorld();
    }

    private static Vector3 Point(Vector2 direction, float radius, float y)
    {
        return new Vector3(direction.x * radius, y, direction.y * radius);
    }

    private static float GroundY(float x, float z, float referenceY, float fallback, LayerMask layers)
    {
        if (layers.value != 0 && Physics.Raycast(new Vector3(x, referenceY + 12f, z),
            Vector3.down, out RaycastHit hit, 42f, layers, QueryTriggerInteraction.Ignore))
            return hit.point.y;
        return fallback;
    }

    // Only the few active aura renderers need this cheap render-frame transform
    // correction. Gameplay and mesh refresh stay in the central manager.
    private void LateUpdate() { AlignToWorld(); }

    private void AlignToWorld()
    {
        if (owner == null) return;
        Vector3 p = owner.position;
        transform.SetPositionAndRotation(new Vector3(p.x, anchorY, p.z), Quaternion.identity);
        Vector3 scale = owner.lossyScale;
        transform.localScale = new Vector3(1f / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
            1f / Mathf.Max(0.0001f, Mathf.Abs(scale.y)), 1f / Mathf.Max(0.0001f, Mathf.Abs(scale.z)));
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
        if (material != null) Destroy(material);
    }
}
