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
