using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// One camera and one texture for the visible build rows, or one full-size unlock.
internal sealed class ItemPortraits : MonoBehaviour
{
    private sealed class Row
    {
        public GameObject prefab;
        public RawImage image;
        public Transform pivot;
        public bool prepared;
    }

    private static ItemPortraits instance;
    private static readonly Quaternion View = Quaternion.Inverse(Quaternion.LookRotation(new Vector3(1f, -.65f, 1.7f)));
    private readonly List<Row> rows = new List<Row>();
    private const int Layer = 29;
    private const int Columns = 4;
    private const float Cell = 1.06f;
    private RectTransform viewport;
    private Camera studio;
    private RenderTexture texture;
    private Transform turntable;
    private float rotationSpeed, angle, nextFrame;

    internal static Texture StartReveal(GameObject prefab, float speed)
    {
        StopReveal();
        if (prefab == null) return null;
        instance = new GameObject("Item portraits").AddComponent<ItemPortraits>();
        instance.Initialize(1);
        instance.rotationSpeed = speed;
        instance.turntable = instance.CreateModel(prefab);
        if (instance.turntable == null)
        {
            StopReveal();
            return null;
        }
        instance.studio.Render();
        return instance.texture;
    }

    internal static void StopReveal()
    {
        if (instance == null) return;
        instance.gameObject.SetActive(false);
        Destroy(instance.gameObject);
        instance = null;
    }

    internal static void Bind(RectTransform viewport, RawImage image, GameObject prefab, float speed)
    {
        if (instance == null || instance.viewport != viewport)
        {
            StopReveal();
            instance = new GameObject("Build portraits").AddComponent<ItemPortraits>();
            instance.viewport = viewport;
            instance.Initialize(Columns);
            instance.rotationSpeed = speed;
        }
        image.enabled = false;
        image.texture = instance.texture;
        instance.rows.Add(new Row { prefab = prefab, image = image });
    }

    private void LateUpdate()
    {
        angle = Mathf.Repeat(angle + rotationSpeed * Time.unscaledDeltaTime, 360f);
        var rotation = View * Quaternion.AngleAxis(angle, Vector3.up);
        if (turntable != null)
        {
            if (rotationSpeed == 0f) return;
            turntable.localRotation = rotation;
            studio.Render();
            return;
        }
        if (viewport == null || !viewport.gameObject.activeInHierarchy)
        {
            StopReveal();
            return;
        }
        // Six visible rows at most, with two items per row. Repack on scroll.
        int slot = 0;
        bool changed = false;
        foreach (var row in rows)
        {
            var rect = row.image.rectTransform;
            float top = viewport.InverseTransformPoint(rect.position).y;
            bool visible = top > viewport.rect.yMin && top - rect.rect.height < viewport.rect.yMax;
            if (visible && !row.prepared)
            {
                row.prepared = true;
                row.pivot = CreateModel(row.prefab);
            }
            if (row.pivot == null) continue;
            row.image.enabled = visible;
            if (row.pivot.gameObject.activeSelf != visible)
            {
                row.pivot.gameObject.SetActive(visible);
                changed = true;
            }
            if (!visible) continue;
            int x = slot % Columns, y = slot / Columns;
            float step = 1f / Columns;
            var uv = new Rect(x * step, y * step, step, step);
            if (row.image.uvRect != uv)
            {
                row.image.uvRect = uv;
                changed = true;
            }
            row.pivot.localPosition = new Vector3((x - 1.5f) * Cell, (y - 1.5f) * Cell, 2f);
            row.pivot.localRotation = rotation;
            slot++;
        }
        if (slot > 0 && (changed || (rotationSpeed != 0f && Time.unscaledTime >= nextFrame)))
        {
            studio.Render();
            nextFrame = Time.unscaledTime + 1f / 30f;
        }
    }

    private void Initialize(int columns)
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
        light.intensity = 4f;
        if (columns > 1)
        {
            light.type = LightType.Directional;
            light.intensity = 1.1f;
        }
        studio.orthographicSize = Cell * columns * .5f;
        texture = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32) { name = gameObject.name };
        studio.targetTexture = texture;
    }

    private Transform CreateModel(GameObject prefab)
    {
        var pivot = new GameObject("Item turntable").transform;
        pivot.SetParent(transform, false);
        pivot.localPosition = Vector3.forward * 2;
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
            model.SetParent(pivot, false);
            model.localScale = Vector3.one * scale;
            model.localPosition = -bounds.center * scale;
            pivot.localRotation = View;
            if (staging != null) staging.transform.SetParent(pivot, false);
            return pivot;
        }
        finally
        {
            if (model.parent == null)
            {
                if (staging != null) Destroy(staging);
                model.gameObject.SetActive(false);
                Destroy(model.gameObject);
                Destroy(pivot.gameObject);
            }
        }
    }

    private void OnDestroy()
    {
        if (studio != null) studio.targetTexture = null;
        if (texture != null) Destroy(texture);
    }
}
