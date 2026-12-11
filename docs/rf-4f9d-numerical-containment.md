# RF-4F.9D — conditional CPU numerical reference

Baseline bc6d05c809918fd8bedb590912e4de761defdaf2. Binary32 round-to-nearest unit roundoff 2^-24.
For a four-term dot product, interval real products and sums round
outward in binary64; absolute error gamma(8)*sum(abs(products)) plus
16 minimum-normal floats. Bounded finite inputs/intermediates; includes
possible fused terms and underflow flush. Propagate through stored
palette transforms, positive weighted blend (including non-unit W),
and stored world transform. No matrix inversion accuracy assumption:
palette bytes are inputs, not algebraically cancelled. L1 radius
about the exact observed root. The separate track reference inflates
the declared scalar/vector key hull with gamma(32) plus a bounded
underflow allowance, under the documented rounded-alpha and supported
interpolation premises. No quaternion/trig or previous-column proof.

Optional cold numeric sample within unified inventory gate reads all
effective arena vertices and checks generations, palette and matrix
stability; shared budget charges conservative operation counts.
Report sample availability and sample radius separately; do not
silently inflate or certify the clip interval. Sample coverage only
compares conservative L1 sampled radius against mathematical clip
radius. It can refuse or overestimate; no inference across time.
No new authorization, native hook, GPU fence, or movement behavior.
Tests: randomized actual CPU vector/skin arithmetic, near cancellation,
non-unit weights with world translation, malformed/domain/budget
refusals, cubic hull, real mixed scene arena and actual track sampler.
Remaining: complete interval error propagation through quaternion
interpolation, prior pose, matrix composition/inversion, attachment
gain, root trajectory, GPU shader arithmetic and unsupported inventory.
