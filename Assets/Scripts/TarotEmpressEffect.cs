using System;
using UnityEngine;

[CreateAssetMenu(menuName="Tarot/Effects/Empress",fileName="Effect_Empress")]
public sealed class TarotEmpressEffect : TarotEffect
{
    [Tooltip("Absolute addition to the elite probability, e.g. .15 = +15 percentage points.")]
    [SerializeField,Range(.01f,1f)] private float eliteChanceBonus=.15f;
    [SerializeField,Range(0f,1f)] private float crateChanceReduction=.15f;
    public override TarotLifetime Lifetime=>TarotLifetime.Permanent;
    public override string Label(TarotEffectContext c)=>"REST OF RUN";
    public override bool CanOffer(TarotEffectContext c)=>c.Horde!=null && c.Horde.WaveSpawningEnabled &&
        c.Horde.BaseEnemiesPerSecond>0f && c.Horde.HasTarotEliteArchetype && c.Horde.TarotEliteChance<.999f && TarotGameplayUtility.LivingPlayer(c);
    public override ITarotEffectRuntime Activate(TarotEffectContext c)
    {
        var lease=c.Horde.TarotModifiers.AddEliteChance(eliteChanceBonus, crateChanceReduction);
        return new Runtime(lease,c.Horde);
    }
    private sealed class Runtime:ITarotEffectRuntime,ITarotStatusProvider
    {
        private readonly IDisposable lease;private readonly string detail;
        public Runtime(IDisposable lease, HordeManager horde)
        {
            this.lease = lease;
            detail = $"Elite chance {horde.TarotEliteChance * 100f:0.#}%";
        }
        public TarotStatus Status=>new TarotStatus(TarotLifetime.Permanent,detail);
        public bool Tick(float dt)=>true;
        public void End()=>lease.Dispose();
    }
}
