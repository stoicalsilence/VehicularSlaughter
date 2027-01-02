using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum HordeEnemyVariant { Normal, Elite, EMP }

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CapsuleCollider))]
public sealed class HordeEnemy : MonoBehaviour, ITurretDamageable
{
    [Header("Variants")]
    [SerializeField] private bool allowEliteVariant = true;
    [SerializeField] private bool allowEmpVariant;
    [Tooltip("Shared, solid-blue material. Must support this enemy's baked animation shader if used.")]
    [SerializeField] private Material empBlueMaterial;

    public HordeEnemyVariant Variant { get; private set; }
    public bool IsElite => Variant == HordeEnemyVariant.Elite;
    public bool IsEMP => Variant == HordeEnemyVariant.EMP;
    public bool CanBeElite => allowEliteVariant;
    public bool CanBeEMP => allowEmpVariant && empBlueMaterial != null && !IsFlying && !IsSupportBanner;
    // Combat behavior is a prefab component, NOT a mutually exclusive variant.
    public bool IsRanged => !IsSupportBanner && rangedAttack != null && rangedAttack.enabled;
    public bool IsFlying => !IsSupportBanner && flyingAttack != null && flyingAttack.enabled;
    // Chunky is also a prefab component. Only collision/contact hooks call it.
    public HordeChunkyImpact ChunkyImpact { get; private set; }
    // Prevent recycled enemies from inheriting ownership of a projectile in flight.
    public uint SpawnGeneration { get; private set; }
    public bool IsTarotEventEnemy { get; private set; }
    [Tooltip("Optional normally-inactive child marker for event hunters/bosses.")]
    [SerializeField] private GameObject tarotEventIndicator;

    // A support archetype is always non-attacking, even if its behavior is disabled.
    public bool IsSupportBanner => supportBanner != null;
    internal HordeSupportBanner SupportBanner => supportBanner;
    private HordeSupportBanner supportBanner;
    private HordeRangedAttack rangedAttack;
    private HordeJetpackAttack jetpack;
    private bool InJetFlight => jetpack != null && jetpack.Airborne;
    internal float ProjectileSpeedMultiplier => jetpack != null ? jetpack.ProjectileSpeedMultiplier : 1f;
    internal void PauseJetpackAudio(bool paused)
    {
        if (InJetFlight) jetpack.PauseExhaust(paused);
    }
    private HordeFlyingAttack flyingAttack;

    private Vector3 baseLocalScale;
    private CollisionDetectionMode baseCollisionMode;
    private bool empVisualApplied;
    private sealed class VariantRendererState
    {
        public Renderer renderer;
        public Material[] normalMaterials;
        public Material[] empMaterials;
        public Material[] flashMaterials;
    }
    private readonly List<VariantRendererState> variantRenderers = new List<VariantRendererState>();

    private float EffectiveStopDistance => IsEMP ? 0f : stopDistance;
    private float VariantMotionMultiplier => Mathf.Max(1f, variantSpeedMultiplier);
    private float variantSpeedMultiplier = 1f;

    [Header("Movement")]
    [SerializeField] private float moveSpeed = 4.5f;
    [SerializeField] private float acceleration = 18f;
    [SerializeField] private float turnSpeed = 720f;
    [SerializeField] private float stopDistance = 1.2f;

    [Header("Enemy Separation")]
    [SerializeField] private LayerMask enemyLayers;
    [SerializeField] private float separationRadius = 1.5f;
    [SerializeField] private float separationStrength = 2.5f;

    [Header("Tree Avoidance")]
    [SerializeField, Min(0f)] private float treeLookAhead = 1.8f;
    [SerializeField, Min(0f)] private float treeClearance = 0.2f;
    private Collider avoidedTree;
    private Collider adjacentTree;
    private float passingSide;

    [Header("Wall Climbing")]
    [SerializeField] private LayerMask climbableLayers;

    [SerializeField] private float wallProbeDistance = 1.2f;
    [SerializeField] private float maxWallNormalY = 0.35f;

    [SerializeField] private float climbSpeed = 4f;
    [SerializeField] private float climbAcceleration = 20f;
    [SerializeField] private float wallStickSpeed = 1.5f;

    [Range(0f, 1f)]
    [SerializeField] private float minimumClimbUpDot = 0.45f;

    public XPBlobPool xpBlobPool;
    [SerializeField] private float xpDropValue = 10f;

    // Components
    private Rigidbody rb;
    private CapsuleCollider capsule;

    // Rigidbody gravity state.
    private bool defaultGravity;

    // Climbing state.
    private bool isClimbing;
    internal bool InStack { get; private set; }
    internal Bounds BodyBounds => capsule.bounds;

    // Queried only for the marked enemy. The flash cache excludes attack effects
    // and aura meshes, and only the active baked animation frame should count.
    internal Bounds MarkBounds
    {
        get
        {
            Bounds bounds = BodyBounds;
            foreach (var state in variantRenderers)
            {
                Renderer part = state.renderer;
                if (part != null && part.enabled && part.gameObject.activeInHierarchy)
                    bounds.Encapsulate(part.bounds);
            }
            return bounds;
        }
    }

    private float massBeforeStack;
    private Vector3 wallNormal;
    private Vector3 climbForward;

    // AI update scheduling.
    private float simulationTimer;

    // Reusable physics buffer. Avoids allocations.
    private readonly Collider[] separationBuffer =
        new Collider[24];

    private Vector3 Velocity
    {
        get
        {
            return rb.velocity;
        }
        set
        {
            rb.velocity = value;
        }
    }

    [Header("Health")]
    [SerializeField, Min(1f)]
    private float maxHealth = 30f;

    [Header("Contact Damage")]
    [SerializeField, Min(0f)]
    public float contactDamage = 10f;

    private float currentHealth;
    private bool isDead;

    public float CurrentHealth => currentHealth;
    public float MaxHealth => Mathf.Max(1f, maxHealth * HealthMultiplier);
    public bool IsDead => isDead;

    // Only a turret that explicitly marks this enemy subscribes.
    // Clear that mark before this pooled instance can be reused.
    public event System.Action<HordeEnemy> TurretTargetInvalidated;

