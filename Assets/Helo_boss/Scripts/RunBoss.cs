using UnityEngine;

/// <summary>A boss from the run's pool, used by the finale and The Emperor.</summary>
public abstract class RunBoss : MonoBehaviour
{
    public abstract string DisplayName { get; }
    public abstract float HealthFraction { get; }
    public abstract bool IsDefeated { get; }
    public abstract bool IsFinished { get; }
    public virtual Transform AutomaticTarget => null;
    public abstract bool TryInitialize(HordeManager manager, PlayerHealth player, float healthMultiplier, float damageMultiplier);
    public abstract void ManagedTick(float dt);
    public abstract void Abort();
}
