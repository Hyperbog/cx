#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Verify','Install','Rollback')][string]$Mode,
    [Parameter(Mandatory)][string]$GameBin,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ExpectedInstalledSha256
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
function Hash([string]$Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Missing file: $Path" }
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}
function RequireHash([string]$Path,[string]$Expected) {
    if ($Expected -notmatch '^[0-9a-fA-F]{64}$' -or (Hash $Path) -ne $Expected) {
        throw "SHA-256 mismatch: $Path"
    }
}
function Closed {
    if (Get-Process -Name nwmain,nwserver -ErrorAction SilentlyContinue) {
        throw 'Close NWN and its server before continuing.'
    }
}
# Verify the entire expected RC inventory before trusting its manifest.
# The archive hash must still be verified independently before executing us.
$required=@('version.dll','LICENSES.txt','WCS-Install.ps1','VALIDATION.md','RC3-activation.cfg','rc3_qualification.py','arch5_slide.py','manifest.json')
$seen=@{}
foreach($line in Get-Content -LiteralPath (Join-Path $PSScriptRoot 'SHA256SUMS.txt')){
    if($line -notmatch '^([0-9a-fA-F]{64})  ([A-Za-z0-9_.-]+)$'){throw 'Invalid checksum entry'}
    $expectedHash=$Matches[1];$name=$Matches[2]
    if($name -cnotin $required -or $seen.ContainsKey($name)){throw "Unexpected or duplicate checksum entry: $name"}
    RequireHash (Join-Path $PSScriptRoot $name) $expectedHash
    $seen[$name]=$true
}
if($seen.Count -ne $required.Count){throw 'Incomplete package inventory'}
$inventory=@(Get-ChildItem -LiteralPath $PSScriptRoot -Force)
$expectedInventory=@($required)+@('SHA256SUMS.txt')
if($inventory.Count -ne $expectedInventory.Count -or @($inventory|Where-Object {$_.PSIsContainer -or $_.Name -cnotin $expectedInventory}).Count -ne 0){
    throw 'Unexpected extracted package inventory'
}
$m=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest.json') -Raw | ConvertFrom-Json
if ($m.schema -ne 5 -or $m.release -ne '1.0-rc3-arch5' -or $m.hotfix -ne 'ARCH5' -or $m.integrated_phases -ne 5 -or $m.host_veto_authorized -ne $false -or $m.prediction_reconciliation_authorized -ne $false -or $m.live_camera_enforcement -ne $false -or $m.camera_replay_observation -ne $true -or $m.ground_input_continuity -ne $true -or $m.source -notmatch '^[0-9a-f]{40}$' -or $m.tree -notmatch '^[0-9a-f]{40}$' -or
    $m.host_clearance_active -ne $false -or $m.render_mesh_enforcement -ne $false -or
    $m.gameplay_qualified -ne $false -or $m.profile_applied_by_installer -ne $false -or
    $m.full_collision_authority -ne $false -or $m.arbitrary_angle_continuous_slide -ne $false -or
    $m.complete_overlap_recovery -ne $false -or $m.foreign_thread_enforcement -ne $false) {throw 'Unexpected manifest'}
$payload=Join-Path $PSScriptRoot 'version.dll'
RequireHash $payload $m.version_sha256
if ((Get-Item -LiteralPath $payload).Length -ne $m.version_bytes) {throw 'Payload length mismatch'}
$bin=(Resolve-Path -LiteralPath $GameBin).Path
RequireHash (Join-Path $bin 'nwmain.exe') $m.baseline_game_sha256
foreach ($name in @('cx_openal.dll','phonon.dll','shaderc_shared.dll','vma.dll')) {
    RequireHash (Join-Path $bin $name) $m.companion_sha256.$name
}
$target=Join-Path $bin 'version.dll'
$installed=Hash $target
$backupDir=Join-Path $bin ('WCS-backup-'+$m.source.Substring(0,8))
$original=Join-Path $backupDir 'version.dll'
$record=Join-Path $backupDir 'backup.json'
function ReadBackup {
    $b=Get-Content -LiteralPath $record -Raw | ConvertFrom-Json
    if($b.schema -ne 1 -or $b.source -ne $m.source -or $b.candidate -ne $m.version_sha256 -or
       $b.game -ne $m.baseline_game_sha256){throw 'Backup identity mismatch'}
    RequireHash $original $b.original
    $b
}
function Swap([string]$From,[string]$Expected,[string]$Current) {
    $tmp=Join-Path $bin ('.wcs-stage-'+[guid]::NewGuid().ToString('N')+'.dll')
    try {
        Copy-Item -LiteralPath $From -Destination $tmp
        RequireHash $tmp $Expected
        Closed
        RequireHash $target $Current
        [System.IO.File]::Replace($tmp,$target,[System.Management.Automation.Language.NullString]::Value)
        RequireHash $target $Expected
    } finally {
        if(Test-Path -LiteralPath $tmp){Remove-Item -LiteralPath $tmp}
    }
}
if($Mode -eq 'Verify'){
    Write-Host "VERIFIED payload=$($m.version_sha256) game=$($m.baseline_game_sha256) installed=$installed"
    Write-Host "Source=$($m.source) Tree=$($m.tree) Release=$($m.release)"
    Write-Host 'Settings are not modified. Follow VALIDATION.md to opt in to ARCH5 diagnostics.'
    return
}
Closed
if($Mode -eq 'Install'){
    if($installed -eq $m.version_sha256){
        $null=ReadBackup;Write-Host 'Already installed; original backup verified.';return
    }
    $expected=$m.baseline_version_sha256
    if($ExpectedInstalledSha256){$expected=$ExpectedInstalledSha256.ToLowerInvariant()}
    if($installed -ne $expected){throw "Installed version not authorized: $installed. Report the current build identity before authorizing an alternate hash."}
    if(Test-Path -LiteralPath $backupDir){
        $b=ReadBackup
        if($b.original -ne $installed){throw 'Existing backup differs; refusing to replace it'}
    }else{
        New-Item -ItemType Directory -Path $backupDir | Out-Null
        Copy-Item -LiteralPath $target -Destination $original
        RequireHash $original $installed
        [ordered]@{schema=1;source=$m.source;candidate=$m.version_sha256;game=$m.baseline_game_sha256;original=$installed} |
            ConvertTo-Json | Set-Content -LiteralPath $record -Encoding UTF8
        $null=ReadBackup
    }
    Swap $payload $m.version_sha256 $installed
    Write-Host "INSTALLED $($m.version_sha256); rollback backup: $backupDir"
}else{
    $b=ReadBackup
    if($installed -eq $b.original){Write-Host 'Already rolled back; backup verified.';return}
    if($installed -ne $m.version_sha256){throw 'Current DLL is neither candidate nor backed-up original; refusing rollback'}
    Swap $original $b.original $installed
    Write-Host "ROLLED BACK $($b.original)"
}
