using System.Collections.Generic;
using UnityEngine;

/// <summary>One encounter clock drives the entire formation. Wagons never schedule their own attacks.</summary>
[RequireComponent(typeof(LocoTrack))]
public sealed partial class LocoBoss : MultipartBoss
{
    [Header("Train formation")]
    [SerializeField] private string bossName="LOCO";
    [Tooltip("The engine carries the shared boss health pool.")]
    public LocoCar locomotive;
    [Tooltip("Front to back. Each prefab defines its own health, armament and hardpoints.")]
    public LocoCar[] wagons;
    [Min(7)] public float couplingDistance=8.65f;
    [Tooltip("Fraction of actual wagon HP lost that also comes off the boss bar. Excludes overkill.")]
    [Min(0)] public float wagonDamageTransfer=1f;
    [Header("Arrival")]
    [Min(10)] public float spawnClearance=38;
    [Min(1)] public float dropHeight=68;
    [Min(.2f)] public float dropSeconds=1.65f;
    [Min(0)] public float dropStagger=.13f;
    [Min(0)] public float settleSeconds=.65f;
    [Header("Movement")]
    [Min(1)] public float cruiseSpeed=15, distantSpeed=24, passSpeed=10, acceleration=6;
    [Min(0)] public float passDistance=48;
    [Min(0)] public float ramDamage=24, ramCooldown=1.5f, treeImpulse=2100;
    public Vector2 ramLaunch=new Vector2(16,7);
    public LayerMask impactLayers=~0;
    [Header("Effects")]
    public GameObject landingFX, explosionFX, impactDust;
    [Min(.03f)] public float chainInterval=.23f;
    public AudioClip arrivalHorn, landingSound, breakSound, finaleSound;
    public AudioSource rolling;
    [Range(0,1)] public float machineryVolume=.8f;

    private LocoTrack track;
    private LocoCar[] cars;
    private HordeManager horde;
    private PlayerHealth player;
    private PlayerVehicleInteractor interactor;
    private CharacterController walker;
    private Q3Movement.Q3PlayerController movement;
    private Rigidbody vehicle;
    private float damageScale, distance, speed, age, departure, nextRam, deathClock;
    private int exploded;
    private bool defeated,finished,aborted;
    private Collider[] contacts=new Collider[64];
    private HashSet<Component> swept = new HashSet<Component>(), previousSweep = new HashSet<Component>();

    public override string DisplayName=>bossName;
    public override bool IsDefeated=>defeated;
    public override bool IsFinished=>finished;
    private DestructibleEnemyStructure Engine=>cars!=null && cars[0]?cars[0].health:null;
    internal override DestructibleEnemyStructure HealthPool => Engine;
    public override Transform AutomaticTarget=>!defeated && Engine && cars[0].Armed ? Engine.transform:null;
    private CarController Occupied=>interactor && interactor.IsInVehicle ? interactor.currentCarController:null;
    private Vector3 Target=>Occupied?Occupied.transform.position:player.transform.position;
    private Vector3 Velocity
    {
        get
        {
            Vector3 v=Occupied && vehicle ? vehicle.velocity : walker && walker.enabled ? walker.velocity : Vector3.zero;
            v.y=0;return v;
        }
    }

    public override Transform TargetFrom(Vector3 origin,float range)
    {
        if(defeated || cars==null)return null;
        Transform best=null;
        float limit=range*range;
        foreach(var car in cars)
        {
            if(!car || !car.Armed)continue;
            float sq=(car.health.transform.position-origin).sqrMagnitude;
            if(sq>limit)continue;
            if(car==cars[0])return car.health.transform;
            limit=sq;best=car.health.transform;
        }
        return best;
    }

