// BEGIN FIX14D-J4 PUBLICATION NOTES -- comments only; original source follows unchanged.
// MODULE: managed/Services/Camera/CameraService.cs
// PURPOSE: First-person camera orchestration
// SOURCE: validated local NWNCX checkpoint with Fix14D J4 extensions.
// DEPENDENCY: must compile as part of the matching full NWNCX project;
//             source overlay alone is not an independent executable.
//
// DESIGN / SAFETY INVARIANTS:
//   Animated head-eye synchronization, locomotion/attack behavior and C3C
//   local player clearance. The render-only model retreat is restricted to
//   the local first-person view; native world creature position is unchanged.
//
// Provenance: base commit b4b43a54ed68, local mod
// checkpoint 2470f0d27be0, subsequent C3C/D1-D5/R3/J4 overlays.
// This header is explanatory only. The code from the source checkout
// appears byte-for-byte below it after newline/BOM normalization.
// END FIX14D-J4 PUBLICATION NOTES

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using CX.Alloy;
using CX.Engine;
using CX.Alloy.Db;
using CX.Alloy.Seam;
using CX.Framework;
using EngCamera = CX.Engine.Camera;

namespace CX.Services.Camera;

/// <summary>The engine yaw's step between two frames the layer drove: how many went past the jump threshold, and the largest.</summary>
internal sealed class YawWatchState
{
    internal float Prev = float.NaN, Max;
    internal int Jumps;

    /// <summary>Note this frame's yaw; a <paramref name="cut"/> frame (a new behaviour, a weld, a mode switch) is no step.</summary>
    internal void Watch(float yaw, bool cut, float jumpDeg)
    {
        float step = cut || float.IsNaN(Prev) ? 0f : MathF.Abs(yaw - Prev - 360f * MathF.Round((yaw - Prev) / 360f));
        Prev = yaw;
        if (step > jumpDeg) Jumps++;
        if (step > Max) Max = step;
    }

    /// <summary>The period's counts, then zeroed.</summary>
    internal string Period()
    {
        string s = FormattableString.Invariant($"yaw jumps {Jumps} (largest step {Max:0.#} deg)");
        Jumps = 0; Max = 0f;
        return s;
    }
}

/// <summary>
/// The camera layer: chains on the engine's one camera solve, <c>CAurBehaviorCameraFollow::Control</c>, lets it run,
/// then rewrites its answer -- the pose at <c>Camera+0xb0</c>/<c>+0xbc</c> and the view angle at <c>+0x4c4</c> --
/// adding an FOV knob, damped position/rotation/zoom lag, pitch by distance and a sprung rig offset. The behaviour's
/// own yaw/pitch/dist are never written, so locks and cutscenes read the truth. Hot (per world frame), no allocation.
/// </summary>
public sealed unsafe class CameraService : IExtenderService
{
    private static ExtenderLog? _log;
    private static CameraFollowControlFn* _next;
    private static TurnCameraFn _turnOrig;
    private static readonly IntPtr _appMgr = Native.Sym(SymbolMap.AppManager);
    /// <summary>Resolved once: <see cref="Module"/> and <see cref="PlayerCreature"/> are read from inside the
    /// camera solve, so neither takes the lazy resolve's compare per call.</summary>
    private static readonly GetModuleFn _getModule = EngineFn.GetModule;
    /// <inheritdoc cref="_getModule"/>
    private static readonly GetGameObjectFn _getGameObject = EngineFn.GetGameObject;

    /// <summary>Why the layer is (or is not) touching the pose this frame.</summary>
    internal enum Gate { Active, NoModule, NotWorldCamera, Dialog, Cutscene, ClearView, Attached, Locked, Mode, Off }

    internal static readonly string[] GateNames =
        { "active", "no module", "not the world camera", "dialog camera", "cutscene", "clear-view pending",
          "attached elsewhere", "server lock", "unknown camera mode", "CX camera off for this mode" };

    // ---- last solve, for the /knobs note (written hot, read cold) ----
    private static Gate _gate = Gate.NoModule;
    // NPC dialogue may take the engine camera, but Driving keeps the player's last eye orientation.
    // The UI's mouse-capture refusal is independent from this camera-pose gate.
    private static bool _npcDialogHold;
    private static float _npcDialogYaw, _npcDialogPitch;
    private static int _mode = -1;
    private static float _yaw, _pitch, _dist, _fovRead, _outPitch;
    private static Vector3 _pos;
    private static bool _offsetOn, _wantNoCollision, _weSetFlag;

    // ---- recenter state: the policy's clocks ----
    private static float _grace, _idle, _recenterVel;
    private static bool _pursuing;
    /// <summary>Why the recenter did nothing on the last call, for the /knobs note.</summary>
    private enum Hold { Recentering, Off, NoCreature, Orbiting, Grace, Lateral, DeadZone, Idle, Centered, Combat }
    private static readonly string[] HoldNames =
        { "recentering", "off for this mode", "no player creature", "orbiting", "orbit grace", "strafing or backing", "in the dead-zone", "idle", "centered", "in combat, moved by the game" };
    private static Hold _hold = Hold.Off;
    /// <summary>Degrees of error beyond which a swing already under way keeps its side (a target straight behind
    /// the camera has no short way round).</summary>
    private const float TieZone = 150f;

    // ---- lag state, keyed by the behavior object: SetFollow replaces it on every attach / transition ----
    private static IntPtr _lastSelf;
    private static int _lastMode = -1;
    private static bool _welded = true;
    private static float _sYaw, _sPitch, _vYaw, _vPitch, _sDist, _vDist;
    private static Vector3 _sFocus, _vFocus;

    // ---- instruments (logs=1): Control cadence per present, runtime FOV writers ----
    private static int _calls, _callsMin = int.MaxValue, _callsMax, _frames, _fovRewrites;
    /// <summary>Frames the engine's pull-in shortened dist without the user zooming, offset off / on.</summary>
    private static int _pullIns, _pullInsOffset;
    /// <summary>The yaw's frame-to-frame step while the layer drives the camera, for the period line.</summary>
    private static YawWatchState _yawWatch = new();
    /// <summary>A step past this many degrees in one frame is a jump: the "snaps to another angle" players report.</summary>
    private const float JumpDeg = 30f;
    private static float _distAfter = float.NaN;
    private static float _fovWritten = float.NaN, _fovFirst = float.NaN;
    private static bool _live, _probeOk;

    private const float Deg = MathF.PI / 180f;
    /// <summary>Pitch limits when the behavior's own clamp is off: the full sphere short of the poles.</summary>
    private const float PitchFloor = 0.5f, PitchCeil = 179.5f;
    /// <summary>The recenter's ease: velocity = error * this, capped at the rate knob, so the swing slows into place
    /// instead of the engine's hard stop at 1°.</summary>
    private const float EaseGain = 3f;
    /// <summary>Where a recenter stops, degrees (the engine's own threshold).</summary>
    private const float Settled = 1f;
    private const byte TypeCreature = 5;

