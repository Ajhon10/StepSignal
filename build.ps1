param([switch]$Test, [switch]$Devices)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\MSBuild.exe' | Select-Object -First 1
if (!$msbuild) { throw 'Install Visual Studio with MSBuild and the .NET Framework 4.7.1 targeting pack.' }
$project = if ($Test -or $Devices) { 'tests\Checks.csproj' } else { 'StepSignal.csproj' }
& $msbuild $project /nologo /v:minimal /p:Configuration=Release
if ($LASTEXITCODE) { throw 'Build failed.' }
if ($Test -or $Devices) {
    $options = if ($Devices) { '--devices' } else { '--offline' }
    & '.\tests\bin\Checks.exe' $options
    if ($LASTEXITCODE) { throw 'Verification failed.' }
}
