using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

// Keep each row centered, including a partial last row. Fit the full page without scrolling.
[RequireComponent(typeof(CanvasGroup))]
public sealed class PrinterGrid : LayoutGroup
{
    [Min(1)] public float tileSize = 68;
    [Min(0)] public float gap = 9;
    public PrinterTile tilePrefab;

    internal readonly List<PrinterTile> Printable = new List<PrinterTile>();
    internal PrinterTile Selected { get; set; }
    private int columns;
    private float size;

    internal void Populate(PrinterCanvas owner, List<PlayerInventory.ItemStack> items, Color tint, ItemPortraits portraits)
    {
        // Keep printable tiles contiguous for row navigation, preserving order within each group.
        foreach (var stack in items.OrderBy(s => s.definition.AtStackLimit(s.stackCount)))
        {
            var tile = Instantiate(tilePrefab, transform, false);
            tile.Bind(owner, stack, tint);
            portraits.BindTile(tile);
            if (tile.button.interactable) Printable.Add(tile);
        }
    }

    private int Columns(float width) =>
        Mathf.Max(1, Mathf.FloorToInt((width - padding.horizontal + gap) / (tileSize + gap)));

    internal float RequiredHeight(float width, int count)
    {
        int rows = Mathf.Max(1, Mathf.CeilToInt(count / (float)Columns(width)));
        return padding.vertical + rows * (tileSize + gap) - gap;
    }

    public override void CalculateLayoutInputVertical() { }

    public override void SetLayoutHorizontal()
    {
        float width = rectTransform.rect.width - padding.horizontal;
        float height = rectTransform.rect.height - padding.vertical;
        columns = Columns(rectTransform.rect.width);
        int rows = Mathf.CeilToInt(rectChildren.Count / (float)columns);
        size = Mathf.Min(tileSize, (width + gap) / columns - gap);
        if (rows > 0) size = Mathf.Max(1f, Mathf.Min(size, (height + gap) / rows - gap));
        for (int i = 0; i < rectChildren.Count; i++)
        {
            int rowCount = Mathf.Min(columns, rectChildren.Count - i / columns * columns);
            float left = GetStartOffset(0, rowCount * (size + gap) - gap);
            SetChildAlongAxis(rectChildren[i], 0, left + i % columns * (size + gap), size);
        }
    }

    public override void SetLayoutVertical()
    {
        int rows = Mathf.CeilToInt(rectChildren.Count / (float)columns);
        float top = GetStartOffset(1, rows * (size + gap) - gap);
        for (int i = 0; i < rectChildren.Count; i++)
            SetChildAlongAxis(rectChildren[i], 1, top + i / columns * (size + gap), size);
    }

    internal void Wire(Selectable tab, Selectable action)
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate(rectTransform);
        for (int i = 0; i < Printable.Count; i++)
        {
            int rowStart = i / columns * columns;
            int rowEnd = Mathf.Min(rowStart + columns, Printable.Count) - 1;
            Printable[i].button.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnLeft = Printable[i == rowStart ? rowEnd : i - 1].button,
                selectOnRight = Printable[i == rowEnd ? rowStart : i + 1].button,
                selectOnUp = rowStart == 0 ? tab : Nearest(i, rowStart - columns),
                selectOnDown = rowEnd == Printable.Count - 1 ? action : Nearest(i, rowEnd + 1)
            };
        }
    }

    private Selectable Nearest(int index, int start)
    {
        float x = Printable[index].transform.localPosition.x;
        int best = start;
        for (int i = start + 1; i < Mathf.Min(start + columns, Printable.Count); i++)
            if (Mathf.Abs(Printable[i].transform.localPosition.x - x) < Mathf.Abs(Printable[best].transform.localPosition.x - x))
                best = i;
        return Printable[best].button;
    }

    internal void Slide(bool incoming, int direction)
    {
        rectTransform.DOKill();
        gameObject.SetActive(true);
        var group = GetComponent<CanvasGroup>();
        group.interactable = group.blocksRaycasts = incoming;
        if (RunOptions.ReducedMotion || direction == 0)
        {
            rectTransform.anchoredPosition = Vector2.zero;
            gameObject.SetActive(incoming);
            return;
        }
        float offset = direction * rectTransform.rect.width;
        if (incoming) rectTransform.anchoredPosition = Vector2.right * offset;
        rectTransform.DOAnchorPosX(incoming ? 0f : -offset, .23f)
            .SetEase(Ease.OutCubic).SetUpdate(true).OnComplete(() => gameObject.SetActive(incoming));
    }

    protected override void OnDestroy()
    {
        rectTransform.DOKill();
        base.OnDestroy();
    }
}
