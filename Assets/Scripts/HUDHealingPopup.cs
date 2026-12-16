using DG.Tweening;
using TMPro;
using UnityEngine;

internal sealed class HUDHealingPopup
{
    private Vector2 origin;
    private TextMeshProUGUI label;
    private CanvasGroup group;
    private Sequence animation;
    private float total;

    public void Show(RectTransform bar, TextMeshProUGUI style, Color tint, float restored, bool maximum = false)
    {
        if (bar == null)
            return;

        bool created = label == null;
        if (created)
        {
            label = Object.Instantiate(HudWidgets.Current.healing, bar, false);
            group = label.GetComponent<CanvasGroup>();
            origin = label.rectTransform.anchoredPosition;
        }

        RectTransform rect = label.rectTransform;
        if (created || rect.parent != bar)
        {
            Hide();
            if (!created) rect.SetParent(bar, false);
            rect.anchorMin = rect.anchorMax = maximum ? new Vector2(.28f, 1f) : HudWidgets.Current.healing.rectTransform.anchorMin;
            Canvas hud = bar.GetComponentInParent<Canvas>();
            if (hud != null)
            {
                while (!hud.isRootCanvas && !hud.overrideSorting)
                    hud = hud.transform.parent.GetComponentInParent<Canvas>();
                Canvas overlay = label.GetComponent<Canvas>();
                overlay.overrideSorting = true;
                overlay.sortingLayerID = hud.sortingLayerID;
                overlay.sortingOrder = Mathf.Min(short.MaxValue, hud.sortingOrder + 1);
            }
        }
        if (style != null)
            label.font = style.font;

        bool combine = animation != null && animation.Elapsed() < 0.3f;
        total = combine ? total + restored : restored;
        label.text = "+" + Mathf.Max(1, Mathf.RoundToInt(total)) + (maximum ? " MAX" : "");
        if (combine)
            return;

        label.color = Color.white;
        label.gameObject.SetActive(true);
        animation?.Kill();
        Vector2 clearance = maximum ? Vector2.up * 48f : Vector2.zero;
        rect.anchoredPosition = origin + clearance;
        rect.localScale = Vector3.one * 0.72f;
        group.alpha = 1f;

        animation = DOTween.Sequence().SetUpdate(true);
        animation.Insert(0f, rect.DOScale(1.12f, 0.18f).SetEase(Ease.OutBack));
        animation.Insert(0.18f, rect.DOScale(1f, 0.12f));
        animation.Insert(0f, rect.DOAnchorPos(origin + Vector2.up * 26f + clearance, 0.8f).SetEase(Ease.OutQuad));
        animation.Insert(0f, label.DOColor(tint, 0.18f));
        animation.Insert(0.38f, group.DOFade(0f, 0.42f).SetEase(Ease.InQuad));
        animation.OnComplete(() =>
        {
            animation = null;
            Hide();
        });
    }

    public void Hide()
    {
        animation?.Kill();
        animation = null;
        total = 0f;
        if (label != null)
            label.gameObject.SetActive(false);
    }

    public void Dispose()
    {
        Hide();
        if (label != null)
            Object.Destroy(label.gameObject);
        label = null;
    }
}