    public override bool TryInitialize(HordeManager manager,PlayerHealth target,float healthMultiplier,float damageMultiplier)
    {
        if(!manager || !target || !manager.TarotTerrain || !manager.TarotTerrain.terrain ||
           !locomotive || !locomotive.health || !locomotive.health.HasSolidCollider || wagons==null ||
           !marker || !shell || !rocket)return false;
        foreach(var w in wagons)
            if(!w || !w.health || !w.health.HasSolidCollider || w.weapon==LocoCar.Armament.Engine ||
               w.muzzles==null || w.muzzles.Length==0)return false;

        horde=manager;player=target;damageScale=damageMultiplier;
        interactor=player.GetComponent<PlayerVehicleInteractor>();
        walker=player.GetComponent<CharacterController>();
        movement=player.GetComponent<Q3Movement.Q3PlayerController>();
        if(horde.TarotVehicle)vehicle=horde.TarotVehicle.GetComponent<Rigidbody>();
        track=GetComponent<LocoTrack>();
        if(!track.Build(manager.TarotTerrain,couplingDistance) || !FindArrival())return false;
        track.LayRails();
        cars=new LocoCar[wagons.Length+1];
        departure=dropSeconds+dropStagger*wagons.Length+settleSeconds;
        for(int i=0;i<cars.Length;i++)
        {
            var prefab=i==0?locomotive:wagons[i-1];
            var car=cars[i]=Instantiate(prefab,transform,false);
            car.Bind(this,manager,healthMultiplier);
            car.Move(track,distance-i*couplingDistance,0,dropHeight,i%2==0?7:-7,0);
        }
        rounds=new MoonMortarField(manager,target,16,20);
        bullets=new HeloGunFire(this,manager,target,tracer);
        if(rolling)
        {
            rolling.transform.SetParent(cars[0].transform,false);
            rolling.gameObject.AddComponent<MoonMortarPauseAudio>().Bind(rolling);
        }
        if(arrivalHorn)AudioManager.Play2D(arrivalHorn,machineryVolume*.65f,.85f);
        return true;
    }

    internal bool ClearOfPlayer(Vector3 point,float radius)
    {
        float sq=radius*radius;
        return (point-Target).sqrMagnitude>sq && (!vehicle || (point-vehicle.position).sqrMagnitude>sq);
    }

    private bool FindArrival()
    {
        float best=float.PositiveInfinity;
        Camera view=interactor?interactor.ActiveViewCamera:Camera.main;
        Vector3 forward=view?view.transform.forward:player.transform.forward;
        if(track.Length<(wagons.Length+2)*couplingDistance)return false;
        for(float d=0;d<track.Length;d+=6)
        {
            Vector3 delta=track.At(d)-Target;
            float score=Mathf.Abs(delta.magnitude-spawnClearance-30)-55*Vector3.Dot(forward,delta.normalized);
            if(score>=best)continue;
            bool clear=true;
            for(int i=0;i<=wagons.Length;i++)
            {
                Vector3 p=track.At(d-i*couplingDistance);
                if(!ClearOfPlayer(p,spawnClearance)){clear=false;break;}
            }
            if(!clear)continue;
            distance=d;best=score;
        }
        return !float.IsInfinity(best);
    }

    public override void ManagedTick(float dt)
    {
        if(aborted || finished || dt<=0 || !player || !horde.IsRunning)return;
        if(defeated){TickWreck(dt);return;}
        age+=dt;
        float closest=float.MaxValue;
        foreach(var car in cars)closest=Mathf.Min(closest,(Target-car.transform.position).sqrMagnitude);
        float desired=closest<passDistance*passDistance?passSpeed:closest>125*125?distantSpeed:cruiseSpeed;
        if(age>=departure)speed=Mathf.MoveTowards(speed,desired,dt*acceleration);
        float travel=speed*dt;
        distance=Mathf.Repeat(distance+travel,track.Length);
        for(int i=0;i<cars.Length;i++)
        {
            float t=Mathf.Clamp01((age-i*dropStagger)/dropSeconds);
            float lift=dropHeight*(1-t*t);
            cars[i].Move(track,distance-i*couplingDistance,travel,lift,(i%2==0?7:-7)*(1-t),dt);
        }
        if(age<departure)return;
        if(rolling)rolling.pitch=Mathf.Lerp(.65f,1.18f,speed/distantSpeed);
        Sweep(cars[0],true);
        if(aborted || defeated)return;
        TickWeapons(dt);
    }

    internal void Landed(LocoCar car)
    {
        Sweep(car,false);
        Spawn(landingFX,car.transform.position,Quaternion.identity,1,5);
        if(car==cars[0] && rolling)rolling.Play();
        Play(landingSound,car.transform.position,machineryVolume*(car==cars[0]?1:.46f),175);
    }

