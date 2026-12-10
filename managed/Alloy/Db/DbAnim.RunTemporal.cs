#if CX_CAMERA_MOTION_REVIEW
using System;
using CX.Alloy.Mdl;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

public static unsafe partial class DbAnim
{
    private readonly record struct TemporalRun(uint Owner,long Token,RunIntervalState Before,
        RunIntervalState Posed,int PoseCalls);
    private static readonly TemporalRun[] _temporalRun=new TemporalRun[SceneDb.MaxObjects];
    private static readonly long[] _runGeneration=new long[SceneDb.MaxObjects];

    // Do not reset on slot reuse. No arithmetic wrap can resurrect a
    // generation: exhausted counters remain permanently unqualified.
    private static void BumpTemporalRun(int i)
    {
        if(_runGeneration[i]<long.MaxValue)_runGeneration[i]++;
    }
    private static RunIntervalState ReadRunState(int i)
    {
        long gen=_runGeneration[i];
        if(gen<=0||gen==long.MaxValue||_runN[i]!=1||_block[i]<0||_block[i]>=MaxBlocks)return default;
        int s=Slot(i,0);var anim=_rAnim[s];
        if(anim==null)return default;
        return new(gen,1,_rFlags[s],_rRate[s],_rBlend[s],_rPosScale[s],_rDone[s],
            _rPrev[s],_rTime[s],anim.Length);
    }
    // Record the actual pose invocation and weight, before key events.
    // An unmatched invocation must not be attributed to an old stamp.
    private static void NoteTemporalRunPose(DbId obj,AnimDef anim,int s,float weight)
    {
        int i=obj.Index;var t=_temporalRun[i];var stamp=_temporalPose[i];
        if(t.Owner!=obj.Value||stamp.Owner!=obj.Value||t.Token!=stamp.Begin||
            stamp.End!=0||stamp.Frame!=RenderSnapshot.FrameSeq||
            stamp.Thread!=Environment.CurrentManagedThreadId)return;
        var state=ReadRunState(i);
        if(state.Generation<=0||s!=Slot(i,0)||!ReferenceEquals(_rAnim[s],anim)||weight!=1f)
            state=default;
        _temporalRun[i]=t with { Posed=state,PoseCalls=Math.Min(t.PoseCalls+1,2) };
    }
}
#endif
