using DG.Tweening;
using Q3Movement;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Player hitscan weapon. A vehicle mount can supply aim while the rider keeps the same gun.
/// Weapon behaviour is defined by stats rather than weapon-specific classes:
/// pellets + spread can create a shotgun, high fire rate can create an SMG, etc.
///
/// The Animator should be on the first-person arms root, with the weapon beneath it,
/// so one set of clips animates the arms and weapon together.
/// Requires DOTween and the project's ITurretDamageable / AudioManager systems.
/// </summary>
[DisallowMultipleComponent]
public sealed partial class PlayerGun : MonoBehaviour
{
    [System.Serializable]
    public sealed class WeaponViewmodel
    {
        public PlayerGunProfile profile;
        public Animator animator;
        public Transform muzzlePoint;
        public GameObject muzzleFlash;
        public Transform casingEjectPoint;
    }

    [Header("Starting Weapon")]
    [Tooltip("Applied once in Awake. Leave empty to use the original PlayerStats and PlayerGun settings. Changing this during a run does not switch weapons.")]
    [SerializeField] private PlayerGunProfile startingWeaponProfile;
    [Tooltip("Connect each profile to its arms rig and scene attachment points. Only the selected rig is enabled at run start.")]
    [SerializeField] private WeaponViewmodel[] weaponViewmodels = new WeaponViewmodel[0];

    public PlayerGunProfile ActiveProfile { get; private set; }
    // RunStartSpawn also needs the selection before this component's Awake.
    internal PlayerGunProfile StartingProfile => RunLoadout.Weapon != null
        ? RunLoadout.Weapon.weapon : startingWeaponProfile;

    /// <summary>For future pre-run selection. Call before this component's Awake (for example on an inactive player).</summary>
    public bool SetStartingWeapon(PlayerGunProfile profile)
    {
        if (AmmoInitialized) return false;
        startingWeaponProfile = profile;
        return true;
    }

    [Header("References")]

    public PlayerStats playerStats;
    private PlayerInventory playerInventory;
    private PlayerHealth playerHealth;

    [Tooltip("The player's first-person camera. Auto-found in children when left empty.")]
    [SerializeField] private Camera playerCamera;

    [Tooltip("Used to prevent firing/reloading while the player occupies a vehicle.")]
    [SerializeField] private PlayerVehicleInteractor vehicleInteractor;

    [Tooltip("Animator on the first-person arms root. The weapon should be a child of the animated rig.")]
    [SerializeField] private Animator weaponAnimator;

    public GameObject ViewmodelRoot => weaponAnimator != null ? weaponAnimator.gameObject : null;

    [Tooltip("Optional muzzle position. If empty, shots originate from the camera.")]
    [SerializeField] private Transform muzzlePoint;

    [SerializeField] private GameObject muzzleFlash;
    [SerializeField] private Material openingShotSmoke;
    internal Material TrailMaterial => openingShotSmoke;

    [Header("Audio")]
    [SerializeField] private AudioClip critSound;
    [SerializeField] private AudioClip overcritSound;
    [SerializeField] private AudioClip overcritSound2;
    [SerializeField] private AudioClip overcritSound3;
    [SerializeField] private AudioClip overcritSound4;

    private CarController carController;

    [Header("Evil Eye")]
    [SerializeField, Range(0f, 1f)] private float evilEyeLossFraction = .2f;
    [SerializeField, Min(0)] private int evilEyeMinimumLoss = 3;
    [SerializeField, Min(0)] private int evilEyeMaximumLoss = 10;
    private int evilEyeBonusDamage;
    private int evilEyeWeakpointKillsThisShot;
    internal int EvilEyeBonusDamage => playerInventory != null && playerInventory.HasItemByName("Evil Eye") ? evilEyeBonusDamage : -1;
    public float damagePerPellet => playerStats.gunDamagePerPellet;

    public int pelletsPerShot => playerStats.gunPelletsPerShot;

    public float knockbackForce => playerStats.gunKnockbackForce;

    public float fireRate => mount != null ? mount.EffectiveFireRate : playerStats.gunFireRate *
        (playerInventory != null ? playerInventory.ExtensionCordMultiplier : 1f);

    public float accuracySpreadDegrees => playerStats.gunAccuracySpreadDegrees;

    public bool automaticFire = true;

    public float criticalChance => playerStats.gunCriticalChance;

    public float criticalDamageMultiplier => playerStats.gunCriticalDamageMultiplier;

    public int magazineSize => mount != null ? mount.MagazineSize : playerStats.gunMagazineSize;
    public float reloadDuration => mount != null ? mount.EffectiveReloadTime : playerStats.gunReloadDuration;

    private TurretGun mount;
    private float reloadBaseDuration;
    internal bool ReadyForMountedShot => mount != null && isActiveAndEnabled && !isReloading &&
        (!UsesBoltAction || (boltStage == BoltStage.Idle && !boltNeedsCycle)) && currentAmmo > 0 && Time.time >= nextShotTime;

    internal void SetMount(TurretGun value)
    {
        if (mount == value) return;
        mount = value;
        if (hitmarker != null) hitmarker.Clear();
        // An extended magazine stays on the rack. Never manufacture rounds on entry.
        if (mount == null)
        {
            currentAmmo = Mathf.Min(currentAmmo, MagazineSize);
            if (isReloading && !UsesBoltAction)
                PlayReloadAnimation(reloadDuration, ReloadProgress);
        }
        UpdateReloadSpeed();
    }

    private void UpdateReloadSpeed()
    {
        if (!isReloading) return;
        if (UsesBoltAction) RetimeBoltReload();
        else if (reloadSequence != null && reloadSequence.IsActive())
            reloadSequence.timeScale = reloadBaseDuration / Mathf.Max(.01f, reloadDuration);
    }

    public bool reloadAutomaticallyWhenEmpty = true;

    public float maxShotDistance => playerStats.gunMaxShotDistance;


    [Header("Input")]
    [Range(0, 2)]
    [SerializeField] private int fireMouseButton = 0;
    [SerializeField] private KeyCode reloadKey = KeyCode.R;


    [Header("Hit Detection")]
    [Tooltip("Layers that can be hit by shots. Exclude the player and weapon layers to prevent self-hits.")]
    [SerializeField] private LayerMask shotLayers = ~0;

    [Tooltip("A hit on an ITurretDamageable object uses metal impact particles, as do objects on these layers.")]
    [SerializeField] private LayerMask metalImpactLayers = 1 << 7;

    [SerializeField] private string damageMessage = "TakeDamage";

    [Header("Weakpoint Hits (on foot only)")]
    [SerializeField] private bool enableWeakpointDamage = true;
    [Tooltip("Aim the muzzle at the first damageable surface under the spread-adjusted crosshair, while retaining the original piercing reach and muzzle obstruction checks.")]
    [SerializeField] private bool convergeOnCrosshairHit = true;
    [SerializeField] private AudioClip weakpointHitSound;
    [SerializeField, Range(0f, 1f)] private float weakpointSoundVolume = .85f;
    [Tooltip("Optional impact prefab replacing normal metal sparks on weakpoint hits.")]
    [SerializeField] private GameObject weakpointImpactParticles;
    [Tooltip("Optional screen-space HUD hitmarker. Assign the component near the crosshair.")]
    [SerializeField] private HUDWeaponHitmarker hitmarker;
    private bool playedWeakpointSoundThisShot;
    private bool weakpointHitThisShot;
    private int shotCritTier;
    private bool confirmedHitThisShot;
    private struct ThunderImpact
    {
        public Vector3 point;
        public Vector3 normal;
        public float damage;
        public Component target;
    }
    private struct RicochetImpact
    {
        public Vector3 point;
        public float damage;
        public Component target;
    }

