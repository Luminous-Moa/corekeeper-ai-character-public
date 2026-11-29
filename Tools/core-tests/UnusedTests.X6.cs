// 안 쓰는 물건 정리 X6 (design.md 4-2 · 4-3 · 2-7, 7-2 X6 받기 1 ~ 10): the answer's "gear" (Core/AIPlanProtocol.cs · AIUnusedAsk.cs) taken by
// value, the asking member's lease (Q6 (a)), the asked table's lines put back, the how words — and the wiring of the report and the answer's end
// (AIPlanner.BagTidy.cs · AIPlanner.Unused.cs) read from the sources (the order of the calls only; the rules are the values above).
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class UnusedTests
{
    static GearLines AskedLines(GearFacts f) => AIUnusedGear.Lines(f, p => p.At == GearAt.Bag && p.Owner == f.Me && !p.Guard || p.At == GearAt.Chest);

    public static void RunX6()
    {
        // the answer's form (bridge and mod alike)
        var a1 = AIPlanProtocol.Read("{\"ok\":true,\"error\":null,\"answer\":{\"decision\":\"keep\",\"gear\":{\"u1\":\"unused\",\"u2\":\" Keep \",\"u3\":\"SHARE\",\"u4\":\"drop\",\"x1\":\"keep\",\"u12345\":\"keep\",\"u5\":true}}}").Answer;
        Check(a1.Gear.Count == 3 && a1.Gear["u1"] == "unused" && a1.Gear["u2"] == "keep" && a1.Gear["u3"] == "share" && a1.GearBad.Count == 4
            && AIPlanProtocol.Read("{\"ok\":true,\"error\":null,\"answer\":{\"decision\":\"keep\"}}").Answer.Gear == null,
            "X6-10 the answer's gear: u keys, keep / share / unused (case, spaces off), the rest named bad; no gear → null (as before)");

        var f = Scene3(); f.Pieces.Add(P("TinMiningPick", "MiningPick", 60, GearAt.Chest, "", 4, 100, 100, Box, -5, -1));
        var gl = AskedLines(f);
        var asked = new AIUnusedAsked(); asked.Asked(41, gl, 100f);
        // u1 bag 100% slot 8 · u2 chest 70% · u3 bag 12% slot 7 · u4 bag Wood slot 9 · TinMiningPick chest (u0 order by value: the chest Tin first)
        var order = asked.Shown.ToDictionary(kv => kv.Key, kv => kv.Value.Key);
        string U(Func<AskedPiece, bool> w) => asked.Shown.First(kv => w(kv.Value)).Key;
        string uTin = U(x => x.AtChest && x.Item == "TinMiningPick"), uBag8 = U(x => !x.AtChest && x.Slot == 8), uBag7 = U(x => !x.AtChest && x.Slot == 7), uWood = U(x => !x.AtChest && x.Item == "WoodMiningPick"), uChestCu = U(x => x.AtChest && x.Item == "CopperMiningPick");
        GearPiece Now(AskedPiece ap) => f.Pieces.Find(p => p.Key == ap.Key && (ap.AtChest ? p.At == GearAt.Chest : p.At == GearAt.Bag));
        // 1 · 10 this report's numbers; the three values on bag pieces; a chest piece's share read as keep; the best piece taken (Q3 (a))
        var g = new Dictionary<string, string> { [uBag7] = "unused", [uBag8] = "share", [uWood] = "keep", [uChestCu] = "share", [uTin] = "unused", ["u9"] = "keep" };
        var r = AIUnusedAsk.Take(asked, 41, g, new List<string> { "x1" }, Now);
        Judge V(string u) => r.Taken.First(t => t.u == u).v;
        Check(V(uBag7) == Judge.Unused && V(uBag8) == Judge.Share && V(uWood) == Judge.Use && V(uChestCu) == Judge.Use && V(uTin) == Judge.Unused && r.Refused.Any(x => x.u == "u9" && x.why == "이 보고 번호 아님") && r.Refused.Any(x => x.u == "x1"),
            $"X6-1 · 10 · Q3 (a): bag keep · share · unused taken (씀 · 나눔 · 안씀), a chest piece's share = keep, the kind's best (Tin +60) taken as unused, u9 not this report's: {r.Event}");
        Check(r.Event.StartsWith("gear: ") && r.Event.Contains(" 받음(옮김 기다림)") && r.Event.Contains($"{uChestCu} 나눔 = 그대로 둠") && r.Event.Contains($"{uWood} 씀") && r.Event.Contains("u9 거절(이 보고 번호 아님)") && r.NoAnswer.Count == 0,
            "X6-10 the event: the marks '받음(옮김 기다림)' (묶음 ③), keep 씀, a chest share 그대로 둠, the refused by number and why");
        // 2 another member's numbers (another report) — every one refused, nothing judged
        var r2 = AIUnusedAsk.Take(asked, 42, new Dictionary<string, string> { ["u1"] = "unused" }, null, Now);
        Check(r2.Taken.Count == 0 && r2.Refused.Single().why == "이 보고 번호 아님" && r2.NoAnswer.Count == 0, "X6-2 an answer to another report (another member's numbers): refused, nothing judged");
        // 3 the piece changed: gone, or its durability above the shown one (another piece came into the slot)
        var f3 = Scene3(); f3.Pieces.Add(P("TinMiningPick", "MiningPick", 60, GearAt.Chest, "", 4, 100, 100, Box, -5, -1));
        f3.Pieces.RemoveAll(p => p.At == GearAt.Bag && p.Slot == 7 && p.Owner == "Grok"); f3.Pieces.Find(p => p.At == GearAt.Bag && p.Slot == 9 && p.Owner == "Grok").Amount = 95;
        var r3 = AIUnusedAsk.Take(asked, 41, new Dictionary<string, string> { [uBag7] = "unused", [uWood] = "unused" }, null, ap => f3.Pieces.Find(p => p.Key == ap.Key && (ap.AtChest ? p.At == GearAt.Chest : p.At == GearAt.Bag)));
        Check(r3.Taken.Count == 0 && r3.Refused.Any(x => x.u == uBag7 && x.why == "그 칸에 없음") && r3.Refused.Any(x => x.u == uWood && x.why.StartsWith("다른 조각")) && r3.NoAnswer.Count == 3,
            $"X6-3 the piece gone or its durability up: refused; the shown ones not answered are 'no answer' ({r3.NoAnswer.Count})");
        // 4 a guarded piece (now in hand) or a plan's piece: keep only; keep taken
        var f4 = Scene3(); f4.Pieces.Add(P("TinMiningPick", "MiningPick", 60, GearAt.Chest, "", 4, 100, 100, Box, -5, -1));
        f4.Pieces.Find(p => p.At == GearAt.Bag && p.Slot == 8 && p.Owner == "Grok").Guard = true; f4.Pieces.Find(p => p.At == GearAt.Bag && p.Slot == 9 && p.Owner == "Grok").PlanUse = "남은 단계 give WoodMiningPick";
        var r4 = AIUnusedAsk.Take(asked, 41, new Dictionary<string, string> { [uBag8] = "unused", [uWood] = "share", [uBag7] = "keep" }, null, ap => f4.Pieces.Find(p => p.Key == ap.Key && (ap.AtChest ? p.At == GearAt.Chest : p.At == GearAt.Bag)));
        Check(r4.Refused.Any(x => x.u == uBag8 && x.why.Contains("keep만")) && r4.Refused.Any(x => x.u == uWood && x.why == "남은 단계 give WoodMiningPick가 씀 — keep만") && r4.Taken.Single().u == uBag7 && r4.Taken.Single().v == Judge.Use,
            "X6-4 · 2-7: a piece now guarded (in hand) or a plan's piece refuses share / unused (keep only); keep taken");
        // the cap: 21st on refused
        var many = new Dictionary<string, string>(); for (int i = 1; i <= 22; i++) many["u" + i] = "keep";
        Check(AIUnusedAsk.Take(asked, 41, many, null, Now).Refused.Count(x => x.why == "20개 넘음") == 2, "X6 the 21st gear entry on is refused (20 at most)");
        // 5 the asking member (Q6 (a))
        var lease = new UnusedAskLease(); long t = 1_000_000;
        bool first = lease.Try("main", "Gemini", t), second = lease.Try("main", "Grok", t + 1);
        lease.Look("main", "Gemini", true, true, t + UnusedAskLease.LeaseMs - 10);   // 고침 1: a report that may carry the gear lines renews
        bool kept = lease.Try("main", "Grok", t + UnusedAskLease.LeaseMs + 5) == false && lease.Holder("main", t + UnusedAskLease.LeaseMs + 5) == "Gemini";
        bool lapsed = lease.Try("main", "Grok", t + 2 * UnusedAskLease.LeaseMs + 10);
        lease.Release("main", "Grok"); bool left = lease.Holder("main", t + 2 * UnusedAskLease.LeaseMs + 11) == null && lease.Try("main", "ChatGPT", t + 2 * UnusedAskLease.LeaseMs + 12);
        Check(first && !second && kept && lapsed && left, "X6-5 Q6 (a): the first member asks; two at once → one; renewed at each report that may carry the gear lines; 15 min with none → another; the holder leaving → the next");
        // 6 a dropped answer puts the lines back (the same lines show again; the next report retries them once — the bag's mark, BagStash.TakeAsk)
        var asked6 = new AIUnusedAsked(); bool s0 = asked6.Shows(gl.Sig, 100f); asked6.Asked(50, gl, 100f);
        bool hidden = !asked6.Shows(gl.Sig, 200f); asked6.Dropped();
        bool back = asked6.Shows(gl.Sig, 200f) && asked6.Report == -1 && asked6.Shown.Count == 0;
        asked6.Asked(51, gl, 300f); asked6.Taken(); bool takenHides = !asked6.Shows(gl.Sig, 400f) && asked6.Shows(gl.Sig, 300f + AIBagTidy.SigSeconds);
        var led = new AIBagStash(); led.Asked(50, null, null, 0, 100f, "plan_done"); led.AskDropped(); string k6 = led.TakeAsk("retry", false), k6b = led.TakeAsk("retry", false);
        Check(s0 && hidden && back && takenHides && k6 == "retry" && k6b == null, "X6-6 a dropped answer: the gear lines and their 30-minute signature back, the very next retry once (a gear-only report too); taken: hidden 30 min");
        // 8 the how: one how, each part only with its lines
        string hb = AIBagTidy.HowOf(true, false), hg = AIBagTidy.HowOf(false, true), hbg = AIBagTidy.HowOf(true, true);
        Check(AIBagTidy.How == hb && hb == AIBagTidy.HowBag + " " + AIBagTidy.HowTail && !hg.Contains("stash") && hg.Contains("\"gear\"") && hg.Contains("상자 조각: keep=그대로 둠") && !hg.Contains("다음 빌드")
            && hbg.Contains("stash") && hbg.Contains("\"gear\"") && hbg.Split(new[] { AIBagTidy.HowTail }, StringSplitOptions.None).Length == 2,
            $"X6-8 how: the bag part as 묶음 ① (its bytes), the gear part only with gear lines ({hg.Length} chars), both once with one tail");

        // ---- the wiring (sources)
        string bt = BagTidyTests.Src("AIPlanner.BagTidy.cs"), un = BagTidyTests.Src("AIPlanner.Unused.cs"), pr = BagTidyTests.Src("AIPlanReport.cs"), pl = BagTidyTests.Src("AIPlanner.cs");
        int rep = bt.IndexOf("internal static string BagTidyReport(", StringComparison.Ordinal), cond = bt.IndexOf("if (inMain && !HostHoldOpen && kind != null)", rep, StringComparison.Ordinal);
        int lines = bt.IndexOf("var gear = UnusedGearLines(server, player, reportId, trigger, retry, asker, now);", rep, StringComparison.Ordinal), hint = bt.IndexOf("foreach (var g in AIBagTidy.OpenGraves(", rep, StringComparison.Ordinal);
        Check(rep > 0 && bt.IndexOf("string kind = led.TakeAsk(", rep, StringComparison.Ordinal) < cond && cond < lines && lines < hint && bt.Substring(rep, cond - rep).Contains("bool asker = UnusedAsker(inMain, inMain && !HostHoldOpen && kind != null);"),
            "X6-7 · Q6: the gear lines on the same two triggers (and the retry) as the bag lines, in the main base, never while the host's stop is open; the asking member looked at on every report");
        Check(bt.Contains("string how = AIBagTidy.HowFor(gear.Count, showBag || showSoon, psig != null, AIFillCrossGame.KeepOn);")
              && AIBagTidy.HowFor(0, true, false) == AIBagTidy.How && AIBagTidy.HowFor(3, true, false) == AIBagTidy.HowOf(true, true) && AIBagTidy.HowFor(3, false, false) == AIBagTidy.HowOf(false, true)   /* 재검수 3: HowFor, the same how with no put rows */
              && AIBagTidy.HowFor(0, true, false, false) == AIBagTidy.HowFor(false) && AIBagTidy.HowFor(0, true, false, true) == AIBagTidy.HowFor(true) && AIBagTidy.HowFor(3, true, false, true) == AIBagTidy.HowOf(true, true, true)   /* crossfill X5 (FC15): blockkeep off = before, on = the 200 blocks said */
              && bt.Contains(",\\\"gear\\\":[") && bt.Contains("AIShare.TidyAskRows("),
            "X6-8 the report: how as 묶음 ① without gear lines, \"gear\":[…] when there are some; the bag rows read for the ask");
        int stash = bt.IndexOf("private static void BagTidyStash(", StringComparison.Ordinal), end = bt.IndexOf("private static void BagTidyAnswerEnd(int report, bool taken)", StringComparison.Ordinal);
        int pending = bt.IndexOf("UnusedGearPending(an, talkOnly);", stash, StringComparison.Ordinal);
        Check(stash > 0 && pending > stash && pending < bt.IndexOf("if (talkOnly)", stash, StringComparison.Ordinal)
            && end > 0 && bt.IndexOf("UnusedAnswerEnd(report, taken);", end, StringComparison.Ordinal) > end,
            "X6-6 the answer's gear held at Apply (TalkOnly / refusedAll reach it too) and taken at the answer's end (BagTidyAnswerEnd: taken, or put back)");
        Check(un.Contains("if (action == AskEndAct.Drop)") && un.Contains("asked.Dropped();") && un.Contains("AIUnusedAsk.Take(asked, report, gear, bad, Now)") && un.Contains("j.Answer(t.p, t.v,") && un.Contains("j.NoAnswer(p,") && un.Contains("UNUSED-ASK #{report} gear={pieces} answered={answered}"),
            "X6-6 · 9 the answer's end: not taken or stale twice → lines back; taken → judged (no value: no answer); one UNUSED-ASK line per report with gear lines");
        Check(un.Contains("asker && p.At == GearAt.Chest") && un.Contains("p.At == GearAt.Bag && p.Owner == f.Me") && un.Contains("j.Due(p, AIUnusedGear.KindBest(f.Pieces, p.Kind), unix)") && un.Contains("!retry && !asked.Shows(gl.Sig, now)"),
            "X6 the lines: my bag pieces, the chest pieces for the asking member only, due by the ledger (Q2 (a)), the 30-minute signature (not for the retry)");
        Check(pl.Contains("S.BagStash.Clear();\n            S.UnusedAsked.Clear();") && bt.Contains("AITestSwitches.ChestSortActive && S.HostHeld || AITestControl.Held"),
            "X6 reset clears the bag and asked numbers together; the host stop follows chest sorting and the test hold");
    }
}
