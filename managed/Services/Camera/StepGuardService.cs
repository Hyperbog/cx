// BEGIN FIX14D-J4 PUBLICATION NOTES -- comments only; original source follows unchanged.
// MODULE: managed/Services/Camera/StepGuardService.cs
// PURPOSE: Native movement/position observer
// SOURCE: validated local NWNCX checkpoint with Fix14D J4 extensions.
// DEPENDENCY: must compile as part of the matching full NWNCX project;
//             source overlay alone is not an independent executable.
//
// DESIGN / SAFETY INVARIANTS:
//   D5 records pre/post WalkUpdateLocation position changes while leaving the
//   StepGuard correction decision untouched. A native drive flag by itself
//   does not prove displacement.
//
// Provenance: base commit b4b43a54ed68, local mod
// checkpoint 2470f0d27be0, subsequent C3C/D1-D5/R3/J4 overlays.
// This header is explanatory only. The code from the source checkout
// appears byte-for-byte below it after newline/BOM normalization.
// END FIX14D-J4 PUBLICATION NOTES

using System;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using CX.Engine;
using CX.Framework;
using CX.Services.Anim;
#if CX_CONTACT_CAPTURE
using CX.Services.WorldCollision;
#endif

namespace CX.Services.Camera;

/// <summary>
/// Client step guard: chains <c>CNWCCreature::WalkUpdateLocation</c>, the per-frame walk step, for the player
/// creature alone -- the desired position is snapshotted, the engine steps it, and the step is re-run through the
/// engine's own door-aware swept test, <c>CNWCArea::TestDirectLine</c> with closed doors solid. A refused step puts
/// the desired position and the model back, so no packet claims the far side of a closed door. Hot, no allocation.
/// </summary>
public sealed unsafe class StepGuardService : IExtenderService
{
    private static ExtenderLog? _log;
    private static WalkUpdateLocationFn* _next;
    private static TestDirectLineFn _testLine;
    private static readonly IntPtr _appMgr = Native.Sym(SymbolMap.AppManager);

    /// <summary>The update handler snaps rather than lerps from 4 m; a desired-position jump past it is not a step.</summary>
    private const float MaxStep = 4f;
    /// <summary>TestDirectLine's bCheckCreatures: doors are always solid to it; creatures in the way are not a wall.</summary>
    private const int NoCreatures = 0;
    // CX's wall/door guard uses zero radius; retain personal space for creature-inclusive sweeps.
    private const float LineRadius = 0f;
    private static long _nextStepSample;

    private static bool _live, _probeOk;
    private static int _steps, _walkRefusals, _driveRefusals;
    // Player-only guard rollback serial: sampled around the existing walk chain.
    internal static int RefusalSerial => unchecked(_walkRefusals + _driveRefusals);
    private const int M11CheckCreatures = 1;
    private const float M11ProbeDistance = 0.10f;
    private static int _m11LogEntries;

    private static bool M11Finite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static GroundProbe M11Line(IntPtr creature, CNWCArea area, CPathfindInformation path,
                                Vector3 from, Vector3 to)
    {
        Span<float> space = path.SpaceArgs;
        if (!M11Finite(from) || !M11Finite(to) || !float.IsFinite(space[0]) ||
            !float.IsFinite(space[1]) || space[0] < 0f || space[1] < 0f)
        {
#if CX_CONTACT_CAPTURE
            NativeContactTrace.Note("invalid_probe_no_query");
#endif
            return GroundProbe.Unknown;
        }
        int native=TestStep(area,creature,from,to,space[0],space[1],M11CheckCreatures);
        return GroundInputPolicy.Combine(native,native);
    }

    // Preflight the requested native movement, not the camera. Fail open
    // when the native walk hook/layout has not established its prerequisites.
    internal static bool M11CanTravel(IntPtr creature, Vector2 direction, bool allowSlide = false)
    {
        if (!_probeOk || creature == IntPtr.Zero || !float.IsFinite(direction.X) ||
            !float.IsFinite(direction.Y)) return true;
        IntPtr module = CameraService.Module();
        CNWCArea area = module == IntPtr.Zero ? default : new CNWCModule(module).CurrentArea;
        CPathfindInformation path = new CNWCCreature(creature).Pathfind;
        if (area.IsNull || path.IsNull) return true;
        Vector3 from = new CNWCObject(creature).Position;
        var sweep = new GroundSweep(creature, area, path, from);
        Vector2 wish = direction * M11ProbeDistance;
#if CX_CONTACT_CAPTURE
        using var capture = NativeContactTrace.Begin(new CNWCCreature(creature), area, "keyboard_preflight", true, new Vector3(wish, 0f));
#endif
        var verdict=sweep.Probe(wish);
        bool allowed=verdict!=GroundProbe.Blocked;
        if(!allowed&&allowSlide)
            allowed=!GroundSlide.TryResolveBlocked(wish,sweep,out var move)||move!=Vector2.Zero;
#if CX_CONTACT_CAPTURE
        NativeContactTrace.Note(allowed ? "preflight_allowed" : "preflight_refused");
#endif
        return allowed;
    }

#if CX_CLEARANCE_PREVIEW
    internal static bool PreviewBlocks(IntPtr player, Vector2 wish)
    {
        if (!_probeOk || _log == null) return false;
        return PeninsulaClearance.Filter(player, wish, _log);
    }

    internal static float PreviewLookAhead(CNWCCreature creature, CNWCObject actor) =>
        WalkProbeDistance(Gait.Rate(actor.Animation, creature), creature.SpecialWalk, actor.StepMs);

