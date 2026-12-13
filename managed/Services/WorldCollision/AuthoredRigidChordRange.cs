#if CX_CONTACT_CAPTURE
using System;

namespace CX.Services.WorldCollision;

// Declared ideal unit-scale, normalized shortest-arc rotations and linear
// translations ONLY. No engine float, layered pose or native authority.
internal readonly record struct AuthoredRigidLink(float From,float To,
    double Translation,double LinearSpeed,double AngularSpeed);

internal static class AuthoredRigidChordRange
{
    private const double Limit=CameraRegionalSweep.CoordinateLimit;
    private static double Up(double x)=>x>0?Math.BitIncrement(x):x;
    private static bool Valid(double x,double cap=Limit)=>double.IsFinite(x)&&x>=0&&x<=cap;
    private static bool Interval(float a,float b)=>float.IsFinite(a)&&float.IsFinite(b)&&
        Math.Abs((double)a)<=Limit&&Math.Abs((double)b)<=Limit&&a<=b;

    // The caller must split at EVERY interior key of every chain link.
    // For normalized keys, chord^2 <= raw difference^2/(|q0| |q1|).
    // With |q|>.99, SO(3) angular distance <= pi*chord < 5*raw L1.
    // Take the smaller of the two sign choices before bounding the rate.
    private static bool Speed(ReadOnlySpan<float> times,ReadOnlySpan<float> values,
        int width,float from,float to,out double speed)
    {
        speed=0;
        foreach(float t in times)if(from<t&&t<to)return false;
        if(from==to||times.Length==1||to<=times[0]||from>=times[^1])return true;
        for(int i=0;i+1<times.Length;i++)
        {
            if(from<times[i]||to>times[i+1])continue;
            double minus=0,plus=0;
            for(int j=0;j<width;j++)
            {
                double a=values[i*width+j],b=values[(i+1)*width+j];
                minus=Up(minus+Up(Math.Abs(a-b)));
                plus=Up(plus+Up(Math.Abs(a+b)));
            }
            double distance=width==4?Up(5*Math.Min(minus,plus)):minus;
            speed=Up(distance/Math.BitDecrement((double)times[i+1]-times[i]));
            return Valid(speed,1e8);
        }
        return false;
    }

    internal static bool TryLink(ReadOnlySpan<float> posTimes,ReadOnlySpan<float> pos,
        ReadOnlySpan<float> rotTimes,ReadOnlySpan<float> rot,float from,float to,
        ref int work,int budget,out AuthoredRigidLink link)
    {
        link=default;
        if(work<0||budget<0||!Interval(from,to)||
            !AnimationTrackRange.Magnitude(posTimes,pos,3,false,from,to,1,ref work,budget,out double t)||
            !AnimationTrackRange.RotationGain(rotTimes,rot,ref work,budget,out _))return false;
        long extra=(long)rotTimes.Length*5+posTimes.Length+12;
        if(extra>budget-(long)work)return false;
        work+=(int)extra;
        for(int i=0;i<rot.Length;i+=4)
        {
            double a=rot[i],b=rot[i+1],c=rot[i+2],d=rot[i+3];
            double n=a*a+b*b+c*c+d*d;
            // Margin to the .99 norm premise, not a native unit test.
            if(n<.99||n>1.01)return false;
        }
        if(!Speed(posTimes,pos,3,from,to,out double v)||
            !Speed(rotTimes,rot,4,from,to,out double w))return false;
        link=new(from,to,t,v,w);return true;
    }

    // Leaf to root. For y=R*x+T, ||y''|| <= ||x''||+2*w*||x'||+w^2*||x||.
    // Translation is affine on this key segment; scale is exactly one.
    // The maximum deviation from the exact endpoint chord is M*h^2/8.
    // Endpoint arithmetic and all renderer/native discrepancies are extra.
    internal static bool TryBound(double vertexRadius,ReadOnlySpan<AuthoredRigidLink> chain,
        out double rootRadius,out double reserve)
    {
        rootRadius=reserve=0;
        if(!Valid(vertexRadius)||chain.Length==0||chain.Length>64)return false;
        var first=chain[0];double r=vertexRadius,v=0,a=0;
        if(!Interval(first.From,first.To))return false;
        foreach(ref readonly var link in chain)
        {
            if(link.From!=first.From||link.To!=first.To||!Valid(link.Translation)||
                !Valid(link.LinearSpeed,1e8)||!Valid(link.AngularSpeed,1e8))return false;
            double w=link.AngularSpeed;
            a=Up(Up(a+Up(Up(2*w)*v))+Up(Up(w*w)*r));
            v=Up(Up(v+Up(w*r))+link.LinearSpeed);
            if(!Valid(v,1e10)||!Valid(a,1e14)||
                !AnimationTrackRange.Radius(new(link.Translation,1),r,out r))return false;
        }
        double h=Up((double)first.To-first.From);
        double d=Up(Up(Up(a*h)*h)/8);
        if(!Valid(d))return false;
        rootRadius=r;reserve=d;return true;
    }
}
#endif
