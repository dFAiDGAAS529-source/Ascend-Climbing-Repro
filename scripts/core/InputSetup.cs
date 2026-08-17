using Godot;

namespace Ascend.Core;

public static class InputSetup
{
    public static void Ensure()
    {
        AddKeys("move_forward", Key.W, Key.Up);
        AddKeys("move_backward", Key.S, Key.Down);
        AddKeys("move_left", Key.A, Key.Left);
        AddKeys("move_right", Key.D, Key.Right);
        AddKeys("jump", Key.Space);
        AddKeys("sprint", Key.Shift);
        AddKeys("interact", Key.E);
        AddKeys("pause", Key.Escape);
        AddKeys("toggle_debug", Key.F3);
        AddKeys("toggle_acquisition_debug", Key.F4);
        AddKeys("dump_traversal_snapshot", Key.F8);
        AddKeys("debug_checkpoint_start", Key.F6);
        AddKeys("debug_checkpoint_mid", Key.F7);
        AddKeys("debug_checkpoint_corner", Key.F10);
        AddKeys("debug_checkpoint_ceiling", Key.F9);
        AddKeys("respawn", Key.R);
        AddMouse("grab_left", MouseButton.Left);
        AddMouse("grab_right", MouseButton.Right);
        AddMouse("grab", MouseButton.Left);
        AddMouse("release_grab", MouseButton.Right);
        AddMouse("primary_tool", MouseButton.Left);
        AddMouse("secondary_tool", MouseButton.Right);
    }

    private static void AddKeys(string action, params Key[] keys)
    {
        if (!InputMap.HasAction(action)) InputMap.AddAction(action);
        if (InputMap.ActionGetEvents(action).Count > 0) return;
        foreach (Key key in keys) InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
    }

    private static void AddMouse(string action, MouseButton button)
    {
        if (!InputMap.HasAction(action)) InputMap.AddAction(action);
        if (InputMap.ActionGetEvents(action).Count == 0) InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = button });
    }
}

