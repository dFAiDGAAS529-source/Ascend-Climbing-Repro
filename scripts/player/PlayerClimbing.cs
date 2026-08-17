using Godot;
using System;
using System.Collections.Generic;

namespace Ascend.Player;

public partial class PlayerClimbing : Node
{
    public HandGrabController LeftHand { get; private set; } = null!;
    public HandGrabController RightHand { get; private set; } = null!;
    public int AttachedHandCount => (LeftHand.IsAttached ? 1 : 0) + (RightHand.IsAttached ? 1 : 0);
    public bool ClimbingActive => AttachedHandCount > 0;
    public bool R1Active => ClimbingActive;
    public bool LeftActive => LeftHand.IsAttached;
    public bool RightActive => RightHand.IsAttached;
    public bool IsInitialized { get; private set; }
    public SurfaceGrabDetector Detector => _detector ?? throw new System.InvalidOperationException("PlayerClimbing is not initialized.");
    public ClimbingBodyController BodyController { get; private set; } = null!;
    public ClimbingConfig Config { get; private set; } = null!;
    public Vector3 AnchorPosition => LeftActive ? LeftHand.AnchorPoint : RightActive ? RightHand.AnchorPoint : Vector3.Zero;
    public Vector3 SurfaceNormal => CombinedSurfaceNormal;
    public Vector3 CombinedSurfaceNormal
    {
        get
        {
            if (LeftActive && RightActive)
            {
                Vector3 combined = LeftHand.AnchorNormal + RightHand.AnchorNormal;
                return combined.LengthSquared() > 0.000001f ? combined.Normalized() : LeftHand.AnchorNormal;
            }
            return LeftActive ? LeftHand.AnchorNormal : RightActive ? RightHand.AnchorNormal : Vector3.Zero;
        }
    }
    public Vector3 ConstraintOrigin => _body is null ? Vector3.Zero : SingleHandClimbingSolver.GetConstraintOrigin(_body.GlobalPosition, Config);
    public HandGrabCandidate LeftCandidate { get; private set; } = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
    public HandGrabCandidate RightCandidate { get; private set; } = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
    public SurfaceGrabRejectionReason LastAttachRejectReason { get; private set; } = SurfaceGrabRejectionReason.None;
    public SurfaceGrabRejectionReason LastTransferRejectReason { get; private set; } = SurfaceGrabRejectionReason.None;
    public HandGrabCandidate PendingTransferCandidate { get; private set; } = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
    public int AttachedTransferAttempts { get; private set; }
    public int AttachedTransferCommits { get; private set; }
    public int AttachedAnchorAdvanceCommits { get; private set; }
    public string LastTransferFromSupportId { get; private set; } = "none";
    public string LastTransferToSupportId { get; private set; } = "none";
    public string PendingTransferSupportId { get; private set; } = "none";
    public string PendingTransferPatchId { get; private set; } = "none";
    public float PendingTransferConfirmation { get; private set; }
    public HandReleaseReason LastReleaseReason { get; private set; } = HandReleaseReason.None;
    public bool SearchSuppressed { get; private set; }

    // R4B held-hand telemetry. Constraint origin never changes while a hand is
    // attached, so these values only drift from snapping/imprecision - release
    // requires a real window beyond the hard reach.
    public float LeftAnchorDistance { get; private set; }
    public float RightAnchorDistance { get; private set; }
    public SurfaceEligibilityClass LeftHeldClass { get; private set; } = SurfaceEligibilityClass.Wall;
    public SurfaceEligibilityClass RightHeldClass { get; private set; } = SurfaceEligibilityClass.Wall;
    public float LeftEligibilityGraceRemaining { get; private set; }
    public float RightEligibilityGraceRemaining { get; private set; }
    public Vector3 LeftVelocityBeforeRelease { get; private set; }
    public Vector3 RightVelocityBeforeRelease { get; private set; }

