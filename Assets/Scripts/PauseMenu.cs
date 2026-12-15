using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.PostProcessing;

[DefaultExecutionOrder(-200)]
public sealed class PauseMenu : MonoBehaviour
{
    // Keep references and callbacks on existing scene instances valid.
    public GameObject pauseMenuUI;
    [Header("Menu audio")]
    public AudioClip pauseSound;
    [Tooltip("Played on button activation. Multiple clips cycle in order.")]
    [SerializeField] private AudioClip[] buttonClickSounds;
    [SerializeField, Range(0f, 1f)] private float buttonClickVolume = .65f;

    [Header("Presentation")]
    [SerializeField] private PostProcessVolume gameplayVolume;
    [SerializeField] private TMP_FontAsset headingFont;
    [SerializeField] private TMP_FontAsset bodyFont;

    private static PauseMenu owner;
    public static bool GameIsPaused { get; private set; }
    public static bool HandlesEscape => owner != null && owner.isActiveAndEnabled;

    private PauseMenuView view;
    private float previousScale;
    private CursorLockMode previousLock;
    private bool previousVisible, resumeRequested;
    private GameObject previousSelection;
    private AudioSource menuAudio;
    private int nextClickSound;
    internal GameplayPostProcessing PostProcessing { get; private set; }

    private void OnEnable() { owner = this; }

    private void Awake()
    {
        if (pauseMenuUI != null) pauseMenuUI.SetActive(false);
        menuAudio = gameObject.AddComponent<AudioSource>();
        menuAudio.playOnAwake = false;
        menuAudio.spatialBlend = 0f;
        menuAudio.ignoreListenerPause = true;
        if (gameplayVolume != null) PostProcessing = new GameplayPostProcessing(gameplayVolume);
    }

    private void Update()
    {
        if (owner != this || RunDeathSequence.Active) return;
        if (GameIsPaused && view.HandleInput()) return;
        if (Input.GetKeyDown(KeyCode.Escape) || (GameIsPaused && Input.GetButtonDown("Cancel")) ||
            GameInput.Down(GameAction.Pause))
        {
            if (GameIsPaused) view.Back();
            else Pause();
        }
        else if (GameIsPaused && Input.GetKeyDown(KeyCode.Tab))
            view.StepFocus(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1);
    }

    private void LateUpdate()
    {
        if (!GameIsPaused || owner != this) return;
        // Release after gameplay Update so a menu submit cannot also fire or interact.
        if (resumeRequested) Close();
        else view.Animate(Time.unscaledDeltaTime);
    }

    public void Pause()
    {
        if (owner != this || GameIsPaused || RunDeathSequence.Active || Time.timeScale <= 0f ||
            TarotEncounterDirector.IsModalOpen || StatTradeSystem.IsAnyOpen) return;

        if (view == null) view = new PauseMenuView(this);
        previousScale = Time.timeScale;
        previousLock = Cursor.lockState;
        previousVisible = Cursor.visible;
        previousSelection = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        GameIsPaused = true;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        view.Open();
        if (pauseSound != null) menuAudio.PlayOneShot(pauseSound, .8f);
    }

    internal SalvageMenuLayout CreateLayout(string canvasName) =>
        new SalvageMenuLayout(headingFont, bodyFont, PlayButtonClick, canvasName);

    internal void PlayButtonClick()
    {
        if (buttonClickSounds == null) return;
        for (int i = 0; i < buttonClickSounds.Length; ++i)
        {
            var clip = buttonClickSounds[nextClickSound % buttonClickSounds.Length];
            nextClickSound = (nextClickSound + 1) % buttonClickSounds.Length;
            if (clip == null) continue;
            menuAudio.PlayOneShot(clip, buttonClickVolume);
            return;
        }
    }

    public void Resume()
    {
        if (owner == this && GameIsPaused) resumeRequested = true;
    }

    public void MainMenu()
    {
        if (GameIsPaused && Application.CanStreamedLevelBeLoaded("MainMenu"))
            view.Confirm(PauseMenuView.ExitAction.MainMenu);
    }

    public void QuitGame()
    {
        if (GameIsPaused) view.Confirm(PauseMenuView.ExitAction.Quit);
    }

    internal void Leave(PauseMenuView.ExitAction action)
    {
        if (!GameIsPaused || owner != this) return;
        Close();
        if (action == PauseMenuView.ExitAction.Quit)
        {
            QuitApplication();
            return;
        }

        Time.timeScale = 1f;
        if (action == PauseMenuView.ExitAction.MainMenu)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SceneManager.LoadScene("MainMenu");
        }
        else SceneManager.LoadScene(gameObject.scene.buildIndex);
    }

    internal static void QuitApplication()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    internal void CloseForRunEnd()
    {
        if (GameIsPaused && owner == this) Close();
    }

    private void Close()
    {
        resumeRequested = false;
        GameIsPaused = false;
        view.Hide();
        Time.timeScale = previousScale;
        Cursor.lockState = previousLock;
        Cursor.visible = previousVisible;
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(previousSelection != null && previousSelection.activeInHierarchy
                ? previousSelection : null);
        previousSelection = null;
        RunOptions.Save();
    }

    private void OnApplicationPause(bool paused) { if (paused) RunOptions.Save(); }

    private void OnDisable()
    {
        if (owner != this) return;
        if (GameIsPaused) Close();
        owner = null;
    }

    private void OnDestroy()
    {
        view?.Dispose();
        PostProcessing?.Dispose();
    }
}
