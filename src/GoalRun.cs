// A goal that is on: it is set through the same power plan record, recovery process and keep-awake switch as a profile,
// remembers what was on before, and gives back only what it changed.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;

namespace PerfLimiter
{
    internal sealed class GoalRun
    {
        internal Plan Plan; internal string Name; internal DateTime? Ends;                            // in UTC. null: until it is stopped
        internal Profile Under; internal bool UnderCustom, UnderAwake; internal DateTime? UnderAwakeEnds;      // what was on when the first goal started
        internal bool SetsAwake, AwakeBack;
        internal string Pending; internal DateTime Again;                                             // over, but not all of it is back: why, and when it is tried again
        /// For the lists of what is changed.
        internal string Line => Pending != null ? $"Goal: {Name}, over but not all put back yet" : $"Goal: {Goals.Named(Name, Ends?.ToLocalTime(), DateTime.Now)}";
    }

    internal sealed partial class Engine
    {
        /// The goal that is on. Null: none. It is not saved: after a restart the profile from before may come back, a goal never does.
        internal GoalRun Running { get; private set; }
        readonly Discharge discharge = new();
        internal List<Goal> MyGoals => Goals.All(Settings["goals"]);
        /// Both say whether the settings file has it, too. False: it counts only until PerfLimiter quits.
        internal bool SaveGoal(Goal g) => PutGoals(Goals.Keep(Settings["goals"], g));
        internal bool DropGoal(string id) => PutGoals(Goals.Drop(Settings["goals"], id));
        internal bool PutGoals(string line) { Settings["goals"] = line; return Settings.Written; }
        const string Refused = "Windows refused to take some power settings back.";

        /// Everything a preview needs, read now. It waits for a reading that is under way, so not for the window's own thread.
        internal Situation See()
        {
            // The plan and its record are read first: when another program holds that file, only this waits, not the engine.
            var scheme = PowerPlan.Active(); var later = PowerPlan.Later(scheme); bool waits = PowerPlan.Waits;
            lock (gate)
            {
                var run = Running; var under = run?.Under ?? Profile; bool own = run?.UnderCustom ?? Custom, keeps = Settings.Is("profile.keep"); var now = DateTime.Now;
                var s = new Situation
                {
                    Now = now, Mains = Battery.Mains, Battery = Now.Battery, Use = discharge.Mean(), Read = (setting, ac) => PowerPlan.Read(scheme, setting, ac), Later = later,
                    Under = own ? "your own processor limit" : under == Profile.All[0] ? null : "the profile " + under.Name, UnderWants = under.Wants(), Running = run?.Name, RunningEnds = run?.Ends?.ToLocalTime(), RunningAwake = run is { SetsAwake: true, AwakeBack: false },
                    RunningOver = run?.Pending != null, RunningReserve = run?.Plan.Goal is { Deadline: true } last ? last.Reserve : (int?)null,
                    Awake = Awake.On, AwakeEnds = Awake.Ends?.ToLocalTime(), UnderAwake = run?.UnderAwake == true, UnderAwakeEnds = run?.UnderAwakeEnds?.ToLocalTime(),
                    Apps = Rules.Where(r => r.Percent > 0 && r.Covered > 0).Select(r => new AppLimit { Name = r.Name, Percent = r.Percent, Kept = r.Kept > 0 }).ToList(), SavedRules = Rules.Count(r => r.Kept > 0), Alerts = Rules.Count(r => r.AlertMb > 0),
                    Fan = cooling?.Now != null, StartsWith = keeps && Profile.Find(Settings["profile"]) is { } next && next != Profile.All[0] ? next.Name : null,
                };
                var cards = GpuLimit.Cards; string Called(string uuid) => cards.Length < 2 ? null : Gpus.All.FirstOrDefault(g => g.Nv?.Uuid == uuid)?.Name ?? "Graphics card";
                for (int i = 0; i < cards.Length; i++) { var at = s; if (i > 0) s.MoreGpus.Add(at = new Situation()); at.GpuMilliwatts = cards[i].Milliwatts; at.GpuInstead = cards[i].Instead; at.GpuName = Called(cards[i].Uuid); }
                if (run?.Pending is { } why) s.Pending.Add($"The goal “{run.Name}” is over, but not everything it changed is back. {why}");
                else if (RestoreOwed) s.Pending.Add(waits ? "Some Windows power settings wait until PerfLimiter has released them for another Windows account on this PC." : "Some Windows power settings are not put back yet.");
                if (RestorePending) s.Pending.Add("It is not confirmed that a fan has its setting from before again.");
                return s;
            }
        }

