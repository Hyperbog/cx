// BEGIN FIX14D-J4 PUBLICATION NOTES -- comments only; original source follows unchanged.
// MODULE: managed/Services/Camera/CameraDriveService.cs
// PURPOSE: Camera-relative driving and release diagnostics
// SOURCE: validated local NWNCX checkpoint with Fix14D J4 extensions.
// DEPENDENCY: must compile as part of the matching full NWNCX project;
//             source overlay alone is not an independent executable.
//
// DESIGN / SAFETY INVARIANTS:
//   D1–D4 timing traces observe input, native drive state and movement
//   messages. Never infer server acknowledgement from send return codes; keep
//   movement speeds native.
//
// Provenance: base commit b4b43a54ed68, local mod
// checkpoint 2470f0d27be0, subsequent C3C/D1-D5/R3/J4 overlays.
// This header is explanatory only. The code from the source checkout
// appears byte-for-byte below it after newline/BOM normalization.
// END FIX14D-J4 PUBLICATION NOTES

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using CX.Engine;
using CX.Framework;
using CX.Services.Nameplate;
#if CX_EMBEDDED_HOST_TRACE
using CX.Services.WorldCollision;
#endif

namespace CX.Services.Camera;

/// <summary>
/// Camera-relative WASD: pre-hooks the engine's per-frame drive step, <c>CClientExoAppInternal::UpdateDriveMode</c>,
/// and writes the player creature's orientation from camera yaw + key direction before it runs, so the engine still
/// derives the packet angle, sends, predicts and aborts by itself -- no server change, no new opcode. Only a turn
/// key's release goes unaborted by the engine, so that one <c>AbortDriveControl</c> is sent here. Allocates nothing.
/// </summary>
public sealed unsafe class CameraDriveService : IExtenderService
{
    private static ExtenderLog? _log;
    private static UpdateDriveModeFn _orig;
    private static readonly IntPtr _appMgr = Native.Sym(SymbolMap.AppManager);
    /// <summary>Resolved once: the drive step runs inside ProcessInput every frame.</summary>
    private static readonly GetGameObjectFn _getGameObject = EngineFn.GetGameObject;

    /// <summary>Key slots of <see cref="CClientExoAppInternal.DriveKeys"/>, in the engine's order.</summary>
    private const int Fwd = 0, Back = 1, TurnL = 2, TurnR = 3, StrafeL = 4, StrafeR = 5, KeyCount = 6;
    /// <summary><c>CNWCCreature</c> control flag bit UpdateDriveMode and DrivePlayer both require.</summary>
    private const byte PlayerControlled = 2;
    private const byte MajorInput = 6, MinorAbortDrive = 0x21;  // not-an-offset: a message opcode
    /// <summary>The wire angle is tenths of a degree, East = 0, counter-clockwise.</summary>
    private const int WireTenths = 3600;
    private const float Deg = MathF.PI / 180f;

    private enum Why { Active, Idle, Probe, NoMode, Off, Gate, NoCamera, NoCreature, NotDrivable, Cancelled, Free, Master, TurnOnly }
    private static readonly string[] WhyNames =
        { "active", "no key held", "layout probe failed", "no live camera mode", "off for this mode", "camera held down",
          "no world camera", "no player creature", "creature not drivable", "forward and back cancel", "free camera",
          "CX camera off for this mode", "turning the camera" };

    private static bool _live, _probeOk, _active, _engineAborts;
    /// <summary>The drive is running without a forward component (strafe/turn keys alone, or back), so the movement
    /// is a deliberate sidestep or back-pedal the recenter must not swing behind -- a strafe would become a spiral
    /// and a back-pedal a 180° swing that has no side to take.</summary>
    internal static bool NoForward { get; private set; }
    /// <summary>The engine was handed a key that moves the player on the last drive step -- walk, run, back or
    /// strafe, as it saw them after any rewrite here. <c>DrivePlayer</c> re-extends the path only every 250 ms (the
    /// <c>+0x198</c> gate in <c>UpdateDriveMode</c>), so a path running short is no sign of a release; this is. A
    /// turn key alone moves nothing. Read by the pose layer only once <see cref="Live"/>.</summary>
    internal static bool Held { get; private set; }
    /// <summary>The drive step has run, so <see cref="Held"/> is a reading and not the default.</summary>
    internal static bool Live => _live;
    /// <summary>Face mode (<c>&lt;mode&gt;.face</c>): the turn keys' camera yaw, +1 left / -1 right, consumed by
    /// <see cref="CameraService"/> before Control as a yaw velocity of <c>move.keyturn</c> deg/s.</summary>
    internal static int TurnAxis { get; private set; }
    // Captured from the real drive-key path before the engine predicts movement.
    // Read by airborne physics, even when the native walkmesh refuses to move.
    internal static Vector2 AirWish { get; private set; }
    private static AirDriveIntent _airIntent;
    internal static AirMovementIdentity AirIdentity(IntPtr module,IntPtr player)
    {
        if(module==IntPtr.Zero||player==IntPtr.Zero||CameraService.Module()!=module||
            CameraService.PlayerCreature()!=player)return default;
        var area=new CNWCModule(module).CurrentArea;
        var actor=new CNWCObject(player);
        return !area.IsNull&&actor.AreaPtr==area.Ptr?
            new(module,player,area.Ptr,actor.Id,area.Id):default;
    }
    internal static AirDriveIntent ReadAirIntent(AirMovementIdentity owner)
        =>_airIntent.Current(owner,Environment.TickCount64)?_airIntent:default;

    private static Why _why = Why.Idle;
    private static int _sentTenths = -1, _tenths;
    /// <summary>The slewed heading in degrees, East 0 CCW; seeded from the creature's facing when a drive starts.</summary>
    private static float _heading;
    /// <summary>Last frame's key axes; a change latches a packet regardless of <c>move.hz</c>.</summary>
    private static float _lastF, _lastS;
    private static long _lastSendTick, _lastTick;
    private static int _sends, _latches, _aborts;

    // A keyboard-owned local drive, distinct from raw held keys and from
    // server/click-to-move paths. A stop request is scoped to player and area.
    private static IntPtr _m11Player, _m11Area;
    private static uint _m11PlayerId,_m11AreaId;
    private static bool _m11Stopped;
    private static long _m11StopAt,_m11StopSerial;
    internal static long M11StopToken=>_m11Stopped?_m11StopSerial:0;
    private static int _m11Blocks, _m11Slides;
    private static GroundInputContinuity _m11Continuity;
    [ThreadStatic] internal static Vector2 RequestedAxes;
    private static long _m11NextStopLog, _m11NextBlockLog;

