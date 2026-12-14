using System;
using System.Numerics;
using CX.Engine;
using CX.Alloy.Db;
using CX.Services.Anim;

namespace CX.Services.Camera;

/// <summary>Game-thread owner of Driving animated-eye and jump presentation state.
/// Evaluates desired eye only; no camera sink or world-clearance authority.</summary>
internal static class DrivingEyeEvaluator
{
    // ADR-002: the eye may follow the animated rig, never world collision.
    private static IntPtr _eyePlayer, _eyeArea;
    private static bool _eyeTracking;
    private static JumpEyeHeight _jumpEyeHeight;
    private static (IntPtr Camera, IntPtr Player, IntPtr Area) _jumpEyeOwner;

    internal static bool HasOwner => _eyePlayer != IntPtr.Zero;

    internal static void ResetJumpEye()
    {
        _jumpEyeHeight.Reset();
        _jumpEyeOwner = default;
    }

    private static void SetJumpEyeHeight(IntPtr camera, IntPtr player, float sharedRootZ,
                                         bool airborne, float dt, bool tracked, ref Vector3 eye)
    {
        IntPtr module = CameraService.Module();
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
        eye.Z = _jumpEyeHeight.Resolve(sharedRootZ, eye.Z, airborne, dt, tracked);
    }

    internal static void ResetAnimatedEye()
    {
        HeadBoneCamera.ResetPresentation();
        AnimationCameraMotion.Reset();
        UniversalEyeClearance.ResetPresentation();
        _eyePlayer = _eyeArea = IntPtr.Zero;
        _eyeTracking = false;
    }

    // Use the same live eye pose on the ground and in flight. HeadWorld already includes world travel.
    internal static bool AnimatedEyeAllowed(bool dialog, bool validArea) =>
        !dialog && validArea;

    private static bool RestoreAnimatedEye(IntPtr player, float dt, bool dialog, Vector3 fallback,
                                           ref Vector3 eye, ref Quaternion q)
    {
        IntPtr module = CameraService.Module();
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
        if (!FirstPersonEyePose.IsFinite(eye, q))
        {
            ResetAnimatedEye();
            eye = fallback; q = aim;
            return false;
        }
        _eyeTracking = true;
        return true;
    }

    internal static DesiredDrivingEye Evaluate(IntPtr camera, IntPtr player, float dt,
        bool dialog, Vector3 actor, Vector3 sharedRoot, Vector3 dock, Vector3 fallback, Quaternion aim, bool airborne)
    {
        var fallbackPose = new FirstPersonEyePose(fallback, aim);
        bool tracked = RestoreAnimatedEye(player, dt, dialog, fallback, ref dock, ref aim);
        if (!dialog) SetJumpEyeHeight(camera, player, sharedRoot.Z, airborne, dt, tracked, ref dock);
        else ResetJumpEye();
        var desired = new FirstPersonEyePose(dock, aim);
        EyeRunEvidence runs = EyeRunEvidence.Unavailable;
        if (PoseRig.Db && player != IntPtr.Zero)
        {
            IntPtr gob = PoseService.GobOf(player);
            if (gob != IntPtr.Zero) runs = DbAnim.CameraRunEvidence(PoseRig.Obj(gob));
        }
        // Review after ALL desired-eye adjustments, including jump height.
        // Legacy publication remains unchanged until the certified path exists.
        return new(desired, tracked, EyeStateReview.Evaluate(actor, desired, fallbackPose,
            tracked, dialog, runs));
    }
}
