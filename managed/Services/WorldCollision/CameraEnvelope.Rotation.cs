#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal enum PoseSweep { Clear, Contact, Unresolved }

// A declared interpolation: straight eye path, shortest quaternion arc,
// linear near-corner offsets in the rotating local frame. This certifies
// that path, not an arbitrary unobserved engine trajectory.
internal readonly partial struct CameraEnvelope
{
    private const int RotationDepth=10, RotationBudget=128;
    private const float RotationRoundoff=.00005f;

    internal PoseSweep SweepPose(in CameraEnvelope next,in MotionTriangle triangle)
    {
        int budget=RotationBudget+1;
        return SweepPose(next,triangle,ref budget);
    }

    internal PoseSweep SweepPose(in CameraEnvelope next,in MotionTriangle triangle,ref int budget,float padding=0f)
    {
        if (budget<=0 || !float.IsFinite(padding) || padding<0f) return PoseSweep.Unresolved;
        budget--;
        if (!Valid || !next.Valid || !TryBasis(out var q0) || !next.TryBasis(out var q1))
            return PoseSweep.Unresolved;
        if (Quaternion.Dot(q0,q1)<0f) q1=new(-q1.X,-q1.Y,-q1.Z,-q1.W);
        // 4*chord bounds the full shortest-arc angle, including the near-
        // parallel normalized-lerp branch of Quaternion.Slerp.
        var chord=new Vector4(q1.X-q0.X,q1.Y-q0.Y,q1.Z-q0.Z,q1.W-q0.W);
        float angleBound=4f*chord.Length();
        Span<Vector3> a=stackalloc Vector3[4], b=stackalloc Vector3[4];
        LocalCorners(q0,a); next.LocalCorners(q1,b);
        float radius=0f, morph=0f;
        for(int i=0;i<4;i++)
        {
            radius=MathF.Max(radius,MathF.Max(a[i].Length(),b[i].Length()));
            morph=MathF.Max(morph,Vector3.Distance(a[i],b[i]));
        }
        float speed=Vector3.Distance(_eye,next._eye)+radius*angleBound+morph;
        if (!float.IsFinite(speed)) return PoseSweep.Unresolved;
        var start=SweepTriangle(triangle.A,triangle.B,triangle.C,Vector3.Zero,out _,padding);
        var end=next.SweepTriangle(triangle.A,triangle.B,triangle.C,Vector3.Zero,out _,padding);
        if (start==EnvelopeContact.Invalid || end==EnvelopeContact.Invalid) return PoseSweep.Unresolved;
        if (start!=EnvelopeContact.Clear || end!=EnvelopeContact.Clear) return PoseSweep.Contact;
        int allowance=Math.Min(RotationBudget,budget), remaining=allowance;
        var result=Interval(_eye,next._eye,q0,q1,a,b,triangle,speed,0f,1f,0,ref remaining,padding);
        budget-=allowance-Math.Max(0,remaining);
        return result;
    }

    private bool TryBasis(out Quaternion q)
    {
        q=default;
        Vector3 x=Vector3.Normalize(_b-_a);
        Vector3 z=Vector3.Normalize(Vector3.Cross(x,_d-_a));
        Vector3 y=Vector3.Cross(z,x);
        if (!FiniteWallFace.Finite(x)||!FiniteWallFace.Finite(y)||!FiniteWallFace.Finite(z)) return false;
        q=Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(
            x.X,x.Y,x.Z,0,y.X,y.Y,y.Z,0,z.X,z.Y,z.Z,0,0,0,0,1)));
        return float.IsFinite(q.LengthSquared());
    }

    private void LocalCorners(Quaternion rotation,Span<Vector3> corners)
    {
        var inv=Quaternion.Conjugate(rotation);
        corners[0]=Vector3.Transform(_a,inv); corners[1]=Vector3.Transform(_b,inv);
        corners[2]=Vector3.Transform(_c,inv); corners[3]=Vector3.Transform(_d,inv);
    }

    private static PoseSweep Interval(Vector3 eye0,Vector3 eye1,Quaternion q0,Quaternion q1,
        ReadOnlySpan<Vector3> a,ReadOnlySpan<Vector3> b,in MotionTriangle triangle,float speed,
        float lo,float hi,int depth,ref int budget,float padding)
    {
        if (budget--<=0) return PoseSweep.Unresolved;
        float mid=(lo+hi)*.5f;
        var q=Quaternion.Normalize(Quaternion.Slerp(q0,q1,mid));
        Span<Vector3> offsets=stackalloc Vector3[4];
        for(int i=0;i<4;i++) offsets[i]=Vector3.Transform(Vector3.Lerp(a[i],b[i],mid),q);
        if (!TryCreateRelative(Vector3.Lerp(eye0,eye1,mid),offsets,out var pose))
            return PoseSweep.Unresolved;
        // Each point of this convex pyramid moves at most speed*dt from
        // its corresponding midpoint point. SAT with padded supports is
        // a sufficient separation certificate, not a sampled-only check.
        float pad=speed*(hi-lo)*.5f+RotationRoundoff+padding;
        var bound=pose.SweepTriangle(triangle.A,triangle.B,triangle.C,Vector3.Zero,out _,pad);
        if (bound==EnvelopeContact.Clear) return PoseSweep.Clear;
        if (bound==EnvelopeContact.Invalid) return PoseSweep.Unresolved;
        var exact=pose.SweepTriangle(triangle.A,triangle.B,triangle.C,Vector3.Zero,out _,padding);
        if (exact==EnvelopeContact.Invalid) return PoseSweep.Unresolved;
        if (exact!=EnvelopeContact.Clear) return PoseSweep.Contact;
        if (depth>=RotationDepth) return PoseSweep.Unresolved;
        var left=Interval(eye0,eye1,q0,q1,a,b,triangle,speed,lo,mid,depth+1,ref budget,padding);
        if (left!=PoseSweep.Clear) return left;
        return Interval(eye0,eye1,q0,q1,a,b,triangle,speed,mid,hi,depth+1,ref budget,padding);
    }
}
#endif
