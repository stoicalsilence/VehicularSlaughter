using UnityEngine;

/// <summary>A boss from the run's pool, used by the finale and The Emperor.</summary>
public abstract class RunBoss : MonoBehaviour
{
    public abstract string DisplayName { get; }
    public abstract float HealthFraction { get; }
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
