using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static SalvageMenuLayout;

/// <summary>Shared title/pause binding editor. Escape always provides a recovery path.</summary>
internal sealed class ControlBindingsView
{
    private enum Mode { List, Capture, Conflict, Reset }
    private static readonly string[] Groups = { "On foot", "Combat", "Vehicle", "Radio", "Camera" };
    private static readonly KeyCode[] Keys = (KeyCode[])Enum.GetValues(typeof(KeyCode));
    private readonly SalvageMenuLayout ui;
    private readonly Action back;
    private Mode mode;
    private int group, slot, captureFrame;
    private GameAction action;
    private KeyCode candidate;
    private bool released, navigationSuppressed, previousNavigation;
    private int resumeFrame;
    private RectTransform cancelRect, clearRect;
    private readonly SalvageMenuButton[] groupButtons = new SalvageMenuButton[Groups.Length];
    private RectTransform bindingsPanel;
    private CanvasGroup bindingContent;
    private int railCount;
    private readonly Dictionary<GameObject, BindingSlot> bindingSlots = new Dictionary<GameObject, BindingSlot>();
    private readonly struct BindingSlot
    {
        internal readonly GameAction Action;
        internal readonly int Slot;
        internal BindingSlot(GameAction action, int slot) { Action = action; Slot = slot; }
    }

    internal ControlBindingsView(SalvageMenuLayout ui, Action back) { this.ui = ui; this.back = back; }
    internal void Open() => List();
    internal void Animate(float dt)
    {
        if (mode == Mode.List && bindingContent != null && bindingContent.alpha < 1f)
            bindingContent.alpha = Mathf.MoveTowards(bindingContent.alpha, 1f, 4f * dt);
    }
    internal void Close()
    {
        GameInput.Capturing = false;
        RestoreNavigation();
        GameInput.Save();
    }
    internal void Back()
    {
        if (mode != Mode.List) { Finish(); return; }
        Close();
        back();
    }

