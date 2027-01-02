using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class BeaconAmmoBadge : MaskableGraphic
{
    [SerializeField] private TextMeshProUGUI label;
    [SerializeField] private float eyeSpacing = 118f;
    private Vector2 home;
    private int seconds = -1;

    protected override void Awake()
    {
        base.Awake();
        home = rectTransform.anchoredPosition;
    }

    internal void Present(float remaining, bool besideEye)
    {
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        rectTransform.anchoredPosition = home + (besideEye ? Vector2.left * eyeSpacing : Vector2.zero);
        int next = Mathf.CeilToInt(remaining);
        if (next == seconds) return;
        seconds = next;
        label.text = seconds == 0 ? "<size=80%>READY</size>" : $"{seconds}s";
        label.color = seconds == 0 ? new Color32(117, 239, 190, 255) : new Color32(225, 234, 236, 255);
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        Vector2 tip = new Vector2(r.xMin, r.center.y);
        Color32 dark = new Color32(25, 38, 45, 227);
        Quad(vh, tip, new Vector2(r.xMin+10, r.yMax), r.max, new Vector2(r.xMax, r.yMin), dark);
        Quad(vh, tip, new Vector2(r.xMax, r.yMin), new Vector2(r.xMin+10, r.yMin), tip, dark);

        // Side profile of the beacon chip. Space the pins for readability at HUD scale.
        Color32 metal = new Color32(220, 230, 233, 255);
        void Strip(float x, float y, float width, float height, Color32 tint)
        {
            Vector2 p = tip + new Vector2(x, y);
            Quad(vh, p, p + Vector2.up * height, p + new Vector2(width, height), p + Vector2.right * width, tint);
        }
        Strip(12, -1, 32, 7, metal);
        Strip(14, 6, 28, 1, metal);
        Strip(14, 1, 28, 4, dark);
        Strip(16, 2, 2, 2, metal);
        for (int pin = 0; pin < 8; pin++)
            Strip(13 + pin * 4, -7, 2, 6, metal);
    }

    private static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 tint)
    {
        int i = vh.currentVertCount;
        vh.AddVert(a, tint, Vector2.zero);
        vh.AddVert(b, tint, Vector2.zero);
        vh.AddVert(c, tint, Vector2.zero);
        vh.AddVert(d, tint, Vector2.zero);
        vh.AddTriangle(i, i+1, i+2);
        vh.AddTriangle(i, i+2, i+3);
    }
}
