using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Selected Tarot artwork, in selection order. Not an active-effect dashboard.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public sealed class HUDTarotStatus : MonoBehaviour
{
    // Existing installer references retained.
    [SerializeField] private TarotEncounterDirector director;
    [SerializeField] private TMP_FontAsset font;
    [Header("Collection layout (Canvas units)")]
    [SerializeField, Min(1f)] private float panelWidth = 336f;
    [SerializeField, Range(3,6)] private int cardsPerRow = 5;
    [SerializeField, Min(0f)] private float gap = 6f;
    [SerializeField, Min(12f)] private float cardWidth = 48f;
    [SerializeField, Min(18f)] private float cardHeight = 76f;
    [Header("Presentation")]
    [SerializeField] private Color gold = new Color32(213,195,154,255);
    [SerializeField, Range(0f,.2f)] private float entryPunch = .08f;
    [SerializeField] private bool hideDuringTarotSelection = true;
    [SerializeField] private HUDParticleBurst particles;

    private sealed class Slot
    {
        public TarotCardDefinition card;
        public RectTransform rect;
        public CanvasGroup group;
        public Image art;
        public TextMeshProUGUI fallback;
        public float age;
    }
    private const float EntryDuration = .36f;
    private readonly List<Slot> slots = new List<Slot>(8);
    private RectTransform root;
    private CanvasGroup visibility;
    private int shown;
    private bool ready, dirty = true, animate;

    private void Awake()
    {
        root = (RectTransform)transform;
        visibility = GetComponent<CanvasGroup>();
        if(visibility == null) visibility = gameObject.AddComponent<CanvasGroup>();
        visibility.blocksRaycasts = false;
        visibility.interactable = false;
        if(director == null) director = FindObjectOfType<TarotEncounterDirector>();
        if(director == null)
        {
            Debug.LogError("Tarot collection: Assign the encounter director.", this);
            enabled = false;
            return;
        }
        if(font == null) font = TMP_Settings.defaultFontAsset;
        if(particles != null)
        {
            particles.raycastTarget = false;
            particles.transform.SetAsLastSibling();
        }
        ready = true;
    }

    private void OnEnable()
    {
        if(director != null)
        {
            director.CardSelected += OnSelected;
            director.RunReset += Clear;
        }
        dirty = true;
    }

    private void OnDisable()
    {
        if(director != null)
        {
            director.CardSelected -= OnSelected;
            director.RunReset -= Clear;
        }
        if(particles != null) particles.Clear();
        // Keep existing slots so re-enabling a HUD doesn't replay acquisition FX.
        FinishAnimations();
        dirty = true;
    }

    private void OnSelected(TarotCardDefinition card, bool preview)
    {
        if(!preview) dirty = true;
    }

    private void Clear()
    {
        shown = 0;
        animate = false;
        dirty = true;
        foreach(var slot in slots)
        {
            slot.card = null;
            slot.rect.gameObject.SetActive(false);
        }
        if(particles != null) particles.Clear();
    }

    private void Update()
    {
        if(!ready || director == null) return;
        bool hidden = hideDuringTarotSelection && director.IsOpen;
        float alpha = hidden ? 0f : 1f;
        if(visibility.alpha != alpha) visibility.alpha = alpha;
        if(hidden) return;
        // O(1) idle check, also recovers if an event subscriber threw or the HUD was disabled.
        if(dirty || shown != director.SelectedCardCount) Sync();
        if(!animate) return;
        animate = false;
        float dt = Mathf.Min(.1f, Time.unscaledDeltaTime);
        for(int i = 0; i < shown; i++)
        {
            Slot slot = slots[i];
            if(slot.age >= EntryDuration) continue;
            slot.age = Mathf.Min(EntryDuration, slot.age + dt);
            float t = slot.age / EntryDuration;
            slot.group.alpha = Mathf.Clamp01(t * 4f);
            slot.rect.localScale = Vector3.one * (Mathf.Lerp(.91f, 1f, t) + entryPunch * Mathf.Sin(t * Mathf.PI));
            if(slot.age < EntryDuration) animate = true;
            else { slot.group.alpha = 1f; slot.rect.localScale = Vector3.one; }
        }
    }

    private void Sync()
    {
        dirty = false;
        int count = director.SelectedCardCount;
        // Handle a reset that occurred while this HUD was disabled (including same-length histories).
        bool rebuilding = shown > count;
        for(int i = 0; !rebuilding && i < shown; i++)
            if(slots[i].card != director.GetSelectedCard(i)) rebuilding = true;
        if(rebuilding) Clear();
        dirty = false;
        int previous = shown;
        int columns = Mathf.Clamp(cardsPerRow,3,6);
        float availableWidth = Mathf.Max(columns,panelWidth);
        float spacing = Mathf.Clamp(gap,0f,(availableWidth-columns)/(columns-1));
        float width = Mathf.Max(1f,Mathf.Min(cardWidth,(availableWidth-(columns-1)*spacing)/columns));
        float height = Mathf.Max(1f,cardHeight) * width / Mathf.Max(1f,cardWidth);
        for(int i = 0; i < count; i++)
        {
            Slot slot;
            if(i >= slots.Count) { slot = CreateSlot(); slots.Add(slot); }
            else slot = slots[i];
            TarotCardDefinition card = director.GetSelectedCard(i);
            slot.card = card;
            slot.rect.gameObject.SetActive(card != null);
            slot.rect.sizeDelta = new Vector2(width,height);
            slot.rect.anchoredPosition = new Vector2(-(i%columns)*(width+spacing),-(i/columns)*(height+spacing));
            if(card == null) continue;
            Sprite art = card.hudSprite;
            slot.art.sprite = art;
            slot.art.color = art != null ? Color.white : new Color(.075f,.085f,.06f,1f);
            if(slot.fallback != null)
            {
                slot.fallback.gameObject.SetActive(art == null);
                slot.fallback.text = art == null ? card.numeral : string.Empty;
            }
            if(i >= previous)
            {
                slot.age = 0f;
                slot.group.alpha = 0f;
                slot.rect.localScale = Vector3.one * .91f;
                animate = true;
                if(particles != null && !rebuilding) particles.Emit(slot.rect,true);
            }
        }
        for(int i = count; i < slots.Count; i++) slots[i].rect.gameObject.SetActive(false);
        shown = count;
        if(particles != null) particles.transform.SetAsLastSibling();
    }

    private Slot CreateSlot()
    {
        var slot = new Slot();
        var go = new GameObject("Selected Tarot", typeof(RectTransform), typeof(CanvasRenderer));
        go.layer = gameObject.layer;
        slot.rect = (RectTransform)go.transform;
        slot.rect.SetParent(root,false);
        slot.rect.anchorMin = slot.rect.anchorMax = slot.rect.pivot = Vector2.one;
        slot.rect.localScale = Vector3.one;
        slot.group = go.AddComponent<CanvasGroup>();
        slot.group.interactable = false;
        slot.group.blocksRaycasts = false;
        slot.art = go.AddComponent<Image>();
        slot.art.raycastTarget = false;
        slot.art.preserveAspect = true;
        // Only used when no front-face sprite was assigned.
        if(font != null)
        {
            var label = new GameObject("Missing artwork fallback",typeof(RectTransform),typeof(CanvasRenderer));
            label.layer = go.layer;
            var r = (RectTransform)label.transform;
            r.SetParent(slot.rect,false);
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
            slot.fallback = label.AddComponent<TextMeshProUGUI>();
            slot.fallback.font = font;
            slot.fallback.fontSize = 20f;
            slot.fallback.enableAutoSizing = true;
            slot.fallback.fontSizeMin = 9f;
            slot.fallback.fontSizeMax = 20f;
            slot.fallback.color = gold;
            slot.fallback.alignment = TextAlignmentOptions.Center;
            slot.fallback.raycastTarget = false;
        }
        return slot;
    }

    private void FinishAnimations()
    {
        animate = false;
        foreach(var slot in slots)
        {
            slot.age = EntryDuration;
            slot.group.alpha = 1f;
            slot.rect.localScale = Vector3.one;
        }
    }
}
