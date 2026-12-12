# EFP-6C.4 — fixed-sample contact relief

Baseline d85c4e63d05ca4ee1c6f5fa501a77e36906ee004, EFP-6C.3 offline qualified. Protected gameplay EFP-5D.
Use existing continuous camera pyramid and box/triangle SAT to distinguish
initial pairs from new contacts. For each initial pair, require a caller-
declared clear-side placement of the identical fixed shape. It must have
strictly positive support separation on one side of the coordinate-aligned
vertical plane. No side inferred from current root, normal winding or
nearest exit. This witness is a mathematical declaration, NOT verified
historical camera/body geometry; a wrong witness could select a wrong
escape side. It is intentionally not produced by live code.

Signed support clearance along the declared horizontal translation is
affine. Require no inward support motion for every initially touching
pair, strict improvement for at least one and no new contacting pair.
Tangent-only is diagnostic; no candidate endpoint is returned for it.
A partially relieving step is allowed in the reference, not a forced
snap to complete separation. Unknown overrides all positive results.
This is plane support relief, not monotone finite-triangle intersection
volume or actual animated mesh penetration depth. Witness side is checked
per initial pair, not global witness occupancy. Triangle seams can veto
otherwise reasonable escapes. Angled walls, slopes, shape change and
uncertain float root translation return unknown where unsupported.

Shared bounded query, explicit per-pair work; owner-thread scene adapter
rejects stale revisions. All seven hard blockers remain, including actual
native route, residual movement, physical/material authority, inventory,
pose, equipment and escape. No live call site, hooks, new movement
controller, rewind, camera offset, animation or skeleton edit.
Tests use mathematical witnesses; scene fixture widens the wall cube
to avoid unrelated edge contacts while retaining previous tests.
No actual gameplay or host retirement claim. Next qualification, then
6C.5 coordinated legacy handoff contract.
