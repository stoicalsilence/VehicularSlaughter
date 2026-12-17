
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class CarBatteryMeter : MonoBehaviour
{
    [Header("References")]
    public CarController car;

    public RawImage batteryMeterImage;
    public TextMeshProUGUI batteryHealthText;

    [Header("EMP Feedback")]
    [SerializeField] private Canvas hudCanvas;
    [SerializeField] private PlayerHealth player;
    [SerializeField] private AudioClip hitSound, shutdownSound, restartSound;
    private HUDProgressBar empBar;
    private TextMeshProUGUI empLabel;
    [SerializeField] private RectTransform batteryPanel;
    [SerializeField, Min(0f)] private float shakeDistance = 8f;
    [SerializeField, Min(.05f)] private float shakeDuration = .5f;
    private Vector2 restPosition;
    private float shakeRemaining;
    private bool Occupied => player != null && player.IsInsideCar(car) && !car.IsVehicleWrecked;
    private bool shutdown;
    private int displayedSeconds;

    [Header("Battery Colors")]
    public Color fullBatteryColor = new Color32(0, 175, 229, 255);
    public Color damagedBatteryColor = new Color32(235, 197, 45, 255);
    public Color emptyBatteryColor = new Color32(102, 108, 116, 255);

    [Header("Animation")]
    [SerializeField, Min(0f)]
    private float colorLerpSpeed = 10f;

    private Color targetColor;

    private void OnEnable()
    {
        if (car == null)
        {
            Debug.LogError(
                "CarBatteryMeter: No CarController assigned.", this);

            enabled = false;
            return;
        }

        car.BatteryHealthChanged += OnBatteryHealthChanged;

        RefreshMeter(car.BatteryHP, car.MaxBatteryHealth);
        shutdown = car.IsEmpDisabled;

        if (batteryMeterImage != null)
            batteryMeterImage.color = targetColor;
    }

    private void OnDisable()
    {
        if (car != null)
            car.BatteryHealthChanged -= OnBatteryHealthChanged;
        StopShake();
        if (empBar != null) Destroy(empBar.gameObject);
    }

    private void LateUpdate()
    {
        if (car.IsVehicleWrecked) shutdown = false;
        bool visible = Occupied && Time.timeScale > 0f;
        if (visible && car.IsEmpDisabled)
        {
            if (empBar == null || !empBar.gameObject.activeSelf) ShowEmpBar();
            if (empBar != null) UpdateShutdown();
        }
        else if (empBar != null && empBar.gameObject.activeSelf) empBar.gameObject.SetActive(false);

        if (shakeRemaining > 0f)
        {
            if (!visible || RunOptions.ReducedMotion || shakeRemaining <= Time.deltaTime) StopShake();
            else
            {
                shakeRemaining -= Time.deltaTime;
                float t = 1f - shakeRemaining / shakeDuration;
                // Four oscillations with a quadratic decay to zero displacement and velocity.
                float phase = t * 8f * Mathf.PI;
                Vector2 offset = new Vector2(Mathf.Sin(phase), .35f * Mathf.Sin(phase * 1.5f));
                batteryPanel.anchoredPosition = restPosition + offset * (shakeDistance * (1f - t) * (1f - t));
            }
        }

        if (batteryMeterImage == null)
            return;

        batteryMeterImage.color = colorLerpSpeed > 0f
            ? Color.Lerp(
                batteryMeterImage.color,
                targetColor,
                Time.deltaTime * colorLerpSpeed)
            : targetColor;
    }

    private void StopShake()
    {
        if (shakeRemaining > 0f && batteryPanel != null) batteryPanel.anchoredPosition = restPosition;
        shakeRemaining = 0f;
    }

    private void OnBatteryHealthChanged(int current, int maximum)
    {
        RefreshMeter(current, maximum);
        if (current == maximum && !shutdown) return;
        shutdown = car.IsEmpDisabled;
        if (!Occupied) return;
        bool restored = current == maximum;
        AudioClip cue = restored ? restartSound : shutdown ? shutdownSound : hitSound;
        if (cue != null) AudioManager.Play2D(cue, restored ? .55f : .8f, 1f, 32);
        if (restored || RunOptions.ReducedMotion) return;
        player.PlayPickupFlash(new Color(.1f, .75f, 1f, shutdown ? .55f : .3f), car);
        if (batteryPanel != null)
        {
            if (shakeRemaining <= 0f) restPosition = batteryPanel.anchoredPosition;
            shakeRemaining = shakeDuration;
        }
    }

    private void ShowEmpBar()
    {
        if (hudCanvas == null || HudWidgets.Current.emp == null) return;
        if (empBar == null)
        {
            empBar = Instantiate(HudWidgets.Current.emp, hudCanvas.transform, false);
            empLabel = empBar.GetComponentInChildren<TextMeshProUGUI>();
        }
        empBar.gameObject.SetActive(true);
        displayedSeconds = -1;
    }

    private void UpdateShutdown()
    {
        empBar.SetValue(car.EmpRecoveryProgress, true);
        int seconds = Mathf.CeilToInt(car.EmpSecondsRemaining);
        if (seconds == displayedSeconds) return;
        displayedSeconds = seconds;
        empLabel.text = $"EMP   {seconds}s";
    }

    private void RefreshMeter(int current, int maximum)
    {
        if (current <= 0)
            targetColor = emptyBatteryColor;
        else if (current < maximum)
            targetColor = damagedBatteryColor;
        else
            targetColor = fullBatteryColor;

        if (batteryHealthText != null)
            batteryHealthText.text = $"{current}/{maximum}";
    }
}
