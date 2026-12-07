# RF-4F.3 — native path, sequence and animation audit, part 2

Read-only analysis of the uploaded 21071872-byte nwmain.exe, SHA256
3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a.
Reopened the ZIP and independently verified the hash. GNU objdump and
PE RTTI/vtable inspection; no binary execution. RVAs are for this image only.

## Client path ownership: concrete mismatch with M11

CNWCCreature RTTI type descriptor RVA 12cb070, complete object locator
f13308, primary vtable e474e8. Slot +240 = 804bf0. This function checks
ushort count +2d0, computes last point from base +298 and 12-byte stride,
returns zero for no points or final cursor; otherwise writes cursor +2a0
at 804c22 and returns 1. Walk distance helper 811fc0 calls it at 8120d5
while consuming legs. This is a real cursor mutation, not a proposed one.

ClientSideWalkCommand 7fdeb0 validates through client TestDirectLine
(7fe147, 7fe305, 7fe6c6, 7fe77e, 7fe9a7). Success branch 7fe9d0:
drive=2 sets +2f8=1 at 7fea25; other mode clears driving and selects
animation. Allocates a temporary two-Vector array; first is current
desired XYZ, second chosen XYZ. Calls path installer 80b0d0 with
count=2 at 7fea93; clears +2d8 (server-path marker) at 7fea98, frees
temporary array, writes output and returns 1.
Installer 80b0d0: same count copies bytes into existing +298 buffer and
resets +2a0 at 80b11d, DIFFERENT count frees/reallocates or clears path.
Same pointer, count and cursor can therefore describe different logical
paths even WITHOUT allocator reuse. Use path installation lifetime, not
raw pointer equality, for any future association.

StepGuardService.M11PrepareLocalStep and RestoreLocalRedirect require
WaypointCount==1 and cursor==base. The native prediction above installs
TWO points, so those gates exclude its ordinary freshly installed path.
Advancing the cursor does not decrement count. Do not 'fix' by changing
the constant to 2: first element is the origin, actual target is the
second; path replacement and arrival remain native side effects.
Post-step rollback can undo position without undoing cursor/arrival.
This is a concrete architectural mismatch, not proof of user-specific
wall entrapment frequency or root cause.

## Terrain and correction
7ff030 performs vertical intersection queries through a model vtable,
initializes candidate Z to 9 and optionally outputs ground normal. It
tries neighboring XY probes (7ff264/271 and 7ff3b8/3c5) then restores XY
arithmetically (7ff394/3a2 and 7ff4e9/4f6). It is not a full swept
collision check, nor proof of exact bitwise XY preservation. Prior
description of XY changes refers to these temporary probes, not a
confirmed intentional lateral displacement in the returned candidate.
Walk helper calls terrain at 81231a after potential cursor advancement.
804840 consumes correction timer +2cc using step time +58; either clears
timer or decrements at 80489b, and can snap or interpolate the visible
root separately from desired. Preserve correction ownership.

## Wire correlation
UpdateDriveMode 6f1e40: 6f220a reads client creature byte +2d2, increments
modulo 256 at 6f2214–221d, writes at 6f2228. 6f26e9 passes that byte
to DriveControl 7bf980 (first byte after heading); second byte is the
movement flags assembled from effective keys. DriveControl serializes
first byte at 7bfa1f, second at 7bfa36, sends 06/1d at 7bfa66.
The increment precedes conditional send (6f262f–2632); do NOT require
consecutive wire sequences. 6f27c5 stores byte in creature +2d3 after
DrivePlayer. Neither field proves packet delivery or host commit.
Host 452ffa ReadBYTE -> r13b; 45300c reads flags. 453099 checks area;
before AddDriveAction it can clear combat/special attacks/actions.
453119 passes sequence, flags, count=2. AddDriveAction forwards stack
parameters into AddAction 48cb80. AIActionDrive 3b92ae reads action+50,
3b9f97/9fab writes path+20; arrived continuation passes same sequence
at 3ba191. TerminateClientSidePath 3da7f0 writes sequence-1 mod256 to
controlled record +b4 at 3da85a. Not an acknowledgment by itself.
Need trace AddAction parameter serialization and controlled-record
producer/consumer before claiming exact send-to-action pairing. Byte
wrap, skipped sends, continuations and possession/session changes must
be handled. Existing observer callback serial remains distinct.

## Animation ownership
Host CNWSCreature RTTI primary vtable ddd4d8 slot +100 resolves to
exported SetAnimation 3a2bb0. AIActionDrive chooses animation before
DriveUpdateLocation at 3ba10c, noncontinuing terminal branch clears drive
field +8f4 and calls SetAnimation(0) at 3ba1be. Client prediction sets
driving or animation before installing path. WalkUpdateLocation uses
animation-derived distance, writes desired, moves model and runs arrival
logic. CX Gait.Read uses animation/rate, count, driving, speed factor
and run phase, not measured root progress. Thus a retained moving path
and animation can represent locomotion even if an external rewind leaves
no net displacement. No forced idle/animation-rate change authorized.

## Evidence spans (SHA256, hex RVA/length)
804bf0/42 695ea9c56f6a56ac694f2cffae3c036e6689cea70be834824f19b18754d0ca97
80b0d0/12d 1ab46a8d755a0e109f658497d0faa4de3637e7f813a0f10ca410475fc3879e91
7ff030/597 f12b3b028ef70ac40d986b2f7abb721c449a4adaf4e663b08f07dad1ed19c570
7bf980/100 387bd403863fe5bf19b5a700267db780ddc097c90e870e377961374997dccc44
6f1e40/9e9 2f46095a6e54aa2cc2caf4a953213b4021a6511492d3dab02b6a190b54cec530
811fc0/3b2 fd420003e4dce7915fbfcb11c35ce4cd528207e45369b663235b1f680338bb89

Next: build exact path-installation and wire-sequence observation with
native lifecycle generations and caller scope; examine safe native refusal
and recovery semantics, then coordinated replacement, not another
waypoint overwrite or root rewind. No new production authority, no
gameplay test or code build required for this documentation-only audit.
