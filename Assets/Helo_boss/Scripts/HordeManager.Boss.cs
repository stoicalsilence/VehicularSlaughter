using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using Random = UnityEngine.Random;

public sealed partial class HordeManager
{
    [Header("Final Boss Encounter")]
    [Tooltip("Draw one valid prefab when the existing run countdown reaches zero.")]
    [SerializeField] private bool enableFinalBoss = true;
    [SerializeField] private RunBoss[] bossPool = new RunBoss[0];
    [Tooltip("Optional existing gameplay Canvas. When empty, use Run Timer's Canvas or create a screen overlay.")]
    [SerializeField] private Canvas bossHudCanvas;
    [SerializeField] private Vector2 bossHudOffset = new Vector2(0f,-120f);
    [Tooltip("Optional minimum size. The Boss Health prefab sets the base dimensions for both states.")]
    [SerializeField] private Vector2 bossHudSize = new Vector2(440f,70f);
    [Tooltip("Invoked once after the boss destruction animation, at the start of the last stand.")]
    [SerializeField] private UnityEvent onBossDefeated = new UnityEvent();
    // Immediate kill registration, and a separate presentation-complete hook.
    public event Action<RunBoss> BossKilled;
    public event Action<RunBoss> BossDefeated;
    public bool BossEncounterStarted { get; private set; }
    public bool IsBossFightActive => activeBoss != null && !bossFinished;
    internal int ChallengeBonus { get; private set; }
    public bool HasDefeatedBoss { get; private set; }
    // Targeting may see either boss. Only activeBoss controls final encounter flow.
    public RunBoss ActiveBoss => activeBoss != null ? activeBoss : summonedBoss;
    private RunBoss summonedBoss;
    public bool LastStandActive => bossFinished && IsRunning;
    private float lastStandStarted;

    [Header("Last Stand")]
    [Tooltip("Seconds for enemy health and damage to double. Movement speed grows more slowly on the same curve.")]
    [SerializeField, Min(1f)] private float lastStandDoublingSeconds = 25f;
    [Tooltip("Movement speed gained per health and damage doubling, as a fraction of pre-Last Stand speed.")]
    [SerializeField, Min(0f)] private float lastStandSpeedPerDoubling = 0.0875f;
    [Tooltip("Extra spawn rate multiplier gained each second, starting at 2x and capped at 14x.")]
    [SerializeField, Min(0f)] private float lastStandSpawnGrowth = 2f / 22f;
    [Tooltip("Additional spawn rate at the end of the ramp, before the existing 14x and director limits.")]
    [SerializeField, Min(0f)] private float lastStandSpawnBonus = 0.4f;
    [SerializeField, Min(1f)] private float lastStandSpawnRampSeconds = 50f;
    internal float LastStandSeconds => Mathf.Max(0f, ElapsedSeconds - lastStandStarted);
    private float lastStandPower = 1f, lastStandSpeed = 1f;
    private int lastStandSecond;

    private void ApplyLastStandScaling()
    {
        float elapsed = LastStandSeconds;
        int second = Mathf.FloorToInt(elapsed);
        if (second != lastStandSecond)
        {
            lastStandSecond = second;
            float doublings = second / Mathf.Max(1f, lastStandDoublingSeconds);
            float power = Mathf.Pow(2f, Mathf.Min(doublings, 24f));
            float speed = 1f + doublings * lastStandSpeedPerDoubling;
            // Existing enemies need only the increase since their last update.
            foreach (var enemy in activeEnemies)
                if (enemy != null && !enemy.IsDead)
                    enemy.IncreaseLastStandStrength(power / lastStandPower, speed / lastStandSpeed);
            lastStandPower = power;
            lastStandSpeed = speed;
        }
        EnemyHealthMultiplier *= lastStandPower;
        EnemyDamageMultiplier *= lastStandPower;
        EnemySpeedMultiplier *= lastStandSpeed;
        float ramp = Mathf.Clamp01(elapsed / Mathf.Max(1f, lastStandSpawnRampSeconds));
        float spawnRate = (2f + elapsed * lastStandSpawnGrowth) * (1f + ramp * lastStandSpawnBonus);
        SpawnRateMultiplier *= Mathf.Min(14f, spawnRate);
    }

