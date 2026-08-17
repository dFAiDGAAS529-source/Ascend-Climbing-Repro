using Ascend.Debugging;
using Godot;

namespace Ascend.Test;

/// <summary>
/// Frozen R4B isolated lanes retained for automated regression runners. The R6A
/// interactive route is built independently by <see cref="VerticalClimbingCourseBuilder"/>.
/// </summary>
public static class LegacyClimbingGymFixtures
{
    private static readonly Color Surface = new(0.15f, 0.72f, 0.84f);
    private static readonly Color Tilted = new(0.25f, 0.85f, 0.45f);
    private static readonly Color Overhang = new(0.85f, 0.45f, 0.25f);
    private static readonly Color CeilingColor = new(0.55f, 0.45f, 0.90f);
    private static readonly Color Corner = new(0.85f, 0.72f, 0.25f);
    private static readonly Color Neutral = new(0.27f, 0.31f, 0.35f);
    private static readonly Color DebugGreen = new(0.45f, 1f, 0.62f);

    public static void Build(Node parent)
    {
        // Keep bodies at their historical scene depth as well as their historical
        // transforms: the real-physics R4B runner depends on this exact topology.
        PrototypeGeometry.StaticBox(parent, "Ground", new Vector3(0, -0.25f, -34), new Vector3(64, 0.5f, 80), Neutral);
        BuildVerticalWallLane(parent, new Vector3(-26, 0, 0));
        BuildTiltedWallLane(parent, new Vector3(-13, 0, -12), 75f, "TILTED WALL 75");
        BuildTiltedWallLane(parent, new Vector3(0, 0, -12), 63f, "TILTED WALL 63");
        BuildOverhangLane(parent, new Vector3(13, 0, -12));
        BuildCeilingLane(parent, new Vector3(26, 0, -12));
        BuildCornerLane(parent, new Vector3(-26, 0, -32), convex: true, "CONVEX 90");
        BuildCornerLane(parent, new Vector3(-13, 0, -32), convex: false, "CONCAVE 90");
        PrototypeGeometry.Sign(parent, "LEGACY R4B REGRESSION LANES", new Vector3(0, 4.8f, 2f), DebugGreen);
    }

    private static void BuildVerticalWallLane(Node parent, Vector3 laneOrigin)
    {
        var wall = ClimbingGymWallPlacement.Create(parent, "VerticalWall",
            laneOrigin + new Vector3(0, 3.25f, -2), new Vector2(6f, 6.5f), 0f, Surface);
        AddFaceMarker(parent, wall, 0f, "VERTICAL");
        AddAnchorLadder(parent, wall, 0f, 0.8f, 5.6f, 0.9f, 0.9f);
        PrototypeGeometry.Sign(parent, "1. VERTICAL WALL", ClimbingGymWallPlacement.FacePoint(wall.Position, 0f, 4.2f) + new Vector3(0, 0.5f, 0.3f), DebugGreen);
        PrototypeGeometry.Sign(parent, "Left hand grabs stay put when anchors sit on the face",
            ClimbingGymWallPlacement.FacePoint(wall.Position, 0f, 1.6f) + new Vector3(0, 0.2f, 0.2f), DebugGreen);
    }

    private static void BuildTiltedWallLane(Node parent, Vector3 laneOrigin, float pitchDegrees, string label)
    {
        var wall = ClimbingGymWallPlacement.Create(parent, label.Replace(' ', '_'),
            laneOrigin + new Vector3(0, 3f, -3f), new Vector2(6.5f, 7f), pitchDegrees, Tilted);
        AddFaceMarker(parent, wall, pitchDegrees, label);
        float verticalStep = 0.95f;
        for (float h = 0.7f; h <= 5.4f; h += verticalStep)
        {
            float lateral = (int)(h / verticalStep) % 2 == 0 ? -0.7f : 0.7f;
            AddAnchorLadderPoint(parent, wall, pitchDegrees, h, lateral);
        }
        PrototypeGeometry.Sign(parent, $"{label}°", ClimbingGymWallPlacement.FacePoint(wall.Position, pitchDegrees, 4f) + new Vector3(0, 0.4f, 0.4f), DebugGreen);
    }