    private SurfaceGrabDetector? _detector;
    private PlayerHealth? _health;
    private CharacterBody3D? _body;
    private readonly TransferAcquisitionState _leftTransfer = new();
    private readonly TransferAcquisitionState _rightTransfer = new();
    private readonly HashSet<string> _visitedTransferSupports = new(StringComparer.Ordinal);
    // Generic support hysteresis: after an atomic transfer, do not immediately
    // reacquire the support we just left from a transient overlap hit.
    private string _previousTransferSupportId = "none";

    public ClimbingSupportPlane ResolveSupport(HandGrabCandidate candidate)
        => ClimbingSupportResolver.Resolve(candidate.Collider, candidate.Point, candidate.Normal);

    public void Initialize(CharacterBody3D body, Camera3D camera, PlayerHealth health, ClimbingConfig config, ClimbingBodyController bodyController)
    {
        if (IsInitialized) return;
        _body = body;
        _health = health;
        Config = config;
        BodyController = bodyController;
        LeftHand = new HandGrabController(HandSide.Left, "grab_left", config.AttachDuration);
        RightHand = new HandGrabController(HandSide.Right, "grab_right", config.AttachDuration);
        _detector = new SurfaceGrabDetector(body, camera, config);
        _health.Died += OnDied;
        SetPhysicsProcess(false);
        IsInitialized = true;
    }

    public override void _PhysicsProcess(double delta) => PhysicsTick(delta);

    public void PhysicsTick(double delta)
    {
        if (!IsInitialized || _detector is null || _body is null || GetTree().Paused) return;
        float dt = float.IsFinite((float)delta) && delta > 0.000001 ? (float)delta : 1f / 60f;
        bool leftHeld = Input.IsActionPressed(LeftHand.InputAction);
        bool rightHeld = Input.IsActionPressed(RightHand.InputAction);
        _detector.BeginTick(delta);
        if (!leftHeld || SearchSuppressed) _detector.ClearMemory(HandSide.Left);
        if (!rightHeld || SearchSuppressed) _detector.ClearMemory(HandSide.Right);
        // Normal acquisition belongs only to an unattached hand. Attached
        // hands keep their authoritative anchor and use RunTransferAcquisition,
        // whose cadence, intent gate and stable confirmation are independent.
        bool leftSearch = leftHeld && !LeftHand.IsAttached && !LeftHand.RequiresButtonRelease && !SearchSuppressed;
        bool rightSearch = rightHeld && !RightHand.IsAttached && !RightHand.RequiresButtonRelease && !SearchSuppressed;
        if (leftSearch)
        {
            LeftCandidate = _detector.Search(HandSide.Left, delta, ValidateCandidateForHand, beginTick: false);
        }
        else if (!LeftHand.IsAttached) LeftCandidate = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
        if (rightSearch)
        {
            RightCandidate = _detector.Search(HandSide.Right, delta, ValidateCandidateForHand, beginTick: false);
        }
        else if (!RightHand.IsAttached) RightCandidate = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
        ValidateAttachedHand(HandSide.Left, LeftHand, leftHeld, dt);
        ValidateAttachedHand(HandSide.Right, RightHand, rightHeld, dt);
        UpdateLastRejectReason(leftHeld, LeftHand, LeftCandidate);
        UpdateLastRejectReason(rightHeld, RightHand, RightCandidate);
        LeftCandidate = RunTransferAcquisition(HandSide.Left, LeftHand, leftHeld, dt, _leftTransfer, LeftCandidate);
        RightCandidate = RunTransferAcquisition(HandSide.Right, RightHand, rightHeld, dt, _rightTransfer, RightCandidate);
        PublishPendingTransfer();
        LeftHand.Tick(leftHeld, LeftCandidate, delta, !SearchSuppressed);
        RightHand.Tick(rightHeld, RightCandidate, delta, !SearchSuppressed);
        SyncBodyAnchors();
    }

