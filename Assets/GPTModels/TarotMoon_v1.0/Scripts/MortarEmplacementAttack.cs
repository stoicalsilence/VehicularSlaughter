using UnityEngine;

/// <summary>Stationary mortar. Its owning Tarot runtime drives all attack ticks.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(DestructibleEnemyStructure))]
public sealed class MortarEmplacementAttack : MonoBehaviour
{
    public enum FireMode { SingleShell, Barrage }
    public enum BarrageTargeting { LockEntireBarrage, ResampleBeforeEachShot, PredictFollowUpShots }
    [Header("Model (+Z forward; pitch rest horizontal)")]
    [SerializeField] private Transform yawPivot, pitchPivot, shellOrigin;
    [SerializeField] private Transform recoilPivot;
    [SerializeField, Min(0f)] private float yawDegreesPerSecond = 90f;
    [SerializeField, Min(0f)] private float pitchDegreesPerSecond = 90f;
    [SerializeField, Range(0f, 85f)] private float minimumElevation = 25f;
    [SerializeField, Range(0f, 89f)] private float maximumElevation = 80f;
    [SerializeField] private bool snapAimOnLaunch = true;
    [SerializeField, Min(0f)] private float recoilDistance = .45f;
    [SerializeField, Min(.01f)] private float recoilReturnSeconds = .25f;
    [Header("Ammunition cell")]
    [SerializeField] private Renderer emissiveCore;
    [Tooltip("Seconds of visible charge before a launch. Zero keeps the cell at idle brightness.")]
    [SerializeField, Min(0f)] private float chargeCueSeconds = 1.4f;
    [SerializeField, ColorUsage(false, true)] private Color chargedEmission = new Color(.8f, 1.9f, 3f);

    [Header("Fire pattern")]
    [SerializeField] private FireMode fireMode = FireMode.Barrage;
    [SerializeField] private BarrageTargeting barrageTargeting = BarrageTargeting.PredictFollowUpShots;
    [SerializeField, Range(2, 12)] private int shellsPerBarrage = 3;
    [SerializeField, Min(.05f)] private float secondsBetweenShells = 1.6f;
    [Tooltip("Random cooldown AFTER the final launch, not after impact.")]
    [SerializeField, Min(.25f)] private float minimumBarrageCooldown = 10f;
    [SerializeField, Min(.25f)] private float maximumBarrageCooldown = 16f;
    [Tooltip("Give single-shell mode its own cadence. Disable for a controlled comparison at identical cooldowns.")]
    [SerializeField] private bool useSeparateSingleCooldown = true;
    [SerializeField, Min(.25f)] private float minimumSingleCooldown = 5f;
    [SerializeField, Min(.25f)] private float maximumSingleCooldown = 8f;
    [SerializeField, Min(0f)] private float initialGraceSeconds = 4f;
    [SerializeField, Min(0f)] private float minimumAttackDistance = 0f;
    [Tooltip("Horizontal range in metres. Zero = entire battlefield.")]
    [SerializeField, Min(0f)] private float maximumAttackDistance = 0f;
    [SerializeField, Min(.1f)] private float failedTargetRetrySeconds = 1f;

