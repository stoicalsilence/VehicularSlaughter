using System.Collections.Generic;
using UnityEngine;

// Keep the confirmed equipment through scene reloads and retries.
public static class RunLoadout
{
    internal const int StepPercent = 25;
    internal const int MinPercent = 50;
    internal const int MaxPercent = 200;
    internal const float MinDifficulty = MinPercent * .01f;
    internal const string DifficultyKey = "VS.Loadout.Difficulty";
    internal static int DifficultyPercent { get; private set; } = 100;
    internal const string BestDifficultyKey = "VS.Loadout.BestClear";
    // A standard clear includes every easier stop. The saved selection alone is not proof of a win.
    internal static int BestClear => PlayerPrefs.GetInt(BestDifficultyKey, 0);
    internal static int UnlockedDifficulty => Mathf.Clamp(BestClear + StepPercent, 100, MaxPercent);
    internal static int SavedDifficulty => Mathf.Clamp(PlayerPrefs.GetInt(DifficultyKey, 100), MinPercent, UnlockedDifficulty);

    public static LoadoutItem Weapon { get; private set; }
    public static LoadoutItem Vehicle { get; private set; }
    public static LoadoutItem Map { get; private set; }
    public static DesertSettings Desert => Map != null ? Map.desert : null;
    internal const string ForestClearKey = "VS.Maps.ForestCleared";
    internal const string UnlockMapsKey = "VS.Maps.UnlockAll";

    internal static bool DesertUnlocked
    {
        get
        {
            if (PlayerPrefs.GetInt(UnlockMapsKey) == 1) return true;
            if (PlayerPrefs.HasKey(ForestClearKey)) return PlayerPrefs.GetInt(ForestClearKey) == 1;
            // Saves from before map selection could only have been earned in the Forest.
            if (BestClear > 0) return true;
            foreach (ChallengeId id in System.Enum.GetValues(typeof(ChallengeId)))
                if (id != ChallengeId.Standard && RunChallenge.Cleared(id)) return true;
            return false;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    internal static void Reset()
    {
        Weapon = Vehicle = Map = null;
        DifficultyPercent = 100;
        RunChallenge.Confirm(ChallengeId.Standard, 0);
    }

    internal static string Key(LoadoutSlot slot) => "VS.Loadout.Selected." + slot;

    internal static LoadoutItem Recall(LoadoutSlot slot, List<LoadoutItem> choices)
    {
        string id = PlayerPrefs.GetString(Key(slot), "");
        var saved = choices.Find(item => item != null && item.Owned && item.saveId == id);
        if (saved != null) return saved;
        return choices.Find(item => item != null && item.Owned);
    }

    internal static bool Confirm(LoadoutItem weapon, LoadoutItem vehicle, LoadoutItem map,
        ChallengeId challenge, int firstClearReward, int difficultyPercent)
    {
        if (challenge == ChallengeId.Standard && difficultyPercent > UnlockedDifficulty) return false;
        if (!Valid(weapon, LoadoutSlot.Weapon) || !Valid(vehicle, LoadoutSlot.Vehicle) ||
            !Valid(map, LoadoutSlot.Map)) return false;
        Weapon = weapon;
        Vehicle = vehicle;
        // Challenges use the default Forest, regardless of the saved map.
        Map = challenge == ChallengeId.Standard ? map : null;
        RunChallenge.Confirm(challenge, firstClearReward);
        DifficultyPercent = challenge == ChallengeId.Standard ? Mathf.Max(difficultyPercent, MinPercent) : 100;

        // A challenge retry uses this equipment, but the next normal run keeps its saved choices.
        if (challenge != ChallengeId.Standard) return true;

        PlayerPrefs.SetInt(DifficultyKey, DifficultyPercent);
        PlayerPrefs.SetString(Key(LoadoutSlot.Weapon), weapon.saveId);
        PlayerPrefs.SetString(Key(LoadoutSlot.Vehicle), vehicle.saveId);
        PlayerPrefs.SetString(Key(LoadoutSlot.Map), map.saveId);
        PlayerPrefs.Save();
        return true;
    }

    private static bool Valid(LoadoutItem item, LoadoutSlot slot) =>
        item != null && item.IsConfigured && item.slot == slot && item.Owned;
}
