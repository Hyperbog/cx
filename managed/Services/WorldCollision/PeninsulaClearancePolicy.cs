#if CX_CLEARANCE_PREVIEW
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Trial inputs for the measured human pose and one attested section of Line131.
internal static class PeninsulaClearancePolicy
{
    internal const float FaceY = 44f, FloorZ = 4.2f;
    internal const float EdgeMinX = 140f, EdgeMaxX = 143.22f;
    internal const float Support = .51f;
    internal const float GeometryTolerance = .002f;
    private const float FloorTolerance = .02f;

    internal static bool RootNear(Vector3 point) => point.Y <= FaceY + 1.25f && InTrialApproach(point);

    internal static bool InTrialApproach(Vector3 point) =>
        float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z) &&
        point.X >= EdgeMinX + Support && point.X <= EdgeMaxX - Support &&
        point.Y >= FaceY - .1f && point.Y <= FaceY + 2.25f &&
        OnTrialFloor(point.Z);

    internal static bool Blocks(Vector3 root, Vector3 desired, Vector2 travel)
    {
        if (!RootNear(root) || !RootNear(desired) || !float.IsFinite(travel.X) ||
            !float.IsFinite(travel.Y) || travel.Y >= 0f) return false;
        float start = MathF.Min(root.Y, desired.Y) - FaceY - Support;
        float end = start + travel.Y;
        if (end >= MathF.Min(0f, start)) return false;

        // Restrict the trial to the interior. At entry to the clearance band
        // both roots must project away from the finite span's endcaps.
        float t = start <= 0f ? 0f : start / -travel.Y;
        return InsideSpan(root.X + t * travel.X) && InsideSpan(desired.X + t * travel.X);
    }

    private static bool InsideSpan(float x) => x >= EdgeMinX + Support && x <= EdgeMaxX - Support;

    // Callers must first attest the actor, floor and edge for this session. Check
    // both origins so an older native path start cannot hide a new overlap.
    internal static bool BlocksCandidate(Vector3 actual, Vector3 pathStart, Vector3 endpoint)
    {
        if (!InTrialApproach(actual) || !InTrialApproach(pathStart) ||
            !float.IsFinite(endpoint.X) || !float.IsFinite(endpoint.Y) || !OnTrialFloor(endpoint.Z)) return false;

        float limit = MathF.Min(actual.Y, FaceY + Support);
        return CrossesClearance(actual, endpoint, limit) || CrossesClearance(pathStart, endpoint, limit);
    }

    internal static Vector3 LimitPrediction(Vector3 actual, Vector3 pathStart, Vector3 endpoint)
    {
        if (BlocksCandidate(actual, pathStart, endpoint)) endpoint.Y = MathF.Min(actual.Y, FaceY + Support);
        return endpoint;
    }

    internal static bool MatchesArea(uint host, uint client, uint serverIdBit) =>
        host != 0 && host != 0x7f000000 && (host & serverIdBit) == 0 && client == (host | serverIdBit);

    private static bool OnTrialFloor(float z) => MathF.Abs(z - FloorZ) <= FloorTolerance;

    private static bool CrossesClearance(Vector3 start, Vector3 end, float limit)
    {
        limit = MathF.Min(start.Y, limit);
        if (end.Y >= limit) return false;

        double t = ((double)start.Y - limit) / ((double)start.Y - end.Y);
        double x = start.X + t * ((double)end.X - start.X);
        return x >= EdgeMinX + Support && x <= EdgeMaxX - Support;
    }

    internal static bool ExpectedEdge(Vector3 a, Vector3 b, Vector3 walkThird, Vector3 wallThird)
    {
        if (a.X > b.X) (a, b) = (b, a);
        var start = new Vector3(EdgeMinX, FaceY, FloorZ);
        var end = new Vector3(EdgeMaxX, FaceY, FloorZ);
        const float tol = GeometryTolerance;
        return Vector3.DistanceSquared(a, start) <= tol * tol && Vector3.DistanceSquared(b, end) <= tol * tol &&
            MathF.Abs(walkThird.Z - FloorZ) <= tol && walkThird.Y > FaceY + tol &&
            MathF.Abs(wallThird.Y - FaceY) <= tol && MathF.Abs(wallThird.Z - FloorZ) > tol;
    }
}
#endif
