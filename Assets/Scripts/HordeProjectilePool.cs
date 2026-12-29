using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One shared projectile updater for every Ranged prefab. A projectile is a transform
/// and cached data, not a Rigidbody or a MonoBehaviour with its own Update.
/// Swept world hits. Only Chariot rounds also test structures on the enemy layer.
/// </summary>
[DisallowMultipleComponent]
public sealed class HordeProjectilePool : MonoBehaviour
{
    [Header("Visual Only (no Rigidbody / Collider / update script)")]
    [SerializeField] private Transform projectileVisualPrefab;

    [Header("Projectile Motion")]
    [SerializeField, Min(0.1f)] private float projectileSpeed = 24f;
    [SerializeField, Min(0.01f)] private float projectileRadius = 0.22f;
    [SerializeField, Min(0.05f)] private float projectileLifetime = 2.5f;
    [SerializeField, Range(0f, 1f)] private float rangedCarDamageMultiplier = 0.5f;
    [Tooltip("Colliders for player/world. Patrol shots also check enemy structures on layer 7.")]
    [SerializeField] private LayerMask collisionLayers = ~0;

    [Header("Global Projectile Budget")]
    [SerializeField, Min(0)] private int prewarmCount = 24;
    [SerializeField, Min(1)] private int maxActiveProjectiles = 128;

    private sealed class Flight
    {
        internal Transform visual;
        internal TrailRenderer trail;
        internal Vector3 direction;
        internal float damage;
        internal float carDamageMultiplier;
        internal float lifetimeLeft;
        internal HordeEnemy owner;
        internal uint ownerGeneration;
        internal ChariotPatrol patrolOwner;
        internal bool patrolShot;
    }

    private readonly List<Flight> active = new List<Flight>(64);
    private readonly Stack<Flight> inactive = new Stack<Flight>(64);
    private PlayerHealth playerHealth;
    private PlayerVehicleInteractor vehicleInteractor;
    private Transform playerRoot;
    private int effectiveCollisionMask;
    private RaycastHit[] patrolHits = new RaycastHit[16];
    private ParticleSystem terrainImpact;
    private Material terrainImpactMaterial;

    public bool IsReady => projectileVisualPrefab != null && playerHealth != null;
    public int ActiveProjectiles => active.Count;
    public float Speed => projectileSpeed;

    public void SetPlayer(PlayerHealth health)
    {
        playerHealth = health;
        playerRoot = health != null ? health.transform : null;
        vehicleInteractor = health != null ? health.GetComponent<PlayerVehicleInteractor>() : null;
    }

    // Use the car body while driving: the player's CharacterController is disabled.
    // The interactor is cached once; no GetComponent lookups per shot.
    public Vector3 GetAimPoint(Vector3 playerPosition, float playerHeight)
    {
        if (vehicleInteractor != null && vehicleInteractor.IsInVehicle &&
            vehicleInteractor.currentCarController != null)
        {
            CarController car = vehicleInteractor.currentCarController;
            Rigidbody body = car.GetComponent<Rigidbody>();
            // World center of mass is generally inside the vehicle's solid body.
            // Slight upward bias avoids aiming into the road under the car.
            return (body != null ? body.worldCenterOfMass : car.transform.position)
                + Vector3.up * 0.45f;
        }
        return playerPosition + Vector3.up * playerHeight;
    }

    private void Awake()
    {
        effectiveCollisionMask = collisionLayers.value & ~(1 << 7);
        CreateTerrainImpact();
        if (projectileVisualPrefab == null) return;
        int count = Mathf.Min(Mathf.Max(0, prewarmCount), Mathf.Max(1, maxActiveProjectiles));
        for (int i = 0; i < count; i++) inactive.Push(CreateFlight());
    }

    private Flight CreateFlight()
    {
        Transform visual = Instantiate(projectileVisualPrefab, transform);
        visual.gameObject.SetActive(false);
        return new Flight
        {
            visual = visual,
            trail = visual.GetComponentInChildren<TrailRenderer>(true)
        };
    }

