using UnityEngine;

[DisallowMultipleComponent]
public sealed class ChariotPatrol : MonoBehaviour
{
    [Header("Chassis")]
    [SerializeField] private WheelCollider[] axles;
    [SerializeField] private Transform[] tires;
    [SerializeField, Min(1f)] private float pursuitSpeed = 23f;
    [SerializeField, Min(1f)] private float wheelTorque = 780f;
    [SerializeField] private AudioClip engineLoop;

    [Header("Gunner")]
    [SerializeField] private Transform yaw;
    [SerializeField] private Transform pitch;
    [SerializeField] private AudioClip shotSound;
    [SerializeField] private Material flashMaterial;
    [SerializeField] private Material smokeMaterial;
    [SerializeField] private Material dirtMaterial;
    [SerializeField, Min(1f)] private float shotDamage = 4f;
    [SerializeField, Range(0f, 15f)] private float spreadDegrees = 4f;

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
    private float nextProbe, avoidance, overturnedTime, impactSpeed;
    private int burst;
    private bool ready;
    public WeakpointZones Weakpoints { get; private set; }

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
        engine.minDistance = 6f;
        engine.maxDistance = 60f;
        engine.volume = .75f;
        if (engineLoop != null) engine.Play();
        muzzleFlash = CreateParticles("Muzzle flash", .09f, .18f, new Color(1f, .72f, .25f, .95f), flashMaterial);
        rearSmoke = CreateParticles("Rear tire smoke", .6f, .14f, new Color(.37f, .35f, .32f, .42f), smokeMaterial);
        wheelDirt = CreateParticles("Wheel dirt", .42f, .095f, new Color(.52f, .41f, .29f, .65f), dirtMaterial);
        ready = true;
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

        Vector3 delta = target + courseOffset + Vector3.ClampMagnitude(velocity * leadTime, 20f) - body.position;
        Vector3 local = transform.InverseTransformDirection(delta);
        float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
        float speed = Vector3.Dot(body.velocity, transform.forward);
        impactSpeed = body.velocity.magnitude;
        // A short probe handles scenery. The car and enemy layers remain valid pursuit paths.
        if (Time.time >= nextProbe)
        {
            nextProbe = Time.time + .16f;
            Vector3 nose = transform.TransformPoint(new Vector3(0f, .93f, 2.12f));
            avoidance = 0f;
            if (Physics.SphereCast(nose, .38f, transform.forward, out RaycastHit hit,
                Mathf.Clamp(impactSpeed * .4f, 2f, 7f), 1, QueryTriggerInteraction.Ignore))
                avoidance = Vector3.Dot(hit.normal, transform.right) >= 0f ? 31f : -31f;
        }

        if (Time.time >= reverseUntil)
        {
            stuckTime = impactSpeed < 1.5f && delta.sqrMagnitude > 9f ? stuckTime + Time.fixedDeltaTime : 0f;
            if (stuckTime > 1.8f) { reverseUntil = Time.time + 1.95f; stuckTime = 0f; }
        }
        bool backing = Time.time < reverseUntil;
        float turn = Mathf.Clamp(angle + avoidance, -33f, 33f);
        steer = Mathf.MoveTowards(steer, backing ? -turn : turn, 90f * Time.fixedDeltaTime);
        float desired = backing ? -5.5f : Mathf.Lerp(mounted ? pursuitSpeed : 15f, 6f, Mathf.InverseLerp(12f, 115f, Mathf.Abs(angle)));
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

        if (offset.sqrMagnitude > 52f * 52f || Vector3.Angle(pitch.forward, predictedAim - pitch.position) > 16f)
        {
            burst = 0;
            nextShot = Mathf.Max(nextShot, Time.time + .45f);
            return;
        }
        if (Time.time < nextShot) return;
        Vector2 jitter = Random.insideUnitCircle * Mathf.Tan(spreadDegrees * Mathf.Deg2Rad);
        Vector3 muzzle = pitch.TransformPoint(Vector3.forward * 1.05f);
        Vector3 direction = ((predictedAim - muzzle).normalized + pitch.TransformDirection(new Vector3(jitter.x, jitter.y, 0f))).normalized;
        if (bullets.TryFirePatrolShot(muzzle, direction, shotDamage))
        {
            recoil = .068f;
            muzzleFlash.transform.SetPositionAndRotation(muzzle, Quaternion.LookRotation(direction));
            muzzleFlash.Emit(5);
            if (shotSound != null) AudioManager.Play3D(shotSound, muzzle, .78f, 1, 6, 60);
        }
        if (burst == 0) burst = Random.Range(3, 5);
        nextShot = Time.time + (--burst > 0 ? .15f : Random.Range(3.0f, 5.2f));
    }

    private void LateUpdate()
    {
        if (!ready) return;
        for (int i = 0; i < axles.Length; i++)
        {
            axles[i].GetWorldPose(out Vector3 position, out Quaternion rotation);
            tires[i].SetPositionAndRotation(position, rotation);
        }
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
            car.TakeVehicleDamage(Mathf.Clamp(speed * .4f, 2f, 9f));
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
            player.TakeDamage(Mathf.Clamp(impactSpeed * .55f, 3f, 12f));
            player.TryApplyChunkyLaunch(Vector3.ClampMagnitude(Vector3.ProjectOnPlane(body.velocity, Vector3.up) * .65f, 11f) + Vector3.up * 6f);
            return;
        }
        var enemy = other.GetComponentInParent<HordeEnemy>();
        if (enemy != null) enemy.ReceiveVehicleImpact(Mathf.Clamp(impactSpeed * .55f, 5f, 10f), body.worldCenterOfMass, 5f);
    }

    private void Detonate(DestructibleEnemyStructure destroyed)
    {
        horde.RecordTarotLethalKill();
        ExplosionUtility.DamageEnemies(transform.position + Vector3.up, 5.5f, 32f, 7f, destroyed);
    }
}
