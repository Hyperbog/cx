param([Parameter(Mandatory)][string]$Package)
$ErrorActionPreference='Stop'
$root=Join-Path ([IO.Path]::GetTempPath()) ('wcs-installer-'+[guid]::NewGuid().ToString('N'))
try {
    $pkg=New-Item -ItemType Directory -Path (Join-Path $root 'pkg') -Force
    $bin=New-Item -ItemType Directory -Path (Join-Path $root 'bin')
    $script=Join-Path $pkg.FullName 'WCS-Install.ps1'
    Copy-Item -LiteralPath (Join-Path $Package 'WCS-Install.ps1') -Destination $script
    function Put($dir,$name,$value){Set-Content -LiteralPath (Join-Path $dir $name) -Value $value -NoNewline}
    function Get-WcsFixtureHash($dir,$name){(Get-FileHash -LiteralPath (Join-Path $dir $name)).Hash.ToLowerInvariant()}
    Put $pkg.FullName 'version.dll' 'candidate'
    Put $bin.FullName 'version.dll' 'original'
    Put $bin.FullName 'nwmain.exe' 'game'
    Put $bin.FullName 'cx.ini' 'preserve legacy configuration'
    Put $bin.FullName 'cx.cfg' 'preserve current configuration'
    foreach($name in @('LICENSES.txt','VALIDATION.md','RC3-activation.cfg','rc3_qualification.py','arch5_slide.py')){Put $pkg.FullName $name "fixture $name"}
    $companions=[ordered]@{}
    foreach($name in @('cx_openal.dll','phonon.dll','shaderc_shared.dll','vma.dll')){
        Put $bin.FullName $name $name
        $companions[$name]=Get-WcsFixtureHash $bin.FullName $name
    }
    $old=Get-WcsFixtureHash $bin.FullName 'version.dll';$new=Get-WcsFixtureHash $pkg.FullName 'version.dll'
    $legacyConfig=Get-WcsFixtureHash $bin.FullName 'cx.ini'
    $config=Get-WcsFixtureHash $bin.FullName 'cx.cfg'
    $m=[ordered]@{schema=5;release='1.0-rc3-arch5';hotfix='ARCH5';integrated_phases=5;host_veto_authorized=$false;prediction_reconciliation_authorized=$false;live_camera_enforcement=$false;camera_replay_observation=$true;ground_input_continuity=$true;full_collision_authority=$false;arbitrary_angle_continuous_slide=$false;complete_overlap_recovery=$false;foreign_thread_enforcement=$false;gameplay_qualified=$false;profile_applied_by_installer=$false;source=('a'*40);tree=('b'*40);host_clearance_active=$false;render_mesh_enforcement=$false
        version_sha256=$new;version_bytes=(Get-Item (Join-Path $pkg.FullName 'version.dll')).Length
        baseline_game_sha256=(Get-WcsFixtureHash $bin.FullName 'nwmain.exe');baseline_version_sha256=$old;companion_sha256=$companions}
    $m|ConvertTo-Json -Depth 5|Set-Content (Join-Path $pkg.FullName 'manifest.json')
    $required=@('version.dll','LICENSES.txt','WCS-Install.ps1','VALIDATION.md','RC3-activation.cfg','rc3_qualification.py','arch5_slide.py','manifest.json')
    $required|ForEach-Object{"$(Get-WcsFixtureHash $pkg.FullName $_)  $_"}|Set-Content -Encoding ascii (Join-Path $pkg.FullName 'SHA256SUMS.txt')
    function Run($mode){& $script -Mode $mode -GameBin $bin.FullName}
    function Check($hash){if((Get-WcsFixtureHash $bin.FullName 'version.dll') -ne $hash -or (Get-WcsFixtureHash $bin.FullName 'cx.ini') -ne $legacyConfig -or (Get-WcsFixtureHash $bin.FullName 'cx.cfg') -ne $config){throw 'Unexpected file change'}}
    function Refuses($mode){$refused=$false;try{Run $mode}catch{$refused=$true};if(!$refused){throw "Expected refusal: $mode"}}
    Run Verify;Check $old
    Put $pkg.FullName 'unexpected.dll' 'extra';Refuses Verify;Check $old
    Remove-Item -LiteralPath (Join-Path $pkg.FullName 'unexpected.dll')
    Put $pkg.FullName 'RC3-activation.cfg' 'tampered';Refuses Verify;Check $old
    Put $pkg.FullName 'RC3-activation.cfg' 'fixture RC3-activation.cfg'
    $sumPath=Join-Path $pkg.FullName 'SHA256SUMS.txt'
    $sums=Get-Content -LiteralPath $sumPath -Raw
    Add-Content -LiteralPath $sumPath -Value ("{0}  ../version.dll" -f ('0'*64));Refuses Verify;Check $old
    Set-Content -LiteralPath $sumPath -Value $sums -NoNewline
    Put $pkg.FullName 'arch5_slide.py' 'tampered';Refuses Verify;Check $old
    Put $pkg.FullName 'arch5_slide.py' 'fixture arch5_slide.py'
    Put $pkg.FullName 'version.dll' 'tampered';Refuses Install;Check $old
    Put $pkg.FullName 'version.dll' 'candidate'
    Put $bin.FullName 'phonon.dll' 'tampered';Refuses Install;Check $old
    Put $bin.FullName 'phonon.dll' 'phonon.dll'
    Put $bin.FullName 'version.dll' 'unauthorized prior build';Refuses Install
    Put $bin.FullName 'version.dll' 'original';Check $old
    Run Install;Check $new
    Run Install;Check $new
    Put $bin.FullName 'version.dll' 'unrelated';Refuses Rollback
    Put $bin.FullName 'version.dll' 'candidate'
    Run Rollback;Check $old
    Run Rollback;Check $old
    Run Install;Check $new
    Run Rollback;Check $old
    # A prior installed build can be replaced only with its explicitly
    # verified hash, with a separate fresh backup identity.
    Remove-Item -LiteralPath (Join-Path $bin.FullName 'WCS-backup-aaaaaaaa') -Recurse -Force
    Put $bin.FullName 'version.dll' 'authorized prior build'
    $prior=Get-WcsFixtureHash $bin.FullName 'version.dll'
    & $script -Mode Install -GameBin $bin.FullName -ExpectedInstalledSha256 $prior
    Check $new
    Run Rollback;Check $prior
    Write-Host 'WCS_CANDIDATE_INSTALLER_SELFCHECK_PASS (RC3 full inventory, tamper refusal, configuration preservation and rollback)'
}finally{if(Test-Path -LiteralPath $root){Remove-Item -LiteralPath $root -Recurse -Force}}
