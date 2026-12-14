# NWN:EE First-Person Mod — v1.0 RC2 qualification

This is the single consolidated **gameplay release candidate**, not a stable release. Windows x64, verified 8193.37-17 executable and existing compatible CX companions, local single-player only. RC2 derives from qualified RC1 source bb064f9c27298d500f60458cc7da678105409901. The RC1 live session failed wall collision, jump synchronization and sliding smoothness. RC1 build and packaging qualification passed in [workflow 49396776541](https://github.com/Hyperbog/cx/actions/runs/49396776541). This packaging workflow repeats those checks and exercises the installer, validates DLL machine type and companion hashes, and verifies the extracted archive.

## Install once, preserving your existing build

Use the inner NWN-EE-First-Person-v1.0-RC2-<source8>.zip, not the artifact wrapper. Verify its SHA-256 against the successful workflow log and candidate-archive-sha256.txt before running scripts. Extract to a new directory and verify every SHA256SUMS.txt entry. Close NWN and its server. Back up saves and use a disposable single-player save. No security scan or signature attestation; do not bypass antivirus.

From the extracted folder in PowerShell, with your actual game directory:

```powershell
$bin='D:\SteamLibrary\steamapps\common\Neverwinter Nights\bin\win32'
.\WCS-Install.ps1 -Mode Verify -GameBin $bin
.\WCS-Install.ps1 -Mode Install -GameBin $bin
```

If the older installed version.dll differs from the manifest baseline, report the verified installed hash/build identity first. Only explicitly authorize a known compatible original with -ExpectedInstalledSha256 <exact hash>. Do not substitute the current source commit for a DLL hash. The installer replaces only version.dll and preserves a verified per-source backup. All four companion DLLs, assets, saves and configuration remain untouched.

## Activate the consolidated features

With the game closed, back up the actual cx.cfg (use the settings path reported in cx.log; CX reads beside its user configuration, with legacy sowx.cfg fallback). Merge the six keys in RC2-activation.cfg into the existing settings file, replacing existing values for those keys only. Do not replace the whole file or rename the profile over it. Restart NWN. Use Driving mode with the cursor captured. Retain your usual controls, camera height, animation and graphics settings.

The profile enables Driving, native jump, restricted native host stop, sampled wall approach veto and CBMS. The experimental restart knobs remain default-off in the DLL; the installer intentionally does not edit settings. Do not enable older host clearance experiments or treat diagnostic geometry as enforcement. Check cx.log for [efp-move] restricted host stop prepared and [cbms] single-player native rate candidate ready. Missing readiness means mark related features NOT EXERCISED, not PASS. [efp-wall] sampled approach stop indicates the specific veto was used, not proof all contact is covered.

## One consolidated gameplay session

Use the original wall collision test and a normal area. Record source, character race/class/STR/DEX/CON, equipment and camera mode. Mark PASS / FAIL / NOT TESTED; if the relevant candidate did not activate, mark NOT EXERCISED. Compare small and large appearances or two stat profiles if available without extensive setup.

| ID | Action | Acceptance |
|---|---|---|
| A | Clear ground walk/run, WASD, release, reverse | Responsive movement, appropriate gait, no drift or jitter |
| B | Walk/run head-on into wall; hold, release, back away | No persistent trapping, residual inward motion or sustained walking in place |
| C | Oblique wall, strafe both sides, corner, doorway | Sliding/retreat work; no unwanted snap or loss of control |
| D | Turn, equip/unequip helmet, attack near wall | No significant body penetration; record feet/shoulder/weapon separately |
| E | Jump standing, moving, landing; look straight down; slopes | Camera, body and equipment translate together on takeoff/landing; no visible relative frame delay, broken terrain or snap |
| F | Combat clear ground and at wall | Prior animation/equipment synchronization retained |
| G | CBMS walk/run/jump with differing supported race or physical stats | Consistent movement differences, stable client/host rates and gait; no added checks/jogging |
| H | Third person, free camera, dialog, area transition, reload | Native behavior retained except deliberate CBMS ground-rate adjustment in all modes |
| I | Normal gameplay FPS and controls | No unacceptable sustained performance drop, stutter, crash or log flood |

Use the same graphics settings when comparing perceived performance to your older build. No need to install a second intermediate build. Save full cx.log, manifest, installed DLL hash, checklist and short screenshots/video of failures (video is particularly useful for timing). Stop and roll back on crash, persistent trap, severe jitter, lost control or save risk. Keep old logs separately.

## Rollback

Close game/server and use the same extracted RC2 package:
```powershell
.\WCS-Install.ps1 -Mode Rollback -GameBin $bin
```
Restore your separately backed-up configuration if you changed it for RC2. Keep WCS-backup-<source8>. The DLL rollback is hash verified; configuration restoration is intentionally separate.

## Scope and release decision

Core MDL/WOK mathematics is frozen. This is not complete physical collision enforcement: the veto is limited to sampled rigid direct body parts and supported static axis-aligned tile faces corroborated by native queries; full finite directional slide and existing-overlap recovery remain review-only. Continuous animated body/equipment coverage, actual native cancellation/reconciliation, CBMS rate replication and renderer timing remain unverified in-game. The prior 3.7241 ms P95 four-part/64-face reference result exceeds the 1 ms research target; integrated performance has not been measured. CI and package hashes do not establish runtime performance or behavior. Preserve existing native safeguards; no claim of zero clipping, stable release or all supported character variants until gameplay. Persistent trapping, significant penetration, major synchronization/CBMS defects and severe performance problems are release blockers. Minor edge cases can become maintenance issues after v1.0. No external contact or new research phase.

## RC2 changes and remaining limitations

RC1 live jump frame 1063, at 440.83 ms: actor/shell/object Z=5.379141, root bone Z=4.535057, head Z=6.25574, head-derived eye Z=6.28574 and final rendered eye Z=7.22981. Ground correction layer now restores its prior saved pose before native animation and stands down during local airborne flight; native animation and attachment synchronization remain. Ground pose history resets for landing. A successful animated-eye sample bypasses independent jump height adjustment. The old fallback remains available if rig tracking fails. Native walk/terrain projection and correction bridge remain intact; their physical ownership is not yet replaced. RC1 jump trace showed competing walk projection, but the reproduced eye error was downstream of the head sample. Do not claim full same-frame synchronization until live rendering passes.

Ground input continuity briefly retains a requested tangent (80 ms) only if the new native probe is clear. A previously fully blocked held input needs two fresh clear decisions to resume; changed keys/heading, unknown and retreat do not inherit old clearance. This may introduce a single callback of intentional delay on same-direction resumption. Axis, identity, correction and native collision checks remain. Stop/blocked and camera-review logs are limited to approximately one per second. Research-only detailed geometry review is default-off (efpmove.geometryreview=false). Restricted wall guard now attempts its own current, same-thread scene/rig sample at most once per input frame, without depending on camera review publication. Exact root, pose, attachment and scene checks remain. Near witness can be closer than 22 cm when near a supported face; far witness and native corroboration remain. A bounded once-per-second capture summary identifies rejected stage, successful samples and bracket counts. No general animated collision, arbitrary oblique wall enforcement or initial-overlap recovery added. No measured integrated speedup claimed.

Re-test B (clipping at original and updated Peninsula save, x=155.882858 y=81.398605 z=4.2), C and I (smooth sliding without stopping/jitter), and E (look down; takeoff, apex and landing). Preserve A/D; finish F/G/H if possible. Collect full cx.log and exact installed DLL SHA. The new profile leaves prior five settings intact and disables expensive geometry review; do not enable it during ordinary gameplay.
