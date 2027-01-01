using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ======================================================
// ITEM DATA
// ======================================================

public enum ItemRarity
{
    Common,
    Rare,
    Epic,
    Legendary
}

public enum PlayerStatToModify
{
    None,

    ItemLuck,
    XPGain,
    MaxHealth,
    DamageCooldown,
    ThornsDamage,
    HPRegeneration,

    GroundMoveSpeed,
    GroundAcceleration,
    GroundDeceleration,

    AirMoveSpeed,
    AirAcceleration,
    AirDeceleration,

    StrafeMaxSpeed,
    StrafeAcceleration,
    StrafeDeceleration,

    Friction,
    Gravity,
    JumpForce,
    AirControl,

    GunDamagePerPellet,
    GunPelletsPerShot,
    GunKnockbackForce,
    GunFireRate,
    GunAccuracySpreadDegrees,
    GunCriticalChance,
    GunCriticalDamageMultiplier,
    GunMagazineSize,
    GunReloadDuration,
    GunMaxShotDistance,
    GunPierces,

    RadioChargeRate,
    RadioRepositionCooldown,
    RadioRespawnCooldown,
    RadioAirstrikeCooldown,
    RadioAirstrikeDelay,
    RadioAirstrikeScale,
    RadioAirstrikeDamage,
    RadioAirstrikeDamageMultiplier,

    GrenadeCapacity,
    GrenadeRechargeSeconds,
    GrenadeDamage,
    GrenadeExplosionRadius,
    GrenadeKnockbackForce,
    GrenadeThrowSpeed,
    GrenadeFuseSeconds,
    DamageTakenMultiplier,
}

public enum ItemStatTarget
{
    Player,
    Car
}

/// <summary>
/// Linear adds the same percentage of the stat's initial value per stack.
/// Hyperbolic converts the accumulated raw percentage into diminishing returns.
/// </summary>
public enum ItemStatStackingMode
{
    Linear,
    Hyperbolic,
    Multiplicative
}

public enum CarStatToModify
{
    None,

    // Driving
    MaxSpeed,
    MaxReverseSpeed,
    AccelerationMultiplier,
    MaxSteeringAngle,
    SteeringSpeed,
    BrakeForce,
    DecelerationMultiplier,
    HandbrakeDriftMultiplier,

    // Durability and enemy impacts
    MaxVehicleHealth,
    MinimumRunOverSpeedKmh,
    MaximumImpactSpeedKmh,
    MinimumEnemyDamage,
    MaximumEnemyDamage,
    MinimumEnemyKnockback,
    MaximumEnemyKnockback,
    MinimumVehicleDamagePerHit,
    MaximumVehicleDamagePerHit,
    EnemyContactDamageCooldown,
    VehicleThornsDamage,
    CarExplosionDamage,
    CarExplosionDamageRange,

    // Mounted turret
    TurretDamagePerShot,
    TurretKnockbackForce,
    TurretFireRate,
    TurretAccuracySpreadDegrees,
    TurretCriticalChance,
    TurretCriticalDamageMultiplier,
    TurretMagazineSize,
    TurretReloadTime,
    TurretDetectionRange,
    TurretMaxShotDistance,
    TurretPelletsPerShot,
    DamageTakenMultiplier,
    LaunchAcceleration
}

[Serializable]
public sealed class ItemStatModifier
{
    [Tooltip("Choose whether this modifier affects the player or the currently assigned car.")]
    public ItemStatTarget target = ItemStatTarget.Player;

    // Selects the PlayerStats value when Target is Player.
    [Tooltip("Used when Target is Player.")]
    public PlayerStatToModify playerStat;

    [Tooltip("Used when Target is Car.")]
    public CarStatToModify carStat;

    [Tooltip("Flat amount added for every stack. This is always linear, regardless of stacking mode.")]
    public float flatPerStack;

    [Tooltip("Linear: percentage of the stat's value when this modifier first applies, added per stack. Hyperbolic: raw percentage accumulated across stacks before diminishing-returns conversion. 0.15 = 15%.")]
    [Range(-0.99f, 3f)]
    public float percentPerStack;

    [Tooltip("Linear uses the starting value. Hyperbolic applies diminishing returns. Multiplicative applies each stack to the current value.")]
    public ItemStatStackingMode stackingMode = ItemStatStackingMode.Linear;

    [Tooltip("Show this stat's before and after values on the item discovery card. The modifier still applies when hidden.")]
    public bool showOnCard = true;
}

[Serializable]
public sealed class ItemDefinition
{
    [Header("Display")]
    public string displayName;

    [Tooltip("Equipment needed by scripted effects. Stat modifiers are checked automatically.")]
    public ItemRequirement requires;

    [TextArea(2, 5)]
    public string description;

    public ItemRarity rarity = ItemRarity.Common;

    [Header("Stacking")]
    public bool allowDuplicates = true;

    [Tooltip("0 means unlimited stacks.")]
    [Min(0)]
    public int maxStacks;

    internal bool AtStackLimit(int count) =>
        (!allowDuplicates && count > 0) || (maxStacks > 0 && count >= maxStacks);

    [Header("3D Preview")]
    public GameObject previewPrefab;

    [Header("Crate availability")]
    [Tooltip("Clear to require a permanent unlock from the main menu item crate.")]
    public bool unlockedByDefault = true;
    [HideInInspector] public string unlockId;
    internal string OwnershipKey => "VS.Item.Owned." + unlockId;
    public bool Unlocked => unlockedByDefault || (!string.IsNullOrEmpty(unlockId) && PlayerPrefs.GetInt(OwnershipKey) == 1);

    [Header("Stat Effects")]
    public List<ItemStatModifier> statModifiers =
        new List<ItemStatModifier>();
}

// ======================================================
// INVENTORY
// ======================================================

[DisallowMultipleComponent]
public sealed partial class PlayerInventory : MonoBehaviour
{
    [Serializable]
    public sealed class ItemStack
    {
        public ItemDefinition definition;
        public int stackCount;
    }

    // Stores the initial value and accumulated item bonuses for a single stat.
    // We apply only the change in the calculated item bonus, preserving unrelated
    // runtime changes made by other gameplay systems between item pickups.
    internal sealed class StatModifierTotals
    {
        public readonly float baseValue;
        // Carry only the rounding difference, never a bonus denied by a cap.
        public float MagazineRemainder { get; set; }
        public StatModifierTotals PreviewCopy() => (StatModifierTotals)MemberwiseClone();
        public float PreviewRounds(float amount, int stacks, out float remainder)
        {
            float raw = Mathf.Max(1f, amount) * stacks + MagazineRemainder;
            float rounds = Mathf.Floor(raw + .5f);
            remainder = raw - rounds;
            return rounds;
        }
        private float flatTotal;
        private float linearPercentTotal;
        private float hyperbolicRawPercentTotal;

        // Hyperbolic cooldowns and spread divide by the sum of speed/accuracy bonuses.
        // Applying the ratio preserves independent multipliers from stat trades.
        public float SpeedFactor { get; private set; } = 1f;
        public const float DefaultReloadFloor = .35f;
        public float SpeedFloor { get; set; } = DefaultReloadFloor;
        public float PreviewSpeed(float current, float bonus) =>
            current * SpeedFactor / (SpeedFactor + bonus);

        public void AddSpeed(float bonus) => SpeedFactor += bonus;

        public StatModifierTotals(float initialValue)
        {
            baseValue = initialValue;
        }

        public float CalculateValue()
        {
            float hyperbolicPercent =
                PlayerInventory.CalculateHyperbolicPercent(hyperbolicRawPercentTotal);

            float totalPercent = linearPercentTotal + hyperbolicPercent;

            return baseValue * (1f + totalPercent) + flatTotal;
        }

        public float ApplyItem(float current, ItemStatModifier modifier, int addedStacks,
            float flatMultiplier = 1f, bool speed = false)
        {
            float previous = CalculateValue();
            flatTotal += modifier.flatPerStack * addedStacks * flatMultiplier;

            float percent = modifier.percentPerStack * addedStacks;

            if (modifier.stackingMode == ItemStatStackingMode.Multiplicative)
            {
                float next = current * Mathf.Pow(1f + modifier.percentPerStack, addedStacks);
                current = speed ? Mathf.Max(next, Mathf.Min(current, SpeedFloor)) : next;
            }
            else if (speed && modifier.stackingMode == ItemStatStackingMode.Hyperbolic && percent < 0f)
            {
                float next = Mathf.Clamp(PreviewSpeed(current, -percent), Mathf.Min(current, SpeedFloor), current);
                if (next > 0f) AddSpeed(SpeedFactor * (current / next - 1f));
                current = next;
            }
            else if (modifier.stackingMode == ItemStatStackingMode.Hyperbolic)
                hyperbolicRawPercentTotal += percent;
            else
            {
                var player = modifier.target == ItemStatTarget.Player ? modifier.playerStat : PlayerStatToModify.None;
                var car = modifier.target == ItemStatTarget.Car ? modifier.carStat : CarStatToModify.None;
                if (percent > 0f && RewardNumbers.IsMagazine(player, car))
                {
                    flatTotal += PreviewRounds(baseValue * modifier.percentPerStack, addedStacks, out float remainder);
                    MagazineRemainder = remainder;
                }
                else if (percent > 0f && RewardNumbers.Step(player, car) > 0f)
                    flatTotal += RewardNumbers.RoundBonus(baseValue * modifier.percentPerStack, player, car) * addedStacks;
                else
                    linearPercentTotal += percent;
            }

            return current + (CalculateValue() - previous);
        }
    }

    [Header("Player References")]
    [SerializeField] private PlayerStats playerStats;

    [Header("Vehicle Reference")]
    [Tooltip("Assign the currently controlled vehicle here, or call SetCurrentCarStats when entering/leaving a car.")]
    [SerializeField] private CarStats carStats;

    public CarStats CurrentCarStats => carStats;
    private bool UsesRiderGun => itemCar != null && itemCar.VehicleTurret != null && itemCar.VehicleTurret.UsesPlayerGun;

    private static bool IsTurretStat(CarStatToModify stat) =>
        stat >= CarStatToModify.TurretDamagePerShot && stat <= CarStatToModify.TurretPelletsPerShot;

