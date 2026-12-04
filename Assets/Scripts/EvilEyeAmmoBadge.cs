using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class EvilEyeAmmoBadge : MaskableGraphic
{
    private TextMeshProUGUI label;
    private int previous = -1;
    private float hop;

    internal static EvilEyeAmmoBadge Create(RectTransform parent, TMP_Text style)
    {
        var root = new GameObject("Evil Eye damage", typeof(RectTransform), typeof(CanvasRenderer));
        var badge = root.AddComponent<EvilEyeAmmoBadge>();
        badge.raycastTarget = false;
        RectTransform rect = badge.rectTransform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 0f);
        rect.sizeDelta = new Vector2(112f, 30f);
        rect.anchoredPosition = new Vector2(-4f, 5f);
        badge.label = new GameObject("Damage bonus", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        RectTransform count = badge.label.rectTransform;
        count.SetParent(rect, false);
        count.anchorMin = new Vector2(0f, 0f);
        count.anchorMax = Vector2.one;
        count.offsetMin = new Vector2(33f, 0f);
        count.offsetMax = Vector2.zero;
        badge.label.raycastTarget = false;
        badge.label.alignment = TextAlignmentOptions.MidlineLeft;
        badge.label.fontSize = 17f;
        badge.label.enableWordWrapping = false;
        if (style != null) badge.label.font = style.font;
        return badge;
    }

    internal void Present(int damage)
    {
        if (damage != previous)
        {
            hop = previous >= 0 && damage > previous ? 1f : 0f;
            previous = damage;
            gameObject.SetActive(damage >= 0);
            if (damage >= 0) label.text = "+" + damage + " DMG";
            SetVerticesDirty();
        }
        if (damage < 0) return;
        Vector2 pos = label.rectTransform.anchoredPosition;
        pos.y = 4f * Mathf.Sin(Mathf.PI * hop);
        label.rectTransform.anchoredPosition = pos;
        hop = Mathf.Max(0f, hop - Time.deltaTime / .17f);
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        Color32 dark = new Color32(25, 38, 45, 227);
        Color32 violet = previous > 0 ? new Color32(210, 165, 255, 255) : new Color32(157, 145, 171, 255);
        Vector2 left = new Vector2(r.xMin, r.center.y);
        Quad(vh, left, new Vector2(r.xMin + 10, r.yMax), new Vector2(r.xMax, r.yMax), new Vector2(r.xMax, r.yMin), dark);
        Quad(vh, left, new Vector2(r.xMax, r.yMin), new Vector2(r.xMin + 10, r.yMin), left, dark);
        Vector2 eye = left + Vector2.right * 18f;
        Diamond(vh, eye, 11f, 6f, violet);
        Diamond(vh, eye, 7.5f, 3.8f, dark);
        Diamond(vh, eye, 2f, 3.6f, violet);
    }

    private static void Diamond(VertexHelper vh, Vector2 center, float w, float h, Color32 tint) =>
        Quad(vh, center + Vector2.left * w, center + Vector2.up * h,
            center + Vector2.right * w, center + Vector2.down * h, tint);

    private static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 tint)
    {
        int i = vh.currentVertCount;
        vh.AddVert(a, tint, Vector2.zero); vh.AddVert(b, tint, Vector2.zero);
        vh.AddVert(c, tint, Vector2.zero); vh.AddVert(d, tint, Vector2.zero);
        vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
    }
}
