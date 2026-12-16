using System.Collections.Generic;
using UnityEngine;

// Keep the confirmed equipment through scene reloads and retries.
public static class RunLoadout
{
    public static LoadoutItem Weapon { get; private set; }
    public static LoadoutItem Vehicle { get; private set; }
    public static LoadoutItem Perk { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    internal static void Reset() { Weapon = Vehicle = Perk = null; }

    internal static string Key(LoadoutSlot slot) => "VS.Loadout.Selected." + slot;

    internal static LoadoutItem Recall(LoadoutSlot slot, List<LoadoutItem> choices)
    {
        string id = PlayerPrefs.GetString(Key(slot), "");
        var saved = choices.Find(item => item != null && item.Owned && item.saveId == id);
        if (saved != null || slot == LoadoutSlot.Perk) return saved;
        return choices.Find(item => item != null && item.Owned);
    }

    internal static bool Confirm(LoadoutItem weapon, LoadoutItem vehicle, LoadoutItem perk)
    {
        if (!Valid(weapon, LoadoutSlot.Weapon) || !Valid(vehicle, LoadoutSlot.Vehicle) ||
            (perk != null && !Valid(perk, LoadoutSlot.Perk))) return false;
        Weapon = weapon;
        Vehicle = vehicle;
        Perk = perk;
        PlayerPrefs.SetString(Key(LoadoutSlot.Weapon), weapon.saveId);
        PlayerPrefs.SetString(Key(LoadoutSlot.Vehicle), vehicle.saveId);
        PlayerPrefs.SetString(Key(LoadoutSlot.Perk), perk != null ? perk.saveId : "");
        PlayerPrefs.Save();
        return true;
    }

    private static bool Valid(LoadoutItem item, LoadoutSlot slot) =>
        item != null && item.IsConfigured && item.slot == slot && item.Owned;
}
