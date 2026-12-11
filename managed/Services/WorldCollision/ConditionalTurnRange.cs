#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;
namespace CX.Services.WorldCollision;

// Conditional on binary32 RN and absolute acos/sin errors <= 2^-23
// for arguments used by AnimKeys.Slerp. This premise is not established
// for every native/GPU implementation. No optional curve evaluator.
internal static class ConditionalTurnRange
{
    internal static bool Gain(ReadOnlySpan<float> times,ReadOnlySpan<float> values,Quaternion old,
        ref int work,int budget,out double gain)
    {
        gain=0;
        if(times.Length<2||!AnimationTrackRange.RotationGain(times,values,ref work,budget,out _))return false;
        double oldNorm=(double)old.X*old.X+(double)old.Y*old.Y+(double)old.Z*old.Z+(double)old.W*old.W;
        if(!double.IsFinite(oldNorm)||oldNorm<.25||oldNorm>4)return false;
        Span<double> max=stackalloc double[4];max.Clear();
        for(int i=0;i<values.Length;i++)max[i%4]=Math.Max(max[i%4],Math.Abs((double)values[i]));
        // If abs(float dot)>=1, return old (possibly sign-flipped).
        // Otherwise largest float <1 is 1-2^-24, so acos>=.000345
        // minus its error. Denominator sin>=.00034. For rounded
        // alpha in [0,1], both numerator angles lie in [0,ang].
        // sin ratio <=1.01 including stated trig and RN error.
        // Key slerp sum <=2.02*component max; full-weight control
        // has sin(0)/sin(ang) <=.00036 and kb<=1.01, or escapes.
        // 2.05 includes multiplication/addition roundoff and flush.
        Span<float> a=stackalloc float[4]{old.X,old.Y,old.Z,old.W};
        double n=0;
        for(int j=0;j<4;j++)
        {
            double v=Math.BitIncrement(Math.Max(Math.Abs((double)a[j]),
                Math.BitIncrement(2.05*max[j]+.001*Math.Abs((double)a[j])))+1e-35);
            n=Math.BitIncrement(n+Math.BitIncrement(v*v));
        }
        // For CreateFromQuaternion's standard quadratic matrix each
        // row's L1 norm <=1+4*normSquared. Reserve for float terms.
        gain=Math.BitIncrement((1+4*n)*1.00001+1e-30);
        return double.IsFinite(gain)&&gain<=CameraRegionalSweep.CoordinateLimit;
    }
}
#endif