    internal static bool PreviewBoundary(CNWCArea area, IntPtr player, float x, float height,
        out int clear, out int cross)
    {
        clear = cross = -1;
        if (!_probeOk || !float.IsFinite(height) || MathF.Abs(height - 2f) > .01f) return false;
        const float y = PeninsulaClearancePolicy.FaceY, z = PeninsulaClearancePolicy.FloorZ;
        Vector3 start = new(x, y + .8f, z);
        clear = TestStep(area, player, start, new(x, y + .22f, z), 0f, height, NoCreatures);
        if (clear != 1) return false;
        cross = TestStep(area, player, start, new(x, y - .05f, z), 0f, height, NoCreatures);
        return cross == 0;
    }
#endif

    // Native preflight of the exact input heading, not a rendered sphere
    // or a different clear tangent. Unsupported observations pass input
    // through; they cannot manufacture a stop or a new movement permit.
#if CX_CAMERA_MOTION_REVIEW
    internal static GroundProbe M11ProbeInput(IntPtr creature,Vector2 direction,ref GroundProbeScope? scope,out ReleaseWallGuard.Candidate? proof)
#else
    internal static GroundProbe M11ProbeInput(IntPtr creature,Vector2 direction,ref GroundProbeScope? scope)
#endif
    {
#if CX_CAMERA_MOTION_REVIEW
        proof=null;
#endif
        if(!_probeOk||creature==IntPtr.Zero||CameraService.PlayerCreature()!=creature||
            JumpPositionService.AirborneFor(creature))return GroundProbe.Unknown;
        var c=new CNWCCreature(creature);var actor=new CNWCObject(creature);
        IntPtr module=CameraService.Module();
        CNWCArea area=module==IntPtr.Zero?default:new CNWCModule(module).CurrentArea;
        var path=c.Pathfind;
        if(area.IsNull||path.IsNull||actor.AreaPtr!=area.Ptr||c.PathFromServer!=0||c.CorrectionMs!=0)
            return GroundProbe.Unknown;
        uint actorId=actor.Id,areaId=area.Id;Vector3 actual=actor.Position,desired=c.DesiredPos;
        Span<float> space=path.SpaceArgs;float radius=space[0],height=space[1];
        if(actorId==0||areaId==0||!GroundInputPolicy.ValidOrigins(actual,desired)||
            !float.IsFinite(radius)||!float.IsFinite(height)||radius<0||height<=0||
            !float.IsFinite(direction.X)||!float.IsFinite(direction.Y))return GroundProbe.Unknown;
        var observed=new GroundProbeScope(module,area.Ptr,areaId,actorId,path.Ptr,actual,desired,radius,height);
        if(!observed.Bind(ref scope))return GroundProbe.Unknown;
        Vector3 delta=new(direction*M11ProbeDistance,0);
#if CX_CONTACT_CAPTURE
        using var capture=NativeContactTrace.Begin(c,area,"keyboard_exact_preflight",true,delta);
#endif
        int a=TestStep(area,creature,actual,actual+delta,radius,height,M11CheckCreatures);
        bool Current()=>CameraService.PlayerCreature()==creature&&CameraService.Module()==module&&
            new CNWCModule(module).CurrentArea.Ptr==area.Ptr&&area.Id==areaId&&actor.Id==actorId&&
            actor.AreaPtr==area.Ptr&&c.PathFromServer==0&&c.CorrectionMs==0&&
            !JumpPositionService.AirborneFor(creature)&&actor.Position==actual&&c.DesiredPos==desired&&
            c.Pathfind.Ptr==path.Ptr&&path.SpaceArgs[0]==radius&&path.SpaceArgs[1]==height;
        if(!Current())return GroundProbe.Unknown;
        int b=actual==desired?a:TestStep(area,creature,desired,desired+delta,radius,height,M11CheckCreatures);
        if(!Current())return GroundProbe.Unknown;
        var verdict=GroundInputPolicy.Combine(a,b);
#if CX_CAMERA_MOTION_REVIEW
        // A native-clear input can gain a physical stop. A native-blocked
        // input can gain only a corroborated alternate-direction candidate,
        // never clearance or a synthetic host refusal receipt.
        bool nativeBlockedSlide=verdict==GroundProbe.Blocked&&actual==desired&&
            a==0&&b==0&&EmbeddedHostDriveTrace.Rc3SlideReady;
        if((verdict==GroundProbe.Clear||nativeBlockedSlide)&&ReleaseWallGuard.TryFind(creature,area.Ptr,actual,desired,direction,
            MathF.Min(.25f,WalkProbeDistance(Gait.Rate(actor.Animation,c),c.SpecialWalk,actor.StepMs)),
            height,_log,out var wall,clientOverlap:!nativeBlockedSlide))
        {
            int near=TestStep(area,creature,actual,wall.Bracket.Near,0,height,NoCreatures);
            if(!Current())return GroundProbe.Unknown;
            if(!ReleaseWallGuard.Current(wall))return nativeBlockedSlide?verdict:GroundProbe.Unknown;
            int far=near==1?TestStep(area,creature,actual,wall.Bracket.Beyond,0,height,NoCreatures):-1;
            if(!Current())return GroundProbe.Unknown;
            if(!ReleaseWallGuard.Current(wall))return nativeBlockedSlide?verdict:GroundProbe.Unknown;
            if(nativeBlockedSlide)
            {
                // This is the same original root and same native refusal;
                // only a distinct held component may be checked later.
                long schedule=EmbeddedHostDriveTrace.Rc3ClientSchedule;
                if(!wall.Bracket.ReliefWitness.HasValue&&Rc3SlidePolicy.NativeBlockedBracket(a,b,near,far,
                    ReleaseWallGuard.CurrentRc3Slide(wall,schedule)&&Current()))
                {proof=wall;EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.NativeBlockedSlideBracket);}
                return verdict;
            }
            int dn=near,df=far;
            if(near==1&&far==0&&actual!=desired)
            {
                dn=TestStep(area,creature,desired,wall.Bracket.DesiredNear,0,height,NoCreatures);
                if(!Current()||!ReleaseWallGuard.Current(wall))return GroundProbe.Unknown;
                df=dn==1?TestStep(area,creature,desired,wall.Bracket.DesiredBeyond,0,height,NoCreatures):-1;
                if(!Current()||!ReleaseWallGuard.Current(wall))return GroundProbe.Unknown;
            }
            bool corroborated=ReleaseWallPolicy.Corroborated(near,far,dn,df);
            if(wall.Bracket.ReliefWitness is Vector3 relief)
            {
                long schedule=EmbeddedHostDriveTrace.Rc3ClientSchedule;
                // Native creature-aware TestDirectLine is the existing
                // full input preflight. Do not use the tile-only host probe
                // or call ComputeSafeLocation on live path scratch.
                bool Live()=>Current()&&ReleaseWallGuard.CurrentRc3ClientOverlap(wall,schedule)&&Current();
                corroborated=false;
                if(near==1&&far==0&&actual==desired&&Live())
                {
                    int outward=TestStep(area,creature,actual,relief,radius,height,M11CheckCreatures);
                    if(!Current())return GroundProbe.Unknown;
                    if(outward==1&&Live())
                    {
                        int repeat=TestStep(area,creature,actual,wall.Bracket.Near,0,height,NoCreatures);
                        if(!Current())return GroundProbe.Unknown;
                        corroborated=Rc3OverlapPolicy.ClientVeto(a,b,near,far,outward,repeat,Live());
                    }
                }
                if(corroborated)EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.ClientOverlapBlocked);
            }
            if(corroborated)
            {
                ReleaseWallGuard.NoteStop(wall);
                if(!wall.Bracket.ReliefWitness.HasValue)proof=wall;
                verdict=GroundProbe.Blocked;
            }
        }
