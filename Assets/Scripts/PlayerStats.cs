using System;
using UnityEngine;

/// <summary>
/// Runtime upgrade values belonging to one player instance.
/// Put this on the player root. Components on child objects can find it
/// with GetComponentInParent<PlayerStats>().
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerStats : MonoBehaviour
{
    [Header("Survivability")]
    [SerializeField, Min(1f)] private float maxHealth = 100f;
    [SerializeField, Min(0f)] public float damageCooldown = 0.75f;
    [SerializeField, Min(0f)] public float thornsDamage = 5f;
    [SerializeField, Min(0f)] public float hpRegeneration = 0f;
    [SerializeField, Range(0f, 1f)] public float damageTakenMultiplier = 1f;

    [Header("Movement")]
    [SerializeField, Min(0f)] public float groundMoveSpeed = 7f;
    [SerializeField, Min(0f)] public float groundAcceleration = 14f;
    [SerializeField, Min(0f)] public float groundDeceleration = 10f;
    [SerializeField, Min(0f)] public float airMoveSpeed = 7f;
    [SerializeField, Min(0f)] public float airAcceleration = 2f;
    [SerializeField, Min(0f)] public float airDeceleration = 2f;
    [SerializeField, Min(0f)] public float strafeMaxSpeed = 1f;
    [SerializeField, Min(0f)] public float strafeAcceleration = 15f;
    [SerializeField, Min(0f)] public float strafeDeceleration = 15f;
    [SerializeField, Min(0f)] public float friction = 6f;
    [SerializeField, Min(0f)] public float gravity = 20f;
    [SerializeField, Min(0f)] public float jumpForce = 8f;
    [SerializeField, Min(0f)] public float airControl = 0.3f;

    [Header("Weapon")]
    [SerializeField, Min(0f)] public float gunDamagePerPellet = 10f;
    [SerializeField, Min(1)] public int gunPelletsPerShot = 1;
    [SerializeField, Min(0f)] public float gunKnockbackForce = 5f;
    [SerializeField, Min(0f)] public float gunFireRate = 6f;
    public float FlatFireRateItemMultiplier { get; internal set; } = 1f;
    public PlayerGunProfile WeaponProfile { get; internal set; }
    public float MagazineRewardMultiplier { get; internal set; } = 1f;
    [SerializeField, Range(0f, 30f)] public float gunAccuracySpreadDegrees = 1.25f;
    [SerializeField, Min(0f)] public float gunCriticalChance = 0f;
    [SerializeField, Min(1f)] public float gunCriticalDamageMultiplier = 2f;
    [SerializeField, Min(1)] public int gunMagazineSize = 30;
    [SerializeField, Min(0.01f)] public float gunReloadDuration = 2.2f;
    [SerializeField, Min(0.1f)] public float gunMaxShotDistance = 60f;
    [SerializeField, Min(0f)] public float pierces = 0f;

    [Header("Grenades")]
    [Tooltip("Maximum number of grenades the player may store. Zero disables grenades.")]
    [SerializeField, Min(0)] public int grenadeCapacity = 2;
    [Tooltip("Seconds to restore ONE grenade. Multiple missing grenades recharge sequentially.")]
    [SerializeField, Min(0.01f)] public float grenadeRechargeSeconds = 30f;
    [Tooltip("Explosion damage passed to ExplosionUtility.")]
    [SerializeField, Min(0f)] public float grenadeDamage = 75f;
    [Tooltip("Damage radius in world units (not the visual-effect size).")]
    [SerializeField, Min(0f)] public float grenadeExplosionRadius = 6f;
    [SerializeField, Min(0f)] public float grenadeKnockbackForce = 8f;
    [Tooltip("Initial throw velocity in world units per second.")]
    [SerializeField, Min(0.1f)] public float grenadeThrowSpeed = 14f;
    [Tooltip("Seconds after release until detonation, including flight/bounces.")]
    [SerializeField, Min(0.1f)] public float grenadeFuseSeconds = 2.2f;

    [Header("Misc")]
    [SerializeField, Min(0f)] public float itemLuck = 0f;
    [SerializeField, Min(1f)] public float xpGain = 1f;

    [Header("Difficulty")]
    [Tooltip("1 = 100% difficulty. 1.25 = 125%. Read by HordeManager.")]
    [SerializeField, Min(RunLoadout.MinDifficulty)] public float difficulty = 1f;

    [Header("Radio")]
    public float radioChargeRate = 0.275f;
    public float radioRepositionCooldown = 10f;
    public float radioRespawnCooldown = 20f;
    public float radioAirstrikeCooldown = 60f;
    public float radioAirstrikeDelay = 3f;
    public float radioAirstrikeScale = 2f;
    public float radioAirstrikeDamage = 100f;
    public float radioAirstrikeDamageMultiplier = 1f;

    /// <summary>Raised when max health changes. Arguments are old max and new max.</summary>
    public event Action<float, float> MaxHealthChanged;

    public float MaxHealth
    {
        get => maxHealth;
        set
        {
            float oldValue = maxHealth;
            maxHealth = Mathf.Max(1f, value);
            if (!Mathf.Approximately(oldValue, maxHealth))
                MaxHealthChanged?.Invoke(oldValue, maxHealth);
        }
    }

    private void Awake()
    {
        // Direct scene play keeps the Inspector value. A confirmed standard loadout supplies the starting threat.
        if (RunLoadout.Weapon != null && RunChallenge.Active == ChallengeId.Standard)
            difficulty = RunLoadout.DifficultyPercent * .01f;
        ClampSerializedValues();
    }

    private void OnValidate()
    {
        ClampSerializedValues();
    }

    private void ClampSerializedValues()
    {
        maxHealth = Mathf.Max(1f, maxHealth);
        damageCooldown = Mathf.Max(0f, damageCooldown);
        thornsDamage = Mathf.Max(0f, thornsDamage);
        hpRegeneration = Mathf.Max(0f, hpRegeneration);
        damageTakenMultiplier = Mathf.Clamp01(damageTakenMultiplier);

        groundMoveSpeed = Mathf.Max(0f, groundMoveSpeed);
        groundAcceleration = Mathf.Max(0f, groundAcceleration);
        groundDeceleration = Mathf.Max(0f, groundDeceleration);
        airMoveSpeed = Mathf.Max(0f, airMoveSpeed);
        airAcceleration = Mathf.Max(0f, airAcceleration);
        airDeceleration = Mathf.Max(0f, airDeceleration);
        strafeMaxSpeed = Mathf.Max(0f, strafeMaxSpeed);
        strafeAcceleration = Mathf.Max(0f, strafeAcceleration);
        strafeDeceleration = Mathf.Max(0f, strafeDeceleration);
        friction = Mathf.Max(0f, friction);
        gravity = Mathf.Max(0f, gravity);
        jumpForce = Mathf.Max(0f, jumpForce);
        airControl = Mathf.Max(0f, airControl);

        gunDamagePerPellet = Mathf.Max(0f, gunDamagePerPellet);
        gunPelletsPerShot = Mathf.Max(1, gunPelletsPerShot);
        gunKnockbackForce = Mathf.Max(0f, gunKnockbackForce);
        gunFireRate = Mathf.Max(0.01f, gunFireRate);
        gunAccuracySpreadDegrees = Mathf.Clamp(gunAccuracySpreadDegrees, 0f, 30f);
        gunCriticalChance = Mathf.Max(0f, gunCriticalChance);
        gunCriticalDamageMultiplier = Mathf.Max(1f, gunCriticalDamageMultiplier);
        gunMagazineSize = Mathf.Max(1, gunMagazineSize);
        gunReloadDuration = Mathf.Max(0.01f, gunReloadDuration);
        gunMaxShotDistance = Mathf.Max(0.1f, gunMaxShotDistance);

        grenadeCapacity = Mathf.Max(0, grenadeCapacity);
        grenadeRechargeSeconds = Mathf.Max(0.01f, grenadeRechargeSeconds);
        grenadeDamage = Mathf.Max(0f, grenadeDamage);
        grenadeExplosionRadius = Mathf.Max(0f, grenadeExplosionRadius);
        grenadeKnockbackForce = Mathf.Max(0f, grenadeKnockbackForce);
        grenadeThrowSpeed = Mathf.Max(0.1f, grenadeThrowSpeed);
        grenadeFuseSeconds = Mathf.Max(0.1f, grenadeFuseSeconds);

        itemLuck = Mathf.Max(0f, itemLuck);
        xpGain = Mathf.Max(1f, xpGain);
        difficulty = float.IsNaN(difficulty) || float.IsInfinity(difficulty) ? 1f : Mathf.Max(RunLoadout.MinDifficulty, difficulty);

        radioChargeRate = Mathf.Max(0.01f, radioChargeRate);
        radioRepositionCooldown = Mathf.Max(0f, radioRepositionCooldown);
        radioRespawnCooldown = Mathf.Max(0f, radioRespawnCooldown);
        radioAirstrikeCooldown = Mathf.Max(0f, radioAirstrikeCooldown);
        radioAirstrikeDelay = Mathf.Max(0f, radioAirstrikeDelay);
        radioAirstrikeScale = Mathf.Max(1f, radioAirstrikeScale);
        radioAirstrikeDamage = Mathf.Max(0f, radioAirstrikeDamage);
        radioAirstrikeDamageMultiplier = Mathf.Max(0f, radioAirstrikeDamageMultiplier);
    }
}
