// 가방 남김 기본값 실기 (live-result.md, 2026-11-24): D1 — in the main base with no kind to ask about, the report still tells the LLM
// about stash and lists the items the code will put by default (seeds, chests, bombs, Other); D3 — T3 keeps what the plan's T1 just kept.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BagTidyTests
{
    public static void RunLive1()
    {
        // D1-1 the kinds told: the four put by default that stayed before; never the asked, deferred, material or gear kinds
        var told = new[] { ShareKind.Seed, ShareKind.Chest, ShareKind.Explosive, ShareKind.Other };
        Check(told.All(AIShareRules.PutTellKind) && told.All(k => AIShareRules.KeepOn(k) == 0 && !AIShareRules.AskKind(k) && !AIShareRules.Deferred(k))
              && !new[] { ShareKind.Food, ShareKind.Healing, ShareKind.Station, ShareKind.Material, ShareKind.Block, ShareKind.Torch, ShareKind.Special, ShareKind.Tool, ShareKind.Weapon }.Any(AIShareRules.PutTellKind),
            "LIVE1 D1-1 put row kinds: seed, chest, bomb, Other (put by default, not asked, not deferred)");

        // D1-2 the report text: only default-put kinds in the bag (no tidy_ask) → stash_hint with the put row; no rows → the bytes of before
        Func<string, string> esc = s => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        var put = new List<AIBagTidy.Row>
        {
            new AIBagTidy.Row { Item = "BombPepperSeed", N = 2, To = "[음식] -80,36", Word = "씨앗" },
            new AIBagTidy.Row { Item = "HeartBerrySeed", N = 6, To = "[음식] -80,36", Word = "씨앗" },
        };
        string j = AIBagTidy.HintJson(put, esc);
        Console.WriteLine("  LIVE1 D1 example: " + j);
        Check(j == "\"stash_hint\":\"" + esc(AIBagTidy.StashHint) + "\",\"tidy_put\":\"BombPepperSeed 2→[음식] -80,36 (씨앗) · HeartBerrySeed 6→[음식] -80,36 (씨앗)\","
              && j.Contains("\\\"stash\\\"") && ExpJson.Parse("{" + j.TrimEnd(',') + "}") is Dictionary<string, object> d && d.ContainsKey("stash_hint") && d.ContainsKey("tidy_put"),
            "LIVE1 D1-2 seeds only in the bag: stash_hint (how to answer stash) and tidy_put (what will be put, with counts) — valid JSON");
        Check(AIBagTidy.HintJson(null, esc) == "\"stash_hint\":\"" + esc(AIBagTidy.StashHint) + "\"," && AIBagTidy.HintJson(new List<AIBagTidy.Row>(), esc) == AIBagTidy.HintJson(null, esc)
              && AIBagTidy.PutPart(null, esc) == "" && AIBagTidy.PutPart(put, esc).StartsWith(",\"put\":\"BombPepperSeed 2→"),
            "LIVE1 D1-2 no put rows: stash_hint as before (same bytes); inside tidy_ask the row is \"put\"");
        var many = new List<AIBagTidy.Row>(); for (int i = 0; i < 30; i++) many.Add(new AIBagTidy.Row { Item = "Seed" + i, N = i + 1, To = "-80,36", Word = "씨앗" });
        string ml = AIBagTidy.Line(many, AIBagTidy.PutChars);
        Check(ml.Length <= AIBagTidy.PutChars + 12 && ml.Contains(" 외 "), $"LIVE1 D1-2 the put row kept short ({ml.Length} chars, the rest '외 n가지')");

        // D1-3 when: the host spoke → always; otherwise a new set of items / counts, or 30 minutes; a dropped answer tells it again
        var led = new AIBagStash(); string sig = AIBagTidy.Sig(put);
        bool first = led.PutShows(sig, false, 100f); led.PutTold(5, sig, 100f);
        bool same = led.PutShows(sig, false, 200f), host = led.PutShows(sig, true, 200f), later = led.PutShows(sig, false, 100f + AIBagTidy.SigSeconds);
        bool changed = led.PutShows(AIBagTidy.Sig(put.Take(1).ToList()), false, 200f), none = led.PutShows("", true, 200f);
        led.PutTold(7, AIBagTidy.Sig(put.Take(1).ToList()), 300f); led.PutDropped();
        bool back = led.PutSig == sig && led.PutSigAt == 100f;
        Check(first && !same && host && later && changed && !none && back,
            $"LIVE1 D1-3 put row due: first {first}, same within 30 min {same}, host_said {host}, after 30 min {later}, changed {changed}, none {none}, a dropped answer restores {back}");

        // D1-4 the wiring: main base → rows for every report, put with tidy_ask or stash_hint; the old stash_hint bytes when there is none
        string rep = Src("AIPlanner.BagTidy.cs"), rows = Src("AIShare.BagTidy.cs");
        Check(rep.Contains("if (inMain) AIShare.TidyAskRows(server, player, S.Plan.Active ? S.Plan.Source : \"\", out bag, out soon, put);")
              && rep.Contains("bool putDue = psig != null && led.PutShows(psig, trigger == \"host_said\", now);") && rep.Contains("if (!hint && !putDue)\n            {\n                if (keptLine == \"\" || !led.KeptAlone(ksig, trigger == \"host_said\")) return \"\";")
              && rep.Contains("return AIBagTidy.HintJson(put, esc, AIFillCrossGame.KeepOn) + Kept();")   /* crossfill 합침: the hint by blockkeep */ && rep.Contains("{AIBagTidy.PutPart(put, esc)}}},\" + Kept();")
              && rep.Contains("if (!AITestSwitches.ChestSortActive) return \"\";")
              && rows.Contains("bool tell = put != null && AIShareRules.PutTellKind(k);") && rows.Contains("(ask ? bag : defer ? soon : put).Add(row);"),
            "LIVE1 D1-4 wiring: the main base reads the put row every report (chest sorting on only), it rides tidy_ask or stash_hint");

        // D3 T3 keeps what the plan's T1 kept (the larger count), once
        var m = AIShareRules.MergeTaken(new Dictionary<string, int> { ["Wood"] = 2, ["HeartBerrySeed"] = 1 }, new Dictionary<string, int> { ["HeartBerrySeed"] = 3, ["Zero"] = 0 });
        Check(m.Count == 2 && m["HeartBerrySeed"] == 3 && m["Wood"] == 2 && AIShareRules.MergeTaken(null, null).Count == 0,
            "LIVE1 D3 MergeTaken: the larger count per item, nothing for 0 / null");
        var t3 = AIShareRules.TidyPlan(new List<TidyItem> { new TidyItem { Item = "HeartBerrySeed", Kind = ShareKind.Seed, Bag = 3, On = true,
            PlanNeed = AIShareRules.PlanNeed("HeartBerrySeed", 0, new List<PlanStep>(), m["HeartBerrySeed"]) } }, null, AIShareRules.TidyAt.T2);
        Check(t3.Count == 0, $"LIVE1 D3 the 3 seeds T1 kept are not put by T3 ({Txt(t3)})");
        string tidy = Src("AIShare.Tidy.cs");
        Check(rows.Contains("r.T3Taken = AIShareRules.MergeTaken(AIShareRules.PlanTaken(done), AIShareRules.T1KeptFor(r.T1KeptSource, r.LastPlanSource) ? r.T1Kept : null); r.T1Kept = null;")
              && tidy.Contains("if (on && trigger == \"T1\") { Bag.T1Kept = taken != null && taken.Count > 0 ? new Dictionary<string, int>(taken, StringComparer.Ordinal) : null; Bag.T1KeptSource = source; }")
              && Src("AIPlanner.cs").Replace("\r\n", "\n").Contains("S.Plan.Set(src, steps); S.PlanTrigger = _reqTrigger;\n        AIShare.TidyPlanSet(src);"),
            "LIVE1 D3 wiring: T1 (on) records its takes with its plan, the next T3 start keeps them once, only while no other plan was set");
        // 재검수 3 사소-1: another plan set since that T1 → not merged (once at most before)
        Check(AIShareRules.T1KeptFor("llm:gpt#4", "llm:gpt#4") && !AIShareRules.T1KeptFor("llm:gpt#4", "llm:gpt#5") && !AIShareRules.T1KeptFor("", "") && !AIShareRules.T1KeptFor(null, null),
            "LIVE1 D3 T1KeptFor: the same plan only (another plan set since: T3 does not keep the old takes)");
        // 재검수 3 중요-1: gear lines only + put → the how carries the stash sentence (HowBag) too; without put as before
        Check(AIBagTidy.HowFor(2, false, true) == AIBagTidy.HowOf(true, true) && AIBagTidy.HowFor(2, false, true).Contains("\"stash\"")
              && AIBagTidy.HowFor(2, false, false) == AIBagTidy.HowOf(false, true) && !AIBagTidy.HowFor(2, false, false).Contains("\"stash\"")
              && AIBagTidy.HowFor(0, false, true) == AIBagTidy.How && AIBagTidy.HowFor(0, true, false) == AIBagTidy.How && AIBagTidy.HowFor(1, true, false) == AIBagTidy.HowOf(true, true),
            "LIVE1 재검수3 중요-1: a tidy_ask with gear lines and put rows says how to answer stash; the other cases as before");
        string rep3 = Src("AIPlanner.BagTidy.cs");
        Check(rep3.Contains("string how = AIBagTidy.HowFor(gear.Count, showBag || showSoon, psig != null, AIFillCrossGame.KeepOn);")
              && rep3.Contains("if (led.PutReport == report) { if (!taken) led.PutDropped(); else led.PutReport = -1; }") && rep3.Contains("if (led.PutReport == _reqReport) led.PutDropped();")
              && rep3.Split(new[] { "if (psig != null) { AIShare.PutRowsTo(server, player, put); led.PutTold(reportId, psig, now); }" }, StringSplitOptions.None).Length == 3
              && Src("AIShare.BagTidy.cs").Contains("if (ask || defer) try { var spot = DepositChestIn("),
            "LIVE1 재검수3 wiring: HowFor in tidy_ask; a put row not taken is told again (answer end, stale twice); its chests read only when sent (both paths)");
    }
}