    // Shared bullet bonuses already reach the rack via PlayerStats. Only the
    // rack's own magazine, reload and targeting accessories have separate values.
    private bool UsesCarModifier(CarStatToModify stat) =>
        !UsesRiderGun || !IsTurretStat(stat) || stat == CarStatToModify.TurretMagazineSize ||
        stat == CarStatToModify.TurretReloadTime || stat == CarStatToModify.TurretDetectionRange;

    /// <summary>
    /// Assigns the vehicle whose stats should receive Car-targeted item modifiers.
    /// Pass null when the player is no longer using a vehicle.
    /// </summary>
    public void SetCurrentCarStats(CarStats currentCar)
    {
        carStats = currentCar;
        BindItemCar();
        ApplyPendingCarStatModifiers();
        ApplyGloveToTurret();
    }

    [Header("Item Pool")]
    [SerializeField] private InventoryItemPool sharedItemPool;
    [SerializeField, HideInInspector]
    private List<ItemDefinition> itemPool =
        new List<ItemDefinition>();

    /// <summary>The live definitions used by the item roll and collection paths.</summary>
    public IReadOnlyList<ItemDefinition> ItemPool => sharedItemPool != null ? sharedItemPool.items : itemPool;

    [Header("Rarity Drop Weights")]
    [Tooltip("These are relative weights, not individual item weights.")]
    [Min(0f)] [SerializeField] private float commonWeight = 60f;
    [Min(0f)] [SerializeField] private float rareWeight = 10f;
    [Min(0f)] [SerializeField] private float epicWeight = 4f;
    [Min(0f)] [SerializeField] private float legendaryWeight = 1f;

    [Header("Luck")]
    [Tooltip("Additional rarity weight per luck point and rarity tier.")]
    [Min(0f)]
    [SerializeField] private float luckWeightPerPointPerTier = 0.1f;

    [Header("Banishes")]
    [Min(0)]
    [SerializeField] private int startingBanishes = 1;

    [Header("Runtime Inventory")]
    public List<ItemStack> ownedItems =
        new List<ItemStack>();

    private readonly HashSet<ItemDefinition> banishedItems =
        new HashSet<ItemDefinition>();

    // Tracks how many stacks of each item have already been applied to each vehicle.
    // This lets a vehicle receive only newly acquired stacks when the player re-enters it.
    private readonly Dictionary<CarStats, Dictionary<ItemDefinition, int>>
        appliedCarStacksByVehicle =
            new Dictionary<CarStats, Dictionary<ItemDefinition, int>>();

    // Items and fountain rewards share one baseline per player/vehicle stat.
    private readonly Dictionary<PlayerStatToModify, StatModifierTotals>
        playerStatModifierTotals =
            new Dictionary<PlayerStatToModify, StatModifierTotals>();

    private readonly Dictionary<CarStats, Dictionary<CarStatToModify, StatModifierTotals>>
        carStatModifierTotalsByVehicle =
            new Dictionary<CarStats, Dictionary<CarStatToModify, StatModifierTotals>>();

    public AudioClip opTurretFireSound;
    public AudioClip getCommonSound;
    public AudioClip getRareSound;
    public AudioClip getEpicSound;
    public AudioClip getLegendarySound;
    public AudioClip choirSound;
    public AudioClip takeItemSound;
    public AudioClip banishSound;
    public AudioClip[] breakCrateSounds;

    /// <summary>
    /// Collected items, grouped by ItemDefinition. Each entry contains the
    /// definition and the player's current stack count for that item.
    /// The returned list cannot be modified through this property.
    /// </summary>
    public IReadOnlyList<ItemStack> OwnedItems => ownedItems;

    public int BanishesRemaining => banishesRemaining;

    private int banishesRemaining;

    public event Action InventoryChanged;
    public event Action<int> CauldronHealthGranted;

    // Future interaction hooks.
    public event Action<GameObject, float, int> OnItemHit;
    public event Action<GameObject> OnItemKill;

    // ==================================================
    // ITEM CHOICE UI
    // ==================================================

    [Header("Choice Menu")]
    [SerializeField] private GameObject choicePanel;

    [SerializeField] private TextMeshProUGUI itemNameText;
    [SerializeField] private TextMeshProUGUI rarityText;
    [SerializeField] private TextMeshProUGUI descriptionText;
    [SerializeField] private TextMeshProUGUI banishCountText;

    [SerializeField] private Button collectButton;
    [SerializeField] private Button discardButton;
    [SerializeField] private Button banishButton;

    [Header("Optional Tactical Discovery HUD")]
    [SerializeField] private HUDItemDiscovery discoveryHUD;
    private bool resolvingChoice;

    [Header("Choice Menu Animation")]
    [SerializeField, Min(0f)] private float postRevealInputDelay = 0.15f;
    [SerializeField, Min(0f)] private float menuOpenDuration = 0.3f;
    [SerializeField, Min(0f)] private float menuCloseDuration = 0.2f;
    [SerializeField, Min(0.01f), Range(0.01f, 1f)] private float menuStartScale = 0.8f;
    [SerializeField] private Ease menuOpenEase = Ease.OutBack;
    [SerializeField] private Ease menuCloseEase = Ease.InBack;

    [Header("3D Preview")]
    [SerializeField] private RawImage previewImage;
    [SerializeField] private Camera previewCamera;
    [SerializeField] private Transform previewRoot;

    [Range(0, 31)]
    [SerializeField] private int previewLayer = 30;

    [SerializeField] private float previewRotationSpeed = 25f;
    internal float PreviewRotationSpeed => previewRotationSpeed;

    private GameObject previewInstance;

    private ItemDefinition offeredItem;
    private ItemCrate sourceCrate;

    private float choiceReadyAt;
    private bool isOpen;
    private bool isClosing;

    public bool IsOpen => isOpen;

    private float previousTimeScale;
    private CursorLockMode previousCursorLockState;
    private bool previousCursorVisibility;
    private bool hasSavedGameState;

    private CanvasGroup choiceCanvasGroup;
    private Vector3 choicePanelOpenScale = Vector3.one;
    private Sequence menuSequence;

    [Header("Kill Tracking")]
    [SerializeField, Min(1)] private int cauldronKillsPerHealth = 50;
    [SerializeField, Min(0f)] private float vampireBatHealPerStack = 1f;

    private int vampireBatStacks;
    private int totalEnemiesKilled;
    private int cauldronEnemiesKilled;
    private int cauldronBonusHealthGranted;

    [Header("Crate and close-range items")]
    [SerializeField, Min(0f)] private float gloveCritPoints = 1f;
    [SerializeField, Min(0f)] private float knifeRange = 5f;
    [SerializeField, Min(0f)] private float shanklerDamage = 8f;
    [SerializeField, Range(0f, 1f)] private float stablerHealFraction = .08f;
    [SerializeField, Min(0f)] private float stablerCooldown = 10f;
    [SerializeField, Min(0f)] private float tentHealingPerSecond = 1.5f;

    private PlayerHealth itemHealth;
    private float nextStablerHeal;
    private float earnedGloveCrit;
    private readonly Dictionary<CarStats, float> appliedGloveCrit = new Dictionary<CarStats, float>();
    private int shanklerStacks, stablerStacks;
    internal float TentHealing { get; private set; }

    [Header("Solar Panel")]
    [SerializeField, Min(0f)] private float solarPanelDelay = 3f;
    [SerializeField, Min(0f)] private float solarPanelRepairPerSecond = 5f;
    private CarController itemCar;
    private int solarPanelStacks;

    private void LateUpdate()
    {
        TickMace();
        TickWeatherBalloon();
        UpdateSlowZone();
        if (solarPanelStacks > 0 && itemCar != null && itemCar.isActiveAndEnabled)
            itemCar.TickSolarPanel(solarPanelDelay, solarPanelRepairPerSecond * solarPanelStacks);
    }

    private void RefreshItemStacks()
    {
        RefreshCombatItems();
        RefreshOrdnanceItems();
        RefreshVehicleItems();
        vampireBatStacks = GetStacksByName("Vampire Bat");
        solarPanelStacks = GetStacksByName("Solar Panel");
        shanklerStacks = GetStacksByName("The Shankler");
        stablerStacks = GetStacksByName("The Stabler");
        TentHealing = tentHealingPerSecond * GetStacksByName("Tent");
    }

    private void ApplyGloveToTurret()
    {
        if (carStats == null || UsesRiderGun || earnedGloveCrit <= 0f) return;
        appliedGloveCrit.TryGetValue(carStats, out float applied);
        carStats.turretCriticalChance += earnedGloveCrit - applied;
        appliedGloveCrit[carStats] = earnedGloveCrit;
    }

    // Only player attacks pass an inventory. Check distance before a lethal hit can
    // despawn the enemy, and never award a kill for an already dead target.
    internal static void DealHit(PlayerInventory source, ITurretDamageable target, float damage,
        Vector3? point = null, float knockback = 0f, int crits = 0)
    {
        var enemy = target as HordeEnemy;
        var structure = target as DestructibleEnemyStructure;
        bool close = source != null && damage > 0f && (source.shanklerStacks > 0 || source.stablerStacks > 0)
            && source.InKnifeRange(target as Component);
        uint generation = close && enemy != null ? enemy.SpawnGeneration : 0;
        if (close) damage += source.shanklerDamage * source.shanklerStacks;
        if (point.HasValue) target.TakeDamage(damage, point.Value, knockback, crits);
        else target.TakeDamage(damage, crits);

        if (!close || source.stablerStacks == 0 || Time.time < source.nextStablerHeal) return;
        if ((enemy != null && (enemy.IsDead || enemy.SpawnGeneration != generation)) ||
            (structure != null && structure.IsDead))
        {
            if (source.itemHealth.Heal(source.itemHealth.MaxHealth * source.stablerHealFraction * source.stablerStacks) > 0f)
                source.nextStablerHeal = Time.time + source.stablerCooldown;
        }
    }

    public int TotalEnemiesKilled => totalEnemiesKilled;