    public bool TryFire(Vector3 origin, Vector3 direction, float damage, HordeEnemy shooter)
    {
        return shooter != null && Launch(origin, direction, damage, shooter, null);
    }

    public bool TryFirePatrolShot(Vector3 origin, Vector3 direction, float damage, ChariotPatrol patrol)
    {
        return patrol != null && Launch(origin, direction, damage, null, patrol);
    }

    private bool Launch(Vector3 origin, Vector3 direction, float damage, HordeEnemy shooter, ChariotPatrol patrol)
    {
        if (!isActiveAndEnabled || !IsReady || damage <= 0f ||
            active.Count >= Mathf.Max(1, maxActiveProjectiles) ||
            direction.sqrMagnitude < 0.0001f)
            return false;

        Flight shot = inactive.Count > 0 ? inactive.Pop() : CreateFlight();
        shot.direction = direction.normalized;
        shot.damage = damage;
        shot.carDamageMultiplier = patrol != null ? patrol.CarShotDamageMultiplier : rangedCarDamageMultiplier;
        shot.lifetimeLeft = Mathf.Max(0.05f, projectileLifetime);
        shot.owner = shooter;
        shot.ownerGeneration = shooter != null ? shooter.SpawnGeneration : 0;
        shot.patrolOwner = patrol;
        shot.patrolShot = patrol != null;
        shot.visual.SetPositionAndRotation(origin, Quaternion.LookRotation(shot.direction));
        shot.visual.gameObject.SetActive(true);
        if (shot.trail != null) shot.trail.Clear();
        active.Add(shot);
        return true;
    }

    private void FixedUpdate()
    {
        if (active.Count == 0) return;

        float dt = Time.fixedDeltaTime;
        float travel = Mathf.Max(0.1f, projectileSpeed) * dt;
        float radius = Mathf.Max(0.01f, projectileRadius);
        for (int i = active.Count - 1; i >= 0; i--)
        {
            Flight shot = active[i];
            Vector3 position = shot.visual.position;
            shot.lifetimeLeft -= dt;

            bool collided = Physics.SphereCast(position, radius, shot.direction, out RaycastHit hit,
                travel, effectiveCollisionMask, QueryTriggerInteraction.Ignore);
            // Layer 7 also contains the ordinary horde, which these shots should pass through.
            if (shot.patrolShot)
            {
                float limit = collided ? hit.distance : travel;
                int count;
                while ((count = Physics.SphereCastNonAlloc(position, radius, shot.direction, patrolHits,
                    limit, 1 << 7, QueryTriggerInteraction.Ignore)) == patrolHits.Length)
                    System.Array.Resize(ref patrolHits, patrolHits.Length * 2);
                for (int j = 0; j < count; j++)
                {
                    var candidate = patrolHits[j];
                    if (candidate.distance > limit) continue;
                    var target = candidate.collider.GetComponentInParent<DestructibleEnemyStructure>();
                    if (!target || !target.IsTargetable || (shot.patrolOwner && target.transform == shot.patrolOwner.transform)) continue;
                    hit = candidate;
                    limit = hit.distance;
                    collided = true;
                }
            }
            if (collided)
            {
                // A shooter may have died and been reused by the enemy pool.
                // Its old projectile must not credit the replacement enemy.
                HordeEnemy attacker = shot.owner;
                if (attacker == null || !attacker.isActiveAndEnabled ||
                    attacker.IsDead || attacker.SpawnGeneration != shot.ownerGeneration)
                    attacker = null;
                ChariotPatrol patrol = shot.patrolOwner;
                if (patrol == null || !patrol.isActiveAndEnabled || !patrol.IsAlive)
                    patrol = null;

                // Car colliders are NOT children of the player root. Detect them
                // independently, including child body-panel colliders.
                CarController car = hit.collider.GetComponentInParent<CarController>();
                if (car != null)
                {
                    if (car.TakeVehicleDamage(shot.damage * shot.carDamageMultiplier, attacker) && patrol != null)
                        patrol.ReceiveThornsDamage(car.VehicleThornsDamage);
                }
                else if (playerRoot != null && hit.collider.transform.IsChildOf(playerRoot))
                {
                    // A driver hit is redirected to the hull by PlayerHealth.
                    CarController occupiedCar = vehicleInteractor != null && vehicleInteractor.IsInVehicle
                        ? vehicleInteractor.currentCarController : null;
                    float damage = occupiedCar != null ? shot.damage * shot.carDamageMultiplier : shot.damage;
                    if (playerHealth.TakeDamage(damage, attacker) && patrol != null)
                    {
                        patrol.ReceiveThornsDamage(occupiedCar != null
                            ? occupiedCar.VehicleThornsDamage : playerHealth.thornsDamage,
                            occupiedCar != null ? null : playerHealth.Inventory);
                    }
                }
                else if (hit.collider is TerrainCollider)
                {
                    EmitTerrainImpact(hit.point, hit.normal);
                }
                else if (shot.patrolShot && (!shot.patrolOwner || !hit.collider.transform.IsChildOf(shot.patrolOwner.transform)))
                {
                    var structure = hit.collider.GetComponentInParent<DestructibleEnemyStructure>();
                    if (structure) structure.TakeDamage(shot.damage, hit.point, 0f, 0);
                }
                RecycleAt(i);
                continue;
            }
            if (shot.lifetimeLeft <= 0f)
            {
                RecycleAt(i);
                continue;
            }
            shot.visual.position = position + shot.direction * travel;
        }
    }

