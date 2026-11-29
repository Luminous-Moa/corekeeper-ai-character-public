using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

// 모드성능 S0/S1 (work/2026-11/2026-11-23-모드성능-설계/design.md 3-①, 6절): Core/AIPrepBudget.cs — the frame period (median of
// 120 frame times), the budgets tied to it (prep 0.15·T in 0.8..3.0 ms, path 0.10·T in 0.5..2.0 ms, combat 2·prep), the
// missed vsyncs of a frame, the BUDGET 30 s line and the call-site tallies (PLAN-SYNC, PREP-MISS). PB9: the mod's wiring.
public static class PrepBudgetTests
{
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static bool Near(double a, double b) => Math.Abs(a - b) < 1e-6;

    public static void Run()
    {
        // ---------------------------------------------------------------- PF1 the frame period
        {
            var p = new AIFramePeriod();
            bool empty = p.MedianMs == 0f && p.Count == 0;
            for (int i = 0; i < 200; i++) p.Add(8.333f);
            bool hz120 = Math.Abs(p.MedianMs - 8.333f) < 1e-4 && p.Count == AIFramePeriod.Frames;
            // a few long frames (hitches) do not move the median; a run of 30 fps frames (a window behind others) takes over
            for (int i = 0; i < 20; i++) p.Add(60f);
            bool robust = Math.Abs(p.MedianMs - 8.333f) < 1e-4;
            for (int i = 0; i < 120; i++) p.Add(33.333f);
            bool bg = Math.Abs(p.MedianMs - 33.333f) < 1e-3;
            p.Add(0f); p.Add(-1f); p.Add(5000f);   // not frames (a load, a pause)
            bool ignored = Math.Abs(p.MedianMs - 33.333f) < 1e-3;
            var q = new AIFramePeriod(); q.Add(10f); q.Add(20f);
            Program.Check(empty && hz120 && robust && bg && ignored && Near(q.MedianMs, 15f),
                $"PF1. the frame period is the median of the last {AIFramePeriod.Frames} frame times: none 0, 120 Hz 8.33, 20 hitches of 60 ms keep it, 120 frames at 30 fps make it 33.3, 0 / negative / over 1 s are not frames, two frames 10 and 20 give 15");
        }
        // ---------------------------------------------------------------- PF2 the budgets
        {
            bool prep = Near(AIPrepBudget.Prep(1000.0 / 120), 1.25) && Near(AIPrepBudget.Prep(1000.0 / 60), 2.5) && Near(AIPrepBudget.Prep(1000.0 / 30), 3.0)
                && Near(AIPrepBudget.Prep(1000.0 / 240), 0.8) && Near(AIPrepBudget.Prep(0), AIPrepBudget.FixedMs) && Near(AIPrepBudget.FixedMs, 3.0);
            bool path = Math.Abs(AIPrepBudget.Path(1000.0 / 120) - 0.8333) < 1e-3 && Math.Abs(AIPrepBudget.Path(1000.0 / 60) - 1.6667) < 1e-3
                && Near(AIPrepBudget.Path(1000.0 / 30), 2.0) && Near(AIPrepBudget.Path(1000.0 / 360), 0.5);
            bool combat = Near(AIPrepBudget.Combat(AIPrepBudget.Prep(1000.0 / 120)), 2.5) && Near(AIPrepBudget.Combat(AIPrepBudget.Prep(1000.0 / 60)), 5.0);
            Program.Check(prep && path && combat && AIPrepBudget.StarveFrames == 30,
                "PF2. prep = clamp(0.15 T, 0.8, 3.0): 120 Hz 1.25, 60 Hz 2.5, 30 fps 3.0, 240 Hz 0.8, unknown T the old 3.0; path = clamp(0.10 T, 0.5, 2.0): 0.83 / 1.67 / 2.0 / 0.5; combat 2·prep (120 Hz 2.5, 60 Hz 5.0); starve after 30 frames");
        }
        // ---------------------------------------------------------------- PF3 missed vsyncs
        {
            double T = 1000.0 / 120;
            Program.Check(AIPrepBudget.Missed(8.3, T) == 0 && AIPrepBudget.Missed(16.67, T) == 1 && AIPrepBudget.Missed(25, T) == 2 && AIPrepBudget.Missed(33.3, T) == 3
                && AIPrepBudget.Missed(11, T) == 0 && AIPrepBudget.Missed(13, T) == 1 && AIPrepBudget.Missed(5, T) == 0 && AIPrepBudget.Missed(100, 0) == 0,
                "PF3. missed vsyncs of a frame at 120 Hz: 8.3 ms 0, 16.7 ms 1, 25 ms 2, 33.3 ms 3 (11 ms rounds to 1 period, 13 ms to 2); unknown period 0");
        }
        // ---------------------------------------------------------------- PF4 the BUDGET line
        {
            var w = new AIBudgetWindow();
            double T = 1000.0 / 120;
            // 4 frames: two with a preparation (1.0 ms under 1.25, then 3.4 ms of two slices: over by more than 1 ms), one long
            // frame of 3 periods, one combat slice
            w.Slice(1.0, 1.25, false); w.EndFrame(8.33, T, 1.25, 0.83);
            w.Slice(2.0, 1.25, false); w.Slice(1.4, 1.25, false); w.Wait(false); w.Wait(true); w.EndFrame(25.0, T, 1.25, 0.83);
            w.EndFrame(8.33, T, 1.25, 0.83);
            w.Slice(0.5, 2.5, true); w.Starved(); w.EndFrame(16.7, T, 1.25, 0.83);
            string line = w.LineAndReset(30);
            var m = Regex.Match(line, @"^BUDGET 30s: period=([\d.]+)ms prep=([\d.]+)ms path=([\d.]+)ms frames=(\d+) missed=(\d+) late=(\d+) prepFrames=(\d+) prepP50=([\d.]+)ms prepP95=([\d.]+)ms prepMax=([\d.]+)ms over=(\d+) over1=(\d+) waits=(\d+) combatFirst=(\d+) starved=(\d+) combatFrames=(\d+)$");
            bool ok = m.Success && m.Groups[1].Value == "8.33" && m.Groups[2].Value == "1.25" && m.Groups[3].Value == "0.83" && m.Groups[4].Value == "4"
                && m.Groups[5].Value == "3" && m.Groups[6].Value == "2" && m.Groups[7].Value == "3" && m.Groups[8].Value == "1.00" && m.Groups[10].Value == "3.40"
                && m.Groups[11].Value == "1" && m.Groups[12].Value == "1" && m.Groups[13].Value == "2" && m.Groups[14].Value == "1" && m.Groups[15].Value == "1" && m.Groups[16].Value == "1";
            string again = w.LineAndReset(30);
            bool reset = again.Contains(" frames=0 missed=0 late=0 prepFrames=0 ") && again.Contains(" waits=0 combatFirst=0 starved=0 combatFrames=0");
            Program.Check(ok && reset, $"PF4. the BUDGET line: period, budgets, frames, missed vsyncs (2+1), late frames, the preparation's ms per frame (p50 1.00, max 3.40 = two slices), frames over the budget (and by more than 1 ms), waits, combat-first waits, starved turns, combat frames; then a fresh window: {line}");
        }
        // ---------------------------------------------------------------- PF5 the call-site tally
        {
            var t = new AISiteTally();
            t.Add(AISiteTally.SiteOf("C:\\Dev\\x\\Scripts\\AIBrain.Candidates.cs", 286), 4.0);
            t.Add(AISiteTally.SiteOf("/home/x/Scripts/AIBrain.Candidates.cs", 286), 9.0);
            t.Add(AISiteTally.SiteOf("AICombat.cs", 1592), 20.5);
            string line = t.Line();
            bool ok = line == "n=3 ms=33.5 max=20.5 sites=AICombat.cs:1592 x1 20.5ms max 20.5, AIBrain.Candidates.cs:286 x2 13.0ms max 9.0" && t.N == 3;
            var many = new AISiteTally();
            for (int i = 0; i < AISiteTally.MaxSites + 10; i++) many.Add("f.cs:" + i, 1.0);
            string ml = many.Line();
            bool bounded = many.N == AISiteTally.MaxSites + 10 && ml.Contains("other x11") == false && ml.Contains(" more") && ml.StartsWith("n=74 ms=74.0 max=1.0 sites=");
            t.Clear();
            Program.Check(ok && bounded && t.N == 0 && t.Line() == "n=0 ms=0.0 max=0.0 sites=" && AISiteTally.SiteOf("", 3) == "?:3",
                $"PF5. sync searches by call site (file name and line, longest total first, {AISiteTally.ShownSites} shown, at most {AISiteTally.MaxSites} kept then 'other'): {line} / {ml}");
        }
        // ---------------------------------------------------------------- PF6 the turns of a frame (S1)
        {
            var q = new AIPrepQueue();
            double B = 1.25;
            var a = q.Add(false, 1); var b = q.Add(false, 1);
            // frame 2: a runs (slice cap B/2 for two field preparations), uses the whole budget; b is denied and holds the first turn
            bool aRun = q.Allow(a, 2, B, out double left, out double cap, out var why) && why == AIPrepQueue.Why.Run && Math.Abs(left - B) < 1e-9 && Math.Abs(cap - B / 2) < 1e-9;
            q.Used(a, 2, 1.3);
            bool bDenied = !q.Allow(b, 2, B, out _, out _, out why) && why == AIPrepQueue.Why.Budget;
            // frame 3: a asks first but b denied last frame has the first turn
            bool turn = !q.Allow(a, 3, B, out _, out _, out why) && why == AIPrepQueue.Why.Turn && q.Allow(b, 3, B, out _, out _, out why) && why == AIPrepQueue.Why.Run;
            q.Used(b, 3, 0.4);
            bool aAfter = q.Allow(a, 3, B, out left, out _, out why) && Math.Abs(left - (B - 0.4)) < 1e-9;
            // a combat preparation: its own pool of 2B; while it is alive the field ones wait; once it stops asking (gone a frame) they go on
            var c = q.Add(true, 4);
            bool cRun = q.Allow(c, 4, B, out left, out cap, out why) && Math.Abs(left - 2 * B) < 1e-9 && Math.Abs(cap - 2 * B) < 1e-9;
            q.Used(c, 4, 2.0);
            bool fieldWaits = !q.Allow(a, 4, B, out _, out _, out why) && why == AIPrepQueue.Why.CombatFirst;
            bool cLeft = q.Allow(c, 4, B, out left, out _, out _) && Math.Abs(left - 0.5) < 1e-9;
            q.Used(c, 4, 0.6);
            bool cOver = !q.Allow(c, 4, B, out _, out _, out why) && why == AIPrepQueue.Why.Budget;
            bool goneFrees = q.Allow(a, 6, B, out _, out _, out why) && why == AIPrepQueue.Why.Run;   // c last asked at frame 4
            // the starve guard: a field preparation denied StarveFrames times in a row gets half the budget at once, before the combat one
            var q2 = new AIPrepQueue(); var f = q2.Add(false, 1); var k = q2.Add(true, 1);
            int denied = 0;
            for (int fr = 1; fr <= 40 && !q2.Allow(f, fr, B, out _, out _, out why); fr++) { denied++; q2.Allow(k, fr, B, out _, out _, out _); q2.Used(k, fr, 2.5); }
            bool starved = denied == AIPrepBudget.StarveFrames && why == AIPrepQueue.Why.Starved;
            // 검수 1 M3: while the combat one goes on, the starved one gets half the budget every frame (a starve slice keeps the
            // count); once a normal turn is there it takes the whole budget and the count starts over
            q2.Used(f, 31, 0.3);
            q2.Allow(k, 32, B, out _, out _, out _); q2.Used(k, 32, 2.5);
            bool again = q2.Allow(f, 32, B, out left, out cap, out why) && why == AIPrepQueue.Why.Starved && Math.Abs(left - B / 2) < 1e-9 && f.Waited >= AIPrepBudget.StarveFrames;
            q2.Used(f, 32, 0.6);
            bool kept = f.Waited >= AIPrepBudget.StarveFrames;
            bool normal = q2.Allow(f, 40, B, out left, out cap, out why) && why == AIPrepQueue.Why.Run && Math.Abs(left - B) < 1e-9;   // k stopped asking
            q2.Used(f, 40, 0.3);
            bool half = again && kept && normal;
            bool reset = f.Waited == 0;
            q.Remove(c); q.Remove(a); q.Remove(b);
            Program.Check(aRun && bDenied && turn && aAfter && cRun && fieldWaits && cLeft && cOver && goneFrees && starved && half && reset && q.Live == 0,
                $"PF6. S1 turns: field preparations share the budget (slice budget / 2 for two), the one denied takes the next frame's first turn; a combat one has its own 2·budget and the field ones wait while it asks (not after it stopped asking); {AIPrepBudget.StarveFrames} denials in a row give half the budget at once");
        }
        // ---------------------------------------------------------------- PF7 two combat preparations take turns (검수 1 M2)
        {
            var q = new AIPrepQueue();
            double B = 1.25;
            var c1 = q.Add(true, 1); var c2 = q.Add(true, 1);
            var ran = new List<string>();
            for (int fr = 2; fr <= 9; fr++)
            {
                // c1 always asks first in the frame; each step it takes is 3 ms (over the 2.5 ms pool: a step is never cut)
                if (q.Allow(c1, fr, B, out _, out double cap1, out _)) { q.Used(c1, fr, 3.0); ran.Add("1"); }
                if (q.Allow(c2, fr, B, out _, out _, out _)) { q.Used(c2, fr, 3.0); ran.Add("2"); }
            }
            string seq = string.Join("", ran);
            // the starve guard for a combat one: denied 30 times in a row (the other combat one never stops) → half its pool
            var q2 = new AIPrepQueue(); var hog = q2.Add(true, 1); var late = q2.Add(true, 1);
            int denied = 0; AIPrepQueue.Why why = AIPrepQueue.Why.Run; double left = 0;
            for (int fr = 2; fr < 60; fr++)
            {
                q2.Allow(hog, fr, B, out _, out _, out _); q2.Used(hog, fr, 3.0);
                // (synthetic: the hog's 3 ms is counted first every frame, so late is denied by the used-up pool every frame)
                if (q2.Allow(late, fr, B, out left, out _, out why)) break;
                denied++;
            }
            Program.Check(seq == "12121212" && why == AIPrepQueue.Why.Starved && Math.Abs(left - B / 2) < 1e-9 && denied == AIPrepBudget.StarveFrames,
                $"PF7. 검수 1 M2: two combat preparations take turns in the combat pool (c1 always asks first, 3 ms steps): {seq}; a combat one denied {AIPrepBudget.StarveFrames} times in a row gets the frame's one starve slice, half the budget ({left:F3} ms; 재검수 1b N2)");
        }
        // ---------------------------------------------------------------- PF8 재검수 1b N2: one starve slice a frame, in turn
        {
            var q = new AIPrepQueue();
            double B = 1.25;
            var fight = q.Add(true, 0);
            var f = new[] { q.Add(false, 0), q.Add(false, 0), q.Add(false, 0) };
            string order = ""; double worstFrame = 0; int slicesPerFrameMax = 0, frames = 0;
            for (int fr = 1; fr <= 30 + 12; fr++)
            {
                double frameMs = 0; int slices = 0;
                if (q.Allow(fight, fr, B, out double fl, out _, out _)) { q.Used(fight, fr, fl); frameMs += fl; }   // the fight uses its whole 2B pool every frame
                foreach (int i in new[] { 0, 1, 2 })
                    if (q.Allow(f[i], fr, B, out double l, out _, out var w))
                    {
                        if (w == AIPrepQueue.Why.Starved) { slices++; order += i + 1; }
                        q.Used(f[i], fr, l); frameMs += l;
                    }
                worstFrame = Math.Max(worstFrame, frameMs); slicesPerFrameMax = Math.Max(slicesPerFrameMax, slices); frames++;
            }
            // the order the field members ask in turned around: the turn still goes to the one served longest ago
            string order2 = "";
            for (int fr = 43; fr <= 48; fr++)
            {
                if (q.Allow(fight, fr, B, out double fl, out _, out _)) q.Used(fight, fr, fl);
                foreach (int i in new[] { 2, 1, 0 })
                    if (q.Allow(f[i], fr, B, out double l, out _, out var w)) { if (w == AIPrepQueue.Why.Starved) order2 += i + 1; q.Used(f[i], fr, l); }
            }
            Program.Check(order == "123123123123" && order2 == "123123" && slicesPerFrameMax == 1 && worstFrame <= 2 * B + B / 2 + 1e-9,
                $"PF8. 재검수 1b N2: three field preparations starving behind a fight that uses its 2B pool every frame: one starve slice of B/2 a frame in turn ({order}, then asked in reverse order {order2}); a frame's preparation work at most {worstFrame:F3} ms ≤ 2B + B/2 = {2 * B + B / 2:F3}");
        }
        // ---------------------------------------------------------------- PF10 S2: the sites measure their routes ahead (source)
        {
            // each pair: the ahead line, then the ask it measures for (the same file, the ahead first and close before it)
            var pairs = new (string file, string ahead, string ask)[]
            {
                ("AIBrain.Candidates.cs", "if (l != null) foreach (var c in l.ToArray()) if (c.kind == \"dig\") foreach (var step in AheadPlan(c.tile)) yield return step;", "var alist = AICandidateAssembler.Select(ain,"),
                ("AIBrain.Candidates.cs", "foreach (var step in AheadPlan(aback[ac].tile)) yield return step;", "string fact = oc.kind == \"dig\" ? (oc.digEdgeOk == null ? AIPlaceGoal.EdgeText(PlanC(server, player, oc.tile, out _)).Trim()"),
                ("AIBrain.Candidates.cs", "if (c.kind == \"dig\" && AIInventory.IsAreaRepresentativeWalk(c.key)) foreach (var step in AheadPlan(c.tile, c.digDetour)) yield return step;", "list.RemoveAll(c => c.kind == \"dig\" && AIInventory.IsAreaRepresentativeWalk(c.key) && PlanC(server, player, c.tile, out _, c.digDetour) == null);"),
                ("AIBrain.Candidates.cs", "foreach (var step in AheadPlan(c.tile, noExplosive: true)) yield return step;", "var round = PlanC(server, player, c.tile, out _, false, false, true);"),
                ("AIBrain.Candidates.Combat.cs", "if (!prefetch && cur is RetreatSkill rsAhead) foreach (var step in AheadOpen(rsAhead.Point)) yield return step;", "var rp0 = TunnelPlan.RetreatWalk(OpenPlanC(server, player, rs.Point, out _), null);"),
                ("AIBrain.Candidates.Combat.cs", "foreach (var step in AheadPlan(et, detour: true)) yield return step;", "var plan = PlanC(server, player, et, out string why, true);"),
                ("AIBrain.Candidates.Combat.cs", "if (plan != null && plan.walls.Count > 0) foreach (var step in AheadBesides(et, plan)) yield return step;", "!BreaksBesideOpenWay(server, player, et, plan)"),
                ("AIBrain.Candidates.Gather.cs", "foreach (var step in AheadBesides(bt + dlt, pl)) yield return step;", "!BreaksBesideOpenWay(server, player, bt + dlt, pl)"),
                ("AIBrain.Candidates.Gather.cs", "if (plan != null && plan.walls.Count > 0) foreach (var step in AheadBesides(t, plan)) yield return step;", "BreaksBesideOpenWay(server, player, t, plan)) continue;"),
                ("AIBrain.Candidates.Explore.cs", "foreach (var step in AheadPlan(f.t, noExplosive: blind)) yield return step;", "try { plan = blind ? AIBrain.MoveScriptBlindPlan(server, player, f.t, out planWhy) : PlanC(server, player, f.t, out planWhy); }"),
                ("AIBrain.Loop.cs", "foreach (var step in TimedSteps(b.CombatRetreatAhead(), \"cand.combat\")) yield return step;", "using (AIFrameProf.S(\"cand.combat\")) b.CombatOptions();"),
            };
            var bad = new List<string>();
            foreach (var (file, ahead, ask) in pairs)
            {
                string src = Src(file);
                int a = src.IndexOf(ahead, StringComparison.Ordinal), q = a < 0 ? -1 : src.IndexOf(ask, a, StringComparison.Ordinal);
                if (a < 0 || q < 0 || q - a > 6000) bad.Add(file + ": " + ask.Substring(0, Math.Min(50, ask.Length)));
            }
            string combat = Src("AIBrain.Candidates.Combat.cs"), prep = Src("AIBrain.Preparation.cs");
            bool retreatSame = combat.Contains("int2 spawn = AIBaseInside.RetreatPoint(server, player, out _, out _);")
                && combat.Contains("if ((math.distance(o.pos.xz, (float2)spawn) > 4f || baseIn && !meIn) && $\"retreat:{spawn.x},{spawn.y}\" != curKey)")
                && combat.Contains("if ((math.distance(o.pos.xz, (float2)spawn) > 4f || baseIn && !meIn) && k != curKey)");
            bool infra = prep.Contains("if (shared) yield break;   // a shared-tree query runs in the build's order (above)")
                && prep.Contains("bool took = owner != null && owner.TakePrewarmed(target, detour, walkOnly, noExplosive, !single, out pw);");
            Program.Check(bad.Count == 0 && retreatSame && infra,
                $"PF10. S2: each candidate site that asked a route whole in its step measures it ahead right before the ask (AssembleSteps 4, Enemies 3, the retreat option, breakables, items, dig-out); the retreat ahead reads the same point and condition as CombatOptions; shared-tree queries are not measured ahead; PlanC takes an ahead plan of the ask's kind{(bad.Count > 0 ? ": missing " + string.Join(" / ", bad) : "")}");
        }
        // ---------------------------------------------------------------- PF9 the wiring (source)
        {
            string perf = Src("AIAgents.cs"), prof = Src("AIFrameProf.cs"), tunnel = Src("AITunnel.cs"), prep = Src("AIBrain.Preparation.cs"), flee = Src("AICombatScriptSkill.Flee.cs");
            bool frame = perf.Contains("AIFrameProf.Period.Add(dtMs);") && perf.Contains("AIFrameProf.Budget.EndFrame(dtMs, periodMs, AIBrain.PreparationBudgetMs, AIPrepBudget.Path(periodMs));")
                && perf.Contains("AIFrameProf.Budget.LineAndReset(secs)") && perf.Contains("AIFrameProf.PlanSyncLineAndReset(secs)");
            bool sync = tunnel.Contains("[System.Runtime.CompilerServices.CallerFilePath] string callerFile = \"\", [System.Runtime.CompilerServices.CallerLineNumber] int callerLine = 0)")
                && tunnel.Contains("finally { AIFrameProf.PlanSyncAdd(callerFile, callerLine,") && prof.Contains("PLAN-SYNC {secs:F0}s: {PlanSync.Line()}");
            bool miss = prep.Contains("owner?.Misses.Add(AISiteTally.SiteOf(callerFile, callerLine),") && prep.Contains("PREP-MISS rev={job.GoalRevision} {job.Misses.Line()}")
                && prep.Contains("unsliced={job.PrewarmMisses} budget={job.BudgetMs:F2}ms window={job.WindowR} far={job.FarPlans} coarseMs=0.0 syncMs={job.Misses.Ms:F1}")
                && prep.Contains("private const double SlowStepMs = 2.0;");
            bool react = flee.Contains("COMBAT-REACT fight=#{_st.FightN} frames=");
            // S1: the budget follows the period, the queue decides the turns, prewarm has no budget of its own
            bool s1 = prep.Contains("internal static double PreparationBudgetMs => AIPrepBudget.Prep(AIFrameProf.Period.MedianMs);")
                && prep.Contains("_prepQueue.Allow(job.Turn, Time.frameCount, budget, out double frameLeft, out double sliceCap, out var turnWhy)")
                && prep.Contains("_prepQueue.Used(job.Turn, Time.frameCount,") && !prep.Contains("PrewarmFrameMs =") && !prep.Contains("PreparationFrameMs");
            Program.Check(frame && sync && miss && react && s1,"PF9. wiring: the frame end feeds the period and the BUDGET window, the PERF window logs BUDGET and PLAN-SYNC; AITunnel.Plan counts each call by its caller; PlanC's whole searches inside a build go to PREP-MISS and PREP syncMs=; slow steps at 2 ms; the flee start says COMBAT-REACT; S1: the scheduler's budget is Prep(period) and its turns AIPrepQueue's, no separate prewarm budget");
        }
    }
}
