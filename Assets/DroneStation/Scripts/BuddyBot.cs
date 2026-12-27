using UnityEngine;

/// <summary>Temporary invulnerable companion. No Rigidbody, collision, enemy registration or independent item procs.</summary>
[DisallowMultipleComponent]
public sealed class BuddyBot : MonoBehaviour
{
    [Header("Combat (live vehicle stats)")]
    [SerializeField, Min(0f)] private float damageMultiplier = .5f;
    [SerializeField, Min(0f)] private float fireRateMultiplier = .5f;
    [SerializeField, Range(0f, 1f)] private float pelletMultiplier = .5f;
    [SerializeField, Min(.1f)] private float detectionRangeMultiplier = 1f;
    [SerializeField, Min(.05f)] private float scanInterval = .22f;
    [SerializeField] private LayerMask shotLayers = ~0;
    [SerializeField, Min(1f)] private float aimTurnSpeed = 720f;
    [SerializeField, Range(1f,30f)] private float aimTolerance = 7f;
    [Header("Base turret stats for vehicle-free runs")]
    [SerializeField, Min(0f)] private float onFootDamage = 10f;
    [SerializeField, Min(0f)] private float onFootFireRate = 6f;
    [SerializeField, Min(0f)] private float onFootRange = 20f;
    [Header("Lifetime / formation")]
    [SerializeField, Min(1f)] private float lifetime = 90f;
    [SerializeField, Min(0f)] private float warningSeconds = 10f;
    [SerializeField, Min(.1f)] private float launchSeconds = .65f;
    [SerializeField, Min(1f)] private float hoverHeight = 2.8f;
    [SerializeField, Min(0f)] private float lateralOffset = 2.6f;
    [SerializeField, Min(0f)] private float trailingOffset = 2.3f;
    [SerializeField, Min(1f)] private float maxFollowSpeed = 65f;
    [SerializeField, Min(1f)] private float followResponse = 6f;
    [SerializeField, Min(10f)] private float teleportCatchupDistance = 100f;
    [Tooltip("Solid scenery only, ideally separate terrain/building layers. Exclude player, car and enemies if possible.")]
    [SerializeField] private LayerMask obstacleLayers = 1;
    [Header("Model / effects")]
    [SerializeField] private Transform visual;
    [SerializeField] private Transform barrelSlide;
    [SerializeField] private Transform muzzle;
    [SerializeField] private Renderer[] friendlyLights;
    [SerializeField] private LineRenderer tracer;
    private readonly System.Collections.Generic.List<LineRenderer> tracers = new System.Collections.Generic.List<LineRenderer>();
    [SerializeField] private GameObject muzzleFlash;
    [SerializeField] private ParticleSystem impactParticles;
    [SerializeField] private GameObject dissolveEffect;
    [SerializeField] private ParticleSystem exhaust;
    [SerializeField] private AudioSource hoverLoop;
    [SerializeField] private AudioClip fireSound;
    [SerializeField] private AudioClip warningSound;
    [SerializeField] private AudioClip shutdownSound;
    [SerializeField, Min(0f)] private float recoilDistance = .055f;
    [SerializeField, Min(.01f)] private float tracerDuration = .075f;
    private HordeManager manager;
    private Terrain terrain;
    private PlayerVehicleInteractor interactor;
    private Transform player;
    private Vector3 launchOrigin, lastPlayerPosition, velocity, heading, barrelRest;
    private float age, remaining, nextScan, nextShot, tracerOff, recoil, shutdownAge;
    private bool initialized, warned, shuttingDown, retired, hoverPaused;
    private Component target;
    private CapsuleCollider targetCapsule;
    private uint targetGeneration;
    private MaterialPropertyBlock block;
    private readonly HordeEnemy[] candidates = new HordeEnemy[8];
    private readonly float[] distances = new float[8];
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    public bool IsConfigured => visual != null && muzzle != null;
    public bool IsOperational => initialized && !shuttingDown && !retired && isActiveAndEnabled;
    public int FormationSlot { get; private set; }
    public float SecondsRemaining => Mathf.Max(0f, remaining);
    public Transform VisualRoot => visual;

    internal bool IsTemporary { get; private set; }

