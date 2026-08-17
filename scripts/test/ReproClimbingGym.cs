using Ascend.Core;
using Ascend.Debugging;
using Ascend.Player;
using Godot;
using System;

namespace Ascend.Test;

/// <summary>
/// Standalone extraction of the production climbing gym.  It owns only the
/// authored course, the repro player, and a compact inspection HUD.
/// </summary>
public partial class ReproClimbingGym : Node3D
{
    private VerticalClimbingCourseLayout? _course;
    private ReproPlayerController _player = null!;
    private Label _hud = null!;
    private Label _acquisitionHud = null!;
    private bool _showAcquisition;

    public Node3D? CourseRoot => _course?.Root;
    public float CoursePhysicalReach => _course?.PhysicalReach ?? 0f;
    public float CourseTransferStep => _course?.TransferStep ?? 0f;
    public Vector3 AuthoredSpawn(int index) => _course?.DebugSpawns[index] ?? Vector3.Zero;

    public override void _Ready()
    {
        InputSetup.Ensure();
        PrototypeGeometry.AddWorldEnvironment(this, new Color(0.22f, 0.28f, 0.34f), new Color(0.12f, 0.2f, 0.27f));

        var config = GD.Load<ClimbingConfig>("res://data/player/ClimbingConfig.tres")
            ?? throw new InvalidOperationException("ClimbingConfig failed to load for the repro gym.");
        _course = VerticalClimbingCourseBuilder.Build(this, config);

        _player = GetNode<ReproPlayerController>("Player");
        _player.GlobalPosition = _course.DebugSpawns[0];
        _hud = GetNode<Label>("HUD/Panel/Readout");
        _acquisitionHud = GetNode<Label>("HUD/Panel/Acquisition");
        Input.MouseMode = Input.MouseModeEnum.Captured;
        GD.Print("REPRO_GYM_READY");
        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--smoke-repro-startup") >= 0)
        {
            GD.Print("SMOKE_REPRO_STARTUP: PASS");
            GetTree().Quit(0);
        }
    }

    public override void _Process(double delta)
    {
        if (_player is null) return;
        _hud.Text = _player.Telemetry;
        _acquisitionHud.Text = _player.AcquisitionTelemetry;
        _acquisitionHud.Visible = _showAcquisition;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("respawn"))
        {
            ResetToStart();
            return;
        }

        if (@event.IsActionPressed("toggle_debug"))
            _hud.Visible = !_hud.Visible;
        if (@event.IsActionPressed("toggle_acquisition_debug"))
            _showAcquisition = !_showAcquisition;

        int checkpoint = @event.IsActionPressed("debug_checkpoint_start") ? 0
            : @event.IsActionPressed("debug_checkpoint_mid") ? 1
            : @event.IsActionPressed("debug_checkpoint_corner") ? 2
            : @event.IsActionPressed("debug_checkpoint_ceiling") ? 3 : -1;
        if (checkpoint >= 0) TeleportToCheckpoint(checkpoint);
    }

    private void TeleportToCheckpoint(int checkpoint)
    {
        if (_course is null || checkpoint >= _course.DebugSpawns.Length) return;
        _player.GlobalPosition = _course.DebugSpawns[checkpoint];
        _player.Velocity = Vector3.Zero;
        _player.Climbing.ForceReset();
        GD.Print($"REPRO_CHECKPOINT {checkpoint + 1}");
    }

    private void ResetToStart()
    {
        if (_course is null) return;
        _player.GlobalPosition = _course.DebugSpawns[0];
        _player.Velocity = Vector3.Zero;
        _player.Climbing.ForceReset();
    }
}
