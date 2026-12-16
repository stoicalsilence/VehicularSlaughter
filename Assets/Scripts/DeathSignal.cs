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
    private readonly Image[] bars;
    private readonly Vector2 titleOrigin;
    private readonly DeathVignette vignette;

    internal DeathSignal(SalvageMenuLayout ui)
    {
        this.ui = ui;
        var view = ui.Begin(ui.Screens.impact, false);
        group = view.page;
        root = (RectTransform)group.transform;
        vignette = view.vignette;
        band = view.band;
        bars = view.bars;
        signal = view.signal;
        title = view.title;
        titleOrigin = title.rectTransform.anchoredPosition;
        leftRule = view.leftRule;
        rightRule = view.rightRule;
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
        band.anchoredPosition = new Vector2(band.rect.width * .5f * (1f - band.localScale.x), -band.rect.height * .5f * (1f - band.localScale.y));
        signal.maxVisibleCharacters = Mathf.CeilToInt(signal.text.Length * Ease(.12f, .33f, t));
        for (int i = 0; i < bars.Length; i++)
            bars[i].color = t < .32f - .042f * i ? Gold : Edge;
        title.alpha = lettering;
        title.rectTransform.anchoredPosition = titleOrigin + Vector2.down * ((1f - lettering) * 11f);
        title.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.09f, 1f, lettering);
        leftRule.sizeDelta = rightRule.sizeDelta = new Vector2(110 * lettering, 2);
    }

    private static float Ease(float from, float to, float t) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));
}
