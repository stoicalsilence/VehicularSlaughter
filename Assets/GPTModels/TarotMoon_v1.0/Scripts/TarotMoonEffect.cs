using System;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Recurring, stationary artillery. Each emplacement has its own replacement timer.</summary>
[CreateAssetMenu(menuName = "Tarot/Effects/Moon", fileName = "Effect_Moon")]
public sealed class TarotMoonEffect : TarotEffect
{
    [Header("Emplacement prefab (standalone or animated wrapper)")]
    [SerializeField] private GameObject placementPrefab;
    [SerializeField, Min(0f)] private float placementAnimationSeconds = 0f;
    [Tooltip("Sample the ground under the feet at this radius to seat the chassis on slopes. Zero keeps it upright.")]
    [SerializeField, Min(0f)] private float footingSampleRadius = 1.65f;
    [Header("Population")]
    [SerializeField, Range(1, 8)] private int maximumActiveEmplacements = 2;
    [SerializeField, Min(10f)] private float minimumSpawnDistance = 120f;
    [SerializeField, Min(10f)] private float maximumSpawnDistance = 220f;
    [Header("First deployment / additional slots / replacements")]
    [SerializeField, Min(0f)] private float minimumFirstSpawnDelay = 10f;
    [SerializeField, Min(0f)] private float maximumFirstSpawnDelay = 25f;
    [Tooltip("Set both to zero to deploy all initial emplacements together.")]
    [SerializeField, Min(0f)] private float minimumAdditionalSpawnDelay = 5f;
    [SerializeField, Min(0f)] private float maximumAdditionalSpawnDelay = 15f;
    [SerializeField, Min(1f)] private float minimumReplacementDelay = 90f;
    [SerializeField, Min(1f)] private float maximumReplacementDelay = 150f;
    [SerializeField, Min(.25f)] private float failedPlacementRetry = 3f;
    [Header("Safety budgets (per Moon effect)")]
    [SerializeField, Range(1, 128)] private int maximumAirborneShells = 48;
    [SerializeField, Range(0, 128)] private int maximumScorchMarks = 24;
    [Tooltip("Print successful deployment and replacement events.")]
    [SerializeField] private bool debugLogging;

    public override TarotLifetime Lifetime => TarotLifetime.Recurring;
    private static float Roll(float a, float b, float floor = 0f)
    { a = Mathf.Max(floor, a); return UnityEngine.Random.Range(a, Mathf.Max(a, b)); }

    private static MortarEmplacementAttack FindAttack(GameObject root)
    {
        if (root == null || !root.activeSelf) return null;
        var all = root.GetComponentsInChildren<MortarEmplacementAttack>(true);
        if (all.Length != 1) return null;
        for (Transform t = all[0].transform; t != null; t = t.parent)
        {
            if (!t.gameObject.activeSelf) return null;
            if (t == root.transform) return all[0];
        }
        return null;
    }
    public override bool CanOffer(TarotEffectContext c)
    {
        if (c == null || c.Horde == null || c.Horde.TarotTerrain == null ||
            c.Horde.TarotTerrain.terrain == null || !TarotGameplayUtility.LivingPlayer(c)) return false;
        var attack = FindAttack(placementPrefab);
        if (attack == null || !attack.enabled || !attack.IsConfigured) return false;
        var structure = attack.GetComponent<DestructibleEnemyStructure>();
        return structure != null && structure.enabled && structure.HasSolidCollider && attack.GetComponent<HordeEnemy>() == null;
    }
    public override ITarotEffectRuntime Activate(TarotEffectContext c)
    {
        if (!CanOffer(c)) throw new InvalidOperationException("Moon: missing living player, terrain or configured mortar prefab.");
        return new Runtime(c, this);
    }

    private sealed class Runtime : ITarotEffectRuntime, ITarotStatusProvider
    {
        private sealed class Slot
        {
            public GameObject Root;
            public DestructibleEnemyStructure Structure;
            public MortarEmplacementAttack Attack;
            public float Due, ReadyAt;
            public bool Initialized;
            public Action<DestructibleEnemyStructure> Handler;
        }
        private readonly TarotEffectContext context;
        private readonly TarotMoonEffect settings;
        private readonly PlayerHealth player;
        private readonly PlayerVehicleInteractor interactor;
        private readonly Slot[] slots;
        private readonly MoonMortarField field;
        private bool ended;
        public TarotStatus Status
        {
            get
            {
                int deployed = 0;
                foreach (var slot in slots)
                    if (slot.Initialized && slot.Structure != null && slot.Structure.IsTargetable) deployed++;
                return new TarotStatus(TarotLifetime.Recurring, "Active emplacements", current: deployed, target: slots.Length);
            }
        }

