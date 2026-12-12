# EFP-6B.1 — coordinated observation identity and bounded diagnostics

Baseline 5ec2287205abb06cac84a450b470c678193bb6cd. EFP-5D remains the protected gameplay build.
EFP-6A selected dynamic compound collision with continuous verification;
no runtime authority follows from the offline study.

The old coordinated geometry attempt counter was bounded to eight, but
completed geometry rows competed with the 512 movement rows and early
returns were silent. Give reserved geometry attempts independent terminal
diagnostics, with atomic reservation and a one-time missing-local-context
diagnostic. Preserve the existing 500 ms throttle, thread-local input/walk
association and render-publication call site. No cross-thread joining,
retry expansion or extra geometry traversals are added.

Carry capture serial, managed thread, scene generation and body generation
with the existing input, frame and controller epoch. Reject missing identity,
mismatched world scene, zero revision, replay or changed owner within the
same input. The point and chord stores are independent, so equal revision
numbers are not a shared snapshot; log their separate revisions. Recheck
pose and attachment observations before attaching the result. A changed
pose/attachment discards the capture, and named status rows distinguish
failure boundaries from absence of a completed sample. These are observed
values, not a reusable lease, proof of all writers, or physical contacts.

No new producer of full interval coverage, physical material authority,
native path authority, equipment classification or contact response.
Do not remove any hard blocker; sampled and chord evidence remain reference
only. No change to input, animation, camera or native writes. Geometry
status is bounded; no claim every skipped publication is recorded.
Tests extend the existing engine-free coordinated fixture for identity,
replay and owner mismatch. Native and scene compilation still required.
Next: physical surface classification and actual geometry coverage.