    private static bool M11Scope => _probeOk && CameraService.Mode == 2 &&
        CameraModes.Driving.Enabled.V && CameraModes.Driving.FirstPersonActive &&
        !CameraService.GateUp && !CameraService.NpcDialogActive && !FreeCameraService.Active;

    private static void M11Reset()
    {
        _m11Player = _m11Area = IntPtr.Zero;
        _m11PlayerId=_m11AreaId=0;
        _m11Continuity.Reset();
        _m11Stopped = false; _m11StopAt = 0;
    }

    private static IntPtr M11Area()
    {
        IntPtr module = CameraService.Module();
        return module == IntPtr.Zero ? IntPtr.Zero : new CNWCModule(module).CurrentArea.Ptr;
    }

    private static void M11Stop()
    {
        if (_m11Player == IntPtr.Zero || _m11Stopped) return;
        _m11Stopped = true; _m11StopAt = Environment.TickCount64;
        ++_m11StopSerial;
        if (_m11StopAt >= _m11NextStopLog)
        {
            _m11NextStopLog = _m11StopAt + 1000;
            _log?.Info($"[m11drive] keyboard drive stopped; serial={_m11StopSerial} native local path may finish");
        }
    }

    internal static bool M11KeyboardPath(IntPtr creature, IntPtr area, out bool stop)
    {
        stop = _m11Stopped;
        return M11Scope && creature != IntPtr.Zero && area != IntPtr.Zero &&
            creature == _m11Player && area == _m11Area &&
            CameraService.PlayerCreature()==creature && M11Area()==area &&
            new CNWCObject(creature).Id==_m11PlayerId && new CNWCArea(area).Id==_m11AreaId &&
            GroundInputPolicy.OwnsDrain(stop,_m11StopAt,Environment.TickCount64);
    }

    private record struct M11InputProbe(IntPtr Creature,Vector3 Right):GroundInputPolicy.IProbe
    {
        private GroundProbeScope? _scope;
#if CX_CAMERA_MOTION_REVIEW
        private ReleaseWallGuard.Candidate? _wall;
        public bool TryContactSlide(float f,float s,out GroundInputChoice choice)
        {
            choice=default;
            if(_wall is not { } wall)return false;
            int tenths=Tenths(Heading(Right.X,Right.Y,1,0));
            (float sn,float cs)=MathF.SinCos(tenths*.1f*Deg);
            return StepGuardService.TryRc3SlideInput(Creature,new Vector2(Right.X,Right.Y),
                new Vector2(sn,-cs),f,s,wall,out choice);
        }
#endif
        public GroundProbe Probe(float f,float s)
        {
            Vector2 wish=new(Right.X*s-Right.Y*f,Right.Y*s+Right.X*f);
            float len=wish.LengthSquared();
            if(!float.IsFinite(len)||len<.000001f)return GroundProbe.Unknown;
            wish=Vector2.Normalize(wish);
#if CX_CAMERA_MOTION_REVIEW
            var verdict=StepGuardService.M11ProbeInput(Creature,wish,ref _scope,out _wall);
#else
            var verdict=StepGuardService.M11ProbeInput(Creature,wish,ref _scope);
#endif
#if CX_CLEARANCE_PREVIEW && !CX_EMBEDDED_HOST_TRACE
            if(verdict==GroundProbe.Clear&&StepGuardService.PreviewBlocks(Creature,wish))return GroundProbe.Blocked;
#endif
            return verdict;
        }
    }
    private static GroundInputChoice M11Filter(IntPtr creature, Vector3 right, ref float f, ref float s)
    {
        RequestedAxes=new(f,s);
        var choice=_m11Continuity.Select(f,s,new Vector2(right.X,right.Y),Environment.TickCount64,new M11InputProbe(creature,right));
        if(choice.Kind is GroundInputKind.Axis or GroundInputKind.ContactTangent)_m11Slides++;
        f=choice.Forward;s=choice.Side;return choice;
    }

    // UpdateDriveMode's this is CClientExoAppInternal; CameraService.App()
    // resolves the OUTER CClientExoApp. Comparing these distinct objects
    // rejects every ordinary input before the native drive call.
    private static bool CurrentDriveApp(IntPtr app,CClientExoAppInternal a)
    {
        IntPtr outer=CameraService.App();
        if(outer==IntPtr.Zero)return false;
        return GroundInputPolicy.DriveContextMatches(app,a.Ptr,new CClientExoApp(outer).Internal.Ptr);
    }
    private static void M11ZeroStep(IntPtr app, CClientExoAppInternal a,GroundInputChoice? legacyInput,bool abort)
    {
        Span<int> keys = a.DriveKeys;
        Span<int> saved = stackalloc int[KeyCount];
        keys.CopyTo(saved);
        int walk = a.DriveWalk;
        a.DriveWalk = 0; keys.Clear();
        try { Step(app, a, filteredStop:true,legacyInput:legacyInput,abortFiltered:abort); }
        finally
        {
            if(CurrentDriveApp(app,a))
            {a.DriveWalk=walk;saved.CopyTo(keys);}
        }
    }

    public void Initialize(ExtenderLog log, HookService hooks)
    {
        _log = log;
        CameraKnobs.Declare();
        SelfCheck(log);
        if (!EngineLayout.Require(log, "CameraDrive", "CClientExoAppInternal", "CNWCObject", "CNWCCreature", "CNWCModule", "Camera")) return;
        if (!SymbolMap.Require(log, "CameraDrive", SymbolMap.UpdateDriveMode, SymbolMap.AppManager, SymbolMap.GetGameObject,
                               SymbolMap.GetModule, SymbolMap.SendPlayerToServerMessage)) return;
        _orig = hooks.InstallUpdateDriveMode(&OnUpdateDriveMode);
        if (_orig == null) { log.Info("CameraDrive: standing down (UpdateDriveMode hook refused)"); return; }
        KnobSurface.Note(Report);
        log.Info("CameraDrive: pre-hooked CClientExoAppInternal::UpdateDriveMode");
    }

