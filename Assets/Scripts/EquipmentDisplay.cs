using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Two masked faces let the outgoing silhouette slide away while the incoming art settles.
internal sealed class EquipmentDisplay
{
    private readonly RectTransform window;
    private readonly Vector2 padding;
    private readonly RawImage[] faces;
    private readonly TextMeshProUGUI empty;
    private int front, direction;
    private float slide = 1f;
    internal RectTransform Art => faces[front].rectTransform;

    internal EquipmentDisplay(EquipmentPreview preview)
    {
        window = preview.window;
        padding = preview.padding;
        faces = preview.faces;
        empty = preview.empty;
    }

    internal void Show(Texture texture, bool concealed = false, int step = 0, string symbol = "", Color? tint = null)
    {
        front = 1 - front;
        var face = faces[front];
        face.transform.SetAsLastSibling();
        face.texture = texture;
        face.enabled = texture != null;
        face.color = concealed ? (Color)new Color32(52, 70, 77, 255) : (tint ?? Color.white);
        if (texture != null)
        {
            float scale = Mathf.Min((window.rect.width - padding.x) / texture.width, (window.rect.height - padding.y) / texture.height);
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
        incoming.anchoredPosition = Vector2.right * (direction * window.rect.width * remaining * remaining * remaining);
        incoming.localScale = Vector3.one * (1f + .04f * Mathf.Sin(slide * Mathf.PI));
        incoming.localRotation = Quaternion.Euler(0, 0, direction * remaining * -5f);
        var outgoing = faces[1 - front];
        outgoing.rectTransform.anchoredPosition = Vector2.left * (direction * window.rect.width * slide);
        if (slide >= 1f) outgoing.enabled = false;
    }
}
