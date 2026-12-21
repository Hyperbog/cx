# Run from the checkout that produced cx-windows-x64. Fail before staging.
$ErrorActionPreference = 'Stop'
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
[pscustomobject]@{ Dll=$dll; Hash=$hash; Companions=$expected }
