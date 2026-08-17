using Godot;

namespace Ascend.Player;

public readonly record struct MovementCalibrationResult(
    float PhysicsHz,
    float JumpApexHeight,
    float FlightTime,
    float WalkFlatRange,
    float SprintFlatRange,
    float ComfortableHorizontalRange,
    float LimitHorizontalRange,
    float AirControlAcceleration,
    float AirControlVelocityChange,
    float AirControlLateralDisplacement,
    float WalkableStepHeight)
{
    public string Summary() =>
        $"apex={JumpApexHeight:0.000}m flight={FlightTime:0.000}s " +
        $"walk={WalkFlatRange:0.000}m sprint={SprintFlatRange:0.000}m " +
        $"comfort={ComfortableHorizontalRange:0.000}m limit={LimitHorizontalRange:0.000}m " +
        $"airΔv={AirControlVelocityChange:0.000}m/s airLateral={AirControlLateralDisplacement:0.000}m step={WalkableStepHeight:0.000}m";
}

public static class MovementCalibration
{
    public const float DefaultPhysicsHz = 60f;
    public const float ComfortableRangeFactor = 0.72f;
    public const float LimitRangeFactor = 0.90f;

    // Mirrors PlayerMovement's fixed-step integration: launch moves for one tick,
    // gravity is applied before movement on subsequent airborne ticks.
    public static MovementCalibrationResult Measure(MovementConfig config, float physicsHz = DefaultPhysicsHz)
    {
        float dt = 1f / physicsHz;
        float y = 0;
        float velocityY = config.JumpVelocity;
        float apex = 0;
        int ticks = 0;
        do
        {
            y += velocityY * dt;
            apex = Mathf.Max(apex, y);
            ticks++;
            velocityY -= config.Gravity * dt;
        } while (y > 0 && ticks < 600);

        float flightTime = ticks * dt;
        float walkRange = config.WalkSpeed * flightTime;
        float sprintRange = config.SprintSpeed * flightTime;
        float airAcceleration = config.AirAcceleration * config.AirControl;
        float airVelocityChange = airAcceleration * flightTime;
        float airLateral = 0.5f * airAcceleration * flightTime * flightTime;
        return new MovementCalibrationResult(
            physicsHz,
            apex,
            flightTime,
            walkRange,
            sprintRange,
            sprintRange * ComfortableRangeFactor,
            sprintRange * LimitRangeFactor,
            airAcceleration,
            airVelocityChange,
            airLateral,
            config.WalkableStepHeight);
    }
}
