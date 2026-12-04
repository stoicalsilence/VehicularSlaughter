using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class PlayerHealthMeter : MonoBehaviour
{
    [SerializeField] private PlayerHealth player;
    [SerializeField] private HUDProgressBar healthBar;
    [SerializeField] private TextMeshProUGUI healthText;

    [Header("Legacy compatibility (optional)")]
    [SerializeField] private Image healthMeterImage;
    [SerializeField] public TextMeshProUGUI lastDamageTakenText;
    [SerializeField] private bool hideLegacyDamageText = true;
    [SerializeField, Min(0f)] private float fillLerpSpeed = 10f;

    private PlayerHealth boundSource;
    private HUDProgressBar previousBar;
    private Image previousImage;
    private TextMeshProUGUI previousText;
    private bool initialized;
    private float lastMaxHealth;
    private int lastCurrent, lastMaximum;
    private float displayedFill;
    private readonly HUDHealingPopup healingPopup = new HUDHealingPopup();
    private readonly HUDHealingPopup cauldronPopup = new HUDHealingPopup();
    private PlayerInventory inventory;
    private static readonly Color HealingTint = new Color32(143, 255, 164, 255);

    private void OnEnable()
    {
        initialized = false;
        Bind();
        if (hideLegacyDamageText && lastDamageTakenText != null)
        {
            lastDamageTakenText.text = string.Empty;
            lastDamageTakenText.enabled = false;
        }
    }

    private void OnDisable()
    {
        Unbind();
        initialized = false;
    }

    private void OnDestroy()
    {
        healingPopup.Dispose();
        cauldronPopup.Dispose();
    }

    private void Unbind()
    {
        if (!ReferenceEquals(boundSource, null))
        {
            boundSource.HealthChanged -= OnHealthChanged;
            boundSource.HealthRestored -= OnHealthRestored;
        }
        boundSource = null;
        if (inventory != null) inventory.CauldronHealthGranted -= OnCauldronHealthGranted;
        inventory = null;
        cauldronPopup.Hide();
        healingPopup.Hide();
    }

    private void Bind()
    {
        if (ReferenceEquals(boundSource, player))
            return;

        Unbind();
        boundSource = player;
        initialized = false;
        if (boundSource != null)
        {
            boundSource.HealthChanged += OnHealthChanged;
            boundSource.HealthRestored += OnHealthRestored;
            inventory = boundSource.GetComponent<PlayerInventory>();
            if (inventory != null) inventory.CauldronHealthGranted += OnCauldronHealthGranted;
        }
    }

    private void Update()
    {
        Bind();

        if (!(player != null && player.playerStats != null))
        {
            initialized = false;
            return;
        }

        Sync(player.CurrentHealth, player.MaxHealth, false, Time.deltaTime);
    }

    private void OnHealthChanged(float current, float maximum)
    {
        // Events catch separate hits even when several occur within one frame.
        if (boundSource != player || !(player != null && player.playerStats != null)) return;
        Sync(current, maximum, false, 0f);
    }

    private void OnHealthRestored(float restored)
    {
        if (boundSource != player)
            return;

        if (healthBar != null)
            healthBar.PulseHealing(HealingTint);
        RectTransform anchor = healthBar != null ? healthBar.rectTransform :
            healthMeterImage != null ? healthMeterImage.rectTransform :
            healthText != null ? healthText.rectTransform : null;
        healingPopup.Show(anchor, healthText, HealingTint, restored);
    }

    private void OnCauldronHealthGranted(int gained)
    {
        // Gaining maximum health also heals immediately. Present this as one reward.
        healingPopup.Hide();
        Color tint = new Color32(205, 159, 255, 255);
        if (healthBar != null) healthBar.PulseHealing(tint);
        RectTransform anchor = healthBar != null ? healthBar.rectTransform :
            healthMeterImage != null ? healthMeterImage.rectTransform : healthText?.rectTransform;
        cauldronPopup.Show(anchor, healthText, tint, gained, maximum: true);
    }

    private void Sync(float current, float maximum, bool forceSnap, float dt)
    {
        // Max-health upgrades are not damage, even if the normalized value drops.
        bool immediate = forceSnap || !initialized || previousBar != healthBar ||
            previousImage != healthMeterImage || maximum != lastMaxHealth;
        float fraction = HUDProgressBar.Normalize(current, maximum);
        if (healthBar != null)
        {
            healthBar.SetValue(fraction, immediate);
        }
        else if (healthMeterImage != null)
        {
            // Fallback for scenes not yet migrated. Only advance once per frame.
            displayedFill = immediate || fillLerpSpeed <= 0f ? fraction :
                Mathf.Lerp(displayedFill, fraction, 1f - Mathf.Exp(-fillLerpSpeed * dt));
            healthMeterImage.fillAmount = displayedFill;
        }

        int currentInt = Mathf.CeilToInt(current);
        int maximumInt = Mathf.CeilToInt(maximum);
        if (healthText != null && (immediate || previousText != healthText ||
            currentInt != lastCurrent || maximumInt != lastMaximum))
            healthText.text = $"{currentInt} / {maximumInt}";

        lastCurrent = currentInt;
        lastMaximum = maximumInt;
        lastMaxHealth = maximum;
        previousText = healthText;
        previousBar = healthBar;
        previousImage = healthMeterImage;
        initialized = true;
    }
}
