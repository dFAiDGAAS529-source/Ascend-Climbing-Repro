using Godot;

namespace Ascend.Player;

public readonly struct LedgeDetectionResult
{
    public bool IsValid { get; }
    public Vector3 ContactPoint { get; }
    public Vector3 LedgeTopPoint { get; }
    public Vector3 LedgeNormal { get; }
    public Vector3 TopSurfaceNormal { get; }
    public float LedgeHeight { get; }
    public float DistanceToLedge { get; }
    public string RejectionReason { get; }
    public bool HasClearance { get; }
    public Vector3 FinalPullPosition { get; }
    public bool TrajectoryClear { get; }

    private LedgeDetectionResult(
        bool isValid,
        Vector3 contactPoint,
        Vector3 ledgeTopPoint,
        Vector3 ledgeNormal,
        Vector3 topSurfaceNormal,
        float ledgeHeight,
        float distanceToLedge,
        Vector3 finalPullPosition,
        bool trajectoryClear,
        bool hasClearance,
        string rejectionReason = "")
    {
        IsValid = isValid;
        ContactPoint = contactPoint;
        LedgeTopPoint = ledgeTopPoint;
        LedgeNormal = ledgeNormal;
        TopSurfaceNormal = topSurfaceNormal;
        LedgeHeight = ledgeHeight;
        DistanceToLedge = distanceToLedge;
        FinalPullPosition = finalPullPosition;
        TrajectoryClear = trajectoryClear;
        HasClearance = hasClearance;
        RejectionReason = rejectionReason;
    }

    public static LedgeDetectionResult Invalid(string reason) =>
        new(false, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero, 0f, 0f, Vector3.Zero, false, false, reason);

    public static LedgeDetectionResult CreateValid(
        Vector3 contactPoint,
        Vector3 ledgeTopPoint,
        Vector3 ledgeNormal,
        Vector3 topSurfaceNormal,
        float ledgeHeight,
        float distanceToLedge,
        Vector3 finalPullPosition,
        bool trajectoryClear,
        bool hasClearance)
    {
        return new LedgeDetectionResult(
            true,
            contactPoint,
            ledgeTopPoint,
            ledgeNormal,
            topSurfaceNormal,
            ledgeHeight,
            distanceToLedge,
            finalPullPosition,
            trajectoryClear,
            hasClearance
        );
    }
}
