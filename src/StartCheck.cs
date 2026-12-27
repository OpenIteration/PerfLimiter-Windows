// --check-start: can this program start on this PC? For the installer, before it calls an update good.
// It reads the settings, takes one reading and builds the window without showing it. It changes nothing in Windows, starts
// no recovery process and neither needs nor disturbs a running copy. One line says how it went.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace PerfLimiter
{
    internal static class StartCheck
    {
        // Not 2: that is what a program says that doesn't know this switch.
        internal const int Failed = 1, Late = 4;
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, uint code);

        // Where the line goes if nobody gave the program an output.
        internal static string Note => Path.Combine(Path.GetTempPath(), "PerfLimiter-check-start.txt");
        static volatile string step = "the start"; static volatile int code; static int said;
#if TESTS
        internal static int Hold, HoldLine;      // milliseconds that a check makes the start hang, and the writing of the line
#endif
        /// Long: the very first start of a new file took over 17 seconds on a slow PC, and then the installer takes a good update back.
        internal static int Run(int limit = 90000)
        {
            var clock = Stopwatch.StartNew();
            // Ends the program from outside, whatever hangs: a driver, a scanner, or the end of the program itself.
            new Thread(() =>
            {
                Thread.Sleep(limit); bool first = First();
                // The line may hang as well, so it gets a second and no more.
                if (first) { var line = new Thread(() => Write("took too long at " + step)) { IsBackground = true }; line.Start(); line.Join(1000); }
                TerminateProcess(GetCurrentProcess(), (uint)(first ? Late : code));
            }) { IsBackground = true }.Start();
            // The line of an earlier check must not pass for this one's if this one never gets to say anything. After the
            // line above, so that a TEMP folder that hangs is under the time limit too.
            try { File.Delete(Note); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            try
            {
                Try(); step = "the end";
                Say(FormattableString.Invariant($"passed after {clock.Elapsed.TotalSeconds:0.0} s"));
            }
            catch (Exception e)
            {
                var why = e.GetBaseException(); code = Failed;
                Say("failed at " + step + ": " + why.GetType().Name + ", " + why.Message.Replace("\r", "").Replace("\n", " "));
            }
            return code;
        }
        static void Try()
        {
            step = "the settings"; if (!new Settings().Written) throw new IOException("The settings file can't be read.");
#if TESTS
            Thread.Sleep(Hold);
#endif
            step = "the first reading"; using var engine = new Engine(only: true); engine.Sample();
            if (engine.Now.MemoryTotal <= 0 || engine.Now.Processes == 0) throw new InvalidOperationException("Windows gave no memory size or no list of programs.");
            step = "the window"; using var never = new ManualResetEvent(false); var shell = new Ui.Shell(never, never, true, engine); var window = new Ui.MainWindow(shell);
            new WindowInteropHelper(window).EnsureHandle();      // a real window of Windows, not shown
            var all = (UIElement)window.Content; var size = new Size(window.Width, window.Height); all.Measure(size); all.Arrange(new Rect(size));
            shell.App.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);      // what the window has put off until later
            window.Close();
        }
        /// True for the first who has something to say; there is only one line.
        static bool First() => Interlocked.Exchange(ref said, 1) == 0;
        static void Say(string how) { if (First()) Write(how); }
        static void Write(string how)
        {
#if TESTS
            Thread.Sleep(HoldLine);
#endif
            try
            {
                byte[] line = new UTF8Encoding(false).GetBytes("PerfLimiter " + Program.Version + " " + Arch.Name(Arch.Program) + ", start check: " + how + Environment.NewLine);
                // A program with windows has an output only if whoever started it gave it one.
                using var to = Console.OpenStandardOutput();
                if (to != Stream.Null) { to.Write(line, 0, line.Length); to.Flush(); }
                else File.WriteAllBytes(Note, line);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }      // the exit code still tells
        }
    }
}
