using UnityEngine;

[CreateAssetMenu(menuName = "Tarot/Effects/Emperor", fileName = "Effect_Emperor")]
public sealed class TarotEmperorEffect : TarotEffect
{
    [SerializeField, Range(.01f, 1f)] private float healthMultiplier = .66f;

    public override TarotLifetime Lifetime => TarotLifetime.Encounter;
    public override string Label(TarotEffectContext context) => "BOSS ENCOUNTER";
    public override bool CanOffer(TarotEffectContext context) =>
        context.Horde != null && context.Horde.CanSummonBoss && TarotGameplayUtility.LivingPlayer(context);

    public override ITarotEffectRuntime Activate(TarotEffectContext context)
    {
        RunBoss boss = context.Horde.SummonBoss(TarotGameplayUtility.FindHealth(context), healthMultiplier);
        if (boss == null) throw new System.InvalidOperationException("The Emperor could not summon a boss.");
        return new Runtime(context.Horde, boss);
    }

    private sealed class Runtime : ITarotEffectRuntime, ITarotStatusProvider
    {
        private readonly HordeManager horde;
        private readonly RunBoss boss;

        public Runtime(HordeManager horde, RunBoss boss)
        {
            this.horde = horde;
            this.boss = boss;
        }

        public TarotStatus Status => new TarotStatus(TarotLifetime.Encounter, "Defeat the summoned boss");

        public bool Tick(float dt)
        {
            if (boss == null || !boss.isActiveAndEnabled) return false;
            boss.ManagedTick(dt);
            return boss != null && !boss.IsFinished;
        }

        public void End()
        {
            if (horde != null) horde.ReleaseSummonedBoss(boss);
        }
    }
}
