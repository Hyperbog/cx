using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class GeometrySnapshotFixture
{
    internal static void Check()
    {
        int checks = 0;
        void Expect(bool ok, string label)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Geometry snapshot: " + label);
        }
        var revision = new GeometryRevision(1, 10, 20);
        Vector3 lo = new(-10), hi = new(10);
        Vector3 a = new(1,1,3), b = new(1,1,-3);
        MotionTriangle Wall(float z) => new(new(0,0,z),new(4,0,z),new(0,4,z));
        var original = new[] { Wall(-1), Wall(1) };
        CameraGeometrySnapshot New(ReadOnlySpan<MotionTriangle> tris, GeometryGap gaps = GeometryGap.None) =>
            CameraGeometrySnapshot.Create(revision,100,110,lo,hi,tris,gaps)
                ?? throw new InvalidOperationException("fixture create");
        var snapshot = New(original);
        var result = snapshot.Sweep(revision,100,109,a,b,.2);
        Expect(result.Kind == GeometrySweepKind.Impact && Math.Abs(result.Fraction-.3)<1e-7,
            "nearest finite triangle, not array order");
        original[0] = original[1] = Wall(8);
        Expect(snapshot.Sweep(revision,100,109,a,b,.2)==result,"immutable copied geometry");
        Expect(New(original).Sweep(revision,100,109,a,b,.2).Kind==GeometrySweepKind.Clear,
            "new snapshot observes changed geometry");
        Expect(snapshot.Sweep(revision with { Revision = 21 },100,109,a,b,.2).Reason==
            GeometrySweepReason.Stale,"geometry changed");
        Expect(snapshot.Sweep(revision with { Scene = 11 },100,109,a,b,.2).Reason==
            GeometrySweepReason.Stale,"scene generation changed");
        Expect(snapshot.Sweep(revision with { Session = 2 },100,109,a,b,.2).Reason==
            GeometrySweepReason.Stale,"session changed");
        Expect(snapshot.Sweep(revision,99,109,a,b,.2).Reason==GeometrySweepReason.Stale,"not issued");
        Expect(snapshot.Sweep(revision,100,110,a,b,.2).Reason==GeometrySweepReason.Stale,"route ends at expiry");
        Expect(snapshot.Sweep(revision,105,104,a,b,.2).Reason==GeometrySweepReason.Stale,"time reversal");
        Expect(snapshot.Sweep(revision,109,109,a,a,.2).Kind==GeometrySweepKind.Clear,"stationary at last tick");
        Expect(snapshot.Sweep(revision,100,101,new(1,1,1),a,.2).Kind==GeometrySweepKind.InitialContact,
            "initial overlap does not authorize retreat");
        foreach (var gap in new[] { GeometryGap.SceneInventory,GeometryGap.DrawBounds,
            GeometryGap.Material,GeometryGap.Dynamic,GeometryGap.Transform,GeometryGap.Budget,
            GeometryGap.Malformed,(GeometryGap)128 })
        {
            var incomplete = New(Array.Empty<MotionTriangle>(),gap);
            Expect(incomplete.Gaps==gap,"gap retained");
            Expect(incomplete.Sweep(revision,100,101,a,b,.2).Reason==GeometrySweepReason.Incomplete,
                "incomplete empty region is not clear");
        }
        var empty = New(Array.Empty<MotionTriangle>());
        Expect(empty.Sweep(revision,100,109,a,b,.2).Kind==GeometrySweepKind.Clear,
            "externally attested empty region");
        Expect(empty.Sweep(revision,100,109,new(9,0,0),new(9.9f,0,0),.2).Reason==
            GeometrySweepReason.OutsideCoverage,"centre fits but reserve does not");
        Expect(empty.Sweep(revision,100,109,new(9,0,0),new(9,0,0),1).Reason==
            GeometrySweepReason.OutsideCoverage,"padding at coverage boundary");
        Expect(empty.Sweep(revision,100,109,a,b,11).Reason==GeometrySweepReason.OutsideCoverage,
            "expanded projection requires larger coverage");
        foreach(double r in new[]{0,-1,double.NaN,double.PositiveInfinity})
            Expect(empty.Sweep(revision,100,101,a,b,r).Reason==GeometrySweepReason.InvalidInput,"bad radius");
        Expect(empty.Sweep(revision,100,101,new(float.NaN,0,0),b,.2).Reason==
            GeometrySweepReason.InvalidInput,"bad eye");
        Expect(New(new[]{Wall(1),new MotionTriangle(Vector3.Zero,Vector3.Zero,Vector3.UnitX)})
            .Sweep(revision,100,101,a,b,.2).Reason==GeometrySweepReason.InvalidTriangle,
            "invalid geometry even after a hit");
        Expect(New(new[]{new MotionTriangle(new(float.NaN,0,0),Vector3.UnitY,Vector3.UnitZ)})
            .Gaps.HasFlag(GeometryGap.Malformed),"nonfinite vertex");
        Expect(New(new MotionTriangle[CameraGeometrySnapshot.MaxTriangles+1]).Gaps.HasFlag(GeometryGap.Budget),
            "triangle budget cannot silently truncate");
        Expect(CameraGeometrySnapshot.Create(revision,100,110,hi,lo,original,0)==null,"inverted box");
        Expect(CameraGeometrySnapshot.Create(revision,110,110,lo,hi,original,0)==null,"empty lifetime");
        Expect(CameraGeometrySnapshot.Create(default,100,110,lo,hi,original,0)==null,"invalid identity");
        Console.WriteLine($"EFP_GEOMETRY_SNAPSHOT_SELFCHECK_PASS ({checks} assertions)");
    }
}
