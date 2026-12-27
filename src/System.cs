// Start with Windows. Off until the person switches it on.
using System;
using Microsoft.Win32;

namespace PerfLimiter
{
    internal static class Startup
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Allowed = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", Name = "PerfLimiter";
        static string Command => "\"" + Processes.OwnPath + "\" --tray";
        internal static bool On
        {
            get { using var k = Registry.CurrentUser.OpenSubKey(Key); return string.Equals(k?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase) && !Off; }
            set { using var k = Registry.CurrentUser.CreateSubKey(Key); if (value) { k.SetValue(Name, Command); using var a = Registry.CurrentUser.OpenSubKey(Allowed, true); a?.DeleteValue(Name, false); } else k.DeleteValue(Name, false); }
        }
        // Switched off in Task Manager or in the Windows settings.
        static bool Off { get { using var a = Registry.CurrentUser.OpenSubKey(Allowed); return a?.GetValue(Name) is byte[] { Length: > 0 } b && (b[0] & 1) == 1; } }
    }
}
