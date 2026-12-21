using System.Collections.Generic;
using UnityEngine;

public sealed partial class PlayerInventory
{
    [Header("Ultraboots and Dove")]
    [SerializeField, Min(.1f)] private float minimumStompHeight = 1f;
    [SerializeField, Min(0)] private float stompDamagePerMetre = 10f;
    [SerializeField, Min(1)] private float maxStompRadius = 12f;
    [SerializeField, Min(0)] private float doveBonus = .5f;
    private int boots, doves;
    private Q3Movement.Q3PlayerController movement;

    private float DoveMultiplier(int stacks) => 1f + doveBonus * stacks;
    internal float ActiveGunMultiplier => movement != null && movement.IsAirborne
        ? DoveMultiplier(doves) : ActiveChairMultiplier;

    internal void OnBootLanding(Vector3 feet, float drop)
    {
        if (boots == 0 || drop < minimumStompHeight || itemHealth == null || !itemHealth.AliveOnFoot) return;
        // Keep ordinary hops useful, but grow the area more slowly than the damage.
        float radius = Mathf.Min(maxStompRadius, Mathf.Max(4f, 2.45f * Mathf.Sqrt(drop)));
        float damage = stompDamagePerMetre * drop * boots;
        var gun = GetComponent<PlayerGun>();
        ThunderRoundShockwave.Play(feet + Vector3.up * .1f, Vector3.up, radius,
            gun != null ? gun.ShockwaveMaterial : null);
        ExplosionUtility.DamageEnemies(feet, radius, damage, playerStats.gunKnockbackForce, source: this);
    }

    [Header("RC Helicopter")]
    [SerializeField, Min(1)] private int helicopterKillInterval = 150;
    [SerializeField, Min(1f)] private float helicopterDuration = 20f;
    private int helicopterStacks, helicopterKills;

    [Header("Close quarters")]
    [SerializeField, Min(0f)] private float bonklerCritPoints = 25f;
    [SerializeField, Min(.1f)] private float maceInterval = 2f;
    [SerializeField, Min(0f)] private float maceRadius = 5f;
    private int bonklerStacks;
    private bool hasMace;
    private float maceElapsed;
    private readonly List<(HordeEnemy enemy, uint generation)> maceTargets =
        new List<(HordeEnemy, uint)>();

    [Header("Bowling Ball")]
    [SerializeField, Range(1, 8)] private int bowlingTransfers = 3;
    internal int BowlingTransfers { get; private set; }
    internal int NapalmStacks { get; private set; }

    private void RefreshCombatItems()
    {
        if (movement == null) movement = GetComponent<Q3Movement.Q3PlayerController>();
        boots = GetStacksByName("Ultraboots");
        doves = GetStacksByName("Dove");
        helicopterStacks = GetStacksByName("RC Helicopter");
        // The bat and mace can be renamed independently of their effects.
        bonklerStacks = ownedItems.Find(item => item.definition.unlockId == "34cabb6e52f94572901f747348665310")?.stackCount ?? 0;
        hasMace = ownedItems.Exists(item => item.definition.unlockId == "9172ccb18f034d8a8e7c7b9d23bb8a4c");
        BowlingTransfers = HasItemByName("Bowling Ball") ? bowlingTransfers : 0;
        NapalmStacks = GetStacksByName("Napalm");
    }

    private void CountHelicopterKill()
    {
        if (helicopterStacks == 0 || ++helicopterKills < helicopterKillInterval) return;
        helicopterKills = 0;
        var manager = HordeManager.Instance;
        if (manager != null)
            manager.DeployTemporaryBuddies(transform.position, helicopterStacks, helicopterDuration);
    }

    private bool InKnifeRange(Component target)
    {
        if (itemHealth == null || !itemHealth.AliveOnFoot || target == null) return false;
        bool valid = (target is HordeEnemy enemy && !enemy.IsDead) ||
                     (target is DestructibleEnemyStructure structure && structure.IsTargetable);
        return valid && (target.transform.position - transform.position).sqrMagnitude < knifeRange * knifeRange;
    }

    internal float BonklerCrit(Component target) =>
        bonklerStacks > 0 && InKnifeRange(target) ? bonklerStacks * bonklerCritPoints : 0f;

    private void TickMace()
    {
        if (!hasMace || Time.deltaTime <= 0f) return;
        var manager = HordeManager.Instance;
        if (itemHealth == null || !itemHealth.AliveOnFoot || manager == null || !manager.IsRunning)
        {
            maceElapsed = 0f;
            return;
        }
        maceElapsed += Time.deltaTime;
        if (maceElapsed < maceInterval) return;
        maceElapsed %= maceInterval;
        float damage = itemHealth.thornsDamage;
        if (damage <= 0f) return;

        // Kills can mutate the active list and recycle enemies during the pulse.
        var enemies = manager.ActiveEnemies;
        Vector3 centre = transform.position;
        for (int i = 0; i < enemies.Count; i++)
        {
            var enemy = enemies[i];
            if (enemy != null && !enemy.IsDead &&
                (enemy.transform.position - centre).sqrMagnitude <= maceRadius * maceRadius)
                maceTargets.Add((enemy, enemy.SpawnGeneration));
        }
        foreach (var hit in maceTargets)
            if (hit.enemy != null && hit.enemy.isActiveAndEnabled && hit.enemy.SpawnGeneration == hit.generation)
                hit.enemy.ReceiveThornsDamage(damage);
        maceTargets.Clear();
    }
}
