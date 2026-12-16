using UnityEngine;
using UnityEngine.UI;

internal static class VSTokens
{
    internal const int KillsPerToken = 50;
    internal const int VictoryBonus = 10;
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
