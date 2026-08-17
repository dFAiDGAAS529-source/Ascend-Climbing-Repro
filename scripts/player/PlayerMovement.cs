using Godot;

namespace Ascend.Player;

public readonly struct MovementCollisionDiagnostic
{
    public Vector3 Normal { get; }
    public Vector3 Position { get; }
    public float CandidateNormalSpeed { get; }
    public float PostSlideNormalSpeed { get; }
    public Vector3 Travel { get; }
    public Vector3 Remainder { get; }
    public ulong ColliderInstanceId { get; }
    public string ColliderName { get; }

    public MovementCollisionDiagnostic(Vector3 normal, Vector3 position, float candidateNormalSpeed,
        float postSlideNormalSpeed, Vector3 travel, Vector3 remainder, ulong colliderInstanceId, string colliderName)
    {
        Normal = normal;
        Position = position;
        CandidateNormalSpeed = candidateNormalSpeed;
        PostSlideNormalSpeed = postSlideNormalSpeed;
        Travel = travel;
        Remainder = remainder;
        ColliderInstanceId = colliderInstanceId;
        ColliderName = colliderName;
    }
}

public partial class PlayerMovement : Node
{
    private CharacterBody3D? _body;
    private Node3D? _head;
    private Camera3D? _camera;
    private MovementConfig? _config;
    private PlayerClimbing? _climbing;
    private PlayerTopOut? _topOut;
    private readonly SingleHandClimbingSolver _r1Solver = new();
    private readonly ClimbingSurfaceControllerV2 _surfaceControllerV2 = new();
    private readonly SurfaceFrameBuilder _surfaceFrameBuilder = new();
    private CollisionShape3D? _bodyCollisionShape;
    private float _surfaceClearance = 0.5f;
    private bool _v2PlaneLocked;
    private bool _v2SupportResolved;
    private Vector3 _v2SupportNormal;
    private Vector3 _v2SupportPoint;
    private string _v2SupportId = "none";
    private string _v2SupportPatchId = "none";
    private string _v2SupportSource = "unresolved";
    private string _v2SupportProvider = "none";
    private string _v2SecondHandMismatch = "none";
    private string _v2LastCandidateId = "none";
    private string _v2LastCandidatePatchId = "none";
    private string _v2LastCandidateSource = "none";
    private string _v2LastCandidateProvider = "none";
    private string _v2CandidateDecision = "none";
    private float _v2TargetClearance;
    private Vector3 _v2TrackedAnchor;
    private bool _v2AnchorTracked;
    private bool _v2CatchActive;
    private float _v2CatchElapsed;
    private Vector3 _v2CatchIncoming;
    private Vector3 _v2ClimbingSeed;
    private bool _v2ClimbingSeedValid;
    private bool _v2WasClimbing;
    private HandSide? _v2SupportOwnerHand;
    private ClimbingSupportPlane _v2LeftSupport = ClimbingSupportPlane.Invalid();
    private ClimbingSupportPlane _v2RightSupport = ClimbingSupportPlane.Invalid();
    private ClimbingSupportPlane _v2PendingSupport = ClimbingSupportPlane.Invalid();
    private string _v2PreviousSupportId = "none";
    private string _v2PreviousSupportPatchId = "none";
    private string _v2TransferReason = "none";
    private string _v2CurrentTransferState = "none";
    private string _v2LastTransferReason = "none";
    private string _v2LastTransferFrom = "none";
    private string _v2LastTransferTo = "none";
    private Vector3 _v2TransferVelocityBefore;
    private Vector3 _v2TransferVelocityAfter;
    private float _v2EdgeTransferRemaining;
    private Vector3 _v2EdgeTransferDirection;
    // Hard-limit telemetry is an edge event: sustained contact with the
    // reach sphere is stable constraint state, not an oscillating correction.
    private bool _leftHardReachLatched;
    private bool _rightHardReachLatched;
    private string _v2LatchedDetachReason = "none";
    private string _v2LatchedDetachHand = "none";
    private string _v2LatchedDetachSupport = "none";
    private float _v2LatchedDetachDistance;
    private float _v2LatchedDetachReach;
    private Vector3 _v2LatchedDetachVelocity;
    private float _v2DetachLatchElapsed;
#if DEBUG
    private bool _v2DebugCandidateQueued;
    private Vector3 _v2DebugCandidateNormal;
    private Vector3 _v2DebugCandidatePoint;
#endif
    private float _coyoteTimer;
    private float _jumpBufferTimer;
    private bool _trackingJump;
    private Vector3 _jumpTakeoff;
    private float _jumpPeakY;
    private CharacterBody3D.MotionModeEnum _normalMotionMode;
    private float _normalFloorSnapLength;
    private bool _modeInitialized;
    private bool _surfaceControllerV2Enabled;

    public bool IsSprinting { get; private set; }
    public bool IsGrounded => _body?.IsOnFloor() ?? false;
    public float HorizontalSpeed { get; private set; }
    public float VerticalSpeed { get; private set; }
    public float CurrentJumpHeight { get; private set; }
    public float CurrentJumpDistance { get; private set; }
    public float LastJumpHeight { get; private set; }
    public float LastJumpDistance { get; private set; }
    public MovementConfig Config => _config ?? throw new System.InvalidOperationException("Movement is not initialized.");
    public int PersistentVelocityChannelCount => 1;

