using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class PhysicalSurfaceFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Physical surface: "+why);}
        // Original surfacemat.2da observations, not runtime material defaults.
        Expect(PhysicalSurfaceReference.Role(WalkSurfaceEvidence.Read(0,0,1,0))==WalkColumnRole.UncheckedNonwalkRow,"Obscuring");
        Expect(PhysicalSurfaceReference.Role(WalkSurfaceEvidence.Read(0,1,1,0))==WalkColumnRole.CheckedNonwalkRow,"Nonwalk");
        Expect(PhysicalSurfaceReference.Role(WalkSurfaceEvidence.Read(0,1,0,0))==WalkColumnRole.CheckedNonwalkRow,"Transparent");
        Expect(PhysicalSurfaceReference.Role(WalkSurfaceEvidence.Read(1,1,1,1))==WalkColumnRole.WalkableRow,"Water");
        Expect(PhysicalSurfaceReference.Role(WalkSurfaceEvidence.Read(1,1,0,0))==WalkColumnRole.WalkableRow,"Door/trigger metadata only");
        Expect(PhysicalSurfaceReference.Role(default)==WalkColumnRole.Unknown,"unknown row");
        Expect(PhysicalSurfaceReference.Role(WalkSurfaceEvidence.Read(1,0,0,0))==WalkColumnRole.Unknown,"unusual row");
        Vector3[] verts=[Vector3.Zero,Vector3.UnitX,Vector3.UnitZ];
        var m=Matrix4x4.CreateTranslation(145,45,4);
        Expect(PhysicalSurfaceReference.TryFace(verts,0,1,2,2,m,out var t),"placed face");
        Expect(t.A==new Vector3(145,45,4)&&t.B==new Vector3(146,45,4)&&t.C==new Vector3(145,45,5),"placement once");
        Expect(PhysicalSurfaceReference.TryFace(verts,0,1,2,200,m,out _),"unknown custom ID retained");
        Expect(!PhysicalSurfaceReference.TryFace(verts,0,1,3,2,m,out _),"invalid index");
        Expect(!PhysicalSurfaceReference.TryFace(verts,0,1,2,-1,m,out _),"invalid material");
        Expect(!PhysicalSurfaceReference.TryFace(verts,0,1,1,2,m,out _),"degenerate");
        Expect(!PhysicalSurfaceReference.TryFace(verts,0,1,2,2,m with { M44=0 },out _),"not affine");
        Expect(!PhysicalSurfaceReference.TryFace(verts,0,1,2,2,m with { M41=float.NaN },out _),"nonfinite");
        var key=PhysicalSurfaceReference.Key(11,t);
        Expect(key==PhysicalSurfaceReference.Key(11,new(t.C,t.A,t.B)),"cyclic");
        Expect(key==PhysicalSurfaceReference.Key(11,new(t.B,t.A,t.C)),"reverse");
        Expect(key!=PhysicalSurfaceReference.Key(12,t),"other owner");
        Expect(key!=PhysicalSurfaceReference.Key(11,new(t.A,t.B,t.C+Vector3.UnitX)),"coplanar different face");
        Expect(!PhysicalSurfaceSummary.Unknown.Observed&&PhysicalSurfaceSummary.Unknown.Gaps!=GeometryGap.None,"unknown not clearance");
        Console.WriteLine($"EFP_PHYSICAL_SURFACE_REFERENCE_PASS ({n} assertions, no material or native permit)");
    }
}
