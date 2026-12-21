using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SalvageMenuLayout;

internal sealed class SupplyMenuView
{
    private readonly SalvageMenuLayout ui;
    private readonly LoadoutCatalog catalog;
    private readonly Action back;
    private LoadoutCatalog.Supply[] supplies;
    private int index;
    private readonly EquipmentDisplay display;
    private readonly TextMeshProUGUI title, stock, price, wallet, description;
#if UNITY_EDITOR
    private int itemResetVersion;
#endif
    private readonly SalvageMenuButton open, backKey, previous, next;
    private readonly CanvasGroup controls;
    private readonly Image flash;
    private readonly Image[] sparks;
    private readonly UnlocksCanvas view;
    private readonly Vector2 center, titleOrigin, stockOrigin, buttonOrigin, buttonSize;
    private readonly string openCaption;
    private LoadoutCatalog.Reward reward;
    private bool revealed, cracked;
    private float age;

    internal SupplyMenuView(SalvageMenuLayout ui, UnlocksCanvas view, LoadoutCatalog catalog, Action back)
    {
        this.ui = ui;
        this.catalog = catalog;
        this.back = back;
        this.view = view;
        ui.Attach(view);
        wallet = view.wallet;
        display = new EquipmentDisplay(view.display);
        title = view.title;
        stock = view.stock;
        description = view.description;
        price = view.price;
        open = ui.Bind(view.open, PullOrContinue);
        backKey = ui.Bind(view.backKey, back);
        previous = ui.Bind(view.previous, () => Browse(-1));
        next = ui.Bind(view.next, () => Browse(1));
        previous.HorizontalStep = next.HorizontalStep = Browse;
        flash = view.flash;
        sparks = view.sparks;
        controls = view.controls;
        var rect = flash.rectTransform;
        center = rect.anchoredPosition + rect.rect.center + view.sparkOffset;
        titleOrigin = title.rectTransform.anchoredPosition;
        stockOrigin = stock.rectTransform.anchoredPosition;
        buttonOrigin = ((RectTransform)open.transform).anchoredPosition;
        buttonSize = ((RectTransform)open.transform).sizeDelta;
        openCaption = open.Caption.text;
    }

    internal void Open()
    {
        ui.Open();
        supplies = catalog.supplies.Where(s => s != null).ToArray();
        index = 0;
        reward = null;
        Refresh(0);
    }

    private void Browse(int direction)
    {
        if (reward != null || supplies.Length < 2) return;
        index = (index + direction + supplies.Length) % supplies.Length;
        Refresh(direction);
    }

    private void Refresh(int direction)
    {
#if UNITY_EDITOR
        itemResetVersion = ProgressionEditorTools.ItemResetVersion;
#endif
        ItemPortraits.StopReveal();
        description.text = "";
        var button = (RectTransform)open.transform;
        button.anchoredPosition = buttonOrigin;
        button.sizeDelta = buttonSize;
        var supply = supplies.Length > 0 ? supplies[index] : null;
        bool itemCrate = supply != null && supply.itemPool != null;
        int remaining = itemCrate ? LoadoutCatalog.RemainingItems(supply).Count :
            supply != null ? catalog.Remaining(supply).Count : 0;
        bool configured = itemCrate ? supply.itemPool.items.Exists(LoadoutCatalog.IsItemReward) :
            supply != null && supply.rewards.Any(r => r != null && r.IsConfigured && Array.IndexOf(catalog.items, r) >= 0);
        bool affordable = supply != null && supply.price >= 0 && VSTokens.Balance >= supply.price;
        title.rectTransform.anchoredPosition = titleOrigin;
        stock.rectTransform.anchoredPosition = stockOrigin;
        title.color = Paper;
        title.text = supply != null ? supply.title : "Supplies";
        stock.text = !configured ? "No stock" : remaining == 0 ? "Collection complete" :
            remaining + (remaining == 1 ? " unlock remaining" : " unlocks remaining");
        price.text = remaining > 0 ? supply.price.ToString("N0") + " VS Tokens" : "";
        price.color = affordable ? Gold : Rust;
        wallet.text = VSTokens.Balance.ToString("N0") + " VS Tokens";
        open.Caption.text = openCaption;
        open.interactable = remaining > 0 && affordable;
        open.SetPalette(open.interactable ? Brass : Ink, open.interactable ? Gold : Edge);
        previous.gameObject.SetActive(supplies.Length > 1);
        next.gameObject.SetActive(supplies.Length > 1);
        var tint = supply != null ? supply.crateTint : Color.white;
        display.Show(catalog.crateArtwork, false, direction, tint: remaining == 0 ? tint * new Color(.65f, .65f, .65f, 1f) : tint);
        WireBrowsing(direction);
    }

    private void WireBrowsing(int direction)
    {
        // Keep horizontal moves browsing even when Open becomes unavailable.
        open.HorizontalStep = backKey.HorizontalStep = Browse;
        var primary = open.interactable ? open :
            supplies.Length < 2 ? backKey : direction < 0 ? previous : next;
        var toBack = new Navigation { mode = Navigation.Mode.Explicit,
            selectOnUp = backKey, selectOnDown = backKey };
        open.navigation = toBack;
        previous.navigation = next.navigation = new Navigation { mode = Navigation.Mode.Explicit,
            selectOnUp = open.interactable ? open : backKey, selectOnDown = backKey };
        backKey.navigation = new Navigation { mode = Navigation.Mode.Explicit,
            selectOnUp = primary, selectOnDown = primary };
        primary.Select();
    }

