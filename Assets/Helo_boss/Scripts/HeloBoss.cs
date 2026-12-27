using UnityEngine;

/// <summary>Terrain-aware final encounter. The ordinary structure child owns damage and marking;
/// the separate visual rig survives that child's destruction for the crash animation.</summary>
[DisallowMultipleComponent]
public sealed class HeloBoss : ArmedRunBoss
{
    private enum State { Intro, HighAttack, Descend, GunWindup, Strafe, Recovery, Climb, Crash, Finished }
    [Header("Model (root +Z forward; visual rig contains model AND damage target)")]
    [SerializeField] private string bossName = "HELO";
    [SerializeField] private DestructibleEnemyStructure health;
    [SerializeField] private Transform visualRig, mainRotor, tailRotor, gunPivot, gunMuzzle, rocketLeft, rocketRight;
    [SerializeField] private ParticleSystem damageSmoke, criticalFire;
    [SerializeField] private ParticleSystem rotorDust, groundStrikes, coolingVapor;
    [SerializeField] private Transform ventLeft, ventRight;
    [SerializeField] private GameObject portReadyLamp, starboardReadyLamp;
    [SerializeField] private ParticleSystem portBackblast, starboardBackblast;
    [SerializeField] private GameObject recoveryWeakpoint, recoveryGlow;
    [SerializeField] private float mainRotorDegreesPerSecond = 1250f, tailRotorDegreesPerSecond = 1950f;
    [SerializeField] private AudioClip rotorLoop, windupSound, gunSound, interceptionSound;
    [SerializeField, Range(0f,1f)] private float rotorVolume=.55f, gunVolume=.7f;
    [Header("Terrain-safe flight")]
    [SerializeField, Min(5f)] private float highAltitude = 22f;
    [SerializeField, Min(3f)] private float highDistance = 26f;
    [SerializeField, Min(2f)] private float lowAltitude = 6.5f;
    [SerializeField, Min(3f)] private float lowDistance = 11f;
    [SerializeField, Min(3f)] private float strafeAltitude = 8.5f;
    [SerializeField, Min(1f)] private float minimumClearance = 4.5f;
    [SerializeField, Min(.5f)] private float rotorClearanceRadius = 5.8f;
    [SerializeField, Min(0f)] private float boundaryPadding = 7f;
    [Tooltip("Solid scenery layers. The generated Terrain is always sampled separately. Actors and HELO are ignored.")]
    [SerializeField] private LayerMask obstacleLayers = 1;
    [SerializeField, Min(1f)] private float pursuitSpeed = 40f, maximumPursuitSpeed = 65f;
    [SerializeField, Min(1f)] private float strafeSpeed = 15f, ascentSpeed = 22f, descentSpeed = 13f;
    [SerializeField, Min(0f)] private float terrainLookaheadSeconds = 1.1f;
    [SerializeField, Min(0f)] private float orbitDegreesPerSecond = 18f;
    [SerializeField, Min(0f)] private float yawDegreesPerSecond = 60f;
    [SerializeField, Range(0f,20f)] private float maximumBank = 15f;
    [Header("Cycle timing (scaled gameplay seconds)")]
    [SerializeField, Min(0f)] private float introSeconds=3f;
    [SerializeField, Min(2f)] private float highSeconds=10f, descendSeconds=2.5f, strafeSeconds=3.3f, recoverySeconds=4.5f, climbSeconds=2.5f;
    [SerializeField, Min(.1f)] private float gunWindupSeconds=.9f;
    [Tooltip("Extra descent time to find an accessible low position before retrying from above.")]
    [SerializeField, Min(0f)] private float extraDescentSeconds=4f;
    [Header("Rocket salvos")]
    [SerializeField] private bool singleRocketMode;
    [SerializeField, Range(1,4)] private int phaseOneRockets=3, phaseTwoRockets=3, phaseThreeRockets=4;
    [SerializeField, Range(1,3)] private int salvosPerHighPhase=2;
    [SerializeField, Min(.05f)] private float rocketInterval=.7f;
    [SerializeField] private Vector2 rocketFlightSeconds=new Vector2(1.9f,2.4f);
    [SerializeField, Min(0f)] private float rocketLoft=1.5f;
    [SerializeField, Min(0f)] private float rocketOnFootLead=1.65f, rocketVehicleLeadFraction=.91f, rocketMaxLead=48f;
    [SerializeField] private Vector2 rocketScatter=new Vector2(2.5f,4.5f);
    [SerializeField, Min(.5f)] private float rocketLockTime = 1.15f;
    [SerializeField, Min(0f)] private float rocketSteeringSpeed = 4f, rocketCorrectionLimit = 3.5f;
    internal override float RocketLockTime => rocketLockTime;
    internal override float RocketSteeringSpeed => rocketSteeringSpeed;
    internal override float RocketCorrectionLimit => rocketCorrectionLimit;
    [SerializeField, Min(.1f)] private float rocketRadius=5f, rocketVerticalReach=5f;
    [SerializeField, Min(0f)] private float rocketPlayerDamage=22f, rocketVehicleDamage=18f, rocketHordeDamage=100f;
    [SerializeField, Range(0f,1f)] private float rocketEdgeDamage=.5f;
    [SerializeField, Min(0f)] private float rocketKnockback=8f;
    [SerializeField] private Vector2 rocketPlayerLaunch=new Vector2(5f,3f);
    [SerializeField] private Vector3 rocketCarLaunch=new Vector3(6f,2f,.4f);
    [SerializeField, Range(1,32)] private int maximumAirborneRockets=8;
    [SerializeField, Min(.1f)] private float rocketHealth=8f, interceptionRadius=.55f;
    [Tooltip("Must be included in PlayerGun Shot Layers. Trigger only; turret rays and marking ignore it.")]
    [SerializeField, Range(0,31)] private int rocketHitLayer=7;
    [SerializeField] private LayerMask rocketDamageLayers=~0;
    [Header("Shared Moon assets (assign explicitly)")]
    [SerializeField] private GameObject rocketPrefab, rocketLaunchFX, rocketImpactFX, rocketInterceptFX;
    [SerializeField] private Material groundMarkerMaterial;
    [SerializeField] private AudioClip rocketLaunchSound, rocketIncomingSound, rocketImpactSound;
    [SerializeField, Min(.01f)] private float rocketScale=1f, rocketImpactScale=1f;
    [SerializeField] private Color warningColor=new Color(1f,.29f,.16f,.85f);
    [SerializeField, Range(0f,1f)] private float warningFill=.12f;
    [Header("Gun attack")]
    [SerializeField, Range(1,32)] private int gunProjectiles=22;
    [SerializeField, Min(.1f)] private float gunFireRate=9f, gunProjectileSpeed=55f;
    [SerializeField, Min(0f)] private float gunPlayerDamage=4f, gunCarDamage=3f, gunHordeDamage=12f;
    [SerializeField, Range(0f,15f)] private float gunSpreadDegrees=2.4f;
    [SerializeField, Min(0f)] private float gunSweepHalfWidth=3.2f;
    [SerializeField, Min(0f)] private float gunTargetLead=.45f;
    [SerializeField, Min(0f)] private float gunTrackingSpeed = 14f, gunCorrectionLimit = 16f;
    [SerializeField, Range(0f, 1f)] private float gunTrackingStrength = .9f;
    [SerializeField] private bool gunFriendlyFire=true;
    [SerializeField] private LayerMask gunHitLayers=~0;
    [SerializeField] private Material gunTracerMaterial;
    [SerializeField] private GameObject gunMuzzleFX;
    [Header("Defeat presentation (cosmetic only)")]
    [SerializeField, Min(.2f)] private float crashSeconds=3.5f;
    [SerializeField, Min(0f)] private float crashTravel=14f;
    [SerializeField] private GameObject crashExplosionFX;
    [SerializeField] private AudioClip crashSound;
    [SerializeField, Min(.01f)] private float crashExplosionScale=2.5f;
    [Header("Debug")]
    [SerializeField] private bool drawFlightGizmos=true;

