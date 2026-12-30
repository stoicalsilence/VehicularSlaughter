using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class ArenaLightingLooks
{
    private const string MenuRoot = "Tools/Arena Lighting/";
    private const string DayMenu = MenuRoot + "Bleak Day";
    private const string EveningMenu = MenuRoot + "Arizona Evening";
    private const string DesertDay = MenuRoot + "High Desert";
    private const string DesertSunset = MenuRoot + "Desert Sunset";
    private static DesertSettings Desert => AssetDatabase.LoadAssetAtPath<DesertSettings>("Assets/Loadout/Desert Terrain.asset");

    [MenuItem(DesertDay)]
    private static void PreviewDesert() => Apply("High Desert", lighting => lighting.ApplyPreset(Desert.lighting));
    [MenuItem(DesertSunset)]
    private static void PreviewSunset() => Apply("Desert Sunset", lighting => lighting.ApplyPreset(Desert.sunset));
    [MenuItem(DesertDay, true)]
    private static bool CheckDesert() => ValidateDesert(DesertDay, Desert?.lighting);
    [MenuItem(DesertSunset, true)]
    private static bool CheckSunset() => ValidateDesert(DesertSunset, Desert?.sunset);
    private static bool ValidateDesert(string menu, RunLighting.Preset preset)
    {
        Menu.SetChecked(menu, preset?.skybox != null && RenderSettings.skybox == preset.skybox);
        return preset?.skybox != null && ActiveLighting() != null;
    }
    private const string ArenaGuid = "5b474743935a66b4b9f3d79f7f59ed3b";
    [MenuItem(DayMenu)]
    private static void ApplyDay() => Apply("Bleak Day", lighting => lighting.ApplyLook(RunLighting.Look.BleakDay));

    [MenuItem(EveningMenu)]
    private static void ApplyEvening() => Apply("Arizona Evening", lighting => lighting.ApplyLook(RunLighting.Look.ArizonaEvening));

    [MenuItem(DayMenu, true)]
    private static bool ValidateDay() => Validate(DayMenu, RunLighting.Look.BleakDay);

    [MenuItem(EveningMenu, true)]
    private static bool ValidateEvening() => Validate(EveningMenu, RunLighting.Look.ArizonaEvening);

    private static RunLighting ActiveLighting()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != AssetDatabase.GUIDToAssetPath(ArenaGuid)) return null;
        foreach (var root in scene.GetRootGameObjects())
        {
            var lighting = root.GetComponentInChildren<RunLighting>(true);
            if (lighting != null) return lighting;
        }
        return null;
    }

    private static bool Validate(string menu, RunLighting.Look look)
    {
        var lighting = ActiveLighting();
        Menu.SetChecked(menu, lighting != null && RenderSettings.skybox != null
            && RenderSettings.skybox == lighting.SkyboxFor(look));
        return lighting != null && lighting.Sun != null;
    }

    private static void Apply(string name, System.Func<RunLighting, bool> apply)
    {
        var lighting = ActiveLighting();
        if (lighting == null || lighting.Sun == null) return;
        Light sun = lighting.Sun;
        if (!Application.isPlaying)
        {
            // RenderSettings is a native scene object. Resolve the arena's own copy for Undo in additive scenes.
            RenderSettings settings = System.Array.Find(Resources.FindObjectsOfTypeAll<RenderSettings>(),
                obj =>
                {
                    using (var serialized = new SerializedObject(obj))
                        return serialized.FindProperty("m_Sun").objectReferenceValue == sun;
                });
            if (settings == null)
            {
                Debug.LogError("Could not locate the arena's scene lighting settings.");
                return;
            }
            Undo.RecordObjects(new Object[] { settings, sun, sun.transform }, "Apply " + name);
        }

        if (!apply(lighting)) return;

        if (!Application.isPlaying)
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        SceneView.RepaintAll();
    }
}
