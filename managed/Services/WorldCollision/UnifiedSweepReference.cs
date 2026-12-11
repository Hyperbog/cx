#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

[Flags]
internal enum UnifiedSweepContact { None=0,PotentialInitial=1,PotentialImpact=2,Unknown=4 }
internal readonly record struct DeclaredEnvelopeSweep(ActorPoseKey Key,Vector3 Start,Vector3 End,
    double ClipRadius,double SampleRadius,double ContinuousRadius,bool NumericSample,bool DeclaredLinear);
internal readonly record struct UnifiedSweepReview(UnifiedSweepContact Contact,GeometryGap Gaps,
    SpatialQueryKind QueryKind,double FirstImpact,int Candidates,int Work);

// Conditional common-origin sphere over a caller-declared linear root
// path and continuous radius. Neither the clip radius nor one numeric
// sample establishes that premise. Never a movement permit or body vs
// equipment contact attribution. No escape claim from initial overlap.
internal static class UnifiedSweepReference
{
    private const GeometryGap KnownUnresolved=GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material;
    internal static UnifiedSweepReview Unknown(GeometryGap gaps,SpatialQueryKind kind,int work=0)
        =>new(UnifiedSweepContact.Unknown,gaps|KnownUnresolved,kind,double.NaN,0,work);

    internal static UnifiedSweepReview Review(CameraSpatialStore store,GeometryRevision world,
        DeclaredEnvelopeSweep d,ReadOnlySpan<uint> owners,GeometryGap gaps,Span<SpatialTriangle> scratch,int budget)
    {
        gaps|=KnownUnresolved;
        if(world==default||world!=store.Revision)return Unknown(gaps,SpatialQueryKind.Stale);
        if(!d.DeclaredLinear||!d.NumericSample||d.Key.Session!=world.Session||d.Key.Scene!=world.Scene||
            d.Key.Actor==0||d.Key.Rig==0||d.Key.Pose==0||owners.Length==0||owners.Length>17||
            !double.IsFinite(d.ClipRadius)||d.ClipRadius<=0||!double.IsFinite(d.SampleRadius)||
            d.SampleRadius<=0||d.SampleRadius>d.ClipRadius||d.ContinuousRadius<d.ClipRadius||
            (gaps&~KnownUnresolved)!=0||
            !CameraRegionalSweep.Bounds(d.Start,d.End,d.ContinuousRadius,out var lo,out var hi)||budget<=0)
            return Unknown(gaps,SpatialQueryKind.Invalid);
        int work=0;
        bool actor=false;
        for(int i=0;i<owners.Length;i++)
        {
            if(work>=budget)return Unknown(gaps|GeometryGap.Budget,SpatialQueryKind.Budget,work);
            work++;
            if(owners[i]==0)return Unknown(gaps,SpatialQueryKind.Invalid,work);
            actor|=owners[i]==d.Key.Actor;
            for(int j=0;j<i;j++)
            {
                if(work>=budget)return Unknown(gaps|GeometryGap.Budget,SpatialQueryKind.Budget,work);
                work++;
                if(owners[i]==owners[j])return Unknown(gaps,SpatialQueryKind.Invalid,work);
            }
        }
        if(!actor)return Unknown(gaps,SpatialQueryKind.Invalid,work);
        if(work>=budget)return Unknown(gaps|GeometryGap.Budget,SpatialQueryKind.Budget,work);
        var q=store.Query(world,lo,hi,scratch,budget-work);
        work+=q.Work;gaps|=q.Gaps;
        if(q.Kind!=SpatialQueryKind.Candidates)return Unknown(gaps,q.Kind,work);
        if((gaps&~KnownUnresolved)!=0)return Unknown(gaps,SpatialQueryKind.Invalid,work);
        UnifiedSweepContact contact=0;double first=double.PositiveInfinity;
        foreach(ref readonly var candidate in scratch[..q.Count])
        {
            // Charge every ownership probe and narrowphase call to the
            // same aggregate work cap; partial answers are never exposed.
            if((long)work+owners.Length+1>budget)return Unknown(gaps|GeometryGap.Budget,SpatialQueryKind.Budget,work);
            foreach(uint owner in owners)
            {
                work++;
                if(candidate.Object==owner)return Unknown(gaps|GeometryGap.SceneInventory,SpatialQueryKind.Invalid,work);
            }
            work++;
            var hit=CameraSphere.Sweep(d.Start,d.End,d.ContinuousRadius,candidate.Triangle,out double at);
            if(hit==EnvelopeContact.Invalid)return Unknown(gaps|GeometryGap.Malformed,SpatialQueryKind.Invalid,work);
            if(hit==EnvelopeContact.InitialContact)contact|=UnifiedSweepContact.PotentialInitial;
            if(hit==EnvelopeContact.Impact){contact|=UnifiedSweepContact.PotentialImpact;first=Math.Min(first,at);}
        }
        return new(contact,gaps,q.Kind,first,q.Count,work);
    }
}
#endif