    private HordeManager horde;
    private PlayerHealth player;
    private PlayerVehicleInteractor interactor;
    private CharacterController playerController;
    private CarController lastCar;
    private Rigidbody lastCarBody;
    private TerrainGenerator generator;
    private Terrain terrain;
    private MoonMortarField rockets;
    private HeloGunFire gunFire;
    private AudioSource rotorAudio;
    private LineRenderer gunCue;
    private Material cueMaterial;
    private readonly RaycastHit[] obstacleHits=new RaycastHit[32];
    private State state;
    private float age, orbitAngle, rocketDue, rocketSalvoDue, lowPlanDue, gunDue;
    private int firedInSalvo, salvosFired, firedGun, phase=1, launchSide;
    private Vector3 flightVelocity, approachRadial;
    private Vector3 gunCorrection, knockbackVelocity;
    private float ventOpening, dustBudget;
    private float verticalSpeed;
    private bool returnPass;
    private Vector3 lowPoint, strafeFrom, strafeTo, sweepFrom, sweepTo, crashFrom, crashTo, lastGoal;
    private bool initialized, aborted, defeated, finished;
    private Quaternion rigRest;
    public override string DisplayName => bossName;
    public override float HealthFraction => defeated || health==null?0f:Mathf.Clamp01(health.CurrentHealth/Mathf.Max(1f,health.MaxHealth));
    public override bool IsDefeated => defeated;
    public override bool IsFinished => finished;
    public override Transform AutomaticTarget => !defeated && health!=null && health.IsTargetable ? health.transform : null;

