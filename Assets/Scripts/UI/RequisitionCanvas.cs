using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class RequisitionCanvas : MenuCanvas
{
    [System.Serializable]
    public sealed class Card
    {
        public SalvageMenuButton button;
        public HUDPanel ribbon;
        public TextMeshProUGUI rarity, title, description;
        public RawImage portrait;
        public HUDRewardAtmosphere atmosphere;
        public HUDRewardShine shine;
    }

    public Card[] cards;
    public TextMeshProUGUI balance, rerollCost;
    public SalvageMenuButton reroll;
    public AudioClip openSound, rerollSound, rareSound, epicSound, legendarySound;

    private SalvageMenuLayout layout;
    private RequisitionTerminal terminal;
    private PlayerInventory inventory;
    private PlayerLevelSystem levels;
    private System.Action finish;
    private float readyAt;
    private SalvageMenuButton lastCard;

    internal void Open(SalvageMenuLayout ui, RequisitionTerminal source, PlayerInventory items,
        PlayerLevelSystem bank, System.Action onClaim)
    {
        layout = ui;
        terminal = source;
        inventory = items;
        levels = bank;
        finish = onClaim;
        lastCard = cards[0].button;
        for (int i = 0; i < cards.Length; i++)
        {
            int index = i;
            layout.Bind(cards[i].button, () => Claim(index));
        }
        layout.Bind(reroll, Reroll);
        Reveal(openSound);
    }

    private void Reveal(AudioClip sound)
    {
        readyAt = Time.unscaledTime + .28f;
        var offers = terminal.Offers;
        var tier = offers[0].rarity;
        Color tint = RunBuildDetails.RarityColor(tier);
        bool animate = !RunOptions.ReducedMotion;
        var portraits = ItemPortraits.StartOffers((RectTransform)page.transform, inventory.PreviewRotationSpeed);

        balance.text = $"Banked levels: {levels.BankedLevels}";
        rerollCost.text = terminal.Cost == 1 ? "Restock cost: 1 banked level" : $"Restock cost: {terminal.Cost} banked levels";
        reroll.interactable = terminal.CanReroll && levels.BankedLevels >= terminal.Cost;
        reroll.SetPalette(reroll.interactable ? SalvageMenuLayout.Brass : SalvageMenuLayout.Surface,
            reroll.interactable ? SalvageMenuLayout.Gold : SalvageMenuLayout.Edge);
        reroll.Caption.color = reroll.interactable ? SalvageMenuLayout.Gold : SalvageMenuLayout.Muted;
        rerollCost.color = reroll.interactable ? SalvageMenuLayout.Paper : SalvageMenuLayout.Muted;

        for (int i = 0; i < cards.Length; i++)
        {
            Card card = cards[i];
            card.button.gameObject.SetActive(i < offers.Length);
            if (i >= offers.Length) continue;
            var item = offers[i];
            ItemTitle.Set(card.title, item.displayName);
            card.description.text = inventory.OfferDescription(item);
            HUDItemDiscovery.StyleRarityChip(card.ribbon, card.rarity, tier, tint);
            card.button.SetPalette(SalvageMenuLayout.Ink, Color.Lerp(SalvageMenuLayout.Edge, tint, .48f), tint);
            portraits.BindOffer(card.portrait, item);
            card.atmosphere.Begin(tint, animate, 22, .095f, .52f, animate);
            if (animate)
            {
                var art = card.portrait.rectTransform;
                art.DOKill();
                art.localScale = Vector3.one * .55f;
                art.DOScale(1f, .28f).SetEase(Ease.OutBack).SetDelay(i * .05f).SetUpdate(true).SetLink(gameObject);
                card.shine.Play(tint, .18f, .44f + i * .07f);
            }

            card.button.navigation = new Navigation {
                mode = Navigation.Mode.Explicit,
                selectOnLeft = cards[(i + offers.Length - 1) % offers.Length].button,
                selectOnRight = cards[(i + 1) % offers.Length].button,
                selectOnDown = reroll.interactable ? reroll : null
            };
        }
        reroll.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = lastCard };
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(GamepadInput.Active ? lastCard.gameObject : null);
        if (sound != null) AudioManager.Play2D(sound, .35f);
        var cue = tier == ItemRarity.Legendary ? legendarySound : tier == ItemRarity.Epic ? epicSound :
            tier == ItemRarity.Rare ? rareSound : null;
        if (cue != null) AudioManager.Play2D(cue, .45f);
    }

    internal void Browse()
    {
        if (Input.GetKeyDown(KeyCode.Tab))
            layout.StepFocus(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1);
        else if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null &&
            (GamepadInput.Active || Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.RightArrow) ||
             Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.DownArrow)))
            lastCard.Select();

        // Remember the column so moving down to Restock and back up doesn't jump sideways.
        var selected = EventSystem.current?.currentSelectedGameObject;
        if (selected == null || selected == lastCard.gameObject || selected == reroll.gameObject) return;
        for (int i = 0; i < terminal.Offers.Length; i++)
        {
            if (selected != cards[i].button.gameObject) continue;
            lastCard = cards[i].button;
            var navigation = reroll.navigation;
            navigation.selectOnUp = lastCard;
            reroll.navigation = navigation;
            break;
        }
    }

    private void Reroll()
    {
        if (Time.unscaledTime >= readyAt && terminal.TryReroll(inventory, levels))
            Reveal(rerollSound);
    }

    private void Claim(int index)
    {
        if (Time.unscaledTime < readyAt || !terminal.TryClaim(index, inventory)) return;
        Card card = cards[index];
        Color tint = card.ribbon.borderColor;
        card.atmosphere.Shockwave(card.portrait.rectTransform, .35f, 1f, tint);
        if (!RunOptions.ReducedMotion)
        {
            card.shine.Play(tint, .38f, .32f);
            card.button.transform.DOPunchScale(Vector3.one * .055f, .3f, 4).SetUpdate(true).SetLink(gameObject);
        }
        if (inventory.takeItemSound != null) AudioManager.Play2D(inventory.takeItemSound, .8f);
        finish();
    }
}