    private RunBoss activeBoss;
    private bool bossAttempted, bossFinished;
    private BossHealthHud bossHud;
    private BossHealthHud summonedBossHud;

    private void TickFinalBoss(float dt)
    {
        if (!bossAttempted && enableFinalBoss && RemainingSeconds <= 0f) TryStartBoss();
        if (!IsRunning || !BossEncounterStarted || bossFinished) return;
        if (activeBoss == null || !activeBoss.isActiveAndEnabled)
        {
            Debug.LogWarning("Final boss disappeared before completing its encounter; restoring ordinary spawning without a victory event.", this);
            AbortFinalBoss(); BossEncounterStarted = false; ResetDirectedSpawning();
            return;
        }
        var boss = activeBoss;
        boss.ManagedTick(dt);
        if (!IsRunning || activeBoss != boss || boss == null) return;
        if (boss.IsDefeated) MarkBossLethal(boss);
        if (!IsRunning || activeBoss != boss || boss == null) return;
        if (boss.IsFinished && boss.IsDefeated) FinishFinalBoss(boss);
    }
    private static bool IsUsableBoss(RunBoss prefab) =>
        prefab != null && prefab.enabled && prefab.gameObject.activeSelf;

    internal bool CanSummonBoss => IsRunning && !BossEncounterStarted && summonedBoss == null &&
        terrainGenerator != null && terrainGenerator.terrain != null &&
        bossPool != null && Array.Exists(bossPool, IsUsableBoss);

    internal RunBoss SummonBoss(PlayerHealth target, float healthMultiplier)
    {
        if (!CanSummonBoss || target == null || target.CurrentHealth <= 0f) return null;
        summonedBoss = CreateBoss(target, healthMultiplier);
        if (summonedBoss != null) summonedBossHud = CreateBossHud(summonedBoss);
        return summonedBoss;
    }

    internal void ReleaseSummonedBoss(RunBoss boss)
    {
        if (summonedBoss != boss) return;
        if (summonedBossHud != null) summonedBossHud.Dispose();
        summonedBossHud = null;
        summonedBoss = null;
        if (boss == null) return;
        boss.Abort();
        Destroy(boss.gameObject);
    }

    private bool TryStartBoss(Type forced = null)
    {
        if (!IsRunning || bossAttempted || BossEncounterStarted || !enableFinalBoss) return false;
        bossAttempted = true;
        PlayerHealth health = player != null ? player.GetComponentInParent<PlayerHealth>() : null;
        if (health == null && player != null) health = player.GetComponentInChildren<PlayerHealth>();
        if (health == null || health.CurrentHealth <= 0f || terrainGenerator == null || terrainGenerator.terrain == null)
        { Debug.LogWarning("Final boss: missing living player or generated Terrain. Continuing the original run.",this); return false; }
        activeBoss = CreateBoss(health, 1f, forced);
        if (activeBoss == null)
        {
            Debug.LogWarning(forced == null ? "Final boss pool has no usable prefabs." :
                "Could not start " + forced.Name + ". Check the boss pool and active summons.", this);
            return false;
        }
        BossEncounterStarted = true;
        ChallengeBonus = 0;
        bossFinished = HasDefeatedBoss = false;
        ResetDirectedSpawning();
        fountainPending = false;
        startupTarotPending = false;
        bossHud = CreateBossHud(activeBoss);
        if (summonedBossHud != null && bossHud != null)
            ((RectTransform)summonedBossHud.transform).anchoredPosition =
                bossHudOffset + Vector2.down * (((RectTransform)bossHud.transform).rect.height + 10f);
        Debug.Log("Final boss encounter: " + activeBoss.DisplayName,this);
        return true;
    }

    private BossHealthHud CreateBossHud(RunBoss boss)
    {
        Canvas canvas = bossHudCanvas != null ? bossHudCanvas : runTimerText != null ? runTimerText.GetComponentInParent<Canvas>() : null;
        try { return BossHealthHud.Create(boss, canvas, bossHudOffset, bossHudSize); }
        catch (Exception ex) { Debug.LogException(ex, this); return null; }
    }

