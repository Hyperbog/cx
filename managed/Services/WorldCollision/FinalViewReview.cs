#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

[Flags]
internal enum FinalViewBlocker
{
    None=0, NativeUnattested=1, GeometryIncomplete=2, SpatialMissing=4, Association=8,
    Submission=16, TimeBudget=32, AllocationBudget=64, InvalidRegion=128, CaptureFault=256, EffectiveEnvelope=512
}
internal readonly record struct FinalViewReview(long Epoch,long Frame,GeometryRevision Revision,
    GeometryGap Gaps,Vector3 Lo,Vector3 Hi,double Ms,long Bytes,FinalViewBlocker Blockers)
{
    internal bool Available=>Epoch>0;
    internal bool RendererAuthority=>false;
    // Test the actual submitted reversed-Z near plane; padding is not a proof.
    internal static bool CoversEffective(Vector3 lo,Vector3 hi,Vector3 eye,
        in Matrix4x4 view,in Matrix4x4 projection)
    {
        if(!FiniteWallFace.Finite(lo)||!FiniteWallFace.Finite(hi)||
            lo.X>hi.X||lo.Y>hi.Y||lo.Z>hi.Z||
            !CameraEnvelope.TryProjectedReversedZ(eye,view,projection,out var envelope)||
            !envelope.TrySweptBounds(Vector3.Zero,out var a,out var b))return false;
        return a.X>=lo.X&&a.Y>=lo.Y&&a.Z>=lo.Z&&b.X<=hi.X&&b.Y<=hi.Y&&b.Z<=hi.Z;
    }
    internal bool EnforcementEnabled=>false;
    internal static FinalViewBlocker Assess(bool associated,bool submitted,GeometryRevision revision,
        GeometryGap gaps,double ms,long bytes)
    {
        var b=FinalViewBlocker.NativeUnattested;
        if(gaps!=0)b|=FinalViewBlocker.GeometryIncomplete;
        if(revision==default)b|=FinalViewBlocker.SpatialMissing;
        if(!associated)b|=FinalViewBlocker.Association;
        if(!submitted)b|=FinalViewBlocker.Submission;
        if(!double.IsFinite(ms)||ms<0||ms>1)b|=FinalViewBlocker.TimeBudget;
        if(bytes<0||bytes>65536)b|=FinalViewBlocker.AllocationBudget;
        return b;
    }
}
#endif