    private void PullOrContinue()
    {
        if (reward != null)
        {
            if (!controls.interactable) return;
            reward = null;
            Refresh(0);
            return;
        }
        if (supplies.Length == 0) return;
        reward = catalog.Draw(supplies[index]);
        if (reward == null) { Refresh(0); return; }
        age = 0;
        revealed = cracked = false;
        controls.interactable = false;
        title.text = supplies[index].title;
        price.text = stock.text = "";
        wallet.text = VSTokens.Balance.ToString("N0") + " VS Tokens";
        previous.gameObject.SetActive(false);
        next.gameObject.SetActive(false);
        open.gameObject.SetActive(false);
        if (catalog.latchSound != null) AudioManager.Play2D(catalog.latchSound, .72f);
    }

    internal void Tick(float dt)
    {
        ui.Animate(dt);
        display.Tick(dt);
#if UNITY_EDITOR
        if (reward == null && itemResetVersion != ProgressionEditorTools.ItemResetVersion) Refresh(0);
#endif
        if (reward == null) return;
        age += dt;
        int tier = (int)(reward.rarity ?? ItemRarity.Common);
        Color accent = reward.rarity.HasValue ? RunBuildDetails.RarityColor(reward.rarity.Value) : Gold;
        float impact = .63f + tier * .08f;
        if (reward.rarity.HasValue && !cracked && age >= impact - .16f)
        {
            cracked = true;
            var breaks = catalog.breakCrateSounds;
            if (breaks != null && breaks.Length > 0)
            {
                var clip = breaks[UnityEngine.Random.Range(0, breaks.Length)];
                if (clip != null) AudioManager.Play2D(clip, .6f);
            }
        }
        if (age < impact)
        {
            float t = age / impact;
            display.Art.anchoredPosition = new Vector2(Mathf.Sin(t * 45f) * t * (9f + tier * 1.5f), Mathf.Sin(t * Mathf.PI) * 11f);
            display.Art.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * 42f) * t * 5f);
            display.Art.localScale = Vector3.one * (1f + .11f * t);
            flash.color = new Color(accent.r, accent.g, accent.b, t * t * .25f);
            return;
        }
        if (!revealed)
        {
            revealed = true;
            if (reward.rarity.HasValue)
            {
                var texture = ItemPortraits.StartReveal(reward.previewPrefab, catalog.itemRotationSpeed);
                float brightness = catalog.itemBrightness;
                display.Show(texture, tint: new Color(brightness, brightness, brightness, 1f));
                stock.rectTransform.anchoredPosition = view.rewardStock.anchoredPosition;
                title.rectTransform.anchoredPosition = view.rewardTitle.anchoredPosition;
                description.text = reward.description;
                var button = (RectTransform)open.transform;
                button.anchoredPosition = view.continueButton.anchoredPosition;
                button.sizeDelta = view.continueButton.sizeDelta;
            }
            else display.Show(reward.artwork);
            ItemTitle.Set(title, reward.name);
            title.color = accent;
            stock.text = reward.detail;
            var cue = reward.rarity.HasValue ? catalog.ItemCue(reward.rarity.Value) : null;
            if (cue != null) AudioManager.Play2D(cue, .9f);
            else if (catalog.revealSound != null) AudioManager.Play2D(catalog.revealSound, .72f, 1f + tier * .06f);
        }
        float burst = Mathf.Clamp01((age - impact) / .48f);
        float travel = 1f - (1f - burst) * (1f - burst);
        flash.color = new Color(accent.r, accent.g, accent.b, .77f * (1f - travel));
        display.Art.localScale = Vector3.one * (1f + .29f * (1f - travel));
        for (int i = 0; i < sparks.Length; i++)
        {
            float angle = (i + .4f) * 2f * Mathf.PI / sparks.Length;
            var ray = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            sparks[i].rectTransform.anchoredPosition = center + Vector2.Scale(ray, new Vector2(2, 1)) * (30f + travel * (64 + i % 3 * 12));
            sparks[i].rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(ray.y, 2f * ray.x) * Mathf.Rad2Deg);
            Color color = i % 3 == 0 ? Paper : accent;
            color.a = 1f - burst;
            sparks[i].color = color;
        }
        if (burst >= 1f && !controls.interactable)
        {
            if (reward.rarity.HasValue && catalog.choirSound != null)
                AudioManager.Play2D(catalog.choirSound, .38f + .1f * tier);
            controls.interactable = true;
            open.gameObject.SetActive(true);
            open.Caption.text = "Continue";
            open.HorizontalStep = backKey.HorizontalStep = null;
            ui.WireAvailable(open);
        }
    }

    internal void Cancel() { if (controls.interactable) back(); }
    internal void StepFocus(int dir) { if (controls.interactable) ui.StepFocus(dir); }
    internal void Hide() { ItemPortraits.StopReveal(); ui.Hide(); }
    internal void Dispose() { ItemPortraits.StopReveal(); ui.Dispose(); }
}
