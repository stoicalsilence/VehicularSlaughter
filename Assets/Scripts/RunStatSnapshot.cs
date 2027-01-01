using System.Collections.Generic;
using UnityEngine;

/// <summary>Combat values sampled at run start, on pause and on the fatal hit.</summary>
internal sealed class RunStatSnapshot
{
    internal sealed class Row
    {
        internal readonly string Label, Number, Unit;
        internal readonly float Value;
        internal readonly string ChangedFrom;
        internal readonly bool Improved;
        internal readonly bool Hidden;

        internal Row(string label, float value, string unit, Row starting, bool lowerIsBetter, bool hideAtZero)
        {
            Label = label;
            Value = value;
            Number = value.ToString("0.##");
            Unit = unit;
            if (starting != null && Number != starting.Number)
            {
                ChangedFrom = starting.Number;
                Improved = lowerIsBetter ? value < starting.Value : value > starting.Value;
            }
            Hidden = hideAtZero && value <= 0f && ChangedFrom == null;
        }
    }

    internal sealed class Group
    {
        internal readonly string Name;
        internal readonly List<Row> Rows = new List<Row>();
        private readonly Group starting;

        internal Group(string name, Group starting)
        {
            Name = name;
            this.starting = starting;
        }

        internal void Add(string label, float value, string unit = "", bool lowerIsBetter = false, bool hideAtZero = false)
        {
            var original = starting?.Rows.Find(row => row.Label == label);
            Rows.Add(new Row(label, value, unit, original, lowerIsBetter, hideAtZero));
        }
    }

    internal readonly List<Group> PlayerGroups = new List<Group>();
    internal readonly List<Group> CarGroups = new List<Group>();
    private readonly PlayerStats player;
    private readonly CarStats car;

    internal RunStatSnapshot(PlayerStats player, PlayerLevelSystem levels, CarStats car, RunStatSnapshot starting = null)
    {
        this.player = player;
        this.car = car;
        CapturePlayerStats(player, levels, starting != null && starting.player == player ? starting.PlayerGroups : null);
        CaptureCarStats(car, starting != null && starting.car == car ? starting.CarGroups : null);
    }

    private static Group AddGroup(string name, List<Group> groups, List<Group> starting)
    {
        var group = new Group(name, starting?.Find(g => g.Name == name));
        groups.Add(group);
        return group;
    }

    private void CapturePlayerStats(PlayerStats stats, PlayerLevelSystem levels, List<Group> starting)
    {
        if (stats == null) return;
        var core = AddGroup("PLAYER", PlayerGroups, starting);
        core.Add("Maximum health", stats.MaxHealth, " HP");
        core.Add("Health regeneration", RunChallenge.NoRegen ? 0f : stats.hpRegeneration, " HP/s");
        core.Add("XP multiplier", levels != null ? levels.XPGainMultiplier : stats.xpGain, "×");
        core.Add("Luck", stats.itemLuck);
        core.Add("Movement speed", stats.groundMoveSpeed, " m/s");
        core.Add("Thorns damage", stats.thornsDamage);

        if (!RunChallenge.Armless)
        {
            var gun = AddGroup("WEAPON", PlayerGroups, starting);
            var inventory = stats.GetComponent<PlayerInventory>();
            gun.Add("Damage per pellet", stats.gunDamagePerPellet + (inventory != null ? inventory.GunSodaDamage : 0f));
            gun.Add("Pellets per shot", stats.gunPelletsPerShot);
            gun.Add("Knockback", stats.gunKnockbackForce);
            gun.Add("Fire rate", stats.gunFireRate, " shots/s");
            gun.Add("Critical chance", stats.gunCriticalChance, "%");
            gun.Add("Critical damage", stats.gunCriticalDamageMultiplier, "×");
            gun.Add("Magazine", stats.gunMagazineSize, " rounds");
            gun.Add("Reload time", stats.gunReloadDuration, " s", lowerIsBetter: true);
            gun.Add("Enemies pierced", Mathf.Floor(stats.pierces), hideAtZero: true);
        }

        var ordnance = AddGroup("ORDNANCE", PlayerGroups, starting);
        ordnance.Add("Grenade capacity", stats.grenadeCapacity);
        ordnance.Add("Grenade recharge", stats.grenadeRechargeSeconds, " s", lowerIsBetter: true);
        ordnance.Add("Airstrike damage", stats.radioAirstrikeDamage * stats.radioAirstrikeDamageMultiplier);
        ordnance.Add("Airstrike cooldown", stats.radioAirstrikeCooldown, " s", lowerIsBetter: true);
    }

    private void CaptureCarStats(CarStats stats, List<Group> starting)
    {
        if (stats == null) return;
        var car = AddGroup("VEHICLE", CarGroups, starting);
        car.Add("Maximum durability", stats.MaxVehicleHealth, " HP");
        car.Add("Top speed", stats.maxSpeed, " km/h");
        car.Add("Launch acceleration", stats.EffectiveLaunchAcceleration, " m/s²");
        var inventory = player != null ? player.GetComponent<PlayerInventory>() : null;
        car.Add("Maximum Ram Damage", stats.maximumEnemyDamage + (inventory != null ? inventory.MetalsRamDamage(stats) : 0f));
        car.Add("Ram knockback", stats.turretKnockbackForce);
        car.Add("Thorns damage", stats.vehicleThornsDamage);
        car.Add("Wreck explosion damage", stats.carExplosionDamage);

        var carController = stats.GetComponent<CarController>();
        var gun = carController != null ? carController.VehicleTurret : null;
        if (gun != null && gun.UsesPlayerGun && player != null)
        {
            if (RunChallenge.Armless) return;
            var mounted = AddGroup("MOUNTED GUN", CarGroups, starting);
            mounted.Add("Damage per pellet", (player.gunDamagePerPellet +
                (inventory != null ? inventory.GunSodaDamage : 0f)) * gun.MountedDamageMultiplier);
            mounted.Add("Fire rate", gun.EffectiveFireRate, " shots/s");
            mounted.Add("Magazine", gun.MagazineSize, " rounds");
            mounted.Add("Reload time", gun.EffectiveReloadTime, " s", lowerIsBetter: true);
            mounted.Add("Detection range", gun.EffectiveDetectionRange, " m");
            return;
        }
        var turret = AddGroup("TURRET", CarGroups, starting);
        float damage = stats.turretDamagePerShot + (inventory != null ? inventory.TurretSodaDamage(stats) : 0f);
        if (stats.turretPelletsPerShot > 1)
        {
            turret.Add("Pellet damage", damage);
            turret.Add("Pellets per shot", stats.turretPelletsPerShot);
        }
        else turret.Add("Shot damage", damage);
        turret.Add("Knockback", stats.turretKnockbackForce);
        turret.Add("Fire rate", gun != null && gun.carStats == stats ? gun.EffectiveFireRate : stats.turretFireRate, " shots/s");
        turret.Add("Critical chance", stats.turretCriticalChance, "%");
        turret.Add("Critical damage", stats.turretCriticalDamageMultiplier, "×");
        turret.Add("Magazine", stats.turretMagazineSize, " rounds");
        turret.Add("Reload time", gun != null && gun.carStats == stats ? gun.EffectiveReloadTime : stats.turretReloadTime, " s", lowerIsBetter: true);
        turret.Add("Detection range", stats.turretDetectionRange, " m");
    }
}
