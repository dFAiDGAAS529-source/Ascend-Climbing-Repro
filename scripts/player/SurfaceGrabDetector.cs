using Godot;
using System;
using System.Collections.Generic;

namespace Ascend.Player;

public sealed class SurfaceGrabDetector
{
    private const uint WorldMask = 1;
    private const float Epsilon = 0.000001f;
    private readonly CharacterBody3D _body;
    private readonly Camera3D _camera;
    private readonly ClimbingConfig _config;
    private readonly SphereShape3D _grabShape = new();
    private readonly SphereShape3D _localShape = new();
    private readonly CandidateMemory _leftMemory = new();
    private readonly CandidateMemory _rightMemory = new();
    private readonly CandidateWorkspace _leftWorkspace = new();
    private readonly CandidateWorkspace _rightWorkspace = new();

    public int QueryCount { get; private set; }
    public int QueriesThisTick { get; private set; }
    public float QueriesPerSecond { get; private set; }
    private float _queryWindowSeconds;
    private int _queryWindowCount;
    public Vector3 LeftSearchOrigin { get; private set; }
    public Vector3 RightSearchOrigin { get; private set; }
    public Vector3 LeftShapeCastEnd { get; private set; }
    public Vector3 RightShapeCastEnd { get; private set; }
    public float LeftForgivenessRemaining => _leftMemory.Remaining;
    public float RightForgivenessRemaining => _rightMemory.Remaining;
    public GrabAcquisitionDiagnostics LeftDiagnostics => _leftWorkspace.Diagnostics;
    public GrabAcquisitionDiagnostics RightDiagnostics => _rightWorkspace.Diagnostics;
    public IReadOnlyList<HandGrabCandidate> LeftValidatedCandidates => _leftWorkspace.Validated;
    public IReadOnlyList<HandGrabCandidate> RightValidatedCandidates => _rightWorkspace.Validated;
    public ClimbingConfig Config => _config;

    public SurfaceGrabDetector(CharacterBody3D body, Camera3D camera, ClimbingConfig config)
    {
        _body = body;
        _camera = camera;
        _config = config;
    }

    public void BeginTick(double delta)
    {
        QueriesThisTick = 0;
        _leftWorkspace.Diagnostics.Reset();
        _rightWorkspace.Diagnostics.Reset();
        float dt = float.IsFinite((float)delta) && delta >= 0.0 ? (float)delta : 1f / 60f;
        _queryWindowSeconds += dt;
        if (_queryWindowSeconds < 1f) return;
        QueriesPerSecond = _queryWindowCount / _queryWindowSeconds;
        _queryWindowSeconds = 0f;
        _queryWindowCount = 0;
    }

