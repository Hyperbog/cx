// BEGIN FIX14D-J4 PUBLICATION NOTES -- comments only; original source follows unchanged.
// MODULE: managed/Services/Camera/CameraKnobs.cs
// PURPOSE: Camera and reticle configuration
// SOURCE: validated local NWNCX checkpoint with Fix14D J4 extensions.
// DEPENDENCY: must compile as part of the matching full NWNCX project;
//             source overlay alone is not an independent executable.
//
// DESIGN / SAFETY INVARIANTS:
//   Default dot reticle; combat-red presentation and optional feedback.
//   Existing user cx.cfg values override defaults and must never be
//   overwritten during publication.
//
// Provenance: base commit b4b43a54ed68, local mod
// checkpoint 2470f0d27be0, subsequent C3C/D1-D5/R3/J4 overlays.
// This header is explanatory only. The code from the source checkout
// appears byte-for-byte below it after newline/BOM normalization.
// END FIX14D-J4 PUBLICATION NOTES

using CX.Framework;

namespace CX.Services.Camera;

/// <summary>The camera groups, in panel order. <see cref="Declare"/> touches each class so
/// the groups declare on the main thread at Initialize, in this order, whether or not a camera service arms
/// (a group that stands down still declares).</summary>
internal static class CameraKnobs
{
    internal static void Declare()
    {
        _ = CameraModes.ByMode; _ = FreeCam.G; _ = TabTarget.G; _ = AnimationCameraSettings.G; _ = FirstPersonVisibility.G; _ = FirstPersonWorldGuard.G; _ = HeadBoneCamera.G;
#if CX_CONTACT_CAPTURE
        _ = CX.Services.WorldCollision.RuntimeSpatialSample.G;
#endif
#if CX_CAMERA_MOTION_REVIEW
        _ = CX.Services.WorldCollision.EmbeddedHostDriveTrace.QueueReviewGroup;
        _ = CX.Services.WorldCollision.EmbeddedHostDriveTrace.ReleaseMovementGroup;
        _ = CX.Services.WorldCollision.EmbeddedHostDriveTrace.CbmsGroup;
#endif
    }

    internal const float FovMin = 10f, FovMax = 120f;
    internal const float DrivingHorizontalFovDefault = 90f;

