// Optional helper for Unity Built-in / URP. Select the pack root in Project.
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class TarotV2PrefabBuilder
{
    private static readonly string[] Cards = {
        "blank", "chariot", "death", "emperor", "empress", "fool",
        "high_priestess", "lovers", "magician", "world",
        "lovers_rings", "magician_hand", "death_scythe", "emperor_throne"
    };

    [MenuItem("Assets/Tarot/Build V2 Textured Card Prefabs")]
    public static void Build()
    {
        string root = AssetDatabase.GetAssetPath(Selection.activeObject);
        if (!AssetDatabase.IsValidFolder(root) ||
            !AssetDatabase.IsValidFolder(root + "/models") ||
            !AssetDatabase.IsValidFolder(root + "/textures"))
        {
            Debug.LogError("Select the tarot_unity_v2 folder in the Project window.");
            return;
        }
        var pipeline = GraphicsSettings.currentRenderPipeline;
        bool urp = pipeline != null && pipeline.GetType().Name.Contains("Universal");
        if (pipeline != null && !urp)
        {
            Debug.LogError("This helper supports Built-in and URP only. Assign materials manually for other pipelines.");
            return;
        }
        Shader shader = Shader.Find(urp ? "Universal Render Pipeline/Unlit" : "Unlit/Texture");
        if (shader == null) { Debug.LogError("Tarot unlit shader not found."); return; }
        EnsureFolder(root, "UnityMaterials");
        EnsureFolder(root, "Prefabs");
        string matPath = root + "/UnityMaterials/";
        var backTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(root + "/textures/back.png");
        if (backTexture == null) { Debug.LogError("Missing back.png"); return; }
        var back = MakeMaterial(matPath + "Tarot_Back.mat", shader, backTexture, Color.white);
        var edgeShader = urp ? shader : Shader.Find("Unlit/Color");
        if (edgeShader == null) { Debug.LogError("Edge shader not found."); return; }
        var edge = MakeMaterial(matPath + "Tarot_Edge.mat", edgeShader, Texture2D.whiteTexture,
            new Color(0.28f, 0.27f, 0.22f, 1f));
        int created = 0;
        foreach (string card in Cards)
        {
            string prefabPath = root + "/Prefabs/" + card + ".prefab";
            if (AssetDatabase.LoadMainAssetAtPath(prefabPath) != null) continue;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(root + "/models/" + card + ".obj");
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(root + "/textures/" + card + ".png");
            if (model == null || texture == null) { Debug.LogWarning("Missing model or texture: " + card); continue; }
            var front = MakeMaterial(matPath + "Tarot_" + card + "_Front.mat", shader, texture, Color.white);
            var instance = UnityEngine.Object.Instantiate(model);
            instance.name = card;
            try
            {
                var renderer = instance.GetComponentInChildren<MeshRenderer>(true);
                var filter = renderer != null ? renderer.GetComponent<MeshFilter>() : null;
                if (filter == null || filter.sharedMesh == null || filter.sharedMesh.subMeshCount != 3)
                {
                    Debug.LogWarning("Expected three submeshes on " + card + ". Assign materials manually.");
                    continue;
                }
                // Resolve slots by imported names when possible. The OBJ groups
                // otherwise occur in front, back, edge order.
                var imported = renderer.sharedMaterials;
                var mats = new Material[3];
                int matched = 0;
                for (int i = 0; i < 3 && i < imported.Length; i++)
                {
                    if (imported[i] == null) continue;
                    string n = imported[i].name.ToLowerInvariant();
                    if (n.Contains("front")) mats[i] = front;
                    else if (n.Contains("back")) mats[i] = back;
                    else if (n.Contains("edge")) mats[i] = edge;
                    if (mats[i] != null) matched++;
                }
                if (matched != 3 || mats[0] == mats[1] || mats[0] == mats[2] || mats[1] == mats[2])
                {
                    mats = new[] { front, back, edge };
                    Debug.LogWarning("Using OBJ group order for " + card + "; verify front/back in the prefab preview.");
                }
                renderer.sharedMaterials = mats;
                PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
                created++;
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Tarot: created " + created + " prefabs. Existing assets were left untouched.");
    }

    private static void EnsureFolder(string root, string name)
    {
        if (!AssetDatabase.IsValidFolder(root + "/" + name)) AssetDatabase.CreateFolder(root, name);
    }

    private static Material MakeMaterial(string path, Shader shader, Texture2D texture, Color color)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;
        var material = new Material(shader);
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
        if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }
}
