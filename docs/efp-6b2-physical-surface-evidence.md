# EFP-6B.2 — physical surface evidence (primary tile foundation)

Baseline f70a34c9b0ef3f357aadba47805e2e241228e848; EFP-5D remains the protected gameplay build.

Reopened supplied base_2da.zip surfacemat.2da (SHA256
dde79c68899fb95b89baa334b30db2b6e29c8a5d30c43910ce28b8bfd1af845f).
Obscuring row 2 is Walk=0 WalkCheck=0 LineOfSight=1 IsWater=0.
Nonwalk row 7 differs at WalkCheck=1; Transparent 8 differs at
LineOfSight=0. Water 6 is 1/1/1/1. Door 18 and Trigger 30 are
1/1/0/0. These are supplied table values, not the active resource
manager's rows. No ID allowlist or opaque-render => solid inference.

Add a cold, bounded primary interior tile AABB face observation in the
existing coordinated point-world refresh only. Preserve tile/owner/part
generation, authored face index, surface ID and sampled enabled state.
Transform original face vertices with the composed part matrix once.
Keep draw triangles unchanged. Compare exact unordered vertices within
the same owner; unmatched may be different triangulation, transform
rounding, protrusion or a genuinely distinct surface. This is not a
polygon-union comparison and never grants a permit.

Two observations must agree under existing scene stamps. Report primary
tile count missing an observed AABB (whole scene), regional face count,
exact draw matches, distinct surface IDs, work and permanent gaps.
Budget or instability leaves physical summary unknown. No extra
walkmesh scan in chord, normal render or input paths. Standalone WOK
objects, native resource precedence, doors, placeables, dynamic
obstacles, active surfacemat rows and full coverage remain unresolved.
No new native hooks, animation, camera, motion or authorization writes.
All existing hard blockers remain. Run managed, scene, AOT and native CI.
