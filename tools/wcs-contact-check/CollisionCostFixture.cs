using System;
using System.Diagnostics;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CollisionCostFixture
{
    private readonly record struct Sample(Vector3 A,Vector3 B,double R,MotionTriangle T);
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string why){checks++;if(!ok)throw new InvalidOperationException("Collision cost: "+why);}
        MotionTriangle wall=new(new(0,-1,-1),new(0,1,-1),new(0,0,1));
        var samples=new Sample[4096];
        var rng=new Random(462);
        Vector3 P()=>new((float)(rng.NextDouble()*6-3),(float)(rng.NextDouble()*6-3),(float)(rng.NextDouble()*6-3));
        for(int i=0;i<samples.Length;i++)
        {
            var t=i%4==0?wall:new MotionTriangle(P(),P(),P());
            samples[i]=new(P(),P(),.02+rng.NextDouble(),t);
        }
        samples[0]=new(new(-2,0,0),new(2,0,0),.2,wall);
        samples[1]=new(new(-2,0,1.1f),new(2,0,1.1f),.2,wall);
        samples[2]=new(new(-2,3,0),new(2,3,0),.2,wall);
        samples[3]=new(new(-.1f,0,0),new(2,0,0),.2,wall);
        samples[4]=new(Vector3.Zero,Vector3.One,.2,new(Vector3.Zero,Vector3.Zero,Vector3.Zero));
        samples[5]=samples[0] with { R=double.NaN };
        var kinds=new int[4];
        foreach(var x in samples)
        {
            var full=CameraSphere.Sweep(x.A,x.B,x.R,x.T,out _);
            Expect(CameraSphere.Classify(x.A,x.B,x.R,x.T)==full,"classification agreement");
            switch(full)
            {
                case EnvelopeContact.Clear:kinds[0]++;break;
                case EnvelopeContact.Impact:kinds[1]++;break;
                case EnvelopeContact.InitialContact:kinds[2]++;break;
                case EnvelopeContact.Invalid:kinds[3]++;break;
            }
        }
        foreach(int k in kinds)Expect(k>0,"all contact classes exercised");
        int Run(bool fast)
        {
            int sum=0;
            foreach(var x in samples)sum+=(int)(fast?CameraSphere.Classify(x.A,x.B,x.R,x.T):
                CameraSphere.Sweep(x.A,x.B,x.R,x.T,out _));
            return sum;
        }
        int expected=Run(false);
        for(int i=0;i<4;i++){Run(true);Run(false);}
        double[] fullTime=new double[24],fastTime=new double[24];
        long allocated=0;
        void Measure(bool fast,int i)
        {
            long bytes=GC.GetAllocatedBytesForCurrentThread(),t=Stopwatch.GetTimestamp();
            int sum=Run(fast);
            double elapsed=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
            allocated+=GC.GetAllocatedBytesForCurrentThread()-bytes;
            (fast?fastTime:fullTime)[i]=elapsed;
            if(sum!=expected)throw new InvalidOperationException("unstable classification");
        }
        for(int i=0;i<24;i++)
        {if(i%2==0){Measure(false,i);Measure(true,i);}else{Measure(true,i);Measure(false,i);}}
        Array.Sort(fullTime);Array.Sort(fastTime);
        Expect(allocated==0,"kernel allocations");
        Console.WriteLine(FormattableString.Invariant(
            $"EFP_COLLISION_KERNEL_BENCH calls={samples.Length} samples=24 clear={kinds[0]} impact={kinds[1]} initial={kinds[2]} invalid={kinds[3]} full_p50_ms={(fullTime[11]+fullTime[12])/2:F6} full_p95_ms={fullTime[22]:F6} classify_p50_ms={(fastTime[11]+fastTime[12])/2:F6} classify_p95_ms={fastTime[22]:F6} total_bytes={allocated}"));

        var rev=new GeometryRevision(96,2,1);
        var lo=new Vector3(-20);var hi=new Vector3(20);
        // Exercise non-power-of-two node counts around leaf boundaries.
        foreach(int count in new[]{0,1,7,8,9,15,16,17,31,32,33,63,64,65,511,512,513})
        {
            var entries=new SpatialTriangle[count];
            for(int i=0;i<count;i++)entries[i]=new(1,2,i,wall,0);
            var tree=CameraSpatialIndex.Create(rev,lo,hi,entries,0);
            Expect(tree!=null,"tree size "+count);
            var output=new SpatialTriangle[count];
            var q=tree!.Query(rev,lo,hi,output,10000);
            Expect(q.Kind==SpatialQueryKind.Candidates&&q.Count==count,"full query");
            if(count>1)
            {
                entries[^1]=entries[0] with { Triangle=new(wall.A+Vector3.UnitX,wall.B+Vector3.UnitX,wall.C+Vector3.UnitX) };
                Expect(CameraSpatialIndex.Create(rev,lo,hi,entries,0)==null,"duplicate key");
            }
        }
        var store=new CameraSpatialStore(96,2,lo,hi);
        Expect(store.Reset(rev,Array.Empty<SpatialTriangle>(),0),"empty baseline");
        // The aggregate cap must reject before building either replacement.
        var large=new SpatialTriangle[CameraSpatialIndex.MaxEntries];
        var one=new SpatialTriangle[1];
        uint obj=1,other=2;
        Expect(CameraSpatialStore.PartitionFor(obj)!=CameraSpatialStore.PartitionFor(other),"distinct shards");
        for(int i=0;i<large.Length;i++)large[i]=new(obj,2,i,wall,0);
        one[0]=new(other,3,0,wall,0);
        var changes=new[]{new SpatialPartitionUpdate(CameraSpatialStore.PartitionFor(obj),large),
            new SpatialPartitionUpdate(CameraSpatialStore.PartitionFor(other),one)};
        long before=GC.GetAllocatedBytesForCurrentThread();
        bool accepted=store.Apply(rev,rev with { Revision=2 },changes,0);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Expect(!accepted&&store.Revision==default,"aggregate cap retires");
        Expect(bytes<65536,"aggregate refused before tree allocation");
        Console.WriteLine($"EFP_COLLISION_COST_SELFCHECK_PASS ({checks} assertions, exact classification agreement, compact nodes, aggregate cap)");
    }
}
