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
        NumericalConditioning();
        Console.WriteLine($"EFP_BODY_BOX_SELFCHECK_PASS ({n} assertions, finite common-time sweep, per-part CPU bounds, sphere-only separation, no authority)");
    }

    // Analytic binary32 boundary cases, not a general independent SAT oracle.
    // Expected wall gaps are computed from the stored inputs, never the
    // intended decimal displacement before quantization.
    private static void NumericalConditioning()
    {
        const double slack=1e-6;
        int n=0,roundedAway=0,near=0,clear=0,conservative=0;
        void Require(bool ok,string why)
        {
            n++;
            if(!ok)throw new InvalidOperationException("EFP-6E.5.4B: "+why);
        }
        var stay=new NativeRootChord(Vector3.Zero,Vector3.Zero);
        foreach(float plane in new[]{0f,1f,-1f,128f,-128f,1024f,-1024f,
            16384f,-16384f,32760f,-32760f})
        {
            var wall=new MotionTriangle(new(plane,-4,-4),new(plane,4,-4),new(plane,0,4));
            Require(CameraRegionalSweep.Supported(wall),"translated wall domain");
            foreach(double requested in new[]{-.01,-2e-6,-.5e-6,0,.5e-6,2e-6,.01})
            {
                float x=(float)((double)plane+requested);
                double gap=(double)x-plane;
                if(requested!=0&&gap==0)roundedAway++;
                var box=new SampleBodyBox(new(x,-.125f,-.125f),new(x+.25f,.125f,.125f),true);
                bool separated=gap>slack;
                if(separated)clear++;
                else if(gap>0)near++;
                var expected=separated?EnvelopeContact.Clear:EnvelopeContact.InitialContact;
                Require(BodyBoxSweep.Classify(stay,box,wall)==expected,
                    $"stored wall gap plane={plane:R} gap={gap:R}");
                var approach=new NativeRootChord(Vector3.UnitX,Vector3.Zero);
                Require(BodyBoxSweep.Classify(approach,box,wall)==
                    (separated?EnvelopeContact.Clear:EnvelopeContact.Impact),"endpoint approach");
                var reverse=new MotionTriangle(wall.C,wall.B,wall.A);
                Require(BodyBoxSweep.Classify(stay,box,reverse)==expected,"boundary winding");
            }
            // Check adjacent representable values, not assumed decimal epsilon.
            foreach(float x in new[]{MathF.BitDecrement(plane),MathF.BitIncrement(plane)})
            {
                double gap=(double)x-plane;
                var box=new SampleBodyBox(new(x,-.125f,-.125f),new(x+.25f,.125f,.125f),true);
                Require(BodyBoxSweep.Classify(stay,box,wall)==
                    (gap>slack?EnvelopeContact.Clear:EnvelopeContact.InitialContact),"adjacent float");
            }
            var root=new Vector3(plane,0,0);
            var at=new Vector3(MathF.BitIncrement(plane),.125f,0);
            var source=new SampleBodyBox(new(plane-.25f,-.25f,-.25f),
                new(plane+.25f,.25f,.25f),true);
            var shifted=DeclaredDirectionalSlideReference.Shift(source,root,at);
            Require(shifted.Supported,"shift supported");
            for(int j=0;j<2;j++)
            {
                double delta=(double)at[j]-root[j];
                Require((double)shifted.Lo[j]<=(double)source.Lo[j]+delta&&
                    (double)shifted.Hi[j]>=(double)source.Hi[j]+delta,"outward shift bounds");
            }
            Require(shifted.Lo.Z==source.Lo.Z&&shifted.Hi.Z==source.Hi.Z,"unchanged vertical bounds");
        }

        // The face lies at X=0, Y>=0. The final box moves +1 along X.
        // X contact ends at t=1/8. Y contact begins at t=1-hiY
        // for unit Y travel. With Z around zero, the face includes the
        // Y=0 edge. The exact tangency case has a common time t=1/8.
        var face=new MotionTriangle(new(0,0,-4),new(0,0,4),new(0,4,0));
        var chord=new NativeRootChord(new(0,-1,0),new(1,0,0));
        SampleBodyBox End(float hiY)=>new(new(.875f,hiY-.25f,-.125f),new(1.125f,hiY,.125f),true);
        var permutations=new[]{
            face,new MotionTriangle(face.A,face.C,face.B),new MotionTriangle(face.B,face.A,face.C),
            new MotionTriangle(face.B,face.C,face.A),new MotionTriangle(face.C,face.A,face.B),
            new MotionTriangle(face.C,face.B,face.A)};
        foreach(var t in permutations)
        {
            Require(BodyBoxSweep.Classify(chord,End(.75f),t)==EnvelopeContact.Clear,"disjoint times");
            Require(BodyBoxSweep.Classify(chord,End(.875f),t)==EnvelopeContact.Impact,"exact edge tangency");
            Require(BodyBoxSweep.Classify(chord,End(.9375f),t)==EnvelopeContact.Impact,"overlapping times");
            Require(BodyBoxSweep.Classify(chord,End(1f),t)==EnvelopeContact.InitialContact,"initial edge contact");
            // Exact Y separation persists throughout, and even the slack
            // window begins after X contact ends. Clip intentionally omits
            // the near-parallel entering time (delta <= slack).
            var slow=new NativeRootChord(new(0,-.75e-6f,0),new(1,0,0));
            var result=BodyBoxSweep.Classify(slow,End(-.5e-6f),t);
            Require(result==EnvelopeContact.Impact,"documented conservative near-parallel candidate");
            if(result==EnvelopeContact.Impact)conservative++;
        }

        // Shape gate has a dimensionless ratio, not an absolute area floor.
        // Use margins on both sides, avoiding an ambiguous rounded equality.
        foreach(float scale in new[]{.001f,1f,1024f})
        {
            MotionTriangle Thin(float h)=>new(Vector3.Zero,new(0,scale,0),new(0,scale*.5f,scale*h));
            var good=Thin(.002f);var bad=Thin(.0005f);
            Require(CameraRegionalSweep.Supported(good),"shape accepted");
            Require(!CameraRegionalSweep.Supported(bad),"shape rejected");
            var point=new SampleBodyBox(Vector3.Zero,Vector3.Zero,true);
            Require(BodyBoxSweep.Classify(stay,point,good)==EnvelopeContact.InitialContact,"vertex tangency");
            Require(BodyBoxSweep.Classify(stay,point,bad)==EnvelopeContact.Invalid,"sliver refuses");
        }
        var valid=new SampleBodyBox(new(-.25f),new(.25f),true);
        Require(BodyBoxSweep.Classify(stay,valid with {Lo=new(float.NaN)},face)==EnvelopeContact.Invalid,"nan box");
        Require(BodyBoxSweep.Classify(stay,valid with {Hi=new(float.PositiveInfinity)},face)==EnvelopeContact.Invalid,"infinite box");
        Require(BodyBoxSweep.Classify(stay,valid with {Hi=new(MathF.BitIncrement(32768f))},face)==EnvelopeContact.Invalid,"outside domain");
        Require(BodyBoxSweep.Classify(new NativeRootChord(Vector3.Zero,new(float.NaN)),valid,face)==EnvelopeContact.Invalid,"nan chord");
        Require(BodyBoxSweep.Classify(stay,valid,new MotionTriangle(face.A,face.B,face.B))==EnvelopeContact.Invalid,"collapsed triangle");
        Require(roundedAway>0&&near>0&&clear>0,"boundary matrix coverage");
        Console.WriteLine($"EFP_6E54_NUMERICAL_PASS ({n} assertions; collapsed_gaps={roundedAway} positive_slack_gaps={near} clear_gaps={clear} conservative_permutations={conservative})");
    }

}
