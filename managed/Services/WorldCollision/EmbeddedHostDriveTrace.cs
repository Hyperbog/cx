#if CX_EMBEDDED_HOST_TRACE
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using CX.Engine;
using CX.Framework;
using CX.Services.Camera;
using static CX.Services.WorldCollision.PeninsulaClearancePolicy;

namespace CX.Services.WorldCollision;

/// <summary>Scopes the Peninsula review to one attested keyboard approach and its embedded host drive.</summary>
public sealed unsafe partial class EmbeddedHostDriveTrace : IExtenderService
{
    private static ExtenderLog? _log;
    private static bool _ready;
    private static long _sequence;
    private static int _lines;
    private const int LineLimit = 2048; // legacy and exceptional messages only
    private const long LeaseMs = 250;
    private static ClientArea? _area;
    [ThreadStatic] private static ClientDrive _client;
    [ThreadStatic] private static HostDrive _drive;

    private static delegate* unmanaged<nint, nint, uint> _ai;
    private static delegate* unmanaged<nint, int, uint> _update;
    private static delegate* unmanaged<nint, float, float, float, float, float, float, int, int> _line;
    private static delegate* unmanaged<nint, Vector3*, float, nint, int, Vector3*, int> _recover;
    private static delegate* unmanaged<nint, Vector3*, byte, byte, int> _walk;
#if CX_EMBEDDED_HOST_CLEARANCE || CX_CAMERA_MOTION_REVIEW
    private static TestDirectLineFn _clientLine;
    [ThreadStatic] private static bool _selectingPrediction;
#endif

#if CX_CAMERA_MOTION_REVIEW
    private sealed record ClientArea(uint Id,long Tick,uint ActorId,CameraMotionReview.Sample? Motion,DriveInputAssociation Input,int Thread,bool FilteredStop,long ControllerEpoch,long StopToken,long Schedule,ReleaseWallGuard.Observation? Inventory);
    internal readonly record struct ClientDrive(nint Actor,nint Area,CameraMotionReview.Sample? Motion,DriveInputAssociation Input);
    private readonly record struct HostDrive(nint Actor,nint Area,long Sequence,CameraMotionReview.Sample? Motion,DriveInputAssociation Input,ReleaseStopScope Stop,
        ClientArea Local,nint Action,nint Controller);
    private static long _inputSerial;
    private static int _auditRows;
    private const int AuditLimit=1024;
    [ThreadStatic] private static NativeDriveCallScope _nested;

    // Separate budget from old host trace, with no effect on decisions.
    private static bool AuditAvailable=>Volatile.Read(ref _auditRows)<AuditLimit;
    private static void Audit(string detail)
    {
        try
        {
            if(Interlocked.Increment(ref _auditRows)<=AuditLimit)
                _log?.Info(FormattableString.Invariant($"[wcs-native-order] tick={System.Diagnostics.Stopwatch.GetTimestamp()} thread={Environment.CurrentManagedThreadId} {detail}"));
        }
        catch(Exception) { /* Observer only. */ }
    }

    internal static void NoteClientReturn(long before,long after)
    {
        TraceReturn(before!=after);
        SampleCoordinatedClient();
        if(_client.Input.Serial>0&&AuditAvailable)
            Audit($"event=client_return input={_client.Input.Serial} send_before={before} send_after={after}");
    }
    internal static bool ReviewReady => _ready && SinglePlayer();
#else
    private sealed record ClientArea(uint Id, long Tick);
    internal readonly record struct ClientDrive(nint Actor, nint Area);
    private readonly record struct HostDrive(nint Actor, nint Area, long Sequence);
#endif

