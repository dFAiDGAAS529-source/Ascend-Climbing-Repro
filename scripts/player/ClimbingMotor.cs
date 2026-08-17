using Godot;

namespace Ascend.Player;

public readonly struct ClimbingMotorResult
{
    public Vector3 WishDirection { get; }
    public Vector3 ControlVelocity { get; }
    public Vector3 DeltaVelocity { get; }
    public bool InputActive { get; }
    public Vector3 ControlVelocityBeforeUpdate { get; }
    public Vector3 ActuallyAppliedMotorContribution { get; }

    public ClimbingMotorResult(Vector3 wishDirection, Vector3 controlVelocity, Vector3 deltaVelocity, bool inputActive,
        Vector3 controlVelocityBeforeUpdate = default)
    {
        WishDirection = wishDirection;
        ControlVelocity = controlVelocity;
        DeltaVelocity = deltaVelocity;
        InputActive = inputActive;
        ControlVelocityBeforeUpdate = controlVelocityBeforeUpdate;
        ActuallyAppliedMotorContribution = controlVelocity;
    }
}

public sealed class ClimbingMotor
{
    private readonly Vector3[] _outwardBlockNormals = new Vector3[6];
    private readonly Vector3[] _inwardBlockNormals = new Vector3[8];
    private int _outwardBlockCount;
    private int _inwardBlockCount;

    public ClimbingMotorResult LastResult { get; private set; }
    public Vector3 ControlVelocity { get; private set; }

    public void Reset()
    {
        ControlVelocity = Vector3.Zero;
        _outwardBlockCount = _inwardBlockCount = 0;
        LastResult = new ClimbingMotorResult(Vector3.Zero, Vector3.Zero, Vector3.Zero, false, Vector3.Zero);
    }

    public ClimbingMotorResult Step(Vector3 currentVelocity, Vector2 input, Basis cameraBasis, float delta, ClimbingConfig config)
    {
        if (!currentVelocity.IsFinite() || !float.IsFinite(delta) || delta <= 0f)
        {
            Reset();
            return LastResult;
        }

        float deadzone = Mathf.Clamp(config.ClimbInputDeadzone, 0f, 0.99f);
        float inputLength = input.Length();
        bool inputActive = float.IsFinite(inputLength) && inputLength > deadzone;
        Vector3 wish = Vector3.Zero;
        if (inputActive)
        {
            Vector3 forward = -cameraBasis.Z;
            Vector3 right = cameraBasis.X;
            if (!forward.IsFinite() || !right.IsFinite() || forward.LengthSquared() < 0.000001f || right.LengthSquared() < 0.000001f)
            {
                inputActive = false;
            }
            else
            {
                forward = forward.Normalized();
                right = right.Normalized();
                wish = right * input.X + forward * -input.Y;
                if (!wish.IsFinite() || wish.LengthSquared() < 0.000001f) inputActive = false;
                else wish = wish.Normalized();
            }
        }

        Vector3 previous = ControlVelocity.IsFinite() ? ControlVelocity : Vector3.Zero;
        if (inputActive)
        {
            Vector3 target = wish * Mathf.Max(0f, config.ClimbMotorTargetSpeed);
            target = ApplyPersistentBlocks(target);
            ControlVelocity = previous.MoveToward(target, Mathf.Max(0f, config.ClimbMotorAcceleration) * delta);
        }
        else
        {
            float braking = Mathf.Max(0f, config.ClimbMotorBraking);
            float stopSpeed = Mathf.Max(0f, config.ClimbMotorStopSpeed);
            float speed = previous.Length();
            if (speed <= stopSpeed)
            {
                ControlVelocity = Vector3.Zero;
            }
            else
            {
                float brakeAmount = braking * delta;
                if (!float.IsFinite(brakeAmount) || brakeAmount <= 0f)
                {
                    ControlVelocity = Vector3.Zero;
                }
                else
                {
                    Vector3 direction = previous / speed;
                    float newSpeed = Mathf.Max(speed - brakeAmount, stopSpeed);
                    ControlVelocity = direction * newSpeed;
                    if (ControlVelocity.Length() <= stopSpeed) ControlVelocity = Vector3.Zero;
                }
            }
            if (ControlVelocity == Vector3.Zero)
            {
                _outwardBlockCount = _inwardBlockCount = 0;
            }
            wish = Vector3.Zero;
        }

        if (!ControlVelocity.IsFinite()) ControlVelocity = Vector3.Zero;
        Vector3 change = ControlVelocity - previous;
        if (!change.IsFinite()) change = Vector3.Zero;
        LastResult = new ClimbingMotorResult(wish, ControlVelocity, change, inputActive, previous);
        return LastResult;
    }

    public void RemoveOutwardComponent(Vector3 normal)
    {
        RecordBlock(normal, _outwardBlockNormals, ref _outwardBlockCount);
        RemoveComponent(normal, removePositive: true);
    }

    public void RemoveInwardComponent(Vector3 normal)
    {
        RecordBlock(normal, _inwardBlockNormals, ref _inwardBlockCount);
        RemoveComponent(normal, removePositive: false);
    }

    public void RemoveUnrealizedComponent(Vector3 normal, float maximumAmount)
    {
        if (!normal.IsFinite() || normal.LengthSquared() < 0.000001f || !float.IsFinite(maximumAmount) || maximumAmount <= 0f) return;
        normal = normal.Normalized();
        float controlledSpeed = ControlVelocity.Dot(normal);
        if (controlledSpeed <= 0f) return;
        ControlVelocity -= normal * Mathf.Min(controlledSpeed, maximumAmount);
        if (!ControlVelocity.IsFinite()) ControlVelocity = Vector3.Zero;
    }

    private Vector3 ApplyPersistentBlocks(Vector3 target)
    {
        target = ApplyBlocks(target, _outwardBlockNormals, ref _outwardBlockCount, removePositive: true);
        return ApplyBlocks(target, _inwardBlockNormals, ref _inwardBlockCount, removePositive: false);
    }

    private static Vector3 ApplyBlocks(Vector3 target, Vector3[] normals, ref int count, bool removePositive)
    {
        int write = 0;
        for (int i = 0; i < count; i++)
        {
            Vector3 normal = normals[i];
            float speed = target.Dot(normal);
            bool stillBlocked = removePositive ? speed > 0f : speed < 0f;
            if (!stillBlocked) continue;
            target -= normal * speed;
            normals[write++] = normal;
        }
        count = write;
        return target;
    }

    private static void RecordBlock(Vector3 normal, Vector3[] normals, ref int count)
    {
        if (!normal.IsFinite() || normal.LengthSquared() < 0.000001f) return;
        normal = normal.Normalized();
        for (int i = 0; i < count; i++)
        {
            if (normals[i].Dot(normal) > 0.999f) return;
        }
        if (count < normals.Length) normals[count++] = normal;
    }

    private void RemoveComponent(Vector3 normal, bool removePositive)
    {
        if (!normal.IsFinite() || normal.LengthSquared() < 0.000001f || !ControlVelocity.IsFinite()) return;
        normal = normal.Normalized();
        float speed = ControlVelocity.Dot(normal);
        if ((removePositive && speed > 0f) || (!removePositive && speed < 0f)) ControlVelocity -= normal * speed;
        if (!ControlVelocity.IsFinite()) ControlVelocity = Vector3.Zero;
    }
}

internal static class ClimbingMotorVectorExtensions
{
    public static bool IsFinite(this Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
