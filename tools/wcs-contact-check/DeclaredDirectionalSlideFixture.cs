using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class DeclaredDirectionalSlideFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Directional slide: "+why);}
        var scope=new DeclaredFiniteScope(new(72,8,1),3,10,20);
        Vector3 root=new(0,.5f,1);
        var box=new SampleBodyBox(root-new Vector3(.25f),root+new Vector3(.25f),true);
        var body=new DeclaredFinitePart(scope,1,3,FinitePartRole.Body,box,box,0);
        DeclaredFiniteFace Face(uint id,MotionTriangle t)=>new(scope,id,99,FiniteFaceRole.BarrierCandidate,t,t,0);
        var wall=Face(1,new(new(-5,0,-2),new(5,0,-2),new(0,0,5)));
        var corner=Face(2,new(new(-.5f,-5,-2),new(-.5f,5,-2),new(-.5f,0,5)));
        DeclaredSlideResult Run(Vector3 delta,DeclaredFiniteFace[]? f=null,DeclaredFinitePart[]? p=null,int budget=100000)
            =>DeclaredDirectionalSlideReference.Review(scope,root,root+delta,p??new[]{body},f??new[]{wall},0,budget);
        var r=Run(new(2,-1,0));
        Expect(r.Kind==DeclaredSlideKind.ApproachSlide&&r.Via.Y>.25f&&r.End.Y==r.Via.Y&&
            r.End.X==2&&(r.Selected&FiniteContactRole.BodyBarrier)==0,"approach then tangent");
        Expect(Vector3.Distance(root,r.Via)+Vector3.Distance(r.Via,r.End)<=MathF.Sqrt(5),"length budget");
        r=Run(new(0,-1,0));
        Expect(r.Kind==DeclaredSlideKind.Prefix&&r.End.Y>.25f&&r.End.Y<root.Y,"head-on prefix");
        Expect(Run(Vector3.UnitY).Kind==DeclaredSlideKind.Requested,"outward");
        Expect(Run(Vector3.UnitX).Kind==DeclaredSlideKind.Requested,"parallel");
        r=Run(new(-1,-1,0),new[]{wall,corner});
        Expect(r.Kind==DeclaredSlideKind.Prefix&&r.End.X>-.25f&&r.End.Y>.25f,"two simultaneous barriers");
        var beyond=Face(1,new(new(4,0,0),new(5,0,0),new(4.5f,0,2)));
        Expect(Run(-Vector3.UnitY,new[]{beyond}).Kind==DeclaredSlideKind.Requested,"finite edge");
        var overlap=Face(1,new(new(-5,.4f,-2),new(5,.4f,-2),new(0,.4f,5)));
        r=Run(Vector3.UnitY,new[]{overlap});
        Expect(r.Kind==DeclaredSlideKind.InitialContact&&r.End==root,"defer existing overlap");
        var floor=Face(2,new(new(-5,-5,.75f),new(5,-5,.75f),new(0,5,.75f))) with { Role=FiniteFaceRole.SupportCandidate };
        r=Run(Vector3.UnitX,new[]{wall,floor});
        Expect(r.Kind==DeclaredSlideKind.Requested&&(r.Selected&FiniteContactRole.BodySupport)!=0,"support reported separately");
        var equipmentBox=new SampleBodyBox(new(-.1f,-.1f,1),new(.1f,.1f,1.2f),true);
        var equipment=new DeclaredFinitePart(scope,2,4,FinitePartRole.Equipment,equipmentBox,equipmentBox,0);
        r=Run(Vector3.UnitX,p:new[]{body,equipment});
        Expect(r.Kind==DeclaredSlideKind.Requested&&(r.Selected&FiniteContactRole.EquipmentBarrier)!=0,"equipment report not body veto");
        Expect(Run(Vector3.UnitZ).Kind==DeclaredSlideKind.Unknown,"vertical unsupported");
        Expect(Run(Vector3.UnitX,p:new[]{body with {VertexReserve=.1}}).Kind==DeclaredSlideKind.Unknown,"animated interval refused");
        Expect(Run(Vector3.UnitX,new[]{wall with {VertexReserve=.1}}).Kind==DeclaredSlideKind.Unknown,"moving obstacle refused");
        Expect(Run(Vector3.UnitX,new[]{wall with {Role=FiniteFaceRole.SupportCandidate}}).Kind==DeclaredSlideKind.Unknown,"nonhorizontal support refused");
        Expect(Run(Vector3.UnitX,p:new[]{equipment}).Kind==DeclaredSlideKind.Unknown,"no body inventory");
        Expect(Run(Vector3.UnitX,budget:1).Kind==DeclaredSlideKind.Unknown,"budget");
        r=Run(new(2,-1,0),budget:500);
        Expect(r.Kind==DeclaredSlideKind.Unknown&&r.End==root&&r.Via==root&&r.Selected==0,"no partial verdict on later budget failure");
        Expect(Run(Vector3.UnitX,new[]{wall with {Scope=scope with {To=21}}}).Kind==DeclaredSlideKind.Unknown,"stale scope");
        CompareScans();
        Console.WriteLine($"EFP_DECLARED_DIRECTIONAL_SLIDE_PASS ({n} assertions, fixed-pose reference only)");
    }

    // Compare identical input/selection semantics with and without reusing
    // the original requested-path per-face results. Only work/tests differ.
    private static void CompareScans()
    {
        const int cap=20000000;
        int n=0,cases=0,improved=0;long oldWork=0,newWork=0,oldTests=0,newTests=0;
        void Require(bool ok,string why)
        {n++;if(!ok)throw new InvalidOperationException("EFP-6E.5.4F2: "+why);}
        var scope=new DeclaredFiniteScope(new(76,8,1),3,10,20);
        var root=new Vector3(0,.5f,1);
        var box=new SampleBodyBox(root-new Vector3(.25f),root+new Vector3(.25f),true);
        var body=new DeclaredFinitePart(scope,1,3,FinitePartRole.Body,box,box,0);
        var secondBox=new SampleBodyBox(new(-.15f,.3f,1.25f),new(.15f,.7f,1.75f),true);
        var extra=new SampleBodyBox(new(-.1f,-.125f,.9f),new(.1f,.125f,1.1f),true);
        var parts=new[]{body,body with {Id=2,Start=secondBox,End=secondBox},
            body with {Id=3,Owner=4,Role=FinitePartRole.Equipment,Start=extra,End=extra},
            body with {Id=4,Role=FinitePartRole.View,Start=extra,End=extra}};
        DeclaredFiniteFace Face(uint id,MotionTriangle tri,FiniteFaceRole role=FiniteFaceRole.BarrierCandidate)
            =>new(scope,id,99,role,tri,tri,0);
        MotionTriangle Wall(float y,float x)=>new(new(x-5,y,-2),new(x+5,y,-2),new(x,y,5));
        var wall=Face(1,Wall(0,0));
        var floor=Face(2,new(new(-5,-5,.75f),new(5,-5,.75f),new(0,5,.75f)),FiniteFaceRole.SupportCandidate);
        // Test cache output directly: body barrier, equipment-only barrier,
        // body support, no contact; distinct owners and separate role bits.
        var onlyEquipment=Face(2,Wall(-.1f,0));
        var distant=Face(4,Wall(-5,0));
        var directFaces=new[]{wall,onlyEquipment,floor with {Id=3},distant};
        var contactParts=new[]{body,parts[2]};
        var flags=new byte[]{255,255,255,255};
        var direct=DeclaredFiniteIntervalReference.Review(scope,contactParts,directFaces,0,cap,flags);
        Require(direct.Kind==FiniteIntervalKind.PotentialContact&&
            flags[0]==0&&flags[1]==0&&flags[2]==0&&flags[3]==0,"equipment/support do not set body flags");
        var crossing=body with {End=DeclaredDirectionalSlideReference.Shift(box,root,root-Vector3.UnitY)};
        contactParts[0]=crossing;
        direct=DeclaredFiniteIntervalReference.Review(scope,contactParts,directFaces,0,cap,flags);
        Require(direct.Kind==FiniteIntervalKind.PotentialContact&&flags[0]==1&&flags[1]==1&&flags[2]==0&&flags[3]==0,
            "multiple distinct barrier flags");
        Require(DeclaredFiniteIntervalReference.Review(scope,contactParts,directFaces,0,cap,new byte[1]).Kind==
            FiniteIntervalKind.Unknown,"wrong scratch size refuses");
        foreach(int count in new[]{1,4,16,64,257})
        {
            var faces=new DeclaredFiniteFace[count];faces[0]=wall;
            for(int j=1;j<count;j++)
            {
                // Distinct finite triangles, some blocking, some remote.
                float x=j%4==0?0:20+j*.5f;
                faces[j]=Face((uint)j+1,Wall(j%4==0?0:-j*.125f,x));
            }
            if(count>1)faces[1]=floor;
            foreach(int partCount in new[]{1,4})
            foreach(var delta in new[]{new Vector3(2,-1,0),new Vector3(0,-1,0),Vector3.UnitX,Vector3.UnitY})
            {
                var target=root+delta;
                DeclaredSlideResult Run(bool reuse,int budget)=>DeclaredDirectionalSlideReference.Review(
                    scope,root,target,parts.AsSpan(0,partCount),faces,0,budget,reuse);
                var old=Run(false,cap);var now=Run(true,cap);
                Require(old.Kind!=DeclaredSlideKind.Unknown&&now.Kind!=DeclaredSlideKind.Unknown,"valid comparison");
                Require((old with {Tests=now.Tests,Work=now.Work})==now,"selection and roles identical");
                Require(now.Work<=old.Work&&now.Tests<=old.Tests,"nonincreasing work");
                Require(Run(true,now.Work)==now,"exact optimized budget");
                var rejected=Run(true,now.Work-1);
                Require(rejected.Kind==DeclaredSlideKind.Unknown&&rejected.End==root&&rejected.Via==root&&
                    rejected.Selected==0&&(rejected.Gaps&GeometryGap.Budget)!=0&&rejected.Work<now.Work,
                    "no partial optimized result");
                cases++;if(now.Work<old.Work)improved++;
                oldWork+=old.Work;newWork+=now.Work;oldTests+=old.Tests;newTests+=now.Tests;
                if(delta.X!=2||count==257)continue;
                // Paired measurements within one process; diagnostic, not
                // a CI latency gate. Includes distinct faces and 1/4 parts.
                const int repeats=32;
                for(int i=0;i<8;i++){Run(false,cap);Run(true,cap);}
                var a=new long[repeats];var b=new long[repeats];var refusal=new long[repeats];
                long allocated=0;
                for(int i=0;i<repeats;i++)
                {
                    long stamp=System.Diagnostics.Stopwatch.GetTimestamp();
                    var prior=Run(false,cap);a[i]=System.Diagnostics.Stopwatch.GetTimestamp()-stamp;
                    long bytes=GC.GetAllocatedBytesForCurrentThread();
                    stamp=System.Diagnostics.Stopwatch.GetTimestamp();
                    var current=Run(true,cap);b[i]=System.Diagnostics.Stopwatch.GetTimestamp()-stamp;
                    allocated+=GC.GetAllocatedBytesForCurrentThread()-bytes;
                    stamp=System.Diagnostics.Stopwatch.GetTimestamp();
                    var refused=Run(true,now.Work-1);refusal[i]=System.Diagnostics.Stopwatch.GetTimestamp()-stamp;
                    Require(prior==old&&current==now&&refused==rejected,"paired deterministic measurements");
                }
                Array.Sort(a);Array.Sort(b);Array.Sort(refusal);
                double us=1000000.0/System.Diagnostics.Stopwatch.Frequency;
                Console.WriteLine(FormattableString.Invariant(
                    $"EFP_6E54_SCAN_METRIC faces={count} parts={partCount} old_work={old.Work} new_work={now.Work} old_tests={old.Tests} new_tests={now.Tests} old_p95_us={a[30]*us:F3} new_p95_us={b[30]*us:F3} new_max_us={b[31]*us:F3} refusal_p95_us={refusal[30]*us:F3} bytes_per_query={allocated/(double)repeats:F1}"));
            }
        }
        Require(improved>0&&newWork<oldWork&&newTests<oldTests,"measured work reduction");
        var bad=wall with {Owner=4};
        var badFaces=new[]{bad};
        var rejectedOwner=DeclaredDirectionalSlideReference.Review(scope,root,root+Vector3.UnitX,parts,badFaces,0,cap);
        Require(rejectedOwner.Kind==DeclaredSlideKind.Unknown&&rejectedOwner.End==root&&rejectedOwner.Selected==0,
            "late invalid owner does not authorize cache");
        Console.WriteLine($"EFP_6E54_SCAN_PASS ({n} assertions; cases={cases} improved={improved} old_work={oldWork} new_work={newWork} old_tests={oldTests} new_tests={newTests})");
    }

}
