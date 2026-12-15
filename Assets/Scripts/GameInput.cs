using System;
using System.Collections.Generic;
using UnityEngine;

public enum GameAction
{
    MoveForward, MoveBackward, MoveLeft, MoveRight, Jump, EnterExitVehicle, Pause,
    Fire, Reload, Grenade, MarkTarget, WorldInteract,
    Accelerate, Reverse, SteerLeft, SteerRight, Handbrake, ParkingBrake, VehicleMark, TurretReload,
    Radio, ConfirmCall, AlternateCall, CancelCall, ZoomIn, ZoomOut
}

/// <summary>Keyboard, mouse and gamepad action bindings shared by gameplay, settings and prompts.</summary>
public static class GameInput
{
    [Flags] public enum Context { Foot = 1, Vehicle = 2, Radio = 4, All = 7 }
    public sealed class Definition
    {
        public readonly GameAction Action;
        public readonly string Label;
        public readonly int Group;
        public readonly Context Contexts;
        public KeyCode DefaultPrimary { get; internal set; }
        public readonly KeyCode DefaultAlternate;
        public Definition(GameAction action, string label, int group, Context contexts, KeyCode primary, KeyCode alternate = KeyCode.None)
        { Action = action; Label = label; Group = group; Contexts = contexts; DefaultPrimary = primary; DefaultAlternate = alternate; }
    }
    public readonly struct Conflict
    {
        public readonly GameAction Action;
        public readonly int Slot;
        public Conflict(GameAction action, int slot) { Action = action; Slot = slot; }
    }