    public bool R1Active { get; private set; }
    public bool KsmActive => R1Active;
    public bool SurfaceControllerV2Active => R1Active && _surfaceControllerV2Enabled;
    public bool KsmTwoHandHold { get; private set; }
    public bool KsmInputIgnored { get; private set; }
    public float SurfaceClearanceError { get; private set; }
    public float SurfaceClearanceTarget => _v2PlaneLocked ? _v2TargetClearance : _surfaceClearance;
    public float SurfaceClearanceCurrent { get; private set; }
    public Vector3 SupportPlaneNormal { get; private set; }
    public string SupportId => _v2SupportId;
    public string SupportPatchId => _v2SupportPatchId;
    public string SupportSource => _v2SupportSource;
    public string SupportProvider => _v2SupportProvider;
    public bool LegacyFallbackUsed => _v2SupportSource == "legacy-fallback";
    public string SecondHandSupportMismatch => _v2SecondHandMismatch;
    public string LastCandidateSupportId => _v2LastCandidateId;
    public string LastCandidateSource => _v2LastCandidateSource;
    public string LastCandidateProvider => _v2LastCandidateProvider;
    public string CandidateDecision => _v2CandidateDecision;
#if DEBUG
    public Vector3 SupportPlanePoint => _v2SupportPoint;
    public Vector3 SupportProbeFrom { get; private set; }
    public Vector3 SupportProbeTo { get; private set; }
    public string SupportProbeMissReason { get; private set; } = "none";
    public string SupportProbeGrabCollider { get; private set; } = "none";
    public ulong SupportProbeGrabRid { get; private set; }
    public int SupportProbeGrabShape { get; private set; } = -1;
    public ulong SupportProbeHitRid { get; private set; }
    public int SupportProbeHitShape { get; private set; } = -1;
    public Vector3 SupportProbeHitPoint { get; private set; }
    public Vector3 SupportProbeHitNormal { get; private set; }
    public string SupportProbeExcludedRids { get; private set; } = "none";
#endif
    public string SupportPlaneChangeReason { get; private set; } = "none";
    public Vector3 LastReleaseVelocity { get; private set; }
    public Vector3 RequestedVelocity { get; private set; }
    public Vector3 BlockedVelocity { get; private set; }
    public Vector3 NextClimbingSeed => _v2ClimbingSeed;
    public string MovementPhase => _v2CatchActive ? "Catch" : (R1Active ? "Active" : "None");
    public float CatchElapsed => _v2CatchElapsed;
    public float CatchDuration => _climbing?.Config.V2AttachCatchDuration ?? 0f;
    public Vector3 IncomingAttachVelocity => _v2CatchIncoming;
    public string SupportOwnerHand => _v2SupportOwnerHand?.ToString() ?? "none";
    public string LeftResolvedSupportId => _v2LeftSupport.IsValid ? _v2LeftSupport.SupportId : "none";
    public string RightResolvedSupportId => _v2RightSupport.IsValid ? _v2RightSupport.SupportId : "none";
    public string PendingSupportId => _v2PendingSupport.IsValid ? _v2PendingSupport.SupportId : "none";
    public string PendingSupportPatchId => _v2PendingSupport.IsValid ? _v2PendingSupport.PatchId : "none";
    public string PreviousSupportId => _v2PreviousSupportId;
    public string PreviousSupportPatchId => _v2PreviousSupportPatchId;
    public string TransferReason => _v2TransferReason;
    public string CurrentTransferState => _v2CurrentTransferState;
    public string TransferPhase => _v2CurrentTransferState == "none" ? "none" : (_v2EdgeTransferRemaining > 0f ? "EdgeTransfer" : _v2CurrentTransferState);
    public string LastTransferReason => _v2LastTransferReason;
    public string LastTransferFrom => _v2LastTransferFrom;
    public string LastTransferTo => _v2LastTransferTo;
    public Vector3 TransferVelocityBefore => _v2TransferVelocityBefore;
    public Vector3 TransferVelocityAfter => _v2TransferVelocityAfter;
    public float CanonicalFrameDeterminant => SurfaceRight.Cross(SurfaceUp).Dot(ClimbSurfaceNormal);
    public string LatchedDetachReason => _v2LatchedDetachReason;
    public string LatchedDetachHand => _v2LatchedDetachHand;
    public string LatchedDetachSupport => _v2LatchedDetachSupport;
    public float LatchedDetachDistance => _v2LatchedDetachDistance;
    public float LatchedDetachReach => _v2LatchedDetachReach;
    public Vector3 LatchedDetachVelocity => _v2LatchedDetachVelocity;
    public float DetachLatchElapsed => _v2DetachLatchElapsed;
    public Vector3 LastReleaseNormal { get; private set; }
    public Vector3 ClearanceContribution { get; private set; }
    public Vector3 RealizedRetainedVelocity => VelocityAfterMoveAndSlide;
    public int ActiveHandCount { get; private set; }
    public bool LeftActive { get; private set; }
    public bool RightActive { get; private set; }
    public Vector4 MoveActionStrengths { get; private set; }
    public Vector2 RawInput { get; private set; }
    public Vector3 SurfaceNormal { get; private set; }
    public Vector3 CombinedSurfaceNormal { get; private set; }
    public Vector3 AnchorPosition { get; private set; }
    public Vector3 LeftAnchor { get; private set; }
    public Vector3 RightAnchor { get; private set; }
    public Vector3 ConstraintOrigin { get; private set; }
    public float AnchorDistance { get; private set; }
    public float LeftDistance { get; private set; }
    public float RightDistance { get; private set; }
    public float Stretch { get; private set; }
    public float LeftStretch { get; private set; }
    public float RightStretch { get; private set; }
    public bool ConstraintConflict { get; private set; }
    public Vector3 ClimbSurfaceNormal { get; private set; }
    public Vector3 SurfaceUp { get; private set; }
    public Vector3 SurfaceRight { get; private set; }
    public Vector3 ScreenSurfaceUp { get; private set; }
    public Vector3 ScreenSurfaceRight { get; private set; }
    public Vector3 SharedSurfaceNormal { get; private set; }
    public Vector3 WishNormalComponent { get; private set; }
    public float SurfaceNormalAngle { get; private set; }
    public SurfaceFrameMode SurfaceFrameMode { get; private set; }
    public float SurfaceNormalAngleBetweenHands { get; private set; }
    public bool NormalConflict { get; private set; }
    public bool FrameFallback { get; private set; }
    public Vector3 ClimbWishDirection { get; private set; }
    public Vector3 VelocityTickStart { get; private set; }
    public Vector3 GravityContribution { get; private set; }
    public Vector3 ClimbInputContribution { get; private set; }
    public Vector3 SharedInputContribution { get; private set; }
    public Vector3 LeftConstraintDelta { get; private set; }
    public Vector3 RightConstraintDelta { get; private set; }
    public Vector3 TetherContribution { get; private set; }
    public Vector3 LeftTetherContribution { get; private set; }
    public Vector3 RightTetherContribution { get; private set; }
    public Vector3 CombinedLoadBearingContribution { get; private set; }
    public float LeftOutwardRadialVelocity { get; private set; }
    public float RightOutwardRadialVelocity { get; private set; }
    public float LeftLoadBearingStrength { get; private set; }
    public float RightLoadBearingStrength { get; private set; }
    public Vector3 LeftLoadBearingContribution { get; private set; }
    public Vector3 RightLoadBearingContribution { get; private set; }
    public float LeftPredictedAnchorDistance { get; private set; }
    public float RightPredictedAnchorDistance { get; private set; }
    public Vector3 FrictionContribution { get; private set; }
    public Vector3 HardLimitContribution { get; private set; }
    public Vector3 LeftHardLimitContribution { get; private set; }
    public Vector3 RightHardLimitContribution { get; private set; }
    public Vector3 CandidateVelocity { get; private set; }
    public Vector3 VelocityBeforeMoveAndSlide { get; private set; }
    public Vector3 VelocityAfterMoveAndSlide { get; private set; }
    public Vector3 PositionDelta { get; private set; }
    public Vector3 RealVelocity { get; private set; }
    public Vector3 InputFrameUp => SurfaceUp;
    public Vector3 InputFrameRight => SurfaceRight;
    public Vector3 ProjectedCameraForward { get; private set; }
    public Vector3 ProjectedCameraRight { get; private set; }
    public float RequestedMotionCameraForwardDot { get; private set; }
    public float RequestedMotionCameraRightDot { get; private set; }
    public float RealizedMotionCameraForwardDot { get; private set; }
    public float RealizedMotionCameraRightDot { get; private set; }
    public MovementCollisionDiagnostic[] SlideCollisions { get; private set; } = System.Array.Empty<MovementCollisionDiagnostic>();
    public bool DiagnosticsFinite => IsFinite(SurfaceNormal) && IsFinite(CombinedSurfaceNormal)
        && IsFinite(AnchorPosition) && IsFinite(LeftAnchor) && IsFinite(RightAnchor) && IsFinite(ConstraintOrigin)
        && float.IsFinite(AnchorDistance) && float.IsFinite(LeftDistance) && float.IsFinite(RightDistance)
        && float.IsFinite(Stretch) && float.IsFinite(LeftStretch) && float.IsFinite(RightStretch) && IsFinite(VelocityTickStart)
        && IsFinite(GravityContribution) && IsFinite(ClimbInputContribution) && IsFinite(SharedInputContribution)
        && IsFinite(LeftConstraintDelta) && IsFinite(RightConstraintDelta) && IsFinite(TetherContribution)
        && IsFinite(LeftTetherContribution) && IsFinite(RightTetherContribution)
        && IsFinite(CombinedLoadBearingContribution) && IsFinite(LeftLoadBearingContribution) && IsFinite(RightLoadBearingContribution)
        && float.IsFinite(LeftOutwardRadialVelocity) && float.IsFinite(RightOutwardRadialVelocity)
        && float.IsFinite(LeftLoadBearingStrength) && float.IsFinite(RightLoadBearingStrength)
        && float.IsFinite(LeftPredictedAnchorDistance) && float.IsFinite(RightPredictedAnchorDistance)
        && IsFinite(FrictionContribution) && IsFinite(HardLimitContribution)
        && IsFinite(LeftHardLimitContribution) && IsFinite(RightHardLimitContribution) && IsFinite(CandidateVelocity)
        && IsFinite(VelocityBeforeMoveAndSlide) && IsFinite(VelocityAfterMoveAndSlide) && IsFinite(PositionDelta)
        && IsFinite(ClimbSurfaceNormal) && IsFinite(SurfaceUp) && IsFinite(SurfaceRight)
        && IsFinite(SharedSurfaceNormal) && IsFinite(WishNormalComponent) && float.IsFinite(SurfaceNormalAngle);

    // Compatibility aliases for diagnostic consumers; neither stores physical state.
    public Vector3 TickStartVelocity => VelocityTickStart;
    public Vector3 PostSlideVelocity => VelocityAfterMoveAndSlide;
    public Vector2 RawMovementInput => RawInput;
    public Vector2 MovementInput => RawInput;
    public bool MovementInputActive => RawInput.Length() > (_climbing?.Config.ClimbInputDeadzone ?? 0f);