    public void PostMovementTick()
    {
        if (!IsInitialized) return;
        float dt = 1f / Mathf.Max(1f, (float)Engine.PhysicsTicksPerSecond);
        ValidateAttachedHand(HandSide.Left, LeftHand, Input.IsActionPressed(LeftHand.InputAction), dt);
        ValidateAttachedHand(HandSide.Right, RightHand, Input.IsActionPressed(RightHand.InputAction), dt);
        SyncBodyAnchors();
    }

    public void SetSearchSuppressed(bool suppressed) => SearchSuppressed = suppressed;

    public void ReleaseAll(HandReleaseReason reason)
    {
        ForceRelease(LeftHand, reason, Input.IsActionPressed(LeftHand.InputAction));
        ForceRelease(RightHand, reason, Input.IsActionPressed(RightHand.InputAction));
        SyncBodyAnchors();
    }

    public void SyncBodyAnchors()
    {
        if (!IsInitialized) return;
        BodyController.ForceReset();
    }

    public void ForceReset()
    {
        LeftHand?.Reset();
        RightHand?.Reset();
        BodyController?.ForceReset();
        _detector?.Reset();
        LeftCandidate = RightCandidate = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
        LastAttachRejectReason = SurfaceGrabRejectionReason.None;
        LastTransferRejectReason = SurfaceGrabRejectionReason.None;
        PendingTransferCandidate = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
        _leftTransfer.Clear();
        _rightTransfer.Clear();
        AttachedTransferAttempts = AttachedTransferCommits = 0;
        AttachedAnchorAdvanceCommits = 0;
        LastTransferFromSupportId = LastTransferToSupportId = "none";
        PendingTransferSupportId = "none";
        PendingTransferPatchId = "none";
        PendingTransferConfirmation = 0f;
        _previousTransferSupportId = "none";
        _visitedTransferSupports.Clear();
        LastReleaseReason = HandReleaseReason.Reset;
        LeftAnchorDistance = RightAnchorDistance = 0f;
        LeftEligibilityGraceRemaining = RightEligibilityGraceRemaining = 0f;
        LeftVelocityBeforeRelease = RightVelocityBeforeRelease = Vector3.Zero;
        LeftHeldClass = RightHeldClass = SurfaceEligibilityClass.Wall;
        SearchSuppressed = false;
    }

    public override void _ExitTree()
    {
        if (_health is not null) _health.Died -= OnDied;
        ForceReset();
    }

