using System;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using static SalvageMenuLayout;

internal sealed class ChallengeMenuView
{
    private readonly SalvageMenuLayout ui;
    private readonly ChallengesCanvas view;
    private readonly ChallengesCanvas.Entry[] challenges;
    private readonly bool[] cleared;
    private int current;

    internal ChallengeMenuView(SalvageMenuLayout layout, ChallengeId active, Action<ChallengeId> confirm, Action cancel)
    {
        ui = layout;
        view = ui.Begin(ui.Screens.challenges);
        // Keep the authored row positions fixed when reward tuning changes the order.
        challenges = view.entries.OrderBy(e => e.reward).ToArray();
        cleared = new bool[challenges.Length];
        int completed = 0;
        for (int i = 0; i < challenges.Length; i++)
        {
            int index = i;
            var slot = view.entries[i];
            var entry = challenges[i];
            bool done = RunChallenge.Cleared(entry.id);
            cleared[i] = done;
            if (done)
            {
                completed++;
                var frame = (HUDPanel)slot.row.targetGraphic;
                frame.borderThickness = view.clearedThickness;
                frame.accents = HUDPanel.CornerAccents.All;
            }
            slot.row.Caption.text = entry.title;
            slot.payout.text = done ? "CLEARED" : $"+{entry.reward} VS";
            slot.payout.color = done ? view.clearedAccent : Gold;
            ui.Bind(slot.row, () => Preview(index));
            if (entry.id == active) current = i;
        }

        int count = challenges.Length;
        int target = Mathf.Max(0, count - 3);
        view.progress.text = $"{completed} of {count} CLEARED";
        view.milestone.text = $"Clear {target} of {count} to unlock custom map generation controls.";
        ui.Bind(view.confirm, () => confirm(challenges[current].id));
        ui.Bind(view.back, cancel);
        Preview(current);
        view.entries[current].row.Select();
    }

    private void Preview(int index)
    {
        current = index;
        for (int i = 0; i < view.entries.Length; i++)
        {
            var row = view.entries[i].row;
            if (cleared[i])
            {
                row.SetPalette(i == index ? Brass : view.clearedFill, i == index ? Gold : view.clearedBorder, view.clearedAccent);
                view.entries[i].payout.color = i == index ? Paper : view.clearedAccent;
            }
            else
                row.SetPalette(i == index ? Brass : Surface, i == index ? Gold : Edge);
        }

        var entry = challenges[index];
        bool done = cleared[index];
        view.title.text = entry.title;
        view.rules.text = entry.rules;
        view.reward.text = $"+{entry.reward} VS Tokens" + (done ? "   (Claimed)" : "");
        view.reward.color = done ? view.clearedAccent : Gold;
        ui.Wire(view.entries.Length, null, view.entries[index].row);
        var nav = view.confirm.navigation;
        nav.selectOnUp = view.entries[index].row;
        nav.selectOnLeft = view.back;
        nav.selectOnRight = null;
        view.confirm.navigation = nav;
        nav = view.back.navigation;
        nav.selectOnRight = view.confirm;
        nav.selectOnUp = view.entries[view.entries.Length - 1].row;
        view.back.navigation = nav;
    }

    internal void Tick(float dt)
    {
        ui.Animate(dt);
        var focus = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        for (int i = 0; i < view.entries.Length; i++)
            if (view.entries[i].row.gameObject == focus && current != i) Preview(i);
    }

    internal void StepFocus(int direction) => ui.StepFocus(direction);
    internal void Dispose() => ui.Dispose();
}
