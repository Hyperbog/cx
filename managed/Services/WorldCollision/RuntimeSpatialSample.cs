#if CX_CONTACT_CAPTURE
using System;
using System.Diagnostics;
using System.Numerics;
using CX.Alloy.Db;

namespace CX.Services.WorldCollision;

[Flags]
internal enum FinalViewBlocker
{
    None=0, NativeUnattested=1, GeometryIncomplete=2, SpatialMissing=4, Association=8,
    Submission=16, TimeBudget=32, AllocationBudget=64, InvalidRegion=128, CaptureFault=256
}
internal readonly record struct FinalViewReview(long Epoch,long Frame,GeometryRevision Revision,
    GeometryGap Gaps,Vector3 Lo,Vector3 Hi,double Ms,long Bytes,FinalViewBlocker Blockers)
{
    internal bool RendererAuthority=>false;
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

// Cold, opt-in diagnostic. One attempted capture per lifecycle; no sync,
// native write, future interval, or reuse of a prior frame's geometry.
internal sealed class RuntimeSpatialSample
{
    private static readonly bool Enabled=Environment.GetEnvironmentVariable("CX_EFP_SPATIAL_REVIEW")=="1";
    private static long _attemptEpoch;
    private SceneSpatialReference? _owner;
    private FinalViewReview _review;
    private RuntimeSpatialSample(CameraIntentValue intent)
    { _review=new(intent.Epoch,intent.Frame,default,GeometryGap.SceneInventory|GeometryGap.Material|GeometryGap.Dynamic,
        default,default,0,0,FinalViewBlocker.NativeUnattested|FinalViewBlocker.SpatialMissing); }

    internal static RuntimeSpatialSample? TryCapture(CameraIntentReceipt intent,RenderSnapshot.Frame f)
    {
        if(!Enabled||!intent.Associated||intent.Value.Epoch==_attemptEpoch)return null;
        _attemptEpoch=intent.Value.Epoch;
        return Capture(intent.Value,f);
    }
    internal static RuntimeSpatialSample Capture(CameraIntentValue intent,RenderSnapshot.Frame f)
    {
        long t=Stopwatch.GetTimestamp(),alloc=GC.GetAllocatedBytesForCurrentThread();
        var s=new RuntimeSpatialSample(intent);
        try
        {
            Vector3 lo=intent.Root,hi=intent.Root;int worlds=0;
            for(int i=0;i<f.ViewCount&&i<f.Views.Length;i++)
            {
                ref var v=ref f.Views[i];if(!v.World)continue;
                if(!intent.MatchesView(in v)||!CameraEnvelope.TryProjected(v.CamPos,v.View,v.Proj,out var lens)||
                    !lens.TrySweptBounds(Vector3.Zero,out var a,out var b))
                {s._review=s._review with { Blockers=s._review.Blockers|FinalViewBlocker.InvalidRegion };return s;}
                lo=Vector3.Min(lo,a);hi=Vector3.Max(hi,b);worlds++;
            }
            lo-=Vector3.One;hi+=Vector3.One;
            var span=hi-lo;
            if(worlds==0||f.Index!=intent.Frame||f.ViewCount>f.Views.Length||
                !FiniteWallFace.Finite(lo)||!FiniteWallFace.Finite(hi)||span.X>8||span.Y>8||span.Z>8)
            {s._review=s._review with { Blockers=s._review.Blockers|FinalViewBlocker.InvalidRegion };return s;}
            s._owner=new((ulong)intent.Epoch,intent.Scene,lo,hi);
            var revision=s._owner.Refresh(foldedOnly:true);
            s._review=s._review with { Revision=revision,Gaps=s._owner.ObservedGaps,Lo=lo,Hi=hi,
                Blockers=revision==default?FinalViewBlocker.SpatialMissing:FinalViewBlocker.None };
        }
        catch(Exception)
        {s._owner=null;s._review=s._review with { Blockers=s._review.Blockers|FinalViewBlocker.CaptureFault };}
        finally
        {s._review=s._review with { Ms=Stopwatch.GetElapsedTime(t).TotalMilliseconds,
            Bytes=GC.GetAllocatedBytesForCurrentThread()-alloc };}
        return s;
    }
    internal FinalViewReview Sample=>_review;
    internal FinalViewReview Retire(in FramePublicationReceipt frame)
    {
        bool associated=_owner!=null&&_owner.MatchesRetiredGeometry(_review.Revision,in frame);
        return _review with { Blockers=_review.Blockers|FinalViewReview.Assess(associated,
            frame.WorldListAcceptanceObserved,_review.Revision,_review.Gaps,_review.Ms,_review.Bytes) };
    }
}
#endif
