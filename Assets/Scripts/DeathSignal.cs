using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SalvageMenuLayout;

internal sealed class DeathSignal
{
    private readonly SalvageMenuLayout ui;
    private readonly RectTransform root, band, leftRule, rightRule;
    private readonly CanvasGroup group;
    private readonly TextMeshProUGUI signal, title;
    private readonly Image[] bars = new Image[4];
    private readonly DeathVignette vignette;

    internal DeathSignal(SalvageMenuLayout ui)
    {
        this.ui = ui;
        var edge = Box(ui.Root, "Fatal impact", 0, 0, 0, 0);
        edge.anchorMin = Vector2.zero;
        edge.anchorMax = Vector2.one;
        edge.offsetMin = edge.offsetMax = Vector2.zero;
        vignette = edge.gameObject.AddComponent<DeathVignette>();
        vignette.raycastTarget = false;

        root = Box(ui.Root, "Signal loss", 0, 0, 650, 144);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(.5f, .5f);
        group = root.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        band = Plate(root, "Signal band", 0, 0, 650, 144,
            new Color(.045f, .075f, .09f, .87f), Edge, Rust, 15).rectTransform;
        for (int i = 0; i < bars.Length; i++)
            bars[i] = Block(root, "Carrier", 217 + i * 6, 40 - i * 3, 4, 5 + i * 3, Gold);
        signal = ui.Label(root, "SIGNAL LOST", 249, 19, 215, 33, 21, Rust, true);
        signal.characterSpacing = 10;
        title = ui.Label(root, "YOU DIED", 8, 43, 634, 87, 72, Paper, true, TextAlignmentOptions.Center);
        title.fontStyle = FontStyles.Italic;
        leftRule = Block(root, "Carrier left", 25, 86, 1, 2, Rust).rectTransform;
        rightRule = Block(root, "Carrier right", 625, 86, 1, 2, Rust).rectTransform;
        rightRule.pivot = Vector2.one;
        Animate(0);
    }

    internal void Animate(float t)
    {
        float open = Ease(.10f, .32f, t);
        float end = Ease(.86f, 1f, t);
        float lettering = Ease(.27f, .47f, t);
        ui.SetBackdropReveal(.38f * Ease(.12f, .6f, t) + .62f * end);
        vignette.color = new Color(.53f, .09f, .065f, Mathf.Lerp(.9f, .12f, Ease(0, .52f, t)));
        group.alpha = open * (1f - end);
        root.anchoredPosition = new Vector2(0, Mathf.Lerp(-17f, 0f, open) + 10f * end);
        band.localScale = new Vector3(Mathf.Lerp(.04f, 1f, open), Mathf.Lerp(.15f, 1f, open), 1f);
        // Keep the folding strip centred as its left-anchored rectangle expands.
        band.anchoredPosition = new Vector2(325f * (1f - band.localScale.x), -72f * (1f - band.localScale.y));
        signal.maxVisibleCharacters = Mathf.CeilToInt(11 * Ease(.12f, .33f, t));
        for (int i = 0; i < bars.Length; i++)
            bars[i].color = t < .32f - .042f * i ? Gold : Edge;
        title.alpha = lettering;
        title.rectTransform.anchoredPosition = new Vector2(8, -43f - (1f - lettering) * 11f);
        title.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.09f, 1f, lettering);
        leftRule.sizeDelta = rightRule.sizeDelta = new Vector2(110 * lettering, 2);
    }

    private static float Ease(float from, float to, float t) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));

    internal void Finish()
    {
        root.gameObject.SetActive(false);
        vignette.gameObject.SetActive(false);
    }
}
