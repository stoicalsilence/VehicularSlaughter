using TMPro;
using UnityEngine;
using static SalvageMenuLayout;

internal sealed class FirstRunHints : MonoBehaviour
{
    internal const string SeenKey = "VS.FirstRunStarted";
    private const float Duration = 4.55f;
    private HordeManager run;
    private PlayerVehicleInteractor vehicle;
    private PlayerLevelSystem levels;
    private RectTransform card;
    private CanvasGroup group;
    private TextMeshProUGUI label;
    private int shown = -1;
    private float cardAge;
    private bool entered, spent, radioShown;
    private bool markingHint, previousVehicleState;
    private int bindingVersion = -1;

    internal static void TryStart(HordeManager run, Transform player, PlayerLevelSystem levels, TMP_Text timer)
    {
        if (PlayerPrefs.GetInt(SeenKey) != 0 || timer == null) return;
        var canvas = timer.GetComponentInParent<Canvas>();
        if (canvas == null) return;
        PlayerPrefs.SetInt(SeenKey, 1);
        PlayerPrefs.Save();
        var hints = run.gameObject.AddComponent<FirstRunHints>();
        hints.run = run;
        hints.vehicle = player.GetComponentInParent<PlayerVehicleInteractor>();
        hints.levels = levels;
        hints.card = Plate((RectTransform)canvas.transform, "First run hint", 0, 0, 464, 76, Ink, Edge, Gold).rectTransform;
        hints.group = hints.card.gameObject.AddComponent<CanvasGroup>();
        hints.group.blocksRaycasts = hints.group.interactable = false;
        hints.group.alpha = 0f;
        hints.label = Box(hints.card, "Hint", 18, 3, 428, 70).gameObject.AddComponent<TextMeshProUGUI>();
        hints.label.font = timer.font;
        hints.label.fontSize = 23f;
        hints.label.enableAutoSizing = true;
        hints.label.fontSizeMin = 16f;
        hints.label.fontSizeMax = 23f;
        hints.label.color = Paper;
        hints.label.alignment = TextAlignmentOptions.MidlineLeft;
        hints.label.raycastTarget = false;
    }

    internal static void FountainUsed(PlayerLevelSystem player)
    {
        var manager = HordeManager.Instance;
        if (manager == null) return;
        var hints = manager.GetComponent<FirstRunHints>();
        if (hints != null && hints.levels == player) hints.spent = true;
    }

    private void Update()
    {
        if (!run.IsRunning || run.BossEncounterStarted) { Destroy(this); return; }
        entered |= vehicle != null && vehicle.IsInVehicle;
        if (Time.timeScale <= 0f || run.ElapsedSeconds < 1.5f) { group.alpha = 0f; return; }
        int next = spent ? 3 : levels != null && levels.TotalLevelsEarned >= 1 ? 2 : entered ? 1 : 0;
        if (next > shown && (!radioShown || cardAge >= Duration))
        {
            shown = next;
            cardAge = 0f;
            markingHint = false;
            switch (next)
            {
                case 0: label.text = "<b>[" + GameInput.Display(GameAction.EnterExitVehicle) + "]  Enter your vehicle</b>\nYour turret fires automatically."; break;
                case 1: label.text = "Collect XP from destroyed enemies."; break;
                case 2: label.text = "Spend banked levels at an XP fountain to improve your stats. They will appear periodically."; break;
                case 3: label.text = "Survive " + (run.RunDurationSeconds / 60f).ToString("0.#") + " minutes to summon the final boss."; break;
            }
        }
        else if (!radioShown && run.ElapsedSeconds >= 120f && cardAge >= Duration)
        {
            radioShown = true;
            markingHint = false;
            cardAge = 0f;
            label.text = "You can use the Radio to respawn your car or call in airstrikes.";
        }
        else if (run.ElapsedSeconds >= 180f && cardAge >= Duration)
        {
            cardAge = 0f;
            markingHint = true;
            label.text = MarkingText();
        }
        bool inVehicle = vehicle != null && vehicle.IsInVehicle;
        if (bindingVersion != GameInput.Version || previousVehicleState != inVehicle)
        {
            if (markingHint) label.text = MarkingText();
            else if (shown == 0 && !radioShown)
                label.text = "<b>[" + GameInput.Display(GameAction.EnterExitVehicle) + "]  Enter your vehicle</b>\nYour turret fires automatically.";
            bindingVersion = GameInput.Version;
            previousVehicleState = inVehicle;
        }
        cardAge += Time.deltaTime;
        float slide = Mathf.SmoothStep(0f, 1f, cardAge / .3f);
        group.alpha = slide * (1f - Mathf.InverseLerp(4.2f, Duration, cardAge));
        card.anchoredPosition = new Vector2(12f - (1f - slide) * 12f, -70f);
        if (shown == 3 && radioShown && cardAge >= Duration) Destroy(this);
    }

    private string MarkingText() => "Press " + GameInput.Display(vehicle != null && vehicle.IsInVehicle
        ? GameAction.VehicleMark : GameAction.MarkTarget) + " to mark targets for your car.";

    private void OnDestroy()
    {
        if (card != null) Destroy(card.gameObject);
    }
}
