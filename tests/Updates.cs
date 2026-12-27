// Finding, loading, checking and starting a newer version, against a small server on this PC. Nothing here reaches the internet: every permitted address is led to that server.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using Microsoft.Win32.SafeHandles;
using PerfLimiter.Ui;

namespace PerfLimiter.Tests
{
    /// Stands in for GitHub. The first part of a path is the host that was meant. It writes its answers byte by byte itself, so that it can also cut one off.
    internal sealed class FakeHub : IDisposable
    {
        internal sealed class Reply { internal int Status = 200; internal byte[] Body = new byte[0]; internal string Extra = ""; internal long Said = -1; internal bool Silent; internal int CutAt = -1; internal ManualResetEvent HalfThen; }
        readonly TcpListener door = new(IPAddress.Loopback, 0); readonly List<string> asked = new(); volatile bool over;
        internal Func<string, long, Reply> Answer = (_, _) => new Reply { Status = 404 };
        internal readonly int Port;      // read once: a listener that has stopped no longer knows it
        internal FakeHub() { door.Start(); Port = ((IPEndPoint)door.LocalEndpoint).Port; new Thread(Serve) { IsBackground = true }.Start(); }
        /// "host/path from 0", in the order of arrival.
        internal string[] Asked { get { lock (asked) return asked.ToArray(); } }
        internal void Forget() { lock (asked) asked.Clear(); }
        internal UpdateWeb Web() => new() { Route = u => new Uri("http://127.0.0.1:" + Port + "/" + u.Host + u.PathAndQuery), Wait = 8000 };
        void Serve() { while (!over) try { var c = door.AcceptTcpClient(); Task.Run(() => One(c)); } catch (Exception e) when (e is SocketException or InvalidOperationException) { return; } }
        void One(TcpClient c)
        {
            try
            {
                using (c)
                using (var s = c.GetStream())
                {
                    var lines = new StreamReader(s, Encoding.ASCII); string path = (lines.ReadLine() ?? "").Split(' ').ElementAtOrDefault(1)?.TrimStart('/') ?? ""; long from = 0; string line;
                    while (!string.IsNullOrEmpty(line = lines.ReadLine())) if (line.StartsWith("Range: bytes=", StringComparison.OrdinalIgnoreCase)) from = long.Parse(line.Substring(13).TrimEnd('-'));
                    lock (asked) asked.Add(path + " from " + from); var r = Answer(path, from);
                    byte[] head = Encoding.ASCII.GetBytes("HTTP/1.1 " + r.Status + " Described\r\n" + (r.Silent ? "" : "Content-Length: " + (r.Said >= 0 ? r.Said : r.Body.Length) + "\r\n") + r.Extra + "Connection: close\r\n\r\n"); s.Write(head, 0, head.Length);
                    int all = r.CutAt >= 0 ? r.CutAt : r.Body.Length, first = r.HalfThen == null ? all : all / 2; s.Write(r.Body, 0, first); s.Flush();
                    if (r.HalfThen != null) { r.HalfThen.WaitOne(20000); s.Write(r.Body, first, all - first); }
                }
            }
            catch (IOException) { }      // the other side has hung up
        }
        public void Dispose() { over = true; door.Stop(); }
    }

    internal static class UpdateChecks
    {
        internal const string Version = "9.8.7"; const string Base = "github.com/" + Updates.Repo + "/releases/download/v" + Version + "/", Store = "objects.githubusercontent.com/kept?sig=a%2Fb";
        internal static readonly byte[] Installer = Enumerable.Range(0, 400000).Select(i => (byte)(i * 31 + i / 257)).ToArray();
        internal static string Hash(byte[] all) { using var h = SHA256.Create(); return string.Concat(h.ComputeHash(all).Select(b => b.ToString("x2"))); }
        static string Asset(string version, string name, long size, string digest, string host = "https://github.com/") => "{\"name\":\"" + name + "\",\"size\":" + size + ",\"state\":\"uploaded\",\"digest\":" + (digest == null ? "null" : "\"sha256:" + digest + "\"") + ",\"browser_download_url\":\"" + host + Updates.Repo + "/releases/download/v" + version + "/" + name + "\"}";
        static string Release(string version, params string[] assets) => "{\"tag_name\":\"v" + version + "\",\"draft\":false,\"prerelease\":" + (version.Contains("-") ? "true" : "false") + ",\"assets\":[" + string.Join(",", assets) + "]}";
        static string Good(string version) => Release(version, Asset(version, "PerfLimiter-Setup.exe", Installer.Length, Hash(Installer)), Asset(version, "PerfLimiter-Setup.exe.sha256", 90, null), Asset(version, "PerfLimiter-Windows-" + version + "-x64.zip", 10, Hash(new byte[10])), Asset(version, "PerfLimiter-Windows-" + version + "-arm64.zip", 10, Hash(new byte[10])));

