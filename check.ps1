# Builds the app and its test program, runs all checks, and with -Package makes the ZIPs, the installer and their checksums.
# The checks load the processor for about a minute and change the power plan for some seconds. They put these back.
# -Package also installs and uninstalls PerfLimiter: one that is installed on this PC is removed for good, with its settings.
#   -Arch arm64 or x86   the same checks with the build for that processor, on a PC that can run it. Not together with -Package
#   -DisposableMachine   -Package goes on even if PerfLimiter or its settings are on this PC. They are gone afterwards
#   -NoChecks            leaves out the long test program, not the checks of the shipped file and the installer
param([switch]$Package, [ValidateSet('x64', 'arm64', 'x86')][string]$Arch = 'x64', [switch]$NoChecks, [switch]$DisposableMachine)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if ($Package -and $Arch -ne 'x64') { throw '-Package always makes the files for every processor. Leave out -Arch.' }
$entry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{8C0F0B5B-6B1C-4E0B-9C1E-3B7E2F1D5A64}_is1'
if ($Package -and !$DisposableMachine -and ((Test-Path $entry) -or (Test-Path "$env:LOCALAPPDATA\Programs\PerfLimiter") -or (Test-Path "$env:LOCALAPPDATA\PerfLimiter"))) {
  throw '-Package removes the PerfLimiter on this PC with its settings (%LOCALAPPDATA%\PerfLimiter). Uninstall it first, or add -DisposableMachine.'
}
if ($NoChecks) { & .\build.ps1 -Only $Arch } else { & .\build.ps1 -Only $Arch -Checks }
if ($Package) { & .\build.ps1 -Only arm64, x86 }
$env:PERFLIMITER_DATA = Join-Path $PSScriptRoot 'out\data'
Remove-Item $env:PERFLIMITER_DATA -Recurse -Force -ErrorAction SilentlyContinue
$bad = 0
if ($NoChecks) { Write-Host '  SKIPPED: the test program, because of -NoChecks' }
else { & ".\out\checks\$Arch\Checks.exe"; if ($LASTEXITCODE) { $bad++ } }

# ---- the file people download
function Is($ok, $name, $got) { if ($ok) { Write-Host "  ok    $name  $got" } else { Write-Host "  FAIL  $name  $got"; $script:bad++ } }
# /qh and not /query: Windows hides some of the settings that PerfLimiter changes, such as processor boost
function Plan { (powercfg /qh SCHEME_CURRENT SUB_PROCESSOR) -join "`n" }
function Wait-For($what, $seconds = 10) { for ($i = 0; $i -lt $seconds * 5; $i++) { if (& $what) { return $true }; Start-Sleep -Milliseconds 200 }; return $false }
$exe = Join-Path $PSScriptRoot "out\$Arch\PerfLimiter.exe"
Write-Host "the shipped file ($Arch)"
Remove-Item $env:PERFLIMITER_DATA -Recurse -Force -ErrorAction SilentlyContinue
$before = Plan
# The very first start on a PC where Windows translates the program for another processor took 9 to 31 seconds on GitHub's machines, later ones 1 to 2. The time is printed.
$translated = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Environment').PROCESSOR_ARCHITECTURE -eq 'ARM64' -and $Arch -ne 'arm64'
$clock = [Diagnostics.Stopwatch]::StartNew(); $app = Start-Process $exe -PassThru
Is (Wait-For { $app.Refresh(); $app.MainWindowTitle -eq 'PerfLimiter' } $(if ($translated) { 120 } else { 30 })) 'opens its window' ('after {0:0.0} s' -f $clock.Elapsed.TotalSeconds)
$again = Start-Process $exe -PassThru
Is ($again.WaitForExit(8000) -and $again.ExitCode -eq 0) 'a second start hands over to the first'
Is ((Plan) -eq $before) 'starting changes nothing in Windows'
$q = Start-Process $exe '--quit' -PassThru; $null = $q.WaitForExit(15000)
Is ($q.ExitCode -eq 0 -and $app.WaitForExit(5000) -and $app.ExitCode -eq 0) '--quit ends it in order' "$($q.ExitCode)/$($app.ExitCode)"

