using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SalvageMenuLayout;

internal sealed class PauseMenuView
{
    internal enum ExitAction { Restart, MainMenu, Quit }
    private enum Page { Overview, BuildDetails, Options, Confirmation, ResetSave, Window, DisplayPreview, Bindings, FrameRate }
    private enum Tab { Audio, Display, Controls, Gameplay, Camera, Gamepad }
    private static readonly string[] TabNames = { "Audio", "Display", "Controls", "Gameplay", "Camera", "Gamepad" };
    private static readonly int[] FrameLimits = { 0, 30, 60, 90, 120, 144, 165, 240, 360 };

    private readonly PauseMenu menu;
    private readonly Action returnToTitle;
    private readonly LoadoutCatalog catalog;
    private readonly SalvageMenuLayout ui;
    private Page page;
    private Tab tab;
    private readonly SalvageMenuButton[] tabButtons = new SalvageMenuButton[TabNames.Length];
    private RectTransform settingsPanel;
    private CanvasGroup settingsContent;
    private int optionsRailCount;
    private ExitAction pendingExit;
    private HordeManager horde;
    private PlayerHealth player;
    private PlayerLevelSystem levels;
    private RunBuildDetails build;
    private DesktopDisplaySettings window;
    private ControlBindingsView bindings;
    private TextMeshProUGUI timeLeft, resumeHint;
    private bool lastDisconnected;
    private int lastHintVersion;
    private int lastSeconds;
    private TarotEncounterDirector tarot;
    private int tarotIndex;
    private Image cardArt;
    private TextMeshProUGUI cardNumeral, cardName, cardDescription, cardIndex;

    internal PauseMenuView(PauseMenu menu)
    {
        this.menu = menu;
        ui = menu.CreateLayout("Tactical Salvage Pause");
    }

    internal PauseMenuView(SalvageMenuLayout ui, Action returnToTitle, LoadoutCatalog catalog)
    {
        this.ui = ui;
        this.returnToTitle = returnToTitle;
        this.catalog = catalog;
    }

    internal void OpenTitleOptions()
    {
        ui.Open();
        OpenOptions();
    }

    internal void Open()
    {
        horde = HordeManager.Instance;
        player = horde != null && horde.Player != null ? horde.Player.GetComponentInParent<PlayerHealth>()
            : UnityEngine.Object.FindObjectOfType<PlayerHealth>();
        levels = player != null ? player.GetComponent<PlayerLevelSystem>() : null;
        tarot = horde != null ? horde.TarotDirector : null;
        tarotIndex = 0;
        ui.Open();
        Overview();
    }

    internal void Animate(float dt)
    {
        ui.Animate(dt);
        if (page == Page.Overview && resumeHint != null &&
            (lastDisconnected != GamepadInput.Disconnected || lastHintVersion != GameInput.Version))
            UpdateResumeHint();
        if (page == Page.DisplayPreview) UpdatePreviewTimer();
        if (page == Page.BuildDetails) build.ReadScrollKeys();
        if (page == Page.Bindings) bindings?.Animate(dt);
        if (page == Page.Options && settingsContent.alpha < 1f)
            settingsContent.alpha = Mathf.MoveTowards(settingsContent.alpha, 1f, 4f * dt);
    }
    internal void Hide()
    {
        bindings?.Close();
        window?.Revert();
        ui.Hide();
    }
    internal void Dispose() { bindings?.Close(); ui.Dispose(); }
    internal bool HandleInput() => page == Page.Bindings && bindings != null && bindings.HandleInput();
    internal void StepFocus(int direction) => ui.StepFocus(direction);

    internal void Back()
    {
        switch (page)
        {
            case Page.Bindings: bindings.Back(); break;
            case Page.BuildDetails: Overview("Build Details"); break;
            case Page.ResetSave:
            case Page.Window: OpenOptions(); break;
            case Page.FrameRate: OpenOptions(); break;
            case Page.DisplayPreview: RevertWindow(); break;
            case Page.Options:
                RunOptions.Save();
                if (returnToTitle != null) returnToTitle();
                else Overview("Options");
                break;
            case Page.Confirmation: Overview(ActionName(pendingExit)); break;
            default: menu.Resume(); break;
        }
    }

