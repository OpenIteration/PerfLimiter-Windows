# Features of PerfLimiter for Windows

One row for each thing a person can do or see. It is here so that no change drops one by accident: whoever changes a feature runs its test, and corrects its row.

**Evidence**

- **VM**: its check passed on 26 December 2026 in the first build of the code after 0.2.0-preview.3, on a virtual machine with Windows Server 2025. That run had 417 passed and 4 failed checks. Code corrected after it has not run yet.
- **VM, preview.3**: its check passed in [0.2.0-preview.3](https://github.com/OpenIteration/PerfLimiter-Windows/actions/runs/51242711938) on Windows 11, Windows Server 2025 and Windows Server 2022, all virtual. The newer run ended before it.
- **Simulated**: only the logic ran, with described or made-up devices.
- **Untested**: nobody has seen it work.

No row has evidence from a physical PC. [How it is tested](TESTING.md) and the [compatibility list](COMPATIBILITY.md) have the details.

**State** is about the newest run only:

- *Works*: every check named in the row passed there. A part that no check covers is named under Evidence.
- *Check waits*: it is in the app, but a check named in the row failed there, ended before its turn, or was written or changed since, or the feature itself was. A pass in preview.3 is not enough. “No check” means that nobody has written one.
- *Locked*: it can't be used in this version.

Files are in `src`, tests in `tests`. Settings are plain text files in `%LOCALAPPDATA%\PerfLimiter`. “Any PC” means Windows 11, or Windows 10 1903 and later, 64-bit.

## Controls

| Feature | Where | Code | Stored in | Devices | Test | Evidence | State |
| --- | --- | --- | --- | --- | --- | --- | --- |
| CPU limit for an app, all its processes, several apps at once | Apps, choose an app, **Limit CPU** | `Engine.cs`, `RateJob.cs`, `Ui/MainWindow.cs` | Until the app ends; `limited.txt` for recovery | Any PC. Not for apps that run as administrator | `limits`, `nested`, `ui` | VM; the button itself VM, preview.3 | Check waits |
| Limit that ends after 15 minutes | Apps, **How long** | `Engine.cs` | Not kept | Any PC | `limits` | VM; the choice in the window has no check | Works |
| Saved rule | Apps, **Every time this app runs** | `Engine.cs` | `settings.txt`, `app=` | Any PC | `limits`, `again`, `ui` | VM; chosen before the limit, and the words under the switch: untested | Check waits |
| Release one app, the saved rule stays | Apps, **Release** | `Engine.cs` | `released.txt` | Any PC | `limits`, `again` | VM; the button has no check | Check waits |
| Release everything | Overview, small panel, menu of the tray icon | `Engine.cs`, `Ui/Shell.cs` | `released.txt`: rules released by hand | Any PC | `limits`, `power`, `restart`, `again` | VM; across a restart three checks failed, corrected since; for an app closed a moment before: untested | Check waits |
| Forget a saved rule, the memory alert stays | Apps, **Forget the saved rule** | `Engine.cs` | `settings.txt` | Any PC | `limits`, `ui` | VM; the button untested | Check waits |
| Memory alert, at most every 10 minutes | Apps, **Memory alert** | `Engine.cs` | `settings.txt`, `app=`, only after **Every time this app runs** was on for that app; otherwise until PerfLimiter quits | Any PC | `limits`, `logic`, `again` | VM; kept apart from the saved limit: untested | Check waits |
| Snooze a memory alert for 1 hour | Apps, **Snooze for 1 hour** | `Engine.cs` | Not kept | Any PC | `limits` | VM; the button has no check | Works |
| Profiles: Balanced, Gaming, Local AI, Quiet, Power saving | Performance | `Engine.cs`, `PowerPlan.cs` | `restore.txt`: the values before | Any PC whose power plan has these settings | `power`, `ui` | VM; the cards VM, preview.3. Effect on speed and heat untested | Check waits |
| Maximum processor state and boost of your own | Performance, **Apply** | `PowerPlan.cs` | `restore.txt` | As above | `power` | VM; the page's **Apply** has no check | Works |
| Check the effect: about seven seconds of load, with and without the setting | Performance, **Check the effect** | `Engine.cs` | Not kept | As above | `power`, `logic` | VM; virtual machines hide most of the effect. A check that has to stop says why: untested | Check waits |
| Keep the PC awake: until released, 1 or 4 hours | Performance, with Local AI | `Engine.cs`, `PowerPlan.cs` | `settings.txt`, `awake.minutes` | Any PC | `power`, `logic` | VM: Windows lists the request. The times are simulated | Works |
| Typed number beside each slider | Apps, Performance | `Ui/Theme.cs` | – | Any PC | `hardware`, `ui` | VM for the rule; the box untested | Check waits |
| NVIDIA power limit, only lower than before | Performance, **Allow this experimental control** | `GpuAgent.cs`, `Gpus.cs` | `settings.txt`, `gpu.experimental` | NVIDIA cards whose driver allows it; asks for administrator rights | `logic`, `wake`, `again` | Simulated | Check waits |
| Faster fan for up to 15 minutes | Cooling & power | `Commander.cs` | `cooling.txt`: the setting before | Corsair Commander PRO | `hardware` | Simulated | Locked |
| Restore automatic cooling | Cooling & power, menu of the tray icon | `Commander.cs`, `Engine.cs` | `cooling.txt` | As above | `hardware` | Simulated | Works |

## Readings

| Feature | Where | Code | Stored in | Devices | Test | Evidence | State |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Processor use, speed and power | Overview | `Engine.cs`, `Counters.cs` | Not kept | Any PC; power only where Windows reports a meter | `logic`, `leaks` | VM for use; power untested | Works |
| Memory in use | Overview, Apps | `Engine.cs`, `Processes.cs` | Not kept | Any PC | `limits`, `leaks` | VM | Works |
| Graphics load, video memory, temperature | Overview | `Gpus.cs`, `Counters.cs` | Not kept | What the display driver reports | `logic`, `hardware` | Simulated | Check waits |
| Two temperatures, each naming its sensor; a firmware zone is never called the processor | Overview | `Hardware.cs`, `Engine.cs` | Not kept | Where a sensor exists | `hardware`, `leaks`, `ui` | Simulated; on the page untested | Check waits |
| Graphs of two minutes and one hour, with gaps and marks | Overview | `Ui/Graph.cs`, `Engine.cs` | Not kept | Any PC | `logic` | VM | Works |
| Last effect check, before and after | Overview | `Engine.cs`, `Ui/MainWindow.cs` | Not kept | Any PC | `power`, `logic`, `ui` | VM; the card untested | Check waits |
| Search for an app, and sort by CPU, memory or name | Apps, **Search**, **Sort by** | `Ui/MainWindow.cs` | Until PerfLimiter quits | Any PC | No check | Untested | Check waits |
| Apps with their processes, use and memory | Apps | `Processes.cs` | Not kept | Any PC | `limits`, `ui` | VM | Works |
| What Windows has now, and what was asked for but is not in force | Performance | `PowerPlan.cs`, `Engine.cs` | – | Any PC | `logic`, `ui` | Simulated; on the page untested | Check waits |
| Will a local AI model fit in video memory | Performance, **Estimate** | `Gpus.cs` | Nothing is kept | Cards with memory of their own | `hardware` | Simulated: arithmetic only | Works |
| Fans, controllers, cards and sensors, with who runs each one and the official tool | Cooling & power, **Scan my PC** | `Hardware.cs`, `../data/tools.json` | – | 78 USB controllers by number | `hardware`, `ui` | The scan VM; every device simulated | Works |
| Read a controller once | Cooling & power, **Read this controller** | `Commander.cs` | Not kept | Corsair Commander PRO | `hardware` | Simulated | Check waits |
| Find a device, pin it to the top | Cooling & power | `Hardware.cs`, `Ui/MainWindow.cs` | `settings.txt`, `pinned` | Any PC | `hardware`, `again`, `ui` | VM for the rules; on the page the check failed, corrected since | Check waits |
| Compare with the BIOS, fans on a power cable only, checklist | Cooling & power | `Hardware.cs` | `settings.txt`, `bios` and `powered` | Any PC | `hardware`, `ui` | VM, with a described PC | Works |
| The board maker’s support page | Cooling & power, **Board maker’s support page** | `Hardware.cs`, `Ui/MainWindow.cs` | – | Boards of a maker on the reviewed list, `../data/tools.json` | `hardware` | Simulated: the address. The button has no check | Works |
| Battery: charge, power, health, cycles, several packs | Battery | `Battery.cs` | Not kept | Laptops | `logic` | Simulated | Check waits |
| Reminder at 80% | Battery, **Remind me at 80%** | `Battery.cs` | `settings.txt`, `charge.remind` | Laptops | `logic` | Simulated | Check waits |
| What works on this PC, and why something doesn't | This PC | `Report.cs` | – | Any PC | `leaks`, `ui` | VM; the reasons on the page untested | Check waits |
| Compatibility report without names, serial numbers or paths: show, copy, save | This PC, or `PerfLimiter.exe --report FILE` | `Report.cs`, `Program.cs` | A file you choose | Any PC | `leaks`, `ui`, `check.ps1` | VM; the buttons untested | Check waits |

## Running, recovery and installation

| Feature | Where | Code | Stored in | Devices | Test | Evidence | State |
| --- | --- | --- | --- | --- | --- | --- | --- |
| A device that is plugged in or removed is noticed: the open page looks again | By itself | `Ui/Shell.cs`, `Ui/MainWindow.cs`, `Engine.cs` | – | Any PC | `ui` | Untested: the check sends Windows’ message with only the tray open, and has not run yet. With the window open: no check | Check waits |
| Main window with seven pages | Tray icon, double-click | `Ui/MainWindow.cs` | – | Any PC | `ui` | VM; in its smallest size VM, preview.3 | Check waits |
| Small panel by the clock | Tray icon, click; **Quick panel** in its menu for the keyboard | `Ui/Shell.cs` | – | Any PC | `logic`, `ui` | VM for its place; the panel VM, preview.3 | Check waits |
| Tray icon with a dot while something is changed | Beside the clock | `Ui/Shell.cs` | `settings.txt`, `told.tray` | Any PC | `check.ps1` | VM for the running icon; the dot has no check | Works |
| CPU and memory in the icon’s tooltip, and whether settings are changed | Mouse over the tray icon | `Ui/Shell.cs` | – | Any PC | No check | Untested | Check waits |
| Start in the tray, without a window | `PerfLimiter.exe --tray`; Start with Windows uses it | `Program.cs`, `System.cs` | – | Any PC | `check.ps1` | VM | Works |
| Close to the tray, or quit with the window | Settings, **Quit when the window is closed** | `Ui/Shell.cs` | `settings.txt`, `close.quits` | Any PC | `ui` | Closing to the tray VM, preview.3; quitting with the window has no check | Check waits |
| Dark, light, as Windows, and high contrast | Settings, **Appearance** | `Ui/Theme.cs` | `settings.txt`, `theme` | Any PC | `ui` | VM; a real high contrast theme untested | Works |
| Names for screen readers, all pages by keyboard | Everywhere | `Ui/Theme.cs`, `Ui/MainWindow.cs` | – | Any PC | `ui` | VM for the names; a whole visit by keyboard and a real screen reader untested | Works |
| Only one copy runs; a second start opens the first | Start | `Program.cs` | – | Any PC | `check.ps1` | VM | Works |
| Everything goes back when PerfLimiter quits or Windows signs out | Tray icon, **Quit**; `--quit` | `Engine.cs`, `Ui/Shell.cs` | `restore.txt` | Any PC | `power`, `again`, `check.ps1` | VM; with a limit Windows refuses to take off untested | Check waits |
| Everything goes back after a crash | By itself: a second process while something is changed | `Guard.cs` | `restore.txt`, `limited.txt`, `cooling.txt` | Any PC | `limits`, `power`, `lost`, `leftover`, `check.ps1` | VM; fans simulated | Works |
| The power plan goes back after a power cut | By itself at the next sign-in; `--restore` | `PowerPlan.cs` | `restore.txt`, an entry in RunOnce | Any PC | `power` | VM: both processes ended, no real restart | Works |
| A change by somebody else stays | By itself | `PowerPlan.cs` | `restore.txt` | Any PC | `power` | VM | Works |
| Another Windows account waits its turn | By itself | `PowerPlan.cs` | – | Any PC | `power` | VM: a second copy stands in for the account | Works |
| A message after sleep when something was lost | By itself | `Engine.cs`, `Ui/Shell.cs` | – | Any PC | `wake` | VM: called directly. No real sleep | Works |
| Start with Windows | Settings | `System.cs` | An entry in Run | Any PC | `logic` | VM | Works |
| Use the last profile again at the start | Settings | `Engine.cs` | `settings.txt`, `profile.keep` | Any PC | `check.ps1` | VM | Works |
| Update check, off until switched on, downloads nothing | Settings | `System.cs`, `Ui/Shell.cs` | `settings.txt`, `updates` | Needs a network | `logic`, `ui` | VM | Works |
| Release notes of this version | Settings, **Release notes** | `Ui/MainWindow.cs` | – | Opens the browser | No check | Untested | Check waits |
| Release channel, and how to check a download | Settings, **Release channel** | `System.cs`, `Ui/MainWindow.cs` | – | Any PC | `logic` | VM for the words | Works |
| Source code, and a way to report a problem | Settings, **Source code**, **Report a problem** | `Ui/MainWindow.cs` | – | Opens the browser | No check | Untested | Check waits |
| Works without a network, an account or a driver | Everywhere | – | – | Any PC | `ui` | VM | Works |
| Settings of an earlier version are kept, unknown lines too | By itself | `Data.cs` | `settings.txt` | Any PC | `logic`, `check.ps1` | VM, over 0.2.0-preview.3 | Works |
| Installer for one person, update over a running copy, uninstall | `…-x64-Setup.exe` | `../installer/PerfLimiter.iss` | The person's own programs folder | Any PC | `check.ps1` | VM; its question when settings can't be put back untested | Works |
| Portable ZIP, the same program | `…-x64.zip` | `../check.ps1` | – | Any PC | `check.ps1` | VM | Works |
| Checksums, and preview or stable releases | The releases page | `../scripts/release.py`, `../.github/workflows/windows.yml` | – | – | `release.py` | Made-up releases and a stand-in for GitHub's program | Works |
| Website: tour, tool finder, downloads | [openiteration.github.io/PerfLimiter-Windows](https://openiteration.github.io/PerfLimiter-Windows/) | `../site`, `../data` | Nothing is kept | Any browser | `site.mjs`, `pages.mjs`, `timeline.mjs` | The checks without a browser passed on 26 December 2026. `site.mjs` needs Chrome and is started by hand | Works |
