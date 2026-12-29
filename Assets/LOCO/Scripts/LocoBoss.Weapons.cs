using UnityEngine;
using Weapon = LocoCar.Armament;

public sealed partial class LocoBoss
{
    [Header("Fire control (shared by all wagons)")]
    [Range(1,4)] public int simultaneousAttacks=2;
    [Min(.25f)] public float attackInterval=2.1f;
    [Min(0)] public float firstAttackDelay=1.2f;
    public LayerMask hitLayers=~0;
    public Material tracer, marker;
    [Range(0,1)] public float weaponVolume=.72f;
    [Header("Machine guns")]
    [Min(1)] public int burstLength=9;
    [Min(.01f)] public float shotSpacing=.105f, burstWindup=.78f;
    [Min(1)] public float gunRange=112, bulletSpeed=95;
    [Min(0)] public float gunDamage=5, gunCarDamage=4, gunSpread=1.25f, gunLead=.35f;
    public AudioClip gunCharge, gunShot;
    public GameObject muzzleFlash;
    [Header("Vertical launch cells")]
    public GameObject rocket, launchFX, interceptFX;
    public AudioClip launchSound, incoming, interceptSound, detonation;
    [Min(1)] public int salvo=3;
    [Min(.01f)] public float salvoInterval=.46f;
    [Min(1)] public float rocketFlight=3.1f, rocketLoft=32, rocketRadius=6.5f, interceptHP=8;
    [Range(.05f,.35f)] public float verticalFraction=.16f;
    [Min(0)] public float steeringSpeed=9, correction=9, lockSeconds=1.15f, scatter=3.2f;
    [Min(0)] public float rocketDamage=18, rocketCarDamage=15, maximumLead=46;
    [Tooltip("Smaller blast on a locked wagon so a jump to the next one clears it.")]
    [Min(1)] public float deckRocketRadius=4.25f;
    public Vector3 rocketLaunch=new Vector3(6,2,.4f);
    [Header("Siege cannon")]
    public GameObject shell, cannonImpact;
    public AudioClip chargeSound, cannonSound, cannonImpactSound;
    [Tooltip("Solid cover that stops the cannon and shields targets from its blast. Triggers, characters and LOCO are ignored.")]
    public LayerMask cannonCover = 1 | (1 << 7) | (1 << 10);
    [Min(1)] public float cannonRange=245, shellSpeed=185, cannonRadius=9;
    [Min(.4f)] public float telegraphSeconds=2.25f;
    [Min(0)] public float cannonLead=1.25f, cannonDamage=32, cannonCarDamage=28;
    public Vector3 carFling=new Vector3(19,11,3.8f);
    public Vector2 footFling=new Vector2(15,9);
    public Color danger=new Color(1,.17f,.035f,.92f);
    [Header("Splash")]
    [Range(0,1)] public float edgeDamage=.35f;
    [Min(0)] public float friendlyDamage=70, blastKnockback=12;

    private MoonMortarField rounds;
    private HeloGunFire bullets;
    private int cursor;
    private float nextOrder;
    internal override float RocketLockTime=>lockSeconds;
    internal override float RocketSteeringSpeed=>steeringSpeed;
    internal override float RocketCorrectionLimit=>correction;
    internal override Vector3 RocketAim(float remaining)=>Target+
        Vector3.ClampMagnitude(Velocity*Mathf.Min(remaining*.9f,Occupied?remaining:1.55f),maximumLead);

    private void TickWeapons(float dt)
    {
        TickBoarding(dt);
        if(aborted || defeated)return;
        rounds.Tick(dt);
        if(aborted || defeated)return;
        bullets.Tick(dt,bulletSpeed,gunRange/bulletSpeed+.3f,gunDamage,gunCarDamage,true,gunDamage*3,hitLayers);
        if(aborted || defeated)return;
        int active=0;
        for(int i=1;i<cars.Length;i++)
        {
            var car=cars[i];
            if(!car.Armed)continue;
            if(car.Busy)TickOrder(car,dt);
            else if(car.weapon==Weapon.Burst && riddenWagon)
            {
                if(car!=riddenWagon)car.Aim(RiderAim(car.GunOrigin),dt,true);
            }
            else car.Aim(Target+Vector3.up,dt);
            if(car.Busy)active++;
        }
        // Only one grant per beat. Losing wagons changes the choices, not the fire rate.
        if(active>=simultaneousAttacks || age<departure+firstAttackDelay || age<nextOrder)return;
        nextOrder=age+.2f;
        for(int i=1;i<cars.Length;i++)
        {
            cursor=cursor%(cars.Length-1)+1;
            var car=cars[cursor];
            if(!car.Armed || car.Busy || !Order(car))continue;
            nextOrder=age+attackInterval;
            return;
        }
    }