#endif
#if CX_CONTACT_CAPTURE
        NativeContactTrace.Note(verdict==GroundProbe.Clear?"exact_clear":verdict==GroundProbe.Blocked?"exact_blocked":"exact_unknown");
#endif
        return verdict;
    }

#if CX_CAMERA_MOTION_REVIEW
    // Select one already-held key component; never install a new path.
    internal static bool TryRc3SlideInput(nint player,Vector2 right,Vector2 wireRight,float f,float s,
        ReleaseWallGuard.Candidate wall,out GroundInputChoice choice)
    {
        choice=default;
        if(!EmbeddedHostDriveTrace.Rc3SlideReady||!_probeOk||player==0||
            CameraService.PlayerCreature()!=player||JumpPositionService.AirborneFor(player))return false;
        try
        {
            var actor=new CNWCObject(player);var c=new CNWCCreature(player);
            nint module=CameraService.Module();
            var area=module==0?default:new CNWCModule(module).CurrentArea;
            var path=c.Pathfind;Vector3 root=actor.Position,facing=actor.Orientation;
            if(area.IsNull||path.IsNull||actor.AreaPtr!=area.Ptr||root!=c.DesiredPos||
                c.PathFromServer!=0||c.CorrectionMs!=0)return false;
            uint id=actor.Id,aid=area.Id;
            float radius=path.SpaceArgs[0],height=path.SpaceArgs[1];
            if(!float.IsFinite(radius)||radius<0||height!=wall.Height)return false;
            long schedule=EmbeddedHostDriveTrace.Rc3ClientSchedule;
            float distance=MathF.Min(.25f,WalkProbeDistance(Gait.Rate(actor.Animation,c),c.SpecialWalk,actor.StepMs));
            bool Live()=>EmbeddedHostDriveTrace.Rc3SlideReady&&EmbeddedHostDriveTrace.Rc3ClientSchedule==schedule&&
                CameraService.PlayerCreature()==player&&CameraService.Module()==module&&
                new CNWCModule(module).CurrentArea.Ptr==area.Ptr&&actor.Id==id&&area.Id==aid&&actor.AreaPtr==area.Ptr&&
                actor.Position==root&&actor.Orientation==facing&&c.DesiredPos==root&&c.PathFromServer==0&&c.CorrectionMs==0&&
                !JumpPositionService.AirborneFor(player)&&c.Pathfind.Ptr==path.Ptr&&
                path.SpaceArgs[0]==radius&&path.SpaceArgs[1]==height&&
                distance==MathF.Min(.25f,WalkProbeDistance(Gait.Rate(actor.Animation,c),c.SpecialWalk,actor.StepMs))&&
                ReleaseWallGuard.CurrentRc3Slide(wall,schedule);
            if(!Live()||!ReleaseWallGuard.TryRc3Slide(wall,root,right,wireRight,f,s,distance,
                out var selected,out var direction)||!Live())return false;
            EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.SlideCandidate);
            float length=MathF.Max(M11ProbeDistance,distance);
            if(TestStep(area,player,root,root+new Vector3(direction*length,0),radius,height,M11CheckCreatures)!=1||
                !Live())return false;
            if(length!=M11ProbeDistance&&
                (TestStep(area,player,root,root+new Vector3(direction*M11ProbeDistance,0),radius,height,M11CheckCreatures)!=1||
                !Live()))return false;
            choice=selected;EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.SlideSelected);return true;
        }
        catch(Exception){return false;}
    }
