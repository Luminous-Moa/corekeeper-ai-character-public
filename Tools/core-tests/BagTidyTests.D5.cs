// 가방 남김 D5 (live-result-2.md, 사용자 결정 2026-11-25 "그렇게 하자"): a plan's stash names outlive the plan — carried (unbound,
// UnboundSeconds) through its end (T1 or not), through the next set answer that does not name them, overwritten by one that does, gone
// after 60 minutes; the 정리 전용 대기 ⑥ (TidyAt.Idle, no plan) keeps them. The LLM-facing words say so.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BagTidyTests
{
    public static void RunD5()
    {
        var keep = new Dictionary<string, int> { ["HeartBerrySeed"] = AIBagStash.AllStay, ["BombPepperSeed"] = 2 };
        // 1. the plan ends with its T1 (plan_done → PlanEnded): the names stay, unbound — ⑥ ("" no plan) and a later plan read them
        var a = new AIBagStash(); a.Set("llm:claude#1", keep, "set #1", 100f);
        a.PlanEnded("llm:claude#1", 500f);
        Check(a.KeepFor("HeartBerrySeed", "", 501f) == AIBagStash.AllStay && a.KeepFor("BombPepperSeed", "", 501f) == 2 && a.KeepFor("HeartBerrySeed", "llm:claude#2", 501f) == AIBagStash.AllStay
              && a.Names.All(kv => kv.Value.Plan == "" && kv.Value.At == 500f),
            "D5-1 plan_done (T1): the plan's names carried — unbound from its end, read by ⑥ and the next plan");
        // 2. no T1: a step failed / stopped / hold — the plan no longer runs; Carry (every tidy, report and the 5 s tick) carries them
        var b = new AIBagStash(); b.Set("llm:claude#1", keep, "set #1", 100f);
        b.Carry("llm:claude#1", 200f);
        bool stillBound = b.Names.All(kv => kv.Value.Plan == "llm:claude#1");
        b.Carry(null, 600f);
        Check(stillBound && b.KeepFor("HeartBerrySeed", "", 601f) == AIBagStash.AllStay && b.Names.All(kv => kv.Value.Plan == "" && kv.Value.At == 600f),
            "D5-2 plan_step_failed / stop (no T1): the running plan's names stay bound; once it no longer runs they are carried from then");
        // 3. the next set answer without stash keeps them; one with other names adds; 4. a new stash of the same item overwrites it
        b.Set("llm:claude#3", new Dictionary<string, int>(), "set #3", 700f);
        bool afterEmpty = b.KeepFor("HeartBerrySeed", "llm:claude#3", 701f) == AIBagStash.AllStay && b.KeepFor("BombPepperSeed", "llm:claude#3", 701f) == 2;
        b.Set("llm:claude#4", new Dictionary<string, int> { ["Wood"] = 3 }, "set #4", 800f);
        bool afterOther = b.KeepFor("HeartBerrySeed", "llm:claude#4", 801f) == AIBagStash.AllStay && b.KeepFor("Wood", "llm:claude#4", 801f) == 3;
        b.Set("llm:claude#5", new Dictionary<string, int> { ["HeartBerrySeed"] = 0 }, "set #5", 900f);
        bool overwritten = b.KeepFor("HeartBerrySeed", "llm:claude#5", 901f) == 0 && b.KeepFor("BombPepperSeed", "llm:claude#5", 901f) == 2;
        Check(afterEmpty && afterOther && overwritten,
            $"D5-3/4 a set without stash keeps the carried names ({afterEmpty}), another name adds ({afterOther}), the same item named again overwrites ({overwritten})");
        // 5. 60 minutes after the carry they go (Expire), the rest stays
        b.Expire(600f + AIBagStash.UnboundSeconds + 1f);
        Check(!b.Named("BombPepperSeed", "llm:claude#5", 600f + AIBagStash.UnboundSeconds + 1f) && b.KeepFor("HeartBerrySeed", "llm:claude#5", 600f + AIBagStash.UnboundSeconds + 1f) == 0,
            "D5-5 a carried name goes 60 min after its plan ended; the new plan's own name stays");
        // 6. ⑥ (TidyAt.Idle, no plan): the carried false keeps all, the carried 2 keeps 2; a seed not named is put (the default)
        var c = new AIBagStash(); c.Set("llm:claude#1", keep, "set #1", 100f); c.Carry(null, 300f);
        var rows = new List<TidyItem> {
            On("HeartBerrySeed", ShareKind.Seed, 6, stash: c.KeepFor("HeartBerrySeed", "", 301f)),
            On("BombPepperSeed", ShareKind.Seed, 4, stash: c.KeepFor("BombPepperSeed", "", 301f)),
            On("RootSeed", ShareKind.Seed, 3, stash: c.KeepFor("RootSeed", "", 301f)) };
        string six = Txt(AIShareRules.TidyPlan(rows, null, AIShareRules.TidyAt.Idle));
        Check(six == "BombPepperSeed:2/keep2,RootSeed:3/keep0", $"D5-6 ⑥ keeps the carried names: HeartBerrySeed stays, BombPepperSeed 2 stays, RootSeed goes ({six})");
        // 7. a later plan's need still protects what its steps use (as before)
        var need = new List<TidyItem> { On("BombPepperSeed", ShareKind.Seed, 6, stash: 2, need: 3) };
        Check(Txt(AIShareRules.TidyPlan(need, null, AIShareRules.TidyAt.T1)) == "BombPepperSeed:1/keep5", "D5-7 the plan need comes on top of the carried keep (3 + 2 stay)");
        // 8. full ledger: the oldest carried names go first for a new answer's names
        var d = new AIBagStash(); var old = new Dictionary<string, int>(); for (int i = 0; i < AIBagStash.MaxItems; i++) old["Old" + i.ToString("D2")] = 0;
        d.Set("llm:x#1", old, "set", 10f); d.Carry(null, 20f);
        var over = d.Set("llm:x#2", new Dictionary<string, int> { ["New1"] = 0, ["New2"] = 1 }, "set", 30f);
        Check(d.Count == AIBagStash.MaxItems && d.KeepFor("New2", "llm:x#2", 31f) == 1 && !d.Named("Old00", "", 31f) && !d.Named("Old01", "", 31f) && d.Named("Old02", "", 31f),
            "D5-8 a full ledger: the oldest carried names make room for the new answer (none refused)");
        // 9. the words the LLM reads say the new life; StashHint within its 200 characters
        Check(AIBagStash.Words(AIBagStash.AllStay) == "넣지 않음(계획이 끝나도 60분)" && AIBagTidy.HowBag.Contains("false(넣지 않음)|남길 수}는 계획이 끝나도 60분 지킴(다음 stash가 같은 이름을 덮어씀).")
              && AIBagTidy.StashHint.Contains("false(넣지 않음)|남길 수}를 주면 본 기지 정리 때 따름(계획이 끝나도 60분).") && AIBagTidy.StashHint.Length <= 200
              && !AIBagTidy.HowBag.Contains("이 계획엔") && !AIBagTidy.StashHint.Contains("이 계획엔")
              && AIBagTidy.StashEvent(new List<(string, int)> { ("HeartBerrySeed", AIBagStash.AllStay) }, null) == "stash: HeartBerrySeed 넣지 않음(계획이 끝나도 60분) 받음",
            $"D5-9 words: false = '넣지 않음(계획이 끝나도 60분)' (재검수 5 사소-1: the same as how and hint), how and hint say 60 min past the plan (hint {AIBagTidy.StashHint.Length} chars)");
        // 10. wiring: the plan's end carries, every read carries first, the 5 s tick carries
        string pl = Src("AIPlanner.BagTidy.cs"), bt = Src("AIShare.BagTidy.cs"), led = Src("Core/AIBagStash.cs");
        Check(pl.Contains("led.PlanEnded(source, Time.realtimeSinceStartup);") && pl.Contains("S.BagStash.Carry(S.Plan.Active ? S.Plan.Source : null, now); S.BagStash.Expire(now);")
              && bt.Contains("{ var pl = AIPlanner.Cur.Plan; led.Carry(pl.Active ? pl.Source : null, now); }") && bt.Contains("{ var cp = AIPlanner.Cur.Plan; led.Carry(cp.Active ? cp.Source : null, now); }")
              && led.Contains("        Carry(planSource, now);\n        return Add(planSource, stash, from, now);") && !led.Contains("_names.Clear();\n        Add("),
            "D5-10 wiring: PlanEnded carries, StashOn / TidyAskRows and the tick carry an ended plan's names first; Set no longer clears");

        // 재검수 5: an expired name is not revived by a later Carry; a carried name carried again keeps its start time
        var e = new AIBagStash(); e.Set("llm:x#1", new Dictionary<string, int> { ["HeartBerrySeed"] = AIBagStash.AllStay }, "set", 0f);
        e.Carry(null, 10f); e.Carry(null, 900f); e.Carry("llm:x#9", 1800f);
        bool keptStart = e.Names.First().Value.At == 10f && e.Names.First().Value.Plan == "";
        float late = 10f + AIBagStash.UnboundSeconds + 5f;
        bool deadBefore = !e.Named("HeartBerrySeed", "", late);
        e.Carry(null, late); bool deadAfterCarry = !e.Named("HeartBerrySeed", "", late + 1f) && !e.Named("HeartBerrySeed", "llm:x#9", late + 1f);
        e.Expire(late + 2f); bool goneAfterExpire = e.Count == 0;
        Check(keptStart && deadBefore && deadAfterCarry && goneAfterExpire,
            $"재검수5 values: Carry again keeps the start time ({keptStart}); 60 min on the name is not read ({deadBefore}), a later Carry does not revive it ({deadAfterCarry}), Expire removes it ({goneAfterExpire})");
        // 재검수 5 사소-2: Add carries first — a just-stopped plan's names are carried, not dropped as another plan's when the ledger is full
        var f = new AIBagStash(); var thirty = new Dictionary<string, int>(); for (int i = 0; i < AIBagStash.MaxItems; i++) thirty["S" + i.ToString("D2")] = 0;
        f.Set("llm:x#1", thirty, "set", 0f);
        f.Carry(null, 5f);   // 재검수 6 사소-B: the hold's caller carries by the plan really running (none here: it stopped)
        var overF = f.Add("", new Dictionary<string, int> { ["Hold1"] = 1 }, "hold", 5f);
        // 재검수 6 사소-B: a Refuse hold (the plan keeps running) — its unbound add carries nothing of the running plan
        var g = new AIBagStash(); g.Set("llm:x#7", new Dictionary<string, int> { ["Torch"] = 3 }, "set", 0f);
        g.Carry("llm:x#7", 50f); g.Add("", new Dictionary<string, int> { ["Wood"] = 1 }, "hold(refuse)", 50f);
        Check(g.Names.First(kv => kv.Key == "Torch").Value.Plan == "llm:x#7" && g.KeepFor("Torch", "llm:x#7", 50f + AIBagStash.UnboundSeconds + 60f) == 3 && g.KeepFor("Wood", "", 51f) == 1,
            "재검수6 사소-B: a Refuse hold's stash leaves the running plan's names bound (no expiry mid-plan), its own names unbound");
        // 재검수 6 사소-C · 사소-A: stash_kept alone — changed or host_said; dropped → again; taken → quiet; emptied → forgotten
        var q = new AIBagStash(); string sq = "HeartBerrySeed:-1";
        bool firstQ = q.KeptAlone(sq, false); q.KeptTold(3, sq); q.KeptDropped();
        bool againAfterDrop = q.KeptAlone(sq, false); q.KeptTold(4, sq); q.KeptReport = -1;   // the answer taken (BagTidyAnswerEnd)
        bool quiet = !q.KeptAlone(sq, false), hostQ = q.KeptAlone(sq, true), emptyQ = !q.KeptAlone("", true);
        q.KeptEmpty(); bool backAgain = q.KeptAlone(sq, false);
        var q2 = new AIBagStash(); q2.KeptTold(9, sq); q2.KeptEmpty(); bool onTheWay = !q2.KeptAlone(sq, false);
        Check(firstQ && againAfterDrop && quiet && hostQ && emptyQ && backAgain && onTheWay,
            $"재검수6 stash_kept alone: first {firstQ}, dropped → again {againAfterDrop}, taken → quiet {quiet}, host_said {hostQ}, none → no field {emptyQ}, emptied then back → again {backAgain}, emptied with its report on the way → kept {onTheWay}");
        Check(overF.Count == 0 && f.Count == AIBagStash.MaxItems && f.KeepFor("Hold1", "", 6f) == 1 && f.Names.Count(kv => kv.Value.Plan == "" && kv.Value.At == 5f && kv.Key != "Hold1") == AIBagStash.MaxItems - 1,
            "재검수5 사소-2: a hold answer on a full ledger: the stopped plan's names are carried first (one oldest makes room), none dropped as stale");

        // 재검수 5 중요-1: stash_kept — the carried names for items in the bag with their value and the minutes left; capped; "" none
        Func<string, string> esc5 = x => x.Replace("\\", "\\\\").Replace("\"", "\\\"");
        var k = new AIBagStash();
        k.Set("llm:c#4", new Dictionary<string, int> { ["Mushroom"] = 0, ["HeartBerrySeed"] = AIBagStash.AllStay, ["BombPepperSeed"] = 2, ["Wood"] = 0 }, "set", 0f);
        string none = k.KeptLine(x => true, 1f, AIBagTidy.KeptChars, out string s0);   // still bound to the running plan: not carried yet
        k.Carry(null, 100f);
        var bagNow = new HashSet<string> { "Mushroom", "HeartBerrySeed", "BombPepperSeed" };   // no Wood in the bag
        string line = k.KeptLine(bagNow.Contains, 100f + 18f * 60f, AIBagTidy.KeptChars, out string s1);
        string json = AIBagTidy.KeptJson(line, esc5);
        Console.WriteLine("  D5 stash_kept example: " + json);
        Check(none == "" && s0 == "" && line == "BombPepperSeed 2개 남김(42분) · HeartBerrySeed 넣지 않음(42분) · Mushroom 전부(42분)" && s1 == "BombPepperSeed:2,HeartBerrySeed:-1,Mushroom:0"
              && json == "\"stash_kept\":\"" + line + "\"," && AIBagTidy.KeptJson("", esc5) == "",
            $"재검수5 stash_kept: carried names in the bag only, value and minutes left, its sig without minutes; none while bound / none carried → no field ({line})");
        var big = new AIBagStash(); var many = new Dictionary<string, int>(); for (int i = 0; i < 25; i++) many["LongItemName" + i.ToString("D2")] = AIBagStash.AllStay;
        big.Set("llm:c#1", many, "set", 0f); big.Carry(null, 0f);
        string capped = big.KeptLine(x => true, 60f, AIBagTidy.KeptChars, out _);
        Check(capped.Length <= AIBagTidy.KeptChars + 12 && capped.Contains(" 외 ") && big.KeptLine(x => false, 60f, AIBagTidy.KeptChars, out _) == "",
            $"재검수5 stash_kept capped at {AIBagTidy.KeptChars} ({capped.Length} chars, the rest '외 n가지'); nothing in the bag → none");
        string rep5 = Src("AIPlanner.BagTidy.cs");
        Check(rep5.Contains("keptLine = led.KeptLine(have.Contains, now, AIBagTidy.KeptChars, out ksig);") && rep5.Contains("return AIBagTidy.HintJson(put, esc, AIFillCrossGame.KeepOn) + Kept();")
              && rep5.Contains("{AIBagTidy.PutPart(put, esc)}}},\" + Kept();") && rep5.Contains("if (keptLine == \"\" || !led.KeptAlone(ksig, trigger == \"host_said\")) return \"\";") && rep5.Contains("if (keptLine == \"\") led.KeptEmpty();")
              && rep5.Contains("else if (taken.Count > 0) { led.Carry(S.Plan.Active ? S.Plan.Source : null, now); var over = led.Add(")
              && rep5.Contains("if (led.KeptReport == report) { if (!taken) led.KeptDropped(); else led.KeptReport = -1; }")
              && Body(rep5, "internal static string BagTidyReport(").Contains("if (!AITestSwitches.ChestSortActive) return \"\";"),
            "재검수5 stash_kept wiring: main base only, with tidy_ask / stash_hint, alone when changed or host_said, told again when the answer is dropped; off: no field (the report's first line)");

        // crossfill 합침 (2026-11-25): blockkeep off = the bag-keep texts as they are; on = crossfill's 200 blocks plus the bag-keep meanings
        Check(AIBagTidy.HowFor(false) == AIBagTidy.How && AIBagTidy.StashHintFor(false) == AIBagTidy.StashHint && AIBagTidy.HintJson(null, esc5, false) == AIBagTidy.HintJson(null, esc5)
              && AIBagTidy.HowBagKeep.Contains("200개") && AIBagTidy.HowBagKeep.Contains("계획이 끝나도 60분") && AIBagTidy.HowBagKeep.Contains("씨앗·상자·폭탄") && AIBagTidy.HowBagKeep.Contains("이 계획이 꺼낸 것은 둠")
              && AIBagTidy.StashHintKeep.Contains("200개") && AIBagTidy.StashHintKeep.Contains("계획이 끝나도 60분") && AIBagTidy.StashHintKeep.Contains("음식·회복약·시설 말고는") && AIBagTidy.StashHintKeep.Length <= 200
              && !AIBagTidy.HowBagKeep.Contains("이 계획엔") && !AIBagTidy.StashHintKeep.Contains("이 계획엔")
              && AIBagTidy.HowFor(2, false, true, true) == AIBagTidy.HowOf(true, true, true) && AIBagTidy.HowFor(2, false, true, true).Contains("200개")
              && AIBagTidy.HintJson(new List<AIBagTidy.Row> { new AIBagTidy.Row { Item = "HeartBerrySeed", N = 6, To = "-80,36", Word = "씨앗" } }, esc5, true).Contains(",\"tidy_put\":\"HeartBerrySeed 6→-80,36 (씨앗)\""),
            $"합침 words: blockkeep off = the bag-keep texts; on = 200 blocks + stash past the plan (60 min) + the kinds put + the plan's takes kept (hint {AIBagTidy.StashHintKeep.Length} ≤ 200); put rows with either");
        // the tables together: blocks keep crossfill's 200 (FillKeep), the four new default-put kinds are never fill-kept, a stash on blocks wins
        var blk = new TidyItem { Item = "WallDirtBlock", Kind = ShareKind.Block, Bag = 250, On = true, FillKeep = 200 };
        var seedF = new TidyItem { Item = "HeartBerrySeed", Kind = ShareKind.Seed, Bag = 6, On = true };
        var blkStash = new TidyItem { Item = "WallStoneBlock", Kind = ShareKind.Block, Bag = 250, On = true, FillKeep = 200, Stash = 0 };
        string tab = Txt(AIShareRules.TidyPlan(new List<TidyItem> { blk, seedF, blkStash }, null, AIShareRules.TidyAt.T1));
        Check(tab == "HeartBerrySeed:6/keep0,WallDirtBlock:50/keep200,WallStoneBlock:250/keep0" && !AIShareRules.PutTellKind(ShareKind.Block),
            $"합침 tables: blocks keep crossfill's 200 over the on table's 0, seeds put by default, a stash true on blocks puts all; blocks are not in the put row ({tab})");
    }
}
