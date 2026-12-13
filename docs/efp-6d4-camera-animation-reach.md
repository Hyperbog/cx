# EFP-6D.4 — root-relative camera animation reach

Baseline 67776b6f207b8957b1b46b109bfb5e68be4a4e6a; 6D.3A qualified. No presentation or native movement writes.

Source audit: PoseService.TryCameraRig uses appearance mapping (head or
neck fallback), root part and torso samples, not a camera socket or
continuous interval. DrivingEyeEvaluator restores animated eye then
combat offsets and head advance, then JumpEyeHeight. HeadBoneCamera has
direct, smoothed relative and fallback branches. AnimationCameraMotion
uses stateful offsets (forward .065, side .026, vertical .032), roll
and guard push, plus history resets. RigEyeMath.TryAdvance adds up to
.35. JumpEyeHeight holds actor-relative height in flight then blends
over .22s. These constants alone do not bound every presentation state:
prior carries, model scale, dock, root mismatch, aim normalization,
knob changes and missing poses matter. No universal guessed head radius.

Reference uses explicit declared model-origin reach, head reach (with
scale), fallback and aggregate presentation reach, optional jump height
bound, curved root control hull, native residual reserve and 6D.3
scaled lens reserve. Eye radius = max(origin+head,fallback)+presentation;
when Z is replaced use sqrt(radius^2+height^2). Add lens radius, skin,
numerical cushion, cubic chord deviation and residual. Sweep enclosing
sphere along root chord; contact means reserve contact only. Endpoint
mismatch refuses (2mm allowance); matching endpoints do not establish
declarations. No live caller supplies future reach. Lens path assumes
linear near, slopes, XY scales and arbitrary rigid orientation.
Coordinate domain ±4096 for swept bounds, bounded query and 64 units
per sphere query, permanent inventory/material/dynamic gaps, unverified
numerical cushion. Physical movement constraints remain separate.

DbAnim.TryExecutedEyeAnchorRange reads the selected direct pivot's
actual executed binding chain, reports missing channels and exact pose
stamp. It is a retrospective MODEL-LOCAL track range, NOT a world-space
head reach, previous old-pose bound or future clip proof. Scene fixture
uses a selected synthetic pivot of an executed run, not a live
appearance-mapped head. Need actual camera-rig identity, root/model
offset and scale, pre-step old pose, every future branch, blends,
interrupts, queued runs, procedural writers, dynamic geometry,
final-view and native authority before enforcement. No runtime producer
or automatic conversion from executed evidence to future reach.
All blockers remain. No gameplay package. CI pending.
