using System.Collections.Generic;
using UnityEngine;

public sealed partial class HordeManager
{
    [Header("XP Crystal POIs")]
    [SerializeField] private bool enableXPCrystals = true;
    [SerializeField] private XPCrystal xpCrystalPrefab;
    [SerializeField, Min(0f)] private float xpCrystalFirstSpawn = 30f;
    [SerializeField, Min(.1f)] private float xpCrystalSpawnInterval = 40f;
    [SerializeField, Min(1)] private int xpCrystalsPerSpawn = 1;
    [SerializeField, Min(0)] private int xpCrystalMaxActive = 3;
    [SerializeField, Min(0f)] private float xpCrystalMinDistance = 35f;
    [SerializeField, Min(0f)] private float xpCrystalMaxDistance = 80f;
    [SerializeField, Min(1f)] private float xpCrystalLifetime = 90f;
    [SerializeField, Min(.1f)] private float xpCrystalRetryInterval = 5f;
    private readonly List<XPCrystal> xpCrystals = new List<XPCrystal>(4);
    private float nextXPCrystalSpawn;
    public int ActiveXPCrystalCount => xpCrystals.Count;

    private void ResetXPCrystalSchedule()
    {
        ClearXPCrystals();
        nextXPCrystalSpawn = Mathf.Max(0f, xpCrystalFirstSpawn);
    }

    private void TickXPCrystals()
    {
        for (int i = xpCrystals.Count - 1; i >= 0; i--)
        {
            XPCrystal crystal = xpCrystals[i];
            if (crystal == null || !crystal.IsAlive) { xpCrystals.RemoveAt(i); continue; }
            if (ElapsedSeconds >= crystal.ExpiresAt)
            {
                crystal.Retire();
                xpCrystals.RemoveAt(i);
            }
        }
        if (!enableXPCrystals || BossEncounterStarted || RemainingSeconds <= 5f || ElapsedSeconds < nextXPCrystalSpawn) return;
        int spawned = 0;
        for (int i = 0; i < Mathf.Clamp(xpCrystalsPerSpawn, 1, 32); i++)
        {
            if (xpCrystals.Count >= Mathf.Max(0, xpCrystalMaxActive) || !TrySpawnXPCrystal()) break;
            spawned++;
        }
        nextXPCrystalSpawn = ElapsedSeconds + Mathf.Max(.1f, spawned > 0 ? xpCrystalSpawnInterval : xpCrystalRetryInterval);
    }

    public bool TrySpawnXPCrystal()
    {
        if (!IsRunning || !isActiveAndEnabled || !enableXPCrystals || BossEncounterStarted || RemainingSeconds <= 5f ||
            xpCrystalPrefab == null || terrainGenerator == null || player == null || xpBlobPool == null || !xpBlobPool.IsReady) return false;
        xpCrystals.RemoveAll(c => c == null || !c.IsAlive);
        if (xpCrystals.Count >= Mathf.Max(0, xpCrystalMaxActive)) return false;
        PlayerLevelSystem levels = playerLevelSystem != null ? playerLevelSystem : player.GetComponentInParent<PlayerLevelSystem>();
        if (levels == null) levels = player.GetComponentInChildren<PlayerLevelSystem>(true);
        if (levels == null) return false;
        GameObject instance = terrainGenerator.SpawnRuntimePOI(xpCrystalPrefab.gameObject, player.position,
            xpCrystalMinDistance, xpCrystalMaxDistance, false);
        if (instance == null) return false;
        XPCrystal crystal = instance.GetComponent<XPCrystal>();
        if (crystal == null) { instance.SetActive(false); Destroy(instance); return false; }
        crystal.Initialize(xpBlobPool, levels, terrainGenerator.terrain, ElapsedSeconds + Mathf.Max(1f, xpCrystalLifetime));
        xpCrystals.Add(crystal);
        return true;
    }

    private void ClearXPCrystals()
    {
        foreach (XPCrystal crystal in xpCrystals) if (crystal != null) crystal.Retire();
        xpCrystals.Clear();
    }

    [ContextMenu("Debug/Spawn XP Crystal Now (Play Mode)")]
    private void DebugSpawnXPCrystal()
    {
        if (Application.isPlaying && !TrySpawnXPCrystal())
            Debug.LogWarning("XP Crystal: spawn failed (check prefab, XP pool, level system, run state, terrain clearance or active cap).", this);
    }
}