    [UnmanagedCallersOnly]
    private static void OnUpdateDriveMode(IntPtr app)
    {
        if (!_live)
        {
            _live = true;
            _probeOk = EngineLayout.Probe("CClientExoAppInternal", app, _log);
            _log?.Info(_probeOk ? "CameraDrive: first UpdateDriveMode -- hook is LIVE" : "CameraDrive: layout probe failed -- engine drive untouched");
        }
        _airIntent=default;
        AirWish=Vector2.Zero;
        var a = new CClientExoAppInternal(app);
        Span<int> keys = a.DriveKeys;
        D2ObserveInput(a); // observer only, before the existing manual/native abort paths
        if (!M11Scope || (_m11Player != IntPtr.Zero && M11Area() != _m11Area))
            M11Reset();
        else if (DriveTraceMask(a) == 0) { _m11Continuity.Reset(); M11Stop(); }
        if (FreeCameraService.Active)
        {
            // The keys fly the camera; the engine sees none held (a drive under way is aborted, once).
            _why = Why.Free; NoForward = false;
            if (_active) { _active = false; ClientApi.Send(MajorInput, MinorAbortDrive, null, 0); _aborts++; }
            int walk0 = a.DriveWalk, s0 = keys[0], s1 = keys[1], s2 = keys[2], s3 = keys[3], s4 = keys[4], s5 = keys[5];
            a.DriveWalk = 0; keys[0] = keys[1] = keys[2] = keys[3] = keys[4] = keys[5] = 0;
            try { Step(app,a); }
            finally
            {
                if(CurrentDriveApp(app,a))
                {a.DriveWalk=walk0;keys[0]=s0;keys[1]=s1;keys[2]=s2;keys[3]=s3;keys[4]=s4;keys[5]=s5;}
            }
            return;
        }
        ref int walk = ref a.DriveWalk;
        bool held = walk != 0;
        for (int k = 0; k < KeyCount; k++) held |= keys[k] != 0;
        // The engine's own key-up aborts the drive for these; a turn key's release is ours to abort.
        bool engineKey = (walk | keys[Fwd] | keys[Back] | keys[StrafeL] | keys[StrafeR]) != 0;
        IntPtr cre = IntPtr.Zero, cam = IntPtr.Zero;
        Why why = !held ? Why.Idle : !_probeOk ? Why.Probe : Wanted(app, out cre, out cam);
        float f = 0f, s = 0f;
        int liveMode = CameraService.Mode;
        // In first-person, turn-key slots are strafes; mouse-look alone owns yaw.
        bool firstPersonStrafe = liveMode == 2 && CameraModes.Driving.FirstPersonActive
            && MouseLook.ActionEnabled;
        bool face = firstPersonStrafe || (liveMode >= 0 && CameraModes.ByMode[liveMode].FacingActive);
        // Side run: a turn key under <mode>.siderun, or any side key while locked on a target, runs the
        // creature sideways facing where it runs -- no orbit for the turn keys, no held facing to strafe under.
        bool sideRun = false;
        if (face && !firstPersonStrafe)
        {
            bool locked = TabTargetService.LockedOn;
            sideRun = locked || CameraModes.ByMode[liveMode].SideRun.V;
            int side = (locked ? keys[StrafeL] | keys[StrafeR] : 0) | (sideRun ? keys[TurnL] | keys[TurnR] : 0);
            if (side != 0) face = false;
        }
        TurnAxis = 0;
        if (why == Why.Active)
        {
            f = (keys[Fwd] | walk) != 0 ? 1f : 0f; f -= keys[Back] != 0 ? 1f : 0f;
            if (face)
            {
                s = (keys[StrafeR] != 0 || (firstPersonStrafe && keys[TurnR] != 0)) ? 1f : 0f;
                s -= (keys[StrafeL] != 0 || (firstPersonStrafe && keys[TurnL] != 0)) ? 1f : 0f;
                TurnAxis = firstPersonStrafe ? 0 :
                    (keys[TurnL] != 0 ? 1 : 0) - (keys[TurnR] != 0 ? 1 : 0);
            }
            else
            {
                s = (keys[TurnR] | keys[StrafeR]) != 0 ? 1f : 0f; s -= (keys[TurnL] | keys[StrafeL]) != 0 ? 1f : 0f;
            }
            if (f == 0f && s == 0f) why = TurnAxis != 0 ? Why.TurnOnly : Why.Cancelled;
        }
        GroundInputChoice? legacyInput=null;
        if (M11Scope && why == Why.Active && firstPersonStrafe)
        {
            IntPtr area = M11Area();
            if (area != IntPtr.Zero && (_m11Player != cre || _m11Area != area ||
                _m11PlayerId!=new CNWCObject(cre).Id||_m11AreaId!=new CNWCArea(area).Id))
            { M11Reset(); _m11Player = cre; _m11Area = area;
                _m11PlayerId=new CNWCObject(cre).Id;_m11AreaId=new CNWCArea(area).Id; }
            if (area != IntPtr.Zero && !JumpPositionService.AirborneFor(cre))
            {
                Vector3 right = CameraService.Right(new CX.Engine.Camera(cam).Rot);
                legacyInput=M11Filter(cre, right, ref f, ref s);
                if(!CurrentDriveApp(app,a)||CameraService.PlayerCreature()!=cre||M11Area()!=area)
                {M11Reset();_active=false;Held=false;return;}
                if (f == 0f && s == 0f)
                {
                    bool abort=false;
                    if (!_m11Stopped)
                    {
                        _m11Blocks++;
                        long tick=Environment.TickCount64;
                        if(tick>=_m11NextBlockLog)
                        {
                            _m11NextBlockLog=tick+1000;
                            _log?.Info($"[m11drive] blocked input #{_m11Blocks}; slides={_m11Slides}");
                        }
                        abort=_active&&ClientApi.Message()!=IntPtr.Zero;
                    }
                    M11Stop();
                    _active = false; NoForward = false; TurnAxis = 0;
                    _why = Why.Idle; AirWish = Vector2.Zero;
                    M11ZeroStep(app, a,legacyInput,abort);
                    return;
                }
            }
            if (_m11Stopped) a.DriveChanged = 1; // clear direction resumes immediately
            _m11Stopped = false; _m11StopAt = 0;
        }
        else { _m11Continuity.Reset(); if (M11Scope && why == Why.Cancelled) M11Stop(); }
        if (JumpPositionService.AirborneFor(cre)) _m11Continuity.Reset();
        _why = why;
        AirWish = Vector2.Zero;
        if (why == Why.Active && firstPersonStrafe && (f != 0f || s != 0f))
        {
            Vector3 airRight = CameraService.Right(new CX.Engine.Camera(cam).Rot);
            Vector2 move = new(airRight.X * s - airRight.Y * f,
                               airRight.Y * s + airRight.X * f);
            if (move.LengthSquared() > 1e-6f) AirWish = Vector2.Normalize(move);
        }
        NoForward = why == Why.Active && !face && f <= 0f;
        if (why != Why.Active)
        {
            if (_active && !held)
            {
                _active = false;
                if (!_engineAborts) { ClientApi.Send(MajorInput, MinorAbortDrive, null, 0); _aborts++; }
            }
            if (why == Why.TurnOnly)
            {
                // The turn keys turn the camera, not the creature: the engine sees them up (no turn-on-spot).
                int t2 = keys[TurnL], t3 = keys[TurnR];
                keys[TurnL] = keys[TurnR] = 0;
                try { Step(app,a); }
                finally { if(CurrentDriveApp(app,a)){keys[TurnL]=t2;keys[TurnR]=t3;} }
                return;
            }
            Step(app, a);
            return;
        }

        // Pitch is about the camera's X, so its right stays on the ground plane and forward-on-the-ground
        // is up x right = (-right.y, right.x).
        Vector3 r = CameraService.Right(new CX.Engine.Camera(cam).Rot);
        var obj = new CNWCObject(cre);
        long now = Environment.TickCount64;
        // Face mode: the creature faces the camera and the engine's own back/strafe bits carry the direction.
        float want = face ? Heading(r.X, r.Y, 1f, 0f) : Heading(r.X, r.Y, f, s);
        // A drive starts on the wanted heading: the wire angle is a path, so a slew from the old facing walks an arc.
        if (!_active) { _heading = want; _lastTick = now; }
        float dt = MathF.Min((now - _lastTick) * 0.001f, 0.1f);
        _lastTick = now;
        CameraModeKnobs mk = CameraModes.ByMode[liveMode];
        // Side run's back-pedal snaps to the camera: a slew from the sideways facing it just ran on would walk an arc.
        // Mouse yaw drives first-person facing immediately, without the packet-heading slew.
        _heading = firstPersonStrafe ? FirstPersonHeading(_heading, want, mk.Turn.V, dt)
            : sideRun && f < 0f ? want : Slew(_heading, want, mk.Turn.V, dt);
        bool keysChanged = f != _lastF || s != _lastS;
        _lastF = f; _lastS = s;
        int tenths = Tenths(_heading);
        _tenths = tenths;
        (float sn, float cs) = MathF.SinCos(tenths * 0.1f * Deg);
        var dir = new Vector3(cs, sn, 0f);
        obj.Orientation = dir;
        var creature = new CNWCCreature(cre);
        creature.FacingTarget = dir;
        creature.FacingTargetB = dir;
        // The chase cam reads these in UpdateCamera, later this frame: no swing behind a strafing creature.
        var mod = new CNWCModule(CameraService.Module());
        mod.ChaseSuppressed = 1;
        mod.ChaseWasIdle = 0;

        // A released collision filter can change the effective axes at the same heading.
        bool axesChanged = M11Scope && firstPersonStrafe && keysChanged && !JumpPositionService.AirborneFor(cre);
        bool headingChanged = tenths != _sentTenths &&
            (keysChanged || now - _lastSendTick >= (long)(1000f / mk.Hz.V));
        if (a.DriveChanged == 0 && (axesChanged || headingChanged)) { a.DriveChanged = 1; _latches++; }

        long sendBefore = a.DriveLastSend;
        int w0 = walk, k0 = keys[0], k1 = keys[1], k2 = keys[2], k3 = keys[3], k4 = keys[4], k5 = keys[5];
        keys[TurnL] = keys[TurnR] = 0;
        (keys[Fwd], walk) = ForwardSlots(face, f, k0, w0);
        if (face) { keys[Back] = f < 0f ? 1 : 0; keys[StrafeL] = s < 0f ? 1 : 0; keys[StrafeR] = s > 0f ? 1 : 0; }
        else keys[Back] = keys[StrafeL] = keys[StrafeR] = 0;
        // Change only the normal walk/run input slots; engine/server still own
        // movement speed, collision, prediction and path updates.
        if (mk.ShiftRun.V && MouseLookService.ActionHeld && (!face || f > 0f) && (f != 0f || s != 0f))
        {
            bool shift = EngineFn.SdlGetModState != null && (EngineFn.SdlGetModState() & 3) != 0;
            keys[Fwd] = shift ? 1 : 0;
            walk = shift ? 0 : 1;
        }
        if(firstPersonStrafe&&AirWish.LengthSquared()>1e-6f)
        {
            var owner=AirIdentity(CameraService.Module(),cre);
            var profile=NativeAirProfile.Read(creature.WalkRate,creature.RunRate);
            float speed=profile.Select(keys[Fwd]!=0,walk!=0,keys[Back]!=0,
                keys[StrafeL]!=0||keys[StrafeR]!=0);
            if(owner.Valid&&speed>0f)_airIntent=new(owner,now,AirWish,speed);
        }
        try { Step(app,a,legacyInput:legacyInput); }
        finally
        {
            // Restore only the temporary key slots, not any movement state.
            // A changed native app has no valid old input storage.
            if(CurrentDriveApp(app,a))
            {walk=w0;keys[0]=k0;keys[1]=k1;keys[2]=k2;keys[3]=k3;keys[4]=k4;keys[5]=k5;}
        }
        if(!CurrentDriveApp(app,a)){_airIntent=default;AirWish=Vector2.Zero;M11Reset();_active=false;Held=false;return;}
        if (a.DriveLastSend != sendBefore) { _sentTenths = tenths; _lastSendTick = now; _sends++; }
        _active = true; _engineAborts = engineKey;
    }