    private void Awake()
    {
        itemHealth = GetComponent<PlayerHealth>();
        BindItemCar();
        RefreshItemStacks();
        if (playerStats == null)
            playerStats = GetComponent<PlayerStats>();

        if (playerStats == null)
            playerStats = GetComponentInParent<PlayerStats>();

        if (playerStats == null)
        {
            Debug.LogError(
                "PlayerInventory: PlayerStats could not be found.",
                this);
        }

        banishesRemaining = RunChallenge.Gambling ? 0 : Mathf.Max(0, startingBanishes);
        if (discoveryHUD != null && discoveryHUD.gameObject != choicePanel)
            discoveryHUD = null;

        if (choicePanel != null)
        {
            choicePanelOpenScale = choicePanel.transform.localScale;
            choiceCanvasGroup = choicePanel.GetComponent<CanvasGroup>();

            if (choiceCanvasGroup == null)
                choiceCanvasGroup = choicePanel.AddComponent<CanvasGroup>();

            choiceCanvasGroup.alpha = 1f;
            choiceCanvasGroup.interactable = true;
            choiceCanvasGroup.blocksRaycasts = true;
            choicePanel.SetActive(false);
        }

        if (collectButton != null)
            collectButton.onClick.AddListener(CollectCurrentItem);

        if (discardButton != null)
            discardButton.onClick.AddListener(DiscardCurrentItem);

        if (banishButton != null)
            banishButton.onClick.AddListener(BanishCurrentItem);

        if (previewCamera != null)
        {
            previewCamera.enabled = false;
            previewCamera.cullingMask = 1 << previewLayer;
        }

        if (previewImage != null && previewCamera != null)
            previewImage.texture = previewCamera.targetTexture;
    }

    private void Update()
    {
        if (!isOpen || previewInstance == null)
            return;

        float angle = previewRotationSpeed * Time.unscaledDeltaTime;
        if (discoveryHUD != null) discoveryHUD.RotatePreview(previewInstance.transform, angle);
        else previewInstance.transform.Rotate(Vector3.up, angle, Space.World);
    }

    // ==================================================
    // CRATE OPENING
    // ==================================================

    public bool TryOpenCrate(ItemCrate crate)
    {
        if (RunDeathSequence.Active || PauseMenu.GameIsPaused || isOpen || isClosing || crate == null || choicePanel == null)
            return false;

        if (breakCrateSounds != null && breakCrateSounds.Length > 0)
        {
            int index = UnityEngine.Random.Range(0, breakCrateSounds.Length);
            if (breakCrateSounds[index] != null) AudioManager.Play2D(breakCrateSounds[index], 0.6f);
        }

        ItemDefinition item = RollItem();

        if (item == null)
        {
            Debug.LogWarning(
                "PlayerInventory: No eligible items remain.",
                this);

            return false;
        }

        if (HasItemByName("Loot Goblin"))
        {
            int stacks = GetStacksByName("Loot Goblin");
            playerStats.groundMoveSpeed += (0.3f * stacks);
            if (carStats != null)
            {
                carStats.maxSpeed += 5 * stacks;
                carStats.launchAcceleration += carStats.lootGoblinAccelerationPerCrate * stacks;
            }
        }

        // Opening counts even if the offer is banished. Only gloves already owned count.
        float crit = gloveCritPoints * GetStacksByName("Thievin' Glove");
        if (crit > 0f && playerStats != null)
        {
            playerStats.gunCriticalChance += crit;
            earnedGloveCrit += crit;
            ApplyGloveToTurret();
        }
        OpenChoiceMenu(item, crate);

        return true;
    }

    // ==================================================
    // RARITY AND ITEM SELECTION
    // ==================================================

    private ItemDefinition RollItem()
    {
        var pool = RollRarityPool(1, out _);
        return pool == null ? null : pool[UnityEngine.Random.Range(0, pool.Count)];
    }

    internal ItemDefinition[] RollRequisition(ItemDefinition[] previous, out bool canReroll)
    {
        // Only the first draw flips the coin. Restocks keep this terminal's actual size.
        int slots = previous == null ? UnityEngine.Random.Range(2, 4) : previous.Length;
        var pool = RollRarityPool(slots, out canReroll);
        if (pool == null || pool.Count < 2 || (previous != null && pool.Count < slots)) return null;

        var offers = new ItemDefinition[Mathf.Min(slots, pool.Count)];
        // Draw without replacement. Only bring back old choices if the tier runs short.
        var repeats = new List<ItemDefinition>();
        if (previous != null)
            foreach (var item in previous)
                if (pool.Remove(item)) repeats.Add(item);

        for (int i = 0; i < offers.Length; i++)
        {
            var source = pool.Count > 0 ? pool : repeats;
            int index = UnityEngine.Random.Range(0, source.Count);
            offers[i] = source[index];
            source.RemoveAt(index);
        }
        return offers;
    }

    private List<ItemDefinition> RollRarityPool(int requested, out bool hasAlternatives)
    {
        // One candidate list per rarity.
        List<ItemDefinition>[] candidatesByRarity =
            new List<ItemDefinition>[5];

        for (int i = 0; i < candidatesByRarity.Length; i++)
            candidatesByRarity[i] = new List<ItemDefinition>();

        // First remove banished, exhausted and otherwise
        // ineligible items.
        foreach (ItemDefinition item in ItemPool)
        {
            if (CanAcquire(item))
                candidatesByRarity[(int)item.rarity].Add(item);
        }

        // Prefer complete sets. If a challenge leaves no full tier, offer as many
        // distinct items as possible without breaking the shared rarity.
        int required = 1;
        if (requested > 1)
            for (int i = 0; i < candidatesByRarity.Length; i++)
                if (GetRarityWeight((ItemRarity)i) > 0f)
                    required = Mathf.Max(required, Mathf.Min(requested, candidatesByRarity[i].Count));

        float luck = playerStats != null
            ? Mathf.Max(0f, playerStats.itemLuck)
            : 0f;

        // Calculate the available rarity weights.
        float totalWeight = 0f;
        float[] availableWeights = new float[5];
        int availableItems = 0;

        for (int i = 0; i < 5; i++)
        {
            if (candidatesByRarity[i].Count < required)
                continue;

            ItemRarity rarity = (ItemRarity)i;

            float baseWeight = GetRarityWeight(rarity);

            float luckMultiplier =
                1f + luck * i * luckWeightPerPointPerTier;

            float weight = baseWeight * luckMultiplier;

            availableWeights[i] = Mathf.Max(0f, weight);

            totalWeight += availableWeights[i];
            if (availableWeights[i] > 0f) availableItems += candidatesByRarity[i].Count;
        }

        hasAlternatives = availableItems > required;
        if (totalWeight <= 0f)
            return null;

        // STAGE 1: Select a rarity.
        float roll = UnityEngine.Random.Range(0f, totalWeight);

        int selectedRarity = -1;

        for (int i = 0; i < 5; i++)
        {
            roll -= availableWeights[i];

            if (roll <= 0f && availableWeights[i] > 0f)
            {
                selectedRarity = i;
                break;
            }
        }

        if (selectedRarity < 0)
        {
            for (int i = 4; i >= 0; i--)
            {
                if (availableWeights[i] > 0f)
                {
                    selectedRarity = i;
                    break;
                }
            }
        }

        return selectedRarity < 0 ? null : candidatesByRarity[selectedRarity];
    }

    private float GetRarityWeight(ItemRarity rarity)
    {
        switch (rarity)
        {
            case ItemRarity.Common:
                return commonWeight;

            case ItemRarity.Rare:
                return rareWeight;

            case ItemRarity.Epic:
                return epicWeight;

            case ItemRarity.Legendary:
                return legendaryWeight;
        }

        return 0f;
    }

    // ==================================================
    // ITEM ELIGIBILITY
    // ==================================================

    internal bool IsAvailableInRun(ItemDefinition item) =>
        item != null && item.Unlocked && RunChallenge.Allows(item) && !banishedItems.Contains(item) &&
        (!UsesRiderGun || (item.displayName != "Advanced Computer System" &&
            (!RunChallenge.Armless || !NeedsMountedGun(item))));

    private static bool NeedsMountedGun(ItemDefinition item) =>
        item.displayName == "OP Turret" || item.displayName == "Overclocked GPU" ||
        item.displayName == "Zoomy Boi" || item.displayName == "Support Beams" ||
        (item.statModifiers != null && item.statModifiers.Exists(m =>
            m != null && m.target == ItemStatTarget.Car && IsTurretStat(m.carStat)));

    private bool CanAcquire(ItemDefinition item) =>
        IsAvailableInRun(item) && !item.AtStackLimit(GetStackCount(item));

    private ItemStack FindStack(ItemDefinition item)
    {
        foreach (ItemStack stack in ownedItems)
        {
            if (stack.definition == item)
                return stack;
        }

        return null;
    }

    public int GetStacksByName(string itemName)
    {
        foreach (ItemStack stack in ownedItems)
        {
            if (stack.definition.displayName.Equals(itemName))
                return stack.stackCount;
        }

        return 0;
    }

    private const string SodaName = "Bonus Soda";
    private const float SodaHealthStep = 50f;

    // Keep Soda separate from permanent stats. Health changes take effect immediately
    // and neither extra stacks nor damage upgrades compound the starting damage.
    private float SodaPerStack(float startingDamage) =>
        playerStats == null ? 0f : startingDamage * .25f * Mathf.Floor(playerStats.MaxHealth / SodaHealthStep);

    private float StartingGunDamage => playerStatModifierTotals.TryGetValue(
        PlayerStatToModify.GunDamagePerPellet, out var totals) ? totals.baseValue : playerStats.gunDamagePerPellet;

    private float StartingTurretDamage(CarStats vehicle) =>
        carStatModifierTotalsByVehicle.TryGetValue(vehicle, out var byStat) &&
        byStat.TryGetValue(CarStatToModify.TurretDamagePerShot, out var totals)
            ? totals.baseValue : vehicle.turretDamagePerShot;

    internal float GunSodaDamage => playerStats == null ? 0f :
        SodaPerStack(StartingGunDamage) * GetStacksByName(SodaName);

    internal float TurretSodaDamage(CarStats vehicle) => vehicle == null ? 0f :
        SodaPerStack(StartingTurretDamage(vehicle)) * GetStacksByName(SodaName);

