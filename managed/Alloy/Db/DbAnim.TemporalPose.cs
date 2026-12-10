#if CX_CAMERA_MOTION_REVIEW
using System;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

public static unsafe partial class DbAnim
{
    // Only review builds, only world character steps. No allocations per
    // step; full handle identity rejects recycled object slots.
    private static readonly TemporalPoseStamp[] _temporalPose=new TemporalPoseStamp[SceneDb.MaxObjects];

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
        return begin;
    }
    private static void EndTemporalPose(DbId obj,long token,bool layer)
    {
        if(token<=0||!SceneDb.Objects.Valid(obj))return;
        int i=obj.Index;var prior=_temporalPose[i];
        if(prior.Owner!=obj.Value||prior.Begin!=token||prior.Thread!=Environment.CurrentManagedThreadId||
            prior.Frame!=RenderSnapshot.FrameSeq||prior.Scene!=SceneDb.ObjScene[i].Value)return;
        _temporalPose[i]=prior with { End=PoseTemporalClock.Next(),
            Writers=prior.Writers|TemporalWriters(i)|(layer?PoseWriterGap.Layer:PoseWriterGap.None) };
    }
    internal static TemporalPoseStamp ReadTemporalPose(DbId obj)
    {
        if(!SceneDb.Objects.Valid(obj))return default;
        var s=_temporalPose[obj.Index];
        return s.Owner==obj.Value&&s.Scene==SceneDb.ObjScene[obj.Index].Value?s:default;
    }
}
#endif