    public void Initialize(HordeManager owner, Terrain ground, int slot, float temporaryDuration = 0f)
    {
        if (initialized) return;
        initialized = true; manager = owner; terrain = ground; player = owner.Player; FormationSlot = slot;
        interactor = player.GetComponentInParent<PlayerVehicleInteractor>();
        if (interactor == null) interactor = player.GetComponentInChildren<PlayerVehicleInteractor>(true);
        heading = Vector3.ProjectOnPlane(player.forward, Vector3.up).normalized;
        if (heading.sqrMagnitude < .01f) heading = Vector3.forward;
        launchOrigin = transform.position; lastPlayerPosition = player.position;
        IsTemporary = temporaryDuration > 0f;
        remaining = IsTemporary ? temporaryDuration : Mathf.Max(1f, lifetime);
        if (IsTemporary) warningSeconds = Mathf.Min(warningSeconds, temporaryDuration * .2f);
        block = new MaterialPropertyBlock();
        if (barrelSlide != null) barrelRest = barrelSlide.localPosition;
        if (tracer != null)
        {
            tracer.useWorldSpace = true;
            tracer.positionCount = 2;
            tracer.enabled = false;
            tracers.Add(tracer);
        }
        if (muzzleFlash != null) muzzleFlash.SetActive(false);
        if (hoverLoop != null && hoverLoop.clip != null) hoverLoop.Play();
        if (exhaust != null) exhaust.Play(true);
    }

    private void Update()
    {
        if (!initialized || retired) return;
        if (manager == null || !manager.IsRunning || player == null) { Retire(); return; }
        float dt = Time.deltaTime;
        if (dt <= 0f)
        {
            if (hoverLoop != null && hoverLoop.isPlaying) { hoverLoop.Pause(); hoverPaused=true; }
            return;
        }
        if (hoverPaused) { hoverPaused=false; if(hoverLoop!=null && !shuttingDown) hoverLoop.UnPause(); }
        age += dt;
        if (shuttingDown)
        {
            shutdownAge += dt;
            visual.localScale = Vector3.one * Mathf.Max(.001f, 1f - shutdownAge/.32f);
            transform.position += Vector3.up * dt * .7f;
            if (shutdownAge >= .32f) Retire();
            return;
        }
        if (IsTemporary || age >= launchSeconds)
        {
            remaining -= dt;
            if (remaining <= 0f) { BeginShutdown(); return; }
        }
        if (age < launchSeconds)
        {
            float t = Mathf.Clamp01(age / Mathf.Max(.1f,launchSeconds));
            Vector3 p = launchOrigin + Vector3.up * (2.1f * (1f-Mathf.Pow(1f-t,3f)));
            p.y = Mathf.Max(p.y, GroundY(p)+.8f); transform.position = p;
            visual.localRotation = Quaternion.Euler(0f, t*360f, 0f);
            lastPlayerPosition=player.position;
            return;
        }
        UpdateFollow(dt);
        if (tracer != null && tracer.enabled && Time.time >= tracerOff) HideTracers();
        if (muzzleFlash != null && muzzleFlash.activeSelf && Time.time >= tracerOff) muzzleFlash.SetActive(false);
        recoil = Mathf.MoveTowards(recoil,0f,dt*7f);
        if (barrelSlide != null) barrelSlide.localPosition = barrelRest - Vector3.forward*(recoil*recoilDistance);
        UpdateWarning();
        UpdateCombat(dt);
    }

