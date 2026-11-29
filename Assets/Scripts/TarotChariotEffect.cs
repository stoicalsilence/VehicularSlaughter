using UnityEngine;

[CreateAssetMenu(menuName="Tarot/Effects/Chariot",fileName="Effect_Chariot")]
public sealed class TarotChariotEffect : TarotEffect
{
    [Tooltip("Optional existing registered melee prefab. Empty uses HordeManager's default enemy.")]
    [SerializeField] private HordeEnemy hunterPrefab;
    [SerializeField,Range(1,6)] private int squadSize=3;
    [SerializeField,Min(10f)] private float waveInterval=55f;
    [SerializeField,Min(1f)] private float hunterSpeed=3.5f;
    [SerializeField,Min(1f)] private float hunterMotion=2f;
    [SerializeField,Min(1f)] private float hunterHealth=1.5f;
    [Tooltip("At the next wave, recycle the old squad only if ALL survivors are far from the player. No reward for recycling.")]
    [SerializeField] private bool recycleDistantHunters=true;
    [SerializeField,Min(30f)] private float recycleDistance=120f;
    private HordeEnemy Prefab(TarotEffectContext c)=>hunterPrefab!=null?hunterPrefab:c.Horde.TarotDefaultEnemy;
    public override TarotLifetime Lifetime=>TarotLifetime.Recurring;
    public override string Label(TarotEffectContext c)=>"RECURRING / REST OF RUN";
    public override string Describe(TarotEffectContext c)=>
        squadSize+" fast hunters pursue you. A new squad can arrive every "+waveInterval.ToString("0.#")+"s. One squad at a time."+(recycleDistantHunters?" Distant survivors redeploy.":"");
    public override bool CanOffer(TarotEffectContext c)=>c.Horde!=null && c.Horde.CanConfigureTarotEnemy(Prefab(c)) && TarotGameplayUtility.LivingPlayer(c);
    public override ITarotEffectRuntime Activate(TarotEffectContext c)=>new Runtime(c,Prefab(c),Mathf.Clamp(squadSize,1,6),Mathf.Max(10f,waveInterval),hunterSpeed,hunterMotion,hunterHealth,recycleDistantHunters,Mathf.Max(30f,recycleDistance));
    private sealed class Runtime:ITarotEffectRuntime,ITarotStatusProvider
    {
        private readonly TarotEffectContext c;private readonly HordeEnemy prefab;
        private readonly TarotEnemyGroup group;private readonly int size;
        private readonly float interval,speed,motion,health;
        private float nextWave,nextAttempt,deadline;private int pending;
        private readonly bool recycle;private readonly float recycleRange;
        public Runtime(TarotEffectContext c,HordeEnemy prefab,int size,float interval,float speed,float motion,float health,bool recycle,float recycleRange)
        {this.c=c;this.prefab=prefab;this.size=size;this.interval=interval;this.speed=speed;this.motion=motion;this.health=health;this.recycle=recycle;this.recycleRange=recycleRange;group=new TarotEnemyGroup(c.Horde);nextWave=c.ElapsedSeconds;}
        public TarotStatus Status=>new TarotStatus(TarotLifetime.Recurring,
            pending>0?"Pursuit squad incoming":group.Count>0?"Hunters pursuing: "+group.Count:"Next pursuit",
            pending==0 && group.Count==0?Mathf.Max(0f,nextWave-c.ElapsedSeconds):-1f);
        public bool Tick(float dt)
        {
            float now=c.ElapsedSeconds;group.Prune();
            if(pending==0 && now>=nextWave && group.Count>0 && recycle && c.Player!=null)
                group.RetireIfAllDistant(c.Player.position,recycleRange);
            if(pending==0 && group.Count==0 && now>=nextWave)
            {pending=size;deadline=now+15f;nextAttempt=now;TarotGameplayUtility.Notice(c,"A pursuit squad approaches.");}
            if(pending>0 && now>=nextAttempt)
            {
                nextAttempt=now+.25f;
                if(now>=deadline){pending=0;nextWave=now+interval;}
                else if(group.TrySpawn(prefab,health,speed,1f,motion,1.15f))
                {pending--;if(pending==0)nextWave=now+interval;}
            }
            // No stacking; nearby surviving hunters block the next wave.
            return true;
        }
        public void End()=>group.End();
    }
}