#endif

    private readonly record struct GroundSweep(IntPtr Creature, CNWCArea Area,
                                               CPathfindInformation Path, Vector3 Start,
                                               Vector2 Grade = default,Vector3? Actual=null) : GroundSlide.ISweep
    {
        internal Vector3 Endpoint(Vector2 delta) => Start + new Vector3(delta, Vector2.Dot(delta, Grade));
        public GroundProbe Probe(Vector2 delta)
        {
            Vector3 end=Endpoint(delta);
            var first=M11Line(Creature,Area,Path,Start,end);
            if(first==GroundProbe.Unknown||Actual is not { } a||a==Start)return first;
            var second=M11Line(Creature,Area,Path,a,end);
            return second==GroundProbe.Unknown?second:
                first==GroundProbe.Clear&&second==GroundProbe.Clear?GroundProbe.Clear:GroundProbe.Blocked;
        }
    }

    private readonly record struct LocalRedirect(IntPtr Path, Vector3 Original, Vector3 Redirected);

    private static bool LocalGroundDrive(CNWCCreature creature, CNWCArea area) =>
        creature.Driving == 1 && creature.PathFromServer == 0 && creature.CorrectionMs == 0 &&
        !JumpPositionService.AirborneFor(creature.Ptr) &&
        CameraDriveService.M11KeyboardPath(creature.Ptr, area.Ptr, out _);

    // Resolve only a known keyboard-owned, single-point client prediction.
    // Native walking retains control of rate, model placement and arrival.
    private static LocalRedirect M11PrepareLocalStep(CNWCCreature c, CNWCArea area,
                                                      CPathfindInformation path, Vector3 from,out bool edited)
    {
        edited=false;
        if (!CameraDriveService.M11KeyboardPath(c.Ptr, area.Ptr, out bool stop) ||
            c.Driving != 1 || c.PathFromServer != 0 || c.CorrectionMs != 0 ||
            c.WaypointCount != 1 || c.Waypoints == IntPtr.Zero ||
            c.WaypointCursor != c.Waypoints || JumpPositionService.AirborneFor(c.Ptr)) return default;
        var actor = new CNWCObject(c.Ptr);
        Vector3 actual = actor.Position;
        if (!M11Finite(from) || !M11Finite(actual) ||
            Vector3.DistanceSquared(from, actual) > 0.0004f) return default;
        IntPtr prediction=c.Waypoints;
        uint actorId=actor.Id,areaId=area.Id;
        Vector3 endpoint = *(Vector3*)prediction;
#if CX_CAMERA_MOTION_REVIEW
        var fence=EmbeddedHostDriveTrace.CapturePathFence(c.Ptr,area.Ptr);
#endif
        bool Current()=>
#if CX_CAMERA_MOTION_REVIEW
            NativePathFence.AllowsLegacyWrite(fence,EmbeddedHostDriveTrace.CapturePathFence(c.Ptr,area.Ptr))&&
#endif
            CameraService.PlayerCreature()==c.Ptr&&actor.Id==actorId&&actor.AreaPtr==area.Ptr&&area.Id==areaId&&
            CameraDriveService.M11KeyboardPath(c.Ptr,area.Ptr,out bool stillStop)&&stillStop==stop&&
            c.Driving==1&&c.PathFromServer==0&&c.CorrectionMs==0&&c.WaypointCount==1&&
            c.Waypoints==prediction&&c.WaypointCursor==prediction&&c.Pathfind.Ptr==path.Ptr&&
            !JumpPositionService.AirborneFor(c.Ptr)&&c.DesiredPos==from&&actor.Position==actual&&
            *(Vector3*)prediction==endpoint;
        if (!M11Finite(endpoint) || Vector3.DistanceSquared(from, endpoint) > 16f) return default;
        Vector3 delta = endpoint - from;
        float xy = MathF.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
        if (xy < 0.001f) return default; // already at arrival; native owns cleanup
        float lookAhead = WalkProbeDistance(Gait.Rate(actor.Animation, c), c.SpecialWalk, actor.StepMs);
        float fraction = MathF.Min(1f, lookAhead / xy);
        if(!stop)
        {
            Vector3 end=from+delta*fraction;
            var a=M11Line(c.Ptr,area,path,from,end);
            if(a==GroundProbe.Unknown)return default;
            var b=actual==from?a:M11Line(c.Ptr,area,path,actual,end);
            if(b==GroundProbe.Unknown||(a==GroundProbe.Clear&&b==GroundProbe.Clear))return default;
        }
        if(!Current())return default;
        if (!stop)
        {
            bool level = MathF.Abs(delta.Z) <= 0.001f;
            Vector2 pathDelta = new(delta.X, delta.Y);
            // Only the original path supplies elevation. We may shorten
            // its 3D segment, but only a level path can redirect laterally.
            Vector2 grade = level ? Vector2.Zero : pathDelta * (delta.Z / (xy * xy));
            var sweep = new GroundSweep(c.Ptr, area, path, from, grade,actual);
            if(!GroundSlide.TryResolveBlocked(pathDelta*fraction,sweep,out var move,allowTangent:level))return default;
            if (move != Vector2.Zero)
            {
                if(!Current())return default;
                Vector3 redirected = sweep.Endpoint(move);
                *(Vector3*)c.Waypoints = redirected;
                edited=true;
                return new(c.Waypoints, endpoint, redirected);
            }
        }
        if(!Current())return default;
        *(Vector3*)prediction = from;
        edited=true;
        if (_m11LogEntries < 120)
        {
            ++_m11LogEntries;
            _log?.Info($"[m11path] shortened local prediction; stop={(stop ? 1 : 0)}");
        }
        return default;
    }

    private static bool RestoreLocalRedirect(CNWCCreature creature, LocalRedirect redirect)
    {
        // Restore only a waypoint that still belongs to this exact native path.
        // Native arrival, path replacement and server corrections take priority.
        if (redirect.Path == IntPtr.Zero || creature.PathFromServer != 0 || creature.CorrectionMs != 0
            || creature.Driving != 1 || creature.WaypointCount != 1 || creature.Waypoints != redirect.Path
            || creature.WaypointCursor != redirect.Path) return false;
        ref Vector3 waypoint = ref *(Vector3*)redirect.Path;
        if (waypoint != redirect.Redirected)return false;
        waypoint = redirect.Original;return true;
    }

    public void Initialize(ExtenderLog log, HookService hooks)
    {
        _log = log;
        Fix14CProbe.Configure(log);
        CameraKnobs.Declare();
        SelfCheck(log);
        GroundSlide.SelfCheck(log);
        if (!EngineLayout.Require(log, "StepGuard", "CClientExoApp", "CClientExoAppInternal", "CNWCObject", "CNWCCreature", "CNWCModule", "CPathfindInformation")) return;
        if (!SymbolMap.Require(log, "StepGuard", SymbolMap.WalkUpdateLocation, SymbolMap.TestDirectLine, SymbolMap.AppManager, SymbolMap.GetModule)) return;
        _testLine = EngineFn.TestDirectLine;
        // chained, not installed: the pose layer's keyboard weight sets the step's rate just outside it (priority 60)
        _next = hooks.ChainWalkUpdateLocation(&OnWalkUpdateLocation, 50);
        if (_next == null) { log.Info("StepGuard: standing down (WalkUpdateLocation chain refused)"); return; }
        KnobSurface.Note(Report);
        FrameRegistry.Global.Register(FramePhase.PostPresent, 52, Sample, "StepGuard.trace", log);
#if CX_CONTACT_CAPTURE
        if (EngineLayout.Require(log, "WorldCollision.contactCapture", "CNWCArea"))
        {
            NativeContactTrace.Configure(log);
#if CX_CLEARANCE_PREVIEW
            log.Info("[wcs-clearance] Peninsula preview built in");
#endif
            FrameRegistry.Global.Register(FramePhase.PostPresent, 53, NativeContactTrace.Pump, "WorldCollision.contactCapture", log);
        }
#endif
        log.Info("StepGuard: chained CNWCCreature::WalkUpdateLocation");
    }

    [UnmanagedCallersOnly]
    private static int OnWalkUpdateLocation(IntPtr cre)
    {
        IntPtr mgr = *(IntPtr*)_appMgr;
        IntPtr app = mgr == IntPtr.Zero ? IntPtr.Zero : *(IntPtr*)mgr;
        CClientExoAppInternal intern = app == IntPtr.Zero ? default : new CClientExoApp(app).Internal;
        var creature = new CNWCCreature(cre);
        if (intern.IsNull || new CNWCObject(cre).Id != intern.PlayerCreatureId) return (*_next)(cre);
        if (!_live)
        {
            _live = true;
            _probeOk = EngineLayout.Probe("CNWCCreature", cre, _log);
            _log?.Info(_probeOk ? "StepGuard: first player step -- hook is LIVE" : "StepGuard: layout probe failed -- engine walk untouched");
        }
        IntPtr module = CameraService.Module();
        CNWCArea area = module == IntPtr.Zero ? default : new CNWCModule(module).CurrentArea;
        CPathfindInformation pathfind = creature.Pathfind;
        if (!_probeOk || area.IsNull || pathfind.IsNull) return (*_next)(cre);

        ref Vector3 desired = ref creature.DesiredPos;
        float stepSpace = pathfind.SpaceArgs[0], stepHeight = pathfind.SpaceArgs[1];
        Vector3 before = desired;
        var player = new CNWCObject(cre);
        uint playerId=player.Id,areaId=area.Id;
        bool keyboardAtEntry=CameraDriveService.M11KeyboardPath(cre,area.Ptr,out _);
        // A correction can finish during the native walk. Its entry state
        // remains authoritative even when the post-call flags become clear.
        if(keyboardAtEntry&&(creature.PathFromServer!=0||creature.CorrectionMs!=0||
            JumpPositionService.AirborneFor(cre)))return (*_next)(cre);
        bool localGround=LocalGroundDrive(creature,area);
        bool CurrentWalkIdentity()=>CameraService.App()==app&&new CClientExoApp(app).Internal.Ptr==intern.Ptr&&
            intern.PlayerCreatureId==playerId&&CameraService.PlayerCreature()==cre&&CameraService.Module()==module&&
            new CNWCModule(module).CurrentArea.Ptr==area.Ptr&&player.Id==playerId&&area.Id==areaId&&
            player.AreaPtr==area.Ptr&&creature.Pathfind.Ptr==pathfind.Ptr;
#if CX_CAMERA_MOTION_REVIEW
        var pathFence=localGround?EmbeddedHostDriveTrace.CapturePathFence(cre,area.Ptr):default;
        bool PathUnchanged()=>NativePathFence.AllowsLegacyWrite(pathFence,
            EmbeddedHostDriveTrace.CapturePathFence(cre,area.Ptr));
#endif
        Vector3 actualBefore = localGround ? player.Position : default;
#if CX_CONTACT_CAPTURE
        using var capture = NativeContactTrace.Begin(creature, area, "walk_prepare", false, default);
        NativeContactTrace.Note(localGround ? "local_ground" : "other_path");
#endif
#if CX_CONTACT_CAPTURE
        long ownership=localGround&&_ownershipRows<256?++_ownershipSerial:0;
        WalkBoundary ownBefore=ownership!=0?ReadBoundary(creature):default;
#endif
#if CX_CAMERA_MOTION_REVIEW
        long legacyInput=ownership!=0?EmbeddedHostDriveTrace.LegacyWalkInput(cre,area.Ptr):0;
        LegacyCorrectionGroup edits=0;
#endif
        LocalRedirect redirect;
        bool redirected;
#if CX_CAMERA_MOTION_REVIEW
        if(localGround&&(EmbeddedHostDriveTrace.TryReconcileRc3Prediction(cre,area.Ptr,before)||
            EmbeddedHostDriveTrace.TryCancelReleasePrediction(cre,area.Ptr,before)))
        {redirect=default;redirected=true;}
        else
#endif
            redirect=M11PrepareLocalStep(creature,area,pathfind,before,out redirected);
#if CX_CAMERA_MOTION_REVIEW
        if(redirected)edits|=LegacyCorrectionGroup.Redirect;
#endif
#if CX_CONTACT_CAPTURE
        WalkBoundary ownPrepared=ownership!=0?ReadBoundary(creature):default;
#endif
#if CX_CONTACT_CAPTURE
        NativeContactTrace.State("prepared", creature);
#endif
        // Fix14D-D5 OBSERVER BEGIN: pre-native position capture; no engine writes.
        long d5Start = System.Diagnostics.Stopwatch.GetTimestamp();
        bool d5Watch = CameraDriveService.D4TraceWindow(d5Start, out int d5ReleaseId, out long d5ReleaseAt);
        Vector3 d5PlayerBefore = d5Watch ? new CNWCObject(cre).Position : default;
        int d5DrivingBefore = d5Watch ? creature.Driving : 0;
        // Fix14D-D5 OBSERVER END.
        int r = (*_next)(cre);
        if(!CurrentWalkIdentity()||(keyboardAtEntry&&!CameraDriveService.M11KeyboardPath(cre,area.Ptr,out _)))
        {
#if CX_CONTACT_CAPTURE
            NativeContactTrace.Note("identity_changed");
#endif
            return r;
        }
#if CX_CONTACT_CAPTURE
        NativeContactTrace.State("native_return", creature, r);
#endif
#if CX_CONTACT_CAPTURE
        WalkBoundary ownNative=ownership!=0?ReadBoundary(creature):default;
        void Ownership(string outcome)
        {
            if(ownership!=0)
            {
                var final=ReadBoundary(creature);
#if CX_CAMERA_MOTION_REVIEW
                EmbeddedHostDriveTrace.NoteCoordinatedWalk(cre,area.Ptr,ownBefore,ownPrepared,ownNative,final,legacyInput,edits);
#endif
                TraceBoundary(ownership,playerId,area.Id,r,outcome,ownBefore,ownPrepared,ownNative,final);
            }
        }
#endif
#if CX_CAMERA_MOTION_REVIEW
        // The installer can overwrite the same buffer; cursor advance
        // also belongs to native. Do not restore or rewind an old command
        // across positively observed mutation, even if pointers match.
        if(localGround&&!PathUnchanged())
        {
            NativeContactTrace.Note("native_path_mutation_no_legacy_edit");
            Ownership("native_path_mutation");
            return r;
        }
#endif
        if(keyboardAtEntry&&(creature.PathFromServer!=0||creature.CorrectionMs!=0||
            JumpPositionService.AirborneFor(cre)))return r;
        bool restored=RestoreLocalRedirect(creature, redirect);
#if CX_CAMERA_MOTION_REVIEW
        if(restored)edits|=LegacyCorrectionGroup.Restore;
#endif
#if CX_CONTACT_CAPTURE
        NativeContactTrace.State("after_restore", creature);
#endif
        // Fix14D-D5 OBSERVER BEGIN: sample the existing original call.
        if (d5Watch)
            D5Trace("native", d5Start, d5ReleaseAt, d5ReleaseId, d5PlayerBefore,
                new CNWCObject(cre).Position, before, desired, d5DrivingBefore, creature.Driving, r);
        // Fix14D-D5 OBSERVER END.
        Vector3 after = desired;
        Fix14CProbe.Step(cre, before, after, creature.Driving);
        // A network correction can take ownership during the native call.
        if ((localGround||CameraDriveService.M11KeyboardPath(cre,area.Ptr,out _)) &&
            (creature.PathFromServer != 0 || creature.CorrectionMs != 0||JumpPositionService.AirborneFor(cre)))
        {
#if CX_CONTACT_CAPTURE
            NativeContactTrace.Note("server_takeover_no_query");
            Ownership("server_takeover");
#endif
            return r;
        }
        Vector3 actualAfter = localGround ? player.Position : default;
        bool desiredStep = IsStep(before, after);
        bool visibleStep = localGround && DistinctVisibleStep(before, after, actualBefore, actualAfter);
        if (!desiredStep && !visibleStep)
        {
#if CX_CONTACT_CAPTURE
            NativeContactTrace.Note("no_post_step_query");
            Ownership("no_step");
#endif
            if (redirect.Path != IntPtr.Zero)
                TraceGround(creature, redirect, before, after, actualBefore, actualAfter, "no_step");
            return r;
        }

        int checkCreatures = localGround || CameraDriveService.M11KeyboardPath(cre, area.Ptr, out _)
            ? M11CheckCreatures : NoCreatures;
#if CX_CONTACT_CAPTURE
        NativeContactTrace.Phase("desired_step");
#endif
        int clear = desiredStep
            ? TestStep(area, cre, before, after, stepSpace, stepHeight, checkCreatures) : 1;
        if (clear == 1 && visibleStep)
        {
#if CX_CONTACT_CAPTURE
            NativeContactTrace.Phase("actual_step");
#endif
            clear = TestStep(area, cre, actualBefore, actualAfter, stepSpace, stepHeight, checkCreatures);
        }
        Fix14CProbe.Guard(clear, creature.Driving, before, after);
        // Indeterminate native status is not evidence authorizing a rewind.
        if(clear!=0&&clear!=1)
        {
#if CX_CONTACT_CAPTURE
            NativeContactTrace.Note("post_query_unknown_no_rewind");
            Ownership("unknown_native_query");
#endif
            return r;
        }
        if (clear == 1)
        {
#if CX_CONTACT_CAPTURE
            NativeContactTrace.State("accepted", creature);
            Ownership("accepted");
#endif
            _steps++;
            if (redirect.Path != IntPtr.Zero)
                TraceGround(creature, redirect, before, after, actualBefore, actualAfter, "accepted");
            return r;
        }
        // A query can itself cross an ownership boundary. Never apply
        // a rollback to a replaced actor, area or pathfind context.
        if(!CurrentWalkIdentity()||creature.DesiredPos!=after)return r;
        // Preserve the observed path-mutation fence below.
#if CX_CAMERA_MOTION_REVIEW
        if(localGround&&!PathUnchanged())
        {
            NativeContactTrace.Note("post_query_path_mutation_no_rewind");
            // The query may have changed identity; do not read stale roots.
            return r;
        }
#endif
        if(localGround&&(!CameraDriveService.M11KeyboardPath(cre,area.Ptr,out _)||
            creature.PathFromServer!=0||creature.CorrectionMs!=0||JumpPositionService.AirborneFor(cre)||
            player.Position!=actualAfter||creature.DesiredPos!=after))
        {
#if CX_CONTACT_CAPTURE
            Ownership("post_query_takeover");
#endif
            return r;
        }
        // Native interpolation is allowed to put the actor behind its
        // desired position. Rewind each position to its own pre-step value.
        desired = before;
        Vec3 restore = Vec(RollbackPosition(before, actualBefore, localGround));
        creature.SetPosition(VectorArg.Of(&restore));
#if CX_CAMERA_MOTION_REVIEW
        edits|=LegacyCorrectionGroup.Rewind;
#endif
#if CX_CONTACT_CAPTURE
        NativeContactTrace.State("rollback", creature);
        Ownership("rollback");
#endif
        if (localGround)
            TraceGround(creature, redirect, before, after, actualBefore, actualAfter, "refused");
        // Fix14D-D5 OBSERVER BEGIN: sample the existing StepGuard correction.
        if (d5Watch)
            D5Trace("guard", d5Start, d5ReleaseAt, d5ReleaseId, d5PlayerBefore,
                new CNWCObject(cre).Position, before, desired, d5DrivingBefore, creature.Driving, r);
        // Fix14D-D5 OBSERVER END.
        if (creature.Driving != 0) _driveRefusals++; else _walkRefusals++;
        return r;
    }


