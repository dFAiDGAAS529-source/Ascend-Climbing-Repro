using Ascend.Debugging;
using Ascend.Player;
using Godot;

namespace Ascend.Test;

public sealed class VerticalClimbingCourseLayout
{
    public required Node3D Root { get; init; }
    public required Vector3[] DebugSpawns { get; init; }
    public required float PhysicalReach { get; init; }
    public required float TransferStep { get; init; }
}

public static class VerticalClimbingCourseBuilder
{
    private const float RouteZ = 12f;
    public const float PlayerRadius = 0.42f;
    public const float PlayerHeight = 1.80f;
    public const float ClearanceMargin = 0.08f;
    public const float MinimumBodyClearance = PlayerRadius + ClearanceMargin;
    public const float MaximumSolidHoldDepth = 0.34f;
    private const float ShallowHoldDepth = 0.24f;
    private static readonly Color Structure = new(0.22f, 0.25f, 0.28f);
    private static readonly Color Route = new(0.30f, 0.62f, 0.68f);
    private static readonly Color RouteAccent = new(0.42f, 0.82f, 0.76f);
    private static readonly Color Overhead = new(0.48f, 0.42f, 0.62f);
    private static readonly Color Safe = new(0.29f, 0.48f, 0.36f);
    private static readonly Color Hazard = new(0.34f, 0.23f, 0.22f);
    private static readonly Color Label = new(0.62f, 1f, 0.78f);

    public static VerticalClimbingCourseLayout Build(Node parent, ClimbingConfig config)
    {
        var root = new Node3D { Name = "VerticalCourse" };
        parent.AddChild(root);

        float physicalReach = config.HandReachDistance + config.CandidateHysteresis;
        float transferStep = Mathf.Min(1.05f, physicalReach * 0.74f);

        BuildSafetyGeometry(root);
        BuildBasicVerticalSection(root, transferStep);
        BuildStaggeredLedgesSection(root, transferStep);
        BuildTiltedSection(root, transferStep);
        BuildProtrudingBlocksSection(root, transferStep);
        BuildCornerSection(root, transferStep);
        BuildOverhangSection(root, transferStep);
        BuildCeilingSection(root, transferStep);
        BuildFinalClimbSection(root, transferStep);
        BuildDebugAccess(root, physicalReach, transferStep);
        ValidateExplicitSupportBindings(root);

        return new VerticalClimbingCourseLayout
        {
            Root = root,
            PhysicalReach = physicalReach,
            TransferStep = transferStep,
            DebugSpawns =
            [
                new Vector3(0f, 1.2f, RouteZ + 4.2f),
                new Vector3(0f, 9.2f, RouteZ + 2.1f),
                new Vector3(4.1f, 18.2f, RouteZ - 3.4f),
                new Vector3(0f, 18.7f, RouteZ - 7.6f),
                // Authored Section06 approach checkpoint.  This is below the
                // overhang, before Section07, and is used by the T2B runtime
                // smoke to exercise ordinary acquisition from the failure site.
                new Vector3(0f, 19.20f, RouteZ - 4.7f),
                // Section07 continuation checkpoint for the T2A runner.  It
                // is still before Section08, on the authored ceiling corridor.
                new Vector3(0f, 20.40f, RouteZ - 7.6f)
            ]
        };
    }

    private static void BuildSafetyGeometry(Node3D root)
    {
        var safety = Section(root, "SafetyGeometry");
        Box(safety, "SafetyFloor", new Vector3(0f, -0.3f, RouteZ - 5f), new Vector3(20f, 0.6f, 34f), Safe);
        Box(safety, "StartPlatform", new Vector3(0f, 0f, RouteZ + 2.4f), new Vector3(7f, 0.4f, 5f), Safe);
        Box(safety, "SafetyAfterSection2", new Vector3(0f, 7.8f, RouteZ + 1.9f), new Vector3(5.5f, 0.4f, 3.6f), Safe);
        Box(safety, "SafetyAfterCorner", new Vector3(4.1f, 16.8f, RouteZ - 3.4f), new Vector3(3.2f, 0.4f, 4.4f), Safe);
        Box(safety, "SafetyAfterCeiling", new Vector3(0f, 18.4f, RouteZ - 7.6f), new Vector3(5.5f, 0.4f, 4.2f), Safe);
    }

