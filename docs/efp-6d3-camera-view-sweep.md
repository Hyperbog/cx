# EFP-6D.3 — rotational and projection reference

Baseline 84427b4eee3a0161c51bf529f748a0a9d0f9a23d, EFP-6D.2A qualified. No live movement or camera writes.
Two explicit mathematical paths; never infer one from observed endpoints.
DeclaredCornerArc reuses the shortest basis quaternion arc, straight eye
and linear local-corner morph. This is NOT linear near/lens/viewport.
Padded midpoint SAT with motion bound and recursive subdivision; skin and
2mm prototype cushion included at endpoints and interval tests.
AllAnglesLinearLensScale reserves a sphere swept along the straight eye
segment for arbitrary rigid orientation. Near distance, tan-half-FOV
slopes and positive XY view scale are declared linear. Independent
maxima/minima bound n*sqrt(1+(x/sx)^2+(y/sy)^2) over the interval.
Use actual reconstructed endpoint radii as well. This handles the
Alloy rotation * XY-scale family, not arbitrary shears, reflections,
asymmetric or nonperspective lenses. Endpoint scale checks (.125–16)
and float allowance are prototype restrictions, not native attestation.
All-angle contact means reserve touched, NOT observed view collision.
Directional absence cannot authorize unrestricted mouse-look.

Both use the sampled spatial owner, outward sphere query bounds,
±4096m domain, 0–1m skin, 64 work units per sphere or recursive node
(including endpoint SAT), bounded existing recursion, shared budget.
Unknown dominates partial results; permanent inventory/material/dynamic
gaps remain. Numerical cushion is not a verified error proof.
No change to legacy SweepPose default padding. No runtime authorization.
Fixture covers clear endpoints/interior yaw, pitch, combined motion,
near/FOV/scale changes and intermediate mixed lens reserve. Real scene
tests lens reserve and stale observation. CI pending. Next 6D.4:
root-relative animated eye reach and actual producer provenance.
