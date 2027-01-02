using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(LoadoutItem))]
[CanEditMultipleObjects]
public sealed class MapPlaylistEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        if (serializedObject.isEditingMultipleObjects) return;
        var map = (LoadoutItem)target;
        if (map.slot != LoadoutSlot.Map) return;

        if (string.IsNullOrWhiteSpace(map.saveId) ||
            map.saveId.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
        {
            EditorGUILayout.HelpBox("Enter a valid map save ID to set up music.", MessageType.Info);
            return;
        }

        string path = "Assets/Resources/" + MapPlaylist.Folder + map.saveId + ".asset";
        var playlist = AssetDatabase.LoadAssetAtPath<MapPlaylist>(path);
        if (!GUILayout.Button(playlist ? "Open Music Playlist" : "Create Music Playlist")) return;

        if (!playlist)
        {
            if (System.IO.File.Exists(path))
            {
                Debug.LogError($"Another asset already exists at {path}.", map);
                return;
            }
            playlist = CreateInstance<MapPlaylist>();
            AssetDatabase.CreateAsset(playlist, path);
        }
        Selection.activeObject = playlist;
    }
}
