#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal enum ContactSlideKind { Unknown,InitialContact,Requested,Prefix,Tangent,NoCandidate }
internal readonly record struct ContactSlideResult(ContactSlideKind Kind,Vector3 End,
    CompoundContact RequestedContacts,int Tests,int Work,GeometryGap Gaps)
{
    internal ActorRuntimeBlocker Blockers=>ActorRuntimeEligibility.HardBlockers;
}

// Reference selection for a stationary sampled compound translated on a
// straight horizontal segment. The reverse chord starts at the candidate
// endpoint and ends at the sampled root; its occupied volume is identical.
// No animation, terrain, native input mapping, or live permit is inferred.
internal static class ContactSlideReference
{
    private const GeometryGap Permanent=GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material;
    private const int PrefixSteps=8;
    private static double Distance2(Vector3 a,Vector3 b)
    {
        double x=(double)a.X-b.X,y=(double)a.Y-b.Y,z=(double)a.Z-b.Z;
        return x*x+y*y+z*z;
    }

    internal static ContactSlideResult Review(CameraSpatialStore store,GeometryRevision revision,
        uint actor,ActorCompoundSample sample,CameraEnvelope camera,Vector3 target,
        Span<SpatialTriangle> scratch,int budget)
    {
        Vector3 root=sample.Root,best=root;
        var gaps=sample.Gaps|Permanent;int work=0,tests=0;
        CompoundContact contacts=0;
        var kind=ContactSlideKind.NoCandidate;
        double length=Distance2(target,root),score=length;
        ContactSlideResult Result(ContactSlideKind k)=>new(k,
            k==ContactSlideKind.Unknown||k==ContactSlideKind.InitialContact?root:best,
            contacts,tests,work,gaps);
        if(revision==default||revision!=store.Revision||actor!=sample.Actor||
            !FiniteWallFace.Finite(target)||target.Z!=root.Z||length<=0||!double.IsFinite(length)||
            budget<=0)return Result(ContactSlideKind.Unknown);
        CompoundReviewKind Test(Vector3 end,Span<SpatialTriangle> output,List<MotionTriangle>? faces=null)
        {
            if(work>=budget){gaps|=GeometryGap.Budget;return CompoundReviewKind.Unknown;}
            tests++;
            var r=CompoundSweepReference.Review(store,revision,actor,sample,camera,new(end,root),
                output,budget-work,faces);
            work+=r.Work;gaps|=r.Gaps;
            if(end==target&&faces!=null)contacts=r.Contacts;
            return r.Kind;
        }
        bool Better(Vector3 end,ContactSlideKind choice)
        {
            double d=Distance2(end,target);
            // Do not lengthen or reverse the requested displacement, and
            // do not choose a candidate worse than holding the sampled root.
            if(end==root||end.Z!=root.Z||Distance2(end,root)>length||
                !double.IsFinite(d)||d>=score)return false;
            double dx=(double)end.X-root.X,dy=(double)end.Y-root.Y;
            if(dx*((double)target.X-root.X)+dy*((double)target.Y-root.Y)<=0)return false;
            best=end;score=d;kind=choice;return true;
        }
        var start=Test(root,scratch);
        if(start==CompoundReviewKind.PotentialContact)return Result(ContactSlideKind.InitialContact);
        if(start!=CompoundReviewKind.NoCandidateContact)return Result(ContactSlideKind.Unknown);
        var faces=new List<MotionTriangle>(8);
        var full=Test(target,scratch,faces);
        if(full==CompoundReviewKind.NoCandidateContact){best=target;return Result(ContactSlideKind.Requested);}
        if(full!=CompoundReviewKind.PotentialContact)return Result(ContactSlideKind.Unknown);
        // Candidate tangents use only actually contacted, exactly vertical
        // faces. No winding-derived safe side, slope projection or infinite
        // plane barrier. Recheck each rounded endpoint against ALL shapes
        // and triangles in its own continuous sweep on the same revision.
        foreach(var f in faces)
        {
            if(work>=budget){gaps|=GeometryGap.Budget;return Result(ContactSlideKind.Unknown);}
            work++;
            double ax=(double)f.B.X-f.A.X,ay=(double)f.B.Y-f.A.Y,az=(double)f.B.Z-f.A.Z;
            double bx=(double)f.C.X-f.A.X,by=(double)f.C.Y-f.A.Y,bz=(double)f.C.Z-f.A.Z;
            double nx=ay*bz-az*by,ny=az*bx-ax*bz,nz=ax*by-ay*bx;
            double nn=nx*nx+ny*ny;
            if(nz!=0||nn<=0||!double.IsFinite(nn))continue;
            double dx=(double)target.X-root.X,dy=(double)target.Y-root.Y;
            double k=(dx*ny-dy*nx)/nn;
            Vector3 end=new((float)(root.X+k*ny),(float)(root.Y-k*nx),root.Z);
            if(end==root||Distance2(end,root)>length||Distance2(end,target)>=score)continue;
            var test=Test(end,scratch);
            if(test==CompoundReviewKind.NoCandidateContact)Better(end,ContactSlideKind.Tangent);
            else if(test!=CompoundReviewKind.PotentialContact)return Result(ContactSlideKind.Unknown);
        }
        // Bounded binary search for a verified straight prefix. This is
        // not a contact-time or maximum-clearance certificate; no prefix
        // is accepted without its own sweep, even under float rounding.
        double lo=0,hi=1;
        for(int i=0;i<PrefixSteps;i++)
        {
            double t=(lo+hi)*.5;
            Vector3 end=new((float)(root.X+((double)target.X-root.X)*t),
                (float)(root.Y+((double)target.Y-root.Y)*t),root.Z);
            if(end==root||end==target)break;
            var test=Test(end,scratch);
            if(test==CompoundReviewKind.NoCandidateContact){lo=t;Better(end,ContactSlideKind.Prefix);}
            else if(test==CompoundReviewKind.PotentialContact)hi=t;
            else return Result(ContactSlideKind.Unknown);
        }
        return Result(kind);
    }
}
#endif
