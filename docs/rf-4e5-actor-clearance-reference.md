# RF-4E.5 — sampled actor pose and equipment clearance

Reference-only. Archive inspected: Anim Files.zip SHA-256
7ef41d8c4c436b863cccbabdd97aff6847ec4a2263fc5aad47b77e96e5c7832f;
13/13 entries CRC-valid and byte-identical to mounted copies.

pmh0.mdl is ASCII, supermodel a_ba, 56 dummy nodes. torso_g, head_g,
lhand/rhand, lforearm, lfoot_g/rfoot_g are pivots, not occupied surfaces.
a_ba_custom.mdl declares mount1start, mount1lp, custom6lp. The supplied
appearance.2da rows 0–6 specify different HEIGHT, PERSPACE, CREPERSPACE,
WEAPONSCALE and HELMET_SCALE_M/F; e.g. Human HEIGHT 2, PERSPACE .3,
WEAPONSCALE 1; Halfling HEIGHT 1.5, PERSPACE .25, WEAPONSCALE .8;
Half_Orc HEIGHT 2.25, CREPERSPACE .7, WEAPONSCALE 1.3.
These are appearance/navigation inputs, not measured swept mesh extents.
The archive does not contain a complete equipped playable-model mesh library.

ActorPoseReference reads composed rigid draw-index vertices and PartWorld,
not the picking bounds or named joints. It follows explicit attachment
ancestry, separating direct actor body from attached objects; attachment
does not establish equipment slot or solidity. DbXform.Attach.SnapAttached
uses parent part transforms and behavior-specific placement; the pose
reader does not call compose. DbAnim.Skin.Palette uses bind, bone world,
mesh inverse and renderer palette; rigid PartWorld cannot represent
skinned geometry. Skin/dangly/unsupported meshes and missing draw data
retain gaps. Capture is cold, not atomic native observation.

ActorClearanceReference evaluates a declared linear-vertex path with
per-part endpoint enclosing spheres. Same pose identity and ordered part
provenance are necessary, not sufficient to establish correspondence.
Nonlinear actual rotations, animated interpolation, skin deformation,
equipment swaps, hidden/merged geometry and native mutation are not
certified. The narrow axis-aligned same-side normal escape check proves
only monotone distance for the declared fixed-radius sphere and sampled
triangle; it does not authorize an escape or resolve simultaneous contacts
against unknown geometry. A no-contact result is not a clearance permit.
NativeGroundContract remains unconditional NativeUnattested; no hook,
movement write, animation override, camera correction or release change.

Next: qualify dense multi-part workloads, pose/geometry invalidation,
actual native pre-commit seam and movement ownership; add complete
skin/equipment capture and an attested interpolation contract before
live enforcement. Do not treat synthetic DB meshes as original game
character assets or the sampled reference as a production fix.
