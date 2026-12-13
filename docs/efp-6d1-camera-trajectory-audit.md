# EFP-6D.1 — camera trajectory ownership and feasibility audit

Audited source: a8b5a2b8b8d258d49157bcdf3cca576b43ff7440, EFP-6C.6A qualified offline.
Scope: Driving first person, Alloy DB path first; preserve EFP-5D.
This is a source audit, not fresh executable disassembly, live hook
qualification or authorization. No game or asset changes.

## Actual ownership boundaries

| Source (at audited commit) | Observed responsibility |
| --- | --- |
| managed/Services/Camera/CameraService.cs:145–173, 399–595 | DB FeelBefore/FeelAfter or native follow chain; Adjust computes aim/dock, dialogue/cut/fallback and final eye intent. |
| managed/Services/Camera/DrivingEyeEvaluator.cs | Head sample, combat response, head clearance, jump height; returns desired pose only. |
| managed/Services/Camera/HeadBoneCamera.cs:116–202, 312–322 | Direct world head plus aim-relative offset, relative mode smoothing, local head-clearance advance. |
| managed/Services/Camera/RigEyeMath.cs | Direct eye, combat offset/push/roll and local eye advance. |
| managed/Services/Camera/AnimationCameraMotion.cs | Stateful torso offset, attack push and roll; not a full head trajectory bound. |
| managed/Services/Camera/JumpPhysics/JumpEyeHeight.cs | Airborne height hold, 0.22s landing blend. |
| managed/Services/Camera/CameraService.cs:295–354, 563–589 | CamSink.Place writes orientation/position and publishes shell, then lens setter. LegacyEyePublication is intent, not clearance or atomic full-view commit. |
| managed/Alloy/Db/DbCamera.cs:164–214, 267–284, 329–358 | Authoritative DB and sub-object fields; shell FOV may be independently written; viewport scales and clip distances enter BuildView. |
| managed/Alloy/Seam/CameraSlots.cs:189–194, 347–387, 610–623, 684–697 | Other camera write entry points; RequestView precedes keyhole processing. Not a census of all writers. |
| managed/Alloy/Db/RenderSnapshot.cs:87–199, 203–212 | Latch rect at first view, build per-view matrix, later fold fog/possibly rebuild projection, fold renderer records, review and publish immutable frame. |
| managed/Services/WorldCollision/CameraMotionReview.cs | Same-frame matching of world perspective view to tracked eye, cold geometry capture and history; first matching view only, after legacy eye placement; Track excludes airborne/dialogue at caller. |

Driving clears world contact and bypasses FirstPersonWorldGuard.Resolve.
UniversalEyeClearance is local-model render displacement, not obstacle
protection. Neither is a solution to the requested world-camera problem.
Do not restore the old ray-fan retreat or change model presentation.

## Feasibility invariant

For a planar wall at n·x=b, n unit toward forbidden space, the current
eye e and its four reconstructed world near offsets qi are safe on the
known side only if n·e+max(0,max_i n·qi)<b (with numerical margin).
For an interval, require the supremum of that support for every t to
remain below b. This is a sufficient plane separation condition,
not a complete finite-triangle collision test. A root displacement
bound alone is insufficient: e=root+relativeEye, and relativeEye changes
even when the root is fixed. Exact counterexample (declared values):
wall y=0, safe y>0, root y=.30, eye y=.15, near offset -.10 along y,
initial near y=.05. A stationary-root animation advances the eye .08
toward the wall; eye y=.07, near y=-.03. No keyboard input to filter.
Likewise fixed-eye rotation or FOV expansion can cross a wall.

To preserve arbitrary unchanged authored camera/animation/aim at a fixed
root, reserve the full allowed future relative-eye plus near envelope
BEFORE approaching the wall. Ideal rigid symmetric perspective radius
around eye: near*sqrt(1+tan(hfov/2)^2+tan(vfov/2)^2). At near .1 and
90-degree horizontal FOV, 16:9 aspect, radius about .1522m. This is
illustrative, not a universal standoff or live projection. The actual
view can contain viewport scaling. Add a proven head/offset/animation
bound and native residual motion reserve, not guessed constants.
Finite geometry may allow a tighter directional support bound. If no
reserve is possible at current root, one of the constraints must give:
root reposition, camera/aim alteration, action restriction, or suppress
unsafe presentation. Each has gameplay cost; none is authorized here.
Prioritize pre-approach reservation, with explicit user decision if
remaining contradictions require changing behavior. Cannot guarantee
arbitrary exact wall proximity AND unrestricted pose at fixed root.

## Chosen development boundary

Two linked, distinct stages:
1. Before native movement/pose commitment: establish a conservative
   root-relative camera reach contract for the declared permitted pose,
   aim, lens, native residual motion and time interval. Geometry query
   must cover its swept region, including finite surfaces. Use it to
   select movement candidates only once native authority is established.
2. Before view consumption: compare actual world-view matrices, camera,
   scene, actor/body generation, frame and mutation identities against
   the same scoped contract. RequestView supplies real matrices; Publish
   can still change projection and fold geometry. Review every relevant
   world view, not merely the first. Bind proof to final view and
   renderer geometry lifetime; no late pose-only check is sufficient.
   A late unknown/contact is not automatically fixable without a
   presentation or movement change. Never hold an old pose as safe
   across moving obstacles or scene cuts.

Existing CameraEnvelope.SweepTriangle supports fixed translations;
SweepPose supports declared straight eye/shortest arc/linear local
corners; CameraAuthorizationOwner and CameraProjectionTransition use
conservative declared reserves, not actual native trajectories.
CameraIntegratedReference explicitly downgrades ClearReference and
CameraRuntimeEligibility retains NativeUnattested. Keep both guards.
DB-off native render path, other writers, frame ordering, mutation
coverage and obstacle/material authority remain unqualified.

## EFP-6D.2 acceptance target

Implement camera-only fixed-shape translation candidate review independent
of body/attachment contacts, with full eye/near hull continuous tests,
bounded query and explicit unknown on stale/incomplete scope. Connect to
the existing spatial owner; do not infer actual path or add live writes.
Test finite wall, thin crossing between clear endpoints, tangency,
retreat, corners and camera-clear/equipment-contact independence.
Report numerical domain and cost. Then qualify rotation/lens (6D.3),
animation reach (6D.4), dynamics (6D.5) and integration (6D.6).
All seven actor runtime blockers and camera NativeUnattested remain.
