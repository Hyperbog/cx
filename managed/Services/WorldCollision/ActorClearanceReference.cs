#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal enum ActorPartRole { Body, Attachment }
internal readonly record struct ActorPartEnvelope(uint Object,uint Part,ActorPartRole Role,Vector3 Center,double Radius);
internal readonly record struct ActorPoseKey(ulong Session,uint Scene,uint Actor,ulong Rig,ulong Pose);
[Flags]
internal enum ActorContact { None=0, BodyImpact=1, AttachmentImpact=2, BodyInitial=4,
    AttachmentInitial=8, EscapeReference=16, Unknown=32 }
internal readonly record struct ActorClearanceReview(ActorContact Contact,GeometryGap Gaps,int Work);

// Each sphere encloses one sampled rigid part. For explicitly linear vertex
// trajectories, interpolating centers and taking the larger endpoint radius
// encloses the intermediate convex combinations. NWN's actual pose paths,
// skin palettes, equipment semantics and native movement are NOT certified.
internal static class ActorClearanceReference
{
    internal const int MaxParts=256;
    private const GeometryGap Unusable=GeometryGap.DrawBounds|GeometryGap.Malformed|GeometryGap.Budget|GeometryGap.Transform;
    internal static bool Envelope(uint obj,uint part,ActorPartRole role,Vector3 lo,Vector3 hi,
        out ActorPartEnvelope envelope)
    {
        envelope=default;
        if(obj==0||part==0||!FiniteWallFace.Finite(lo)||!FiniteWallFace.Finite(hi)||
            lo.X>hi.X||lo.Y>hi.Y||lo.Z>hi.Z)return false;
        Vector3 center=new((float)(((double)lo.X+hi.X)*.5),(float)(((double)lo.Y+hi.Y)*.5),
            (float)(((double)lo.Z+hi.Z)*.5));
        double Ext(float l,float h,float c)=>Math.BitIncrement(Math.Max((double)c-l,(double)h-c));
        double x=Ext(lo.X,hi.X,center.X),y=Ext(lo.Y,hi.Y,center.Y),z=Ext(lo.Z,hi.Z,center.Z);
        double r=Math.BitIncrement(Math.Sqrt(Math.BitIncrement(Math.BitIncrement(Math.BitIncrement(x*x)+
            Math.BitIncrement(y*y))+Math.BitIncrement(z*z))));
        if(!CameraRegionalSweep.Bounds(center,center,r,out _,out _))return false;
        envelope=new(obj,part,role,center,r);return true;
    }

    // Restricted analytical escape: fixed sphere, exact axis-aligned triangle
    // plane, constant tangential coordinates, strictly increasing distance on
    // the same side. This makes distance to EVERY point of that finite face
    // nondecreasing, and the final sphere strictly clears its plane.
    internal static bool EscapeFace(Vector3 a,Vector3 b,double r,in MotionTriangle t)
    {
        if(!CameraRegionalSweep.Supported(t)||!CameraRegionalSweep.Bounds(a,b,r,out _,out _))return false;
        for(int axis=0;axis<3;axis++)
        {
            double Axis(Vector3 p,int i)=>i==0?p.X:i==1?p.Y:p.Z;
            double plane=Axis(t.A,axis);
            if(Axis(t.B,axis)!=plane||Axis(t.C,axis)!=plane)continue;
            int j=(axis+1)%3,k=(axis+2)%3;
            // Pure normal motion remains valid for any initial projection.
            // For diagonal escape, require the initial projection strictly
            // inside the face. Then initial distance equals plane distance;
            // convexity of distance to a convex triangle and the increasing
            // same-side plane distance imply nondecreasing distance.
            if((Axis(a,j)!=Axis(b,j)||Axis(a,k)!=Axis(b,k))&&
                !ActorEscapeProjection.Interior(a,t,j,k))continue;
            double s=Axis(a,axis)-plane,e=Axis(b,axis)-plane;
            if(s!=0&&Math.Sign(s)==Math.Sign(e)&&Math.Abs(e)>Math.Abs(s)&&
                Math.Abs(e)>Math.BitIncrement(r+.001))return true;
        }
        return false;
    }

