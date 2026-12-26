# PerfLimiter for Windows

See what your PC is doing, limit one app or the whole processor, and put everything back with one click. Free, open source, one small file. It lives next to the clock.

**Version 0.2.0-preview.3 is an unsigned preview.** It passed its automated tests on virtual machines with Windows 11, Windows Server 2025 and Windows Server 2022. It has not been tried on Windows 10 or on physical PCs yet. [What is tested and what isn’t](docs/COMPATIBILITY.md).

[Download](https://github.com/OpenIteration/PerfLimiter-Windows/releases/tag/v0.2.0-preview.3) · [Website](https://openiteration.github.io/PerfLimiter-Windows/) · [Report a problem](https://github.com/OpenIteration/PerfLimiter-Windows/issues/new)

![The overview on Windows 11](docs/images/overview.png)

This is the Windows app. The [Mac app](https://github.com/OpenIteration/PerfLimiter) is a separate program in its own repository, with its own code, builds and releases.

## What it does

- **Watch:** CPU use and speed, graphics load and video memory, memory, battery. Temperature, power and fan speed where the PC reports them. Graphs for two minutes or one hour.
- **Limit one app:** a share from 5 to 95% for all processes of the app together. For 15 minutes, while it runs, or every time the app is opened.
- **Limit the whole processor:** the maximum processor state of Windows, and processor boost on or off. “Check the effect” measures the difference on your PC.
- **Profiles:** Balanced, Gaming, Local AI, Quiet, Power saving.
- **NVIDIA power limit:** lower only, never above the limit the card had before. Off until you allow experimental controls, because it has only been tested with a simulated card.
- **Cooling & power:** what your PC reports about fans, controllers, graphics cards, sensors and power, device by device, and the official tool for what PerfLimiter can’t do.
- **Battery:** health, charging power and capacity, if the battery reports them.
- **This PC:** a list of what works on this computer, and the reason if something doesn’t.

It never overclocks, controls no fans yet, sets no charge limit and installs no driver. Fans and charge limits work differently for every maker, so the app names the tool that fits.

## Install

Windows 11, or Windows 10 version 1903 and later, 64-bit Intel or AMD. Nothing else is needed.

- **Installer:** `PerfLimiter-Windows-0.2.0-preview.3-x64-Setup.exe` installs for you only and needs no administrator rights. Uninstall it in Windows Settings.
- **Portable:** extract `PerfLimiter-Windows-0.2.0-preview.3-x64.zip` and open `PerfLimiter.exe`. To remove it, switch off “Start with Windows” in Settings if it is on, quit, then delete the file and the folder `%LOCALAPPDATA%\PerfLimiter`.

The files have no publisher signature, because a certificate costs money. SmartScreen may warn you. Leave your Windows protections on. Check the download in PowerShell and compare the result with the `.sha256` file next to it:

```powershell
Get-FileHash .\PerfLimiter-Windows-0.2.0-preview.3-x64-Setup.exe
```

## How it puts things back

| What | How | When it ends |
| --- | --- | --- |
| Limit for one app | [Windows job object](https://learn.microsoft.com/windows/win32/api/winnt/ns-winnt-jobobject_cpu_rate_control_information) | Release, quit, or the app closes |
| Profiles, whole processor | Windows power plan | Release or quit |
| Keep awake (Local AI) | Windows power request | Release, quit, or a crash |
| NVIDIA power limit | NVIDIA’s driver library, in a separate administrator process | Release, quit, or a crash |

The original values are written to disk before the first change. While anything is changed, a second small process waits. If PerfLimiter crashes, it puts everything back. If both are gone, for example after a power cut, Windows restores the power plan at your next sign-in. A setting that you or another program changed in the meantime is left alone.

The power plan belongs to the whole PC. If two people are signed in at the same time, only one PerfLimiter can change it: the other one says so and changes nothing until the first has released it.

Windows keeps an app in its job until the app closes. After a release the job has no limit and no effect.

One case can’t be undone from outside: if PerfLimiter and its second process are both ended while a limited app goes on running, that app may keep its limit until you close it. PerfLimiter names the app at its next start and sets no new limit on it before it was opened again.

## Privacy

No account, no tracking. The only network request is the update check. It is off until you switch it on, asks GitHub for the public list of versions once a day, and downloads nothing. Settings are in `%LOCALAPPDATA%\PerfLimiter`.

## Build

You need Windows and the [.NET SDK](https://dotnet.microsoft.com/download) 8 or later. There are no other dependencies.

```powershell
.\build.ps1            # out\PerfLimiter.exe
.\check.ps1            # all tests: about a minute of load, and the power plan changes for some seconds
.\check.ps1 -Package   # also the ZIP, the installer (Inno Setup 6) and the checksums. Installs and uninstalls PerfLimiter.
```

The checks run in an ordinary PowerShell and in one opened as administrator. Without administrator rights, two parts are printed as `SKIPPED`: what keeps the PC awake, and the refusal of an app that runs as administrator.

PerfLimiter is free and open source. If it helps you, you can [buy the developer a beer](https://openiteration.github.io/PerfLimiter/#support). It is optional and unlocks nothing.

[How it is tested](docs/TESTING.md) · [Website source](site) · [MIT license](LICENSE)
