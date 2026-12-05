using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// The manager's existing private pools and lifetime APIs are intentionally shared
// by this partial. No extra MonoBehaviour, Update loop or enemy script is required.
public sealed partial class HordeManager
{
    [Header("Horde Director (v1.0)")]
    [SerializeField] private HordeSpawnMode spawnMode = HordeSpawnMode.LegacyContinuous;
    [Tooltip("Optional shared asset. When assigned, its settings override the inline settings below.")]
    [SerializeField] private HordeSpawnProfile spawnProfile;
    [SerializeField] private HordeSpawnSettings directorSettings = new HordeSpawnSettings();
    [Tooltip("Support Banners can only spawn as individual reinforcements, never as group members. Also disables Support-required group templates.")]
    [SerializeField] private bool supportBannersIndividualOnly = true;
    [SerializeField] private bool showDirectorDebug;
    [SerializeField] private bool showDirectorGizmos = true;
    private HordeSpawnSettings DS => spawnProfile != null && spawnProfile.settings != null ? spawnProfile.settings : directorSettings;

    [Header("Population Spawn Throttle (both modes)")]
    [Tooltip("Reduce ordinary reinforcement rate as the active HordeEnemy population approaches the normal enemy limit. Does not change spawn weights or enemy stats.")]
    [SerializeField] private bool throttleLegacySpawning = true;
    [Tooltip("Optional: apply the same population throttle to Directed Hordes. Off by default to preserve existing director balancing.")]
    [SerializeField] private bool throttleDirectedSpawning = false;
    [Tooltip("Fraction of the normal active enemy limit at which reinforcement slowdown begins.")]
    [SerializeField, Range(0f, .99f)] private float populationThrottleStart = .60f;
    [Tooltip("Fraction of the normal active enemy limit at which the minimum spawn rate is reached. The hard cap still stops ordinary spawning.")]
    [SerializeField, Range(.01f, 1f)] private float populationThrottleFull = .90f;
    [Tooltip("Remaining fraction of the normal requested spawn rate at high population. .5 = half rate. Keep above zero if enemies should keep arriving until the cap.")]
    [SerializeField, Range(.05f, 1f)] private float populationMinimumSpawnRate = .50f;

    // O(1): use the existing registered active population, not a scene/physics scan.
    // This is a soft rate multiplier; the existing hard cap and credit handling stay intact.
    private float PopulationSpawnFactor(bool directed)
    {
        if (directed ? !throttleDirectedSpawning : !throttleLegacySpawning) return 1f;
        float start = Mathf.Clamp(Nonnegative(populationThrottleStart, .60f), 0f, .99f);
        float full = Mathf.Clamp(Nonnegative(populationThrottleFull, .90f), start + .01f, 1f);
        float minimum = Mathf.Clamp(Nonnegative(populationMinimumSpawnRate, .50f), .05f, 1f);
        float occupancy = (float)activeEnemies.Count / Mathf.Max(1, normalActiveEnemyLimit);
        return Mathf.Lerp(1f, minimum, Mathf.InverseLerp(start, full, occupancy));
    }

    public float PopulationSpawnMultiplier => PopulationSpawnFactor(spawnMode == HordeSpawnMode.DirectedHordes && DS != null);

    private sealed class SpawnFootprint
    {
        public HordeSpawnRole role;
        public float radius, height, bottom, flightHeight;
        public bool flying;
    }
    private readonly Dictionary<EnemyPool, SpawnFootprint> footprints = new Dictionary<EnemyPool, SpawnFootprint>();
    private readonly Dictionary<HordeEnemy, float> distantSince = new Dictionary<HordeEnemy, float>();
    private readonly List<HordeEnemy> retirementQueue = new List<HordeEnemy>(32);
    private readonly Collider[] placementHits = new Collider[48];
    private readonly Plane[] viewPlanes = new Plane[6];
    private PlayerVehicleInteractor directorInteractor;
    private CharacterController directorCharacter;
    private CarController directorCar;
    private Rigidbody directorCarBody;
    private Camera directorCamera;
    private Vector3 directorAnchor, lastDirectorAnchor, directorVelocity;
    private bool directorHasAnchor, directorHasView;
    private float slowMin, slowMax;
    private float groupCredit, individualCredit, nextPopulationScan, phaseEnd;
    private int phaseIndex = -1;
    private HordeSpawnMode lastSpawnMode;
    private HordeSpawnSettings lastSettings;
    private HordeGroupTemplate pendingGroup, activeGroup;
    // Runtime-only neutral template: share the existing group deployment pipeline,
    // but never read authored composition multipliers or required roles in weighted mode.
    private readonly HordeGroupTemplate weightedGroup = new HordeGroupTemplate
    {
        label = "Weighted Group", formation = HordeFormation.Cluster,
        weight = 1f, unlockSeconds = 0f, requireRole = false, ensureRequiredRole = false,
        chaff = 1f, ranged = 1f, heavy = 1f, flying = 1f, support = 1f, other = 1f
    };
    private bool lastWeightedGroupMode;
    private int pendingSize, groupRemaining, groupTotal, groupIndex;
    private bool groupSpecialSpawned;
    private Terrain directorTerrain;
    private TerrainCollider directorTerrainCollider;
    private Vector3 groupAnchor, groupPlayerOrigin, groupAxis;
    private float groupExpires;
    private int checksLeft, frameGroupAttempts, frameAttempts;
    private int statSpawned, statExternal, statAttempts, statPlaced, statRetired;
    private int statBoundary, statGround, statVisible, statBlocked, statSafety, statBudget;
    private int nearPopulation, midPopulation, farPopulation, remotePopulation;
    private float statWindowStart, displayedRate, displayedPlacement;
    private string debugText = "";
    private Vector3 lastAccepted, lastRejected;
    private bool hasAccepted, hasRejected;
    private int totalRetired;
    private float Progress01 => Mathf.Clamp01(ElapsedSeconds / Mathf.Max(1f, runDuration));

