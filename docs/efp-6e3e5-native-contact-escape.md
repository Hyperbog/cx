# EFP-6E.3E.5 — native contact, escape and additive guard feasibility

Baseline 1f03a79c98d0f7429cfaf8b06a179282c2209909, main verified identical. Fresh mounted nwmain.exe SHA256 3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a. Read-only objdump Intel disassembly and export names; no execution. Measured spans (RVA/length SHA256):
- 2c3010/81f 22ea1fb9c1ffea84d4fb5e6d69f2bf9e23b60303c24ea81c37d553e0de028de8
- 297860/35f 1837e355fc93fa3338bef4ec02a3c88d50ac71ec1ecad1558f6f4fced16cb9ad
- 297c50/aa7 9cc5e68593b97e0cea6889654da1d4d28d26cf5bfade4117a5f790a24ae7e11b
- 298700/3b9 9a9d578bb2a1857a7b22017a870cfc44efc71ba93d97bb92920cc7445f45392c

## Native geometry and additional radius reduction

CNWTileSurfaceMesh::NoNonWalkPolysOnTile 2c3010 returns 1 on identical XY (2c3165–6f), inverted vertical interval (2c3187–8b), no tested triangles (2c32a3–ab), or completed clear iteration (2c3797); returns 0 at 2c3828 on obstruction. Thus stationary clear is NOT an overlap test. For finite nonzero travel S->E, 2c3191–324e computes unit direction u, normal n=(-uy,ux), and four XY corners S+r*n, E+r*u+r*n, E+r*u-r*n, S-r*n. No backward cap at S. Broad-phase XY and Z interval checks 2c3381–3420; oriented half-plane tests 2c3450 onward, intersection helper 2bf510 at 2c3663, containment tests 2c36c0–3767. This is direction-dependent rectangular geometry, not a symmetric circle or full swept actor. Surface list initialization can occur at 2c3073; do not assume pure trial query. Area NoNonWalkPolysDetailed 297c50 similarly returns clear for identical XY or inverted Z (297d78/93), constructs directional rectangle 297d99–297e7d, tests segment intersections (297860 exported IntersectLineSegments, parallel slopes branch 297af3–afb returns 0; output points written on other branches) at 298459 and containment; separate door result at 298649–656. Do not interpret the segment helper alone as a complete obstacle test.

**Fourth independent radius reduction:** exported CNWArea::NoNonWalkPolysInDoors 298700 loads radius at 298777; 298780–79d independently clamps .1 < r <= .65 to .1, with no tile-mode guard. Door broad phase extends endpoint XY min/max by effective r (2987e5–f3), tests Z (2988c7–f3), uses virtual exclusion/geometry queries (29890d/962), can write blocked object ID (2989e9) and allocate output list (298a01). Not a static wall-only predicate. Changing shared radius or flags affects door semantics and cannot be isolated by one tile patch.

## Directional geometry experiment

Reconstructed the exact mathematical XY corner formula above in Python/Shapely; no native execution, no triangle/door result emulation. Finite wall line x=0, y in [-2,2], r=.30. S/E are illustrative local coordinates, not incident samples.
| Motion | S -> E | Rectangle min X | Intersects wall |
|---|---|---:|---|
| Approach | (.4,0)->(.2,0) | -.10 | yes |
| Normal retreat | (.05,0)->(.15,0) | .05 | no |
| Tangential | (.05,0)->(.05,.1) | -.25 | yes |
| Diagonal retreat | (.05,0)->(.15,.1) | -.162132 | yes |
| Clear parallel | (.4,0)->(.4,.1) | .10 | no |

Normal retreat can avoid testing the original overlap; diagonal retreat can still intersect despite increasing plane distance. The exact runtime outcome also depends on vertical and finite geometry, other obstacles and branch selection. Rectangle is not a monotonic escape guarantee. Finite edge counterexample: wall segment (0,0)->(0,2), start (.1,-.5), end (.2,0), plane distance doubles but segment distance falls .509902->.20. Normal-only tests without finite edge/corner checks are unsafe. Rotating equipment and changing vertical intervals are separate hazards.

## Source comparison and decision

GroundInputPolicy.Select preserves unknown fallback, probes diagonal axes only after blocked wish; CameraDriveService.M11InputProbe applies Peninsula preview veto only under CX_CLEARANCE_PREVIEW && !CX_EMBEDDED_HOST_TRACE, after native clear. StepGuard.M11ProbeInput compares actual/desired (<=.02 separation), excludes airborne/server correction, validates identity before and after native queries. M11PrepareLocalStep restricts one-point keyboard paths, can shorten/redirect; GroundSlide uses six length bisections, angular bracket and final native recheck (no general monotonicity proof); equal angle stops. StepGuard post-walk rewind still exists and cannot undo native side effects. PeninsulaClearancePolicy is fixed human support .51, fixed floor and finite edge; declines non-inward travel. ActorClearanceReference.EscapeFace requires fixed sphere, axis-aligned triangle, same side increasing distance, interior projection for diagonal and FULL final clearance (r+.001); cannot certify every incremental escape. ActorRuntimeEligibility hard blockers unchanged.

A restricted prevention-only additive veto is conceptually feasible for an independently attested straight, level ground leg, static physical finite wall and stable appearance/pose bound; not qualified for runtime. Preserve native 0/unknown exactly; native 1 plus verified newly-entered forbidden clearance may veto only with independently verified actual/desired corridor and host/client equivalent policy. Envelope intersection is conservative potential contact, not proof visible penetration. Already-overlapping, stationary, outward, tangent, mixed corner or uncertain candidates must add no veto in first scope; do not manufacture escape permission or cancel native refusals. Cannot guarantee existing traps resolve; a client-only preflight may leave residual host motion and is not symmetric. Reject global reduction removal (four sites), blind radius inflation, broad setter hooks and overlap-as-block. No new code, binary, assets, settings or gameplay package. EFP-5B/EFP-5D protected.

Next EFP-6E.3E.6: incident-specific geometry/evidence gate and restricted prevention contract decision. Locate original wall-test module placement/rotation and resource priority, actual actor appearance/equipment and motion evidence (prior logs if accessible); compare measured wall, finite ends, actual/desired positions and native verdicts. If original placement or live trajectory unavailable, identify exact missing evidence rather than treating synthetic cases as incident proof. Only if a concrete, reproducible restricted domain can be established consider one bounded additive diagnostic; otherwise retain baseline and document the unresolved architecture, not further synthetic radius tests.