    private HandGrabCandidate ValidateCandidateForHand(HandSide side, HandGrabCandidate candidate)
    {
        if (!candidate.IsValid) return candidate;
        HandGrabController hand = side == HandSide.Left ? LeftHand : RightHand;
        ClimbingSupportPlane candidateSupport = ResolveSupport(candidate);
        // A bounded attached-hand search may legitimately return another
        // entry point on the same semantic patch.  It is a ContinueClimb
        // intent (no anchor commit), not an ownership conflict; only the other
        // hand's ownership remains a hard rejection.
        HandGrabController other = side == HandSide.Left ? RightHand : LeftHand;
        bool otherOwnsSamePatch = false;
        if (other.IsAttached && candidate.Collider == other.Collider)
        {
            ClimbingSupportPlane otherSupport = ClimbingSupportResolver.Resolve(other.Collider,
                other.AnchorPoint, other.AnchorNormal);
            otherOwnsSamePatch = !candidateSupport.IsValid || !otherSupport.IsValid
                || ClimbingSupportResolver.SamePatch(candidateSupport, otherSupport);
        }
        if (otherOwnsSamePatch)
            return HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.AlreadyHeldByOtherHand, candidate.Point,
                candidate.Normal, candidate.Distance, candidate.Collider, candidate.QuerySource, candidate.Score,
                candidate.CameraDistance, candidate.AimAngle, candidate.HandBias);
        Vector3 eligibilityNormal = candidate.Normal;
        ClimbingSupportPlane explicitPlane = candidateSupport;
        if (explicitPlane.IsValid) eligibilityNormal = explicitPlane.WorldNormal;
        if (!SurfaceEligibility.Grabbable(eligibilityNormal, Config))
            return HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.UnsupportedSurface, candidate.Point, candidate.Normal,
                candidate.Distance, candidate.Collider, candidate.QuerySource, candidate.Score,
                candidate.CameraDistance, candidate.AimAngle, candidate.HandBias);
        float distance = ConstraintOrigin.DistanceTo(candidate.Point);
        if (!float.IsFinite(distance) || distance > Config.R1HardReachDistance)
            return HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.OutOfReach, candidate.Point, candidate.Normal,
                distance, candidate.Collider, candidate.QuerySource, candidate.Score,
                candidate.CameraDistance, candidate.AimAngle, candidate.HandBias);
        if (!HasBodyClearance(side, candidate, eligibilityNormal))
            return HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoBodyClearance, candidate.Point, candidate.Normal,
                distance, candidate.Collider, candidate.QuerySource, candidate.Score,
                candidate.CameraDistance, candidate.AimAngle, candidate.HandBias);
        return candidate;
    }

    private HandGrabCandidate RunTransferAcquisition(HandSide side, HandGrabController hand, bool held, float dt,
        TransferAcquisitionState state, HandGrabCandidate visibleCandidate)
    {
        if (!hand.IsAttached || !held || SearchSuppressed || !HasTraversalIntent())
        {
            state.Clear();
            return visibleCandidate;
        }

        state.Cooldown -= dt;
        state.Remaining -= dt;
        if (state.Remaining <= 0f) state.ClearCandidate();
        if (state.Cooldown > 0f) return state.Candidate.IsValid ? state.Candidate : visibleCandidate;

        state.Cooldown = Mathf.Max(1f / Mathf.Max(1f, (float)Engine.PhysicsTicksPerSecond),
            Config.TransferSearchInterval);
        HandGrabCandidate candidate = _detector!.Search(side, dt, ValidateTransferCandidate,
            beginTick: false, boundedTransfer: true);
        AttachedTransferAttempts++;
        // The detector's geometric score is view-biased and may prefer a
        // nearby point on the current patch over a reachable neighboring
        // patch.  Attached traversal intent must stage the semantic transfer
        // candidate whenever one exists; camera alignment remains only a
        // tie-break within that transfer set.  This keeps ordinary W input
        // from requiring a precision ray at the next face.
        candidate = PreferPatchTransferCandidate(hand, candidate,
            side == HandSide.Left ? _detector.LeftValidatedCandidates : _detector.RightValidatedCandidates);
        visibleCandidate = candidate;
        if (!candidate.IsValid)
        {
            state.ClearCandidate();
            // A current/other owned collider is intentionally a quiet miss,
            // not a per-tick AlreadyHeldByOtherHand headline.
            LastTransferRejectReason = candidate.Rejection;
            return visibleCandidate;
        }

        ClimbingSupportPlane support = ResolveSupport(candidate);
        if (!support.IsValid)
        {
            state.ClearCandidate();
            LastTransferRejectReason = SurfaceGrabRejectionReason.UnsupportedSurface;
            return visibleCandidate;
        }
        ClimbingSupportPlane currentSupport = ClimbingSupportResolver.Resolve(hand.Collider, hand.AnchorPoint, hand.AnchorNormal);
        bool samePatchAdvance = currentSupport.IsValid && ClimbingSupportResolver.SamePatch(currentSupport, support);
        if (state.SupportId != support.SupportId || state.PatchId != support.PatchId || state.IsAnchorAdvance != samePatchAdvance)
        {
            state.Candidate = candidate;
            state.SupportId = support.SupportId;
            state.PatchId = support.PatchId;
            state.Confirmed = 0f;
            state.IsAnchorAdvance = samePatchAdvance;
        }
        else state.Candidate = candidate;
        state.Confirmed += state.Cooldown;
        state.Remaining = Mathf.Max(state.Cooldown, Config.TransferPendingLifetime);
        LastTransferRejectReason = SurfaceGrabRejectionReason.None;
        return visibleCandidate;
    }

    private HandGrabCandidate PreferPatchTransferCandidate(HandGrabController hand,
        HandGrabCandidate fallback, IReadOnlyList<HandGrabCandidate> candidates)
    {
        if (!hand.IsAttached || candidates.Count == 0) return fallback;
        ClimbingSupportPlane current = ClimbingSupportResolver.Resolve(hand.Collider, hand.AnchorPoint, hand.AnchorNormal);
        if (!current.IsValid) return fallback;
        HandGrabCandidate best = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
        float bestScore = float.NegativeInfinity;
        foreach (HandGrabCandidate candidate in candidates)
        {
            if (!candidate.IsValid || candidate.Collider is null) continue;
            ClimbingSupportPlane target = ResolveSupport(candidate);
            if (!target.IsValid || ClimbingSupportResolver.SamePatch(current, target)) continue;
            float verticalProgress = (candidate.Point - ConstraintOrigin).Dot(Vector3.Up);
            if (!float.IsFinite(verticalProgress) || verticalProgress <= 0.02f) continue;
            float score = candidate.Score + Mathf.Clamp(verticalProgress, 0f, 2f) * 0.5f;
            if (score > bestScore)
            {
                best = candidate;
                bestScore = score;
            }
        }
        return best.IsValid ? best : fallback;
    }

    // T2A deliberately separates acquisition from commitment.  An attached
    // hand may stage a bounded, fully validated candidate, but only the
    // once-per-tick traversal arbitration is allowed to commit that candidate.
    // This preserves the old anchor as authoritative until the action is
    // selected, and prevents a broad patch search from racing locomotion.
    public bool IsResolvedCandidateReady(HandGrabCandidate candidate)
        => IsStateReady(_leftTransfer, candidate) || IsStateReady(_rightTransfer, candidate);

    public bool CommitResolvedTraversalCandidate(TraversalIntentSelection selection)
    {
        if (selection.Action is not (TraversalIntentAction.SurfaceTransfer or TraversalIntentAction.ContinueClimb))
            return false;
        return CommitResolvedTraversalCandidate(LeftHand, _leftTransfer, selection)
            || CommitResolvedTraversalCandidate(RightHand, _rightTransfer, selection);
    }

    private bool CommitResolvedTraversalCandidate(HandGrabController hand, TransferAcquisitionState state,
        TraversalIntentSelection selection)
    {
        if (!hand.IsAttached || !IsStateReady(state, selection.Candidate))
        {
            return false;
        }
        ClimbingSupportPlane previousSupport = ClimbingSupportResolver.Resolve(hand.Collider, hand.AnchorPoint, hand.AnchorNormal);
        ClimbingSupportPlane support = ResolveSupport(state.Candidate);
        if (!previousSupport.IsValid || !support.IsValid)
        {
            return false;
        }
        bool samePatch = ClimbingSupportResolver.SamePatch(previousSupport, support);
        if ((selection.Action == TraversalIntentAction.SurfaceTransfer) == samePatch)
        {
            return false;
        }

        bool committed = samePatch || hand.Collider == state.Candidate.Collider
            ? hand.TryAdvanceAnchorTo(state.Candidate)
            : hand.TryTransferTo(state.Candidate);
        if (!committed)
        {
            return false;
        }

        if (samePatch) AttachedAnchorAdvanceCommits++;
        else AttachedTransferCommits++;
        LastTransferFromSupportId = previousSupport.SupportId;
        LastTransferToSupportId = support.SupportId;
        LastTransferRejectReason = SurfaceGrabRejectionReason.None;
        if (!samePatch)
        {
            _previousTransferSupportId = previousSupport.SemanticId;
            _visitedTransferSupports.Add(previousSupport.SemanticId);
        }
        state.Clear();
        PublishPendingTransfer();
        return true;
    }

    private bool IsStateReady(TransferAcquisitionState state, HandGrabCandidate candidate)
    {
        if (!state.Candidate.IsValid || candidate.Collider is null || state.Candidate.Collider != candidate.Collider)
            return false;
        ClimbingSupportPlane support = ResolveSupport(candidate);
        if (state.SupportId != support.SupportId || state.PatchId != support.PatchId) return false;
        return state.Confirmed + 0.0001f >= Mathf.Max(0f, Config.TransferConfirmationTime);
    }

    private bool IsStateReady(TransferAcquisitionState state, TraversalIntentCandidate candidate)
    {
        if (!state.Candidate.IsValid || state.Candidate.Collider is null
            || state.Candidate.Collider.GetInstanceId() != candidate.CandidateColliderId
            || state.SupportId != candidate.TargetSupportId || state.PatchId != candidate.TargetPatchId) return false;
        return state.Confirmed + 0.0001f >= Mathf.Max(0f, Config.TransferConfirmationTime);
    }

    private HandGrabCandidate ValidateTransferCandidate(HandSide side, HandGrabCandidate candidate)
    {
        if (!candidate.IsValid) return candidate;
        HandGrabController hand = side == HandSide.Left ? LeftHand : RightHand;
        HandGrabController other = side == HandSide.Left ? RightHand : LeftHand;
        ClimbingSupportPlane candidateSupport = ResolveSupport(candidate);
        ClimbingSupportPlane currentSupport = ClimbingSupportResolver.Resolve(hand.Collider, hand.AnchorPoint, hand.AnchorNormal);
        // A different collider can only be acquired from the advertised
        // outside half-space. A negative signed distance means the candidate
        // is a back face hidden behind that body. Same-collider face transfer
        // is the deliberate exception: its short edge motion can move around
        // the shared rim after LOS/clearance have validated the patch.
        if (candidateSupport.IsValid && candidate.Collider != hand.Collider
            && (ConstraintOrigin - candidate.Point).Dot(candidateSupport.WorldNormal) < -0.05f)
            return HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.Occluded, candidate.Point,
                candidate.Normal, candidate.Distance, candidate.Collider, candidate.QuerySource, candidate.Score,
                candidate.CameraDistance, candidate.AimAngle, candidate.HandBias);
        ClimbingSupportPlane otherSupport = other.IsAttached && candidate.Collider == other.Collider
            ? ClimbingSupportResolver.Resolve(other.Collider, other.AnchorPoint, other.AnchorNormal)
            : default;
        bool otherOwnsSamePatch = other.IsAttached && candidate.Collider == other.Collider
            && (!candidateSupport.IsValid || !otherSupport.IsValid
                || ClimbingSupportResolver.SamePatch(candidateSupport, otherSupport));
        if (!candidateSupport.IsValid || !currentSupport.IsValid
            || candidateSupport.SemanticId == _previousTransferSupportId
            || (_visitedTransferSupports.Contains(candidateSupport.SemanticId)
                && candidateSupport.SemanticId != currentSupport.SemanticId)
            || otherOwnsSamePatch)
            return HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit, candidate.Point,
                candidate.Normal, candidate.Distance, candidate.Collider, candidate.QuerySource, candidate.Score,
                candidate.CameraDistance, candidate.AimAngle, candidate.HandBias);
        HandGrabCandidate validated = ValidateCandidateForHand(side, candidate);
        return validated;
    }

    private bool HasTraversalIntent()
    {
        Vector2 intent = Input.GetVector("move_left", "move_right", "move_forward", "move_backward");
        return intent.Length() >= Mathf.Clamp(Config.TransferIntentDeadzone, 0f, 1f);
    }

    private void PublishPendingTransfer()
    {
        TransferAcquisitionState state = _leftTransfer.Candidate.IsValid ? _leftTransfer : _rightTransfer;
        PendingTransferCandidate = state.Candidate;
        PendingTransferSupportId = state.Candidate.IsValid ? state.SupportId : "none";
        PendingTransferPatchId = state.Candidate.IsValid ? state.PatchId : "none";
        PendingTransferConfirmation = state.Candidate.IsValid ? state.Confirmed : 0f;
    }

    private bool HasBodyClearance(HandSide side, HandGrabCandidate candidate, Vector3 supportNormal)
    {
        if (_body is null || candidate.Collider is null) return false;
        CollisionShape3D? bodyCollision = _body.GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
        if (bodyCollision?.Shape is null || bodyCollision.Disabled) return false;

        Vector3 normal = supportNormal.LengthSquared() > 0.000001f
            ? supportNormal.Normalized()
            : Vector3.Zero;
        if (normal == Vector3.Zero) return false;

        Vector3 restingConstraintOrigin = candidate.Point + normal * Mathf.Max(0f, Config.R1SlackDistance);
        Vector3 restingBodyPosition = restingConstraintOrigin
            - Vector3.Up * Mathf.Max(0f, Config.R1ConstraintOriginHeight);
        Transform3D restingBody = new(_body.GlobalBasis, restingBodyPosition);
        var query = new PhysicsShapeQueryParameters3D
        {
            Shape = bodyCollision.Shape,
            Transform = bodyCollision.GlobalTransform,
            CollisionMask = 1,
            CollideWithBodies = true,
            CollideWithAreas = false,
            Margin = 0.01f,
            Exclude = new Godot.Collections.Array<Rid> { _body.GetRid(), candidate.Collider.GetRid() }
        };
        var currentHits = _body.GetWorld3D().DirectSpaceState.IntersectShape(query, 8);
        HashSet<ulong> currentColliderIds = new();
        foreach (Godot.Collections.Dictionary hit in currentHits)
            if (hit.TryGetValue("collider_id", out Variant id)) currentColliderIds.Add((ulong)id.AsInt64());

        HandGrabController other = side == HandSide.Left ? RightHand : LeftHand;
        bool stagedTransfer = other.IsAttached
            && !ClimbingSupportResolver.SamePatch(
                ClimbingSupportResolver.Resolve(other.Collider, other.AnchorPoint, other.AnchorNormal),
                ClimbingSupportResolver.Resolve(candidate.Collider, candidate.Point, candidate.Normal));
        float[] stages = stagedTransfer ? [0.25f, 0.50f] : [1f];
        foreach (float stage in stages)
        {
            Transform3D stagedBody = new(_body.GlobalBasis,
                _body.GlobalPosition.Lerp(restingBodyPosition, stage));
            query.Transform = stagedBody * bodyCollision.Transform;
            var restingHits = _body.GetWorld3D().DirectSpaceState.IntersectShape(query, 8);
            foreach (Godot.Collections.Dictionary hit in restingHits)
            {
                if (!hit.TryGetValue("collider_id", out Variant id)
                    || !currentColliderIds.Contains((ulong)id.AsInt64())) return false;
            }
        }
        return true;
    }

    private void UpdateLastRejectReason(bool held, HandGrabController hand, HandGrabCandidate candidate)
    {
        if (!held || hand.IsAttached) return;
        LastAttachRejectReason = candidate.IsValid ? SurfaceGrabRejectionReason.None : candidate.Rejection;
    }

    private void ValidateAttachedHand(HandSide side, HandGrabController hand, bool buttonHeld, float dt)
    {
        if (!hand.IsAttached)
        {
            if (side == HandSide.Left)
            {
                LeftAnchorDistance = 0f;
                LeftEligibilityGraceRemaining = 0f;
                LeftHeldClass = SurfaceEligibilityClass.Wall;
            }
            else
            {
                RightAnchorDistance = 0f;
                RightEligibilityGraceRemaining = 0f;
                RightHeldClass = SurfaceEligibilityClass.Wall;
            }
            return;
        }
        GodotObject? liveObject = hand.ColliderInstanceId == 0 ? null : GodotObject.InstanceFromId(hand.ColliderInstanceId);
        if (liveObject is not CollisionObject3D collider || !collider.IsInsideTree())
        {
            ForceRelease(hand, HandReleaseReason.AnchorLost, buttonHeld);
            return;
        }

        float distance = ConstraintOrigin.DistanceTo(hand.AnchorPoint);
        if (!float.IsFinite(distance))
        {
            ForceRelease(hand, HandReleaseReason.ReachExceeded, buttonHeld);
            return;
        }

        SurfaceEligibilityClass heldClass = SurfaceEligibility.Classify(hand.AnchorNormal, Config);
        float grace = SurfaceEligibility.HeldAnchorEligible(hand.AnchorNormal, Config, attached: true)
            ? Mathf.Max(0f, Config.HeldAnchorEligibilityGraceTime)
            : Mathf.Max(0f, (side == HandSide.Left ? LeftEligibilityGraceRemaining : RightEligibilityGraceRemaining) - dt);
        if (side == HandSide.Left)
        {
            LeftAnchorDistance = distance;
            LeftEligibilityGraceRemaining = grace;
            LeftHeldClass = heldClass;
        }
        else
        {
            RightAnchorDistance = distance;
            RightEligibilityGraceRemaining = grace;
            RightHeldClass = heldClass;
        }
        if (grace <= 0f && !SurfaceEligibility.HeldAnchorEligible(hand.AnchorNormal, Config, attached: true))
        {
            ForceRelease(hand, HandReleaseReason.UnsupportedSurface, buttonHeld);
            return;
        }

        // Authenticated reach break: the measured reach can only come from an
        // actual body/anchor separation, not from a lost detector candidate.
        float hardBreakReach = Mathf.Max(Config.R1HardReachDistance, Config.R1HardReachDistance + Config.HardBreakReachMargin);
        if (distance > hardBreakReach)
        {
            // Give a validated same-patch anchor advance one arbitration tick
            // to commit before the authenticated reach break.  The candidate
            // was acquired by the bounded transfer search and still passes
            // the normal reach/LOS/clearance gates; this is not reacquisition
            // and does not relax the hard-break distance for an unvalidated
            // contact.
            bool pendingAdvance = side == HandSide.Left
                ? HasPendingAnchorAdvance(_leftTransfer, hand)
                : HasPendingAnchorAdvance(_rightTransfer, hand);
            if (!pendingAdvance)
                ForceRelease(hand, HandReleaseReason.ReachExceeded, buttonHeld);
        }
    }

    private bool HasPendingAnchorAdvance(TransferAcquisitionState state, HandGrabController hand)
    {
        if (!state.Candidate.IsValid || state.Candidate.Collider is null || !hand.IsAttached)
            return false;
        return state.Candidate.Point.DistanceSquaredTo(hand.AnchorPoint) > 0.000001f;
    }

    private void ForceRelease(HandGrabController hand, HandReleaseReason reason, bool buttonHeld)
    {
        if (!hand.IsAttached && hand.State != HandGrabState.Searching) return;
        if (hand.HandSide == HandSide.Left)
        {
            LeftVelocityBeforeRelease = _body?.Velocity ?? Vector3.Zero;
            LeftEligibilityGraceRemaining = 0f;
        }
        else
        {
            RightVelocityBeforeRelease = _body?.Velocity ?? Vector3.Zero;
            RightEligibilityGraceRemaining = 0f;
        }
        hand.ForceRelease(reason, buttonHeld);
        LastReleaseReason = reason;
    }

    private void OnDied(string reason) => ForceReset();

    private sealed class TransferAcquisitionState
    {
        public HandGrabCandidate Candidate = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
        public string SupportId = "none";
        public string PatchId = "none";
        public float Confirmed;
        public float Remaining;
        public float Cooldown;
        public bool IsAnchorAdvance;

        public void ClearCandidate()
        {
            Candidate = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
            SupportId = "none";
            PatchId = "none";
            Confirmed = Remaining = 0f;
            IsAnchorAdvance = false;
        }

        public void Clear()
        {
            ClearCandidate();
            Cooldown = 0f;
        }
    }
}

internal static class Vector3Extensions
{
    public static bool IsFinite(this Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
