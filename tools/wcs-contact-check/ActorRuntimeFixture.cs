using System;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using CX.Services.WorldCollision;

internal static class ActorRuntimeFixture
{
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string label)
        {checks++;if(!ok)throw new InvalidOperationException("Actor runtime: "+label);}
        var native=new NativeGroundObservation(81,3,2,1,Vector3.Zero,Vector3.UnitX,
            true,true,true,false,false,false,false);
        var good=new ActorClearanceReview(ActorContact.None,0,1);
        Expect(ActorRuntimeEligibility.Assess(good,native,0,0)==ActorRuntimeEligibility.HardBlockers,"ideal reference refused");
        var bad=ActorRuntimeEligibility.Assess(new(ActorContact.Unknown,GeometryGap.Budget,1),
            native with { Correction=true },2,65537);
        foreach(var flag in new[]{ActorRuntimeBlocker.GeometryGap,ActorRuntimeBlocker.UnresolvedContact,
            ActorRuntimeBlocker.WorkBudget,ActorRuntimeBlocker.Ownership,ActorRuntimeBlocker.TimeBudget,
            ActorRuntimeBlocker.AllocationBudget})
            Expect((bad&flag)!=0,"gate "+flag);
        Expect((ActorRuntimeEligibility.Assess(good,native,double.NaN,0)&
            ActorRuntimeBlocker.InvalidMeasurement)!=0,"invalid sample");
        Console.WriteLine($"EFP_ACTOR_RUNTIME_MODE dynamic_code={RuntimeFeature.IsDynamicCodeSupported}");
        foreach(var (parts,triangles,local) in new[]{(16,2048,1),(32,2048,64),(128,8192,64)})
        {
            var rev=new GeometryRevision(81,2,1);
            var lo=new Vector3(-100);var hi=new Vector3(100);
            var store=new CameraSpatialStore(rev.Session,rev.Scene,lo,hi);
            var items=new SpatialTriangle[triangles];
            for(int i=0;i<items.Length;i++)
            {
                float x=i<local?0:20+(i%40);
                float y=i<local?0:(i/40)%40;
                var t=new MotionTriangle(new(x,y-1,-1),new(x,y+1,-1),new(x,y,1));
                items[i]=new((uint)(1000+i/8),(uint)(20000+i/8),i,t,0);
            }
            Expect(store.Reset(rev,items,0),"scene");
            var start=new ActorPartEnvelope[parts];var end=new ActorPartEnvelope[parts];
            for(int i=0;i<parts;i++)
            {
                bool body=i<parts*3/4;
                start[i]=new(body?3u:4u,(uint)(100+i),body?ActorPartRole.Body:ActorPartRole.Attachment,
                    new(-1,(i%8)*.025f,0),.2);
                end[i]=start[i] with { Center=new(1,start[i].Center.Y,0) };
            }
            var key=new ActorPoseKey(81,2,3,1,1);var next=key with { Pose=2 };
            var scratch=new SpatialTriangle[triangles];
            const int budget=2000000;
            ActorClearanceReview Run()=>ActorClearanceReference.Review(store,rev,key,next,start,end,0,true,scratch,budget);
            ActorContact expected=0;
            for(int i=0;i<parts;i++)
                foreach(var t in items)
                {
                    var hit=CameraSphere.Sweep(start[i].Center,end[i].Center,start[i].Radius,t.Triangle,out _);
                    if(hit==EnvelopeContact.Invalid||hit==EnvelopeContact.InitialContact)
                        throw new InvalidOperationException("unexpected oracle state");
                    if(hit==EnvelopeContact.Impact)expected|=i<parts*3/4?ActorContact.BodyImpact:ActorContact.AttachmentImpact;
                }
            var reference=Run();
            Expect(reference.Contact==expected&&expected==(ActorContact.BodyImpact|ActorContact.AttachmentImpact),"dense oracle");
            Expect(ActorClearanceReference.Review(store,rev,key,next,start,end,GeometryGap.DrawBounds,true,scratch,budget).Contact==ActorContact.Unknown,"missing pose");
            Expect(ActorClearanceReference.Review(store,rev,key,next,start,end,0,true,scratch,1).Gaps.HasFlag(GeometryGap.Budget),"preflight work");
            var wrong=start[0];start[0]=wrong with { Object=5 };
            Expect(Run().Contact==ActorContact.Unknown,"body owner");start[0]=wrong;
            for(int i=0;i<8;i++)Run();
            Measure("actor",parts,triangles,local,24,()=>Run(),reference);
            int shard=CameraSpatialStore.PartitionFor(items[0].Object);
            var original=Array.FindAll(items,t=>CameraSpatialStore.PartitionFor(t.Object)==shard);
            var shifted=(SpatialTriangle[])original.Clone();
            // Move a remote triangle only, keeping the measured actor contact fixed.
            int last=shifted.Length-1;
            var tri=shifted[last].Triangle;
            shifted[last]=shifted[last] with { Triangle=new(tri.A+Vector3.UnitZ,tri.B+Vector3.UnitZ,tri.C+Vector3.UnitZ) };
            var u0=new[]{new SpatialPartitionUpdate(shard,original)};
            var u1=new[]{new SpatialPartitionUpdate(shard,shifted)};
            int seq=0;
            ActorClearanceReview Update()
            {
                var n=rev with { Revision=rev.Revision+1 };
                if(!store.Apply(rev,n,++seq%2==0?u0:u1,0))throw new InvalidOperationException("update failed");
                rev=n;
                return new(ActorContact.Unknown,GeometryGap.Dynamic,store.LastRebuilt);
            }
            for(int i=0;i<4;i++)Update();
            Measure("partition_update",parts,triangles,local,24,Update,new(ActorContact.Unknown,GeometryGap.Dynamic,1));
            Expect(Run().Contact==expected,"retained contact after update");
            store.Invalidate();
            Expect(Run().Contact==ActorContact.Unknown,"retired store");
            Expect(ActorRuntimeEligibility.Assess(reference,native,0,0)!=0,"no authority");
        }
        Console.WriteLine($"EFP_ACTOR_RUNTIME_SELFCHECK_PASS ({checks} assertions, 3 workloads, no native authorization)");
    }

    private static void Measure(string phase,int parts,int triangles,int local,int n,
        Func<ActorClearanceReview> run,ActorClearanceReview expected)
    {
        var time=new double[n];var alloc=new long[n];int overTime=0,overBytes=0;
        for(int i=0;i<n;i++)
        {
            long before=GC.GetAllocatedBytesForCurrentThread(),t=Stopwatch.GetTimestamp();
            var value=run();
            double ms=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
            long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
            if(value!=expected)throw new InvalidOperationException("benchmark unstable: "+phase);
            time[i]=ms;alloc[i]=bytes;
            if(ms>1)overTime++;if(bytes>65536)overBytes++;
        }
        Array.Sort(time);Array.Sort(alloc);
        Console.WriteLine(FormattableString.Invariant(
            $"EFP_ACTOR_RUNTIME_BENCH phase={phase} parts={parts} triangles={triangles} local={local} samples={n} work={expected.Work} p50_ms={(time[n/2-1]+time[n/2])/2:F6} p95_ms={time[(int)Math.Ceiling(n*.95)-1]:F6} max_ms={time[^1]:F6} p50_bytes={(alloc[n/2-1]+alloc[n/2])/2} max_bytes={alloc[^1]} over_1ms={overTime} over_64KiB={overBytes}"));
        if(phase=="actor"&&alloc[^1]!=0)throw new InvalidOperationException("actor query allocated");
    }
}
