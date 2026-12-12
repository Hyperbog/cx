# EFP-5D — integrated precision review candidate

Runtime baseline c69dd9e205e48f061dd3b3af5b7018b4e7fa7b01
(tree 0d35ab27987d1ccbf9ff00dd95e0136078eeb9e8).
Packaging commit may contain only the three EFP-5D packaging files.
The previously qualified EFP-5A/B/C runtime is unchanged.

## Qualification boundary

This is a reversible single-player diagnostic gameplay candidate, not
a completed precision collision solver. Native input intervention and
EFP-5B path mutation fence are active; host clearance and render-mesh
enforcement are disabled. EFP-5A relief and EFP-5C common-time box
sweep are counterfactual fixed-final-pose references. Neither sphere
nor AABB overlap proves a body mesh penetrated a physical wall.
No new movement authority, equipment exclusion, collider radius,
native hook, resource change or animation modification is introduced.

CI must pass managed observer fixtures (including body relief, native
path fencing and body boxes), real scene database regression, executed
NativeAOT fixtures, native compilation, companion hashes, x64 PE
validation, and disposable installer verification before publication.
No antivirus scan, live gameplay qualification or installation is
asserted. A green build is not sufficient to authorize release.

## Preflight and rollback

Use the inner EFP-5D ZIP, not the GitHub artifact wrapper, and compare
its SHA-256 against the workflow log and candidate-archive-sha256.txt.
Extract to a new directory. Compare each SHA256SUMS.txt entry before
executing any script. Close NWN and nwserver, back up saves, and use
a disposable single-player save. Do not override antivirus protection.

From the extracted directory in PowerShell:

```powershell
$bin='D:\SteamLibrary\steamapps\common\Neverwinter Nights\bin\win32'
.\WCS-Install.ps1 -Mode Verify -GameBin $bin
```

Report the installed DLL SHA-256 and source identity before authorizing
replacement if it differs from the manifest's original baseline.
The working WASD candidate 4fcd39fc may be installed; its exact installed
DLL hash has not been established here. Never infer a hash from a commit.
Only after explicit verification of the original build and authorization:

```powershell
.\WCS-Install.ps1 -Mode Install -GameBin $bin
```

For an independently verified alternate original, pass its exact hash
with -ExpectedInstalledSha256. Preserve WCS-backup-<source8>.
Only version.dll is swapped; the other four DLLs, configuration,
resources and saves are not modified by the installer.
To restore the verified original after closing game and server:

```powershell
.\WCS-Install.ps1 -Mode Rollback -GameBin $bin
```

## One consolidated validation session (after package authorization)

Use original wall collision test module and one ordinary gameplay area.
Record source, area, race, phenotype, equipment, camera mode and gait.
Record PASS / FAIL / NOT TESTED; separate visible clipping from motion.

| ID | Test | Acceptance |
|---|---|---|
| A | Clear ground W/A/S/D, walk/run, release, reverse | Native control and gait preserved |
| B | Head-on wall, hold, release, retreat | No persistent walking in place, trapping or drift |
| C | Oblique entry, strafe, corner, door, opposite walls | No wedging, forced tangent, unwanted snap |
| D | Turn, helmet equip/unequip, unarmed/armed attacks at wall | Record foot, shoulder, weapon clipping separately; no unexpected running |
| E | Repeat B–D with smaller and larger character if available | Record race/phenotype/gear-specific behavior; no universal radius assumption |
| F | Clear-ground combat, jump, slopes, landing | Preserve previous combat timing, movement and camera |
| G | Third person, transitions, reload | No unintended intervention or crash |

Stop on persistent trap, loss of control, severe jitter or crash.
Preserve full cx.log, manifest, installed/rollback hashes, results and
screenshots or short video of visible failures. Restore original DLL.
Do not treat a successful retreat as proof of zero clipping.

## Evidence and next gate

Associate [wcs-coordinated] rows by input, actor/area epoch, scene/body
and frame. Inspect chord_observed, endpoints, chord_gaps,
body_translation, body_initial_contacts, body_relief_contacts,
body_new_contacts, body_box_complete, body_box_initial, body_box_impact
and body_sphere_only. A sphere-only candidate is not a proven physical
obstruction. Missing or incomplete coverage remains unknown.
Review native input, walk and client readback, path mutation fencing,
and residual motion separately. Off-game fixtures cannot certify actual
continuous animation, physical wall semantics, host receipt or native
path ownership. Positive body/physical-wall evidence with explicit
pre-send authority and residual host coordination is still required
before any new live precision enforcement. Do not expand the current
intervention or publish this as a finished collision fix.
