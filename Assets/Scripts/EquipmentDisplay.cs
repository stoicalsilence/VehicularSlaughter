using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SalvageMenuLayout;

// Two masked faces let the outgoing silhouette slide away while the incoming art settles.
internal sealed class EquipmentDisplay
{
    private readonly RectTransform window;
    private readonly RawImage[] faces = new RawImage[2];
    private readonly TextMeshProUGUI empty;
    private int front, direction;
    private float slide = 1f;
    internal RectTransform Art => faces[front].rectTransform;

    internal EquipmentDisplay(SalvageMenuLayout ui, RectTransform parent, float x, float y, float w, float h)
    {
        window = Plate(parent, "Display bay", x, y, w, h, new Color32(14, 25, 30, 255), Edge, Cyan, 9f).rectTransform;
        for (int i = 1; i < 12; i++)
            Block(window, "Grid", w * i / 12f, 9, 1, h - 18, new Color32(42, 65, 73, 82));
        for (int i = 1; i < 4; i++)
            Block(window, "Grid", 9, h * i / 4f, w - 18, 1, new Color32(42, 65, 73, 82));
        var clip = Box(window, "Preview window", 4, 4, w - 8, h - 8);
        clip.gameObject.AddComponent<RectMask2D>();
        for (int i = 0; i < faces.Length; i++)
        {
            var face = Box(clip, "Equipment artwork", 0, 0, 1, 1);
            face.anchorMin = face.anchorMax = face.pivot = Vector2.one * .5f;
            faces[i] = face.gameObject.AddComponent<RawImage>();
            faces[i].raycastTarget = false;
            faces[i].enabled = false;
        }
        empty = ui.Label(clip, "", 0, 0, w - 8, h - 8, 64, Edge, false, TextAlignmentOptions.Center);
    }

    internal void Show(Texture2D texture, bool concealed = false, int step = 0, string symbol = "", Color? tint = null)
    {
        front = 1 - front;
        var face = faces[front];
        face.transform.SetAsLastSibling();
        face.texture = texture;
        face.enabled = texture != null;
        face.color = concealed ? (Color)new Color32(52, 70, 77, 255) : (tint ?? Color.white);
        if (texture != null)
        {
            float scale = Mathf.Min((window.sizeDelta.x - 100f) / texture.width, (window.sizeDelta.y - 28f) / texture.height);
            face.rectTransform.sizeDelta = new Vector2(texture.width, texture.height) * scale;
        }
        empty.text = texture == null ? symbol : "";
        direction = step;
        slide = step == 0 ? 1f : 0f;
        Tick(0f);
    }

    internal void Tick(float dt)
    {
        slide = Mathf.Clamp01(slide + dt / .25f);
        float remaining = 1f - slide;
        var incoming = faces[front].rectTransform;
        incoming.anchoredPosition = Vector2.right * (direction * window.sizeDelta.x * remaining * remaining * remaining);
        incoming.localScale = Vector3.one * (1f + .04f * Mathf.Sin(slide * Mathf.PI));
        incoming.localRotation = Quaternion.Euler(0, 0, direction * remaining * -5f);
        var outgoing = faces[1 - front];
        outgoing.rectTransform.anchoredPosition = Vector2.left * (direction * window.sizeDelta.x * slide);
        if (slide >= 1f) outgoing.enabled = false;
    }
}
