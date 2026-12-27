One installer now fits every supported PC: `PerfLimiter-Setup.exe` works on Intel, AMD and Arm. Open it over 0.2.0-preview.3 or 0.3.0-preview.1 and your settings stay.

**New since 0.3.0-preview.1**
- **One installer, `PerfLimiter-Setup.exe`.** It picks the right program for your processor, installs for you only and needs neither administrator rights nor a network.
- **A program for Windows 11 on Arm**, in the installer and as a ZIP of its own.
- **A failed update goes back.** The installer tries out the new program before it finishes. If it doesn’t start, the program you had is put back.
- **Updates from inside the app**, if you want them. Press Check now, or switch on the daily look, which is off at first. A download starts only when you press its button, and you can cancel and resume it. Before the installer can open, the file has to match the checksums published on GitHub. A portable copy gets a link to the new ZIP instead.
- **Choose stable versions only, or previews too.**
- **Graphics that fit the PC.** Shadows and transitions step down by themselves on a slow PC, over remote desktop or while saving battery. You can also choose a level, or drawing without the graphics card.

**This is an unsigned preview.** The automated tests ran on virtual machines only. These files were published after a run of exactly this commit in which no test failed: [the run](https://github.com/OpenIteration/PerfLimiter-Windows/actions/workflows/windows.yml?query=branch%3Av0.4.0-preview.1), and [what it covers](https://github.com/OpenIteration/PerfLimiter-Windows/blob/main/docs/TESTING.md#results-for-040-preview1). Windows 10 and physical PCs are untested, and with them real NVIDIA cards, batteries, sleep and fan controllers. If you have 10 minutes, [this short test on your PC](https://github.com/OpenIteration/PerfLimiter-Windows/blob/main/docs/TESTING.md#test-it-on-your-pc-in-10-minutes) helps most.

**Download**
- `PerfLimiter-Setup.exe`: the installer, for everybody.
- `…-x64.zip`: the program without an installer, for Intel and AMD.
- `…-arm64.zip`: the same for Windows 11 on Arm with .NET Framework 4.8.1.
- For Windows 11, or on Intel and AMD also Windows 10 version 1903 and later, 64-bit. Nothing else has to be installed there. Windows 10 on Arm can only work if .NET Framework 4.8.1 has been installed, and is untested.
- Updating a portable copy: choose Quit first, then put the new `PerfLimiter.exe` where the old one is. Your settings stay.

**If Windows warns you:** the files are not signed, so SmartScreen may say “Windows protected your PC” and name an unknown publisher. Your browser may hold the download back first and say that it isn’t commonly downloaded. You can keep the file to check it; don’t open it before that. Leave your protections on. Run `Get-FileHash .\PerfLimiter-Setup.exe` in PowerShell and compare the result with the `.sha256` file below: open that one with Notepad and take the 64 characters before the file name. Capital and small letters don’t matter. If they differ, delete the file. A match shows that the file is the one published here, not who made it.

**Known limits**
- No fan control, no charge limit, no power limit for AMD and Intel graphics. The app names the tool that fits. Reading a Corsair Commander PRO has only been tested with a simulated one.
- The NVIDIA power limit has only been tested with a simulated card. It is off until you allow experimental controls.
- What goals and profiles do to speed, heat and battery time has not been measured: virtual machines hide it. “Check the effect” measures it on your PC.
- Most PCs report no CPU temperature to programs without a driver. PerfLimiter installs none.
- Apps that run as administrator can’t be limited.
- There is no version for 32-bit Windows.

[Everything that is new](https://github.com/OpenIteration/PerfLimiter-Windows/blob/main/CHANGELOG.md) · [Compatibility](https://github.com/OpenIteration/PerfLimiter-Windows/blob/main/docs/COMPATIBILITY.md) · [What it depends on](https://github.com/OpenIteration/PerfLimiter-Windows/blob/main/docs/DEPENDENCIES.md) · [How it is tested](https://github.com/OpenIteration/PerfLimiter-Windows/blob/main/docs/TESTING.md) · [Mac downloads](https://github.com/OpenIteration/PerfLimiter/releases/latest)

PerfLimiter is free and open source. If it helps you, you can [buy the developer a beer](https://openiteration.github.io/PerfLimiter/#support). It is optional and unlocks nothing.