#if CX_CONTACT_CAPTURE
    private static int _ownershipRows;
    private static long _ownershipSerial;
    private static WalkBoundary ReadBoundary(CNWCCreature c) => new(
        new CNWCObject(c.Ptr).Position,c.DesiredPos,(long)c.WaypointCount,c.Waypoints,
        c.WaypointCursor,(int)c.Driving,(int)c.PathFromServer,(long)c.CorrectionMs);
    private static void TraceBoundary(long serial,uint player,uint area,int result,string outcome,
        WalkBoundary before,WalkBoundary prepared,WalkBoundary native,WalkBoundary final)
    {
        if(serial==0||_ownershipRows>=256)return;
        try
        {
            var evidence=NativeWalkBoundary.Compare(before,prepared,native,final);
            if(evidence==WalkBoundaryEvidence.NativeProgress&&outcome=="accepted")return;
            _ownershipRows++;
            string Describe(WalkBoundary s)=>FormattableString.Invariant(
                $"actual={s.Actual} desired={s.Desired} count={s.Count} path={s.Path:x} cursor={s.Cursor:x} drive={s.Driving} server={s.Server} correction={s.Correction}");
            _log?.Info(FormattableString.Invariant(
                $"[wcs-ownership] seq={serial} tick_ms={Environment.TickCount64} player={player:x8} area={area:x8} result={result} outcome={outcome} evidence={evidence} before=[{Describe(before)}] prepared=[{Describe(prepared)}] native=[{Describe(native)}] final=[{Describe(final)}]"));
        }
        catch(Exception) { /* Optional observation only. */ }
    }
