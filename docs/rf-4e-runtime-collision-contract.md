# RF-4E.1 — Runtime collision architecture and native movement contract

Status: reference design and executable refusal policy; no native enforcement.
Baseline: 817282260c4a7d888e2b450bcf874bfa9c7a4997.

## Source audit and failure hypothesis

- `CameraDriveService`: rewrites drive input, facing and send latch before native
  UpdateDriveMode; blocked M11 input can send AbortDrive and run a zero-key step.
  Held records effective keys, not physical movement. The keyboard path scope
  uses player/area pointers and a release window, not a native path generation.
- `StepGuardService.M11PrepareLocalStep`: edits one local waypoint in place,
  invokes native WalkUpdateLocation, conditionally restores the original waypoint.
  The stop/no-redirect branch writes the origin and returns no restoration token.
  The later guard may restore DesiredPos and call SetPosition after native path
  advancement; it returns the original native result. No atomic native path,
  animation or host rollback is demonstrated. Nonlocal paths are also subject
  to the legacy post-step guard; the localGround server-takeover gate is narrower
  than a general authority check.
- `EmbeddedHostDriveTrace`: distinguishes local embedded host from remote
  multiplayer, checks controller and mapped actor/area IDs, scopes AIActionDrive,
  observes active legs, TestDirectLine, SafeLocation recovery and host step.
  The preview enforcement can retire a host path or change prediction; it is
  not a verified general movement transaction. A 250 ms association window
  does not prove continuous ownership or exact client/host command pairing.
- `JumpPositionService`: separately writes root and DesiredPos for airborne
  motion. Ground intervention must never race that owner.
- `FirstPersonVisibility`: color-pass visual correction is not movement state.

These paths establish possible ownership conflicts, not a proven cause of the
observed entrapment. A successful native query, desired position, drive bit,
animation frame or root endpoint alone cannot prove a traversed route.

## Ownership and intervention contract

Native simulation remains the movement authority. Client prediction is not
host acceptance. Remote server paths, corrections, click-to-move, scripted
movement, jumps and uncontrolled actors are outside the new ground policy.
Native behavior remains intact when evidence is unavailable.

For a future verified single-player keyboard transaction only:

1. Capture exact actor/area/session and command identity on the owning thread,
   including path sequence/lifetime, actual and desired roots, native movement
   ownership, geometry/rig revisions and elapsed interval.
2. Obtain the native candidate route and its terrain/door/creature verdict.
   A supplemental regional body/attachment query may reject or shorten an
   already valid route; it cannot turn native refusal into permission.
3. Submit at most one bounded candidate through a verified **pre-commit**
   seam. Preserve native rate, arrival, action queue and animation ownership.
   No raw waypoint restoration by pointer equality; no post-step SetPosition
   rewind; no invented host receipt or repeated abort on a held key.
4. Read the actual native result and independent position, path and correction
   state. A replacement path, host disagreement or authority transfer invalidates
   the transaction. Never infer route certification from endpoint equality.
5. Missing native route/receipt attestation means observation only. Existing
   legacy behavior is not changed by this phase.

`tools/wcs-contact-check/MovementTransaction.cs` and
`MovementAcknowledgment.cs` remain offline prototypes, not native adapters.
`NativeGroundContract` describes the narrow eligibility screen and observed
transition; it never issues a permit or writes state.

## Contact and escape

A camera near-plane envelope is not an actor collider. Native navigation,
body/weapon clearance and camera clearance use distinct evidence and revisions.
Do not increase a global native radius to the maximum weapon length. The
future supplemental body contract needs actual posed core/attachment geometry
and a policy separating cosmetic extremities from locomotion obstacles.
At pre-existing overlap, a separate continuous non-worsening escape certificate
is required: a blanket rejection of every intersecting sweep can trap the actor.
Never choose an unrequested tangent or permit motion through an opposing face.
Stop animation from authoritative progress/intent and existing native action
semantics, not by directly forcing a run/idle animation in the collision hook.

## Runtime design and gates

RF-4D.5 largest frozen reference p95 6.486 ms and median 999312 managed
bytes per review; 1024-triangle synthetic sweep p95 14.117 ms. Retain this
cold reference; do not run it every frame.

- RF-4E.2: persistent scene-scoped static spatial index with generational
  ownership, complete source reconciliation and brute-force differential tests.
- RF-4E.3: dynamic updates and explicit invalidation on geometry/lifetime
  changes; untracked native and nonlinear motion remains unknown.
- RF-4E.4: bounded regional candidate enumeration, reusable scratch storage,
  conservative broadphase, no silent overflow or lost candidates.
- RF-4E.5: posed body and equipment clearance plus escape/stop semantics;
  validate a native pre-commit seam and independent readback before any writes.
- RF-4E.6: compare against reference and measure actual NativeAOT runtime;
  prove client/host agreement, correction priority, releases, diagonal contacts,
  corners, slopes, doors, equipment changes and initial-overlap escape.

The provisional 1 ms / 64 KiB targets are research limits, not a certification.
Unknown never authorizes new movement. Until the seam and runtime geometry are
attested, keep production unchanged; no gameplay package is justified.
