# RF-4F.1 — native seam and ownership audit

Baseline 3172c51be19c1c34bfddea3da64748f47ec3e11b.
Reference qualification closed, production not eligible.

Verified source boundaries (not independently disassembled this phase):
EmbeddedDriveWindows.Bind requires Windows 8193.37-17, engine layout and
byte hashes for AIActionDrive 0x3b8b60, DriveUpdateLocation 0x3d4750,
TestDirectLine 0x371d30, ComputeSafeLocation 0x36aa90 and
ClientSideWalkCommand 0x7fdeb0. No new offsets.

CameraDriveService.Step rewrites effective key slots and invokes _orig
inside BeginClient. Held means effective input, not committed displacement.
BeginClient publishes a 250 ms area/controller association; OnAiDrive
checks mapped actor/area and local server controller. Its incrementing
scope Sequence is not the native drive packet sequence.
ClientSideWalkCommand result and chosen endpoint are prediction evidence,
not host acceptance. Host line queries provide XY, not a full 3D route.

StepGuard priority 50: sample, prepare local waypoint, call next, verify
app/module/area/player identity, restore temporary waypoint if matched,
post-test desired/actual displacement, possible SetPosition rewind.
This is a concrete conflicting-owner mechanism: root can be rewound
after native path advancement while the native return value is preserved.
Path pointer equality is not generation/lifetime attestation.
It is NOT proof that this caused the original reported stuck character.

The host observer resets _drive around _update; nested line/recovery
calls during that native function are therefore outside its recorded
scope. Do not change this behavior under a preview build: it also scopes
existing enforcement. Existing host trace omits stationary steps from
motion statistics. New host_boundary rows include zero-progress returns
and sampled path sequence/components, with controller/area revalidation.
New wcs-ownership rows capture client before/prepare/native/final states
for existing local-ground scope, at most 256 exceptional rows. Existing
native hooks, arguments, returns, root writes, path rewrites and correction
logic are unchanged. No new hook or native intervention.
These are bounded diagnostics, not continuous or command-paired receipts.

RF-4F.1 exit evidence still required: exact executable/build verification,
native call ordering including line/recovery inside drive update,
generation-bound client command/host packet pairing, actual path/animation
progress readback and local/remote/jump/release authority transitions.
Do not treat the existing prediction or outer walk hook as a verified
precommit seam. Existing host path sequence is sampled, not a unique
session/command identity. No live gameplay root cause established.
Consolidate capture with the next integrated validation package if possible;
do not distribute another isolated production fix solely for this trace.