    private static void BuildBasicVerticalSection(Node3D root, float step)
    {
        var section = Section(root, "Section1BasicVertical");
        var backing = Box(section, "BasicWallBacking", new Vector3(0f, 2.5f, RouteZ), new Vector3(5.5f, 5f, 0.5f), Structure);
        var provider = PrototypeGeometry.AddSupportSurface(backing, "section01:basic-wall", new Vector3(0f, 0f, 0.25f));
        AddAlternatingWallHolds(section, provider, "Basic", RouteZ + 0.25f, 0.65f, 5, step, 0.78f, 0.50f);
        Sign(section, "01 // BASIC VERTICAL\nL - R - L - R", new Vector3(-3.7f, 2.4f, RouteZ + 0.8f));
    }

    private static void BuildStaggeredLedgesSection(Node3D root, float step)
    {
        var section = Section(root, "Section2StaggeredLedges");
        var backing = Box(section, "StaggeredWallBacking", new Vector3(0f, 6.25f, RouteZ), new Vector3(5.5f, 3.5f, 0.5f), Structure);
        var provider = PrototypeGeometry.AddSupportSurface(backing, "section02:staggered-wall", new Vector3(0f, 0f, 0.25f));
        float y = 4.75f;
        float[] x = [-0.95f, 0.8f, -0.85f, 0.95f];
        for (int i = 0; i < x.Length; i++, y += step)
            WallHold(section, provider, $"StaggeredLedge{i + 1}", x[i], y, RouteZ + 0.25f, 0.50f, 0.22f, 0.26f);
        Sign(section, "02 // STAGGERED LEDGES", new Vector3(3.7f, 6.3f, RouteZ + 0.8f));
    }

    private static void BuildTiltedSection(Node3D root, float step)
    {
        var section = Section(root, "Section3TiltedClimb");
        var panel = Box(section, "TiltedPanel75", new Vector3(0f, 9.6f, RouteZ - 0.4f), new Vector3(5.2f, 3.1f, 0.5f), Route);
        PrototypeGeometry.AddSupportSurface(panel, "section03:tilted-panel", new Vector3(0f, 0f, 0.25f));
        panel.RotationDegrees = new Vector3(-15f, 0f, 0f);
        panel.AddToGroup("climbable");
        for (int i = 0; i < 4; i++)
        {
            float y = 8.45f + i * (step * 0.84f);
            float z = RouteZ + 0.02f - (y - 8.45f) * 0.268f;
            GuideBox(section, $"TiltedGuide{i + 1}", new Vector3(i % 2 == 0 ? -0.78f : 0.78f, y, z + 0.18f),
                new Vector3(0.50f, 0.08f, 0.16f), new Vector3(-15f, 0f, 0f));
        }
        Sign(section, "03 // TILTED 75 DEG", new Vector3(-3.8f, 10.2f, RouteZ + 0.6f));
    }

    private static void BuildProtrudingBlocksSection(Node3D root, float step)
    {
        var section = Section(root, "Section4ProtrudingBlocks");
        var backing = Box(section, "BlocksWallBacking", new Vector3(0f, 13.7f, RouteZ - 1.1f), new Vector3(5.5f, 3.8f, 0.5f), Structure);
        var provider = PrototypeGeometry.AddSupportSurface(backing, "section04:blocks-wall", new Vector3(0f, 0f, 0.25f));
        float[] x = [-0.78f, 0.78f, 0.78f, -0.78f];
        float[] width = [0.46f, 0.44f, 0.50f, 0.46f];
        float[] height = [0.24f, 0.30f, 0.22f, 0.26f];
        float[] depth = [0.18f, 0.28f, 0.34f, 0.22f];
        for (int i = 0; i < x.Length; i++)
        {
            float y = 12.1f + i * step;
            StaticBody3D block = WallHold(section, provider, $"ProtrudingBlock{i + 1}", x[i], y, RouteZ - 0.85f,
                width[i], height[i], depth[i]);
            if (i == 1) block.SetMeta("r6a_clearance_checked", true);
        }
        Sign(section, "04 // PROTRUDING BLOCKS", new Vector3(3.9f, 13.7f, RouteZ - 0.2f));
    }

