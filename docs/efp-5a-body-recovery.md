# EFP-5A — body contact response foundation

Baseline 4fcd39fc67fd0f59fb9f9aab7549e3afb4059080, reported working WASD. Review the exact native
seam audits RF-4F.3 before intervention. Host ordinary NoCreaturesOnLine
refusal precedes subarea/door/root commits, but only receives XY and does
not cover prior ComputeSafeLocation recovery or subsequent height.
Client prediction installs two points, advances cursor, sends before local
prediction, and can retain old paths/animation on refusal. Neither a
waypoint count edit nor a post-step root rewind is a new safe authority.

## Original resource audit (user-provided files)

The nine separately supplied resources exactly match the corresponding
members of Anim Files.zip by SHA-256. tcn01_c02_01.wok is ASCII, node
colmesh38, position (0,0,3.1), 43 vertices, 69 faces. The supplied
surfacemat.2da distinguishes Stone (4: Walk=1, WalkCheck=1),
Nonwalk (7: Walk=0, WalkCheck=1), and Obscuring (2: Walk=0,
WalkCheck=0); all three appear in the WOK. TILE16 in tcn01.set maps to
tcn01_c02_01, WalkMesh=msb01, one door. Neither the visual material nor
nonwalk ID alone establishes a collision solid. pmh0 is a dummy-node
hierarchy (supermodel a_ba), not the actual equipped body mesh. Resolve
actual loaded geometry and pose; do not derive a universal collider
from its pivots or blindly use stock appearance values. The binary tile
MDL and binary animation tracks were not decoded in this checkpoint.
No game resources are copied to the repository.

## Implemented algorithm

For a fixed enclosing sphere along a declared horizontal segment,
qualify incremental same-side retreat from a finite vertical axis-aligned
triangle, including a strictly interior tangential projection for
diagonal/parallel motion. A full exit in one frame is unnecessary.
Multiple body contacts are conjunctive: new impact dominates, then
unresolved initial contact, then improving/parallel initial contact.
Graft/rider contacts remain separately reported, not body restrictions.
Direct-body ownership is not complete anatomical/equipment semantics.
Floor, tilted faces, uncertain edges and pose changes are not certified.
No new clearance is inferred from missing coverage or a sphere overlap.

Integrate in the existing bounded final-pose chord review without a
second spatial traversal. This is a counterfactual reference, not
evidence of the actual earlier pose or route. Existing contact flags,
budgets, mutation gates, eligibility hard blockers and legacy behavior
remain unchanged. No native write or hook change. Fixtures exercise
partial recovery, tangent, opposing contacts, new impacts, equipment
separation and budget refusal. CI must qualify before next component.

Next: establish an actual pre-send/host refusal and residual-path
coordination contract for supported static wall geometry with positive
body evidence (not a broad enclosing sphere alone). Obtain exact native
binary if further instruction verification is needed. Then implement
and qualify bounded live intervention with explicit scope/fallback.
Do not publish a gameplay candidate solely for this math component.
