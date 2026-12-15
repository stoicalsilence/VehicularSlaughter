using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Loadout/Catalog")]
public sealed class LoadoutCatalog : ScriptableObject
{
    [Serializable]
    public sealed class Supply
    {
        public string title;
        public Color crateTint = Color.white;
        [Min(0)] public int price = 5;
        public LoadoutItem[] rewards = new LoadoutItem[0];
    }

    [Tooltip("Loadout order within each slot. Put the default weapon and car first.")]
    public LoadoutItem[] items = new LoadoutItem[0];
    public Supply[] supplies = new Supply[0];
    public Texture2D crateArtwork;
    public AudioClip latchSound, revealSound;

    internal List<LoadoutItem> Choices(LoadoutSlot slot)
    {
        var choices = new List<LoadoutItem>();
        if (slot == LoadoutSlot.Perk) choices.Add(null);
        foreach (var item in items)
            if (item != null && item.slot == slot && item.IsConfigured && !choices.Contains(item))
                choices.Add(item);
        return choices;
    }

    internal List<LoadoutItem> Remaining(Supply supply)
    {
        var available = new List<LoadoutItem>();
        foreach (var item in supply.rewards)
            if (item != null && item.IsConfigured && !item.Owned && Array.IndexOf(items, item) >= 0 && !available.Contains(item))
                available.Add(item);
        return available;
    }

    internal LoadoutItem Draw(Supply supply)
    {
        var available = Remaining(supply);
        if (available.Count == 0 || supply.price < 0) return null;
        var reward = available[UnityEngine.Random.Range(0, available.Count)];
        return VSTokens.TryUnlock(reward, supply.price) ? reward : null;
    }
}
