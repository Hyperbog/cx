# RF-4F.3 — native collision refusal, recovery and client reconciliation

## Provenance
Reopened RF4F3_NativeExecutable.zip; one member nwmain.exe, 21071872
bytes, SHA256 3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a.
GNU objdump Intel disassembly, PE exports, read-only direct-call census.
No execution. All RVAs Windows 8193.37-17, source aaf462b8bfd27729791f831965c6e25df913ece9.
File constants df04dc/e0/e4 are 1/2/3 respectively.

## Three different host outcomes
1. AIActionDrive path selection failure at 3b9fa0: copy action sequence
to path+20; 3b9fb5 TerminateClientSidePath; 3b9fba clear drive+8f4;
3b9fc9 SetAnimation(0); return 3. Termination edits LUO cache only.
2. Ordinary step at 3d49d2 vcall area+8 NoCreaturesOnLine: test at
3d49d5, zero jumps at 3d49d7 to 3d47f7 (return 3). Does NOT call
AutoCloseGUIPanels, UpdateSubareasOnMoveTo, door handling or SetPosition
on this branch. AIActionDrive receives result at 3ba11c: 1 ongoing,
2 and remaining count>1 continuation, otherwise 3ba1b0 clears drive
and 3ba1be SetAnimation(0). This ordinary failure branch does NOT call
TerminateClientSidePath in AIActionDrive. Do not generalize to all
possible indirect callees or later replication. Door-crossing branch
3d4b13 also returns 3 AFTER subarea and door effects. Result 3 alone
cannot establish zero side effects or displacement over entire action.
3. AIActionDrive recovery 3b963c ComputeSafeLocation; if nonzero calls
SetPosition at 3b966a before path selection. Zero jumps 3b9671 to reload
current position, then continues at 3b96a0. Returning recovery failure
is not equivalent to terminating action. Later ordinary refusal may
occur after recovery already moved root.

Dispatch calls AIActionDrive at 4ace5c, common return 4ad007.
4ad04b compares result 1; retains/reinserts ongoing node. Other results
call virtual cleanup, destroy action parameters (4ad089) and release
0xa0 node (4ad096). No direct TerminateClientSidePath at this tail.
Action pointer is not safe to retain after dispatch.

## Query contracts
NoCreaturesOnLine exported 36ec90, Win64 int(area,float x,float y,
float toX,float toY,path,int,int,uint* blocker,int). Actual ordinary
drive call passes path and 1,0,null,0. Body initializes optional blocker
to invalid object ID at 36ecd8; uses path+24 owner, +28 exclusion, +8
radius, creature position and state, area ordered object list; checks
creature bumpability/visibility. 36f2ae returns 1; 36f388 returns 0.
Not a wall/door draw-geometry or full XYZ validation. Some early
success branches intentionally bypass checks. Do not globally hook
every call as a wall query. If future scoped supplemental refusal
uses this seam, call native exactly once, preserve native failure,
and attest candidate's actual 3D route, including later terrain
height recomputation. No unverified XY-to-Z extrapolation.

ComputeSafeLocation 36aa90 sets area+280=path at 36ab97, invokes
ComputeHeight, TestSafeLocationPoint 372470 (36abd2), then may search
nearby positions with TestLineWalkable 372220 and NoNonWalkPolysInDoors
298700. 36afae writes output XYZ and returns 1, exhausted search
36afaa returns 0. It is NOT a pure function or full swept route
certificate from current root to recovered point. Preserve native
recovery separately; never reject all initial overlap indiscriminately.
29 direct call sites found by objdump census (not proof of all indirect
calls). Recovery guard must be scoped to the exact AI drive invocation.

## Client prediction refusal is insufficient
UpdateDriveMode sends DriveControl at 6f26ee BEFORE local DrivePlayer
at 6f27be; stores reconciliation sequence at 6f27c5. Prediction-only
refusal cannot revoke the already attempted send. ClientSideWalkCommand
7fe9d0 tests selected result; failure 7feaba returns 0 without the
success branch's driving/path installation. This does not clear an
existing path at that exit. DrivePlayer calls prediction at 6ead5a,
DISCARDS result, sets animation at 6ead65 and returns 1 at 6ead72.
Thus merely changing prediction's line results or skipping its path
installer is not a complete client stop. Do not suppress server
correction to conceal disagreement. This directly constrains the
previous clearance-preview architecture.