    public HandGrabCandidate Search(HandSide side, double delta = 1.0 / 60.0,
        Func<HandSide, HandGrabCandidate, HandGrabCandidate>? finalValidator = null, bool beginTick = true,
        bool boundedTransfer = false)
    {
        if (beginTick) BeginTick(delta);
        float dt = float.IsFinite((float)delta) && delta >= 0.0 ? (float)delta : 1f / 60f;
        CandidateWorkspace workspace = side == HandSide.Left ? _leftWorkspace : _rightWorkspace;
        CandidateMemory memory = side == HandSide.Left ? _leftMemory : _rightMemory;
        workspace.Reset();
        int queryStart = QueryCount;

        Vector3 searchOrigin = GetHandSearchOrigin(side);
        Vector3 aimOrigin = _camera.GlobalPosition;
        Vector3 forward = NormalizeOr(-_camera.GlobalBasis.Z, Vector3.Forward);
        float castDistance = Mathf.Max(0.01f, _config.GrabSearchDistance);
        Vector3 castEnd = searchOrigin + forward * castDistance;
        if (side == HandSide.Left)
        {
            LeftSearchOrigin = searchOrigin;
            LeftShapeCastEnd = castEnd;
        }
        else
        {
            RightSearchOrigin = searchOrigin;
            RightShapeCastEnd = castEnd;
        }

        if (TryPrecisionRay(aimOrigin, forward, castDistance, out RawCandidate direct))
            AddGenerated(workspace, direct);
        if (TryForgivingShapeCast(searchOrigin, forward, castDistance, out RawCandidate shape))
            AddGenerated(workspace, shape);

        // An attached hand uses the same ray/shape validation contract but not
        // the unbounded-looking local cascade.  Transfer cadence is owned by
        // PlayerClimbing; this method performs only one bounded attempt.
        if (!boundedTransfer)
        {
            int primaryCount = workspace.Generated.Count;
            for (int i = 0; i < primaryCount; i++)
            {
                RawCandidate seed = workspace.Generated[i];
                if (seed.Collider is not null && IsFinite(seed.Point) && IsFinite(seed.Normal)
                    && seed.Normal.LengthSquared() >= 0.0001f)
                    CollectLocalCandidates(seed, workspace);
            }
        }
        CollectBoundedCornerCandidates(searchOrigin, workspace);

        memory.Remaining = Mathf.Max(0f, memory.Remaining - dt);
        if (memory.Remaining > 0f && memory.Candidate.IsValid)
        {
            RawCandidate cached = RawCandidate.FromCandidate(memory.Candidate, GrabQuerySource.ForgivenessCache);
            AddGenerated(workspace, cached);
        }

        Deduplicate(workspace, aimOrigin, forward, searchOrigin);
        workspace.Diagnostics.DeduplicatedCount = workspace.Deduplicated.Count;

        HandGrabCandidate bestRejected = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
        HandGrabCandidate cachedRejection = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
        bool cachedRejected = false;
        int validationIndex=0;
        foreach (RawCandidate raw in workspace.Deduplicated)
        {
            validationIndex++;
            HandGrabCandidate candidate = Validate(side, raw, searchOrigin, aimOrigin, forward);
            if (candidate.IsValid && finalValidator is not null)
                candidate = finalValidator(side, candidate);
            if (candidate.IsValid)
            {
                workspace.Validated.Add(candidate);
            }
            else
            {
                workspace.Diagnostics.RecordRejection(candidate.Rejection);
                if (raw.Source == GrabQuerySource.ForgivenessCache)
                {
                    cachedRejected = true;
                    cachedRejection = candidate;
                }
                if (ShouldPreferRejected(candidate, bestRejected)) bestRejected = candidate;
            }
        }

        workspace.Diagnostics.ValidatedCount = workspace.Validated.Count;
        HandGrabCandidate best = SelectBest(workspace.Validated, _config.DirectRayTieBreakScoreTolerance);
        if (best.IsValid)
        {
            workspace.Diagnostics.Outcome = GrabAcquisitionOutcome.Selected;
            workspace.Diagnostics.Winner = best;
            workspace.Diagnostics.ForgivenessUsed = best.QuerySource == GrabQuerySource.ForgivenessCache;
            if (best.QuerySource != GrabQuerySource.ForgivenessCache)
            {
                memory.Candidate = best;
                memory.Remaining = Mathf.Max(0f, _config.GrabForgivenessTime);
            }
        }
        else
        {
            workspace.Diagnostics.Outcome = workspace.Diagnostics.GeneratedTotal == 0
                ? GrabAcquisitionOutcome.NoPhysicalHits
                : GrabAcquisitionOutcome.AllRejected;
            if (cachedRejected || memory.Remaining <= 0f) memory.Clear();
        }

        workspace.Diagnostics.QueryDelta = QueryCount - queryStart;
        return best.IsValid ? best : cachedRejection.Rejection != SurfaceGrabRejectionReason.NoHit
            ? cachedRejection
            : bestRejected;
    }

    public void ClearMemory(HandSide side)
    {
        if (side == HandSide.Left) _leftMemory.Clear();
        else _rightMemory.Clear();
    }

    public void Reset()
    {
        _leftMemory.Clear();
        _rightMemory.Clear();
        _leftWorkspace.Reset();
        _rightWorkspace.Reset();
    }