    /// <summary>Off-device, read-only (a set would arm the writer against the user's real file): the camera groups
    /// declare in panel order, the per-mode defaults differ where the spec says, the FOV magic zero is gone from
    /// the modes and kept on <c>free.fov</c>, and <c>/chase fov 60</c> parses to the chase row alone.</summary>
    public static void SelfCheck(ExtenderLog log)
    {
        var check = new Checker(log);
        Declare();
#if CX_CONTACT_CAPTURE
        var spatial=KnobGroup.Find("efpreview.spatial") as Knob<bool>;
        check.Expect(spatial==CX.Services.WorldCollision.RuntimeSpatialSample.SpatialReview&&
            spatial is { Default:false, Tier:Tier.ChatOnly, Effect:Effect.Restart },
            "spatial review is a default-off restart diagnostic");
#endif
#if CX_CAMERA_MOTION_REVIEW
        check.Expect(KnobGroup.Find("efpmove.hoststop")==CX.Services.WorldCollision.EmbeddedHostDriveTrace.ReleaseStop&&
            KnobGroup.Find("efpmove.wallstop")==CX.Services.WorldCollision.EmbeddedHostDriveTrace.ReleaseWallStop&&
            !CX.Services.WorldCollision.EmbeddedHostDriveTrace.ReleaseStop.Default&&
            !CX.Services.WorldCollision.EmbeddedHostDriveTrace.ReleaseWallStop.Default,
            "experimental movement settings are registered and default off");
#endif
        string[] order = { "chase", "topdown", "driving", "free", "tabtarget" };
        int at = -1;
        foreach (string g in order)
        {
            int i = -1;
            var all = KnobGroup.All;
            for (int k = 0; k < all.Count; k++) if (all[k].Name == g) i = k;
            check.Expect(i > at, $"group {g} declares after the one before it");
            at = i;
        }
        check.Expect(CameraModes.ByMode[0] == CameraModes.Chase && CameraModes.ByMode[1] == CameraModes.TopDown && CameraModes.ByMode[2] == CameraModes.Driving,
          "the mode byte indexes chase, top-down, driving");
        var fov = KnobGroup.Find("chase.fov") as Knob<float>;
        check.Expect(fov != null && fov == CameraModes.Chase.Fov && fov.Default == 45f && fov.Min == FovMin && fov.Max == FovMax, "chase.fov is the 10-120 slider defaulting to 45");
        check.Expect(fov!.TryParse("60", out float v) && v == 60f && CameraModes.TopDown.Fov != fov, "/chase fov 60 parses and names the chase row only");
        check.Expect(CameraModes.Driving.Fov.Key == "driving.hfov" && CameraModes.Driving.Fov.Default == DrivingHorizontalFovDefault &&
                     KnobGroup.Find("driving.fov") == null, "Driving reads the horizontal key and leaves the old vertical key available for rollback");
        check.Expect(CameraModes.Chase.Drive.Default && !CameraModes.TopDown.Drive.Default && CameraModes.Driving.Drive.Default
          && CameraModes.Chase.Recenter.Default && !CameraModes.TopDown.Recenter.Default, "drive and recenter default off for top-down only");
        check.Expect(CameraModes.Chase.Face.Default && !CameraModes.TopDown.Face.Default && !CameraModes.Driving.Face.Default
          && !CameraModes.Chase.SideRun.Default && CameraModes.Chase.Rate.Default == 360f && CameraModes.Chase.DeadZone.Default == 0f && CameraModes.Chase.Idle.Default == 0f, "chase faces the camera by default, the recenter is rigid and never drifts idle");
        check.Expect(CameraModes.Chase.Enabled.Key == "chase.enabled" && CameraModes.Chase.Look.Key == "chase.mouselook" && KnobGroup.Find("mouselook.enabled") == null,
          "the mode master is declared; mouse-look is a per-mode toggle, not a group");
        check.Expect(CameraModes.Chase.Look.Changed == MouseLookService.MasterChanged && CameraModes.Chase.Enabled.Changed == null, "mouse-look's toggle releases on its edge; a mode's master is read per Control");
        check.Expect(MouseLook.Enabled == CameraModes.Chase.Look && MouseLook.Sens == CameraModes.Chase.Sens, "off-device (no mode) the facade answers the chase rows");
        check.Expect(KnobGroup.Find("free.enter") is KnobButton && FreeCam.G.Knobs[0] == FreeCam.Enter, "free.enter is the first row and a button");
        check.Expect(FreeCam.Fov.Default == 0f && FreeCam.Fov.Min == 0f && FreeCam.Leash.Default == FreeCam.LeashMax && FreeCam.Leash.Max == FreeCam.LeashMax,
          "free.fov keeps 0 = the mode's; the leash never exceeds the engine's 25");
        check.Expect(KnobGroup.Find("walls.fade") == null, "the retired wall-fade setting is not declared");
        check.Expect(!MouseLook.Right.Default && MouseLook.Sens.Default == 1f && MouseLook.Threshold.Default == 4 && !MouseLook.Invert.Default, "mouselook defaults are the old boot keys'");
        check.Expect(MouseLook.HeadTrack.Default && MouseLook.HeadYaw.Default == 70f && MouseLook.HeadPitch.Default == 30f
          && MouseLook.HeadYaw.Max == 89f && MouseLook.HeadPitch.Max == 89f,
          "head tracking is on by default and neither arc can ask for more than the engine's 89");
        check.Expect(CameraModes.Driving.Hz.Default == 10f && CameraModes.Driving.Turn.Default == 540f && CameraModes.TopDown.KeyTurn.Default == 180f, "drive defaults are the #540 values, in every mode");
        check.Expect(KnobGroup.Find("topdown.rate") is Knob<float> && KnobGroup.Find("move.rate") == null, "movement tuning is per mode; the move group is gone");
        check.Expect(!TabTarget.Enabled.Default && TabTarget.Cast.Default == (int)TabTargetCore.CastMode.Quick && TabTarget.CycleKey.Default == "Tab"
          && TabTarget.Filter.Default == 0 && !TabTarget.Objects.Default && TabTarget.Camera.Default == 1 && TabTarget.LockKey.Default == "F" && TabTarget.Tilt.Default == 12f,
          "tab-target is off by default, casts Quick, cycles on Tab, hostiles only, turns the camera, locks on F");
        check.Expect(KnobGroup.Find("camera.occlude") == null && KnobGroup.Find("mouselook_sens") == null, "the retired flat keys are not declared");
        check.Expect(CameraModes.Chase.Smooth == CameraModes.Chase.LagPos && CameraModes.Chase.Smooth.Default == 0f && CameraModes.Chase.Smooth.Tier == Tier.User
          && CameraModes.Chase.LagRot.Tier == Tier.ChatOnly
          && CameraModes.Chase.LagZoom.Tier == Tier.ChatOnly && CameraModes.Chase.LagZoom.Default == 0.02f,
          "Smoothing is lagpos, the one row; rotation and zoom lag are cfg-only and the zoom keeps its stock step");
        check.Expect(CameraModes.Driving.FirstPersonActive && CameraModes.Driving.MovementActive &&
          CameraModes.Driving.FacingActive && CameraModes.Driving.CleanAimActive && CameraModes.Driving.HeadAimActive &&
          CameraModes.Driving.PositionLag == 0f && CameraModes.Driving.RotationLag == 0f && CameraModes.Driving.ZoomLag == 0f,
          "Driving preset ignores legacy switches and all camera lag");
        check.Expect(CameraModes.Driving.Action.Default && CameraModes.Driving.Look.Tier == Tier.ChatOnly &&
          CameraModes.Driving.Right.Tier == Tier.ChatOnly && CameraModes.Driving.ActionKey.Tier == Tier.ChatOnly &&
          CameraModes.Driving.SideRun.Tier == Tier.ChatOnly && CameraModes.Driving.Recenter.Tier == Tier.ChatOnly,
          "Driving permanently uses Action Camera and hides obsolete drag/recenter controls");
        check.Expect(CameraModes.Driving.FirstPerson.Tier == Tier.ChatOnly && CameraModes.Driving.Drive.Tier == Tier.ChatOnly &&
          CameraModes.Driving.Face.Tier == Tier.ChatOnly && CameraModes.Driving.Action.Tier == Tier.ChatOnly &&
          CameraModes.Driving.HeadTrack.Tier == Tier.ChatOnly && CameraModes.Driving.CleanReticle.Tier == Tier.ChatOnly &&
          CameraModes.Driving.LagPos.Tier == Tier.ChatOnly, "Driving preset rows are hidden");
        check.Expect(CameraModes.Driving.CursorKey.Default == "Z" && CameraModes.Driving.CursorToggleActive &&
                     CameraModes.Chase.CursorKey.Default == "Alt" && CameraModes.TopDown.CursorKey.Default == "Alt",
                     "Driving keeps a configurable Z toggle; the other modes retain upstream Alt defaults");
        check.Expect(CameraModes.Chase.G.PanelStatus != null, "the live-mode line is the panel's");
        check.Expect(KnobGroup.Find("walk.enabled") == null, "the step guard has no off switch: it is not a preference");
        log.Info(check.Ok ? "CameraKnobs.SelfCheck: passed" : "CameraKnobs.SelfCheck: FAILED");
    }
}

