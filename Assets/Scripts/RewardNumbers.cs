using System.Globalization;
using UnityEngine;

internal static class RewardNumbers
{
    internal static bool IsMagazine(PlayerStatToModify player, CarStatToModify car) =>
        player == PlayerStatToModify.GunMagazineSize || car == CarStatToModify.TurretMagazineSize;

    internal static float Step(PlayerStatToModify player, CarStatToModify car)
    {
        if (player == PlayerStatToModify.GunDamagePerPellet || car == CarStatToModify.TurretDamagePerShot ||
            car == CarStatToModify.MaximumEnemyDamage)
            return 1f;
        if (player == PlayerStatToModify.GunFireRate || car == CarStatToModify.TurretFireRate)
            return .1f;
        if (player == PlayerStatToModify.GunKnockbackForce || car == CarStatToModify.TurretKnockbackForce ||
            car == CarStatToModify.TurretDetectionRange)
            return .5f;
        return 0f;
    }

    internal static float RoundBonus(float amount, PlayerStatToModify player, CarStatToModify car)
    {
        float step = Step(player, car);
        if (step <= 0f || amount <= 0f) return amount;
        return Mathf.Max(1f, Mathf.Floor(amount / step + .50001f)) * step;
    }

    internal static string Unit(PlayerStatToModify player, CarStatToModify car)
    {
        if (IsMagazine(player, car)) return " rounds";
        if (player == PlayerStatToModify.GunFireRate || car == CarStatToModify.TurretFireRate) return " shots/s";
        if (player == PlayerStatToModify.GunReloadDuration || car == CarStatToModify.TurretReloadTime ||
            player == PlayerStatToModify.RadioAirstrikeCooldown || player == PlayerStatToModify.GrenadeRechargeSeconds ||
            player == PlayerStatToModify.DamageCooldown || player == PlayerStatToModify.RadioRepositionCooldown ||
            player == PlayerStatToModify.RadioRespawnCooldown || player == PlayerStatToModify.RadioAirstrikeDelay ||
            player == PlayerStatToModify.GrenadeFuseSeconds || car == CarStatToModify.EnemyContactDamageCooldown) return " s";
        if (car == CarStatToModify.TurretDetectionRange || car == CarStatToModify.CarExplosionDamageRange ||
            player == PlayerStatToModify.GrenadeExplosionRadius || player == PlayerStatToModify.GunMaxShotDistance ||
            car == CarStatToModify.TurretMaxShotDistance) return " m";
        if (player == PlayerStatToModify.GroundMoveSpeed || player == PlayerStatToModify.AirMoveSpeed ||
            player == PlayerStatToModify.StrafeMaxSpeed || player == PlayerStatToModify.JumpForce ||
            player == PlayerStatToModify.GrenadeThrowSpeed) return " m/s";
        if (player == PlayerStatToModify.XPGain || player == PlayerStatToModify.GunCriticalDamageMultiplier ||
            car == CarStatToModify.TurretCriticalDamageMultiplier || player == PlayerStatToModify.RadioAirstrikeDamageMultiplier)
            return "x";
        if (player == PlayerStatToModify.GunCriticalChance || car == CarStatToModify.TurretCriticalChance) return "%";
        if (player == PlayerStatToModify.GunAccuracySpreadDegrees || car == CarStatToModify.TurretAccuracySpreadDegrees ||
            car == CarStatToModify.MaxSteeringAngle) return "°";
        if (player == PlayerStatToModify.MaxHealth || car == CarStatToModify.MaxVehicleHealth) return " HP";
        if (player == PlayerStatToModify.HPRegeneration) return " HP/s";
        if (car == CarStatToModify.MaxSpeed || car == CarStatToModify.MaxReverseSpeed) return " km/h";
        if (car == CarStatToModify.LaunchAcceleration) return " m/s²";
        return "";
    }

    public static string Change(float before, float after, string unit, string color, string numberFormat = "0.##")
    {
        string format = Mathf.Abs(after - before) < .01f ? FormatFor(after - before) : numberFormat;
        string from = before.ToString(format, CultureInfo.InvariantCulture);
        string to = after.ToString(format, CultureInfo.InvariantCulture);
        return string.IsNullOrEmpty(color) ? $"{from} -> {to}{unit}" : $"{from} -> <color=#{color}>{to}{unit}</color>";
    }

    public static string Percent(float points) => Number(points) + "%";

    public static string Duration(float seconds) => Number(seconds) + " s";

    public static string Number(float value) =>
        value.ToString(FormatFor(value), CultureInfo.InvariantCulture);

    // Keep at least one significant digit for small changes such as 0.05 seconds.
    private static string FormatFor(float value)
    {
        float size = Mathf.Abs(value);
        if (size == 0f || size >= 0.01f) return "0.##";
        if (size >= 0.001f) return "0.###";
        return "0.#######";
    }

}
