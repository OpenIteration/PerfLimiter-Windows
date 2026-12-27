# PerfLimiter for Windows

See what your PC is doing, limit one app or the whole processor, and put everything back with one click. Free, open source, nothing else to install. It lives next to the clock, where a small panel shows what is changed and lets you end each thing by itself.

**Version 0.4.0-preview.2 is an unsigned preview.** Its automated tests run on virtual machines only, and its files are published only after a run of exactly the published commit in which no test failed: [that run](https://github.com/OpenIteration/PerfLimiter-Windows/actions/workflows/windows.yml?query=branch%3Av0.4.0-preview.2), and [what it covers](https://github.com/OpenIteration/PerfLimiter-Windows/blob/main/docs/TESTING.md#results-for-040-preview2). It has not been tried on Windows 10 or on any physical PC yet, so no real NVIDIA card, battery, sleep or fan controller was tested. [What is tested and what isn’t](docs/COMPATIBILITY.md) · [What is new](CHANGELOG.md)

[Download](https://github.com/OpenIteration/PerfLimiter-Windows/releases) · [Website](https://openiteration.github.io/PerfLimiter-Windows/) · [Test it on your PC in 10 minutes](docs/TESTING.md#test-it-on-your-pc-in-10-minutes) · [Report a problem](https://github.com/OpenIteration/PerfLimiter-Windows/issues/new)

![The Overview on a virtual Windows 11 PC. The profile Quiet and a 10% limit for an example task are on. Below stands what goes back if the app is released, and what stays.](docs/images/overview.png)

This is the Windows app. The [Mac app](https://github.com/OpenIteration/PerfLimiter) is a separate program in its own repository, with its own code, builds and releases.

## What it does

- **Watch:** CPU use and speed, graphics load and video memory, memory, battery. Temperature, power and fan speed where the PC reports them. Graphs for two minutes or one hour.
- **Replay:** look back through the past hour on one time axis. Move the time cursor, step between events, pin two moments, or read the same as a table. “What changed?” compares a span with the time just before it. It never changes a setting and never claims a cause.
- **Limit one app:** a share from 5 to 95% for all processes of the app together. For 15 minutes, while it runs, or every time the app is opened.
- **Limit the whole processor:** the maximum processor state of Windows, and processor boost on or off. “Check the effect” measures the difference on your PC.
- **Profiles:** Balanced, Gaming, Local AI, Quiet, Power saving.
- **Goals:** set the PC up for local AI, a build, gaming, quiet, a video export or a battery deadline, for as long as you need it. You see every change, its cost and its end before it starts. When the goal ends, only what it changed goes back.
- **Compare runs:** on the page Local AI, open your own measurements and see which GPU target kept the speed you need with the least chip power. It only reads: no model is started and no setting is changed. [How to measure and use it](docs/compare-runs.md).
- **NVIDIA power limit:** lower only, never above the limit the card had before. Off until you allow experimental controls, because it has only been tested with a simulated card.
- **Cooling & power:** what your PC reports about fans, controllers, graphics cards, sensors and power, device by device, and the official tool for what PerfLimiter can’t do.
- **Battery:** health, charging power and capacity, if the battery reports them.
- **This PC:** a list of what works on this computer, and the reason if something doesn’t.
- **Search with Ctrl+K:** type a word and go to the page, the control or the running app.

It never overclocks, controls no fans yet, sets no charge limit and installs no driver. Fans and charge limits work differently for every maker, so the app names the tool that fits.

## Install

Windows 11, or on Intel and AMD also Windows 10 version 1903 and later, 64-bit. Nothing else is needed there: [no runtime, no driver, no download during the installation](docs/DEPENDENCIES.md). Windows 10 on Arm can only work if .NET Framework 4.8.1 has been installed, and is untested.

| File | For |
| --- | --- |
| **`PerfLimiter-Setup.exe`** | Everybody. One installer for Intel, AMD and Arm PCs; it picks the right program by itself |
| `PerfLimiter-Windows-0.4.0-preview.2-x64.zip` | The program without an installer, for Intel and AMD |
| `PerfLimiter-Windows-0.4.0-preview.2-arm64.zip` | The program without an installer, for Windows 11 on Arm with .NET Framework 4.8.1 |

- **Installer:** open it and follow it. It installs for you only, needs no administrator rights and works without a network. It also updates 0.2.0-preview.3 and 0.3.0-preview.1 and keeps your settings. Uninstall it in Windows Settings. That also deletes your settings and saved rules in `%LOCALAPPDATA%\PerfLimiter`, which a portable copy uses too. Copy that folder first if you want to keep them.
- **Portable:** extract the ZIP inside your own user folder, for example in Downloads, and open `PerfLimiter.exe`. In a folder directly on a drive, other accounts of the PC can usually change the files. To update it, choose **Quit** first, then put the new `PerfLimiter.exe` where the old one is. Your settings stay.
- **Removing the portable copy:** if **Release everything** isn’t greyed out, press it and wait for “Everything is back to normal.” If you get a different message, don’t delete anything yet: the settings folder holds the values to go back to. Then switch off “Start with Windows” in Settings if it is on, quit, and delete the files you extracted. To remove your settings and saved rules too, delete the folder `%LOCALAPPDATA%\PerfLimiter`. An installed PerfLimiter uses the same folder.

32-bit Windows and Windows before version 1903 are not supported. The installer says so and changes nothing.

### If Windows warns you

The files have no publisher signature, because a certificate costs money. So Windows can’t tell you who made them, and SmartScreen may show “Windows protected your PC” with an unknown publisher. The warning is right to appear. Your browser may hold the download back even earlier and say that the file isn’t commonly downloaded. You can keep it to check it, but don’t open it before that. Leave your protections on, the browser’s too.

Check the file first. In PowerShell, in the folder of the download:

```powershell
Get-FileHash .\PerfLimiter-Setup.exe
```

Compare the result with the `.sha256` file next to the download on the releases page. Open that one with Notepad and take the 64 characters before the file name. Capital and small letters don’t matter. If they are the same, you have the file that was published there. It doesn’t show who built it. If they differ, delete the file.

If you then decide to trust it, **More info** in the warning shows a button to run this one file. Some PCs don’t offer that, for example with Smart App Control or on a PC that a company manages. This preview then doesn’t run there. Please don’t switch a protection off for it.

## How it puts things back

| What | How | When it ends |
| --- | --- | --- |
| Limit for one app | [Windows job object](https://learn.microsoft.com/windows/win32/api/winnt/ns-winnt-jobobject_cpu_rate_control_information) | Release, quit, or the app closes |
| Profiles, whole processor | Windows power plan | Release or quit |
| Goals | Windows power plan, and keep awake if the goal asks for it | Stop this goal, its end time, release or quit |
| Keep awake (Local AI) | Windows power request | Release, quit, or a crash |
| NVIDIA power limit | NVIDIA’s driver library, in a separate administrator process | Release, quit, or a crash |

The original values are written to disk before the first change. While anything is changed, a second small process waits. If PerfLimiter crashes, it puts everything back. If both are gone, for example after a power cut, Windows restores the power plan at your next sign-in. A setting that you or another program changed in the meantime is left alone.

The power plan belongs to the whole PC. If two people are signed in at the same time, only one PerfLimiter can change it: the other one says so and changes nothing until the first has released it.

Windows keeps an app in its job until the app closes. After a release the job has no limit and no effect.

One case can’t be undone from outside: if PerfLimiter and its second process are both ended while a limited app goes on running, that app may keep its limit until you close it. PerfLimiter names the app at its next start and sets no new limit on it before it was opened again.

## Privacy

No account, no tracking. The only network use is looking for updates and downloading them. The daily look is off until you switch it on; it then asks GitHub for the public list of versions once a day while PerfLimiter runs, again an hour later if that failed, and again after a restart if a newer version was found that day. **Check now** asks once, when you press it. If you used the installer, a new version is downloaded only after you press the button for it, from GitHub only, and its checksums have to match before it can be opened. That shows it is the file published in the project’s GitHub release, not who built it. A portable copy only opens the link to the new ZIP in your browser: [check that file yourself](#if-windows-warns-you). Nothing is installed silently. Settings are in `%LOCALAPPDATA%\PerfLimiter`.

## Build

You need Windows and the [.NET SDK](https://dotnet.microsoft.com/download) 9 or later. [Everything it depends on](docs/DEPENDENCIES.md) is on one page.

```powershell
.\build.ps1            # out\x64, out\arm64 and out\x86, and out\PerfLimiter.exe, which is the x64 one
.\build.ps1 -Only x64  # one of them
.\check.ps1            # all tests: some minutes, with the processor fully loaded at times and the power plan changed for some seconds
.\check.ps1 -Package   # also the ZIPs, the installer (Inno Setup 6) and the checksums. Removes a PerfLimiter installed on this PC with its settings, so it stops if there is one.
```

The x86 build is only built and tested, not published: there is no 32-bit Windows to test it on.

The checks run in an ordinary PowerShell and in one opened as administrator. Without administrator rights, two parts are printed as `SKIPPED`: what keeps the PC awake, and the refusal of an app that runs as administrator.

PerfLimiter is free and open source. If it helps you, you can [buy the developer a beer](https://openiteration.github.io/PerfLimiter/#support). It is optional and unlocks nothing.

[What is new](CHANGELOG.md) · [All features](docs/FEATURES.md) · [How it is tested](docs/TESTING.md) · [Dependencies](docs/DEPENDENCIES.md) · [Website source](site) · [MIT license](LICENSE)
