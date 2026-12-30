using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SalvageMenuLayout;

internal sealed class LoadoutMenuView
{
    private readonly SalvageMenuLayout ui;
    private readonly LoadoutCatalog catalog;
    private readonly Action launch;
    private readonly List<LoadoutItem>[] choices = new List<LoadoutItem>[3];
    private readonly LoadoutItem[] equipped = new LoadoutItem[3];
    private readonly SalvageMenuButton[] slots;
    private readonly TextMeshProUGUI[] captions = new TextMeshProUGUI[3];
    private readonly CanvasGroup page;
    private readonly EquipmentDisplay display;
    private readonly TextMeshProUGUI name, notes, position;
    private readonly Color notesColor;
    private readonly SalvageMenuButton previous, next, deploy, backKey;
    private int slot, index;
    private readonly SalvageMenuButton challenges;
    private readonly Slider difficulty;
    private readonly LoadoutCanvas canvas;
    private bool alternateTick;
    private float unlockedStop;
    private bool equipmentReady;
    private bool DifficultyLocked => difficulty != null && difficulty.value > unlockedStop;
    private int bestClear;
    private static int Percent(float stop) => RunLoadout.MinPercent + RunLoadout.StepPercent * Mathf.RoundToInt(stop);
    private static float Stop(int percent) => (percent - RunLoadout.MinPercent) / (float)RunLoadout.StepPercent;
    private readonly ChallengesCanvas.Entry selected;
    private bool Disabled(int row) => (row == 0 && selected?.id == ChallengeId.Armless) ||
        (row == 1 && selected?.id == ChallengeId.JustAGuy);

    internal LoadoutMenuView(SalvageMenuLayout ui, LoadoutCanvas view, LoadoutCatalog catalog, Action back,
        Action launch, Action openChallenges, ChallengesCanvas.Entry challenge = null)
    {
        this.ui = ui;
        this.catalog = catalog;
        this.launch = launch;
        selected = challenge;
        if (selected == null)
        {
            ui.Attach(view);
            difficulty = view.difficulty;
            ui.Range(difficulty, 0, Stop(RunLoadout.MaxPercent), Stop(100),
                TokenLabel, OnDifficultyChanged);
        }
        else
        {
            // Use a fresh copy of the authored loadout, preserving the regular page's draft.
            view = ui.Begin(ui.Screens.challengeLoadout);
            view.challenges.gameObject.SetActive(false);
            view.difficulty.gameObject.SetActive(false);
            view.heading.text = "Loadout - " + selected.title;
            view.deploy.Caption.text = "Start challenge";
        }
        canvas = view;
        page = view.page;
        slots = view.slots;
        for (int i = 0; i < slots.Length; i++)
        {
            int row = i;
            ui.Bind(slots[i], () => SelectSlot(row));
            captions[i] = slots[i].Caption;
            slots[i].HorizontalStep = dir => { if (slot != row) SelectSlot(row); Browse(dir); };
        }
        display = new EquipmentDisplay(view.display);
        previous = ui.Bind(view.previous, () => Browse(-1));
        next = ui.Bind(view.next, () => Browse(1));
        position = view.position;
        name = view.itemName;
        notes = view.notes;
        notesColor = notes.color;
        if (selected == null) challenges = ui.Bind(view.challenges, openChallenges);
        backKey = ui.Bind(view.backKey, back);
        deploy = ui.Bind(view.deploy, Deploy);
    }

    private static string TokenLabel(float stop) => VSTokens.Multiplier(Percent(stop)) + " VS Tokens";

    private void UpdateDifficultyLabel(float stop)
    {
        int index = Mathf.RoundToInt(stop);
        string label = index < canvas.difficultyNames.Length ? canvas.difficultyNames[index] : "";
        bool cleared = Percent(stop) <= bestClear;
        difficulty.targetGraphic.color = cleared ? canvas.clearedStop : Color.white;
        string hint = DifficultyLocked ? "   <color=#FFAA86>Locked</color>" : "";
        canvas.difficultyLabel.text = $"Difficulty   {Percent(stop)}%   {label}{hint}";
    }

    private void OnDifficultyChanged(float stop)
    {
        UpdateDifficultyLabel(stop);
        UpdateDeploy();
        AudioClip clip = canvas.maximumDifficultySound;
        if (stop < difficulty.maxValue)
        {
            clip = alternateTick ? canvas.tick2 : canvas.tick1;
            alternateTick = !alternateTick;
        }
        if (clip != null) AudioManager.Play2D(clip, .65f);
    }

    internal void Resume()
    {
        ui.Open(false);
        challenges.Select();
    }

    internal void Open(LoadoutMenuView source = null)
    {
        ui.Open();
        if (difficulty != null)
        {
            bestClear = RunLoadout.BestClear;
            unlockedStop = Stop(RunLoadout.UnlockedDifficulty);
            for (int i = 0; i < canvas.difficultyStops.Length; i++)
                canvas.difficultyStops[i].color = Percent(i) <= bestClear ? canvas.clearedStop :
                    i <= unlockedStop ? canvas.availableStop : canvas.lockedStop;
            difficulty.SetValueWithoutNotify(Stop(RunLoadout.SavedDifficulty));
            UpdateDifficultyLabel(difficulty.value);
            difficulty.GetComponent<MenuRange>().value.text = TokenLabel(difficulty.value);
        }
        for (int i = 0; i < slots.Length; i++)
        {
            choices[i] = catalog.Choices((LoadoutSlot)i);
            if (selected != null && i == (int)LoadoutSlot.Map)
            {
                // Leave the standard loadout draft and its saved map alone.
                choices[i].RemoveAll(map => map.desert != null);
                equipped[i] = choices[i].Find(map => map.Owned);
            }
            else equipped[i] = source != null ? source.equipped[i] : RunLoadout.Recall((LoadoutSlot)i, choices[i]);
        }
        SelectSlot(0);
        slots[0].Select();
    }