    internal float DisplayDamageBonus(PlayerStatToModify player, CarStatToModify car)
    {
        if (player == PlayerStatToModify.GunDamagePerPellet) return GunSodaDamage;
        if (car == CarStatToModify.TurretDamagePerShot) return TurretSodaDamage(carStats);
        if (car == CarStatToModify.MinimumEnemyDamage || car == CarStatToModify.MaximumEnemyDamage)
            return MetalsRamDamage(carStats);
        return 0f;
    }

    /// <summary>
    /// Returns how many stacks of this exact ItemDefinition instance the player owns.
    /// Returns 0 if the item has not been collected.
    /// </summary>
    public int GetStackCount(ItemDefinition item)
    {
        ItemStack stack = FindStack(item);

        return stack != null ? stack.stackCount : 0;
    }

    /// <summary>
    /// Returns true if the player owns at least one stack of this item.
    /// Pass the same ItemDefinition instance used by this inventory's item pool.
    /// </summary>
    public bool HasItem(ItemDefinition item)
    {
        return GetStackCount(item) > 0;
    }

    public bool HasItemByName(string itemName)
    {
        foreach (ItemStack item in ownedItems)
        {
            if (item.definition.displayName.Equals(itemName))
            {
                return true;
            }
        }

        return false;
    }

    // ==================================================
    // COLLECTION
    // ==================================================

    internal bool CanDuplicate(ItemDefinition item) => CanAcquire(item) && HasItem(item);

    internal bool TryDuplicate(ItemDefinition item, PlayerLevelSystem levels, int cost)
    {
        if (!CanDuplicate(item) || !levels.TrySpendLevels(cost))
            return false;

        AddStack(item);
        return true;
    }

    public bool CollectItem(ItemDefinition item)
    {
        if (!CanAcquire(item))
            return false;

        AddStack(item);
        return true;
    }

    private void AddStack(ItemDefinition item)
    {
        ItemStack stack = FindStack(item);

        if (stack == null)
        {
            stack = new ItemStack
            {
                definition = item,
                stackCount = 0
            };

            ownedItems.Add(stack);
        }

        stack.stackCount++;
        RefreshItemStacks();

        // Player effects apply immediately. Car effects are applied to the current
        // vehicle if one is assigned, or deferred until SetCurrentCarStats assigns one.
        ApplyPlayerStatModifiers(item, 1);
        ApplyPendingCarStatModifiers();

        // Check whether collecting this item unlocks Cauldron milestones.
        UpdateCauldronBonus();

        InventoryChanged?.Invoke();
    }

    // ==================================================
    // STAT MODIFIERS
    // ==================================================

    private float PlayerItemMultiplier(ItemStatModifier modifier)
    {
        if (modifier.playerStat == PlayerStatToModify.GunFireRate)
            return playerStats.FlatFireRateItemMultiplier;
        if (modifier.playerStat == PlayerStatToModify.GunAccuracySpreadDegrees &&
            modifier.flatPerStack > 0f && playerStats.WeaponProfile != null)
            return playerStats.WeaponProfile.spreadPenaltyMultiplier;
        return 1f;
    }

    private void ApplyPlayerStatModifiers(
        ItemDefinition item,
        int addedStacks)
    {
        if (item == null || item.statModifiers == null ||
            playerStats == null || addedStacks <= 0)
            return;

        foreach (ItemStatModifier modifier in item.statModifiers)
        {
            if (modifier == null || modifier.target != ItemStatTarget.Player)
                continue;

            PlayerStatToModify stat = modifier.playerStat;

            float current = GetStatValue(stat, item.displayName);
            var totals = PlayerModifiers(stat, current);
            float flatMultiplier = PlayerItemMultiplier(modifier);
            SetStatValue(stat, totals.ApplyItem(current, modifier, addedStacks, flatMultiplier,
                stat == PlayerStatToModify.GunReloadDuration));
        }
    }

    private static float CalculateHyperbolicPercent(float rawPercent)
    {
        // Symmetric diminishing returns: approaches +100% or -100% without
        // reaching either limit or creating a divide-by-zero at -100%.
        return rawPercent / (1f + Mathf.Abs(rawPercent));
    }

    private float GetStatValue(PlayerStatToModify stat, string itemName)
    {
        PlayerStats s = playerStats;

        switch (stat)
        {
            //for nones i set one time trigger items
            case PlayerStatToModify.None:
                if (itemName.Equals("An Actual Rabbit"))
                {
                    FindObjectOfType<Q3Movement.Q3PlayerController>().m_AutoBunnyHop = true;
                }
                else if (itemName.Equals("OP Turret"))
                {
                    if (itemCar != null && itemCar.VehicleTurret != null)
                        itemCar.VehicleTurret.fireSound = opTurretFireSound;
                }
                return 0f;
            //for nones i set one time trigger items

            case PlayerStatToModify.ItemLuck:
                return s.itemLuck;

            case PlayerStatToModify.XPGain:
                return s.xpGain;

            case PlayerStatToModify.MaxHealth:
                return s.MaxHealth;

            case PlayerStatToModify.DamageCooldown:
                return s.damageCooldown;

            case PlayerStatToModify.ThornsDamage:
                return s.thornsDamage;

            case PlayerStatToModify.HPRegeneration:
                return s.hpRegeneration;
            case PlayerStatToModify.DamageTakenMultiplier:
                return s.damageTakenMultiplier;

            case PlayerStatToModify.GroundMoveSpeed:
                return s.groundMoveSpeed;

            case PlayerStatToModify.GroundAcceleration:
                return s.groundAcceleration;

            case PlayerStatToModify.GroundDeceleration:
                return s.groundDeceleration;

            case PlayerStatToModify.AirMoveSpeed:
                return s.airMoveSpeed;

            case PlayerStatToModify.AirAcceleration:
                return s.airAcceleration;

            case PlayerStatToModify.AirDeceleration:
                return s.airDeceleration;

            case PlayerStatToModify.StrafeMaxSpeed:
                return s.strafeMaxSpeed;

            case PlayerStatToModify.StrafeAcceleration:
                return s.strafeAcceleration;

            case PlayerStatToModify.StrafeDeceleration:
                return s.strafeDeceleration;

            case PlayerStatToModify.Friction:
                return s.friction;

            case PlayerStatToModify.Gravity:
                return s.gravity;

            case PlayerStatToModify.JumpForce:
                return s.jumpForce;

            case PlayerStatToModify.AirControl:
                return s.airControl;

            case PlayerStatToModify.GunDamagePerPellet:
                return s.gunDamagePerPellet;

            case PlayerStatToModify.GunPelletsPerShot:
                return s.gunPelletsPerShot;

            case PlayerStatToModify.GunKnockbackForce:
                return s.gunKnockbackForce;

            case PlayerStatToModify.GunFireRate:
                return s.gunFireRate;

            case PlayerStatToModify.GunAccuracySpreadDegrees:
                return s.gunAccuracySpreadDegrees;

            case PlayerStatToModify.GunCriticalChance:
                return s.gunCriticalChance;

            case PlayerStatToModify.GunCriticalDamageMultiplier:
                return s.gunCriticalDamageMultiplier;

            case PlayerStatToModify.GunMagazineSize:
                return s.gunMagazineSize;

            case PlayerStatToModify.GunReloadDuration:
                return s.gunReloadDuration;

            case PlayerStatToModify.GunMaxShotDistance:
                return s.gunMaxShotDistance;

            case PlayerStatToModify.GunPierces:
                return s.pierces;

            case PlayerStatToModify.RadioChargeRate:
                return s.radioChargeRate;

            case PlayerStatToModify.RadioRepositionCooldown:
                return s.radioRepositionCooldown;

            case PlayerStatToModify.RadioRespawnCooldown:
                return s.radioRespawnCooldown;

            case PlayerStatToModify.RadioAirstrikeCooldown:
                return s.radioAirstrikeCooldown;

            case PlayerStatToModify.RadioAirstrikeDelay:
                return s.radioAirstrikeDelay;

            case PlayerStatToModify.RadioAirstrikeScale:
                return s.radioAirstrikeScale;

            case PlayerStatToModify.RadioAirstrikeDamage:
                return s.radioAirstrikeDamage;

            case PlayerStatToModify.RadioAirstrikeDamageMultiplier:
                return s.radioAirstrikeDamageMultiplier;


            case PlayerStatToModify.GrenadeCapacity:
                return s.grenadeCapacity;

            case PlayerStatToModify.GrenadeRechargeSeconds:
                return s.grenadeRechargeSeconds;

            case PlayerStatToModify.GrenadeDamage:
                return s.grenadeDamage;

            case PlayerStatToModify.GrenadeExplosionRadius:
                return s.grenadeExplosionRadius;

            case PlayerStatToModify.GrenadeKnockbackForce:
                return s.grenadeKnockbackForce;

            case PlayerStatToModify.GrenadeThrowSpeed:
                return s.grenadeThrowSpeed;

            case PlayerStatToModify.GrenadeFuseSeconds:
                return s.grenadeFuseSeconds;

        }

        return 0f;
    }

    private void ApplyPendingCarStatModifiers()
    {
        if (carStats == null)
            return;

        if (!appliedCarStacksByVehicle.TryGetValue(
                carStats,
                out Dictionary<ItemDefinition, int> appliedStacksByItem))
        {
            appliedStacksByItem = new Dictionary<ItemDefinition, int>();
            appliedCarStacksByVehicle.Add(carStats, appliedStacksByItem);
        }

        foreach (ItemStack stack in ownedItems)
        {
            if (stack == null || stack.definition == null || stack.stackCount <= 0)
                continue;

            appliedStacksByItem.TryGetValue(
                stack.definition,
                out int alreadyAppliedStacks);

            int pendingStacks = stack.stackCount - alreadyAppliedStacks;
            if (pendingStacks <= 0)
                continue;

            ApplyCarStatModifiers(stack.definition, pendingStacks);
            appliedStacksByItem[stack.definition] = stack.stackCount;
        }
    }

