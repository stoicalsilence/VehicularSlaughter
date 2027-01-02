
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

/// <summary>
/// Autonomous hitscan turret for a 3D horde shooter.
/// Requires DOTween.
/// Reuses a pool of pellet trails styled after the assigned bullet tracer.
/// </summary>
// Run the indicator LateUpdate after ordinary camera LateUpdate callbacks.
[DefaultExecutionOrder(100)]
public class TurretGun : MonoBehaviour
{
    [Header("References")]
    public CarStats carStats;
    [Tooltip("Leave empty to use the default vehicle ammo icon.")]
    [SerializeField] private Texture2D ammoIcon;
    internal Texture2D AmmoIcon => ammoIcon;

    [System.Serializable]
    private struct MountedWeapon
    {
        public PlayerGunProfile profile;
        public GameObject model;
        public Transform muzzle;
        [Min(1f)] public float detectionRangeMultiplier;
    }

    [Tooltip("Leave empty for a dedicated turret. Otherwise match the starting PlayerGun to a mounted model.")]
    [SerializeField] private MountedWeapon[] playerWeapons = new MountedWeapon[0];
    [SerializeField] private GameObject weaponClamp;
    private PlayerGun riderGun;
    private GameObject riderModel;
    internal bool UsesPlayerGun => playerWeapons.Length > 0;
    internal bool HasRider => driverSeat != null && driverSeat.IsOccupied;
    private bool HasRiderGun => riderGun != null && HasRider && !RunChallenge.Armless;
    internal bool CanOperate => !UsesPlayerGun || HasRiderGun;
    internal float MountedDamageMultiplier => playerInventory != null && playerInventory.HasItemByName("OP Turret") ? 2f : 1f;
    internal float MountedAirMultiplier => playerInventory != null ? playerInventory.DoveTurretMultiplier(owningCar) : 1f;
    internal bool IgnoreMountedHit(Collider hit)
    {
        if (hit.transform.IsChildOf(owningCar.transform)) return true;
        var crystal = XPCrystal.FromHit(hit);
        return crystal != null && (crystal != markedCrystal || currentTarget != markedTarget);
    }

    private PlayerInventory playerInventory;
    private CarController owningCar;
    private SupportBeamsVisual supportBeamsVisual;
    [Header("Support jack materials")]
    [SerializeField] private Material jackMountMetal;
    [SerializeField] private Material jackPaint;
    [SerializeField] private Material jackPistonMetal;
    private VehicleSeat driverSeat;
    public AudioSource audioSource;

    [Tooltip("Transform that rotates to aim and moves into the reload pose.")]
    public Transform GunVisual;

    [SerializeField] private Transform muzzlePoint;
    [Tooltip("Optional second barrel, fired on alternate shots.")]
    [SerializeField] private Transform alternateMuzzle;
    private Transform ActiveMuzzle => alternateMuzzle != null && totalShotsFired % 2 != 0
        ? alternateMuzzle : muzzlePoint;
    [SerializeField] private GameObject muzzleFlash;
    [SerializeField] private LineRenderer bulletTracer;
    [Tooltip("Optional preallocated trails. Extra trails are created and reused as pellet count grows.")]
    [SerializeField] private List<LineRenderer> pelletTracers = new List<LineRenderer>();
    private Transform firedMuzzle;
    private Vector3 flashOffset;

    [SerializeField] private float damagePerShot => carStats.turretDamagePerShot;
    [SerializeField] private int pelletsPerShot => carStats.turretPelletsPerShot;

    [SerializeField] private float knockbackForce => carStats.turretKnockbackForce;

    [SerializeField] private float fireRate => riderGun != null ? riderGun.playerStats.gunFireRate : carStats.turretFireRate;

    [SerializeField] private float accuracySpreadDegrees => carStats.turretAccuracySpreadDegrees;

    [SerializeField] public float criticalChance => riderGun != null ? riderGun.criticalChance : carStats.turretCriticalChance;

    [SerializeField] public float criticalDamageMultiplier => riderGun != null ? riderGun.criticalDamageMultiplier : carStats.turretCriticalDamageMultiplier;

    [SerializeField] private int magazineSize => riderGun != null && riderGun.ActiveProfile != null
        ? Mathf.Max(1, riderGun.playerStats.gunMagazineSize + carStats.turretMagazineSize - riderGun.ActiveProfile.magazineSize)
        : carStats.turretMagazineSize;

    [SerializeField] private float reloadTime => riderGun != null && riderGun.ActiveProfile != null
        ? riderGun.playerStats.gunReloadDuration * carStats.turretReloadTime / Mathf.Max(.01f, riderGun.ActiveProfile.reloadDuration)
        : carStats.turretReloadTime;

    // Support Beams only buffs the turret while its car's parking brake is engaged.
    private int SupportBeamsStacks => owningCar != null && owningCar.IsParkingBrakeEngaged &&
        playerInventory != null ? Mathf.Max(0, playerInventory.GetStacksByName("Support Beams")) : 0;

    [Header("Overclocked GPU (Epic Item)")]
    [Tooltip("Marked Elite or EMP kills grant an overclock for this many seconds.")]
    [SerializeField, Min(0.1f)] private float specialOverclockDuration = 10f;
    [SerializeField, Range(0f, 2f)] private float specialOverclockFireRateBonus = 0.75f;
    [SerializeField, Range(0f, 1f)] private float supportBeamsFireRateBonus = 0.2f;
    [Tooltip("0.40 = 40% shorter turret reload duration during the overclock.")]
    [SerializeField, Range(0f, 0.9f)] private float specialOverclockReloadReduction = 0.40f;

    private float specialOverclockExpiresAt = -1f;
    private Light overclockGlow;

    // Keep these public property names so other game scripts/UI stay compatible.
    public bool MarkedMomentumOverclocked => Time.time < specialOverclockExpiresAt;
    public bool MarkedMomentumActive => MarkedMomentumOverclocked;
    public float MarkedMomentumRemaining =>
        Mathf.Max(0f, specialOverclockExpiresAt - Time.time);

    internal float EffectiveFireRate => fireRate *
        (1f + supportBeamsFireRateBonus * SupportBeamsStacks) *
        (MarkedMomentumActive ? 1f + specialOverclockFireRateBonus : 1f);

    // Support Beams and the temporary overclock remain independent modifiers.
    internal float EffectiveReloadTime => Mathf.Max(0.01f, reloadTime) *
        Mathf.Max(0.05f, 1f - 0.2f * SupportBeamsStacks) *
        (MarkedMomentumActive ? 1f - specialOverclockReloadReduction : 1f);

    [SerializeField] private float detectionRange => carStats.turretDetectionRange;
    internal float EffectiveDetectionRange => detectionRange * (1f + .15f * SupportBeamsStacks);

    [SerializeField] private float maxShotDistance => riderGun != null ? riderGun.maxShotDistance : carStats.turretMaxShotDistance;


    [Header("Targeting")]
    [Min(0.01f)]
    [SerializeField] private float targetScanInterval = 0.15f;
    [Tooltip("Prefer the final boss when it is inside ordinary detection range. Explicit marks still win.")]
    [SerializeField] private bool prioritizeFinalBoss = true;

    [SerializeField] private LayerMask enemyLayers = ~0;

    [SerializeField] private bool requireEnemyTag;
    [SerializeField] private string enemyTag = "Enemy";

    [SerializeField] private Vector3 targetAimOffset = new Vector3(0f, 1.2f, 0f);

    private const float MarkedTargetRangeMultiplier = 2f;

