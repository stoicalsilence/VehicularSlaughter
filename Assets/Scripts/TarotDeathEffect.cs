using UnityEngine;

[CreateAssetMenu(menuName="Tarot/Effects/Death",fileName="Effect_Death")]
public sealed class TarotDeathEffect : TarotEffect
{
    [SerializeField, Min(0f)] private float graceSeconds=1f;
    public override TarotLifetime Lifetime=>TarotLifetime.Instant;
    public override string Label(TarotEffectContext c)=>"IMMEDIATE";
    public override string Describe(TarotEffectContext c)=>
        "Reduce current health and operational vehicle durability to 1. " +
        graceSeconds.ToString("0.##")+"s of damage protection.";
    public override bool CanOffer(TarotEffectContext c)
    {
        var player=TarotGameplayUtility.FindHealth(c);
        if(player==null || !player.gameObject.activeInHierarchy || player.CurrentHealth<=0f)return false;
        var car=TarotGameplayUtility.FindVehicle(c,player);
        return player.CurrentHealth>1f || (car!=null && car.CanReceiveDeathTarot && car.currentVehicleHealth>1f);
    }
    public override ITarotEffectRuntime Activate(TarotEffectContext c)
    {
        var player=TarotGameplayUtility.FindHealth(c);
        var car=TarotGameplayUtility.FindVehicle(c,player);
        var runtime=new Grace(player,car,Mathf.Max(0f,graceSeconds));
        player.ApplyDeathTarot(graceSeconds);
        if(car!=null)car.ApplyDeathTarot(graceSeconds);
        TarotGameplayUtility.Notice(c,"Health and durability reduced. Recover quickly!");
        return runtime;
    }
    private sealed class Grace:ITarotEffectRuntime,ITarotStatusProvider
    {
        private readonly PlayerHealth player; private readonly CarController car;
        private readonly float until;
        public Grace(PlayerHealth p,CarController c,float seconds){player=p;car=c;until=Time.time+seconds;}
        public TarotStatus Status=>new TarotStatus(TarotLifetime.Instant,"Damage protection",Mathf.Max(0f,until-Time.time));
        public bool Tick(float dt)=>Time.time<until;
        public void End(){if(player!=null)player.ClearTarotProtection();if(car!=null)car.ClearTarotProtection();}
    }
}
