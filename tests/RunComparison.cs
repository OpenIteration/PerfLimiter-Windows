// Compare runs: the file format, the choice, the words and the page. The cases in shared/comparison/v1 are the ones that every
// PerfLimiter app has to pass. Nothing here measures a model or touches the hardware.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using PerfLimiter.Ui;

namespace PerfLimiter.Tests
{
    internal static class RunComparison
    {
        static byte[] Embedded(string name) { using var s = typeof(RunComparison).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException("not in the test program: " + name); using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }
        static byte[] B(string text) => new UTF8Encoding(false).GetBytes(text);
        /// The way git names a file's content, so that a copy can be compared with its original from the list of the other repository.
        static string BlobId(byte[] all) { using var sha = SHA1.Create(); return string.Concat(sha.ComputeHash(B("blob " + all.Length.ToString(CultureInfo.InvariantCulture) + "\0").Concat(all).ToArray()).Select(x => x.ToString("x2"))); }

        internal static string Row(string target, string runs = "3", string decode = "96", string prompt = "800", string chip = "30", string more = "") =>
            "{\"gpuTargetPct\": " + target + ", \"runs\": " + runs + ", \"decodeTps\": " + decode + ", \"promptTps\": " + prompt + ", \"chipW\": " + chip + more + "}";
        static readonly string baseline = Row("null", decode: "100", prompt: "1000", chip: "40");
        /// A valid file of a PC with one thing changed.
        internal static string Text(string rows = null, string schema = RunFile.Schema, string source = RunFile.Local, string scope = RunFile.Scope, string cohort = "mine-1", string kind = RunFile.Windows, string extra = "") =>
            "{\"schema\": \"" + schema + "\", \"source\": \"" + source + "\", \"scope\": \"" + scope + "\", \"cohort\": \"" + cohort + "\", " + (kind == null ? "" : "\"targetKind\": \"" + kind + "\", ") + extra + "\"rows\": [" + (rows ?? baseline + "," + Row("50")) + "]}";
        static string Bad(byte[] data) => RunFile.Read(data, out string bad) == null ? bad ?? "no reason given" : null;
        static string Bad(string text) => Bad(B(text));
        static RunSet Good(string text) => RunFile.Read(B(text), out string bad) ?? throw new InvalidOperationException("refused: " + bad);
        static RunSet Rows(params string[] rows) => Good(Text(string.Join(",", rows)));
        static bool Says(string text, string part) => Bad(text)?.Contains(part) == true;

        internal static void Run() { Shared(); Reading(); Choosing(); Trusting(); Near(); Wording(); Desk(); }

        static void Shared()
        {
            // SOURCE.txt says which repository and folder the files come from, and what git calls their content there.
            var ids = Encoding.UTF8.GetString(Embedded("shared/SOURCE.txt")).Split('\n').Select(l => l.Trim().Split(' ')).Where(l => l.Length == 2 && l[0].Length == 40 && l[1].EndsWith(".json", StringComparison.Ordinal)).ToDictionary(l => l[1], l => l[0]);
            var changed = new[] { "cases.json", "example.json", "template.json" }.Where(f => !ids.TryGetValue(f, out string id) || BlobId(Embedded("shared/" + f)) != id).ToList();
            Checks.Is(changed.Count == 0 && ids.Count == 3, "shared cases: the same bytes as in the Mac app, github.com/OpenIteration/PerfLimiter, shared/comparison/v1", changed.Count == 0 ? null : string.Join(", ", changed));
            var example = RunFile.Read(Embedded("shared/example.json"), out string bad); Checks.Is(example != null && example.Same(RunExample.Set) && example.Kind == RunKind.Mac && example.Rows.Select(r => r.Target).SequenceEqual(new int?[] { null, 50, 30, 10 }), "shared example is the built-in one, and stays a Mac’s", bad);
            Checks.Is(Encoding.UTF8.GetString(Embedded("shared/template.json")).Replace(RunFile.Mac, RunFile.Windows) == RunFile.Template && Says(RunFile.Template, "“runs” must be a whole number"), "blank file: the shared one with a PC’s kind of target, refused until it is filled in");
            Checks.Is(Good(RunFile.Template.Replace(": 0,", ": 3,").Replace(": 0}", ": 3}").Replace("\n", "\r\n")).Rows.Length == 2, "blank file, filled in, is read; Windows line ends too");

            var cases = (Dictionary<string, object>)StrictJson.Parse(Embedded("shared/cases.json")); int? N(object o) => o is StrictJson.Number n ? (int)n.Value : null; int done = 0;
            void Case(RunSet set, Dictionary<string, object> c, string name)
            {
                var goal = new RunGoal(N(c["minGeneration"]).Value, N(c["minPrompt"])); var got = RunSelection.Choose(set, goal).Chosen.Row.Target; done++;
                Checks.Is(got == N(c["expected"]), "shared case: " + name, RunWords.Target(got, set.Kind));
            }
            foreach (Dictionary<string, object> c in (List<object>)cases["example"]) Case(RunExample.Set, c, $"example, {N(c["minGeneration"])}% generation, " + (N(c["minPrompt"]) is { } p ? p + "% prompts" : "prompts not protected"));
            string Raw(object o) => o is StrictJson.Number n ? n.Value.ToString(CultureInfo.InvariantCulture) : "null";
            foreach (Dictionary<string, object> c in (List<object>)cases["rows"]) Case(Rows(((List<object>)c["rows"]).Cast<List<object>>().Select(r => Row(Raw(r[0]), Raw(r[1]), Raw(r[2]), Raw(r[3]), Raw(r[4]))).ToArray()), c, (string)c["name"]);
            Checks.Is(done >= 13, "all shared cases ran", done);
        }

