#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

[Flags]
internal enum FramePublicationGap
{
    None=0, Scope=1, Omitted=2, Fold=4, WorldView=8, Order=16,
    PassMissing=32, DrawIncomplete=64, UnsupportedPath=128
}

// Retrospective CPU-side receipt only. A delegate returning is not a GPU
// submission, presentation, collision clearance or future movement permit.
internal readonly record struct FramePublicationReceipt(long Epoch, long Frame,
    int Views, int WorldViews, int PassReturns, FramePublicationGap Gaps, bool Released,
    int AcceptedWorldLists, WorldSubmitGap SubmissionGaps,FoldedGeometryMarks Geometry=default,bool MarkedGeometryStable=false,CameraIntentReceipt Intent=default)
{
    internal bool OrderedPassReturnsObserved => Released && Epoch>0 &&
        WorldViews>0 && PassReturns==WorldViews && Gaps==0;
    internal bool WorldListAcceptanceObserved => OrderedPassReturnsObserved &&
        AcceptedWorldLists==WorldViews && SubmissionGaps==0;
    internal bool RendererAuthority => false;
    internal bool EnforcementEnabled => false;
}

internal sealed class FramePublicationEvidence
{
    private readonly record struct View(uint Scene,uint Camera,bool World,bool Perspective,
        Vector3 Eye,Quaternion Rotation,float Fovy,Matrix4x4 Matrix,Matrix4x4 Projection,int X,int Y,int W,int H)
    {
        internal static View Of(in RenderSnapshot.ViewRec v) =>
            new(v.Scene.Value,v.Camera.Value,v.World,v.Perspective,v.CamPos,v.CamRot,v.Fovy,v.View,v.Proj,v.X,v.Y,v.W,v.H);
    }
    private readonly View[] _views = new View[RenderSnapshot.MaxViews];
    private readonly EffectiveViewReceipt[] _effective = new EffectiveViewReceipt[RenderSnapshot.MaxViews];
    private long _epoch,_frame;
    private int _thread,_count,_world,_returns,_next;
    private bool _foldStarted,_foldReturned,_sealed,_drawing,_ended;
    private FramePublicationGap _gaps;
    private int _accepted;
    private WorldSubmitGap _submissionGaps;
    private FoldedGeometryMarks _geometry;
    private bool _geometryStable;
    private CameraIntentObservation _intent;
    internal RuntimeSpatialSample? SpatialSample { get; private set; }
    internal void CaptureSpatial(RenderSnapshot.Frame f)
    { if(_foldReturned&&_geometryStable)SpatialSample=RuntimeSpatialSample.TryCapture(_intent.Receipt,f); }
    internal void BeginIntent()=>_intent.Begin();
    internal void RecordIntent(CameraIntentValue v)=>_intent.Record(v,_epoch,_frame);
    internal void CheckIntentNative()
    { if(_intent.Receipt.Associated)_intent.Check(_intent.Receipt.Value.NativeAtFold(),CameraIntentGap.Scope); }
    internal void CheckIntentDb(long epoch,long frame)
    {
        if(_intent.Receipt.Associated)
            _intent.Check(Current(epoch,frame)&&_intent.Receipt.Value.MatchesDb(),CameraIntentGap.Mutation);
    }

