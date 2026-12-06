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
    [SerializeField] private Vector2 bossHudSize = new Vector2(440f,46f);
    [Tooltip("Future victory screen hook, invoked once after the boss destruction animation. No listener is required.")]
    [SerializeField] private UnityEvent onBossDefeated = new UnityEvent();
    // Immediate kill registration, and a separate presentation-complete hook.
    public event Action<RunBoss> BossKilled;
    public event Action<RunBoss> BossDefeated;
    public bool BossEncounterStarted { get; private set; }
    public bool IsBossFightActive => activeBoss != null && !bossFinished;
    public bool HasDefeatedBoss { get; private set; }
    public RunBoss ActiveBoss => activeBoss;
    private RunBoss activeBoss;
    private bool bossAttempted, bossFinished;
    private BossHealthHud bossHud;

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
    private bool TryStartBoss()
    {
        if (!IsRunning || bossAttempted || BossEncounterStarted || !enableFinalBoss) return false;
        bossAttempted = true;
        PlayerHealth health = player != null ? player.GetComponentInParent<PlayerHealth>() : null;
        if (health == null && player != null) health = player.GetComponentInChildren<PlayerHealth>();
        if (health == null || health.CurrentHealth <= 0f || terrainGenerator == null || terrainGenerator.terrain == null)
        { Debug.LogWarning("Final boss: missing living player or generated Terrain. Continuing the original run.",this); return false; }
        var candidates = new List<RunBoss>();
        if (bossPool != null) foreach (var prefab in bossPool)
            if (prefab != null && prefab.enabled && prefab.gameObject.activeSelf && !candidates.Contains(prefab)) candidates.Add(prefab);
        while (candidates.Count > 0)
        {
            int index = Random.Range(0,candidates.Count);
            RunBoss prefab = candidates[index]; candidates.RemoveAt(index);
            RunBoss instance = null;
            try
            {
                instance = Instantiate(prefab,health.transform.position + Vector3.up*35f,Quaternion.identity);
                if (!instance.TryInitialize(this,health)) { instance.Abort(); Destroy(instance.gameObject); continue; }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex,this);
                if (instance != null) { instance.Abort(); Destroy(instance.gameObject); }
                continue;
            }
            activeBoss = instance;
            BossEncounterStarted = true; bossFinished = HasDefeatedBoss = false;
            ResetDirectedSpawning(); // no pending groups or reinforcement credit
            fountainPending = false; startupTarotPending = false;
            Canvas canvas = bossHudCanvas != null ? bossHudCanvas : runTimerText != null ? runTimerText.GetComponentInParent<Canvas>() : null;
            try { bossHud = BossHealthHud.Create(instance,canvas,bossHudOffset,bossHudSize); }
            catch (Exception ex) { Debug.LogException(ex,this); } // a HUD error cannot cancel combat
            Debug.Log("Final boss encounter: " + instance.DisplayName,this);
            return true;
        }
        Debug.LogWarning("Final boss pool has no usable prefabs. Assign the generated HELO prefab; continuing the original run.",this);
        return false;
    }
    // Mark lethal damage immediately; the presentation-complete hook is separate.
    internal void MarkBossLethal(RunBoss boss)
    {
        if (activeBoss != boss || HasDefeatedBoss) return;
        HasDefeatedBoss = true;
        try { BossKilled?.Invoke(boss); }
        catch (Exception ex) { Debug.LogException(ex,this); }
    }
    private void FinishFinalBoss(RunBoss boss)
    {
        if (bossFinished) return;
        bossFinished = HasDefeatedBoss = true;
        activeBoss = null;
        if (bossHud != null) { bossHud.Dispose(); bossHud = null; }
        // Intentional placeholder: no victory menu, time pause, scene load or automatic restart.
        // Keep ordinary reinforcements and future scheduled encounters suspended until a future run-end handler.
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
    private void DebugSpawnFinalBoss()
    {
        if (!Application.isPlaying || !IsRunning || BossEncounterStarted || Time.timeScale <= 0f) return;
        bossAttempted = false;
        if (TryStartBoss()) { ElapsedSeconds = Mathf.Max(ElapsedSeconds,runDuration); CalculateThreat(); RefreshHUD(); }
    }
}
