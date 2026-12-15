using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SalvageMenuLayout;

internal sealed class RunBuildDetails
{
    private enum Tab { Items, Tarot, Stats }
    private const float ViewWidth = 974f, ViewHeight = 432f, ColumnWidth = 480f;
    private readonly SalvageMenuLayout ui;
    private readonly RunReport report;
    private readonly string backLabel, actionLabel;
    private readonly Action back, primaryAction;
    private bool byRarity;
    private readonly float[] positions = { 1f, 1f, 1f };
    private Tab active;
    private ScrollRect scroll;

    internal RunBuildDetails(SalvageMenuLayout ui, RunReport report, string backLabel, Action back,
        string actionLabel, Action primaryAction)
    {
        this.ui = ui;
        this.report = report;
        this.backLabel = backLabel;
        this.back = back;
        this.actionLabel = actionLabel;
        this.primaryAction = primaryAction;
    }

    internal void Open()
    {
        active = Tab.Items;
        Draw(true);
    }

    private void Show(Tab tab)
    {
        if (tab == active) return;
        positions[(int)active] = scroll.verticalNormalizedPosition;
        active = tab;
        Draw(false);
    }

    private void Sort(bool rarity)
    {
        if (byRarity == rarity) return;
        byRarity = rarity;
        positions[(int)Tab.Items] = 1f;
        Draw(false, true);
    }

    private void Draw(bool animate, bool focusSort = false)
    {
        ui.Begin(1050, 620, animate);
        var r = Plate(ui.Sheet, "Build Details", 0, 0, 1050, 620, Ink, Edge, Rust, 21).rectTransform;
        ui.Label(r, "Build Details", 26, 13, 420, 62, 42, Paper, true);
        Button items = TabButton(r, Tab.Items, 540);
        Button tarot = TabButton(r, Tab.Tarot, 704);
        Button stats = TabButton(r, Tab.Stats, 868);
        Block(r, "Divider", 26, 87, 998, 1, Edge);

        var clip = Block(r, "Build list", 26, 102, ViewWidth, ViewHeight, Color.clear);
        clip.raycastTarget = true;
        var viewport = clip.rectTransform;
        viewport.gameObject.AddComponent<RectMask2D>();
        scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 55f;
        scroll.viewport = viewport;
        var content = Box(viewport, "Content", 0, 0, ViewWidth, ViewHeight);
        scroll.content = content;

        float height;
        if (active == Tab.Stats)
        {
            float left = StatColumn(content, report.Stats.PlayerGroups, 0);
            float right = StatColumn(content, report.Stats.CarGroups, ViewWidth - ColumnWidth);
            height = Mathf.Max(left, right);
        }
        else height = Entries(content, active == Tab.Tarot);
        content.sizeDelta = new Vector2(ViewWidth, Mathf.Max(ViewHeight, height));
        bool overflow = height > ViewHeight;
        if (overflow) AddScrollbar(r);

        Block(r, "Footer", 26, 550, 998, 1, Edge);
        ui.Key(r, backLabel, 26, 564, 211, 42, back, Surface, Edge);
        if (primaryAction != null) ui.Key(r, actionLabel, 248, 564, 135, 42, primaryAction, Brass, Gold);
        Button selected = active == Tab.Items ? items : active == Tab.Tarot ? tarot : stats;
        if (active == Tab.Items && report.Items.Count > 1)
        {
            ui.Label(r, "Sort by", 621, 564, 95, 42, 19, Muted, false, TextAlignmentOptions.MidlineRight);
            var pickup = ui.Key(r, "Pickup order", 731, 564, 158, 42, () => Sort(false),
                byRarity ? Surface : Brass, byRarity ? Edge : Gold, true);
            var rarity = ui.Key(r, "Rarity", 898, 564, 126, 42, () => Sort(true),
                byRarity ? Brass : Surface, byRarity ? Gold : Edge, true);
            if (focusSort) selected = byRarity ? rarity : pickup;
        }
        Canvas.ForceUpdateCanvases();
        scroll.verticalNormalizedPosition = positions[(int)active];
        ui.Wire(0, selected);
    }

    private Button TabButton(RectTransform r, Tab tab, float x)
    {
        bool selected = tab == active;
        return ui.Key(r, tab.ToString(), x, 22, 156, 47, () => Show(tab),
            selected ? Brass : Surface, selected ? Gold : Edge, true);
    }

    private void AddScrollbar(RectTransform parent)
    {
        var rail = Block(parent, "Scroll track", 1008, 102, 16, ViewHeight, Surface);
        rail.raycastTarget = true;
        var slide = Box(rail.rectTransform, "Handle area", 0, 0, 0, 0);
        slide.anchorMin = Vector2.zero;
        slide.anchorMax = Vector2.one;
        slide.offsetMin = new Vector2(3, 0);
        slide.offsetMax = new Vector2(-3, 0);
        var thumb = Block(slide, "Scroll thumb", 0, 0, 0, 0, Cyan);
        thumb.raycastTarget = true;
        var bar = rail.gameObject.AddComponent<Scrollbar>();
        bar.targetGraphic = thumb;
        bar.handleRect = thumb.rectTransform;
        bar.direction = Scrollbar.Direction.BottomToTop;
        bar.navigation = new Navigation { mode = Navigation.Mode.None };
        scroll.verticalScrollbar = bar;
    }

