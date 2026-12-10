using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class NativePoseTemporalFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Temporal pose: "+why);}
        var k=new CoordinatedKey(1,2,3,4,5);
        var root=new Vector3(7,8,9);
        var pose=new TemporalPoseStamp(100,200,10,1,3,4,1,PoseWriterGap.None);
        NativePoseTemporalReview r=default;
        TemporalPoseResult Read(TemporalPoseStamp p)=>r.Associate(k,9,10,1,5,200,100,root,p);
        void Begin()=>r.Begin(k,9,10,1,1);
        void Walk(WalkBoundaryEvidence e=WalkBoundaryEvidence.NativeProgress,bool edited=false)=>
            r.Walk(k,9,10,1,2,root,e,edited);
        void Fresh(){Begin();Walk();}
        Expect(Read(pose)==TemporalPoseResult.MissingInput,"no input");
        Begin();Expect(Read(pose)==TemporalPoseResult.MissingWalk,"no walk");
        Fresh();Expect(Read(pose)==TemporalPoseResult.OrderedSample,"ordered observed endpoints");
        Expect(Read(pose)==TemporalPoseResult.Consumed,"no reuse");
        Fresh();Expect(Read(pose with { End=0 })==TemporalPoseResult.PoseIncomplete,"early return");
        Fresh();Expect(Read(pose with { Owner=101 })==TemporalPoseResult.Identity,"recycled body");
        Fresh();Expect(Read(pose with { Scene=201 })==TemporalPoseResult.Identity,"wrong scene");
        Fresh();Expect(Read(pose with { Frame=9 })==TemporalPoseResult.Frame,"old frame");
        Fresh();Expect(Read(pose with { Thread=2 })==TemporalPoseResult.Thread,"foreign thread");
        Fresh();Expect(Read(pose with { Begin=2 })==TemporalPoseResult.Order,"pose before walk completion");
        Fresh();Expect(Read(pose with { End=5 })==TemporalPoseResult.Order,"unfinished publication order");
        Fresh();Expect(Read(pose with { Attempts=2 })==TemporalPoseResult.PoseRepeated,"extra step");
        Fresh();Walk();Expect(Read(pose)==TemporalPoseResult.ConflictingWalk,"duplicate walk");
        Fresh();Expect(r.Associate(k,10,10,1,5,200,100,root,pose)==TemporalPoseResult.Identity,"different input");
        Fresh();Expect(r.Associate(k with { ControllerEpoch=6 },9,10,1,5,200,100,root,pose)==TemporalPoseResult.Identity,"controller change");
        Fresh();Expect(r.Associate(k,9,10,1,5,200,100,root+Vector3.One,pose)==TemporalPoseResult.MovementChanged,"root changed");
        Begin();Walk(WalkBoundaryEvidence.NativeProgress,true);
        Expect(Read(pose)==TemporalPoseResult.MovementChanged,"desired edited");
        foreach(var gap in Enum.GetValues<PoseWriterGap>())
        {
            if(gap==0)continue;
            Fresh();Expect(Read(pose with { Writers=gap })==TemporalPoseResult.UnsupportedWriter,"writer gap");
        }
        foreach(var e in Enum.GetValues<WalkBoundaryEvidence>())
        {
            if(e==WalkBoundaryEvidence.NativeProgress||e==WalkBoundaryEvidence.NativeNoProgress)continue;
            Begin();Walk(e);Expect(Read(pose)==TemporalPoseResult.MovementChanged,"native or legacy discontinuity");
        }
        Console.WriteLine($"EFP_NATIVE_POSE_TEMPORAL_SELFCHECK_PASS ({n} assertions, ordered observation only, no authorization)");
    }
}
