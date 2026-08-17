using Godot;
using System;
using System.Collections.Generic;

namespace Ascend.Player;

// T2A's small, deliberate decision boundary.  It selects intent; locomotion
// remains owned by PlayerMovement and top-out motion remains owned by
// PlayerTopOut.
public enum TraversalIntentFamily { None, ClimbUp }
public enum TraversalIntentAction { None, ContinueClimb, SurfaceTransfer, TopOut }

public readonly struct TraversalIntentCandidate
{
    public TraversalIntentAction Action { get; }
    public string TargetSupportId { get; }
    public string TargetPatchId { get; }
    public ulong CandidateColliderId { get; }
    public Vector3 EntryPoint { get; }
    public Vector3 SurfaceNormal { get; }
    public float Distance { get; }
    public float IntentAlignment { get; }
    public float ViewAlignment { get; }
    public float ProgressGain { get; }
    public float Score { get; }
    public string RejectReason { get; }
    public bool IsValid => RejectReason == "None";

    public TraversalIntentCandidate(TraversalIntentAction action, string targetSupportId, string targetPatchId,
        Vector3 entryPoint, Vector3 surfaceNormal, float distance, float intentAlignment,
        float viewAlignment, float progressGain, float score, string rejectReason, ulong candidateColliderId = 0)
    {
        Action = action; TargetSupportId = targetSupportId; TargetPatchId = targetPatchId; EntryPoint = entryPoint;
        SurfaceNormal = surfaceNormal; Distance = distance; IntentAlignment = intentAlignment;
        ViewAlignment = viewAlignment; ProgressGain = progressGain; Score = score;
        RejectReason = rejectReason;
        CandidateColliderId = candidateColliderId;
    }

    public string SnapshotLine() => $"{Action} target={TargetSupportId} score={Score:0.000} " +
        $"intent={IntentAlignment:0.00} view={ViewAlignment:0.00} progress={ProgressGain:0.00} " +
        $"distance={Distance:0.00} patch={TargetPatchId} reject={RejectReason}";
}

public readonly struct TraversalIntentSelection
{
    public TraversalIntentFamily Family { get; }
    public TraversalIntentAction Action { get; }
    public TraversalIntentCandidate Candidate { get; }
    public int CandidateCount { get; }
    public string TopRejectReason { get; }
    public string Transition { get; }

    public TraversalIntentSelection(TraversalIntentFamily family, TraversalIntentAction action,
        TraversalIntentCandidate candidate, int candidateCount, string topRejectReason, string transition)
    { Family = family; Action = action; Candidate = candidate; CandidateCount = candidateCount; TopRejectReason = topRejectReason; Transition = transition; }

    public static TraversalIntentSelection None => new(TraversalIntentFamily.None, TraversalIntentAction.None,
        default, 0, "None", "idle");
}

public sealed class TraversalIntentResolver
{
    private readonly List<TraversalIntentCandidate> _candidates = new(16);
    public IReadOnlyList<TraversalIntentCandidate> Candidates => _candidates;
    public TraversalIntentSelection LastSelection { get; private set; } = TraversalIntentSelection.None;
    public int ResolveCallsThisTick { get; private set; }
    public int TickSerial { get; private set; }

    public TraversalIntentSelection Resolve(PlayerClimbing climbing, PlayerMovement movement,
        PlayerTopOut topOut, Camera3D camera, CharacterBody3D body)
    {
        TickSerial++;
        ResolveCallsThisTick = 1;
        _candidates.Clear();
        bool upward = Input.IsActionPressed("move_forward");
        if (!upward || !climbing.ClimbingActive)
            return LastSelection = TraversalIntentSelection.None;

        string current = movement.SupportId;
        Vector3 up = movement.SurfaceUp.LengthSquared() > 0.001f ? movement.SurfaceUp : Vector3.Up;
        Vector3 forward = -camera.GlobalBasis.Z;
        AddHandCandidates(climbing.Detector.LeftValidatedCandidates, climbing, movement, current, movement.SupportPatchId, body, up, forward);
        AddHandCandidates(climbing.Detector.RightValidatedCandidates, climbing, movement, current, movement.SupportPatchId, body, up, forward);
        AddHandCandidate(climbing.PendingTransferCandidate, climbing, movement, current, movement.SupportPatchId, body, up, forward);

        LedgeCandidate edge = topOut.Detector.Detect(climbing);
        if (edge.IsValid)
        {
            float gain = (edge.TopPoint - body.GlobalPosition).Dot(up);
            _candidates.Add(new TraversalIntentCandidate(TraversalIntentAction.TopOut, current, movement.SupportPatchId,
                edge.TopPoint, edge.WallNormal, body.GlobalPosition.DistanceTo(edge.TopPoint), 1f,
                ViewAlignment(forward, body.GlobalPosition, edge.TopPoint), gain, 100f + gain, "None"));
        }
        else
        {
            _candidates.Add(new TraversalIntentCandidate(TraversalIntentAction.TopOut, current, movement.SupportPatchId,
                Vector3.Zero, Vector3.Zero, 0f, 0f, 0f, 0f, float.NegativeInfinity, edge.RejectionReason.ToString()));
        }

        TraversalIntentCandidate? bestTop = Best(TraversalIntentAction.TopOut);
        TraversalIntentCandidate? bestTransfer = Best(TraversalIntentAction.SurfaceTransfer);
        TraversalIntentCandidate? bestContinue = Best(TraversalIntentAction.ContinueClimb);
        TraversalIntentCandidate selected;
        if (bestTop is { } top && top.IsValid) selected = top;
        else if (bestTransfer is { } transfer && transfer.IsValid) selected = transfer;
        else if (bestContinue is { } cont && cont.IsValid) selected = cont;
        else selected = default;
        TraversalIntentAction action = selected.Action;
        string transition = action == TraversalIntentAction.None ? "none" : $"{current}>{selected.TargetSupportId}/{selected.TargetPatchId}:{action}";
        string reject = bestTop is { } rejected && !rejected.IsValid ? rejected.RejectReason : "None";
        return LastSelection = new TraversalIntentSelection(TraversalIntentFamily.ClimbUp, action,
            selected, _candidates.Count, reject, transition);
    }

