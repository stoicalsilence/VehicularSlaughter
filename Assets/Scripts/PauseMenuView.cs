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
    private static readonly int[] FrameLimits = { 0, 30, 60, 90, 120, 144, 165, 240, 360 };

    private readonly PauseMenu menu;
    private readonly Action returnToTitle;
    private readonly LoadoutCatalog catalog;
    private readonly SalvageMenuLayout ui;
    private Page page;
    private Tab tab;
    private readonly SalvageMenuButton[] tabButtons = new SalvageMenuButton[(int)Tab.Gamepad + 1];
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
        ui = menu.CreateLayout();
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

    private void UpdateResumeHint()
    {
        lastDisconnected = GamepadInput.Disconnected;
        lastHintVersion = GameInput.Version;
        resumeHint.text = lastDisconnected ? "Controller disconnected" : PauseShortcut + "   Resume";
    }

    private void Overview(string focus = "Resume")
    {
        page = Page.Overview;
        var view = ui.Begin(ui.Screens.pause);
        Button selected = ui.Bind(view.resume, menu.Resume);
        view.details.gameObject.SetActive(player != null);
        if (player != null)
        {
            ui.Bind(view.details, OpenBuild);
            if (focus == "Build Details") selected = view.details;
        }
        else view.options.transform.position = view.details.transform.position;
        ui.Bind(view.options, OpenOptions);
        if (focus == "Options") selected = view.options;
        view.restart.gameObject.SetActive(menu.gameObject.scene.buildIndex >= 0);
        if (view.restart.gameObject.activeSelf)
        {
            ui.Bind(view.restart, () => Confirm(ExitAction.Restart));
            if (focus == "Restart run") selected = view.restart;
        }
        else view.mainMenu.transform.position = view.restart.transform.position;
        view.mainMenu.gameObject.SetActive(Application.CanStreamedLevelBeLoaded("MainMenu"));
        if (view.mainMenu.gameObject.activeSelf)
        {
            ui.Bind(view.mainMenu, menu.MainMenu);
            if (focus == "Main Menu") selected = view.mainMenu;
        }
        resumeHint = view.resumeHint;
        UpdateResumeHint();

        int railCount = ui.Count;
        bool overtime = horde != null && horde.IsRunning && horde.RemainingSeconds <= 0f;
        if (overtime) view.timeLabel.text = "OVERTIME";
        view.clock.text = horde == null ? "—" : Clock(overtime ? horde.ElapsedSeconds - horde.RunDurationSeconds : horde.RemainingSeconds);
        view.kills.text = horde == null ? "—" : horde.TarotLethalKills.ToString("N0");
        view.level.text = levels == null ? "—" : (levels.TotalLevelsEarned + 1).ToString();
        view.banked.text = levels == null ? "—" : levels.BankedLevels.ToString();

        int count = tarot != null ? tarot.ActiveEffectCount : 0;
        cardIndex = view.cardIndex;
        cardArt = view.cardArt;
        cardNumeral = view.cardNumeral;
        cardName = view.cardName;
        cardDescription = view.cardDescription;
        view.previous.gameObject.SetActive(count > 1);
        view.next.gameObject.SetActive(count > 1);
        view.seal.gameObject.SetActive(count == 0);
        if (count > 1)
        {
            ui.Bind(view.previous, () => TurnCard(-1));
            ui.Bind(view.next, () => TurnCard(1));
        }
        if (count > 0) TurnCard(0);
        else cardArt.gameObject.SetActive(false);
        ui.Wire(railCount, selected, selected);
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
        var view = ui.Begin(ui.Screens.options);
        for (int i = 0; i < tabButtons.Length; ++i)
        {
            Tab target = (Tab)i;
            tabButtons[i] = ui.Bind(view.tabs[i], () => ShowTab(target));
        }
        ui.Bind(view.back, Back);
        view.hint.text = PauseShortcut + "   Back";
        optionsRailCount = ui.Count;
        settingsPanel = view.panel;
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
        switch (tab)
        {
            case Tab.Audio:
            {
                var view = OpenPanel(ui.Screens.audioSettings, settingsPanel);
                ui.Range(view.masterVolume, 0, 100, Mathf.Round(RunOptions.MasterVolume * 100), Percent,
                    v => RunOptions.SetMaster(v / 100f));
                ui.Range(view.musicVolume, 0, 100, Mathf.Round(RunOptions.MusicVolume * 100), Percent,
                    v => RunOptions.SetMusic(v / 100f));
                break;
            }
            case Tab.Display:
            {
                var view = OpenPanel(ui.Screens.displaySettings, settingsPanel);
                string[] presets = QualitySettings.names;
                TextMeshProUGUI syncState = null;
                view.graphicsQuality.gameObject.SetActive(presets.Length > 1);
                if (presets.Length > 1)
                    ui.Range(view.graphicsQuality, 0, presets.Length - 1, QualitySettings.GetQualityLevel(),
                        v => presets[(int)v], v =>
                        {
                            RunOptions.SetQuality((int)v);
                            syncState.text = OnOff(QualitySettings.vSyncCount > 0);
                        });
                syncState = ui.Toggle(view.verticalSync, () => QualitySettings.vSyncCount > 0, RunOptions.SetVSync);
                var effects = menu?.PostProcessing;
                view.bloomStrength.gameObject.SetActive(returnToTitle != null || (effects != null && effects.HasBloom));
                if (view.bloomStrength.gameObject.activeSelf)
                    ui.Range(view.bloomStrength, 0, 100, Mathf.Round(RunOptions.BloomStrength * 100f),
                        Percent, v => RunOptions.SetBloomStrength(v / 100f));
                view.ambientOcclusion.gameObject.SetActive(returnToTitle != null || (effects != null && effects.HasOcclusion));
                if (view.ambientOcclusion.gameObject.activeSelf)
                    ui.Toggle(view.ambientOcclusion, () => RunOptions.AmbientOcclusion, RunOptions.SetAmbientOcclusion);
                view.window.gameObject.SetActive(DesktopDisplaySettings.Available);
                view.editorHint.gameObject.SetActive(!DesktopDisplaySettings.Available && Application.isEditor);
                ui.Bind(view.window, WindowSettings);
                ui.Bind(view.frameRateLimit, () => FrameRateSettings());
                break;
            }
            case Tab.Controls:
            {
                var view = OpenPanel(ui.Screens.controlsSettings, settingsPanel);
                ui.Range(view.mouseSensitivity, 5, 60, Mathf.Round(RunOptions.LookSensitivity * 20),
                    v => (v / 20f).ToString("0.00") + "×", v => RunOptions.SetSensitivity(v / 20f));
                ui.Toggle(view.invertMouseY, () => RunOptions.InvertLook, RunOptions.SetInvert);
                ui.Toggle(view.radioCharging, () => RunOptions.ToggleRadioCharge, RunOptions.SetToggleRadioCharge, HoldToggle);
                ui.Bind(view.bindings, () =>
                {
                    page = Page.Bindings;
                    bindings = new ControlBindingsView(ui, OpenOptions);
                    bindings.Open();
                });
                break;
            }
            case Tab.Gameplay:
            {
                var view = OpenPanel(ui.Screens.gameplaySettings, settingsPanel);
                ui.Toggle(view.damageNumbers, () => RunOptions.DamageNumbers, RunOptions.SetNumbers);
                ui.Toggle(view.weaponHitmarkers, () => RunOptions.Hitmarkers, RunOptions.SetHitmarkers);
                view.resetSave.gameObject.SetActive(catalog != null);
                if (catalog != null)
                    ui.Bind(view.resetSave, ConfirmReset);
                break;
            }
            case Tab.Camera:
            {
                var view = OpenPanel(ui.Screens.cameraSettings, settingsPanel);
                ui.Range(view.onFootFieldOfView, 60, 110, Mathf.Round(RunOptions.FootFieldOfView),
                    Degrees, RunOptions.SetFootFieldOfView);
                ui.Range(view.vehicleFieldOfView, 50, 100, Mathf.Round(RunOptions.VehicleFieldOfView),
                    Degrees, RunOptions.SetVehicleFieldOfView);
                ui.Toggle(view.reducedMotion, () => RunOptions.ReducedMotion, RunOptions.SetReducedMotion);
                break;
            }
            case Tab.Gamepad:
            {
                var view = OpenPanel(ui.Screens.gamepadSettings, settingsPanel);
                ui.Range(view.horizontalSensitivity, 5, 60, Mathf.Round(RunOptions.PadHorizontal * 20),
                    v => (v / 20f).ToString("0.00") + "×", v => RunOptions.SetPadHorizontal(v / 20f));
                ui.Range(view.verticalSensitivity, 5, 60, Mathf.Round(RunOptions.PadVertical * 20),
                    v => (v / 20f).ToString("0.00") + "×", v => RunOptions.SetPadVertical(v / 20f));
                ui.Range(view.movementDeadZone, 0, 50, Mathf.Round(RunOptions.MoveDeadZone * 100),
                    Percent, v => RunOptions.SetMoveDeadZone(v / 100f));
                ui.Range(view.lookDeadZone, 0, 50, Mathf.Round(RunOptions.LookDeadZone * 100),
                    Percent, v => RunOptions.SetLookDeadZone(v / 100f));
                ui.Toggle(view.invertStickY, () => RunOptions.PadInvertY, RunOptions.SetPadInvert);
                ui.Toggle(view.swapSticks, () => RunOptions.SwapSticks, RunOptions.SetSwapSticks);
                break;
            }
        }
        settingsContent.alpha = switching ? .45f : 1f;
        ui.Wire(optionsRailCount, active, active);
    }

    private T OpenPanel<T>(T prefab, RectTransform parent) where T : MonoBehaviour
    {
        var panel = UnityEngine.Object.Instantiate(prefab, parent, false);
        settingsContent = panel.GetComponent<CanvasGroup>();
        return panel;
    }

    private void WindowSettings()
    {
        window = new DesktopDisplaySettings();
        page = Page.Window;
        var view = ui.Begin(ui.Screens.windowSettings);
        view.modeLabel.text = ModeName(window.Mode);
        ui.Bind(view.mode, () =>
        {
            window.ToggleMode();
            view.modeLabel.text = ModeName(window.Mode);
        });
        view.resolution.text = SizeName(window.Size);
        view.previous.gameObject.SetActive(window.SizeCount > 1);
        view.next.gameObject.SetActive(window.SizeCount > 1);
        ui.Bind(view.previous, () => { window.StepSize(-1); view.resolution.text = SizeName(window.Size); });
        ui.Bind(view.next, () => { window.StepSize(1); view.resolution.text = SizeName(window.Size); });
        ui.Bind(view.apply, PreviewWindow);
        ui.Bind(view.back, OpenOptions);
        view.hint.text = PauseShortcut + "   Back";
        ui.Wire(0, view.mode);
    }

    private void FrameRateSettings(bool focusSync = false)
    {
        page = Page.FrameRate;
        var view = ui.Begin(ui.Screens.frameRate);
        TextMeshProUGUI syncLabel = null;
        int index = Array.IndexOf(FrameLimits, RunOptions.FrameRateLimit);
        var limit = ui.Range(view.limit, 0, FrameLimits.Length - 1, Mathf.Max(0, index),
            v => FrameLimits[(int)v] == 0 ? "Unlimited" : FrameLimits[(int)v] + " FPS", v =>
            {
                RunOptions.SetFrameRateLimit(FrameLimits[(int)v]);
                syncLabel.text = OnOff(QualitySettings.vSyncCount > 0);
            });
        syncLabel = ui.Toggle(view.sync, () => QualitySettings.vSyncCount > 0, on =>
        {
            RunOptions.SetVSync(on);
            FrameRateSettings(true);
        });
        var sync = syncLabel.GetComponentInParent<SalvageMenuButton>();
        ui.Bind(view.back, OpenOptions);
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
        var view = ui.Begin(ui.Screens.displayPreview);
        view.size.text = ModeName(window.Mode) + "   /   " + SizeName(window.Size);
        timeLeft = view.timer;
        lastSeconds = -1;
        UpdatePreviewTimer();
        ui.Bind(view.keep, () =>
        {
            window.Keep();
            OpenOptions();
        });
        ui.Bind(view.revert, RevertWindow);
        view.hint.text = PauseShortcut + "   Revert";
        ui.Wire(1, view.keep, view.keep);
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
        var view = ui.Begin(ui.Screens.resetSave);
        ui.Bind(view.cancel, Back);
        ui.Bind(view.erase, () =>
        {
            catalog.ResetProgress();
            returnToTitle();
        });
        ui.Wire(1, view.cancel, view.cancel);
    }

    internal void Confirm(ExitAction action)
    {
        page = Page.Confirmation;
        pendingExit = action;
        var view = ui.Begin(ui.Screens.confirmExit);
        view.title.text = action == ExitAction.MainMenu ? "Return to main menu?" : ActionName(action) + "?";
        ui.Bind(view.keep, Back);
        ui.Bind(view.leave, () => menu.Leave(action));
        view.leave.Caption.text = ActionName(action);
        view.hint.text = PauseShortcut + "   Cancel";
        ui.Wire(1, view.keep, view.keep);
    }
}