    [Header("Thunder Round")]
    [SerializeField, Min(0.1f)] private float thunderRoundRadius = 4.5f;
    [SerializeField, Range(0f, 1f)] private float thunderRoundDamageFraction = .25f;

    [Header("Arrow Ricochet")]
    [SerializeField, Min(0.1f)] private float arrowRicochetRange = 9f;
    [SerializeField, Range(0f, 1f)] private float arrowFirstJumpDamageFraction = .4f;
    [SerializeField, Range(0f, 1f)] private float arrowLaterJumpRetention = .85f;


    [Header("Impact Effects")]
    [SerializeField] private GameObject metalImpactParticles;
    internal Material ShockwaveMaterial => metalImpactParticles != null
        ? metalImpactParticles.GetComponentInChildren<ParticleSystemRenderer>(true)?.sharedMaterial
        : null;
    [SerializeField] private GameObject dirtImpactParticles;

    [Min(0.1f)]
    [SerializeField] private float impactParticleLifetime = 5f;

    [SerializeField] private AudioClip dirtImpactSound;

    [Range(0f, 1f)]
    [SerializeField] private float impactSoundVolume = 0.8f;


    [Header("Viewmodel Sway")]
    [Tooltip("Maximum angle the arms can trail the camera during a fast turn.")]
    [SerializeField, Range(0f, 6f)] private float maxSwayAngle = 3f;

    [Tooltip("Peak downward travel of the arms on takeoff, in metres.")]
    [SerializeField, Range(0f, 0.05f)] private float takeoffDip = 0.012f;
    [Tooltip("Peak downward travel on a hard landing, in metres. Softer landings scale down.")]
    [SerializeField, Range(0f, 0.08f)] private float maxLandingDip = 0.035f;

    private Q3PlayerController movement;
    private float dipImpulse;
    private Transform swayPivot;
    private Vector3 previousViewForward;
    private bool muzzleFollowsSway;

    [Header("Weapon Animation")]
    [SerializeField] private AnimationClip idleAnim;

    [SerializeField] private AnimationClip shootAnim;

    [SerializeField] private AnimationClip reloadAnim;

    [Tooltip("Animator layer containing the Idle, Fire and Reload states. Usually 0 (Base Layer).")]
    [Min(0)]
    [SerializeField] private int animatorLayer = 0;

    [Min(0f)]
    [SerializeField] private float animationBlendTime = 0.04f;

    [Min(0.01f)]
    [SerializeField] private float reloadAnimationReferenceDuration = 2.2f;

    [SerializeField] private string reloadSpeedParameter = "ReloadSpeed";

    [Header("Bolt Action (optional)")]
    [SerializeField] private BoltActionAnimationSettings boltAction = new BoltActionAnimationSettings();


    [Header("Muzzle Flash")]
    [Min(0.01f)]
    [SerializeField] private float muzzleFlashDuration = 0.06f;

    [SerializeField] private Vector2 muzzleFlashRandomX = new Vector2(0f, 360f);


    [Header("Bullet Casings")]
    [SerializeField] private GameObject casingPrefab;
    [SerializeField] private Transform casingEjectPoint;

    [Min(0.1f)]
    [SerializeField] private float casingLifetime = 4f;

    [SerializeField] private Vector2 casingSideForce = new Vector2(1.2f, 2.4f);
    [SerializeField] private Vector2 casingUpForce = new Vector2(0.5f, 1.2f);

    [Min(0f)]
    [SerializeField] private float casingRandomTorque = 8f;


    [Header("Audio")]
    [SerializeField] private AudioClip fireSound;

    [Range(0f, 1f)]
    [SerializeField] private float fireSoundVolume = 1f;

    [Tooltip("Played by the PlayReloadSound animation event, not automatically at reload start.")]
    [SerializeField] private AudioClip reloadSound;

    [Tooltip("Optional sounds called by animation events on the arms Animator.")]
    [SerializeField] private AudioClip magazineOutSound;
    [SerializeField] private AudioClip magazineInSound;
    [SerializeField] private AudioClip boltActionSound;
    [SerializeField] private AudioClip shellInsertSound;

    [Range(0f, 1f)]
    [SerializeField] private float reloadSoundVolume = 0.8f;


    // Runtime state.
    private int currentAmmo;
    private bool isReloading;
    private float nextShotTime;
    private float muzzleFlashOffTime;

    private Sequence reloadSequence;
    private bool reloadPaused;
    private float pausedAt, pausedAnimatorSpeed;

    // Read-only HUD access. The weapon remains the authority for ammo and reloads.
    public int CurrentAmmo => currentAmmo;
    public int EmergencyShotsRemaining { get; private set; }
    public int MagazineSize => playerStats != null ? Mathf.Max(1, magazineSize) : 0;
    public bool IsReloading => isReloading;

    public bool AmmoInitialized { get; private set; }
    public float ReloadProgress => UsesBoltAction ? BoltReloadProgress :
        isReloading && reloadSequence != null && reloadSequence.IsActive()
        ? Mathf.Clamp01(reloadSequence.ElapsedPercentage(false)) : 0f;


    // Cached Animator data.
    private int idleStateHash;
    private int fireStateHash;
    private int reloadStateHash;
    private int reloadSpeedParameterHash;

    private bool hasIdleState;
    private bool hasFireState;
    private bool hasReloadState;
    private bool hasReloadSpeedParameter;

    private float originalAnimatorSpeed = 1f;
    private bool usingAnimatorSpeedFallback;

    private bool CanUseWeapon
    {
        get
        {
            if (vehicleInteractor != null && vehicleInteractor.IsInVehicle)
                return false;

            if (RunChallenge.Armless) return false;
            // PlayerVehicleInteractor disables this camera while the player is in the car.
            return playerCamera != null && playerCamera.enabled;
        }
    }


    private void Awake()
    {
        GameInput.RegisterLegacyDefault(GameAction.Reload, reloadKey);
        GameInput.RegisterLegacyDefault(GameAction.Fire, (KeyCode)((int)KeyCode.Mouse0 + Mathf.Clamp(fireMouseButton, 0, 6)));
        if (playerStats == null)
            playerStats = GetComponentInParent<PlayerStats>();

        if (playerStats == null)
        {
            Debug.LogError("PlayerGun: PlayerStats not found!", this);
            enabled = false;
            return;
        }

        if (playerCamera == null)
            playerCamera = GetComponentInChildren<Camera>(true);
        carController = FindObjectOfType<CarController>();
        if (vehicleInteractor == null)
            vehicleInteractor = GetComponent<PlayerVehicleInteractor>();

        SetStartingWeapon(StartingProfile);
        if (!ApplyStartingWeapon())
        {
            enabled = false;
            return;
        }

        if (weaponAnimator == null)
            weaponAnimator = GetComponentInChildren<Animator>(true);

        currentAmmo = Mathf.Max(1, magazineSize);
        AmmoInitialized = true;

        if (muzzleFlash != null)
        {
            muzzleFlash.SetActive(false);
        }

        if (playerCamera == null)
            Debug.LogError("PlayerGun: Assign the player's first-person camera.", this);

        playerInventory = GetComponent<PlayerInventory>();
        playerHealth = GetComponent<PlayerHealth>();
        if (playerHealth != null) playerHealth.DamageTaken += LoseEvilEyeStacks;

        // Give the camera-mounted arms an independent offset above their animated pose.
        if (playerCamera != null && weaponAnimator != null &&
            weaponAnimator.transform.parent == playerCamera.transform)
        {
            swayPivot = new GameObject("Viewmodel Sway").transform;
            swayPivot.SetParent(playerCamera.transform, false);
            weaponAnimator.transform.SetParent(swayPivot, false);
            muzzleFollowsSway = muzzlePoint != null && muzzlePoint.IsChildOf(swayPivot);
            movement = GetComponentInParent<Q3PlayerController>();
        }

        CacheAnimatorData();
        if (RunChallenge.Armless)
        {
            if (ViewmodelRoot != null) ViewmodelRoot.SetActive(false);
            enabled = false;
        }
    }

