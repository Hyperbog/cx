# EFP-6B.3 — sampled pose-aware compound foundation

Baseline cef48d8560ad3a5d2ae347a3f8597b32fb752aed; protected gameplay remains EFP-5D.

Read effective rigid and skinned vertex bounds from the existing arena
and observed palette using HostNumericBounds. Preserve world-axis
outward sample boxes independently of the older sphere approximation.
Keep generation-bearing owner, part, attachment parent/anchor,
model/node/anchor names, pose matrix, recipe and range identity.
Keep direct body, composed piece, independent attachment, effect and
unknown topology distinct; do not guess anatomical region or equipment
slot from names. No authored model-bound substitution.

The opt-in read is performed alongside the two existing stable actor
captures in the bounded coordinated diagnostics only. Require repeated
compound observations to agree before retaining the immutable value list.
Refused shapes keep an explicit missing-box gap; invalid identity,
mutation, or inconsistent samples produce no compound observation.
Retain permanent inventory, material and dynamic gaps. The list covers
the existing sampled envelopes, not every native mesh. Unsupported
dangly, animated meshes, custom shaders, graft relationships not
established by attachment policy, and omitted meshes are unresolved.

Budget at most 1,048,576 numeric work units per compound read (two per
reserved geometry attempt), retaining the eight-attempt and 500 ms
limits. Performance is not yet live qualified. No animation, native
input, camera, physical surface or movement enforcement changes.
Hard eligibility blockers remain. This phase adds no new collision
response, no continuous clearance declaration, and no package.
Next: CI, direct scene-producer fixture and further region/interval
qualification before any activation.