/// <summary>One engine camera mode's group: <c>chase</c> / <c>topdown</c> / <c>driving</c>, identical rows with
/// per-mode values, each with its own master. Off is the stock camera for that mode -- the ninth
/// <c>CameraService.Gate</c> value, read per Control (feel, recenter and the drive stand aside, the view angle goes
/// back to the first one read), so it needs no <c>changed:</c>. Read hot through <see cref="CameraModes.ByMode"/>.</summary>
public sealed class CameraModeKnobs
{
    public readonly KnobGroup G;
    public readonly Knob<bool> Enabled, Drive, Face, SideRun, Recenter;
    // OPTIONAL TEST ADD-ON: rendering only, off by default.
    public readonly Knob<bool> HideBody;
    // Optional head-only visibility and reticle experiments.
    public readonly Knob<bool> HideHead, CleanReticle, HitMarker;
    /// <summary><see cref="Smooth"/> is <see cref="LagPos"/>, the one panel row for the feel; a set carries the rotation
    /// and zoom lag along. The mode's User rows are exactly <see cref="KnobGroup.MaxUserRows"/>: a new one must replace one.</summary>
    public readonly Knob<float> PinYaw, PinPitch, PinDist, Fov, Smooth, LagPos, LagRot, LagZoom, PitchCurve, PitchRef, OffsetX, OffsetY;
    /// <summary>The Movement tuning for the drive and the recenter, per mode: every mode has its own toggles.</summary>
    public readonly Knob<float> Rate, DeadZone, Idle, Grace, IdleRate, Hz, Turn, KeyTurn;
    /// <summary>Mouse-look and the action camera, per mode; read through the <see cref="MouseLook"/> facade.</summary>
    public readonly Knob<bool> Look, Right, Invert, Action, AltToggle, HeadTrack, Assist, AutoTarget, Feedback;
    public readonly Knob<float> Sens, HeadYaw, HeadPitch;
    public readonly Knob<int> Threshold, AssistPx;
    // First-person preset extension; chat/config-only, no extra settings-panel rows.
    public readonly Knob<bool> Reticle;
    public readonly Knob<int> ReticleStyle;
    public readonly Knob<bool> FirstPerson, ShiftRun;
    public readonly Knob<bool> JumpPreview;
    public readonly Knob<float> EyeHeight, EyeForward, EntryPitch;
    public readonly Knob<string> ActionKey, CursorKey;

    // Driving always uses its built-in first-person preset; old cfg keys are inert.
    private readonly int _mode;
    internal bool FirstPersonActive => _mode == 2 || FirstPerson.V;
    internal bool MovementActive => _mode == 2 || Drive.V;
    internal bool FacingActive => _mode == 2 || Face.V;
    internal bool CleanAimActive => _mode == 2 || CleanReticle.V;
    internal bool HeadAimActive => _mode == 2 || HeadTrack.V;
    internal bool CursorToggleActive => _mode == 2 || AltToggle.V;
    internal float PositionLag => _mode == 2 ? 0f : LagPos.V;
    internal float RotationLag => _mode == 2 ? 0f : LagRot.V;
    internal float ZoomLag => _mode == 2 ? 0f : LagZoom.V;

