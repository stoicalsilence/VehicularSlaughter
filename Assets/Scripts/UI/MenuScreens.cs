using UnityEngine;

[CreateAssetMenu(menuName = "UI/Menu Screens")]
public sealed class MenuScreens : ScriptableObject
{
    [Header("Run transition and results")]
    public ChallengesCanvas challenges;
    public LoadoutCanvas challengeLoadout;
    public LoadingCanvas loading;
    public ImpactCanvas impact;
    public PayoutCanvas payout;
    public ReportCanvas report;
    [Header("Pause and settings")]
    public PauseCanvas pause;
    public OptionsCanvas options;
    public AudioSettingsCanvas audioSettings;
    public DisplaySettingsCanvas displaySettings;
    public ControlsSettingsCanvas controlsSettings;
    public GameplaySettingsCanvas gameplaySettings;
    public CameraSettingsCanvas cameraSettings;
    public GamepadSettingsCanvas gamepadSettings;
    public WindowSettingsCanvas windowSettings;
    public FrameRateCanvas frameRate;
    public DisplayPreviewCanvas displayPreview;
    public ResetSaveCanvas resetSave;
    public ConfirmExitCanvas confirmExit;
    public PrinterCanvas printer;
    public RequisitionCanvas requisition;
    [Header("Input bindings")]
    public BindingsCanvas bindings;
    public BindingListCanvas bindingList;
    public BindingRowCanvas bindingRow;
    public CapturePadCanvas capturePad;
    public CaptureKeyCanvas captureKey;
    public PadSwapCanvas padSwap;
    public KeyConflictCanvas keyConflict;
    public ResetBindingsCanvas resetBindings;
    [Header("Build details")]
    public BuildDetailsCanvas buildDetails;
    public ItemRowCanvas itemRow;
    public TarotRowCanvas tarotRow;
    public StatHeadingCanvas statHeading;
    public StatRowCanvas statRow;
}