    private float GroundY(Vector3 position)
    {
        if (terrain == null || terrain.terrainData == null) return position.y-100f;
        return terrain.SampleHeight(position)+terrain.transform.position.y;
    }
    private void UpdateFollow(float dt)
    {
        Vector3 playerPos = player.position;
        Vector3 playerVelocity = (playerPos-lastPlayerPosition)/Mathf.Max(.001f,dt);
        lastPlayerPosition = playerPos;
        if (interactor != null && interactor.IsInVehicle && interactor.currentCarController != null)
        {
            Rigidbody body = interactor.currentCarController.GetComponent<Rigidbody>();
            if (body != null) playerVelocity = body.velocity;
        }
        Vector3 horizontal = Vector3.ProjectOnPlane(playerVelocity,Vector3.up);
        if (horizontal.sqrMagnitude > 2.25f && horizontal.sqrMagnitude < 6400f)
            heading = Vector3.Slerp(heading,horizontal.normalized,1f-Mathf.Exp(-dt*3f)).normalized;
        Vector3 right = Vector3.Cross(Vector3.up,heading).normalized;
        int row = FormationSlot/3;
        float side = FormationSlot%3 == 0 ? 1f : FormationSlot%3 == 1 ? -1f : 0f;
        float behind = trailingOffset + (FormationSlot%3 == 2 ? 2f : 0f) + row*2.2f;
        Vector3 desired = playerPos + right*side*(lateralOffset+row*.7f) - heading*behind;
        if (terrain != null && terrain.terrainData != null)
        {
            Vector3 start=terrain.transform.position, size=terrain.terrainData.size;
            TerrainGenerator generator=manager.TarotTerrain;
            float inset=generator!=null && generator.createBoundaryWalls ? Mathf.Clamp(generator.boundaryInset,0f,Mathf.Min(size.x,size.z)*.25f) : 0f;
            float padding=Mathf.Min(inset+1f,Mathf.Min(size.x,size.z)*.49f);
            desired.x=Mathf.Clamp(desired.x,start.x+padding,start.x+size.x-padding);
            desired.z=Mathf.Clamp(desired.z,start.z+padding,start.z+size.z-padding);
        }
        desired.y = Mathf.Max(playerPos.y + hoverHeight + row*.35f, GroundY(desired)+hoverHeight) + Mathf.Sin(age*3f+FormationSlot*2f)*.16f;
        Vector3 delta = desired-transform.position;
        if (delta.sqrMagnitude > teleportCatchupDistance*teleportCatchupDistance)
        {
            // Radio reposition / extreme catch-up. Do not retain a stale firing pose or tracer.
            transform.position = desired; velocity=Vector3.zero; target=null; nextScan=0f;
            HideTracers();
            if (muzzleFlash != null) muzzleFlash.SetActive(false);
            return;
        }
        Vector3 wanted = Vector3.ClampMagnitude(delta*followResponse,Mathf.Max(1f,maxFollowSpeed));
        velocity = Vector3.Lerp(velocity,wanted,1f-Mathf.Exp(-dt*followResponse*2f));
        Vector3 step = velocity*dt;
        if (step.sqrMagnitude > delta.sqrMagnitude && Vector3.Dot(step,delta)>0f) step=delta;
        float distance=step.magnitude;
        if (distance > .001f && obstacleLayers.value != 0 && Physics.SphereCast(transform.position,.32f,step/distance,out RaycastHit obstacle,distance+.15f,obstacleLayers,QueryTriggerInteraction.Ignore))
        {
            Vector3 travel=step/distance;
            float clear=Mathf.Max(0f,obstacle.distance-.18f);
            Vector3 rise = Vector3.up*Mathf.Min(dt*8f,1f);
            if (Physics.SphereCast(transform.position+travel*clear,.32f,Vector3.up,out RaycastHit ceiling,rise.magnitude,obstacleLayers,QueryTriggerInteraction.Ignore)) rise=Vector3.up*Mathf.Max(0f,ceiling.distance-.08f);
            step=travel*Mathf.Min(distance,clear)+rise;
            velocity=step/Mathf.Max(.001f,dt);
        }
        Vector3 next=transform.position+step;
        next.y=Mathf.Max(next.y,GroundY(next)+.65f);
        transform.position=next;
        if (hoverLoop != null) hoverLoop.pitch = Mathf.Lerp(.85f,1.3f,Mathf.InverseLerp(0f,35f,velocity.magnitude));
    }

