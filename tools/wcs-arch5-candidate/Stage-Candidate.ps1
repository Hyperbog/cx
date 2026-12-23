$ErrorActionPreference='Stop'
$source=(git rev-parse HEAD).Trim()
$tree=(git rev-parse 'HEAD^{tree}').Trim()
if($source -ne $env:GITHUB_SHA -or $tree -notmatch '^[0-9a-f]{40}$'){throw 'Source mismatch'}
git diff --exit-code HEAD
if($LASTEXITCODE -ne 0){throw 'Tracked source changed'}
# Allow only enumerated packaging, validation workflow and documentation files.
# Runtime and build inputs must still match the qualified ARCH5 source.
$runtimeSource='ee70dba3be3df493181086bf2f2c40a46ea8ccf0'
$runtimeTree=(git rev-parse "$runtimeSource^{tree}").Trim()
if($runtimeTree -ne '2fa6aae137383a9b0c57eb62a17294b8625a27ac'){throw 'Qualified runtime tree mismatch'}
$changed=@(git diff --no-renames --name-status $runtimeSource HEAD)
if($LASTEXITCODE -ne 0){throw 'Unable to compare qualified source'}
$allowed=@(
    '.github/workflows/wcs-arch5-candidate.yml',
    'tools/wcs-arch5-candidate/Stage-Candidate.ps1',
    'tools/wcs-arch5-candidate/WCS-Install.ps1',
    'tools/wcs-arch5-candidate/Test-Installer.ps1',
    'tools/wcs-arch5-candidate/RC3-activation.cfg',
    'docs/release-arch5-validation.md',
    'README.md',
    '.github/workflows/wcs-contact-compile.yml',
    'docs/first-person/architecture.md',
    'docs/first-person/history.md',
    'docs/first-person/claude-handoff.md',
    'docs/first-person/issues.md',
    'docs/first-person/testing.md',
    '.github/actions/wcs-windows/action.yml',
    '.github/workflows/wcs-diagnostics.yml',
    'tools/wcs-packaging/Test-Payload.ps1'
)
# These exact paths may only disappear from the qualified runtime tree.
$retired=@(
    '.github/workflows/wcs-accelerated-candidate.yml',
    '.github/workflows/wcs-arch4-candidate.yml',
    '.github/workflows/wcs-camera-motion-package.yml',
    '.github/workflows/wcs-contact-package.yml',
    '.github/workflows/wcs-rc3-candidate.yml',
    'tools/wcs-arch4-candidate/RC3-activation.cfg',
    'tools/wcs-arch4-candidate/Stage-Candidate.ps1',
    'tools/wcs-arch4-candidate/Test-Installer.ps1',
    'tools/wcs-arch4-candidate/WCS-Install.ps1',
    'tools/wcs-candidate/Stage-Candidate.ps1',
    'tools/wcs-rc3-candidate/RC3-activation.cfg',
    'tools/wcs-rc3-candidate/Stage-Candidate.ps1',
    'tools/wcs-rc3-candidate/Test-Installer.ps1',
    'tools/wcs-rc3-candidate/WCS-Install.ps1'
)
foreach ($row in $changed) {
    $status, $path = $row -split "`t", 2
    if ($status -ceq 'D' -and $path -cin $retired) { continue }
    if ($status -cnotin @('A','M') -or $path -cnotin $allowed) {
        throw "Unexpected runtime/source change: $row"
    }
}
$payload = & ./tools/wcs-packaging/Test-Payload.ps1
$dll = $payload.Dll
$hash = $payload.Hash
$expected = $payload.Companions
$m=[ordered]@{
    schema=5;release='1.0-rc3-arch5';purpose='Experimental integrated single-player gameplay qualification candidate'
    qualified_runtime_source=$runtimeSource;qualified_runtime_tree=$runtimeTree;qualified_runtime_ci=49698619755;qualified_runtime_gameplay_build_ci=49698619674
    hotfix='ARCH5';integrated_phases=5;host_veto_authorized=$false;prediction_reconciliation_authorized=$false;live_camera_enforcement=$false;camera_replay_observation=$true;ground_input_continuity=$true;hf1_prior_version_sha256='42d71ee5467f3cfb37e581e4a797f7a41b6cc4d66851663f32098250144dd3f7';startup_knob_regression_passed=$true;game_startup_qualified=$false
    supersedes_source='18270b8b0ea44d980dc56e55dae56b2e4cb485a7'
    source=$source;tree=$tree;workflow_run=$env:GITHUB_RUN_ID;workflow_attempt=$env:GITHUB_RUN_ATTEMPT
    contact_capture=$true;clearance_preview=$true;host_trace=$true;camera_motion_review=$true
    host_clearance_active=$false;render_mesh_enforcement=$false;native_input_intervention=$true
    gameplay_qualified=$false;installed=$false;security_scan='not performed'
    profile_applied_by_installer=$false;activation_profile='RC3-activation.cfg'
    experimental_hoststop_default=$false;experimental_wallstop_default=$false;cbms_default=$false
    sampled_wall_veto_available=$true;full_collision_authority=$false
    experimental_hostwall_default=$false;experimental_hostreconcile_default=$false
    restricted_host_contact_candidate=$false;restricted_prediction_reconciliation_candidate=$false
    directional_overlap_candidate=$true;digital_tangent_candidate=$true
    arbitrary_angle_continuous_slide=$false;complete_overlap_recovery=$false;foreign_thread_enforcement=$false
    cbms_native_rate_candidate=$true;shared_jump_anchor_candidate=$true
    baseline_game_sha256='3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a'
    baseline_version_sha256='d5e7355ca919a549b58c7e587db484a5b9c4d5e092a0ccfc51af43f3abcef138'
    companion_sha256=$expected;version_sha256=$hash;version_bytes=(Get-Item -LiteralPath $dll).Length;machine='PE32+ x64'
}
New-Item -ItemType Directory -Path 'wcs-arch5-stage' | Out-Null
Copy-Item -LiteralPath $dll -Destination 'wcs-arch5-stage/version.dll'
Copy-Item -LiteralPath 'cx-windows-x64/LICENSES.txt' -Destination 'wcs-arch5-stage/LICENSES.txt'
Copy-Item -LiteralPath 'tools/wcs-arch5-candidate/WCS-Install.ps1' -Destination 'wcs-arch5-stage/WCS-Install.ps1'
Copy-Item -LiteralPath 'docs/release-arch5-validation.md' -Destination 'wcs-arch5-stage/VALIDATION.md'
Copy-Item -LiteralPath 'tools/wcs-arch5-candidate/RC3-activation.cfg' -Destination 'wcs-arch5-stage/RC3-activation.cfg'
Copy-Item -LiteralPath 'tools/live/rc3_qualification.py' -Destination 'wcs-arch5-stage/rc3_qualification.py'
Copy-Item -LiteralPath 'tools/live/arch5_slide.py' -Destination 'wcs-arch5-stage/arch5_slide.py'
$m|ConvertTo-Json -Depth 5|Set-Content -Encoding UTF8 'wcs-arch5-stage/manifest.json'
if((Get-FileHash 'wcs-arch5-stage/version.dll').Hash.ToLowerInvariant() -ne $hash){throw 'Staging mismatch'}
Get-ChildItem -LiteralPath 'wcs-arch5-stage' -File|Sort-Object Name|ForEach-Object{
    "$((Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant())  $($_.Name)"
}|Set-Content -Encoding ascii 'wcs-arch5-stage/SHA256SUMS.txt'
& ./tools/wcs-arch5-candidate/Test-Installer.ps1 -Package 'wcs-arch5-stage'
$zip='NWN-EE-First-Person-v1.0-RC3-ARCH5-'+$source.Substring(0,8)+'.zip'
Compress-Archive -Path 'wcs-arch5-stage/*' -DestinationPath $zip
# Verify the extracted archive, including the checksum list itself,
# against the exact staged files. A ZIP merely existing is not enough.
$roundtrip=Join-Path ([IO.Path]::GetTempPath()) ('wcs-rc3-'+[guid]::NewGuid().ToString('N'))
try {
    Expand-Archive -LiteralPath $zip -DestinationPath $roundtrip
    $files=@(Get-ChildItem -LiteralPath 'wcs-arch5-stage' -File)
    $extracted=@(Get-ChildItem -LiteralPath $roundtrip -Force)
    if($extracted.Count -ne $files.Count -or @($extracted|Where-Object {$_.PSIsContainer}).Count -ne 0){throw 'Unexpected archive inventory'}
    foreach($file in $files){
        if((Get-FileHash -LiteralPath (Join-Path $roundtrip $file.Name)).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash){throw "Archive mismatch: $($file.Name)"}
    }
    Write-Host 'WCS_ARCH5_ARCHIVE_ROUNDTRIP_PASS'
}finally{if(Test-Path -LiteralPath $roundtrip){Remove-Item -LiteralPath $roundtrip -Recurse -Force}}
$zh=(Get-FileHash -LiteralPath $zip).Hash.ToLowerInvariant()
"$zh  $zip"|Set-Content -Encoding ascii 'candidate-archive-sha256.txt'
Write-Host "WCS_CANDIDATE_DLL_SHA256 $hash"
Write-Host "WCS_CANDIDATE_ARCHIVE_SHA256 $zh $zip"
Write-Host 'WCS_CANDIDATE_PACKAGE_STAGED (not installed or gameplay qualified)'
