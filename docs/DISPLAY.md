# Brightness and refresh rate: what was looked into

PerfLimiter does not read or change the display. This note records what Windows offers, for a later decision. Nothing below was tried on a PC.

| What | Windows offers | Open points |
| --- | --- | --- |
| Brightness of a built-in panel | The WMI classes `WmiMonitorBrightness` (read) and `WmiMonitorBrightnessMethods` (set), in `root\wmi` | Not offered by every panel or driver. Adaptive brightness and the maker's tool can change it again at once |
| Brightness of an external monitor | The Monitor Configuration API (`GetMonitorBrightness`, `SetMonitorBrightness`), which talks DDC/CI | Only if the monitor supports it and has it switched on. Docks and adapters can drop it. Some monitors answer slowly or wrongly |
| Refresh rate | `EnumDisplaySettingsEx` and `ChangeDisplaySettingsEx` | A change blanks the screen for a moment. A mode that the screen cannot show needs a timed way back |
| Display off after a while | A power plan value, like the ones PerfLimiter already writes | Simplest to restore, as the journal for power values exists |

Before any of these is added: read the value first, keep it on disk before changing it, put it back on release, and test on a real laptop and a real external monitor.