    private bool ApplyStartingWeapon()
    {
        if (startingWeaponProfile == null) return true;

        WeaponViewmodel selected = null;
        foreach (WeaponViewmodel viewmodel in weaponViewmodels)
        {
            if (viewmodel != null && viewmodel.profile == startingWeaponProfile)
            {
                selected = viewmodel;
                break;
            }
        }
        if (selected == null || selected.animator == null)
        {
            Debug.LogError("PlayerGun: Starting weapon needs a matching Weapon Viewmodels entry with an Animator.", this);
            return false;
        }

        var profile = startingWeaponProfile;
        profile.ApplyStartingStats(playerStats);
        ActiveProfile = profile;
        weaponAnimator = selected.animator;
        muzzlePoint = selected.muzzlePoint;
        muzzleFlash = selected.muzzleFlash;
        casingEjectPoint = selected.casingEjectPoint;
        weaponAnimator.runtimeAnimatorController = profile.animatorController;
        automaticFire = profile.automaticFire;
        reloadAutomaticallyWhenEmpty = profile.reloadAutomaticallyWhenEmpty;
        idleAnim = profile.idleAnim;
        shootAnim = profile.shootAnim;
        reloadAnim = profile.reloadAnim;
        animatorLayer = profile.animatorLayer;
        animationBlendTime = profile.animationBlendTime;
        reloadAnimationReferenceDuration = profile.reloadAnimationReferenceDuration;
        reloadSpeedParameter = profile.reloadSpeedParameter;
        boltAction = profile.boltAction != null ? profile.boltAction.Copy() : new BoltActionAnimationSettings();
        fireSound = profile.fireSound;
        fireSoundVolume = profile.fireSoundVolume;
        reloadSound = profile.reloadSound;
        magazineOutSound = profile.magazineOutSound;
        magazineInSound = profile.magazineInSound;
        boltActionSound = profile.boltActionSound;
        shellInsertSound = profile.shellInsertSound;
        reloadSoundVolume = profile.reloadSoundVolume;
        muzzleFlashDuration = profile.muzzleFlashDuration;
        muzzleFlashRandomX = profile.muzzleFlashRandomX;
        casingPrefab = profile.casingPrefab;
        casingLifetime = profile.casingLifetime;
        casingSideForce = profile.casingSideForce;
        casingUpForce = profile.casingUpForce;
        casingRandomTorque = profile.casingRandomTorque;
        maxSwayAngle = profile.maxSwayAngle;
        takeoffDip = profile.takeoffDip;
        maxLandingDip = profile.maxLandingDip;

        foreach (WeaponViewmodel viewmodel in weaponViewmodels)
            if (viewmodel != null && viewmodel.animator != null)
                viewmodel.animator.gameObject.SetActive(viewmodel.animator == weaponAnimator);

        var animationEvents = weaponAnimator.GetComponent<WeaponAnimationEvents>();
        if (animationEvents == null)
            animationEvents = weaponAnimator.gameObject.AddComponent<WeaponAnimationEvents>();
        animationEvents.Bind(this);

        // The radio temporarily hides and rotates the current weapon arms.
        var radio = GetComponentInParent<PlayerRadio>();
        if (radio != null) radio.weaponArms = ViewmodelRoot;
        return true;
    }


    private void Update()
    {
        if (Time.timeScale <= 0f)
        {
            if (hitmarker != null) hitmarker.Clear();
            return;
        }

        UpdateMuzzleFlash();

        if (mount != null)
        {
            UpdateReloadSpeed();
            if (UsesBoltAction && UpdateBoltAction()) return;
            if (currentAmmo <= 0 && reloadAutomaticallyWhenEmpty) mount.Reload();
            return;
        }

        if (reloadPaused)
        {
            if (!CanUseWeapon) return;
            ResumeVehicleReload();
        }

        if (!CanUseWeapon)
        {
            if (hitmarker != null) hitmarker.Clear();
            if (isReloading)
                CancelReload();
            else if (UsesBoltAction && boltStage != BoltStage.Idle)
            {
                CancelBoltAction();
                PlayIdleAnimation();
            }

            return;
        }

        if (hitmarker != null)
            hitmarker.SetAngerActive(playerHealth != null &&
                playerHealth.CurrentHealth > 0f && playerHealth.CurrentHealth <= playerHealth.MaxHealth * .5f &&
                playerInventory != null && playerInventory.HasItemByName("Angerjuice Injection"));

        if (GameInput.Down(GameAction.Reload))
            BeginReload();

        if (UsesBoltAction && UpdateBoltAction())
            return;

        if (isReloading)
            return;

        if (currentAmmo <= 0)
        {
            if (reloadAutomaticallyWhenEmpty)
                BeginReload();

            return;
        }

        bool fireInput = automaticFire
            ? GameInput.Held(GameAction.Fire)
            : GameInput.Down(GameAction.Fire);

        if (fireInput && Time.time >= nextShotTime)
            FireShot();
    }


    private void OnEnable()
    {
        if (movement != null)
        {
            movement.Jumped += OnJumped;
            movement.Landed += OnLanded;
        }
    }

    private void OnJumped()
    {
        AddViewmodelDip(takeoffDip);
    }

    private void OnLanded(float fallSpeed)
    {
        AddViewmodelDip(maxLandingDip * Mathf.InverseLerp(1.5f, 14f, fallSpeed));
    }

    private void AddViewmodelDip(float peakDepth)
    {
        // A critically damped impulse peaks at t = 1 with amplitude 1/e.
        // Overlapping contacts (such as a buffered hop) share the stronger dip.
        float remainingDepth = peakDepth + swayPivot.localPosition.y;
        dipImpulse = Mathf.Max(dipImpulse, Mathf.Exp(1f) * remainingDepth);
    }

