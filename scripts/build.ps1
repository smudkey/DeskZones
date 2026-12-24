param(
    [ValidateSet('portable','lite','checks')]
    [string]$Mode = 'portable'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root 'src'
$project = Join-Path $src 'DeskZones.csproj'
$out = Join-Path $root "artifacts\$Mode"
function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw 'dotnet failed' }
}
Invoke-DotNet restore $project --locked-mode
if ($Mode -eq 'checks') {
    Invoke-DotNet build $project --no-restore -c Release --no-self-contained '-p:PublishSingleFile=false' '-p:DeskZonesChecks=true' -o $out
    return
}
$bundle = if ($Mode -eq 'portable') { 'true' } else { 'false' }
Invoke-DotNet publish $project --no-restore -c Release --self-contained $bundle -o $out
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$recovery = Join-Path $out 'DeskZones-Recover.exe'
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /define:RECOVERY_TOOL "/win32icon:$src\DeskZones.ico" "/out:$recovery" "$src\RecoveryCore.cs" "$src\RecoveryTool.cs"
if ($LASTEXITCODE -ne 0) { throw 'Recovery tool build failed' }
$test = Start-Process -FilePath $recovery -ArgumentList '--self-test' -WindowStyle Hidden -PassThru -Wait
if ($test.ExitCode -ne 0) { throw 'Recovery tool self-test failed' }
Copy-Item -LiteralPath (Join-Path $root 'licenses') -Destination $out -Recurse -Force
Write-Output "DeskZones: $out"
