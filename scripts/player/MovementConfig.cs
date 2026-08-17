using Godot;

namespace Ascend.Player;

[GlobalClass]
public partial class MovementConfig : Resource
{
    [Export] public float WalkSpeed { get; set; } = 5f;
    [Export] public float SprintSpeed { get; set; } = 7.8f;
    [Export] public float GroundAcceleration { get; set; } = 30f;
    [Export] public float GroundDeceleration { get; set; } = 34f;
    [Export] public float AirAcceleration { get; set; } = 8.5f;
    [Export(PropertyHint.Range, "0,1")] public float AirControl { get; set; } = 0.65f;
    [Export] public float Gravity { get; set; } = 21f;
    [Export] public float JumpVelocity { get; set; } = 7.35f;
    [Export] public float WalkableStepHeight { get; set; } = 0f;
    [Export] public float CoyoteTime { get; set; } = 0.10f;
    [Export] public float JumpBufferTime { get; set; } = 0.12f;
    [Export] public float MouseSensitivity { get; set; } = 0.0022f;
    [Export] public float MinimumPitch { get; set; } = -89f;
    [Export] public float MaximumPitch { get; set; } = 89f;
    [Export] public float BaseFov { get; set; } = 75f;
    [Export] public float SprintFov { get; set; } = 82f;
    [Export] public float FovChangeSpeed { get; set; } = 9f;
    [Export] public float FallRespawnHeight { get; set; } = -14f;
}
