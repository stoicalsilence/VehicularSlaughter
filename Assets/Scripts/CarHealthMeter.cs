using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class CarHealthMeter : MonoBehaviour
{
    public CarController car;
    [HideInInspector] public CarStats carStats; // Legacy reference; car owns its stats.
    [SerializeField] private HUDProgressBar carHealthBar;
    public TextMeshProUGUI carHealthText;

    [Header("Legacy compatibility (optional)")]
    public Image carHPMeterImage;
    [SerializeField, Min(0f)] private float fillLerpSpeed = 10f;

    private CarController boundSource;
    private HUDProgressBar previousBar;
    private Image previousImage;
    private TextMeshProUGUI previousText;
    private bool initialized;
    private float lastMaxHealth;
    private int lastCurrent, lastMaximum;
    private float displayedFill;
    private readonly HUDHealingPopup healingPopup = new HUDHealingPopup();
    private static readonly Color RepairTint = new Color32(118, 230, 255, 255);
    private HUDProgressBar wreckedBadge;
    private Tween wreckedAnimation;

    private RectTransform FeedbackAnchor => carHealthBar != null ? carHealthBar.rectTransform :
        carHPMeterImage != null ? carHPMeterImage.rectTransform :
        carHealthText != null ? carHealthText.rectTransform : null;

    private void OnEnable()
    {
        initialized = false;
        Bind();
    }

    private void OnDisable()
    {
        Unbind();
        initialized = false;
    }

    private void OnDestroy()
    {
        healingPopup.Dispose();
        if (wreckedBadge != null)
            Destroy(wreckedBadge.gameObject);
    }

    private void Unbind()
    {
        if (!ReferenceEquals(boundSource, null))
        {
            boundSource.VehicleHealthChanged -= OnHealthChanged;
            boundSource.VehicleHealthReset -= OnHealthReset;
            boundSource.VehicleHealthRestored -= OnHealthRestored;
        }
        boundSource = null;
        healingPopup.Hide();
        SetWreckedState(false);
    }

    private void Bind()
    {
        if (ReferenceEquals(boundSource, car))
            return;

        Unbind();
        boundSource = car;
        initialized = false;
        if (boundSource != null)
        {
            boundSource.VehicleHealthChanged += OnHealthChanged;
            boundSource.VehicleHealthReset += OnHealthReset;
            boundSource.VehicleHealthRestored += OnHealthRestored;
        }
    }

    private void Update()
    {
        Bind();

        if (!(car != null && car.IsVehicleHealthInitialized))
        {
            initialized = false;
            SetWreckedState(false);
            return;
        }

        Sync(car.currentVehicleHealth, car.MaxVehicleHealth, false, Time.deltaTime);
    }

    private void OnHealthChanged(float current, float maximum)
    {
        // Events catch separate hits even when several occur within one frame.
        if (boundSource != car || !(car != null && car.IsVehicleHealthInitialized)) return;
        Sync(current, maximum, false, 0f);
    }

    private void OnHealthReset()
    {
        if (boundSource == car && car != null && car.IsVehicleHealthInitialized)
            Sync(car.currentVehicleHealth, car.MaxVehicleHealth, true, 0f);
    }

    private void OnHealthRestored(float restored)
    {
        if (boundSource != car || car == null || car.IsVehicleWrecked)
            return;

        if (carHealthBar != null)
            carHealthBar.PulseHealing(RepairTint);
        healingPopup.Show(FeedbackAnchor, carHealthText, RepairTint, restored);
    }

    private void SetWreckedState(bool wrecked)
    {
        if (!wrecked)
        {
            wreckedAnimation?.Kill();
            wreckedAnimation = null;
            if (wreckedBadge != null)
                wreckedBadge.gameObject.SetActive(false);
            return;
        }

        RectTransform anchor = FeedbackAnchor;
        if (anchor == null)
            return;
        if (wreckedBadge != null && wreckedBadge.gameObject.activeSelf && wreckedBadge.transform.parent == anchor)
            return;

        healingPopup.Hide();
        if (wreckedBadge == null)
        {
            GameObject badge = new GameObject("Wrecked Badge", typeof(RectTransform), typeof(HUDProgressBar));
            wreckedBadge = badge.GetComponent<HUDProgressBar>();
            wreckedBadge.raycastTarget = false;
            wreckedBadge.borderThickness = 1f;
            wreckedBadge.borderColor = new Color32(165, 66, 66, 255);

            var label = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            label.raycastTarget = false;
            if (carHealthText != null)
                label.font = carHealthText.font;
            label.text = "WRECKED";
            label.color = new Color32(255, 230, 213, 255);
            label.fontSize = 20f;
            label.fontStyle = FontStyles.Bold;
            label.characterSpacing = 3f;
            label.alignment = TextAlignmentOptions.Center;
            label.rectTransform.SetParent(badge.transform, false);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        }

        RectTransform rect = (RectTransform)wreckedBadge.transform;
        rect.SetParent(anchor, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        if (carHealthBar != null)
        {
            wreckedBadge.leftSlant = carHealthBar.leftSlant;
            wreckedBadge.rightSlant = carHealthBar.rightSlant;
        }
        wreckedBadge.gameObject.SetActive(true);
        wreckedBadge.SnapToValue(0f);

        wreckedAnimation?.Kill();
        wreckedBadge.trackColor = new Color32(160, 49, 44, 255);
        wreckedAnimation = DOTween.To(() => wreckedBadge.trackColor, tint =>
        {
            wreckedBadge.trackColor = tint;
            wreckedBadge.Refresh();
        }, (Color)new Color32(61, 19, 28, 255), 0.26f)
            .SetEase(Ease.OutQuad).SetUpdate(true).OnComplete(() => wreckedAnimation = null);
    }

    private void Sync(float current, float maximum, bool forceSnap, float dt)
    {
        SetWreckedState(car.IsVehicleWrecked);
        // Max-health upgrades are not damage, even if the normalized value drops.
        bool immediate = forceSnap || !initialized || previousBar != carHealthBar ||
            previousImage != carHPMeterImage || maximum != lastMaxHealth;
        float fraction = HUDProgressBar.Normalize(current, maximum);
        if (carHealthBar != null)
        {
            carHealthBar.SetValue(fraction, immediate);
        }
        else if (carHPMeterImage != null)
        {
            // Fallback for scenes not yet migrated. Only advance once per frame.
            displayedFill = immediate || fillLerpSpeed <= 0f ? fraction :
                Mathf.Lerp(displayedFill, fraction, 1f - Mathf.Exp(-fillLerpSpeed * dt));
            carHPMeterImage.fillAmount = displayedFill;
        }

        int currentInt = Mathf.CeilToInt(current);
        int maximumInt = Mathf.CeilToInt(maximum);
        if (carHealthText != null && (immediate || previousText != carHealthText ||
            currentInt != lastCurrent || maximumInt != lastMaximum))
            carHealthText.text = $"{currentInt} / {maximumInt}";

        lastCurrent = currentInt;
        lastMaximum = maximumInt;
        lastMaxHealth = maximum;
        previousText = carHealthText;
        previousBar = carHealthBar;
        previousImage = carHPMeterImage;
        initialized = true;
    }
}