    public void Initialize(ExtenderLog log, HookService hooks)
    {
        _log = log;
        if (!EmbeddedDriveWindows.Bind(log))
        {
            log.Info("[wcs-host] disabled native verification failed");
            return;
        }
        _ai = (delegate* unmanaged<nint, nint, uint>)hooks.InstallAt(EmbeddedDriveWindows.AiDrive,
            (nint)(delegate* unmanaged<nint, nint, uint>)&OnAiDrive, "WCS host AIActionDrive");
        _update = (delegate* unmanaged<nint, int, uint>)hooks.InstallAt(EmbeddedDriveWindows.DriveUpdate,
            (nint)(delegate* unmanaged<nint, int, uint>)&OnDriveUpdate, "WCS host DriveUpdateLocation");
        _line = (delegate* unmanaged<nint, float, float, float, float, float, float, int, int>)hooks.InstallAt(
            EmbeddedDriveWindows.DirectLine,
            (nint)(delegate* unmanaged<nint, float, float, float, float, float, float, int, int>)&OnDirectLine,
            "WCS host TestDirectLine");
        _recover = (delegate* unmanaged<nint, Vector3*, float, nint, int, Vector3*, int>)hooks.InstallAt(
            EmbeddedDriveWindows.SafeLocation,
            (nint)(delegate* unmanaged<nint, Vector3*, float, nint, int, Vector3*, int>)&OnRecover,
            "WCS host ComputeSafeLocation");
        _walk = (delegate* unmanaged<nint, Vector3*, byte, byte, int>)hooks.InstallAt(EmbeddedDriveWindows.PredictWalk,
            (nint)(delegate* unmanaged<nint, Vector3*, byte, byte, int>)&OnPredictWalk, "WCS client ClientSideWalkCommand");
        _ready = _ai != null && _update != null && _line != null && _recover != null && _walk != null;
#if CX_EMBEDDED_HOST_CLEARANCE
        _clientLine = hooks.InstallTestDirectLine(&OnClientLine);
        _ready &= _clientLine != null;
        log.Info(_ready ? "[wcs-host] enabled clearance-review" : "[wcs-host] disabled a hook failed preparation");
#elif CX_CAMERA_MOTION_REVIEW
        _clientLine = hooks.InstallTestDirectLine(&OnClientLine);
        _ready &= _clientLine != null;
        log.Info(_ready ? "[wcs-motion] enabled observe-only; native decisions unchanged" : "[wcs-motion] disabled hook preparation failed");
        if(_ready){InstallLifetime(log,hooks);InstallReleaseStop(log,hooks);InstallCbms(log,hooks);InstallRc3HostStep(log,hooks);}
#else
        log.Info(_ready ? "[wcs-host] enabled observe-only" : "[wcs-host] disabled a hook failed preparation");
#endif
    }

    internal static ClientLease BeginClient(nint player, nint areaPtr,bool held=false,bool releaseGrace=false,bool filteredStop=false,GroundInputChoice? legacyInput=null)
    {
        ClientDrive previous = _client;
        _client = default;
        if (!_ready || _log == null) return new(previous);
#if CX_CAMERA_MOTION_REVIEW
        ReleaseWallGuard.RevokeRc3Window();
        _rc3Prediction=default;
        if (player == 0 || areaPtr == 0 || !SinglePlayer() || new CNWCObject(player).AreaPtr != areaPtr)
        {
            Volatile.Write(ref _area,null);
            WatchLifetime(0,0,false);
            RevokeCoordinated();
            // An idle keyboard step revokes movement ownership, not the
            // verified camera pose. The publisher invalidates missing views.
            if (player != 0) CameraMotionReview.Invalidate();
            return new(previous);
        }
        uint actorId = new CNWCObject(player).Id, areaId = new CNWCArea(areaPtr).Id;
        var motion = CameraMotionReview.Current(player,areaPtr,actorId,areaId);
        var input=new DriveInputAssociation(Interlocked.Increment(ref _inputSerial),held,releaseGrace);
        var inventory=_rc3Ready&&input.Active&&Rc3ClientSchedule>0?
            ReleaseWallGuard.ObserveInput(player,areaPtr,actorId,areaId):null;
        Volatile.Write(ref _area,new ClientArea(areaId,Environment.TickCount64,actorId,motion,input,Environment.CurrentManagedThreadId,filteredStop&&!held,StableControllerEpoch(),CameraDriveService.M11StopToken,Rc3ClientSchedule,inventory));
        _client = new(player,areaPtr,motion,input);
        TraceDecision(input.Serial,player,legacyInput);
        WatchLifetime(player,areaPtr,input.Active,input.ReleaseGrace);
        PublishRc3ClientWindow();
        BeginCoordinated(player,areaPtr,actorId,areaId,input,filteredStop,legacyInput);
        if(AuditAvailable)Audit($"event=client_begin input={input.Serial} actor={actorId:x8} area={areaId:x8} held={held} grace={releaseGrace} active={input.Active}");
#else
        if (player == 0 || areaPtr == 0 || !SinglePlayer() || !PeninsulaClearance.TryAttest(player, _log, requireNearbyDesired: false,
                out CNWCArea attestedArea, out _, out _) || attestedArea.Ptr != areaPtr)
        {
            Volatile.Write(ref _area, null);
            return new(previous);
        }
        var old = Volatile.Read(ref _area);
        long now = Environment.TickCount64;
        uint area = attestedArea.Id;
        if (old == null || old.Id != area || now - old.Tick >= LeaseMs / 2)
            Volatile.Write(ref _area, new(area, now));
        _client = new(player, areaPtr);
#endif
        return new(previous);
    }

