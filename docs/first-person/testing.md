# ARCH5 candidate record

Windows x64, NWN:EE 8193.37-17, local single-player. Keep the original candidate
separate from any subsequent rebuild. A different build needs its own recorded hashes.

## Identify the original package

[Run 49702455520](https://github.com/Hyperbog/cx/actions/runs/49702455520)
packaged [4d29841](https://github.com/Hyperbog/cx/commit/4d29841f19d3c484587643540ee84204aea1eb7d)
from [runtime ee70dba](https://github.com/Hyperbog/cx/commit/ee70dba3be3df493181086bf2f2c40a46ea8ccf0).
GitHub artifacts expire. A missing artifact leaves the original build unavailable
unless you retained a verified copy.

| File | SHA-256 |
| --- | --- |
| Original GitHub artifact ZIP | `63f05bf32f34859d52d385f0904e8b077f7f47591e099762e25d897733d1bc6a` |
| Inner `NWN-EE-First-Person-v1.0-RC3-ARCH5-4d29841f.zip` | `9e9bd00bb80774d9f268a807696c81c2acbf138efd64289b71fd2ad6bb6a0ed8` |
| ARCH5 `version.dll` | `2887bc6d030892749d6701464f247a622ce85bfcb0b70d5af97109fc7bd7dc92` |

Use PowerShell `Get-FileHash -Algorithm SHA256 -LiteralPath <file>` for each
layer before using it. Verify the inner ZIP before running any extracted script.
Stop on a mismatch. Follow [VALIDATION.md](../release-arch5-validation.md) for
the inventory check, backup, verification, installation and rollback. Compare
the installed DLL with the matching build. Keep the prior DLL hash and a copy
of the actual configuration. Rollback restores the prior DLL. Restore the
configuration separately.

## Gameplay checks

Record the DLL hash, save, area, character, equipment, view and activation keys.
Use the same conditions on ARCH4 and ARCH5. Start each run at the main menu.
Check startup readiness first. Stop for a crash, severe jitter, trapping or loss
of control. Keep one full log per launch.

| Test | Record for each build |
| --- | --- |
| Hold forward plus left, then forward plus right against the same facade | Pace, stutter, animation, edge release, inside corner, reversal and escape from overlap |
| Approach and turn beside a wall, then pass through a narrow door | Body penetration, weapon and shield penetration, camera exposure as separate results |
| Aim at an NPC and chest in front of a wall, behind it and through an open door | Hover name and ordinary click for each case, then repeat with a closed door and record Tab separately |
| Move freely, walk, run, jump and fight | Responsiveness, timing, frame time and camera stability |
| Select ground, drag inventory, switch perspective, enter dialogue and change areas | Correct selection, controls and state after returning |

Use **PASS**, **FAIL**, **NOT TESTED** or **NOT EXERCISED** per check.
Use NOT EXERCISED when the necessary path never ran. Compare against the
[acceptance criteria](issues.md). Include timestamps for visible defects.

## Read one session

From the repository root with Python 3, substitute the actual log path.

```sh
python tools/live/rc3_qualification.py cx.log
python tools/live/arch5_slide.py cx.log
```

Confirm the build before interpreting summaries. The first tool also accepts
older sessions. A missing slide burst cannot demonstrate smooth movement.
Inspect the raw decision, attempt, return and host rows around each symptom.
Check for changes in heading before inferring oscillation. Check receipt and
inventory counters separately. Host veto and prediction installation must stay
at zero. Review the [observation limits](../efp-active-action-observation.md).

For code changes run the [contact and scene checks](../../.github/workflows/wcs-contact-compile.yml).
Use the [candidate workflow](../../.github/workflows/wcs-arch5-candidate.yml)
for Windows packaging, startup, installer and archive verification. Its staging
script pins a runtime tree and enumerates allowed packaging and documentation
changes. Qualify a new runtime separately before packaging it.