        static void Reading()
        {
            var any = Rows(Row("10"), baseline, Row("100"), Row("0")); Checks.Is(any.Rows.Select(r => r.Target).SequenceEqual(new int?[] { null, 100, 10, 0 }) && any.Source == RunSource.Local && any.Cohort == "mine-1" && any.Kind == RunKind.Windows, "rows may come in any order");
            var mac = Good(Text(kind: RunFile.Mac)); var pc = Good(Text());
            Checks.Is(mac.Kind == RunKind.Mac && RunWords.Target(50, mac.Kind) == "Mac GPU 50%" && RunWords.Target(50, pc.Kind) == "GPU 50%" && RunWords.Kind(mac.Kind).Contains("not a setting for a PC") && !RunWords.Kind(pc.Kind).Contains("Mac"), "a Mac’s file is not read as a PC’s: its targets say Mac everywhere");
            var macChoice = RunSelection.Choose(mac, new RunGoal()); var pcChoice = RunSelection.Choose(pc, new RunGoal()); Checks.Is(RunWords.ReadOnly(mac, macChoice).Contains("nothing to apply on this PC") && !RunWords.ReadOnly(mac, macChoice).Contains("yourself") && RunWords.ReadOnly(RunExample.Set, RunSelection.Choose(RunExample.Set, new RunGoal())).Contains("nothing to apply on this PC") && RunWords.ReadOnly(pc, pcChoice).Contains("yourself"), "a Mac’s file and the example offer nothing to apply");

            foreach (var (name, text) in new[] { ("nothing", ""), ("not JSON", "hello"), ("a list", "[]"), ("null", "null"), ("cut off", "{\"schema\": \"perflimiter.comparison.v1\", \"source\""), ("text after the end", Text() + "x"), ("two files", Text() + Text()), ("deep nesting", new string('[', 100000)), ("a comma too many", Text().Replace("}]}", "},]}")), ("a comment", "/* x */" + Text()) })
                Checks.Is(Bad(text) != null, "refused: " + name, Bad(text));
            Checks.Is(new[] { "\\ud800", "\\udc00\\ud800", "\\x", "\\u12g4", "\\u 12", "a\nb" }.All(x => Says(Text(cohort: x), "A text could not be read")), "refused: half a character, an unknown escape, a line break inside a text");
            Checks.Is(Bad(new byte[] { 0x7B, 0xFF, 0x7D })?.Contains("UTF-8") == true && Bad(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(Text())).ToArray())?.Contains("UTF-8") == true, "refused: not UTF-8, for example UTF-16 from an old PowerShell");
            Checks.Is(Bad(Encoding.UTF8.GetPreamble().Concat(B(Text())).ToArray()) == null, "the mark some Windows editors put before UTF-8 is no mistake");
            Checks.Is(Says("{\n\"schema\": 1,\n\"schema\": 2}", "(line 3)"), "a mistake names its line", Bad("{\n\"schema\": 1,\n\"schema\": 2}"));

            Checks.Is(Says(Text(schema: "perflimiter.comparison.v2"), "v2") && Says("{\"rows\": []}", "“schema” is missing") && Says(Text(source: "somebody"), "source") && new[] { "whole-mac", "gpu-during-generation", "" }.All(x => Says(Text(scope: x), "scope")), "head: schema, source and scope are checked");
            Checks.Is(new[] { "", "a b", "/Users/me/x", "C:\\\\x", "é", "a\\u0000", new string('a', 65) }.All(x => Says(Text(cohort: x), "cohort")) && Bad(Text(cohort: new string('a', 64))) == null, "head: the label is short and plain");
            Checks.Is(Says(Text(kind: null), "targetKind") && Says(Text(kind: "watts"), "targetKind") && Says(Text(kind: null, extra: "\"targetKind\": null, "), "targetKind") && Says(Text(extra: "\"model\": \"secret\", "), "“model” in the file"), "head: the kind of target is needed, and unknown fields are named");
            Checks.Is(Says(Text(extra: "\"cohort\": \"other\", "), "twice") && Says(Text(extra: "\"c\\u006fhort\": \"other\", "), "twice") && Says(Text(baseline + "," + Row("50", more: ", \"chipW\": 1")), "twice"), "a field that is there twice is refused, also when written differently");
            Checks.Is(Says(Text(string.Join(",", baseline, Row("50"), Row("50", chip: "20"))), "GPU 50% is there twice") && Says(Text(baseline + "," + baseline), "two baselines"), "a target or baseline that is there twice is refused");
            Checks.Is(Says(Text(Row("50")), "baseline is missing") && Says(Text(""), "rows") && Says(Text(Row("null", decode: "0")), "above zero") && Says(Text("{\"runs\": 3, \"decodeTps\": 1, \"promptTps\": 1, \"chipW\": 1}"), "gpuTargetPct") && Says(Text("7"), "Row 1 is not a row") && Bad(Text(baseline)) == null, "one valid baseline is needed, and enough");