    /// <summary>The engine's drive step, <see cref="Held"/> read off the keys exactly as it is handed them.</summary>
    private static void Step(IntPtr app, CClientExoAppInternal a,bool filteredStop=false,GroundInputChoice? legacyInput=null,bool abortFiltered=false)
    {
        Span<int> keys = a.DriveKeys;
        Held = (a.DriveWalk | keys[Fwd] | keys[Back] | keys[StrafeL] | keys[StrafeR]) != 0;
        Fix14CProbe.Drive(Held, a.DriveWalk, keys[Fwd], keys[Back], keys[TurnL], keys[TurnR], keys[StrafeL], keys[StrafeR]);
        DriveReleaseTraceSample trace = DriveReleaseTraceBefore(a);
        D3StepSample d3 = D3Before(a); // observation only; do not alter native arguments
        bool SendAbort()
        {
            if(abortFiltered&&ClientApi.Message()!=IntPtr.Zero)
            {ClientApi.Send(MajorInput,MinorAbortDrive,null,0);_aborts++;}
            return CurrentDriveApp(app,a);
        }
#if CX_EMBEDDED_HOST_TRACE
        nint player = M11KeyboardPath(_m11Player, _m11Area, out bool releaseGrace) && !JumpPositionService.AirborneFor(_m11Player)
            ? _m11Player : 0;
        using (EmbeddedHostDriveTrace.BeginClient(player, _m11Area,Held,releaseGrace,filteredStop,legacyInput))
        {
            // Publish the filtered stop before the abort can reach the embedded host.
            if(!SendAbort()){M11Reset();_active=false;Held=false;return;}
#if CX_CAMERA_MOTION_REVIEW
            long beforeSend=a.DriveLastSend;
            long command=EmbeddedHostDriveTrace.BeginCommandBoundary(app,beforeSend);
            try
            {
                _orig(app);
                // Do not dereference the old app after a native identity change.
                if(CurrentDriveApp(app,a))
                {
                    EmbeddedHostDriveTrace.FinishCommandBoundary(command,app,a.DriveLastSend);
                    EmbeddedHostDriveTrace.NoteClientReturn(beforeSend,a.DriveLastSend);
                }
            }
            finally { EmbeddedHostDriveTrace.CancelCommandBoundary(command); }
#else
            _orig(app);
#endif
        }
#else
        if(!SendAbort()){M11Reset();_active=false;Held=false;return;}
        _orig(app);
#endif
        if(!CurrentDriveApp(app,a))
        {
            _d3PreviousValid=false;_driveTracePreviousValid=false;
            M11Reset();_active=false;Held=false;return;
        }
        D3After(a, d3); // observe positional changes inside the original call
        DriveReleaseTraceAfter(a, trace);
    }