    private bool TargetValid(Component c)
    {
        if (c == null || !c.gameObject.activeInHierarchy) return false;
        if (c is HordeEnemy enemy) return !enemy.IsDead && enemy.isActiveAndEnabled && (c!=target || enemy.SpawnGeneration==targetGeneration);
        return c is DestructibleEnemyStructure structure && structure.IsTargetable;
    }
    private static Vector3 AimPosition(Component c, CapsuleCollider capsule, Vector3 origin)
    {
        if (c is DestructibleEnemyStructure structure) return structure.GetAimPosition(origin);
        return capsule != null && capsule.enabled ? capsule.bounds.center : c.transform.position+Vector3.up;
    }
    private bool ClearLine(Component c, Vector3 point, Vector3 origin, out RaycastHit hit)
    {
        Vector3 d=point-origin; float range=d.magnitude;
        hit=default(RaycastHit);
        if (range<.001f || !Physics.Raycast(origin,d/range,out hit,range+.15f,shotLayers,QueryTriggerInteraction.Ignore)) return false;
        return (hit.collider.GetComponentInParent<ITurretDamageable>() as Component) == c;
    }
    private void Scan(float range)
    {
        target=null; targetCapsule=null;
        Vector3 origin=transform.position;
        // Priority for final boss within ordinary range, without auto-targeting collectibles.
        RunBoss boss=manager.ActiveBoss;
        Transform bossTarget=boss!=null?boss.TargetFrom(origin,range):null;
        DestructibleEnemyStructure structure=bossTarget!=null?bossTarget.GetComponent<DestructibleEnemyStructure>():null;
        if (structure!=null && structure.IsTargetable && (structure.transform.position-origin).sqrMagnitude<=range*range &&
            ClearLine(structure,structure.GetAimPosition(origin),origin,out _)) { target=structure; return; }
        for (int i=0;i<candidates.Length;i++) { candidates[i]=null; distances[i]=range*range; }
        var enemies=manager.BuddyEnemies;
        for (int i=0;i<enemies.Count;i++)
        {
            HordeEnemy e=enemies[i];
            if (e==null || e.IsDead || !e.isActiveAndEnabled) continue;
            float sqr=(e.transform.position-origin).sqrMagnitude;
            if (sqr>=distances[distances.Length-1]) continue;
            int j=distances.Length-1;
            while(j>0 && sqr<distances[j-1]) { distances[j]=distances[j-1]; candidates[j]=candidates[j-1]; j--; }
            distances[j]=sqr; candidates[j]=e;
        }
        for(int i=0;i<candidates.Length;i++)
        {
            HordeEnemy enemy=candidates[i]; if(enemy==null) break;
            CapsuleCollider capsule=enemy.GetComponent<CapsuleCollider>();
            if (!ClearLine(enemy,AimPosition(enemy,capsule,origin),origin,out _)) continue;
            target=enemy; targetCapsule=capsule; targetGeneration=enemy.SpawnGeneration; return;
        }
    }
    private void HideTracers()
    {
        foreach (var line in tracers) line.enabled = false;
    }

    private void ShowTracer(int index, Vector3 origin, Vector3 end)
    {
        if (tracer == null) return;
        if (index == tracers.Count) tracers.Add(Instantiate(tracer, tracer.transform.parent));
        var line = tracers[index];
        line.SetPosition(0, origin);
        line.SetPosition(1, end);
        line.enabled = true;
    }

