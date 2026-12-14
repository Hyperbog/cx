# EFP-6E.6B — engine-maintainer technical handoff

**Request:** identify or provide a supported prospective movement interface for NWN:EE Windows client and embedded host. This is a design-review request, not a claim of an engine defect or request to approve an existing detour. CX project: Hyperbog/cx (upstream nwncxee/cx). Qualified code: 32a655158da8c8aa896dbd2a5d94444e4d9ae2d8; Windows [run 49192803657](https://github.com/Hyperbog/cx/actions/runs/49192803657), job 151331707125. Handoff baseline: 1c6031939eacb7e9360b5f493b47c39767878f67.

## Problem and evidence

First-person keyboard locomotion can leave visible feet/body/equipment inside wall geometry while the native root remains on the walkable side. User reports walking in place/trapping. Historical incident reports also record residual inward movement after input was blocked: Y44.599846 to Y44.11 (0.489846m), about 256ms, with local and host paths continuing; retreat later succeeded. Not all reported traps are attributed to this mechanism; raw historical logs are not available for fresh review.

Original save: thepeninsula, TCN01, tile (14,4), ID16 orientation3 height1; male human phenotype0; saved root (141.562378,44.114689,4.2). Reconstructed tcn01_c02_01/Line131 facade Y44, X140–145, Z4.2–7.2; selected collision face38 ends near X143.22. Original MDL/WOK maximum corresponding vertex difference 5.741mm. Actual resource precedence, active pose and original TCN01.SET remain unverified; supplied TDC01.SET is unrelated. See [incident](efp-6e3e6-peninsula-incident-contract.md) and [saved state](efp-6e3e7-saved-state-reconstruction.md). Save and binary can be supplied privately by owner if permitted; no game resources attached publicly.

## Build-specific native evidence

Audited nwmain.exe: 21071872 bytes; SHA256 3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a. Hex RVAs below are historical static-analysis witnesses for this exact binary, NOT portable hooks or exhaustive writer enumeration.

| Producer | Evidence / question |
|---|---|
| Host normal drive | DriveUpdateLocation 3d4750: early XY check 3d49d2, height recompute 3d4b33, SetPosition 3d4b52. Where is final prospective XYZ available before effects? |
| Host recovery | AIActionDrive 3b963c ComputeSafeLocation, 3b966a SetPosition precede ordinary drive. Can recovery be reviewed atomically? |
| Host ordinary walk | WalkUpdateLocation 3dbd10, commit 3dc050. Does the same contract cover non-drive path progression? |
| Client prediction | 7fdeb0, path install 7fea93. Can proposal be separated from installation? |
| Client walk | 8114d0, helper 811fc0 advances cursor via virtual call 8120d5 before movement 811ac7. Is there a prospective cursor/arrival boundary? |
| Interpolation/correction | 804840 mutates timer; incoming update installs path 783569, snap 783944. How is mandatory reconciliation preserved? |
| Relocation | Host jump-to-object/point commits 3c26ac/3c33c1; explicit relocation semantics required. |

See [writer census](efp-6e3e1-movement-effect-feasibility.md), [dispatcher decision](efp-6e3d11-dispatcher-feasibility.md), [radius symmetry](efp-6e3e4-radius-chain-symmetry.md), [escape semantics](efp-6e3e5-native-contact-escape.md). Generic void SetPosition suppression, global radius modifications, post-hoc rewind, input cancellation and action allocation tracking do not establish complete effect ownership.

## Requested interface contract (proposal, not existing API)

1. **Prospective native movement:** immutable request with build/session/actor/area/controller and authority generation; actual and desired XYZ; ordered proposed legs, floor, time interval, movement kind, command identity and residual/recovery origin. Engine declares complete producer coverage, native refusal semantics and any side effects before review. A supported refusal leaves cursor, root, desired position, timers, events and replication coherent. Engine validates any shortened/redirected proposal before committing once; native vetoes remain authoritative.
2. **Lifecycle:** establish single owner, acquire scoped evidence, validate revisions immediately before commit, consume authorization once. Provide explicit cancellation/drain/revocation on actor/scene/appearance change, takeover or correction. Mandatory reconciliation/relocation must have a documented policy; never suppress them through an ordinary walking veto. Engine retains action lifetime, movement animation and replication. Existing legacy corrections transfer as one group only with proven ownership; no rollback of irreversible effects.
3. **Geometry producer:** immutable, bounded continuous body/attachment/eye envelopes, actual loaded resource identities and revision, pose/rig generation, complete static and dynamic physical inventory including floor and door semantics. Separate body obstruction from equipment/view/support policy. Do not derive solidity from render flags or WOK alone. Host must not read mutable client renderer DB. Independently attest final camera fold, publication, actual render consumption and lifecycle; late receipts cannot authorize prior motion.
4. **Recovery:** existing overlap distinct from new contact. A clear witness must be attested, not fabricated from nearest exit. Permit only native-approved motion with justified finite contact improvement and no new obstruction; unknown cannot become clear.

## Available implementation and acceptance

CX has finite common-time SAT, exact rational offline oracle, declared directional slide and overlap recovery. F2 CI passed 10,567 listed assertions in each managed/NativeAOT environment, including 208 repeated reviews and 1,854 exact checks; 928/928 exact boundary contacts preserved, 396 conservative candidates remain. Python asset regression: 15,190 classifications matched exact oracle, not compiled asset or live pose proof. See [final qualification](efp-6e5-4f3-final-offline-regression.md).

Before activation require producer-complete off-game tests, stale/repeated authorization rejection, residual/recovery and correction tests, no partial side effects on refusal, complete continuous geometry and separate policy qualification. Measure representative visible appearance/attachments and dynamic inventory, >=1000 steady samples/workload, p50/p95/p99/max, bounded refusal/work and all-producer allocation. Integrated target 1ms/65536 bytes NOT qualified: four parts/64 distinct faces P95 3.7241ms, refusal 3.7197ms. Only then consider reversible integrated gameplay qualification against EFP-5D.

## Requested maintainer response

Please identify supported API/source location, compatible builds, producer/thread coverage and refusal/commit guarantees, or explicitly state which require engine changes. Can CX contribute an upstream implementation or use an existing extension point? If no complete interface exists, what minimal engine changes would provide it? Is a restricted scope defensible with documented exclusion and drain semantics?

Until answered with evidence: NO-GO. Preserve EFP-5B mutation fence, EFP-5D and all seven hard blockers. No speculative hook, gameplay package or enforcement. If unsupported, defer wall enforcement rather than repeat synthetic testing. Owner approval required before any external submission.