        public Runtime(TarotEffectContext c, TarotMoonEffect s)
        {
            context = c; settings = s; player = TarotGameplayUtility.FindHealth(c);
            interactor = player.GetComponent<PlayerVehicleInteractor>();
            slots = new Slot[Mathf.Clamp(s.maximumActiveEmplacements, 1, 8)];
            float due = c.ElapsedSeconds + Roll(s.minimumFirstSpawnDelay, s.maximumFirstSpawnDelay);
            for (int i = 0; i < slots.Length; ++i)
            {
                if (i != 0) due += Roll(s.minimumAdditionalSpawnDelay, s.maximumAdditionalSpawnDelay);
                slots[i] = new Slot { Due = due };
            }
            field = new MoonMortarField(c.Horde, player, s.maximumAirborneShells, s.maximumScorchMarks);
        }
        private Vector3 Anchor()
        {
            var car = interactor != null && interactor.IsInVehicle ? interactor.currentCarController : null;
            return car != null && !car.IsVehicleWrecked ? car.transform.position : player.transform.position;
        }
        private void Spawn(Slot slot, float now)
        {
            slot.Due = now + Mathf.Max(.25f, settings.failedPlacementRetry);
            float min = Mathf.Max(10f, settings.minimumSpawnDistance);
            var root = context.Horde.TarotTerrain.SpawnRuntimePOI(settings.placementPrefab, Anchor(), min,
                Mathf.Max(min, settings.maximumSpawnDistance));
            if (root == null) return;
            slot.Root = root;
            try
            {
                float radius = settings.footingSampleRadius;
                if (radius > .01f)
                {
                    Terrain terrain = context.Horde.TarotTerrain.terrain;
                    Vector3 p = root.transform.position;
                    float dx = terrain.SampleHeight(p + Vector3.right * radius) - terrain.SampleHeight(p - Vector3.right * radius);
                    float dz = terrain.SampleHeight(p + Vector3.forward * radius) - terrain.SampleHeight(p - Vector3.forward * radius);
                    Vector3 normal = new Vector3(-dx, 2f * radius, -dz).normalized;
                    root.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal) * root.transform.rotation;
                }
                slot.Attack = FindAttack(root);
                slot.Structure = slot.Attack != null ? slot.Attack.GetComponent<DestructibleEnemyStructure>() : null;
                if (slot.Structure == null || !slot.Structure.enabled || !slot.Attack.enabled || !slot.Attack.IsConfigured)
                    throw new InvalidOperationException("Moon: spawned prefab has invalid mortar configuration.");
                slot.ReadyAt = now + Mathf.Max(0f, settings.placementAnimationSeconds);
                slot.Initialized = false;
                if (slot.ReadyAt > now) slot.Structure.enabled = false;
                else Finish(slot);
                if (settings.debugLogging) Debug.Log("Moon: mortar deployed at " + root.transform.position, root);
            }
            catch { Clear(slot, true); throw; }
        }
        private void Finish(Slot slot)
        {
            slot.Structure.enabled = true;
            slot.Structure.Initialize(context.Horde);
            slot.Attack.Initialize(context.Horde, player, field);
            slot.Handler = destroyed => OnDestroyed(slot, destroyed);
            slot.Structure.DestroyedByDamage += slot.Handler;
            slot.Initialized = true;
        }
        private void OnDestroyed(Slot slot, DestructibleEnemyStructure destroyed)
        {
            if (slot.Structure != destroyed) return;
            // Die() owns the structure child and rewards. Only remove the optional wrapper.
            Clear(slot, false);
            slot.Due = context.ElapsedSeconds + Roll(settings.minimumReplacementDelay, settings.maximumReplacementDelay, 1f);
            if (settings.debugLogging) Debug.Log("Moon: emplacement destroyed; replacement in " + (slot.Due - context.ElapsedSeconds).ToString("0.0") + "s.");
        }
        private static void Clear(Slot slot, bool retire)
        {
            var root = slot.Root; var structure = slot.Structure;
            if (structure != null && slot.Handler != null) structure.DestroyedByDamage -= slot.Handler;
            slot.Root = null; slot.Structure = null; slot.Attack = null; slot.Handler = null; slot.Initialized = false;
            if (retire && structure != null) structure.Retire();
            if (root != null && (structure == null || root != structure.gameObject))
            { root.SetActive(false); Object.Destroy(root); }
        }
        public bool Tick(float dt)
        {
            if (ended || context.Horde == null || !context.Horde.IsRunning || player == null || player.CurrentHealth <= 0f) return false;
            if (dt <= 0f) return true;
            // Shells already in flight are independent of their source emplacement.
            field.Tick(dt);
            if (ended || !context.Horde.IsRunning || player.CurrentHealth <= 0f) return false;
            float now = context.ElapsedSeconds;
            foreach (var slot in slots)
            {
                if (ended) return false;
                if (slot.Root == null || !slot.Root.activeInHierarchy || slot.Structure == null ||
                    !slot.Structure.gameObject.activeInHierarchy || slot.Attack == null ||
                    (slot.Initialized && (!slot.Structure.IsTargetable || !slot.Attack.isActiveAndEnabled)))
                {
                    if (slot.Root != null || slot.Initialized)
                    { Clear(slot, true); slot.Due = now + Roll(settings.minimumReplacementDelay, settings.maximumReplacementDelay, 1f); }
                    if (now >= slot.Due) Spawn(slot, now);
                }
                else if (!slot.Initialized)
                { if (now >= slot.ReadyAt) Finish(slot); }
                else slot.Attack.ManagedTick(dt);
            }
            return !ended;
        }
        public void End()
        {
            if (ended) return; ended = true;
            field.Dispose();
            foreach (var slot in slots) Clear(slot, true);
        }
    }
}