    private void LateUpdate()
    {
        if (swayPivot == null)
            return;

        if (RunOptions.ReducedMotion || !CanUseWeapon || Time.timeScale <= 0f || !weaponAnimator.gameObject.activeInHierarchy)
        {
            ResetSway();
            return;
        }

        Transform view = playerCamera.transform;
        float dt = Time.unscaledDeltaTime;
        if (previousViewForward != Vector3.zero && dt > 0f)
        {
            // The previous sightline in the new camera frame points opposite the turn.
            // Using forward alone ignores the camera's independent strafe roll.
            Vector3 trail = view.InverseTransformDirection(previousViewForward);
            Vector2 angles = new Vector2(
                -Mathf.Asin(Mathf.Clamp(trail.y, -1f, 1f)),
                Mathf.Atan2(trail.x, trail.z)) * Mathf.Rad2Deg;
            const float fullSwayTurnSpeed = 240f; // degrees per second
            Vector2 offset = Vector2.ClampMagnitude(angles / (dt * fullSwayTurnSpeed), 1f) * maxSwayAngle;
            float blend = 1f - Mathf.Exp(-dt / 0.075f);
            swayPivot.localRotation = Quaternion.Slerp(swayPivot.localRotation,
                Quaternion.Euler(offset.x, offset.y, 0f), blend);
        }
        previousViewForward = view.forward;

        // Exact critically damped return, with peak displacement 55 ms after an impulse.
        float t = Time.deltaTime / 0.055f;
        float decay = Mathf.Exp(-t);
        float depth = (-swayPivot.localPosition.y + dipImpulse * t) * decay;
        swayPivot.localPosition = Vector3.down * depth;
        dipImpulse *= decay;
    }

    private void ResetSway()
    {
        previousViewForward = Vector3.zero;
        dipImpulse = 0f;
        if (swayPivot != null)
        {
            swayPivot.localPosition = Vector3.zero;
            swayPivot.localRotation = Quaternion.identity;
        }
    }

    private void OnDisable()
    {
        if (movement != null)
        {
            movement.Jumped -= OnJumped;
            movement.Landed -= OnLanded;
        }
        ResetSway();
        if (hitmarker != null) hitmarker.Clear();
        CancelReload();

        if (muzzleFlash != null)
            muzzleFlash.SetActive(false);
    }


    private void LoseEvilEyeStacks()
    {
        if (evilEyeBonusDamage <= 0 || EvilEyeBonusDamage < 0) return;
        int loss = Mathf.Clamp(Mathf.RoundToInt(evilEyeBonusDamage * evilEyeLossFraction),
            evilEyeMinimumLoss, Mathf.Max(evilEyeMinimumLoss, evilEyeMaximumLoss));
        evilEyeBonusDamage = Mathf.Max(0, evilEyeBonusDamage - loss);
    }

    private void OnDestroy()
    {
        if (playerHealth != null) playerHealth.DamageTaken -= LoseEvilEyeStacks;
        reloadSequence?.Kill();
        RestoreAnimatorSpeed();
    }


    // --------------------------------------------------
    // ANIMATOR SETUP
    // --------------------------------------------------

    private void CacheAnimatorData()
    {
        if (weaponAnimator == null)
            return;

        originalAnimatorSpeed = weaponAnimator.speed;

        idleStateHash = idleAnim != null ? Animator.StringToHash(idleAnim.name) : 0;
        fireStateHash = shootAnim != null ? Animator.StringToHash(shootAnim.name) : 0;
        reloadStateHash = reloadAnim != null ? Animator.StringToHash(reloadAnim.name) : 0;
        reloadSpeedParameterHash = Animator.StringToHash(reloadSpeedParameter ?? "");

        if (weaponAnimator.runtimeAnimatorController == null)
        {
            Debug.LogWarning("PlayerGun: The assigned weapon Animator has no Runtime Animator Controller.", this);
            return;
        }

        if (animatorLayer < 0 || animatorLayer >= weaponAnimator.layerCount)
        {
            Debug.LogWarning("PlayerGun: Animator Layer index is invalid. Check the Weapon Animation settings.", this);
            return;
        }

        hasIdleState = idleAnim != null && weaponAnimator.HasState(animatorLayer, idleStateHash);
        hasFireState = shootAnim != null && weaponAnimator.HasState(animatorLayer, fireStateHash);
        hasReloadState = reloadAnim != null && weaponAnimator.HasState(animatorLayer, reloadStateHash);

        if (!hasIdleState)
            Debug.LogWarning($"PlayerGun: Idle clip/state '{(idleAnim != null ? idleAnim.name : "unassigned")}' was not found.", this);

        if (!hasFireState && (!UsesBoltAction || shootAnim != null))
            Debug.LogWarning("PlayerGun: Fire clip/state is missing. Shooting will work without a fire animation.", this);

        if (!hasReloadState && !UsesBoltAction)
            Debug.LogWarning("PlayerGun: Reload clip/state is missing. Reloading will work without a reload animation.", this);

        foreach (AnimatorControllerParameter parameter in weaponAnimator.parameters)
        {
            if (parameter.nameHash == reloadSpeedParameterHash &&
                parameter.type == AnimatorControllerParameterType.Float)
            {
                hasReloadSpeedParameter = true;
                break;
            }
        }

        if (!hasReloadSpeedParameter && hasReloadState)
        {
            Debug.LogWarning(
                $"PlayerGun: Float Animator parameter '{reloadSpeedParameter}' was not found. " +
                "Reload speed will be applied to the Animator directly. Add the parameter and use it as the Reload state's Speed Multiplier for finer control.",
                this);
        }
    }


    private void PlayFireAnimation()
    {
        if (!CanAnimate(hasFireState))
            return;

        // CrossFade back into the state at normalized time zero. This also retriggers
        // the fire animation for fast automatic weapons while a previous shot is playing.
        weaponAnimator.CrossFadeInFixedTime(
            fireStateHash,
            Mathf.Max(0f, animationBlendTime),
            animatorLayer,
            0f);
    }


    private void PlayReloadAnimation(float totalReloadDuration, float progress = 0f)
    {
        if (!CanAnimate(hasReloadState))
            return;

        float referenceDuration = Mathf.Max(0.01f, reloadAnimationReferenceDuration);
        float playbackSpeed = referenceDuration / Mathf.Max(0.01f, totalReloadDuration);

        if (hasReloadSpeedParameter)
        {
            weaponAnimator.SetFloat(reloadSpeedParameterHash, playbackSpeed);
        }
        else
        {
            // Fallback for a simple controller without a Speed Multiplier parameter.
            // The arms Animator is dedicated to the first-person weapon rig.
            weaponAnimator.speed = originalAnimatorSpeed * playbackSpeed;
            usingAnimatorSpeedFallback = true;
        }

        weaponAnimator.CrossFadeInFixedTime(
            reloadStateHash,
            Mathf.Max(0f, animationBlendTime),
            animatorLayer,
            progress * referenceDuration);
    }


    private void PlayIdleAnimation()
    {
        RestoreAnimatorSpeed();

        if (!CanAnimate(hasIdleState))
            return;

        weaponAnimator.CrossFadeInFixedTime(
            idleStateHash,
            Mathf.Max(0f, animationBlendTime),
            animatorLayer,
            0f);
    }


    private bool CanAnimate(bool stateExists)
    {
        return weaponAnimator != null &&
               weaponAnimator.isActiveAndEnabled &&
               weaponAnimator.runtimeAnimatorController != null &&
               animatorLayer >= 0 &&
               animatorLayer < weaponAnimator.layerCount &&
               stateExists;
    }


    private void RestoreAnimatorSpeed()
    {
        if (!usingAnimatorSpeedFallback)
            return;

        if (weaponAnimator != null)
            weaponAnimator.speed = originalAnimatorSpeed;

        usingAnimatorSpeedFallback = false;
    }


    // --------------------------------------------------
    // SHOOTING
    // --------------------------------------------------

