# RF-4F.2 — continuous motion reserve reference

Baseline 054215ea4433bb37343a1b7e4a10456b9df561dd.
DbAnim.Pose.SampleVector/Float use linear or cubic Bezier keys; Bezier
inner controls are near value + outgoing tangent, far value + incoming
tangent. Optional KeyCurveService.Position/Turn, layered position/scale
blends and Slerp (no renormalization) complicate actual paths.
DbXform.Build uses scale * rotation * translation and ComposeIndex
multiplies through the parent chain. Endpoint envelopes alone cannot
establish intervening geometry, especially at clip/rig/equipment changes.

ActorMotionReference is a mathematical reference for DECLARED paths:
per-part anchor cubic, uniform scale/translation cubic controls, unit
rotations, convex skin blends with all bind/pose chains expressed relative
to a common anchor. The chord deviation is at most one quarter of the
maximum L1 norm of 3B-2A-D and 3C-A-2D. A leaf-to-anchor chain propagates
radius by max absolute scale * radius + max translation norm. Each
influence lies within the common sphere, so convex blending does too.
The query encloses endpoint spheres and adds anchor deviation; it reuses
the regional sweep and identity/work checks, but disables escape and
reports only potential body/attachment contact. No time of impact.
Per-part anchors avoid imposing a longest-weapon radius on every part.

The bound can overestimate substantially for rotational hierarchies and
does not reproduce native animation or establish float/GPU rounding
equivalence. Actual native unit-rotation assumption, clip intervals,
curves/blends, bind chains, equipment identity, deformation, topology
and world motion must be attested before supplying these inputs. No
automatic extraction of controller intervals or live use yet. A result
of None means no candidate contact for the declared reserve, not permit.
Native eligibility blockers unchanged.

Regression tests include cubic overshoot with clear endpoints, hierarchy,
convex influence bound, rotation chord miss, reserved overlap without
escape, identity and work refusal; sampled comparisons are not an
independent proof of all trajectories. No production hooks or writes.
