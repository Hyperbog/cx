#if CX_CONTACT_CAPTURE
using System;

namespace CX.Services.WorldCollision;

// Identity is the world/session, not a camera facade or a per-frame epoch.
// Recreating the camera or pausing in the same area must not reseed the side.
internal readonly record struct CameraHistoryOwner(nint Player,nint Area,uint ActorId,uint AreaId,uint Scene);
internal readonly record struct CameraHistoryResult(CameraMotionWindow Window,string Status,long ReferenceFrame,
    int OutstandingContacts,bool LocalEvidenceLost);

// Game-thread only. One bounded anchor; no native pointers are dereferenced,
// no old scene tables or triangle buffers are retained by the history.
internal sealed class CameraPoseHistory
{
    private CameraHistoryOwner? _owner;
    private CameraEnvelope? _reference, _previousPose;
    private readonly CameraContactEpisode _episode=new();
    private long _referenceFrame=-1,_lastFrame=-1,_lastTick;
    private bool _observed,_gap,_previousConnected;

    internal CameraEnvelope? ReferenceFor(CameraHistoryOwner owner)=>_owner==owner?_reference:null;
    internal void Gap() => _gap=true;

    internal CameraHistoryResult Observe(CameraHistoryOwner owner,long frame,long tick,CameraMotionWindow window)
    {
        if (_owner!=owner)
        {
            _owner=owner; _reference=null; _previousPose=null; _referenceFrame=-1;
            _episode.Reset();
            _lastFrame=-1; _lastTick=0; _observed=false; _gap=false; _previousConnected=false;
        }
        bool discontinuity=_gap || (_observed && (frame!=_lastFrame+1 ||
            tick<_lastTick || tick-_lastTick>=CameraMotionWindow.LifetimeMs));
        bool interrupted=discontinuity || (_observed && !_previousConnected);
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
        if (!connected && _reference.HasValue)
        {
            if (discontinuity || _previousPose is not { } previous ||
                !_episode.Lost && !window.TraceLocal(previous,_episode))
                _episode.Invalidate();
            bool resolved=_episode.Resolve(window.Pose);
            if (clear && resolved)
            {
                // Local side continuity, not evidence that every observed
                // pose was clear. No time/distance-based reference reset.
                _reference=window.Pose; _referenceFrame=frame;
                connected=true; status="local_reconnected";
            }
        }
        if (connected) _episode.Reset();
        _previousPose=window.Pose;
        _previousConnected=connected;
        return new(window.WithHistory(_reference,connected),status,_referenceFrame,_episode.Count,_episode.Lost);
    }
}
#endif