            var figures = new[] { "0", "-0", "-1", "1e999", "1e10", "1e-7", "1e-30", "NaN", "Infinity", "null", "true", "\"96\"", "[96]", "01", "1.", ".5", "+5", "1e", "0x10", "1e99999999999999999", "1234567890123456789012345" };
            var taken = figures.Where(x => new[] { Row("50", decode: x), Row("50", prompt: x), Row("50", chip: x) }.Any(r => Bad(Text(baseline + "," + r)) == null)).ToList(); Checks.Is(taken.Count == 0, "figures are plain numbers above zero", taken.Count == 0 ? figures.Length + " tried" : string.Join(" ", taken));
            Checks.Is(new[] { "0.000001", "1e9", "1E-6", "9.6e1", "96.00", "12345678901234567.890e-9" }.All(x => Bad(Text(baseline + "," + Row("50", decode: x))) == null), "figures: from a millionth to a thousand million, also written with e");
            var runs = new[] { "0", "-3", "2.5", "3.0", "1e1", "1000001", "99999999999999999999", "null", "true", "\"3\"" }.Where(x => !Says(Text(baseline + "," + Row("50", runs: x)), "runs")).ToList(); Checks.Is(runs.Count == 0, "runs are a whole number", string.Join(" ", runs));
            var targets = new[] { "-1", "101", "50.5", "50.0", "\"50\"", "true" }.Where(x => !Says(Text(baseline + "," + Row(x)), "gpuTargetPct")).ToList(); Checks.Is(targets.Count == 0, "targets are whole percent from 0 to 100", string.Join(" ", targets));
            Checks.Is(Says(Text(baseline + "," + Row("50", more: ", \"chipWspread\": 1")), "“chipWspread” in row 2") && Says(Text(baseline + ",{\"gpuTargetPct\": 50, \"runs\": 3, \"decodeTps\": 96, \"chipW\": 30}"), "Row 2: “promptTps”") && Says(Text(baseline + "," + Row("50", more: ", \"chipWSpread\": -1")), "chipWSpread") && Says(Text(baseline + "," + Row("50", more: ", \"chipWSpread\": null")), "chipWSpread"), "a misspelt or missing field is named with its row");

            var all = new[] { baseline }.Concat(Enumerable.Range(0, 101).Select(i => Row(i.ToString(CultureInfo.InvariantCulture)))).ToArray();
            Checks.Is(Rows(all).Rows.Length == 102 && Says(Text(string.Join(",", all) + "," + Row("5")), "more than 102"), "102 rows and no more");
            string whole = Text(); Checks.Is(Bad(whole + new string(' ', RunFile.MostBytes - whole.Length)) == null && Says(whole + new string(' ', RunFile.MostBytes - whole.Length + 1), "1 MB"), "one mebibyte and no more");
            string odd = Bad(Text(extra: "\"a\\u0007\\u202e\\u2028" + new string('x', 500) + "\": 1, ")) ?? ""; Checks.Is(odd.Length is > 0 and < 140 && odd.IndexOfAny(new[] { '\u0007', '\u202E', '\u2028' }) < 0, "messages pass on no control characters and no long texts", odd.Length);
            Checks.Is(Says(Text(source: RunFile.Example, cohort: "m4max-48gb-ac-example", kind: RunFile.Mac), "figures differ") && Says(Encoding.UTF8.GetString(Embedded("shared/example.json")).Replace("\"scope\"", "\"targetKind\": \"" + RunFile.Windows + "\", \"scope\""), "figures differ"), "other figures, or another kind of target, can’t borrow the example’s name");
        }