        /// GitHub as it should be: the list, the checksum file, and the installer behind a redirect. change may answer some requests differently.
        internal static FakeHub Hub(Func<string, long, FakeHub.Reply> change = null)
        {
            var hub = new FakeHub(); hub.Answer = (path, from) => change?.Invoke(path, from) ?? (path.StartsWith("api.github.com/repos/" + Updates.Repo + "/releases?", StringComparison.Ordinal) ? Text("[" + Good(Version) + "]")
                : path == Base + "PerfLimiter-Setup.exe.sha256" ? Text(Hash(Installer) + "  PerfLimiter-Setup.exe\n") : path == Base + "PerfLimiter-Setup.exe" ? Lead("https://" + Store) : path == Store ? Part(Installer, from) : new FakeHub.Reply { Status = 404 }); return hub;
        }
        static FakeHub.Reply Text(string s) => new() { Body = Encoding.UTF8.GetBytes(s) };
        static FakeHub.Reply Lead(string to) => new() { Status = 302, Extra = "Location: " + to + "\r\n" };
        static FakeHub.Reply Part(byte[] all, long from) => from == 0 ? new() { Body = all } : new() { Status = 206, Body = all.Skip((int)from).ToArray(), Extra = "Content-Range: bytes " + from + "-" + (all.Length - 1) + "/" + all.Length + "\r\n" };

        static readonly string Root = Path.Combine(Data.Folder, "updates-check");
        static void Empty() { if (Directory.Exists(Root)) Directory.Delete(Root, true); }
        /// A new Updater that has already found the version. It starts nothing for real, and this unsigned test program asks for no signature.
        static Updater Ready(FakeHub hub, bool keep = false)
        {
            if (!keep) Empty(); var u = new Updater(Root, hub.Web()) { Pauses = new[] { 10, 10, 10 }, Run = _ => throw new InvalidOperationException("Nothing may be started here.") };
            u.Offer(Updates.Find("1.0.0", "stable", "[" + Good(Version) + "]")); return u;
        }
        static bool Load(Updater u) { bool ended = u.Load().Wait(60000); return ended && u.At == Updater.Step.Ready; }
        static string File_(Updater u) => u.Place(u.Found.Setup);
        static bool Nothing(Updater u) => !File.Exists(File_(u)) && !File.Exists(File_(u) + ".part");
        static int Count(FakeHub hub, string path) => hub.Asked.Count(a => a.StartsWith(path + " from ", StringComparison.Ordinal));

        internal static void Run()
        {
            try { Finding(); Addresses(); Loading(); Refusing(); Stopping(); Starting(); Signing(); Cleaning(); } finally { Empty(); }
        }

