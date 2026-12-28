using UnityEngine;

[CreateAssetMenu(menuName = "Tarot/Effects/Emperor", fileName = "Effect_Emperor")]
public sealed class TarotEmperorEffect : TarotEffect
{
    [Header("Boss health by tarot pick (%)")]
    [SerializeField, Range(1, 100)] private int firstPick = 30;
    [SerializeField, Range(1, 100)] private int secondPick = 45;
    [SerializeField, Range(1, 100)] private int thirdPick = 60;
    [SerializeField, Range(1, 100)] private int fourthPick = 75;

    public override TarotLifetime Lifetime => TarotLifetime.Encounter;
    public override string Label(TarotEffectContext context) => "BOSS ENCOUNTER";
    public override bool CanOffer(TarotEffectContext context) =>
        context.Horde != null && context.Horde.CanSummonBoss && TarotGameplayUtility.LivingPlayer(context);

    public override ITarotEffectRuntime Activate(TarotEffectContext context)
    {
        // The director records this pick only after activation succeeds.
        int previousPicks = context.Director ? context.Director.SelectedCardCount : 0;
        int percent = previousPicks == 0 ? firstPick : previousPicks == 1 ? secondPick :
            previousPicks == 2 ? thirdPick : fourthPick;
        RunBoss boss = context.Horde.SummonBoss(TarotGameplayUtility.FindHealth(context), percent / 100f);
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