        static void Choosing()
        {
            RunReason[] Why(RunSet s, RunGoal g) => RunSelection.Choose(s, g).Verdicts.Select(v => v.Reason).ToArray(); var usual = new RunGoal();
            Checks.Is(Why(RunExample.Set, new RunGoal(95, 85)).SequenceEqual(new[] { RunReason.HigherPower, RunReason.Chosen, RunReason.MissesPrompt, RunReason.MissesBoth }) && Why(RunExample.Set, usual).SequenceEqual(new[] { RunReason.HigherPower, RunReason.HigherPower, RunReason.Chosen, RunReason.MissesGeneration }), "every row says why it was chosen or not");
            Checks.Is(Why(Rows(baseline, Row("60", chip: "30"), Row("20", chip: "30.0")), new RunGoal(50)).SequenceEqual(new[] { RunReason.HigherPower, RunReason.Chosen, RunReason.SamePower }), "a tie goes to the least restrictive target and says so");
            var none = RunSelection.Choose(RunExample.Set, new RunGoal(95, 90)); var costly = Rows(baseline, Row("70", chip: "41")); var worse = RunSelection.Choose(costly, usual);
            Checks.Is(none.StaysAsIs && none.OnlyBaselineQualifies && RunWords.Headline(RunExample.Set, none) == "Keep current defaults for this goal." && worse.StaysAsIs && !worse.OnlyBaselineQualifies && RunWords.Detail(RunExample.Set, none) != RunWords.Detail(costly, worse), "keeping the defaults has two reasons, and says which");
            // 95% of 8.6 is 8.17. The last digit decides, and an ordinary division would round it away.
            RunSet At(string decode) => Rows(Row("null", decode: "8.6", prompt: "1000", chip: "40"), Row("40", decode: decode, chip: "30"));
            Checks.Is(RunSelection.Choose(At("8.17"), usual).Chosen.Row.Target == 40 && RunSelection.Choose(At("8.1699999999999999999999"), usual).StaysAsIs && RunSelection.Choose(At("8.1700000000000000000001"), usual).Chosen.Row.Target == 40, "the minimum is compared to the last digit, without rounding");
            Checks.Is(RunSelection.Choose(Rows(Row("null", decode: "999999999.99999999999999", chip: "40"), Row("40", decode: "999999999.99999999999998", chip: "30")), new RunGoal(100)).StaysAsIs && RunSelection.Choose(Rows(Row("null", decode: "100", chip: "40.000000000000000000001"), Row("40", decode: "100", chip: "40")), usual).Chosen.Row.Target == 40, "exact also for long numbers, for speed and for power");
            var far = RunSelection.Choose(Rows(Row("null", decode: "1000000000", prompt: "0.000001", chip: "1000000000"), Row("1", decode: "0.000001", prompt: "1000000000", chip: "0.000001")), new RunGoal(1));
            Checks.Is(far.StaysAsIs && far.Verdicts.All(v => new[] { v.GenerationKept, v.PromptKept, v.PowerRatio }.All(x => !double.IsNaN(x) && !double.IsInfinity(x))), "extreme figures stay finite");
            var held = new RunGoal(0, 400); Checks.Is(held.MinGeneration == 1 && held.MinPrompt == 100 && new RunGoal(900).MinGeneration == 100 && usual.MinGeneration == 95 && !usual.ProtectsPrompts && usual.MinPrompt == 85 && usual.Usual && !held.Usual, "the goal starts at 95% with prompts unprotected, and stays between 1 and 100%");
        }

        static void Trusting()
        {
            const string spread = ", \"decodeTpsSpread\": 1, \"promptTpsSpread\": 10, \"chipWSpread\": ";
            RunSet Set(string more, string runs = "5") => Rows(Row("null", runs, "100", "1000", "40", more), Row("50", runs, chip: "38", more: more)); bool Has(RunSet s, RunChoice c, string part) => RunWords.Trust(s, c).Any(x => x.Contains(part)); var half = new RunGoal(50);
            var wide = Set(spread + "2"); var a = RunSelection.Choose(wide, half); var narrow = Set(spread + "1.9999"); var b = RunSelection.Choose(narrow, half);
            Checks.Is(a.Chosen.Row.Target == 50 && a.Chosen.Power == RunCertainty.WithinSpread && a.Chosen.Generation == RunCertainty.Clear && Has(wide, a, "uncertain") && !Has(wide, a, "variation unknown"), "a difference no larger than the spread is uncertain");
            Checks.Is(b.Chosen.Power == RunCertainty.Clear && !Has(narrow, b, "uncertain") && b.Verdicts[0].Power == RunCertainty.None, "a larger one is not");
            var bare = Set(""); var one = Set(spread + "0", "1"); Checks.Is(new[] { bare, RunExample.Set, one }.All(s => RunSelection.Choose(s, half) is var c && c.Verdicts[1].Power == RunCertainty.Unknown && RunWords.Trust(s, c).Contains("Run-to-run variation unknown.")), "without a spread, or with one run, the variation is unknown");
            Checks.Is(Has(RunExample.Set, RunSelection.Choose(RunExample.Set, half), "Means of 2 runs for a setting: good for exploring") && Has(one, RunSelection.Choose(one, half), "One run for a setting") && !Has(narrow, b, "exploring") && Has(narrow, b, "battery"), "few runs are for exploring, and chip power is never sold as battery time");
            var alone = Rows(baseline); Checks.Is(Has(alone, RunSelection.Choose(alone, half), "nothing to choose between") && RunSelection.Choose(alone, half).StaysAsIs, "limits off alone: valid, and nothing to choose");
        }

