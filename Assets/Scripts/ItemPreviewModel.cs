using System.Collections.Generic;
using UnityEngine;

// Use the actual prefab hierarchy in both menus. Only the preview instance gets studio materials.
internal sealed class ItemPreviewModel : MonoBehaviour
{
    private readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();
    private static Shader studio;

    internal static GameObject Create(GameObject prefab, Transform parent, int layer)
    {
        var model = Instantiate(prefab, parent, false);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (var light in model.GetComponentsInChildren<Light>(true)) light.enabled = false;
        if (studio == null) studio = Resources.Load<Shader>("ItemStudio");
        if (studio != null) model.AddComponent<ItemPreviewModel>().LightMeshes();
        return model;
    }

    private void LightMeshes()
    {
        // The decoy uses the actual car prefab. Its black rubber and body panels
        // rely on reflections that are absent from our diffuse-only studio.
        bool vehicle = GetComponentInChildren<WheelCollider>(true) != null;
        foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
        {
            var slots = renderer.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                var source = slots[i];
                if (source == null || source.shader.name != "Standard" || source.renderQueue >= 3000) continue;
                if (!copies.TryGetValue(source, out var copy))
                {
                    copy = new Material(studio) { mainTexture = source.mainTexture,
                        mainTextureScale = source.mainTextureScale, mainTextureOffset = source.mainTextureOffset,
                        color = source.color };
                    if (source.IsKeywordEnabled("_EMISSION"))
                        copy.SetColor("_EmissionColor", source.GetColor("_EmissionColor"));
                    else if (vehicle)
                        copy.SetFloat("_Finish", source.IsKeywordEnabled("_METALLICGLOSSMAP") ? 1f : .36f);
                    if (source.IsKeywordEnabled("_ALPHATEST_ON"))
                        copy.SetFloat("_Cutoff", source.GetFloat("_Cutoff"));
                    copies.Add(source, copy);
                }
                slots[i] = copy;
            }
            renderer.sharedMaterials = slots;
        }
    }

    internal static bool BoundsOf(GameObject model, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (var r in model.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            Bounds b = r.bounds;
            if (!Finite(b.center.sqrMagnitude) || !Finite(b.extents.sqrMagnitude)) continue;
            if (!found) bounds = b;
            else bounds.Encapsulate(b);
            found = true;
        }
        return found && bounds.size.sqrMagnitude > 1e-12f;
    }

    private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

    private void OnDestroy()
    {
        foreach (var material in copies.Values) Destroy(material);
    }
}