    internal StatModifierTotals PlayerModifiers(PlayerStatToModify stat, float current)
    {
        if (!playerStatModifierTotals.TryGetValue(stat, out var totals))
            playerStatModifierTotals.Add(stat, totals = new StatModifierTotals(current));
        return totals;
    }

    internal StatModifierTotals CarModifiers(CarStatToModify stat, float current)
    {
        if (!carStatModifierTotalsByVehicle.TryGetValue(
                carStats,
                out Dictionary<CarStatToModify, StatModifierTotals> totalsByStat))
        {
            totalsByStat = new Dictionary<CarStatToModify, StatModifierTotals>();
            carStatModifierTotalsByVehicle.Add(carStats, totalsByStat);
        }
        if (!totalsByStat.TryGetValue(stat, out var totals))
            totalsByStat.Add(stat, totals = new StatModifierTotals(current));
        return totals;
    }

    private void ApplyCarStatModifiers(ItemDefinition item, int addedStacks)
    {
        if (carStats == null || item == null || item.statModifiers == null ||
            addedStacks <= 0)
            return;

        foreach (ItemStatModifier modifier in item.statModifiers)
        {
            if (modifier == null || modifier.target != ItemStatTarget.Car)
                continue;

            CarStatToModify stat = modifier.carStat;
            if (!UsesCarModifier(stat)) continue;

            float current = GetCarStatValue(stat);
            var totals = CarModifiers(stat, current);
            SetCarStatValue(stat, totals.ApplyItem(current, modifier, addedStacks,
                speed: stat == CarStatToModify.TurretReloadTime));
        }
    }

    private float GetCarStatValue(CarStatToModify stat)
    {
        CarStats s = carStats;

        switch (stat)
        {
            case CarStatToModify.MaxSpeed: return s.maxSpeed;
            case CarStatToModify.MaxReverseSpeed: return s.maxReverseSpeed;
            case CarStatToModify.LaunchAcceleration: return s.launchAcceleration;
            case CarStatToModify.AccelerationMultiplier: return s.accelerationMultiplier;
            case CarStatToModify.MaxSteeringAngle: return s.maxSteeringAngle;
            case CarStatToModify.SteeringSpeed: return s.steeringSpeed;
            case CarStatToModify.BrakeForce: return s.brakeForce;
            case CarStatToModify.DecelerationMultiplier: return s.decelerationMultiplier;
            case CarStatToModify.HandbrakeDriftMultiplier: return s.handbrakeDriftMultiplier;

            case CarStatToModify.MaxVehicleHealth: return s.MaxVehicleHealth;
            case CarStatToModify.MinimumRunOverSpeedKmh: return s.minimumRunOverSpeedKmh;
            case CarStatToModify.MaximumImpactSpeedKmh: return s.maximumImpactSpeedKmh;
            case CarStatToModify.MinimumEnemyDamage: return s.minimumEnemyDamage;
            case CarStatToModify.MaximumEnemyDamage: return s.maximumEnemyDamage;
            case CarStatToModify.MinimumEnemyKnockback: return s.minimumEnemyKnockback;
            case CarStatToModify.MaximumEnemyKnockback: return s.maximumEnemyKnockback;
            case CarStatToModify.MinimumVehicleDamagePerHit: return s.minimumVehicleDamagePerHit;
            case CarStatToModify.MaximumVehicleDamagePerHit: return s.maximumVehicleDamagePerHit;
            case CarStatToModify.EnemyContactDamageCooldown: return s.enemyContactDamageCooldown;
            case CarStatToModify.VehicleThornsDamage: return s.vehicleThornsDamage;
            case CarStatToModify.DamageTakenMultiplier: return s.damageTakenMultiplier;
            case CarStatToModify.CarExplosionDamage: return s.carExplosionDamage;
            case CarStatToModify.CarExplosionDamageRange: return s.carExplosionDamageRange;

            case CarStatToModify.TurretDamagePerShot: return s.turretDamagePerShot;
            case CarStatToModify.TurretPelletsPerShot: return s.turretPelletsPerShot;
            case CarStatToModify.TurretKnockbackForce: return s.turretKnockbackForce;
            case CarStatToModify.TurretFireRate: return s.turretFireRate;
            case CarStatToModify.TurretAccuracySpreadDegrees: return s.turretAccuracySpreadDegrees;
            case CarStatToModify.TurretCriticalChance: return s.turretCriticalChance;
            case CarStatToModify.TurretCriticalDamageMultiplier: return s.turretCriticalDamageMultiplier;
            case CarStatToModify.TurretMagazineSize: return s.turretMagazineSize;
            case CarStatToModify.TurretReloadTime: return s.turretReloadTime;
            case CarStatToModify.TurretDetectionRange: return s.turretDetectionRange;
            case CarStatToModify.TurretMaxShotDistance: return s.turretMaxShotDistance;
        }

        return 0f;
    }

    private void SetCarStatValue(CarStatToModify stat, float value)
    {
        CarStats s = carStats;

        switch (stat)
        {
            // Driving
            case CarStatToModify.MaxSpeed:
                s.maxSpeed = Mathf.Max(0, Mathf.RoundToInt(value));
                break;
            case CarStatToModify.MaxReverseSpeed:
                s.maxReverseSpeed = Mathf.Max(0, Mathf.RoundToInt(value));
                break;
            case CarStatToModify.LaunchAcceleration:
                s.launchAcceleration = Mathf.Max(0f, value);
                break;
            case CarStatToModify.AccelerationMultiplier:
                s.accelerationMultiplier = Mathf.Max(0, Mathf.RoundToInt(value));
                break;
            case CarStatToModify.MaxSteeringAngle:
                s.maxSteeringAngle = Mathf.Max(0, Mathf.RoundToInt(value));
                break;
            case CarStatToModify.SteeringSpeed:
                s.steeringSpeed = Mathf.Max(0.01f, value);
                break;
            case CarStatToModify.BrakeForce:
                s.brakeForce = Mathf.Max(0, Mathf.RoundToInt(value));
                break;
            case CarStatToModify.DecelerationMultiplier:
                s.decelerationMultiplier = Mathf.Max(0, Mathf.RoundToInt(value));
                break;
            case CarStatToModify.HandbrakeDriftMultiplier:
                s.handbrakeDriftMultiplier = Mathf.Max(1, Mathf.RoundToInt(value));
                break;

            // Durability and enemy impacts
            case CarStatToModify.MaxVehicleHealth:
                s.MaxVehicleHealth = Mathf.Max(1f, value);
                break;
            case CarStatToModify.MinimumRunOverSpeedKmh:
                s.minimumRunOverSpeedKmh = Mathf.Max(0f, value);
                break;
            case CarStatToModify.MaximumImpactSpeedKmh:
                s.maximumImpactSpeedKmh = Mathf.Max(1f, value);
                break;
            case CarStatToModify.MinimumEnemyDamage:
                s.minimumEnemyDamage = Mathf.Max(0f, value);
                break;
            case CarStatToModify.MaximumEnemyDamage:
                s.maximumEnemyDamage = Mathf.Max(0f, value);
                break;
            case CarStatToModify.MinimumEnemyKnockback:
                s.minimumEnemyKnockback = Mathf.Max(0f, value);
                break;
            case CarStatToModify.MaximumEnemyKnockback:
                s.maximumEnemyKnockback = Mathf.Max(0f, value);
                break;
            case CarStatToModify.MinimumVehicleDamagePerHit:
                s.minimumVehicleDamagePerHit = Mathf.Max(0f, value);
                break;
            case CarStatToModify.MaximumVehicleDamagePerHit:
                s.maximumVehicleDamagePerHit = Mathf.Max(0f, value);
                break;
            case CarStatToModify.EnemyContactDamageCooldown:
                s.enemyContactDamageCooldown = Mathf.Max(0.05f, value);
                break;
            case CarStatToModify.VehicleThornsDamage:
                s.vehicleThornsDamage = Mathf.Max(0f, value);
                break;
            case CarStatToModify.DamageTakenMultiplier:
                s.damageTakenMultiplier = Mathf.Clamp01(value);
                break;
            case CarStatToModify.CarExplosionDamage:
                s.carExplosionDamage = Mathf.Max(0f, value);
                break;
            case CarStatToModify.CarExplosionDamageRange:
                s.carExplosionDamageRange = Mathf.Max(0f, value);
                break;

            // Mounted turret
            case CarStatToModify.TurretDamagePerShot:
                s.turretDamagePerShot = Mathf.Max(0f, value);
                break;
            case CarStatToModify.TurretPelletsPerShot:
                s.turretPelletsPerShot = Mathf.Max(1, Mathf.RoundToInt(value));
                break;
            case CarStatToModify.TurretKnockbackForce:
                s.turretKnockbackForce = Mathf.Max(0f, value);
                break;
            case CarStatToModify.TurretFireRate:
                s.turretFireRate = Mathf.Max(0.01f, value);
                break;
            case CarStatToModify.TurretAccuracySpreadDegrees:
                s.turretAccuracySpreadDegrees = Mathf.Clamp(value, 0f, 20f);
                break;
            case CarStatToModify.TurretCriticalChance:
                s.turretCriticalChance = Mathf.Max(0f, value);
                break;
            case CarStatToModify.TurretCriticalDamageMultiplier:
                s.turretCriticalDamageMultiplier = Mathf.Max(1f, value);
                break;
            case CarStatToModify.TurretMagazineSize:
                s.turretMagazineSize = Mathf.Max(1, Mathf.RoundToInt(value));
                break;
            case CarStatToModify.TurretReloadTime:
                s.turretReloadTime = Mathf.Max(0.01f, value);
                break;
            case CarStatToModify.TurretDetectionRange:
                s.turretDetectionRange = Mathf.Max(0f, value);
                break;
            case CarStatToModify.TurretMaxShotDistance:
                s.turretMaxShotDistance = Mathf.Max(0.1f, value);
                break;
        }
    }