    private void ResetDirectedSpawning()
    {
        spawnCredit = 0f;
        groupCredit = individualCredit = 0f;
        phaseIndex = -1; phaseEnd = 0f;
        pendingGroup = activeGroup = null;
        lastWeightedGroupMode = DS != null && DS.useWeightedGroups;
        pendingSize = groupRemaining = groupTotal = groupIndex = 0;
        directorHasAnchor = directorHasView = false;
        directorVelocity = Vector3.zero;
        distantSince.Clear(); retirementQueue.Clear();
        nextPopulationScan = 0f;
        statWindowStart = ElapsedSeconds;
        statSpawned = statExternal = statAttempts = statPlaced = statRetired = 0;
        statBoundary = statGround = statVisible = statBlocked = statSafety = statBudget = 0;
        totalRetired = 0; displayedRate = displayedPlacement = 0f;
        nearPopulation = midPopulation = farPopulation = remotePopulation = 0;
        hasAccepted = hasRejected = false;
        debugText = "";
    }
    private void ForgetRetirementCandidate(HordeEnemy enemy) => distantSince.Remove(enemy);

    private SpawnFootprint Footprint(EnemyPool pool)
    {
        if (footprints.TryGetValue(pool, out SpawnFootprint f)) return f;
        var prefab = pool.prefab;
        var capsule = prefab.GetComponent<CapsuleCollider>();
        var flyer = prefab.GetComponent<HordeFlyingAttack>();
        var banner = prefab.GetComponent<HordeSupportBanner>();
        var chunky = prefab.GetComponent<HordeChunkyImpact>();
        f = new SpawnFootprint();
        f.flying = flyer != null && flyer.enabled && banner == null;
        f.role = banner != null ? HordeSpawnRole.Support : f.flying ? HordeSpawnRole.Flying :
            chunky != null && chunky.enabled ? HordeSpawnRole.Heavy : pool.isRanged ? HordeSpawnRole.Ranged :
            prefab == enemyPrefab ? HordeSpawnRole.Chaff : HordeSpawnRole.Other;
        f.flightHeight = f.flying ? flyer.SpawnHeightAboveGround : 0f;
        Vector3 scale = prefab.transform.localScale;
        scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        // Conservative bounds for unusual sideways capsules as well as vertical ones.
        Vector3 extent = capsule != null ? Vector3.one * capsule.radius : Vector3.one * .5f;
        Vector3 center = capsule != null ? capsule.center : Vector3.up * .5f;
        if (capsule != null) extent[capsule.direction] = Mathf.Max(capsule.radius, capsule.height * .5f);
        extent = Vector3.Scale(extent, scale); center = Vector3.Scale(center, scale);
        f.radius = Mathf.Max(.1f, Mathf.Max(extent.x, extent.z) + Mathf.Sqrt(center.x * center.x + center.z * center.z));
        f.bottom = center.y - extent.y;
        f.height = Mathf.Max(.2f, center.y + extent.y - Mathf.Min(0f, f.bottom));
        footprints.Add(pool, f);
        return f;
    }

    private HordeRoleTuning RoleTuning(HordeSpawnRole role)
    {
        if (DS == null || DS.roles == null) return null;
        foreach (var t in DS.roles) if (t != null && t.role == role) return t;
        return null;
    }
    private static float Nonnegative(float value, float fallback = 0f) =>
        float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Max(0f, value);
    private float DirectedWeight(EnemyPool pool, HordeGroupTemplate template, bool excludeSupport = false)
    {
        if ((excludeSupport || (supportBannersIndividualOnly && template != null)) &&
            Footprint(pool).role == HordeSpawnRole.Support) return 0f;
        float baseWeight = pool.weight;
        var settings = DS;
        if (settings != null && settings.evolvingWeights)
        {
            var tuning = RoleTuning(Footprint(pool).role);
            if (tuning != null && tuning.weightOverRun != null)
                baseWeight *= Nonnegative(tuning.weightOverRun.Evaluate(Progress01), 1f);
        }
        float weight = baseWeight + TarotModifiers.GetSpawnWeightBonus(pool.prefab);
        if (template != null) weight *= Nonnegative(template.Factor(Footprint(pool).role));
        return Nonnegative(weight);
    }
    private bool DirectedEligible(EnemyPool pool) => pool.prefab != null && pool.prefab.enabled &&
        pool.activeCount < pool.maxActive && ElapsedSeconds >= pool.unlockSeconds &&
        (!pool.isRanged || (rangedProjectilePool != null && rangedProjectilePool.isActiveAndEnabled && rangedProjectilePool.IsReady));
    private float DirectedWeightSum(HordeGroupTemplate group, HordeSpawnRole? required = null, bool excludeSupport = false)
    {
        float sum = 0f;
        foreach (var pool in enemyPools)
            if (DirectedEligible(pool) && (!required.HasValue || Footprint(pool).role == required.Value)) sum += DirectedWeight(pool, group, excludeSupport);
        return sum;
    }
    private EnemyPool ChooseDirectedPool(HordeGroupTemplate group, HordeSpawnRole? required = null, bool excludeSupport = false)
    {
        float sum = DirectedWeightSum(group, required, excludeSupport);
        if (sum <= 0f) return null;
        float roll = Random.value * sum;
        EnemyPool last = null;
        foreach (var pool in enemyPools)
        {
            if (!DirectedEligible(pool) || (required.HasValue && Footprint(pool).role != required.Value)) continue;
            float w = DirectedWeight(pool, group, excludeSupport);
            if (w <= 0f) continue;
            last = pool; roll -= w;
            if (roll <= 0f) return pool;
        }
        return last;
    }
    private void ApplyDirectedStats(EnemyPool pool, HordeEnemyVariant variant, ref float health, ref float speed, ref float damage)
    {
        if (DS == null || !DS.roleStatScaling) return;
        var t = RoleTuning(Footprint(pool).role);
        if (t == null) return;
        float ramp = Mathf.Pow(Progress01, Mathf.Max(.01f, timeScalingExponent));
        float extra = PlayerDifficulty - 1f;
        health = Scale(t.endHealth, ramp, extra, DS.roleHealthDifficultyInfluence);
        speed = Scale(variant == HordeEnemyVariant.EMP ? DS.empEndSpeedBeforeVariant : t.endSpeed, ramp, extra, DS.roleSpeedDifficultyInfluence);
        damage = Scale(t.endDamage, ramp, extra, DS.roleDamageDifficultyInfluence);
    }
    private float SpawnCost(EnemyPool pool)
    {
        if (!DS.encounterCosts || pool == null) return 1f;
        var tuning = RoleTuning(Footprint(pool).role);
        return tuning == null ? 1f : Mathf.Clamp(Nonnegative(tuning.encounterCost, 1f), 1f, 20f);
    }