    public void Initialize(ExtenderLog log, HookService hooks)
    {
        _log = log;
        CameraKnobs.SelfCheck(log);
        SelfCheck(log);
        if (Settings.Raw("driving.fov") != null && Settings.Raw("driving.hfov") == null)
            log.Always("EFP: Driving starts at 90 degrees horizontal. Set driving.hfov to change it. The old driving.fov key is retained for rollback.");
        if (!EngineLayout.Require(log, "CameraService", "CAurBehavior", "CAurBehaviorCameraFollow", "CNWCModule",
                                  "CClientExoAppInternal", "CClientOptions", "Camera", "CNWCObject")) return;
        if (!SymbolMap.Require(log, "CameraService", SymbolMap.CameraFollowControl, SymbolMap.AppManager,
                               SymbolMap.GetModule, SymbolMap.GetGameObject)) return;
        // The one engine-side chain that can be ENTERED with a facade. The follow behaviour the game installs is a
        // real engine-layout CAurBehaviorCameraFollow, so its Control is this hooked function; forwarding to `next`
        // would reach the engine's own solve, which reads the owner at behavior+0x18 -- a facade with Alloy on.
        // DbAnim solves camera-follow over the database's columns instead, so funchook is not used there at all:
        // the layer takes the two edges DbAnimCamera offers around that solve, the same two places in the frame.
        if (CX.Alloy.Renderer.On)
        {
            DbAnimCamera.FeelBefore = &DbBefore;
            DbAnimCamera.FeelAfter = &DbAfter;
            log.Info("CameraService: layered on the scene database's own camera-follow solve (CX-120)");
        }
        else
        {
            _next = hooks.ChainCameraFollowControl(&OnControl, 10);
            if (_next == null) { log.Info("CameraService: standing down (Control chain refused)"); return; }
            log.Info("CameraService: chained on CAurBehaviorCameraFollow::Control");
        }

        if (SymbolMap.Require(log, "CameraService.turn", SymbolMap.TurnCamera))
        {
            _turnOrig = hooks.InstallTurnCamera(&OnTurnCamera);
            log.Info(_turnOrig == null ? "CameraService: TurnCamera hook refused -- the pull-in keeps predicting a drag's turn as a tilt"
                                       : "CameraService: hooked CNWCModule::TurnCamera (the pull-in's predicted impulses)");
        }
        FrameRegistry.Global.Register(FramePhase.PostPresent, 50, OnFrameEnd, "CameraService", log);
        KnobSurface.Note(Report);
        KnobSurface.Note(FirstPersonVisibility.Diagnostics);
        FirstPersonModelProbe.Attach(log);
        UniversalEyeClearance.Configure(log);
        KnobSurface.Note(FirstPersonWorldGuard.Diagnostics);
        log.Info("EFP M11 combat candidate: ADR-002 animation-aware eye; no Driving wall retreat; native movement unchanged");
        KnobSurface.Note(HeadBoneCamera.Diagnostics);
        KnobSurface.Note(JumpPositionService.Diagnostics);
        SceneRay.Init();
    }

    // ---- the DB-mode edges -------------------------------------------------------------------
    //
    // DbAnimCamera.Animate IS a camera's whole step (a camera has no animations of its own), so these two
    // calls sit exactly where the funchook chain's before/after halves sat: the recenter's yaw velocity is
    // written into the behaviour field the solve is about to consume, and the pose rewrite runs on the answer.

    /// <summary>The pre-solve edge: <see cref="Recenter"/>, plus the engine-pull-in instrument whose
    /// comparison needs the behaviour's distance BEFORE the solve overwrites it.</summary>
    private static void DbBefore(IntPtr self, float dt)
    {
        FirstCall();
        IntPtr target = new CAurBehaviorCameraFollow(self).Target;
        if (target == IntPtr.Zero) return;
        BeforeWorldCameraJump(self, dt);
        var b = new CAurBehaviorCameraFollow(self);
        if (!float.IsNaN(_distAfter) && b.ZoomVel == 0f && b.Dist < _distAfter - 1e-4f)
        { if (_offsetOn) _pullInsOffset++; else _pullIns++; }
        if (_probeOk && !FreeCameraService.Active) Recenter(self, dt);
    }

    /// <summary>The post-solve edge: the pose rewrite, on the pose <c>DbAnim.CameraFollow</c> just wrote into
    /// the camera's object record.</summary>
    private static void DbAfter(IntPtr self, float dt)
    {
        _calls++;
        var b = new CAurBehaviorCameraFollow(self);
        if (b.Target == IntPtr.Zero) { _distAfter = float.NaN; return; }
        _distAfter = b.Dist;
        if (!_probeOk) return;
        Adjust(self, dt);
        SettleCollision(Module());
        ClearPredicted(Module());
    }

    /// <summary>The one-shot boot probe of the module rows -- Windows offsets get a probe, not a hope. It runs on
    /// the first solve to begin, or -- with Alloy off -- on the first <c>Control</c> to return, the same frame.</summary>
    private static void FirstCall()
    {
        if (_live) return;
        _live = true;
        _probeOk = EngineLayout.Probe("CNWCModule", Module(), _log);
        _log?.Info(_probeOk ? "CameraService: first Control -- hook is LIVE"
                            : "CameraService: layout probe failed -- passing the engine's answer through");
    }

    // ---- the hook ---------------------------------------------------------------------------

    [UnmanagedCallersOnly]
    private static int OnControl(IntPtr self, float dt)
    {
        var b = new CAurBehaviorCameraFollow(self);
        // Read BEFORE the call: with no target the engine detaches (owner->SetBehavior(0)) and `self` is freed.
        IntPtr target = b.Target;
        if (target != IntPtr.Zero) BeforeWorldCameraJump(self, dt);
        if (target != IntPtr.Zero && !float.IsNaN(_distAfter) && b.ZoomVel == 0f
            && b.Dist < _distAfter - 1e-4f) { if (_offsetOn) _pullInsOffset++; else _pullIns++; }
        // Before the solve: the velocity is consumed by this call (the engine's chase writes it in the same slot).
        if (target != IntPtr.Zero && _probeOk && !FreeCameraService.Active) Recenter(self, dt);
        int r = (*_next)(self, dt);
        _calls++;
        if (target == IntPtr.Zero) { _distAfter = float.NaN; return r; }
        _distAfter = b.Dist;
        FirstCall();
        if (_probeOk) { Adjust(self, dt); SettleCollision(Module()); ClearPredicted(Module()); }
        return r;
    }

    /// <summary>The camera pull-in predicts next frame's pose from the module's impulse pair, which the engine reads for
    /// yaw at a slot <c>TurnCamera</c> never writes and for pitch at the slot it does: a drag's turn is predicted as a
    /// tilt, a cast from that wrong pose snaps the camera in, and the value outlives the drag. The yaw goes where the
    /// predictor reads it and the pitch is put back.</summary>
    [UnmanagedCallersOnly]
    private static void OnTurnCamera(IntPtr module, float deg, int impulse)
    {
        if (impulse == 0 || module == IntPtr.Zero) { _turnOrig(module, deg, impulse); return; }
        var mod = new CNWCModule(module);
        float pitch = mod.PredictPitchImpulse;
        _turnOrig(module, deg, impulse);
        float wrote = mod.PredictPitchImpulse;
        if (wrote != pitch) { mod.PredictYawImpulse = wrote; mod.PredictPitchImpulse = pitch; }
    }

    /// <summary>The world camera's solve has consumed this frame's impulses: the predictor's copies go too, or the
    /// last drag's stay in every prediction after it (only the module's constructor ever clears them).</summary>
    private static void ClearPredicted(IntPtr module)
    {
        if (module == IntPtr.Zero || _gate == Gate.NotWorldCamera) return;
        var mod = new CNWCModule(module);
        mod.PredictYawImpulse = 0f;
        mod.PredictPitchImpulse = 0f;
    }

    /// <summary>The one writer of <c>CAMERA_FLAG_DISABLE_COLLISION</c>: set while an offset wants the engine's
    /// pull-in off, cleared only if this session set it, never rewritten when it already holds -- the server's
    /// own bits stay untouched.</summary>
    public static void SettleCollision(IntPtr module)
    {
        if (module == IntPtr.Zero) return;
        var mod = new CNWCModule(module);
        SettleFlag(ref mod.CameraFlags, _wantNoCollision, ref _weSetFlag);
    }

    /// <summary>One settle of the flag word <paramref name="flags"/>: set while the rig wants the pull-in off,
    /// cleared only when <paramref name="weSet"/> says this session set it, untouched when it already holds.</summary>
    internal static void SettleFlag(ref int flags, bool rigWantsOff, ref bool weSet)
    {
        if (rigWantsOff)
        {
            if ((flags & EngineLayout.CameraFlagDisableCollision) == 0) { flags |= EngineLayout.CameraFlagDisableCollision; weSet = true; }
        }
        else if (weSet) { flags &= ~EngineLayout.CameraFlagDisableCollision; weSet = false; }
    }