    private void SetStatValue(
        PlayerStatToModify stat,
        float value)
    {
        PlayerStats s = playerStats;

        switch (stat)
        {
            case PlayerStatToModify.ItemLuck:
                s.itemLuck = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.XPGain:
                s.xpGain = Mathf.Max(1f, value);
                break;

            case PlayerStatToModify.MaxHealth:
                s.MaxHealth = Mathf.Max(1f, value);
                break;

            case PlayerStatToModify.DamageCooldown:
                s.damageCooldown = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.ThornsDamage:
                s.thornsDamage = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.HPRegeneration:
                s.hpRegeneration = Mathf.Max(0f, value);
                break;
            case PlayerStatToModify.DamageTakenMultiplier:
                s.damageTakenMultiplier = Mathf.Clamp01(value);
                break;

            case PlayerStatToModify.GroundMoveSpeed:
                s.groundMoveSpeed = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.GroundAcceleration:
                s.groundAcceleration = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.GroundDeceleration:
                s.groundDeceleration = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.AirMoveSpeed:
                s.airMoveSpeed = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.AirAcceleration:
                s.airAcceleration = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.AirDeceleration:
                s.airDeceleration = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.StrafeMaxSpeed:
                s.strafeMaxSpeed = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.StrafeAcceleration:
                s.strafeAcceleration = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.StrafeDeceleration:
                s.strafeDeceleration = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.Friction:
                s.friction = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.Gravity:
                s.gravity = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.JumpForce:
                s.jumpForce = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.AirControl:
                s.airControl = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.GunDamagePerPellet:
                s.gunDamagePerPellet = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.GunPelletsPerShot:
                s.gunPelletsPerShot = Mathf.Max(
                    1, Mathf.RoundToInt(value));
                break;

            case PlayerStatToModify.GunKnockbackForce:
                s.gunKnockbackForce = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.GunFireRate:
                s.gunFireRate = Mathf.Max(0.01f, value);
                break;

            case PlayerStatToModify.GunAccuracySpreadDegrees:
                s.gunAccuracySpreadDegrees = Mathf.Clamp(value, 0f, 30f);
                break;

            case PlayerStatToModify.GunCriticalChance:
                s.gunCriticalChance = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.GunCriticalDamageMultiplier:
                s.gunCriticalDamageMultiplier = Mathf.Max(1f, value);
                break;

            case PlayerStatToModify.GunMagazineSize:
                s.gunMagazineSize = Mathf.Max(
                    1, Mathf.RoundToInt(value));
                break;

            case PlayerStatToModify.GunReloadDuration:
                s.gunReloadDuration = Mathf.Max(0.01f, value);
                break;

            case PlayerStatToModify.GunMaxShotDistance:
                s.gunMaxShotDistance = Mathf.Max(0.1f, value);
                break;

            case PlayerStatToModify.GunPierces:
                s.pierces = Mathf.Max(0, value);
                break;

            case PlayerStatToModify.RadioChargeRate:
                s.radioChargeRate = Mathf.Max(0, value);
                break;

            case PlayerStatToModify.RadioRepositionCooldown:
                s.radioRepositionCooldown = Mathf.Max(0, value);
                break;

            case PlayerStatToModify.RadioRespawnCooldown:
                s.radioRespawnCooldown = Mathf.Max(0, value);
                break;

            case PlayerStatToModify.RadioAirstrikeCooldown:
                s.radioAirstrikeCooldown = Mathf.Max(0, value);
                break;

            case PlayerStatToModify.RadioAirstrikeDamage:
                s.radioAirstrikeDamage = Mathf.Max(0, value);
                break;

            case PlayerStatToModify.RadioAirstrikeDamageMultiplier:
                s.radioAirstrikeDamageMultiplier = Mathf.Max(0, value);
                break;

            case PlayerStatToModify.RadioAirstrikeScale:
                s.radioAirstrikeScale = Mathf.Max(0, value);
                break;

            case PlayerStatToModify.RadioAirstrikeDelay:
                s.radioAirstrikeDelay = Mathf.Max(0, value);
                break;


            case PlayerStatToModify.GrenadeCapacity:
                s.grenadeCapacity = Mathf.Max(0, Mathf.RoundToInt(value));
                break;

            case PlayerStatToModify.GrenadeRechargeSeconds:
                s.grenadeRechargeSeconds = Mathf.Max(0.01f, value);
                break;

            case PlayerStatToModify.GrenadeDamage:
                s.grenadeDamage = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.GrenadeExplosionRadius:
                s.grenadeExplosionRadius = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.GrenadeKnockbackForce:
                s.grenadeKnockbackForce = Mathf.Max(0f, value);
                break;

            case PlayerStatToModify.GrenadeThrowSpeed:
                s.grenadeThrowSpeed = Mathf.Max(0.1f, value);
                break;

            case PlayerStatToModify.GrenadeFuseSeconds:
                s.grenadeFuseSeconds = Mathf.Max(0.1f, value);
                break;

        }
    }

    // ==================================================
    // BANISHING
    // ==================================================

    public bool BanishItem(ItemDefinition item)
    {
        if (item == null || banishesRemaining <= 0)
            return false;

        if (!banishedItems.Add(item))
            return false;

        AudioManager.Play2D(banishSound);

        banishesRemaining--;

        InventoryChanged?.Invoke();

        return true;
    }

    public void AddBanishes(int amount)
    {
        if (RunChallenge.Gambling) return;
        if (amount <= 0)
            return;

        banishesRemaining += amount;

        InventoryChanged?.Invoke();
    }

    public bool IsBanished(ItemDefinition item)
    {
        return item != null && banishedItems.Contains(item);
    }

    // ==================================================
    // ITEM CHOICE MENU
    // ==================================================

    private void OpenChoiceMenu(
        ItemDefinition item,
        ItemCrate crate)
    {
        offeredItem = item;
        sourceCrate = crate;

        previousTimeScale = Time.timeScale;
        previousCursorLockState = Cursor.lockState;
        previousCursorVisibility = Cursor.visible;
        hasSavedGameState = true;

        choiceReadyAt = float.PositiveInfinity;
        isOpen = true;
        isClosing = false;

        switch (item.rarity)
        {
            case ItemRarity.Common:
                if (getCommonSound != null) AudioManager.Play2D(getCommonSound);
                break;
            case ItemRarity.Rare:
                if (getRareSound != null) AudioManager.Play2D(getRareSound);
                break;
            case ItemRarity.Epic:
                if (getEpicSound != null) AudioManager.Play2D(getEpicSound);
                break;
            case ItemRarity.Legendary:
                if (getLegendarySound != null) AudioManager.Play2D(getLegendarySound);
                break;
        }

        Time.timeScale = 0f;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        UpdateChoiceInformation();
        CreatePreview();

        menuSequence?.Kill();

        choicePanel.SetActive(true);
        Transform motion = discoveryHUD != null ? discoveryHUD.Motion : choicePanel.transform;
        Vector3 fullScale = discoveryHUD != null ? Vector3.one : choicePanelOpenScale;
        motion.localScale = fullScale * menuStartScale;
        if (discoveryHUD != null)
        {
            discoveryHUD.Prepare(item, GetStackCount(item), banishesRemaining, previewInstance != null);
            discoveryHUD.Reveal(menuOpenDuration);
        }

        if (choiceCanvasGroup != null)
        {
            choiceCanvasGroup.alpha = 0f;
            choiceCanvasGroup.interactable = discoveryHUD == null;
            choiceCanvasGroup.blocksRaycasts = true;
        }

        // SetUpdate(true) makes this sequence use unscaled time while Time.timeScale is 0.
        menuSequence = DOTween.Sequence().SetUpdate(true);
        menuSequence.Join(
            motion.DOScale(fullScale, Mathf.Max(.001f, menuOpenDuration))
                .SetEase(menuOpenEase)).OnComplete(() =>
                {
                    choiceReadyAt = Time.unscaledTime + postRevealInputDelay;
                    if (choirSound != null) AudioManager.Play2D(choirSound);
                    if (discoveryHUD != null && isOpen && !isClosing)
                    {
                        if (choiceCanvasGroup != null) choiceCanvasGroup.interactable = true;
                        discoveryHUD.RevealComplete();
                    }
                });

        if (choiceCanvasGroup != null)
        {
            menuSequence.Join(
                choiceCanvasGroup
                    .DOFade(1f, menuOpenDuration)
                    .SetEase(Ease.OutQuad));
        }
    }

    // Evaluate the same stack calculation on a copy. Looking at a crate must never
    // consume a fractional round, advance a reload bonus or trigger a one-shot item.
    internal string OfferDescription(ItemDefinition item)
    {
        string description = item.description;
        if (UsesRiderGun)
        {
            if (item.displayName == "Ammo Box") description = "While mounted, gain a larger magazine and reload faster.";
            if (item.displayName == "OP Turret") description = "Double your gun's final damage while mounted.";
        }

        if (item.displayName == "Coin of Quaternius" &&
            playerStats != null)
        {
            float currentLuck = playerStats.itemLuck;
            float futureLuck = currentLuck + 3f;

            if (TryGetRarityDropChance(
                    ItemRarity.Epic, currentLuck, out float epicBefore) &&
                TryGetRarityDropChance(
                    ItemRarity.Epic, futureLuck, out float epicAfter))
            {
                description +=
                    "<color=#BFA0FF>Epic Drops:</color> " +
                    $"{epicBefore:0.0}% -> " +
                    $"<color=#7DFF91>{epicAfter:0.0}%</color>";
            }

            if (TryGetRarityDropChance(
                    ItemRarity.Legendary, currentLuck, out float legendaryBefore) &&
                TryGetRarityDropChance(
                    ItemRarity.Legendary, futureLuck, out float legendaryAfter))
            {
                description +=
                    "\n<color=#FFCA55>Legendary Drops:</color> " +
                    $"{legendaryBefore:0.0}% -> " +
                    $"<color=#7DFF91>{legendaryAfter:0.0}%</color>";
            }
        }

        return WithStatComparisons(item, description);
    }

