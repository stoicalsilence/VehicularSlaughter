using System;
using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(menuName = "Tarot/Effects/Sun", fileName = "Effect_Sun")]
public sealed class TarotSunEffect : TarotEffect
{
    [Header("Tower Prefab")]
    [Tooltip("Legacy standalone tower prefab. Used when Placement Prefab is not assigned.")]
    [SerializeField] private SolarTowerAttack towerPrefab;
    [Tooltip("Optional outer prefab containing exactly one SolarTowerAttack. Assign the animated parent prefab here.")]
    [SerializeField] private GameObject placementPrefab;
    [Tooltip("Time after spawning the outer prefab before enabling tower targeting and initializing its attack. Match the placement animation. The attack's own initial grace follows this delay.")]
    [SerializeField, Min(0f)] private float placementAnimationSeconds = 1f;
    [SerializeField, Min(10f)] private float minimumSpawnDistance = 70f;
    [SerializeField, Min(10f)] private float maximumSpawnDistance = 110f;

    [Header("Spawn Timing (seconds)")]
    [Tooltip("Time after selecting The Sun before the first tower is spawned.")]
    [SerializeField, Min(0f)] private float minimumFirstSpawnDelay = 10f;
    [SerializeField, Min(0f)] private float maximumFirstSpawnDelay = 25f;
    [Tooltip("Time after destroying a tower before its replacement is spawned.")]
    [FormerlySerializedAs("replacementDelay")]
    [SerializeField, Min(1f)] private float minimumReplacementDelay = 120f;
    [SerializeField, Min(1f)] private float maximumReplacementDelay = 180f;
    [Tooltip("Retry interval if no valid terrain placement is found.")]
    [SerializeField, Min(1f)] private float failedPlacementRetry = 3f;

    [Header("Optional distant relocation (no rewards)")]
    [SerializeField] private bool relocateWhenOutrun = true;
    [SerializeField, Min(30f)] private float relocationDistance = 320f;
    [SerializeField, Min(1f)] private float timeOutsideRange = 35f;

    public override TarotLifetime Lifetime => TarotLifetime.Recurring;

    private static float RollDelay(float minimum, float maximum, float floor)
    {
        minimum = Mathf.Max(floor, minimum);
        maximum = Mathf.Max(minimum, maximum);
        return UnityEngine.Random.Range(minimum, maximum);
    }

    private GameObject SpawnPrefab => placementPrefab != null ? placementPrefab :
        towerPrefab != null ? towerPrefab.gameObject : null;

    private static SolarTowerAttack FindTower(GameObject root)
    {
        if (root == null || !root.activeSelf) return null;
        SolarTowerAttack[] attacks = root.GetComponentsInChildren<SolarTowerAttack>(true);
        if (attacks.Length != 1) return null;
        SolarTowerAttack attack = attacks[0];
        // Prefab assets are not active in a scene; check local active flags instead.
        for (Transform t = attack.transform; t != null; t = t.parent)
        {
            if (!t.gameObject.activeSelf) return null;
            if (t == root.transform) return attack;
        }
        return null;
    }

    public override bool CanOffer(TarotEffectContext c)
    {
        if (c.Horde == null || c.Horde.TarotTerrain == null || c.Horde.TarotTerrain.terrain == null ||
            !TarotGameplayUtility.LivingPlayer(c)) return false;
        SolarTowerAttack attack = FindTower(SpawnPrefab);
        if (attack == null || !attack.enabled || !attack.IsConfigured) return false;
        var structure = attack.GetComponent<DestructibleEnemyStructure>();
        return structure != null && structure.enabled && structure.HasSolidCollider &&
            attack.GetComponent<HordeEnemy>() == null;
    }

    public override ITarotEffectRuntime Activate(TarotEffectContext c)
    {
        if (!CanOffer(c)) throw new InvalidOperationException("Sun: missing terrain, tower prefab setup or living player.");
        return new Runtime(c, this);
    }

    private sealed class Runtime : ITarotEffectRuntime
    {
        private sealed class TowerInstance
        {
            public GameObject Root;
            public DestructibleEnemyStructure Structure;
            public SolarTowerAttack Attack;
            public float ReadyAt;
            public bool Initialized;
        }

        private readonly TarotEffectContext context;
        private readonly TarotSunEffect settings;
        private readonly PlayerHealth player;
        private TowerInstance tower;
        private float nextSpawn, outsideTime, nextRelocationAttempt;
        private bool ended;

        public Runtime(TarotEffectContext context, TarotSunEffect settings)
        {
            this.context = context;
            this.settings = settings;
            player = TarotGameplayUtility.FindHealth(context);
            nextSpawn = context.ElapsedSeconds + RollDelay(
                settings.minimumFirstSpawnDelay, settings.maximumFirstSpawnDelay, 0f);
        }

