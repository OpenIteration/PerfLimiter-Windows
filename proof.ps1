param([string]$Arch)
$ErrorActionPreference = 'Stop'
dotnet build PerfLimiter.csproj -c Release -nologo -v q -p:BuildArch=$Arch -o out\p; if ($LASTEXITCODE) { throw 'build' }
$exe = (Resolve-Path out\p\PerfLimiter.exe).Path; $env:PERFLIMITER_DATA = "$PWD\out\data"
function Plan { (powercfg.exe /qh SCHEME_CURRENT SUB_PROCESSOR) -join "`n" }
New-Item $env:PERFLIMITER_DATA -ItemType Directory -Force | Out-Null
"profile=saver`nprofile.keep=1`ntold.tray=1`nupdates=0" | Set-Content -Encoding ASCII "$env:PERFLIMITER_DATA\settings.txt"
$before = Plan; $w = Start-Process $exe '--tray' -PassThru; Start-Sleep 12; $w.Kill(); $w.WaitForExit(); Start-Sleep 6
"plan back after the crash: $((Plan) -eq $before)"
foreach ($hold in 0, 1000, 1500, 2000) {
  $mark = New-Object Threading.EventWaitHandle($false, 'AutoReset', 'Local\PerfLimiter.Wake.v1'); $a = Start-Process $exe '--tray' -PassThru
  Start-Sleep -Milliseconds $hold; $mark.Dispose(); Start-Sleep 10
  "mark held $hold ms: profile used $((Plan) -ne $before), the copy ended $($a.HasExited) $(if ($a.HasExited) { $a.ExitCode })"
  $q = Start-Process $exe '--quit' -PassThru; $null = $q.WaitForExit(20000); Start-Sleep 2
}
