using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MainMenuStart : MonoBehaviour
{
    private const string OtherGamesUrl = "https://stoicalsilence.itch.io/";

    [SerializeField] private MainMenuStunt stunt;
    [Header("Scene canvases")]
    [SerializeField] private TitleCanvas title;
    [SerializeField] private LoadoutCanvas loadoutCanvas;
    [SerializeField] private UnlocksCanvas unlocksCanvas;
    [SerializeField] private MenuScreens screens;
    [Header("Audio")]
    [SerializeField] private AudioSource music;
    [SerializeField] private AudioClip buttonClick;
    [SerializeField] private AudioClip introCameraFlash;
    [SerializeField] private AudioClip introDirtTakeoff;

    [SerializeField] private LoadoutCatalog loadoutCatalog;

    private enum Phase { Quiet, Drive, Reveal, Title, Options, Unlocks, Loadout, Challenges, ChallengeLoadout, Leaving }
    private Phase phase;
    private static bool seenIntro;
    private float elapsed, musicLevel;
    private int inputFrame;
    private SalvageMenuLayout home;
    private LoadoutMenuView loadout, challengeLoadout;
    private ChallengeMenuView challenges;
    private ChallengeId lastPreview;
    private SupplyMenuView supplies;
    private TextMeshProUGUI wallet;
    private PauseMenuView options;
    private CanvasGroup face;
    private RectTransform rail, token;
    private Vector2 railOrigin;
    private SalvageMenuButton start, settings, unlocks;
    private Image flash;
    private AudioSource clicks;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession() => seenIntro = false;

    private void Awake()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        musicLevel = music.volume;
        music.loop = true;
        clicks = gameObject.AddComponent<AudioSource>();
        clicks.playOnAwake = false;
        home = new SalvageMenuLayout(screens, Click);
        home.Attach(title);
        loadoutCanvas.gameObject.SetActive(false);
        unlocksCanvas.gameObject.SetActive(false);
        face = title.page;
        rail = title.rail;
        railOrigin = rail.anchoredPosition;
        flash = title.flash;
        wallet = title.wallet;
        token = title.token;
        start = home.Bind(title.start, OpenLoadout);
        unlocks = home.Bind(title.unlocks, OpenUnlocks);
        settings = home.Bind(title.settings, OpenOptions);
        home.Bind(title.otherGames, OpenOtherGames);
        home.Bind(title.quit, PauseMenu.QuitApplication);
        RefreshWallet();
        options = new PauseMenuView(new SalvageMenuLayout(screens, Click), CloseOptions, loadoutCatalog);
        stunt.Prepare();
        BeginIntro();
        RunOptions.MusicChanged += ApplyMusicVolume;
    }

    private void Start()
    {
        if (seenIntro) Reveal(true, false);
    }

    private void RefreshWallet()
    {
        bool visible = VSTokens.HasEarned;
        token.gameObject.SetActive(visible);
        wallet.gameObject.SetActive(visible);
        long balance = VSTokens.Balance;
        if (visible) wallet.text = balance.ToString("N0") + " VS Tokens";
        title.unlocksIndicator.SetActive(visible && loadoutCatalog.CanSpendTokens(balance));
    }

    private void BeginIntro()
    {
        phase = Phase.Quiet;
        elapsed = 0;
        inputFrame = Time.frameCount;
        home.Hide();
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        music.Stop();
        flash.color = Color.clear;
        stunt.ResetShot();
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float previousElapsed = elapsed;
        elapsed += dt;
        switch (phase)
        {
            case Phase.Quiet:
            case Phase.Drive:
                if (Time.frameCount > inputFrame && (Input.GetButtonDown("Submit") || Input.GetButtonDown("Cancel") ||
                    Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0)))
                {
                    Reveal(true, true);
                    break;
                }
                if (phase == Phase.Quiet)
                {
                    if (elapsed < 1f) break;
                    elapsed -= 1f;
                    previousElapsed = 0f;
                    phase = Phase.Drive;
                    stunt.StartEngine();
                }
                if (elapsed >= stunt.Duration) Reveal(false, true);
                else
                {
                    if (previousElapsed < stunt.LaunchTime && elapsed >= stunt.LaunchTime && introDirtTakeoff != null)
                        AudioManager.Play2D(introDirtTakeoff, 0.5f);
                    stunt.Pose(elapsed);
                }
                break;
            case Phase.Reveal:
                float t = Mathf.Clamp01(elapsed / .35f);
                float show = 1f - (1f - t) * (1f - t);
                face.alpha = show;
                rail.anchoredPosition = railOrigin + new Vector2(-14f * (1f - show), 0);
                flash.color = new Color(1f, .93f, .78f, .76f * (1f - t) * (1f - t));
                stunt.FadeEngine(Mathf.Clamp01(elapsed / .15f));
                ApplyMusicVolume();
                if (t >= 1f) EnableTitle(start);
                break;
            case Phase.Unlocks:
                supplies.Tick(dt);
                if (Input.GetButtonDown("Cancel")) supplies.Cancel();
                else if (Input.GetKeyDown(KeyCode.Tab)) supplies.StepFocus(TabDirection());
                break;
            case Phase.Loadout:
                loadout.Tick(dt);
                if (Input.GetButtonDown("Cancel")) CloseLoadout();
                else if (Input.GetKeyDown(KeyCode.Tab)) loadout.StepFocus(TabDirection());
                break;
            case Phase.Challenges:
                challenges.Tick(dt);
                if (Input.GetButtonDown("Cancel")) CloseChallenges();
                else if (Input.GetKeyDown(KeyCode.Tab)) challenges.StepFocus(TabDirection());
                break;
            case Phase.ChallengeLoadout:
                challengeLoadout.Tick(dt);
                if (Input.GetButtonDown("Cancel")) OpenChallenges();
                else if (Input.GetKeyDown(KeyCode.Tab)) challengeLoadout.StepFocus(TabDirection());
                break;
            case Phase.Options:
                if (options.HandleInput()) { options.Animate(dt); break; }
                if (Input.GetButtonDown("Cancel") || GameInput.Down(GameAction.Pause)) options.Back();
                else if (Input.GetKeyDown(KeyCode.Tab)) options.StepFocus(TabDirection());
                if (phase == Phase.Options) options.Animate(dt);
                break;
            case Phase.Title:
                if (Input.GetKeyDown(KeyCode.Tab)) home.StepFocus(TabDirection());
                break;
        }
    }

    private static int TabDirection() => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1;

    private void Reveal(bool rebuildDust, bool withFlash)
    {
        stunt.Freeze(rebuildDust);
        seenIntro = true;
        phase = Phase.Reveal;
        elapsed = 0f;
        home.Open(false);
        face.interactable = face.blocksRaycasts = false;
        face.alpha = 0f;
        flash.color = withFlash ? new Color(1f, .93f, .78f, .76f) : Color.clear;
        if (withFlash && introCameraFlash != null) AudioManager.Play2D(introCameraFlash);
        ApplyMusicVolume();
        music.Play();
        if (!withFlash)
        {
            stunt.FadeEngine(1);
            EnableTitle(start);
            ApplyMusicVolume();
        }
    }

    private void EnableTitle(SalvageMenuButton focus)
    {
        phase = Phase.Title;
        home.Open(false);
        face.interactable = face.blocksRaycasts = true;
        face.alpha = 1f;
        rail.anchoredPosition = railOrigin;
        RefreshWallet();
        home.Wire(home.Count, focus);
    }

    private void ApplyMusicVolume()
    {
        // The loading screen owns the music once the transition starts.
        if (phase == Phase.Leaving) return;
        float fade = phase == Phase.Reveal ? Mathf.Lerp(.35f, 1f, Mathf.Clamp01(elapsed / .16f)) : 1f;
        music.volume = musicLevel * RunOptions.MusicVolume * fade;
    }

    private void Click()
    {
        if (buttonClick != null) clicks.PlayOneShot(buttonClick, .65f);
    }

    private void OpenUnlocks()
    {
        phase = Phase.Unlocks;
        home.Hide();
        if (supplies == null)
            supplies = new SupplyMenuView(new SalvageMenuLayout(screens, Click), unlocksCanvas, loadoutCatalog, CloseUnlocks);
        supplies.Open();
    }

    private void CloseUnlocks()
    {
        supplies.Hide();
        EnableTitle(unlocks);
    }

    private void OpenLoadout()
    {
        if (phase != Phase.Title) return;
        phase = Phase.Loadout;
        home.Hide();
        if (loadout == null)
            loadout = new LoadoutMenuView(new SalvageMenuLayout(screens, Click), loadoutCanvas, loadoutCatalog, CloseLoadout, StartRun, OpenChallenges);
        loadout.Open();
    }

    private void OpenChallenges()
    {
        challengeLoadout?.Dispose();
        challengeLoadout = null;
        loadout.Hide();
        phase = Phase.Challenges;
        challenges = new ChallengeMenuView(new SalvageMenuLayout(screens, Click), lastPreview,
            OpenChallengeLoadout, CloseChallenges);
    }

    private void CloseChallenges()
    {
        challenges.Dispose();
        challenges = null;
        phase = Phase.Loadout;
        loadout.Resume();
    }

    private void OpenChallengeLoadout(ChallengeId id)
    {
        lastPreview = id;
        var entry = System.Array.Find(screens.challenges.entries, e => e.id == id);
        challenges.Dispose();
        challenges = null;
        phase = Phase.ChallengeLoadout;
        challengeLoadout = new LoadoutMenuView(new SalvageMenuLayout(screens, Click), null, loadoutCatalog,
            OpenChallenges, StartRun, null, entry);
        challengeLoadout.Open(loadout);
    }

    private void CloseLoadout()
    {
        loadout.Hide();
        EnableTitle(start);
    }

    private void OpenOptions()
    {
        phase = Phase.Options;
        home.Hide();
        options.OpenTitleOptions();
    }

    private void CloseOptions()
    {
        options.Hide();
        EnableTitle(settings);
    }

    private void StartRun()
    {
        if (phase != Phase.Loadout && phase != Phase.ChallengeLoadout) return;
        phase = Phase.Leaving;
        elapsed = 0f;
        face.interactable = face.blocksRaycasts = false;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        RunOptions.Save();
        RunLoadingScreen.Begin(screens.loading, music);
    }

    private static void OpenOtherGames() => Application.OpenURL(OtherGamesUrl);

    private void OnDestroy()
    {
        RunOptions.MusicChanged -= ApplyMusicVolume;
        supplies?.Dispose();
        challenges?.Dispose();
        challengeLoadout?.Dispose();
        loadout?.Dispose();
        options?.Dispose();
        home?.Dispose();
        RunOptions.Save();
    }
}
