// K3 실기 결함 (live-k3 2026-11-14, work/2026-11/2026-11-14-K3실기결함/fix.md): the live log scenes put into numbers and run on the Core
// the game uses — before (the old rule, written out here as it was) and after the fix.
using System;
using System.Collections.Generic;

public static class K3LiveFixTests
{
    // ---- 결함 3 (k1w2 t=2083.1~2120.2): put CopperOre 12 at t=2094.0 (7 s a bar), gather 3, then 'smelt CopperBar station:Furnace@-78,37
    // mode=take' with no count from t=2112.9. The walk made at the take's start had the furnace out of view ("share walk … from step 3/3:
    // draws []": the step names the station, the walk took 0 there). At t=2120.2 the member took the 3 bars out and the take ended
    // '필요한 수를 가방에 확보함(3개)'; 9 stayed in the furnace.
    public static void Run3()
    {
        const double Put = 2094.0, Piece = 7.0, Arrive = 2120.2; const int N = 12;
        int OutAt(double t) => Math.Max(0, Math.Min(N, (int)Math.Floor((t - Put) / Piece + 1e-9)));
        // the old rule (AISmelt.TakeShareOf before): a walk that counted nothing here was trusted once something was received
        int OldNeed(bool counted, bool walkHere, int walkTake, int later, int got, ref int stepLeft)
        {
            bool useWalk = walkHere && (walkTake > 0 || got > 0);
            if (!counted && useWalk) stepLeft = walkTake;
            return counted || useWalk ? stepLeft + later : -1;
        }
        // a take with no count beside the furnace from Arrive: every 0.5 s it takes what is out, then checks its end (GoalDone, the same
        // tick: the walk is not made again before it). staleWalk: the walk keeps the 0 of the step's start; else it counts what is here.
        (int got, double t, TakeEnd end, string text) Take(bool fixedRule, bool staleWalk)
        {
            int got = 0;
            for (double t = Arrive; t < Put + N * Piece + 30; t += 0.5)
            {
                int outNow = OutAt(t) - got; got += outNow;
                int coming = N - OutAt(t);
                int walkTake = staleWalk ? 0 : coming;   // a fresh walk: what is here for this step now (out 0 after the take + still to come)
                int stepLeft = 0;   // no count: the output now (taken)
                int need = fixedRule ? AISmeltRules.WalkTakeNeed(false, true, true, walkTake, 0, ref stepLeft) : OldNeed(false, true, walkTake, 0, got, ref stepLeft);
                var end = AISmeltRules.TakeOutcome(got, 0, need, true, 0, coming, "", out string text, "station:Furnace@-78,37", "CopperBar");
                if (end != TakeEnd.NotYet) return (got, t, end, text);
            }
            return (got, -1, TakeEnd.NotYet, "");
        }
        var before = Take(false, true);
        Program.Check(before.end == TakeEnd.Done && before.got == 3 && before.t == Arrive && before.text.Contains("필요한 수를 가방에 확보함"),
            $"K3L-3 before: the old rule ends the take with no count at t={before.t:F1} with {before.got} of 12 ('{before.text}') — as the live log (9 left in the furnace)");
        var after = Take(true, true);
        Program.Check(after.end == TakeEnd.Done && after.got == 12 && after.t >= Put + N * Piece - 0.01 && after.text.Contains("나올 것이 더 없음") && after.text.Contains("12개"),
            $"K3L-3 after: the walk's 0 (furnace out of view when it was made) no longer ends it — all 12 taken, ended at t={after.t:F1} when nothing more comes ('{after.text}')");
        var fresh = Take(true, false);
        Program.Check(fresh.end == TakeEnd.Done && fresh.got == 12, $"K3L-3 after: with a fresh walk (what is still coming here) the take ends at 12 too ({fresh.got})");
        // the counts of the rule itself
        int sl = 5; int n1 = AISmeltRules.WalkTakeNeed(false, true, true, 0, 0, ref sl);
        int sl2 = 5; int n2 = AISmeltRules.WalkTakeNeed(false, true, true, 9, 2, ref sl2);
        int sl3 = 5; int n3 = AISmeltRules.WalkTakeNeed(false, true, false, 9, 0, ref sl3);
        int sl4 = 4; int n4 = AISmeltRules.WalkTakeNeed(true, true, true, 0, 2, ref sl4);
        int sl5 = 4; int n5 = AISmeltRules.WalkTakeNeed(true, false, false, 0, 0, ref sl5);
        int sl6 = 5; int n6 = AISmeltRules.WalkTakeNeed(false, false, false, 0, 0, ref sl6);
        Program.Check(n1 == -1 && sl == 5 && n2 == 11 && sl2 == 9 && n3 == -1 && n4 == 6 && n5 == 4 && n6 == -1,
            $"K3L-3 rule: no count — walk 0 here → not known (all mine), walk 9 here + later 2 → 11, the walk took it elsewhere → not known; a count — its left + later (4+2), no walk record → its left (4); no count and no record → not known ({n1},{n2},{n3},{n4},{n5},{n6})");
    }