    private RectTransform Rail(string title)
    {
        var r = Plate(ui.Sheet, title, 0, 0, 302, 574, Ink, Edge, Gold, 18).rectTransform;
        Block(r, "Gold rule", 24, 31, 24, 3, Gold);
        var brand = ui.Label(r, "VEHICULAR SLAUGHTER", 58, 18, 220, 29, 15, Muted, true);
        brand.characterSpacing = 8f;
        var heading = ui.Label(r, title, 22, 53, 260, 74, 62, Paper, true);
        heading.fontStyle = FontStyles.Italic;
        Block(r, "Divider", 24, 136, 254, 1, Edge);
        return r;
    }

    private RectTransform Workspace(string name)
    {
        return Plate(ui.Sheet, name, 316, 0, 708, 574, Ink, Edge, Cyan, 18).rectTransform;
    }

    private SalvageMenuButton RailKey(RectTransform r, string label, float y, Action click, bool primary = false, float height = 49)
    {
        return ui.Key(r, label, 24, y, 254, height, click, primary ? Brass : Surface, primary ? Gold : Edge);
    }

    private void UpdateResumeHint()
    {
        lastDisconnected = GamepadInput.Disconnected;
        lastHintVersion = GameInput.Version;
        resumeHint.text = lastDisconnected ? "Controller disconnected" : PauseShortcut + "   Resume";
    }

    private void Overview(string focus = "Resume")
    {
        page = Page.Overview;
        ui.Begin();
        var rail = Rail("Paused");
        Button selected = RailKey(rail, "Resume", 154, menu.Resume, true, 58);
        if (player != null)
        {
            var details = RailKey(rail, "Build Details", 224, OpenBuild, height: 58);
            if (focus == "Build Details") selected = details;
        }
        var options = RailKey(rail, "Options", player != null ? 294 : 224, OpenOptions, height: 58);
        if (focus == "Options") selected = options;
        Block(rail, "Divider", 24, 373, 254, 1, Edge);
        float y = 394;
        if (menu.gameObject.scene.buildIndex >= 0)
        {
            var restart = RailKey(rail, "Restart run", y, () => Confirm(ExitAction.Restart), height: 54);
            if (focus == "Restart run") selected = restart;
            y += 66;
        }
        if (Application.CanStreamedLevelBeLoaded("MainMenu"))
        {
            var main = RailKey(rail, "Main Menu", y, menu.MainMenu, height: 54);
            if (focus == "Main Menu") selected = main;
        }
        resumeHint = ui.Label(rail, "", 25, 527, 251, 32, 17, Muted);
        UpdateResumeHint();

        int railCount = ui.Count;
        var r = Workspace("Run overview");
        ui.Label(r, "Run overview", 28, 17, 430, 55, 39, Paper, true);
        bool overtime = horde != null && horde.IsRunning && horde.RemainingSeconds <= 0f;
        Stat(r, 27, 194, overtime ? "OVERTIME" : "TIME REMAINING",
            horde == null ? "—" : Clock(overtime ? horde.ElapsedSeconds - horde.RunDurationSeconds : horde.RemainingSeconds), Gold);
        Stat(r, 228, 196, "ENEMIES DESTROYED", horde == null ? "—" : horde.TarotLethalKills.ToString("N0"), Paper);
        Stat(r, 431, 118, "LEVEL", levels == null ? "—" : (levels.TotalLevelsEarned + 1).ToString(), Paper);
        Stat(r, 556, 125, "BANKED", levels == null ? "—" : levels.BankedLevels.ToString(), Paper);
        Block(r, "Divider", 28, 214, 652, 1, Edge);
        BuildTarot(r);
        ui.Wire(railCount, selected, selected);
    }

