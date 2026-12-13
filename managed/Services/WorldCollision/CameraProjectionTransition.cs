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

    // Alloy view = translation * proper rotation * positive XY scale.
    // Columns, not rows, carry these scale factors. This checks endpoints
    // of an ideal declared path, not actual intermediate viewport writes.
    private static bool Scales(Matrix4x4 m,out double x,out double y)
    {
        x=y=0;
        if(m.M14!=0||m.M24!=0||m.M34!=0||m.M44!=1)return false;
        Vector3 a=new(m.M11,m.M21,m.M31),b=new(m.M12,m.M22,m.M32),c=new(m.M13,m.M23,m.M33);
        static double Norm(Vector3 v)=>Math.Sqrt((double)v.X*v.X+(double)v.Y*v.Y+(double)v.Z*v.Z);
        double sx=Norm(a),sy=Norm(b),sz=Norm(c);
        if(!(sx>=.125&&sx<=16&&sy>=.125&&sy<=16&&Math.Abs(sz-1)<=1e-5))return false;
        a/=(float)sx;b/=(float)sy;c/=(float)sz;
        if(Math.Abs(Vector3.Dot(a,b))>1e-5||Math.Abs(Vector3.Dot(a,c))>1e-5||
            Math.Abs(Vector3.Dot(b,c))>1e-5||Math.Abs(Vector3.Dot(Vector3.Cross(a,b),c)-1)>1e-5)return false;
        // Conservative scale allowance for the endpoint float reconstruction.
        x=Math.BitDecrement(sx*(1-1e-5));y=Math.BitDecrement(sy*(1-1e-5));
        return x>0&&y>0;
    }

    // Declared linear near, lens slopes and positive viewport XY scales;
    // arbitrary proper rotation; straight eye. Independent maxima/minima
    // enclose products and ratios at intermediate times, not just endpoints.
    internal static bool TryScaledReserve(CameraProjectionSample a,CameraProjectionSample b,
        double skin,out double radius)
    {
        radius=double.NaN;
        if(!double.IsFinite(skin)||skin<0||!Scales(a.View,out double asx,out double asy)||
            !Scales(b.View,out double bsx,out double bsy)||
            !Parameters(a.Projection,out double an,out double ax,out double ay)||
            !Parameters(b.Projection,out double bn,out double bx,out double by))return false;
        double n=Math.Max(an,bn),x=Up(Math.Max(ax,bx)/Math.Min(asx,bsx)),
            y=Up(Math.Max(ay,by)/Math.Min(asy,bsy));
        radius=Up(Up(n*Up(Math.Sqrt(Up(Up(1d+Up(x*x))+Up(y*y)))))+skin);
        return double.IsFinite(radius)&&radius>0&&radius<=float.MaxValue;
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
