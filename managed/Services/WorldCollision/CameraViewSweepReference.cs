#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal enum CameraViewPath { Unspecified,DeclaredCornerArc,AllAnglesLinearLensScale }
internal enum CameraViewSweepKind { Unknown,NoCandidateContact,PotentialContact }
internal readonly record struct CameraViewSweepResult(CameraViewSweepKind Kind,CameraViewPath Path,
    double Reserve,int Candidates,int Work,GeometryGap Gaps)
{
    internal CameraRuntimeBlocker Blockers=>CameraRuntimeBlocker.NativeUnattested|CameraRuntimeBlocker.Incomplete;
}

// Two different counterfactual paths, neither inferred from observations.
// Arc: linear eye/local corners and shortest basis quaternion arc.
// AllAngles: linear eye/near/slopes/positive XY scales, any rigid rotation.
// A sphere reserve contact is not proof that an actual pyramid intersects.
internal static class CameraViewSweepReference
{
    private const GeometryGap Permanent=GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material;
    private const float Cushion=.002f,Limit=4096f;
    private const int Unit=64; // up to two SATs per arc node, or one sphere query
    internal static CameraViewSweepResult Unknown(CameraViewPath path,GeometryGap gaps=0,int work=0,
        int candidates=0,double reserve=double.NaN)=>
        new(CameraViewSweepKind.Unknown,path,reserve,candidates,work,gaps|Permanent);
    private static bool Point(Vector3 p)=>FiniteWallFace.Finite(p)&&
        Math.Abs(p.X)<=Limit&&Math.Abs(p.Y)<=Limit&&Math.Abs(p.Z)<=Limit;

    internal static CameraViewSweepResult Review(CameraSpatialStore store,GeometryRevision revision,
        CameraProjectionSample a,CameraProjectionSample b,CameraViewPath path,float skin,
        Span<SpatialTriangle> scratch,int budget)
    {
        if(revision==default||revision!=store.Revision||budget<=0||!float.IsFinite(skin)||skin<0||skin>1||
            path is not (CameraViewPath.DeclaredCornerArc or CameraViewPath.AllAnglesLinearLensScale)||
            !CameraEnvelope.TryProjected(a.Eye,a.View,a.Projection,out var start)||
            !CameraEnvelope.TryProjected(b.Eye,b.View,b.Projection,out var end)||
            !start.TryRotationReserve(skin+Cushion,out double ra)||
            !end.TryRotationReserve(skin+Cushion,out double rb)||
            // Require the supported perspective/scaled-rigid endpoint family
            // for BOTH paths. Arc is not linear lens parameter interpolation.
            !CameraProjectionTransition.TryScaledReserve(a,b,skin+Cushion,out double lens))
            return Unknown(path);
        double radius=Math.Max(ra,rb);
        if(path==CameraViewPath.AllAnglesLinearLensScale)radius=Math.Max(radius,lens);
        // Arc local corner norms are bounded by their endpoint maxima.
        // Extra broadphase allowance for float interpolation. Query radius
        // is not an actual physical collision standoff.
        if(!CameraRegionalSweep.Bounds(a.Eye,b.Eye,radius+Cushion,out var lo,out var hi)||
            !Point(lo)||!Point(hi))return Unknown(path);
        var q=store.Query(revision,lo,hi,scratch,budget);
        var gaps=q.Gaps|Permanent;int work=q.Work;
        CameraViewSweepResult Refuse()=>Unknown(path,gaps,work,q.Count,radius);
        if(q.Kind!=SpatialQueryKind.Candidates||(gaps&~Permanent)!=0)return Refuse();
        bool contact=false,unresolved=false;
        foreach(ref readonly var item in scratch[..q.Count])
        {
            var t=item.Triangle;
            if(!Point(t.A)||!Point(t.B)||!Point(t.C)||!CameraRegionalSweep.Supported(t))
            {gaps|=GeometryGap.Malformed;return Refuse();}
            int units=(budget-work)/Unit;
            if(units<1){gaps|=GeometryGap.Budget;return Refuse();}
            if(path==CameraViewPath.AllAnglesLinearLensScale)
            {
                work+=Unit;
                var hit=CameraSphere.Classify(a.Eye,b.Eye,radius,t);
                if(hit==EnvelopeContact.Invalid){gaps|=GeometryGap.Malformed;return Refuse();}
                contact|=hit!=EnvelopeContact.Clear;
            }
            else
            {
                int remaining=units;
                var hit=start.SweepPose(end,t,ref remaining,skin+Cushion);
                work+=(units-Math.Max(0,remaining))*Unit;
                contact|=hit==PoseSweep.Contact;unresolved|=hit==PoseSweep.Unresolved;
                if(hit==PoseSweep.Unresolved&&remaining<=0)gaps|=GeometryGap.Budget;
            }
        }
        // Do not turn partial results into a negative-contact claim.
        if(unresolved)return Refuse();
        return new(contact?CameraViewSweepKind.PotentialContact:CameraViewSweepKind.NoCandidateContact,
            path,radius,q.Count,work,gaps);
    }
}
#endif
