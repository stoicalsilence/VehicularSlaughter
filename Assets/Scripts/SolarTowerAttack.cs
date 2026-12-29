using System.Collections.Generic;
using UnityEngine;

/// <summary>One stationary enemy: deliberate tracking, telegraph, sustained sweep, recovery.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(DestructibleEnemyStructure))]
public sealed class SolarTowerAttack : MonoBehaviour
{
    private enum Phase { Acquire, Charge, Fire, Recover }
    [Header("Model (positive local Z is forward)")]
    [SerializeField] private Transform yawPivot;
    [SerializeField] private Transform pitchPivot;
    [SerializeField] private Transform beamOrigin;
    [SerializeField] private Renderer emissiveCore;
    [Header("Attack")]
    [SerializeField, Min(5f)] private float laserRange = 250f;
    [SerializeField, Min(.1f)] private float laserRadius = .8f;
    [Tooltip("Rotation speed while searching for the target and during recovery (degrees/sec).")]
    [SerializeField, Min(0f)] private float acquisitionDegreesPerSecond = 45f;
    [Tooltip("Rotation speed after acquisition, while the warning beam charges (degrees/sec). Zero locks the aim during charging.")]
    [SerializeField, Min(0f)] private float chargingDegreesPerSecond = 12f;
    [Tooltip("Rotation speed during the damaging beam (degrees/sec).")]
    [SerializeField, Min(0f)] private float firingDegreesPerSecond = 12f;
    [Tooltip("World-space pursuit speed in metres/sec. With adaptive pursuit enabled this is the minimum speed; otherwise it is the fixed speed (zero holds the aim point).")]
    [SerializeField, Min(0f)] private float pursuitMetersPerSecond = 2.5f;
    [Tooltip("During charge and fire, adapt the pursuit speed and angular allowance to the actual movement of the current target. Off restores v1.9 tracking.")]
    [SerializeField] private bool adaptivePursuit = true;
    [Tooltip("Fraction of actual horizontal on-foot speed the aim point can pursue, subject to the minimum and maximum pursuit speeds.")]
    [SerializeField, Range(0f, .99f)] private float onFootPursuitFraction = .65f;
    [Tooltip("Fraction of actual horizontal occupied-car speed the aim point can pursue. Higher values make driving less effective at escaping.")]
    [SerializeField, Range(0f, .99f)] private float vehiclePursuitFraction = .85f;
    [Tooltip("Upper limit of adaptive pursuit in metres/sec. Never lower than the base pursuit speed.")]
    [SerializeField, Min(0f)] private float maximumAdaptivePursuitSpeed = 35f;
    [Tooltip("Maximum multiplier of the original charging/firing angular speeds when adaptive pursuit speeds up. Zero angular speed still locks the pivots.")]
    [SerializeField, Min(1f)] private float maximumAdaptiveTurnMultiplier = 12f;
    [SerializeField, Range(0f, 89f)] private float maximumDownPitch = 85f;
    [SerializeField, Range(0f, 89f)] private float maximumUpPitch = 25f;
    [SerializeField, Min(.1f)] private float chargeSeconds = 1.8f;
    [SerializeField, Min(.1f)] private float fireSeconds = 6f;
    [SerializeField, Min(.1f)] private float cooldownSeconds = 4f;
    [SerializeField, Min(.1f)] private float initialGraceSeconds = 2f;
    [Header("Damage (nominal HP / sec)")]
    [SerializeField, Min(0f)] private float playerDamagePerSecond = 18f;
    [Tooltip("Player and occupied vehicle damage rises from 1x to this value by the end of the countdown. Difficulty and Last Stand apply separately.")]
    [SerializeField, Min(1f)] private float endPlayerDamageMultiplier = 6f;
    [SerializeField, Min(0f)] private float hordeDamagePerSecond = 180f;
    [SerializeField, Min(.1f)] private float damageInterval = .25f;
    [Tooltip("PlayerHealth's own cooldown still applies to each damage pulse.")]
    [SerializeField, Min(.1f)] private float playerDamageInterval = .5f;
    [SerializeField] private bool damageUnoccupiedVehicle;
    [Tooltip("Living horde enemies stop the beam and take its damage. When off, retain the original piercing behavior.")]
    [SerializeField] private bool hordeEnemiesBlockBeam = true;
    [Tooltip("Solid world geometry (terrain, walls, buildings). Player and car bodies stop the beam too. Horde blocking is controlled separately.")]
    [SerializeField] private LayerMask blockerLayers = ~0;
    [Tooltip("Include player, vehicle and ordinary enemy colliders. Exclude decorative effects.")]
    [SerializeField] private LayerMask damageLayers = (1 << 6) | (1 << 7) | (1 << 8);
    [Header("Impact VFX")]
    [SerializeField, Range(0f, 3f)] private float impactIntensity = 1f;
    [Tooltip("Visual-only multiplier when the beam actually contacts the player on foot. 1 = original effect; 0 = no impact FX and a faint warning beam. Car and scenery contacts are unchanged.")]
    [SerializeField, Range(0f, 1f)] private float onFootImpactIntensityMultiplier = .12f;
    [SerializeField] private bool impactSmoke = true;
    [SerializeField] private bool impactLight = true;
    [Header("Terrain Scorch Marks")]
    [SerializeField] private bool leaveScorchMarks = true;
    [Tooltip("Assign TarotSolarScorch.shader directly; can live anywhere in Assets.")]
    [SerializeField] private Shader scorchShader;
    [SerializeField, Range(.25f, 4f)] private float scorchRadius = 1.25f;
    [SerializeField, Range(.1f, 1f)] private float scorchOpacity = .82f;
    [SerializeField, Min(.1f)] private float scorchSpacing = .9f;
    [SerializeField, Min(.02f)] private float scorchInterval = .06f;
    [SerializeField, Min(1f)] private float scorchLifetime = 45f;
    [SerializeField, Min(0f)] private float scorchFadeSeconds = 8f;
    [SerializeField, Range(8, 256)] private int maximumScorchMarks = 128;
    [Header("Optional audio")]
    [SerializeField] private AudioClip chargeSound;
    [SerializeField] private AudioClip beamLoop;
    [SerializeField] private AudioClip cooldownSound;
    [SerializeField, Range(0f, 1f)] private float soundVolume = .65f;
    [SerializeField, Min(1f)] private float soundDistance = 150f;

