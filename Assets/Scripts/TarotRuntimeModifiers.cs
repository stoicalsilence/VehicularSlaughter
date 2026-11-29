using System;
using System.Collections.Generic;
using UnityEngine;

public enum TarotCategory { Unspecified, Combat, Resources, Mobility, Objective, Progression, World }
public enum TarotLifetime { Instant, Timed, Permanent, Encounter, Recurring, Trial }
public enum TarotOutcome { Information, Success, Failure, Cancelled }

/// <summary>One manager-owned registry per run. Effect-owned leases never overwrite base configuration.</summary>
public sealed class TarotRuntimeModifiers
{
    private readonly Dictionary<long, float> eliteBonuses = new Dictionary<long, float>();
    private sealed class SpawnWeightEntry
    {
        public HordeEnemy prefab;
        public float bonus;
    }
    private readonly Dictionary<long, SpawnWeightEntry> spawnWeightLeases = new Dictionary<long, SpawnWeightEntry>();
    private readonly Dictionary<HordeEnemy, float> spawnWeightBonuses = new Dictionary<HordeEnemy, float>();
    private long nextId;

    public float GetSpawnWeightBonus(HordeEnemy prefab)
    {
        return prefab != null && spawnWeightBonuses.TryGetValue(prefab, out float value) ? value : 0f;
    }

    public IDisposable AddSpawnWeight(HordeEnemy prefab, float bonus)
    {
        if (prefab == null || float.IsNaN(bonus) || float.IsInfinity(bonus) || bonus <= 0f)
            throw new ArgumentException("A registered enemy prefab and positive finite spawn weight are required.");
        long id = ++nextId;
        spawnWeightLeases.Add(id, new SpawnWeightEntry { prefab = prefab, bonus = bonus });
        RecalculateSpawnWeights();
        return new Lease(this,id);
    }

    private void RecalculateSpawnWeights()
    {
        spawnWeightBonuses.Clear();
        foreach (var entry in spawnWeightLeases.Values)
        {
            if (entry.prefab == null) continue;
            spawnWeightBonuses[entry.prefab] = Mathf.Min(10000f, GetSpawnWeightBonus(entry.prefab) + entry.bonus);
        }
    }
    public float EliteChanceBonus { get; private set; }
    public IDisposable AddEliteChance(float bonus)
    {
        long id = ++nextId;
        eliteBonuses.Add(id, Mathf.Clamp01(bonus));
        Recalculate();
        return new Lease(this,id);
    }
    private void Recalculate()
    {
        float value = 0f;
        foreach (float bonus in eliteBonuses.Values) value += bonus;
        EliteChanceBonus = Mathf.Clamp01(value);
    }
    public void Clear()
    {
        eliteBonuses.Clear(); EliteChanceBonus = 0f;
        spawnWeightLeases.Clear(); spawnWeightBonuses.Clear();
    }
    private sealed class Lease : IDisposable
    {
        private TarotRuntimeModifiers owner;
        private readonly long id;
        public Lease(TarotRuntimeModifiers owner,long id) { this.owner=owner;this.id=id; }
        public void Dispose()
        {
            if (owner == null) return;
            if (owner.eliteBonuses.Remove(id)) owner.Recalculate();
            if (owner.spawnWeightLeases.Remove(id)) owner.RecalculateSpawnWeights();
            owner=null;
        }
    }
}

/// <summary>A read-only snapshot of the actual effect runtime. No independent HUD timers.</summary>
public readonly struct TarotStatus
{
    public readonly TarotLifetime Lifetime;
    public readonly string Detail;
    // Negative seconds = no deadline; negative progress = no progress bar.
    public readonly float Seconds, Progress;
    public readonly int Current, Target;
    public TarotStatus(TarotLifetime lifetime, string detail, float seconds=-1f,
        float progress=-1f, int current=-1, int target=-1)
    {
        Lifetime=lifetime;Detail=detail;Seconds=seconds;Progress=progress;Current=current;Target=target;
    }
}
public interface ITarotStatusProvider { TarotStatus Status { get; } }

public static class TarotGameplayUtility
{
    public static PlayerHealth FindHealth(TarotEffectContext context)
    {
        Transform player=context.Player;
        if(player==null)return null;
        var health=player.GetComponentInParent<PlayerHealth>();
        return health!=null?health:player.GetComponentInChildren<PlayerHealth>(true);
    }
    public static CarController FindVehicle(TarotEffectContext context,PlayerHealth health)
    {
        var interactor=health!=null?health.GetComponent<PlayerVehicleInteractor>():null;
        if(interactor!=null && interactor.IsInVehicle && interactor.currentCarController!=null)
            return interactor.currentCarController;
        return context.Horde!=null?context.Horde.TarotVehicle:null;
    }
    public static bool LivingPlayer(TarotEffectContext context)
    {
        var health=FindHealth(context);
        return health!=null && health.gameObject.activeInHierarchy && health.CurrentHealth>0f;
    }
    public static void Notice(TarotEffectContext context,string text,TarotOutcome outcome=TarotOutcome.Information)
    { if(context.Director!=null)context.Director.PublishNotice(context.Card,text,outcome); }
}
