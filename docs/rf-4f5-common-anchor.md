# RF-4F.5 — sampled common actor anchor

Baseline 5637ec41e517555fc123adcbca7a6fc0161e6948. DbXform.Attach SnapAttached uses the seam
edge, or shell behavior, then samples anchor world position and
RotOf. No-orientation retains the child's own rotation. The compose
fold uses inherited visual scale for independent attachments and
anchor world scale for Grafted pieces, which is not the same as
blindly multiplying the anchor matrix into every child.

Cold read only: accept plain seam mode without installed DB
behavior, text offsets, effects or reference-node compositions.
Validate nominal parent/rider handle, named anchor and composed
descendant ownership. Follow actual anchor owner and each local
part parent to the actor object root; preserve full part/owner
handles and edge kinds. Exact local matrix recomposition and
sampled placement checks precede factorization. For row vectors
the child root edge is childWorld * inverse(anchorWorld).
Compose leaf locals and these edges into actor-root space.
Graft scale is checked against the actual anchor; independent
scale is read from the composed sample, never from a callback.
Repeat the full path and compare marks, transforms and identities
before accepting. This detects observed changes, not ABA or
changes outside the capture; tolerance is not an error bound.

Existing coordinated capture counts sampled common anchor chains
for drawn parts and resolved skin bone influences with shared
65536 work cap. No new hooks, no actual movement changes.
The real DB fixture supplies composed matrices, tests an
independent rider anchored on a graft owned by its nominal
parent, separate inherited scales, mode/budget/cycle refusals,
replacement and marked invalidation. It does not execute native
attachment control or call the transform writer.

Remaining: named/stitched positive skin cases, palette lifecycle,
other attachment modes, native behavior and visual-adjust
provenance, slot retirement/reuse and exact temporal association,
per-link continuous range assembly and numeric proof. Do not
use sampled root factors or successful observations as a permit.
Live interval remains Unknown; legacy guards retained.