    internal CameraModeKnobs(string name, string submenu, int mode, int order, bool moveDefault, bool faceDefault = false)
    {
        _mode = mode;
        G = KnobGroup.Declare(name, "Controls", mode == 2 ? "Enhanced First Person" : submenu, master: mode == 2 ? "Enable the CX Driving camera" : "Enable the CX camera for this mode",
            masterHelp: mode == 2 ? "Enables the CX Driving camera and built-in first-person movement. Turn it off to restore the game's standard Driving camera." : "CX shapes this camera mode: smoothing, field of view, offset, camera-relative movement, auto-recenter. Off, the stock camera runs untouched in this mode.",
            header: mode == 2 ? "Action Camera and eye-level aiming are always enabled in Driving mode. Press the cursor key (Z by default) to release or recapture the cursor; menus and text entry automatically release it." : "The game has three camera modes, picked under its own Options » Controls » Camera Mode (Chase Cam, Driving, Top Down; Top Down is the game default). The camera-mode key (* by default) flips between Driving and the other one you picked. Each mode keeps its own settings here.",
            order: order);
        G.PanelStatus = () => mode == 2 && CameraService.Mode == 2 ? ModeLine(mode, submenu) + "\n" + HeadTrackService.Fragment : ModeLine(mode, submenu);
        G.Status = () => CameraService.Mode == mode ? ModeLine(mode, submenu) + "\n" + MouseLookService.Report()
                                                   : ModeLine(mode, submenu);
        Enabled = G.Master!;
        G.Section("View");
        PinYaw = G.Slider("pinyaw", "Pinned heading", -1f, 360f, 1f, -1f, "deg", Tier.ChatOnly,
                          help: "Holds the view for a repeatable measurement. -1 = off.");
        PinPitch = G.Slider("pinpitch", "Pinned tilt", -1f, 180f, 1f, -1f, "deg", Tier.ChatOnly, help: "-1 = off.");
        PinDist = G.Slider("pindist", "Pinned distance", -1f, 100f, 0.5f, -1f, "m", Tier.ChatOnly, help: "-1 = off.");
        Fov = mode == 2
            ? G.Slider("hfov", "Horizontal field of view", CameraKnobs.FovMin, CameraKnobs.FovMax, 1f,
                CameraKnobs.DrivingHorizontalFovDefault, "deg", help: "Sets the viewing angle across the screen. Wider angles stretch scenery near the edges. The default is 90°.")
            : G.Slider("fov", "Field of view", CameraKnobs.FovMin, CameraKnobs.FovMax, 1f, 45f, "deg",
                help: "Vertical field of view. The game's own is 45.");
        PitchCurve = G.Slider("pitchcurve", "Tilt down when zoomed out", -10f, 10f, 0.5f, 0f, "deg/m", Tier.Advanced,
                              help: "Degrees of extra tilt per metre of zoom past the reference distance. Negative lowers the angle instead. 0 leaves the tilt where you put it.");
        PitchRef = G.Slider("pitchref", "Tilt reference distance", 1f, 60f, 1f, 10f, "m", Tier.ChatOnly);
        if (mode != 2) G.Section("Feel");
        LagPos = Smooth = G.Slider("lagpos", "Smoothing", 0f, 2f, 0.05f, 0f, "s", mode == 2 ? Tier.ChatOnly : Tier.User, changed: SmoothChanged,
                          help: mode == 2 ? "Controls how quickly the camera follows movement and turns. Set to 0 for immediate response." : "How long the camera takes to catch up with your character and to settle after a turn. 0 is welded, as in the stock game.");
        LagRot = G.Slider("lagrot", "Rotation smoothing", 0f, 2f, 0.05f, 0f, "s", Tier.ChatOnly,
                          help: "How long a turn takes to settle. 0 is welded.");
        LagZoom = G.Slider("lagzoom", "Zoom smoothing", 0f, 2f, 0.01f, ZoomSmooth, "s", Tier.ChatOnly,
                           help: "Smooths the mouse wheel's stepped zoom. 0 is the stock game's steps.");
        // M1: Driving-mode panel rows reuse existing driving.* keys; no duplicate configuration.
        JumpPreview = G.Toggle("jumppreview", "TEST: Native position jump", false, Tier.ChatOnly,
            help: "Experimental local creature-position jump. Host/server may reject it. Use only on flat ground in a disposable offline save.");
        FirstPerson = G.Toggle("firstperson", mode == 2 ? "Use eye-level first-person view" : "Enable eye-level first person", false, Tier.ChatOnly,
            help: mode == 2 ? "Places the camera near your character's eyes in Driving mode when Action Camera is enabled. Does not change collision or movement." : "Requires Action camera in Driving mode. Uses the J4 first-person camera and leaves native walking and collision unchanged.");
        EyeHeight = G.Slider("eyeheight", "Camera height above feet", 0.3f, 2.7f, 0.05f, 1.65f, "m", Tier.ChatOnly,
            help: "Tune to your character's race and height; this is not animated eye-bone tracking.");
        EyeForward = G.Slider("eyeforward", "Camera forward offset", 0f, 0.75f, 0.01f, 0.32f, "m", Tier.ChatOnly,
            help: "Places camera forward of face to avoid seeing inside the character's head.");
        EntryPitch = G.Slider("entrypitch", "Level pitch on action camera entry", -1f, 179f, 1f, -1f, "deg", Tier.ChatOnly,
            help: "90 faces horizon; -1 keeps current pitch. Camera pitch is free afterward.");
        G.Section("Offset");
        OffsetX = G.Slider("offsetx", "Sideways offset", -10f, 10f, 0.25f, 0f, "m", mode == 2 ? Tier.Advanced : Tier.User,
                           help: "Moves your character off centre; positive puts them on the left. 0 is the stock orbit.");
        OffsetY = G.Slider("offsety", "Height offset", -10f, 10f, 0.25f, 0f, "m", mode == 2 ? Tier.Advanced : Tier.User,
                           help: "Raises the camera's focus above your character.");
        G.Section("Movement");
        Drive = G.Toggle("drive", mode == 2 ? "Move in the camera's direction" : "Move relative to the camera", moveDefault, mode == 2 ? Tier.ChatOnly : Tier.User,
                         help: mode == 2 ? "Movement keys follow the direction of the camera rather than your character's current facing. Requires the CX camera." : "Forward is where the camera looks, not where your character faces.");
        Face = G.Toggle("face", mode == 2 ? "Face camera direction while moving" : "Face where the camera looks", faceDefault, mode == 2 ? Tier.ChatOnly : Tier.User,
                        help: mode == 2 ? "Outside first-person aiming, your character faces the camera direction while you move. First-person Action Camera already enforces this, so this option has no extra effect there." : "Your character always faces the camera's direction. Forward runs that way, back walks backwards, the strafe keys sidestep, and the turn keys turn you and the camera together. After you look around with the mouse, your character turns to the new direction on the next step. Off: your character turns to face whichever way it moves, and the camera swings behind it.");
        SideRun = G.Toggle("siderun", mode == 2 ? "Use turn keys to move sideways" : "Turn keys run sideways", false, mode == 2 ? Tier.ChatOnly : Tier.Advanced,
                           help: mode == 2 ? "With camera-facing movement enabled outside first-person aiming, turn keys can move you sideways. In first-person Action Camera, they already move sideways." : "With Face where the camera looks on: the turn keys run you sideways instead of turning you and the camera (your character faces where it runs, the camera stays). The mouse is the way to look around; back turns you to the camera at once. Locked on a target this is always so, for the strafe keys too.");
        Recenter = G.Toggle("recenter", mode == 2 ? "Turn camera toward movement" : "Swing behind you as you move", moveDefault, mode == 2 ? Tier.ChatOnly : Tier.User,
                            help: mode == 2 ? "Outside first-person aiming, turns the camera behind your movement direction. First-person Action Camera prevents automatic recentering." : "The camera turns to follow your movement direction instead of the stock chase.");
        Rate = G.Slider("rate", "Recenter speed", 1f, 720f, 5f, 360f, "deg/s", Tier.Advanced,
                        help: "Fastest swing behind your movement; it eases in near the target.");
        DeadZone = G.Slider("deadzone", "Recenter dead zone", 0f, 180f, 5f, 0f, "deg", Tier.ChatOnly,
                            help: "How far off your movement direction the camera may sit before it starts to swing.");
        Idle = G.Slider("idle", "Recenter after standing still", 0f, 60f, 0.5f, 0f, "s", Tier.ChatOnly,
                        help: "Seconds of standing still before the camera drifts behind your character's facing. 0 never does.");
        Grace = G.Slider("grace", "Orbit grace", 0f, 30f, 0.1f, 1.5f, "s", Tier.ChatOnly,
                         help: "No recenter this long after you orbit by hand.");
        IdleRate = G.Slider("idlerate", "Idle recenter speed", 1f, 720f, 5f, 30f, "deg/s", Tier.ChatOnly);
        KeyTurn = G.Slider("keyturn", "Turn-key speed", 10f, 720f, 10f, 180f, "deg/s", Tier.ChatOnly,
                           help: "How fast the turn keys swing you and the camera when facing the camera.");
        Hz = G.Slider("hz", "Heading updates per second", 1f, 60f, 1f, 10f, "", Tier.ChatOnly,
                      help: "Most heading packets sent per second; the stock game sends 2.");
        Turn = G.Slider("turn", "Heading turn rate", 0f, 3600f, 30f, 540f, "deg/s", Tier.ChatOnly, help: "0 = snap.");
        ShiftRun = G.Toggle("shiftrun", "Hold Shift to run", false, Tier.ChatOnly,
            help: "When Action Camera is enabled: walk on forward and sideways movement, hold either Shift for native run. Backpedal stays native.");
        G.Section(mode == 2 ? "Aiming" : "Mouse-look");
        Look = G.Toggle("mouselook", mode == 2 ? "Enable mouse-look" : "Enable CX mouse-look", true, mode == 2 ? Tier.ChatOnly : Tier.User, changed: MouseLookService.MasterChanged,
                        help: mode == 2 ? "Allows mouse-drag camera movement and is required for Action Camera input. When disabled, the game's standard middle-button camera controls are used." : "CX handles the mouse-drag camera: the cursor stays put and the view never stalls at the screen edge. Off, the stock middle-drag orbit runs.");
        Right = G.Toggle("right", mode == 2 ? "Look around with right-drag" : "Right-drag looks around", false, mode == 2 ? Tier.ChatOnly : Tier.User,
                         help: mode == 2 ? "When Action Camera is not capturing the mouse, hold the right button and drag to rotate the view. A click still opens the radial menu." : "Hold the right button and drag to orbit; a still right-click still opens the radial menu.");
        Sens = G.Slider("sens", mode == 2 ? "Mouse sensitivity" : "Sensitivity", 0.05f, 20f, 0.05f, 1f, "x", help: mode == 2 ? "Changes how far the camera turns when you move the mouse. A value of 1 matches normal mouse-drag sensitivity." : "1 matches the stock middle-drag.");
        Invert = G.Toggle("invert", mode == 2 ? "Invert vertical mouse movement" : "Invert vertical", false, help: mode == 2 ? "When enabled, moving the mouse up tilts the camera down. Applies to mouse-look and Action Camera." : "Dragging up tilts the view down.");
        Threshold = G.Slider("threshold", "Click-to-drag threshold", 0, 100, 1, 4, "px", Tier.ChatOnly,
                             help: "Pixels of movement before a right press becomes a look instead of a click.");
        G.Section(mode == 2 ? "Aim indicators" : "Action camera");
        HideHead = G.Toggle("hidehead", "Hide local head only", false, Tier.ChatOnly,
            help: "Only hide your own head in first-person Driving mode. Body and equipment remain visible; other camera modes restore the head.");
        CleanReticle = G.Toggle("cleanreticle", mode == 2 ? "Hide aim brackets and attack square" : "No target or attack squares", false, Tier.ChatOnly,
            help: mode == 2 ? "Hides aim-assist brackets and the attack indicator. The main reticle and optional hit feedback remain available." : "Hide the assist brackets and combat square; keep the contextual red crosshair and other feedback.");
        HitMarker = G.Toggle("hitmarker", mode == 2 ? "Show target-damage hit marks" : "Brief side arcs on target damage", true, mode == 2 ? Tier.User : Tier.ChatOnly,
            help: mode == 2 ? "Briefly flashes two arcs beside the reticle when your current attack target takes damage. This does not identify who caused the damage." : "Flash two small side crescents around the dot when damage is reported on your current attack target. This cannot prove which party member caused the damage.");
        // OPTIONAL TEST ADD-ON: the Vulkan world colour pass omits this player's model.
        HideBody = G.Toggle("hidebody", "Hide local player model in first person", false, Tier.ChatOnly,
                            help: "Test option: hide your character's visible model and attachments only in the first-person Vulkan world view. Does not change movement or combat.");
        Action = G.Toggle("action", mode == 2 ? "Enable Action Camera" : "Action camera", mode == 2, mode == 2 ? Tier.ChatOnly : Tier.User, changed: MouseLookService.ActionChanged,
                          help: mode == 2 ? "Uses the screen center for aiming and mouse movement for looking around. Left-click interacts; right-click opens the radial menu. Walk with movement keys. Close this panel to capture the mouse; use the cursor key to release or recapture it." : "Hides the cursor and pins it to a crosshair in the centre of the screen. Moving the mouse turns the camera; whatever the crosshair points at is what you hover, tooltip and click, so aiming replaces pointing. Left-click acts on it, a right-click opens its menu. Clicking the ground does not walk you there (use the movement keys) and the crosshair never picks your own character. The cursor key (Alt by default) frees the cursor for the game's panels (held, or a tap with the toggle option below); the toggle key switches the camera on and off.");
        ActionKey = G.Text("actionkey", "Action camera toggle key", "]", mode == 2 ? Tier.ChatOnly : Tier.User, changed: MouseLookService.ActionKeyChanged, keys: KeyNames.Binds,
                           help: mode == 2 ? "Key that turns Action Camera on or off, such as F8 or Mouse4. Leave blank to disable the shortcut." : "An SDL key name (F8, Tab, Backspace, Z...) or Mouse4 / Mouse5 for the thumb buttons. Blank binds nothing.");
        CursorKey = G.KeyBind("cursorkey", "Cursor key", changed: MouseLookService.CursorKeysChanged,
                              def: mode == 2 ? "Z" : "Alt",
                              help: mode == 2 ? "Press to release or recapture the cursor. Z by default; bind another key or thumb button on this row." : "Hold this key to free the cursor for panels. Either Alt by default; bind another key or thumb button, or clear it.");
        CursorKey.ShowIf = () => mode == 2 || Action.V;
        CursorKey.KeyPeers = "cursorkey";
        AltToggle = G.Toggle("alttoggle", "Cursor key toggles", mode == 2, Tier.ChatOnly,
                             help: mode == 2 ? "Driving always toggles the cursor with its bound key." : "Tapping the cursor key frees the cursor until you tap it again, instead of holding it.");
        Assist = G.Toggle("assist", mode == 2 ? "Enable aim assist" : "Aim assist", true, Tier.Advanced,
                          help: mode == 2 ? "While Action Camera is active, can select an object close to the screen center without precise aiming. It never turns the camera for you." : "Under the action camera, the crosshair snaps its aim to the nearest creature, placeable or door within a few pixels of the centre, so you hover and click it without pixel-perfect aiming. The camera never moves; only what you point at changes. Brackets appear around the crosshair while a target is picked.");
        AssistPx = G.Slider("assistpx", "Aim assist radius", 0, 200, 5, 80, "px", Tier.ChatOnly,
                            help: "How far from the centre of the screen aim assist looks for a target. 0 turns it into the plain crosshair.");
        AutoTarget = G.Toggle("autotarget", mode == 2 ? "Cast at the aimed target" : "Cast at the crosshair", true, Tier.Advanced,
                              help: mode == 2 ? "With Action Camera active, target-selecting spells, feats and items can use the object under your crosshair immediately. Ground-targeted abilities still need ground selection." : "Under the action camera, a spell, feat or item that asks you to pick a target fires straight away on whatever the crosshair is pointing at, with no second click. A ground-targeted spell still asks you to aim it.");
        Feedback = G.Toggle("feedback", "Action feedback on the crosshair", true, Tier.ChatOnly,
                            help: "Under the action camera, the crosshair answers what you did: a pulse when an order goes out and an optional red ring while attacking. No indicator is drawn below the reticle for pending actions.");
        Reticle = G.Toggle("reticle", mode == 2 ? "Show aiming reticle" : "Show first-person reticle", true, mode == 2 ? Tier.User : Tier.ChatOnly,
                           help: mode == 2 ? "Displays the aiming mark at the center of the screen. Hiding it does not disable aiming or interaction." : "Hide the reticle graphic but retain centred native mouse picking and actions.");
        ReticleStyle = G.Slider("reticlestyle", mode == 2 ? "Aiming reticle style" : "First-person reticle style", 0, 4, 1, 1, "", mode == 2 ? Tier.Advanced : Tier.ChatOnly,
                                help: mode == 2 ? "0: cross; 1: dot; 2: ring; 3: corner brackets; 4: cross and ring." : "0 cross, 1 dot, 2 ring, 3 corners, 4 cross and ring.");
        HeadTrack = G.Toggle("headtrack", mode == 2 ? "Turn character's head toward aim" : "Head follows the crosshair", true, mode == 2 ? Tier.ChatOnly : Tier.Advanced,
                             help: mode == 2 ? "While Action Camera is actively capturing the mouse, animates your character's head toward the aiming direction when supported by the model. This does not control the camera following your animated head, and may not be visible from first person." : "Under the action camera, your character turns their head toward whatever you are aiming at. The body still faces where it is walking. Only you see it -- other players see your character the way the game has always shown it.");
        HeadYaw = G.Slider("headyaw", "Head turn limit", 0f, 89f, 1f, 70f, "deg", Tier.ChatOnly,
                           help: mode == 2 ? "Maximum sideways head rotation while character-head aiming is active. 0 prevents sideways rotation." : "How far the head turns to the side before it stops following the crosshair. 0 stops sideways turning.");
        HeadPitch = G.Slider("headpitch", "Head tilt limit", 0f, 89f, 1f, 30f, "deg", Tier.ChatOnly,
                             help: mode == 2 ? "Maximum up or down head tilt while character-head aiming is active. 0 keeps the head level." : "How far the head tilts up or down before it stops following the crosshair. 0 keeps it level.");
    }

