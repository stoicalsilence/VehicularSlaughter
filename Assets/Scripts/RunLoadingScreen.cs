using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static SalvageMenuLayout;

// Owns the transition so the overlay survives the menu being unloaded.
internal sealed class RunLoadingScreen : MonoBehaviour
{
    private const int SegmentCount = 24;
    private readonly Image[] segments = new Image[SegmentCount];
    private SalvageMenuLayout view;
    private CanvasGroup fade;
    private float displayedProgress;
    private AudioSource music;

    internal static void Begin(TMP_FontAsset heading, TMP_FontAsset body, AudioSource menuMusic)
    {
        var host = new GameObject("Run loading screen");
        DontDestroyOnLoad(host);
        var screen = host.AddComponent<RunLoadingScreen>();
        screen.music = menuMusic;
        // The menu's standalone music object keeps its playback position through scene unload.
        if (menuMusic != null) menuMusic.transform.SetParent(host.transform, true);
        screen.Build(heading, body);
        screen.StartCoroutine(screen.LoadRun());
    }

    private void Build(TMP_FontAsset heading, TMP_FontAsset body)
    {
        view = new SalvageMenuLayout(heading, body, null, "Loading overlay", 1f);
        view.Root.SetParent(transform, false);
        view.Root.GetComponent<Canvas>().sortingOrder = 32760;
        fade = view.Root.gameObject.AddComponent<CanvasGroup>();
        fade.alpha = 0f;
        view.Open();
        view.Begin(520, 240, false);
        view.SetBackdropReveal(1f);

        var sheet = view.Sheet;
        view.Label(sheet, "VEHICULAR", 0, 20, 520, 52, 40, Paper, true, TextAlignmentOptions.Center);
        view.Label(sheet, "SLAUGHTER", 0, 65, 520, 58, 46, Gold, true, TextAlignmentOptions.Center);
        var loading = view.Label(sheet, "Loading...", 0, 151, 520, 32, 22, Paper, false, TextAlignmentOptions.Center);
        loading.characterSpacing = 3f;

        // A compact, segmented readout gives the transition a quiet console feel.
        const float gap = 4f;
        const float width = (420f - (SegmentCount - 1) * gap) / SegmentCount;
        for (int i = 0; i < SegmentCount; i++)
            segments[i] = Block(sheet, "Loading segment " + i, 50 + i * (width + gap), 201, width, 8, Surface);
        Block(sheet, "Left bracket", 43, 197, 1, 16, Edge);
        Block(sheet, "Left bracket top", 43, 197, 4, 1, Edge);
        Block(sheet, "Left bracket bottom", 43, 212, 4, 1, Edge);
        Block(sheet, "Right bracket", 476, 197, 1, 16, Edge);
        Block(sheet, "Right bracket top", 473, 197, 4, 1, Edge);
        Block(sheet, "Right bracket bottom", 473, 212, 4, 1, Edge);
    }

    private IEnumerator LoadRun()
    {
        yield return FadeTo(1f, .2f);
        Coroutine musicFade = music != null ? StartCoroutine(FadeMusic()) : null;
        // Render the opaque overlay before beginning any scene work.
        yield return null;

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
        view.Dispose();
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
        int filled = Mathf.FloorToInt(displayedProgress * SegmentCount);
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
