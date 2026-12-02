using System;
using UnityEngine;

[CreateAssetMenu(menuName="Tarot/Effects/Empress",fileName="Effect_Empress")]
public sealed class TarotEmpressEffect : TarotEffect
{
    [Tooltip("Absolute addition to the elite probability, e.g. .15 = +15 percentage points.")]
    [SerializeField,Range(.01f,1f)] private float eliteChanceBonus=.15f;
    public override TarotLifetime Lifetime=>TarotLifetime.Permanent;
    public override string Label(TarotEffectContext c)=>"REST OF RUN";
    public override string Describe(TarotEffectContext c)=>
        "Elite roll: "+(c.Horde.TarotEliteChance*100f).ToString("0.#")+"% -> "+
        (Mathf.Clamp01(c.Horde.TarotEliteChance+eliteChanceBonus)*100f).ToString("0.#")+"% for the rest of the run. Normal loot retained.";
    public override bool CanOffer(TarotEffectContext c)=>c.Horde!=null && c.Horde.WaveSpawningEnabled &&
        c.Horde.BaseEnemiesPerSecond>0f && c.Horde.HasTarotEliteArchetype && c.Horde.TarotEliteChance<.999f && TarotGameplayUtility.LivingPlayer(c);
    public override ITarotEffectRuntime Activate(TarotEffectContext c)
    {
        float before=c.Horde.TarotEliteChance;
        var lease=c.Horde.TarotModifiers.AddEliteChance(eliteChanceBonus);
        return new Runtime(lease,c.Horde.TarotEliteChance-before);
    }
    private sealed class Runtime:ITarotEffectRuntime,ITarotStatusProvider
    {
        private readonly IDisposable lease;private readonly string detail;
        public Runtime(IDisposable lease,float bonus){this.lease=lease;detail="Elite chance +"+(bonus*100f).ToString("0.#")+" pp. Normal loot.";}
        public TarotStatus Status=>new TarotStatus(TarotLifetime.Permanent,detail);
        public bool Tick(float dt)=>true;
        public void End()=>lease.Dispose();
    }
}