    private void Stat(RectTransform parent, float x, float w, string label, string value, Color color)
    {
        var tile = Plate(parent, label, x, 87, w, 98, Surface, Edge, Edge, 5).rectTransform;
        ui.Label(tile, label, 12, 8, w - 24, 28, 15, Muted, true);
        var number = ui.Label(tile, value, 12, 34, w - 24, 55, 43, color, true);
        number.enableAutoSizing = true;
        number.fontSizeMin = 23;
        number.fontSizeMax = 43;
    }

    private void BuildTarot(RectTransform r)
    {
        int count = tarot != null ? tarot.ActiveEffectCount : 0;
        ui.Label(r, "Active Tarot", 28, 225, 352, 45, 29, Paper, true);
        cardIndex = ui.Label(r, "", 414, 227, 160, 39, 18, Muted, true, TextAlignmentOptions.MidlineRight);
        if (count > 1)
        {
            ui.Key(r, "<", 585, 230, 43, 35, () => TurnCard(-1), Surface, Edge, true);
            ui.Key(r, ">", 636, 230, 43, 35, () => TurnCard(1), Surface, Edge, true);
        }
        var well = Plate(r, "Tarot detail", 28, 280, 652, 267, new Color32(31, 38, 38, 255),
            new Color32(99, 91, 67, 255), Gold, 9).rectTransform;
        var frame = Plate(well, "Card face", 18, 18, 145, 231, Brass, Gold, Gold, 4).rectTransform;
        cardArt = Block(frame, "Card artwork", 4, 4, 137, 223, Color.white);
        cardArt.preserveAspect = true;
        cardNumeral = ui.Label(frame, "", 5, 6, 135, 219, 35, Gold, true, TextAlignmentOptions.Center);
        cardName = ui.Label(well, "", 185, 48, 448, 49, 30, Gold, true);
        cardDescription = ui.Label(well, "", 186, 109, 443, 126, 23, Paper, false, TextAlignmentOptions.TopLeft);
        cardDescription.enableAutoSizing = true;
        cardDescription.fontSizeMin = 16;
        cardDescription.fontSizeMax = 23;
        if (count > 0) TurnCard(0);
        else
        {
            cardArt.gameObject.SetActive(false);
            // Engraved card back for the empty slot.
            var diamond = Block(frame, "Card seal", 72, 115, 19, 19, Gold).rectTransform;
            diamond.pivot = new Vector2(.5f, .5f);
            diamond.localRotation = Quaternion.Euler(0, 0, 45);
            Block(frame, "Upper rule", 24, 19, 97, 1, Gold);
            Block(frame, "Lower rule", 24, 211, 97, 1, Gold);
            cardName.text = "No active Tarot";
            cardDescription.text = "Ongoing card effects appear here after a draw.";
        }
    }

    private void TurnCard(int step)
    {
        int count = tarot.ActiveEffectCount;
        if (count == 0) return;
        tarotIndex = (tarotIndex + step + count) % count;
        var card = tarot.GetActiveCard(tarotIndex);
        if (card == null) return;
        cardIndex.text = (tarotIndex + 1) + " / " + count;
        cardArt.sprite = card.hudSprite;
        cardArt.gameObject.SetActive(card.hudSprite != null);
        cardNumeral.text = card.hudSprite == null ? card.numeral : "";
        cardName.text = card.displayName;
        cardDescription.text = card.description;
    }

    private static string Clock(float seconds)
    {
        int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
        return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
    }

    private void OpenBuild()
    {
        page = Page.BuildDetails;
        build = new RunBuildDetails(ui, new RunReport(player, horde), "Back to pause", Back);
        build.Open();
    }