    private static bool SinglePlayer()
    {
        nint server = EmbeddedDriveWindows.Server;
        return server != 0 && EmbeddedDriveWindows.IsMultiplayer(server) == 0;
    }

    internal readonly struct ClientLease(ClientDrive previous) : IDisposable
    {
        public void Dispose() => _client = previous;
    }

    [UnmanagedCallersOnly]
    private static uint OnAiDrive(nint actor, nint action)
    {
        var old = _drive;
        _drive = default;
#if CX_CAMERA_MOTION_REVIEW
        long oldRefusal=_releaseRefusedSequence;
        _releaseRefusedSequence=0;
        var oldRc3Veto=_rc3Veto;_rc3Veto=null;
#endif
        try
        {
            var local = Volatile.Read(ref _area);
            if (!_ready || local == null || actor == 0 || action == 0 ||
                Environment.TickCount64 - local.Tick >= LeaseMs) return _ai(actor, action);
            var obj = new CNWSObject(actor);
            Vector3 root = obj.Position;
#if CX_CAMERA_MOTION_REVIEW
            // Check the local controller before logging an ID mismatch, so unrelated NPCs do not fill the trace.
#else
            if (!InTrialApproach(root)) return _ai(actor, action);
#endif
            nint server = EmbeddedDriveWindows.Server;
            if (server == 0 || EmbeddedDriveWindows.IsMultiplayer(server) != 0) return _ai(actor, action);
            nint controller = EmbeddedDriveWindows.FindController(server, obj.Id);
            if (controller == 0 || EmbeddedDriveWindows.GetPlayerObject(controller) != actor) return _ai(actor, action);
#if CX_CAMERA_MOTION_REVIEW
            if (!MatchesArea(obj.Id,local.ActorId,ImageNames.ServerIdBit))
            {
                if (CanLog) Write($"event=actor_mismatch host={obj.Id:x8} client={local.ActorId:x8}");
                return _ai(actor,action);
            }
#endif
            nint area = EmbeddedDriveWindows.GetObjectArea(actor);
            if (area == 0) return _ai(actor, action);

            uint hostArea = new CNWSArea(area).Id;
            long seq = Interlocked.Increment(ref _sequence);
            if (!MatchesArea(hostArea, local.Id, ImageNames.ServerIdBit))
            {
                if (CanLog) Write(FormattableString.Invariant($"n={seq} event=area_mismatch host={hostArea:x8} client={local.Id:x8}"));
                return _ai(actor, action);
            }
#if CX_CAMERA_MOTION_REVIEW
            _drive = new(actor,area,seq,local.Motion,local.Input,CaptureReleaseStop(local,actor,action,area,controller,root),local,action,controller);
            ObserveHostSequence(action,seq,local.ActorId,local.Id);
            if(AuditAvailable)Audit($"event=host_action host={seq} input_candidate={local.Input.Serial} active={local.Input.Active} actor={obj.Id:x8} area={hostArea:x8}");
#else
            _drive = new(actor, area, seq);
#endif
#if !CX_CAMERA_MOTION_REVIEW
            if (CanLog) Write(FormattableString.Invariant($"n={seq} event=host_begin area={hostArea:x8} actor={obj.Id:x8} root={root}"));
#endif
#if CX_CAMERA_MOTION_REVIEW
            var drain=CaptureDrainHost(local);
            uint drainActorId=obj.Id;
#endif
            uint result = _ai(actor, action);
#if CX_CAMERA_MOTION_REVIEW
            if(_releaseRefusedSequence==seq)PublishReleaseCompletion(local,actor,area,controller,seq,result,root);
            CompleteRc3Refusal(_drive,result,root);
            ObserveDrainHost(drain,actor,area,controller,drainActorId,hostArea,seq,result,root);
#endif
#if !CX_CAMERA_MOTION_REVIEW
            if (CanLog) Write(FormattableString.Invariant($"n={seq} event=host_end result={result} root={obj.Position}"));
#endif
            return result;
        }
        finally
        {
            _drive=old;
#if CX_CAMERA_MOTION_REVIEW
            _releaseRefusedSequence=oldRefusal;
            _rc3Veto=oldRc3Veto;
#endif
        }
    }

