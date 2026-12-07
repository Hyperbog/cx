using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class NativeWalkBoundaryFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string s){n++;if(!ok)throw new InvalidOperationException("Walk boundary: "+s);}
        var a=new WalkBoundary(Vector3.Zero,Vector3.UnitX,1,(nint)10,(nint)10,1,0,0);
        var moved=a with { Actual=Vector3.UnitX,Count=0,Cursor=0 };
        Expect(NativeWalkBoundary.Compare(a,a,a,a)==WalkBoundaryEvidence.NativeNoProgress,"stationary");
        Expect(NativeWalkBoundary.Compare(a,a,moved,moved)==
            (WalkBoundaryEvidence.NativeProgress|WalkBoundaryEvidence.NativePathChanged),"native progress");
        var e=NativeWalkBoundary.Compare(a,a,moved,moved with { Actual=a.Actual });
        Expect(e.HasFlag(WalkBoundaryEvidence.LegacyRewind),"rewind");
        Expect(e.HasFlag(WalkBoundaryEvidence.NativePathChanged),"path not restored");
        Expect(e.HasFlag(WalkBoundaryEvidence.LegacyRootChanged),"root changed");
        Expect(NativeWalkBoundary.Compare(a,a,a,a with { Path=20 }).HasFlag(WalkBoundaryEvidence.LegacyPathChanged),"replacement");
        Expect(NativeWalkBoundary.Compare(a,a,a with { Server=1 },a).HasFlag(WalkBoundaryEvidence.OwnershipChanged),"server");
        Expect(NativeWalkBoundary.Compare(a,a,a with { Correction=10 },a).HasFlag(WalkBoundaryEvidence.OwnershipChanged),"correction");
        Expect(NativeWalkBoundary.Compare(a,a,a with { Driving=0 },a).HasFlag(WalkBoundaryEvidence.OwnershipChanged),"drive");
        Expect(NativeWalkBoundary.Compare(a,a with { Desired=Vector3.Zero },a,a).HasFlag(WalkBoundaryEvidence.PreparationChanged),"prepare");
        Expect(NativeWalkBoundary.Compare(a,a,a with { Actual=new(float.NaN) },a)==WalkBoundaryEvidence.Invalid,"nonfinite");
        Console.WriteLine($"EFP_NATIVE_WALK_BOUNDARY_SELFCHECK_PASS ({n} assertions, descriptive only)");
    }
}
