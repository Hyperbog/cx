# RF-4F.8A — native transformation order observation

Baseline 17abe9f75cc3ea259853dae8de4ffc1f32de587c. CameraDriveService brackets the keyboard
original with BeginClient; NoteCoordinatedWalk reads the before,
prepared, native and legacy-final boundaries. RenderSnapshot.Publish
runs CameraMotionReview.Publish after Fold and before renderer handoff.
DbAnim.StepObject may return early for stride, held or gates; _animAt
and _frame alone do not prove a completed pose. Add review-only begin
and completion stamps around the actual full world character step,
including attempts per render frame and observed writer flags.

Thread-local monotonically increasing event sequence + managed thread
identity. Match one input, one walk readback, full body/scene handles,
render frame, root and controller epoch. Require completed pose after
walk, before the CPU observation; refuse extra attempts, unsupported
writer flags, native/legacy discontinuities, unassociated walk, stale
identity, duplicate consumption or altered readback. Record the reason
and pose stamps in existing bounded coordinated diagnostics.
No new native hooks or changes to movement/animation. OrderedSample
means only the observed execution order, not causal geometry
coverage, actual GPU completion, or continuous/native permission.

The real producer is compiled in CX_CAMERA_MOTION_REVIEW only.
Pure state-machine tests run off-game and in NativeAOT. The fixture
uses synthetic stamps; no positive native runtime order is asserted.
The strict ordering may refuse all live cases, especially walks
outside the keyboard scope or multiple animation passes.
Remaining: exact run generation and event mutation, nonactor/graft
writer coverage, visual scales, palette and attachment lifetimes,
positive named/stitched skin, GPU numeric reserve and temporal
association of actual native movement path (not merely endpoint
ordering). Interval stays Unknown, legacy correction group All.