    internal static float ScoreCandidate(Vector3 aimOrigin, Vector3 forward, Vector3 point, Vector3 normal,
        float distance, float maximumDistance, GrabQuerySource source, float handBias = 0f)
    {
        _ = source; // Provenance is deliberately not a geometric score bonus.
        Vector3 safeForward = NormalizeOr(forward, Vector3.Forward);
        Vector3 safeNormal = NormalizeOr(normal, -safeForward);
        Vector3 aimDirection = IsFinite(point) && IsFinite(aimOrigin)
            ? NormalizeOr(point - aimOrigin, safeForward)
            : safeForward;
        float safeMaximumDistance = float.IsFinite(maximumDistance) && maximumDistance > 0f ? maximumDistance : 0.001f;
        float safeDistance = float.IsFinite(distance) ? Mathf.Max(0f, distance) : safeMaximumDistance;
        float alignment = Mathf.Clamp(aimDirection.Dot(safeForward), 0f, 1f);
        float distanceScore = 1f - Mathf.Clamp(safeDistance / safeMaximumDistance, 0f, 1f);
        float surfaceScore = Mathf.Clamp((-safeForward).Dot(safeNormal), 0f, 1f);
        float safeBias = float.IsFinite(handBias) ? Mathf.Clamp(handBias, -1f, 1f) : 0f;
        return alignment * 2f + distanceScore * 0.75f + surfaceScore * 0.5f + safeBias;
    }

    private bool TryPrecisionRay(Vector3 aimOrigin, Vector3 forward, float castDistance, out RawCandidate candidate)
    {
        var query = PhysicsRayQueryParameters3D.Create(aimOrigin, aimOrigin + forward * castDistance,
            WorldMask, BodyExclude());
        query.CollideWithBodies = true;
        query.CollideWithAreas = false;
        CountQuery();
        Godot.Collections.Dictionary hit = _body.GetWorld3D().DirectSpaceState.IntersectRay(query);
        return TryCandidateFromHit(hit, GrabQuerySource.DirectRay, out candidate);
    }

    private bool TryForgivingShapeCast(Vector3 searchOrigin, Vector3 forward, float castDistance,
        out RawCandidate candidate)
    {
        candidate = default;
        _grabShape.Radius = Mathf.Max(0.01f, _config.GrabShapeRadius);
        Vector3 motion = forward * castDistance;
        var query = CreateShapeQuery(_grabShape, searchOrigin, BodyExclude());
        query.Motion = motion;
        CountQuery();
        float[] fractions = _body.GetWorld3D().DirectSpaceState.CastMotion(query);
        if (fractions.Length < 2 || !float.IsFinite(fractions[1]) || fractions[1] >= 1f) return false;

        float contactAdvance = Mathf.Min(1f, fractions[1] + 0.006f / Mathf.Max(castDistance, 0.01f));
        query.Transform = new Transform3D(Basis.Identity, searchOrigin + motion * contactAdvance);
        query.Motion = Vector3.Zero;
        query.Margin = 0.003f;
        CountQuery();
        Godot.Collections.Dictionary rest = _body.GetWorld3D().DirectSpaceState.GetRestInfo(query);
        return TryCandidateFromRest(rest, GrabQuerySource.ShapeCast, null, out candidate);
    }

    private void CollectLocalCandidates(RawCandidate seed, CandidateWorkspace workspace)
    {
        float radius = Mathf.Max(0.01f, _config.GrabLocalSearchRadius);
        _localShape.Radius = radius;
        Vector3 center = seed.Point + seed.Normal.Normalized() * radius * 0.35f;
        var query = CreateShapeQuery(_localShape, center, BodyExclude());
        CountQuery();
        var overlaps = _body.GetWorld3D().DirectSpaceState.IntersectShape(query, 8);
        for (int i = 0; i < overlaps.Count; i++)
        {
            Godot.Collections.Dictionary overlap = overlaps[i];
            if (!overlap.TryGetValue("collider", out Variant colliderValue)
                || colliderValue.AsGodotObject() is not CollisionObject3D collider)
                continue;

            var exclude = BodyExclude();
            for (int j = 0; j < overlaps.Count; j++)
            {
                if (i == j || !overlaps[j].TryGetValue("rid", out Variant ridValue)) continue;
                exclude.Add(ridValue.AsRid());
            }
            var restQuery = CreateShapeQuery(_localShape, center, exclude);
            restQuery.Margin = 0.003f;
            CountQuery();
            Godot.Collections.Dictionary rest = _body.GetWorld3D().DirectSpaceState.GetRestInfo(restQuery);
            if (TryCandidateFromRest(rest, GrabQuerySource.LocalSearch, collider, out RawCandidate local))
                AddGenerated(workspace, local);
        }
    }

