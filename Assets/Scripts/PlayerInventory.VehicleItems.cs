using UnityEngine;

public sealed partial class PlayerInventory
{
    [Header("Ram items")]
    [SerializeField, Range(0, 1)] private float bumperReductionPerStack = .15f;
    private float bumperDamageMultiplier = 1f;
    [SerializeField, Min(1f)] private float metalsDurabilityStep = 30f;
    [SerializeField, Min(0f)] private float metalsDamagePerStep = 5f;
    [SerializeField, Min(1)] private int oilDrumKills = 10;
    [SerializeField, Min(0f)] private float oilDrumRepair = 5f;
    [SerializeField, Min(0f)] private float trainRamThresholdKmh = 50f;
    [SerializeField, Min(1f)] private float trainRamMultiplier = 2f;
    [SerializeField, Min(0f)] private float pinDamageBonus = .15f;
    [SerializeField, Min(1)] private int pinComboLimit = 5;
    [SerializeField, Min(0f)] private float pinComboSeconds = 3f;

    [Header("Mechanic and wreck items")]
    [SerializeField, Min(0f)] private float cordRadius = 8f;
    [SerializeField, Min(0f)] private float cordFireRateBonus = .15f;
    [Tooltip("Charge gained per second per stack while stationary.")]
    [SerializeField, Min(0f)] private float chairGainPerSecond = .15f;
    [SerializeField, Min(0f)] private float chairCapPerStack = 1.5f;
    [SerializeField, Min(0f)] private float chairDrainPerSecond = .5f;
    [SerializeField, Range(0, 1)] private float cableTransferPerStack = .5f;
    [SerializeField, Min(1f)] private float slowZoneRadius = 20f;
    [SerializeField, Min(0f)] private float slowZoneRadiusPerExtraStack = 10f;
    [SerializeField, Range(0, 1)] private float rationFraction = .25f;
    // Keep these mechanics bound to the permanent pool entries across display name edits.
    private const string ZoneId = "ad6706d8f17a401a95a376b9b428afcc";
    private const string AmmoKitId = "b59f0c92653344daa2874c599834e604";

    private const string MetalsId = "ed242761d0414e789f13e31255ff4daa";
    private int metals, drums, pins, cords, chairs, cables, rations;
    private bool train, ammoKit;
    private int slowZoneStacks;
    private int oilKills, combo;
    private float comboUntil, chairBonus;
    private GameObject zoneRing;
    private Mesh ringMesh;
    private Vector3[] ringShape, ringVertices;
    private readonly float[] groundHeights = new float[64];

    private void BindItemCar()
    {
        if (itemCar != null && itemCar.VehicleItems == this) itemCar.VehicleItems = null;
        itemCar = carStats != null ? carStats.GetComponent<CarController>() : null;
        if (itemCar != null) itemCar.VehicleItems = this;
    }

    private void RefreshVehicleItems()
    {
        int bumpers = ownedItems.Find(item => item.definition.unlockId == InventoryItemPool.BumperId)?.stackCount ?? 0;
        bumperDamageMultiplier = Mathf.Pow(1f - bumperReductionPerStack, bumpers);
        metals = ownedItems.Find(item => item.definition.unlockId == MetalsId)?.stackCount ?? 0;
        drums = GetStacksByName("Oil Drum");
        train = HasItemByName("Model Train");
        pins = GetStacksByName("Bowling Pins");
        cords = GetStacksByName("Extension Cord");
        chairs = GetStacksByName("Chair of Power");
        chairBonus = Mathf.Min(chairBonus, chairs * chairCapPerStack);
        cables = GetStacksByName("Jumper Cables");
        slowZoneStacks = ownedItems.Find(item => item.definition.unlockId == ZoneId)?.stackCount ?? 0;
        rations = GetStacksByName("Emergency Rations");
        ammoKit = ownedItems.Exists(item => item.definition.unlockId == AmmoKitId);
    }

    internal float MetalsRamDamage(CarStats vehicle, int extraStacks = 0)
    {
        if (vehicle == null) return 0f;
        int steps = Mathf.FloorToInt(vehicle.MaxVehicleHealth / metalsDurabilityStep);
        return steps * metalsDamagePerStep * (metals + extraStacks);
    }

    internal float BoostRam(float damage, float speedKmh)
    {
        float streak = Time.time < comboUntil ? pins * pinDamageBonus * combo : 0f;
        float multiplier = train && speedKmh > trainRamThresholdKmh ? trainRamMultiplier : 1f;
        return (damage + MetalsRamDamage(carStats)) * (1f + streak) * multiplier;
    }

    internal float RamDamageTaken => bumperDamageMultiplier;

    internal void OnRamKill()
    {
        if (pins > 0 && !itemCar.IsVehicleWrecked)
        {
            combo = Time.time < comboUntil ? Mathf.Min(combo + 1, pinComboLimit) : 1;
            comboUntil = Time.time + pinComboSeconds;
        }
        if (drums > 0 && ++oilKills >= oilDrumKills)
        {
            oilKills = 0;
            itemCar.RepairVehicle(drums * oilDrumRepair);
        }
    }

