#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Mathematical ranges for declared scalar/vector tracks and local hierarchy.
// Not a native numeric error bound, GPU skin proof, or world route certificate.
internal readonly record struct AnimationLinkRange(double Translation,double Gain);
internal static class AnimationTrackRange
{
    private const double Limit=CameraRegionalSweep.CoordinateLimit;
    private static double Up(double x)=>Math.BitIncrement(x);
    private static bool Valid(double x)=>double.IsFinite(x)&&x>=0&&x<=Limit;
    private static bool Time(ReadOnlySpan<float> times,ReadOnlySpan<float> values,int width,bool bezier,
        ref int work,int budget)
    {
        if(times.Length==0||width is not (1 or 3 or 4)||
            (long)times.Length*width*(bezier?3:1)!=values.Length||
            (long)times.Length+values.Length>budget-(long)work)return false;
        work+=times.Length+values.Length;
        for(int i=0;i<times.Length;i++)
            if(!float.IsFinite(times[i])||Math.Abs(times[i])>Limit||
                (i>0&&times[i]-times[i-1]<1e-5f))return false;
        foreach(float v in values)if(!Valid(Math.Abs((double)v)))return false;
        return true;
    }
    // Full intersected key segments, not just endpoints. Linear and monotone
    // cubic position stay in the component hull. Authored Bezier uses the
    // float p0+out and p3+in controls from DbAnim.Bezier.
    internal static bool Magnitude(ReadOnlySpan<float> times,ReadOnlySpan<float> values,
        int width,bool bezier,float from,float to,float factor,ref int work,int budget,out double radius)
    {
        radius=0;
        if(width is not (1 or 3)||!float.IsFinite(from)||!float.IsFinite(to)||from>to||
            !float.IsFinite(factor)||!Time(times,values,width,bezier,ref work,budget))return false;
        Span<double> max=stackalloc double[3];max.Clear();
        int stride=width*(bezier?3:1);
        for(int i=0;i<times.Length;i++)
        {
            bool use=(i==0&&from<=times[0])||(i==times.Length-1&&to>=times[i])||
                (i>0&&from<=times[i]&&to>=times[i-1])||
                (i+1<times.Length&&from<=times[i+1]&&to>=times[i]);
            if(!use)continue;
            for(int c=0;c<width;c++)
            {
                int k=i*stride+c;
                max[c]=Math.Max(max[c],Math.Abs((double)values[k]));
                if(!bezier)continue;
                if(i>0&&from<=times[i]&&to>=times[i-1])
                    max[c]=Math.Max(max[c],Math.Abs((double)(values[k]+values[k+width])));
                if(i+1<times.Length&&from<=times[i+1]&&to>=times[i])
                    max[c]=Math.Max(max[c],Math.Abs((double)(values[k]+values[k+2*width])));
            }
        }
        radius=Up(Up(Up(max[0]+max[1])+max[2])*Math.Abs((double)factor));
        return Valid(radius);
    }
    // Ideal shortest-arc slerp: ka^2+kb^2+2 ka kb dot=1, ka,kb<=1.
    // Thus norm^2<=1+2 max(0,maxKeyNorm^2-1). For the non-normalized
    // quaternion matrix, operator norm<=max(1,2 norm^2-1).
    // This is an analytical reference, not a bound on float trig error.
    internal static bool RotationGain(ReadOnlySpan<float> times,ReadOnlySpan<float> values,
        ref int work,int budget,out double gain)
    {
        gain=0;
        if(!Time(times,values,4,false,ref work,budget))return false;
        double n=1;
        for(int i=0;i<values.Length;i+=4)
        {
            double a=values[i],b=values[i+1],c=values[i+2],d=values[i+3];
            double q=Up(Up(Up(a*a+b*b)+c*c)+d*d);
            if(q<.25||q>4)return false;
            n=Math.Max(n,q);
        }
        gain=Up(1+4*(n-1));return Valid(gain);
    }
    internal static bool Compose(AnimationLinkRange parent,AnimationLinkRange local,out AnimationLinkRange result)
    {
        result=default;
        if(!Valid(parent.Translation)||!Valid(parent.Gain)||!Valid(local.Translation)||!Valid(local.Gain))return false;
        double t=Up(parent.Translation+Up(parent.Gain*local.Translation)),g=Up(parent.Gain*local.Gain);
        if(!Valid(t)||!Valid(g))return false;
        result=new(t,g);return true;
    }
    internal static bool Radius(AnimationLinkRange chain,double localRadius,out double radius)
    {
        radius=0;
        if(!Valid(chain.Translation)||!Valid(chain.Gain)||!Valid(localRadius))return false;
        radius=Up(chain.Translation+Up(chain.Gain*localRadius));return Valid(radius);
    }
}
#endif