        static void Finding()
        {
            string both = "[" + Good("0.5.0-preview.2") + "," + Good("0.4.0") + "," + Good("0.3.0") + "]"; string Of(string mine, string channel) => Updates.Find(mine, channel, both)?.Version;
            Checks.Is(Of("0.4.0-preview.1", "preview") == "0.5.0-preview.2" && Of("0.4.0-preview.1", "stable") == "0.4.0" && Of("0.4.0", "stable") == null, "update: the stable channel is never offered a preview, the preview channel gets both kinds");
            Checks.Is(Of("0.5.0", "preview") == null && Of("0.5.0-preview.2", "preview") == null && Of("0.5.0-preview.1", "stable") == null, "update: an older version or the same one is never offered, not even after a change of channel");
            Checks.Is(Updates.Find("0.1.0", "stable", "[" + Good("0.4.0").Replace("\"prerelease\":false", "\"prerelease\":true") + "]") == null, "update: what GitHub marks as a prerelease is not stable, whatever its name");
            Checks.Is(Updates.Chosen("", "0.4.0-preview.1") == "preview" && Updates.Chosen("", "1.0.0") == "stable" && Updates.Chosen("nonsense", "1.0.0") == "stable" && Updates.Chosen("preview", "1.0.0") == "preview" && Updates.Chosen("stable", "0.4.0-preview.1") == "stable", "update: the channel is the kind of this version until another is chosen");
            var ok = Updates.Find("0.1.0", "stable", "[" + Good("0.4.0") + "]"); Checks.Is(ok.Missing == null && ok.Setup.Size == Installer.Length && ok.Setup.Digest == Hash(Installer) && ok.Setup.Url.EndsWith("/v0.4.0/PerfLimiter-Setup.exe") && ok.Setup.Sum == ok.Setup.Url + ".sha256" && ok.Zip.Contains("/v0.4.0/PerfLimiter-Windows-0.4.0-") && ok.Zip.EndsWith(".zip"), "update: installer, checksum file and ZIP of a release are found", ok.Zip);
            NewVersion Odd(params string[] assets) => Updates.Find("0.1.0", "stable", "[" + Release("0.4.0", assets) + "]"); string sum = Asset("0.4.0", "PerfLimiter-Setup.exe.sha256", 90, null), hash = Hash(Installer);
            var bad = new Dictionary<string, NewVersion>
            {
                ["no files"] = Odd(), ["no checksum file"] = Odd(Asset("0.4.0", "PerfLimiter-Setup.exe", 5, hash)), ["no digest"] = Odd(Asset("0.4.0", "PerfLimiter-Setup.exe", 5, null), sum), ["a strange digest"] = Odd(Asset("0.4.0", "PerfLimiter-Setup.exe", 5, "abc"), sum),
                ["too large"] = Odd(Asset("0.4.0", "PerfLimiter-Setup.exe", Updates.Most + 1, hash), sum), ["far too large"] = Odd(Asset("0.4.0", "PerfLimiter-Setup.exe", 9000000000, hash), sum), ["empty"] = Odd(Asset("0.4.0", "PerfLimiter-Setup.exe", 0, hash), sum),
                ["another host"] = Odd(Asset("0.4.0", "PerfLimiter-Setup.exe", 5, hash, "https://github.example/"), sum), ["another release"] = Odd(Asset("0.3.0", "PerfLimiter-Setup.exe", 5, hash), sum), ["twice"] = Odd(Asset("0.4.0", "PerfLimiter-Setup.exe", 5, hash), Asset("0.4.0", "PerfLimiter-Setup.exe", 5, hash), sum)
            };
            var wrong = bad.Where(x => x.Value is not { Version: "0.4.0", Setup: null, Missing: { Length: > 0 } }).Select(x => x.Key).ToList(); Checks.Is(wrong.Count == 0, "update: a release whose installer can't be checked or is too large offers no download and says why", string.Join(", ", wrong));
            using var hub = Hub(); var seen = Updates.Look(hub.Web(), "0.0.1", "stable"); Checks.Is(seen?.Version == Version && seen.Setup != null && hub.Asked.Length == 1, "update: one request reads the list of versions", string.Join(", ", hub.Asked));
            using var busy = Hub((_, _) => new FakeHub.Reply { Status = 403 }); string said = null; try { Updates.Look(busy.Web(), "0.0.1", "stable"); } catch (UpdateException e) { said = e.Message; } Checks.Is(said?.Contains("no more requests") == true, "update: GitHub's limit for requests is named", said);
            using var gate = Hub((_, _) => new FakeHub.Reply { Status = 407 }); said = null; try { Updates.Look(gate.Web(), "0.0.1", "stable"); } catch (UpdateException e) { said = e.Message; } Checks.Is(said?.Contains("proxy") == true && !said.Contains("(407)"), "update: a proxy that wants a sign-in is named", said);
            bool Due(string day, string found, bool shown = false, bool on = true) => Updates.Due(on, day, "2026-12-26", found, shown, "0.4.0-preview.1");
            Checks.Is(Due("", "") && Due("2026-12-25", "") && Due("2026-12-25", "0.5.0", true) && !Due("2026-12-26", "") && !Due("2026-12-25", "0.5.0", false, false), "update: it looks once a day, and only while that is switched on");
            Checks.Is(Due("2026-12-26", "0.5.0") && !Due("2026-12-26", "0.5.0", true) && !Due("2026-12-26", "0.4.0-preview.1") && !Due("2026-12-26", "0.3.0") && !Due("2026-12-26", "99999999999.0.0"), "update: a version found earlier on the day is looked up once more after a restart, and not again while it is shown");
            string h64 = new string('A', 64); Checks.Is(Updates.Published(h64 + "  PerfLimiter-Setup.exe\n") == h64.ToLowerInvariant() && Updates.Published(h64) != null && Updates.Published(h64 + " *PerfLimiter-Setup.exe\r\n") != null && Updates.Published(h64 + "  Other.exe\n") == null && Updates.Published("<html>") == null && Updates.Published("") == null, "update: the checksum file is read, and one about another file is not");
            Checks.Is(Updates.Within(@"C:\A\PerfLimiter\", @"c:\a\perflimiter\PerfLimiter.exe") && !Updates.Within(@"C:\A\PerfLimiter\", @"C:\B\PerfLimiter.exe") && !Updates.Within(null, @"C:\B\PerfLimiter.exe") && !Updates.Within("", @"C:\B\PerfLimiter.exe") && !Updates.Installed(), "update: an installed copy is told from a portable one");
        }

        static void Addresses()
        {
            bool File(string u) => UpdateWeb.Trusted(new Uri(u), false);
            Checks.Is(File("https://github.com/x") && File("https://objects.githubusercontent.com/x?y") && File("https://release-assets.githubusercontent.com/x") && UpdateWeb.Trusted(new Uri("https://api.github.com/x"), true), "update: GitHub's own addresses are used");
            var let = new[] { "http://github.com/x", "https://github.com.example.org/x", "https://example.org/github.com", "https://user@github.com/x", "https://github.com:8443/x", "https://raw.githubusercontent.com/x", "https://api.github.com/x", "file:///C:/x.exe" }.Where(File).ToList();
            Checks.Is(let.Count == 0 && !UpdateWeb.Trusted(new Uri("https://github.com/x"), true), "update: every other address is refused", string.Join(", ", let));
        }

        static void Loading()
        {
            using var hub = Hub(); var u = Ready(hub); var steps = new List<long>(); u.Changed = () => { lock (steps) steps.Add(u.Done); }; bool idle = hub.Asked.Length == 0 && u.At == Updater.Step.None; bool ok = Load(u);
            Checks.Is(idle, "update: finding a version loads nothing"); Checks.Is(ok && File.ReadAllBytes(File_(u)).SequenceEqual(Installer) && !File.Exists(File_(u) + ".part"), "update: download, check, and only then the real name", u.Problem);
            var asked = hub.Asked; Checks.Is(asked.Length == 3 && asked[0].StartsWith(Base + "PerfLimiter-Setup.exe.sha256 ") && asked[1].StartsWith(Base + "PerfLimiter-Setup.exe ") && asked[2] == Store + " from 0", "update: the checksum comes first, then the file through GitHub's redirect", string.Join(", ", asked));
            lock (steps) Checks.Is(steps.Any(n => n > 0 && n < Installer.Length) && steps.Last() == Installer.Length && steps.Zip(steps.Skip(1), (a, b) => a <= b).All(x => x) && steps.Count < 110, "update: the progress is told and only grows", steps.Count + " steps");
            hub.Forget(); var later = Ready(hub, true); bool there = later.At == Updater.Step.Stopped && later.Done == Installer.Length; Checks.Is(there && Load(later) && Count(hub, Store) == 0, "update: after a restart the finished file is checked again, not loaded again", later.Problem);
            File.WriteAllBytes(File_(later), new byte[Installer.Length]); var once = Ready(hub, true); Checks.Is(!Load(once) && once.At == Updater.Step.Failed && Nothing(once) && Load(once), "update: a finished file that was changed is deleted, and the next try loads it anew", once.Problem);
            // Read by another program, which lets nobody delete it: for a moment, and then for longer.
            FileStream Reader() => new(File_(once), FileMode.Open, FileAccess.Read, FileShare.Read);
            File.WriteAllBytes(File_(once), new byte[Installer.Length]); var brief = Reader(); var free = Task.Run(() => { Thread.Sleep(300); brief.Dispose(); }); ok = Load(once); free.Wait(); Checks.Is(!ok && once.At == Updater.Step.Failed && Nothing(once), "update: a wrong file that is held for a moment is deleted all the same", once.Problem);
            ok = Load(once); using (Reader()) { once.Drop(); Checks.Is(ok && once.At == Updater.Step.Stopped && once.Done == Installer.Length && once.Problem?.Contains("couldn’t be deleted") == true && File.Exists(File_(once)), "update: a download that can't be deleted is not said to be gone", once.At + " " + once.Problem); }
            once.Drop(); Checks.Is(once.At == Updater.Step.None && once.Problem == null && Nothing(once), "update: and it can be deleted later");
        }

        static void Refusing()
        {
            void No(string name, Func<string, long, FakeHub.Reply> change, Func<FakeHub, Updater, bool> also)
            {
                using var hub = Hub(change); var u = Ready(hub); bool ready = Load(u); string start = u.Start(() => throw new InvalidOperationException("Nothing may be put back for this."));
                Checks.Is(!ready && u.At == Updater.Step.Failed && !string.IsNullOrEmpty(u.Problem) && Nothing(u) && start != null && also(hub, u), "update refused: " + name, u.Problem + " " + string.Join(", ", hub.Asked));
            }
            var tampered = (byte[])Installer.Clone(); tampered[123456] ^= 1;
            No("a file with one changed bit", (p, from) => p == Store ? Part(tampered, from) : null, (_, u) => u.Problem.Contains("not the one that was published"));
            No("a published checksum that differs", (p, _) => p.EndsWith(".sha256") ? Text(new string('a', 64) + "  PerfLimiter-Setup.exe\n") : null, (h, u) => u.Problem.Contains("differ") && Count(h, Base + "PerfLimiter-Setup.exe") == 0);
            No("a checksum file that is something else", (p, _) => p.EndsWith(".sha256") ? Text("<html>") : null, (h, _) => Count(h, Base + "PerfLimiter-Setup.exe") == 0);
            No("a checksum file without an end", (p, _) => p.EndsWith(".sha256") ? Text(new string('a', 5000)) : null, (h, _) => Count(h, Base + "PerfLimiter-Setup.exe") == 0);
            No("a redirect to another host", (p, _) => p == Base + "PerfLimiter-Setup.exe" ? Lead("https://downloads.example.org/x.exe") : null, (h, u) => u.Problem.Contains("downloads.example.org") && !h.Asked.Any(a => a.StartsWith("downloads.")));
            No("a redirect that gives up https", (p, _) => p == Base + "PerfLimiter-Setup.exe" ? Lead("http://objects.githubusercontent.com/kept") : null, (h, _) => !h.Asked.Any(a => a.StartsWith("objects.")));
            No("a redirect in a circle", (p, _) => p == Base + "PerfLimiter-Setup.exe" ? Lead("https://github.com/" + Updates.Repo + "/releases/download/v" + Version + "/PerfLimiter-Setup.exe") : null, (h, _) => h.Asked.Length < 10);
            No("a file that says it is larger", (p, _) => p == Store ? new() { Body = Installer.Concat(new byte[500]).ToArray() } : null, (h, u) => u.Problem.Contains("size") && Count(h, Store) == 1);
            No("a file that turns out larger", (p, _) => p == Store ? new() { Body = Installer.Concat(new byte[500]).ToArray(), Silent = true } : null, (h, u) => u.Problem.Contains("larger") && Count(h, Store) == 1);
            No("a file that is gone", (p, _) => p == Store ? new() { Status = 404 } : null, (h, u) => u.Problem.Contains("no longer") && Count(h, Store) == 1);
        }

        static void Stopping()
        {
            int half = Installer.Length / 2, turn = 0;
            using (var hub = Hub((p, from) => p == Store && Interlocked.Increment(ref turn) == 1 ? new() { Body = Installer, CutAt = half } : null))
            {
                var u = Ready(hub); bool ok = Load(u); var got = hub.Asked.Where(a => a.StartsWith(Store)).ToArray(); long again = got.Length == 2 ? long.Parse(got[1].Split(' ').Last()) : -1;
                Checks.Is(ok && again > 0 && again <= half && File.ReadAllBytes(File_(u)).SequenceEqual(Installer), "update: a cut connection goes on by itself from where it was", string.Join(", ", got) + " " + u.Problem);
            }
            using (var hub = Hub((p, from) => p == Store ? from == 0 ? new() { Body = Installer, CutAt = half } : new() { Status = 503 } : null))
            {
                var u = Ready(hub); bool ok = Load(u); long kept = u.Done; Checks.Is(!ok && u.At == Updater.Step.Failed && kept > 0 && kept <= half && Count(hub, Store) == 4, "update: after three more tries it stops, says so and keeps what is there", kept + " bytes, " + u.Problem);
                using var well = Hub(); var next = Ready(well, true); bool shown = next.At == Updater.Step.Stopped && next.Done == kept; Checks.Is(shown && Load(next) && well.Asked.Last() == Store + " from " + kept, "update: another try, also after a restart, goes on from there", next.Problem);
            }
            using (var hub = Hub((p, _) => p == Store ? new() { Body = Installer } : null))
            {
                var u = Ready(hub); Directory.CreateDirectory(Path.GetDirectoryName(File_(u))); File.WriteAllBytes(File_(u) + ".part", new byte[1000]); Checks.Is(Load(u) && File.ReadAllBytes(File_(u)).SequenceEqual(Installer), "update: a server that can't go on in the middle starts from the beginning", u.Problem);
            }
            using (var hub = Hub((p, _) => p == Store ? new() { Status = 206, Body = Installer, Extra = "Content-Range: bytes 7-9/10\r\n" } : null))
            {
                var u = Ready(hub); Checks.Is(!Load(u) && Nothing(u), "update: a part that was not asked for is never added", u.Problem);
            }
            using (var let = new ManualResetEvent(false))
            using (var hub = Hub((p, from) => p == Store && from == 0 ? new() { Body = Installer, HalfThen = let } : null))
            {
                var u = Ready(hub); var work = u.Load(); bool going = Checks.Until(() => u.Done > 0) && u.At == Updater.Step.Loading; u.Cancel(); bool ended = work.Wait(5000); let.Set();
                Checks.Is(going && ended && u.At == Updater.Step.Stopped && u.Problem == null && u.Done > 0 && File.Exists(File_(u) + ".part") && !File.Exists(File_(u)), "update: cancelling ends the download at once and keeps what is there", u.At + ", " + u.Done + " bytes");
                long had = u.Done; Checks.Is(Load(u) && hub.Asked.Last() == Store + " from " + had && File.ReadAllBytes(File_(u)).SequenceEqual(Installer), "update: and it goes on from there", u.Problem);
                u.Drop(); Checks.Is(u.At == Updater.Step.None && u.Done == 0 && Nothing(u), "update: deleting the download leaves nothing");
            }
            using (var let = new ManualResetEvent(false))
            using (var hub = Hub((p, from) => p == Store && from == 0 ? new() { Body = Installer, HalfThen = let } : null))
            {
                var u = Ready(hub); var work = u.Load(); bool going = Checks.Until(() => u.Done > 0); u.Offer(null); bool ended = work.Wait(5000); let.Set(); Checks.Is(going && ended && u.At == Updater.Step.None && u.Found == null, "update: another channel ends the download of this one");
            }
            // A port where nobody listens: the same as a PC without a network.
            var shut = new FakeHub(); var web = shut.Web(); shut.Dispose(); Empty(); var alone = new Updater(Root, web) { Pauses = new[] { 10 } }; alone.Offer(Updates.Find("1.0.0", "stable", "[" + Good(Version) + "]")); bool loaded = Load(alone), threw = false; try { Updates.Look(web, "1.0.0", "stable"); } catch (WebException) { threw = true; }
            Checks.Is(!loaded && threw && alone.At == Updater.Step.Failed && alone.Problem.StartsWith("GitHub didn’t answer") && Nothing(alone), "update: without a network it says that GitHub didn't answer", alone.Problem);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        /// Windows' mark at a file from the internet, or null. File.ReadAllText refuses such a name.
        static string Zone(string file)
        {
            using var h = CreateFile(file + ":Zone.Identifier", 0x80000000, 1, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h.IsInvalid) return null;
            using var s = new StreamReader(new FileStream(h, FileAccess.Read)); return s.ReadToEnd();
        }
        static void Starting()
        {
            using var hub = Hub(); var u = Ready(hub); Load(u); string file = File_(u); string disk = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(file))).DriveFormat;
            if (disk == "NTFS") { string mark = Zone(file); Checks.Is(mark?.Contains("ZoneId=3") == true, "update: the finished file has Windows' mark for a file from the internet", mark ?? "no mark"); } else Checks.Info("SKIPPED: the mark for a file from the internet, this disk has " + disk);
            var order = new List<string>(); bool Locked(Action a) { try { a(); return false; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; } }
            bool held = false; u.Run = path => { order.Add("start " + path); held = Locked(() => { using var w = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite); }) && Locked(() => File.Delete(path)) && Locked(() => File.Move(path, path + ".x")); };
            string bad = u.Start(() => { order.Add("back"); return null; }); Checks.Is(bad == null && order.SequenceEqual(new[] { "back", "start " + file }), "update: everything goes back first, then exactly the checked file is started", bad ?? string.Join(", ", order));
            Checks.Is(held && File.Exists(file), "update: nobody can change, delete or replace the file at that moment");
            order.Clear(); bad = u.Start(() => "One setting is left."); Checks.Is(bad?.Contains("One setting is left.") == true && bad.Contains("limits and the profile are off now") && order.Count == 0 && u.At == Updater.Step.Ready, "update: if something can't be put back, the installer is not started, and it says what is off", bad);
            bad = u.Start(() => throw new IOException("It is held.")); Checks.Is(bad?.Contains("not everything could be put back. It is held.") == true && bad.Contains("limits and the profile are off now") && order.Count == 0 && u.At == Updater.Step.Ready, "update: the same when putting back breaks off", bad);
            using (new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
            {
                bad = u.Start(() => { order.Add("back"); return null; }); bool said = bad?.StartsWith("The downloaded file can’t be read right now") == true && u.At == Updater.Step.Failed; bool again = Load(u);
                Checks.Is(said && !again && u.Problem?.StartsWith("The downloaded file can’t be read right now") == true && order.Count == 0 && File.Exists(file), "update: a file that another program has open is not started, kept, and not called an interrupted download", bad + " / " + u.Problem);
            }
            Checks.Is(Load(u), "update: once it is free, the same file can be used", u.Problem);
            u.Run = _ => throw new Win32Exception(1223); bad = u.Start(() => null); Checks.Is(bad?.StartsWith("The installer was not started") == true && bad.Contains(" Limits and the profile are off now. Saved limits stay saved") && u.At == Updater.Step.Ready, "update: declined in Windows' own warning, it can be tried again", bad);
            u.Run = _ => order.Add("start"); var other = (byte[])Installer.Clone(); other[0] ^= 1; File.WriteAllBytes(file, other); bad = u.Start(() => { order.Add("back"); return null; }); Checks.Is(bad?.Contains("not the one that was published") == true && order.Count == 0 && u.At == Updater.Step.Failed && Nothing(u), "update: a file changed after the check is deleted, not started, and nothing is put back for it", bad);
            Checks.Is(u.Start(() => null) != null && order.Count == 0, "update: nothing is started that is not ready"); Load(u); File.Delete(file); bad = u.Start(() => null); Checks.Is(bad == "The downloaded file is no longer there." && u.At == Updater.Step.Failed && order.Count == 0, "update: a file that is gone is said to be gone", bad);
        }

        static void Signing()
        {
            Checks.Is(Signature.Of(Processes.OwnPath) == null && !Signature.Valid(Processes.OwnPath), "update: this test program has no signature, and Windows says the same");
            using var hub = Hub(); Updater As(string mine, string its, bool good) { var x = Ready(hub); x.Signer = p => p == Processes.OwnPath ? mine : its; x.Valid = _ => good; return x; }
            Checks.Is(Load(As("CN=A", "CN=A", true)) && !Load(As("CN=A", "CN=B", true)) && !Load(As("CN=A", null, false)) && !Load(As("CN=A", "CN=A", false)) && Load(As(null, null, false)), "update: a signed copy takes only a new one with a good signature of the same publisher");
            // A program with a signature of its own inside, where this machine has one.
            string real = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe"); if (!File.Exists(real) || Signature.Of(real) == null) { Checks.Info("SKIPPED: a real signature. This machine has no signed dotnet.exe"); return; }
            Directory.CreateDirectory(Root); string copy = Path.Combine(Root, "signed.exe"); File.Copy(real, copy, true); bool before = Signature.Valid(copy); File.SetAttributes(copy, FileAttributes.Normal); byte[] all = File.ReadAllBytes(copy); all[all.Length / 3] ^= 1; File.WriteAllBytes(copy, all);
            Checks.Is(before && Signature.Of(real).Contains("Microsoft") && !Signature.Valid(copy), "update: Windows finds a real signature good, and no longer after one changed bit", Signature.Of(real));
        }

        static void Cleaning()
        {
            Empty(); foreach (string x in new[] { "1.0.0-0123456789ab", "2.0.0-0123456789ab", "2.0.0-preview.1-0123456789ab", "3.0.0-0123456789ab", "something else" }) { Directory.CreateDirectory(Path.Combine(Root, x)); File.WriteAllText(Path.Combine(Root, x, "PerfLimiter-Setup.exe"), "x"); }
            new Updater(Root, new UpdateWeb()).Tidy("2.0.0"); var left = Directory.GetDirectories(Root).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToArray(); Checks.Is(left.SequenceEqual(new[] { "3.0.0-0123456789ab", "something else" }), "update: installers of this version and older ones are removed at the start, nothing else", string.Join(", ", left));
            Empty(); new Updater(Root, new UpdateWeb()).Tidy("2.0.0"); Checks.Is(!Directory.Exists(Root), "update: without a download there is nothing to remove and nothing is made");
        }
    }

