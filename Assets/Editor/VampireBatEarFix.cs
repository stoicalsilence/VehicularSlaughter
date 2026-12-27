using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.ProBuilder;

// The preview was converted to ProBuilder before the second ear patch was added.
// Update only that version, retaining the hand-edited teeth and prefab references.
internal static class VampireBatEarFix
{
    private const string Path = "Assets/Prefabs/Previews/Vampire Bat.prefab";

    [InitializeOnLoadMethod]
    private static void Schedule() => EditorApplication.delayCall += Apply;

    private static void Apply()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
        var original = prefab != null ? prefab.GetComponent<ProBuilderMesh>() : null;
        if (original == null || original.vertexCount != 624 || original.faceCount != 158)
            return;

        var root = PrefabUtility.LoadPrefabContents(Path);
        try
        {
            var mesh = root.GetComponent<ProBuilderMesh>();
            var points = mesh.positions.ToList();
            var uv = mesh.textures.ToList();
            var faces = mesh.faces.ToList();
            // The dark inset on the left ear occupies six quads, vertices 48 through 71.
            const int start = 48, end = 72;
            var patch = faces.Where(f => f.indexes.All(i => i >= start && i < end)).ToArray();
            if (patch.Length != 6 || points[start] != new Vector3(-.4575f, -.6825f, -.1125f))
                return;

            // The ears already meet the outer edges in X. Bring their fronts to Z = -0.26.
            for (int i = 0; i < points.Count; ++i)
                if (points[i].y <= -.455f && Mathf.Abs(points[i].z) < .13f)
                    points[i] += Vector3.back * .145f;

            int offset = points.Count - start;
            for (int i = start; i < end; ++i)
            {
                var p = points[i];
                points.Add(new Vector3(-p.x, p.y, p.z));
                uv.Add(uv[i]);
            }
            foreach (var face in patch)
            {
                var copy = new Face(face);
                copy.ShiftIndexes(offset);
                copy.Reverse();
                faces.Add(copy);
            }

            mesh.positions = points;
            mesh.textures = uv;
            mesh.faces = faces;
            mesh.sharedVertices = SharedVertex.GetSharedVerticesWithPositions(points);
            mesh.ToMesh();
            mesh.Refresh();
            PrefabUtility.SaveAsPrefabAsset(root, Path);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
