using UnityEngine;

// Values are persisted in completion keys and serialized on the Challenges prefab.
public enum ChallengeId
{
    Standard = 0, JustAGuy = 1, AwMan = 2, Armless = 3, Columbus = 4,
    HillClimb = 5, Fate = 6, Gambling = 7, Short = 8, Long = 9, Bruh = 10, ZergRush = 11
}

[System.Flags]
public enum ItemRequirement { None = 0, Vehicle = 1, Gun = 2, Regen = 4 }

internal static class RunChallenge
{
    internal static ChallengeId Active { get; private set; }
    private static int firstClear;
    internal static bool OnFoot => Active == ChallengeId.JustAGuy;
    internal static bool Armless => Active == ChallengeId.Armless;
    internal static bool NoRegen => Active == ChallengeId.AwMan;
    internal static bool Gambling => Active == ChallengeId.Gambling;
    internal static float EnemyHealth => Active == ChallengeId.ZergRush ? 1f / 3f : 1f;
    // Reduce rewards from the extra enemies without changing the first-clear bonus.
    internal static float XPRate => Active == ChallengeId.ZergRush ? .5f : 1f;
    internal static float CrateDropRate => Active == ChallengeId.ZergRush ? .5f : 1f;
    internal static bool Fate => Active == ChallengeId.Fate;

    // Like equipment, the confirmed rules survive retries, never a new play session.
    internal static void Confirm(ChallengeId id, int reward)
    {
        Active = id;
        firstClear = Mathf.Max(0, reward);
    }

    private static string Key(ChallengeId id) => "VS.Challenge." + (int)id;
    internal static bool Cleared(ChallengeId id) => PlayerPrefs.GetInt(Key(id)) == 1;

    internal static void ResetProgress()
    {
        foreach (ChallengeId id in System.Enum.GetValues(typeof(ChallengeId)))
            if (id != ChallengeId.Standard) PlayerPrefs.DeleteKey(Key(id));
    }

    internal static int CreditVictory()
    {
        // Only the final boss reaches this path, including during challenges.
        if (RunLoadout.Desert == null)
            PlayerPrefs.SetInt(RunLoadout.ForestClearKey, 1);
        int bonus = 0;
        if (Active == ChallengeId.Standard)
        {
            if (RunLoadout.DifficultyPercent > RunLoadout.BestClear)
                PlayerPrefs.SetInt(RunLoadout.BestDifficultyKey, RunLoadout.DifficultyPercent);
        }
        else if (!Cleared(Active))
        {
            PlayerPrefs.SetInt(Key(Active), 1);
            bonus = firstClear;
        }
        // Save the completion and wallet together, before Last Stand starts.
        VSTokens.Credit((long)VSTokens.VictoryBonus + bonus);
        return bonus;
    }

    internal static bool Allows(PlayerStatToModify stat)
    {
        if (Armless && stat >= PlayerStatToModify.GunDamagePerPellet && stat <= PlayerStatToModify.GunPierces)
            return false;
        if (OnFoot && (stat == PlayerStatToModify.RadioRepositionCooldown || stat == PlayerStatToModify.RadioRespawnCooldown))
            return false;
        return !NoRegen || stat != PlayerStatToModify.HPRegeneration;
    }

    internal static bool Allows(ItemDefinition item)
    {
        if (!OnFoot && !Armless && !NoRegen) return true;
        ItemRequirement excluded = OnFoot ? ItemRequirement.Vehicle : Armless ? ItemRequirement.Gun : ItemRequirement.Regen;
        if ((item.requires & excluded) != 0) return false;
        if (item.statModifiers != null)
            foreach (var mod in item.statModifiers)
                if (mod != null && (mod.target == ItemStatTarget.Player ? !Allows(mod.playerStat) : OnFoot))
                    return false;
        return true;
    }
}