        private TowerInstance Spawn()
        {
            float min = Mathf.Max(10f, settings.minimumSpawnDistance), max = Mathf.Max(min, settings.maximumSpawnDistance);
            GameObject go = context.Horde.TarotTerrain.SpawnRuntimePOI(settings.SpawnPrefab, player.transform.position, min, max);
            if (go == null) return null;
            try
            {
                var attack = FindTower(go);
                var structure = attack != null ? attack.GetComponent<DestructibleEnemyStructure>() : null;
                if (structure == null || !structure.enabled || !attack.enabled || !attack.IsConfigured)
                    throw new InvalidOperationException("Sun: spawned prefab needs one active configured tower child with an enabled structure.");

                float delay = settings.placementPrefab != null ? Mathf.Max(0f, settings.placementAnimationSeconds) : 0f;
                var instance = new TowerInstance
                {
                    Root = go,
                    Structure = structure,
                    Attack = attack,
                    ReadyAt = context.ElapsedSeconds + delay
                };
                // The attack remains enabled so its custom Start/placement FX run normally.
                // Its ready flag remains false until Initialize is called.
                if (delay > 0f) structure.enabled = false;
                else FinishPlacement(instance);
                return instance;
            }
            catch { go.SetActive(false); UnityEngine.Object.Destroy(go); throw; }
        }

        private void FinishPlacement(TowerInstance instance)
        {
            if (instance.Initialized) return;
            try
            {
                instance.Structure.enabled = true;
                instance.Structure.Initialize(context.Horde);
                instance.Attack.Initialize(context.Horde, player);
                instance.Structure.DestroyedByDamage += OnDestroyed;
                instance.Initialized = true;
            }
            catch { Retire(instance); throw; }
        }

        private void OnDestroyed(DestructibleEnemyStructure destroyed)
        {
            destroyed.DestroyedByDamage -= OnDestroyed;
            if (tower == null || destroyed != tower.Structure) return;
            GameObject root = tower.Root;
            // Die() already deactivates/destroys the tower child and handles rewards.
            // Destroy the enclosing animation prefab as well, without duplicating rewards.
            if (root != null && root != destroyed.gameObject)
            {
                root.SetActive(false);
                UnityEngine.Object.Destroy(root);
            }
            tower = null; outsideTime = 0f;
            nextSpawn = context.ElapsedSeconds + RollDelay(
                settings.minimumReplacementDelay, settings.maximumReplacementDelay, 1f);
        }

        public bool Tick(float dt)
        {
            if (ended || context.Horde == null || !context.Horde.IsRunning || player == null || player.CurrentHealth <= 0f) return false;
            float now = context.ElapsedSeconds;
            // A disabled structure is intentional while the hand places it. Do not
            // interpret it as a dead tower or start spawning duplicate prefabs.
            if (tower != null && (tower.Root == null || !tower.Root.activeInHierarchy ||
                tower.Structure == null || !tower.Structure.gameObject.activeInHierarchy ||
                tower.Attack == null || (tower.Initialized && !tower.Structure.IsTargetable)))
            {
                Retire(tower);
                tower = null;
                outsideTime = 0f;
            }
            if (tower == null)
            {
                if (now >= nextSpawn)
                {
                    nextSpawn = now + Mathf.Max(1f, settings.failedPlacementRetry);
                    tower = Spawn(); outsideTime = 0f;
                }
                return true;
            }
            if (!tower.Initialized)
            {
                if (now >= tower.ReadyAt) FinishPlacement(tower);
                return true;
            }
            if (!settings.relocateWhenOutrun) return true;
            float distance = Mathf.Max(settings.relocationDistance, tower.Attack.Range + 20f);
            Vector3 delta = tower.Structure.transform.position - player.transform.position; delta.y = 0f;
            outsideTime = delta.sqrMagnitude > distance * distance ? outsideTime + dt : 0f;
            if (outsideTime >= Mathf.Max(1f, settings.timeOutsideRange) && now >= nextRelocationAttempt)
            {
                nextRelocationAttempt = now + Mathf.Max(1f, settings.failedPlacementRetry);
                // Preserve the existing tower until valid new terrain placement succeeds.
                var replacement = Spawn();
                if (replacement != null)
                {
                    Retire(tower); tower = replacement; outsideTime = 0f;
                }
            }
            return true;
        }

        private void Retire(TowerInstance target)
        {
            if (target == null) return;
            if (target.Structure != null)
            {
                target.Structure.DestroyedByDamage -= OnDestroyed;
                target.Structure.Retire();
            }
            if (target.Root != null && (target.Structure == null || target.Root != target.Structure.gameObject))
            {
                target.Root.SetActive(false);
                UnityEngine.Object.Destroy(target.Root);
            }
        }

        public void End() { ended = true; Retire(tower); tower = null; }
    }
}
