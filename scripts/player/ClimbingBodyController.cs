using Godot;

namespace Ascend.Player;

public enum AnchorSyncState
{
    None,
    Acquired,
    Unchanged,
    Changed,
    Released
}

public partial class ClimbingBodyController : Node
{
    private CharacterBody3D? _body;
    private ClimbingConfig? _config;
    private Vector3? _leftAnchor;
    private Vector3? _rightAnchor;
    private CollisionObject3D? _leftCollider;
    private CollisionObject3D? _rightCollider;
    private float _leftBlend;
    private float _rightBlend;
    private bool _warnedConflictingAnchors;
    private readonly Vector3[] _blockedOutwardNormals = new Vector3[6];
    private int _blockedOutwardNormalCount;

    public int ActiveHandsCount => (_leftAnchor.HasValue ? 1 : 0) + (_rightAnchor.HasValue ? 1 : 0);
    public bool ClimbingActive => ActiveHandsCount > 0;
    public float MaximumBodyDistance => Mathf.Max(0.01f, _config?.MaximumBodyDistanceFromAnchor ?? 1.75f);
    public float HardBreakReach => MaximumBodyDistance + Mathf.Max(0f, _config?.HardBreakReachMargin ?? 0.10f);
    public ClimbingConfig Config => _config ?? throw new System.InvalidOperationException("Climbing body controller is not initialized.");
    public float EffectiveGravityScale { get; private set; } = 1f;
    public Vector3 RawVelocity { get; private set; }
    public Vector3 ConstrainedVelocity { get; private set; }
    public Vector3 ConstraintCorrection { get; private set; }
    public Vector3 HardProjectionCorrection { get; private set; }
    public Vector3 BiasCorrection { get; private set; }
    public Vector3 LeftShoulder { get; private set; }
    public Vector3 RightShoulder { get; private set; }
    public float LeftDistance { get; private set; }
    public float RightDistance { get; private set; }
    public float LeftViolation { get; private set; }
    public float RightViolation { get; private set; }
    public float LeftBlend => _leftBlend;
    public float RightBlend => _rightBlend;
    public float LeftBiasSpeed { get; private set; }
    public float RightBiasSpeed { get; private set; }
    public bool LeftCollisionClamped { get; private set; }
    public bool RightCollisionClamped { get; private set; }
    public Vector3? LeftAnchor => _leftAnchor;
    public Vector3? RightAnchor => _rightAnchor;
    public ulong LeftAnchorColliderId => _leftCollider?.GetInstanceId() ?? 0;
    public ulong RightAnchorColliderId => _rightCollider?.GetInstanceId() ?? 0;
    public AnchorSyncState LeftAnchorSyncState { get; private set; }
    public AnchorSyncState RightAnchorSyncState { get; private set; }
    public int BlockedOutwardNormalCount => _blockedOutwardNormalCount;

    public Vector3 GetBlockedOutwardNormal(int index) =>
        index >= 0 && index < _blockedOutwardNormalCount ? _blockedOutwardNormals[index] : Vector3.Zero;

    public void Initialize(CharacterBody3D body, ClimbingConfig config)
    {
        _body = body;
        _config = config;
        ForceReset();
    }

    public void SetAnchor(HandSide side, Vector3? anchor, CollisionObject3D? collider = null)
    {
        if (anchor.HasValue && !anchor.Value.IsFinite()) anchor = null;
        if (side == HandSide.Left)
        {
            bool wasSet = _leftAnchor.HasValue;
            Vector3 prevPoint = _leftAnchor ?? Vector3.Zero;

            if (!anchor.HasValue)
            {
                _leftAnchor = null;
                _leftCollider = null;
                _leftBlend = 0f;
                LeftAnchorSyncState = AnchorSyncState.Released;
                return;
            }

            ulong prevId = _leftCollider is not null && GodotObject.IsInstanceValid(_leftCollider) ? _leftCollider.GetInstanceId() : 0;

            ulong newId = collider?.GetInstanceId() ?? 0;
            float distDelta = prevPoint.DistanceTo(anchor.Value);
            bool idChanged = (newId != 0UL && prevId != 0UL && newId != prevId) || (prevId == 0UL && newId != 0UL);
            bool pointChanged = distDelta > 0.01f;

            if (!wasSet)
            {
                _leftAnchor = anchor;
                _leftCollider = collider;
                _leftBlend = 0f;
                LeftAnchorSyncState = AnchorSyncState.Acquired;
            }
            else if (idChanged || pointChanged)
            {
                _leftAnchor = anchor;
                _leftCollider = collider;
                _leftBlend = Mathf.Min(_leftBlend + 0.25f, 1f);
                LeftAnchorSyncState = AnchorSyncState.Changed;
            }
            else
            {
                LeftAnchorSyncState = AnchorSyncState.Unchanged;
            }
        }
        else
        {
            bool wasSet = _rightAnchor.HasValue;
            Vector3 prevPoint = _rightAnchor ?? Vector3.Zero;

            if (!anchor.HasValue)
            {
                _rightAnchor = null;
                _rightCollider = null;
                _rightBlend = 0f;
                RightAnchorSyncState = AnchorSyncState.Released;
                return;
            }

            ulong prevId = _rightCollider is not null && GodotObject.IsInstanceValid(_rightCollider) ? _rightCollider.GetInstanceId() : 0;

            ulong newId = collider?.GetInstanceId() ?? 0;
            float distDelta = prevPoint.DistanceTo(anchor.Value);
            bool idChanged = (newId != 0UL && prevId != 0UL && newId != prevId) || (prevId == 0UL && newId != 0UL);
            bool pointChanged = distDelta > 0.01f;

            if (!wasSet)
            {
                _rightAnchor = anchor;
                _rightCollider = collider;
                _rightBlend = 0f;
                RightAnchorSyncState = AnchorSyncState.Acquired;
            }
            else if (idChanged || pointChanged)
            {
                _rightAnchor = anchor;
                _rightCollider = collider;
                _rightBlend = Mathf.Min(_rightBlend + 0.25f, 1f);
                RightAnchorSyncState = AnchorSyncState.Changed;
            }
            else
            {
                RightAnchorSyncState = AnchorSyncState.Unchanged;
            }
        }
    }