    internal void Reset()
    {
        _epoch=0; _frame=0; _thread=_count=_world=_returns=_next=0;
        _foldStarted=_foldReturned=_sealed=_drawing=_ended=false; _gaps=0;
        _accepted=0; _submissionGaps=0;
        _geometry=default;_geometryStable=false;_intent=default;SpatialSample=null;
    }
    private bool Current(long epoch,long frame) =>
        _epoch>0 && _epoch==epoch && _frame==frame && _thread==Environment.CurrentManagedThreadId;
    internal void Begin(long epoch,long frame)
    {
        if(_epoch==0)
        { _epoch=epoch; _frame=frame; _thread=Environment.CurrentManagedThreadId; }
        if(!Current(epoch,frame)||_sealed) _gaps|=FramePublicationGap.Scope;
    }
    internal void Omit()=>_gaps|=FramePublicationGap.Omitted;
    internal void Unsupported()=>_gaps|=FramePublicationGap.UnsupportedPath;
    internal void BeforeFold()
    {
        if(_foldStarted) _gaps|=FramePublicationGap.Fold;
        _foldStarted=true;
    }
    internal void AfterFold(bool returned)
    {
        _foldReturned=_foldStarted&&returned;
        if(!_foldReturned) _gaps|=FramePublicationGap.Fold;
    }
    internal void MarkFoldedGeometry(FoldedGeometryMarks marks)
    { _geometry=marks;_geometryStable=_foldReturned&&marks.Scene.Frame==_frame; }
    internal void CheckGeometry(FoldedGeometryMarks marks)
    { if(_geometry!=marks)_geometryStable=false; }
    internal void Seal(long epoch,RenderSnapshot.Frame f,bool stopping)
    {
        if(!Current(epoch,f.Index)||stopping||_sealed) _gaps|=FramePublicationGap.Scope;
        if(!_foldReturned) _gaps|=FramePublicationGap.Fold;
        _sealed=true;
        if(f.ViewCount<0||f.ViewCount>_views.Length)
        { _gaps|=FramePublicationGap.Order; return; }
        _count=f.ViewCount;
        for(int i=0;i<_count;i++)
        {
            _effective[i]=default;
            var v=_views[i]=View.Of(in f.Views[i]);
            if(!v.World)continue;
            _world++;
            _intent.Check(_intent.Receipt.Value.MatchesView(in f.Views[i]),CameraIntentGap.View);
            if(!v.Perspective||v.Scene==0||v.Camera==0||v.W<=0||v.H<=0)
                _gaps|=FramePublicationGap.WorldView;
        }
        if(_world==0) { _gaps|=FramePublicationGap.WorldView;_intent.Check(false,CameraIntentGap.View); }
    }
    internal void BeginDraw(long epoch,long frame)
    {
        if(!Current(epoch,frame)||!_sealed||_drawing||_ended)
        { _gaps|=FramePublicationGap.Scope; return; }
        _drawing=true;
    }
    internal void Note(long epoch,long frame,int index,in RenderSnapshot.ViewRec v,bool passReturned,WorldSubmitReceipt submission=default)
    {
        if(!Current(epoch,frame)||!_drawing||_ended)
        { _gaps|=FramePublicationGap.Scope; return; }
        if(index!=_next||index<0||index>=_count||_views[index]!=View.Of(in v))
        { _gaps|=FramePublicationGap.Order; return; }
        _next++;
        if(!v.World)return;
        if(passReturned)_returns++;else _gaps|=FramePublicationGap.PassMissing;
        if(submission.Accepted && passReturned)
        {
            _accepted++;
            var source=_views[index];
            _effective[index]=new(_epoch,_frame,index,source.Scene,source.Camera,source.Eye,
                source.Matrix,source.Projection,submission.EffectiveView,submission.EffectiveProjection,submission.Screen,submission.GraphicsSignal);
        }
        else _submissionGaps|=submission.Gaps|WorldSubmitGap.Missing;
    }
    internal void EndDraw(long epoch,long frame,bool completed)
    {
        if(!Current(epoch,frame)||!_drawing||_ended)
            _gaps|=FramePublicationGap.Scope;
        _ended=true;
        if(!completed||_next!=_count) _gaps|=FramePublicationGap.DrawIncomplete;
    }
    internal BackendPresentationStamp CopyEffective(in FramePublicationReceipt receipt,Span<EffectiveViewReceipt> output)
    {
        output.Clear();
        if(!receipt.WorldListAcceptanceObserved||receipt.Epoch!=_epoch||receipt.Frame!=_frame||
            receipt.Views!=_count||output.Length<_count)return default;
        BackendPresentationStamp common=default;bool matched=true;int n=0;
        for(int i=0;i<_count;i++)
        {
            if(!_views[i].World)continue;
            var v=_effective[i];output[i]=v;
            if(!v.Valid||!v.Screen.Valid||(n>0&&v.Screen!=common))matched=false;
            if(n++==0)common=v.Screen;
        }
        return matched&&n==receipt.WorldViews?common:default;
    }
    internal FramePublicationReceipt Release(long epoch,long frame)
    {
        if(_epoch!=epoch||_frame!=frame||!_sealed) return default;
        if(!Current(epoch,frame)) _gaps|=FramePublicationGap.UnsupportedPath;
        if(!_ended) _gaps|=FramePublicationGap.DrawIncomplete;
        _intent.Check(_gaps==0&&_geometryStable,CameraIntentGap.Mutation);
        return new(_epoch,_frame,_count,_world,_returns,_gaps,true,_accepted,_submissionGaps,_geometry,_geometryStable&&_gaps==0,_intent.Receipt);
    }
}
#endif