    public void Initialize(CharacterBody3D body, Node3D head, Camera3D camera, MovementConfig config, PlayerClimbing? climbing = null,
        PlayerTopOut? topOut = null)
    {
        _body = body;
        _head = head;
        _camera = camera;
        _config = config;
        _climbing = climbing;
        _topOut = topOut;
        _normalMotionMode = body.MotionMode;
        _normalFloorSnapLength = body.FloorSnapLength;
        _bodyCollisionShape = body.GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
        float capsuleRadius = _bodyCollisionShape?.Shape is CapsuleShape3D capsule
            ? capsule.Radius
            : Mathf.Max(0.1f, _climbing?.Config.LedgeCapsuleRadius ?? 0.42f);
        float margin = Mathf.Max(0f, _climbing?.Config.KsmClearanceMargin ?? 0.06f);
        _surfaceClearance = capsuleRadius + margin;
        _modeInitialized = true;
    }

    /// <summary>Opt in the isolated v2 gym route without changing production climbing.</summary>
    public void EnableSurfaceControllerV2(bool enabled = true) => _surfaceControllerV2Enabled = enabled;

    public void PhysicsTick(double delta)
    {
        if (_body is null || _head is null || _camera is null || _config is null) return;
        float dt = float.IsFinite((float)delta) && delta > 0.000001 ? (float)delta : 1f / 60f;
        _v2CurrentTransferState = "none";
        if (_v2LatchedDetachReason != "none") _v2DetachLatchElapsed += dt;
        bool topOutActive = _topOut?.IsActive ?? false;
        R1Active = _climbing?.R1Active == true && !topOutActive;
        SyncClimbingMotionMode();
        bool grounded = !R1Active && !topOutActive && _body.IsOnFloor();
        _coyoteTimer = grounded ? _config.CoyoteTime : Mathf.Max(0f, _coyoteTimer - dt);
        _jumpBufferTimer = Input.IsActionJustPressed("jump") ? _config.JumpBufferTime : Mathf.Max(0f, _jumpBufferTimer - dt);

        float moveLeft = Input.GetActionStrength("move_left");
        float moveRight = Input.GetActionStrength("move_right");
        float moveForward = Input.GetActionStrength("move_forward");
        float moveBackward = Input.GetActionStrength("move_backward");
        MoveActionStrengths = new Vector4(moveLeft, moveRight, moveForward, moveBackward);
        RawInput = new Vector2(moveRight - moveLeft, moveBackward - moveForward).LimitLength(1f);
        VelocityTickStart = IsFinite(_body.Velocity) ? _body.Velocity : Vector3.Zero;
        Vector3 velocity = R1Active && _surfaceControllerV2Enabled && _v2ClimbingSeedValid
            ? _v2ClimbingSeed : VelocityTickStart;

        // V2.1: full detach unlocks the support plane; the carried velocity at
        // this point is the release velocity (clearance correction stripped below).
        if ((_climbing?.AttachedHandCount ?? 0) == 0
            && (_v2PlaneLocked || _v2SupportResolved || _v2AnchorTracked))
        {
            LastReleaseVelocity = _v2ClimbingSeedValid ? _v2ClimbingSeed : Vector3.Zero;
            LastReleaseNormal = _v2SupportNormal;
            velocity = LastReleaseVelocity;
            _v2LatchedDetachReason = _v2SupportOwnerHand switch
            {
                HandSide.Left => _climbing?.LeftHand.LastReleaseReason.ToString() ?? "unknown",
                HandSide.Right => _climbing?.RightHand.LastReleaseReason.ToString() ?? "unknown",
                _ => _climbing?.LastReleaseReason.ToString() ?? "unknown"
            };
            _v2LatchedDetachHand = _v2SupportOwnerHand?.ToString() ?? "none";
            _v2LatchedDetachSupport = _v2SupportId;
            _v2LatchedDetachDistance = _v2AnchorTracked && _climbing is not null
                ? _climbing.ConstraintOrigin.DistanceTo(_v2TrackedAnchor) : 0f;
            _v2LatchedDetachReach = _climbing?.Config.R1HardReachDistance ?? 0f;
            _v2LatchedDetachVelocity = LastReleaseVelocity;
            _v2DetachLatchElapsed = 0f;
            _v2PlaneLocked = false;
            _v2SupportResolved = false;
            _surfaceFrameBuilder.Reset();
            _v2AnchorTracked = false;
            _v2CatchActive = false;
            _v2ClimbingSeedValid = false;
            _v2SupportOwnerHand = null;
            _v2LeftSupport = _v2RightSupport = _v2PendingSupport = ClimbingSupportPlane.Invalid();
            _v2PreviousSupportId = _v2SupportId;
            _v2PreviousSupportPatchId = _v2SupportPatchId;
            _v2TransferReason = "full-detach";
            _v2SupportId = "none";
            _v2SupportPatchId = "none";
            _v2SupportSource = "unresolved";
            _v2SupportProvider = "none";
            SupportPlaneChangeReason = "detach";
        }

        IsSprinting = !R1Active && !topOutActive && Input.IsActionPressed("sprint") && RawInput.Y < -0.1f;
        if (!R1Active && !topOutActive)
            ApplyOrdinaryHorizontalMovement(ref velocity, grounded, dt);

        if (!R1Active && !topOutActive && _jumpBufferTimer > 0f && _coyoteTimer > 0f)
        {
            velocity.Y = _config.JumpVelocity;
            _jumpBufferTimer = 0f;
            _coyoteTimer = 0f;
            _trackingJump = true;
            _jumpTakeoff = _body.GlobalPosition;
            _jumpPeakY = _jumpTakeoff.Y;
            CurrentJumpHeight = 0f;
            CurrentJumpDistance = 0f;
        }
        else if (!grounded && !topOutActive)
        {
            float gravityScale = R1Active && _surfaceControllerV2Enabled ? 0f :
                (R1Active ? _climbing!.Config.R1GravityScale : 1f);
            velocity.Y -= _config.Gravity * gravityScale * dt;
        }
        else if (!R1Active && velocity.Y < 0f)
        {
            velocity.Y = -1f;
        }
        GravityContribution = velocity - VelocityTickStart;

        ResetR1Diagnostics();
        if (topOutActive && _topOut is not null)
        {
            velocity = _topOut.DesiredVelocity;
        }
        else if (R1Active && _climbing is not null)
        {
            var leftConstraint = new ClimbingAnchorConstraint(_climbing.LeftActive,
                _climbing.LeftHand.AnchorPoint, _climbing.LeftHand.AnchorNormal);
            var rightConstraint = new ClimbingAnchorConstraint(_climbing.RightActive,
                _climbing.RightHand.AnchorPoint, _climbing.RightHand.AnchorNormal);
            if (_surfaceControllerV2Enabled)
            {
                Vector3 clearanceReference = _bodyCollisionShape is not null ?
                    _bodyCollisionShape.GlobalPosition : _body.GlobalPosition;
                ClimbingAnchorConstraint active = UpdateSupportPlaneV2(leftConstraint, rightConstraint, clearanceReference);
                ClimbingSurfaceFrame authoritativeFrame = _surfaceFrameBuilder.HasValidFrame
                    ? _surfaceFrameBuilder.Frame
                    : default;
                SurfaceControllerV2Result result = _v2SupportResolved
                    ? _surfaceControllerV2.Step(velocity, dt, clearanceReference,
                        RawInput, authoritativeFrame, active, _v2SupportNormal, _v2SupportPoint, _v2TargetClearance,
                        _climbing.Config.KsmTargetClimbSpeed, _climbing.Config.KsmClimbAcceleration,
                        _climbing.Config.KsmClimbDeceleration, _climbing.Config.KsmClearanceGain,
                        _climbing.Config.KsmClearanceCorrectionSpeed)
                    : new SurfaceControllerV2Result(velocity, Vector3.Zero, Vector3.Zero,
                        Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero, 0f,
                        IsFinite(active.Anchor) ? clearanceReference.DistanceTo(active.Anchor) : 0f,
                        IsFinite(active.SurfaceNormal) ? active.SurfaceNormal : Vector3.Zero, 0f);
                ActiveHandCount = active.Active ? 1 : 0;
                LeftActive = leftConstraint.Active;
                RightActive = rightConstraint.Active;
                SurfaceNormal = result.GrabNormal;
                CombinedSurfaceNormal = ClimbSurfaceNormal = SharedSurfaceNormal = result.SurfaceNormal;
                SupportPlaneNormal = _v2SupportResolved ? _v2SupportNormal : Vector3.Zero;
                SurfaceClearanceCurrent = result.CurrentClearance;
                AnchorPosition = active.Anchor;
                LeftAnchor = leftConstraint.Anchor;
                RightAnchor = rightConstraint.Anchor;
                ConstraintOrigin = _climbing.ConstraintOrigin;
                AnchorDistance = result.AnchorDistance;
                // Reach telemetry and hard-reach assertions are measured from
                // the same hand-constraint origin used by PlayerClimbing's
                // validation.  ClearanceReference remains exclusively the
                // capsule/support-plane frame.
                LeftDistance = leftConstraint.Active ? _climbing.ConstraintOrigin.DistanceTo(leftConstraint.Anchor) : 0f;
                RightDistance = rightConstraint.Active ? _climbing.ConstraintOrigin.DistanceTo(rightConstraint.Anchor) : 0f;
                Stretch = LeftStretch = RightStretch = 0f;
                ConstraintConflict = false;
                SurfaceUp = authoritativeFrame.Up;
                SurfaceRight = authoritativeFrame.Right;
                ScreenSurfaceUp = authoritativeFrame.ScreenUp;
                ScreenSurfaceRight = authoritativeFrame.ScreenRight;
                WishNormalComponent = result.SurfaceNormal * result.WishDirection.Dot(result.SurfaceNormal);
                SurfaceNormalAngle = authoritativeFrame.NormalAngleDegrees;
                SurfaceFrameMode = authoritativeFrame.Mode;
                SurfaceNormalAngleBetweenHands = 0f;
                NormalConflict = false;
                FrameFallback = authoritativeFrame.BaseAlignmentFallbackUsed || authoritativeFrame.CameraReferenceZeroed;
                ClimbWishDirection = result.WishDirection;
                ClimbInputContribution = SharedInputContribution = result.InputContribution;
                ClearanceContribution = result.ClearanceContribution;
                SurfaceClearanceError = result.ClearanceError;
                velocity = result.CandidateVelocity;
                if (_v2CatchActive)
                {
                    float catchDuration = Mathf.Max(0.001f, _climbing.Config.V2AttachCatchDuration);
                    float blend = Mathf.Clamp(_v2CatchElapsed / catchDuration, 0f, 1f);
                    velocity = _v2CatchIncoming.Lerp(velocity, blend);
                    _v2CatchElapsed += dt;
                    if (_v2CatchElapsed >= catchDuration) _v2CatchActive = false;
                }
                // Use the same body reference that drove support-plane motion.
                // ConstraintOrigin is a hand-search frame and can lag one tick
                // during sustained V2 travel, allowing an outward tangent to
                // cross hard reach before the next acquisition update.
                // Hard reach is a per-hand invariant.  The support-plane owner
                // may differ from the hand whose anchor is currently closest,
                // so constrain against every attached anchor in the same tick.
                Vector3 beforeLeftReach = velocity;
                velocity = ApplyReachConstraint(velocity, leftConstraint, dt);
                Vector3 leftReachCorrection = velocity - beforeLeftReach;
                bool leftHardEdge = leftReachCorrection.LengthSquared() > 0.0001f && !_leftHardReachLatched;
                LeftHardLimitContribution = leftHardEdge
                    ? leftReachCorrection : Vector3.Zero;
                if (leftReachCorrection.LengthSquared() > 0.0001f) _leftHardReachLatched = true;
                else if (!leftConstraint.Active || LeftDistance < _climbing.Config.R1HardReachDistance - _climbing.Config.ConstraintSlop)
                    _leftHardReachLatched = false;
                Vector3 beforeRightReach = velocity;
                velocity = ApplyReachConstraint(velocity, rightConstraint, dt);
                Vector3 rightReachCorrection = velocity - beforeRightReach;
                bool rightHardEdge = rightReachCorrection.LengthSquared() > 0.0001f && !_rightHardReachLatched;
                RightHardLimitContribution = rightHardEdge
                    ? rightReachCorrection : Vector3.Zero;
                if (rightReachCorrection.LengthSquared() > 0.0001f) _rightHardReachLatched = true;
                else if (!rightConstraint.Active || RightDistance < _climbing.Config.R1HardReachDistance - _climbing.Config.ConstraintSlop)
                    _rightHardReachLatched = false;
                HardLimitContribution = LeftHardLimitContribution + RightHardLimitContribution;
            }
            else
            {
                SingleHandClimbingResult result = _r1Solver.Step(velocity, dt, _climbing.ConstraintOrigin,
                    RawInput, _camera.GlobalBasis, _climbing.Config, leftConstraint, rightConstraint);
                ActiveHandCount = result.ActiveHandCount;
                LeftActive = result.LeftActive;
                RightActive = result.RightActive;
                SurfaceNormal = result.SurfaceNormal;
                CombinedSurfaceNormal = result.CombinedSurfaceNormal;
                AnchorPosition = result.AnchorPosition;
                LeftAnchor = result.LeftAnchor;
                RightAnchor = result.RightAnchor;
                ConstraintOrigin = result.ConstraintOrigin;
                AnchorDistance = result.AnchorDistance;
                LeftDistance = result.LeftDistance;
                RightDistance = result.RightDistance;
                Stretch = result.Stretch;
                LeftStretch = result.LeftStretch;
                RightStretch = result.RightStretch;
                ConstraintConflict = result.ConstraintConflict;
                ClimbSurfaceNormal = result.SurfaceFrame.Normal;
                SurfaceUp = result.SurfaceFrame.Up;
                SurfaceRight = result.SurfaceFrame.Right;
                ScreenSurfaceUp = result.SurfaceFrame.ScreenUp;
                ScreenSurfaceRight = result.SurfaceFrame.ScreenRight;
                SharedSurfaceNormal = result.CombinedSurfaceNormal;
                WishNormalComponent = result.WishNormalComponent;
                SurfaceNormalAngle = result.SurfaceFrame.NormalAngleDegrees;
                SurfaceFrameMode = result.SurfaceFrame.Mode;
                SurfaceNormalAngleBetweenHands = result.SurfaceFrame.NormalAngleBetweenHands;
                NormalConflict = result.NormalConflict;
                FrameFallback = result.FrameFallback;
                ClimbWishDirection = result.WishDirection;
                ClimbInputContribution = result.ClimbInputContribution;
                SharedInputContribution = result.SharedInputContribution;
                LeftConstraintDelta = result.LeftConstraintDelta;
                RightConstraintDelta = result.RightConstraintDelta;
                TetherContribution = result.TetherContribution;
                LeftTetherContribution = result.LeftTetherContribution;
                RightTetherContribution = result.RightTetherContribution;
                CombinedLoadBearingContribution = result.CombinedLoadBearingContribution;
                LeftOutwardRadialVelocity = result.LeftOutwardRadialVelocity;
                RightOutwardRadialVelocity = result.RightOutwardRadialVelocity;
                LeftLoadBearingStrength = result.LeftLoadBearingStrength;
                RightLoadBearingStrength = result.RightLoadBearingStrength;
                LeftLoadBearingContribution = result.LeftLoadBearingContribution;
                RightLoadBearingContribution = result.RightLoadBearingContribution;
                LeftPredictedAnchorDistance = result.LeftPredictedAnchorDistance;
                RightPredictedAnchorDistance = result.RightPredictedAnchorDistance;
                FrictionContribution = result.FrictionContribution;
                HardLimitContribution = result.HardLimitContribution;
                LeftHardLimitContribution = result.LeftHardLimitContribution;
                RightHardLimitContribution = result.RightHardLimitContribution;
                velocity = result.CandidateVelocity;
            }
        }

        if (_v2EdgeTransferRemaining > 0f && _v2EdgeTransferDirection.LengthSquared() > 0.0001f)
        {
            // Give the committed face change a short, swept clearance arc
            // around the shared rim.  MoveAndSlide remains the only position
            // writer; this only biases the submitted velocity for the brief
            // edge-transfer window.
            velocity += _v2EdgeTransferDirection.Normalized() * 5.5f;
        }
        CandidateVelocity = IsFinite(velocity) ? velocity : Vector3.Zero;
        RequestedVelocity = CandidateVelocity;
        Vector3 positionBeforeMove = _body.GlobalPosition;
        VelocityBeforeMoveAndSlide = CandidateVelocity;
        _body.Velocity = VelocityBeforeMoveAndSlide;
        _body.MoveAndSlide();
        Vector3 enginePostSlideVelocity = IsFinite(_body.Velocity) ? _body.Velocity : Vector3.Zero;
        RealVelocity = IsFinite(_body.GetRealVelocity()) ? _body.GetRealVelocity() : Vector3.Zero;
        VelocityAfterMoveAndSlide = enginePostSlideVelocity;
        if (R1Active && _surfaceControllerV2Enabled)
        {
            // V2.1: the clearance correction must never become release velocity.
            VelocityAfterMoveAndSlide = RealVelocity;
            if (_v2PlaneLocked)
            {
                float correctionSpeed = ClearanceContribution.Dot(_v2SupportNormal);
                float normalSpeed = RealVelocity.Dot(_v2SupportNormal);
                float strip = Mathf.Clamp(correctionSpeed, Mathf.Min(0f, normalSpeed), Mathf.Max(0f, normalSpeed));
                VelocityAfterMoveAndSlide -= _v2SupportNormal * strip;
            }
        }
        else if (R1Active)
        {
            for (int i = 0; i < _body.GetSlideCollisionCount(); i++)
            {
                Vector3 normal = _body.GetSlideCollision(i).GetNormal();
                if (!IsFinite(normal) || normal.LengthSquared() <= 0.000001f) continue;
                normal = normal.Normalized();
                float intoContactSpeed = VelocityAfterMoveAndSlide.Dot(normal);
                if (intoContactSpeed < 0f) VelocityAfterMoveAndSlide -= normal * intoContactSpeed;
            }
        }
        _body.Velocity = VelocityAfterMoveAndSlide;
        if (_v2EdgeTransferRemaining > 0f)
            _v2EdgeTransferRemaining = Mathf.Max(0f, _v2EdgeTransferRemaining - dt);
        PositionDelta = IsFinite(_body.GlobalPosition - positionBeforeMove) ? _body.GlobalPosition - positionBeforeMove : Vector3.Zero;
        RealVelocity = dt > 0.000001f ? PositionDelta / dt : Vector3.Zero;
        BlockedVelocity = RequestedVelocity - RealVelocity;
        UpdateSurfaceCameraTelemetry();
        if (R1Active && _surfaceControllerV2Enabled)
        {
            Vector3 seed = IsFinite(RealVelocity) ? RealVelocity : Vector3.Zero;
            seed -= _v2SupportNormal * seed.Dot(_v2SupportNormal);
            _v2ClimbingSeed = seed;
            _v2ClimbingSeedValid = true;
        }
        _v2WasClimbing = R1Active;
        CaptureSlideCollisions();

        HorizontalSpeed = new Vector2(VelocityAfterMoveAndSlide.X, VelocityAfterMoveAndSlide.Z).Length();
        VerticalSpeed = VelocityAfterMoveAndSlide.Y;
        UpdateJumpTelemetry(grounded);
    }