        // Four settings of a made-up card. GPU 80% and GPU 70% both meet 95%, 4 W apart.
        internal static string Cards(string chipSpread, string runs = "5")
        {
            string more = ", \"decodeTpsSpread\": 1.5, \"promptTpsSpread\": 12, \"chipWSpread\": " + chipSpread;
            return string.Join(",", Row("null", runs, "61.4", "1180", "318.5", more), Row("80", runs, "60.2", "1144", "251", more), Row("60", runs, "55.1", "1020", "249", more), Row("70", runs, "59.0", "1101", "247", more));
        }
        static void Near()
        {
            const string doubt = "Which uses less is uncertain."; (RunSet S, RunChoice C) Ask(string spread, string runs = "5", int least = 95) { var s = Good(Text(Cards(spread, runs))); return (s, RunSelection.Choose(s, new RunGoal(least))); }
            var (s, c) = Ask("9"); Checks.Is(c.Chosen.Row.Target == 70 && c.Verdicts.Where(v => v.Close).Select(v => v.Row.Target).SequenceEqual(new int?[] { 80 }) && RunWords.Detail(s, c).Contains(" GPU 80% also met your goal,") && RunWords.Detail(s, c).EndsWith(doubt, StringComparison.Ordinal) && RunWords.Copy(s, c).Contains(doubt), "another target that is as good within the runs’ own variation is named beside the result, which stays the measured one", RunWords.Detail(s, c));
            var (s4, c4) = Ask("4"); var clear = new[] { Ask("3.9999"), Ask("9", "1") }; Checks.Is(RunWords.Detail(s4, c4).Contains(doubt) && clear.All(x => x.C.Chosen.Row.Target == 70 && !x.C.Verdicts.Any(v => v.Close) && !RunWords.Detail(x.S, x.C).Contains(doubt)), "not when the difference is larger, or when one run says nothing about variation");
            var costly = Good(Text(string.Join(",", Row("null", more: ", \"chipWSpread\": 2"), Row("70", chip: "31", more: ", \"chipWSpread\": 2")))); var stays = RunSelection.Choose(costly, new RunGoal()); Checks.Is(stays.StaysAsIs && RunWords.Detail(costly, stays).Contains("GPU 70% also met") && RunWords.Detail(costly, stays).Contains(doubt), "the same when limits off wins by a hair");
            var many = Good(Text(string.Join(",", new[] { "null", "90", "80", "70", "60", "50" }.Select((t, i) => Row(t, chip: (40 - i).ToString(CultureInfo.InvariantCulture), more: ", \"chipWSpread\": 9"))))); Checks.Is(RunWords.Detail(many, RunSelection.Choose(many, new RunGoal())).Contains(" 4 other targets also met"), "many of them are counted, not listed");
            string F(double v, int digits) => v.ToString("F" + digits); string said = RunWords.Sentence(s, c, c.Verdicts[1]);
            Checks.Is(said == $"GPU 80%, mean of 5 runs. Meets your goal, more chip power, uncertain. Generation {F(60.2, 1)} tokens per second, {F(98, 1)}% of limits off, uncertain. Long prompt 1144 tokens per second, {F(96.9, 1)}% of limits off. Chip power {F(251, 1)} watts, {F(78.8, 1)}% of limits off.", "the sentence for a screen reader says what is uncertain, in order", said);
            Checks.Is(RunWords.Copy(s, c).Contains($"{F(60.2, 1)} ({F(98, 1)}%, uncertain)") && RunWords.Copy(s, c).Contains($"1144 ({F(96.9, 1)}%)"), "the copy keeps the marks of what is uncertain");
            Checks.Is(RunWords.ReadOnly(s, c).Contains("takes watts: 70% of the card’s default limit"), "the result says that the control takes watts, and of what the percent are");
        }

