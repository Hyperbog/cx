using System;
using System.Diagnostics;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraRegionalFixture
{
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string why)
        { checks++; if(!ok)throw new InvalidOperationException("Regional sweep: "+why); }
        var rng=new Random(447);
        Vector3 lo=new(-100),hi=new(100);
        var rev=new GeometryRevision(57,2,1);
        var items=new SpatialTriangle[2048];
        for(int i=0;i<items.Length;i++)
        {
            Vector3 p=new(rng.Next(-90,90),rng.Next(-90,90),rng.Next(-90,90));
            items[i]=new((uint)(i/8+1),1,i,new(p,p+Vector3.UnitY,p+Vector3.UnitZ),0);
        }
        items[0]=items[0] with { Triangle=new(new(0,-2,-2),new(0,2,-2),new(0,0,2)) };
        var store=new CameraSpatialStore(rev.Session,rev.Scene,lo,hi);
        Expect(store.Reset(rev,items,0),"baseline");
        var scratch=new SpatialTriangle[items.Length];
        RegionalSweep Run(Vector3 a,Vector3 b,double r)=>CameraRegionalSweep.Review(store,rev,a,b,r,scratch,100000);
        for(int i=0;i<240;i++)
        {
            Vector3 p=new(rng.Next(-80,80),rng.Next(-80,80),rng.Next(-80,80));
            Vector3 a=i<3?new(i==0?0:-2,0,0):p;
            Vector3 b=i==0?a:i==1?new(2,0,0):i==2?new(-1,0,0):p+new Vector3(4,2,1);
            double radius=.25;
            var actual=Run(a,b,radius);
            bool initial=false,impact=false;double first=1;
            foreach(var t in items)
            {
                var hit=CameraSphere.Sweep(a,b,radius,t.Triangle,out double at);
                if(hit==EnvelopeContact.Invalid)throw new InvalidOperationException("oracle invalid");
                if(hit==EnvelopeContact.InitialContact)initial=true;
                if(hit==EnvelopeContact.Impact){impact=true;first=Math.Min(first,at);}
            }
            var kind=initial?RegionalSweepKind.PotentialInitialContact:
                impact?RegionalSweepKind.PotentialImpact:RegionalSweepKind.NoCandidateContact;
            Expect(actual.Kind==kind&&actual.Fraction==(initial?0:impact?first:1),"differential "+i);
            Expect(actual.Gaps.HasFlag(GeometryGap.SceneInventory),"never authorized");
        }
        var hitResult=Run(new(-2,0,0),new(2,0,0),.25);
        Expect(hitResult.Kind==RegionalSweepKind.PotentialImpact,"impact");
        Expect(Run(Vector3.Zero,Vector3.Zero,.25).Kind==RegionalSweepKind.PotentialInitialContact,"initial");
        Expect(Run(new(-99.9f),new(-99.9f),.25).QueryKind==SpatialQueryKind.OutsideCoverage,"coverage");
        Expect(Run(Vector3.Zero,Vector3.One,double.NaN).Kind==RegionalSweepKind.Unknown,"invalid");
        Expect(CameraRegionalSweep.Review(store,rev with { Revision=2 },Vector3.Zero,Vector3.One,.25,scratch,100000).QueryKind==SpatialQueryKind.Stale,"stale");
        Expect(CameraRegionalSweep.Review(store,rev,new(-2,0,0),new(2,0,0),.25,Span<SpatialTriangle>.Empty,100000).QueryKind==SpatialQueryKind.Budget,"scratch overflow");
        Expect(CameraRegionalSweep.Review(store,rev,new(-2,0,0),new(2,0,0),.25,scratch,hitResult.Work-1).QueryKind==SpatialQueryKind.Budget,"combined work limit");
        // A remote invalid/sliver triangle must not become an optimistic
        // no-contact result just because its box is outside the query.
        var bad=items[1] with { Triangle=new(new(90),new(90,90,91),new(90,90,92)) };
        var next=rev with { Revision=2 };
        Expect(store.Reset(next,new[]{items[0],bad},0),"retain unsupported evidence");
        Expect(CameraRegionalSweep.Review(store,next,Vector3.Zero,Vector3.One,.25,scratch,100000).Kind==RegionalSweepKind.Unknown,"remote malformed gap");
        Expect(store.Reset(next with { Revision=3 },items,0),"restore");
        rev=next with { Revision=3 };
        // Same thread, preallocated arrays, no logging/timing allocations
        // inside measured review. Timing is descriptive, zero bytes is asserted.
        for(int i=0;i<64;i++)Run(new(-2,0,0),new(2,0,0),.25);
        const int samples=128;
        var times=new double[samples];
        long bytes=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<samples;i++)
        {
            long start=Stopwatch.GetTimestamp();
            var r=Run(new(-2,0,0),new(2,0,0),.25);
            times[i]=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if(r!=hitResult)throw new InvalidOperationException("benchmark result changed");
        }
        bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
        Expect(bytes==0,"steady-state allocation "+bytes);
        Array.Sort(times);
        Console.WriteLine(FormattableString.Invariant(
            $"EFP_REGIONAL_BENCH triangles={items.Length} candidates={hitResult.Candidates} work={hitResult.Work} samples={samples} p50_ms={(times[63]+times[64])/2:F6} p95_ms={times[121]:F6} max_ms={times[^1]:F6} total_bytes={bytes}"));
        Console.WriteLine($"EFP_REGIONAL_SWEEP_SELFCHECK_PASS ({checks} assertions, 240 exhaustive comparisons, zero steady-state allocations)");
    }
}
