# RC3 HF1 follow-up — active-action observation

Base commit `ae9e4eee9f42947bac18841b6bbd48cce65247e2`, Windows 8193.37-17.
This is a source candidate for qualification. Keep the installed HF1 package.
The HF1 packaging workflow pins the original runtime tree and is deliberately unchanged.

## What can run

With the existing hostwall prerequisites, the observer now verifies RunActions
and RemoveHead in addition to the existing bindings. RunActions at 4ac062
detaches the wrapper before assigning the action at 4ac08a. At 4ace59 the
action becomes the second argument to AIActionDrive. The active field clears
at 4ad009. The abort receiver at 452cbe still selects the pending head.

Inside the existing synchronous AI and ordinary update callbacks, compare
the active pointer with the argument before copying the drive fields. Compare
two observations of type, sequence, remaining count and rebuild state, checking
the active field around both copies. Revalidate owner, host mutation and path
before accepting a scope and after a native-clear query. The local call serial
identifies an observation only. Pointer reuse, unobserved writers and action
generation remain unresolved. No address is published by this new reader.

The RC3 line observer calls the original query once and returns its result.
Rc3EnforcementQualified is fixed false, including when hostreconcile is set.
No RC3 veto, extra tile query or prediction replacement may follow these
observations. Existing HF1 client filtering, abort handling, release-stop
behavior, input slide, CBMS and jump paths retain their own settings.
The optional insertion probe now checks the initial count argument of 2,
consistent with 453101, independently of the heading at 4530f8.

## Reading a trace

Run `python3 tools/live/rc3_qualification.py path/to/cx.log` on a single
session. The original HF1 log gives 92 reports and 8,218 misses. The reader
uses the last cumulative report and detects resets. Its balance check uses

    HostUpdate = OwnerOrQueueMiss + PathMiss + StepScope + CaptureFault

Individual interlocked reads may straddle an update. Check later stable rows.
OwnerAccepted is intermediate. OwnerOrQueueMiss retains the historical name
and now aggregates Owner, Active and ScopeChanged failures. PathMiss breaks
down into missing path, wrong shape, missing buffer or sequence disagreement.
LineShapeMiss records an unexpected first query. ShadowLine counts scheduled
native-clear chords only. ShadowRootMismatch and ShadowFacingMismatch compare
an existing immutable contact window, never arbitrary live client state.
ShadowNoWindow is expected during ordinary motion. ShadowContact is a
single-face diagnostic. It cannot authorize movement. The summary still caps
at 120 rows. No count establishes complete callback or geometry coverage.

## Deferred camera work

The supplied patch also contains CameraEnvelope.Constraint.cs and an extension to CameraEnvelopeFixture.cs. These two changes are deliberately excluded from ARCH-2A and reserved for ARCH-3A. No camera publication or collision math changes are included here.

## Validation and next decision

Run the contact project and world project in Release with the HF1 workflow
flags, including fresh default and enabled startup processes. Keep native
execution gated pending a Windows observation of real dispatch, re-entry,
cancellation, queued continuations, path changes, stale or inactive leases
and scheduler order. Record independent host and client roots. Do not loosen
equality checks to mask their displacement. Require verified producer
lifetimes and supported movement ownership before considering enforcement.

## ARCH-2A integration provenance

Original uploaded patch SHA-256: ff1f0fd492fa772b4bcc75c8d499a7efa13e1935e372f5fb3c249d847d85c9bd. The seven non-documentation file postimages must match the supplied patch's target blob prefixes. This document alone is edited to clarify the split. No packaging workflow changes or installation authorization. The existing native compile workflow must complete before considering an independently labelled observation package.

## Phase 2 scene review

The cumulative HF1-phase2.patch applies to the base commit above. If the
active-action patch is already applied, use HF1-phase2-only.patch instead.
Run git apply --check with the chosen filename before git apply.

ReviewFrozenBody evaluates a declared horizontal host segment at one frozen
pose. It shifts sampled boxes from the client root to both host endpoints.
It never treats client prediction error as a swept movement. Body, equipment
and possible support contacts retain separate start, end and interval flags.
The caller declares the pose revision and unchanged facing. The adapter
cannot prove that synchronization or infer animation between samples.
The four-unit input limits bound this reference case only.

ReviewEye gathers candidates for both the anchor search and arrival from
the previous view. Supply an independently established same-side anchor.
Only Desired and Limited contain candidate positions. Neither grants live
publication. The previous pose transition uses the declared shortest-arc
interpolation. The extra query margin affects retrieval only.

Both reviews reject empty, stale or truncated candidate sets. Even complete
observed draws can omit physical barriers or contain non-solid surfaces.
These managed checks run in the test harness. No game callback consumes
their output. Live pose synchronization, physical material qualification,
moving obstacles and Windows in-game verification remain open.

