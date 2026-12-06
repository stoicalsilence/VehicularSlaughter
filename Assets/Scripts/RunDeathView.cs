using TMPro;
using UnityEngine;
using static SalvageMenuLayout;

internal sealed class RunDeathView
{
    private bool inBuild;
    private readonly RunDeathSequence owner;
    private readonly SalvageMenuLayout ui;
    private readonly RunReport report;
    private readonly DeathSignal signal;
    private readonly RunBuildDetails build;
    private RectTransform progress;
    private float reveal;
    private bool shownSummary;

    internal RunDeathView(RunDeathSequence owner, SalvageMenuLayout ui, RunReport report)
    {
        this.owner = owner;
        this.ui = ui;
        this.report = report;
        ui.Open();
        signal = new DeathSignal(ui);
        build = new RunBuildDetails(ui, report, "Back to report", () => Summary(true), "Retry", () => owner.Leave(false));
    }

    internal void Impact(float t) => signal.Animate(t);

    internal void Animate(float dt)
    {
        ui.Animate(dt);
        if (inBuild) { build.ReadScrollKeys(); return; }
        if (reveal >= 1f || progress == null) return;
        reveal = Mathf.Min(1f, reveal + dt / .55f);
        SetProgress();
    }

    private float Fraction => report.Duration > 0f ? Mathf.Clamp01(report.Elapsed / report.Duration) : 0f;

    private void SetProgress()
    {
        progress.sizeDelta = new Vector2(844f * Fraction * (1f - Mathf.Pow(1f - reveal, 3f)), 8);
    }

    private RunTokenPayout payout;
    internal void BeginCashOut(AudioSource sound, AudioClip victory)
    {
        signal.Finish();
        payout = new RunTokenPayout(ui, report, sound, victory);
    }

    internal bool CashOutFrame(float dt)
    {
        ui.Animate(dt);
        return payout.Advance(dt);
    }

    internal void Overview()
    {
        signal.Finish();
        Summary(false);
    }

    private void Summary(bool focusBuild)
    {
        inBuild = false;
        ui.Begin(912, 518);
        var r = Plate(ui.Sheet, "Death report", 0, 0, 912, 518, Ink, Edge, Rust, 21).rectTransform;
        Block(r, "Signal", 34, 32, 27, 3, Rust);
        ui.Label(r, "RUN REPORT", 73, 16, 300, 34, 17, Rust, true).characterSpacing = 9;
        var title = ui.Label(r, report.Won ? "Last stand" : "You died", 30, 50, 447, 85, 69, Paper, true);
        title.fontStyle = FontStyles.Italic;
        ui.Label(r, "TIME SURVIVED", 487, 19, 391, 30, 17, Muted, true, TextAlignmentOptions.MidlineRight);
        ui.Label(r, RunReport.Clock(report.Elapsed), 490, 47, 389, 86, 62, Gold, true, TextAlignmentOptions.MidlineRight);
        Block(r, "Run timeline", 34, 154, 844, 8, Edge);
        progress = Block(r, "Survival progress", 34, 154, 0, 8, Gold).rectTransform;
        reveal = shownSummary ? 1f : 0f;
        shownSummary = true;
        SetProgress();
        ui.Label(r, "00:00", 34, 169, 200, 30, 18, Muted);
        if (report.Duration > 0)
        {
            string target = RunReport.Clock(report.Duration);
            if (report.Elapsed > report.Duration) target += "   /   OVERTIME +" + RunReport.Clock(report.Elapsed - report.Duration);
            ui.Label(r, target, 389, 169, 489, 30, 18, Muted, false, TextAlignmentOptions.MidlineRight);
        }
        Stat(r, 34, 246, "ENEMIES DESTROYED", report.Kills.ToString("N0"));
        Stat(r, 291, 171, "LEVEL", report.Level.ToString());
        Stat(r, 473, 194, "ITEMS COLLECTED", report.TotalStacks.ToString());
        Stat(r, 678, 200, "TAROT DRAWN", report.Tarot.Count.ToString());
        VSTokens.Icon(r, 36, 357, 33);
        ui.Label(r, "VS Tokens    " + report.BalanceBefore.ToString("N0") + "  ->  " + report.BalanceAfter.ToString("N0"),
            82, 350, 488, 47, 24, Gold, true);
        ui.Label(r, report.Won ? "+" + report.KillTokens + " from kills   /   +10 boss" : "+" + report.KillTokens + " from kills",
            510, 350, 366, 47, 20, Muted, false, TextAlignmentOptions.MidlineRight);
        var retry = ui.Key(r, "Retry", 34, 408, 323, 61, () => owner.Leave(false), Brass, Gold);
        var details = ui.Key(r, "Build Details", 369, 408, 293, 61, OpenBuild, Surface, Edge);
        ui.Key(r, "Main Menu", 674, 408, 204, 61, () => owner.Leave(true), Surface, Edge);
        ui.Wire(0, focusBuild ? details : retry);
    }

    private void Stat(RectTransform parent, float x, float width, string label, string value)
    {
        var tile = Plate(parent, label, x, 229, width, 117, Surface, Edge, Edge, 7).rectTransform;
        ui.Label(tile, label, 15, 13, width - 30, 27, 16, Muted, true);
        Fit(ui.Label(tile, value, 14, 43, width - 28, 63, 48, Paper, true), 23);
    }

    private static void Fit(TextMeshProUGUI label, float min)
    {
        label.enableAutoSizing = true;
        label.fontSizeMax = label.fontSize;
        label.fontSizeMin = min;
        label.overflowMode = TextOverflowModes.Ellipsis;
    }

    private void OpenBuild()
    {
        inBuild = true;
        build.Open();
    }

    internal void Back()
    {
        if (inBuild) Summary(true);
    }

    internal void StepFocus(int direction) => ui.StepFocus(direction);
    internal void Dispose() => ui.Dispose();
}