    private void UpdateCombat(float dt)
    {
        CarStats stats=manager.BuddyStats;
        if (stats == null && !(IsTemporary && RunChallenge.OnFoot)) return;
        if (damageMultiplier <= 0f || fireRateMultiplier <= 0f) return;
        float range = stats != null
            ? Mathf.Min(stats.turretDetectionRange * detectionRangeMultiplier, stats.turretMaxShotDistance)
            : onFootRange * detectionRangeMultiplier;
        if (range<=0f) return;
        if (!TargetValid(target) || (target.transform.position-transform.position).sqrMagnitude>range*range)
        { target=null; targetCapsule=null; }
        if (Time.time>=nextScan)
        { nextScan=Time.time+Mathf.Max(.05f,scanInterval); Scan(range); }
        Vector3 direction=target!=null?AimPosition(target,targetCapsule,transform.position)-visual.position:heading;
        if (direction.sqrMagnitude>.0001f)
        {
            Vector3 up = Mathf.Abs(Vector3.Dot(direction.normalized,Vector3.up))>.99f ? Vector3.forward : Vector3.up;
            Quaternion desired=Quaternion.LookRotation(direction.normalized,up);
            visual.rotation=Quaternion.RotateTowards(visual.rotation,desired,dt*aimTurnSpeed);
        }
        if (!TargetValid(target) || Time.time<nextShot) return;
        float rate = (stats != null ? stats.turretFireRate : onFootFireRate) * fireRateMultiplier;
        int turretPellets = stats != null ? Mathf.Max(1, stats.turretPelletsPerShot) : 1;
        int pellets = Mathf.Max(1, Mathf.CeilToInt(turretPellets * pelletMultiplier));
        float damage = (stats != null ? stats.turretDamagePerShot : onFootDamage) * damageMultiplier * turretPellets / pellets;
        if (!(rate>0f) || !(damage>0f) || float.IsNaN(rate) || float.IsInfinity(rate) || float.IsNaN(damage) || float.IsInfinity(damage)) return;
        Vector3 origin=muzzle.position, aim=AimPosition(target,targetCapsule,origin);
        Vector3 d=aim-origin;
        if (d.sqrMagnitude>range*range || Vector3.Angle(visual.forward,d)>aimTolerance) return;
        // Moving boss collider transforms may be out of date until the next physics step.
        if (target is DestructibleEnemyStructure && manager.ActiveBoss != null) Physics.SyncTransforms();
        if (!ClearLine(target,aim,origin,out RaycastHit hit)) return;
        nextShot=Time.time+1f/Mathf.Max(.01f,rate);
        HideTracers();
        // Keep the original aimed shot. Extra pellets can strike nearby enemies or scenery.
        float spread = pellets > 1 ? Mathf.Tan(stats.turretAccuracySpreadDegrees * Mathf.Deg2Rad) : 0f;
        Vector3 forward = d.normalized;
        for (int i = 0; i < pellets; i++)
        {
            Component victim = target;
            if (i > 0)
            {
                Vector2 offset = Random.insideUnitCircle * spread;
                Vector3 ray = (forward + visual.right * offset.x + visual.up * offset.y).normalized;
                if (!Physics.Raycast(origin, ray, out hit, range, shotLayers, QueryTriggerInteraction.Ignore))
                {
                    ShowTracer(i, origin, origin + ray * range);
                    continue;
                }
                victim = hit.collider.GetComponentInParent<ITurretDamageable>() as Component;
            }
            ShowTracer(i, origin, hit.point);
            if (!TargetValid(victim)) continue;
            ((ITurretDamageable)victim).TakeDamage(damage, hit.point, 0f, 0);
            if (!IsOperational || !manager.IsRunning) return;
            if (impactParticles != null)
            {
                impactParticles.transform.SetPositionAndRotation(hit.point+hit.normal*.035f,Quaternion.LookRotation(hit.normal));
                impactParticles.Emit(8);
            }
        }
        tracerOff=Time.time+Mathf.Max(.01f,tracerDuration);
        if (muzzleFlash!=null) { muzzleFlash.SetActive(true); muzzleFlash.transform.localRotation=Quaternion.Euler(0f,0f,Random.Range(0f,360f)); }
        recoil=1f;
        if (fireSound!=null) AudioManager.Play3D(fireSound,origin,.6f,1,2,45);
    }
    private void UpdateWarning()
    {
        bool warning=remaining<=warningSeconds;
        if (warning && !warned) { warned=true; if(warningSound!=null) AudioManager.Play3D(warningSound,transform.position,.85f,1,2,60); }
        if (friendlyLights!=null)
        {
            Color color=warning?Color.Lerp(new Color(.1f,1f,.85f),new Color(1f,.35f,.04f),Mathf.PingPong(age*3f,1f)):new Color(.12f,1f,.85f);
            block.Clear(); block.SetColor(EmissionId,color*2.5f);
            foreach(Renderer r in friendlyLights) if(r!=null) r.SetPropertyBlock(block);
        }
    }
    private void BeginShutdown()
    {
        if (shuttingDown) return;
        shuttingDown=true; target=null;
        HideTracers();
        if(muzzleFlash!=null) muzzleFlash.SetActive(false);
        if(hoverLoop!=null) hoverLoop.Stop();
        if(exhaust!=null) exhaust.Stop(true,ParticleSystemStopBehavior.StopEmitting);
        if(shutdownSound!=null) AudioManager.Play3D(shutdownSound,transform.position,.8f,1,2,65);
        if(dissolveEffect!=null) { GameObject fx=Instantiate(dissolveEffect,transform.position,Quaternion.identity); Destroy(fx,2.4f); }
    }
    public void Retire() { if(retired) return; retired=true; gameObject.SetActive(false); Destroy(gameObject); }
    private void OnDisable() { if(hoverLoop!=null) hoverLoop.Stop(); }
}
