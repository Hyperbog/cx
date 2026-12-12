#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;

namespace CX.Services.WorldCollision;

[Flags]
internal enum CompoundContact { None=0,Camera=1,Direct=2,Composed=4,Independent=8,Effect=16,Unclassified=32 }
internal enum CompoundReviewKind { Unknown,Incomplete,NoCandidateContact,PotentialContact }
internal readonly record struct CompoundSweepResult(CompoundReviewKind Kind,CompoundContact Contacts,
    bool CameraEndOverlap,int BoxTests,int Missing,int Work,GeometryGap Gaps)
{
    internal static CompoundSweepResult Unknown(GeometryGap gaps=0,int work=0)=>
        new(CompoundReviewKind.Unknown,0,false,0,0,work,gaps|GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material);
}

// ONE sampled world, final-pose geometry translated along a supplied root
// chord. The camera keeps its observed shape and offset. No inferred pose
// interpolation, native trajectory, rotation or physical surface authority.
internal static class CompoundSweepReference
{
    private const GeometryGap Permanent=GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material;
    private const float QueryMargin=.01f; // broadphase only, not gameplay clearance
    internal static bool Bounds(uint actor,ActorCompoundSample sample,in CameraEnvelope camera,
        NativeRootChord chord,out Vector3 lo,out Vector3 hi)
    {
        lo=hi=default;
        if(actor==0||sample.Actor!=actor||!chord.Supported||sample.Root!=chord.End||
            !CameraRegionalSweep.Bounds(chord.Start,chord.End,1,out _,out _))return false;
        Vector3 back=chord.Start-chord.End;
        if(!camera.TrySweptBounds(back,out lo,out hi))return false;
        foreach(var p in sample.Parts)
        {
            if(!p.Bounds.Supported)continue;
            lo=Vector3.Min(lo,p.Bounds.Lo+Vector3.Min(back,Vector3.Zero));
            hi=Vector3.Max(hi,p.Bounds.Hi+Vector3.Max(back,Vector3.Zero));
        }
        // Float addition and subtraction in the restricted coordinate
        // domain: margin covers several ulps. Refuse out-of-domain boxes.
        lo-=new Vector3(QueryMargin);hi+=new Vector3(QueryMargin);
        for(int i=0;i<3;i++)
            if(!float.IsFinite(lo[i])||!float.IsFinite(hi[i])||
                lo[i]<-CameraRegionalSweep.CoordinateLimit||hi[i]>CameraRegionalSweep.CoordinateLimit||
                lo[i]>hi[i])return false;
        return true;
    }
    private static CompoundContact Role(ActorCompoundPart p,uint actor)=>
        p.Owner==actor&&p.Kind==ActorAttachmentKind.DirectBody?CompoundContact.Direct:
        p.Owner==actor?CompoundContact.Unclassified:p.Kind switch
        {
            ActorAttachmentKind.ComposedPiece=>CompoundContact.Composed,
            ActorAttachmentKind.IndependentAttachment=>CompoundContact.Independent,
            ActorAttachmentKind.EffectAttachment=>CompoundContact.Effect,
            _=>CompoundContact.Unclassified
        };

    internal static CompoundSweepResult Review(CameraSpatialStore store,GeometryRevision revision,
        uint actor,ActorCompoundSample sample,in CameraEnvelope camera,NativeRootChord chord,
        Span<SpatialTriangle> scratch,int budget,List<MotionTriangle>? contactFaces=null)
    {
        contactFaces?.Clear();
        var gaps=sample.Gaps|Permanent;
        if(revision==default||revision!=store.Revision||budget<=0||
            !Bounds(actor,sample,camera,chord,out var lo,out var hi))
            return CompoundSweepResult.Unknown(gaps);
        var q=store.Query(revision,lo,hi,scratch,budget);
        gaps|=q.Gaps;int work=q.Work;
        if(q.Kind!=SpatialQueryKind.Candidates||
            (q.Gaps&~Permanent)!=0)return CompoundSweepResult.Unknown(gaps,work);
        var owners=new HashSet<uint>{actor};
        foreach(var p in sample.Parts)
        {
            if(work>=budget)return CompoundSweepResult.Unknown(gaps|GeometryGap.Budget,work);
            work++;owners.Add(p.Owner);
        }
        Vector3 back=chord.Start-chord.End;
        CompoundContact contacts=0;bool cameraEnd=false;int boxes=0,missing=0;
        foreach(var p in sample.Parts)if(!p.Bounds.Supported)missing++;
        foreach(ref readonly var item in scratch[..q.Count])
        {
            // Camera SAT: 30 axes per query, two queries. Charge a
            // conservative fixed cost, in addition to spatial traversal.
            if(budget-work<64)return CompoundSweepResult.Unknown(gaps|GeometryGap.Budget,work);
            work+=64;
            if(owners.Contains(item.Object))return CompoundSweepResult.Unknown(gaps|GeometryGap.SceneInventory,work);
            var t=item.Triangle;
            if(!CameraRegionalSweep.Supported(t))return CompoundSweepResult.Unknown(gaps|GeometryGap.Malformed,work);
            var end=camera.SweepTriangle(t.A,t.B,t.C,Vector3.Zero,out _);
            var path=camera.SweepTriangle(t.A,t.B,t.C,back,out _);
            if(end==EnvelopeContact.Invalid||path==EnvelopeContact.Invalid)
                return CompoundSweepResult.Unknown(gaps|GeometryGap.Malformed,work);
            cameraEnd|=end!=EnvelopeContact.Clear;
            bool faceContact=end!=EnvelopeContact.Clear||path!=EnvelopeContact.Clear;
            if(faceContact)contacts|=CompoundContact.Camera;
            foreach(var p in sample.Parts)
            {
                if(work>=budget)return CompoundSweepResult.Unknown(gaps|GeometryGap.Budget,work);
                work++;
                if(!p.Bounds.Supported)continue;
                if(budget-work<BodyBoxSweep.AxisWork)return CompoundSweepResult.Unknown(gaps|GeometryGap.Budget,work);
                work+=BodyBoxSweep.AxisWork;boxes++;
                var hit=BodyBoxSweep.Classify(chord,p.Bounds,t);
                if(hit==EnvelopeContact.Invalid)return CompoundSweepResult.Unknown(gaps|GeometryGap.Malformed,work);
                if(hit!=EnvelopeContact.Clear){contacts|=Role(p,actor);faceContact=true;}
            }
            if(faceContact&&contactFaces!=null)
            {
                if(work>=budget||contactFaces.Count>=32)
                    return CompoundSweepResult.Unknown(gaps|GeometryGap.Budget,work);
                work++;contactFaces.Add(t);
            }
        }
        // Partial geometry may report candidate hits but never a clean
        // result. Even a complete sampled inventory retains hard gaps.
        var kind=missing!=0||sample.Unclassified!=0||(gaps&~Permanent)!=0?
            CompoundReviewKind.Incomplete:contacts!=0?
            CompoundReviewKind.PotentialContact:CompoundReviewKind.NoCandidateContact;
        return new(kind,contacts,cameraEnd,boxes,missing,work,gaps);
    }
}
#endif