    // Epic item: Zoomy Boi. Doubles ONLY the marked-target
    // detection bonus (2x -> 4x), leaving ordinary detection unchanged.
    // Intended as a unique, non-stackable inventory item.
    private float EffectiveMarkedTargetRangeMultiplier =>
        MarkedTargetRangeMultiplier *
        (playerInventory != null && playerInventory.HasItemByName("Zoomy Boi")
            ? 2f : 1f);

    [Header("Marked Target Indicator")]
    [Tooltip("Optional single scene object, shared by every marked enemy. No collider needed.")]
    [SerializeField] private GameObject markedTargetIndicator;
    [Tooltip("Fallback offset for custom targets that have no body or mark point.")]
    [SerializeField] private Vector3 markedTargetIndicatorOffset = new Vector3(0f, 2.25f, 0f);
    [Tooltip("Optional local rotation correction for the arrow artwork. Usually zero; try Y = 180 if the visible face is reversed.")]
    [SerializeField] private Vector3 markedTargetIndicatorEulerOffset = Vector3.zero;
    [Tooltip("Optional player reference for the active view camera. Automatically found once at Start if unassigned.")]
    [SerializeField] private PlayerVehicleInteractor indicatorViewSource;
    [Tooltip("Arrow height as a fraction of screen height, independent of distance and zoom.")]
    [SerializeField, Range(.01f, .07f)] private float markScreenHeight = .032f;
    [Tooltip("Space above the enemy capsule for the wounded health bar, in metres.")]
    [SerializeField, Min(0f)] private float markHealthBarClearance = .48f;

    private readonly List<SpriteRenderer> markedBadges = new List<SpriteRenderer>(2);
    private Mesh indicatorMesh;
    private Matrix4x4 indicatorMeshToRoot;
    private Material markPreviewMaterial;
    private Vector3 indicatorTip;
    private float indicatorHeight;
    private float markStartTime;


    [Header("Aiming (DOTween)")]
    [Min(0.01f)]
    [SerializeField] private float aimTweenDuration = 0.12f;

    [Min(0.02f)]
    [SerializeField] private float aimTweenRefreshInterval = 0.08f;

    [Tooltip("Only create a new aim tween when the desired rotation changes by this amount.")]
    [Range(0.05f, 10f)]
    [SerializeField] private float aimRetargetThreshold = 0.75f;

    [Range(0f, 30f)]
    [SerializeField] private float aimToleranceDegrees = 3f;

    [SerializeField] private Ease aimEase = Ease.OutSine;


    [Header("Weapon Settings")]
    [Tooltip("Layers that can stop a shot. Include enemies and world geometry.")]
    [SerializeField] private LayerMask shotLayers = ~0;

    [SerializeField] private string damageMessage = "TakeDamage";


    [Header("Reload Animation")]
    [Min(0.01f)]
    [SerializeField] private float reloadPoseTransitionTime = 0.2f;

    [SerializeField] private Vector3 reloadLocalEulerAngles = new Vector3(25f, 180f, 0f);

    [SerializeField] private Ease reloadPoseEase = Ease.InOutSine;


    [Header("Muzzle Flash")]
    [Min(0.01f)]
    [SerializeField] private float muzzleFlashDuration = 0.06f;

    [SerializeField] private Vector2 muzzleFlashRandomX = new Vector2(0f, 360f);


    [Header("Bullet Tracer")]
    [Min(0.01f)]
    [SerializeField] private float tracerLifetime = 0.07f;


    [Header("Bullet Casings")]
    [SerializeField] private GameObject casingPrefab;
    [SerializeField] private Transform casingEjectPoint;

    [Min(0.1f)]
    [SerializeField] private float casingLifetime = 4f;
    private int totalShotsFired = 0;
    [SerializeField] private Vector2 casingSideForce = new Vector2(1.2f, 2.4f);
    [SerializeField] private Vector2 casingUpForce = new Vector2(0.5f, 1.2f);

    [Min(0f)]
    [SerializeField] private float casingRandomTorque = 8f;


    [Header("Audio")]
    [SerializeField] public AudioClip fireSound;
    [SerializeField] private AudioClip critSound;
    [SerializeField] private AudioClip overcritSound;
    [SerializeField] private AudioClip overcritSound2;
    [SerializeField] private AudioClip overcritSound3;
    [SerializeField] private AudioClip overcritSound4;
    [SerializeField] private AudioClip markTargetSound;

    [Range(0f, 1f)]
    [SerializeField] private float fireSoundVolume = 1f;

    [SerializeField] private AudioClip dirtImpactSound;

    public GameObject metalSparkParticles;
    public GameObject dirtSparkParticles;

    [Range(0f, 1f)]
    [SerializeField] private float impactSoundVolume = 0.8f;

    [SerializeField] private AudioClip reloadSound;

    [Range(0f, 1f)]
    [SerializeField] private float reloadSoundVolume = 0.8f;


    // Target detection
    private readonly Collider[] detectionBuffer = new Collider[128];

    private readonly HashSet<Transform> checkedTargets =
        new HashSet<Transform>();

    private Transform currentTarget;
    private Transform markedTarget;
    private HordeEnemy markedEnemy;
    private DestructibleEnemyStructure markedStructure;
    private DestructibleEnemyStructure currentStructure;
    private XPCrystal markedCrystal;

    // Weapon state
    private int currentAmmo;
    private bool isReloading;
    private bool empDisabled;
    public bool IsEmpDisabled => empDisabled;

    private float nextShotTime;
    private float nextTargetScanTime;

    // Muzzle flash timer
    private float muzzleFlashOffTime;

    // Bullet tracer timer
    private float tracerOffTime;
    private Material criticalSmoke;

    // Aiming
    private float nextAimTweenTime;

    private Quaternion lastAimTweenRotation;
    private bool hasAimTweenRotation;

    private Tween aimTween;
    private Sequence reloadSequence;
    private float reloadBaseDuration;

    // Read-only HUD access; the existing CurrentAmmo/MagazineSize/IsReloading remain intact.

    public bool AmmoInitialized { get; private set; }
    public float ReloadProgress => riderGun != null ? riderGun.ReloadProgress : isReloading && reloadSequence != null && reloadSequence.IsActive()
        ? Mathf.Clamp01(reloadSequence.ElapsedPercentage(false)) : 0f;



    public int CurrentAmmo => riderGun != null ? riderGun.CurrentAmmo : currentAmmo;
    public int MagazineSize => carStats != null ? magazineSize : 0;
    public bool IsReloading => riderGun != null ? riderGun.IsReloading : isReloading;
    public Transform CurrentTarget => currentTarget;
    public bool HasMarkedTarget => markedTarget != null;
    public Transform MarkedTarget => markedTarget;


    // The rack supplies targeting and effects. PlayerGun owns shots, ammo and reloads.
    internal void SetRider(bool occupied)
    {
        if (!UsesPlayerGun) return;
        bool active = occupied && riderGun != null && !RunChallenge.Armless;
        if (riderModel != null) riderModel.SetActive(active);
        if (weaponClamp != null) weaponClamp.SetActive(active);
        if (riderGun != null) riderGun.SetMount(active ? this : null);
        if (!active && AmmoInitialized)
        {
            if (supportBeamsVisual != null) supportBeamsVisual.Stow();
            StopWeaponActivity();
        }
    }

