# RC3 ARCH5 — diagnostic candidate

Windows x64, NWN EE 8193.37-17, local single-player. Qualified runtime
ee70dba3be3df493181086bf2f2c40a46ea8ccf0, tree 2fa6aae137383a9b0c57eb62a17294b8625a27ac. Windows runs 49698619755 and 49698619674
passed. This packaging-only checkpoint repeats the Windows qualification.
No gameplay or security qualification is implied.

Verify the inner ARCH5 ZIP against successful CI and candidate-archive-sha256.txt.
Extract into a new directory. Verify SHA256SUMS.txt and exact inventory before
executing any script. Close NWN and its server. Back up saves and actual cx.cfg.
Use WCS-Install.ps1 -Mode Verify -GameBin with the actual game bin directory.
Report the installed version.dll hash before installation. Known prior HF1:
42d71ee5467f3cfb37e581e4a797f7a41b6cc4d66851663f32098250144dd3f7.
Known ARCH4 (CI 49663126950):
6db3ec5624d28d66ad9a02626b13a7c258ca5e6c9dc9d7df4f20b61e85a6cec4.
Only authorize a verified prior build with -ExpectedInstalledSha256. Never
approve an unknown hash. Keep HF1 separately. Installer replaces only version.dll
and retains a source-specific backup; rollback restores the actual prior DLL.

Merge eight keys from RC3-activation.cfg into cx.cfg, never replace the file.
Host veto and prediction reconciliation stay disabled. Camera replay remains
simulation-only. Geometry observation does not establish complete clearance.
Launch to main menu first; retain startup log and confirm observation and CBMS
readiness before gameplay. Missing prerequisites mean NOT EXERCISED.

Compare ARCH4 and ARCH5 from the same save, view and gear. Hold forward plus
strafe in both directions along a facade, pass the edge, enter a corner,
reverse and retreat from overlap. Record stutter and visible body/equipment
clipping. Test NPCs/chests behind a wall, in front and through an open doorway.
Check ordinary clicks, inventory drag, ground selection, jump and combat;
check walk/run, third person, dialogue, area transitions and frame time.
Stop for crash, persistent trap, severe jitter or loss of control.

Keep separate full cx.log sessions. Run python arch5_slide.py cx.log and
python rc3_qualification.py cx.log. Missing traces are not a pass. See
repository docs/efp-active-action-observation.md for diagnostic interpretation.
Host veto and reconciliation must remain zero; simulated recovery is not
rendered-camera recovery. Record DLL hash, character, area, equipment and
PASS/FAIL/NOT TESTED/NOT EXERCISED. Use WCS-Install.ps1 -Mode Rollback with
actual GameBin; verify restored DLL and separately restore cfg backup.