    [Header("Targeting / accuracy")]
    [SerializeField, Min(0f)] private float firstShellScatter = 1f;
    [SerializeField, Min(0f)] private float minimumSecondaryScatter = 6f;
    [SerializeField, Min(0f)] private float maximumSecondaryScatter = 10f;
    [Tooltip("Lead sampled physical velocity at lock time only. Zero = current position.")]
    [SerializeField, Min(0f)] private float onFootLeadSeconds = .15f;
    [SerializeField, Min(0f)] private float vehicleLeadSeconds = .1f;
    [SerializeField, Min(0f)] private float maximumLeadDistance = 20f;
    [Tooltip("Additional vehicle lead as a fraction of the shell flight time. Applied only while the car is moving.")]
    [SerializeField, Range(0f, 1f)] private float vehicleFlightLeadFraction = .65f;
    [Tooltip("Fraction of the usual secondary scatter when predicting follow-up shots.")]
    [SerializeField, Range(0f, 1f)] private float predictedFollowUpScatter = .55f;
    [SerializeField, Min(0f)] private float landingBoundaryPadding = 1f;
    [Header("Flight / warning")]
    [SerializeField, Min(.25f)] private float minimumFlightSeconds = 3f;
    [SerializeField, Min(.25f)] private float maximumFlightSeconds = 3f;
    [Tooltip("Height above the straight line between muzzle and landing point.")]
    [SerializeField, Min(1f)] private float arcHeight = 45f;
    [SerializeField, Min(0f)] private float extraArcHeightPerMetre = 0f;
    [SerializeField, Min(1f)] private float maximumArcHeight = 100f;
    [Tooltip("Minimum readable warning. Automatically clamped to shell flight duration; warning cannot be disabled.")]
    [SerializeField, Min(.25f)] private float warningSeconds = 2.5f;
    [SerializeField, Min(.01f)] private float warningSurfaceOffset = .12f;
    [SerializeField] private Color warningColor = new Color(1f, .29f, .16f, .85f);
    [SerializeField, Range(0f, 1f)] private float warningFillOpacity = .12f;
    [Header("Damage per shell")]
    [SerializeField, Min(.1f)] private float explosionRadius = 5f;
    [Tooltip("Maximum height difference from blast centre; protects actors high above or below the blast.")]
    [SerializeField, Min(.1f)] private float verticalReach = 5f;
    [SerializeField, Min(0f)] private float playerDamage = 25f;
    [SerializeField, Min(0f)] private float vehicleDamage = 20f;
    [SerializeField, Min(0f)] private float hordeDamage = 100f;
    [SerializeField, Min(0f)] private float hordeKnockback = 8f;
    [Header("Blast launch (metres/second)")]
    [SerializeField, Min(0f)] private float playerHorizontalLaunch = 12f;
    [SerializeField, Min(0f)] private float playerUpwardLaunch = 8f;
    [SerializeField, Min(0f)] private float vehicleHorizontalLaunch = 14f;
    [SerializeField, Min(0f)] private float vehicleUpwardLaunch = 5f;
    [Tooltip("Roll added to the vehicle around the sideways push axis, in radians/second.")]
    [SerializeField, Min(0f)] private float vehicleRollLaunch = 1.2f;
    [SerializeField] private bool damageUnoccupiedVehicle;
    [SerializeField] private bool damageOtherStructures = true;
    [SerializeField, Min(0f)] private float structureDamage = 60f;
    [SerializeField] private bool distanceFalloff = true;
    [SerializeField, Range(0f, 1f)] private float edgeDamageFraction = .5f;
    [SerializeField] private bool scalePlayerAndVehicleDamageWithThreat;
    [SerializeField] private bool scaleHordeDamageWithThreat;
    [SerializeField, Range(1f, 10f)] private float maximumThreatDamageMultiplier = 3f;
    [Tooltip("Include player, vehicle and horde collider layers (and structures if enabled).")]
    [SerializeField] private LayerMask damageLayers = ~0;

    [Header("Prefab references (explicit assets; no Resources folder)")]
    [SerializeField] private GameObject shellPrefab, launchPrefab, impactPrefab;
    [SerializeField] private Material groundMarkerMaterial;
    [SerializeField, Min(.01f)] private float shellScale = 1f;
    [SerializeField, Min(.01f)] private float launchScale = 1f;
    [SerializeField, Min(.01f)] private float impactScale = 1f;
    [SerializeField, Min(.1f)] private float launchLifetime = 2f;
    [SerializeField, Min(.1f)] private float impactLifetime = 5f;
    [SerializeField, Min(0f)] private float shellTrailTailSeconds = 1.5f;
    [Header("Scorch marks")]
    [SerializeField] private bool leaveScorchMarks = true;
    [SerializeField, Min(.1f)] private float scorchRadius = 3.5f;
    [SerializeField, Min(.1f)] private float scorchLifetime = 40f;
    [SerializeField, Min(0f)] private float scorchFadeSeconds = 8f;
    [SerializeField, Range(0f, 1f)] private float scorchOpacity = .72f;
    [Header("Spatial audio")]
    [SerializeField] private AudioClip launchSound, incomingSound, impactSound, placementSound;
    [SerializeField, Range(0f, 1f)] private float launchVolume = .85f, incomingVolume = .7f, impactVolume = .95f;
    [SerializeField, Min(1f)] private float launchAudibleDistance = 260f, incomingAudibleDistance = 100f, impactAudibleDistance = 160f;
    [SerializeField, Min(0f)] private float incomingSoundLead = 1.4f;
    [SerializeField] private ParticleSystem[] placementParticles;