    /// <summary><see cref="LagZoom"/>'s floor under the merged row, and its declared default: Smoothing at 0 is
    /// "welded", but the wheel's stepped zoom keeps the slight smoothing it ships with.</summary>
    private const float ZoomSmooth = 0.02f;

    /// <summary>The Smoothing row is <c>lagpos</c> itself; a set carries rotation and zoom along (chat and cfg can still
    /// tune those two apart).</summary>
    private void SmoothChanged()
    {
        if (_mode == 2) return; // Driving has no camera lag.
        float s = LagPos.V;
        LagRot.Set(s); LagZoom.Set(MathF.Max(s, ZoomSmooth));
    }

    /// <summary>Which camera mode the player is in, and whether these rows are the live ones: the panel's status
    /// line, and the first line of the diagnostic one.</summary>
    private static string ModeLine(int mode, string submenu)
        => CameraService.Mode < 0 ? ""
         : CameraService.Mode == mode ? "You are in this camera mode now."
         : $"You are in {CameraModes.ByMode[CameraService.Mode].G.Submenu} now; these rows apply once you switch to {submenu}.";
}

/// <summary>The three mode groups, indexed by the engine's camera mode byte (0 chase, 1 top-down, 2 driving; nwscript
/// calls the third STIFF_CHASE_CAMERA, the game's own UI and feedback call it Driving, so the player-facing name wins).</summary>
internal static class CameraModes
{
    internal static readonly CameraModeKnobs Chase, TopDown, Driving;
    internal static readonly CameraModeKnobs[] ByMode;

