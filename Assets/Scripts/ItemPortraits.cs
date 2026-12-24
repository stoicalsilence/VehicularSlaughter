using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Shared studio for build rows, unlocks and printer thumbnails.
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
    private static readonly Quaternion RevealView = Quaternion.Euler(-20.397f, 0, 0);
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

    // A printer page keeps just its atlas. Release the studio and models after one render.
    internal static RenderTexture RenderGrid(IReadOnlyList<PrinterTile> tiles)
    {
        int side = Mathf.Max(2, Mathf.CeilToInt(Mathf.Sqrt(tiles.Count)));
        var rig = new GameObject("Printer portraits").AddComponent<ItemPortraits>();
        rig.Initialize(side, side * 144);
        float center = (side - 1) * .5f;
        float step = 1f / side;
        for (int i = 0; i < tiles.Count; i++)
        {
            var tile = tiles[i];
            var model = rig.CreateModel(tile.Item.previewPrefab);
            if (model == null)
            {
                tile.ShowFallback();
                continue;
            }
            int x = i % side, y = i / side;
            model.localPosition = new Vector3((x - center) * Cell, (y - center) * Cell, 2f);
            tile.artwork.texture = rig.texture;
            tile.artwork.uvRect = new Rect(x * step, y * step, step, step);
        }
        rig.studio.Render();
        var atlas = rig.texture;
        rig.studio.targetTexture = null;
        rig.texture = null;
        rig.gameObject.SetActive(false);
        Destroy(rig.gameObject);
        return atlas;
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
            turntable.localRotation = RevealView * Quaternion.AngleAxis(angle, Vector3.up);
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

    private void Initialize(int columns, int resolution = 512)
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
        var model = ItemPreviewModel.Create(prefab, pivot, Layer);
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