    [UnmanagedCallersOnly]
    private static uint OnDriveUpdate(nint actor, int gait)
    {
#if CX_CAMERA_MOTION_REVIEW
        // Suppress an outer prospective scope even on an unscoped recursive update.
        var previous=_rc3Step;_rc3Step=null;
        try{return DriveUpdateCore(actor,gait);}
        finally{_rc3Step=previous;}
#else
        return DriveUpdateCore(actor,gait);
#endif
    }

    private static uint DriveUpdateCore(nint actor,int gait)
    {
        var scope = _drive;
        if (actor == 0 || actor != scope.Actor) return _update(actor, gait);
        var obj = new CNWSObject(actor);
        Vector3 start = obj.Position;
#if CX_CAMERA_MOTION_REVIEW
        // Every ordinary update needs its own nested veto and readback.
        // A second update cannot inherit an earlier refusal in the same AI action.
        _rc3Veto=null;
        if(TryRefuseReleaseStop(scope,actor,start))return EmbeddedDriveWindows.DriveRefused;
#endif
#if CX_EMBEDDED_HOST_CLEARANCE
        var path = new CNWSCreature(actor).DrivePath;
        if (!path.IsNull && path.WaypointComponents == 2 && path.Waypoints != 0)
        {
            Vector2 goal = *(Vector2*)path.Waypoints;
            if (BlocksHostLine(scope.Area, start, new(start.X, start.Y), goal))
            {
                EmbeddedDriveWindows.RetirePath(actor, path.Sequence);
                if (CanLog) Write(FormattableString.Invariant($"n={scope.Sequence} event=active_leg_refused root={start} goal={goal}"));
                return EmbeddedDriveWindows.DriveRefused;
            }
        }
#elif CX_CAMERA_MOTION_REVIEW
        var path = new CNWSCreature(actor).DrivePath;
        if (!path.IsNull && path.WaypointComponents == 2 && path.Waypoints != 0)
        {
            Vector2 goal = *(Vector2*)path.Waypoints;
            Observe(scope.Motion,"host_active_leg_xy_root_z",scope.Sequence,start,start,new(goal,start.Z),-1);
        }
#endif
#if CX_CONTACT_CAPTURE && CX_CAMERA_MOTION_REVIEW
        // Read-only association, not proof of a matching client command.
        int beforeSequence=path.IsNull?0:path.Sequence;
        nint beforePath=path.IsNull?0:path.Ptr;
        int beforeComponents=path.IsNull?0:path.WaypointComponents;
#endif
        uint result;
#if CX_CAMERA_MOTION_REVIEW
        var previousNested=_nested;
        _nested=AuditAvailable?new NativeDriveCallScope { HostSerial=scope.Sequence,ClientSerial=scope.Input.Serial,
            Area=scope.Area,Path=beforePath }:default;
        if(_nested.HostSerial>0)Audit($"event=host_update_enter host={scope.Sequence} input_candidate={scope.Input.Serial} path={beforePath:x} sequence={beforeSequence} gait={gait}");
#endif
#if CX_CAMERA_MOTION_REVIEW
        _rc3Step=CaptureRc3Step(scope,actor,start);
        var predictionReview=BeginPredictionReview(_rc3Step);
#endif
        // Preserve the legacy scope suppression. The independent prospective
        // scope is valid only for this synchronous native update.
        _drive = default;
        try { result = _update(actor, gait); }
        finally
        {
            _drive = scope;
#if CX_CAMERA_MOTION_REVIEW
            _rc3Step=null;
            var completed=_nested;
            _nested=previousNested;
            if(completed.HostSerial>0&&AuditAvailable)
                Audit($"event=host_update_leave host={completed.HostSerial} input_candidate={completed.ClientSerial} nested_calls={completed.Calls} truncated={completed.Calls>NativeDriveCallScope.DetailLimit}");
#endif
        }
        Vector3 end = obj.Position;
#if CX_CAMERA_MOTION_REVIEW
        FinishPredictionReview(predictionReview,scope,start,end,result);
        if(_rc3Veto is { } veto)
        {
            _rc3Veto=veto.ConfirmUpdate(scope.Sequence,result,EmbeddedDriveWindows.DriveRefused,start,end);
            Rc3Count(_rc3Veto!=null?Rc3Metric.UpdateConfirmed:Rc3Metric.UpdateUnconfirmed);
        }
#endif
#if CX_CONTACT_CAPTURE && CX_CAMERA_MOTION_REVIEW
        // Include zero-displacement returns. Do not dereference the old path
        // after the call; reacquire it only while controller/area still match.
        try
        {
            nint server=EmbeddedDriveWindows.Server;
            if(CanLog&&server!=0&&EmbeddedDriveWindows.IsMultiplayer(server)==0)
            {
                nint controller=EmbeddedDriveWindows.FindController(server,obj.Id);
                if(controller!=0&&EmbeddedDriveWindows.GetPlayerObject(controller)==actor&&
                    EmbeddedDriveWindows.GetObjectArea(actor)==scope.Area)
                {
                    var afterPath=new CNWSCreature(actor).DrivePath;
                    Write(FormattableString.Invariant($"event=host_boundary n={scope.Sequence} actor={obj.Id:x8} result={result} from={start} to={end} path_before={beforePath:x} path_after={(afterPath.IsNull?0:afterPath.Ptr):x} sequence_before={beforeSequence} sequence_after={(afterPath.IsNull?0:afterPath.Sequence)} components_before={beforeComponents} components_after={(afterPath.IsNull?0:afterPath.WaypointComponents)}"));
                }
            }
        }
        catch(Exception) { /* Optional observation only. */ }
#endif
#if CX_CAMERA_MOTION_REVIEW
        if (start!=end) Observe(scope.Motion,"host_step",scope.Sequence,start,start,end,(long)result);
#else
        if (CanLog) Write(FormattableString.Invariant($"n={scope.Sequence} event=host_step result={result} from={start} to={end} overlap={BlocksCandidate(start, start, end)}"));
#endif
        return result;
    }

