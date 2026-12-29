using System.Collections.Generic;
using UnityEngine;

/// <summary>A boss from the run's pool, used by the finale and The Emperor.</summary>
public abstract class RunBoss : MonoBehaviour
{
    public abstract string DisplayName { get; }
    // The primary damage target owns the scaled encounter HP, including transferred hits.
    internal abstract DestructibleEnemyStructure HealthPool { get; }
    public float HealthFraction
    {
        get
        {
            var pool = HealthPool;
            return IsDefeated || !pool ? 0f : Mathf.Clamp01(pool.CurrentHealth / pool.MaxHealth);
        }
    }
    public abstract bool IsDefeated { get; }
    public abstract bool IsFinished { get; }
    public virtual Transform AutomaticTarget => null;
    public virtual Transform TargetFrom(Vector3 origin, float range) => AutomaticTarget;
    public abstract bool TryInitialize(HordeManager manager, PlayerHealth player, float healthMultiplier, float damageMultiplier);
    public abstract void ManagedTick(float dt);
    public abstract void Abort();
}

// Shared callbacks for streamed tracers and guided, interceptable shells.
public abstract class ArmedRunBoss : RunBoss
{
    internal abstract float RocketLockTime { get; }
    internal abstract float RocketSteeringSpeed { get; }
    internal abstract float RocketCorrectionLimit { get; }
    internal abstract Vector3 RocketAim(float remaining);
    internal abstract void DamageTarget(float amount);
    internal abstract void GroundStrike(Vector3 point, Vector3 normal);
}

/// <summary>Shared pool and impact feedback for bosses assembled from damageable parts.</summary>
public abstract class MultipartBoss : ArmedRunBoss
{
    // One impact for the whole boss, even when the car slides across several hitboxes.
    private float lastVehicleContact;
    private bool solidRam;

    internal void VehicleContact(CarController car, DestructibleEnemyStructure part, Vector3 point, Vector3 normal)
    {
        if (IsDefeated || !part || !part.IsTargetable) return;
        if (Time.fixedTime - lastVehicleContact > Time.fixedDeltaTime * 1.5f) solidRam = false;
        lastVehicleContact = Time.fixedTime;
        if (!solidRam) solidRam = car.TryRamBoss(part, point, normal);
    }

    // Share a hit set across every collider and sweep making up one attack.
    protected void HitBystander(Collider collider, Vector3 origin, float damage, float knockback,
        HashSet<Component> hits, HashSet<Component> previous = null)
    {
        if (damage <= 0f || collider.transform.IsChildOf(transform)) return;
        var enemy = collider.GetComponentInParent<HordeEnemy>();
        if (enemy)
        {
            if (!enemy.IsDead && enemy.isActiveAndEnabled && hits.Add(enemy) && (previous == null || !previous.Contains(enemy)))
                enemy.TakeDamage(damage, origin, knockback, 0);
            return;
        }
        var part = collider.GetComponentInParent<DestructibleEnemyStructure>();
        if (part && part.IsTargetable && part.Boss != this && hits.Add(part) && (previous == null || !previous.Contains(part)))
            part.TakeDamage(damage, collider.bounds.ClosestPoint(origin), 0f, 0);
    }

    [Header("Boss health and hit feedback")]
    [Tooltip("Base health before difficulty and summon scaling. Individual parts keep their own HP.")]
    [Min(1)] public float maxHealth = 15000;
    [Tooltip("Applies to direct hits on HELO's hull, WORM's head or LOCO's engine. Stacks with weakpoint bonuses. Transferred damage is unaffected.")]
    [Min(0)] public float primaryDamageMultiplier = 1;
    [Tooltip("Played on direct hits to any part. Clear for silent hits.")]
    public AudioClip damageTakenSound;
    [Range(0, 1)] public float hitSoundVolume = .7f;
    [Min(0)] public float hitSoundInterval = .12f;
    [Min(2)] public float hitSoundRange = 80;
}