#endif

    private static float SweepRadius(float personalSpace, int checkCreatures) =>
        checkCreatures == NoCreatures ? LineRadius : personalSpace;

    private static int TestStep(CNWCArea area, IntPtr creature, Vector3 from, Vector3 to,
                                float space, float height, int checkCreatures)
    {
        // TestDirectLine takes both Vectors by value.
        Vec3 a = Vec(from), b = Vec(to);
        float radius = SweepRadius(space, checkCreatures);
        int result = _testLine(area.Ptr, creature, VectorArg.Of(&a), VectorArg.Of(&b),
            radius, height, checkCreatures);
#if CX_CONTACT_CAPTURE
        NativeContactTrace.Query(area, creature, from, to, space, radius, height, checkCreatures, result);
#endif
        return result;
    }

    // The native clock and gait can request more than the normal 10 cm
    // lookahead on a slow frame. This only widens the sweep, never the rate.
    private static float WalkProbeDistance(float rateMmPerSecond, float driveFactor, uint stepMs)
    {
        float distance = rateMmPerSecond * MathF.Max(1f, driveFactor) * stepMs * 0.000001f;
        return float.IsFinite(distance) ? Math.Clamp(distance, M11ProbeDistance, MaxStep) : M11ProbeDistance;
    }

    private static bool DistinctVisibleStep(Vector3 desiredBefore, Vector3 desiredAfter,
                                            Vector3 actualBefore, Vector3 actualAfter) =>
        M11Finite(actualBefore) && M11Finite(actualAfter) && IsStep(actualBefore, actualAfter) &&
        (actualBefore != desiredBefore || actualAfter != desiredAfter);

    private static Vector3 RollbackPosition(Vector3 desiredBefore, Vector3 actualBefore, bool localGround) =>
        localGround && M11Finite(actualBefore) ? actualBefore : desiredBefore;

    private static void TraceGround(CNWCCreature creature, LocalRedirect redirect, Vector3 before,
                                    Vector3 after, Vector3 actualBefore, Vector3 actualAfter, string outcome)
    {
        if (_log == null || _m11LogEntries >= 120) return;
        ++_m11LogEntries;
        Vector3 accepted = new CNWCObject(creature.Ptr).Position;
        _log.Info(FormattableString.Invariant(
            $"[m11slide] outcome={outcome} redirected={(redirect.Path != IntPtr.Zero ? 1 : 0)} predicted={before}→{after} actual={actualBefore}→{actualAfter} accepted={accepted} path_count={creature.WaypointCount} correction={creature.CorrectionMs}"));
    }

    /// <summary>Once a second under General.StepLog, report player position and refusal count.</summary>
    private static void Sample()
    {
        if (!General.StepLog.V) return;
        long now = Stopwatch.GetTimestamp();
        if (now < _nextStepSample) return;
        _nextStepSample = now + Stopwatch.Frequency;
        IntPtr cre = CameraService.PlayerCreature();
        if (cre == IntPtr.Zero) return;
        Vector3 v = new CNWCObject(cre).Position;
        _log?.Info(FormattableString.Invariant($"StepGuard: at ({v.X:F2},{v.Y:F2},{v.Z:F2}) refused={_walkRefusals + _driveRefusals}"));
    }

    /// <summary>The engine's own <c>Vector</c> shape, which the by-value call arguments need.</summary>
    private static Vec3 Vec(in Vector3 v) => new() { X = v.X, Y = v.Y, Z = v.Z };

    // Fix14D-D5 OBSERVER BEGIN: bounded logging in D4's existing post-release window.
    private const int D5Limit = 1000;
    private static int _d5Count;
    private static void D5Trace(string phase, long begin, long releasedAt, int id,
        Vector3 p0, Vector3 p1, Vector3 d0, Vector3 d1, int driving0, int driving1, int result)
    {
        if (_log == null || _d5Count >= D5Limit) return;
        float dx = p1.X - p0.X, dy = p1.Y - p0.Y;
        float dwx = d1.X - d0.X, dwy = d1.Y - d0.Y;
        int count = ++_d5Count;
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        double tickMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        // Keep each interpolation a FormattableString before concatenating the log text.
        // Concatenating first produces string, which FormattableString.Invariant cannot accept.
        _log.Info(
            FormattableString.Invariant($"Fix14D-D5: phase={phase} release_id={id} t={begin} rel_ms={(begin - releasedAt) * tickMs:F2} ") +
            FormattableString.Invariant($"elapsed_ms={(now - begin) * tickMs:F3} native_result={result} drive={driving0},{driving1} ") +
            FormattableString.Invariant($"pos_pre={p0.X:F5},{p0.Y:F5},{p0.Z:F5} pos_post={p1.X:F5},{p1.Y:F5},{p1.Z:F5} ") +
            FormattableString.Invariant($"delta_xy={MathF.Sqrt(dx*dx+dy*dy):F5} desired_pre={d0.X:F5},{d0.Y:F5} ") +
            FormattableString.Invariant($"desired_post={d1.X:F5},{d1.Y:F5} desired_delta_xy={MathF.Sqrt(dwx*dwx+dwy*dwy):F5} ") +
            FormattableString.Invariant($"thread={Environment.CurrentManagedThreadId} count={count}/{D5Limit}"));
    }
    // Fix14D-D5 OBSERVER END.

    /// <summary>A walk step moved the desired point and by less than <see cref="MaxStep"/> in the plane; anything
    /// else (unchanged, or a server rewrite) is not a step to test.</summary>
    private static bool IsStep(in Vector3 a, in Vector3 b)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y, d2 = dx * dx + dy * dy;
        return d2 > 0f && d2 < MaxStep * MaxStep;
    }

    /// <summary>The /knobs note: the refusal ledger split by the driving flag, which answers
    /// whether refusals ever fire on a drive segment or only on waypoint steps.</summary>
    internal static string Report()
        => FormattableString.Invariant(
            $"step guard: {(_live ? _probeOk ? "live" : "probe failed" : "no player step yet")} | {_steps} step(s) passed, {_walkRefusals} walk + {_driveRefusals} drive step(s) refused");

    /// <summary>The step classifier off-device: stationary and teleport-sized moves pass untested, a walk step is tested.</summary>
    public static void SelfCheck(ExtenderLog log)
    {
        var check = new Checker(log, "StepGuard.SelfCheck");
        static Vector3 V(float x, float y, float z) => new(x, y, z);
        check.Expect(!IsStep(V(1, 2, 3), V(1, 2, 3)), "an unchanged desired point is not a step");
        check.Expect(!IsStep(V(1, 2, 3), V(1, 2, 9)), "a height-only change is not a step");
        check.Expect(IsStep(V(1, 2, 3), V(1.05f, 2, 3)), "a centimetre move is a step");
        check.Expect(IsStep(V(0, 0, 0), V(2.8f, 2.8f, 0)), "a 3.96 m move is still a step");
        check.Expect(!IsStep(V(0, 0, 0), V(4, 0, 0)) && !IsStep(V(0, 0, 0), V(50, 50, 0)), "4 m and beyond is a rewrite, not a step");
        check.Expect(MathF.Abs(WalkProbeDistance(4000f, 1f, 45) - 0.18f) < 0.000001f &&
                     WalkProbeDistance(4000f, 1f, 16) == M11ProbeDistance,
                     "native slow-frame travel can exceed the ordinary ten-centimetre probe");
        check.Expect(WalkProbeDistance(float.NaN, 1f, 45) == M11ProbeDistance,
                     "invalid native rate falls back to the ordinary probe");
        Vector3 desired = V(0.05f, 0, 0), actual = V(0.01f, 0, 0);
        check.Expect(RollbackPosition(desired, actual, true) == actual,
                     "a rejected local step restores the visible origin, not the predicted destination");
        check.Expect(RollbackPosition(desired, actual, false) == desired,
                     "the existing non-local rollback still uses its desired origin");
        check.Expect(DistinctVisibleStep(desired, V(0.09f, 0, 0), actual, V(0.06f, 0.02f, 0)),
                     "interpolated motion can need its own collision sweep");
        check.Expect(!DistinctVisibleStep(desired, actual, desired, actual),
                     "identical desired and visible segments use one sweep");
        check.Expect(SweepRadius(.65f, NoCreatures) == 0f &&
                     SweepRadius(.65f, M11CheckCreatures) == .65f,
                     "wall sweeps use the upstream radius; creature sweeps retain personal space");
        log.Info(check.Ok ? "StepGuard.SelfCheck: passed" : "StepGuard.SelfCheck: FAILED");
    }
}