    internal void BindStartingWeapon(PlayerGun gun)
    {
        if (!UsesPlayerGun || gun.StartingProfile == null) return;
        riderGun = gun;
        var profile = gun.StartingProfile;

        Transform selectedMuzzle = null;
        foreach (var weapon in playerWeapons)
        {
            bool selected = weapon.profile == profile;
            if (weapon.model != null) weapon.model.SetActive(false);
            if (selected)
            {
                selectedMuzzle = weapon.muzzle;
                riderModel = weapon.model;
                carStats.turretDetectionRange *= Mathf.Max(1f, weapon.detectionRangeMultiplier);
            }
        }

        if (selectedMuzzle != null && muzzlePoint != null)
        {
            // Move the existing anchor so the grenade launcher and flash follow it too.
            Vector3 offset = selectedMuzzle.position - muzzlePoint.position;
            muzzlePoint.position = selectedMuzzle.position;
            if (muzzleFlash != null && !muzzleFlash.transform.IsChildOf(muzzlePoint))
                muzzleFlash.transform.position += offset;
        }
        else
            Debug.LogWarning($"Missing mounted model for {profile.name}.", this);

        // Only vehicle-specific capacity and reload modifiers need an item stacking baseline.
        carStats.turretMagazineSize = profile.magazineSize;
        carStats.turretReloadTime = profile.reloadDuration;
        fireSound = profile.fireSound;
        fireSoundVolume *= profile.fireSoundVolume;
        // All mounted guns use the rack's reload clip and volume.
        muzzleFlashDuration = profile.muzzleFlashDuration;
        muzzleFlashRandomX = profile.muzzleFlashRandomX;
        casingPrefab = profile.casingPrefab;
        casingLifetime = profile.casingLifetime;
        casingSideForce = profile.casingSideForce;
        casingUpForce = profile.casingUpForce;
        casingRandomTorque = profile.casingRandomTorque;
    }

    private void Awake()
    {
        if (carStats == null)
            carStats = GetComponentInParent<CarStats>();

        if (carStats == null)
        {
            // A display vehicle can keep its turret settings with the gun switched off.
            if (enabled)
                Debug.LogError("TurretGun requires CarStats on itself or a parent GameObject.", this);

            enabled = false;
            return;
        }

        owningCar = GetComponentInParent<CarController>();
        driverSeat = owningCar != null ? owningCar.GetComponent<VehicleSeat>() : null;
        currentAmmo = magazineSize;
        AmmoInitialized = true;
        CacheIndicatorGeometry();
        SetMarkedIndicatorActive(false);

        if (muzzleFlash != null && muzzlePoint != null)
            flashOffset = muzzlePoint.InverseTransformPoint(muzzleFlash.transform.position);
        if (muzzleFlash != null)
            muzzleFlash.SetActive(false);

        PrepareTracer(bulletTracer);
        foreach (var tracer in pelletTracers) PrepareTracer(tracer);
    }

    private void Start()
    {
        var gun = FindObjectOfType<PlayerGun>(true);
        if (gun != null) criticalSmoke = gun.TrailMaterial;
        playerInventory = FindObjectOfType<PlayerInventory>();

        if (markedTargetIndicator != null && indicatorViewSource == null)
            indicatorViewSource = FindObjectOfType<PlayerVehicleInteractor>();
    }


    private void Update()
    {
        if (!CanOperate) return;
        UpdateSupportBeamsVisual();
        UpdateOverclockGlow();
        if (Time.timeScale <= 0f || empDisabled)
            return;

        UpdateMuzzleFlash();
        UpdateBulletTracer();
        UpdateTarget();

        // Adjust in-progress reloads immediately when parking brake / stacks change.
        if (isReloading && reloadSequence != null && reloadSequence.IsActive())
            reloadSequence.timeScale = reloadBaseDuration / EffectiveReloadTime;

        if (GunVisual == null || IsReloading)
            return;

        if (currentTarget == null)
        {
            if (aimTween != null && aimTween.IsActive())
                aimTween.Kill();

            hasAimTweenRotation = false;
            return;
        }

        Vector3 aimPoint = GetAimPoint(currentTarget);

        Vector3 aimDirection = aimPoint - GunVisual.position;
        if (aimDirection.sqrMagnitude < .0001f) return;

        UpdateAimTween(aimDirection);

        if (CurrentAmmo <= 0)
        {
            Reload();
            return;
        }

        Vector3 shotOrigin = ActiveMuzzle != null
            ? ActiveMuzzle.position
            : GunVisual.position;

        float distanceToTarget =
            Vector3.Distance(shotOrigin, aimPoint);

        // Only a currently prioritized mark can bypass the normal weapon reach.
        // Reach its aim point without globally changing the CarStats shot range.
        float shotDistance = currentTarget == markedTarget
            ? Mathf.Max(maxShotDistance, distanceToTarget)
            : maxShotDistance;

        if (distanceToTarget > shotDistance)
            return;

        if ((riderGun != null ? riderGun.ReadyForMountedShot : Time.time >= nextShotTime) &&
            Vector3.Angle(GunVisual.forward, aimDirection)
                <= aimToleranceDegrees)
        {
            FireAtTarget(aimPoint, shotDistance);
        }
    }


    // Separate power state: never enable a gun that was disabled for another reason.
    // Wreck handling can keep its original enabled-state bookkeeping.
    public void SetEmpDisabled(bool value)
    {
        if (empDisabled == value) return;
        empDisabled = value;
        if (value) StopWeaponActivity();
    }

    private void OnDisable()
    {
        if (supportBeamsVisual != null) supportBeamsVisual.Stow();
        StopWeaponActivity();
    }

    private void UpdateSupportBeamsVisual()
    {
        int stacks = SupportBeamsStacks;
        bool active = stacks > 0 && !empDisabled && owningCar != null;
        if (!active)
        {
            if (supportBeamsVisual != null) supportBeamsVisual.Deploy(false);
            return;
        }
        if (supportBeamsVisual == null)
        {
            supportBeamsVisual = owningCar.GetComponent<SupportBeamsVisual>();
            if (supportBeamsVisual == null)
                supportBeamsVisual = owningCar.gameObject.AddComponent<SupportBeamsVisual>();
            supportBeamsVisual.Initialize(owningCar, jackMountMetal, jackPaint, jackPistonMetal);
        }
        supportBeamsVisual.Deploy(true);
    }

    private void StopWeaponActivity()
    {
        aimTween?.Kill();
        reloadSequence?.Kill();

        aimTween = null;
        reloadSequence = null;

        isReloading = false;
        hasAimTweenRotation = false;
        specialOverclockExpiresAt = -1f;
        if (overclockGlow != null) overclockGlow.enabled = false;
        DisregardMarkedTarget();
        nextTargetScanTime = 0f;
        nextAimTweenTime = 0f;

        HideTracers();

        if (muzzleFlash != null)
            muzzleFlash.SetActive(false);
    }


    private void OnDestroy()
    {
        if (markPreviewMaterial != null) Destroy(markPreviewMaterial);
        DisregardMarkedTarget();
        aimTween?.Kill();
        reloadSequence?.Kill();
    }


    // --------------------------------------------------
    // TARGET MANAGEMENT
    // --------------------------------------------------

