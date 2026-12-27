param([string]$Arch)
$ErrorActionPreference = 'Stop'
dotnet build PerfLimiter.csproj -c Release -nologo -v q -p:BuildArch=$Arch -o out\p; if ($LASTEXITCODE) { throw 'build' }
$exe = (Resolve-Path out\p\PerfLimiter.exe).Path; $env:PERFLIMITER_DATA = "$PWD\out\data"
function Plan { (powercfg.exe /qh SCHEME_CURRENT SUB_PROCESSOR) -join "`n" }
function Until($what, $s) { $c = [Diagnostics.Stopwatch]::StartNew(); while ($c.Elapsed.TotalSeconds -lt $s) { if (& $what) { return $c.Elapsed.TotalSeconds }; Start-Sleep -Milliseconds 50 }; return -1 }
function Show { Get-CimInstance Win32_Process -Filter "Name='PerfLimiter.exe'" | ForEach-Object { "      there: $($_.ProcessId) $($_.CommandLine)" }; Get-ChildItem $env:PERFLIMITER_DATA | ForEach-Object { "      $($_.Name): $((Get-Content $_.FullName -Raw) -replace '\s+', ' ')" } }
$before = Plan; $bad = 0; $load = @()
foreach ($wait in $false, $true) {
  foreach ($n in 1..25) {
    if ($n -eq 13) { $load = 1..([Environment]::ProcessorCount * 2) | ForEach-Object { Start-Process powershell.exe '-NoProfile -Command while (1) {}' -PassThru -WindowStyle Hidden } }
    Remove-Item $env:PERFLIMITER_DATA -Recurse -Force -ErrorAction SilentlyContinue; New-Item $env:PERFLIMITER_DATA -ItemType Directory -Force | Out-Null
    "profile=saver`nprofile.keep=1`ntold.tray=1`nupdates=0" | Set-Content -Encoding ASCII "$env:PERFLIMITER_DATA\settings.txt"
    $a = Start-Process $exe '--tray' -PassThru; $t1 = Until { (Plan) -ne $before } 60
    $a.Kill(); if ($wait) { $a.WaitForExit() }
    $t2 = Until { (Plan) -eq $before } 30; $dead = $a.HasExited
    $b = Start-Process $exe '--tray' -PassThru; $t3 = Until { (Plan) -ne $before } 30; $gone = $b.HasExited
    '{0} wait {1} load {2}: first {3:0.0} s, back {4:0.0} s, old one gone {5}, again {6:0.0} s, new one ended {7}' -f $n, $wait, ($load.Count -gt 0), $t1, $t2, $dead, $t3, $gone
    if ($t3 -lt 0) { $bad++; '   NOT APPLIED'; if ($gone) { "      exit code $($b.ExitCode)" }; Show }
    $q = Start-Process $exe '--quit' -PassThru; $null = $q.WaitForExit(30000); if (!$b.HasExited) { $null = $b.WaitForExit(8000) }
    if ((Plan) -ne $before) { '   PLAN NOT BACK'; Show }
  }
  $load | ForEach-Object { $_.Kill() }; $load = @()
}
"RESULT ${Arch}: $bad of 50 not applied"
