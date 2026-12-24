using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class PrinterTile : MonoBehaviour, ISelectHandler
{
    public SalvageMenuButton button;
    public RawImage artwork;
    public TextMeshProUGUI fallback;
    public HUDPanel selection;

    internal ItemDefinition Item { get; private set; }
    private PrinterCanvas menu;

    internal void Bind(PrinterCanvas owner, PlayerInventory.ItemStack stack, Color tint)
    {
        menu = owner;
        Item = stack.definition;
        button.Caption.text = stack.stackCount > 1 ? "×" + stack.stackCount : "";
        selection.accentColor = tint;
        button.onClick.AddListener(() => menu.Choose(this, true));
    }

    public void OnSelect(BaseEventData data)
    {
        if (menu != null) menu.Choose(this, false);
    }

    internal void ShowFallback()
    {
        artwork.enabled = false;
        fallback.gameObject.SetActive(true);
        ItemTitle.Set(fallback, Item.displayName);
    }
}
