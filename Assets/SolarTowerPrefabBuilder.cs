using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using System.Linq;

/// <summary>Optional test asset. Does not modify scenes or existing Tarot definitions.</summary>
public static class SolarTowerPrefabBuilder
{
    private const string Root = "Assets/TarotSun";
    private const string Generated = Root + "/Generated";
    [MenuItem("Tools/HUD Library/Create Solar Tower Test Prefab")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Exit Play Mode before creating the prefab."); return; }
        if (!AssetDatabase.IsValidFolder(Root)) { Debug.LogError("Copy the Assets/TarotSun folder into Assets first."); return; }
        if (!AssetDatabase.IsValidFolder(Generated)) AssetDatabase.CreateFolder(Root, "Generated");
        const string prefabPath = Generated + "/SolarTower_Test.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
        {
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Debug.Log("Existing SolarTower_Test preserved. Delete or rename it if you want to generate a new one."); return;
        }
        Shader shader = Shader.Find("Standard");
        if (shader == null) { Debug.LogError("Solar Tower builder requires Built-in Standard shader."); return; }
        Material baseMat = GetMaterial("Armour", new Color(.31f, .35f, .32f), shader, 0f);
        Material darkMat = GetMaterial("Dark metal", new Color(.105f, .135f, .12f), shader, 0f);
        Material goldMat = GetMaterial("Solar trim", new Color(.65f, .41f, .12f), shader, .3f);
        Material lensMat = GetMaterial("Solar lens", new Color(1f, .57f, .13f), shader, 1.5f);
        GameObject root = new GameObject("SolarTower_Test");
        try
        {
            Transform body = Child(root.transform, "Body", Vector3.zero);
            Part(body, "Foundation", PrimitiveType.Cube, new Vector3(0f, .1f, 0f), new Vector3(6f, 1.4f, 6f), baseMat, true);
            Part(body, "Foot", PrimitiveType.Cube, new Vector3(0f, 1f, 0f), new Vector3(4.5f, .8f, 4.5f), darkMat, true);
            Part(body, "Tower armour", PrimitiveType.Cube, new Vector3(0f, 5.4f, 0f), new Vector3(3.2f, 8.5f, 3.2f), baseMat, true);
            for (int i = 0; i < 4; i++)
            {
                var support = Child(body, "Rib " + i, Vector3.zero);
                support.localRotation = Quaternion.Euler(0f, i * 90f, 0f);
                var rib = Part(support, "Buttress", PrimitiveType.Cube, new Vector3(0f, 4.4f, 1.75f), new Vector3(.65f, 7.5f, .6f), darkMat, false);
                rib.transform.localRotation = Quaternion.Euler(6f, 0f, 0f);
                Part(support, "Energy strip", PrimitiveType.Cube, new Vector3(0f, 4.7f, 2.04f), new Vector3(.22f, 4.1f, .08f), goldMat, false);
            }
            Part(body, "Bearing base", PrimitiveType.Cylinder, new Vector3(0f, 9.75f, 0f), new Vector3(4f, .35f, 4f), darkMat, true);
            var yaw = Child(root.transform, "YawPivot", new Vector3(0f, 10.1f, 0f));
            Part(yaw, "Bearing", PrimitiveType.Cylinder, new Vector3(0f, .4f, 0f), new Vector3(3.5f, .4f, 3.5f), baseMat, true);
            var pitch = Child(yaw, "PitchPivot", new Vector3(0f, 2f, 0f));
            Part(pitch, "Head", PrimitiveType.Cube, Vector3.zero, new Vector3(4.2f, 3f, 3.7f), baseMat, true);
            for (int sign = -1; sign <= 1; sign += 2)
                Part(pitch, "Side armour", PrimitiveType.Cube, new Vector3(sign * 2.25f, 0f, -.3f), new Vector3(.5f, 2.65f, 3f), darkMat, true);
            var bezel = Part(pitch, "Emitter housing", PrimitiveType.Cylinder, new Vector3(0f, 0f, 2.05f), new Vector3(2.65f, .35f, 2.65f), darkMat, false);
            bezel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var lens = Part(pitch, "EmissiveCore", PrimitiveType.Cylinder, new Vector3(0f, 0f, 2.42f), new Vector3(1.95f, .12f, 1.95f), lensMat, false);
            lens.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var muzzle = Child(pitch, "BeamOrigin", new Vector3(0f, 0f, 2.65f));
            var aim = Child(root.transform, "AimPoint", new Vector3(0f, 3.5f, 0f));
            // Leave markPoint blank intentionally: collider bounds follow the moving turret head.
            int layer = LayerMask.NameToLayer("Enemy");
            if (layer < 0 && !string.IsNullOrEmpty(LayerMask.LayerToName(7))) layer = 7;
            if (layer < 0) layer = 0;
            bool hasEnemyTag = InternalEditorUtility.tags.Contains("Enemy");
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            { t.gameObject.layer = layer; if (hasEnemyTag) t.gameObject.tag = "Enemy"; }
            // No Rigidbody/HordeEnemy: solid scenery-like colliders and no run-over hooks.
            var structure = root.AddComponent<DestructibleEnemyStructure>();
            var attack = root.AddComponent<SolarTowerAttack>();
            var so = new SerializedObject(structure);
            so.FindProperty("aimPoint").objectReferenceValue = aim;
            string iconPath = Root + "/Art/SolarCompass.png";
            var importer = AssetImporter.GetAtPath(iconPath) as TextureImporter;
            if (importer != null && importer.textureType != TextureImporterType.Sprite)
            { importer.textureType = TextureImporterType.Sprite; importer.alphaIsTransparency = true; importer.mipmapEnabled = false; importer.SaveAndReimport(); }
            so.FindProperty("compassIcon").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(iconPath);
            so.FindProperty("destructionSound").objectReferenceValue = LoadAudio("Solar_Rupture");
            so.ApplyModifiedPropertiesWithoutUndo();
            var ao = new SerializedObject(attack);
            ao.FindProperty("yawPivot").objectReferenceValue = yaw;
            ao.FindProperty("pitchPivot").objectReferenceValue = pitch;
            ao.FindProperty("beamOrigin").objectReferenceValue = muzzle;
            ao.FindProperty("emissiveCore").objectReferenceValue = lens.GetComponent<Renderer>();
            ao.FindProperty("chargeSound").objectReferenceValue = LoadAudio("Solar_Charge");
            ao.FindProperty("beamLoop").objectReferenceValue = LoadAudio("Solar_Beam_Loop");
            ao.FindProperty("cooldownSound").objectReferenceValue = LoadAudio("Solar_Cooldown");
            ao.ApplyModifiedPropertiesWithoutUndo();
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            AssetDatabase.SaveAssets();
            Selection.activeObject = prefab;
            Debug.Log("Solar Tower test prefab created: " + prefabPath + ". Assign it to Effect_Sun. Verify layer/tag and physics collision matrix.", prefab);
        }
        finally { Object.DestroyImmediate(root); }
    }
    private static AudioClip LoadAudio(string name) => AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/" + name + ".wav");
    private static Transform Child(Transform parent, string name, Vector3 pos)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = pos; return go.transform;
    }
    private static GameObject Part(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, bool collider)
    {
        var go = GameObject.CreatePrimitive(type); go.name = name; go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localScale = scale; go.GetComponent<Renderer>().sharedMaterial = mat;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }
    private static Material GetMaterial(string name, Color color, Shader shader, float emission)
    {
        string path = Generated + "/" + name + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;
        mat = new Material(shader); mat.color = color; mat.SetFloat("_Metallic", .25f); mat.SetFloat("_Glossiness", .3f);
        if (emission > 0f) { mat.EnableKeyword("_EMISSION"); mat.SetColor("_EmissionColor", color * emission); }
        AssetDatabase.CreateAsset(mat, path); return mat;
    }
}
