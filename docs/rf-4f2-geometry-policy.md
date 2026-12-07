# RF-4F.2 — geometry and collision policy foundation

Baseline cf8284953701ae7b6dc0c39d67834514a1f3e29c.
RF-4F.1 NativeAOT p95 0.0277/1.6664/8.1911 ms for 16/32/128 parts.
128-part query counted 1089600 work units; 1048576 were repeated
owner comparisons. Replace those and duplicate-part linear scans with
two per-call 512-entry stack tables. Full generational uint identities,
bounded probes charged to existing work budget, no cross-pose cache.
Same benchmark and exhaustive oracle remain in CI. Timing targets are
not asserted because runner noise and native in-game costs are unknown.

Escape now accepts diagonal departure from exact axis-aligned finite
triangles if the start projection is strictly interior and the sphere
moves to the same side with strictly greater normal distance and final
plane separation. Distance to a convex triangle is convex along a line;
initial distance equals plane distance and the plane lower bound rises.
This implies nondecreasing distance for the declared fixed sphere.
Strict interior tolerance rejects near-edge numerical uncertainty.
All encountered initial contacts must qualify; any competing impact or
unresolved initial contact suppresses EscapeReference. Pure tangential,
cross-plane, changing radius, arbitrary rotated plane and nonlinear
trajectories remain unqualified. No native movement or animation write.

Skin integration audit: DbAnim.Skin uses StitchSkin(p) before node.Skin,
inverse mesh world, bind and posed bone world matrices; renderer stage
has a separate game-thread clock from upload publication. Shader
cx_bone_v.glsl blends four bone matrices using positive weights.
ModelDef.SkinDef.BoneIndices may exceed packed byte slots. Stitching
changes both the palette and uploaded vertex weights. A live slot,
original node weights or PartWorld alone therefore cannot attest the
posed draw stream. Need exact arena recipe/stream identity, stage
lifetime and deformation provenance before sampling skin. Do not invoke
DbBoneCell/DbBoneStage as read-only access: they can grow the stage.
Rigid capture still marks unsupported geometry. Native mutation
tracking, equip slot semantics, skinned capture, rotated/edge escape,
world inventory completeness and continuous animation are outstanding.
No changes to production enforcement or eligibility hard blockers.
