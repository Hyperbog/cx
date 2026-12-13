#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal enum EnvelopeContact { Invalid, Clear, InitialContact, Impact }
internal enum ContactDirection { Unknown, Inward, Tangent, Retreat }

// A finite convex pyramid: the actual camera eye and the four ordered near-plane
// corners. No character, equipment, appearance or tileset dimensions enter here.
// All narrow-phase operations are engine-free and allocate no managed memory.
internal readonly partial struct CameraEnvelope
{
    private readonly Vector3 _eye, _a, _b, _c, _d;
    private const float AxisTolerance = 1e-7f;
    private const float ShapeTolerance = 1e-5f;

    private CameraEnvelope(Vector3 eye, ReadOnlySpan<Vector3> q)
    {
        _eye = eye; _a = q[0]; _b = q[1]; _c = q[2]; _d = q[3];
    }

    internal static bool TryCreate(Vector3 eye, ReadOnlySpan<Vector3> near, out CameraEnvelope envelope)
    {
        envelope = default;
        if (near.Length != 4 || !FiniteWallFace.Finite(eye)) return false;
        Span<Vector3> offsets = stackalloc Vector3[4];
        for (int i=0;i<4;i++) offsets[i]=near[i]-eye;
        return TryCreateRelative(eye,offsets,out envelope);
    }

    // The world camera's view is affine: translation(-eye) followed by
    // orientation and viewport scales. Remove that large translation BEFORE
    // inversion, retaining the complete linear transform and GL projection.
    internal static bool TryProjected(Vector3 eye, Matrix4x4 view, Matrix4x4 projection,
        out CameraEnvelope envelope)
        => TryProjectedDepth(eye,view,projection,-1f,out envelope);

    // WorldDepth.Fold produces reversed [0,1] clip depth: near=1.
    // Refuse other projection families rather than guessing their convention.
    internal static bool TryProjectedReversedZ(Vector3 eye,Matrix4x4 view,Matrix4x4 projection,
        out CameraEnvelope envelope)
    {
        envelope=default;
        if(projection.M34!=-1f||projection.M44!=0f||projection.M14!=0f||projection.M24!=0f||
            projection.M13!=0f||projection.M23!=0f||!(projection.M33>=0f)||!(projection.M43>0f))
            return false;
        return TryProjectedDepth(eye,view,projection,1f,out envelope);
    }
    private static bool TryProjectedDepth(Vector3 eye,Matrix4x4 view,Matrix4x4 projection,float depth,
        out CameraEnvelope envelope)
    {
        envelope=default;
        if (!FiniteWallFace.Finite(eye) || view.M14!=0f || view.M24!=0f ||
            view.M34!=0f || view.M44!=1f) return false;
        Vector3 origin=Vector3.Transform(eye,view);
        if (!FiniteWallFace.Finite(origin) || origin.LengthSquared()>1e-6f) return false;
        view.Translation=Vector3.Zero;
        Span<Vector3> offsets=stackalloc Vector3[4];
        return FiniteWallFace.NearQuad(view*projection,depth,offsets) &&
            TryCreateRelative(eye,offsets,out envelope);
    }

    private static bool TryCreateRelative(Vector3 eye, ReadOnlySpan<Vector3> near, out CameraEnvelope envelope)
    {
        envelope=default;
        if (!FiniteWallFace.Finite(eye) || near.Length!=4) return false;
        foreach (Vector3 p in near)
            if (!FiniteWallFace.Finite(p) || !FiniteWallFace.Finite(eye+p)) return false;
        Vector3 n = Vector3.Cross(near[1] - near[0], near[3] - near[0]);
        float length = n.Length();
        if (!float.IsFinite(length) || length <= AxisTolerance) return false;
        n /= length;
        if (MathF.Abs(Vector3.Dot(near[2] - near[0], n)) > ShapeTolerance ||
            MathF.Abs(Vector3.Dot(near[0], n)) <= ShapeTolerance) return false;
        // The near quad must be planar, convex and ordered around its perimeter.
        for (int i = 0; i < 4; i++)
        {
            Vector3 e = near[(i + 1) % 4] - near[i];
            Vector3 f = near[(i + 2) % 4] - near[(i + 1) % 4];
            if (!(Vector3.Dot(Vector3.Cross(e, f), n) > AxisTolerance)) return false;
        }
        envelope = new(eye, near);
        return true;
    }

    private bool Valid => FiniteWallFace.Finite(_eye) && _a != _b && _a != _d;

    private void Vertices(Span<Vector3> p)
    {
        p[0] = Vector3.Zero; p[1] = _a; p[2] = _b; p[3] = _c; p[4] = _d;
    }

    internal bool TryTranslate(Vector3 offset, out CameraEnvelope translated)
    {
        translated = default;
        if (!Valid || !FiniteWallFace.Finite(offset)) return false;
        Vector3 eye = _eye+offset;
        if (!FiniteWallFace.Finite(eye)) return false;
        Span<Vector3> q = stackalloc Vector3[4] { _a, _b, _c, _d };
        translated = new(eye,q);
        return true;
    }

    // Swept world AABB for a spatial-index query, not a collision shape.
    internal bool TrySweptBounds(Vector3 delta, out Vector3 lo, out Vector3 hi)
    {
        lo = hi = default;
        if (!Valid || !FiniteWallFace.Finite(delta)) return false;
        Span<Vector3> p = stackalloc Vector3[5];
        Vertices(p);
        lo = hi = p[0];
        foreach (Vector3 v in p)
        {
            lo = Vector3.Min(lo, v);
            hi = Vector3.Max(hi, v);
        }
        lo += _eye + Vector3.Min(Vector3.Zero, delta);
        hi += _eye + Vector3.Max(Vector3.Zero, delta);
        return FiniteWallFace.Finite(lo) && FiniteWallFace.Finite(hi);
    }

    // Bridge between sampled poses. Exact for a fixed shape translated along
    // the eye segment; otherwise a conservative box enclosing a swept eye
    // sphere with the largest endpoint corner reach. The latter can refuse a
    // safe turn, but must not be treated as a precise rotational sweep.
    internal bool TryBridgeBounds(in CameraEnvelope next, out Vector3 delta,
        out Vector3 lo,out Vector3 hi,out bool fixedShape)
    {
        delta=next._eye-_eye; lo=hi=default;
        fixedShape=_a==next._a && _b==next._b && _c==next._c && _d==next._d;
        if (!Valid || !next.Valid || !FiniteWallFace.Finite(delta)) return false;
        if (fixedShape) return TrySweptBounds(delta,out lo,out hi);
        float r=MathF.Sqrt(MathF.Max(RadiusSquared(),next.RadiusSquared()));
        if (!float.IsFinite(r)) return false;
        Vector3 pad=new(r+.0001f);
        lo=Vector3.Min(_eye,next._eye)-pad; hi=Vector3.Max(_eye,next._eye)+pad;
        return FiniteWallFace.Finite(lo) && FiniteWallFace.Finite(hi);
    }

    private float RadiusSquared() => MathF.Max(MathF.Max(_a.LengthSquared(),_b.LengthSquared()),
        MathF.Max(_c.LengthSquared(),_d.LengthSquared()));

    // Continuous separating-axis test: translate the whole pyramid by delta
    // over t in [0,1] against one finite, stationary, two-sided triangle.
    // Face normals of both shapes and all edge cross-products are sufficient
    // for these convex polytopes. Initial contact is reported separately;
    // the caller must not treat an existing overlap as a new inward impact.
    // This does not claim to sweep changing orientation or moving triangles.
    internal EnvelopeContact SweepTriangle(Vector3 a, Vector3 b, Vector3 c, Vector3 delta, out float fraction, float padding = 0f)
    {
        fraction = float.NaN;
        if (!Valid || !FiniteWallFace.Finite(a) || !FiniteWallFace.Finite(b) ||
            !FiniteWallFace.Finite(c) || !FiniteWallFace.Finite(delta) ||
            !float.IsFinite(padding) || padding < 0f) return EnvelopeContact.Invalid;
        Span<Vector3> p = stackalloc Vector3[5];
        Vertices(p);
        Span<Vector3> t = stackalloc Vector3[3] { a - _eye, b - _eye, c - _eye };
        Span<Vector3> te = stackalloc Vector3[3] { t[1] - t[0], t[2] - t[1], t[0] - t[2] };
        Vector3 normal = Vector3.Cross(te[0], te[1]);
        if (!(normal.LengthSquared() > AxisTolerance * AxisTolerance) ||
            !FiniteWallFace.Finite(normal)) return EnvelopeContact.Invalid;

        double enter = double.NegativeInfinity, exit = double.PositiveInfinity;
        bool initial = true;
        if (!ClipAxis(normal, p, t, delta, ref enter, ref exit, ref initial, padding) ||
            !ClipAxis(Vector3.Cross(p[2] - p[1], p[4] - p[1]), p, t, delta,
                ref enter, ref exit, ref initial, padding)) return EnvelopeContact.Clear;
        for (int i = 1; i <= 4; i++)
        {
            int next = i == 4 ? 1 : i + 1;
            if (!ClipAxis(Vector3.Cross(p[i], p[next]), p, t, delta,
                ref enter, ref exit, ref initial, padding)) return EnvelopeContact.Clear;
            // Four eye-to-corner edges plus four near-plane perimeter edges.
            foreach (Vector3 edge in te)
            {
                if (!ClipAxis(Vector3.Cross(p[i], edge), p, t, delta,
                    ref enter, ref exit, ref initial, padding) ||
                    !ClipAxis(Vector3.Cross(p[next] - p[i], edge), p, t, delta,
                    ref enter, ref exit, ref initial, padding)) return EnvelopeContact.Clear;
            }
        }
        if (initial) { fraction = 0f; return EnvelopeContact.InitialContact; }
        if (exit < 0d || enter > 1d || enter > exit) return EnvelopeContact.Clear;
        fraction = (float)Math.Clamp(enter, 0d, 1d);
        return EnvelopeContact.Impact;
    }

    // Coordinate-plane support of the stored convex pyramid, without
    // rounding world vertices to float. The recovery reference applies
    // its own witness separation margin.
    internal bool TryAxisSupport(int axis,out double lo,out double hi)
    {
        lo=hi=0;
        if(!Valid||(uint)axis>=3)return false;
        Span<Vector3> p=stackalloc Vector3[5];
        Vertices(p);
        lo=double.PositiveInfinity;hi=double.NegativeInfinity;
        foreach(var v in p)
        {
            double x=(double)_eye[axis]+v[axis];
            if(!double.IsFinite(x))return false;
            lo=Math.Min(lo,Math.BitDecrement(x));hi=Math.Max(hi,Math.BitIncrement(x));
        }
        return true;
    }

    // Only a previously verified clear envelope can establish which side
    // of a two-sided rendered triangle is safe. Winding, current eye, root
    // and nearest exit distance are not reliable evidence of that side.
    internal ContactDirection DirectionFromClearSide(Vector3 a, Vector3 b, Vector3 c, Vector3 delta)
    {
        if (!FiniteWallFace.Finite(delta)) return ContactDirection.Unknown;
        int side=ClearSide(a,b,c);
        if (side==0) return ContactDirection.Unknown;
        Vector3 n=Vector3.Normalize(Vector3.Cross(b-a,c-a));
        double travel=side*Dot(delta,n);
        return travel<0d ? ContactDirection.Inward : travel>0d ? ContactDirection.Retreat : ContactDirection.Tangent;
    }

    // Signed side is meaningful only for an envelope wholly off the plane.
    internal int ClearSide(Vector3 a,Vector3 b,Vector3 c)
    {
        if (!Valid || !FiniteWallFace.Finite(a) || !FiniteWallFace.Finite(b) ||
            !FiniteWallFace.Finite(c)) return 0;
        Vector3 n = Vector3.Cross(b-a,c-a);
        float length = n.Length();
        if (!float.IsFinite(length) || length <= AxisTolerance) return 0;
        n /= length;
        Span<Vector3> p = stackalloc Vector3[5];
        Vertices(p);
        double baseDistance = Dot(_eye-a,n);
        double min = double.PositiveInfinity, max = double.NegativeInfinity;
        foreach (Vector3 v in p)
        {
            double d = baseDistance + Dot(v,n);
            min = Math.Min(min,d); max = Math.Max(max,d);
        }
        // A reference merely clear of a finite triangle but straddling its
        // infinite plane cannot establish a side. No tolerance permits inward drift.
        return min > ShapeTolerance ? 1 : max < -ShapeTolerance ? -1 : 0;
    }

    private static double Dot(Vector3 a, Vector3 b) =>
        (double)a.X * b.X + (double)a.Y * b.Y + (double)a.Z * b.Z;

    private static bool ClipAxis(Vector3 axis, ReadOnlySpan<Vector3> p, ReadOnlySpan<Vector3> t,
        Vector3 delta, ref double enter, ref double exit, ref bool initial, float padding)
    {
        // Parallel edges yield a zero axis, not a separation. Normalizing here
        // makes the interval calculation independent of axis magnitude.
        double len2 = Dot(axis, axis);
        if (len2 <= 1e-24) return true;
        axis /= (float)Math.Sqrt(len2);
        double pmin = Dot(p[0], axis), pmax = pmin;
        double tmin = Dot(t[0], axis), tmax = tmin;
        foreach (Vector3 v in p[1..])
        {
            double x = Dot(v, axis); pmin = Math.Min(pmin, x); pmax = Math.Max(pmax, x);
        }
        foreach (Vector3 v in t[1..])
        {
            double x = Dot(v, axis); tmin = Math.Min(tmin, x); tmax = Math.Max(tmax, x);
        }
        // Padding expands the support intervals by a Euclidean motion bound.
        // Clear on any axis certifies separation of the entire bounded interval.
        pmin -= padding; pmax += padding;
        bool separate = pmax < tmin || pmin > tmax;
        initial &= !separate;
        double speed = Dot(delta, axis);
        if (speed == 0d) return !separate;
        double first = (tmin - pmax) / speed, last = (tmax - pmin) / speed;
        if (first > last) (first, last) = (last, first);
        enter = Math.Max(enter, first);
        exit = Math.Min(exit, last);
        return enter <= exit && exit >= 0d && enter <= 1d;
    }
}
#endif
