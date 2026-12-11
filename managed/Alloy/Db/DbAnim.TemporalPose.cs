#if CX_CONTACT_CAPTURE
using System;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

public static unsafe partial class DbAnim
{
    // Only review builds, only world character steps. No allocations per
    // step; full handle identity rejects recycled object slots.
    private static readonly TemporalPoseStamp[] _temporalPose=new TemporalPoseStamp[SceneDb.MaxObjects];
    [ThreadStatic] private static TemporalPoseStamp _skinPoseScope;
    private static CX.Alloy.PalettePoseEvidence SkinPoseEvidence(DbId owner)
    {
        var s=_skinPoseScope;
        if(s.Begin<=0||!SceneDb.Objects.Valid(owner)||s.Scene!=SceneDb.ObjScene[owner.Index].Value||
            s.Frame!=RenderSnapshot.FrameSeq||s.Thread!=Environment.CurrentManagedThreadId)return default;
        var driver=new DbId(s.Owner);
        if(!SceneDb.Objects.Valid(driver))return default;
        if(owner!=driver&&!HasEndpointGraft(driver,owner,s.Begin))return default;
        var run=_temporalRun[driver.Index];
        if(run.Token!=s.Begin||run.Owner!=driver.Value||run.PoseCalls!=1)return default;
        return new(owner.Value,s.Scene,s.Frame,s.Thread,s.Begin,PoseTemporalClock.Next(),run.Posed.Generation,
            owner==driver?0u:driver.Value);
    }

    private static PoseWriterGap TemporalWriters(int i)
    {
        PoseWriterGap gaps=0;
        if(_runN[i]!=1)gaps|=PoseWriterGap.RunCount;
        if(_behavior[i]!=0)gaps|=PoseWriterGap.Behavior;
        if(_lookAt[i].Active)gaps|=PoseWriterGap.LookAt;
        if(_vt[i]||_vtLerp[i]||_visScaleRate[i]!=0)gaps|=PoseWriterGap.Visual;
        if((_flags[i]&ObjAnim.Sync)!=0)gaps|=PoseWriterGap.Sync;
        return gaps;
    }
    private static long BeginTemporalPose(DbId obj)
    {
        int i=obj.Index;var scene=SceneDb.ObjScene[i];
        if((SceneDb.HitObjClass[i]&HitTest.ClassCharacter)==0||
            !SceneDb.Scenes.Valid(scene)||!SceneDb.SceneIsWorld[scene.Index])return 0;
        long frame=RenderSnapshot.FrameSeq,begin=PoseTemporalClock.Next();
        int thread=Environment.CurrentManagedThreadId;
        var prior=_temporalPose[i];
        int attempts=prior.Owner==obj.Value&&prior.Frame==frame&&prior.Thread==thread?
            Math.Min(prior.Attempts+1,2):1;
        _temporalPose[i]=new(obj.Value,scene.Value,frame,thread,begin,0,attempts,TemporalWriters(i));
        _temporalRun[i]=new(obj.Value,begin,ReadRunState(i),default,0);
        _temporalPose[i]=_temporalPose[i] with { AttachmentRevision=AttachmentRevision };
        BeginEndpointProbe(obj,_temporalPose[i]);
        BeginRigidRiders(obj,begin);
        _envelopeRoot[i]=new(obj.Value,begin,SceneDb.ObjScale[i],_rigidWriter[i]);
        return begin;
    }
    private static void EndTemporalPose(DbId obj,long token,bool layer)
    {
        if(token<=0||!SceneDb.Objects.Valid(obj))return;
        int i=obj.Index;var prior=_temporalPose[i];
        if(prior.Owner!=obj.Value||prior.Begin!=token||prior.Thread!=Environment.CurrentManagedThreadId||
            prior.Frame!=RenderSnapshot.FrameSeq||prior.Scene!=SceneDb.ObjScene[i].Value)return;
        var run=_temporalRun[i];
        bool attachStable=AttachmentContinuity.Same(prior.AttachmentRevision,AttachmentRevision);
        bool valid=run.Owner==obj.Value&&run.Token==token&&
            RunIntervalReference.Continuous(run.Before,run.Posed,ReadRunState(i),run.PoseCalls);
        _temporalPose[i]=prior with { End=PoseTemporalClock.Next(),
            RunGeneration=valid?run.Posed.Generation:0,
            Writers=prior.Writers|TemporalWriters(i)|(layer?PoseWriterGap.Layer:PoseWriterGap.None)|
                (valid?PoseWriterGap.None:PoseWriterGap.RunMutation)|
                (attachStable?PoseWriterGap.None:PoseWriterGap.AttachmentMutation) };
        EndEndpointProbe(obj,_temporalPose[i]);
    }
    internal static TemporalPoseStamp ReadTemporalPose(DbId obj)
    {
        if(!SceneDb.Objects.Valid(obj))return default;
        var s=_temporalPose[obj.Index];
        if(s.Owner!=obj.Value||s.Scene!=SceneDb.ObjScene[obj.Index].Value)return default;
        if(!AttachmentContinuity.Same(s.AttachmentRevision,AttachmentRevision))
            s=s with { Writers=s.Writers|PoseWriterGap.AttachmentMutation };
        var run=_temporalRun[obj.Index];
        if(s.RunGeneration>0&&(!RunIntervalReference.Continuous(run.Before,run.Posed,
            ReadRunState(obj.Index),run.PoseCalls)||run.Token!=s.Begin||run.Owner!=obj.Value))
            return s with { Writers=s.Writers|PoseWriterGap.RunMutation,RunGeneration=0 };
        return s;
    }
}
#endif
