using System;
using UnityEngine;

/// <summary>Stationary hostile target. Not a HordeEnemy; never occupies an enemy-pool slot.</summary>
[DisallowMultipleComponent]
public sealed class DestructibleEnemyStructure : MonoBehaviour, ITurretDamageable
{
    [Header("Durability")]
    [SerializeField, Min(1f)] private float maxHealth = 600f;
    [SerializeField, Min(0f)] private float directDamageMultiplier = 1f;
    [SerializeField] private bool scaleHealthWithThreat = true;
    [SerializeField, Min(0f)] private float xpReward = 150f;
    [SerializeField] private GameObject rewardCratePrefab;
    [SerializeField, Range(0f, 1f)] private float crateChance = 0.5f;
    [Header("Targeting")]
    [Tooltip("Inside a solid damage collider, at a height the turret can aim at. Empty = nearest collider centre.")]
    [SerializeField] private Transform aimPoint;
    [Tooltip("Above the tower silhouette. Empty = automatically use highest solid collider + padding.")]
    [SerializeField] private Transform markPoint;
    [SerializeField, Min(0f)] private float markPadding = 1.2f;
    [Header("Presentation")]
    [SerializeField] private GameObject destructionEffect;
    [SerializeField, Min(0.1f)] private float destructionEffectLifetime = 6f;
    [SerializeField, Min(0.01f)] private float destructionEffectScale = 1f;
    [SerializeField] private AudioClip destructionSound;
    [SerializeField] private AudioClip hitSound;
    [SerializeField] private bool showDamageNumbers = true;
    [Tooltip("Vertical lift of the floating damage number in world metres.")]
    [SerializeField, Min(0f)] private float damageNumberHeightOffset = .5f;
    [Tooltip("Push the damage number towards the active camera, in world metres. Zero restores the original position.")]
    [SerializeField, Min(0f)] private float damageNumberCameraOffset = .9f;
    [SerializeField] private bool showWorldHealthBar = true;
    [SerializeField] private Sprite compassIcon;
    [SerializeField] private Color compassColor = new Color(1f, .72f, .25f);
    [SerializeField] private int compassPriority = 45;

    private Collider[] solidColliders;
    private float currentHealth, effectiveHealth, nextHitSound;
    private float hitVolume = .7f, hitInterval = .12f, hitRange = 80f;
    private bool dead, initialized;
    private HordeManager horde;
    private StructureHealthBar healthBar;
    private PlayerVehicleInteractor damageNumberView;
    private ChariotPatrol chariot;
    internal MultipartBoss Boss { get; private set; }
    public float CurrentHealth => currentHealth;
    public float MaxHealth => initialized ? effectiveHealth : Mathf.Max(1f, maxHealth);
    public bool IsDead => dead;
    public bool IsEmplacement => chariot == null && GetComponentInParent<RunBoss>() == null;
    public bool IsTargetable => !dead && isActiveAndEnabled && gameObject.activeInHierarchy;
    public event Action<DestructibleEnemyStructure> TargetInvalidated;
    public event Action<DestructibleEnemyStructure> DestroyedByDamage;
    public event Action<float> HealthLost;
    public event Action<Vector3, float> KnockbackReceived;
    public Vector3 MarkPosition => markPoint != null ? markPoint.position : GetTopPosition(markPadding);
    public Vector3 HealthBarPosition => GetHealthBarPosition(.35f);
    public Vector3 GetHealthBarPosition(float padding) => GetTopPosition(Mathf.Max(0f, padding));
    public bool HasSolidCollider
    {
        get
        {
            foreach (Collider c in GetComponentsInChildren<Collider>(true))
                if (c != null && c.enabled && !c.isTrigger && c.gameObject.activeSelf) return true;
            return false;
        }
    }
    private void Awake()
    {
        chariot = GetComponent<ChariotPatrol>();
        solidColliders = GetComponentsInChildren<Collider>(true);
        effectiveHealth = Mathf.Max(1f, maxHealth);
        currentHealth = effectiveHealth;
    }
    internal void InitializeBossPart(MultipartBoss boss, HordeManager manager, float scale, bool primary = false)
    {
        Boss = boss;
        if (primary)
        {
            maxHealth = boss.maxHealth;
            directDamageMultiplier = boss.primaryDamageMultiplier;
        }
        hitSound = boss.damageTakenSound;
        hitVolume = boss.hitSoundVolume;
        hitInterval = boss.hitSoundInterval;
        hitRange = boss.hitSoundRange;
        Initialize(manager, scale, false);
    }

