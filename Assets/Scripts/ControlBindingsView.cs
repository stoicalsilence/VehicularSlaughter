using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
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
        ui.Begin();
        var rail = Plate(ui.Sheet, "Controls", 0, 0, 302, 574, Ink, Edge, Gold, 18).rectTransform;
        ui.Label(rail, "INPUT SETTINGS", 24, 24, 254, 30, 17, Muted, true);
        ui.Label(rail, "Controls", 22, 58, 260, 74, 57, Paper, true);
        Block(rail, "Divider", 24, 140, 254, 1, Edge);
        for (int i = 0; i < Groups.Length; i++)
        {
            int target = i;
            var button = ui.Key(rail, Groups[i], 24, 154 + 54 * i, 254, 47,
                () => ShowGroup(target), i == group ? Brass : Surface, i == group ? Gold : Edge);
            groupButtons[i] = button;
        }
        ui.Key(rail, "Reset all bindings", 24, 439, 254, 47, ConfirmReset, Surface, Edge);
        ui.Key(rail, "Back", 24, 496, 254, 47, Back, Surface, Edge);
        railCount = ui.Count;
        bindingsPanel = Plate(ui.Sheet, "Key bindings", 316, 0, 708, 574, Ink, Edge, Cyan, 18).rectTransform;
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
        var r = Box(bindingsPanel, Groups[group] + " bindings", 0, 0, 708, 574);
        bindingContent = r.gameObject.AddComponent<CanvasGroup>();
        bindingContent.alpha = switching ? .45f : 1f;
        ui.Label(r, Groups[group] + " bindings", 32, 20, 640, 67, 39, Paper, true);
        Block(r, "Divider", 32, 97, 640, 1, Edge);
        ui.Label(r, "ACTION", 32, 108, 284, 30, 15, Muted, true);
        ui.Label(r, "PRIMARY", 288, 108, 122, 30, 15, Muted, true, TextAlignmentOptions.Center);
        ui.Label(r, "ALTERNATE", 419, 108, 122, 30, 15, Muted, true, TextAlignmentOptions.Center);
        ui.Label(r, "GAMEPAD", 550, 108, 122, 30, 15, Gold, true, TextAlignmentOptions.Center);
        float y = 148;
        Selectable first = active;
        var rows = new List<Selectable[]>();
        foreach (var definition in GameInput.Definitions)
        {
            if (definition.Group != group) continue;
            bool unbound = GameInput.PrimaryKey(definition.Action) == KeyCode.None;
            var actionLabel = ui.Label(r, definition.Label, 32, y, 248, 34, 17, unbound ? Rust : Paper);
            actionLabel.enableAutoSizing = true;
            actionLabel.fontSizeMin = 13f;
            actionLabel.fontSizeMax = 17f;
            actionLabel.enableWordWrapping = false;
            var row = new Selectable[3];
            for (int bindingSlot = 0; bindingSlot < 3; bindingSlot++)
            {
                GameAction target = definition.Action;
                int targetSlot = bindingSlot;
                bool pad = targetSlot == 2;
                float x = 288 + 131 * targetSlot;
                if (pad && !GamepadInput.CanBind(GamepadInput.Binding(target)))
                {
                    ui.Label(r, GamepadInput.Label(target), x, y, 122, 34, 17, Muted, true, TextAlignmentOptions.Center);
                    continue;
                }
                KeyCode key = pad ? KeyCode.None : GameInput.GetBinding(target, targetSlot);
                var button = ui.Key(r, pad ? GamepadInput.Label(target) : GameInput.KeyName(key), x, y,
                    122, 34, () => Capture(target, targetSlot), Surface, pad ? Gold : key == KeyCode.None ? Edge : Cyan, true);
                var keyLabel = button.GetComponentInChildren<TMP_Text>();
                keyLabel.enableAutoSizing = true;
                keyLabel.fontSizeMin = 12f;
                keyLabel.fontSizeMax = 20f;
                keyLabel.enableWordWrapping = false;
                row[bindingSlot] = button;
                if (!pad) bindingSlots.Add(button.gameObject, new BindingSlot(target, targetSlot));
                if (focusBinding && target == action && targetSlot == slot) first = button;
            }
            rows.Add(row);
            y += 38;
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

    private RectTransform Modal(string title, float height)
    {
        ui.Begin(708, height);
        var r = Plate(ui.Sheet, title, 0, 0, 708, height, Ink, Edge, Gold, 18).rectTransform;
        ui.Label(r, title, 30, 18, 648, 64, 36, Paper, true);
        Block(r, "Divider", 30, 90, 648, 1, Edge);
        return r;
    }
    private void Capture(GameAction target, int bindingSlot)
    {
        action = target; slot = bindingSlot; mode = Mode.Capture;
        released = false; captureFrame = Time.frameCount;
        SuppressNavigation();
        GameInput.Capturing = true;
        if (slot == 2)
        {
            var pad = Modal("Choose a gamepad input", 335);
            ui.Label(pad, GameInput.Describe(action).Label, 32, 107, 644, 43, 26, Gold, true);
            ui.Label(pad, "Press a button, trigger or D-pad direction. Menu / Esc to cancel.", 32, 157, 644, 72, 21, Paper);
            ui.Key(pad, "Cancel", 30, 250, 648, 51, Finish, Surface, Edge);
            return;
        }
        var r = Modal("Choose an input", 335);
        ui.Label(r, GameInput.Describe(action).Label + " / " + (slot == 0 ? "Primary" : "Alternate"),
            32, 107, 644, 43, 26, Gold, true);
        ui.Label(r, "Make an input to replace. Esc / B to cancel", 32, 162, 644, 58, 22, Paper);
        var clear = ui.Key(r, "Clear this slot", 30, 250, 315, 51, () => Accept(KeyCode.None), Surface, Edge);
        var cancel = ui.Key(r, "Cancel", 363, 250, 315, 51, Finish, Surface, Edge);
        clearRect = (RectTransform)clear.transform;
        cancelRect = (RectTransform)cancel.transform;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    private void PreviewPad(GamepadInput.Control target)
    {
        var changes = GamepadInput.PlanSwap(action, target);
        if (changes.Count == 0) { Finish(); return; }
        mode = Mode.Conflict;
        Quarantine();
        var panel = Modal("Apply gamepad changes?", 482);
        var summary = new StringBuilder();
        foreach (var entry in changes)
        {
            var def = GameInput.Describe(entry.Key);
            summary.Append(Groups[def.Group]).Append(" / ").Append(def.Label)
                .Append("    ").Append(GamepadInput.Label(entry.Key)).Append(" -> ")
                .AppendLine(GamepadInput.Name(entry.Value));
        }
        var text = ui.Label(panel, summary.ToString(), 32, 103, 644, 278, 21, Paper);
        text.enableAutoSizing = true;
        text.fontSizeMin = 14;
        text.fontSizeMax = 21;
        var apply = ui.Key(panel, "Apply", 30, 401, 315, 51, () =>
        {
            GamepadInput.Rebind(action, target);
            Finish();
        }, Brass, Gold);
        ui.Key(panel, "Cancel", 363, 401, 315, 51, Finish, Surface, Edge);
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
        var r = Modal("Input already in use", 404);
        var targetLabel = ui.Label(r, GameInput.KeyName(key) + " for " + GameInput.Describe(action).Label,
            32, 109, 644, 37, 24, Gold, true);
        targetLabel.enableAutoSizing = true;
        targetLabel.fontSizeMin = 18f;
        targetLabel.fontSizeMax = 24f;
        var names = new StringBuilder();
        foreach (var conflict in conflicts)
        {
            if (names.Length > 0) names.Append(", ");
            names.Append(GameInput.Describe(conflict.Action).Label);
            names.Append(conflict.Slot == 0 ? " (primary)" : " (alternate)");
        }
        ui.Label(r, "Currently assigned to: " + names, 32, 151, 644, 91, 22, Paper);
        ui.Label(r, "Replace clears these slots. Actions without another input become unbound.", 32, 244, 644, 52, 20, Muted);
        var replace = ui.Key(r, "Replace assignments", 30, 321, 315, 51, () =>
        {
            GameInput.TrySetBinding(action, slot, candidate, true);
            Finish();
        }, Brass, Gold);
        var cancel = ui.Key(r, "Cancel", 363, 321, 315, 51, Finish, Surface, Edge);
        ui.Wire(0, cancel);
    }

    private void ConfirmReset()
    {
        mode = Mode.Reset;
        var r = Modal("Reset all key bindings?", 311);
        ui.Label(r, "Restore default keyboard, mouse and gamepad bindings in every category?", 32, 112, 644, 78, 24, Paper);
        ui.Key(r, "Reset all bindings", 30, 228, 315, 51, () => { GameInput.ResetDefaults(); Finish(); }, Brass, Gold);
        var cancel = ui.Key(r, "Cancel", 363, 228, 315, 51, Finish, Surface, Edge);
        ui.Wire(0, cancel);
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