    private bool Order(LocoCar car)
    {
        Vector3 from=car.muzzles[0].position;
        float range=Vector3.Distance(Target,from);
        car.Rounds=0;
        car.NextRound=0;
        if(car.weapon==Weapon.Cannon)
        {
            if(range>cannonRange || range<10 || !rounds.TryGround(Target+
                Vector3.ClampMagnitude(Velocity*cannonLead,maximumLead),1,out car.LockedPoint))return false;
            car.TimeLeft=telegraphSeconds;
            car.Warning=new MoonMortarField.GroundDisc(transform,horde.TarotTerrain.terrain,CannonEndpoint(from,car.LockedPoint),
                cannonRadius,.13f,marker,"LOCO cannon lock",true);
            car.Warning.Update(0,danger,.18f,false);
            if(chargeSound)AudioManager.Play2D(chargeSound,weaponVolume*.73f);
        }
        else if(car.weapon==Weapon.Burst)
        {
            if(range>gunRange)return false;
            if(riddenWagon)
            {
                if(car==riddenWagon || !ClearShot(car,car.GunOrigin))return false;
            }
            else if(Mathf.Abs(Vector3.Dot(car.transform.forward,(Target-from).normalized))>.85f ||
               Physics.Linecast(from,Target+Vector3.up,1,QueryTriggerInteraction.Ignore))return false;
            car.TimeLeft=burstWindup;
            Play(gunCharge,from,weaponVolume,gunRange*1.25f);
        }
        else
        {
            car.TimeLeft=.3f;
            // Commit the entire salvo to one spot. Jumping away cannot drag the later rockets along.
            if(riddenWagon)
            {
                car.SalvoPlatform=riddenWagon.transform;
                car.LockedPoint=RiderFeet(riddenWagon);
            }
        }
        car.Busy=true;
        return true;
    }

    private Vector3 CannonEndpoint(Vector3 from,Vector3 target)
    {
        return rounds.TraceCover(from,target,cannonCover,this,out RaycastHit hit) ? hit.point : target;
    }