    public void ResetMotion()
    {
        if (_body is not null)
        {
            _body.Velocity = Vector3.Zero;
            if (_modeInitialized)
            {
                _body.MotionMode = _normalMotionMode;
                _body.FloorSnapLength = _normalFloorSnapLength;
            }
        }
        _coyoteTimer = _jumpBufferTimer = 0f;
        _trackingJump = false;
        CurrentJumpHeight = CurrentJumpDistance = 0f;
        R1Active = false;
        _v2PlaneLocked = false;
        _v2SupportResolved = false;
        _surfaceFrameBuilder.Reset();
        _v2AnchorTracked = false;
        _v2CatchActive = false;
        _v2CatchElapsed = 0f;
        _v2CatchIncoming = Vector3.Zero;
        _v2ClimbingSeed = Vector3.Zero;
        _v2ClimbingSeedValid = false;
        _v2WasClimbing = false;
        _v2SupportOwnerHand = null;
        _v2LeftSupport = _v2RightSupport = _v2PendingSupport = ClimbingSupportPlane.Invalid();
        _v2PreviousSupportId = "none";
        _v2PreviousSupportPatchId = "none";
        _v2TransferReason = "none";
        _v2CurrentTransferState = "none";
        _leftHardReachLatched = _rightHardReachLatched = false;
        _v2SupportNormal = _v2SupportPoint = Vector3.Zero;
        _v2SupportId = "none";
        _v2SupportPatchId = "none";
        _v2SupportSource = "unresolved";
        _v2SupportProvider = "none";
        _v2SecondHandMismatch = "none";
        _v2LastCandidateId = _v2LastCandidatePatchId = _v2LastCandidateSource = _v2LastCandidateProvider = "none";
        _v2EdgeTransferRemaining = 0f;
        _v2EdgeTransferDirection = Vector3.Zero;
        _v2CandidateDecision = "none";
        _v2TargetClearance = 0f;
#if DEBUG
        _v2DebugCandidateQueued = false;
        _v2DebugCandidateNormal = _v2DebugCandidatePoint = Vector3.Zero;
        SupportProbeFrom = SupportProbeTo = SupportProbeHitPoint = SupportProbeHitNormal = Vector3.Zero;
        SupportProbeMissReason = "none";
        SupportProbeGrabCollider = "none";
        SupportProbeGrabRid = 0;
        SupportProbeGrabShape = SupportProbeHitShape = -1;
        SupportProbeHitRid = 0;
        SupportProbeExcludedRids = "none";
#endif
        SupportPlaneChangeReason = "reset";
        ActiveHandCount = 0;
        LeftActive = RightActive = false;
        MoveActionStrengths = Vector4.Zero;
        RawInput = Vector2.Zero;
        VelocityTickStart = GravityContribution = CandidateVelocity = VelocityBeforeMoveAndSlide = Vector3.Zero;
        VelocityAfterMoveAndSlide = PositionDelta = RealVelocity = Vector3.Zero;
        RequestedVelocity = BlockedVelocity = Vector3.Zero;
        ResetR1Diagnostics();
        SlideCollisions = System.Array.Empty<MovementCollisionDiagnostic>();
    }