## ARCH-3A and ARCH-3B integration

ARCH-3A camera constraint and fixture integrated unchanged at c013bdbc9f1b5acbfc56299b999f3afcae25ec2a; Windows CI 49472246859 passed, including camera envelope checks in managed and NativeAOT runs. The earlier deferred-camera paragraph records ARCH-2A history. ARCH-3B applies only the four new code-file diffs from HF1-phase2-only.patch; documentation is appended to preserve integration history. The git apply instructions above describe the reviewer's original baseline, not a command to reapply patches to current main. No runtime enforcement, packaging, or installation changes; ARCH-3B CI and live reachability remain pending.

## Phase 3 camera replay

Use HF1-phase3.patch on clean HF1 or HF1-phase3-only.patch on the cumulative
Phase 2 tree. Apply just one. Phase 3 requires the existing camera motion
review build and its runtime prerequisites to produce telemetry.

For each eligible grounded driving frame, replay starts after capture of
the actual renderer view and publication of the existing movement sample.
A clear observed frame seeds the simulation. Subsequent adjacent frames
start at the previous simulated eye and use the current projected near
plane. The arrival check includes rotation and lens changes. The previous
simulated position never becomes a witness for actual camera history.

Read [wcs-eye-replay] in cx.log alongside [wcs-motion-view]. Each line
samples one result and shows cumulative counts across eligible captures.
Limited reports a shorter candidate along the requested eye segment.
Desired reached the observed position in this model. Blocked counts
anchor contacts and obstructed transitions. Unknown includes seed frames,
insufficient coverage and exhausted budgets. A missing capture resets
continuity and can appear only in the motion-view rejection counters.
Work is a per-query count, not elapsed time. The candidate field is none
when no position is available.

The replay retains at most 128 nearby faces and uses 12288 work units per
frame. Overflow invalidates the candidate. The capture covers visible
rigid static render geometry. Doors, animated obstacles and invisible
barriers remain outside this model. No camera transform, character
movement or visibility adjustment consumes the replay. A live fix still
requires qualified geometry at the earlier camera publication point.

## ARCH-3C integration

ARCH-3B at 4ecd978aa187590575d18e32b53a1ee854086afd passed Windows CI 49473388068, including the 31-assertion compound sweep fixture in managed and NativeAOT runs and the full scene review. ARCH-3C integrates the four code-file diffs of HF1-phase3-only.patch unchanged; this document alone is reconciled to retain previous history. The replay is diagnostic, inherits existing capture prerequisites, has no camera publication authority, and contributes to the existing capture_us timing. Separate replay timing, runtime performance and a dedicated opt-in remain matters for package qualification. No installation, runtime authorization or packaging change in this checkpoint.

## Phase 4 grounded input

Apply HF1-phase4.patch to clean HF1 or HF1-phase4-only.patch to the
cumulative Phase 3 tree. Use one patch. Check with git apply --check
before applying. Keep a clean copy of the original installation.

This phase changes the existing M11 grounded keyboard filter. During a
held diagonal slide the filter now tests the full request each update.
When clear it resumes the diagonal immediately. When blocked, a current
corroborated contact choice has priority. Otherwise the previous clear
axis gets first consideration for up to 80 ms, with a fresh check.
Only held components are candidates. An unknown component ends the
decision and preserves the original input for native handling. Existing
two-observation confirmation after a full stop remains in place.

The full and component probes share a local snapshot of module, area,
actor ID, path, actual and desired positions, radius and height. A mismatch
returns unknown before another line test. The snapshot expires when input
selection returns. Probing the full request during a slide can increase
native query work. Measure frame time and direction changes in game.

For live verification, hold forward and strafe into a straight wall,
continue past its end without releasing either key, then repeat toward
an inside corner. Check diagonal resumption on opening, a stable stop
with both axes blocked and immediate response on reversal. Repeat with
different equipment and compare client and host motion. This change
does not authorize host vetoes, resolve an existing penetration or apply
Phase 3 simulated eye positions to the renderer.

The HF1 scene self-check imported WorldCollision even in builds without
contact capture. The import now uses the same flag as its dependent tests.

## ARCH-3D integration

ARCH-3C at 981d96c0786e808d2b2865acf9753ddd29616520 passed Windows CI 49562154654, including the camera envelope and replay fixtures in managed and NativeAOT runs, full scene review, startup and native callback checks. ARCH-3D integrates the five code-file diffs of HF1-phase4-only.patch unchanged; this document alone is reconciled to retain integration history. Grounded input behavior changes are intentional, unlike the preceding observation-only stages. Full request first, current contact choice, bounded axis preference, and per-decision probe scope still require game qualification. No packaging or installation change; HF1 remains the protected rollback baseline. Phase 4 CI must pass before combined package qualification. The existing host enforcement gate remains disabled.
