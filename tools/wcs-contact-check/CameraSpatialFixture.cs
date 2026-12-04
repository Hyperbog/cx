using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraSpatialFixture
{
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string label)
        { checks++; if(!ok)throw new InvalidOperationException("Spatial index: "+label); }
        var rev=new GeometryRevision(1,2,3);
        Vector3 lo=new(-100),hi=new(100);
        SpatialTriangle Make(int i,Vector3 p)=>new(0x100001,0x200001,i,
            new(p,p+Vector3.UnitY,p+Vector3.UnitZ),ObstacleEvidence.MaterialUnverified);
        var rng=new Random(421);
        Vector3 V()=>new(rng.Next(-90,90),rng.Next(-90,90),rng.Next(-90,90));
        var items=new SpatialTriangle[2048];
        for(int i=0;i<items.Length;i++)items[i]=Make(i,V());
        // Coincident geometry is valid if its provenance is distinct.
        items[1]=items[0] with { Index=1 };
        var index=CameraSpatialIndex.Create(rev,lo,hi,items,GeometryGap.Dynamic)
            ?? throw new InvalidOperationException("Spatial index build");
        Expect(index.Count==items.Length,"build");
        var output=new SpatialTriangle[items.Length];
        var seen=new bool[items.Length];
        bool Touch(SpatialTriangle s,Vector3 a,Vector3 b)
        {
            var t=s.Triangle;
            return Math.Min(t.A.X,Math.Min(t.B.X,t.C.X))<=b.X &&
                Math.Max(t.A.X,Math.Max(t.B.X,t.C.X))>=a.X &&
                Math.Min(t.A.Y,Math.Min(t.B.Y,t.C.Y))<=b.Y &&
                Math.Max(t.A.Y,Math.Max(t.B.Y,t.C.Y))>=a.Y &&
                Math.Min(t.A.Z,Math.Min(t.B.Z,t.C.Z))<=b.Z &&
                Math.Max(t.A.Z,Math.Max(t.B.Z,t.C.Z))>=a.Z;
        }
        for(int k=0;k<300;k++)
        {
            Vector3 a=k==0?lo:k==1?items[0].Triangle.A:V();
            Vector3 b=k==0?hi:k==1?a:Vector3.Min(hi,a+new Vector3(rng.Next(0,25)));
            var q=index.Query(rev,a,b,output,100000);
            Expect(q.Kind==SpatialQueryKind.Candidates && q.Gaps==(GeometryGap.Dynamic|GeometryGap.SceneInventory),"query");
            Array.Clear(seen);
            for(int j=0;j<q.Count;j++)
            {
                var s=output[j];
                Expect(!seen[s.Index]&&s==items[s.Index],"provenance and uniqueness");
                seen[s.Index]=true;
            }
            bool match=true;
            for(int j=0;j<items.Length;j++)match&=seen[j]==Touch(items[j],a,b);
            Expect(match,"brute force "+k);
        }
        Expect(index.Query(rev with { Revision=4 },lo,hi,output,100000).Kind==SpatialQueryKind.Stale,"revision");
        Expect(index.Query(rev with { Scene=0x100002 },lo,hi,output,100000).Kind==SpatialQueryKind.Stale,"scene generation");
        Expect(index.Query(rev,new(-101),hi,output,100000).Kind==SpatialQueryKind.OutsideCoverage,"coverage");
        Expect(index.Query(rev,hi,lo,output,100000).Kind==SpatialQueryKind.Invalid,"inverted box");
        var shortBuffer=index.Query(rev,lo,hi,output.AsSpan(0,1),100000);
        Expect(shortBuffer.Kind==SpatialQueryKind.Budget&&shortBuffer.Count==0,"no partial buffer result");
        var limited=index.Query(rev,lo,hi,output,1);
        Expect(limited.Kind==SpatialQueryKind.Budget&&limited.Count==0,"work exhaustion");
        Expect(CameraSpatialIndex.Create(rev,lo,hi,new[]{items[0],items[0]},0)==null,"duplicate identity");
        Expect(CameraSpatialIndex.Create(rev,lo,hi,new[]{Make(0,new(float.NaN,0,0))},0)==null,"nonfinite");
        Expect(CameraSpatialIndex.Create(rev,lo,hi,new[]{Make(0,new(200))},0)==null,"outside source");
        var empty=CameraSpatialIndex.Create(rev,lo,hi,Array.Empty<SpatialTriangle>(),0)!;
        Expect(empty.Query(rev,lo,hi,Span<SpatialTriangle>.Empty,1)==
            new SpatialQuery(SpatialQueryKind.Candidates,0,0,GeometryGap.SceneInventory),"empty not clearance");
        var saved=items[0]; items[0]=Make(0,new(99));
        var copied=index.Query(rev,saved.Triangle.A,saved.Triangle.A,output,100000);
        Expect(output.AsSpan(0,copied.Count).Contains(saved),"owned input");
        Console.WriteLine($"EFP_SPATIAL_INDEX_SELFCHECK_PASS ({checks} assertions, 300 differential boxes)");
    }
}
