using TMPro;
using UnityEngine;

internal sealed class FirstRunHints : MonoBehaviour
{
    internal const string SeenKey = "VS.FirstRunStarted";

    // Keep the old first-run flag separate from individual completed actions.
    [System.Flags]
    internal enum Tip
    {
        None = 0, Enter = 2, Collect = 4, Fountain = 8, Radio = 16,
        Mark = 32, Park = 64, Survive = 128,
        All = Enter | Collect | Fountain | Radio | Mark | Park | Survive
    }

    private HordeManager run;
    private PlayerVehicleInteractor vehicle;
    private PlayerLevelSystem levels;
    private RectTransform card;
    private Vector2 origin;
    private CanvasGroup group;
    private TextMeshProUGUI label;
    private Tip completed, shown;
    private float cardAge;
    private float survivalTipSeconds;
    private bool previousVehicleState;
    private int bindingVersion = -1;

    internal static void TryStart(HordeManager run, Transform player, PlayerLevelSystem levels, TMP_Text timer)
    {
        if (timer == null) return;
        int saved = PlayerPrefs.GetInt(SeenKey);
        // Returning players already went through the old introduction.
        Tip completed = saved == 1 ? Tip.Enter | Tip.Collect | Tip.Fountain | Tip.Radio | Tip.Survive : (Tip)saved;
        if (completed == Tip.All) return;
        var canvas = timer.GetComponentInParent<Canvas>();
        if (canvas == null) return;
        var hints = run.gameObject.AddComponent<FirstRunHints>();
        hints.run = run;
        hints.completed = completed;
        hints.vehicle = player.GetComponentInParent<PlayerVehicleInteractor>();
        hints.levels = levels;
        hints.card = Instantiate(HudWidgets.Current.hint, canvas.transform, false).rectTransform;
        hints.origin = hints.card.anchoredPosition;
        hints.group = hints.card.GetComponent<CanvasGroup>();
        hints.group.alpha = 0f;
        hints.label = hints.card.GetComponentInChildren<TextMeshProUGUI>();
    }

    internal static void Complete(Tip tip)
    {
        var manager = HordeManager.Instance;
        if (manager != null && manager.TryGetComponent(out FirstRunHints hints)) hints.Finish(tip);
    }

    private bool Done(Tip tip) => (completed & tip) == tip;

    private void Finish(Tip tip)
    {
        if (Done(tip)) return;
        completed |= tip;
        PlayerPrefs.SetInt(SeenKey, (int)completed);
    }

    private Tip NextTip(bool driving)
    {
        if (driving && !Done(Tip.Park) && run.CapturingBuddy &&
            vehicle.currentCarController != null && vehicle.currentCarController.PlayerDrivingEnabled &&
            !vehicle.currentCarController.IsParkingBrakeEngaged) return Tip.Park;

        var car = run.TarotVehicle;
        bool canMark = car != null && !car.IsVehicleWrecked && !car.IsEmpDisabled;
        if (!Done(Tip.Mark) && run.ElapsedSeconds >= 180f && canMark) return Tip.Mark;
        if (!Done(Tip.Radio) && !driving && run.ElapsedSeconds >= 120f) return Tip.Radio;
        if (!Done(Tip.Enter) && car != null && !car.IsVehicleWrecked) return Tip.Enter;
        if (!Done(Tip.Collect) && levels != null) return Tip.Collect;
        if (!Done(Tip.Fountain) && levels != null && levels.BankedLevels > 0) return Tip.Fountain;
        if (Done(Tip.Fountain) && !Done(Tip.Survive)) return Tip.Survive;
        return Tip.None;
    }

    private void LateUpdate()
    {
        if (run.BossEncounterStarted) Finish(Tip.Survive);
        if (!run.IsRunning || run.BossEncounterStarted || Done(Tip.All)) { Destroy(this); return; }

        bool driving = vehicle != null && vehicle.IsInVehicle;
        if (driving) Finish(Tip.Enter);
        if (levels != null && (levels.CurrentXP > 0f || levels.TotalLevelsEarned > 0)) Finish(Tip.Collect);
        if (Time.timeScale <= 0f || run.ElapsedSeconds < 1.5f) { group.alpha = 0f; return; }

        Tip next = NextTip(driving);
        if (next == Tip.Survive)
        {
            survivalTipSeconds += Time.deltaTime;
            if (survivalTipSeconds >= 60f)
            {
                Finish(Tip.Survive);
                next = Tip.None;
            }
        }
        if (next != shown || bindingVersion != GameInput.Version || previousVehicleState != driving)
        {
            if (shown == Tip.None) cardAge = 0f;
            shown = next;
            label.text = Prompt(next, driving);
            bindingVersion = GameInput.Version;
            previousVehicleState = driving;
        }

        if (shown == Tip.None) { group.alpha = 0f; return; }
        cardAge += Time.deltaTime;
        float slide = RunOptions.ReducedMotion ? 1f : Mathf.SmoothStep(0f, 1f, cardAge / .3f);
        group.alpha = slide;
        card.anchoredPosition = origin + Vector2.left * ((1f - slide) * 12f);
    }

    private string Prompt(Tip tip, bool driving)
    {
        switch (tip)
        {
            case Tip.Enter: return $"<b>[{GameInput.Display(GameAction.EnterExitVehicle)}]  Enter your vehicle</b>\nYour turret fires automatically.";
            case Tip.Collect: return "Collect XP from destroyed enemies.";
            case Tip.Fountain: return "Spend banked levels at an XP fountain to improve your stats.";
            case Tip.Radio: return $"<b>[{GameInput.Display(GameAction.Radio)}]  Open the radio</b>\n" +
                (RunChallenge.OnFoot ? "Call an airstrike." : "Call an airstrike or respawn your car.");
            case Tip.Mark: return $"<b>[{GameInput.Display(driving ? GameAction.VehicleMark : GameAction.MarkTarget)}]  Mark a turret target</b>\nTap to mark. Hold to preview, then release.";
            case Tip.Park: return $"<b>[{GameInput.Display(GameAction.ParkingBrake)}]  Parking brake</b>\nLock your car in place.";
            case Tip.Survive: return $"Survive {run.RunDurationSeconds / 60f:0.#} minutes to summon the final boss.";
            default: return "";
        }
    }

    private void OnDestroy()
    {
        if (card != null) Destroy(card.gameObject);
    }
}
