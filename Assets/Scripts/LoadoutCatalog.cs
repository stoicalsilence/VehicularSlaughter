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
        [Tooltip("Assign the inventory pool to draw locked items from it instead of equipment.")]
        public InventoryItemPool itemPool;
        public LoadoutItem[] rewards = new LoadoutItem[0];
    }

    [Tooltip("Loadout order within each slot. Put the default weapon, car and map first.")]
    public LoadoutItem[] items = new LoadoutItem[0];
    public Supply[] supplies = new Supply[0];
    public Texture2D crateArtwork;
    public AudioClip latchSound, revealSound;
    [Header("Item reveal")]
    public AudioClip[] breakCrateSounds;
    public AudioClip getCommonSound, getRareSound, getEpicSound, getLegendarySound;
    public AudioClip choirSound;
    public float itemRotationSpeed = 25f;

    internal void ResetProgress()
    {
        foreach (var item in items)
            if (item != null) PlayerPrefs.DeleteKey(item.OwnershipKey);
        foreach (var supply in supplies)
        {
            if (supply == null || supply.itemPool == null) continue;
            foreach (var item in supply.itemPool.items)
                if (item != null) PlayerPrefs.DeleteKey(item.OwnershipKey);
        }
        foreach (LoadoutSlot slot in Enum.GetValues(typeof(LoadoutSlot)))
            PlayerPrefs.DeleteKey(RunLoadout.Key(slot));
        PlayerPrefs.DeleteKey(RunLoadout.DifficultyKey);
        PlayerPrefs.DeleteKey(RunLoadout.BestDifficultyKey);
        PlayerPrefs.DeleteKey(RunLoadout.ForestClearKey);
        PlayerPrefs.DeleteKey(RunLoadout.UnlockMapsKey);
        RunLoadout.Reset();
        RunChallenge.ResetProgress();
        PlayerPrefs.DeleteKey(FirstRunHints.SeenKey);
        PlayerPrefs.DeleteKey(VSTokens.Key);
        PlayerPrefs.Save();
    }

    internal AudioClip ItemCue(ItemRarity rarity)
    {
        switch (rarity)
        {
            case ItemRarity.Legendary: return getLegendarySound;
            case ItemRarity.Epic: return getEpicSound;
            case ItemRarity.Rare: return getRareSound;
            default: return getCommonSound;
        }
    }

    [Range(.25f, 1f)] public float itemBrightness = 1f;

    internal List<LoadoutItem> Choices(LoadoutSlot slot)
    {
        var choices = new List<LoadoutItem>();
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

    internal sealed class Reward
    {
        internal readonly string name, detail, description;
        internal readonly GameObject previewPrefab;
        internal readonly Texture artwork;
        internal readonly ItemRarity? rarity;

        internal Reward(LoadoutItem item)
        {
            name = item.displayName;
            detail = item.slot + " unlocked";
            artwork = item.artwork;
        }

        internal Reward(ItemDefinition item)
        {
            name = item.displayName;
            detail = item.rarity + " item unlocked";
            description = item.description;
            previewPrefab = item.previewPrefab;
            rarity = item.rarity;
        }
    }

    internal static bool IsItemReward(ItemDefinition item) =>
        item != null && !item.unlockedByDefault && !string.IsNullOrEmpty(item.unlockId) &&
        !string.IsNullOrWhiteSpace(item.displayName);

    internal static List<ItemDefinition> RemainingItems(Supply supply) =>
        supply.itemPool.items.FindAll(item => IsItemReward(item) && !item.Unlocked);

    internal int RemainingCount(Supply supply) =>
        supply.itemPool != null ? RemainingItems(supply).Count : Remaining(supply).Count;

    internal bool CanSpendTokens(long balance)
    {
        foreach (var supply in supplies)
            if (supply != null && supply.price > 0 && supply.price <= balance && RemainingCount(supply) > 0)
                return true;
        return false;
    }

    internal Reward Draw(Supply supply)
    {
        if (supply.itemPool != null)
        {
            var itemsLeft = RemainingItems(supply);
            if (itemsLeft.Count == 0) return null;
            var item = itemsLeft[UnityEngine.Random.Range(0, itemsLeft.Count)];
            return VSTokens.TryUnlock(item.OwnershipKey, supply.price) ? new Reward(item) : null;
        }
        var available = Remaining(supply);
        if (available.Count == 0 || supply.price < 0) return null;
        var reward = available[UnityEngine.Random.Range(0, available.Count)];
        return VSTokens.TryUnlock(reward.OwnershipKey, supply.price) ? new Reward(reward) : null;
    }
}