    private string WithStatComparisons(ItemDefinition item, string description)
    {
        var text = new System.Text.StringBuilder(description);
        // Preview the offered condition as active, keeping other bonuses in their current state.
        bool chairCard = item.displayName == "Chair of Power";
        bool angerCard = item.displayName == "Angerjuice Injection";
        float PreviewHit(float damage, float soda, int crits = 0, int added = 0)
        {
            var gun = playerStats.GetComponentInChildren<PlayerGun>(true);
            int eye = gun != null ? Mathf.Max(0, gun.EvilEyeBonusDamage) : 0;
            bool lowHp = itemHealth != null && itemHealth.CurrentHealth <= itemHealth.MaxHealth * .5f;
            int anger = angerCard || lowHp ? GetStacksByName("Angerjuice Injection") : 0;
            damage += chairCard ? ChairDamage((chairs + added) * chairCapPerStack) : ActiveChairDamage;
            return PlayerGun.StandardHitDamage(damage, playerStats.gunCriticalDamageMultiplier,
                crits, eye, anger + (angerCard ? added : 0), soda,
                chairCard ? 1f : ActiveGunMultiplier);
        }
        if ((angerCard || chairCard) && playerStats != null)
        {
            float damage = playerStats.gunDamagePerPellet;
            float soda = GunSodaDamage;
            string Preview(int crits) => RewardNumbers.Change(
                PreviewHit(damage, soda, crits), PreviewHit(damage, soda, crits, 1), "", "75EFBE");
            string condition = chairCard ? "Fully charged" : "Low HP";
            text.Append("<line-height=140%>\n</line-height>").Append(condition).Append(" damage  ").Append(Preview(0));
            text.Append("\n").Append(condition).Append(" critical damage  ").Append(Preview(1));
        }
        else if (item.displayName == SodaName && playerStats != null && playerStats.MaxHealth >= SodaHealthStep)
        {
            float gun = playerStats.gunDamagePerPellet;
            float soda = GunSodaDamage;
            text.Append("\n\nPlayer damage  ").Append(RewardNumbers.Change(PreviewHit(gun, soda),
                PreviewHit(gun, soda + SodaPerStack(StartingGunDamage)), "", "75EFBE"));
            if (carStats != null && !UsesRiderGun)
            {
                float turret = carStats.turretDamagePerShot + TurretSodaDamage(carStats);
                text.Append("\nTurret damage  ").Append(RewardNumbers.Change(turret,
                    turret + SodaPerStack(StartingTurretDamage(carStats)), "", "75EFBE"));
            }
        }
        else if (item.unlockId == MetalsId && carStats != null)
        {
            float before = MetalsRamDamage(carStats);
            float after = MetalsRamDamage(carStats, 1);
            string RamChange(float damage) => RewardNumbers.Change(damage + before, damage + after, "", "75EFBE");
            text.Append("\n\nMinimum ram damage  ").Append(RamChange(carStats.minimumEnemyDamage));
            text.Append("\nMaximum ram damage  ").Append(RamChange(carStats.maximumEnemyDamage));
        }
        bool first = true;
        foreach (var m in item.statModifiers)
        {
            if (m == null || !m.showOnCard) continue;
            bool vehicle = m.target == ItemStatTarget.Car;
            var player = vehicle ? PlayerStatToModify.None : m.playerStat;
            var car = vehicle ? m.carStat : CarStatToModify.None;
            if (vehicle ? carStats == null || car == CarStatToModify.None || !UsesCarModifier(car) :
                playerStats == null || player == PlayerStatToModify.None) continue;

            float before = vehicle ? GetCarStatValue(car) : GetStatValue(player, string.Empty);
            var totals = vehicle ? CarModifiers(car, before) : PlayerModifiers(player, before);
            bool reload = car == CarStatToModify.TurretReloadTime || player == PlayerStatToModify.GunReloadDuration;
            float flat = vehicle ? 1f : PlayerItemMultiplier(m);
            float after = totals.PreviewCopy().ApplyItem(before, m, 1, flat, reload);
            string label = vehicle ? CarLabel(car) : PlayerLabel(player);
            string unit = RewardNumbers.Unit(player, car);
            if (label == null) continue;
            float soda = DisplayDamageBonus(player, car);
            bool gunDamage = !vehicle && player == PlayerStatToModify.GunDamagePerPellet;
            before = gunDamage ? PreviewHit(before, soda) : before + soda;
            after = gunDamage ? PreviewHit(after, soda) : after + soda;
            if (car == CarStatToModify.LaunchAcceleration)
            {
                before = carStats.EffectiveLaunchAcceleration;
                after = carStats.LaunchAccelerationFor(after);
            }
            if (UsesRiderGun && vehicle)
            {
                if (car == CarStatToModify.TurretMagazineSize)
                {
                    float extra = after - before;
                    before = itemCar.VehicleTurret.MagazineSize;
                    after = before + extra;
                }
                else if (car == CarStatToModify.TurretReloadTime)
                {
                    float ratio = after / Mathf.Max(.01f, before);
                    before = itemCar.VehicleTurret.EffectiveReloadTime;
                    after = before * ratio;
                }
            }
            if (car == CarStatToModify.TurretAccuracySpreadDegrees) after = Mathf.Min(after, 20f);
            if (player == PlayerStatToModify.GunAccuracySpreadDegrees) after = Mathf.Min(after, 30f);
            if (player == PlayerStatToModify.DamageTakenMultiplier || car == CarStatToModify.DamageTakenMultiplier)
            {
                before = (1f - before) * 100f;
                after = (1f - Mathf.Clamp01(after)) * 100f;
                unit = "%";
            }
            after = Mathf.Max(0f, after);
            if (Mathf.Approximately(before, after)) continue;
            bool lowerBetter = reload || player == PlayerStatToModify.RadioAirstrikeCooldown ||
                player == PlayerStatToModify.GunAccuracySpreadDegrees || car == CarStatToModify.TurretAccuracySpreadDegrees;
            string color = (after < before) == lowerBetter ? "75EFBE" : "FFA682";
            text.Append(first ? "\n\n" : "\n").Append(label).Append("  ")
                .Append(RewardNumbers.Change(before, after, unit, color));
            first = false;
        }
        return text.ToString();
    }

    private static string PlayerLabel(PlayerStatToModify stat)
    {
        switch (stat)
        {
            case PlayerStatToModify.GunDamagePerPellet: return "Player damage";
            case PlayerStatToModify.GunFireRate: return "Player fire rate";
            case PlayerStatToModify.GunReloadDuration: return "Player reload";
            case PlayerStatToModify.GunMagazineSize: return "Player magazine";
            case PlayerStatToModify.GunAccuracySpreadDegrees: return "Player spread";
            case PlayerStatToModify.GunKnockbackForce: return "Player knockback";
            case PlayerStatToModify.GunCriticalChance: return "Player crit chance";
            case PlayerStatToModify.GunPelletsPerShot: return "Player projectiles";
            case PlayerStatToModify.GunPierces: return "Pierces";
            case PlayerStatToModify.MaxHealth: return "Max health";
            case PlayerStatToModify.HPRegeneration: return "Regeneration";
            case PlayerStatToModify.RadioAirstrikeCooldown: return "Airstrike cooldown";
            case PlayerStatToModify.RadioAirstrikeScale: return "Airstrike size";
            case PlayerStatToModify.ThornsDamage: return "Player thorns";
            case PlayerStatToModify.DamageTakenMultiplier: return "Player resistance";
            case PlayerStatToModify.GroundMoveSpeed: return "Move speed";
            case PlayerStatToModify.GroundAcceleration: return "Acceleration";
            case PlayerStatToModify.AirMoveSpeed: return "Air speed";
            case PlayerStatToModify.AirAcceleration: return "Air acceleration";
            case PlayerStatToModify.StrafeMaxSpeed: return "Strafe speed";
            case PlayerStatToModify.StrafeAcceleration: return "Strafe acceleration";
            case PlayerStatToModify.JumpForce: return "Jump force";
            default: return null;
        }
    }

    private static string CarLabel(CarStatToModify stat)
    {
        switch (stat)
        {
            case CarStatToModify.TurretDamagePerShot: return "Turret damage";
            case CarStatToModify.TurretFireRate: return "Turret fire rate";
            case CarStatToModify.TurretReloadTime: return "Reload time";
            case CarStatToModify.TurretMagazineSize: return "Magazine size";
            case CarStatToModify.TurretAccuracySpreadDegrees: return "Turret spread";
            case CarStatToModify.TurretKnockbackForce: return "Turret knockback";
            case CarStatToModify.TurretCriticalChance: return "Turret crit chance";
            case CarStatToModify.TurretPelletsPerShot: return "Turret projectiles";
            case CarStatToModify.TurretDetectionRange: return "Detection range";
            case CarStatToModify.MaxVehicleHealth: return "Max durability";
            case CarStatToModify.DamageTakenMultiplier: return "Vehicle resistance";
            case CarStatToModify.VehicleThornsDamage: return "Vehicle thorns";
            case CarStatToModify.CarExplosionDamage: return "Explosion damage";
            case CarStatToModify.CarExplosionDamageRange: return "Explosion radius";
            case CarStatToModify.MaxSpeed: return "Top speed";
            case CarStatToModify.MaxReverseSpeed: return "Reverse speed";
            case CarStatToModify.LaunchAcceleration: return "Launch acceleration";
            case CarStatToModify.MinimumEnemyDamage: return "Minimum ram damage";
            case CarStatToModify.MaximumEnemyDamage: return "Maximum ram damage";
            default: return null;
        }
    }

    private void UpdateChoiceInformation()
    {
        if (itemNameText != null)
        {
            ItemTitle.Set(itemNameText, string.IsNullOrWhiteSpace(offeredItem.displayName)
                ? "Unknown Item"
                : offeredItem.displayName);
        }

        if (rarityText != null)
            rarityText.text = offeredItem.rarity.ToString();

        if (rarityText != null) switch (offeredItem.rarity)
            {
                case ItemRarity.Common:
                    rarityText.color = Color.white;
                    break;
                case ItemRarity.Rare:
                    rarityText.color = Color.blue;
                    break;
                case ItemRarity.Epic:
                    rarityText.color = Color.magenta;
                    break;
                case ItemRarity.Legendary:
                    rarityText.color = Color.yellow;
                    break;
            }

        if (descriptionText != null)
        {
            descriptionText.richText = true;
            descriptionText.text = OfferDescription(offeredItem);
        }

        if (banishCountText != null)
        {
            banishCountText.text = banishesRemaining.ToString() + " left";
        }

        if (banishButton != null)
            banishButton.interactable = banishesRemaining > 0;
    }

