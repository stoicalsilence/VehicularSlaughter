using System;
using UnityEngine;

// A reusable asset is optional. Inline settings on HordeManager work without creating any assets.
[CreateAssetMenu(menuName = "Horde/Spawn Profile", fileName = "HordeSpawnProfile")]
public sealed class HordeSpawnProfile : ScriptableObject
{
    public HordeSpawnSettings settings = new HordeSpawnSettings();
}

public enum HordeSpawnMode { LegacyContinuous, DirectedHordes }
public enum HordeSpawnRole { Chaff, Ranged, Heavy, Flying, Support, Other }
public enum HordeFormation { Cluster, Line, Wedge }

[Serializable]
public sealed class HordeGroupTemplate
{
    public string label = "Chaff Horde";
    [Min(0f)] public float weight = 1f;
    [Min(0f)] public float unlockSeconds;
    [Range(2, 48)] public int minMembers = 6;
    [Range(2, 48)] public int maxMembers = 14;
    [Min(0f)] public float radius = 8f;
    public HordeFormation formation = HordeFormation.Cluster;
    [Tooltip("Multipliers of eligible archetype weights, not guaranteed counts. Zero base + zero Tarot bonus always stays zero.")]
    [Min(0f)] public float chaff = 1f, ranged = 1f, heavy = 1f, flying = 1f, support = 1f, other = 1f;
    public HordeSpawnRole requiredRole = HordeSpawnRole.Chaff;
    [Tooltip("Only offer this template if an eligible prefab of this role exists. When Ensure Required Role is enabled, attempt to include at least one member of this role.")]
    public bool requireRole;
    public bool ensureRequiredRole = true;
    internal float Factor(HordeSpawnRole role)
    {
        switch (role)
        {
            case HordeSpawnRole.Chaff: return chaff;
            case HordeSpawnRole.Ranged: return ranged;
            case HordeSpawnRole.Heavy: return heavy;
            case HordeSpawnRole.Flying: return flying;
            case HordeSpawnRole.Support: return support;
            default: return other;
        }
    }
}

[Serializable]
public sealed class HordePressurePhase
{
    public string label;
    public Vector2 duration;
    [Min(0f)] public float spawnMultiplier;
    public HordePressurePhase(string label, float min, float max, float multiplier)
    { this.label = label; duration = new Vector2(min, max); spawnMultiplier = multiplier; }
}

[Serializable]
public sealed class HordeRoleTuning
{
    public HordeSpawnRole role;
    [Tooltip("Multiplier of BASE weight over normalized run progress. Tarot bonuses are added separately.")]
    public AnimationCurve weightOverRun = AnimationCurve.Linear(0f, 1f, 1f, 1f);
    [Min(1f)] public float endHealth = 1.8f, endSpeed = 1.5f, endDamage = 2.2f;
    [Min(1f)] public float encounterCost = 1f;
    public HordeRoleTuning(HordeSpawnRole role, float early, float late, float hp, float speed, float damage, float cost)
    {
        this.role = role; weightOverRun = AnimationCurve.Linear(0f, early, 1f, late);
        endHealth = hp; endSpeed = speed; endDamage = damage; encounterCost = cost;
    }
}

[Serializable]
public sealed class HordeSpawnSettings
{
    [Header("Feature switches (Directed Hordes only)")]
    public bool adaptivePlacement = true;
    public bool groupSpawning = true;
    public bool pacing = true;
    public bool recycleDistantEnemies = true;
    public bool evolvingWeights = true;
    [Tooltip("Optional alternative stat curves for ordinary directed spawns only. Structures and explicit event spawns retain manager threat.")]
    public bool roleStatScaling = false;
    [Tooltip("Spend extra credits for specialist enemies. Off by default to preserve the original count-based economy.")]
    public bool encounterCosts = false;

