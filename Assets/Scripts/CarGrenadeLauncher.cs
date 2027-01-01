using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Passive Grenade Launcher item. Attach to the player's car root.
/// Uses the existing player grenade prefab and GrenadeProjectile.Arm API.
/// Shares grenade size upgrades while retaining its own base radius and firing cycle.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CarController))]
public sealed class CarGrenadeLauncher : MonoBehaviour
{
    private const float GrenadeDamage = 30f;

    [Header("Item / References")]
    [SerializeField] private string itemName = "Grenade Launcher";
    [SerializeField] private PlayerInventory inventory;
    [Tooltip("Assign the existing turret muzzle transform. No new launcher model is needed.")]
    [SerializeField] private Transform launchOrigin;
    [Tooltip("Assign the same projectile prefab used by PlayerGrenades.")]
    [SerializeField] private GameObject grenadePrefab;
    [Tooltip("Reuse the existing grenade explosion. If empty, uses the car radio's airstrike explosion.")]
    [SerializeField] private GameObject explosionPrefab;

    [Header("Independent Weapon Settings")]
    [Tooltip("Cooldown after the last grenade in a volley. Existing Fire Interval value is preserved.")]
    [SerializeField, Min(0.1f)] private float fireInterval = 3f;
    [Tooltip("Time between grenades in the same volley. One grenade per owned item stack.")]
    [SerializeField, Min(0.01f)] private float grenadeInterval = 0.25f;
    [SerializeField, Min(0.5f)] private float detectionRange = 30f;
    [SerializeField] private LayerMask enemyLayers = 1 << 7;
    [SerializeField, Min(0.1f)] private float explosionRadius = 4f;
    [SerializeField, Min(0f)] private float explosionKnockback = 5f;
    [SerializeField] private bool disableDuringEMP = true;

    [Header("Lob")]
    [SerializeField, Min(0.1f)] private float nearFlightTime = 0.85f;
    [SerializeField, Min(0.1f)] private float farFlightTime = 1.35f;
    [Tooltip("Caps the target movement prediction in world metres. Zero disables prediction.")]
    [SerializeField, Min(0f)] private float maxTargetLead = 6f;
    [SerializeField, Min(0f)] private float grenadeSpin = 8f;
    [Tooltip("Maximum time in flight before a missed grenade detonates. Keep longer than the planned flight time.")]
    [SerializeField, Min(0.1f)] private float safetyFuseSeconds = 4f;

    [Header("Existing Explosion / Optional Audio")]
    [SerializeField, Min(0.01f)] private float explosionVisualScale = 1f;
    [SerializeField, Min(0.1f)] private float explosionVisualLifetime = 3f;
    [SerializeField] private AudioClip launchSound;
    [SerializeField] private AudioClip bounceSound;
    [SerializeField, Range(0f, 1f)] private float launchVolume = 0.8f;

    private CarController car;
    private float nextAttempt;
    private int grenadesRemaining;
    private bool warnedMissingPrefab;
    private readonly Collider[] scanBuffer = new Collider[256];
    private readonly HashSet<Component> seen = new HashSet<Component>();
    private readonly List<Target> targets = new List<Target>(128);

    private struct Target
    {
        public Vector3 point;
        public Vector3 velocity;
        public float distanceSquared;
    }

    private void Awake()
    {
        car = GetComponent<CarController>();
    }

    private void Start()
    {
        ResolveInventory();
    }

    private void ResolveInventory()
    {
        if (inventory != null) return;
        HordeManager manager = HordeManager.Instance;
        if (manager != null && manager.Player != null)
        {
            inventory = manager.Player.GetComponentInParent<PlayerInventory>();
            if (inventory == null)
                inventory = manager.Player.GetComponentInChildren<PlayerInventory>(true);
        }
        if (inventory == null) inventory = FindObjectOfType<PlayerInventory>();
    }

    private void OnDisable()
    {
        CancelVolley();
    }

    private void CancelVolley()
    {
        if (grenadesRemaining <= 0) return;
        grenadesRemaining = 0;
        nextAttempt = Time.time + Mathf.Max(0.1f, fireInterval);
    }

