using Godot;

namespace Ascend.Player;

public sealed class LedgeTopOutDetector
{
    private const uint WorldMask = 1;
    private readonly CharacterBody3D _body;
    private readonly ClimbingConfig _config;
    private readonly CapsuleShape3D _capsule;

    public LedgeTopOutDetector(CharacterBody3D body, ClimbingConfig config)
    {
        _body = body;
        _config = config;
        _capsule = new CapsuleShape3D
        {
            Radius = Mathf.Max(0.05f, config.LedgeCapsuleRadius),
            Height = Mathf.Max(config.LedgeCapsuleRadius * 2f, config.LedgeCapsuleHeight)
        };
    }

    public LedgeCandidate Detect(PlayerClimbing climbing)
    {
        HandGrabController? hand = SelectAttachedHand(climbing);
        if (hand is null) return LedgeCandidate.Invalid(LedgeRejectionReason.NoWall);
        return DetectFromAnchor(hand.AnchorPoint, hand.AnchorNormal, hand.ColliderInstanceId);
    }

    public LedgeCandidate DetectFromAnchor(Vector3 wallPoint, Vector3 wallNormal, ulong colliderId)
    {
        if (!wallPoint.IsFinite() || !wallNormal.IsFinite() || wallNormal.LengthSquared() < 0.0001f || colliderId == 0)
            return LedgeCandidate.Invalid(LedgeRejectionReason.NoWall, wallPoint, wallNormal);
        GodotObject? wallObject = GodotObject.InstanceFromId(colliderId);
        if (wallObject is not StaticBody3D wall || !wall.IsInsideTree())
            return LedgeCandidate.Invalid(LedgeRejectionReason.NoWall, wallPoint, wallNormal, colliderId: colliderId);
        if (_config.RequireClimbableGroup && !wall.IsInGroup("climbable"))
            return LedgeCandidate.Invalid(LedgeRejectionReason.NotClimbable, wallPoint, wallNormal, colliderId: colliderId);

        wallNormal = wallNormal.Normalized();
        Vector3 horizontalNormal = new(wallNormal.X, 0f, wallNormal.Z);
        if (Mathf.Abs(wallNormal.Y) > 0.35f || horizontalNormal.LengthSquared() < 0.0001f)
            return LedgeCandidate.Invalid(LedgeRejectionReason.NoWall, wallPoint, wallNormal, colliderId: colliderId);
        horizontalNormal = horizontalNormal.Normalized();
        Vector3 intoLedge = -horizontalNormal;
        Vector3 bodyFromWall = _body.GlobalPosition - wallPoint;
        bodyFromWall.Y = 0f;
        if (bodyFromWall.Dot(horizontalNormal) <= 0.05f)
            return LedgeCandidate.Invalid(LedgeRejectionReason.NoWall, wallPoint, wallNormal, colliderId: colliderId);
        float horizontalReach = new Vector2(wallPoint.X - _body.GlobalPosition.X, wallPoint.Z - _body.GlobalPosition.Z).Length();
        if (!float.IsFinite(horizontalReach) || horizontalReach > _config.MaximumBodyDistanceFromAnchor + _config.HardBreakReachMargin)
            return LedgeCandidate.Invalid(LedgeRejectionReason.OutOfReach, wallPoint, wallNormal, colliderId: colliderId);

        Vector3 edgeProbe = wallPoint + intoLedge * 0.08f + Vector3.Up * Mathf.Max(0.1f, _config.LedgeProbeUp);
        if (!RayDown(edgeProbe, _config.LedgeProbeUp + 0.5f, out Vector3 topPoint, out Vector3 topNormal, out CollisionObject3D? topCollider))
            return LedgeCandidate.Invalid(LedgeRejectionReason.NoTopSurface, wallPoint, wallNormal, colliderId: colliderId);
        if (topNormal.Y < _config.LedgeMinimumTopNormalY)
            return LedgeCandidate.Invalid(LedgeRejectionReason.TopTooSteep, wallPoint, wallNormal, topPoint, topNormal, colliderId: colliderId);

        float height = topPoint.Y - _body.GlobalPosition.Y;
        if (!float.IsFinite(height) || height > _config.LedgeMaximumHeight)
            return LedgeCandidate.Invalid(LedgeRejectionReason.TooHigh, wallPoint, wallNormal, topPoint, topNormal, height, colliderId);
        if (height < _config.LedgeMinimumHeight)
            return LedgeCandidate.Invalid(LedgeRejectionReason.TooLow, wallPoint, wallNormal, topPoint, topNormal, height, colliderId);

        Vector3 landingProbe = new Vector3(topPoint.X, topPoint.Y + Mathf.Max(0.7f, _config.LedgeProbeDepth), topPoint.Z)
            + intoLedge * Mathf.Max(0.1f, _config.LedgeLandingInset);
        if (!RayDown(landingProbe, Mathf.Max(1.2f, _config.LedgeProbeDepth + 0.8f), out Vector3 landingPoint, out Vector3 landingNormal, out CollisionObject3D? landingCollider) ||
            landingCollider is not StaticBody3D)
            return LedgeCandidate.Invalid(LedgeRejectionReason.NoLandingSurface, wallPoint, wallNormal, topPoint, topNormal, height, colliderId);
        TopOutLandingContract landing = TopOutLandingResolver.Resolve(landingCollider);
        if (!landing.IsValid)
            return LedgeCandidate.Invalid(LedgeRejectionReason.NoLandingSurface, wallPoint, wallNormal, topPoint, topNormal, height, colliderId);
        // A typed landing may be a deliberately raised cap (FinishPlatform is
        // 0.38m above the backing-wall top); keep the delta bounded.
        if (Mathf.Abs(landingPoint.Y - topPoint.Y) > 0.55f)
            return LedgeCandidate.Invalid(LedgeRejectionReason.NoLandingSurface, wallPoint, wallNormal, topPoint, topNormal, height, colliderId);
        if (landingNormal.Y < _config.LedgeMinimumTopNormalY)
            return LedgeCandidate.Invalid(LedgeRejectionReason.TopTooSteep, wallPoint, wallNormal, landingPoint, landingNormal, height, colliderId);

        Vector3 target = landingPoint + Vector3.Up * Mathf.Max(0.01f, _config.LedgeLandingClearance);
        float transitionTopY = Mathf.Max(topPoint.Y, landingPoint.Y);
        Vector3 transitionTop = new(topPoint.X, transitionTopY, topPoint.Z);
        Vector3 rise = new(_body.GlobalPosition.X, transitionTopY + Mathf.Max(0.02f, _config.TopOutRiseClearance), _body.GlobalPosition.Z);
        Vector3 over = new(target.X, rise.Y, target.Z);
        if (!HasCapsuleClearance(target) || !HasCapsuleClearance(rise) || !HasCapsuleClearance(over) ||
            !HasCapsuleClearance(rise.Lerp(over, 0.5f)))
            return LedgeCandidate.Invalid(LedgeRejectionReason.BlockedClearance, wallPoint, wallNormal, topPoint, topNormal, height, colliderId);

        return LedgeCandidate.Valid(wallPoint, wallNormal, transitionTop, topNormal, target, colliderId, height,
            landing.ContractId, landing.ProviderIdentity);
    }

