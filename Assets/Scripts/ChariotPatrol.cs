using UnityEngine;

[DisallowMultipleComponent]
public sealed class ChariotPatrol : MonoBehaviour
{
    [Header("Chassis")]
    [SerializeField] private WheelCollider[] axles;
    [SerializeField] private Transform[] tires;
    [SerializeField, Min(1f)] private float pursuitSpeed = 23f;
    [SerializeField, Min(1f)] private float wheelTorque = 780f;
    [SerializeField, Min(1f)] private float onFootPursuitSpeed = 15f;
    [SerializeField, Min(1f)] private float reverseSpeed = 5.5f;
    [SerializeField, Min(.1f)] private float reverseDuration = 1.95f;
    [SerializeField] private AudioClip engineLoop;
    [SerializeField, Range(0f, 1f)] private float engineVolume = .95f;
    [SerializeField, Min(0f)] private float engineMinDistance = 6f;
    [SerializeField, Min(0f)] private float engineMaxDistance = 60f;

    [Header("Gunner")]
    [SerializeField] private Transform yaw;
    [SerializeField] private Transform pitch;
    [SerializeField] private AudioClip shotSound;
    [SerializeField] private Material flashMaterial;
    [SerializeField] private Material smokeMaterial;
    [SerializeField] private Material dirtMaterial;
    [SerializeField, Min(1f)] private float shotDamage = 4f;
    [SerializeField, Range(0f, 1f)] private float carShotDamageMultiplier = .75f;
    [SerializeField, Range(0f, 15f)] private float spreadDegrees = 4f;
    [SerializeField, Min(1f)] private float attackRange = 52f;
    [SerializeField, Range(1f, 45f)] private float aimTolerance = 16f;
    [SerializeField, Min(1)] private int burstMinShots = 3;
    [SerializeField, Min(1)] private int burstMaxShots = 4;
    [SerializeField, Min(.05f)] private float burstShotInterval = .15f;
    [SerializeField, Min(.1f)] private float burstPauseMin = 3f;
    [SerializeField, Min(.1f)] private float burstPauseMax = 5.2f;
    [SerializeField, Range(0f, 1f)] private float shotVolume = 1f;
    [SerializeField, Min(0f)] private float shotMinDistance = 6f;
    [SerializeField, Min(0f)] private float shotMaxDistance = 60f;

    [Header("Impacts")]
    [SerializeField, Min(0f)] private float ramDamagePerSpeed = .4f;
    [SerializeField, Min(0f)] private float ramDamageMinimum = 2f;
    [SerializeField, Min(0f)] private float ramDamageMaximum = 9f;
    [SerializeField, Min(0f)] private float footRamDamagePerSpeed = .55f;
    [SerializeField, Min(0f)] private float footRamDamageMinimum = 3f;
    [SerializeField, Min(0f)] private float footRamDamageMaximum = 12f;
    [SerializeField, Min(0f)] private float enemyRamDamageMinimum = 5f;
    [SerializeField, Min(0f)] private float enemyRamDamageMaximum = 10f;
    [SerializeField, Min(0f)] private float knockbackResponse = .35f;
    [SerializeField, Min(0f)] private float maxKnockbackVelocity = 4f;

    [Header("Death blast")]
    [SerializeField, Min(0f)] private float deathBlastRadius = 5.5f;
    [SerializeField, Min(0f)] private float deathBlastDamage = 32f;
    [SerializeField, Min(0f)] private float deathBlastKnockback = 7f;

