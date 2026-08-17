using Godot;

namespace Ascend.Player;

[GlobalClass]
public partial class LedgeTraversalConfig : Resource
{
    [Export] public float MinimumLedgeHeight { get; set; } = 0.8f;
    [Export] public float MaximumLedgeHeight { get; set; } = 2.5f;
    [Export] public float ForwardDetectionDistance { get; set; } = 1.2f;
    [Export] public float TopProbeHeight { get; set; } = 0.6f;
    [Export] public float MinimumSurfaceNormalY { get; set; } = 0.85f;
    [Export] public float MaximumFacingAngle { get; set; } = 45.0f;
    [Export] public float CharacterClearanceMargin { get; set; } = 0.2f;
    [Export] public float CatchDuration { get; set; } = 0.3f;
    [Export] public float PullVerticalDuration { get; set; } = 0.4f;
    [Export] public float PullForwardDuration { get; set; } = 0.3f;
    [Export] public float RecoveryDuration { get; set; } = 0.5f;
    [Export] public float CameraEaseStrength { get; set; } = 0.8f;
    [Export] public bool RequireJumpHeldToCatch { get; set; } = true;
    [Export] public bool AutoPullUp { get; set; } = true;
}