    public void MarkTarget(Transform target)
    {
        if (!CanOperate || !isActiveAndEnabled || empDisabled)
            return;

        if (target == null)
        {
            DisregardMarkedTarget();
            return;
        }

        // Resolve child hitboxes to the enemy root. Keep the existing public
        // Transform API usable by other target types as well.
        HordeEnemy enemy = target.GetComponentInParent<HordeEnemy>();
        if (enemy != null)
        {
            if (enemy.IsDead || !enemy.isActiveAndEnabled)
                return;

            target = enemy.transform;
        }

        var structure = target.GetComponentInParent<DestructibleEnemyStructure>();
        if (structure != null)
        {
            if (!structure.IsTargetable) return;
            target = structure.transform;
        }
        var crystal = target.GetComponentInParent<XPCrystal>();
        if (crystal != null)
        {
            if (!crystal.IsTargetable) return;
            target = crystal.transform;
        }
        if (!target.gameObject.activeInHierarchy || target == transform ||
            target.IsChildOf(transform))
            return;

        // Confirm repeated input without restarting the order or replaying its sound.
        markStartTime = Time.time;
        if (target == markedTarget) return;

        DisregardMarkedTarget();
        markedTarget = target;
        markedEnemy = enemy;
        markedStructure = structure;
        markedCrystal = crystal;
        if (enemy != null || structure != null) FirstRunHints.Complete(FirstRunHints.Tip.Mark);
        if (markedCrystal != null) markedCrystal.Invalidated += OnMarkedCrystalInvalidated;
        if (markedStructure != null)
            markedStructure.TargetInvalidated += OnMarkedStructureInvalidated;

        // Subscribe ONLY to the selected enemy. Pooling can reuse the exact
        // same Transform before the next turret Update, so polling alone
        // is not sufficient to identify a new enemy life.
        if (markedEnemy != null)
        {
            markedEnemy.GetComponentsInChildren(true, markedBadges);
            markedEnemy.TurretTargetInvalidated += OnMarkedEnemyInvalidated;
            markedEnemy.KilledAtPosition += OnMarkedEnemyKilled;
        }

        UpdateMarkedIndicatorPose();
        SetMarkedIndicatorActive(true);

        AudioManager.Play2D(markTargetSound, 1);

        // Select immediately if in range; otherwise run ordinary targeting.
        UpdateTarget();
    }


    public void DisregardMarkedTarget()
    {
        if (markedEnemy != null)
        {
            markedEnemy.TurretTargetInvalidated -= OnMarkedEnemyInvalidated;
            markedEnemy.KilledAtPosition -= OnMarkedEnemyKilled;
        }

        if (markedStructure != null)
            markedStructure.TargetInvalidated -= OnMarkedStructureInvalidated;
        if (markedCrystal != null) markedCrystal.Invalidated -= OnMarkedCrystalInvalidated;
        markedCrystal = null;
        markedStructure = null;
        markedBadges.Clear();
        markedEnemy = null;
        markedTarget = null;
        SetMarkedIndicatorActive(false);
        SetCurrentTarget(null);
        nextTargetScanTime = 0f;
    }


    // The marked enemy's death can be caused by PlayerGun, TurretGun, or another damage source.
    // This event is subscribed to only for the currently marked enemy, and unsubscribed on invalidation.
    private void OnMarkedEnemyKilled(HordeEnemy enemy, Vector3 deathPosition)
    {
        if (enemy == null || enemy != markedEnemy)
            return;

        if (playerInventory == null)
            playerInventory = FindObjectOfType<PlayerInventory>();

        if (playerInventory == null)
            return;

        // Only a marked Elite or EMP kill triggers / refreshes Overclocked GPU.
        // Marked normal kills never grant a buff or modify its timer.
        if ((enemy.IsElite || enemy.IsEMP) &&
            playerInventory.HasItemByName("Overclocked GPU"))
        {
            specialOverclockExpiresAt = Time.time +
                Mathf.Max(0.1f, specialOverclockDuration);
        }

        // Dead Man's Beacon still only activates for marked Elite and EMP enemies.
        if ((!enemy.IsElite && !enemy.IsEMP) ||
            !playerInventory.HasItemByName("Dead Man's Beacon"))
            return;

        PlayerRadio radio = FindObjectOfType<PlayerRadio>();
        if (radio != null)
            radio.RequestBeaconAirstrike(deathPosition);
    }

    private void OnMarkedEnemyInvalidated(HordeEnemy enemy)
    {
        if (enemy == markedEnemy)
            DisregardMarkedTarget();
    }


    private void OnMarkedStructureInvalidated(DestructibleEnemyStructure structure)
    {
        if (structure == markedStructure) DisregardMarkedTarget();
    }

    private void OnMarkedCrystalInvalidated(XPCrystal crystal)
    {
        if (crystal == markedCrystal) DisregardMarkedTarget();
    }

    private void SetCurrentTarget(Transform target)
    {
        bool changed = currentTarget != target;
        currentTarget = target;

        if (!changed)
            return;
        currentStructure = target != null ? target.GetComponent<DestructibleEnemyStructure>() : null;

        nextAimTweenTime = 0f;
        hasAimTweenRotation = false;
    }


    private void LateUpdate()
    {
        // Keep the near ends on the barrel through movement and reload tweens.
        // The impact points stay fixed in world space.
        if (tracerOffTime > 0f && firedMuzzle != null)
        {
            Vector3 origin = firedMuzzle.position;
            if (bulletTracer != null && bulletTracer.enabled) bulletTracer.SetPosition(0, origin);
            foreach (var tracer in pelletTracers)
                if (tracer != null && tracer.enabled) tracer.SetPosition(0, origin);
        }

        // A single world-space indicator follows the mark, including while
        // the turret is using a temporary fallback target.
        if (markedTarget != null && markedTargetIndicator != null)
            UpdateMarkedIndicatorPose();
        else if (!ReferenceEquals(markedTarget, null) && markedTarget == null)
            DisregardMarkedTarget();
    }


    private void CacheIndicatorGeometry()
    {
        if (markedTargetIndicator == null) return;
        Transform root = markedTargetIndicator.transform;
        var filter = root.GetComponentInChildren<MeshFilter>(true);
        if (filter == null || filter.sharedMesh == null) return;

        // The authored prism has an offset pivot and is flipped upside down.
        indicatorMesh = filter.sharedMesh;
        Bounds mesh = indicatorMesh.bounds;
        indicatorMeshToRoot = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
        Vector3 half = indicatorMeshToRoot.MultiplyVector(Vector3.up * mesh.extents.y);
        indicatorHeight = 2f * Mathf.Abs(half.y);
        indicatorTip = indicatorMeshToRoot.MultiplyPoint3x4(mesh.center) - Vector3.up * (.5f * indicatorHeight);
    }

    private void UpdateMarkedIndicatorPose()
    {
        if (markedTargetIndicator == null || markedTarget == null) return;
        Transform indicator = markedTargetIndicator.transform;
        Camera view = indicatorViewSource != null ? indicatorViewSource.ActiveViewCamera : null;
        Vector3 position = markedCrystal != null ? markedCrystal.MarkPosition :
            markedStructure != null ? markedStructure.MarkPosition : markedTarget.position + markedTargetIndicatorOffset;
        if (view == null || !view.isActiveAndEnabled)
        {
            indicator.position = position;
            return;
        }

        if (markedEnemy != null) position = EnemyMarkTip(view, markedEnemy, markedBadges);
        indicator.rotation = view.transform.rotation * Quaternion.Euler(markedTargetIndicatorEulerOffset);
        float currentHeight = indicatorHeight * indicator.lossyScale.y;
        float desired = MarkWorldHeight(view, position);
        if (currentHeight > .001f && desired > 0f)
        {
            float settle = 1f - Mathf.Clamp01((Time.time - markStartTime) / .16f);
            indicator.localScale *= desired * (1f + .3f * settle * settle) / currentHeight;
        }
        // Keep the tip pinned as the confirmation pulse settles.
        indicator.position = position - indicator.TransformVector(indicatorTip);
    }

