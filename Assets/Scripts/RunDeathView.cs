using UnityEngine;

internal sealed class RunDeathView
{
    private bool inBuild;
    private readonly RunDeathSequence owner;
    private readonly SalvageMenuLayout ui;
    private readonly RunReport report;
    private readonly DeathSignal signal;
    private readonly RunBuildDetails build;
    private RectTransform progress, timeline;
    private float reveal;
    private bool shownSummary;

    internal RunDeathView(RunDeathSequence owner, SalvageMenuLayout ui, RunReport report)
    {
        this.owner = owner;
        this.ui = ui;
        this.report = report;
        ui.Open();
        signal = new DeathSignal(ui);
        build = new RunBuildDetails(ui, report, "Back to report", () => Summary(true));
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
        progress.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
            timeline.rect.width * Fraction * (1f - Mathf.Pow(1f - reveal, 3f)));
    }

    private RunTokenPayout payout;
    internal void BeginCashOut(AudioSource sound, AudioClip victory)
    {
        payout = new RunTokenPayout(ui, report, sound, victory);
    }

    internal bool CashOutFrame(float dt)
    {
        ui.Animate(dt);
        return payout.Advance(dt);
    }

    internal void Overview()
    {
        Summary(false);
    }

    private void Summary(bool focusBuild)
    {
        inBuild = false;
        var view = ui.Begin(ui.Screens.report);
        if (report.Won) view.title.text = "Last stand";
        view.elapsed.text = RunReport.Clock(report.Elapsed);
        progress = view.progress;
        timeline = view.timeline;
        reveal = shownSummary ? 1f : 0f;
        shownSummary = true;
        SetProgress();
        view.target.text = report.Duration > 0 ? RunReport.Clock(report.Duration) : "";
        if (report.Duration > 0 && report.Elapsed > report.Duration)
            view.target.text += "   OVERTIME +" + RunReport.Clock(report.Elapsed - report.Duration);
        view.kills.text = report.Kills.ToString("N0");
        view.level.text = report.Level.ToString();
        view.stacks.text = report.TotalStacks.ToString();
        view.tarot.text = report.Tarot.Count.ToString();
        view.balance.text = "VS Tokens    " + report.BalanceBefore.ToString("N0") + "  ->  " + report.BalanceAfter.ToString("N0");
        view.payout.text = "+" + report.KillTokens + " from kills" + (report.Won ? $", +{VSTokens.VictoryBonus} boss" : "") +
            (report.ChallengeBonus > 0 ? $", +{report.ChallengeBonus} challenge" : "");
        ui.Bind(view.retry, () => owner.Leave(false));
        ui.Bind(view.details, OpenBuild);
        ui.Bind(view.mainMenu, () => owner.Leave(true));
        ui.Wire(0, focusBuild ? view.details : view.retry);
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