    [Header("Terrain Impact Audio")]
    [Tooltip("Optional seamless loop played at the actual terrain contact, not at the emitter.")]
    [SerializeField] private AudioClip terrainImpactLoop;
    [SerializeField, Range(0f, 1f)] private float terrainImpactVolume = .8f;
    [SerializeField, Min(.1f)] private float terrainImpactMinDistance = 5f;
    [SerializeField, Min(1f)] private float terrainImpactMaxDistance = 85f;
    [SerializeField, Min(.01f)] private float terrainImpactFadeSeconds = .12f;

    private DestructibleEnemyStructure owner;
    private SolarLaserVisual visuals;
    private SolarScorchMarks scorchMarks;
    private float nextScorchTime;
    private bool warnedScorchShader;
    private HordeManager horde;
    private PlayerHealth player;
    private PlayerVehicleInteractor interactor;
    private CarController persistentCar;
    private CharacterController playerCollider;
    private AudioSource sound;
    private AudioSource terrainImpactSource;
    private bool ready, audioPaused;
    private Phase phase;
    private float phaseTime, grace, hordeTimer, sampleTimer, nextPlayerPulse, nextParkedPulse, yaw, pitch;
    private Quaternion yawRest, pitchRest;
    private Vector3 pursuitPoint;
    private readonly RaycastHit[] rayBuffer = new RaycastHit[64];
    private readonly Collider[] overlapBuffer = new Collider[128];
    private readonly Dictionary<HordeEnemy, uint> enemyHits = new Dictionary<HordeEnemy, uint>(128);
    public float Range => Mathf.Max(5f, laserRange);
    public bool IsConfigured => yawPivot != null && pitchPivot != null && beamOrigin != null &&
        yawPivot != transform && yawPivot.IsChildOf(transform) && pitchPivot != yawPivot && pitchPivot.IsChildOf(yawPivot) &&
        beamOrigin != pitchPivot && beamOrigin.IsChildOf(pitchPivot);

