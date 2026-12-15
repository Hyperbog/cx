#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Pure feasibility reference for the verified digital native command.
// It never issues movement, chooses a native rate, or infers route arrival.
internal enum Rc3VectorFit { Invalid,Hold,ExactWithinTolerance,DirectionOnly,Unrepresentable }
internal static class Rc3NativeTangentPolicy
{
    // Preserve magnitude. A normalized projection is useful for direction
    // selection, but cannot represent the requested tangential speed.
    internal static bool TryProject(Vector2 requested,double nx,double ny,out Vector2 tangent)
    {
        tangent=default;
        double nn=nx*nx+ny*ny;
        if(!float.IsFinite(requested.X)||!float.IsFinite(requested.Y)||!double.IsFinite(nn)||nn<=0)return false;
        double k=((double)requested.X*ny-(double)requested.Y*nx)/nn;
        tangent=new((float)(k*ny),(float)(-k*nx));
        return float.IsFinite(tangent.X)&&float.IsFinite(tangent.Y)&&tangent.LengthSquared()>=.0001f;
    }

    // At fixed native heading there are at most eight ordinary nonzero
    // forward/back/strafe directions (turn bits excluded). The caller
    // supplies actual measured/native step lengths, NOT a nominal CBMS rate.
    // Tolerance is numerical only; not a safety or collision clearance.
    internal static Rc3VectorFit Assess(Vector2 projected,int heading,ReadOnlySpan<float> lengths)
    {
        if(heading<0||heading>=3600||lengths.Length!=8||
            !float.IsFinite(projected.X)||!float.IsFinite(projected.Y))return Rc3VectorFit.Invalid;
        foreach(float n in lengths)if(!float.IsFinite(n)||n<0)return Rc3VectorFit.Invalid;
        float magnitude=projected.Length();
        if(!float.IsFinite(magnitude))return Rc3VectorFit.Invalid;
        if(magnitude<=.000001f)return Rc3VectorFit.Hold;
        double angle=heading*Math.PI/1800;
        Vector2 forward=new((float)Math.Cos(angle),(float)Math.Sin(angle));
        Vector2 right=new(forward.Y,-forward.X);
        bool directionOnly=false;
        // Clockwise around the facing, starting with forward.
        for(int i=0;i<8;i++)
        {
            float f=i is 0 or 1 or 7?1:i is 3 or 4 or 5?-1:0;
            float s=i is 1 or 2 or 3?1:i is 5 or 6 or 7?-1:0;
            Vector2 dir=Vector2.Normalize(forward*f+right*s);
            double cross=(double)dir.X*projected.Y-(double)dir.Y*projected.X;
            if(Vector2.Dot(dir,projected)<=0||Math.Abs(cross)>magnitude*1e-5)continue;
            directionOnly=true;
            if(Math.Abs(lengths[i]-magnitude)<=Math.Max(1e-6,magnitude*1e-5))
                return Rc3VectorFit.ExactWithinTolerance;
        }
        return directionOnly?Rc3VectorFit.DirectionOnly:Rc3VectorFit.Unrepresentable;
    }
}
#endif
