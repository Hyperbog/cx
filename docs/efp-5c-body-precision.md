# EFP-5C — resource-derived body precision

Baseline 618ecf0e2053b141d46728018041f31cb9994062.
All nine separately supplied resources were reopened and matched to
Anim Files.zip by SHA-256. appearance.2da independently specifies
HEIGHT, PERSPACE, CREPERSPACE, WALKDIST, RUNDIST, WEAPONSCALE and
helmet scales. Dwarf HEIGHT=1.5, Elf=1.75, both PERSPACE=.3,
CREPERSPACE=.5/.4 respectively. These are not the same physical
quantity. pmh0 is a dummy hierarchy, not rendered body geometry.
The WOK includes elevated and sloping geometry; do not impose an
axis-aligned wall model on arbitrary resources. Binary animation
tracks and visual tile MDL were not newly decoded.

Keep the actual per-part outward CPU AABB from HostNumericBounds
(effective arena vertices and actual skin palette, world transform).
It is captured/recaptured as part of the existing endpoint shape
identity. Reuse the sphere-based regional broadphase and evaluate
a tighter translated AABB against each finite triangle with a shared
time interval for 13 SAT axes, not a union swept box. Compare exact
derived sphere identity before use. Charge 13 axis work units per
candidate to existing budget. Report direct-body box initial/new
contact and sphere-only counts; graft/rider contacts remain separate.
Missing/mismatched box or unsupported face discards the precision
result. No missing coverage is promoted to clearance.

The box encloses a fixed final CPU pose translated along an observed
root chord. It is not the actual posed mesh, a positive mesh contact,
continuous animation coverage, a physical wall material certificate
or native authority. The result is more precise than the existing
sphere for this reference, subject to arithmetic slack; neither
shape certifies actual mesh penetration. No physical constraints
are applied to movement yet. Native path fence, existing collision
policy and all hard blockers remain. No new per-frame traversal,
native hook or resource change. Body parts grafted to the root need
explicit anatomical/slot qualification, not blanket rider exclusion.

Next: EFP-5D coordinated live enforcement requires a supported
positive body/physical-wall contact producer, current pre-send
ownership and residual native path/host policy. Do not activate
enclosing-shape overlaps as proof of actual obstruction. Tests cover
finite wall miss, oblique wall, varying widths, sphere-only contact,
missing identity, budget and separate attachments; actual game
qualification remains pending. No gameplay package for this step.
