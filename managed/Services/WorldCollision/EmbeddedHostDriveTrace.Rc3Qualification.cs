#if CX_CAMERA_MOTION_REVIEW
using System;
using System.Text;
using System.Threading;

namespace CX.Services.WorldCollision;

// Cumulative bounded counters, independent of the old audit-row budget.
// These are reachability observations, not evidence used to authorize a veto.
internal enum Rc3Metric
{
    HostUpdate,OwnerOrQueueMiss,PathMiss,StepScope,MatchedLine,NativeNotClear,NativeClear,
    ChordOrOwnerMiss,ForeignThread,ScheduleMiss,ScheduledLine,ClientBracket,LiveAttempt,
    ClientOriginMiss,SampleMiss,SampleCurrent,GeometryContact,TileMiss,TileCorroborated,
    FloorOrCurrentMiss,FinalFenceMiss,ClientVetoReturned,LiveVetoReturned,VetoReceipt,
    UpdateConfirmed,UpdateUnconfirmed,AiConfirmed,PredictionConflict,
    PredictionInstallInvoked,PredictionInstallReadback,Fault,OverlapWitness,OverlapVetoReturned,OverlapAiConfirmed,ClientOverlapCandidate,ClientOverlapBlocked,SlideCandidate,SlideSelected,NativeBlockedSlideBracket,
    OwnerDisabled,OwnerMissing,OwnerInactive,OwnerEpoch,OwnerReplaced,OwnerExpired,OwnerSession,
    OwnerRoot,OwnerController,OwnerActor,OwnerArea,OwnerVtable,OwnerAccepted,
    ActiveReadFailed,ActiveMissing,ActiveDifferent,ActiveWrongType,ActiveBadSequence,
    ActiveBadRemaining,ActiveRebuilding,ActiveChanged,ActiveInvalid,
    PathMissing,PathShape,PathEmpty,PathSequence,ScopeChanged,CaptureFault,LineShapeMiss,
    ShadowLine,ShadowNoWindow,ShadowRootMismatch,ShadowFacingMismatch,ShadowContact,ShadowUnmatched,Count
}
public sealed unsafe partial class EmbeddedHostDriveTrace
{
    private static readonly long[] Rc3Counts=new long[(int)Rc3Metric.Count];
    private static long _rc3NextSummary;
    private static int _rc3SummaryRows,_rc3ConfirmedRows;
    internal static void Rc3Count(Rc3Metric metric)
    {if(_rc3Ready)Interlocked.Increment(ref Rc3Counts[(int)metric]);}
    private static void Rc3ConfirmedDetail(Rc3RefusalReceipt v)
    {
        if(Interlocked.Increment(ref _rc3ConfirmedRows)>24)return;
        try{_log?.Info($"[efp-rc3] native_ai_refusal_confirmed host={v.HostCall} input={v.Input} root={v.Root} delta={v.Delta} sample={v.Contact.Receipt.Sample} source={(v.Contact.Receipt.Bracket.ReliefWitness.HasValue?"overlap_relief":v.Contact.Receipt.HostTile?"live_host_tile":"client_bracket")}");}
        catch(Exception){}
    }
    private static void FlushRc3Qualification()
    {
        if(!_rc3Ready||Volatile.Read(ref _rc3SummaryRows)>=120||
            Interlocked.Read(ref Rc3Counts[(int)Rc3Metric.HostUpdate])==0)return;
        long now=Environment.TickCount64,prior=Interlocked.Read(ref _rc3NextSummary);
        if(now<prior||Interlocked.CompareExchange(ref _rc3NextSummary,now+5000,prior)!=prior)return;
        if(Interlocked.Increment(ref _rc3SummaryRows)>120)return;
        try
        {
            var row=new StringBuilder("[efp-rc3-qualification] cumulative");
            for(int i=0;i<(int)Rc3Metric.Count;i++)
                row.Append(' ').Append((Rc3Metric)i).Append('=').Append(Interlocked.Read(ref Rc3Counts[i]));
            _log?.Info(row.ToString());
        }
        catch(Exception){}
    }
}
#endif