    // Fix 14D-D2: observation-only lifecycle correlation. No extra sends, writes or hooks.
    // Called before the original movement handler (including the existing explicit-abort arm).
    private const int D2WireLimit = 1024;
    private const int D2InputLimit = 256;
    private static int _d2Mask, _d2ReleaseId, _d2WireCount, _d2InputCount;
    private static bool _d2Ready;
    private static long _d2ReleaseAt, _d2WindowEnd;

    private static void D2ObserveInput(CClientExoAppInternal app)
    {
        if (_log == null || !_probeOk || CameraService.Mode != 2 ||
            !CameraModes.Driving.FirstPersonActive)
        {
            _d2Ready = false;
            Interlocked.Exchange(ref _d2WindowEnd, 0);
            Interlocked.Exchange(ref _d2ReleaseAt, 0);
            return;
        }
        int mask = DriveTraceMask(app);
        long at = Stopwatch.GetTimestamp();
        if (!_d2Ready)
        {
            _d2Ready = true;
            _d2Mask = mask;
            return;
        }
        if (mask == _d2Mask) return;
        int prior = _d2Mask;
        _d2Mask = mask;
        bool released = prior != 0 && mask == 0;
        if (released)
        {
            _d2ReleaseId++;
            Interlocked.Exchange(ref _d2ReleaseAt, at);
#if CX_CONTACT_CAPTURE
            if (CX.Services.WorldCollision.NativeContactTrace.AwaitingRelease)
                CX.Services.WorldCollision.NativeContactTrace.Release(at);
#endif
        }
        else if (mask != 0)
        {
            Interlocked.Exchange(ref _d2ReleaseAt, 0);
        }
        Interlocked.Exchange(ref _d2WindowEnd, at + Stopwatch.Frequency * 3 / 2);
        if (++_d2InputCount > D2InputLimit) return;
        _log.Info(FormattableString.Invariant(
            $"Fix14D-D2: input event={(released ? "release" : "change")} t={at} release_id={_d2ReleaseId} mask={prior}->{mask} policy={(_engineAborts ? "native" : "explicit-or-none")} active={(_active ? 1 : 0)} driving={D2DriveFlag(app)} lastsend={app.DriveLastSend} changed={app.DriveChanged}"));
    }

    private static int D2DriveFlag(CClientExoAppInternal app)
    {
        IntPtr creature = DriveTracePlayer(app);
        return creature == IntPtr.Zero ? -1 : new CNWCCreature(creature).Driving;
    }

    // The existing ActionFeedback send-chain invokes this AFTER forwarding to its original.
    // The return value belongs to the native send routine; it is NOT server acknowledgement.
    internal static void D2ObserveSend(byte major, byte minor, uint bytes, int result,
                                       long begin, long end)
    {
        if (major != 6 || _log == null || !_d2Ready) return;
        long window = Interlocked.Read(ref _d2WindowEnd);
        if (window == 0 || begin > window) return;
        int line = Interlocked.Increment(ref _d2WireCount);
        if (line > D2WireLimit) return;
        long releaseAt = Interlocked.Read(ref _d2ReleaseAt);
        double rel = releaseAt == 0 ? -1.0 : (begin - releaseAt) * 1000.0 / Stopwatch.Frequency;
        _log.Info(FormattableString.Invariant(
            $"Fix14D-D2: send t={begin} release_id={_d2ReleaseId} rel_ms={rel:F2} major=0x{major:X2} minor=0x{minor:X2} bytes={bytes} result={result} native_ms={(end - begin) * 1000.0 / Stopwatch.Frequency:F3} thread={Environment.CurrentManagedThreadId} count={line}/{D2WireLimit}"));
    }

    // Fix 14D-D4 BEGIN: passive inbound-dispatch correlation.
    // No new hooks, position writes, drive messages, or prediction modifications.
    // An inbound dispatch that leaves Position unchanged may still enqueue a later correction.
    internal static bool D4TraceWindow(long at, out int releaseId, out long releaseAt)
    {
        releaseId = Volatile.Read(ref _d2ReleaseId);
        releaseAt = Interlocked.Read(ref _d2ReleaseAt);
        long until = Interlocked.Read(ref _d2WindowEnd);
        return _log != null && _probeOk && _d2Ready && releaseAt > 0 &&
            at >= releaseAt && at <= until && CameraService.Mode == 2 &&
            CameraModes.Driving.FirstPersonActive;
    }

