#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal readonly partial struct CameraEnvelope
{
    internal Vector3 ReplayPosition=>_eye;
    internal CameraEnvelope ReplayAt(Vector3 point)=>new(point,stackalloc Vector3[]{_a,_b,_c,_d});
}

internal sealed partial class CameraMotionWindow
{
    internal bool MatchesReplay(CameraHistoryOwner identity,long tick)=>
        identity.ActorId==_owner.Actor&&identity.AreaId==_owner.Area&&tick==_tick&&_triangles.Length!=0;

    internal EyeConstraintResult ReplayFrom(CameraEnvelope previous,Span<MotionTriangle> scratch,int budget)
    {
        // The previous simulated eye is also the anchor. Bound both the
        // fixed desired lens and the entire interpolated arrival.
        if(!previous.TryBridgeBounds(_envelope,out _,out var lo,out var hi,out _)||
            !Contains(_lo,_hi,lo-new Vector3(Margin),hi+new Vector3(Margin))||
            _triangles.Length==0||budget<_triangles.Length)return default;
        lo-=new Vector3(Margin);hi+=new Vector3(Margin);
        int n=0,work=0;
        foreach(ref readonly var t in _triangles.AsSpan())
        {
            work++;
            if(!Touches(t,lo,hi))continue;
            if(n==scratch.Length)return new(EyeConstraint.Unknown,default,work);
            scratch[n++]=t;
        }
        // A populated window with zero overlapping triangles is distinct
        // from missing geometry. No simulation result is a native permit.
        if(n==0)return new(EyeConstraint.Desired,_envelope.ReplayPosition,work);
        var r=_envelope.ConstrainFrom(previous.ReplayPosition,previous,scratch[..n],budget-work);
        return r with {Work=work+r.Work};
    }
}

internal readonly record struct EyeReplayOwner(CameraHistoryOwner World,uint Camera,uint Body);

// Game-thread simulation only. Never supply a simulated pose to real
// history, the native movement window, visibility or camera publication.
internal sealed class CameraEyeReplay
{
    private EyeReplayOwner _owner;
    private CameraEnvelope? _last,_observed;
    private long _frame,_tick;
    private readonly MotionTriangle[] _scratch=new MotionTriangle[128];
    internal void Gap(){_last=null;_observed=null;}
    internal bool NeedsSeed=>!_last.HasValue;

    // Rejoin the simulation only after a fresh, nonempty, fully covered
    // sweep from the retained reference. Never change real pose history.
    internal bool Rejoin(EyeReplayOwner owner,long frame,long tick,CameraEnvelope reference,
        CameraMotionWindow bridge)
    {
        if(!NeedsSeed||_observed is not { } observed||!observed.Equals(bridge.Pose)||_owner!=owner||_frame!=frame||_tick!=tick||
            !bridge.MatchesReplay(owner.World,tick)||!bridge.IsClear(reference)||
            !bridge.IsClear(bridge.Pose)||bridge.BridgeFailure(reference)!=null)return false;
        _last=bridge.Pose;
        return true;
    }

    internal EyeConstraintResult Observe(EyeReplayOwner owner,long frame,long tick,CameraHistoryResult history)
    {
        var previous=_last;
        Gap();
        var window=history.Window;
        if(owner.Camera==0||owner.Body==0||owner.World.Scene==0||frame<0||tick<0||
            window==null||!window.MatchesReplay(owner.World,tick))return default;
        bool adjacent=previous.HasValue&&owner==_owner&&frame==_frame+1&&tick>=_tick&&
            tick-_tick<CameraMotionWindow.LifetimeMs;
        _owner=owner;_frame=frame;_tick=tick;_observed=window.Pose;
        if(!adjacent)
        {
            // Start only from a clear observed frame. Never infer a path
            // across a gap, a lost side or a switch of owner.
            if(history.ReferenceFrame==frame&&!history.LocalEvidenceLost&&
                history.Status is "bootstrap_clear" or "continuous_clear"&&
                window.ClearReference is { } reference&&reference.Equals(window.Pose))
                _last=window.Pose;
            return default;
        }
        var result=window.ReplayFrom(previous.GetValueOrDefault(),_scratch,12288);
        if(result.Kind is EyeConstraint.Desired or EyeConstraint.Limited)
            _last=window.Pose.ReplayAt(result.Position);
        return result;
    }
}
#endif
