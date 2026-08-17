using Godot;

namespace Ascend.Player;

public enum SurfaceEligibilityClass
{
    Wall,
    Floor,
    Overhang,
    Ceiling,
    Unsupported
}

/// <summary>
/// R4B static normal-policy table. Candidates are classified from normal.Y bands:
/// wall/slope (|Y| small), floor (up), overhang (shallow down-facing), ceiling
/// (steep down-facing). Held anchors get a separate grace window so a brief
/// geometric violation releases the hand with an explicit reason instead of the
/// previous permanent out-of-reach side effect.
/// </summary>
public static class SurfaceEligibility
{
    public static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    public static SurfaceEligibilityClass Classify(Vector3 normal, ClimbingConfig config)
    {
        if (!IsFinite(normal) || normal.LengthSquared() < 0.0001f) return SurfaceEligibilityClass.Unsupported;
        float normalY = normal.Normalized().Y;
        float wallBand = Mathf.Clamp(config.R1MaximumWallNormalY, 0f, 1f);
        float overhangBand = Mathf.Clamp(config.OverhangMinNormalDownY, wallBand, 1f);
        float ceilingBand = Mathf.Clamp(config.CeilingMinNormalDownY, overhangBand, 1f);
        if (Mathf.Abs(normalY) <= wallBand) return SurfaceEligibilityClass.Wall;
        if (normalY > 0f) return SurfaceEligibilityClass.Floor;
        if (-normalY >= ceilingBand) return SurfaceEligibilityClass.Ceiling;
        if (-normalY >= overhangBand) return SurfaceEligibilityClass.Overhang;
        return SurfaceEligibilityClass.Unsupported;
    }

    public static bool Grabbable(Vector3 normal, ClimbingConfig config) =>
        Classify(normal, config) is SurfaceEligibilityClass.Wall
            or SurfaceEligibilityClass.Overhang
            or SurfaceEligibilityClass.Ceiling;

    /// <summary>
    /// A held anchor stays legal while the hand is attached; grab acquisition
    /// (re-validating or replacing it) requires the normal to be grabbable again.
    /// </summary>
    public static bool HeldAnchorEligible(Vector3 normal, ClimbingConfig config, bool attached) =>
        attached || Grabbable(normal, config);
}
