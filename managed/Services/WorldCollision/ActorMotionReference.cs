#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Explicit mathematical input, not an inferred native animation segment.
// Translation/scale controls are actual Bezier control values (not tangents).
internal readonly record struct MotionCubic(Vector3 A,Vector3 B,Vector3 C,Vector3 D);
internal readonly record struct MotionLink(MotionCubic Translation,Vector4 Scale);
internal readonly record struct ActorMotionBound(uint Object,uint Part,MotionCubic Anchor,double RelativeRadius);
[Flags]
internal enum ActorMotionContact { None=0, PotentialBody=1, PotentialAttachment=2, Unknown=4 }
internal readonly record struct ActorMotionReview(ActorMotionContact Contact,GeometryGap Gaps,int Work);

// The interval encloses all declared curves, including arbitrary unit
// rotations at each link. It does NOT infer those curves from two samples.
// All intermediate calculations stay inside a restricted numeric domain.
internal static class ActorMotionReference
{
    private const double Limit=CameraRegionalSweep.CoordinateLimit;
    private static double Up(double x)=>Math.BitIncrement(x);
    private static bool Scalar(double x)=>double.IsFinite(x)&&Math.Abs(x)<=Limit;
    private static bool Point(Vector3 p)=>Scalar(p.X)&&Scalar(p.Y)&&Scalar(p.Z);
    private static bool Curve(MotionCubic c)=>Point(c.A)&&Point(c.B)&&Point(c.C)&&Point(c.D);
    private static double Norm(Vector3 p)=>Up(Up(Math.Abs((double)p.X)+Math.Abs((double)p.Y))+Math.Abs((double)p.Z));
    private static double Distance(Vector3 a,Vector3 b)=>
        Up(Up(Up(Math.Abs((double)a.X-b.X))+Up(Math.Abs((double)a.Y-b.Y)))+Up(Math.Abs((double)a.Z-b.Z)));

    // For a cubic Bezier anchor, subtract the linear chord represented as
    // a cubic. The two nonzero inner difference controls are
    // (3B-2A-D)/3 and (3C-A-2D)/3. Their total Bernstein weight <= 3/4.
    // Use L1 and outward rounding of each interval operation.
    internal static bool ChordReserve(MotionCubic c,out double reserve)
    {
        reserve=0;
        if(!Curve(c))return false;
        double Component(double a,double b,double d,double wa,double wd)
        {
            double low=Math.BitDecrement(Math.BitDecrement(3*b-wa*a)-wd*d);
            double high=Up(Up(3*b-wa*a)-wd*d);
            return Math.Max(Math.Abs(low),Math.Abs(high));
        }
        double Control(Vector3 b,double wa,double wd)=>Up(Up(
            Component(c.A.X,b.X,c.D.X,wa,wd)+Component(c.A.Y,b.Y,c.D.Y,wa,wd))+
            Component(c.A.Z,b.Z,c.D.Z,wa,wd));
        reserve=Up(Math.Max(Control(c.B,2,1),Control(c.C,1,2))*.25);
        return Scalar(reserve);
    }

    // Leaf-to-anchor chain. Each link applies uniform scale, a unit
    // rotation, and translation. Convex hull bounds the cubic scale and
    // translation for every parameter; rotation preserves Euclidean norm.
    // The chosen anchor need not be the creature root.
    internal static bool ChainRadius(double localRadius,ReadOnlySpan<MotionLink> chain,out double radius)
    {
        radius=0;
        if(!Scalar(localRadius)||localRadius<0||chain.Length>64)return false;
        double r=localRadius;
        foreach(ref readonly var l in chain)
        {
            if(!Curve(l.Translation)||!Scalar(l.Scale.X)||!Scalar(l.Scale.Y)||
                !Scalar(l.Scale.Z)||!Scalar(l.Scale.W))return false;
            double scale=Math.Max(Math.Max(Math.Abs((double)l.Scale.X),Math.Abs((double)l.Scale.Y)),
                Math.Max(Math.Abs((double)l.Scale.Z),Math.Abs((double)l.Scale.W)));
            var t=l.Translation;
            double translation=Math.Max(Math.Max(Norm(t.A),Norm(t.B)),Math.Max(Norm(t.C),Norm(t.D)));
            r=Up(Up(scale*r)+translation);
            if(!Scalar(r))return false;
        }
        radius=r;return true;
    }