    private void FireShot()
    {
        if (playerCamera == null) return;
        Vector3 origin = muzzlePoint != null ? muzzlePoint.position : playerCamera.transform.position;
        if (muzzleFollowsSway)
            origin = playerCamera.transform.TransformPoint(swayPivot.InverseTransformPoint(origin));
        if (!UsesBoltAction) PlayFireAnimation();
        ResolveShot(origin, null, default, 0f);

        PlayMuzzleFlash();
        if (UsesBoltAction) BeginBoltShot();
        else EjectCasing();
        if (fireSound != null) AudioManager.Play2D(fireSound, fireSoundVolume);
        if (!UsesBoltAction && currentAmmo <= 0 && reloadAutomaticallyWhenEmpty)
            BeginReload();
    }

    internal void FireMounted(Vector3 origin, Vector3 direction, float distance)
    {
        if (!ReadyForMountedShot) return;
        ResolveShot(origin, mount, direction, distance);
        if (UsesBoltAction)
        {
            BeginBoltShot();
            boltSpentCasing = false; // The rack ejects it at the visible muzzle.
        }
        else if (currentAmmo <= 0 && reloadAutomaticallyWhenEmpty) BeginReload();
    }

    private void ResolveShot(Vector3 shotOrigin, TurretGun rack, Vector3 direction, float distance)
    {
        // HELO and its rocket hitboxes move during Update. Sync only
        // when actually firing during the encounter, once per trigger pull, not per pellet.
        if (BossRocketTarget.HasActive || (HordeManager.Instance != null && HordeManager.Instance.ActiveBoss != null))
            Physics.SyncTransforms();

        evilEyeWeakpointKillsThisShot = 0;
        bool openingShot = currentAmmo == Mathf.Max(1, magazineSize);
        int arrowStacks = playerInventory != null ? Mathf.Min(10, playerInventory.GetStacksByName("Arrow")) : 0;
        int luckyBulletStacks = openingShot && playerInventory != null ? playerInventory.GetStacksByName("Lucky Bullet") : 0;
        int thunderRoundStacks = openingShot && playerInventory != null ? playerInventory.GetStacksByName("Thunder Round") : 0;
        int ramRodStacks = openingShot && playerInventory != null ? playerInventory.GetStacksByName("Ram Rod") : 0;
        var shotTargets = new HashSet<Component>();
        var thunderImpacts = new List<ThunderImpact>();
        RicochetImpact ricochetSeed = default;
        playedWeakpointSoundThisShot = false;
        weakpointHitThisShot = false;
        shotCritTier = 0;
        confirmedHitThisShot = false;

        for (int i = 0; i < Mathf.Max(1, pelletsPerShot); i++)
        {
            if (rack == null)
            {
                if (!TryAimFromCamera(shotOrigin, out direction, out distance)) continue;
            }
            Vector3 ray = rack != null ? ApplyAccuracySpread(direction, rack.GunVisual) : direction;
            FirePellet(shotOrigin, ray, distance, rack, i, luckyBulletStacks, thunderRoundStacks, ramRodStacks,
                shotTargets, thunderImpacts, ref ricochetSeed);
        }

        if (arrowStacks > 0 && ricochetSeed.target != null)
            FireRicochets(ricochetSeed, arrowStacks, thunderRoundStacks, shotTargets, thunderImpacts);

        if (thunderImpacts.Count > 0)
        {
            Material particleMaterial = ShockwaveMaterial;
            foreach (ThunderImpact impact in thunderImpacts)
            {
                ThunderRoundShockwave.Play(impact.point, impact.normal, thunderRoundRadius, particleMaterial);
                ExplosionUtility.DamageEnemies(impact.point, thunderRoundRadius, impact.damage, 0f, impact.target, source: playerInventory);
            }
        }

        // Present one marker per trigger pull, with weakpoints taking priority.
        if (rack == null && confirmedHitThisShot && hitmarker != null)
            hitmarker.Pulse(weakpointHitThisShot, shotCritTier);

        // Award the kills after all pellets resolve, so a kill never boosts
        // another pellet from the same trigger pull.
        if (evilEyeWeakpointKillsThisShot > 0 && playerInventory != null)
            evilEyeBonusDamage += evilEyeWeakpointKillsThisShot * playerInventory.GetStacksByName("Evil Eye");

        // All pellets and pierced targets share the same round, even when the shot misses.
        if (EmergencyShotsRemaining > 0) EmergencyShotsRemaining--;
        currentAmmo = Mathf.Max(0, currentAmmo - 1);
        nextShotTime = Time.time + 1f / Mathf.Max(0.01f, fireRate);
    }

