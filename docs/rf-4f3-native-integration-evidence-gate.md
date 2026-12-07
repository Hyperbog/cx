# RF-4F.3 — integrated native movement ownership, evidence gate

Baseline 44de70e9f401d4481fb45c970858d7132eaad199.
Reference architecture is NOT a movement permit. Stress P95 3.468 ms,
dense max 1.1634 ms; actual capture/continuous pose, material/equipment,
scene completeness and native lifetime are not qualified.

## Owner and seam
CameraDriveService.Step owns effective input and native call invocation,
not displacement. M11KeyboardPath includes a 1500 ms stopped grace;
zero effective input or grace is not a fresh movement request.
ClientSideWalkCommand chooses a predicted endpoint. AIActionDrive
and DriveUpdateLocation own host action/path execution. Host sequence
is a native packet-associated field; observation host serial and client
callback serial are different identities. The 250 ms ClientArea
association is a candidate only, not matching packet evidence.
StepGuardService priority 50 can edit a waypoint before the native walk,
restore by pointer/value equality, and rewind root after path progress.
JumpPositionService owns airborne writes. Server path/correction, click,
script, remote, possession and release remain outside new authority.
Do not suppress an existing correction or force gait/idle based on a
reference contact or a candidate association.

## This checkpoint
Motion-review-only separate thread-local observation scope survives
the existing _drive suppression inside DriveUpdateLocation. The
native call and all original arguments/results are unchanged. Nested
same-area line/recovery observations include entry tick, ordinal,
return, and sampled recovery path pointer comparison; area membership
alone does not attest actor ownership. At most 16 detailed calls per
update; summary includes count/truncation, 1024 rows process-wide.
Input callback serial, effective Held, release-grace, prediction and
DriveLastSend change are recorded alongside host candidate association.
No new native addresses, hooks, commands, root/waypoint/animation writes,
retire-path calls or legacy correction changes. Preserve preview behavior
outside motion-review build. This does not establish native packet pairing.
Log order is observer order, not proof of a successful path commit.
Do not treat truncated/missing records as evidence of absence.

## Required next evidence (blocking enforcement)
Exact Windows nwmain.exe for 8193.37-17, expected SHA256 from the existing
motion package manifest 3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a.
Confirm full executable hash, then verified function bytes and native
call graph. Existing Ghidra tools can decompile AIActionDrive,
DriveUpdateLocation, TestDirectLine, ComputeSafeLocation,
ClientSideWalkCommand and the resolved WalkUpdateLocation /
UpdateDriveMode entry points. Locate actual candidate generation,
line/recovery checks, root and desired writes, path cursor/arrival,
animation and send/receive sequence; include relevant callees.
Do not infer a precommit seam from function names or a successful return.

Only after evidence: a single transaction owner accepts native-valid
candidate, checks exact same revision/route, may shorten/refuse via
verified native seam, and reads independent root/path/host result.
Retire legacy input preflight, temporary waypoint redirect and
post-step rewind only in the proven replacement scope, as one change.
No coexistence of new and legacy position authorities. Preserve native
recovery and animation semantics outside scope. Use one consolidated
gameplay validation after source/binary and CI qualification; do not
start another series of isolated geometry-only tests.
