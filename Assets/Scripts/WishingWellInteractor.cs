using UnityEngine;

[DisallowMultipleComponent]
public sealed class WishingWellInteractor : MonoBehaviour, IWorldInteraction
{
    [Header("Reward"), Min(0f)] public float LuckPerLevel = 3f;

    [Header("Player References")]
    [SerializeField] private PlayerVehicleInteractor vehicleInteractor;
    [SerializeField] private PlayerLevelSystem levelSystem;
    [SerializeField] private PlayerStats playerStats;
    [SerializeField] private PlayerInventory inventory;
    [SerializeField] private WorldInteractionPrompt prompt;
    [SerializeField] private KeyCode interactKey = KeyCode.F;

    private WishingWell currentWell;
    private float lastLuck, lastGain;
    private bool lastCanSpend, oddsDirty = true;

    private void Awake()
    {
        GameInput.RegisterLegacyDefault(GameAction.WorldInteract, GameInput.PrimaryKey(GameAction.WorldInteract));
        if (vehicleInteractor == null) vehicleInteractor = GetComponent<PlayerVehicleInteractor>();
        if (levelSystem == null) levelSystem = GetComponent<PlayerLevelSystem>();
        if (playerStats == null) playerStats = GetComponent<PlayerStats>();
        if (inventory == null) inventory = GetComponentInParent<PlayerInventory>();
    }

    private void OnEnable()
    {
        if (inventory != null) inventory.InventoryChanged += InvalidateOdds;
        oddsDirty = true;
    }

    private void OnDisable()
    {
        if (inventory != null) inventory.InventoryChanged -= InvalidateOdds;
        currentWell = null;
    }

    private void InvalidateOdds() => oddsDirty = true;

    private void Update()
    {
        if (Time.timeScale <= 0f || RunDeathSequence.Active) return;
        Vector3 position = GetInteractionPosition();
        currentWell = FindClosestWell(position);
        if (currentWell == null) return;
        if (prompt != null && prompt.isActiveAndEnabled) prompt.Offer(this, (currentWell.InteractionPosition - position).sqrMagnitude, GameInput.PrimaryKey(GameAction.WorldInteract));
        else PresentInteraction(null, false, GameInput.Down(GameAction.WorldInteract));
    }

    private Vector3 GetInteractionPosition()
    {
        if (vehicleInteractor != null &&
            vehicleInteractor.IsInVehicle &&
            vehicleInteractor.currentCarController != null)
        {
            return vehicleInteractor
                .currentCarController
                .transform.position;
        }

        return transform.position;
    }

    // ==========================================
    // CLOSEST WELL
    // ==========================================

    private WishingWell FindClosestWell(Vector3 position)
    {
        WishingWell closest = null;
        float closestDistanceSquared = float.PositiveInfinity;

        var wells = WishingWell.ActiveWells;

        for (int i = 0; i < wells.Count; i++)
        {
            WishingWell well = wells[i];

            if (well == null || !well.isActiveAndEnabled)
                continue;

            Vector3 offset = well.InteractionPosition - position;
            float distanceSquared = offset.sqrMagnitude;

            float rangeSquared =
                well.InteractionDistance * well.InteractionDistance;

            if (distanceSquared > rangeSquared)
                continue;

            if (distanceSquared >= closestDistanceSquared)
                continue;

            closestDistanceSquared = distanceSquared;
            closest = well;
        }

        return closest;
    }

    // ==========================================
    // INTERACTION
    // ==========================================

    private void TryInteract(
        WishingWell well,
        Vector3 sourcePosition)
    {
        if (well == null ||
            levelSystem == null ||
            playerStats == null)
        {
            return;
        }

        if (levelSystem.BankedLevels <= 0)
            return;

        if (!levelSystem.TrySpendLevels(1))
            return;

        playerStats.itemLuck += LuckPerLevel;

        well.PlayTransfer(sourcePosition);
    }

    public void PresentInteraction(WorldInteractionPrompt view, bool newlySelected, bool pressed)
    {
        if (currentWell == null || playerStats == null || levelSystem == null) return;
        if (pressed) TryInteract(currentWell, GetInteractionPosition());
        if (view == null) return;

        float luck = playerStats.itemLuck;
        bool canSpend = levelSystem.BankedLevels > 0;
        if (!newlySelected && !oddsDirty && luck == lastLuck && lastGain == LuckPerLevel && canSpend == lastCanSpend)
            return;
        lastLuck = luck;
        lastGain = LuckPerLevel;
        lastCanSpend = canSpend;
        oddsDirty = false;

        view.Configure("Wishin' Well", $"+{LuckPerLevel:0.##} luck", SalvageMenuLayout.Gold,
            canSpend ? "Spend 1 banked level" : "Requires 1 banked level", GameInput.PrimaryKey(GameAction.WorldInteract), canSpend);
        string epic = DropChance(ItemRarity.Epic, luck);
        string legendary = DropChance(ItemRarity.Legendary, luck);
        view.Rows(epic != null ? "<color=#BFA0FF>Epic drops</color>" : legendary != null ? "<color=#FFCA55>Legendary drops</color>" : "", epic ?? legendary,
            epic != null && legendary != null ? "<color=#FFCA55>Legendary drops</color>" : "", epic != null ? legendary : "");
    }

    private string DropChance(ItemRarity rarity, float luck)
    {
        if (inventory == null || !inventory.TryGetRarityDropChance(rarity, luck, out float before) ||
            !inventory.TryGetRarityDropChance(rarity, luck + LuckPerLevel, out float after)) return null;
        return WorldInteractionPrompt.Change(before, after, "0.0");
    }
}
