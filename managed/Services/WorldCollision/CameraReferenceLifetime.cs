#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Actor in Observation is the generation-bearing body DbId, not an engine
// object ID. Keep native scope separately. These values are observations,
// not proof of continuous native lifetime or absence of scene mutation.
internal readonly record struct CameraNativeIdentity(CameraObservation Observation,
    nint Module,nint Area,nint Player,nint Camera,nint Body,uint AreaId,uint PlayerId,
    Vector3 Root)
{
    internal bool Valid => Observation.Valid && Module!=0 && Area!=0 && Player!=0 &&
        Camera!=0 && Body!=0 && AreaId!=0 && PlayerId!=0 && FiniteWallFace.Finite(Root);
}

// Reference-only game-thread lifetime gate. Every stage requires the exact
// identity and capture ticket. No native publication callback, deferred lease,
// time tolerance, or reusable clearance decision is exported.
internal sealed class CameraReferenceLifetime
{
    private readonly int _thread=Environment.CurrentManagedThreadId;
    private readonly CameraAuthorizationOwner _owner;
    private CameraNativeIdentity _identity;
    private GeometryRevision _ticket;
    private long _lastFrame=-1,_lastTick=-1;

    internal CameraReferenceLifetime(ulong session) => _owner=new(session);
    private bool OnThread => Environment.CurrentManagedThreadId==_thread;

    // A future synchronous adapter must call this for every relevant mutation
    // or abort. There is no claim that dirty bits cover unmarked changes.
    internal bool Invalidate()
    {
        if (!OnThread) return false;
        _owner.Invalidate(); _identity=default; _ticket=default;
        return true;
    }

    internal GeometryRevision Begin(CameraNativeIdentity identity,CameraReferenceRequest request)
    {
        if (!Invalidate()) return default;
        var o=identity.Observation;
        if (!identity.Valid || o!=request.Observation ||
            o.Frame<_lastFrame || o.Tick<_lastTick) return default;
        _lastFrame=o.Frame; _lastTick=o.Tick;
        _identity=identity;
        return _ticket=_owner.Begin(request);
    }

    private bool Matches(GeometryRevision ticket,CameraNativeIdentity current) =>
        ticket!=default && ticket==_ticket && current.Valid && current==_identity;

    internal bool Finish(GeometryRevision ticket,CameraNativeIdentity current,
        Vector3 lo,Vector3 hi,ReadOnlySpan<MotionTriangle> triangles,GeometryGap gaps)
    {
        if (!OnThread) return false;
        if (!Matches(ticket,current) ||
            !_owner.Finish(ticket,current.Observation.Tick+1,lo,hi,triangles,gaps))
        { Invalidate(); return false; }
        return true;
    }

    internal CameraReferenceDecision Review(GeometryRevision ticket,
        CameraNativeIdentity current,CameraReferenceRequest request)
    {
        if (!OnThread) return new(CameraReferenceKind.Refused,default,GeometrySweepReason.Stale);
        try
        {
            if (!Matches(ticket,current) || request.Observation!=current.Observation)
                return new(CameraReferenceKind.Refused,default,GeometrySweepReason.Stale);
            return _owner.Review(request);
        }
        finally { Invalidate(); }
    }
}
#endif
