# What is new in PerfLimiter for Windows

Notes of earlier versions are on the [releases page](https://github.com/OpenIteration/PerfLimiter-Windows/releases).

## 0.4.0-preview.4

**This is an unsigned preview, tested on virtual machines only.** No physical PC was tested, and so no real NVIDIA card, no battery, no sleep and no fan controller. Windows 10 is untested too. [How it was tested, and the run that publishes it](docs/TESTING.md#results-for-040-preview4).

### What you can do now

- **Use one installer on every supported PC.** `PerfLimiter-Setup.exe` contains the program for Intel and AMD and the one for Arm, and picks the right one. It installs for you only, asks for no administrator rights and needs no network.
- **Run PerfLimiter on Windows 11 on Arm without emulation**, if .NET Framework 4.8.1 is there. Otherwise the installer takes the x64 program, which Windows 11 runs through its emulation.
- **Update from inside the app.** In Settings, press **Check now**, or switch on the daily look. Then press **Download**, see the progress, and cancel or go on later if you want. The file has to match the checksum that GitHub gives and the published `.sha256` before it can be opened. PerfLimiter puts everything back first, then the installer opens where you can see it. A portable copy gets a link to the ZIP instead.
- **Choose which versions you hear about:** stable ones only, or previews too.
- **Choose how much is drawn:** by itself, or ultra, balanced or light. A switch draws without the graphics card, for PCs whose display driver makes trouble.

### What is better

- **An update that doesn’t start is taken back.** The installer tries the new program before it finishes, and otherwise puts the earlier one back.
- **The graphics step down by themselves** when drawing takes too long, over remote desktop, while saving battery, and when Windows’ animations are off.
- **32-bit Windows and Windows before version 1903** get a clear message from the installer, and nothing is changed.

- **Starting PerfLimiter right after a crash works.** Before, the new copy could end without a word while Windows was still clearing up the old one.

### For people who look closer

- The ZIPs are now two: `…-x64.zip` and `…-arm64.zip`.
- `PerfLimiter.exe --check-start` tries whether the program can start, shows no window and changes no Windows setting. It ends with 0 if all is well.
- [What PerfLimiter depends on](docs/DEPENDENCIES.md), and why nothing is bundled.
- [A test for your own PC](docs/TESTING.md#test-it-on-your-pc-in-10-minutes) that takes 10 minutes.

## 0.3.0-preview.1

**This is an unsigned preview, tested on virtual machines only:** Windows 11, Windows Server 2025 and Windows Server 2022. No physical PC was tested, and so no real NVIDIA card, no battery, no sleep and no fan controller. Windows 10 is untested too. [What was tested and how](docs/TESTING.md).

### What you can do now

- **Goals.** Set the PC up for local AI, a build, gaming, quiet, a video export or a battery deadline, for as long as you need it. Before anything changes, the page shows every value from and to, what speaks against it, what it costs and when it ends. When the goal ends, only what it changed goes back, and a profile or limit from before is on again.
- **Your own goals.** Edit, save, duplicate and delete them. Undo stays until you close the message, and Ctrl+Z does the same. Each setting can be left unchanged.
- **Battery deadline.** See whether the battery lasts until the time you choose, going by the recent use. That figure is a comparison and is never set as a limit. The goal itself saves power with a lower processor state and boost off.
- **Replay.** Look back through the past hour on one time axis: move the time cursor, step between events, pin two moments, or read the same as a table. Replay never changes a setting.
- **What changed?** Compare a span of time with the same length just before it. Events are listed as coincidence, never as a cause.
- **Compare runs**, on the new page Local AI. Open your own measurements of a local model and see which GPU target kept the speed you need with the least chip power. The answer comes first, the details below it. It says when a difference is too small to be certain. It starts no model, changes no setting, stores nothing and sends nothing. One published example from an M4 Max Mac is included, as history: nothing in it can be applied to a PC. [Guide](docs/compare-runs.md).
- **Search with Ctrl+K.** Type a word and go to the page, the control or the running app. If something can’t be used right now, it says why.
- **A small panel that starts with what is changed.** Each limit, profile or goal stands there with its time left and its own button to end it. Below are “Release everything” and the profiles with their names. CPU and memory lead to their page. If something is refused, the reason stays until your next choice.
- **A clearer Overview.** What is changed comes first. Graphs appear only for what your PC reports; the rest is named in one line.
- **What goes back, and what stays.** The Overview shows it before you stop a goal, release an app or release everything. A restore that failed stands first, with “Try again”.
- **What Windows has now.** Performance shows the power settings that are really in force, and what was asked for but is not.
- **Check the effect** keeps its last result on the Overview, before and after.
- **Keep the PC awake** for one or four hours with the profile Local AI. Before, it was always until you released it.
- **Will a local AI model fit in video memory?** An estimate from four numbers of the model, on the page Local AI.
- **Memory alerts** can be snoozed for an hour, and say whether they last until PerfLimiter quits or are saved.
- **Battery:** several packs are added up, and a reminder at 80% can be switched on. PerfLimiter can’t stop the charging.
- **Cooling & power:** find a device, pin it to the top, see who runs it, compare with the BIOS using a checklist to copy, and note fans that have only a power cable. Faster fans stay locked until a real controller was tested.
- **Type a number** beside a slider. The NVIDIA power limit also shows the card’s default limit.

### Fixed

- Release takes about a second during “Check the effect”. Before, it had to wait up to about seven seconds. Another choice ends the check too.
- If power settings can’t be put back, PerfLimiter tries again every half minute. Before, it waited for its next start.
- A limit for 15 minutes no longer replaces the percentage you saved for that app.
- A compatibility report made with `--report` only reads. Before, it could take back the settings of a PerfLimiter that was running.
- A reading that keeps failing brings one message instead of a new one each time, and the fault stays in view until it is over.
- A Windows counter that is missing when PerfLimiter starts is found later.
- Changing pages many times no longer leaves a little memory behind each time.
- With several NVIDIA cards, each one has its own limit. A card that another Windows account has lowered is left alone. Tested with simulated cards only.
- A saved limit now applies when its app is closed and opened again right after “Release everything”. An app you released stays free when PerfLimiter starts again.
- If Windows refuses to take one limit off, the power plan, the graphics card and the fan go back all the same. The recovery process tries again after PerfLimiter quits.
- A saved rule is no longer lost when the recovery process ends and can’t be started again at once. PerfLimiter says so and tries again.
- Pressing Apply for the NVIDIA power limit during a release could end PerfLimiter. It now says that the limit was released meanwhile.
- “Check the effect” says why it stopped, instead of saying that there is nothing to compare.
- “Every time this app runs” can be switched on before Limit CPU, and the words under it say whether the rule is really saved. After “Forget the saved rule” it goes off with a memory alert set too, and the alert stays.
- If two people are signed in, only one PerfLimiter changes the power plan. The other one says so.
- The hour graphs no longer mix readings from before and after a sleep or a gap into one average.
- Graphics chip and firmware zone are two separate temperatures, each with the name of its sensor. A firmware zone is never called the processor’s temperature.
- A typed size such as 4.5 or 4,5 GB is understood whatever region is set in Windows.
- Messages in the window are announced to screen readers. Nobody has tried it with a screen reader yet.

### Good to know when you update

- Your settings stay. The new version was installed over 0.2.0-preview.3 on the test machines.
- Goals are changes for some time. The profiles on Performance work as before.
- If only a memory alert was saved for an app, “Every time this app runs” is now off for it. The alert stays saved.

### Website

- Try a timed limit on a simulated PC: hold an export to half the processor for 15 minutes, and see what Release and Forget do.
- Drag a before and after comparison with a mouse, a finger or the arrow keys.
- New guides for gaming PCs and laptops, light pages for a light system, and better layouts for phones and very wide windows.
- The first screen says whom the app helps, what it needs and how far it is tested.

### For developers

- `vX.Y.Z-preview.N` is published as a prerelease and `vX.Y.Z` as stable. A stable release is refused until a physical PC is named as tested.
- [A list of all features](docs/FEATURES.md) with their tests and evidence.
