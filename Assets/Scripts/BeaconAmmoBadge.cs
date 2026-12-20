using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class BeaconAmmoBadge : MaskableGraphic
{
    [SerializeField] private TextMeshProUGUI label;
    [SerializeField] private float eyeSpacing = 118f;
    private Vector2 home;
    private int tenths = -1;

    protected override void Awake()
    {
        base.Awake();
        home = rectTransform.anchoredPosition;
    }

    internal void Present(float remaining, bool besideEye)
    {
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        rectTransform.anchoredPosition = home + (besideEye ? Vector2.left * eyeSpacing : Vector2.zero);
        int next = Mathf.CeilToInt(remaining * 10f);
        if (next == tenths) return;
        bool ready = next == 0;
        if (tenths < 0 || ready != (tenths == 0)) SetVerticesDirty();
        tenths = next;
        label.text = ready ? "READY" : RewardNumbers.Duration(tenths / 10f);
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        Vector2 tip = new Vector2(r.xMin, r.center.y);
        Color32 dark = new Color32(25, 38, 45, 227);
        Color32 signal = tenths == 0 ? new Color32(255, 191, 87, 255) : new Color32(169, 166, 157, 255);
        Quad(vh, tip, new Vector2(r.xMin+10, r.yMax), r.max, new Vector2(r.xMax, r.yMin), dark);
        Quad(vh, tip, new Vector2(r.xMax, r.yMin), new Vector2(r.xMin+10, r.yMin), tip, dark);

        Vector2 center = tip + new Vector2(20, 2);
        Quad(vh, center + new Vector2(-4,-10), center, center, center + new Vector2(4,-10), signal);
        Quad(vh, center + Vector2.left*2.5f, center + Vector2.up*2.5f,
            center + Vector2.right*2.5f, center + Vector2.down*2.5f, signal);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 previous = new Vector2(side * Mathf.Cos(.8f), -Mathf.Sin(.8f));
            for (int i = 1; i <= 8; i++)
            {
                float angle = -.8f + i * .2f;
                Vector2 dir = new Vector2(side * Mathf.Cos(angle), Mathf.Sin(angle));
                for (int radius = 5; radius <= 9; radius += 4)
                    Quad(vh, center + previous * radius, center + dir * radius,
                        center + dir * (radius + 1.6f), center + previous * (radius + 1.6f), signal);
                previous = dir;
            }
        }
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