    private Rigidbody body;
    private HordeManager horde;
    private DestructibleEnemyStructure health;
    private PlayerHealth player;
    private PlayerVehicleInteractor interactor;
    private HordeProjectilePool bullets;
    private AudioSource engine;
    private ParticleSystem muzzleFlash, rearSmoke, wheelDirt;
    private Vector3 gunRest, courseOffset;
    private float nextCourse, leadTime, nextShot, recoil, stuckTime, reverseUntil, steer, nextPlayerImpact;
    private float nextProbe, detourUntil, overturnedTime, impactSpeed;
    private DestructibleEnemyStructure lastStructureHit;
    private float nextStructureHit;
    private float detourSide = 1f;
    private Vector3 progressOrigin;
    private float recoveryDeadline;
    private readonly RaycastHit[] obstacleHits = new RaycastHit[32];
    private int burst;
    private bool ready;
    public WeakpointZones Weakpoints { get; private set; }
    public bool IsAlive => health != null && health.IsTargetable;
    public float CarShotDamageMultiplier => carShotDamageMultiplier;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        health = GetComponent<DestructibleEnemyStructure>();
        Weakpoints = GetComponent<WeakpointZones>();
        body.centerOfMass = new Vector3(0f, .52f, 0f);
        gunRest = pitch.localPosition;
    }

    public void Initialize(HordeManager horde, PlayerHealth target)
    {
        this.horde = horde;
        player = target;
        interactor = target.GetComponent<PlayerVehicleInteractor>();
        bullets = horde.PatrolProjectiles;
        health.Initialize(horde);
        health.DestroyedByDamage += Detonate;
        nextShot = Time.time + 2.5f;
        engine = gameObject.AddComponent<AudioSource>();
        engine.clip = engineLoop;
        engine.loop = true;
        engine.spatialBlend = 1f;
        engine.rolloffMode = AudioRolloffMode.Linear;
        engine.minDistance = engineMinDistance;
        engine.maxDistance = Mathf.Max(engineMinDistance, engineMaxDistance);
        engine.volume = engineVolume;
        if (engineLoop != null) engine.Play();
        muzzleFlash = CreateParticles("Muzzle flash", .09f, .18f, new Color(1f, .72f, .25f, .95f), flashMaterial);
        rearSmoke = CreateParticles("Rear tire smoke", .6f, .14f, new Color(.37f, .35f, .32f, .42f), smokeMaterial);
        wheelDirt = CreateParticles("Wheel dirt", .42f, .095f, new Color(.52f, .41f, .29f, .65f), dirtMaterial);
        ready = true;
        progressOrigin = body.position;
    }

    private void FixedUpdate()
    {
        if (!ready || player == null || player.CurrentHealth <= 0f) return;
        var car = interactor != null && interactor.IsInVehicle ? interactor.currentCarController : null;
        Rigidbody targetBody = car != null ? car.GetComponent<Rigidbody>() : null;
        Vector3 target = targetBody != null ? targetBody.worldCenterOfMass : player.transform.position;
        Vector3 velocity = targetBody != null ? targetBody.velocity : Vector3.zero;
        Drive(target, velocity, car != null);
        TrackGun(target + Vector3.up * .45f, velocity);
    }

    private void Drive(Vector3 target, Vector3 velocity, bool mounted)
    {
        if (Time.time >= nextCourse)
        {
            nextCourse = Time.time + Random.Range(1.7f, 3.8f);
            float scatter = mounted ? Random.Range(2f, 13f) : Random.Range(0f, 1.8f);
            Vector2 offset = Random.insideUnitCircle * scatter;
            courseOffset = new Vector3(offset.x, 0f, offset.y);
            leadTime = Random.Range(.1f, 1.25f);
        }

        Vector3 toTarget = target - body.position;
        float approach = Mathf.InverseLerp(5f, 24f, toTarget.magnitude);
        Vector3 delta = toTarget + courseOffset * approach
            + Vector3.ClampMagnitude(velocity * leadTime, Mathf.Lerp(2f, 16f, approach));
        Vector3 local = transform.InverseTransformDirection(delta);
        float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
        float speed = Vector3.Dot(body.velocity, transform.forward);
        impactSpeed = body.velocity.magnitude;
        // Check a chassis-wide corridor from inside the hood, before the bumper can clip a wall.
        if (Time.time >= nextProbe)
        {
            nextProbe = Time.time + .16f;
            float lookAhead = Mathf.Min(toTarget.magnitude, Mathf.Clamp(3f + impactSpeed * .48f, 4f, 12f));
            Vector3 origin = transform.TransformPoint(new Vector3(0f, 1.16f, .85f));
            if (Clearance(origin, transform.forward, lookAhead) < lookAhead)
            {
                float left = Clearance(origin, transform.forward - transform.right, lookAhead);
                float right = Clearance(origin, transform.forward + transform.right, lookAhead);
                if (Mathf.Abs(right - left) > 1f) detourSide = Mathf.Sign(right - left);
                detourUntil = Mathf.Max(detourUntil, Time.time + .28f);
            }
        }

        if (Time.time >= reverseUntil)
        {
            if (Vector3.ProjectOnPlane(body.position - progressOrigin, Vector3.up).sqrMagnitude > 4f)
            {
                progressOrigin = body.position;
                stuckTime = 0f;
            }
            stuckTime += Time.fixedDeltaTime;
            if (stuckTime > 1.8f && (delta.sqrMagnitude > 9f || Time.time < detourUntil))
            {
                if (Time.time < recoveryDeadline) detourSide = -detourSide;
                reverseUntil = Time.time + reverseDuration;
                detourUntil = reverseUntil + 1.1f;
                recoveryDeadline = detourUntil + 4f;
                progressOrigin = body.position;
                stuckTime = 0f;
            }
        }
        bool backing = Time.time < reverseUntil;
        bool detouring = backing || Time.time < detourUntil;
        float turn = detouring ? detourSide * 33f : Mathf.Clamp(angle, -33f, 33f);
        steer = Mathf.MoveTowards(steer, backing ? -turn : turn, 90f * Time.fixedDeltaTime);
        float desired = backing ? -reverseSpeed : Mathf.Lerp(mounted ? pursuitSpeed : onFootPursuitSpeed, 6f, Mathf.InverseLerp(12f, 115f, Mathf.Abs(angle)));
        if (detouring && !backing) desired = Mathf.Min(desired, 10f);
        float drive = Mathf.Clamp((desired - speed) * .23f, -1f, 1f);
        bool braking = speed * drive < -1f;
        for (int i = 0; i < axles.Length; i++)
        {
            axles[i].steerAngle = i < 2 ? steer : 0f;
            axles[i].motorTorque = braking ? 0f : drive * wheelTorque;
            axles[i].brakeTorque = braking ? Mathf.Abs(drive) * 950f : 0f;
        }
        overturnedTime = transform.up.y < .28f && impactSpeed < 2.5f ? overturnedTime + Time.fixedDeltaTime : 0f;
        if (overturnedTime > 2.5f)
        {
            Vector3 heading = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            body.rotation = Quaternion.LookRotation(heading.sqrMagnitude > .01f ? heading : Vector3.forward);
            body.position += Vector3.up * .85f;
            body.angularVelocity = Vector3.zero;
            overturnedTime = 0f;
        }
    }

    private float Clearance(Vector3 origin, Vector3 direction, float distance)
    {
        Ray ray = new Ray(origin, direction.normalized);
        int count = Physics.SphereCastNonAlloc(ray, .92f, obstacleHits, distance,
            1 << 0, QueryTriggerInteraction.Ignore);
        RaycastHit[] hits = obstacleHits;
        if (count == obstacleHits.Length)
        {
            hits = Physics.SphereCastAll(ray, .92f, distance, 1 << 0,
                QueryTriggerInteraction.Ignore);
            count = hits.Length;
        }
        float clear = distance;
        for (int i = 0; i < count; i++)
        {
            Collider collider = hits[i].collider;
            // A broad wheel-height probe can touch ordinary uphill ground.
            if (collider == null || (collider is TerrainCollider && hits[i].normal.y > .78f) ||
                collider.GetComponentInParent<CarController>() != null ||
                collider.GetComponentInParent<HordeEnemy>() != null ||
                collider.GetComponentInParent<ChariotPatrol>() != null ||
                (player != null && collider.transform.IsChildOf(player.transform)))
                continue;
            clear = Mathf.Min(clear, hits[i].distance);
        }
        return clear;
    }

    private void TrackGun(Vector3 aim, Vector3 velocity)
    {
        Vector3 offset = aim - pitch.position;
        // Solve for projectile travel time against the car's current velocity.
        // Cap the lead so a sudden turn remains dodgeable during a short burst.
        float speed = Mathf.Max(1f, bullets.Speed);
        float a = velocity.sqrMagnitude - speed * speed;
        float b = 2f * Vector3.Dot(offset, velocity);
        float c = offset.sqrMagnitude;
        float discriminant = b * b - 4f * a * c;
        float lead = offset.magnitude / speed;
        if (discriminant >= 0f && Mathf.Abs(a) > .001f)
        {
            float first = (-b - Mathf.Sqrt(discriminant)) / (2f * a);
            float second = (-b + Mathf.Sqrt(discriminant)) / (2f * a);
            if (first > 0f) lead = first;
            else if (second > 0f) lead = second;
        }
        Vector3 predictedAim = aim + Vector3.ClampMagnitude(velocity * Mathf.Min(lead, 1f), 16f);
        Vector3 local = transform.InverseTransformDirection(predictedAim - pitch.position);
        float bearing = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg + 2f * Mathf.Sin(Time.time * 2.1f);
        float elevation = -Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg;
        yaw.localRotation = Quaternion.RotateTowards(yaw.localRotation, Quaternion.Euler(0f, bearing, 0f), 85f * Time.fixedDeltaTime);
        pitch.localRotation = Quaternion.RotateTowards(pitch.localRotation, Quaternion.Euler(Mathf.Clamp(elevation, -25f, 25f), 0f, 0f), 50f * Time.fixedDeltaTime);
        recoil = Mathf.MoveTowards(recoil, 0f, .65f * Time.fixedDeltaTime);
        pitch.localPosition = gunRest - pitch.localRotation * Vector3.forward * recoil;

        if (offset.sqrMagnitude > attackRange * attackRange || Vector3.Angle(pitch.forward, predictedAim - pitch.position) > aimTolerance)
        {
            burst = 0;
            nextShot = Mathf.Max(nextShot, Time.time + .45f);
            return;
        }
        if (Time.time < nextShot) return;
        Vector2 jitter = Random.insideUnitCircle * Mathf.Tan(spreadDegrees * Mathf.Deg2Rad);
        Vector3 muzzle = pitch.TransformPoint(Vector3.forward * 1.05f);
        Vector3 direction = ((predictedAim - muzzle).normalized + pitch.TransformDirection(new Vector3(jitter.x, jitter.y, 0f))).normalized;
        if (bullets.TryFirePatrolShot(muzzle, direction, shotDamage, this))
        {
            recoil = .068f;
            muzzleFlash.transform.SetPositionAndRotation(muzzle, Quaternion.LookRotation(direction));
            muzzleFlash.Emit(5);
            if (shotSound != null) AudioManager.Play3D(shotSound, muzzle, shotVolume, 1, shotMinDistance, Mathf.Max(shotMinDistance, shotMaxDistance));
        }
        if (burst == 0) burst = Random.Range(burstMinShots, Mathf.Max(burstMinShots, burstMaxShots) + 1);
        nextShot = Time.time + (--burst > 0 ? burstShotInterval : Random.Range(burstPauseMin, Mathf.Max(burstPauseMin, burstPauseMax)));
    }

    private void LateUpdate()
    {
        if (!ready) return;
        for (int i = 0; i < axles.Length; i++)
        {
            axles[i].GetWorldPose(out Vector3 position, out Quaternion rotation);
            tires[i].SetPositionAndRotation(position, rotation);
        }
        engine.volume = engineVolume;
        engine.minDistance = engineMinDistance;
        engine.maxDistance = Mathf.Max(engineMinDistance, engineMaxDistance);
        engine.pitch = Mathf.Lerp(.78f, 1.52f, Mathf.Clamp01(impactSpeed / pursuitSpeed));
        if (impactSpeed > 3f && Random.value < Time.deltaTime * Mathf.Min(12f, impactSpeed * .55f))
        {
            rearSmoke.transform.position = transform.TransformPoint(new Vector3(Random.value < .5f ? -.85f : .85f, .35f, -1.65f));
            rearSmoke.Emit(1);
        }
        if (impactSpeed > 2f && Random.value < Time.deltaTime * Mathf.Min(18f, impactSpeed))
        {
            int wheel = Random.Range(0, axles.Length);
            if (axles[wheel].GetGroundHit(out WheelHit ground))
            {
                wheelDirt.transform.position = ground.point + ground.normal * .04f;
                wheelDirt.Emit(1);
            }
        }
    }

    private ParticleSystem CreateParticles(string label, float lifetime, float size, Color color, Material material)
    {
        var go = new GameObject(label, typeof(ParticleSystem));
        go.transform.SetParent(transform, false);
        var particles = go.GetComponent<ParticleSystem>();
        var main = particles.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = lifetime;
        main.startSize = size;
        main.startSpeed = label == "Muzzle flash" ? 2f : .55f;
        main.startColor = color;
        main.maxParticles = 48;
        var emission = particles.emission;
        emission.enabled = false;
        var shape = particles.shape;
        shape.enabled = false;
        particles.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
        return particles;
    }

    private void OnCollisionEnter(Collision hit)
    {
        if (!ready) return;
        float speed = hit.relativeVelocity.magnitude;
        var car = hit.collider.GetComponentInParent<CarController>();
        if (car != null && speed > 3f && Time.time >= nextPlayerImpact)
        {
            Vector3 away = Vector3.ProjectOnPlane(car.transform.position - transform.position, Vector3.up).normalized;
            car.TryApplyChunkyLaunch(away * Mathf.Clamp(speed * .22f, 1f, 5f) + Vector3.up * 1.4f, Vector3.Cross(Vector3.up, away) * .38f);
            if (car.TakeVehicleDamage(Mathf.Clamp(speed * ramDamagePerSpeed, ramDamageMinimum, Mathf.Max(ramDamageMinimum, ramDamageMaximum))))
                ReceiveThornsDamage(car.VehicleThornsDamage);
            nextPlayerImpact = Time.time + .85f;
            return;
        }
        Ram(hit.collider);
    }

    private void OnTriggerEnter(Collider other) { if (ready) Ram(other); }

    private void Ram(Collider other)
    {
        if (impactSpeed < 3.5f) return;
        if (player != null && other.transform.IsChildOf(player.transform))
        {
            if (interactor.IsInVehicle || Time.time < nextPlayerImpact) return;
            nextPlayerImpact = Time.time + 1.1f;
            if (player.TakeDamage(Mathf.Clamp(impactSpeed * footRamDamagePerSpeed, footRamDamageMinimum, Mathf.Max(footRamDamageMinimum, footRamDamageMaximum))))
                ReceiveThornsDamage(player.thornsDamage, player.Inventory);
            player.TryApplyChunkyLaunch(Vector3.ClampMagnitude(Vector3.ProjectOnPlane(body.velocity, Vector3.up) * .65f, 11f) + Vector3.up * 6f);
            return;
        }
        var enemy = other.GetComponentInParent<HordeEnemy>();
        float damage = Mathf.Clamp(impactSpeed * .55f, enemyRamDamageMinimum, Mathf.Max(enemyRamDamageMinimum, enemyRamDamageMaximum));
        if (enemy != null)
        {
            enemy.ReceiveVehicleImpact(damage, body.worldCenterOfMass, 5f);
            return;
        }
        var structure = other.GetComponentInParent<DestructibleEnemyStructure>();
        if (!structure || structure == health || (structure == lastStructureHit && Time.time < nextStructureHit)) return;
        lastStructureHit = structure;
        nextStructureHit = Time.time + .85f;
        structure.TakeDamage(damage, other.bounds.ClosestPoint(body.worldCenterOfMass), 0f, 0);
    }

    private void Detonate(DestructibleEnemyStructure destroyed)
    {
        horde.RecordTarotLethalKill();
        ExplosionUtility.DamageEnemies(transform.position + Vector3.up, deathBlastRadius, deathBlastDamage, deathBlastKnockback, destroyed);
    }

    public void ReceiveThornsDamage(float damage, PlayerInventory source = null)
    {
        if (IsAlive && damage > 0f) PlayerInventory.DealHit(source, health, damage);
    }

    public void ReceiveKnockback(Vector3 source, float force)
    {
        if (!IsAlive || body == null || force <= 0f) return;
        float shove = Mathf.Min(maxKnockbackVelocity, force * knockbackResponse);
        if (shove <= 0f) return;
        Vector3 away = Vector3.ProjectOnPlane(body.worldCenterOfMass - source, Vector3.up);
        if (away.sqrMagnitude < .001f) away = -transform.forward;
        body.AddForce(away.normalized * shove + Vector3.up * (shove * .08f), ForceMode.VelocityChange);
    }
}
