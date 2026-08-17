using Godot;
using System;

namespace Ascend.Player;

public interface IClimbingSupportProvider
{
    string SupportId { get; }
    string PatchId { get; }
    Vector3 WorldPoint { get; }
    Vector3 WorldNormal { get; }
    string ProviderIdentity { get; }
    bool IsValid { get; }
}

/// Explicit, world-space backing plane owned by a climbable surface.
public partial class ClimbingSupportSurface3D : Node3D, IClimbingSupportProvider
{
    [Export] public string SupportId { get; set; } = "support";
    [Export] public string PatchId { get; set; } = "patch";
    [Export] public Vector3 LocalPoint { get; set; } = Vector3.Zero;
    [Export] public Vector3 LocalNormal { get; set; } = Vector3.Back;

    public Vector3 WorldPoint => IsInsideTree() ? GlobalTransform * LocalPoint : GlobalPosition;
    public Vector3 WorldNormal
    {
        get
        {
            Vector3 n = GlobalBasis * LocalNormal;
            return n.IsFinite() && n.LengthSquared() > 0.000001f ? n.Normalized() : Vector3.Zero;
        }
    }
    public string ProviderIdentity => GetPath().ToString();
    public bool IsValid => !string.IsNullOrWhiteSpace(SupportId)
        && !string.IsNullOrWhiteSpace(PatchId)
        && WorldPoint.IsFinite() && WorldNormal.IsFinite() && WorldNormal.LengthSquared() > 0.999f;
}

public interface ITopOutLandingProvider
{
    string LandingContractId { get; }
    string ProviderIdentity { get; }
    bool IsValid { get; }
}

/// Explicit typed landing contract. A top-out may only settle on a surface
/// carrying this component; climbable-group membership is not sufficient.
public partial class TopOutLandingSurface3D : Node3D, ITopOutLandingProvider
{
    [Export] public string LandingContractId { get; set; } = "landing";
    public string ProviderIdentity => GetPath().ToString();
    public bool IsValid => !string.IsNullOrWhiteSpace(LandingContractId) && IsInsideTree();
}

public readonly struct TopOutLandingContract
{
    public string ContractId { get; }
    public string ProviderIdentity { get; }
    public bool IsValid { get; }
    public TopOutLandingContract(string id, string provider, bool valid)
    { ContractId = id; ProviderIdentity = provider; IsValid = valid; }
    public static TopOutLandingContract Invalid => new("none", "none", false);
}

public static class TopOutLandingResolver
{
    public static TopOutLandingContract Resolve(CollisionObject3D? collider)
    {
        if (collider is null) return TopOutLandingContract.Invalid;
        if (collider.HasMeta("top_out_landing_provider_id"))
        {
            ulong id = (ulong)collider.GetMeta("top_out_landing_provider_id").AsInt64();
            if (GodotObject.InstanceFromId(id) is ITopOutLandingProvider linked && linked.IsValid)
                return new(linked.LandingContractId, linked.ProviderIdentity, true);
        }
        if (collider is ITopOutLandingProvider direct && direct.IsValid)
            return new(direct.LandingContractId, direct.ProviderIdentity, true);
        foreach (Node child in collider.GetChildren())
            if (child is ITopOutLandingProvider nested && nested.IsValid)
                return new(nested.LandingContractId, nested.ProviderIdentity, true);
        return TopOutLandingContract.Invalid;
    }
}

public readonly struct ClimbingSupportPlane
{
    public string SupportId { get; }
    public string PatchId { get; }
    public Vector3 WorldPoint { get; }
    public Vector3 WorldNormal { get; }
    public string Source { get; }
    public string ProviderIdentity { get; }
    public bool IsValid { get; }
    public bool LegacyFallbackUsed => Source == "legacy-fallback";

    public ClimbingSupportPlane(string id, string patch, Vector3 point, Vector3 normal, string source, string provider, bool valid)
    {
        SupportId = id; PatchId = patch; WorldPoint = point; WorldNormal = normal; Source = source;
        ProviderIdentity = provider; IsValid = valid;
    }
    public static ClimbingSupportPlane Invalid(string reason = "unresolved") =>
        new(reason, reason, Vector3.Zero, Vector3.Zero, reason, "none", false);
    public string SemanticId => $"{SupportId}|{PatchId}";
}

