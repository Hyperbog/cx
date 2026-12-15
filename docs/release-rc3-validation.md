# NWN:EE first-person RC3 HF1 — startup hotfix qualification candidate

Windows x64, original 8193.37-17 executable, verified existing companions, local single-player. Runtime source bcd979a1e025e6103761658d90de99c227be8789, tree 2b0d00e93bf2878b7d43ea09e62a6ee21cdc87c7, [Windows CI 49455220286](https://github.com/Hyperbog/cx/actions/runs/49455220286) passed. HF1 supersedes cfd736d9, whose startup failed due to static knob initialization ordering. The real managed startup configuration path passed in fresh default and enabled processes; the new packaging job repeats both checks. No game launch yet verified. The RC3 packaging workflow independently repeats managed, real scene DB, NativeAOT, compilation and controlled detour checks; it also verifies the installer, PE architecture, companion hashes and extracted ZIP. No stable release or gameplay PASS implied.

## Before installation

Use the inner NWN-EE-First-Person-v1.0-RC3-HF1-<source8>.zip, not the artifact wrapper. Compare SHA-256 with the successful packaging job log and candidate-archive-sha256.txt. Extract into a new clean directory. Verify all SHA256SUMS.txt entries before executing any script. No security scan or signature attestation; do not bypass antivirus. Close game/server and back up the original test save and actual CX configuration separately. Use a disposable save.

```powershell
$bin='D:\SteamLibrary\steamapps\common\Neverwinter Nights\bin\win32'
Get-FileHash -LiteralPath (Join-Path $bin 'version.dll') -Algorithm SHA256
.\WCS-Install.ps1 -Mode Verify -GameBin $bin
```

Report the installed DLL identity first if it differs from manifest.baseline_version_sha256. Do not automatically authorize an unknown DLL or substitute a Git hash. After verifying the prior DLL and archive, use Install; if the known compatible prior DLL differs from the baseline, explicitly provide its verified 64-hex SHA-256 via -ExpectedInstalledSha256. Installer modifies only version.dll, not companion DLLs, game executable, config, game assets or saves. Backup is per package source, verified before replacement.

## Activation (after package approval)

Back up the actual cx.cfg from the settings path in cx.log. Merge the eight exact keys from RC3-activation.cfg; never replace the entire config. Existing RC2 profile plus efpmove.hostwall=true and efpmove.hostreconcile=true. Experimental defaults remain false in the DLL; this is explicit test activation only. Keep detailed geometry review off. Restart. First-person Driving with captured cursor, existing controls and graphics settings.

Readiness lines: [efp-move] restricted host stop prepared; [efp-rc3] exact Update/client/server scope prepared; [efp-rc3] restricted host step gate prepared; [efp-rc3] live host tile corroboration prepared; [cbms] single-player native rate candidate ready. Missing readiness means NOT EXERCISED. A prepared hook is not evidence it executed in game. [efp-rc3-qualification] cumulative counters distinguish candidate, returned veto, confirmed native update/AI, reconciliation readback, overlap and slide selection. Absence of a relevant counter is not a PASS.

## Startup acceptance gate

Prefer the verified RC2 DLL as the prior installed build so HF1 rollback returns to a usable candidate rather than the defective original RC3. If original RC3 remains installed, first use its verified rollback package. Do not overwrite its backup. After HF1 installation and profile activation, launch only to the main menu first; capture the new cx.log. Require absence of the EmbeddedHostDriveTrace static initializer failure and successful service startup before loading a disposable save. If startup fails, close game/server, roll back, restore pre-RC3 configuration and retain the full log. No gameplay testing until this gate passes.

## One consolidated gameplay session

Use the original Peninsula save, then normal ground. Record character appearance, race/class/STR/DEX/CON, equipment, camera mode and installed hash. Mark PASS, FAIL, NOT TESTED or NOT EXERCISED.

| ID | Scenario | Acceptance |
|---|---|---|
| A | Clear ground walk/run, release and reverse | Responsive gait and no drift/jitter |
| B | Original wall: head-on, hold, release, retreat | No persistent trapping, clipping or residual walking |
| C | Existing overlap: retreat; repeat with helmet change | Player can escape; record foot/shoulder/weapon |
| D | Oblique wall, both diagonal directions, corner, doorway | No snap, persistent stutter or loss of control; note unsupported angles |
| E | Jump standing and moving; look down, slope, landing | Camera/body/equipment synchronized |
| F | Clear ground and near-wall combat | Prior attack and equipment synchronization retained |
| G | Two available stat/race profiles, walk/run/jump | Stable character-based rate differences, no checks or jogging |
| H | Third person, free camera, dialogue, area change/reload | Native behavior retained except intentional CBMS rate effects |
| I | Normal FPS and controls | No severe performance regression, crash or log flood |

Save full cx.log, manifest, installed hash and checklist; brief video of movement/animation failures if available. Stop and roll back on crash, persistent trap, severe jitter, lost control or save risk. No intermediate install required.

## Rollback

Close game/server; from same approved extracted package:
```powershell
.\WCS-Install.ps1 -Mode Rollback -GameBin $bin
```
Restore separate pre-RC3 config backup if activated. Keep WCS-backup-<source8>. Never authorize arbitrary replacement of a different currently installed DLL.

## Release blockers and scope

RC3 includes restricted same-owner finite host contact refusal, native prediction reconciliation, inward overlap prevention and player-directed native retreat, plus discrete held-axis contact tangents. Foreign-thread contact cannot veto; host tile corroboration restricted to same tile/floor. Full animated and equipment geometry inventory not proven. Native-blocked retreat not overridden; generalized depenetration absent. Arbitrary-angle continuous sliding and exact fractional speed are not implemented; digital gait may differ. Legacy corrections remain. None of the prior CI checks prove actual game reachability, completed retirement, collision coverage or frame performance. Persistent trapping, significant clipping, severe jitter, jump/combat/CBMS regression, or inability to meet required continuous sliding block stable release. Do not report unresolved features as passed. No runtime source modification in this packaging checkpoint.