    static CameraModes()
    {
        Chase = new CameraModeKnobs("chase", "Chase", 0, 500, moveDefault: true, faceDefault: true);
        TopDown = new CameraModeKnobs("topdown", "Top-down", 1, 501, moveDefault: false);
        Driving = new CameraModeKnobs("driving", "Driving", 2, 502, moveDefault: true);
        ByMode = new[] { Chase, TopDown, Driving };
    }
}

/// <summary>The <c>free</c> group: the enter button first, then the feel. <see cref="Fov"/> keeps the spec's
/// one magic zero -- 0 = the field of view of the mode the camera left -- so its floor is 0 and a value under
/// <see cref="CameraKnobs.FovMin"/> snaps up to it.</summary>
internal static class FreeCam
{
    internal static readonly KnobGroup G;
    internal static readonly KnobButton Enter;
    internal static readonly Knob<float> Speed, Leash, Fov, Sens, Turn, Roll;

    /// <summary>The engine's own 25 m max-dist default; a server raises it through <c>SetCameraLimits</c>, never the client.</summary>
    internal const float LeashMax = 25f;

    static FreeCam()
    {
        G = KnobGroup.Declare("free", "Controls", "Camera", order: 512, title: "Free camera",
            header: "No master: the free camera is entered from the button and left with Escape.");
        Enter = G.Button("enter", "Enter the free camera", FreeCameraService.Toggle,
                         help: "Fly the camera freely: move keys fly, Space/C up and down, Z/X roll, Shift is fast, the wheel sets speed, right-drag looks. Escape returns. Closes this panel.");
        G.Section("Feel");
        Speed = G.Slider("speed", "Fly speed", 0.1f, 200f, 0.5f, 8f, "m/s", help: "How fast the move keys fly the camera; Shift is four times this.");
        Leash = G.Slider("leash", "Range from your character", 1f, LeashMax, 1f, LeashMax, "m",
                         help: "The camera stops this far from your character. A server that sets its own camera limit overrides it.");
        Fov = G.Slider("fov", "Field of view", 0f, CameraKnobs.FovMax, 1f, 0f, "deg", Tier.Advanced,
                       help: "0 keeps the field of view of the mode you came from.", changed: FovChanged);
        Sens = G.Slider("sens", "Look sensitivity", 0.05f, 20f, 0.05f, 1f, "x", Tier.Advanced, help: "On top of Mouse-look's sensitivity.");
        Turn = G.Slider("turn", "Keyboard turn speed", 10f, 720f, 10f, 90f, "deg/s", Tier.Advanced);
        Roll = G.Slider("roll", "Roll on entry", -180f, 180f, 5f, 0f, "deg", Tier.Advanced, changed: FreeCameraService.RollChanged);
    }

