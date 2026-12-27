# Runs the recovery, limit and leak checks again and again, to find a check that passes only most of the time.
# The thresholds are the ordinary ones. Every round keeps its own log in out\repeat; one failed round fails the run.
# Like check.ps1 it loads the processor and changes the power plan for some seconds, and puts everything back.
param([ValidateRange(1, 200)][int]$Times = 10)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
& .\build.ps1 -Only x64
dotnet build tests\Checks.csproj -c Release -nologo -v q -o out\checks
if ($LASTEXITCODE) { throw 'The test program does not build' }
$env:PERFLIMITER_DATA = Join-Path $PSScriptRoot 'out\data'
Remove-Item out\repeat -Recurse -Force -ErrorAction SilentlyContinue
New-Item out\repeat -ItemType Directory -Force | Out-Null
$failed = @()
foreach ($round in 1..$Times) {
  Remove-Item $env:PERFLIMITER_DATA -Recurse -Force -ErrorAction SilentlyContinue
  Write-Host "round $round of $Times"
  & .\out\checks\Checks.exe power limits leaks | Tee-Object -FilePath "out\repeat\round-$round.txt"
  if ($LASTEXITCODE) { $failed += $round }
}
if ($failed.Count) { throw "$($failed.Count) of $Times rounds failed: $($failed -join ', ')" }
Write-Host "All $Times rounds passed"
