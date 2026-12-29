using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Both scenes use a StandaloneInputModule. Keep its submit, repeat and slider
// handling, adding the D-pad and sampling analog actions once per rendered frame.
[DefaultExecutionOrder(-500)]
public sealed class GamepadInput : BaseInput
{
    internal enum Control { A, B, X, Y, LB, RB, View, Menu, LS, RS, LT, RT, Up, Down, DLeft, DRight, Left, Right, Forward, Backward, Count }
    private static readonly float[] values = new float[(int)Control.Count];
    private static readonly float[] previous = new float[(int)Control.Count];
    internal static System.Func<string, float> Axis = Input.GetAxisRaw;
    internal static Vector2 Move { get; private set; }
    internal static Vector2 Look { get; private set; }
    internal static bool Active { get; private set; }
    private static Vector2 hat;
    internal static float DpadY => hat.y;
    private static bool leftPressed, rightPressed, previousLeft, previousRight;
    private static readonly Control[] bindings = new Control[GameInput.Definitions.Count];
    private const string Prefix = "TacticalSalvage.Pad.";
    internal static System.Func<string[]> Devices = Input.GetJoystickNames;
    private static int connectedCount, reconnectCount;
    private float nextDeviceCheck;
    internal static bool Disconnected => PauseMenu.GameIsPaused && reconnectCount > connectedCount;

    private void CheckConnection()
    {
        if (Time.unscaledTime < nextDeviceCheck) return;
        nextDeviceCheck = Time.unscaledTime + .5f;
        // Unity may keep empty slots after unplugging a device. Count named
        // devices even when a mouse or another gamepad was the last input.
        int count = 0;
        foreach (var name in Devices())
            if (!string.IsNullOrWhiteSpace(name)) count++;

        if (count < connectedCount)
        {
            reconnectCount = Mathf.Max(reconnectCount, connectedCount);
            var pause = FindObjectOfType<PauseMenu>();
            if (pause != null) pause.Pause();
        }
        connectedCount = count;
        if (count >= reconnectCount || !PauseMenu.GameIsPaused) reconnectCount = 0;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        Axis = Input.GetAxisRaw;
        Devices = Input.GetJoystickNames;
        connectedCount = reconnectCount = 0;
        Active = false;
        LoadBindings();
        leftPressed = rightPressed = previousLeft = previousRight = false;
        Move = Look = hat = Vector2.zero;
        System.Array.Clear(values, 0, values.Length);
        SceneManager.sceneLoaded -= Install;
        SceneManager.sceneLoaded += Install;
    }

    private static void Install(Scene scene, LoadSceneMode mode)
    {
        var module = FindObjectOfType<StandaloneInputModule>();
        if (module == null || module.inputOverride != null) return;
        // Unity 2020 otherwise disables the module when neither mouse nor touch is present.
        module.forceModuleActive = true;
        module.inputOverride = module.gameObject.AddComponent<GamepadInput>();
    }

    private static Vector2 Stick(float x, float y, float dead)
    {
        var raw = new Vector2(x, y);
        return raw.normalized * Mathf.InverseLerp(dead, 1f, raw.magnitude);
    }

    private void Update()
    {
        CheckConnection();
        System.Array.Copy(values, previous, values.Length);
        var left = new Vector2(Axis("PadMoveX"), Axis("PadMoveY"));
        var right = new Vector2(Axis("PadLookX"), Axis("PadLookY"));
        var motion = RunOptions.SwapSticks ? right : left;
        var camera = RunOptions.SwapSticks ? left : right;
        Move = Stick(motion.x, motion.y, RunOptions.MoveDeadZone);
        var aim = Stick(camera.x, camera.y, RunOptions.LookDeadZone);
        Look = aim * Mathf.Lerp(.32f, 1f, aim.magnitude);
        hat = new Vector2(Axis("PadHatX"), Axis("PadHatY"));
        values[(int)Control.DLeft] = Mathf.Max(0, -hat.x);
        values[(int)Control.DRight] = Mathf.Max(0, hat.x);
        values[(int)Control.Up] = Mathf.Max(0, hat.y);
        values[(int)Control.Down] = Mathf.Max(0, -hat.y);
        values[(int)Control.LT] = Mathf.InverseLerp(.08f, 1, Axis("PadLeftTrigger"));
        values[(int)Control.RT] = Mathf.InverseLerp(.08f, 1, Axis("PadRightTrigger"));
        // Digital actions need a clean edge even when a finger rests on a trigger.
        // Driving still receives the full analog range.
        previousLeft = leftPressed;
        previousRight = rightPressed;
        leftPressed = values[(int)Control.LT] >= (previousLeft ? .1f : .25f);
        rightPressed = values[(int)Control.RT] >= (previousRight ? .1f : .25f);
        values[(int)Control.Left] = Mathf.Max(0, -Move.x);
        values[(int)Control.Right] = Mathf.Max(0, Move.x);
        values[(int)Control.Forward] = Mathf.Max(0, Move.y);
        values[(int)Control.Backward] = Mathf.Max(0, -Move.y);
        // Small residual drift must not take prompts or the pointer away from a mouse.
        bool pad = Move.sqrMagnitude > .01f || aim.sqrMagnitude > .01f || hat != Vector2.zero;
        for (int i = 0; i <= (int)Control.RS; i++)
            values[i] = GameInput.ButtonReader(KeyCode.JoystickButton0 + i, 0) ? 1f : 0f;
        for (int i = 0; i <= (int)Control.RT; i++) pad |= values[i] > .1f;
        bool mouse = Input.mouseScrollDelta != Vector2.zero || Input.GetMouseButton(0) ||
            Mathf.Abs(Input.GetAxisRaw("Mouse X")) > .01f || Mathf.Abs(Input.GetAxisRaw("Mouse Y")) > .01f;
        bool active = !mouse && (pad || (Active && !Input.anyKeyDown && (!Disconnected || connectedCount > 0)));
        if (active != Active)
        {
            Active = active;
            GameInput.RefreshPrompts();
        }
    }

