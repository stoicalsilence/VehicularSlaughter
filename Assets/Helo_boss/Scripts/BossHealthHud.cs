using TMPro;
using UnityEngine;

/// <summary>The boss health bar becomes the Last Stand wave tracker.</summary>
[DisallowMultipleComponent]
public sealed class BossHealthHud : MonoBehaviour
{
    private RunBoss boss;
    private HordeManager swarm;
    [SerializeField] private TextMeshProUGUI caption;
    private int displayedWave = -1;
    private float displayedHealth = -1f, displayedDamage = -1f;
    [SerializeField] private RectTransform lastStand, waveProgress;
    [SerializeField] private TextMeshProUGUI wave, strength;

    internal void BeginSwarm(HordeManager manager, TMP_FontAsset font)
    {
        swarm = manager;
        var root = (RectTransform)transform;
        float width = Mathf.Max(440f, root.sizeDelta.x);
        root.sizeDelta = new Vector2(width, 84f);
        foreach (Transform child in root) child.gameObject.SetActive(false);
        lastStand.gameObject.SetActive(true);
        caption = wave;
        fill = waveProgress;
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
        if (swarm != null)
        {
            group.alpha = Time.timeScale > 0f ? 1f : 0f;
            float waves = swarm.SwarmWaves;
            int wave = Mathf.FloorToInt(waves);
            int stage = waves < .20f ? -2 : wave;
            if (displayedWave != stage)
            {
                displayedWave = stage;
                caption.text = stage < 0 ? "BOSS DOWN   +10 VS TOKENS" : "LAST STAND   /   SWARM " + (wave + 1);
            }
            if (displayedHealth != swarm.EnemyHealthMultiplier || displayedDamage != swarm.EnemyDamageMultiplier)
            {
                displayedHealth = swarm.EnemyHealthMultiplier;
                displayedDamage = swarm.EnemyDamageMultiplier;
                strength.text = $"ENEMY HP  x{displayedHealth:0.00}     /     DAMAGE  x{displayedDamage:0.00}";
            }
            SetFraction(fill, waves - wave);
            caption.color = Color.Lerp(Color.white, SalvageMenuLayout.Gold, Mathf.Clamp01(1f - (waves % 1f) * 8f));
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
