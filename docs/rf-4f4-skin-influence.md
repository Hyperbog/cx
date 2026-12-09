# RF-4F.4 — sampled skin influence provenance foundation

Baseline 64c3f50985e2c04c10c2a95a18e2f71768082b4b. This is cold CX DB observation only. The effective
skin is StitchSkin(part) before the model skin; the arena interleave
is authoritative for packed slots and weights. The renderer maps binary
node->slot tables differently from ASCII slot lists and named tables.
The named path uses the existing resolved cache (skin, anchor, root,
tree generation); numeric derived binds use only an existing cache.
The reader refuses unresolved positively weighted slots, stale
matrix agreement, malformed ancestry and exhausted work. Each used
slot records the full bone owner, local parent chain handles, actual
inverse bind and sampled L1 bind-space vertex radius. It does not
infer a constant from an identity fallback. Exact staged matrix
comparison uses the renderer convention bind * boneWorld * meshInv
and Store, rather than treating bone slot numbers as node indices.

In real arithmetic the mesh inverse cancels against meshWorld after
skinning, if the same invertible mesh transform is used on both sides.
No floating point cancellation proof is made. The per-bone radii
are sampled float transforms, not outward-rounded interval bounds.
The published flag means only a non-fresh DB slot matched the CPU
upload stage; it does not prove GPU upload, draw execution, or a
frame/pose publication lease. Named cache and compiled-derived cache
identity limitations remain; no cross-object anchor interval is
asserted. Local parent chains stop at their owner, not the actor.
A 262144 shared work cap bounds the additional cold capture; no new
hot hooks, no render or native movement changes, no permit.

The real scene fixture exercises a compiled node->slot map, effective
arena weights, actual inverse bind, full handle, fresh stage and
stale matrix/budget refusal. Named/stitched positive cases, slot
reuse and publication lifecycle, floating-point bounds, cross-owner
anchors, temporal association and actual GPU execution remain open.
Live interval remains Unknown; existing guards are retained.
