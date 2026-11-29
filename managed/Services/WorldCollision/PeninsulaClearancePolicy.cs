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

    internal static bool RootNear(Vector3 point) =>
        float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z) &&
        point.X >= EdgeMinX + Support && point.X <= EdgeMaxX - Support &&
        point.Y >= FaceY - .1f && point.Y <= FaceY + 1.25f &&
        MathF.Abs(point.Z - FloorZ) <= FloorTolerance;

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
