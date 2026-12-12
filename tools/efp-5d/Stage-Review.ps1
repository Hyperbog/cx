$ErrorActionPreference='Stop'
$source=(git rev-parse HEAD).Trim()
$tree=(git rev-parse 'HEAD^{tree}').Trim()
if($source -ne $env:GITHUB_SHA -or $tree -notmatch '^[0-9a-f]{40}$'){throw 'Source mismatch'}
git diff --exit-code HEAD
if($LASTEXITCODE -ne 0){throw 'Tracked source changed'}
$runtimeSource='c69dd9e205e48f061dd3b3af5b7018b4e7fa7b01'
$runtimeTree='0d35ab27987d1ccbf9ff00dd95e0136078eeb9e8'
if ((git rev-parse "$runtimeSource^{tree}").Trim() -ne $runtimeTree) {throw 'Runtime tree mismatch'}
git merge-base --is-ancestor $runtimeSource HEAD
if($LASTEXITCODE -ne 0){throw 'Runtime baseline not ancestor'}
$allowed=@('.github/workflows/efp-5d-qualification.yml','tools/efp-5d/Stage-Review.ps1','docs/efp-5d-qualification.md')
$changed=@(git diff --name-only $runtimeSource HEAD)
if($LASTEXITCODE -ne 0 -or $changed.Count -ne $allowed.Count -or @($changed | Where-Object {$_ -notin $allowed}).Count -ne 0){throw 'Unexpected runtime or packaging changes'}
$expected=[ordered]@{
    'cx_openal.dll'='3963b06e319180700be0bcc0d027336664bb3a4975876b4a5442f10746fab5b4'
    'phonon.dll'='ca3dbc01dbc24492717011e80f6a51404ca143ae344ca660971d2c983f1e058d'
    'shaderc_shared.dll'='8e13592eac48b94755e4aa4c41552b210b41ca906d0bfe35b0a6d47a97d0b7c6'
    'vma.dll'='504da73d9a8bb5acca40d8b563d8898c536329de07a1638f8cd9dbe1126d661e'
}
foreach($name in $expected.Keys){
    $h=(Get-FileHash -LiteralPath (Join-Path 'cx-windows-x64' $name)).Hash.ToLowerInvariant()
    if($h -ne $expected[$name]){throw "Companion mismatch: $name"}
    Write-Host "COMPANION_MATCH $name $h"
}
$dll='cx-windows-x64/version.dll'
$f=[IO.File]::OpenRead((Resolve-Path -LiteralPath $dll).Path)
try{
    $r=[IO.BinaryReader]::new($f)
    if($r.ReadUInt16() -ne 0x5a4d){throw 'Invalid MZ signature'}
    $f.Position=0x3c;$pe=$r.ReadInt32()
    if($pe -lt 64 -or $pe -gt $f.Length-26){throw 'Invalid PE offset'}
    $f.Position=$pe
    if($r.ReadUInt32() -ne 0x4550 -or $r.ReadUInt16() -ne 0x8664){throw 'Not x64 PE'}
    $f.Position=$pe+24
    if($r.ReadUInt16() -ne 0x20b){throw 'Not PE32+'}
}finally{$f.Dispose()}
$hash=(Get-FileHash -LiteralPath $dll).Hash.ToLowerInvariant()
$m=[ordered]@{
    schema=2;purpose='EFP-5D integrated single-player precision diagnostic review'
    runtime_source=$runtimeSource;runtime_tree=$runtimeTree;precision_observation_only=$true
    source=$source;tree=$tree;workflow_run=$env:GITHUB_RUN_ID;workflow_attempt=$env:GITHUB_RUN_ATTEMPT
    contact_capture=$true;clearance_preview=$true;host_trace=$true;camera_motion_review=$true
    host_clearance_active=$false;render_mesh_enforcement=$false;native_input_intervention=$true
    gameplay_qualified=$false;installed=$false;security_scan='not performed'
    baseline_game_sha256='3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a'
    baseline_version_sha256='d5e7355ca919a549b58c7e587db484a5b9c4d5e092a0ccfc51af43f3abcef138'
    companion_sha256=$expected;version_sha256=$hash;version_bytes=(Get-Item -LiteralPath $dll).Length;machine='PE32+ x64'
}
New-Item -ItemType Directory -Path 'efp-5d-stage' | Out-Null
Copy-Item -LiteralPath $dll -Destination 'efp-5d-stage/version.dll'
Copy-Item -LiteralPath 'cx-windows-x64/LICENSES.txt' -Destination 'efp-5d-stage/LICENSES.txt'
Copy-Item -LiteralPath 'tools/wcs-candidate/WCS-Install.ps1' -Destination 'efp-5d-stage/WCS-Install.ps1'
Copy-Item -LiteralPath 'docs/efp-5d-qualification.md' -Destination 'efp-5d-stage/VALIDATION.md'
$m|ConvertTo-Json -Depth 5|Set-Content -Encoding UTF8 'efp-5d-stage/manifest.json'
if((Get-FileHash 'efp-5d-stage/version.dll').Hash.ToLowerInvariant() -ne $hash){throw 'Staging mismatch'}
Get-ChildItem -LiteralPath 'efp-5d-stage' -File|Sort-Object Name|ForEach-Object{
    "$((Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant())  $($_.Name)"
}|Set-Content -Encoding ascii 'efp-5d-stage/SHA256SUMS.txt'
& ./tools/wcs-candidate/Test-Installer.ps1 -Package 'efp-5d-stage'
$zip='EFP-5D-'+$source.Substring(0,8)+'.zip'
Compress-Archive -Path 'efp-5d-stage/*' -DestinationPath $zip
$zh=(Get-FileHash -LiteralPath $zip).Hash.ToLowerInvariant()
"$zh  $zip"|Set-Content -Encoding ascii 'candidate-archive-sha256.txt'
Write-Host "EFP_5D_DLL_SHA256 $hash"
Write-Host "EFP_5D_ARCHIVE_SHA256 $zh $zip"
Write-Host 'EFP_5D_PACKAGE_STAGED (not installed or gameplay qualified)'
