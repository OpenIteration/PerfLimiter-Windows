Preview 3 makes putting your settings back more reliable. If you use 0.2.0-preview.1, please update: quit it, then run the new installer or replace the file. There is no preview 2: its tests found these problems before it was published.

**Fixed since 0.2.0-preview.1**
- If another program, such as a virus scanner, held the file with your original power settings open at the wrong moment, that file could be lost, and the settings would not come back by themselves. It is now kept, and PerfLimiter tries again.
- If the power settings were restored outside the app, it could go on showing a profile that was no longer on. It now goes back to Balanced and tells you.
- Changing pages quickly built up threads and handles. App pictures are now read once.

**New since 0.2.0-preview.1**
- **Cooling & power** looks at the fans, USB controllers, graphics cards and sensors your PC reports. For each one it says what it can read, what it can change, and which official tool fits otherwise. The scan only reads.
- A limit for one app can end by itself after 15 minutes.
- **Release** keeps your saved rules. The app you are using is free at once, and the rule applies again when you open the app anew. **Forget the saved rule** deletes it.
- The temperature on the overview always comes from one named sensor. If that sensor changes, the graph starts a new line.
- “Maximum processor state” replaces “speed”: Windows takes it as a policy, and your processor may run at another speed.
- The NVIDIA power limit is off until you allow experimental controls. It never goes above the limit your card had before.
- A memory alert comes at most every 10 minutes for one app.

**This is an unsigned preview.** It passed its automated tests on virtual machines with Windows 11, Windows Server 2025 and Windows Server 2022. Windows 10 and physical PCs are untested. SmartScreen may warn you about an unknown publisher. Leave your Windows protections on and compare the SHA-256 first.

**Download**
- `…-x64-Setup.exe` installs for you only, without administrator rights.
- `…-x64.zip` is the same program without an installer.
- For Windows 11, or Windows 10 version 1903 and later, 64-bit Intel or AMD.

**New since 0.1.0-preview.1**
- A new app: Windows 11 look in dark and light, a small panel next to the clock, and an installer.
- A CPU limit now covers all processes of an app, several apps at once, and can apply every time an app runs.
- Balanced, Gaming, Local AI, Quiet and Power saving, or your own limit for the whole processor. “Check the effect” measures the difference.
- CPU speed, video memory, battery health, and one hour of history. Temperature, power and fan speed where the PC reports them.
- A list of what works on your PC, with the reason if something doesn’t.
- Your Windows settings go back when you quit, after a crash, and after a power cut at the next sign-in.
- Start with Windows and an update check. Both are off until you switch them on.

**Known limits**
- No fan control, no charge limit, no power limit for AMD and Intel graphics. The app names the tool that fits. Reading a Corsair Commander PRO is new and has only been tested with a simulated one.
- The NVIDIA power limit has only been tested with a simulated card.
- Most PCs report no CPU temperature to programs without a driver. PerfLimiter installs none.
- Apps that run as administrator can’t be limited.

[Compatibility](https://github.com/OpenIteration/PerfLimiter-Windows/blob/main/docs/COMPATIBILITY.md) · [How it is tested](https://github.com/OpenIteration/PerfLimiter-Windows/blob/main/docs/TESTING.md) · [Mac downloads](https://github.com/OpenIteration/PerfLimiter/releases/latest)

PerfLimiter is free and open source. If it helps you, you can [buy the developer a beer](https://openiteration.github.io/PerfLimiter/#support). It is optional and unlocks nothing.