    public ParticleSystem ps1, ps2;
    public AudioClip placeSound;

    private void Start()
    {
        Invoke(nameof(PlayPlaceParticlesAndSound), 1);
    }

    public void PlayPlaceParticlesAndSound()
    {
        ps1.Play();
        ps2.Play();
        AudioManager.Play3D(placeSound, transform.position, 1, 1, 1, 80);
    }

    public void Initialize(HordeManager manager, PlayerHealth target)
    {
        if (ready) return;
        if (!IsConfigured || target == null) throw new System.InvalidOperationException("Solar tower needs yaw/pitch pivots, beam origin and player health.");
        owner = GetComponent<DestructibleEnemyStructure>();
        horde = manager; player = target;
        interactor = player.GetComponent<PlayerVehicleInteractor>();
        playerCollider = player.GetComponent<CharacterController>();
        persistentCar = horde != null ? horde.TarotVehicle : null;
        yawRest = yawPivot.localRotation; pitchRest = pitchPivot.localRotation;
        visuals = gameObject.AddComponent<SolarLaserVisual>();
        visuals.Initialize(beamOrigin, emissiveCore, impactIntensity, impactSmoke, impactLight);
        sound = beamOrigin.gameObject.AddComponent<AudioSource>();
        sound.playOnAwake = false; sound.spatialBlend = 1f; sound.volume = soundVolume;
        sound.minDistance = 8f; sound.maxDistance = Mathf.Max(9f, soundDistance);
        sound.rolloffMode = AudioRolloffMode.Linear;
        phase = Phase.Acquire; grace = Mathf.Max(0f, initialGraceSeconds);
        ready = true;
    }
    private CarController OccupiedCar => interactor != null && interactor.IsInVehicle ? interactor.currentCarController : null;
    private Vector3 TargetPosition()
    {
        CarController car = OccupiedCar;
        if (car != null && !car.IsVehicleWrecked) return car.transform.position + Vector3.up * .8f;
        if (playerCollider != null && playerCollider.enabled) return playerCollider.bounds.center;
        return player.transform.position + Vector3.up * .9f;
    }
    private void Update()
    {
        if (!ready || owner == null || !owner.IsTargetable) return;
        float dt = Time.deltaTime;
        if (dt <= 0f)
        {
            if (!audioPaused)
            {
                if (sound != null) sound.Pause();
                if (terrainImpactSource != null) terrainImpactSource.Pause();
                audioPaused = true;
            }
            return;
        }
        if (audioPaused)
        {
            if (sound != null) sound.UnPause();
            if (terrainImpactSource != null) terrainImpactSource.UnPause();
            audioPaused = false;
        }
        if (horde == null || !horde.IsRunning || player == null || player.CurrentHealth <= 0f)
        { StopAttack(); return; }
        Vector3 target = TargetPosition();
        bool inRange = (target - beamOrigin.position).sqrMagnitude <= Range * Range;
        grace = Mathf.Max(0f, grace - dt);
        phaseTime += dt;
        float trackingSpeed = phase == Phase.Fire ? firingDegreesPerSecond :
            phase == Phase.Charge ? chargingDegreesPerSecond : acquisitionDegreesPerSecond;
        // The pursuit point follows the live target at a limited WORLD speed.
        // Unlike a fixed angular limit, it cannot chase faster just because the
        // target is far away. Preserve its lag across Charge -> Fire and hits.
        if (phase == Phase.Acquire || phase == Phase.Recover)
        {
            pursuitPoint = target;
            if (inRange) Track(target, dt, Mathf.Max(0f, trackingSpeed));
        }
        else if (inRange)
        {
            float basePursuitSpeed = Mathf.Max(0f, pursuitMetersPerSecond);
            float pursuitSpeed = GetPursuitSpeed(basePursuitSpeed);
            pursuitPoint = Vector3.MoveTowards(pursuitPoint, target, pursuitSpeed * dt);

            // Avoid the old fixed 5 degrees/sec becoming the bottleneck when
            // chasing a fast car. Keep the original angular speeds at baseline,
            // and preserve zero as an explicit pivot lock.
            float turnMultiplier = adaptivePursuit
                ? Mathf.Clamp(pursuitSpeed / Mathf.Max(1f, basePursuitSpeed),
                    1f, Mathf.Max(1f, maximumAdaptiveTurnMultiplier))
                : 1f;
            Track(pursuitPoint, dt, Mathf.Max(0f, trackingSpeed) * turnMultiplier);
        }

        if (phase == Phase.Acquire)
        {
            visuals.Idle();
            Vector3 direction = target - beamOrigin.position;
            if (inRange && grace <= 0f && direction.sqrMagnitude > .01f && Vector3.Angle(beamOrigin.forward, direction) <= 8f &&
                !Blocked(beamOrigin.position, target)) Begin(Phase.Charge);
            return;
        }
        if (phase == Phase.Recover)
        {
            visuals.Cooldown(1f - Mathf.Clamp01(phaseTime / Mathf.Max(.1f, cooldownSeconds)));
            if (phaseTime >= cooldownSeconds) Begin(Phase.Acquire);
            return;
        }
        Vector3 start = beamOrigin.position;
        Vector3 directionBeam = beamOrigin.forward;
        RaycastHit obstruction;
        bool blocked = FindBeamEnd(start, directionBeam, Range, out obstruction);
        Vector3 end = blocked ? obstruction.point : start + directionBeam * Range;
        Collider endpointActor = blocked && IsActor(obstruction.collider) ? obstruction.collider : null;
        // Use the actual beam endpoint, not the intended target: scenery and
        // vehicle impacts retain the full effect even when the player is on foot.
        bool hitsOnFootPlayer = endpointActor != null &&
            (interactor == null || !interactor.IsInVehicle) &&
            endpointActor.GetComponentInParent<CarController>() == null &&
            endpointActor.GetComponentInParent<PlayerHealth>() == player;
        float contactVisualScale = hitsOnFootPlayer ? Mathf.Clamp01(onFootImpactIntensityMultiplier) : 1f;
        if (phase == Phase.Charge)
        {
            if (!inRange) { Begin(Phase.Recover); return; }
            visuals.Charge(start, end, Mathf.Clamp01(phaseTime / Mathf.Max(.1f, chargeSeconds)), dt, contactVisualScale);
            if (phaseTime >= chargeSeconds) Begin(Phase.Fire);
            return;
        }
        // Firing pursues the limited-speed aim point. Cover and actors still stop the beam.
        visuals.Fire(start, end, laserRadius, blocked, blocked ? obstruction.normal : Vector3.up, dt, contactVisualScale);
        bool terrainContact = blocked && obstruction.collider is TerrainCollider;
        UpdateTerrainImpactAudio(terrainContact, end, dt);
        if (blocked && obstruction.collider is TerrainCollider terrainCollider)
            TryScorch(terrainCollider, obstruction.point);
        hordeTimer += dt; sampleTimer += dt;
        float hordeStep = Mathf.Max(.1f, damageInterval), playerStep = Mathf.Max(.1f, playerDamageInterval);
        bool hitHorde = hordeTimer >= hordeStep;
        // Sample player contact at 20 Hz, not just at a damage deadline. Fast vehicles
        // otherwise pass through the narrow beam entirely between 0.5-second pulses.
        if (hitHorde || sampleTimer >= .05f)
        {
            if (hitHorde) hordeTimer %= hordeStep;
            sampleTimer = 0f;
            bool playerDue = phaseTime >= nextPlayerPulse;
            bool parkedDue = damageUnoccupiedVehicle && phaseTime >= nextParkedPulse;
            if (hitHorde || playerDue || parkedDue)
            {
                float threat = horde.EnemyDamageMultiplier;
                float basePulse = playerDamagePerSecond * playerStep;
                DamageBeam(start, end, endpointActor, hitHorde ? hordeDamagePerSecond * hordeStep * threat : 0f,
                    playerDue ? basePulse : 0f, parkedDue ? basePulse * threat : 0f);
            }
        }
        if (!owner.IsTargetable) return;
        if (phaseTime >= fireSeconds) Begin(Phase.Recover);
    }
    private float GetPursuitSpeed(float baseSpeed)
    {
        if (!adaptivePursuit) return baseSpeed;

        // Read actual physical movement, not the configured maximum speed,
        // drivetrain RPM or displacement between frames (teleports/seat changes).
        CarController car = OccupiedCar;
        bool driving = car != null && !car.IsVehicleWrecked;
        float targetSpeed = 0f;
        if (driving)
        {
            // Existing speedometer API returns horizontal chassis speed in km/h.
            targetSpeed = car.ActualSpeedKmh / 3.6f;
        }
        else if (playerCollider != null && playerCollider.enabled)
        {
            Vector3 velocity = playerCollider.velocity;
            velocity.y = 0f;
            targetSpeed = velocity.magnitude;
        }
        if (float.IsNaN(targetSpeed) || float.IsInfinity(targetSpeed)) targetSpeed = 0f;

        float fraction = Mathf.Clamp(driving ? vehiclePursuitFraction : onFootPursuitFraction,
            0f, .99f);
        return Mathf.Clamp(Mathf.Max(0f, targetSpeed) * fraction,
            baseSpeed, Mathf.Max(baseSpeed, maximumAdaptivePursuitSpeed));
    }