# In the tray: memory and processor time
$app = Start-Process $exe '--tray' -PassThru
Start-Sleep 10; $app.Refresh(); $a = $app.TotalProcessorTime.TotalMilliseconds; Start-Sleep 20; $app.Refresh()
$share = ($app.TotalProcessorTime.TotalMilliseconds - $a) / 20000 / [Environment]::ProcessorCount * 100
Is ($share -lt 1.5) 'in the tray it needs little processor time' ('{0:0.00}% of the PC, {1:0} MB private memory, {2} handles' -f $share, ($app.PrivateMemorySize64 / 1MB), $app.HandleCount)
$q = Start-Process $exe '--quit' -PassThru; $null = $q.WaitForExit(15000); $null = $app.WaitForExit(5000)

# With a saved profile: a crash, and the end of the Windows session
function Save-Profile { New-Item $env:PERFLIMITER_DATA -ItemType Directory -Force | Out-Null; "profile=saver`nprofile.keep=1`ntold.tray=1" | Set-Content -Encoding ASCII (Join-Path $env:PERFLIMITER_DATA 'settings.txt') }
Save-Profile
$app = Start-Process $exe '--tray' -PassThru
Is (Wait-For { (Plan) -ne $before }) 'uses the saved profile at the start'
$app.Kill(); Is (Wait-For { (Plan) -eq $before }) 'killed: Windows settings are back'
$app = Start-Process $exe -PassThru
$null = Wait-For { (Plan) -ne $before }; $null = Wait-For { $app.Refresh(); $app.MainWindowHandle -ne 0 }
Add-Type @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class W {
  delegate bool Each(IntPtr h, IntPtr p);
  [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr p);
  [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int id);
  [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint t, out IntPtr r);
  // What Windows does at a sign-out: it asks every window of the program, also the hidden ones, and then tells them.
  public static string SignOut(int pid) {
    var all = new List<IntPtr>(); EnumWindows((h, p) => { int id; GetWindowThreadProcessId(h, out id); if (id == pid) all.Add(h); return true; }, IntPtr.Zero); IntPtr r;
    foreach (var h in all) SendMessageTimeout(h, 0x11, IntPtr.Zero, new IntPtr(1), 2, 8000, out r);
    foreach (var h in all) SendMessageTimeout(h, 0x16, new IntPtr(1), new IntPtr(1), 2, 8000, out r);
    return all.Count + " windows"; } }
'@
Write-Host "  info  asked $([W]::SignOut($app.Id))"
Is ((Wait-For { (Plan) -eq $before }) -and $app.WaitForExit(6000)) 'end of the Windows session: settings are back and it has ended'
if (!$app.HasExited) { $app.Kill() }
$null = (Start-Process $exe "--report out\report-$env:COMPUTERNAME-$Arch.txt" -PassThru).WaitForExit(20000)

