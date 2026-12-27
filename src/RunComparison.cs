// "How little chip power did a local model use while keeping the speed I need?"
// Reads one comparison file (perflimiter.comparison.v1, docs/compare-runs.md) and picks among its measured rows. The rules, the
// format and the shared cases are those of the Mac app. Pure: nothing is measured, guessed between two rows, applied, stored or sent.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace PerfLimiter
{
    internal enum RunSource { Example, Local }
    /// What a target of 50% is 50% of. A number of one kind says nothing about the other.
    internal enum RunKind { Mac, Windows }
    internal enum RunReason { Chosen, HigherPower, SamePower, MissesGeneration, MissesPrompt, MissesBoth }
    /// Against the baseline: is the difference larger than what the runs of one setting differ by? None: this is the baseline.
    internal enum RunCertainty { None, Unknown, WithinSpread, Clear }

    internal sealed class RunRow
    {
        internal readonly int? Target;                                      // null: limits off, the baseline
        internal readonly int Runs;
        internal readonly decimal Generation, Prompt, Chip;                 // means: tokens per second while writing and while reading a long prompt, and chip watts while writing
        internal readonly decimal? GenerationSpread, PromptSpread, ChipSpread;      // largest minus smallest run, where the file gives it
        internal RunRow(int? target, int runs, decimal generation, decimal prompt, decimal chip, decimal? generationSpread = null, decimal? promptSpread = null, decimal? chipSpread = null)
        { Target = target; Runs = runs; Generation = generation; Prompt = prompt; Chip = chip; GenerationSpread = generationSpread; PromptSpread = promptSpread; ChipSpread = chipSpread; }
        internal bool Same(RunRow o) => Target == o.Target && Runs == o.Runs && Generation == o.Generation && Prompt == o.Prompt && Chip == o.Chip
            && GenerationSpread == o.GenerationSpread && PromptSpread == o.PromptSpread && ChipSpread == o.ChipSpread;
    }

    internal sealed class RunSet
    {
        internal readonly RunSource Source; internal readonly RunKind Kind;
        internal readonly string Cohort;                                    // the person's own label; never leaves the page
        internal readonly RunRow[] Rows;                                    // limits off first, then from the highest target to the lowest
        internal RunSet(RunSource source, RunKind kind, string cohort, IEnumerable<RunRow> rows)
        { Source = source; Kind = kind; Cohort = cohort; Rows = rows.OrderByDescending(r => r.Target ?? int.MaxValue).ToArray(); }
        internal RunRow Baseline => Rows[0];
        internal int FewestRuns => Rows.Min(r => r.Runs);
        internal bool Same(RunSet o) => Source == o.Source && Kind == o.Kind && Cohort == o.Cohort && Rows.Length == o.Rows.Length && Rows.Zip(o.Rows, (a, b) => a.Same(b)).All(x => x);
    }

    // ---- reading a file

    internal sealed class FileProblem : Exception { internal FileProblem(string text) : base(text) { } }

    // Reads JSON that came from somebody else. JavaScriptSerializer keeps one of two equal names without saying so and rounds
    // some numbers; a file that is to be judged must not be read two ways. Objects are dictionaries, lists are lists, null is null.
    internal static class StrictJson
    {
        internal sealed class Number { internal readonly decimal Value; internal readonly bool Whole; internal Number(decimal value, bool whole) { Value = value; Whole = whole; } }
        /// The format needs three levels. More would only be there to exhaust the stack.
        const int Deepest = 8;
        /// This many characters hold every value a measurement can have, exactly.
        const int LongestNumber = 24;

        internal static object Parse(byte[] data)
        {
            string text;
            try { text = new UTF8Encoding(false, true).GetString(data); } catch (DecoderFallbackException) { throw new FileProblem("The file is not plain text (UTF-8)."); }
            // Some Windows editors put a mark in front that says "this is UTF-8". It is no part of the text.
            return new Reader(text.Length > 0 && text[0] == '\uFEFF' ? text.Substring(1) : text).Whole();
        }

        sealed class Reader
        {
            readonly string s; int at;
            internal Reader(string text) { s = text; }
            internal object Whole() { object v = Value(0); Space(); if (at < s.Length) throw Fail("There is something after the end of the data"); return v; }

            FileProblem Fail(string what) => new(what + " (line " + (1 + s.Take(Math.Min(at, s.Length)).Count(c => c == '\n')).ToString(CultureInfo.InvariantCulture) + ").");
            bool Next(char c) => at < s.Length && s[at] == c;
            bool Digit() => at < s.Length && s[at] >= '0' && s[at] <= '9';
            void Digits() { while (Digit()) at++; }
            void Space() { while (Next(' ') || Next('\t') || Next('\n') || Next('\r')) at++; }
            bool Take(char c) { Space(); if (!Next(c)) return false; at++; return true; }
            bool Word(string w) { if (string.CompareOrdinal(s, at, w, 0, w.Length) != 0) return false; at += w.Length; return true; }

            object Value(int depth)
            {
                if (depth >= Deepest) throw Fail("The data is nested too deeply");
                Space(); if (at >= s.Length) throw Fail("The file ends too early");
                if (Next('{')) return Object(depth);
                if (Next('[')) return List(depth);
                if (Next('"')) return Text();
                if (Word("null")) return null;
                if (Word("true")) return true;
                if (Word("false")) return false;
                return Figure();
            }
            Dictionary<string, object> Object(int depth)
            {
                at++; var all = new Dictionary<string, object>(StringComparer.Ordinal); if (Take('}')) return all;
                do
                {
                    Space(); if (!Next('"')) throw Fail("A field name in quotes is missing");
                    string key = Text(); if (!Take(':')) throw Fail("A colon is missing after a field name");
                    if (all.ContainsKey(key)) throw Fail("The field “" + Shown(key) + "” is there twice");
                    all[key] = Value(depth + 1);
                } while (Take(','));
                if (!Take('}')) throw Fail("A comma or closing brace is missing"); return all;
            }
            List<object> List(int depth)
            {
                at++; var all = new List<object>(); if (Take(']')) return all;
                do all.Add(Value(depth + 1)); while (Take(','));
                if (!Take(']')) throw Fail("A comma or closing bracket is missing"); return all;
            }
            string Text()
            {
                at++; var b = new StringBuilder();
                while (at < s.Length)
                {
                    char c = s[at++];
                    if (c == '"') return Paired(b.ToString());
                    if (c < ' ') throw Fail("A text could not be read");
                    if (c != '\\') { b.Append(c); continue; }
                    if (at >= s.Length) break;
                    c = s[at++]; int known = "\"\\/bfnrt".IndexOf(c);
                    if (known >= 0) { b.Append("\"\\/\b\f\n\r\t"[known]); continue; }
                    if (c != 'u' || at + 4 > s.Length || !ushort.TryParse(s.Substring(at, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort code)) throw Fail("A text could not be read");
                    b.Append((char)code); at += 4;
                }
                throw Fail("A text has no closing quote");
            }
            /// Half of a character that needs two is no text.
            string Paired(string t)
            {
                for (int i = 0; i < t.Length; i++) if (char.IsSurrogate(t[i])) { if (i + 1 < t.Length && char.IsSurrogatePair(t[i], t[i + 1])) i++; else throw Fail("A text could not be read"); }
                return t;
            }
            Number Figure()
            {
                int start = at, places = 0, power = 0; bool whole = true, readable = true;
                if (Next('-')) at++;
                if (!Digit()) throw Fail("Something here is not a value");
                if (Next('0')) { at++; if (Digit()) throw Fail("A number starts with 0"); } else Digits();
                if (Next('.')) { whole = false; int from = ++at; if (!Digit()) throw Fail("A number is incomplete"); Digits(); places = at - from; }
                if (Next('e') || Next('E'))
                {
                    whole = false; int from = ++at; if (Next('+') || Next('-')) at++;
                    if (!Digit()) throw Fail("A number is incomplete"); Digits();
                    readable = int.TryParse(s.Substring(from, at - from), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out power);
                }
                // A Decimal has 28 places. A number that needs more would be rounded, so it is refused instead.
                if (at - start > LongestNumber || !readable || (long)places - power > 28
                    || !decimal.TryParse(s.Substring(start, at - start), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out decimal d))
                    throw Fail("A number is too long or too large");
                return new Number(d, whole);
            }
        }

        /// A piece of somebody else's file inside a message: short, on one line, without characters that can't be seen.
        internal static string Shown(string text)
        {
            var b = new StringBuilder();
            foreach (char c in text) if (!(char.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)) b.Append(c);
            return b.Length > 40 ? b.ToString(0, 40) + "…" : b.ToString();
        }
    }

    internal static class RunFile
    {
        internal const string Schema = "perflimiter.comparison.v1", Scope = "chip-during-generation", Example = "published-example", Local = "local-summary";
        internal const string Mac = "mac-gpu-calibrated-percent", Windows = "windows-gpu-default-power-percent";
        internal const int MostBytes = 1 << 20;
        /// The baseline and every whole percent from 0 to 100.
        internal const int MostRows = 102;
        /// Far outside anything a computer reads or draws, and inside what stays exact.
        static readonly BigInteger least = Exact(0.000001m), most = Exact(1_000_000_000m);

        /// The figure in steps of 10^-28, the smallest a Decimal has. Comparing Decimals themselves could round when one has many places and the other is large.
        internal static BigInteger Exact(decimal d)
        {
            int[] p = decimal.GetBits(d); BigInteger m = ((BigInteger)(uint)p[2] << 64) + ((BigInteger)(uint)p[1] << 32) + (uint)p[0];
            return (p[3] < 0 ? -m : m) * BigInteger.Pow(10, 28 - ((p[3] >> 16) & 0xFF));
        }

        /// The comparison, or null and what is wrong with the file.
        internal static RunSet Read(byte[] data, out string problem)
        {
            problem = null; try { return Parse(data); } catch (FileProblem p) { problem = p.Message; return null; }
        }

        static FileProblem No(string text) => new(text);
        static string Word(Dictionary<string, object> o, string key) => o.TryGetValue(key, out object v) ? v as string : null;

        static RunSet Parse(byte[] data)
        {
            if (data.Length > MostBytes) throw No("The file is larger than 1 MB.");
            if (StrictJson.Parse(data) is not Dictionary<string, object> top) throw No("This is not a comparison file.");
            string version = Word(top, "schema") ?? throw No("This is not a comparison file: “schema” is missing.");
            if (version != Schema) throw No("This version cannot read “" + StrictJson.Shown(version) + "”. It reads " + Schema + ".");
            Only(top, "the file", "schema", "source", "scope", "cohort", "targetKind", "rows");
            string from = Word(top, "source"); if (from != Example && from != Local) throw No("“source” must be " + Local + ".");
            if (Word(top, "scope") != Scope) throw No("“scope” must be " + Scope + ". Power of the whole PC, the processor or the battery is not the same thing.");
            string cohort = Word(top, "cohort");
            if (cohort == null || cohort.Length is < 1 or > 64 || !cohort.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_' or '.'))
                throw No("“cohort” must be a label of 1 to 64 letters, digits, dots, hyphens or underscores.");
            var kind = RunKind.Mac;
            if (top.ContainsKey("targetKind"))
            {
                string k = Word(top, "targetKind"); if (k != Mac && k != Windows) throw No("“targetKind” must be " + Windows + " or, for a file from a Mac, " + Mac + ".");
                kind = k == Mac ? RunKind.Mac : RunKind.Windows;
            }
            else if (from == Local) throw No("“targetKind” is missing: it says what the GPU targets are a percentage of.");

            if (!top.TryGetValue("rows", out object some) || some is not List<object> { Count: > 0 } list) throw No("“rows” is missing or empty.");
            if (list.Count > MostRows) throw No($"There are more than {MostRows} rows.");
            var rows = new List<RunRow>();
            foreach (object item in list)
            {
                var r = Row(item, rows.Count + 1);
                if (rows.Any(x => x.Target == r.Target)) throw No(r.Target is { } t ? $"GPU {t}% is there twice. One file holds one row for each target." : "There are two baselines (gpuTargetPct null). One file holds exactly one.");
                rows.Add(r);
            }
            if (rows.All(r => r.Target != null)) throw No("The baseline is missing: one row with gpuTargetPct null, measured with limits off.");
            var set = new RunSet(from == Example ? RunSource.Example : RunSource.Local, kind, cohort, rows);
            // The example's name comes with a claim about where it was measured, so it is not lent to other figures.
            if (set.Source == RunSource.Example && !set.Same(RunExample.Set)) throw No("This says it is the published example, but its figures differ. Use " + Local + " for your own.");
            return set;
        }

        static RunRow Row(object item, int n)
        {
            if (item is not Dictionary<string, object> o) throw No($"Row {n} is not a row.");
            Only(o, "row " + n, "gpuTargetPct", "runs", "decodeTps", "promptTps", "chipW", "decodeTpsSpread", "promptTpsSpread", "chipWSpread");
            StrictJson.Number Figure(string key) => o.TryGetValue(key, out object v) ? v as StrictJson.Number : null;
            int Whole(string key, int low, int high) => Figure(key) is { Whole: true } x && x.Value >= low && x.Value <= high ? (int)x.Value : throw No($"Row {n}: “{key}” must be a whole number from {low} to {high}.");
            decimal Positive(string key) => Figure(key) is { } x && Exact(x.Value) >= least && Exact(x.Value) <= most ? x.Value : throw No($"Row {n}: “{key}” must be a number above zero.");
            decimal? Spread(string key)
            {
                if (!o.ContainsKey(key)) return null;
                return Figure(key) is { } x && x.Value >= 0 && Exact(x.Value) <= most ? x.Value : throw No($"Row {n}: “{key}” must be zero or more, or left out.");
            }
            if (!o.TryGetValue("gpuTargetPct", out object given)) throw No($"Row {n}: “gpuTargetPct” is missing. It is null for limits off.");
            int? target = null; if (given != null) target = Whole("gpuTargetPct", 0, 100);
            return new RunRow(target, Whole("runs", 1, 1_000_000), Positive("decodeTps"), Positive("promptTps"), Positive("chipW"), Spread("decodeTpsSpread"), Spread("promptTpsSpread"), Spread("chipWSpread"));
        }

        /// A misspelt optional field would otherwise be lost without a word.
        static void Only(Dictionary<string, object> o, string place, params string[] known)
        {
            if (o.Keys.Where(k => !known.Contains(k)).OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() is { } odd) throw No("“" + StrictJson.Shown(odd) + "” in " + place + " is not part of this format.");
        }

        /// shared/comparison/v1/template.json for a PC. It is refused until the zeros are replaced.
        internal static readonly string Template = string.Join("\n",
            "{",
            "  \"schema\": \"" + Schema + "\",",
            "  \"source\": \"" + Local + "\",",
            "  \"scope\": \"" + Scope + "\",",
            "  \"targetKind\": \"" + Windows + "\",",
            "  \"cohort\": \"my-comparison-1\",",
            "  \"rows\": [",
            "    {\"gpuTargetPct\": null, \"runs\": 0, \"decodeTps\": 0, \"promptTps\": 0, \"chipW\": 0},",
            "    {\"gpuTargetPct\": 50,   \"runs\": 0, \"decodeTps\": 0, \"promptTps\": 0, \"chipW\": 0}",
            "  ]",
            "}",
            "");
    }

    /// The published measurement of one Mac; the same figures as shared/comparison/v1/example.json. History, not advice for a PC.
    internal static class RunExample
    {
        internal static readonly RunSet Set = new(RunSource.Example, RunKind.Mac, "m4max-48gb-ac-example", new[]
        {
            new RunRow(null, 2, 138.7m, 1576m, 86.0m), new RunRow(50, 2, 136.7m, 1391m, 81.7m), new RunRow(30, 2, 132.9m, 1132m, 66.2m), new RunRow(10, 2, 82.4m, 556m, 32.1m),
        });
        internal const string Context = "Measured once, on a Mac: an M4 Max with 48 GB, plugged in, PerfLimiter 1.1.0 for the Mac, Qwen4-35B-A3B, 4-bit MLX, served by oMLX. Means of two runs per setting. Long prompts were tested separately. It says nothing about your PC.";
    }

    // ---- choosing

    /// What the person needs, in whole percent of the speed with limits off.
    internal sealed class RunGoal
    {
        internal const int Least = 1, Most = 100, UsualGeneration = 95, UsualPrompt = 85;
        internal readonly int MinGeneration, MinPrompt; internal readonly bool ProtectsPrompts;
        internal RunGoal(int minGeneration, bool protectsPrompts, int minPrompt) { MinGeneration = Kept(minGeneration); ProtectsPrompts = protectsPrompts; MinPrompt = Kept(minPrompt); }
        internal RunGoal(int minGeneration = UsualGeneration, int? minPrompt = null) : this(minGeneration, minPrompt != null, minPrompt ?? UsualPrompt) { }
        static int Kept(int v) => Math.Max(Least, Math.Min(Most, v));
        /// The prompt minimum if it counts.
        internal int? Prompt => ProtectsPrompts ? MinPrompt : null;
        internal bool Usual => MinGeneration == UsualGeneration && !ProtectsPrompts && MinPrompt == UsualPrompt;
    }

    internal sealed class RunVerdict
    {
        internal RunRow Row; internal RunReason Reason;
        /// The decision, made on the exact figures. The shares are for showing only.
        internal bool GenerationOk, PromptOk;
        internal double GenerationKept, PromptKept, PowerRatio;
        internal RunCertainty Generation, Prompt, Power;
        /// Meets the goal with more chip power than the chosen row, but by no more than the runs of one setting differ. The order of the two is uncertain.
        internal bool Close;
    }

    internal sealed class RunChoice
    {
        internal readonly RunGoal Goal; internal readonly RunVerdict[] Verdicts;
        /// Always there: the baseline keeps 100% of itself.
        internal readonly RunVerdict Chosen;
        internal RunChoice(RunGoal goal, RunVerdict[] verdicts) { Goal = goal; Verdicts = verdicts; Chosen = verdicts.First(v => v.Reason == RunReason.Chosen); }
        internal bool StaysAsIs => Chosen.Row.Target == null;
        /// No measured target met the goal, as opposed to one that did and used no less power.
        internal bool OnlyBaselineQualifies => !Verdicts.Any(v => v.Row.Target != null && v.Reason is RunReason.Chosen or RunReason.HigherPower or RunReason.SamePower);
    }

    internal static class RunSelection
    {
        /// The lowest measured chip power among the rows that meet the goal. Equal power goes to limits off, then to the least
        /// restrictive target. Nothing between two rows is ever guessed.
        internal static RunChoice Choose(RunSet set, RunGoal goal)
        {
            var whole = set.Baseline;
            // value / full >= percent / 100, without dividing: exact, also when both sides are equal.
            static bool Enough(decimal value, decimal full, int percent) => RunFile.Exact(value) * 100 >= RunFile.Exact(full) * percent;
            bool Generation(RunRow r) => Enough(r.Generation, whole.Generation, goal.MinGeneration);
            bool Prompt(RunRow r) => goal.Prompt is not { } least || Enough(r.Prompt, whole.Prompt, least);
            var best = whole;                                               // rows run from no limit to the tightest
            foreach (var r in set.Rows) if (Generation(r) && Prompt(r) && RunFile.Exact(r.Chip) < RunFile.Exact(best.Chip)) best = r;

            RunCertainty Apart(RunRow r, RunRow other, Func<RunRow, decimal> value, Func<RunRow, decimal?> spread)
            {
                // One run has no spread, whatever the file says.
                if (r.Runs < 2 || other.Runs < 2 || spread(r) is not { } a || spread(other) is not { } b) return RunCertainty.Unknown;
                return BigInteger.Abs(RunFile.Exact(value(r)) - RunFile.Exact(value(other))) <= RunFile.Exact(Math.Max(a, b)) ? RunCertainty.WithinSpread : RunCertainty.Clear;
            }
            RunCertainty Certainty(RunRow r, Func<RunRow, decimal> value, Func<RunRow, decimal?> spread) => r.Target == null ? RunCertainty.None : Apart(r, whole, value, spread);
            RunReason Why(RunRow r) => (Generation(r), Prompt(r)) switch
            {
                (false, false) => RunReason.MissesBoth,
                (false, true) => RunReason.MissesGeneration,
                (true, false) => RunReason.MissesPrompt,
                _ => r == best ? RunReason.Chosen : RunFile.Exact(r.Chip) == RunFile.Exact(best.Chip) ? RunReason.SamePower : RunReason.HigherPower,
            };
            return new RunChoice(goal, set.Rows.Select(r => new RunVerdict
            {
                Row = r, Reason = Why(r), GenerationOk = Generation(r), PromptOk = Prompt(r),
                GenerationKept = (double)r.Generation / (double)whole.Generation, PromptKept = (double)r.Prompt / (double)whole.Prompt, PowerRatio = (double)r.Chip / (double)whole.Chip,
                Generation = Certainty(r, x => x.Generation, x => x.GenerationSpread), Prompt = Certainty(r, x => x.Prompt, x => x.PromptSpread), Power = Certainty(r, x => x.Chip, x => x.ChipSpread),
                Close = Why(r) == RunReason.HigherPower && Apart(r, best, x => x.Chip, x => x.ChipSpread) == RunCertainty.WithinSpread,
            }).ToArray());
        }
    }

    // ---- words

    internal static class RunWords
    {
        /// A Mac's target always says so: on a PC, 30% would be 30% of something else.
        internal static string Target(int? target, RunKind kind) => target is not { } t ? "Limits off" : (kind == RunKind.Mac ? "Mac GPU " : "GPU ") + t + "%";
        internal static string Kind(RunKind kind) => kind == RunKind.Mac ? "GPU targets of a Mac, in % of its calibrated GPU power. They are not a setting for a PC" : "GPU targets, in % of the graphics card’s default power limit";
        internal static string Number(decimal d, int digits) => d.ToString("F" + digits);
        internal static string Percent(double ratio) => (ratio * 100).ToString("F1") + "%";
        internal static string Runs(int runs) => runs == 1 ? "1 run" : "mean of " + runs + " runs";
        /// "Kept" is rounded only here. When rounding would hide a miss, more digits are shown.
        internal static string Kept(double ratio, int? minimum, bool enough)
        {
            if (minimum is not { } least) return Percent(ratio);
            for (int digits = 1; digits <= 4; digits++)
            {
                double shown = Math.Round(ratio * 100, digits, MidpointRounding.AwayFromZero);
                if (shown >= least == enough) return shown.ToString("F" + digits) + "%";
            }
            return "just under " + least + "%";
        }
        internal static string Generation(RunVerdict v, RunGoal g) => Kept(v.GenerationKept, g.MinGeneration, v.GenerationOk);
        internal static string Prompt(RunVerdict v, RunGoal g) => Kept(v.PromptKept, g.Prompt, v.PromptOk);

        /// Behind every share of limits off: a difference inside the spread of the runs is no finding.
        internal static string Unsure(RunCertainty sure) => sure == RunCertainty.WithinSpread ? ", uncertain" : "";

        internal static string Reason(RunVerdict v, RunChoice c) => v.Reason switch
        {
            RunReason.Chosen => c.OnlyBaselineQualifies ? "The only one that meets your goal" : "Lowest chip power that meets your goal",
            RunReason.HigherPower => "Meets your goal, more chip power" + (v.Close ? ", uncertain" : ""),
            RunReason.SamePower => "Meets your goal, same chip power, tighter limit",
            RunReason.MissesGeneration => "Generation too slow",
            RunReason.MissesPrompt => "Long prompts too slow",
            _ => "Both too slow",
        };

        internal static string Headline(RunSet s, RunChoice c) => c.StaysAsIs ? "Keep current defaults for this goal." : Target(c.Chosen.Row.Target, s.Kind) + " used the least chip power that met your goal.";

        /// One row of the table as a sentence, for a screen reader.
        internal static string Sentence(RunSet s, RunChoice c, RunVerdict v)
        {
            string Of(string share, RunCertainty sure) => v.Row.Target == null ? "" : ", " + share + " of limits off" + Unsure(sure);
            return $"{Target(v.Row.Target, s.Kind)}, {Runs(v.Row.Runs)}. {Reason(v, c)}. Generation {Number(v.Row.Generation, 1)} tokens per second{Of(Generation(v, c.Goal), v.Generation)}. "
                + $"Long prompt {Number(v.Row.Prompt, 0)} tokens per second{Of(Prompt(v, c.Goal), v.Prompt)}. Chip power {Number(v.Row.Chip, 1)} watts{Of(Percent(v.PowerRatio), v.Power)}.";
        }

        /// The choice stays the measured one. Another target that is as good within the runs' own variation is named right below it.
        static string CloseCall(RunSet s, RunChoice c)
        {
            var near = c.Verdicts.Where(v => v.Close && v.Row.Target != null).Select(v => Target(v.Row.Target, s.Kind)).ToList(); if (near.Count == 0) return "";
            return " " + (near.Count > 3 ? near.Count + " other targets" : string.Join(" and ", near)) + " also met your goal, with a difference in chip power no larger than the runs differ among themselves. Which uses less is uncertain.";
        }

        /// What it cost, always for both speeds.
        internal static string Detail(RunSet s, RunChoice c)
        {
            if (c.StaysAsIs) return c.Verdicts.Length == 1 ? "" : c.OnlyBaselineQualifies ? "No measured GPU target kept the speed you asked for." : "The GPU targets that kept the speed used no less chip power than limits off." + CloseCall(s, c);
            var v = c.Chosen;
            return $"{Number(v.Row.Chip, 1)} W during generation, against {Number(s.Baseline.Chip, 1)} W with limits off. Generation kept {Generation(v, c.Goal)} of its speed, long prompts {Prompt(v, c.Goal)}." + CloseCall(s, c);
        }

        /// What can be done with the result. This page itself does none of it.
        internal static string ReadOnly(RunSet s, RunChoice c) => "Read only, nothing was changed." + (s.Kind == RunKind.Mac ? " These are figures of a Mac, so there is nothing to apply on this PC."
            : c.StaysAsIs ? "" : " To try this target, set the power limit of the graphics card yourself, on the Performance page if your card allows it. That page takes watts: " + c.Chosen.Row.Target + "% of the card’s default limit, not the watts measured here.");

        /// How far the figures can be trusted. Never empty.
        internal static List<string> Trust(RunSet s, RunChoice c)
        {
            var said = new List<string>(); var targets = c.Verdicts.Where(v => v.Row.Target != null).ToList();
            if (targets.Count == 0) said.Add("Only limits off was measured, so there is nothing to choose between.");
            else if (targets.Any(v => v.Power == RunCertainty.Unknown || v.Generation == RunCertainty.Unknown || v.Prompt == RunCertainty.Unknown)) said.Add("Run-to-run variation unknown.");
            if (c.Chosen.Power == RunCertainty.WithinSpread) said.Add("The difference in chip power to limits off is no larger than the runs differ among themselves, so it is uncertain.");
            if (s.FewestRuns < 5) said.Add((s.FewestRuns == 1 ? "One run" : "Means of " + s.FewestRuns + " runs") + " for a setting: good for exploring, not enough to rely on.");
            said.Add("Chip power during generation says nothing about battery time, the whole computer, or how long a job takes from start to end.");
            return said;
        }

        /// For pasting elsewhere. No label, model, file name, path or context: only the goal and the figures.
        internal static string Copy(RunSet s, RunChoice c)
        {
            var lines = new List<string>
            {
                "PerfLimiter, Compare runs (" + (s.Source == RunSource.Example ? "published example, measured on an M4 Max Mac" : s.Kind == RunKind.Mac ? "own measurements on a Mac" : "own measurements on a PC") + ")",
                $"Goal: keep at least {c.Goal.MinGeneration}% of generation speed" + (c.Goal.Prompt is { } least ? $" and {least}% of long-prompt speed" : ""),
                (Headline(s, c) + " " + Detail(s, c)).TrimEnd(), "",
                string.Join("\t", "Target", "Generation tok/s", "Long prompt tok/s", "Chip W while generating", "Runs", "Result"),
            };
            foreach (var v in c.Verdicts)
                lines.Add(string.Join("\t", Target(v.Row.Target, s.Kind), $"{Number(v.Row.Generation, 1)} ({Generation(v, c.Goal)}{Unsure(v.Generation)})", $"{Number(v.Row.Prompt, 0)} ({Prompt(v, c.Goal)}{Unsure(v.Prompt)})", $"{Number(v.Row.Chip, 1)} ({Percent(v.PowerRatio)}{Unsure(v.Power)})", v.Row.Runs.ToString(CultureInfo.InvariantCulture), Reason(v, c)));
            lines.Add(""); lines.Add(Kind(s.Kind) + "."); lines.AddRange(Trust(s, c)); return string.Join("\n", lines) + "\n";
        }
    }
}