    private static void FovChanged()
    {
        if (Fov.V > 0f && Fov.V < CameraKnobs.FovMin) Fov.V = CameraKnobs.FovMin;
        FreeCameraService.FovChanged();
    }
}

/// <summary>The mouse-look rows of the LIVE camera mode, so every reader keeps its <c>MouseLook.X.V</c> shape.
/// Off-device -- no module, no mode -- the chase rows answer; every
/// action-camera gate also requires a mode, so that fallback only ever shapes the menu's plain drag capture.</summary>
internal static class MouseLook
{
    private static CameraModeKnobs M => CameraService.Mode is >= 0 and < 3 ? CameraModes.ByMode[CameraService.Mode] : CameraModes.Chase;
    internal static Knob<bool> Enabled => M.Look;
    internal static Knob<bool> Right => M.Right;
    internal static Knob<bool> Invert => M.Invert;
    internal static Knob<bool> Action => M.Action;
    internal static bool ActionEnabled => CameraService.Mode == 2 || M.Action.V;
    internal static bool LookEnabled => CameraService.Mode == 2 || M.Look.V;
    internal static bool RightEnabled => CameraService.Mode != 2 && M.Right.V;
    internal static Knob<bool> AltToggle => M.AltToggle;
    internal static Knob<string> CursorKey => M.CursorKey;
    internal static Knob<bool> HeadTrack => M.HeadTrack;
    internal static bool HeadAimEnabled => M.HeadAimActive;
    internal static Knob<bool> Assist => M.Assist;
    internal static Knob<bool> AutoTarget => M.AutoTarget;
    internal static Knob<bool> Feedback => M.Feedback;
    internal static Knob<float> Sens => M.Sens;
    internal static Knob<float> HeadYaw => M.HeadYaw;
    internal static Knob<float> HeadPitch => M.HeadPitch;
    internal static Knob<int> Threshold => M.Threshold;
    internal static Knob<int> AssistPx => M.AssistPx;
}

