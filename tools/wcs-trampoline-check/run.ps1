$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '../..')
$out = 'build/efp-trampoline'
New-Item -ItemType Directory -Force $out | Out-Null
foreach ($required in @('build/funchook.lib','build/distorm.lib')) {
    if (-not (Test-Path -LiteralPath $required)) { throw "Missing native build dependency: $required" }
}
& ml64.exe /nologo /c "/Fo$out/entry.obj" tools/wcs-trampoline-check/entry.asm
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& cl.exe /nologo /TC /O2 /MT /W4 /Ithird_party/funchook/include "/Fo$out/check.obj" /c tools/wcs-trampoline-check/check.c
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& link.exe /nologo /INCREMENTAL:NO /OPT:NOICF /MACHINE:X64 "/OUT:$out/check.exe" "$out/check.obj" "$out/entry.obj" build/funchook.lib build/distorm.lib psapi.lib
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& "./$out/check.exe"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
