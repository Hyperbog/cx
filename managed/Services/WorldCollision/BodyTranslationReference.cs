#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Fixed-sphere mathematical response, not a native movement decision.
// A sphere is an enclosing sample, not proof that the rendered mesh touched.
// Geometry/authority gaps remain in the parent ChordReview.
internal enum BodyTranslationDisposition
{
    Unknown,NoSampleContact,ParallelInitialContact,ImprovingInitialContact,
    UnresolvedInitialContact,PotentialNewImpact
}
internal readonly record struct BodyTranslationResult(BodyTranslationDisposition Disposition,
    int InitialContacts,int ReliefContacts,int NewContacts);
internal enum InitialContactRelief { Unresolved,Parallel,Improving }

internal static class BodyTranslationReference
{
    // A restricted certificate for distance to a finite triangle: only a
    // vertical coordinate plane, horizontal translation, constant radius.
    // Pure normal retreat works even outside the triangle projection. For
    // a combined/tangent move require strict initial interior projection;
    // distance to a convex triangle is convex along a line. Its initial
    // value equals distance to the plane, a nondecreasing lower bound.
    // Consequently distance cannot decrease anywhere on the segment.
    // No side is inferred if the center is exactly on the plane.
    internal static InitialContactRelief Relief(Vector3 start,Vector3 end,double radius,
        in MotionTriangle t)
    {
        if(start==end||start.Z!=end.Z||
            !CameraRegionalSweep.Bounds(start,end,radius,out _,out _)||
            !CameraRegionalSweep.Supported(t))return InitialContactRelief.Unresolved;
        for(int axis=0;axis<2;axis++)
        {
            float plane=t.A[axis];
            if(t.B[axis]!=plane||t.C[axis]!=plane)continue;
            float a=start[axis],b=end[axis];
            // Compare stored coordinates directly, without rounded signed
            // differences. Crossing the plane or approaching it is refused.
            if(a==plane||(a>plane?b<a:b>a))continue;
            bool parallel=a==b;
            bool normalOnly=start[1-axis]==end[1-axis];
            if(!normalOnly&&!ActorEscapeProjection.Interior(start,t,1-axis,2))continue;
            if(parallel)return InitialContactRelief.Parallel;
            return InitialContactRelief.Improving;
        }
        return InitialContactRelief.Unresolved;
    }
}

// Accumulate across ALL body-part/triangle pairs of the enclosing fixed
// sample. One opposing contact defeats retreat; a new impact dominates.
// Attachment and graft observations never set the body result. Incomplete
// queries discard this accumulator; Unknown is the default result.
internal struct BodyTranslationAccumulator
{
    private int _initial,_relief,_new;
    private bool _improving,_unknown;
    internal void Observe(EnvelopeContact hit,Vector3 a,Vector3 b,double r,in MotionTriangle t)
    {
        switch(hit)
        {
            case EnvelopeContact.Clear:break;
            case EnvelopeContact.Impact:_new++;break;
            case EnvelopeContact.InitialContact:
                _initial++;
                var relief=BodyTranslationReference.Relief(a,b,r,t);
                if(relief!=InitialContactRelief.Unresolved)_relief++;
                if(relief==InitialContactRelief.Improving)_improving=true;
                break;
            default:_unknown=true;break;
        }
    }
    internal BodyTranslationResult Result=>new(_unknown?BodyTranslationDisposition.Unknown:
        _new>0?BodyTranslationDisposition.PotentialNewImpact:
        _initial!=_relief?BodyTranslationDisposition.UnresolvedInitialContact:
        _improving?BodyTranslationDisposition.ImprovingInitialContact:
        _initial>0?BodyTranslationDisposition.ParallelInitialContact:
        BodyTranslationDisposition.NoSampleContact,_initial,_relief,_new);
}
#endif
