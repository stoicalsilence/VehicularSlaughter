#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

internal static class ProgressionEditorTools
{
    private const string Menu = "Tools/Vehicular Slaughter/Progression/";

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
        PlayerPrefs.Save();
    }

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
