using UnityEngine;

/// <summary>Immutable configuration asset. Never store per-run state in this asset.</summary>
public abstract class TarotEffect : ScriptableObject
{
    // Pure eligibility check. Do not mutate game state or consume random numbers here.
    public virtual bool CanOffer(TarotEffectContext context) => true;
    public virtual TarotLifetime Lifetime => TarotLifetime.Instant;
    // Optional dynamic descriptions keep displayed values and configured effects in sync.
    public virtual string Describe(TarotEffectContext context) => context.Card.description;
    public virtual string Label(TarotEffectContext context) => context.Card.consequenceType;

    // Called exactly once after the chosen card's animation and pause release.
    // Return null for an instant effect; return a fresh runtime instance for a timed/trial effect.
    // Implementations must validate dependencies before changing anything and roll back on failure.
    public abstract ITarotEffectRuntime Activate(TarotEffectContext context);
}

public interface ITarotEffectRuntime
{
    // Scaled gameplay time; pauses do not consume curse duration.
    // Return false when the effect is complete. End is then called exactly once.
    bool Tick(float deltaTime);
    // Called on normal completion, run stop, controller disable, or Tick exception.
    // Must release only modifiers/resources owned by this effect, not reset unrelated stats.
    void End();
}

public sealed class TarotEffectContext
{
    public HordeManager Horde { get; }
    public Transform Player => Horde != null ? Horde.Player : null;
    public TarotEncounterDirector Director { get; }
    public TarotCardDefinition Card { get; }
    public float ElapsedSeconds => Horde != null ? Horde.ElapsedSeconds : 0f;
    public TarotEffectContext(HordeManager horde, TarotEncounterDirector director, TarotCardDefinition card)
    { Horde = horde; Director = director; Card = card; }
}