    private float attackMultiplier;
    public override bool TryInitialize(HordeManager manager, PlayerHealth target, float healthMultiplier, float damageMultiplier)
    {
        if(initialized || manager==null || target==null || manager.TarotTerrain==null || manager.TarotTerrain.terrain==null ||
            health==null || health.transform==transform || !health.transform.IsChildOf(transform) || !health.enabled || !health.HasSolidCollider ||
            visualRig==null || visualRig==transform || !visualRig.IsChildOf(transform) || visualRig.IsChildOf(health.transform) ||
            rocketPrefab==null || groundMarkerMaterial==null || gunMuzzle==null || gunPivot==null || rocketLeft==null || rocketRight==null)
        {Debug.LogError("HELO: assign child damage target, separate surviving visual rig, rocket assets and gun/rocket origins.",this);return false;}
        horde=manager;player=target;interactor=target.GetComponent<PlayerVehicleInteractor>();playerController=target.GetComponent<CharacterController>();
        generator=manager.TarotTerrain;terrain=generator.terrain;if(terrain.terrainData==null)return false;
        rigRest=visualRig.localRotation;
        orbitAngle=Random.Range(0f,360f);
        var camera=interactor!=null?interactor.ActiveViewCamera:null;
        if(camera!=null){Vector3 f=camera.transform.forward;orbitAngle=Mathf.Atan2(f.x,f.z)*Mathf.Rad2Deg+Random.Range(-35f,35f);}
        Vector3 live=LivePosition(), p=live;float best=-1f;
        // Arrive from outside the usual engagement distance instead of popping into the low window.
        for(int i=0;i<8;i++)
        {
            float angle=orbitAngle+i*45f;Vector3 candidate=ClampMap(live+Quaternion.Euler(0,angle,0)*Vector3.forward*(highDistance+28f),Mathf.Max(boundaryPadding,rotorClearanceRadius));
            float distance=(new Vector2(candidate.x-live.x,candidate.z-live.z)).sqrMagnitude;
            if(distance>best){best=distance;p=candidate;}
            if(distance>Mathf.Pow(highDistance+22f,2f))break;
        }
        orbitAngle=Mathf.Atan2(p.x-live.x,p.z-live.z)*Mathf.Rad2Deg;
        p=AtAltitude(p,highAltitude+7f);transform.SetPositionAndRotation(p,LookHorizontal(live-p));
        attackMultiplier = damageMultiplier;
        health.Initialize(horde, healthMultiplier, applyThreat: false);
        health.DestroyedByDamage+=OnDestroyedByDamage;
        health.KnockbackReceived += OnKnockback;
        rockets=new MoonMortarField(horde,player,maximumAirborneRockets,24);
        gunFire=new HeloGunFire(this,horde,player,gunTracerMaterial);
        if(rotorLoop!=null)
        {
            rotorAudio=gameObject.AddComponent<AudioSource>();rotorAudio.clip=rotorLoop;rotorAudio.playOnAwake=false;rotorAudio.loop=true;
            rotorAudio.spatialBlend=1f;rotorAudio.dopplerLevel=0f;rotorAudio.rolloffMode=AudioRolloffMode.Linear;
            rotorAudio.minDistance=7f;rotorAudio.maxDistance=115f;rotorAudio.volume=rotorVolume;rotorAudio.Play();
            gameObject.AddComponent<MoonMortarPauseAudio>().Bind(rotorAudio);
        }
        SetFX(damageSmoke,false);SetFX(criticalFire,false);
        initialized=true;Enter(State.Intro);return true;
    }
    private CarController OccupiedCar => interactor!=null && interactor.IsInVehicle?interactor.currentCarController:null;
    internal override Vector3 RocketAim(float remaining)
    {
        float lead = OccupiedCar != null ? remaining * Mathf.Clamp01(rocketVehicleLeadFraction) : Mathf.Min(remaining, rocketOnFootLead);
        return LivePosition() + Vector3.ClampMagnitude(TargetVelocity() * lead, rocketMaxLead);
    }

    internal override void DamageTarget(float amount)
    {
        var car = OccupiedCar;
        float thorns = car != null ? car.VehicleThornsDamage : player.thornsDamage;
        if (player.TakeDamage(amount * attackMultiplier) && thorns > 0f && health != null && health.IsTargetable)
            health.TakeDamage(thorns, 0);
    }

    private void OnKnockback(Vector3 source, float force)
    {
        Vector3 away = Vector3.ProjectOnPlane(transform.position - source, Vector3.up);
        if (away.sqrMagnitude < .001f) away = -transform.forward;
        knockbackVelocity = Vector3.ClampMagnitude(knockbackVelocity + away.normalized * (force * .65f), 7f);
    }