    private const int D4InboundLimit = 1800;
    private static int _d4InboundCount;
    internal static void D4TraceInbound(long begin, long end, int releaseId, long releaseAt,
        byte major, byte minor, uint size, uint result, Vector3 before, Vector3 after,
        bool samePlayer)
    {
        if (_log == null) return;
        int count = Interlocked.Increment(ref _d4InboundCount);
        if (count > D4InboundLimit) return;
        float dx = after.X - before.X, dy = after.Y - before.Y;
        float xy = samePlayer ? MathF.Sqrt(dx * dx + dy * dy) : 0f;
        if (!float.IsFinite(xy)) return;
        _log.Info(FormattableString.Invariant(
            $"Fix14D-D4: inbound t={begin} release_id={releaseId} rel_ms={(begin - releaseAt) * 1000.0 / Stopwatch.Frequency:F2} major=0x{major:X2} minor=0x{minor:X2} bytes={size} result={result} native_ms={(end - begin) * 1000.0 / Stopwatch.Frequency:F3} same_player={(samePlayer ? 1 : 0)} pre={before.X:F4},{before.Y:F4} post={after.X:F4},{after.Y:F4} delta_xy={xy:F5} thread={Environment.CurrentManagedThreadId} count={count}/{D4InboundLimit}"));
    }
    // Fix 14D-D4 END.

    // Fix 14D-D3 BEGIN: passive native-step boundary observer. No input, send, or world writes.
    // 'Outside' is movement between calls to UpdateDriveMode; it is NOT proof of a server correction.
    // 'Inside' is movement during the original UpdateDriveMode call; it is NOT proof of prediction.
    private const int D3TraceLimit = 700;
    private static int _d3TraceCount, _d3LastReleaseId;
    private static long _d3LastLogAt, _d3PreviousPostAt;
    private static bool _d3PreviousValid;
    private static IntPtr _d3PreviousCreature;
    private static Vector3 _d3PreviousPost;
    private static double _d3OutsideXY, _d3InsideXY;
    private static float _d3OutsideMax, _d3InsideMax;

    private struct D3StepSample
    {
        internal bool Enabled, Window;
        internal IntPtr Creature;
        internal Vector3 Before;
        internal long At, SendBefore;
        internal int ReleaseId, Mask, DriveBefore, ChangedBefore;
    }

    private static D3StepSample D3Before(CClientExoAppInternal app)
    {
        D3StepSample sample = default;
        if (_log == null || !_probeOk || CameraService.Mode != 2 ||
            !CameraModes.Driving.FirstPersonActive)
        {
            _d3PreviousValid = false;
            return sample;
        }
        sample.Creature = DriveTracePlayer(app);
        if (sample.Creature == IntPtr.Zero)
        {
            _d3PreviousValid = false;
            return sample;
        }
        sample.Enabled = true;
        sample.At = Stopwatch.GetTimestamp();
        sample.Before = new CNWCObject(sample.Creature).Position;
        sample.Mask = DriveTraceMask(app);
        sample.DriveBefore = new CNWCCreature(sample.Creature).Driving;
        sample.ChangedBefore = app.DriveChanged;
        sample.SendBefore = app.DriveLastSend;
        sample.ReleaseId = _d2ReleaseId;
        long releaseAt = Interlocked.Read(ref _d2ReleaseAt);
        sample.Window = releaseAt > 0 && sample.Mask == 0 &&
            sample.At >= releaseAt && sample.At - releaseAt < Stopwatch.Frequency * 3 / 2;

        if (sample.ReleaseId != _d3LastReleaseId)
        {
            _d3LastReleaseId = sample.ReleaseId;
            _d3LastLogAt = 0;
            _d3OutsideXY = _d3InsideXY = 0;
            _d3OutsideMax = _d3InsideMax = 0f;
        }
        if (sample.Window && _d3PreviousValid &&
            _d3PreviousCreature == sample.Creature && sample.At >= _d3PreviousPostAt)
        {
            Vector3 delta = sample.Before - _d3PreviousPost;
            float magnitude = MathF.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
            if (float.IsFinite(magnitude))
            {
                _d3OutsideXY += magnitude;
                _d3OutsideMax = MathF.Max(_d3OutsideMax, magnitude);
            }
        }
        return sample;
    }

    private static void D3After(CClientExoAppInternal app, D3StepSample sample)
    {
        if (!sample.Enabled) return;
        // A local-character replacement invalidates any preceding position history.
        bool same = DriveTracePlayer(app) == sample.Creature;
        if (!same)
        {
            _d3PreviousValid = false;
            return;
        }
        Vector3 after = new CNWCObject(sample.Creature).Position;
        int driveAfter = new CNWCCreature(sample.Creature).Driving;
        long now = Stopwatch.GetTimestamp();
        _d3PreviousCreature = sample.Creature;
        _d3PreviousPost = after;
        _d3PreviousPostAt = now;
        _d3PreviousValid = true;
        if (!sample.Window || _d3TraceCount >= D3TraceLimit) return;

        Vector3 delta = after - sample.Before;
        float inside = MathF.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
        if (float.IsFinite(inside))
        {
            _d3InsideXY += inside;
            _d3InsideMax = MathF.Max(_d3InsideMax, inside);
        }
        if (_d3LastLogAt != 0 && now - _d3LastLogAt < Stopwatch.Frequency / 20)
            return;
        long releaseAt = Interlocked.Read(ref _d2ReleaseAt);
        double rel = releaseAt > 0 ? (now - releaseAt) * 1000.0 / Stopwatch.Frequency : -1.0;
        _d3LastLogAt = now;
        _d3TraceCount++;
        _log?.Info(FormattableString.Invariant(
            $"Fix14D-D3: t={now} release_id={sample.ReleaseId} rel_ms={rel:F1} mask={sample.Mask} drive={sample.DriveBefore},{driveAfter} changed={sample.ChangedBefore},{app.DriveChanged} lastsend={sample.SendBefore},{app.DriveLastSend} outside_xy={_d3OutsideXY:F5} inside_xy={_d3InsideXY:F5} outside_max={_d3OutsideMax:F5} inside_max={_d3InsideMax:F5} pre={sample.Before.X:F4},{sample.Before.Y:F4} post={after.X:F4},{after.Y:F4} count={_d3TraceCount}/{D3TraceLimit}"));
        _d3OutsideXY = _d3InsideXY = 0;
        _d3OutsideMax = _d3InsideMax = 0f;
    }
    // Fix 14D-D3 END.

    // Fix 14D-D1: passive release timing observer. NEVER modifies a drive slot, packet or creature.
    // Stopwatch time is monotonic and high resolution; these are engine-facing keys, not OS events.
    private const int DriveTraceMaxLines = 2000;
    private static int _driveTraceMask, _driveTraceLines;
    private static long _driveTraceUntil, _driveTraceSampleAt, _driveTraceReleaseAt;
    private static long _driveTracePreviousAt;
    private static Vector3 _driveTracePreviousPosition;
    private static bool _driveTracePreviousValid;

