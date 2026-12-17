using TMPro;
using UnityEngine;

/// <summary>The boss health bar becomes the Last Stand enemy scaling display.</summary>
[DisallowMultipleComponent]
public sealed class BossHealthHud : MonoBehaviour
{
    private RunBoss boss;
    private HordeManager run;
    [SerializeField] private TextMeshProUGUI caption;
    private string lastStandTitle;
    private bool showingBonus;
    private float displayedHealth = -1f, displayedDamage = -1f;
    [SerializeField] private RectTransform lastStand;
    [SerializeField] private TextMeshProUGUI heading, strength;

    internal void BeginLastStand(HordeManager manager, TMP_FontAsset font)
    {
        run = manager;
        var root = (RectTransform)transform;
        float width = Mathf.Max(440f, root.sizeDelta.x);
        root.sizeDelta = new Vector2(width, 72f);
        foreach (Transform child in root) child.gameObject.SetActive(false);
        lastStand.gameObject.SetActive(true);
        caption = heading;
        lastStandTitle = heading.text;
        showingBonus = true;
        caption.text = $"BOSS DOWN   +{VSTokens.VictoryBonus} VS TOKENS";
        if (font != null) caption.font = strength.font = font;
    }

    [SerializeField] private RectTransform fill, trail;
    [SerializeField] private CanvasGroup group;
    private GameObject ownedCanvas;
    private float shown, delayed;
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
        var rect = (RectTransform)hud.transform;
        rect.anchoredPosition = offset;
        rect.sizeDelta = new Vector2(Mathf.Max(150f, size.x), Mathf.Max(40f, size.y));
        hud.shown = hud.delayed = Mathf.Clamp01(boss.HealthFraction); hud.SetFraction(hud.fill,hud.shown); hud.SetFraction(hud.trail,hud.delayed);
        return hud;
    }
    private void SetFraction(RectTransform r,float value) { r.anchorMax = new Vector2(Mathf.Clamp01(value),1f); }
    private void LateUpdate()
    {
        if (run != null)
        {
            group.alpha = Time.timeScale > 0f ? 1f : 0f;
            if (showingBonus && run.LastStandSeconds >= 4.4f)
            {
                showingBonus = false;
                caption.text = lastStandTitle;
            }
            if (displayedHealth != run.EnemyHealthMultiplier || displayedDamage != run.EnemyDamageMultiplier)
            {
                displayedHealth = run.EnemyHealthMultiplier;
                displayedDamage = run.EnemyDamageMultiplier;
                strength.text = $"ENEMY HP  x{displayedHealth:0.00}     /     DAMAGE  x{displayedDamage:0.00}";
            }
            return;
        }
        if (boss == null) { Dispose(); return; }
        group.alpha = Time.timeScale <= 0f ? 0f : 1f;
        float dt = Time.deltaTime, value = Mathf.Clamp01(boss.HealthFraction);
        shown = Mathf.Lerp(shown,value,1f-Mathf.Exp(-16f*dt)); delayed = Mathf.MoveTowards(delayed,shown,dt*.35f);
        SetFraction(fill,shown); SetFraction(trail,Mathf.Max(shown,delayed));
    }
    public void Dispose() { if (ownedCanvas != null) { ownedCanvas.SetActive(false); Destroy(ownedCanvas); } else { gameObject.SetActive(false); Destroy(gameObject); } }
}
