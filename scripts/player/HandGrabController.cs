using Godot;

namespace Ascend.Player;

public sealed class HandGrabController
{
    public HandSide HandSide { get; }
    public StringName InputAction { get; }
    public HandGrabState State { get; private set; } = HandGrabState.Idle;
    public bool ButtonHeld { get; private set; }
    public bool GrabIntentHeld => ButtonHeld && !IsAttached && !_requiresButtonRelease;
    public HandGrabCandidate CurrentCandidate { get; private set; } = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
    public Vector3 AnchorPoint { get; private set; }
    public Vector3 AnchorNormal { get; private set; }
    public float AnchorDistance { get; private set; }
    public CollisionObject3D? Collider { get; private set; }
    public ulong ColliderInstanceId { get; private set; }
    public HandAnimationState CurrentAnimationState { get; private set; } = HandAnimationState.Idle;
    public HandReleaseReason LastReleaseReason { get; private set; } = HandReleaseReason.None;
    public GrabActivationReason LastGrabReason { get; private set; } = GrabActivationReason.None;
    public GrabQuerySource LastGrabQuerySource { get; private set; } = GrabQuerySource.None;
    public bool RequiresButtonRelease => _requiresButtonRelease;
    public bool IsAttached => State is HandGrabState.Attaching or HandGrabState.Holding;

    /// <summary>Atomically replaces an existing held contact after the normal
    /// acquisition validator has accepted a different support.</summary>
    public bool TryTransferTo(HandGrabCandidate candidate)
    {
        if (!IsAttached || !candidate.IsValid || candidate.Collider is null)
            return false;
        ClimbingSupportPlane currentSupport = ClimbingSupportResolver.Resolve(Collider, AnchorPoint, AnchorNormal);
        ClimbingSupportPlane targetSupport = ClimbingSupportResolver.Resolve(candidate.Collider, candidate.Point, candidate.Normal);
        if (candidate.Collider == Collider && ClimbingSupportResolver.SamePatch(currentSupport, targetSupport)
            && candidate.Point.DistanceSquaredTo(AnchorPoint) <= 0.000001f
            && candidate.Normal.DistanceSquaredTo(AnchorNormal) <= 0.000001f)
            return false;
        AnchorPoint = candidate.Point;
        AnchorNormal = candidate.Normal;
        AnchorDistance = candidate.Distance;
        Collider = candidate.Collider;
        ColliderInstanceId = candidate.Collider.GetInstanceId();
        LastGrabQuerySource = candidate.QuerySource;
        LastGrabReason = GrabActivationReason.HeldIntent;
        State = HandGrabState.Holding;
        CurrentAnimationState = HandAnimationState.Hold;
        return true;
    }

    /// <summary>Atomically advances the contact on the same support plane.
    /// The authoritative support/frame/owner remain unchanged; only the
    /// physical hand anchor and collider are replaced after stable validation.</summary>
    public bool TryAdvanceAnchorTo(HandGrabCandidate candidate)
    {
        if (!IsAttached || !candidate.IsValid || candidate.Collider is null)
            return false;
        // A same-collider face transfer is a real semantic transition.  The
        // collider identity alone is therefore not a sufficient duplicate
        // check: compare the resolved surface patch (and normal) instead.
        ClimbingSupportPlane currentSupport = ClimbingSupportResolver.Resolve(Collider, AnchorPoint, AnchorNormal);
        ClimbingSupportPlane targetSupport = ClimbingSupportResolver.Resolve(candidate.Collider, candidate.Point, candidate.Normal);
        if (candidate.Collider == Collider && ClimbingSupportResolver.SamePatch(currentSupport, targetSupport)
            && candidate.Point.DistanceSquaredTo(AnchorPoint) <= 0.000001f
            && candidate.Normal.DistanceSquaredTo(AnchorNormal) <= 0.000001f)
            return false;
        AnchorPoint = candidate.Point;
        AnchorNormal = candidate.Normal;
        AnchorDistance = candidate.Distance;
        Collider = candidate.Collider;
        ColliderInstanceId = candidate.Collider.GetInstanceId();
        LastGrabQuerySource = candidate.QuerySource;
        LastGrabReason = GrabActivationReason.HeldIntent;
        State = HandGrabState.Holding;
        CurrentAnimationState = HandAnimationState.Hold;
        return true;
    }

