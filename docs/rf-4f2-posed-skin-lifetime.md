# RF-4F.2 — posed skin sampling and lifetime reference

Uses the active recipe's arena range and packed position/bone/weight lanes
(MeshArena.Build, cx_bone_v.glsl), not the original SkinDef. All arena vertices
bound the LOD subsets; finest indices are validated. CPU weighted homogeneous
transform is a sampled reference, not a GPU rounding bound, actual published
draw proof, or continuous nonlinear trajectory. Invalid slots, weights,
transforms, missing palette/range, custom vertex shader or work cap refuse.
DB palette copy is non-growing and caller-thread constrained; the DB slot
owner marker is not a per-part generation certificate. No cross-thread
coherence or actual renderer upload attestation is established.

CaptureStable checks table mutation clocks, recipe content serial, render
frame, repeated envelopes and skin recipe/range generations/base. It rejects
marked-equal and observed unmarked changes. This is a cold same-thread
recapture; identical bounds/ABA, unmarked topology, stale palette, renderer
publication and native scene mutation can escape observation. No live hook,
automatic dirty-shard producer, native authorization or production write.
The synthetic scene fixture uses an actual arena interleave and DB stage
with explicitly seated recipe/palette, not an original equipped character.

Next integration still needs complete native inventory, true pose/rig
generation and owner-thread enforcement, GPU/CPU equivalence, equipment
semantics, bounded animation interval, automatic mutation source, general
escape, dense narrowphase performance and partition update allocations.
