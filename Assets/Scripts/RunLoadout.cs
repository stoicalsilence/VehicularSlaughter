using System.Collections.Generic;
using UnityEngine;

// Keep the confirmed equipment through scene reloads and retries.
public static class RunLoadout
{
    internal const int MinPercent = 50;
    internal const int MaxPercent = 200;
    internal const float MinDifficulty = MinPercent * .01f;
    internal const string DifficultyKey = "VS.Loadout.Difficulty";
    internal static int DifficultyPercent { get; private set; } = 100;
    internal static int SavedDifficulty => PlayerPrefs.GetInt(DifficultyKey, 100);

    public static LoadoutItem Weapon { get; private set; }
    public static LoadoutItem Vehicle { get; private set; }
    public static LoadoutItem Perk { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    internal static void Reset()
    {
        Weapon = Vehicle = Perk = null;
        DifficultyPercent = 100;
        RunChallenge.Confirm(ChallengeId.Standard, 0);
    }

    internal static string Key(LoadoutSlot slot) => "VS.Loadout.Selected." + slot;

    internal static LoadoutItem Recall(LoadoutSlot slot, List<LoadoutItem> choices)
    {
        string id = PlayerPrefs.GetString(Key(slot), "");
        var saved = choices.Find(item => item != null && item.Owned && item.saveId == id);
        if (saved != null || slot == LoadoutSlot.Perk) return saved;
        return choices.Find(item => item != null && item.Owned);
    }

    internal static bool Confirm(LoadoutItem weapon, LoadoutItem vehicle, LoadoutItem perk,
        ChallengeId challenge, int firstClearReward, int difficultyPercent)
    {
        if (!Valid(weapon, LoadoutSlot.Weapon) || !Valid(vehicle, LoadoutSlot.Vehicle) ||
            (perk != null && !Valid(perk, LoadoutSlot.Perk))) return false;
        Weapon = weapon;
        Vehicle = vehicle;
        Perk = perk;
        RunChallenge.Confirm(challenge, firstClearReward);
        DifficultyPercent = challenge == ChallengeId.Standard ? Mathf.Clamp(difficultyPercent, MinPercent, MaxPercent) : 100;

        // A challenge retry uses this equipment, but the next normal run keeps its saved choices.
        if (challenge != ChallengeId.Standard) return true;

        PlayerPrefs.SetInt(DifficultyKey, DifficultyPercent);
        PlayerPrefs.SetString(Key(LoadoutSlot.Weapon), weapon.saveId);
        PlayerPrefs.SetString(Key(LoadoutSlot.Vehicle), vehicle.saveId);
        PlayerPrefs.SetString(Key(LoadoutSlot.Perk), perk != null ? perk.saveId : "");
        PlayerPrefs.Save();
        return true;
    }

    private static bool Valid(LoadoutItem item, LoadoutSlot slot) =>
        item != null && item.IsConfigured && item.slot == slot && item.Owned;
}
