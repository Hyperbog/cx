# RF-4F.3 — animation interval source and local hierarchy range foundation

Baseline 8c17eba3d206efdac27591c450680b1468a41bdd. Exact source inspected:
DbAnim.Pose, Runs, Skin, DbXform, DbXform.Attach, AnimKeys, KeyCurves,
ModelDef. DB animation path is CX's engine replacement, not a native
hook or proof of equivalent continuous renderer behavior.

DbAnim.PoseTree uses ModelCache.Bind inverse node mapping and actual
run time, position scale and blend weight. Position and scale blend
convexly when weights in [0,1]. SampleVector uses linear, authored
Bezier (p0+out, p3+in) or optional monotone cubic; KeyCurves.Slope is
Fritsch-Butland. SampleFloat uses linear/Bezier. Slerp does NOT
renormalize. Therefore unit rotation alone is not a valid assumption.
AnimationTrackRange derives component hulls for intersecting segments
and endpoint clamps, including float-computed authored inner points;
sums component absolute maxima, multiplies position scale. Monotone
cubic hull is mathematical, not a float-error proof. RotationGain
uses ideal shortest-arc formula with nonunit key norms and the
quaternion matrix gain bound; refuses extreme/zero norm, invalid
times, malformed tracks, and bounded work exhaustion. Actual float
trig/matrix rounding is not attested.

TryAnimationHierarchy reads one actual active DB run, previous/current
times, exact model/anim binding and local part parent chain. Rejects
wrap/reverse, blends/fades/queued/overlay, LOD, morph, merged or
foreign model parts, malformed hierarchy/duplicate tracks, and optional
squad curves. Missing channel uses current sampled value ONLY and
counts a gap. Composition accumulates local translation and operator
gain to object root. This is a restricted mathematical reference;
the sampled queue can change between observations, including event
callbacks and unmarked pose edits. No future interval is certified.

The existing cold coordinated capture invokes the reader once per
observed body/equipment owner with shared 65536 track work cap. Logs
successful/refused local run trees, missing channels and max local
translation/gain. Body and equipment are still separate local roots.
The reported aggregate does not represent world-space trajectory
bounds or a collision certificate. Capture costs are included in
the existing diagnostic duration/allocations. No new live hooks.
No changes to native animation or movement. Live Interval remains
Unknown; all legacy guards retained.

Remaining: actual per-bone bind and influence-chain mapping (including
StitchSkin, meshInv cancellation and palette publication), attachment
anchor modes, complete run/blend/pose-layer changes and numeric bounds,
root/native commit interval association. Do not use sampled missing
channels or local-only ranges as a permit. Tests cover interval hull,
Bezier tangents, scaling, malformed data, quaternion gain, explicit
hierarchy/attachment and declared common-anchor influence math;
no actual engine or GPU test in this fixture. The real run adapter is
compiled in CI but not executed by the pure fixture.
