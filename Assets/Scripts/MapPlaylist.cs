using UnityEngine;

public sealed class MapPlaylist : ScriptableObject
{
    public const string Folder = "MapMusic/";
    private const string DefaultMapId = "forest";

    [Tooltip("Keep the playlist filename equal to the map's save ID. Empty playlists fall back to Forest.")]
    public AudioClip[] tracks = new AudioClip[0];

    internal static MapPlaylist ForMap(LoadoutItem map)
    {
        // Challenges and direct gameplay scene launches use the default map.
        if (map != null && !string.IsNullOrWhiteSpace(map.saveId) && map.saveId != DefaultMapId)
        {
            var playlist = Resources.Load<MapPlaylist>(Folder + map.saveId);
            if (playlist != null && System.Array.Exists(playlist.tracks, track => track != null))
                return playlist;

            Debug.LogWarning($"No playable music for '{map.saveId}'. Using Forest music.", map);
        }

        return Resources.Load<MapPlaylist>(Folder + DefaultMapId);
    }
}
