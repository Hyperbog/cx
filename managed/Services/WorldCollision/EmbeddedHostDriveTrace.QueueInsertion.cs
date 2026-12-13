#if CX_CAMERA_MOTION_REVIEW
using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using CX.Framework;

namespace CX.Services.WorldCollision;

public sealed unsafe partial class EmbeddedHostDriveTrace
{
    internal static readonly KnobGroup QueueReviewGroup=KnobGroup.Declare("efpqueue","Controls","Enhanced First Person",
        order:522,title:"Host queue diagnostic");
    internal static readonly Knob<bool> QueueReview=QueueReviewGroup.Toggle("insertion","Observe isolated host queue insertion",
        false,Tier.ChatOnly,Effect.Restart,help:"Experimental read-only diagnostic; at most eight attempts. No movement authority.");
    private static delegate* unmanaged<nint,nint,nint> _queueAddTail;
    private static HostQueueCopyLayout _queueLayout;
    private static bool _queueReady;
    private static int _queueAttempts;
    private static readonly HostInsertionOverlap _queueOverlap=new();
    private static readonly HostInsertionHistoryReference _queueHistory=new();
    [ThreadStatic] private static QueueCall? _queueCall;
    private sealed class QueueCall(nint actor,long receive,long epoch,ClientArea local)
    {
        internal readonly nint Actor=actor;
        internal readonly long Receive=receive,Epoch=epoch;
        internal readonly ClientArea Local=local;
        internal int Calls;
        internal bool Candidate,Invalid;
        internal long TailMark;
        internal HostInsertionHistory History;
    }
    private static void InstallQueueInsertion(ExtenderLog log,HookService hooks)
    {
        if(!QueueReview.Boot||!EngineLayout.TryHostQueueCopyLayout(log,out _queueLayout)||
            !EmbeddedDriveWindows.BindQueueInsertion(log))return;
        _queueAddTail=(delegate* unmanaged<nint,nint,nint>)hooks.InstallAt(EmbeddedDriveWindows.QueueAddTail,
            (nint)(delegate* unmanaged<nint,nint,nint>)&OnQueueAddTail,"EFP isolated AddTail diagnostic");
        _queueReady=_queueAddTail!=null;
        log.Info(_queueReady?"[efp-queue] insertion probe prepared; no authority":"[efp-queue] preparation failed");
    }
    private static bool QueueCurrent(QueueCall c)=>!c.Invalid&&_receive.Serial==c.Receive&&_receive.Actor==c.Actor&&
        _receive.Epoch==c.Epoch&&StableControllerEpoch()==c.Epoch&&
        ReferenceEquals(_receiveClient,c.Local)&&ReferenceEquals(Volatile.Read(ref _area),c.Local)&&
        Environment.TickCount64-c.Local.Tick>=0&&Environment.TickCount64-c.Local.Tick<LeaseMs&&SinglePlayer();
    private static int QueueObservedAddDrive(nint actor,ushort group,Vector3* point,int heading,int sequence,int flags,int count,
        bool observed,long receive,long epoch)
    {
        // Nested scopes poison the outer candidate; never restore it as valid.
        if(_queueCall!=null){_queueCall.Invalid=true;return _addDrive(actor,group,point,heading,sequence,flags,count);}
        QueueCall? call=null;
        try
        {
            var local=_receiveClient;
            if(_queueReady&&observed&&local!=null&&local.Input.Active&&heading==2&&_receive.Calls==1&&
                Volatile.Read(ref _queueAttempts)<8&&Interlocked.Increment(ref _queueAttempts)<=8)
            {call=new(actor,receive,epoch,local);_queueCall=call;}
        }
        catch(Exception){_queueCall=null;call=null;}
        try
        {
            int result=_addDrive(actor,group,point,heading,sequence,flags,count);
            if(call!=null)
                try
                {
                    bool candidate=call.Candidate&&call.Calls==1&&result==1&&QueueCurrent(call)&&
                        _queueOverlap.Quiet(call.TailMark)&&_queueHistory.Add(call.History);
                    _log?.Info($"[efp-queue] receive={receive} epoch={epoch} tail_calls={call.Calls} native={result} insertion_candidate={candidate} native_authority=false");
                }
                catch(Exception){/* Diagnostic only. */}
            return result;
        }
        finally{_queueCall=null;}
    }
    [UnmanagedCallersOnly]
    private static nint OnQueueAddTail(nint list,nint payload)
    {
        long entry=_queueOverlap.Enter();
        var call=_queueCall;
        try{return ObserveQueueAddTail(list,payload,call,entry);}
        finally
        {
            _queueOverlap.Leave();
            if(call!=null&&call.Candidate&&entry>0)call.TailMark=entry+1;
        }
    }
    private static nint ObserveQueueAddTail(nint list,nint payload,QueueCall? call,long entry)
    {
        if(!_queueReady||call==null)return _queueAddTail(list,payload);
        HostQueueInsertionProbe? probe=null;
        try
        {
            if(++call.Calls!=1||!QueueCurrent(call)||!_queueOverlap.Isolated(entry))call.Invalid=true;
            else
            {
                // Receive serial labels this isolated diagnostic, NOT a
                // real session/watch or a command retirement scope.
                int thread=Environment.CurrentManagedThreadId;
                var scope=new RetirementScope(call.Receive,call.Epoch,call.Receive,
                    call.Local.ActorId,call.Local.Id,call.Local.Thread,thread);
                probe=HostQueueInsertionProbe.Open(scope,_queueLayout,(ulong)call.Actor,(ulong)list,(ulong)payload);
                if(probe==null)call.Invalid=true;
            }
        }
        catch(Exception){call.Invalid=true;}
        try
        {
            nint wrapper=_queueAddTail(list,payload); // exactly once, untouched
            try
            {
                if(probe!=null&&call.Calls==1&&QueueCurrent(call)&&_queueOverlap.Isolated(entry)&&
                    probe.Complete((ulong)wrapper,out var p,out var w)&&_queueOverlap.Isolated(entry))
                {
                    call.History=new(call.Receive,call.Epoch,call.Local.ActorId,call.Local.Id,
                        call.Local.Thread,Environment.CurrentManagedThreadId,w,p);
                    call.Candidate=true;
                }
            }
            catch(Exception){call.Invalid=true;}
            return wrapper;
        }
        finally{try{probe?.Close();}catch(Exception){call.Invalid=true;}}
    }
}
#endif
