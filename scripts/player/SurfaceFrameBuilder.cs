using Godot;

namespace Ascend.Player;

/// <summary>
/// T1 stable surface frame: the single production algorithm that turns an
/// authoritative support normal into a Normal/Up/Right climbing basis.
///
/// Wall/slope/overhang:
///   N = Normalize(surfaceNormal)
///   Up = Normalize(ProjectOnPlane(WorldUp, N))
///   Right = Normalize(Up x N)
/// This is fully deterministic and camera-independent, so camera yaw/pitch on the
/// same support can never flip Right and A/D never gain a vertical component on a
/// vertical wall (Right is always horizontal while Up is anchored to WorldUp).
///
/// Ceiling (the WorldUp projection is degenerate) uses a separate mode: the frame
/// forward follows the camera forward projected on the ceiling plane every tick.
/// A near-degenerate projection falls back to the previous valid frame, then to
/// world axes - never to NaN or a zero vector. Mode changes use enter/exit
/// hysteresis from ClimbingConfig so a borderline normal cannot flicker the mode.
///
/// The frame belongs to the authoritative support only. Pending supports never
/// touch the builder; a confirmed support transfer calls AdoptSupport, which
/// swaps Normal/Up/Right atomically as one struct.
/// </summary>
public sealed class SurfaceFrameBuilder
{
    private const float Epsilon = 0.000001f;
    private const float DegenerateNormalDot = 0.94f;
    // A projection this small is numerically unstable and would make a camera
    // pitch through the ceiling pole produce an apparent sign flip.
    private const float CeilingProjectionDeadZoneSquared = 0.0001f;

    private bool _hasFrame;
    private SurfaceFrameMode _mode = SurfaceFrameMode.Wall;
    private string _supportId = "none";

    public bool HasValidFrame => _hasFrame;
    public SurfaceFrameMode Mode => _mode;
    public string SupportId => _supportId;
    public ClimbingSurfaceFrame Frame { get; private set; }

    public void Reset()
    {
        _hasFrame = false;
        _mode = SurfaceFrameMode.Wall;
        _supportId = "none";
        Frame = default;
    }

    /// <summary>Stateless classification kept for legacy call sites; no hysteresis.</summary>
    public static SurfaceFrameMode ClassifyMode(Vector3 surfaceNormal)
    {
        Vector3 normal = NormalizeOr(surfaceNormal, Vector3.Forward);
        return Mathf.Abs(normal.Y) >= DegenerateNormalDot ? SurfaceFrameMode.Ceiling : SurfaceFrameMode.Wall;
    }

    // Hysteresis: ceiling mode is entered at the enter band and only left below
    // the wider exit band, so a normal hovering near the threshold is stable.
    private SurfaceFrameMode ClassifyStable(Vector3 normal, ClimbingConfig? config)
    {
        float enter = Mathf.Clamp(config?.CeilingModeNormalY ?? DegenerateNormalDot, 0.5f, 1f);
        float exit = Mathf.Clamp(config?.CeilingModeExitNormalY ?? enter, 0.5f, enter);
        float absY = Mathf.Abs(normal.Y);
        if (_hasFrame && _mode == SurfaceFrameMode.Ceiling)
            return absY > exit ? SurfaceFrameMode.Ceiling : SurfaceFrameMode.Wall;
        return absY >= enter ? SurfaceFrameMode.Ceiling : SurfaceFrameMode.Wall;
    }

    /// <summary>
    /// Atomic adoption of a new authoritative support (attach or confirmed
    /// transfer). The frame is rebuilt from the new normal; on a ceiling the
    /// forward is seeded from the camera. One call swaps the whole basis at once.
    /// </summary>
    public ClimbingSurfaceFrame AdoptSupport(string supportId, Vector3 supportNormal, Basis cameraBasis, ClimbingConfig? config)
    {
        Vector3 normal = NormalizeOr(supportNormal, Vector3.Forward);
        _hasFrame = false; // a new authoritative support classifies without hysteresis memory
        _mode = ClassifyStable(normal, config);
        Frame = _mode == SurfaceFrameMode.Ceiling
            ? BuildCeilingFrame(normal, CameraForward(cameraBasis), default, hasPrevious: false)
            : BuildWallFrame(normal, cameraBasis);
        _hasFrame = true;
        _supportId = supportId;
        return Frame;
    }

    /// <summary>
    /// Per-tick frame for the current authoritative support. Wall frames are
    /// camera-independent by construction; ceiling frames follow the projected
    /// camera tangent and only use the prior frame inside the pole dead zone.
    /// </summary>
    public ClimbingSurfaceFrame Update(Vector3 supportNormal, Basis cameraBasis, ClimbingConfig? config)
    {
        if (!_hasFrame) return AdoptSupport("implicit", supportNormal, cameraBasis, config);
        Vector3 normal = NormalizeOr(supportNormal, Frame.Normal);
        _mode = ClassifyStable(normal, config);
        Frame = _mode == SurfaceFrameMode.Ceiling
            ? BuildCeilingFrame(normal, CameraForward(cameraBasis), Frame, hasPrevious: true)
            : BuildWallFrame(normal, cameraBasis);
        return Frame;
    }

