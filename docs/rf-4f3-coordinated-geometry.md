# RF-4F.3 — coordinated actor/world geometry reference integration

Baseline a1a9853d3033935a0e51afa48bab91cb657ad42b. Reuses
ActorPoseReference (rigid, posed skin and attachment envelopes),
SceneSpatialReference, ActorClearanceReference and ActorMotionReference.
No new native hook, geometry approximation kernel or enforcement.

SceneSpatialReference now exposes owner-thread, exact revision gated
sample and declared interval reviews; stale marks invalidate the world.
Sample is a zero-length sphere sweep with synthetic distinct pose keys,
not a time interval. Declared interval uses caller-supplied actual
curve/envelope declarations; the adapter does not create a certificate.
Unknown, scene inventory, dynamic, material and all other gaps persist.
The world inventory is static sampled geometry, not dynamic motion.

At the existing validated camera render publication, motion review
attempts up to 8 cold samples per process, >=500 ms apart, using the
local coordinator's current actor/area/epoch and callback serial.
CaptureStable reads actual composed actor and attachments, bounds the
query region by their enclosing spheres, refreshes real scene shards,
reviews the current sampled pose, then recaptures and checks mark/frame
stamp, actor/area identity, input serial and native root. Refused/missing
samples do not generate a positive result. HitFeed.Sync may compose
during refresh; if the stamp changes, refuse. The capture is not
a hard real-time bounded operation; eight attempts are a diagnostic
cap, not a latency guarantee. A 1024-entry scratch and 65536 query work
cap may refuse dense geometry. Log measured cold capture time and
allocations, not end-to-end enforcement cost.

AttachGeometry binds result to exact current input and observed
controller epoch, rejects duplicate frame and non-Unknown live interval,
and resets on next input. The current live producer does not know
the continuous animation controls, complete skin chain or equipment
lifetime, so Interval is ALWAYS Unknown. No invented interpolation of
endpoint poses; no geometry authority from sampled contact/noncontact.
The real scene fixture supplies explicitly declared fixture curves for
a moving attachment, checks potential contact, and invalidates on
marked mutation. It is not a gameplay or GPU attestation.

Remaining: collect actual animation interval controls and all bind/
attachment chain inputs with native lifetime/scene publication identity;
coordinate native ordinary refusal/recovery and reconciliation in the
same trial. Capture is per-thread and only when a current coordinated
scope survives to the existing render boundary, which may never happen
in some schedules. Unmarked writes, ABA, world changes between scans,
missing meshes, unsupported materials and cross-thread ordering remain
unattested. No production release or legacy retirement; no gameplay
test requested at this checkpoint.

## CI correction
Run 48208083859 passed the 33 off-game coordinator assertions but
failed at coordinated geometry point in the real DB fixture. Source
inspection identifies the shared picking fixture's intentionally omitted
draw meshes: CameraSceneInventory.Audit covers the entire scene, and
MissingDraw contributes DrawBounds, which is unusable in actor review.
The old direct spatial test used regional scan gaps only. Use a separate
fully composed actor/equipment/wall fixture scene for the positive
review, then add an object with missing composed draw geometry outside
the region and require Unknown plus DrawBounds. Preserve the production
inventory and review gates; no gap masking. Include contact/gaps/work
in failure output. Diagnosis and correction require CI confirmation.
