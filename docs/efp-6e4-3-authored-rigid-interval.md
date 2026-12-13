# EFP-6E.4.3 — authored rigid interval curvature reference

Baseline 584999c9a5a30d0b9a3e6a4637e0e4f84411cd98. Adds off-game declared math only, not runtime envelope authority. Actual assets read locally, hash-checked against EFP-6E.4.1/.2: pmh0, a_ba, footl004/footr004. Python/NumPy/SciPy standalone review (provided to owner with JSON results; no licensed MDLs in Git). Local .NET SDK unavailable; new C# fixture requires Windows CI, do not claim it executed until job log verified.

Initial reader refused nonzero authored rest rotations; corrected to compose original axis-angle rotations (lforearm about -0.069811 rad, plus five tiny cloak-dummy rotations). Rest scale is unit. This supersedes any blanket identity-rotation assumption, not a change to original assets. Parent-scoped animation binding; only walk/run, full-weight single-run, scale1, normalized shortest-arc interpolation and affine position. Absent tracks explicitly fixed to authored rest in this offline declaration ONLY. 39 combined distinct referenced vertex indices per foot average (78 total across both boots), not live grafts. No optional curves/blends/IK, skin, dangly, actual equipment, root trajectory or engine numeric parity.

## Mathematical implementation

Existing AnimationTrackRange magnitude and Radius reused. New AuthoredRigidChordRange.TryLink refuses interior keys, invalid times/domain/norm, malformed tracks and exhausted work. For nearly unit raw key quaternions, normalized chord squared <= raw difference squared/(norm product), including sign equivalence. Shortest SO(3) angle <= pi * chord, conservatively <=5 times raw L1 difference given norm >.99. Divide by key duration to bound angular speed. Affine translation velocity bounded by L1 difference/time; endpoint hold outside key range. Split at ALL key boundaries along each leaf-to-root chain. Unit-scale normalized rotation: for y=R*x+T, radius <= r+|T|, speed <= v+w*r+|T'|, second derivative <= a+2*w*v+w^2*r (T''=0 on this interval). For exact chord between endpoints, deviation <= max acceleration*h^2/8 by linear interpolation error, including vector norm via integral kernel. Binary64 outward steps on bound arithmetic, conditional on declared exact ideal model. No guarantee on numerically computed endpoints, normalization implementation or native float/GPU. No use on blends, rotations with nonunit gain, nonunit scale or unsplit key times. Caller must declare entire real chain, cannot infer authority from a successful math result.

## Local actual-asset results

First-order displacement enclosure relative to start, 378 clip windows, 501228 vertex-time samples, zero failures at 1e-9 m tolerance. Root-centered spheres ~3.05 m walk, 2.97 m run; first-order worst at 120Hz .44124/.76504 m, rejected as practical clearance. Second-order key-split chord reserves:
| Clip | Hz | Foot-specific segments | Vertex-time samples | Max reserve m | Median reserve m | Sample max abs Y m | Endpoint+reserve abs Y m |
|---|---:|---:|---:|---:|---:|---:|---:|
| walk |30|116|76908|.319449|.014461|.655209|.840982|
| walk |60|176|116688|.079864|.007784|.655209|.667550|
| walk |120|296|196248|.019966|.002265|.655209|.657498|
| run |30|88|58344|.870839|.106625|.722305|1.344019|
| run |60|136|90168|.217714|.050025|.722305|.778483|
| run |120|232|153816|.054429|.013223|.722305|.733952|

Total chord segments 1044, sample count 692172; zero violations exceeding 1e-9 m; smallest numerical margin -3.68e-16 m (roundoff, not exact endpoint certification). Sampling falsifies rather than proves; proof is conditional analytical bound. 120Hz is mathematical subdivision, not required game FPS. At 30Hz max reserve remains too broad; do not set fixed personal-space to these values. Use directional endpoint geometry with curvature reserve, not root sphere. Separate foot samples from actual contact/escape. No full character continuous bounds yet.

New fixture covers affine/stationary, half turn, parent cross term, sign-equivalent quaternion, dense ideal samples, unsplit key refusal, malformed/numerical/budget/mixed-window cases. C# fixture called from existing wcs-contact-check Program; compilation and test execution pending CI. Python audit not C# execution. Existing unified/temporal gates unmodified.

Next EFP-6E.4.4: static physical obstacle inventory, finite surfaces, door/placeable/dynamic semantics, alongside explicit geometry completeness gate. E.4.3 restricted rigid reference only; full pose (skin, grafts, equipment, eye, dangling and actual runtime composition) remains a blocking input to E.5/E.6, not silently passed. No new gameplay test or native movement guard, no asset changes or package. EFP-5B/EFP-5D and all hard blockers remain.