public static class ClimbingSupportResolver
{
    public static int ExplicitResolveCount { get; private set; }
    public static int DirectProviderCount { get; private set; }
    public static int LegacyFallbackCount { get; private set; }
    public static int UnresolvedCount { get; private set; }
    public static void ResetDiagnostics() => (ExplicitResolveCount, DirectProviderCount, LegacyFallbackCount, UnresolvedCount) = (0, 0, 0, 0);
    public static ClimbingSupportPlane Resolve(CollisionObject3D? grabbed, Vector3 anchor, bool allowLegacyFallback = false)
        => Resolve(grabbed, anchor, Vector3.Zero, allowLegacyFallback);

    public static ClimbingSupportPlane Resolve(CollisionObject3D? grabbed, Vector3 anchor, Vector3 preferredNormal,
        bool allowLegacyFallback = false)
    {
        if (grabbed is null) { UnresolvedCount++; return ClimbingSupportPlane.Invalid("unresolved:no-collider"); }
        // 1. Provider explicitly linked by the hold builder.
        if (grabbed.HasMeta("climbing_support_provider_id"))
        {
            ulong id = (ulong)grabbed.GetMeta("climbing_support_provider_id").AsInt64();
            if (GodotObject.InstanceFromId(id) is IClimbingSupportProvider linked && linked.IsValid)
            { ExplicitResolveCount++; return From(linked, "explicit-provider"); }
        }
        // 2. The grabbed collider itself or a typed child provider.
        if (grabbed is IClimbingSupportProvider direct && direct.IsValid)
            { DirectProviderCount++; return From(direct, "grabbed-provider"); }
        IClimbingSupportProvider[] nestedProviders = Providers(grabbed);
        if (nestedProviders.Length > 0)
        {
            DirectProviderCount++;
            return From(Choose(nestedProviders, anchor, preferredNormal), "grabbed-provider");
        }
        // 3. Direct climb surfaces may carry the component as a child.
        if (grabbed.IsInGroup("climbable"))
            if (nestedProviders.Length > 0)
            { DirectProviderCount++; return From(Choose(nestedProviders, anchor, preferredNormal), "direct-surface"); }
        // 4. Legacy is deliberately bounded and non-authoritative.
        _ = anchor;
        if (allowLegacyFallback) LegacyFallbackCount++;
        UnresolvedCount++;
        return ClimbingSupportPlane.Invalid("unresolved:no-explicit-provider");
    }

    public static IClimbingSupportProvider[] GetProviders(CollisionObject3D? collider) => Providers(collider);

    private static IClimbingSupportProvider[] Providers(CollisionObject3D? collider)
    {
        if (collider is null) return System.Array.Empty<IClimbingSupportProvider>();
        var result = new System.Collections.Generic.List<IClimbingSupportProvider>();
        foreach (Node child in collider.GetChildren())
            if (child is IClimbingSupportProvider provider && provider.IsValid) result.Add(provider);
        return result.ToArray();
    }

    private static IClimbingSupportProvider Choose(IClimbingSupportProvider[] providers, Vector3 anchor, Vector3 preferredNormal)
    {
        IClimbingSupportProvider best = providers[0];
        float bestScore = float.PositiveInfinity;
        Vector3 wanted = preferredNormal.LengthSquared() > 0.0001f ? preferredNormal.Normalized() : Vector3.Zero;
        foreach (IClimbingSupportProvider provider in providers)
        {
            float planeDistance = Mathf.Abs((anchor - provider.WorldPoint).Dot(provider.WorldNormal));
            float normalPenalty = wanted == Vector3.Zero ? 0f : (1f - Mathf.Clamp(wanted.Dot(provider.WorldNormal), -1f, 1f)) * 0.25f;
            float score = planeDistance + normalPenalty;
            if (score < bestScore) { bestScore = score; best = provider; }
        }
        return best;
    }

    private static ClimbingSupportPlane From(IClimbingSupportProvider p, string source) =>
        new(p.SupportId, p.PatchId, p.WorldPoint, p.WorldNormal, source, p.ProviderIdentity, p.IsValid);

    public static bool SamePatch(ClimbingSupportPlane left, ClimbingSupportPlane right)
    {
        if (!left.IsValid || !right.IsValid
            || left.SupportId != right.SupportId || left.PatchId != right.PatchId)
            return false;
        Vector3 a = left.WorldNormal.Normalized();
        Vector3 b = right.WorldNormal.Normalized();
        return a.LengthSquared() < 0.0001f || b.LengthSquared() < 0.0001f || a.Dot(b) >= 0.995f;
    }
}

internal static class SupportVectorExtensions
{
    public static bool IsFinite(this Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
