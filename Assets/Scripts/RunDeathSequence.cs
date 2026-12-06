using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(PauseMenu))]
[DisallowMultipleComponent]
public sealed class RunDeathSequence : MonoBehaviour
{
    private enum Phase { Alive, FatalHit, Falling, CashOut, Report, Leaving }
    [SerializeField] private PlayerHealth player;
    [SerializeField] private Camera firstPersonCamera;
    [SerializeField] private Canvas gameplayHUD;
    [Tooltip("Real seconds from the fatal hit to the report.")]
    [SerializeField, Range(1.8f, 5f)] private float fallDuration = 3.05f;
    [SerializeField, Range(2f, 8f)] private float cameraThrowSpeed = 4.8f;
    [SerializeField] private AudioClip shutdownSound;
    [SerializeField] private AudioClip cameraLandingSound;
    [SerializeField, Range(0f, 1f)] private float shutdownVolume = .65f;
    [SerializeField, Range(0f, 1f)] private float landingVolume = .45f;

    [SerializeField] private AudioClip tokenPayoutSound;

    private static RunDeathSequence owner;
    internal static bool Active => owner != null;
    private Phase phase;
    private RunReport snapshot;
    private RunDeathView view;
    private PauseMenu pause;
    private AudioSource sound;
    private BGMScript music;
    private float age;
    private bool playedShutdown;
    private bool previousAudioPause;
    private CanvasGroup hudGroup;
    private float initialHudAlpha;
    private Rigidbody dropped;
    private Vector3 momentum;

    private void Awake()
    {
        pause = GetComponent<PauseMenu>();
        sound = gameObject.AddComponent<AudioSource>();
        sound.playOnAwake = false;
        sound.spatialBlend = 0;
        sound.ignoreListenerPause = true;
    }

    private void OnEnable()
    {
        if (player != null) player.Died += FatalHit;
    }

    private void FatalHit()
    {
        if (phase != Phase.Alive || Active) return;
        owner = this;
        phase = Phase.FatalHit;
        previousAudioPause = AudioListener.pause;
        var horde = HordeManager.Instance;
        snapshot = new RunReport(player, horde);
        VSTokens.Credit(snapshot.KillTokens);
        if (horde != null) horde.EndRun();
        var motor = player.GetComponent<CharacterController>();
        if (motor != null && motor.enabled) momentum = motor.velocity;
        // Defer detaching the camera and disabling the player until the damage/physics callback returns.
    }

    private void LateUpdate()
    {
        if (phase == Phase.Alive || phase == Phase.Leaving) return;
        if (phase == Phase.FatalHit) BeginFall();
        if (phase == Phase.Falling && age < fallDuration)
        {
            age = Mathf.Min(fallDuration, age + Time.unscaledDeltaTime);
            if (music != null) music.SetDeathMix(Mathf.SmoothStep(0f, 1f, age / fallDuration));
        }
        if (phase == Phase.Falling)
        {
            float t = Mathf.Clamp01(age / fallDuration);
            // A short hit-stop makes the hit readable before the throw carries the view away.
            float release = Mathf.SmoothStep(.035f, .94f, Mathf.InverseLerp(.09f, .25f, age));
            Time.timeScale = Mathf.Lerp(release, .26f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.32f, .85f, t)));
            if (hudGroup != null) hudGroup.alpha = initialHudAlpha * (1f - Mathf.SmoothStep(0f, 1f, age / .43f));
            if (!playedShutdown && t >= .22f)
            {
                playedShutdown = true;
                if (shutdownSound != null) sound.PlayOneShot(shutdownSound, shutdownVolume);
            }
            view.Impact(t);
            bool skip = age > .55f && (Input.GetButtonDown("Submit") || Input.GetButtonDown("Cancel"));
            if (t >= 1f || skip) BeginCashOut();
            return;
        }
        if (phase == Phase.CashOut)
        {
            age += Time.unscaledDeltaTime;
            bool complete = view.CashOutFrame(Time.unscaledDeltaTime);
            if (complete || (age > .35f && (Input.GetButtonDown("Submit") || Input.GetButtonDown("Cancel"))))
            {
                phase = Phase.Report;
                view.Overview();
            }
            return;
        }
        view.Animate(Time.unscaledDeltaTime);
        if (Input.GetButtonDown("Cancel")) view.Back();
        if (Input.GetKeyDown(KeyCode.Tab))
            view.StepFocus(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1);
    }

    private void BeginFall()
    {
        pause.CloseForRunEnd();
        var inventory = player.GetComponent<PlayerInventory>();
        if (inventory != null) inventory.CloseForRunEnd();
        var radio = player.GetComponent<PlayerRadio>();
        if (radio != null) radio.ShutDownForDeath();
        var director = HordeManager.Instance != null ? HordeManager.Instance.TarotDirector : null;
        if (director != null && director.IsOpen) director.CancelEncounter();

        if (firstPersonCamera != null)
            dropped = FallenCamera.Drop(firstPersonCamera, momentum, player.FatalImpactDirection, cameraThrowSpeed,
                sound, cameraLandingSound, landingVolume);
        player.gameObject.SetActive(false);

        if (gameplayHUD != null)
        {
            hudGroup = gameplayHUD.GetComponent<CanvasGroup>();
            if (hudGroup == null) hudGroup = gameplayHUD.gameObject.AddComponent<CanvasGroup>();
            initialHudAlpha = hudGroup.alpha;
            hudGroup.interactable = false;
            hudGroup.blocksRaycasts = false;
        }
        music = FindObjectOfType<BGMScript>();
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = false;
        view = new RunDeathView(this, pause.CreateLayout("Run report"), snapshot);
        phase = Phase.Falling;
    }

    private void BeginCashOut()
    {
        if (dropped != null)
        {
            dropped.collisionDetectionMode = CollisionDetectionMode.Discrete;
            dropped.isKinematic = true;
        }
        if (hudGroup != null) hudGroup.alpha = 0;
        AudioListener.pause = true;
        Time.timeScale = 0;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        phase = Phase.CashOut;
        age = 0f;
        view.BeginCashOut(sound, tokenPayoutSound);
    }

    internal void Leave(bool toMainMenu)
    {
        if (phase != Phase.Report) return;
        phase = Phase.Leaving;
        RunOptions.Save();
        SceneManager.LoadScene(toMainMenu ? "MainMenu" : gameObject.scene.name);
    }

    private void OnDisable()
    {
        if (player != null) player.Died -= FatalHit;
    }

    private void OnDestroy()
    {
        if (owner != this) return;
        owner = null;
        AudioListener.pause = previousAudioPause;
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (music != null) music.SetDeathMix(0f);
        view?.Dispose();
    }
}
