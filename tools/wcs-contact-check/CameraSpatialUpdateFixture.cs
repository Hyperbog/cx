using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraSpatialUpdateFixture
{
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string why)
        { checks++; if(!ok)throw new InvalidOperationException("Spatial update: "+why); }
        Vector3 lo=new(-100),hi=new(100);
        var r=new GeometryRevision(9,0x100002,1);
        SpatialTriangle Make(uint o,int i,float x)=>new(o,o+100,i,
            new(new(x,0,0),new(x,1,0),new(x,0,1)),ObstacleEvidence.MotionUnverified);
        var a=Make(0x100001,0,0); var b=Make(0x100002,0,10);
        int pa=CameraSpatialStore.PartitionFor(a.Object),pb=CameraSpatialStore.PartitionFor(b.Object);
        Expect(pa!=pb,"distinct shards");
        var store=new CameraSpatialStore(r.Session,r.Scene,lo,hi);
        Expect(store.Reset(r,new[]{a,b},GeometryGap.Material),"baseline");
        var buffer=new SpatialTriangle[16];
        var moved=a with { Triangle=new(new(20,0,0),new(20,1,0),new(20,0,1)) };
        var n=r with { Revision=2 };
        Expect(store.Apply(r,n,new[]{new SpatialPartitionUpdate(pa,new[]{moved})},0),"replace");
        Expect(store.LastRebuilt==1,"reuse 15 shards");
        Expect(store.Query(r,lo,hi,buffer,1000).Kind==SpatialQueryKind.Stale,"retired revision");
        var q=store.Query(n,lo,hi,buffer,1000);
        Expect(q.Kind==SpatialQueryKind.Candidates&&q.Count==2&&
            buffer.AsSpan(0,q.Count).Contains(b)&&buffer.AsSpan(0,q.Count).Contains(moved),"updated plus retained");
        Expect(q.Gaps.HasFlag(GeometryGap.Material)&&q.Gaps.HasFlag(GeometryGap.Dynamic),"sticky gaps");
        Expect(store.Query(n,new(-1),new(1),buffer,1000).Count==0,"old location removed");
        var rand=new Random(433);
        // Repeated replacement of a single partition, against a fresh BVH.
        for(int i=0;i<100;i++)
        {
            r=n; n=r with { Revision=r.Revision+1 };
            moved=Make(a.Object,0,rand.Next(-90,90));
            Expect(store.Apply(r,n,new[]{new SpatialPartitionUpdate(pa,new[]{moved})},0),"delta");
            var fresh=CameraSpatialIndex.Create(n,lo,hi,new[]{moved,b},0)
                ?? throw new InvalidOperationException("fresh index");
            var expected=new SpatialTriangle[16];
            float x=rand.Next(-90,80);
            Vector3 qlo=new(x,-1,-1),qhi=new(x+20,2,2);
            var actual=store.Query(n,qlo,qhi,buffer,1000);
            var baseline=fresh.Query(n,qlo,qhi,expected,1000);
            Expect(actual.Kind==SpatialQueryKind.Candidates&&actual.Count==baseline.Count,"fresh count");
            for(int j=0;j<baseline.Count;j++)
                Expect(buffer.AsSpan(0,actual.Count).Contains(expected[j]),"fresh identity");
        }
        r=n; n=r with { Revision=r.Revision+1 };
        Expect(store.Apply(r,n,new[]{new SpatialPartitionUpdate(pa,Array.Empty<SpatialTriangle>())},0),"remove");
        Expect(store.Query(n,lo,hi,buffer,1000).Count==1,"removed owner");
        var recycled=Make(0x200001,0,30);
        r=n; n=r with { Revision=r.Revision+1 };
        Expect(store.Apply(r,n,new[]{new SpatialPartitionUpdate((CameraSpatialStore.PartitionFor(recycled.Object)+1)%CameraSpatialStore.PartitionCount,new[]{recycled})},0)==false,
            "wrong partition refused");
        Expect(store.Query(r,lo,hi,buffer,1000).Kind==SpatialQueryKind.Stale,"failed update retires");
        n=n with { Revision=n.Revision+1 };
        Expect(store.Reset(n,new[]{recycled,b},0),"fresh generation recovery");
        q=store.Query(n,lo,hi,buffer,1000);
        Expect(q.Count==2&&buffer.AsSpan(0,q.Count).Contains(recycled),"recycled owner");
        Expect(store.Query(n,lo,hi,buffer.AsSpan(0,1),1000).Kind==SpatialQueryKind.Budget,"aggregate output");
        Expect(store.Query(n,lo,hi,buffer,1).Kind==SpatialQueryKind.Budget,"aggregate work");
        r=n; n=r with { Revision=r.Revision+2 };
        Expect(!store.Apply(r,n,new[]{new SpatialPartitionUpdate(pb,new[]{b})},0),"skip revision");
        Expect(store.Query(r,lo,hi,buffer,1000).Kind==SpatialQueryKind.Stale,"skip invalidates");
        Expect(store.Reset(n,new[]{b},0),"reset after skip");
        store.Invalidate();
        Expect(store.Query(n,lo,hi,buffer,1000).Kind==SpatialQueryKind.Stale,"explicit mutation invalidation");
        Expect(!store.Reset(n,new[]{b},0),"no replay");
        Console.WriteLine($"EFP_SPATIAL_UPDATE_SELFCHECK_PASS ({checks} assertions, 100 differential updates)");
    }
}
