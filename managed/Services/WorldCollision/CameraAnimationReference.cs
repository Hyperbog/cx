#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Declared bounds over EVERY permitted pose and presentation state,
// not measurements or a claim that the current clip will remain active.
// ModelOrigin includes actor-to-model offset; Head includes model scale.
// Presentation includes prior smoothing carry and all eye offsets.
internal readonly record struct DeclaredEyeReach(double ModelOrigin,double Head,double Fallback,
    double Presentation,bool JumpAdjusted,double JumpHeight);
internal readonly record struct DeclaredCameraAnimation(ActorPoseKey Key,MotionCubic Root,
    DeclaredEyeReach Reach,CameraProjectionSample Start,CameraProjectionSample Finish,
    double Residual,double Skin);
internal readonly record struct CameraAnimationResult(UnifiedSweepContact Contact,
    double EyeRadius,double SweptRadius,int Work,GeometryGap Gaps)
{
    internal CameraRuntimeBlocker Blockers=>CameraRuntimeBlocker.NativeUnattested|CameraRuntimeBlocker.Incomplete;
}
internal static class CameraAnimationReference
{
    private const GeometryGap Permanent=GeometryGap.SceneInventory|GeometryGap.Material|GeometryGap.Dynamic;
    private const double Limit=4096,Cushion=.002;
    private static bool Magnitude(double v)=>double.IsFinite(v)&&v>=0&&v<=Limit;
    private static double Up(double v)=>Math.BitIncrement(v);
    private static double Distance(Vector3 a,Vector3 b)
    {
        double x=(double)a.X-b.X,y=(double)a.Y-b.Y,z=(double)a.Z-b.Z;
        return Up(Math.Sqrt(Up(Up(Up(x*x)+Up(y*y))+Up(z*z))));
    }
    // Preserve fallback, arbitrary declared head rotations and aim.
    // Jump adjustment replaces Z, not XY. The bound intentionally
    // overestimates the combined reach; it is not a required standoff.
    internal static bool EyeRadius(DeclaredEyeReach d,out double radius)
    {
        radius=0;
        if(!Magnitude(d.ModelOrigin)||!Magnitude(d.Head)||!Magnitude(d.Fallback)||
            !Magnitude(d.Presentation)||!Magnitude(d.JumpHeight)||
            (!d.JumpAdjusted&&d.JumpHeight!=0))return false;
        double r=Up(Math.Max(Up(d.ModelOrigin+d.Head),d.Fallback)+d.Presentation);
        radius=d.JumpAdjusted?Up(Math.Sqrt(Up(Up(r*r)+Up(d.JumpHeight*d.JumpHeight)))):r;
        return Magnitude(radius);
    }
    internal static CameraAnimationResult Unknown(GeometryGap gaps=0,int work=0)=>
        new(UnifiedSweepContact.Unknown,double.NaN,double.NaN,work,gaps|Permanent);
    // Shared declared reserve for stationary or moving sampled worlds.
    internal static bool TryReserve(GeometryRevision rev,DeclaredCameraAnimation d,
        out double eye,out double radius,out GeometryGap gaps)
    {
        eye=radius=double.NaN;gaps=0;
        if(rev==default||d.Key.Session!=rev.Session||d.Key.Scene!=rev.Scene||
            d.Key.Actor==0||d.Key.Rig==0||d.Key.Pose==0||
            !EyeRadius(d.Reach,out eye)||!Magnitude(d.Residual)||!Magnitude(d.Skin)||
            d.Skin>1||!ActorMotionReference.ChordReserve(d.Root,out double curve)||
            !CameraEnvelope.TryProjected(d.Start.Eye,d.Start.View,d.Start.Projection,out var a)||
            !CameraEnvelope.TryProjected(d.Finish.Eye,d.Finish.View,d.Finish.Projection,out var b)||
            !a.TryRotationReserve(0,out double ar)||!b.TryRotationReserve(0,out double br)||
            !CameraProjectionTransition.TryScaledReserve(d.Start,d.Finish,0,out double lens))
            return false;
        // Samples can falsify a declaration; agreement does not prove it.
        if(Distance(d.Start.Eye,d.Root.A)>eye+Cushion||Distance(d.Finish.Eye,d.Root.D)>eye+Cushion)
        {gaps=GeometryGap.Transform;return false;}
        double view=Up(Up(Up(eye+Cushion)+Math.Max(lens,Math.Max(ar,br)))+d.Skin);
        radius=Up(Up(view+curve)+d.Residual);
        return Magnitude(radius);
    }
    internal static CameraAnimationResult Review(CameraSpatialStore store,GeometryRevision rev,
        DeclaredCameraAnimation d,Span<SpatialTriangle> scratch,int budget)
    {
        if(rev==default||rev!=store.Revision||budget<=0)return Unknown();
        if(!TryReserve(rev,d,out double eye,out double radius,out var reserveGaps))return Unknown(reserveGaps);
        if(!CameraRegionalSweep.Bounds(d.Root.A,d.Root.D,radius,out var lo,out var hi))
            return Unknown();
        for(int i=0;i<3;i++)if(lo[i]<-Limit||hi[i]>Limit)return Unknown();
        var q=store.Query(rev,lo,hi,scratch,budget);
        int work=q.Work;var gaps=q.Gaps|Permanent;
        if(q.Kind!=SpatialQueryKind.Candidates||(gaps&~Permanent)!=0)return Unknown(gaps,work);
        UnifiedSweepContact contact=0;
        foreach(ref readonly var item in scratch[..q.Count])
        {
            if(budget-work<64)return Unknown(gaps|GeometryGap.Budget,work);
            work+=64;
            if(item.Object==d.Key.Actor||!CameraRegionalSweep.Supported(item.Triangle))
                return Unknown(gaps|GeometryGap.SceneInventory,work);
            var hit=CameraSphere.Classify(d.Root.A,d.Root.D,radius,item.Triangle);
            if(hit==EnvelopeContact.Invalid)return Unknown(gaps|GeometryGap.Malformed,work);
            if(hit==EnvelopeContact.InitialContact)contact|=UnifiedSweepContact.PotentialInitial;
            if(hit==EnvelopeContact.Impact)contact|=UnifiedSweepContact.PotentialImpact;
        }
        return new(contact,eye,radius,work,gaps);
    }
}
#endif
