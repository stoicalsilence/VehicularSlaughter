using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using Random = UnityEngine.Random;

[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public sealed partial class HordeManager : MonoBehaviour
{
    public static HordeManager Instance { get; private set; }

    [Header("References")]
    [SerializeField] private Transform player;
    [SerializeField] private HordeEnemy enemyPrefab;
    [Header("Climbing overhangs")]
    [Tooltip("Ground melee enemies build a climbable stack beside an occupied open span.")]
    [SerializeField] private bool allowEnemyStacking = true;
    [SerializeField, Min(0f)] private float stackDelay = 1.5f;
    [SerializeField, Min(.4f)] private float stackClimberInterval = .9f;
    private readonly HordeClimbSite climbSite = new HordeClimbSite();
    [Header("Horde Footstep Audio")]
    [SerializeField] private HordeFootstepAudio footstepAudio;
    [Header("Horde Death Audio")]
    [SerializeField] private HordeDeathAudio deathAudio = new HordeDeathAudio();
    [Header("Enemy Archetypes (prefabs, not modifiers)")]
    [Tooltip("Relative spawn weight of the original melee prefab. Keeps the existing Enemy Prefab reference.")]
    [SerializeField, Min(0f)] private float defaultEnemyWeight = 1f;
    [Serializable]
    private sealed class AdditionalEnemyType
    {
        public HordeEnemy prefab;
        [Tooltip("Relative weight. 0 prevents this type from appearing in random spawning.")]
        [Min(0f)] public float spawnWeight = 0.14f;
        [Min(0f)] public float unlockSeconds = 45f;
        [Tooltip("Maximum simultaneously active enemies of this prefab. 0 disables it.")]
        [Min(0)] public int maxActive = 28;
        [Min(0)] public int prewarm = 12;
    }
    [SerializeField] private AdditionalEnemyType[] additionalEnemyTypes = new AdditionalEnemyType[0];
    [SerializeField] private HordeProjectilePool rangedProjectilePool;
    [SerializeField] private XPBlobPool xpBlobPool;
    [SerializeField] private PlayerInventory playerInventory;
    [SerializeField] private DeathParticlePool deathParticlePool;
    public PlayerLevelSystem playerLevelSystem;
    public PlayerLevelRewardSystem playerLevelRewardSystem;

    [Header("Elite Variant")]
    [SerializeField, Range(0f, 1f)] private float eliteSpawnChance = 0.03f;
    [SerializeField, Min(1f)] private float eliteScale = 1.45f;
    [SerializeField, Min(1f)] private float eliteHealthMultiplier = 2.5f;
    [SerializeField, Min(1f)] private float eliteSpeedMultiplier = 1.25f;
    [SerializeField, Min(1f)] private float eliteDamageMultiplier = 1.75f;

    [Header("Enemy Drops")]
    [Tooltip("One roll per elite kill, split equally between healing and repair. Only misses can roll a crate.")]
    [SerializeField, Range(0f, 1f)] private float enemyPickupDropChance = 0.02f;
    [SerializeField] private GameObject healingPickupPrefab;
    [SerializeField] private GameObject repairPickupPrefab;
    [SerializeField] private AudioClip pickupSpawnSound;
    [SerializeField, Range(0f, 1f)] private float eliteCrateDropChance = 0.25f;
    [Tooltip("Optional override; otherwise uses the existing normal crate prefab.")]
    [SerializeField] private GameObject eliteCratePrefab;
    [SerializeField, Min(0f)] private float eliteCrateGroundOffset = 0.25f;

    [Header("EMP Variant")]
    [Tooltip("Persistent radio-controlled car. Assign explicitly; resolved once at Start if empty.")]
    [SerializeField] private CarController empTargetCar;
    [SerializeField, Range(0f, 1f)] private float empSpawnChance = 0.02f;
    [SerializeField, Min(0f)] private float empStartSeconds = 90f;
    [SerializeField, Min(0)] private int maxActiveEMP = 2;
    [SerializeField, Min(0f)] private float empSpawnCooldown = 10f;
    [SerializeField, Min(1f)] private float empSpeedMultiplier = 2.5f;
    [SerializeField, Min(0.01f)] private float empHealthMultiplier = 0.7f;
    [SerializeField, Min(0f)] private float empMinDistanceFromCar = 15f;
    [SerializeField, Min(0f)] private float empMaxDistanceFromCar = 55f;
    [Tooltip("Avoid spawning saboteurs at the car when the player is far away.")]
    [SerializeField, Min(0f)] private float empMaxPlayerDistanceFromCar = 45f;
    [SerializeField] private ParticleSystem empImpactParticlesPrefab;
    [Tooltip("Lifetime must cover all particle children (including start delays).")]
    [SerializeField, Min(0.1f)] private float empImpactEffectLifetime = 3f;
    private int activeEMPCount;
    private float nextEMPSpawnSeconds;
    public int ActiveEMPCount => activeEMPCount;
    // Total shooting-archetype count (not a modifier). Retained for compatibility.
    private int activeRangedCount;
    public int ActiveRangedCount => activeRangedCount;

    [Header("Enemy Pool")]
    [SerializeField] private int prewarmCount = 100;
    [SerializeField] private int maxPoolSize = 512;

    [Header("Continuous Spawning")]
    [SerializeField] private bool spawnWaves = true;
    [Tooltip("Base spawn rate numerator. 30 enemies / 15 seconds = 2 enemies per second.")]
    [SerializeField] private int enemiesPerWave = 30;
    [Tooltip("Base spawn rate denominator in seconds; not a discrete wave interval.")]
    [SerializeField] private float spawnInterval = 15f;
    [SerializeField] private float spawnRadius = 30f;
    [SerializeField] private float minSpawnRadius = 15f;

    [Header("Ground Detection")]
    [SerializeField] private LayerMask groundLayer;
    internal LayerMask GroundLayers => groundLayer;
    internal bool IsGroundLayer(int layer) => (groundLayer.value & (1 << layer)) != 0;
    [SerializeField] private float raycastHeight = 100f;
    [SerializeField] private float enemySpawnHeight = 1f;

    [Header("Central Update")]
    [SerializeField] private float managerTickInterval = 0.05f;

    [Header("Distance Based Updates")]
    [SerializeField] private float nearDistance = 25f;
    [SerializeField] private float mediumDistance = 60f;

    [SerializeField] private float nearUpdateInterval = 0.05f;
    [SerializeField] private float mediumUpdateInterval = 0.1f;
    [SerializeField] private float farUpdateInterval = 0.25f;

    // ==================================================
    // RUN CONFIGURATION AND STATE
    // ==================================================

    [Serializable]
    private sealed class SwarmEvent
    {
        [Min(0f)] public float startSeconds;
        // Only the old timestamp is needed for deserialization/migration.
    }

    [Header("Survival Run References")]
    [SerializeField] private TerrainGenerator terrainGenerator;
    [SerializeField] private PlayerStats playerStats;
    [Tooltip("Optional. Otherwise uses the Player transform.")]
    [SerializeField] private Transform fountainSpawnAnchor;

    [Header("Run Clock")]
    [SerializeField] private bool startAutomatically = true;
    [Tooltip("Countdown duration and time to reach maximum time-based threat. Reaching zero does not end gameplay.")]
    [SerializeField, Min(1f)] private float runDuration = 900f;

    [Header("Threat at countdown zero (before player difficulty)")]
    [SerializeField, Min(1f)] private float endSpawnMultiplier = 4f;
    [SerializeField, Min(1f)] private float endHealthMultiplier = 3f;
    [SerializeField, Min(1f)] private float endSpeedMultiplier = 1.35f;
    [SerializeField, Min(1f)] private float endDamageMultiplier = 2f;
    [SerializeField, Min(0.01f)] private float timeScalingExponent = 1.35f;

    [Header("Effect of player difficulty relative to 100%")]
    [SerializeField, Min(0f)] private float difficultySpawnInfluence = 1f;
    [SerializeField, Min(0f)] private float difficultyHealthInfluence = 1f;
    [SerializeField, Min(0f)] private float difficultySpeedInfluence = 0.2f;
    [SerializeField, Min(0f)] private float difficultyDamageInfluence = 0.65f;

    [Header("Spawn performance budget")]
    [SerializeField, Min(1)] private int normalActiveEnemyLimit = 250;
    [SerializeField, Min(1)] private int maxSpawnsPerFrame = 12;
    [SerializeField, Min(0.1f)] private float maxEnemiesPerSecond = 60f;

    [Header("Tarot Encounters")]
    [FormerlySerializedAs("replaceSwarmsWithTarot")]
    [SerializeField] private bool enableTarotSchedule = true;
    [SerializeField] private TarotEncounterDirector tarotDirector;
    [Tooltip("Debug: request one additional live Tarot draw when the run begins, independently of the normal schedule.")]
    [SerializeField] private bool debugTarotDrawOnStart;
    private bool startupTarotPending;
    private float retryFateAt;
    private float[] tarotEventTimes = new float[0];
    private int nextTarotEvent;
    [Tooltip("Bounded extra global slots for Tarot encounter enemies only. Normal spawning retains its original cap.")]
    [SerializeField, Range(0, 20)] private int tarotEventReserve = 8;
    public TarotRuntimeModifiers TarotModifiers { get; } = new TarotRuntimeModifiers();
    public TarotEncounterDirector TarotDirector => tarotDirector;
    public long TarotLethalKills { get; private set; }
    internal void RecordTarotLethalKill() { if (IsRunning) TarotLethalKills++; }
    public CarController TarotVehicle => empTargetCar;
    internal void SetRunVehicle(CarController car) => empTargetCar = car;
    public HordeEnemy TarotDefaultEnemy => enemyPrefab;
    public float TarotEstimatedSpawnRate => BossEncounterStarted ? 0f : Mathf.Min(Mathf.Max(.1f, maxEnemiesPerSecond), BaseEnemiesPerSecond * SpawnRateMultiplier);
    public float TarotEliteChance => Mathf.Clamp01(eliteSpawnChance + TarotModifiers.EliteChanceBonus);
    public float EliteCrateChance => Mathf.Clamp01(eliteCrateDropChance - TarotModifiers.CrateChanceReduction) * RunChallenge.CrateDropRate;
    public bool HasTarotEliteArchetype
    {
        get
        {
            foreach (var pool in enemyPools)
                if (pool.prefab != null && pool.prefab.CanBeElite && EffectiveSpawnWeight(pool) > 0f && pool.maxActive > 0) return true;
            return false;
        }
    }
    public bool HasActiveTarotArchetype(HordeEnemy prefab)
    {
        foreach (var pool in enemyPools) if (pool.prefab == prefab) return pool.activeCount > 0;
        return false;
    }
    public bool CanConfigureTarotEnemy(HordeEnemy prefab)
    {
        if (prefab == null || player == null || groundLayer.value == 0) return false;
        foreach (var pool in enemyPools)
            if (pool.prefab == prefab && pool.maxActive > 0 && (!pool.isRanged ||
                (rangedProjectilePool != null && rangedProjectilePool.isActiveAndEnabled && rangedProjectilePool.IsReady))) return true;
        return false;
    }
    // Explicit event spawns ignore random weights/unlock times, not archetype caps.
    // They never roll EMP or Elite; their strength comes from their configured event modifiers.
    public HordeEnemy TrySpawnTarotEnemy(HordeEnemy prefab, float health, float speed, float damage, float motion, float scale = 1f)
    {
        if (!IsRunning || BossEncounterStarted || !isActiveAndEnabled || !CanConfigureTarotEnemy(prefab)) return null;
        int cap = Mathf.Max(1, normalActiveEnemyLimit) + Mathf.Clamp(tarotEventReserve, 0, 20);
        if (activeEnemies.Count >= cap) return null;
        foreach (var pool in enemyPools)
        {
            if (!pool.AcceptsSpawn(prefab) || pool.AtCapacity) continue;
            for (int attempt = 0; attempt < 12; attempt++)
                if (TryGetSpawnPosition(out Vector3 position))
                    return SpawnFromPool(pool, position, Quaternion.identity, HordeEnemyVariant.Normal,
                        Mathf.Max(.01f, health), Mathf.Max(.01f, speed), Mathf.Max(0f, damage), Mathf.Max(1f, motion), Mathf.Max(.1f, scale), true);
            break;
        }
        return null;
    }
    private bool UseTarotSchedule => enableTarotSchedule && tarotDirector != null && tarotDirector.IsReadyForSchedule;
    [Tooltip("Elapsed gameplay seconds. If legacy swarm schedule data exists, it is used until migrated via the component context menu.")]
    [SerializeField] private float[] tarotSchedule = { 210f, 390f, 570f, 720f, 870f };
    // Serialized compatibility only; no swarm gameplay remains.
    [SerializeField, HideInInspector] private SwarmEvent[] swarms = new SwarmEvent[0];

    [ContextMenu("Migrate Old Swarm Times To Tarot Schedule")]
    private void MigrateTarotSchedule()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.Undo.RecordObject(this, "Migrate Tarot schedule");
#endif
        if (swarms != null && swarms.Length > 0) tarotSchedule = GetAuthoredTarotTimes();
        swarms = new SwarmEvent[0];
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.EditorUtility.SetDirty(this);
            UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(this);
        }
#endif
    }

    private float[] GetAuthoredTarotTimes()
    {
        var times = new List<float>();
        if (swarms != null && swarms.Length > 0)
        {
            foreach (SwarmEvent entry in swarms)
                if (entry != null && entry.startSeconds >= 0f && !float.IsInfinity(entry.startSeconds) && !float.IsNaN(entry.startSeconds)) times.Add(entry.startSeconds);
        }
        else if (tarotSchedule != null)
            foreach (float time in tarotSchedule)
                if (time >= 0f && !float.IsInfinity(time) && !float.IsNaN(time)) times.Add(time);
        times.Sort();
        return times.ToArray();
    }

    [Header("Temporary XP Fountain")]
    [SerializeField] private GameObject xpFountainPrefab;
    [SerializeField] private float[] fountainSpawnTimes = { 120f, 300f, 480f, 660f, 795f };
    [SerializeField, Min(1f)] private float fountainLifetime = 75f;
    [SerializeField, Min(0f)] private float fountainMinDistance = 35f;
    [SerializeField, Min(0f)] private float fountainMaxDistance = 90f;
    [SerializeField, Min(0.1f)] private float fountainRetryInterval = 5f;
    [SerializeField, Min(0f)] private float fountainExpiryWarning = 15f;
    [SerializeField, Min(0f)] private float fountainExpiryPulseSeconds = 7f;
    [SerializeField, Min(.1f)] private float fountainCardExitSeconds = .42f;

    [Tooltip("Optional name of the TMP countdown child inside the XP Fountain prefab.")]
    [SerializeField] private string fountainCountdownObjectName = "FountainCountdown";

    [Header("HUD (TextMeshProUGUI)")]
    [SerializeField] private TextMeshProUGUI runTimerText;
    [SerializeField] private TextMeshProUGUI difficultyText;
    [SerializeField, HideInInspector] private TextMeshProUGUI swarmStatusText;
    [SerializeField] private RectTransform fountainParent;
    private TextMeshProUGUI fountainStatusText;
    [SerializeField] private TextMeshProUGUI announcementText;

    [Header("Announcements")]
    [SerializeField] private Vector2 fountainAnnouncementPosition = new Vector2(0f, -165f);
    [SerializeField] private Color fountainColor = new Color(0.3f, 0.95f, 1f);
    [SerializeField] private AudioClip fountainSpawnSound;
    [SerializeField] private AudioClip empExplosionSound;
    [SerializeField] private AudioClip eliteDropCrateSound;

    public bool IsRunning { get; private set; }
    internal RunStatSnapshot StartingStats { get; private set; }
    public float ElapsedSeconds { get; private set; }
    public float RemainingSeconds => Mathf.Max(0f, runDuration - ElapsedSeconds);
    internal bool IsOvertime => ElapsedSeconds >= runDuration;
    internal int ClockSeconds => IsOvertime
        ? Mathf.FloorToInt(ElapsedSeconds - runDuration)
        : Mathf.CeilToInt(RemainingSeconds);
    internal string ClockText => (IsOvertime ? "+" : "") + FormatTime(ClockSeconds);
    // Read-only duration for procedural timer HUDs.
    public float RunDurationSeconds => runDuration;
    public float PlayerDifficulty
    {
        get
        {
            float value = playerStats != null ? playerStats.difficulty : 1f;
            return float.IsNaN(value) || float.IsInfinity(value) ? 1f : Mathf.Max(RunLoadout.MinDifficulty, value);
        }
    }
    public float SpawnRateMultiplier { get; private set; } = 1f;
    public float EnemyHealthMultiplier { get; private set; } = 1f;
    public float EnemySpeedMultiplier { get; private set; } = 1f;
    public float EnemyDamageMultiplier { get; private set; } = 1f;
    // Compatibility for older HUD consumers. The swarm mechanic is retired.
    public float CurrentSwarmMultiplier => 1f;
    public bool IsSwarmActive => false;
    public GameObject ActiveFountain { get; private set; }
    public float FountainSecondsRemaining => ActiveFountain != null
        ? Mathf.Max(0f, fountainExpiresAt - ElapsedSeconds) : 0f;

    public event Action<GameObject> FountainSpawned;
    public event Action FountainDespawned;

    private bool hasStarted;
    private float[] sortedFountainTimes;
    private int nextFountainIndex;
    private float fountainExpiresAt;
    private float nextFountainAttempt;
    private bool fountainPending;
    private bool fountainWasActive;
    private TextMeshProUGUI fountainDisplay;
    private RectTransform fountainBadge, fountainBar;
    private CanvasGroup fountainBadgeGroup;
    private Sequence fountainExit;
    private Vector2 fountainCardPosition;
    private float fountainAppearedAt;
    private int lastWorldFountainSeconds = -1;
    private Sequence announcementSequence;
    private Vector3 announcementBaseScale = Vector3.one;
    private int lastTimer = -1;
    private int lastDifficulty = -1;
    private int lastThreat = -1;
    private int lastFountainSeconds = -1;
    private int lastFountainMode = -1;

    public GameObject cratePrefab;
    public GameObject corruptedCratePrefab;
    public float crateSpawnInterval;
    public float corruptedCrateSpawnChance = 40;

    // Active enemies.
    private readonly List<HordeEnemy> activeEnemies =
        new List<HordeEnemy>();

    // Allows O(1) registration and removal.
    private readonly Dictionary<HordeEnemy, int> enemyIndices =
        new Dictionary<HordeEnemy, int>();

    // Every prefab has a separate inactive stack; variants of THAT prefab share its stack.
    // Consequently an Elite Ranged returns to the Ranged pool, not the Regular pool.
    private sealed class EnemyPool
    {
        internal readonly HordeEnemy prefab;
        internal readonly float weight;
        internal readonly float unlockSeconds;
        internal readonly int maxActive;
        internal readonly int prewarm;
        internal readonly bool isRanged;
        internal int activeCount;
        internal readonly Stack<HordeEnemy> inactive = new Stack<HordeEnemy>();

        // Keep ownership of existing enemies unchanged. A replacement borrows
        // the original spawn slot until the effect ends, including its limit.
        internal EnemyPool replaces, replacement;
        internal EnemyPool Settings => replaces ?? this;
        internal int SlotCount => activeCount + (replaces?.activeCount ?? 0);
        internal bool AtCapacity => SlotCount >= Settings.maxActive;
        internal bool AcceptsSpawn(HordeEnemy requested) => replacement == null &&
            (prefab == requested || (replaces != null && replaces.prefab == requested));

        internal EnemyPool(HordeEnemy prefab, float weight, float unlockSeconds,
            int maxActive, int prewarm)
        {
            this.prefab = prefab;
            // Prefab Awake has not necessarily run: inspect its component once here.
            HordeRangedAttack ranged = prefab.GetComponent<HordeRangedAttack>();
            this.isRanged = prefab.GetComponent<HordeSupportBanner>() == null && ranged != null && ranged.enabled;
            this.weight = Mathf.Max(0f, weight);
            this.unlockSeconds = Mathf.Max(0f, unlockSeconds);
            this.maxActive = Mathf.Max(0, maxActive);
            this.prewarm = Mathf.Max(0, prewarm);
        }
    }
    private readonly List<EnemyPool> enemyPools = new List<EnemyPool>();

    internal bool CanReplaceRanged(HordeEnemy original, HordeEnemy upgrade)
    {
        return original != upgrade && CanConfigureTarotEnemy(original) && CanConfigureTarotEnemy(upgrade) &&
            enemyPools.Exists(p => p.prefab == original && p.isRanged && p.weight > 0f &&
                p.replacement == null && p.replaces == null) &&
            enemyPools.Exists(p => p.prefab == upgrade && p.isRanged && p.weight == 0f &&
                p.replacement == null && p.replaces == null);
    }

    internal IDisposable ReplaceRanged(HordeEnemy original, HordeEnemy upgrade)
    {
        if (!CanReplaceRanged(original, upgrade))
            throw new InvalidOperationException("The Magician needs a ranged spawn and a zero-weight upgrade.");
        return new RangedReplacement(enemyPools.Find(p => p.prefab == original),
            enemyPools.Find(p => p.prefab == upgrade));
    }

    private sealed class RangedReplacement : IDisposable
    {
        private readonly EnemyPool original, upgrade;
        internal RangedReplacement(EnemyPool original, EnemyPool upgrade)
        {
            this.original = original;
            this.upgrade = upgrade;
            original.replacement = upgrade;
            upgrade.replaces = original;
        }

        public void Dispose()
        {
            original.replacement = null;
            upgrade.replaces = null;
        }
    }
    private readonly Dictionary<HordeEnemy, EnemyPool> owningPools =
        new Dictionary<HordeEnemy, EnemyPool>();
    private readonly HashSet<HordeEnemy> pooledEnemies =
        new HashSet<HordeEnemy>();
    private int inactiveEnemyCount;

    // Inactive parent for pooled enemies.
    private Transform poolRoot;

    private float tickTimer;

    [Header("Support Banner Auras")]
    [SerializeField, Min(0.05f)] private float supportAuraInterval = 0.15f;
    private float supportAuraTimer;
    private bool hadSupportSources;
    private readonly List<HordeSupportBanner> supportSources = new List<HordeSupportBanner>(8);
    private readonly List<DecoyCar> decoyCars = new List<DecoyCar>();

    internal void RegisterDecoyCar(DecoyCar decoy) => decoyCars.Add(decoy);
    internal void UnregisterDecoyCar(DecoyCar decoy) => decoyCars.Remove(decoy);
    private PlayerVehicleInteractor supportVehicleInteractor;

    // Centralized aura pass: no overlap queries, no per-target source dictionaries,
    // no per-enemy coroutines. The active list already contains every pooled archetype.
    private void RefreshSupportAuras(bool refreshVisuals)
    {
        supportSources.Clear();
        for (int i = 0; i < activeEnemies.Count; i++)
        {
            HordeEnemy enemy = activeEnemies[i];
            if (enemy == null || enemy.IsDead || !enemy.isActiveAndEnabled) continue;
            HordeSupportBanner banner = enemy.SupportBanner;
            if (banner == null || !banner.isActiveAndEnabled) continue;
            banner.CacheAuraCenter();
            supportSources.Add(banner);
            if (refreshVisuals) banner.RefreshAuraVisual(groundLayer);
        }
        if (supportSources.Count == 0 && !hadSupportSources) return;
        hadSupportSources = supportSources.Count != 0;
        for (int i = 0; i < activeEnemies.Count; i++)
        {
            HordeEnemy enemy = activeEnemies[i];
            if (enemy == null || enemy.IsDead || !enemy.isActiveAndEnabled || enemy.IsSupportBanner) continue;
            float speed = 1f, damage = 1f, damageTaken = 1f;
            Vector3 position = enemy.transform.position;
            for (int j = 0; j < supportSources.Count; j++)
            {
                HordeSupportBanner banner = supportSources[j];
                if (!banner.Contains(position)) continue;
                speed = Mathf.Max(speed, banner.BuffSpeed);
                damage = Mathf.Max(damage, banner.BuffDamage);
                damageTaken = Mathf.Min(damageTaken, banner.BuffDamageTaken);
            }
            enemy.SetSupportBuff(speed, damage, damageTaken);
        }
    }

    private void ClearSupportAuras()
    {
        for (int i = 0; i < activeEnemies.Count; i++)
        {
            HordeEnemy enemy = activeEnemies[i];
            if (enemy == null) continue;
            enemy.SetSupportBuff(1f, 1f, 1f);
            if (enemy.SupportBanner != null) enemy.SupportBanner.ResetForPool();
        }
        supportSources.Clear();
        hadSupportSources = false;
        supportAuraTimer = 0f;
    }

    private Vector3 GetSupportTarget(Vector3 fallback)
    {
        if (supportVehicleInteractor == null && player != null)
        {
            PlayerHealth health = player.GetComponentInParent<PlayerHealth>();
            if (health == null) health = player.GetComponentInChildren<PlayerHealth>(true);
            if (health != null) supportVehicleInteractor = health.GetComponent<PlayerVehicleInteractor>();
        }
        if (supportVehicleInteractor != null && supportVehicleInteractor.IsInVehicle)
        {
            CarController car = supportVehicleInteractor.currentCarController;
            if (car != null && !car.IsVehicleWrecked) return car.transform.position;
        }
        return fallback;
    }

    private float spawnCredit;
    private int runActiveLimit = int.MaxValue;

    public bool WaveSpawningEnabled => spawnWaves;
    public float BaseEnemiesPerSecond => Mathf.Max(0, enemiesPerWave) / Mathf.Max(0.1f, spawnInterval);

    // Fractional spawn credit keeps the original average spawn rate but avoids large
    // simultaneous waves. Credit is discarded when capped or when spawn attempts fail.
    private void TickRunSpawning(float deltaTime, float rateMultiplier, int activeLimit, int maxPerFrame)
    {
        if (!IsRunning || !isActiveAndEnabled) return;
        runActiveLimit = Mathf.Max(1, activeLimit);
        if (!spawnWaves)
        {
            spawnCredit = 0f;
            return;
        }
        if (deltaTime <= 0f || player == null || enemyPools.Count == 0) return;

        int available = runActiveLimit - activeEnemies.Count;
        if (available <= 0)
        {
            spawnCredit = 0f;
            return;
        }

        int frameLimit = Mathf.Max(1, maxPerFrame);
        spawnCredit = Mathf.Min(frameLimit, spawnCredit + deltaTime * BaseEnemiesPerSecond * Mathf.Max(0f, rateMultiplier));
        int count = Mathf.Min(Mathf.FloorToInt(spawnCredit), available);
        spawnCredit -= count;
        for (int i = 0; i < count; i++)
        {
            if (TarotModifiers.HasSpawnOptions &&
                TarotModifiers.TrySpawnOption(EligibleEnemySpawnWeight())) continue;
            if (TryGetSpawnPosition(out Vector3 position))
                SpawnEnemy(position);
        }

        if (activeEnemies.Count >= runActiveLimit) spawnCredit = 0f;
    }

    public Transform Player => player;
    // Runtime world threats use the same terrain placement and XP pool as the horde.
    public TerrainGenerator TarotTerrain => terrainGenerator;
    internal DesertTornado Tornado { get; set; }
    public HordeProjectilePool PatrolProjectiles => rangedProjectilePool;
    public XPBlobPool TarotXP => xpBlobPool;

    internal IReadOnlyList<HordeEnemy> ActiveEnemies => activeEnemies;
    public int ActiveEnemyCount => activeEnemies.Count;
    public int PooledEnemyCount => inactiveEnemyCount;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError("Multiple HordeManagers detected!");
            enabled = false;
            return;
        }

        Instance = this;
        if (RunChallenge.Active == ChallengeId.Short) runDuration = 300f;
        if (RunChallenge.Active == ChallengeId.Long) runDuration = 1800f;
        if (RunChallenge.Active == ChallengeId.ZergRush) maxEnemiesPerSecond *= 3f;
        deathAudio.Initialize(transform);
        if (footstepAudio == null)
            footstepAudio = GetComponent<HordeFootstepAudio>();

        if (playerStats == null && player != null)
            playerStats = player.GetComponentInParent<PlayerStats>();
        if (playerInventory == null && player != null)
            playerInventory = player.GetComponentInParent<PlayerInventory>();

        // HUD objects must not be the manager itself or one of its ancestors.
        if (announcementText != null && transform.IsChildOf(announcementText.transform))
        {
            Debug.LogWarning("HordeManager: Announcement Text cannot contain the manager.", this);
            announcementText = null;
        }
        if (announcementText != null)
        {
            announcementBaseScale = announcementText.rectTransform.localScale;
            announcementText.rectTransform.anchoredPosition = fountainAnnouncementPosition;
            announcementText.gameObject.SetActive(false);
        }

        if (rangedProjectilePool != null && player != null)
        {
            PlayerHealth health = player.GetComponent<PlayerHealth>();
            if (health == null) health = player.GetComponentInParent<PlayerHealth>();
            if (health == null) health = player.GetComponentInChildren<PlayerHealth>(true);
            rangedProjectilePool.SetPlayer(health);
        }

        CreatePoolRoot();
        BuildEnemyPools();
        PrewarmPools();
    }


    private void OnDisable()
    {
        if (Instance != this) return;
        climbSite.Clear();
        deathAudio.Stop();
        ClearSupportAuras();
        // This is a one-shot scene run. Ordinary menu pauses use Time.timeScale instead.
        IsRunning = false;
        AbortFinalBoss();
        if (tarotDirector != null) tarotDirector.ResetRunState();
        TarotModifiers.Clear();
        spawnCredit = 0f;
        fountainPending = false;
        ResetDirectedSpawning();
        ClearXPCrystals();
        ClearDroneStations();
        RemoveFountain();
        fountainExit?.Kill();
        if (fountainBadge != null) fountainBadge.gameObject.SetActive(false);
        KillAnnouncement();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    // ------------------------------------------------
    // ENEMY UPDATE SYSTEM
    // ------------------------------------------------


    private void FixedUpdate()
    {
        if (activeEnemies.Count == 0)
        {
            climbSite.Clear();
            tickTimer = 0f;
            return;
        }

        tickTimer += Time.fixedDeltaTime;

        float tickInterval = Mathf.Max(0.02f, managerTickInterval);

        if (tickTimer < tickInterval)
            return;

        float elapsed = tickTimer;
        tickTimer = 0f;

        supportAuraTimer += elapsed;
        if (supportAuraTimer >= Mathf.Max(0.05f, supportAuraInterval))
        {
            supportAuraTimer = 0f;
            RefreshSupportAuras(true);
        }

        bool hasPlayer = player != null;

        Vector3 playerPosition = hasPlayer
            ? player.position
            : Vector3.zero;

        bool hasCar = empTargetCar != null && empTargetCar.gameObject.activeInHierarchy;
        Vector3 carPosition = hasCar ? empTargetCar.transform.position : Vector3.zero;
        Vector3 supportTarget = hadSupportSources && hasPlayer ? GetSupportTarget(playerPosition) : playerPosition;
        float nearSqr = nearDistance * nearDistance;
        float mediumSqr = mediumDistance * mediumDistance;
        bool applyWind = IsRunning && Tornado != null;

        if (hasPlayer && allowEnemyStacking)
            climbSite.Tick(playerPosition, groundLayer, stackDelay, elapsed);
        else
            climbSite.Clear();

        for (int i = activeEnemies.Count - 1; i >= 0; i--)
        {
            HordeEnemy enemy = activeEnemies[i];

            if (enemy == null)
            {
                RemoveAt(i);
                continue;
            }

            enemy.ManagedAnimationTick(elapsed);

            // EMPs chase the actual car, even when nobody is driving it.
            if (enemy.IsEMP && !hasCar)
            {
                DespawnEnemy(enemy);
                continue;
            }
            if (!enemy.IsEMP && !hasPlayer) continue;
            Vector3 targetPosition = enemy.IsEMP ? carPosition :
                enemy.IsSupportBanner ? supportTarget : playerPosition;
            Vector3 enemyPosition = enemy.transform.position;
            if (applyWind && enemy.TickTornado(Tornado, enemyPosition, elapsed))
                continue;
            if (decoyCars.Count > 0 && !enemy.IsEMP && !enemy.IsSupportBanner &&
                !enemy.IsFlying && !enemy.IsRanged)
            {
                float nearestDistanceSquared = float.PositiveInfinity;
                foreach (DecoyCar decoy in decoyCars)
                    if (decoy.TryGetTarget(enemyPosition, ref nearestDistanceSquared, out Vector3 decoyPosition))
                        targetPosition = decoyPosition;
            }
            if (enemy.InStack)
            {
                if (targetPosition == playerPosition) continue;
                enemy.LeaveStack();
            }
            if (climbSite.Active && targetPosition == playerPosition &&
                !enemy.IsEMP && !enemy.IsSupportBanner && !enemy.IsFlying && !enemy.IsRanged)
            {
                climbSite.Approach(enemy, enemyPosition, ref targetPosition);
            }
            float distanceSqr = (enemyPosition - targetPosition).sqrMagnitude;

            float updateInterval;

            if (distanceSqr <= nearSqr)
                updateInterval = nearUpdateInterval;
            else if (distanceSqr <= mediumSqr)
                updateInterval = mediumUpdateInterval;
            else
                updateInterval = farUpdateInterval;

            enemy.ManagedTick(
                elapsed,
                updateInterval,
                targetPosition
            );
        }

        if (climbSite.Active) climbSite.Recruit(stackClimberInterval);

        // Reuse the existing enemy list and manager tick; no per-enemy audio Update().
        if (IsRunning && hasPlayer && footstepAudio != null)
            footstepAudio.ManagedTick(activeEnemies, player, elapsed);
    }


    // ------------------------------------------------
    // ENEMY REGISTRATION
    // ------------------------------------------------

    // Called automatically by HordeEnemy.OnEnable().
    internal void RegisterEnemy(HordeEnemy enemy)
    {
        if (enemy == null || enemyIndices.ContainsKey(enemy))
            return;

        enemyIndices.Add(enemy, activeEnemies.Count);
        activeEnemies.Add(enemy);
        if (owningPools.TryGetValue(enemy, out EnemyPool pool)) pool.activeCount++;
        if (enemy.IsEMP) activeEMPCount++;
        if (enemy.IsRanged) activeRangedCount++;
    }

    // Called automatically by HordeEnemy.OnDisable().
    internal void UnregisterEnemy(HordeEnemy enemy)
    {
        if (object.ReferenceEquals(enemy, null))
            return;

        if (!enemyIndices.TryGetValue(enemy, out int index))
            return;

        RemoveAt(index);
    }

    private void RemoveAt(int index)
    {
        int lastIndex = activeEnemies.Count - 1;

        HordeEnemy removed = activeEnemies[index];
        HordeEnemy last = activeEnemies[lastIndex];
        if (!object.ReferenceEquals(removed, null))
        {
            if (removed.IsEMP) activeEMPCount = Mathf.Max(0, activeEMPCount - 1);
            if (removed.IsRanged) activeRangedCount = Mathf.Max(0, activeRangedCount - 1);
            if (owningPools.TryGetValue(removed, out EnemyPool pool))
                pool.activeCount = Mathf.Max(0, pool.activeCount - 1);
        }

        activeEnemies[index] = last;
        activeEnemies.RemoveAt(lastIndex);

        if (last != null && last != removed)
            enemyIndices[last] = index;

        if (!object.ReferenceEquals(removed, null))
        {
            enemyIndices.Remove(removed);
            ForgetRetirementCandidate(removed);
        }

        // Killing or despawning a banner revokes its buffs immediately, even
        // between periodic aura passes. Other overlapping sources remain valid.
        if (hadSupportSources && (removed == null || removed.IsSupportBanner))
            RefreshSupportAuras(false);
    }

    // ------------------------------------------------
    // OBJECT POOL
    // ------------------------------------------------

    private void CreatePoolRoot()
    {
        GameObject root = new GameObject("Pooled Horde Enemies");

        root.transform.SetParent(transform, false);
        root.SetActive(false);

        poolRoot = root.transform;
    }

    // The original enemy prefab stays the default melee enemy. Add Ranged and later
    // Chunky through Additional Enemy Types; they only need the common HordeEnemy.
    private void BuildEnemyPools()
    {
        enemyPools.Clear();
        if (enemyPrefab != null)
            enemyPools.Add(new EnemyPool(enemyPrefab, defaultEnemyWeight, 0f,
                int.MaxValue, prewarmCount));

        if (additionalEnemyTypes == null) return;
        for (int i = 0; i < additionalEnemyTypes.Length; i++)
        {
            AdditionalEnemyType entry = additionalEnemyTypes[i];
            if (entry == null || entry.prefab == null) continue;
            bool duplicate = false;
            for (int j = 0; j < enemyPools.Count; j++)
                if (enemyPools[j].prefab == entry.prefab) { duplicate = true; break; }
            if (duplicate)
            {
                Debug.LogWarning("HordeManager: Duplicate enemy prefab in Additional Enemy Types was skipped.", this);
                continue;
            }
            enemyPools.Add(new EnemyPool(entry.prefab, entry.spawnWeight,
                entry.unlockSeconds, entry.maxActive, entry.prewarm));
        }
    }

    private HordeEnemy CreateEnemy(EnemyPool pool)
    {
        HordeEnemy enemy = Instantiate(pool.prefab, poolRoot);
        // The parent is inactive. Register ownership before OnEnable can fire.
        owningPools[enemy] = pool;
        enemy.gameObject.SetActive(true);
        enemy.xpBlobPool = xpBlobPool;
        enemy.deathParticlePool = deathParticlePool;
        enemy.playerInventory = playerInventory;
        // Activates the instance for first-time Awake/initialization.
        enemy.transform.SetParent(transform, false);
        enemy.PrepareForPool();
        enemy.gameObject.SetActive(false);
        enemy.transform.SetParent(poolRoot, false);
        return enemy;
    }

    private void PrewarmPools()
    {
        int budget = Mathf.Max(0, maxPoolSize);
        for (int i = 0; i < enemyPools.Count && inactiveEnemyCount < budget; i++)
        {
            EnemyPool pool = enemyPools[i];
            for (int j = 0; j < pool.prewarm && inactiveEnemyCount < budget; j++)
            {
                HordeEnemy enemy = CreateEnemy(pool);
                pool.inactive.Push(enemy);
                pooledEnemies.Add(enemy);
                inactiveEnemyCount++;
            }
        }
    }

    private float EligibleEnemySpawnWeight()
    {
        float sum = 0f;
        bool projectileReady = rangedProjectilePool != null &&
            rangedProjectilePool.isActiveAndEnabled && rangedProjectilePool.IsReady;

        for (int i = 0; i < enemyPools.Count; i++)
        {
            EnemyPool pool = enemyPools[i];
            if (EffectiveSpawnWeight(pool) <= 0f || pool.AtCapacity ||
                ElapsedSeconds < pool.Settings.unlockSeconds ||
                (pool.isRanged && !projectileReady)) continue;
            sum += EffectiveSpawnWeight(pool);
        }
        return sum;
    }

    // Weighted across eligible prefabs, with NO allocations at spawn time.
    // The per-prefab active cap is checked BEFORE rolling the weight.
    private EnemyPool ChooseEnemyPool()
    {
        float sum = EligibleEnemySpawnWeight();
        if (sum <= 0f) return null;

        bool projectileReady = rangedProjectilePool != null &&
            rangedProjectilePool.isActiveAndEnabled && rangedProjectilePool.IsReady;
        float roll = Random.value * sum;
        for (int i = 0; i < enemyPools.Count; i++)
        {
            EnemyPool pool = enemyPools[i];
            if (EffectiveSpawnWeight(pool) <= 0f || pool.AtCapacity ||
                ElapsedSeconds < pool.Settings.unlockSeconds ||
                (pool.isRanged && !projectileReady)) continue;
            roll -= EffectiveSpawnWeight(pool);
            if (roll <= 0f) return pool;
        }
        return null;
    }

    public HordeEnemy SpawnEnemy(Vector3 position)
    {
        return SpawnEnemy(position, Quaternion.identity);
    }

    public HordeEnemy SpawnEnemy(Vector3 position, Quaternion rotation)
    {
        if (!IsRunning || IsBossFightActive || activeEnemies.Count >= runActiveLimit) return null;
        EnemyPool pool = ChooseEnemyPool();
        return pool == null ? null : SpawnFromPool(pool, position, rotation);
    }

    // Optional explicit-spawn API for events/boss introductions.
    public HordeEnemy SpawnEnemyOfType(HordeEnemy prefab, Vector3 position, Quaternion rotation)
    {
        if (!IsRunning || IsBossFightActive || activeEnemies.Count >= runActiveLimit) return null;
        for (int i = 0; i < enemyPools.Count; i++)
        {
            EnemyPool pool = enemyPools[i];
            if (pool.AcceptsSpawn(prefab) && !pool.AtCapacity)
            {
                if (pool.isRanged && (rangedProjectilePool == null ||
                    !rangedProjectilePool.isActiveAndEnabled || !rangedProjectilePool.IsReady))
                    return null;
                return SpawnFromPool(pool, position, rotation);
            }
        }
        return null;
    }

    private HordeEnemy SpawnFromPool(EnemyPool pool, Vector3 position, Quaternion rotation,
        HordeEnemyVariant? forcedVariant = null, float extraHealth = 1f, float extraSpeed = 1f,
        float extraDamage = 1f, float extraMotion = 1f, float extraScale = 1f, bool tarotEvent = false, bool directed = false)
    {
        HordeEnemy enemy = null;
        while (pool.inactive.Count > 0 && enemy == null)
        {
            enemy = pool.inactive.Pop();
            inactiveEnemyCount = Mathf.Max(0, inactiveEnemyCount - 1);
            if (!object.ReferenceEquals(enemy, null)) pooledEnemies.Remove(enemy);
            if (enemy == null && !object.ReferenceEquals(enemy, null))
                owningPools.Remove(enemy); // externally destroyed pooled instance
        }
        if (enemy == null) enemy = CreateEnemy(pool);
        enemy.transform.SetParent(null, true);
        enemy.transform.SetPositionAndRotation(position, rotation);
        enemy.xpBlobPool = xpBlobPool;
        enemy.deathParticlePool = deathParticlePool;
        enemy.playerInventory = playerInventory;

        // Type is fixed by prefab. Elite/EMP are optional spawn-time modifiers.
        HordeEnemyVariant modifier = forcedVariant ?? RollVariant(enemy, position);
        float health = EnemyHealthMultiplier;
        float speed = EnemySpeedMultiplier;
        float damage = EnemyDamageMultiplier;
        if (directed) ApplyDirectedStats(pool, modifier, ref health, ref speed, ref damage);
        float scale = 1f;
        float motion = 1f;
        if (modifier == HordeEnemyVariant.Elite)
        {
            health *= Mathf.Max(1f, eliteHealthMultiplier);
            motion = Mathf.Max(1f, eliteSpeedMultiplier);
            speed *= motion;
            damage *= Mathf.Max(1f, eliteDamageMultiplier);
            scale = Mathf.Max(1f, eliteScale);
        }
        else if (modifier == HordeEnemyVariant.EMP)
        {
            health *= Mathf.Max(0.01f, empHealthMultiplier);
            motion = Mathf.Max(1f, empSpeedMultiplier);
            speed *= motion;
            damage = 0f;
            nextEMPSpawnSeconds = ElapsedSeconds + Mathf.Max(0f, empSpawnCooldown);
        }
        enemy.ResetForSpawn(health * extraHealth, speed * extraSpeed, damage * extraDamage, modifier, scale * extraScale, motion * extraMotion, tarotEvent);
        enemy.gameObject.SetActive(true);
        return enemy;
    }

    private static bool RollChance(float chance)
    {
        return chance >= 1f || (chance > 0f && Random.value < chance);
    }

    private HordeEnemyVariant RollVariant(HordeEnemy enemy, Vector3 spawnPosition)
    {
        // Keep these mutually exclusive FOR NOW (as in the original game).
        // Both rolls are independent of the prefab/archetype selection.
        if (enemy.CanBeEMP && CanSpawnEMP(spawnPosition) && RollChance(empSpawnChance))
            return HordeEnemyVariant.EMP;
        if (enemy.CanBeElite && RollChance(TarotEliteChance))
            return HordeEnemyVariant.Elite;
        return HordeEnemyVariant.Normal;
    }

    internal Vector3 GetRangedAimPoint(Vector3 playerPosition, float targetHeight)
    {
        return rangedProjectilePool != null
            ? rangedProjectilePool.GetAimPoint(playerPosition, targetHeight)
            : playerPosition + Vector3.up * targetHeight;
    }

    internal bool FireRangedProjectile(Vector3 origin, Vector3 direction, float damage,
        HordeEnemy shooter)
    {
        return rangedProjectilePool != null &&
            rangedProjectilePool.TryFire(origin, direction, damage, shooter);
    }

    private bool CanSpawnEMP(Vector3 spawnPosition)
    {
        if (empTargetCar == null || !empTargetCar.isActiveAndEnabled ||
            empTargetCar.IsVehicleWrecked || empTargetCar.IsEmpDisabled || player == null ||
            ElapsedSeconds < Mathf.Max(0f, empStartSeconds) || ElapsedSeconds < nextEMPSpawnSeconds ||
            activeEMPCount >= Mathf.Max(0, maxActiveEMP)) return false;

        Vector3 carPosition = empTargetCar.transform.position;
        float playerLimit = Mathf.Max(0f, empMaxPlayerDistanceFromCar);
        if ((player.position - carPosition).sqrMagnitude > playerLimit * playerLimit) return false;
        float min = Mathf.Max(0f, empMinDistanceFromCar);
        float max = Mathf.Max(min, empMaxDistanceFromCar);
        float distanceSqr = (spawnPosition - carPosition).sqrMagnitude;
        return distanceSqr >= min * min && distanceSqr <= max * max;
    }

    internal void QueueDeathSound(AudioClip clip, Vector3 position, float volume)
    {
        deathAudio.Queue(clip, position, volume);
    }

    internal void PlayEMPImpact(Vector3 position, bool killed = false)
    {
        // Play EMP sound independently of particles.
        if (empExplosionSound != null)
        {
            if (killed) deathAudio.Queue(empExplosionSound, position, 1f, 20f, 128);
            else AudioManager.Play3D(empExplosionSound, position);
        }

        // Spawn EMP explosion particles.
        if (empImpactParticlesPrefab == null)
            return;

        ParticleSystem effect = Instantiate(
            empImpactParticlesPrefab,
            position,
            Quaternion.identity
        );

        effect.Play(true);

        Destroy(
            effect.gameObject,
            Mathf.Max(0.1f, empImpactEffectLifetime)
        );
    }

    internal void TryDropEliteLoot(Vector3 position)
    {
        bool pickup = RollChance(enemyPickupDropChance);
        GameObject prefab;
        if (pickup)
            prefab = RunChallenge.NoRegen ? repairPickupPrefab : RunChallenge.OnFoot ? healingPickupPrefab :
                Random.value < 0.5f ? healingPickupPrefab : repairPickupPrefab;
        else
        {
            if (!RollChance(EliteCrateChance)) return;
            prefab = eliteCratePrefab != null ? eliteCratePrefab : cratePrefab;
        }
        if (prefab == null) return;
        // A climbing enemy may die well above the ground. Drop at a walkable surface.
        float height = Mathf.Max(1f, raycastHeight);
        if (!Physics.Raycast(position + Vector3.up * 0.5f, Vector3.down,
            out RaycastHit hit, height, groundLayer, QueryTriggerInteraction.Ignore)) return;
        if (terrainGenerator != null && !terrainGenerator.IsInsidePlayableArea(hit.point)) return;
        Instantiate(prefab, pickup ? hit.point : hit.point + Vector3.up * eliteCrateGroundOffset, Quaternion.identity);
        if (pickup)
        {
            if (pickupSpawnSound != null) AudioManager.Play3D(pickupSpawnSound, hit.point);
        }
        else if (eliteDropCrateSound != null)
            AudioManager.Play3D(eliteDropCrateSound, position, 1, 1, 1, 50);
    }

    public void DespawnEnemy(HordeEnemy enemy)
    {
        if (enemy == null || pooledEnemies.Contains(enemy)) return;

        enemy.PrepareForPool();
        enemy.gameObject.SetActive(false);
        if (!owningPools.TryGetValue(enemy, out EnemyPool pool) ||
            inactiveEnemyCount >= Mathf.Max(0, maxPoolSize))
        {
            owningPools.Remove(enemy);
            Destroy(enemy.gameObject);
            return;
        }
        enemy.transform.SetParent(poolRoot, false);
        pool.inactive.Push(enemy);
        pooledEnemies.Add(enemy);
        inactiveEnemyCount++;
    }

    // ------------------------------------------------
    // SPAWN POSITION
    // ------------------------------------------------


    private bool TryGetSpawnPosition(out Vector3 spawnPosition)
    {
        spawnPosition = Vector3.zero;

        Vector2 direction = Random.insideUnitCircle;

        if (direction.sqrMagnitude < 0.0001f)
            direction = Vector2.right;

        direction.Normalize();

        float minRadius = Mathf.Max(0f, minSpawnRadius);
        float maxRadius = Mathf.Max(minRadius, spawnRadius);

        float radius = Random.Range(minRadius, maxRadius);

        float height = Mathf.Max(0.1f, raycastHeight);

        Vector3 rayOrigin = player.position + new Vector3(
            direction.x * radius,
            height,
            direction.y * radius
        );

        if (!Physics.Raycast(
            rayOrigin,
            Vector3.down,
            out RaycastHit hit,
            height * 2f,
            groundLayer,
            QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        if (terrainGenerator != null && !terrainGenerator.IsInsidePlayableArea(hit.point))
            return false;

        spawnPosition = hit.point + Vector3.up * enemySpawnHeight;

        return true;
    }

    // ==================================================
    // RUN CLOCK, DIFFICULTY, TAROT, FOUNTAINS AND HUD
    // ==================================================

    private void Start()
    {
        if (Instance != this) return;
        if (empTargetCar == null && player != null)
        {
            PlayerRadio radio = player.GetComponentInChildren<PlayerRadio>(true);
            if (radio == null) radio = player.GetComponentInParent<PlayerRadio>();
            if (radio != null) empTargetCar = radio.carController;
        }
        if (empTargetCar == null) empTargetCar = FindObjectOfType<CarController>();
        if (empTargetCar == null && !RunChallenge.OnFoot)
        {
            for (int i = 0; i < enemyPools.Count; i++)
                if (enemyPools[i].prefab.CanBeEMP)
                {
                    Debug.LogWarning("HordeManager: No car assigned for EMP enemies.", this);
                    break;
                }
        }
        for (int i = 0; i < enemyPools.Count; i++)
            if (enemyPools[i].isRanged &&
                (rangedProjectilePool == null || !rangedProjectilePool.IsReady))
            {
                Debug.LogWarning("HordeManager: Ranged type configured without a ready projectile pool.", this);
                break;
            }
        if (startAutomatically) BeginRun();
        else RefreshHUD();

        InvokeRepeating(nameof(SpawnCrates), 3, crateSpawnInterval);
    }

    // Stop the run clock and scheduled encounters on the fatal hit. Existing enemies can
    // finish their physical motion while the death camera drops.
    internal void EndRun()
    {
        IsRunning = false;
        AbortFinalBoss();
        ResetDirectedSpawning();
        CancelInvoke(nameof(SpawnCrates));
        ClearXPCrystals();
        ClearDroneStations();
    }

    public void BeginRun()
    {
        if (Instance != this || hasStarted || !isActiveAndEnabled || RunDeathSequence.Active) return;
        if (player == null || enemyPools.Count == 0)
        {
            Debug.LogError("HordeManager: Assign Player and at least one enemy prefab.", this);
            return;
        }
        if (playerStats == null)
            playerStats = player.GetComponentInParent<PlayerStats>();
        if (playerInventory == null)
            playerInventory = player.GetComponentInParent<PlayerInventory>();
        if (playerStats == null)
            Debug.LogWarning("HordeManager: PlayerStats not found. Difficulty remains at 100%.", this);
        if (terrainGenerator == null || xpFountainPrefab == null)
            Debug.LogWarning("HordeManager: TerrainGenerator or fountain prefab missing. Fountain events disabled.", this);

        hasStarted = true;
        TarotLethalKills = 0;
        if (tarotDirector != null) tarotDirector.ResetRunState();
        TarotModifiers.Clear();
        ElapsedSeconds = 0f;
        ResetXPCrystalSchedule();
        ResetDroneStationSchedule();
        var levels = playerStats != null ? playerStats.GetComponent<PlayerLevelSystem>() : null;
        StartingStats = new RunStatSnapshot(playerStats, levels, playerInventory != null ? playerInventory.CurrentCarStats : null);
        IsRunning = true;
        FirstRunHints.TryStart(this, player, levels, runTimerText);
        var lighting = GetComponentInChildren<RunLighting>();
        if (lighting != null && lighting.isActiveAndEnabled) lighting.OnRunStarted();
        tarotEventTimes = GetAuthoredTarotTimes();
        retryFateAt = 0f;
        if (RunChallenge.Fate && tarotDirector != null)
        {
            // Reserve one successful choice per distinct live card, leaving time for retries.
            int count = tarotDirector.CountConfiguredCards();
            tarotEventTimes = new float[count];
            for (int i = 0; i < count; i++)
                tarotEventTimes[i] = runDuration * .95f * (i + 1) / (count + 1);
        }
        ResetDirectedSpawning();
        if (swarmStatusText != null) swarmStatusText.text = "";
        nextTarotEvent = 0;
        startupTarotPending = debugTarotDrawOnStart;
        sortedFountainTimes = fountainSpawnTimes != null ? (float[])fountainSpawnTimes.Clone() : new float[0];
        Array.Sort(sortedFountainTimes);
        if (RunChallenge.Active == ChallengeId.Long && sortedFountainTimes.Length >= 2)
        {
            // Keep banking available through the second half of a long mission.
            var times = new List<float>(sortedFountainTimes);
            float interval = Mathf.Max(30f, times[times.Count - 1] - times[times.Count - 2]);
            while (times[times.Count - 1] + interval < runDuration)
                times.Add(times[times.Count - 1] + interval);
            sortedFountainTimes = times.ToArray();
        }
        nextFountainIndex = 0;
        spawnCredit = 0f;
        runActiveLimit = Mathf.Max(1, normalActiveEnemyLimit);
        CalculateThreat();
        RefreshHUD();
    }

    private bool jetpackAudioPaused;
    private void Update()
    {
        // Fixed ticks stop during modal menus. Pause loops only on transitions.
        bool paused = Time.timeScale <= 0f;
        if (jetpackAudioPaused != paused)
        {
            jetpackAudioPaused = paused;
            foreach (var enemy in activeEnemies)
                if (enemy != null) enemy.PauseJetpackAudio(paused);
        }
        if (!IsRunning) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return; // upgrade menus, item menus and ordinary pauses freeze all events
        // The countdown stops at zero, but elapsed time and gameplay continue.
        // Another system can decide what happens when the countdown expires.
        ElapsedSeconds += dt;

        CalculateThreat();
        TickFinalBoss(dt);
        if (!IsRunning) return;
        UpdateFountains();
        if (!IsRunning) return;
        TickXPCrystals();
        if (!IsRunning) return;
        TickDroneStations(dt);
        if (!IsRunning) return;
        if (IsBossFightActive)
        {
            RefreshHUD();
            return; // no ordinary reinforcement credit or director pacing during finale
        }
        float rate = SpawnRateMultiplier;
        if (BaseEnemiesPerSecond > 0f)
            rate = Mathf.Min(rate, Mathf.Max(0.1f, maxEnemiesPerSecond) / BaseEnemiesPerSecond);
        TickSpawnMode(dt, rate);
        RefreshHUD();
    }

    // After ordinary Updates, so a crate/fountain/pause menu opened this frame wins.
    // TarotEncounterDirector also checks Time.timeScale and optional explicit modal blockers.
    private void LateUpdate()
    {
        deathAudio.Flush(player);
        if (announcementText != null && announcementText.gameObject.activeSelf)
        {
            // The boss bar and the announcement share a top-centre anchor. Reserve the
            // full text height even while the entrance animation scales it up.
            Vector2 position = fountainAnnouncementPosition;
            if (bossHud != null)
            {
                var bar = (RectTransform)bossHud.transform;
                float bottom = bar.anchoredPosition.y + bar.rect.yMin;
                float halfHeight = announcementText.rectTransform.rect.height * announcementBaseScale.y * .5f;
                position.y = Mathf.Min(position.y, bottom - halfHeight - 10f);
            }
            announcementText.rectTransform.anchoredPosition = position;
        }
        if (!IsRunning || Time.timeScale <= 0f || BossEncounterStarted) return;

        // Wait until LateUpdate so scene Start methods (including terrain setup)
        // have run and existing modal blockers can take priority.
        if (startupTarotPending)
        {
            if (tarotDirector == null)
            {
                startupTarotPending = false;
                Debug.LogWarning("HordeManager: Debug startup Tarot draw requires an assigned Tarot Director.", this);
                return;
            }

            var startupResult = tarotDirector.TryPresent(this);
            if (startupResult == TarotEncounterDirector.PresentResult.Busy) return;

            // Consume only the debug request, never a normal scheduled encounter.
            startupTarotPending = false;
            if (startupResult == TarotEncounterDirector.PresentResult.Unavailable)
                Debug.LogWarning("HordeManager: Debug startup Tarot draw unavailable; check eligible cards and Tarot HUD setup.", this);
            return;
        }

        if (!UseTarotSchedule) return;
        if (RunChallenge.Fate)
        {
            if (ElapsedSeconds < retryFateAt) return;
            nextTarotEvent = tarotDirector.DrawnCount;
        }
        if (nextTarotEvent >= tarotEventTimes.Length ||
            ElapsedSeconds < tarotEventTimes[nextTarotEvent]) return;

        var result = tarotDirector.TryPresent(this);
        if (result == TarotEncounterDirector.PresentResult.Busy) return; // retry after the current modal
        if (RunChallenge.Fate)
        {
            // Eligibility can change during combat. Only a committed pick advances the deck.
            retryFateAt = ElapsedSeconds + 2f;
            return;
        }
        if (result == TarotEncounterDirector.PresentResult.Unavailable)
            Debug.LogWarning("HordeManager: Tarot encounter skipped; fewer than three eligible cards or a preview setup error.", this);
        // Consume once. A skipped encounter cannot trap the player in a broken modal.
        nextTarotEvent++;
    }

    private float TimeScalingRamp => Mathf.Pow(Progress01, Mathf.Max(0.01f, timeScalingExponent));

    // Alternate damage curves still use the run's difficulty and Last Stand growth.
    internal float DamageMultiplierFor(float endMultiplier)
    {
        float damage = Scale(endMultiplier, TimeScalingRamp, PlayerDifficulty - 1f, difficultyDamageInfluence);
        return LastStandActive ? damage * lastStandPower : damage;
    }

    private void CalculateThreat()
    {
        float ramp = TimeScalingRamp;
        float extra = PlayerDifficulty - 1f;
        SpawnRateMultiplier = Scale(endSpawnMultiplier, ramp, extra, difficultySpawnInfluence);
        EnemyHealthMultiplier = Scale(endHealthMultiplier, ramp, extra, difficultyHealthInfluence) * RunChallenge.EnemyHealth;
        EnemySpeedMultiplier = Scale(endSpeedMultiplier, ramp, extra, difficultySpeedInfluence);
        EnemyDamageMultiplier = Scale(endDamageMultiplier, ramp, extra, difficultyDamageInfluence);
        if (RunChallenge.Active == ChallengeId.ZergRush) SpawnRateMultiplier *= 3f;
        if (LastStandActive) ApplyLastStandScaling();
    }

    private static float Scale(float end, float ramp, float extra, float influence)
    {
        return Mathf.Lerp(1f, Mathf.Max(1f, end), ramp) * Mathf.Max(.01f, 1f + extra * Mathf.Max(0f, influence));
    }

    // Extend the last scheduled interval on the run clock, including after a long boss fight.
    private float NextFountainTime()
    {
        int count = sortedFountainTimes.Length;
        if (nextFountainIndex < count) return sortedFountainTimes[nextFountainIndex];
        if (!LastStandActive || count < 2) return float.PositiveInfinity;

        float last = sortedFountainTimes[count - 1];
        float interval = last - sortedFountainTimes[count - 2];
        if (interval <= 0f) return float.PositiveInfinity;
        return last + (nextFountainIndex - count + 1) * interval;
    }

    private void UpdateFountains()
    {
        if (terrainGenerator == null || xpFountainPrefab == null) return;

        // If a fountain consumes itself on interaction, don't spawn a replacement for this window.
        if (fountainWasActive && (ActiveFountain == null || !ActiveFountain.activeSelf)) RemoveFountain();
        if (!IsRunning) return;
        if (ActiveFountain != null && ElapsedSeconds >= fountainExpiresAt)
        {
            RemoveFountain();
            if (!IsRunning) return;
        }

        // Keep existing fountains alive during the boss fight and resume spawning in Last Stand.
        if (BossEncounterStarted && !LastStandActive)
        {
            fountainPending = false;
            if (ActiveFountain != null) UpdateFountainDisplay();
            return;
        }

        float start;
        while (ElapsedSeconds >= (start = NextFountainTime()))
        {
            nextFountainIndex++;
            if (start < 0f) continue;
            float expiry = start + Mathf.Max(1f, fountainLifetime);
            if (ElapsedSeconds >= expiry) continue; // never replay expired events on a hitch
            RemoveFountain();
            if (!IsRunning) return;
            fountainExpiresAt = expiry;
            fountainPending = true;
            nextFountainAttempt = ElapsedSeconds;
        }

        if (fountainPending && ElapsedSeconds >= fountainExpiresAt) fountainPending = false;
        if (fountainPending && ElapsedSeconds >= nextFountainAttempt)
        {
            nextFountainAttempt = ElapsedSeconds + Mathf.Max(0.1f, fountainRetryInterval);
            Transform anchor = fountainSpawnAnchor != null ? fountainSpawnAnchor : player;
            if (anchor != null)
            {
                ActiveFountain = terrainGenerator.SpawnRuntimePOI(xpFountainPrefab, anchor.position, fountainMinDistance, fountainMaxDistance);
                if (ActiveFountain != null)
                {
                    XPFountain xpFountainScript = ActiveFountain.GetComponent<XPFountain>();
                    if (xpFountainScript == null)
                    {
                        Debug.LogWarning("HordeManager: XP fountain prefab is missing XPFountain.", this);
                        Destroy(ActiveFountain);
                        ActiveFountain = null;
                        fountainPending = false;
                        return;
                    }
                    xpFountainScript.levelSystem = playerLevelSystem;
                    xpFountainScript.rewardSystem = playerLevelRewardSystem;
                    fountainAppearedAt = ElapsedSeconds;
                    xpFountainScript.SpawnIn();
                    fountainPending = false;
                    fountainWasActive = true;
                    BindFountainDisplay();
                    UpdateFountainDisplay();
                    Announce("XP FOUNTAIN APPEARED", fountainColor, fountainSpawnSound, 3);
                    FountainSpawned?.Invoke(ActiveFountain);
                    if (!IsRunning) return;
                }
            }
        }

        if (ActiveFountain != null)
            UpdateFountainDisplay();
    }

    private void RemoveFountain()
    {
        bool notify = fountainWasActive || ActiveFountain != null;
        if (ActiveFountain != null)
        {
            XPFountain xpFountainScript = ActiveFountain.GetComponent<XPFountain>();
            // Stopping a debug encounter can unload the scene with a live fountain.
            // Don't start its animation or create a temporary audio object on teardown.
            if (IsRunning && xpFountainScript && xpFountainScript.isActiveAndEnabled)
                xpFountainScript.Leave();
            else Destroy(ActiveFountain);
        }
        ActiveFountain = null;
        fountainDisplay = null;
        lastWorldFountainSeconds = -1;
        fountainWasActive = false;
        if (notify) FountainDespawned?.Invoke();
    }

    private int announcementPriority;
    private void Announce(string message, Color color, AudioClip clip, int priority)
    {
        if (clip != null) AudioManager.Play2D(clip);
        if (announcementText == null || (announcementSequence != null && priority < announcementPriority)) return;
        KillAnnouncement();
        announcementPriority = priority;
        announcementText.gameObject.SetActive(true);
        announcementText.text = message;
        announcementText.color = color;
        announcementText.alpha = 0f;
        announcementText.rectTransform.localScale = announcementBaseScale * 0.75f;
        // Generic DOTween alpha tween avoids depending on DOTween's optional TMP module.
        announcementSequence = DOTween.Sequence().SetUpdate(false);
        announcementSequence.Append(announcementText.rectTransform.DOScale(announcementBaseScale, 0.25f).SetEase(Ease.OutBack));
        announcementSequence.Join(DOTween.To(() => announcementText.alpha, x => announcementText.alpha = x, 1f, 0.18f));
        announcementSequence.AppendInterval(2f);
        announcementSequence.Append(DOTween.To(() => announcementText.alpha, x => announcementText.alpha = x, 0f, 0.3f));
        announcementSequence.OnComplete(() =>
        {
            announcementSequence = null;
            announcementPriority = 0;
            if (announcementText != null) announcementText.gameObject.SetActive(false);
        });
    }

    private void KillAnnouncement()
    {
        announcementSequence?.Kill();
        announcementSequence = null;
        announcementPriority = 0;
        if (announcementText != null)
        {
            announcementText.rectTransform.localScale = announcementBaseScale;
            announcementText.gameObject.SetActive(false);
        }
    }

    private float EffectiveSpawnWeight(EnemyPool pool)
    {
        if (pool.replacement != null) return 0f;
        return pool.Settings.weight + TarotModifiers.GetSpawnWeightBonus(pool.Settings.prefab);
    }

    private void RefreshHUD()
    {
        int seconds = ClockSeconds;
        if (runTimerText != null && seconds != lastTimer)
        {
            lastTimer = seconds;
            runTimerText.text = ClockText;
        }
        int difficulty = Mathf.RoundToInt(PlayerDifficulty * 100f);
        int threat = Mathf.RoundToInt(SpawnRateMultiplier * 100f);
        if (difficultyText != null && (difficulty != lastDifficulty || threat != lastThreat))
        {
            lastDifficulty = difficulty; lastThreat = threat;
            difficultyText.text = $"DIFFICULTY {difficulty}%  |  THREAT {threat}%";
        }

        UpdateFountainBadge();
    }

    private void DismissFountainCard()
    {
        fountainStatusText.text = "XP FOUNTAIN   <color=#FFFFFF>00:00</color>";
        fountainBar.localScale = new Vector3(0, 1, 1);
        float duration = fountainCardExitSeconds;
        fountainExit = DOTween.Sequence();
        if (!RunOptions.ReducedMotion)
        {
            // Settle the last pulse, then slide past the right edge of the canvas.
            Vector2 offscreen = new Vector2(fountainBadge.rect.width + 12f, fountainCardPosition.y);
            fountainExit.Append(fountainBadge.DOScale(1f, duration * .3f).SetEase(Ease.OutQuad));
            fountainExit.Join(fountainBadge.DOAnchorPos(offscreen, duration).SetEase(Ease.InBack));
        }
        fountainExit.Insert(0f, fountainBadgeGroup.DOFade(0f, duration).SetEase(Ease.InCubic));
        fountainExit.OnComplete(() =>
        {
            fountainExit = null;
            fountainBadge.gameObject.SetActive(false);
        });
    }

    private void UpdateFountainBadge()
    {
        if (fountainParent == null) return;
        bool visible = IsRunning && ActiveFountain != null;
        if (!visible)
        {
            if (lastFountainMode == 1 && fountainBadge != null) DismissFountainCard();
            lastFountainMode = 0;
            return;
        }
        if (fountainBadge == null)
        {
            var view = Instantiate(HudWidgets.Current.fountain, fountainParent, false);
            fountainBadge = (RectTransform)view.transform;
            fountainBadgeGroup = view.GetComponent<CanvasGroup>();
            fountainStatusText = view.status;
            fountainBar = view.remaining;
            fountainBadge.GetComponent<HUDPanel>().accentColor = fountainColor;
            fountainCardPosition = fountainBadge.anchoredPosition;
        }
        if (lastFountainMode != 1)
        {
            fountainExit?.Kill();
            fountainExit = null;
            fountainBadge.anchoredPosition = fountainCardPosition;
            fountainBadgeGroup.alpha = 1f;
            fountainBadge.gameObject.SetActive(true);
        }
        float age = ElapsedSeconds - fountainAppearedAt;
        float left = FountainSecondsRemaining;
        int seconds = Mathf.CeilToInt(left);
        if (lastFountainMode != 1 || seconds != lastFountainSeconds)
        {
            lastFountainMode = 1;
            lastFountainSeconds = seconds;
            Color tint = left <= fountainExpiryWarning ? SalvageMenuLayout.Gold : fountainColor;
            fountainStatusText.color = fountainBar.GetComponent<UnityEngine.UI.Image>().color = tint;
            fountainStatusText.text = $"XP FOUNTAIN   <color=#FFFFFF>{FormatTime(seconds)}</color>";
        }
        fountainBar.localScale = new Vector3(Mathf.Clamp01(left / Mathf.Max(1f, fountainLifetime)), 1, 1);
        // Ease the amplitude itself so starting or ending a pulse never cuts a beat short.
        float intro = 1f - Mathf.SmoothStep(0f, 1f, (age - 2.5f) / 1.5f);
        float urgent = Mathf.SmoothStep(0f, 1f, (fountainExpiryPulseSeconds - left) / 1.25f);
        float beat = .5f - .5f * Mathf.Cos(age * 8f);
        float pulse = RunOptions.ReducedMotion ? 0f : Mathf.Max(intro, urgent) * beat;
        fountainBadge.localScale = Vector3.one * (1f + .07f * pulse);
    }

    private static string FormatTime(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";

    private void BindFountainDisplay()
    {
        fountainDisplay = null;
        lastWorldFountainSeconds = -1;
        if (ActiveFountain == null || string.IsNullOrEmpty(fountainCountdownObjectName)) return;

        // Only bind the explicitly named child; never overwrite the fountain's other labels.
        foreach (TextMeshProUGUI text in ActiveFountain.GetComponentsInChildren<TextMeshProUGUI>(true))
        {
            if (string.Equals(text.gameObject.name, fountainCountdownObjectName, StringComparison.Ordinal))
            {
                fountainDisplay = text;
                break;
            }
        }
    }

    private void UpdateFountainDisplay()
    {
        if (fountainDisplay == null) return;
        int seconds = Mathf.CeilToInt(FountainSecondsRemaining);
        if (seconds == lastWorldFountainSeconds) return;
        lastWorldFountainSeconds = seconds;
        fountainDisplay.text = FormatTime(seconds);
    }

    public void SpawnCrates()
    {
        if (!BossEncounterStarted && RemainingSeconds > 5)
        {
            terrainGenerator.SpawnRuntimePOI(Random.Range(0, 100) < corruptedCrateSpawnChance ? corruptedCratePrefab : cratePrefab, player.position, fountainMinDistance, fountainMaxDistance, true);
            terrainGenerator.SpawnRuntimePOI(Random.Range(0, 100) < corruptedCrateSpawnChance ? corruptedCratePrefab : cratePrefab, player.position, fountainMinDistance, fountainMaxDistance, true);

            //for (int i = 0; i < 10; i++)
            //{
            //    int r = Random.Range(0, 100);

            //    if (r < (playerStats.itemLuck))
            //    {
            //        terrainGenerator.SpawnRuntimePOI(Random.Range(0, 100) < corruptedCrateSpawnChance ? corruptedCratePrefab : cratePrefab, player.position, fountainMinDistance, fountainMaxDistance, true);
            //    }
            //}
        }
    }

    [ContextMenu("Debug Enemy Spawn Weights")]
    private void DebugEnemySpawnWeights()
    {
        foreach (EnemyPool pool in enemyPools)
        {
            float bonus = TarotModifiers.GetSpawnWeightBonus(pool.prefab);

            Debug.Log(
                $"[{pool.prefab.name}] " +
                $"Base: {pool.weight:F3} | " +
                $"Tarot Bonus: {bonus:F3} | " +
                $"Effective: {EffectiveSpawnWeight(pool):F3} | " +
                $"Directed: {DirectedWeight(pool, null):F3} | " +
                $"Active: {pool.SlotCount}/{pool.Settings.maxActive} | " +
                $"Unlocked: {ElapsedSeconds >= pool.Settings.unlockSeconds}"
            );
        }

        Debug.Log(
            $"[Horde] Active: {activeEnemies.Count}/{runActiveLimit}"
        );
    }

}
