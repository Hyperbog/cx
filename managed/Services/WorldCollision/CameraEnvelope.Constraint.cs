#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal enum EyeConstraint { Unknown, Desired, Limited, AnchorContact, TransitionBlocked }
internal readonly record struct EyeConstraintResult(EyeConstraint Kind,Vector3 Position,int Work);

// Offline candidate only. Caller supplies a known same-side anchor, the previous
// view, and static triangles covering BOTH trajectories in one scene revision.
// Even a clear result has no runtime geometry or publication authority.
internal readonly partial struct CameraEnvelope
{
    internal EyeConstraintResult ConstrainFrom(Vector3 anchor,in CameraEnvelope previous,
        ReadOnlySpan<MotionTriangle> faces,int budget)
    {
        int remaining=budget;
        EyeConstraintResult Stop(EyeConstraint reason=EyeConstraint.Unknown)
            =>new(reason,default,budget-remaining);
        if(!Valid||!previous.Valid||!FiniteWallFace.Finite(anchor)||faces.IsEmpty||budget<faces.Length)
            return Stop();
        // Keep the desired lens and orientation throughout the anchor sweep.
        Span<Vector3> corners=stackalloc Vector3[]{_a,_b,_c,_d};
        var origin=new CameraEnvelope(anchor,corners);
        Vector3 displacement=_eye-anchor;
        if(!FiniteWallFace.Finite(displacement))return Stop();
        float low=0,high=1;
        CameraEnvelope selected=origin;
        bool limited=false;
        // Test the original pose first. Search only verified clear prefixes.
        // Never interpolate a correction through a wall behind the anchor.
        for(int step=0;step<=12;step++)
        {
            float fraction=step==0?1:(low+high)*.5f;
            Vector3 target=step==0?_eye:anchor+displacement*fraction;
            var candidate=new CameraEnvelope(target,corners);
            bool hit=false;
            foreach(ref readonly var face in faces)
            {
                if(remaining<2)return Stop();
                remaining-=2;
                var sweep=origin.SweepTriangle(face.A,face.B,face.C,target-anchor,out _);
                var end=candidate.SweepTriangle(face.A,face.B,face.C,Vector3.Zero,out _);
                if(sweep==EnvelopeContact.Invalid||end==EnvelopeContact.Invalid)return Stop();
                if(sweep==EnvelopeContact.InitialContact)return Stop(EyeConstraint.AnchorContact);
                hit|=sweep!=EnvelopeContact.Clear||end!=EnvelopeContact.Clear;
            }
            if(hit){limited=true;high=fraction;}
            else
            {
                selected=candidate;
                low=fraction;
                if(step==0)break;
            }
        }
        // The anchor chord cannot certify a rotating or changing lens arriving
        // from the last displayed pose. Reject any unsupported transition.
        foreach(ref readonly var face in faces)
        {
            var result=previous.SweepPose(selected,face,ref remaining);
            if(result==PoseSweep.Unresolved)return Stop();
            if(result==PoseSweep.Contact)return Stop(EyeConstraint.TransitionBlocked);
        }
        return new(limited?EyeConstraint.Limited:EyeConstraint.Desired,selected._eye,budget-remaining);
    }
}
#endif