    private void OpenOptions()
    {
        bindings?.Close();
        bindings = null;
        page = Page.Options;
        ui.Begin();
        var rail = Rail("Options");
        for (int i = 0; i < TabNames.Length; ++i)
        {
            Tab target = (Tab)i;
            tabButtons[i] = RailKey(rail, TabNames[i], 148 + 49 * i, () => ShowTab(target), height: 45);
        }
        RailKey(rail, "Back", 450, Back);
        ui.Label(rail, PauseShortcut + "   Back", 25, 520, 251, 32, 17, Muted);
        optionsRailCount = ui.Count;
        settingsPanel = Workspace("Settings panel");
        settingsContent = null;
        ShowTab(tab);
    }

    private void ShowTab(Tab selectedTab)
    {
        bool switching = settingsContent != null;
        if (switching)
        {
            if (selectedTab == tab) return;
            tabButtons[(int)tab].SetPalette(Surface, Edge);
            ui.ForgetControlsAfter(optionsRailCount);
            settingsContent.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(settingsContent.gameObject);
        }
        tab = selectedTab;
        var active = tabButtons[(int)tab];
        active.SetPalette(Brass, Gold);
        var r = Box(settingsPanel, TabNames[(int)tab] + " settings", 0, 0, 708, 574);
        settingsContent = r.gameObject.AddComponent<CanvasGroup>();
        settingsContent.alpha = switching ? .45f : 1f;
        ui.Label(r, TabNames[(int)tab], 32, 20, 630, 67, 43, Paper, true);
        Block(r, "Divider", 32, 97, 640, 1, Edge);
        switch (tab)
        {
            case Tab.Audio:
                ui.Range(r, "Master volume", 124, 0, 100, Mathf.Round(RunOptions.MasterVolume * 100), Percent,
                    v => RunOptions.SetMaster(v / 100f));
                ui.Range(r, "Music volume", 239, 0, 100, Mathf.Round(RunOptions.MusicVolume * 100), Percent,
                    v => RunOptions.SetMusic(v / 100f));
                break;
            case Tab.Display:
                string[] presets = QualitySettings.names;
                TextMeshProUGUI syncState = null;
                if (presets.Length > 1)
                    ui.Range(r, "Graphics quality", 124, 0, presets.Length - 1, QualitySettings.GetQualityLevel(),
                        v => presets[(int)v], v =>
                        {
                            RunOptions.SetQuality((int)v);
                            syncState.text = OnOff(QualitySettings.vSyncCount > 0);
                        });
                syncState = Switch(r, 223, "Vertical sync", () => QualitySettings.vSyncCount > 0, RunOptions.SetVSync);
                var effects = menu?.PostProcessing;
                float effectY = 322;
                if (returnToTitle != null || (effects != null && effects.HasBloom))
                {
                    ui.Range(r, "Bloom strength", effectY, 0, 100, Mathf.Round(RunOptions.BloomStrength * 100f),
                        Percent, v => RunOptions.SetBloomStrength(v / 100f));
                    effectY += 101;
                }
                if (returnToTitle != null || (effects != null && effects.HasOcclusion))
                    Switch(r, effectY, "Ambient occlusion", () => RunOptions.AmbientOcclusion, RunOptions.SetAmbientOcclusion);
                if (DesktopDisplaySettings.Available)
                    ui.Key(r, "Window & resolution", 32, 501, 310, 47, WindowSettings, Surface, Edge);
                else if (Application.isEditor)
                    ui.Label(r, "Window options in desktop build", 32, 501, 310, 47, 17, Muted);
                ui.Key(r, "Frame-rate limit", 362, 501, 310, 47, () => FrameRateSettings(), Surface, Edge);
                break;
            case Tab.Controls:
                ui.Range(r, "Mouse sensitivity", 124, 5, 60, Mathf.Round(RunOptions.LookSensitivity * 20),
                    v => (v / 20f).ToString("0.00") + "×", v => RunOptions.SetSensitivity(v / 20f));
                Switch(r, 222, "Invert mouse Y", () => RunOptions.InvertLook, RunOptions.SetInvert);
                Switch(r, 300, "Radio charging", () => RunOptions.ToggleRadioCharge, RunOptions.SetToggleRadioCharge, HoldToggle);
                ui.Key(r, "Keyboard, mouse & gamepad", 32, 416, 640, 62, () =>
                {
                    page = Page.Bindings;
                    bindings = new ControlBindingsView(ui, OpenOptions);
                    bindings.Open();
                }, Surface, Edge);
                break;
            case Tab.Gamepad:
                ui.Range(r, "Horizontal sensitivity", 112, 5, 60, Mathf.Round(RunOptions.PadHorizontal * 20),
                    v => (v / 20f).ToString("0.00") + "×", v => RunOptions.SetPadHorizontal(v / 20f));
                ui.Range(r, "Vertical sensitivity", 190, 5, 60, Mathf.Round(RunOptions.PadVertical * 20),
                    v => (v / 20f).ToString("0.00") + "×", v => RunOptions.SetPadVertical(v / 20f));
                ui.Range(r, "Movement dead zone", 268, 0, 50, Mathf.Round(RunOptions.MoveDeadZone * 100),
                    Percent, v => RunOptions.SetMoveDeadZone(v / 100f));
                ui.Range(r, "Look dead zone", 346, 0, 50, Mathf.Round(RunOptions.LookDeadZone * 100),
                    Percent, v => RunOptions.SetLookDeadZone(v / 100f));
                Switch(r, 426, "Invert stick Y", () => RunOptions.PadInvertY, RunOptions.SetPadInvert);
                Switch(r, 495, "Swap movement and look sticks", () => RunOptions.SwapSticks, RunOptions.SetSwapSticks);
                break;
            case Tab.Gameplay:
                Switch(r, 124, "Damage numbers", () => RunOptions.DamageNumbers, RunOptions.SetNumbers);
                Switch(r, 227, "Weapon hitmarkers", () => RunOptions.Hitmarkers, RunOptions.SetHitmarkers);
                if (catalog != null)
                    ui.Key(r, "Reset save...", 32, 479, 310, 54, ConfirmReset, Surface, Rust);
                break;
            case Tab.Camera:
                ui.Range(r, "On-foot field of view", 124, 60, 110, Mathf.Round(RunOptions.FootFieldOfView),
                    Degrees, RunOptions.SetFootFieldOfView);
                ui.Range(r, "Vehicle field of view", 239, 50, 100, Mathf.Round(RunOptions.VehicleFieldOfView),
                    Degrees, RunOptions.SetVehicleFieldOfView);
                Switch(r, 354, "Reduced motion", () => RunOptions.ReducedMotion, RunOptions.SetReducedMotion);
                break;
        }
        ui.Wire(optionsRailCount, active, active);
    }