    private void Update()
    {
        if (Time.timeScale <= 0f) return;
        // Check power and run state even between grenades. Interrupted volleys
        // are discarded, not queued up for a burst after repair or EMP recovery.
        HordeManager manager = HordeManager.Instance;
        if (RunDeathSequence.Active || car == null || !car.isActiveAndEnabled ||
            !car.IsVehicleHealthInitialized || car.IsVehicleWrecked ||
            (car.VehicleTurret != null && car.VehicleTurret.UsesPlayerGun && !car.VehicleTurret.HasRider) ||
            (disableDuringEMP && car.IsEmpDisabled) ||
            (manager != null && !manager.IsRunning))
        {
            CancelVolley();
            return;
        }
        if (Time.time < nextAttempt) return;
        // Retry at low frequency when the item is absent or no target exists.
        nextAttempt = Time.time + 0.25f;
        ResolveInventory();
        int stacks = inventory != null ? inventory.GetStacksByName(itemName) : 0;
        if (stacks <= 0)
        {
            CancelVolley();
            return;
        }

        GameObject blast = explosionPrefab;
        if (blast == null && car.AssignedRadio != null)
            blast = car.AssignedRadio.airstrikeExplosion;
        if (grenadePrefab == null || blast == null)
        {
            if (!warnedMissingPrefab)
            {
                warnedMissingPrefab = true;
                Debug.LogWarning("CarGrenadeLauncher: assign the existing grenade and explosion prefabs.", this);
            }
            CancelVolley();
            return;
        }
        warnedMissingPrefab = false;

        // The muzzle is only a spawn position: never change the normal turret's aim.
        Transform source = launchOrigin;
        if (source == null && car.VehicleTurret != null)
            source = car.VehicleTurret.GunVisual != null
                ? car.VehicleTurret.GunVisual : car.VehicleTurret.transform;
        Vector3 origin = source != null ? source.position : car.transform.position + Vector3.up * 2f;
        if (launchOrigin == null) origin += Vector3.up * 0.25f;

        // Reacquire on every shot so a dead or moved enemy does not waste the rest
        // of a volley. If no target remains, finish the volley early.
        if (!TryChooseTarget(origin, out Vector3 destination, out float flightTime))
        {
            CancelVolley();
            return;
        }
        // Snapshot the stack count once per volley. Acquisitions during the
        // volley increase the next volley, not the current one.
        if (grenadesRemaining <= 0) grenadesRemaining = stacks;
        grenadesRemaining--;
        nextAttempt = Time.time + (grenadesRemaining > 0
            ? Mathf.Max(0.01f, grenadeInterval)
            : Mathf.Max(0.1f, fireInterval));
        Launch(origin, destination, flightTime, blast);
    }

    private bool TryChooseTarget(Vector3 origin, out Vector3 destination, out float flightTime)
    {
        destination = origin;
        flightTime = Mathf.Max(0.1f, nearFlightTime);
        float range = Mathf.Max(0.5f, detectionRange);
        Vector3 centre = car.transform.position;
        int count = Physics.OverlapSphereNonAlloc(centre, range, scanBuffer,
            enemyLayers, QueryTriggerInteraction.Ignore);
        Collider[] hits = scanBuffer;
        // Don't silently miss targets if a dense horde fills the reusable buffer.
        if (count == scanBuffer.Length)
        {
            hits = Physics.OverlapSphere(centre, range, enemyLayers, QueryTriggerInteraction.Ignore);
            count = hits.Length;
        }

        targets.Clear();
        seen.Clear();
        for (int i = 0; i < count; i++)
        {
            Collider hit = hits[i];
            if (hit == null || !hit.enabled || !hit.gameObject.activeInHierarchy) continue;
            Component candidate;
            HordeEnemy enemy = hit.GetComponentInParent<HordeEnemy>();
            Vector3 point;
            if (enemy != null)
            {
                if (enemy.IsDead || !enemy.isActiveAndEnabled) continue;
                candidate = enemy;
                // The root capsule is the usual damageable centre (including flying enemies).
                CapsuleCollider capsule = enemy.GetComponent<CapsuleCollider>();
                point = capsule != null && capsule.enabled ? capsule.bounds.center : hit.bounds.center;
            }
            else
            {
                DestructibleEnemyStructure structure = hit.GetComponentInParent<DestructibleEnemyStructure>();
                if (structure == null || !structure.IsTargetable) continue;
                candidate = structure;
                point = structure.GetAimPosition(origin);
            }
            float distanceSquared = (point - centre).sqrMagnitude;
            if (distanceSquared > range * range || !seen.Add(candidate)) continue;
            Rigidbody body = hit.attachedRigidbody;
            targets.Add(new Target
            {
                point = point,
                velocity = body != null ? body.velocity : Vector3.zero,
                distanceSquared = distanceSquared
            });
        }
        if (targets.Count == 0) return false;

        // Prefer a cluster to a lone enemy. At most 24 sampled candidate centres,
        // plus the nearest one; only runs when a grenade is ready, not each frame.
        int nearest = 0;
        for (int i = 1; i < targets.Count; i++)
            if (targets[i].distanceSquared < targets[nearest].distanceSquared) nearest = i;
        int best = nearest;
        float radiusSquared = Mathf.Max(0.1f, explosionRadius) * Mathf.Max(0.1f, explosionRadius);
        int bestCount = CountNeighbours(nearest, radiusSquared);
        int samples = Mathf.Min(24, targets.Count);
        for (int i = 0; i < samples; i++)
        {
            int index = i * targets.Count / samples;
            if (index == nearest) continue;
            int nearby = CountNeighbours(index, radiusSquared);
            if (nearby > bestCount || (nearby == bestCount && targets[index].distanceSquared < targets[best].distanceSquared))
            {
                best = index;
                bestCount = nearby;
            }
        }

        Target target = targets[best];
        float near = Mathf.Max(0.1f, nearFlightTime);
        float far = Mathf.Max(near, farFlightTime);
        flightTime = Mathf.Lerp(near, far, Mathf.Clamp01(Mathf.Sqrt(target.distanceSquared) / range));
        Vector3 lead = Vector3.ClampMagnitude(target.velocity * flightTime, Mathf.Max(0f, maxTargetLead));
        destination = target.point + lead;
        return true;
    }