    [Header("Distances (horizontal world metres)")]
    public Vector2 slowSpawnRange = new Vector2(40f, 65f);
    public Vector2 fastSpawnRange = new Vector2(80f, 120f);
    [Min(1f)] public float fullSpeedKmh = 100f;
    [Min(0f)] public float velocitySmoothing = 5f;
    [Min(0f)] public float teleportResetDistance = 35f;
    // Retired directional bias fields retained for serialized profile compatibility.
    [HideInInspector] public float fastForwardBias = .7f;
    [HideInInspector] public float forwardHalfAngle = 85f;
    [Min(0f)] public float minForwardTravelSeconds = 2f;
    [Min(0f)] public float forwardSafetyHalfWidth = 6f;
    [Min(0f)] public float unoccupiedCarClearance = 8f;
    // Retired spawn-visibility settings: keep serialized fields for compatibility.
    // They are no longer read by spawn placement, even in old profile assets.
    [HideInInspector] public bool avoidCameraView = false;
    [HideInInspector] public bool allowDistantVisibleSpawns = true;
    [HideInInspector] public float visibleSpawnMinimumDistance = 105f;
    [Tooltip("Camera-frustum padding for safe distant-enemy retirement only; does not affect spawning.")]
    [Min(0f)] public float visibilityPadding = 1.5f;
    [HideInInspector] public bool requireCamera = false;

    [Header("Candidate validation")]
    [Range(1, 24)] public int anchorCandidates = 10;
    [Range(1, 16)] public int memberAttempts = 6;
    [Range(1, 90)] public int maximumGroundSlope = 38;
    [Min(0f)] public float boundaryPadding = 2f;
    [Tooltip("Prefer the actual generated TerrainCollider. This avoids dropping robots onto walls on the Default layer.")]
    public bool terrainOnly = true;
    public LayerMask blockerLayers = ~0;
    [Min(0f)] public float extraBodyClearance = .15f;
    [Min(.1f)] public float minimumMemberSpacing = 1.8f;
    [Min(0f)] public float densityRadius = 22f;
    [Min(0f)] public float densityPenalty = .08f;
    [Tooltip("Maximum candidate checks in a frame; a failed check consumes an ordinary spawn attempt.")]
    [Range(4, 256)] public int maxPlacementChecksPerFrame = 64;

    [Header("Group budget")]
    [Tooltip("Use loose groups with ordinary weighted archetype selection instead of authored group templates. No forced specialist, role weight bonuses, lines or wedges. Support Banners Individual Only still applies.")]
    public bool useWeightedGroups = false;
    [Tooltip("Minimum members in a weighted group before the end-of-run size multiplier.")]
    [Range(2, 48)] public int weightedGroupMinMembers = 6;
    [Tooltip("Maximum members in a weighted group before the end-of-run size multiplier.")]
    [Range(2, 48)] public int weightedGroupMaxMembers = 10;
    [Tooltip("Scatter radius for weighted groups in world metres. Members still respect spacing and placement safety.")]
    [Min(0f)] public float weightedGroupRadius = 10f;
    [Range(0f, 1f)] public float groupBudgetFraction = .65f;
    [Min(1f)] public float maxGroupCredit = 32f;
    [Min(1f)] public float maxIndividualCredit = 8f;
    [Min(0f)] public float groupSizeAtEndMultiplier = 1.5f;
    [Min(.1f)] public float groupDeploymentTimeout = 2.5f;
    [Min(0f)] public float groupAnchorMaxPlayerTravel = 18f;
    [Range(1, 12)] public int groupMembersPerFrame = 6;
    public HordeGroupTemplate[] groups = {
        new HordeGroupTemplate { label="Chaff Horde", weight=5f, minMembers=6, maxMembers=12, radius=8f, chaff=3f, ranged=.35f, heavy=.25f, flying=.15f, support=.5f, other=.5f },
        new HordeGroupTemplate { label="Firing Squad", weight=2f, unlockSeconds=75f, minMembers=6, maxMembers=12, radius=8f, formation=HordeFormation.Line, chaff=1f, ranged=4f, heavy=.3f, flying=.2f, support=.7f, requireRole=true, requiredRole=HordeSpawnRole.Ranged },
        new HordeGroupTemplate { label="Heavy Assault", weight=1.5f, unlockSeconds=150f, minMembers=8, maxMembers=14, radius=10f, formation=HordeFormation.Wedge, chaff=1.5f, ranged=.5f, heavy=3.5f, flying=.2f, support=.8f, requireRole=true, requiredRole=HordeSpawnRole.Heavy },
        new HordeGroupTemplate { label="Command Squad", weight=2f, minMembers=8, maxMembers=14, radius=8f, chaff=1.4f, ranged=1.3f, heavy=.7f, flying=.2f, support=5f, requireRole=true, requiredRole=HordeSpawnRole.Support },
        new HordeGroupTemplate { label="Pursuit Squad", weight=1.3f, unlockSeconds=90f, minMembers=5, maxMembers=9, radius=9f, chaff=.7f, ranged=.3f, heavy=.2f, flying=5f, support=.2f, requireRole=true, requiredRole=HordeSpawnRole.Flying }
    };