    private void WindowSettings()
    {
        window = new DesktopDisplaySettings();
        page = Page.Window;
        ui.Begin(624, 414);
        var r = Plate(ui.Sheet, "Window settings", 0, 0, 624, 414, Ink, Edge, Cyan, 18).rectTransform;
        ui.Label(r, "Window & resolution", 28, 18, 566, 60, 39, Paper, true);
        Block(r, "Divider", 29, 89, 566, 1, Edge);
        TextMeshProUGUI modeLabel = null;
        var mode = ui.Key(r, "Window mode", 29, 110, 566, 57, () =>
        {
            window.ToggleMode();
            modeLabel.text = ModeName(window.Mode);
        }, Surface, Edge);
        modeLabel = ui.Label((RectTransform)mode.transform, ModeName(window.Mode), 198, 0, 347, 57, 21,
            Gold, true, TextAlignmentOptions.MidlineRight);
        ui.Label(r, "Resolution", 30, 188, 184, 50, 23, Paper, true);
        var resolution = ui.Label(r, SizeName(window.Size), 281, 188, 249, 50, 24, Gold, true, TextAlignmentOptions.Center);
        if (window.SizeCount > 1)
        {
            ui.Key(r, "<", 230, 188, 50, 50, () =>
            {
                window.StepSize(-1);
                resolution.text = SizeName(window.Size);
            }, Surface, Edge, true);
            ui.Key(r, ">", 545, 188, 50, 50, () =>
            {
                window.StepSize(1);
                resolution.text = SizeName(window.Size);
            }, Surface, Edge, true);
        }
        ui.Label(r, "You have 15 seconds to confirm a new setting.", 30, 252, 565, 41, 20, Muted);
        ui.Key(r, "Apply", 29, 311, 275, 53, PreviewWindow, Brass, Gold);
        ui.Key(r, "Back", 319, 311, 276, 53, OpenOptions, Surface, Edge);
        ui.Label(r, PauseShortcut + "   Back", 30, 374, 565, 25, 17, Muted);
        ui.Wire(0, mode);
    }

