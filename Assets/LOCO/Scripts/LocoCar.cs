using UnityEngine;
using Q3Movement;

/// <summary>One coupled running chassis. Breaking the upper works leaves a smoking flatbed in the consist.</summary>
[RequireComponent(typeof(MovingPlatform))]
public sealed class LocoCar : MonoBehaviour
{
    public enum Armament { Engine, Burst, Launcher, Cannon }
    public Armament weapon;
    public DestructibleEnemyStructure health;
    [Tooltip("Rideable deck exposed when the weapon housing breaks off.")]
    public BoxCollider wreckDeck;
    public Transform[] axles;
    [Min(.05f)] public float wheelRadius = .56f;
    [Min(.5f)] public float wheelBase = 5.6f;
    public Transform turret, pitch, slide;
    public Transform[] muzzles;
    public ParticleSystem smoke, exhaust, sparks;
    public LineRenderer sight;
    [Min(1)] public float turnRate = 150;
    [Tooltip("Keep long barrels above adjacent roofs when traversing along the train.")]
    [Range(0,55)] public float roofElevation = 28;
    [Range(0,1)] public float recoil = .45f;
    [Min(.01f)] public float recovery = .36f;

    internal bool Busy { get; set; }
    internal Vector3 GunOrigin => pitch ? pitch.position : muzzles[0].position;
    internal float TimeLeft, NextRound;
    internal int Rounds;
    internal Vector3 LockedPoint;
    internal Transform SalvoPlatform;
    internal MoonMortarField.GroundDisc Warning;
    internal bool Landed { get; private set; }
    internal bool Armed => health && health.IsTargetable && Landed;
    private Collider[] hitboxes;
    private LocoBoss owner;
    private MovingPlatform platform;
    private float kick;
    private Vector3 rest;

    internal void Bind(LocoBoss boss,HordeManager manager,float scale)
    {
        owner=boss;
        platform=GetComponent<MovingPlatform>();
        hitboxes=health.GetComponentsInChildren<Collider>();
        foreach(var c in hitboxes)c.enabled=false;
        if(slide)rest=slide.localPosition;
        if(pitch)pitch.localRotation=Quaternion.Euler(-roofElevation,0,0);
        health.InitializeBossPart(boss, manager, scale, weapon == Armament.Engine);
        health.DestroyedByDamage+=Break;
        if(weapon!=Armament.Engine)health.HealthLost+=boss.ShareDamage;
    }

    private void Break(DestructibleEnemyStructure part)
    {
        Cancel();
        if(wreckDeck)wreckDeck.enabled=true;
        if(smoke)smoke.Play();
        if(sparks)sparks.Play();
        owner.Broken(this);
    }

    internal void Move(LocoTrack track,float distance,float travel,float altitude,float roll,float dt)
    {
        track.Pose(distance,wheelBase,out Vector3 p,out Quaternion r);
        platform.SetKinematicPose(p+Vector3.up*altitude,r*Quaternion.Euler(0,0,roll),dt);
        if(!Landed && altitude<=0)
        {
            Landed=true;
            owner.Landed(this);
            if(exhaust)exhaust.Play();
        }
        // A driver who dashed under the drop must be able to escape without being crushed.
        if(Landed && health && !hitboxes[0].enabled && owner.ClearOfPlayer(p,6.5f))
            foreach(var c in hitboxes)c.enabled=true;
        if(travel>0)
            foreach(var axle in axles) axle.Rotate(Vector3.right,travel*Mathf.Rad2Deg/wheelRadius,Space.Self);
        if(kick>0 && slide)
        {
            kick=Mathf.MoveTowards(kick,0,dt/recovery);
            slide.localPosition=rest-Vector3.forward*(recoil*kick*kick);
        }
    }

    internal void Aim(Vector3 target,float dt,bool aimingAtRider=false)
    {
        if(!turret)return;
        Vector3 flat=Vector3.ProjectOnPlane(target-turret.position,transform.up);
        if(flat.sqrMagnitude<.01f)return;
        turret.rotation=Quaternion.RotateTowards(turret.rotation,Quaternion.LookRotation(flat,transform.up),turnRate*dt);
        if(!pitch)return;
        Vector3 local=turret.InverseTransformDirection(target-pitch.position);
        float angle=-Mathf.Atan2(local.y,new Vector2(local.x,local.z).magnitude)*Mathf.Rad2Deg;
        float along=Mathf.Abs(Vector3.Dot(turret.forward,transform.forward));
        float lift=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.72f,.91f,along));
        if(!aimingAtRider)angle=Mathf.Lerp(angle,Mathf.Min(angle,-roofElevation),lift);
        pitch.localRotation=Quaternion.RotateTowards(pitch.localRotation,Quaternion.Euler(Mathf.Clamp(angle,-55,23),0,0),turnRate*dt);
    }

    internal void FireRecoil(){kick=1;}
    internal void Cancel()
    {
        Busy=false;
        SalvoPlatform=null;
        if(sight)sight.enabled=false;
        Warning?.Dispose();
        Warning=null;
    }

    private void OnDestroy(){Cancel();}
}
