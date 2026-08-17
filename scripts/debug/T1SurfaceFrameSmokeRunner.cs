using Ascend.Player;
using Godot;
using System;

namespace Ascend.Debugging;

#if DEBUG
/// <summary>
/// Focused T1 contract smoke. This deliberately exercises the persistent frame
/// builder directly: support ownership lives in PlayerMovement, while the frame
/// invariant must remain true even without collision timing in the test scene.
/// </summary>
public sealed partial class T1SurfaceFrameSmokeRunner : Node
{
    private const float Tolerance = 0.0001f;

    public override void _Ready()
    {
        try
        {
            ClimbingConfig config = new()
            {
                CeilingModeNormalY = 0.94f,
                CeilingModeExitNormalY = 0.86f
            };
            SurfaceFrameBuilder builder = new();
            Basis identity = Basis.Identity;

            ClimbingSurfaceFrame xWall = builder.AdoptSupport("wall-x", Vector3.Right, identity, config);
            AssertFrame("wall-x", xWall, Vector3.Right);
            AssertInput("wall-x", xWall);
            Require(Mathf.Abs(xWall.Right.Y) < Tolerance, $"wall-x D leaked vertical {xWall.Right}");

            ClimbingSurfaceFrame zWall = builder.AdoptSupport("wall-z", Vector3.Back, identity, config);
            AssertFrame("wall-z", zWall, Vector3.Back);
            AssertInput("wall-z", zWall);
            Require(Mathf.Abs(zWall.Right.Y) < Tolerance, $"wall-z D leaked vertical {zWall.Right}");

            ClimbingSurfaceFrame slope = builder.AdoptSupport("slope", new Vector3(0f, 0.6f, 0.8f).Normalized(), identity, config);
            AssertFrame("slope", slope, slope.Normal);
            AssertInput("slope", slope);

            ClimbingSurfaceFrame ceiling = builder.AdoptSupport("ceiling", Vector3.Down,
                new Basis(Vector3.Up, Mathf.DegToRad(35f)), config);
            AssertFrame("ceiling", ceiling, Vector3.Down);
            AssertInput("ceiling", ceiling);
            foreach (float yaw in new[] { 0f, 90f, 180f })
            {
                Basis camera = new Basis(Vector3.Up, Mathf.DegToRad(yaw));
                ClimbingSurfaceFrame updated = builder.Update(Vector3.Down, camera, config);
                AssertFrame($"ceiling-yaw-{yaw:0}", updated, Vector3.Down);
                Vector3 cameraForward = -camera.Z;
                Vector3 cameraRight = camera.X;
                Require(SurfaceFrameBuilder.BuildWishDirection(new Vector2(0f, -1f), updated).Dot(cameraForward) > 1f - Tolerance,
                    $"ceiling W did not follow yaw={yaw:0} up={updated.Up} forward={cameraForward}");
                Require(SurfaceFrameBuilder.BuildWishDirection(new Vector2(1f, 0f), updated).Dot(cameraRight) > 1f - Tolerance,
                    $"ceiling D did not follow yaw={yaw:0} right={updated.Right} cameraRight={cameraRight}");
            }

            // Stay in ceiling mode in the hysteresis band, then leave only below
            // the exit threshold and do not re-enter until the enter threshold.
            Vector3 ceilingBand = new Vector3(0f, -0.90f, 0.4358899f).Normalized();
            Require(builder.Update(ceilingBand, identity, config).Mode == SurfaceFrameMode.Ceiling, "ceiling hysteresis exited early");
            Vector3 wallBand = new Vector3(0f, -0.80f, 0.6f).Normalized();
            Require(builder.Update(wallBand, identity, config).Mode == SurfaceFrameMode.Wall, "ceiling hysteresis did not exit");
            Require(builder.Update(ceilingBand, identity, config).Mode == SurfaceFrameMode.Wall, "ceiling hysteresis re-entered early");

            ClimbingSurfaceFrame fallback = SurfaceFrameBuilder.BuildCeilingFrame(Vector3.Down, Vector3.Down, ceiling, true);
            Require(fallback.CameraReferenceZeroed && fallback.Up.Dot(ceiling.Up) > 1f - Tolerance,
                $"ceiling previous-frame fallback failed up={fallback.Up}");

            // A pending support is intentionally only data until ownership moves.
            Vector3 pendingNormal = Vector3.Right;
            ClimbingSurfaceFrame beforePending = builder.Frame;
            builder.Update(beforePending.Normal, new Basis(Vector3.Up, Mathf.DegToRad(120f)), config);
            Require(builder.SupportId == "ceiling" && builder.Frame.Normal.Dot(beforePending.Normal) > 1f - Tolerance,
                $"pending support changed authoritative frame pending={pendingNormal} frame={builder.Frame.Normal}");

            ClimbingSurfaceFrame transferred = builder.AdoptSupport("wall-x-transfer", pendingNormal, identity, config);
            Require(builder.SupportId == "wall-x-transfer" && builder.Frame.Normal.Dot(pendingNormal) > 1f - Tolerance
                && transferred.Normal.Dot(builder.Frame.Normal) > 1f - Tolerance,
                $"transfer was not atomic support={builder.SupportId} frame={builder.Frame.Normal}");
            AssertInput("transfer", transferred);

            GD.Print("SMOKE_T1_SURFACE_FRAME PASS walls=X/Z slope=PASS ceiling=PASS input=W/D=PASS " +
                "ceiling-camera-follow=PASS pole-fallback=PASS pending=isolated transfer=atomic");
            GetTree().Quit(0);
        }
        catch (Exception exception)
        {
            GD.PrintErr($"SMOKE_T1_SURFACE_FRAME FAIL {exception.Message}");
            GetTree().Quit(1);
        }
    }

    private static void AssertInput(string name, ClimbingSurfaceFrame frame)
    {
        Vector3 w = SurfaceFrameBuilder.BuildWishDirection(new Vector2(0f, -1f), frame);
        Vector3 d = SurfaceFrameBuilder.BuildWishDirection(new Vector2(1f, 0f), frame);
        Require(w.Dot(frame.Up) > 1f - Tolerance, $"{name} W != +Up w={w} up={frame.Up}");
        Require(d.Dot(frame.Right) > 1f - Tolerance, $"{name} D != +Right d={d} right={frame.Right}");
    }

    private static void AssertFrame(string name, ClimbingSurfaceFrame frame, Vector3 expectedNormal)
    {
        float determinant = frame.Right.Cross(frame.Up).Dot(frame.Normal);
        Require(Finite(frame.Normal) && Finite(frame.Up) && Finite(frame.Right)
            && frame.Normal.Dot(expectedNormal.Normalized()) > 1f - Tolerance
            && Mathf.Abs(frame.Normal.Length() - 1f) < Tolerance
            && Mathf.Abs(frame.Up.Length() - 1f) < Tolerance
            && Mathf.Abs(frame.Right.Length() - 1f) < Tolerance
            && Mathf.Abs(frame.Normal.Dot(frame.Up)) < Tolerance
            && Mathf.Abs(frame.Normal.Dot(frame.Right)) < Tolerance
            && Mathf.Abs(frame.Up.Dot(frame.Right)) < Tolerance
            && Mathf.Abs(determinant) > 1f - Tolerance,
            $"{name} invalid frame n={frame.Normal} up={frame.Up} right={frame.Right} det={determinant}");
    }

    private static bool Finite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
#endif