    // Keep a parked mouse from highlighting a second button during navigation.
    public override Vector2 mousePosition => Active ? new Vector2(-1, -1) : base.mousePosition;

    public override float GetAxisRaw(string axisName)
    {
        if (hat != Vector2.zero)
        {
            if (axisName == "Horizontal") return hat.x;
            if (axisName == "Vertical") return hat.y;
        }
        return base.GetAxisRaw(axisName);
    }

    // Recover navigation after clicking empty space or opening a pointer-first panel.
    private void LateUpdate()
    {
        var es = EventSystem.current;
        if (!Active || !Cursor.visible || es == null || !es.sendNavigationEvents ||
            es.currentSelectedGameObject != null ||
            (hat == Vector2.zero && Move.sqrMagnitude < .16f && !Input.GetKeyDown(KeyCode.JoystickButton0))) return;
        foreach (var item in Selectable.allSelectablesArray)
        {
            if (!(item is SalvageMenuButton) || item.navigation.mode == Navigation.Mode.None || !item.IsInteractable() || !item.IsActive()) continue;
            item.Select();
            break;
        }
    }

    private static Control DefaultBinding(GameAction action)
    {
        switch (action)
        {
            case GameAction.MoveForward: return Control.Forward;
            case GameAction.MoveBackward: return Control.Backward;
            case GameAction.MoveLeft:
            case GameAction.SteerLeft: return Control.Left;
            case GameAction.MoveRight:
            case GameAction.SteerRight: return Control.Right;
            case GameAction.Jump:
            case GameAction.Handbrake: return Control.A;
            case GameAction.EnterExitVehicle: return Control.Y;
            case GameAction.Pause: return Control.Menu;
            case GameAction.Fire:
            case GameAction.Accelerate:
            case GameAction.ConfirmCall: return Control.RT;
            case GameAction.Reload:
            case GameAction.TurretReload: return Control.X;
            case GameAction.Grenade: return Control.RB;
            case GameAction.MarkTarget: return Control.Up;
            case GameAction.VehicleMark: return Control.RS;
            case GameAction.WorldInteract: return Control.LS;
            case GameAction.ParkingBrake:
            case GameAction.CancelCall: return Control.B;
            case GameAction.Reverse:
            case GameAction.AlternateCall: return Control.LT;
            case GameAction.Radio: return Control.LB;
            case GameAction.ZoomIn: return Control.Up;
            case GameAction.ZoomOut: return Control.Down;
            default: return Control.Count;
        }
    }

    internal static Control Binding(GameAction action) => bindings[(int)action];
    internal static bool CanBind(Control control) => control >= Control.A && control <= Control.DRight &&
        control != Control.Menu;

    private static bool markWithStick;

    private static bool UsedAlongsideMark(Control control)
    {
        var contexts = GameInput.Describe(GameAction.MarkTarget).Contexts;
        foreach (var def in GameInput.Definitions)
            if (def.Action != GameAction.MarkTarget && (def.Contexts & contexts) != 0 &&
                Binding(def.Action) == control) return true;
        return false;
    }

    private static void RefreshMarkAlternate()
    {
        // Vehicle zoom and marking use their own context. Custom bindings take priority.
        markWithStick = Binding(GameAction.MarkTarget) == Control.Up && !UsedAlongsideMark(Control.RS);
    }

