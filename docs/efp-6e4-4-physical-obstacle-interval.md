# EFP-6E.4.4 — physical obstacle inventory and declared curved motion

Baseline e5e885bdb76cb33b753d6fb648ecab819f0745dc, Windows CI125 run49179033577/job151287264395 verified exact checkout, 274 new authored-chord assertions in managed and NativeAOT, full scene/native compile and both trampoline fixtures. Read-only original save and asset census performed locally using Python GFF/ERF, 2DA and MDL/DWK/PWK readers from E.3/E.4. Save SHA256 9cf74609f6d7dc5956658dff91ae758670b4ed3f5073c6354d2e5981794e7260. No raw game assets committed. No game execution or .NET SDK locally.

## Actual saved obstacle inventory

Peninsula 192 tile placements, 137 placeables, 22 doors, 40 creatures (excluding saved player). TCN SET missing, cannot resolve all tile IDs or assert resource priority; E.3 finite plaster edge independently reconstructed. Read appearance and GenericType_New against supplied placeables/genericdoors/doortypes tables, not guessed from template names. Matched filename availability, not effective runtime collision:
- 22/22 door MDL instances, 16/22 separate DWK. t_door01 11, t_door03 2, t_door05 1, t_door10 2. Missing separate tcn_udoor_03 (4), _06 (1), _07 (1); all their MDLs present. Do not infer that absence means open, nonblocking or necessarily missing engine representation.
- 129/137 placeable MDL, 119/137 PWK. Missing both plc_k01 (8); MDL present without PWK plc_w02 (10). Saved Static field 69 true/68 false; table Static value not identical for all instances. Creatures remain dynamic separate policy; no static assumption.
- Barrel object756 appearance49 maps PLC_H07; table Static1 vs saved Static0, HP15, usable. MDL SHA256 642cf68d60cbb95daa2a1431d13bf09da67fa13e092eec56f0bd64db2f2cfc70, PWK SHA256 12d66b06fc6495ef1b5f2831a07e0a3f56ffee42e2dfdf5087eaa9b3eb5ff86f. Read 17-node binary MDL, 7 render-enabled mesh nodes and one disabled damage node; authored rendered height .86196m, not live animation. PWK 4 vertices/2 surface7 faces, local z0, XY .89 x .90, area .801m2. This is a navigation footprint, not closed 3D volume; no inference of collision extrusion. Saved root distance to rotated footprint .84437m under assumed +bearing, .65706m under opposite sign; neither is a live placement attestation.

## Door state and finite geometry

Saved AnimationState counts 0:15, 2:7. Fresh nwmain.exe SHA256 3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a. LoadDoor 420968 calls GetOpenState4207f0 as default, reads AnimationState literal de75d0 at420978/985, calls SetOpenState423230 at420990. SaveDoor42293b obtains GetOpenState then writes same field422951. Getter may write state byte +42c based on animation +d8 and returns3 when +498 zero. Setter42325b writes +42c, states0/1/2/3 issue animation virtual calls (0x16/0x32/0x33/0x48 respectively); changes except state3 may call CNWSArea::BudgeCreatures at423381 (closed flag from state==0), open branches call UpdatePlayerAutomaps372900. Thus state transitions have side effects; no blanket door disappearance or state override.

Original generic DWK mesh state names and local bounds (metres, after authored translations; every listed face surface7, 8 vertices/10 triangles per mesh):
| Model | closed XY min/max | open1 XY min/max | open2 XY min/max |
|---|---|---|---|
| t_door01 | (-1.05,-.15)/(1.05,.15) | (-1.07,-1.97)/(-.44,.02) | (-1.089995,-.01)/(-.459995,1.97) |
| t_door03 | (-1.149998,-.2035443)/(1.150002,.1964557) | (-1.03824,-.1235443)/(-1.00824,.0964557) | absent |
| t_door05 | (-1.05,-.1)/(1.05,.12) | same as 01 | same as 01 |
| t_door10 | (-1.03,-.07)/(1.03,.10) | same as 01 | same as 01 |

Top Z2.97, bottom0 except door03 closed -.05. DWK distinct state meshes are NOT vertex correspondence or animation key paths. Generic door03 BlockSight0 despite closed Nonwalk7 triangles. Surface2 Obscuring Walk0/WalkCheck0/LOS1, surface7 Nonwalk0/1/1, surface8 Transparent0/1/0, surface18 Door1/1/0, surface6 Water1/1/1 IsWater1. Existing PhysicalSurfaceReference, CameraMaterialContract and CameraSceneInventory correctly keep nav/render/physical/dynamic semantics independent. No universal solid inference from any table row, alpha, absent mesh or static flag.

## Restricted dynamic motion implementation

DeclaredObstacleChordReference uses existing finite-triangle CameraSphere.Classify and CameraRegionalSweep domain. For independently declared center and three corresponding vertex paths within reserves of their endpoint chords, subtract common A vertex translation from both center and obstacle. Start triangle is fixed in this relative frame; differential B/C motion bounded by max L1 endpoint displacement relative to A. Barycentric convexity encloses triangle for all t, plus declared curvature errors of center and vertices and outward interval bound on rounding of relative endpoint. Missing/nonfinite/negative reserves, unsupported triangles and coordinate domain refuse. No state-to-motion conversion, no clearance permit, no impact timestamp or escape claim. Original CameraDynamicReserve unchanged. Co-moving translation can be clear where absolute start-triangle inflation reports potential. The fixture includes finite edge/height, crossing, curvature, invalid geometry and 200 seeded 65-sample nonlinear tests; C# execution pending CI.

Independent actual-asset illustration: original t_door01 closed DWK (SHA256 a3e529a9a735ddb1f3a5a02c0439033aa7be5a0258a863eff08d2ef6598743c7), hypothetical rigid 90deg yaw around (-1.05,0,0); NOT actual hinge, open DWK correspondence or engine animation. Maximum horizontal pivot radius2.105350327m. Analytical chord reserve r*(pi/2/n)^2/8. For 1/4/8/16 segments reserves .649343/.040584/.010146/.002536m; observed max deviations .616643/.040454/.010138/.002536m, 23432 vertex-time samples total, zero above bound+1e-12. Shows why actual door transition trajectory and subdivision matter; no physical state granted from experiment.

## Decision

6E.4.4 closes saved resource census and declared finite dynamic reference, subject to CI. World coverage, native physical semantics, actual door/creature motion, asset priority, continuous full character pose and native movement authority remain blockers. E.5.1 can proceed offline on qualified declared finite cases only, reuse existing CameraSphere/ActorClearanceReference and curvature references, not another production solver from scratch. Keep all EFP-6E.1 hard blockers, EFP-5B fence and EFP-5D. No gameplay, asset, settings, hooks or distribution changes. Missing TCN SET and listed separate resources are evidence gaps, not required uploads for next offline checkpoint.