if ($Package) {
  $version = (Get-Item $exe).VersionInfo.ProductVersion; $dist = 'out\dist'
  Remove-Item $dist, out\faulty, out\logs -Recurse -Force -ErrorAction SilentlyContinue; New-Item $dist, out\faulty, out\logs -ItemType Directory | Out-Null
  foreach ($arch in 'x64', 'arm64') { Compress-Archive -Path "out\$arch\PerfLimiter.exe", LICENSE, README.md -DestinationPath "$dist\PerfLimiter-Windows-$version-$arch.zip" }
  $iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
  if (!$iscc) { throw 'Inno Setup 6.4 or later is needed for the installer: https://jrsoftware.org/isdl.php' }
  & $iscc /Q "/DVersion=$version" installer\PerfLimiter.iss
  if ($LASTEXITCODE) { throw 'The installer does not build' }

  $setup = (Resolve-Path "$dist\PerfLimiter-Setup.exe").Path; $home_ = "$env:LOCALAPPDATA\Programs\PerfLimiter"; $target = "$home_\PerfLimiter.exe"; $settings = Join-Path $env:PERFLIMITER_DATA 'settings.txt'
  $run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'; $desktop = Join-Path ([Environment]::GetFolderPath('Desktop')) 'PerfLimiter.lnk'; $menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'PerfLimiter.lnk'
  # The same choice as in installer\PerfLimiter.iss
  $arm = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Environment').PROCESSOR_ARCHITECTURE -eq 'ARM64'
  $net = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full').Release
  $chosen = if ($arm -and $net -ge 533320) { 'arm64' } else { 'x64' }; $file = Join-Path $PSScriptRoot "out\$chosen\PerfLimiter.exe"
  Write-Host "  info  this PC gets the $chosen build"
  function Same($a, $b) { (Test-Path $a) -and (Test-Path $b) -and (Get-FileHash $a).Hash -eq (Get-FileHash $b).Hash }
  function Start-With { (Get-ItemProperty $run -ErrorAction SilentlyContinue).PerfLimiter }
  $script:logs = 0
  # Silently, and with a log that is kept. Gives the exit code.
  function Install($installer, $more = '') {
    $script:logs++; $script:log = Join-Path $PSScriptRoot "out\logs\setup-$($script:logs).txt"
    (Start-Process $installer "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG=`"$($script:log)`" $more" -PassThru -Wait).ExitCode
  }
  function Uninstall($from = $home_) {
    $p = Start-Process (Join-Path $from 'unins000.exe') '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru -Wait
    $null = Wait-For { !(Test-Path $from) }; $p.ExitCode
  }
  function Nothing-Left($in = $home_) { !(Test-Path "$in\PerfLimiter.exe.previous") -and !(Test-Path "$in\setup-unfinished.txt") }

  # Earlier versions are built from their tags, installed, set up, and the new one is installed over them.
  $earlier = $null
  foreach ($from in 'v0.2.0-preview.3', 'v0.3.0-preview.1') {
    git rev-parse -q --verify "refs/tags/$from" | Out-Null
    if ($LASTEXITCODE) { Write-Host "  SKIPPED: upgrading from $from, as the tag is not in this copy (git fetch origin tag $from)"; continue }
    Write-Host "upgrading from $from"
    $old = Join-Path $PSScriptRoot "out\old-$from"; $zip = "out\old-$from.zip"; Remove-Item $old, $zip -Recurse -Force -ErrorAction SilentlyContinue
    git archive --format=zip -o $zip $from; if ($LASTEXITCODE) { throw "$from cannot be read" }
    Expand-Archive $zip $old
    dotnet build "$old\PerfLimiter.csproj" -c Release -nologo -v q -o "$old\out\app"; if ($LASTEXITCODE) { throw "$from does not build" }
    Copy-Item "$old\out\app\PerfLimiter.exe" "$old\out\PerfLimiter.exe" -Force
    & $iscc /Q "/DVersion=$($from.Substring(1))" "$old\installer\PerfLimiter.iss"; if ($LASTEXITCODE) { throw "The installer of $from does not build" }
    $first = (Resolve-Path "$old\out\dist\PerfLimiter-Windows-$($from.Substring(1))-x64-Setup.exe").Path; $earlier = @{ Setup = $first; Exe = "$old\out\PerfLimiter.exe" }
    $code = Install $first; Is ($code -eq 0 -and (Same $target $earlier.Exe)) 'the earlier version installs' $code
    New-Item $env:PERFLIMITER_DATA -ItemType Directory -Force | Out-Null
    "profile=saver`nprofile.keep=1`ntold.tray=1`ntheme=light`nupdates=0" | Set-Content -Encoding ASCII $settings
    $app = Start-Process $target '--tray' -PassThru; Is (Wait-For { (Plan) -ne $before }) 'and runs with its saved settings'
    $code = Install $setup; Is ($code -eq 0 -and $app.HasExited -and (Plan) -eq $before -and (Same $target $file)) 'the new version installs over it, after the old copy put Windows back' $code
    if ($code) { Get-Content $log -Tail 25 | ForEach-Object { Write-Host "  log: $_" } }
    Is ((Select-String -Path $log -SimpleMatch "earlier version: $($from.Substring(1))" -Quiet) -and (Nothing-Left)) 'it names the version it found and leaves nothing beside the program'
    $app = Start-Process $target '--tray' -PassThru; Is (Wait-For { (Plan) -ne $before }) 'the new version uses the saved profile'
    $q = Start-Process $target '--quit' -PassThru; $null = $q.WaitForExit(15000); $null = $app.WaitForExit(5000)
    $kept = Get-Content $settings -ErrorAction SilentlyContinue
    Is (($kept -contains 'profile=saver') -and ($kept -contains 'theme=light') -and ($kept -contains 'profile.keep=1')) 'the settings are still there'
    $code = Uninstall; Is (!(Test-Path $target) -and (Plan) -eq $before) 'and it uninstalls' $code
    Remove-Item $env:PERFLIMITER_DATA -Recurse -Force -ErrorAction SilentlyContinue
  }

  # Install, start from the installed place, update over a running copy, uninstall
  Write-Host 'the installer'
  Save-Profile
  $app = Start-Process $file '--tray' -PassThru; Is (Wait-For { (Plan) -ne $before }) 'a portable copy runs'
  $code = Install $setup; $ended = $app.WaitForExit(5000)
  Is ($ended -and (Plan) -eq $before) 'a first installation ends it in order'
  if (!$ended) { $app.Kill() }
  Is ($code -eq 0 -and (Same $target $file) -and (Test-Path $menu) -and !(Test-Path $desktop) -and !(Start-With)) 'installs for this person, with the same file as in the ZIP, and nothing that was not asked for' $code
  Select-String -Path $log -SimpleMatch 'This PC: ' | ForEach-Object { Write-Host "  info  $($_.Line.Substring($_.Line.IndexOf('This PC: ')))" }
  $app = Start-Process $target '--tray' -PassThru; Is (Wait-For { (Plan) -ne $before }) 'the installed copy works'
  $code = Install $setup; Is ($code -eq 0 -and $app.HasExited -and (Plan) -eq $before) 'an update ends the running copy in order first' $code
  $app = Start-Process $target '--tray' -PassThru; Is (Wait-For { (Plan) -ne $before }) 'the updated copy uses the saved profile'
  $code = Install $setup '/TASKS="startup,desktopicon"'; Is ($code -eq 0 -and (Start-With) -eq "`"$target`" --tray" -and (Test-Path $desktop)) 'starts with Windows and has a desktop shortcut when chosen' $code
  $code = Install $setup; Is ($code -eq 0 -and (Start-With) -eq "`"$target`" --tray" -and (Test-Path $desktop)) 'an update keeps both choices' $code
  $code = Install $setup '/TASKS=""'; Is ($code -eq 0 -and !(Start-With) -and !(Test-Path $desktop)) 'and takes both away when they are switched off' $code
  $code = Install $setup "/DIR=`"$home_ 2`""; Is ($code -eq 7 -and (Same $target $file) -and !(Test-Path "$home_ 2")) 'refuses a second copy in another folder' $code
  # Only the number on Windows' list of installed apps is changed here, not the program.
  $newer = @('99.0.0'); if ($version -match '^(.+)-preview\.(\d+)$') { $newer += $Matches[1], "$($Matches[1])-preview.$([int]$Matches[2] + 9)" }
  foreach ($v in $newer) {
    Set-ItemProperty $entry DisplayVersion $v
    $code = Install $setup; Is ($code -eq 7 -and (Get-ItemProperty $entry).DisplayVersion -eq $v -and (Same $target $file) -and (Nothing-Left) -and (Select-String -Path $log -SimpleMatch "earlier version: $v. It is newer" -Quiet)) "does not replace the newer $v without being asked to" $code
  }
  Set-ItemProperty $entry DisplayVersion '0.0.9-preview.12'
  $code = Install $setup; Is ($code -eq 0 -and (Get-ItemProperty $entry).DisplayVersion -eq $version -and (Select-String -Path $log -SimpleMatch 'earlier version: 0.0.9-preview.12. It is updated' -Quiet)) 'but updates an older one' $code
  if (!(Test-Path $run)) { New-Item $run | Out-Null }
  New-ItemProperty $run PerfLimiter -Value "`"$target`" --tray" -Force | Out-Null
  $code = Uninstall
  Is (!(Test-Path $home_) -and (Plan) -eq $before -and !(Start-With) -and !(Test-Path $menu)) 'uninstalling puts Windows back and leaves no program, shortcut or start entry' $code
  $odd = Join-Path $env:LOCALAPPDATA ('Perf Limiter ' + [char]0xE9 + [char]0x6E2C + [char]0x8A66)
  $code = Install $setup "/DIR=`"$odd`""; Is ($code -eq 0 -and (Same "$odd\PerfLimiter.exe" $file)) 'installs into a folder with spaces and letters of other languages' $code
  $null = Uninstall $odd; Is (!(Test-Path $odd)) 'and uninstalls from there'
  # An entry made up by hand: the drive it names is not there.
  $gone = 'Z', 'Y', 'X', 'W', 'V' | Where-Object { !(Test-Path "${_}:\") } | Select-Object -First 1
  New-Item $entry -Force | Out-Null
  foreach ($v in @{ 'Inno Setup: App Path' = "${gone}:\PerfLimiter"; InstallLocation = "${gone}:\PerfLimiter\"; DisplayVersion = $version }.GetEnumerator()) { New-ItemProperty $entry $v.Key -Value $v.Value -Force | Out-Null }
  $code = Install $setup; Is ($code -eq 7 -and !(Test-Path $home_) -and (Select-String -Path $log -SimpleMatch 'on a drive that is not there' -Quiet)) 'says that the drive of the earlier installation is not there' $code
  $code = Install $setup "/DIR=`"$home_`""; Is ($code -eq 0 -and (Same $target $file) -and (Get-ItemProperty $entry).InstallLocation -eq "$home_\") 'and installs into another folder that is named' $code
  $code = Uninstall; Is (!(Test-Path $home_) -and !(Test-Path $entry)) 'and uninstalls from there' $code

  # What a person has must survive a bad update. These installers are made faulty on purpose and never leave this PC.
  Write-Host 'when something goes wrong'
  $none = '0' * 64
  & $iscc /Q "/DVersion=$version" "/DSha256X64=$none" "/DSha256Arm64=$none" /DOutput=Changed "/O$PSScriptRoot\out\faulty" installer\PerfLimiter.iss; if ($LASTEXITCODE) { throw 'The faulty installer does not build' }
  $changed = (Resolve-Path out\faulty\Changed.exe).Path
  $code = Install $changed; Is ($code -eq 5 -and !(Test-Path $home_) -and !(Test-Path $menu)) 'a file that is not the built-in one is not installed, and nothing stays behind' $code
  # A first installation that was cut off: the program was never checked, and there is none to go back to.
  New-Item $home_ -ItemType Directory -Force | Out-Null; Copy-Item $file $target; Set-Content "$home_\setup-unfinished.txt" 'x'
  $code = Install $changed; Is ($code -eq 5 -and !(Test-Path $target) -and !(Test-Path $menu) -and (Nothing-Left)) 'nor after a first installation that was cut off' $code
  Remove-Item $home_ -Recurse -Force -ErrorAction SilentlyContinue
  if (!$earlier) { Write-Host '  SKIPPED: putting the earlier version back, repairs, as no tag of an earlier version is in this copy' }
  else {
    # An earlier program does not know --check-start and ends with 2, as a new one would that can't start.
    & $iscc /Q "/DVersion=$version" "/DX64=$($earlier.Exe)" "/DArm64=$($earlier.Exe)" /DOutput=Unable "/O$PSScriptRoot\out\faulty" installer\PerfLimiter.iss; if ($LASTEXITCODE) { throw 'The faulty installer does not build' }
    $unable = (Resolve-Path out\faulty\Unable.exe).Path
    $code = Install $setup '/TASKS="startup"'; Is ($code -eq 0 -and (Same $target $file)) 'a good version is there' $code
    foreach ($faulty in $changed, $unable) {
      $code = Install $faulty; $name = Split-Path $faulty -Leaf
      Is ($code -eq 5 -and (Same $target $file) -and (Test-Path $menu) -and (Start-With) -and (Nothing-Left)) "$name fails and the version from before is back" $code
      $q = Start-Process $target '--quit' -PassThru; $null = $q.WaitForExit(15000); Is ($q.ExitCode -eq 0) 'it still runs' $q.ExitCode
    }
    # Cut off in the middle: the mark is there, the good program lies beside a half one.
    Copy-Item $target "$target.previous" -Force; Set-Content "$home_\setup-unfinished.txt" 'x'; Set-Content $target 'half a file'
    $code = Install $unable; Is ($code -eq 5 -and (Same $target $file) -and (Nothing-Left)) 'after an installation that was cut off, the last good version comes back even if the next one fails' $code
    # Cut off while the copy to keep was made: no mark, a good program, half a copy beside it.
    Set-Content "$target.previous" 'half a file'
    $code = Install $unable; Is ($code -eq 5 -and (Same $target $file) -and (Nothing-Left)) 'half a copy beside a good program never takes its place' $code
    Set-Content $target 'damaged'; $held = [IO.File]::Open($target, 'Open', 'Read', 'Read')
    try { $code = Install $setup } finally { $held.Dispose() }
    Is ($code -eq 7 -and (Get-Content $target) -eq 'damaged' -and (Nothing-Left)) 'a program file that is in use stops the update before anything is changed' $code
    $code = Install $setup; Is ($code -eq 0 -and (Same $target $file) -and (Nothing-Left)) 'a damaged program is repaired' $code
    Remove-Item $target
    $code = Install $setup; Is ($code -eq 0 -and (Same $target $file)) 'a missing one too' $code
    # The program is gone while a power setting still has to go back: the record must survive. This one is made up.
    $record = "$env:LOCALAPPDATA\PerfLimiter\restore.txt"; New-Item (Split-Path $record) -ItemType Directory -Force | Out-Null; Set-Content $record 'a check'
    Remove-Item $target
    $code = Uninstall; Is ((Test-Path $record) -and (Test-Path "$home_\unins000.exe") -and (Test-Path $entry)) 'without its program, it does not uninstall while a power setting has to go back' $code
    $code = Install $setup; Is ($code -eq 0 -and (Same $target $file) -and (Test-Path $record)) 'a repair keeps the record' $code
    $code = Uninstall; Is (!(Test-Path $home_) -and !(Start-With)) 'and it uninstalls' $code
  }

  foreach ($f in Get-ChildItem $dist -File) {
    $hash = (Get-FileHash $f.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText("$($f.FullName).sha256", "$hash  $($f.Name)`n")
    Write-Host "SHA-256 $hash  $($f.Name)  $($f.Length) bytes"
  }
}
if ($bad) { throw "$bad part(s) failed" }
Write-Host $(if ($NoChecks) { 'The checks that ran have passed. The test program was SKIPPED (-NoChecks)' } else { 'All checks passed' })