    private void Sweep(LocoCar car,bool moving)
    {
        Transform t=car.transform;
        Vector3 p=t.position+t.up*2+(moving?t.forward*3:Vector3.zero);
        var half = new Vector3(2.2f,2.7f,moving?2.45f:4.2f);
        int n;
        while((n=Physics.OverlapBoxNonAlloc(p,half,contacts,t.rotation,impactLayers,QueryTriggerInteraction.Ignore))==contacts.Length)
            System.Array.Resize(ref contacts,contacts.Length*2);
        swept.Clear();
        for(int i=0;i<n;i++)
        {
            Collider c=contacts[i];
            if(!c || c is TerrainCollider || c.transform.IsChildOf(transform))continue;
            Vector3 dir=RamDirection(t,c.bounds.center);
            var tree=c.GetComponentInParent<SceneryImpact>();
            if(tree && !tree.IsActivated)
            {
                tree.ActivatePhysics(tree.transform.position+Vector3.up*1.6f,(dir+Vector3.up*.35f)*treeImpulse);
                continue;
            }
            HitBystander(c, p, ramDamage, ramLaunch.x, swept, moving ? previousSweep : null);
            if(aborted || defeated)return;
            if(!moving || age<nextRam)continue;
            var hitCar=c.GetComponentInParent<CarController>();
            if(hitCar && hitCar==horde.TarotVehicle)
            {
                hitCar.TryApplyChunkyLaunch(dir*ramLaunch.x+Vector3.up*ramLaunch.y,t.forward*2);
                nextRam=age+ramCooldown;
                if(hitCar!=Occupied)hitCar.TakeVehicleDamage(ramDamage*damageScale);
                else DamageTarget(ramDamage);
            }
            else if(!Occupied && c.GetComponentInParent<PlayerHealth>()==player)
                RamPlayer(dir);
            if(aborted || defeated)return;
        }

        if(moving) (previousSweep, swept) = (swept, previousSweep);

        // The cab is behind the nose sweep. Use actual roof contact so jumping
        // over it or standing on the first wagon doesn't trigger a second hit.
        if(moving && age>=nextRam && !Occupied && movement && movement.RidingPlatform &&
           movement.RidingPlatform.transform==t)
            RamPlayer(RamDirection(t,player.transform.position));
    }

    private static Vector3 RamDirection(Transform engine,Vector3 position)
    {
        Vector3 side=engine.right*(Vector3.Dot(position-engine.position,engine.right)<0?-1:1);
        return (side+engine.forward*.65f).normalized;
    }

    private void RamPlayer(Vector3 dir)
    {
        nextRam=age+ramCooldown;
        player.TryApplyChunkyLaunch(dir*ramLaunch.x+Vector3.up*ramLaunch.y);
        DamageTarget(ramDamage);
    }

    internal void ShareDamage(float lost)
    {
        if(!defeated && Engine)Engine.TransferDamage(lost*wagonDamageTransfer);
    }

    internal void Broken(LocoCar car)
    {
        Play(breakSound,car.transform.position,machineryVolume,135);
        if(car!=cars[0] || defeated || aborted)return;
        defeated=true;
        horde.MarkBossLethal(this);
        StopWeapons();
        if(rolling)rolling.Stop();
        foreach(var part in cars)
            if(part.health)part.health.gameObject.SetActive(false);
    }

    private void TickWreck(float dt)
    {
        deathClock-=dt;
        if(deathClock>0)return;
        if(exploded==cars.Length){finished=true;return;}
        var car=cars[exploded++];
        Spawn(explosionFX,car.transform.position+Vector3.up*1.6f,Quaternion.identity,exploded==1?3f:1.75f,6);
        Play(finaleSound,car.transform.position,exploded==1?1:.44f,180);
        car.gameObject.SetActive(false);
        deathClock=exploded==cars.Length?.75f:chainInterval;
    }

    internal override void DamageTarget(float amount)
    {
        var car=Occupied;
        float thorns=car?car.VehicleThornsDamage:player.thornsDamage;
        if(player.TakeDamage(amount*damageScale) && thorns>0 && Engine)Engine.TransferDamage(thorns);
    }

    internal override void GroundStrike(Vector3 p,Vector3 normal)
    {
        if(impactDust)Spawn(impactDust,p,Quaternion.FromToRotation(Vector3.up,normal),.18f,2);
    }

    private static void Play(AudioClip clip,Vector3 p,float volume,float range)
    {
        if(clip && volume>0)AudioManager.Play3D(clip,p,volume,Random.Range(.95f,1.05f),3,range);
    }

    internal static void Spawn(GameObject prefab,Vector3 p,Quaternion rotation,float scale,float life)
    {
        if(!prefab)return;
        var go=Instantiate(prefab,p,rotation);
        go.transform.localScale*=scale;
        foreach(var ps in go.GetComponentsInChildren<ParticleSystem>(true))ps.Play(false);
        Destroy(go,life);
    }

    private void StopWeapons()
    {
        StopCharge();
        rounds?.Dispose();bullets?.Dispose();
        if(cars!=null)foreach(var car in cars)if(car)car.Cancel();
    }

    public override void Abort()
    {
        if(aborted)return;
        aborted=true;
        StopWeapons();
        if(rolling)rolling.Stop();
        if(cars!=null)foreach(var car in cars)if(car)car.gameObject.SetActive(false);
    }
    private void OnDisable(){Abort();}
}
