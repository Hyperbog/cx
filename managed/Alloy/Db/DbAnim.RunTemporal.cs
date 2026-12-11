#if CX_CONTACT_CAPTURE
using System;
using CX.Alloy.Mdl;
using CX.Services.Anim;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

public static unsafe partial class DbAnim
{
    private readonly record struct TemporalRun(uint Owner,long Token,RunIntervalState Before,
        RunIntervalState Posed,int PoseCalls,AnimDef? Clip=null,ModelDef? Model=null,
        ModelCache.AnimBinding? Binding=null,bool Curves=false);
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
        _temporalRun[i]=t with { Posed=state,PoseCalls=Math.Min(t.PoseCalls+1,2),
            Clip=anim,Model=null,Binding=null,Curves=AnimKnobs.Curves.V };
    }

    // The binding used by Pose itself, not a later lookup by clip name.
    private static void NoteExecutedBinding(DbId obj,AnimDef anim,ModelDef model,ModelCache.AnimBinding binding)
    {
        int i=obj.Index;var t=_temporalRun[i];var s=_temporalPose[i];
        if(t.Owner!=obj.Value||t.Token!=s.Begin||s.End!=0||s.Owner!=obj.Value||
            s.Frame!=RenderSnapshot.FrameSeq||s.Thread!=Environment.CurrentManagedThreadId||
            t.PoseCalls!=1||!ReferenceEquals(t.Clip,anim)||t.Curves!=AnimKnobs.Curves.V)return;
        _temporalRun[i]=t with { Model=model,Binding=binding };
    }

    private static bool ExecutedRun(DbId obj,TemporalPoseStamp pose,out TemporalRun run)
    {
        run=default;
        if(!SceneDb.Objects.Valid(obj)||pose.Owner!=obj.Value||pose.Begin<=0||pose.End<=pose.Begin||
            pose.Attempts!=1||pose.Writers!=PoseWriterGap.None||pose.RunGeneration<=0||
            pose.Frame!=RenderSnapshot.FrameSeq||pose.Thread!=Environment.CurrentManagedThreadId||
            ReadTemporalPose(obj)!=pose)return false;
        int i=obj.Index;var r=_temporalRun[i];
        if(r.Owner!=obj.Value||r.Token!=pose.Begin||r.Posed.Generation!=pose.RunGeneration||
            !RunIntervalReference.Continuous(r.Before,r.Posed,ReadRunState(i),r.PoseCalls)||
            r.Binding==null||r.Clip==null||r.Model==null||r.Curves!=AnimKnobs.Curves.V||
            !ReferenceEquals(r.Model,SceneDb.ObjModel[i])||
            !ReferenceEquals(r.Clip,_rAnim[Slot(i,0)])||
            !ReferenceEquals(r.Binding,ModelCache.Bind(r.Model,r.Clip)))return false;
        run=r;return true;
    }
}
#endif