    // R4B test hook: attaches the hand to a fixed anchor without going through the
    // candidate stream, so runtime checks can distinguish "the acquisition still
    // sees nothing" from "the held hand was released for a bad reason".
    public void DebugAttachTo(CollisionObject3D collider, Vector3 anchor, Vector3 normal)
    {
        AnchorPoint = anchor;
        AnchorNormal = normal;
        AnchorDistance = anchor.DistanceTo(Vector3.Zero);
        Collider = collider;
        ColliderInstanceId = collider.GetInstanceId();
        State = HandGrabState.Holding;
        _requiresButtonRelease = false;
        LastGrabReason = GrabActivationReason.Direct;
        LastGrabQuerySource = GrabQuerySource.None;
        CurrentAnimationState = HandAnimationState.Hold;
    }

    private readonly float _attachDuration;
    private double _attachElapsed;
    private bool _requiresButtonRelease;

    public HandGrabController(HandSide handSide, StringName inputAction, float attachDuration = 0.12f)
    {
        HandSide = handSide;
        InputAction = inputAction;
        _attachDuration = Mathf.Max(0f, attachDuration);
    }

    public void Tick(bool buttonHeld, HandGrabCandidate candidate, double delta = 1.0, bool searchEnabled = true)
    {
        bool intentWasHeld = ButtonHeld;
        ButtonHeld = buttonHeld;
        if (State == HandGrabState.Disabled) return;

        if (!buttonHeld)
        {
            _requiresButtonRelease = false;
            if (State is not HandGrabState.Idle and not HandGrabState.Releasing)
            {
                BeginRelease(HandReleaseReason.InputReleased, requireButtonRelease: false);
                return;
            }

            State = HandGrabState.Idle;
            CurrentAnimationState = HandAnimationState.Idle;
            CurrentCandidate = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
            return;
        }

        if (_requiresButtonRelease || !searchEnabled)
        {
            CurrentCandidate = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
            return;
        }

        CurrentCandidate = candidate;
        if (State is HandGrabState.Idle or HandGrabState.Releasing)
        {
            State = HandGrabState.Searching;
            CurrentAnimationState = HandAnimationState.Reach;
        }

        if (State == HandGrabState.Searching && candidate.IsValid && candidate.Collider is not null)
        {
            State = HandGrabState.Attaching;
            AnchorPoint = candidate.Point;
            AnchorNormal = candidate.Normal;
            AnchorDistance = candidate.Distance;
            Collider = candidate.Collider;
            ColliderInstanceId = candidate.Collider.GetInstanceId();
            LastGrabQuerySource = candidate.QuerySource;
            LastGrabReason = candidate.QuerySource == GrabQuerySource.ForgivenessCache
                ? GrabActivationReason.Forgiveness
                : intentWasHeld ? GrabActivationReason.HeldIntent : GrabActivationReason.Direct;
            _attachElapsed = 0;
            CurrentAnimationState = HandAnimationState.Contact;
            return;
        }

        if (State == HandGrabState.Attaching)
        {
            _attachElapsed += delta;
            if (_attachElapsed >= _attachDuration)
            {
                State = HandGrabState.Holding;
                CurrentAnimationState = HandAnimationState.Hold;
            }
        }
    }

    public void Reset()
    {
        ButtonHeld = false;
        _requiresButtonRelease = false;
        LastReleaseReason = HandReleaseReason.Reset;
        LastGrabReason = GrabActivationReason.None;
        LastGrabQuerySource = GrabQuerySource.None;
        State = HandGrabState.Idle;
        CurrentAnimationState = HandAnimationState.Idle;
        ClearContact();
        CurrentCandidate = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
    }

    public void SetDisabled(bool disabled)
    {
        Reset();
        if (!disabled) return;
        State = HandGrabState.Disabled;
        CurrentAnimationState = HandAnimationState.Hidden;
    }

    public void ForceRelease(HandReleaseReason reason, bool buttonHeld)
    {
        ButtonHeld = buttonHeld;
        if (!IsAttached && State != HandGrabState.Searching) return;
        BeginRelease(reason, requireButtonRelease: buttonHeld);
    }

    private void BeginRelease(HandReleaseReason reason, bool requireButtonRelease)
    {
        State = HandGrabState.Releasing;
        CurrentAnimationState = HandAnimationState.Release;
        LastReleaseReason = reason;
        _requiresButtonRelease = requireButtonRelease;
        CurrentCandidate = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
        ClearContact();
    }

    private void ClearContact()
    {
        AnchorPoint = Vector3.Zero;
        AnchorNormal = Vector3.Zero;
        AnchorDistance = 0;
        Collider = null;
        ColliderInstanceId = 0;
        _attachElapsed = 0;
    }
}
