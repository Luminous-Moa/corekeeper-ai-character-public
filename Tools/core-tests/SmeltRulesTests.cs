// SM — auto processing (smelting) rules (Core/AISmeltRules, 2026-11-08 자동 가공: "광석을 대량으로 넣어 두고 다른 일을 하다가
// 돌아와 꺼내기"). The production rules are linked; nothing is copied.
using System;
using System.Collections.Generic;

public static class SmeltRulesTests
{
    static PlanStep Step(string mode, string item, int count, string where = null, string second = null, int keep = -1, int slot = -1)
        => new PlanStep("smelt", item, count, where, keep, slot, mode, second);
    static readonly SmeltRecipe Bar = new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
    static SmeltView View(string inItem, int inN, string outItem, int outN, float timer = -1f, bool visible = true, long seen = 1000)
        => new SmeltView { Key = "station:Furnace@3,0", Station = "Furnace", InputItem = inItem, InputN = inN, OutputItem = outItem, OutputN = outN, TimerLeft = timer, Visible = visible, SeenUnix = seen };
    static readonly SmeltRecipe Tin = new SmeltRecipe("TinBar", "TinOre", 5, 6f);
    static SmeltLoad Load(int expected) => new SmeltLoad { Key = "station:Furnace@3,0", Output = "CopperBar", Input = "CopperOre", PerOutput = 5, Seconds = 4f, Expected = expected };

