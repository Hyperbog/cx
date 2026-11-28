using System;
using System.Numerics;
using static CX.Services.Camera.JumpGroundAudit;

namespace CX.Services.Camera;

// Narrow exceptions to the old provenance rule, not a ray-driven movement motor.
internal static partial class JumpGroundValidation
{
    internal enum Decision { Legacy, RetainSupport, ConfirmContact }
    private const float Match = .001f, Echo = .025f;
    private static bool Finite(Vector3 p) => float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z);
    private static Vector2 XY(Vector3 p) => new(p.X, p.Y);

    internal static bool Candidate(Vector3? before, Vector3 actual, float expected,
        float ground, float velocity, bool refused, bool missing)
        => !refused && before is { } pre && Finite(pre) && Finite(actual) &&
           float.IsFinite(expected) && float.IsFinite(ground) && float.IsFinite(velocity) &&
           MathF.Abs(pre.Z - expected) <= Match &&
           MathF.Abs(actual.Z - expected) <= Echo &&
           (missing && velocity < 0f && MathF.Abs(actual.Z - expected) <= Match ||
            actual.Z - ground > .075f);

    private static bool ValidFace(TerrainObservation hit) =>
        hit.Status == "walkmesh_hit" && hit.Scene != 0 && hit.Part >= 0 && hit.Face >= 0 &&
        hit.Surface >= 0 && Finite(hit.Point) && Finite(hit.Normal) && hit.Normal.Z >= .68f &&
        MathF.Abs(hit.Normal.LengthSquared() - 1f) <= .01f;

    private static bool SameFace(TerrainObservation a, TerrainObservation b) =>
        ValidFace(a) && ValidFace(b) && a.Scene == b.Scene && a.Part == b.Part &&
        a.Face == b.Face && a.Surface == b.Surface;

    // Both endpoints must lie on the same walkable triangle. A triangle is
    // convex, so this short segment cannot cross a hole, stair or stacked face.
    private static bool Continuous(Vector2 support, float ground, TerrainObservation prior,
        TerrainObservation hit)
    {
        if (!SameFace(prior, hit) ||
            Vector2.DistanceSquared(XY(prior.Point), support) > Match * Match ||
            MathF.Abs(prior.Point.Z - ground) > Match) return false;

        Vector2 travel = XY(hit.Point) - support;
        if (travel.LengthSquared() > .05f * .05f) return false;
        float dz = -Vector2.Dot(XY(hit.Normal), travel) / hit.Normal.Z;
        return MathF.Abs(hit.Point.Z - (ground + dz)) <= Match;
    }

    internal static bool UnsettledRetry(Vector3 actor, TerrainObservation aborted, TerrainObservation now)
        => Finite(actor) && SameFace(aborted, now) &&
           Vector2.DistanceSquared(XY(actor), XY(now.Point)) <= Match * Match &&
           actor.Z - now.Point.Z > .025f;

    internal static Decision Classify(Vector3? before, Vector3 actual, Vector2 air,
        Vector2 support, float expected, float ground, float velocity, bool refused,
        bool missing, bool local, bool walkable, TerrainObservation hit, TerrainObservation prior = default)
    {
        if (!local || !walkable || !Candidate(before, actual, expected, ground, velocity, refused, missing) ||
            !ValidFace(hit) ||
            Vector2.DistanceSquared(XY(actual), XY(hit.Point)) > Match * Match ||
            !float.IsFinite(air.X) || !float.IsFinite(air.Y) ||
            !float.IsFinite(support.X) || !float.IsFinite(support.Y)) return Decision.Legacy;
        bool continuous = Continuous(support, ground, prior, hit);
        Vector3 pre = before!.Value;
        // A descending native contact already on the corroborated surface. Limit
        // the local XY step and require continuity with the old support height.
        if (missing && velocity < 0f && MathF.Abs(actual.Z - expected) <= Match &&
            MathF.Abs(actual.Z - hit.Point.Z) <= Match && (MathF.Abs(actual.Z - ground) <= Match || continuous) &&
            Vector2.DistanceSquared(XY(pre), XY(actual)) <= .05f * .05f &&
            Vector2.DistanceSquared(air, XY(actual)) <= .05f * .05f)
            return Decision.ConfirmContact;
        // No new position write, no new floor, no rejection override. Only
        // retain the previous height over a short, corroborated flat segment.
        if (actual.Z - hit.Point.Z > .075f && MathF.Abs(ground - hit.Point.Z) <= Match &&
            Vector2.DistanceSquared(XY(pre), XY(actual)) <= Match * Match &&
            Vector2.DistanceSquared(air, XY(actual)) <= Match * Match &&
            (JumpGroundProvenance.SameSupport(XY(actual), support) || continuous))
            return Decision.RetainSupport;
        return Decision.Legacy;
    }
}
