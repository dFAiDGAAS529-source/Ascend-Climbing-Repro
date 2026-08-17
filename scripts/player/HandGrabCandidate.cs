using Godot;
using System;
using System.Text;

namespace Ascend.Player;

public enum SurfaceGrabRejectionReason
{
    None,
    NoHit,
    OutOfReach,
    OutsideSearchAngle,
    NotClimbable,
    Occluded,
    InvalidNormal,
    SelfCollider,
    MovingSurfaceUnsupported,
    UnsupportedSurface,
    NoBodyClearance,
    InvalidPoint,
    AlreadyHeldByOtherHand
}

public enum GrabQuerySource
{
    None,
    DirectRay,
    ShapeCast,
    LocalSearch,
    CornerSearch,
    ForgivenessCache
}

public enum GrabActivationReason
{
    None,
    Direct,
    HeldIntent,
    Forgiveness
}

public enum GrabAcquisitionOutcome
{
    NotRun,
    NoPhysicalHits,
    AllRejected,
    Selected
}

public sealed class GrabAcquisitionDiagnostics
{
    private readonly int[] _generatedBySource = new int[Enum.GetValues<GrabQuerySource>().Length];
    private readonly int[] _rejectionsByReason = new int[Enum.GetValues<SurfaceGrabRejectionReason>().Length];

    public GrabAcquisitionOutcome Outcome { get; internal set; } = GrabAcquisitionOutcome.NotRun;
    public int QueryDelta { get; internal set; }
    public int DeduplicatedCount { get; internal set; }
    public int ValidatedCount { get; internal set; }
    public bool ForgivenessUsed { get; internal set; }
    public HandGrabCandidate Winner { get; internal set; } = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);

    public int GeneratedCount(GrabQuerySource source) => _generatedBySource[(int)source];
    public int RejectionCount(SurfaceGrabRejectionReason reason) => _rejectionsByReason[(int)reason];
    public int GeneratedTotal => GeneratedCount(GrabQuerySource.DirectRay)
        + GeneratedCount(GrabQuerySource.ShapeCast)
        + GeneratedCount(GrabQuerySource.LocalSearch)
        + GeneratedCount(GrabQuerySource.CornerSearch)
        + GeneratedCount(GrabQuerySource.ForgivenessCache);

    internal void Reset()
    {
        Array.Clear(_generatedBySource);
        Array.Clear(_rejectionsByReason);
        Outcome = GrabAcquisitionOutcome.NotRun;
        QueryDelta = 0;
        DeduplicatedCount = 0;
        ValidatedCount = 0;
        ForgivenessUsed = false;
        Winner = HandGrabCandidate.Invalid(SurfaceGrabRejectionReason.NoHit);
    }

    internal void RecordGenerated(GrabQuerySource source) => _generatedBySource[(int)source]++;
    internal void RecordRejection(SurfaceGrabRejectionReason reason) => _rejectionsByReason[(int)reason]++;

    public string RejectionSummary()
    {
        var builder = new StringBuilder(64);
        foreach (SurfaceGrabRejectionReason reason in Enum.GetValues<SurfaceGrabRejectionReason>())
        {
            int count = RejectionCount(reason);
            if (reason == SurfaceGrabRejectionReason.None || count == 0) continue;
            if (builder.Length > 0) builder.Append(',');
            builder.Append(reason).Append('=').Append(count);
        }
        return builder.Length == 0 ? "-" : builder.ToString();
    }
}

public static class GrabQuerySourceNames
{
    public static string TelemetryName(this GrabQuerySource source) => source switch
    {
        GrabQuerySource.DirectRay => "DIRECT_RAY",
        GrabQuerySource.ShapeCast => "SHAPE_CAST",
        GrabQuerySource.LocalSearch => "LOCAL_SEARCH",
        GrabQuerySource.CornerSearch => "CORNER_SEARCH",
        GrabQuerySource.ForgivenessCache => "FORGIVENESS_CACHE",
        _ => "NONE"
    };
}

public readonly struct HandGrabCandidate
{
    public bool IsValid { get; }
    public CollisionObject3D? Collider { get; }
    public Vector3 Point { get; }
    public Vector3 Normal { get; }
    public float Distance { get; }
    public float CameraDistance { get; }
    public float AimAngle { get; }
    public float HandBias { get; }
    public GrabQuerySource QuerySource { get; }
    public float Score { get; }
    public SurfaceGrabRejectionReason Rejection { get; }
    public string RejectionReason => Rejection.ToString();

    private HandGrabCandidate(bool valid, CollisionObject3D? collider, Vector3 point, Vector3 normal, float distance,
        SurfaceGrabRejectionReason rejection, GrabQuerySource querySource, float score, float cameraDistance,
        float aimAngle, float handBias)
    {
        IsValid = valid;
        Collider = collider;
        Point = point;
        Normal = normal;
        Distance = distance;
        CameraDistance = cameraDistance;
        AimAngle = aimAngle;
        HandBias = handBias;
        Rejection = rejection;
        QuerySource = querySource;
        Score = score;
    }

    public static HandGrabCandidate Invalid(string reason) => new(false, null, Vector3.Zero, Vector3.Zero, 0f,
        System.Enum.TryParse(reason, true, out SurfaceGrabRejectionReason parsed) ? parsed : SurfaceGrabRejectionReason.NoHit,
        GrabQuerySource.None, float.NegativeInfinity, 0f, 0f, 0f);

    public static HandGrabCandidate Invalid(SurfaceGrabRejectionReason reason, Vector3 point = default,
        Vector3 normal = default, float distance = 0f, CollisionObject3D? collider = null,
        GrabQuerySource querySource = GrabQuerySource.None, float score = float.NegativeInfinity,
        float cameraDistance = 0f, float aimAngle = 0f, float handBias = 0f) =>
        new(false, collider, point, normal, distance, reason, querySource, score, cameraDistance, aimAngle, handBias);

    public static HandGrabCandidate Valid(CollisionObject3D collider, Vector3 point, Vector3 normal, float distance,
        GrabQuerySource querySource = GrabQuerySource.None, float score = 0f) =>
        new(true, collider, point, normal, distance, SurfaceGrabRejectionReason.None, querySource, score,
            cameraDistance: 0f, aimAngle: 0f, handBias: 0f);

    public static HandGrabCandidate Valid(CollisionObject3D collider, Vector3 point, Vector3 normal, float distance,
        GrabQuerySource querySource, float score, float cameraDistance, float aimAngle, float handBias) =>
        new(true, collider, point, normal, distance, SurfaceGrabRejectionReason.None, querySource, score,
            cameraDistance, aimAngle, handBias);
}