    [UnmanagedCallersOnly]
    private static int OnDirectLine(nint area, float x, float y, float endX, float endY, float space, float height, int flags)
    {
        var scope = _drive;
        int result;
        _drive = default;
#if CX_CAMERA_MOTION_REVIEW
        int order=_nested.Begin(area);
        long nestedHost=_nested.HostSerial;
        long entered=order==0?0:System.Diagnostics.Stopwatch.GetTimestamp();
#endif
        try { result = _line(area, x, y, endX, endY, space, height, flags); }
        finally { _drive = scope; }
#if CX_CAMERA_MOTION_REVIEW
        if(order!=0&&AuditAvailable)
            Audit(FormattableString.Invariant($"event=nested_line host={nestedHost} order={order} entered={entered} from=({x:R},{y:R}) to=({endX:R},{endY:R}) space={space:R} height={height:R} flags={flags} native={result}"));
#endif
        if (area == 0 || area != scope.Area) return result;
        int accepted = result;
#if CX_EMBEDDED_HOST_CLEARANCE
        var path = new CNWSCreature(scope.Actor).DrivePath;
        if (result == 1 && !path.IsNull && new CNWSArea(area).DrivePath == path.Ptr &&
            BlocksHostLine(area, new CNWSObject(scope.Actor).Position, new(x, y), new(endX, endY))) accepted = 0;
#endif
#if CX_CAMERA_MOTION_REVIEW
        Vector3 root = new CNWSObject(scope.Actor).Position;
        Observe(scope.Motion,"host_line_xy_root_z",scope.Sequence,root,new(x,y,root.Z),new(endX,endY,root.Z),result);
#else
        if (CanLog) Write(FormattableString.Invariant($"n={scope.Sequence} event=host_line start=({x:R},{y:R}) end=({endX:R},{endY:R}) space={space:R} height={height:R} flags={flags} result={result} accepted={accepted}"));
#endif
        return accepted;
    }

