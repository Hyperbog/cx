# RF-4F.7 — declared attachment and rigid geometry foundation

Baseline 2fad2cffd7a07e3fafe34fb731c924b3f8e6cbe7. The transform writer's AttachScale
uses anchor first-row length for grafts, and ancestor visual-scale
products for independent objects. A sampled relative matrix does
not bound either over an interval. Use explicit declared root and
attachment gains, and compose root to leaf in world axes about the
moving actor origin. Local ranges compose translation and operator
gain. A plain attachment preserves anchor origin; a graft multiplies
the anchor gain by its own scale/rotation gain; an independent rider
resets the linear gain to its declared absolute world bound.
This avoids division by a possibly vanishing anchor scale.

Common-anchor sampled full handles must agree with declarations.
Missing local channels, missing attachment gains, wrong mode,
stale identities, looping paths, invalid values and budget refuse.
Cross-owner skin influence prefix checks join the same reference.
Rigid geometry reads effective arena vertices under lock, including
LOD subsets, using outward-rounded L1 radius. Unsupported recipe
flags, custom shaders and skin/dynamic node kinds refuse. A range
generation is sampled, not a lease; contents and lifetime may change.

Live diagnostic: direct actor local rigid ranges with root gain 1,
no declared attachment gains. Do NOT convert sampled world scale
or rotation to continuous claims. Live skin counters remain the
RF-4F.6 actor-local calculation; cross-owner adapter is fixture-only.
Actual independent visual-scale callbacks, native behavior control,
graft pose inheritance and temporal association are not attested.
No rigid or skin world-motion authorization; interval stays Unknown.
Fixtures exercise declared scale differences and intermediate poses,
effective rigid arena, stale declarations and missing ranges.
Actual handle recycling, named/stitched positive binding, palette
lifecycle and floating-point renderer error proof remain pending.
