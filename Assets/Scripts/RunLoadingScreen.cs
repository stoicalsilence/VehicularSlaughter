using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using static SalvageMenuLayout;

// Owns the transition so the overlay survives the menu being unloaded.
internal sealed class RunLoadingScreen : MonoBehaviour
{
    private LoadingCanvas view;
    private CanvasGroup fade;
    private float displayedProgress;
    private AudioSource music;

    internal static void Begin(LoadingCanvas prefab, AudioSource menuMusic)
    {
        var canvas = Instantiate(prefab);
        DontDestroyOnLoad(canvas.gameObject);
        var screen = canvas.GetComponent<RunLoadingScreen>();
        screen.view = canvas;
        screen.fade = canvas.fade;
        screen.fade.alpha = 0f;
        screen.music = menuMusic;
        if (menuMusic != null) menuMusic.transform.SetParent(canvas.transform, true);
        screen.StartCoroutine(screen.LoadRun());
    }

    private IEnumerator LoadRun()
    {
        yield return FadeTo(1f, .2f);
        Coroutine musicFade = music != null ? StartCoroutine(FadeMusic()) : null;
        // Render the opaque overlay before beginning any scene work.
        yield return null;

#if UNITY_EDITOR
        // In Unity 2020 Play Mode, a cold scene transition can leave prefab
        // components unresolved in Awake and the playlist unloaded on retry.
        // Resolve direct dependencies while the loading overlay is visible.
        foreach (var path in UnityEditor.AssetDatabase.GetDependencies("Assets/Scenes/testsce.unity", false))
        {
            if (path.EndsWith(".prefab", System.StringComparison.OrdinalIgnoreCase))
                UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
            else if (path.StartsWith("Assets/Audio/Music/", System.StringComparison.OrdinalIgnoreCase))
                UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }
#endif
        var load = SceneManager.LoadSceneAsync("testsce", LoadSceneMode.Single);
        load.allowSceneActivation = false;
        float progress = 0f;
        while (load.progress < .9f)
        {
            progress = Mathf.MoveTowards(progress, load.progress, Time.unscaledDeltaTime);
            SetProgress(progress);
            yield return null;
        }

        SetProgress(.9f);
        yield return null;
        load.allowSceneActivation = true;
        while (!load.isDone) yield return null;

        // sceneLoaded precedes Start. Keep covering terrain generation and the first gameplay frame.
        yield return null;
        yield return null;
        SetProgress(1f);
        yield return FadeTo(0f, .25f);
        fade.blocksRaycasts = false;
        // A fast load can reveal gameplay while the last part of the music fades out.
        if (musicFade != null) yield return musicFade;
        Destroy(gameObject);
    }

    private IEnumerator FadeMusic()
    {
        float volume = music.volume;
        yield return new WaitForSecondsRealtime(.6f);
        float age = 0f;
        while (age < 1f && music != null)
        {
            // Scene activation can stall a frame. Avoid skipping the audible fade when it resumes.
            age += Mathf.Min(Time.unscaledDeltaTime, .1f);
            music.volume = volume * (1f - Mathf.SmoothStep(0f, 1f, age));
            yield return null;
        }
        if (music != null) music.Stop();
    }

    private void SetProgress(float progress)
    {
        displayedProgress = Mathf.Clamp01(progress);
        Update();
    }

    private void Update()
    {
        if (view == null) return;
        var segments = view.segments;
        int filled = Mathf.FloorToInt(displayedProgress * segments.Length);
        Color pulse = Color.Lerp(Brass, Gold, .65f + .35f * Mathf.Sin(Time.unscaledTime * 5f));
        for (int i = 0; i < segments.Length; i++)
            if (segments[i] != null)
                segments[i].color = i < filled ? Gold : i == filled ? pulse : Surface;
    }

    private IEnumerator FadeTo(float target, float seconds)
    {
        float from = fade.alpha;
        float age = 0f;
        while (age < seconds)
        {
            age += Time.unscaledDeltaTime;
            fade.alpha = Mathf.Lerp(from, target, Mathf.SmoothStep(0f, 1f, age / seconds));
            yield return null;
        }
        fade.alpha = target;
    }
}