    // Fired only for genuine lethal damage, before this pooled enemy is invalidated.
    // EMP self-detonation against a car intentionally does not trigger this event.
    public event System.Action<HordeEnemy, Vector3> KilledAtPosition;


    [Header("Hit Feedback")]
    [SerializeField]
    private float hitFlashDuration = 0.08f;

    [Tooltip("Shared solid-white material, preferably Unlit with no texture.")]
    [SerializeField] private Material hitFlashMaterial;

    [Tooltip("Allow blue EMP enemies to briefly flash white when hit.")]
    [SerializeField] private bool flashEMPEnemies = true;

    private Coroutine hitFlashRoutine;
    private float hitFlashEndsAt;


    [Header("Death")]
    public DeathParticlePool deathParticlePool;
    public PlayerInventory playerInventory;

    [SerializeField]
    private AudioClip deathSound;

    [SerializeField, Range(0f, 1f)]
    private float deathSoundVolume = 1f;

    [Header("Hit Audio")]
    [SerializeField] private AudioClip hitSound;
    [SerializeField] private AudioClip altHitSound;

    [SerializeField, Range(0f, 1f)]
    private float hitSoundVolume = 0.8f;

    [Header("Knockback")]
    [SerializeField, Range(0f, 1f)]
    private float knockbackResistancePercent = 0f;

    [SerializeField, Min(0f)]
    private float knockbackDuration = 0.25f;

    internal bool IsKnockedBack => knockbackTimer > 0f || tornadoLandingUntil > 0f;
    private float knockbackTimer;
    private DesertTornado.Ride tornadoRide;
    private float tornadoLandingUntil;
    private float tornadoLandingFraction;

    [Header("Vehicle Impact")]
    [SerializeField]
    [Tooltip("When disabled, this enemy cannot be damaged or pushed by the car, but it can still damage the car on impact.")]
    private bool canBeRunOver = true;

    [SerializeField, Min(0f)]
    [Tooltip("Scales damage received from the car. Lower values make this enemy harder to run over.")]
    private float vehicleDamageMultiplier = 1f;

    [SerializeField, Min(0f)]
    [Tooltip("Scales knockback received from the car, before the general knockback resistance is applied.")]
    private float vehicleKnockbackMultiplier = 1f;

    [SerializeField, Min(0f)]
    [Tooltip("Scales how much this enemy damages the car when hit. Use higher values for armored/heavy enemies.")]
    private float vehicleImpactCarDamageMultiplier = 1f;

    [Tooltip("Vehicle-specific contact factor. Multiply the scaled contactDamage by this; do not apply run difficulty again.")]
    [SerializeField, Min(0f)]
    public float vehicleContactDamageMultiplier = 1f;

    [SerializeField, Min(0.05f)]
    [Tooltip("Prevents multiple colliders or repeated contacts from applying several vehicle hits in quick succession.")]
    private float vehicleHitCooldown = 0.4f;

    private float nextVehicleHitTime;
    private bool lastVehicleHitWasLanding;
    internal bool RecoveringFromLanding => lastVehicleHitWasLanding && Time.time < nextVehicleHitTime;

    // Valid only during the lethal-hit callback. Never retained by a recycled enemy.
    internal Vector3 VehicleDeathVelocity { get; private set; }
    internal float VehicleDeathStrength { get; private set; }

    [Header("Baked Animation")]
    [SerializeField] private HordeBakedAnimator bakedAnimator;

    // Per-spawn difficulty snapshot plus independent temporary support modifiers.
    public float HealthMultiplier { get; private set; } = 1f;
    private float spawnSpeedMultiplier = 1f;
    private float spawnDamageMultiplier = 1f;
    private float supportSpeedMultiplier = 1f;
    private float supportDamageMultiplier = 1f;
    private float supportDamageTakenMultiplier = 1f;
    public float SpeedMultiplier => spawnSpeedMultiplier * supportSpeedMultiplier *
        (playerInventory != null && playerInventory.InSlowZone(transform.position) ? .5f : 1f);
    public float DamageMultiplier => IsSupportBanner ? 0f : spawnDamageMultiplier * supportDamageMultiplier;
    public bool IsSupportBuffed => supportSpeedMultiplier > 1f ||
        supportDamageMultiplier > 1f || supportDamageTakenMultiplier < 1f;

    internal void IncreaseLastStandStrength(float powerGain, float speedGain)
    {
        HealthMultiplier *= powerGain;
        currentHealth *= powerGain;
        spawnDamageMultiplier *= powerGain;
        spawnSpeedMultiplier *= speedGain;
        RefreshContactDamage();
    }

    internal void SetSupportBuff(float speed, float damage, float damageTaken)
    {
        if (IsSupportBanner || isDead) { speed = 1f; damage = 1f; damageTaken = 1f; }
        if (supportSpeedMultiplier == speed && supportDamageMultiplier == damage &&
            supportDamageTakenMultiplier == damageTaken) return;
        supportSpeedMultiplier = speed;
        supportDamageMultiplier = damage;
        supportDamageTakenMultiplier = damageTaken;
        RefreshContactDamage();
    }

    private void RefreshContactDamage()
    {
        contactDamage = IsSupportBanner || ((IsRanged || IsFlying) && !IsEMP)
            ? 0f : Mathf.Max(0f, baseContactDamage) * DamageMultiplier;
    }
    public float MoveSpeed => moveSpeed * SpeedMultiplier;
    public float ClimbSpeed => climbSpeed * SpeedMultiplier;

    // Fast, allocation-free read for the centralized footstep controller.
    // No raycasts or extra components per enemy.
    internal bool IsMovingForFootsteps
    {
        get
        {
            if (isDead || !isActiveAndEnabled || isClimbing || IsFlying || InJetFlight ||
                knockbackTimer > 0f || rb == null)
                return false;

            Vector3 v = rb.velocity;
            return Mathf.Abs(v.y) < 1.8f && (v.x * v.x + v.z * v.z) > 0.64f;
        }
    }

