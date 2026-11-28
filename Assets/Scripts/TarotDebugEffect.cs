using UnityEngine;

/// <summary>Optional test asset. Demonstrates the effect lifecycle without changing gameplay.</summary>
[CreateAssetMenu(menuName="Tarot/Effects/Debug Lifecycle (Test Only)", fileName="TarotDebugEffect")]
public sealed class TarotDebugEffect : TarotEffect
{
    [SerializeField, Min(0f)] private float duration = 5f;
    public override ITarotEffectRuntime Activate(TarotEffectContext context)
    {
        Debug.Log("[Tarot TEST] Applied "+context.Card.cardId+" at "+context.ElapsedSeconds.ToString("0.00")+"s. No stats changed.");
        return duration>0f?new Runtime(context.Card.cardId,duration):null;
    }
    private sealed class Runtime : ITarotEffectRuntime
    {
        private readonly string id;
        private float remaining;
        public Runtime(string cardId,float seconds){id=cardId;remaining=seconds;}
        public bool Tick(float dt){remaining-=dt;return remaining>0f;}
        public void End(){Debug.Log("[Tarot TEST] Ended "+id+".");}
    }
}
