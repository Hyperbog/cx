#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// A caller-declared frozen sample, not proof of native pose synchronization.
internal readonly record struct FrozenActor(GeometryRevision Revision,ActorCompoundSample Sample,Vector2 Facing);

internal static class FrozenSceneReview
{
    private const GeometryGap Permanent=GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material;

    // Translate every sampled box independently to each hypothetical host
    // endpoint. The client-to-host discrepancy is never a movement segment.
    internal static FiniteIntervalResult Body(CameraSpatialStore store,DeclaredFiniteScope scope,
        FrozenActor pose,Vector2 facing,NativeRootChord host,Span<SpatialTriangle> scratch,int budget)
    {
        var sample=pose.Sample;
        int work=0;
        var gaps=Permanent;
        FiniteIntervalResult Unknown(GeometryGap reason)=>new(FiniteIntervalKind.Unknown,0,0,0,gaps|reason,0,work);
        if(sample==null)return Unknown(GeometryGap.DrawBounds);
        gaps|=sample.Gaps;
        if(!scope.Valid||scope.World!=store.Revision||scope.World!=pose.Revision||scope.Actor!=sample.Actor||
            facing!=pose.Facing||!float.IsFinite(facing.LengthSquared())||facing.LengthSquared()<=0||
            !host.Supported||host.Start.Z!=sample.Root.Z||host.End.Z!=sample.Root.Z||
            Vector3.DistanceSquared(sample.Root,host.Start)>16||Vector3.DistanceSquared(host.Start,host.End)>16)
            return Unknown(GeometryGap.Transform);
        if((gaps&~Permanent)!=0||sample.Numeric!=sample.Parts.Length||sample.Direct==0||
            sample.Unclassified!=0||sample.Effects!=0)return Unknown(GeometryGap.DrawBounds);
        if(budget<=sample.Parts.Length)return Unknown(GeometryGap.Budget);
        var parts=new DeclaredFinitePart[sample.Parts.Length];
        Vector3 lo=new(float.PositiveInfinity),hi=new(float.NegativeInfinity);
        for(int i=0;i<parts.Length;i++)
        {
            work++;
            var p=sample.Parts[i];
            var start=DeclaredDirectionalSlideReference.Shift(p.Bounds,sample.Root,host.Start);
            var end=DeclaredDirectionalSlideReference.Shift(p.Bounds,sample.Root,host.End);
            if(!start.Supported||!end.Supported)return Unknown(GeometryGap.Transform);
            lo=Vector3.Min(lo,Vector3.Min(start.Lo,end.Lo));
            hi=Vector3.Max(hi,Vector3.Max(start.Hi,end.Hi));
            var role=p.Kind==ActorAttachmentKind.DirectBody?FinitePartRole.Body:FinitePartRole.Equipment;
            parts[i]=new(scope,(uint)i+1,p.Owner,role,start,end,0);
        }
        // Roundoff allowance applies only to candidate retrieval.
        var pad=new Vector3(.02f);
        var q=store.Query(scope.World,lo-pad,hi+pad,scratch,budget-work);
        work+=q.Work;gaps|=q.Gaps;
        if(q.Kind==SpatialQueryKind.Budget||q.Count>CameraGeometrySnapshot.MaxTriangles||q.Count>budget-work)
            return Unknown(GeometryGap.Budget);
        if(q.Kind!=SpatialQueryKind.Candidates||q.Count==0||(gaps&~Permanent)!=0)
            return Unknown(GeometryGap.SceneInventory);
        var faces=new DeclaredFiniteFace[q.Count];
        for(int i=0;i<faces.Length;i++)
        {
            work++;
            var f=scratch[i];var t=f.Triangle;
            var role=t.A.Z==t.B.Z&&t.A.Z==t.C.Z&&t.A.Z<=host.Start.Z?
                FiniteFaceRole.SupportCandidate:FiniteFaceRole.BarrierCandidate;
            faces[i]=new(scope,(uint)i+1,f.Object,role,t,t,0);
        }
        var r=DeclaredFiniteIntervalReference.Review(scope,parts,faces,gaps,budget-work);
        return r with { Work=work+r.Work };
    }
}

internal readonly partial struct CameraEnvelope
{
    // All possible selected eyes lie on [anchor,desired]. The convex hull
    // with previous covers every straight arrival. A sphere bounds rotating
    // lens corners in the broadphase only.
    internal EyeConstraintResult ReviewEye(CameraSpatialStore store,GeometryRevision revision,
        Vector3 anchor,CameraEnvelope previous,Span<SpatialTriangle> scratch,int budget)
    {
        int work=0;
        EyeConstraintResult Unknown()=>new(EyeConstraint.Unknown,default,work);
        if(!Valid||!previous.Valid||!FiniteWallFace.Finite(anchor)||revision==default||
            revision!=store.Revision||budget<=0)return Unknown();
        float reach=MathF.Sqrt(MathF.Max(RadiusSquared(),previous.RadiusSquared()));
        if(!float.IsFinite(reach))return Unknown();
        var pad=new Vector3(reach+.02f);
        var lo=Vector3.Min(previous._eye,Vector3.Min(anchor,_eye))-pad;
        var hi=Vector3.Max(previous._eye,Vector3.Max(anchor,_eye))+pad;
        var q=store.Query(revision,lo,hi,scratch,budget);
        work=q.Work;
        const GeometryGap permanent=GeometryGap.SceneInventory|GeometryGap.Material|GeometryGap.Dynamic;
        if(q.Kind!=SpatialQueryKind.Candidates||(q.Gaps&~permanent)!=0||q.Count==0||
            q.Count>CameraGeometrySnapshot.MaxTriangles||q.Count>budget-work)return Unknown();
        var faces=new MotionTriangle[q.Count];
        for(int i=0;i<faces.Length;i++)
        {
            work++;
            faces[i]=scratch[i].Triangle;
            if(!CameraRegionalSweep.Supported(faces[i]))return Unknown();
        }
        var r=ConstrainFrom(anchor,previous,faces,budget-work);
        return r with { Work=work+r.Work };
    }
}
#endif
