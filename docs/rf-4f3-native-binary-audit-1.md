# RF-4F.3 — Windows native binary movement authority audit, part 1

## Provenance
User-supplied RF4F3_NativeExecutable.zip, member nwmain.exe, 21071872 bytes.
Full SHA256 3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a.
Matches previous motion-package manifest. PE32+ AMD64, preferred image
base 0x140000000, .text RVA 0x1000/file offset 0x400. Read-only GNU objdump
Intel syntax, PE export directory and exception records, no executable
launch. All RVAs below relative to image base. Source baseline e20faf627459bc67861ef5cda5720dfe9fe5ea18.
All five existing EmbeddedDriveWindows code hashes independently match:
AIActionDrive 3b8b60/1670, DriveUpdateLocation 3d4750/440,
TestDirectLine 371d30/4f0, ComputeSafeLocation 36aa90/5c0,
ClientSideWalkCommand 7fdeb0/c5f (hex RVA/length). First four names
confirmed in exports; client name from existing source mapping.
Exception records may split one logical function; do not infer complete
function length solely from one unwind record.

## Host ordinary drive
3d4750 checks creature+0xd4, then [creature+0x530]+0x80 nonnull.
3d480d/4814 GetRunRate/GetWalkRate; animation 0x4e/4f special case;
3d4834 multiply creature+0x8ec. 3d4844 load XY from path+0x80.
3d487c ComputeHeight(waypoint XY,0). 3d4885–497b calculate displacement
from creature+0xa4/a8/ac, normalize and limit by step distance; branch
sets result code for reaching target. At 3d49d2 virtual call [area vtbl+8].
CNWSArea ctor 359f90 sets primary vtable at 35a018/35a01f to ddad28,
slot +8 = 36ec90 (export NoCreaturesOnLine). Args: area, fromX/fromY,
toX/toY, path, 1,0,null,0; test at 3d49d5, zero branches to refusal
3d47f7 (return constant 3). Native path, side effects inside query and
runtime vtable identity still need attestation. It is not TestDirectLine
and does not alone prove full 3D route validity.
On success 3d49e3 AutoCloseGUIPanels(1), 3d4a2b UpdateSubareasOnMoveTo
(from XYZ, candidate XYZ,0,null,1), 3d4a62 GetDoorCrossed.
Open clickable door branch can queue event and return 3 WITHOUT final
position commit; other branch 3d4b33 ComputeHeight again then 3d4b52
SetPosition(actor,finalXYZ,0). Return constants at df04dc/e0/e4 = 1/2/3
(ongoing/arrived/refused interpretation supported by callers, not all
semantics audited). 49bb40 SetPosition compares old XYZ; writes a4/a8/ac,
flag 0 invokes area update 368370 after write if area exists.
Thus final SetPosition hook or post-call root rewind is too late to
undo subarea/door side effects. Earlier conditional branch is a
candidate refusal seam to investigate, not a safe general redirect:
XY args do not carry final Z, later height recomputation and recovery
remain separate.

## Host action and recovery
AIActionDrive reads action fields +38/+40 XY, +48 heading, +50 copied
integer, +58 flags, +60 count, +68 initial/recompute flag. Sets
area+280=creature+530 at 3b92ec. Before ordinary drive, 3b963c calls
ComputeSafeLocation; success 3b966a calls SetPosition directly.
Several TestDirectLine calls (3b9855,9947,9bca,9c4e,9e7b) in path selection.
3b9eaf frees previous waypoint buffer; 3b9eb4–9ed4 allocates/installs
XY array, count/components 2; 3b9f97 copies action +50 to path+20.
3b9fab/b5 copies sequence on refusal and calls TerminateClientSidePath;
3da7f0 body finds client and controlled record, clears fields +90/+98,
sets +9c to ffff, writes low-byte argument minus one to +b4.
Not a generic in-place path rollback primitive.
3ba10c selects native animation via creature vtable+100 BEFORE
3ba117 DriveUpdateLocation. After non-ongoing result, 3ba1a4 may enqueue
another drive action on arrived with remaining count>1, otherwise
3ba1b9–1be clears drive state and selects animation 0. Therefore refusing
only at final position write cannot guarantee animation/arrival coherence.

## Client walk and prediction
Source mapping docs/windows-symbols.md resolves WalkUpdateLocation
8114d0, confirmed by RUNDIST/WALKDIST reads at 8116ff/811d12,
desired +2c0, driving +2f8. 811a29 calls helper 811fc0 with distance
and three output Vector pointers; slope-adjusted second call 811a95.
Helper is NOT pure: 8120d5 calls creature vtbl+240 on passing a
waypoint (exact target/body still to resolve); returns candidate at
812360/365; invokes terrain helper 7ff030 at 81231a; can call animation
setter 764300 at 8122f9 in non-driving branch. 811aa3/af stores desired
XYZ; 811ac7 calls MoveCreatureToPosition 804840; 811af2 normal vcall
+208. 80487b zeroes correction timer when expired; +128 vcall sets
position at 804889; alternate interpolation branch continues.
811e7f calls model animation vtable +80, 811f2a/f54 clears fields on
arrival branch. Do not trial-run helper then rewind, force return 1
to mean no movement, or intercept root alone. Candidate/arrival/path
must be reconciled together. Exact helper vtable target, terrain helper,
correction branch and client prediction writes are next audit tasks.

## Wire correlation
Client DriveControl 7bf980 sends major 06/minor 1d at 7bfa66.
Serializes two 32-bit floats, area-like ID, 12-bit heading, two bytes.
Host HandlePlayerToServerInputDriveControl 452ec0 reads corresponding
fields, checks player's area at 453099, passes decoded values and
count=2 to AddDriveAction 37e880 at 453119. Action +50/path+20
association is real; verify client producer of the relevant byte and
rollover/replay lifetime before correlating. DriveLastSend and a
250ms lease are not a packet sequence or acknowledgment.

## Design decision
Do not add production interception yet. Earliest ordinary host refusal
candidate 3d49d5; audit NoCreaturesOnLine and its side effects, earlier
AIActionDrive recovery, and final height. Client-side 811fc0 cannot be
treated as read-only. Need exact path advance and terrain helpers,
command association and animation ownership before coordinated change.
Preserve all existing behavior in other scopes. No new gameplay test
needed for the remaining static binary analysis. No gameplay root
cause proven, no physical policy/continuous pose/coverage attestation.
Reference stress latency remains out of budget. No binary or proprietary
code dump committed; only independently derived instruction observations.
