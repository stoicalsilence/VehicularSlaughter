using System;
using UnityEngine;

/// <summary>
/// Runtime upgrade values belonging to one vehicle instance.
/// Put this on the car root. Child systems such as TurretGun can find it
/// with GetComponentInParent<CarStats>().
/// </summary>
[DisallowMultipleComponent]
public sealed class CarStats : MonoBehaviour
{
    [Header("Driving")]
    [SerializeField, Min(0)] public int maxSpeed = 130;
    [SerializeField, Min(0)] public int maxReverseSpeed = 65;
    [SerializeField, Min(0)] public int accelerationMultiplier = 10;
    [Tooltip("Extra low-speed acceleration in m/s². Use flat item bonuses when starting at zero.")]
    [Min(0f)] public float launchAcceleration;
    [Min(1f)] public float launchFadeSpeedKph = 65f;
    [Tooltip("Limit the extra acceleration from large item stacks so the car stays controllable.")]
    [Min(1f)] public float maxLaunchAcceleration = 20f;
    [Min(0f)] public float lootGoblinAccelerationPerCrate = 4f;
    [Tooltip("Multiplier on the wheels' forward and sideways friction stiffness at run start.")]
    [Min(0.01f)] public float groundGrip = 1f;
    [Tooltip("Resists the rear sliding sideways at speed. Zero keeps normal handling. Disabled during handbrake drifts.")]
    [Range(0f, 1f)] public float stabilityAssist = 0f;

    // Keep early pickups at full strength, then approach the limit gradually.
    public float EffectiveLaunchAcceleration => LaunchAccelerationFor(launchAcceleration);

    internal float LaunchAccelerationFor(float value)
    {
        float half = Mathf.Max(1f, maxLaunchAcceleration) * .5f;
        if (value <= half) return Mathf.Max(0f, value);
        return half * (2f - half / value);
    }

    [SerializeField, Min(0)] public int maxSteeringAngle = 45;
    [SerializeField, Min(0.01f)] public float steeringSpeed = 1f;
    [Tooltip("Extra front axle turning force, fading in from 40 to 90 km/h. Zero keeps normal handling.")]
    [Range(0f, 1f)] public float highSpeedSteering = 0f;
    [Tooltip("Extra braking in metres per second squared when driving against the current direction of travel.")]
    [Min(0f)] public float counterAcceleration = 14f;
    [SerializeField, Min(0)] public int brakeForce = 390;
    [SerializeField, Min(0)] public int decelerationMultiplier = 1;
    [SerializeField, Min(1)] public int handbrakeDriftMultiplier = 10;

    [Header("Durability and Enemy Impacts")]
    [SerializeField, Min(1f)] public float maxVehicleHealth = 100f;
    [SerializeField, Min(0f)] public float minimumRunOverSpeedKmh = 18f;
    [SerializeField, Min(1f)] public float maximumImpactSpeedKmh = 70f;
    [SerializeField, Min(0f)] public float minimumEnemyDamage = 15f;
    [SerializeField, Min(0f)] public float maximumEnemyDamage = 44f;
    [SerializeField, Min(0f)] public float minimumEnemyKnockback = 2f;
    [SerializeField, Min(0f)] public float maximumEnemyKnockback = 9f;
    [SerializeField, Min(0f)] public float minimumVehicleDamagePerHit = 1f;
    [SerializeField, Min(0f)] public float maximumVehicleDamagePerHit = 10f;
    [SerializeField, Min(0.05f)] public float enemyContactDamageCooldown = 1f;
    [SerializeField, Min(0f)] public float vehicleThornsDamage = 5f;
    [Tooltip("Fraction of vehicle thorns added after ram multipliers. Retaliation uses full thorns.")]
    [Range(0f, 1f)] public float ramThornsFraction = .3f;
    [SerializeField, Range(0f, 1f)] public float damageTakenMultiplier = 1f;
    [SerializeField, Min(0f)] public float carExplosionDamage = 100f;
    [SerializeField, Min(0f)] public float carExplosionDamageRange = 15f;

