using UnityEngine;

[CreateAssetMenu(menuName="Tarot/Effects/Judgement",fileName="Effect_Judgement")]
public sealed class TarotJudgementEffect : TarotEffect
{
    [SerializeField,Min(10f)] private float trialSeconds=45f;
    [SerializeField,Min(1)] private int minQuota=12;
    [SerializeField,Min(1)] private int maxQuota=45;
    [SerializeField,Range(.05f,1f)] private float estimatedAvailableKillFraction=.20f;
    [Tooltip("Optional registered executioner prefab. Empty uses stronger default melee enemies.")]
    [SerializeField] private HordeEnemy executionerPrefab;
    [SerializeField,Range(1,6)] private int failureHunters=3;
    [SerializeField,Min(1f)] private float failureHealth=2.5f;
    [SerializeField,Min(1f)] private float failureSpeed=2.5f;
    [SerializeField,Min(1f)] private float failureDamage=1.5f;
    private HordeEnemy Prefab(TarotEffectContext c)=>executionerPrefab!=null?executionerPrefab:c.Horde.TarotDefaultEnemy;
    private float EstimatedAvailable(TarotEffectContext c)=>c.Horde.ActiveEnemyCount+c.Horde.TarotEstimatedSpawnRate*Mathf.Max(10f,trialSeconds);
    private int Quota(TarotEffectContext c)=>Mathf.Clamp(Mathf.CeilToInt(EstimatedAvailable(c)*estimatedAvailableKillFraction),Mathf.Max(1,minQuota),Mathf.Max(Mathf.Max(1,minQuota),maxQuota));
    public override TarotLifetime Lifetime=>TarotLifetime.Trial;
    public override string Label(TarotEffectContext c)=>"TIMED TRIAL";
    public override string Describe(TarotEffectContext c)=>
        "Slay "+Quota(c)+" enemies in "+trialSeconds.ToString("0.#")+"s. Fail: "+failureHunters+" empowered hunters pursue you until defeated.";
    public override bool CanOffer(TarotEffectContext c)=>c.Horde!=null && c.Horde.WaveSpawningEnabled && c.Horde.BaseEnemiesPerSecond>0f &&
        c.Horde.CanConfigureTarotEnemy(Prefab(c)) && EstimatedAvailable(c)>=Quota(c) && TarotGameplayUtility.LivingPlayer(c);
    public override ITarotEffectRuntime Activate(TarotEffectContext c)=>new Runtime(c,Prefab(c),Quota(c),Mathf.Max(10f,trialSeconds),Mathf.Clamp(failureHunters,1,6),failureHealth,failureSpeed,failureDamage);
    private sealed class Runtime:ITarotEffectRuntime,ITarotStatusProvider
    {
        private readonly TarotEffectContext c;private readonly HordeEnemy prefab;
        private readonly TarotEnemyGroup group;private readonly int quota,hunters;
        private readonly long startKills;private readonly float deadline,duration,health,speed,damage;
        private bool failed;private int pending,spawned;
        private float nextAttempt,spawnDeadline;
        public Runtime(TarotEffectContext c,HordeEnemy prefab,int quota,float duration,int hunters,float health,float speed,float damage)
        {this.c=c;this.prefab=prefab;this.quota=quota;this.duration=duration;this.hunters=hunters;this.health=health;this.speed=speed;this.damage=damage;
         group=new TarotEnemyGroup(c.Horde);startKills=c.Horde.TarotLethalKills;deadline=c.ElapsedSeconds+duration;}
        private int Kills=>(int)System.Math.Min(quota,System.Math.Max(0L,c.Horde.TarotLethalKills-startKills));
        public TarotStatus Status
        {
            get
            {
                if(!failed)return new TarotStatus(TarotLifetime.Trial,"Slay the horde",Mathf.Max(0f,deadline-c.ElapsedSeconds),Kills/(float)quota,Kills,quota);
                return new TarotStatus(TarotLifetime.Encounter,pending>0?"Punishment incoming":"Defeat the hunters",-1f,
                    pending==0 && spawned>0?group.Killed/(float)spawned:-1f,group.Killed,pending==0?spawned:hunters);
            }
        }
        public bool Tick(float dt)
        {
            float now=c.ElapsedSeconds;
            if(!failed)
            {
                if(Kills>=quota){TarotGameplayUtility.Notice(c,"Trial completed",TarotOutcome.Success);return false;}
                if(now<deadline)return true;
                failed=true;pending=hunters;nextAttempt=now;spawnDeadline=now+20f;
                TarotGameplayUtility.Notice(c,"Trial failed — hunters summoned",TarotOutcome.Failure);
            }
            group.Prune();
            if(pending>0 && now>=nextAttempt)
            {
                nextAttempt=now+.25f;
                if(now>=spawnDeadline)
                {
                    pending=0;Debug.LogWarning("Tarot Judgement: some punishment spawns could not fit the active/terrain budget.",c.Director);
                    if(spawned==0){TarotGameplayUtility.Notice(c,"Punishment unavailable",TarotOutcome.Cancelled);return false;}
                }
                else if(group.TrySpawn(prefab,health,speed,damage,2f,1.30f)){pending--;spawned++;}
            }
            if(pending>0 || group.Count>0)return true;
            TarotGameplayUtility.Notice(c,group.Lost==0?"Hunters defeated":"Encounter ended",group.Lost==0?TarotOutcome.Success:TarotOutcome.Cancelled);
            return false;
        }
        public void End()=>group.End();
    }
}