    private void FrameRateSettings(bool focusSync = false)
    {
        page = Page.FrameRate;
        ui.Begin(708, 400);
        var r = Plate(ui.Sheet, "Frame rate", 0, 0, 708, 400, Ink, Edge, Cyan, 18).rectTransform;
        ui.Label(r, "Frame rate", 32, 20, 640, 67, 39, Paper, true);
        Block(r, "Divider", 32, 97, 640, 1, Edge);
        TextMeshProUGUI syncLabel = null;
        int index = Array.IndexOf(FrameLimits, RunOptions.FrameRateLimit);
        var limit = ui.Range(r, "Frame-rate limit", 124, 0, FrameLimits.Length - 1, Mathf.Max(0, index),
            v => FrameLimits[(int)v] == 0 ? "Unlimited" : FrameLimits[(int)v] + " FPS", v =>
            {
                RunOptions.SetFrameRateLimit(FrameLimits[(int)v]);
                syncLabel.text = OnOff(QualitySettings.vSyncCount > 0);
            });
        syncLabel = Switch(r, 223, "Vertical sync", () => QualitySettings.vSyncCount > 0, on =>
        {
            RunOptions.SetVSync(on);
            FrameRateSettings(true);
        });
        var sync = syncLabel.GetComponentInParent<SalvageMenuButton>();
        ui.Key(r, "Back", 32, 320, 640, 51, OpenOptions, Surface, Edge);
        ui.Wire(0, focusSync ? (Selectable)sync : limit);
    }

    private void PreviewWindow()
    {
        if (!window.TryPreview())
        {
            OpenOptions();
            return;
        }

        page = Page.DisplayPreview;
        ui.Begin(624, 300);
        var r = Plate(ui.Sheet, "Confirm display", 0, 0, 624, 300, Ink, Edge, Gold, 18).rectTransform;
        ui.Label(r, "Keep these display settings?", 27, 21, 571, 60, 36, Paper, true);
        ui.Label(r, ModeName(window.Mode) + "   /   " + SizeName(window.Size), 30, 91, 561, 34, 22, Paper);
        timeLeft = ui.Label(r, "", 30, 126, 561, 40, 21, Muted);
        lastSeconds = -1;
        UpdatePreviewTimer();
        var keep = ui.Key(r, "Keep settings", 29, 185, 275, 54, () =>
        {
            window.Keep();
            OpenOptions();
        }, Brass, Gold);
        ui.Key(r, "Revert", 319, 185, 276, 54, RevertWindow, Surface, Edge);
        ui.Label(r, PauseShortcut + "   Revert", 30, 251, 565, 29, 17, Muted);
        ui.Wire(1, keep, keep);
    }

    private void UpdatePreviewTimer()
    {
        int seconds = window.SecondsLeft;
        if (seconds == 0) { RevertWindow(); return; }
        if (seconds == lastSeconds) return;
        lastSeconds = seconds;
        timeLeft.text = "Reverting in " + seconds + (seconds == 1 ? " second." : " seconds.");
    }

    private void RevertWindow()
    {
        window.Revert();
        OpenOptions();
    }

    private static string SizeName(Vector2Int size) => size.x + " × " + size.y;

