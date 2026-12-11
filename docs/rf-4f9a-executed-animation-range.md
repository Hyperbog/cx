# RF-4F.9A — actual animation interval binding

Baseline d489c9e57972d4d39caac099ae8d85f8d4402acc. NoteExecutedBinding records the actual model, clip and
binding passed by Pose; run observation records curve mode. ExecutedRun
requires same full actor/scene/thread/frame/step, completed single-run
continuity, generation and references, and current curve mode. Range
uses the pre-run time and posed time, and the actual binding. Refuse
opaque non-transform controllers and optional curved position/rotation
interpolation in strict mode. Preserve missing-channel flags; only
demanded complete influence paths are used in the new local envelope.

TryExecutedSkinRange joins the integrated direct-skin result, captured
recipe/arena/palette identity, actual solve token, common local bone
paths and declared weighted radius. Runtime logs a separate local
reference and leaves interval Unknown. No root or attachment world
gain, no trajectory, no actual prior pose containment, no GPU or float
rounding proof. Model/clip/binding references rely on content immutability;
in-place key mutation or transient curve toggle is not fully attested.
The existing quaternion ideal gain is not a proof of the full-weight
blend's escape against the pre-step column; this remains a mathematical
clip reference, not an actual swept pose guarantee. Missing channels
off the demanded bone paths do not qualify the whole hierarchy. Full
character and numeric qualification remain subsequent phases.

Extend actual-step scene fixture with root position Bezier keys
(0,2,100; actual .1 to .15 interval excludes 100), root identity
rotation and unit scale. Existing mid lacks rotation/scale. Test
local weighted bound, wrong generation, missing path, unassociated
input, actual recycled resource and replay refusal. Native walk
remains synthetic. No movement changes.

## Run #70 fixture correction

The inherited Chain mid position track has three non-Bezier keys;
AnimKnobs.Curves defaults on when the animation master defaults on.
Strict executed hierarchy refuses optional curved position tracks,
even off the demanded bone path. Replace that fixture-only mid track
with two linear keys preserving the same linear motion and missing
orientation/scale. Keep the root Bezier track and all positive bounds
assertions. Guard a failed hierarchy result before dereferencing Links
and report work/mode and observed interval details. This source-derived
failure explanation is pending corrective CI confirmation. No production
acceptance rule is relaxed.
