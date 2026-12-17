using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class EvilEyeAmmoBadge : MaskableGraphic
{
    [SerializeField] private TextMeshProUGUI label;
    private int previous = -1;
    private float hop;
    private float shake;
    private float restX;

    protected override void Awake()
    {
        base.Awake();
        restX = label.rectTransform.anchoredPosition.x;
    }

    internal void Present(int damage)
    {
        if (damage != previous)
        {
            hop = previous >= 0 && damage > previous ? 1f : 0f;
            shake = damage >= 0 && damage < previous ? 1f : 0f;
            previous = damage;
            gameObject.SetActive(damage >= 0);
            if (damage >= 0) label.text = "+" + damage + " DMG";
            SetVerticesDirty();
        }
        if (damage < 0) return;
        Vector2 pos = label.rectTransform.anchoredPosition;
        pos.x = restX + 6f * shake * shake * Mathf.Sin(6f * Mathf.PI * (1f - shake));
        shake = Mathf.Max(0f, shake - Time.deltaTime / .25f);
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