    [UnmanagedCallersOnly]
    private static int OnRecover(nint area, Vector3* requested, float radius, nint path, int straight, Vector3* recovered)
    {
        var scope = _drive;
        if (area == 0 || area != scope.Area || requested == null || recovered == null)
        {
#if CX_CAMERA_MOTION_REVIEW
            int order=_nested.Begin(area);
            long host=_nested.HostSerial;
            nint observedPath=_nested.Path;
            long entered=order==0?0:System.Diagnostics.Stopwatch.GetTimestamp();
            int native=_recover(area,requested,radius,path,straight,recovered);
            // No extra native dereferences on the unscoped path.
            if(order!=0&&AuditAvailable)
                Audit(FormattableString.Invariant($"event=nested_recover host={host} order={order} entered={entered} path={path:x} sampled_path={observedPath:x} path_match={path!=0&&path==observedPath} radius={radius:R} straight={straight} native={native}"));
            return native;
#else
            return _recover(area, requested, radius, path, straight, recovered);
#endif
        }
        Vector3 root = new CNWSObject(scope.Actor).Position;
        Vector3 input = *requested;
        int result;
        _drive = default;
        try { result = _recover(area, requested, radius, path, straight, recovered); }
        finally { _drive = scope; }
        if (result == 0)
        {
            if (CanLog) Write(FormattableString.Invariant($"n={scope.Sequence} event=host_recovery result=0 root={root} request={input}"));
        }
        else
        {
            Vector3 end = *recovered;
#if CX_CAMERA_MOTION_REVIEW
            Observe(scope.Motion,"host_recovery",scope.Sequence,root,root,end,result);
#else
            bool overlap = BlocksCandidate(root, root, end);
            int accepted = result;
#if CX_EMBEDDED_HOST_CLEARANCE
            if (overlap && path == new CNWSCreature(scope.Actor).DrivePath.Ptr) accepted = 0;
#endif
            if (CanLog) Write(FormattableString.Invariant($"n={scope.Sequence} event=host_recovery result={result} root={root} request={input} end={end} overlap={overlap} accepted={accepted}"));
            return accepted;
#endif
        }
        return result;
    }

