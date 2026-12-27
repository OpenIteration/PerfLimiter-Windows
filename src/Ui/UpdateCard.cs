// The part of the page Settings about newer versions. It shows what stands in the Updater and passes the buttons on.
using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PerfLimiter.Ui
{
    internal sealed class UpdateCard : StackPanel
    {
        readonly Shell shell; readonly Action draw; readonly Button check, see, get, load, cancel, install, drop; readonly StackPanel offer; readonly TextBlock head, said, count, proof; readonly ProgressBar bar; readonly Stopwatch since = Stopwatch.StartNew(); Updater.Step last;

        internal UpdateCard(Shell shell, Action<string> web)
        {
            this.shell = shell; draw = Draw; var s = shell.Engine.Settings; var u = shell.Updater;
            check = U.Btn("Check now", () => shell.LookForUpdate(true)); see = U.Btn("", () => { if (u.Found != null) web(Updates.Page + u.Found.Version); });
            get = U.Btn("Get the ZIP", () => { if (u.Found != null) web(u.Found.Zip ?? Updates.Page + u.Found.Version); }, "BtnAccent"); load = U.Btn("Download", shell.LoadUpdate, "BtnAccent"); cancel = U.Btn("Cancel download", u.Cancel);
            // It appears where “Cancel download” was. A press that was meant for that one must not install.
            install = U.Btn("Install and close PerfLimiter", () => { if (since.ElapsedMilliseconds > 800) shell.InstallUpdate(); }, "BtnAccent"); drop = U.Btn("Delete the download", u.Drop);
            head = U.T("", 15, "Text", true); said = U.T("", 13.5); count = U.T("", 13, "Text2"); proof = U.T("PerfLimiter compares the file with the two checksums that GitHub publishes for it. If they match, it is the file from the project’s release on GitHub. That doesn’t prove who built it.", 12.5, "Text2");
            bar = U.Named(new ProgressBar { Height = 6, Maximum = 100, BorderThickness = new Thickness(0) }, "Progress of the download"); bar.SetResourceReference(Control.ForegroundProperty, "Accent"); bar.SetResourceReference(Control.BackgroundProperty, "Rail");
            var buttons = new WrapPanel(); foreach (var b in new[] { load, get, cancel, install, drop }) { b.Margin = new Thickness(0, 0, 8, 8); buttons.Children.Add(b); }
            offer = U.V(8, head, said, bar, count, buttons, proof);
            string now = shell.UpdateChannel; var channel = U.Segments("Update channel", new (string, bool, Action)[] { ("Stable", now == "stable", () => shell.ChooseChannel("stable")), ("Preview", now == "preview", () => shell.ChooseChannel("preview")) });
            Children.Add(U.V(12,
                U.Toggle("Look for updates once a day", "Asks GitHub for the list of versions. Nothing about your PC is sent, and nothing is downloaded until you choose it.", s.Is("updates"), on => { s.Set("updates", on); if (on) shell.LookForUpdate(); }),
                U.Cols("*,Auto", 16, U.V(2, U.T("Update channel"), U.T("Preview also offers versions that are still being tried out. PerfLimiter never goes back to an older version.", 12.5, "Text2")), channel),
                U.Cols("*,Auto", 16, U.V(2, U.T("PerfLimiter " + Program.Version), U.T("Free and open source, MIT license. This build is unsigned.", 12.5, "Text2")), U.H(8, check, see)), offer));
            Loaded += (_, _) => { shell.UpdateSeen = draw; Draw(); }; Unloaded += (_, _) => { if (shell.UpdateSeen == draw) shell.UpdateSeen = null; }; Draw();
        }
        static string Mb(long bytes) => (bytes / 1048576.0).ToString("0.0") + " MB";

        void Draw()
        {
            var u = shell.Updater; var v = u.Found; var at = u.At; bool keys = offer.IsKeyboardFocusWithin; void Show(UIElement x, bool on) => x.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (at != last) { last = at; since.Restart(); }
            Show(see, v != null); Show(offer, v != null); if (v == null) { if (keys) check.Focus(); return; }
            var f = v.Setup; bool setup = shell.Installed() && f != null, busy = at is Updater.Step.Loading or Updater.Step.Starting; head.Text = "Version " + v.Version + " is available"; see.Content = "See version " + v.Version;
            bool whole = f != null && at == Updater.Step.Stopped && u.Done >= f.Size;      // finished before this start: nothing is left to load, only to check
            string text;
            if (!shell.Installed()) text = "This copy came from the ZIP, so you replace it yourself: get the new ZIP, quit PerfLimiter, and put the new PerfLimiter.exe where the old one is.";
            else if (f == null) text = v.Missing + " You can look at it on GitHub.";
            else text = at switch
            {
                Updater.Step.Loading => shell.Engine.Settings.Is("close.quits") ? "Downloading. Closing the window quits PerfLimiter and stops the download. What is there is kept." : "Downloading. You can close the window; it goes on.",
                Updater.Step.Stopped => u.Problem ?? (whole ? "The file is already here. It has to be checked again before it can be installed." : "The download was stopped. What is there is kept, and it goes on from there."),
                Updater.Step.Failed => u.Problem ?? "",
                Updater.Step.Ready => u.Problem ?? "Downloaded and checked. PerfLimiter puts every Windows setting back, opens the installer in a window of its own and closes. Windows may warn you, because the file has no publisher signature.",
                Updater.Step.Starting => "Putting everything back and opening the installer…",
                _ => "The installer has " + Mb(f.Size) + ". It is downloaded from the project’s release on GitHub when you choose Download."
            };
            U.Say(said, text); bool part = setup && u.Done > 0 && at != Updater.Step.Ready && at != Updater.Step.Starting; Show(bar, setup && (part || at == Updater.Step.Loading)); Show(count, bar.Visibility == Visibility.Visible);
            // The numbers change a hundred times. A screen reader finds them in the bar, but isn't told each one.
            if (f != null) { bar.Value = Math.Min(100, u.Done * 100.0 / f.Size); count.Text = Mb(u.Done) + " of " + Mb(f.Size); }
            load.Content = at == Updater.Step.Failed ? "Try again" : whole ? "Check the download" : at == Updater.Step.Stopped ? "Continue the download" : "Download";
            Show(load, setup && at is Updater.Step.None or Updater.Step.Stopped or Updater.Step.Failed); Show(get, !shell.Installed()); Show(cancel, setup && at == Updater.Step.Loading); Show(install, setup && at is Updater.Step.Ready or Updater.Step.Starting); install.IsEnabled = !busy; Show(drop, setup && !busy && u.Done > 0); Show(proof, setup);
            // The button that had the keyboard may be gone now. The next one takes it, but never the one that installs.
            if (keys && !new[] { load, get, cancel, install, drop }.Any(b => b.IsKeyboardFocused && b.IsVisible)) (new[] { load, get, cancel }.FirstOrDefault(b => b.Visibility == Visibility.Visible && b.IsEnabled) ?? see).Focus();
        }
    }
}
