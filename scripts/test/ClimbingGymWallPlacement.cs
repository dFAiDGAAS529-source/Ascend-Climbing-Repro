using Godot;

namespace Ascend.Test;

/// <summary>
/// Placement helper for R4B gym walls. A wall is an upright BoxShape3D rotated
/// only about world X by <paramref name="rotationXDegrees"/>; the slab's +Z face is the
/// grab face. All anchor/sample points are derived from that single box transform,
/// so tests and visuals can never disagree about where the climbable face is.
/// </summary>
public static class ClimbingGymWallPlacement
{
    public const float Thickness = 0.5f;
    public const float HalfThickness = Thickness * 0.5f;

    public static StaticBody3D Create(Node parent, string name, Vector3 center, Vector2 size,
        float rotationXDegrees, Color color, bool climbable = true)
    {
        var body = new StaticBody3D
        {
            Name = name,
            Position = center,
            RotationDegrees = new Vector3(rotationXDegrees, 0f, 0f),
            CollisionLayer = 1,
            CollisionMask = 0
        };
        var collision = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(size.X, size.Y, Thickness) } };
        var mesh = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(size.X, size.Y, Thickness) },
            MaterialOverride = Ascend.Debugging.PrototypeGeometry.Material(color),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        body.AddChild(collision);
        body.AddChild(mesh);
        if (climbable) body.AddToGroup("climbable");
        parent.AddChild(body);
        return body;
    }

    /// <summary>World-space normal of the slab's +Z (grab) face after the X-rotation.</summary>
    public static Vector3 FrontNormal(float rotationXDegrees)
    {
        Vector3 local = Vector3.Forward; // +Z of the slab
        return new Basis(Vector3.Right, Mathf.DegToRad(rotationXDegrees)) * local;
    }

    /// <summary>
    /// World-space centre of the +Z face given the wall's pivot centre, height, and
    /// rotation. Equivalent to <c>wall.ToGlobal(new Vector3(0, 0, HalfThickness))</c>
    /// computed from the analytic basis so it works before the node enters the tree.
    /// </summary>
    public static Vector3 FrontFaceCenter(Vector3 center, float rotationXDegrees) =>
        center + FrontNormal(rotationXDegrees) * HalfThickness;

    /// <summary>
    /// The world's "up the wall" direction on the face: local +Y after the X-rotation.
    /// Valid for any pitch; used to lay out anchor ladders that lie exactly on the face.
    /// </summary>
    public static Vector3 FaceUp(float rotationXDegrees) =>
        new Basis(Vector3.Right, Mathf.DegToRad(rotationXDegrees)) * Vector3.Up;

    /// <summary>Point on the +Z face: faceCentre plus vertical/horizontal offsets in face space.</summary>
    public static Vector3 FacePoint(Vector3 center, float rotationXDegrees, float vertical, float lateral = 0f)
    {
        var basis = new Basis(Vector3.Right, Mathf.DegToRad(rotationXDegrees));
        return FrontFaceCenter(center, rotationXDegrees)
            + basis * Vector3.Up * vertical
            + basis * Vector3.Right * lateral;
    }
}
