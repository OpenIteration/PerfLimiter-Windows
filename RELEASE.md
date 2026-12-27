This version adds Goals, Replay, Compare runs and a search, and makes Release more reliable. If you use 0.2.0-preview.3, quit it, then run the new installer or replace the file. Your settings stay.

**New since 0.2.0-preview.3**
- **Goals** set the PC up for local AI, a build, gaming, quiet, a video export or a battery deadline, for as long as you need it. You see every change, its cost and its end before it starts. When the goal ends, only what it changed goes back.
- **Replay** looks back through the past hour on one time axis: move the time cursor, step between events, pin two moments, or read a table. “What changed?” compares a span with the time just before it. Replay never changes a setting.
- **Compare runs**, on the new page Local AI, reads your own measurements and shows which GPU target kept the speed you need with the least chip power. It starts no model and changes nothing. [Guide](https://github.com/OpenIteration/PerfLimiter-Windows/blob/main/docs/compare-runs.md).
- **Ctrl+K** finds pages, controls and running apps. If something can’t be used, it says why.
- **The small panel** by the clock starts with what is changed, each with its time left and its own button to end it.
- The Overview shows what goes back and what stays before you stop a goal or release something.
- Performance shows the power settings Windows has now, and what was asked for but is not in force.
- With the profile Local AI, keep the PC awake for one or four hours. Snooze a memory alert for an hour. Get a reminder at 80% battery. PerfLimiter can’t stop the charging.
- Cooling & power: find and pin devices, see who runs each one, and compare with the BIOS using a checklist.

**Fixed since 0.2.0-preview.3**
- A saved limit applies when its app is closed and opened again right after “Release everything”. A released app stays free when PerfLimiter starts again.
- If Windows refuses to take one limit off, everything else goes back all the same.
- Release no longer waits for “Check the effect” to finish, and power settings that can’t be put back are tried again every half minute.
- A limit for 15 minutes no longer replaces the percentage you saved.
- `--report` only reads. Before, it could take back the settings of a running PerfLimiter.
- A fault is said once and stays in view while it lasts. Changing pages no longer leaves memory behind.
- Pressing Apply for the NVIDIA power limit during a release could end PerfLimiter.
- “Check the effect” says why it stopped. “Every time this app runs” says whether the rule is really saved.
- The hour graphs no longer mix readings from before and after a sleep or a gap.

**This is an unsigned preview.** It passed its automated tests on virtual machines with Windows 11, Windows Server 2025 and Windows Server 2022. Windows 10 and physical PCs are untested, and with them real NVIDIA cards, batteries, sleep and fan controllers. SmartScreen may warn you about an unknown publisher. Leave your Windows protections on and compare the SHA-256 first.

**Download**
- `…-x64-Setup.exe` installs for you only, without administrator rights.
- `…-x64.zip` is the same program without an installer.
- For Windows 11, or Windows 10 version 1903 and later, 64-bit Intel or AMD.

**Known limits**
- No fan control, no charge limit, no power limit for AMD and Intel graphics. The app names the tool that fits. Reading a Corsair Commander PRO has only been tested with a simulated one.
- The NVIDIA power limit has only been tested with a simulated card. It is off until you allow experimental controls.
- What goals and profiles do to speed, heat and battery time has not been measured: virtual machines hide it. “Check the effect” measures it on your PC.
- Most PCs report no CPU temperature to programs without a driver. PerfLimiter installs none.
- Apps that run as administrator can’t be limited.

[Everything that is new](https://github.com/OpenIteration/PerfLimiter-Windows/blob/main/CHANGELOG.md) · [Compatibility](https://github.com/OpenIteration/PerfLimiter-Windows/blob/main/docs/COMPATIBILITY.md) · [How it is tested](https://github.com/OpenIteration/PerfLimiter-Windows/blob/main/docs/TESTING.md) · [Mac downloads](https://github.com/OpenIteration/PerfLimiter/releases/latest)

PerfLimiter is free and open source. If it helps you, you can [buy the developer a beer](https://openiteration.github.io/PerfLimiter/#support). It is optional and unlocks nothing.