    private struct DriveReleaseTraceSample
    {
        internal bool Enabled, HasCreature, IsRelease;
        internal string Event;
        internal long Tick, SendBefore;
        internal int ChangedBefore, DrivingBefore, Mask, AbortCount;
        internal Vector3 PositionBefore;
        internal IntPtr Creature;
    }

    internal static int DriveTraceMask(CClientExoAppInternal a)
    {
        Span<int> k = a.DriveKeys;
        return (a.DriveWalk != 0 ? 1 : 0) |
               (k[Fwd] != 0 ? 2 : 0) | (k[Back] != 0 ? 4 : 0) |
               (k[TurnL] != 0 ? 8 : 0) | (k[TurnR] != 0 ? 16 : 0) |
               (k[StrafeL] != 0 ? 32 : 0) | (k[StrafeR] != 0 ? 64 : 0);
    }

    private static IntPtr DriveTracePlayer(CClientExoAppInternal a)
    {
        // Identical pointer chain already used by Wanted(); no new native calls or symbol offsets.
        if (_appMgr == IntPtr.Zero || CameraService.Module() == IntPtr.Zero) return IntPtr.Zero;
        IntPtr manager = *(IntPtr*)_appMgr;
        if (manager == IntPtr.Zero) return IntPtr.Zero;
        IntPtr exo = *(IntPtr*)manager;
        if (exo == IntPtr.Zero) return IntPtr.Zero;
        IntPtr creature = _getGameObject(exo, a.PlayerCreatureId);
        return creature != IntPtr.Zero && new CNWCObject(creature).Type == NameplateNative.TypeCreature
            ? creature : IntPtr.Zero;
    }

    private static DriveReleaseTraceSample DriveReleaseTraceBefore(CClientExoAppInternal a)
    {
        DriveReleaseTraceSample sample = default;
        if (_log == null || !_probeOk || CameraService.Mode != 2 ||
            !CameraModes.Driving.FirstPersonActive || _driveTraceLines >= DriveTraceMaxLines)
        {
            _driveTraceMask = 0;
            _driveTraceUntil = 0;
            _driveTracePreviousValid = false;
            return sample;
        }
        long now = Stopwatch.GetTimestamp();
        int mask = DriveTraceMask(a);
        bool released = _driveTraceMask != 0 && mask == 0;
        bool edge = mask != _driveTraceMask;
        if (edge)
        {
            _driveTraceUntil = now + Stopwatch.Frequency * 3 / 2; // 1500 ms after last transition
            if (released) _driveTraceReleaseAt = now;
        }
        _driveTraceMask = mask;
        if (!edge && (now >= _driveTraceUntil ||
                      now - _driveTraceSampleAt < Stopwatch.Frequency / 20)) return sample;
        if (now - _driveTracePreviousAt > Stopwatch.Frequency / 2)
            _driveTracePreviousValid = false; // discard stale cross-trial displacement
        _driveTraceSampleAt = now;
        sample.Enabled = true;
        sample.Tick = now;
        sample.Mask = mask;
        sample.IsRelease = released;
        sample.Event = released ? "release" : edge ? "key-change" : "followup";
        sample.SendBefore = a.DriveLastSend;
        sample.ChangedBefore = a.DriveChanged;
        sample.AbortCount = _aborts;
        sample.Creature = DriveTracePlayer(a);
        sample.HasCreature = sample.Creature != IntPtr.Zero;
        if (sample.HasCreature)
        {
            sample.PositionBefore = new CNWCObject(sample.Creature).Position;
            sample.DrivingBefore = new CNWCCreature(sample.Creature).Driving;
        }
        return sample;
    }

    private static void DriveReleaseTraceAfter(CClientExoAppInternal a, DriveReleaseTraceSample sample)
    {
        if (!sample.Enabled || _log == null) return;
        long end = Stopwatch.GetTimestamp();
        int drivingAfter = -1;
        Vector3 positionAfter = default;
        // Re-resolve across the native call: a transition can replace the local creature.
        bool sameCreature = sample.HasCreature && DriveTracePlayer(a) == sample.Creature;
        if (sameCreature)
        {
            positionAfter = new CNWCObject(sample.Creature).Position;
            drivingAfter = new CNWCCreature(sample.Creature).Driving;
        }
        double dt = _driveTracePreviousValid && sameCreature
            ? (sample.Tick - _driveTracePreviousAt) * 1000.0 / Stopwatch.Frequency : 0.0;
        float dx = _driveTracePreviousValid && sameCreature
            ? positionAfter.X - _driveTracePreviousPosition.X : 0f;
        float dy = _driveTracePreviousValid && sameCreature
            ? positionAfter.Y - _driveTracePreviousPosition.Y : 0f;
        // Only the observer's own history is updated. Zero impact on game movement.
        _driveTracePreviousValid = sameCreature;
        _driveTracePreviousAt = sample.Tick;
        _driveTracePreviousPosition = positionAfter;
        double sinceReleaseMs = _driveTraceReleaseAt > 0
            ? (sample.Tick - _driveTraceReleaseAt) * 1000.0 / Stopwatch.Frequency : -1.0;
        _driveTraceLines++;
        _log.Info(FormattableString.Invariant($"Fix14D-D1: event={sample.Event} t={sample.Tick} release_ms={sinceReleaseMs:F1} mask={sample.Mask} held={(Held ? 1 : 0)} mode={CameraService.Mode} policy={(_engineAborts ? "native" : "explicit-or-none")} drive={sample.DrivingBefore},{drivingAfter} changed={sample.ChangedBefore},{a.DriveChanged} lastsend={sample.SendBefore},{a.DriveLastSend} aborts={sample.AbortCount},{_aborts} msg={(ClientApi.Message() == IntPtr.Zero ? 0 : 1)} same_creature={(sameCreature ? 1 : 0)} pos={positionAfter.X:F3},{positionAfter.Y:F3},{positionAfter.Z:F3} dxy={dx:F3},{dy:F3} dt_ms={dt:F1} native_ms={(end - sample.Tick) * 1000.0 / Stopwatch.Frequency:F2} samples={_driveTraceLines}/{DriveTraceMaxLines}"));
    }

