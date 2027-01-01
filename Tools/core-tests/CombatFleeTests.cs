// CSE / CSN: 전투 스크립트 2a-2 (design 5.3, 5.6, 3.1 '달아날 수 없음', 6, 8.1, 9.6-7·8·9).
//   CSE  the events: Taken at the takeover only, ONE Released per end reason, none at a restart; a handler's exception is
//        swallowed (Core/AICombatEvents.cs, AICombatFlee.EndEvent / SweepDue)
//   CSN  running away: the speed boundary 0.8×, no Heading (the last row only: Escaped, never Deferred), a new navigator when
//        1.5 tiles off the way after a dodge, 'cannot flee' (held 15 s), re-entry within 30 s, the rules with 'cannot flee'
using System;
using System.Collections.Generic;

public static class CombatFleeTests
{
    static string Src(string name) => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static string Code(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"//[^\n]*", "");
    static int Count(string s, string what) { int n = 0, at = 0; while ((at = s.IndexOf(what, at, StringComparison.Ordinal)) >= 0) { n++; at += what.Length; } return n; }

    // one hook frame (the 1a hook harness, reduced): the observation answers what the test says
    static CombatHookOut Frame(CombatScriptState st, CombatScriptParams P, float now, bool mine, CombatObserved ob, bool fightOn = true, int fightN = 1)
        => AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = fightOn, FightN = fightN, SkillMine = mine, Now = now, Candidate = true, Event = true, LightThreat = true },
            st, P, taking => ob, () => true, () => false);
    static CombatObserved Ok(int fightN = 1) => new CombatObserved { FightOn = true, FightN = fightN, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, SafetyWhy = "", PassWhy = "" };

    public static void RunEvents()
    {
        // Only explicitly forwarded execution observations enter the upper event queue.
        string loopSrc = Code(Src("AIBrain.Loop.cs"));
        string brainSrc = Code(Src("AIBrain.cs"));
        string eventsSrc = Code(Src("AIPlanner.Events.cs"));
        Program.Check(loopSrc.Contains("public static void ObserveExecution(")
            && loopSrc.Contains("bool notifyUpper = false,")
            && loopSrc.Contains("if (notifyUpper) AIPlanner.AddExecutionObservation(reason, S.ExecutionGoalRevision, S.ExecutionRun, isGoalCondition: false, obsSeq: seq);")
            && !eventsSrc.Contains("CancelPendingSkillObservations")
            && brainSrc.Contains("S._needSkillName = \"\";")
            && loopSrc.Contains("internal static void AppendNeedReason(string reason, bool useGuardJoin = false)")
            && loopSrc.Contains("NoteBreach(AIEdge.NewBreach(server, player, now));")
            && loopSrc.Contains("AppendNeedReason(reason, useGuardJoin: true);")
            && loopSrc.Contains("S._needBreach = true;") && loopSrc.Contains("WakeNoneIssue();")
            && loopSrc.Contains("AppendNeedReason(why); _needCall = true;"),
            "combat observations: skill observations stay below the upper whitelist boundary; _needSkillName resets on overwrite and survives AppendNeedReason");
        var P = new CombatScriptParams();
        // ---- raising: every handler runs, a throwing one is swallowed and named
        AICombatEvents.ClearForTests();
        var got = new List<string>();
        Program.Check(AICombatEvents.RaiseReleased(new CombatReleased { Member = "a" }, out string e0) == 0 && e0 == "", "events: no handler — nothing, no error");
        AICombatEvents.Released += r => throw new InvalidOperationException("boom");
        AICombatEvents.Released += r => got.Add(r.Member + ":" + r.Why);
        int bad = AICombatEvents.RaiseReleased(new CombatReleased { Member = "m1", Why = CombatReleaseWhy.Escaped }, out string err);
        Program.Check(bad == 1 && err.Contains("InvalidOperationException") && err.Contains("boom") && got.Count == 1 && got[0] == "m1:Escaped",
            "events: a handler's exception is swallowed (named for the one log line) and the other handlers still run: " + err);
        AICombatEvents.ClearForTests();
        var taken = new List<CombatTaken>(); var rel = new List<CombatReleased>();
        AICombatEvents.Taken += t => taken.Add(t);
        AICombatEvents.Released += r => rel.Add(r);
        Program.Check(AICombatEvents.RaiseTaken(new CombatTaken { Member = "m", CutKey = "dig:1,2", At = 3f, X = 1f, Y = 2f }, out _) == 0 && taken.Count == 1 && taken[0].CutKey == "dig:1,2",
            "events: Taken carries the member, the time, the cut skill's key and the place");

        // ---- the episode: one Taken, one Released; At / X / Y = the last frame held (design 9.6-8: the gather script's FightAt / X / Y)
        var ep = new CombatEpisode();
        Program.Check(ep.Take(4, 77, 10f, 0f, 0f) && !ep.Take(4, 77, 10.5f, 0f, 0f) && ep.Open, "episode: the takeover opens it once (a second takeover of the same stretch sends no second Taken)");
        ep.Note(11f, 3f, 4f); ep.Fled = true;
        Program.Check(ep.Release("m", CombatReleaseWhy.Escaped, out var ev) && !ep.Release("m", CombatReleaseWhy.Dropped, out _) && ep.Sent == 1,
            "episode: released once — a second end of the same stretch sends nothing");
        Program.Check(ev.At == 11f && ev.X == 3f && ev.Y == 4f && Math.Abs(ev.Moved - 5f) < 1e-4f && ev.Fled && !ev.HasDeferred && ev.Member == "m",
            "Released: At / X / Y = the last frame held and where (the gather script's FightAt / X / Y), Moved = tiles from the takeover, Fled, no deferred place");
        ep.Note(20f, 9f, 9f);
        Program.Check(ep.LastAt == 11f, "episode: a closed stretch takes no more notes");

        // ---- which end sends what (the skill's Cleanup). Never Deferred (no Heading in this tree)
        CombatReleaseWhy w;
        Program.Check(!AICombatFlee.EndEvent(CombatEndCause.HookRestart, false, false, false, false, out _), "end: the hook's own restart — none");
        Program.Check(!AICombatFlee.EndEvent(CombatEndCause.OutsideStop, false, false, false, false, out _) && !AICombatFlee.EndEvent(CombatEndCause.Exception, false, false, false, false, out _),
            "end: an outside stop the hook restarts, a first exception — none (the fight goes on)");
        Program.Check(AICombatFlee.EndEvent(CombatEndCause.OutsideStop, true, false, false, false, out w) && w == CombatReleaseWhy.Dropped, "end: the host's stop (released at once) — Dropped");
        Program.Check(AICombatFlee.EndEvent(CombatEndCause.Exception, true, false, false, false, out w) && w == CombatReleaseWhy.Dropped, "end: the second exception — Dropped");
        Program.Check(AICombatFlee.EndEvent(CombatEndCause.Down, false, false, false, false, out w) && w == CombatReleaseWhy.Down, "end: down — Down");
        Program.Check(AICombatFlee.EndEvent(CombatEndCause.Released, true, true, true, false, out w) && w == CombatReleaseWhy.Escaped && AICombatFlee.EndEvent(CombatEndCause.Released, true, false, false, false, out w) && w == CombatReleaseWhy.Dropped,
            "end: released — Escaped when the flight ended by itself, else Dropped (a rule, the safety valve, the stuck door)");
        Program.Check(AICombatFlee.EndEvent(CombatEndCause.SwitchOff, false, false, false, false, out w) && w == CombatReleaseWhy.Dropped, "end: the switch off — Dropped");
        Program.Check(AICombatFlee.EndEvent(CombatEndCause.ModeEnded, false, false, true, false, out w) && w == CombatReleaseWhy.Escaped && AICombatFlee.EndEvent(CombatEndCause.ModeEnded, false, false, false, true, out w) && w == CombatReleaseWhy.AllKilled
            && AICombatFlee.EndEvent(CombatEndCause.ModeEnded, false, false, false, false, out w) && w == CombatReleaseWhy.ModeEnded,
            "end: the combat mode ended — Escaped while running away, AllKilled when every foe was seen dead, else ModeEnded");
        bool deferred = false;
        foreach (CombatEndCause c in Enum.GetValues(typeof(CombatEndCause)))
            for (int k = 0; k < 16; k++)
                if (AICombatFlee.EndEvent(c, (k & 1) != 0, (k & 2) != 0, (k & 4) != 0, (k & 8) != 0, out w) && w == CombatReleaseWhy.Deferred) deferred = true;
        Program.Check(!deferred, "end: no end sends Deferred (the deferred place needs the move side's Heading)");

        // ---- the hook's sweep (design 9.6-7): ends no Cleanup of ours reports
        Program.Check(!AICombatFlee.SweepDue(true, true, false, false, true, false, false, false, out _), "sweep: while our skill runs its own end reports (nothing here)");
        Program.Check(AICombatFlee.SweepDue(true, false, true, true, true, false, false, false, out w) && w == CombatReleaseWhy.Dropped, "sweep: released by the hook with no skill running (the restart limit) — Dropped");
        Program.Check(AICombatFlee.SweepDue(true, false, false, true, false, false, false, false, out w) && w == CombatReleaseWhy.ModeEnded && AICombatFlee.SweepDue(true, false, true, false, false, false, false, true, out w) && w == CombatReleaseWhy.AllKilled,
            "sweep: the skill cleared without its Cleanup (AIBody.Reset) and the fight over or a new one begun — the mode's end");
        Program.Check(!AICombatFlee.SweepDue(true, false, true, true, false, false, false, false, out _) && !AICombatFlee.SweepDue(false, false, false, false, true, false, false, false, out _),
            "sweep: the fight on, not released, no skill (the hook restarts it) — none; nothing open — none");

        // ---- a whole stretch through the hook: outside stops do not release or count as exceptions; host stop hands back cleanly
        {
            taken.Clear(); rel.Clear();
            var st = new CombatScriptState(1); var e = new CombatEpisode();
            void Send(CombatReleaseWhy why) { if (e.Release("m", why, out var r)) AICombatEvents.RaiseReleased(r, out _); }
            void Sweep(bool running, float now) { if (AICombatFlee.SweepDue(e.Open, running, true, e.FightN == 1, st.Released, e.Escaped, e.Fleeing, false, out var why)) Send(why); }
            var o = Frame(st, P, 0f, false, Ok());
            if (o.Start && o.StartWhy == "takeover" && e.Take(st.FightN, 5, 0f, 0f, 0f)) AICombatEvents.RaiseTaken(new CombatTaken { Member = "m" }, out _);
            Sweep(true, 0f);
            int restarts = 0;
            for (int k = 1; k <= 4; k++)
            {
                var fx = st.ApplyEnd(CombatEndCause.OutsideStop, P, k, "");   // goal change
                if (AICombatFlee.EndEvent(CombatEndCause.OutsideStop, st.Released, e.Escaped, e.Fleeing, false, out var ww)) Send(ww);
                o = Frame(st, P, k + 0.5f, false, Ok());
                if (o.Start && o.StartWhy == "restart") restarts++;
                Sweep(o.Start, k + 0.5f);
            }
            Program.Check(taken.Count == 1 && restarts == 4 && !st.Released && st.Exceptions == 0 && rel.Count == 0,
                $"CSE stretch: outside stops restart without releasing or incrementing Exceptions (taken {taken.Count}, restarts {restarts}, released {rel.Count}, ex {st.Exceptions})");
            Frame(st, P, 9f, false, Ok()); Sweep(true, 9f);
            Program.Check(rel.Count == 0 && !st.Released, "CSE stretch: frames after it send no release");
        }
        // the host's stop: ApplyEnd hands back and clears InCharge without releasing to a decider
        {
            rel.Clear();
            var st = new CombatScriptState(2);
            Frame(st, P, 0f, false, Ok());
            var fx = st.ApplyEnd(CombatEndCause.OutsideStop, P, 1f, "AI 정지: /ai stop");
            Program.Check(fx.HandBack && !st.InCharge && !st.Released && !st.EmergencyStopped, "CSE host stop: ApplyEnd hands back and clears InCharge without decider release");
        }
        // 검수 S1: the old fight's skill still ran at the new fight's takeover (its end = the hook's own restart, no event):
        // the old stretch is released first, the new fight gets its own Taken, and its own end its own Released
        {
            taken.Clear(); rel.Clear();
            var st = new CombatScriptState(3); var e = new CombatEpisode();
            void Taken(int fightN, float now)
            {
                if (e.StaleFor(fightN) && e.Release("m", AICombatFlee.StaleWhy(e.Escaped, e.Fleeing, false), out var r0)) AICombatEvents.RaiseReleased(r0, out _);
                if (e.Take(fightN, 5, now, 0f, 0f)) AICombatEvents.RaiseTaken(new CombatTaken { Member = "m", At = now }, out _);
            }
            Frame(st, P, 0f, false, Ok(1)); Taken(st.FightN, 0f);
            // fight 2 begins while the fight-1 skill still runs: the hook takes it (the old skill ends as HookRestart: no event)
            var o = Frame(st, P, 2f, true, Ok(2), true, 2);
            Program.Check(!AICombatFlee.EndEvent(CombatEndCause.HookRestart, false, false, false, false, out _), "S1: the old skill's end is the hook's own restart — no event from it");
            if (o.Start && o.StartWhy == "takeover") Taken(st.FightN, 2f);
            Program.Check(taken.Count == 2 && rel.Count == 1 && rel[0].Why == CombatReleaseWhy.ModeEnded && e.Open && e.FightN == 2,
                $"CSE S1: the open stretch of fight 1 is released (ModeEnded) before fight 2's Taken — taken {taken.Count}, released {rel.Count}, open for fight {e.FightN}");
            st.ApplyEnd(CombatEndCause.ModeEnded, P, 5f);
            if (AICombatFlee.EndEvent(CombatEndCause.ModeEnded, st.Released, false, false, false, out var w2) && e.Release("m", w2, out var r3)) AICombatEvents.RaiseReleased(r3, out _);
            Program.Check(rel.Count == 2 && taken.Count == 2, "CSE S1: fight 2's own end sends its own Released (two Taken, two Released)");
            var e2 = new CombatEpisode(); e2.Take(4, 1, 0f, 0f, 0f);
            Program.Check(!e2.StaleFor(4) && e2.StaleFor(5) && !new CombatEpisode().StaleFor(5) && AICombatFlee.StaleWhy(false, true, false) == CombatReleaseWhy.Escaped && AICombatFlee.StaleWhy(false, false, true) == CombatReleaseWhy.AllKilled,
                "S1: stale = open for another fight only; its end: Escaped while running away, AllKilled when all were seen dead, else ModeEnded");
        }
        AICombatEvents.ClearForTests();
        Program.Check(Code(Src("AIBrain.CombatScript.cs")).IndexOf("if (run.Ep.StaleFor(st.FightN)) CombatScriptReleased(run, AICombatFlee.StaleWhy(", StringComparison.Ordinal) is int sa && sa > 0 && sa < Code(Src("AIBrain.CombatScript.cs")).IndexOf("if (!run.Ep.Take(st.FightN, st.HeldId, now, x, y", StringComparison.Ordinal),
            "wiring S1: CombatScriptTaken releases a stale stretch before it takes the new one");

        // ---- the wiring: ONE place raises each event; Taken only at the takeover; the sweep, the skill's end and a replaced brain
        // state go through that place
        string hook = Src("AIBrain.CombatScript.cs"), hookCode = Code(hook);
        int all = 0;
        foreach (var f in System.IO.Directory.GetFiles(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", System.IO.SearchOption.AllDirectories))
        {
            if (f.EndsWith("AICombatEvents.cs", StringComparison.Ordinal)) continue;
            all += Count(Code(System.IO.File.ReadAllText(f)), "AICombatEvents.Raise");
        }
        Program.Check(all == 2 && Count(hookCode, "AICombatEvents.RaiseTaken(") == 1 && Count(hookCode, "AICombatEvents.RaiseReleased(") == 1, "wiring: one place raises Taken and one Released (AIBrain.CombatScript.cs)");
        Program.Check(hookCode.Contains("if (why == \"takeover\") CombatScriptTaken(") && hookCode.Contains("if (r.Ep.Open) CombatScriptReleased(r, CombatReleaseWhy.Dropped, \"brain state replaced\");")
            && hookCode.Contains("AICombatFlee.SweepDue(true, runningNow, AICombatChoices.On,") && hookCode.Contains("if (AICombatFlee.EndEvent(cause, st.Released, run.Ep.Escaped, run.Ep.Fleeing, CombatScriptAllKilled(run, st), out var rwhy)) CombatScriptReleased(run, rwhy,"),
            "wiring: Taken at the takeover only; the Released of a skill's end, of the hook's sweep and of a replaced brain state all go through CombatScriptReleased");
        Program.Check(System.Text.RegularExpressions.Regex.IsMatch(hookCode, @"CombatTrack\(now, _inCombat, ""적이 범위 밖""\);\s*run\.Ep\.Note\(now, sense\.Me\.x, sense\.Me\.z\);\s*return true;"),
            "wiring: Released's At / X / Y are noted on every frame the script holds the fight — the held frame's last line before return true (the gather script's FightAt / X / Y; design 9.6-8)");
        Program.Check(!hookCode.Contains("CombatScriptAway"), "wiring: no per-frame Away call any more — the gather and craft scripts register on Taken / Released themselves (gatherreg · combatreg; design 5.3)");
    }

    public static void RunFlee()
    {
        var P = new CombatScriptParams();
        // ---- the speed boundary (design 5.6: slower = chase ≤ 0.8 × my walk, not ranged)
        float walk = 5.7f, edge = 0.8f * walk;
        Program.Check(AICombatFlee.Slower(edge, walk, false, P) && !AICombatFlee.Slower(edge + 0.01f, walk, false, P), $"speed: chase {edge:F2} (0.8 × 5.7) is slower, {edge + 0.01f:F2} is not");
        Program.Check(!AICombatFlee.Slower(5f, walk, false, P) && AICombatFlee.Slower(1.5f, walk, false, P) && AICombatFlee.Slower(3f, walk, false, P), "speed: the Caveling (5 = 0.88×) is fast; the slime (1.5), the larva / shaman (3) are slow (design 5.6's examples)");
        Program.Check(!AICombatFlee.Slower(1f, walk, true, P) && !AICombatFlee.Slower(-1f, walk, false, P), "speed: a ranged one is never 'slower'; an unknown chase speed is not either (back off — the safe side)");
        Program.Check(P.FleeSlowerShare == 0.8f && P.FleeOffPathTiles == 1.5f && P.CannotFleeHoldSeconds == 15f && P.FleeReentrySeconds == 30f && P.FleeNoGainSeconds == 5f && P.FleeNoGainTiles == 1f && P.FleeFastNearTiles == 3f,
            "numbers: 0.8×, 1.5 tiles, 15 s, 30 s, 5 s / 1 tile, 3 tiles (design 5.6, 3.1, 6) — one place (CombatScriptParams)");

        // ---- where to: no Heading → the last row (Escaped, never Deferred); the other rows wait for the Heading
        foreach (var chase in new[] { -1f, 1.5f, 5f, 9f })
            foreach (var ranged in new[] { false, true })
            {
                var r = AICombatFlee.Route(new CombatFleeRouteIn { HasHeading = false, WayPassesFoe = true, FoeChase = chase, FoeRanged = ranged, MyWalk = walk }, P);
                if (!(r.Row == CombatFleeRow.BackNoHeading && r.EndWhy == CombatReleaseWhy.Escaped && !r.ToVia)) { Program.Check(false, $"route: no heading must be the last row (chase {chase}, ranged {ranged}) — got {r.Row}/{r.EndWhy}"); }
            }
        Program.Check(true, "route: without a Heading every enemy (slow, fast, ranged, unknown) gets the last row — retreat point / open tile away, Released(Escaped), never Deferred");
        var kv = AICombatFlee.Route(new CombatFleeRouteIn { HasHeading = true, WayPassesFoe = false, FoeChase = 9f, MyWalk = walk }, P);
        var pb = AICombatFlee.Route(new CombatFleeRouteIn { HasHeading = true, WayPassesFoe = true, FoeChase = 1.5f, MyWalk = walk }, P);
        var bd = AICombatFlee.Route(new CombatFleeRouteIn { HasHeading = true, WayPassesFoe = true, FoeChase = 5f, MyWalk = walk }, P);
        var br = AICombatFlee.Route(new CombatFleeRouteIn { HasHeading = true, WayPassesFoe = true, FoeChase = 1f, FoeRanged = true, MyWalk = walk }, P);
        Program.Check(kv.Row == CombatFleeRow.KeepVia && kv.ToVia && kv.EndWhy == CombatReleaseWhy.Escaped && pb.Row == CombatFleeRow.PassBy && pb.ToVia && pb.EndWhy == CombatReleaseWhy.Escaped
            && bd.Row == CombatFleeRow.BackDefer && !bd.ToVia && bd.EndWhy == CombatReleaseWhy.Deferred && br.Row == CombatFleeRow.BackDefer,
            "route (for when the Heading arrives): the way not past it → on to Via; past a slow one → by it to Via; past a fast or ranged one → back off, Deferred");

        // ---- off the way after a dodge: > 1.5 tiles → a new navigator; a dodge in an own-door step → always
        var way = new List<(int x, int y)> { (0, 0), (1, 0), (2, 0), (3, 0), (4, 0), (5, 0) };
        float off14 = AICombatFlee.OffPath(2.2f, 1.4f, way, 0, out int s14), off16 = AICombatFlee.OffPath(2.2f, 1.6f, way, 0, out _);
        Program.Check(Math.Abs(off14 - 1.4f) < 1e-3f && Math.Abs(off16 - 1.6f) < 1e-3f && s14 >= 1, "off the way: the distance to the nearest piece of the way (1.4 / 1.6 tiles beside it) and the progress");
        Program.Check(!AICombatFlee.Rebuild(true, false, off14, P) && AICombatFlee.Rebuild(true, false, off16, P) && !AICombatFlee.Rebuild(false, false, off16, P),
            "rebuild: after a dodge 1.6 tiles off → a new navigator; 1.4 → ticked on (its Steer takes the nearest piece again); not while no dodge just ended");
        Program.Check(AICombatFlee.Rebuild(true, true, 0.2f, P), "rebuild: a dodge in the middle of an own-door step → always a new navigator (design 5.6)");
        AICombatFlee.OffPath(4.5f, 0f, way, 0, out int sFar);
        float back = AICombatFlee.OffPath(0f, 0f, way, sFar, out int sBack);
        Program.Check(sBack >= sFar && back > 3f, "off the way: the progress never goes back (a point behind is measured from the progress on)");
        Program.Check(float.IsPositiveInfinity(AICombatFlee.OffPath(0f, 0f, null, 0, out _)), "off the way: no way — infinitely off");

        // ---- 'cannot flee' (design 3.1): ② as fast as my walk within 3 tiles; ③ 5 s without 1 tile gained; held 15 s
        Program.Check(AICombatFlee.FastNear(3f, true, P.Walk, P) && !AICombatFlee.FastNear(3.1f, true, P.Walk, P) && !AICombatFlee.FastNear(2f, true, 5f, P) && !AICombatFlee.FastNear(2f, false, 9f, P) && !AICombatFlee.FastNear(2f, true, -1f, P),
            "cannot flee ②: a threat that targets me within 3 tiles whose chase ≥ my walk (the Caveling's 5 is not; an unknown speed is not)");
        var wt = new CombatFleeWatch();
        Program.Check(!wt.NoGain(0f, 2f, P) && !wt.NoGain(4.9f, 2f, P) && wt.NoGain(5f, 2.9f, P), "cannot flee ③: 5 s of running and the nearest threat 0.9 tiles farther — not 1 tile: true");
        wt.Reset(); wt.NoGain(0f, 2f, P);
        Program.Check(!wt.NoGain(5f, 3.1f, P) && !wt.NoGain(9.9f, 3.1f, P) && wt.NoGain(10f, 3.5f, P), "cannot flee ③: 1.1 tiles gained — not; the next window starts there (0.4 more in 5 s: true)");
        var st = new CombatScriptState(3);
        st.LatchCannotFlee("① no way", 10f, P);
        Program.Check(st.CannotFlee(24.9f) && !st.CannotFlee(25.1f), "cannot flee: once true it holds 15 s (review 2, 2.2-14)");
        st.BeginFight(7, 12f);
        Program.Check(!st.CannotFlee(20f) && st.CannotFleeWhy == "" && !st.FleeOrder && !st.Fleeing, "cannot flee: scoped per fight — a new fight clears general cannot-flee and its flight orders");

        // ---- re-entry: the same enemy within 30 s of an escape from it is counted (design 6, cs-flee)
        Program.Check(AICombatFlee.Reentry(9, 100f, 9, 129.9f, P) && !AICombatFlee.Reentry(9, 100f, 9, 130.1f, P) && !AICombatFlee.Reentry(9, 100f, 8, 110f, P) && !AICombatFlee.Reentry(-1, -99f, -1, 0f, P),
            "re-entry: the same enemy taken again 29.9 s after escaping from it counts, 30.1 s or another enemy does not");

        // ---- the rules with 'cannot flee' (design 3.1 / 2.4)
        CombatEngageFacts E(int htk, int hict, bool cf, CombatAvoid av = CombatAvoid.Avoidable) => new CombatEngageFacts { HasWeapon = true, HitsToKill = htk, HitsICanTake = hict, Avoid = av, CannotFlee = cf, HpRatio = 1f };
        var c1 = AICombatDecide.EngageRule(E(3, 1, true), P);
        Program.Check(c1.Decided && c1.Fight && c1.Rule == "cannot-flee", "engage: one hit can down me and three swings, but cannot flee — fight (a leave has nothing to do)");
        Program.Check(AICombatDecide.EngageRule(E(3, 1, false), P).Rule == "one-hit-down" && AICombatDecide.EngageRule(E(1, 1, true), P).Rule == "one-swing", "engage: able to flee — the health leave as before; one swing kills still comes first");
        var nw = E(4, 3, true); nw.HasWeapon = false; var nd = E(4, 3, true); nd.NoDamage = true;
        Program.Check(AICombatDecide.EngageRule(nw, P).Rule == "no-weapon" && AICombatDecide.EngageRule(nd, P).Rule == "no-damage", "engage: no weapon / no damage stay leaves with 'cannot flee' (the fight is let go as before)");
        var cu = AICombatDecide.Engage(E(4, 2, true, CombatAvoid.Unavoidable), P);
        Program.Check(cu.Fight && cu.Rule == "cannot-flee" && !AICombatDecide.Engage(E(4, 2, false, CombatAvoid.Unavoidable), P).Fight, "engage: an enemy that cannot be dodged — fought only when it cannot flee (design 2.4)");
        CombatEscapeFacts X(int htk, int hict, bool cf) => new CombatEscapeFacts { Threats = 1, TargetHitsToKill = htk, WorstHitsICanTake = hict, SumHitsToKill = htk, CannotFlee = cf };
        var x1 = AICombatDecide.Escape(X(4, 1, true), P);
        Program.Check(x1.Decided && x1.Fight && x1.Rule == "cannot-flee" && AICombatDecide.Escape(X(4, 1, false), P).Rule == "one-hit-down", "escape: the health leave turns into 'cannot flee — stay'");
        Program.Check(AICombatDecide.Escape(X(1, 1, true), P).Rule == "one-swing-left" && AICombatDecide.Escape(X(4, 3, true), P).Rule == "cannot-flee" && AICombatDecide.Escape(X(4, 3, true), P).Fight,
            "escape: one swing left first; cannot-flee blocks any health leave regardless of hits-to-down");
        var xb = X(4, 3, true); xb.WeaponBroken = true;
        Program.Check(AICombatDecide.Escape(xb, P).Rule == "weapon-broken" && !AICombatDecide.Escape(xb, P).Fight, "escape: the weapon broke with no other — a leave even when it cannot flee (it lets the fight go)");

        // ---- the hook: a leave with a way to run takes the fight to run away; without one, as before
        {
            var s1 = new CombatScriptState(4); var ob = Ok(); ob.Pass = true; ob.Flee = true; ob.FleeHealth = true; ob.PassWhy = "한 대에 쓰러질 수 있고";
            var o = Frame(s1, P, 0f, false, ob);
            Program.Check(o.Start && o.StartWhy == "takeover" && s1.FleeOrder && s1.FleeHealth && s1.FleeWhy == ob.PassWhy && !s1.Released, "hook: the engage leaves and a way to run — taken, to run away (FleeOrder)");
            var s2 = new CombatScriptState(5); var ob2 = Ok(); ob2.Category = CombatFightCategory.Melee1; ob2.Pass = true; ob2.Flee = false; ob2.PassWhy = "x";
            o = Frame(s2, P, 0f, false, ob2);
            Program.Check(o.Start && o.Answered && !s2.Released && !s2.FleeOrder && s2.PassAnswer == CombatHandAnswer.FightOn, "hook (C3): engage leave that cannot flee falls back to CannotFleeAnswer (FightOn), never released");
            var s3 = new CombatScriptState(6); var ob3 = Ok(); ob3.Category = CombatFightCategory.Melee1; ob3.NoMelee = true; ob3.Pass = true; ob3.Flee = true;
            o = Frame(s3, P, 0f, false, ob3);
            var s4 = new CombatScriptState(7); var ob4 = Ok(); ob4.Category = CombatFightCategory.Melee1; ob4.NoMelee = true; ob4.Pass = true; ob4.Flee = false;
            var o4 = Frame(s4, P, 0f, false, ob4);
            Program.Check(o.Start && s3.FleeOrder && !s3.FleeHealth && o4.Start && !s4.Released && s4.HoldNoStrike, "hook (C3): no melee weapon runs away when it can, else Hold fallback (never released)");
            // C3: while running away or fighting, ManyThreats never releases or sets SafetyHeld
            var s5 = new CombatScriptState(8);
            Frame(s5, P, 0f, false, Ok()); s5.Fleeing = true;
            var many = Ok(); many.Safety = CombatSafety.ManyThreats; many.SafetyWhy = "two";
            Frame(s5, P, 1.2f, true, many);
            var s6 = new CombatScriptState(9);
            Frame(s6, P, 0f, false, Ok());
            Frame(s6, P, 1.2f, true, many);
            Program.Check(!s5.Released && !s5.SafetyHeld && !s6.Released && !s6.SafetyHeld && s6.InCharge, "hook (C3): neither fleeing nor fighting is released or SafetyHeld on ManyThreats");
        }

        // ---- 검수 M1 (HEAD), 2b (HEAD after the live run): a usable damaging tool is a melee candidate (taken, the script fights
        // with it); "no weapon" = no melee weapon / usable tool (hotbar and bag) and no ranged weapon → take and run; a ranged
        // weapon only → no-melee and NoFlee
        {
            Program.Check(AICombatDecide.OtherArm("RangeWeapon", false) && AICombatDecide.OtherArm("SummoningWeapon", false) && AICombatDecide.OtherArm("ThrowingWeapon", false) && AICombatDecide.OtherArm("BeamWeapon", false)
                && !AICombatDecide.OtherArm("MiningPick", false) && !AICombatDecide.OtherArm("MiningPick", true) && !AICombatDecide.OtherArm("Sledge", false) && !AICombatDecide.OtherArm("DrillTool", false) && !AICombatDecide.OtherArm("Shovel", false) && !AICombatDecide.OtherArm("Hoe", false),
                "M1 / 2b: a ranged weapon / tome (range, summoning, throwing, beam) counts as an other arm; a damaging tool no longer (2b: it is a melee candidate)");
            Program.Check(AICombatDecide.MeleeArm("MeleeWeapon", false) && AICombatDecide.MeleeArm("MiningPick", false) && AICombatDecide.MeleeArm("Sledge", false) && !AICombatDecide.MeleeArm("DrillTool", false) && !AICombatDecide.MeleeArm("Shovel", false) && !AICombatDecide.MeleeArm("Hoe", false)
                && !AICombatDecide.MeleeArm("MeleeWeapon", true) && !AICombatDecide.MeleeArm("MiningPick", true) && !AICombatDecide.MeleeArm("Hoe", true) && !AICombatDecide.MeleeArm("RangeWeapon", false) && !AICombatDecide.MeleeArm("Eatable", false) && !AICombatDecide.MeleeArm("PaintTool", false),
                "2b: a melee candidate = an unbroken melee weapon, pickaxe or sledgehammer (검수 반영, HEAD b: drill / shovel / hoe not until a live check); a broken tool is not, as a broken weapon is not; ranged / food / paint tool are not");
            Program.Check(!AICombatDecide.OtherArm("RangeWeapon", true) && !AICombatDecide.OtherArm("MeleeWeapon", false) && !AICombatDecide.OtherArm("Eatable", false) && !AICombatDecide.OtherArm("", false) && !AICombatDecide.OtherArm("PaintTool", false),
                "M1 hotbar: a broken ranged weapon, food, a paint tool, nothing do not (a melee weapon is the fight's weapon, read apart)");
            CombatEngageFacts N(bool other) => new CombatEngageFacts { HasWeapon = false, OtherArms = other, HitsToKill = int.MaxValue, HitsICanTake = 3, HpRatio = 1f };
            var ranged = AICombatDecide.Engage(N(AICombatDecide.OtherArm("RangeWeapon", false)), P);
            var pick = AICombatDecide.Engage(new CombatEngageFacts { HasWeapon = AICombatDecide.MeleeArm("MiningPick", false), HitsToKill = 4, HitsICanTake = 3, Avoid = CombatAvoid.Avoidable, HpRatio = 1f }, P);
            var brokenPick = AICombatDecide.Engage(new CombatEngageFacts { HasWeapon = AICombatDecide.MeleeArm("MiningPick", true), OtherArms = AICombatDecide.OtherArm("MiningPick", true), HitsToKill = int.MaxValue, HitsICanTake = 3, HpRatio = 1f }, P);
            var none = AICombatDecide.Engage(N(false), P);
            Program.Check(ranged.Rule == "no-melee" && ranged.NoFlee && !ranged.Fight && AICombatDecide.Acts(ranged, P), "M1 case ranged only: rule no-melee, the leave sets NoFlee");
            Program.Check(pick.Fight && pick.Rule != "no-melee" && !pick.NoFlee, "2b case pickaxe only: a melee candidate — taken, the script fights with it (rule " + pick.Rule + ")");
            Program.Check(brokenPick.Rule == "no-weapon" && !brokenPick.NoFlee, "2b case broken pickaxe only: no candidate, no ranged weapon — rule no-weapon (taken to run away), as a broken weapon");
            Program.Check(none.Rule == "no-weapon" && !none.NoFlee && !none.Health && AICombatDecide.Acts(none, P), "M1 case nothing: rule no-weapon — taken to run away");
            // C3: NoMelee + Pass && !Flee falls back to Hold (never released)
            var sR = new CombatScriptState(21); var obR = Ok(); obR.Category = CombatFightCategory.Melee1; obR.NoMelee = true; obR.Pass = true; obR.Flee = false; obR.PassWhy = ranged.Why;
            var oR = Frame(sR, P, 0f, false, obR);
            Program.Check(oR.Start && !sR.Released && !sR.FleeOrder && sR.HoldNoStrike, "M1 hook (C3): no-melee without flee falls back to Hold (never released)");
            string rulesSrc = Code(Src("AICombatRules.cs"));
            Program.Check(rulesSrc.Contains("bool otherArms = noMelee && AICombatArms.Ranged(server, player, out arms);") && rulesSrc.Contains("OtherArms = otherArms,") && rulesSrc.Contains("flee = acts && !ef.CannotFlee && !call.NoFlee;"),
                "M1 / 2b wiring: the hotbar and the bag are read for a ranged weapon at the engage spot only when there is no melee candidate; a no-melee leave never runs");
        }

        // ---- 검수 S2: a standing Dodge while the enemy's attack is on is no dodge end and no replan; no step toward it
        {
            Program.Check(!AICombatFlee.DodgeEnds(false, true, true) && AICombatFlee.DodgeEnds(false, false, true) && !AICombatFlee.DodgeEnds(true, false, true) && !AICombatFlee.DodgeEnds(false, false, false),
                "S2: a 0-step dodge with its attack on does not end the dodge (no off-way check, no new navigator); the end comes once the attack is over");
            // a walk with the enemy at +x: a navigator step toward it while it attacks is refused, away is taken; with the attack off any step
            Program.Check(!AICombatFlee.UseNav(1f, 0.2f, 2f, 0f, true) && AICombatFlee.UseNav(-1f, 0.3f, 2f, 0f, true) && AICombatFlee.UseNav(0f, 1f, 2f, 0f, true) && AICombatFlee.UseNav(1f, 0f, 2f, 0f, false) && !AICombatFlee.UseNav(0f, 0f, 2f, 0f, false),
                "S2: no navigator step toward an attacking enemy (straight away instead); sideways or away is fine; with no attack any step; no step is no step");
            // the loop the review saw: attack frames alternating moving / standing dodges never count as replans
            int ends = 0; bool dodging = false;
            for (int k = 0; k < 40; k++)
            {
                bool attack = k < 36, moving = attack && k % 2 == 0;
                if (moving) { dodging = true; continue; }
                if (AICombatFlee.DodgeEnds(false, attack, dodging)) { ends++; dodging = false; }
            }
            Program.Check(ends == 1, $"CSN S2: 18 attack frames flipping between a moving and a standing dodge end the dodge once, after the attack ({ends})");
            string fc = Code(Src("AICombatScriptSkill.Flee.cs"));
            Program.Check(fc.Contains("if (AICombatFlee.DodgeEnds(dodge, attackOn, _fDodging))") && fc.Contains("if (!FleeReplan(server, player, sense, chaser, now, _fAway, false, out string why)) return FleeNoLeg(server, player, now, sense, chaser, stillNear, why, \"회피 뒤\");") && fc.Contains("AICombatFlee.UseNav(move.x, move.y, chaser.Pos.x - sense.Me.x, chaser.Pos.z - sense.Me.z, attackOn)"),
                "S2 wiring: the dodge's end waits for the attack's end, the rebuild after it is not counted in FleeMaxReplans, the navigator step is checked against the attacking enemy");
        }

        // S4. A new takeover records a re-entry for the same foe within the escape window.
        {
            string hk = Code(Src("AIBrain.CombatScript.cs"));
            Program.Check(AICombatFlee.Reentry(77, 1f, 77, 31f, P) && !AICombatFlee.Reentry(77, 1f, 77, 31.01f, P)
                && hk.Contains("run.LastEscFoe = run.Ep.FoeId; run.LastEscAt = ev.At;")
                && hk.Contains("run.ReentryNow = AICombatFlee.Reentry(run.LastEscFoe, run.LastEscAt, st.HeldId, now, CombatScriptParams.Default);")
                && hk.Contains("if (run.ReentryNow) { run.Reentries++;") && hk.Contains("reentries={run.Reentries}"),
                "S4 wiring: count a same-foe retake through the 30 second boundary and report it on the round");
            Program.Check(hk.Contains("if (fx.HandBack || cause == CombatEndCause.Down) CombatScriptDropWalkObservations(s, st);")
                && !hk.Contains("CancelPendingSkillObservations")
                && hk.Contains("bool need = !string.IsNullOrEmpty(s.Name) && S._needSkillName == s.Name;")
                && hk.Contains("if (need) _needReason = \"전투 스크립트가 싸움을 되돌려줌\";"),
                "S5 wiring: hand-back and Down drop this skill's execution and call reasons by structured skill-name comparison");
        }

        // ---- the wiring of the running-away body (S/AICombatScriptSkill.Flee.cs)
        string flee = Src("AICombatScriptSkill.Flee.cs"), fleeCode = Code(flee), skill = Code(Src("AICombatScriptSkill.cs")), rules = Code(Src("AICombatRules.cs"));
        Program.Check(fleeCode.Contains("_fWalk = new AIWalkStep { CombatLane = true };") && fleeCode.Contains("_fWalk.Step(server, player, now, out var walkIn, holdSlot: bi.slot)") && fleeCode.Contains("if (ns == WalkStatus.Moving && _fWalk.InDoorStep) { PauseEatForDoor(now); _turn = 0; StopWalk(); return walkIn; }") && fleeCode.Contains("AITunnel.BeginBodyPlan(server, player, mp, rp, walkOnly: true)") && fleeCode.Contains("AIBaseInside.RetreatPoint(server, player,") && fleeCode.Contains("AICombatFlee.PlanFlight(fi, P)"),
            "flee: the skill holds its own AIWalkStep and Steps it (passing door-step input directly); the way is AITunnel.Plan walk-only to the retreat point, else the open tile away (KeepAwayPick)");
        Program.Check(flee.Contains("HEADING SPOT") && fleeCode.Contains("HasHeading = false") && !Code(Src("AIBrain.CombatScript.cs")).Contains("CombatReleaseWhy.Deferred") && !fleeCode.Contains("CombatReleaseWhy.Deferred"),
            "flee: one marked spot for the move side's Heading; with none no code sends Deferred");
        Program.Check(fleeCode.Contains("o = AICombatBody.Step(bin, _fBody, P);") && fleeCode.Contains("bool inDoor = _fWalk != null && _fWalk.InDoorStep;") && fleeCode.Contains("AICombatFlee.Rebuild(true, _fDodgedInDoor, off, P, nearer)") && fleeCode.Contains("bi.move = Walk(server, player, sense, sense.Me.xz - chaser.Pos.xz, now);"),
            "flee: a wind-up is dodged by the body's danger logic (not ticking the navigator meanwhile), a new navigator after a dodge 1.5 tiles off or in a door step, and straight away from the enemy while the navigator gives no move (9.6-9)");
        Program.Check(skill.Contains("if (_st.FleeOrder) return Flee(server, player, now);") && skill.Contains("if (!_st.CannotFlee(now) && FleeCanStart(server, player, sense, target, _st, now))") && skill.Contains("try { FleeCleanup(server); } catch { }"),
            "flee: the leave during the fight runs away (unless it cannot flee); the navigator is disposed at the skill's end");
        Program.Check(rules.Contains("CannotFlee = CannotFleeNow(sense, st, now), ") && rules.Contains("xf.CannotFlee = dangerReopened ? false : CannotFleeNow(sense, st, now);") && rules.Contains("flee = acts && !ef.CannotFlee && !call.NoFlee;"),
            "rules: 'cannot flee' (the latch, ②) goes into the engage and the escape facts; the engage's leave runs away unless it cannot flee");
        string hookCode = Code(Src("AIBrain.CombatScript.cs"));
        Program.Check(hookCode.Contains("bool reason = !string.IsNullOrEmpty(s.Name) && S.ExecutionSkillName == s.Name;")
            && hookCode.Contains("if (reason) { S.ExecutionReason = \"\"; S.ExecutionSkillName = \"\"; ClearUpperExecutionMirror(); S.AskedExecutionRevision = S.ExecutionRevision; }"),
            "flee: the navigator's observation lines put on this skill are dropped at hand-back via structured ExecutionSkillName comparison");
        RunFleeLiveFix();
    }

    // ==== 실기 뒤 고침 (measure-2a-result 9-1..5): A one judgement, B contact start / unseen, C the retreat point first, D one end
    static Func<int, int, bool> Corridor(int x0, int x1) => (x, y) => y == 0 && x >= x0 && x <= x1;
    static CombatFlightIn In((int, int) start, float foeX, float foeY, float foeR, Func<int, int, bool> open, float chaserDist = -1f, bool preferRetreat = true)
        => new CombatFlightIn { Start = start, MeX = start.Item1, MeY = start.Item2, Foes = new List<KeepAwayFoe> { new KeepAwayFoe(foeX, foeY, foeR) }, Open = open,
            ChaserDist = chaserDist >= 0f ? chaserDist : (float)Math.Sqrt((foeX - start.Item1) * (foeX - start.Item1) + (foeY - start.Item2) * (foeY - start.Item2)), ChaserZone = foeR - 0.5f, PreferRetreat = preferRetreat };

    public static void RunFleeLiveFix()
    {
        var P = new CombatScriptParams();
        // ---- B: contact start — the Caveling 0.5 tiles east in a corridor (zone 2 + pad 0.5): every neighbour is in its zone
        {
            var open = Corridor(-12, 12);
            var foes = new List<KeepAwayFoe> { new KeepAwayFoe(0.5f, 0f, 2.5f) };
            bool oldOk = AIKeepAwayPick.Pick((0, 0), 0f, 0f, open, foes, P.FleeAwayTiles, out _, out _, out _);
            var r = AICombatFlee.PlanFlight(In((0, 0), 0.5f, 0f, 2.5f, open), P);
            bool westOnly = r.Way != null; if (r.Way != null) foreach (var t in r.Way) if (t.x > 0) westOnly = false;
            Program.Check(!oldOk && r.Ok && r.Contact && r.Kind == CombatFlightKind.Away && westOnly && r.Dest.x <= -5 && r.BackIdx >= 1 && r.BackIdx <= r.ContactSteps,
                $"B contact 0.5 tiles: the old pick finds nothing (every tile 'past the enemy'), the new plan back-steps west (never past it) and runs on: ok={r.Ok} kind={r.Kind} dest={r.Dest} back={r.BackIdx} why='{r.Why}'");
            Program.Check(r.BackIdx >= 1 && !AIKeepAwayPick.InZone(r.Way[r.BackIdx].x, r.Way[r.BackIdx].y, foes) && AIKeepAwayPick.InZone(r.Way[1].x, r.Way[1].y, foes),
                $"B: the back-step tile is the first tile out of its zone (the steps before it are in the zone, each farther from it): {r.Way[r.BackIdx]}");
            // only tiles past the enemy (a wall west): still no plan — the exclusion stands for the way beyond the back-step
            var r2 = AICombatFlee.PlanFlight(In((0, 0), 0.5f, 0f, 2.5f, Corridor(0, 12)), P);
            Program.Check(!r2.Ok && r2.Why.Contains("더 멀어질 열린 칸 없음"), $"B: only tiles past the enemy (wall behind me) — no plan ('cannot flee' ①): {r2.Why}");
            // not in contact (3.5 tiles): the zone shuts from the first step as before
            Program.Check(!AICombatFlee.StepOk((0, 0), (-1, 0), 1, new List<KeepAwayFoe> { new KeepAwayFoe(1f, 0f, 2.5f) }, 0) && AICombatFlee.StepOk((0, 0), (-1, 0), 1, new List<KeepAwayFoe> { new KeepAwayFoe(1f, 0f, 2.5f) }, 3)
                && !AICombatFlee.StepOk((0, 0), (1, 0), 1, new List<KeepAwayFoe> { new KeepAwayFoe(1.5f, 0f, 2.5f) }, 3) && !AICombatFlee.StepOk((-3, 0), (-4, 0), 4, new List<KeepAwayFoe> { new KeepAwayFoe(0f, 0f, 5f) }, 3),
                "B: a step into a zone — allowed only in contact, within the first steps, going away; toward the enemy never; past the contact steps never");
            // 검수 F1: the live Caveling's zone (2.9 + pad 0.5 = 3.4) and a DIAGONAL staircase start — 3 fixed steps end inside it
            {
                var stair = new HashSet<(int, int)> { (0, 0) };
                for (int k = 1, x = 0, y = 0; k <= 12; k++) { if (k % 2 == 1) x--; else y--; stair.Add((x, y)); }
                Func<int, int, bool> sOpen = (x, y) => stair.Contains((x, y));
                var zf = new List<KeepAwayFoe> { new KeepAwayFoe(0.2f, 0.2f, 3.4f) };
                var fixed3 = AICombatFlee.Reach((0, 0), sOpen, zf, 3, 12, out _);
                bool outWith3 = false; foreach (var kv in fixed3) if (!AIKeepAwayPick.InZone(kv.Key.Item1, kv.Key.Item2, zf)) outWith3 = true;
                var di = In((0, 0), 0.2f, 0.2f, 3.4f, sOpen);
                var rd = AICombatFlee.PlanFlight(di, P);
                bool stairOnly = rd.Way != null; if (rd.Way != null) foreach (var t in rd.Way) if (!stair.Contains(t)) stairOnly = false;
                Program.Check(!outWith3 && rd.Ok && rd.Contact && rd.ContactSteps == 6 && rd.BackIdx == 5 && stairOnly && !AIKeepAwayPick.InZone(rd.Way[rd.BackIdx].x, rd.Way[rd.BackIdx].y, zf),
                    $"F1: zone 3.4, the Caveling 0.28 tiles off, a diagonal staircase out — 3 fixed steps never leave the zone; the steps from the zone (ceil(3.12 × 1.415) + 1 = {rd.ContactSteps}) do: back-step {rd.BackIdx}, ok={rd.Ok} '{rd.Why}'");
                Program.Check(AICombatFlee.ContactSteps((0, 0), new List<KeepAwayFoe> { new KeepAwayFoe(0.5f, 0f, 2.5f) }, true, P) == 4 && AICombatFlee.ContactSteps((0, 0), new List<KeepAwayFoe> { new KeepAwayFoe(1.4f, 0f, 2.0f) }, true, P) == P.FleeContactSteps
                    && AICombatFlee.ContactSteps((0, 0), new List<KeepAwayFoe> { new KeepAwayFoe(0f, 0f, 9f) }, true, P) == P.FleeContactStepsMax && AICombatFlee.ContactSteps((0, 0), zf, false, P) == 0,
                    "F1: the contact steps from the zone depth (zone 2.5 at 0.5 → 4), at least 3, at most 8, 0 when not in contact");
            }
            Program.Check(AICombatFlee.InContact(0.5f, 2f, P) && AICombatFlee.InContact(1.5f, 1f, P) && !AICombatFlee.InContact(2.1f, 2f, P) && !AICombatFlee.InContact(-1f, 2f, P), "B: contact = within its zone or 1.5 tiles");
            // the retreat point's way runs east THROUGH the enemy: in contact that way is still refused (its first step goes nearer)
            var through = new List<(int x, int y)>(); for (int k = 1; k <= 20; k++) through.Add((k, 0));
            var ri = In((0, 0), 0.5f, 0f, 2.5f, open); ri.HasRetreat = true; ri.RetreatTile = (20, 0); ri.RetreatLabel = "코어 스폰 받침 옆"; ri.RetreatWay = through;
            var r3 = AICombatFlee.PlanFlight(ri, P);
            Program.Check(r3.Ok && r3.Kind == CombatFlightKind.Away && r3.Tried.Contains("가는 길이 적 구역을 지남"), $"B: a retreat way past the enemy is refused even in contact; the open tile away is taken: {r3.Kind} '{r3.Tried}'");
            // the retreat way runs WEST (away): in contact its first steps in the zone are a back-step — taken, not refused
            var west = new List<(int x, int y)>(); for (int k = 1; k <= 11; k++) west.Add((-k, 0));
            ri.RetreatTile = (-11, 0); ri.RetreatWay = west;
            var r4 = AICombatFlee.PlanFlight(ri, P);
            Program.Check(r4.Ok && r4.Kind == CombatFlightKind.Retreat && r4.Final && r4.BackIdx >= 1, $"B: a retreat way that starts away from the enemy through its zone is taken in contact (back-step {r4.BackIdx}): {r4.Kind} '{r4.Tried}'");
            ri.ChaserDist = 3f; ri.Foes = new List<KeepAwayFoe> { new KeepAwayFoe(2f, 0f, 2.5f) };   // the same way, not in contact, its zone over my next tile
            var r5 = AICombatFlee.PlanFlight(ri, P);
            Program.Check(!r5.Contact && r5.BackIdx == 0, "B: not in contact — no back-step");
        }
        // ---- B: unseen tiles on the retreat point's way are not 'cannot flee' by themselves: a leg over known tiles toward it
        {
            var known = Corridor(-8, 3);   // known tiles end at x = -8; the retreat point lies beyond (unseen)
            var ui = In((0, 0), 3f, 0f, 2.0f, known); ui.HasRetreat = true; ui.RetreatTile = (-20, 0); ui.RetreatLabel = "코어 스폰 받침 옆"; ui.RetreatFail = "열린 아는 길 없음(아직 못 본 곳을 지나야 함)";
            var r = AICombatFlee.PlanFlight(ui, P);
            Program.Check(r.Ok && r.Kind == CombatFlightKind.Toward && !r.Final && r.Dest.x <= -6 && r.Tried.Contains("아직 못 본 곳"), $"B unseen: the retreat way not known → a leg toward it over known tiles (planned again on arrival), not ①: {r.Kind} {r.Dest} '{r.Tried}'");
            // nothing known nearer to it and no tile away either: ① with every reason
            var ui2 = In((0, 0), 1f, 0f, 2.5f, Corridor(0, 0)); ui2.HasRetreat = true; ui2.RetreatTile = (-20, 0); ui2.RetreatLabel = "코어 스폰 받침 옆"; ui2.RetreatFail = "열린 아는 길 없음(아직 못 본 곳을 지나야 함)";
            var rn = AICombatFlee.PlanFlight(ui2, P);
            Program.Check(!rn.Ok && rn.Why.Contains("아직 못 본 곳") && rn.Why.Contains("다가갈 아는 칸 없음") && rn.Why.Contains("더 멀어질 열린 칸 없음"), $"B: ① only when the retreat way, the leg toward it and the open tile away all fail: {rn.Why}");
        }
        // ---- C: a chaser that is not slower — the retreat point first (its way, then the leg toward it), the open tile away last
        {
            var open = Corridor(-12, 12);
            var ci = In((0, 0), 4f, 0f, 2.0f, open, -1f, true); ci.HasRetreat = true; ci.RetreatTile = (-11, 0); ci.RetreatLabel = "코어 스폰 받침 옆";
            ci.RetreatFail = "열린 아는 길 없음(아직 못 본 곳을 지나야 함)";
            var fast = AICombatFlee.PlanFlight(ci, P);
            ci.PreferRetreat = false;
            var slow = AICombatFlee.PlanFlight(ci, P);
            Program.Check(fast.Ok && fast.Kind == CombatFlightKind.Toward && slow.Ok && slow.Kind == CombatFlightKind.Away,
                $"C: no retreat way — a not-slower chaser (the Caveling) takes the leg toward the retreat point, a slower one the open tile away: {fast.Kind} / {slow.Kind}");
            var way = new List<(int x, int y)>(); for (int k = 1; k <= 11; k++) way.Add((-k, 0));
            ci.RetreatWay = way; ci.PreferRetreat = true;
            Program.Check(AICombatFlee.PlanFlight(ci, P).Kind == CombatFlightKind.Retreat, "C: its open way exists — the retreat point");
            // the pick of PreferRetreat: !Slower (the Caveling 5 vs 5.7 = 0.88× is not slower)
            Program.Check(!AICombatFlee.Slower(5f, P.Walk, false, P) && AICombatFlee.Slower(3f, P.Walk, false, P), "C: the Caveling counts as not slower (5 ≥ 0.8 × 5.7)");
            // a dead end of the open tiles away: re-target to the retreat point ONCE before ①
            var de = In((-3, 0), 1f, 0f, 2.0f, Corridor(-3, 3), 4f); de.AwayOnly = true;
            var dead = AICombatFlee.PlanFlight(de, P);
            var back = new List<(int x, int y)>(); for (int k = 1; k <= 8; k++) back.Add((-3, -k));   // the walk-only planner knows a way (a gap the corridor map misses)
            var rt = de; rt.AwayOnly = false; rt.RetreatOnly = true; rt.HasRetreat = true; rt.RetreatTile = (-3, -8); rt.RetreatLabel = "코어 스폰 받침 옆"; rt.RetreatWay = back;
            var re = AICombatFlee.PlanFlight(rt, P);
            Program.Check(!dead.Ok && AICombatFlee.Retarget(true, false, false) && re.Ok && re.Kind == CombatFlightKind.Retreat,
                $"C dead end: no farther open tile → re-target to the retreat point once → planned there: {dead.Why} → {re.Kind}");
            Program.Check(!AICombatFlee.Retarget(true, true, false) && !AICombatFlee.Retarget(false, false, false) && !AICombatFlee.Retarget(true, false, true),
                "C: only once a flight, only for the open tiles away, not after the navigator failed too often");
            var rtn = rt; rtn.RetreatWay = null; rtn.RetreatFail = "열린 아는 길 없음";
            Program.Check(!AICombatFlee.PlanFlight(rtn, P).Ok, "C: the re-target finds no retreat way either → ①");
        }
        // ---- A: one judgement — the engage plans with the body's function; the body's first plan is that plan
        {
            var plan = new CombatFlightPlan { Ok = true, Kind = CombatFlightKind.Away, FightN = 3, At = 10f };
            Program.Check(AICombatFlee.UsePlanned(plan, 3, 10f) && AICombatFlee.UsePlanned(plan, 3, 10.4f) && !AICombatFlee.UsePlanned(plan, 4, 10f) && !AICombatFlee.UsePlanned(plan, 3, 11f) && !AICombatFlee.UsePlanned(new CombatFlightPlan { Ok = false, FightN = 3, At = 10f }, 3, 10f),
                "A: the body's first plan is the engage's when of this fight and this moment (≤ 0.5 s)");
            var leave = new CombatCall { Decided = true, Fight = false, Rule = "no-weapon", Why = "" };
            Program.Check(AICombatFlee.WouldFlee(leave, true, false) && !AICombatFlee.WouldFlee(leave, true, true) && !AICombatFlee.WouldFlee(leave, false, false) && !AICombatFlee.WouldFlee(new CombatCall { Decided = true, Fight = true }, true, false)
                && !AICombatFlee.WouldFlee(new CombatCall { Decided = true, Fight = false, NoFlee = true }, true, false), "A: the engage plans a flight exactly when the hook would take it to run away");
            // agreement over scenes: the engage's 'cannotFlee' = !plan.Ok; a take (flee) only with a plan the body then uses — no same-frame ①
            int disagree = 0, takes = 0;
            foreach (float d in new[] { 0.2f, 0.5f, 1.0f, 1.6f, 3f })
                foreach (var open in new[] { Corridor(-12, 12), Corridor(0, 12), Corridor(-1, 12), Corridor(-12, 0) })
                {
                    var fi = In((0, 0), d, 0f, 2.5f, open);
                    var engagePlan = AICombatFlee.PlanFlight(fi, P); engagePlan.FightN = 1; engagePlan.At = 5f;
                    bool cannotFlee = !engagePlan.Ok;
                    var st = new CombatScriptState(9); st.BeginFight(1, 4f); st.FleePlanned = cannotFlee ? null : engagePlan;
                    var ob = Ok(); ob.Category = CombatFightCategory.Melee1; ob.NoMelee = true; ob.Pass = true; ob.Flee = !cannotFlee; ob.PassWhy = "무기 없음";
                    var o = Frame(st, P, 5f, false, ob);
                    bool bodyOk = AICombatFlee.UsePlanned(st.FleePlanned, st.FightN, 5f) && st.FleePlanned.Ok;
                    if (o.Start && st.FleeOrder) { takes++; if (!bodyOk) disagree++; }
                    if (cannotFlee && (st.FleeOrder || !st.HoldNoStrike)) disagree++;
                }
            Program.Check(disagree == 0 && takes > 0, $"A: over 20 scenes no take is followed by a body without a plan (takes {takes}, disagreements {disagree})");
            string rules = Code(Src("AICombatRules.cs")), fc = Code(Src("AICombatScriptSkill.Flee.cs")), sk = Code(Src("AICombatScriptSkill.cs"));
            Program.Check(rules.Contains("if (AICombatFlee.WouldFlee(call, acts, ef.CannotFlee) && !CombatScriptSkill.FleeCanStart(server, player, sense, foe, st, now))") && rules.Contains("ef.CannotFlee = true;"),
                "A wiring: the engage plans the flight with the body's own function and decides again with cannotFlee=1 when there is none");
            Program.Check(sk.Contains("if (!_st.CannotFlee(now) && FleeCanStart(server, player, sense, target, _st, now))"), "A wiring: the leave during a fight plans it the same way");
            Program.Check(Count(fc, "PlanFlight(server, player, sense,") == 3 && fc.Contains("var up = PlanFlight(server, player, sense, chaser, _st.FightN, now, false, false, requireExit: _st.CannotFleeCount > 0);") && fc.Contains("AICombatFlee.UsePlanned(_st.FleePlanned, _st.FightN, now)") && Count(fc, "AICombatFlee.PlanFlight(fi, P)") == 1 && Count(fc, "AICombatFlee.PlanFlightHome(fi, P,") == 1 && !fc.Contains("KeepAwaySkill.PickTile"),
                "A wiring: ONE planning function (the leave's check, the body and 모드성능 S3's upgrade once the home map answers), the body's first plan is the handed one, no second picker");
            Program.Check(fc.Contains("_fUsedPlanned = usePlanned;") && fc.Contains("planned={(_fUsedPlanned ? 1 : 0)}"), "F2 wiring: the flee start line says planned=1|0 (the body used the plan handed over by the engage judgement)");
        }
        // ---- D: one end — every flight end writes one `flee end` line; the round's escaped= and the event's Why share one value
        {
            CombatReleaseWhy w;
            // ModeEnded while running (b3 #9, b4 #12): Escaped in the event AND in the round
            var ep = new CombatEpisode(); ep.Take(9, 77, 1f, 0f, 0f); Program.Check(ep.BeginFlight(1f, 0f, 0f) && !ep.BeginFlight(2f, 1f, 1f) && ep.Fleeing && ep.Flights == 1, "D: a flight begins once (a restarted skill goes on with it)");
            ep.FlightPlans = 2; ep.FlightTo = "코어 스폰 받침 옆"; ep.Note(9f, 0f, 20f);
            bool rel = AICombatFlee.EndEvent(CombatEndCause.ModeEnded, false, ep.Escaped, ep.Fleeing, false, out w);
            string line = AICombatFlee.FlightEndLine(ep, AICombatFlee.FlightEndFor(w), "전투 모드 끝", 9f, ep.LastX, ep.LastY, "skill end ModeEnded");
            bool ended = ep.EndFlight(AICombatFlee.FlightEndFor(w)), again = ep.EndFlight(CombatFlightEnd.Dropped);
            AICombatFlee.EndEvent(CombatEndCause.ModeEnded, false, ep.Escaped, ep.Fleeing, false, out var w2);
            ep.Release("m", w2, out var ev);
            Program.Check(rel && w == CombatReleaseWhy.Escaped && ended && !again && w2 == CombatReleaseWhy.Escaped && ev.Why == CombatReleaseWhy.Escaped && AICombatFlee.RoundEscaped(true, ep, 9),
                $"D ModeEnded while running: the flight's end, the event's Why and the round's escaped= are all Escaped (one end line): {w}/{w2}/{ev.Why}");
            Program.Check(line.StartsWith("COMBAT-SCRIPT flee end fight=#9 outcome=Escaped why='전투 모드 끝' after 8.0s ran=20.0 tiles fromTake=20.0 plans=2 to='코어 스폰 받침 옆' from=skill end ModeEnded"), "D: the end line — outcome, why, time, distance, plans, where to, from: " + line);
            // the hook's fightEnded round comes first: the flight ends there (Escaped) and the later sweep / skill end agree
            var e2 = new CombatEpisode(); e2.Take(5, 7, 0f, 0f, 0f); e2.BeginFlight(0f, 0f, 0f);
            e2.EndFlight(AICombatFlee.FlightEndFor(CombatReleaseWhy.Escaped));
            bool roundFirst = AICombatFlee.RoundEscaped(true, e2, 5);
            AICombatFlee.SweepDue(true, false, false, true, false, e2.Escaped, e2.Fleeing, false, out var sw);
            Program.Check(roundFirst && sw == CombatReleaseWhy.Escaped, $"D: the round line written at the mode's end before the skill's end says escaped=1, and the sweep sends Escaped: {sw}");
            // a drop ('cannot flee') and a fought-on flight: no escape anywhere
            var e3 = new CombatEpisode(); e3.Take(6, 7, 0f, 0f, 0f); e3.BeginFlight(0f, 0f, 0f); e3.EndFlight(CombatFlightEnd.Dropped);
            AICombatFlee.EndEvent(CombatEndCause.Released, true, e3.Escaped, e3.Fleeing, false, out var w3);
            var e4 = new CombatEpisode(); e4.Take(6, 7, 0f, 0f, 0f); e4.BeginFlight(0f, 0f, 0f); e4.EndFlight(CombatFlightEnd.FoughtOn);
            AICombatFlee.EndEvent(CombatEndCause.ModeEnded, false, e4.Escaped, e4.Fleeing, false, out var w4);
            Program.Check(w3 == CombatReleaseWhy.Dropped && !AICombatFlee.RoundEscaped(true, e3, 6) && w4 == CombatReleaseWhy.ModeEnded && !AICombatFlee.RoundEscaped(true, e4, 6),
                $"D: a 'cannot flee' drop = Dropped / escaped=0; fought on, then the mode's end = ModeEnded / escaped=0: {w3} / {w4}");
            Program.Check(AICombatFlee.FlightEndFor(CombatReleaseWhy.Down) == CombatFlightEnd.Down && AICombatFlee.FlightEndFor(CombatReleaseWhy.ModeEnded) == CombatFlightEnd.Dropped && AICombatFlee.FlightEndFor(CombatReleaseWhy.AllKilled) == CombatFlightEnd.Dropped,
                "D: a down = Down; any other non-escape release ends a flight as Dropped");
            var e5 = new CombatEpisode(); e5.Take(1, 1, 0f, 0f, 0f); e5.Escaped = false; e5.BeginFlight(0f, 0f, 0f); e5.EndFlight(CombatFlightEnd.Escaped); e5.Release("m", CombatReleaseWhy.Escaped, out _); e5.Take(2, 1, 1f, 0f, 0f);
            Program.Check(!e5.FlightOn && e5.Flights == 0, "D: a new stretch starts with no flight");
            string hk = Code(Src("AIBrain.CombatScript.cs")), fc = Code(Src("AICombatScriptSkill.Flee.cs"));
            int iEnd = hk.IndexOf("if (releases && run.Ep.Open && run.Ep.FlightOn) CombatScriptFlightOver(", StringComparison.Ordinal);
            int iRound = hk.IndexOf("CombatScriptRound(run, st, sense, now, cause.ToString());", StringComparison.Ordinal);
            int iHook = hk.IndexOf("if (run.Ep.FlightOn && run.Ep.FightN == run.OpenFight) CombatScriptFlightOver(", StringComparison.Ordinal);
            int iHookRound = hk.IndexOf("CombatScriptRound(run, st, sense, now, run.OpenStarts == 0 ? \"notTaken\" : \"fightEnded\");", StringComparison.Ordinal);
            Program.Check(iEnd > 0 && iEnd < iRound && iHook > 0 && iHook < iHookRound && hk.Contains("bool escaped = AICombatFlee.RoundEscaped(taken, run.Ep, st.FightN);") && hk.Contains("escaped={(escaped ? 1 : 0)}"),
                "D wiring: the flight ends before every round line (skill end, the hook's fightEnded); escaped= reads the one value");
            Program.Check(Count(fc, "COMBAT-SCRIPT flee end") == 0 && Count(hk, "COMBAT-SCRIPT flee end") == 0 && Count(fc, "AIBrain.CombatScriptFlightEnd(") == 3 && hk.Contains("if (run.Ep.Open && run.Ep.FlightOn) CombatScriptFlightOver(run, AICombatFlee.FlightEndFor(why)"),
                "D wiring: one end line maker (AICombatFlee.FlightEndLine); the body's three ends (escaped, cannot flee, the limit) and the one release place go through it");
            Program.Check(!hk.Contains("if (!reason && !need && planned == 0) return;") && hk.Contains("COMBAT-SCRIPT handback fight=#{run.Ep.FightN}: by the hook"),
                "D wiring: a handback line at every hand-back (also with nothing to drop, and the hook's sweep)");
        }
        RunFleeLive2();
        RunBundle1Flee();
    }

    // ==== 2a 실기 2 (measure-2a-flee-result; user: "충분히 멀어지면 어그로 풀려서 안따라와"): the aggro drop ends the flight, the
    // retreat point's leg is the last one, a dead end on the way to it tries the open tile away once before ①
    public static void RunFleeLive2()
    {
        var P = new CombatScriptParams();
        // ---- the aggro drop: nobody targeted / hit me for 3 s → the flight ends (Escaped through FleeEnd)
        Program.Check(P.FleeAggroOffSeconds == 3f && AICombatFlee.AggroOff(13.0f, 10f, 5f, P) && !AICombatFlee.AggroOff(12.9f, 10f, 5f, P) && !AICombatFlee.AggroOff(7f, -999f, 5f, P) && AICombatFlee.AggroOff(8f, -999f, 5f, P) && !AICombatFlee.AggroOff(9f, -999f, -1f, P),
            "aggro: no enemy targeted or hit me for 3 s (counted from the flight's start at the earliest) — the Caveling's 1~2 s target flicker does not end it");
        {
            // the Caveling's target flicker: it targets me again every 2 s for 10 s, then stops — the end comes 3 s after its last look
            float last = -999f, endAt = -1f;
            for (int i = 0; i <= 200; i++)
            {
                float t = i * 0.1f;
                if (i <= 100 && i % 20 == 0) last = t;
                if (AICombatFlee.AggroOff(t, last, 0f, P)) { endAt = t; break; }
            }
            Program.Check(endAt >= 12.9f && endAt <= 13.1f, $"aggro: a flicker every 2 s keeps the flight on; 3 s after the last look it ends ({endAt:F1} s)");
            var ep = new CombatEpisode(); ep.Take(3, 9, 0f, 0f, 0f); ep.BeginFlight(0f, 0f, 0f); ep.EndFlight(CombatFlightEnd.Escaped);
            AICombatFlee.EndEvent(CombatEndCause.Released, true, ep.Escaped, ep.Fleeing, false, out var w);
            Program.Check(w == CombatReleaseWhy.Escaped && AICombatFlee.RoundEscaped(true, ep, 3), "aggro: the flight ended by the aggro drop goes out as Escaped (event and round)");
            string fc = Code(Src("AICombatScriptSkill.Flee.cs"));
            int iAggro = fc.IndexOf("bool aggroOff = !retreating && AICombatFlee.AggroOff(now, lastAggro, _fStartAt, P);", StringComparison.Ordinal), iClear = fc.IndexOf("bool clear = chaser == null || chaser.Dist >= P.FleeClearTiles;", StringComparison.Ordinal);   // P1a: not while RetreatToEnd walks to the retreat point
            Program.Check(iAggro > 0 && iAggro < iClear && fc.Contains("lastAggro = math.max(lastAggro, math.max(f.TargetsMeAt, f.HitMeAt));"),
                "aggro wiring: every frame of the flight, over every enemy read (its last look at me or hit), before the 10-tiles end; the end is FleeEnd (Escaped)");
        }
        // ---- the retreat point's leg is the last one
        {
            var open = Corridor(-60, 12);
            var way = new List<(int x, int y)>(); for (int k = 1; k <= 45; k++) way.Add((-k, 0));
            var ri = In((0, 0), 4f, 0f, 2.0f, open); ri.HasRetreat = true; ri.RetreatTile = (-45, 0); ri.RetreatLabel = "코어 스폰 받침 옆"; ri.RetreatWay = way;
            var r = AICombatFlee.PlanFlight(ri, P);
            Program.Check(r.Ok && r.Kind == CombatFlightKind.Retreat && r.Final && r.Dest.x == -P.FleeLegTiles && r.HasRetreat && r.RetreatTile == (-45, 0) && r.Label.Contains("마지막 다리"),
                $"retreat: a way longer than one leg is cut at {P.FleeLegTiles} tiles and that leg is FINAL (no legs on toward the base): {r.Dest} final={r.Final} '{r.Label}'");
            Program.Check(AICombatFlee.RetreatReached(CombatFlightKind.Retreat, true, -30f, 0f, (-45, 0), true, P) && AICombatFlee.RetreatReached(CombatFlightKind.Toward, false, -43f, 0f, (-45, 0), true, P)
                && !AICombatFlee.RetreatReached(CombatFlightKind.Toward, false, -40f, 0f, (-45, 0), true, P) && !AICombatFlee.RetreatReached(CombatFlightKind.Away, true, -45f, 0f, (-45, 0), true, P),
                "retreat: reached = its final leg arrived, or a leg toward it ended within 3 tiles of it (an open tile away never counts)");
            // still chased at the retreat point: open tiles away, never nearer to it — the base / facility side is closed
            Func<int, int, bool> plus = (x, y) => y == 0 && x >= -10 && x <= 0 || x == 0 && y >= 0 && y <= 10;
            var ai = In((0, 0), 3f, 0f, 2.0f, plus); ai.AwayOnly = true;
            var free = AICombatFlee.PlanFlight(ai, P);
            ai.HasAvoid = true; ai.AvoidTile = (-10, 0);
            var kept = AICombatFlee.PlanFlight(ai, P);
            Program.Check(free.Ok && free.Dest.x < 0 && kept.Ok && kept.Dest.x == 0 && kept.Dest.y > 3,
                $"retreat: past the retreat point the open tile away does not go toward the base side (west {free.Dest} → north {kept.Dest})");
            string fc = Code(Src("AICombatScriptSkill.Flee.cs"));
            Program.Check(fc.Contains("if (!_fRetreatDone && AICombatFlee.RetreatReached(_fKind, _fFinal, sense.Me.x, sense.Me.z, _fRetreatTile, _fHasRetreat, P))") && fc.Contains("if (!stillNear) return FleeEnd(server, player, now, $\"{_fLabel} 도착\", sense);")
                && fc.Contains("awayOnly || _fRetreatDone, retreatOnly && !_fRetreatDone, wide, _fRetreatDone, _fRetreatTile, hasAvoidSpot, avoidX, avoidY, avoidR, requireExit: _st.CannotFleeCount > 0)") && fc.Contains("if (_fRetreatDone || !AICombatFlee.Retarget("),
                "retreat wiring: reached with nobody near = escaped; still chased = away only, never nearer to it, no re-target back toward it");
        }
        // ---- a dead end on the way to the retreat point (live b4): the open tile away once (wide) before ①
        {
            // the Caveling 6.9 tiles east; the only way off goes 3 tiles toward it then north: no farther tile within 7 steps, one within 12
            Func<int, int, bool> hook = (x, y) => y == 0 && x >= 0 && x <= 3 || x == 3 && y >= 0 && y <= 12;
            var di = In((0, 0), 6.9f, 0f, 2.0f, hook); di.HasRetreat = true; di.RetreatTile = (-20, 0); di.RetreatLabel = "코어 스폰 받침 옆"; di.RetreatFail = "열린 아는 길 없음";
            var dead = AICombatFlee.PlanFlight(di, P);
            var wi = di; wi.AwayOnly = true; wi.AwayWide = true;
            var wide = AICombatFlee.PlanFlight(wi, P);
            Program.Check(!dead.Ok && dead.Why.Contains("다가갈 아는 칸 없음") && dead.Why.Contains("더 멀어질 열린 칸 없음") && wide.Ok && wide.Kind == CombatFlightKind.Away && wide.Dest.x == 3 && wide.Dest.y >= 5,
                $"dead end: the retreat way, the leg toward it and the 7-step open tile all fail ('{dead.Why}'); the one-time wide try finds {wide.Dest}");
            Program.Check(AICombatFlee.AwayRetry(false, false, false) && !AICombatFlee.AwayRetry(false, true, false) && !AICombatFlee.AwayRetry(true, false, false) && !AICombatFlee.AwayRetry(false, false, true),
                "dead end: once a flight, only after a plan on the retreat point's side (an away chain has the re-target instead), not after the navigator failed too often");
            string fc = Code(Src("AICombatScriptSkill.Flee.cs"));
            int iTry = fc.IndexOf("if (AICombatFlee.AwayRetry(!towardSide, _fAwayRetried, replansOut))", StringComparison.Ordinal), iRet = fc.IndexOf("if (_fRetreatDone || !AICombatFlee.Retarget(awayOnly, _fRetargeted, replansOut)) return false;", StringComparison.Ordinal);
            Program.Check(iTry > 0 && iTry < iRet && fc.Contains("bool ok0 = FleePlan(server, player, sense, chaser, now, true, false, out string why0, false, true);"),
                "dead end wiring: FleeReplan tries the open tile away (wide) once before ① — the mirror of the re-target");
        }
        // ---- 재확인 G1: reached, the skill restarted (an outside stop), the next plan still neither goes toward nor past the retreat point
        {
            var ep = new CombatEpisode(); ep.Take(4, 9, 0f, 0f, 0f); ep.BeginFlight(0f, 0f, 0f);
            ep.HasRetreat = true; ep.RetreatTile = (-10, 0); ep.RetreatDone = true;   // the body reached it with the chaser still on
            bool restartNew = ep.BeginFlight(5f, 0f, 0f);   // the restarted skill: the same flight
            Func<int, int, bool> plus = (x, y) => y == 0 && x >= -10 && x <= 0 || x == 0 && y >= 0 && y <= 10;
            var way = new List<(int x, int y)>(); for (int k = 1; k <= 10; k++) way.Add((-k, 0));
            CombatFlightIn Body(CombatEpisode e) { var fi = In((0, 0), 3f, 0f, 2.0f, plus); fi.HasRetreat = true; fi.RetreatTile = (-10, 0); fi.RetreatLabel = "코어 스폰 받침 옆"; fi.RetreatWay = way;
                fi.AwayOnly = e.RetreatDone; fi.HasAvoid = e.RetreatDone; fi.AvoidTile = e.RetreatTile; return fi; }   // as FleePlan builds it (awayOnly || done, avoid = the flight's tile)
            var after = AICombatFlee.PlanFlight(Body(ep), P);
            var fresh = AICombatFlee.PlanFlight(Body(new CombatEpisode()), P);   // what a skill-local flag gave after the restart
            Program.Check(!restartNew && ep.RetreatDone && ep.HasRetreat && ep.RetreatTile == (-10, 0) && after.Ok && after.Kind == CombatFlightKind.Away && after.Dest.x == 0 && after.Dest.y > 3 && fresh.Kind == CombatFlightKind.Retreat,
                $"G1: reached, restarted — the flight keeps 'reached' (episode), the next plan is an open tile away off the base side {after.Kind} {after.Dest} (a fresh flag would give {fresh.Kind})");
            ep.EndFlight(CombatFlightEnd.Escaped); bool newFlight = ep.BeginFlight(9f, 0f, 0f);
            Program.Check(newFlight && !ep.RetreatDone && !ep.HasRetreat, "G1: a NEW flight starts with the retreat point not reached");
            string fc = Code(Src("AICombatScriptSkill.Flee.cs"));
            Program.Check(fc.Contains("private bool _fRetreatDone { get => FEp.RetreatDone; set => FEp.RetreatDone = value; }") && fc.Contains("private (int x, int y) _fRetreatTile { get => FEp.RetreatTile; set => FEp.RetreatTile = value; }") && !fc.Contains("_fRetreatDone = false;"),
                "G1 wiring: the three live on the episode (cleared by BeginFlight only), the skill does not reset them at a restart");
        }
    }

    // 1st bundle Item A: TryAway/TryEmergencyGap visited & anchor-dir scoring with start/MinGain pre-exclusion,
    // IsOppositeDetour, 3-tier anchor wiring, and read-only CombatFleeStatus contract.
    public static void RunBundle1Flee()
    {
        var P = new CombatScriptParams();
        // 1. Start tile (visited=+0.75) and sub-MinGain candidates are pre-excluded before scoring
        {
            Func<int, int, bool> step1 = (x, y) => y == 0 && (x == 0 || x == -1);
            var fi = In((0, 0), 3f, 0f, 2.0f, step1);
            fi.AwayOnly = true;
            fi.Visited = (x, y) => x == 0 && y == 0; // start tile visited, (-1,0) unvisited
            var r = AICombatFlee.PlanFlight(fi, P);
            Program.Check(r.Ok && r.Kind == CombatFlightKind.Away && r.Dest == (-1, 0),
                $"B1-A TryAway start pre-exclude: visited start (0,0) does not beat unvisited 1-step (-1,0): ok={r.Ok} dest={r.Dest}");

            // Sub-MinGain tile (+0.75 visited, +0.6 anchor dir) cannot beat a valid gain > MinGain tile
            Func<int, int, bool> fork = (x, y) => (x == 0 && y == 0) || (x == 0 && y == 1) || (x == -1 && y == 0);
            var fi2 = In((0, 0), 3f, 0f, 2.0f, fork);
            fi2.AwayOnly = true;
            fi2.Visited = (x, y) => x == 0 && y == 1;
            fi2.HasAnchorDir = true; fi2.AnchorDirX = 0f; fi2.AnchorDirY = 1f;
            var r2 = AICombatFlee.PlanFlight(fi2, P);
            Program.Check(r2.Ok && r2.Dest == (-1, 0),
                $"B1-A TryAway MinGain pre-exclude: (0,1) gain 0.16 <= MinGain does not beat (-1,0) gain 1.0: ok={r2.Ok} dest={r2.Dest}");
        }
        // 2. Equal-distance symmetric fork: visited tiles and anchor direction break ties cleanly without breaking hard safety
        {
            Func<int, int, bool> sym = (x, y) => x == 0 && y >= -5 && y <= 5;
            var fi = In((0, 0), 3f, 0f, 2.0f, sym);
            fi.AwayOnly = true;
            fi.Visited = (x, y) => y > 0;
            var rVis = AICombatFlee.PlanFlight(fi, P);
            Program.Check(rVis.Ok && rVis.Dest.y > 0, $"B1-A TryAway visited bias: prefers visited north ({rVis.Dest}) over unvisited south");

            var fiDir = In((0, 0), 3f, 0f, 2.0f, sym);
            fiDir.AwayOnly = true;
            fiDir.HasAnchorDir = true; fiDir.AnchorDirX = 0f; fiDir.AnchorDirY = -1f;
            var rDir = AICombatFlee.PlanFlight(fiDir, P);
            Program.Check(rDir.Ok && rDir.Dest.y < 0, $"B1-A TryAway anchor dir bias: prefers south anchor dir ({rDir.Dest})");

            // Hard safety filter (Hazard pass 1) still beats visited + anchor dir bonus
            var fiHaz = In((0, 0), 3f, 0f, 2.0f, sym);
            fiHaz.AwayOnly = true;
            fiHaz.Visited = (x, y) => y > 0;
            fiHaz.HasAnchorDir = true; fiHaz.AnchorDirX = 0f; fiHaz.AnchorDirY = 1f;
            fiHaz.Hazard = (x, y) => y > 0;
            var rHaz = AICombatFlee.PlanFlight(fiHaz, P);
            Program.Check(rHaz.Ok && !rHaz.ThroughHazard && rHaz.Dest.y < 0,
                $"B1-A TryAway safety dominance: safe unvisited south ({rHaz.Dest}) beats hazardous visited north");
        }
        // 3. TryEmergencyGap (actually reached when strict TryAway fails) respects visited + anchor direction tie-break when minClear is equal
        {
            // Two foes at (0, -2.6) and (0, 2.6) with r=3.8: step (±1,0) gains 0.1857 < AwayStepMin(0.2) inside zone, so strict TryAway fails and TryEmergencyGap runs.
            Func<int, int, bool> cross = (x, y) => (y == 0 && x >= -5 && x <= 5) || (Math.Abs(x) == 4 && y >= -1 && y <= 1);
            var foes = new List<KeepAwayFoe> { new KeepAwayFoe(0f, -2.6f, 3.8f), new KeepAwayFoe(0f, 2.6f, 3.8f) };
            var fiWest = new CombatFlightIn
            {
                Start = (0, 0), MeX = 0f, MeY = 0f, Foes = foes, Open = cross,
                ChaserDist = 2.6f, ChaserZone = 3.8f, AwayOnly = true,
                Visited = (x, y) => x < 0,
                HasAnchorDir = true, AnchorDirX = -1f, AnchorDirY = 0f,
            };
            var rWest = AICombatFlee.PlanFlight(fiWest, P);
            var fiEast = fiWest;
            fiEast.Visited = (x, y) => x > 0;
            fiEast.AnchorDirX = 1f;
            var rEast = AICombatFlee.PlanFlight(fiEast, P);
            Program.Check(rWest.Ok && rWest.Label == "비상 틈새 탈출로" && rWest.FollowWay && rWest.Dest.x < 0
                && rEast.Ok && rEast.Label == "비상 틈새 탈출로" && rEast.FollowWay && rEast.Dest.x > 0,
                $"B1-A TryEmergencyGap real tie-break: west={rWest.Label}/{rWest.FollowWay}/{rWest.Dest}, east={rEast.Label}/{rEast.FollowWay}/{rEast.Dest}");
        }
        // 4. IsOppositeDetour pure judgment
        {
            Program.Check(!AICombatFlee.IsOppositeDetour(false, 1f, 0f, 0f, 0f, -5, 0)
                && !AICombatFlee.IsOppositeDetour(true, 1f, 0f, 0f, 0f, 0, 0)
                && !AICombatFlee.IsOppositeDetour(true, 1f, 0f, 0f, 0f, 5, 0)
                && !AICombatFlee.IsOppositeDetour(true, 1f, 0f, 0f, 0f, 0, 5)
                && AICombatFlee.IsOppositeDetour(true, 1f, 0f, 0f, 0f, -5, 0)
                && AICombatFlee.IsOppositeDetour(true, 1f, 0f, 0f, 0f, -2, 3),
                "B1-A IsOppositeDetour: fires strictly when HasLlmGoalDir, move >= 0.5, and dot < -0.25");
        }
        // 5. CombatEpisode anchor/detour flags reset on BeginFlight
        {
            var ep = new CombatEpisode();
            ep.Take(1, 10, 0f, 0f, 0f);
            ep.BeginFlight(1f, 0f, 0f, CombatFleeCause.Boss, "Boss");
            ep.RetreatAnchorKind = CombatFleeAnchorKind.BossEntry;
            ep.RetreatAnchorIsBase = false;
            ep.BossEntryReached = true;
            ep.LlmGoalReached = true;
            ep.OppositeDetourReported = true;
            ep.EndFlight(CombatFlightEnd.Escaped);
            ep.BeginFlight(5f, 0f, 0f, CombatFleeCause.Health, "Mob");
            Program.Check(ep.RetreatAnchorKind == CombatFleeAnchorKind.None && !ep.RetreatAnchorIsBase && !ep.BossEntryReached && !ep.LlmGoalReached && !ep.OppositeDetourReported,
                "B1-A CombatEpisode: BeginFlight resets all anchor and opposite-detour flags");
        }
        // 6. Wiring checks across AITravel, AIWFields, AICombatScriptSkill.Flee, AIBrain.CombatScript
        {
            string tv = Code(Src("AITravel.cs"));
            string wf = Src("Core/AIWFields.cs");
            string fc = Code(Src("AICombatScriptSkill.Flee.cs"));
            string cb = Code(Src("AIBrain.CombatScript.cs"));
            int iBossEx = fc.IndexOf("if (pr.Kind == \"boss\") return false;", StringComparison.Ordinal);
            int iHasTile = fc.IndexOf("if (pr.HasTile)", StringComparison.Ordinal);
            Program.Check(tv.Contains("internal static void NoteVisited(int2 tile)") && tv.Contains("internal static bool HasVisited(int x, int y)")
                && tv.Contains("s.Visited.Clear(); s.VisitedOrder.Clear(); s.HasLastVisitedTile = false;"),
                "B1-A AITravel wiring: NoteVisited/HasVisited and world-switch clear");
            Program.Check(wf.Contains("AITravel.State.Visited\\tX\\t") && wf.Contains("AITravel.State.VisitedOrder\\tX\\t")
                && wf.Contains("AITravel.State.HasLastVisitedTile\\tX\\t") && wf.Contains("AITravel.State.LastVisitedTile\\tX\\t")
                && wf.Contains("CombatScriptSkill._planNoHazardFallback\\tX\\t") && wf.Contains("CombatScriptSkill._planBossFlee\\tX\\t")
                && wf.Contains("CombatScriptSkill._planRetreatToEnd\\tX\\t") && wf.Contains("CombatScriptSkill._planRespawnEvacuate\\tX\\t"),
                "B1-A AIWFields wiring: all 4 AITravel.State and 4 CombatScriptSkill [ThreadStatic] fields registered");
            Program.Check(iBossEx > 0 && iHasTile > iBossEx && fc.Contains("new int2(pr.X, pr.Y)")
                && fc.Contains("AICombatBossRead.TryGetBossEntryTile(out entry)")
                && fc.Contains("bool allowHomePath = cand.IsBase || (math.max(math.abs(rp.x - me.x), math.abs(rp.y - me.y)) <= 48 && AITravel.KnownWalkable(rp));")
                && fc.Contains("if (plan.HasRetreat && !_fRetreatDone) { _fHasRetreat = true; _fRetreatTile = plan.RetreatTile; }")
                && fc.Contains("if (FEp.RetreatAnchorIsBase)") && fc.Contains("FEp.BossEntryReached = true;") && fc.Contains("FEp.LlmGoalReached = true;")
                && fc.Contains("if (plan.EmergencyOppositeDetour && ep != null && !ep.OppositeDetourReported)")
                && fc.Contains("AIBrain.ReportCombatUpper(server, player, $\"도주 중 목표({goalLbl}) 방향이 막혀 반대쪽({plan.Dest.x},{plan.Dest.y})으로 비상 우회 중\", immediate: false);"),
                "B1-A Flee wiring: 3-tier anchor chain, boss excluded before HasTile, Near-slot guard, non-base arrival advance, once-per-flight opposite detour report");
            int iRo = cb.IndexOf("public static bool TryGetActiveFleeStatusForAgent(", StringComparison.Ordinal);
            int iRoEnd = iRo > 0 ? cb.IndexOf("\n    }", iRo, StringComparison.Ordinal) : -1;
            string roBody = iRo > 0 && iRoEnd > iRo ? cb.Substring(iRo, iRoEnd - iRo) : "";
            Program.Check(cb.Contains("AITravel.NoteVisited(AIBody.TileOf(sense.Me));")
                && cb.Contains("public static bool TryGetActiveFleeStatus(out CombatFleeStatus status)")
                && roBody.Contains("AIAgent.Find(agentId)") && roBody.Contains("AICombatChoices.TryPeekForAgent(agent, out bool on, out int fightN)")
                && roBody.Contains("_cbRuns.TryGetValue(agentId, out var r)") && roBody.Contains("UnityEngine.Time.realtimeSinceStartup")
                && !roBody.Contains("_cbRuns[") && !roBody.Contains("_cbRuns.Remove") && !roBody.Contains("CbRun"),
                "B1-A CombatScript wiring: NoteVisited and read-only TryGetActiveFleeStatus* (render-writes 0, realtimeSinceStartup)");
            // Gate 2 regressions: RespawnEvacuate first-plan scope + Base retarget, active-flight-only ep isolation, status update before pass-by/RangedWalk, Pending & PreferRetreat preservation
            int iUpd = fc.IndexOf("UpdateFleeStatusNow(now);", fc.IndexOf("private BodyInput Flee(", StringComparison.Ordinal), StringComparison.Ordinal);
            int iPass = fc.IndexOf("if (bossPassBy && now - _fStartAt < limit)", StringComparison.Ordinal);
            Program.Check(cb.Contains("CombatScriptSkill.SetPlanRespawnEvacuate(true)") && cb.Contains("CombatScriptSkill.SetPlanRespawnEvacuate(prevRespawn)")
                && fc.Contains("if (_planRespawnEvacuate)\n        {\n            if (!awayOnly)")
                && fc.Contains("var ep = rawEp != null && rawEp.FlightOn && rawEp.FightN == fightN ? rawEp : null;")
                && iUpd > 0 && iPass > iUpd
                && fc.Contains("r.AnchorTile = chosenAnchor.Kind != CombatFleeAnchorKind.None")
                && fc.Contains("if (!retreatPlanned && _fPending) why = rwhy;")
                && fc.Contains("if (_fPending) return false;")
                && fc.Contains("fi.PreferRetreat = true;"),
                "B1-A Gate 2 wiring: respawn scope+retarget, active-flight ep isolation, status refresh before pass-by/RangedWalk, AnchorTile, Pending & fallback PreferRetreat");
        }

        {
            bool Entry(params (float x, float y, bool boss)[] foes)
                => AICombatFlee.IsBossEntryAnchorUsable(-9, 0, 0, 0, foes);
            Program.Check(Entry((8, 0, false)) && Entry((3, 0, false), (-3, 0, false))
                && !Entry((3, 0, false), (-3, 0, false), (0, 3, false)) && !Entry((5, 0, true))
                && !Entry((6, 0, true)) && Entry((6.1f, 0, true)),
                "B1-B Boss entry rejects a boss within six tiles or three nearby adds");

            var fork = In((0, 0), 0, 3, 2f, Corridor(-3, 3));
            fork.AwayOnly = true;
            fork.HasAnchorDir = true; fork.AnchorDirX = 1f;
            foreach (float y in new[] { -4.2f, -4f, 4f, 4.2f }) fork.Foes.Add(new KeepAwayFoe(6, y, 1f));
            var normal = AICombatFlee.PlanFlight(fork, P);
            bool noPenalty = AICombatFlee.DirectionalCrowdPenalty(in fork, 3, 0) == 0f;
            fork.BossContext = true;
            var retreat = AICombatFlee.PlanFlight(fork, P);
            Program.Check(noPenalty && normal.Ok && normal.Dest.x > 0 && retreat.Ok && retreat.Dest.x < 0
                && AICombatFlee.DirectionalCrowdPenalty(in fork, 3, 0) > AICombatFlee.DirectionalCrowdPenalty(in fork, -3, 0),
                $"B1-B East crowd affects only boss flight, normal={normal.Dest}, retreat={retreat.Dest}");

            var gap = new CombatFlightIn
            {
                Start = (0, 0), BossContext = true, AwayOnly = true, ChaserDist = 2.6f, ChaserZone = 3.8f,
                Foes = new List<KeepAwayFoe> { new KeepAwayFoe(0, -2.6f, 3.8f), new KeepAwayFoe(0, 2.6f, 3.8f) },
                Open = (x, y) => (y == 0 && Math.Abs(x) <= 5) || (Math.Abs(x) == 4 && Math.Abs(y) <= 1),
                HasAnchorDir = true, AnchorDirX = -1f, AnchorDirWeight = AICombatFlee.BossEntryAnchorDirWeight,
                Visited = (x, y) => x > 0,
            };
            var west = AICombatFlee.PlanFlight(gap, P);
            gap.AnchorDirX = 1f;
            var east = AICombatFlee.PlanFlight(gap, P);
            var chain = new (float minClear, float score, List<(int x, int y)> way)[]
            {
                (2.6f, -6f, null), (2.3f, 0f, null), (2.0f, 3f, null), (1.7f, 6f, null),
            };
            bool stable = AICombatFlee.PickEmergencyGap(true, chain) == 1
                && AICombatFlee.PickEmergencyGap(false, chain) == 3;
            Array.Reverse(chain);
            stable &= AICombatFlee.PickEmergencyGap(true, chain) == 2;
            var pair = new[] { chain[0], chain[3] };
            Program.Check(stable && AICombatFlee.PickEmergencyGap(true, pair) == 1
                && AICombatFlee.PickEmergencyGap(false, pair) == 0
                && gap.AnchorDirWeight == 1.4f && west.Ok && west.FollowWay && west.Dest.x < 0
                && east.Ok && east.FollowWay && east.Dest.x > 0,
                $"B1-B Emergency clearance dominates score, equal gaps favor entry ({west.Dest}, {east.Dest})");
        }

        // 7. 1229-S7(b): BossFleeRetryGap, boss-only 2-tile move reset, CheckBossBlockedReport 3s floor, TryBossStagedStepFallback, and blocking-add counter safety
        {
            var cp = CombatScriptParams.Default;
            // Boss retry gap 0.5 -> 1.0 -> 2.0 -> 2.0 while general stays 1 -> 2 -> 4 -> 4
            bool gapsOk = Math.Abs(AICombatScript.BossFleeRetryGap(0, cp) - 0.5f) < 1e-4f
                && Math.Abs(AICombatScript.BossFleeRetryGap(1, cp) - 1.0f) < 1e-4f
                && Math.Abs(AICombatScript.BossFleeRetryGap(2, cp) - 2.0f) < 1e-4f
                && Math.Abs(AICombatScript.BossFleeRetryGap(5, cp) - 2.0f) < 1e-4f
                && Math.Abs(AICombatScript.FleeRetryGap(0, cp) - 1.0f) < 1e-4f
                && Math.Abs(AICombatScript.FleeRetryGap(1, cp) - 2.0f) < 1e-4f
                && Math.Abs(AICombatScript.FleeRetryGap(2, cp) - 4.0f) < 1e-4f;
            var stBoss = new CombatScriptState(11u) { BossFlee = true, FleeRetryHasProbe = true, FleeRetryProbeX = 0f, FleeRetryProbeY = 0f };
            var stNorm = new CombatScriptState(12u) { BossFlee = false, FleeRetryHasProbe = true, FleeRetryProbeX = 0f, FleeRetryProbeY = 0f };
            bool moveResetOk = !AICombatScript.ShouldResetFleeRetryOnMove(stBoss, 1.5f, 0f, cp)
                && AICombatScript.ShouldResetFleeRetryOnMove(stBoss, 2.0f, 0f, cp)
                && !AICombatScript.ShouldResetFleeRetryOnMove(stNorm, 5.0f, 0f, cp);
            Program.Check(gapsOk && moveResetOk,
                $"S7B-1 BossFleeRetryGap & boss-only 2-tile move reset: gapsOk={gapsOk}, moveResetOk={moveResetOk}");

            // TryBossStagedStepFallback: surrounded in boss arena room (enclosed 9x9 box so RequireExit strict routes fail, but staged separation succeeds)
            Func<int, int, bool> boxRoom = (x, y) => x >= -4 && x <= 4 && y >= -4 && y <= 4;
            var foesSurround = new List<KeepAwayFoe>
            {
                new KeepAwayFoe(-2.2f, 0f, 3.2f, false),
                new KeepAwayFoe(0f, 2.5f, 2.6f, false),
            };
            var fiStaged = new CombatFlightIn
            {
                Start = (0, 0), MeX = 0f, MeY = 0f,
                Foes = foesSurround, Open = boxRoom,
                RequireExit = true, AllowStagedFallback = true,
                HasBossPos = true, BossX = -2.2f, BossY = 0f,
            };
            var planStaged = AICombatFlee.PlanFlight(fiStaged, cp);
            int destOpenNbrs = 0;
            if (planStaged.Ok)
            {
                foreach (var d in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    if (boxRoom(planStaged.Dest.x + d.Item1, planStaged.Dest.y + d.Item2)) destOpenNbrs++;
            }
            bool stagedOk = planStaged.Ok && planStaged.StagedFallback && planStaged.FollowWay && !planStaged.Final
                && planStaged.Way != null && planStaged.Way.Count >= 2
                && AICombatFlee.ValidateEmergencyWay(planStaged.Way, 1, foesSurround)
                && destOpenNbrs >= 2
                && planStaged.Dest.x >= 1; // moves away from boss at (-2.2, 0), not toward it

            // Ping-pong guard blocks returning to LastStagedFrom within 1.5 tiles when not fully clear (< 4.0)
            var foesTight = new List<KeepAwayFoe> { new KeepAwayFoe(0f, 3.0f, 3.5f, false) };
            Func<int, int, bool> corridor = (x, y) => (y == 0 && x >= -2 && x <= 2) || (x == -2 && y == -1) || (x == 2 && y == -1);
            var fiNoPingPong = new CombatFlightIn
            {
                Start = (0, 0), MeX = 0f, MeY = 0f,
                Foes = foesTight, Open = corridor,
                RequireExit = true, AllowStagedFallback = true,
                HasBossPos = true, BossX = 0f, BossY = 3.0f,
                HasAnchorDir = true, AnchorDirX = 1f, AnchorDirY = 0f,
            };
            var planNoPingPong = AICombatFlee.PlanFlight(fiNoPingPong, cp);
            var fiPingPong = fiNoPingPong;
            fiPingPong.HasLastStagedFrom = true; fiPingPong.LastStagedFromX = 2; fiPingPong.LastStagedFromY = 0;
            var planPingPong = AICombatFlee.PlanFlight(fiPingPong, cp);
            bool pingPongBlocked = planNoPingPong.Ok && planNoPingPong.Dest.x == 2 && planNoPingPong.Dest.y == 0
                && planPingPong.Ok && planPingPong.Dest.x == -2 && planPingPong.Dest.y == 0;

            // Completely boxed in (all neighbors walled) -> Ok == false
            var fiBoxed = new CombatFlightIn
            {
                Start = (0, 0), MeX = 0f, MeY = 0f,
                Foes = foesSurround, Open = (x, y) => x == 0 && y == 0,
                RequireExit = true, AllowStagedFallback = true,
                HasBossPos = true, BossX = -2.2f, BossY = 0f,
            };
            var planBoxed = AICombatFlee.PlanFlight(fiBoxed, cp);
            Program.Check(stagedOk && pingPongBlocked && !planBoxed.Ok,
                $"S7B-2 TryBossStagedStepFallback: stagedOk={stagedOk} (dest=({planStaged.Dest.x},{planStaged.Dest.y}), nbrs={destOpenNbrs}), pingPongBlocked={pingPongBlocked}, boxedOk={planBoxed.Ok}");

            // GuardApproachScene real production checks: IsBossFleeBlockingMeleeAdd geometry, BossFleeManyActive hysteresis, boss Unknown+NoTarget
            GuardApproachScene.AIBrain.ResetAll();
            var gWorld = new GuardApproachScene.Unity.Entities.World();
            var gPlayer = new GuardApproachScene.Unity.Entities.Entity { Index = 1 };
            var gSt = new CombatScriptState(13u);
            gSt.BeginFight(1, 0f);
            gSt.BossFlee = true; gSt.FleeRetry = true; gSt.MeleeSlot = 0; gSt.Category = CombatFightCategory.Boss;
            var gSkill = new GuardApproachScene.CombatScriptSkill(gSt);
            var gSense = new GuardApproachScene.AICombatSense.Reads { Me = new Unity.Mathematics.float3(0f, 0f, 0f), Hp = 100 };
            var bossFoe = new GuardApproachScene.AICombatSense.Foe { E = new GuardApproachScene.Unity.Entities.Entity { Index = 10 }, Name = "Boss", Pos = new Unity.Mathematics.float3(-3f, 0f, 0f), Dist = 3f, Hp = 500, TargetsMe = true, Kind = new GuardApproachScene.AICombatSense.KindInfo { Boss = true, Melee = true } };
            var addContact = new GuardApproachScene.AICombatSense.Foe { E = new GuardApproachScene.Unity.Entities.Entity { Index = 11 }, Name = "AddC", Pos = new Unity.Mathematics.float3(-2f, 0f, 0f), Dist = 2.0f, Hp = 50, TargetsMe = true, Kind = new GuardApproachScene.AICombatSense.KindInfo { Boss = false, Melee = true } };
            var addFront = new GuardApproachScene.AICombatSense.Foe { E = new GuardApproachScene.Unity.Entities.Entity { Index = 12 }, Name = "AddF", Pos = new Unity.Mathematics.float3(4f, 0f, 0f), Dist = 4.0f, Hp = 50, TargetsMe = true, Kind = new GuardApproachScene.AICombatSense.KindInfo { Boss = false, Melee = true } };
            var addRear = new GuardApproachScene.AICombatSense.Foe { E = new GuardApproachScene.Unity.Entities.Entity { Index = 13 }, Name = "AddR", Pos = new Unity.Mathematics.float3(-4f, 0f, 0f), Dist = 4.0f, Hp = 50, TargetsMe = true, Kind = new GuardApproachScene.AICombatSense.KindInfo { Boss = false, Melee = true } };
            gSense.Foes.Add(bossFoe); gSense.Foes.Add(addContact); gSense.Foes.Add(addFront); gSense.Foes.Add(addRear);
            var escDir = new Unity.Mathematics.float2(1f, 0f);
            bool geomOk = !gSkill.EvalBossFleeBlockingAdd(bossFoe, gSense, escDir, true, cp)
                && gSkill.EvalBossFleeBlockingAdd(addContact, gSense, escDir, true, cp)
                && gSkill.EvalBossFleeBlockingAdd(addFront, gSense, escDir, true, cp)
                && !gSkill.EvalBossFleeBlockingAdd(addRear, gSense, escDir, true, cp);
            bool manyEntered = gSkill.RunManyShiftSeen(gWorld, gPlayer, gSense, bossFoe, 10f);
            gSkill.RunManyFightDirect(gWorld, gPlayer, 10f, gSense, bossFoe);
            bool bossNoTarget = false, frontTargetable = false, rearNoTarget = false;
            foreach (var mt in gSkill.ManyThreatList)
            {
                if (mt.Id == 10) bossNoTarget = mt.Kind == ManyKind.Melee && mt.NoTarget;
                if (mt.Id == 12) frontTargetable = !mt.NoTarget;
                if (mt.Id == 13) rearNoTarget = mt.NoTarget;
            }
            // Hysteresis: add moves to 4.5 tiles (< 3 + 2 = 5.0) while boss far -> stays in ManyFight during 2s hold
            addContact.Dist = 4.5f; addFront.Dist = 8.0f; addRear.Dist = 8.0f; bossFoe.Dist = 25f;
            bool manyHeldHyst = gSkill.RunManyShiftSeen(gWorld, gPlayer, gSense, bossFoe, 11.0f);
            bool manyExitedAfterHold = !gSkill.RunManyShiftSeen(gWorld, gPlayer, gSense, bossFoe, 12.5f);

            string sk = Code(Src("AICombatScriptSkill.cs")), mn = Code(Src("AICombatScriptSkill.Many.cs")), fl = Code(Src("AICombatScriptSkill.Flee.cs"));
            bool s7bWiring = sk.Contains("if (!(_st.BossFleeRetryFails >= 2 && elapsed >= CombatScriptParams.Default.BossBlockedMinElapsedSeconds) && elapsed < 30f) return;")
                && sk.Contains("if (_st.BossFlee && target != null && target.Kind != null && target.Kind.Boss) bi.primary = false;")
                && mn.Contains("allowBossFleeCounter: allowBossFleeCounterNow")
                && mn.Contains("NoStrike = _st.HoldNoStrike || (_st.FleeRetry && !allowBossFleeCounter) || _st.FleePending(now),")
                && mn.Contains("if (_st.BossFlee && tf != null && tf.Kind != null && tf.Kind.Boss) bi.primary = false;")
                && fl.Contains("bool replanAwayOnly = _fStagedFallback ? false : _fAway;");
            Program.Check(geomOk && manyEntered && bossNoTarget && frontTargetable && rearNoTarget && manyHeldHyst && manyExitedAfterHold && s7bWiring,
                $"S7B-3 boss FleeRetry ManyFight & counter guards: geom={geomOk}, enter={manyEntered}, bossNoT={bossNoTarget}, frontOk={frontTargetable}, rearNoT={rearNoTarget}, hyst={manyHeldHyst}, exit={manyExitedAfterHold}, wire={s7bWiring}");

            // S7B-4: Gate 2 boss FleeRetry safety checks
            // (1) Melee boss keeps ManyKind.Melee + NoTarget for tell dodge; non-melee boss stays ManyKind.Unknown + NoTarget
            var bossNonMelee = new GuardApproachScene.AICombatSense.Foe { E = new GuardApproachScene.Unity.Entities.Entity { Index = 14 }, Name = "RangeBoss", Pos = new Unity.Mathematics.float3(0f, 0f, -4f), Dist = 4f, Hp = 500, TargetsMe = true, Kind = new GuardApproachScene.AICombatSense.KindInfo { Boss = true, Melee = false, Range = true } };
            var gSense2 = new GuardApproachScene.AICombatSense.Reads { Me = new Unity.Mathematics.float3(0f, 0f, 0f), Hp = 100 };
            gSense2.Foes.Add(bossNonMelee);
            gSense2.Foes.Add(new GuardApproachScene.AICombatSense.Foe { E = new GuardApproachScene.Unity.Entities.Entity { Index = 15 }, Name = "AddNear", Pos = new Unity.Mathematics.float3(2f, 0f, 0f), Dist = 2f, Hp = 50, TargetsMe = true, Kind = new GuardApproachScene.AICombatSense.KindInfo { Boss = false, Melee = true } });
            var gSkill2 = new GuardApproachScene.CombatScriptSkill(gSt);
            gSkill2.RunManyFightDirect(gWorld, gPlayer, 15f, gSense2, bossNonMelee);
            bool nonMeleeUnknown = false;
            foreach (var mt in gSkill2.ManyThreatList)
                if (mt.Id == 14) nonMeleeUnknown = mt.Kind == ManyKind.Unknown && mt.NoTarget;

            var mg = new CombatGround(7);
            mg.Build(0f, 0f, 10f, (x, y) => CombatGround.Open);
            var bossMeleeThreat = new ManyThreat
            {
                Id = 10, Name = "ShamanBoss", Kind = ManyKind.Melee, NoTarget = true, TargetsMe = true,
                X = -3f, Y = 0f, Dist = 3f, Hp = 500, HitsLeft = 50, LineOpen = true,
                Zone = 4f, Danger = 4f, Band = 5f, Chase = 3f,
                Hazard = true, HitIn = 0.4f, HitInConfirmed = true, StrikeIn = 0.54f,
                PreferX = 1f, PreferY = 0f, Need = 1.5f, AreaX = -3f, AreaY = 0f, AreaR = 4f,
                ShotGateOk = false, MeleeQuiet = false,
            };
            var addThreat = new ManyThreat
            {
                Id = 12, Name = "AddF", Kind = ManyKind.Melee, NoTarget = false, TargetsMe = true,
                X = 4f, Y = 0f, Dist = 4f, Hp = 40, HitsLeft = 2, LineOpen = true,
                Zone = 2f, Danger = 2f, Band = 3f, Chase = 3f,
                Hazard = false, HitIn = 99f, ShotGateOk = true, MeleeQuiet = true, StrikeOpen = true,
            };
            var mfDodge = AICombatMany.Frame(new ManyFrameIn
            {
                Now = 10f, MeX = 0f, MeY = 0f, WalkEff = 5.5f, DodgeWalk = 5.5f,
                T = new[] { bossMeleeThreat, addThreat }, G = mg,
                CanShoot = true, ShootMax = 10f, InMelee = false, HasMelee = true, ArmOk = true,
            }, new ManyMemory(), cp);
            bool meleeBossDodged = mfDodge.Mode == ManyMode.Dodge && mfDodge.Dodging && mfDodge.DodgeBy == 0 && mfDodge.TargetId != 10 && !mfDodge.Shoot;

            var bossCalm = bossMeleeThreat;
            bossCalm.Hazard = false; bossCalm.HitIn = 99f; bossCalm.StrikeIn = 0f; bossCalm.ShotGateOk = true; bossCalm.MeleeQuiet = true;
            var mfBossOnly = AICombatMany.Frame(new ManyFrameIn
            {
                Now = 10f, MeX = 0f, MeY = 0f, WalkEff = 5.5f, DodgeWalk = 5.5f,
                T = new[] { bossCalm }, G = mg,
                CanShoot = true, ShootMax = 10f, InMelee = false, HasMelee = true, ArmOk = true,
            }, new ManyMemory(), cp);
            bool bossNeverTargeted = mfBossOnly.TargetId == -1 && !mfBossOnly.Shoot;

            // (2) Boss body LOS block on ranged add counter
            bool losBlocked = AICombatBoss.IsBlockedByBossBody(0f, 0f, 6f, 0f, 3f, 0f, 1.5f);
            bool losBehindClear = !AICombatBoss.IsBlockedByBossBody(0f, 0f, 6f, 0f, -3f, 0f, 1.5f);
            bool losSideClear = !AICombatBoss.IsBlockedByBossBody(0f, 0f, 6f, 0f, 3f, 4f, 1.5f);
            var gSenseLos = new GuardApproachScene.AICombatSense.Reads { Me = new Unity.Mathematics.float3(0f, 0f, 0f), Hp = 100 };
            var bossMid = new GuardApproachScene.AICombatSense.Foe { E = new GuardApproachScene.Unity.Entities.Entity { Index = 20 }, Name = "Boss", Pos = new Unity.Mathematics.float3(3f, 0f, 0f), Dist = 3f, Zone = 3f, Hp = 500, Kind = new GuardApproachScene.AICombatSense.KindInfo { Boss = true, Melee = true } };
            var addBehindBoss = new GuardApproachScene.AICombatSense.Foe { E = new GuardApproachScene.Unity.Entities.Entity { Index = 21 }, Name = "AddBehind", Pos = new Unity.Mathematics.float3(6f, 0f, 0f), Dist = 6f, Hp = 40, Kind = new GuardApproachScene.AICombatSense.KindInfo { Boss = false, Melee = true } };
            var addClearSide = new GuardApproachScene.AICombatSense.Foe { E = new GuardApproachScene.Unity.Entities.Entity { Index = 22 }, Name = "AddSide", Pos = new Unity.Mathematics.float3(0f, 0f, 6f), Dist = 6f, Hp = 40, Kind = new GuardApproachScene.AICombatSense.KindInfo { Boss = false, Melee = true } };
            gSenseLos.Foes.Add(bossMid); gSenseLos.Foes.Add(addBehindBoss); gSenseLos.Foes.Add(addClearSide);
            bool sceneLos = gSkill2.EvalBossBlocksLine(gSenseLos, addBehindBoss) && !gSkill2.EvalBossBlocksLine(gSenseLos, addClearSide);
            bool losWiring = mn.Contains("if (bossFleeRetry && bi.primary && tf != null && ((hasFreshLine && freshLine.EnemyBetween) || BossBlocksLineToTarget(sense, tf))) bi.primary = false;");

            // (3) Leading FleeRetryGo success closes ManyFight cleanly + GuardApproachScene ManyEnd resets _mStarted
            bool manyEndBeforeFlee = sk.Contains("if (_st.BossFlee && _st.FleeRetry && !_st.FleePending(now) && FleeRetryGo(server, player, sense, target, now))")
                && sk.Contains("if (_mStarted) ManyEnd(now, \"flee\");");
            bool startedBeforeEnd = gSkill2.ManyStarted;
            gSkill2.CallManyEnd(16f, "flee");
            bool clearedAfterEnd = !gSkill2.ManyStarted;

            // (4) BossFleePathFails resets on BeginFight/EscapeEnd and counts only real requireExit path failures
            var stPath = new CombatScriptState(19u);
            stPath.BossFleePathFails = 3;
            stPath.BeginFight(1, 0f);
            bool pathResetBegin = stPath.BossFleePathFails == 0;
            stPath.BossFleePathFails = 2;
            stPath.EscapeEnd(5f);
            bool pathResetEscape = stPath.BossFleePathFails == 0;
            bool pathFailsWire = sk.Contains("bool allowStaged = _st.BossFlee && _st.BossFleePathFails >= 1;")
                && sk.Contains("if (pathFailed) _st.BossFleePathFails++;")
                && sk.Contains("_st.BossFleePathFails = 0;");

            Program.Check(nonMeleeUnknown && meleeBossDodged && bossNeverTargeted
                && losBlocked && losBehindClear && losSideClear && sceneLos && losWiring
                && manyEndBeforeFlee && startedBeforeEnd && clearedAfterEnd
                && pathResetBegin && pathResetEscape && pathFailsWire,
                $"S7B-4 Gate 2 boss FleeRetry fixes: nonMeleeUnk={nonMeleeUnknown}, meleeDodge={meleeBossDodged}, noBossTarget={bossNeverTargeted}, los=({losBlocked}/{losBehindClear}/{losSideClear}/{sceneLos}/{losWiring}), manyEnd=({manyEndBeforeFlee}/{startedBeforeEnd}/{clearedAfterEnd}), pathFails=({pathResetBegin}/{pathResetEscape}/{pathFailsWire})");
        }
    }
}