    public static void Run()
    {
        // goal form (shared with AILifeGoalForm.Check and the planner)
        Program.Check(AISmeltRules.Check(Step("put", "CopperBar", 5, "station:Furnace@3,0")) == null && AISmeltRules.Check(Step("put", "CopperBar", 5)) == null, "SM1. put with item, count, a station where (or none) is a valid form");
        Program.Check(AISmeltRules.Check(Step("take", null, -1, "station:Furnace@3,0")) == null && AISmeltRules.Check(Step("take", "CopperBar", 2)) == null, "SM2. take: item / count / where all optional");
        Program.Check(AISmeltRules.Check(Step(null, "CopperBar", 5)) != null && AISmeltRules.Check(Step("wait", null, -1)) != null, "SM3. mode must be put or take");
        Program.Check(AISmeltRules.Check(Step("put", null, 5)) != null && AISmeltRules.Check(Step("put", "CopperBar", -1)) != null, "SM4. put needs item and count");
        Program.Check(AISmeltRules.Check(Step("take", null, -2)) != null && AISmeltRules.Check(Step("take", null, 0)) != null, "SM5. an invalid / zero count is refused");
        Program.Check(AISmeltRules.Check(Step("take", null, -1, "pot:CookingPot@1,1")) != null && AISmeltRules.Check(Step("put", "CopperBar", 1, null, "TinOre")) != null && AISmeltRules.Check(Step("take", null, -1, null, null, -1, 3)) != null,
            "SM6. where must be a station; second / slot are refused");
        Program.Check(AILifeGoalForm.Check(Step("put", "CopperBar", 5)) == null && AILifeGoalForm.Check(Step(null, "CopperBar", 5)) != null, "SM7. AILifeGoalForm.Check takes the smelt form (mode is not refused as a non-life selector)");
        Program.Check(AILifeGoalForm.CountFor("smelt", -1) == 0 && AIGoalKinds.TryWire("smelt", out var k) && k == GoalKind.Smelt && AIGoals_Measured(k), "SM8. smelt is a wire goal, a measured (Feature) step; an absent count is 0");
        Program.Check(AISmeltRules.TryStationTile("station:Furnace@-3,12", out int sx, out int sy) && sx == -3 && sy == 12 && !AISmeltRules.TryStationTile("pot:X@1,1", out _, out _), "SM9. the station key gives its tile");

        // the craft answer
        string rej = AISmeltRules.CraftRejected("CopperBar", "Furnace", "station:Furnace@3,0");
        Program.Check(rej.Contains("craft로 만들지 않음") && rej.Contains("\"do\":\"smelt\",\"mode\":\"put\",\"item\":\"CopperBar\",\"count\":N,\"where\":\"station:Furnace@3,0\"") && rej.Contains("\"mode\":\"take\""), "SM10. a craft of CopperBar is answered with the reason and the smelt put/take form: " + rej);

        // time
        Program.Check(AISmeltRules.Remaining(View("CopperOre", 25, "", 0, 3f), Bar) == 3f + 4 * 4f, "SM11. 25 ore = 5 bars: the piece on the timer (3 s) then 4 more x 4 s = 19 s");
        Program.Check(AISmeltRules.Remaining(View("CopperOre", 25, "", 0), Bar) == 20f && AISmeltRules.Remaining(View("CopperOre", 4, "", 0, 2f), Bar) == 0f, "SM12. no timer seen: pieces x seconds; less than one piece's material makes nothing");
        var off = View("CopperOre", 25, "CopperBar", 1, 3f, visible: false, seen: 1000);
        Program.Check(AISmeltRules.RemainingNow(off, Bar, 1010) == 9f && AISmeltRules.OutputNow(off, Bar, 1010) == 1 + 2, "SM13. out of view: the last view minus the time since (19-10 = 9 s left, 3 of 5 bars more out)");
        Program.Check(AISmeltRules.RemainingNow(off, Bar, 1100) == 0f && AISmeltRules.OutputNow(off, Bar, 1100) == 6, "SM14. out of view long enough: all done, the output estimate holds them all");

        // put (2026-11-09 공용 자원): the same material is topped up whoever put it; the recipe button is never pressed while
        // the input holds another material or the output another result (it would drop them)
        Program.Check(AISmeltRules.PutBlock(View("", 0, "", 0), Bar, null) == null, "SM15. an empty furnace takes a put");
        Program.Check(AISmeltRules.PutBlock(View("TinOre", 10, "", 0), Bar, AISmeltRules.InputUse(View("TinOre", 10, "", 0), Tin)).Contains("다른 재료 TinOre 10개가 가공 중") && AISmeltRules.ClearFirst(View("TinOre", 10, "", 0), Bar, AISmeltRules.InputUse(View("TinOre", 10, "", 0), Tin)) == null,
            "SM16. another material still processing: no press, nothing taken out (wait or another station)");
        Program.Check(AISmeltRules.PutBlock(View("TinOre", 3, "", 0), Bar, AISmeltRules.InputUse(View("TinOre", 3, "", 0), Tin)).Contains("가공되지 않는") && AISmeltRules.ClearFirst(View("TinOre", 3, "", 0), Bar, AISmeltRules.InputUse(View("TinOre", 3, "", 0), Tin)) == "input" && AISmeltRules.ClearFirst(View("Wood", 9, "", 0), Bar, null) == "input",
            "SM17. another material that makes nothing (under one result's worth, or no recipe here): taken out first");
        Program.Check(AISmeltRules.PutBlock(View("CopperOre", 10, "CopperBar", 1), Bar, AISmeltRules.InputUse(View("CopperOre", 10, "CopperBar", 1), Bar)) == null, "SM18. the same ore whoever put it: topped up (shared base)");
        Program.Check(AISmeltRules.PutBlock(View("", 0, "TinBar", 2), Bar, null).Contains("다른 결과물 TinBar") && AISmeltRules.ClearFirst(View("", 0, "TinBar", 2), Bar, null) == "output" && AISmeltRules.ClearFirst(View("TinOre", 3, "TinBar", 2), Bar, AISmeltRules.InputUse(View("TinOre", 3, "TinBar", 2), Tin)) == "input",
            "SM19. another result in the output: taken out first (shared), the input leftover before it");
        Program.Check(AISmeltRules.PutBlock(View("", 0, "CopperBar", 9999), Bar, null).Contains("가득 참") && AISmeltRules.OutputRoom(View("CopperOre", 50, "CopperBar", 9980), Bar) == 9, "SM20. a full output refuses the put; the room counts the results still in the input");
        Program.Check(AISmeltRules.PutResults(25, 40, 9999, 9999, 5) == 5 && AISmeltRules.PutResults(25, 13, 9999, 9999, 5) == 2 && AISmeltRules.PutResults(25, 3, 9999, 9999, 5) == 0 && AISmeltRules.PutResults(23, 100, 9999, 9999, 5) == 5,
            "SM21. results to press for: what the step needs (rounded up to a whole result), what the bag and nearby chests hold (whole results only)");
        Program.Check(AISmeltRules.PutResults(100, 100, 12, 9999, 5) == 2 && AISmeltRules.PutResults(100, 100, 9999, 2, 5) == 2 && AISmeltRules.PutResults(5000, 9999, 9999, 9999, 5) == AISmeltRules.PressResultsMax,
            "SM22. the input slot's room, the output's room and one choice's press limit cap it");
        Program.Check(string.Join(",", AISmeltRules.Presses(23)) == "10,10,1,1,1" && AISmeltRules.Presses(0).Length == 0, "SM23. presses: x10 (mod1) first, then x1");
        var l = Load(0); AISmeltRules.NotePut(l, 10, 2000, 20f);
        Program.Check(l.Expected == 2 && l.ReadyUnix == 2020 && !l.Alerted && l.PutUnix == 2000, "SM24. the record: 10 ore = 2 bars put, ready in the seen remaining time");
        Program.Check(AISmeltRules.PutDone(25, 5, 5) && !AISmeltRules.PutDone(24, 5, 5), "SM25. put is done when count bars' material is confirmed in the input");

        // take: shared, whoever put the material
        Program.Check(AISmeltRules.TakeAmount(View("", 0, "CopperBar", 8), "CopperBar", 0, 9999) == 8, "SM26. 8 bars lie there: all 8 are taken (shared base)");
        Program.Check(AISmeltRules.TakeAmount(View("", 0, "CopperBar", 8), "CopperBar", 2, 9999) == 2 && AISmeltRules.TakeAmount(View("", 0, "CopperBar", 8), "CopperBar", 0, 1) == 1, "SM27. capped by the step's rest and the bag's room");
        Program.Check(AISmeltRules.TakeAmount(View("", 0, "TinBar", 8), "CopperBar", 0, 9999) == 0, "SM28. another result than the one asked for: nothing taken");
        Program.Check(AISmeltRules.Coming(View("CopperOre", 15, "CopperBar", 2), Bar) == 3 && AISmeltRules.Coming(View("", 0, "CopperBar", 5), Bar) == 0 && AISmeltRules.Coming(View("CopperOre", 4, "", 0), Bar) == 0, "SM29. what is still coming (whoever put the ore)");
        Program.Check(!AISmeltRules.TakeDone(0, 0, View("CopperOre", 15, "CopperBar", 2), "CopperBar", Bar, out _), "SM30. take (no count) is not done while bars lie there or are still coming");
        Program.Check(AISmeltRules.TakeDone(5, 0, View("", 0, "", 0), "CopperBar", Bar, out string t1) && t1.Contains("다 꺼냄"), "SM31. take (no count) is done when none is left and none coming: " + t1);
        Program.Check(AISmeltRules.TakeDone(2, 2, View("CopperOre", 15, "CopperBar", 2, visible: false), "CopperBar", Bar, out _), "SM32. take with a count is done by the bag's increase, seen or not");
        Program.Check(!AISmeltRules.TakeDone(0, 0, View("", 0, "", 0, visible: false), "CopperBar", Bar, out _), "SM33. out of view a take without count is not judged done (go and look)");
        Program.Check(AISmeltRules.TakeDone(0, 0, View("", 0, "", 0), "CopperBar", Bar, out string t2) && t2.Contains("누가 먼저 꺼냈을 수 있음"), "SM34. nothing there at all ends the step and says so: " + t2);
        var withTin = View("", 0, "TinBar", 4);
        Program.Check(AISmeltRules.TakeDone(3, 0, withTin, "CopperBar", Bar, out _) && AISmeltRules.LoadOver(withTin, Load(3)) && !AISmeltRules.LoadOver(View("CopperOre", 5, "", 0), Load(1)) && !AISmeltRules.LoadOver(View("", 0, "CopperBar", 1), Load(1)),
            "SM35. other results do not keep a CopperBar take open; the record ends when none of its ore or bars is left");

        // after a take: keep or store
        var rest = new List<(string, string, string, string, int)> { ("gather", "Wood", null, "gather Wood 20", -1), ("craft", "CopperMiningPick", null, "craft CopperMiningPick 1", -1) };
        Func<string, IList<string>> mats = i => i == "CopperMiningPick" ? new[] { "CopperBar", "Wood" } : i == "CopperArmor" ? new[] { "CopperPlate" } : i == "CopperPlate" ? new[] { "CopperBar" } : null;
        Program.Check(AISmeltRules.UsedBy("CopperBar", rest, mats) == "craft CopperMiningPick 1" && AISmeltRules.UsedBy("CopperBar", new[] { ("craft", "CopperArmor", (string)null, "craft CopperArmor 1", -1) }, mats) == "craft CopperArmor 1",
            "SM36. a later craft that needs the bars (directly or two deep) keeps them in the bag");
        Program.Check(AISmeltRules.UsedBy("CopperBar", new[] { ("gather", "Wood", (string)null, "gather Wood 20", -1) }, mats) == null && AISmeltRules.UsedBy("CopperBar", new[] { ("maintain", (string)null, "upgrade", "maintain mode=upgrade", -1) }, mats) != null
            && AISmeltRules.UsedBy("CopperBar", new[] { ("give", "CopperBar", (string)null, "give CopperBar 5", -1) }, mats) == "give CopperBar 5", "SM37. no later use: none; maintain and give of it count as uses");
        Program.Check(AISmeltRules.UsedBy("CopperBar", new[] { ("store", (string)null, (string)null, "store", -1) }, mats) == "store"
            && AISmeltRules.UsedBy("CopperBar", new[] { ("store", (string)null, (string)null, "store base", -1) }, mats) == "store base"
            && AISmeltRules.UsedBy("CopperBar", new[] { ("store", "null", (string)null, "store base:main", -1) }, mats) == "store base:main"
            && AISmeltRules.UsedBy("CopperBar", new[] { ("store", (string)null, (string)null, "store slot 7", 7) }, mats) == null
            && AISmeltRules.UsedBy("CopperBar", new[] { ("store", "Wood", (string)null, "store Wood", -1) }, mats) == null
            && AISmeltRules.AfterTakeNote("CopperBar", "store base", true).Contains("보관함"),
            "SM37b. generic itemless batch store (slot < 0) counts as storing smelted outputs while slot-targeted or other-item store does not");
        string keep = AISmeltRules.AfterTakeNote("CopperBar", "craft CopperMiningPick 1", false), store = AISmeltRules.AfterTakeNote("CopperBar", null, false, 16);
        // S6 (독립 검수 2026-11-09): no later use — the item and count, in the bag, no later step uses it; no store form after it
        Program.Check(keep.Contains("가방에 둠") && store == "꺼낸 CopperBar 16개는 가방에 있음 — 남은 계획에 CopperBar을(를) 쓰는 단계가 없음"
            && AISmeltRules.AfterTakeNote("CopperBar", null, false) == "꺼낸 CopperBar은(는) 가방에 있음 — 남은 계획에 CopperBar을(를) 쓰는 단계가 없음"
            && !store.Contains("\"do\"") && !store.Contains("보관") && !store.Contains("공용") && AISmeltRules.AfterTakeNote("CopperBar", "store CopperBar", true).Contains("보관함"),
            "SM38. the words: kept for that step, or (재실기 N7, S6) the facts only — item, count, in the bag, no later use: " + store);

        // the ready call (once per put of this character)
        var a = Load(5); a.ReadyUnix = 3000; var b = Load(2); b.Key = "station:Furnace@9,9"; b.ReadyUnix = 3000; var c = Load(4); c.Key = "station:Kiln@1,1"; c.ReadyUnix = 4000;
        var ready = AISmeltRules.ReadyNow(new[] { a, b, c }, 3001, "station:Furnace@9,9");
        Program.Check(ready.Count == 1 && ready[0] == a, "SM39. smelt_ready: a put past its expected end, not the one the running step works, not one not yet due");
        a.Alerted = true; var d = Load(0); d.ReadyUnix = 10;
        Program.Check(AISmeltRules.ReadyNow(new[] { a, d }, 3001, null).Count == 0, "SM40. once per put; an empty record is never called");
        var doneEq = Load(4); doneEq.ReadyUnix = 3000; doneEq.Taken = 4;
        var doneOver = Load(4); doneOver.Key = "station:Furnace@5,5"; doneOver.ReadyUnix = 3000; doneOver.Taken = 6;
        var stillLeft = Load(4); stillLeft.Key = "station:Furnace@6,6"; stillLeft.ReadyUnix = 3000; stillLeft.Taken = 3;
        var r40b1 = AISmeltRules.ReadyNow(new[] { doneEq, doneOver, stillLeft }, 3001, null);
        var r40b2 = AISmeltRules.ReadyNow(new[] { doneEq, doneOver, stillLeft }, 3001, null, l => l.ReadyUnix, null);
        Program.Check(r40b1.Count == 1 && r40b1[0] == stillLeft && r40b2.Count == 1 && r40b2[0] == stillLeft,
            "SM40b. ReadyNow skips loads whose own share is already taken (Taken >= Expected) on both overloads");
        // IsOwnedLoad: when SmeltOrderOn is true, closed SmeltHold with leftover Deferred=true is public (not owned)
        Program.Check(
            !AISmeltRules.IsOwnedLoad(smeltOrderOn: true, planTakes: false, hasOpenOrderHold: false, orderLeft: 5, smeltDeferOn: true, batchDeferred: true)
            && AISmeltRules.IsOwnedLoad(smeltOrderOn: true, planTakes: false, hasOpenOrderHold: true, orderLeft: 5, smeltDeferOn: true, batchDeferred: true)
            && !AISmeltRules.IsOwnedLoad(smeltOrderOn: true, planTakes: true, hasOpenOrderHold: false, orderLeft: 0, smeltDeferOn: false, batchDeferred: false)
            && AISmeltRules.IsOwnedLoad(smeltOrderOn: false, planTakes: false, hasOpenOrderHold: false, orderLeft: 0, smeltDeferOn: true, batchDeferred: true),
            "SM40c-own. IsOwnedLoad requires planTakes or open SmeltHold with Left>0 when SmeltOrderOn; Deferred fallback applies only when SmeltOrderOn is off");

        // ReadyNowOwned across consecutive ticks with Alerted updates:
        // 1) unowned skipped; 2) multi-station waits until all owned loads for same output finish;
        // 3) when one sibling wakes and another is busy/skipped, markAlerted marks both so next tick does not double-wake;
        // 4) when ALL owned loads for an output are skipped, markAlerted is empty so later Hold transition wakes once.
        var ownA = Load(5); ownA.Key = "station:Furnace@1,1"; ownA.Output = "CopperBar"; ownA.ReadyUnix = 3000;
        var ownB = Load(5); ownB.Key = "station:Furnace@2,2"; ownB.Output = "CopperBar"; ownB.ReadyUnix = 3100;
        var pubC = Load(5); pubC.Key = "station:Furnace@3,3"; pubC.Output = "CopperBar"; pubC.ReadyUnix = 3000;
        var ownTin = Load(3); ownTin.Key = "station:Furnace@4,4"; ownTin.Output = "TinBar"; ownTin.ReadyUnix = 3000;
        Func<SmeltLoad, bool> owned = x => x.Key != pubC.Key;
        var roEarly = AISmeltRules.ReadyNowOwned(new[] { ownA, ownB, pubC, ownTin }, 3050, null, null, owned, null, out var mEarly);
        foreach (var x in mEarly) x.Alerted = true;
        var roPartial = AISmeltRules.ReadyNowOwned(new[] { ownA, ownB, pubC, ownTin }, 3100, ownA.Key, null, owned, null, out var mPartial);
        foreach (var x in mPartial) x.Alerted = true;
        var roAfterBusy = AISmeltRules.ReadyNowOwned(new[] { ownA, ownB, pubC, ownTin }, 3102, null, null, owned, null, out var mAfterBusy);
        // All-skipped batch: stays un-alerted until Hold transition (skip=null)
        var skA = Load(5); skA.Key = "station:Furnace@5,5"; skA.Output = "CopperBar"; skA.ReadyUnix = 3000;
        var skB = Load(5); skB.Key = "station:Furnace@6,6"; skB.Output = "CopperBar"; skB.ReadyUnix = 3100;
        var roAllSkip = AISmeltRules.ReadyNowOwned(new[] { skA, skB }, 3100, null, null, _ => true, _ => true, out var mAllSkip);
        foreach (var x in mAllSkip) x.Alerted = true;
        bool skUnalertedAfterSkip = !skA.Alerted && !skB.Alerted;
        var roHoldWake = AISmeltRules.ReadyNowOwned(new[] { skA, skB }, 3102, null, null, _ => true, null, out var mHoldWake);
        foreach (var x in mHoldWake) x.Alerted = true;
        var roHoldSecond = AISmeltRules.ReadyNowOwned(new[] { skA, skB }, 3104, null, null, _ => true, null, out _);
        Program.Check(roEarly.Count == 1 && roEarly[0] == ownTin && ownTin.Alerted
            && roPartial.Count == 1 && roPartial[0] == ownB && mPartial.Count == 2 && ownA.Alerted && ownB.Alerted
            && roAfterBusy.Count == 0 && mAfterBusy.Count == 0
            && roAllSkip.Count == 0 && mAllSkip.Count == 0 && skUnalertedAfterSkip
            && roHoldWake.Count == 2 && mHoldWake.Count == 2 && skA.Alerted && skB.Alerted
            && roHoldSecond.Count == 0,
            "SM40c. ReadyNowOwned waits for full owned output, marks sibling loads alerted once a batch wakes (no double wake), and preserves Alerted=false when the whole batch is skipped");
        Program.Check(AISmeltRules.ReadyText(Load(5), 120).Contains("내가 넣어 둔 CopperBar 5개분 가공이 예상상 다 됐음") && AISmeltRules.Trigger == "smelt_ready", "SM41. the ready words name the station, result and count");

        // report words
        string recipe = AISmeltRules.RecipeText(Bar, 27, 40, "시설 근처 상자", 9999);
        Program.Check(recipe == "CopperBar: CopperOre 5→1(4초) · 가방 27·시설 근처 상자 40 → 최대 13(한도 9999)", "SM42. can_do.smelt row: material, seconds, the most the bag plus the nearby chests can put in now: " + recipe);
        string recipeZero = AISmeltRules.RecipeText(Bar, 0, 0, "시설 근처 상자", 9999, 0f);
        string recipeZeroBusy = AISmeltRules.RecipeText(Bar, 0, 0, "시설 근처 상자", 9999, 18f);
        string recipeZeroFullBusy = AISmeltRules.RecipeText(Bar, 0, 0, "시설 근처 상자", 0, 12f);
        string recipeZeroUnk = AISmeltRules.RecipeText(Bar, 0, 0, "시설 근처 상자", -1, -1f);
        string recipeUnseen = AISmeltRules.RecipeText(Bar, 0, 0, "시설 근처 상자", 9999, 0f, "미열람 1곳");
        Program.Check(recipeZero == "CopperBar: CopperOre 5→1(4초) · 재료 0"
            && recipeZeroBusy == "CopperBar: CopperOre 5→1(4초) · 재료 0, 완료 약 18초"
            && recipeZeroFullBusy == "CopperBar: CopperOre 5→1(4초) · 재료 0(한도 0), 완료 약 12초"
            && recipeZeroUnk == "CopperBar: CopperOre 5→1(4초) · 재료 0(칸 미확인)"
            && recipeUnseen.Contains("(미열람 1곳)") && recipeUnseen.Contains("최대 0(한도 9999)"),
            "SM42b. can_do.smelt zero-material compact form preserves active leftNow and unseen-chest detail: " + recipeZeroBusy + " / " + recipeUnseen);
        string st = AISmeltRules.StateText(View("CopperOre", 25, "CopperBar", 1, 3f), Bar, Load(6), 1000);
        Program.Check(st.Contains("입력 CopperOre 25개(CopperBar 5개분)") && st.Contains("출력 CopperBar 1개(기지 공용)") && st.Contains("예상 남은 약 19초") && st.Contains("내가 넣은 기록 CopperBar 6개분") && st.Contains("지금 보임") && !st.Contains("몫"), "SM43. a station's state in view: " + st);
        string so = AISmeltRules.StateText(off, Bar, null, 1010);
        Program.Check(so.Contains("화면 밖 — 10초 전 마지막 관측 기준 추정") && so.Contains("본 때 1개") && so.Contains("예상 남은 약 9초") && !so.Contains("내가 넣은"), "SM44. out of view the state is the last observation's estimate and says so: " + so);
        Program.Check(AISmeltRules.StateText(View("CopperOre", 25, "", 0, -1f), Bar, null, 1000).Contains("타이머가 보이지 않음"), "SM45. material in view but no timer: said (it may have stopped)");
        Program.Check(AISmeltRules.PutLabel(Bar, 25, 20f, "station:Furnace@3,0", 10, 15).StartsWith("넣기 — CopperOre 25개 → CopperBar 5개, 약 20초") && AISmeltRules.PutLabel(Bar, 25, 20f, "k", 10, 15).Contains("레시피 버튼") && AISmeltRules.PutLabel(Bar, 25, 20f, "k", 10, 15).Contains("가방 10개·상자 15개")
            && AISmeltRules.TakeLabel("CopperBar", 3, "k").StartsWith("꺼내기 — 출력 CopperBar 3개") && AISmeltRules.ClearLabel("TinBar", 2, "출력 칸", "k", "x").StartsWith("먼저 꺼내기 — k 출력 칸의 TinBar 2개")
            && AISmeltRules.WaitLabel("CopperBar", 2, 7f, "k").StartsWith("시설 곁에서 기다리기(남은 약 7초)"), "SM46. the field model's words: put (button, bag + chests) / take / clear / wait");
        Program.Check(AISmeltRules.WaitSeconds(19f, 4f) == 5 && AISmeltRules.WaitSeconds(100f, 30f) == AISmeltRules.WaitMax && AISmeltRules.WaitSeconds(0.2f, 4f) == 1, "SM47. one wait choice stands about one piece, 1..10 s");

        // memory (new layout; the 2026-11-08 layout is still read)
        var m = Load(7); m.PutUnix = 55; m.ReadyUnix = 99; m.Seconds = 4.5f;
        var back = AISmeltRules.FromSaved(AISmeltRules.Strings(m), AISmeltRules.Numbers(m));
        Program.Check(back.Count == 1 && back[0].Key == m.Key && back[0].Output == "CopperBar" && back[0].Input == "CopperOre" && back[0].Expected == 7 && back[0].PutUnix == 55 && back[0].ReadyUnix == 99 && Math.Abs(back[0].Seconds - 4.5f) < 0.01f,
            "SM48. a record survives memory.json (strings + numbers)");
        var old = AISmeltRules.FromSaved(new[] { "station:Furnace@3,0", "CopperBar", "CopperOre" }, new long[] { 5, 40, 7, 3, 2, 55, 99 });
        Program.Check(AISmeltRules.FromSaved(new string[0], new long[0]).Count == 0 && old.Count == 1 && old[0].Expected == 5 && old[0].PutUnix == 55 && old[0].ReadyUnix == 99, "SM49. no record reads as none; the 2026-11-08 layout reads as expected - taken");

        // review-smelting.md (2026-11-09) fixes
        var tagUse = new SmeltInputUse { Output = "Glass", Enough = true, Unsupported = "태그 레시피" };
        Program.Check(AISmeltRules.ClearFirst(View("Mushroom", 1, "", 0), Bar, tagUse) == null && AISmeltRules.PutBlock(View("Mushroom", 1, "", 0), Bar, tagUse).Contains("가공 중(Glass 레시피 — smelt가 다루지 않는 레시피지만 시설은 가공함)")
            && AISmeltRules.ClearFirst(View("Clay", 3, "", 0), Bar, new SmeltInputUse { Output = "Brick", Enough = false, Unsupported = "x" }) == "input",
            "SM52. 고칠 것 1: a recipe smelt does not handle that processes the input is processing (not taken out); under its piece it makes nothing");
        var stopped = View("TinOre", 10, "CopperBar", 3);
        Program.Check(AISmeltRules.OutputStops(stopped, AISmeltRules.InputUse(stopped, Tin)) && AISmeltRules.ClearFirst(stopped, Bar, AISmeltRules.InputUse(stopped, Tin)) == null
            && AISmeltRules.PutBlock(stopped, Bar, AISmeltRules.InputUse(stopped, Tin)).Contains("출력이 막혀 멈춤 — 출력을 꺼내면 이어짐") && AISmeltRules.StateText(stopped, Tin, null, 1000).Contains("출력이 막혀 멈춤 — 출력을 꺼내면 이어짐")
            && !AISmeltRules.OutputStops(View("TinOre", 10, "TinBar", 3), AISmeltRules.InputUse(View("TinOre", 10, "TinBar", 3), Tin)),
            "SM53. 작은 것 8: an input behind another result in the output is 'stopped by the output — taking it out resumes it' (its own result there is not)");
        Program.Check(AISmeltRules.RememberedInputRoom(View("CopperOre", 10, "", 0), Tin) == 0 && AISmeltRules.RememberedInputRoom(View("CopperOre", 10, "", 0), Bar) == 9989 && AISmeltRules.RememberedInputRoom(null, Bar) == 9999,
            "SM54. 작은 것 9: out of view, another material in the input leaves no room");
        Program.Check(AISmeltRules.PutObserved(5, 5, 0, 0, 30, 5, 0, 25) == 5 && AISmeltRules.PutObserved(5, 5, 5, 1, 30, 5, 0, 25) == 5 && AISmeltRules.PutObserved(5, 5, 0, 0, 30, 0, 0, 30) == 0
            && AISmeltRules.PutObserved(5, 5, 0, 0, 30, 15, 0, 25) == 5 && AISmeltRules.PutObserved(10, 5, 0, 0, 30, 0, 1, 30) == 5,
            "SM55. 작은 것 2: a press is seen by the input's increase (output growth counted back) or by the bag + chests' decrease; never more than the press moves");
        var w = new SmeltWatch(); var sv = View("CopperOre", 25, "", 0);
        AISmeltRules.Watch(w, sv, 100); for (long tt = 103; tt <= 109; tt += 3) AISmeltRules.Watch(w, sv, tt);
        bool at9 = AISmeltRules.Stalled(w, sv, Bar, 109);
        AISmeltRules.Watch(w, sv, 110);
        Program.Check(AISmeltRules.StallAfter(4f) == 9f && AISmeltRules.StallAfter(30f) == 45f && !at9 && AISmeltRules.Stalled(w, sv, Bar, 110) && AISmeltRules.StillFor(w, sv, Bar, 110) == 10,
            "SM56. 고칠 것 2: material in and nothing moving beyond one piece + margin (4 s + 5 s) is a stop");
        AISmeltRules.Watch(w, View("CopperOre", 20, "CopperBar", 1), 111);
        var backW = new SmeltWatch(); AISmeltRules.Watch(backW, sv, 100); AISmeltRules.Watch(backW, sv, 200);
        var tw = new SmeltWatch(); AISmeltRules.Watch(tw, View("CopperOre", 25, "", 0, 3f), 100); AISmeltRules.Watch(tw, View("CopperOre", 25, "", 0, 2f), 103);
        Program.Check(!AISmeltRules.Stalled(w, View("CopperOre", 20, "CopperBar", 1), Bar, 111) && !AISmeltRules.Stalled(backW, sv, Bar, 200) && AISmeltRules.StillFor(tw, View("CopperOre", 25, "", 0, 2f), Bar, 103) == 0
            && !AISmeltRules.Stalled(w, View("", 0, "CopperBar", 5), Bar, 500),
            "SM57. a change of input / output, a moving timer, or a station just back in view is progress; nothing coming is never a stop");
        Program.Check(AISmeltRules.StallText(sv, Bar, 12).Contains("멈췄을 수 있음 — 전기·자동화 조건 확인") && AISmeltRules.StallText(sv, Bar, 12).Contains("가공 타이머가 보이지 않음") && AISmeltRules.StallText(View("CopperOre", 25, "", 0, 2f), Bar, 12).Contains("2초에서 멈춤")
            && AISmeltRules.StalledWaitLabel("x").Contains("목표 진척으로 세지 않음"), "SM58. the stop words: power / automation, the timer not seen or stuck");
        var al = Load(3); al.Alerted = true; var al2 = AISmeltRules.FromSaved(AISmeltRules.Strings(al), AISmeltRules.Numbers(al));
        var prev = AISmeltRules.FromSaved(new[] { "station:Furnace@3,0", "CopperBar", "CopperOre" }, new long[] { 5, 40, 3, 55, 99 });
        Program.Check(al2.Count == 1 && al2[0].Alerted && AISmeltRules.Numbers(al).Length == AISmeltRules.NumbersPer && prev.Count == 1 && prev[0].Expected == 3 && !prev[0].Alerted && prev[0].ReadyUnix == 99,
            "SM59. 작은 것 6: the smelt_ready mark survives memory.json; the 30c0093c 5-number layout reads as not alerted");

        // the choice refinement (Core/AIFieldChoices.Refine) with a smelt take step
        var list = new List<FieldChoice>
        {
            new FieldChoice { kind = "smeltwait", key = "smeltwait:1:1" },
            new FieldChoice { kind = "wait", key = "wait" },
            new FieldChoice { kind = "mine", key = "mine:1,1", products = new List<string> { "Dirt" }, visible = true },
            new FieldChoice { kind = "attack", key = "attack:9" },
        };
        AIFieldChoices.Refine(list, new FieldGoal { kind = GoalKind.Smelt, item = "CopperBar" });
        bool Kept(string kind) => list.Exists(x => x.kind == kind && !x.removed);
        Program.Check(Kept("smeltwait") && Kept("attack") && !Kept("wait") && !Kept("mine"),
            "SM50. smelt step: waiting beside the station stays (it serves the step), the plain wait and unrelated gathering go, combat stays");
        var put = new List<FieldChoice> { new FieldChoice { kind = "mine", key = "mine:2,2", products = new List<string> { "CopperOre" }, visible = true } };
        var pg = new FieldGoal { kind = GoalKind.Smelt, item = "CopperBar" }; pg.wanted.Add("CopperOre");
        AIFieldChoices.Refine(put, pg);
        Program.Check(!put[0].removed, "SM51. a put step short of ore keeps ore mining");
        RunShareEmpty();
    }