    private static void BuildCornerSection(Node3D root, float step)
    {
        var section = Section(root, "Section5CornerTransfer");
        var oldWall = Box(section, "CornerOldWall", new Vector3(0f, 16.1f, RouteZ - 1.1f), new Vector3(4.5f, 3.2f, 0.5f), Structure);
        var oldProvider = PrototypeGeometry.AddSupportSurface(oldWall, "section05:corner-old-wall", new Vector3(0f, 0f, 0.25f));
        var newWall = Box(section, "CornerNewWall", new Vector3(2.25f, 16.7f, RouteZ - 3.4f), new Vector3(0.5f, 3.4f, 5f), Structure);
        var newProvider = PrototypeGeometry.AddSupportSurface(newWall, "section05:corner-new-wall", new Vector3(-0.25f, 0f, 0f), Vector3.Left);
        WallHold(section, oldProvider, "CornerApproachHandhold", -0.78f, 15.45f, RouteZ - 0.85f, 0.46f, 0.26f, 0.24f);
        WallHold(section, oldProvider, "CornerOldHandhold1", 0.35f, 15.82f, RouteZ - 0.85f, 0.44f, 0.24f, 0.24f, checkCenterline: false);
        WallHold(section, oldProvider, "CornerOldHandhold2", 1.45f, 16.18f, RouteZ - 0.85f, 0.44f, 0.24f, 0.24f, checkCenterline: false);
        for (int i = 0; i < 4; i++)
            SideWallHold(section, newProvider, $"CornerNewHandhold{i + 1}", 2.0f, 16.48f + i * (step * 0.62f),
                RouteZ - 0.15f - i * 0.95f, 0.24f, 0.26f, 0.50f);
        WallHold(section, newProvider, "CornerExitHandhold", 1.62f, 18.45f, RouteZ - 5.25f, 0.48f, 0.26f, 0.24f, checkCenterline: false);
        Sign(section, "05 // 90 DEG CORNER\nLEFT OLD / RIGHT NEW", new Vector3(4.4f, 16.1f, RouteZ - 2.8f));
    }

    private static void BuildOverhangSection(Node3D root, float step)
    {
        var section = Section(root, "Section6Overhang");
        // Keep the crest just below the Section07 side-entry ray so the
        // neighboring face is physically visible from the attached shoulder.
        var panel = Box(section, "ModerateOverhang", new Vector3(0f, 19.45f, RouteZ - 4.7f), new Vector3(4.8f, 3.0f, 0.5f), Overhead);
        var provider = PrototypeGeometry.AddSupportSurface(panel, "section06:overhang-panel", new Vector3(0f, 0f, 0.25f));
        // The authored upward tangent must carry the player toward the
        // Section07 slab (negative Z).  A -15° overhang gives the generic wall
        // frame a +Y/-Z W direction; the previous sign sent W away from the
        // ceiling edge and made the production route stall before transfer.
        panel.RotationDegrees = new Vector3(-15f, 0f, 0f);
        panel.AddToGroup("climbable");
        StaticBody3D transferLeft = WallHold(section, provider, "OverhangTransferHoldLeft", 1.25f, 20.45f,
            RouteZ - 4.08f, 0.46f, 0.24f, 0.24f, checkCenterline: false);
        StaticBody3D transferRight = WallHold(section, provider, "OverhangTransferHoldRight", 1.82f, 20.78f,
            RouteZ - 3.99f, 0.46f, 0.24f, 0.24f, checkCenterline: false);
        transferLeft.SetMeta("climbing_corner_acquisition", true);
        transferRight.SetMeta("climbing_corner_acquisition", true);
        for (int i = 0; i < 4; i++)
        {
            float y = 18.15f + i * (step * 0.82f);
            float z = RouteZ - 5.0f + (y - 18.15f) * 0.268f;
            GuideBox(section, $"OverhangGuide{i + 1}", new Vector3(i % 2 == 0 ? 0.72f : -0.72f, y, z + 0.16f),
                new Vector3(0.48f, 0.08f, 0.14f), new Vector3(15f, 0f, 0f));
        }
        Sign(section, "06 // MODERATE OVERHANG", new Vector3(-3.8f, 19.3f, RouteZ - 3.6f));
    }

