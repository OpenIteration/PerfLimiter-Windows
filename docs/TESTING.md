# How PerfLimiter for Windows is tested

Every change runs `check.ps1 -Package` on three fresh virtual machines: Windows 11, Windows Server 2025 and Windows Server 2022. The run stops if one check fails. Nothing is skipped quietly: a part that a machine can’t do is printed as `SKIPPED`.

**[Results of this version](https://github.com/OpenIteration/PerfLimiter-Windows/actions/runs/51242711938)**: all passed. 221 checks on Windows 11, 221 checks on Windows Server 2025, 221 checks on Windows Server 2022.

## What is measured

- **App limits.** Three processes of one program load all processors. Their real processor time is read from Windows before, during and after the limit.

  | Machine | Before | Limit 20% | Limit 45% | 45%, one more process | After |
  | --- | --- | --- | --- | --- | --- |
  | Windows 11 | 98.4% | 19.9% | 45.1% | 45.5% | 95.0% |
  | Windows Server 2025 | 96.9% | 19.1% | 45.7% | 45.6% | 96.5% |
  | Windows Server 2022 | 97.8% | 20.5% | 47.6% | 45.1% | 99.1% |

  The share is measured over six seconds, so single values lie some points above or below the limit.
- **Crash.** The app is killed while a limit and a profile are on. The limited program must be back at full speed, and every value of the power plan must be what it was before. Then both PerfLimiter processes are killed, and the restore for the next sign-in has to do the same.
- **Power plan.** Fourteen values are compared before and after each profile. Windows’ own `powercfg` has to show the same limit.
- **NVIDIA.** A simulated card. Nothing above its normal limit or above the limit it had before, below its range or for an unknown card may ever be written, and the earlier limit has to come back, also when the app disappears.
- **Cooling & power.** Described PCs, none of them real: a desktop with a USB cooler, a laptop with a locked card, an unknown board, lighting hubs, two equal cards, damaged firmware data. A simulated Commander PRO that is unplugged, taken over by another program, loses its speed signal or refuses a value.
- **Leaks.** 600 readings and 1,120 page changes. Memory and handles must not show a rising trend.
- **In the tray.** Processor time over 20 seconds: 0.00 to 0.08% of the machine, with 42 to 72 MB of private memory.
- **Interface.** The real windows on a real desktop: every page in dark and light, a name for screen readers on every control, no squeezed text, and what the buttons really do. The test takes pictures of it, and only counts one if the app is in front.
- **The shipped file.** The same `PerfLimiter.exe` that is in the ZIP and the installer: start, second start, `--quit`, kill, end of a Windows session.
- **The installer.** Installs for one person, updates over a running copy, uninstalls, and leaves Windows as it was.

## Checks written since, not yet run

The numbers above belong to 0.2.0-preview.3. These checks came later:

- **The check of the leak checks.** A managed leak, a native leak and a handle leak are made on purpose. The memory check and the trend check must both fail on them, or the run fails.
- **Power cut.** What was one check for the state after both processes stop, and one for the restore, is now one check for each fact.
- **Restart.** A released app stays released when PerfLimiter starts again, and gets its saved rule once it is opened anew.
- **Removal and fan faults.** Simulated: a controller or graphics card that goes away, a fan that stands still, a controller that stops answering or ignores the way back.
- Snooze, the status block in words, the two temperatures, the board version and the new lines of the report.
- Keep awake with a time, battery packs and the charge reminder, the effect check’s before and after and its marks, finding and pinning devices, typed numbers, high contrast colors, the records behind the Cooling page and the cooling line. The C# for these was written without a compiler at hand: it has not been built or run.
- **What is still as it was set.** A GPU limit the driver dropped, a release that leaves another limit in place, a card lowered to its minimum, the effect check on battery, battery power by direction, and power settings that Windows refused to take back. Written without a compiler: not built or run. The uninstaller's question when settings can't be put back has no check, and neither has cancelling an uninstall or an update while a setting can't be put back.
- **A lost recovery process.** Lost after another limited app has closed, and one that can't be started: the saved rule stays, and the limit comes back.
- **Both processes gone while a limited app runs on.** The next start names the app and shows no new limit on it until it is opened again.
- **Two Windows accounts.** A second copy with a folder of its own stands in for the second account. It is refused while the first has changed the power plan. No second account is really signed in.
- **A change by somebody else, then a new limit at once.** The release goes back to that change.
- **A graphics card that doesn't answer during the release.** Simulated: the release waits, and says when it could not confirm the earlier limit.
- Without administrator rights the checks run too; the two parts that need them are printed as `SKIPPED`. The five parts above and this one were written without a compiler: not built or run.
- **Upgrade.** `check.ps1 -Package` builds 0.2.0-preview.3 from its tag, installs it and installs the new build over it. Without the tag it says that it skipped this.

## What is not tested

Physical PCs, Windows 10, graphics cards, batteries, sleep, several screens. The [compatibility list](COMPATIBILITY.md) has the details.

## The website

`tests/site.mjs` opens the [website source](../site) in Chrome as a visitor with Windows, a Mac and a phone, and with reduced motion. It checks the 3D instrument, every link and picture, that nothing downloads by itself, and that no request leaves the site. `tests/timeline.mjs` checks the tour without a browser, including the published camera path.

Before the site goes online, `scripts/release.py check --online` compares the page with the release on GitHub: tag, commit, passed tests, links and names. It downloads both files and recalculates their checksums. If anything differs, the old page stays.