    /// <summary>
    /// Canonical wall/slope/overhang frame. ScreenUp/ScreenRight remain a
    /// camera-relative diagnostic layer and never feed the W/A/S/D mapping.
    /// </summary>
    public static ClimbingSurfaceFrame BuildWallFrame(Vector3 surfaceNormal, Basis cameraBasis)
    {
        Vector3 normal = NormalizeOr(surfaceNormal, Vector3.Forward);
        bool alignmentFallback = Mathf.Abs(normal.Dot(Vector3.Up)) > DegenerateNormalDot;
        Vector3 upReference = alignmentFallback ? Vector3.Right : Vector3.Up;
        Vector3 up = NormalizeOr(ProjectOnPlane(upReference, normal), Vector3.Up);
        Vector3 right = NormalizeOr(up.Cross(normal), Vector3.Right);
        up = NormalizeOr(normal.Cross(right), up);
        Vector3 cameraForward = CameraForward(cameraBasis);
        float facingWeight = Mathf.Abs(cameraForward.Dot(normal));
        float lateralWeight = cameraForward.Dot(right);
        Vector3 cameraAwareForward = up * facingWeight + right * lateralWeight;
        bool cameraReferenceZeroed = !IsFinite(cameraAwareForward) || cameraAwareForward.LengthSquared() < Epsilon;
        Vector3 screenUp = NormalizeOr(cameraAwareForward, up);
        Vector3 screenRight = NormalizeOr(screenUp.Cross(normal), right);
        screenUp = NormalizeOr(normal.Cross(screenRight), screenUp);
        float angle = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(normal.Dot(Vector3.Up), -1f, 1f)));
        return new ClimbingSurfaceFrame(normal, up, right, alignmentFallback, cameraReferenceZeroed,
            float.IsFinite(angle) ? angle : 90f, SurfaceFrameMode.Wall, 0f, screenUp, screenRight);
    }

    /// <summary>
    /// Ceiling frame: forward comes from the given hint (camera forward at adopt
    /// and every update) projected on the ceiling plane. Degenerate
    /// projections fall back to the previous valid frame, then world axes.
    /// </summary>
    public static ClimbingSurfaceFrame BuildCeilingFrame(Vector3 surfaceNormal, Vector3 forwardHint,
        ClimbingSurfaceFrame previous, bool hasPrevious)
    {
        Vector3 normal = NormalizeOr(surfaceNormal, Vector3.Down);
        bool fallbackUsed = false;
        Vector3 forward = ProjectOnPlane(forwardHint, normal);
        if (forward.LengthSquared() < CeilingProjectionDeadZoneSquared && hasPrevious)
        {
            forward = ProjectOnPlane(previous.Up, normal);
            fallbackUsed = true;
        }
        if (forward.LengthSquared() < CeilingProjectionDeadZoneSquared)
        {
            forward = ProjectOnPlane(Vector3.Forward, normal);
            fallbackUsed = true;
        }
        if (forward.LengthSquared() < CeilingProjectionDeadZoneSquared)
        {
            forward = ProjectOnPlane(Vector3.Right, normal);
            fallbackUsed = true;
        }
        Vector3 up = NormalizeOr(forward, Vector3.Forward);
        // Ceiling W follows projected camera forward and D follows projected
        // camera right, so its handedness intentionally differs from the
        // canonical wall frame.
        Vector3 right = NormalizeOr(normal.Cross(up), Vector3.Right);
        up = NormalizeOr(right.Cross(normal), up);
        float angle = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(normal.Dot(Vector3.Up), -1f, 1f)));
        // The locked physical frame is the input basis on a ceiling; there is no
        // separate camera-relative screen layer anymore.
        return new ClimbingSurfaceFrame(normal, up, right, false, fallbackUsed,
            float.IsFinite(angle) ? angle : 90f, SurfaceFrameMode.Ceiling, 0f, up, right);
    }

    /// <summary>T1 input mapping: W/S -> +/-Up, A/D -> -/+Right, projected on the plane.</summary>
    public static Vector3 BuildWishDirection(Vector2 input, ClimbingSurfaceFrame frame)
    {
        Vector3 wish = frame.Right * input.X + frame.Up * -input.Y;
        wish = ProjectOnPlane(wish, frame.Normal);
        return NormalizeOr(wish, Vector3.Zero);
    }

    private static Vector3 CameraForward(Basis basis)
    {
        Vector3 forward = -basis.Z;
        return IsFinite(forward) && forward.LengthSquared() > Epsilon ? forward.Normalized() : Vector3.Forward;
    }

    private static Vector3 ProjectOnPlane(Vector3 value, Vector3 normal)
    {
        if (!IsFinite(value) || !IsFinite(normal)) return Vector3.Zero;
        Vector3 projected = value - normal * normal.Dot(value);
        return IsFinite(projected) ? projected : Vector3.Zero;
    }

    private static Vector3 NormalizeOr(Vector3 value, Vector3 fallback) =>
        IsFinite(value) && value.LengthSquared() > Epsilon ? value.Normalized() : fallback;

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
