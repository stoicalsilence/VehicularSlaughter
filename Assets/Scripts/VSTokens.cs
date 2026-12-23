using UnityEngine;
using UnityEngine.UI;

internal static class VSTokens
{
    internal const int KillsPerToken = 50;
    private const int BaseVictoryBonus = 15;
    // Freeze rates at deployment. Mid-run difficulty changes affect combat only.
    internal static int KillRatePercent => RunChallenge.Active == ChallengeId.ZergRush ? 50 : RunLoadout.DifficultyPercent;
    internal static int VictoryBonus => (BaseVictoryBonus * RunLoadout.DifficultyPercent + 50) / 100;

    // Apply the rate before rounding down. The animation uses the inverse, rounded up.
    internal static long ForKills(long kills, int rate) => kills * rate / (KillsPerToken * 100);
    internal static long KillsForTokens(long tokens, int rate) => (tokens * KillsPerToken * 100 + rate - 1) / rate;
    internal static string Multiplier(int rate) => (rate * .01f).ToString("0.##") + "x";

    internal const string Key = "VS.TokenBalance";
    internal static long Balance => long.TryParse(PlayerPrefs.GetString(Key, "0"), out var value) ? value : 0L;
    // The wallet is first created by a positive credit, including in older saves.
    internal static bool HasEarned => PlayerPrefs.HasKey(Key);

    internal static bool TryUnlock(string ownershipKey, int price)
    {
        long balance = Balance;
        if (string.IsNullOrEmpty(ownershipKey) || PlayerPrefs.GetInt(ownershipKey) == 1 || price < 0 || balance < price) return false;
        if (price > 0) PlayerPrefs.SetString(Key, (balance - price).ToString());
        PlayerPrefs.SetInt(ownershipKey, 1);
        PlayerPrefs.Save();
        return true;
    }

    internal static void Credit(long amount)
    {
        if (amount <= 0) return;
        PlayerPrefs.SetString(Key, (Balance + amount).ToString());
        PlayerPrefs.Save();
    }
}