    private bool TryAimFromCamera(Vector3 shotOrigin, out Vector3 muzzleDirection, out float shotTravelDistance)
    {
        muzzleDirection = default;
        shotTravelDistance = 0f;
        Vector3 cameraDirection = ApplyAccuracySpread(playerCamera.transform.forward, playerCamera.transform);

        Ray cameraRay = new Ray(
            playerCamera.transform.position,
            cameraDirection);

        // Keep the original camera obstruction/range limit for piercing.
        // Optionally converge the muzzle ray on the first damageable surface
        // to make the crosshair accurate at close range as well.
        float cameraAimDistance = maxShotDistance;
        float firstDamageableDistance = -1f;

        RaycastHit[] cameraHits = Physics.RaycastAll(
            cameraRay,
            maxShotDistance,
            shotLayers,
            (BossRocketTarget.HasActive || XPCrystal.HasActive) ? QueryTriggerInteraction.Collide : QueryTriggerInteraction.Ignore);

        System.Array.Sort(
            cameraHits,
            (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit cameraHit in cameraHits)
        {
            if (!XPCrystal.IsPlayerWeaponHit(cameraHit.collider)) continue;
            if (XPCrystal.FromHit(cameraHit.collider) != null)
            {
                if (firstDamageableDistance < 0f) firstDamageableDistance = cameraHit.distance;
                continue;
            }
            ITurretDamageable damageable =
                cameraHit.collider.GetComponentInParent<ITurretDamageable>();

            if (damageable != null)
            {
                if (firstDamageableDistance < 0f)
                    firstDamageableDistance = cameraHit.distance;
                continue;
            }

            cameraAimDistance = cameraHit.distance;
            break;
        }

        Vector3 aimPoint =
            cameraRay.origin + cameraRay.direction * cameraAimDistance;

        Vector3 muzzleToAimPoint = aimPoint - shotOrigin;
        float originalTravelDistance = muzzleToAimPoint.magnitude;
        if (convergeOnCrosshairHit && firstDamageableDistance >= 0f)
        {
            Vector3 preciseDirection = cameraRay.GetPoint(firstDamageableDistance) - shotOrigin;
            // Avoid firing backwards if the muzzle has passed the camera hit.
            if (Vector3.Dot(preciseDirection, cameraRay.direction) > .001f)
                muzzleToAimPoint = preciseDirection;
        }
        float muzzleRayDistance = muzzleToAimPoint.magnitude;

        if (muzzleRayDistance <= 0.001f)
            return false;

        muzzleDirection = muzzleToAimPoint / muzzleRayDistance;
        shotTravelDistance = Mathf.Max(originalTravelDistance, muzzleRayDistance) + 0.02f;
        return true;
    }

    private void FirePellet(Vector3 shotOrigin, Vector3 muzzleDirection, float shotTravelDistance, TurretGun rack,
        int pellet, int luckyBulletStacks, int thunderRoundStacks, int ramRodStacks,
        HashSet<Component> shotTargets, List<ThunderImpact> thunderImpacts, ref RicochetImpact ricochetSeed)
    {

        // Collect all hits along the complete trajectory.
        int trailTier = 0;
        Vector3 criticalEnd = shotOrigin;
        Vector3 trailEnd = shotOrigin + muzzleDirection * shotTravelDistance;
        RaycastHit[] hits = Physics.RaycastAll(
            shotOrigin,
            muzzleDirection,
            shotTravelDistance,
            shotLayers,
            (BossRocketTarget.HasActive || XPCrystal.HasActive) ? QueryTriggerInteraction.Collide : QueryTriggerInteraction.Ignore);

        System.Array.Sort(
            hits,
            (a, b) => a.distance.CompareTo(b.distance));

        int piercesRemaining = Mathf.Max(
            0,
            Mathf.FloorToInt(playerStats.pierces));

        int enemiesHit = 0;

        // Prevent multiple colliders on the same enemy from counting separately.
        HashSet<Transform> hitTargets = new HashSet<Transform>();

        bool hitAnyDamageable = false;

        bool hasEvilEye = playerInventory != null &&
                          playerInventory.HasItemByName("Evil Eye");

        for (int hitIndex = 0; hitIndex < hits.Length; hitIndex++)
        {
            RaycastHit hit = hits[hitIndex];
            if (!XPCrystal.IsPlayerWeaponHit(hit.collider) || (rack != null && rack.IgnoreMountedHit(hit.collider))) continue;
            XPCrystal crystal = XPCrystal.FromHit(hit.collider);
            if (crystal != null)
            {
                if (crystal.TryShatter(muzzleDirection)) confirmedHitThisShot = true;
                trailEnd = hit.point;
                break; // collectible, not an enemy kill or item proc
            }
            // Runtime POIs share a terrain parent; deduplicate by damageable, not scene root.
            var targetComponent = hit.collider.GetComponentInParent<ITurretDamageable>() as Component;
            Transform target = targetComponent != null ? targetComponent.transform : hit.collider.transform.root;

            if (!hitTargets.Add(target))
                continue;

            float closeCrit = playerInventory != null ? playerInventory.BonklerCrit(targetComponent) : 0f;
            int criticalHits = RollCriticalHits(75f * luckyBulletStacks + closeCrit);

            switch (criticalHits)
            {
                case 1:
                    AudioManager.Play3D(
                        critSound, hit.point, impactSoundVolume, 1, 20, 50);
                    break;

                case 2:
                    AudioManager.Play3D(
                        overcritSound, hit.point, impactSoundVolume, 1, 20, 50);
                    break;

                case 3:
                    AudioManager.Play3D(
                        overcritSound2, hit.point, impactSoundVolume, 1, 20, 50);
                    break;

                case 4:
                    AudioManager.Play3D(
                        overcritSound3, hit.point, impactSoundVolume, 0.8f, 20, 50);
                    break;

                case 5:
                    AudioManager.Play3D(
                        overcritSound4, hit.point, impactSoundVolume, 1, 20, 50);
                    break;
            }

            int angerStacks = playerHealth != null && playerInventory != null &&
                playerHealth.CurrentHealth <= playerHealth.MaxHealth / 2f
                ? playerInventory.GetStacksByName("Angerjuice Injection") : 0;
            float rangeMultiplier = playerInventory != null ? playerInventory.TapeMultiplier(hit.distance) : 1f;
            float gunDamage = playerStats.gunDamagePerPellet + (playerInventory != null ? playerInventory.ActiveChairDamage : 0f);
            float finalDamage = StandardHitDamage(gunDamage * rangeMultiplier,
                playerStats.gunCriticalDamageMultiplier, criticalHits,
                hasEvilEye ? evilEyeBonusDamage : 0, angerStacks,
                playerInventory != null ? playerInventory.GunSodaDamage : 0f,
                rack != null ? rack.MountedAirMultiplier : playerInventory != null ? playerInventory.ActiveGunMultiplier : 1f);

            if (rack != null) finalDamage *= rack.MountedDamageMultiplier;

            if (EmergencyShotsRemaining > 0)
                finalDamage *= 2f;

            if (ramRodStacks > 0)
                finalDamage *= 1f + ramRodStacks;

            // Resolve the first actual muzzle impact on each target. Virtual
            // weakpoints can be inside the hit collider, without extra physics.
            float weakpointMultiplier = 1f;
            if (rack == null && enableWeakpointDamage && targetComponent != null)
            {
                WeakpointZones zones = targetComponent.GetComponent<WeakpointZones>();
                if (zones != null && zones.isActiveAndEnabled &&
                    (!(targetComponent is HordeEnemy enemy) || (!enemy.IsDead && enemy.isActiveAndEnabled)) &&
                    (!(targetComponent is DestructibleEnemyStructure structure) || structure.IsTargetable))
                {
                    Bounds hitBounds = hit.collider.bounds;
                    float depth = Mathf.Min(hitBounds.size.magnitude,
                        Mathf.Max(0f, shotTravelDistance - hit.distance));
                    // The existing sorted hits provide the obstruction limit.
                    // Same-target colliders do not block its internal zones.
                    for (int j = hitIndex + 1; j < hits.Length; j++)
                    {
                        float gap = hits[j].distance - hit.distance;
                        if (gap > depth) break;
                        Collider other = hits[j].collider;
                        if (!BossRocketTarget.IsWeaponHit(other)) continue;
                        var otherOwner = other.GetComponentInParent<ITurretDamageable>() as Component;
                        if (otherOwner == targetComponent)
                        {
                            // A raised visor may sit beyond the first hull collider.
                            if (zones.includeAdditionalHits) hitBounds.Encapsulate(other.bounds);
                            continue;
                        }
                        depth = Mathf.Max(0f, gap - .0001f);
                        break;
                    }
                    weakpointMultiplier = zones.GetDamageMultiplierAlongRay(
                        hit.point, muzzleDirection, depth, hitBounds);
                }
            }
            bool weakpointHit = weakpointMultiplier > 1f;
            finalDamage *= weakpointMultiplier;

            // Snapshot validity before damage: lethal hits can immediately return
            // a pooled enemy to its inactive parent.
            bool feedbackEligible = targetComponent != null && targetComponent.gameObject.activeInHierarchy &&
                finalDamage > 0f &&
                (!(targetComponent is HordeEnemy feedbackEnemy) || (!feedbackEnemy.IsDead && feedbackEnemy.isActiveAndEnabled)) &&
                (!(targetComponent is DestructibleEnemyStructure feedbackStructure) || feedbackStructure.IsTargetable);

            bool hitDamageable = ApplyDamage(
                hit,
                finalDamage,
                criticalHits,
                out bool killedTarget);

            if (hasEvilEye && weakpointHit && killedTarget)
                evilEyeWeakpointKillsThisShot++;

            if (hitDamageable && feedbackEligible)
            {
                confirmedHitThisShot = true;
                weakpointHitThisShot |= weakpointHit;
                if (criticalHits > 0)
                {
                    criticalEnd = hit.point;
                    trailTier = Mathf.Max(trailTier, criticalHits);
                    shotCritTier = Mathf.Max(shotCritTier, criticalHits);
                }
                if (!(targetComponent is BossRocketTarget))
                    ricochetSeed = new RicochetImpact { point = hit.point, damage = finalDamage, target = targetComponent };
                if (!(targetComponent is BossRocketTarget) && shotTargets.Add(targetComponent) && thunderRoundStacks > 0)
                    thunderImpacts.Add(new ThunderImpact
                    {
                        point = hit.point,
                        normal = hit.normal,
                        damage = finalDamage * thunderRoundDamageFraction * thunderRoundStacks,
                        target = targetComponent
                    });
            }
            PlayImpactEffect(hit, hitDamageable, weakpointHit);
            if (hitDamageable && feedbackEligible && weakpointHit && !playedWeakpointSoundThisShot && weakpointHitSound != null)
            {
                playedWeakpointSoundThisShot = true;
                AudioManager.Play2D(weakpointHitSound, weakpointSoundVolume);
            }

            // Non-damageable objects block bullets but do not consume enemy pierces.
            if (!hitDamageable)
            {
                trailEnd = hit.point;
                break;
            }

            hitAnyDamageable = true;
            enemiesHit++;

            // Initial enemy hit + additional pierces.
            if (enemiesHit > piercesRemaining)
            {
                trailEnd = hit.point;
                break;
            }
        }

        bool openingTrail = ramRodStacks > 0 || luckyBulletStacks > 0 || (thunderRoundStacks > 0 && hitAnyDamageable);
        if (openingTrail || trailTier > 0)
            OpeningShotTrail.Play(rack == null && muzzlePoint != null ? muzzlePoint.position : shotOrigin,
                openingTrail ? trailEnd : criticalEnd, openingShotSmoke, trailTier);
        else if (rack != null) rack.ShowTracer(pellet, shotOrigin, trailEnd);
    }

    private void FireRicochets(RicochetImpact seed, int stacks, int thunderRoundStacks,
        HashSet<Component> shotTargets, List<ThunderImpact> thunderImpacts)
    {
        Vector3 from = seed.point;
        Component source = seed.target;
        float damage = seed.damage;
        for (int jump = 0; jump < stacks; jump++)
        {
            if (!TryFindRicochetTarget(from, source, shotTargets, out Component target, out Vector3 point))
                break;

            damage *= jump == 0 ? arrowFirstJumpDamageFraction : arrowLaterJumpRetention;
            if (damage <= 0f) break;
            shotTargets.Add(target);
            RicochetArrowVisual.Play(from, point, jump);

            var enemy = target as HordeEnemy;
            var structure = target as DestructibleEnemyStructure;
            PlayerInventory.DealHit(playerInventory, (ITurretDamageable)target, damage, point);
            if ((enemy != null && enemy.IsDead) || (structure != null && structure.IsDead))
                ApplyScrapHealing();
            confirmedHitThisShot = true;

            if (thunderRoundStacks > 0)
                thunderImpacts.Add(new ThunderImpact
                {
                    point = point,
                    normal = (point - from).normalized,
                    damage = damage * thunderRoundDamageFraction * thunderRoundStacks,
                    target = target
                });
            from = point;
            source = target;
        }
    }

    private bool TryFindRicochetTarget(Vector3 from, Component source, HashSet<Component> visited,
        out Component target, out Vector3 point)
    {
        target = null;
        point = default;
        float nearestDistance = arrowRicochetRange * arrowRicochetRange;
        foreach (Collider collider in Physics.OverlapSphere(from, arrowRicochetRange, shotLayers,
                     QueryTriggerInteraction.Ignore))
        {
            if (collider == null) continue;
            Component candidate = collider.GetComponentInParent<ITurretDamageable>() as Component;
            if (candidate == null || visited.Contains(candidate) ||
                (candidate is HordeEnemy enemy && (enemy.IsDead || !enemy.isActiveAndEnabled)) ||
                (candidate is DestructibleEnemyStructure structure && !structure.IsTargetable))
                continue;

            Vector3 candidatePoint = collider.bounds.center;
            float distance = (candidatePoint - from).sqrMagnitude;
            if (distance < .01f || distance >= nearestDistance ||
                !HasRicochetLineOfSight(from, candidatePoint, source, candidate))
                continue;

            nearestDistance = distance;
            target = candidate;
            point = candidatePoint;
        }
        return target != null;
    }

    private bool HasRicochetLineOfSight(Vector3 from, Vector3 to, Component source, Component target)
    {
        Vector3 travel = to - from;
        float distance = travel.magnitude;
        RaycastHit[] obstacles = Physics.RaycastAll(from, travel / distance, distance,
            shotLayers, QueryTriggerInteraction.Ignore);
        System.Array.Sort(obstacles, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit obstacle in obstacles)
        {
            Component owner = obstacle.collider.GetComponentInParent<ITurretDamageable>() as Component;
            if (owner == source) continue;
            return owner == target;
        }
        return true;
    }


    private Vector3 ApplyAccuracySpread(Vector3 direction, Transform cameraTransform)
    {
        if (accuracySpreadDegrees <= 0f)
            return direction;

        float spread = Mathf.Tan(accuracySpreadDegrees * Mathf.Deg2Rad);
        Vector2 randomSpread = Random.insideUnitCircle * spread;


        return (
            direction +
            cameraTransform.right * randomSpread.x +
            cameraTransform.up * randomSpread.y
        ).normalized;
    }


    /// <returns>True when the hit object implements ITurretDamageable.</returns>
    private bool ApplyDamage(
    RaycastHit hit,
    float finalDamage,
    int criticalHits,
    out bool killedTarget)
    {
        killedTarget = false;
        ITurretDamageable damageable =
            hit.collider.GetComponentInParent<ITurretDamageable>();

        if (damageable != null)
        {
            HordeEnemy enemy = damageable as HordeEnemy;

            DestructibleEnemyStructure structure = damageable as DestructibleEnemyStructure;
            bool wasAlive = (enemy != null && !enemy.IsDead) || (structure != null && !structure.IsDead);

            PlayerInventory.DealHit(playerInventory, damageable, finalDamage, hit.point, knockbackForce, criticalHits);

            int windStacks = playerInventory != null ? playerInventory.GetStacksByName("Wind Bullets") : 0;
            if (enemy != null && !enemy.IsDead && windStacks > 0)
            {
                WindBulletImpact effect = enemy.GetComponent<WindBulletImpact>();
                if (effect == null) effect = enemy.gameObject.AddComponent<WindBulletImpact>();
                Material material = metalImpactParticles != null
                    ? metalImpactParticles.GetComponentInChildren<ParticleSystemRenderer>(true)?.sharedMaterial
                    : null;
                effect.Arm(windStacks, finalDamage, material, playerInventory);
            }

            // Only reward a kill caused by this PlayerGun.
            killedTarget = wasAlive && ((enemy != null && enemy.IsDead) || (structure != null && structure.IsDead));
            if (killedTarget)
            {
                ApplyScrapHealing();
            }

            return true;
        }

        hit.collider.SendMessageUpwards(
            damageMessage,
            finalDamage,
            SendMessageOptions.DontRequireReceiver);

        return false;
    }


    // --------------------------------------------------
    // IMPACT EFFECTS
    // --------------------------------------------------

    private void PlayImpactEffect(RaycastHit hit, bool hitDamageable, bool weakpointHit)
    {
        int hitLayerMask = 1 << hit.collider.gameObject.layer;
        bool isMetal = hitDamageable || (metalImpactLayers.value & hitLayerMask) != 0;

        GameObject particlePrefab = weakpointHit && hitDamageable && weakpointImpactParticles != null
            ? weakpointImpactParticles
            : isMetal ? metalImpactParticles : dirtImpactParticles;

        if (particlePrefab != null)
        {
            GameObject particles = Instantiate(
                particlePrefab,
                hit.point,
                Quaternion.LookRotation(hit.normal));

            Destroy(particles, impactParticleLifetime);
        }

        if (!isMetal && dirtImpactSound != null)
        {
            AudioManager.Play3D(
                dirtImpactSound,
                hit.point,
                impactSoundVolume, 1, 20, 50);
        }
    }


    // --------------------------------------------------
    // MUZZLE FLASH
    // --------------------------------------------------

    private void PlayMuzzleFlash()
    {
        if (muzzleFlash == null)
            return;

        Vector3 localEuler =
            muzzleFlash.transform.localEulerAngles;

        localEuler.y = Random.Range(
            muzzleFlashRandomX.x,
            muzzleFlashRandomX.y);

        muzzleFlash.transform.localEulerAngles = localEuler;

        muzzleFlash.SetActive(true);

        muzzleFlashOffTime =
            Time.time + muzzleFlashDuration;
    }


    private void UpdateMuzzleFlash()
    {
        if (muzzleFlash != null &&
            muzzleFlash.activeSelf &&
            Time.time >= muzzleFlashOffTime)
        {
            muzzleFlash.SetActive(false);
        }
    }


    // --------------------------------------------------
    // CASING EJECTION
    // --------------------------------------------------

    private void EjectCasing()
    {
        if (casingPrefab == null || casingEjectPoint == null)
            return;

        // The animated bolt rotates during extraction. Keep the ejection direction relative to the view.
        Transform axes = UsesBoltAction && playerCamera != null ? playerCamera.transform : casingEjectPoint;
        GameObject casing = Instantiate(
            casingPrefab,
            casingEjectPoint.position,
            casingEjectPoint.rotation);

        Rigidbody casingBody = casing.GetComponent<Rigidbody>();

        if (casingBody != null)
        {
            Vector3 ejectionForce =
                axes.right * Random.Range(casingSideForce.x, casingSideForce.y) +
                axes.up * Random.Range(casingUpForce.x, casingUpForce.y);

            casingBody.AddForce(ejectionForce, ForceMode.Impulse);
            casingBody.AddTorque(
                Random.insideUnitSphere * casingRandomTorque,
                ForceMode.Impulse);
        }

        Destroy(casing, casingLifetime);
    }


    // --------------------------------------------------
    // RELOADING
    // --------------------------------------------------

    internal void LoadEmergencyAmmo()
    {
        CancelReload();
        boltNeedsCycle = boltSpentCasing = false;
        currentAmmo = MagazineSize;
        EmergencyShotsRemaining = currentAmmo;
    }

    public void Reload()
    {
        BeginReload();
    }


    private void BeginReload()
    {
        if (isReloading || currentAmmo >= magazineSize || (mount == null && !CanUseWeapon))
            return;

        if (UsesBoltAction)
        {
            RequestBoltReload();
            return;
        }

        isReloading = true;
        reloadSequence?.Kill();

        float totalDuration = Mathf.Max(0.01f, reloadDuration);
        reloadBaseDuration = totalDuration;
        if (mount != null) mount.PlayMountedReload();
        else PlayReloadAnimation(totalDuration);

        // Gameplay remains authoritative. The animation is played at a calculated
        // speed and animation events provide synchronized sound/visual feedback.
        reloadSequence = DOTween.Sequence();
        reloadSequence.AppendInterval(totalDuration);

        reloadSequence.OnComplete(() =>
        {
            currentAmmo = Mathf.Max(1, magazineSize);
            isReloading = false;
            reloadSequence = null;

            PlayIdleAnimation();
        });
    }


    internal void PauseVehicleReload()
    {
        if (mount != null || reloadPaused || (!isReloading && !boltReloadRequested)) return;
        reloadPaused = true;
        pausedAt = Time.time;
        reloadSequence?.Pause();
        if (weaponAnimator != null)
        {
            pausedAnimatorSpeed = weaponAnimator.speed;
            weaponAnimator.speed = 0f;
        }
        if (hitmarker != null) hitmarker.Clear();
    }

    private void ResumeVehicleReload()
    {
        reloadPaused = false;
        if (weaponAnimator != null) weaponAnimator.speed = pausedAnimatorSpeed;
        if (UsesBoltAction)
        {
            float elapsed = Time.time - pausedAt;
            boltStageStart += elapsed;
            boltReloadStart += elapsed;
            nextShotTime += elapsed;
        }
        else reloadSequence?.Play();
    }

    private void CancelReload()
    {
        if (reloadPaused && weaponAnimator != null) weaponAnimator.speed = pausedAnimatorSpeed;
        reloadPaused = false;
        CancelBoltAction();
        reloadSequence?.Kill();
        reloadSequence = null;
        isReloading = false;

        PlayIdleAnimation();
    }


    // --------------------------------------------------
    // ANIMATION EVENT CALLBACKS
    // Called through WeaponAnimationEvents on the same GameObject as the Animator.
    // --------------------------------------------------

    public void AnimationEvent_PlayReloadSound()
    {
        PlayReloadEventSound(reloadSound);
    }

    public void AnimationEvent_PlayMagazineOutSound()
    {
        PlayReloadEventSound(magazineOutSound);
    }

    public void AnimationEvent_PlayMagazineInSound()
    {
        PlayReloadEventSound(magazineInSound);
    }

    public void AnimationEvent_PlayBoltActionSound()
    {
        PlayReloadEventSound(boltActionSound, UsesBoltAction && boltStage != BoltStage.Idle);
    }

    public void AnimationEvent_PlayShellInsertSound()
    {
        PlayReloadEventSound(shellInsertSound);
    }

    private void PlayReloadEventSound(AudioClip clip, bool duringBoltAction = false)
    {
        // Ignore late animation events after reload cancellation or vehicle entry.
        if (clip == null || (!isReloading && !duringBoltAction) || !isActiveAndEnabled || !CanUseWeapon)
            return;

        Vector3 soundPosition = weaponAnimator != null
            ? weaponAnimator.transform.position
            : transform.position;

        AudioManager.Play2D(
            clip,
            reloadSoundVolume);
    }

    private int RollCriticalHits(float bonusChance = 0f)
    {
        float remainingChance = Mathf.Max(0f, criticalChance + bonusChance);

        // Every complete 100% guarantees another critical hit.
        int criticalHits = Mathf.FloorToInt(remainingChance / 100f);

        // Roll the remaining percentage.
        float remainingPercentage = remainingChance % 100f;

        if (Random.value < remainingPercentage / 100f)
            criticalHits++;

        return criticalHits;
    }

    // Shared by hits and crate previews. Opening-shot and weakpoint bonuses apply later.
    internal static float StandardHitDamage(float gunDamage, float critMultiplier, int criticalHits,
        int evilEyeDamage, int angerStacks, float sodaDamage, float gunMultiplier)
    {
        // Chair and Dove modify the gun stat before crits. Angerjuice also amplifies flat bonuses.
        float damage = gunDamage * gunMultiplier;
        if (criticalHits > 0)
            damage *= Mathf.Pow(Mathf.Max(1f, critMultiplier), criticalHits);
        return (damage + evilEyeDamage + sodaDamage) * (1f + .5f * angerStacks);
    }

    private void ApplyScrapHealing()
    {

        if (playerInventory == null || carController == null)
            return;

        int stacks = playerInventory.GetStacksByName("Scrap");

        if (stacks > 0)
            carController.RepairVehicle(stacks);
    }
}
