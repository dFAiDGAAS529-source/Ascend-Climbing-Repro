using Godot;
using System;
using System.Linq;

public partial class ReproBootstrap : Node3D
{
    private ReproPlayerController _player = null!;
    private Label _hud = null!;
    private string _smoke = "";
    private int _watchdogFrames;
    public override void _Ready()
    {
        GD.Print("BOOTSTRAP_READY_ENTER");
        _player = GetNode<ReproPlayerController>("Player");
        _hud = GetNode<Label>("HUD/Panel/Readout");
        Input.MouseMode = Input.MouseModeEnum.Captured;
        _smoke = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--smoke-", StringComparison.Ordinal)) ?? "";
        GD.Print($"BOOTSTRAP_ARGS {string.Join(" ", OS.GetCmdlineUserArgs())}");
        GD.Print($"BOOTSTRAP_MODE {_smoke}");
        if (_smoke == "--smoke-grab-only-negative" || _smoke == "--smoke-edge-transfer-negative")
            _player.BeginSmoke(_smoke);
        if (OS.GetCmdlineUserArgs().Contains("--smoke-repro-startup"))
        { GD.Print("SMOKE_REPRO_STARTUP: PASS"); GetTree().Quit(0); }
        GD.Print("BOOTSTRAP_READY_EXIT");
    }
    public override void _Process(double delta)
    {
        if (_watchdogFrames == 0) GD.Print("FIRST_PROCESS");
        _hud.Text = _player.Telemetry;
        if (_smoke != "" && ++_watchdogFrames > 1800) _player.AbortSmokeTimeout();
        if (Input.IsActionJustPressed("respawn")) _player.ResetToStart();
        if (Input.IsActionJustPressed("toggle_debug")) _hud.Visible = !_hud.Visible;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_watchdogFrames == 0) GD.Print("FIRST_PHYSICS");
        if (_smoke != "") _player.TickSmoke();
    }
}