    [UnmanagedCallersOnly]
    private static int OnPredictWalk(nint actor, Vector3* endpoint, byte flags, byte drive)
    {
        if (actor == 0 || actor != _client.Actor || endpoint == null || drive != 2) return _walk(actor, endpoint, flags, drive);
        Vector3 root = new CNWCObject(actor).Position;
        Vector3 desired = new CNWCCreature(actor).DesiredPos;
        Vector3 request = *endpoint;
        Vector3 submitted = request;
        int result;
#if CX_EMBEDDED_HOST_CLEARANCE
        submitted = LimitPrediction(root, desired, request);
        Vector3 candidate = submitted;
        bool selecting = _selectingPrediction;
        _selectingPrediction = true;
        try { result = _walk(actor, &candidate, flags, drive); }
        finally { _selectingPrediction = selecting; }
        if (result == 1) *endpoint = candidate;
#elif CX_CAMERA_MOTION_REVIEW
        Observe(_client.Motion,"client_request",0,root,desired,request,-1);
        bool selecting = _selectingPrediction;
        bool capture=BeginReleasePrediction(actor,selecting);
        _selectingPrediction = true;
        try
        {
            result = _walk(actor,endpoint,flags,drive);
            if(capture)FinishReleasePrediction(actor,result);
        }
        finally
        {
            if(capture)_releasePredicting=false;
            _selectingPrediction=selecting;
        }
#else
        result = _walk(actor, endpoint, flags, drive);
#endif
        Vector3 chosen = result == 1 ? *endpoint : request;
#if CX_CAMERA_MOTION_REVIEW
        Observe(_client.Motion,"client_chosen",0,root,desired,chosen,result);
        if(AuditAvailable)Audit(FormattableString.Invariant($"event=client_prediction input={_client.Input.Serial} active={_client.Input.Active} request={request} chosen={chosen} native={result}"));
#else
        if (CanLog) Write(FormattableString.Invariant($"event=client_walk actor={new CNWCObject(actor).Id:x8} root={root} desired={desired} request={request} submitted={submitted} chosen={chosen} flags={flags} drive={drive} result={result} overlap={BlocksCandidate(root, desired, chosen)}"));
#endif
        return result;
    }

#if CX_CAMERA_MOTION_REVIEW
    // Native candidate selection is the authority for choosing an alternate
    // route. A positive, physical-face witness can remove one native-clear
    // candidate; it never approves a native refusal or invents a waypoint.
    private static bool RefuseWallRoute(nint area,nint actor,Vector3 from,Vector3 end,float height)
    {
        if(!WallGuardReady||!_client.Input.Active||actor!=_client.Actor||area!=_client.Area||
            !CameraDriveService.M11KeyboardPath(actor,area,out bool stopped)||stopped||
            JumpPositionService.AirborneFor(actor))return false;
        try
        {
            var obj=new CNWCObject(actor);var c=new CNWCCreature(actor);
            var a=new CNWCArea(area);var path=c.Pathfind;
            uint id=obj.Id,areaId=a.Id;
            Vector3 root=obj.Position,desired=c.DesiredPos;
            if(path.IsNull||obj.AreaPtr!=area||c.PathFromServer!=0||c.CorrectionMs!=0||
                !GroundInputPolicy.ValidOrigins(root,desired)||root.Z!=desired.Z||
                (from!=root&&from!=desired)||end.Z!=from.Z||!FiniteWallFace.Finite(end)||
                !float.IsFinite(height)||height<=0||path.SpaceArgs[1]!=height)return false;
            Vector2 delta=new(end.X-from.X,end.Y-from.Y);float length=delta.Length();
            if(!float.IsFinite(length)||length<.001f||length>1.25f)return false;
            bool Current()=>CameraService.PlayerCreature()==actor&&obj.Id==id&&obj.AreaPtr==area&&
                a.Id==areaId&&c.Pathfind.Ptr==path.Ptr&&path.SpaceArgs[1]==height&&
                c.PathFromServer==0&&c.CorrectionMs==0&&obj.Position==root&&c.DesiredPos==desired&&
                _client.Actor==actor&&_client.Area==area&&_client.Input.Active&&
                CameraDriveService.M11KeyboardPath(actor,area,out bool stop)&&!stop&&
                !JumpPositionService.AirborneFor(actor);
            if(!Current()||!ReleaseWallGuard.TryFind(actor,area,root,desired,delta/length,
                length,height,_log,out var wall,routeSelection:true))return false;
            // Call the original native line function with zero creature
            // radius/check. These are wall corroboration queries, not paths.
            int Probe(Vector3 start,Vector3 finish)
            {
                Vec3 x=new(){X=start.X,Y=start.Y,Z=start.Z};
                Vec3 y=new(){X=finish.X,Y=finish.Y,Z=finish.Z};
                return _clientLine(area,actor,VectorArg.Of(&x),VectorArg.Of(&y),0,height,0);
            }
            bool Live()=>Current()&&ReleaseWallGuard.Current(wall);
            if(!Live())return false;
            int near=Probe(root,wall.Bracket.Near);
            if(near!=1||!Live())return false;
            int far=Probe(root,wall.Bracket.Beyond);
            if(far!=0||!Live())return false;
            if(root!=desired)
            {
                near=Probe(desired,wall.Bracket.DesiredNear);
                if(near!=1||!Live())return false;
                far=Probe(desired,wall.Bracket.DesiredBeyond);
                if(far!=0||!Live())return false;
            }
            ReleaseWallGuard.NoteStop(wall);
            return true;
        }
        catch(Exception){return false;}
    }
#endif

#if CX_EMBEDDED_HOST_CLEARANCE || CX_CAMERA_MOTION_REVIEW
    [UnmanagedCallersOnly]
    private static int OnClientLine(nint area, nint actor, VectorArg from, VectorArg to, float space, float height, int flags)
    {
        if (!_selectingPrediction || actor != _client.Actor || area != _client.Area)
            return _clientLine(area, actor, from, to, space, height, flags);
        Vec3 start = from.Value, end = to.Value;
        int result;
        _selectingPrediction = false;
        try { result = _clientLine(area, actor, from, to, space, height, flags); }
        finally { _selectingPrediction = true; }
#if CX_CAMERA_MOTION_REVIEW
        Vector3 a=new(start.X,start.Y,start.Z),b=new(end.X,end.Y,end.Z);
        Observe(_client.Motion,"client_line",0,new CNWCObject(actor).Position,a,b,result);
        if(result==1)
        {
            _selectingPrediction=false;
            try { if(RefuseWallRoute(area,actor,a,b,height))return 0; }
            finally { _selectingPrediction=true; }
        }
        return result;
#else
        if (result != 1) return result;
        return BlocksCandidate(new CNWCObject(actor).Position, new(start.X, start.Y, start.Z), new(end.X, end.Y, end.Z)) ? 0 : result;
#endif
    }
#endif

#if CX_CAMERA_MOTION_REVIEW
    private static readonly string[] MotionPhases=["client_request","client_chosen","client_line",
        "host_line_xy_root_z","host_active_leg_xy_root_z","host_step","host_recovery"];
    private static readonly CameraMotionStatistics[] MotionStats=Array.ConvertAll(MotionPhases,
        static _=>new CameraMotionStatistics());