    private bool RayDown(Vector3 origin, float distance, out Vector3 point, out Vector3 normal, out CollisionObject3D? collider)
    {
        point = normal = Vector3.Zero;
        collider = null;
        var query = PhysicsRayQueryParameters3D.Create(origin, origin + Vector3.Down * Mathf.Max(0.1f, distance), WorldMask,
            new Godot.Collections.Array<Rid> { _body.GetRid() });
        query.CollideWithBodies = true;
        query.CollideWithAreas = false;
        Godot.Collections.Dictionary hit = _body.GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (!hit.TryGetValue("collider", out Variant colliderValue) || colliderValue.AsGodotObject() is not CollisionObject3D hitCollider ||
            !hit.TryGetValue("position", out Variant pointValue) || !hit.TryGetValue("normal", out Variant normalValue)) return false;
        point = pointValue.AsVector3();
        normal = normalValue.AsVector3();
        collider = hitCollider;
        return point.IsFinite() && normal.IsFinite() && normal.LengthSquared() > 0.0001f;
    }

    private bool HasCapsuleClearance(Vector3 bodyPosition)
    {
        var query = new PhysicsShapeQueryParameters3D
        {
            Shape = _capsule,
            Transform = new Transform3D(Basis.Identity, bodyPosition + Vector3.Up * (_capsule.Height * 0.5f)),
            CollisionMask = WorldMask,
            CollideWithBodies = true,
            CollideWithAreas = false,
            Margin = 0.01f,
            Exclude = new Godot.Collections.Array<Rid> { _body.GetRid() }
        };
        return _body.GetWorld3D().DirectSpaceState.IntersectShape(query, 1).Count == 0;
    }

    private static HandGrabController? SelectAttachedHand(PlayerClimbing climbing)
    {
        bool left = climbing.LeftHand.IsAttached;
        bool right = climbing.RightHand.IsAttached;
        if (left && right) return climbing.LeftHand.AnchorPoint.Y >= climbing.RightHand.AnchorPoint.Y ? climbing.LeftHand : climbing.RightHand;
        if (left) return climbing.LeftHand;
        return right ? climbing.RightHand : null;
    }
}