    /// <summary>Where the layer reads and writes the camera pose. With Alloy off it is the engine's one
    /// <c>Camera</c> object; with Alloy on (ADR 0028) a camera is split three ways and
    /// <see cref="DbCamera.PosOf"/>/<c>RotOf</c> are the truth -- a write through the engine view would land in the
    /// layout-compatible shell alone, which <c>DbCamera.PublishShell</c> overwrites from the columns next frame.</summary>
    internal readonly struct CamSink
    {
        private readonly IntPtr _cam;
        private readonly DbId _db;
        private CamSink(IntPtr cam, DbId db) { _cam = cam; _db = db; }

        /// <summary>The sink for the camera the game holds at <paramref name="cam"/> -- in DB mode its facade,
        /// which resolves back to the record.</summary>
        internal static CamSink Of(IntPtr cam)
            => CX.Alloy.Renderer.On ? new CamSink(cam, Facade.CameraId(cam)) : new CamSink(cam, default);

        /// <summary>False when DB mode handed us a camera pointer that is not a live camera facade: the layer
        /// has nowhere to write and says so rather than writing into the shell the next frame discards.</summary>
        internal bool Ok => CX.Alloy.Renderer.On ? SceneDb.Cameras.Valid(_db) : _cam != IntPtr.Zero;

        internal Vector3 Pos => CX.Alloy.Renderer.On ? DbCamera.PosOf(_db) : new EngCamera(_cam).Pos;
        internal float ViewAngle => CX.Alloy.Renderer.On ? DbCamera.ViewAngleOf(_db) : new EngCamera(_cam).ViewAngle;
        internal DbId DbCameraId => _db;

        internal bool TryDrivingFov(float horizontal, out float vertical)
        {
            SeamFrame.ReadViewport(out float x, out float y, out float w, out float h);
            if (_db.Value != 0)
            {
                GuiUpscale.Ask(_db, x, y, w, h, SeamFrame.ReadGuiScale(), out var upscale);
                if (DbCamera.TryViewRect(_db, x, y, w, h, in upscale, out _, out _, out _, out _, out float aspect, out _))
                    return TryVerticalFov(horizontal, aspect, out vertical);
                vertical = float.NaN;
                return false;
            }

            var camera = new EngCamera(_cam);
            if (camera.ViewW != 0f || camera.ViewH != 0f) { w = camera.ViewW; h = camera.ViewH; }
            return TryVerticalFov(horizontal, w > 0f && h > 0f ? w / h : float.NaN, out vertical);
        }

        internal void Place(Vector3 pos, Quaternion rot)
        {
            if (!CX.Alloy.Renderer.On) { var c = new EngCamera(_cam); c.Rot = rot; c.Pos = pos; return; }
            DbCamera.SetOrientation(_db, rot);
            DbCamera.SetPosition(_db, pos);
            // ...and into the shell now, not at the next frame's walk: the readers have to see this write in
            // the frame it happens, and the nameplate fade and the aim assist's projector are two of them.
            DbCamera.Publish(_db);
        }

        internal void SetViewAngle(float degrees)
        {
            if (CX.Alloy.Renderer.On) DbCamera.SetViewAngle(_db, degrees);
            else new EngCamera(_cam).ViewAngle = degrees;
        }
    }

    internal static bool TryVerticalFov(float horizontal, float aspect, out float vertical)
    {
        vertical = float.NaN;
        if (!(horizontal > 0f && horizontal < 180f && aspect > 0f) || !float.IsFinite(aspect)) return false;
        vertical = MathF.Atan2(MathF.Tan(horizontal * Deg * 0.5f), aspect) * (2f / Deg);
        return vertical > 0f && vertical < 180f;
    }

    /// <summary>One-shot: the layer had a pose to write and no live camera to write it to (DB mode only).</summary>
    private static bool _noSinkSaid;

    // Only the world camera advances jumping; the game must remain the
    // authority for the camera's rotation and follow relationship.
    private static void BeforeWorldCameraJump(IntPtr self, float dt)
    {
        IntPtr module = Module();
        if (module == IntPtr.Zero || new CAurBehavior(self).OwnerCamera != new CNWCModule(module).Camera.Ptr) return;
        JumpPositionService.Tick(dt, true);
        // Prevent first-person native pull-in from colliding with the body.
        if (CameraService.Mode == 2 && CameraModes.Driving.Enabled.V
            && CameraModes.Driving.FirstPersonActive && MouseLook.ActionEnabled
            && !FreeCameraService.Active)
        {
            _wantNoCollision = true;
            SettleCollision(module);
        }
    }

    // ADR-002: the eye may follow the animated rig, never world collision.
    private static IntPtr _eyePlayer, _eyeArea;
    private static bool _eyeTracking;
    private static int _eyeTraceCount, _eyeLastAnim = -1;
    private static bool _eyeLastTracked;
    private static JumpEyeHeight _jumpEyeHeight;
    private static (IntPtr Camera, IntPtr Player, IntPtr Area) _jumpEyeOwner;

    private static void ResetJumpEye()
    {
        _jumpEyeHeight.Reset();
        _jumpEyeOwner = default;
    }

    private static void SetJumpEyeHeight(IntPtr camera, IntPtr player, float actorZ,
                                         bool airborne, float dt, ref Vector3 eye)
    {
        IntPtr module = Module();
        IntPtr area = module == IntPtr.Zero ? IntPtr.Zero : new CNWCModule(module).CurrentArea.Ptr;
        if (area == IntPtr.Zero || !MouseLookService.ActionHeld)
        {
            ResetJumpEye();
            return;
        }
        var owner = (camera, player, area);
        if (_jumpEyeOwner != owner)
        {
            _jumpEyeHeight.Reset();
            _jumpEyeOwner = owner;
        }
        eye.Z = _jumpEyeHeight.Resolve(actorZ, eye.Z, airborne, dt);
    }

    private static void ResetAnimatedEye()
    {
        HeadBoneCamera.ResetPresentation();
        AnimationCameraMotion.Reset();
        UniversalEyeClearance.ResetPresentation();
        _eyePlayer = _eyeArea = IntPtr.Zero;
        _eyeTracking = false;
    }

