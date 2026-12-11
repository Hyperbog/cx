using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class ChordReferenceFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Chord reference: "+why);}
        var key=new CoordinatedKey(1,2,3,4,5);
        var pose=new TemporalPoseStamp(100,200,10,1,3,4,1,PoseWriterGap.None,1,1);
        var before=new WalkBoundary(new(-2,0,0),new(2,0,0),0,0,0,1,0,0);
        var after=before with { Actual=new(2,0,0) };
        NativePoseTemporalReview r=default;
        void Begin()=>r.Begin(key,9,10,1,1);
        void Walk(WalkBoundary p,WalkBoundary f)=>r.WalkObserved(key,9,10,1,2,before,p,after,f);
        TemporalPoseResult Associate()=>r.Associate(key,9,10,1,5,200,100,after.Actual,pose);
        Begin();Walk(before,after);
        Expect(Associate()==TemporalPoseResult.OrderedSample&&r.TryTakeChord(key,9,pose,out var chord)&&
            chord.Start==before.Actual&&chord.End==after.Actual,"actual boundary chord");
        Expect(!r.TryTakeChord(key,9,pose,out _),"one consumption");
        Begin();Walk(before,after);Expect(Associate()==TemporalPoseResult.OrderedSample,"association before replay");
        Expect(Associate()==TemporalPoseResult.Consumed&&!r.TryTakeChord(key,9,pose,out _),"replayed publication refuses chord");
        Begin();Walk(before,after with { Desired=Vector3.Zero });
        Expect(Associate()!=TemporalPoseResult.OrderedSample&&!r.TryTakeChord(key,9,pose,out _),"legacy edit");
        Begin();Walk(before with { Actual=new(-1,0,0) },after);
        Expect(Associate()!=TemporalPoseResult.OrderedSample&&!r.TryTakeChord(key,9,pose,out _),"preparation edit");
        Begin();Walk(before,after);Walk(before,after);
        Expect(Associate()!=TemporalPoseResult.OrderedSample&&!r.TryTakeChord(key,9,pose,out _),"duplicate walk");
        Begin();r.Walk(key,9,10,1,2,after.Actual,WalkBoundaryEvidence.NativeProgress,false);
        Expect(Associate()==TemporalPoseResult.OrderedSample&&!r.TryTakeChord(key,9,pose,out _),"old point association not chord");

        var rev=new GeometryRevision(5,200,1);
        var store=new CameraSpatialStore(5,200,new(-20),new(20));
        var wall=new MotionTriangle(new(0,-1,-1),new(0,1,-1),new(0,0,1));
        Expect(store.Reset(rev,new[]{new SpatialTriangle(1,2,0,wall,0)},0),"world");
        var route=new NativeRootChord(before.Actual,after.Actual);
        var body=new ChordPart(new(100,10,ActorPartRole.Body,new(2,5,0),.25),ChordPartRole.Body);
        var graft=new ChordPart(new(101,11,ActorPartRole.Attachment,new(2,4,0),.25),ChordPartRole.Graft);
        var rider=new ChordPart(new(102,12,ActorPartRole.Attachment,new(2,0,0),.25),ChordPartRole.Rider);
        ChordPart[] parts={body,graft,rider};var scratch=new SpatialTriangle[8];
        ChordReview Run(ChordPart[] p,int budget=10000)=>ChordReference.Review(store,rev,100,route,p,0,scratch,budget);
        var hit=Run(parts);
        Expect(hit.Contact==ChordContact.RiderImpact&&hit.FirstImpact>0&&hit.FirstImpact<1&&
            hit.MaxPartRadius<.251&&hit.CommonRadius>5&&hit.Gaps!=0,"tight per-part rider impact, not common-body hit");
        parts[1]=graft with { Sphere=graft.Sphere with { Center=new(4,0,0) } };
        hit=Run(parts);
        Expect(hit.Contact==(ChordContact.GraftInitial|ChordContact.RiderImpact),"initial graft and new rider impact");
        parts[0]=body with { Sphere=body.Sphere with { Center=new(2,0,0) } };
        Expect((Run(parts).Contact&ChordContact.BodyImpact)!=0,"direct body classification");
        Expect(Run(parts,1).Contact==ChordContact.Unknown,"budget refusal");
        Expect(Run(new[]{body,body}).Contact==ChordContact.Unknown,"duplicate full part");
        Expect(Run(new[]{rider}).Contact==ChordContact.Unknown,"missing body");
        Expect(ChordReference.Bounds(route,parts,out var lo,out var hi)&&lo.X<-2&&hi.X>4,"full chord coverage");
        Expect(ChordReference.Review(store,rev with { Revision=2 },100,route,parts,0,scratch,10000).Contact==ChordContact.Unknown,"stale revision");
        Console.WriteLine($"EFP_OBSERVED_CHORD_SELFCHECK_PASS ({n} assertions, actual boundaries, final-pose translated reference, no trajectory authorization)");
    }
}
