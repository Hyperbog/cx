#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Conditional binary32 CPU arithmetic reference. RN, finite operations,
// optional fused multiply-add, and possible flush-to-zero/denormals-as-zero.
// No assumptions about transcendental functions or inverse accuracy.
internal static class FloatContainment
{
    private const double U=1.0/16777216; // 2^-24
    private const double Tiny=1.1754943508222875e-38; // minimum normal float
    private const double Limit=CameraRegionalSweep.CoordinateLimit;
    private static double Up(double x)=>Math.BitIncrement(x);
    private static double Down(double x)=>Math.BitDecrement(x);
    private static double Gamma(int n)=>Up((n*U)/(1-n*U));
    private readonly record struct I(double Lo,double Hi)
    {
        internal double Abs=>Math.Max(Math.Abs(Lo),Math.Abs(Hi));
    }
    private static bool Input(float v,out I result)
    {
        result=default;
        if(!float.IsFinite(v)||Math.Abs((double)v)>Limit)return false;
        result=Math.Abs((double)v)<Tiny?new(Math.Min(0,v),Math.Max(0,v)):new(v,v);
        return true;
    }
    // Exact real product hull, rounded out in binary64, then a bound for
    // any order of four multiply/add terms (at most 7 float operations
    // along any path; 8 allowed). Absolute underflow allowance includes
    // product/result flushes and the amplification by subsequent adds.
    private static bool Dot(ReadOnlySpan<I> a,ReadOnlySpan<I> b,out I result)
    {
        result=default;
        double lo=0,hi=0,absolute=0;
        for(int j=0;j<4;j++)
        {
            double x=a[j].Lo*b[j].Lo,y=a[j].Lo*b[j].Hi,
                z=a[j].Hi*b[j].Lo,w=a[j].Hi*b[j].Hi;
            double l=Down(Math.Min(Math.Min(x,y),Math.Min(z,w)));
            double h=Up(Math.Max(Math.Max(x,y),Math.Max(z,w)));
            lo=Down(lo+l);hi=Up(hi+h);
            absolute=Up(absolute+Math.Max(Math.Abs(l),Math.Abs(h)));
        }
        // This also bounds intermediates, not just a cancelled result.
        if(!double.IsFinite(absolute)||absolute>float.MaxValue/16.0)return false;
        double error=Up(Up(Gamma(8)*absolute)+16*Tiny);
        result=new(Down(lo-error),Up(hi+error));
        return result.Abs<=Limit;
    }
    private static bool Vector(Vector4 v,Span<I> dst)
    {
        for(int j=0;j<4;j++)if(!Input(v[j],out dst[j]))return false;
        return true;
    }
    private static bool Transform(ReadOnlySpan<I> a,Matrix4x4 m,Span<I> dst)
    {
        Span<I> b=stackalloc I[4];
        if(!Vector(new(m.M11,m.M21,m.M31,m.M41),b)||!Dot(a,b,out dst[0])||
            !Vector(new(m.M12,m.M22,m.M32,m.M42),b)||!Dot(a,b,out dst[1])||
            !Vector(new(m.M13,m.M23,m.M33,m.M43),b)||!Dot(a,b,out dst[2])||
            !Vector(new(m.M14,m.M24,m.M34,m.M44),b)||!Dot(a,b,out dst[3]))return false;
        return true;
    }
    private static bool Affine(Matrix4x4 m)=>m.M14==0&&m.M24==0&&m.M34==0&&m.M44==1;

    // L1 bound about an exact stored float origin. A non-unit sum of
    // weights is NOT normalized, and world translation uses blended W.
    internal static bool SampleRadius(Vector3 p,bool skin,uint slots,Vector4 weights,
        ReadOnlySpan<Matrix4x4> palette,Matrix4x4 world,Vector3 origin,out double radius)
        =>SampleBounds(p,skin,slots,weights,palette,world,origin,out radius,out _,out _);

