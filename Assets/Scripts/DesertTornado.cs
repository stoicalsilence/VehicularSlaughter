using System.Collections.Generic;
using Q3Movement;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class DesertTornado : MonoBehaviour
{
    [Header("Roaming")]
    [SerializeField, Min(0f)] private float speed = 3.5f;
    [SerializeField, Min(0f)] private float edgeClearance = 32f;
    [SerializeField, Range(1, 4)] private int maxStorms = 4;
    [Tooltip("Fraction of the run between new tornadoes.")]
    [SerializeField, Range(.01f, 1f)] private float stormInterval = .25f;

    [Header("Wind")]
    [SerializeField, Min(1f)] private float pullRadius = 24f;
    [SerializeField, Min(1f)] private float coreRadius = 10f;
    [SerializeField, Min(1f)] private float pullSpeed = 17f;
    [SerializeField, Min(0f)] private float spinSpeed = 13f;
    [SerializeField, Min(1f)] private float liftHeight = 16f;
    [SerializeField, Min(.2f)] private float holdSeconds = 2.8f;
    [SerializeField, Min(1f)] private float throwSpeed = 23f;
    [SerializeField, Min(0f)] private float throwLift = 9f;
    [SerializeField, Min(0f)] private float recaptureDelay = 4f;

    [Header("Damage")]
    [SerializeField, Min(.1f)] private float tickSeconds = 1f;
    [SerializeField, Min(0f)] private float playerDamage = 2f;
    [SerializeField, Min(0f)] private float enemyDamage = 2f;
    [SerializeField, Range(0f, 1f)] private float landingFraction = .3f;
    internal float EnemyDamage => enemyDamage;
    internal float LandingFraction => landingFraction;

    internal enum Phase { Outside, Pulling, Flung }

    internal struct Ride
    {
        public float entered, release, nextTick, immuneUntil;
    }

    private HordeManager horde;
    private TerrainGenerator map;
    private Terrain terrain;
    private Q3PlayerController player;
    private PlayerHealth health;
    private CarController car;
    private Rigidbody carBody;
    private Ride playerRide, carRide;
    private Vector3 centre, destination, drift;
    private readonly List<DesertTornado> extraStorms = new List<DesertTornado>(3);
    private bool isExtraStorm;

    private void OnEnable()
    {
        if (RunLoadout.Desert == null)
        {
            gameObject.SetActive(false);
            return;
        }
        if (!isExtraStorm && horde != null) horde.Tornado = this;
        foreach (var storm in extraStorms) if (storm != null) storm.gameObject.SetActive(true);
    }

    private void Start()
    {
        // TerrainGenerator and the run's vehicle selection have already finished.
        horde = HordeManager.Instance;
        map = horde.TarotTerrain;
        terrain = map.terrain;
        if (isExtraStorm)
        {
            centre = transform.position;
            destination = PickPoint(centre);
            MoveStorm(0f);
            return;
        }
        player = horde.Player.GetComponentInParent<Q3PlayerController>();
        health = player.GetComponent<PlayerHealth>();
        car = horde.TarotVehicle;
        if (car != null) carBody = car.GetComponent<Rigidbody>();

        centre = transform.position;
        if (!map.IsInsidePlayableArea(centre, edgeClearance) ||
            Flat(centre - player.transform.position).sqrMagnitude < 4f * pullRadius * pullRadius)
            centre = PickPoint(player.transform.position);
        destination = PickPoint(centre);
        MoveStorm(0f);
        horde.Tornado = this;
    }

    private void OnDisable()
    {
        foreach (var storm in extraStorms) if (storm != null) storm.gameObject.SetActive(false);
        if (horde != null && horde.Tornado == this) horde.Tornado = null;
    }

    private void OnDestroy()
    {
        foreach (var storm in extraStorms) if (storm != null) Destroy(storm.gameObject);
    }

    private void SpawnExtraStorm()
    {
        float clearanceSq = 4f * pullRadius * pullRadius;
        for (int i = 0; i < 16; i++)
        {
            Vector3 point = PickPoint(centre);
            if (Flat(point - NearestStorm(point, false).centre).sqrMagnitude < clearanceSq ||
                Flat(point - player.transform.position).sqrMagnitude < clearanceSq ||
                (carBody != null && Flat(point - carBody.position).sqrMagnitude < clearanceSq))
                continue;

            point.y = terrain.transform.position.y + terrain.SampleHeight(point);
            var storm = Instantiate(this, point, transform.rotation, transform.parent);
            storm.isExtraStorm = true;
            storm.centre = point;
            extraStorms.Add(storm);
            break;
        }
    }

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    private Vector3 PickPoint(Vector3 from)
    {
        Vector3 size = terrain.terrainData.size;
        Vector3 origin = terrain.transform.position;
        for (int i = 0; i < 32; i++)
        {
            Vector3 point = origin + new Vector3(Random.value * size.x, 0f, Random.value * size.z);
            if (map.IsInsidePlayableArea(point, edgeClearance) &&
                Flat(point - from).sqrMagnitude > 4f * pullRadius * pullRadius)
                return point;
        }
        return origin + size * .5f;
    }

    private void MoveStorm(float dt)
    {
        Vector3 delta = Flat(destination - centre);
        if (delta.sqrMagnitude < 1f)
        {
            destination = PickPoint(centre);
            delta = Flat(destination - centre);
        }
        drift = delta.normalized * speed;
        centre += Vector3.ClampMagnitude(drift * dt, delta.magnitude);
        centre.y = terrain.transform.position.y + terrain.SampleHeight(centre);
        transform.position = centre;
    }

    private void FixedUpdate()
    {
        if (!horde.IsRunning) return;
        float dt = Time.fixedDeltaTime;
        MoveStorm(dt);
        if (isExtraStorm) return;
        int stormCount = 1 + extraStorms.Count;
        if (stormCount < maxStorms && horde.ElapsedSeconds >= horde.RunDurationSeconds * stormInterval * stormCount)
            SpawnExtraStorm();

        // A seated player moves with the chassis. PlayerHealth routes hits to the occupied car.
        if (health.AliveOnFoot && player.isActiveAndEnabled)
        {
            var phase = Sample(ref playerRide, player.transform.position, dt, out var velocity, out bool tick);
            if (phase != Phase.Outside)
                player.Launch(BlendWind(phase, player.WorldVelocity, velocity, dt));
            if (tick) health.TakeDamage(playerDamage);
        }
        else playerRide = default;

        if (carBody == null || !car.isActiveAndEnabled || car.IsVehicleWrecked || carBody.isKinematic)
        {
            carRide = default;
            return;
        }

        var carPhase = Sample(ref carRide, carBody.position, dt, out var wind, out bool carTick);
        if (carPhase == Phase.Outside) return;
        car.ReleaseParkingForLaunch();
        carBody.velocity = BlendWind(carPhase, carBody.velocity, wind, dt);
        if (carTick && !health.AliveOnFoot && health.CurrentHealth > 0f) health.TakeDamage(playerDamage);
    }

    private static Vector3 BlendWind(Phase phase, Vector3 current, Vector3 wind, float dt)
    {
        return phase == Phase.Flung ? wind : Vector3.MoveTowards(current, wind, 85f * dt);
    }

    // One ride per actor. No trigger pairs or scene scans, even in a dense horde.
    internal Phase Sample(ref Ride ride, Vector3 position, float dt, out Vector3 velocity, out bool tick)
    {
        // Only one storm may pull or damage an actor, even in overlapping funnels.
        return NearestStorm(position, true).SampleWind(ref ride, position, dt, out velocity, out tick);
    }

    private DesertTornado NearestStorm(Vector3 position, bool checkHeight)
    {
        DesertTornado nearest = this;
        float best = checkHeight && position.y - centre.y > liftHeight + 12f
            ? float.PositiveInfinity : Flat(position - centre).sqrMagnitude;
        for (int i = 0; i < extraStorms.Count; i++)
        {
            var storm = extraStorms[i];
            if (storm == null || !storm.isActiveAndEnabled ||
                (checkHeight && position.y - storm.centre.y > liftHeight + 12f)) continue;
            float distance = Flat(position - storm.centre).sqrMagnitude;
            if (distance >= best) continue;
            nearest = storm;
            best = distance;
        }
        return nearest;
    }

    private Phase SampleWind(ref Ride ride, Vector3 position, float dt, out Vector3 velocity, out bool tick)
    {
        velocity = default;
        tick = false;
        Vector3 offset = Flat(position - centre);
        float height = position.y - centre.y;
        if (offset.sqrMagnitude > pullRadius * pullRadius || height > liftHeight + 12f)
        {
            if (ride.entered > 0f) ride = default;
            return Phase.Outside;
        }

        float now = Time.time;
        if (now < ride.immuneUntil) return Phase.Outside;
        float distance = offset.magnitude;
        Vector3 radial = distance > .01f ? offset / distance : Vector3.right;
        Vector3 tangent = Vector3.Cross(Vector3.up, radial);
        ride.entered += dt;
        if (distance <= coreRadius)
        {
            if (ride.release == 0f) ride.release = now + holdSeconds;
            if (now >= ride.nextTick && now < ride.release)
            {
                tick = true;
                ride.nextTick = now + tickSeconds;
            }
        }

        // Break free even if scenery prevented a clean orbit.
        if ((ride.release > 0f && now >= ride.release) || ride.entered > holdSeconds + 3f)
        {
            Vector3 direction = (radial + tangent * .65f).normalized;
            // Reflect outward throws near the canyon walls without bunching the horde together.
            Vector3 reach = direction * (throwSpeed * 3.5f);
            if (!map.IsInsidePlayableArea(position + Vector3.right * reach.x, 5f)) direction.x *= -1f;
            if (!map.IsInsidePlayableArea(position + Vector3.forward * reach.z, 5f)) direction.z *= -1f;
            velocity = direction * throwSpeed + Vector3.up * throwLift;
            ride = new Ride { immuneUntil = now + recaptureDelay };
            return Phase.Flung;
        }

        float strength = Mathf.InverseLerp(pullRadius, coreRadius, distance);
        float inward = Mathf.Clamp((distance - coreRadius * .5f) * 3f, -pullSpeed, pullSpeed);
        float lift = Mathf.Clamp((liftHeight - height) * 2f, -4f, 10f);
        velocity = drift - radial * inward * Mathf.Lerp(.35f, 1f, strength)
            + tangent * (spinSpeed * strength) + Vector3.up * Mathf.Lerp(3f, lift, strength);
        return Phase.Pulling;
    }
}
