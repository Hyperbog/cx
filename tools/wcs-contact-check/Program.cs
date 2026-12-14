using System;
using System.Numerics;
using CX.Services.WorldCollision;

if (!NativeContactTrace.SelfCheck())
    throw new InvalidOperationException("WCS contact buffer/region/scope check failed");
Console.WriteLine("WCS_CONTACT_SELFCHECK_PASS");
FiniteWallFixture.Check();
PeninsulaClearanceFixture.Check();
CameraEnvelopeFixture.Check();
FinalViewEnvelopeFixture.Check();
CameraMotionFixture.Check();
CameraHistoryFixture.Check();
CameraRotationFixture.Check();
CameraMotionStatisticsFixture.Check();
MovementAcknowledgmentFixture.Check();
MovementTransactionFixture.Check();
RigEyeFixture.Check();
EyePublicationFixture.Check();
EyeReviewFixture.Check();
CameraSphereFixture.Check();
GeometrySnapshotFixture.Check();
GeometryCaptureFixture.Check();
SphereOracleFixture.Check();
CameraAuthorizationFixture.Check();
CameraProjectionTransitionFixture.Check();
CameraLifetimeFixture.Check();
CameraMaterialFixture.Check();
PhysicalSurfaceFixture.Check();
CameraDynamicFixture.Check();
DeclaredObstacleChordFixture.Check();
DeclaredFiniteIntervalFixture.Check();
DeclaredDirectionalSlideFixture.Check();
DeclaredOverlapRecoveryFixture.Check();
CameraRuntimeFixture.Check();
NativeGroundFixture.Check();
CameraSpatialFixture.Check();
CameraSpatialUpdateFixture.Check();
CameraRegionalFixture.Check();
ActorClearanceFixture.Check();
ActorCompoundFixture.Check();
CompoundSweepFixture.Check();
ContactSlideFixture.Check();
CameraTranslationFixture.Check();
CameraViewSweepFixture.Check();
CameraAnimationFixture.Check();
CameraRelativeMotionFixture.Check();
CameraTrajectoryFixture.Check();
ContactReliefFixture.Check();
ActorRuntimeFixture.Check();
NativeWalkBoundaryFixture.Check();
ActorPolicyFixture.Check();
PosedSkinFixture.Check();
ActorMotionBoundsFixture.Check();
CollisionCostFixture.Check();
NativeDriveOrderFixture.Check();
NativePathLifetimeFixture.Check();
NativeCommandBoundaryFixture.Check();
NativeDrainFixture.Check();
NativeRetirementFixture.Check();
HostActionLifetimeFixture.Check();
HostQueueInventoryFixture.Check();
HostQueueCopyFixture.Check();
HostQueueScopedCopyFixture.Check();
HostInsertionOverlapFixture.Check();
HostReceiveFixture.Check();
CoordinatedDriveFixture.Check();
MovementHandoffFixture.Check();
IntegratedNativeMovementFixture.Check();
AnimationTrackRangeFixture.Check();
AuthoredRigidChordFixture.Check();
FloatContainmentFixture.Check();
UnifiedSweepFixture.Check();
ChordReferenceFixture.Check();
BodyTranslationFixture.Check();
BodyBoxFixture.Check();
GroundInputFixture.Check();
CursorReleaseFixture.Check();
PosedIntervalFixture.Check();
NativePoseTemporalFixture.Check();

// Engine-free typed doubles solely to compile the actual observer for its pure self-check.
// They do not test engine layout, native hooks or live movement.
namespace CX.Engine
{
    internal readonly struct CNWCCreature
    {
        public IntPtr Ptr => default;
        public Vector3 DesiredPos => default;
        public int WaypointCount => 0;
        public IntPtr Waypoints => default;
        public IntPtr WaypointCursor => default;
        public int Driving => 0;
        public int PathFromServer => 0;
        public long CorrectionMs => 0;
    }
    internal readonly struct CNWCArea
    {
        public IntPtr Ptr => default;
        public uint Id => 0;
        public Span<byte> Resref => default;
    }
    internal readonly struct CNWCModule
    {
        public CNWCModule(IntPtr ptr) { }
        public CNWCArea CurrentArea => default;
    }
    internal readonly struct CNWCObject
    {
        public CNWCObject(IntPtr ptr) { }
        public uint Id => 0;
        public Vector3 Position => default;
        public IntPtr AreaPtr => default;
    }
}
namespace CX.Framework
{
    internal sealed class ExtenderLog
    {
        public void Info(string message) => Console.WriteLine(message);
    }
}

namespace CX.Services.Camera
{
    internal static class CameraService
    {
        public static IntPtr PlayerCreature() => default;
        public static IntPtr Module() => default;
    }
}

namespace CX.Alloy.Db
{
    internal static class RenderSnapshot
    {
        public static long FrameSeq => 0;
    }
}
