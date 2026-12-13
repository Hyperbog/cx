$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '../..')
$out = 'build/efp-trampoline'
foreach ($required in @('build/funchook.lib','build/distorm.lib',"$out/entry.obj")) {
    if (-not (Test-Path -LiteralPath $required)) { throw "Missing native test dependency: $required" }
}
& cl.exe /nologo /TC /O2 /MT /W4 "/Fo$out/aot-body.obj" /c tools/wcs-trampoline-check/aot-body.c
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& lib.exe /nologo "/OUT:$out/controlled.lib" "$out/aot-body.obj" "$out/entry.obj"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& dotnet publish tools/wcs-trampoline-check/aot/wcs-aot-trampoline.csproj -c Release -r win-x64 -o "$out/aot"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& "./$out/aot/wcs-aot-trampoline.exe"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
