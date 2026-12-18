// K1B (제작 Celeris K1 구현 B, 2026-11-13): the plan part of 'a later step done first while the smelting runs'
// (Core/AIPlanInterleave.cs + the hooks in AIPlanRules.cs / AIPlanSalvage.cs) and one member's K1 tick with made-up answers.
using System;
using System.Collections.Generic;

public static class CraftInterleaveTests
{
    static PlanStep Put() => new PlanStep("smelt", "CopperBar", 10, "station:Furnace@0,0", mode: "put");
    static PlanStep Take() => new PlanStep("smelt", "CopperBar", 0, "station:Furnace@0,0", mode: "take");
    static string Texts(IEnumerable<PlanStep> l) { var r = new List<string>(); foreach (var s in l) r.Add(s.Text); return string.Join(" > ", r); }

    // a plan put → take → a → x → b, at the take
    static (AIPlanQueue q, PlanStep put, PlanStep take, PlanStep a, PlanStep x, PlanStep b) AtTake()
    {
        var q = new AIPlanQueue();
        PlanStep put = Put(), take = Take(), a = new PlanStep("craft", "CopperHelm", 1), x = new PlanStep("craft", "WoodSword", 1), b = new PlanStep("equip", "CopperHelm", 1);
        q.Set("llm:t#1", new List<PlanStep> { put, take, a, x, b });
        q.Advance();   // the take runs
        return (q, put, take, a, x, b);
    }