    internal static void LoadBindings()
    {
        foreach (var def in GameInput.Definitions)
        {
            Control fallback = DefaultBinding(def.Action);
            var saved = (Control)PlayerPrefs.GetInt(Prefix + def.Action, (int)fallback);
            bindings[(int)def.Action] = CanBind(fallback) && CanBind(saved) ? saved : fallback;
        }
        // Older profiles used RS by default and could freely assign D-pad up.
        if (!PlayerPrefs.HasKey(Prefix + GameAction.MarkTarget) && UsedAlongsideMark(Control.Up))
            bindings[(int)GameAction.MarkTarget] = Control.RS;
        RefreshMarkAlternate();
        // Reject inconsistent data as a set so every action remains reachable.
        foreach (var a in GameInput.Definitions)
            foreach (var b in GameInput.Definitions)
                if (a != b && (a.Contexts & b.Contexts) != 0 && Binding(a.Action) == Binding(b.Action))
                {
                    ResetBindings();
                    return;
                }
    }

    internal static void ResetBindings()
    {
        foreach (var def in GameInput.Definitions)
        {
            bindings[(int)def.Action] = DefaultBinding(def.Action);
            PlayerPrefs.DeleteKey(Prefix + def.Action);
        }
        RefreshMarkAlternate();
        GameInput.RefreshPrompts();
    }

    internal static bool AwaitingRelease => hat.sqrMagnitude > .25f || leftPressed || rightPressed;

    internal static Control Pressed()
    {
        for (int i = 0; i <= (int)Control.DRight; i++)
            if (CanBind((Control)i) && values[i] >= .5f && previous[i] < .5f) return (Control)i;
        return Control.Count;
    }

    // Swap only within overlapping contexts. A shared action (such as entering
    // and exiting a car) can link two contexts, so include its conflicts too.
    internal static Dictionary<GameAction, Control> PlanSwap(GameAction action, Control target)
    {
        var changes = new Dictionary<GameAction, Control>();
        Control source = Binding(action);
        if (!CanBind(source) || !CanBind(target) || source == target) return changes;
        var contexts = GameInput.Describe(action).Contexts;
        GameInput.Context before;
        do
        {
            before = contexts;
            foreach (var def in GameInput.Definitions)
            {
                if ((def.Contexts & contexts) == 0) continue;
                Control current = Binding(def.Action);
                if (current != source && current != target) continue;
                changes[def.Action] = current == source ? target : source;
                contexts |= def.Contexts;
            }
        } while (contexts != before);
        return changes;
    }

    internal static void Rebind(GameAction action, Control target)
    {
        foreach (var change in PlanSwap(action, target))
        {
            bindings[(int)change.Key] = change.Value;
            PlayerPrefs.SetInt(Prefix + change.Key, (int)change.Value);
        }
        PlayerPrefs.Save();
        RefreshMarkAlternate();
        GameInput.RefreshPrompts();
    }

    internal static string Name(Control control)
    {
        switch (control)
        {
            case Control.LS: return "L3";
            case Control.Up: return "D-pad up";
            case Control.Down: return "D-pad down";
            case Control.DLeft: return "D-pad left";
            case Control.DRight: return "D-pad right";
            default: return control.ToString();
        }
    }

    internal static string Label(GameAction action)
    {
        string stick = RunOptions.SwapSticks ? "RS " : "L3 ";
        switch (action)
        {
            case GameAction.MarkTarget when markWithStick: return "D-pad up / RS";
            case GameAction.MoveForward: return stick + "up";
            case GameAction.MoveBackward: return stick + "down";
            case GameAction.MoveLeft:
            case GameAction.SteerLeft: return stick + "left";
            case GameAction.MoveRight:
            case GameAction.SteerRight: return stick + "right";
            default: return Name(Binding(action));
        }
    }

    internal static float Value(GameAction action, int phase = 0)
    {
        int i = (int)Binding(action);
        if (i == values.Length) return 0;
        if (action == GameAction.MarkTarget && markWithStick)
        {
            bool held = values[i] > 0 || values[(int)Control.RS] > 0;
            bool wasHeld = previous[i] > 0 || previous[(int)Control.RS] > 0;
            if (phase == 2) return wasHeld && !held ? 1f : 0f;
            if (phase == 1) return held && !wasHeld ? 1f : 0f;
            return held ? 1f : 0f;
        }
        if ((i == (int)Control.LT || i == (int)Control.RT) &&
            action != GameAction.Accelerate && action != GameAction.Reverse)
        {
            bool pressed = i == (int)Control.LT ? leftPressed : rightPressed;
            bool wasPressed = i == (int)Control.LT ? previousLeft : previousRight;
            bool triggered = phase == 0 ? pressed : phase == 1 ? pressed && !wasPressed : !pressed && wasPressed;
            return triggered ? 1f : 0f;
        }
        if (phase == 1) return previous[i] == 0 ? values[i] : 0;
        if (phase == 2) return values[i] == 0 ? previous[i] : 0;
        return values[i];
    }
}