    private void TickOrder(LocoCar car,float dt)
    {
        car.TimeLeft-=dt;
        car.NextRound-=dt;
        bool siege=car.weapon==Weapon.Cannon;
        bool deckGun=car.weapon==Weapon.Burst && riddenWagon;
        if(deckGun && car==riddenWagon){car.Cancel();return;}
        Vector3 aim=siege?car.LockedPoint:deckGun?RiderAim(car.GunOrigin):Target+Vector3.up+Velocity*gunLead;
        car.Aim(aim,dt,deckGun);
        Transform barrel=car.muzzles[car.Rounds%car.muzzles.Length];
        Vector3 from=barrel.position;
        if(siege)
        {
            // The muzzle moves with the train during windup. Keep the original aim
            // point so cover can enter or leave the line before the shot fires.
            Vector3 endpoint=CannonEndpoint(from,aim);
            car.Warning.FollowImpact(endpoint);
            float t=1-Mathf.Clamp01(car.TimeLeft/telegraphSeconds);
            Color tint=Color.Lerp(danger,new Color(1,.86f,.36f,.96f),t*t*t);
            car.Warning.Update(t,tint,.16f+.28f*t,false);
            if(car.sight)
            {
                car.sight.enabled=true;
                car.sight.SetPosition(0,from);
                car.sight.SetPosition(1,endpoint);
                car.sight.startColor=car.sight.endColor=tint;
                car.sight.widthMultiplier=.045f+.12f*t*t;
            }
        }
        if(car.TimeLeft>0 || car.NextRound>0)return;
        if(car.weapon==Weapon.Burst)
        {
            if(deckGun && !ClearShot(car,from)){car.Cancel();return;}
            Vector3 direction=((deckGun?RiderAim(from):aim)-from).normalized;
            if(Vector3.Dot(barrel.forward,direction)<.92f){car.Cancel();return;}
            bullets.Launch(from,direction+Random.insideUnitSphere*Mathf.Tan(gunSpread*Mathf.Deg2Rad),
                deckGun?car.transform:null);
            Spawn(muzzleFlash,from,barrel.rotation,.85f,.55f);
            Play(gunShot,from,weaponVolume*.68f,gunRange*1.15f);
            car.FireRecoil();
            car.NextRound=shotSpacing;
            if(++car.Rounds>=burstLength)car.Cancel();
            return;
        }
        if(!rounds.HasCapacity){car.Cancel();return;}
        float flight=siege?Mathf.Max(.01f,Vector3.Distance(from,aim)/shellSpeed):rocketFlight;
        Vector3 offset=Vector3.zero;
        Vector3 landing=aim;
        if(car.SalvoPlatform)landing=car.SalvoPlatform.TransformPoint(car.LockedPoint);
        else if(!siege)
        {
            Vector2 jitter=Random.insideUnitCircle*scatter;
            offset=new Vector3(jitter.x,0,jitter.y);
            if(!rounds.TryGround(RocketAim(flight)+offset,1,out landing)){car.Cancel();return;}
        }
        float radius=siege?cannonRadius:car.SalvoPlatform?deckRocketRadius:rocketRadius;
        var shot=new MoonMortarShot
        {
            Pilot=this,Owner=car.health,Start=from,Landing=landing,SalvoOffset=offset,
            LandingPlatform=car.SalvoPlatform,LocalLanding=car.LockedPoint,
            Flight=flight,Height=siege?0f:rocketLoft,Powered=!siege,FixedAim=siege,
            CoverLayers=siege?cannonCover.value:0,
            VerticalStart=siege?0:verticalFraction,Warning=flight,WarningOffset=.13f,
            WarningFill=siege?.4f:.16f,WarningColor=danger,Marker=marker,Radius=radius,VerticalReach=radius,
            PlayerDamage=siege?cannonDamage:rocketDamage,VehicleDamage=siege?cannonCarDamage:rocketCarDamage,
            PlayerLaunch=siege?footFling:new Vector2(5,3),VehicleLaunch=siege?carFling:rocketLaunch,
            HordeDamage=friendlyDamage,Knockback=blastKnockback,Falloff=true,Edge=edgeDamage,Layers=hitLayers,
            Structures=true,StructureDamage=friendlyDamage,
            Shell=siege?shell:rocket,ShellScale=1,Launch=siege?muzzleFlash:launchFX,LaunchScale=siege?3:1.3f,
            LaunchLifetime=1,Impact=siege?cannonImpact:explosionFX,ImpactScale=siege?1:1.85f,ImpactLifetime=6,Tail=1,
            Scorch=!car.SalvoPlatform,ScorchRadius=radius*.7f,ScorchLifetime=30,ScorchFade=6,ScorchOpacity=.75f,
            LaunchAudio=siege?cannonSound:launchSound,LaunchVolume=weaponVolume,LaunchRange=siege?320:170,
            IncomingAudio=siege?null:incoming,IncomingLead=1.9f,IncomingVolume=weaponVolume*.7f,IncomingRange=125,
            ImpactAudio=siege?cannonImpactSound:detonation,ImpactVolume=weaponVolume,ImpactRange=155,
            Interceptable=!siege,InterceptHealth=interceptHP,InterceptRadius=.55f,InterceptLayer=7,
            InterceptFX=interceptFX,InterceptFXScale=.65f,InterceptAudio=interceptSound
        };
        rounds.Launch(shot);
        car.FireRecoil();
        car.NextRound=salvoInterval;
        if(siege || ++car.Rounds>=salvo)car.Cancel();
    }
}