    // A convex blend of points inside one common anchor sphere stays in
    // that sphere. Only declared normalized, nonnegative skin blends with
    // all bind/pose chains included qualify; this is not palette attestation.
    internal static bool BlendRadius(ReadOnlySpan<double> influenceRadii,out double radius)
    {
        radius=0;
        if(influenceRadii.Length==0||influenceRadii.Length>64)return false;
        foreach(double r in influenceRadii)
        {
            if(!Scalar(r)||r<0)return false;
            radius=Math.Max(radius,r);
        }
        return true;
    }

    internal static ActorMotionReview Review(CameraSpatialStore store,GeometryRevision world,
        ActorPoseKey aKey,ActorPoseKey bKey,ReadOnlySpan<ActorPartEnvelope> start,
        ReadOnlySpan<ActorPartEnvelope> end,ReadOnlySpan<ActorMotionBound> bounds,
        GeometryGap captureGaps,Span<SpatialTriangle> scratch,int budget)
    {
        var gaps=captureGaps|GeometryGap.Dynamic|GeometryGap.SceneInventory|GeometryGap.Material;
        ActorMotionReview Unknown(int work=0)=>new(ActorMotionContact.Unknown,gaps,work);
        if(start.Length==0||start.Length>ActorClearanceReference.MaxParts||
            start.Length!=end.Length||start.Length!=bounds.Length||budget<=0)return Unknown();
        Span<ActorPartEnvelope> a=stackalloc ActorPartEnvelope[start.Length];
        Span<ActorPartEnvelope> b=stackalloc ActorPartEnvelope[start.Length];
        int work=0;
        for(int i=0;i<start.Length;i++)
        {
            if(work>=budget){gaps|=GeometryGap.Budget;return Unknown(work);}
            work++;
            var s=start[i];var e=end[i];var m=bounds[i];
            if(s.Object!=m.Object||s.Part!=m.Part||s.Object!=e.Object||s.Part!=e.Part||s.Role!=e.Role||
                !Point(s.Center)||!Point(e.Center)||!Scalar(s.Radius)||!Scalar(e.Radius)||
                s.Radius<=0||e.Radius<=0||!Scalar(m.RelativeRadius)||m.RelativeRadius<0||
                !ChordReserve(m.Anchor,out double curve))return Unknown(work);
            // Keep both sampled enclosing spheres as well. This may be
            // looser than the declared trajectory; never shrink a sample.
            double r=Math.Max(m.RelativeRadius,Math.Max(Up(Distance(s.Center,m.Anchor.A)+s.Radius),
                Up(Distance(e.Center,m.Anchor.D)+e.Radius)));
            r=Up(r+curve);
            if(!CameraRegionalSweep.Bounds(m.Anchor.A,m.Anchor.D,r,out _,out _))return Unknown(work);
            a[i]=s with { Center=m.Anchor.A,Radius=r };
            b[i]=e with { Center=m.Anchor.D,Radius=r };
        }
        if(work>=budget){gaps|=GeometryGap.Budget;return Unknown(work);}
        // This linear path is the enclosing volume, not actual vertices.
        // Never certify initial-overlap escape from a reserve.
        var review=ActorClearanceReference.Review(store,world,aKey,bKey,a,b,gaps,true,scratch,budget-work,false);
        gaps|=review.Gaps;work+=review.Work;
        if((review.Contact&(ActorContact.Unknown|ActorContact.EscapeReference))!=0)return Unknown(work);
        ActorMotionContact contact=0;
        if((review.Contact&(ActorContact.BodyInitial|ActorContact.BodyImpact))!=0)contact|=ActorMotionContact.PotentialBody;
        if((review.Contact&(ActorContact.AttachmentInitial|ActorContact.AttachmentImpact))!=0)contact|=ActorMotionContact.PotentialAttachment;
        return new(contact,gaps,work);
    }
}
#endif