    private const string Prefix = "TacticalSalvage.Binding.";
    public const KeyCode WheelUp = (KeyCode)(-1001);
    public const KeyCode WheelDown = (KeyCode)(-1002);
    private static readonly Definition[] definitions = {
        new Definition(GameAction.MoveForward, "Move forward", 0, Context.Foot | Context.Radio, KeyCode.W, KeyCode.UpArrow),
        new Definition(GameAction.MoveBackward, "Move backward", 0, Context.Foot | Context.Radio, KeyCode.S, KeyCode.DownArrow),
        new Definition(GameAction.MoveLeft, "Strafe left", 0, Context.Foot | Context.Radio, KeyCode.A, KeyCode.LeftArrow),
        new Definition(GameAction.MoveRight, "Strafe right", 0, Context.Foot | Context.Radio, KeyCode.D, KeyCode.RightArrow),
        new Definition(GameAction.Jump, "Jump", 0, Context.Foot | Context.Radio, KeyCode.Space),
        new Definition(GameAction.EnterExitVehicle, "Enter / exit vehicle", 0, Context.All, KeyCode.E),
        new Definition(GameAction.Pause, "Pause (Esc always available)", 0, Context.All, KeyCode.P),
        new Definition(GameAction.Fire, "Fire weapon", 1, Context.Foot, KeyCode.Mouse0),
        new Definition(GameAction.Reload, "Reload weapon", 1, Context.Foot, KeyCode.R),
        new Definition(GameAction.Grenade, "Throw grenade", 1, Context.Foot | Context.Radio, KeyCode.Mouse1, KeyCode.G),
        new Definition(GameAction.MarkTarget, "Mark turret target", 1, Context.Foot | Context.Radio, KeyCode.Q),
        new Definition(GameAction.WorldInteract, "Interact", 1, Context.Foot | Context.Radio, KeyCode.F),
        new Definition(GameAction.Accelerate, "Accelerate", 2, Context.Vehicle, KeyCode.W, KeyCode.UpArrow),
        new Definition(GameAction.Reverse, "Brake / reverse", 2, Context.Vehicle, KeyCode.S, KeyCode.DownArrow),
        new Definition(GameAction.SteerLeft, "Steer left", 2, Context.Vehicle, KeyCode.A, KeyCode.LeftArrow),
        new Definition(GameAction.SteerRight, "Steer right", 2, Context.Vehicle, KeyCode.D, KeyCode.RightArrow),
        new Definition(GameAction.Handbrake, "Handbrake", 2, Context.Vehicle, KeyCode.Space),
        new Definition(GameAction.ParkingBrake, "Toggle parking brake", 2, Context.Vehicle, KeyCode.V),
        new Definition(GameAction.VehicleMark, "Mark turret target", 2, Context.Vehicle, KeyCode.Mouse0, KeyCode.Q),
        new Definition(GameAction.TurretReload, "Reload turret", 2, Context.Vehicle, KeyCode.R),
        new Definition(GameAction.Radio, "Equip / charge radio", 3, Context.Foot | Context.Radio, KeyCode.Tab),
        new Definition(GameAction.ConfirmCall, "Select / confirm call", 3, Context.Radio, KeyCode.Mouse0),
        new Definition(GameAction.AlternateCall, "Rotate strike / cancel car", 3, Context.Radio, KeyCode.Mouse1),
        new Definition(GameAction.CancelCall, "Cancel radio call", 3, Context.Radio, KeyCode.C),
        new Definition(GameAction.ZoomIn, "Zoom vehicle camera in", 4, Context.Vehicle, WheelUp),
        new Definition(GameAction.ZoomOut, "Zoom vehicle camera out", 4, Context.Vehicle, WheelDown)
    };
    private static KeyCode[,] bindings;
    private static bool dirty;
    private static int blockedFrame = -1;
    private static int scrollFrame = -1;
    private static float scroll, previousScroll;
    // Keep platform polling behind one input backend for focused Play Mode validation.
    internal static Func<KeyCode, int, bool> ButtonReader = ReadUnityButton;
    public static bool Capturing { get; internal set; }
    public static int Version { get; private set; }
    public static IReadOnlyList<Definition> Definitions => definitions;
    public static Definition Describe(GameAction action) => definitions[(int)action];
    private static string Pref(GameAction action, int slot) => Prefix + action + "." + slot;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        bindings = null; dirty = false; Capturing = false; blockedFrame = scrollFrame = -1;
        scroll = previousScroll = 0f;
        ButtonReader = ReadUnityButton;
        EnsureLoaded();
    }

    private static void EnsureLoaded()
    {
        if (bindings != null) return;
        bindings = new KeyCode[definitions.Length, 2];
        foreach (Definition definition in definitions)
        {
            for (int slot = 0; slot < 2; slot++)
            {
                KeyCode fallback = slot == 0 ? definition.DefaultPrimary : definition.DefaultAlternate;
                KeyCode saved = (KeyCode)PlayerPrefs.GetInt(Pref(definition.Action, slot), (int)fallback);
                bindings[(int)definition.Action, slot] = IsBindable(saved) ? saved : fallback;
            }
            if (bindings[(int)definition.Action, 0] != KeyCode.None &&
                bindings[(int)definition.Action, 0] == bindings[(int)definition.Action, 1])
                bindings[(int)definition.Action, 1] = KeyCode.None;
        }
        Version++;
    }

    // Preserve existing scene/prefab input defaults until the player customizes them.
    public static void RegisterLegacyDefault(GameAction action, KeyCode key)
    {
        EnsureLoaded();
        if (!IsBindable(key)) return;
        Describe(action).DefaultPrimary = key;
        if (!PlayerPrefs.HasKey(Pref(action, 0))) bindings[(int)action, 0] = key;
        Version++;
    }

    public static KeyCode GetBinding(GameAction action, int slot)
    { EnsureLoaded(); return bindings[(int)action, slot]; }
    public static KeyCode PrimaryKey(GameAction action) => GetBinding(action, 0) != KeyCode.None
        ? GetBinding(action, 0) : GetBinding(action, 1);
    internal static void RefreshPrompts() => Version++;
    public static string Display(GameAction action) => GamepadInput.Active ? GamepadInput.Label(action) : KeyName(PrimaryKey(action));
    public static string CompactDisplay(GameAction action) => GamepadInput.Active ? GamepadInput.Label(action).Replace("D-pad ", "D-") : CompactKeyName(PrimaryKey(action));
    public static Vector2 LookDelta => Blocked ? Vector2.zero :
        Vector2.Scale(GamepadInput.Look, new Vector2(220f * RunOptions.PadHorizontal,
            (RunOptions.PadInvertY ? -160f : 160f) * RunOptions.PadVertical)) * Time.deltaTime;
    public static string CompactKeyName(KeyCode key)
    {
        switch (key)
        {
            case KeyCode.Mouse0: return "LMB";
            case KeyCode.Mouse1: return "RMB";
            case KeyCode.Mouse2: return "MMB";
            case KeyCode.Mouse3: return "MB4";
            case KeyCode.Mouse4: return "MB5";
            case KeyCode.Mouse5: return "MB6";
            case KeyCode.Mouse6: return "MB7";
            case WheelUp: return "WHL +";
            case WheelDown: return "WHL -";
        }
        return KeyName(key).Replace("Left ", "L ").Replace("Right ", "R ").Replace("Numpad ", "NUM ");
    }
    public static bool IsBindable(KeyCode key) => key == KeyCode.None || key == WheelUp || key == WheelDown ||
        (Enum.IsDefined(typeof(KeyCode), key) && (int)key > 0 && (int)key < (int)KeyCode.JoystickButton0 &&
         key != KeyCode.Escape && key != KeyCode.LeftWindows && key != KeyCode.RightWindows &&
         key != KeyCode.LeftCommand && key != KeyCode.RightCommand);

    public static List<Conflict> FindConflicts(GameAction action, int slot, KeyCode key)
    {
        EnsureLoaded();
        var result = new List<Conflict>();
        if (key == KeyCode.None) return result;
        foreach (Definition definition in definitions)
        {
            if ((definition.Contexts & Describe(action).Contexts) == 0) continue;
            for (int otherSlot = 0; otherSlot < 2; otherSlot++)
                if ((definition.Action != action || otherSlot != slot) &&
                    GetBinding(definition.Action, otherSlot) == key)
                    result.Add(new Conflict(definition.Action, otherSlot));
        }
        return result;
    }

    public static bool TrySetBinding(GameAction action, int slot, KeyCode key, bool replaceConflicts = false)
    {
        if (slot < 0 || slot > 1 || !IsBindable(key)) return false;
        var conflicts = FindConflicts(action, slot, key);
        if (conflicts.Count > 0 && !replaceConflicts) return false;
        foreach (Conflict conflict in conflicts) Write(conflict.Action, conflict.Slot, KeyCode.None);
        Write(action, slot, key);
        Version++;
        return true;
    }

    private static void Write(GameAction action, int slot, KeyCode key)
    {
        bindings[(int)action, slot] = key;
        PlayerPrefs.SetInt(Pref(action, slot), (int)key);
        dirty = true;
    }

    public static void ResetDefaults()
    {
        GamepadInput.ResetBindings();
        EnsureLoaded();
        foreach (Definition definition in definitions)
        {
            Write(definition.Action, 0, definition.DefaultPrimary);
            Write(definition.Action, 1, definition.DefaultAlternate);
        }
        Version++;
        Save();
    }

    public static void Save()
    { if (dirty) { PlayerPrefs.Save(); dirty = false; } }
    internal static void SuppressThisFrame() { blockedFrame = Time.frameCount; }
    private static bool Blocked => Capturing || Time.frameCount == blockedFrame;
    public static bool Held(GameAction action) => Read(action, 0);
    public static bool Down(GameAction action) => Read(action, 1);
    public static bool Up(GameAction action) => Read(action, 2);
    internal static bool DownExcept(GameAction action, GameAction reserved) => Read(action, 1, reserved);
    private static bool Read(GameAction action, int phase, GameAction? reserved = null)
    {
        if (Blocked) return false;
        if (phase == 2 && Held(action)) return false;
        return GamepadInput.Value(action, phase) > 0 || ReadBinding(action, phase, reserved);
    }

    public static float Strength(GameAction action) => Blocked ? 0f :
        ReadBinding(action, 0) ? 1f : GamepadInput.Value(action);

    private static bool ReadBinding(GameAction action, int phase, GameAction? reserved = null)
    {
        for (int slot = 0; slot < 2; slot++)
        {
            KeyCode key = GetBinding(action, slot);
            if (key == KeyCode.None) continue;
            if (reserved.HasValue && (key == GetBinding(reserved.Value, 0) || key == GetBinding(reserved.Value, 1))) continue;
            if (ReadKey(key, phase)) return true;
        }
        return false;
    }

    private static bool ReadKey(KeyCode key, int phase)
    {
        if (key != WheelUp && key != WheelDown)
            return ButtonReader(key, phase);
        if (scrollFrame != Time.frameCount)
        {
            previousScroll = scrollFrame == Time.frameCount - 1 ? scroll : 0f;
            scroll = Input.mouseScrollDelta.y;
            scrollFrame = Time.frameCount;
        }
        float sign = key == WheelUp ? 1f : -1f;
        return phase == 2 ? previousScroll * sign > 0f && scroll * sign <= 0f : scroll * sign > 0f;
    }

    private static bool ReadUnityButton(KeyCode key, int phase) =>
        phase == 0 ? Input.GetKey(key) : phase == 1 ? Input.GetKeyDown(key) : Input.GetKeyUp(key);

    public static float ZoomDelta
    {
        get
        {
            if (Blocked) return 0f;
            return ZoomAmount(GameAction.ZoomIn) - ZoomAmount(GameAction.ZoomOut) +
                (GamepadInput.Value(GameAction.ZoomIn) - GamepadInput.Value(GameAction.ZoomOut)) * Time.deltaTime;
        }
    }
    private static float ZoomAmount(GameAction action)
    {
        for (int slot = 0; slot < 2; slot++)
        {
            KeyCode key = GetBinding(action, slot);
            if (key != KeyCode.None && ReadKey(key, 0))
                return key == WheelUp || key == WheelDown ? Mathf.Abs(scroll) * .1f : Time.deltaTime * .5f;
        }
        return 0f;
    }

    public static float Horizontal => Strength(GameAction.MoveRight) - Strength(GameAction.MoveLeft);
    public static float Vertical => Strength(GameAction.MoveForward) - Strength(GameAction.MoveBackward);

    public static string KeyName(KeyCode key)
    {
        switch (key)
        {
            case WheelUp: return "Wheel Up";
            case WheelDown: return "Wheel Down";
            case KeyCode.None: return "Unbound";
            case KeyCode.Mouse0: return "Mouse 1";
            case KeyCode.Mouse1: return "Mouse 2";
            case KeyCode.Mouse2: return "Mouse 3";
            case KeyCode.Mouse3: return "Mouse 4";
            case KeyCode.Mouse4: return "Mouse 5";
            case KeyCode.Mouse5: return "Mouse 6";
            case KeyCode.Mouse6: return "Mouse 7";
            case KeyCode.LeftShift: return "Left Shift";
            case KeyCode.RightShift: return "Right Shift";
            case KeyCode.LeftControl: return "Left Ctrl";
            case KeyCode.RightControl: return "Right Ctrl";
            case KeyCode.LeftAlt: return "Left Alt";
            case KeyCode.RightAlt: return "Right Alt";
            case KeyCode.UpArrow: return "Up";
            case KeyCode.DownArrow: return "Down";
            case KeyCode.LeftArrow: return "Left";
            case KeyCode.RightArrow: return "Right";
            case KeyCode.KeypadEnter: return "Numpad Enter";
            case KeyCode.Return: return "Enter";
            case KeyCode.BackQuote: return "`";
            case KeyCode.Minus: return "-";
            case KeyCode.Equals: return "=";
            case KeyCode.LeftBracket: return "[";
            case KeyCode.RightBracket: return "]";
            case KeyCode.Backslash: return "\\";
            case KeyCode.Semicolon: return ";";
            case KeyCode.Quote: return "'";
            case KeyCode.Comma: return ",";
            case KeyCode.Period: return ".";
            case KeyCode.Slash: return "/";
        }
        string name = key.ToString();
        if (name.StartsWith("Alpha", StringComparison.Ordinal)) return name.Substring(5);
        if (name.StartsWith("Keypad", StringComparison.Ordinal)) return "Numpad " + name.Substring(6);
        return name.Length == 1 ? name.ToUpperInvariant() : name;
    }
}
