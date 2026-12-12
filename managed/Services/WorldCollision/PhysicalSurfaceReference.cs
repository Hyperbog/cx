#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// A material row is a navigation observation, never a solid/passable rule.
// No stock ID lookup, visibility inference, or missing-row fallback.
internal enum WalkColumnRole { Unknown, WalkableRow, CheckedNonwalkRow, UncheckedNonwalkRow }
internal static class PhysicalSurfaceReference
{
    internal static WalkColumnRole Role(WalkSurfaceEvidence row)=> (row.Walk,row.WalkCheck) switch
    {
        (SurfaceField.Yes,SurfaceField.Yes)=>WalkColumnRole.WalkableRow,
        (SurfaceField.No,SurfaceField.Yes)=>WalkColumnRole.CheckedNonwalkRow,
        (SurfaceField.No,SurfaceField.No)=>WalkColumnRole.UncheckedNonwalkRow,
        _=>WalkColumnRole.Unknown
    };

    internal static bool TryFace(ReadOnlySpan<Vector3> vertices,int a,int b,int c,
        int surface,in Matrix4x4 world,out MotionTriangle triangle)
    {
        triangle=default;
        if(surface<0||(uint)a>=(uint)vertices.Length||(uint)b>=(uint)vertices.Length||
            (uint)c>=(uint)vertices.Length||world.M14!=0||world.M24!=0||
            world.M34!=0||world.M44!=1)return false;
        var x=Vector3.Transform(vertices[a],world);
        var y=Vector3.Transform(vertices[b],world);
        var z=Vector3.Transform(vertices[c],world);
        if(!FiniteWallFace.Finite(x)||!FiniteWallFace.Finite(y)||!FiniteWallFace.Finite(z))return false;
        var n=Vector3.Cross(y-x,z-x);
        if(!FiniteWallFace.Finite(n)||n==Vector3.Zero)return false;
        triangle=new(x,y,z);return true;
    }

    // Exact vertex-set equality only, independent of winding. No plane
    // extrapolation, tolerance weld, or alternate-triangulation equivalence.
    private static int Compare(Vector3 a,Vector3 b)
    {
        int x=a.X.CompareTo(b.X);if(x!=0)return x;
        int y=a.Y.CompareTo(b.Y);return y!=0?y:a.Z.CompareTo(b.Z);
    }
    internal static PhysicalFaceKey Key(uint owner,MotionTriangle t)
    {
        var a=t.A;var b=t.B;var c=t.C;
        if(Compare(a,b)>0)(a,b)=(b,a);
        if(Compare(b,c)>0)(b,c)=(c,b);
        if(Compare(a,b)>0)(a,b)=(b,a);
        return new(owner,a,b,c);
    }
}
internal readonly record struct PhysicalFaceKey(uint Owner,Vector3 A,Vector3 B,Vector3 C);
internal readonly record struct WalkmeshFaceObservation(uint Tile,uint Owner,uint Part,
    int Face,int Surface,bool Enabled,MotionTriangle Triangle);
internal readonly record struct PhysicalSurfaceSummary(bool Observed,int Faces,int ExactDrawMatches,
    int SurfaceIds,int MissingTiles,int Work,GeometryGap Gaps)
{
    internal static PhysicalSurfaceSummary Unknown=>new(false,0,0,0,0,0,
        GeometryGap.SceneInventory|GeometryGap.Material|GeometryGap.Dynamic);
}
#endif