    private void AddHandCandidates(IReadOnlyList<HandGrabCandidate> candidates, PlayerClimbing climbing, PlayerMovement movement,
        string current, string currentPatch, CharacterBody3D body, Vector3 up, Vector3 forward)
    { foreach (HandGrabCandidate candidate in candidates) AddHandCandidate(candidate, climbing, movement, current, currentPatch, body, up, forward); }

    private void AddHandCandidate(HandGrabCandidate candidate, PlayerClimbing climbing, PlayerMovement movement,
        string current, string currentPatch, CharacterBody3D body, Vector3 up, Vector3 forward)
    {
        if (candidate.Collider is null) return;
        ClimbingSupportPlane support = climbing.ResolveSupport(candidate);
        Vector3 toCandidate = candidate.Point - body.GlobalPosition;
        float progress = toCandidate.Dot(up);
        float intent = toCandidate.LengthSquared() > 0.0001f
            ? Mathf.Clamp(toCandidate.Normalized().Dot(up), 0f, 1f)
            : 0f;
        float view = ViewAlignment(forward, body.GlobalPosition, candidate.Point);
        bool stable = climbing.IsResolvedCandidateReady(candidate);
        bool valid = candidate.IsValid && support.IsValid && intent > 0.02f && progress > 0.02f && stable;
        bool patchChanged = support.IsValid && (support.SupportId != current || support.PatchId != currentPatch);
        TraversalIntentAction action = patchChanged
            ? TraversalIntentAction.SurfaceTransfer : TraversalIntentAction.ContinueClimb;
        bool backtrack = patchChanged && support.SupportId == movement.PreviousSupportId
            && (support.SupportId != current || support.PatchId == movement.PreviousSupportPatchId);
        string reject = !candidate.IsValid ? candidate.RejectionReason : !support.IsValid ? "NoProvider" : backtrack ? "Backtrack" :
            intent <= 0.02f || progress <= 0.02f ? "NoPositiveProgress" : !stable ? "PendingConfirmation" : "None";
        float score = !backtrack ? progress * 4f + intent * 1.5f + view * 0.35f + (1f - Mathf.Clamp(candidate.Distance / 2f, 0f, 1f)) : float.NegativeInfinity;
        _candidates.Add(new TraversalIntentCandidate(action, support.IsValid ? support.SupportId : "none",
            support.IsValid ? support.PatchId : "none",
            candidate.Point, candidate.Normal, candidate.Distance, intent, view, progress,
            valid ? score : float.NegativeInfinity, reject, candidate.Collider?.GetInstanceId() ?? 0));
    }

    private TraversalIntentCandidate? Best(TraversalIntentAction action)
    {
        TraversalIntentCandidate? best = null;
        foreach (TraversalIntentCandidate candidate in _candidates)
            if (candidate.Action == action && candidate.IsValid && (best is null || candidate.Score > best.Value.Score)) best = candidate;
        return best;
    }

    private static float ViewAlignment(Vector3 forward, Vector3 origin, Vector3 point)
    {
        Vector3 direction = point - origin;
        return direction.LengthSquared() < 0.0001f ? 0f : Mathf.Clamp(forward.Normalized().Dot(direction.Normalized()), -1f, 1f);
    }
}