    public float GravityScale => ActiveHandsCount switch
    {
        1 => Mathf.Max(0f, _config?.OneHandGravityScale ?? 1f),
        2 => Mathf.Max(0f, _config?.TwoHandGravityScale ?? 1f),
        _ => 1f
    };

    public Vector3 GetShoulder(HandSide side)
    {
        if (_body is null || _config is null) return Vector3.Zero;
        Vector3 local = new(side == HandSide.Left ? -_config.ShoulderHalfWidth : _config.ShoulderHalfWidth,
            _config.ShoulderHeight, 0f);
        // Use body position only (no rotation) for constraint origin to make it camera-invariant.
        // Shoulder offset is defined in body-local space; we keep it stable relative to body translation,
        // not relative to body yaw (which follows camera look).
        Vector3 shoulder = _body.GlobalPosition + local;
        return shoulder.IsFinite() ? shoulder : _body.GlobalPosition;
    }

    public bool IsAnchorReachable(HandSide side, Vector3 anchor)
    {
        if (_body is null || _config is null || !anchor.IsFinite()) return false;
        float distance = GetShoulder(side).DistanceTo(anchor);
        return float.IsFinite(distance) && distance <= MaximumBodyDistance + Mathf.Max(0f, _config.ConstraintSlop);
    }

    public Vector3 ConstrainVelocity(Vector3 rawVelocity, double delta)
    {
        RawVelocity = rawVelocity.IsFinite() ? rawVelocity : Vector3.Zero;
        EffectiveGravityScale = GravityScale;
        float dt = float.IsFinite((float)delta) && delta > 0.000001 ? (float)delta : 1f / 60f;
        if (_body is null || _config is null || ActiveHandsCount == 0)
        {
            ConstraintCorrection = Vector3.Zero;
            ConstrainedVelocity = RawVelocity;
            ClearDiagnostics();
            return ConstrainedVelocity;
        }

        LeftBiasSpeed = RightBiasSpeed = 0f;
        LeftCollisionClamped = RightCollisionClamped = false;
        HardProjectionCorrection = BiasCorrection = Vector3.Zero;
        _blockedOutwardNormalCount = 0;
        if (_leftAnchor.HasValue) AdvanceBlend(HandSide.Left, dt);
        if (_rightAnchor.HasValue) AdvanceBlend(HandSide.Right, dt);
        Vector3 velocity = RawVelocity;
        int iterations = ActiveHandsCount == 2 ? 3 : 1;
        for (int iteration = 0; iteration < iterations; iteration++)
        {
            if (_leftAnchor.HasValue) velocity = ApplyConstraint(velocity, HandSide.Left, _leftAnchor.Value, dt);
            if (_rightAnchor.HasValue) velocity = ApplyConstraint(velocity, HandSide.Right, _rightAnchor.Value, dt);
        }

        if (_leftAnchor.HasValue && _rightAnchor.HasValue)
        {
            float anchorDistance = _leftAnchor.Value.DistanceTo(_rightAnchor.Value);
            if (anchorDistance > MaximumBodyDistance * 2f && !_warnedConflictingAnchors)
            {
                _warnedConflictingAnchors = true;
                GD.Print("ClimbingBodyController: conflicting anchors; using bounded iterative compromise.");
            }
            else if (anchorDistance <= MaximumBodyDistance * 2f)
            {
                _warnedConflictingAnchors = false;
            }
        }

        ConstrainedVelocity = velocity.IsFinite() ? velocity : RawVelocity;
        ConstraintCorrection = (ConstrainedVelocity - RawVelocity).IsFinite()
            ? ConstrainedVelocity - RawVelocity
            : Vector3.Zero;
        UpdateDiagnostics();
        return ConstrainedVelocity;
    }

