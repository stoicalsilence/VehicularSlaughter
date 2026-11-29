using UnityEngine;

[CreateAssetMenu(menuName="Tarot/Effects/Emperor",fileName="Effect_Emperor")]
public sealed class TarotEmperorEffect : TarotEffect
{
    [Tooltip("Required: existing boss archetype registered in Additional Enemy Types. Use weight 0 if event-only.")]
    [SerializeField] private HordeEnemy bossPrefab;
    [SerializeField,Min(.1f)] private float healthMultiplier=1f;
    [SerializeField,Min(.1f)] private float speedMultiplier=1f;
    [SerializeField,Min(0f)] private float damageMultiplier=1f;
    public override TarotLifetime Lifetime=>TarotLifetime.Encounter;
    public override string Label(TarotEffectContext c)=>"BOSS ENCOUNTER";
    public override string Describe(TarotEffectContext c)=>"Summon a powerful boss. It hunts you until destroyed.";
    public override bool CanOffer(TarotEffectContext c)=>c.Horde!=null && bossPrefab!=null && c.Horde.CanConfigureTarotEnemy(bossPrefab) &&
        !c.Horde.HasActiveTarotArchetype(bossPrefab) && TarotGameplayUtility.LivingPlayer(c);
    public override ITarotEffectRuntime Activate(TarotEffectContext c)=>new Runtime(c,bossPrefab,healthMultiplier,speedMultiplier,damageMultiplier);
    private sealed class Runtime:ITarotEffectRuntime,ITarotStatusProvider
    {
        private readonly TarotEffectContext c;private readonly HordeEnemy prefab;private readonly TarotEnemyGroup group;
        private readonly float health,speed,damage,deadline;private float nextAttempt;private bool spawned;
        public Runtime(TarotEffectContext c,HordeEnemy prefab,float health,float speed,float damage)
        {this.c=c;this.prefab=prefab;this.health=health;this.speed=speed;this.damage=damage;group=new TarotEnemyGroup(c.Horde);deadline=c.ElapsedSeconds+20f;}
        public TarotStatus Status=>new TarotStatus(TarotLifetime.Encounter,spawned?"Defeat the summoned boss":"Boss incoming");
        public bool Tick(float dt)
        {
            float now=c.ElapsedSeconds;
            if(!spawned)
            {
                if(now>=deadline){TarotGameplayUtility.Notice(c,"No valid boss spawn",TarotOutcome.Cancelled);return false;}
                if(now>=nextAttempt){nextAttempt=now+.5f;spawned=group.TrySpawn(prefab,health,speed,damage,1f);}
                return true;
            }
            group.Prune();if(group.Count>0)return true;
            TarotGameplayUtility.Notice(c,group.Killed>0?"Boss defeated":"Boss encounter ended",group.Killed>0?TarotOutcome.Success:TarotOutcome.Cancelled);return false;
        }
        public void End()=>group.End();
    }
}