    private void Track(Vector3 target, float dt, float speed)
    {
        Vector3 local = Quaternion.Inverse(yawPivot.parent.rotation * yawRest) * (target - yawPivot.position);
        if (local.x * local.x + local.z * local.z > .001f)
            yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, speed * dt);
        yawPivot.localRotation = yawRest * Quaternion.Euler(0f, yaw, 0f);
        Vector3 vertical = Quaternion.Inverse(pitchPivot.parent.rotation * pitchRest) * (target - pitchPivot.position);
        float angle = Mathf.Atan2(-vertical.y, Mathf.Sqrt(vertical.x * vertical.x + vertical.z * vertical.z)) * Mathf.Rad2Deg;
        pitch = Mathf.MoveTowards(pitch, Mathf.Clamp(angle, -maximumUpPitch, maximumDownPitch), speed * dt);
        pitchPivot.localRotation = pitchRest * Quaternion.Euler(pitch, 0f, 0f);
    }
    private void Begin(Phase next)
    {
        phase = next; phaseTime = 0f; hordeTimer = sampleTimer = nextPlayerPulse = nextParkedPulse = 0f;
        if (sound != null)
        {
            sound.Stop(); sound.loop = next == Phase.Fire;
            sound.clip = next == Phase.Charge ? chargeSound : next == Phase.Fire ? beamLoop : next == Phase.Recover ? cooldownSound : null;
            if (sound.clip != null) sound.Play();
        }
        if (next != Phase.Fire) StopTerrainImpactAudio();
        if (next == Phase.Recover || next == Phase.Acquire) visuals.Idle();
    }
    private bool IsTransparent(Collider col)
    {
        if (col == null || col.transform.IsChildOf(transform)) return true;
        // The tower can start charging through a damageable target. FindBeamEnd
        // still stops the actual beam at its first contact.
        if (col.GetComponentInParent<HordeEnemy>() != null || col.GetComponentInParent<CarController>() != null ||
            col.GetComponentInParent<PlayerHealth>() != null) return true;
        var structure = col.GetComponentInParent<DestructibleEnemyStructure>();
        return structure && structure.IsTargetable;
    }
    private bool IsActor(Collider col)
    {
        if (col == null || col.transform.IsChildOf(transform)) return false;
        HordeEnemy enemy = col.GetComponentInParent<HordeEnemy>();
        if (enemy != null) return hordeEnemiesBlockBeam && !enemy.IsDead && enemy.isActiveAndEnabled;
        var structure = col.GetComponentInParent<DestructibleEnemyStructure>();
        if (structure != null) return structure != owner && structure.IsTargetable;
        if (col.GetComponentInParent<CarController>() != null) return true;
        return col.GetComponentInParent<PlayerHealth>() == player;
    }
    private bool FindBlocker(Vector3 origin, Vector3 direction, float length, out RaycastHit nearest, bool includeActors = false)
    {
        nearest = default(RaycastHit);
        if (length <= .001f) return false;
        int mask = blockerLayers.value | (includeActors ? damageLayers.value : 0);
        int count = Physics.RaycastNonAlloc(origin, direction, rayBuffer, length, mask, QueryTriggerInteraction.Ignore);
        RaycastHit[] hits = rayBuffer;
        if (count == rayBuffer.Length) { hits = Physics.RaycastAll(origin, direction, length, mask, QueryTriggerInteraction.Ignore); count = hits.Length; }
        float distance = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || hits[i].distance >= distance) continue;
            bool actor = includeActors && IsActor(col);
            if (!actor && ((blockerLayers.value & (1 << col.gameObject.layer)) == 0 || IsTransparent(col))) continue;
            distance = hits[i].distance; nearest = hits[i];
        }
        return distance < float.PositiveInfinity;
    }
    private bool FindBeamEnd(Vector3 origin, Vector3 direction, float length, out RaycastHit nearest)
    {
        bool found = FindBlocker(origin, direction, length, out nearest, true);
        // The center ray gives the exact surface point for a direct impact.
        // If it misses an actor, the physical beam radius can still graze one.
        // Retain a direct surface hit for the same actor; a nearer grazing
        // hit on a different actor may intercept the beam instead.
        Collider directActor = found && IsActor(nearest.collider) ? nearest.collider : null;
        float limit = found ? nearest.distance : length;
        if (limit <= .001f) return found;
        int count = Physics.SphereCastNonAlloc(origin, Mathf.Max(.1f, laserRadius), direction,
            rayBuffer, limit, damageLayers, QueryTriggerInteraction.Ignore);
        RaycastHit[] hits = rayBuffer;
        if (count == rayBuffer.Length)
        {
            hits = Physics.SphereCastAll(origin, Mathf.Max(.1f, laserRadius), direction,
                limit, damageLayers, QueryTriggerInteraction.Ignore);
            count = hits.Length;
        }
        // Blocked uses rayBuffer too. First select the best grazing hit without
        // reusing that buffer; validate its copied contact only afterwards.
        RaycastHit grazing = default(RaycastHit);
        float best = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.distance <= .001f || !IsActor(hit.collider) || SameActor(hit.collider, directActor)) continue;
            float projected = Vector3.Dot(hit.point - origin, direction);
            if (projected <= 0f || projected >= limit || projected >= best) continue;
            best = projected;
            grazing = hit;
        }
        if (best < float.PositiveInfinity)
        {
            // Validate the redirected visual beam against cover AND other actors.
            Vector3 delta = grazing.point - origin;
            float distance = delta.magnitude;
            if (distance > .025f && FindBlocker(origin, delta / distance, distance - .025f, out RaycastHit earlier, true))
            {
                // A direct hit along this line is the actual first surface.
                // Do not redirect through a wall to an off-axis actor.
                if (IsActor(earlier.collider)) { nearest = earlier; return true; }
            }
            else { nearest = grazing; return true; }
        }
        return found;
    }
    private static bool SameActor(Collider a, Collider b)
    {
        if (a == null || b == null) return false;
        HordeEnemy enemy = a.GetComponentInParent<HordeEnemy>();
        if (enemy != null) return b.GetComponentInParent<HordeEnemy>() == enemy;
        var structure = a.GetComponentInParent<DestructibleEnemyStructure>();
        if (structure != null) return b.GetComponentInParent<DestructibleEnemyStructure>() == structure;
        CarController car = a.GetComponentInParent<CarController>();
        if (car != null) return b.GetComponentInParent<CarController>() == car;
        PlayerHealth health = a.GetComponentInParent<PlayerHealth>();
        return health != null && b.GetComponentInParent<PlayerHealth>() == health;
    }
    private bool Blocked(Vector3 from, Vector3 to)
    {
        Vector3 delta = to - from; float length = delta.magnitude;
        RaycastHit hit;
        return length > .04f && FindBlocker(from, delta / length, length - .025f, out hit);
    }
    private bool VisibleInBeam(Collider col, Vector3 start, Vector3 end)
    {
        // Check the collider surface nearest the beam axis, not its potentially tall root pivot.
        Vector3 delta = end - start;
        float t = Mathf.Clamp01(Vector3.Dot(col.bounds.center - start, delta) / Mathf.Max(.0001f, delta.sqrMagnitude));
        Vector3 axis = start + delta * t;
        Vector3 point = col.ClosestPoint(axis);
        // Stop the capsule's end-cap from damaging targets behind the clipped beam.
        if (Vector3.Dot(point - end, delta) > .001f || Vector3.Dot(point - start, delta) < -.001f) return false;
        return !Blocked(start, point);
    }
    private void DamageBeam(Vector3 start, Vector3 end, Collider endpointActor, float enemyDamage, float basePlayerDamage, float parkedDamage)
    {
        if ((end - start).sqrMagnitude < .01f) return;
        if (hordeEnemiesBlockBeam)
        {
            HordeEnemy endpointEnemy = endpointActor != null ? endpointActor.GetComponentInParent<HordeEnemy>() : null;
            if (endpointEnemy != null)
            {
                if (enemyDamage > 0f && !endpointEnemy.IsDead && endpointEnemy.isActiveAndEnabled)
                    endpointEnemy.TakeDamage(enemyDamage, 0);
                return; // No actor behind this enemy can receive the same pulse.
            }
        }
        enemyHits.Clear();
        CarController occupied = OccupiedCar;
        // Damage and visuals now agree: only the actor stopping the beam can
        // receive the player/car pulse. Don't lose a hit to end-cap rounding.
        CarController hitCar = endpointActor != null ? endpointActor.GetComponentInParent<CarController>() : null;
        bool actorContact = endpointActor != null;
        bool hitPlayer = basePlayerDamage > 0f && actorContact &&
            (occupied != null ? hitCar == occupied : hitCar == null && endpointActor.GetComponentInParent<PlayerHealth>() == player);
        bool hitParked = parkedDamage > 0f && actorContact && hitCar != null && hitCar == persistentCar && hitCar != occupied;
        // Legacy piercing mode only. In blocking mode the endpoint is the
        // sole recipient; no overlap query or damage through a shield is needed.
        if (!hordeEnemiesBlockBeam && enemyDamage > 0f)
        {
            int count = Physics.OverlapCapsuleNonAlloc(start, end, Mathf.Max(.1f, laserRadius), overlapBuffer, damageLayers, QueryTriggerInteraction.Ignore);
            Collider[] hits = overlapBuffer;
            if (count == overlapBuffer.Length) { hits = Physics.OverlapCapsule(start, end, Mathf.Max(.1f, laserRadius), damageLayers, QueryTriggerInteraction.Ignore); count = hits.Length; }
            for (int i = 0; i < count; i++)
            {
                Collider col = hits[i];
                if (col == null || col.transform.IsChildOf(transform)) continue;
                var enemy = col.GetComponentInParent<HordeEnemy>();
                if (enemy != null && !enemy.IsDead && enemy.isActiveAndEnabled && !enemyHits.ContainsKey(enemy) && VisibleInBeam(col, start, end))
                    enemyHits.Add(enemy, enemy.SpawnGeneration);
            }
            foreach (var target in enemyHits)
            {
                if (!owner.IsTargetable) return;
                if (target.Key != null && target.Key.isActiveAndEnabled && !target.Key.IsDead && target.Key.SpawnGeneration == target.Value)
                    target.Key.TakeDamage(enemyDamage, 0);
            }
        }
        // Use the horde pulse cadence and only damage the actual obstruction, even in piercing mode.
        if (enemyDamage > 0f && endpointActor && owner.IsTargetable)
        {
            var structure = endpointActor.GetComponentInParent<DestructibleEnemyStructure>();
            if (structure && structure != owner) structure.TakeDamage(enemyDamage, end, 0f, 0);
        }
        // Preserve the player's routing, grace period and damage cooldown. Never damage a driver twice.
        if (owner.IsTargetable && hitPlayer && OccupiedCar == occupied && player != null && player.CurrentHealth > 0f)
        {
            // Rejected pulses (existing invulnerability/cooldown) are never banked.
            nextPlayerPulse = phaseTime + Mathf.Max(.1f, playerDamageInterval);
            player.TakeDamage(basePlayerDamage * horde.DamageMultiplierFor(endPlayerDamageMultiplier));
        }
        if (owner.IsTargetable && hitParked && persistentCar != null && persistentCar != OccupiedCar && !persistentCar.IsVehicleWrecked)
        {
            nextParkedPulse = phaseTime + Mathf.Max(.1f, playerDamageInterval);
            persistentCar.TakeVehicleDamage(parkedDamage);
        }
    }
    private void UpdateTerrainImpactAudio(bool contact, Vector3 point, float dt)
    {
        if (terrainImpactLoop == null)
        {
            StopTerrainImpactAudio();
            return;
        }
        if (contact && terrainImpactSource == null)
        {
            GameObject emitter = new GameObject("Solar terrain impact audio (runtime)");
            emitter.transform.SetParent(transform, false);
            terrainImpactSource = emitter.AddComponent<AudioSource>();
            terrainImpactSource.playOnAwake = false;
            terrainImpactSource.loop = true;
            terrainImpactSource.spatialBlend = 1f;
            terrainImpactSource.dopplerLevel = 0f;
            terrainImpactSource.rolloffMode = AudioRolloffMode.Linear;
            terrainImpactSource.volume = 0f;
        }
        if (terrainImpactSource == null) return;
        terrainImpactSource.minDistance = Mathf.Max(.1f, terrainImpactMinDistance);
        terrainImpactSource.maxDistance = Mathf.Max(terrainImpactSource.minDistance + .1f, terrainImpactMaxDistance);
        if (contact)
        {
            // Position first, before starting audio. No Doppler from a rapidly moving beam.
            terrainImpactSource.transform.position = point;
            if (terrainImpactSource.clip != terrainImpactLoop)
            {
                terrainImpactSource.Stop();
                terrainImpactSource.clip = terrainImpactLoop;
            }
            if (!terrainImpactSource.isPlaying) terrainImpactSource.Play();
        }
        float targetVolume = contact ? Mathf.Clamp01(terrainImpactVolume) : 0f;
        terrainImpactSource.volume = Mathf.MoveTowards(terrainImpactSource.volume,
            targetVolume, dt / Mathf.Max(.01f, terrainImpactFadeSeconds));
        // When the beam leaves terrain, briefly fade at the last contact point.
        if (!contact && terrainImpactSource.volume <= 0f) terrainImpactSource.Stop();
    }
    private void StopTerrainImpactAudio()
    {
        if (terrainImpactSource == null) return;
        terrainImpactSource.Stop();
        terrainImpactSource.volume = 0f;
    }
    private void TryScorch(TerrainCollider terrainCollider, Vector3 point)
    {
        if (!leaveScorchMarks || Time.time < nextScorchTime) return;
        nextScorchTime = Time.time + Mathf.Max(.02f, scorchInterval);
        if (scorchMarks == null)
        {
            Shader shader = scorchShader != null ? scorchShader : Shader.Find("Custom/Tarot/SolarScorch");
            if (shader == null || !shader.isSupported)
            {
                if (!warnedScorchShader)
                    Debug.LogWarning("SolarTowerAttack: Assign the Solar Scorch shader in the Inspector to enable terrain scorch marks.", this);
                warnedScorchShader = true;
                return;
            }
            GameObject root = new GameObject("Solar scorch marks (runtime)");
            // Independent lifetime: marks remain after the tower is destroyed.
            // Keep the new root in the tower's scene, including additive scene setups.
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            scorchMarks = root.AddComponent<SolarScorchMarks>();
            scorchMarks.Initialize(horde, player, shader, maximumScorchMarks);
        }
        scorchMarks.TryStamp(terrainCollider, point, scorchRadius, scorchOpacity,
            scorchSpacing, scorchLifetime, scorchFadeSeconds);
    }
    private void OnDestroy()
    {
        if (scorchMarks != null) scorchMarks.ReleaseSource();
    }
    private void StopAttack()
    {
        if (sound != null) sound.Stop();
        StopTerrainImpactAudio();
        if (visuals != null) visuals.Idle();
        phase = Phase.Acquire; phaseTime = 0f;
    }
    private void OnDisable() => StopAttack();
}
