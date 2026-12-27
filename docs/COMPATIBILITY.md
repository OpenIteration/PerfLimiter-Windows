# Compatibility of PerfLimiter for Windows 0.4.0-preview.2

Three kinds of evidence, never mixed:

- **Physical PC**: a person ran it on a real computer. **There is none so far.**
- **Virtual machine**: the automated tests ran on real Windows, on a computer that is itself simulated. The effect was measured or read back there.
- **Simulated**: only the logic ran, with a described or made-up device.

**Untested** means that the code exists and nobody has tried it in that way yet. The virtual machine results named below are from 0.3.0-preview.1. Those of 0.4.0-preview.2 stand in [one place](TESTING.md#results-for-040-preview2). If you have a PC and 10 minutes, [this test](TESTING.md#test-it-on-your-pc-in-10-minutes) helps most.

## Windows

| System | Program | Physical PC | Virtual machine | Simulated |
| --- | --- | --- | --- | --- |
| Windows 11 on Intel or AMD | x64 | **Untested** | No machine with exactly this. Windows Server 2025 (build 26100) has the same base as Windows 11 24H2: passed with 0.3.0-preview.1 | – |
| Windows 11 on Arm, with .NET Framework 4.8.1 | Arm64, new in 0.4.0-preview.2 | **Untested** | [Results](TESTING.md#results-for-040-preview2) | – |
| Windows 11 on Arm, without it | x64, through Windows’ emulation | **Untested** | Enterprise 25H2, build 26200: the x64 program passed with 0.3.0-preview.1. Its very first start took 9 to 31 seconds there, later ones 1 to 2: Windows translates it first | – |
| Windows 10, version 1903 to 22H2 | x64 | **Untested** | **Untested.** Built for it; no test machine was available | – |
| Windows Server 2025, build 26100 | x64 | **Untested** | Passed with 0.3.0-preview.1 | – |
| Windows Server 2022, build 20348 | x64 | **Untested** | Passed with 0.3.0-preview.1 | – |
| Windows 10 on Arm | Arm64, only with .NET Framework 4.8.1 | **Untested** | **Untested** | – |
| 32-bit Windows, Windows before version 1903 | None | Not supported | The installer should say so and change nothing. **Untested**, because there is no such machine | – |

The x86 program is built and tested on 64-bit Windows only. It is not published.

## Installer and signature

| Question | Answer |
| --- | --- |
| Are the files signed? | **No.** Neither the installer nor the program has a publisher signature |
| What does Windows say? | SmartScreen may say “Windows protected your PC” and name an unknown publisher. Smart App Control, or the rules of a company, may block the files without a choice. Which PCs show what was not recorded |
| What should I do? | Leave your protections on. Compare the [SHA-256](../README.md#if-windows-warns-you) first. If Windows still blocks the file, this preview does not run on that PC |
| What does a matching checksum prove? | That the file is the one published in the project’s GitHub release. Not who built it |
| Which rights? | None beyond your own on Windows 11. Windows Server lets only administrators change power settings, so profiles do nothing there in an ordinary account; its own `powercfg` is refused too. Only the experimental NVIDIA power limit asks for an administrator, and Windows then names an unknown publisher too. That part is the same program file, started from your own folder, so allow it only on a PC you trust |
| What has to be there? | .NET Framework 4.8, which these versions of Windows contain. [The complete list](DEPENDENCIES.md) |

## Graphics of the app itself

This is about how PerfLimiter draws its own window, not about your games.

| Situation | What it does | Physical PC | Virtual machine | Simulated |
| --- | --- | --- | --- | --- |
| A usual graphics card | Shadows and transitions, as much as the PC can draw quickly | **Untested** | Not possible: these machines have none | [Results](TESTING.md#results-for-040-preview2) |
| No graphics acceleration, remote desktop, battery saver, animations off | Draws less by itself | **Untested** | [Results](TESTING.md#results-for-040-preview2) | [Results](TESTING.md#results-for-040-preview2) |
| The display driver makes trouble | **Draw without the graphics card**, in Settings and in the menu of the tray icon (right-click), draws without it. The menu can still be read if the window stays black | **Untested** | [Results](TESTING.md#results-for-040-preview2) | – |

## Hardware

**State** is about virtual machines and simulations. On a physical PC every row is untested.

| Part | What PerfLimiter does | State |
| --- | --- | --- |
| Intel and AMD processors | Use, speed, limit for apps | Virtual machine: tested on virtual Xeon and EPYC processors |
| | Limit for the whole processor (Windows calls it maximum processor state), processor boost off, profiles | Virtual machine: Windows takes and returns every value. **The effect on speed and heat is untested**, because virtual machines ignore these settings. “Check the effect” measures it on your PC |
| Processor power | Read, if Windows reports the energy meter | Untested |
| Processor temperature | Not available without a driver. A thermal zone of the firmware is shown separately, as a firmware zone, if there is one. It is never called the processor’s temperature | Untested |
| Any graphics card | Load, video memory, temperature, power share, fan speed: whatever its Windows driver reports | **Simulated**: adding up of the counters, with example values. Untested on a real card |
| NVIDIA | Power in watts, target of each fan, and a power limit from the card’s minimum up to the limit it had before, if the driver allows it. Many laptops don’t. The control is off until you allow experimental controls | **Simulated** |
| AMD Radeon, Intel graphics | Readings only. No power limit in this version | Untested |
| Battery | Charge, power, health, capacity, cycles, if the battery reports them | Untested. Without a battery: virtual machine, tested |
| Fans | See “Cooling & power” below | |
| Battery charge limit | No control. The app names the maker’s own tool | Not offered |
| Overclocking, voltage, temperature limits | Never touched | Not offered |

## Cooling & power

Five different questions, answered one by one. A “yes” in one column says nothing about the next.

| Device | Found | Read | Changed | Effect measured | Put back |
| --- | --- | --- | --- | --- | --- |
| Mainboard and laptop fans | The maker and model from the firmware’s description, tested on virtual machines and with described PCs | No. Windows has no reader for the sensor chip, and PerfLimiter installs no driver | No | – | – |
| 78 USB controllers and coolers (Corsair, NZXT, Aqua Computer) | By their exact USB number. Simulated; no real device yet | No, except for the next row | No | – | – |
| Corsair Commander PRO | As above | Speeds, probes and voltages when you press “Read this controller”. **Simulated** | A faster fan for up to 15 minutes is written, and **locked in this version** because no real controller was tested | Simulated | Simulated: time over, another program, lost signal, unplugged, crash |
| Graphics card fans | From the display driver | Speed, or the driver’s target per fan (NVIDIA). Simulated | No. A manual fan setting could stay behind if the program that made it is ended | – | – |
| NVIDIA power limit | From NVIDIA’s driver library | Simulated | Simulated. Lower only | **Not yet on a real card** | Simulated |
| Processor power, thermal zones, battery | From Windows | Untested on real hardware; the virtual machines report none | No | – | – |
| 12 V, 5 V, 3.3 V, water, flow | Not found by Windows | No number is shown | No | – | – |

For everything else the page names the official tool that fits. The [list](../data/tools.json) was checked on 22 December 2026. The website uses the same one.

**A physical test is the next step for the Commander PRO.** It needs: one case fan on one plug at a fixed setting, iCUE closed, and somebody next to the PC. It passes if the speed rises, the time ends, the earlier setting is read back, and the same happens after the app is killed and after the plug is pulled. No CPU cooler, no pump, and never slower.

## Physical test checklist

One run is one device on one PC, with somebody next to it. Write down the board and BIOS version, the Windows build, the driver version, the device’s USB number and revision, and its firmware.

1. **Discover.** The device appears once, with the right name. Its maker’s program closed, then running: the card says who manages it.
2. **Read.** Every speed, probe and voltage is compared with a second source (the maker’s tool, a tachometer or a meter). A missing wire shows as missing, not as zero.
3. **Write.** Only one case fan, only faster, only for the shortest time offered. No CPU cooler, no pump.
4. **Effect.** The speed rises within 12 seconds. A fan in a zero-RPM mode is noted as such.
5. **Recovery.** The earlier setting is read back after: the time ends, Restore automatic cooling, quitting, killing the app, sleep and wake, sign-out, a restart, a driver restart, and pulling the cable.
6. **Refusals.** With the maker’s program running, with two equal devices, and with an overheated or missing probe, nothing is written.

A step that was not run stays **pending**. A column is never filled from another column, from another model or from a simulation.

**Check again after a change.** A new BIOS or UEFI version, a new driver, a new device firmware or another hardware revision puts that model’s row back to pending until the steps were run again.

## Models

Every model on the list. **Simulated** is logic tested without the device; **pending** means nobody has tried it on the real one; – means PerfLimiter does not do it.

| Model | USB number | Discover | Read | Write | Effect | Recovery |
| --- | --- | --- | --- | --- | --- | --- |
| Corsair Commander PRO (fan controller) | 1b1c:0c10 | pending (simulated) | pending (simulated) | locked, pending (simulated) | pending | pending (simulated) |
| Corsair Commander CORE (fan controller) | 1b1c:0c1c | pending (simulated) | – | – | – | – |
| Corsair Commander CORE XT (fan controller) | 1b1c:0c2a | pending (simulated) | – | – | – | – |
| Corsair Commander ST (fan controller) | 1b1c:0c32 | pending (simulated) | – | – | – | – |
| Corsair Obsidian 1000D fan controller (fan controller) | 1b1c:1d00 | pending (simulated) | – | – | – | – |
| Corsair H100i Platinum (cooler) | 1b1c:0c18 | pending (simulated) | – | – | – | – |
| Corsair H100i Platinum SE (cooler) | 1b1c:0c19 | pending (simulated) | – | – | – | – |
| Corsair H115i Platinum (cooler) | 1b1c:0c17 | pending (simulated) | – | – | – | – |
| Corsair H60i Pro XT (cooler) | 1b1c:0c29 | pending (simulated) | – | – | – | – |
| Corsair H100i Pro XT (cooler) | 1b1c:0c20 | pending (simulated) | – | – | – | – |
| Corsair H115i Pro XT (cooler) | 1b1c:0c21 | pending (simulated) | – | – | – | – |
| Corsair H150i Pro XT (cooler) | 1b1c:0c22 | pending (simulated) | – | – | – | – |
| Corsair iCUE H100i Elite RGB (cooler) | 1b1c:0c35 | pending (simulated) | – | – | – | – |
| Corsair iCUE H115i Elite RGB (cooler) | 1b1c:0c36 | pending (simulated) | – | – | – | – |
| Corsair iCUE H150i Elite RGB (cooler) | 1b1c:0c37 | pending (simulated) | – | – | – | – |
| Corsair iCUE H100i Elite RGB (cooler) | 1b1c:0c40 | pending (simulated) | – | – | – | – |
| Corsair iCUE H150i Elite RGB (cooler) | 1b1c:0c41 | pending (simulated) | – | – | – | – |
| Corsair H80i GT (cooler) | 1b1c:0c02 | pending (simulated) | – | – | – | – |
| Corsair H100i GTX (cooler) | 1b1c:0c03 | pending (simulated) | – | – | – | – |
| Corsair H110i GTX (cooler) | 1b1c:0c07 | pending (simulated) | – | – | – | – |
| Corsair H80i v2 (cooler) | 1b1c:0c08 | pending (simulated) | – | – | – | – |
| Corsair H100i v2 (cooler) | 1b1c:0c09 | pending (simulated) | – | – | – | – |
| Corsair H115i (cooler) | 1b1c:0c0a | pending (simulated) | – | – | – | – |
| Corsair Lighting Node PRO (lighting only) | 1b1c:0c0b | pending (simulated) | – | – | – | – |
| Corsair Lighting Node CORE (lighting only) | 1b1c:0c1a | pending (simulated) | – | – | – | – |
| Corsair HX550i (power supply) | 1b1c:1c03 | pending (simulated) | – | – | – | – |
| Corsair HX650i (power supply) | 1b1c:1c04 | pending (simulated) | – | – | – | – |
| Corsair HX750i (power supply) | 1b1c:1c05 | pending (simulated) | – | – | – | – |
| Corsair HX850i (power supply) | 1b1c:1c06 | pending (simulated) | – | – | – | – |
| Corsair HX1000i (power supply) | 1b1c:1c07 | pending (simulated) | – | – | – | – |
| Corsair HX1200i (power supply) | 1b1c:1c08 | pending (simulated) | – | – | – | – |
| Corsair RM550i (power supply) | 1b1c:1c09 | pending (simulated) | – | – | – | – |
| Corsair RM650i (power supply) | 1b1c:1c0a | pending (simulated) | – | – | – | – |
| Corsair RM750i (power supply) | 1b1c:1c0b | pending (simulated) | – | – | – | – |
| Corsair RM850i (power supply) | 1b1c:1c0c | pending (simulated) | – | – | – | – |
| Corsair RM1000i (power supply) | 1b1c:1c0d | pending (simulated) | – | – | – | – |
| Corsair HX1000i (power supply) | 1b1c:1c1e | pending (simulated) | – | – | – | – |
| Corsair HX1500i (power supply) | 1b1c:1c1f | pending (simulated) | – | – | – | – |
| Corsair HX1200i (power supply) | 1b1c:1c23 | pending (simulated) | – | – | – | – |
| Corsair HX1200i (power supply) | 1b1c:1c27 | pending (simulated) | – | – | – | – |
| NZXT Smart Device (fan controller) | 1e71:1714 | pending (simulated) | – | – | – | – |
| NZXT Grid+ V3 (fan controller) | 1e71:1711 | pending (simulated) | – | – | – | – |
| NZXT Smart Device V2 (fan controller) | 1e71:2006 | pending (simulated) | – | – | – | – |
| NZXT Smart Device V2 (fan controller) | 1e71:200d | pending (simulated) | – | – | – | – |
| NZXT Smart Device V2 (fan controller) | 1e71:200f | pending (simulated) | – | – | – | – |
| NZXT H1 V2 (fan controller) | 1e71:2015 | pending (simulated) | – | – | – | – |
| NZXT RGB & Fan Controller (fan controller) | 1e71:2009 | pending (simulated) | – | – | – | – |
| NZXT RGB & Fan Controller (fan controller) | 1e71:200e | pending (simulated) | – | – | – | – |
| NZXT RGB & Fan Controller (fan controller) | 1e71:2010 | pending (simulated) | – | – | – | – |
| NZXT RGB & Fan Controller (fan controller) | 1e71:2011 | pending (simulated) | – | – | – | – |
| NZXT RGB & Fan Controller (fan controller) | 1e71:2019 | pending (simulated) | – | – | – | – |
| NZXT RGB & Fan Controller (fan controller) | 1e71:201f | pending (simulated) | – | – | – | – |
| NZXT RGB & Fan Controller (fan controller) | 1e71:2020 | pending (simulated) | – | – | – | – |
| NZXT Kraken X (X42 to X72) (cooler) | 1e71:170e | pending (simulated) | – | – | – | – |
| NZXT Kraken M22 (cooler) | 1e71:1715 | pending (simulated) | – | – | – | – |
| NZXT Kraken X (X53 to X73) (cooler) | 1e71:2007 | pending (simulated) | – | – | – | – |
| NZXT Kraken X (X53 to X73) (cooler) | 1e71:2014 | pending (simulated) | – | – | – | – |
| NZXT Kraken Z (cooler) | 1e71:3008 | pending (simulated) | – | – | – | – |
| NZXT Kraken (2023) (cooler) | 1e71:300e | pending (simulated) | – | – | – | – |
| NZXT Kraken Elite (2023) (cooler) | 1e71:300c | pending (simulated) | – | – | – | – |
| NZXT Kraken Elite (2024) (cooler) | 1e71:3012 | pending (simulated) | – | – | – | – |
| NZXT HUE 2 (lighting only) | 1e71:2001 | pending (simulated) | – | – | – | – |
| NZXT HUE 2 Ambient (lighting only) | 1e71:2002 | pending (simulated) | – | – | – | – |
| NZXT RGB Controller (lighting only) | 1e71:2012 | pending (simulated) | – | – | – | – |
| NZXT RGB Controller (lighting only) | 1e71:2021 | pending (simulated) | – | – | – | – |
| Aqua Computer aquaero (fan controller) | 0c70:f001 | pending (simulated) | – | – | – | – |
| Aqua Computer QUADRO (fan controller) | 0c70:f00d | pending (simulated) | – | – | – | – |
| Aqua Computer OCTO (fan controller) | 0c70:f011 | pending (simulated) | – | – | – | – |
| Aqua Computer poweradjust 3 (fan controller) | 0c70:f0bd | pending (simulated) | – | – | – | – |
| Aqua Computer D5 NEXT pump (cooler) | 0c70:f00e | pending (simulated) | – | – | – | – |
| Aqua Computer aquastream ULTIMATE pump (cooler) | 0c70:f00b | pending (simulated) | – | – | – | – |
| Aqua Computer aquastream XT pump (cooler) | 0c70:f0b6 | pending (simulated) | – | – | – | – |
| Aqua Computer high flow NEXT (sensor) | 0c70:f012 | pending (simulated) | – | – | – | – |
| Aqua Computer high flow (sensor) | 0c70:f003 | pending (simulated) | – | – | – | – |
| Aqua Computer LEAKSHIELD (sensor) | 0c70:f014 | pending (simulated) | – | – | – | – |
| Aqua Computer AMPINEL (sensor) | 0c70:f015 | pending (simulated) | – | – | – | – |
| Aqua Computer farbwerk (lighting only) | 0c70:f00a | pending (simulated) | – | – | – | – |
| Aqua Computer farbwerk 360 (lighting only) | 0c70:f010 | pending (simulated) | – | – | – | – |

## What was new in 0.3.0-preview.1

The checks for these passed on 26 December 2026 in [one run](https://github.com/OpenIteration/PerfLimiter-Windows/actions/runs/52036947093) on Windows 11, Windows Server 2025 and Windows Server 2022, all virtual machines. [How it is tested](TESTING.md) has the details, also about two checks of the small panel that Windows 11 did not reach. The last column is still open.

| Feature | What the checks covered | What stays untested |
| --- | --- | --- |
| Goals: a preview of every change, an end time, and only the goal’s own changes go back | The real power plan of the test machines, also after a crash and after a restore that failed | The effect on speed, heat, noise and battery time |
| Battery deadline: what the battery allows beside the recent use | Described batteries | Any real battery |
| Compare runs on the page Local AI | The shared cases of the Mac app, damaged files, the page with made-up figures | Measurements from a real graphics card and model |
| Replay of the past hour, and “What changed?” | Described readings, and the page with the readings of the test machines | Real sleep, real graphics and temperature readings |
| Search with Ctrl+K | Every result, in the window | A screen reader used by a person |
| “What Windows has now” on the Performance page: power source, plan, maximum processor state, processor boost, energy preference, and which values Windows has not taken, if any | The wording, against a described plan | Real laptops on battery, plans of PC makers |
| Two temperature graphs, graphics chip and firmware zone, each naming its sensor | Described sensors | Any real temperature sensor |
| Snooze for a memory warning, one hour or until PerfLimiter quits | A test program over its memory line, with the hour cut short | – |
| “Release everything” stays in force when PerfLimiter starts again, as long as the app has not been opened anew | A test program, with PerfLimiter’s engine started again | A real restart of Windows |
| Board version from the firmware, shown beside the board’s name | Described PCs | Which real boards fill it in |
| Official tool and publisher beside a graphics power limit, processor power or firmware zone that is not available | The window, where the machine has such a case | – |
| The report says when it was made and how the last restore of power settings ended | A test machine | – |
| Devices that are removed, and fan faults | Simulated lists and a simulated Commander PRO | Removing real hardware. Without the main window open, a removed graphics card stays listed until the next scan |
| Keep awake for one or four hours, with the time left, and the performance-core values of the power plan | The times, a described plan | A real PC that would go to sleep, processors with two kinds of cores |
| Battery totals with several packs or packs without units, and an 80% reminder that is off unless chosen | Described packs | Any real battery, the message on a real laptop |
| Installing 0.3.0-preview.1 over 0.2.0-preview.3 keeps the settings | The test machines on GitHub only | A person’s own PC |
| High contrast | The colors, with high contrast said to be on | A real high contrast theme, looked at by a person |
| The last effect check on the Overview, before and after, and its times marked on the processor graph | The card with made-up results; the marks of a real check on a test machine | How the marks read on a screen |
| Release or another choice during an effect check | Done within about a second on the test machines | – |
| The small panel: what is changed first, each with its own Release, then the profiles with their names | The real panel on the test machines, with a profile released from it | The Release button of an app limit there, touch |
| Undo for a deleted goal that stays, and Ctrl+Z | The window | A screen reader used by a person |
| A restore of power settings that is tried again every half minute | The record was blocked on purpose | What blocks it on a person’s PC |
| Several NVIDIA cards, each with its own limit | Two simulated cards | Any real card |
| Finding and pinning devices, and a box to type a number beside each slider | Described PCs and the window | A screen reader used by a person, touch |
| Who runs each device, what kind each value is, locked controls, “Restore pending”, the GPU power and compatibility sections, the cooling line of the small panel | Described PCs and a simulated Commander PRO | A real controller, a real graphics card |

## Situations

The states here are from the virtual machines, with 0.3.0-preview.1.

| Situation | State |
| --- | --- |
| Quit, second start, `--quit` from the installer | Tested |
| Release while an app has a saved rule | Tested: the running app is free, the rule stays saved and applies when the app is opened anew. It also stays free when PerfLimiter starts again |
| A limit for 15 minutes runs out | Tested with a shortened time |
| PerfLimiter crashes with an app limit or a profile on | Tested: the app limit is gone within half a second, the power plan within a few seconds |
| PerfLimiter and its recovery process both stop, as in a power cut | Tested: restored by the entry for the next sign-in |
| Sign-out, restart, shut down | Tested with the messages Windows sends to every window. No real restart |
| Another program changes the power plan in the meantime | Tested: that choice stays |
| Sleep and wake | **Untested** |
| 125% to 175% scaling | Not tested with 0.3.0-preview.1. From 0.4.0-preview.2 on, the installer’s check opens the window at each size that the virtual machine offers and compares its dpi: [results](TESTING.md#results-for-040-preview2). Whether all text fits there is not checked |
| Several screens, 200% scaling and more | **Untested.** Built for it; the test machines have one screen |
| High contrast themes | **Untested** |
| Games with anti-cheat software | **Untested.** Don’t limit such a game: its anti-cheat may object |