    internal static bool SampleBounds(Vector3 p,bool skin,uint slots,Vector4 weights,
        ReadOnlySpan<Matrix4x4> palette,Matrix4x4 world,Vector3 origin,out double radius,out Vector3 lo,out Vector3 hi)
    {
        radius=0;lo=hi=default;
        Span<I> source=stackalloc I[4],sum=stackalloc I[4],dst=stackalloc I[4];
        if(!Vector(new(p,1),source)||!Affine(world)||!Vector(new(origin,0),dst))return false;
        if(skin)
        {
            if(palette.Length!=64)return false;
            Span<I> lanes=stackalloc I[16],ws=stackalloc I[4],column=stackalloc I[4];
            lanes.Clear();double total=0;
            for(int j=0;j<4;j++)
            {
                float w=weights[j];
                if(w<0||!Input(w,out ws[j]))return false;
                if(w==0)continue;
                int slot=(int)((slots>>(8*j))&255);
                if(slot>=64||!Affine(palette[slot])||!Transform(source,palette[slot],lanes.Slice(j*4,4)))return false;
                total+=w;
            }
            if(Math.Abs(total-1)>1e-5)return false;
            for(int c=0;c<4;c++)
            {
                for(int j=0;j<4;j++)column[j]=lanes[j*4+c];
                if(!Dot(column,ws,out sum[c]))return false;
            }
        }
        else source.CopyTo(sum);
        if(!Transform(sum,world,dst))return false;
        double r=0;
        for(int j=0;j<3;j++)
        {
            double o=origin[j];
            r=Up(r+Math.Max(Math.Abs(Down(dst[j].Lo-o)),Math.Abs(Up(dst[j].Hi-o))));
        }
        if(!double.IsFinite(r)||r>Limit)return false;
        radius=r;
        for(int j=0;j<3;j++)
        {
            float l=(float)dst[j].Lo,h=(float)dst[j].Hi;
            lo[j]=l>dst[j].Lo?MathF.BitDecrement(l):l;
            hi[j]=h<dst[j].Hi?MathF.BitIncrement(h):h;
        }
        return true;
    }

    // L1 affine operator bound (row-vector convention). Each affine
    // row's absolute sum is bounded by the corresponding real product
    // sum plus gamma(8) times its absolute terms and underflow allowance.
    internal static bool AffineMagnitude(Matrix4x4 m,out AnimationLinkRange bound)
    {
        bound=default;
        if(!Affine(m))return false;
        double Row(float a,float b,float c)=>Up(Up(Math.Abs((double)a)+Math.Abs((double)b))+Math.Abs((double)c));
        double g=Math.Max(Row(m.M11,m.M12,m.M13),Math.Max(Row(m.M21,m.M22,m.M23),Row(m.M31,m.M32,m.M33)));
        double t=Row(m.M41,m.M42,m.M43);
        return AnimationTrackRange.Compose(new(0,1),new(t,g),out bound);
    }
    internal static bool RoundedCompose(AnimationLinkRange parent,AnimationLinkRange local,out AnimationLinkRange bound)
    {
        bound=default;
        if(!AnimationTrackRange.Compose(parent,local,out var exact))return false;
        double Pad(double x)=>Up(Up(x+Up(x*Gamma(8)))+64*Tiny);
        return AnimationTrackRange.Compose(new(0,1),new(Pad(exact.Translation),Pad(exact.Gain)),out bound);
    }
    internal static bool RoundedRadius(AnimationLinkRange world,double local,Vector3 origin,out double radius)
    {
        radius=0;
        if(!AnimationTrackRange.Radius(world,local,out double absolute))return false;
        // Origin is an exact stored float, no cancellation credit.
        double o=Up(Up(Math.Abs((double)origin.X)+Math.Abs((double)origin.Y))+Math.Abs((double)origin.Z));
        double r=Up(Up(Up(absolute+Up(absolute*Gamma(8)))+64*Tiny)+o);
        if(!double.IsFinite(r)||r>Limit)return false;
        radius=r;return true;
    }

    // Scalar/vector linear or authored cubic hull with rounded controls.
    // For a rounded in-segment alpha in [0,1], complement error and
    // Bernstein term products/sums have at most 32 relative error factors.
    // (1+u)^32 <= 1+gamma32. Use the same bound for final position scale.
    // Underflow: each of <=32 errors at most Tiny, magnified by at most
    // two domain-sized factors (control/scale, including factor 3).
    // No optional spline, quaternion, prior-column or matrix proof.
    internal static bool TrackMagnitude(ReadOnlySpan<float> times,ReadOnlySpan<float> values,
        int width,bool bezier,float from,float to,float factor,ref int work,int budget,out double radius)
    {
        radius=0;
        if(!float.IsFinite(factor)||Math.Abs((double)factor)>Limit||
            !AnimationTrackRange.Magnitude(times,values,width,bezier,from,to,1,ref work,budget,out double hull))return false;
        // Refuse DAZ-sensitive stored keys and time values. The ordinary
        // key checker already rejects tiny segment denominators.
        foreach(float x in times)if(x!=0&&Math.Abs((double)x)<Tiny)return false;
        foreach(float x in values)if(x!=0&&Math.Abs((double)x)<Tiny)return false;
        double exact=Up(hull*Math.Abs((double)factor));
        double floor=Up(32.0*3*Tiny*(4*Limit)*(4*Limit));
        double bound=Up(Up(exact+Up(exact*Gamma(32)))+floor);
        if(!double.IsFinite(bound)||bound>Limit)return false;
        radius=bound;return true;
    }
}
#endif
