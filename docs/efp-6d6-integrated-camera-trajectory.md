# EFP-6D.6 — integrated camera trajectory reference

Baseline 6426ae0078fd0e9a0a66962dcacdb7af021efdf8; 6D.5B qualified.
One synchronous conditional review: 6D.4 common-root reach (translation,
curved root, arbitrary rotation, linear near/slopes/positive viewport
scales, animation and residual) plus 6D.5 declared moving inventory.
6D.2 fixed-pyramid and 6D.3 directional arc remain tighter diagnostics,
not clearance substitutes for this unrestricted declared reserve.

Scope binds native key/input, geometry revision/session/scene, DB body
and camera, frame/thread, declared interval and final root. Native
state must match; persistent invalid/takeover hazards refuse. Legacy
edits and all native handoff gaps remain visible. The result cannot
disable any legacy group or authorize enforcement, even by default.
No new native writer, no runtime hook and no gameplay package.

Every supplied world view must match the declared finish eye and full
matrices exactly, with matching scene/camera and perspective. GUI views
are ignored; zero, extra different or unsupported world views refuse.
This is intentionally stricter than near-envelope equality (e.g. a
far-only fog adjustment can refuse). Count and all view values rechecked
on return by scene adapter. Actual RenderSnapshot.Frame record type,
camera follow, DB identity, camera marks and existing scene mutation
gate checked. Not a certificate of Fold order, actual renderer consumption,
or continuity between two views. Adapter is not called from Publish.
No automatic reuse across frame/input/scene transitions. Declaration
and geometry unknowns discard partial clearance.

Tests exercise combined declared motion, incoming obstacle, retained
takeover, input and root mismatch, secondary world view and stale
revision. Scene fixture uses real frame records populated by the
fixture, not a live renderer submission. Budget charges view count
and relative scan; no time/allocation proof. Full-region scan, common
root sphere and exact matrix equality are intentionally conservative
and not suitable for direct gameplay enforcement.

Remaining: actual future pose/presentation producer (including
appearance-specific head, prior pose and arbitrary transitions),
native route/residual retirement, complete dynamic/physical/material
inventory (including other creatures), final-view producer authority,
numerical/latency limits and usable close-wall directional reserve.
6D reference qualification is not the primary gameplay goal achieved.
EFP-5D remains protected. All seven actor blockers and camera
NativeUnattested/Incomplete remain. CI pending.
