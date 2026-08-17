using Godot;
using Ascend.Player;

namespace Ascend.Debugging;

public static class PrototypeGeometry
{
    public static StandardMaterial3D Material(Color color, bool emissive = false)
    {
        var material = new StandardMaterial3D
        {
            AlbedoColor = color,
            Metallic = 0.35f,
            Roughness = 0.72f
        };
        if (emissive)
        {
            material.EmissionEnabled = true;
            material.Emission = color;
            material.EmissionEnergyMultiplier = 2.2f;
        }
        return material;
    }

    public static StaticBody3D StaticBox(Node parent, string name, Vector3 position, Vector3 size, Color color, uint layer = 1)
    {
        var body = new StaticBody3D { Name = name, Position = position, CollisionLayer = layer, CollisionMask = 0 };
        var collision = new CollisionShape3D { Shape = new BoxShape3D { Size = size } };
        var mesh = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = Material(color),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        body.AddChild(collision);
        body.AddChild(mesh);
        parent.AddChild(body);
        return body;
    }

    public static ClimbingSupportSurface3D AddSupportSurface(StaticBody3D body, string supportId,
        Vector3 localPoint, Vector3 localNormal = default)
    {
        var provider = new ClimbingSupportSurface3D
        {
            Name = "ClimbingSupportSurface",
            SupportId = supportId,
            PatchId = supportId,
            LocalPoint = localPoint,
            LocalNormal = localNormal == Vector3.Zero ? Vector3.Back : localNormal
        };
        body.AddChild(provider);
        return provider;
    }

    public static void LinkSupport(Node hold, ClimbingSupportSurface3D provider) =>
        hold.SetMeta("climbing_support_provider_id", (long)provider.GetInstanceId());

    public static MeshInstance3D VisualBox(Node parent, string name, Vector3 position, Vector3 size, Color color, bool emissive = false)
    {
        var mesh = new MeshInstance3D
        {
            Name = name,
            Position = position,
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = Material(color, emissive)
        };
        parent.AddChild(mesh);
        return mesh;
    }

    public static Label3D Sign(Node parent, string text, Vector3 position, Color color)
    {
        var label = new Label3D
        {
            Text = text,
            Position = position,
            FontSize = 48,
            Modulate = color,
            OutlineSize = 8,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true
        };
        parent.AddChild(label);
        return label;
    }

    public static void AddWorldEnvironment(Node parent, Color ambient, Color fog)
    {
        var environment = new Environment
        {
            BackgroundMode = Environment.BGMode.Color,
            BackgroundColor = new Color(0.008f, 0.012f, 0.02f),
            AmbientLightSource = Environment.AmbientSource.Color,
            AmbientLightColor = ambient,
            AmbientLightEnergy = 0.65f,
            FogEnabled = true,
            FogLightColor = fog,
            FogDensity = 0.018f
        };
        parent.AddChild(new WorldEnvironment { Environment = environment });
        var light = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-52, -28, 0),
            LightColor = new Color(0.72f, 0.83f, 1f),
            LightEnergy = 1.3f,
            ShadowEnabled = true
        };
        parent.AddChild(light);
    }
}