    // Called immediately after runtime terrain placement, before the next Update.
    public void Initialize(HordeManager manager, float healthMultiplier = 1f, bool applyThreat = true)
    {
        if (initialized) return;
        horde = manager;
        damageNumberView = FindObjectOfType<PlayerVehicleInteractor>();
        float threat = applyThreat && scaleHealthWithThreat && horde != null ? Mathf.Max(1f, horde.EnemyHealthMultiplier) : 1f;
        effectiveHealth = Mathf.Max(1f, maxHealth * healthMultiplier * threat);
        currentHealth = effectiveHealth;
        initialized = true;
        if (showWorldHealthBar)
        {
            healthBar = GetComponent<StructureHealthBar>();
            if (healthBar == null) healthBar = gameObject.AddComponent<StructureHealthBar>();
            healthBar.Initialize(this);
        }
        var marker = GetComponent<HUDCompassMarker>();
        if (marker == null && compassIcon != null) marker = gameObject.AddComponent<HUDCompassMarker>();
        if (marker != null && compassIcon != null)
        {
            marker.icon = compassIcon;
            marker.tint = compassColor;
            marker.priority = compassPriority;
            marker.maximumDistance = 0f;
            marker.hideWhileDriving = false;
        }
    }
    private Vector3 GetTopPosition(float padding)
    {
        // Cache collider references, not bounds: the rotating head can move.
        float y = transform.position.y;
        if (solidColliders != null)
            foreach (Collider c in solidColliders)
                if (c != null && c.enabled && !c.isTrigger && c.gameObject.activeInHierarchy)
                    y = Mathf.Max(y, c.bounds.max.y);
        return new Vector3(transform.position.x, y + padding, transform.position.z);
    }
    public Vector3 GetAimPosition(Vector3 origin)
    {
        if (aimPoint != null) return aimPoint.position;
        float best = float.PositiveInfinity;
        Vector3 result = transform.position + Vector3.up;
        if (solidColliders != null)
            foreach (Collider c in solidColliders)
            {
                if (c == null || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
                float d = (c.ClosestPoint(origin) - origin).sqrMagnitude;
                if (d >= best) continue;
                best = d;
                result = c.bounds.center;
            }
        return result;
    }
    public void TakeDamage(float damage, int criticalHits) => ApplyDamage(damage, GetAimPosition(transform.position), criticalHits);
    public void TakeDamage(float damage, Vector3 impactPosition, float knockbackForce, int criticalHits)
    {
        if (!IsTargetable || damage <= 0f || float.IsNaN(damage) || float.IsInfinity(damage)) return;
        ApplyDamage(damage, impactPosition, criticalHits);
        if (chariot != null && IsTargetable && knockbackForce > 0f)
            chariot.ReceiveKnockback(impactPosition, knockbackForce);
        if (IsTargetable && knockbackForce > 0f)
            KnockbackReceived?.Invoke(impactPosition, knockbackForce);
    }
    // Linked parts already showed a hit number and must not inherit the core's weak spot bonus.
    internal void TransferDamage(float damage) => ApplyDamage(damage, transform.position, 0, true);

    private void ApplyDamage(float damage, Vector3 point, int criticalHits, bool transferred = false)
    {
        if (!transferred) damage *= directDamageMultiplier;
        // A submerged head drops turret locks by disabling this component. Its
        // exposed segments can still transfer damage until the whole boss dies.
        if (dead || !gameObject.activeInHierarchy || (!transferred && !enabled) ||
            damage <= 0f || float.IsNaN(damage) || float.IsInfinity(damage)) return;
        float lost = Mathf.Min(currentHealth, damage);
        currentHealth = Mathf.Max(0f, currentHealth - damage);
        bool lethal = currentHealth <= 0f;
        if (!transferred && showDamageNumbers) DamageNumberPool.ShowDamage(GetDamageNumberPosition(point), damage, MaxHealth, lethal, criticalHits);
        HealthLost?.Invoke(lost);
        if (lethal) { Die(); return; }
        if (!transferred && hitSound != null && hitVolume > 0 && Time.time >= nextHitSound)
        {
            nextHitSound = Time.time + hitInterval;
            AudioManager.Play3D(hitSound, point, hitVolume, 1, 1, hitRange);
        }
    }
    private Vector3 GetDamageNumberPosition(Vector3 impact)
    {
        Vector3 position = impact + Vector3.up * Mathf.Max(0f, damageNumberHeightOffset);
        float offset = Mathf.Max(0f, damageNumberCameraOffset);
        if (offset <= 0f) return position;
        Camera cam = damageNumberView != null ? damageNumberView.ActiveViewCamera : null;
        if (cam == null || !cam.isActiveAndEnabled) cam = Camera.main;
        if (cam == null || !cam.isActiveAndEnabled) return position;
        Vector3 origin = cam.transform.position;
        Vector3 delta = position - origin;
        float distance = delta.magnitude;
        if (distance <= .001f) return position;
        Vector3 direction = delta / distance;
        float nearest = distance;
        // If a raised impact or explosion centre lies inside/behind our own
        // geometry, place the number in front of the nearest visible surface.
        // Only query this structure's cached colliders, never the entire horde.
        Ray ray = new Ray(origin, direction);
        if (solidColliders != null)
            foreach (Collider col in solidColliders)
            {
                if (col == null || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy) continue;
                if (col.Raycast(ray, out RaycastHit hit, nearest)) nearest = hit.distance;
            }
        float depth = Vector3.Dot(direction, cam.transform.forward);
        if (depth <= .001f) return position;
        float nearDistance = (cam.nearClipPlane + .1f) / depth;
        // Do not pull numbers through the camera's near clipping plane.
        if (nearest <= nearDistance) return position;
        return origin + direction * Mathf.Max(nearDistance, nearest - offset);
    }
    private void Die()
    {
        if (dead) return;
        dead = true; // Guard nested explosions and duplicate hits before any callbacks.
        Vector3 position = transform.position;
        Vector3 blast = GetAimPosition(position);
        // Stop laser, compass, colliders and health bar immediately, not at end of frame.
        // OnDisable also invalidates the mark, before any reward callback.
        gameObject.SetActive(false);
        try
        {
            DestroyedByDamage?.Invoke(this);
            if (horde != null && horde.TarotXP != null && xpReward > 0f)
                horde.TarotXP.Spawn(position + Vector3.up * .5f, xpReward);
            if (rewardCratePrefab != null && UnityEngine.Random.value < crateChance * RunChallenge.CrateDropRate)
                Instantiate(rewardCratePrefab, position + Vector3.up * .25f, Quaternion.identity);
            if (destructionSound != null) AudioManager.Play3D(destructionSound, position, 1f, 1, 1, 150);
            if (destructionEffect != null)
                ExplosionUtility.Explode(destructionEffect, position, blast, 0f, 0f, 0f, destructionEffectScale, destructionEffectLifetime);
            else SolarLaserVisual.SpawnDestruction(blast);
        }
        finally { Destroy(gameObject); }
    }
    // No drops or kill notifications when a run ends or a distant tower relocates.
    public void Retire()
    {
        gameObject.SetActive(false);
        Destroy(gameObject);
    }
    private void OnDisable() => TargetInvalidated?.Invoke(this);
}