    private void TickSpawnMode(float dt, float rate)
    {
        if (lastSpawnMode != spawnMode || lastSettings != DS)
        {
            ResetDirectedSpawning(); lastSpawnMode = spawnMode; lastSettings = DS;
        }
        if (spawnMode != HordeSpawnMode.DirectedHordes || DS == null)
        {
            TickRunSpawning(dt, rate * PopulationSpawnFactor(false), normalActiveEnemyLimit, maxSpawnsPerFrame);
            return;
        }
        runActiveLimit = Mathf.Max(1, normalActiveEnemyLimit);
        if (!spawnWaves || player == null || dt <= 0f || enemyPools.Count == 0)
        {
            groupCredit = individualCredit = 0f; pendingGroup = activeGroup = null; groupRemaining = pendingSize = 0;
            return;
        }
        ResolveDirectorTarget(dt);
        float pressure = TickPressure();
        if (ElapsedSeconds >= nextPopulationScan)
        {
            nextPopulationScan = ElapsedSeconds + Mathf.Max(.1f, DS.populationScanInterval);
            ScanPopulation();
        }
        if (!IsRunning) return;
        int available = runActiveLimit - activeEnemies.Count;
        if (available <= 0)
        {
            groupCredit = individualCredit = 0f; pendingGroup = activeGroup = null; pendingSize = groupRemaining = 0;
            RefreshDirectorDebug(pressure); return;
        }
        if (groupRemaining > 0 && (ElapsedSeconds >= groupExpires ||
            FlatDistance(groupPlayerOrigin, directorAnchor) > Mathf.Max(0f, DS.groupAnchorMaxPlayerTravel)))
        {
            // Cancel stale formations after substantial movement/teleport, without catch-up bursts.
            groupRemaining = 0; activeGroup = null; groupCredit = Mathf.Min(groupCredit, 1f);
        }
        float incoming = dt * Mathf.Min(Mathf.Max(.1f, maxEnemiesPerSecond),
            BaseEnemiesPerSecond * Mathf.Max(0f, rate) * Nonnegative(DS.overallSpawnRate) * pressure) * PopulationSpawnFactor(true);
        // Mode changes invalidate in-progress formations, not the independent spawn credit,
        // pressure cycle or population tracking. Avoid a catch-up burst on switching.
        if (lastWeightedGroupMode != DS.useWeightedGroups)
        {
            lastWeightedGroupMode = DS.useWeightedGroups;
            pendingGroup = activeGroup = null;
            pendingSize = groupRemaining = groupTotal = groupIndex = 0;
            groupCredit = Mathf.Min(groupCredit, 1f);
        }
        bool groupsEnabled = DS.groupSpawning && (DS.useWeightedGroups ||
            (DS.groups != null && DS.groups.Length > 0));
        float fraction = groupsEnabled ? Mathf.Clamp01(DS.groupBudgetFraction) : 0f;
        if (!groupsEnabled || fraction <= 0f)
        {
            pendingGroup = activeGroup = null; pendingSize = groupRemaining = 0; groupCredit = 0f;
        }
        // Credit can become briefly negative when costs are enabled; debt is paid by future credit.
        groupCredit = Mathf.Min(Mathf.Max(2f, DS.maxGroupCredit), groupCredit + incoming * fraction);
        individualCredit = Mathf.Min(Mathf.Max(1f, DS.maxIndividualCredit), individualCredit + incoming * (1f - fraction));
        checksLeft = Mathf.Clamp(DS.maxPlacementChecksPerFrame, 4, 256);
        frameAttempts = frameGroupAttempts = 0;
        int limit = Mathf.Max(1, maxSpawnsPerFrame);
        if (fraction > 0f && groupRemaining == 0)
        {
            if (pendingGroup == null || !TemplateEligible(pendingGroup))
            {
                pendingGroup = ChooseTemplate();
                if (pendingGroup != null)
                {
                    int low = Mathf.Clamp(pendingGroup.minMembers, 2, 48);
                    int high = Mathf.Clamp(pendingGroup.maxMembers, low, 48);
                    int maxAffordable = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(2f, DS.maxGroupCredit)), 2, 48);
                    pendingSize = Mathf.Clamp(Mathf.RoundToInt(Random.Range(low, high + 1) *
                        Mathf.Lerp(1f, Mathf.Max(.1f, DS.groupSizeAtEndMultiplier), Progress01)), 2, maxAffordable);
                }
            }
            if (pendingGroup == null)
            {
                individualCredit = Mathf.Min(Mathf.Max(1f, DS.maxIndividualCredit), individualCredit + Mathf.Max(0f, groupCredit));
                groupCredit = 0f;
            }
            else if (groupCredit >= Mathf.Min(pendingSize, available))
            {
                // The anchor is chosen for a real eligible archetype; each member is independently validated.
                var sample = pendingGroup.requireRole && pendingGroup.ensureRequiredRole
                    ? ChooseDirectedPool(pendingGroup, pendingGroup.requiredRole) : ChooseDirectedPool(pendingGroup);
                if (sample != null && FindAnchor(sample, out groupAnchor))
                {
                    activeGroup = pendingGroup; groupTotal = groupRemaining = Mathf.Min(pendingSize, available);
                    groupSpecialSpawned = false;
                    groupIndex = 0; groupExpires = ElapsedSeconds + Mathf.Max(.1f, DS.groupDeploymentTimeout);
                    groupPlayerOrigin = directorAnchor;
                    groupAxis = Flat(directorAnchor - groupAnchor).normalized;
                    if (groupAxis.sqrMagnitude < .01f) groupAxis = Vector3.forward;
                    pendingGroup = null;
                }
                else
                {
                    // A blocked anchor cannot bank a full burst indefinitely.
                    groupCredit = Mathf.Max(0f, groupCredit - Mathf.Max(1f, pendingSize * .5f));
                    pendingGroup = null;
                }
            }
        }
        // Prioritize one ordinary trickle attempt before group deployment, then share remaining frame budget.
        if (IsRunning && individualCredit >= 1f && activeEnemies.Count < runActiveLimit && checksLeft > 0)
            AttemptDirectedSpawn(null, ref individualCredit);
        while (IsRunning && frameAttempts < limit && checksLeft > 0 && activeEnemies.Count < runActiveLimit &&
            groupRemaining > 0 && groupCredit >= 1f && frameGroupAttempts < Mathf.Clamp(DS.groupMembersPerFrame, 1, 12))
        {
            AttemptDirectedSpawn(activeGroup, ref groupCredit);
            groupRemaining--; groupIndex++; frameGroupAttempts++;
        }
        if (groupRemaining <= 0) activeGroup = null;
        while (IsRunning && frameAttempts < limit && individualCredit >= 1f && checksLeft > 0 && activeEnemies.Count < runActiveLimit)
            AttemptDirectedSpawn(null, ref individualCredit);
        if (activeEnemies.Count >= runActiveLimit)
        {
            groupCredit = individualCredit = 0f; groupRemaining = 0; activeGroup = pendingGroup = null;
        }
        if (checksLeft <= 0 && (individualCredit >= 1f || (groupRemaining > 0 && groupCredit >= 1f))) statBudget++;
        RefreshDirectorDebug(pressure);
    }

    private bool TemplateEligible(HordeGroupTemplate t)
    {
        if (t == null || t.weight <= 0f || ElapsedSeconds < t.unlockSeconds || DirectedWeightSum(t) <= 0f) return false;
        if (!t.requireRole) return true;
        foreach (var pool in enemyPools)
            if (DirectedEligible(pool) && Footprint(pool).role == t.requiredRole && DirectedWeight(pool, t) > 0f) return true;
        return false;
    }
    private HordeGroupTemplate ChooseTemplate()
    {
        if (DS.useWeightedGroups)
        {
            // No dependence on the authored Groups array. Every member rolls the
            // normal eligible weights, including optional evolution and Tarot bonuses.
            // The non-null neutral template preserves the individual-only support filter.
            weightedGroup.minMembers = Mathf.Clamp(DS.weightedGroupMinMembers, 2, 48);
            weightedGroup.maxMembers = Mathf.Clamp(DS.weightedGroupMaxMembers, weightedGroup.minMembers, 48);
            weightedGroup.radius = Nonnegative(DS.weightedGroupRadius, 10f);
            return TemplateEligible(weightedGroup) ? weightedGroup : null;
        }
        if (DS.groups == null) return null;
        float sum = 0f;
        foreach (var t in DS.groups) if (TemplateEligible(t)) sum += Nonnegative(t.weight);
        if (sum <= 0f) return null;
        float roll = Random.value * sum;
        HordeGroupTemplate last = null;
        foreach (var t in DS.groups)
        {
            if (!TemplateEligible(t)) continue;
            last = t; roll -= Nonnegative(t.weight);
            if (roll <= 0f) return t;
        }
        return last;
    }
    private float TickPressure()
    {
        var phases = DS.phases;
        if (!DS.pacing || phases == null || phases.Length == 0) { phaseIndex = -1; return 1f; }
        if (phaseIndex < 0 || phaseIndex >= phases.Length || ElapsedSeconds >= phaseEnd)
        {
            for (int i = 0; i < phases.Length; i++)
            {
                phaseIndex = (phaseIndex + 1) % phases.Length;
                var phase = phases[phaseIndex];
                if (phase == null) continue;
                float min = Mathf.Max(.1f, phase.duration.x);
                phaseEnd = ElapsedSeconds + Random.Range(min, Mathf.Max(min, phase.duration.y));
                break;
            }
        }
        return phases[phaseIndex] == null ? 1f : Nonnegative(phases[phaseIndex].spawnMultiplier, 1f);
    }

    private void AttemptDirectedSpawn(HordeGroupTemplate group, ref float credit)
    {
        frameAttempts++; statAttempts++;
        // Preserve the registered external option probability relative to the ordinary
        // eligible weights, independently of temporary group composition biases.
        if (TarotModifiers.HasSpawnOptions && TarotModifiers.TrySpawnOption(DirectedWeightSum(null)))
        {
            credit -= 1f; statExternal++; return;
        }
        EnemyPool pool = null;
        if (group != null && group.requireRole && group.ensureRequiredRole && !groupSpecialSpawned)
            pool = ChooseDirectedPool(group, group.requiredRole);
        if (pool == null) pool = ChooseDirectedPool(group) ??
            ChooseDirectedPool(null, null, group != null && supportBannersIndividualOnly);
        if (pool == null) { credit -= 1f; return; }
        Vector3 position;
        bool found = group == null ? FindAnchor(pool, out position) : FindMember(pool, group, out position);
        if (!found) { credit -= 1f; return; }
        if (!IsRunning || activeEnemies.Count >= runActiveLimit || !DirectedEligible(pool)) { credit -= 1f; return; }
        Vector3 direction = Flat(directorAnchor - position);
        Quaternion rotation = direction.sqrMagnitude > .01f ? Quaternion.LookRotation(direction) : Quaternion.identity;
        credit -= SpawnCost(pool);
        HordeEnemy enemy = SpawnFromPool(pool, position, rotation, directed: true);
        if (enemy != null)
        {
            statSpawned++; statPlaced++; lastAccepted = position; hasAccepted = true;
            if (group != null && group.requireRole && Footprint(pool).role == group.requiredRole) groupSpecialSpawned = true;
        }
    }

    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    private static float FlatDistance(Vector3 a, Vector3 b) => Flat(a - b).magnitude;
    private void ResolveDirectorTarget(float dt)
    {
        if (directorInteractor == null)
        {
            directorInteractor = player.GetComponentInParent<PlayerVehicleInteractor>();
            if (directorInteractor == null) directorInteractor = player.GetComponentInChildren<PlayerVehicleInteractor>(true);
        }
        if (directorCharacter == null) directorCharacter = player.GetComponentInParent<CharacterController>();
        CarController car = directorInteractor != null && directorInteractor.IsInVehicle ? directorInteractor.currentCarController : null;
        if (car != null && car.IsVehicleWrecked) car = null;
        bool changedCar = directorCar != car;
        if (changedCar) { directorCar = car; directorCarBody = car != null ? car.GetComponent<Rigidbody>() : null; }
        directorAnchor = car != null ? car.transform.position : player.position;
        Vector3 measured = directorCarBody != null ? directorCarBody.velocity :
            directorCharacter != null && directorCharacter.enabled ? directorCharacter.velocity :
            directorHasAnchor ? (directorAnchor - lastDirectorAnchor) / Mathf.Max(.001f, dt) : Vector3.zero;
        measured = Flat(measured);
        bool teleported = directorHasAnchor && FlatDistance(directorAnchor, lastDirectorAnchor) > Mathf.Max(1f, DS.teleportResetDistance);
        if (!directorHasAnchor || changedCar || teleported)
        {
            directorVelocity = teleported ? Vector3.zero : measured;
            if (teleported || changedCar) { groupRemaining = 0; activeGroup = pendingGroup = null; groupCredit = Mathf.Min(groupCredit, 1f); }
        }
        else directorVelocity = Vector3.Lerp(directorVelocity, measured, 1f - Mathf.Exp(-Mathf.Max(.01f, DS.velocitySmoothing) * dt));
        directorHasAnchor = true; lastDirectorAnchor = directorAnchor;
        directorCamera = directorInteractor != null ? directorInteractor.ActiveViewCamera : null;
        if (directorCamera == null || !directorCamera.isActiveAndEnabled) directorCamera = Camera.main;
        Terrain terrain = terrainGenerator != null ? terrainGenerator.terrain : null;
        if (directorTerrain != terrain || (terrain != null && directorTerrainCollider == null))
        {
            directorTerrain = terrain;
            directorTerrainCollider = terrain != null ? terrain.GetComponent<TerrainCollider>() : null;
        }
        directorHasView = directorCamera != null && directorCamera.isActiveAndEnabled;
        if (directorHasView) GeometryUtility.CalculateFrustumPlanes(directorCamera, viewPlanes);
        float speed = directorVelocity.magnitude * 3.6f;
        float blend = Mathf.Clamp01(speed / Mathf.Max(1f, DS.fullSpeedKmh));
        slowMin = Mathf.Max(0f, DS.adaptivePlacement ? Mathf.Lerp(DS.slowSpawnRange.x, DS.fastSpawnRange.x, blend) : minSpawnRadius);
        slowMax = Mathf.Max(slowMin + .1f, DS.adaptivePlacement ? Mathf.Lerp(DS.slowSpawnRange.y, DS.fastSpawnRange.y, blend) : spawnRadius);
    }

    private Vector3 CandidateDirection()
    {
        float angle = Random.Range(0f, 360f);
        float blend = Mathf.Clamp01(directorVelocity.magnitude * 3.6f / Mathf.Max(1f, DS.fullSpeedKmh));
        if (DS.adaptivePlacement && directorVelocity.sqrMagnitude > .25f && Random.value < DS.fastForwardBias * blend)
            return Quaternion.AngleAxis(Random.Range(-DS.forwardHalfAngle, DS.forwardHalfAngle), Vector3.up) * directorVelocity.normalized;
        return Quaternion.AngleAxis(angle, Vector3.up) * Vector3.forward;
    }
    private bool FindAnchor(EnemyPool pool, out Vector3 position)
    {
        position = Vector3.zero; float best = float.NegativeInfinity;
        int tries = Mathf.Clamp(DS.anchorCandidates, 1, 24);
        for (int i = 0; i < tries && checksLeft > 0; i++)
        {
            Vector3 direction = CandidateDirection();
            float distance = Mathf.Sqrt(Random.Range(slowMin * slowMin, slowMax * slowMax));
            Vector3 point = directorAnchor + direction * distance;
            if (!ValidatePosition(pool, point, out Vector3 p)) continue;
            float score = Random.value * .5f;
            if (directorVelocity.sqrMagnitude > .25f && DS.adaptivePlacement)
                score += Vector3.Dot(direction, directorVelocity.normalized) * Mathf.Clamp01(directorVelocity.magnitude / 28f) * .75f;
            if (Visible(p, 2f)) score -= 2f;
            if (DS.densityRadius > 0f && DS.densityPenalty > 0f)
            {
                float r2 = DS.densityRadius * DS.densityRadius;
                foreach (var enemy in activeEnemies)
                    if (enemy != null && Flat(enemy.transform.position - p).sqrMagnitude <= r2) score -= DS.densityPenalty;
            }
            if (score > best) { best = score; position = p; }
        }
        return best > float.NegativeInfinity;
    }
    private bool FindMember(EnemyPool pool, HordeGroupTemplate group, out Vector3 position)
    {
        float radius = Mathf.Max(DS.minimumMemberSpacing, group.radius);
        Vector3 side = Vector3.Cross(Vector3.up, groupAxis);
        int tries = Mathf.Clamp(DS.memberAttempts, 1, 16);
        for (int i = 0; i < tries && checksLeft > 0; i++)
        {
            Vector2 random = Random.insideUnitCircle;
            Vector3 offset;
            if (group.formation == HordeFormation.Line)
            {
                float t = groupTotal <= 1 ? 0f : groupIndex / (float)(groupTotal - 1) * 2f - 1f;
                offset = side * (t * radius + random.x * radius * .4f) + groupAxis * random.y * radius * .35f;
            }
            else if (group.formation == HordeFormation.Wedge)
            {
                float t = groupTotal <= 1 ? 0f : groupIndex / (float)(groupTotal - 1);
                offset = -groupAxis * (t * radius + random.y * radius * .3f) + side * ((groupIndex % 2 == 0 ? -1f : 1f) * t * radius + random.x * radius * .3f);
            }
            else offset = new Vector3(random.x, 0f, random.y) * radius;
            if (i > 2) offset += new Vector3(random.y, 0f, random.x) * radius * .5f;
            if (ValidatePosition(pool, groupAnchor + offset, out position)) return true;
        }
        position = Vector3.zero; return false;
    }
    private bool Visible(Vector3 position, float size)
    {
        if (!directorHasView) return false;
        // Centre at the root and cover both above and below it (many prefabs use a mid-body pivot).
        return GeometryUtility.TestPlanesAABB(viewPlanes, new Bounds(position,
            Vector3.one * (Mathf.Max(.1f, size) * 2f + Mathf.Max(0f, DS.visibilityPadding) * 2f)));
    }
    private bool Reject(Vector3 p) { lastRejected = p; hasRejected = true; return false; }
    private bool ValidatePosition(EnemyPool pool, Vector3 candidate, out Vector3 position)
    {
        position = Vector3.zero;
        if (checksLeft-- <= 0) { statBudget++; return false; }
        var f = Footprint(pool);
        float scale = pool.prefab.CanBeElite ? Mathf.Max(1f, eliteScale) : 1f;
        float radius = f.radius * scale + Mathf.Max(0f, DS.extraBodyClearance);
        float distance = FlatDistance(candidate, directorAnchor);
        // Each member respects minimum distance; group edges may extend past the outer radius.
        if (distance < slowMin || (empTargetCar != null && empTargetCar != directorCar &&
            FlatDistance(candidate, empTargetCar.transform.position) < Mathf.Max(0f, DS.unoccupiedCarClearance) + radius))
        { statSafety++; return Reject(candidate); }
        if (DS.adaptivePlacement && directorVelocity.sqrMagnitude > 1f)
        {
            Vector3 heading = directorVelocity.normalized, offset = Flat(candidate - directorAnchor);
            float forward = Vector3.Dot(offset, heading);
            float lateral = (offset - heading * forward).magnitude;
            if (forward > 0f && forward < directorVelocity.magnitude * Mathf.Max(0f, DS.minForwardTravelSeconds) &&
                lateral < Mathf.Max(0f, DS.forwardSafetyHalfWidth) + radius)
            { statSafety++; return Reject(candidate); }
        }
        if (terrainGenerator != null && !terrainGenerator.IsInsidePlayableArea(candidate, Mathf.Max(DS.boundaryPadding, radius)))
        { statBoundary++; return Reject(candidate); }
        float h = Mathf.Max(1f, raycastHeight);
        Vector3 origin = candidate; origin.y = directorAnchor.y + h;
        Terrain terrain = directorTerrain;
        TerrainCollider tc = directorTerrainCollider;
        if (terrain != null && terrain.terrainData != null) origin.y = Mathf.Max(origin.y, terrain.transform.position.y + terrain.terrainData.size.y + 2f);
        float rayLength = h * 2f + Mathf.Max(0f, origin.y - directorAnchor.y - h);
        RaycastHit hit = default(RaycastHit);
        bool grounded;
        if (DS.terrainOnly && terrain != null)
            grounded = tc != null && tc.enabled && (groundLayer.value & (1 << tc.gameObject.layer)) != 0 && tc.Raycast(new Ray(origin, Vector3.down), out hit, rayLength);
        else grounded = Physics.Raycast(origin, Vector3.down, out hit, rayLength, groundLayer, QueryTriggerInteraction.Ignore);
        if (!grounded) { statGround++; return Reject(candidate); }
        if (Vector3.Angle(hit.normal, Vector3.up) > Mathf.Clamp(DS.maximumGroundSlope, 1, 90)) { statGround++; return Reject(hit.point); }
        position = hit.point + Vector3.up * Mathf.Max(f.flying ? f.flightHeight : enemySpawnHeight, -f.bottom * scale + .03f);
        float height = Mathf.Max(radius * 2f, f.height * scale);
        if (DS.avoidCameraView && ((!directorHasView && DS.requireCamera) ||
            (Visible(position, Mathf.Max(radius * 2f, height)) && (!DS.allowDistantVisibleSpawns || distance < DS.visibleSpawnMinimumDistance))))
        { statVisible++; return Reject(position); }
        // Actual overlap check includes all solid blockers by default, ignoring only the ground we chose.
        Vector3 low = position + Vector3.up * (Mathf.Min(0f, f.bottom * scale) + radius);
        Vector3 high = low + Vector3.up * Mathf.Max(0f, height - 2f * radius);
        int count = Physics.OverlapCapsuleNonAlloc(low, high, radius, placementHits, DS.blockerLayers, QueryTriggerInteraction.Ignore);
        if (count >= placementHits.Length) { statBlocked++; return Reject(position); }
        for (int i = 0; i < count; i++)
            if (placementHits[i] != null && placementHits[i] != hit.collider) { statBlocked++; return Reject(position); }
        // New pooled objects may not yet be represented in the physics broadphase.
        // The manager list is authoritative immediately after activation.
        float spacing = Mathf.Max(.1f, DS.minimumMemberSpacing);
        foreach (var enemy in activeEnemies)
        {
            if (enemy == null || !enemy.isActiveAndEnabled) continue;
            float otherRadius = owningPools.TryGetValue(enemy, out EnemyPool other) ? Footprint(other).radius * (enemy.IsElite ? Mathf.Max(1f, eliteScale) : 1f) : .6f;
            if (Mathf.Abs(enemy.transform.position.y - position.y) > height + 3f) continue;
            float separation = Mathf.Max(spacing, radius + otherRadius);
            if (Flat(enemy.transform.position - position).sqrMagnitude < separation * separation)
            { statBlocked++; return Reject(position); }
        }
        return true;
    }

    private void ScanPopulation()
    {
        nearPopulation = midPopulation = farPopulation = remotePopulation = 0;
        retirementQueue.Clear();
        TurretGun turret = empTargetCar != null ? empTargetCar.VehicleTurret : null;
        Transform mark = turret != null ? turret.MarkedTarget : null;
        TurretGun occupiedTurret = directorCar != null ? directorCar.VehicleTurret : null;
        Transform otherMark = occupiedTurret != null ? occupiedTurret.MarkedTarget : null;
        foreach (var enemy in activeEnemies)
        {
            if (enemy == null || enemy.IsDead || !enemy.isActiveAndEnabled) continue;
            Vector3 p = enemy.transform.position;
            float d = FlatDistance(p, directorAnchor);
            if (d <= 60f) nearPopulation++; else if (d <= 120f) midPopulation++; else if (d <= 180f) farPopulation++; else remotePopulation++;
            bool specialist = enemy.IsElite || enemy.IsEMP || enemy.IsSupportBanner;
            float retireDistance = Mathf.Max(1f, DS.retireDistance);
            float grace = Mathf.Max(0f, DS.retireGraceSeconds);
            if (specialist)
            {
                retireDistance = Mathf.Max(retireDistance, DS.specialistRetireDistance);
                grace = Mathf.Max(grace, DS.specialistRetireGraceSeconds);
            }
            bool safe = DS.recycleDistantEnemies && directorHasView && d > retireDistance &&
                owningPools.ContainsKey(enemy) && !enemy.IsTarotEventEnemy && enemy.transform != mark && enemy.transform != otherMark &&
                (!DS.protectElites || !enemy.IsElite) && (!DS.protectEMP || !enemy.IsEMP) && (!DS.protectSupport || !enemy.IsSupportBanner) &&
                (!DS.protectWounded || enemy.CurrentHealth >= enemy.MaxHealth - .01f) &&
                (DS.parkedCarProtectionDistance <= 0f || empTargetCar == null || empTargetCar == directorCar ||
                    empTargetCar.IsVehicleWrecked || !empTargetCar.gameObject.activeInHierarchy ||
                    FlatDistance(p, empTargetCar.transform.position) > DS.parkedCarProtectionDistance) &&
                !Visible(p, 5f);
            if (safe && decoyCars.Count > 0)
            {
                float nearest = float.PositiveInfinity;
                foreach (var decoy in decoyCars)
                    if (decoy != null && decoy.TryGetTarget(p, ref nearest, out Vector3 decoyPosition) &&
                        FlatDistance(p, decoyPosition) <= DS.protectNearDecoyDistance) { safe = false; break; }
            }
            if (!safe) { distantSince.Remove(enemy); continue; }
            if (!distantSince.TryGetValue(enemy, out float since)) { distantSince[enemy] = ElapsedSeconds; continue; }
            if (ElapsedSeconds - since >= grace && retirementQueue.Count < Mathf.Clamp(DS.maxRetirementsPerScan, 1, 32)) retirementQueue.Add(enemy);
        }
        // Never mutate the manager's active list while enumerating it.
        foreach (var enemy in retirementQueue)
        {
            if (!IsRunning) break;
            if (enemy != null && enemy.isActiveAndEnabled && !enemy.IsDead)
            { DespawnEnemy(enemy); totalRetired++; statRetired++; }
        }
        retirementQueue.Clear();
    }

    private void RefreshDirectorDebug(float pressure)
    {
        float span = ElapsedSeconds - statWindowStart;
        if (span < 1f) return;
        displayedRate = statSpawned / Mathf.Max(.01f, span);
        int localAttempts = statAttempts - statExternal;
        displayedPlacement = localAttempts > 0 ? statPlaced * 100f / localAttempts : 0f;
        if (showDirectorDebug)
        {
            string phase = phaseIndex >= 0 && DS.phases != null && phaseIndex < DS.phases.Length && DS.phases[phaseIndex] != null ? DS.phases[phaseIndex].label : "Continuous";
            string group = activeGroup != null ? activeGroup.label + " (" + groupRemaining + " left)" : pendingGroup != null ? pendingGroup.label + " (saving " + pendingSize + ")" : "—";
            debugText = $"HORDE DIRECTOR  |  {phase} ×{pressure:F2}   {Mathf.Max(0f, phaseEnd - ElapsedSeconds):F1}s\n" +
                $"Active {activeEnemies.Count}/{runActiveLimit}   Throttle ×{PopulationSpawnFactor(true):F2}   New HordeEnemy/s {displayedRate:F1}   External slots/s {statExternal / span:F1}\n" +
                $"Near 0–60: {nearPopulation} | 60–120: {midPopulation} | 120–180: {farPopulation} | 180+: {remotePopulation}\n" +
                $"Speed {directorVelocity.magnitude * 3.6f:F0} km/h   Ring {slowMin:F0}–{slowMax:F0} m\n" +
                $"Credit {individualCredit:F1} individual / {groupCredit:F1} group   {group}\n" +
                $"Member/individual success {displayedPlacement:F0}%   Retired {totalRetired} (+{statRetired}/window)\n" +
                $"Candidate rejects: bounds {statBoundary}, ground {statGround}, visible {statVisible}, blocked {statBlocked}, safety {statSafety}, exhausted frames {statBudget}";
        }
        statWindowStart = ElapsedSeconds;
        statSpawned = statExternal = statAttempts = statPlaced = statRetired = 0;
        statBoundary = statGround = statVisible = statBlocked = statSafety = statBudget = 0;
    }
    private void OnGUI()
    {
        if (!showDirectorDebug || !IsRunning) return;
        if (spawnMode != HordeSpawnMode.DirectedHordes || DS == null)
        {
            float baseline = Mathf.Min(Mathf.Max(.1f, maxEnemiesPerSecond), BaseEnemiesPerSecond * Mathf.Max(0f, SpawnRateMultiplier));
            float multiplier = PopulationSpawnFactor(false);
            float requested = spawnWaves && activeEnemies.Count < Mathf.Max(1, normalActiveEnemyLimit) ? baseline * multiplier : 0f;
            GUI.Box(new Rect(12f, 82f, Mathf.Min(510f, Screen.width - 24f), 66f), "");
            GUI.Label(new Rect(20f, 86f, Mathf.Min(500f, Screen.width - 40f), 58f),
                $"LEGACY CONTINUOUS | Active {activeEnemies.Count}/{Mathf.Max(1, normalActiveEnemyLimit)}\n" +
                $"Population throttle ×{multiplier:F2} | Requested {requested:F2}/s (baseline {baseline:F2}/s)");
            return;
        }
        if (string.IsNullOrEmpty(debugText)) return;
        GUI.Box(new Rect(12f, 82f, Mathf.Min(690f, Screen.width - 24f), 158f), "");
        GUI.Label(new Rect(20f, 86f, Mathf.Min(680f, Screen.width - 40f), 150f), debugText);
    }
    private void OnDrawGizmosSelected()
    {
        if (!showDirectorGizmos || spawnMode != HordeSpawnMode.DirectedHordes || DS == null || player == null) return;
        Vector3 center = Application.isPlaying && directorHasAnchor ? directorAnchor : player.position;
        Gizmos.color = new Color(.3f, .9f, .7f, .7f);
        DrawDirectorRing(center, Application.isPlaying && directorHasAnchor ? slowMin : DS.adaptivePlacement ? DS.slowSpawnRange.x : minSpawnRadius);
        DrawDirectorRing(center, Application.isPlaying && directorHasAnchor ? slowMax : DS.adaptivePlacement ? DS.slowSpawnRange.y : spawnRadius);
        Gizmos.color = new Color(.9f, .6f, .3f, .6f); DrawDirectorRing(center, DS.retireDistance);
        Gizmos.DrawLine(center, center + directorVelocity * DS.minForwardTravelSeconds);
        if (activeGroup != null) { Gizmos.color = Color.yellow; DrawDirectorRing(groupAnchor, activeGroup.radius); }
        if (hasAccepted) { Gizmos.color = Color.green; Gizmos.DrawWireSphere(lastAccepted, 1f); }
        if (hasRejected) { Gizmos.color = Color.red; Gizmos.DrawWireSphere(lastRejected, 1f); }
    }
    private static void DrawDirectorRing(Vector3 center, float radius)
    {
        Vector3 previous = center + Vector3.right * radius;
        for (int i = 1; i <= 64; i++)
        {
            float a = i * Mathf.PI * 2f / 64f;
            Vector3 next = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
            Gizmos.DrawLine(previous, next); previous = next;
        }
    }
}
