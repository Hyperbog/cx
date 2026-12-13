#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal readonly record struct CameraTrajectoryScope(CoordinatedKey Native,long Input,
    GeometryRevision World,uint Body,uint Camera,long Frame,int Thread,long From,long Until);
internal readonly record struct FinalCameraView(uint Scene,uint Camera,bool World,bool Perspective,
    CameraProjectionSample Projection);
internal enum CameraTrajectoryKind { Unknown,ReserveContact,DeclaredClear }
[Flags]
internal enum CameraTrajectoryGap { None=0,Scope=1,NativeObservation=2,FinalView=4,Declaration=8,Geometry=16 }
internal readonly record struct CameraTrajectoryResult(CameraTrajectoryKind Kind,CameraTrajectoryGap Gaps,
    RelativeSweepResult Relative,MovementHandoffGap NativeGaps,int Views)
{
    internal CameraRuntimeBlocker Blockers=>CameraRuntimeBlocker.NativeUnattested|CameraRuntimeBlocker.Incomplete;
    internal LegacyCorrectionGroup Legacy=>LegacyCorrectionGroup.All;
    internal bool EnforcementEnabled=>false;
}

// One synchronous conditional review; never a cached authorization.
// The common-root reserve includes the declared translation, arbitrary
// rotation, linear lens/scale, eye reach, curved root and residual motion.
// Precise fixed-view and directional arc reviews remain independent
// diagnostics, not substitutes for this broader declared reserve.
internal static class CameraTrajectoryReference
{
    internal static CameraTrajectoryResult Unknown(CameraTrajectoryGap reason,MovementHandoffGap native=0,
        GeometryGap geometry=0,int work=0)=>new(CameraTrajectoryKind.Unknown,reason,
            CameraRelativeMotionReference.Unknown(geometry,work),native|MovementHandoffGap.RouteUnattested|
            MovementHandoffGap.ResidualUnattested,0);

    internal static CameraTrajectoryResult Review(CameraSpatialStore store,Vector3 lo,Vector3 hi,
        CameraTrajectoryScope scope,CoordinatedDriveReview drive,DeclaredCameraAnimation animation,
        long finalFrame,Vector3 finalRoot,ReadOnlySpan<FinalCameraView> views,
        ReadOnlySpan<DeclaredObstacleMotion> motions,Span<SpatialTriangle> scratch,int budget)
    {
        var state=drive.State;var native=state.Handoff.Gaps;
        if(!scope.Native.Valid||scope.Input<=0||scope.Body==0||scope.Camera==0||scope.Frame<0||
            scope.Frame!=finalFrame||scope.Thread!=Environment.CurrentManagedThreadId||
            scope.World==default||scope.World!=store.Revision||scope.World.Session!=(ulong)scope.Native.ControllerEpoch||
            scope.From<0||scope.Until<=scope.From||animation.Key.Actor!=scope.Body||
            animation.Key.Session!=scope.World.Session||animation.Key.Scene!=scope.World.Scene)
            return Unknown(CameraTrajectoryGap.Scope,native);
        if(!drive.Matches(scope.Native)||state.Input!=scope.Input||
            (native&(MovementHandoffGap.Scope|MovementHandoffGap.Takeover))!=0||
            finalRoot!=animation.Root.D)
            return Unknown(CameraTrajectoryGap.NativeObservation,native);
        if(views.Length==0||views.Length>64||views.Length>=budget)
            return Unknown(CameraTrajectoryGap.FinalView,native);
        int count=0;
        foreach(ref readonly var v in views)
        {
            if(!v.World)continue;
            // No first-match shortcut. A different world camera, lens or
            // eye is an unsupported view, not a harmless GUI panel.
            if(!v.Perspective||v.Scene!=scope.World.Scene||v.Camera!=scope.Camera||
                v.Projection!=animation.Finish)
                return Unknown(CameraTrajectoryGap.FinalView,native);
            count++;
        }
        if(count==0)return Unknown(CameraTrajectoryGap.FinalView,native);
        if(!CameraAnimationReference.TryReserve(scope.World,animation,out _,out double radius,out var gaps))
            return Unknown(CameraTrajectoryGap.Declaration,native,gaps);
        var relative=CameraRelativeMotionReference.Review(store,scope.World,lo,hi,
            new(animation.Root.A,animation.Root.D,radius,scope.From,scope.Until),motions,scratch,budget-views.Length);
        relative=relative with { Work=relative.Work+views.Length };
        if(relative.Kind==RelativeSweepKind.Unknown)
            return Unknown(CameraTrajectoryGap.Geometry,native,relative.Gaps,relative.Work);
        return new(relative.Kind==RelativeSweepKind.PotentialContact?CameraTrajectoryKind.ReserveContact:
            CameraTrajectoryKind.DeclaredClear,CameraTrajectoryGap.None,relative,native,count);
    }
}
#endif