    private void UpdateSurfaceCameraTelemetry()
    {
        ProjectedCameraForward = ProjectCameraAxis(_camera is null ? Vector3.Zero : -_camera.GlobalBasis.Z);
        ProjectedCameraRight = ProjectCameraAxis(_camera is null ? Vector3.Zero : _camera.GlobalBasis.X);
        RequestedMotionCameraForwardDot = RequestedVelocity.Dot(ProjectedCameraForward);
        RequestedMotionCameraRightDot = RequestedVelocity.Dot(ProjectedCameraRight);
        RealizedMotionCameraForwardDot = RealVelocity.Dot(ProjectedCameraForward);
        RealizedMotionCameraRightDot = RealVelocity.Dot(ProjectedCameraRight);
    }

    private Vector3 ProjectCameraAxis(Vector3 axis)
    {
        if (!IsFinite(axis) || axis.LengthSquared() <= 0.000001f || !IsFinite(ClimbSurfaceNormal)
            || ClimbSurfaceNormal.LengthSquared() <= 0.000001f) return Vector3.Zero;
        Vector3 normal = ClimbSurfaceNormal.Normalized();
        Vector3 projected = axis - normal * axis.Dot(normal);
        return IsFinite(projected) && projected.LengthSquared() > 0.000001f ? projected.Normalized() : Vector3.Zero;
    }

    public void SyncClimbingMotionMode()
    {
        if (_body is null) return;
        if (_climbing?.R1Active == true || _topOut?.RequiresFloatingMode == true)
        {
            _body.MotionMode = CharacterBody3D.MotionModeEnum.Floating;
            _body.FloorSnapLength = 0f;
        }
        else if (_modeInitialized)
        {
            _body.MotionMode = _normalMotionMode;
            _body.FloorSnapLength = _normalFloorSnapLength;
        }
    }

