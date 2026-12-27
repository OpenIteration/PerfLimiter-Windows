// A newer version: finding it, loading its installer, checking it and handing over to it. No interface here, see Ui/UpdateCard.cs.
// The daily look is off until the person switches it on, “Check now” asks once, loading starts with a button, and nothing is started that was not checked right before.
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace PerfLimiter
{
    /// Something about the update is not as it has to be; the text is for the person. Trying again at once would not help. Spoiled: the file on the disk is not to be used.
    internal sealed class UpdateException : Exception
    {
        internal readonly bool Spoiled;
        internal UpdateException(string text, bool spoiled = false) : base(text) => Spoiled = spoiled;
    }

    /// The installer of one release. Digest: the SHA-256 that GitHub’s API names. Sum: the address of the published .sha256 file.
    internal sealed class UpdateFile { internal string Version, Url, Sum, Digest; internal long Size; }

    /// A release that is newer than this copy. Setup is null when its installer can’t be used, and Missing says why. Zip: the address of the portable copy, or null.
    internal sealed class NewVersion { internal string Version, Missing, Zip; internal UpdateFile Setup; }

    internal static class Updates
    {
        internal const string Repo = "OpenIteration/PerfLimiter-Windows", Page = "https://github.com/" + Repo + "/releases/tag/v", Releases = "https://api.github.com/repos/" + Repo + "/releases?per_page=40", Installer = "PerfLimiter-Setup.exe";
        /// The installer has a few megabytes. Anything much larger is not it.
        internal const long Most = 64L << 20;

        /// Asks GitHub once, without any detail about this PC. Null: nothing newer.
        internal static NewVersion Look(UpdateWeb web, string mine, string channel) => Find(mine, channel, Encoding.UTF8.GetString(web.Small(Releases, true, 8 << 20, CancellationToken.None)));
        internal static string Newer(string mine, string json) => Find(mine, "preview", json)?.Version;

        /// The newest release for this channel. "stable" sees finished versions only, "preview" sees both. Never one that is older than this copy.
        internal static NewVersion Find(string mine, string channel, string json)
        {
            string best = null; Dictionary<string, object> release = null;
            foreach (var o in new JavaScriptSerializer { MaxJsonLength = 1 << 23 }.Deserialize<List<Dictionary<string, object>>>(json))
            {
                if (o == null || At(o, "tag_name") is not string tag || At(o, "draft") is true) continue;
                var m = Regex.Match(tag, @"\Av(\d{1,4}\.\d{1,4}\.\d{1,4}(-preview\.\d{1,4})?)\z"); if (!m.Success) continue; string v = m.Groups[1].Value;
                if (channel != "preview" && (Channel(v) != "stable" || At(o, "prerelease") is true)) continue;
                if (Compare(v, best ?? mine) > 0) { best = v; release = o; }
            }
            return best == null ? null : Describe(best, release);
        }
        static object At(IDictionary<string, object> o, string key) => o.TryGetValue(key, out var v) ? v : null;
        static NewVersion Describe(string version, Dictionary<string, object> release)
        {
            string Address(string name) => "https://github.com/" + Repo + "/releases/download/v" + version + "/" + name;
            var files = (At(release, "assets") as IEnumerable ?? new object[0]).OfType<IDictionary<string, object>>().ToList();
            // Exactly one with this name, and under the address that belongs to this release.
            IDictionary<string, object> Asset(string name) { var same = files.Where(f => (At(f, "name") as string) == name).ToList(); return same.Count == 1 && (At(same[0], "browser_download_url") as string) == Address(name) ? same[0] : null; }
            string zip = ZipName(version);
            var found = new NewVersion { Version = version, Zip = Asset(zip) == null ? null : Address(zip) };
            if (Asset(Installer) is not { } setup || Asset(Installer + ".sha256") == null) { found.Missing = "This version has no installer that PerfLimiter can check."; return found; }
            long size = At(setup, "size") is int n ? n : -1; var digest = Regex.Match(At(setup, "digest") as string ?? "", @"\Asha256:([0-9a-f]{64})\z");
            if (size <= 0 || size > Most) found.Missing = "The installer of this version has a size that can’t be right, so PerfLimiter doesn’t load it.";
            else if (!digest.Success) found.Missing = "GitHub names no checksum for the installer of this version, so PerfLimiter doesn’t load it.";
            else found.Setup = new UpdateFile { Version = version, Url = Address(Installer), Sum = Address(Installer + ".sha256"), Digest = digest.Groups[1].Value, Size = size };
            return found;
        }

        /// The kind of a version, which is also the channel it follows until the person chooses another.
        internal static string Channel(string version) => version.Contains("-preview.") ? "preview" : "stable";
        internal static string Chosen(string setting, string version) => setting is "stable" or "preview" ? setting : Channel(version);
        /// The portable copy for the kind of processor that this copy was built for.
        internal static string ZipName(string version) => "PerfLimiter-Windows-" + version + "-" + (RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64") + ".zip";
        /// Whether to look without being asked: once a day. After a restart on the same day once more if a newer version was found, because the page and a kept download know it only from a look. shown: it is on the page already.
        internal static bool Due(bool on, string day, string today, string found, bool shown, string mine) =>
            on && (day != today || !shown && Regex.IsMatch(found, @"\A\d{1,4}\.\d{1,4}\.\d{1,4}(-preview\.\d{1,4})?\z") && Compare(found, mine) > 0);
        internal static string HowToCheck(string version) => "Every download on the release page has a .sha256 file next to it. In PowerShell, run Get-FileHash .\\" + Installer + " (or .\\" + ZipName(version) + ") and compare the result with that file. A matching checksum shows that the file is unchanged, not who made it.";
        internal static int Compare(string a, string b)
        {
            (Version V, int P) Parse(string s) { var m = Regex.Match(s, @"^(\d+\.\d+\.\d+)(?:-preview\.(\d+))?"); return m.Success ? (new Version(m.Groups[1].Value), m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : int.MaxValue) : (new Version(0, 0, 0), 0); }
            var x = Parse(a); var y = Parse(b); int c = x.V.CompareTo(y.V); return c != 0 ? c : x.P.CompareTo(y.P);
        }
        /// The checksum in a published .sha256 file, in small letters. Null when the file is something else or is about another file.
        internal static string Published(string text) { var m = Regex.Match(text, @"\A\uFEFF?([0-9a-fA-F]{64})(?:[ \t]+\*?" + Regex.Escape(Installer) + @")?\s*\z"); return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null; }

        /// Whether the installer put this copy here. Only then may a new installer replace it.
        internal static bool Installed()
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{8C0F0B5B-6B1C-4E0B-9C1E-3B7E2F1D5A64}_is1");
            return Within(k?.GetValue("InstallLocation") as string, Processes.OwnPath);
        }
        internal static bool Within(string folder, string program) => !string.IsNullOrEmpty(folder) && string.Equals(folder.TrimEnd('\\'), Path.GetDirectoryName(program), StringComparison.OrdinalIgnoreCase);

        /// What a failure means for the person.
        internal static string Words(Exception e) => e switch
        {
            WebException { Status: WebExceptionStatus.TrustFailure or WebExceptionStatus.SecureChannelFailure } => "A secure connection to GitHub was not possible.",
            WebException => "GitHub didn’t answer. Try again later.",
            FileNotFoundException or DirectoryNotFoundException => "The downloaded file is no longer there.",
            IOException when Full(e) => "There is not enough room on the disk.",
            IOException => "The download was interrupted: " + e.Message,
            _ => "The update failed: " + e.Message
        };
        internal static bool Full(Exception e) => (e.HResult & 0xFFFF) is 0x70 or 0x27;
        /// Worth another try: the network failed, not the file or the disk.
        internal static bool Passing(Exception e) => e is WebException || e is IOException && e is not (FileNotFoundException or DirectoryNotFoundException) && !Full(e);
    }

    /// Requests to GitHub. Every address is checked before anything is sent to it, also each one that an answer leads to.
    internal sealed class UpdateWeb
    {
        static readonly string[] Files = { "github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com" };
        /// For checks: where a permitted address really goes, so that no check needs the internet. The rule for addresses stays the same.
        internal Func<Uri, Uri> Route;
        internal int Wait = 20000;

        internal static bool Trusted(Uri u, bool list) => u.IsAbsoluteUri && u.Scheme == Uri.UriSchemeHttps && u.IsDefaultPort && u.UserInfo.Length == 0 && (list ? u.Host == "api.github.com" : Files.Contains(u.Host));

        T Get<T>(string address, bool list, long from, CancellationToken stop, Func<HttpWebResponse, T> use)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var at = new Uri(address);
            for (int hop = 0; hop < 6; hop++)
            {
                if (!Trusted(at, list)) throw new UpdateException("The download led to an address that doesn’t belong to GitHub’s releases (" + at.Host + "). Nothing was loaded from there.");
                stop.ThrowIfCancellationRequested(); var q = (HttpWebRequest)WebRequest.Create(Route == null ? at : Route(at)); if (Route != null) q.Proxy = null;
                q.AllowAutoRedirect = false; q.KeepAlive = false; q.UserAgent = "PerfLimiter-Windows"; q.Timeout = q.ReadWriteTimeout = Wait; if (list) q.Accept = "application/vnd.github+json"; if (from > 0) q.AddRange(from);
                using (stop.Register(() => q.Abort()))
                    try
                    {
                        using var a = Answer(q);
                        if ((int)a.StatusCode is not (301 or 302 or 303 or 307 or 308)) return use(a);
                        if (a.Headers["Location"] is not { Length: > 0 } to || !Uri.TryCreate(at, to, out var next)) throw new UpdateException("GitHub’s answer can’t be used.");
                        at = next;
                    }
                    catch (Exception e) when (stop.IsCancellationRequested && e is not OperationCanceledException) { throw new OperationCanceledException(stop); }
                    finally { q.Abort(); }
            }
            throw new UpdateException("GitHub’s answer leads from one address to the next without an end.");
        }
        static HttpWebResponse Answer(HttpWebRequest q) { try { return (HttpWebResponse)q.GetResponse(); } catch (WebException e) when (e.Response is HttpWebResponse a) { return a; } }
        static Exception Refused(HttpWebResponse a) => (int)a.StatusCode switch
        {
            403 or 429 => new UpdateException("GitHub takes no more requests from this network for now, or this network blocks GitHub. Try again later."),
            407 => new UpdateException("The proxy of this network wants a sign-in, so GitHub was not reached."),
            404 => new UpdateException("The file is no longer on GitHub. Check for updates again."),
            int code when code >= 500 => new IOException("GitHub has a problem of its own (" + code + ")."),
            int code => new UpdateException("GitHub’s answer can’t be used (" + code + ").")
        };

        /// A short text, held in memory.
        internal byte[] Small(string address, bool list, int most, CancellationToken stop) => Get(address, list, 0, stop, a =>
        {
            if (a.StatusCode != HttpStatusCode.OK) throw Refused(a);
            using var all = new MemoryStream(); using var source = a.GetResponseStream(); var piece = new byte[16384]; int n;
            while ((n = source.Read(piece, 0, piece.Length)) > 0) { if (all.Length + n > most) throw new UpdateException("GitHub’s answer is larger than it can be."); all.Write(piece, 0, n); }
            if (a.ContentLength > all.Length) throw new IOException("the connection was cut."); return all.ToArray();
        });

        /// Adds to the file what is missing. A server that doesn’t know how to go on in the middle starts from the beginning. Ends only with all of it.
        internal void Fetch(UpdateFile f, string part, Action<long> seen, CancellationToken stop)
        {
            long have = File.Exists(part) ? new FileInfo(part).Length : 0; if (have > f.Size) { File.Delete(part); have = 0; } seen(have); if (have == f.Size) return;
            Get(f.Url, false, have, stop, a =>
            {
                int code = (int)a.StatusCode;
                if (code == 416 || code == 206 && a.Headers["Content-Range"] != "bytes " + have + "-" + (f.Size - 1) + "/" + f.Size) { File.Delete(part); throw new IOException("GitHub could not go on where it stopped."); }
                if (code == 200) have = 0; else if (code != 206) throw Refused(a);
                if (a.ContentLength >= 0 && a.ContentLength != f.Size - have) throw new UpdateException("The file on GitHub has another size than the release says, so it was not loaded.", true);
                using (var to = new FileStream(part, have == 0 ? FileMode.Create : FileMode.Append, FileAccess.Write, FileShare.Read))
                using (var source = a.GetResponseStream())
                {
                    var piece = new byte[65536]; int n;
                    while ((n = source.Read(piece, 0, piece.Length)) > 0)
                    {
                        if (have + n > f.Size) throw new UpdateException("The file on GitHub is larger than the release says, so it is not used.", true);
                        to.Write(piece, 0, n); have += n; seen(have); stop.ThrowIfCancellationRequested();
                    }
                    to.Flush(true);
                }
                if (have < f.Size) throw new IOException("the connection was cut."); return 0;
            });
        }
    }

    /// The signature inside a program file.
    internal static class Signature
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Subject { internal uint Size; internal string Path; internal IntPtr Handle, Known; }
        [StructLayout(LayoutKind.Sequential)] struct Question { internal uint Size; internal IntPtr Policy, Client; internal uint Ui, Revocation, Kind; internal IntPtr Subject; internal uint Action; internal IntPtr State, Url; internal uint Flags, Context; internal IntPtr Settings; }
        [DllImport("wintrust.dll")] static extern int WinVerifyTrust(IntPtr window, ref Guid how, ref Question q);

        /// Who signed it, or null for a file without a signature. This alone doesn’t say that the signature is good.
        internal static string Of(string path) { try { using var c = X509Certificate.CreateFromSignedFile(path); return c.Subject; } catch (CryptographicException e) when (e.HResult == unchecked((int)0x80092009)) { return null; } }
        /// Whether Windows finds the signature good and trusts it. Shows nothing and asks no server.
        internal static bool Valid(string path)
        {
            var how = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE"); var file = new Subject { Size = (uint)Marshal.SizeOf(typeof(Subject)), Path = path }; IntPtr at = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Subject)));
            Marshal.StructureToPtr(file, at, false);
            try
            {
                var q = new Question { Size = (uint)Marshal.SizeOf(typeof(Question)), Ui = 2, Kind = 1, Subject = at, Action = 1, Flags = 0x3000 };
                int bad = WinVerifyTrust(new IntPtr(-1), ref how, ref q); q.Action = 2; WinVerifyTrust(new IntPtr(-1), ref how, ref q); return bad == 0;
            }
            finally { Marshal.DestroyStructure(at, typeof(Subject)); Marshal.FreeHGlobal(at); }
        }
    }

    /// Loads one installer, keeps what is there when it is stopped, checks it and starts it. The window only shows what stands here.
    internal sealed class Updater
    {
        internal enum Step { None, Loading, Stopped, Failed, Ready, Starting }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        readonly string root; readonly UpdateWeb web; readonly object gate = new(); CancellationTokenSource stop; long done;
        internal NewVersion Found { get; private set; }
        internal Step At { get; private set; }
        internal string Problem { get; private set; }
        internal long Done => Interlocked.Read(ref done);
        /// Called on any thread: at each new step and at each new percent.
        internal Action Changed = () => { };
        /// How long to wait before each new try after the connection was cut.
        internal int[] Pauses = { 1000, 3000, 8000 };
        internal Func<string, string> Signer = Signature.Of; internal Func<string, bool> Valid = Signature.Valid;
        /// Visible, without arguments, and through the Windows shell, so that Windows can warn as it does for a download from a browser.
        internal Action<string> Run = path => { using var p = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); };
        internal Updater(string root, UpdateWeb web) { this.root = root; this.web = web; }

        internal string Place(UpdateFile f) => Path.Combine(root, f.Version + "-" + f.Digest.Substring(0, 12), Updates.Installer);
        /// What a look at GitHub brought. The same version again changes nothing, so a download goes on.
        internal void Offer(NewVersion v)
        {
            CancellationTokenSource old;
            lock (gate)
            {
                if (At == Step.Starting || v != null && Found != null && v.Version == Found.Version && v.Setup?.Digest == Found.Setup?.Digest) return;
                old = stop; stop = null; Found = v; Problem = null; long have = v?.Setup == null ? 0 : There(v.Setup); Interlocked.Exchange(ref done, have); At = have > 0 ? Step.Stopped : Step.None;
            }
            if (old != null) Task.Run(() => old.Cancel()); Changed();
        }
        long There(UpdateFile f) { foreach (string x in new[] { Place(f), Place(f) + ".part" }) { var i = new FileInfo(x); if (i.Exists) return Math.Min(i.Length, f.Size); } return 0; }
        /// Stops the download. What is there stays for later.
        internal void Cancel() { CancellationTokenSource now; lock (gate) now = At == Step.Loading ? stop : null; if (now != null) Task.Run(() => now.Cancel()); }
        /// Deletes what was downloaded.
        internal void Drop()
        {
            lock (gate) { if (At is Step.Loading or Step.Starting || Found?.Setup is not { } f) return; Clear(Path.GetDirectoryName(Place(f))); long left = There(f); Interlocked.Exchange(ref done, left); Problem = left > 0 ? "The download couldn’t be deleted. Another program may have the file open. Try again in a moment." : null; At = left > 0 ? Step.Stopped : Step.None; }
            Changed();
        }
        /// Loads and checks. Ends as Ready, Stopped or Failed, never with an exception.
        internal Task Load()
        {
            CancellationTokenSource mine; UpdateFile file;
            lock (gate) { if (At is Step.Loading or Step.Starting || Found?.Setup is not { } f) return Task.CompletedTask; file = f; stop = mine = new CancellationTokenSource(); At = Step.Loading; Problem = null; }
            Changed(); return Task.Run(() => Work(file, mine));
        }
        // The reason is written before the step: the window reads both without the lock.
        void End(CancellationTokenSource mine, Step step, string problem) { lock (gate) { if (stop != mine) return; stop = null; Problem = problem; At = step; if (step != Step.Ready && Found?.Setup != null) Interlocked.Exchange(ref done, There(Found.Setup)); } Changed(); }
        void Work(UpdateFile f, CancellationTokenSource mine)
        {
            string file = Place(f), folder = Path.GetDirectoryName(file), part = file + ".part"; var t = mine.Token; long percent = -1;
            void Seen(long n) { if (stop != mine) return; Interlocked.Exchange(ref done, n); if (n * 100 / f.Size is var p && p != percent) { percent = p; Changed(); } }
            try
            {
                // Two places have to name the same checksum. That is known before the large file is asked for.
                string said = Updates.Published(Encoding.UTF8.GetString(Patiently(t, () => web.Small(f.Sum, false, 4096, t))));
                if (said != f.Digest) throw new UpdateException(said == null ? "The published checksum can’t be read, so nothing was loaded." : "The two published checksums of this version differ, so nothing was loaded.");
                Directory.CreateDirectory(folder); foreach (string other in Directory.GetDirectories(root)) if (!string.Equals(Path.GetFileName(other), Path.GetFileName(folder), StringComparison.OrdinalIgnoreCase)) Clear(other);
                if (File.Exists(file)) { try { Hold(f).Dispose(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new UpdateException(Unread(e)); } }
                else
                {
                    Patiently(t, () => { web.Fetch(f, part, Seen, t); return 0; });
                    using (var s = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.Read)) Check(s, part, f);
                    Mark(part); Data.Patient(() => { File.Move(part, file); return 0; });
                }
                Interlocked.Exchange(ref done, f.Size); End(mine, Step.Ready, null);
            }
            catch (OperationCanceledException) { End(mine, Step.Stopped, null); }
            catch (UpdateException e) { if (e.Spoiled) Clear(folder, true); End(mine, Step.Failed, e.Message); }
            catch (Exception e) { End(mine, Step.Failed, Updates.Words(e)); }
        }
        T Patiently<T>(CancellationToken t, Func<T> work)
        {
            for (int i = 0; ; i++)
                try { return work(); }
                catch (Exception e) when (i < Pauses.Length && Updates.Passing(e)) { if (t.WaitHandle.WaitOne(Pauses[i])) throw new OperationCanceledException(t); }
        }
        /// Compares size and checksum, and the signer if this program has one. Reads through the open file, so that what was checked is what stays locked.
        void Check(FileStream s, string path, UpdateFile f)
        {
            s.Position = 0; string got; using (var h = SHA256.Create()) got = BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
            if (s.Length != f.Size || got != f.Digest) throw new UpdateException("The downloaded file is not the one that was published. It was not started and is not used.", true);
            if (Signer(Processes.OwnPath) is { } who && (!Valid(path) || Signer(path) != who)) throw new UpdateException("The new version is not signed by the publisher of this one. It was not started and is not used.", true);
        }
        /// The checked installer, open. Nobody can change, replace or delete it until this is closed.
        FileStream Hold(UpdateFile f) { string file = Place(f); var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read); try { Check(s, file, f); return s; } catch { s.Dispose(); throw; } }
        /// Hands over to the installer. putBack puts every Windows setting back and says what did not work. Null: the installer runs; otherwise the reason why it does not.
        internal string Start(Func<string> putBack)
        {
            UpdateFile f; lock (gate) { if (At != Step.Ready) return "There is no checked download."; f = Found.Setup; At = Step.Starting; Problem = null; } Changed();
            Step next = Step.Ready; string bad = null, left = null; bool back = false;
            try
            {
                using var s = Hold(f);
                back = true; left = Tried(putBack);
                if (left != null) bad = "The update was not started, because not everything could be put back. " + left + " Choose Release everything to try again."; else { Check(s, s.Name, f); Run(s.Name); }
            }
            catch (UpdateException e) { if (e.Spoiled) Clear(Path.GetDirectoryName(Place(f)), true); next = Step.Failed; bad = e.Message; }
            catch (Win32Exception e) { bad = e.NativeErrorCode == 1223 ? "The installer was not started. Nothing was replaced." : "Windows didn’t start the installer. " + e.Message; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or InvalidOperationException or TimeoutException) { next = Step.Failed; bad = Unread(e); }
            // The release has begun, so what was on is off now, whether or not the installer came.
            if (back && bad != null) bad += (left != null ? " Apart from that, limits and the profile are off now." : " Limits and the profile are off now.") + " Saved limits stay saved and apply when their app is opened again.";
            lock (gate) { Problem = bad; At = next; if (next == Step.Failed) Interlocked.Exchange(ref done, There(f)); }
            Changed(); return bad;
        }
        static string Tried(Func<string> putBack) { try { return putBack(); } catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException or TimeoutException) { return e.Message; } }
        /// The file is complete, but it can’t be opened or read, for example while another program writes to it. That is no interrupted download.
        static string Unread(Exception e) => e is UnauthorizedAccessException || e is IOException && e is not (FileNotFoundException or DirectoryNotFoundException) ? "The downloaded file can’t be read right now, so it was not started. " + e.Message : Updates.Words(e);

        // Windows’ own mark for a file from the internet, as a browser sets it. SmartScreen looks at it. A disk that can’t hold the mark has none for a browser either.
        static void Mark(string path)
        {
            using var h = CreateFile(path + ":Zone.Identifier", 0x40000000, 0, IntPtr.Zero, 2, 0x80, IntPtr.Zero); if (h.IsInvalid) return;
            using var s = new FileStream(h, FileAccess.Write); byte[] text = Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n"); s.Write(text, 0, text.Length);
        }
        /// Removes the installers of this version and of older ones. The one that just ran may still be open; then it goes at the next start.
        internal void Tidy(string mine)
        {
            try { foreach (string dir in Directory.GetDirectories(root)) if (Regex.Match(Path.GetFileName(dir), @"\A(\d{1,4}\.\d{1,4}\.\d{1,4}(?:-preview\.\d{1,4})?)-[0-9a-f]{12}\z") is { Success: true } m && Updates.Compare(m.Groups[1].Value, mine) <= 0) Clear(dir); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        // Only the two files that are made here, and then the empty folder. patient: a scanner may hold a new file for a moment. Not on the window’s thread.
        static void Clear(string folder, bool patient = false)
        {
            try
            {
                foreach (string x in new[] { Updates.Installer, Updates.Installer + ".part" }) { string file = Path.Combine(folder, x); if (patient) Data.Patient(() => { File.Delete(file); return 0; }); else File.Delete(file); }
                Directory.Delete(folder);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