    private static string ModeName(FullScreenMode mode)
    {
        switch (mode)
        {
            case FullScreenMode.Windowed: return "Windowed";
            case FullScreenMode.MaximizedWindow: return "Maximized window";
            case FullScreenMode.ExclusiveFullScreen: return "Exclusive fullscreen";
            default: return "Borderless fullscreen";
        }
    }

    private TextMeshProUGUI Switch(RectTransform r, float y, string label, Func<bool> read, Action<bool> set,
        Func<bool, string> format = null)
    {
        if (format == null) format = OnOff;
        TextMeshProUGUI value = null;
        var button = ui.Key(r, label, 32, y, 640, 62, () =>
        {
            set(!read());
            value.text = format(read());
        }, Surface, Edge);
        value = ui.Label((RectTransform)button.transform, format(read()), 478, 0, 141, 62, 22,
            Gold, true, TextAlignmentOptions.MidlineRight);
        return value;
    }

    private static string PauseShortcut => GamepadInput.Active ? "MENU" : GameInput.PrimaryKey(GameAction.Pause) == KeyCode.None
        ? "ESC" : "ESC / " + GameInput.Display(GameAction.Pause).ToUpperInvariant();

    private static string Percent(float v) => Mathf.RoundToInt(v) + "%";
    private static string OnOff(bool on) => on ? "ON" : "OFF";
    private static string HoldToggle(bool toggle) => toggle ? "TOGGLE" : "HOLD";
    private static string Degrees(float v) => Mathf.RoundToInt(v) + "°";

    private static string ActionName(ExitAction action)
    {
        if (action == ExitAction.Restart) return "Restart run";
        if (action == ExitAction.MainMenu) return "Main Menu";
        return "Quit to desktop";
    }

    private void ConfirmReset()
    {
        page = Page.ResetSave;
        ui.Begin(624, 302);
        var r = Plate(ui.Sheet, "Reset save", 0, 0, 624, 302, Ink, Edge, Rust, 18).rectTransform;
        ui.Label(r, "Reset save permanently?", 28, 24, 568, 60, 38, Paper, true);
        Block(r, "Divider", 29, 90, 566, 1, Edge);
        ui.Label(r, "Lose all VS Tokens, unlocks and saved loadouts.\nYour settings and controls will stay the same.",
            29, 102, 566, 83, 22, Paper);
        var cancel = ui.Key(r, "Cancel", 29, 211, 272, 54, Back, Brass, Gold);
        ui.Key(r, "Erase progress", 316, 211, 279, 54, () =>
        {
            catalog.ResetProgress();
            returnToTitle();
        }, new Color32(73, 44, 45, 255), Rust);
        ui.Wire(1, cancel, cancel);
    }

    internal void Confirm(ExitAction action)
    {
        page = Page.Confirmation;
        pendingExit = action;
        ui.Begin(624, 302);
        var r = Plate(ui.Sheet, "Confirm exit", 0, 0, 624, 302, Ink, Edge, Rust, 18).rectTransform;
        ui.Label(r, "END CURRENT RUN", 29, 21, 545, 30, 16, Rust, true).characterSpacing = 8f;
        string title = action == ExitAction.MainMenu ? "Return to main menu?" : ActionName(action) + "?";
        ui.Label(r, title, 28, 52, 568, 60, 42, Paper, true);
        Block(r, "Divider", 29, 119, 566, 1, Edge);
        ui.Label(r, "Your progress in this run will be lost.", 29, 130, 563, 45, 22, Paper);
        var keep = ui.Key(r, "Keep playing", 29, 190, 272, 54, Back, Brass, Gold);
        ui.Key(r, ActionName(action), 316, 190, 279, 54, () => menu.Leave(action),
            new Color32(73, 44, 45, 255), Rust);
        ui.Label(r, PauseShortcut + "   Cancel", 31, 256, 562, 26, 17, Muted);
        ui.Wire(1, keep, keep);
    }
}
