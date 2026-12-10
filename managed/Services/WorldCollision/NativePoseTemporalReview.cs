#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

[Flags]
internal enum PoseWriterGap { None=0,RunCount=1,Behavior=2,LookAt=4,Layer=8,Visual=16,Sync=32,RunMutation=64,AttachmentMutation=128 }
internal readonly record struct TemporalPoseStamp(uint Owner,uint Scene,long Frame,int Thread,
    long Begin,long End,int Attempts,PoseWriterGap Writers,long RunGeneration=0,long AttachmentRevision=0);
internal enum TemporalPoseResult
{
    MissingInput,MissingWalk,ConflictingWalk,Identity,Frame,Thread,Order,
    MovementChanged,PoseIncomplete,PoseRepeated,UnsupportedWriter,Changed,Consumed,OrderedSample
}

// Thread-local sequence only, never a cross-thread wall clock or a lease.
// Every consumer also checks the managed thread identity and frame.
internal static class PoseTemporalClock
{
    [ThreadStatic] private static long _order;
    internal static long Next()=>++_order;
}

// One strict input -> completed native walk readback -> completed actor
// animation step -> CPU publication observation. OrderedSample is NOT
// causality, a predicted animation interval or movement authority.
internal struct NativePoseTemporalReview
{
    private CoordinatedKey _key;
    private long _input,_frame,_begin,_walk;
    private int _thread;
    private Vector3 _root;
    private bool _conflict,_edited,_consumed;
    private WalkBoundaryEvidence _evidence;
    internal void Begin(CoordinatedKey key,long input,long frame,int thread,long order)
    {
        this=default;
        if(!key.Valid||input<=0||frame<0||thread<=0||order<=0)return;
        _key=key;_input=input;_frame=frame;_thread=thread;_begin=order;
    }
    internal void Walk(CoordinatedKey key,long input,long frame,int thread,long order,
        Vector3 root,WalkBoundaryEvidence evidence,bool edited)
    {
        if(_input<=0||key!=_key||input!=_input||frame!=_frame||thread!=_thread||
            order<=_begin||_walk!=0||_consumed){_conflict=true;return;}
        _walk=order;_root=root;_evidence=evidence;_edited=edited;
    }
    internal TemporalPoseResult Associate(CoordinatedKey key,long input,long frame,int thread,
        long publication,uint scene,uint body,Vector3 root,TemporalPoseStamp pose)
    {
        if(_input<=0)return TemporalPoseResult.MissingInput;
        if(_consumed)return TemporalPoseResult.Consumed;
        _consumed=true;
        if(key!=_key||input!=_input||body==0||scene==0)return TemporalPoseResult.Identity;
        if(_conflict)return TemporalPoseResult.ConflictingWalk;
        if(_walk==0)return TemporalPoseResult.MissingWalk;
        if(frame!=_frame)return TemporalPoseResult.Frame;
        if(thread!=_thread)return TemporalPoseResult.Thread;
        if(_edited||(_evidence!=WalkBoundaryEvidence.NativeNoProgress&&
            _evidence!=WalkBoundaryEvidence.NativeProgress)||
            !FiniteWallFace.Finite(root)||root!=_root)return TemporalPoseResult.MovementChanged;
        if(pose.Begin<=0||pose.End<=pose.Begin)return TemporalPoseResult.PoseIncomplete;
        if(pose.Owner!=body||pose.Scene!=scene)return TemporalPoseResult.Identity;
        if(pose.Frame!=frame)return TemporalPoseResult.Frame;
        if(pose.Thread!=thread)return TemporalPoseResult.Thread;
        if(pose.Attempts!=1)return TemporalPoseResult.PoseRepeated;
        if(pose.Writers!=PoseWriterGap.None||pose.RunGeneration<=0||!AttachmentContinuity.Same(pose.AttachmentRevision,pose.AttachmentRevision))return TemporalPoseResult.UnsupportedWriter;
        if(_walk<=_begin||pose.Begin<=_walk||publication<=pose.End)return TemporalPoseResult.Order;
        return TemporalPoseResult.OrderedSample;
    }
}
#endif
