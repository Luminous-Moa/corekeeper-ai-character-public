// Gear questions, the answer's lock and confirmed storage events.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class BagTidyTests
{
    public static void RunX2b()
    {
        string pl = Src("AIPlanner.BagTidy.cs"), pc = Src("AIPlanner.cs"), rep = Src("AIPlanReport.cs"), fz = Src("Core/AIReportFourZone.cs"), bt = Src("AIShare.BagTidy.cs");
        string report = Body(pl, "internal static BagTidyDraft BagTidyGather(");
        // 1. two triggers only: (가) the LLM plan's end mark on plan_done / goal_done, (나) periodic while the idle work / a standing hold runs;
        //    the retry once; in the main base; never while the host's stop is open; the (가) mark read by the next report only
        Check(report.Contains("string kind = led.TakeAsk(trigger, S.Idle.Active || S.HeldWatch && !S.Plan.Active && !AIGoals.Goal.IsReal);") && report.Contains("bool ask = inMain && !HostHoldOpen && kind != null;")
            && !Regex.IsMatch(report, "trigger == \""),
            "X2b-1 tidy_ask: the case is BagTidyLedger.TakeAsk's ((가) end mark, (나) standing periodic, retry once — value checks in BAGTIDY-FIX1); main base; no host stop; no trigger of its own");
        int call = fz.IndexOf("string bagTidy = TrimTrailingComma(AIReportGear.BagTidyJson(input.BagTidyDraft, input.Gear, esc));", StringComparison.Ordinal), lost = fz.IndexOf("parts.Add(\"\\\"lost_on_down\\\":\" + AIReportVitals.LostOnDownJson(input.Vitals, esc));", StringComparison.Ordinal);
        string gat = Src("AIReportGather.cs");
        int gLost = gat.IndexOf("AIVitals.PruneLosses(F.NowT);", StringComparison.Ordinal), gCall = gat.IndexOf("F.BagTidyDraft = AIPlanner.BagTidyGather(server, player, trigger, F.ReportId);", StringComparison.Ordinal);
        Check(call > 0 && lost > call && lost - call < 450 && rep.Contains("AIReportFourZone.Render(input)") && gLost > 0 && gCall > gLost, "X2b-1 wiring: tidy_ask next to lost_on_down in 4-zone state.body");
        Check(report.Contains("if (gear == null || gear.KindOrder.Count == 0) return null;")
              && report.Contains("led.Asked(reportId, trigger);") && !report.Contains("TidyAskRows")
              && !report.Contains("PutRowsTo"),
            "X2b-2 only due gear starts a question, without looking up storage destinations");
        // 4. the answer's lock: read (bad names / values aside)
        var p4 = AIPlanProtocol.Read("{\"ok\":true,\"error\":null,\"answer\":{\"decision\":\"keep\",\"stash\":{\"Wood\":true},\"lock\":{\"CookedSoup\":true,\"Torch\":false,\"Slime\":0,\"WallDirtBlock\":100,\"Max\":9999,"
            + "\"Bad\":\"x\",\"Neg\":-1,\"Half\":1.5,\"Big\":10000,\"Null\":null,\"3x\":1}}}").Answer;
        Check(p4 != null && p4.Lock != null && p4.Lock.Count == 5 && p4.Lock["CookedSoup"] == AIBagLock.All && p4.Lock["Torch"] == 0 && p4.Lock["Slime"] == 0 && p4.Lock["WallDirtBlock"] == 100 && p4.Lock["Max"] == 9999
            && p4.LockBad.OrderBy(k => k, StringComparer.Ordinal).SequenceEqual(new[] { "3x", "Bad", "Big", "Half", "Neg", "Null" })
            && AIPlanProtocol.Read("{\"ok\":true,\"error\":null,\"answer\":{\"decision\":\"keep\",\"stash\":{\"Wood\":true}}}").Answer.Lock == null,
            "X2b-4 the mod reads lock as the bridge (true all, false and 0 none, 1 … 9999 that many; bad ones named apart); a stash field is not read");
        Check(pc.Contains("        UnusedGearPending(an, act == StaleAction.TalkOnly);\n        BagTidyAskAnswer(a.decision, act == StaleAction.TalkOnly, refusedAll);\n")
            && pc.IndexOf("        ApplyLock(server, player, an);", StringComparison.Ordinal) is int lockAt && lockAt > pc.IndexOf("string valuableChanged = AIExpedition.SetValuable(an?.Valuable);", StringComparison.Ordinal)
            && lockAt < pc.IndexOf("            // asked again once already and still stale: the say and order are kept", StringComparison.Ordinal) && lockAt < pc.IndexOf("        S.Plan.Set(src, steps); S.PlanTrigger = _reqTrigger;", StringComparison.Ordinal),
            "X2b-4 wiring: the lock is applied beside valuable, before a stale or refused answer returns and before the plan is set");
        var led5 = new BagTidyLedger();
        led5.Asked(1, "plan_done"); led5.AskTaken();
        Check(led5.AskReport == -1 && led5.TakeAsk("retry", false) == null, "X2b-5 accepted gear report does not retry");
        led5.Asked(7, "periodic"); led5.AskDropped();
        Check(led5.AskReport == -1 && led5.TakeAsk("retry", false) == "retry" && led5.TakeAsk("retry", false) == null,
            "X2b-5 a dropped gear question is retried once");
        string ans = Body(pl, "private static void BagTidyAskAnswer("), end = Body(pl, "private static void BagTidyAnswerEnd(int report, bool taken)"), del = Src("AIPlanner.Delivery.cs");
        Check(end.Contains("if (led.AskReport == report) led.AskDropped(!taken && _pendingTrigger != null && _pendingTrigger == led.AskTrigger);")
            && del.Contains("PauseSettle(rid, now);") && del.Contains("BagTidyAnswerEnd(rid, alertsAccepted);")
            && ans.Contains("S.BagTidy.AskReport != _reqReport) return;") && ans.Contains("if (talkOnly) S.BagTidy.AskDropped();")
            && ans.Contains("else if (refusedAll || decision != \"set\") S.BagTidy.AskTaken();") && !pl.Contains("FrontPending"),
            "X2b-5 dropped questions and refused answers are settled without scheduling storage");
        Check(!pl.Contains("BAGTIDY-ASK")
            && Body(pl, "private static void BagTidyMissing(").Contains("bad.IndexOf(\"가방에 없\", StringComparison.Ordinal) < 0) return;") && Body(pl, "private static void BagTidyMissing(").Contains("BAGTIDY-MISSING {st.Item} tidy=#")
            && pc.Contains("BagTidyMissing(st, bad);") && Src("AIPlanner.Share.cs").Contains("AIShare.TidyPut(cur.Item, cur.Where);"),
            "X2b-6c actual puts still feed BAGTIDY-MISSING without general bag question telemetry");
        var led8 = new BagTidyLedger(); led8.Put("CaveGuardianKey", true, "chest:3,4", 10f); led8.Put("Wood", false, "chest:1,1", 11f);
        Check(led8.Stored.Count == 1 && led8.Stored["CaveGuardianKey"] == "chest:3,4" && led8.Puts.Count == 2 && led8.PutNo["Wood"] == 2, "X2b-6c the puts noted (every item, its number), the Special ones for stored_special");
        Check(report.StartsWith("internal static BagTidyDraft BagTidyGather(") && report.Contains("if (!AITestSwitches.ChestSortActive) return null;")
            && Body(bt, "internal static List<(string item, int n, string where)> StoredSpecialGather()").Contains("if (!AITestSwitches.ChestSortActive) return null;")
            && ans.Contains("if (!AITestSwitches.ChestSortActive ||") && end.Contains("if (!AITestSwitches.ChestSortActive) return;")
            && fz.Contains("AIReportGear.MeField(input.Me, input.Vitals, input.Gear, esc)") && !Src("Core/AIReportGear.cs").Contains("\\\"bag_tidy\\\"") && Src("Core/AIReportGear.cs").Contains("\\\"stored_special\\\"")
            && Src("../../../Tools/ai-bridge/brief.md").Contains("tidy_ask") && Src("../../../Tools/ai-bridge/brief.md").Contains("\"lock\":{") && !Src("../../../Tools/ai-bridge/brief.md").Contains("stash"),
            "X2b-7 off: the gear question and stored_special are not reported; brief.md carries the tidy_ask and lock rules and no stash");
        // 8. stored_special: found by name in the main base's chests (a move only changes the place), none: the row goes with an event; 150 chars
        string sl = AIBagTidy.StoredLine(new List<(string, int, string)> { ("CaveGuardianKey", 1, "chest:Chest@-1,4") });
        string sl2 = AIBagTidy.StoredLine(Enumerable.Range(0, 10).Select(i => ("UniqueShard" + i, 1, "chest:Chest@-10,-10")).ToList());
        string ss = Body(bt, "internal static List<(string item, int n, string where)> StoredSpecialGather()");
        Check(sl == "상자에 넣은 귀한 물건: CaveGuardianKey 1 → chest:Chest@-1,4 (꺼내려면 take)" && sl2.Length <= AIBagTidy.StoredChars && AIBagTidy.StoredLine(new List<(string, int, string)>()) == ""
            && ss.Contains("var chests = AIBase.KnownChests().FindAll(c => InMainBase(c.tile.x, c.tile.y));") && ss.Contains("foreach (var f in found) led.Stored[f.item] = f.where;")
            && ss.Contains("led.Stored.Remove(g); AIPlanner.AddEventRecord(EventRecord.StorageTidySpecialMissing(g), force: true);"),
            $"X2b-8 stored_special: the line ({sl.Length} chars, ≤ {AIBagTidy.StoredChars}), searched in every main-base chest by name (moved: the place changes), gone: dropped with an event");
        // 9. take is not blocked for these (2-8): CheckGoal's take reads no object type; the plan's material fill puts a take of any item
        string inv = Src("AIInventory.cs"); int cg = inv.IndexOf("public static string CheckGoal(World world, Entity player, GoalKind kind, ObjectID item, int count, string where, int keep, int slot, string gearSet = null)", StringComparison.Ordinal);
        int cgEnd = cg < 0 ? -1 : inv.IndexOf("if (kind == GoalKind.Drop || kind == GoalKind.Give)", cg, StringComparison.Ordinal);
        string take = cg > 0 && cgEnd > cg ? inv.Substring(cg, cgEnd - cg) : "";
        Check(take.Contains("if (kind == GoalKind.Take && (item == ObjectID.None || count <= 0)) return \"꺼낼 물품과 양수 개수 필요\";") && !take.Contains("objectType") && !take.Contains("Storable")
            && Src("Core/AIPlanMaterials.cs").Contains("prep.Add(new PlanStep(\"take\", row.Item, k, \"chest:\" + c.Key));"),
            "X2b-9 a take of a key item, a pet or a unique part passes CheckGoal (no kind check); the material fill puts a take of any item");
    }
}
