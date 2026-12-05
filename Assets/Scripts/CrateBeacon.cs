using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Lightweight, camera-facing loot marker shared by both crate prefabs.</summary>
[DisallowMultipleComponent]
public sealed class CrateBeacon : MonoBehaviour
{
    [SerializeField] private GameObject legacyBeam;
    [SerializeField] private Material beaconMaterial;
    [SerializeField] private Color tint = new Color(1f, 0.68f, 0.3f, 0.7f);
    [SerializeField, Min(1f)] private float height = 13f;
    [SerializeField, Min(0.1f)] private float width = 1.15f;

    private static readonly int TintId = Shader.PropertyToID("_Tint");
    private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
    private static readonly int PhaseId = Shader.PropertyToID("_Phase");
    private static Mesh shaftMesh;

    private Camera targetCamera;
    private Transform shaft;
    private MeshRenderer shaftRenderer;
    private MaterialPropertyBlock shaftProperties;

    private void Awake()
    {
        if (beaconMaterial == null)
            return;

        if (legacyBeam != null)
            legacyBeam.SetActive(false);

        if (shaftMesh == null) shaftMesh = MakeQuad();

        shaft = MakeRenderer("Beacon Shaft", shaftMesh, out shaftRenderer);
        shaft.localPosition = Vector3.up * 0.25f;
        shaft.localScale = new Vector3(width, height, 1f);

        shaftProperties = new MaterialPropertyBlock();
        shaftProperties.SetColor(TintId, tint);
        float phase = Mathf.Repeat(GetInstanceID() * 0.618f, Mathf.PI * 2f);
        shaftProperties.SetFloat(PhaseId, phase);
    }

    private void LateUpdate()
    {
        if (shaft == null) return;

        if (targetCamera == null || !targetCamera.isActiveAndEnabled)
            targetCamera = Camera.main;
        if (targetCamera == null) return;

        Vector3 toCamera = targetCamera.transform.position - transform.position;
        toCamera.y = 0f;
        float distance = toCamera.magnitude;
        if (distance > 0.001f)
            shaft.rotation = Quaternion.LookRotation(toCamera / distance, Vector3.up);

        // The beam leads the player to a crate, then gives way to the crate itself.
        float nearFade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 14f, distance));
        float farFade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(45f, 180f, distance));
        shaft.localScale = new Vector3(width * Mathf.Lerp(1f, 0.7f, farFade), height, 1f);
        shaftProperties.SetFloat(OpacityId, nearFade * Mathf.Lerp(1f, 0.55f, farFade));
        shaftRenderer.SetPropertyBlock(shaftProperties);
    }

    private Transform MakeRenderer(string objectName, Mesh mesh, out MeshRenderer meshRenderer)
    {
        GameObject child = new GameObject(objectName, typeof(MeshFilter), typeof(MeshRenderer));
        child.transform.SetParent(transform, false);
        child.GetComponent<MeshFilter>().sharedMesh = mesh;
        meshRenderer = child.GetComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = beaconMaterial;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return child.transform;
    }

    private static Mesh MakeQuad()
    {
        Mesh mesh = new Mesh { name = "Crate Shaft Quad", hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = new[]
        {
            new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f),
            new Vector3(-0.5f, 1f, 0f), new Vector3(0.5f, 1f, 0f)
        };
        mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
        mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
        mesh.RecalculateBounds();
        return mesh;
    }
}