Native AbortDriveControl receiver export 452ba0: validates message,
resolves player object, checks creature+ec, current action type 0x33,
then zeros action+60 at 452ccc (remaining continuation count).
Returns 1 even when no matching active action is modified. No direct
root, desired, animation or path retirement at that branch. Abort is
not an immediate stop acknowledgment; ordinary leg may continue.
Current CX M11Stop + AbortDrive + 1500ms grace must not be interpreted
as proof of zero movement. Input suppression before send is a useful
coordination boundary but alone cannot prevent residual native steps.

## Replication and client correction
4ed279 calls AnimationStationary 48e320; returns 0 for 2/3/4,
4e/4f,54–57, otherwise 1. At 4ed28c stationary branch serializes zero
remaining path count even if host buffer remains allocated. Nonstationary
branch derives count from components+7c and consumed+98. Thus clearing
host animation is meaningful, but transmission depends on update masks
and cache state; neither return 3 nor cache invalidation proves receipt.
Client 783569 invokes installer(count=0,null) after sequence gate
(783539–561). 7837b3 separately gates positional correction; terrain
helper 7ff030 at 7837e0. 783848/854 writes desired, 78385d calls
807670 which sets correctionMs=0x200 (512 native clock units);
783944 can snap root through vtable+128 in a separate branch.
7834e4/783a10 update driving in other arms, so path clear alone does not
prove idle or no correction. Respect native reconciliation and read
actual/desired/path/animation independently. Never manufacture zero
sequence or write LUO as an acknowledgment.

## Implementation decision
Do not implement independent NoCreaturesOnLine denial, recovery denial,
prediction-result override, final-position interception, raw waypoint
overwrite, forced idle or replication spoof as a standalone fix.
The three host outcomes and client prediction failure are not
interchangeable. Next build a single opt-in coordinated trial plan:
1. Native input-boundary refusal before send, with verified geometry
and explicit release/blocked/resume state, not a new post-step rewind.
2. Observe exact scoped native ordinary/refusal/recovery/replication
and client reconciliation, including residual steps and path generation;
use one integrated capture, not more isolated geometry tests.
3. Only enable replacement after actual continuous geometry ownership
and safe treatment of residual paths, recovery, server correction,
and animation are established. In that proven scope retire M11 input
preflight/redirect/restore/rewind together; preserve all out-of-scope
native/legacy behavior. No dual write authority.
4. Require no wall crossing, no entrapment, reversible escape, no
walking-in-place caused by mod state, no regressions on doors/slopes/
jumps/click movement/equipment changes; verify performance end-to-end.
No native enforcement code changed in this checkpoint.

## Independently hashed evidence spans (hex RVA/length)
36ec90/760 49c537d6f5ca1757e277b8f2c23f0e180b83437dc701eaacc8274acbfc510dd4
36aa90/5c0 d0943cde372489aaebd3798127ee53a259143f1412fd7c1b975c1a095496a590
3d4750/440 1b4f1e3ac8d9eece9ca638139fb79b1d938b2c07cbf0e30509256bbde2de381f
3da7f0/80 32cebea2ea49c4ea2aeb23ef998b147b1b0f8fc0759346e466619250bc803ec1
48e320/30 9ecba3ae72c9b2b01641b6cc93cf1b424dbc2cfd6c05e2750873c2d537e49452
6ea9e0/3c0 b4c69714e457c011db6481adf75e832d557f98f829af4bb41227092bedca5995
807670/10 c6f5901c9cb3d5fb29e8a09f574584136c8d1ccdcc986af49a08947dc7adbaa4
These are measured byte spans, not generalized ABI or runtime hook
attestation. No source code changes, build or gameplay result claimed.