    private static void BuildOverhangLane(Node parent, Vector3 laneOrigin)
    {
        var approach = ClimbingGymWallPlacement.Create(parent, "OverhangApproach",
            laneOrigin + new Vector3(0, 1.6f, -1f), new Vector2(5f, 3.2f), 90f, Overhang);
        AddFaceMarker(parent, approach, 90f, "OVERHANG ENTRY");
        var overhang = ClimbingGymWallPlacement.Create(parent, "Overhang105",
            laneOrigin + new Vector3(0, 3.4f, -4.2f), new Vector2(6f, 7.4f), 105f, Overhang);
        AddFaceMarker(parent, overhang, 105f, "OVERHANG 105");
        AddAnchorLadder(parent, overhang, 105f, 0.9f, 5.6f, 0.95f, 0.8f);
        PrototypeGeometry.Sign(parent, "OVERHANG 105", ClimbingGymWallPlacement.FacePoint(overhang.Position, 105f, 3.8f) + new Vector3(0, 0.4f, 0.4f), DebugGreen);
    }

    private static void BuildCeilingLane(Node parent, Vector3 laneOrigin)
    {
        var entry = ClimbingGymWallPlacement.Create(parent, "CeilingEntry",
            laneOrigin + new Vector3(0, 1.5f, -0.8f), new Vector2(4.6f, 3f), 90f, CeilingColor);
        AddFaceMarker(parent, entry, 90f, "CEILING ENTRY");
        var ceiling = ClimbingGymWallPlacement.Create(parent, "CeilingSlab",
            laneOrigin + new Vector3(0, 3.6f, -5.2f), new Vector2(6f, 7f), 180f, CeilingColor);
        Vector3 faceCenter = ClimbingGymWallPlacement.FrontFaceCenter(ceiling.Position, 180f);
        for (int i = 0; i < 5; i++)
        {
            Vector3 p = faceCenter + new Vector3(i % 2 == 0 ? -0.8f : 0.8f, 0f, 0.4f - i * 0.9f);
            PrototypeGeometry.VisualBox(parent, $"CeilingAnchor{i}", p, new Vector3(0.18f, 0.18f, 0.18f), CeilingColor, emissive: true);
        }
        PrototypeGeometry.Sign(parent, "CEILING", faceCenter + new Vector3(0, 0.6f, 0), DebugGreen);
    }

    private static void BuildCornerLane(Node parent, Vector3 laneOrigin, bool convex, string label)
    {
        Vector3 aPos = convex ? laneOrigin + new Vector3(-2.4f, 2.75f, -1.6f) : laneOrigin + new Vector3(2.4f, 2.75f, -1.6f);
        Vector3 bPos = convex ? laneOrigin + new Vector3(1.6f, 2.75f, -4.4f) : laneOrigin + new Vector3(-1.6f, 2.75f, -4.4f);
        float bYaw = convex ? 90f : -90f;
        var a = ClimbingGymWallPlacement.Create(parent, $"{label}WallA", aPos, new Vector2(4f, 5.5f), 0f, Corner);
        var b = ClimbingGymWallPlacement.Create(parent, $"{label}WallB", bPos, new Vector2(4f, 5.5f), 0f, Corner);
        b.RotationDegrees = new Vector3(0f, bYaw, 0f);
        AddFaceMarker(parent, a, 0f, "WALL A");
        var sign = PrototypeGeometry.Sign(parent, $"6. {label}", laneOrigin + new Vector3(0, 4.6f, 0.4f), DebugGreen);
        sign.Text += convex ? "\nWalk BETWEEN the two wall faces (Left / Right both reachable)."
            : "\nApproach the inside corner between the two wall faces.";
    }

    private static void AddFaceMarker(Node parent, StaticBody3D wall, float rotationXDegrees, string text)
    {
        Vector3 face = ClimbingGymWallPlacement.FrontFaceCenter(wall.Position, rotationXDegrees);
        PrototypeGeometry.Sign(parent, text, face + new Vector3(0, 0.35f, 0.2f), DebugGreen);
    }

    private static void AddAnchorLadder(Node parent, StaticBody3D wall, float rotationXDegrees, float from, float to, float step, float lateralSwing)
    {
        int i = 0;
        for (float h = from; h <= to; h += step)
        {
            AddAnchorLadderPoint(parent, wall, rotationXDegrees, h, i % 2 == 0 ? -lateralSwing : lateralSwing);
            i++;
        }
    }

    private static void AddAnchorLadderPoint(Node parent, StaticBody3D wall, float rotationXDegrees, float vertical, float lateral)
    {
        Vector3 p = ClimbingGymWallPlacement.FacePoint(wall.Position, rotationXDegrees, vertical, lateral);
        var marker = PrototypeGeometry.VisualBox(parent, $"{wall.Name}_hold", p, new Vector3(0.16f, 0.16f, 0.16f), DebugGreen, emissive: true);
        marker.AddToGroup("climbable");
    }
}
