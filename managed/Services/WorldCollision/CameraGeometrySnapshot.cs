#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

[Flags]
internal enum GeometryGap
{
    None = 0, SceneInventory = 1, DrawBounds = 2, Material = 4,
    Dynamic = 8, Transform = 16, Budget = 32, Malformed = 64
}

// A scene handle includes its generation. Session/revision are assigned by the
// future game-thread producer, never inferred from an object's slot or position.
internal readonly record struct GeometryRevision(ulong Session, uint Scene, ulong Revision);
internal enum GeometrySweepKind { Unknown, Clear, Impact, InitialContact }
internal enum GeometrySweepReason { None, Incomplete, Stale, OutsideCoverage, InvalidInput, InvalidTriangle }
internal readonly record struct GeometrySweep(GeometrySweepKind Kind, double Fraction,
    GeometrySweepReason Reason = GeometrySweepReason.None);

/// <summary>Immutable candidate geometry for one certified scene region and interval.
/// This is not a movement permit. A producer must independently establish every
/// coverage obligation, including dynamic geometry for the whole interval.
/// No historical camera side or native pointer enters the query.</summary>
internal sealed class CameraGeometrySnapshot
{
    internal const int MaxTriangles = 8192;
    internal GeometryRevision Revision { get; }
    internal GeometryGap Gaps { get; }
    private readonly long _from, _until;
    private readonly Vector3 _lo, _hi;
    private readonly MotionTriangle[] _triangles;

    private CameraGeometrySnapshot(GeometryRevision revision, long from, long until,
        Vector3 lo, Vector3 hi, MotionTriangle[] triangles, GeometryGap gaps)
    {
        Revision = revision; _from = from; _until = until;
        _lo = lo; _hi = hi; _triangles = triangles; Gaps = gaps;
    }

    private static bool Ordered(Vector3 lo, Vector3 hi) =>
        FiniteWallFace.Finite(lo) && FiniteWallFace.Finite(hi) &&
        lo.X <= hi.X && lo.Y <= hi.Y && lo.Z <= hi.Z;

    // Gaps are evidence, not a request to ignore a category. Unknown flags
    // also remain incomplete. Take ownership by copying, not by storing a span.
    internal static CameraGeometrySnapshot? Create(GeometryRevision revision,
        long from, long until, Vector3 lo, Vector3 hi,
        ReadOnlySpan<MotionTriangle> triangles, GeometryGap gaps)
    {
        if (revision.Session == 0 || revision.Scene == 0 || revision.Revision == 0 ||
            from < 0 || until <= from || !Ordered(lo, hi)) return null;
        if (triangles.Length > MaxTriangles)
            return new(revision, from, until, lo, hi, Array.Empty<MotionTriangle>(), gaps | GeometryGap.Budget);
        var owned = triangles.ToArray();
        foreach (var t in owned)
        {
            if (!FiniteWallFace.Finite(t.A) || !FiniteWallFace.Finite(t.B) ||
                !FiniteWallFace.Finite(t.C))
                gaps |= GeometryGap.Malformed;
        }
        return new(revision, from, until, lo, hi, owned, gaps);
    }

    private static GeometrySweep Unknown(GeometrySweepReason why)
        => new(GeometrySweepKind.Unknown, double.NaN, why);

    // Coverage checks use double world coordinates, including the complete
    // rotational reserve and the sphere kernel's numerical expansion. Both
    // endpoints plus radius enclose the entire straight swept capsule.
    private bool Covers(Vector3 a, Vector3 b, double r)
    {
        double pad = Math.BitIncrement(r + CameraSphere.NumericalPadding);
        return Math.BitDecrement(Math.Min((double)a.X,b.X)-pad) >= _lo.X &&
            Math.BitDecrement(Math.Min((double)a.Y,b.Y)-pad) >= _lo.Y &&
            Math.BitDecrement(Math.Min((double)a.Z,b.Z)-pad) >= _lo.Z &&
            Math.BitIncrement(Math.Max((double)a.X,b.X)+pad) <= _hi.X &&
            Math.BitIncrement(Math.Max((double)a.Y,b.Y)+pad) <= _hi.Y &&
            Math.BitIncrement(Math.Max((double)a.Z,b.Z)+pad) <= _hi.Z;
    }

    // The caller supplies the current revision and the entire planned interval,
    // not just the time at which the query begins. Until is exclusive.
    internal GeometrySweep Sweep(GeometryRevision current, long begin, long end,
        Vector3 start, Vector3 finish, double radius)
    {
        if (current != Revision || begin < _from || end < begin || end >= _until)
            return Unknown(GeometrySweepReason.Stale);
        if (Gaps != GeometryGap.None) return Unknown(GeometrySweepReason.Incomplete);
        if (!FiniteWallFace.Finite(start) || !FiniteWallFace.Finite(finish) ||
            !double.IsFinite(radius) || radius <= 0 || radius > float.MaxValue)
            return Unknown(GeometrySweepReason.InvalidInput);
        if (!Covers(start, finish, radius)) return Unknown(GeometrySweepReason.OutsideCoverage);

        // Deliberately no picking-grid or secondary broadphase dependency in
        // this reference query. Check every captured triangle, even after a hit:
        // an invalid triangle elsewhere must not turn into a certified result.
        double first = 1;
        bool impact = false, initial = false;
        foreach (var t in _triangles)
        {
            var hit = CameraSphere.Sweep(start, finish, radius, t, out double at);
            if (hit == EnvelopeContact.Invalid) return Unknown(GeometrySweepReason.InvalidTriangle);
            if (hit == EnvelopeContact.InitialContact) initial = true;
            if (hit == EnvelopeContact.Impact) { impact = true; first = Math.Min(first, at); }
        }
        return initial ? new(GeometrySweepKind.InitialContact, 0) :
            impact ? new(GeometrySweepKind.Impact, first) : new(GeometrySweepKind.Clear, 1);
    }
}
#endif