    // Bounded neighbourhood acquisition supplements ray/shape seeds near an
    // edge. Every candidate still passes the ordinary climbable, reach, angle,
    // LOS and body-clearance gates; no route or node identity is consulted.
    private void CollectBoundedCornerCandidates(Vector3 searchOrigin, CandidateWorkspace workspace)
    {
        float acquisitionReach = Mathf.Max(0.01f,
            _config.HandReachDistance + _config.CandidateHysteresis);
        float radius = acquisitionReach;
        _localShape.Radius = radius;
        var query = CreateShapeQuery(_localShape, searchOrigin, BodyExclude());
        CountQuery();
        // Keep the broad phase bounded while allowing a semantic backing
        // collider plus its nearby linked holds to coexist in the result set.
        // The previous cap could fill with unrelated route geometry and hide
        // the next authored hold before final reach/LOS validation.
        var overlaps = _body.GetWorld3D().DirectSpaceState.IntersectShape(query, 32);
        int overlapIndex = 0;
        foreach (Godot.Collections.Dictionary overlap in overlaps)
        {
            overlapIndex++;
            if (!overlap.TryGetValue("collider", out Variant value)
                || value.AsGodotObject() is not StaticBody3D collider
                || !collider.IsInGroup("climbable")) continue;
            IClimbingSupportProvider[] providers = ClimbingSupportResolver.GetProviders(collider);
            int providerIndex = 0;
            foreach (IClimbingSupportProvider provider in providers)
            {
                providerIndex++;
                ClimbingSupportPlane support = ClimbingSupportResolver.Resolve(collider, provider.WorldPoint, provider.WorldNormal);
                Vector3 point = ClosestSemanticSurfacePoint(collider, support, searchOrigin);
                float pointDistance = searchOrigin.DistanceTo(point);
                // The bounded query is already capped by ordinary hand reach;
                // semantic patches use that same radius instead of an extra
                // marker-dependent shrink, so a neighboring face at the edge
                // of reach remains discoverable without precision aim.
                float patchRadius = radius;
                if (!support.IsValid || !IsFinite(point) || pointDistance > patchRadius + 0.001f) continue;
                AddGenerated(workspace, new RawCandidate(collider, point,
                    support.WorldNormal, GrabQuerySource.CornerSearch));
            }
        }
    }

