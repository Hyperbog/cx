# EFP-6E.3E.3 — binary model extraction and native personal-space investigation

Baseline 60e3d002105482b27911c45c5e81987b0c5378a2 (main identical). Reopened original uploads; no game execution or asset modification. TCN01_C02_01.mdl from xp2patch.zip: 292170 bytes, SHA256 02d6f622237b2bf591afb27c9eaa5f6110dd8c8b124597bdc6fa5bc9df39633d. TCN01_C02_01.wok from tcn wok files.zip SHA256 d4bc20337476f9c1e90dfcc512b3374d67a87ab6a7abf047d3018216049c8d7e. Executable SHA256 3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a matches earlier baseline. Runtime resource precedence and TCN SET/placement still unknown.

## Binary geometry method and validation

Read-only Python struct/NumPy/SciPy Rotation/Shapely. Format corroborated against public CC0 template https://github.com/xoreos/xoreos-docs/blob/master/templates/NWN1MDL.bt and xoreos loader https://xoreos.org/doxygen/dd/d7a/model__nwn_8cpp_source.html . 12-byte header: magic 0, model bytes 242356, raw bytes 49802. Model-relative root +72/count +76; node header 112 bytes, children/keys/data array definitions +72/+84/+96, flags +108. Mesh header starts node+112; face definition +8, render flag +108, texture +120, raw vertex offset +444, ushort vertex count +448. Face stride 32, surface at +16, three ushort indices +26. Compose single-key position/orientation (xyzw quaternion)/scale through parent chain. Refuse unexpected node types or transform shapes; validate bounds, indices, counts, finite values, cycle-free hierarchy and face-referenced local vertices against stored bounds. Initial all-vertex bound assertion failed on Rectangle450: unreferenced vertex outside bounds; face-referenced bounds passed on retry. For TCN all mesh face-plane residuals abs(dot(normal,vertex)+distance) <=2.12e-7. Static render-enabled geometry only, not material or animation qualification.

TCN: 63 nodes, 55 mesh nodes (one AABB), 29 render-enabled meshes, 320 rendered faces, all 29 have static alpha 1 (texture alpha unknown). Binary AABB 153 vertices/69 faces; WOK 43 vertices/69 faces. Match each triangle by minimum maximum Euclidean vertex error over all six permutations, require unique corresponding external triangle and same surface ID. 69/69 match within 0.005735 m; 40 stone walk, 27 obscuring, 2 nonwalk on both. TDC01_A02_01 (binary from NWN Resources 2.zip) 26 nodes, 21 meshes, 20 rendered meshes/330 faces; AABB 82 vertices/34 faces vs WOK 24/34; 34/34 same surface and unique match within 0.006302 m. Rechecked A02_07/08 ASCII embedded/external exact verts/faces. No matching binary versions of those two ASCII controls supplied, so no direct ASCII/binary visual round-trip. These are format and collision-triangle checks, not universal decoder qualification. Binary TCN projected walk area 52.99790 vs WOK 53.00339 square units; no exact equality claim.

## Original TCN visual samples

Horizontal rays from interior interval midpoint at tile-local cut and z, nearest render-enabled triangle in boundary direction. Signed gap positive outside walk footprint, negative inside. No texture transparency/solid-volume inference; no actual reported actor pose or placement.

| Cut / direction | z | WOK boundary | visual hit | signed gap | node |
|---|---:|---:|---:|---:|---|
| y=0, +X | 1,1.5,2 | -1 | -1 | 0 | Mesh340 plaster |
| y=-3, +X | 0.5,1,1.5,2 | 1 | 0.99 | -0.01 | Plane143 splotch texture |
| y=-4, +X | 1.5,2 | 1 | 0.94 | -0.06 | Line2831 glass texture |
| x=1, +Y | 1.5,2 | -1.7763 | -2.3 | -0.5237 | Line2205 hardwood texture |

