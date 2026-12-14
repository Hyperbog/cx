using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class DeclaredOverlapRecoveryFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Overlap recovery: "+why);}
        var scope=new DeclaredFiniteScope(new(73,8,1),3,10,20);
        Vector3 root=new(0,.125f,1);
        var box=new SampleBodyBox(root-new Vector3(.25f),root+new Vector3(.25f),true);
        var body=new DeclaredFinitePart(scope,1,3,FinitePartRole.Body,box,box,0);
        DeclaredFiniteFace Face(uint id,MotionTriangle t)=>new(scope,id,99,FiniteFaceRole.BarrierCandidate,t,t,0);
        var wall=Face(1,new(new(-5,0,-2),new(5,0,-2),new(0,0,5)));
        var side=Face(2,new(new(0,-5,-2),new(0,5,-2),new(0,0,5)));
        var witness=new DeclaredClearWitness(scope,root+new Vector3(1,1,0));
        DeclaredRecoveryResult Run(Vector3 d,DeclaredFiniteFace[]? fs=null,DeclaredFinitePart[]? ps=null,int budget=10000)
            =>DeclaredOverlapRecoveryReference.Review(scope,root,root+d,witness,ps??new[]{body},fs??new[]{wall},0,budget);
        var r=Run(new(0,.0625f,0));
        Expect(r.Kind==DeclaredRecoveryKind.FiniteRelief&&r.End==root+new Vector3(0,.0625f,0)&&
            r.Initial==1&&r.Remaining==1&&r.Improving==1,"partial outward");
        r=Run(Vector3.UnitY);
        Expect(r.Kind==DeclaredRecoveryKind.FiniteRelief&&r.Remaining==0&&r.Gaps!=0,"complete candidate clearance");
        Expect(Run(-Vector3.UnitY).Kind==DeclaredRecoveryKind.Inward,"deeper");
        Expect(Run(Vector3.UnitX).Kind==DeclaredRecoveryKind.Tangent,"tangent not escape");
        r=Run(new(.3f,.5f,0));
        Expect(r.Kind==DeclaredRecoveryKind.PlaneRelief&&r.End==root,"plane improvement not finite proof");
        r=Run(new(1,1,0),new[]{wall,side});
        Expect(r.Kind==DeclaredRecoveryKind.PlaneRelief&&r.Improving==2&&r.End==root,"diagonal corner not finite proof");
        Expect(Run(new(-1,1,0),new[]{wall,side}).Kind==DeclaredRecoveryKind.Inward,"opposed corner");
        var edge=Face(1,new(new(-.2f,0,0),new(.1f,0,0),new(.1f,0,2)));
        Expect(Run(new(.2f,.1f,0),new[]{edge}).Kind==DeclaredRecoveryKind.FiniteRelief,"toward finite edge with no new points");
        var second=Face(2,new(new(-5,.75f,-2),new(5,.75f,-2),new(0,.75f,5)));
        Expect(Run(Vector3.UnitY,new[]{wall,second}).Kind==DeclaredRecoveryKind.NewContact,"new barrier");
        var behind=new SampleBodyBox(new(-.1f,-.6f,.9f),new(.1f,-.4f,1.1f),true);
        var otherBody=body with { Id=2,Start=behind,End=behind };
        Expect(Run(Vector3.UnitY,ps:new[]{body,otherBody}).Kind==DeclaredRecoveryKind.NewContact,"new part contact same face");
        var far=Face(1,new(new(-5,-2,-2),new(5,-2,-2),new(0,-2,5)));
        Expect(Run(Vector3.UnitY,new[]{far}).Kind==DeclaredRecoveryKind.NoInitialContact,"no initial");
        var floor=Face(2,new(new(-5,-5,.75f),new(5,-5,.75f),new(0,5,.75f))) with {Role=FiniteFaceRole.SupportCandidate};
        r=Run(Vector3.UnitY,new[]{wall,floor});
        Expect(r.Kind==DeclaredRecoveryKind.FiniteRelief&&(r.OtherContacts&FiniteContactRole.BodySupport)!=0,"support separately reported");
        var item=body with {Id=2,Owner=4,Role=FinitePartRole.Equipment};
        Expect((Run(Vector3.UnitY,ps:new[]{body,item}).OtherContacts&FiniteContactRole.EquipmentBarrier)!=0,"equipment reported");
        DeclaredRecoveryResult With(DeclaredClearWitness? w)=>DeclaredOverlapRecoveryReference.Review(scope,root,root+Vector3.UnitY,w,new[]{body},new[]{wall},0,10000);
        Expect(With(null).Kind==DeclaredRecoveryKind.Unknown,"missing witness");
        Expect(With(witness with {Root=root}).Kind==DeclaredRecoveryKind.Unknown,"overlapping witness");
        Expect(With(witness with {Scope=scope with {To=21}}).Kind==DeclaredRecoveryKind.Unknown,"stale witness");
        Expect(Run(Vector3.UnitY,ps:new[]{body with {VertexReserve=.1}}).Kind==DeclaredRecoveryKind.Unknown,"animated pose");
        Expect(Run(Vector3.UnitY,new[]{wall with {VertexReserve=.1}}).Kind==DeclaredRecoveryKind.Unknown,"moving obstacle");
        var diagonal=Face(1,new(new(-5,-5,-2),new(5,5,-2),new(0,0,5)));
        Expect(Run(Vector3.UnitY,new[]{diagonal}).Kind==DeclaredRecoveryKind.Unknown,"noncoordinate contact");
        Expect(Run(Vector3.UnitZ).Kind==DeclaredRecoveryKind.Unknown,"vertical request");
        Expect(Run(Vector3.UnitY,budget:1).Kind==DeclaredRecoveryKind.Unknown,"budget");
        Expect(Run(Vector3.UnitY,ps:new[]{body,body}).Kind==DeclaredRecoveryKind.Unknown,"duplicate part");
        r=Run(Vector3.UnitY,new[]{wall,side with {Id=2,Scope=scope with {To=22}}});
        Expect(r.Kind==DeclaredRecoveryKind.Unknown&&r.End==root&&r.Initial==0,"no partial verdict");
        Qualify();
        Console.WriteLine($"EFP_DECLARED_OVERLAP_RECOVERY_PASS ({n} assertions, fixed declared geometry only)");
    }

    // Offline-only measurement. Timing is observational, never a CI speed gate.
    private static void Qualify()
    {
        int assertions=0;
        void Require(bool ok,string label)
        {
            assertions++;
            if(!ok)throw new InvalidOperationException("EFP-6E.5.4: "+label);
        }
        var scope=new DeclaredFiniteScope(new(74,8,1),3,10,20);
        const int budget=20000000;
        foreach(float offset in new[]{0f,128f,1024f,8192f,16384f})
        {
            Vector3 origin=new(offset,offset,1);
            var root=origin+new Vector3(0,.125f,0);
            var target=root+Vector3.UnitY;
            var box=new SampleBodyBox(root-new Vector3(.25f),root+new Vector3(.25f),true);
            var parts=new[]{new DeclaredFinitePart(scope,1,3,FinitePartRole.Body,box,box,0)};
            var tri=new MotionTriangle(origin+new Vector3(-5,0,-3),
                origin+new Vector3(5,0,-3),origin+new Vector3(0,0,4));
            var faces=new[]{new DeclaredFiniteFace(scope,1,99,FiniteFaceRole.BarrierCandidate,tri,tri,0)};
            var witness=new DeclaredClearWitness(scope,root+new Vector3(1,1,0));
            DeclaredRecoveryResult Recovery(int cap)=>DeclaredOverlapRecoveryReference.Review(
                scope,root,target,witness,parts,faces,0,cap);
            var r=Recovery(budget);
            Require(r.Kind==DeclaredRecoveryKind.FiniteRelief&&r.End==target&&r.Initial==1&&r.Remaining==0,
                "translated recovery "+offset);
            Require(r.Work==66,"one pair accounting");
            Require(Recovery(r.Work)==r,"exact recovery budget");
            var low=Recovery(r.Work-1);
            Require(low.Kind==DeclaredRecoveryKind.Unknown&&low.End==root&&low.Initial==0&&
                (low.Gaps&GeometryGap.Budget)!=0&&low.Work<=r.Work-1,"recovery budget refusal");
            var reversed=new MotionTriangle(tri.C,tri.B,tri.A);
            faces[0]=faces[0] with {Start=reversed,End=reversed};
            Require(Recovery(budget)==r,"winding independence");
            faces[0]=faces[0] with {Start=tri,End=tri};

            // Binary fractions remain representable at all chosen offsets.
            // Large margins deliberately avoid making a near-contact claim.
            var clearRoot=origin+new Vector3(0,.5f,0);
            var clearBox=new SampleBodyBox(clearRoot-new Vector3(.25f),clearRoot+new Vector3(.25f),true);
            parts[0]=parts[0] with {Start=clearBox,End=clearBox};
            var requested=clearRoot+new Vector3(2,-1,0);
            DeclaredSlideResult Slide(int cap)=>DeclaredDirectionalSlideReference.Review(
                scope,clearRoot,requested,parts,faces,0,cap);
            var s=Slide(budget);
            Require(s.Kind is DeclaredSlideKind.Prefix or DeclaredSlideKind.Tangent or DeclaredSlideKind.ApproachSlide,
                "translated slide "+offset);
            Require((s.Selected&FiniteContactRole.BodyBarrier)==0&&s.End!=clearRoot,"selected slide");
            double Length(Vector3 a,Vector3 b)
            {
                double x=(double)a.X-b.X,y=(double)a.Y-b.Y,z=(double)a.Z-b.Z;
                return Math.Sqrt(x*x+y*y+z*z);
            }
            Require(Length(clearRoot,s.Via)+Length(s.Via,s.End)<=Length(clearRoot,requested),
                "slide length");
            Require(s.Work>0&&s.Work<=budget&&s.Tests<=15,"one face work/test bounds");
            Require(Slide(s.Work)==s,"exact slide budget");
            var refused=Slide(s.Work-1);
            Require(refused.Kind==DeclaredSlideKind.Unknown&&refused.End==clearRoot&&refused.Via==clearRoot&&
                refused.Selected==0&&(refused.Gaps&GeometryGap.Budget)!=0&&refused.Work<=s.Work-1,
                "late budget discards partial selection");
            for(int i=0;i<16;i++)Require(Slide(budget)==s,"repeatable slide");
        }

        // Scale the declared inventory with distinct IDs and duplicate
        // geometry to exercise worst-case repeated blocking-face scans.
        // Duplicate triangles are valid supplied candidates, not asset data.
        foreach(int count in new[]{1,4,16,64})
        {
            Vector3 root=new(0,.5f,1),target=root+new Vector3(2,-1,0);
            var box=new SampleBodyBox(root-new Vector3(.25f),root+new Vector3(.25f),true);
            var parts=new[]{new DeclaredFinitePart(scope,1,3,FinitePartRole.Body,box,box,0)};
            var tri=new MotionTriangle(new(-5,0,-2),new(5,0,-2),new(0,0,5));
            var faces=new DeclaredFiniteFace[count];
            for(int i=0;i<count;i++)faces[i]=new(scope,(uint)i+1,99,FiniteFaceRole.BarrierCandidate,tri,tri,0);
            DeclaredSlideResult Run()=>DeclaredDirectionalSlideReference.Review(scope,root,target,parts,faces,0,budget);
            var expected=Run();
            Require(expected.Kind==DeclaredSlideKind.ApproachSlide&&expected.Work<=budget&&
                expected.Tests<=12+3*count,"scaled candidate bound "+count);
            const int repeats=32;
            for(int i=0;i<repeats;i++)Require(Run()==expected,"warmup repeatability");
            var ticks=new long[repeats];
            long bytes=GC.GetAllocatedBytesForCurrentThread();
            long start=System.Diagnostics.Stopwatch.GetTimestamp();
            bool same=true;
            for(int i=0;i<repeats;i++)
            {
                long t=System.Diagnostics.Stopwatch.GetTimestamp();
                same&=Run()==expected;
                ticks[i]=System.Diagnostics.Stopwatch.GetTimestamp()-t;
            }
            long elapsed=System.Diagnostics.Stopwatch.GetTimestamp()-start;
            long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
            Require(same,"scaled repeatability");
            Console.WriteLine(FormattableString.Invariant(
                $"EFP_6E54_METRIC faces={count} repeats={repeats} work={expected.Work} tests={expected.Tests} mean_us={elapsed*1000000.0/System.Diagnostics.Stopwatch.Frequency/repeats:F3} bytes_per_query={allocated/(double)repeats:F1}"));
            Array.Sort(ticks);
            double micros=1000000.0/System.Diagnostics.Stopwatch.Frequency;
            var refused=DeclaredDirectionalSlideReference.Review(scope,root,target,parts,faces,0,expected.Work-1);
            Require(refused.Kind==DeclaredSlideKind.Unknown&&refused.End==root&&refused.Via==root&&
                refused.Selected==0&&(refused.Gaps&GeometryGap.Budget)!=0&&refused.Work<expected.Work,"scaled budget refusal");
            Console.WriteLine(FormattableString.Invariant(
                $"EFP_6E54_TAIL faces={count} samples={repeats} median_us={(ticks[15]+ticks[16])*.5*micros:F3} p95_us={ticks[30]*micros:F3} max_us={ticks[31]*micros:F3} refusal_work={refused.Work}"));
        }
        Console.WriteLine($"EFP_6E54_FOUNDATION_PASS ({assertions} assertions; offline reference only)");
    }

}
