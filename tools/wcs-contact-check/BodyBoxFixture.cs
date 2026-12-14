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
        IndependentOracle();
        RepeatedMovement();
        RefinedBoundary();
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
            // the legacy near-parallel entering time (delta <= slack).
            var slow=new NativeRootChord(new(0,-.75e-6f,0),new(1,0,0));
            var result=BodyBoxSweep.Classify(slow,End(-.5e-6f),t);
            Require(result==EnvelopeContact.Clear,"coordinate interval certificate resolves near-parallel candidate");
            if(result==EnvelopeContact.Clear)conservative++;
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
        Console.WriteLine($"EFP_6E54_NUMERICAL_PASS ({n} assertions; collapsed_gaps={roundedAway} positive_slack_gaps={near} clear_gaps={clear} refined_permutations={conservative})");
    }


    // Independent exact feasibility oracle, test-only. A finite binary32
    // value is an integer multiple of 2^-149. No SAT axes, projection
    // slack, floating-point intersections or rounded contact time.
    private readonly record struct ExactRow(BigInteger U,BigInteger V,BigInteger T,BigInteger R);
    private static BigInteger ExactFloat(float x)
    {
        uint bits=unchecked((uint)BitConverter.SingleToInt32Bits(x));
        int exponent=(int)((bits>>23)&255u);
        if(exponent==255)throw new ArgumentException("Nonfinite oracle input");
        uint mantissa=bits&0x7fffffu;
        BigInteger value=exponent==0?new BigInteger(mantissa):
            new BigInteger(mantissa|0x800000u)<<(exponent-1);
        return (bits&0x80000000u)!=0?-value:value;
    }
    private static BigInteger Det(BigInteger a,BigInteger b,BigInteger c,
        BigInteger d,BigInteger e,BigInteger f,BigInteger g,BigInteger h,BigInteger i)
        =>a*(e*i-f*h)-b*(d*i-f*g)+c*(d*h-e*g);

    private static EnvelopeContact ExactContact(NativeRootChord chord,SampleBodyBox box,MotionTriangle face)
    {
        if(!box.Supported||!chord.Supported||!CameraRegionalSweep.Bounds(chord.Start,chord.End,1,out _,out _)||
            !CameraRegionalSweep.Supported(face))return EnvelopeContact.Invalid;
        // u,v are barycentric parameters; t is common movement time.
        // Each row is U*u+V*v+T*t <= R. The box is the END box.
        var rows=new ExactRow[11];
        rows[0]=new(0,0,-1,0);rows[1]=new(0,0,1,1);
        rows[2]=new(-1,0,0,0);rows[3]=new(0,-1,0,0);rows[4]=new(1,1,0,1);
        for(int j=0;j<3;j++)
        {
            BigInteger a=ExactFloat(face.A[j]),u=ExactFloat(face.B[j])-a,
                v=ExactFloat(face.C[j])-a,d=ExactFloat(chord.End[j])-ExactFloat(chord.Start[j]);
            rows[5+2*j]=new(u,v,-d,ExactFloat(box.Hi[j])-d-a);
            rows[6+2*j]=new(-u,-v,d,a-ExactFloat(box.Lo[j])+d);
        }
        // The feasible set is compact (u,v,t bounded). If nonempty, it
        // has a vertex given by three independent active constraints,
        // even if lower-dimensional. If t=0 is feasible, some vertex
        // minimizes t to zero. Enumerate at most C(11,3)=165 triples.
        bool hit=false;
        for(int i=0;i<rows.Length-2;i++)
        for(int j=i+1;j<rows.Length-1;j++)
        for(int k=j+1;k<rows.Length;k++)
        {
            var a=rows[i];var b=rows[j];var c=rows[k];
            BigInteger d=Det(a.U,a.V,a.T,b.U,b.V,b.T,c.U,c.V,c.T);
            if(d.IsZero)continue;
            BigInteger u=Det(a.R,a.V,a.T,b.R,b.V,b.T,c.R,c.V,c.T);
            BigInteger v=Det(a.U,a.R,a.T,b.U,b.R,b.T,c.U,c.R,c.T);
            BigInteger t=Det(a.U,a.V,a.R,b.U,b.V,b.R,c.U,c.V,c.R);
            if(d.Sign<0){d=-d;u=-u;v=-v;t=-t;}
            bool feasible=true;
            foreach(var r in rows)
            {
                if(r.U*u+r.V*v+r.T*t>r.R*d){feasible=false;break;}
            }
            if(!feasible)continue;
            if(t.IsZero)return EnvelopeContact.InitialContact;
            hit=true;
        }
        return hit?EnvelopeContact.Impact:EnvelopeContact.Clear;
    }

    private static void IndependentOracle()
    {
        int assertions=0,initial=0,impact=0,clear=0,conservative=0;
        void Require(bool ok,string why)
        {
            assertions++;
            if(!ok)throw new InvalidOperationException("EFP-6E.5.4C: "+why);
        }
        uint state=0x6e54c123u;
        int Pick(int lo,int hi)
        {
            state^=state<<13;state^=state>>17;state^=state<<5;
            return lo+(int)(state%(uint)(hi-lo+1));
        }
        Vector3 Vec(int lo,int hi)=>new(Pick(lo,hi)*.125f,Pick(lo,hi)*.125f,Pick(lo,hi)*.125f);
        float[] offsets={0,1024,-16384};
        for(int i=0;i<192;i++)
        {
            MotionTriangle face=default;
            bool supported=false;
            for(int attempt=0;attempt<64;attempt++)
            {
                face=new(Vec(-16,16),Vec(-16,16),Vec(-16,16));
                if(CameraRegionalSweep.Supported(face)){supported=true;break;}
            }
            Require(supported,"bounded generation");
            Vector3 end=Vec(-24,24),move=Vec(-16,16),start=end-move,half=Vec(1,6);
            Vector3 center=i%3==1?face.A+move*.5f:i%3==2?face.A+move:Vec(-24,24);
            var lo=center-half;var hi=center+half;
            EnvelopeContact? baseline=null;
            foreach(float offset in offsets)
            {
                var o=new Vector3(offset);
                var chord=new NativeRootChord(start+o,end+o);
                var box=new SampleBodyBox(lo+o,hi+o,true);
                var t=new MotionTriangle(face.A+o,face.B+o,face.C+o);
                var exact=ExactContact(chord,box,t);
                var actual=BodyBoxSweep.Classify(chord,box,t);
                Require(exact!=EnvelopeContact.Invalid&&actual==exact,
                    $"random differential seed=6e54c123 case={i} offset={offset:R} exact={exact} actual={actual}");
                if(exact==EnvelopeContact.InitialContact)initial++;
                else if(exact==EnvelopeContact.Impact)impact++;
                else clear++;
                var reversed=new MotionTriangle(t.C,t.B,t.A);
                Require(BodyBoxSweep.Classify(chord,box,reversed)==exact,"random winding");
                if(baseline.HasValue)Require(exact==baseline.Value,"exact translation");
                else baseline=exact;
            }
        }
        Require(initial==243&&impact==153&&clear==180,"independent Python population parity");
        var edge=new MotionTriangle(new(0,0,-4),new(0,0,4),new(0,4,0));
        var path=new NativeRootChord(new(0,-1,0),new(1,0,0));
        SampleBodyBox End(float y)=>new(new(.875f,y-.25f,-.125f),new(1.125f,y,.125f),true);
        Require(ExactContact(path,End(.75f),edge)==EnvelopeContact.Clear,"analytic disjoint");
        Require(ExactContact(path,End(.875f),edge)==EnvelopeContact.Impact,"analytic exact tangency");
        Require(ExactContact(path,End(.9375f),edge)==EnvelopeContact.Impact,"analytic interval");
        Require(ExactContact(path,End(1f),edge)==EnvelopeContact.InitialContact,"analytic initial");
        var slow=new NativeRootChord(new(0,-.75e-6f,0),new(1,0,0));
        var permutations=new[]{edge,new MotionTriangle(edge.A,edge.C,edge.B),new MotionTriangle(edge.B,edge.A,edge.C),
            new MotionTriangle(edge.B,edge.C,edge.A),new MotionTriangle(edge.C,edge.A,edge.B),
            new MotionTriangle(edge.C,edge.B,edge.A)};
        foreach(var t in permutations)
        {
            Require(ExactContact(slow,End(-.5e-6f),t)==EnvelopeContact.Clear,"exact near-parallel separation");
            Require(BodyBoxSweep.Classify(slow,End(-.5e-6f),t)==EnvelopeContact.Clear,"known conservative contact resolved");
            conservative++;
        }
        Console.WriteLine($"EFP_6E54_ORACLE_PASS ({assertions} assertions; random_cases=576 initial={initial} impact={impact} clear={clear} refined_permutations={conservative})");
    }


    // Offline fixed-pose sequence only. Rebase the outward enclosure from
    // the immutable original box, never repeatedly round the previous box.
    // New declarations per interval are synthetic, not native receipts.
    private static void RepeatedMovement()
    {
        const int budget=2000000;
        int assertions=0,steps=0,legs=0,holds=0,recoverySteps=0,exactChecks=0;
        int epoch=0;
        void Require(bool ok,string why)
        {
            assertions++;
            if(!ok)throw new InvalidOperationException("EFP-6E.5.4D: "+why);
        }
        double Dist(Vector3 a,Vector3 b)
        {
            double x=(double)a.X-b.X,y=(double)a.Y-b.Y,z=(double)a.Z-b.Z;
            return Math.Sqrt(x*x+y*y+z*z);
        }
        MotionTriangle[] Wall(float ax,float ay,float bx,float by)
        {
            Vector3 a=new(ax,ay,-4),b=new(bx,by,-4),c=new(bx,by,4),d=new(ax,ay,4);
            return new[]{new MotionTriangle(a,b,c),new MotionTriangle(a,c,d)};
        }
        MotionTriangle[] Join(MotionTriangle[] a,MotionTriangle[] b)
        {
            var both=new MotionTriangle[a.Length+b.Length];
            a.CopyTo(both,0);b.CopyTo(both,a.Length);return both;
        }
        DeclaredFiniteScope Scope()
        {
            long from=2L*epoch++;
            return new(new(75,8,1),3,from,from+1);
        }
        DeclaredFiniteFace[] Faces(DeclaredFiniteScope scope,MotionTriangle[] triangles)
        {
            var result=new DeclaredFiniteFace[triangles.Length];
            for(int i=0;i<triangles.Length;i++)
                result[i]=new(scope,(uint)i+1,99,FiniteFaceRole.BarrierCandidate,triangles[i],triangles[i],0);
            return result;
        }
        SampleBodyBox Box(Vector3 root)=>new(root-new Vector3(.25f),root+new Vector3(.25f),true);
        DeclaredFinitePart[] Parts(DeclaredFiniteScope scope,SampleBodyBox box)
            =>new[]{new DeclaredFinitePart(scope,1,3,FinitePartRole.Body,box,box,0)};
        SampleBodyBox Rebase(SampleBodyBox box,Vector3 original,Vector3 current)
            =>DeclaredDirectionalSlideReference.Shift(box,original,current);
        void ClearLeg(Vector3 a,Vector3 b,SampleBodyBox start,MotionTriangle[] triangles,string label)
        {
            // The exact oracle expects the box at chord END. Reverse the
            // segment so the supplied START box is exact; occupied set
            // is identical. No rounded endpoint translation is needed.
            foreach(var t in triangles)
            {
                exactChecks++;
                Require(ExactContact(new(b,a),start,t)==EnvelopeContact.Clear,label+" exact leg");
            }
            if(a!=b)legs++;
        }
        Vector3 Step(Vector3 original,SampleBodyBox box,Vector3 root,Vector3 delta,
            MotionTriangle[] triangles,string label)
        {
            var scope=Scope();var current=Rebase(box,original,root);
            var target=root+delta;var parts=Parts(scope,current);var faces=Faces(scope,triangles);
            var r=DeclaredDirectionalSlideReference.Review(scope,root,target,parts,faces,0,budget);
            steps++;
            Require(r.Kind!=DeclaredSlideKind.Unknown&&r.Kind!=DeclaredSlideKind.InitialContact,
                label+" unexpected refusal "+r.Kind);
            Require(r.Gaps!=0&&r.Work<=budget&&(r.Selected&FiniteContactRole.BodyBarrier)==0,label+" scope/work");
            Require(r.Via.Z==root.Z&&r.End.Z==root.Z,label+" horizontal");
            Require(Dist(root,r.Via)+Dist(r.Via,r.End)<=Dist(root,target),label+" path length");
            Require(r.End==root||Dist(r.End,target)<Dist(root,target),label+" goal progress");
            ClearLeg(root,r.Via,current,triangles,label);
            var via=Rebase(current,root,r.Via);
            ClearLeg(r.Via,r.End,via,triangles,label);
            // Also check the freshly rebased envelope at the next root;
            // this is the declared starting geometry of the next interval.
            ClearLeg(r.End,r.End,Rebase(box,original,r.End),triangles,label+" next");
            if(r.End==root)holds++;
            return r.End;
        }

        var wall=Wall(-16,0,16,0);
        Vector3 origin=new(0,.5f,1),root=origin;
        var box=Box(origin);
        for(int i=0;i<48;i++)
        {
            var before=root;
            root=Step(origin,box,root,new(0,-.125f,0),wall,"head-on");
            Require(root.X==origin.X&&root.Y<=before.Y&&root.Y>.25f,"head-on no penetration or side drift");
        }
        Require(root.Y<.26f,"approach converges near wall");
        Vector3 settled=root;
        for(int i=0;i<16;i++)root=Step(origin,box,root,new(0,-.125f,0),wall,"held contact");
        Require(root==settled,"settled head-on hold");
        var retreat=root+new Vector3(0,.5f,0);
        root=Step(origin,box,root,new(0,.5f,0),wall,"retreat");
        Require(root==retreat,"unrestricted retreat");

        root=origin;
        for(int i=0;i<32;i++)
        {
            var before=root;
            root=Step(origin,box,root,new(.25f,-.125f,0),wall,"repeated slide");
            Require(root.X>=before.X&&root.Y<=before.Y&&root.Y>.25f,"slide direction and clearance");
        }
        Require(root.X>=4&&root.Y<.26f,"sustained tangent progress");

        var corridor=Join(wall,Wall(-16,.625f,16,.625f));
        origin=root=new(0,.3125f,1);box=Box(origin);
        for(int i=0;i<32;i++)
            root=Step(origin,box,root,new(.25f,i%2==0?.125f:-.125f,0),corridor,"narrow corridor");
        Require(root.X>=4&&root.Y>.25f&&root.Y<.375f,"alternating corridor progress");

        foreach(int sign in new[]{-1,1})
        {
            // Two intersecting walls, on the +Y / +X side of both.
            // The two cases represent a 45 or 135 degree free sector.
            var corner=Join(wall,Wall(-16,-16*sign,16,16*sign));
            origin=root=new(2,.75f,1);box=Box(origin);
            for(int i=0;i<32;i++)
                root=Step(origin,box,root,new(-.125f,-.125f,0),corner,"oblique corner "+sign);
            Require(root.Y>.25f,"corner stays above wall");
            Vector3 away=new(.5f,.125f,0);
            var target=root+away;
            root=Step(origin,box,root,away,corner,"corner retreat");
            Require(root==target,"corner retreat remains available");
        }

        var finite=Wall(-2,0,0,0);
        origin=root=new(-1,.5f,1);box=Box(origin);
        for(int i=0;i<12;i++)
            root=Step(origin,box,root,new(.25f,-.125f,0),finite,"finite endpoint");
        Require(root.X>1&&root.Y<0,"pass wall endpoint without infinite-plane obstruction");

        // Start already overlapping. Witness is explicitly hypothetical,
        // not a historical safe state. Accept only exact-pair noncreation.
        origin=root=new(0,.125f,1);box=Box(origin);
        int previous=int.MaxValue;
        for(int i=0;i<3;i++)
        {
            var scope=Scope();var current=Rebase(box,origin,root);
            var faces=Faces(scope,wall);var target=root+new Vector3(0,.0625f,0);
            var witness=new DeclaredClearWitness(scope,new(0,1,1));
            var r=DeclaredOverlapRecoveryReference.Review(scope,root,target,witness,Parts(scope,current),faces,0,budget);
            Require(r.Kind==DeclaredRecoveryKind.FiniteRelief&&r.End==target&&r.NewPairs==0,
                "incremental recovery "+i+" "+r.Kind);
            int remaining=0;
            foreach(var t in wall)
            {
                var at=ExactContact(new(root,root),current,t);
                var swept=ExactContact(new(target,root),current,t);
                var endBox=Rebase(box,origin,target);
                var end=ExactContact(new(target,target),endBox,t);
                exactChecks+=3;
                Require(at!=EnvelopeContact.Invalid&&swept!=EnvelopeContact.Invalid&&end!=EnvelopeContact.Invalid,
                    "recovery oracle supported");
                Require(at!=EnvelopeContact.Clear||swept==EnvelopeContact.Clear,"no new swept pair");
                Require(at!=EnvelopeContact.Clear||end==EnvelopeContact.Clear,"no new endpoint pair");
                if(end!=EnvelopeContact.Clear)remaining++;
            }
            Require(remaining<=previous,"nonincreasing endpoint contact count");
            previous=remaining;root=r.End;recoverySteps++;
        }
        Require(previous==0&&root.Y>.25f,"recovery exits candidate overlap");
        retreat=root+new Vector3(0,.25f,0);
        Require(Step(origin,box,root,new(0,.25f,0),wall,"after recovery")==retreat,"ordinary movement restored");

        // Contradictory corridor narrower than the body: never manufacture
        // a clear state by selecting a direction without recovery evidence.
        origin=root=new(0,.1875f,1);box=Box(origin);
        var narrow=Join(wall,Wall(-16,.375f,16,.375f));
        var narrowScope=Scope();
        var blocked=DeclaredDirectionalSlideReference.Review(narrowScope,root,root+Vector3.UnitX,
            Parts(narrowScope,box),Faces(narrowScope,narrow),0,budget);
        Require(blocked.Kind==DeclaredSlideKind.InitialContact&&blocked.End==root,"impossible corridor defers");
        var missing=DeclaredOverlapRecoveryReference.Review(narrowScope,root,root+Vector3.UnitX,null,
            Parts(narrowScope,box),Faces(narrowScope,narrow),0,budget);
        Require(missing.Kind==DeclaredRecoveryKind.Unknown&&missing.End==root,"no invented escape");

        // Outward rounding is safe per translation but not idempotent under
        // chained rebasing. Demonstrate why immutable-source rebasing matters.
        origin=Vector3.Zero;box=Box(origin);var chained=box;
        Vector3 there=new(.125f,0,0);
        for(int i=0;i<256;i++)
        {
            chained=Rebase(chained,origin,there);
            chained=Rebase(chained,there,origin);
            Require(chained.Lo.X<=box.Lo.X&&chained.Hi.X>=box.Hi.X,"chained containment");
            Require(Rebase(box,origin,origin)==box,"immutable rebase no growth");
        }
        double growth=((double)chained.Hi.X-chained.Lo.X)-((double)box.Hi.X-box.Lo.X);
        Require(growth>0,"chained rounding growth characterized");
        Console.WriteLine(FormattableString.Invariant(
            $"EFP_6E54_CONVERGENCE_PASS ({assertions} assertions; steps={steps} nonzero_legs={legs} holds={holds} recovery_steps={recoverySteps} exact_checks={exactChecks} chained_growth_m={growth:R})"));
    }


    private static void RefinedBoundary()
    {
        int n=0,hit=0,clear=0,retained=0;
        void Require(bool ok,string why)
        {
            n++;
            if(!ok)throw new InvalidOperationException("EFP-6E.5.4F1: "+why);
        }
        uint state=0x6e54f1u;
        double Unit()
        {
            state^=state<<13;state^=state>>17;state^=state<<5;
            return state/(double)uint.MaxValue;
        }
        var edge=new MotionTriangle(new(0,0,-4),new(0,0,4),new(0,4,0));
        for(int i=0;i<2048;i++)
        {
            float y=(float)((Unit()*4-2)*1e-6),dy=(float)((Unit()*4-2)*1e-6);
            float x=(float)(.01+1.19*Unit());
            var box=new SampleBodyBox(new(x,y-.25f,-.125f),new(x+.25f,y,.125f),true);
            var chord=new NativeRootChord(new(0,dy,0),Vector3.UnitX);
            var face=i%2==0?edge:new MotionTriangle(edge.C,edge.B,edge.A);
            var exact=ExactContact(chord,box,face);
            var actual=BodyBoxSweep.Classify(chord,box,face);
            Require(exact!=EnvelopeContact.Invalid&&actual!=EnvelopeContact.Invalid,"supported boundary");
            Require(actual!=EnvelopeContact.Clear||exact==EnvelopeContact.Clear,
                $"no missed exact contact seed=6e54f1 case={i} exact={exact} actual={actual}");
            if(exact!=EnvelopeContact.Clear)hit++;
            else if(actual==EnvelopeContact.Clear)clear++;
            else retained++;
        }
        Require(hit>0&&clear>0&&retained>0,"mixed boundary coverage");
        var valid=new SampleBodyBox(new(-.25f),new(.25f),true);
        Require(BodyBoxSweep.Classify(new NativeRootChord(Vector3.Zero,Vector3.Zero,false),valid,edge)==EnvelopeContact.Invalid,"invalid chord flag");
        Require(BodyBoxSweep.Classify(new NativeRootChord(new(MathF.BitIncrement(32768f),0,0),Vector3.Zero),valid,edge)==EnvelopeContact.Invalid,"out of domain start");
        Require(BodyBoxSweep.Classify(new NativeRootChord(Vector3.Zero,new(0,MathF.BitDecrement(-32768f),0)),valid,edge)==EnvelopeContact.Invalid,"out of domain end");
        Require(BodyBoxSweep.Classify(new NativeRootChord(new(32768f,0,0),Vector3.Zero),valid,edge)!=EnvelopeContact.Invalid,"domain endpoint admitted");
        Console.WriteLine($"EFP_6E54_REFINED_BOUNDARY_PASS ({n} assertions; cases=2048 exact_hits={hit} clear={clear} retained={retained})");
    }

}
