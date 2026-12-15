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
