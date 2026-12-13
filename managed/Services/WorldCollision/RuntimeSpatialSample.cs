#if CX_CONTACT_CAPTURE
using System;
using System.Diagnostics;
using System.Numerics;
using CX.Alloy.Db;
using CX.Framework;

namespace CX.Services.WorldCollision;

// Cold, opt-in diagnostic. One attempted capture per lifecycle; no sync,
// native write, future interval, or reuse of a prior frame's geometry.
internal sealed class RuntimeSpatialSample
{
    internal static readonly KnobGroup G=KnobGroup.Declare("efpreview","Controls","Enhanced First Person",
        order: 521,title: "Final-view diagnostic review");
    internal static readonly Knob<bool> SpatialReview=G.Toggle("spatial","Sample folded spatial geometry",
        false,Tier.ChatOnly,Effect.Restart,
        help: "Diagnostic only: one attempted sample per evidence lifecycle. May briefly hitch. Never authorizes movement.");
    private static bool Enabled=>SpatialReview.Boot;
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
    internal FinalViewReview Retire(in FramePublicationReceipt frame,ReadOnlySpan<EffectiveViewReceipt> views)
    {
        try
        {
            bool associated=_owner!=null&&_owner.MatchesRetiredGeometry(_review.Revision,in frame);
            var blockers=_review.Blockers|FinalViewReview.Assess(associated,
                frame.WorldListAcceptanceObserved,_review.Revision,_review.Gaps,_review.Ms,_review.Bytes);
            if(!CoversAll(in frame,views))blockers|=FinalViewBlocker.EffectiveEnvelope;
            return _review with { Blockers=blockers };
        }
        catch(Exception)
        {
            return _review with { Blockers=_review.Blockers|FinalViewReview.Assess(false,false,
                _review.Revision,_review.Gaps,_review.Ms,_review.Bytes)|
                FinalViewBlocker.CaptureFault|FinalViewBlocker.EffectiveEnvelope };
        }
    }
    private bool CoversAll(in FramePublicationReceipt frame,ReadOnlySpan<EffectiveViewReceipt> views)
    {
        if(_review.Revision==default||!frame.WorldListAcceptanceObserved||!frame.Intent.Associated||
            frame.Epoch!=_review.Epoch||frame.Frame!=_review.Frame||
            frame.Views<=0||frame.Views>views.Length)return false;
        var intent=frame.Intent.Value;int n=0;
        for(int i=0;i<frame.Views;i++)
        {
            var v=views[i];if(!v.Valid)continue;
            if(v.Epoch!=frame.Epoch||v.Frame!=frame.Frame||v.Index!=i||
                v.Scene!=intent.Scene.Value||v.Camera!=intent.Camera.Value||v.Eye!=intent.Eye||
                !FinalViewReview.CoversEffective(_review.Lo,_review.Hi,v.Eye,v.EffectiveView,v.EffectiveProjection))
                return false;
            n++;
        }
        return n>0&&n==frame.WorldViews;
    }
}
#endif
