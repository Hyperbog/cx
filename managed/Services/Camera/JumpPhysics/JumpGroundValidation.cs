using System;
using System.Numerics;
using static CX.Services.Camera.JumpGroundAudit;

namespace CX.Services.Camera;

// Narrow exceptions to the old provenance rule, not a ray-driven movement motor.
internal static class JumpGroundValidation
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

    internal static Decision Classify(Vector3? before, Vector3 actual, Vector2 air,
        Vector2 support, float expected, float ground, float velocity, bool refused,
        bool missing, bool local, bool walkable, TerrainObservation hit)
    {
        if (!local || !walkable || !Candidate(before, actual, expected, ground, velocity, refused, missing) ||
            hit.Status != "walkmesh_hit" || hit.Scene == 0 || hit.Part < 0 || hit.Face < 0 ||
            !Finite(hit.Point) || !Finite(hit.Normal) || hit.Normal.Z < .68f ||
            MathF.Abs(hit.Normal.LengthSquared() - 1f) > .01f ||
            Vector2.DistanceSquared(XY(actual), XY(hit.Point)) > Match * Match ||
            !float.IsFinite(air.X) || !float.IsFinite(air.Y) ||
            !float.IsFinite(support.X) || !float.IsFinite(support.Y)) return Decision.Legacy;
        Vector3 pre = before!.Value;
        // A descending native contact already on the corroborated surface. Limit
        // the local XY step and require continuity with the old support height.
        if (missing && velocity < 0f && MathF.Abs(actual.Z - expected) <= Match &&
            MathF.Abs(actual.Z - hit.Point.Z) <= Match && MathF.Abs(actual.Z - ground) <= Match &&
            Vector2.DistanceSquared(XY(pre), XY(actual)) <= .05f * .05f &&
            Vector2.DistanceSquared(air, XY(actual)) <= .05f * .05f)
            return Decision.ConfirmContact;
        // No new position write, no new floor, no rejection override. Only
        // retain already known support at essentially the same XY.
        if (actual.Z - hit.Point.Z > .075f && MathF.Abs(ground - hit.Point.Z) <= Match &&
            Vector2.DistanceSquared(XY(pre), XY(actual)) <= Match * Match &&
            Vector2.DistanceSquared(air, XY(actual)) <= Match * Match &&
            JumpGroundProvenance.SameSupport(XY(actual), support))
            return Decision.RetainSupport;
        return Decision.Legacy;
    }
}
