# How PerfLimiter for Windows is tested

Every change runs the test program on fresh virtual machines: x64 on Windows 11 on Arm (through emulation), Windows Server 2025 and Windows Server 2022, Arm64 on Windows 11 on Arm, and x86 on Windows Server 2025. The files are packaged on all three systems, and `tests/installer.ps1` then tries the finished installer on each. If one check fails, the run counts as failed. Nothing is skipped quietly: a part that a machine can’t do is printed as `SKIPPED`. A release is only published from a tag, after all checks have passed again on that exact commit.

Three kinds of evidence are kept apart, here and in the [compatibility list](COMPATIBILITY.md):

- **Physical PC**: a person ran it on a real computer. There is none so far. [You can be the first](#test-it-on-your-pc-in-10-minutes).
- **Virtual machine**: a check ran on real Windows, on a computer that is itself simulated. It has no real graphics card, battery, fan or sleep.
- **Simulated**: only the logic ran, with a described or made-up device.

## Results for 0.4.0-preview.4

**This is the only place where the results of this version are written.** Every other page points here.

There are tags `v0.4.0-preview.1`, `v0.4.0-preview.2` and `v0.4.0-preview.3`, but nothing was published from them. [The run of the first](https://github.com/OpenIteration/PerfLimiter-Windows/actions/runs/52075266687) failed at one check, and the repeat of that job at another one, both with the x64 program on Windows 11 on Arm. The processor use *before* any limit was too low (60.7%, needed: over 70%); the limits themselves held. In the repeat the memory went between 190 and 201 MB during 1,600 page changes, while the program’s own objects did not grow. [The run of the second](https://github.com/OpenIteration/PerfLimiter-Windows/actions/runs/52080464035) was refused because the program still named itself preview.1, and the processor use before any limit was too low again (54.8%, with limits that held). [The run of the third](https://github.com/OpenIteration/PerfLimiter-Windows/actions/runs/52084593144) failed at two checks on Windows 11 on Arm: the processor use after a limit was released (53.6%), and a new start right after a crash. On these new machines Windows installs OneDrive by itself in the first minutes, seen in the same run on another Arm machine. The second failure also fits a fault in the program: a copy that started while Windows was still clearing up the crashed one ended without a word. It now waits up to 3 seconds for that and takes its place. Since then the checks there begin only when Windows has finished with that, the measurements without a limit wait up to two minutes for a quiet moment, and the memory check measures again before it fails. All limits are the same.

**[The run that publishes this version](https://github.com/OpenIteration/PerfLimiter-Windows/actions/workflows/windows.yml?query=branch%3Av0.4.0-preview.4)** is the proof. It tests the commit of the tag itself, on all machines named above, and publishes the files only if no check failed. If that page shows no run, the version isn’t published yet. What a machine can’t do is printed there as `SKIPPED`, with the reason.

No figures are copied here yet: they exist only once that run has ended.

<!-- RESULTS 0.4.0-preview.4. When the run of the tag has ended: put its figures into this table, move the table out of this comment, and remove the paragraph above it, "No figures …". Copy from that run only, and write down what was SKIPPED or not reached, too. scripts/release.py refuses a tag while "to be filled in after the run" stands outside a comment.

| What | Windows 11 on Arm | Windows Server 2025 | Windows Server 2022 |
| --- | --- | --- | --- |
| Run and commit | to be filled in after the run | to be filled in after the run | to be filled in after the run |
| Checks of the test program: passed, failed | to be filled in after the run | to be filled in after the run | to be filled in after the run |
| The same for the Arm64 program (Windows 11 on Arm), and for the x86 one (Windows Server 2025) | to be filled in after the run | to be filled in after the run | to be filled in after the run |
| Making the files, and the shipped file | to be filled in after the run | to be filled in after the run | to be filled in after the run |
| The finished installer: passed, failed, skipped | to be filled in after the run | to be filled in after the run | to be filled in after the run |
| `PerfLimiter-Setup.exe`: first installation, which program it chose | to be filled in after the run | to be filled in after the run | to be filled in after the run |
| Update from 0.2.0-preview.3, settings kept | to be filled in after the run | to be filled in after the run | to be filled in after the run |
| Update from 0.3.0-preview.1, settings kept | to be filled in after the run | to be filled in after the run | to be filled in after the run |
| Update that doesn’t start: the earlier program is back | to be filled in after the run | to be filled in after the run | to be filled in after the run |
| The window at 100, 125, 150, 175 and 200% scaling | to be filled in after the run | to be filled in after the run | to be filled in after the run |
| The way of an update inside the app, with made-up answers in place of GitHub’s | to be filled in after the run | to be filled in after the run | to be filled in after the run |
| Graphics levels, and drawing without the graphics card | to be filled in after the run | to be filled in after the run | to be filled in after the run |
| Uninstall leaves Windows as it was | to be filled in after the run | to be filled in after the run | to be filled in after the run |
| Printed as `SKIPPED`, or not reached | to be filled in after the run | to be filled in after the run | to be filled in after the run |

-->

These can’t be answered by those machines, whatever the run says: Windows 10, 32-bit Windows and Windows before version 1903 (whether the installer’s message appears there), an ordinary Windows 11 on Intel or AMD, and any physical PC.

## Test it on your PC in 10 minutes

You need no special knowledge, no tools and no administrator rights. To send the form you need a free GitHub account. Without one, you can still do the test and give the filled-in text to somebody who has one. Save your work first. The test makes one app slower for a moment and, in step 5, loads the processor for about seven seconds. Everything goes back at the end. On a laptop, plug in the charger.

Copy this form into Notepad and fill it in as you go, so that nothing is lost. At the end, copy it into [a new issue](https://github.com/OpenIteration/PerfLimiter-Windows/issues/new). Everything you post there is public. “I don’t know” and “did not try” are good answers.

```text
PerfLimiter test on a physical PC
Date:
PC maker and model:
Desktop or laptop:
Windows version (press Windows+R, type winver, press Enter):
PerfLimiter version:

1. Download and warning (2 minutes)
   What did the browser say to the download?  nothing / a warning, with these words:
   Does the SHA-256 match (see below)?        yes / no / did not try
   What did Windows say when I opened it?     nothing / a warning, with these words:
2. Install (1 minute)
   PerfLimiter opened after the installer.    yes / no, instead:
   Its icon is next to the clock,
   or behind the small arrow (^) there.       yes / no
3. Look (1 minute)
   CPU and memory move on the Overview.       yes / no
   The figures look like Task Manager’s.      yes / roughly / no
   Text cut off, blurred or unreadable?       no / yes, here:
4. Limit one app (2 minutes)
   App I chose:
   The app got slower or used less CPU.       yes / no
   After Release it was as before.            yes / no
5. The whole processor (2 minutes)
   “Check the effect” said:
   After Release everything: any message?
6. Quit and start again (1 minute)
   After Quit, the icon was gone.             yes / no
   It opened again from the Start menu.       yes / no
7. Anything else, good or bad:

Report from the page This PC (paste it below):
```

**What to do in each step**

1. **Download and warning.** Get `PerfLimiter-Setup.exe` from the [releases page](https://github.com/OpenIteration/PerfLimiter-Windows/releases). Your browser may hold it back and say that it isn’t commonly downloaded: write that down. You can keep the file to check it; don’t open it before that, and leave the browser’s protection on. Download `PerfLimiter-Setup.exe.sha256` from the same page too, open it with Notepad and copy the 64 characters before the file name. Open the Start menu, type `PowerShell`, open it, and enter this line with those characters between the last quotation marks:

   ```powershell
   (Get-FileHash "$HOME\Downloads\PerfLimiter-Setup.exe").Hash -eq "paste the 64 characters here"
   ```

   `True` means that they are the same; capital and small letters don’t matter. At `False`, check that you copied all 64 characters and nothing else. **If it stays `False`, stop here** and delete the file. If they are the same, open the file. It isn’t signed, so Windows may warn you: write down what it says. Leave your protections on. If Windows doesn’t let you run it, that is a result too: send the form as it is.
2. **Install.** Follow the installer. It should not ask for an administrator. Windows 11 often hides new icons: click the small arrow (^) next to the clock to see them.
3. **Look.** Leave the **Overview** open for a minute, with Task Manager beside it.
4. **Limit one app.** Pick something unimportant that is busy, for example a second browser that plays a video. Not a game with anti-cheat software. In PerfLimiter open **Apps**, choose it, set 10%, choose **15 minutes** and press **Limit CPU**. Look at the app for half a minute. Then press **Release**.
5. **The whole processor.** Open **Performance** and choose **Quiet**. Press **Check the effect** and wait for the answer. Then press **Release everything** on the Overview.
6. **Quit and start again.** Right-click the icon next to the clock, or behind the small arrow (^) there, and choose **Quit**. Open PerfLimiter from the Start menu.
7. **The report.** Open **This PC** and press **Copy report**. It contains no names, serial numbers or file paths. Read it once before you post it.

**If something stays wrong:** open PerfLimiter and press **Release everything**, then restart the PC. To remove the app, use Apps in Windows Settings.

One such form counts as a tested physical PC for the steps it answers, and for nothing else. The maintainers then add the PC to the line “Physical PCs tested” below. If you also have 5 minutes for the installer’s update, a laptop battery or sleep, say so in the issue.

## Results of 0.3.0-preview.1, the version before

Everything from here to “What is not tested” is about 0.3.0-preview.1. It says nothing about files that are new in 0.4.0-preview.4.

**[The last run that passed as a whole](https://github.com/OpenIteration/PerfLimiter-Windows/actions/runs/52036947093)**, 26 December 2026: 933 checks by the test program on Windows 11, 935 on Windows Server 2025 and 935 on Windows Server 2022, then 19 checks of the shipped file, the upgrade and the installer on each. All passed, and nothing was printed as `SKIPPED`. On Windows 11 two checks of the small panel were not reached, because the panel lost the focus: that a refusal stays through the next readings, and that it goes with the next choice. Both passed on the two servers, and on Windows 11 in the run before. The figures below are from this run.

**[Ten rounds on each machine](https://github.com/OpenIteration/PerfLimiter-Windows/actions/runs/52036957636)** of the recovery, limit and leak checks, with the same code: 29 of 30 rounds passed. [More about it](#repeated-rounds).

Both ran on commit `eea2a18`. The release was made from a later commit that differs from it only in documents and the website, and [the same checks](https://github.com/OpenIteration/PerfLimiter-Windows/actions/runs/52042939158) passed on that one before it was published.

### What was measured

- **App limits.** Three processes of one program load all processors. Their real processor time is read from Windows before, during and after the limit.

  | Machine | Before | Limit 20% | Limit 45% | 45%, one more process | After |
  | --- | --- | --- | --- | --- | --- |
  | Windows 11 | 83.1% | 20.1% | 47.1% | 45.7% | 94.9% |
  | Windows Server 2025 | 97.2% | 20.3% | 45.7% | 44.5% | 97.6% |
  | Windows Server 2022 | 100.3% | 20.7% | 48.7% | 45.0% | 99.9% |

  The share is measured over six seconds, so single values lie some points above or below the limit, and one can come out just over 100%.
- **Crash.** The app is killed while a limit and a profile are on. The limited program must be back at full speed, and every value of the power plan must be what it was before. Then both PerfLimiter processes are killed, and the restore for the next sign-in has to do the same.
- **Power plan.** Fourteen values are compared before and after each profile. Windows’ own `powercfg` has to show the same limit.
- **NVIDIA.** A simulated card. Nothing above its normal limit or above the limit it had before, below its range or for an unknown card may ever be written, and the earlier limit has to come back, also when the app disappears.
- **Cooling & power.** Described PCs, none of them real: a desktop with a USB cooler, a laptop with a locked card, an unknown board, lighting hubs, two equal cards, damaged firmware data. A simulated Commander PRO that is unplugged, taken over by another program, loses its speed signal or refuses a value.
- **Leaks.** 600 readings and 2,200 page changes. Memory and handles must not rise by more than a set amount, and no page that was left may still be held in memory. It found [a real leak](#the-leak-on-page-changes), which is fixed. A managed leak, a native leak and a handle leak are made on purpose: the check has to notice each of them.
- **In the tray.** Processor time over 20 seconds: 0.00% on the two servers and 0.02% on Windows 11, with 43 to 72 MB of private memory.
- **Interface.** The real windows on a real desktop: all ten pages in dark, light and the smallest size, a name for screen readers on every control, no squeezed text, and what the buttons really do. The test takes pictures of it, and only counts one if the app is in front.
- **The shipped file.** The same `PerfLimiter.exe` that is in the ZIP and the installer: start, second start, `--quit`, kill, end of a Windows session.
- **The installer.** Installs for one person, updates over a running copy, uninstalls, and leaves Windows as it was.

### New in 0.3.0-preview.1

All of these passed in the last full run, on all three machines, except for the two panel checks named above that Windows 11 did not reach.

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
- **A choice during an effect check.** Release everything or another choice ends the check, and is done within about a second.
- **A limit for some minutes over a saved one.** The saved percentage stays, and is still there when the minutes are over.
- **Power settings that can’t be put back at once.** The restore is tried again half a minute later, after a release and after a start. The check blocks the record on purpose. A profile that Windows refuses while a goal is on leaves the goal as it was.
- **A report beside the running app.** `--report` leaves its goal and its record alone.
- **Readings and faults.** A Windows counter that is missing at the start is found later. One that a PC never has is looked for three times and then only every 1,200 readings. Readings that keep failing are opened again. A record that can’t be read three times in a row brings one message, not three. It stays in view, also in a window opened later, and goes by itself.
- **Two graphics cards, and two accounts on one card.** Both simulated: each card has its own limit, and a card that another account has lowered is refused.
- **Messages and the small panel.** Undo is still there after nine seconds, and Ctrl+Z does the same. The panel starts with what is changed, each with its own Release, and shows why something was refused.
- **Other regions.** Numbers, names and the report under German and Turkish settings.
- **Upgrade.** `check.ps1 -Package` builds 0.2.0-preview.3 from its tag, installs it and installs the new build over it: the settings are still there. Without the tag it says that it skipped this.

Earlier runs of the same day failed too. The first found a real fault: a saved rule stayed released when its app was closed and opened again right after “Release everything”. It is corrected. One did not build. Other failures came from the checks: a click that was not waited for, a rule left behind by an earlier part, and a busy test machine that gave a free app less than 70% of the processor. That value is now measured up to three times.

#### The leak on page changes

The check changes pages 1,600 times, in 8 rounds of 200. The app’s own objects may grow by less than 80 KB for each round. Two runs failed on it. The limit was not raised. The cause was a real one: the choice buttons got a new hidden group name for every page, and Windows’ interface library WPF never forgets such a name. The buttons no longer use one.

| Run | Windows 11 | Windows Server 2025 | Windows Server 2022 |
| --- | --- | --- | --- |
| 52029444425 | **86 KB** | **89 KB** | 64 KB |
| 52030543334 | 61 KB | 67 KB | 54 KB |
| 52031521614, the last before the fix | **81 KB** | **114 KB** | 71 KB |
| 52035565627, with the fix | -7 KB | -3 KB | 45 KB |
| 52036947093, with the fix | 15 KB | 8 KB | -14 KB |

Bold is over the limit. Less than zero means that memory was given back. Version 0.2.0-preview.3 contains the same code, but was never measured this way.

#### Repeated rounds

`repeat.ps1` runs the recovery, limit and leak checks again and again, 99 checks in each round. The page changes are not part of it.

| Machine | Rounds that passed |
| --- | --- |
| Windows 11 | 10 of 10 |
| Windows Server 2025 | 9 of 10 |
| Windows Server 2022 | 10 of 10 |

In the round that failed, a program without any limit got only 71.5% and 68.7% of the processor: that test machine was slow at that moment. Two checks expect more. The limits themselves held, and no recovery check failed in any round.

#### One failure without a known cause

In [the run before](https://github.com/OpenIteration/PerfLimiter-Windows/actions/runs/52035565627), “a record that cannot be read is kept” failed once on Windows 11. The check blocks the record of the earlier power settings and expects PerfLimiter to keep it. The power settings went back right afterwards. The check now names the reason if it fails. It has not failed since: not in the last full run and not in the 30 rounds. **The cause is not known.**

In the same run one picture on Windows Server 2022 did not count, because the app was not in front. The checks now bring the window to the front the way a person would.

### No check yet

- Whether “Find an app” and the sorting on the page Apps give the right list, the tooltip of the tray icon, the links to the release notes and the source code, “Quit when the window is closed”, and “Release everything” in the small panel and in the menu of the tray icon.
- The question of the uninstaller when settings can’t be put back, and cancelling an uninstall or an update while a setting can’t be put back.
- **Without administrator rights.** The two parts that need them are to be printed as `SKIPPED`. The test machines always have these rights.

## What is new in 0.4.0-preview.4, and how it is checked

Whether these passed stands in [the results](#results-for-040-preview4) only.

- **Three programs from one source.** x64, Arm64 and x86 are built, and each has its own test program. The x86 one is tested on 64-bit Windows only and is not published.
- **The installer.** Which program it chooses, first installation, update over 0.2.0-preview.3 and 0.3.0-preview.1, an update whose program doesn’t start, one that is killed half way, too little space on the disk, and uninstalling. Cancelling has no check yet.
- **Scaling.** The installed window opens at 100 to 200%, as far as the machine offers it, and has the right dpi.
- **`--check-start`.** It has to end by itself within 90 seconds, and leave Windows’ settings alone.
- **Updates.** Choosing the version, stable or preview, never an older one. Wrong checksums, a file that is too large, a foreign host, a redirect to one, a download that was cut off and goes on. All with made-up answers in place of GitHub’s.
- **Graphics.** Which level is chosen for described PCs, that it follows battery saver on and off, and that after slow drawing automatic goes down one level at a time and stays there until the next start.

## What is not tested

Physical PCs tested: none.

Physical PCs, Windows 10, an ordinary Windows 11 on Intel or AMD, a real Arm laptop, 32-bit Windows, real graphics cards (NVIDIA too), batteries, sleep, fan controllers, several screens, scaling on a physical screen, scaling of 200% and more, whether all text fits at 125 to 175%, cancelling an installation or an update, a file that can’t be copied in the middle of one, and a screen reader or a real high contrast theme used by a person. What SmartScreen and Smart App Control really say about these files was not recorded either. Processor boost and the maximum processor state are read back, but virtual machines hide their effect on speed and heat. The [compatibility list](COMPATIBILITY.md) has the details.

Updating from inside the app is checked with stand-ins for GitHub and for the installer. Opening the real installer from the app was not tested.

## The website

`tests/site.mjs` opens the [website source](../site) in Chrome as a visitor with Windows, a Mac and a phone, and with reduced motion. It checks the first screen, the timed limit to try, light and dark, the Back button, a missing script, higher contrast and forced colours, movement while the page loads, the 3D instrument, every link and picture, that nothing downloads by itself, and that no request leaves the site. `tests/timeline.mjs` checks the tour without a browser, including the published camera path. `tests/budget.mjs` checks the simulated timed limit the same way: each button against what the app does, and its sentences against the app’s source.

Before the site goes online, `scripts/release.py check --online` compares the page with the release on GitHub: tag, commit, passed tests, links and names. From 0.4.0 on these are one installer and two ZIPs; earlier releases keep the names they had. It downloads every file and recalculates its checksum. If anything differs, the old page stays.

## Preview or stable

A tag `vX.Y.Z-preview.N` is published as a prerelease and `vX.Y.Z` as a stable release. Any other tag is refused, and so is one that differs from the version in `Common.props`, or whose results above are missing or still hold empty places. `scripts/release.py route` also refuses a stable tag as long as this page lists physical PCs as not tested, `RELEASE.md` calls the release a preview or physical PCs untested, or the line “Physical PCs tested” above names none. That line counts in one form only: `Physical PCs tested: 2: model, Windows 11 24H2, 2027-01-31; model, Windows 10 22H2, 2027-02-01.` For a stable release, `scripts/release.py check` also refuses website pages that still speak of a preview or of untested physical PCs. `tests/release.py` checks these rules and runs the publishing step with a stand-in for GitHub’s program.