    // V2.2.2: the support plane belongs to one attached hand. A second hand may
    // advertise a pending plane, but cannot mutate the authoritative frame.
    private ClimbingAnchorConstraint UpdateSupportPlaneV2(ClimbingAnchorConstraint left,
        ClimbingAnchorConstraint right, Vector3 clearanceReference)
    {
        if (_climbing is null) return ClimbingAnchorConstraint.Inactive;
        _v2LeftSupport = left.Active
            ? ClimbingSupportResolver.Resolve(_climbing.LeftHand.Collider, left.Anchor, _climbing.LeftHand.AnchorNormal, _climbing.Config.V2AllowLegacySupportFallback)
            : ClimbingSupportPlane.Invalid();
        _v2RightSupport = right.Active
            ? ClimbingSupportResolver.Resolve(_climbing.RightHand.Collider, right.Anchor, _climbing.RightHand.AnchorNormal, _climbing.Config.V2AllowLegacySupportFallback)
            : ClimbingSupportPlane.Invalid();
        _v2SecondHandMismatch = "none";
        _v2CandidateDecision = "none";
        bool ownerStillAttached = _v2SupportOwnerHand switch
        {
            HandSide.Left => left.Active,
            HandSide.Right => right.Active,
            _ => false
        };

        if (_v2SupportOwnerHand is null)
        {
            HandSide firstOwner = left.Active ? HandSide.Left : HandSide.Right;
            ClimbingAnchorConstraint firstConstraint = firstOwner == HandSide.Left ? left : right;
            CollisionObject3D? firstCollider = firstOwner == HandSide.Left ? _climbing.LeftHand.Collider : _climbing.RightHand.Collider;
            if (firstConstraint.Active && AdoptSupport(firstOwner, firstConstraint, firstCollider, clearanceReference, "attach:first-hand", startCatch: true))
                ownerStillAttached = true;
        }
        else if (!ownerStillAttached)
        {
            HandSide newOwner = left.Active ? HandSide.Left : HandSide.Right;
            ClimbingAnchorConstraint newConstraint = newOwner == HandSide.Left ? left : right;
            CollisionObject3D? newCollider = newOwner == HandSide.Left ? _climbing.LeftHand.Collider : _climbing.RightHand.Collider;
            if (newConstraint.Active)
            {
                AdoptSupport(newOwner, newConstraint, newCollider, clearanceReference,
                    "transfer:owner-released", startCatch: false);
            }
        }

        // A single held hand can acquire a new, validated support too.  The
        // hand contact was atomically replaced by PlayerClimbing; publish the
        // plane/frame atomically here before surface motion consumes it.
        if (_v2SupportOwnerHand is not null)
        {
            ClimbingAnchorConstraint currentOwner = _v2SupportOwnerHand == HandSide.Left ? left : right;
            CollisionObject3D? currentCollider = _v2SupportOwnerHand == HandSide.Left
                ? _climbing.LeftHand.Collider : _climbing.RightHand.Collider;
            ClimbingSupportPlane currentSupport = _v2SupportOwnerHand == HandSide.Left ? _v2LeftSupport : _v2RightSupport;
            if (currentOwner.Active && currentSupport.IsValid
                && (!currentSupport.IsValid || currentSupport.SupportId != _v2SupportId || currentSupport.PatchId != _v2SupportPatchId))
                AdoptSupport(_v2SupportOwnerHand.Value, currentOwner, currentCollider, clearanceReference,
                    "transfer:held-hand-reacquire", startCatch: false);
        }

        ClimbingAnchorConstraint ownerConstraint = _v2SupportOwnerHand == HandSide.Left ? left
            : _v2SupportOwnerHand == HandSide.Right ? right : ClimbingAnchorConstraint.Inactive;
        ClimbingSupportPlane other = _v2SupportOwnerHand == HandSide.Left ? _v2RightSupport : _v2LeftSupport;
        bool otherActive = _v2SupportOwnerHand == HandSide.Left ? right.Active : left.Active;
        _v2PendingSupport = otherActive && other.IsValid
            && (other.SupportId != _v2SupportId || other.PatchId != _v2SupportPatchId)
            ? other : ClimbingSupportPlane.Invalid();
        if (_v2PendingSupport.IsValid)
        {
            float dot = Mathf.Clamp(_v2SupportNormal.Dot(_v2PendingSupport.WorldNormal), -1f, 1f);
            _v2SecondHandMismatch = $"owner={_v2SupportId}/{_v2SupportPatchId} pending={_v2PendingSupport.SupportId}/{_v2PendingSupport.PatchId} dot={dot:0.000}";
            _v2CandidateDecision = "pending:owner-authoritative";
        }
        else if (otherActive) _v2CandidateDecision = "same-support:owner-kept";
#if DEBUG
        if (_v2PlaneLocked && _v2DebugCandidateQueued)
        {
            float angle = Mathf.RadToDeg(_v2SupportNormal.AngleTo(_v2DebugCandidateNormal));
            _v2CandidateDecision = angle > Mathf.Max(1f, _climbing.Config.V2PlaneSwitchAngle)
                ? "rejected-locked" : "kept-locked";
            SupportPlaneChangeReason = $"switch:{_v2CandidateDecision}";
            _v2DebugCandidateQueued = false;
        }
#endif
        // Only the chosen owner can update the persistent physical frame. The
        // other hand is diagnostic/pending until a confirmed ownership transfer.
        if (_v2SupportResolved && _v2SupportOwnerHand is not null)
            _surfaceFrameBuilder.Update(_v2SupportNormal, _camera?.GlobalBasis ?? Basis.Identity, _climbing.Config);
        return ownerConstraint;
    }

    private bool AdoptSupport(HandSide owner, ClimbingAnchorConstraint constraint, CollisionObject3D? collider,
        Vector3 clearanceReference, string reason, bool startCatch)
    {
        if (!TryResolveSupportPlaneV2(clearanceReference, constraint.Anchor, constraint.SurfaceNormal, collider,
                out Vector3 normal, out Vector3 point))
        {
            _v2SupportResolved = false;
            _v2PlaneLocked = false;
            _v2CandidateDecision = "rejected:no-valid-support";
            SupportPlaneChangeReason = "attach:pending-no-support";
            return false;
        }
        // Resolve everything first, then publish support and frame together.
        // Pending support never reaches this method; it is invoked only on
        // attach or a confirmed owner transfer.
        string nextSupportId = _v2LastCandidateId;
        string nextPatchId = _v2LastCandidatePatchId;
        string nextSupportSource = _v2LastCandidateSource;
        string nextSupportProvider = _v2LastCandidateProvider;
        _surfaceFrameBuilder.AdoptSupport(nextSupportId, normal,
            _camera?.GlobalBasis ?? Basis.Identity, _climbing?.Config);
        _v2PreviousSupportId = _v2SupportId;
        _v2PreviousSupportPatchId = _v2SupportPatchId;
        Vector3 previousNormal = _v2SupportNormal;
        Vector3 seedBeforeTransfer = _v2ClimbingSeed;
        _v2SupportOwnerHand = owner;
        _v2SupportNormal = normal;
        _v2SupportPoint = point;
        _v2SupportId = nextSupportId;
        _v2SupportPatchId = nextPatchId;
        _v2SupportSource = nextSupportSource;
        _v2SupportProvider = nextSupportProvider;
        _v2SupportResolved = _v2PlaneLocked = true;
        _v2TrackedAnchor = constraint.Anchor;
        _v2AnchorTracked = true;
        _v2TransferReason = reason;
        _v2CandidateDecision = "locked:accepted";
        SupportPlaneChangeReason = reason;
        CaptureV2Clearance(clearanceReference);
        if (_v2ClimbingSeedValid)
        {
            _v2ClimbingSeed -= normal * _v2ClimbingSeed.Dot(normal);
            _v2ClimbingSeed = ClampSurfaceVelocity(_v2ClimbingSeed, normal);
        }
        if (reason.StartsWith("transfer:", System.StringComparison.Ordinal))
        {
            _v2CurrentTransferState = reason;
            _v2LastTransferReason = reason;
            _v2LastTransferFrom = _v2PreviousSupportId;
            _v2LastTransferTo = _v2SupportId;
            _v2TransferVelocityBefore = seedBeforeTransfer;
            _v2TransferVelocityAfter = _v2ClimbingSeed;
            Vector3 edge = normal - previousNormal;
            // Choose the signed edge arc that agrees with the already
            // realized surface tangent.  The two possible arcs are geometric
            // opposites; the traversal tangent disambiguates which side of
            // the rim the body must clear without naming a route or collider.
            Vector3 traversalTangent = constraint.Anchor - _body.GlobalPosition;
            traversalTangent.Y = 0f;
            if (traversalTangent.LengthSquared() <= 0.0001f)
                traversalTangent = ClimbWishDirection.LengthSquared() > 0.0001f
                    ? ClimbWishDirection : _v2ClimbingSeed;
            if (traversalTangent.LengthSquared() > 0.0001f
                && traversalTangent.Dot(edge) < 0f)
                edge = -edge;
            // A rapid pair of face commits can occur while the first swept
            // arc is still clearing the old collider.  Preserve that
            // already-realized escape component instead of replacing it with
            // the second rim's opposite tangent; this keeps MoveAndSlide's
            // collision sweep moving the capsule around the shared edge.
            if (_v2EdgeTransferRemaining > 0f && _v2EdgeTransferDirection.LengthSquared() > 0.0001f)
                edge = edge + _v2EdgeTransferDirection.Normalized() * 1.25f;
            _v2EdgeTransferDirection = edge.LengthSquared() > 0.0001f ? edge.Normalized() : normal;
            _v2EdgeTransferRemaining = 0.55f;
        }
        BlockedVelocity = Vector3.Zero;
        if (startCatch)
        {
            _v2CatchIncoming = ClampSurfaceVelocity(VelocityTickStart, normal);
            _v2CatchElapsed = 0f;
            _v2CatchActive = true;
        }
        return true;
    }

