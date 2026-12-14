using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SalvageMenuLayout;

internal sealed class LoadoutMenuView
{
    private readonly SalvageMenuLayout ui;
    private readonly LoadoutCatalog catalog;
    private readonly Action back, launch;
    private readonly List<LoadoutItem>[] choices = new List<LoadoutItem>[3];
    private readonly LoadoutItem[] equipped = new LoadoutItem[3];
    private readonly SalvageMenuButton[] slots = new SalvageMenuButton[3];
    private readonly TextMeshProUGUI[] captions = new TextMeshProUGUI[3];
    private readonly string[] slotNames = { "Weapon", "Vehicle", "Perk" };
    private EquipmentDisplay display;
    private TextMeshProUGUI name, notes, position;
    private SalvageMenuButton previous, next, deploy, backKey;
    private int slot, index;

    internal LoadoutMenuView(SalvageMenuLayout ui, LoadoutCatalog catalog, Action back, Action launch)
    {
        this.ui = ui;
        this.catalog = catalog;
        this.back = back;
        this.launch = launch;
    }

    internal void Open()
    {
        ui.Open();
        ui.Begin(968, 550);
        var page = Plate(ui.Sheet, "Loadout", 0, 0, 968, 550, Ink, Edge, Gold).rectTransform;
        ui.Label(page, "Loadout", 29, 9, 400, 68, 46, Paper, true);
        Block(page, "Header rule", 29, 80, 910, 1, Edge);
        for (int i = 0; i < slots.Length; i++)
        {
            int row = i;
            choices[i] = catalog.Choices((LoadoutSlot)i);
            equipped[i] = RunLoadout.Recall((LoadoutSlot)i, choices[i]);
            slots[i] = ui.Key(page, slotNames[i], 29, 103 + i * 95, 250, 81, () => SelectSlot(row), Surface, Edge);
            var rect = (RectTransform)slots[i].transform;
            captions[i] = rect.GetComponentInChildren<TextMeshProUGUI>();
            captions[i].rectTransform.anchoredPosition = new Vector2(18, -28);
            captions[i].rectTransform.sizeDelta = new Vector2(214, 43);
            captions[i].enableAutoSizing = true;
            captions[i].fontSizeMin = 14;
            captions[i].fontSizeMax = 23;
            ui.Label(rect, slotNames[i].ToUpperInvariant(), 18, 7, 210, 25, 15, Muted, true);
            slots[i].HorizontalStep = dir => { if (slot != row) SelectSlot(row); Browse(dir); };
        }
        display = new EquipmentDisplay(ui, page, 300, 103, 639, 197);
        previous = ui.Key(page, "<", 312, 179, 41, 47, () => Browse(-1), Surface, Edge, true);
        next = ui.Key(page, ">", 886, 179, 41, 47, () => Browse(1), Surface, Edge, true);
        position = ui.Label(page, "", 718, 305, 217, 46, 16, Muted, false, TextAlignmentOptions.MidlineRight);
        name = ui.Label(page, "", 301, 305, 413, 46, 32, Gold, true);
        notes = ui.Label(page, "", 304, 355, 622, 111, 21, Paper, false, TextAlignmentOptions.TopLeft);
        notes.enableAutoSizing = true;
        notes.fontSizeMin = 14;
        notes.fontSizeMax = 21;
        Block(page, "Footer rule", 29, 473, 910, 1, Edge);
        backKey = ui.Key(page, "Back", 29, 489, 146, 44, back, Surface, Edge);
        deploy = ui.Key(page, "Start run", 737, 489, 202, 44, Deploy, Brass, Gold, true);
        SelectSlot(0);
        slots[0].Select();
    }

    private void WireNavigation()
    {
        ui.WireAvailable(null);
        // Vertical movement follows the equipment rail into the footer.
        for (int i = 0; i < slots.Length; i++)
        {
            var nav = slots[i].navigation;
            nav.selectOnDown = i == 2 ? (deploy.interactable ? deploy : backKey) : slots[i + 1];
            nav.selectOnUp = i == 0 ? backKey : slots[i - 1];
            slots[i].navigation = nav;
        }
    }

    private void SelectSlot(int value)
    {
        slot = value;
        index = Mathf.Max(0, choices[slot].IndexOf(equipped[slot]));
        Refresh(0);
    }

    private void Browse(int dir)
    {
        var list = choices[slot];
        if (list.Count <= 1) return;
        index = (index + dir + list.Count) % list.Count;
        var item = list[index];
        if (item == null || item.Owned) equipped[slot] = item;
        Refresh(dir);
    }

    private void Refresh(int dir)
    {
        var list = choices[slot];
        var item = list.Count > 0 ? list[index] : null;
        bool locked = item != null && !item.Owned;
        display.Show(item != null ? item.artwork : null, locked, dir, locked ? "?" : "—");
        previous.gameObject.SetActive(list.Count > 1);
        next.gameObject.SetActive(list.Count > 1);
        position.text = list.Count > 1 ? (index + 1) + " / " + list.Count : "";
        name.text = locked ? "Locked" : item == null ? "Empty" : item.displayName;
        name.color = locked || item == null ? Muted : Gold;
        notes.text = !locked && item != null ? Bullets(item.notes) : "";
        for (int i = 0; i < slots.Length; i++)
        {
            captions[i].text = equipped[i] != null ? equipped[i].displayName : "Empty";
            slots[i].SetPalette(i == slot ? Brass : Surface, i == slot ? Gold : Edge);
        }
        deploy.interactable = equipped[0] != null && equipped[1] != null && !locked;
        deploy.SetPalette(deploy.interactable ? Brass : Ink, deploy.interactable ? Gold : Edge);
        WireNavigation();
    }

    private static string Bullets(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var lines = text.Split('\n');
        var result = new System.Text.StringBuilder();
        foreach (string line in lines)
        {
            var entry = line.Trim();
            if (entry.Length == 0) continue;
            if (result.Length > 0) result.Append('\n');
            result.Append("•  ").Append(entry);
        }
        return result.ToString();
    }

    private void Deploy()
    {
        if (!deploy.interactable || !RunLoadout.Confirm(equipped[0], equipped[1], equipped[2])) return;
        var group = ui.Sheet.GetComponent<CanvasGroup>();
        group.interactable = group.blocksRaycasts = false;
        launch();
    }

    internal void Tick(float dt) { ui.Animate(dt); display.Tick(dt); }
    internal void StepFocus(int dir) => ui.StepFocus(dir);
    internal void Hide() => ui.Hide();
    internal void Dispose() => ui.Dispose();
}