    private void RecycleAt(int index)
    {
        Flight shot = active[index];
        int lastIndex = active.Count - 1;
        active[index] = active[lastIndex];
        active.RemoveAt(lastIndex);
        shot.owner = null;
        shot.patrolOwner = null;
        shot.visual.gameObject.SetActive(false);
        inactive.Push(shot);
    }

    private void OnDisable()
    {
        for (int i = active.Count - 1; i >= 0; i--)
        {
            Flight shot = active[i];
            shot.owner = null;
            shot.patrolOwner = null;
            shot.visual.gameObject.SetActive(false);
            inactive.Push(shot);
        }
        active.Clear();
        if (terrainImpact != null) terrainImpact.Clear();
    }

    private void CreateTerrainImpact()
    {
        var objectWithParticles = new GameObject("Enemy shot terrain sparks", typeof(ParticleSystem));
        objectWithParticles.transform.SetParent(transform, false);
        terrainImpact = objectWithParticles.GetComponent<ParticleSystem>();
        var main = terrainImpact.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = .26f;
        main.startSpeed = 0f;
        main.startSize = .075f;
        main.startColor = new Color(.92f, .65f, .35f, .8f);
        main.gravityModifier = .65f;
        main.maxParticles = 128;
        var emission = terrainImpact.emission;
        emission.enabled = false;
        var shape = terrainImpact.shape;
        shape.enabled = false;
        var renderer = terrainImpact.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        Shader shader = Shader.Find("Particles/Standard Unlit");
        if (shader == null) shader = Shader.Find("Particles/Additive");
        if (shader != null)
        {
            terrainImpactMaterial = new Material(shader);
            renderer.sharedMaterial = terrainImpactMaterial;
        }
    }

    private void EmitTerrainImpact(Vector3 point, Vector3 normal)
    {
        if (terrainImpact == null) return;
        var particle = new ParticleSystem.EmitParams();
        particle.position = point + normal * .03f;
        for (int i = 0; i < 6; i++)
        {
            particle.velocity = normal * Random.Range(1.2f, 3f) + Random.insideUnitSphere * 1.5f;
            terrainImpact.Emit(particle, 1);
        }
    }

    private void OnDestroy()
    {
        if (terrainImpactMaterial != null) Destroy(terrainImpactMaterial);
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        maxActiveProjectiles = Mathf.Max(1, maxActiveProjectiles);
        projectileSpeed = Mathf.Max(0.1f, projectileSpeed);
        projectileRadius = Mathf.Max(0.01f, projectileRadius);
        projectileLifetime = Mathf.Max(0.05f, projectileLifetime);
        // Inspector tweaks are reflected during Play Mode too.
        effectiveCollisionMask = collisionLayers.value & ~(1 << 7);
    }
#endif
}
