using Godot;

namespace Ascend.Player;

public enum SurfaceFrameMode
{
    Wall,
    Ceiling,
    CrossSurface
}

/// <summary>
/// R4A surface-aware climbing frame. Normal/Up/Right form the canonical physical
/// basis built once by SurfaceFrameBuilder; ScreenUp/ScreenRight are a diagnostic
/// camera-relative layer that no longer drives the W/A/S/D mapping (T1).
/// </summary>
public readonly struct ClimbingSurfaceFrame
{
    public Vector3 Normal { get; }
    public Vector3 Up { get; }
    public Vector3 Right { get; }
    public Vector3 ScreenUp { get; }
    public Vector3 ScreenRight { get; }
    public bool BaseAlignmentFallbackUsed { get; }
    public bool CameraReferenceZeroed { get; }
    public float NormalAngleDegrees { get; }
    public float NormalAngleBetweenHands { get; }
    public SurfaceFrameMode Mode { get; }

    public ClimbingSurfaceFrame(Vector3 normal, Vector3 up, Vector3 right,
        bool baseAlignmentFallbackUsed, bool cameraReferenceZeroed, float normalAngleDegrees,
        SurfaceFrameMode mode = SurfaceFrameMode.Wall, float normalAngleBetweenHands = 0f,
        Vector3 screenUp = default, Vector3 screenRight = default)
    {
        Normal = normal;
        Up = up;
        Right = right;
        ScreenUp = IsFinite(screenUp) && screenUp.LengthSquared() > 0.000001f ? screenUp.Normalized() : up;
        ScreenRight = IsFinite(screenRight) && screenRight.LengthSquared() > 0.000001f ? screenRight.Normalized() : right;
        BaseAlignmentFallbackUsed = baseAlignmentFallbackUsed;
        CameraReferenceZeroed = cameraReferenceZeroed;
        NormalAngleDegrees = normalAngleDegrees;
        Mode = mode;
        NormalAngleBetweenHands = normalAngleBetweenHands;
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}

public readonly struct ClimbingAnchorConstraint
{
    public bool Active { get; }
    public Vector3 Anchor { get; }
    public Vector3 SurfaceNormal { get; }

    public ClimbingAnchorConstraint(bool active, Vector3 anchor, Vector3 surfaceNormal)
    {
        Active = active;
        Anchor = anchor;
        SurfaceNormal = surfaceNormal;
    }

    public static ClimbingAnchorConstraint Inactive => new(false, Vector3.Zero, Vector3.Zero);
}

public readonly struct SingleHandClimbingResult
{
    public bool Active { get; }
    public int ActiveHandCount { get; }
    public bool LeftActive { get; }
    public bool RightActive { get; }
    public bool InputActive { get; }
    public bool HardLimitApplied { get; }
    public bool ConstraintConflict { get; }
    public Vector2 RawInput { get; }
    public Vector3 SurfaceNormal => CombinedSurfaceNormal;
    public Vector3 CombinedSurfaceNormal { get; }
    public Vector3 AnchorPosition => LeftActive ? LeftAnchor : RightAnchor;
    public Vector3 LeftAnchor { get; }
    public Vector3 RightAnchor { get; }
    public Vector3 ConstraintOrigin { get; }
    public float AnchorDistance => LeftActive ? LeftDistance : RightDistance;
    public float LeftDistance { get; }
    public float RightDistance { get; }
    public float Stretch => LeftActive ? LeftStretch : RightStretch;
    public float LeftStretch { get; }
    public float RightStretch { get; }
    public Vector3 WishDirection { get; }
    public Vector3 VelocityInput { get; }
    public Vector3 ClimbInputContribution => SharedInputContribution;
    public Vector3 SharedInputContribution { get; }
    public Vector3 LeftConstraintDelta { get; }
    public Vector3 RightConstraintDelta { get; }
    public Vector3 TetherContribution { get; }
    public Vector3 SurfaceSupportContribution { get; }
    public Vector3 LeftTetherContribution { get; }
    public Vector3 RightTetherContribution { get; }
    public Vector3 CombinedLoadBearingContribution { get; }
    public float LeftOutwardRadialVelocity { get; }
    public float RightOutwardRadialVelocity { get; }
    public float LeftLoadBearingStrength { get; }
    public float RightLoadBearingStrength { get; }
    public Vector3 LeftLoadBearingContribution { get; }
    public Vector3 RightLoadBearingContribution { get; }
    public float LeftPredictedAnchorDistance { get; }
    public float RightPredictedAnchorDistance { get; }
    public Vector3 FrictionContribution { get; }
    public Vector3 HardLimitContribution { get; }
    public Vector3 LeftHardLimitContribution { get; }
    public Vector3 RightHardLimitContribution { get; }
    public Vector3 CandidateVelocity { get; }
    public ClimbingSurfaceFrame SurfaceFrame { get; }
    public Vector3 WishNormalComponent { get; }
    public bool NormalConflict { get; }
    public bool FrameFallback => SurfaceFrame.BaseAlignmentFallbackUsed || SurfaceFrame.CameraReferenceZeroed;

    public SingleHandClimbingResult(bool active, int activeHandCount, bool leftActive, bool rightActive,
        bool inputActive, bool hardLimitApplied, bool constraintConflict, Vector2 rawInput,
        Vector3 combinedSurfaceNormal, Vector3 leftAnchor, Vector3 rightAnchor, Vector3 constraintOrigin,
        float leftDistance, float rightDistance, float leftStretch, float rightStretch, Vector3 wishDirection,
        Vector3 velocityInput, Vector3 sharedInputContribution, Vector3 leftConstraintDelta,
        Vector3 rightConstraintDelta, Vector3 tetherContribution, Vector3 leftTetherContribution,
        Vector3 rightTetherContribution, Vector3 combinedLoadBearingContribution,
        float leftOutwardRadialVelocity, float rightOutwardRadialVelocity,
        float leftLoadBearingStrength, float rightLoadBearingStrength,
        Vector3 leftLoadBearingContribution, Vector3 rightLoadBearingContribution,
        float leftPredictedAnchorDistance, float rightPredictedAnchorDistance,
        Vector3 frictionContribution, Vector3 hardLimitContribution, Vector3 leftHardLimitContribution,
        Vector3 rightHardLimitContribution, Vector3 candidateVelocity,
        ClimbingSurfaceFrame surfaceFrame, Vector3 wishNormalComponent, bool normalConflict)
    {
        Active = active;
        ActiveHandCount = activeHandCount;
        LeftActive = leftActive;
        RightActive = rightActive;
        InputActive = inputActive;
        HardLimitApplied = hardLimitApplied;
        ConstraintConflict = constraintConflict;
        RawInput = rawInput;
        CombinedSurfaceNormal = combinedSurfaceNormal;
        LeftAnchor = leftAnchor;
        RightAnchor = rightAnchor;
        ConstraintOrigin = constraintOrigin;
        LeftDistance = leftDistance;
        RightDistance = rightDistance;
        LeftStretch = leftStretch;
        RightStretch = rightStretch;
        WishDirection = wishDirection;
        VelocityInput = velocityInput;
        SharedInputContribution = sharedInputContribution;
        LeftConstraintDelta = leftConstraintDelta;
        RightConstraintDelta = rightConstraintDelta;
        TetherContribution = tetherContribution;
        LeftTetherContribution = leftTetherContribution;
        RightTetherContribution = rightTetherContribution;
        CombinedLoadBearingContribution = combinedLoadBearingContribution;
        LeftOutwardRadialVelocity = leftOutwardRadialVelocity;
        RightOutwardRadialVelocity = rightOutwardRadialVelocity;
        LeftLoadBearingStrength = leftLoadBearingStrength;
        RightLoadBearingStrength = rightLoadBearingStrength;
        LeftLoadBearingContribution = leftLoadBearingContribution;
        RightLoadBearingContribution = rightLoadBearingContribution;
        LeftPredictedAnchorDistance = leftPredictedAnchorDistance;
        RightPredictedAnchorDistance = rightPredictedAnchorDistance;
        FrictionContribution = frictionContribution;
        HardLimitContribution = hardLimitContribution;
        LeftHardLimitContribution = leftHardLimitContribution;
        RightHardLimitContribution = rightHardLimitContribution;
        CandidateVelocity = candidateVelocity;
        SurfaceFrame = surfaceFrame;
        WishNormalComponent = wishNormalComponent;
        NormalConflict = normalConflict;
    }

    private static ClimbingSurfaceFrame EmptyFrame => new(Vector3.Zero, Vector3.Zero, Vector3.Zero, false, false, 0f);

    public static SingleHandClimbingResult Inactive(Vector3 velocity) => new(false, 0, false, false,
        false, false, false, Vector2.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero,
        0f, 0f, 0f, 0f, Vector3.Zero, velocity, Vector3.Zero, Vector3.Zero, Vector3.Zero,
        Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero, 0f, 0f, 0f, 0f,
        Vector3.Zero, Vector3.Zero, 0f, 0f, Vector3.Zero, Vector3.Zero, Vector3.Zero,
        Vector3.Zero, velocity, EmptyFrame, Vector3.Zero, false);
}

/// <summary>
/// Stateless shared climbing solve. The original R1 overload remains the one-hand regression path.
/// The solver never owns body state and never calls MoveAndSlide.
/// </summary>
public sealed class SingleHandClimbingSolver
{
    private const float Epsilon = 0.000001f;
    private const int TwoHandHardLimitIterations = 3;
    private const float DegenerateNormalDot = 0.94f;

    // Compatibility helpers for the legacy regression solver. The T1 builder is
    // the sole implementation of the physical frame math.
    internal static ClimbingSurfaceFrame BuildSurfaceFrame(Vector3 surfaceNormal, Basis cameraBasis)
        => SurfaceFrameBuilder.BuildWallFrame(surfaceNormal, cameraBasis);

    // R4B: ceiling surfaces degenerate the world-up projection, so the input basis
    // is camera-yaw-relative: camera forward/right are projected on the plane.
    // The forward reference decays smoothly to zero near the pole instead of
    // snapping, so no flicker or NaN appears when the camera looks straight along it.
    internal static ClimbingSurfaceFrame BuildCeilingSurfaceFrame(Vector3 surfaceNormal, Basis cameraBasis)
        => SurfaceFrameBuilder.BuildCeilingFrame(surfaceNormal, -cameraBasis.Z, default, false);

    internal static SurfaceFrameMode ClassifyFrameMode(Vector3 surfaceNormal)
    {
        return SurfaceFrameBuilder.ClassifyMode(surfaceNormal);
    }

    // R4B cross-surface normal policy. Normals close to the combined normal blend
    // into one frame (SINGLE_SURFACE, existing behaviour). Past the split angle the
    // frame averages two per-side corner frames, which keeps both walls usable for
    // directional input without alternating between them or flipping the basis.
    internal static ClimbingSurfaceFrame ResolveFrame(
        ClimbingAnchorConstraint left, ClimbingAnchorConstraint right, Vector3 combinedNormal,
        float blendDot, float splitDot, Basis cameraBasis, out float normalAngleBetweenHands)
    {
        normalAngleBetweenHands = 0f;
        bool leftActive = left.Active, rightActive = right.Active;
        if (!leftActive || !rightActive)
        {
            Vector3 singleNormal = leftActive ? left.SurfaceNormal : rightActive ? right.SurfaceNormal : combinedNormal;
            return Mathf.Abs(singleNormal.Y) >= (float)DegenerateNormalDot
                ? BuildCeilingSurfaceFrame(singleNormal, cameraBasis)
                : BuildSurfaceFrame(singleNormal, cameraBasis);
        }

        float handDot = Mathf.Clamp(left.SurfaceNormal.Dot(right.SurfaceNormal), -1f, 1f);
        normalAngleBetweenHands = Mathf.RadToDeg(Mathf.Acos(handDot));
        if (handDot >= splitDot)
        {
            return Mathf.Abs(combinedNormal.Y) >= (float)DegenerateNormalDot
                ? BuildCeilingSurfaceFrame(combinedNormal, cameraBasis)
                : BuildSurfaceFrame(combinedNormal, cameraBasis);
        }

        ClimbingSurfaceFrame leftFrame = Mathf.Abs(left.SurfaceNormal.Y) >= (float)DegenerateNormalDot
            ? BuildCeilingSurfaceFrame(left.SurfaceNormal, cameraBasis)
            : BuildSurfaceFrame(left.SurfaceNormal, cameraBasis);
        ClimbingSurfaceFrame rightFrame = Mathf.Abs(right.SurfaceNormal.Y) >= (float)DegenerateNormalDot
            ? BuildCeilingSurfaceFrame(right.SurfaceNormal, cameraBasis)
            : BuildSurfaceFrame(right.SurfaceNormal, cameraBasis);
        Vector3 up = NormalizeOr(leftFrame.Up + rightFrame.Up, Vector3.Up);
        Vector3 rightDirection = NormalizeOr(up.Cross(combinedNormal),
            NormalizeOr(Vector3.Up.Cross(combinedNormal), Vector3.Right));
        up = NormalizeOr(combinedNormal.Cross(rightDirection), up);
        Vector3 screenUp = NormalizeOr(leftFrame.ScreenUp + rightFrame.ScreenUp, up);
        Vector3 screenRight = NormalizeOr(screenUp.Cross(combinedNormal), rightDirection);
        screenUp = NormalizeOr(combinedNormal.Cross(screenRight), screenUp);
        float angle = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(combinedNormal.Dot(Vector3.Up), -1f, 1f)));
        return new ClimbingSurfaceFrame(combinedNormal, up, rightDirection, false, false,
            float.IsFinite(angle) ? angle : 90f, SurfaceFrameMode.CrossSurface, normalAngleBetweenHands,
            screenUp, screenRight);
    }

    public SingleHandClimbingResult LastResult { get; private set; } = SingleHandClimbingResult.Inactive(Vector3.Zero);

    public static Vector3 GetConstraintOrigin(Vector3 bodyPosition, ClimbingConfig config) =>
        bodyPosition + Vector3.Up * Mathf.Max(0f, config.R1ConstraintOriginHeight);

    public SingleHandClimbingResult Step(Vector3 currentVelocity, float delta, Vector3 anchorPosition,
        Vector3 constraintOrigin, Vector3 surfaceNormal, Vector2 movementInput, Basis cameraBasis, ClimbingConfig config) =>
        Step(currentVelocity, delta, constraintOrigin, movementInput, cameraBasis, config,
            new ClimbingAnchorConstraint(true, anchorPosition, surfaceNormal), ClimbingAnchorConstraint.Inactive);

    public SingleHandClimbingResult Step(Vector3 currentVelocity, float delta, Vector3 constraintOrigin,
        Vector2 movementInput, Basis cameraBasis, ClimbingConfig config,
        ClimbingAnchorConstraint leftConstraint, ClimbingAnchorConstraint rightConstraint)
    {
        float dt = float.IsFinite(delta) && delta > Epsilon ? delta : 1f / 60f;
        Vector3 velocityInput = IsFinite(currentVelocity) ? currentVelocity : Vector3.Zero;
        Vector3 origin = IsFinite(constraintOrigin) ? constraintOrigin : Vector3.Zero;
        ClimbingAnchorConstraint left = Sanitize(leftConstraint, origin);
        ClimbingAnchorConstraint right = Sanitize(rightConstraint, origin);
        int activeHandCount = (left.Active ? 1 : 0) + (right.Active ? 1 : 0);
        if (activeHandCount == 0)
        {
            LastResult = SingleHandClimbingResult.Inactive(velocityInput);
            return LastResult;
        }

        Vector3 combinedNormal = CombineNormals(left, right);
        bool normalConflict = left.Active && right.Active
            && left.SurfaceNormal.Dot(right.SurfaceNormal) < 0.94f;
        Vector2 rawInput = IsFinite(movementInput) ? movementInput.LimitLength(1f) : Vector2.Zero;
        bool inputActive = rawInput.Length() > Mathf.Clamp(config.ClimbInputDeadzone, 0f, 0.99f);
        float blendDot = Mathf.Cos(Mathf.DegToRad(Mathf.Clamp(config.CrossSurfaceBlendAngle, 0f, 90f)));
        float splitDot = Mathf.Cos(Mathf.DegToRad(Mathf.Clamp(config.CrossSurfaceSplitAngle, 0f, 120f)));
        ClimbingSurfaceFrame frame = ResolveFrame(left, right, combinedNormal, blendDot, splitDot, cameraBasis,
            out float normalAngleBetweenHands);
        Vector3 wish = inputActive ? BuildWishDirection(rawInput, frame) : Vector3.Zero;
        Vector3 wishNormalComponent = combinedNormal * wish.Dot(combinedNormal);
        Vector3 candidate = velocityInput;

        Vector3 sharedInputContribution = Vector3.Zero;
        if (inputActive)
        {
            Vector3 surfaceVelocity = candidate - combinedNormal * candidate.Dot(combinedNormal);
            Vector3 target = wish * Mathf.Max(0f, config.R1TargetClimbSpeed);
            Vector3 updated = surfaceVelocity.MoveToward(target, Mathf.Max(0f, config.R1ClimbAcceleration) * dt);
            sharedInputContribution = updated - surfaceVelocity;
            candidate += sharedInputContribution;
        }

        bool preserveDualMotorProgress = activeHandCount == 2 && inputActive && !normalConflict;
        float maximumReach = Mathf.Max(config.R1SlackDistance + Epsilon, config.R1HardReachDistance);
        bool wishProgressFeasible = preserveDualMotorProgress
            && HasFeasibleWishProgress(origin, wish, dt, left, right, maximumReach,
                Mathf.Max(0f, config.R1TargetClimbSpeed));
        Vector3 loadCandidate = candidate;
        if (preserveDualMotorProgress)
        {
            // Compatible dual-hand anchors are unilateral constraints: support
            // non-commanded separation here, but let the strict hard limit decide
            // how much positive motor progress remains geometrically feasible.
            float commandedWishSpeed = Mathf.Max(0f, candidate.Dot(wish));
            loadCandidate -= wish * commandedWishSpeed;
        }

        Vector3 leftLoad = CalculateLoadBearing(loadCandidate, origin, left, dt, config,
            out float leftOutwardSpeed, out float leftLoadStrength, out float leftPredictedDistance);
        Vector3 rightLoad = CalculateLoadBearing(loadCandidate, origin, right, dt, config,
            out float rightOutwardSpeed, out float rightLoadStrength, out float rightPredictedDistance);
        if (wishProgressFeasible)
        {
            leftLoad = PreserveSurfaceConstraintDelta(leftLoad, combinedNormal, wish);
            rightLoad = PreserveSurfaceConstraintDelta(rightLoad, combinedNormal, wish);
        }
        // Two hands on the same radial line share one support response. Independent
        // corner directions remain independently constrainable.
        Vector3 combinedLoad = Vector3.Zero;
        if (left.Active && right.Active && leftLoad.LengthSquared() > Epsilon && rightLoad.LengthSquared() > Epsilon)
        {
            Vector3 leftDirection = leftLoad.Normalized();
            Vector3 rightDirection = rightLoad.Normalized();
            if (Mathf.Abs(leftDirection.Dot(rightDirection)) > 0.94f)
                combinedLoad = leftLoad.LengthSquared() >= rightLoad.LengthSquared() ? leftLoad : rightLoad;
            else
                combinedLoad = leftLoad + rightLoad;
        }
        else
            combinedLoad = leftLoad + rightLoad;
        candidate += combinedLoad;

        Vector3 leftSoft = ApplySoftConstraint(ref candidate, origin, left, dt, config, combinedNormal, wish,
            wishProgressFeasible, out float leftDistance, out float leftStretch);
        Vector3 rightSoft = ApplySoftConstraint(ref candidate, origin, right, dt, config, combinedNormal, wish,
            wishProgressFeasible, out float rightDistance, out float rightStretch);
        Vector3 tetherContribution = leftSoft + rightSoft;

        float dragRate = inputActive ? config.R1ActiveDrag : config.R1IdleDrag;
        float retained = Mathf.Exp(-Mathf.Max(0f, dragRate) * dt);
        // Idle drag damps along-surface jitter while the normal (support) share is
        // still bled by the tether; bleed the normal share only when the anchor is
        // well aligned so a hanging body does not free-fall and snap back.
        Vector3 frictionContribution = candidate * retained - candidate;
        candidate += frictionContribution;

        Vector3 beforeHardLimit = candidate;
        Vector3 leftHard = Vector3.Zero;
        Vector3 rightHard = Vector3.Zero;
        int hardIterations = activeHandCount == 2 ? TwoHandHardLimitIterations : 1;
        for (int iteration = 0; iteration < hardIterations; iteration++)
        {
            leftHard += ApplyHardLimit(ref candidate, origin, left, dt, config);
            rightHard += ApplyHardLimit(ref candidate, origin, right, dt, config);
        }

        float maximumDistance = maximumReach;
        bool reachConflict = ViolatesHardLimit(origin, candidate, dt, left, maximumDistance)
            || ViolatesHardLimit(origin, candidate, dt, right, maximumDistance);
        bool incompatibleAnchors = left.Active && right.Active
            && left.Anchor.DistanceTo(right.Anchor) > maximumDistance * 2f + 0.001f;
        bool constraintConflict = normalConflict || reachConflict || incompatibleAnchors;

        if (constraintConflict)
        {
            Vector3 beforeFallback = candidate;
            if (OriginSatisfies(origin, left, maximumDistance) && OriginSatisfies(origin, right, maximumDistance))
                candidate = FindSafeScaledVelocity(beforeHardLimit, origin, dt, left, right, maximumDistance);
            else
                candidate = CapConflictVelocity(candidate, velocityInput);

            Vector3 fallbackDelta = candidate - beforeFallback;
            if (left.Active && right.Active)
            {
                leftHard += fallbackDelta * 0.5f;
                rightHard += fallbackDelta * 0.5f;
            }
            else if (left.Active) leftHard += fallbackDelta;
            else rightHard += fallbackDelta;
        }

        if (!IsFinite(candidate))
        {
            Vector3 finiteFallback = CapConflictVelocity(Vector3.Zero, velocityInput);
            candidate = finiteFallback;
            constraintConflict = true;
        }

        Vector3 hardLimitContribution = candidate - beforeHardLimit;
        Vector3 accountedHard = leftHard + rightHard;
        Vector3 accountingDelta = hardLimitContribution - accountedHard;
        if (accountingDelta.LengthSquared() > Epsilon)
        {
            if (left.Active && right.Active)
            {
                leftHard += accountingDelta * 0.5f;
                rightHard += accountingDelta * 0.5f;
            }
            else if (left.Active) leftHard += accountingDelta;
            else rightHard += accountingDelta;
        }

        bool hardLimitApplied = hardLimitContribution.LengthSquared() > Epsilon;
        LastResult = new SingleHandClimbingResult(true, activeHandCount, left.Active, right.Active,
            inputActive, hardLimitApplied, constraintConflict, rawInput, combinedNormal,
            left.Active ? left.Anchor : Vector3.Zero, right.Active ? right.Anchor : Vector3.Zero, origin,
            leftDistance, rightDistance, leftStretch, rightStretch, wish, velocityInput,
            sharedInputContribution, leftSoft + leftHard, rightSoft + rightHard, tetherContribution,
            leftSoft, rightSoft,
            combinedLoad, leftOutwardSpeed, rightOutwardSpeed, leftLoadStrength, rightLoadStrength,
            leftLoad, rightLoad, leftPredictedDistance, rightPredictedDistance,
            frictionContribution, hardLimitContribution, leftHard, rightHard,
            candidate, frame, wishNormalComponent, normalConflict);
        return LastResult;
    }

    private static Vector3 CalculateLoadBearing(Vector3 candidate, Vector3 origin,
        ClimbingAnchorConstraint constraint, float dt, ClimbingConfig config,
        out float outwardSpeed, out float strength, out float predictedDistance)
    {
        outwardSpeed = 0f;
        strength = 0f;
        predictedDistance = 0f;
        if (!constraint.Active) return Vector3.Zero;
        Vector3 radial = origin - constraint.Anchor;
        float distance = radial.Length();
        if (!float.IsFinite(distance) || distance <= Epsilon) return Vector3.Zero;
        Vector3 radialDirection = radial / distance;
        outwardSpeed = Mathf.Max(0f, candidate.Dot(radialDirection));
        float braking = Mathf.Max(Epsilon, config.LoadBearingBraking);
        predictedDistance = distance + outwardSpeed * dt + outwardSpeed * outwardSpeed / (2f * braking);
        if (outwardSpeed <= Epsilon) return Vector3.Zero;

        // Velocity-level support runs before the positional tether. Remove only
        // separation velocity; tangent and inward motion remain untouched.
        strength = 1f;
        Vector3 delta = -radialDirection * outwardSpeed;
        return IsFinite(delta) ? delta : Vector3.Zero;
    }

    private static Vector3 PreserveSurfaceConstraintDelta(Vector3 delta, Vector3 surfaceNormal, Vector3 wish)
    {
        Vector3 normal = NormalizeOr(surfaceNormal, Vector3.Forward);
        Vector3 normalDelta = normal * delta.Dot(normal);
        Vector3 tangentDelta = delta - normalDelta;
        float opposingWish = Mathf.Min(0f, tangentDelta.Dot(wish));
        Vector3 preserved = normalDelta + tangentDelta - wish * opposingWish;
        return IsFinite(preserved) ? preserved : Vector3.Zero;
    }

    private static Vector3 ApplySoftConstraint(ref Vector3 candidate, Vector3 origin,
        ClimbingAnchorConstraint constraint, float dt, ClimbingConfig config, Vector3 surfaceNormal, Vector3 wish,
        bool wishProgressFeasible, out float distance, out float stretch)
    {
        distance = 0f;
        stretch = 0f;
        if (!constraint.Active) return Vector3.Zero;
        Vector3 radial = origin - constraint.Anchor;
        distance = radial.Length();
        if (!float.IsFinite(distance)) distance = 0f;
        float slack = Mathf.Max(0f, config.R1SlackDistance);
        stretch = Mathf.Max(0f, distance - slack);
        if (stretch <= 0f) return Vector3.Zero;

        Vector3 radialDirection = distance > Epsilon ? radial / distance : constraint.SurfaceNormal;
        float strongStart = Mathf.Max(slack, config.R1StrongStretchDistance);
        float hardReach = Mathf.Max(strongStart + Epsilon, config.R1HardReachDistance);
        float strongBlend = Mathf.Clamp((distance - strongStart) / (hardReach - strongStart), 0f, 1f);
        float strengthMultiplier = Mathf.Lerp(1f, Mathf.Max(1f, config.R1StrongTetherMultiplier), strongBlend);
        float inwardDelta = stretch * Mathf.Max(0f, config.R1TetherStrength) * strengthMultiplier * dt;
        float outwardSpeed = Mathf.Max(0f, candidate.Dot(radialDirection));
        float dampingFraction = 1f - Mathf.Exp(-Mathf.Max(0f, config.R1TetherDamping) * dt);
        Vector3 delta = -radialDirection * (inwardDelta + outwardSpeed * dampingFraction);
        if (!IsFinite(delta)) return Vector3.Zero;
        if (wishProgressFeasible) delta = PreserveSurfaceConstraintDelta(delta, surfaceNormal, wish);
        candidate += delta;
        return delta;
    }

    private static bool HasFeasibleWishProgress(Vector3 origin, Vector3 wish, float dt,
        ClimbingAnchorConstraint left, ClimbingAnchorConstraint right, float maximumDistance, float targetSpeed)
    {
        if (dt <= Epsilon || targetSpeed <= Epsilon || wish.LengthSquared() <= Epsilon) return false;
        Vector3 proposed = NormalizeOr(wish, Vector3.Zero) * targetSpeed;
        if (!ViolatesHardLimit(origin, proposed, dt, left, maximumDistance)
            && !ViolatesHardLimit(origin, proposed, dt, right, maximumDistance)) return true;

        float low = 0f;
        float high = targetSpeed;
        for (int i = 0; i < 12; i++)
        {
            float middle = (low + high) * 0.5f;
            Vector3 velocity = NormalizeOr(wish, Vector3.Zero) * middle;
            bool violates = ViolatesHardLimit(origin, velocity, dt, left, maximumDistance)
                || ViolatesHardLimit(origin, velocity, dt, right, maximumDistance);
            if (violates) high = middle;
            else low = middle;
        }
        return low * dt > Epsilon;
    }

    private static Vector3 ApplyHardLimit(ref Vector3 candidate, Vector3 origin, ClimbingAnchorConstraint constraint,
        float dt, ClimbingConfig config)
    {
        if (!constraint.Active) return Vector3.Zero;
        float maximumDistance = Mathf.Max(config.R1SlackDistance + Epsilon, config.R1HardReachDistance);
        Vector3 predictedRadial = origin + candidate * dt - constraint.Anchor;
        float predictedDistance = predictedRadial.Length();
        if (!float.IsFinite(predictedDistance) || predictedDistance <= maximumDistance) return Vector3.Zero;
        Vector3 radialFallback = origin - constraint.Anchor;
        Vector3 limitedOrigin = constraint.Anchor + NormalizeOr(predictedRadial, NormalizeOr(radialFallback, constraint.SurfaceNormal)) * maximumDistance;
        Vector3 limitedVelocity = (limitedOrigin - origin) / dt;
        Vector3 delta = limitedVelocity - candidate;
        candidate = IsFinite(limitedVelocity) ? limitedVelocity : candidate;
        return IsFinite(delta) ? delta : Vector3.Zero;
    }

    private static bool ViolatesHardLimit(Vector3 origin, Vector3 candidate, float dt,
        ClimbingAnchorConstraint constraint, float maximumDistance) =>
        constraint.Active && (origin + candidate * dt).DistanceTo(constraint.Anchor) > maximumDistance + 0.0005f;

    private static bool OriginSatisfies(Vector3 origin, ClimbingAnchorConstraint constraint, float maximumDistance) =>
        !constraint.Active || origin.DistanceTo(constraint.Anchor) <= maximumDistance + 0.0005f;

    private static Vector3 FindSafeScaledVelocity(Vector3 desired, Vector3 origin, float dt,
        ClimbingAnchorConstraint left, ClimbingAnchorConstraint right, float maximumDistance)
    {
        float low = 0f;
        float high = 1f;
        for (int i = 0; i < 14; i++)
        {
            float mid = (low + high) * 0.5f;
            Vector3 test = desired * mid;
            bool valid = !ViolatesHardLimit(origin, test, dt, left, maximumDistance)
                && !ViolatesHardLimit(origin, test, dt, right, maximumDistance);
            if (valid) low = mid;
            else high = mid;
        }
        return desired * low;
    }

    private static Vector3 CapConflictVelocity(Vector3 candidate, Vector3 velocityInput)
    {
        Vector3 finite = IsFinite(candidate) ? candidate : Vector3.Zero;
        float speedCap = IsFinite(velocityInput) ? velocityInput.Length() : 0f;
        if (speedCap <= Epsilon) return Vector3.Zero;
        return finite.Length() > speedCap ? finite.Normalized() * speedCap : finite;
    }

    private static ClimbingAnchorConstraint Sanitize(ClimbingAnchorConstraint constraint, Vector3 origin)
    {
        if (!constraint.Active) return ClimbingAnchorConstraint.Inactive;
        Vector3 anchor = IsFinite(constraint.Anchor) ? constraint.Anchor : origin;
        Vector3 normal = NormalizeOr(constraint.SurfaceNormal, Vector3.Forward);
        return new ClimbingAnchorConstraint(true, anchor, normal);
    }

    private static Vector3 CombineNormals(ClimbingAnchorConstraint left, ClimbingAnchorConstraint right)
    {
        if (left.Active && right.Active) return NormalizeOr(left.SurfaceNormal + right.SurfaceNormal, left.SurfaceNormal);
        return left.Active ? left.SurfaceNormal : right.SurfaceNormal;
    }

    private static Vector3 BuildWishDirection(Vector2 input, ClimbingSurfaceFrame frame)
        => SurfaceFrameBuilder.BuildWishDirection(input, frame);

    private static Vector3 NormalizeOr(Vector3 value, Vector3 fallback) =>
        IsFinite(value) && value.LengthSquared() > Epsilon ? value.Normalized() : fallback;

    private static bool IsFinite(Vector2 value) => float.IsFinite(value.X) && float.IsFinite(value.Y);
    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
