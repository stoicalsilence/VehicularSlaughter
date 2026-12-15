using System.Collections.Generic;
using UnityEngine;

// Share one render per preview prefab for the lifetime of the scene.
internal sealed class ItemPortraits : MonoBehaviour
{
    private static ItemPortraits instance;
    private readonly Dictionary<GameObject, RenderTexture> portraits = new Dictionary<GameObject, RenderTexture>();
    private const int Layer = 29;
    private Camera studio;
    private Transform turntable;
    private RenderTexture liveTexture;
    private float rotationSpeed;

    internal static Texture StartReveal(GameObject prefab, float speed)
    {
        StopReveal();
        if (prefab == null) return null;
        if (instance == null)
            instance = new GameObject("Item portraits").AddComponent<ItemPortraits>();
        instance.rotationSpeed = speed;
        instance.liveTexture = instance.Render(prefab, true);
        return instance.liveTexture;
    }

    internal static void StopReveal()
    {
        if (instance == null || instance.turntable == null) return;
        instance.turntable.gameObject.SetActive(false);
        Destroy(instance.turntable.gameObject);
        instance.turntable = null;
        instance.studio.targetTexture = null;
        Destroy(instance.liveTexture);
        instance.liveTexture = null;
    }

    private void LateUpdate()
    {
        if (turntable == null || rotationSpeed == 0f) return;
        turntable.Rotate(Vector3.up, rotationSpeed * Time.unscaledDeltaTime, Space.Self);
        studio.Render();
    }

    internal static Texture Get(GameObject prefab)
    {
        if (prefab == null) return null;
        if (instance == null)
            instance = new GameObject("Item portraits").AddComponent<ItemPortraits>();
        if (!instance.portraits.TryGetValue(prefab, out var portrait) || (portrait != null && !portrait.IsCreated()))
        {
            if (portrait != null) Destroy(portrait);
            portrait = instance.Render(prefab);
            instance.portraits[prefab] = portrait;
        }
        return portrait;
    }

    private void Awake()
    {
        transform.position = Vector3.up * 8000;
        studio = gameObject.AddComponent<Camera>();
        studio.enabled = false;
        studio.orthographic = true;
        studio.clearFlags = CameraClearFlags.SolidColor;
        studio.backgroundColor = Color.clear;
        studio.cullingMask = 1 << Layer;
        studio.allowHDR = false;
        studio.useOcclusionCulling = false;
        studio.nearClipPlane = .01f;
        studio.farClipPlane = 6f;
        studio.aspect = 1f;
        var light = gameObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.cullingMask = studio.cullingMask;
        light.range = 6;
        light.intensity = 4;
    }

    private RenderTexture Render(GameObject prefab, bool animated = false)
    {
        // Copy only mesh data. A preview prefab can contain scripts, particles and audio.
        var model = new GameObject("Preview meshes").transform;
        GameObject staging = null;
        try
        {
            // ProBuilder prefabs can store geometry without a serialized MeshFilter mesh.
            if (prefab.GetComponentInChildren<UnityEngine.ProBuilder.ProBuilderMesh>(true) != null)
            {
                staging = new GameObject("ProBuilder source");
                staging.SetActive(false);
                prefab = Instantiate(prefab, staging.transform, false);
                foreach (var mesh in prefab.GetComponentsInChildren<UnityEngine.ProBuilder.ProBuilderMesh>(true))
                {
                    mesh.ToMesh();
                    mesh.Refresh();
                }
            }
            bool found = false;
            var view = Quaternion.Inverse(Quaternion.LookRotation(new Vector3(1f, -.65f, 1.7f)));
            model.rotation = animated ? Quaternion.identity : view;
            Bounds bounds = default;
            foreach (var source in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                var filter = source.GetComponent<MeshFilter>();
                if (!source.enabled || filter == null || filter.sharedMesh == null) continue;
                var part = new GameObject(source.name) { layer = Layer };
                part.transform.SetParent(model, false);
                part.transform.localPosition = source.transform.position - prefab.transform.position;
                part.transform.localRotation = source.transform.rotation;
                part.transform.localScale = source.transform.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = source.sharedMaterials;
                // Mesh bounds are available even before Unity updates inactive prefab renderers.
                var local = filter.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = new Vector3((corner & 1) == 0 ? local.min.x : local.max.x,
                        (corner & 2) == 0 ? local.min.y : local.max.y,
                        (corner & 4) == 0 ? local.min.z : local.max.z);
                    var world = part.transform.TransformPoint(point);
                    if (found) bounds.Encapsulate(world);
                    else bounds = new Bounds(world, Vector3.zero);
                    found = true;
                }
            }
            if (!found || bounds.size.sqrMagnitude < 1e-12f) return null;
            float scale = 1f / bounds.size.magnitude;
            model.localScale = Vector3.one * scale;
            model.position = transform.position + Vector3.forward * 2 - bounds.center * scale;
            studio.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y) * scale * 1.04f;
            if (animated)
            {
                // A fixed bounding sphere keeps the model centered through a full revolution.
                turntable = new GameObject("Item turntable").transform;
                turntable.SetParent(transform, false);
                turntable.localPosition = Vector3.forward * 2;
                model.SetParent(turntable, true);
                turntable.localRotation = view;
                studio.orthographicSize = .52f;
                if (staging != null) staging.transform.SetParent(turntable, false);
            }
            int size = animated ? 512 : 256;
            var portrait = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { name = prefab.name };
            studio.targetTexture = portrait;
            studio.Render();
            return portrait;
        }
        finally
        {
            if (model.parent == null)
            {
                if (staging != null) Destroy(staging);
                studio.targetTexture = null;
                model.gameObject.SetActive(false);
                Destroy(model.gameObject);
            }
        }
    }

    private void OnDestroy()
    {
        if (liveTexture != null) Destroy(liveTexture);
        foreach (var texture in portraits.Values)
            if (texture != null) Destroy(texture);
        portraits.Clear();
    }
}
