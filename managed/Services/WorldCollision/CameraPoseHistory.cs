#if CX_CONTACT_CAPTURE
using System;

namespace CX.Services.WorldCollision;

// Identity is the world/session, not a camera facade or a per-frame epoch.
// Recreating the camera or pausing in the same area must not reseed the side.
internal readonly record struct CameraHistoryOwner(nint Player,nint Area,uint ActorId,uint AreaId,uint Scene);
internal readonly record struct CameraHistoryResult(CameraMotionWindow Window,string Status,long ReferenceFrame);

// Game-thread only. One bounded anchor; no native pointers are dereferenced,
// no old scene tables or triangle buffers are retained by the history.
internal sealed class CameraPoseHistory
{
    private CameraHistoryOwner? _owner;
    private CameraEnvelope? _reference;
    private long _referenceFrame=-1,_lastFrame=-1,_lastTick;
    private bool _observed,_gap,_previousConnected;

    internal void Gap() => _gap=true;

    internal CameraHistoryResult Observe(CameraHistoryOwner owner,long frame,long tick,CameraMotionWindow window)
    {
        if (_owner!=owner)
        {
            _owner=owner; _reference=null; _referenceFrame=-1;
            _lastFrame=-1; _lastTick=0; _observed=false; _gap=false; _previousConnected=false;
        }
        bool interrupted=_gap || (_observed && (!_previousConnected || frame!=_lastFrame+1 ||
            tick<_lastTick || tick-_lastTick>=CameraMotionWindow.LifetimeMs));
        bool first=!_observed;
        _observed=true; _gap=false; _lastFrame=frame; _lastTick=tick;

        bool clear=window.IsClear(window.Pose);
        string status;
        bool connected=false;
        if (_reference is { } reference)
        {
            if (!window.IsClear(reference)) status="reference_unverified";
            else if (!clear) status="contact_retained";
            else if (window.BridgeFailure(reference) is { } failure) status=failure;
            else
            {
                _reference=window.Pose; _referenceFrame=frame;
                connected=true;
                // A spatial reconnection is not proof of the unobserved trajectory.
                status=interrupted ? "spatial_reconnected" : "continuous_clear";
            }
        }
        else if (first && clear)
        {
            _reference=window.Pose; _referenceFrame=frame;
            connected=true; status="bootstrap_clear";
        }
        else status="no_clear_reference";
        _previousConnected=connected;
        return new(window.WithHistory(_reference,connected),status,_referenceFrame);
    }
}
#endif
