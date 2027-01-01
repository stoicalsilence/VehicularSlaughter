#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

internal static class ProgressionEditorTools
{
    private const string Menu = "Tools/Vehicular Slaughter/Progression/";

    [MenuItem(Menu + "Unlock All Maps")]
    private static void UnlockAllMaps()
    {
        PlayerPrefs.SetInt(RunLoadout.UnlockMapsKey, 1);
        PlayerPrefs.Save();
    }

    [MenuItem(Menu + "Reset Unlocks")]
    private static void ResetUnlocks()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:LoadoutItem"))
        {
            var item = AssetDatabase.LoadAssetAtPath<LoadoutItem>(AssetDatabase.GUIDToAssetPath(guid));
            if (item != null) PlayerPrefs.DeleteKey(item.OwnershipKey);
        }
        foreach (LoadoutSlot slot in System.Enum.GetValues(typeof(LoadoutSlot)))
            PlayerPrefs.DeleteKey(RunLoadout.Key(slot));
        PlayerPrefs.DeleteKey(RunLoadout.UnlockMapsKey);
        PlayerPrefs.SetInt(RunLoadout.ForestClearKey, 0);
        ResetUnlockedItems();
    }

    [MenuItem(Menu + "Reset Unlocked Items")]
    private static void ResetUnlockedItems() => SetItemUnlocks(false);

    [MenuItem(Menu + "Unlock All Items")]
    private static void UnlockAllItems() => SetItemUnlocks(true);

    private static void SetItemUnlocks(bool unlock)
    {
        foreach (var guid in AssetDatabase.FindAssets("t:InventoryItemPool"))
        {
            var pool = AssetDatabase.LoadAssetAtPath<InventoryItemPool>(AssetDatabase.GUIDToAssetPath(guid));
            if (pool == null) continue;
            foreach (var item in pool.items)
            {
                if (item == null) continue;
                if (!unlock) PlayerPrefs.DeleteKey(item.OwnershipKey);
                else if (LoadoutCatalog.IsItemReward(item)) PlayerPrefs.SetInt(item.OwnershipKey, 1);
            }
        }
        PlayerPrefs.Save();
        ItemResetVersion++;
    }

    internal static int ItemResetVersion { get; private set; }

    [MenuItem(Menu + "Reset VS Tokens")]
    private static void ResetTokens()
    {
        PlayerPrefs.DeleteKey(VSTokens.Key);
        PlayerPrefs.Save();
    }

    [MenuItem(Menu + "Get 25 VS Tokens")]
    private static void Add25() => VSTokens.Credit(25);

    [MenuItem(Menu + "Get 100 VS Tokens")]
    private static void Add100() => VSTokens.Credit(100);
}
#endif
