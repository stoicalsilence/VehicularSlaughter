using System.Collections.Generic;
using UnityEngine;

public sealed partial class PlayerInventory
{
    [Header("Ultraboots and Dove")]
    [SerializeField, Min(.1f)] private float minimumStompHeight = 1f;
    [SerializeField, Min(0)] private float stompDamagePerMetre = 9f;
    [SerializeField] private AudioClip stompImpact, stompRush;
    [SerializeField, Range(0, 1)] private float stompVolume = .34f;
    [Tooltip("Additive fractions of the base shockwave per extra pair of Ultraboots.")]
    [SerializeField, Min(0)] private float stompRadiusPerExtraStack = .3f;
    [SerializeField, Min(0)] private float stompDamagePerExtraStack = .4f;
    [SerializeField, Min(0)] private float stompKnockbackPerExtraStack = .25f;
    [SerializeField, Min(0)] private float doveBonus = .5f;
    [SerializeField, Min(0)] private float doveCarAirtime = .15f;
    private int boots, doves;
    private Q3Movement.Q3PlayerController movement;
    private KineticBattery battery;

    internal void OnFootMove(CharacterController controller, Transform view, float dt)
    {
        if (battery != null && battery.Stacks > 0 && itemHealth != null && itemHealth.AliveOnFoot)
            battery.OnFootMove(controller, view, dt);
    }

    private float DoveMultiplier(int stacks) => 1f + doveBonus * stacks;
    internal float DoveTurretMultiplier(CarController car)
    {
        return doves > 0 && car != null && car.IsAirborneFor(doveCarAirtime) ? DoveMultiplier(doves) : 1f;
    }
    internal float ActiveGunMultiplier =>
        (movement != null && movement.IsAirborne ? DoveMultiplier(doves) : 1f);

    internal void OnBootLanding(Vector3 feet, float drop, Vector3 velocity)
    {
        if (boots == 0 || drop < minimumStompHeight || itemHealth == null || !itemHealth.AliveOnFoot) return;
        int extraStacks = boots - 1;
        // Impact speed grows with the square root of the fall distance.
        float impact = Mathf.Sqrt(drop);
        float radius = Mathf.Max(4f, 2.45f * impact) * (1f + stompRadiusPerExtraStack * extraStacks);
        float damage = stompDamagePerMetre * drop * (1f + stompDamagePerExtraStack * extraStacks);
        float knockback = playerStats.gunKnockbackForce * impact * (1f + stompKnockbackPerExtraStack * extraStacks);
        ItemImpactFX.Stomp(feet, radius, velocity);
        float weight = Mathf.InverseLerp(minimumStompHeight, 8f, drop);
        float volume = stompVolume * Mathf.Lerp(.55f, 1f, weight);
        if (stompImpact != null)
            AudioManager.Play3D(stompImpact, feet, volume, Mathf.Lerp(1.2f, .94f, weight), 3f, 18f);
        if (stompRush != null)
            AudioManager.Play3D(stompRush, feet, volume * .72f, Mathf.Lerp(1.08f, .85f, weight), 3f, 18f);
        ExplosionUtility.DamageEnemies(feet, radius, damage, knockback, source: this);
    }

    [Header("RC Helicopter")]
    [SerializeField, Min(1)] private int helicopterKillInterval = 150;
    [SerializeField, Min(1f)] private float helicopterBuddySeconds = 30f;
    private int helicopterStacks, helicopterKills;