    internal static partial class Interface
    {
        // The part of the page Settings, with the same server. The installer is never really started.
        static void UpdatePage(Shell s, System.Windows.Threading.Dispatcher d, MainWindow w)
        {
            string root = Path.Combine(Data.Folder, "updates-page"); if (Directory.Exists(root)) Directory.Delete(root, true); using var let = new ManualResetEvent(false); int first = 0; string before = s.Engine.Settings["updates.channel"];
            using var hub = UpdateChecks.Hub((p, from) => p.StartsWith("objects.") && Interlocked.Increment(ref first) == 1 ? new() { Body = UpdateChecks.Installer, HalfThen = let } : null); var web = hub.Web(); var real = s.Updater; var fetch = s.Fetch; var installed = s.Installed;
            bool Has(string button) => d.Invoke(() => { w.UpdateLayout(); return Find<Button>(w).Any(b => b.IsVisible && b.IsEnabled && b.Content as string == button); }); bool Reads(string text) => d.Invoke(() => Find<TextBlock>(w).Any(t => t.IsVisible && t.Text.Contains(text)));
            void Press(string button) => d.Invoke(() => Click(w, button)); void Look(string name) { Thread.Sleep(500); d.Invoke(() => Find<ScrollViewer>(w).FirstOrDefault(x => x.ScrollableHeight > 0)?.ScrollToEnd()); Thread.Sleep(400); Shoot(w, d, name); d.Invoke(() => { Names(w, name); Inside(w, name); }); }
            int runs = 0; d.Invoke(() => { s.Use(new Updater(root, web) { Pauses = new[] { 10 }, Run = _ => { runs++; throw new Win32Exception(1223); } }); s.Installed = () => true; s.Fetch = () => Updates.Look(web, "1.0.0", s.UpdateChannel); s.SetTheme("dark"); w.Width = 1020; w.Height = 720; w.Go("overview"); w.Go("settings"); });
            Thread.Sleep(500); Checks.Is(hub.Asked.Length == 0 && Has("Check now") && !Has("Download"), "updates: opening the page asks GitHub nothing"); Press("Check now"); Checks.Is(Checks.Until(() => Has("Download")) && Reads("Version 9.8.7 is available") && Reads("doesn’t prove who built it") && hub.Asked.Length == 1, "updates: a version is found, and nothing is downloaded yet"); Look("dark-update-found");
            Press("Download"); Checks.Is(Checks.Until(() => Has("Cancel download") && d.Invoke(() => s.Updater.Done > 0)) && Reads(" MB of "), "updates: the download shows how far it is"); Look("dark-update-loading");
            bool daily = s.Engine.Settings.Is("updates"); string day = s.Engine.Settings["updates.day"]; int sent = hub.Asked.Length; d.Invoke(() => { s.Engine.Settings.Set("updates", true); s.Engine.Settings["updates.day"] = ""; s.LookForUpdate(); }); Thread.Sleep(500);
            Checks.Is(hub.Asked.Length == sent && s.Updater.At == Updater.Step.Loading && s.Engine.Settings["updates.day"] == "", "updates: the daily look waits while a download runs", string.Join(", ", hub.Asked)); s.Engine.Settings.Set("updates", daily); s.Engine.Settings["updates.day"] = day;
            string closing = s.Engine.Settings["close.quits"]; bool Says(bool quits, string text) { d.Invoke(() => { s.Engine.Settings.Set("close.quits", quits); s.UpdateSeen(); }); return Reads(text); }
            Checks.Is(Says(true, "Closing the window quits PerfLimiter and stops the download.") && Says(false, "You can close the window; it goes on."), "updates: it says what closing the window does to the download"); s.Engine.Settings["close.quits"] = closing;
            Press("Cancel download"); Checks.Is(Checks.Until(() => Has("Continue the download") && Has("Delete the download")), "updates: a cancelled download can go on or be deleted");
            // Somebody presses Cancel just as the download ends: the click arrives when the other button already stands there.
            bool early = false, took = false; Action seen = null;
            d.Invoke(() => { Find<Button>(w).First(b => b.Content as string == "Continue the download").Focus(); seen = s.UpdateSeen; s.UpdateSeen = () => { seen(); if (early || !Has("Install and close PerfLimiter")) return; early = true; took = System.Windows.Input.Keyboard.FocusedElement is Button { Content: "Install and close PerfLimiter" }; Click(w, "Install and close PerfLimiter"); }; });
            let.Set(); Press("Continue the download"); Checks.Is(Checks.Until(() => Has("Install and close PerfLimiter")), "updates: the finished download can be installed", s.Updater.Problem); Look("dark-update-ready");
            d.Invoke(() => s.UpdateSeen = seen); Checks.Is(early && !took && runs == 0 && s.Updater.At == Updater.Step.Ready && s.Updater.Problem == null, "updates: a press meant for Cancel installs nothing, and Install does not take the keyboard by itself", s.Updater.At + " " + s.Updater.Problem);
            d.Invoke(() => { w.Width = w.MinWidth; w.Height = w.MinHeight; }); Look("small-update-ready"); d.Invoke(() => { w.Width = 1020; w.Height = 720; s.SetTheme("light"); }); Look("light-update-ready"); d.Invoke(() => s.SetTheme("dark"));
            Press("Install and close PerfLimiter"); Checks.Is(Checks.Until(() => runs == 1 && Has("Install and close PerfLimiter")) && Checks.Until(() => Reads("The installer was not started")) && d.Invoke(() => w.IsVisible), "updates: an installer that is declined leaves PerfLimiter open, and says so");
            // As after a restart on the same day: the look of that day is done, and the finished file is on the disk.
            d.Invoke(() => { s.Engine.Settings.Set("updates", true); s.Use(new Updater(root, web) { Pauses = new[] { 10 }, Run = _ => { runs++; throw new Win32Exception(1223); } }); w.Go("overview"); w.Go("settings"); }); hub.Forget(); d.Invoke(() => s.LookForUpdate());
            Checks.Is(Checks.Until(() => Has("Check the download")) && Reads("The file is already here.") && !Reads("The download was stopped") && !Has("Install and close PerfLimiter") && hub.Asked.Length == 1, "updates: after a restart on the same day a finished download is offered again, and has to be checked first", string.Join(", ", hub.Asked));
            d.Invoke(() => s.LookForUpdate()); Thread.Sleep(500); int looks = hub.Asked.Length; s.Engine.Settings.Set("updates", false); Press("Check the download"); Checks.Is(looks == 1 && Checks.Until(() => Has("Install and close PerfLimiter")), "updates: it is not looked up again while it is shown, and can be installed once it is checked", looks + " " + s.Updater.Problem);
            d.Invoke(() => { s.Installed = () => false; w.Go("settings"); }); Checks.Is(Checks.Until(() => Has("Get the ZIP")) && !Has("Install and close PerfLimiter") && Reads("replace it yourself"), "updates: a portable copy gets the ZIP and is not replaced");
            string other = d.Invoke(() => s.UpdateChannel) == "stable" ? "Preview" : "Stable"; d.Invoke(() => { w.UpdateLayout(); Find<RadioButton>(w).First(r => r.Content as string == other).IsChecked = true; w.UpdateLayout(); }); Checks.Is(s.Engine.Settings["updates.channel"] == other.ToLowerInvariant() && Checks.Until(() => !Has("Get the ZIP")) && d.Invoke(() => s.Updater.Found == null), "updates: another channel is kept, and what was found in the first is gone");
            d.Invoke(() => { s.Engine.Settings["updates.channel"] = before; s.Use(real); s.Fetch = fetch; s.Installed = installed; w.Go("overview"); }); if (Directory.Exists(root)) Directory.Delete(root, true);
        }
        // The very last thing: an installer that does start. PerfLimiter has put everything back by then and ends by itself. Run looks at how it ended.
        static void UpdateEnds(Shell s, System.Windows.Threading.Dispatcher d)
        {
            string root = Path.Combine(Data.Folder, "updates-end"); if (Directory.Exists(root)) Directory.Delete(root, true); int runs = 0; bool back = false;
            using var hub = UpdateChecks.Hub(); var web = hub.Web(); var u = new Updater(root, web) { Pauses = new[] { 10 }, Run = _ => { back = !PowerPlan.Changed; runs++; } };
            u.Offer(Updates.Look(web, "1.0.0", s.UpdateChannel)); d.Invoke(() => s.Use(u)); bool ready = u.Load().Wait(60000) && u.At == Updater.Step.Ready;
            bool plan = PowerPlan.Read(PowerPlan.Active(), PowerPlan.MaxState, true) != null; string bad = plan ? s.Engine.SetCpu(60, false) : null; bool on = PowerPlan.Changed; if (!plan) Checks.Info("SKIPPED: a limit that is on when the installer starts, this machine's plan has no processor settings");
            d.Invoke(() => s.InstallUpdate()); bool ended = Checks.Until(() => d.HasShutdownStarted, 20000);
            Checks.Is(ready && on == plan && runs == 1 && back && ended, "updates: when the installer has started, everything is back and PerfLimiter ends by itself", $"ready {ready}, limit on {on}, started {runs}, back {back}, ended {ended} {bad} {u.Problem}");
            Data.Patient(() => { Directory.Delete(root, true); return 0; });
        }
    }
}
