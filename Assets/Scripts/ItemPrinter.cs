using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class ItemPrinter : MonoBehaviour
{
    private static readonly List<ItemPrinter> active = new List<ItemPrinter>();

    [SerializeField, Min(.1f)] private float interactionDistance = 6f;
    [SerializeField, Min(1)] private int maximumUses = 2;
    [SerializeField] private HUDCompassMarker marker;

    [Header("Banked levels per copy")]
    [SerializeField, Min(1)] private int common = 2;
    [SerializeField, Min(1)] private int rare = 4;
    [SerializeField, Min(1)] private int epic = 6;
    [SerializeField, Min(1)] private int legendary = 8;

    private int used;
    internal int Remaining => Mathf.Max(0, maximumUses - used);

    public Animator anim;
    public AnimationClip brokenAnim;

    private void OnEnable() => active.Add(this);
    private void OnDisable() => active.Remove(this);

    internal static ItemPrinter Closest(Vector3 position, out float distanceSquared)
    {
        ItemPrinter closest = null;
        distanceSquared = float.PositiveInfinity;
        foreach (var printer in active)
        {
            if (printer.Remaining == 0) continue;
            float distance = (printer.transform.position - position).sqrMagnitude;
            if (distance > printer.interactionDistance * printer.interactionDistance || distance >= distanceSquared)
                continue;
            closest = printer;
            distanceSquared = distance;
        }
        return closest;
    }

    internal int Cost(ItemRarity rarity)
    {
        switch (rarity)
        {
            case ItemRarity.Legendary: return legendary;
            case ItemRarity.Epic: return epic;
            case ItemRarity.Rare: return rare;
            default: return common;
        }
    }

    internal bool TryPrint(ItemDefinition item, PlayerInventory inventory, PlayerLevelSystem levels)
    {
        if (!isActiveAndEnabled || Remaining == 0 || item == null ||
            !inventory.TryDuplicate(item, levels, Cost(item.rarity))) return false;

        used++;
        if (Remaining == 0 && marker != null) { 
            marker.SetVisible(false);
            anim.Play(brokenAnim.name);
        }
        if (!RunOptions.ReducedMotion)
            transform.DOPunchScale(Vector3.one * .12f, .4f, 6, .6f).SetLink(gameObject);
        return true;
    }
}
