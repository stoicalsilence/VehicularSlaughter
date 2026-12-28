using System.Collections.Generic;
using UnityEngine;

public sealed partial class HordeManager
{
    [Header("Drone Station POIs")]
    [SerializeField] private bool enableDroneStations = true;
    [SerializeField] private DroneStation droneStationPrefab;
    [SerializeField, Min(0f)] private float droneStationFirstSpawn = 60f;
    [SerializeField, Min(.1f)] private float droneStationSpawnInterval = 90f;
    [SerializeField, Min(1)] private int droneStationsPerSpawn = 1;
    [SerializeField, Min(0)] private int droneStationMaxActive = 2;
    [SerializeField, Min(0f)] private float droneStationMinDistance = 35f;
    [SerializeField, Min(0f)] private float droneStationMaxDistance = 85f;
    [SerializeField, Min(1f)] private float droneStationLifetime = 150f;
    [SerializeField, Min(.1f)] private float droneStationRetryInterval = 5f;
    [SerializeField, Min(0)] private int maxFriendlyDrones = 3;
    [Tooltip("Optional stats override. Otherwise uses the inventory's current car stats or the persistent car turret.")]
    [SerializeField] private CarStats buddyCarStatsOverride;
    [Tooltip("One deployment cue per group from RC Helicopter or Fragile Ornament.")]
    [SerializeField, Range(0, 1)] private float itemBuddyVolume = .8f;

    [Header("Fragile Ornament")]
    [SerializeField, Min(1f)] private float ornamentBuddySeconds = 30f;
    [Tooltip("Defaults to the BuddyBot assigned on the Drone Station prefab.")]
    [SerializeField] private BuddyBot ornamentBuddyPrefab;

    private readonly List<DroneStation> droneStations = new List<DroneStation>(4);
    private readonly List<BuddyBot> buddyBots = new List<BuddyBot>(4);
    private float nextDroneStationSpawn;
    public int ActiveDroneStationCount => droneStations.Count;
    internal bool CapturingBuddy => droneStations.Exists(station => station != null && station.IsCapturing);
    public int ActiveBuddyCount => buddyBots.Count;
    internal IReadOnlyList<HordeEnemy> BuddyEnemies => activeEnemies;
    internal CarStats BuddyStats => buddyCarStatsOverride != null ? buddyCarStatsOverride :
        playerInventory != null && playerInventory.CurrentCarStats != null ? playerInventory.CurrentCarStats :
        empTargetCar != null && empTargetCar.VehicleTurret != null ? empTargetCar.VehicleTurret.carStats : null;
    internal bool CanDeployBuddy => IsRunning && maxFriendlyDrones > 0 && BuddyStats != null &&
        StationBuddyCount < maxFriendlyDrones;

    private int StationBuddyCount
    {
        get
        {
            int count = 0;
            foreach (BuddyBot bot in buddyBots)
                if (bot != null && bot.IsOperational && !bot.IsTemporary) count++;
            return count;
        }
    }

    private void ResetDroneStationSchedule()
    {
        ClearDroneStations();
        nextDroneStationSpawn = Mathf.Max(0f, droneStationFirstSpawn);
    }

    private void TickDroneStations(float dt)
    {
        for (int i = buddyBots.Count - 1; i >= 0; i--)
            if (buddyBots[i] == null || !buddyBots[i].IsOperational) buddyBots.RemoveAt(i);
        for (int i = droneStations.Count - 1; i >= 0; i--)
        {
            DroneStation station = droneStations[i];
            if (station == null) { droneStations.RemoveAt(i); continue; }
            if (!station.ManagedTick(dt, ElapsedSeconds)) droneStations.RemoveAt(i);
            if (!IsRunning) return;
        }
        if (!enableDroneStations || BossEncounterStarted || RemainingSeconds <= 5f || ElapsedSeconds < nextDroneStationSpawn) return;
        int spawned = 0;
        for (int i = 0; i < Mathf.Clamp(droneStationsPerSpawn, 1, 16); i++)
        {
            if (!TrySpawnDroneStation()) break;
            spawned++;
        }
        nextDroneStationSpawn = ElapsedSeconds + Mathf.Max(.1f, spawned > 0 ? droneStationSpawnInterval : droneStationRetryInterval);
    }