    [Header("Close quarters")]
    [SerializeField, Min(0f)] private float bonklerCritPoints = 25f;
    [SerializeField, Min(.1f)] private float maceInterval = 2f;
    [SerializeField, Min(.01f)] private float maceRepeatDelay = .15f;
    [SerializeField, Min(0f)] private float maceRadius = 5f;
    [SerializeField, Min(0f)] private float maceRadiusPerExtraStack = 1.5f;
    [SerializeField] private AudioClip maceImpact;
    [SerializeField, Range(0, 1)] private float maceVolume = .11f;
    private readonly List<Vector3> maceHits = new List<Vector3>();
    private int bonklerStacks;
    private int maceStacks;
    private int maceRepeats;
    private float maceElapsed, nextMaceRepeat;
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
        int cells = ownedItems.Find(item => item.definition.unlockId == InventoryItemPool.KineticBatteryId)?.stackCount ?? 0;
        if (cells > 0 && battery == null)
        {
            var prefab = Resources.Load<GameObject>("KineticDischarge");
            if (prefab != null) battery = Instantiate(prefab, transform, false).GetComponent<KineticBattery>();
            if (battery == null) Debug.LogError("KineticDischarge prefab is missing its KineticBattery.", this);
        }
        if (battery != null) battery.Stacks = cells;
        // The bat and mace can be renamed independently of their effects.
        bonklerStacks = ownedItems.Find(item => item.definition.unlockId == "34cabb6e52f94572901f747348665310")?.stackCount ?? 0;
        maceStacks = ownedItems.Find(item => item.definition.unlockId == InventoryItemPool.MaceId)?.stackCount ?? 0;
        BowlingTransfers = HasItemByName("Bowling Ball") ? bowlingTransfers : 0;
        NapalmStacks = GetStacksByName("Napalm");
    }

    private void CountHelicopterKill()
    {
        if (helicopterStacks == 0 || ++helicopterKills < helicopterKillInterval) return;
        helicopterKills = 0;
        var manager = HordeManager.Instance;
        if (manager != null)
            manager.DeployTemporaryBuddies(transform.position, helicopterStacks, helicopterBuddySeconds);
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
        if (Time.deltaTime <= 0f) return;
        var manager = HordeManager.Instance;
        if (maceStacks == 0 || itemHealth == null || !itemHealth.AliveOnFoot || manager == null || !manager.IsRunning)
        {
            maceElapsed = 0f;
            maceRepeats = 0;
            return;
        }
        maceElapsed += Time.deltaTime;
        if (maceElapsed >= maceInterval)
        {
            maceElapsed %= maceInterval;
            maceRepeats = maceStacks - 1;
            nextMaceRepeat = maceRepeatDelay;
            PulseMace(manager);
        }
        while (maceRepeats > 0 && maceElapsed >= nextMaceRepeat)
        {
            maceRepeats--;
            nextMaceRepeat += maceRepeatDelay;
            PulseMace(manager);
        }
    }

    private void PulseMace(HordeManager manager)
    {
        float damage = itemHealth.thornsDamage;
        if (damage <= 0f) return;

        float radius = maceRadius + (maceStacks - 1) * maceRadiusPerExtraStack;
        float radiusSquared = radius * radius;
        // Kills can mutate the active list and recycle enemies during the pulse.
        var enemies = manager.ActiveEnemies;
        Vector3 centre = transform.position;
        for (int i = 0; i < enemies.Count; i++)
        {
            var enemy = enemies[i];
            if (enemy != null && !enemy.IsDead &&
                (enemy.transform.position - centre).sqrMagnitude <= radiusSquared)
                maceTargets.Add((enemy, enemy.SpawnGeneration));
        }
        var controller = GetComponent<CharacterController>();
        Vector3 feet = controller != null && controller.enabled
            ? controller.bounds.center - Vector3.up * controller.bounds.extents.y : centre;
        foreach (var hit in maceTargets)
        {
            if (hit.enemy == null || !hit.enemy.isActiveAndEnabled || hit.enemy.IsDead ||
                hit.enemy.SpawnGeneration != hit.generation) continue;
            // Record the floor before a lethal hit returns this enemy to its pool.
            maceHits.Add(ItemImpactFX.SpikeBase(hit.enemy) - feet);
            hit.enemy.ReceiveThornsDamage(damage);
        }
        ItemImpactFX.Bonk(feet, radius, maceHits);
        if (maceHits.Count > 0 && maceImpact != null)
            AudioManager.Play3D(maceImpact, feet, maceVolume, 1.12f, 3f, 14f);
        maceHits.Clear();
        maceTargets.Clear();
    }
}