    private void WireNavigation()
    {
        ui.WireAvailable(null);
        var primary = deploy.interactable ? deploy : backKey;
        if (challenges != null)
        {
            // Left and right move the thumb. Up and down leave the slider.
            difficulty.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = primary,
                selectOnDown = slots[0]
            };
            var footer = challenges.navigation;
            footer.selectOnUp = slots[2];
            footer.selectOnLeft = backKey;
            footer.selectOnDown = footer.selectOnRight = primary;
            challenges.navigation = footer;
        }
        var start = deploy.navigation;
        if (difficulty != null) start.selectOnDown = difficulty;
        start.selectOnUp = challenges != null ? challenges : slots[2];
        start.selectOnLeft = challenges != null ? challenges : backKey;
        deploy.navigation = start;
        var back = backKey.navigation;
        back.selectOnRight = challenges != null ? challenges : primary;
        backKey.navigation = back;
        // Vertical movement follows the equipment rail into the footer.
        for (int i = 0; i < slots.Length; i++)
        {
            var nav = slots[i].navigation;
            nav.selectOnDown = i == 2 ? (challenges != null ? challenges : primary) : slots[i + 1];
            nav.selectOnUp = i == 0 ? (difficulty != null ? (Selectable)difficulty : backKey) : slots[i - 1];
            slots[i].navigation = nav;
        }
    }

    private void SelectSlot(int value)
    {
        slot = value;
        index = Mathf.Max(0, choices[slot].IndexOf(equipped[slot]));
        Refresh(0);
    }

    private void Browse(int dir)
    {
        var list = choices[slot];
        if (Disabled(slot) || list.Count <= 1) return;
        index = (index + dir + list.Count) % list.Count;
        var item = list[index];
        if (item == null || item.Owned) equipped[slot] = item;
        Refresh(dir);
    }

    private void Refresh(int dir)
    {
        var list = choices[slot];
        bool disabled = Disabled(slot);
        var item = !disabled && list.Count > 0 ? list[index] : null;
        bool locked = item != null && !item.Owned;
        bool map = item != null && item.slot == LoadoutSlot.Map;
        display.Show(item != null ? item.artwork : null, locked && !map, dir, locked ? "?" : "—",
            map && locked ? new Color(.68f, .72f, .76f) : Color.white);
        previous.gameObject.SetActive(!disabled && list.Count > 1);
        next.gameObject.SetActive(!disabled && list.Count > 1);
        position.text = !disabled && list.Count > 1 ? (index + 1) + " of " + list.Count : "";
        name.text = disabled ? "Disabled" : locked && !map ? "Locked" : item == null ? "Empty" : item.displayName;
        name.color = locked || item == null ? Muted : Gold;
        notes.color = map && locked ? (Color)new Color32(255, 170, 134, 255) : notesColor;
        notes.text = disabled ? selected.rules : map && locked ? "Locked. Complete The Forest" :
            !locked && item != null ? Bullets(item.notes) : "";
        for (int i = 0; i < slots.Length; i++)
        {
            captions[i].text = Disabled(i) ? "Disabled" : equipped[i] != null ? equipped[i].displayName : "Empty";
            slots[i].SetPalette(i == slot ? Brass : Surface, i == slot ? Gold : Edge);
        }
        equipmentReady = equipped[0] != null && equipped[1] != null && equipped[2] != null && !locked;
        UpdateDeploy();
    }

    private void UpdateDeploy()
    {
        deploy.interactable = equipmentReady && !DifficultyLocked;
        deploy.Caption.color = deploy.interactable ? Paper : Muted;
        deploy.SetPalette(deploy.interactable ? Brass : Ink, deploy.interactable ? Gold : Edge);
        WireNavigation();
    }

    private static string Bullets(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var lines = text.Split('\n');
        var result = new System.Text.StringBuilder();
        foreach (string line in lines)
        {
            var entry = line.Trim();
            if (entry.Length == 0) continue;
            if (result.Length > 0) result.Append('\n');
            result.Append("•  ").Append(entry);
        }
        return result.ToString();
    }

    private void Deploy()
    {
        if (!deploy.interactable || !RunLoadout.Confirm(equipped[0], equipped[1], equipped[2],
            selected?.id ?? ChallengeId.Standard, selected?.reward ?? 0,
            difficulty != null ? Percent(difficulty.value) : 100)) return;
        page.interactable = page.blocksRaycasts = false;
        launch();
    }

    internal void Tick(float dt)
    {
        ui.Animate(dt);
        display.Tick(dt);
    }
    internal void StepFocus(int dir) => ui.StepFocus(dir);
    internal void Hide() => ui.Hide();
    internal void Dispose() => ui.Dispose();
}
