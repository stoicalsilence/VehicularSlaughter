using DG.Tweening;
using TMPro;
using UnityEngine;

internal sealed class HUDHealingPopup
{
    private static readonly Vector2 Start = new Vector2(0f, 4f);
    private static readonly Vector2 End = new Vector2(0f, 30f);
    private TextMeshProUGUI label;
    private CanvasGroup group;
    private Sequence animation;
    private float total;

    public void Show(RectTransform bar, TextMeshProUGUI style, Color tint, float restored, bool maximum = false)
    {
        if (bar == null)
            return;

        if (label == null)
        {
            GameObject popup = new GameObject("Healing Popup", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            group = popup.GetComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            label = popup.AddComponent<TextMeshProUGUI>();
            label.raycastTarget = false;
            label.maskable = false;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
        }

        RectTransform rect = label.rectTransform;
        if (rect.parent != bar)
        {
            Hide();
            rect.SetParent(bar, false);
            rect.anchorMin = rect.anchorMax = maximum ? new Vector2(.28f, 1f) : new Vector2(.58f, .5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(112f, 34f);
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

        label.fontSize = 26f;
        label.color = Color.white;
        label.gameObject.SetActive(true);
        animation?.Kill();
        Vector2 clearance = maximum ? Vector2.up * 48f : Vector2.zero;
        rect.anchoredPosition = Start + clearance;
        rect.localScale = Vector3.one * 0.72f;
        group.alpha = 1f;

        animation = DOTween.Sequence().SetUpdate(true);
        animation.Insert(0f, rect.DOScale(1.12f, 0.18f).SetEase(Ease.OutBack));
        animation.Insert(0.18f, rect.DOScale(1f, 0.12f));
        animation.Insert(0f, rect.DOAnchorPos(End + clearance, 0.8f).SetEase(Ease.OutQuad));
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
