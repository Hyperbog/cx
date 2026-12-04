#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal enum RegionalSweepKind { Unknown, NoCandidateContact, PotentialImpact, PotentialInitialContact }
internal readonly record struct RegionalSweep(RegionalSweepKind Kind,double Fraction,
    SpatialQueryKind QueryKind,GeometryGap Gaps,int Candidates,int Work);

// Read-only diagnostics over a sampled triangle inventory, not a movement
// permit. NoCandidateContact does not mean clear: native scene coverage,
// materials and dynamic trajectories are still unresolved.
internal static class CameraRegionalSweep
{
    // Bound the numerical domain of this prototype. The narrowphase admits
    // triangles down to area/maxEdge^2 > 1e-10. Its plane halfspaces allow
    // Eps of slack per edge; a near-parallel pair can amplify that slack.
    // Rather than rely on a small fixed radius padding for sliver geometry,
    // admit only well-conditioned triangles to the accelerated index query.
    internal const double MinShape=1e-3;
    internal const float CoordinateLimit=32768;
    private const double ExtraMargin=.001; // deliberately wider than 3*Eps/MinShape

    internal static bool Supported(in MotionTriangle t)
    {
        if(!Point(t.A)||!Point(t.B)||!Point(t.C))return false;
        double x=(double)t.B.X-t.A.X,y=(double)t.B.Y-t.A.Y,z=(double)t.B.Z-t.A.Z;
        double u=(double)t.C.X-t.A.X,v=(double)t.C.Y-t.A.Y,w=(double)t.C.Z-t.A.Z;
        double a=x*x+y*y+z*z,b=u*u+v*v+w*w,c=(x-u)*(x-u)+(y-v)*(y-v)+(z-w)*(z-w);
        double p=y*w-z*v,q=z*u-x*w,r=x*v-y*u;
        double area=Math.Sqrt(p*p+q*q+r*r),scale=Math.Max(a,Math.Max(b,c));
        return scale>0&&area>=MinShape*scale;
    }
    private static bool Point(Vector3 p)=>FiniteWallFace.Finite(p)&&
        Math.Abs(p.X)<=CoordinateLimit&&Math.Abs(p.Y)<=CoordinateLimit&&Math.Abs(p.Z)<=CoordinateLimit;
    private static float Down(double d)
    {
        float f=(float)d; return f>d?MathF.BitDecrement(f):f;
    }
    private static float Up(double d)
    {
        float f=(float)d; return f<d?MathF.BitIncrement(f):f;
    }
    internal static bool Bounds(Vector3 a,Vector3 b,double radius,out Vector3 lo,out Vector3 hi)
    {
        lo=hi=default;
        if(!Point(a)||!Point(b)||!double.IsFinite(radius)||radius<=0||radius>CoordinateLimit)return false;
        double pad=Math.BitIncrement(radius+ExtraMargin);
        lo=new(Down(Math.BitDecrement(Math.Min((double)a.X,b.X)-pad)),
            Down(Math.BitDecrement(Math.Min((double)a.Y,b.Y)-pad)),
            Down(Math.BitDecrement(Math.Min((double)a.Z,b.Z)-pad)));
        hi=new(Up(Math.BitIncrement(Math.Max((double)a.X,b.X)+pad)),
            Up(Math.BitIncrement(Math.Max((double)a.Y,b.Y)+pad)),
            Up(Math.BitIncrement(Math.Max((double)a.Z,b.Z)+pad)));
        return FiniteWallFace.Finite(lo)&&FiniteWallFace.Finite(hi);
    }
    private static RegionalSweep Unknown(SpatialQueryKind kind,GeometryGap gaps,int count=0,int work=0)
        =>new(RegionalSweepKind.Unknown,double.NaN,kind,gaps|GeometryGap.SceneInventory,count,work);

    internal static RegionalSweep Review(CameraSpatialStore store,GeometryRevision revision,
        Vector3 a,Vector3 b,double radius,Span<SpatialTriangle> scratch,int workLimit)
    {
        if(!Bounds(a,b,radius,out var lo,out var hi)||workLimit<=0)
            return Unknown(SpatialQueryKind.Invalid,0);
        var q=store.Query(revision,lo,hi,scratch,workLimit);
        if(q.Kind!=SpatialQueryKind.Candidates)return Unknown(q.Kind,q.Gaps,0,q.Work);
        // Unsupported triangles anywhere in the supplied inventory preclude
        // a differential claim even if they were pruned by the broadphase.
        if((q.Gaps&GeometryGap.Malformed)!=0)
            return Unknown(q.Kind,q.Gaps,q.Count,q.Work);
        int work=q.Work;
        if(q.Count>workLimit-work)
            return Unknown(SpatialQueryKind.Budget,q.Gaps|GeometryGap.Budget,q.Count,work);
        bool initial=false,impact=false; double first=1;
        foreach(ref readonly var t in scratch[..q.Count])
        {
            work++;
            var hit=CameraSphere.Sweep(a,b,radius,t.Triangle,out double at);
            if(hit==EnvelopeContact.Invalid)return Unknown(q.Kind,q.Gaps|GeometryGap.Malformed,q.Count,work);
            if(hit==EnvelopeContact.InitialContact)initial=true;
            if(hit==EnvelopeContact.Impact){impact=true;first=Math.Min(first,at);}
        }
        return new(initial?RegionalSweepKind.PotentialInitialContact:
            impact?RegionalSweepKind.PotentialImpact:RegionalSweepKind.NoCandidateContact,
            initial?0:impact?first:1,q.Kind,q.Gaps,q.Count,work);
    }
}
#endif