    internal override void GroundStrike(Vector3 point, Vector3 normal)
    {
        if (groundStrikes == null) return;
        var puff = new ParticleSystem.EmitParams { position = point + normal * .08f };
        for (int i = 0; i < 4; i++)
        {
            puff.velocity = normal * Random.Range(1.5f, 3f) + Random.insideUnitSphere;
            groundStrikes.Emit(puff, 1);
        }
    }
    private Vector3 LivePosition(){var car=OccupiedCar;return car!=null && !car.IsVehicleWrecked?car.transform.position:player.transform.position;}
    private Vector3 TargetVelocity()
    {
        var car=OccupiedCar;Vector3 v=Vector3.zero;
        if(car!=null && !car.IsVehicleWrecked){if(lastCar!=car){lastCar=car;lastCarBody=car.GetComponent<Rigidbody>();}if(lastCarBody!=null)v=lastCarBody.velocity;}
        else if(playerController!=null && playerController.enabled)v=playerController.velocity;
        v.y=0f;return float.IsNaN(v.sqrMagnitude)||float.IsInfinity(v.sqrMagnitude)?Vector3.zero:v;
    }
    private Vector3 ClampMap(Vector3 p,float padding)
    {
        Vector3 o=terrain.transform.position,s=terrain.terrainData.size;
        float inset=(generator.createBoundaryWalls?Mathf.Clamp(generator.boundaryInset,0f,Mathf.Min(s.x,s.z)*.25f):0f)+Mathf.Max(0f,padding);
        inset=Mathf.Min(inset,Mathf.Min(s.x,s.z)*.45f);
        p.x=Mathf.Clamp(p.x,o.x+inset,o.x+s.x-inset);p.z=Mathf.Clamp(p.z,o.z+inset,o.z+s.z-inset);return p;
    }
    private float Ground(Vector3 p){return terrain.SampleHeight(ClampMap(p,0f))+terrain.transform.position.y;}
    private float SafeHeight(Vector3 p)
    {
        float radius=Mathf.Max(.5f,rotorClearanceRadius), g=Ground(p);
        g=Mathf.Max(g,Ground(p+Vector3.right*radius));g=Mathf.Max(g,Ground(p-Vector3.right*radius));
        g=Mathf.Max(g,Ground(p+Vector3.forward*radius));g=Mathf.Max(g,Ground(p-Vector3.forward*radius));
        if(obstacleLayers.value!=0)
        {
            Vector3 start=p;start.y=terrain.transform.position.y+terrain.terrainData.size.y+40f;
            float dist=Mathf.Max(1f,start.y-g+radius);
            int n=Physics.SphereCastNonAlloc(start,radius,Vector3.down,obstacleHits,dist,obstacleLayers,QueryTriggerInteraction.Ignore);
            RaycastHit[] list=obstacleHits;if(n==obstacleHits.Length){list=Physics.SphereCastAll(start,radius,Vector3.down,dist,obstacleLayers,QueryTriggerInteraction.Ignore);n=list.Length;}
            for(int i=0;i<n;i++)
            {
                var c=list[i].collider;if(c==null || c is TerrainCollider || c.transform.IsChildOf(transform) || c.GetComponentInParent<HordeEnemy>()!=null || c.GetComponentInParent<PlayerHealth>()!=null || c.GetComponentInParent<CarController>()!=null)continue;
                g=Mathf.Max(g,list[i].point.y);
            }
        }
        return g+Mathf.Max(2f,minimumClearance);
    }
    private Vector3 AtAltitude(Vector3 p,float altitude)
    {
        p=ClampMap(p,Mathf.Max(boundaryPadding,rotorClearanceRadius));p.y=Mathf.Max(Ground(p)+altitude,SafeHeight(p));return p;
    }
    private Vector3 HighGoal()
    {
        Vector3 radial=Quaternion.Euler(0,orbitAngle,0)*Vector3.forward;
        return AtAltitude(LivePosition()+Vector3.ClampMagnitude(TargetVelocity()*.45f,12f)+radial*highDistance,highAltitude);
    }
    private Vector3 PlanLow()
    {
        Vector3 live=LivePosition(), lead=Vector3.ClampMagnitude(TargetVelocity()*.75f,22f), reference=live+lead;
        Vector3 radial=approachRadial;
        Vector3 best=AtAltitude(reference+radial*lowDistance,lowAltitude);float bestScore=float.PositiveInfinity;
        // Sample multiple approach directions. Prefer positions actually within the base turret's 20m range.
        for(int i=0;i<8;i++)
        {
            Vector3 dir=Quaternion.Euler(0,i*45f,0)*radial;
            Vector3 p=AtAltitude(reference+dir*lowDistance,lowAltitude);
            float range=Vector3.Distance(p,live+Vector3.up*1.5f), travel=Vector3.Distance(p,transform.position);
            float horizontal=Vector3.Distance(new Vector3(p.x,0,p.z),new Vector3(live.x,0,live.z));
            float score=Mathf.Abs(horizontal-lowDistance)+Mathf.Max(0f,range-17f)*5f+travel*.06f;
            if(!FlightLineClear(p,live+Vector3.up*1.5f))score+=100f;
            if(score<bestScore){bestScore=score;best=p;}
        }
        return best;
    }
    private bool FlightLineClear(Vector3 a,Vector3 b)
    {
        for(int i=1;i<12;i++){Vector3 p=Vector3.Lerp(a,b,i/12f);if(p.y<Ground(p)+.35f)return false;}
        Vector3 delta=b-a;float dist=delta.magnitude;if(dist<=.01f || obstacleLayers.value==0)return true;
        int n=Physics.RaycastNonAlloc(a,delta/dist,obstacleHits,dist,obstacleLayers,QueryTriggerInteraction.Ignore);
        RaycastHit[] list=obstacleHits;if(n==obstacleHits.Length){list=Physics.RaycastAll(a,delta/dist,dist,obstacleLayers,QueryTriggerInteraction.Ignore);n=list.Length;}
        for(int i=0;i<n;i++)
        {
            var c=list[i].collider;if(c==null || c.transform.IsChildOf(transform) || c.GetComponentInParent<HordeEnemy>()!=null || c.GetComponentInParent<PlayerHealth>()!=null || c.GetComponentInParent<CarController>()!=null)continue;
            return false;
        }
        return true;
    }
    private Vector3 FollowLow(float dt)
    {
        lowPlanDue-=dt;if(lowPlanDue<=0f){lowPlanDue=.65f;lowPoint=PlanLow();}return lowPoint;
    }
    private static Quaternion LookHorizontal(Vector3 direction){direction.y=0f;return direction.sqrMagnitude>.001f?Quaternion.LookRotation(direction):Quaternion.identity;}
    private void Fly(Vector3 goal,float altitude,float speed,float dt,bool anticipate)
    {
        lastGoal=goal;Vector3 p=transform.position;Vector3 flat=goal-p;flat.y=0f;
        // Brake over distance, carrying momentum through changes of attack state.
        const float acceleration = 12f;
        float brakingSpeed = Mathf.Sqrt(2f * acceleration * flat.magnitude);
        Vector3 desiredVelocity = flat.normalized * Mathf.Min(speed, Mathf.Min(flat.magnitude * 1.5f, brakingSpeed));
        Vector3 oldVelocity = flightVelocity;
        flightVelocity = Vector3.MoveTowards(flightVelocity, desiredVelocity, acceleration * dt);
        Vector3 recoil = knockbackVelocity;
        knockbackVelocity *= Mathf.Exp(-4f * dt);
        Vector3 next = ClampMap(p + (flightVelocity + recoil) * dt, Mathf.Max(boundaryPadding, rotorClearanceRadius));
        float currentSafe = SafeHeight(p), nextSafe = SafeHeight(next);
        Vector3 look = (flightVelocity + recoil) * terrainLookaheadSeconds * (anticipate ? 1f : .65f);
        float desiredHeight = Mathf.Max(nextSafe + .6f, Ground(next) + altitude);
        if (look.sqrMagnitude > .25f)
            desiredHeight = Mathf.Max(desiredHeight, Mathf.Max(SafeHeight(next + look * .5f), SafeHeight(next + look)));
        float climb = Mathf.Clamp((desiredHeight - p.y) * 1.6f, -descentSpeed, ascentSpeed);
        verticalSpeed = Mathf.MoveTowards(verticalSpeed, climb, 14f * dt);
        next.y = Mathf.Max(currentSafe, p.y + verticalSpeed * dt);
        bool blocked = next.y < nextSafe;
        if (blocked) { next.x = p.x; next.z = p.z; }
        transform.position = next;
        // Keep looking ahead while climbing past a ridge. Resume motion from rest once clear.
        if (blocked) flightVelocity = Vector3.ClampMagnitude(flightVelocity, 1f);
        else
        {
            // A wall can clip either axis. Keep the impact separate from powered flight.
            Vector3 intended = p + (flightVelocity + recoil) * dt;
            if (Mathf.Abs(next.x - intended.x) > .0001f) flightVelocity.x = knockbackVelocity.x = 0f;
            if (Mathf.Abs(next.z - intended.z) > .0001f) flightVelocity.z = knockbackVelocity.z = 0f;
        }
        Vector3 face = LivePosition() - next;
        if (state == State.Strafe || state == State.GunWindup) face = strafeTo - strafeFrom;
        else if (flightVelocity.sqrMagnitude > 4f)
        {
            float travelWeight = state == State.HighAttack ? .23f : .65f;
            face = Vector3.Lerp(Vector3.ProjectOnPlane(face, Vector3.up).normalized, flightVelocity.normalized, travelWeight);
        }
        if (face.sqrMagnitude > .01f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, LookHorizontal(face), yawDegreesPerSecond * dt);
        Vector3 thrust = transform.InverseTransformDirection(Vector3.ClampMagnitude((flightVelocity - oldVelocity) / dt, acceleration));
        Vector3 localRecoil = transform.InverseTransformDirection(recoil);
        Quaternion tilt = rigRest * Quaternion.Euler(thrust.z * .8f - localRecoil.z, 0f, -thrust.x / acceleration * maximumBank + localRecoil.x);
        visualRig.localRotation = Quaternion.Slerp(visualRig.localRotation, tilt, 1f - Mathf.Exp(-2.8f * dt));
        if (rotorAudio != null)
        {
            float load = Mathf.Clamp01(flightVelocity.magnitude / 26f + Mathf.Max(0f,verticalSpeed) / 22f);
            rotorAudio.pitch = Mathf.MoveTowards(rotorAudio.pitch, .95f + .14f * load, .18f * dt);
        }
    }
    private float FollowSpeed()=>Mathf.Min(Mathf.Max(pursuitSpeed,maximumPursuitSpeed),Mathf.Max(pursuitSpeed,TargetVelocity().magnitude+7f));
    private void Enter(State next)
    {
        state=next;age=0f;
        if(recoveryWeakpoint!=null)recoveryWeakpoint.SetActive(next==State.Recovery);
        if(recoveryGlow!=null)recoveryGlow.SetActive(next==State.Recovery);
        if(next==State.HighAttack){salvosFired=firedInSalvo=0;rocketDue=1.1f;rocketSalvoDue=0f;returnPass=false;}
        if (next == State.Descend || next == State.Recovery || next == State.Climb)
        {
            approachRadial = Vector3.ProjectOnPlane(transform.position - LivePosition(), Vector3.up).normalized;
            if (approachRadial.sqrMagnitude < .01f) approachRadial = Vector3.forward;
            orbitAngle = Mathf.Atan2(approachRadial.x, approachRadial.z) * Mathf.Rad2Deg;
            lowPlanDue = 0f;
        }
        if(next==State.GunWindup){CommitGunRun();ShowCue(true);Play(windupSound,transform.position,.85f,100f);}
        if(next==State.Strafe){firedGun=0;gunDue=.15f;strafeFrom=transform.position;}
        if(next!=State.GunWindup && next!=State.Strafe)ShowCue(false);
        if (coolingVapor != null && next == State.Recovery) coolingVapor.Play();
    }
    public override void ManagedTick(float dt)
    {
        if(!initialized || aborted || finished || dt<=0f)return;
        age+=dt;Spin(dt,defeated?Mathf.Lerp(1f,.12f,Mathf.Clamp01(age/Mathf.Max(.1f,crashSeconds))):1f);
        if(defeated){TickCrash(dt);return;}
        if(horde==null || !horde.IsRunning || player==null || player.CurrentHealth<=0f)return;
        if(health==null || !health.IsTargetable){if(!defeated){Debug.LogError("HELO damage target was removed without a defeat event.",this);gameObject.SetActive(false);}return;}
        int newPhase=HealthFraction<=.25f?3:HealthFraction<=.65f?2:1;
        if(newPhase>phase){phase=newPhase;SetFX(damageSmoke,true);if(phase>=3)SetFX(criticalFire,true);}
        rockets.Tick(dt);if(aborted || defeated || !horde.IsRunning)return;
        gunFire.Tick(dt,gunProjectileSpeed,2f,gunPlayerDamage,gunCarDamage,gunFriendlyFire,gunHordeDamage,gunHitLayers);
        if(aborted || defeated || !horde.IsRunning)return;
        float speed=FollowSpeed();
        TickDownwash(dt);
        switch(state)
        {
            case State.Intro:
                orbitAngle+=orbitDegreesPerSecond*dt;Fly(HighGoal(),highAltitude,speed,dt,true);
                if(age>=introSeconds)Enter(State.HighAttack);break;
            case State.HighAttack:
                orbitAngle+=orbitDegreesPerSecond*dt;Fly(HighGoal(),highAltitude,speed,dt,true);TickRockets(dt);
                if(age>=Mathf.Max(3f,highSeconds-(phase-1)*.5f))Enter(State.Descend);break;
            case State.Descend:
                Fly(FollowLow(dt),lowAltitude,speed,dt,false);
                float setup = returnPass ? Mathf.Min(1.1f,descendSeconds) : descendSeconds;
                if(age>=setup && Vector3.Distance(transform.position,LivePosition()+Vector3.up*1.5f)<=19f && FlightLineClear(transform.position,LivePosition()+Vector3.up*1.5f))Enter(State.GunWindup);
                else if(age>=setup+(returnPass ? Mathf.Min(2.5f,extraDescentSeconds) : extraDescentSeconds))Enter(State.Recovery);
                break;
            case State.GunWindup:
                Fly(strafeFrom,lowAltitude,strafeSpeed,dt,false);TrackGun(0f,dt);
                if(age>=gunWindupSeconds)Enter(State.Strafe);break;
            case State.Strafe:
                Fly(strafeTo,strafeAltitude,strafeSpeed,dt,true);TickGun(dt);
                if (age >= strafeSeconds)
                {
                    if (phase >= 2 && !returnPass && Vector3.Distance(transform.position, LivePosition()) < 36f
                        && FlightLineClear(transform.position, LivePosition() + Vector3.up))
                    {
                        returnPass = true;
                        Enter(State.GunWindup);
                    }
                    else if (phase == 3 && !returnPass)
                    {
                        // Swing around once to reacquire a player who escaped the first pass.
                        returnPass = true;
                        Enter(State.Descend);
                    }
                    else Enter(State.Recovery);
                }
                break;
            case State.Recovery:
                Fly(FollowLow(dt),lowAltitude,Mathf.Min(speed, TargetVelocity().magnitude + 6f),dt,false);
                if(age>=Mathf.Max(3.2f,recoverySeconds-(phase-1)*.5f))Enter(State.Climb);break;
            case State.Climb:
                orbitAngle+=orbitDegreesPerSecond*dt;Fly(HighGoal(),highAltitude,speed,dt,true);
                if(age>=climbSeconds && transform.position.y>=Ground(transform.position)+Mathf.Max(minimumClearance,highAltitude-3f))Enter(State.HighAttack);
                else if(age>=climbSeconds+5f)Enter(State.HighAttack);break;
        }
    }
    private int SalvoCount()=>singleRocketMode?1:Mathf.Clamp(phase==1?phaseOneRockets:phase==2?phaseTwoRockets:phaseThreeRockets,1,4);
    private void TickRockets(float dt)
    {
        if(salvosFired>=Mathf.Max(1,salvosPerHighPhase))return;
        rocketDue-=dt;rocketSalvoDue-=dt;if(rocketDue>0f || rocketSalvoDue>0f || !rockets.HasCapacity)return;
        float flight=Random.Range(Mathf.Max(.25f,rocketFlightSeconds.x),Mathf.Max(Mathf.Max(.25f,rocketFlightSeconds.x),rocketFlightSeconds.y));
        Vector3 predicted = RocketAim(flight);
        Vector3 p = predicted;
        if(firedInSalvo>0)
        {
            Vector3 course = TargetVelocity();
            if (course.sqrMagnitude < 1f) course = transform.forward;
            Vector3 across = Vector3.Cross(Vector3.up, course.normalized);
            float offset = Mathf.Lerp(rocketScatter.x, rocketScatter.y, Random.value);
            p += across * (((firedInSalvo + salvosFired) % 2 == 0) ? offset : -offset);
        }
        if(!rockets.TryGround(p,1f,out Vector3 landing)){rocketDue=.3f;return;}
        Transform origin=(launchSide++%2==0?rocketLeft:rocketRight);Vector3 start=origin.position;
        var shot=new MoonMortarShot
        {
            Pilot=this, SalvoOffset=p-predicted,
            Start=start,Landing=landing,Height=Mathf.Max(0f,rocketLoft),Flight=flight,Warning=flight,WarningOffset=.12f,WarningFill=warningFill,WarningColor=warningColor,
            Radius=rocketRadius,VerticalReach=rocketVerticalReach,PlayerDamage=rocketPlayerDamage,VehicleDamage=rocketVehicleDamage,HordeDamage=rocketHordeDamage,
            Knockback=rocketKnockback,PlayerLaunch=rocketPlayerLaunch,VehicleLaunch=rocketCarLaunch,Parked=false,Structures=false,Falloff=true,Edge=rocketEdgeDamage,Layers=rocketDamageLayers,
            Owner=health,Shell=rocketPrefab,Launch=rocketLaunchFX,Impact=rocketImpactFX,Marker=groundMarkerMaterial,ShellScale=rocketScale,LaunchScale=1.2f,ImpactScale=rocketImpactScale,LaunchLifetime=1f,ImpactLifetime=5f,Tail=1.25f,
            Scorch=true,ScorchRadius=rocketRadius*.7f,ScorchLifetime=35f,ScorchFade=8f,ScorchOpacity=.72f,
            LaunchAudio=rocketLaunchSound,IncomingAudio=rocketIncomingSound,ImpactAudio=rocketImpactSound,LaunchVolume=.8f,IncomingVolume=.7f,ImpactVolume=.9f,LaunchRange=120f,IncomingRange=100f,ImpactRange=140f,IncomingLead=flight,
            Powered=true,Interceptable=true,InterceptHealth=rocketHealth,InterceptRadius=interceptionRadius,InterceptLayer=rocketHitLayer,InterceptFX=rocketInterceptFX,InterceptFXScale=.65f,InterceptAudio=interceptionSound
        };
        if(!rockets.Launch(shot)){rocketDue=.2f;return;}
        var exhaust = origin == rocketLeft ? portBackblast : starboardBackblast;
        if (exhaust != null) exhaust.Play();
        rocketDue=Mathf.Max(.15f,rocketInterval-(phase-1)*.1f);
        if(++firedInSalvo>=SalvoCount()){firedInSalvo=0;salvosFired++;rocketSalvoDue=3.2f;}
    }
    private void CommitGunRun()
    {
        gunCorrection = Vector3.zero;
        Vector3 velocity = TargetVelocity();
        Vector3 target = LivePosition() + Vector3.ClampMagnitude(velocity * (gunWindupSeconds + gunTargetLead), 32f);
        Vector3 radial=transform.position-target;radial.y=0f;if(radial.sqrMagnitude<.01f)radial=Vector3.forward;radial.Normalize();
        Vector3 tangent=Vector3.Cross(Vector3.up,radial);if(Random.value<.5f)tangent=-tangent;
        strafeFrom = transform.position;
        // Cross the target and peel away on whichever side has room inside the map.
        Vector3 left = AtAltitude(target - radial * 12f + tangent * 10f, strafeAltitude);
        Vector3 right = AtAltitude(target - radial * 12f - tangent * 10f, strafeAltitude);
        strafeTo = (left - strafeFrom).sqrMagnitude >= (right - strafeFrom).sqrMagnitude ? left : right;
        // At a corner both exits can collapse onto the same wall. Peel along its inside edge.
        if (Vector3.ProjectOnPlane(strafeTo - strafeFrom, Vector3.up).sqrMagnitude < 12f * 12f)
        {
            left = AtAltitude(strafeFrom + tangent * 20f, strafeAltitude);
            right = AtAltitude(strafeFrom - tangent * 20f, strafeAltitude);
            strafeTo = (left - strafeFrom).sqrMagnitude >= (right - strafeFrom).sqrMagnitude ? left : right;
        }
        // Let the sweep follow a car for the entire burst. Corrections for turns
        // are still limited, so a change of direction can evade the gun.
        float burstTime = Mathf.Min(strafeSeconds, (gunProjectiles - 1) / Mathf.Max(.1f, gunFireRate));
        Vector3 projectedTravel = velocity * burstTime;
        sweepFrom=ClampMap(target-tangent*gunSweepHalfWidth,1f);
        sweepTo=ClampMap(target+projectedTravel+tangent*gunSweepHalfWidth,1f);
        sweepFrom.y=Ground(sweepFrom)+.85f;sweepTo.y=Ground(sweepTo)+.85f;
    }
    private void AimGun(Vector3 p){Vector3 d=p-gunPivot.position;if(d.sqrMagnitude>.001f)gunPivot.rotation=Quaternion.LookRotation(d,Vector3.up);}
    private Vector3 TrackGun(float progress, float dt)
    {
        Vector3 lane = Vector3.Lerp(sweepFrom, sweepTo, progress);
        Vector3 velocity = TargetVelocity();
        float delay = state == State.GunWindup ? Mathf.Max(0f, gunWindupSeconds - age) : 0f;
        Vector3 target = LivePosition() + Vector3.up * .9f + velocity * delay;
        Vector3 wanted = target;
        // Refine flight time using the predicted range, especially for a fleeing car.
        for (int i = 0; i < 3; i++)
        {
            float flightTime = Vector3.Distance(gunMuzzle.position, wanted) / Mathf.Max(1f, gunProjectileSpeed);
            wanted = target + velocity * Mathf.Min(flightTime, 2f);
        }
        Vector3 correction = Vector3.ProjectOnPlane(wanted - lane,Vector3.up);
        gunCorrection = Vector3.MoveTowards(gunCorrection, Vector3.ClampMagnitude(correction * gunTrackingStrength, gunCorrectionLimit), gunTrackingSpeed * dt);
        Vector3 aim = ClampMap(lane + gunCorrection, 1f);
        aim.y = Ground(aim) + .9f;
        AimGun(aim);
        if (gunCue != null) { gunCue.SetPosition(0,gunMuzzle.position); gunCue.SetPosition(1,aim); }
        return aim;
    }
    private void TickGun(float dt)
    {
        if(firedGun>=gunProjectiles){ShowCue(false);return;}
        float t=gunProjectiles<=1?.5f:(float)firedGun/(gunProjectiles-1);
        Vector3 aim=TrackGun(t,dt);
        gunDue-=dt;if(gunDue>0f)return;
        Vector3 direction=(aim-gunMuzzle.position).normalized;
        if(direction.sqrMagnitude>.001f)
        {
            direction=Quaternion.LookRotation(direction)*Quaternion.Euler(Random.Range(-gunSpreadDegrees,gunSpreadDegrees),Random.Range(-gunSpreadDegrees,gunSpreadDegrees),0f)*Vector3.forward;
            gunFire.Launch(gunMuzzle.position,direction);SpawnFX(gunMuzzleFX,gunMuzzle.position,gunMuzzle.rotation,1f,.4f);Play(gunSound,gunMuzzle.position,gunVolume,85f);
        }
        firedGun++;gunDue+=1f/Mathf.Max(.1f,gunFireRate);
    }
    private void ShowCue(bool show)
    {
        if(show && gunCue==null)
        {
            var go=new GameObject("HELO gun run telegraph",typeof(LineRenderer));go.transform.SetParent(transform,false);
            gunCue=go.GetComponent<LineRenderer>();gunCue.useWorldSpace=true;gunCue.positionCount=2;gunCue.startWidth=.065f;gunCue.endWidth=.12f;
            if(gunTracerMaterial!=null)gunCue.sharedMaterial=gunTracerMaterial;else {var shader=Shader.Find("Sprites/Default");if(shader!=null){cueMaterial=new Material(shader);gunCue.sharedMaterial=cueMaterial;}}
            gunCue.startColor=new Color(1f,.52f,.12f,.85f);gunCue.endColor=new Color(1f,.26f,.08f,.7f);gunCue.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;gunCue.receiveShadows=false;
        }
        if(gunCue!=null)gunCue.enabled=show;if(show)TrackGun(0f,0f);
    }
    private void TickDownwash(float dt)
    {
        bool arming = state == State.HighAttack && salvosFired < salvosPerHighPhase && Mathf.Max(rocketDue,rocketSalvoDue) < .55f;
        if (portReadyLamp != null) portReadyLamp.SetActive(arming && (launchSide & 1) == 0);
        if (starboardReadyLamp != null) starboardReadyLamp.SetActive(arming && (launchSide & 1) != 0);
        ventOpening = Mathf.MoveTowards(ventOpening, state == State.Recovery ? 1f : 0f, dt * 3f);
        if (ventLeft != null) ventLeft.localRotation = Quaternion.Euler(0,0,-58f * ventOpening);
        if (ventRight != null) ventRight.localRotation = Quaternion.Euler(0,0,58f * ventOpening);
        if (rotorDust == null) return;
        Vector3 p = transform.position;
        float proximity = Mathf.Clamp01(1f - (p.y - Ground(p) - 4f) / 9f);
        dustBudget += proximity * 21f * dt;
        while (dustBudget >= 1f)
        {
            dustBudget -= 1f;
            Vector2 circle = Random.insideUnitCircle.normalized;
            Vector3 outward = new Vector3(circle.x,0,circle.y);
            Vector3 at = p + outward * Random.Range(2f,4.5f);
            at.y = Ground(at) + .25f;
            var mote = new ParticleSystem.EmitParams { position = at, velocity = outward * Random.Range(2f,4.5f) + Vector3.up * .7f };
            rotorDust.Emit(mote,1);
        }
    }
    private static void SetFX(ParticleSystem ps,bool on){if(ps==null)return;if(on){if(!ps.isPlaying)ps.Play(true);}else ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);}
    private void Spin(float dt,float factor){if(mainRotor!=null)mainRotor.Rotate(Vector3.up,mainRotorDegreesPerSecond*factor*dt,Space.Self);if(tailRotor!=null)tailRotor.Rotate(Vector3.right,tailRotorDegreesPerSecond*factor*dt,Space.Self);}
    private void OnDestroyedByDamage(DestructibleEnemyStructure destroyed)
    {
        if(defeated || aborted)return;defeated=true;
        rockets?.Dispose();gunFire?.Dispose();SetFX(damageSmoke,true);SetFX(criticalFire,true);
        crashFrom=transform.position;crashTo=ClampMap(crashFrom+transform.forward*crashTravel,Mathf.Max(boundaryPadding,rotorClearanceRadius));crashTo.y=Ground(crashTo)+1.4f;
        Enter(State.Crash);
        if(horde!=null)horde.MarkBossLethal(this);
    }
    private void TickCrash(float dt)
    {
        float t=Mathf.Clamp01(age/Mathf.Max(.2f,crashSeconds));Vector3 p=Vector3.Lerp(crashFrom,crashTo,t);
        p.y=Mathf.Max(Ground(p)+1.4f,Mathf.Lerp(crashFrom.y,crashTo.y,t*t));transform.position=p;
        transform.Rotate(0f,dt*38f,0f,Space.World);visualRig.localRotation=rigRest*Quaternion.Euler(22f*t,0f,52f*t);
        if(rotorAudio!=null){rotorAudio.pitch=Mathf.Lerp(1f,.4f,t);rotorAudio.volume=rotorVolume*(1f-t);}
        if(t<1f)return;
        SpawnFX(crashExplosionFX,p,Quaternion.identity,crashExplosionScale,7f);Play(crashSound,p,1f,160f);
        visualRig.gameObject.SetActive(false);finished=true;Enter(State.Finished);
    }
    private static void Play(AudioClip clip,Vector3 position,float volume,float range){if(clip!=null)AudioManager.Play3D(clip,position,volume,1,1,range);}
    private static void SpawnFX(GameObject prefab,Vector3 position,Quaternion rotation,float scale,float lifetime)
    {
        if(prefab==null)return;var go=Object.Instantiate(prefab,position,rotation);go.transform.localScale*=Mathf.Max(.01f,scale);
        foreach(var ps in go.GetComponentsInChildren<ParticleSystem>(true))ps.Play(false);Object.Destroy(go,Mathf.Max(.1f,lifetime));
    }
    public override void Abort()
    {
        if(aborted)return;aborted=true;
        if(health!=null){health.DestroyedByDamage-=OnDestroyedByDamage;health.KnockbackReceived-=OnKnockback;health.gameObject.SetActive(false);}
        rockets?.Dispose();gunFire?.Dispose();if(rotorAudio!=null)rotorAudio.Stop();ShowCue(false);
        if(cueMaterial!=null)Destroy(cueMaterial);
    }
    private void OnDisable(){if(initialized)Abort();}
    private void OnDestroy(){Abort();}
    [ContextMenu("Debug/Force high rocket state")]
    private void DebugHigh(){if(initialized && !defeated && !aborted)Enter(State.HighAttack);}
    [ContextMenu("Debug/Force low approach")]
    private void DebugLow(){if(initialized && !defeated && !aborted)Enter(State.Descend);}
    [ContextMenu("Debug/Defeat HELO")]
    private void DebugDefeat(){if(initialized && !defeated && !aborted && health!=null)health.TakeDamage(health.CurrentHealth+1f,0);}
    private void OnDrawGizmosSelected(){if(!drawFlightGizmos || !initialized)return;Gizmos.color=Color.cyan;Gizmos.DrawWireSphere(lastGoal,1f);Gizmos.DrawLine(transform.position,lastGoal);if(state==State.GunWindup || state==State.Strafe){Gizmos.color=Color.yellow;Gizmos.DrawLine(strafeFrom,strafeTo);Gizmos.DrawLine(sweepFrom,sweepTo);}}
}
