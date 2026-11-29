// SALV: 실행층 정비 ① P3 "건넬 것 먼저" (2026-11-11; work/2026-11/2026-11-11-실행층정비/1-제작건네기-설계.md 2-5, 5-4, 검수 B2·C3):
// which give steps a stopping plan runs first (AIPlanQueue.Salvage), the salvaging state, and the give skill's limits.
using System;
using System.Collections.Generic;

public static class SalvageTests
{
    static PlanStep Give(string item, int n, string to) => new PlanStep("give", item, n, to);

    public static void Run()
    {
        // the user's play (design 3장): [helm → armor → pants → sword → give ×4]; the sword cannot be made (CopperBar 2/5)
        var plan = new List<PlanStep>
        {
            new PlanStep("craft", "CopperHelm", 1), new PlanStep("craft", "CopperBreastArmor", 1), new PlanStep("craft", "CopperPantsArmor", 1), new PlanStep("craft", "CopperSword", 1),
            Give("CopperHelm", 1, "host"), Give("CopperBreastArmor", 1, "host"), Give("CopperPantsArmor", 1, "host"), Give("CopperSword", 1, "host"),
        };
        var bag = new Dictionary<string, int> { ["CopperHelm"] = 1, ["CopperBreastArmor"] = 1, ["CopperPantsArmor"] = 1, ["CopperBar"] = 2 };
        Func<string, bool> hostSeen = to => to == "host";
        var rest = plan.GetRange(4, 4);
        var s = AIPlanQueue.Salvage(rest, bag, hostSeen);
        Program.Check(s.Count == 4 && s[0].Outcome == SalvageOutcome.Pending && s[1].Outcome == SalvageOutcome.Pending && s[2].Outcome == SalvageOutcome.Pending
            && s[3].Outcome == SalvageOutcome.NotInBag && s[3].Why == "가방에 없음" && s[0].Count == 1 && s[0].Key == "host",
            "SALV user play: helm, armor, pants are given first; the sword is not in the bag");
        Program.Check(AIPlanQueue.Salvage(plan.GetRange(3, 5), bag, hostSeen).Count == 4, "SALV: only give steps are picked (the craft step left in the rest is not)");
        var unseen = AIPlanQueue.Salvage(rest, bag, to => false);
        Program.Check(unseen[0].Outcome == SalvageOutcome.Kept && unseen[0].Why == "받는 사람이 안 보임" && unseen[3].Outcome == SalvageOutcome.NotInBag && !AIPlanQueue.AnyToGive(unseen),
            "SALV: the recipient not in view — kept in the bag (not looked for, design 11장), nothing to give");
        Program.Check(!AIPlanQueue.AnyToGive(AIPlanQueue.Salvage(rest, null, hostSeen)) && AIPlanQueue.Salvage(null, bag, hostSeen).Count == 0, "SALV: no bag, no rest: nothing");

        // counts: at most what the bag has, and what an earlier give takes is not there for a later one
        var bars = AIPlanQueue.Salvage(new[] { Give("CopperBar", 5, "host") }, bag, hostSeen);
        Program.Check(bars[0].Outcome == SalvageOutcome.Pending && bars[0].Count == 2, "SALV: give CopperBar 5 with 2 in the bag gives 2 (what it can)");
        var twice = AIPlanQueue.Salvage(new[] { Give("CopperHelm", 1, "host"), Give("CopperHelm", 1, "Luminous") }, bag, to => true);
        Program.Check(twice[0].Outcome == SalvageOutcome.Pending && twice[1].Outcome == SalvageOutcome.NotInBag, "SALV: one helm, two gives: the second has none left");
        var other = AIPlanQueue.Salvage(new[] { Give("CopperHelm", 1, "Luminous"), Give("CopperHelm", 1, "host") }, bag, hostSeen);
        Program.Check(other[0].Outcome == SalvageOutcome.Kept && other[1].Outcome == SalvageOutcome.Pending, "SALV: a give kept for an unseen recipient leaves the item for a seen one");
        var noCount = AIPlanQueue.Salvage(new[] { Give("CopperHelm", -1, "host"), Give("null", 1, "host"), Give("none", 1, "host") }, bag, hostSeen);
        Program.Check(noCount[0].Outcome == SalvageOutcome.Pending && noCount[0].Count == 1 && noCount[1].Outcome == SalvageOutcome.NotInBag && noCount[2].Outcome == SalvageOutcome.NotInBag,
            "SALV: a give without a count gives 1 (as AIInventory.CheckGoal); no item: not in the bag");
        Program.Check(AIPlanQueue.RecipientKey("host") == AIPlanQueue.RecipientKey("호스트") && AIPlanQueue.RecipientKey(" Luminous") == AIPlanQueue.RecipientKey("luminous")
            && AIPlanQueue.RecipientKey("host") != AIPlanQueue.RecipientKey("Luminous"), "SALV: host / 호스트 are one person; names without case");
        var seenOnce = 0;
        var unseenLater = AIPlanQueue.Salvage(new[] { Give("CopperHelm", 1, "Luminous"), Give("CopperBreastArmor", 1, "luminous") }, bag, to => seenOnce++ > 0);
        Program.Check(unseenLater[0].Outcome == SalvageOutcome.Kept && unseenLater[1].Outcome == SalvageOutcome.Kept, "SALV: once a recipient is not in view its other gives are kept too");

        // the state (검수 C3): the plan stays active with its own source; a failed give does not salvage again
        var q = new AIPlanQueue();
        Program.Check(!q.BeginSalvage("x", s), "SALV: no plan, no salvage");
        q.Set("llm:a#7", plan);
        for (int i = 0; i < 3; i++) q.Advance();   // the sword step (index 3) runs and fails
        s = AIPlanQueue.Salvage(q.Rest(), bag, hostSeen);
        Program.Check(q.BeginSalvage("craft CopperSword 1: 막힘", s) && q.Salvaging && q.Active && q.Owns("llm:a#7") && q.Current.Item == "CopperSword"
            && !AIPlanRules.PlanOrphaned(q.Active, false, true, "llm:a#7", q.Source),
            "SALV C3: salvaging keeps the plan active under its source; a give goal of that source is not an orphan");
        Program.Check(!q.BeginSalvage("again", AIPlanQueue.Salvage(q.Rest(), bag, hostSeen)), "SALV C3: a give that fails while salvaging does not salvage again");
        var passed = new List<SalvageGive>();
        var g1 = q.NextSalvage(passed);
        Program.Check(g1 != null && g1.Item == "CopperHelm" && q.SalvageNow == g1 && passed.Count == 0, "SALV: the first give runs (plan order)");
        q.SalvageEnded(SalvageOutcome.Given, "", false);
        g1.Name = "Luminous";
        var g2 = q.NextSalvage(passed);
        Program.Check(g2 != null && g2.Item == "CopperBreastArmor" && q.SalvageNow == g2, "SALV: a give done, the next one");
        q.SalvageEnded(SalvageOutcome.Kept, "40초 안에 끝나지 않음", true);   // and the host went out of view
        var g3 = q.NextSalvage(passed);
        Program.Check(g3 == null && passed.Count == 1 && passed[0].Item == "CopperPantsArmor" && passed[0].Outcome == SalvageOutcome.Kept && passed[0].Why == "받는 사람이 안 보이게 됨",
            "SALV C3: the recipient went out of view — the rest of their gives are passed over, kept in the bag");
        Program.Check(g2.Line == "salvage give CopperBreastArmor 1 -> host skip(40초 안에 끝나지 않음)" && g1.Line == "salvage give CopperHelm 1 -> Luminous ok",
            "SALV 8장: the log line 'salvage give <item> n -> <recipient> ok|skip(<why>)|floor': " + g1.Line);
        string json = q.ReportJson(x => x);
        Program.Check(json.StartsWith("{\"stopped\":{\"at\":\"craft CopperSword 1\"") && json.Contains("멈추기 전에 건넬 것 먼저 하는 중") && json.Contains("먼저 건넴: CopperHelm 1 → Luminous")
            && !json.Contains("\"now\"") && !json.Contains("\"give CopperHelm 1 host\"") && json.Contains("\"give CopperBreastArmor 1 host\"") && json.Contains("\"give CopperSword 1 host\""),
            "SALV 검수 1 함께 6: a report sent while giving first shows the plan stopped (no 'now'; why with the gives so far; left without the give already given): " + json);
        string sum = q.FinishSalvage();
        Program.Check(!q.Salvaging && !q.Active && q.StoppedWhy == "craft CopperSword 1: 막힘" && q.StoppedAt?.Item == "CopperSword" && q.StoppedRest.Count == 3
            && !q.StoppedRest.Exists(st => st.Item == "CopperHelm") && q.StoppedRest.Exists(st => st.Item == "CopperBreastArmor"),
            "SALV: when the gives are done the plan stops as it would have (the step it stopped at, the why); 검수 1 함께 5: stopped.left without the give already given");
        Program.Check(sum == "먼저 건넴: CopperHelm 1 → Luminous(받는 사람 가방 증가로 확인). 가방에 둠: CopperBreastArmor 1 (host: 40초 안에 끝나지 않음), CopperPantsArmor 1 (host: 받는 사람이 안 보이게 됨)",
            "SALV 1-1: the report words name what was given and what stays in the bag (a give not in the bag is not named): " + sum);
        Program.Check(q.FinishSalvage() == null && q.TakeSalvageLeft() == null, "SALV: finishing twice does nothing; a finished salvage leaves no cut words");

        var f = new SalvageGive { Item = "CopperHelm", Count = 1, To = "host", Name = "Luminous", Outcome = SalvageOutcome.Floor, Why = "수령 확인 안 됨" };
        Program.Check(f.Line == "salvage give CopperHelm 1 -> Luminous floor" && AIPlanQueue.SalvageSummary(new[] { f }) == "바닥에 둠: CopperHelm 1 (Luminous 곁, 수령 확인 안 됨)"
            && AIPlanQueue.SalvageSummary(new SalvageGive[0]) == null && AIPlanQueue.SalvageSummary(new[] { s[3] }) == null,
            "SALV 1-1: what lies on the floor is told '바닥에 둠'; nothing given or kept: no words");

        // a new answer while salvaging wins (검수 C3): set / stop (hold, /ai goal) / clear (/ai stop) drop the salvage
        foreach (var how in new[] { "set", "stop", "clear" })
        {
            var p = new AIPlanQueue();
            p.Set("llm:a#8", plan);
            for (int i = 0; i < 3; i++) p.Advance();
            p.BeginSalvage("막힘", AIPlanQueue.Salvage(p.Rest(), bag, hostSeen));
            p.NextSalvage(); p.SalvageEnded(SalvageOutcome.Given, "", false); p.NextSalvage();
            if (how == "set") p.Set("llm:a#9", new[] { new PlanStep("follow", null, 0) });
            else if (how == "stop") p.Stop("hold: 기다려");
            else p.Clear();
            string left = p.TakeSalvageLeft();
            Program.Check(!p.Salvaging && p.SalvageNow == null && left != null && left.StartsWith("먼저 건넴: CopperHelm 1 → host") && left.Contains("가방에 둠: CopperBreastArmor 1 (host: ")
                && left.Contains("CopperPantsArmor 1 (host: ") && p.TakeSalvageLeft() == null
                && (how != "set" || (p.Active && p.Source == "llm:a#9" && p.StoppedWhy == null)) && (how != "stop" || (p.StoppedWhy == "hold: 기다려" && p.StoppedAt?.Item == "CopperSword")),
                $"SALV C3: a {how} while salvaging wins; what was not given goes to the next report once as '가방에 둠': {left}");
        }
        var plain = new AIPlanQueue(); plain.Set("llm:a#1", plan); plain.Stop("x"); plain.Set("llm:a#2", plan); plain.Clear();
        Program.Check(plain.TakeSalvageLeft() == null && !plain.Salvaging, "SALV switch off: without BeginSalvage, Set / Stop / Clear are as before (no words, no state)");

        // ---- 검수 1 (2026-11-12)
        // 실기 전 1: the stale rule. A plan giving first is not the plan that ran (AIPlanRules.PlanKey)
        string src = "llm:a#7", ran = AIPlanRules.PlanKey(true, false, src), giving = AIPlanRules.PlanKey(true, true, src);
        Program.Check(ran == src && AIPlanRules.PlanKey(false, false, src) == null && AIPlanRules.PlanKey(false, true, src) == null && giving != src,
            "SALV 검수 1 실기 전 1: the plan key — the source while it runs (as before: switch off), null when stopped, another key while giving first");
        string nowGiving = AIPlanRules.PlanNow(true, giving, null, true);
        Program.Check(AIPlanRules.RevStale(5, 6, ran, nowGiving) && AIPlanRules.OnStale(true, "periodic", "set", false) == StaleAction.Drop
            && AIPlanRules.OnStale(true, "host_said", "set", false) == StaleAction.AskAgain && AIPlanRules.OnStale(true, "host_said", "keep", false) == StaleAction.Apply,
            "SALV 검수 1 실기 전 1: an answer written while the plan ran, arriving while it gives first, is stale — not the host's: dropped; the host's set: asked again (as when it had stopped at once)");
        Program.Check(!AIPlanRules.RevStale(6, 8, giving, nowGiving), "SALV 검수 1: an answer to a report sent while giving first is not stale for the give goals that follow one another");
        Program.Check(AIPlanRules.RevStale(6, 8, giving, AIPlanRules.PlanNow(false, AIPlanRules.PlanKey(false, false, null), null, false)),
            "SALV 검수 1: once the plan has stopped (the gives done) such an answer is stale (its stop report goes)");
        Program.Check(!AIPlanRules.RevStale(5, 6, ran, AIPlanRules.PlanNow(true, AIPlanRules.PlanKey(true, false, src), null, true)), "SALV 검수 1: the plan going on (not giving first) is as before");

        // 함께 8: the per-tick transitions in Core (Advance) with callbacks for the world
        var a = new AIPlanQueue(); a.Set("llm:a#9", plan); for (int i = 0; i < 3; i++) a.Advance();
        var bag2 = new Dictionary<string, int> { ["CopperHelm"] = 1, ["CopperBreastArmor"] = 1, ["CopperPantsArmor"] = 1 };
        a.BeginSalvage("막힘", AIPlanQueue.Salvage(a.Rest(), bag2, hostSeen));
        var ended = new List<SalvageGive>();
        var live = new Dictionary<string, int>(bag2);
        bool seen = true; string bad = null; int checks = 0;
        Func<SalvageGive, bool> vis = x => seen;
        Func<SalvageGive, int> hv = x => live.TryGetValue(x.Item, out int n) ? n : 0;
        Func<SalvageGive, string> chk = x => { checks++; return bad; };
        var s1 = a.Advance(vis, hv, chk, false, ended);
        Program.Check(s1 != null && s1.Item == "CopperHelm" && a.SalvageNow == s1 && ended.Count == 0 && checks == 1, "SALV 함께 8: Advance starts the first give after the goal check");
        a.SalvageEnded(SalvageOutcome.Given, "", false);
        live["CopperBreastArmor"] = 0; bad = null;
        var s2 = a.Advance(vis, hv, chk, false, ended);
        Program.Check(s2 != null && s2.Item == "CopperPantsArmor" && ended.Count == 1 && ended[0].Item == "CopperBreastArmor" && ended[0].Outcome == SalvageOutcome.NotInBag,
            "SALV 함께 8: an item gone from the bag is passed over (not in the bag) and the next starts");
        a.SalvageEnded(SalvageOutcome.Given, "", false);
        Program.Check(a.Advance(vis, hv, chk, false, ended) == null && ended.Count == 1, "SALV 함께 8: nothing left — null (then FinishSalvage); the sword not in the bag was told at the start");
        var b = new AIPlanQueue(); b.Set("llm:a#10", plan); for (int i = 0; i < 3; i++) b.Advance();
        b.BeginSalvage("막힘", AIPlanQueue.Salvage(b.Rest(), bag2, hostSeen));
        ended.Clear(); seen = false;
        Program.Check(b.Advance(vis, hv, chk, false, ended) == null && ended.Count == 3 && ended[0].Why == "받는 사람이 안 보이게 됨" && ended[1].Why == "받는 사람이 안 보이게 됨",
            "SALV 함께 8: the recipient out of view — that give and the rest of theirs are passed over");
        var c = new AIPlanQueue(); c.Set("llm:a#11", plan); for (int i = 0; i < 3; i++) c.Advance();
        c.BeginSalvage("막힘", AIPlanQueue.Salvage(c.Rest(), bag2, hostSeen));
        ended.Clear(); seen = true; live = new Dictionary<string, int>(bag2); bad = "커서에 물품이 있음";
        Program.Check(c.Advance(vis, hv, chk, false, ended) == null && ended.Count == 3 && ended[0].Why == "시작할 수 없음 — 커서에 물품이 있음" && ended[0].Outcome == SalvageOutcome.Kept,
            "SALV 함께 8: a give whose goal check fails is kept in the bag and the next goes");
        var d = new AIPlanQueue(); d.Set("llm:a#12", plan); for (int i = 0; i < 3; i++) d.Advance();
        d.BeginSalvage("막힘", AIPlanQueue.Salvage(d.Rest(), bag2, hostSeen));
        ended.Clear(); bad = null;
        Program.Check(d.Advance(vis, hv, chk, true, ended) == null && ended.Count == 3 && ended.TrueForAll(x => x.Why == "다른 목표가 들어옴"), "SALV 함께 8: another goal came — every give left stays in the bag");
        var big = new AIPlanQueue(); big.Set("llm:a#14", new[] { new PlanStep("craft", "CopperSword", 1), Give("CopperBar", 5, "host") });
        big.BeginSalvage("막힘", AIPlanQueue.Salvage(big.Rest(), new Dictionary<string, int> { ["CopperBar"] = 4 }, hostSeen));
        var bs = big.Advance(vis, x => 2, chk, false, ended);
        Program.Check(bs != null && bs.Count == 2, "SALV 함께 8: the count goes down to what the bag has now");

        // 함께 3·4: WatchEnd (the give running first)
        SalvageOutcome wo; string ww;
        Program.Check(!AIPlanQueue.WatchEnd(true, false, false, false, 99f, 0, 999, out wo, out ww), "SALV 함께 3: a give confirmed is left to its normal completion");
        Program.Check(AIPlanQueue.WatchEnd(false, true, true, true, 0f, 1, 1, out wo, out ww) && wo == SalvageOutcome.Floor, "SALV 함께 3: the skill noted the floor — floor, at once (even in a fight)");
        Program.Check(!AIPlanQueue.WatchEnd(false, false, false, true, 99f, 0, AIPlanQueue.SalvageStepSeconds + 1, out wo, out ww),
            "SALV 함께 3: after the drop the step limit waits for the skill's receipt limit (not counted 'in the bag')");
        Program.Check(AIPlanQueue.WatchEnd(false, false, false, true, 0f, 0, AIPlanQueue.SalvageStepSeconds + AIGiveLimits.ReceiptSeconds + 0.1f, out wo, out ww) && wo == SalvageOutcome.Floor,
            "SALV 함께 3: a drop still unconfirmed past both limits counts on the floor");
        Program.Check(AIPlanQueue.WatchEnd(false, false, false, false, AIPlanQueue.UnseenSeconds, 1, 1, out wo, out ww) && wo == SalvageOutcome.Kept && ww == "받는 사람이 안 보이게 됨",
            "SALV 함께 4: the recipient out of view 3 s — the next one, not after 40 s");
        Program.Check(!AIPlanQueue.WatchEnd(false, false, false, false, 0.02f, 1, 1, out wo, out ww) && !AIPlanQueue.WatchEnd(false, false, false, false, AIPlanQueue.UnseenSeconds - 0.01f, 1, 10, out wo, out ww)
            && AIPlanQueue.UnseenSeconds == 3f,
            "SALV 반영 확인 1: a recipient out of view for a tick (a wall corner on the way) or under 3 s does not end the give");
        Program.Check(AIPlanQueue.WatchEnd(false, false, false, false, 2f, 0, 1, out wo, out ww) && wo == SalvageOutcome.NotInBag
            && AIPlanQueue.WatchEnd(false, false, false, false, 2f, 1, AIPlanQueue.SalvageStepSeconds + 1, out wo, out ww) && wo == SalvageOutcome.Kept && ww == "40초 안에 건네지 못함",
            "SALV 반영 확인 1: briefly out of view, the other ends still hold (bag empty, the step limit)");
        Program.Check(AIPlanQueue.WatchEnd(false, false, false, false, 0f, 0, 1, out wo, out ww) && wo == SalvageOutcome.NotInBag, "SALV 함께 4: the bag empty (no drop sent) — the next one at once");
        Program.Check(!AIPlanQueue.WatchEnd(false, false, false, false, 0f, 1, AIPlanQueue.SalvageStepSeconds, out wo, out ww)
            && AIPlanQueue.WatchEnd(false, false, false, false, 0f, 1, AIPlanQueue.SalvageStepSeconds + 0.1f, out wo, out ww) && wo == SalvageOutcome.Kept && ww == "40초 안에 건네지 못함"
            && !AIPlanQueue.WatchEnd(false, false, true, false, 99f, 0, 999, out wo, out ww),
            "SALV: the step limit 40 s; nothing is cut in a close fight");

        // 실기 전 1: a cut stops the plan where it would have, with the gives so far
        var k = new AIPlanQueue(); k.Set("llm:a#15", plan); for (int i = 0; i < 3; i++) k.Advance();
        k.BeginSalvage("craft CopperSword 1: 막힘", AIPlanQueue.Salvage(k.Rest(), bag2, hostSeen));
        k.NextSalvage(); k.SalvageEnded(SalvageOutcome.Given, "", false); k.NextSalvage();
        string cutSum = k.CutSalvage("새 계획을 받아 건네지 않음");
        Program.Check(!k.Salvaging && !k.Active && k.StoppedWhy == "craft CopperSword 1: 막힘" && k.StoppedAt?.Item == "CopperSword" && k.StoppedRest.Count == 3 && k.TakeSalvageLeft() == null
            && cutSum == "먼저 건넴: CopperHelm 1 → host(받는 사람 가방 증가로 확인). 가방에 둠: CopperBreastArmor 1 (host: 새 계획을 받아 건네지 않음), CopperPantsArmor 1 (host: 새 계획을 받아 건네지 않음)",
            "SALV 검수 1 실기 전 1: a cut stops the plan as it would have stopped (its why, step, rest) and returns the words; nothing left for the safety net: " + cutSum);

        // 작은 것 2: BeginSalvage counts a give kept for an unseen recipient (a list not from Salvage too)
        var m = new AIPlanQueue(); m.Set("llm:a#16", plan); for (int i = 0; i < 3; i++) m.Advance();
        var manual = new List<SalvageGive> { new SalvageGive { Item = "A", Count = 1, To = "x", Key = "x", Outcome = SalvageOutcome.Kept, Why = "받는 사람이 안 보임" }, new SalvageGive { Item = "B", Count = 1, To = "x", Key = "x" }, new SalvageGive { Item = "C", Count = 1, To = "y", Key = "y" } };
        var mp = new List<SalvageGive>();
        Program.Check(m.BeginSalvage("x", manual) && m.NextSalvage(mp)?.Item == "C" && mp.Count == 1 && mp[0].Item == "B", "SALV 작은 것 2: a recipient unseen at the start has the rest of their gives passed over");

        // the give skill's limits (design 2-5 규칙 3)
        Program.Check(AIGiveLimits.Over(false, false, 999, 0) == null && AIGiveLimits.Over(false, true, 999, 999) == null, "SALV give limits: switch off — none (the observation lines only, as before)");
        Program.Check(AIGiveLimits.Over(true, false, 20f, 0) == null && AIGiveLimits.Over(true, false, 20.1f, 0) == "approach", "SALV give limits: no recipient within a tile 20 s after the start: failed");
        Program.Check(AIGiveLimits.Over(true, true, 30f, 6f) == null && AIGiveLimits.Over(true, true, 30f, 6.1f) == "receipt", "SALV give limits: no receipt 6 s after the drop: failed (the approach limit no longer counts)");
        Program.Check(AIGiveLimits.FloorWords("CopperHelm", 1, "Luminous") == "바닥에 둠: CopperHelm 1 (Luminous 곁, 수령 확인 안 됨)", "SALV give limits: the floor words");
    }
}
