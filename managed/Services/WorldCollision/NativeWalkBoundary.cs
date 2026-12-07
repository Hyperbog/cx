#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Pointer values are observations only; equality is NOT a path lifetime proof.
internal readonly record struct WalkBoundary(Vector3 Actual,Vector3 Desired,
    long Count,nint Path,nint Cursor,int Driving,int Server,long Correction);
[Flags]
internal enum WalkBoundaryEvidence
{
    None=0, Invalid=1, NativeNoProgress=2, NativeProgress=4,
    NativePathChanged=8, OwnershipChanged=16, PreparationChanged=32,
    LegacyPathChanged=64, LegacyRootChanged=128, LegacyRewind=256
}
internal static class NativeWalkBoundary
{
    private static bool Valid(in WalkBoundary s)=>FiniteWallFace.Finite(s.Actual)&&
        FiniteWallFace.Finite(s.Desired)&&s.Count>=0&&s.Correction>=0;
    private static bool PathChanged(in WalkBoundary a,in WalkBoundary b)=>
        a.Count!=b.Count||a.Path!=b.Path||a.Cursor!=b.Cursor;
    internal static WalkBoundaryEvidence Compare(in WalkBoundary before,in WalkBoundary prepared,
        in WalkBoundary native,in WalkBoundary final)
    {
        if(!Valid(before)||!Valid(prepared)||!Valid(native)||!Valid(final))return WalkBoundaryEvidence.Invalid;
        var e=prepared.Actual==native.Actual?WalkBoundaryEvidence.NativeNoProgress:WalkBoundaryEvidence.NativeProgress;
        if(PathChanged(prepared,native))e|=WalkBoundaryEvidence.NativePathChanged;
        if(before.Server!=0||prepared.Server!=0||native.Server!=0||final.Server!=0||
            before.Correction!=0||prepared.Correction!=0||native.Correction!=0||final.Correction!=0||
            before.Driving!=prepared.Driving||prepared.Driving!=native.Driving||native.Driving!=final.Driving)
            e|=WalkBoundaryEvidence.OwnershipChanged;
        if(before!=prepared)e|=WalkBoundaryEvidence.PreparationChanged;
        if(PathChanged(native,final))e|=WalkBoundaryEvidence.LegacyPathChanged;
        if(native.Actual!=final.Actual)e|=WalkBoundaryEvidence.LegacyRootChanged;
        if(prepared.Actual!=native.Actual&&final.Actual==before.Actual)
            e|=WalkBoundaryEvidence.LegacyRewind;
        return e;
    }
}
#endif