    // 공용생활 커밋 2 (design.md 2-5, §11 N-1): TakeOutcome — what this member may take / will be able to take, the walk's
    // need left; Empty is not a completion. SM34 and K4 keep their share.empty off meaning (TakeDone above, Live6FixTests);
    // with share.empty on (AISmelt.GoalDone uses TakeOutcome) the same scenes are Empty — the intended change (I9).
    static void RunShareEmpty()
    {
        const string K = "station:Furnace@-1,-3";
        var e1 = AISmeltRules.TakeOutcome(0, 0, -1, true, 0, 0, "출력·나올 것은 모두 남의 계획 몫(Claude 10)", out string t1, K, "CopperBar");
        Program.Check(e1 == TakeEnd.Empty && t1.StartsWith("station:Furnace@-1,-3에서 내가 꺼낼 CopperBar이(가) 없음 — 이번 단계 가방 확보 0개라 완료가 아님(빈손 꺼내기).") && t1.EndsWith("(Claude 10)"),
            "SM-E1. nothing takeable and nothing coming for me, nothing received → Empty, with the note: " + t1);
        var e2 = AISmeltRules.TakeOutcome(3, 6, -1, true, 0, 0, "", out string t2, K, "CopperBar");
        Program.Check(e2 == TakeEnd.Done && t2.Contains("내가 꺼낼 CopperBar·나올 것이 더 없음") && t2.Contains("가방 확보 3개, 3개 모자람"), "SM-E2. received > 0 and nothing more for me → Done (short said): " + t2);
        Program.Check(AISmeltRules.TakeOutcome(0, 6, -1, true, 0, 4, "", out _) == TakeEnd.NotYet && AISmeltRules.TakeOutcome(0, 6, -1, true, 2, 0, "", out _) == TakeEnd.NotYet, "SM-E3. something coming (or takeable) for me → NotYet");
        // E4 (R6): the station's output and its input are all others' shares — takeableMine 0, comingMine 0 for me, though the station is busy
        Program.Check(AISmeltRules.TakeOutcome(0, 0, -1, true, AIShareClaims.TakeableMine(6, 6, 0, 0), AIShareClaims.ComingMine(8, 0, 0, 0), "", out _) == TakeEnd.Empty,
            "SM-E4. only others' shares are coming out (output 6 backed by another, 8 coming none usable) → Empty, not a wait");
        Program.Check(AISmeltRules.TakeOutcome(0, 0, -1, false, 0, 0, "", out _) == TakeEnd.NotYet && AISmeltRules.TakeOutcome(2, 2, -1, false, 0, 0, "", out string t5) == TakeEnd.Done && t5 == "꺼내기 2/2개 가방 확보 확인",
            "SM-E5. out of view → NotYet (go and look); a count met is Done seen or not");
        // E6 (N-1): after my own put, a take without count — need = the step's walk take (plan-added 6) + my later draws; my output is mine (backed): to the bag, not the chest
        int takeable6 = AIShareClaims.TakeableMine(6, 0, 0, 6);
        var split6 = AIShareClaims.SplitTake(6, 20, 6, 0, false, takeable6, 0, true, 8);
        var e6 = AISmeltRules.TakeOutcome(6, 0, 0, true, 0, 0, "", out string t6);
        Program.Check(takeable6 == 6 && split6.Mine == 6 && split6.Deposit == 0 && AISmeltRules.TakeOutcome(0, 0, 6, true, takeable6, 0, "", out _) == TakeEnd.NotYet && e6 == TakeEnd.Done,
            "SM-E6. own put then a take without count: all 6 of my results to the bag (none to the chest); need met → Done: " + t6);
        // E7 (N-1): the need is met while output with no share on it is left and nothing goes to a chest (dep 0) → Done, not waiting forever
        var e7 = AISmeltRules.TakeOutcome(4, 0, 0, true, 5, 3, "", out string t7);
        Program.Check(e7 == TakeEnd.Done && AISmeltRules.TakeOutcome(4, 0, 2, true, 5, 3, "", out _) == TakeEnd.NotYet && AISmeltRules.TakeOutcome(4, 0, 2, true, 0, 0, "", out _) == TakeEnd.Done,
            "SM-E7. need met (needLeft 0) with unclaimed output left → Done; need left 2 and something for me → NotYet; need left but nothing for me → Done (short): " + t7);
        Program.Check(AISmeltRules.TakeEmptyHead == "smelt_take_empty" && AIShareRules.EmptySwitch == "share.empty.on", "SM-E8. the head word (not a trigger) and the switch file");
        // SM34 · K4 with share.empty on: nothing there at all (received 0, nothing in the output, nothing coming) is Empty, not completed
        var v0 = new SmeltView { Key = "station:Furnace@3,0", Station = "Furnace", Visible = true, SeenUnix = 1000 };
        Program.Check(AISmeltRules.TakeDone(0, 0, v0, "CopperBar", Bar, out _) && AISmeltRules.TakeOutcome(0, 0, -1, true, 0, AISmeltRules.Coming(v0, Bar), "", out _, v0.Key, "CopperBar") == TakeEnd.Empty,
            "SM34 (share.empty on). the same empty station: off ends the step (TakeDone, SM34 kept), on gives Empty — the intended change");
        Program.Check(AISmeltRules.TakeOutcome(0, 0, -1, true, 0, 0, "", out _) == TakeEnd.Empty,
            "K4 (share.empty on). a smelt take with nothing to take or wait for is no longer completed before the blocked candidate — it is Empty and dev-3a R5 decides again (off: K4 in L6 as it was)");
    }

    static bool AIGoals_Measured(GoalKind k) { var c = AIGoalKinds.Of(k).Completion; return c == GoalCompletion.Feature; }
}