        /// Starts exactly what the preview showed. If anything it depends on has changed since, nothing is done. Null when done, otherwise the reason.
        internal string StartGoal(Plan seen)
        {
            using (First())
            {
                if (closed) return "PerfLimiter is closing.";
                try
                {
                    var plan = Plan.Make(seen.Goal, See()); if (plan.Blocked != null) return plan.Blocked;
                    if (plan.Key != seen.Key) return "Something changed since this preview, so nothing was started. Look at the new preview, then start again.";
                    var g = plan.Goal; var before = Running; var wants = plan.Wants.ToList();
                    if (wants.Count > 0) { Guard.Protect(); PowerPlan.Set(wants); }
                    else if (!PowerPlan.Restore()) { if (before != null) Hold(before, Refused); return Refused; }

                    var run = new GoalRun
                    {
                        Plan = plan, Name = g.Name, Ends = plan.Ends?.ToUniversalTime(), SetsAwake = g.Awake != null, Under = before?.Under ?? Profile, UnderCustom = before?.UnderCustom ?? Custom,
                        // A goal that takes over from another one goes back to what was there before both.
                        UnderAwake = before is { SetsAwake: true } ? before.UnderAwake : Awake.On, UnderAwakeEnds = before is { SetsAwake: true } ? before.UnderAwakeEnds : Awake.Ends,
                    };
                    if (g.Awake == true) Awake.Keep(run.Ends); else if (g.Awake == false) Awake.Set(false); else if (before is { SetsAwake: true, AwakeBack: false }) AwakeAsBefore(before);
                    Profile = new Profile { Id = "goal", Name = g.Name, Glyph = Goals.Glyph(g.Kind), Summary = g.Brief(), Detail = $"The goal “{g.Name}” is on. Choosing a profile or a limit of your own here ends it.", Awake = g.Awake ?? run.Under.Awake, Exact = wants };
                    Custom = false; Running = run; if (!NeedsGuard) Guard.End(); return null;
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or TimeoutException or IOException or UnauthorizedAccessException) { SetAgain(); if (!NeedsGuard) Guard.End(); return e.Message; }
            }
        }
        // When Windows refuses one value, all of them are taken back, also those of the profile or goal that was on. Those are set once more.
        // If that fails too, the look at the power plan every few seconds finds it and says so.
        void SetAgain()
        {
            var had = Profile.Wants();
            try { if (had.Count > 0 && !PowerPlan.Changed) { Guard.Protect(); PowerPlan.Set(had); } }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException or TimeoutException or IOException or UnauthorizedAccessException) { }
        }
        static void AwakeAsBefore(GoalRun run) { if (run.UnderAwake && !(run.UnderAwakeEnds <= DateTime.UtcNow)) Awake.Keep(run.UnderAwakeEnds); else Awake.Set(false); }
        // A time for keeping awake that is chosen during a goal counts for the profile that waits under it, too.
        void AwakeChosen() { if (Running is { SetsAwake: true, UnderAwake: true } run) run.UnderAwakeEnds = AwakeMinutes == 0 ? (DateTime?)null : DateTime.UtcNow.AddMinutes(AwakeMinutes); }
        static void Hold(GoalRun run, string why) { run.Pending = why; run.Again = DateTime.UtcNow.AddSeconds(30); }

        /// Gives back what the goal changed, and nothing else: a profile from before is on again, app limits and the GPU limit stay. Null when done, otherwise the reason; then the goal stays listed as pending.
        internal string StopGoal()
        {
            using (First())
            {
                if (Running is not { } run) return null;
                if (run.SetsAwake && !run.AwakeBack) { run.AwakeBack = true; AwakeAsBefore(run); }       // first: it needs nothing from the power plan
                // Without a recovery process the profile from before can't be on, but giving values back needs none.
                var wants = run.Under.Wants(); string bad = null, alone = null; if (wants.Count > 0) try { Guard.Protect(); } catch (Exception e) when (e is Win32Exception or InvalidOperationException) { alone = e.Message; }
                try { if (wants.Count > 0 && alone == null) PowerPlan.Set(wants); else if (!PowerPlan.Restore()) bad = Refused; }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or TimeoutException or IOException or UnauthorizedAccessException) { bad = e.Message; }
                if (bad != null) { Hold(run, bad); return bad + " PerfLimiter tries again every half minute."; }
                if (alone != null)
                {
                    Awake.Set(false); Profile = Profile.All[0]; Custom = false; Running = null; if (!NeedsGuard) Guard.End();
                    Tell(run.Name, "Everything is back to the values of Windows. " + (run.UnderCustom ? "Your own processor limit" : $"The profile {run.Under.Name}") + " could not be switched on again, because the recovery process did not start.", true); return null;
                }
                Profile = run.Under; Custom = run.UnderCustom; Running = null; if (!NeedsGuard) Guard.End(); return null;
            }
        }
        /// After every reading: ends a goal whose time is over, and tries again what could not be put back.
        internal void GoalTick(DateTime now)
        {
            lock (gate)
            {
                if (closed) return; if (Running is not { } run) { PowerTick(now); return; }
                bool first = run.Pending == null; if (first ? !(run.Ends <= now) : now < run.Again) return;
                string bad = StopGoal();
                if (bad == null) Tell(run.Name, (first ? "The time of this goal is over. " : "") + "What it changed is back" + (Custom ? ", and your own processor limit is on again." : Profile == Profile.All[0] ? "." : $", and the profile {Profile.Name} is on again."), false);
                else if (first) Tell(run.Name, "The time of this goal is over, but not everything is back. " + bad, true);
            }
        }
        DateTime powerAgain;      // no try to put values back before this, in UTC
        /// Power settings that Windows did not take back, after a release or from an earlier run: tried again every half minute, whether or not a goal was on.
        void PowerTick(DateTime now)
        {
            if (now < powerAgain || !RestoreOwed) return;
            powerAgain = now.AddSeconds(30); if (PowerBack() == null) Tell("Power plan", "The Windows power settings that were still changed are back now.", false);
        }
        /// Tries again what is still to be put back. Null when nothing is left, otherwise the reason.
        internal string RestoreAgain()
        {
            using (First())
            {
                string power = Running?.Pending != null ? StopGoal() : RestoreOwed ? PowerBack() : null, fan = RestorePending ? RestoreCooling() : null;
                return power == null ? fan : fan == null ? power : power + " " + fan;
            }
        }
        string PowerBack()
        {
            try { if (!PowerPlan.Restore()) return PowerPlan.Waits ? "PerfLimiter has changed the power plan for another Windows account on this PC. Release it there first." : Refused; if (!NeedsGuard) Guard.End(); return null; }
            catch (Exception e) when (e is Win32Exception or TimeoutException or IOException or UnauthorizedAccessException) { return e.Message; }
        }
    }
}
