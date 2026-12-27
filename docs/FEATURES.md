# Features of PerfLimiter for Windows

One row for each thing a person can do or see. It is here so that no change drops one by accident: whoever changes a feature runs its test, and corrects its row.

**Evidence**

- **VM**: its check passed on 26 December 2026 in [the last run of 0.3.0-preview.1 that passed as a whole](https://github.com/OpenIteration/PerfLimiter-Windows/actions/runs/52036947093), on Windows 11, Windows Server 2025 and Windows Server 2022, all virtual.
- **0.4.0**: new or changed in 0.4.0-preview.4. Its check passed on 27 December 2026 in [the run that published it](https://github.com/OpenIteration/PerfLimiter-Windows/actions/runs/52094383241). [Its results](TESTING.md#results-for-040-preview4) stand in one place, not here.
- **Simulated**: only the logic ran, with described or made-up devices.
- **Untested**: nobody has seen it work.

No row has evidence from a physical PC. [How it is tested](TESTING.md) and the [compatibility list](COMPATIBILITY.md) have the details.

**State** is about those two runs. Two checks of the small panel were not reached there on Windows 11; its row says so.

- *Works*: every check named in the row passed there. A part that no check covers is named under Evidence.
- *Simulation only*: every check named in the row passed there, but with described or made-up devices. Nobody has seen it with a real one.
- *No check*: it is in the app, and nobody has written a check for it.
- *Check waits*: a check named in the row failed there, or the feature is new or was changed since.
- *Locked*: it can't be used in this version.

Files are in `src`, tests in `tests`. Settings are plain text files in `%LOCALAPPDATA%\PerfLimiter`. “Any PC” means Windows 11 on Intel, AMD or Arm, or Windows 10 1903 and later on Intel or AMD, 64-bit.

## Controls

| Feature | Where | Code | Stored in | Devices | Test | Evidence | State |
| --- | --- | --- | --- | --- | --- | --- | --- |
| CPU limit for an app, all its processes, several apps at once | Apps, choose an app, **Limit CPU** | `Engine.cs`, `RateJob.cs`, `Ui/MainWindow.cs` | Until the app ends; `limited.txt` for recovery | Any PC. Not for apps that run as administrator | `limits`, `nested`, `ui` | VM | Works |
| Limit that ends after 15 minutes; a saved percentage stays as it was | Apps, **How long** | `Engine.cs` | Not kept | Any PC | `limits`, `together` | VM; the choice in the window has no check | Works |
| Saved rule | Apps, **Every time this app runs** | `Engine.cs` | `settings.txt`, `app=` | Any PC | `limits`, `again`, `ui` | VM | Works |
| Release one app, the saved rule stays | Apps, **Release** | `Engine.cs` | `released.txt` | Any PC | `limits`, `again` | VM; the button has no check | Works |
| Release everything | Overview, small panel, menu of the tray icon | `Engine.cs`, `Ui/Shell.cs` | `released.txt`: rules released by hand | Any PC | `limits`, `power`, `restart`, `again` | VM; **Release everything** in the small panel and in the menu of the tray icon has no check | Works |
| Forget a saved rule, the memory alert stays | Apps, **Forget the saved rule** | `Engine.cs` | `settings.txt` | Any PC | `limits`, `ui` | VM | Works |
| Memory alert, at most every 10 minutes | Apps, **Memory alert** | `Engine.cs` | `settings.txt`, `app=`, only after **Every time this app runs** was on for that app; otherwise until PerfLimiter quits | Any PC | `limits`, `logic`, `again` | VM | Works |
| Snooze a memory alert for 1 hour | Apps, **Snooze for 1 hour** | `Engine.cs` | Not kept | Any PC | `limits` | VM; the button has no check | Works |
| Profiles: Balanced, Gaming, Local AI, Quiet, Power saving | Performance | `Engine.cs`, `PowerPlan.cs` | `restore.txt`: the values before | Any PC whose power plan has these settings | `power`, `ui` | VM; in the window the check chooses only Quiet. Effect on speed and heat untested | Works |
| Maximum processor state and boost of your own | Performance, **Apply** | `PowerPlan.cs` | `restore.txt` | As above | `power` | VM; the page's **Apply** has no check | Works |
| Check the effect: about seven seconds of load, with and without the setting. A release or another choice ends it | Performance, **Check the effect** | `Engine.cs` | Not kept | As above | `power`, `logic`, `together` | VM; virtual machines hide most of the effect | Works |
| Keep the PC awake: until released, 1 or 4 hours | Performance, with Local AI | `Engine.cs`, `PowerPlan.cs` | `settings.txt`, `awake.minutes` | Any PC | `power`, `logic` | VM: Windows lists the request. The times are simulated | Works |
| Goals for some time: Local AI, Build, Gaming, Quiet, Video export, Battery deadline, with every change shown before it is made | Goals, **Start this goal**; ended with **Stop this goal** on the Overview | `Goals.cs`, `GoalRun.cs`, `Ui/GoalsPage.cs` | `restore.txt`: the values before | As the profiles | `goals`, `goalruns`, `ui` | VM. The effect on speed, heat and battery time untested | Works |
| Edit, save, duplicate and delete a goal, with Undo | Goals | `Goals.cs`, `Ui/GoalsPage.cs` | `settings.txt`, `goals` | Any PC | `goals`, `goalruns`, `ui` | VM | Works |
| Battery deadline: what the battery allows until a time, beside the recent use | Goals, Overview | `Goals.cs`, `GoalRun.cs` | Not kept | Laptops whose battery reports Wh | `goals` | Simulated | Simulation only |
| What goes back and what stays, shown before stopping a goal or releasing; a restore that failed stands first, with **Try again**, and is tried again by itself every half minute | Overview, Apps | `Goals.cs`, `GoalRun.cs`, `Engine.cs`, `Ui/GoalsPage.cs` | – | Any PC | `goals`, `goalruns`, `together`, `ui` | VM; the line on Apps has no check | Works |
| Typed number beside each slider | Apps, Performance | `Ui/Theme.cs` | – | Any PC | `hardware`, `ui` | VM; in the window the check uses only the box on Apps | Works |
| NVIDIA power limit, only lower than before | Performance, **Allow this experimental control** | `GpuAgent.cs`, `Gpus.cs` | `settings.txt`, `gpu.experimental` | NVIDIA cards whose driver allows it; asks for administrator rights | `logic`, `wake`, `again`, `together` | Simulated, also with two cards and two accounts | Simulation only |
| Faster fan for up to 15 minutes | Cooling & power | `Commander.cs` | `cooling.txt`: the setting before | Corsair Commander PRO | `hardware` | Simulated | Locked |
| Restore automatic cooling | Cooling & power, menu of the tray icon | `Commander.cs`, `Engine.cs` | `cooling.txt` | As above | `hardware` | Simulated | Simulation only |

## Readings

| Feature | Where | Code | Stored in | Devices | Test | Evidence | State |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Processor use, speed and power | Overview | `Engine.cs`, `Counters.cs` | Not kept | Any PC; power only where Windows reports a meter | `logic`, `leaks`, `again` | VM for use; power untested | Works |
| Memory in use | Overview, Apps | `Engine.cs`, `Processes.cs` | Not kept | Any PC | `limits`, `leaks` | VM | Works |
| Graphics load, video memory, temperature | Overview | `Gpus.cs`, `Counters.cs` | Not kept | What the display driver reports | `logic`, `hardware` | Simulated | Simulation only |
| Two temperatures, each naming its sensor; a firmware zone is never called the processor. What this PC doesn’t report stands in one line | Overview | `Hardware.cs`, `Engine.cs` | Not kept | Where a sensor exists | `hardware`, `leaks`, `ui` | Simulated; on the page VM, where no sensor reports a temperature | Simulation only |
| Graphs of two minutes and one hour, with gaps and marks | Overview | `Ui/Graph.cs`, `Engine.cs` | Not kept | Any PC | `logic` | VM | Works |
| Replay the past hour: time cursor, events, two pinned moments, table | Replay | `Replay.cs`, `Ui/ReplayPage.cs` | Not kept | Any PC | `replay`, `ui` | VM; graphics, temperature and sleep with made-up readings | Works |
| What changed? A span compared with the same time just before it | Replay | `Replay.cs`, `Ui/ReplayPage.cs` | Not kept | Any PC | `replay` | Made-up readings | Simulation only |
| Last effect check, before and after | Overview | `Engine.cs`, `Ui/OverviewPage.cs` | Not kept | Any PC | `power`, `logic`, `ui` | VM; the card is shown with made-up results | Works |
| Find an app, and sort by CPU, memory or name | Apps, **Find an app**, **Sort by** | `Ui/MainWindow.cs` | Until PerfLimiter quits | Any PC | No check | VM only for the words in the field; the list it gives is untested | No check |
| Apps with their processes, use and memory | Apps | `Processes.cs` | Not kept | Any PC | `limits`, `ui` | VM | Works |
| What Windows has now, and what was asked for but is not in force | Performance | `PowerPlan.cs`, `Engine.cs` | – | Any PC | `logic`, `ui` | VM; what is asked for but not in force: simulated | Works |
| Will a local AI model fit in video memory | Local AI, **Estimate**; a button on Performance leads there | `Gpus.cs` | Nothing is kept | Cards with memory of their own | `hardware` | Simulated: arithmetic only | Simulation only |
| [Compare runs](compare-runs.md): which measured GPU target kept the speed you need with the least chip power | Local AI, **Open my results…** | `RunComparison.cs`, `Ui/CompareRuns.cs` | Nothing is kept | Any PC; a file with your own measurements, or the example | `compare`, `ui` | VM, with the 13 cases of the Mac app and made-up files. No model was run | Works |
| Fans, controllers, cards and sensors, with who runs each one and the official tool | Cooling & power, **Scan my PC** | `Hardware.cs`, `../data/tools.json` | – | 78 USB controllers by number | `hardware`, `ui` | The scan VM; every device simulated | Works |
| Read a controller once | Cooling & power, **Read this controller** | `Commander.cs` | Not kept | Corsair Commander PRO | `hardware` | Simulated | Simulation only |
| Find a device, pin it to the top | Cooling & power | `Hardware.cs`, `Ui/MainWindow.cs` | `settings.txt`, `pinned` | Any PC | `hardware`, `again`, `ui` | VM, with a described PC | Works |
| Compare with the BIOS, fans on a power cable only, checklist | Cooling & power | `Hardware.cs` | `settings.txt`, `bios` and `powered` | Any PC | `hardware`, `ui` | VM, with a described PC | Works |
| The board maker’s support page | Cooling & power, **Board maker’s support page** | `Hardware.cs`, `Ui/MainWindow.cs` | – | Boards of a maker on the reviewed list, `../data/tools.json` | `hardware` | Simulated: the address. The button has no check | Simulation only |
| Battery: charge, power, health, cycles, several packs | Battery | `Battery.cs` | Not kept | Laptops | `logic` | Simulated | Simulation only |
| Reminder at 80% | Battery, **Remind me at 80%** | `Battery.cs` | `settings.txt`, `charge.remind` | Laptops | `logic` | Simulated | Simulation only |
| What works on this PC, and why something doesn't | This PC | `Report.cs` | – | Any PC | `leaks`, `ui` | VM | Works |
| Compatibility report without names, serial numbers or paths: show, copy, save | This PC, or `PerfLimiter.exe --report FILE` | `Report.cs`, `Program.cs` | A file you choose | Any PC | `leaks`, `ui`, `together`, `check.ps1` | VM for the report and the saved file; pressing **Copy report** and **Save report** has no check | Works |

## Running, recovery and installation

| Feature | Where | Code | Stored in | Devices | Test | Evidence | State |
| --- | --- | --- | --- | --- | --- | --- | --- |
| A device that is plugged in or removed is noticed: the open page looks again | By itself | `Ui/Shell.cs`, `Ui/MainWindow.cs`, `Engine.cs` | – | Any PC | `ui` | VM: Windows’ message is sent with only the tray open, no device is moved. With the window open: no check | Works |
| Main window with ten pages | Tray icon, double-click | `Ui/MainWindow.cs` | – | Any PC | `ui` | VM, in its usual and its smallest size | Works |
| Small panel by the clock | Tray icon, click; **Quick panel** in its menu for the keyboard | `Ui/Panel.cs`, `Ui/Shell.cs` | – | Any PC | `logic`, `ui` | VM; that a refusal stays until the next choice was seen on the two servers, and on Windows 11 only in the run before | Works |
| What is changed now, one line for each limit or goal with its time left and a button that gives back this one | Small panel, **Changed now** | `Ui/OverviewPage.cs`, `Ui/Panel.cs` | – | Any PC | `ui` | VM; pressed for a profile, the button of an app limit has no check | Works |
| Messages: one with **Undo** stays until it is closed or another message takes its place, and Ctrl+Z does the same; a fault stays in view while it lasts | At the foot of the window | `Ui/MessageBar.cs`, `Engine.cs` | – | Any PC | `again`, `ui` | VM | Works |
| Tray icon with a dot while something is changed | Beside the clock | `Ui/Shell.cs` | `settings.txt`, `told.tray` | Any PC | `check.ps1` | VM for the running icon; the dot has no check | Works |
| CPU and memory in the icon’s tooltip, and whether settings are changed | Mouse over the tray icon | `Ui/Shell.cs` | – | Any PC | No check | Untested | No check |
| Start in the tray, without a window | `PerfLimiter.exe --tray`; Start with Windows uses it | `Program.cs`, `System.cs` | – | Any PC | `check.ps1` | VM | Works |
| Close to the tray, or quit with the window | Settings, **Quit when the window is closed** | `Ui/Shell.cs` | `settings.txt`, `close.quits` | Any PC | `ui` | VM for closing to the tray; quitting with the window has no check | Works |
| Dark, light, as Windows, and high contrast | Settings, **Appearance** | `Ui/Theme.cs` | `settings.txt`, `theme` | Any PC | `ui` | VM; a real high contrast theme untested | Works |
| Names for screen readers, all pages by keyboard | Everywhere | `Ui/Theme.cs`, `Ui/MainWindow.cs` | – | Any PC | `ui` | VM for the names; a whole visit by keyboard and a real screen reader untested | Works |
| Search pages, controls, settings and running apps, with the reason if one can’t be used | **Search** above the menu, Ctrl+K | `Ui/Palette.cs` | – | Any PC | `replay`, `ui` | VM | Works |
| Only one copy runs; a second start opens the first | Start | `Program.cs` | – | Any PC | `check.ps1` | VM | Works |
| Everything goes back when PerfLimiter quits or Windows signs out | Tray icon, **Quit**; `--quit` | `Engine.cs`, `Ui/Shell.cs` | `restore.txt` | Any PC | `power`, `again`, `check.ps1` | VM | Works |
| Everything goes back after a crash | By itself: a second process while something is changed | `Guard.cs` | `restore.txt`, `limited.txt`, `cooling.txt` | Any PC | `limits`, `power`, `lost`, `leftover`, `check.ps1` | VM; fans simulated | Works |
| The power plan goes back after a power cut | By itself at the next sign-in; `--restore` | `PowerPlan.cs` | `restore.txt`, an entry in RunOnce | Any PC | `power` | VM: both processes ended, no real restart | Works |
| A change by somebody else stays | By itself | `PowerPlan.cs` | `restore.txt` | Any PC | `power` | VM | Works |
| Another Windows account waits its turn | By itself | `PowerPlan.cs` | – | Any PC | `power` | VM: a second copy stands in for the account | Works |
| A message after sleep when something was lost | By itself | `Engine.cs`, `Ui/Shell.cs` | – | Any PC | `wake` | VM: called directly. No real sleep | Works |
| Start with Windows | Settings | `System.cs` | An entry in Run | Any PC | `logic` | VM | Works |
| Use the last profile again at the start | Settings | `Engine.cs` | `settings.txt`, `profile.keep` | Any PC | `check.ps1` | VM | Works |
| Look for a new version: once when asked, or by itself once a day while PerfLimiter runs (again after a failed look, or after a restart when a newer version was found), off until switched on; stable versions only, or previews too | Settings, **Check now**, **Look for updates once a day**, **Update channel** | `Updates.cs`, `Ui/Shell.cs`, `Ui/UpdateCard.cs` | `settings.txt`, `updates`, `updates.channel`, `updates.day` and `updates.found` | Needs a network | `updates`, `logic`, `ui` | 0.4.0 | Works |
| Download of a new version after a press on its button: progress, cancel, go on later. It opens only if both checksums match | Settings | `Updates.cs`, `Ui/Shell.cs`, `Ui/UpdateCard.cs` | The file, until it is used | Needs a network. Installed copies; a portable one gets a link to the ZIP | `updates`, `ui` | 0.4.0, with made-up answers in place of GitHub's | Works |
| How much is drawn: by itself, ultra, balanced or light | Settings | `Ui/Graphics.cs` | `settings.txt`, `graphics` | Any PC | `graphics`, `ui` | 0.4.0 | Works |
| Draw without the graphics card | Settings; menu of the tray icon | `Ui/Graphics.cs`, `Ui/Shell.cs` | `settings.txt`, `graphics.software` | Any PC | `ui` | 0.4.0 | Works |
| Release notes of this version | Settings, **Release notes** | `Ui/MainWindow.cs` | – | Opens the browser | No check | Untested | No check |
| How to check a download | Settings, below **What changed** | `Updates.cs`, `Ui/MainWindow.cs` | – | Any PC | `logic` | 0.4.0: the names of the files changed | Works |
| Source code, and a way to report a problem | Settings, **Source code**, **Report a problem** | `Ui/MainWindow.cs` | – | Opens the browser | No check | Untested | No check |
| Works without a network, an account or a driver | Everywhere | – | – | Any PC | `ui` | VM | Works |
| Settings of an earlier version are kept, unknown lines too | By itself | `Data.cs` | `settings.txt` | Any PC | `logic`, `check.ps1` | VM, over 0.2.0-preview.3 | Works |
| One installer for one person, for Intel, AMD and Arm; update over a running copy, uninstall | `PerfLimiter-Setup.exe` | `../installer/PerfLimiter.iss` | The person's own programs folder | Any PC | `check.ps1`, `installer.ps1` | 0.4.0 | Works |
| An update that doesn't start is taken back | By itself, in the installer | `../installer/PerfLimiter.iss`, `StartCheck.cs` | The earlier program, until the new one has started | Any PC | `installer.ps1` | 0.4.0 | Works |
| Try whether the program can start | `PerfLimiter.exe --check-start` | `StartCheck.cs` | – | Any PC | `arch`, `installer.ps1` | 0.4.0 | Works |
| A clear message on 32-bit Windows and before version 1903 | The installer | `../installer/PerfLimiter.iss` | – | – | No check: there is no such machine | Untested | No check |
| Portable ZIP, the same program as in the installer | `…-x64.zip`, `…-arm64.zip` | `../check.ps1` | – | Intel and AMD; Windows on Arm with .NET Framework 4.8.1 | `check.ps1` | 0.4.0 | Works |
| Checksums, and preview or stable releases; the file names before and since 0.4.0 | The releases page | `../scripts/release.py`, `../.github/workflows/windows.yml` | – | – | `release.py` | Made-up releases and a stand-in for GitHub's program | Works |
| Website: tour, a timed limit to try, tool finder, downloads | [openiteration.github.io/PerfLimiter-Windows](https://openiteration.github.io/PerfLimiter-Windows/) | `../site`, `../data` | Nothing is kept | Any browser | `site.mjs`, `pages.mjs`, `timeline.mjs`, `budget.mjs` | The checks without a browser passed on 26 December 2026. `site.mjs` needs Chrome and is started by hand | Works |