    public bool TrySpawnDroneStation()
    {
        if (!IsRunning || !isActiveAndEnabled || !enableDroneStations || BossEncounterStarted || RemainingSeconds <= 5f ||
            player == null || terrainGenerator == null || droneStationPrefab == null || !droneStationPrefab.IsConfigured ||
            BuddyStats == null || maxFriendlyDrones <= 0) return false;
        droneStations.RemoveAll(s => s == null || !s.isActiveAndEnabled);
        if (droneStations.Count >= Mathf.Max(0, droneStationMaxActive)) return false;
        GameObject instance = terrainGenerator.SpawnRuntimePOI(droneStationPrefab.gameObject, player.position,
            droneStationMinDistance, droneStationMaxDistance, false);
        if (instance == null) return false;
        DroneStation station = instance.GetComponent<DroneStation>();
        if (station == null || !station.IsConfigured) { instance.SetActive(false); Destroy(instance); return false; }
        station.Initialize(this, terrainGenerator.terrain, ElapsedSeconds + Mathf.Max(1f, droneStationLifetime));
        droneStations.Add(station);
        return true;
    }

    internal bool TryDeployBuddy(BuddyBot prefab, Vector3 position, Quaternion rotation)
    {
        if (prefab == null || !prefab.IsConfigured || !CanDeployBuddy || player == null) return false;
        DeployBuddy(prefab, position, rotation, 0f);
        return true;
    }

    internal void DeployOrnamentBuddies(CarStats car, Vector3 centre)
    {
        if (!IsRunning || player == null || playerInventory == null || car == null ||
            playerInventory.CurrentCarStats != car) return;
        int stacks = playerInventory.GetStacksByName("Fragile Ornament");
        DeployTemporaryBuddies(centre, stacks, ornamentBuddySeconds, ornamentBuddyPrefab);
    }

    internal void DeployTemporaryBuddies(Vector3 centre, int stacks, float duration, BuddyBot prefab = null)
    {
        if (stacks <= 0 || !IsRunning || player == null || duration <= 0f) return;
        if (prefab == null && droneStationPrefab != null) prefab = droneStationPrefab.BuddyPrefab;
        if (prefab == null || !prefab.IsConfigured) return;

        for (int i = 0; i < stacks; i++)
        {
            Vector3 offset = Quaternion.Euler(0f, i * 360f / stacks, 0f) * Vector3.forward;
            DeployBuddy(prefab, centre + Vector3.up * 1.5f + offset, Quaternion.identity, duration);
        }
        if (droneStationPrefab && droneStationPrefab.DeploymentSound && itemBuddyVolume > 0)
            AudioManager.Play2D(droneStationPrefab.DeploymentSound, itemBuddyVolume, priority: 64);
    }

    private void DeployBuddy(BuddyBot prefab, Vector3 position, Quaternion rotation, float duration)
    {
        int slot = 0;
        while (true)
        {
            bool used = false;
            foreach (BuddyBot bot in buddyBots) if (bot != null && bot.FormationSlot == slot) { used = true; break; }
            if (!used) break;
            slot++;
        }
        BuddyBot buddy = Instantiate(prefab, position, rotation, transform);
        buddy.Initialize(this, terrainGenerator != null ? terrainGenerator.terrain : null, slot, duration);
        buddyBots.Add(buddy);
    }

    private void ClearDroneStations()
    {
        foreach (DroneStation station in droneStations) if (station != null) station.Retire();
        foreach (BuddyBot buddy in buddyBots) if (buddy != null) buddy.Retire();
        droneStations.Clear();
        buddyBots.Clear();
    }

    [ContextMenu("Debug/Spawn Drone Station Now (Play Mode)")]
    private void DebugSpawnDroneStation()
    {
        if (Application.isPlaying && !TrySpawnDroneStation())
            Debug.LogWarning("Drone Station: check prefab, car stats, run state, terrain clearance and active cap.", this);
    }
}
