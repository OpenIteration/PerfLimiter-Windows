# What PerfLimiter for Windows depends on

Everything, on one page: what has to be on your PC, what is optional, what is not needed, and what is only used to build and test it. The list is for 0.4.0-preview.3.

**In short:** a supported Windows already contains all it needs. So the installer bundles no runtime, downloads nothing and works without a network.

## Needed on your PC

| What | Where it comes from | Licence |
| --- | --- | --- |
| Windows 11, or on Intel and AMD also Windows 10 version 1903 (build 18362) and later, 64-bit | Your PC | Windows’ own |
| .NET Framework 4.8 or 4.8.1 | Part of Windows since Windows 10 version 1903. The interface (WPF), the tray icon (Windows Forms and System.Drawing) and reading JSON (System.Web.Extensions) are in it | Part of Windows |
| .NET Framework 4.8.1, only for the Arm64 program | Part of Windows 11 since version 22H2. Without it the installer takes the x64 program on Windows 11 on Arm, which runs through emulation. Windows 10 on Arm doesn’t contain it and can’t run the x64 program: there PerfLimiter can only work if somebody has installed 4.8.1, and that is untested | Part of Windows |

The installer reads the version of .NET Framework from the registry: release 528040 or higher is 4.8, and 533320 or higher is 4.8.1. If 4.8 is missing, or 4.8.1 on Windows 10 on Arm, it says so and changes nothing. For 4.8 the remedy is Windows Update, not a file from us.

These libraries of Windows are called directly. All of them are part of Windows:

| Library | What for |
| --- | --- |
| `kernel32.dll`, `ntdll.dll` | Limits for apps (job objects), processes, power requests |
| `powrprof.dll` | The power plan |
| `pdh.dll` | Windows’ performance counters: processor, graphics, energy meter |
| `dxgi.dll` | Names and memory of the graphics cards |
| `cfgmgr32.dll`, `hid.dll` | Finding devices, and reading a Corsair Commander PRO |
| `setupapi.dll` | Reading the battery |
| `advapi32.dll` | Whether an app runs as administrator |
| `wintrust.dll` | Whether the signature of a downloaded installer is valid, once PerfLimiter itself is signed |
| `user32.dll`, `gdi32.dll`, `dwmapi.dll` | Windows, icons, dark title bars |

The fonts Segoe UI, Segoe Fluent Icons or Segoe MDL2 Assets, and Consolas are used where Windows has them. None is shipped.

## Optional

| What | What for | Without it |
| --- | --- | --- |
| `nvml.dll`, which NVIDIA’s display driver installs | Power, target of each fan, and the power limit of an NVIDIA card | Those rows are missing. Everything else works |
| A network | Looking for updates: the daily look, off until you switch it on, and **Check now**, when you press it. Both ask `api.github.com`. A download that you start comes from `github.com`, `objects.githubusercontent.com` or `release-assets.githubusercontent.com` | Everything else works |

PerfLimiter’s own calls load these libraries and `nvml.dll` from Windows’ System32 folder only, never from the folder of the program or of a document.

## Not needed

| What | Why not |
| --- | --- |
| .NET Desktop Runtime 6, 8 or later | The program is built for .NET Framework 4.8, which Windows already has |
| Visual C++ Redistributable | There is no C++ code in it |
| WebView2 | No page is shown inside the app. Links open in your browser |
| Old DirectX packages | WPF and `dxgi.dll` use what Windows has |
| Media Feature Pack or codecs | The app plays no film and no music |
| A driver or a service | None is installed, and that is why some temperatures are missing. See [compatibility](COMPATIBILITY.md) |
| NuGet packages and other people’s code in the app | There are none |

## Why nothing is bundled

- **It would never be used.** Every Windows in the first row above has .NET Framework 4.8. Only Windows 10 on Arm would need more, and it is untested. An installer for it would only make the download larger.
- **It would grow old.** Windows Update keeps the copy in Windows safe. A copy in our installer would stay as it is.
- **It would need more rights.** A shared runtime is installed for the whole PC, by an administrator. PerfLimiter is installed for one person, without them.

## Inside the download

| Part | Whose | Licence |
| --- | --- | --- |
| `PerfLimiter.exe`, with the list `data/tools.json` inside | This project | [MIT](../LICENSE) |
| In `PerfLimiter-Setup.exe` and as `unins000.exe`: the setup and uninstall program that [Inno Setup](https://jrsoftware.org/isinfo.php) 6 adds to every installer it makes. Copyright Jordan Russell and Martijn Laan | The Inno Setup project | [Inno Setup License](https://jrsoftware.org/files/is/license.txt): free, also for commercial use |
| `LICENSE`, and in the ZIPs `README.md` | This project | MIT |

The installer is made with Inno Setup. It is the only code from others in a download, and it is not part of the app itself.

## Only for building and testing

None of this reaches your PC.

| Tool | What for | Licence |
| --- | --- | --- |
| [.NET SDK](https://dotnet.microsoft.com/download) 9 or later | Compiles the app and its checks | MIT, with parts under Microsoft’s own terms |
| Microsoft’s reference assemblies for .NET Framework 4.8. The SDK may fetch them from nuget.org by itself (`Microsoft.NETFramework.ReferenceAssemblies`) | They describe .NET Framework to the compiler. They are not copied into the app | [Microsoft’s](https://github.com/Microsoft/dotnet/blob/master/LICENSE) |
| Inno Setup 6 | `check.ps1 -Package`: makes the installer | Inno Setup License |
| PowerShell, Git | `build.ps1`, `check.ps1`, and building the earlier version for the upgrade check | MIT, GPL 2 |
| GitHub Actions and its machines | Runs all checks and publishes releases | GitHub’s terms; its actions are MIT |
| Python 3, Node.js | The checks of releases and website | PSF, MIT |
| Playwright and Chrome | `tests/site.mjs`, started by hand | Apache 2.0, Google’s terms |

The website contains [three.js](https://threejs.org) for its 3D picture, under the [MIT license](../site/assets/scene/THREE-LICENSE.txt). It loads nothing from other sites.

## Checking this list

`git grep DllImport src` shows every library that is called, and `PerfLimiter.csproj` with `Common.props` shows every reference. Neither contains a package. A change that adds a dependency has to add its row here.