    [Header("Combat rhythm")]
    public HordePressurePhase[] phases = {
        new HordePressurePhase("Buildup", 20f, 35f, .9f),
        new HordePressurePhase("Assault", 10f, 20f, 1.5f),
        new HordePressurePhase("Sustain", 15f, 25f, 1f),
        new HordePressurePhase("Relief", 8f, 15f, .45f)
    };
    [Min(0f)] public float overallSpawnRate = 1f;

    [Header("Archetype evolution / optional stats and costs")]
    public HordeRoleTuning[] roles = {
        new HordeRoleTuning(HordeSpawnRole.Chaff, 1f, 1f, 1.8f, 1.7f, 2.2f, 1f),
        new HordeRoleTuning(HordeSpawnRole.Ranged, .75f, 1.5f, 2.2f, 1.5f, 2.5f, 2f),
        new HordeRoleTuning(HordeSpawnRole.Heavy, .65f, 1.45f, 2.8f, 1.45f, 2.6f, 4f),
        new HordeRoleTuning(HordeSpawnRole.Flying, .7f, 1.4f, 2.1f, 1.35f, 2.2f, 3f),
        new HordeRoleTuning(HordeSpawnRole.Support, 1f, 1f, 2.4f, 1.45f, 1f, 6f),
        new HordeRoleTuning(HordeSpawnRole.Other, 1f, 1f, 2.2f, 1.5f, 2.2f, 2f)
    };
    [Min(0f)] public float roleHealthDifficultyInfluence = .6f;
    [Min(0f)] public float roleSpeedDifficultyInfluence = .25f;
    [Min(0f)] public float roleDamageDifficultyInfluence = .5f;
    [Min(1f)] public float empEndSpeedBeforeVariant = 1.3f;

    [Header("Safe retirement")]
    [Min(1f)] public float retireDistance = 180f;
    [Min(0f)] public float retireGraceSeconds = 12f;
    [Min(.1f)] public float populationScanInterval = .5f;
    [Range(1, 32)] public int maxRetirementsPerScan = 12;
    [Tooltip("Fully exempt elites from retirement. Otherwise they use the longer specialist distance and grace.")]
    public bool protectElites = false;
    public bool protectEMP = true;
    public bool protectSupport = false;
    [Min(1f)] public float specialistRetireDistance = 250f;
    [Min(0f)] public float specialistRetireGraceSeconds = 30f;
    [Tooltip("Protect enemies close to the unoccupied, intact player car. Zero disables this extra protection.")]
    [Min(0f)] public float parkedCarProtectionDistance = 25f;
    public bool protectWounded = false;
    [Min(0f)] public float protectNearDecoyDistance = 30f;
}
