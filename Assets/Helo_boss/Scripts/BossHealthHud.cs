using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>The boss health bar becomes the Last Stand enemy scaling display.</summary>
[DisallowMultipleComponent]
public sealed class BossHealthHud : MonoBehaviour
{
    [SerializeField] private CanvasGroup group;

    [Header("Boss")]
    [SerializeField] private GameObject bossPanel;
    [SerializeField] private Image bossIcon;
    [SerializeField] private TextMeshProUGUI caption, healthText;
    [SerializeField] private HUDProgressBar healthBar;

    [Header("Last Stand")]
    [SerializeField] private GameObject lastStand, heading, victory;
    [SerializeField] private TextMeshProUGUI reward, strength;
    [SerializeField, Min(0f)] private float victorySeconds = 4.4f;

    private RunBoss boss;
    private HordeManager run;
    private GameObject ownedCanvas;
    private int displayedHealth = -1;
    private string maximumText;
    private float displayedStrength = -1f;

    public static BossHealthHud Create(RunBoss boss, Canvas canvas, Vector2 offset, Vector2 size)
    {
        GameObject own = null;
        if (canvas == null)
        {
            canvas = Instantiate(HudWidgets.Current.bossCanvas);
            own = canvas.gameObject;
        }

        var hud = Instantiate(HudWidgets.Current.boss, canvas.transform, false);
        hud.boss = boss;
        hud.ownedCanvas = own;
        hud.caption.text = boss.DisplayName;
        // The hull can be destroyed before the crash animation ends.
        hud.maximumText = FormatHealth(Mathf.CeilToInt(boss.HealthPool.MaxHealth));
        var marker = boss.GetComponentInChildren<HUDCompassMarker>();
        if (marker != null && marker.icon != null)
        {
            hud.bossIcon.sprite = marker.icon;
            hud.bossIcon.color = marker.tint;
        }

        var rect = (RectTransform)hud.transform;
        rect.anchoredPosition = offset;
        rect.sizeDelta = Vector2.Max(rect.sizeDelta, size);
        hud.UpdateHealth();
        return hud;
    }

    internal void BeginLastStand(HordeManager manager)
    {
        run = manager;
        bossPanel.SetActive(false);
        lastStand.SetActive(true);
        reward.text = $"+{VSTokens.VictoryBonus + manager.ChallengeBonus} VS TOKENS";
        heading.SetActive(false);
        victory.SetActive(true);
        UpdateLastStand();
    }

    private void LateUpdate()
    {
        group.alpha = Time.timeScale > 0f ? 1f : 0f;
        if (run != null) UpdateLastStand();
        else if (boss != null) UpdateHealth();
        else Dispose();
    }

    private void UpdateHealth()
    {
        healthBar.SetValue(boss.HealthFraction);
        var pool = boss.HealthPool;
        int current = boss.IsDefeated || !pool ? 0 : Mathf.CeilToInt(pool.CurrentHealth);
        if (current == displayedHealth) return;
        displayedHealth = current;
        healthText.text = $"{FormatHealth(current)} / {maximumText}";
    }

    private static string FormatHealth(int hp) => hp.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    private void UpdateLastStand()
    {
        if (victory.activeSelf && run.LastStandSeconds >= victorySeconds)
        {
            victory.SetActive(false);
            heading.SetActive(true);
        }
        if (displayedStrength == run.EnemyDamageMultiplier) return;
        displayedStrength = run.EnemyDamageMultiplier;
        strength.text = $"{displayedStrength:0.00}x";
    }

    public void Dispose()
    {
        var root = ownedCanvas != null ? ownedCanvas : gameObject;
        root.SetActive(false);
        Destroy(root);
    }
}