/// <summary>The <c>tabtarget</c> group: one master, the cast mode, the two keys and the candidate
/// filter. Off by default -- installing CX changes nothing until the player opts in. Every knob is read live by
/// <see cref="TabTargetService"/>; the master's off edge drops the lock (<see cref="TabTargetService.MasterChanged"/>).</summary>
internal static class TabTarget
{
    internal static readonly KnobGroup G;
    internal static readonly Knob<bool> Enabled, Objects;
    /// <summary><see cref="Cast"/> is the <see cref="TabTargetCore.CastMode"/> ordinal (0 Normal, 1 Quick, 2 Quick
    /// with preview); <see cref="Camera"/> is 0 nothing, 1 turn to the target once, 2 lock on until the lock key.</summary>
    internal static readonly Knob<int> Cast, Filter, Camera;
    internal static readonly Knob<float> Range, Tilt;
    internal static readonly Knob<string> CycleKey, ClearKey, LockKey;

    static TabTarget()
    {
        G = KnobGroup.Declare("tabtarget", "Controls", "Targeting", order: 520, master: "Enable tab-target mode",
            masterHelp: "MMO-style targeting: pick one target with Tab or a left-click, then quickbar spells, feats, items and the attack button fire at it with no second click. Off, Tab and clicks are the stock ones.",
            masterDefault: false, masterChanged: TabTargetService.MasterChanged,
            header: "Clicking a creature only picks it as your target; the walk, attack or talk a click used to start is not sent. Empty ground keeps your target. The target loses its lock when it dies, leaves the area or the screen, or you change area. With the action camera held, the crosshair wins and the lock waits.");
        Enabled = G.Master!;
        Cast = G.Dropdown("cast", "Cast mode", new[] { 0, 1, 2 }, (int)TabTargetCore.CastMode.Quick, new[] { "Normal", "Quick", "Quick with preview" },
                          help: "Normal: press the button, then click a target, as the game always did. Quick: the button fires at once -- at your target, or with none at what the cursor points at; a ground spell lands at the cursor. Quick with preview: hold the button to see the game's own targeting preview, release to fire; right-click or Escape before release cancels.");
        CycleKey = G.Text("cyclekey", "Cycle key", "Tab", changed: TabTargetService.KeysChanged, keys: KeyNames.Binds,
                          help: "Locks the candidate nearest the centre of the screen, then steps through the others. Shift with it steps back. An SDL key name (Tab, F8, Z...).");
        ClearKey = G.Text("clearkey", "Clear key", "Backspace", changed: TabTargetService.KeysChanged, keys: KeyNames.Binds,
                          help: "Drops the lock. Blank binds nothing.");
        Camera = G.Dropdown("camera", "After picking a target", new[] { 0, 1, 2 }, 1, new[] { "Nothing", "Turn the camera to it", "Lock the camera on it" },
                            help: "Turn: the camera swings once to look at the new target (in tilt too, when the target sits off the middle of the view). Lock on: it keeps looking at the target as you both move, until you press the lock key (or pick nothing); the mouse cannot pull it off, and the turn and strafe keys run you sideways around the target instead of orbiting or strafing.");
        LockKey = G.Text("lockkey", "Lock-on key", "F", changed: TabTargetService.KeysChanged, keys: KeyNames.Binds,
                         help: "Locks the camera on the creature nearest the middle of the screen (it becomes your target); pressed while locked on, lets go. An SDL key name.");
        Tilt = G.Slider("tilt", "Target within", 0f, 25f, 1f, 12f, "° of the centre", Tier.Advanced,
                        help: "The camera keeps your own tilt while the target sits within this many degrees of the middle of the view; past it the camera tilts just enough to bring it back -- flatter for a far or raised target, steeper for one below. 0 always puts the target dead centre.");
        Filter = G.Dropdown("filter", "Tab cycles", new[] { 0, 1 }, 0, new[] { "Hostile creatures", "All creatures" },
                            help: "Hostile only keeps allies and townsfolk out of a fight; all creatures lets you lock an ally for a heal.");
        Objects = G.Toggle("objects", "Include placeables and doors", false,
                           help: "Tab can also lock a lever, chest or door.");
        Range = G.Slider("range", "Maximum range", 5f, 80f, 1f, 30f, "m", help: "Tab ignores anything farther from you than this.");
    }
}