    private Vector3 ClampSurfaceVelocity(Vector3 value, Vector3 normal)
    {
        Vector3 tangent = IsFinite(value) ? value - normal * value.Dot(normal) : Vector3.Zero;
        float maxTangent = Mathf.Max(0f, _climbing?.Config.V2AttachMaxTangentialSpeed ?? 4f);
        if (tangent.Length() > maxTangent) tangent = tangent.Normalized() * maxTangent;
        Vector3 surfaceUp = Vector3.Up - normal * Vector3.Up.Dot(normal);
        surfaceUp = surfaceUp.LengthSquared() > 0.000001f ? surfaceUp.Normalized() : Vector3.Zero;
        float upSpeed = tangent.Dot(surfaceUp);
        float maxDown = Mathf.Max(0f, _climbing?.Config.V2AttachMaxDownwardSpeed ?? 2.2f);
        if (upSpeed < -maxDown) tangent += surfaceUp * (-maxDown - upSpeed);
        return tangent;
    }

    private Vector3 ApplyReachConstraint(Vector3 velocity, ClimbingAnchorConstraint owner, float dt)
    {
        if (!owner.Active || _climbing is null || dt <= 0.000001f) return velocity;
        Vector3 origin = _climbing.ConstraintOrigin;
        Vector3 offset = origin - owner.Anchor;
        float distance = offset.Length();
        if (!float.IsFinite(distance) || distance <= 0.000001f) return velocity;

        // Clamp the complete predicted displacement, not only its radial
        // component.  A large tangent step can increase the sphere distance
        // even when its instantaneous radial component is small; that used to
        // let V2 cross hard reach between validation ticks.
        float hardReach = Mathf.Max(0f, _climbing.Config.R1HardReachDistance);
        Vector3 predicted = origin + velocity * dt;
        Vector3 predictedOffset = predicted - owner.Anchor;
        float predictedDistance = predictedOffset.Length();
        if (float.IsFinite(predictedDistance) && predictedDistance > hardReach)
        {
            Vector3 clamped = owner.Anchor + predictedOffset / predictedDistance * hardReach;
            velocity = (clamped - origin) / dt;
        }
        return IsFinite(velocity) ? velocity : Vector3.Zero;
    }

#if DEBUG
    /// <summary>Queues one diagnostic support candidate for the v2 smoke runner.</summary>
    public void DebugQueueSupportPlaneCandidate(Vector3 normal, Vector3 point)
    {
        if (!IsFinite(normal) || normal.LengthSquared() <= 0.000001f || !IsFinite(point)) return;
        _v2DebugCandidateNormal = normal.Normalized();
        _v2DebugCandidatePoint = point;
        _v2DebugCandidateQueued = true;
    }

    private bool HasQueuedV2DebugCandidate() => _v2DebugCandidateQueued;
#else
    private bool HasQueuedV2DebugCandidate() => false;
#endif

    // Capture the measured attach clearance as the target when it is safe, so a
    // safe attach produces zero correction; only penetration or an excessive gap
    // clamps the target and eases the body at the configured correction speed.
    private void CaptureV2Clearance(Vector3 clearanceReference)
    {
        float current = (clearanceReference - _v2SupportPoint).Dot(_v2SupportNormal);
        float max = _surfaceClearance + Mathf.Max(0f, _climbing?.Config.V2ClearanceMaxGap ?? 0.4f);
        _v2TargetClearance = Mathf.Clamp(current, _surfaceClearance, max);
        SurfaceClearanceCurrent = current;
    }

