using System;
using Godot;

namespace Rosinante.Core;

/// <summary>Keyboard actions that can be rebound from Settings - Controls.</summary>
public enum ControlAction
{
    Thrust,
    Reverse,
    TurnLeft,
    TurnRight,
    Pause,
    Loadout,
    LevelUp,
    Bot,
    Calibration,
    Hitboxes,
    DebugOverlay,
}

/// <summary>
/// Rebindable keyboard controls. Defaults mirror the original hardcoded keys;
/// bindings persist in <c>user://settings.cfg</c> under <c>[controls]</c>.
/// Assignment swaps keys so no two actions share a binding.
/// </summary>
public static class ControlBindings
{
    private const string Section = "controls";

    public static readonly ControlAction[] All = Enum.GetValues<ControlAction>();

    private static readonly Key[] Defaults =
    {
        Key.W, Key.S, Key.A, Key.D,
        Key.Escape, Key.R, Key.E, Key.B, Key.C, Key.V, Key.F1,
    };

    private static readonly Key[] Current = (Key[])Defaults.Clone();

    public static Key Get(ControlAction action) => Current[(int)action];

    public static bool IsDown(ControlAction action) =>
        Input.IsPhysicalKeyPressed(Current[(int)action]);

    public static bool Matches(InputEventKey key, ControlAction action)
    {
        Key bound = Current[(int)action];
        return key.PhysicalKeycode == bound || key.Keycode == bound;
    }

    /// <summary>Binds the key, moving any previous owner to this action's old key.</summary>
    public static void Assign(ControlAction action, Key key)
    {
        int target = (int)action;
        Key previous = Current[target];
        if (key == previous) return;

        for (int i = 0; i < Current.Length; i++)
        {
            if (i == target || Current[i] != key) continue;
            Current[i] = previous;
            break;
        }

        Current[target] = key;
    }

    public static void ResetDefaults() => Array.Copy(Defaults, Current, Current.Length);

    public static void Load(ConfigFile config)
    {
        for (int i = 0; i < All.Length; i++)
        {
            string fallback = Defaults[i].ToString();
            string stored = config.GetValue(Section, Id(All[i]), fallback).AsString();
            Current[i] = Enum.TryParse(stored, out Key key) && key != Key.None
                ? key
                : Defaults[i];
        }
    }

    public static void Save(ConfigFile config)
    {
        for (int i = 0; i < All.Length; i++)
            config.SetValue(Section, Id(All[i]), Current[i].ToString());
    }

    /// <summary>Compact label for HUD hints and the controls list.</summary>
    public static string Display(Key key)
    {
        if ((int)key >= (int)Key.Key0 && (int)key <= (int)Key.Key9)
            return ((int)key - (int)Key.Key0).ToString();

        return key switch
        {
            Key.Escape => "Esc",
            Key.Space => "Space",
            Key.Up => "Up",
            Key.Down => "Down",
            Key.Left => "Left",
            Key.Right => "Right",
            Key.Backspace => "Backspace",
            Key.Enter => "Enter",
            Key.Tab => "Tab",
            Key.Shift => "Shift",
            Key.Ctrl => "Ctrl",
            Key.Alt => "Alt",
            _ => key.ToString(),
        };
    }

    public static string LabelKey(ControlAction action) => action switch
    {
        ControlAction.Thrust => "controls.thrust",
        ControlAction.Reverse => "controls.reverse",
        ControlAction.TurnLeft => "controls.left",
        ControlAction.TurnRight => "controls.right",
        ControlAction.Pause => "controls.pause",
        ControlAction.Loadout => "controls.loadout",
        ControlAction.LevelUp => "controls.levelup",
        ControlAction.Bot => "controls.bot",
        ControlAction.Calibration => "controls.calibrate",
        ControlAction.Hitboxes => "controls.hitboxes",
        ControlAction.DebugOverlay => "controls.overlay",
        _ => "controls.title",
    };

    private static string Id(ControlAction action) => action.ToString().ToLowerInvariant();
}