    private static void BuildCeilingSection(Node3D root, float step)
    {
        var section = Section(root, "Section7CeilingTraversal");
        // Leave a capsule-width service gap where the ceiling traversal exits
        // into the final wall.  The previous front edge overlapped the wall
        // backing, making a physically valid upward wall move impossible:
        // MoveAndSlide hit the slab underside on every W tick.
        // End the slab before the final-wall corridor.  Its front edge stays
        // reachable from the ceiling route, while the authored wall transfer
        // does not start with the capsule embedded beneath the slab.
        // The front edge is intentionally within ordinary shoulder reach of
        // the authored Section06 overhang exit.  This preserves a real
        // collision corridor while allowing the bounded semantic search to
        // discover the lower patch without camera-aim steering.
        // Raise the underside just above the Section06 crest.  The two
        // colliders remain physically separate, so the bounded shoulder ray
        // can see the lower patch instead of passing through the overhang's
        // top edge.  The 1.05 m vertical delta stays inside the ordinary
        // transfer reach and keeps W's positive overhang progress.
        // The neighboring patch is the front face on the same authored slab,
        // aligned with the ceiling frame's W tangent.  It is deliberately
        // close enough for an ordinary shoulder search from the Section06
        // approach; no reach override or target-specific steering is needed.
        var ceiling = Box(section, "CeilingTraversalSlab", new Vector3(0f, 21.85f, 8.0f), new Vector3(8.0f, 0.5f, 2.4f), Overhead);
        PrototypeGeometry.AddSupportSurface(ceiling, "section07:ceiling", new Vector3(0f, -0.25f, 0f), Vector3.Down);
        var sideProvider = PrototypeGeometry.AddSupportSurface(ceiling, "section07:side-face",
            new Vector3(0f, -0.20f, -1.2f), Vector3.Forward);
        ceiling.AddToGroup("climbable");
        // Continue the authored ceiling corridor toward the final wall.  The
        // primary slab remains the same-collider T2B face-transfer fixture;
        // this separate generic patch preserves a physical W route after that
        // transfer instead of leaving a gap before Section08.
        // Keep the continuation shape on the same StaticBody/RID.  This
        // avoids a hard collision seam while still publishing a distinct
        // semantic patch for the production resolver.
        var runShape = new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(8.0f, 0.5f, 3.3f) },
            Position = new Vector3(0f, 0f, -2.85f)
        };
        ceiling.AddChild(runShape);
        PrototypeGeometry.AddSupportSurface(ceiling, "section07:ceiling-run",
            // Advertise the continuation at the shared edge so ordinary
            // bounded acquisition can stage it before W carries the body
            // across the longer second shape.
            new Vector3(0f, -0.25f, -1.2f), Vector3.Down);
        for (int i = 0; i < 5; i++)
        {
            float z = RouteZ - 5.25f - i * Mathf.Min(step, 1f);
            PrototypeGeometry.VisualBox(section, $"CeilingGuide{i + 1}", new Vector3(i % 2 == 0 ? -0.62f : 0.62f, 21.57f, z),
                new Vector3(0.46f, 0.06f, 0.46f), RouteAccent, emissive: true);
        }
        Sign(section, "07 // CEILING\n5 TRANSFERS", new Vector3(3.7f, 21.3f, RouteZ - 7.2f));
    }

    private static void BuildFinalClimbSection(Node3D root, float step)
    {
        var section = Section(root, "Section8FinalClimb");
        // Keep the wall/holds one capsule-width clear of the ceiling slab's
        // front edge so the authored transfer can enter the vertical route.
        // Keep the authored wall within the ordinary shoulder reach at the
        // end of the ceiling run.  The transfer still crosses a real gap;
        // this is course authoring, not a resolver reach override.
        const float finalZ = RouteZ - 10.45f;
        var backing = Box(section, "FinalWallBacking", new Vector3(0f, 24.25f, finalZ), new Vector3(5.5f, 6.5f, 0.5f), Structure);
        var provider = PrototypeGeometry.AddSupportSurface(backing, "section08:final-wall", new Vector3(0f, 0f, 0.25f));
        // The physical wall is an authored semantic climbing patch in its own
        // right.  Holds remain useful anchors, but the collider that a normal
        // broad-phase query actually sees must resolve to the same provider.
        // This is intentionally explicit authoring, not a StaticBody fallback.
        backing.AddToGroup("climbable");
        PrototypeGeometry.LinkSupport(backing, provider);
        // The final run is intentionally usable by one attached hand while W
        // drives the body: each next alternating hold remains inside the
        // ordinary bounded hand reach before the current anchor's hard-reach
        // limit stops further upward travel.  This is authored route spacing,
        // not an acquisition reach override.
        // The generic backing patch is the authoritative climb surface.  Keep
        // decorative final holds shallow so the capsule can clear the wall
        // while W drives the production surface motor into the top-out edge.
        AddAlternatingWallHolds(section, provider, "Final", finalZ + 0.25f, 21.05f, 7, step, 0.50f, 0.05f);
        StaticBody3D finish = Box(section, "FinishPlatform", new Vector3(0f, 27.55f, finalZ - 1.7f), new Vector3(8f, 0.6f, 4f), Safe);
        var landing = new TopOutLandingSurface3D { Name = "TopOutLandingSurface", LandingContractId = "section08:finish-platform" };
        finish.AddChild(landing);
        finish.SetMeta("top_out_landing_provider_id", (long)landing.GetInstanceId());
        Sign(section, "FINISH / TOP", new Vector3(0f, 29.2f, RouteZ - 11.8f));
        Sign(section, "08 // FINAL CLIMB", new Vector3(-3.8f, 24.5f, RouteZ - 9.2f));
    }

    private static void BuildDebugAccess(Node3D root, float physicalReach, float transferStep)
    {
        var debug = Section(root, "DebugAccess");
        Sign(debug, "R6A // VERTICAL COURSE\nLMB LEFT / RMB RIGHT / WASD CLIMB\nF6 START / F7 MID / F10 CORNER / F9 CEILING / R RESPAWN",
            new Vector3(0f, 4.8f, RouteZ + 4.5f));
        Sign(debug, $"ROUTE STEP {transferStep:0.00} M / PHYSICAL REACH {physicalReach:0.00} M",
            new Vector3(0f, 2.8f, RouteZ + 4.45f));
        AddCheckpointMarker(debug, "Start", new Vector3(0f, 0.25f, RouteZ + 4.2f), "F6 // START");
        AddCheckpointMarker(debug, "MidCheckpoint", new Vector3(0f, 8.25f, RouteZ + 2.1f), "F7 // MID");
        AddCheckpointMarker(debug, "CornerCheckpoint", new Vector3(4.1f, 17.25f, RouteZ - 3.4f), "F10 // CORNER");
        AddCheckpointMarker(debug, "CeilingCheckpoint", new Vector3(0f, 18.85f, RouteZ - 7.6f), "F9 // CEILING");

        // A low guard rail makes the route silhouette obvious from the start and
        // keeps the service side visually distinct from climbable geometry.
        Box(debug, "RouteGuideLeft", new Vector3(-6f, 1f, RouteZ - 4f), new Vector3(0.3f, 2f, 24f), Hazard);
        Box(debug, "RouteGuideRight", new Vector3(6f, 1f, RouteZ - 4f), new Vector3(0.3f, 2f, 24f), Hazard);
    }

    private static Node3D Section(Node parent, string name)
    {
        var section = new Node3D { Name = name };
        parent.AddChild(section);
        return section;
    }

    private static StaticBody3D Box(Node parent, string name, Vector3 position, Vector3 size, Color color) =>
        PrototypeGeometry.StaticBox(parent, name, position, size, color);

    private static StaticBody3D ClimbableBox(Node parent, string name, Vector3 position, Vector3 size, Color color)
    {
        StaticBody3D body = Box(parent, name, position, size, color);
        body.AddToGroup("climbable");
        return body;
    }

    private static void AddAlternatingWallHolds(Node parent, ClimbingSupportSurface3D provider, string prefix, float wallFrontZ, float startY, int count,
        float step, float lateral, float width)
    {
        for (int i = 0; i < count; i++)
            WallHold(parent, provider, $"{prefix}Hold{i + 1}", i % 2 == 0 ? -lateral : lateral,
                startY + i * step, wallFrontZ, width, 0.24f, ShallowHoldDepth);
    }

    private static StaticBody3D WallHold(Node parent, ClimbingSupportSurface3D provider, string name, float x, float y, float wallFrontZ,
        float width, float height, float depth, bool checkCenterline = true)
    {
        StaticBody3D hold = ClimbableBox(parent, name, new Vector3(x, y, wallFrontZ + depth * 0.5f),
            new Vector3(width, height, depth), RouteAccent);
        hold.SetMeta("r6a_solid_hold", true);
        PrototypeGeometry.LinkSupport(hold, provider);
        hold.SetMeta("climbing_expected_support_id", provider.SupportId);
        hold.SetMeta("r6a_projection_depth", depth);
        if (checkCenterline)
            hold.SetMeta("r6a_centerline_clearance", Mathf.Abs(x) - width * 0.5f - PlayerRadius);
        return hold;
    }

    private static StaticBody3D SideWallHold(Node parent, ClimbingSupportSurface3D provider, string name, float wallFaceX, float y, float z,
        float depth, float height, float width)
    {
        if (Mathf.Abs(provider.LocalNormal.Z) > 0.5f)
        {
            float outwardZ = Mathf.Sign(provider.LocalNormal.Z);
            StaticBody3D frontHold = ClimbableBox(parent, name,
                new Vector3(wallFaceX, y, z + outwardZ * depth * 0.5f),
                new Vector3(width, height, depth), RouteAccent);
            frontHold.SetMeta("r6a_solid_hold", true);
            PrototypeGeometry.LinkSupport(frontHold, provider);
            frontHold.SetMeta("climbing_expected_support_id", provider.SupportId);
            frontHold.SetMeta("r6a_projection_depth", depth);
            return frontHold;
        }
        float outwardX = Mathf.Sign(provider.LocalNormal.X);
        if (Mathf.IsZeroApprox(outwardX)) outwardX = -1f;
        StaticBody3D hold = ClimbableBox(parent, name, new Vector3(wallFaceX + outwardX * depth * 0.5f, y, z),
            new Vector3(depth, height, width), RouteAccent);
        hold.SetMeta("r6a_solid_hold", true);
        PrototypeGeometry.LinkSupport(hold, provider);
        hold.SetMeta("climbing_expected_support_id", provider.SupportId);
        hold.SetMeta("r6a_projection_depth", depth);
        return hold;
    }

    private static void ValidateExplicitSupportBindings(Node3D root)
    {
        foreach (Node node in root.FindChildren("*", "StaticBody3D", true, false))
        {
            if (node is not StaticBody3D hold || !hold.IsInGroup("climbable") || !hold.HasMeta("r6a_solid_hold")) continue;
            if (!hold.HasMeta("climbing_support_provider_id"))
                throw new System.InvalidOperationException($"V2 course hold {hold.GetPath()} has no explicit support provider.");
            ulong providerId = (ulong)hold.GetMeta("climbing_support_provider_id").AsInt64();
            if (GodotObject.InstanceFromId(providerId) is not ClimbingSupportSurface3D provider || !provider.IsValid)
                throw new System.InvalidOperationException($"V2 course hold {hold.GetPath()} has an invalid support provider.");
            string expected = hold.GetMeta("climbing_expected_support_id").AsString();
            if (provider.SupportId != expected)
                throw new System.InvalidOperationException($"Cross-section support binding: {hold.GetPath()} expected {expected}, resolved {provider.SupportId}.");
            string sectionName = hold.GetParent().Name.ToString();
            int digitStart = "Section".Length;
            int digitCount = 0;
            while (digitStart + digitCount < sectionName.Length && char.IsDigit(sectionName[digitStart + digitCount])) digitCount++;
            string expectedPrefix = digitCount > 0 && int.TryParse(sectionName.Substring(digitStart, digitCount), out int number)
                ? $"section{number:00}:" : "section";
            if (!provider.SupportId.StartsWith(expectedPrefix, System.StringComparison.OrdinalIgnoreCase))
                throw new System.InvalidOperationException($"Cross-section support binding: {hold.GetPath()} -> {provider.ProviderIdentity}.");
        }
    }

    private static void GuideBox(Node parent, string name, Vector3 position, Vector3 size, Vector3 rotationDegrees)
    {
        MeshInstance3D guide = PrototypeGeometry.VisualBox(parent, name, position, size, RouteAccent, emissive: true);
        guide.RotationDegrees = rotationDegrees;
    }

    private static void AddCheckpointMarker(Node parent, string name, Vector3 position, string label)
    {
        PrototypeGeometry.VisualBox(parent, name, position, new Vector3(0.8f, 0.08f, 0.8f), Label, emissive: true);
        Sign(parent, label, position + new Vector3(0f, 0.8f, 0f));
    }

    private static void Sign(Node parent, string text, Vector3 position) => PrototypeGeometry.Sign(parent, text, position, Label);
}