    internal static void FlushMotionStatistics(long now)
    {
        for(int i=0;i<MotionStats.Length;i++)
            if(MotionStats[i].Flush(now) is { } summary)
                _log?.Info($"[wcs-motion-summary] phase={MotionPhases[i]} {summary}");
    }

    private static void Observe(CameraMotionReview.Sample? sample,string phase,long seq,
        Vector3 actual,Vector3 start,Vector3 end,long native)
    {
        int i=Array.IndexOf(MotionPhases,phase);
        if(i<0) return;
        var stats=MotionStats[i];
        long now=Environment.TickCount64;
        try
        {
            long t=System.Diagnostics.Stopwatch.GetTimestamp();
            var r=CameraMotionReview.Decide(sample,actual,start,end);
            double us=(System.Diagnostics.Stopwatch.GetTimestamp()-t)*1000000d/System.Diagnostics.Stopwatch.Frequency;
            if(stats.Record(now,sample?.Frame??-1,sample?.Owner.Epoch??0,native,actual,start,end,r,us) is { } summary)
                _log?.Info($"[wcs-motion-summary] phase={phase} n={seq} {summary}");
        }
        catch(Exception ex)
        {
            if(stats.Error(now) is { } summary)
                _log?.Info($"[wcs-motion-summary] phase={phase} error={ex.GetType().Name} {summary}");
        }
    }
#endif

#if CX_EMBEDDED_HOST_CLEARANCE
    private static bool BlocksHostLine(nint area, Vector3 root, Vector2 start, Vector2 end)
    {
        if (!BlocksCandidate(root, new(start, root.Z), new(end, root.Z))) return false;
        Vector3 floorStart = new(start, 0f), floorEnd = new(end, 0f);
        floorStart.Z = EmbeddedDriveWindows.ComputeHeight(area, &floorStart);
        floorEnd.Z = EmbeddedDriveWindows.ComputeHeight(area, &floorEnd);
        return BlocksCandidate(root, floorStart, floorEnd);
    }
#endif

    private static bool CanLog => Volatile.Read(ref _lines) <= LineLimit;

    private static void Write(string detail)
    {
        int row = Interlocked.Increment(ref _lines);
        if (row <= LineLimit)
            _log?.Info($"[wcs-host] row={row} tick_ms={Environment.TickCount64} {detail}");
        else if (row == LineLimit + 1)
            _log?.Info("[wcs-host] capture limit reached");
    }
}
#endif