    private bool TryResolveSupportPlaneV2(Vector3 bodyReference, Vector3 anchor, Vector3 preferredNormal,
        CollisionObject3D? holdCollider, out Vector3 planeNormal, out Vector3 planePoint)
    {
        planeNormal = Vector3.Zero;
        planePoint = Vector3.Zero;
#if DEBUG
        if (_v2DebugCandidateQueued)
        {
            planeNormal = _v2DebugCandidateNormal;
            planePoint = _v2DebugCandidatePoint;
            _v2LastCandidateId = "debug-support";
            _v2LastCandidateSource = "debug-candidate";
            _v2LastCandidateProvider = "debug";
            _v2DebugCandidateQueued = false;
            return true;
        }
#endif
        bool allowLegacy = _climbing?.Config.V2AllowLegacySupportFallback == true;
        ClimbingSupportPlane explicitPlane = ClimbingSupportResolver.Resolve(holdCollider, anchor,
            preferredNormal, allowLegacy);
        if (explicitPlane.IsValid)
        {
            _v2LastCandidateId = explicitPlane.SupportId;
            _v2LastCandidatePatchId = explicitPlane.PatchId;
            _v2LastCandidateSource = explicitPlane.Source;
            _v2LastCandidateProvider = explicitPlane.ProviderIdentity;
            planeNormal = explicitPlane.WorldNormal;
            planePoint = explicitPlane.WorldPoint;
            return true;
        }
        _v2LastCandidateId = "legacy";
        _v2LastCandidateSource = "legacy-fallback";
        _v2LastCandidateProvider = "none";
        if (!allowLegacy)
        {
            SetSupportProbeMiss("pending:legacy-disabled");
            return false;
        }
#if DEBUG
        SupportProbeMissReason = "pending:no-hit";
        SupportProbeGrabCollider = holdCollider is null ? "none" : $"{holdCollider.Name}:{holdCollider.GetType().Name}";
        SupportProbeGrabRid = holdCollider?.GetRid().Id ?? 0;
        SupportProbeGrabShape = holdCollider is null ? -1 : 0;
        SupportProbeHitRid = 0;
        SupportProbeHitShape = -1;
        SupportProbeHitPoint = SupportProbeHitNormal = Vector3.Zero;
#endif
        if (_body is null || !_body.IsInsideTree()) { SetSupportProbeMiss("pending:no-hit"); return false; }
        Vector3 probeOrigin = _climbing is not null && IsFinite(_climbing.ConstraintOrigin)
            ? _climbing.ConstraintOrigin : bodyReference;
        Vector3 toAnchor = anchor - probeOrigin;
        if (!IsFinite(toAnchor) || toAnchor.LengthSquared() < 0.0001f) { SetSupportProbeMiss("pending:start-inside-or-past"); return false; }
        Vector3 direction = toAnchor.Normalized();
        float depth = Mathf.Max(0.05f, _climbing?.Config.V2SupportProbeDepth ?? 0.75f);
        // Start just beyond the acquired anchor. This avoids starting inside a
        // thin hold or behind its backing wall while retaining the origin->anchor
        // direction used to orient the resulting support normal.
        Vector3 probeFrom = anchor + direction * 0.03f;
        Vector3 probeTo = anchor + direction * (depth + 0.12f);
        bool sharedRid = holdCollider is not null && holdCollider.GetRid() == _body.GetRid();
        // Excluding the hold RID would exclude every shape on a shared body and
        // can hide the actual backing wall. Exclude only the player; advance past
        // a near hold hit below so separate and shared-RID geometry both work.
        var excluded = new Godot.Collections.Array<Rid> { _body.GetRid() };
#if DEBUG
        SupportProbeFrom = probeFrom;
        SupportProbeTo = probeTo;
        SupportProbeExcludedRids = excluded.Count == 1
            ? excluded[0].Id.ToString()
            : $"{excluded[0].Id},{excluded[1].Id}";
#endif
        const int maxProbeSteps = 20;
        const float probeStep = 0.05f;
        for (int attempt = 0; attempt < maxProbeSteps; attempt++)
        {
            PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(probeFrom, probeTo);
            query.CollideWithBodies = true;
            query.CollideWithAreas = false;
            query.Exclude = excluded;
            Godot.Collections.Dictionary hit = _body.GetWorld3D().DirectSpaceState.IntersectRay(query);
            if (hit.Count == 0)
            {
                probeFrom += direction * probeStep;
                continue;
            }
            Vector3 hitPoint = hit["position"].AsVector3();
            Vector3 hitNormal = hit["normal"].AsVector3();
            ulong hitRid = hit.ContainsKey("rid") ? hit["rid"].AsRid().Id : 0;
            int hitShape = hit.ContainsKey("shape") ? (int)hit["shape"] : -1;
#if DEBUG
            SupportProbeHitRid = hitRid;
            SupportProbeHitShape = hitShape;
            SupportProbeHitPoint = hitPoint;
            SupportProbeHitNormal = hitNormal;
#endif
            if (!IsFinite(hitPoint)) { SetSupportProbeMiss("pending:start-inside-or-past"); return false; }
            float alongFromAnchor = (hitPoint - anchor).Dot(direction);
            if (holdCollider is not null && hitRid == holdCollider.GetRid().Id
                && (!sharedRid || alongFromAnchor < 0.08f))
            {
                SetSupportProbeMiss(sharedRid ? "pending:shared-rid" : "pending:grab-is-support");
                probeFrom = hitPoint + direction * probeStep;
                continue;
            }
            if (!IsFinite(hitNormal) || hitNormal.LengthSquared() < 0.000001f)
            { SetSupportProbeMiss("pending:invalid-normal"); return false; }
            hitNormal = hitNormal.Normalized();
            Vector3 towardBody = probeOrigin - hitPoint;
            if (hitNormal.Dot(towardBody) < 0f) hitNormal = -hitNormal;
            planeNormal = hitNormal;
            planePoint = hitPoint;
            return true;
        }
        SetSupportProbeMiss(sharedRid ? "pending:shared-rid" : "pending:start-inside-or-past");
        return false;
    }

#if DEBUG
    private void SetSupportProbeMiss(string reason) => SupportProbeMissReason = reason;
#endif

    private void ApplyOrdinaryHorizontalMovement(ref Vector3 velocity, bool grounded, float dt)
    {
        if (_head is null || _config is null) return;
        Vector3 forward = -_head.GlobalBasis.Z;
        forward.Y = 0f;
        forward = forward.LengthSquared() > 0.0001f ? forward.Normalized() : Vector3.Forward;
        Vector3 right = _head.GlobalBasis.X;
        right.Y = 0f;
        right = right.LengthSquared() > 0.0001f ? right.Normalized() : Vector3.Right;
        Vector3 wishDirection = right * RawInput.X + forward * -RawInput.Y;
        wishDirection = wishDirection.LengthSquared() > 0.0001f ? wishDirection.Normalized() : Vector3.Zero;
        float targetSpeed = IsSprinting ? _config.SprintSpeed : _config.WalkSpeed;
        Vector3 targetHorizontal = wishDirection * targetSpeed;
        Vector3 horizontal = new(velocity.X, 0f, velocity.Z);
        float acceleration = grounded
            ? (wishDirection == Vector3.Zero ? _config.GroundDeceleration : _config.GroundAcceleration)
            : _config.AirAcceleration * _config.AirControl;
        horizontal = horizontal.MoveToward(targetHorizontal, Mathf.Max(0f, acceleration) * dt);
        velocity.X = horizontal.X;
        velocity.Z = horizontal.Z;
    }

    private void ResetR1Diagnostics()
    {
        ActiveHandCount = 0;
        LeftActive = RightActive = ConstraintConflict = false;
        KsmTwoHandHold = KsmInputIgnored = false;
        SurfaceClearanceError = 0f;
        ClearanceContribution = Vector3.Zero;
        SurfaceNormal = CombinedSurfaceNormal = AnchorPosition = LeftAnchor = RightAnchor = ConstraintOrigin = ClimbWishDirection = Vector3.Zero;
        ClimbSurfaceNormal = SurfaceUp = SurfaceRight = ScreenSurfaceUp = ScreenSurfaceRight = SharedSurfaceNormal = WishNormalComponent = Vector3.Zero;
        SurfaceNormalAngle = 0f;
        SurfaceFrameMode = SurfaceFrameMode.Wall;
        SurfaceNormalAngleBetweenHands = 0f;
        NormalConflict = FrameFallback = false;
        AnchorDistance = LeftDistance = RightDistance = Stretch = LeftStretch = RightStretch = 0f;
        ClimbInputContribution = SharedInputContribution = LeftConstraintDelta = RightConstraintDelta = Vector3.Zero;
        TetherContribution = LeftTetherContribution = RightTetherContribution = Vector3.Zero;
        CombinedLoadBearingContribution = FrictionContribution = HardLimitContribution = Vector3.Zero;
        LeftHardLimitContribution = RightHardLimitContribution = Vector3.Zero;
        LeftLoadBearingContribution = RightLoadBearingContribution = Vector3.Zero;
        LeftOutwardRadialVelocity = RightOutwardRadialVelocity = 0f;
        LeftLoadBearingStrength = RightLoadBearingStrength = 0f;
        LeftPredictedAnchorDistance = RightPredictedAnchorDistance = 0f;
    }

    private void UpdateJumpTelemetry(bool grounded)
    {
        if (_body is null || !_trackingJump) return;
        _jumpPeakY = Mathf.Max(_jumpPeakY, _body.GlobalPosition.Y);
        CurrentJumpHeight = _jumpPeakY - _jumpTakeoff.Y;
        CurrentJumpDistance = new Vector2(_body.GlobalPosition.X - _jumpTakeoff.X, _body.GlobalPosition.Z - _jumpTakeoff.Z).Length();
        if (_body.IsOnFloor() && !grounded)
        {
            LastJumpHeight = CurrentJumpHeight;
            LastJumpDistance = CurrentJumpDistance;
            _trackingJump = false;
        }
    }

    private void CaptureSlideCollisions()
    {
        if (_body is null || _body.GetSlideCollisionCount() <= 0)
        {
            SlideCollisions = System.Array.Empty<MovementCollisionDiagnostic>();
            return;
        }
        int count = _body.GetSlideCollisionCount();
        var snapshots = new MovementCollisionDiagnostic[count];
        for (int i = 0; i < count; i++)
        {
            KinematicCollision3D collision = _body.GetSlideCollision(i);
            Vector3 normal = IsFinite(collision.GetNormal()) ? collision.GetNormal() : Vector3.Zero;
            GodotObject? collider = collision.GetCollider();
            snapshots[i] = new MovementCollisionDiagnostic(normal, collision.GetPosition(),
                VelocityBeforeMoveAndSlide.Dot(normal), VelocityAfterMoveAndSlide.Dot(normal),
                collision.GetTravel(), collision.GetRemainder(),
                collider?.GetInstanceId() ?? 0, collider is Node node ? node.Name.ToString() : collider?.GetClass() ?? "-");
        }
        SlideCollisions = snapshots;
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
