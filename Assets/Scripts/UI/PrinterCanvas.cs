using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class PrinterCanvas : MenuCanvas
{
    public SalvageMenuButton confirm, decline;
    [Tooltip("Common, Rare, Epic, Legendary")]
    public SalvageMenuButton[] tabs;
    public TextMeshProUGUI uses, itemName, description, cost, balance, empty;
    public RectTransform viewport;
    public PrinterGrid gridPrefab;
    public HUDPanel preview;
    public HUDRewardAtmosphere atmosphere;
    public AudioClip openSound, browseSound;

    private readonly PrinterGrid[] pages = new PrinterGrid[4];
    private readonly List<PlayerInventory.ItemStack>[] itemsByRarity = new List<PlayerInventory.ItemStack>[4];
    private PrinterGrid grid;
    private ItemPrinter printer;
    private PlayerInventory inventory;
    private PlayerLevelSystem levels;
    private SalvageMenuLayout layout;
    private ItemPortraits portraits;
    private int index;
    private int staticControls;
    internal ItemDefinition Selected => grid.Selected != null ? grid.Selected.Item : null;

    internal void Open(SalvageMenuLayout ui, ItemPrinter source, PlayerInventory items,
        PlayerLevelSystem bank, System.Action print, System.Action cancel)
    {
        layout = ui;
        printer = source;
        inventory = items;
        levels = bank;
        int largest = 0;
        int firstPrintable = itemsByRarity.Length;
        for (int i = 0; i < itemsByRarity.Length; i++)
            itemsByRarity[i] = new List<PlayerInventory.ItemStack>();
        foreach (var stack in items.OwnedItems)
        {
            if (stack.stackCount <= 0 || !items.IsAvailableInRun(stack.definition)) continue;
            var group = itemsByRarity[(int)stack.definition.rarity];
            group.Add(stack);
            if (!stack.definition.AtStackLimit(stack.stackCount))
                firstPrintable = Mathf.Min(firstPrintable, (int)stack.definition.rarity);
            largest = Mathf.Max(largest, group.Count);
        }

        // Sliding pages can be visible together, sharing one portrait camera.
        if (largest > 0)
            portraits = ItemPortraits.StartGrid(viewport, items.OwnedItems.Count, items.PreviewRotationSpeed);

        // Fit once per visit so the page controls stay under the pointer when switching.
        var dialog = (RectTransform)page.transform;
        float unused = viewport.rect.height - gridPrefab.RequiredHeight(viewport.rect.width, largest);
        if (unused > 0) dialog.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, dialog.rect.height - unused);
        for (int i = 0; i < tabs.Length; i++)
        {
            int target = i;
            layout.Bind(tabs[i], () => ShowPage(target, target.CompareTo(index)));
            tabs[i].HorizontalStep = direction => Step(direction);
        }
        layout.Bind(confirm, print);
        layout.Bind(decline, cancel);
        staticControls = layout.Count;
        UpdateTotals();
        ShowPage(firstPrintable < tabs.Length ? firstPrintable : (int)ItemRarity.Common, 0, GamepadInput.Active);
        if (openSound != null) AudioManager.Play2D(openSound, .35f);
    }

    private void UpdateTotals()
    {
        uses.text = $"Uses remaining: {printer.Remaining}";
        balance.text = $"Banked levels: {levels.BankedLevels}";
    }

    internal void Browse()
    {
        if (Input.GetKeyDown(KeyCode.PageUp) || Input.GetKeyDown(KeyCode.JoystickButton4))
            Step(-1, true);
        else if (Input.GetKeyDown(KeyCode.PageDown) || Input.GetKeyDown(KeyCode.JoystickButton5))
            Step(1, true);
        else if (Input.mouseScrollDelta.y > 0)
            Step(-1);
        else if (Input.mouseScrollDelta.y < 0)
            Step(1);
        else if (Input.GetKeyDown(KeyCode.Tab))
            layout.StepFocus(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1);
        else if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null &&
            (GamepadInput.Active || Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.RightArrow) ||
             Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.DownArrow)))
            FocusPage(true);
    }

    // Bumpers go straight to the remembered item. Moving along the tabs keeps tab focus.
    private void Step(int direction, bool focusItem = false) =>
        ShowPage((index + direction + pages.Length) % pages.Length, direction, focusItem);

    private void FocusPage(bool preferItem)
    {
        if (preferItem && grid.Selected != null) grid.Selected.button.Select();
        else tabs[index].Select();
    }

    private void ShowPage(int target, int direction, bool focusItem = false)
    {
        if (grid != null && target == index)
        {
            FocusPage(true);
            return;
        }
        if (grid != null) grid.Slide(false, direction);
        index = target;
        var rarity = (ItemRarity)index;
        Color tint = RunBuildDetails.RarityColor(rarity);
        for (int i = 0; i < tabs.Length; i++)
        {
            Color color = RunBuildDetails.RarityColor((ItemRarity)i);
            tabs[i].Caption.color = i == index ? SalvageMenuLayout.Ink : color;
            tabs[i].SetPalette(i == index ? color : SalvageMenuLayout.Ink,
                i == index ? SalvageMenuLayout.Paper : SalvageMenuLayout.Edge);
        }
        if (pages[index] == null)
        {
            pages[index] = Instantiate(gridPrefab, viewport, false);
            pages[index].Populate(this, itemsByRarity[index], tint, portraits);
        }
        grid = pages[index];
        grid.Slide(true, direction);
        bool hasItems = itemsByRarity[index].Count > 0;
        bool canSelect = grid.Printable.Count > 0;
        int price = printer.Cost(rarity);
        bool affordable = price <= levels.BankedLevels;
        cost.text = $"Cost: {price} banked levels";
        cost.color = affordable ? SalvageMenuLayout.Gold : SalvageMenuLayout.Rust;
        confirm.interactable = canSelect && affordable;
        confirm.SetPalette(confirm.interactable ? SalvageMenuLayout.Brass : SalvageMenuLayout.Surface,
            confirm.interactable ? SalvageMenuLayout.Gold : SalvageMenuLayout.Edge);
        confirm.Caption.color = confirm.interactable ? SalvageMenuLayout.Paper : SalvageMenuLayout.Muted;
        preview.accentColor = tint;
        preview.Refresh();
        empty.gameObject.SetActive(!hasItems);
        itemName.gameObject.SetActive(canSelect);
        description.gameObject.SetActive(canSelect);
        atmosphere.Begin(tint, hasItems && !RunOptions.ReducedMotion, 20, .04f, .4f, !RunOptions.ReducedMotion);

        layout.ForgetControlsAfter(staticControls);
        foreach (var tile in grid.Printable) layout.Track(tile.button);
        grid.Wire(tabs[index], ActionButton);
        if (canSelect) Choose(grid.Selected ?? grid.Printable[0], false);
        else WireNavigation();
        FocusPage(focusItem);
        if (direction != 0 && browseSound != null) AudioManager.Play2D(browseSound, .35f);
    }

    private SalvageMenuButton ActionButton => confirm.interactable ? confirm : decline;

    internal void Choose(PrinterTile tile, bool activate)
    {
        if (!tile.button.IsInteractable()) return;
        if (grid.Selected != null) grid.Selected.selection.enabled = false;
        grid.Selected = tile;
        tile.selection.enabled = true;
        ItemTitle.Set(itemName, tile.Item.displayName);
        description.text = inventory.OfferDescription(tile.Item).Replace("\n\n", "\n");
        WireNavigation();
        if (activate && confirm.interactable) confirm.Select();
    }

    private void WireNavigation()
    {
        var tab = tabs[index];
        var selected = grid.Selected != null ? grid.Selected.button : null;
        var header = new Navigation { mode = Navigation.Mode.Explicit,
            selectOnDown = selected ?? decline, selectOnUp = ActionButton };
        foreach (var button in tabs) button.navigation = header;
        var footer = new Navigation { mode = Navigation.Mode.Explicit,
            selectOnUp = selected ?? tab, selectOnDown = tab,
            selectOnLeft = decline, selectOnRight = decline };
        confirm.navigation = footer;
        footer.selectOnLeft = footer.selectOnRight = ActionButton;
        decline.navigation = footer;
    }

    internal void Printed()
    {
        UpdateTotals();
        atmosphere.Shockwave(grid.Selected.artwork.rectTransform, .35f, 1f, preview.accentColor);
    }
}
