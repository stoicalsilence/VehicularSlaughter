using UnityEngine;
/// <summary>Only attached to an airborne shell with an incoming sound. Follows the existing scaled pause.</summary>
public sealed class MoonMortarPauseAudio : MonoBehaviour
{
    private AudioSource source;
    private bool paused;
    internal void Bind(AudioSource s) { source=s; }
    private void Update()
    {
        if (source == null) return;
        if (Time.timeScale <= 0f && !paused && source.isPlaying) { source.Pause(); paused=true; }
        else if (Time.timeScale > 0f && paused) { source.UnPause(); paused=false; }
    }
}
