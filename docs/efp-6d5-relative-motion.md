# EFP-6D.5 — continuous relative-motion camera reserve

Baseline 790b3a0a38fb7de4225615a85ac80f96cf781859; 6D.4A qualified. No gameplay writes.
CameraDrawReference.ScanObstacles excludes all verified character-owned
geometry (not just player), keeps uncertain materials and records doors
and other motion-unverified surfaces. Current indexed region is a pose,
not a swept obstacle inventory. A door may enter a local camera query
from elsewhere in that region. Never use a local start-only query here.

Review the entire declared observed region. Every indexed face needs
one declaration keyed by generation-bearing object/part and face index,
with identical start triangle and evidence. Duplicate, missing, extra,
wrong start, unsupported or stale declarations refuse. Interval labels
are shared caller-declared parameters, not clock/trajectory receipts.
Linear vertex correspondence or an explicit nonnegative bound on each
vertex's deviation from its linear chord only; do not derive either
from two captures. Static is a declared zero displacement/deviation.

Subtract A's translation from the camera's linear root chord, enclose
the remaining B/C displacement by maximum L1 residual, and add
declared curved deviation and float conversion allowance to the
6D.4 root-relative camera reserve. Pure common translation avoids
the false rejection of equal velocity by absolute displacement.
A convex combination of vertex errors is bounded by the max.
Test all faces, accumulate fixed/moving potential contact counts.
No TOI, no sequential corrections, no escape/actual collision claim.
Full observed inventory scan with dictionary, caller scratch, bounded
work (query + 1 per row + 64 per pair), ±4096m domain, 2mm extra
prototype cushion. Not formal rounding or wall-clock validation.

Reuse animation reserve construction, same scene owner mutation gate.
Scene fixture declares a door translation from actual sampled faces
and verifies missing face and stale revision rejection; not actual
hinge trajectory. Unknown discards partial results. The existing
collector omits other creatures, may omit entering objects outside
the observed region, and lacks complete physical/material/mutation
authority. Rotating doors, platforms, skinning and changing topology
need real continuous bounds; no new producer attestation. No live
movement response or guaranteed close approach. All blockers retained.
CI required before next integrated camera qualification.

## EFP-6D.5A — first CI correction
Run 49075621639: managed reference 21 assertions passed, scene failed
with DrawBounds (work 46). The existing picking semantics fixture
intentionally has missing draw meshes outside the regional query.
SceneSpatialReference also audits whole-scene inventory, so Unknown
was correct. Use the existing isolated NewScene fixture pattern for
both spatial update and positive relative-motion checks; explicitly
add an out-of-region missing-draw object afterward and require Unknown
with DrawBounds. No production predicate or algorithm changed.
