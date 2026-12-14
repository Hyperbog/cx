#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// A shared scene-to-solver adapter, not a permit. The source is a frozen
// observed render inventory; candidate roles are not physical semantics.
internal readonly record struct SampledFinitePlan(GeometryRevision Revision,Vector3 Root,Vector3 Target,
    DeclaredSlideResult Slide,DeclaredRecoveryResult? Recovery,int Candidates,int Work)
{
    internal ActorRuntimeBlocker Blockers=>ActorRuntimeEligibility.HardBlockers;
    internal bool NativeAuthority=>false;
    internal static SampledFinitePlan Unknown(GeometryRevision revision,Vector3 root,Vector3 target,
        GeometryGap gaps,int work=0)=>new(revision,root,target,
        new(DeclaredSlideKind.Unknown,root,root,0,0,0,
            gaps|GeometryGap.SceneInventory|GeometryGap.Material|GeometryGap.Dynamic,0,work),null,0,work);
}

internal static class SampledFiniteMovement
{
    private const GeometryGap Permanent=GeometryGap.SceneInventory|GeometryGap.Material|GeometryGap.Dynamic;
    private static bool Near(Vector3 a,Vector3 b)=>FiniteWallFace.Finite(a)&&FiniteWallFace.Finite(b)&&
        a.Z==b.Z&&Vector3.DistanceSquared(a,b)<=16f;
    private static float Lower(double x){float f=(float)x;return f>x?MathF.BitDecrement(f):f;}
    private static float Upper(double x){float f=(float)x;return f<x?MathF.BitIncrement(f):f;}

    private static bool ViewBox(in CameraEnvelope camera,out SampleBodyBox box)
    {
        box=default;Vector3 lo=default,hi=default;
        for(int j=0;j<3;j++)
        {
            if(!camera.TryAxisSupport(j,out double a,out double b))return false;
            lo[j]=Lower(a);hi[j]=Upper(b);
        }
        box=new(lo,hi,true);return box.Supported;
    }

    // Any accepted prefix/tangent has total length <= the original wish.
    // Cover the entire possible region, not just the requested straight
    // chord. Include any explicitly supplied hypothetical clear witness.
    internal static bool Bounds(ActorCompoundSample sample,in CameraEnvelope camera,Vector3 target,
        Vector3? witness,out Vector3 lo,out Vector3 hi)
    {
        lo=hi=default;Vector3 root=sample.Root;
        if(!Near(root,target)||(witness is Vector3 w&&!Near(root,w))||
            sample.Numeric!=sample.Parts.Length||sample.Direct==0||sample.Unclassified!=0||
            sample.Effects!=0||sample.Parts.Length>=ActorClearanceReference.MaxParts||
            (sample.Gaps&~Permanent)!=0||!ViewBox(camera,out var view))return false;
        lo=view.Lo;hi=view.Hi;
        foreach(ref readonly var p in sample.Parts)
        {
            if(!p.Bounds.Supported)return false;
            lo=Vector3.Min(lo,p.Bounds.Lo);hi=Vector3.Max(hi,p.Bounds.Hi);
        }
        double dx=(double)target.X-root.X,dy=(double)target.Y-root.Y;
        double length=Math.Sqrt(dx*dx+dy*dy);
        for(int j=0;j<3;j++)
        {
            double extent=j<2?length:0;
            if(witness is Vector3 at)extent=Math.Max(extent,Math.Abs((double)at[j]-root[j]));
            // Broadphase allowance for outward box translation, floating
            // point roundoff and narrowphase slack within the supported domain.
            lo[j]=Lower((double)lo[j]-extent-.02);
            hi[j]=Upper((double)hi[j]+extent+.02);
            if(!float.IsFinite(lo[j])||!float.IsFinite(hi[j])||
                lo[j]<-CameraRegionalSweep.CoordinateLimit||hi[j]>CameraRegionalSweep.CoordinateLimit)return false;
        }
        return true;
    }

    internal static SampledFinitePlan Review(CameraSpatialStore store,GeometryRevision revision,
        ActorCompoundSample sample,in CameraEnvelope camera,Vector3 target,Vector3? witness,
        Span<SpatialTriangle> scratch,int budget)
    {
        Vector3 root=sample.Root;int work=0;
        GeometryGap gaps=sample.Gaps|Permanent;
        SampledFinitePlan Unknown(GeometryGap g)=>SampledFinitePlan.Unknown(revision,root,target,gaps|g,work);
        if(revision==default||revision!=store.Revision||budget<=0||
            !Bounds(sample,camera,target,witness,out var lo,out var hi)||!ViewBox(camera,out var view))
            return Unknown(GeometryGap.Transform);
        var q=store.Query(revision,lo,hi,scratch,budget);
        work=q.Work;gaps|=q.Gaps;
        if(q.Kind!=SpatialQueryKind.Candidates||(gaps&~Permanent)!=0)
            return Unknown(q.Kind==SpatialQueryKind.Budget?GeometryGap.Budget:GeometryGap.SceneInventory);
        // No required candidate is dropped to fit the budget. Empty observed
        // inventory is not a native clearance certificate.
        int count=sample.Parts.Length+1;
        if(q.Count==0)return Unknown(GeometryGap.SceneInventory);
        if(q.Count>CameraGeometrySnapshot.MaxTriangles||
            (long)count+q.Count+(long)count*q.Count*64>budget-work)
            return Unknown(GeometryGap.Budget);
        var scope=new DeclaredFiniteScope(revision,sample.Actor,0,1); // mathematical interval only
        var parts=new DeclaredFinitePart[count];
        for(int i=0;i<count-1;i++)
        {
            var p=sample.Parts[i];
            // Composed pieces/attachments remain a separate reporting role.
            // No claim that an equipment candidate can safely be ignored.
            var role=p.Kind==ActorAttachmentKind.DirectBody?FinitePartRole.Body:FinitePartRole.Equipment;
            parts[i]=new(scope,(uint)i+1,p.Owner,role,p.Bounds,p.Bounds,0);
        }
        parts[^1]=new(scope,(uint)count,sample.Actor,FinitePartRole.View,view,view,0);
        var faces=new DeclaredFiniteFace[q.Count];
        for(int i=0;i<faces.Length;i++)
        {
            var item=scratch[i];var t=item.Triangle;
            // Horizontal surfaces at/below root are support CANDIDATES;
            // even this role is provisional on the sampled render inventory.
            var role=t.A.Z==t.B.Z&&t.A.Z==t.C.Z&&t.A.Z<=root.Z?
                FiniteFaceRole.SupportCandidate:FiniteFaceRole.BarrierCandidate;
            faces[i]=new(scope,(uint)i+1,item.Object,role,t,t,0);
        }
        work+=count+faces.Length;
        var slide=DeclaredDirectionalSlideReference.Review(scope,root,target,parts,faces,gaps,budget-work);
        work+=slide.Work;
        DeclaredRecoveryResult? recovery=null;
        if(slide.Kind==DeclaredSlideKind.InitialContact&&witness is Vector3 clear)
        {
            recovery=DeclaredOverlapRecoveryReference.Review(scope,root,target,new DeclaredClearWitness(scope,clear),
                parts,faces,gaps,budget-work);
            work+=recovery.Value.Work;
        }
        return new(revision,root,target,slide,recovery,q.Count,work);
    }
}
#endif