    private static bool FiniteEye(Vector3 p, Quaternion q) =>
        float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z) &&
        float.IsFinite(q.X) && float.IsFinite(q.Y) && float.IsFinite(q.Z) && float.IsFinite(q.W) &&
        float.IsFinite(q.LengthSquared()) && q.LengthSquared() > 0.5f;

    // Use the same live eye pose on the ground and in flight. HeadWorld already includes world travel.
    private static bool AnimatedEyeAllowed(bool dialog, bool validArea) =>
        !dialog && validArea;

    private static bool RestoreAnimatedEye(IntPtr player, float dt, bool dialog, Vector3 fallback,
                                           ref Vector3 eye, ref Quaternion q)
    {
        IntPtr module = Module();
        IntPtr area = module == IntPtr.Zero ? IntPtr.Zero : new CNWCModule(module).CurrentArea.Ptr;
        if (!AnimatedEyeAllowed(dialog, area != IntPtr.Zero))
        {
            if (_eyeTracking || _eyePlayer != IntPtr.Zero) ResetAnimatedEye();
            eye = fallback;
            return false;
        }
        if (_eyePlayer != player || _eyeArea != area)
        {
            ResetAnimatedEye();
            _eyePlayer = player; _eyeArea = area;
        }
        Quaternion aim = q;
        // Keep the historical calibrated model dock as a sampling reference;
        // the direct head position replaces it, never adds world translation twice.
        if (!HeadBoneCamera.Apply(player, dt, ref eye, q, out var rig, turnCharacter: false))
        {
            if (_eyeTracking) ResetAnimatedEye();
            eye = fallback;
            return false;
        }
        JumpTimingTrace.Mark("eye_head", eye);
        AnimationCameraMotion.Apply(true, player, dt, ref eye, ref q, rig);
        JumpTimingTrace.Mark("eye_anim", eye);
        HeadBoneCamera.MaintainHeadClearance(player, ref eye, q, rig);
        JumpTimingTrace.Mark("eye_clear", eye);
        // The old locomotion tether and world retreat remain bypassed in Driving.
        // Keep the native jump/drive behavior and let local model clearance run last.
        if (!FiniteEye(eye, q))
        {
            ResetAnimatedEye();
            eye = fallback; q = aim;
            return false;
        }
        _eyeTracking = true;
        return true;
    }

    private static void TraceAnimatedEye(IntPtr player, bool tracked, Vector3 fallback, Vector3 eye, Vector3 shift)
    {
        if (_log == null || _eyeTraceCount >= 120) return;
        int anim = new CNWCObject(player).Animation;
        if (_eyeTraceCount != 0 && anim == _eyeLastAnim && tracked == _eyeLastTracked) return;
        _eyeLastAnim = anim; _eyeLastTracked = tracked; _eyeTraceCount++;
        _log.Info(FormattableString.Invariant($"[efpcombat] anim={anim} tracked={(tracked ? 1 : 0)} eyeDelta={Vector3.Distance(fallback, eye):F3} modelShift={shift.Length():F3} samples={_eyeTraceCount}/120"));
    }

    private static Vector3 PlayerModelAnchor(IntPtr player)
    {
        Vector3 actor = new CNWCObject(player).Position;
        IntPtr body = new CNWCCreature(player).GetModel(0xff, 1);
        if (body == IntPtr.Zero) return actor;
        Vector3 model = new Gob(body).Position;
        if (!float.IsFinite(model.X) || !float.IsFinite(model.Y) || !float.IsFinite(model.Z)
            || Vector3.DistanceSquared(actor, model) > 4f)
            return actor;
        return model;
    }

    private static void Adjust(IntPtr self, float dt)
    {
        var b = new CAurBehaviorCameraFollow(self);
        IntPtr cam = new CAurBehavior(self).OwnerCamera;
        CamSink c = CamSink.Of(cam);
        if (!c.Ok)
        {
            if (!_noSinkSaid)
            {
                _noSinkSaid = true;
                _log?.Always("CameraService: the follow behaviour's owner is not a live camera -- the camera "
                           + "feel (ease, recenter, FOV, offsets) is NOT being applied");
            }
            return;
        }
        Gate g = Check(self, cam, out int mode);
        _gate = g; _mode = mode;
        // The engine changes follow yaw/pitch for NPC dialogue. Lock the player's last
        // first-person look while its conversation UI is visible, including the exit edge.
        bool fpDialog = g == Gate.Active && mode == 2 && !FreeCameraService.Active && NpcDialogActive;
        if (g != Gate.NotWorldCamera && (g != Gate.Active || mode != 2 || fpDialog
            || FreeCameraService.Active || !CameraModes.Driving.FirstPersonActive || !MouseLook.ActionEnabled))
            ResetJumpEye();
        if (fpDialog)
        {
            if (!_npcDialogHold)
            {
                _npcDialogYaw = _lastMode == 2 ? _sYaw : b.Yaw;
                _npcDialogPitch = _lastMode == 2 ? _sPitch : b.Pitch;
                _npcDialogHold = true;
                _log?.Info("[fpdialog] Driving eye camera held at pre-dialog yaw/pitch; cursor stays available");
            }
            b.Yaw = _npcDialogYaw; b.Pitch = _npcDialogPitch;
            b.YawVel = 0f; b.YawImpulse = 0f; b.PitchImpulse = 0f;
        }
        else if (_npcDialogHold)
        {
            // Do not inherit the engine's cinematic turn on the first frame after closing dialogue.
            if (g == Gate.Active && mode == 2 && !FreeCameraService.Active)
            {
                b.Yaw = _npcDialogYaw; b.Pitch = _npcDialogPitch;
                b.YawVel = 0f; b.YawImpulse = 0f; b.PitchImpulse = 0f;
            }
            _npcDialogHold = false;
            _log?.Info("[fpdialog] dialogue finished; normal first-person mouse look resumed");
        }
        // Phase 3.1: jump is stepped BEFORE camera follow, not during Adjust.
        _yaw = b.Yaw; _pitch = b.Pitch; _dist = b.Dist;
        _fovRead = c.ViewAngle;
        _pos = c.Pos;
        if (FreeCameraService.Active)
        {
            // The free camera owns the pose; the frame it lets go is a weld (snap + cut) like any gate's.
            // _fovWritten is kept: Leave() puts the entry angle back, which is the layer's last write or nothing.
            FreeCameraService.Frame(c, g, dt);
            if (FreeCameraService.Active) { if (_eyePlayer != IntPtr.Zero) ResetAnimatedEye(); _welded = true; _wantNoCollision = true; _offsetOn = false; return; }
        }
        if (g != Gate.Active)
        {
            if (g != Gate.NotWorldCamera) { JumpPreview.Reset(); if (_eyePlayer != IntPtr.Zero) ResetAnimatedEye(); }
            // Off is enterable by the free camera: the seed it reads (Rendered) must be the engine's pose, not a stale lag.
            if (g == Gate.Off) { RestoreFov(c); _sYaw = _yaw; _outPitch = _pitch; }
            _welded = true; _offsetOn = _wantNoCollision = false; _yawWatch.Prev = float.NaN; return;
        }

        // Anything rewriting the view angle between our writes shows up here.
        if (!float.IsNaN(_fovWritten) && _fovRead != _fovWritten) _fovRewrites++;
        if (float.IsNaN(_fovFirst)) _fovFirst = _fovRead;

        _yawWatch.Watch(_yaw, self != _lastSelf || _welded || mode != _lastMode, JumpDeg);
        CameraModeKnobs m = CameraModes.ByMode[mode];
        Vector3 focus = b.Focus;
        // A mode switch resets the engine's dist/pitch (+0x25c): that frame is a cut, not something to lag through.
        if (mode != _lastMode) { _lastMode = mode; _welded = true; }
        if (self != _lastSelf || _welded)
        {
            // A new behavior (SetFollow) or the frame after a gate: snap, and tell Alloy the history is stale.
            _lastSelf = self; _welded = false;
            _sYaw = _yaw; _sPitch = _pitch; _sDist = _dist; _sFocus = focus; _vYaw = _vPitch = _vDist = 0; _vFocus = default;
            AlloyRenderer.CameraCut();
        }
        float lagPos = m.PositionLag, lagRot = m.RotationLag, lagZoom = m.ZoomLag;
        _sFocus = lagPos > 0 ? SmoothDamp(_sFocus, focus, ref _vFocus, lagPos, dt) : focus;
        if (lagRot > 0)
        {
            _sYaw = SmoothDamp(_sYaw, _sYaw + Wrap(_yaw - _sYaw), ref _vYaw, lagRot, dt);
            _sPitch = SmoothDamp(_sPitch, _pitch, ref _vPitch, lagRot, dt);
        }
        else { _sYaw = _yaw; _sPitch = _pitch; }
        _sDist = lagZoom > 0 ? SmoothDamp(_sDist, _dist, ref _vDist, lagZoom, dt) : _dist;

        // The curve stays inside the behavior's own pitch range (settings.tml [camera.limits] lands there), not a
        // range of ours: a max past 90 is the player's to have.
        float lo = PitchFloor, hi = PitchCeil;
        if (b.PitchClamp != 0f) { lo = b.PitchMin[0]; hi = b.PitchMin[1]; }
        float pitch = Math.Clamp(mode == 2 && m.FirstPersonActive ? _sPitch :
            _sPitch + m.PitchCurve.V * (_sDist - m.PitchRef.V), lo, hi);
        _outPitch = pitch;
        Quaternion q = Pose(_sYaw, pitch);
        if (mode != 2 || !m.FirstPersonActive)
        {
            JumpPreview.Reset();
            if (_eyePlayer != IntPtr.Zero) ResetAnimatedEye();
        }
        // Use the player actor's *world position*, not the orbit's follow focus:
        // turning or pitching cannot move the camera in a circle around the feet.
        // This is a calibrated eye height, NOT a head-bone attachment.
        if (m.FirstPersonActive && MouseLook.ActionEnabled)
        {
            IntPtr player = PlayerCreature();
            if (player != IntPtr.Zero)
            {
                // Horizontal-only forward offset: looking up/down must not lift or lower the eyes.
                Vector3 back = Forward(q);
                back.Z = 0f;
                float len = back.Length();
                back = len > 1e-4f ? back / len : Vector3.UnitY;
                // Dock to the visible model root, rather than a potentially
                // stale creature prediction inside the camera's own update.
                Vector3 feet = PlayerModelAnchor(player);
                Vector3 eye = feet + Vector3.UnitZ * m.EyeHeight.V
                              - back * m.EyeForward.V;
                FirstPersonVisibility.Publish(player);
                Vector3 actor = new CNWCObject(player).Position;
                Vector3 fallback = actor + Vector3.UnitZ * m.EyeHeight.V;
                bool airborne = false;
                bool tracked = false;
                if (mode == 2)
                {
                    if (!fpDialog) HeadBoneCamera.TurnCharacter(player, q);
                    FirstPersonWorldGuard.ClearCameraContact();
                    airborne = JumpPositionService.AirborneFor(player);
                    if (!fpDialog)
                    {
                        JumpTimingTrace.Mark("model", feet, actor, eye, x: dt, y: airborne ? 1 : 0);
                        try { JumpPresentationSync.ObserveCamera(player, actor); }
                        catch (Exception) { /* Observation only. */ }
                    }
                    tracked = RestoreAnimatedEye(player, dt, fpDialog, fallback, ref eye, ref q);
                    if (!fpDialog) SetJumpEyeHeight(cam, player, actor.Z, airborne, dt, ref eye);
                }
                else
                {
                    HeadBoneCamera.Apply(player, dt, ref eye, q);
                    AnimationCameraMotion.Apply(true, player, dt, ref eye, ref q);
                    HeadBoneCamera.MaintainHeadClearance(player, ref eye, q);
                    HeadBoneCamera.KeepMovementModelBehindEye(player, dt, ref eye, q);
                    FirstPersonWorldGuard.Resolve(player, ref eye, q);
                }
                // Same-frame render-only body/attachment clearance against the final eye.
                Vector3 localVisualCorrection = UniversalEyeClearance.Apply(player, eye, q,
                    mode == 2 ? Vector3.Zero : FirstPersonWorldGuard.LastEyeCorrection, out bool validatedCore);
                FirstPersonVisibility.PublishEyeCollision(player, localVisualCorrection, validatedCore);
                if (mode == 2) TraceAnimatedEye(player, tracked, fallback, eye, localVisualCorrection);
#if CX_WALL_CAPTURE
                if (mode == 2 && !fpDialog && _log != null)
                    PeninsulaWallTrace.Solve(_log, c.DbCameraId, actor, new CNWCCreature(player).DesiredPos, eye);
#endif
#if CX_CONTACT_CAPTURE
                if (mode == 2 && !fpDialog && _log != null)
                    CX.Services.WorldCollision.WallFrameTrace.Track(_log, player, c.DbCameraId,
                        FirstPersonVisibility.TrackedBody, actor, new CNWCCreature(player).DesiredPos, eye);
#endif
                c.Place(eye, q);
                _pos = eye;
                _offsetOn = false;
                _wantNoCollision = true;
                float eyeFov = m.Fov.V;
                if (mode != 2 || c.TryDrivingFov(eyeFov, out eyeFov))
                {
                    c.SetViewAngle(eyeFov);
                    _fovWritten = eyeFov;
                }
#if CX_CAMERA_MOTION_REVIEW
                if (mode == 2 && !fpDialog && !airborne && _log != null)
                    CX.Services.WorldCollision.CameraMotionReview.Track(_log,player,c.DbCameraId,
                        FirstPersonVisibility.TrackedBody,actor,eye);
#endif
                if (mode == 2 && !fpDialog)
                    JumpTimingTrace.Mark("visual_clearance", localVisualCorrection, eye, actor, x: validatedCore ? 1 : 0);
                if (mode == 2 && !fpDialog && JumpFramingTrace.CaptureEnabled && _log is { } log)
                    JumpFramingTrace.Solved(log, cam, c.DbCameraId, player, airborne, tracked,
                        actor, eye, q, eyeFov, _fovRead, c.ViewAngle);
                return;
            }
        }
        ResetJumpEye();
        if (_eyePlayer != IntPtr.Zero) ResetAnimatedEye();
        Vector3 pos = _sFocus + _sDist * Forward(q);
        pos = Rig(pos, q, m.OffsetX.V, m.OffsetY.V, out _offsetOn);
        _wantNoCollision = _offsetOn;
        c.Place(pos, q);
        _pos = pos;
        // No magic zero (ADR 0025): the slider is written whenever the layer drives the mode.
        if (mode != 2)
        {
            float fov = m.Fov.V;
            c.SetViewAngle(fov); _fovWritten = fov;
        }
    }

    /// <summary>Where the camera goes for the rig at <paramref name="pos"/> with the mode's offsets: the full rig,
    /// whatever stands in the way. <paramref name="offsetOn"/> is whether either offset is on.</summary>
    internal static Vector3 Rig(Vector3 pos, Quaternion q, float offX, float offY, out bool offsetOn)
    {
        offsetOn = offX != 0f || offY != 0f;
        return offsetOn ? pos + offX * Right(q) + offY * Vector3.UnitZ : pos;
    }

    /// <summary>The mode's master went off, or the mode changed into one whose master is off, with the layer's
    /// view angle still in the camera. <c>Camera+0x4c4</c> has no engine restorer, so the first angle read goes back,
    /// once, and the frame is a cut. NaN = the layer never wrote it (nothing to restore); the on edge needs nothing
    /// here, <see cref="Adjust"/> writes the slider again on its first Active frame.</summary>
    private static void RestoreFov(in CamSink cam)
    {
        if (float.IsNaN(_fovWritten)) return;
        cam.SetViewAngle(_fovFirst);
        _fovWritten = float.NaN;
        AlloyRenderer.CameraCut();
    }

    /// <summary>The auto-recenter, in place of the engine's chase. Runs before Control on the world camera's
    /// behavior: the engine's own chase is held down through the two module flags it honours
    /// (<see cref="EngineLayout.ModuleChaseSuppressed"/> up, its idle edge down) and the policy adds a yaw velocity
    /// in the slot it would have used. Any yaw the user put in this frame suspends it and starts the grace clock.</summary>
    private static void Recenter(IntPtr self, float dt)
    {
        var b = new CAurBehaviorCameraFollow(self);
        Gate g = Check(self, new CAurBehavior(self).OwnerCamera, out int mode);
        if (g != Gate.Active)
        {
            if (g != Gate.NotWorldCamera) { _pursuing = false; _recenterVel = 0f; }
            if (g == Gate.Off) _hold = Hold.Off;
            return;
        }
        CameraModeKnobs m = CameraModes.ByMode[mode];
        if (m.PinYaw.V >= 0f) { b.Yaw = m.PinYaw.V; b.YawVel = 0f; b.YawImpulse = 0f; }
        bool enteringFirstPerson = MouseLookService.TakeEntryPitch();
        if (m.PinPitch.V >= 0f) b.Pitch = m.PinPitch.V;
        else if (enteringFirstPerson && m.EntryPitch.V >= 0f)
        {
            b.Pitch = m.EntryPitch.V;
            b.PitchImpulse = 0f;
        }
        if (m.PinDist.V >= 0f) { b.Dist = m.PinDist.V; b.ZoomVel = 0f; }
        bool aim = TabTargetService.AimPoint(out float ax, out float ay, out float az);
        if (!aim) _aimBase = float.NaN;
        // Keep the first-person view controlled by mouse, never by motion or turn keys.
        if (!aim && mode == 2 && m.FirstPersonActive && MouseLook.ActionEnabled)
        {
            var chase = new CNWCModule(Module());
            chase.ChaseSuppressed = 1;
            chase.ChaseWasIdle = 0;
            _hold = Hold.Off; _pursuing = false; _recenterVel = 0f;
            return;
        }
        if (!aim && !m.Recenter.V) { _hold = Hold.Off; _pursuing = false; return; }
        var mod = new CNWCModule(Module());
        mod.ChaseSuppressed = 1;
        mod.ChaseWasIdle = 0;
        ref float vel = ref b.YawVel;
        // Face mode: the turn keys are a keyboard orbit (yaw + is left, facing north = 0, east = -90).
        if (CameraDriveService.TurnAxis != 0) vel += CameraDriveService.TurnAxis * m.KeyTurn.V;
        bool orbiting = vel != 0f || b.YawImpulse != 0f;
        if (aim)
        {
            // The tab-target's aim: the camera looks from behind the player toward the target, fast and
            // with no dead zone, grace, movement, idle or orbit gate -- the hand's impulse still adds, the aim's
            // velocity pulls the view back. The lock key (or a cleared lock) is what ends a lock-on.
            IntPtr me = PlayerCreature();
            if (me == IntPtr.Zero) { _hold = Hold.NoCreature; return; }
            Vector3 pp = new CNWCObject(me).Position;
            float dx = ax - pp.X, dy = ay - pp.Y;
            Pursue(self, FacingYaw(dx, dy), AimRate, 0f, AimGain, out bool settled);
            if (float.IsNaN(_aimBase)) _aimBase = b.Pitch;
            _aimBase += b.PitchImpulse;
            bool tilted = PursuePitch(self, AimPitch(self, MathF.Sqrt(dx * dx + dy * dy), az - pp.Z, TabTarget.Tilt.V, ref _aimBase));
            if (settled && tilted) TabTargetService.AimSettled();
            return;
        }
        if (orbiting)
        {
            _grace = m.Grace.V; _idle = 0f; _pursuing = false; _recenterVel = 0f; _hold = Hold.Orbiting; return;
        }
        if (_grace > 0f) { _grace -= dt; _idle = 0f; _hold = Hold.Grace; return; }
        IntPtr cre = PlayerCreature();
        if (cre == IntPtr.Zero) { _hold = Hold.NoCreature; return; }
        float rate;
        if (Locomotion(new CNWCObject(cre).Animation))
        {
            _idle = 0f;
            if (new CNWCCreature(cre).CombatState != 0 && !CameraDriveService.Held) { _pursuing = false; _hold = Hold.Combat; return; }
            if (CameraDriveService.NoForward) { _pursuing = false; _hold = Hold.Lateral; return; }
            rate = m.Rate.V;
        }
        else
        {
            _idle += dt;
            float idle = m.Idle.V;
            if (idle <= 0f || _idle < idle) { _pursuing = false; _hold = Hold.Idle; return; }
            rate = m.IdleRate.V;
        }
        Vector3 ori = new CNWCObject(cre).Orientation;
        Pursue(self, FacingYaw(ori.X, ori.Y), rate, rate == m.Rate.V ? m.DeadZone.V : 0f, EaseGain, out _);
    }

    /// <summary>The tab-target aim's swing: twice the default recenter ceiling and a stiffer ease, so a 90°
    /// turn lands in well under half a second -- a look, not a drift.</summary>
    private const float AimRate = 720f, AimGain = 8f;

    /// <summary>The aim's pitch: <paramref name="basePitch"/> unless that puts the target more than
    /// <paramref name="band"/>° off the middle of the view -- then the nearest pitch holding it on the band's edge.
    /// With the camera at <c>(d sin p, d cos p)</c> (pitch from vertical) looking at the focus, a target <c>r</c> out
    /// and <c>h</c> up sits <c>atan2(h-d cos p, r+d sin p)-(p-90)</c> above the centre, falling in p: hence bisection.</summary>
    private static float AimPitch(IntPtr self, float r, float h, float band, ref float basePitch)
    {
        var b = new CAurBehaviorCameraFollow(self);
        float d = b.Dist;
        float lo = PitchFloor, hi = PitchCeil;
        if (b.PitchClamp != 0f) { lo = b.PitchMin[0]; hi = b.PitchMin[1]; }
        basePitch = Math.Clamp(basePitch, lo, hi);
        float e = Elevation(basePitch);
        if (MathF.Abs(e) <= band) return basePitch;
        float want = e > 0f ? band : -band;
        if (e > 0f) lo = basePitch; else hi = basePitch;
        if (Elevation(lo) <= want) return lo;
        if (Elevation(hi) >= want) return hi;
        for (int i = 0; i < 20; i++)
        {
            float mid = 0.5f * (lo + hi);
            if (Elevation(mid) > want) lo = mid; else hi = mid;
        }
        return 0.5f * (lo + hi);

        float Elevation(float p)
        {
            (float sn, float cs) = MathF.SinCos(p * Deg);
            return MathF.Atan2(h - d * cs, r + d * sn) / Deg - (p - 90f);
        }
    }

    /// <summary>The tilt the aim holds the camera around: the behavior's pitch when the aim began, moved by every
    /// hand tilt (the pitch impulse) since; NaN while no aim runs.</summary>
    private static float _aimBase = float.NaN;

    /// <summary>The aim's pitch leg: the same ease as the yaw's into the pitch velocity slot; true once within
    /// <see cref="Settled"/>. No tie-break: pitch never wraps.</summary>
    private static bool PursuePitch(IntPtr self, float targetPitch)
    {
        var b = new CAurBehaviorCameraFollow(self);
        float delta = targetPitch - b.Pitch;
        if (MathF.Abs(delta) <= Settled) return true;
        b.PitchVel = Math.Clamp(delta * AimGain, -AimRate, AimRate);
        return false;
    }

    /// <summary>Ease the behavior's yaw toward <paramref name="targetYaw"/>: <paramref name="gain"/> x the error as
    /// the velocity into the yaw slot, clamped to <paramref name="rate"/>, held inside <paramref name="deadZone"/>
    /// until a pursuit is under way.</summary>
    private static void Pursue(IntPtr self, float targetYaw, float rate, float deadZone, float gain, out bool settled)
    {
        settled = false;
        var b = new CAurBehaviorCameraFollow(self);
        float delta = Wrap(targetYaw - b.Yaw);
        float abs = MathF.Abs(delta);
        // Near 180 the short way flips sign frame to frame; once swinging, keep the side already taken.
        if (abs > TieZone && _recenterVel != 0f) delta = MathF.CopySign(abs, _recenterVel);
        if (abs <= Settled) { _pursuing = false; _recenterVel = 0f; _hold = Hold.Centered; settled = true; return; }
        if (!_pursuing && abs < deadZone) { _hold = Hold.DeadZone; return; }
        _pursuing = true;
        _recenterVel = Math.Clamp(delta * gain, -rate, rate);
        b.YawVel = _recenterVel;
        _hold = Hold.Recentering;
    }

    /// <summary>The engine's <c>Yaw(Vector)</c> @0x5b6cc0: <c>atan2(-x, y)</c> in degrees, so a facing of +Y is
    /// yaw 0 -- the behavior's own convention (Camera::GetYaw reads +0x54 and the chase subtracts the two).</summary>
    private static float FacingYaw(float x, float y) => x == 0f && y == 0f ? 0f : MathF.Atan2(-x, y) / Deg;

    /// <summary>The chase drivers' locomotion set (walk / run / their variants), both builds.</summary>
    private static bool Locomotion(short anim) => anim is 2 or 3 or 4 or 0x4e or 0x4f or (>= 0x54 and <= 0x57);

    internal static IntPtr PlayerCreature()
    {
        IntPtr app = App();
        if (app == IntPtr.Zero) return IntPtr.Zero;
        IntPtr cre = _getGameObject(app, new CClientExoApp(app).Internal.PlayerCreatureId);
        return cre != IntPtr.Zero && new CNWCObject(cre).Type == TypeCreature ? cre : IntPtr.Zero;
    }

    private static Gate Check(IntPtr self, IntPtr cam, out int mode)
    {
        mode = -1;
        IntPtr module = Module();
        if (module == IntPtr.Zero) return Gate.NoModule;
        var mod = new CNWCModule(module);
        CClientExoAppInternal intern = new CClientExoApp(App()).Internal;
        CClientOptions opts = intern.ClientOptions;
        if (!opts.IsNull) mode = opts.CameraMode;   // before the gates: the drive needs it held down too
        if (mod.Camera.Ptr != cam) return Gate.NotWorldCamera;
        // Driving first-person must keep owning the world eye even during ordinary NPC dialogue.
        // Other modes still yield to the native conversation camera.
        if (mod.DialogCamera != 0 && !(mode == 2 && CameraModes.Driving.Enabled.V
            && CameraModes.Driving.FirstPersonActive)) return Gate.Dialog;
        if (mod.CutsceneRate != 0f) return Gate.Cutscene;
        if (mod.FindClearView != 0) return Gate.ClearView;
        if (mod.CameraAttached != intern.PlayerCreatureId) return Gate.Attached;
        // Clamps are ENABLED in normal play (the mode reset pushes [camera.limits] in); a lock is min == max.
        var b = new CAurBehaviorCameraFollow(self);
        if (Locked(b.YawClamp, b.YawMin) || Locked(b.PitchClamp, b.PitchMin) || Locked(b.DistClamp, b.DistMin)) return Gate.Locked;
        if ((uint)mode >= 3u) return Gate.Mode;
        return CameraModes.ByMode[mode].Enabled.V ? Gate.Active : Gate.Off;
    }

    /// <summary>A locked axis: the clamp is on and its range (min, max) has collapsed.</summary>
    private static bool Locked(float clamp, Span<float> range) => clamp != 0f && range[0] >= range[1];

    internal static IntPtr App()
    {
        if (_appMgr == IntPtr.Zero) return IntPtr.Zero;
        IntPtr mgr = *(IntPtr*)_appMgr;
        return mgr == IntPtr.Zero ? IntPtr.Zero : *(IntPtr*)mgr;
    }

    /// <summary>A gate the mouse-look must let go for -- dialog, cutscene, clear-view, attach, a server lock.
    /// ponytail: reads the last Control's verdict; a GUI 3D panel's camera (NotWorldCamera) is not a gate here
    /// because its Control interleaves with the world's and would flap the flag every frame, and a mode's master
    /// off (<see cref="Gate.Off"/>) is not one either: mouse-look and the free camera have masters of their own.</summary>
    public static bool GateUp => _live && _probeOk && _gate is not (Gate.Active or Gate.NotWorldCamera or Gate.Off);
    /// <summary>A native NPC conversation is modal for input even though Driving still owns
    /// its camera pose. Never use GateUp alone to decide whether to capture the cursor.</summary>
    internal static bool NpcDialogActive
    {
        get
        {
            IntPtr module = Module();
            return module != IntPtr.Zero && new CNWCModule(module).DialogCamera != 0;
        }
    }
    /// <summary>The last Control's verdict by name, and whether the layer is live at all.</summary>
    internal static string GateName => GateNames[(int)_gate];
    internal static bool Live => _live && _probeOk;
    /// <summary>The pose the layer last wrote (the rendered one: lag, curve, offset and arm included), the
    /// seed for a free camera that must not jump on entry.</summary>
    internal static void Rendered(out Vector3 pos, out float yaw, out float pitch, out float fov)
    { pos = _pos; yaw = _sYaw; pitch = _outPitch; fov = _fovRead; }

    /// <summary>The mode byte the last Control saw (-1 before the first).</summary>
    internal static int Mode => _mode;

    internal static IntPtr Module()
    {
        IntPtr app = App();
        return app == IntPtr.Zero ? IntPtr.Zero : _getModule(app);
    }

    /// <summary>The object type id of a creature.</summary>
    internal const byte CreatureType = 5;   // not-an-offset: CNWCObject::Type for a creature

    /// <summary>Creatures in the current area's object list, or 0 outside an area. Walks the whole list, so it
    /// is for a period line and never a frame.</summary>
    internal static int AreaCreatures()
    {
        IntPtr app = App(), module = Module();
        if (app == IntPtr.Zero || module == IntPtr.Zero) return 0;
        IntPtr area = new CNWCModule(module).CurrentArea.Ptr;
        if (area == IntPtr.Zero) return 0;
        var av = new CNWCArea(area);
        int n = av.ObjectCount, creatures = 0;
        uint* ids = (uint*)av.ObjectIds;
        if (n <= 0 || ids == null) return 0;
        for (int i = 0; i < n; i++)
        {
            CGameObject go = new CClientExoApp(app).GetGameObject(ids[i]);
            if (go.IsNull) continue;
            CNWCObject o = go.AsNWCObject();
            if (!o.IsNull && o.Type == CreatureType) creatures++;
        }
        return creatures;
    }

    // ---- the maths: YawPitchRoll(yaw, pitch, 0) = qZ(yaw) * qX(pitch), Hamilton, (w,x,y,z) --------------
    // Axes are the engine's static-init globals (yaw 0x19e7ce8 = +Z, pitch 0x19e7d08 = +X); operator* @0x5b5c30
    // is the Hamilton product. So yaw 0 / pitch p puts the camera at focus + dist*(0, -sin p, cos p): south
    // of the focus, looking north, pitch measured from vertical.

    internal static Quaternion Pose(float yawDeg, float pitchDeg)
    {
        (float sy, float cy) = MathF.SinCos(yawDeg * Deg * 0.5f);
        (float sp, float cp) = MathF.SinCos(pitchDeg * Deg * 0.5f);
        // qZ(yaw) = (cy, 0, 0, sy); qX(pitch) = (cp, sp, 0, 0); product expanded.
        return new Quaternion(cy * sp, sy * sp, sy * cp, cy * cp);
    }

    /// <summary>The unit the camera sits along from the focus: <c>q * +Z</c>, Control's own expansion.</summary>
    internal static Vector3 Forward(in Quaternion q) =>
        new(2f * (q.X * q.Z + q.W * q.Y), 2f * (q.Y * q.Z - q.W * q.X), 1f - 2f * (q.X * q.X + q.Y * q.Y));

    /// <summary>The camera's right: <c>q * +X</c>. Pitch is about X, so this stays horizontal at every pitch.</summary>
    internal static Vector3 Right(in Quaternion q) =>
        new(1f - 2f * (q.Y * q.Y + q.Z * q.Z), 2f * (q.X * q.Y + q.W * q.Z), 2f * (q.X * q.Z - q.W * q.Y));

    private static float Wrap(float deg) => deg - 360f * MathF.Round(deg / 360f);

    /// <summary>Critically damped spring toward <paramref name="target"/>; <paramref name="smooth"/> is the
    /// settle time in seconds. The standard Game Programming Gems 4 form.</summary>
    private static float SmoothDamp(float cur, float target, ref float vel, float smooth, float dt)
    {
        float omega = 2f / MathF.Max(smooth, 1e-4f);
        float x = omega * dt;
        float exp = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
        float change = cur - target;
        float temp = (vel + omega * change) * dt;
        vel = (vel - omega * temp) * exp;
        return target + (change + temp) * exp;
    }

    private static Vector3 SmoothDamp(Vector3 cur, Vector3 target, ref Vector3 vel, float smooth, float dt) =>
        new(SmoothDamp(cur.X, target.X, ref vel.X, smooth, dt),
            SmoothDamp(cur.Y, target.Y, ref vel.Y, smooth, dt),
            SmoothDamp(cur.Z, target.Z, ref vel.Z, smooth, dt));

    // ---- frame end (cold-ish: one tick per present, strings only under logs=1) -------------------

    private static void OnFrameEnd()
    {
        int c = _calls; _calls = 0;
        if (c < _callsMin) _callsMin = c;
        if (c > _callsMax) _callsMax = c;
        if (++_frames < 600) return;
        _log?.Info(PeriodLine(_offsetOn));
    }

    /// <summary>The <c>[camera]</c> period line for cx.log, with the offset <paramref name="offsetOn"/>; the
    /// period's counts are zeroed.</summary>
    internal static string PeriodLine(bool offsetOn)
    {
        string line = Inv($"[camera] Control {_callsMin}..{_callsMax} call(s)/present over {_frames} presents; ")
                    + Inv($"view angle first read {_fovFirst:0.##}, {_fovRewrites} rewrite(s) between ours; gate: {GateNames[(int)_gate]}, ")
                    + Inv($"mode {_mode}, yaw {_yaw:0.#} pitch {_pitch:0.#} dist {_dist:0.#}, offset {(offsetOn ? "on" : "off")}; ")
                    + Inv($"engine pull-ins {_pullIns} (offset off) / {_pullInsOffset} (offset on); ")
                    + _yawWatch.Period();
        _frames = 0; _callsMin = int.MaxValue; _callsMax = 0; _pullIns = _pullInsOffset = 0;
        return line;
    }

    // ---- the /knobs note (cold) ----------------------------------------------------------------

    private static string Inv(FormattableString f) => FormattableString.Invariant(f);

    /// <summary>The layer's last solve: pose, gate, the live mode's knobs and the recenter's hold reason.</summary>
    private static string Report() => Report(_mode, _offsetOn);

    internal static string Report(int mode, bool offsetOn)
    {
        CameraModeKnobs? m = mode is >= 0 and < 3 ? CameraModes.ByMode[mode] : null;
        string knobs = m == null ? "" :
            Inv($"; {m.G.Name}: {(mode == 2 ? "hfov" : "fov")} {m.Fov.V:0.#} lag {m.PositionLag:0.##}/{m.RotationLag:0.##}/{m.ZoomLag:0.##} pitchcurve {m.PitchCurve.V:0.##}@{m.PitchRef.V:0.#}")
          + Inv($" offset {m.OffsetX.V:0.##} {m.OffsetY.V:0.##}");
        string recenter = m == null ? "" : !m.Recenter.V ? "; recenter off" :
            Inv($"; recenter {HoldNames[(int)_hold]}{(_hold == Hold.Recentering ? Inv($" {_recenterVel:+0;-0} deg/s") : "")} (rate {m.Rate.V:0} deadzone {m.DeadZone.V:0} grace {m.Grace.V:0.#} idle {m.Idle.V:0.#}@{m.IdleRate.V:0})");
        string curve = _gate == Gate.Active && _outPitch != _pitch ? Inv($"->{_outPitch:0.#}") : "";
        string zoom = _gate == Gate.Active && MathF.Abs(_sDist - _dist) > 0.05f ? Inv($"->{_sDist:0.#}") : "";
        return Inv($"camera: pos ({_pos.X:0.0}, {_pos.Y:0.0}, {_pos.Z:0.0}) yaw {_yaw:0.#} pitch {_pitch:0.#}{curve} dist {_dist:0.#}{zoom} fov {_fovRead:0.#}")
             + $" | {(_gate == Gate.Active ? "active" : "held down: " + GateNames[(int)_gate])}{knobs}{recenter}";
    }

    /// <summary>The pose maths against Control's own arithmetic, off-device: the two things a wrong axis or a
    /// wrong product order would break -- where the camera sits for yaw 0, and that yaw turns about Z.</summary>
    public static void SelfCheck(ExtenderLog log)
    {
        var check = new Checker(log);
        int projectionFailures = ProjectionConsumerCheck.Failures();
        check.Expect((projectionFailures & 1) == 0, "projection parity: aim pixels match the world matrix");
        check.Expect((projectionFailures & 2) == 0, "projection parity: sphere culling matches the world edges");
        check.Expect((projectionFailures & 4) == 0, "projection parity: receiver planes match the world edges");
        static bool Near(Vector3 a, Vector3 b) => (a - b).Length() < 1e-4f;
        Vector3 f0 = Forward(Pose(0, 0));
        check.Expect(Near(f0, new Vector3(0, 0, 1)), "pitch 0 is straight above the focus (top-down)");
        Vector3 f90 = Forward(Pose(0, 90));
        check.Expect(Near(f90, new Vector3(0, -1, 0)), "yaw 0 pitch 90 sits due south, looking north (+Y)");
        Vector3 fy = Forward(Pose(90, 90));
        check.Expect(Near(fy, new Vector3(1, 0, 0)) || Near(fy, new Vector3(-1, 0, 0)), "yaw turns about Z");
        check.Expect(MathF.Abs(Pose(30, 45).Length() - 1f) < 1e-5f, "the pose is a unit quaternion");
        check.Expect(Near(Right(Pose(0, 90)), new Vector3(1, 0, 0)) && Near(Right(Pose(0, 30)), new Vector3(1, 0, 0)), "right is +X looking north at any pitch");
        check.Expect(Near(Right(Pose(90, 60)), new Vector3(0, 1, 0)) || Near(Right(Pose(90, 60)), new Vector3(0, -1, 0)), "right turns with yaw");
        check.Expect(MathF.Abs(Wrap(350f - 10f) + 20f) < 1e-5f, "yaw lag takes the short way round");
        check.Expect(FacingYaw(0, 1) == 0f && MathF.Abs(FacingYaw(1, 0) + 90f) < 1e-4f && MathF.Abs(FacingYaw(-1, 0) - 90f) < 1e-4f,
          "facing north is yaw 0, east -90, west +90 (the engine's Yaw(Vector))");
        check.Expect(Locomotion(2) && Locomotion(0x57) && !Locomotion(0) && !Locomotion(0x58), "the locomotion set");
        check.Expect((int)Gate.Off == 9 && GateNames.Length == 10 && GateNames[(int)Gate.Off].Contains("off"), "the mode master is the last gate and has its name");
        check.Expect(Math.Clamp(120f * EaseGain, -60f, 60f) == 60f && MathF.Abs(Math.Clamp(5f * EaseGain, -60f, 60f) - 15f) < 1e-5f, "the ease caps at the rate and slows near the target");
        var watch = new YawWatchState();
        watch.Watch(350f, false, JumpDeg); watch.Watch(5f, false, JumpDeg); watch.Watch(-20f, false, JumpDeg);
        check.Expect(watch.Jumps == 0 && MathF.Abs(watch.Max - 25f) < 1e-3f, "a 15 deg step across 0 and a 25 deg step are no jumps");
        watch.Watch(70f, false, JumpDeg); watch.Watch(250f, true, JumpDeg);
        check.Expect(watch.Jumps == 1 && MathF.Abs(watch.Max - 90f) < 1e-3f, "a 90 deg step is one jump; a cut frame is no step at all");
        float v = 0, x = 0;
        for (int i = 0; i < 240; i++) x = SmoothDamp(x, 1f, ref v, 0.2f, 1f / 60f);
        check.Expect(MathF.Abs(x - 1f) < 1e-3f, "the spring settles on its target");
        check.Expect(AnimatedEyeAllowed(false, true) && !AnimatedEyeAllowed(true, true)
            && !AnimatedEyeAllowed(false, false) && !AnimatedEyeAllowed(true, false),
            "ADR-002: the same eye tracker is allowed in valid non-dialogue context, regardless of flight");
        check.Expect(FiniteEye(Vector3.Zero, Quaternion.Identity) && !FiniteEye(new Vector3(float.NaN, 0, 0), Quaternion.Identity)
            && !FiniteEye(Vector3.Zero, default), "ADR-002: reject invalid eye transforms");
        check.Expect(TryVerticalFov(90f, 16f / 9f, out float wide) && MathF.Abs(wide - 58.7155f) < 0.001f &&
            TryVerticalFov(90f, 4f / 3f, out float standard) && MathF.Abs(standard - 73.7398f) < 0.001f &&
            TryVerticalFov(90f, 32f / 9f, out float ultrawide) && MathF.Abs(ultrawide - 31.4173f) < 0.001f &&
            TryVerticalFov(120f, 9f / 16f, out float portrait) && portrait > 140f && portrait < 180f,
            "Driving preserves horizontal FOV as the viewport aspect changes");
        check.Expect(!TryVerticalFov(90f, 0f, out _) && !TryVerticalFov(90f, float.PositiveInfinity, out _) &&
            !TryVerticalFov(float.NaN, 1f, out _) && !TryVerticalFov(180f, 1f, out _),
            "Driving leaves the lens alone until both angle and aspect are valid");
        log.Info(check.Ok ? "CameraService.SelfCheck: passed" : "CameraService.SelfCheck: FAILED");
    }
}