    private HordeManager horde;
    private PlayerHealth player;
    private PlayerVehicleInteractor interactor;
    private CharacterController playerCollider;
    private CarController cachedCar;
    private Rigidbody carBody;
    private MoonMortarField field;
    private DestructibleEnemyStructure owner;
    private Quaternion yawRest, pitchRest;
    private Vector3 recoilRest, lockedCentre;
    private float yaw, pitch, recoil, untilShot, scatterAngle;
    private int shotIndex, shotCount;
    private bool ready;
    private MaterialPropertyBlock coreProperties;
    private Color idleEmission;
    private float lastCharge = -1f;
    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    public bool IsConfigured => yawPivot != null && pitchPivot != null && shellOrigin != null &&
        yawPivot != transform && yawPivot.IsChildOf(transform) && pitchPivot != yawPivot && pitchPivot.IsChildOf(yawPivot) &&
        shellOrigin != pitchPivot && shellOrigin.IsChildOf(pitchPivot) && shellPrefab != null && groundMarkerMaterial != null &&
        (recoilPivot == null || (recoilPivot != pitchPivot && recoilPivot.IsChildOf(pitchPivot)));
    internal void Initialize(HordeManager manager, PlayerHealth target, MoonMortarField world)
    {
        if (ready) return;
        if (!IsConfigured || target == null || world == null) throw new System.InvalidOperationException("Moon: invalid mortar setup.");
        owner = GetComponent<DestructibleEnemyStructure>(); horde = manager; player = target; field = world;
        interactor = player.GetComponent<PlayerVehicleInteractor>(); playerCollider = player.GetComponent<CharacterController>();
        yawRest = yawPivot.localRotation; pitchRest = pitchPivot.localRotation;
        if (recoilPivot != null) recoilRest = recoilPivot.localPosition;
        if (emissiveCore != null && emissiveCore.sharedMaterial != null && emissiveCore.sharedMaterial.HasProperty(EmissionColor))
        {
            coreProperties = new MaterialPropertyBlock();
            idleEmission = emissiveCore.sharedMaterial.GetColor(EmissionColor) * .28f;
            SetCharge(0f);
        }
        untilShot = Mathf.Max(0f, initialGraceSeconds); ready = true;
        if (placementParticles != null) foreach (var ps in placementParticles) if (ps != null) ps.Play(true);
        if (placementSound != null) AudioManager.Play3D(placementSound, transform.position, .8f, 1, 1, 100);
    }
    private void SetCharge(float charge)
    {
        if (coreProperties == null || charge == lastCharge) return;
        lastCharge = charge;
        emissiveCore.GetPropertyBlock(coreProperties);
        coreProperties.SetColor(EmissionColor, Color.Lerp(idleEmission, chargedEmission, charge));
        emissiveCore.SetPropertyBlock(coreProperties);
    }
    private CarController OccupiedCar => interactor != null && interactor.IsInVehicle ? interactor.currentCarController : null;
    private Vector3 LivePosition()
    {
        var car = OccupiedCar;
        return car != null && !car.IsVehicleWrecked ? car.transform.position : player.transform.position;
    }
    private Vector3 PredictedCentre(float flight)
    {
        var car = OccupiedCar;
        Vector3 velocity = Vector3.zero; float lead = onFootLeadSeconds;
        if (car != null && !car.IsVehicleWrecked)
        {
            if (car != cachedCar) { cachedCar = car; carBody = car.GetComponent<Rigidbody>(); }
            if (carBody != null) velocity = carBody.velocity;
            lead = vehicleLeadSeconds + Mathf.Max(0f, flight) * Mathf.Clamp01(vehicleFlightLeadFraction);
        }
        else if (playerCollider != null && playerCollider.enabled) velocity = playerCollider.velocity;
        velocity.y = 0f;
        if (float.IsNaN(velocity.sqrMagnitude) || float.IsInfinity(velocity.sqrMagnitude)) velocity = Vector3.zero;
        return LivePosition() + Vector3.ClampMagnitude(velocity * Mathf.Max(0f, lead), Mathf.Max(0f, maximumLeadDistance));
    }
    private bool InRange(Vector3 position)
    {
        Vector3 d = position - transform.position; d.y = 0f;
        float min = Mathf.Max(0f, minimumAttackDistance), max = Mathf.Max(min, maximumAttackDistance);
        return d.sqrMagnitude >= min * min && (maximumAttackDistance <= 0f || d.sqrMagnitude <= max * max);
    }
    private float HeightFor(Vector3 point)
    {
        Vector3 d = point - shellOrigin.position; d.y = 0f;
        return Mathf.Clamp(arcHeight + d.magnitude * Mathf.Max(0f, extraArcHeightPerMetre), 1f, Mathf.Max(1f, maximumArcHeight));
    }
    private void Aim(Vector3 point, float dt, bool snap)
    {
        // The shell's initial tangent includes the world-up arc even on a tilted chassis.
        Vector3 launchDirection = point - shellOrigin.position + Vector3.up * (4f * HeightFor(point));
        Vector3 local = Quaternion.Inverse(yawPivot.parent.rotation * yawRest) * launchDirection;
        float desiredYaw = local.x * local.x + local.z * local.z > .001f ? Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg : yaw;
        yaw = snap ? desiredYaw : Mathf.MoveTowardsAngle(yaw, desiredYaw, Mathf.Max(0f, yawDegreesPerSecond) * dt);
        yawPivot.localRotation = yawRest * Quaternion.Euler(0f, yaw, 0f);
        Vector3 pitchDirection = Quaternion.Inverse(pitchPivot.parent.rotation * pitchRest) * launchDirection;
        float horizontal = new Vector2(pitchDirection.x, pitchDirection.z).magnitude;
        float elevation = Mathf.Atan2(pitchDirection.y, Mathf.Max(.01f, horizontal)) * Mathf.Rad2Deg;
        float desiredPitch = -Mathf.Clamp(elevation, minimumElevation, Mathf.Max(minimumElevation, maximumElevation));
        pitch = snap ? desiredPitch : Mathf.MoveTowards(pitch, desiredPitch, Mathf.Max(0f, pitchDegreesPerSecond) * dt);
        pitchPivot.localRotation = pitchRest * Quaternion.Euler(pitch, 0f, 0f);
    }
    internal void ManagedTick(float dt)
    {
        if (!ready || !isActiveAndEnabled || owner == null || !owner.IsTargetable || player == null || player.CurrentHealth <= 0f) return;
        Vector3 live = LivePosition();
        if (recoilPivot != null)
        {
            recoil = Mathf.MoveTowards(recoil, 0f, Mathf.Max(.01f, recoilDistance) * dt / Mathf.Max(.01f, recoilReturnSeconds));
            recoilPivot.localPosition = recoilRest - Vector3.forward * recoil;
        }
        untilShot -= dt;
        bool inRange = InRange(live);
        float cue = shotCount > 0 ? Mathf.Min(chargeCueSeconds, secondsBetweenShells) : chargeCueSeconds;
        SetCharge((inRange || shotCount > 0) && cue > 0f ? Mathf.SmoothStep(0f, 1f, 1f - untilShot / cue) : 0f);
        if (shotCount == 0)
        {
            Aim(live, dt, false);
            if (untilShot > 0f || !inRange) return;
            shotCount = fireMode == FireMode.SingleShell ? 1 : Mathf.Clamp(shellsPerBarrage, 2, 12);
            shotIndex = 0; scatterAngle = Random.Range(0f, Mathf.PI * 2f);
        }
        if (untilShot > 0f) return;
        if (!field.HasCapacity) { untilShot = .2f; return; }
        float flight = Random.Range(Mathf.Max(.25f, minimumFlightSeconds), Mathf.Max(Mathf.Max(.25f, minimumFlightSeconds), maximumFlightSeconds));
        Vector3 centre = shotIndex == 0 || barrageTargeting != BarrageTargeting.LockEntireBarrage
            ? PredictedCentre(flight) : lockedCentre;
        if (shotIndex == 0) lockedCentre = centre;
        Vector2 offset;
        if (shotIndex == 0) offset = Random.insideUnitCircle * Mathf.Max(0f, firstShellScatter);
        else
        {
            float angle = scatterAngle + (shotIndex - 1) * Mathf.PI * 2f / Mathf.Max(1, shotCount - 1);
            float min = Mathf.Max(0f, minimumSecondaryScatter), max = Mathf.Max(min, maximumSecondaryScatter);
            float scatter = barrageTargeting == BarrageTargeting.PredictFollowUpShots
                ? Mathf.Clamp01(predictedFollowUpScatter) : 1f;
            offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (Random.Range(min, max) * scatter);
        }
        Vector3 desired = centre + new Vector3(offset.x, 0f, offset.y);
        if (!field.TryGround(desired, landingBoundaryPadding, out Vector3 landing))
        { shotCount = 0; untilShot = Mathf.Max(.1f, failedTargetRetrySeconds); return; }
        Aim(landing, dt, snapAimOnLaunch);
        float hostileScale = Mathf.Clamp(horde.EnemyDamageMultiplier, 1f, Mathf.Max(1f, maximumThreatDamageMultiplier));
        float friendlyScale = Mathf.Clamp(horde.EnemyHealthMultiplier, 1f, Mathf.Max(1f, maximumThreatDamageMultiplier));
        var shot = new MoonMortarShot
        {
            Start = shellOrigin.position, Landing = landing, Height = HeightFor(landing), Flight = flight,
            Warning = Mathf.Clamp(warningSeconds, .25f, flight), WarningOffset = warningSurfaceOffset,
            WarningColor = warningColor, WarningFill = warningFillOpacity, Radius = Mathf.Max(.1f, explosionRadius), VerticalReach = Mathf.Max(.1f, verticalReach),
            PlayerDamage = playerDamage * (scalePlayerAndVehicleDamageWithThreat ? hostileScale : 1f),
            VehicleDamage = vehicleDamage * (scalePlayerAndVehicleDamageWithThreat ? hostileScale : 1f),
            HordeDamage = hordeDamage * (scaleHordeDamageWithThreat ? friendlyScale : 1f),
            Knockback = hordeKnockback, PlayerLaunch = new Vector2(playerHorizontalLaunch, playerUpwardLaunch),
            VehicleLaunch = new Vector3(vehicleHorizontalLaunch, vehicleUpwardLaunch, vehicleRollLaunch),
            Parked = damageUnoccupiedVehicle, Structures = damageOtherStructures,
            StructureDamage = structureDamage, Falloff = distanceFalloff, Edge = edgeDamageFraction, Layers = damageLayers,
            Owner = owner, Shell = shellPrefab, Launch = launchPrefab, Impact = impactPrefab, Marker = groundMarkerMaterial,
            ShellScale = shellScale, LaunchScale = launchScale, ImpactScale = impactScale,
            LaunchLifetime = launchLifetime, ImpactLifetime = impactLifetime, Tail = shellTrailTailSeconds,
            Scorch = leaveScorchMarks, ScorchRadius = scorchRadius, ScorchLifetime = scorchLifetime, ScorchFade = scorchFadeSeconds, ScorchOpacity = scorchOpacity,
            LaunchAudio = launchSound, IncomingAudio = incomingSound, ImpactAudio = impactSound,
            LaunchVolume = launchVolume, IncomingVolume = incomingVolume, ImpactVolume = impactVolume,
            LaunchRange = launchAudibleDistance, IncomingRange = incomingAudibleDistance, ImpactRange = impactAudibleDistance, IncomingLead = incomingSoundLead
        };
        if (!field.Launch(shot)) { untilShot = .2f; return; }
        SetCharge(0f);
        recoil = Mathf.Max(0f, recoilDistance);
        if (recoilPivot != null) recoilPivot.localPosition = recoilRest - Vector3.forward * recoil;
        if (++shotIndex >= shotCount)
        {
            shotCount = 0;
            bool single = fireMode == FireMode.SingleShell && useSeparateSingleCooldown;
            float min = Mathf.Max(.25f, single ? minimumSingleCooldown : minimumBarrageCooldown);
            untilShot = Random.Range(min, Mathf.Max(min, single ? maximumSingleCooldown : maximumBarrageCooldown));
        }
        else untilShot = Mathf.Max(.05f, secondsBetweenShells);
    }
    private void OnDrawGizmosSelected()
    {
        if (maximumAttackDistance > 0f) { Gizmos.color = new Color(.55f,.76f,1f,.35f); Gizmos.DrawWireSphere(transform.position, maximumAttackDistance); }
        if (shellOrigin != null) { Gizmos.color = Color.cyan; Gizmos.DrawRay(shellOrigin.position, shellOrigin.forward * 3f); }
    }
}