    // Contact damage stays a public field for existing player/car callers.
    // Capture it once, then restore from the base on every pool reuse.
    private float baseContactDamage;
    public float BaseContactDamage => baseContactDamage;

    public float VehicleImpactCarDamageMultiplier =>
        IsEMP || IsSupportBanner ? 0f : vehicleImpactCarDamageMultiplier * DamageMultiplier;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        capsule = GetComponent<CapsuleCollider>();

        defaultGravity = rb.useGravity;
        baseLocalScale = transform.localScale;
        baseCollisionMode = rb.collisionDetectionMode;
        supportBanner = GetComponent<HordeSupportBanner>();
        rangedAttack = GetComponent<HordeRangedAttack>();
        jetpack = GetComponent<HordeJetpackAttack>();
        flyingAttack = GetComponent<HordeFlyingAttack>();
        ChunkyImpact = IsSupportBanner ? null : GetComponent<HordeChunkyImpact>();
        CacheVariantRenderers();

        baseContactDamage = contactDamage;
        RefreshContactDamage();
        currentHealth = MaxHealth;

        if (bakedAnimator == null)
            bakedAnimator = GetComponentInChildren<HordeBakedAnimator>(true);
    }

    private void OnEnable()
    {
        if (rb == null)
            return;

        knockbackTimer = 0f;
        wallNormal = Vector3.zero;
        climbForward = Vector3.zero;

        isClimbing = false;
        nextVehicleHitTime = 0f;

        rb.useGravity = IsFlying ? false : defaultGravity;

        Velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        // Distribute initial updates across manager ticks.
        simulationTimer = Random.Range(0f, 0.2f);

        if (HordeManager.Instance != null)
        {
            // Pooled colliders lose their ignored pairs when disabled.
            var car = HordeManager.Instance.TarotVehicle;
            if (car != null) car.IgnoreWheelSupport(capsule);
            HordeManager.Instance.RegisterEnemy(this);
        }
    }

    private void OnDisable()
    {
        TurretTargetInvalidated?.Invoke(this);

        if (HordeManager.Instance != null)
            HordeManager.Instance.UnregisterEnemy(this);

        StopHitFlash(true);
        ResetMovementState();
    }

    // Called by HordeManager only.
    internal void ManagedTick(
        float elapsed,
        float updateInterval,
        Vector3 targetPosition)
    {
        if (isDead)
            return;

        if (tornadoLandingUntil > 0f)
        {
            if (Time.time < tornadoLandingUntil) return;
            // A missed contact must never permanently disable a drone or its AI.
            EndTornadoFlight();
        }

        if (knockbackTimer > 0f)
        {
            knockbackTimer -= elapsed;
            simulationTimer = 0f;
            return;
        }

        if (InJetFlight)
        {
            FaceDirection(targetPosition - rb.position, elapsed);
            jetpack.TickFlight(elapsed, targetPosition, climbableLayers);
            if (!InJetFlight) ManagedAnimationTick(0f);
            return;
        }

        simulationTimer += elapsed;

        if (simulationTimer < updateInterval)
            return;

        float dt = simulationTimer;
        simulationTimer = 0f;

        SimulateEnemy(dt, targetPosition);
    }

    // ------------------------------------------------
    // MAIN AI SIMULATION
    // ------------------------------------------------

    private void SimulateEnemy(
        float dt,
        Vector3 targetPosition)
    {
        Vector3 toTarget = targetPosition - rb.position;

        Vector3 horizontalDirection =
            Vector3.ProjectOnPlane(toTarget, Vector3.up);

        if (IsSupportBanner)
        {
            SimulateSupportMovement(dt, horizontalDirection);
            return;
        }

        // Flying archetypes bypass ground/chase/climb and keep their own attack pattern.
        // The common HordeEnemy still owns health, pooling, and knockback.
        if (IsFlying && !IsEMP)
        {
            flyingAttack.ManagedTick(dt, targetPosition);
            return;
        }

        // The optional ranged component is deliberately ticked by this manager-owned
        // simulation, never by its own Update/FixedUpdate. EMP overrides shooting.
        if (!IsEMP && rangedAttack != null && !isClimbing)
        {
            if (jetpack != null && jetpack.TryLaunch(horizontalDirection, climbableLayers))
            {
                FaceDirection(horizontalDirection, dt);
                ManagedAnimationTick(0f);
                return;
            }
            if ((jetpack == null || !jetpack.WantsToClose) &&
                rangedAttack.ManagedTick(dt, targetPosition, horizontalDirection, climbableLayers))
                return;
        }

        float stop = EffectiveStopDistance;
        bool chasing = horizontalDirection.sqrMagnitude > stop * stop;
        Vector3 heading = horizontalDirection.normalized;
        if ((isClimbing || chasing) && TryNavigateObstacle(dt, horizontalDirection, heading, toTarget))
            return;

        ApplyGroundVelocity(dt, chasing ? heading * MoveSpeed : Vector3.zero);
    }

    // Called by HordeManager.
    // Animation updates are independent of AI update intervals.
    internal void ManagedAnimationTick(float elapsed)
    {
        if (isDead || bakedAnimator == null)
            return;

        Vector3 horizontalVelocity = Velocity;
        horizontalVelocity.y = 0f;

        HordeBakedAnimator.AnimationState state = InJetFlight
            ? HordeBakedAnimator.AnimationState.Flight :
            horizontalVelocity.sqrMagnitude > 0.04f
                ? HordeBakedAnimator.AnimationState.Move
                : HordeBakedAnimator.AnimationState.Idle;

        bakedAnimator.Play(state);
        bakedAnimator.Tick(elapsed);
    }

    // ------------------------------------------------
    // GROUND MOVEMENT
    // ------------------------------------------------

    private void ApplyGroundVelocity(float dt, Vector3 desiredVelocity)
    {
        // Prevent all enemies from occupying one position.
        desiredVelocity += CalculateSeparation() * (IsEMP ? 0.25f : 1f);

        desiredVelocity = Vector3.ClampMagnitude(
            desiredVelocity,
            MoveSpeed + separationStrength
        );

        Vector3 currentVelocity = Velocity;

        Vector3 currentHorizontal = new Vector3(
            currentVelocity.x,
            0f,
            currentVelocity.z
        );

        Vector3 nextHorizontal = Vector3.MoveTowards(
            currentHorizontal,
            desiredVelocity,
            acceleration * VariantMotionMultiplier * dt
        );

        currentVelocity.x = nextHorizontal.x;
        currentVelocity.z = nextHorizontal.z;

        // Preserve vertical physics velocity.
        Velocity = currentVelocity;

        FaceDirection(nextHorizontal, dt);
    }

    // Keep the existing Rigidbody acceleration, separation and climbing for banners.
    private void SimulateSupportMovement(float dt, Vector3 horizontalToTarget)
    {
        if (!supportBanner.isActiveAndEnabled)
        {
            if (isClimbing) ExitClimbing();
            ApplyGroundVelocity(dt, Vector3.zero);
            return;
        }

        Vector3 steering = supportBanner.GetSteering(horizontalToTarget);
        if (steering.sqrMagnitude > 0.001f)
        {
            if (TryNavigateObstacle(dt, steering, steering.normalized, steering))
                return;
        }
        else if (isClimbing)
            ExitClimbing();

        ApplyGroundVelocity(dt, steering * MoveSpeed);
    }

    // Called only while a ranged prefab is holding position. Avoids a separation
    // physics query for every stationary shooter.
    internal bool BrakeAndFaceRanged(float dt, Vector3 faceDirection)
    {
        Vector3 velocity = Velocity;
        Vector3 horizontal = new Vector3(velocity.x, 0f, velocity.z);
        horizontal = Vector3.MoveTowards(horizontal, Vector3.zero, acceleration * dt);
        velocity.x = horizontal.x;
        velocity.z = horizontal.z;
        Velocity = velocity;
        FaceDirection(faceDirection, dt);
        return horizontal.sqrMagnitude <= 0.04f;
    }

    // ------------------------------------------------
    // ENEMY SEPARATION
    // ------------------------------------------------

    private Vector3 CalculateSeparation()
    {
        Vector3 position = rb.position;
        int count = Physics.OverlapSphereNonAlloc(
            position,
            separationRadius,
            separationBuffer,
            enemyLayers,
            QueryTriggerInteraction.Ignore
        );

        Vector3 separation = Vector3.zero;

        for (int i = 0; i < count; i++)
        {
            Collider other = separationBuffer[i];

            if (ReferenceEquals(other, capsule) || other == null)
                continue;

            Rigidbody otherBody = other.attachedRigidbody;

            if (otherBody == null || otherBody == rb)
                continue;

            Vector3 away = position - otherBody.position;

            away.y = 0f;

            float distance = away.magnitude;

            if (distance < 0.001f ||
                distance >= separationRadius)
                continue;

            float strength =
                1f - distance / separationRadius;

            separation += (away / distance) * strength;
        }

        return separation * separationStrength;
    }

    // ------------------------------------------------
    // WALL DETECTION
    // ------------------------------------------------

    // Probe once per tick, including the tick where the feet clear a ledge.
    private bool TryNavigateObstacle(float dt, Vector3 direction, Vector3 heading, Vector3 toTarget)
    {
        if (direction.sqrMagnitude > 0.0001f)
            climbForward = heading;

        Bounds bounds = capsule.bounds;
        float radius = Mathf.Min(bounds.extents.x, bounds.extents.z);
        float reach = radius + Mathf.Min(wallProbeDistance, 0.45f);
        Vector3 foot = bounds.center;
        foot.y = bounds.min.y + Mathf.Min(0.08f, radius * 0.2f);

        // Keep the low step probe short. Only trees use the extra middle-ray range.
        bool hitWall = HitsWall(foot, reach, out RaycastHit hit) ||
            HitsWall(bounds.center, Mathf.Max(reach, radius + treeLookAhead), out hit);
        if (hitWall && hit.collider.TryGetComponent(out SceneryImpact scenery) && scenery.SteerEnemiesAround)
        {
            NoticeTree(hit.collider);
            hitWall = false;
        }

        if (!hitWall || hit.distance > reach)
        {
            if (isClimbing) ExitClimbing();
            if (avoidedTree != null)
            {
                if (TrySteerAroundTree(dt, bounds, radius, heading)) return true;
                ClearTreeAvoidance();
            }
            return false;
        }

        ClearTreeAvoidance();
        wallNormal = hit.normal;
        if (!isClimbing) EnterClimbing();
        SimulateClimbing(dt, toTarget);
        return true;
    }

    private void ClearTreeAvoidance()
    {
        avoidedTree = null;
        adjacentTree = null;
    }

    internal void NoticeTree(Collider tree)
    {
        if (avoidedTree == tree || adjacentTree == tree) return;
        // A second trunk blocking the chosen route means the gap may be too narrow.
        adjacentTree = avoidedTree;
        avoidedTree = tree;
        passingSide = 0f;
    }

    private bool TrySteerAroundTree(float dt, Bounds body, float radius, Vector3 heading)
    {
        // Uprooted trees gain a Rigidbody and are no longer fixed obstacles.
        if (!avoidedTree.enabled || avoidedTree.attachedRigidbody != null) return false;
        Bounds tree = avoidedTree.bounds;
        if (body.min.y >= tree.max.y || body.max.y <= tree.min.y) return false;
        bool paired = adjacentTree != null && adjacentTree.enabled && adjacentTree.attachedRigidbody == null;
        if (paired)
            tree.Encapsulate(adjacentTree.bounds);

        Vector3 inward = tree.center - body.center;
        inward.y = 0f;
        float ahead = Vector3.Dot(inward, heading);

        // Account for the rear corner as well as the front face on angled approaches.
        Vector3 right = Vector3.Cross(Vector3.up, heading);
        float halfWidth = Mathf.Abs(right.x) * tree.extents.x + Mathf.Abs(right.z) * tree.extents.z;
        float halfDepth = Mathf.Abs(heading.x) * tree.extents.x + Mathf.Abs(heading.z) * tree.extents.z;
        float clearance = halfWidth + radius + treeClearance;
        if (ahead <= -halfDepth || ahead > halfDepth + radius + treeClearance + treeLookAhead) return false;

        // Commit to one side until clear, even after the centre ray misses the trunk.
        float offset = Vector3.Dot(right, inward);
        if (Mathf.Abs(offset) >= clearance) return false;
        if (passingSide == 0f)
            passingSide = offset > 0f ? -1f : 1f;

        float lateralGap = clearance + passingSide * offset;
        float forwardRoom = Mathf.Max(0f, ahead - radius - halfDepth);

        // Back out of a pinch before turning across the front of the two trunks.
        if (paired && Mathf.Abs(offset) < halfWidth && ahead < halfDepth + radius)
        {
            if (ahead < 0f)
                return false;
            // Reverse nearly straight when wedged deep between the two faces.
            if (ahead < halfDepth) lateralGap *= 0.1f;
            forwardRoom = -clearance;
        }
        Vector3 steering = (right * (passingSide * lateralGap) + heading * forwardRoom).normalized;
        ApplyGroundVelocity(dt, steering * MoveSpeed);
        return true;
    }

    private bool HitsWall(Vector3 origin, float reach, out RaycastHit hit)
    {
        return Physics.Raycast(origin, climbForward, out hit, reach, climbableLayers,
                   QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.normal.y) <= maxWallNormalY;
    }

    // ------------------------------------------------
    // CLIMBING
    // ------------------------------------------------

    private void EnterClimbing()
    {
        isClimbing = true;

        // Disable gravity while traversing the wall.
        rb.useGravity = false;
    }

    // The manager steers only the few bots currently building or scaling a stack.
    // Keep dynamic bodies, collisions and damage active throughout.
    internal void SteerInStack(Vector3 feetTarget, Vector3 facing, float dt)
    {
        if (!InStack)
        {
            InStack = true;
            EnterClimbing();
            // Brace against the crowd. Weapon impulses restore normal mass first.
            massBeforeStack = rb.mass;
            rb.mass *= 30f;
        }
        Vector3 feet = rb.position;
        feet.y = capsule.bounds.min.y;
        Velocity = Vector3.ClampMagnitude((feetTarget - feet) / Mathf.Max(.12f, dt), ClimbSpeed);
        FaceDirection(facing, dt);
    }

    internal void LeaveStack()
    {
        if (!InStack) return;
        InStack = isClimbing = false;
        rb.mass = massBeforeStack;
        rb.useGravity = defaultGravity;
        simulationTimer = 0f;
    }

    private void SimulateClimbing(
        float dt,
        Vector3 toTarget)
    {
        // Find a direction along the wall towards the player.
        Vector3 climbDirection =
            Vector3.ProjectOnPlane(toTarget, wallNormal);

        if (climbDirection.sqrMagnitude < 0.001f)
        {
            climbDirection =
                Vector3.ProjectOnPlane(Vector3.up, wallNormal);
        }

        climbDirection.Normalize();

        // Always maintain an upward climbing tendency.
        if (climbDirection.y < minimumClimbUpDot)
        {
            Vector3 lateralDirection =
                Vector3.ProjectOnPlane(
                    climbDirection,
                    Vector3.up
                );

            climbDirection = (
                lateralDirection +
                Vector3.up * minimumClimbUpDot
            ).normalized;
        }

        // Move upwards/along the wall and stay attached.
        Vector3 desiredVelocity =
            climbDirection * ClimbSpeed -
            wallNormal * wallStickSpeed;

        Velocity = Vector3.MoveTowards(
            Velocity,
            desiredVelocity,
            climbAcceleration * VariantMotionMultiplier * dt
        );

        FaceDirection(climbDirection, dt);
    }

    private void ExitClimbing()
    {
        if (!isClimbing)
            return;

        isClimbing = false;

        rb.useGravity = IsFlying ? false : defaultGravity;

        // Carry across the lip while gravity brings the capsule onto the top.
        Velocity = climbForward * MoveSpeed + Vector3.up * Mathf.Clamp(Velocity.y, 0f, 1.5f);
    }

    // ------------------------------------------------
    // ROTATION
    // ------------------------------------------------

    private void FaceDirection(
        Vector3 direction,
        float dt)
    {
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.01f)
            return;

        Quaternion targetRotation =
            Quaternion.LookRotation(direction.normalized);

        Quaternion nextRotation = Quaternion.RotateTowards(
            rb.rotation,
            targetRotation,
            turnSpeed * VariantMotionMultiplier * dt
        );

        rb.MoveRotation(nextRotation);
    }

    // ------------------------------------------------
    // POOL SUPPORT
    // ------------------------------------------------

    private void ResetMovementState()
    {
        LeaveStack();
        isClimbing = false;
        ClearTreeAvoidance();

        wallNormal = Vector3.zero;
        climbForward = Vector3.zero;

        nextVehicleHitTime = 0f;
        knockbackTimer = 0f;
        BowlingWind = null;
        tornadoRide = default;
        tornadoLandingUntil = 0f;
        simulationTimer = 0f;
        SetSupportBuff(1f, 1f, 1f);
        if (supportBanner != null)
            supportBanner.ResetForPool();
        if (rangedAttack != null)
            rangedAttack.ResetForPool();
        if (jetpack != null)
            jetpack.Interrupt();
        if (flyingAttack != null)
            flyingAttack.ResetForPool();

        if (rb == null)
            return;

        rb.useGravity = IsFlying ? false : defaultGravity;
        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        if (bakedAnimator != null)
            bakedAnimator.ResetAnimation();
    }

    public void PrepareForPool()
    {
        IsTarotEventEnemy = false;
        if (tarotEventIndicator != null && tarotEventIndicator.transform != transform && tarotEventIndicator.transform.IsChildOf(transform))
            tarotEventIndicator.SetActive(false);
        TurretTargetInvalidated?.Invoke(this);
        StopHitFlash(true);
        ResetMovementState();
    }

    public void ResetForSpawn()
    {
        ResetForSpawn(1f, 1f, 1f);
    }

    // Called while pooled/inactive, after Awake and before OnEnable.
    public void ResetForSpawn(float healthMultiplier, float speedMultiplier, float damageMultiplier)
    {
        ResetForSpawn(healthMultiplier, speedMultiplier, damageMultiplier,
            HordeEnemyVariant.Normal, 1f, 1f);
    }

    // Variant multipliers have already been combined with run difficulty by the manager.
    internal void ResetForSpawn(float healthMultiplier, float speedMultiplier, float damageMultiplier,
        HordeEnemyVariant variant, float scaleMultiplier, float motionMultiplier, bool tarotEvent = false)
    {
        TurretTargetInvalidated?.Invoke(this);
        StopHitFlash(true);

        Variant = IsSupportBanner && variant == HordeEnemyVariant.EMP ? HordeEnemyVariant.Normal : variant;
        IsTarotEventEnemy = tarotEvent;
        if (tarotEventIndicator != null && tarotEventIndicator.transform != transform && tarotEventIndicator.transform.IsChildOf(transform))
            tarotEventIndicator.SetActive(tarotEvent);
        variantSpeedMultiplier = Mathf.Max(1f, motionMultiplier);
        transform.localScale = baseLocalScale * Mathf.Max(0.1f, scaleMultiplier);
        SetEmpVisuals(IsEMP);
        if (rb != null)
            rb.collisionDetectionMode = IsEMP ? CollisionDetectionMode.ContinuousDynamic : baseCollisionMode;

        HealthMultiplier = SanitizeMultiplier(healthMultiplier);
        spawnSpeedMultiplier = SanitizeMultiplier(speedMultiplier);
        spawnDamageMultiplier = SanitizeMultiplier(damageMultiplier);
        supportSpeedMultiplier = 1f;
        supportDamageMultiplier = 1f;
        supportDamageTakenMultiplier = 1f;
        RefreshContactDamage();
        currentHealth = MaxHealth;
        isDead = false;

        ResetMovementState();
        unchecked { SpawnGeneration++; }
        if (supportBanner != null)
            supportBanner.ResetForSpawn();
        if (rangedAttack != null)
            rangedAttack.ResetForSpawn(this);
        if (jetpack != null)
            jetpack.ResetForSpawn();
        if (flyingAttack != null)
            flyingAttack.ResetForSpawn(this);

        simulationTimer = Random.Range(0f, 0.2f);
    }


    private static float SanitizeMultiplier(float multiplier)
    {
        return float.IsNaN(multiplier) || float.IsInfinity(multiplier)
            ? 1f : Mathf.Max(0f, multiplier);
    }

    public void TakeDamage(float damage, int criticalHits)
    {
        ApplyDamage(damage, criticalHits);
    }

    public void TakeDamage(
    float damage,
    Vector3 impactPosition,
    float knockbackForce,
    int criticalHits)
    {
        if (!ApplyDamage(damage, criticalHits))
            return;

        ApplyKnockback(impactPosition, knockbackForce);
    }

    /// <summary>
    /// Applies a car impact. Returns true when this enemy accepted the impact,
    /// including enemies configured as too heavy to be run over.
    /// </summary>
    public bool ReceiveVehicleImpact(
        float damage,
        Vector3 impactPosition,
        float knockbackForce,
        Vector3 vehicleVelocity = default(Vector3),
        float impactStrength = 0f,
        bool landing = false)
    {
        if (isDead || IsEMP || Time.time < nextVehicleHitTime)
            return false;

        nextVehicleHitTime = Time.time + Mathf.Max(0.05f, vehicleHitCooldown);
        lastVehicleHitWasLanding = landing;

        // Heavy/anchored enemies still punish the vehicle, but cannot be run over.
        if (!canBeRunOver)
            return true;

        float finalDamage = Mathf.Max(0f, damage) * Mathf.Max(0f, vehicleDamageMultiplier);
        VehicleDeathVelocity = Vector3.ProjectOnPlane(vehicleVelocity, Vector3.up);
        VehicleDeathStrength = Mathf.Clamp01(impactStrength);
        try
        {
            ApplyDamage(finalDamage, 0);
        }
        finally
        {
            VehicleDeathVelocity = Vector3.zero;
            VehicleDeathStrength = 0f;
        }

        // ApplyDamage may have killed and despawned the enemy.
        if (!isDead && knockbackForce > 0f)
        {
            float finalKnockback =
                knockbackForce * Mathf.Max(0f, vehicleKnockbackMultiplier);

            ApplyKnockback(impactPosition, finalKnockback);
        }

        return true;
    }


    private bool ApplyDamage(float damage, int criticalHits, bool ignoreArmor = false)
    {
        if (isDead || damage <= 0f)
            return false;

        // Aura armor reduces actual incoming damage, including turret, car and thorns.
        if (!ignoreArmor) damage *= supportDamageTakenMultiplier;

        // Preserve the full damage value for the damage number,
        // even if it exceeds the enemy's remaining health.
        float displayedDamage = damage;

        currentHealth = Mathf.Max(0f, currentHealth - damage);

        bool lethalHit = currentHealth <= 0f;

        Vector3 numberPosition = capsule != null
            ? capsule.bounds.center + Vector3.up * (capsule.bounds.extents.y + 0.08f)
            : transform.position + Vector3.up;

        DamageNumberPool.ShowDamage(
            numberPosition,
            displayedDamage,
            MaxHealth,
            lethalHit,
            criticalHits
        );

        if (lethalHit)
        {
            Die();
            return false;
        }

        // Register surviving wounded enemies with the shared health-bar renderer.
        HordeHealthBars.NotifyDamage(this, capsule,
            Mathf.Clamp01((currentHealth + damage) / MaxHealth));

        PlayHitSound();
        PlayHitFlash();

        return true;
    }

    internal void PushFromPlayer(Vector3 position, float knockback)
    {
        if (isDead || rb == null || rb.isKinematic || knockbackTimer > 0f) return;
        float distance = Mathf.Clamp(2f + knockback * .2f, 2f, 5f);
        float duration = Mathf.Max(Time.fixedDeltaTime, knockbackDuration);
        // Cancel inward movement so a fast approach does not swallow the push.
        Vector3 away = Vector3.ProjectOnPlane(rb.position - position, Vector3.up);
        if (away.sqrMagnitude < .001f) away = -transform.forward;
        away.Normalize();
        float speed = Mathf.Max(0f, distance / duration - Vector3.Dot(rb.velocity, away));
        ApplyKnockback(position, speed);
    }

    private void ApplyKnockback(Vector3 impactPosition, float force, int transfersLeft = -1)
    {
        if (rb == null || force <= 0f)
            return;

        float resistanceMultiplier = 1f - knockbackResistancePercent;
        float finalForce = force * resistanceMultiplier;

        if (finalForce <= 0f)
            return;

        LeaveStack();

        // Keep the stat uncapped. Above 30, taper each impulse toward 90 m/s
        // to limit tunnelling. Bowling Ball passes on an already tapered impulse.
        if (transfersLeft < 0 && finalForce > 30f)
        {
            float excess = finalForce - 30f;
            finalForce = 30f + 60f * (excess / (60f + excess));
        }

        Vector3 knockbackDirection = rb.position - impactPosition;

        // Keep knockback horizontal.
        knockbackDirection.y = 0f;

        if (knockbackDirection.sqrMagnitude < 0.001f)
            knockbackDirection = -transform.forward;

        knockbackDirection.Normalize();

        rb.AddForce(
            knockbackDirection * finalForce,
            ForceMode.VelocityChange
        );

        knockbackTimer = knockbackDuration;
        if (transfersLeft < 0)
            transfersLeft = playerInventory != null ? playerInventory.BowlingTransfers : 0;
        // Only a Wind Bullets hit (or a transfer from one) arms this launch.
        BowlingWind = null;
        bowlingTransfersLeft = transfersLeft;
        if (transfersLeft > 0) bowlingImpulse = knockbackDirection * finalForce;
        ClearTreeAvoidance();
        if (rangedAttack != null)
            rangedAttack.CancelForKnockback();
        if (jetpack != null)
            jetpack.Interrupt();
        if (flyingAttack != null)
            flyingAttack.CancelForKnockback();
    }

    internal WindBulletImpact BowlingWind { private get; set; }
    private int bowlingTransfersLeft;
    private Vector3 bowlingImpulse;

    // Called on the shared horde tick, before steering, climbing or shooting.
    internal bool TickTornado(DesertTornado storm, Vector3 position, float dt)
    {
        if (isDead || tornadoLandingUntil > 0f) return false;
        var phase = storm.Sample(ref tornadoRide, position, dt, out var velocity, out bool tick);
        if (phase == DesertTornado.Phase.Outside || rb.isKinematic) return false;
        if (tick) TakeDamage(storm.EnemyDamage, 0);
        if (isDead) return true;

        LeaveStack();
        if (isClimbing) ExitClimbing();
        if (jetpack != null) jetpack.Interrupt();
        if (knockbackTimer <= 0f)
        {
            ClearTreeAvoidance();
            if (rangedAttack != null) rangedAttack.CancelForKnockback();
            if (flyingAttack != null) flyingAttack.CancelForKnockback();
        }
        bowlingTransfersLeft = 0;
        knockbackTimer = dt;
        simulationTimer = 0f;
        Velocity = velocity;
        if (phase == DesertTornado.Phase.Flung)
        {
            rb.useGravity = true;
            tornadoLandingFraction = storm.LandingFraction;
            tornadoLandingUntil = Time.time + 8f;
        }
        return true;
    }

    private void EndTornadoFlight()
    {
        tornadoLandingUntil = 0f;
        rb.useGravity = !IsFlying && defaultGravity;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (tornadoLandingUntil > 0f && !isDead && HordeManager.Instance != null &&
            HordeManager.Instance.IsGroundLayer(collision.collider.gameObject.layer))
        {
            for (int i = 0; i < collision.contactCount; i++)
            {
                if (collision.GetContact(i).normal.y < .5f) continue;
                // Keep the flight state through a lethal impact so its XP is grounded too.
                ApplyDamage(MaxHealth * tornadoLandingFraction, 0, ignoreArmor: true);
                if (!isDead) EndTornadoFlight();
                return;
            }
        }

        if (bowlingTransfersLeft <= 0 || knockbackTimer <= 0f || isDead || !isActiveAndEnabled) return;
        var target = collision.collider.GetComponentInParent<HordeEnemy>();
        if (target == null || target == this || target.IsDead || !target.isActiveAndEnabled ||
            target.rb == null || target.rb.isKinematic || target.knockbackTimer > 0f) return;

        // Only pass the impulse forward, once per launch. The next enemy applies its own resistance.
        if (Vector3.Dot(target.rb.position - rb.position, bowlingImpulse) <= 0f) return;
        int remaining = bowlingTransfersLeft - 1;
        bowlingTransfersLeft = 0;
        target.ApplyKnockback(target.rb.position - bowlingImpulse.normalized, bowlingImpulse.magnitude, remaining);
        if (BowlingWind != null && target.knockbackTimer > 0f)
            BowlingWind.PassTo(target);
    }

    private void PlayHitSound()
    {
        if (hitSound == null)
            return;

        AudioClip soundToPlay = hitSound;

        if (altHitSound != null)
        {
            int r = Random.Range(0, 100);

            if (r < 50)
            {
                soundToPlay = altHitSound;
            }
        }

        AudioManager.Play3D(
            soundToPlay,
            transform.position,
            hitSoundVolume,
            1,
            1,
            50, 192
        );
    }


    private void PlayHitFlash()
    {
        if (hitFlashMaterial == null || hitFlashDuration <= 0f ||
            (IsEMP && !flashEMPEnemies) || !isActiveAndEnabled ||
            variantRenderers.Count == 0)
            return;

        // Consecutive hits extend the current flash without swapping again.
        hitFlashEndsAt = Time.time + hitFlashDuration;
        if (hitFlashRoutine != null)
            return;

        foreach (VariantRendererState state in variantRenderers)
        {
            if (state.renderer != null && state.flashMaterials != null)
                state.renderer.sharedMaterials = state.flashMaterials;
        }

        hitFlashRoutine = StartCoroutine(HitFlashRoutine());
    }

    private IEnumerator HitFlashRoutine()
    {
        // No new WaitForSeconds allocation or coroutine restart on repeated hits.
        while (Time.time < hitFlashEndsAt)
            yield return null;

        RestoreOriginalMaterials();
        hitFlashRoutine = null;
    }

    private void RestoreOriginalMaterials()
    {
        foreach (VariantRendererState state in variantRenderers)
        {
            if (state.renderer == null)
                continue;

            state.renderer.sharedMaterials = empVisualApplied && state.empMaterials != null
                ? state.empMaterials : state.normalMaterials;
        }
    }

    private void StopHitFlash(bool restoreMaterials)
    {
        if (hitFlashRoutine == null)
            return;

        StopCoroutine(hitFlashRoutine);
        hitFlashRoutine = null;
        hitFlashEndsAt = 0f;

        if (restoreMaterials)
            RestoreOriginalMaterials();
    }

    // All visual states share a single cache, including inactive baked frames.
    // Arrays are allocated once per pooled enemy, never on damage.
    private void CacheVariantRenderers()
    {
        if (!CanBeEMP && hitFlashMaterial == null)
            return;

        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (tarotEventIndicator != null && renderer.transform.IsChildOf(tarotEventIndicator.transform)) continue;
            // Runtime aura geometry must retain its own emissive shader.
            if (renderer.GetComponent<HordeSupportAuraVisual>() != null) continue;
            // Do not flash a ranged telegraph material with the enemy's body.
            if (rangedAttack != null && rangedAttack.IsChargeVisual(renderer.transform))
                continue;
            if (flyingAttack != null && flyingAttack.IsWarningVisual(renderer.transform))
                continue;
            if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer))
                continue;

            Material[] normal = renderer.sharedMaterials;
            if (normal.Length == 0)
                continue;

            Material[] blue = CanBeEMP ? new Material[normal.Length] : null;
            Material[] white = hitFlashMaterial != null ? new Material[normal.Length] : null;

            for (int i = 0; i < normal.Length; i++)
            {
                if (blue != null) blue[i] = empBlueMaterial;
                if (white != null) white[i] = hitFlashMaterial;
            }

            variantRenderers.Add(new VariantRendererState
            {
                renderer = renderer,
                normalMaterials = normal,
                empMaterials = blue,
                flashMaterials = white
            });
        }
    }

    private void SetEmpVisuals(bool useEmpMaterials)
    {
        if (empVisualApplied == useEmpMaterials)
            return;

        empVisualApplied = useEmpMaterials;
        if (hitFlashRoutine == null)
            RestoreOriginalMaterials();
    }

    // Called by CarController before any normal run-over or contact damage.
    // No XP, kill credit or crate for a successful suicide attack.
    internal bool DetonateEMP(CarController car, Vector3 impactPoint)
    {
        if (!IsEMP || isDead || !isActiveAndEnabled || car == null) return false;
        isDead = true; // Guard duplicate collision callbacks BEFORE invoking other systems.
        currentHealth = 0f;
        StopHitFlash(true);
        HordeManager manager = HordeManager.Instance;
        if (manager != null) manager.PlayEMPImpact(impactPoint);
        car.TakeEMPBatteryHit();
        if (manager != null) manager.DespawnEnemy(this);
        else Destroy(gameObject);
        return true;
    }


    private void Die()
    {
        if (isDead)
            return;

        isDead = true;
        Vector3 deathPosition = transform.position;
        if (HordeManager.Instance != null) HordeManager.Instance.RecordTarotLethalKill();
        KilledAtPosition?.Invoke(this, deathPosition);
        TurretTargetInvalidated?.Invoke(this);

        StopHitFlash(true);

        if (playerInventory != null)
            playerInventory.ReportKill(gameObject);

        HordeManager manager = HordeManager.Instance;

        if (IsEMP && manager != null)
        {
            // EMP-specific explosion particles and sound.
            manager.PlayEMPImpact(deathPosition, killed: true);
        }
        else
        {
            // Regular pooled death particles.
            if (deathParticlePool != null)
            {
                float particleScale = IsElite
                    ? 2f
                    : 1f;

                deathParticlePool.Play(
                    deathPosition,
                    Quaternion.identity,
                    particleScale
                );
            }

            // Regular death sound.
            if (deathSound != null)
            {
                if (manager != null) manager.QueueDeathSound(deathSound, deathPosition, deathSoundVolume);
                else AudioManager.Play3D(deathSound, deathPosition, deathSoundVolume, 1, 1, 50, 100);
            }
        }

        DropXP(deathPosition, manager);

        if (manager != null)
        {
            if (IsElite) manager.TryDropEliteLoot(deathPosition);
            manager.DespawnEnemy(this);
        }
        else
        {
            Destroy(gameObject);
        }
    }


    private void DropXP(Vector3 position, HordeManager manager)
    {
        if (xpBlobPool == null) return;

        // Use the surface below an aerial kill, even when another attack dealt the final hit.
        if (IsFlying || InJetFlight || tornadoRide.entered > 0f || tornadoLandingUntil > 0f)
        {
            int mask = IsFlying ? flyingAttack.XPGroundLayers.value :
                manager != null ? manager.GroundLayers.value : 1;
            mask &= ~(1 << 7); // Ignore other enemies in the funnel.
            if (Physics.Raycast(position + Vector3.up * 2f, Vector3.down, out RaycastHit ground,
                150f, mask, QueryTriggerInteraction.Ignore))
                position = ground.point + Vector3.up * .25f;
        }
        xpBlobPool.Spawn(position, xpDropValue);
    }

    public void ReceiveThornsDamage(float damage)
    {
        if (damage <= 0f || IsDead)
            return;

        TakeDamage(damage, 0);
    }
}
