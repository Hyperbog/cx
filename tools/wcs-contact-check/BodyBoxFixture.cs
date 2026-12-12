using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class BodyBoxFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Body box: "+why);}
        var wall=new MotionTriangle(new(0,-4,-4),new(0,4,-4),new(0,0,4));
        var box=new SampleBodyBox(new(-.4f,-.1f,-1),new(-.2f,.1f,1),true);
        var stay=new NativeRootChord(Vector3.Zero,Vector3.Zero);
        Expect(BodyBoxSweep.Classify(stay,box,wall)==EnvelopeContact.Clear,"tall narrow body avoids sphere false positive");
        Expect(BodyBoxSweep.Classify(new(new(-1,0,0),new(-1.3f,0,0)),box,wall)==EnvelopeContact.InitialContact,"retreat starts overlapping");
        Expect(BodyBoxSweep.Classify(new(new(1,0,0),Vector3.Zero),box,wall)==EnvelopeContact.Impact,"crossing despite clear endpoint");
        Expect(BodyBoxSweep.Classify(stay,box with { Hi=new(.1f,.1f,1) },wall)==EnvelopeContact.InitialContact,"static overlap");
        Expect(BodyBoxSweep.Classify(stay,box with { Valid=false },wall)==EnvelopeContact.Invalid,"missing box");
        Expect(BodyBoxSweep.Classify(stay,box with { Lo=new(1) },wall)==EnvelopeContact.Invalid,"inverted box");
        Expect(BodyBoxSweep.Classify(stay,box,new(Vector3.Zero,Vector3.Zero,Vector3.Zero))==EnvelopeContact.Invalid,"degenerate face");
        var diagonal=new MotionTriangle(new(-2,2,-3),new(2,-2,-3),new(0,0,3));
        Expect(BodyBoxSweep.Classify(stay,box,diagonal)==EnvelopeContact.Clear,"oblique wall separation");
        Expect(BodyBoxSweep.Classify(new(new(1,0,0),Vector3.Zero),box,diagonal)==EnvelopeContact.Impact,"oblique wall crossing");
        // x reaches the finite wall only after y has left its range.
        var finite=new MotionTriangle(new(0,-.5f,-.5f),new(0,.5f,-.5f),new(0,0,.5f));
        var small=new SampleBodyBox(new(.9f,1.9f,-.1f),new(1.1f,2.1f,.1f),true);
        Expect(BodyBoxSweep.Classify(new(new(-2,-2,0),Vector3.Zero),small,finite)==EnvelopeContact.Clear,"common-time finite wall miss");
        var rev=new GeometryRevision(91,2,1);
        var store=new CameraSpatialStore(91,2,new(-10),new(10));
        Expect(store.Reset(rev,new[]{new SpatialTriangle(99,100,0,wall,0)},0),"world");
        var scratch=new SpatialTriangle[16];
        Expect(ActorClearanceReference.Envelope(3,10,ActorPartRole.Body,box.Lo,box.Hi,out var sphere),"source box sphere");
        var p=new ChordPart(sphere,ChordPartRole.Body,box);
        ChordReview Run(ChordPart[] parts,NativeRootChord c,int budget=10000)=>ChordReference.Review(store,rev,3,c,parts,0,scratch,budget);
        var result=Run(new[]{p},stay);
        Expect(result.Contact==ChordContact.BodyInitial&&result.Precision==new BodyBoxResult(true,1,0,0,1),"integrated sphere-only contact");
        Expect(Run(new[]{p},new(new(1,0,0),Vector3.Zero)).Precision.Impact==1,"integrated finite box impact");
        Expect(!Run(new[]{p with { Box=default }},stay).Precision.Complete,"missing body box");
        Expect(!Run(new[]{p with { Box=box with { Hi=new(2) } }},stay).Precision.Complete,"box/sphere mismatch");
        Expect(!Run(new[]{p},stay,1).Precision.Complete,"budget refusal");
        var item=p with { Role=ChordPartRole.Rider,Sphere=sphere with { Object=4,Part=11,Role=ActorPartRole.Attachment } };
        Expect(Run(new[]{p,item},stay).Precision==result.Precision,"rider excluded from body precision");
        // Analytic axis-aligned wall, interior projection; vary actual
        // dimensions and position rather than scale one universal radius.
        for(int i=1;i<=20;i++)
        {
            float width=i*.01f;
            var thin=new SampleBodyBox(new(-.3f-width,-.1f,-.5f),new(-.3f+width,.1f,.5f),true);
            Expect(BodyBoxSweep.Classify(stay,thin,wall)==EnvelopeContact.Clear,"variable width clear");
            Expect(BodyBoxSweep.Classify(new(new(.6f,0,0),Vector3.Zero),thin,wall)==EnvelopeContact.Impact,"variable width swept");
        }
        Console.WriteLine($"EFP_BODY_BOX_SELFCHECK_PASS ({n} assertions, finite common-time sweep, per-part CPU bounds, sphere-only separation, no authority)");
    }
}
