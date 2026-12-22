using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class ChairAmmoBadge : MaskableGraphic
{
    [SerializeField] private TextMeshProUGUI label;
    [SerializeField] private float eyeSpacing = 118f;
    [SerializeField] private float beaconSpacing = 100f;
    private Vector2 home;
    private int percent = -1;
    private bool full;

    protected override void Awake()
    {
        base.Awake();
        home = rectTransform.anchoredPosition;
    }

    internal void Present(int value, bool charged, bool besideEye, bool besideBeacon)
    {
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        float offset = (besideEye ? eyeSpacing : 0f) + (besideBeacon ? beaconSpacing : 0f);
        rectTransform.anchoredPosition = home + Vector2.left * offset;
        if (percent == value && charged == full) return;
        percent = value;
        full = charged;
        label.text = "+" + value + "%";
        label.color = full ? new Color32(117,239,190,255) : new Color32(225,234,236,255);
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        Vector2 tip = new Vector2(r.xMin, r.center.y);
        Color32 dark = new Color32(25, 38, 45, 227);
        Quad(vh, tip, new Vector2(r.xMin+10, r.yMax), r.max, new Vector2(r.xMax, r.yMin), dark);
        Quad(vh, tip, new Vector2(r.xMax, r.yMin), new Vector2(r.xMin+10, r.yMin), tip, dark);

        // Front view of the flared plastic back, slats, arms, seat and legs.
        Vector2 center = tip + Vector2.right * 21f;
        void Strip(float x, float y, float width, float topX, float topY, float topWidth)
        {
            Quad(vh, center + new Vector2(x,y), center + new Vector2(topX,topY),
                center + new Vector2(topX+topWidth,topY), center + new Vector2(x+width,y), label.color);
        }
        Strip(-7,7,14,-5,10,10);
        Strip(-7,-3,14,-8,0,16);
        for (int side = -1; side <= 1; side += 2)
        {
            Strip(side*4-1,0,2,side*6-1,7,2);
            Strip(side*1.3f-.8f,0,1.6f,side*2-.8f,7,1.6f);
            Strip(side*6-1,-1,2,side*8-1,4,2);
            Strip(side*7-2,3,4,side*7-2,5,4);
            Strip(side*7-1,-10,2,side*6-1.5f,-3,3);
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