    private int CountNeighbours(int index, float radiusSquared)
    {
        int count = 0;
        Vector3 point = targets[index].point;
        for (int i = 0; i < targets.Count; i++)
            if ((targets[i].point - point).sqrMagnitude <= radiusSquared) count++;
        return count;
    }

    private void Launch(Vector3 origin, Vector3 destination, float flightTime, GameObject blast)
    {
        // Solve p(t) = p0 + v0*t + 0.5*g*t^2. No car velocity is added:
        // the intended impact position is already expressed in world space.
        Vector3 velocity = (destination - origin - 0.5f * Physics.gravity * flightTime * flightTime) / flightTime;
        Quaternion rotation = velocity.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(velocity.normalized) : Quaternion.identity;
        GameObject grenade = Instantiate(grenadePrefab, origin, rotation);
        if (!grenade.activeSelf) grenade.SetActive(true);
        Rigidbody body = grenade.GetComponent<Rigidbody>();
        if (body == null) body = grenade.AddComponent<Rigidbody>();
        Collider[] projectileColliders = grenade.GetComponentsInChildren<Collider>(true);
        if (projectileColliders.Length == 0)
        {
            SphereCollider fallback = grenade.AddComponent<SphereCollider>();
            fallback.radius = 0.13f;
            projectileColliders = new Collider[] { fallback };
        }

        // Ignore the firing vehicle and the player even if they are currently on foot.
        IgnoreOwner(projectileColliders, car.GetComponentsInChildren<Collider>(true));
        if (inventory != null)
        {
            PlayerStats player = inventory.GetComponentInParent<PlayerStats>();
            Transform playerRoot = player != null ? player.transform : inventory.transform;
            IgnoreOwner(projectileColliders, playerRoot.GetComponentsInChildren<Collider>(true));
        }

        GrenadeProjectile projectile = grenade.GetComponent<GrenadeProjectile>();
        if (projectile == null) projectile = grenade.AddComponent<GrenadeProjectile>();
        // Keep the planned flight time for ballistics only. The existing grenade
        // owns the safety fuse and the one-shot damage/VFX guard.
        projectile.enabled = true;
        float size = 1f;
        const PlayerStatToModify radiusStat = PlayerStatToModify.GrenadeExplosionRadius;
        if (inventory != null && inventory.TryGetPlayerStatValue(radiusStat, out float radius))
        {
            float initialRadius = inventory.PlayerModifiers(radiusStat, radius).baseValue;
            if (initialRadius > 0f) size = radius / initialRadius;
        }
        projectile.Arm(blast, GrenadeDamage, Mathf.Max(0.1f, explosionRadius * size),
            Mathf.Max(0f, explosionKnockback), Mathf.Max(0.01f, explosionVisualScale * size),
            Mathf.Max(0.1f, explosionVisualLifetime), Mathf.Max(0.1f, safetyFuseSeconds), bounceSound,
            attacker: inventory, grenadePrefab: grenadePrefab, fromCar: true);
        // Added to this instance only: the shared player grenade prefab is unchanged.
        CarGrenadeImpact impact = grenade.GetComponent<CarGrenadeImpact>();
        if (impact == null) impact = grenade.AddComponent<CarGrenadeImpact>();
        impact.Initialize(projectile);
        body.isKinematic = false;
        body.useGravity = true;
        body.drag = 0f;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.velocity = velocity;
        body.angularVelocity = Random.onUnitSphere * Mathf.Max(0f, grenadeSpin);
        body.WakeUp();
        if (launchSound != null)
            AudioManager.Play3D(launchSound, origin, launchVolume, 1, 1, 80);
    }

    private static void IgnoreOwner(Collider[] projectile, Collider[] owner)
    {
        foreach (Collider a in projectile)
        {
            if (a == null || !a.enabled || !a.gameObject.activeInHierarchy) continue;
            foreach (Collider b in owner)
                if (b != null && b != a && b.enabled && b.gameObject.activeInHierarchy)
                    Physics.IgnoreCollision(a, b, true);
        }
    }
}