    public void ForceReset()
    {
        _leftAnchor = _rightAnchor = null;
        _leftCollider = _rightCollider = null;
        _leftBlend = _rightBlend = 0f;
        _warnedConflictingAnchors = false;
        _blockedOutwardNormalCount = 0;
        LeftAnchorSyncState = RightAnchorSyncState = AnchorSyncState.None;
        EffectiveGravityScale = 1f;
        RawVelocity = ConstrainedVelocity = ConstraintCorrection = Vector3.Zero;
        ClearDiagnostics();
    }

    private Vector3 ApplyConstraint(Vector3 velocity, HandSide side, Vector3 anchor, float dt)
    {
        if (_body is null || _config is null || !anchor.IsFinite() || !velocity.IsFinite()) return velocity;
        float blend = side == HandSide.Left ? _leftBlend : _rightBlend;
        Vector3 shoulder = GetShoulder(side);
        Vector3 predicted = shoulder + velocity * dt;
        Vector3 radial = predicted - anchor;
        float distance = radial.Length();
        if (!float.IsFinite(distance) || distance <= 0.0001f) return velocity;
        float allowedDistance = MaximumBodyDistance + Mathf.Max(0f, _config.ConstraintSlop);
        if (distance <= allowedDistance) return velocity;

        Vector3 normal = radial / distance;
        float outwardSpeed = velocity.Dot(normal);
        Vector3 corrected = velocity;
        if (float.IsFinite(outwardSpeed) && outwardSpeed > 0f)
        {
            Vector3 projection = -normal * outwardSpeed;
            corrected += projection;
            HardProjectionCorrection += projection;
            RecordBlockedOutwardNormal(normal);
        }

        float error = Mathf.Max(0f, distance - allowedDistance);
        float bias = Mathf.Min((error / dt) * Mathf.Max(0f, _config.ConstraintBeta),
            Mathf.Max(0f, _config.MaxConstraintBiasSpeed));
        bias *= blend;
        Vector3 biasCorrection = -normal * bias;
        bool clamped = false;
        if (biasCorrection.IsFinite() && biasCorrection.LengthSquared() > 0.000001f)
        {
            Vector3 safeCorrection = biasCorrection;
            corrected += safeCorrection;
            BiasCorrection += safeCorrection;
            bias = safeCorrection.Length();
        }
        if (side == HandSide.Left)
        {
            LeftBiasSpeed = bias;
            LeftCollisionClamped |= clamped;
        }
        else
        {
            RightBiasSpeed = bias;
            RightCollisionClamped |= clamped;
        }
        return corrected.IsFinite() ? corrected : velocity;
    }

    private float AdvanceBlend(HandSide side, float dt)
    {
        float duration = Mathf.Max(0.0001f, _config?.ConstraintActivationBlendTime ?? 0.1f);
        float value = side == HandSide.Left ? _leftBlend : _rightBlend;
        value = Mathf.Clamp(value + dt / duration, 0f, 1f);
        if (side == HandSide.Left) _leftBlend = value;
        else _rightBlend = value;
        return value;
    }

    private void RecordBlockedOutwardNormal(Vector3 normal)
    {
        for (int i = 0; i < _blockedOutwardNormalCount; i++)
        {
            if (_blockedOutwardNormals[i].Dot(normal) > 0.999f) return;
        }
        if (_blockedOutwardNormalCount < _blockedOutwardNormals.Length)
            _blockedOutwardNormals[_blockedOutwardNormalCount++] = normal;
    }

    private void UpdateDiagnostics()
    {
        if (_body is null || _config is null) return;
        LeftShoulder = GetShoulder(HandSide.Left);
        RightShoulder = GetShoulder(HandSide.Right);
        LeftDistance = _leftAnchor.HasValue ? LeftShoulder.DistanceTo(_leftAnchor.Value) : 0f;
        RightDistance = _rightAnchor.HasValue ? RightShoulder.DistanceTo(_rightAnchor.Value) : 0f;
        float allowed = MaximumBodyDistance + Mathf.Max(0f, _config.ConstraintSlop);
        LeftViolation = _leftAnchor.HasValue ? Mathf.Max(0f, LeftDistance - allowed) : 0f;
        RightViolation = _rightAnchor.HasValue ? Mathf.Max(0f, RightDistance - allowed) : 0f;
    }

    private void ClearDiagnostics()
    {
        LeftShoulder = RightShoulder = Vector3.Zero;
        LeftDistance = RightDistance = LeftViolation = RightViolation = 0f;
        LeftBiasSpeed = RightBiasSpeed = 0f;
        LeftCollisionClamped = RightCollisionClamped = false;
        HardProjectionCorrection = BiasCorrection = Vector3.Zero;
        _blockedOutwardNormalCount = 0;
    }
}

internal static class ClimbingBodyVectorExtensions
{
    public static bool IsFinite(this Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
