using UnityEngine;

[CreateAssetMenu(menuName = "Tarot/Effects/Emperor", fileName = "Effect_Emperor")]
public sealed class TarotEmperorEffect : TarotEffect
{
    [SerializeField, Min(1f)] private float healthMultiplier = 2.5f;
    [SerializeField, Min(1f)] private float damageMultiplier = 1.75f;

    internal float HealthMultiplier => healthMultiplier;
    internal float DamageMultiplier => damageMultiplier;

    public override string Label(TarotEffectContext context) => "FINAL BOSS";
    public override bool CanOffer(TarotEffectContext context) =>
        context.Horde != null && context.Horde.CanStrengthenFinalBoss && TarotGameplayUtility.LivingPlayer(context);

    public override ITarotEffectRuntime Activate(TarotEffectContext context)
    {
        context.Horde.StrengthenFinalBoss(this);
        return null;
    }
}
