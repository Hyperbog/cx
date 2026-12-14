# EFP-6E.5.4E — original NWN asset qualification

Baseline c195c6acb7558b2d415a190c0de9c59acef06e0a; Windows CI run 49190159982/job151323154172 passed 3507 convergence assertions in managed and NativeAOT. Main checked against baseline before this documentation-only checkpoint. No production source, hooks, assets or packages changed.

## Fresh original evidence

Executed local read-only Python/NumPy/SciPy review, reusing exact integer feasibility and Python SAT reproduction from 6E.5.4C. Script efp_6e54e_asset_review.py SHA256 6e6c41c20a95866b70503cffe2d461dc64475380e7d353c144808a3a0c7b8932; output efp_6e54e_asset_results.json SHA256 47f1fd236e746e33999d2588de25c52af333fb2703009369d5601b3bf1f9a185; prior efp_6e54c_oracle.py SHA256 b1414b3276aea7e55f1ac23047023f5a999c118c49673f8cbcbee0133b9a6aac. Files supplied separately, no licensed geometry or save committed. Raw members reopened and SHA256 recorded in JSON. BIC 169f32e39ac3ec0a86a273180cba7c36c54abdc1d2078046b79906a918ebe420; SAV 7b34f70ca559bb15290ae8147fa85bf72b901250274864991daab7b67e89de90; ARE 60da070bbccdbe5e253637bbfdcf50ae277a4a85db6fedf9286c2ad640a773a8. Read actual BIC root (141.5623779296875,44.114688873291016,4.199999809265137), facing (.0645322725,-.9979156256,0), human appearance6, male, phenotype0. ARE thepeninsula 16x12, tcn01, tile78 ID16 orientation3 height1. Original tcn01.set still absent; mounted tdc01.set is a DIFFERENT tileset. Do not infer mapping or actual resource priority from that file.

Read tcn01_c02_01.mdl SHA256 02d6f622237b2bf591afb27c9eaa5f6110dd8c8b124597bdc6fa5bc9df39633d and WOK d4bc20337476f9c1e90dfcc512b3374d67a87ab6a7abf047d3018216049c8d7e. Reconstruct historical placement (145+localY,45-localX,4+localZ); Line131 five faces bounds X140..145 Y44 Z4.2..7.2; colmesh38 and external WOK 69 faces, matching surface sequence (40 surface4, 27 surface2, 2 surface7). All 69 WOK faces satisfy current shape criterion. Maximum corresponding world vertex difference 5.741103 mm; incident face38 surface2 3.692627 mm. Face54 surface4 is support candidate, not a barrier veto. Source mapping from prior incident evidence, not new SET resolution; no physical/material coverage claim.

## Exact differential results

Reopened pmh0 rig and a_ba walk/run, 18 prior saved-character body assets (16 rigid, chest/head dangly rest only). Parent-scoped animation binding, ideal normalized shortest-arc rotation and linear positions; missing tracks fixed to rest. 1 authored rest pose (18 boxes), 13 each walk/run (16 rigid boxes per pose), 434 part-pose boxes. Declared yaw 180 degrees, NOT saved active orientation, current animation or actual live appearance. Both shoulder meshes included despite cloak-related visibility uncertainty; no cloak, weapon/helmet, attachment, skin, secondary motion, blends, continuous pose or runtime parity claim. Referenced mesh vertices composed in double precision then outward rounded to binary32 box bounds. This is a frozen box experiment, not exact mesh penetration.

Five requests per part-pose: stationary, inward (0,-.25), outward (0,.8), tangent (.3,0), diagonal (.3,.3) m, from actual saved root. Reverse chord uses original box as end box (same occupied set, InitialContact/Impact refer to reverse time). Three inventories: five render facade faces, external WOK face38 only, embedded MDL face38 only. Exact integer feasibility of binary32 inputs versus Python SAT reproduction, NOT C# execution or full scene collision.

| Inventory | Comparisons | Clear | Impact (reverse) | Initial (reverse) | Disagreements |
|---|---:|---:|---:|---:|---:|
| Render facade |10850|9435|762|653|0|
| External WOK face38 |2170|942|670|558|0|
| Embedded MDL face38 |2170|942|670|558|0|
| Total |15190|11319|2102|1769|0|

2170 part-pose requests, aggregated any face contact: 1228 contact in all three inventories, 937 clear in all, 5 render-only (same rest left shoulder, five requests); no WOK/embedded face38 disagreement in this population. Render-only is relative to ONE selected collision face, not the whole WOK or proof of missing physical collision. Shoulder may be hidden by cloak. Stationary render candidate contact in 198/434 part-pose boxes; stationary WOK face38 in 197/434. No claim of actual penetration or incident attribution from AABB contact. Python exact oracle certifies only supplied finite translated boxes and rounded triangles.

## Disposition

Asset-derived differential reference qualification complete for declared scope. No new managed/NativeAOT test execution in this checkpoint; prior exact oracle and convergence CI verified. Retain EFP-6E.1 production authority blockers, EFP-5B/5D, unknown materials/dynamic scene and continuous pose. Original TCN SET/resource precedence, full geometry, visibility, equipment and native effects remain open. EFP-6E.5.4F should qualify near-parallel interval refinement against exact oracle, preserve regression tests and optimize work/latency including tail and refusal measurements; do not infer integrated 1ms target pass from synthetic mean. No gameplay test, guard or distribution authorized.
