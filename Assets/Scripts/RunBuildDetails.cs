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
    private float ViewWidth => scroll.viewport.rect.width;
    private float ViewHeight => scroll.viewport.rect.height;
    private float ColumnWidth => ((RectTransform)ui.Screens.itemRow.transform).rect.width;
    private float RowGap => ui.Screens.buildDetails.rowGap;
    private readonly SalvageMenuLayout ui;
    private readonly RunReport report;
    private readonly string backLabel;
    private readonly Action back;
    private bool byRarity;
    private readonly float[] positions = { 1f, 1f, 1f };
    private Tab active;
    private ScrollRect scroll;

    internal RunBuildDetails(SalvageMenuLayout ui, RunReport report, string backLabel, Action back)
    {
        this.ui = ui;
        this.report = report;
        this.backLabel = backLabel;
        this.back = back;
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
        var view = ui.Begin(ui.Screens.buildDetails, animate);
        TabButton(view.items, Tab.Items);
        TabButton(view.tarot, Tab.Tarot);
        TabButton(view.stats, Tab.Stats);
        scroll = view.scroll;
        var content = scroll.content;
        view.empty.gameObject.SetActive(active == Tab.Items ? report.Items.Count == 0 :
            active == Tab.Tarot && report.Tarot.Count == 0);
        if (active == Tab.Tarot) view.empty.text = "No Tarot drawn this run.";

        float height;
        if (active == Tab.Stats)
        {
            float left = StatColumn(content, report.Stats.PlayerGroups, 0);
            float right = StatColumn(content, report.Stats.CarGroups, ViewWidth - ColumnWidth);
            height = Mathf.Max(left, right);
        }
        else height = Entries(content, active == Tab.Tarot);
        content.sizeDelta = new Vector2(ViewWidth, Mathf.Max(ViewHeight, height));
        var bar = scroll.verticalScrollbar;
        if (height <= ViewHeight)
        {
            scroll.verticalScrollbar = null;
            bar.gameObject.SetActive(false);
        }

        ui.Bind(view.back, back);
        view.back.Caption.text = backLabel;
        Button selected = active == Tab.Items ? view.items : active == Tab.Tarot ? view.tarot : view.stats;
        bool sortable = active == Tab.Items && report.Items.Count > 1;
        view.sortLabel.gameObject.SetActive(sortable);
        view.pickup.gameObject.SetActive(sortable);
        view.rarity.gameObject.SetActive(sortable);
        if (sortable)
        {
            ui.Bind(view.pickup, () => Sort(false)).SetPalette(byRarity ? Surface : Brass, byRarity ? Edge : Gold);
            ui.Bind(view.rarity, () => Sort(true)).SetPalette(byRarity ? Brass : Surface, byRarity ? Gold : Edge);
            if (focusSort) selected = byRarity ? view.rarity : view.pickup;
        }
        Canvas.ForceUpdateCanvases();
        scroll.verticalNormalizedPosition = positions[(int)active];
        ui.Wire(0, selected);
    }

    private void TabButton(SalvageMenuButton button, Tab tab)
    {
        ui.Bind(button, () => Show(tab));
        button.SetPalette(tab == active ? Brass : Surface, tab == active ? Gold : Edge);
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
        if (list.Count == 0) return 0f;
        float y = 0f;
        int columns = cards ? 1 : 2;
        for (int i = 0; i < list.Count; i += columns)
        {
            float height = Entry(content, list[i], 0, y, cards);
            if (!cards && i + 1 < list.Count)
                height = Mathf.Max(height, Entry(content, list[i + 1], ViewWidth - ColumnWidth, y, false));
            y += height + RowGap;
        }
        return y - RowGap;
    }

    internal static Color RarityColor(ItemRarity rarity) =>
        rarity == ItemRarity.Legendary ? new Color32(255, 191, 87, 255)
                : rarity == ItemRarity.Epic ? new Color32(196, 138, 255, 255)
                : rarity == ItemRarity.Rare ? new Color32(105, 185, 255, 255)
                : new Color32(166, 179, 187, 255);

    private float Entry(RectTransform parent, RunReport.Entry entry, float x, float y, bool card)
    {
        RectTransform row;
        TextMeshProUGUI description;
        if (card)
        {
            var view = UnityEngine.Object.Instantiate(ui.Screens.tarotRow, parent, false);
            row = (RectTransform)view.transform;
            view.title.text = entry.Name;
            view.artwork.sprite = entry.Art;
            view.artwork.gameObject.SetActive(entry.Art != null);
            view.numeral.text = entry.Art == null ? entry.Detail : "";
            description = view.description;
        }
        else
        {
            var view = UnityEngine.Object.Instantiate(ui.Screens.itemRow, parent, false);
            row = (RectTransform)view.transform;
            ItemTitle.Set(view.title, entry.Name);
            view.detail.text = entry.Detail;
            view.detail.color = RarityColor(entry.Rarity);
            view.stacks.text = "×" + entry.Stacks;
            description = view.description;
            if (entry.PreviewPrefab != null)
                ItemPortraits.Bind(scroll.viewport, view.artwork, entry.PreviewPrefab, report.PreviewRotationSpeed);
            else
            {
                view.artwork.gameObject.SetActive(false);
                // Reclaim the portrait gutter for text-only entries.
                float inset = row.rect.width - description.rectTransform.offsetMax.x;
                description.rectTransform.offsetMin = new Vector2(inset, description.rectTransform.offsetMin.y);
                view.title.rectTransform.offsetMin = new Vector2(inset, view.title.rectTransform.offsetMin.y);
            }
        }
        row.anchoredPosition = new Vector2(x, -y);
        description.text = entry.Description;
        var rect = description.rectTransform;
        float textHeight = Mathf.Ceil(description.GetPreferredValues(entry.Description ?? "", rect.rect.width, Mathf.Infinity).y);
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, textHeight + 2);
        float height = Mathf.Max(row.rect.height, -rect.anchoredPosition.y + textHeight + 9);
        row.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        return height;
    }

    private float StatColumn(RectTransform content, List<RunStatSnapshot.Group> groups, float x)
    {
        float y = 0;
        foreach (var group in groups)
        {
            var heading = UnityEngine.Object.Instantiate(ui.Screens.statHeading, content, false);
            heading.title.text = group.Name;
            var section = (RectTransform)heading.transform;
            section.anchoredPosition = new Vector2(x, -y);
            y += section.rect.height;
            foreach (var stat in group.Rows)
            {
                if (stat.Hidden) continue;
                var view = UnityEngine.Object.Instantiate(ui.Screens.statRow, content, false);
                var rect = (RectTransform)view.transform;
                rect.anchoredPosition = new Vector2(x, -y);
                view.title.text = stat.Label;
                string current = stat.Number + stat.Unit;
                bool changed = stat.ChangedFrom != null;
                string tint = stat.Improved ? "#9EE6A6" : "#F29489";
                string value = changed ? stat.ChangedFrom + "  ->  <color=" + tint + ">" + current + "</color>" : current;
                view.value.text = value;
                view.value.richText = changed;
                if (changed) view.value.color = Muted;
                y += rect.rect.height;
            }
            y += ui.Screens.buildDetails.sectionGap;
        }
        return y;
    }
}
