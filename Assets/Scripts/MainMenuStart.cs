using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static SalvageMenuLayout;

[DisallowMultipleComponent]
public sealed class MainMenuStart : MonoBehaviour
{
    private const string OtherGamesUrl = "https://stoicalsilence.itch.io/";

    [SerializeField] private MainMenuStunt stunt;
    [SerializeField] private TextMeshProUGUI title;
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private TMP_FontAsset bodyFont;
    [SerializeField] private AudioSource music;
    [SerializeField] private AudioClip buttonClick;
    [SerializeField] private AudioClip introCameraFlash;
    [SerializeField] private AudioClip introDirtTakeoff;

    private enum Phase { Quiet, Drive, Reveal, Title, Options, Unlocks, Leaving }
    private Phase phase;
    private static bool seenIntro;
    private float elapsed, musicLevel;
    private int inputFrame;
    private SalvageMenuLayout home, unlockScreen;
    private PauseMenuView options;
    private CanvasGroup face;
    private RectTransform rail;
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
        GetComponent<Canvas>().sortingOrder = 32001;
        flash = Block((RectTransform)transform, "Shutter flash", 0, 0, 0, 0, Color.clear);
        var rect = flash.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;

        home = new SalvageMenuLayout(font, bodyFont, Click, "Title screen", 0f);
        BuildTitle();
        options = new PauseMenuView(new SalvageMenuLayout(font, bodyFont, Click, "Title options"), CloseOptions);
        stunt.Prepare();
        BeginIntro();
        RunOptions.MusicChanged += ApplyMusicVolume;
    }

    private void Start()
    {
        if (seenIntro) Reveal(true, false);
    }

    private void BuildTitle()
    {
        home.Begin(1152, 680, false);
        var sheet = home.Sheet;
        sheet.anchorMin = sheet.anchorMax = sheet.pivot = new Vector2(0f, .5f);
        face = sheet.GetComponent<CanvasGroup>();
        rail = Box(sheet, "Title and actions", 0, 0, 425, 680);
        var shade = Box(home.Root, "Left vignette", 0, 0, 522, 0);
        shade.anchorMin = Vector2.zero;
        shade.anchorMax = Vector2.up;
        shade.SetSiblingIndex(sheet.GetSiblingIndex());
        shade.gameObject.AddComponent<MainMenuVignette>().raycastTarget = false;

        var logo = title.rectTransform;
        logo.SetParent(rail, false);
        logo.anchorMin = logo.anchorMax = logo.pivot = Vector2.up;
        logo.anchoredPosition = new Vector2(40, -117);
        logo.sizeDelta = new Vector2(371, 155);
        title.text = "VEHICULAR\n<color=#F3BA64>SLAUGHTER</color>";
        title.richText = true;
        title.color = Paper;
        title.outlineWidth = .12f;
        title.enableWordWrapping = false;
        title.enableAutoSizing = true;
        title.fontSizeMin = 28;
        title.fontSizeMax = 66;
        title.lineSpacing = -12f;
        title.alignment = TextAlignmentOptions.MidlineLeft;
        title.raycastTarget = false;
        Block(rail, "Title rule", 43, 278, 282, 1, new Color32(155, 151, 129, 165));
        Block(rail, "Brass inlay", 43, 277, 49, 3, Gold);
        start = home.Key(rail, "Start run", 42, 309, 282, 56, StartRun, Brass, Gold);
        if (VSTokens.HasEarned)
        {
            VSTokens.Icon(rail, 43, 69, 34);
            home.Label(rail, VSTokens.Balance.ToString("N0") + " VS Tokens", 88, 65, 265, 44, 23, Gold, true);
        }
        unlocks = home.Key(rail, "Unlocks", 42, 376, 282, 49, OpenUnlocks, Ink, Edge);
        settings = home.Key(rail, "Options", 42, 436, 282, 49, OpenOptions, Ink, Edge);
        home.Key(rail, "My other games on Itch.io", 42, 510, 282, 49, OpenOtherGames, Ink, Edge);
        home.Key(rail, "Quit to Desktop", 42, 583, 282, 45, PauseMenu.QuitApplication, Ink, Edge);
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
                rail.anchoredPosition = new Vector2(-14f * (1f - show), 0);
                flash.color = new Color(1f, .93f, .78f, .76f * (1f - t) * (1f - t));
                stunt.FadeEngine(Mathf.Clamp01(elapsed / .15f));
                ApplyMusicVolume();
                if (t >= 1f) EnableTitle(start);
                break;
            case Phase.Unlocks:
                unlockScreen.Animate(dt);
                if (Input.GetButtonDown("Cancel")) CloseUnlocks();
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
        home.Open();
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
        home.Open();
        face.interactable = face.blocksRaycasts = true;
        face.alpha = 1f;
        rail.anchoredPosition = Vector2.zero;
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
        if (unlockScreen == null) unlockScreen = new SalvageMenuLayout(font, bodyFont, Click, "Unlocks");
        var ui = unlockScreen;
        ui.Open();
        ui.Begin(838, 372);
        var page = Plate(ui.Sheet, "Unlocks", 0, 0, 838, 372, Ink, Edge, Gold).rectTransform;
        ui.Label(page, "Unlocks", 32, 18, 455, 77, 54, Paper, true);
        if (VSTokens.HasEarned)
        {
            VSTokens.Icon(page, 572, 38, 35);
            ui.Label(page, VSTokens.Balance.ToString("N0") + " VS Tokens", 620, 30, 190, 50, 23, Gold, true);
        }
        UnlockSlot(page, 32, "Weapons", "Weapon unlocks");
        UnlockSlot(page, 294, "Cars", "Vehicle unlocks");
        UnlockSlot(page, 556, "Random item", "Draw a locked item");
        var back = ui.Key(page, "Back", 32, 290, 202, 52, CloseUnlocks, Surface, Edge);
        ui.Wire(1, back);
    }

    private void UnlockSlot(RectTransform page, float x, string titleText, string description)
    {
        var slot = Plate(page, titleText, x, 111, 250, 147, Surface, Edge, Edge).rectTransform;
        unlockScreen.Label(slot, "COMING SOON", 16, 13, 218, 26, 15, Muted, true);
        unlockScreen.Label(slot, titleText, 16, 48, 218, 47, 31, Paper, true);
        unlockScreen.Label(slot, description, 16, 100, 218, 31, 19, Muted);
    }

    private void CloseUnlocks()
    {
        unlockScreen.Hide();
        EnableTitle(unlocks);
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
        if (phase != Phase.Title) return;
        phase = Phase.Leaving;
        elapsed = 0f;
        face.interactable = face.blocksRaycasts = false;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        RunOptions.Save();
        RunLoadingScreen.Begin(font, bodyFont, music);
    }

    private static void OpenOtherGames() => Application.OpenURL(OtherGamesUrl);

    private void OnDestroy()
    {
        RunOptions.MusicChanged -= ApplyMusicVolume;
        unlockScreen?.Dispose();
        options?.Dispose();
        home?.Dispose();
        RunOptions.Save();
    }
}

// A transparent edge lets the sky meet the title without a rectangular panel over the car.
[RequireComponent(typeof(CanvasRenderer))]
internal sealed class MainMenuVignette : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        var r = GetPixelAdjustedRect();
        mesh.Clear();
        var dark = new Color32(10, 19, 24, 242);
        mesh.AddVert(new Vector2(r.xMin, r.yMin), dark, new Vector2(.5f, .5f));
        mesh.AddVert(new Vector2(r.xMin, r.yMax), dark, new Vector2(.5f, .5f));
        var feather = new Color32(10, 19, 24, 0);
        mesh.AddVert(new Vector2(r.xMax, r.yMax), feather, new Vector2(.5f, .5f));
        mesh.AddVert(new Vector2(r.xMax, r.yMin), feather, new Vector2(.5f, .5f));
        mesh.AddTriangle(0, 1, 2);
        mesh.AddTriangle(0, 2, 3);
    }
}
