// Report retry, acceptance and plan protection.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BagTidyTests
{
    public static void RunFix1()
    {
        string pl = Src("AIPlanner.BagTidy.cs");
        // 중-1 (HEAD): a (가) report not taken (a bridge error, 409, a time-out: the same trigger sent again) carries tidy_ask again; its report number cleared
        var led = new BagTidyLedger(); led.EndAsk = true;
        string k1 = led.TakeAsk("plan_done", false);
        led.Asked(12, "plan_done");
        bool pending = led.AskReport == 12 && led.AskTrigger == "plan_done";
        led.AskDropped(true);
        string k2 = led.TakeAsk("plan_done", false);   // the same report sent again
        string k3 = led.TakeAsk("plan_done", false);   // a later plan_done of no end mark: nothing
        var ledB = new BagTidyLedger(); ledB.Asked(3, "plan_done"); ledB.AskDropped(true);
        string kOther = ledB.TakeAsk("host_said", false), kAfter = ledB.TakeAsk("plan_done", false);   // another trigger first: the once is gone
        var ledC = new BagTidyLedger(); ledC.Asked(4, "periodic"); ledC.AskDropped();
        string kRetry = ledC.TakeAsk("retry", false);   // a dropped answer's retry report (as before)
        var ledD = new BagTidyLedger(); ledD.EndAsk = true; string kHost = ledD.TakeAsk("host_said", false), kLate = ledD.TakeAsk("plan_done", false);   // host_said won: (가) dropped
        Check(k1 == "가" && pending && led.AskReport == -1 && k2 == "retry" && k3 == null && kOther == null && kAfter == null && kRetry == "retry" && kHost == null && kLate == null
            && new BagTidyLedger().TakeAsk("periodic", true) == "나" && new BagTidyLedger().TakeAsk("periodic", false) == null,
            $"FIX1 중-1 TakeAsk: (가) once; not taken → its report number cleared and the same trigger sent again carries it ({k2}), once; another trigger first drops it; a dropped answer's retry as before; host_said winning drops (가)");
        string pc = Src("AIPlanner.cs") + "\n" + Src("AIPlanner.Delivery.cs"), rep = Body(pl, "internal static BagTidyDraft BagTidyGather(");
        Check(rep.Contains("led.Asked(reportId, trigger);")
            && rep.Contains("UnusedGearGather(server, player, reportId, trigger, retry, asker, now)")
            && pc.Contains("if (code == 409) {") && pc.Contains("PauseSettle(rid, now);") && pc.Contains("BagTidyAnswerEnd(rid, alertsAccepted);"),
            "FIX1 중-1 wiring: the report notes its trigger; every answer not taken (409, error, time-out return before Apply) ends in BagTidyAnswerEnd → AskDropped; the re-sent report carries the gear past the signature");
        // 고침 2 (하-6): a dropped answer (retry queued, or nothing) whose next report happens to be the same trigger carries nothing; its retry does
        var ledE = new BagTidyLedger(); ledE.Asked(21, "plan_done"); ledE.AskDropped(false);
        string kSame = ledE.TakeAsk("plan_done", false);
        var ledF = new BagTidyLedger(); ledF.Asked(22, "plan_done"); ledF.AskDropped(false);
        string kRetryF = ledF.TakeAsk("retry", false);
        string endBody = Body(pl, "private static void BagTidyAnswerEnd(int report, bool taken)");
        Check(kSame == null && kRetryF == "retry" && endBody.Contains("led.AskDropped(!taken && _pendingTrigger != null && _pendingTrigger == led.AskTrigger);"),
            "FIX1 하-6 the same trigger carries the lines only when the answer's end queued that very trigger again (409, error, time-out); a dropped answer's next report of the same trigger by chance: none (its retry: yes)");
        // 하-1: a report cut (/ai stop, the test hold, /ai upper off) or aborted during build/send prep ends its tidy_ask as not taken
        string settleBody = Body(pc, "private static void SettleDelivery("), upperOffBody = Body(pc, "private static void DiscardForUpperOff("), rollbackBody = Body(pc, "private static void RollbackUnbuilt(");
        Check(settleBody.Contains("AlertsSettled(rid, alertsAccepted);") && settleBody.Contains("BagTidyAnswerEnd(rid, alertsAccepted);")
              && upperOffBody.Contains("AlertsSettled(rid, false);") && upperOffBody.Contains("BagTidyAnswerEnd(rid, false);")
              && rollbackBody.Contains("AlertsSettled(rid, false);") && rollbackBody.Contains("BagTidyAnswerEnd(rid, false);")
              && Body(pl, "private static void BagTidyAnswerEnd(int report, bool taken)").Contains("UnusedAnswerEnd(report, taken);"),
            "FIX1 하-1 the cuts/held-send failure of a report on the way and the report-build catch put tidy_ask back");
        // 하-2: an overlap answer whose steps were all done already stays a keep: its gear question answered, the host's stop untouched
        string ok2 = Body(pl, "private static void BagTidyAskTaken(");
        int credited = pc.IndexOf("AddEventRecord(EventRecord.CraftSmeltAllCredited(_reqReport, S.Plan.Source), force: true);", StringComparison.Ordinal), keepCall = pc.IndexOf("BagTidyAskTaken();", StringComparison.Ordinal), release = pc.IndexOf("HostHeldRelease(\"set\");", StringComparison.Ordinal);
        Check(credited > 0 && keepCall > credited && release > keepCall && ok2.Contains("S.BagTidy.AskReport == _reqReport) S.BagTidy.AskTaken();") && !ok2.Contains("HostHeldRelease"),
            "FIX1 하-2 an overlap answer kept as keep: its gear question taken, no release; the set's release comes after that branch");
        // 하-3: the tidy protects completed takes
        var plan = new AIPlanQueue(); plan.Set("llm:a#2", new List<PlanStep> { St("take", "CopperBar", 6) });
        var needs = new TidyBagNeeds(null, null, TidyBagNeeds.Taken(plan, true));
        var row = needs.Row("CopperBar", ShareKind.Material, 6, 0, out int takenCount);
        Check(takenCount == 6 && AIShareRules.TidyPlan(new List<TidyItem> { row }, null).Count == 0
            && TidyBagNeeds.Taken(plan, false).Count == 0,
            "FIX1 하-3 completing a take protects all six bars; before completion the current take adds nothing");
    }
}