    internal Func<Vector3, float, bool> ReserveDesertTrack(TerrainGenerator generator)
    {
        if (bossPool != null)
            foreach (var prefab in bossPool)
                if (prefab is LocoBoss && IsUsableBoss(prefab) && prefab.TryGetComponent(out LocoTrack track))
                    return track.ReserveRoute(generator);
        return null;
    }

    private RunBoss CreateBoss(PlayerHealth health, float healthMultiplier, Type forced = null)
    {
        // Snapshot difficulty at spawn, independent of the horde's time ramp and Last Stand.
        float difficulty = RunChallenge.Active == ChallengeId.Long
            ? RunLoadout.MaxPercent * .01f : PlayerDifficulty;
        var candidates = new List<RunBoss>();
        if (bossPool != null) foreach (var prefab in bossPool)
            if (IsUsableBoss(prefab) && !candidates.Contains(prefab) &&
                (forced == null || forced.IsInstanceOfType(prefab)) &&
                !(prefab is LocoBoss && summonedBoss is LocoBoss) &&
                !(prefab is WormBoss && summonedBoss is WormBoss)) candidates.Add(prefab);
        while (candidates.Count > 0)
        {
            int index = Random.Range(0,candidates.Count);
            RunBoss prefab = candidates[index]; candidates.RemoveAt(index);
            RunBoss instance = null;
            try
            {
                instance = Instantiate(prefab,health.transform.position + Vector3.up*35f,Quaternion.identity);
                if (!instance.TryInitialize(this, health, healthMultiplier * difficulty, difficulty)) { instance.Abort(); Destroy(instance.gameObject); continue; }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex,this);
                if (instance != null) { instance.Abort(); Destroy(instance.gameObject); }
                continue;
            }
            return instance;
        }
        return null;
    }
    // Mark lethal damage immediately; the presentation-complete hook is separate.
    internal void MarkBossLethal(RunBoss boss)
    {
        if (boss == summonedBoss)
        {
            RecordTarotLethalKill();
            return;
        }
        if (activeBoss != boss || HasDefeatedBoss) return;
        HasDefeatedBoss = true;
        RecordTarotLethalKill();
        ChallengeBonus = RunChallenge.CreditVictory();
        try { BossKilled?.Invoke(boss); }
        catch (Exception ex) { Debug.LogException(ex,this); }
    }
    private void FinishFinalBoss(RunBoss boss)
    {
        if (bossFinished) return;
        bossFinished = HasDefeatedBoss = true;
        activeBoss = null;
        lastStandStarted = ElapsedSeconds;
        lastStandSecond = 0;
        lastStandPower = lastStandSpeed = 1f;
        ClearXPCrystals();
        ResetDirectedSpawning();
        if (bossHud != null) bossHud.BeginLastStand(this);
        try { BossDefeated?.Invoke(boss); }
        catch (Exception ex) { Debug.LogException(ex,this); }
        try { onBossDefeated?.Invoke(); }
        catch (Exception ex) { Debug.LogException(ex,this); }
        if (boss != null) { boss.Abort(); Destroy(boss.gameObject); }
    }
    private void AbortFinalBoss()
    {
        var boss = activeBoss; activeBoss = null;
        if (bossHud != null) { bossHud.Dispose(); bossHud = null; }
        if (boss != null) { boss.Abort(); Destroy(boss.gameObject); }
    }
    [ContextMenu("Debug/Spawn Final Boss Now (Play Mode)")]
    private void DebugSpawnFinalBoss() => DebugStartBoss(null);
    [ContextMenu("Debug/Force HELO (Play Mode)")]
    private void DebugHelo() => DebugStartBoss(typeof(HeloBoss));
    [ContextMenu("Debug/Force LOCO (Play Mode)")]
    private void DebugLoco() => DebugStartBoss(typeof(LocoBoss));
    [ContextMenu("Debug/Force WORM (Play Mode)")]
    private void DebugWorm() => DebugStartBoss(typeof(WormBoss));

    public void DebugStartBoss(Type forced)
    {
        if (!Application.isPlaying || !IsRunning || BossEncounterStarted || Time.timeScale <= 0f) return;
        bool previous = bossAttempted;
        bossAttempted = false;
        if (TryStartBoss(forced)) { ElapsedSeconds = Mathf.Max(ElapsedSeconds,runDuration); CalculateThreat(); RefreshHUD(); }
        else bossAttempted = previous;
    }
}
