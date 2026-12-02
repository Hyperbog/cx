#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Single game-thread owner. A fresh observation always retires the previous
// one, even if its triangles are identical. Session IDs must be unique in the
// caller's lifetime. No dirty-mark/hash equality is treated as proof of safety.
// The live reference adapter calls Begin/Finish/Review synchronously, without
// intervening scene mutation. This is not a cross-thread/native movement lease.
internal sealed class GeometryCaptureOwner
{
    private readonly ulong _session;
    private ulong _serial;
    private long _tick=-1;
    private GeometryRevision _pending;
    private CameraGeometrySnapshot? _ready;

    internal GeometryCaptureOwner(ulong session) => _session=session;

    internal void Invalidate()
    {
        _pending=default;
        _ready=null;
    }

    internal GeometryRevision BeginCapture(uint scene,long tick)
    {
        Invalidate();
        if (_session==0 || scene==0 || tick<0 || tick<_tick ||
            tick==long.MaxValue || _serial==ulong.MaxValue) return default;
        _tick=tick;
        return _pending=new(_session,scene,++_serial);
    }

    internal CameraGeometrySnapshot? FinishCapture(GeometryRevision ticket,long until,
        Vector3 lo,Vector3 hi,ReadOnlySpan<MotionTriangle> triangles,GeometryGap gaps)
    {
        if (ticket==default || ticket!=_pending) return null;
        _pending=default; // one completion, including failure
        return _ready=CameraGeometrySnapshot.Create(ticket,_tick,until,lo,hi,triangles,gaps);
    }

    // No caller-supplied "current" revision. Consume the exact owned snapshot
    // once, even on refusal. A later observation requires a fresh capture.
    internal GeometrySweep Review(CameraGeometrySnapshot? snapshot,long tick,long end,
        Vector3 start,Vector3 finish,double radius)
    {
        var ready=_ready;
        Invalidate();
        if (ready==null || !ReferenceEquals(snapshot,ready) || tick!=_tick)
            return new(GeometrySweepKind.Unknown,double.NaN,GeometrySweepReason.Stale);
        return ready.Sweep(ready.Revision,tick,end,start,finish,radius);
    }
}
#endif
