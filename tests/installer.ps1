# Uses the finished PerfLimiter-Setup.exe the way a person does: installs, starts, updates, breaks, repairs and removes it.
# Needs only what Windows has: Windows PowerShell 5.1, curl, diskpart. Nothing of this repository is built or used here.
#
#   powershell -ExecutionPolicy Bypass -File tests\installer.ps1 -Package <folder with the finished files> -DisposableMachine
#
# ONLY FOR A MACHINE THAT IS THROWN AWAY. It removes an installed PerfLimiter with its settings for good.
# It also creates a Windows account, adds firewall rules, attaches a small virtual disk and changes the scaling, and for one part
# the way Windows shows crashes. It puts those back; except for that last one it checks that it did.
# What a machine can't do is printed as SKIPPED, with the reason.
# Plain ASCII, as Windows PowerShell reads a file without a mark in the old character set.
param(
  [string]$Package = 'dist',
  [string]$Evidence = 'installer-evidence',      # logs and pictures
  [switch]$DisposableMachine,
  # The rest is for the copy of this script that runs in the test account.
  [ValidateSet('', 'online', 'offline')][string]$Person = '',
  [string]$Setup, [string]$Results, [string]$Want, [string]$WantHash
)
$ErrorActionPreference = 'Stop'
if (!$DisposableMachine) { throw 'This removes an installed PerfLimiter and changes Windows. Run it only on a machine that is thrown away, with -DisposableMachine.' }
$env:PERFLIMITER_DATA = $null      # the real data folder, as on a person's PC
try { [Console]::OutputEncoding = New-Object Text.UTF8Encoding $false } catch { }

$quiet = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART'
$mine = [Environment]::GetFolderPath('LocalApplicationData')
$App = "$mine\Programs\PerfLimiter"; $Exe = "$App\PerfLimiter.exe"; $Data = "$mine\PerfLimiter"
$Link = [Environment]::GetFolderPath('Programs') + '\PerfLimiter.lnk'
$Current = 'HKCU:\Software\Microsoft\Windows\CurrentVersion'
$Entry = "$Current\Uninstall\{8C0F0B5B-6B1C-4E0B-9C1E-3B7E2F1D5A64}_is1"
$Ifeo = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\PerfLimiter.exe'
$Work = "$env:SystemDrive\PerfLimiterTest"      # not in a profile, so that the test account can read it
$Rules = 'PerfLimiterTest.Account', 'PerfLimiterTest.Setup', 'PerfLimiterTest.Program'

# The published files that an update starts from. The checksums stand here as well, so a file changed later on GitHub is noticed.
$Published = @(
  @{ Version = '0.2.0-preview.3'; Hash = '154ebd6ccedcb8e30f5122b2af4a858e392dd5e710d73d7c42e807812275353d' },
  @{ Version = '0.3.0-preview.1'; Hash = '29958c0f0c4c1bf26f41efb4c94c8aef76ccb1aa5ccea3eb7f02841a3e84945a' }
)

# ---- what is said
$script:good = 0; $script:bad = @(); $script:skips = @()
function Say([string]$line) {
  Write-Host $line
  if ($Results) { [IO.File]::AppendAllText($Results, "$line`r`n", (New-Object Text.UTF8Encoding $false)) }
}
function Is($ok, [string]$name, $got) {
  if ($ok) { $script:good++; Say "  ok    $name  $got" } else { $script:bad += "$name  $got"; Say "  FAIL  $name  $got" }
}
function Skip([string]$name, [string]$why) { $script:skips += "${name}: $why"; Say "  SKIPPED  ${name}: $why" }
function Info([string]$what) { Say "  info  $what" }

