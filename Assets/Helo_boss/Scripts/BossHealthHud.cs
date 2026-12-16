using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SalvageMenuLayout;

/// <summary>The boss health bar becomes the Last Stand wave tracker.</summary>
[DisallowMultipleComponent]
public sealed class BossHealthHud : MonoBehaviour
{
    private RunBoss boss;
    private HordeManager swarm;
    private TextMeshProUGUI caption;
    private int displayedWave = -1;
    private float displayedHealth = -1f, displayedDamage = -1f;
    private TextMeshProUGUI strength;

    internal void BeginSwarm(HordeManager manager, TMP_FontAsset font)
    {
        swarm = manager;
        var root = (RectTransform)transform;
        float width = Mathf.Max(440f, root.sizeDelta.x);
        root.sizeDelta = new Vector2(width, 84f);
        foreach (Transform child in root) child.gameObject.SetActive(false);
        var panel = Plate(root, "Last Stand", 0, 0, width, 84, Ink, Edge, Gold).rectTransform;
        caption = SwarmLabel(panel, "Wave", font, 5, 26, Paper);
        strength = SwarmLabel(panel, "Enemy strength", font, 36, 21, Cyan);
        var track = Block(panel, "Wave progress", 18, 68, width - 36, 5, Surface).rectTransform;
        fill = MakeRect(track, "Time elapsed", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Gold);
    }

    private static TextMeshProUGUI SwarmLabel(RectTransform panel, string name, TMP_FontAsset font, float y, float size, Color tint)
    {
        var label = Box(panel, name, 12, y, panel.sizeDelta.x - 24, 30).gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.alignment = TextAlignmentOptions.Center;
        label.fontStyle = FontStyles.Bold;
        label.fontSize = label.fontSizeMax = size;
        label.fontSizeMin = 14f;
        label.enableAutoSizing = true;
        label.enableWordWrapping = false;
        label.raycastTarget = false;
        label.color = tint;
        return label;
    }

    private RectTransform fill, trail;
    private CanvasGroup group;
    private GameObject ownedCanvas;
    private float shown, delayed;
    public static BossHealthHud Create(RunBoss boss, Canvas canvas, Vector2 offset, Vector2 size)
    {
        GameObject own = null;
        if (canvas == null)
        {
            own = new GameObject("Boss HUD Canvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            canvas = own.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 0;
            CanvasScaler scaler = own.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920,1080); scaler.matchWidthOrHeight = .5f;
        }
        var panel = new GameObject("Boss Health HUD",typeof(RectTransform),typeof(CanvasGroup),typeof(BossHealthHud));
        panel.transform.SetParent(canvas.transform,false); panel.layer = canvas.gameObject.layer;
        var hud = panel.GetComponent<BossHealthHud>(); hud.boss = boss; hud.ownedCanvas = own;
        var rect = (RectTransform)panel.transform; rect.anchorMin = rect.anchorMax = new Vector2(.5f,1f); rect.pivot = new Vector2(.5f,1f);
        rect.anchoredPosition = offset; rect.sizeDelta = new Vector2(Mathf.Max(150f,size.x),Mathf.Max(40f,size.y));
        hud.group = panel.GetComponent<CanvasGroup>(); hud.group.blocksRaycasts = false; hud.group.interactable = false;
        var border = MakeRect(rect,"Border",Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero,new Color(.58f,.66f,.66f,.78f));
        MakeRect(border,"Panel",Vector2.zero,Vector2.one,new Vector2(1,1),new Vector2(-1,-1),new Color(.055f,.095f,.12f,.93f));
        var labelGo = new GameObject("Boss name",typeof(RectTransform),typeof(TextMeshProUGUI)); labelGo.transform.SetParent(rect,false); labelGo.layer = panel.layer;
        var label = labelGo.GetComponent<TextMeshProUGUI>(); hud.caption = label; label.text = boss.DisplayName; label.alignment = TextAlignmentOptions.Center;
        label.fontSize = 23f; label.fontStyle = FontStyles.Bold | FontStyles.Italic; label.color = new Color(.93f,.95f,.95f); label.raycastTarget = false;
        var lr = label.rectTransform; lr.anchorMin = new Vector2(0,.40f); lr.anchorMax = Vector2.one; lr.offsetMin = Vector2.zero; lr.offsetMax = new Vector2(0,-2);
        var track = MakeRect(rect,"Health track",Vector2.zero,new Vector2(1,.38f),new Vector2(12,9),new Vector2(-12,0),new Color(.15f,.21f,.23f));
        hud.trail = MakeRect(track,"Damage trail",Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero,new Color(.94f,.74f,.44f));
        hud.fill = MakeRect(track,"Health fill",Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero,new Color(.88f,.30f,.22f));
        hud.shown = hud.delayed = Mathf.Clamp01(boss.HealthFraction); hud.SetFraction(hud.fill,hud.shown); hud.SetFraction(hud.trail,hud.delayed);
        return hud;
    }
    private static RectTransform MakeRect(RectTransform parent,string name,Vector2 min,Vector2 max,Vector2 low,Vector2 high,Color color)
    {
        var go = new GameObject(name,typeof(RectTransform),typeof(Image)); go.transform.SetParent(parent,false); go.layer = parent.gameObject.layer;
        var rt = (RectTransform)go.transform; rt.anchorMin=min; rt.anchorMax=max; rt.offsetMin=low; rt.offsetMax=high;
        var im=go.GetComponent<Image>(); im.color=color; im.raycastTarget=false; return rt;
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