    /// <summary>The forward slots the engine is handed (run = <see cref="EngineLayout.InternalDriveKeys"/>[0], walk =
    /// <see cref="EngineLayout.InternalDriveWalk"/>): a forward drive passes the pressed pair through so the engine's own
    /// walk/run choice stands; without a forward component, non-face still needs a forward slot (run), face none.</summary>
    private static (int run, int walk) ForwardSlots(bool face, float f, int run, int walk) =>
        f > 0f ? (run, walk) : (face ? 0 : 1, 0);

    /// <summary>The heading in degrees (East 0, CCW, [0, 360)) of <c>forward * f + right * s</c> for a camera whose
    /// ground-plane right is (rx, ry).</summary>
    private static float Heading(float rx, float ry, float f, float s) => Degrees(-ry * f + rx * s, rx * f + ry * s);

    private static float Degrees(float x, float y)
    {
        float deg = MathF.Atan2(y, x) / Deg;
        return deg < 0f ? deg + 360f : deg;
    }

    /// <summary>The wire's tenths of a degree.</summary>
    private static int Tenths(float deg) => ((int)MathF.Round(deg * 10f) % WireTenths + WireTenths) % WireTenths;

    /// <summary>Turn <paramref name="from"/> toward <paramref name="to"/> the short way, at most rate*dt degrees (rate 0 = snap).</summary>
    private static float FirstPersonHeading(float from, float to, float rate, float dt) => to;

    private static float Slew(float from, float to, float rate, float dt)
    {
        float d = to - from;
        d -= 360f * MathF.Round(d / 360f);
        if (rate > 0f) d = Math.Clamp(d, -rate * dt, rate * dt);
        float h = from + d;
        return h < 0f ? h + 360f : h >= 360f ? h - 360f : h;
    }

    private static Why Wanted(IntPtr app, out IntPtr cre, out IntPtr cam)
    {
        cre = cam = IntPtr.Zero;
        int mode = CameraService.Mode;
        if (mode < 0) return Why.NoMode;
        CameraModeKnobs m = CameraModes.ByMode[mode];
        if (!m.Enabled.V) return Why.Master;
        if (!m.MovementActive) return Why.Off;
        if (CameraService.GateUp) return Why.Gate;
        IntPtr module = CameraService.Module();
        cam = module == IntPtr.Zero ? IntPtr.Zero : new CNWCModule(module).Camera.Ptr;
        if (cam == IntPtr.Zero) return Why.NoCamera;
        IntPtr mgr = *(IntPtr*)_appMgr;
        IntPtr exo = mgr == IntPtr.Zero ? IntPtr.Zero : *(IntPtr*)mgr;
        cre = exo == IntPtr.Zero ? IntPtr.Zero : _getGameObject(exo, new CClientExoAppInternal(app).PlayerCreatureId);
        if (cre == IntPtr.Zero || new CNWCObject(cre).Type != NameplateNative.TypeCreature) return Why.NoCreature;
        if ((new CNWCCreature(cre).AiFlags & PlayerControlled) == 0 || new CNWCCreature(cre).DriveEnabled == 0) return Why.NotDrivable;
        return Why.Active;
    }

    // ---- the /knobs note (cold) ----

    private static string Report()
    {
        int mode = CameraService.Mode;
        string on = mode < 0 ? "?" : !CameraModes.ByMode[mode].Enabled.V ? "off (master)" : CameraModes.ByMode[mode].MovementActive ? "on" : "off";
        return FormattableString.Invariant(
            $"camera drive: {on} ({(mode < 0 ? "no mode" : CameraModes.ByMode[mode].G.Name)}) heading {_tenths / 10f:0.0} | {(_why == Why.Active ? "active" : "held down: " + WhyNames[(int)_why])} | {_sends} send(s), {_latches} latch(es), {_aborts} abort(s){(mode < 0 ? "" : $", hz {CameraModes.ByMode[mode].Hz.V:0.#} turn {CameraModes.ByMode[mode].Turn.V:0}")}");
    }

    /// <summary>The heading maths and the forward-slot hand-off off-device: the four cardinal keys against a camera
    /// looking north (right = +X), and which forward key the engine sees for each held pair.</summary>
    public static void SelfCheck(ExtenderLog log)
    {
        var check = new Checker(log, "CameraDrive.SelfCheck");
        static int T(float rx, float ry, float f, float s) => Tenths(Heading(rx, ry, f, s));
        check.Expect(T(1, 0, 1, 0) == 900, "W walks north (90°)");
        check.Expect(T(1, 0, -1, 0) == 2700, "S walks south (270°)");
        check.Expect(T(1, 0, 0, 1) == 0, "D walks east (0°)");
        check.Expect(T(1, 0, 0, -1) == 1800, "A walks west (180°)");
        check.Expect(T(1, 0, 1, 1) == 450, "W+D is the 45° diagonal");
        check.Expect(T(0, 1, 1, 0) == 1800, "camera turned to look west: W walks west");
        check.Expect(Tenths(FirstPersonHeading(350f, 10f, 540f, 0f)) == 100, "first-person mouse heading never slews");
        check.Expect(Tenths(Slew(350f, 10f, 540f, 0.01f)) == 3554, "the slew takes the short way across 0 and wraps");
        check.Expect(Tenths(Slew(10f, 350f, 540f, 0.01f)) == 46 && Slew(10f, 350f, 0f, 0.01f) == 350f, "and back; rate 0 snaps");
        check.Expect(Slew(90f, 270f, 540f, 1f) == 270f, "a reach within the budget lands exactly");
        check.Expect(ForwardSlots(false, 1f, 0, 1) == (0, 1) && ForwardSlots(true, 1f, 0, 1) == (0, 1), "the walk key alone walks in both modes");
        check.Expect(ForwardSlots(false, 1f, 1, 0) == (1, 0) && ForwardSlots(true, 1f, 1, 0) == (1, 0), "the run key alone runs");
        check.Expect(ForwardSlots(false, 1f, 1, 1) == (1, 1) && ForwardSlots(true, 1f, 1, 1) == (1, 1), "walk + run held: run wins (the engine checks run first)");
        check.Expect(ForwardSlots(false, 0f, 0, 0) == (1, 0), "strafe alone, non-face: forward run carries the heading");
        check.Expect(ForwardSlots(true, 0f, 0, 0) == (0, 0) && ForwardSlots(true, -1f, 0, 0) == (0, 0), "strafe or back alone, face: no forward key");
        check.Expect(ForwardSlots(false, 0f, 1, 1) == (1, 0), "forward + back cancel with a strafe, non-face: run along the strafe");
        log.Info(check.Ok ? "CameraDrive.SelfCheck: passed" : "CameraDrive.SelfCheck: FAILED");
    }
}