    public static void Run()
    {
        // ---- the queue
        {
            var (q, put, take, a, x, b) = AtTake();
            bool moved = q.MoveToCurrent(x, "F|CopperBar|1", "K1|k", 10f, 70f);
            Program.Check(moved && ReferenceEquals(q.Current, x) && q.Index == 1 && Texts(q.Rest()) == Texts(new[] { take, a, b }) && ReferenceEquals(q.Interleave.Anchor, a) && q.Interleaves(take) == 1,
                "K1B move: X goes to the running step's place, the take is next, X's old place is empty (index unchanged)");
            string rep = q.ReportJson(s => s);
            Program.Check(rep.Contains("\"now\":\"craft WoodSword 1" + AIPlanQueue.FirstMark + "\"") && rep.Contains("\"step\":2,\"of\":5"),
                "K1B report: 'now' carries the mark '(먼저 함: 제련 기다리는 동안, 다음은 꺼내기)' — the upper LLM sees the changed order");
            var nx = q.Advance();
            var ended = q.TakeEnded();
            Program.Check(ReferenceEquals(nx, take) && q.Interleave == null && ended != null && ended.End == "done" && q.EarlyDone(take).Count == 1 && ReferenceEquals(q.EarlyDone(take)[0], x)
                && Texts(q.Rest()) == Texts(new[] { a, b }) && q.Done().Contains(x) && q.TakeEnded() == null,
                "K1B done: X ended well → Advance gives the take; X is among the done steps (not again later), noted once as done first");
            Program.Check(!q.MoveToCurrent(x, "F|CopperBar|1", "K1|k2", 20f, 40f), "K1B move: a step already passed cannot be moved again");
            Program.Check(q.MoveToCurrent(b, "F|CopperBar|1", "K1|k3", 30f, 40f) && q.Interleaves(take) == 2, "K1B move: back at the take another later step may go first (count per take)");
        }
        {
            var (q, put, take, a, x, b) = AtTake();
            q.MoveToCurrent(x, "F", "K1|k", 10f, 70f);
            var back = q.MoveBack("blocked", "재료 없음");
            var ended = q.TakeEnded();
            Program.Check(ReferenceEquals(back, x) && ReferenceEquals(q.Current, take) && q.Index == 1 && Texts(q.Rest()) == Texts(new[] { a, x, b }) && q.WasPutBack(take, x) && ended.End == "blocked" && ended.Why == "재료 없음",
                "K1B back: a blocked X goes back right after the step it stood after; the take is the step now, nothing stops");
            Program.Check(q.Active && q.StoppedWhy == null && !q.IsHeld, "K1B back: the plan is not stopped, not held");
        }
        {
            var q = new AIPlanQueue(); PlanStep take = Take(), x = new PlanStep("craft", "WoodSword", 1), b = new PlanStep("equip", "WoodSword", 1);
            q.Set("llm:t#1", new List<PlanStep> { take, x, b });
            q.MoveToCurrent(x, "F", "K", 1f, 50f); q.MoveBack("budget");
            Program.Check(Texts(q.Steps()) == Texts(new[] { take, x, b }), "K1B back: X that stood right after the take goes back right after it");
        }
        {
            var (q, put, take, a, x, b) = AtTake();
            q.MoveToCurrent(x, "F", "K1|k", 10f, 70f);
            q.Stop("hold");
            var ended = q.TakeEnded();
            Program.Check(!q.Active && ReferenceEquals(q.StoppedAt, take) && Texts(q.StoppedRest) == Texts(new[] { a, x, b }) && ended.End == "stop",
                "K1B stop (hold, /ai stop, /ai goal): X goes back first — stopped.at is the take and left is the upper LLM's order");
        }
        {
            var (q, put, take, a, x, b) = AtTake();
            q.MoveToCurrent(x, "F", "K1|k", 10f, 70f);
            q.Set("llm:t#2", new List<PlanStep> { new PlanStep("craft", "Torch", 1) });
            var ended = q.TakeEnded();
            Program.Check(q.Interleave == null && ended.End == "set" && q.EarlyDone(take).Count == 0 && q.Interleaves(take) == 0, "K1B set: a new plan forgets the step done first and the take's counts");
            var (q2, _, take2, _, x2, _) = AtTake(); q2.MoveToCurrent(x2, "F", "K", 1f, 50f); q2.Clear();
            Program.Check(q2.Interleave == null && q2.TakeEnded().End == "clear", "K1B clear: the same");
        }
        {
            var (q, put, take, a, x, b) = AtTake();
            var c = new PlanStep("store", "Wood", 2, "chest:1,1"); q.InsertBefore(q.Count, new List<PlanStep> { c }, AIPlanCode.Deposit);
            Program.Check(!q.MoveToCurrent(c, "F", "K", 1f, 50f), "K1B move: a step code put in is never moved");
            q.Pause("unused"); Program.Check(!q.MoveToCurrent(x, "F", "K", 1f, 50f), "K1B move: not while the plan waits after a step"); q.Resume();
            Program.Check(q.MoveToCurrent(x, "F", "K", 1f, 50f) && !q.MoveToCurrent(b, "F", "K", 1f, 50f), "K1B move: one step done first at a time");
            // the shared side's deposit put in front of X (ShareBeforeStep): X still ends as done first after it
            var dep = new PlanStep("store", "CopperOre", 3, "chest:2,2"); q.InsertBefore(q.Index, new List<PlanStep> { dep }, AIPlanCode.Deposit);
            Program.Check(ReferenceEquals(q.Current, dep) && q.Interleave != null && q.FirstMarkOf(x) != "", "K1B share: a deposit put before X runs first, X is still the step done first");
            var n1 = q.Advance(); Program.Check(ReferenceEquals(n1, x) && q.Interleave != null, "K1B share: after the deposit, X");
            var n2 = q.Advance(); Program.Check(ReferenceEquals(n2, take) && q.TakeEnded().End == "done", "K1B share: after X, the take");
        }
        {
            PlanWorld W(int wood)
            {
                var w = new PlanWorld();
                w.BagMaterial["Wood"] = wood; w.BagTotal["Wood"] = wood;
                w.StationShare["station:Furnace@0,0|CopperBar"] = 10;
                w.Smelt = (o, at) => o == "CopperBar" ? new PlanSmeltCost { Station = "station:Furnace@0,0", Input = "CopperOre", Per = 1, Seconds = 7 } : null;
                w.Craft = (it, at) => it == "CopperHelm" ? new PlanCraftCost { Costs = { ("CopperBar", 5), ("Wood", 2) } } : it == "WoodSword" ? new PlanCraftCost { Costs = { ("Wood", 2) } } : null;
                return w;
            }
            PlanStep take = Take(), a = new PlanStep("craft", "CopperHelm", 1), x = new PlanStep("craft", "WoodSword", 1);
            var plan = new List<PlanStep> { take, a, x };
            bool ok2 = K1Order.Ok(plan, x, W(2), out string why2), ok4 = K1Order.Ok(plan, x, W(4), out _);
            Program.Check(!ok2 && why2.Contains("CopperHelm") && why2.Contains("Wood"), $"K1B order: X (WoodSword) first would use the Wood the helm before it needs → not a candidate ({why2})");
            Program.Check(ok4, "K1B order: with Wood enough for both, X may go first");
        }

        // ---- one member's tick (K1Flow), 손 규칙: the screen decides, every decision noted once
        {
            var codeYes = new K1Screen { Verdict = K1Verdict.Do, Why = "남은 60초 ≥ 2×왕복 3초" };
            var codeNo = new K1Screen { Verdict = K1Verdict.Wait, Why = "남은 20초 < 30초" };
            int notes = 0; var closed = new List<(string, float)>();
            K1Act Tick(K1State st, K1Screen sc, string key, float now, int inter = 0)
                => K1Flow.Next(st, "T", sc, key, inter, now, (yes, why) => notes++, (k, w) => closed.Add((k, w)), out _);
            var s6 = new K1State(); notes = 0;
            for (int i = 0; i < 10; i++) Tick(s6, codeNo, "k", i * 2);
            Program.Check(notes == 1 && s6.WaitKey == "k", "K1B flow: a wait is noted once (NoteCode) over many ticks");
            var s7 = new K1State(); notes = 0;
            Program.Check(Tick(s7, codeYes, "k", 0) == K1Act.Do && notes == 1, "K1B flow: do it first (noted once)");
            var s8 = new K1State(); notes = 0;
            Program.Check(Tick(s8, codeYes, "k", 0, inter: K1Params.MaxInterleavesPerTake) == K1Act.Wait && notes == 1, $"K1B flow: {K1Params.MaxInterleavesPerTake} steps done first at a take → wait (noted)");
            var s5 = new K1State(); notes = 0;
            Program.Check(Tick(s5, codeNo, "k#1", 0) == K1Act.Wait && Tick(s5, codeYes, "k#2", 2) == K1Act.Do && notes == 2, "K1B flow: a new round (back from a step done first) decides again with its new key");
            var s10 = new K1State(); closed.Clear();
            Tick(s10, codeNo, "k#0", 10); Tick(s10, codeNo, "k#0", 12); Tick(s10, codeYes, "k#1", 16);
            Program.Check(closed.Count == 1 && closed[0].Item1 == "k#0" && closed[0].Item2 == 6, "K1B flow: the open wait is closed (its note) when the decision changes — key and seconds waited");
            K1Flow.Next(s10, "T2", codeNo, "k#0", 0, 20, null, (k, w) => closed.Add((k, w)), out _);
            Program.Check(s10.TakeKey == "T2" && s10.Round == 0, "K1B flow: a new take (another put) starts again from round 0");
            Program.Check(K1Rule.TooLong(100f, 40f, 200.1f) && !K1Rule.TooLong(100f, 40f, 200f) && K1Rule.TooLong(100f, 10f, 190.1f),
                "K1B budget: a step done first that runs max(left at start, 30) + 60 s is put back");

            // Regression: CloseWait clears CodeKey and AIYesNoEngine.Note clears repeat suppression so re-entering the same wait key (<30s and >30s) pairs 1:1 with fresh IDs
            var recs = new List<string>();
            var yn = new AIYesNoEngine { Record = recs.Add };
            var ks = new K1State();
            void WaitTick(float t) => K1Flow.Next(ks, "T", codeNo, "K1|k", 0, t,
                (yes, w) => yn.NoteCode("m1", "K1|k", "craft.interleave", "{}", yes, t),
                (k, w) => yn.Note("m1", k, "{\"waited\":" + w + "}", t), out _);
            void CloseAt(float t) { string k = ks.CloseWait(t, out float w); if (k != null) yn.Note("m1", k, "{\"waited\":" + w + "}", t); }
            WaitTick(10f); WaitTick(12f); CloseAt(15f);
            bool clearedCodeKey = ks.CodeKey == null;
            WaitTick(20f); CloseAt(25f);   // within 30s CodeRepeatSeconds
            WaitTick(60f); CloseAt(65f);   // beyond 30s CodeRepeatSeconds
            var cIds = new List<long>(); var nIds = new List<long>();
            foreach (string r in recs)
            {
                var d = ExpJson.Parse(r) as Dictionary<string, object>;
                string ev = ExpJson.GetS(d, "ev");
                long id = ExpJson.GetI(d, "id");
                if (ev == "code") cIds.Add(id); else if (ev == "note") nIds.Add(id);
            }
            Program.Check(clearedCodeKey && cIds.Count == 3 && nIds.Count == 3
                && cIds[0] == 1 && cIds[1] == 2 && cIds[2] == 3
                && nIds[0] == 1 && nIds[1] == 2 && nIds[2] == 3,
                $"K1B wait reopen: 3 wait stretches on the same key (<30s and >30s) produce 3 distinct code IDs matched 1:1 by notes (codes={cIds.Count}, notes={nIds.Count})");
        }
    }
}