    internal static ActorClearanceReview Review(CameraSpatialStore store,GeometryRevision world,
        ActorPoseKey aKey,ActorPoseKey bKey,ReadOnlySpan<ActorPartEnvelope> start,
        ReadOnlySpan<ActorPartEnvelope> end,GeometryGap captureGaps,bool declaredLinearVertices,
        Span<SpatialTriangle> scratch,int budget,bool allowEscape=true)
    {
        var gaps=captureGaps|GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material;
        ActorClearanceReview Unknown(int work=0)=>new(ActorContact.Unknown,gaps,work);
        if(!declaredLinearVertices||aKey.Session!=world.Session||aKey.Scene!=world.Scene||
            aKey.Actor==0||aKey.Rig==0||aKey.Pose==0||bKey.Pose<=aKey.Pose||
            (aKey with { Pose=bKey.Pose })!=bKey||start.Length==0||start.Length!=end.Length||
            start.Length>MaxParts||budget<=0||(gaps&Unusable)!=0)
            return Unknown();
        ActorContact contact=ActorContact.None;bool escaped=false;int work=0;
        // Per-call identity tables contain the complete generation-bearing
        // handles. No cache survives a pose or rig change, and all probes
        // are charged to the shared budget. Load <= 1/2.
        Span<uint> parts=stackalloc uint[512];
        Span<uint> owners=stackalloc uint[512];
        parts.Clear(); owners.Clear();
        for(int i=0;i<start.Length;i++)
        {
            if(work>=budget){gaps|=GeometryGap.Budget;return Unknown(work);}
            work++;
            var p=start[i];
            if(p.Object==0||p.Part==0||
                (p.Role!=ActorPartRole.Body&&p.Role!=ActorPartRole.Attachment)||
                (p.Role==ActorPartRole.Body&&p.Object!=aKey.Actor)||
                (p.Role==ActorPartRole.Attachment&&p.Object==aKey.Actor))return Unknown(work);
            int seen=ActorIdentityTable.Probe(parts,p.Part,true,ref work,budget);
            if(seen<0){gaps|=GeometryGap.Budget;return Unknown(work);}
            if(seen!=0)return Unknown(work);
            if(ActorIdentityTable.Probe(owners,p.Object,true,ref work,budget)<0)
            {gaps|=GeometryGap.Budget;return Unknown(work);}
        }
        for(int i=0;i<start.Length;i++)
        {
            var a=start[i];var b=end[i];
            if(a.Object==0||a.Part==0||a.Object!=b.Object||a.Part!=b.Part||a.Role!=b.Role||
                (a.Role!=ActorPartRole.Body&&a.Role!=ActorPartRole.Attachment)||
                !double.IsFinite(a.Radius)||!double.IsFinite(b.Radius)||a.Radius<=0||b.Radius<=0)
                return Unknown(work);

            double r=Math.Max(a.Radius,b.Radius);
            if(!CameraRegionalSweep.Bounds(a.Center,b.Center,r,out var lo,out var hi))return Unknown(work);
            if(work>=budget){gaps|=GeometryGap.Budget;return Unknown(work);}
            var q=store.Query(world,lo,hi,scratch,budget-work);
            work+=q.Work;gaps|=q.Gaps;
            if(q.Kind!=SpatialQueryKind.Candidates||(gaps&Unusable)!=0)return Unknown(work);
            foreach(ref readonly var item in scratch[..q.Count])
            {
                if(work>=budget){gaps|=GeometryGap.Budget;return Unknown(work);}
                work++;
                if(item.Object==aKey.Actor)return Unknown(work);
                int own=ActorIdentityTable.Probe(owners,item.Object,false,ref work,budget);
                if(own<0){gaps|=GeometryGap.Budget;return Unknown(work);}
                if(own!=0)return Unknown(work);
                var hit=CameraSphere.Sweep(a.Center,b.Center,r,item.Triangle,out _);
                if(hit==EnvelopeContact.Invalid){gaps|=GeometryGap.Malformed;return Unknown(work);}
                bool body=a.Role==ActorPartRole.Body;
                if(hit==EnvelopeContact.Impact)contact|=body?ActorContact.BodyImpact:ActorContact.AttachmentImpact;
                if(hit==EnvelopeContact.InitialContact)
                {
                    if(allowEscape&&a.Radius==b.Radius&&EscapeFace(a.Center,b.Center,r,item.Triangle))escaped=true;
                    else contact|=body?ActorContact.BodyInitial:ActorContact.AttachmentInitial;
                }
            }
        }
        if(escaped&&contact==ActorContact.None)contact=ActorContact.EscapeReference;
        return new(contact,gaps,work);
    }
}
#endif
