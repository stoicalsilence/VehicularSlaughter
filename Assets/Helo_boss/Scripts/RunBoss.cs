using UnityEngine;

/// <summary>A final encounter prefab. Managed by HordeManager, not its enemy pool.</summary>
public abstract class RunBoss : MonoBehaviour
{
    public abstract string DisplayName { get; }
    public abstract float HealthFraction { get; }
    public abstract bool IsDefeated { get; }
    public abstract bool IsFinished { get; }
    public virtual Transform AutomaticTarget => null;
    public abstract bool TryInitialize(HordeManager manager, PlayerHealth player);
    public abstract void ManagedTick(float dt);
    public abstract void Abort();
}
