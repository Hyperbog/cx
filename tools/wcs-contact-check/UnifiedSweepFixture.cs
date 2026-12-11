using System;
using System.Diagnostics;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class UnifiedSweepFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Unified sweep: "+why);}
        var rev=new GeometryRevision(944,2,1);
        var store=new CameraSpatialStore(rev.Session,rev.Scene,new(-100),new(100));
        var key=new ActorPoseKey(rev.Session,rev.Scene,10001,1,2);
        uint[] owners={key.Actor,10002};
        var items=new SpatialTriangle[2048];var rng=new Random(945);
        MotionTriangle Wall(float x)=>new(new(x,-2,-2),new(x,2,-2),new(x,0,2));
        items[0]=new(1,1,0,Wall(0),0);items[1]=new(2,1,0,Wall(4),0);
        for(int i=2;i<items.Length;i++)
        {
            Vector3 p=new(rng.Next(-90,90),rng.Next(-90,90),rng.Next(-90,90));
            items[i]=new((uint)(i+3),1,0,new(p,p+Vector3.UnitY,p+Vector3.UnitZ),0);
        }
        Expect(store.Reset(rev,items,0),"baseline");
        var scratch=new SpatialTriangle[items.Length];
        var d=new DeclaredEnvelopeSweep(key,new(-2,0,0),new(6,0,0),.25,.2,.25,true,true);
        UnifiedSweepReview Run(DeclaredEnvelopeSweep x,int budget=100000)
            =>UnifiedSweepReference.Review(store,rev,x,owners,0,scratch,budget);
        for(int i=0;i<240;i++)
        {
            Vector3 a=i==0?Vector3.Zero:i==1?new(-2,0,0):new(rng.Next(-80,80),rng.Next(-80,80),rng.Next(-80,80));
            Vector3 b=i<2?new(6,0,0):a+new Vector3(4,2,1);
            var x=d with { Start=a,End=b };
            var actual=Run(x);
            UnifiedSweepContact expected=0;double first=double.PositiveInfinity;
            foreach(var t in items)
            {
                var hit=CameraSphere.Sweep(a,b,x.ContinuousRadius,t.Triangle,out double at);
                if(hit==EnvelopeContact.Invalid)throw new InvalidOperationException("oracle invalid");
                if(hit==EnvelopeContact.InitialContact)expected|=UnifiedSweepContact.PotentialInitial;
                if(hit==EnvelopeContact.Impact){expected|=UnifiedSweepContact.PotentialImpact;first=Math.Min(first,at);}
            }
            Expect(actual.Contact==expected&&actual.FirstImpact==first,"exhaustive triangle agreement "+i);
            Expect(actual.Gaps!=0&&actual.Work<=100000,"observational bounded review");
            if(i==0)Expect(expected==(UnifiedSweepContact.PotentialInitial|UnifiedSweepContact.PotentialImpact),"initial and new impact retained");
        }
        var baseline=Run(d);
        Expect(baseline.Contact==UnifiedSweepContact.PotentialImpact,"impact");
        Expect(Run(d with { DeclaredLinear=false }).Contact==UnifiedSweepContact.Unknown,"missing trajectory");
        Expect(Run(d with { NumericSample=false }).Contact==UnifiedSweepContact.Unknown,"missing numerical sample");
        Expect(Run(d with { SampleRadius=.3 }).Contact==UnifiedSweepContact.Unknown,"numeric disagreement");
        Expect(Run(d with { ContinuousRadius=.2 }).Contact==UnifiedSweepContact.Unknown,"undersized declaration");
        Expect(Run(d with { Key=key with { Scene=3 } }).Contact==UnifiedSweepContact.Unknown,"identity");
        Expect(Run(d with { Start=new(-99.9f) }).QueryKind==SpatialQueryKind.OutsideCoverage,"outside capture");
        Expect(Run(d,baseline.Work-1).Contact==UnifiedSweepContact.Unknown,"combined cap");
        Expect(UnifiedSweepReference.Review(store,rev,d,owners,0,Span<SpatialTriangle>.Empty,100000).QueryKind
            ==SpatialQueryKind.Budget,"scratch refusal");
        Expect(UnifiedSweepReference.Review(store,rev,d,new[]{key.Actor,key.Actor},0,scratch,100000).Contact
            ==UnifiedSweepContact.Unknown,"duplicate owner");
        Expect(UnifiedSweepReference.Review(store,rev with { Revision=2 },d,owners,0,scratch,100000).QueryKind
            ==SpatialQueryKind.Stale,"stale revision");
        var next=rev with { Revision=2 };
        Expect(store.Reset(next,new[]{items[0] with { Object=owners[1] }},0),"self fixture");
        rev=next;Expect(Run(d).Contact==UnifiedSweepContact.Unknown,"self candidate refusal");
        next=rev with { Revision=3 };
        Expect(store.Reset(next,new[]{items[0],items[1] with { Triangle=new(new(90),new(90,90,91),new(90,90,92)) }},0),"malformed fixture");
        rev=next;Expect(Run(d).Contact==UnifiedSweepContact.Unknown,"remote malformed refusal");
        next=rev with { Revision=4 };Expect(store.Reset(next,items,0),"restore");rev=next;
        // Warm the identical timed/validated path. Generated record
        // equality can lazily initialize generic comparers; compare each
        // field directly so the fixture does not charge that setup to a
        // collision query. Keep the whole measured loop allocation check.
        double Measure()
        {
            long t=Stopwatch.GetTimestamp();var result=Run(d);
            double ms=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
            if(result.Contact!=baseline.Contact||result.Gaps!=baseline.Gaps||
                result.QueryKind!=baseline.QueryKind||!result.FirstImpact.Equals(baseline.FirstImpact)||
                result.Candidates!=baseline.Candidates||result.Work!=baseline.Work)
                throw new InvalidOperationException("unstable sweep");
            return ms;
        }
        var times=new double[128];
        for(int i=0;i<64;i++)Measure();
        int firstAllocated=-1;long maxBytes=0;
        long bytes=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<times.Length;i++)
        {
            long before=GC.GetAllocatedBytesForCurrentThread();
            times[i]=Measure();
            long delta=GC.GetAllocatedBytesForCurrentThread()-before;
            if(delta!=0&&firstAllocated<0)firstAllocated=i;
            maxBytes=Math.Max(maxBytes,delta);
        }
        bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
        Expect(bytes==0&&maxBytes==0,$"steady-state bytes {bytes} first_iteration={firstAllocated} max_iteration_bytes={maxBytes}");
        Expect(baseline.Work<items.Length,"sparse query work below exhaustive triangles");
        Array.Sort(times);
        Console.WriteLine(FormattableString.Invariant($"EFP_UNIFIED_SWEEP_BENCH triangles={items.Length} candidates={baseline.Candidates} work={baseline.Work} samples={times.Length} p50_ms={(times[63]+times[64])/2:F6} p95_ms={times[121]:F6} max_ms={times[^1]:F6} total_bytes={bytes}"));
        Console.WriteLine($"EFP_UNIFIED_SWEEP_SELFCHECK_PASS ({n} assertions, 240 exhaustive triangle comparisons, conditional linear trajectory only, zero steady-state query allocations)");
    }
}
