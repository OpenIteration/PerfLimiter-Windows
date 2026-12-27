# How PerfLimiter for Windows is tested

Every change runs `check.ps1 -Package` on three fresh virtual machines: Windows 11, Windows Server 2025 and Windows Server 2022. The run stops if one check fails. Nothing is skipped quietly: a part that a machine can’t do is printed as `SKIPPED`.

**[The last run that passed as a whole](https://github.com/OpenIteration/PerfLimiter-Windows/actions/runs/52030543334)**, 26 December 2026: 878 checks by the test program on each of the three machines, then 19 checks of the shipped file, the upgrade and the installer. All passed, nothing was skipped. The figures below are from it.

**[The run after it](https://github.com/OpenIteration/PerfLimiter-Windows/actions/runs/52031521614) failed.** The app was the same; only the leak check had a longer start. On Windows 11 and Windows Server 2025, 877 checks passed and that one failed. Windows Server 2022 passed them all. [More about it](#the-open-leak-check).

Both runs built the code while it still carried the number 0.2.0-preview.3. The version number and the documents have changed since. A release is only published from a tag, after all checks have passed again on that exact commit.

## What is measured

- **App limits.** Three processes of one program load all processors. Their real processor time is read from Windows before, during and after the limit.

  | Machine | Before | Limit 20% | Limit 45% | 45%, one more process | After |
  | --- | --- | --- | --- | --- | --- |
  | Windows 11 | 93.7% | 20.9% | 46.8% | 46.9% | 99.5% |
  | Windows Server 2025 | 97.7% | 20.1% | 45.7% | 44.9% | 98.0% |
  | Windows Server 2022 | 99.0% | 19.1% | 45.1% | 45.8% | 99.9% |

  The share is measured over six seconds, so single values lie some points above or below the limit.
- **Crash.** The app is killed while a limit and a profile are on. The limited program must be back at full speed, and every value of the power plan must be what it was before. Then both PerfLimiter processes are killed, and the restore for the next sign-in has to do the same.
- **Power plan.** Fourteen values are compared before and after each profile. Windows’ own `powercfg` has to show the same limit.
- **NVIDIA.** A simulated card. Nothing above its normal limit or above the limit it had before, below its range or for an unknown card may ever be written, and the earlier limit has to come back, also when the app disappears.
- **Cooling & power.** Described PCs, none of them real: a desktop with a USB cooler, a laptop with a locked card, an unknown board, lighting hubs, two equal cards, damaged firmware data. A simulated Commander PRO that is unplugged, taken over by another program, loses its speed signal or refuses a value.
- **Leaks.** 600 readings and 1,640 page changes; 2,200 since the longer start. Memory and handles must not rise by more than a set amount, and no page that was left may still be held in memory. This check does [not pass every time](#the-open-leak-check). A managed leak, a native leak and a handle leak are made on purpose: the check has to notice each of them.
- **In the tray.** Processor time over 20 seconds: 0.00 to 0.02% of the machine, with 43 to 72 MB of private memory.
- **Interface.** The real windows on a real desktop: all ten pages in dark, light and the smallest size, a name for screen readers on every control, no squeezed text, and what the buttons really do. The test takes pictures of it, and only counts one if the app is in front.
- **The shipped file.** The same `PerfLimiter.exe` that is in the ZIP and the installer: start, second start, `--quit`, kill, end of a Windows session.
- **The installer.** Installs for one person, updates over a running copy, uninstalls, and leaves Windows as it was.

## New in 0.3.0-preview.1

All of these passed in both runs above, on all three machines.

- **Goals.** `goals` checks saving, times, previews, the battery budget and what each way back gives back, against described situations. `goalruns` sets goals on the real power plan for some seconds: over a profile, one after another, at their end time, after a restore that fails, without the recovery process, and after a crash. Every part ends with the plan as it was. In the window a goal is edited, saved, duplicated, deleted, brought back with Undo, started and stopped. The picture of a pending restore is an example: that restore did not fail.
- **Compare runs.** The 13 shared cases of the Mac app, with a check that the copied files are the same as the originals. Damaged, oversized, ambiguous and deeply nested files, exact comparison to the last digit, ties, spreads, close results, wording, slow files, what the copied text leaves out, and the page in the real window with made-up figures. **No model was run.**
- **Replay and search.** With described readings: the value and its age at an instant, gaps, sleep, a change of sensor, the comparison with the time before, events, pins and the time cursor. In the real window: the page changes no setting, its banner never scrolls away, a past moment stands still, and each of the 56 search results leads to its control or says why it can’t. The pictures `replay-example` show made-up readings.
- **Release everything.** Across a restart of PerfLimiter, for an app that was closed a moment before, and when Windows refuses one step: the rest goes back all the same.
- **Saved rules.** Chosen before the limit, forgotten with a memory alert set, and what the window says is saved.
- **A lost recovery process.** Lost after another limited app has closed, and one that can’t be started: the saved rule stays, and the limit comes back.
- **Both processes gone while a limited app runs on.** The next start names the app and shows no new limit on it until it is opened again.
- **Power cut.** Both processes are ended, and the check starts the restore that waits for the next sign-in. No real power cut.
- **Two Windows accounts.** A second copy with a folder of its own stands in for the second account. It is refused while the first has changed the power plan. No second account is really signed in.
- **A change by somebody else, then a new limit at once.** The release goes back to that change.
- **An effect check that has to stop**, because another program holds the record of the power settings: it gives the reason.
- **The NVIDIA limit, with a simulated card.** Set while a release is under way or while Windows asks for the rights, dropped by the driver, and a card that lost its limit.
- **Cooling and battery, simulated.** A controller or graphics card that goes away, a fan that stands still, a controller that stops answering or ignores the way back, battery packs and the charge reminder.
- **In the window.** Finding and pinning devices, the typed box beside a slider, limiting and forgetting an app, the Quiet profile, “What Windows has now”, the two temperatures, the last effect check, and the small panel.
- **Other regions.** Numbers, names and the report under German and Turkish settings.
- **Upgrade.** `check.ps1 -Package` builds 0.2.0-preview.3 from its tag, installs it and installs the new build over it: the settings are still there. Without the tag it says that it skipped this.

Earlier runs of the same day failed too. The first found a real fault: a saved rule stayed released when its app was closed and opened again right after “Release everything”. It is corrected. One did not build. Other failures came from the checks: a click that was not waited for, a rule left behind by an earlier part, and a busy test machine that gave a free app less than 70% of the processor. That value is now measured up to three times.

### Written since that run, and waiting for the next one

- **`Checks.exe together`.** A release and other choices during an effect check, a report made beside the running app, power settings that are tried again after a release that could not finish, a profile that Windows refuses while a goal is on, and a limit for some minutes over a saved one. Two graphics cards and two accounts on one card are simulated; no second account is signed in and no real card is used.
- **In the window, new:** the lines and buttons of the small panel, a refusal there, messages that wait with their Undo, the goal page while its goal is on, the folded list of what goes back, the order on Performance and Compare runs, and the words on This PC.
- **Readings that come back** (`Checks.exe again`). A Windows counter that is missing at the start is found later, one that a PC never has is looked for three times and then only every 1200 readings, and readings that keep failing are opened again. A record of the power settings that can’t be read three times in a row brings one message, not three, and stays in view until it can be read again. `Checks.exe ui`: a fault that began in the tray is in the window opened later, another message does not replace it, and it goes by itself. Written without a compiler: not built or run.

### The open leak check

The check changes pages 1,600 times, in 8 rounds of 200. The app’s own objects may grow by less than 80 KB for each round. Since the app has ten pages, three runs came this far:

| Run | Windows 11 | Windows Server 2025 | Windows Server 2022 |
| --- | --- | --- | --- |
| 52029444425 | **86 KB** | **89 KB** | 64 KB |
| 52030543334 | 61 KB | 67 KB | 54 KB |
| 52031521614, with 600 instead of 40 page changes before the first measurement | **81 KB** | **114 KB** | 71 KB |

Bold is over the limit. The longer start did not help, so a slow start is not the reason. While no page is changed, the figure stands still, and no page is held that should be gone. So something small, less than 1 KB for each page change, stays behind when pages are changed. **What it is, is open.** The limit has not been raised. The memory and handles of the whole program stayed within their limits.

### No check yet

- Search and sort on the page Apps, the tooltip of the tray icon, the links to the release notes and the source code, “Quit when the window is closed”, and “Release everything” in the small panel and in the menu of the tray icon.
- The question of the uninstaller when settings can’t be put back, and cancelling an uninstall or an update while a setting can’t be put back.
- **Without administrator rights.** The two parts that need them are to be printed as `SKIPPED`. The test machines always have these rights.
- **Repeated rounds.** `repeat.ps1` runs the recovery and limit checks and the leak check of the readings many times. That has not been done for this version. The page changes are not part of it.

## What is not tested

Physical PCs tested: none.

Physical PCs, Windows 10, real graphics cards (NVIDIA too), batteries, sleep, fan controllers, several screens, scaling above 100%, and a screen reader or a real high contrast theme used by a person. Processor boost and the maximum processor state are read back, but virtual machines hide their effect on speed and heat. The [compatibility list](COMPATIBILITY.md) has the details.

## The website

`tests/site.mjs` opens the [website source](../site) in Chrome as a visitor with Windows, a Mac and a phone, and with reduced motion. It checks the first screen, the timed limit to try, light and dark, the Back button, a missing script, higher contrast and forced colours, movement while the page loads, the 3D instrument, every link and picture, that nothing downloads by itself, and that no request leaves the site. `tests/timeline.mjs` checks the tour without a browser, including the published camera path. `tests/budget.mjs` checks the simulated timed limit the same way: each button against what the app does, and its sentences against the app’s source.

Before the site goes online, `scripts/release.py check --online` compares the page with the release on GitHub: tag, commit, passed tests, links and names. It downloads both files and recalculates their checksums. If anything differs, the old page stays.

## Preview or stable

A tag `vX.Y.Z-preview.N` is published as a prerelease and `vX.Y.Z` as a stable release. Any other tag is refused, and so is one that differs from the version in `Common.props`. `scripts/release.py route` also refuses a stable tag as long as this page lists physical PCs as not tested, `RELEASE.md` calls the release a preview or physical PCs untested, or the line “Physical PCs tested” above names none. That line counts in one form only: `Physical PCs tested: 2: model, Windows 11 24H2, 2027-01-31; model, Windows 10 22H2, 2027-02-01.` For a stable release, `scripts/release.py check` also refuses website pages that still speak of a preview or of untested physical PCs. `tests/release.py` checks these rules and runs the publishing step with a stand-in for GitHub’s program.
