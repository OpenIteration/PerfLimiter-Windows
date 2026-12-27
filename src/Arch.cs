// Which processor this program was built for, and which one Windows runs on.
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PerfLimiter
{
    internal static class Arch
    {
        internal const int X86 = 0x14C, X64 = 0x8664, Arm64 = 0xAA64;      // the numbers in the head of every program file
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool IsWow64Process2(IntPtr process, out ushort program, out ushort windows);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();

        internal static readonly int Program = Own(), Windows = Native();
        static int Own() { typeof(Arch).Module.GetPEKind(out _, out ImageFileMachine m); return (int)m; }
        // The program part of the answer is no help: for an x64 program on ARM64 it says the same as for one that needs no translation.
        static int Native()
        {
            try { if (IsWow64Process2(GetCurrentProcess(), out _, out ushort windows)) return windows; } catch (EntryPointNotFoundException) { }
            return Environment.Is64BitOperatingSystem ? X64 : X86;
        }
        internal static string Name(int machine) => machine switch { X64 => "x64", Arm64 => "ARM64", X86 => "x86", _ => "unknown (0x" + machine.ToString("X4") + ")" };
        /// An x64 processor runs x86 programs itself, so that is no emulation.
        internal static bool Emulated(int program, int windows) => program != windows && !(program == X86 && windows == X64);
        internal static string Say(int program, int windows) => $"Program: {Name(program)}. Windows: {Name(windows)}. Emulated: {(Emulated(program, windows) ? "yes, Windows translates the program while it runs" : "no")}.";

        /// The registry of the PC as Windows itself sees it. A 32-bit program would otherwise be shown another one under SOFTWARE.
        internal static RegistryKey LocalMachine() => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
    }
}
