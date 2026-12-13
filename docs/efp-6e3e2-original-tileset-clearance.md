# EFP-6E.3E.2 — original tileset geometry and clearance feasibility

Baseline fad8f2c6961524fb28ecb81a6c1fed5d79403c91. Read-only inspection of mounted user resources, not game execution. Python zipfile/configparser, NumPy and Shapely 2.1.2. No assets edited, extracted into game, or committed. SET has 169 distinct Model entries; 169 named MDL/WOK pairs located across NWN Resources 2.zip (164 matching MDL, 163 matching WOK), tileset_tdc01.zip (2/2), xp2patch.zip (tdc01_h10_01, 1/1), models_02.zip (tall_a01_01, tall_b01_01, 2/2), standalone tdc01_h02_03.wok. Names do not prove runtime resource priority. TCN01_C02_01.mdl exists in xp2patch.zip Models (292170 bytes, binary); TCN01_C02_01.wok in tcn wok files.zip. tcn01.set not found in supplied archives; original wall-test placement and loaded resource versions not established. Do not substitute TDC for TCN. All SET references use names as supplied; no claim all assets parsed.

## Method and measured cases

Read ASCII node verts/faces, apply scale/position including parent translation, accept zero-angle orientation only in this pass. Face material is last column; select Walk=1 using uploaded base_2da.zip surfacemat.2da (Stone 4, Wood 5; Nonwalk 7 and Obscuring 2 not walkable). Union nonzero-area XY projected walk triangles; not an engine navmesh or floor-layer reconstruction. 165/169 WOKs processed; four explicitly refused nonzero rotation (tall_a01_01, tdc01_f10_01, tdc01_f19_01, tdc01_t17_01). Six processed footprints empty; 26 have walkable vertex Z range >0.25, up to 6.0 (o16_01, TILE74, Doors=1). SET HasHeightTransition=0 does not rule out local elevation. No binary MDL geometry decoded. Two ASCII MDLs permit direct static visible-triangle comparison: their embedded AABB verts/faces/position match their external WOK exactly. No assertion about AABB tree regeneration or runtime validation.

| Case | Walk faces/total | XY area (square units) |
|---|---:|---:|
| tdc01_a02_07 (TILE167) | 22/61 | 83.3905 |
| tdc01_a02_08 (TILE168) | 22/58 | 83.2083 |
| tdc01_a02_01 | 14/34 | 78.6560 |
| tdc01_h02_03 (TILE134, bridge top/bottom) | 22/58 | 23.4222 |
| tdc01_h10_01 | 2/32 | 15.6742 |
| tcn01_c02_01 | 40/69 | 53.0034 |

ASCII wall case: intersect rendered static trimesh triangles with rays in +X from x=-4, at tile-local y,z. Compare nearest hit with easternmost walkable XY boundary at that y. Signed delta = visual hit X minus walk edge X; negative is visual surface inside footprint, not necessarily solid volume. At y=0,z=1, A02_07 edge 4.09, Object311 4.10, gap +0.01; A02_08 edge/hit 4.10, Object315, gap 0. At y=4,z=0.5 A02_07 edge 3.0, meshTDC5837 hit 2.72, delta -0.28; mirrored A02_08 y=-4,z=0.5 same delta (meshTDC5844). At y=0,z=2, Rectangle126/129 hit 3.1799, deltas -0.9101/-0.9201 respectively. Heights absolute tile-local, not per-character heights; walkable vertices range 0–0.2 in both models. Not material/solidity/visibility or animated-geometry attestation. These samples disprove universal positive visual clearance, not proof of the exact reported trapping cause. For the bridge and TCN original, only WOK geometry measured.

## Seam and connectivity counterexample

Snap XY to 1e-5 for numerical seam experiment only. Translate second tile +10 Y; join polygons, compare negative buffers of union against union of independently buffered tiles. A02_07 + A02_08 matched seam at y=5 opens 7.6; connected union buffer 0.5 leaves 6.6, separate tile buffer 0.5 leaves zero. H02_03 repeated along its SET bridge axis: seam 2.18, joint buffer r=0.25/0.5/0.75/1.0 leaves 1.68/1.18/0.68/0.18; r=1.09 removes through connection (MultiPolygon). Every positive independent buffer removes seam connection. These are local geometric scenarios, not validated generated area adjacency or engine actor-radius behavior. Actual rotations, group rules, 3D floor levels, path nodes and door transitions must be preserved. The 0.28 and 0.92 intrusions cannot be treated as global correction radii; adding body/equipment support may eliminate legitimate passage. Need preserve escape routes, not just exclude wall penetration.

Public format references: https://nwn.wiki/spaces/NWN1/pages/72417345/Tileset%2BConstruction%2BTutorial ; https://nwn.wiki/spaces/NWN1/pages/38176553/surfacemat.2da ; https://nwn.wiki/spaces/NWN1/pages/179077218/Walkmesh%2BNotes ; https://wiki.xoreos.org/index.php?title=Neverwinter_Nights%2FResearch . Client WOK and embedded MDL walkmesh/AABB must be consistent; path nodes and neighboring tile rules matter. No global asset erosion or WOK-only edit recommended.

## Decision

Reject uniform per-tile erosion as universal fix. Context-aware, floor-specific clearance on assembled native walkable space could be feasible for restricted static walls, but cannot be qualified by projected polygons alone or replace native ownership. Next EFP-6E.3E.3: read-only binary MDL extraction qualification against the two ASCII controls, exact TCN C02 visual-vs-WOK comparison, and actor collision radius/appearance semantics review; determine whether a native walkmesh clearance mechanism already exists and can be used consistently before asset edits. If binary extraction unsupported, identify required ASCII exports instead of guessing. No repeat gameplay tests, new hooks, settings, package or source changes. EFP-5B/EFP-5D protected.
