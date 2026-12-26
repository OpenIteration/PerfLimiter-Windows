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

## Checks written since

The numbers above belong to 0.2.0-preview.3. The code after it was first built and run on 26 December 2026, on Windows Server 2025 only: 421 checks, **417 passed and 4 failed**, so that build is not fit for a release. What failed:

- **Three checks of “Release everything” across a restart.** An earlier part of the tests left a saved rule behind, so two rules were released where the check expected one. Looking into it showed a real fault: with an app closed, its saved rule stayed released when the app was opened right afterwards. Both are corrected.
- **The interface check stopped at finding and pinning devices.** It pressed a button and looked for the result before the window had handled the click. The check is corrected; the app was right. Every interface check after that point did not run.

The corrections were made without a compiler at hand: **not built and not run yet.** The first run says nothing about code that was changed after it.

**Passed in that run**

- **The check of the leak checks.** A managed leak, a native leak and a handle leak are made on purpose. The memory check and the trend check must both fail on them, or the run fails.
- **Power cut.** What was one check for the state after both processes stop, and one for the restore, is now one check for each fact.
- **Removal and fan faults.** Simulated: a controller or graphics card that goes away, a fan that stands still, a controller that stops answering or ignores the way back.
- Snooze, the status block in words, the two temperatures, the board version and the new lines of the report.
- Keep awake with a time, battery packs and the charge reminder, the effect check’s before and after and its marks, the rules for finding and pinning devices and for typed numbers, high contrast colors, the records behind the Cooling page and the cooling line. Battery packs and controllers are described ones.
- **What is still as it was set.** Simulated: a GPU limit the driver dropped, a release that leaves another limit in place, a card lowered to its minimum, the effect check on battery, battery power by direction, and power settings that Windows refused to take back.
- **A lost recovery process.** Lost after another limited app has closed, and one that can't be started: the saved rule stays, and the limit comes back.
- **Both processes gone while a limited app runs on.** The next start names the app and shows no new limit on it until it is opened again.
- **Two Windows accounts.** A second copy with a folder of its own stands in for the second account. It is refused while the first has changed the power plan. No second account is really signed in.
- **Goals.** `goals` checks saving, times, previews, the battery budget and what each way back gives back, against described situations. `goalruns` sets goals on the real power plan for some seconds: over a profile, one after another, at their end time, after a restore that fails, without the recovery process, and after a crash. Every part ends with the plan as it was. The interface check starts and stops a goal in the window. The picture of a pending restore is an example: that restore did not fail. What a screen reader says when a line on the page changes has no check.
- **A change by somebody else, then a new limit at once.** The release goes back to that change.
- **A graphics card that doesn't answer during the release.** Simulated: the release waits, and says when it could not confirm the earlier limit.
- **Compare runs.** The 13 shared cases of the Mac app, with a check that the copied files have the same git blob ids as the originals. Damaged, oversized, ambiguous and deeply nested files, exact comparison to the last digit, ties, spreads, close results, wording, slow files, what the copied text leaves out, and the page in the real window with made-up figures. No model was run. Written without a compiler: not built or run.
- **Replay and search.** With described readings: the value and its age at an instant, gaps, sleep, a change of sensor, the comparison with the time before, events, pins and the time cursor. The same instant must have the same past when only averages are left of it. In the real window: the page changes no setting, its banner never scrolls away, stands still while a past moment is shown, and each search result leads to its control or says why it can't. The pictures `replay-example` show made-up readings. Written without a compiler: not built or run.
- **Upgrade.** `check.ps1 -Package` builds 0.2.0-preview.3 from its tag, installs it and installs the new build over it. Without the tag it says that it skipped this.

**Not run yet**

- **In the window:** finding and pinning, the typed box beside a slider, limiting and forgetting from the page, with a memory alert too, the profile buttons, “What Windows has now”, the two temperatures and the last effect check on the Overview, the small panel, and the page changes for the leak trend. The older ones among these passed in 0.2.0-preview.3.
- **`Checks.exe again`.** A saved rule whose app is closed while everything is released, or closed a moment before and opened again at once; a memory alert that stays saved without the limit; what the window says is saved; an NVIDIA limit set while a release is under way or while Windows asks for the rights, with a simulated card; a limit that Windows refuses to take off, settings used by several threads, and numbers and names in other regions.
- **An effect check that has to stop**, because another program holds the record of the power settings: it must give the reason.
- **Without administrator rights.** The two parts that need them are to be printed as `SKIPPED`. The test machines always have these rights.
- All of this on Windows 11 and on Windows Server 2022.
- The uninstaller's question when settings can't be put back has no check, and neither has cancelling an uninstall or an update while a setting can't be put back.

## What is not tested

Physical PCs tested: none.

Physical PCs, Windows 10, graphics cards, batteries, sleep, several screens. The [compatibility list](COMPATIBILITY.md) has the details.

## The website

`tests/site.mjs` opens the [website source](../site) in Chrome as a visitor with Windows, a Mac and a phone, and with reduced motion. It checks the first screen, the timed limit to try, light and dark, the Back button, a missing script, higher contrast and forced colours, movement while the page loads, the 3D instrument, every link and picture, that nothing downloads by itself, and that no request leaves the site. `tests/timeline.mjs` checks the tour without a browser, including the published camera path. `tests/budget.mjs` checks the simulated timed limit the same way: each button against what the app does, and its sentences against the app’s source.

Before the site goes online, `scripts/release.py check --online` compares the page with the release on GitHub: tag, commit, passed tests, links and names. It downloads both files and recalculates their checksums. If anything differs, the old page stays.

## Preview or stable

A tag `vX.Y.Z-preview.N` is published as a prerelease and `vX.Y.Z` as a stable release. Any other tag is refused, and so is one that differs from the version in `Common.props`. `scripts/release.py route` also refuses a stable tag as long as this page lists physical PCs as not tested, `RELEASE.md` calls the release a preview or physical PCs untested, or the line “Physical PCs tested” above names none. That line counts in one form only: `Physical PCs tested: 2: model, Windows 11 24H2, 2027-01-31; model, Windows 10 22H2, 2027-02-01.` For a stable release, `scripts/release.py check` also refuses website pages that still speak of a preview or of untested physical PCs. `tests/release.py` checks these rules and runs the publishing step with a stand-in for GitHub’s program.