    // Called before the owning menu consumes Escape, P, Tab, or navigation keys.
    internal bool HandleInput()
    {
        if (mode != Mode.Capture)
        {
            if (!navigationSuppressed)
                return mode == Mode.List && Input.GetKeyDown(KeyCode.Backspace) && ClearFocusedBinding();
            if (Input.GetButtonDown("Cancel")) { Back(); return true; }
            if (Time.frameCount <= resumeFrame || Input.anyKey || (slot == 2 && GamepadInput.AwaitingRelease)) return true;
            GameInput.Capturing = false;
            RestoreNavigation();
            return true;
        }
        if (Time.frameCount <= captureFrame) return true;
        if (slot == 2)
        {
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.JoystickButton7))
            {
                Finish();
                return true;
            }
            var control = GamepadInput.Pressed();
            if (control != GamepadInput.Control.Count) PreviewPad(control);
            return true;
        }
        if (Input.GetButtonDown("Cancel")) { Finish(); return true; }
        if (!released)
        {
            if (!Input.anyKey) released = true;
            return true;
        }
        if (Mathf.Abs(Input.mouseScrollDelta.y) > 0.01f)
        {
            Accept(Input.mouseScrollDelta.y > 0f ? GameInput.WheelUp : GameInput.WheelDown);
            return true;
        }
        foreach (KeyCode key in Keys)
        {
            if (!GameInput.IsBindable(key) || key == KeyCode.None || !Input.GetKeyDown(key)) continue;
            if (key == KeyCode.Mouse0 && (Over(cancelRect) || Over(clearRect))) return true;
            Accept(key);
            break;
        }
        return true;
    }
    private static bool Over(RectTransform rect) => rect != null &&
        RectTransformUtility.RectangleContainsScreenPoint(rect, Input.mousePosition);

    private bool ClearFocusedBinding()
    {
        GameObject focused = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        if (focused == null || !bindingSlots.TryGetValue(focused, out BindingSlot target)) return false;
        action = target.Action;
        slot = target.Slot;
        Accept(KeyCode.None);
        return true;
    }

    private void List(bool focusBinding = false)
    {
        mode = Mode.List;
        var view = ui.Begin(ui.Screens.bindings);
        for (int i = 0; i < Groups.Length; i++)
        {
            int target = i;
            groupButtons[i] = ui.Bind(view.groups[i], () => ShowGroup(target));
        }
        ui.Bind(view.reset, ConfirmReset);
        ui.Bind(view.back, Back);
        railCount = ui.Count;
        bindingsPanel = view.panel;
        bindingContent = null;
        ShowGroup(group, focusBinding);
    }

    private void ShowGroup(int selectedGroup, bool focusBinding = false)
    {
        bool switching = bindingContent != null;
        if (switching)
        {
            if (selectedGroup == group) return;
            groupButtons[group].SetPalette(Surface, Edge);
            ui.ForgetControlsAfter(railCount);
            bindingContent.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(bindingContent.gameObject);
        }
        group = selectedGroup;
        bindingSlots.Clear();
        var active = groupButtons[group];
        active.SetPalette(Brass, Gold);
        var list = UnityEngine.Object.Instantiate(ui.Screens.bindingList, bindingsPanel, false);
        bindingContent = list.GetComponent<CanvasGroup>();
        bindingContent.alpha = switching ? .45f : 1f;
        list.title.text = Groups[group] + " bindings";
        Selectable first = active;
        var rows = new List<Selectable[]>();
        foreach (var definition in GameInput.Definitions)
        {
            if (definition.Group != group) continue;
            bool unbound = GameInput.PrimaryKey(definition.Action) == KeyCode.None;
            var view = UnityEngine.Object.Instantiate(ui.Screens.bindingRow, list.rows, false);
            view.actionLabel.text = definition.Label;
            if (unbound) view.actionLabel.color = Rust;
            bool canBind = GamepadInput.CanBind(GamepadInput.Binding(definition.Action));
            view.fixedPad.gameObject.SetActive(!canBind);
            view.slots[2].gameObject.SetActive(canBind);
            var row = new Selectable[3];
            for (int bindingSlot = 0; bindingSlot < 3; bindingSlot++)
            {
                GameAction target = definition.Action;
                int targetSlot = bindingSlot;
                bool pad = targetSlot == 2;
                if (pad && !canBind)
                {
                    view.fixedPad.text = GamepadInput.Label(target);
                    continue;
                }
                KeyCode key = pad ? KeyCode.None : GameInput.GetBinding(target, targetSlot);
                var button = ui.Bind(view.slots[targetSlot], () => Capture(target, targetSlot));
                button.Caption.text = pad ? GamepadInput.Label(target) : GameInput.KeyName(key);
                button.SetPalette(Surface, pad ? Gold : key == KeyCode.None ? Edge : Cyan);
                row[bindingSlot] = button;
                if (!pad) bindingSlots.Add(button.gameObject, new BindingSlot(target, targetSlot));
                if (focusBinding && target == action && targetSlot == slot) first = button;
            }
            rows.Add(row);
        }
        ui.Wire(railCount, first, active);
        for (int row = 0; row < rows.Count; row++)
            for (int column = 0; column < 3; column++)
            {
                var button = rows[row][column];
                if (button == null) continue;
                var navigation = button.navigation;
                int above = row - 1, below = row + 1;
                while (above >= 0 && rows[above][column] == null) above--;
                while (below < rows.Count && rows[below][column] == null) below++;
                navigation.selectOnUp = above >= 0 ? rows[above][column] : button;
                navigation.selectOnDown = below < rows.Count ? rows[below][column] : button;
                navigation.selectOnLeft = column == 0 ? (Selectable)active : rows[row][column - 1];
                navigation.selectOnRight = rows[row][Mathf.Min(2, column + 1)] ?? button;
                button.navigation = navigation;
            }
    }

    private void Capture(GameAction target, int bindingSlot)
    {
        action = target; slot = bindingSlot; mode = Mode.Capture;
        released = false; captureFrame = Time.frameCount;
        SuppressNavigation();
        GameInput.Capturing = true;
        if (slot == 2)
        {
            var pad = ui.Begin(ui.Screens.capturePad);
            pad.prompt.text = GameInput.Describe(action).Label;
            ui.Bind(pad.cancel, Finish);
            return;
        }
        var view = ui.Begin(ui.Screens.captureKey);
        view.prompt.text = GameInput.Describe(action).Label + " / " + (slot == 0 ? "Primary" : "Alternate");
        clearRect = (RectTransform)ui.Bind(view.accept, () => Accept(KeyCode.None)).transform;
        cancelRect = (RectTransform)ui.Bind(view.cancel, Finish).transform;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    private void PreviewPad(GamepadInput.Control target)
    {
        var changes = GamepadInput.PlanSwap(action, target);
        if (changes.Count == 0) { Finish(); return; }
        mode = Mode.Conflict;
        Quarantine();
        var panel = ui.Begin(ui.Screens.padSwap);
        var summary = new StringBuilder();
        foreach (var entry in changes)
        {
            var def = GameInput.Describe(entry.Key);
            summary.Append(Groups[def.Group]).Append(" / ").Append(def.Label)
                .Append("    ").Append(GamepadInput.Label(entry.Key)).Append(" -> ")
                .AppendLine(GamepadInput.Name(entry.Value));
        }
        panel.prompt.text = summary.ToString();
        var apply = ui.Bind(panel.accept, () =>
        {
            GamepadInput.Rebind(action, target);
            Finish();
        });
        ui.Bind(panel.cancel, Finish);
        ui.Wire(0, apply);
    }

    private void Accept(KeyCode key)
    {
        candidate = key;
        var conflicts = GameInput.FindConflicts(action, slot, key);
        if (conflicts.Count == 0)
        {
            GameInput.TrySetBinding(action, slot, key);
            Finish();
            return;
        }
        mode = Mode.Conflict;
        Quarantine();
        var view = ui.Begin(ui.Screens.keyConflict);
        view.prompt.text = GameInput.KeyName(key) + " for " + GameInput.Describe(action).Label;
        var names = new StringBuilder();
        foreach (var conflict in conflicts)
        {
            if (names.Length > 0) names.Append(", ");
            names.Append(GameInput.Describe(conflict.Action).Label);
            names.Append(conflict.Slot == 0 ? " (primary)" : " (alternate)");
        }
        view.conflicts.text = "Currently assigned to: " + names;
        ui.Bind(view.accept, () =>
        {
            GameInput.TrySetBinding(action, slot, candidate, true);
            Finish();
        });
        ui.Bind(view.cancel, Finish);
        ui.Wire(0, view.cancel);
    }

    private void ConfirmReset()
    {
        mode = Mode.Reset;
        var view = ui.Begin(ui.Screens.resetBindings);
        ui.Bind(view.accept, () => { GameInput.ResetDefaults(); Finish(); });
        ui.Bind(view.cancel, Finish);
        ui.Wire(0, view.cancel);
    }

    private void Finish()
    {
        Quarantine();
        GameInput.Save();
        List(true);
    }
    private void Quarantine()
    {
        SuppressNavigation();
        resumeFrame = Time.frameCount;
        GameInput.Capturing = true;
        GameInput.SuppressThisFrame();
    }
    private void SuppressNavigation()
    {
        if (navigationSuppressed) return;
        navigationSuppressed = true;
        if (EventSystem.current != null)
        {
            previousNavigation = EventSystem.current.sendNavigationEvents;
            EventSystem.current.sendNavigationEvents = false;
        }
    }
    private void RestoreNavigation()
    {
        if (!navigationSuppressed) return;
        navigationSuppressed = false;
        if (EventSystem.current != null) EventSystem.current.sendNavigationEvents = previousNavigation;
    }
}
