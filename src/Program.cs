using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

[assembly: ComVisible(false)]
// Every library called from here is one of Windows' own or lies beside them.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace PerfLimiter
{
    internal static class Program
    {
        internal const string WakeName = @"Local\PerfLimiter.Wake.v1", QuitName = @"Local\PerfLimiter.Quit.v1";

        [STAThread]
        internal static int Main(string[] args)
        {
            switch (args.Length == 0 ? "" : args[0])
            {
                case "" or "--tray": return Start(args.Length > 0);
                case "--guard": return Guard.Run();
                case "--gpu-agent" when args.Length == 2: return GpuAgent.Main(args[1]);
                case "--restore": return PowerPlan.RestoreForSure() ? 0 : 3;
                case "--quit": return Quit();
                case "--check-start": return StartCheck.Run();
                case "--report" when args.Length == 2: File.WriteAllText(args[1], Report.Make()); return 0;
                default: return 2;
            }
        }
        static int Start(bool hidden)
        {
            EventWaitHandle wake; bool first;
            try { wake = new EventWaitHandle(false, EventResetMode.AutoReset, WakeName, out first); }
            catch (UnauthorizedAccessException)
            {
                // A copy that was started as administrator can't be called from here.
                if (!hidden) System.Windows.MessageBox.Show("PerfLimiter is already running as administrator. Open or quit it from its icon next to the clock.", "PerfLimiter", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                return 0;
            }
            using var held = wake;
            if (!first) { if (!hidden) wake.Set(); return 0; }
            using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitName);
            return new Ui.Shell(wake, quit, hidden).Go();
        }
        // For the installer: ask a running copy to put everything back and leave.
        static int Quit()
        {
            for (int i = 0; i < 80; i++)
            {
                bool runs;
                try
                {
                    runs = EventWaitHandle.TryOpenExisting(WakeName, out var wake); wake?.Dispose();
                    if (runs && i % 10 == 0 && EventWaitHandle.TryOpenExisting(QuitName, out var quit)) using (quit) quit.Set();
                }
                catch (UnauthorizedAccessException) { return 1; }      // it runs as administrator and can't be asked from here
                if (!runs) return PowerPlan.RestoreForSure() ? 0 : 3;
                Thread.Sleep(150);
            }
            return 1;
        }
        internal static string Version => FileVersionInfo.GetVersionInfo(Processes.OwnPath).ProductVersion;
    }
}
