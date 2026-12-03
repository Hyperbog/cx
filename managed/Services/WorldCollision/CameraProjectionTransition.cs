#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal enum CameraProjectionPath
{
    Fixed,
    // Explicit ideal path: linear eye, linear positive near distance and
    // tan(half-FOV) slopes in X/Y, any proper rigid camera rotation.
    // NOT linear FOV angles, aspect ratio, projection matrices or view scale.
    LinearNearAndSlopes
}

internal static class CameraProjectionTransition
{
    // Eligibility for an ideal rigid path, not native rotation attestation.
    // Actual reconstructed endpoint reaches are independently included.
    private static bool Rigid(Matrix4x4 m)
    {
        if (m.M14!=0 || m.M24!=0 || m.M34!=0 || m.M44!=1) return false;
        var x=new Vector3(m.M11,m.M12,m.M13);
        var y=new Vector3(m.M21,m.M22,m.M23);
        var z=new Vector3(m.M31,m.M32,m.M33);
        const double tol=1e-5;
        static bool Near(double a,double b) => Math.Abs(a-b)<=tol;
        return Near(x.LengthSquared(),1) && Near(y.LengthSquared(),1) &&
            Near(z.LengthSquared(),1) && Near(Vector3.Dot(x,y),0) &&
            Near(Vector3.Dot(x,z),0) && Near(Vector3.Dot(y,z),0) &&
            Near(Vector3.Dot(Vector3.Cross(x,y),z),1);
    }

    // Standard finite symmetric OpenGL perspective, row-vector convention.
    // Near = -M43/(1-M33); slopes are reciprocal positive diagonal scales.
    // Other projection families (including oblique/asymmetric) are unresolved.
    private static bool Parameters(Matrix4x4 p,out double n,out double x,out double y)
    {
        n=x=y=double.NaN;
        if (!float.IsFinite(p.M11) || !float.IsFinite(p.M22) ||
            !float.IsFinite(p.M33) || !float.IsFinite(p.M43) ||
            !(p.M11>0 && p.M22>0 && p.M33< -1 && p.M43<0) ||
            p.M12!=0 || p.M13!=0 || p.M14!=0 ||
            p.M21!=0 || p.M23!=0 || p.M24!=0 ||
            p.M31!=0 || p.M32!=0 || p.M34!= -1 ||
            p.M41!=0 || p.M42!=0 || p.M44!=0) return false;
        n=Up(-(double)p.M43/Math.BitDecrement(1d-p.M33));
        x=Up(1d/p.M11); y=Up(1d/p.M22);
        return double.IsFinite(n) && double.IsFinite(x) && double.IsFinite(y) &&
            n>0 && x>0 && y>0;
    }

    private static double Up(double v) => Math.BitIncrement(v);

    // The local corner at any t is (±n(t)*x(t), ±n(t)*y(t), -n(t)).
    // Each positive parameter stays below its endpoint maximum; rotations
    // preserve the norm. Independent maxima intentionally overestimate mixed
    // transitions whose largest reach need not be at either endpoint.
    // Outward-rounded positive arithmetic; not a proof of the sphere kernel.
    internal static bool TryReserve(CameraProjectionSample a,CameraProjectionSample b,
        double skin,out double radius)
    {
        radius=double.NaN;
        if (!double.IsFinite(skin) || skin<0 || !Rigid(a.View) || !Rigid(b.View) ||
            !Parameters(a.Projection,out double an,out double ax,out double ay) ||
            !Parameters(b.Projection,out double bn,out double bx,out double by)) return false;
        double n=Math.Max(an,bn), x=Math.Max(ax,bx), y=Math.Max(ay,by);
        double sum=Up(Up(1d+Up(x*x))+Up(y*y));
        radius=Up(Up(n*Up(Math.Sqrt(sum)))+skin);
        return double.IsFinite(radius) && radius>0 && radius<=float.MaxValue;
    }
}
#endif