    internal float ExtensionCordMultiplier =>
        cords > 0 && itemCar != null && itemCar.CanRepairVehicle && itemHealth != null &&
        itemHealth.AliveOnFoot && (transform.position - itemCar.transform.position).sqrMagnitude <= cordRadius * cordRadius
            ? 1f + cordFireRateBonus * cords : 1f;

    internal void TrackChair(bool onFoot, bool still, float seconds)
    {
        if (!onFoot || chairs == 0)
        {
            chairBonus = 0f;
            return;
        }
        float target = still ? chairs * chairCapPerStack : 0f;
        chairBonus = Mathf.MoveTowards(chairBonus, target,
            seconds * chairs * (still ? chairGainPerSecond : chairDrainPerSecond));
        if (Mathf.Abs(chairBonus - target) < .0001f) chairBonus = target;
    }

    // Round the full stack like Putey, then interpolate so small charges stay smooth.
    private float ChairDamage(float bonus) => bonus <= 0f || chairCapPerStack <= 0f ? 0f :
        RewardNumbers.RoundBonus(StartingGunDamage * chairCapPerStack,
            PlayerStatToModify.GunDamagePerPellet, CarStatToModify.None) * (bonus / chairCapPerStack);

    internal float ActiveChairDamage => ChairDamage(chairBonus);
    internal int ChairPercent => chairs > 0 ? Mathf.FloorToInt(chairBonus * 100f + .001f) : -1;
    internal bool ChairFull => chairs > 0 && chairBonus >= chairs * chairCapPerStack;

    // Share only the amount actually recovered. A transfer cannot trigger a return transfer.
    internal void ShareHealing(float amount, bool feedback)
    {
        if (cables > 0 && itemCar != null)
            itemCar.RestoreVehicleHealth(amount * cables * cableTransferPerStack, feedback, share: false);
    }

    internal void ShareRepair(float amount, bool feedback)
    {
        if (cables > 0 && itemHealth != null)
            itemHealth.Heal(amount * cables * cableTransferPerStack, feedback, share: false);
    }

    internal void OnCarWrecked()
    {
        comboUntil = 0f;
        if (ammoKit && TryGetComponent(out PlayerGun gun)) gun.LoadEmergencyAmmo();
        if (rations > 0 && itemHealth != null)
            itemHealth.Heal(itemHealth.MaxHealth * rationFraction * rations);
    }

    private float ZoneRadius => slowZoneRadius + (slowZoneStacks - 1) * slowZoneRadiusPerExtraStack;
    private bool ZoneActive => slowZoneStacks > 0 && itemCar != null && itemCar.IsParkingBrakeEngaged &&
        itemCar.CanRepairVehicle && itemCar.isActiveAndEnabled;

    internal bool InSlowZone(Vector3 position)
    {
        if (!ZoneActive) return false;
        Vector3 delta = position - itemCar.transform.position;
        float radius = ZoneRadius;
        return delta.x * delta.x + delta.z * delta.z <= radius * radius;
    }

    private void UpdateSlowZone()
    {
        bool active = ZoneActive;
        if (active && zoneRing == null)
        {
            zoneRing = Instantiate(Resources.Load<GameObject>("Slow Zone Ring"));
            ringMesh = zoneRing.GetComponentInChildren<MeshFilter>().mesh;
            ringShape = ringMesh.vertices;
            ringVertices = new Vector3[ringShape.Length];
            zoneRing.SetActive(false);
        }
        if (zoneRing == null) return;
        if (active && (!zoneRing.activeSelf || zoneRing.transform.localScale.x != ZoneRadius ||
            (zoneRing.transform.position - itemCar.transform.position).sqrMagnitude > .04f))
            PlaceZoneRing(itemCar.transform.position, ZoneRadius);
        if (zoneRing.activeSelf != active) zoneRing.SetActive(active);
    }

    // Resample when parking, moving or gaining a stack while already parked.
    private void PlaceZoneRing(Vector3 centre, float radius)
    {
        zoneRing.transform.position = centre;
        zoneRing.transform.localScale = Vector3.one * radius;
        Terrain terrain = Terrain.activeTerrain;
        if (terrain == null) return;
        int count = groundHeights.Length;
        for (int i = 0; i < count; i++)
        {
            float angle = 2f * Mathf.PI * i / count;
            Vector3 p = centre + radius * new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            groundHeights[i] = terrain.SampleHeight(p) + terrain.transform.position.y + .15f - centre.y;
        }
        for (int i = 0; i < ringShape.Length; i++)
        {
            Vector3 p = ringShape[i];
            float t = Mathf.Repeat(Mathf.Atan2(p.z, p.x) * count / (2f * Mathf.PI), count);
            int j = (int)t;
            p.y += Mathf.Lerp(groundHeights[j % count], groundHeights[(j + 1) % count], t - j) / radius;
            ringVertices[i] = p;
        }
        ringMesh.vertices = ringVertices;
        ringMesh.RecalculateBounds();
    }
}