        static void Wording()
        {
            string F(double v, int digits) => v.ToString("F" + digits); var s = RunExample.Set; var c = RunSelection.Choose(s, new RunGoal()); string text = RunWords.Detail(s, c);
            Checks.Is(new[] { 66.2, 86.0, 95.8, 71.8 }.All(x => text.Contains(F(x, 1))) && RunWords.Headline(s, c) == "Mac GPU 30% used the least chip power that met your goal.", "the result names both speeds and both powers", text);
            Checks.Is(RunWords.Kept(.94999, 95, false) == F(94.999, 3) + "%" && RunWords.Kept(.95, 95, true) == F(95, 1) + "%" && RunWords.Kept(.958, 96, false) == F(95.8, 1) + "%" && RunWords.Kept(.94999, null, true) == F(95, 1) + "%" && RunWords.Kept(.95, 95, false) == "just under 95%", "rounding never hides a miss");
            var mine = Good(Text(cohort: "secret-label")); var copies = new[] { RunWords.Copy(mine, RunSelection.Choose(mine, new RunGoal(50, 60))), RunWords.Copy(s, c) };
            var told = new[] { "secret-label", "m4max-48gb", "Qwen", "oMLX", "C:\\", "json", Environment.UserName, Environment.MachineName }.Where(w => w.Length > 2 && copies.Any(x => x.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            Checks.Is(told.Count == 0 && copies.All(x => x.Contains("Limits off") && x.Contains("Goal: keep at least")) && copies[0].Contains("60% of long-prompt speed") && copies[0].Contains("own measurements on a PC") && copies[1].Contains("M4 Max Mac") && copies[1].Contains("not a setting for a PC"), "the copy names no label, model, path or computer, and says what was measured where", string.Join(" ", told));
        }

        static void Desk()
        {
            var d = new RunDesk(); Checks.Is(d.Runs == null && d.Mine == null && d.Waiting == null && d.Goal.Usual, "page: starts empty"); d.ShowExample(); Checks.Is(d.Runs == RunExample.Set && d.Mine == null, "page: the example stays apart from your own");
            d = new RunDesk(); d.Take(B(Text(cohort: "desk-1"))); bool asked = d.Waiting?.Cohort == "desk-1" && d.Runs == null && !d.Confirm() && d.Runs == null; d.Comparable = true; bool counts = d.Confirm() && d.Runs?.Cohort == "desk-1" && d.Waiting == null;
            d.Take(B(Text(cohort: "desk-2"))); bool again = !d.Comparable && d.Runs?.Cohort == "desk-1"; d.DropWaiting(); Checks.Is(asked && counts && again && d.Runs?.Cohort == "desk-1" && d.Waiting == null, "page: a file counts only once its rows are said to belong together, each time");
            d.Goal = new RunGoal(97); d.Take(B("{")); bool kept = d.Problem.Contains("Nothing was changed") && d.Runs?.Cohort == "desk-1" && d.Goal.MinGeneration == 97; d.Take(B(Text(cohort: "waits"))); d.Take(new byte[0]); kept &= d.Waiting?.Cohort == "waits" && d.Problem != null; d.ShowExample(); kept &= d.Mine?.Cohort == "desk-1" && d.Problem == null; d.ShowMine();
            Checks.Is(kept && d.Runs?.Cohort == "desk-1", "page: a bad file keeps the last good comparison"); d.Clear(); Checks.Is(d.Runs == null && d.Mine == null && d.Waiting == null && d.Problem == null && d.Goal.Usual, "page: clearing forgets everything");
            d = new RunDesk(); int first = d.Begin(); bool busy = d.Reading; d.Clear(); bool dropped = !d.Reading && !d.End(first, B(Text()), null) && d.Waiting == null; first = d.Begin(); int second = d.Begin(); dropped &= !d.End(first, B(Text(cohort: "older")), null) && d.Reading && d.End(second, B(Text(cohort: "newer")), null) && !d.Reading && d.Waiting?.Cohort == "newer";
            Checks.Is(busy && dropped, "page: a slow file does not come back after Clear everything, and the last one opened counts");
            d = new RunDesk(); d.Take(B("{")); string once = d.Problem; d.Take(B("{")); string twice = d.Problem; d.Take(B("{")); string thrice = d.Problem; d.Take(B("[]")); Checks.Is(twice.Contains("Read 2 times") && thrice.Contains("Read 3 times") && once != twice && !once.Contains("times") && !d.Problem.Contains("times"), "page: the same mistake again is a new message", twice);

            string dir = Path.Combine(Data.Folder, "runs-check"), small = Path.Combine(dir, "a.json"), big = Path.Combine(dir, "b.json"); Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllBytes(small, B(Text())); File.WriteAllBytes(big, new byte[3 << 20]); using (new FileStream(small, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) Checks.Is(RunDesk.Bytes(small).Data?.Length == B(Text()).Length, "file: read while an editor has it open");
                Checks.Is(RunDesk.Bytes(big).Data?.Length == RunFile.MostBytes + 1, "file: never more than a byte beyond the limit"); Checks.Is(new[] { dir, Path.Combine(dir, "none"), "", "a|b", "NUL", "\\\\.\\pipe\\none" }.All(x => RunDesk.Bytes(x) is (null, { Length: > 0 })) && Directory.GetFiles(dir).Length == 2, "file: a folder, nothing, or a device is refused, and reading leaves nothing behind");
            }
            finally { Directory.Delete(dir, true); }
            // Read-only by construction: the two sources name none of the app's ways to act, to store or to send.
            var ways = new[] { "RunComparison.cs", "CompareRuns.cs" }.SelectMany(f => { string code = Encoding.UTF8.GetString(Embedded("source/" + f)); return new[] { "Engine", "Shell", "PowerPlan", "GpuLimit", "GpuAgent", "Process", "Profile", "Settings", "Data.", "Registry", "File.Write", "File.Create", "Stream.Write", "WebRequest", "WebClient", "HttpClient", "Socket", "DllImport" }.Where(code.Contains).Select(w => f + ": " + w); }).ToList();
            Checks.Is(ways.Count == 0, "page: it has no way to change a setting, store, start or send anything", ways.Count == 0 ? null : string.Join(", ", ways));
        }
    }

    // The page in the real window: a person who opens a file, asks a question, copies the answer and clears it.
    internal static partial class Interface
    {
        static void CompareRunsPage(Shell s, MainWindow w, System.Windows.Threading.Dispatcher d)
        {
            string file = Path.Combine(Data.Folder, "runs-check.json"), put = null; var ask = CompareRuns.Ask; var clipboard = CompareRuns.Put; var load = CompareRuns.Load; var announce = U.Announce; var said = new List<string>(); using var gate = new ManualResetEvent(false);
            void Write(string text) => File.WriteAllText(file, text, new UTF8Encoding(false));
            // The names of the switches and sliders, and the pattern a screen reader uses for them.
            CheckBox Tick(string name) => Find<CheckBox>(w).First(x => AutomationProperties.GetName(x).StartsWith(name, StringComparison.Ordinal)); void Flip(string name) => ((IToggleProvider)new CheckBoxAutomationPeer(Tick(name)).GetPattern(PatternInterface.Toggle)).Toggle();
            Slider Minimum(string name) => Find<Slider>(w).First(x => AutomationProperties.GetName(x).StartsWith(name, StringComparison.Ordinal)); bool Shown(string text) => Find<TextBlock>(w).Any(x => x.IsVisible && x.Text.Contains(text)); bool Offers(string text) => Find<Button>(w).Any(x => x.IsVisible && x.Content as string == text);
            List<string> Lines() => Find<Spoken>(w).Where(x => x.IsVisible).Select(x => AutomationProperties.GetName(x)).Where(x => x.Length > 0).ToList(); void Look(string name) { Thread.Sleep(500); Shoot(w, d, name); d.Invoke(() => { Names(w, name); Inside(w, name); }); }
            bool Opened(Func<bool> until) { d.Invoke(() => Click(w, "Open my results…")); return Checks.Until(() => d.Invoke(until)); }
            Directory.CreateDirectory(Data.Folder);
            try
            {
                CompareRuns.Ask = _ => file; CompareRuns.Put = text => put = text; U.Announce = t => said.Add(t.Text);
                d.Invoke(() => { s.SetTheme("dark"); w.Go("ai"); }); Look("compare-empty"); Checks.Is(d.Invoke(() => Shown("Nothing is open.") && !Offers("Copy comparison") && Lines().Count == 0), "Compare runs starts empty");
                d.Invoke(() => { Click(w, "Copy a blank results file"); Checks.Is(put == RunFile.Template.Replace("\n", "\r\n"), "Compare runs: the blank file goes to the clipboard"); Checks.Is(said.Any(x => x.StartsWith("A blank file is on the clipboard", StringComparison.Ordinal)) && Offers("How to measure"), "Compare runs: a screen reader hears the answer, and the guide is offered"); Click(w, "Explore one M4 Max example"); w.UpdateLayout(); Checks.Is(Offers("Copy a blank results file"), "Compare runs: the example does not take the blank file away"); });
                Look("compare-example-dark"); d.Invoke(() =>
                {
                    var order = Find<TextBlock>(w).Where(x => x.IsVisible).Select(x => x.Text).ToList(); Checks.Is(order.FindIndex(x => x.StartsWith("Mac GPU 30% used")) is >= 0 and var answer && answer < order.FindIndex(x => x.StartsWith("Keep at least")) && !Shown("In the file, decodeTps"), "Compare runs: the answer comes first, before the sliders and without the notes about the file");
                    var lines = Lines(); Checks.Is(Shown("Mac GPU 30% used the least chip power") && Shown("nothing to apply on this PC") && lines.Count == 4 && lines[2].StartsWith("Mac GPU 30%, mean of 2 runs. Lowest chip power", StringComparison.Ordinal), "Compare runs: the example is shown as a Mac’s, one sentence for each row", lines.Count > 2 ? lines[2] : null);
                    Flip("Also protect long prompts"); w.UpdateLayout(); bool first = Shown("Mac GPU 50% used the least"); Minimum("Minimum long-prompt").Value = 90; w.UpdateLayout(); bool second = Shown("Keep current defaults for this goal."); Click(w, "Copy comparison"); Click(w, "Reset goal"); w.UpdateLayout();
                    Checks.Is(first && second && put.Contains("Keep current defaults") && put.Contains("90% of long-prompt speed") && Shown("Mac GPU 30% used the least") && Tick("Also protect").IsChecked == false && Minimum("Minimum generation").Value == 95, "Compare runs: the second minimum, its value, copy and reset do what they say", $"{first} {second}");
                });
                d.Invoke(() => { s.SetTheme("light"); Flip("Also protect long prompts"); }); Look("compare-example-light"); d.Invoke(() => Find<ScrollViewer>(w).First(x => x.ScrollableHeight > 0).ScrollToEnd()); Look("compare-example-light-end");
                var usual = Theme.HighContrast; d.Invoke(() => { Theme.HighContrast = () => true; s.SetTheme("dark"); Find<ScrollViewer>(w).First(x => x.ScrollableHeight > 0).ScrollToVerticalOffset(300); }); Look("compare-high-contrast"); d.Invoke(() => { Theme.HighContrast = usual; s.SetTheme("dark"); });

                Write("{"); Checks.Is(Opened(() => Shown("Nothing was changed.")) && d.Invoke(() => Shown("Mac GPU 50% used")), "Compare runs: a broken file changes nothing but the message"); Look("compare-problem");
                Checks.Is(Opened(() => Shown("Read 2 times")) && d.Invoke(() => said.Count(x => x.Contains("Nothing was changed.")) == 2), "Compare runs: the same mistake again is seen and heard");
                Write(RunComparison.Text(RunComparison.Cards("9"), cohort: "made-up-figures")); Checks.Is(Opened(() => Offers("Compare these runs")) && d.Invoke(() => !Find<Button>(w).First(x => x.Content as string == "Compare these runs").IsEnabled && Shown("80%, 70%, 60%") && !Offers("Explore one M4 Max example")), "Compare runs: a valid file is described and waits for one confirmation, with nothing else to open"); Look("compare-file");
                d.Invoke(() => { Flip("Every row comes from the same computer"); w.UpdateLayout(); Click(w, "Compare these runs"); w.UpdateLayout(); }); Look("compare-own-dark"); d.Invoke(() => { Checks.Is(Shown("Your results: made-up-figures") && Shown("Chip power is the power of the graphics card.") && Shown("GPU 70% used the least") && !Shown("Mac GPU") && Shown("set the power limit of the graphics card yourself"), "Compare runs: own results, once confirmed"); Checks.Is(Shown("Which uses less is uncertain.") && Lines().Any(x => x.Contains("% of limits off, uncertain.")), "Compare runs: what is uncertain is shown and spoken"); Click(w, "Copy comparison"); Checks.Is(!put.Contains("made-up-figures") && put.Contains("GPU 70%"), "Compare runs: the copy leaves the label out"); });
                d.Invoke(() => { w.Go("overview"); w.UpdateLayout(); w.Go("ai"); w.UpdateLayout(); Checks.Is(Shown("Your results: made-up-figures"), "Compare runs: a look at another page loses nothing"); w.Width = w.MinWidth; w.Height = w.MinHeight; }); Look("compare-small"); d.Invoke(() => Find<ScrollViewer>(w).First(x => x.ScrollableHeight > 0).ScrollToVerticalOffset(520)); Look("compare-small-table");
                Write(RunComparison.Text(RunComparison.Cards("9"), cohort: "made-up-mac", kind: RunFile.Mac)); Checks.Is(Opened(() => Offers("Compare these runs")), "Compare runs: a file from a Mac can be opened");
                d.Invoke(() => { Flip("Every row comes from the same computer"); w.UpdateLayout(); Click(w, "Compare these runs"); w.UpdateLayout(); Checks.Is(Shown("Your results: made-up-mac") && Shown("They are not a setting for a PC. You confirmed") && !Shown("Chip power is the power of the graphics card."), "Compare runs: the chip power of a Mac is not called that of a graphics card"); });
                d.Invoke(() => { w.Width = 1020; w.Height = 720; Click(w, "Clear everything"); w.UpdateLayout(); Checks.Is(Shown("Nothing is open.") && Lines().Count == 0 && !Offers("Back to my results"), "Compare runs: Clear everything forgets the file"); });
                // A slow file: the person looks at another page meanwhile, or clears everything.
                CompareRuns.Load = path => { gate.WaitOne(20000); return RunDesk.Bytes(path); }; Checks.Is(Opened(() => Shown("Reading the file…")), "Compare runs: a slow file is said to be read"); d.Invoke(() => { w.Go("overview"); w.UpdateLayout(); w.Go("ai"); w.UpdateLayout(); }); gate.Set();
                Checks.Is(Checks.Until(() => d.Invoke(() => Offers("Compare these runs") && !Shown("Reading the file…"))), "Compare runs: a slow file arrives on the page that is open now"); gate.Reset();
                d.Invoke(() => { Click(w, "Don’t use this file"); Click(w, "Explore one M4 Max example"); Click(w, "Open my results…"); w.UpdateLayout(); Click(w, "Clear everything"); }); gate.Set(); Thread.Sleep(800); Checks.Is(d.Invoke(() => Shown("Nothing is open.") && !Offers("Compare these runs") && !Shown("Reading the file…")), "Compare runs: a slow file does not undo Clear everything");
                Checks.Is(!s.Engine.Changed, "Compare runs changed nothing on this PC");
            }
            finally { CompareRuns.Ask = ask; CompareRuns.Put = clipboard; CompareRuns.Load = load; U.Announce = announce; gate.Set(); File.Delete(file); }
        }
    }
}
