using Godot;

namespace Ascend.Player;

public enum LedgeRejectionReason
{
    None,
    NoWall,
    NoTopSurface,
    TooHigh,
    TooLow,
    TopTooSteep,
    NoLandingSurface,
    BlockedClearance,
    OutOfReach,
    NotClimbable
}

public enum TopOutState
{
    Inactive,
    Rising,
    MovingOver,
    Settling,
    Completed,
    Cancelled
}

public readonly struct LedgeCandidate
{
    public bool IsValid { get; }
    public Vector3 WallPoint { get; }
    public Vector3 WallNormal { get; }
    public Vector3 TopPoint { get; }
    public Vector3 TopNormal { get; }
    public Vector3 TargetBodyPosition { get; }
    public ulong ColliderId { get; }
    public LedgeRejectionReason RejectionReason { get; }
    public float Height { get; }
    public bool ClearanceValid { get; }
    public string LandingContractId { get; }
    public string LandingProviderIdentity { get; }

    private LedgeCandidate(bool valid, Vector3 wallPoint, Vector3 wallNormal, Vector3 topPoint,
        Vector3 topNormal, Vector3 targetBodyPosition, ulong colliderId, LedgeRejectionReason rejection,
        float height, bool clearanceValid, string landingContractId, string landingProviderIdentity)
    {
        IsValid = valid;
        WallPoint = wallPoint;
        WallNormal = wallNormal;
        TopPoint = topPoint;
        TopNormal = topNormal;
        TargetBodyPosition = targetBodyPosition;
        ColliderId = colliderId;
        RejectionReason = rejection;
        Height = height;
        ClearanceValid = clearanceValid;
        LandingContractId = landingContractId;
        LandingProviderIdentity = landingProviderIdentity;
    }

    public static LedgeCandidate Invalid(LedgeRejectionReason reason, Vector3 wallPoint = default,
        Vector3 wallNormal = default, Vector3 topPoint = default, Vector3 topNormal = default,
        float height = 0f, ulong colliderId = 0) =>
        new(false, wallPoint, wallNormal, topPoint, topNormal, Vector3.Zero, colliderId, reason, height, false, "none", "none");

    public static LedgeCandidate Valid(Vector3 wallPoint, Vector3 wallNormal, Vector3 topPoint,
        Vector3 topNormal, Vector3 targetBodyPosition, ulong colliderId, float height,
        string landingContractId, string landingProviderIdentity) =>
        new(true, wallPoint, wallNormal, topPoint, topNormal, targetBodyPosition, colliderId,
            LedgeRejectionReason.None, height, true, landingContractId, landingProviderIdentity);
}
