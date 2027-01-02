using System;
using UnityEngine;
using Random = UnityEngine.Random;

[DisallowMultipleComponent]
[RequireComponent(typeof(SphereCollider))]
public sealed class XPCrystal : MonoBehaviour
{
    [Header("Reward")]
    [SerializeField, Range(1,32)] private int blobCount = 8;
    [SerializeField, Min(0f)] private float scatterRadius = 2.8f;
    [SerializeField] private Vector2 scatterSeconds = new Vector2(.27f,.46f);
    [SerializeField, Min(0f)] private float scatterArc = .85f;
    [Header("Presentation")]
    [SerializeField] private Transform visual;
    [SerializeField] private Transform core;
    [SerializeField] private Transform orbit;
    [SerializeField] private Transform ring;
    [SerializeField] private GameObject shatterPrefab;
    [SerializeField] private Material xpTrailMaterial;
    [SerializeField] private AudioClip shatterSound;
    [SerializeField, Range(0f,1f)] private float shatterVolume = .9f;
    [SerializeField, Min(0f)] private float bobAmplitude = .12f;
    [SerializeField] private float spinDegreesPerSecond = 38f;
    [SerializeField] private float orbitDegreesPerSecond = -70f;
    [SerializeField] private float ringDegreesPerSecond = 32f;
    [SerializeField, Min(0f)] private float appearDuration = .45f;
    private SphereCollider hitbox;
    private XPBlobPool pool;
    private PlayerLevelSystem recipient;
    private Terrain terrain;
    private bool initialized, spent, counted;
    private float born, phase;
    private Vector3 visualBase;
    private static int activeCount;
    public static bool HasActive => activeCount > 0;
    public bool IsAlive => !spent && isActiveAndEnabled;
    public bool IsTargetable => initialized && IsAlive && hitbox != null && hitbox.enabled;
    public float ExpiresAt { get; private set; } = float.PositiveInfinity;
    public Vector3 AimPosition => hitbox != null ? transform.TransformPoint(hitbox.center) : transform.position + Vector3.up*1.25f;
    public Vector3 MarkPosition => AimPosition + Vector3.up*1.65f;
    public event Action<XPCrystal> Invalidated;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistry() { activeCount = 0; }
    private void Awake()
    {
        hitbox = GetComponent<SphereCollider>();
        hitbox.isTrigger = true;
        if (visual != null) visualBase = visual.localPosition;
    }
    private void OnEnable()
    {
        born = Time.time; phase = Random.value*6.283185f;
        if (!counted) { activeCount++; counted = true; }
    }
    private void OnDisable()
    {
        if (counted) { activeCount = Mathf.Max(0,activeCount-1); counted = false; }
        Invalidated?.Invoke(this);
    }
    public void Initialize(XPBlobPool xpPool, PlayerLevelSystem level, Terrain ground, float expiresAt)
    {
        pool = xpPool; recipient = level; terrain = ground; ExpiresAt = expiresAt;
        initialized = pool != null && recipient != null;
    }
    public static XPCrystal FromHit(Collider col)
    {
        if (col == null || !col.enabled || !col.gameObject.activeInHierarchy || !col.isTrigger) return null;
        XPCrystal crystal = col.GetComponent<XPCrystal>();
        return crystal != null && crystal.IsTargetable ? crystal : null;
    }
    public static bool IsPlayerWeaponHit(Collider col) => BossRocketTarget.IsWeaponHit(col) || FromHit(col) != null;
    private void Update()
    {
        float t = Time.time-born;
        float dt = Time.deltaTime;
        if (visual != null)
        {
            visual.localPosition = visualBase + Vector3.up*(Mathf.Sin(t*2.7f+phase)*bobAmplitude);
            float u = appearDuration <= 0f ? 1f : Mathf.Clamp01(t/appearDuration);
            float ease = 1f + 2.7f*Mathf.Pow(u-1f,3f) + 1.7f*Mathf.Pow(u-1f,2f);
            visual.localScale = Vector3.one*Mathf.Max(.01f,ease);
        }
        if (core != null) core.Rotate(Vector3.up,spinDegreesPerSecond*dt,Space.Self);
        if (orbit != null) orbit.Rotate(Vector3.up,orbitDegreesPerSecond*dt,Space.Self);
        if (ring != null) ring.Rotate(Vector3.up,ringDegreesPerSecond*dt,Space.Self);
    }
    private void OnTriggerEnter(Collider other) => TryCollector(other);
    private void OnTriggerStay(Collider other) => TryCollector(other);
    private void TryCollector(Collider other)
    {
        if (!IsTargetable || other == null || other.isTrigger) return;
        if (other is CharacterController controller && controller.GetComponent<PlayerHealth>() != null)
        {
            TryShatter(controller.velocity.sqrMagnitude > .01f ? controller.velocity.normalized : controller.transform.forward);
            return;
        }
        if (other.attachedRigidbody == null) return;
        CarController car = other.attachedRigidbody.GetComponent<CarController>();
        if (car == null || car.IsVehicleWrecked) return;
        // Do not let an enemy vehicle or the player's disabled seat collider collect it.
        HordeManager horde = HordeManager.Instance;
        if (horde == null || car != horde.TarotVehicle) return;
        Vector3 direction = other.attachedRigidbody.velocity;
        TryShatter(direction.sqrMagnitude > .01f ? direction.normalized : car.transform.forward);
    }
    public bool TryShatter(Vector3 impactDirection)
    {
        if (!IsTargetable || pool == null || !pool.IsReady || recipient == null || RunDeathSequence.Active) return false;
        HordeManager horde = HordeManager.Instance;
        if (horde != null && !horde.IsRunning) return false;
        spent = true;
        Vector3 center = AimPosition;
        Vector3 floor = transform.position;
        gameObject.SetActive(false); // hides beacon, disables hitbox, clears mark immediately
        try
        {
            int count = Mathf.Clamp(blobCount,1,32);
            float angle0 = Random.value*Mathf.PI*2f;
            Vector3 forward = Vector3.ProjectOnPlane(impactDirection,Vector3.up).normalized;
            // Snapshot the full cost before any shard can level the player up.
            float totalXP = recipient.XPRequiredForNextLevel;
            float share = Mathf.Floor(totalXP / count);
            float remainder = totalXP - share * count;
            for (int i=0;i<count;i++)
            {
                float angle = angle0 + (i+Random.Range(-.25f,.25f))*Mathf.PI*2f/count;
                float radius = Mathf.Max(0f,scatterRadius)*Random.Range(.55f,1f);
                Vector3 end = floor + new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle))*radius + forward*.35f;
                if (terrain != null) end.y = terrain.SampleHeight(end)+terrain.transform.position.y;
                end.y += .35f;
                // Whole XP shares avoid rounding short of a level for odd shard counts.
                float xp = share + Mathf.Clamp01(remainder - i);
                pool.SpawnForced(center,xp,recipient,end,
                    Random.Range(Mathf.Max(.02f,scatterSeconds.x),Mathf.Max(Mathf.Max(.02f,scatterSeconds.x),scatterSeconds.y)),
                    scatterArc*Random.Range(.75f,1.3f),xpTrailMaterial);
            }
            if (shatterPrefab != null)
            {
                GameObject fx = Instantiate(shatterPrefab,center,Quaternion.identity);
                Destroy(fx,3f);
            }
            if (shatterSound != null) AudioManager.Play3D(shatterSound,center,shatterVolume,1,1,150);
        }
        finally { Destroy(gameObject); }
        return true;
    }
    public void Retire()
    {
        if (spent) return;
        spent = true; gameObject.SetActive(false); Destroy(gameObject);
    }
}
