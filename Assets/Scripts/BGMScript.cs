
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class BGMScript : MonoBehaviour
{
    private MapPlaylist playlist;

    [Header("Settings")]
    [SerializeField, Min(0f)] private float pauseBetweenTracks = 3f;
    [SerializeField] private bool playOnStart = true;

    private AudioSource audioSource;
    private float baseVolume;
    private float deathMix;
    private bool originalIgnorePause;
    private readonly List<AudioClip> shuffledBag = new List<AudioClip>();

    private AudioClip lastPlayed;
    private Coroutine playbackRoutine;

    [Header("Pause Muffle")]
    [SerializeField] private bool muffleOnPause = true;

    [SerializeField, Range(10f, 22000f)]
    private float normalCutoff = 22000f;

    [SerializeField, Range(10f, 22000f)]
    private float muffledCutoff = 800f;

    [SerializeField, Min(0f)]
    private float muffleTransitionSpeed = 5f;

    private AudioLowPassFilter lowPassFilter;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        baseVolume = audioSource.volume;
        originalIgnorePause = audioSource.ignoreListenerPause;
        lowPassFilter = GetComponent<AudioLowPassFilter>();

        audioSource.playOnAwake = false;
        audioSource.loop = false;

        lowPassFilter.cutoffFrequency = normalCutoff;
        lowPassFilter.lowpassResonanceQ = 1f;
    }

    private void OnEnable()
    {
        RunOptions.MusicChanged += ApplyVolume;
        ApplyVolume();
    }

    private void OnDisable() { RunOptions.MusicChanged -= ApplyVolume; }

    private void ApplyVolume()
    {
        audioSource.volume = baseVolume * RunOptions.MusicVolume * Mathf.Lerp(1f, .16f, deathMix);
    }

    internal void SetDeathMix(float mix)
    {
        deathMix = Mathf.Clamp01(mix);
        audioSource.ignoreListenerPause = deathMix > 0f || originalIgnorePause;
        ApplyVolume();
    }

    private void Start()
    {
        if (playOnStart)
        {
            StartPlaylist();
        }
    }

    private void Update()
    {
        float targetCutoff = muffleOnPause && Time.timeScale == 0f
            ? muffledCutoff
            : normalCutoff;

        if (deathMix > 0f)
            targetCutoff = Mathf.Exp(Mathf.Lerp(Mathf.Log(targetCutoff), Mathf.Log(1100f), deathMix));
        lowPassFilter.cutoffFrequency = Mathf.Lerp(
            lowPassFilter.cutoffFrequency,
            targetCutoff,
            1f - Mathf.Exp(-muffleTransitionSpeed * Time.unscaledDeltaTime)
        );
    }

    public void StartPlaylist()
    {
        if (playbackRoutine != null)
        {
            StopCoroutine(playbackRoutine);
        }

        var selected = MapPlaylist.ForMap(RunLoadout.Map);
        if (playlist != selected)
        {
            playlist = selected;
            shuffledBag.Clear();
        }

        playbackRoutine = StartCoroutine(PlaybackLoop());
    }

    public void StopPlaylist()
    {
        if (playbackRoutine != null)
        {
            StopCoroutine(playbackRoutine);
            playbackRoutine = null;
        }

        audioSource.Stop();
    }

    private IEnumerator PlaybackLoop()
    {
        while (true)
        {
            AudioClip nextTrack = GetNextTrack();

            if (nextTrack == null)
            {
                Debug.LogWarning("BGMScript: No valid soundtracks found.");
                playbackRoutine = null;
                yield break;
            }

            lastPlayed = nextTrack;

            audioSource.clip = nextTrack;
            audioSource.Play();

            // Wait until the current track has finished.
            while (audioSource.isPlaying)
            {
                yield return null;
            }

            // Wait before starting the next track.
            if (pauseBetweenTracks > 0f)
            {
                yield return new WaitForSecondsRealtime(pauseBetweenTracks);
            }
        }
    }

    private AudioClip GetNextTrack()
    {
        // Refill the bag when all tracks have been played.
        if (shuffledBag.Count == 0)
        {
            RefillBag();
        }

        if (shuffledBag.Count == 0)
        {
            return null;
        }

        // Take the next track from the shuffled bag.
        int lastIndex = shuffledBag.Count - 1;
        AudioClip selectedTrack = shuffledBag[lastIndex];

        shuffledBag.RemoveAt(lastIndex);

        return selectedTrack;
    }

    private void RefillBag()
    {
        shuffledBag.Clear();

        if (playlist == null) return;
        foreach (AudioClip track in playlist.tracks)
        {
            if (track != null && !shuffledBag.Contains(track))
                shuffledBag.Add(track);
        }

        // Fisher-Yates shuffle.
        for (int i = shuffledBag.Count - 1; i > 0; i--)
        {
            int randomIndex = Random.Range(0, i + 1);

            AudioClip temp = shuffledBag[i];
            shuffledBag[i] = shuffledBag[randomIndex];
            shuffledBag[randomIndex] = temp;
        }

        // Prevent repeating the previous cycle's final track.
        // Tracks are taken from the end of the list.
        if (shuffledBag.Count > 1 &&
            shuffledBag[shuffledBag.Count - 1] == lastPlayed)
        {
            AudioClip temp = shuffledBag[0];
            shuffledBag[0] = shuffledBag[shuffledBag.Count - 1];
            shuffledBag[shuffledBag.Count - 1] = temp;
        }
    }
}
