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

    internal static RectTransform Icon(RectTransform parent, float x, float y, float size)
    {
        var rect = SalvageMenuLayout.Box(parent, "VS Token", x, y, size, size);
        var image = rect.gameObject.AddComponent<RawImage>();
        image.texture = Resources.Load<Texture2D>("VSTokenIcon2");
        // Frame the artwork in a square without stretching its 1536 x 1024 transparent canvas.
        image.uvRect = new Rect(320f / 1536f, 32f / 1024f, 896f / 1536f, 896f / 1024f);
        image.raycastTarget = false;
        return rect;
    }
}
