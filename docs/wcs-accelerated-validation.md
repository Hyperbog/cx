# WCS accelerated gameplay candidate
Single-player review only. Native input and local prediction guards are modified.
Rendered animated mesh collision remains diagnostic. No security scan or
signature attestation. Back up saves separately and use a disposable test save.

## Installation and rollback
Compare the inner ZIP SHA-256 against the workflow log and archive hash file.
Extract it and compare all files listed in SHA256SUMS.txt. Close NWN/server.
Run in PowerShell from the extracted folder (adjust path if necessary):

```powershell
$bin='D:\SteamLibrary\steamapps\common\Neverwinter Nights\bin\win32'
.\WCS-Install.ps1 -Mode Verify -GameBin $bin
.\WCS-Install.ps1 -Mode Install -GameBin $bin
```

The script checks the supported game executable, companion DLLs and payload.
If the installed version differs from the known baseline, stop and report
the current SHA-256 and build identity. Only explicitly authorize a known
compatible original using -ExpectedInstalledSha256. Preserve the verified
WCS-backup-<source8> directory. Only version.dll is replaced; configuration,
companions, saves, and game assets are untouched. Roll back after closing NWN:

```powershell
.\WCS-Install.ps1 -Mode Rollback -GameBin $bin
```

## Single consolidated gameplay session
Record candidate source, race, equipment, area/module and movement controls.
Use the original wall fixture and a normal gameplay area. Mark PASS / FAIL /
NOT TESTED. Record whether retreat works and capture visible failures.
| ID | Action | Acceptance |
|---|---|---|
| 1 | Free walking/running, release, reverse | Stable gait and immediate control |
| 2 | Walk/run head-on into wall, hold then release | No sustained walking in place, jitter or drift |
| 3 | Retreat, strafe both ways | No trapping; immediate directional control |
| 4 | Oblique and diagonal approach, corner, door | No wedging, severe snap or unwanted movement |
| 5 | Unarmed/equipped, turn, attack, equip/unequip helmet near wall | Record feet, shoulder, weapon clipping separately; no equipment-triggered running |
| 6 | Jump clear ground, slope, wall | Existing jump and landing preserved |
| 7 | Combat on clear ground and near wall | Weapon/animation synchronization preserved |
| 8 | Third person, free camera, area transition, reload | No unwanted filtering or crash |
| 9 | Repeat essential wall cases with different race/size if available | Record size-specific restrictions or clipping |

Stop on crash, persistent trap, severe jitter or loss of control; preserve logs
and roll back. Upload completed table, manifest.json, complete cx.log from this
run and relevant screenshots/video. Keep prior logs separately. Native movement
passing does not establish zero visual penetration.

## Keyboard regression correction
The prior candidate 007702e8 compared the internal UpdateDriveMode callback
pointer with the outer CClientExoApp pointer. The corrected adapter resolves
the outer wrapper to its current internal client before comparing identity.
This is a source-confirmed defect, not yet a live-confirmed recovery.
Before installing the corrected candidate, use the OLD candidate's rollback
script to restore its verified original DLL. Do not authorize the defective
candidate as the original baseline of the replacement. First test ordinary
W/A/S/D on clear ground in first person, walking/running and key release.
Only continue the wall checklist if these pass.
