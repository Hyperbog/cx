#if CX_CAMERA_MOTION_REVIEW
using System;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using CX.Alloy.Db;
using CX.Engine;
using CX.Framework;
using CX.Services.Camera;

namespace CX.Services.WorldCollision;

// Diagnostic only. Scene DB is read on the game thread; the host receives
// immutable value geometry, never DB handles to dereference or client pointers.
internal static class CameraMotionReview
{
    internal sealed record Sample(nint Player, nint Area, MotionOwner Owner, long Frame, CameraMotionWindow Window);
    private sealed record Solve(nint Player, nint Area, uint ActorId, uint AreaId, DbId Scene,
        DbId Camera, DbId Body, Vector3 Root, Vector3 Eye, long Frame, ExtenderLog Log);
    private static Solve? _solve;
    private static Sample? _sample;
    private static ulong _epoch;
    private static long _nextLog, _nextSummary;
    private static long _published, _rejected;
    private static string? _lastStatus, _lastHistory;
    private static readonly CameraPoseHistory History = new();

    internal static void Track(ExtenderLog log,nint player,DbId camera,DbId body,Vector3 root,Vector3 eye)
    {
        var scope = JumpTerrainRules.Scope(CameraService.Module(),player);
        if (scope.Area == 0 || !EmbeddedHostDriveTrace.ReviewReady || camera.IsNull || body.IsNull)
            return;
        _solve = new(player,scope.Area,new CNWCObject(player).Id,new CNWCArea(scope.Area).Id,
            new DbId(scope.Scene),camera,body,root,eye,RenderSnapshot.FrameSeq,log);
    }

    internal static void Invalidate()
    {
        _solve = null;
        History.Gap();
        ReleaseWallGuard.Invalidate();
        Volatile.Write(ref _sample,null);
    }

    internal static Sample? Current(nint player,nint area,uint actorId,uint areaId)
    {
        var sample = Volatile.Read(ref _sample);
        return sample != null && sample.Player == player && sample.Area == area &&
            sample.Owner.Actor == actorId && sample.Owner.Area == areaId ? sample : null;
    }

    internal static MotionResult Decide(Sample? sample,Vector3 actual,Vector3 start,Vector3 end)
    {
        if (sample == null) return new(MotionDecision.Pending,start,"no_snapshot");
        if (!ReferenceEquals(sample,Volatile.Read(ref _sample)))
            return new(MotionDecision.Pending,start,"superseded");
        var result = sample.Window.Evaluate(sample.Owner,Environment.TickCount64,actual,start,end);
        // A concurrent publication can supersede a host-side calculation.
        return ReferenceEquals(sample,Volatile.Read(ref _sample)) ? result :
            new(MotionDecision.Pending,start,"superseded_during_query");
    }

    internal static void Publish(RenderSnapshot.Frame frame)
    {
        var s = _solve;
        _solve = null;
        long flushTick=Environment.TickCount64;
        if(flushTick>=_nextSummary)
        {
            _nextSummary=flushTick+1000;
            EmbeddedHostDriveTrace.FlushMotionStatistics(flushTick);
        }
        // Every eligible frame produces a fresh pose and geometry. The old
        // publication remains readable during construction, not during a
        // failed/missing solve. No timer-driven null gap or unchecked reuse.
        if (s == null || s.Frame != frame.Index)
        {
            History.Gap();
            ReleaseWallGuard.Invalidate();
            Volatile.Write(ref _sample,null);
            return;
        }
        long now = Environment.TickCount64;
        long start = Stopwatch.GetTimestamp();
        string status = "view_unverified", history = "unavailable";
        long referenceFrame=-1;
        int contacts=0; bool evidenceLost=false;
        try
        {
            var scope = JumpTerrainRules.Scope(CameraService.Module(),s.Player);
            if (scope.Area != s.Area || scope.Scene != s.Scene.Value ||
                new CNWCObject(s.Player).Id != s.ActorId || new CNWCArea(s.Area).Id != s.AreaId ||
                Vector3.DistanceSquared(new CNWCObject(s.Player).Position,s.Root) > .000001f)
                return;
            for (int i=0;i<frame.ViewCount;i++)
            {
                ref var v = ref frame.Views[i];
                if (!v.World || !v.Perspective || v.Camera != s.Camera || v.Scene != s.Scene ||
                    !SceneDb.Cameras.Valid(v.Camera) || SceneDb.CamFollow[v.Camera.Index] != s.Body ||
                    !SceneDb.Objects.Valid(s.Body) || SceneDb.ObjScene[s.Body.Index] != v.Scene ||
                    Vector3.DistanceSquared(v.CamPos,s.Eye) > .000001f) continue;
                if (!CameraEnvelope.TryProjected(v.CamPos,v.View,v.Proj,out var envelope)) { status="projection_invalid"; return; }
                MotionOwner owner = new(s.ActorId,s.AreaId,++_epoch);
                var window = CameraWorldGeometry.Capture(v.Scene,owner,now,envelope,s.Root,new(1.5f,1.5f,.5f));
                if (window == null) { status="geometry_incomplete"; return; }
                var resolved=History.Observe(new(s.Player,s.Area,s.ActorId,s.AreaId,s.Scene.Value),
                    frame.Index,now,window);
                history=resolved.Status; referenceFrame=resolved.ReferenceFrame;
                contacts=resolved.OutstandingContacts; evidenceLost=resolved.LocalEvidenceLost;
                Volatile.Write(ref _sample,new Sample(s.Player,s.Area,owner,frame.Index,resolved.Window));
                status="published";
                ReleaseWallGuard.Capture(s.Player,s.Area,s.Scene,s.Body,s.Root,frame.Index,s.Log);
                EmbeddedHostDriveTrace.NoteCoordinatedGeometry(s.Player,s.Area,s.Scene,s.Body,s.Root,frame.Index,envelope);
                return;
            }
        }
        catch (Exception ex) { status=ex.GetType().Name; }
        finally
        {
            if (status=="published") _published++;
            else { _rejected++; History.Gap(); ReleaseWallGuard.Invalidate(); Volatile.Write(ref _sample,null); }
            if (now >= _nextLog || status!=_lastStatus || history!=_lastHistory)
            {
                _nextLog=now+250; _lastStatus=status; _lastHistory=history;
                s.Log.Info(FormattableString.Invariant($"[wcs-motion-view] frame={frame.Index} epoch={_epoch} status={status} history={history} reference_frame={referenceFrame} local_contacts={contacts} local_evidence_lost={evidenceLost} published={_published} rejected={_rejected} root={s.Root} eye={s.Eye} capture_us={(Stopwatch.GetTimestamp()-start)*1000000d/Stopwatch.Frequency:F1}"));
            }
        }
    }
}
#endif
