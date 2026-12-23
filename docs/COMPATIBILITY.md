# Compatibility of PerfLimiter for Windows 0.2.0-preview.3

**Tested** means that the feature ran in the automated tests of this version and its effect was measured or read back. **Simulated** means that only the logic was tested, without the hardware. **Untested** means that the code exists and nobody has tried it on such a PC yet. If you try one, the report on the page This PC is the best thing to [send](https://github.com/OpenIteration/PerfLimiter-Windows/issues/new).

## Windows

| System | State |
| --- | --- |
| Windows 11 Enterprise 25H2, build 26200 | Tested on a virtual Arm machine, where Windows runs this x64 program through its emulation |
| Windows Server 2025, build 26100 (same base as Windows 11 24H2) | Tested, virtual machine |
| Windows Server 2022, build 20348 | Tested, virtual machine |
| Windows 11 on a physical Intel or AMD PC | **Untested** |
| Windows 10, version 1903 to 22H2 | **Untested.** Built for it; no test machine was available |
| 32-bit Windows, Windows 10 before 1903 | Not supported |

## Hardware

| Part | What PerfLimiter does | State |
| --- | --- | --- |
| Intel and AMD processors | Use, speed, limit for apps | Tested on virtual Xeon and EPYC machines |
| | Limit for the whole processor (Windows calls it maximum processor state), boost off, profiles | Tested that Windows takes and returns every value. **The effect on speed and heat is untested**, because virtual machines ignore these settings. “Check the effect” measures it on your PC |
| Processor power | Read, if Windows reports the energy meter | Untested |
| Processor temperature | Not available without a driver. A thermal zone of the firmware is shown under that name, if there is one | Untested |
| Any graphics card | Load, video memory, temperature, power share, fan speed: whatever its Windows driver reports | Adding up of the counters tested with example values. Untested on a real card |
| NVIDIA | Power in watts, target of each fan, and a power limit from the card’s minimum up to the limit it had before, if the driver allows it. Many laptops don’t. The control is off until you allow experimental controls | **Simulated** |
| AMD Radeon, Intel graphics | Readings only. No power limit in this version | Untested |
| Battery | Charge, power, health, capacity, cycles, if the battery reports them | Untested. PCs without a battery: tested |
| Fans | See “Cooling & power” below | |
| Battery charge limit | No control. The app names the maker’s own tool | Not offered |
| Overclocking, voltage, temperature limits | Never touched | Not offered |

## Cooling & power

Five different questions, answered one by one. A “yes” in one column says nothing about the next.

| Device | Found | Read | Changed | Effect measured | Put back |
| --- | --- | --- | --- | --- | --- |
| Mainboard and laptop fans | The maker and model from the firmware’s description, tested on virtual machines and with described PCs | No. Windows has no reader for the sensor chip, and PerfLimiter installs no driver | No | – | – |
| 78 USB controllers and coolers (Corsair, NZXT, LIAN LI, Aqua Computer) | By their exact USB number. Simulated; no real device yet | No, except for the next row | No | – | – |
| Corsair Commander PRO | As above | Speeds, probes and voltages when you press “Read this controller”. **Simulated** | A faster fan for up to 15 minutes is written, and **locked in this version** because no real controller was tested | Simulated | Simulated: time over, another program, lost signal, unplugged, crash |
| Graphics card fans | From the display driver | Speed, or the driver’s target per fan (NVIDIA). Simulated | No. A manual fan setting could stay behind if the program that made it is ended | – | – |
| NVIDIA power limit | From NVIDIA’s driver library | Simulated | Simulated. Lower only | **Not yet on a real card** | Simulated |
| Processor power, thermal zones, battery | From Windows | Untested on real hardware; the virtual machines report none | No | – | – |
| 12 V, 5 V, 3.3 V, water, flow | Not found by Windows | No number is shown | No | – | – |

For everything else the page names the official tool that fits. The [list](../data/tools.json) was checked on 22 December 2026. The website uses the same one.

**A physical test is the next step for the Commander PRO.** It needs: one case fan on one plug at a fixed setting, iCUE closed, and somebody next to the PC. It passes if the speed rises, the time ends, the earlier setting is read back, and the same happens after the app is killed and after the plug is pulled. No CPU cooler, no pump, and never slower.

## Situations

| Situation | State |
| --- | --- |
| Quit, second start, `--quit` from the installer | Tested |
| Release while an app has a saved rule | Tested: the running app is free, the rule stays saved and applies when the app is opened anew |
| A limit for 15 minutes runs out | Tested with a shortened time |
| PerfLimiter crashes with an app limit or a profile on | Tested: the app limit is gone within half a second, the power plan within a few seconds |
| PerfLimiter and its recovery process both stop, as in a power cut | Tested: restored by the entry for the next sign-in |
| Sign-out, restart, shut down | Tested with the messages Windows sends to every window. No real restart |
| Another program changes the power plan in the meantime | Tested: that choice stays |
| Sleep and wake | **Untested** |
| Several screens, 125% to 200% scaling | **Untested.** Built for it; the test machines have one screen at 100% |
| High contrast themes | **Untested** |
| Games with anti-cheat software | **Untested.** Don’t limit such a game: its anti-cheat may object |