    private Vector3 EnemyMarkTip(Camera view, HordeEnemy enemy, List<SpriteRenderer> badges)
    {
        Bounds body = enemy.BodyBounds;
        Vector3 head = body.center + Vector3.up * (body.extents.y + markHealthBarClearance);
        Vector3 screen = view.WorldToViewportPoint(head);
        if (screen.z <= view.nearClipPlane) return head;

        // Screen-space clearance also works when looking down from a car.
        screen.y = Mathf.Max(screen.y, ProjectedTop(view, enemy.MarkBounds));
        foreach (var badge in badges)
            if (badge != null && badge.enabled && badge.gameObject.activeInHierarchy)
                screen.y = Mathf.Max(screen.y, ProjectedTop(view, badge.bounds));
        screen.y += markScreenHeight * .2f;
        return view.ViewportToWorldPoint(screen);
    }

    private float MarkWorldHeight(Camera view, Vector3 position)
    {
        float depth = Vector3.Dot(view.transform.forward, position - view.transform.position);
        if (depth <= view.nearClipPlane) return 0f;
        float halfHeight = view.orthographic ? view.orthographicSize : depth * Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * .5f);
        return 2f * halfHeight * markScreenHeight;
    }

    // A one-frame draw uses the same authored prism and tip as the confirmed
    // arrow. No target subscriptions, turret orders or sounds until release.
    internal void DrawMarkPreview(Camera view, Transform target, HordeEnemy enemy, List<SpriteRenderer> badges)
    {
        if (indicatorMesh == null || indicatorHeight <= .001f) return;
        Vector3 tip;
        if (enemy != null) tip = EnemyMarkTip(view, enemy, badges);
        else if (target.TryGetComponent(out XPCrystal crystal)) tip = crystal.MarkPosition;
        else if (target.TryGetComponent(out DestructibleEnemyStructure structure)) tip = structure.MarkPosition;
        else tip = target.position + markedTargetIndicatorOffset;

        float scale = MarkWorldHeight(view, tip) / indicatorHeight;
        if (scale <= 0f) return;
        if (markPreviewMaterial == null)
        {
            Shader shader = Resources.Load<Shader>("MarkPreview");
            if (shader == null) return;
            markPreviewMaterial = new Material(shader);
            Bounds b = indicatorMesh.bounds;
            markPreviewMaterial.SetVector("_MeshRect", new Vector4(b.min.x, b.min.y, b.size.x, b.size.y));
        }
        Quaternion rotation = view.transform.rotation * Quaternion.Euler(markedTargetIndicatorEulerOffset);
        Matrix4x4 pose = Matrix4x4.TRS(tip - rotation * (indicatorTip * scale), rotation, Vector3.one * scale);
        Graphics.DrawMesh(indicatorMesh, pose * indicatorMeshToRoot, markPreviewMaterial,
            markedTargetIndicator.layer, view, 0, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
    }


    private static float ProjectedTop(Camera view, Bounds bounds)
    {
        Vector3 min = bounds.min, max = bounds.max;
        float top = float.NegativeInfinity;
        for (int i = 0; i < 8; ++i)
        {
            Vector3 corner = new Vector3((i & 1) == 0 ? min.x : max.x,
                (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
            Vector3 screen = view.WorldToViewportPoint(corner);
            if (screen.z > view.nearClipPlane) top = Mathf.Max(top, screen.y);
        }
        return top;
    }


    private void SetMarkedIndicatorActive(bool active)
    {
        if (markedTargetIndicator != null && markedTargetIndicator.activeSelf != active)
            markedTargetIndicator.SetActive(active);
    }


    internal void RefillMagazine()
    {
        if (UsesPlayerGun) return;
        reloadSequence?.Kill();
        reloadSequence = null;
        isReloading = false;
        currentAmmo = MagazineSize;
    }

    public void Reload()
    {
        if (UsesPlayerGun)
        {
            if (HasRiderGun && !empDisabled && isActiveAndEnabled) riderGun.Reload();
            return;
        }
        BeginReload();
    }


    private void UpdateTarget()
    {
        Vector3 origin = transform.position;
        float normalRange = Mathf.Max(0f, EffectiveDetectionRange);
        float normalRangeSqr = normalRange * normalRange;

        // ReferenceEquals distinguishes a destroyed Unity object from an
        // actual null reference, so even non-HordeEnemy marks are cleaned up.
        if (!ReferenceEquals(markedTarget, null))
        {
            if (markedTarget == null || !markedTarget.gameObject.activeInHierarchy ||
                (markedEnemy != null && (markedEnemy.IsDead || !markedEnemy.isActiveAndEnabled)) ||
                (markedStructure != null && !markedStructure.IsTargetable) ||
                (markedCrystal != null && !markedCrystal.IsTargetable))
            {
                DisregardMarkedTarget();
            }
            else
            {
                float markedRange = normalRange * EffectiveMarkedTargetRangeMultiplier;
                float distanceSqr = ((markedCrystal != null ? markedCrystal.AimPosition : markedTarget.position) - origin).sqrMagnitude;

                // O(1) per frame; no overlap query at the expanded radius.
                if (distanceSqr <= markedRange * markedRange)
                {
                    SetCurrentTarget(markedTarget);
                    return;
                }

                // The mark is retained but no longer has priority. Scan now
                // rather than waiting for the normal scan timer.
                if (currentTarget == markedTarget)
                {
                    SetCurrentTarget(null);
                    nextTargetScanTime = 0f;
                }
            }
        }

        if (currentTarget != null &&
            (!currentTarget.gameObject.activeInHierarchy ||
             (currentStructure != null && !currentStructure.IsTargetable) ||
             (currentTarget.position - origin).sqrMagnitude > normalRangeSqr))
        {
            SetCurrentTarget(null);
            nextTargetScanTime = 0f;
        }

        if (Time.time < nextTargetScanTime)
            return;

        nextTargetScanTime =
            Time.time + Mathf.Max(0.01f, targetScanInterval);

        SetCurrentTarget(FindClosestTarget());
    }


    private Transform FindClosestTarget()
    {
        float normalRange = Mathf.Max(0f, EffectiveDetectionRange);
        float normalRangeSqr = normalRange * normalRange;
        // The boss is not a pooled HordeEnemy. Give the low passes a real damage window,
        // but never extend detection range or override the explicit mark path above.
        if (prioritizeFinalBoss && HordeManager.Instance != null)
        {
            RunBoss boss = HordeManager.Instance.ActiveBoss;
            Transform candidate = boss != null ? boss.TargetFrom(transform.position, normalRange) : null;
            if (candidate != null && candidate.gameObject.activeInHierarchy &&
                (enemyLayers.value & (1 << candidate.gameObject.layer)) != 0 && HasRequiredTag(candidate) &&
                (candidate.position - transform.position).sqrMagnitude <= normalRangeSqr)
                return candidate;
        }
        int count = Physics.OverlapSphereNonAlloc(
            transform.position,
            normalRange,
            detectionBuffer,
            enemyLayers,
            QueryTriggerInteraction.Collide);

        Transform closest = null;
        float closestSqrDistance = float.PositiveInfinity;

        checkedTargets.Clear();

        for (int i = 0; i < count; i++)
        {
            Collider candidateCollider = detectionBuffer[i];

            if (candidateCollider == null)
                continue;

            Transform candidate =
                ResolveTargetTransform(candidateCollider);

            if (candidate == null ||
                candidate == transform ||
                candidate.IsChildOf(transform) ||
                !candidate.gameObject.activeInHierarchy)
            {
                continue;
            }

            if (!checkedTargets.Add(candidate))
                continue;

            if (!HasRequiredTag(candidateCollider.transform))
                continue;

            float sqrDistance =
                (candidate.position - transform.position).sqrMagnitude;

            // A collider can overlap the sphere even if its root is outside.
            // Only the explicit mark is eligible for the expanded range.
            if (sqrDistance <= normalRangeSqr && sqrDistance < closestSqrDistance)
            {
                closestSqrDistance = sqrDistance;
                closest = candidate;
            }
        }

        return closest;
    }


    private Transform ResolveTargetTransform(Collider candidateCollider)
    {
        // Rockets use trigger hitboxes for PlayerGun only, never automatic targets.
        if (candidateCollider.isTrigger && candidateCollider.GetComponentInParent<BossRocketTarget>() != null) return null;
        if (candidateCollider.isTrigger && candidateCollider.GetComponent<XPCrystal>() != null) return null;
        ITurretDamageable damageable =
            candidateCollider.GetComponentInParent<ITurretDamageable>();

        // Dead or disabled horde enemies must not be picked back up by
        // the fallback scan, even if their pool return is deferred.
        if (damageable is HordeEnemy enemy && (enemy.IsDead || !enemy.isActiveAndEnabled))
            return null;

        if (damageable is DestructibleEnemyStructure structure && !structure.IsTargetable) return null;

        if (damageable is Component damageableComponent)
            return damageableComponent.transform;

        if (candidateCollider.attachedRigidbody != null)
            return candidateCollider.attachedRigidbody.transform;

        return candidateCollider.transform;
    }


    private bool HasRequiredTag(Transform candidate)
    {
        if (!requireEnemyTag)
            return true;

        Transform current = candidate;

        while (current != null)
        {
            if (current.tag == enemyTag)
                return true;

            current = current.parent;
        }

        return false;
    }


    // --------------------------------------------------
    // AIMING
    // --------------------------------------------------

    private Vector3 GetAimPoint(Transform target)
    {
        if (markedCrystal != null && target == markedTarget) return markedCrystal.AimPosition;
        return currentStructure != null && target == currentTarget ? currentStructure.GetAimPosition(ActiveMuzzle != null ? ActiveMuzzle.position : transform.position) : target.position + targetAimOffset;
    }


    private void UpdateAimTween(Vector3 direction)
    {
        // The script sits on the rotating gun. Resolve yaw and pitch in the
        // fixed mount's frame so tracking a rear target never feeds roll back into aim.
        Transform pivot = GunVisual.parent;
        Vector3 local = pivot != null ? pivot.InverseTransformDirection(direction) : direction;
        float horizontal = Mathf.Sqrt(local.x * local.x + local.z * local.z);
        float yaw = horizontal > .001f ? Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg
            : GunVisual.localEulerAngles.y;
        float pitch = -Mathf.Atan2(local.y, horizontal) * Mathf.Rad2Deg;
        var angles = new Vector3(pitch, yaw, 0f);
        Quaternion desiredRotation = Quaternion.Euler(angles);

        float rotationDifference = hasAimTweenRotation
            ? Quaternion.Angle(lastAimTweenRotation, desiredRotation)
            : float.PositiveInfinity;

        // No need to create another tween for tiny rotation changes.
        if (rotationDifference < aimRetargetThreshold)
            return;

        // Prevent excessive tween creation.
        if (Time.time < nextAimTweenTime)
            return;

        aimTween?.Kill();

        aimTween = GunVisual
            .DOLocalRotate(angles, Mathf.Max(0.01f, aimTweenDuration), RotateMode.Fast)
            .SetEase(aimEase);

        lastAimTweenRotation = desiredRotation;
        hasAimTweenRotation = true;

        nextAimTweenTime =
            Time.time + Mathf.Max(0.02f, aimTweenRefreshInterval);
    }


    // --------------------------------------------------
    // SHOOTING
    // --------------------------------------------------


    internal float LastFiredAt { get; private set; } = float.NegativeInfinity;

    private void FireAtTarget(Vector3 aimPoint, float shotDistance)
    {
        Vector3 shotOrigin = ActiveMuzzle != null
            ? ActiveMuzzle.position
            : GunVisual.position;

        Vector3 baseDirection = aimPoint - shotOrigin;

        if (baseDirection.sqrMagnitude < 0.0001f)
            return;

        baseDirection.Normalize();

        firedMuzzle = ActiveMuzzle;
        LastFiredAt = Time.time;
        totalShotsFired++;
        HideTracers();

        if (riderGun != null)
        {
            riderGun.FireMounted(shotOrigin, baseDirection, shotDistance);
            if (HasRiderGun && isActiveAndEnabled && !empDisabled) PlayShotEffects();
            return;
        }

        var thunderTargets = new HashSet<Component>();
        bool arrowUsed = false;

        for (int pellet = 0; pellet < Mathf.Max(1, pelletsPerShot); pellet++)
        {
            FirePellet(shotOrigin, baseDirection, shotDistance, pellet, thunderTargets, ref arrowUsed);
            if (!isActiveAndEnabled || empDisabled)
                break;
        }

        if (!isActiveAndEnabled || empDisabled)
        {
            currentAmmo = Mathf.Max(0, currentAmmo - 1);
            return;
        }

        PlayShotEffects();

        currentAmmo = Mathf.Max(0, currentAmmo - 1);

        if (currentAmmo <= 0)
        {
            BeginReload();
            return;
        }

        nextShotTime =
            Time.time + (1f / Mathf.Max(0.01f, EffectiveFireRate));
    }

    private void PlayShotEffects()
    {
        PlayMuzzleFlash();
        EjectCasing();
        if (fireSound != null)
            audioSource.PlayOneShot(fireSound, fireSoundVolume);
    }

    internal void PlayMountedReload()
    {
        if (reloadSound != null) audioSource.PlayOneShot(reloadSound, reloadSoundVolume);
    }

    private void FirePellet(Vector3 shotOrigin, Vector3 baseDirection, float shotDistance, int pellet,
        HashSet<Component> thunderTargets, ref bool arrowUsed)
    {
        Vector3 shotDirection = ApplyAccuracySpread(baseDirection);
        bool openingShot = currentAmmo == Mathf.Max(1, magazineSize);
        int luckyStacks = openingShot && playerInventory != null ? playerInventory.GetStacksByName("Lucky Bullet") : 0;
        int thunderStacks = openingShot && playerInventory != null ? playerInventory.GetStacksByName("Thunder Round") : 0;
        int ramRodStacks = openingShot && playerInventory != null ? playerInventory.GetStacksByName("Ram Rod") : 0;
        int arrowStacks = playerInventory != null ? Mathf.Min(10, playerInventory.GetStacksByName("Arrow")) : 0;
        int bowStacks = playerInventory != null ? playerInventory.GetStacksByName("Bow") : 0;
        var hitTargets = new HashSet<Component>();
        Component ricochetSeed = null;
        Vector3 ricochetPoint = default;
        float ricochetDamage = 0f;

        // Use the effective range for both the ray and its visual tracer.
        int tracerTier = 0;
        Vector3 tracerEnd = shotOrigin + shotDirection * shotDistance;

        // If something is hit, stop the tracer at the impact point.
        RaycastHit[] hits = Physics.RaycastAll(shotOrigin, shotDirection, shotDistance,
            shotLayers, markedCrystal != null && currentTarget == markedTarget ? QueryTriggerInteraction.Collide : QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        int enemiesHit = 0;
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || !hit.collider.enabled || !hit.collider.gameObject.activeInHierarchy) continue;
            // A low-mounted gun can fire back across its own roll cage.
            if (owningCar != null && hit.collider.transform.IsChildOf(owningCar.transform)) continue;
            if (hit.collider.isTrigger)
            {
                XPCrystal crystal = XPCrystal.FromHit(hit.collider);
                if (crystal == null || crystal != markedCrystal || currentTarget != markedTarget) continue;
                tracerEnd = hit.point;
                crystal.TryShatter(shotDirection);
                break;
            }
            Component target = hit.collider.GetComponentInParent<ITurretDamageable>() as Component;
            if (target != null && !hitTargets.Add(target)) continue;
            tracerEnd = hit.point;

            int criticalHits = RollCriticalHits(75f * luckyStacks);

            float finalDamage = StandardHitDamage(hit.distance, criticalHits);

            if (ramRodStacks > 0)
                finalDamage *= 1f + ramRodStacks;

            ApplyDamage(hit, finalDamage, criticalHits);
            if (!isActiveAndEnabled || empDisabled)
                return;

            if (target != null)
            {
                tracerTier = Mathf.Max(tracerTier, criticalHits);
                enemiesHit++;
                if (ricochetSeed == null && !(target is BossRocketTarget))
                {
                    ricochetSeed = target;
                    ricochetPoint = hit.point;
                    ricochetDamage = finalDamage;
                }
                if (thunderStacks > 0 && thunderTargets.Add(target) && !(target is BossRocketTarget))
                    ApplyThunderRound(hit.point, hit.normal, finalDamage * .25f * thunderStacks, target);
            }

            if (hit.collider.gameObject.layer == 7 || hit.collider.GetComponentInParent<DestructibleEnemyStructure>() != null)
            {
                GameObject sparks = Instantiate(metalSparkParticles, hit.point, Quaternion.identity);
                Destroy(sparks, 5);

                switch (criticalHits)
                {
                    case 1:
                        AudioManager.Play3D(
                        critSound,
                        hit.point,
                        impactSoundVolume, 1, 20, 50); break;
                    case 2:
                        AudioManager.Play3D(
                        overcritSound,
                        hit.point,
                        impactSoundVolume, 1, 20, 50); break;
                    case 3:
                        AudioManager.Play3D(
                        overcritSound2,
                        hit.point,
                        impactSoundVolume, 1, 20, 50); break;
                    case 4:
                        AudioManager.Play3D(
                        overcritSound3,
                        hit.point,
                        impactSoundVolume, 0.8f, 20, 50); break;
                    case 5:
                        AudioManager.Play3D(
                        overcritSound4,
                        hit.point,
                        impactSoundVolume, 1, 20, 50); break;
                }
            }
            else
            {
                GameObject sparks = Instantiate(dirtSparkParticles, hit.point, Quaternion.identity);
                Destroy(sparks, 5);

                AudioManager.Play3D(
                    dirtImpactSound,
                    hit.point,
                    impactSoundVolume, 1, 20, 50);
            }
            if (target == null || enemiesHit > bowStacks) break;
        }

        if (arrowStacks > 0 && ricochetSeed != null && !arrowUsed)
        {
            arrowUsed = true;
            FireArrowRicochets(ricochetSeed, ricochetPoint, ricochetDamage,
                arrowStacks, thunderStacks, hitTargets);
        }

        if (tracerTier > 0 && criticalSmoke != null)
            OpeningShotTrail.Play(shotOrigin, tracerEnd, criticalSmoke, tracerTier);
        else
            ShowTracer(pellet, shotOrigin, tracerEnd);
    }

    private void ApplyThunderRound(Vector3 point, Vector3 normal, float damage, Component target)
    {
        ThunderRoundShockwave.Play(point, normal, 4.5f,
            metalSparkParticles != null
                ? metalSparkParticles.GetComponentInChildren<ParticleSystemRenderer>(true)?.sharedMaterial
                : null);
        ExplosionUtility.DamageEnemies(point, 4.5f, damage, 0f, target);
    }

    private void FireArrowRicochets(Component source, Vector3 from, float damage, int stacks,
        int thunderStacks, HashSet<Component> visited)
    {
        for (int jump = 0; jump < stacks; jump++)
        {
            Component nearest = null;
            Vector3 point = default;
            float nearestDistance = 9f * 9f;
            foreach (Collider collider in Physics.OverlapSphere(from, 9f, shotLayers,
                         QueryTriggerInteraction.Ignore))
            {
                Component candidate = collider.GetComponentInParent<ITurretDamageable>() as Component;
                if (candidate == null || visited.Contains(candidate) ||
                    (candidate is HordeEnemy enemy && (enemy.IsDead || !enemy.isActiveAndEnabled)) ||
                    (candidate is DestructibleEnemyStructure structure && !structure.IsTargetable))
                    continue;
                Vector3 candidatePoint = collider.bounds.center;
                float distance = (candidatePoint - from).sqrMagnitude;
                if (distance < .01f || distance >= nearestDistance ||
                    !HasArrowLineOfSight(from, candidatePoint, source, candidate)) continue;
                nearest = candidate;
                point = candidatePoint;
                nearestDistance = distance;
            }
            if (nearest == null) break;
            damage *= jump == 0 ? .4f : .85f;
            if (damage <= 0f) break;
            visited.Add(nearest);
            RicochetArrowVisual.Play(from, point, jump);
            (nearest as ITurretDamageable).TakeDamage(damage, point, 0f, 0);
            if (thunderStacks > 0)
                ApplyThunderRound(point, (point - from).normalized, damage * .25f * thunderStacks, nearest);
            from = point;
            source = nearest;
        }
    }

    private bool HasArrowLineOfSight(Vector3 from, Vector3 to, Component source, Component target)
    {
        Vector3 travel = to - from;
        RaycastHit[] obstacles = Physics.RaycastAll(from, travel.normalized, travel.magnitude,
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



    private Vector3 ApplyAccuracySpread(Vector3 direction)
    {
        if (accuracySpreadDegrees <= 0f)
            return direction;

        float spread =
            Mathf.Tan(accuracySpreadDegrees * Mathf.Deg2Rad);

        Vector2 randomSpread =
            Random.insideUnitCircle * spread;

        Vector3 right = GunVisual.right;
        Vector3 up = GunVisual.up;

        return (
            direction +
            right * randomSpread.x +
            up * randomSpread.y
        ).normalized;
    }


    private void ApplyDamage(
    RaycastHit hit,
    float finalDamage,
    int criticalHits)
    {
        ITurretDamageable damageable =
            hit.collider.GetComponentInParent<ITurretDamageable>();

        if (damageable != null)
        {
            if (damageable is DestructibleEnemyStructure structure && structure.TryGetComponent(out ChariotPatrol patrol))
                finalDamage *= patrol.Weakpoints.GetDamageMultiplier(hit.point);
            damageable.TakeDamage(
                finalDamage,
                hit.point,
                knockbackForce,
                criticalHits);

            HordeEnemy enemy = damageable as HordeEnemy;
            int windStacks = playerInventory != null ? playerInventory.GetStacksByName("Wind Bullets") : 0;
            if (enemy != null && !enemy.IsDead && windStacks > 0)
            {
                WindBulletImpact effect = enemy.GetComponent<WindBulletImpact>();
                if (effect == null) effect = enemy.gameObject.AddComponent<WindBulletImpact>();
                Material material = metalSparkParticles != null
                    ? metalSparkParticles.GetComponentInChildren<ParticleSystemRenderer>(true)?.sharedMaterial
                    : null;
                effect.Arm(windStacks, finalDamage, material);
            }

            return;
        }

        // Fallback for non-ITurretDamageable objects.
        hit.collider.SendMessageUpwards(
            damageMessage,
            finalDamage,
            SendMessageOptions.DontRequireReceiver);
    }


    // --------------------------------------------------
    // BULLET TRACER
    // --------------------------------------------------

    private void UpdateOverclockGlow()
    {
        bool active = MarkedMomentumActive && !empDisabled && GunVisual != null && muzzlePoint != null;
        if (active && overclockGlow == null)
        {
            overclockGlow = new GameObject("Overclock barrel glow").AddComponent<Light>();
            overclockGlow.transform.SetParent(GunVisual, false);
            overclockGlow.transform.position = Vector3.Lerp(GunVisual.position, muzzlePoint.position, .65f) + Vector3.up * .15f;
            overclockGlow.color = new Color32(255, 124, 48, 255);
            overclockGlow.range = 2.4f;
            overclockGlow.shadows = LightShadows.None;
        }
        if (overclockGlow == null) return;
        overclockGlow.enabled = active;
        if (active)
            overclockGlow.intensity = (2.1f + .5f * Mathf.Cos(Time.time * 12f)) * Mathf.Clamp01(MarkedMomentumRemaining * 3f);
    }

    private static void PrepareTracer(LineRenderer tracer)
    {
        if (tracer == null) return;
        tracer.useWorldSpace = true;
        tracer.positionCount = 2;
        tracer.enabled = false;
    }

    private LineRenderer CreatePelletTracer(int pellet)
    {
        // The template lives on the weapon itself. Cloning it would duplicate the turret.
        var trail = new GameObject("Pellet Tracer " + (pellet + 1));
        trail.layer = bulletTracer.gameObject.layer;
        trail.transform.SetParent(bulletTracer.transform, false);
        var line = trail.AddComponent<LineRenderer>();
        line.sharedMaterials = bulletTracer.sharedMaterials;
        line.widthCurve = bulletTracer.widthCurve;
        line.widthMultiplier = bulletTracer.widthMultiplier;
        line.colorGradient = bulletTracer.colorGradient;
        line.alignment = bulletTracer.alignment;
        line.textureMode = bulletTracer.textureMode;
        line.numCapVertices = bulletTracer.numCapVertices;
        line.shadowCastingMode = bulletTracer.shadowCastingMode;
        line.receiveShadows = bulletTracer.receiveShadows;
        PrepareTracer(line);
        return line;
    }

    internal void ShowTracer(int pellet, Vector3 start, Vector3 end)
    {
        if (bulletTracer == null) return;
        var tracer = bulletTracer;
        if (pellet > 0)
        {
            // Critical pellets use a separate effect and can leave gaps.
            while (pelletTracers.Count < pellet) pelletTracers.Add(null);
            if (pelletTracers[pellet - 1] == null)
                pelletTracers[pellet - 1] = CreatePelletTracer(pellet);
            tracer = pelletTracers[pellet - 1];
        }
        tracer.SetPosition(0, start);
        tracer.SetPosition(1, end);
        tracer.enabled = true;
        tracerOffTime = Time.time + Mathf.Max(0.01f, tracerLifetime);
    }

    private void HideTracers()
    {
        if (bulletTracer != null) bulletTracer.enabled = false;
        foreach (var tracer in pelletTracers)
            if (tracer != null) tracer.enabled = false;
        tracerOffTime = 0f;
    }

    private void UpdateBulletTracer()
    {
        if (tracerOffTime > 0f && Time.time >= tracerOffTime) HideTracers();
    }


    // --------------------------------------------------
    // MUZZLE FLASH
    // --------------------------------------------------

    private void PlayMuzzleFlash()
    {
        if (muzzleFlash == null)
            return;

        if (alternateMuzzle != null && firedMuzzle != null)
            muzzleFlash.transform.position = firedMuzzle.TransformPoint(flashOffset);

        Vector3 localEuler =
            muzzleFlash.transform.localEulerAngles;

        localEuler.x = Random.Range(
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

        GameObject casing = Instantiate(
            casingPrefab,
            casingEjectPoint.position,
            casingEjectPoint.rotation);

        Rigidbody casingBody = casing.GetComponent<Rigidbody>();

        if (casingBody != null)
        {
            Vector3 ejectionForce =
                casingEjectPoint.right *
                Random.Range(casingSideForce.x, casingSideForce.y) +

                casingEjectPoint.up *
                Random.Range(casingUpForce.x, casingUpForce.y);

            casingBody.AddForce(
                ejectionForce,
                ForceMode.Impulse);

            casingBody.AddTorque(
                Random.insideUnitSphere * casingRandomTorque,
                ForceMode.Impulse);
        }

        Destroy(casing, casingLifetime);
    }


    // --------------------------------------------------
    // RELOADING
    // --------------------------------------------------

    private void BeginReload()
    {
        if (!isActiveAndEnabled || empDisabled || isReloading || currentAmmo >= magazineSize)
            return;

        isReloading = true;

        aimTween?.Kill();
        aimTween = null;
        hasAimTweenRotation = false;

        float totalReloadTime =
            Mathf.Max(0.01f, reloadTime);
        reloadBaseDuration = totalReloadTime;

        float poseTime = Mathf.Min(
            Mathf.Max(0.01f, reloadPoseTransitionTime),
            totalReloadTime);

        float holdTime =
            Mathf.Max(0f, totalReloadTime - poseTime);

        reloadSequence?.Kill();

        reloadSequence = DOTween.Sequence();

        if (GunVisual != null)
        {
            reloadSequence.Append(
                GunVisual
                    .DOLocalRotate(
                        reloadLocalEulerAngles,
                        poseTime,
                        RotateMode.Fast)
                    .SetEase(reloadPoseEase));
        }
        else
        {
            reloadSequence.AppendInterval(poseTime);
        }

        reloadSequence.AppendInterval(holdTime);
        reloadSequence.timeScale = reloadBaseDuration / EffectiveReloadTime;

        reloadSequence.OnComplete(() =>
        {
            currentAmmo = magazineSize;

            isReloading = false;
            reloadSequence = null;

            nextAimTweenTime = 0f;
            hasAimTweenRotation = false;
        });

        if (reloadSound != null)
        {
            AudioManager.Play3D(
                reloadSound,
                transform.position,
                reloadSoundVolume);
        }
    }


    // --------------------------------------------------
    // DEBUG
    // --------------------------------------------------

    private void OnDrawGizmosSelected()
    {
        if (carStats == null)
            return;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, EffectiveDetectionRange);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position,
            EffectiveDetectionRange * EffectiveMarkedTargetRangeMultiplier);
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

    // Card previews assume the car is airborne and show an ordinary shot at close range.
    private float StandardHitDamage(float distance, int criticalHits)
    {
        if (playerInventory == null) return CalculateCriticalDamage(damagePerShot, criticalHits);
        float bullet = damagePerShot * playerInventory.TapeMultiplier(distance) *
            playerInventory.DoveTurretMultiplier(owningCar);
        float damage = CalculateCriticalDamage(bullet, criticalHits);
        if (driverSeat != null && !driverSeat.IsOccupied)
            damage += 12f * playerInventory.GetStacksByName("Advanced Computer System");
        damage += playerInventory.TurretSodaDamage(carStats);
        return playerInventory.HasItemByName("OP Turret") ? 2f * damage : damage;
    }

    private float CalculateCriticalDamage(
    float baseDamage,
    int criticalHits)
    {
        if (criticalHits <= 0)
            return baseDamage;

        return baseDamage * Mathf.Pow(
            Mathf.Max(1f, criticalDamageMultiplier),
            criticalHits);
    }

}
