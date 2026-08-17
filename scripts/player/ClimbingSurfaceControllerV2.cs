using Godot;

namespace Ascend.Player;

/// <summary>
/// Minimal single-hand surface motor used only by the interactive v2 gym route.
/// The hand anchor acquires a wall; movement itself is a tangent-plane motor.
/// </summary>
public readonly struct SurfaceControllerV2Result
{
    public Vector3 CandidateVelocity { get; }
    public Vector3 WishDirection { get; }
    public Vector3 SurfaceNormal { get; }
    public Vector3 SurfaceUp { get; }
    public Vector3 SurfaceRight { get; }
    public Vector3 ScreenUp { get; }
    public Vector3 ScreenRight { get; }
    public Vector3 InputContribution { get; }
    public Vector3 ClearanceContribution { get; }
    public float ClearanceError { get; }
    public float AnchorDistance { get; }
    public Vector3 GrabNormal { get; }
    public float CurrentClearance { get; }

    public SurfaceControllerV2Result(Vector3 candidateVelocity, Vector3 wishDirection,
        Vector3 surfaceNormal, Vector3 surfaceUp, Vector3 surfaceRight, Vector3 screenUp, Vector3 screenRight,
        Vector3 inputContribution, Vector3 clearanceContribution,
        float clearanceError, float anchorDistance,
        Vector3 grabNormal, float currentClearance)
    {
        CandidateVelocity = candidateVelocity;
        WishDirection = wishDirection;
        SurfaceNormal = surfaceNormal;
        SurfaceUp = surfaceUp;
        SurfaceRight = surfaceRight;
        ScreenUp = screenUp;
        ScreenRight = screenRight;
        InputContribution = inputContribution;
        ClearanceContribution = clearanceContribution;
        ClearanceError = clearanceError;
        AnchorDistance = anchorDistance;
        GrabNormal = grabNormal;
        CurrentClearance = currentClearance;
    }
}

public sealed class ClimbingSurfaceControllerV2
{
    private const float Epsilon = 0.000001f;

    /// <summary>
    /// V2.1: motion runs against a stable support plane (backing wall) supplied by
    /// the caller; the convex hold normal is kept only as a grab diagnostic.
    /// </summary>
    public SurfaceControllerV2Result Step(Vector3 incomingVelocity, float delta,
        Vector3 bodyReference, Vector2 rawInput, ClimbingSurfaceFrame frame,
        ClimbingAnchorConstraint anchor, Vector3 supportNormal, Vector3 supportPoint, float targetClearance,
        float climbSpeed, float acceleration, float deceleration,
        float clearanceGain, float clearanceSpeed)
    {
        float dt = float.IsFinite(delta) && delta > Epsilon ? delta : 1f / 60f;
        Vector3 normal = NormalizeOr(supportNormal, NormalizeOr(frame.Normal, NormalizeOr(anchor.SurfaceNormal, Vector3.Forward)));
        Vector3 up = frame.Up;
        Vector3 right = frame.Right;
        Vector2 input = IsFinite(rawInput) ? rawInput.LimitLength(1f) : Vector2.Zero;
        Vector3 wish = SurfaceFrameBuilder.BuildWishDirection(input, frame);

        Vector3 velocity = IsFinite(incomingVelocity) ? incomingVelocity : Vector3.Zero;
        Vector3 tangent = velocity - normal * velocity.Dot(normal);
        Vector3 target = wish * Mathf.Max(0f, climbSpeed);
        float rate = input.LengthSquared() > 0.0001f ? Mathf.Max(0f, acceleration) : Mathf.Max(0f, deceleration);
        Vector3 driven = tangent.MoveToward(target, rate * dt);

        Vector3 planePoint = IsFinite(supportPoint) ? supportPoint
            : (IsFinite(anchor.Anchor) ? anchor.Anchor : bodyReference);
        float signedDistance = (bodyReference - planePoint).Dot(normal);
        float error = signedDistance - Mathf.Max(0f, targetClearance);
        float correction = Mathf.Clamp(-error * Mathf.Max(0f, clearanceGain),
            -Mathf.Max(0f, clearanceSpeed), Mathf.Max(0f, clearanceSpeed));
        Vector3 clearance = normal * correction;
        Vector3 candidate = driven + clearance;
        if (!IsFinite(candidate)) candidate = Vector3.Zero;
        float anchorDistance = IsFinite(anchor.Anchor) ? bodyReference.DistanceTo(anchor.Anchor) : 0f;
        return new SurfaceControllerV2Result(candidate, wish, normal, up, right, frame.ScreenUp, frame.ScreenRight,
            driven - tangent, clearance, error, anchorDistance,
            NormalizeOr(anchor.SurfaceNormal, normal), signedDistance);
    }

    private static Vector3 NormalizeOr(Vector3 value, Vector3 fallback) =>
        IsFinite(value) && value.LengthSquared() > Epsilon ? value.Normalized() : fallback;

    private static bool IsFinite(Vector2 value) => float.IsFinite(value.X) && float.IsFinite(value.Y);
    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
