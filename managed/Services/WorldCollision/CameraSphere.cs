#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal readonly partial struct CameraEnvelope
{
    // Radius encloses the actual reconstructed corners, not a symmetric FOV
    // approximation. Any rigid rotation about the eye stays inside it.
    internal bool TryRotationReserve(double skin, out double radius)
    {
        radius = double.NaN;
        if (!Valid || !double.IsFinite(skin) || skin < 0) return false;
        static double Norm(Vector3 p) => Math.Sqrt((double)p.X*p.X + (double)p.Y*p.Y + (double)p.Z*p.Z);
        radius = Math.BitIncrement(Math.Max(Math.Max(Norm(_a), Norm(_b)),
            Math.Max(Norm(_c), Norm(_d))) + skin);
        return double.IsFinite(radius) && radius > 0;
    }
}

/// <summary>R4B finite static triangle sweep, in double precision and
/// eye-relative coordinates. No native writes. The caller must attest geometry
/// coverage, projection, time and route; contact is not an accepted endpoint.</summary>
internal static class CameraSphere
{
    // Experimental numerical padding, distinct from the caller's physical skin.
    internal const double NumericalPadding = 1e-8;
    private const double Eps = NumericalPadding;

    private readonly record struct D(double X, double Y, double Z)
    {
        internal D(Vector3 p) : this(p.X, p.Y, p.Z) { }
        public static D operator +(D a, D b) => new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static D operator -(D a, D b) => new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static D operator *(D a, double b) => new(a.X*b,a.Y*b,a.Z*b);
        internal double Dot(D b) => X*b.X+Y*b.Y+Z*b.Z;
        internal D Cross(D b) => new(Y*b.Z-Z*b.Y,Z*b.X-X*b.Z,X*b.Y-Y*b.X);
        internal double Square => Dot(this);
        internal double Length => Math.Sqrt(Square);
    }

    // Halfspace test on the triangle plane. Accept near-edge roundoff
    // conservatively (false positives, not a deliberate clearance tolerance).
    private static bool Inside(D p, D a, D b, D c, D n)
        => (b-a).Cross(p-a).Dot(n) >= -Eps*(b-a).Length &&
           (c-b).Cross(p-b).Dot(n) >= -Eps*(c-b).Length &&
           (a-c).Cross(p-c).Dot(n) >= -Eps*(a-c).Length;

    private static double EdgeDistance2(D p, D a, D b)
    {
        D e=b-a, w=p-a;
        return (w-e*Math.Clamp(w.Dot(e)/e.Square,0d,1d)).Square;
    }

    private static double Distance2(D p, D a, D b, D c, D n)
    {
        double h=(p-a).Dot(n);
        return Inside(p-n*h,a,b,c,n) ? h*h :
            Math.Min(EdgeDistance2(p,a,b),Math.Min(EdgeDistance2(p,b,c),EdgeDistance2(p,c,a)));
    }

    // First entry into the vertex sphere or infinite edge cylinder.
    private static double Entry(D w, D d, double r)
    {
        double speed=d.Square;
        if (speed==0) return double.PositiveInfinity;
        double t=-w.Dot(d)/speed;
        D closest=w+d*t;
        double gap=r*r-closest.Square;
        return gap < -Eps*Eps ? double.PositiveInfinity :
            t-Math.Sqrt(Math.Max(0d,gap)/speed);
    }

    internal static EnvelopeContact Sweep(Vector3 start, Vector3 end, double radius,
        in MotionTriangle triangle, out double fraction)
        => SweepCore(start,end,radius,triangle,false,out fraction);

    // Actor review needs classification, not earliest impact time. Preserve
    // the same input/initial/endpoint guards and predicates as full Sweep.
    internal static EnvelopeContact Classify(Vector3 start,Vector3 end,double radius,
        in MotionTriangle triangle)
        => SweepCore(start,end,radius,triangle,true,out _);

    private static EnvelopeContact SweepCore(Vector3 start,Vector3 end,double radius,
        in MotionTriangle triangle,bool classificationOnly,out double fraction)
    {
        fraction=double.NaN;
        if (!FiniteWallFace.Finite(start) || !FiniteWallFace.Finite(end) ||
            !FiniteWallFace.Finite(triangle.A) || !FiniteWallFace.Finite(triangle.B) ||
            !FiniteWallFace.Finite(triangle.C) || !(radius>0) ||
            !double.IsFinite(radius) || radius>float.MaxValue) return EnvelopeContact.Invalid;
        D origin=new(start), d=new D(end)-origin;
        D a=new D(triangle.A)-origin,b=new D(triangle.B)-origin,c=new D(triangle.C)-origin;
        D ab=b-a, ac=c-a, bc=c-b, normal=ab.Cross(ac);
        double maxEdge2=Math.Max(ab.Square,Math.Max(ac.Square,bc.Square)), area=normal.Length;
        // Refuse ill-conditioned/degenerate triangles instead of dropping them.
        if (!(maxEdge2>0) || !(area>maxEdge2*1e-10)) return EnvelopeContact.Invalid;
        D n=normal*(1d/area);
        double r=radius+Eps;
        if (Distance2(default,a,b,c,n)<=r*r)
        { fraction=0; return EnvelopeContact.InitialContact; }
        double first=double.PositiveInfinity;
        void Hit(double t)
        {
            if (t>=0 && t<=1) first=Math.Min(first,t);
        }

        double h=(default(D)-a).Dot(n), v=d.Dot(n);
        if (v!=0)
        {
            for (int side=-1;side<=1;side+=2)
            {
                double t=(side*r-h)/v;
                if (t>=0 && t<=1 && Inside(d*t-n*(side*r),a,b,c,n)) Hit(t);
            }
        }
        if(classificationOnly&&double.IsFinite(first))
        { fraction=first; return EnvelopeContact.Impact; }
        void Edge(D x,D y)
        {
            D e=y-x;
            double length=e.Length;
            e=e*(1d/length);
            D w=default(D)-x;
            double t=Entry(w-e*w.Dot(e),d-e*d.Dot(e),r);
            if (t>=0 && t<=1)
            {
                double along=(d*t-x).Dot(e);
                if (along>=-Eps && along<=length+Eps) Hit(t);
            }
            Hit(Entry(w,d,r));
        }
        Edge(a,b);
        if(classificationOnly&&double.IsFinite(first))
        { fraction=first; return EnvelopeContact.Impact; }
        Edge(b,c);
        if(classificationOnly&&double.IsFinite(first))
        { fraction=first; return EnvelopeContact.Impact; }
        Edge(c,a);
        if (double.IsFinite(first)) { fraction=first; return EnvelopeContact.Impact; }
        // Numerical guard: do not certify a clear segment with an overlapping endpoint.
        if (Distance2(d,a,b,c,n)<=r*r) return EnvelopeContact.Invalid;
        fraction=1;
        return EnvelopeContact.Clear;
    }
}
#endif
