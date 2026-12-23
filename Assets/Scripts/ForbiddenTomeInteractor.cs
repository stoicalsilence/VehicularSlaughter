using UnityEngine;

[DisallowMultipleComponent]
public sealed class ForbiddenTomeInteractor : MonoBehaviour, IWorldInteraction
{
    [Header("Player References")]
    [SerializeField] private PlayerVehicleInteractor vehicleInteractor;
    [SerializeField] private PlayerStats playerStats;
    [SerializeField] private WorldInteractionPrompt prompt;
    [SerializeField] private KeyCode interactKey = KeyCode.F;

    private static readonly Color TomeAccent = new Color32(198, 169, 225, 255);
    private ForbiddenTome currentTome, shownTome;
    private float lastXP, lastDifficulty, lastXPGain, lastRisk;
    private bool lastAvailable;

    private void Awake()
    {
        GameInput.RegisterLegacyDefault(GameAction.WorldInteract, GameInput.PrimaryKey(GameAction.WorldInteract));
        if (vehicleInteractor == null) vehicleInteractor = GetComponent<PlayerVehicleInteractor>();
        if (playerStats == null) playerStats = GetComponent<PlayerStats>();
    }

    private void Update()
    {
        if (Time.timeScale <= 0f || RunDeathSequence.Active || playerStats == null) return;
        Vector3 position = GetInteractionPosition();
        currentTome = FindClosestTome(position);
        if (currentTome == null) return;
        if (prompt != null && prompt.isActiveAndEnabled) prompt.Offer(this, (currentTome.InteractionPosition - position).sqrMagnitude, GameInput.PrimaryKey(GameAction.WorldInteract));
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
    // CLOSEST TOME
    // ==========================================

    private ForbiddenTome FindClosestTome(
        Vector3 position)
    {
        ForbiddenTome closest = null;

        float closestDistanceSquared =
            float.PositiveInfinity;

        var tomes = ForbiddenTome.ActiveTomes;

        for (int i = 0; i < tomes.Count; i++)
        {
            ForbiddenTome tome = tomes[i];

            if (tome == null || !tome.isActiveAndEnabled)
                continue;

            Vector3 offset =
                tome.InteractionPosition - position;

            float distanceSquared =
                offset.sqrMagnitude;

            float rangeSquared =
                tome.InteractionDistance *
                tome.InteractionDistance;

            if (distanceSquared > rangeSquared)
                continue;

            if (distanceSquared >= closestDistanceSquared)
                continue;

            closestDistanceSquared = distanceSquared;
            closest = tome;
        }

        return closest;
    }

    public void PresentInteraction(WorldInteractionPrompt view, bool newlySelected, bool pressed)
    {
        var tome = currentTome;
        if (tome == null) return;
        if (tome.CanActivate && pressed) tome.TryActivate(playerStats);
        if (view == null) return;

        bool available = tome.CanActivate;
        float xp = playerStats.xpGain, difficulty = playerStats.difficulty;
        if (!newlySelected && tome == shownTome && available == lastAvailable && xp == lastXP &&
            difficulty == lastDifficulty && tome.XPGainIncrease == lastXPGain && tome.DifficultyIncrease == lastRisk)
            return;
        shownTome = tome;
        lastAvailable = available;
        lastXP = xp;
        lastDifficulty = difficulty;
        lastXPGain = tome.XPGainIncrease;
        lastRisk = tome.DifficultyIncrease;

        view.Configure("Forbidden Tome", "", TomeAccent, available ? "Read the tome" : "<color=#FF7777>Already read</color>", GameInput.PrimaryKey(GameAction.WorldInteract), available);
        if (available)
            view.Rows("XP gain", WorldInteractionPrompt.Change(xp * RunChallenge.XPRate * 100f, (xp + lastXPGain) * RunChallenge.XPRate * 100f, "0.#"),
                "Difficulty", WorldInteractionPrompt.Change(difficulty * 100f, (difficulty + lastRisk) * 100f, "0.#", true));
        else
            view.Rows("", "", "", "");
    }
}