Last cut WOK interval [-5,-1.7763], binary [-5,-1.78]; relative to binary edge gap about -0.52. Line2205 static transformed bounds X=[0.9,1.00000013], Y=[-4.29999971,-1.69999996], Z=[1.1,2.70000005]. This is a rendered surface intersection, not certified wall solidity. Plaster zero clearance is an independent wall case. Treat decal/glass separately, not every visible face as obstacle.

## Native radius evidence (Windows exact image, RVAs hex)

Uploaded base_2da.zip appearance.2da rows 0–6: Dwarf .3/.5, Elf .3/.4, Gnome .3/.4, Halfling .25/.3, Half_Elf .3/.5, Half_Orc .3/.7, Human .3/.5 (PERSPACE/CREPERSPACE); HEIGHT 1.5/1.75/1.5/1.5/2/2.25/2. Public docs https://nwn.wiki/spaces/NWN1/pages/38174921/Creature%2BSize and https://nwn.wiki/spaces/NWN1/pages/38174941/appearance.2da distinguish pathfinding and creature interaction space. Not a full body/equipment envelope.

CNWSCreature::UpdatePersonalSpace 3a7c50 calls C2DA::GetFLOATEntry 1a6c70 with appearance word +a74 and string PERSPACE (rdata ddeb68), writes creature+530 pathfind pointer -> +4 at 3a7d1e; missing fallback .6 at 3a7d65. Calls ComputeGridStepTolerance 293e70 at 3a7d6c. CREPERSPACE string ddebe0 read at 3a7df0, writes +8 at 3a7e4a. HITDIST writes +10, HEIGHT candidate +c (not required here). Separate HandlePlayerToServerGameObjectUpdate 44e7f0 reads PERSPACE 44ee97, writes same +4 44eec7 then recomputes tolerance 44eecc. One field patch could be overwritten. DriveUpdateLocation passes same +530 pointer at 3d4993/3d49b1 to virtual area line query; NoCreaturesOnLine reads +8 at 36ed8f. Creature spacing is distinct from static wall test.

**Nonlinear radius reduction:** TestLineForWalkableOnTile 2c5250 obtains pathfind argument from stack at 2c537a, uses +4 at 2c53f5 and calls NoNonWalkPolysOnTile 2c3010 at 2c542b with final flag 0. At 2c308c–2c30b3, if flag is zero and radius >0.1 and <=0.65, set effective xmm8=0.1. Exact IEEE floats from d83b74=.10000000149 and dc29e0=.64999997616. ComputeGridStepTolerance 293e70 independently reduces that same range to .1 before grid division, not a general field overwrite. Thus ordinary PC values and moderate increases may have identical effective clearance on this mode. Do not increase above .65 blindly; discontinuity, path connectivity and combat implications. Complete keyboard-to-this-tile-mode call chain not yet established; not proof this clamp alone caused trapping.

ClientSideWalkCommand 7fdeb0 loads creature+300 -> +e0/+e4 at 7fe0a8–c7; forwards two floats to 7e6a20 at 7fe12c–147 and later queries. Helper forwards first float at 7e6c7a and calls 84f1f0, second float plus .1 used at 7e6c55–5f. Need actual client field initialization/table lineage and query-specific semantics, all recovery/walk branches and asymmetric clamp analysis before adjustment. No raw memory writes or hooks authorized.

## Decision

Native personal-space mechanism exists but is not yet a shared appearance-specific clearance invariant. Reject blind 2DA inflation and global WOK erosion. Next EFP-6E.3E.4: trace actual host keyboard wall-test call graph/mode and client radius initialization/consumers; establish whether a consistent native query-level policy can preserve movement, combat, doors, stairs and narrow passages without patching general position or allocation routines. Distinguish effective radius from table value; if no supported shared semantics, stop that architecture. Original tile placement/SET still missing; no claim of exact gameplay incident reproduction. No new gameplay trial, source changes, package or authority; EFP-5B/EFP-5D protected.
