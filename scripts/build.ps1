#Requires -Version 7
<#
.SYNOPSIS
Compiles the trainer, runs every test and produces the single file to send.
#>
param([string]$Game = 'BeatdownCitySurvivors')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..").Path
function Step($text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Check($what) { if ($LASTEXITCODE) { throw "$what failed ($LASTEXITCODE)" } }

$dotnet = @("$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe", 'dotnet') | Where-Object { Get-Command $_ -ErrorAction Ignore } | Select-Object -First 1
$cmake = (Get-Command cmake -ErrorAction Ignore)?.Source
if (-not $cmake) {
    $vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -products * -latest -property installationPath
    $cmake = "$vs\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe"
}

Step 'Native core'
if (-not (Test-Path "$root\builds\cmake\CMakeCache.txt")) { & $cmake -S $root -B "$root\builds\cmake" -G 'Visual Studio 17 2022' -A x64; Check 'CMake' }
& $cmake --build "$root\builds\cmake" --config Release --parallel -- /v:quiet /nologo; Check 'Native build'
$null = New-Item -ItemType Directory -Force "$root\builds\native"
Copy-Item "$root\builds\cmake\Release\Trainer.Native.dll" "$root\builds\native\Trainer.Native.dll"

Step 'Trainer and tests'
& $dotnet build "$root\src\Games\$Game\$Game.csproj" -c Release --no-incremental -v quiet --nologo; Check 'Trainer build'
$projects = 'Unit', 'Integration', 'VisualRegression'
foreach ($name in $projects) { & $dotnet build "$root\tests\$name" -c Release -v quiet --nologo; Check "Build of the $name tests" }

Step 'Running the tests'
# Independent groups, so they run at the same time.
$runs = @([pscustomobject]@{ Name = 'Native'; File = "$root\builds\cmake\Release\native_tests.exe"; Arguments = @('--gtest_brief=1') }) +
    ($projects | ForEach-Object { [pscustomobject]@{ Name = $_; File = $dotnet; Arguments = @('test', "$root\tests\$_", '-c', 'Release', '--no-build', '--nologo') } })
$results = $runs | ForEach-Object -Parallel {
    $text = & $_.File @($_.Arguments) 2>&1 | Out-String
    [pscustomobject]@{ Name = $_.Name; Failed = $LASTEXITCODE -ne 0; Text = $text }
}
foreach ($result in $results) {
    Write-Host "-- $($result.Name): $($result.Failed ? 'FAILED' : 'ok')"
    if ($result.Failed) { Write-Host $result.Text } else { $result.Text -split "`r?`n" | Where-Object { $_ -match 'PASSED|Total:|\[SKIP\]|Ignorad|Skipped' } | ForEach-Object { Write-Host "   $($_.Trim())" } }
}
if ($results | Where-Object Failed) { throw 'Some tests failed' }

Step 'Single file'
& "$PSScriptRoot\release.ps1" -Built "$root\src\Games\$Game\bin\Release\net48\Trainer.exe" -Game $Game