    // ==================================================
    // 3D PREVIEW
    // ==================================================

    private void CreatePreview()
    {
        DestroyPreview();

        if (previewImage != null)
            previewImage.gameObject.SetActive(false);

        // A 3D preview is optional. The choice menu can still be used without one.
        if (offeredItem == null || offeredItem.previewPrefab == null ||
            previewImage == null || previewCamera == null || previewRoot == null ||
            (discoveryHUD != null && previewCamera.targetTexture == null))
            return;

        previewInstance = ItemPreviewModel.Create(offeredItem.previewPrefab, previewRoot, previewLayer);

        if (discoveryHUD != null) discoveryHUD.FitPreview(previewInstance, previewCamera);
        previewCamera.cullingMask = 1 << previewLayer;
        previewCamera.enabled = true;
        previewImage.texture = previewCamera.targetTexture;
        previewImage.gameObject.SetActive(true);
    }

    private void DestroyPreview()
    {
        if (discoveryHUD != null) discoveryHUD.RestorePreview();
        if (previewInstance != null)
        {
            Destroy(previewInstance);
            previewInstance = null;
        }

        if (previewCamera != null)
            previewCamera.enabled = false;
    }

    // ==================================================
    // PLAYER CHOICES
    // ==================================================

    private bool CanResolveChoice => isOpen && !isClosing && !resolvingChoice &&
        Time.unscaledTime >= choiceReadyAt && (discoveryHUD == null || discoveryHUD.Ready);

    private void CollectCurrentItem()
    {
        if (!CanResolveChoice) return;
        resolvingChoice = true;
        try
        {
            if (CollectItem(offeredItem))
            {
                if (takeItemSound != null) AudioManager.Play2D(takeItemSound);
                ResolveChoice(HUDItemDecision.Collect);
            }
        }
        finally { resolvingChoice = false; }
    }

    private void DiscardCurrentItem()
    {
        if (!CanResolveChoice) return;
        ResolveChoice(HUDItemDecision.Discard);
    }

    private void BanishCurrentItem()
    {
        if (!CanResolveChoice) return;
        resolvingChoice = true;
        try
        {
            if (BanishItem(offeredItem)) ResolveChoice(HUDItemDecision.Banish);
        }
        finally { resolvingChoice = false; }
    }

    // ==================================================
    // CLOSE MENU
    // ==================================================

    private void ResolveChoice(HUDItemDecision decision)
    {
        ItemCrate crate = sourceCrate;

        CloseMenu(decision, () =>
        {
            if (crate != null)
                crate.CompleteChoice();
        });
    }

    private void CloseMenu(HUDItemDecision decision, Action onClosed = null)
    {
        if (!isOpen)
            return;

        isOpen = false;
        isClosing = true;
        menuSequence?.Kill();

        // Keep the game paused until the unscaled close animation finishes.
        if (choicePanel == null || !choicePanel.activeInHierarchy)
        {
            FinishClosingMenu(onClosed);
            return;
        }

        float hold = 0f;
        Transform motion = choicePanel.transform;
        Vector3 fullScale = choicePanelOpenScale;
        if (discoveryHUD != null)
        {
            if (choiceCanvasGroup != null) choiceCanvasGroup.interactable = false;
            hold = discoveryHUD.Confirm(decision, GetStackCount(offeredItem), banishesRemaining);
            motion = discoveryHUD.Motion;
            fullScale = Vector3.one;
        }
        menuSequence = DOTween.Sequence().SetUpdate(true);
        if (hold > 0f) menuSequence.AppendInterval(hold);
        menuSequence.Append(motion.DOScale(fullScale * menuStartScale, Mathf.Max(.001f, menuCloseDuration))
                .SetEase(menuCloseEase));

        if (choiceCanvasGroup != null)
        {
            menuSequence.Join(
                choiceCanvasGroup
                    .DOFade(0f, menuCloseDuration)
                    .SetEase(Ease.InQuad));
        }

        menuSequence.OnComplete(() =>
        {
            if (choicePanel != null)
            {
                choicePanel.SetActive(false);
                choicePanel.transform.localScale = choicePanelOpenScale;
                if (discoveryHUD != null) discoveryHUD.Motion.localScale = Vector3.one;
            }

            if (choiceCanvasGroup != null)
                choiceCanvasGroup.alpha = 1f;

            FinishClosingMenu(onClosed);
        });
    }

    private void FinishClosingMenu(Action onClosed)
    {
        isClosing = false;
        DestroyPreview();

        if (choiceCanvasGroup != null)
        {
            choiceCanvasGroup.interactable = true;
            choiceCanvasGroup.blocksRaycasts = true;
            choiceCanvasGroup.alpha = 1f;
        }

        RestoreGameState();

        offeredItem = null;
        sourceCrate = null;

        onClosed?.Invoke();
    }

    private void RestoreGameState()
    {
        if (!hasSavedGameState)
            return;

        Time.timeScale = previousTimeScale;
        Cursor.lockState = previousCursorLockState;
        Cursor.visible = previousCursorVisibility;
        hasSavedGameState = false;
    }

    // ==================================================
    // FUTURE ITEM INTERACTIONS
    // ==================================================

    public void ReportHit(
        GameObject target,
        float damage,
        int criticalHits)
    {
        OnItemHit?.Invoke(target, damage, criticalHits);
    }

    public void ReportKill(GameObject target)
    {
        if (target == null)
            return;

        totalEnemiesKilled++;
        CountHelicopterKill();
        CountKitchenKill();

        if (vampireBatStacks > 0 && itemHealth != null)
            itemHealth.Heal(vampireBatHealPerStack * vampireBatStacks);

        if (GetStacksByName("Cauldron") > 0)
        {
            cauldronEnemiesKilled++;
            UpdateCauldronBonus();
        }

        OnItemKill?.Invoke(target);
    }

    private void UpdateCauldronBonus()
    {
        if (playerStats == null)
            return;

        int cauldronStacks = GetStacksByName("Cauldron");

        if (cauldronStacks <= 0)
            return;

        int killsRequired = Mathf.Max(1, cauldronKillsPerHealth);

        int milestonesReached = cauldronEnemiesKilled / killsRequired;

        int totalEarnedHealth = milestonesReached * cauldronStacks * 4;

        int healthToAdd = totalEarnedHealth - cauldronBonusHealthGranted;

        if (healthToAdd <= 0)
            return;

        float currentMaxHealth =
            GetStatValue(PlayerStatToModify.MaxHealth, "Cauldron");

        SetStatValue(
            PlayerStatToModify.MaxHealth,
            currentMaxHealth + healthToAdd);

        cauldronBonusHealthGranted = totalEarnedHealth;
        CauldronHealthGranted?.Invoke(healthToAdd);
    }


    // ==================================================
    // LEVEL-UP REWARD STAT ACCESS
    // ==================================================

    public bool TryGetPlayerStatValue(
        PlayerStatToModify stat,
        out float value)
    {
        value = 0f;

        if (playerStats == null || stat == PlayerStatToModify.None || !RunChallenge.Allows(stat))
            return false;

        value = GetStatValue(stat, string.Empty);
        return true;
    }

    public bool TryAddPlayerStat(
        PlayerStatToModify stat,
        float amount)
    {
        if (!TryGetPlayerStatValue(stat, out float currentValue))
            return false;

        // A trade or flat XP reward may be the first change to this weapon.
        if (stat == PlayerStatToModify.GunDamagePerPellet) PlayerModifiers(stat, currentValue);
        SetStatValue(stat, currentValue + amount);
        return true;
    }

    public bool TryGetCarStatValue(
        CarStatToModify stat,
        out float value)
    {
        value = 0f;

        if (RunChallenge.OnFoot || carStats == null || stat == CarStatToModify.None ||
            (UsesRiderGun && IsTurretStat(stat)))
            return false;

        value = GetCarStatValue(stat);
        return true;
    }

    public bool TryAddCarStat(
        CarStatToModify stat,
        float amount)
    {
        if (!TryGetCarStatValue(stat, out float currentValue))
            return false;

        if (stat == CarStatToModify.TurretDamagePerShot) CarModifiers(stat, currentValue);
        SetCarStatValue(stat, currentValue + amount);
        return true;
    }


    // ==================================================
    // CLEANUP
    // ==================================================

    private void OnDestroy()
    {
        if (zoneRing != null) Destroy(zoneRing);
        if (ringMesh != null) Destroy(ringMesh);
        if (collectButton != null)
            collectButton.onClick.RemoveListener(CollectCurrentItem);

        if (discardButton != null)
            discardButton.onClick.RemoveListener(DiscardCurrentItem);

        if (banishButton != null)
            banishButton.onClick.RemoveListener(BanishCurrentItem);

        CloseForRunEnd();
    }

    internal void CloseForRunEnd()
    {
        menuSequence?.Kill();
        isOpen = false;
        isClosing = false;
        RestoreGameState();
        DestroyPreview();
        if (discoveryHUD != null && choicePanel != null) choicePanel.SetActive(false);
    }



    public bool TryGetRarityDropChance(
        ItemRarity targetRarity,
        float luck,
        out float chance)
    {
        chance = 0f;

        float totalWeight = 0f;
        float targetWeight = 0f;

        for (int i = 0; i <= (int)ItemRarity.Legendary; i++)
        {
            ItemRarity rarity = (ItemRarity)i;
            bool hasEligibleItem = false;

            foreach (ItemDefinition item in ItemPool)
            {
                if (item != null &&
                    item.rarity == rarity &&
                    CanAcquire(item))
                {
                    hasEligibleItem = true;
                    break;
                }
            }

            if (!hasEligibleItem)
                continue;

            float baseWeight = GetRarityWeight(rarity);

            float multiplier =
                1f + Mathf.Max(0f, luck) * i *
                luckWeightPerPointPerTier;

            float weight = Mathf.Max(0f, baseWeight * multiplier);

            totalWeight += weight;

            if (rarity == targetRarity)
                targetWeight = weight;
        }

        if (totalWeight <= 0f)
            return false;

        chance = targetWeight / totalWeight * 100f;
        return true;
    }



}
