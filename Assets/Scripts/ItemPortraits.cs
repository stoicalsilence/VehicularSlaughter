using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Shared studio for build rows, unlocks and item offers.
internal sealed class ItemPortraits : MonoBehaviour
{
    private sealed class Row
    {
        public GameObject prefab;
        public RawImage image;
        public Transform pivot;
        public PrinterTile tile;
        public bool prepared;
    }

    private static ItemPortraits instance;
    private static readonly Quaternion RevealView = Quaternion.Euler(-20.397f, 0, 0);
    private static readonly Quaternion View = Quaternion.Inverse(Quaternion.LookRotation(new Vector3(1f, -.65f, 1.7f)));
    private readonly List<Row> rows = new List<Row>();
    private const int Layer = 29;
    private int columns;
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

    internal static ItemPortraits StartGrid(RectTransform viewport, int capacity, float speed)
    {
        int side = Mathf.Max(2, Mathf.CeilToInt(Mathf.Sqrt(capacity)));
        return StartAtlas("Printer portraits", viewport, speed, side, side * 144);
    }

    private static ItemPortraits StartAtlas(string name, RectTransform viewport, float speed, int side, int resolution)
    {
        StopReveal();
        instance = new GameObject(name).AddComponent<ItemPortraits>();
        instance.viewport = viewport;
        instance.rotationSpeed = speed;
        instance.Initialize(side, resolution);
        return instance;
    }

    internal static ItemPortraits StartOffers(RectTransform viewport, float speed) =>
        StartAtlas("Requisition portraits", viewport, speed, 2, 640);

    internal void BindOffer(RawImage image, ItemDefinition item) => AddRow(image, item.previewPrefab, null);
    internal void BindTile(PrinterTile tile) => AddRow(tile.artwork, tile.Item.previewPrefab, tile);

    internal static void Bind(RectTransform viewport, RawImage image, GameObject prefab, float speed)
    {
        if (instance == null || instance.viewport != viewport)
            StartAtlas("Build portraits", viewport, speed, 4, 512);
        instance.AddRow(image, prefab, null);
    }

    private void AddRow(RawImage image, GameObject prefab, PrinterTile tile)
    {
        image.enabled = false;
        image.texture = texture;
        rows.Add(new Row { prefab = prefab, image = image, tile = tile });
    }

    private void LateUpdate()
    {
        angle = Mathf.Repeat(angle + rotationSpeed * Time.unscaledDeltaTime, 360f);
        var rotation = View * Quaternion.AngleAxis(angle, Vector3.up);
        if (turntable != null)
        {
            if (rotationSpeed == 0f) return;
            turntable.localRotation = RevealView * Quaternion.AngleAxis(angle, Vector3.up);
            studio.Render();
            return;
        }
        if (viewport == null || !viewport.gameObject.activeInHierarchy)
        {
            StopReveal();
            return;
        }
        // Repack visible build rows or active printer pages, including slide transitions.
        float center = (columns - 1) * .5f;
        int slot = 0;
        bool changed = false;
        foreach (var row in rows)
        {
            var rect = row.image.rectTransform;
            bool visible = rect.gameObject.activeInHierarchy;
            if (visible && row.tile == null)
            {
                float top = viewport.InverseTransformPoint(rect.position).y;
                visible = top > viewport.rect.yMin && top - rect.rect.height < viewport.rect.yMax;
            }
            if (visible && !row.prepared)
            {
                row.prepared = true;
                row.pivot = CreateModel(row.prefab);
                if (row.pivot == null && row.tile != null) row.tile.ShowFallback();
            }
            if (row.pivot == null) continue;
            row.image.enabled = visible;
            if (row.pivot.gameObject.activeSelf != visible)
            {
                row.pivot.gameObject.SetActive(visible);
                changed = true;
            }
            if (!visible) continue;
            int x = slot % columns, y = slot / columns;
            float step = 1f / columns;
            var uv = new Rect(x * step, y * step, step, step);
            if (row.image.uvRect != uv)
            {
                row.image.uvRect = uv;
                changed = true;
            }
            row.pivot.localPosition = new Vector3((x - center) * Cell, (y - center) * Cell, 2f);
            row.pivot.localRotation = rotation;
            slot++;
        }
        if (slot > 0 && (changed || (rotationSpeed != 0f && Time.unscaledTime >= nextFrame)))
        {
            studio.Render();
            nextFrame = Time.unscaledTime + 1f / 30f;
        }
    }

    private void Initialize(int columns, int resolution = 512)
    {
        this.columns = columns;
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
        if (columns == 1)
        {
            studio.orthographic = false;
            studio.fieldOfView = 60f;
            studio.allowHDR = true;
        }
        studio.orthographicSize = Cell * columns * .5f;
        texture = new RenderTexture(resolution, resolution, 24, RenderTextureFormat.ARGB32) { name = gameObject.name };
        studio.targetTexture = texture;
    }

    private Transform CreateModel(GameObject prefab)
    {
        if (prefab == null) return null;
        var pivot = new GameObject("Item turntable").transform;
        pivot.SetParent(transform, false);
        // Disable gameplay colliders before the preview enters the physics world.
        pivot.gameObject.SetActive(false);
        var model = ItemPreviewModel.Create(prefab, pivot, Layer);
        pivot.gameObject.SetActive(true);
        if (!ItemPreviewModel.BoundsOf(model, out Bounds bounds))
        {
            Destroy(pivot.gameObject);
            return null;
        }
        float scale = 1f / bounds.size.magnitude;
        model.transform.localPosition = (pivot.position - bounds.center) * scale;
        model.transform.localScale *= scale;
        float distance = 2f;
        if (!studio.orthographic)
        {
            // Same sphere fit as the discovery camera, with a normalized radius of .5.
            float halfAngle = studio.fieldOfView * Mathf.Deg2Rad * .5f;
            distance = .5f / Mathf.Sin(Mathf.Atan(Mathf.Tan(halfAngle) * .82f));
        }
        pivot.localPosition = Vector3.forward * distance;
        pivot.localRotation = studio.orthographic ? View : RevealView;
        return pivot;
    }

    private void OnDestroy()
    {
        if (studio != null) studio.targetTexture = null;
        if (texture != null) Destroy(texture);
    }
}
