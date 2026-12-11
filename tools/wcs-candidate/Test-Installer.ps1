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
    Put $bin.FullName 'cx.ini' 'preserve configuration'
    $companions=[ordered]@{}
    foreach($name in @('cx_openal.dll','phonon.dll','shaderc_shared.dll','vma.dll')){
        Put $bin.FullName $name $name
        $companions[$name]=Get-WcsFixtureHash $bin.FullName $name
    }
    $old=Get-WcsFixtureHash $bin.FullName 'version.dll';$new=Get-WcsFixtureHash $pkg.FullName 'version.dll'
    $config=Get-WcsFixtureHash $bin.FullName 'cx.ini'
    $m=[ordered]@{schema=2;source=('a'*40);tree=('b'*40);host_clearance_active=$false;render_mesh_enforcement=$false
        version_sha256=$new;version_bytes=(Get-Item (Join-Path $pkg.FullName 'version.dll')).Length
        baseline_game_sha256=(Get-WcsFixtureHash $bin.FullName 'nwmain.exe');baseline_version_sha256=$old;companion_sha256=$companions}
    $m|ConvertTo-Json -Depth 5|Set-Content (Join-Path $pkg.FullName 'manifest.json')
    function Run($mode){& $script -Mode $mode -GameBin $bin.FullName}
    function Check($hash){if((Get-WcsFixtureHash $bin.FullName 'version.dll') -ne $hash -or (Get-WcsFixtureHash $bin.FullName 'cx.ini') -ne $config){throw 'Unexpected file change'}}
    function Refuses($mode){$refused=$false;try{Run $mode}catch{$refused=$true};if(!$refused){throw "Expected refusal: $mode"}}
    Run Verify;Check $old
    Put $pkg.FullName 'version.dll' 'tampered';Refuses Install;Check $old
    Put $pkg.FullName 'version.dll' 'candidate'
    Put $bin.FullName 'phonon.dll' 'tampered';Refuses Install;Check $old
    Put $bin.FullName 'phonon.dll' 'phonon.dll'
    Run Install;Check $new
    Run Install;Check $new
    Put $bin.FullName 'version.dll' 'unrelated';Refuses Rollback
    Put $bin.FullName 'version.dll' 'candidate'
    Run Rollback;Check $old
    Run Rollback;Check $old
    Run Install;Check $new
    Run Rollback;Check $old
    Write-Host 'WCS_CANDIDATE_INSTALLER_SELFCHECK_PASS'
}finally{if(Test-Path -LiteralPath $root){Remove-Item -LiteralPath $root -Recurse -Force}}
