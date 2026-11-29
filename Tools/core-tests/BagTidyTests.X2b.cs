// 안 쓰는 물건 정리 X2b (design.md 2-4 · 2-8 · 4-2 · 4-3 · 7-2 X2b): the report's tidy_ask (bag · soon, two triggers, the 30-minute signature),
// the answer's "stash" (read, refused, dropped, retry once), stash_hint (back_up, an open grave once, outside the base), the foretold soon items,
// stored_special, the BAGTIDY-ASK / BAGTIDY-MISSING lines, take not blocked, off = the report as before.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class BagTidyTests
{
    static AIBagTidy.Row R(string item, int n, string to = "[재료] -3,2", string word = "", bool rest = false) => new AIBagTidy.Row { Item = item, N = n, To = to, Word = word, Rest = rest };

    public static void RunX2b()
    {
        string pl = Src("AIPlanner.BagTidy.cs"), pc = Src("AIPlanner.cs"), rep = Src("AIPlanReport.cs"), bt = Src("AIShare.BagTidy.cs");
        string report = Body(pl, "internal static string BagTidyReport(");
        // 1. two triggers only: (가) the LLM plan's end mark on plan_done / goal_done, (나) periodic while the idle work / a standing hold / ⑥ runs;
        //    the retry once; in the main base; never while the host's stop is open; the (가) mark read by the next report only
        Check(report.Contains("string kind = led.TakeAsk(trigger, S.Idle.Active || S.TidyWait.Active || S.HeldWatch && !S.Plan.Active && !AIGoals.Goal.IsReal);") && report.Contains("if (inMain && !HostHoldOpen && kind != null)")
            && Regex.Matches(report, "trigger == \"([a-z_]+)\"").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().SequenceEqual(new[] { "back_up", "host_said" }),   // 가방 남김 실기 D1: host_said tells the put row (stash_hint), not tidy_ask
            "X2b-1 tidy_ask: the case is AIBagStash.TakeAsk's ((가) end mark, (나) standing periodic, retry once — value checks in BAGTIDY-FIX1); main base; no host stop");
        int lost = rep.IndexOf("sb.Append($\"\\\"lost_on_down\\\":{AIVitals.LossReportJson(nowT, Esc)},\");", StringComparison.Ordinal), call = rep.IndexOf("string bagTidy = AIPlanner.BagTidyReport(server, player, trigger, reportId, Esc); if (bagTidy != \"\") sb.Append(bagTidy);", StringComparison.Ordinal);
        Check(lost > 0 && call > lost && call - lost < 200, "X2b-1 wiring: tidy_ask / stash_hint right after lost_on_down (top level: lost_on_down is a top-level field of the report)");
        // 2. the lines: bag — the kinds that stay unless named (food included), no gear, no material, no named item; soon — the deferred not foretold
        // 가방 남김 기본값 (사용자 결정 2026-11-24): seeds, chests, bombs and Other go in by default (0) — no longer asked, like materials
        Check(AIShareRules.AskKind(ShareKind.Food) && AIShareRules.AskKind(ShareKind.Healing) && AIShareRules.AskKind(ShareKind.Station)
            && !AIShareRules.AskKind(ShareKind.Seed) && !AIShareRules.AskKind(ShareKind.Chest) && !AIShareRules.AskKind(ShareKind.Explosive) && !AIShareRules.AskKind(ShareKind.Other)
            && !AIShareRules.AskKind(ShareKind.Tool) && !AIShareRules.AskKind(ShareKind.Material) && !AIShareRules.AskKind(ShareKind.Torch) && !AIShareRules.AskKind(ShareKind.Special)
            && AIShareRules.Deferred(ShareKind.Torch) && AIShareRules.Deferred(ShareKind.Special) && !AIShareRules.Deferred(ShareKind.Food)
            && !AIShareRules.Deferred(ShareKind.Seed) && !AIShareRules.Deferred(ShareKind.Chest) && !AIShareRules.Deferred(ShareKind.Explosive) && !AIShareRules.Deferred(ShareKind.Other),
            "X2b-2 bag asks food · healing · stations (no gear, no material, no seed · chest · bomb · other: they go in); soon the torch and Special");
        string rows = Body(bt, "internal static void TidyAskRows(");
        Check(rows.Contains("if (!ask && !defer && !tell || led.Named(it, planSource, now) || defer && led.Foretold(it, now)) continue;") && rows.Contains("int held = AIBasePlan.Carried(me, it); if (held >= kv.Value) continue;")
            && rows.Contains("Rest = rest != null && rest.Exists(s => s != null && s.Item == it)"),
            "X2b-2 wiring: a named item, a foretold one, a carried station are not asked; '(남은 단계가 씀)' when the rest names it");
        string line = AIBagTidy.Line(new List<AIBagTidy.Row> { R("BombPepperSeed", 14, word: "씨앗"), R("Furnace", 1, "[설치물] -1,4", "시설"), R("Mushroom", 8, "", "음식", true) }, AIBagTidy.BagChars);
        var many = Enumerable.Range(0, 40).Select(i => R("Item" + i.ToString("D2"), i + 1, "[재료] -10,-10", "음식")).ToList();
        string cut = AIBagTidy.Line(many, AIBagTidy.BagChars), soonCut = AIBagTidy.Line(many, AIBagTidy.SoonChars);
        Check(line == "BombPepperSeed 14→[재료] -3,2 (씨앗) · Furnace 1→[설치물] -1,4 (시설) · Mushroom 8→상자 없음 (음식) (남은 단계가 씀)" && cut.Length <= AIBagTidy.BagChars && cut.EndsWith("가지", StringComparison.Ordinal)
            && soonCut.Length <= AIBagTidy.SoonChars && AIBagTidy.KindWord(ShareKind.Special, "PlayerGrave", "PlaceablePrefab") == "묘비석" && AIBagTidy.KindWord(ShareKind.Special, "CaveGuardianKey", "KeyItem") == "열쇠"
            && AIBagTidy.KindWord(ShareKind.Special, "PetDog", "Pet") == "펫" && AIBagTidy.KindWord(ShareKind.Special, "Shard", "UniqueCraftingComponent") == "고유 부품" && AIBagTidy.KindWord(ShareKind.Other, "StoneskinPotion", "Eatable") == "효과 물약",
            $"X2b-2 the rows' words, '상자 없음', '(남은 단계가 씀)'; 400 / 200 chars with '외 n가지' ({cut.Length}, {soonCut.Length})");
        // 3. the 30-minute signature (4-2 조건 4, Q2 (a)'s form): the same bag lines not again; no stash answered → once more after 30 min; then only when the bag changes
        var led = new AIBagStash(); string sig = AIBagTidy.Sig(new List<AIBagTidy.Row> { R("Mushroom", 8), R("BombPepperSeed", 14) });
        bool s1 = led.BagShows(sig, 0f); led.Asked(5, sig, null, 2, 0f); led.AskTaken(false, 1f);
        bool s2 = led.BagShows(sig, 100f), s3 = led.BagShows(sig, 1801f); led.Asked(9, sig, null, 2, 1801f); led.AskTaken(false, 1802f);
        bool s4 = led.BagShows(sig, 9000f), s5 = led.BagShows(AIBagTidy.Sig(new List<AIBagTidy.Row> { R("Mushroom", 9) }), 1900f);
        var led2 = new AIBagStash(); led2.Asked(3, sig, null, 2, 0f); led2.AskTaken(true, 1f);
        Check(s1 && !s2 && s3 && !s4 && s5 && !led2.BagShows(sig, 5000f) && sig == "BombPepperSeed:14,Mushroom:8",
            "X2b-3 signature: first yes, within 30 min no, unanswered once more after 30 min, then no until the bag changes; answered: not again");
        // 4. the answer's stash: read (bad names / values aside), false = this plan none put, gear refused, 30 at most, a name not in the bag kept
        var p4 = AIPlanProtocol.Read("{\"ok\":true,\"error\":null,\"answer\":{\"decision\":\"keep\",\"stash\":{\"BombPepperSeed\":true,\"Torch\":false,\"StoneskinPotion\":1,\"Bad\":\"x\",\"Neg\":-1,\"3x\":1}}}").Answer;
        Check(p4 != null && p4.Stash != null && p4.Stash.Count == 3 && p4.Stash["BombPepperSeed"] == 0 && p4.Stash["Torch"] == AIBagStash.AllStay && p4.Stash["StoneskinPotion"] == 1
            && p4.StashBad.Count == 3 && AIPlanProtocol.Read("{\"ok\":true,\"error\":null,\"answer\":{\"decision\":\"keep\"}}").Answer.Stash == null,
            "X2b-4 the mod reads stash as the bridge (true 0, false all stay, 1 kept; bad ones named apart); no stash: null");
        string st4 = Body(pl, "private static void BagTidyStash(");
        Check(st4.Contains("AIShare.KindOn(server, id) == ShareKind.Tool) { refused.Add((k, \"장비는 gear로\")); continue; }") && st4.Contains("if (taken.Count >= AIPlanProtocol.StashMax) { refused.Add((k, $\"{AIPlanProtocol.StashMax}개 넘음\")); continue; }")
            && st4.Contains("refused.Add((b, \"이름·값 꼴이 아님\"))") && !st4.Contains("InBag") && st4.Contains("if (decision == \"set\") led.PendingSet = taken;")
            && st4.Contains("led.Add(decision == \"hold\" || !S.Plan.Active ? \"\" : S.Plan.Source ?? \"\", taken,")
            && AIBagTidy.StashEvent(new List<(string, int)> { ("BombPepperSeed", 0), ("StoneskinPotion", 1) }, new List<(string, string)> { ("CopperSword", "장비는 gear로") }) == "stash: BombPepperSeed 전부·StoneskinPotion 1개 남김 받음 / CopperSword 거절(장비는 gear로)",
            "X2b-4 refused: gear, the 31st on, a bad entry; a name not in the bag kept (a grave's items); set → its plan, keep / ask → the running plan, hold / nothing running → unbound; the event");
        Check(pc.Contains("string valuableChanged = AIExpedition.SetValuable(an?.Valuable);\n        BagTidyStash(server, player, an, a.decision, act == StaleAction.TalkOnly, refusedAll);")
            && pc.Contains("TidyWaitClose(\"새 set 답\"); BagTidySetTaken(src);") && Body(pl, "private static void BagTidySetTaken(").Contains("led.Set(src, taken, $\"set #{_reqReport}\", now);"),
            "X2b-4 wiring: read beside valuable (before the decision's branches: ⑥ sees a hold's stash), a set's names taken with the plan it set");
        // 5 · 6d. a dropped answer (rejected, Drop, an error, a set not taken) puts the lines and the signature back; the very next retry report carries them once;
        //         TalkOnly drops the stash and puts the lines back; refusedAll drops the stash (an event) and counts the soon items foretold
        var led5 = new AIBagStash(); led5.Asked(1, "A:1", null, 1, 0f); led5.AskTaken(true, 1f);
        led5.Asked(7, "B:2", new List<string> { "Torch" }, 1, 10f); led5.AskDropped();
        bool back = led5.BagSig == "A:1" && led5.BagSigAnswered && led5.RetryOnce && led5.AskReport == -1 && !led5.Foretold("Torch", 11f);
        Check(back && led5.BagShows("B:2", 12f), "X2b-5 dropped: the signature and its answered mark are back, nothing foretold, the retry once set — the lines go again");
        string end = Body(pl, "private static void BagTidyAnswerEnd(");
        Check(end.Contains("if (led.AskReport == report) { AskLog(led, \"dropped\"); led.AskDropped(taken == false && _pendingTrigger != null && _pendingTrigger == led.AskTrigger); }") && pc.Contains("PauseSettle(answered, now); BagTidyAnswerEnd(answered); }")
            && st4.Contains("if (talkOnly)") && st4.Contains("if (mine) { AskLog(led, \"dropped\"); led.AskDropped(); }") && st4.Contains("if (given) AddEvent(\"stash: 계획이 거절되어 지정도 받지 않음\", true);")
            && st4.Contains("if (mine) { AskLog(led, given ? \"yes\" : \"no\"); led.AskTaken(given, now); }"),
            "X2b-5 wiring: an answer not taken (any path) puts the lines back at the answer's end; TalkOnly as dropped; refusedAll: stash dropped with its event, soon foretold");
        // 6d: the retry once only for the retry trigger right after; another trigger first drops it (the report reads and clears it)
        Check(report.IndexOf("led.RetryOnce = false;", StringComparison.Ordinal) < report.IndexOf("float3 p = AIBody.Pos(server, player);", StringComparison.Ordinal) && report.Contains("bool showBag = bag.Count > 0 && (retry || led.BagShows(sig, now))"),
            "X2b-6d retry once: read and cleared by the next report whatever its trigger (another trigger first: gone); the retry carries the bag lines past the signature");
        // 6. stash_hint (H2): back_up and an open grave whatever the place, a grave once (once more after a dropped answer), outside the base three kinds and 30 min;
        //    not with tidy_ask (that returns first); 200 chars
        string lostJson = "[{\"down\":3,\"ago_s\":40,\"fell_at\":\"tile:40,-12\",\"items\":{\"CopperOre\":16},\"grave\":{\"at\":\"tile:40,-12\",\"seen_ago_s\":null,\"state\":\"남아 있음(마지막으로 본 때 기준)\"}},"
            + "{\"down\":2,\"ago_s\":400,\"fell_at\":\"tile:1,1\",\"items\":{},\"grave\":{\"at\":\"tile:1,1\",\"seen_ago_s\":5,\"state\":\"없어짐(그 자리에서 더는 보이지 않음)\"}},{\"down\":1,\"ago_s\":900,\"fell_at\":\"tile:2,2\",\"items\":{},\"grave\":null}]";
        var graves = AIBagTidy.OpenGraves(lostJson);
        var led6 = new AIBagStash(); led6.Hinted(11, 3, null, 0f); bool once = led6.HintedDowns.Contains(3); led6.HintDropped(); bool again = !led6.HintedDowns.Contains(3);
        led6.Hinted(12, 3, null, 1f); led6.HintDropped(); bool notThird = led6.HintedDowns.Contains(3);
        Check(graves.Count == 1 && graves[0] == 3 && AIBagTidy.OpenGraves("[]").Count == 0 && AIBagTidy.OpenGraves(null).Count == 0 && once && again && notThird && AIBagTidy.StashHint.Length <= 200,
            $"X2b-6 open graves read from lost_on_down (down 3 only); once per grave, once more after a dropped answer, not a third time; the hint ≤ 200 chars ({AIBagTidy.StashHint.Length})");
        Check(report.Contains("bool hint = trigger == \"back_up\" || down >= 0;") && report.Contains("if (!hint && !inMain && AIBase.BaseDist(p) > AIBase.HomeArrive)")
            && report.Contains("if (kinds >= AIBagTidy.HintBagKinds && (ks != led.HintSig || now - led.HintSigAt >= AIBagTidy.SigSeconds))")
            && report.IndexOf("return $\"\\\"tidy_ask\\\"", StringComparison.Ordinal) < report.IndexOf("bool hint =", StringComparison.Ordinal) && end.Contains("if (led.HintReport == report) { if (!taken) led.HintDropped(); else led.HintReport = -1; }"),
            "X2b-6 wiring: back_up / an open grave anywhere, outside the base by the 30-minute kinds signature; a report with tidy_ask carries no hint; a dropped answer gives the grave once more");
        // 6b. 예고: the soon items of a report are foretold when its answer is taken (set: at the set's taking, before ①), not when dropped; ① clears them
        var led7 = new AIBagStash(); led7.Asked(4, null, new List<string> { "Torch", "PetDog" }, 0, 0f);
        bool before = !led7.Foretold("Torch", 1f); led7.AskTaken(false, 1f);
        Check(before && led7.Foretold("Torch", 2f) && led7.Foretold("PetDog", 2f) && Body(pl, "private static void BagTidySetTaken(").Contains("led.FrontPending = true;")
            && Body(pl, "private static void BagTidySetTaken(").IndexOf("led.AskTaken(", StringComparison.Ordinal) < Body(pl, "private static void BagTidySetTaken(").IndexOf("led.FrontPending = true;", StringComparison.Ordinal),
            "X2b-6b 예고: the answer taken foretells the soon items (a set's at its taking, so ① puts them; then cleared)");
        // 6c. the measures (M5): BAGTIDY-ASK per report with bag / soon (answered yes / no / dropped), BAGTIDY-MISSING for a step that cannot start for an item a tidy put in the hour
        Check(pl.Contains("AIPlayerSpikeMod.Log($\"BAGTIDY-ASK #{led.AskReport} bag={led.AskBag} soon={led.AskSoonN} answered={answered}\");")
            && Body(pl, "private static void BagTidyMissing(").Contains("bad.IndexOf(\"가방에 없\", StringComparison.Ordinal) < 0) return;") && Body(pl, "private static void BagTidyMissing(").Contains("BAGTIDY-MISSING {st.Item} tidy=#")
            && pc.Contains("    {\n        BagTidyMissing(st, bad);") && Src("AIPlanner.Share.cs").Contains("if (AITestSwitches.ChestSortActive && kind == AIPlanShare.Tidy && cur != null)\n            {\n                AIShare.TidyPut(cur.Item, cur.Where);")
            && Body(bt, "internal static void TidyErrandEnded(").Contains("TidyPut(item, where);"),
            "X2b-6c BAGTIDY-ASK (yes / no / dropped) and BAGTIDY-MISSING (StepCannotStart's '가방에 없음' within the hour of a tidy put: plan tidy steps and idle errands)");
        var led8 = new AIBagStash(); led8.Put("CaveGuardianKey", true, "chest:3,4", 10f); led8.Put("Wood", false, "chest:1,1", 11f);
        Check(led8.Stored.Count == 1 && led8.Stored["CaveGuardianKey"] == "chest:3,4" && led8.Puts.Count == 2 && led8.PutNo["Wood"] == 2, "X2b-6c the puts noted (every item, its number), the Special ones for stored_special");
        // 7. off: the report as before — no tidy_ask, stash_hint, bag_tidy, stored_special; the stash not read
        Check(report.StartsWith("internal static string BagTidyReport(") && report.Contains("if (!AITestSwitches.ChestSortActive) return \"\";")
            && Body(bt, "internal static string StoredSpecialJson(").Contains("if (!AITestSwitches.ChestSortActive) return \"\";") && Body(bt, "internal static string BagTidyJson(").Contains("if (!AITestSwitches.ChestSortActive) return \"\";")
            && st4.Contains("if (!AITestSwitches.ChestSortActive) return;") && end.Contains("if (!AITestSwitches.ChestSortActive) return;")
            && rep.Contains("\\\"enemies_in_view\\\":{o.enemies.Count},{AIShare.BagTidyJson(Esc)}{AIShare.StoredSpecialJson(Esc)}\\\"gear\\\"")
            && !Src("../../../Tools/ai-bridge/brief.md").Contains("tidy_ask") && !Src("../../../Tools/ai-bridge/brief.md").Contains("stash"),
            "X2b-7 off: every report part returns \"\" (the report's bytes as before), the stash is not read; brief.md untouched (no tidy_ask in it)");
        // 8. stored_special: found by name in the main base's chests (a move only changes the place), none: the row goes with an event; 150 chars
        string sl = AIBagTidy.StoredLine(new List<(string, int, string)> { ("CaveGuardianKey", 1, "chest:Chest@-1,4") });
        string sl2 = AIBagTidy.StoredLine(Enumerable.Range(0, 10).Select(i => ("UniqueShard" + i, 1, "chest:Chest@-10,-10")).ToList());
        string ss = Body(bt, "internal static string StoredSpecialJson(");
        Check(sl == "상자에 넣은 귀한 물건: CaveGuardianKey 1 → chest:Chest@-1,4 (꺼내려면 take)" && sl2.Length <= AIBagTidy.StoredChars && AIBagTidy.StoredLine(new List<(string, int, string)>()) == ""
            && ss.Contains("var chests = AIBase.KnownChests().FindAll(c => InMainBase(c.tile.x, c.tile.y));") && ss.Contains("foreach (var f in found) led.Stored[f.item] = f.where;")
            && ss.Contains("led.Stored.Remove(g); AIPlanner.AddEvent($\"tidy: 상자에 넣었던 {g}이(가) 본 기지 상자에서 안 보임"),
            $"X2b-8 stored_special: the line ({sl.Length} chars, ≤ {AIBagTidy.StoredChars}), searched in every main-base chest by name (moved: the place changes), gone: dropped with an event");
        // 9. take is not blocked for these (2-8): CheckGoal's take reads no object type; the plan's material fill puts a take of any item
        string inv = Src("AIInventory.cs"); int cg = inv.IndexOf("public static string CheckGoal(World world, Entity player, GoalKind kind, ObjectID item, int count, string where, int keep, int slot)", StringComparison.Ordinal);
        int cgEnd = cg < 0 ? -1 : inv.IndexOf("if (kind == GoalKind.Drop || kind == GoalKind.Give)", cg, StringComparison.Ordinal);
        string take = cg > 0 && cgEnd > cg ? inv.Substring(cg, cgEnd - cg) : "";
        Check(take.Contains("if (kind == GoalKind.Take && (item == ObjectID.None || count <= 0)) return \"꺼낼 물품과 양수 개수 필요\";") && !take.Contains("objectType") && !take.Contains("Storable")
            && Src("Core/AIPlanMaterials.cs").Contains("prep.Add(new PlanStep(\"take\", row.Item, k, \"chest:\" + c.Key));"),
            "X2b-9 a take of a key item, a pet or a unique part passes CheckGoal (no kind check); the material fill puts a take of any item");
    }
}