    // ---- 결함 4 (k3s3): K3 yes and its gather put in at t=2472.3, /ai claude hold on at 2474.4 (the planner does not tick while held),
    // /ai claude goal 없음 at 2497.9 (Disable: AIPlanStop clears the plan), hold off at 2521.6. The note 'end=stop' came at 2521.6 with
    // took=49.3 s (the hold in it). Now the stop itself asks K3Flow.GoneNow (AIPlanner.K3GoneNow in Disable / OnHostGoal / ApplyHold / set).
    public static void Run4()
    {
        (string end, double at, double took, int notes) Scene(bool atStop)
        {
            var q = new AIPlanQueue(); var craft = new PlanStep("craft", "CopperHelm", 1, "station:CopperAnvil@-75,36") { CountIs = "more" };
            q.Set("llm:claude#33", new List<PlanStep> { craft });
            var st = new K3State();
            var row = new K3ShortRow { Item = "CopperBar", Missing = 3, Raw = "CopperOre", Per = 1, RawNeed = 3, Smelted = true };
            var g = K3Flow.Put(st, craft, row, "K3|llm:claude#33|craft#1|CopperOre#0", "llm:claude#33", "기억 -76,25", 2472.3f, 0);
            q.Hold(AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, InPlan = true }), 2472.3f);   // 막힘 결과: the side gather runs beside the held plan
            string end = null; double at = -1, took = -1; int notes = 0;
            void Note(double t) { var r = st.Running; string a = K3Flow.GoneNow(st, q); if (a == null) return; end = a; at = t; took = t - r.At; notes++; st.Running = null; }   // AIPlanner.K3Ended clears Running
            bool held = false;
            for (double t = 2472.3; t <= 2530; t = Math.Round(t + 0.1, 1))
            {
                if (Math.Abs(t - 2474.4) < 1e-6) held = true;
                if (Math.Abs(t - 2497.9) < 1e-6)
                {
                    string owed = null, ended = null; bool next = false, watch = false;
                    AIPlanStop.Apply(q, new AIHostOrders(), "/ai goal 없음", null, ref owed, ref ended, ref next, ref watch, out _);
                    if (atStop) Note(t);
                }
                if (Math.Abs(t - 2521.6) < 1e-6) held = false;
                if (!held) Note(t);   // the planner tick's K3Tick
            }
            return (end, at, took, notes);
        }
        var before = Scene(false);
        Program.Check(before.end == "stop" && Math.Abs(before.at - 2521.6) < 1e-6 && Math.Abs(before.took - 49.3) < 0.05 && before.notes == 1,
            $"K3L-4 before: noted only by the planner tick — after the hold, at t={before.at:F1}, took {before.took:F1} s (live: 2521.6, 49.3 s)");
        var after = Scene(true);
        Program.Check(after.end == "stop" && Math.Abs(after.at - 2497.9) < 1e-6 && Math.Abs(after.took - 25.6) < 0.05 && after.notes == 1,
            $"K3L-4 after: noted at the stop itself (t={after.at:F1}, took {after.took:F1} s, no hold seconds) and once only ({after.notes} note)");
        // a set (the plan replaced) reads "set" at once; still running → nothing
        var q2 = new AIPlanQueue(); var c2 = new PlanStep("craft", "CopperHelm", 1, "station:CopperAnvil@-75,36");
        q2.Set("llm:claude#4", new List<PlanStep> { c2 }); var s2 = new K3State();
        K3Flow.Put(s2, c2, new K3ShortRow { Item = "CopperBar", Missing = 3, Raw = "CopperOre", RawNeed = 3, Smelted = true }, "k", "llm:claude#4", "p", 406.5f, 0);
        q2.Hold(AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, InPlan = true }), 406.5f);
        string running = K3Flow.GoneNow(s2, q2);
        q2.Set("llm:claude#5", new List<PlanStep> { new PlanStep("gather", "CopperOre", 3) });
        Program.Check(running == null && K3Flow.GoneNow(s2, q2) == "set" && K3Flow.GoneNow(new K3State(), q2) == null, "K3L-4: the gather still in the plan → nothing; the plan replaced by a set → 'set' at the set; no gather → nothing");
    }

    // ---- 결함 1 (k3a2 t=406.5~459.5): K3 put 'gather CopperOre 3 …by=craft-K3' before the blocked craft and its goal_stalled report #5 went
    // (406.5). The gather ended 411.0 (3/3); C5 put smelt put 3 + take 3 at Furnace (-83,29), the put running when the set answer to #5
    // came (413.5): gather CopperOre 3 more → smelt put 3 → smelt take 3 → craft → give. 3 more ore mined and put: 3 bars left (smelt_ready 459.5).
    public static void Run1()
    {
        const string F = "station:Furnace@-83,29", Anvil = "station:CopperAnvil@-75,36";
        List<PlanStep> Answer() => new List<PlanStep> {
            new PlanStep("gather", "CopperOre", 3) { CountIs = "more" }, new PlanStep("smelt", "CopperBar", 3, F, mode: "put"), new PlanStep("smelt", "CopperBar", 3, F, mode: "take"),
            new PlanStep("craft", "CopperHelm", 1, Anvil) { CountIs = "more" }, new PlanStep("give", "CopperHelm", 1, "Luminous") };
        K3Since Since() => new K3Since { Source = "llm:claude#4", Key = "K3|llm:claude#4|craft#1|CopperOre#0", Raw = "CopperOre", Report = 5, BagAt = 0, Gathered = 3 };
        // what the furnace ends with: the C5 put in flight (3, confirmed 413.8 — on the new plan's put step only when that step is the one
        // now: the same goal key) plus what the new plan puts of the ore it gathers, less the take of 3
        int Left(List<PlanStep> plan)
        {
            int bag = 0, furnace = 0; bool inflightCounted = false;
            foreach (var st in plan)
            {
                if (st.Do == "gather") bag += st.Count;
                else if (st.Do == "smelt" && st.Mode == "put")
                {
                    int need = st.Count;
                    if (!inflightCounted && ReferenceEquals(st, plan[0])) { furnace += 3; need -= 3; }   // the in-flight put lands on this step
                    inflightCounted = true;
                    int put = Math.Min(need, bag); bag -= put; furnace += put;
                }
                else if (st.Do == "smelt" && st.Mode == "take") furnace -= Math.Min(furnace, st.Count);
            }
            if (!ReferenceEquals(plan[0], plan.Find(x => x.Mode == "put"))) furnace += 3;   // the in-flight put confirmed on no step: its 3 stay in the furnace too
            return furnace;
        }
        var before = Answer();
        var c = K3SinceRule.Credit(Since(), Answer(), 5, "llm:claude#4");
        var after = K3SinceRule.Apply(Answer(), c);
        int lb = Left(before), la = Left(after);
        Program.Check(lb == 3 && c.Skip == 1 && c.Reduced == null && after.Count == 4 && after[0].Do == "smelt" && after[0].Mode == "put" && la == 0,
            $"K3L-1: the set to report #5 after the K3 gather got 3 — before: the plan as given ({before.Count} steps) leaves {lb} bars in the furnace; after: '{before[0].Text}' passed over ({K3SinceRule.FormatEntry(c.Entries[0])}), the plan starts at '{after[0].Text}', {la} left");
        // C5's put ended done before the answer (after the report) → the put is passed over too: the take is next
        var s2 = Since(); s2.Put(F, "CopperBar", 3, 5);
        var c2 = K3SinceRule.Credit(s2, Answer(), 5, "llm:claude#4"); var a2 = K3SinceRule.Apply(Answer(), c2);
        Program.Check(c2.Skip == 2 && a2[0].Mode == "take", $"K3L-1: C5's put of 3 done after the report too → gather and put passed over, '{a2[0].Text}' next");
        // still gathering when the answer came (1 of 3 so far) → the gather is reduced to 2 (more)
        var s3 = Since(); s3.Gathered = 1;
        var c3 = K3SinceRule.Credit(s3, Answer(), 5, "llm:claude#4"); var a3 = K3SinceRule.Apply(Answer(), c3);
        Program.Check(c3.Skip == 0 && c3.Reduced != null && a3.Count == 5 && a3[0].Count == 2 && a3[0].CountIs == "more" && a3[1].Mode == "put",
            $"K3L-1: the K3 gather 1 of 3 when the answer came → '{a3[0].Text}' (the 1 taken off), nothing passed over");
        // not credited: an answer to a later report (sent after the work: it showed it), another plan replaced, the put done before the report, no Since
        var s4 = Since(); s4.Put(F, "CopperBar", 3, 4);
        var later = K3SinceRule.Credit(Since(), Answer(), 6, "llm:claude#4");
        var other = K3SinceRule.Credit(Since(), Answer(), 5, "llm:claude#9");
        var early = K3SinceRule.Credit(s4, new List<PlanStep> { new PlanStep("smelt", "CopperBar", 3, F, mode: "put"), new PlanStep("craft", "CopperHelm", 1, Anvil) }, 5, "llm:claude#4");
        Program.Check(!later.Any && !other.Any && !early.Any && !K3SinceRule.Credit(null, Answer(), 5, "llm:claude#4").Any,
            "K3L-1: no credit for an answer to a report sent after the work, for an answer that replaces another plan, for a put done before the report was sent, or with nothing noted");
        // the last step always stays; a total gather counts the bag when the K3 gather went in
        var one = K3SinceRule.Credit(Since(), new List<PlanStep> { new PlanStep("gather", "CopperOre", 3) { CountIs = "more" } }, 5, "llm:claude#4");
        var s5 = Since(); s5.BagAt = 2; s5.Gathered = 1;
        var tot = K3SinceRule.Credit(s5, new List<PlanStep> { new PlanStep("gather", "CopperOre", 3), new PlanStep("craft", "CopperHelm", 1, Anvil) }, 5, "llm:claude#4");
        var tot2 = K3SinceRule.Credit(Since(), new List<PlanStep> { new PlanStep("gather", "CopperOre", 5), new PlanStep("craft", "CopperHelm", 1, Anvil) }, 5, "llm:claude#4");
        Program.Check(!one.Any && tot.Skip == 1 && !tot2.Any,
            "K3L-1: a one-step answer is never emptied; a total gather of 3 with 2 in the bag when the gather went in + 1 gathered → passed over; total 5 with 0 + 3 → kept as it is (the bag counts it)");
    }

    // ---- 검수 R1 (review.md): the ore the K3 gather got is credited only as far as it can still be used by what follows (the bag, the puts
    // passed over with it, a code put on its way into the same named furnace). Two furnaces in the test room: A (-83,29), B (-78,37).
    public static void RunR1()
    {
        const string A = "station:Furnace@-83,29", B = "station:Furnace@-78,37", Anvil = "station:CopperAnvil@-75,36";
        K3Since Since() => new K3Since { Source = "llm:claude#4", Key = "k", Raw = "CopperOre", Report = 5, BagAt = 0, Gathered = 3 };
        PlanSmeltCost Sm(string it) => it == "CopperBar" ? new PlanSmeltCost { Station = A, Input = "CopperOre", Per = 1, Seconds = 7f } : null;
        List<PlanStep> Ans(int n, string where, string next = "put")
        {
            var l = new List<PlanStep> { new PlanStep("gather", "CopperOre", n) { CountIs = "more" } };
            if (next == "put") { l.Add(new PlanStep("smelt", "CopperBar", n, where, mode: "put")); l.Add(new PlanStep("smelt", "CopperBar", n, where, mode: "take")); }
            else l.Add(new PlanStep("store", "CopperOre", n, "chest:-85,27"));
            l.Add(new PlanStep("craft", "CopperHelm", 1, Anvil) { CountIs = "more" });
            return l;
        }
        K3SincePut Fly(string at) => new K3SincePut { Station = at, Item = "CopperBar", Results = 3 };
        string First(List<PlanStep> steps, K3Credit c) => K3SinceRule.Apply(steps, c)[0].Text;
        // (old rule = what 44373557 did: all it got, bagNow unknown)
        var sDoneA = Since(); sDoneA.Put(A, "CopperBar", 3, 5);
        var oldB = K3SinceRule.Credit(sDoneA, Ans(3, B), 5, "llm:claude#4");
        var newB = K3SinceRule.Credit(sDoneA, Ans(3, B), 5, "llm:claude#4", 0, null, Sm);
        Program.Check(oldB.Skip == 1 && !newB.Any, $"K3L-R1 C5 put 3 done at A, the answer puts at B — before: gather passed over, B's put starts with 0 ore ('{First(Ans(3, B), oldB)}'); after: kept ('{First(Ans(3, B), newB)}')");
        var oldFly = K3SinceRule.Credit(Since(), Ans(3, B), 5, "llm:claude#4");
        var newFly = K3SinceRule.Credit(Since(), Ans(3, B), 5, "llm:claude#4", 3, Fly(A), Sm);
        Program.Check(oldFly.Skip == 1 && !newFly.Any, "K3L-R1 C5 put into A on its way (the 3 ore still in the bag), the answer puts at B — before: passed over (the press goes to A); after: kept");
        var old6 = K3SinceRule.Credit(sDoneA, Ans(6, A), 5, "llm:claude#4");
        var new6 = K3SinceRule.Credit(sDoneA, Ans(6, A), 5, "llm:claude#4", 0, null, Sm);
        Program.Check(old6.Reduced != null && old6.Reduced.Count == 3 && !new6.Any, $"K3L-R1 C5 put 3 done at A, the answer gather 6 → put 6 at A — before: 'gather 3' then put 6 with 3 ore; after: gather 6 kept ('{First(Ans(6, A), new6)}')");
        var oldSt = K3SinceRule.Credit(sDoneA, Ans(3, null, "store"), 5, "llm:claude#4");
        var newSt = K3SinceRule.Credit(sDoneA, Ans(3, null, "store"), 5, "llm:claude#4", 0, null, Sm);
        Program.Check(oldSt.Skip == 1 && !newSt.Any, "K3L-R1 C5 put done, the answer gather 3 → store CopperOre 3 — before: the store starts with an empty bag; after: the gather kept");
        var oldNw = K3SinceRule.Credit(Since(), Ans(3, null), 5, "llm:claude#4");
        var newNw = K3SinceRule.Credit(Since(), Ans(3, null), 5, "llm:claude#4", 3, Fly(A), Sm);
        Program.Check(oldNw.Skip == 1 && !newNw.Any, "K3L-R1 the answer's put names no furnace while C5's put is on its way — after: kept (the press may not land on a step with another goal key)");
        // still right: k3a2 (same furnace, the press on its way, the ore still in the bag or already pressed), a C5 put done at the same
        // furnace (gather and put passed over), the ore still in the bag (no C5 yet: any furnace), 1 of 3 so far
        var k3a2 = K3SinceRule.Credit(Since(), Ans(3, A), 5, "llm:claude#4", 3, Fly(A), Sm);
        var k3a2b = K3SinceRule.Credit(Since(), Ans(3, A), 5, "llm:claude#4", 0, Fly(A), Sm);
        var sameA = K3SinceRule.Credit(sDoneA, Ans(3, A), 5, "llm:claude#4", 0, null, Sm);
        var bagB = K3SinceRule.Credit(Since(), Ans(3, B), 5, "llm:claude#4", 3, null, Sm);
        var s1 = Since(); s1.Gathered = 1;
        var part = K3SinceRule.Credit(s1, Ans(3, B), 5, "llm:claude#4", 1, null, Sm);
        var sDoneNw = Since(); sDoneNw.Put(A, "CopperBar", 3, 5);
        var doneNw = K3SinceRule.Credit(sDoneNw, Ans(3, null), 5, "llm:claude#4", 0, null, Sm);
        Program.Check(k3a2.Skip == 1 && k3a2b.Skip == 1 && sameA.Skip == 2 && bagB.Skip == 1 && part.Reduced != null && part.Reduced.Count == 2 && doneNw.Skip == 2,
            $"K3L-R1 kept right: k3a2 (A, press on its way; ore in the bag {k3a2.Skip} / pressed {k3a2b.Skip}) → put next; C5 put done at A and the answer at A → {sameA.Skip} passed over; the ore in the bag, the answer at B → {bagB.Skip}; 1 of 3 → '{part.Reduced?.Text}'; C5 put done, the answer's put names none → {doneNw.Skip}");
    }

    // ---- 검수 N1 · N3 (review-2.md): the code put on its way when the answer comes
    public static void RunN()
    {
        const string A = "station:Furnace@-83,29", B = "station:Furnace@-78,37", Anvil = "station:CopperAnvil@-75,36";
        K3Since Since() => new K3Since { Source = "llm:claude#4", Key = "k", Raw = "CopperOre", Report = 5, BagAt = 0, Gathered = 3 };
        PlanSmeltCost Sm(string it) => it == "CopperBar" ? new PlanSmeltCost { Station = A, Input = "CopperOre", Per = 1, Seconds = 7f } : null;
        List<PlanStep> Ans(string where) => new List<PlanStep> { new PlanStep("gather", "CopperOre", 3) { CountIs = "more" }, new PlanStep("smelt", "CopperBar", 3, where, mode: "put"),
            new PlanStep("smelt", "CopperBar", 3, where, mode: "take"), new PlanStep("craft", "CopperHelm", 1, Anvil) { CountIs = "more" } };
        // N1: C5's put of 3 at A pressed and confirmed (3/3), its step not ended yet (K3SinceStep not run), the ore out of the bag, the answer at A
        var sOld = Since();   // before: no presses left → no put on its way, nothing noted
        var before = K3SinceRule.Credit(sOld, Ans(A), 5, "llm:claude#4", 0, null, Sm);
        var sNew = Since(); var fly = K3SinceRule.OnItsWay(sNew, A, "CopperBar", 3, 3, 1, 5);
        var after = K3SinceRule.Credit(sNew, Ans(A), 5, "llm:claude#4", 0, fly, Sm);
        Program.Check(!before.Any && fly == null && sNew.Puts.Count == 1 && after.Skip == 2 && K3SinceRule.Apply(Ans(A), after)[0].Mode == "take",
            $"K3L-N1: pressed but its step not ended when the answer came — before: the gather kept (3 more ore into the furnace: 결함 1); after: the presses noted as a put done → gather and put passed over, the take next ({after.Skip})");
        var sB = Since(); var flyB = K3SinceRule.OnItsWay(sB, A, "CopperBar", 3, 3, 1, 5);
        var toB = K3SinceRule.Credit(sB, Ans(B), 5, "llm:claude#4", 0, flyB, Sm);
        var sP = Since(); var flyP = K3SinceRule.OnItsWay(sP, A, "CopperBar", 3, 0, 1, 5);
        var none = K3SinceRule.Credit(sP, Ans(A), 5, "llm:claude#4", 3, flyP, Sm);
        Program.Check(!toB.Any && flyP != null && flyP.Results == 3 && sP.Puts.Count == 0 && none.Skip == 1,
            "K3L-N1: the same pressed put and an answer at B → kept; nothing pressed yet → all 3 on its way, nothing noted (k3a2: put next)");
        // N3: the recipe not readable (smelt null for it): the put on its way counted by its own per (1), not as ore still in the bag
        PlanSmeltCost NoRecipe(string it) => null;
        var oldN3 = K3SinceRule.Credit(Since(), Ans(B), 5, "llm:claude#4", 3, new K3SincePut { Station = A, Item = "CopperBar", Results = 3 }, NoRecipe);
        var newN3 = K3SinceRule.Credit(Since(), Ans(B), 5, "llm:claude#4", 3, K3SinceRule.OnItsWay(Since(), A, "CopperBar", 3, 0, 1, 5), NoRecipe);
        Program.Check(oldN3.Skip == 1 && !newN3.Any,
            "K3L-N3: the recipe unread, C5 pressing 3 into A, the answer at B — before: per 0, the 3 ore taken as still in the bag → gather passed over; after: per read at A (1) → kept");
    }

    // ---- 결함 2 (k3n-noore t=1165.3~1178.4): the craft 'craft CopperHelm 1 station:CopperAnvil@-75,36' blocked at the anvil (recipe read
    // there: CopperBar 6), K3 mined 3 ore at (-102,35); back to the craft at (-103,36), the anvil 27 tiles off and out of view: C5 'no way to
    // fill — CopperBar need 6 have 3 (가방 3, 제작대 곁 상자 0, 레시피 추정)', then K3 again 'need=1' and no (enemies 6) — left outside.
    public static void Run2()
    {
        const string Anvil = "station:CopperAnvil@-75,36", Furnace = "station:Furnace@-83,29";
        var craft = new PlanStep("craft", "CopperHelm", 1, Anvil) { CountIs = "more" }; var give = new PlanStep("give", "CopperHelm", 1, "Luminous");
        var plan = new List<PlanStep> { craft, give };
        var seen = new PlanRecipeSeen();
        PlanWorld World(bool remember)
        {
            var w = new PlanWorld();
            foreach (var kv in new Dictionary<string, int> { ["CopperBar"] = 3, ["CopperOre"] = 3 }) { w.BagMaterial[kv.Key] = kv.Value; w.BagTotal[kv.Key] = kv.Value; }
            // the anvil out of view: AICraft.StepRecipe gives nothing → the remembered recipe (after) or the estimate (before)
            w.Craft = (item, where) => item != "CopperHelm" ? null : (remember ? seen.Recall(item, where) : null) ?? new PlanCraftCost { Costs = new List<(string, int)> { ("CopperBar", 6) }, Estimated = true };
            w.Smelt = (output, where) => output == "CopperBar" ? new PlanSmeltCost { Station = Furnace, Input = "CopperOre", Per = 1, Seconds = 7f } : null;
            return w;
        }
        // at the anvil (t=1165.3) the recipe was read for real
        seen.Note("CopperHelm", Anvil, new PlanCraftCost { Costs = new List<(string, int)> { ("CopperBar", 6) } });
        seen.Note("CopperHelm", "station:CopperAnvil@0,0", new PlanCraftCost { Costs = new List<(string, int)> { ("CopperBar", 6) }, Estimated = true });
        seen.Note("CopperHelm", null, new PlanCraftCost { Costs = new List<(string, int)> { ("CopperBar", 6) } });
        Program.Check(seen.Count == 1 && seen.Recall("CopperHelm", Anvil) != null && !seen.Recall("CopperHelm", Anvil).Estimated && seen.Recall("CopperHelm", "station:CopperAnvil@0,0") == null && seen.Recall("CopperHelm", null) == null,
            "K3L-2 recipe: the real read at the named anvil is kept; an estimate or no named station is not");

        var wb = World(false); var fb = AIPlanMaterials.Fill(plan, wb);
        AIPlanReceive.C5Inserts(fb, craft, out bool filledB);
        var rowsB = K3Short.Of(fb, craft, it => wb.Smelt(it, null), it => wb.BagMaterial.TryGetValue(it, out int n) ? n : 0);
        var fB = new K3Facts { Step = craft.Text, StepNo = 1, PlanCount = 2, Short = rowsB, Hp = 122, HpMax = 122, Enemies = 6, Pick = "CopperMiningPick", Round = 1 };
        string lineB = K3Rule.Pre(fB).Line;
        Program.Check(fb.Inserts.Count == 0 && !filledB && rowsB.Count == 1 && rowsB[0].RawNeed == 1 && rowsB[0].BagEnough && rowsB[0].BagRaw == 3 && fb.After.Direct.Exists(d => d.Estimated),
            $"K3L-2 before: away from the anvil the recipe is an estimate — C5 puts nothing in ('no way to fill'), K3's raw need clamps to 1 (live need=1) with 3 ore in the bag ({fb.Inserts.Count} inserts, need {rowsB[0].RawNeed})");
        Program.Check(lineB == "bag", $"K3L-2 after (K3 screen): the bag's 3 ore cover it → no 'bag' before the enemy screen (live: enemy 6 with need=1) — {K3Rule.Pre(fB).Why}");

        var wa = World(true); var fa = AIPlanMaterials.Fill(plan, wa);
        var ins = AIPlanReceive.C5Inserts(fa, craft, out bool filledA);
        string text = ins.Count > 0 ? string.Join(" → ", ins.ConvertAll(x => x.Text)) : "";
        Program.Check(filledA && ins.Count == 2 && ins[0].Do == "smelt" && ins[0].Mode == "put" && ins[0].Count == 3 && ins[0].Where == Furnace && ins[1].Mode == "take" && ins[1].Count == 3,
            $"K3L-2 after: the recipe read at the anvil before → C5 fills it: {text} (the plan walks back to the base furnace instead of stopping outside)");
    }

    // the new hooks' places read from the sources (as K3-wiring)
    public static void RunWiring()
    {
        string Src(string f) => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
        string Between(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return ""; int j = s.IndexOf(b, i + a.Length, StringComparison.Ordinal); return j < 0 ? s.Substring(i) : s.Substring(i, j - i); }
        string pl = Src("AIPlanner.cs"), k3 = Src("AIPlanner.CraftK3.cs");
        string dis = Between(pl, "public static void Disable(string why, World server = null, Entity player = default", "\n    }\n");
        Program.Check(dis.IndexOf("K3GoneNow(server, player,") > dis.IndexOf("AIPlanStop.Apply(") && dis.IndexOf("AIPlanStop.Apply(") > 0
            && Src("AIGoals.cs").Contains("AIPlanner.Disable(\"/ai goal 없음\", server, player, stopCauseSeq")
            && Src("AIBody.Commands.cs").Contains("AIPlanner.Disable(\"/ai stop\", server, player, stopCauseSeq"),
            "K3L-4 wiring: Disable notes the K3 gather right after the plan is stopped; /ai goal 없음 and /ai stop hand it the world (they run under the test hold too)");
        string hg = Between(pl, "public static void OnHostGoal(", "\n    }\n"), hold = Between(pl, "private static void ApplyHold(", "\n    }\n"), apply = Between(pl, "private static void Apply(World server", "\n    }\n");
        Program.Check(hg.IndexOf("K3GoneNow(") > hg.IndexOf("S.Plan.Stop(") && hold.IndexOf("K3GoneNow(") > hold.IndexOf("S.Plan.Stop(") && apply.IndexOf("K3GoneNow(") > apply.IndexOf("S.Plan.Set(src, steps);")
            && Between(k3, "private static void K3Tick(", "\n    }\n").Contains("K3GoneNow(server, player, now);"),
            "K3L-4 wiring: a host goal, a hold answer and a set answer note it right after the plan stops / is replaced; the planner tick still does");
        string craftOf = Between(Src("AIPlanner.Materials.cs"), "PlanCraftCost CraftOf(string item, string where)", "crafts[k] = c; return c;");
        int note = craftOf.IndexOf("S._recipeSeen.Note(item, at, c);"), recall = craftOf.IndexOf("S._recipeSeen.Recall(item, at)"), est = craftOf.IndexOf("c.Estimated = true;");
        Program.Check(note > 0 && recall > note && est > recall && pl.Contains("S._recipeSeen.Clear();"),
            "K3L-2 wiring: PlanWorldNow keeps the recipe read at a named station and uses it before an estimate when the station is out of view; Reset forgets them");
        int cr = apply.IndexOf("var k3Credit = K3SetCredit(server, player, steps);"), ap = apply.IndexOf("if (k3Credit.Any) steps = K3SinceRule.Apply(steps, k3Credit);"), set = apply.IndexOf("S.Plan.Set(src, steps);"), clr = apply.IndexOf("S.K3.Since = null;");
        string k3a = Between(k3, "private static void K3Finish(", "\n    }\n"), k3n = Between(k3, "private static void K3Ended(", "\n    }\n"), srk = Src("AIPlanner.StepResult.cs");
        Program.Check(cr > 0 && ap > cr && set > ap && clr > set && k3a.IndexOf("S.K3.Since = new K3Since") > k3a.IndexOf("K3HoldThen(server, player, r, g);")
            && Between(srk, "private static void DoneSide(", "\n    }\n").Contains("K3SinceStep();") && k3n.Contains("S.K3.Since.Gathered = gained;"),
            "K3L-1 wiring: K3Apply notes the report its work goes against, a code put's done end and the gather's gain are noted, a set's head the code did is passed over before the plan is set, then forgotten");
        string sc = Between(k3, "private static K3Credit K3SetCredit(", "\n    }\n");
        Program.Check(sc.Contains("BagCount(server, player, s.Raw), inflight, it => K3SmeltOf(server, player, it)") && sc.Contains("S.Plan.KindOf(cur) == AIPlanCode.Prep && cur.Do == \"smelt\" && cur.Mode == \"put\""),
            "K3L-R1 wiring: K3SetCredit hands the bag now, a code smelt put of the plan on its way and the smelt recipes to the credit");
        Program.Check(sc.Contains("K3SinceRule.OnItsWay(s, cur.Where, cur.Item, cur.Count, units / per, per, _reqReport);") && sc.Contains("K3SmeltOf(server, player, cur.Item, cur.Where)"),
            "K3L-N wiring: the put on its way — its confirmed presses noted as a put done after the report (N1), its per read at its own furnace (N3)");
    }
}
