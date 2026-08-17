using Godot;

namespace Ascend.Player;

public partial class PlayerTopOut : Node
{
    private CharacterBody3D? _body;
    private PlayerClimbing? _climbing;
    private ClimbingConfig? _config;
    private int _stalledTicks;
    private Vector3 _lastPosition;
    private TraversalIntentSelection _resolverSelection = TraversalIntentSelection.None;

    public TopOutState State { get; private set; } = TopOutState.Inactive;
    public LedgeCandidate Candidate { get; private set; } = LedgeCandidate.Invalid(LedgeRejectionReason.NoWall);
    public LedgeTopOutDetector Detector { get; private set; } = null!;
    public Vector3 DesiredVelocity { get; private set; }
    public float Elapsed { get; private set; }
    public bool IsActive => State is TopOutState.Rising or TopOutState.MovingOver or TopOutState.Settling;
    public bool RequiresFloatingMode => State is TopOutState.Rising or TopOutState.MovingOver;

    public void SetResolverSelection(TraversalIntentSelection selection) => _resolverSelection = selection;

    public void Initialize(CharacterBody3D body, PlayerClimbing climbing, ClimbingConfig config)
    {
        _body = body;
        _climbing = climbing;
        _config = config;
        Detector = new LedgeTopOutDetector(body, config);
        SetPhysicsProcess(false);
        ForceReset();
    }

    public void PhysicsTick(double delta)
    {
        if (_body is null || _climbing is null || _config is null) return;
        float dt = float.IsFinite((float)delta) && delta > 0.000001 ? (float)delta : 1f / 60f;
        if (State is TopOutState.Completed or TopOutState.Cancelled)
        {
            State = TopOutState.Inactive;
            DesiredVelocity = Vector3.Zero;
            _climbing.SetSearchSuppressed(false);
        }

        if (State == TopOutState.Inactive)
        {
            Candidate = _climbing.ClimbingActive ? Detector.Detect(_climbing) : LedgeCandidate.Invalid(LedgeRejectionReason.NoWall);
            // A climb commonly starts with W before the edge becomes valid.
            // Holding W must therefore be a real top-out intent once the
            // ordinary detector has produced a valid candidate.
            bool topOutIntent = Input.IsActionPressed("jump") || Input.IsActionPressed("move_forward");
            if (_climbing.ClimbingActive && Candidate.IsValid && _body.GlobalPosition.Y < Candidate.TopPoint.Y && topOutIntent
                && _resolverSelection.Action == TraversalIntentAction.TopOut)
                StartTopOut(Candidate);
            return;
        }

        Elapsed += dt;
        if (Elapsed > _config.TopOutMaximumDuration || !Candidate.IsValid)
        {
            Cancel();
            return;
        }

        DesiredVelocity = State switch
        {
            TopOutState.Rising => TopOutMotionPolicy.VelocityTowardY(_body.GlobalPosition,
                Candidate.TopPoint.Y + _config.TopOutRiseClearance, _config.TopOutRiseSpeed, dt),
            TopOutState.MovingOver => TopOutMotionPolicy.VelocityTowardHorizontal(_body.GlobalPosition,
                Candidate.TargetBodyPosition, _config.TopOutForwardSpeed, dt),
            TopOutState.Settling => Vector3.Down * Mathf.Max(0.1f, _config.TopOutSettleSpeed),
            _ => Vector3.Zero
        };
        if (!DesiredVelocity.IsFinite()) Cancel();
    }

    public void PostMovementTick()
    {
        if (_body is null || _config is null || !IsActive) return;
        float tolerance = Mathf.Max(0.01f, _config.TopOutPositionTolerance);
        Vector3 moved = _body.GlobalPosition - _lastPosition;
        _lastPosition = _body.GlobalPosition;

        if (State == TopOutState.Rising && _body.GlobalPosition.Y >= Candidate.TopPoint.Y + _config.TopOutRiseClearance - tolerance)
        {
            State = TopOutState.MovingOver;
            _stalledTicks = 0;
        }
        else if (State == TopOutState.MovingOver)
        {
            Vector2 remaining = new(Candidate.TargetBodyPosition.X - _body.GlobalPosition.X,
                Candidate.TargetBodyPosition.Z - _body.GlobalPosition.Z);
            if (remaining.Length() <= tolerance)
            {
                State = TopOutState.Settling;
                _stalledTicks = 0;
            }
            else
            {
                Vector2 horizontalMove = new(moved.X, moved.Z);
                _stalledTicks = horizontalMove.LengthSquared() < 0.000001f ? _stalledTicks + 1 : 0;
                if (_stalledTicks > 6) Cancel();
            }
        }
        else if (State == TopOutState.Settling && _body.IsOnFloor())
        {
            State = TopOutState.Completed;
            DesiredVelocity = Vector3.Zero;
            _climbing?.SetSearchSuppressed(false);
        }
    }

    public void ForceReset()
    {
        State = TopOutState.Inactive;
        Candidate = LedgeCandidate.Invalid(LedgeRejectionReason.NoWall);
        DesiredVelocity = Vector3.Zero;
        Elapsed = 0f;
        _stalledTicks = 0;
        _climbing?.SetSearchSuppressed(false);
    }

    private void StartTopOut(LedgeCandidate candidate)
    {
        Candidate = candidate;
        State = TopOutState.Rising;
        Elapsed = 0f;
        _stalledTicks = 0;
        _lastPosition = _body!.GlobalPosition;
        _climbing!.SetSearchSuppressed(true);
        _climbing.ReleaseAll(HandReleaseReason.TopOut);
    }

    private void Cancel()
    {
        State = TopOutState.Cancelled;
        DesiredVelocity = Vector3.Zero;
        _climbing?.SetSearchSuppressed(false);
    }

}

public static class TopOutMotionPolicy
{
    public static Vector3 VelocityTowardY(Vector3 current, float targetY, float speed, float dt)
    {
        float distance = targetY - current.Y;
        if (!float.IsFinite(distance) || distance <= 0f || !float.IsFinite(dt) || dt <= 0f) return Vector3.Zero;
        return Vector3.Up * Mathf.Min(Mathf.Max(0.1f, speed), distance / dt);
    }

    public static Vector3 VelocityTowardHorizontal(Vector3 current, Vector3 target, float speed, float dt)
    {
        Vector3 delta = new(target.X - current.X, 0f, target.Z - current.Z);
        float distance = delta.Length();
        if (!float.IsFinite(distance) || distance <= 0.0001f || !float.IsFinite(dt) || dt <= 0f) return Vector3.Zero;
        return delta / distance * Mathf.Min(Mathf.Max(0.1f, speed), distance / dt);
    }
}