    [Header("Mounted Turret")]
    [SerializeField, Min(0f)] public float turretDamagePerShot = 10f;
    [SerializeField, Min(1)] public int turretPelletsPerShot = 1;
    [SerializeField, Min(0f)] public float turretKnockbackForce = 5f;
    [SerializeField, Min(0.01f)] public float turretFireRate = 6f;
    [SerializeField, Range(0f, 20f)] public float turretAccuracySpreadDegrees = 1.25f;
    [SerializeField, Min(0f)] public float turretCriticalChance = 0f;
    [SerializeField, Min(1f)] public float turretCriticalDamageMultiplier = 2f;
    [SerializeField, Min(1)] public int turretMagazineSize = 30;
    [SerializeField, Min(0.01f)] public float turretReloadTime = 2.2f;
    [SerializeField, Min(0f)] public float turretDetectionRange = 20f;
    [SerializeField, Min(0.1f)] public float turretMaxShotDistance = 40f;

    /// <summary>Raised when max vehicle health changes. Arguments are old max and new max.</summary>
    public event Action<float, float> MaxVehicleHealthChanged;

    public float MaxVehicleHealth
    {
        get => maxVehicleHealth;
        set
        {
            float oldValue = maxVehicleHealth;
            maxVehicleHealth = Mathf.Max(1f, value);
            if (!Mathf.Approximately(oldValue, maxVehicleHealth))
                MaxVehicleHealthChanged?.Invoke(oldValue, maxVehicleHealth);
        }
    }

    private void Awake()
    {
        ClampSerializedValues();
    }

    private void OnValidate()
    {
        ClampSerializedValues();
    }

    private void ClampSerializedValues()
    {
        maxSpeed = Mathf.Max(0, maxSpeed);
        maxReverseSpeed = Mathf.Max(0, maxReverseSpeed);
        accelerationMultiplier = Mathf.Max(0, accelerationMultiplier);
        groundGrip = Mathf.Max(0.01f, groundGrip);
        stabilityAssist = Mathf.Clamp01(stabilityAssist);
        maxSteeringAngle = Mathf.Max(0, maxSteeringAngle);
        steeringSpeed = Mathf.Max(0.01f, steeringSpeed);
        highSpeedSteering = Mathf.Clamp01(highSpeedSteering);
        counterAcceleration = Mathf.Max(0f, counterAcceleration);
        brakeForce = Mathf.Max(0, brakeForce);
        decelerationMultiplier = Mathf.Max(0, decelerationMultiplier);
        handbrakeDriftMultiplier = Mathf.Max(1, handbrakeDriftMultiplier);

        maxVehicleHealth = Mathf.Max(1f, maxVehicleHealth);
        minimumRunOverSpeedKmh = Mathf.Max(0f, minimumRunOverSpeedKmh);
        maximumImpactSpeedKmh = Mathf.Max(1f, maximumImpactSpeedKmh);
        minimumEnemyDamage = Mathf.Max(0f, minimumEnemyDamage);
        maximumEnemyDamage = Mathf.Max(0f, maximumEnemyDamage);
        minimumEnemyKnockback = Mathf.Max(0f, minimumEnemyKnockback);
        maximumEnemyKnockback = Mathf.Max(0f, maximumEnemyKnockback);
        minimumVehicleDamagePerHit = Mathf.Max(0f, minimumVehicleDamagePerHit);
        maximumVehicleDamagePerHit = Mathf.Max(0f, maximumVehicleDamagePerHit);
        enemyContactDamageCooldown = Mathf.Max(0.05f, enemyContactDamageCooldown);
        vehicleThornsDamage = Mathf.Max(0f, vehicleThornsDamage);
        damageTakenMultiplier = Mathf.Clamp01(damageTakenMultiplier);

        turretDamagePerShot = Mathf.Max(0f, turretDamagePerShot);
        turretPelletsPerShot = Mathf.Max(1, turretPelletsPerShot);
        turretKnockbackForce = Mathf.Max(0f, turretKnockbackForce);
        turretFireRate = Mathf.Max(0.01f, turretFireRate);
        turretAccuracySpreadDegrees = Mathf.Clamp(turretAccuracySpreadDegrees, 0f, 20f);
        turretCriticalChance = Mathf.Max(0f, turretCriticalChance);
        turretCriticalDamageMultiplier = Mathf.Max(1f, turretCriticalDamageMultiplier);
        turretMagazineSize = Mathf.Max(1, turretMagazineSize);
        turretReloadTime = Mathf.Max(0.01f, turretReloadTime);
        turretDetectionRange = Mathf.Max(0f, turretDetectionRange);
        turretMaxShotDistance = Mathf.Max(0.1f, turretMaxShotDistance);
    }
}
