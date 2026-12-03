#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Values supplied by a future game-thread adapter. Actor/camera/scene must
// include their generation; this type cannot attest their native identity.
internal readonly record struct CameraObservation(uint Scene,uint Actor,uint Camera,long Frame,long Tick)
{
    internal bool Valid => Scene!=0 && Actor!=0 && Camera!=0 && Frame>=0 &&
        Tick>=0 && Tick<long.MaxValue;
}

internal readonly record struct CameraProjectionSample(Vector3 Eye,Matrix4x4 View,Matrix4x4 Projection);
internal readonly record struct CameraReferenceRequest(CameraObservation Observation,
    CameraProjectionSample Start,CameraProjectionSample Finish,double Skin,
    CameraProjectionPath Path=CameraProjectionPath.Fixed);

internal enum CameraReferenceKind
{
    Refused, ProjectionUnresolved, InvalidProjection, GeometryUnknown, Contact, ClearReference
}

// A diagnostic result, not a transferable authorization or a native permit.
// ClearReference pertains only to the explicitly declared path and reserve.
internal readonly record struct CameraReferenceDecision(CameraReferenceKind Kind,GeometryRevision Revision,
    GeometrySweepReason GeometryReason=GeometrySweepReason.None);

internal sealed class CameraAuthorizationOwner
{
    private readonly GeometryCaptureOwner _geometry;
    private CameraReferenceRequest _request;
    private GeometryRevision _ticket;
    private CameraGeometrySnapshot? _snapshot;

    internal CameraAuthorizationOwner(ulong session) => _geometry=new(session);

    internal void Invalidate()
    {
        _geometry.Invalidate();
        _request=default; _ticket=default; _snapshot=null;
    }

    internal GeometryRevision Begin(CameraReferenceRequest request)
    {
        Invalidate();
        if (!request.Observation.Valid) return default;
        _request=request;
        return _ticket=_geometry.BeginCapture(request.Observation.Scene,request.Observation.Tick);
    }

    internal bool Finish(GeometryRevision ticket,long until,Vector3 lo,Vector3 hi,
        ReadOnlySpan<MotionTriangle> triangles,GeometryGap gaps)
    {
        if (ticket==default || ticket!=_ticket || _snapshot!=null) return false;
        _snapshot=_geometry.FinishCapture(ticket,until,lo,hi,triangles,gaps);
        if (_snapshot==null) Invalidate();
        return _snapshot!=null;
    }

    private static bool Finite(Matrix4x4 m) =>
        FiniteWallFace.Finite(new(m.M11,m.M12,m.M13)) && float.IsFinite(m.M14) &&
        FiniteWallFace.Finite(new(m.M21,m.M22,m.M23)) && float.IsFinite(m.M24) &&
        FiniteWallFace.Finite(new(m.M31,m.M32,m.M33)) && float.IsFinite(m.M34) &&
        FiniteWallFace.Finite(new(m.M41,m.M42,m.M43)) && float.IsFinite(m.M44);

    private static bool TryEnvelope(CameraProjectionSample sample,out CameraEnvelope envelope)
    {
        envelope=default;
        var p=sample.Projection;
        // Only the standard GL perspective family is considered here.
        // Orthographic, oblique homogeneous w and malformed matrices refuse.
        return Finite(sample.View) && Finite(p) && p.M14==0 && p.M24==0 &&
            p.M34==-1 && p.M44==0 &&
            CameraEnvelope.TryProjected(sample.Eye,sample.View,p,out envelope);
    }

    // Synchronous one-shot review on the capture tick. No supplied Clear flag,
    // no reusable proof object, no cached geometry and no native publication.
    // The caller must ultimately attest the actual route and scene lifetime.
    internal CameraReferenceDecision Review(CameraReferenceRequest current)
    {
        var ticket=_ticket;
        try
        {
            if (ticket==default || _snapshot==null || current!=_request)
                return new(CameraReferenceKind.Refused,default,GeometrySweepReason.Stale);
            if (!double.IsFinite(current.Skin) || current.Skin<0 ||
                !TryEnvelope(current.Start,out var a) || !TryEnvelope(current.Finish,out var b) ||
                !a.TryRotationReserve(current.Skin,out double ar) ||
                !b.TryRotationReserve(current.Skin,out double br))
                return new(CameraReferenceKind.InvalidProjection,ticket);
            var av=current.Start.View; var bv=current.Finish.View;
            av.Translation=Vector3.Zero; bv.Translation=Vector3.Zero;
            double reserve=Math.Max(ar,br);
            if (current.Path==CameraProjectionPath.Fixed)
            {
                if (av!=bv || current.Start.Projection!=current.Finish.Projection)
                    return new(CameraReferenceKind.ProjectionUnresolved,ticket);
            }
            else if (current.Path==CameraProjectionPath.LinearNearAndSlopes &&
                CameraProjectionTransition.TryReserve(current.Start,current.Finish,current.Skin,out double bound))
                reserve=Math.Max(reserve,bound);
            else return new(CameraReferenceKind.ProjectionUnresolved,ticket);
            long tick=current.Observation.Tick;
            // Contact here means the conservative reserve touched, not that
            // the actual rendered pyramid necessarily intersected.
            var sweep=_geometry.Review(_snapshot,tick,tick,current.Start.Eye,
                current.Finish.Eye,reserve);
            if (sweep.Kind==GeometrySweepKind.Clear && sweep.Fraction==1 &&
                sweep.Reason==GeometrySweepReason.None)
                return new(CameraReferenceKind.ClearReference,ticket);
            if (sweep.Kind==GeometrySweepKind.InitialContact || sweep.Kind==GeometrySweepKind.Impact)
                return new(CameraReferenceKind.Contact,ticket);
            return new(CameraReferenceKind.GeometryUnknown,ticket,sweep.Reason);
        }
        finally { Invalidate(); }
    }
}
#endif