    internal void ReadScrollKeys()
    {
        if (Input.GetKeyDown(KeyCode.PageDown) || Input.GetKeyDown(KeyCode.JoystickButton5)) ScrollPage(-1);
        if (Input.GetKeyDown(KeyCode.PageUp) || Input.GetKeyDown(KeyCode.JoystickButton4)) ScrollPage(1);
    }

    private void ScrollPage(int direction)
    {
        float travel = scroll.content.rect.height - ViewHeight;
        if (travel <= 0f) return;
        scroll.StopMovement();
        scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + direction * (ViewHeight - 48f) / travel);
    }

    private float Entries(RectTransform content, bool cards)
    {
        var list = cards ? report.Tarot : report.Items;
        // OrderByDescending is stable, so ties retain first-pickup order.
        if (!cards && byRarity) list = list.OrderByDescending(entry => entry.Rarity).ToList();
        if (list.Count == 0)
        {
            ui.Label(content, cards ? "No Tarot drawn this run." : "No items collected this run.",
                0, 0, ViewWidth, ViewHeight, 25, Muted, false, TextAlignmentOptions.Center);
            return 0f;
        }
        float y = 0f;
        int columns = cards ? 1 : 2;
        for (int i = 0; i < list.Count; i += columns)
        {
            float height = Entry(content, list[i], 0, y, cards);
            if (!cards && i + 1 < list.Count)
                height = Mathf.Max(height, Entry(content, list[i + 1], ViewWidth - ColumnWidth, y, false));
            y += height + 7f;
        }
        return y - 7f;
    }

    private float Entry(RectTransform parent, RunReport.Entry entry, float x, float y, bool card)
    {
        float width = card ? ViewWidth : ColumnWidth;
        float start = card || entry.ItemArt != null ? 75 : 12;
        float textWidth = width - start - 12;
        var row = Plate(parent, entry.Name, x, y, width, 76, Surface, Edge, card ? Gold : Edge, 6).rectTransform;
        var name = ui.Label(row, entry.Name, start, 4, textWidth - (card ? 0 : 124), 29, 22, card ? Gold : Paper, true);
        name.enableAutoSizing = true;
        name.fontSizeMin = 16;
        name.fontSizeMax = 22;
        if (card)
        {
            var face = Plate(row, "Card face", 8, 5, 51, 77, Brass, Gold, Gold, 3).rectTransform;
            if (entry.Art != null)
            {
                var art = Block(face, "Card artwork", 2, 2, 47, 73, Color.white);
                art.sprite = entry.Art;
                art.preserveAspect = true;
            }
            else ui.Label(face, entry.Detail, 0, 0, 51, 77, 18, Gold, true, TextAlignmentOptions.Center);
        }
        else
        {
            if (entry.ItemArt != null)
            {
                var image = Box(row, "Item artwork", 8, 8, 57, 57).gameObject.AddComponent<RawImage>();
                image.texture = entry.ItemArt;
                image.raycastTarget = false;
            }
            Color rarityColor = entry.Rarity == ItemRarity.Legendary ? new Color32(255, 191, 87, 255)
                : entry.Rarity == ItemRarity.Epic ? new Color32(196, 138, 255, 255)
                : entry.Rarity == ItemRarity.Rare ? new Color32(105, 185, 255, 255)
                : new Color32(166, 179, 187, 255);
            ui.Label(row, entry.Detail, width - 133, 5, 81, 26, 16, rarityColor, false, TextAlignmentOptions.MidlineRight);
            ui.Label(row, "×" + entry.Stacks, width - 52, 4, 41, 28, 22, Gold, true, TextAlignmentOptions.MidlineRight);
        }
        var desc = ui.Label(row, entry.Description, start, 34, textWidth, 32, 18, Muted, false, TextAlignmentOptions.TopLeft);
        float descHeight = Mathf.Ceil(desc.GetPreferredValues(entry.Description ?? "", textWidth, Mathf.Infinity).y);
        desc.rectTransform.sizeDelta = new Vector2(textWidth, descHeight + 2);
        float height = Mathf.Max(card ? 87 : 75, 43 + descHeight);
        row.sizeDelta = new Vector2(width, height);
        return height;
    }

    private float StatColumn(RectTransform content, List<RunStatSnapshot.Group> groups, float x)
    {
        float y = 0;
        foreach (var group in groups)
        {
            Block(content, "Section accent", x, y + 7, 3, 20, Gold);
            ui.Label(content, group.Name, x + 12, y, ColumnWidth - 24, 34, 20, Gold, true);
            y += 37;
            foreach (var stat in group.Rows)
            {
                if (stat.Hidden) continue;
                ui.Label(content, stat.Label, x + 12, y, 230, 28, 19, Paper);
                string current = stat.Number + stat.Unit;
                bool changed = stat.ChangedFrom != null;
                string tint = stat.Improved ? "#9EE6A6" : "#F29489";
                string value = changed ? stat.ChangedFrom + "  ->  <color=" + tint + ">" + current + "</color>" : current;
                var label = ui.Label(content, value, x + 244, y, ColumnWidth - 256, 28, 19,
                    changed ? Muted : Cyan, true, TextAlignmentOptions.MidlineRight);
                label.richText = changed;
                label.enableWordWrapping = false;
                label.enableAutoSizing = true;
                label.fontSizeMin = 14;
                label.fontSizeMax = 19;
                Block(content, "Rule", x, y + 28, ColumnWidth, 1, Surface);
                y += 30;
            }
            y += 10;
        }
        return y;
    }
}