# ---- programs
function Start-It([string]$file, [string]$arguments, $account, $environment) {
  $i = New-Object Diagnostics.ProcessStartInfo
  $i.FileName = $file; $i.Arguments = $arguments; $i.UseShellExecute = $false; $i.CreateNoWindow = $true; $i.WorkingDirectory = $env:SystemRoot
  if ($environment) { $i.EnvironmentVariables.Clear(); foreach ($k in $environment.Keys) { $i.EnvironmentVariables[$k] = [string]$environment[$k] } }
  if ($account) { $i.UserName = $account.Name; $i.Domain = $env:COMPUTERNAME; $i.Password = $account.Password; $i.LoadUserProfile = $true }
  return [Diagnostics.Process]::Start($i)
}
# The exit code, or a sentence if it had to be ended.
function Wait-End($process, [int]$limit) {
  if ($process.WaitForExit($limit * 1000)) { return $process.ExitCode }
  cmd.exe /c "taskkill /PID $($process.Id) /T /F >nul 2>nul" | Out-Null
  return "still running after $limit s, so it was ended"
}
function Wait-For([scriptblock]$what, [int]$seconds = 10) {
  for ($n = 0; $n -lt $seconds * 5; $n++) { if (& $what) { return $true }; Start-Sleep -Milliseconds 200 }
  return $false
}
# /qh and not /query: Windows hides some of the settings that PerfLimiter changes, such as processor boost.
function Plan { return ((powercfg.exe /qh SCHEME_CURRENT SUB_PROCESSOR) -join "`n") }
function Hash-Of([string]$file) {
  if (![IO.File]::Exists($file)) { return 'no file' }
  $sha = [Security.Cryptography.SHA256]::Create(); $stream = [IO.File]::OpenRead($file)
  try { return ([BitConverter]::ToString($sha.ComputeHash($stream)) -replace '-', '').ToLowerInvariant() } finally { $stream.Dispose(); $sha.Dispose() }
}
# What the file is built for, from its own header.
function Built-For([string]$file) {
  $b = [IO.File]::ReadAllBytes($file); $at = [BitConverter]::ToInt32($b, 0x3C)
  return [Pc]::Name([BitConverter]::ToUInt16($b, $at + 4))
}
$script:logs = 0
function New-Log { $script:logs++; $dir = if ($Person) { Split-Path $Results } else { "$Work\logs" }; return "$dir\setup-$Person$($script:logs).txt" }
# Runs an installer and returns its exit code. The end of its log is printed if it was not the expected one.
function Install([string]$from, [string]$more, $environment, [switch]$Refused) {
  $script:log = New-Log
  $code = Wait-End (Start-It $from "$quiet /LOG=`"$($script:log)`" $more" $null $environment) 210
  if (($code -eq 0) -eq [bool]$Refused) { foreach ($line in Read-Log -Last 12) { Info "log: $line" } }
  return $code
}
function Read-Log([int]$Last = 100000) {
  if (![IO.File]::Exists($script:log)) { return @() }
  $f = New-Object IO.FileStream $script:log, 'Open', 'Read', 'ReadWrite'; $r = New-Object IO.StreamReader $f
  try { return @($r.ReadToEnd() -split "`r?`n" | Where-Object { $_ } | Select-Object -Last $Last) } finally { $r.Dispose() }
}
function Open-App([string]$with, [string]$program = $Exe, $environment) { $script:running = Start-It $program $with $null $environment }
function Has-Window { return (Wait-For { $script:running.Refresh(); !$script:running.HasExited -and $script:running.MainWindowTitle -eq 'PerfLimiter' } 20) }
function Quit-App([string]$program = $Exe) {
  $code = Wait-End (Start-It $program '--quit') 30
  return ($code -eq 0 -and $script:running.WaitForExit(8000))
}
function Check-Start([string]$program = $Exe, $environment) { return (Wait-End (Start-It $program '--check-start' $null $environment) 95) }
function Save-Settings {
  New-Item $Data -ItemType Directory -Force | Out-Null
  [IO.File]::WriteAllText("$Data\settings.txt", "profile=saver`nprofile.keep=1`ntold.tray=1`ntheme=light`nupdates=0`n")
}
function Entry-Version { $e = Get-ItemProperty $Entry -ErrorAction SilentlyContinue; if ($e) { return $e.DisplayVersion } else { return '' } }
function Uninstall {
  $u = Get-ItemProperty $Entry -ErrorAction SilentlyContinue
  if (!$u) { return 'not installed' }
  $file = $u.UninstallString.Trim('"'); $code = Wait-End (Start-It $file $quiet) 60
  $null = Wait-For { !(Test-Path -LiteralPath (Split-Path $file)) -and !(Test-Path $Entry) } 15      # the uninstaller deletes itself a moment later
  return $code
}
function Left-There { if (Test-Path $App) { return (@('the folder') + @(Get-ChildItem $App | ForEach-Object { "$($_.Name) $($_.Length)" })) -join ', ' } else { return 'nothing' } }
# Nothing of PerfLimiter is left, whatever state a test ended in.
function Clean {
  if (Test-Path $Ifeo) { if (!$Person) { Remove-Item $Ifeo -Recurse -Force } }
  $u = Get-ItemProperty $Entry -ErrorAction SilentlyContinue; $places = @($App)
  if ($u -and $u.InstallLocation) { $places += $u.InstallLocation.TrimEnd('\') }
  foreach ($place in $places) { if ([IO.File]::Exists("$place\PerfLimiter.exe")) { try { $null = Wait-End (Start-It "$place\PerfLimiter.exe" '--quit') 20 } catch { } } }
  try { $null = Uninstall } catch { }
  Get-Process -Name 'PerfLimiter', 'PerfLimiter-Setup*' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
  Start-Sleep -Milliseconds 300
  foreach ($x in $places + $Data + $Link + $Entry) { if (Test-Path -LiteralPath $x) { Remove-Item -LiteralPath $x -Recurse -Force -ErrorAction SilentlyContinue } }
  Remove-ItemProperty "$Current\Run" PerfLimiter -ErrorAction SilentlyContinue
  Remove-ItemProperty "$Current\RunOnce" PerfLimiter.Restore -ErrorAction SilentlyContinue
}
# One part: it starts from a machine without PerfLimiter and leaves one. An error in it fails this part, and the others still run.
$script:undo = New-Object Collections.Stack
# Parameters are called $do here: names have no capitals for PowerShell, and $work would hide the folder $Work from everything called below.
function Later([scriptblock]$do) { $script:undo.Push($do) }
function Undo-All { while ($script:undo.Count) { $step = $script:undo.Pop(); try { & $step } catch { Info "putting back: $($_.Exception.Message)" } } }
function Part([string]$title, [scriptblock]$do) {
  Say $title; $clock = [Diagnostics.Stopwatch]::StartNew()
  try { Clean; & $do }
  catch { Is $false "$title stopped" "$($_.Exception.Message) (line $($_.InvocationInfo.ScriptLineNumber))" }
  finally { Undo-All; Clean }
  Say ('        {0:0.0} s' -f $clock.Elapsed.TotalSeconds)
}

# The compiler that .NET Framework brings along knows C# 5 only.
Add-Type -IgnoreWarnings @'
using System; using System.ComponentModel; using System.Diagnostics; using System.Runtime.InteropServices;
public static class Pc {
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool IsWow64Process2(IntPtr p, out ushort process, out ushort native);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetProcessInformation(IntPtr p, int kind, [Out] byte[] data, int size);
  public static string Name(ushort m) { return m == 0x8664 ? "x64" : m == 0xAA64 ? "arm64" : m == 0x14C ? "x86" : "0x" + m.ToString("X4"); }
  public static string Native() { ushort a, b; if (!IsWow64Process2(Process.GetCurrentProcess().Handle, out a, out b)) throw new Win32Exception(); return Name(b); }
  // An x64 program on an ARM64 PC counts as native for IsWow64Process2. Windows 11 has a question that tells them apart (ProcessMachineTypeInfo).
  public static string Running(Process p) {
    byte[] d = new byte[8]; if (GetProcessInformation(p.Handle, 9, d, d.Length)) return Name(BitConverter.ToUInt16(d, 0));
    ushort a, b; if (!IsWow64Process2(p.Handle, out a, out b)) throw new Win32Exception(); return Name(a == 0 ? b : a);
  }

  // The scaling of the first screen, as the Settings app changes it: without signing out. Not documented by Microsoft, so every answer is checked.
  [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
  [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] byte[] p, ref uint modes, [Out] byte[] m, IntPtr topology);
  [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo([In, Out] byte[] packet);
  [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo([In] byte[] packet);
  static readonly int[] Steps = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };
  static byte[] Packet(int type, int size) {
    uint paths, modes; int e = GetDisplayConfigBufferSizes(2, out paths, out modes); if (e != 0) throw new Win32Exception(e);
    if (paths == 0) throw new InvalidOperationException("Windows names no active screen");
    byte[] p = new byte[72 * paths], m = new byte[64 * modes]; e = QueryDisplayConfig(2, ref paths, p, ref modes, m, IntPtr.Zero); if (e != 0) throw new Win32Exception(e);
    byte[] d = new byte[size]; BitConverter.GetBytes(type).CopyTo(d, 0); BitConverter.GetBytes(size).CopyTo(d, 4); Array.Copy(p, 0, d, 8, 12); return d;
  }
  static int[] Range() {
    byte[] d = Packet(-3, 32); int e = DisplayConfigGetDeviceInfo(d); if (e != 0) throw new Win32Exception(e);
    int low = BitConverter.ToInt32(d, 20), now = BitConverter.ToInt32(d, 24), high = BitConverter.ToInt32(d, 28);
    if (low > 0 || high < 0 || now < low || now > high || high - low >= Steps.Length) throw new InvalidOperationException("Windows gives no usable range for the scaling");
    return new int[] { low, now, high };
  }
  public static int Scale() { int[] r = Range(); return Steps[r[1] - r[0]]; }
  public static int MostScale() { int[] r = Range(); return Steps[r[2] - r[0]]; }
  public static void SetScale(int percent) {
    int[] r = Range(); byte[] d = Packet(-4, 24); BitConverter.GetBytes(Array.IndexOf(Steps, percent) + r[0]).CopyTo(d, 20);
    int e = DisplayConfigSetDeviceInfo(d); if (e != 0) throw new Win32Exception(e);
  }

  // DEVMODEW as 220 bytes: its size stands at 68, width at 172, height at 176.
  [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsW")] static extern bool EnumDisplaySettings(IntPtr device, int mode, [In, Out] byte[] d);
  [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsW")] static extern int ChangeDisplaySettings([In] byte[] d, uint flags);
  public static byte[] Mode(int i) { byte[] d = new byte[220]; d[68] = 220; return EnumDisplaySettings(IntPtr.Zero, i, d) ? d : null; }
  public static int Wide(byte[] d) { return BitConverter.ToInt32(d, 172); }
  public static int High(byte[] d) { return BitConverter.ToInt32(d, 176); }
  public static byte[] Largest() { byte[] best = Mode(-1), d; for (int i = 0; (d = Mode(i)) != null; i++) if (best == null || (long)Wide(d) * High(d) > (long)Wide(best) * High(best)) best = d; return best; }
  public static int Use(byte[] d) { return ChangeDisplaySettings(d, 0); }

  [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, [Out] int[] r);
  public static int[] Place(IntPtr h) { IntPtr was = SetThreadDpiAwarenessContext(new IntPtr(-4)); int[] r = new int[4]; GetWindowRect(h, r); if (was != IntPtr.Zero) SetThreadDpiAwarenessContext(was); return r; }
}
'@

# What every account has to be able to do. Used by the test account, with and without a network.
function Use-It {
  $code = Install $Setup
  Is ($code -eq 0 -and (Hash-Of $Exe) -eq $WantHash -and (Built-For $Exe) -eq $Want) "installs the $Want program in this account" $code
  $code = Check-Start; Is ($code -eq 0) '--check-start finds everything it needs' $code
  $before = Plan; Open-App ''
  Is (Has-Window) 'opens its window'
  Is ((Plan) -eq $before) 'starting changes nothing in Windows'
  Is (Quit-App) '--quit ends it in order'
}
function Can-Reach-GitHub { return ((Wait-End (Start-It "$env:SystemRoot\System32\curl.exe" '-s -o NUL --max-time 15 https://github.com/') 30) -eq 0) }

# ---- this script again, in the test account
if ($Person) {
  try {
    Clean
    $me = New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())
    Is (!$me.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) 'the account has no administrator rights'
    Is ($mine -match '[^\x00-\x7F]' -and $mine -match ' ') 'its folder has non-English letters and a space' $mine
    if ($Person -eq 'offline') { Is (!(Can-Reach-GitHub)) 'the network is really off for this account' }
    else { Is (Can-Reach-GitHub) 'the network works for this account before it is taken away' }
    Use-It
    if ($Person -eq 'online') {
      $before = Plan; Save-Settings; Open-App '--tray'
      $changed = Wait-For { (Plan) -ne $before }
      # Windows Server refuses changes of power settings to ordinary accounts, Windows 10 and 11 allow them. Windows' own tool is asked, with the value that is set already.
      if (!$changed) {
        $set = @([regex]::Matches(((powercfg.exe /query SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX) -join "`n"), '0x([0-9a-fA-F]{8})') | ForEach-Object { [Convert]::ToInt32($_.Groups[1].Value, 16) })
        $refused = $false; if ($set.Count -ge 2) { $tool = Wait-End (Start-It "$env:SystemRoot\System32\powercfg.exe" "/setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX $($set[-2])") 20; $refused = $tool -is [int] -and $tool -ne 0 }
      }
      if (!$changed -and $refused) {
        Skip 'a saved profile without administrator rights' "this Windows refuses its own powercfg in this account too (exit code $tool)"
        Is (!$script:running.HasExited -and (Plan) -eq $before) 'the program goes on running there, and nothing has changed'; Is (Quit-App) 'and ends in order'
      }
      else { Is $changed 'uses a saved profile without administrator rights' }
      if ($changed) { $script:running.Kill(); Is (Wait-For { (Plan) -eq $before }) 'killed: Windows settings are back' }
    }
    $code = Uninstall; Is ($code -eq 0 -and !(Test-Path -LiteralPath $App)) 'and it uninstalls' $code
    Say 'end'
  }
  catch { Is $false 'the test in this account stopped' "$($_.Exception.Message) (line $($_.InvocationInfo.ScriptLineNumber))" }
  finally { Clean }
  exit [Math]::Min($script:bad.Count, 100)
}

# ---- before anything is changed
$whole = [Diagnostics.Stopwatch]::StartNew()
$Package = (Resolve-Path $Package).Path
New-Item $Evidence -ItemType Directory -Force | Out-Null; $Evidence = (Resolve-Path $Evidence).Path
if (Test-Path $Work) { Remove-Item $Work -Recurse -Force }
New-Item "$Work\logs" -ItemType Directory -Force | Out-Null
cmd.exe /c "icacls $Work /grant *S-1-5-32-545:(OI)(CI)M >nul" | Out-Null      # Users, in every language
Copy-Item $PSCommandPath "$Work\installer.ps1"

$os = Get-CimInstance Win32_OperatingSystem; $pc = Get-CimInstance Win32_ComputerSystem; $native = [Pc]::Native()
$net = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full').Release
$Want = if ($native -eq 'arm64' -and $net -ge 533320) { 'arm64' } else { 'x64' }      # an ARM64 program needs .NET Framework 4.8.1
Say "$($os.Caption) $($os.Version), $native processor, .NET Framework release $net. Machine: $($pc.Manufacturer) $($pc.Model)."
Info 'This machine may have developer tools installed. The tests below use none of them, and one part runs without them in its PATH.'

function Machine {
  $scale = try { [Pc]::Scale() } catch { 'unknown' }; $mode = [Pc]::Mode(-1)
  $run = Get-ItemProperty "$Current\Run" -ErrorAction SilentlyContinue; $once = Get-ItemProperty "$Current\RunOnce" -ErrorAction SilentlyContinue
  return [ordered]@{
    'power settings' = Plan
    'accounts' = (Get-LocalUser | Sort-Object Name | ForEach-Object Name) -join ', '
    'profiles' = (Get-CimInstance Win32_UserProfile | Sort-Object LocalPath | ForEach-Object LocalPath) -join ', '
    'firewall' = ((Get-NetFirewallProfile | Sort-Object Name | ForEach-Object { "$($_.Name) $($_.Enabled)" }) + (Get-NetFirewallRule -Name $Rules -ErrorAction SilentlyContinue | ForEach-Object Name)) -join ', '
    'disks' = ([IO.DriveInfo]::GetDrives() | ForEach-Object Name) -join ', '
    'screen' = "$scale%, " + $(if ($mode) { "$([Pc]::Wide($mode)) x $([Pc]::High($mode))" } else { 'no mode' })
    'nothing of PerfLimiter is left (program, data, entries)' = ($App, $Data, $Link, $Entry, $Ifeo | ForEach-Object { Test-Path -LiteralPath $_ }) -join ', '
    'start entries' = "$($run.PerfLimiter)|$($once.'PerfLimiter.Restore')"
    'unpacked installers' = (Get-ChildItem $env:TEMP -Directory -Filter 'is-*.tmp' -ErrorAction SilentlyContinue | Sort-Object Name | ForEach-Object Name) -join ', '
  }
}
Clean
$machine = Machine

Part 'the package' {
  $all = @(Get-ChildItem $Package -File | Where-Object Extension -ne '.sha256')
  foreach ($f in $all) {
    $note = "$($f.FullName).sha256"
    $said = if (Test-Path $note) { ([IO.File]::ReadAllText($note).Trim() -split '\s+')[0] } else { 'no .sha256' }
    Is ($said -eq (Hash-Of $f.FullName)) "$($f.Name) has the published checksum" $said
  }
  Is ($all.Count -eq 3) 'there are three files: the installer and two ZIPs' (($all | ForEach-Object Name) -join ', ')
}
$zips = @{}; $version = ''
Add-Type -AssemblyName System.IO.Compression.FileSystem
foreach ($f in Get-ChildItem $Package -Filter 'PerfLimiter-Windows-*.zip') {
  if ($f.Name -notmatch '^PerfLimiter-Windows-(.+)-(x64|arm64)\.zip$') { continue }
  $version = $Matches[1]; $kind = $Matches[2]; $to = "$Work\zip-$kind"
  [IO.Compression.ZipFile]::ExtractToDirectory($f.FullName, $to); $zips[$kind] = Hash-Of "$to\PerfLimiter.exe"
}
if (!$zips[$Want]) { throw "The package has no ZIP for $Want" }
$WantHash = $zips[$Want]
$Setup = "$Work\PerfLimiter-Setup.exe"; Copy-Item "$Package\PerfLimiter-Setup.exe" $Setup
function Is-New { return ((Hash-Of $Exe) -eq $WantHash) }

# The published installers, for the updates.
$old = @{}
foreach ($p in $Published) {
  $name = "PerfLimiter-Windows-$($p.Version)-x64-Setup.exe"; $url = "https://github.com/OpenIteration/PerfLimiter-Windows/releases/download/v$($p.Version)/$name"
  $done = 0
  foreach ($end in '', '.sha256') { if ((Wait-End (Start-It "$env:SystemRoot\System32\curl.exe" "-fsSL --proto =https --proto-redir =https --retry 4 --max-time 90 -o `"$Work\$name$end`" `"$url$end`"") 400) -eq 0) { $done++ } }
  if ($done -ne 2) { Is $false "$name can be downloaded from the release"; continue }
  $said = ([IO.File]::ReadAllText("$Work\$name.sha256").Trim() -split '\s+')[0]; $is = Hash-Of "$Work\$name"
  Is ($is -eq $said -and $is -eq $p.Hash) "$name is the published file" $is
  if ($is -eq $said -and $is -eq $p.Hash) { $old[$p.Version] = "$Work\$name" }
}
$last = $old['0.3.0-preview.1']

Part "a fresh installation gets the $Want program" {
  $code = Install $Setup
  Is ($code -eq 0 -and (Is-New)) 'installs for this person, with the same file as in the ZIP' $code
  Is ((Built-For $Exe) -eq $Want) 'the header of the installed file names the right processor' (Built-For $Exe)
  Is ((Entry-Version) -eq $version) 'Windows lists it with its version' (Entry-Version)
  Is (Test-Path -LiteralPath $Link) 'it stands in the Start menu'
  $code = Check-Start; Is ($code -eq 0) '--check-start finds everything it needs' $code
  $before = Plan; Open-App ''
  Is (Has-Window) 'starts from the installed folder and opens its window'
  $is = [Pc]::Running($script:running); Is ($is -eq $Want) 'the running process is of that kind' $is
  Is ((Plan) -eq $before) 'starting changes nothing in Windows'
  if (Test-Path "$env:SystemRoot\System32\nvml.dll") { Skip 'a missing NVIDIA library' 'this machine has nvml.dll' }
  else { Is (!$script:running.HasExited) 'runs without the NVIDIA library, which this machine does not have' }
  Is (Quit-App) '--quit ends it in order'
  $code = Install $Setup; Is ($code -eq 0 -and (Is-New)) 'the same installer can run again' $code
}

Part 'a crash after the installation' {
  $code = Install $Setup; Is ($code -eq 0) 'installs' $code
  $before = Plan; Save-Settings; Open-App '--tray'
  $clock = [Diagnostics.Stopwatch]::StartNew(); $used = Wait-For { (Plan) -ne $before }
  if (!$used) { Get-CimInstance Win32_Process -Filter "Name='PerfLimiter.exe'" | ForEach-Object { Info "still there: $($_.ProcessId) $($_.CommandLine), started $($_.CreationDate)" } }
  Is $used 'the installed copy uses the saved profile' ('after {0:0.0} s' -f $clock.Elapsed.TotalSeconds)
  $script:running.Kill(); Is (Wait-For { (Plan) -eq $before }) 'killed: Windows settings are back'
  Open-App '--tray'; Is (Wait-For { (Plan) -ne $before }) 'it starts again and uses the profile'
  Is ((Quit-App) -and (Plan) -eq $before) 'and puts everything back when it is quit'
}

Part 'without developer tools in the PATH' {
  $plain = @{ PATH = "$env:SystemRoot\System32;$env:SystemRoot;$env:SystemRoot\System32\Wbem" }
  foreach ($k in 'SystemRoot', 'windir', 'SystemDrive', 'ComSpec', 'PATHEXT', 'TEMP', 'TMP', 'USERPROFILE', 'HOMEDRIVE', 'HOMEPATH', 'LOCALAPPDATA', 'APPDATA', 'ProgramData', 'ALLUSERSPROFILE', 'PUBLIC', 'ProgramFiles', 'ProgramFiles(x86)', 'CommonProgramFiles', 'COMPUTERNAME', 'USERNAME', 'USERDOMAIN', 'OS', 'PROCESSOR_ARCHITECTURE', 'NUMBER_OF_PROCESSORS') {
    $v = [Environment]::GetEnvironmentVariable($k); if ($v) { $plain[$k] = $v }
  }
  $code = Wait-End (Start-It "$env:SystemRoot\System32\where.exe" 'dotnet.exe msbuild.exe git.exe python.exe' $null $plain) 20
  Is ($code -ne 0) 'dotnet, msbuild, git and python cannot be found there' $code
  $code = Install $Setup '' $plain; Is ($code -eq 0 -and (Is-New)) 'installs' $code
  $code = Check-Start $Exe $plain; Is ($code -eq 0) '--check-start finds everything it needs' $code
  Open-App '' $Exe $plain; Is (Has-Window) 'opens its window'
  $files = @(); try { $script:running.Refresh(); $files = @($script:running.Modules | ForEach-Object FileName) } catch { Info "modules: $($_.Exception.Message)" }
  $strange = @($files | Where-Object { $_ -notlike "$env:SystemRoot\*" -and $_ -notlike "$App\*" -and $_ -notlike '*\Windows Defender\*' })      # the virus scanner looks into every program
  if ($files.Count) { Is (!$strange.Count) "all $($files.Count) files it has loaded belong to Windows, its virus scanner or the program itself" ($strange -join ', ') }
  else { Skip 'the files it has loaded' 'Windows does not list them here' }
  Is (Quit-App) '--quit ends it in order'
  Info 'Shown is that installing, --check-start and opening the window work without these tools in the PATH. What the installer itself loads was not looked at. The machine may still have the tools installed.'
}

Part 'a folder with spaces and letters from other alphabets' {
  # A German umlaut, Cyrillic and Chinese letters
  $odd = "$mine\PerfLimiter Test " + [char]0xDC + 'bung ' + [char]0x0416 + [char]0x0443 + [char]0x043A + ' ' + [char]0x6D4B + [char]0x8BD5
  $script:odd = $odd; Later { if ([IO.Directory]::Exists($script:odd)) { Clean; [IO.Directory]::Delete($script:odd, $true) } }
  $null = [IO.Directory]::CreateDirectory("$odd\downloads"); [IO.File]::Copy($Setup, "$odd\downloads\PerfLimiter-Setup.exe"); $there = "$odd\the program"
  $code = Install "$odd\downloads\PerfLimiter-Setup.exe" "/DIR=`"$there`""
  Is ($code -eq 0 -and (Hash-Of "$there\PerfLimiter.exe") -eq $WantHash) 'installs from there and into it' $code
  $code = Check-Start "$there\PerfLimiter.exe"; Is ($code -eq 0) '--check-start finds everything it needs' $code
  $before = Plan; Save-Settings; Open-App '' "$there\PerfLimiter.exe"
  Is ((Has-Window) -and (Wait-For { (Plan) -ne $before })) 'opens its window and uses the saved profile'
  $script:running.Kill(); Is (Wait-For { (Plan) -eq $before }) 'killed: Windows settings are back'
  $code = Install $Setup; Is ($code -eq 0 -and (Hash-Of "$there\PerfLimiter.exe") -eq $WantHash -and ![IO.File]::Exists($Exe)) 'an update finds the same folder' $code
  $code = Uninstall; Is ($code -eq 0 -and ![IO.File]::Exists("$there\PerfLimiter.exe")) 'and it uninstalls' $code
}

Part 'a damaged program' {
  $code = Install $Setup; Is ($code -eq 0) 'installs' $code; Save-Settings
  $b = [IO.File]::ReadAllBytes($Exe); [IO.File]::WriteAllBytes($Exe, [byte[]]($b[0..511] + (New-Object byte[] 2000)))
  $dead = try { (Wait-End (Start-It $Exe '--check-start') 25) -ne 0 } catch { $true }
  Is $dead 'a program cut off after 512 bytes does not start'
  $code = Install $Setup; Is ($code -eq 0 -and (Is-New)) 'running the installer again repairs it' $code
  $code = Check-Start; Is ($code -eq 0) 'and it starts' $code
  Remove-Item -LiteralPath $Exe; $code = Install $Setup; Is ($code -eq 0 -and (Is-New)) 'a program file that is gone comes back' $code
  Is ([IO.File]::ReadAllText("$Data\settings.txt") -match 'theme=light') 'the settings are still there'
  # Uninstalling a program that does not start: nothing is in the way, unless a power setting still has to go back. Record and entry are made up.
  [IO.File]::WriteAllBytes($Exe, [byte[]]($b[0..511] + (New-Object byte[] 2000)))
  $record = "$Data\restore.txt"; [IO.File]::WriteAllText($record, 'a check')
  $code = Uninstall; Is ([IO.File]::Exists($Exe) -and [IO.File]::Exists($record) -and (Test-Path $Entry)) 'a damaged program is not uninstalled while a power setting has to go back' $code
  [IO.File]::Delete($record)
  if (!(Test-Path "$Current\RunOnce")) { New-Item "$Current\RunOnce" | Out-Null }
  New-ItemProperty "$Current\RunOnce" PerfLimiter.Restore -Value "`"$Exe`" --restore" -Force | Out-Null
  $code = Uninstall; $once = Get-ItemProperty "$Current\RunOnce" -ErrorAction SilentlyContinue
  Is ($code -eq 0 -and !(Test-Path $App) -and !(Test-Path $Entry) -and !$once.'PerfLimiter.Restore') 'otherwise it is, with its entry for the next sign-in' "$code, left: $(Left-There)"
}

Part 'a running copy that cannot be asked to quit' {
  # As if it ran as administrator and the installer did not: everybody may see that it runs, nobody may signal it.
  function Set-Wake([string]$rights) {
    $wake = [Threading.EventWaitHandle]::OpenExisting('Local\PerfLimiter.Wake.v1', [Security.AccessControl.EventWaitHandleRights]::ChangePermissions)
    try {
      $everybody = New-Object Security.Principal.SecurityIdentifier 'S-1-1-0'; $list = New-Object Security.AccessControl.EventWaitHandleSecurity
      $list.AddAccessRule((New-Object Security.AccessControl.EventWaitHandleAccessRule $everybody, $rights, 'Allow')); $wake.SetAccessControl($list)
    } finally { $wake.Dispose() }
  }
  # An earlier version crashes then. Windows must not show a window about it that waits for a person.
  $script:wer = 'HKCU:\Software\Microsoft\Windows\Windows Error Reporting'; $script:shown = (Get-ItemProperty $script:wer -ErrorAction SilentlyContinue).DontShowUI
  if (!(Test-Path $script:wer)) { New-Item $script:wer -Force | Out-Null }
  Later { if ($null -eq $script:shown) { Remove-ItemProperty $script:wer DontShowUI -ErrorAction SilentlyContinue } else { Set-ItemProperty $script:wer DontShowUI $script:shown } }
  New-ItemProperty $script:wer DontShowUI -Value 1 -PropertyType DWord -Force | Out-Null
  # Nor may a debugger, which developer tools register for every crash.
  $script:skipped = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\AeDebug\AutoExclusionList'
  if (!(Test-Path $script:skipped)) { New-Item $script:skipped -Force | Out-Null }
  Later { Remove-ItemProperty $script:skipped PerfLimiter.exe -ErrorAction SilentlyContinue }
  New-ItemProperty $script:skipped PerfLimiter.exe -Value 1 -PropertyType DWord -Force | Out-Null
  $all = @(@{ Name = 'this version'; File = $Setup })
  if ($last) { $all += @{ Name = '0.3.0-preview.1'; File = $last } } else { Skip 'the same with the published version' 'its installer could not be downloaded' }
  foreach ($one in $all) {
    Clean; $code = Install $one.File; $was = Hash-Of $Exe; Is ($code -eq 0) "$($one.Name) installs" $code
    Open-App '--tray'; $there = Wait-For { $w = $null; if ([Threading.EventWaitHandle]::TryOpenExisting('Local\PerfLimiter.Wake.v1', [ref]$w)) { $w.Dispose(); $true } else { $false } } 20
    if (!$there) { Is $false "$($one.Name) runs"; continue }
    Start-Sleep 2; Set-Wake 'Synchronize'
    try {
      if ($one.File -eq $Setup) { $code = Wait-End (Start-It $Exe '--quit') 30; Is ($code -eq 1) '--quit says that it is still running' $code }
      $code = Install $Setup '' -Refused
      Is ($code -eq 7 -and !$script:running.HasExited -and (Hash-Of $Exe) -eq $was) "$($one.Name) runs on, and the installer changes nothing" $code
      Is (![IO.File]::Exists("$Exe.previous") -and ![IO.File]::Exists("$App\setup-unfinished.txt")) 'and leaves nothing beside it'
    } finally { Set-Wake 'FullControl' }
    Is (Quit-App) 'it ends in order when it can be asked'
  }
}

Part 'an installer that is killed half way' {
  function Cut-Off { Get-Process -Name 'PerfLimiter-Setup*' -ErrorAction SilentlyContinue | Sort-Object { $_.ProcessName -notlike '*.tmp' } | ForEach-Object { try { $_.Kill() } catch { } } }
  $cut = 0
  foreach ($moment in 'when its first file appears', 'when the program file appears', 'after 0.3 s') {
    Clean; $script:log = New-Log; $clock = [Diagnostics.Stopwatch]::StartNew(); $p = Start-It $Setup "$quiet /LOG=`"$($script:log)`""
    while (!$p.HasExited -and $clock.Elapsed.TotalSeconds -lt 60) {
      if ($moment -like '*first file*') { if ([IO.Directory]::Exists($App) -and [IO.Directory]::GetFileSystemEntries($App).Length) { break } }
      elseif ($moment -like '*program file*') { if ([IO.File]::Exists($Exe)) { break } }
      elseif ($clock.ElapsedMilliseconds -ge 300) { break }
    }
    $ended = $p.HasExited; Cut-Off; $null = $p.WaitForExit(10000); Start-Sleep -Milliseconds 300
    if (!$ended -and $p.ExitCode -ne 0) { $cut++ }
    $left = if (Test-Path $App) { (Get-ChildItem $App | ForEach-Object { "$($_.Name) $($_.Length)" }) -join ', ' } else { 'nothing' }
    Info "killed $moment ($($clock.ElapsedMilliseconds) ms, exit code $($p.ExitCode)). Left behind: $left"
    $code = Install $Setup; $start = if (Test-Path $Exe) { Check-Start } else { 'no program' }
    Is ($code -eq 0 -and (Is-New) -and $start -eq 0 -and (Entry-Version) -eq $version) "killed ${moment}: running it again completes the installation" "$code/$start"
    $code = Uninstall; Is ($code -eq 0 -and !(Test-Path $App) -and !(Test-Path $Entry)) "killed ${moment}: uninstalling then leaves nothing behind" "$code, left: $(Left-There)"
  }
  Is ($cut -gt 0) 'it was really ended before it was done' "$cut of 3 times"

  # The same during an update, for certain: another program holds a file, so the installer has to wait in the middle.
  if (!$last) { Skip 'killed during an update' 'the published installer could not be downloaded'; return }
  Clean; $code = Install $last; Is ($code -eq 0) 'the earlier version installs' $code; Save-Settings; $was = Hash-Of $Exe
  $held = [IO.File]::Open("$App\LICENSE.txt", 'Open', 'Read', 'None')
  try {
    $script:log = New-Log; $p = Start-It $Setup "/SILENT /NORESTART /LOG=`"$($script:log)`""; Start-Sleep 5; $waits = !$p.HasExited
    Cut-Off; $null = $p.WaitForExit(10000)
  } finally { $held.Dispose() }
  if ($waits) { Is ((Hash-Of $Exe) -eq $was -or (Is-New)) 'killed while it waited for a file that is in use: a whole program is still there, the earlier or the new one' } else { Info "the installer did not wait for the file in use, it ended with $($p.ExitCode)" }
  $code = Install $Setup; $start = Check-Start; Is ($code -eq 0 -and (Is-New) -and $start -eq 0) 'running it again completes the update' "$code/$start"
  Is ([IO.File]::ReadAllText("$Data\settings.txt") -match 'theme=light') 'the settings are still there'
  $code = Uninstall; Is ($code -eq 0 -and !(Test-Path $App) -and !(Test-Path $Entry)) 'uninstalling then leaves nothing behind' "$code, left: $(Left-There)"
}

Part 'a new program that fails its start check' {
  if (!$last) { Skip 'the way back after a failed start check' 'the published installer could not be downloaded'; return }
  $code = Install $last; $was = Hash-Of $Exe; Is ($code -eq 0) 'the earlier version installs' $code; Save-Settings
  # The finished installer holds a good program. So Windows is told to start a small stand-in for every PerfLimiter.exe: it refuses --check-start and accepts the rest.
  Add-Type -OutputAssembly "$Work\refuse.exe" -OutputType WindowsApplication -IgnoreWarnings -TypeDefinition @"
static class Refuse { static int Main(string[] a) {
  if (System.Array.IndexOf(a, "--check-start") < 0) return 0;
  System.IO.File.AppendAllText(@"$Work\asked.txt", "asked\n"); return 1; } }
"@
  New-Item $Ifeo -Force | Out-Null; Later { if (Test-Path $Ifeo) { Remove-Item $Ifeo -Recurse -Force } }
  New-ItemProperty $Ifeo Debugger -Value "$Work\refuse.exe" -Force | Out-Null
  $code = Install $Setup -Refused
  Remove-Item $Ifeo -Recurse -Force
  Is ([IO.File]::Exists("$Work\asked.txt")) 'the installer asks the new program whether it can start'
  Is ($code -ne 0) 'it does not call the update a success' $code
  Is ((Hash-Of $Exe) -eq $was) 'the earlier program is back' "version $((Get-Item -LiteralPath $Exe).VersionInfo.ProductVersion)"
  $before = Plan; Open-App '--tray'; Is (Wait-For { (Plan) -ne $before }) 'and it runs with its saved settings'
  Is ((Quit-App) -and (Plan) -eq $before) 'and ends in order'
  $code = Install $Setup; Is ($code -eq 0 -and (Is-New)) 'later the update succeeds' $code
}

foreach ($p in $Published) {
  Part "updating from the published $($p.Version)" {
    $first = $old[$p.Version]; if (!$first) { Skip "updating from $($p.Version)" 'its installer could not be downloaded'; return }
    $code = Install $first; Is ($code -eq 0 -and (Entry-Version) -eq $p.Version) 'the earlier version installs' $code
    $before = Plan; Save-Settings; Open-App '--tray'; $earlier = $script:running
    Is (Wait-For { (Plan) -ne $before }) 'and runs with its saved settings'
    $code = Install $Setup
    Is ($code -eq 0 -and $earlier.HasExited -and (Is-New)) 'the new version installs over it, after the old copy has ended' $code
    Is ((Wait-For { (Plan) -eq $before } 5)) 'the old copy put Windows back'
    Is ((Built-For $Exe) -eq $Want -and (Entry-Version) -eq $version) 'it is the right program, and Windows lists the new version' "$(Built-For $Exe) $(Entry-Version)"
    $twice = @(Get-ChildItem "$Current\Uninstall" | Where-Object { "$($_.GetValue('DisplayName'))" -like 'PerfLimiter*' }).Count; Is ($twice -eq 1) 'and lists it once' $twice
    $script:running = $null; Get-Process PerfLimiter -ErrorAction SilentlyContinue | ForEach-Object { Info "running after the update: process $($_.Id)" }
    Open-App '--tray'; Is (Wait-For { (Plan) -ne $before }) 'the new version uses the saved profile'
    Is ((Quit-App) -and (Plan) -eq $before) 'and ends in order'
    $kept = [IO.File]::ReadAllLines("$Data\settings.txt"); Is ($kept -contains 'profile=saver' -and $kept -contains 'theme=light' -and $kept -contains 'profile.keep=1') 'the settings are still there'
  }
}

Part 'an older version over a newer one' {
  $code = Install $Setup; Is ($code -eq 0) 'installs' $code
  # There is no newer release yet. A stand-in with version 99 takes its place, in the file and in the list of programs.
  Remove-Item -LiteralPath $Exe
  Add-Type -OutputAssembly $Exe -OutputType WindowsApplication -IgnoreWarnings -TypeDefinition @'
[assembly: System.Reflection.AssemblyVersion("99.0.0.0")] [assembly: System.Reflection.AssemblyFileVersion("99.0.0.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("99.0.0")] [assembly: System.Reflection.AssemblyProduct("PerfLimiter")]
static class Newer { static int Main() { return 0; } }
'@
  Set-ItemProperty $Entry DisplayVersion '99.0.0'; $newer = Hash-Of $Exe
  $code = Install $Setup -Refused
  $left = Hash-Of $Exe; $alone = $code -ne 0 -and "$code" -notlike 'still*' -and $left -eq $newer; $said = @(Read-Log | Where-Object { $_ -match '\b(newer|older|downgrade)\b' })
  # A word in the log is not enough: an installer that goes back has to finish, and leave a program that starts.
  $back = $code -eq 0 -and (Is-New) -and (Check-Start) -eq 0 -and $said.Count -gt 0
  Is ($alone -or $back) 'the newer version is left alone, or the installer says that it goes back to an older one and does it completely' $(if ($alone) { "left alone, exit code $code" } elseif ($back) { 'replaced, and the log says so' } else { "neither: exit code $code, file $left" })
  if ($said.Count) { Info "the log says: $($said[0])" } else { Info 'the log gives no reason' }
  if (!$last) { return }
  Clean; $null = Install $Setup; $code = Install $last
  Info "The published 0.3.0-preview.1 installer, run over this version, ended with $code and left version $((Get-Item -LiteralPath $Exe).VersionInfo.ProductVersion). It was made before this rule, so it cannot refuse."
  $code = Install $Setup; Is ($code -eq 0 -and (Is-New)) 'after that, this version can be put back' $code
}

Part 'too little space on the disk' {
  $script:letter = 'R', 'S', 'T', 'U', 'V', 'W' | Where-Object { ![IO.Directory]::Exists("${_}:\") } | Select-Object -First 1
  $script:vhd = "$Work\small.vhd"; $disk = "$($script:letter):\"
  [IO.File]::WriteAllText("$Work\attach.txt", "create vdisk file=`"$($script:vhd)`" maximum=200 type=fixed`r`nselect vdisk file=`"$($script:vhd)`"`r`nattach vdisk`r`ncreate partition primary`r`nformat fs=ntfs quick label=SMALL`r`nassign letter=$($script:letter)`r`n")
  Later {
    [IO.File]::WriteAllText("$Work\detach.txt", "select vdisk file=`"$($script:vhd)`"`r`ndetach vdisk`r`n")
    if ([IO.File]::Exists($script:vhd)) { Clean; $null = diskpart.exe /s "$Work\detach.txt"; Start-Sleep 1; [IO.File]::Delete($script:vhd) }
  }
  $told = @(diskpart.exe /s "$Work\attach.txt" | Where-Object { $_ })
  if (!(Wait-For { [IO.Directory]::Exists("$($script:letter):\") } 10)) { Skip 'too little space on the disk' "no small disk could be attached: $($told | Select-Object -Last 1)"; return }
  $script:filler = "${disk}filler.bin"
  function Fill-Disk { $room = (New-Object IO.DriveInfo $disk).AvailableFreeSpace - 200KB; $f = [IO.File]::Create($script:filler); try { $f.SetLength($room) } finally { $f.Dispose() }; Info "free on ${disk}: $([int]((New-Object IO.DriveInfo $disk).AvailableFreeSpace / 1KB)) KB" }
  $there = "${disk}PerfLimiter"; $program = "$there\PerfLimiter.exe"

  Fill-Disk; $code = Install $Setup "/DIR=`"$there`"" -Refused
  Is ($code -ne 0 -and "$code" -notlike 'still*') 'a first installation ends with an error, and does not hang' $code
  Is (![IO.File]::Exists($program) -and !(Test-Path $Entry)) 'and leaves no half program and no entry behind'
  [IO.File]::Delete($script:filler)

  if (!$last) { Skip 'too little space for an update' 'the published installer could not be downloaded'; return }
  $code = Install $last "/DIR=`"$there`""; $was = Hash-Of $program; Is ($code -eq 0 -and $was -ne 'no file') 'the earlier version installs on the small disk' $code
  Fill-Disk; $code = Install $Setup "/DIR=`"$there`"" -Refused
  Is ($code -ne 0 -and "$code" -notlike 'still*') 'an update without room ends with an error' $code
  Is ((Hash-Of $program) -eq $was) 'the earlier program is untouched'
  if ([IO.File]::Exists($program)) { Open-App '--tray' $program; Start-Sleep 3; Is (!$script:running.HasExited -and (Quit-App $program)) 'and still works' }
  [IO.File]::Delete($script:filler)
  $code = Install $Setup "/DIR=`"$there`""; Is ($code -eq 0 -and (Hash-Of $program) -eq $WantHash) 'with room again, the update succeeds' $code
}

Part 'an account without administrator rights, with and without a network' {
  # Not an English name: Latin with a diaeresis, Cyrillic, Chinese, and spaces
  $name = 'Zo' + [char]0xEB + ' ' + [char]0x0416 + [char]0x0443 + [char]0x043A + ' ' + [char]0x6D4B + [char]0x8BD5
  $account = @{ Name = $name; Password = ConvertTo-SecureString ([Guid]::NewGuid().ToString() + 'aA1!') -AsPlainText -Force }      # used once, never shown
  $user = New-LocalUser -Name $name -Password $account.Password -AccountNeverExpires
  $script:sid = $user.SID.Value
  Later {
    Get-Process -IncludeUserName -ErrorAction SilentlyContinue | Where-Object { $_.UserName -eq "$env:COMPUTERNAME\$((Get-LocalUser -SID $script:sid).Name)" } | Stop-Process -Force -ErrorAction SilentlyContinue
    for ($n = 0; $n -lt 15; $n++) {      # Windows lets go of a profile some seconds after its last program
      $theirs = Get-CimInstance Win32_UserProfile -Filter "SID='$($script:sid)'"; if (!$theirs) { break }
      try { $theirs | Remove-CimInstance } catch { Start-Sleep 2 }
    }
    Remove-LocalUser -SID $script:sid
  }
  Add-LocalGroupMember -SID 'S-1-5-32-545' -Member $user      # Users
  function As-Person([string]$stage) {
    $report = "$Work\logs\person-$stage.txt"
    $p = Start-It "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" "-NoProfile -ExecutionPolicy Bypass -File `"$Work\installer.ps1`" -DisposableMachine -Person $stage -Setup `"$Setup`" -Results `"$report`" -Want $Want -WantHash $WantHash" $account
    $code = Wait-End $p 240
    $lines = if ([IO.File]::Exists($report)) { @([IO.File]::ReadAllLines($report)) } else { @() }
    foreach ($line in $lines) {
      if ($line -eq 'end') { continue }
      Say $line
      if ($line -like '  ok *') { $script:good++ } elseif ($line -like '  FAIL *') { $script:bad += "(test account, $stage) " + $line.Substring(8) } elseif ($line -like '  SKIPPED *') { $script:skips += "(test account, $stage) " + $line.Substring(11) }
    }
    Is ($lines -contains 'end') "the test in the account ran to its end ($stage)" $code
  }
  As-Person 'online'

  # All of the account is cut off: the installer, the copy of itself it unpacks under a name that nobody knows before, and the program.
  $profiles = @(Get-NetFirewallProfile | Where-Object { "$($_.Enabled)" -ne 'True' } | ForEach-Object Name); $script:sleeping = $profiles
  Later { foreach ($r in $Rules) { Remove-NetFirewallRule -Name $r -ErrorAction SilentlyContinue }; foreach ($x in $script:sleeping) { Set-NetFirewallProfile -Name $x -Enabled False } }
  $home_ = (Get-CimInstance Win32_UserProfile -Filter "SID='$($script:sid)'").LocalPath
  New-NetFirewallRule -Name $Rules[0] -DisplayName $Rules[0] -Direction Outbound -Action Block -LocalUser "D:(A;;CC;;;$($script:sid))" | Out-Null
  New-NetFirewallRule -Name $Rules[1] -DisplayName $Rules[1] -Direction Outbound -Action Block -Program $Setup | Out-Null
  New-NetFirewallRule -Name $Rules[2] -DisplayName $Rules[2] -Direction Outbound -Action Block -Program "$home_\AppData\Local\Programs\PerfLimiter\PerfLimiter.exe" | Out-Null
  foreach ($x in $profiles) { Set-NetFirewallProfile -Name $x -Enabled True }
  As-Person 'offline'
}

Part 'scaling from 100 to 200 %' {
  $code = Install $Setup; Is ($code -eq 0) 'installs' $code
  try { $script:scale = [Pc]::Scale(); $script:mode = [Pc]::Mode(-1); $big = [Pc]::Largest() } catch { Skip 'scaling from 100 to 200 %' "it can't be set on this machine: $($_.Exception.InnerException.Message)"; return }
  # Last in, first out: the scaling first, as the small size may not offer the one that is set now; then the size.
  Later { if ($script:mode) { $null = [Pc]::Use($script:mode); Start-Sleep 2 } }; Later { [Pc]::SetScale($script:scale); Start-Sleep 2 }
  if ($big) { $null = [Pc]::Use($big); Start-Sleep 2 }      # a small screen offers little scaling
  $now = [Pc]::Mode(-1); $most = [Pc]::MostScale(); Info "the screen has $([Pc]::Wide($now)) x $([Pc]::High($now)) points, and Windows offers up to $most%"
  Add-Type -AssemblyName System.Drawing
  foreach ($percent in 100, 125, 150, 175, 200) {
    if ($percent -gt $most) { Skip "scaling $percent %" "Windows offers up to $most % on this screen"; continue }
    try { [Pc]::SetScale($percent) } catch { Skip "scaling $percent %" "Windows refused it: $($_.Exception.InnerException.Message)"; continue }
    Start-Sleep 2; if ([Pc]::Scale() -ne $percent) { Skip "scaling $percent %" 'Windows did not take it'; continue }
    Open-App ''; $opened = Has-Window; Start-Sleep 2; $script:running.Refresh(); $window = $script:running.MainWindowHandle
    $dpi = if ($opened) { [Pc]::GetDpiForWindow($window) } else { 0 }
    Is ($opened -and $dpi -eq 96 * $percent / 100) "at $percent % the window opens in that size" "$dpi dpi"
    if ($opened) { $r = [Pc]::Place($window); Info "window $($r[2] - $r[0]) x $($r[3] - $r[1]) at $($r[0]), $($r[1])" }
    try {
      $picture = New-Object Drawing.Bitmap ([Pc]::Wide($now)), ([Pc]::High($now)); $g = [Drawing.Graphics]::FromImage($picture)
      $g.CopyFromScreen(0, 0, 0, 0, $picture.Size); $picture.Save("$Evidence\scaling-$percent.png"); $g.Dispose(); $picture.Dispose()
    } catch { Info "no picture: $($_.Exception.Message)" }
    Is (Quit-App) "at $percent % it ends in order"
  }
}

Part 'uninstalling' {
  $before = Plan; $code = Install $Setup; Is ($code -eq 0) 'installs' $code
  Save-Settings; Open-App '--tray'; Is (Wait-For { (Plan) -ne $before }) 'runs, and has changed a Windows setting'
  if (!(Test-Path "$Current\Run")) { New-Item "$Current\Run" | Out-Null }
  New-ItemProperty "$Current\Run" PerfLimiter -Value "`"$Exe`" --tray" -Force | Out-Null
  $code = Uninstall
  Is ($code -eq 0 -and $script:running.HasExited -and (Plan) -eq $before) 'ends the running copy and puts Windows back' $code
  $run = Get-ItemProperty "$Current\Run"; $once = Get-ItemProperty "$Current\RunOnce" -ErrorAction SilentlyContinue
  $left = @($App, $Data, $Link, $Entry | Where-Object { Test-Path -LiteralPath $_ })
  Is (!$left.Count -and !$run.PerfLimiter -and !$once.'PerfLimiter.Restore') 'leaves no program, data, shortcut or start entry' ($left -join ', ')
}

Say 'not tested by this script'
Skip 'sleep and restart' 'either would end the test'
Skip 'several screens' 'only the first screen is used'
Skip 'real graphics cards, batteries, fans and controllers' 'this script does not look at them'
if ($env:GITHUB_ACTIONS) { Skip 'Windows 10 and 32-bit Windows' 'GitHub offers neither' }
Skip 'the SmartScreen warning about an unknown publisher' 'it appears only when a person opens a downloaded file'

Say 'the machine afterwards'
$installers = Get-ChildItem $env:TEMP -Directory -Filter 'is-*.tmp' -ErrorAction SilentlyContinue      # what the killed installers could not clean up
foreach ($x in $installers) { if (($machine['unpacked installers'] -split ', ') -notcontains $x.Name) { Remove-Item $x.FullName -Recurse -Force -ErrorAction SilentlyContinue } }
$after = Machine
foreach ($k in $machine.Keys) { Is ($after[$k] -eq $machine[$k]) "as before: $k" $(if ($after[$k] -ne $machine[$k]) { "$($machine[$k]) -> $($after[$k])" }) }
Copy-Item "$Work\logs\*" $Evidence -ErrorAction SilentlyContinue
Remove-Item $Work -Recurse -Force -ErrorAction SilentlyContinue; Is (!(Test-Path $Work)) 'the test folder is gone'

$sum = "$($os.Caption), ${Want}: $($script:good) passed, $($script:bad.Count) failed, $($script:skips.Count) skipped, $([int]$whole.Elapsed.TotalSeconds) s"
Say $sum
if ($env:GITHUB_STEP_SUMMARY) {
  $text = "### Installer: $sum`n" + (($script:bad | ForEach-Object { "- **FAIL** $_`n" }) -join '') + (($script:skips | ForEach-Object { "- SKIPPED $_`n" }) -join '')
  [IO.File]::AppendAllText($env:GITHUB_STEP_SUMMARY, $text, (New-Object Text.UTF8Encoding $false))
}
if ($script:bad.Count) { exit 1 }
exit 0
