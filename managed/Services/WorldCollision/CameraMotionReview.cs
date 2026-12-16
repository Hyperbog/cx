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
    // Game-thread only. Unlike the host diagnostic window, this witness
    // is usable only while the exact actor, rig and camera columns match.
    private sealed record WallEye(nint Player,nint Area,uint ActorId,uint AreaId,DbId Scene,DbId Body,
        DbId Camera,Vector3 Root,TemporalPoseStamp Pose,long Attachment,long Tick,
        Vector3 EyePosition,Quaternion Rotation,float Fov,CameraEnvelope Eye,CameraEnvelope? Clear);
    [ThreadStatic] private static WallEye? _wallEye;
    internal static bool TryWallEye(nint player,nint area,DbId scene,DbId body,Vector3 root,
        out CameraEnvelope eye,out CameraEnvelope? clear)
    {
        eye=default;clear=null;
        var s=_wallEye;long now=Environment.TickCount64;
        if(s==null||now<s.Tick||now-s.Tick>=100||s.Player!=player||s.Area!=area||
            s.Scene!=scene||s.Body!=body||s.Root!=root||CameraService.PlayerCreature()!=player||
            new CNWCObject(player).Id!=s.ActorId||new CNWCArea(area).Id!=s.AreaId||
            !SceneDb.Objects.Valid(body)||SceneDb.ObjScene[body.Index]!=scene||
            DbAnim.ReadTemporalPose(body)!=s.Pose||DbAnim.AttachmentRevision!=s.Attachment||
            !SceneDb.Cameras.Valid(s.Camera)||SceneDb.CamFollow[s.Camera.Index]!=body||
            SceneDb.CamPos[s.Camera.Index]!=s.EyePosition||SceneDb.CamRot[s.Camera.Index]!=s.Rotation||
            SceneDb.CamViewAngle[s.Camera.Index]!=s.Fov)return false;
        eye=s.Eye;clear=s.Clear;return true;
    }
    private static Sample? _sample;
    private static ulong _epoch;
    private static long _nextLog, _nextSummary;
    private static long _published, _rejected;
    private static string? _lastStatus, _lastHistory;
    private static readonly CameraEyeReplay Replay=new();
    private static long _nextBridge,_bridges,_rejoined;
    private static long _limited,_desired,_unknown,_blocked;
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
        _wallEye=null;
        History.Gap(); Replay.Gap();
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
        ReleaseWallGuard.RevokeRc3Window();
        var s = _solve;
        _solve = null;
        _wallEye=null;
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
            History.Gap(); Replay.Gap();
            ReleaseWallGuard.Invalidate();
            Volatile.Write(ref _sample,null);
            return;
        }
        long now = Environment.TickCount64;
        long start = Stopwatch.GetTimestamp();
        string status = "view_unverified", history = "unavailable";
        long referenceFrame=-1;
        EyeConstraintResult trial=default;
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
                var identity=new CameraHistoryOwner(s.Player,s.Area,s.ActorId,s.AreaId,s.Scene.Value);
                var resolved=History.Observe(identity,frame.Index,now,window);
                history=resolved.Status; referenceFrame=resolved.ReferenceFrame;
                contacts=resolved.OutstandingContacts; evidenceLost=resolved.LocalEvidenceLost;
                Volatile.Write(ref _sample,new Sample(s.Player,s.Area,owner,frame.Index,resolved.Window));
                status="published";
                var pose=DbAnim.ReadTemporalPose(s.Body);
                if(pose.Owner==s.Body.Value&&pose.End>0&&pose.Thread==Environment.CurrentManagedThreadId&&
                    SceneDb.ObjWorld[s.Body.Index].Translation==s.Root&&
                    Vector3.DistanceSquared(SceneDb.CamPos[v.Camera.Index],v.CamPos)<=.000001f)
                {
                    CameraEnvelope? clear=resolved.LocalEvidenceLost?null:resolved.Window.ClearReference;
                    if(clear is { } r&&(!r.TryBridgeBounds(envelope,out var travel,out _,out _,out _)||
                        travel.LengthSquared()>1f))clear=null;
                    _wallEye=new(s.Player,s.Area,s.ActorId,s.AreaId,s.Scene,s.Body,s.Camera,s.Root,pose,
                        DbAnim.AttachmentRevision,now,SceneDb.CamPos[v.Camera.Index],SceneDb.CamRot[v.Camera.Index],
                        SceneDb.CamViewAngle[v.Camera.Index],envelope,clear);
                }
                // Replay is isolated from all published witnesses.
                try
                {
                    var replayOwner=new EyeReplayOwner(identity,s.Camera.Value,s.Body.Value);
                    trial=Replay.Observe(replayOwner,frame.Index,now,resolved);
                    if(Replay.NeedsSeed&&now>=_nextBridge&&history=="reference_unverified"&&
                        History.ReferenceFor(identity) is { } old&&
                        old.TryBridgeBounds(envelope,out var travelToEye,out var low,out var high,out _)&&
                        travelToEye.LengthSquared()<=16f)
                    {
                        _nextBridge=now+250;
                        _bridges++;
                        var padding=Vector3.Max(v.CamPos-low,high-v.CamPos)+new Vector3(.02f);
                        var bridge=CameraWorldGeometry.Capture(v.Scene,owner,now,envelope,s.Root,padding);
                        if(bridge!=null&&Replay.Rejoin(replayOwner,frame.Index,now,old,bridge))_rejoined++;
                    }
                }
                catch(Exception) { Replay.Gap(); }
                switch(trial.Kind)
                {
                    case EyeConstraint.Limited: _limited++; break;
                    case EyeConstraint.Desired: _desired++; break;
                    case EyeConstraint.Unknown: _unknown++; break;
                    default: _blocked++; break;
                }
                EmbeddedHostDriveTrace.NoteCoordinatedGeometry(s.Player,s.Area,s.Scene,s.Body,s.Root,frame.Index,envelope);
                return;
            }
        }
        catch (Exception ex) { status=ex.GetType().Name; }
        finally
        {
            if (status=="published") _published++;
            else { _rejected++; History.Gap(); Replay.Gap(); Volatile.Write(ref _sample,null); }
            if (now >= _nextLog)
            {
                _nextLog=now+1000; _lastStatus=status; _lastHistory=history;
                string candidate=trial.Kind is EyeConstraint.Desired or EyeConstraint.Limited?
                    FormattableString.Invariant($"{trial.Position}"):"none";
                s.Log.Info($"[wcs-eye-replay] frame={frame.Index} result={trial.Kind} candidate={candidate} work={trial.Work} limited={_limited} desired={_desired} blocked={_blocked} unknown={_unknown} bridges={_bridges} rejoined={_rejoined}");
                s.Log.Info(FormattableString.Invariant($"[wcs-motion-view] frame={frame.Index} epoch={_epoch} status={status} history={history} reference_frame={referenceFrame} local_contacts={contacts} local_evidence_lost={evidenceLost} published={_published} rejected={_rejected} root={s.Root} eye={s.Eye} capture_us={(Stopwatch.GetTimestamp()-start)*1000000d/Stopwatch.Frequency:F1}"));
            }
        }
    }
}
#endif
