#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Conditional reference: corresponding triangle vertices and sphere center
// stay within independently declared reserves of their endpoint chords.
// No inference of motion from a door state, saved position or two samples.
internal static class DeclaredObstacleChordReference
{
    private static double Up(double v)=>Math.BitIncrement(v);
    private static double Down(double v)=>Math.BitDecrement(v);
    private static bool Reserve(double r)=>double.IsFinite(r)&&r>=0&&
        r<=CameraRegionalSweep.CoordinateLimit;

    // Bound subtraction of stored binary32 endpoints in binary64.
    private readonly record struct I(double Lo,double Hi)
    {
        internal static I Diff(float a,float b)=>new(Down((double)a-b),Up((double)a-b));
        internal static I Sub(I a,I b)=>new(Down(a.Lo-b.Hi),Up(a.Hi-b.Lo));
        internal double Abs=>Math.Max(Math.Abs(Lo),Math.Abs(Hi));
    }

    // Remove common obstacle translation before inflating the start face.
    // Barycentric interpolation bounds differential vertex displacement.
    // Include center rounding and both declared curvature reserves.
    // A positive result is potential contact, never actual impact time.
    internal static DynamicReserveKind Review(Vector3 from,Vector3 to,double radius,
        in MotionTriangle start,in MotionTriangle end,double? centerReserve,double? obstacleReserve)
    {
        if(centerReserve is not double cr||obstacleReserve is not double tr||
            !Reserve(cr)||!Reserve(tr)||
            !CameraRegionalSweep.Bounds(from,to,radius,out _,out _)||
            !CameraRegionalSweep.Supported(start)||!CameraRegionalSweep.Supported(end))
            return DynamicReserveKind.Unknown;
        Vector3 relative=default;
        double rounding=0,b=0,c=0;
        for(int j=0;j<3;j++)
        {
            var anchor=I.Diff(end.A[j],start.A[j]);
            var exact=I.Sub(new(to[j],to[j]),anchor);
            relative[j]=(float)((double)to[j]-((double)end.A[j]-start.A[j]));
            rounding=Up(rounding+I.Sub(exact,new(relative[j],relative[j])).Abs);
            b=Up(b+I.Sub(I.Diff(end.B[j],start.B[j]),anchor).Abs);
            c=Up(c+I.Sub(I.Diff(end.C[j],start.C[j]),anchor).Abs);
        }
        double inflated=Up(Up(Up(Up(radius+rounding)+Math.Max(b,c))+cr)+tr);
        if(!CameraRegionalSweep.Bounds(from,relative,inflated,out _,out _))
            return DynamicReserveKind.Unknown;
        return CameraSphere.Classify(from,relative,inflated,start) switch
        {
            EnvelopeContact.Clear=>DynamicReserveKind.ClearReference,
            EnvelopeContact.InitialContact or EnvelopeContact.Impact=>DynamicReserveKind.PotentialContact,
            _=>DynamicReserveKind.Unknown
        };
    }
}
#endif