    // Providers describe an infinite support plane, while the authored collider
    // bounds the usable patch.  Project the shoulder search point onto that
    // plane and clamp it to a box when one is available.  This lets a generic
    // wall patch participate in a bounded search without treating every body
    // as climbable or depending on a hold/node name.
    private static Vector3 ClosestSemanticSurfacePoint(StaticBody3D collider,
        ClimbingSupportPlane support, Vector3 searchOrigin)
    {
        if (!support.IsValid || !IsFinite(searchOrigin)) return Vector3.Inf;
        Vector3 normal = support.WorldNormal.Normalized();
        Vector3 point = searchOrigin - normal * (searchOrigin - support.WorldPoint).Dot(normal);
        // A reusable authored collider may carry more than one shape (for
        // example a continuous ceiling run).  Clamp the semantic point to the
        // nearest matching shape instead of assuming the first child bounds
        // the whole provider patch.
        Vector3 clamped = point;
        float bestDistance = float.PositiveInfinity;
        foreach (Node child in collider.GetChildren())
        {
            if (child is not CollisionShape3D shapeNode || shapeNode.Shape is not BoxShape3D box)
                continue;
            Vector3 local = shapeNode.ToLocal(point);
            Vector3 half = box.Size * 0.5f;
            local.X = Mathf.Clamp(local.X, -half.X, half.X);
            local.Y = Mathf.Clamp(local.Y, -half.Y, half.Y);
            local.Z = Mathf.Clamp(local.Z, -half.Z, half.Z);
            Vector3 candidate = shapeNode.ToGlobal(local);
            float distance = candidate.DistanceSquaredTo(searchOrigin);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                clamped = candidate;
            }
        }
        if (!float.IsFinite(bestDistance)) return point;
        // Keep a corner candidate a few centimetres inside the authored patch.
        // Exact box vertices are valid semantic edge points but a finite LOS ray
        // can pass just outside the convex hull; bias only along the provider's
        // tangent toward its authored point, never along the normal.
        Vector3 tangent = support.WorldPoint - clamped;
        tangent -= normal * tangent.Dot(normal);
        if (tangent.LengthSquared() > 0.000001f)
            clamped += tangent.Normalized() * Mathf.Min(0.05f, tangent.Length());
        return clamped;
    }

    private static bool TryCandidateFromHit(Godot.Collections.Dictionary hit, GrabQuerySource source,
        out RawCandidate candidate)
    {
        candidate = default;
        if (hit.Count == 0) return false;
        CollisionObject3D? collider = hit.TryGetValue("collider", out Variant colliderValue)
            ? colliderValue.AsGodotObject() as CollisionObject3D
            : null;
        Vector3 point = hit.TryGetValue("position", out Variant pointValue) ? pointValue.AsVector3() : Vector3.Inf;
        Vector3 normal = hit.TryGetValue("normal", out Variant normalValue) ? normalValue.AsVector3() : Vector3.Zero;
        candidate = new RawCandidate(collider, point, normal, source);
        return true;
    }

    private static bool TryCandidateFromRest(Godot.Collections.Dictionary rest, GrabQuerySource source,
        CollisionObject3D? expected, out RawCandidate candidate)
    {
        candidate = default;
        if (rest.Count == 0) return false;
        CollisionObject3D? collider = expected;
        if (collider is null && rest.TryGetValue("collider_id", out Variant idValue))
            collider = GodotObject.InstanceFromId((ulong)idValue.AsInt64()) as CollisionObject3D;
        Vector3 point = rest.TryGetValue("point", out Variant pointValue) ? pointValue.AsVector3() : Vector3.Inf;
        Vector3 normal = rest.TryGetValue("normal", out Variant normalValue) ? normalValue.AsVector3() : Vector3.Zero;
        candidate = new RawCandidate(collider, point, normal, source);
        return true;
    }

    private HandGrabCandidate Validate(HandSide side, RawCandidate raw, Vector3 searchOrigin,
        Vector3 aimOrigin, Vector3 forward)
    {
        CollisionObject3D? collider = raw.Collider;
        if (collider is null || !GodotObject.IsInstanceValid(collider) || !collider.IsInsideTree())
            return HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.InvalidPoint, raw.Point, raw.Normal,
                querySource: raw.Source);
        if (collider == _body)
            return HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.SelfCollider, raw.Point, raw.Normal,
                collider: collider, querySource: raw.Source);
        if (collider is not StaticBody3D)
            return HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.MovingSurfaceUnsupported, raw.Point, raw.Normal,
                collider: collider, querySource: raw.Source);
        if (!IsFinite(raw.Point))
            return HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.InvalidPoint, raw.Point, raw.Normal,
                collider: collider, querySource: raw.Source);

        float distance = searchOrigin.DistanceTo(raw.Point);
        if (!IsFinite(raw.Normal) || raw.Normal.LengthSquared() < 0.0001f)
            return HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.InvalidNormal, raw.Point, raw.Normal, distance,
                collider, raw.Source);
        Vector3 normal = raw.Normal.Normalized();
        float maximumDistance = Mathf.Max(0.01f, _config.HandReachDistance + _config.CandidateHysteresis);
        float cameraDistance = aimOrigin.DistanceTo(raw.Point);
        float aimAngle = CalculateAimAngle(aimOrigin, forward, raw.Point);
        float handBias = CalculateHandBias(side, searchOrigin, raw.Point);
        float score = ScoreCandidate(aimOrigin, forward, raw.Point, normal, distance, maximumDistance, raw.Source, handBias);

        if (_config.RequireClimbableGroup && !collider.IsInGroup("climbable"))
            return HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NotClimbable, raw.Point, normal, distance,
                collider, raw.Source, score, cameraDistance, aimAngle, handBias);
        if (!float.IsFinite(distance) || distance > maximumDistance)
            return HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.OutOfReach, raw.Point, normal, distance,
                collider, raw.Source, score, cameraDistance, aimAngle, handBias);
        // A bounded semantic neighbourhood candidate is intentionally not a
        // precision-aim interaction.  Its camera alignment remains in the
        // score, while reach, LOS and the climbing-side eligibility/clearance
        // checks remain mandatory. Ray, shape and local candidates retain the
        // regular view-angle gate.
        if (raw.Source != GrabQuerySource.CornerSearch && !IsAimAngleAllowed(aimAngle, _config.MaximumSearchAngle))
            return HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.OutsideSearchAngle, raw.Point, normal, distance,
                collider, raw.Source, score, cameraDistance, aimAngle, handBias);
        ClimbingSupportPlane targetSupport = ClimbingSupportResolver.Resolve(collider, raw.Point, normal);
        if (!targetSupport.IsValid)
            return HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NotClimbable, raw.Point, normal, distance,
                collider, raw.Source, score, cameraDistance, aimAngle, handBias);
        if (!HasLineOfSight(searchOrigin, raw.Point, collider, targetSupport.WorldPoint, targetSupport.WorldNormal))
            return HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.Occluded, raw.Point, normal, distance,
                collider, raw.Source, score, cameraDistance, aimAngle, handBias);

        return HandGrabCandidate.Valid(collider, raw.Point, normal, distance, raw.Source, score,
            cameraDistance, aimAngle, handBias);
    }

    private bool HasLineOfSight(Vector3 origin, Vector3 point, CollisionObject3D expected,
        Vector3 targetPlanePoint, Vector3 targetNormal)
    {
        Vector3 direction = origin.DirectionTo(point);
        var query = PhysicsRayQueryParameters3D.Create(origin, point + direction * 0.01f, WorldMask, BodyExclude());
        query.CollideWithBodies = true;
        query.CollideWithAreas = false;
        CountQuery();
        Godot.Collections.Dictionary hit = _body.GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (!hit.TryGetValue("collider", out Variant value) || value.AsGodotObject() != expected)
            return false;
        // The semantic provider identifies the intended face.  A ray from a
        // body at a convex rim can enter the same collider through a
        // neighboring face first; the first-hit test above still lets any
        // unrelated collider block acquisition.
        if (targetNormal.LengthSquared() > Epsilon
            && Mathf.Abs((point - targetPlanePoint).Dot(targetNormal.Normalized())) <= 0.08f)
            return true;
        // A ray may hit the same box on a different face before reaching the
        // intended patch.  Same-collider identity is therefore not sufficient:
        // the physical hit normal must agree with the target semantic patch.
        if (hit.TryGetValue("normal", out Variant normalValue))
        {
            Vector3 hitNormal = normalValue.AsVector3();
            if (hitNormal.LengthSquared() > Epsilon && targetNormal.LengthSquared() > Epsilon
                && hitNormal.Normalized().Dot(targetNormal.Normalized()) >= 0.82f)
                return true;
            if (targetNormal.LengthSquared() <= Epsilon
                || Mathf.Abs((point - targetPlanePoint).Dot(targetNormal.Normalized())) > 0.08f)
                return false;
            {
                // A convex slab can self-occlude a semantic patch at its
                // edge: ignore only that same collider, while preserving
                // foreign-collider LOS blocking.
                var unobstructed = PhysicsRayQueryParameters3D.Create(origin, point + direction * 0.01f,
                    WorldMask, BodyExclude());
                unobstructed.Exclude.Add(expected.GetRid());
                unobstructed.CollideWithBodies = true;
                unobstructed.CollideWithAreas = false;
                CountQuery();
                Godot.Collections.Dictionary otherHit = _body.GetWorld3D().DirectSpaceState.IntersectRay(unobstructed);
                return otherHit.Count == 0;
            }
        }
        return targetNormal.LengthSquared() > Epsilon
            && Mathf.Abs((point - targetPlanePoint).Dot(targetNormal.Normalized())) <= 0.08f;
    }

    private void Deduplicate(CandidateWorkspace workspace, Vector3 aimOrigin, Vector3 forward, Vector3 searchOrigin)
    {
        float tolerance = Mathf.Max(0.001f, _config.CandidateDeduplicationDistance);
        foreach (RawCandidate candidate in workspace.Generated)
        {
            int duplicateIndex = -1;
            for (int i = 0; i < workspace.Deduplicated.Count; i++)
            {
                RawCandidate current = workspace.Deduplicated[i];
                if (candidate.Collider is not null && candidate.Collider == current.Collider
                    && IsFinite(candidate.Point) && IsFinite(current.Point)
                    && candidate.Point.DistanceSquaredTo(current.Point) <= tolerance * tolerance
                    && (candidate.Normal.LengthSquared() < Epsilon || current.Normal.LengthSquared() < Epsilon
                        || candidate.Normal.Normalized().Dot(current.Normal.Normalized()) > 0.96f))
                {
                    duplicateIndex = i;
                    break;
                }
            }
            if (duplicateIndex < 0)
            {
                workspace.Deduplicated.Add(candidate);
                continue;
            }

            RawCandidate existing = workspace.Deduplicated[duplicateIndex];
            float existingDistance = searchOrigin.DistanceTo(existing.Point);
            float candidateDistance = searchOrigin.DistanceTo(candidate.Point);
            float maximumDistance = Mathf.Max(0.01f, _config.HandReachDistance + _config.CandidateHysteresis);
            float existingScore = ScoreCandidate(aimOrigin, forward, existing.Point, existing.Normal,
                existingDistance, maximumDistance, existing.Source);
            float candidateScore = ScoreCandidate(aimOrigin, forward, candidate.Point, candidate.Normal,
                candidateDistance, maximumDistance, candidate.Source);
            if (candidateScore > existingScore + 0.0001f
                || (Mathf.IsEqualApprox(candidateScore, existingScore) && SourcePriority(candidate.Source) < SourcePriority(existing.Source)))
                workspace.Deduplicated[duplicateIndex] = candidate;
        }
    }

    private static void AddGenerated(CandidateWorkspace workspace, RawCandidate candidate)
    {
        workspace.Generated.Add(candidate);
        workspace.Diagnostics.RecordGenerated(candidate.Source);
    }

    private void CountQuery()
    {
        QueryCount++;
        QueriesThisTick++;
        _queryWindowCount++;
    }

    private Vector3 GetHandSearchOrigin(HandSide side)
    {
        float lateral = side == HandSide.Left ? -1f : 1f;
        Vector3 localShoulder = new(lateral * Mathf.Max(0f, _config.ShoulderHalfWidth),
            Mathf.Max(0f, _config.ShoulderHeight), 0f);
        return _body.GlobalTransform * localShoulder;
    }

    private float CalculateHandBias(HandSide side, Vector3 searchOrigin, Vector3 point)
    {
        Vector3 toCandidate = point - searchOrigin;
        toCandidate.Y = 0f;
        Vector3 bodyRight = _body.GlobalBasis.X;
        bodyRight.Y = 0f;
        if (!IsFinite(toCandidate) || !IsFinite(bodyRight)
            || toCandidate.LengthSquared() < Epsilon || bodyRight.LengthSquared() < Epsilon)
            return 0f;
        Vector3 preferredDirection = (side == HandSide.Left ? -bodyRight : bodyRight).Normalized();
        return Mathf.Clamp(toCandidate.Normalized().Dot(preferredDirection), -1f, 1f)
            * Mathf.Max(0f, _config.GrabPerHandBias);
    }

    private static float CalculateAimAngle(Vector3 aimOrigin, Vector3 forward, Vector3 point)
    {
        Vector3 safeForward = NormalizeOr(forward, Vector3.Forward);
        Vector3 targetDirection = NormalizeOr(point - aimOrigin, safeForward);
        return Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(safeForward.Dot(targetDirection), -1f, 1f)));
    }

    internal static bool IsAimAngleAllowed(float aimAngle, float maximumAngle) =>
        float.IsFinite(aimAngle) && aimAngle <= Mathf.Clamp(maximumAngle, 1f, 179f);

    private PhysicsShapeQueryParameters3D CreateShapeQuery(Shape3D shape, Vector3 origin,
        Godot.Collections.Array<Rid> exclude) => new()
    {
        Shape = shape,
        Transform = new Transform3D(Basis.Identity, origin),
        CollisionMask = WorldMask,
        CollideWithBodies = true,
        CollideWithAreas = false,
        Exclude = exclude
    };

    private Godot.Collections.Array<Rid> BodyExclude() => new() { _body.GetRid() };

    internal static HandGrabCandidate SelectBest(IReadOnlyList<HandGrabCandidate> candidates,
        float directTieTolerance = 0.02f)
    {
        HandGrabCandidate best = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
        foreach (HandGrabCandidate candidate in candidates)
            if (!best.IsValid || IsBetter(candidate, best, Mathf.Max(0f, directTieTolerance))) best = candidate;
        return best;
    }

    private static bool IsBetter(HandGrabCandidate candidate, HandGrabCandidate current, float directTieTolerance)
    {
        float scoreDifference = candidate.Score - current.Score;
        if (Mathf.Abs(scoreDifference) > directTieTolerance) return scoreDifference > 0f;
        bool candidateDirect = candidate.QuerySource == GrabQuerySource.DirectRay;
        bool currentDirect = current.QuerySource == GrabQuerySource.DirectRay;
        if (candidateDirect != currentDirect) return candidateDirect;
        if (!Mathf.IsEqualApprox(candidate.Distance, current.Distance)) return candidate.Distance < current.Distance;
        if (!Mathf.IsEqualApprox(candidate.Score, current.Score)) return candidate.Score > current.Score;
        ulong candidateId = candidate.Collider?.GetInstanceId() ?? ulong.MaxValue;
        ulong currentId = current.Collider?.GetInstanceId() ?? ulong.MaxValue;
        if (candidateId != currentId) return candidateId < currentId;
        return SourcePriority(candidate.QuerySource) < SourcePriority(current.QuerySource);
    }

    private static bool ShouldPreferRejected(HandGrabCandidate candidate, HandGrabCandidate current)
    {
        if (current.Rejection == SurfaceGrabRejectionReason.NoHit && candidate.Rejection != SurfaceGrabRejectionReason.NoHit) return true;
        if (candidate.Collider is null) return false;
        if (current.Collider is null) return true;
        if (candidate.Score > current.Score + 0.0001f) return true;
        return Mathf.IsEqualApprox(candidate.Score, current.Score) && candidate.Distance < current.Distance;
    }

    private static int SourcePriority(GrabQuerySource source) => source switch
    {
        GrabQuerySource.DirectRay => 0,
        GrabQuerySource.ShapeCast => 1,
        GrabQuerySource.LocalSearch => 2,
        GrabQuerySource.CornerSearch => 3,
        GrabQuerySource.ForgivenessCache => 4,
        _ => 5
    };

    private static Vector3 NormalizeOr(Vector3 value, Vector3 fallback) =>
        IsFinite(value) && value.LengthSquared() > Epsilon ? value.Normalized() : fallback;

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private readonly struct RawCandidate
    {
        public CollisionObject3D? Collider { get; }
        public Vector3 Point { get; }
        public Vector3 Normal { get; }
        public GrabQuerySource Source { get; }

        public RawCandidate(CollisionObject3D? collider, Vector3 point, Vector3 normal, GrabQuerySource source)
        {
            Collider = collider;
            Point = point;
            Normal = normal;
            Source = source;
        }

        public static RawCandidate FromCandidate(HandGrabCandidate candidate, GrabQuerySource source) =>
            new(candidate.Collider, candidate.Point, candidate.Normal, source);
    }

    private sealed class CandidateWorkspace
    {
        public readonly List<RawCandidate> Generated = new(16);
        public readonly List<RawCandidate> Deduplicated = new(16);
        public readonly List<HandGrabCandidate> Validated = new(16);
        public readonly GrabAcquisitionDiagnostics Diagnostics = new();

        public void Reset()
        {
            Generated.Clear();
            Deduplicated.Clear();
            Validated.Clear();
            Diagnostics.Reset();
        }
    }

    private sealed class CandidateMemory
    {
        public HandGrabCandidate Candidate = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
        public float Remaining;

        public void Clear()
        {
            Candidate = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
            Remaining = 0f;
        }
    }
}
