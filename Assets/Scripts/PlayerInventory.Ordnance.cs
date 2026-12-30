using UnityEngine;

public sealed partial class PlayerInventory
{
    [Header("Kitchen Timer")]
    [SerializeField, Min(1)] private int kitchenInterval = 25;
    [SerializeField, Min(0)] private float kitchenSeconds = 3f;
    private int timers, kitchenKills;
    private PlayerGrenades grenadeBelt;

    [Header("Shrapnel Grenades and Nesting Puteys")]
    [SerializeField, Min(1)] private int firstFragments = 8;
    [SerializeField, Min(1)] private int extraFragments = 4;
    [SerializeField, Min(0)] private float fragmentDamage = 8f;
    [SerializeField, Min(0)] private float fragmentThorns = .25f;
    [SerializeField] private Material shrapnelTracer;
    [SerializeField, Range(0, 1)] private float childDamage = .4f;
    private int nailStacks, dollStacks;

    internal int FragmentCount => nailStacks == 0 ? 0 : firstFragments + (nailStacks - 1) * extraFragments;
    internal float FragmentDamage => fragmentDamage + fragmentThorns * (itemHealth != null ? itemHealth.thornsDamage : 0f);
    internal Material FragmentTracer => shrapnelTracer;
    internal int ChildCount => dollStacks == 0 ? 0 : 1 + dollStacks;
    internal float ChildDamage => childDamage;

    [Header("Measuring Tape")]
    [SerializeField, Min(.1f)] private float tapeStep = 5f;
    [SerializeField, Min(0)] private float tapeBonusPerStep = .10f;
    private int tapes;
    internal float TapeMultiplier(float metres) =>
        1f + tapes * tapeBonusPerStep * Mathf.FloorToInt(metres / tapeStep);

    [Header("Weather Balloon")]
    [SerializeField, Min(1)] private float stormInterval = 10f;
    [SerializeField, Min(.1f)] private float strikeGap = .75f;
    [SerializeField, Min(0)] private float lightningDamage = 200f;
    [SerializeField, Min(0f)] private float lightningRange = 30f;
    [SerializeField] private AudioClip lightningSound;
    [SerializeField] private Material lightningCore, lightningArc;
    private int balloons, strikesLeft;
    private float stormElapsed, strikeWait;

    private void RefreshOrdnanceItems()
    {
        timers = GetStacksByName("Kitchen Timer");
        if (timers > 0 && grenadeBelt == null) grenadeBelt = GetComponentInChildren<PlayerGrenades>(true);
        nailStacks = GetStacksByName("Shrapnel Grenades");
        dollStacks = GetStacksByName("Nesting Puteys");
        tapes = GetStacksByName("Measuring Tape");
        balloons = GetStacksByName("Weather Balloon");
    }

    private void CountKitchenKill()
    {
        if (timers == 0 || ++kitchenKills < kitchenInterval) return;
        kitchenKills = 0;
        if (grenadeBelt != null) grenadeBelt.SkipRecharge(timers * kitchenSeconds);
    }

    private void TickWeatherBalloon()
    {
        if (balloons == 0 || Time.deltaTime <= 0f) return;
        var manager = HordeManager.Instance;
        if (manager == null || !manager.IsRunning)
        {
            stormElapsed = 0f;
            strikesLeft = 0;
            return;
        }

        stormElapsed += Time.deltaTime;
        if (stormElapsed >= stormInterval)
        {
            stormElapsed %= stormInterval;
            strikesLeft = balloons;
            strikeWait = 0f;
        }
        if (strikesLeft == 0 || (strikeWait -= Time.deltaTime) > 0f) return;

        // Reacquire on every bolt. Never retain a pooled enemy between strikes.
        Vector3 origin = itemCar && itemHealth && itemHealth.IsInsideCar(itemCar)
            ? itemCar.transform.position : transform.position;
        float rangeSquared = lightningRange * lightningRange;
        float highestHealth = 0f;
        HordeEnemy target = null;
        var enemies = manager.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            var enemy = enemies[i];
            if (enemy == null || enemy.IsDead || !enemy.isActiveAndEnabled) continue;
            if (enemy.CurrentHealth <= highestHealth ||
                (origin - enemy.transform.position).sqrMagnitude > rangeSquared) continue;
            highestHealth = enemy.CurrentHealth;
            target = enemy;
        }
        if (target == null)
        {
            strikeWait = .2f;
            return;
        }

        strikesLeft--;
        strikeWait = strikeGap;
        Vector3 point = target.transform.position;
        OrdnanceFX.Lightning(point, lightningCore, lightningArc);
        if (lightningSound != null)
            AudioManager.Play3D(lightningSound, point, .7f, Random.Range(.94f, 1.06f), 18f, Mathf.Max(80f, lightningRange * 2));
        target.TakeDamage(lightningDamage, 0);
    }
}
