// 안 쓰는 물건 정리 묶음 ① 고침 1 (같은 폴더 code-review-1.md): 상-1 a host stop by keep / ask while ⑥ walks stops the body before ⑥ closes,
// 중-1 (HEAD 결정) the same trigger sent again after a bridge error / 409 / time-out carries tidy_ask again with its signature back, 하-1 a
// report on the way cut, 하-2 an overlap answer kept as keep, 하-3 ② (and T2 on) keep PlanTaken, 하-4 stale plans' names out at the cap,
// 하-5 the look times out of the W state. Values first (Core), the wiring after.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BagTidyTests
{
    public static void RunFix1()
    {
        // 상-1: the order AITidyWaitRules.After gives — the host's stop set, then the walking store stopped, then ⑥ closed
        var walking = new TidyWaitState(); walking.Open("keep", "periodic keep", 0f, 0); walking.Running = true;
        var a1 = AITidyWaitRules.After("keep", true, false, false, false, false, walking);
        var idle = new TidyWaitState(); idle.Open("hold", "periodic hold", 0f, 0);
        var a2 = AITidyWaitRules.After("ask", true, false, false, false, false, idle);
        var a3 = AITidyWaitRules.After("hold", true, true, false, false, false, walking);
        var a4 = AITidyWaitRules.After("hold", true, false, false, false, false, walking);   // Refuse to the host: what ran goes on
        var a5 = AITidyWaitRules.After("keep", false, false, false, false, false, walking); // periodic keep while ⑥ walks: it goes on
        var a6 = AITidyWaitRules.After("keep", false, false, false, false, false, new TidyWaitState());
        var a7 = AITidyWaitRules.After("keep", true, false, true, false, false, walking);    // host keep with a plan running: no stop set
        Check(a1.SetHeld && a1.StopBody && a1.Close == "호스트가 멈춤" && !a1.TryOpen
            && a2.SetHeld && !a2.StopBody && a2.Close == "호스트가 멈춤"
            && a3.SetHeld && a3.StopBody && a3.Close == "호스트가 멈춤"
            && !a4.SetHeld && !a4.StopBody && a4.Close == "호스트가 시킨 hold" && !a4.TryOpen
            && !a5.SetHeld && !a5.StopBody && a5.Close == null && !a5.TryOpen
            && !a6.SetHeld && a6.TryOpen && a6.Close == null
            && !a7.SetHeld && !a7.StopBody && a7.Close == null,
            "FIX1 상-1 After: a host keep / ask / Stop hold while ⑥ walks — stop set, the body stopped, ⑥ closed (not walking: no stop); a host Refuse closes without a stop; a periodic keep leaves ⑥; nothing open: may open");
        string pl = Src("AIPlanner.BagTidy.cs"), ab = Body(pl, "private static void BagTidyAfterAnswer(");
        int iSet = ab.IndexOf("if (step.SetHeld) HostHeldSet(decision);", StringComparison.Ordinal), iStop = ab.IndexOf("if (step.StopBody) AIBody.Stop(server, player, now, \"호스트가 멈춤(정리 전용 대기 닫음)\", true);", StringComparison.Ordinal),
            iClose = ab.IndexOf("if (step.Close != null) TidyWaitClose(step.Close);", StringComparison.Ordinal), iOpen = ab.IndexOf("if (!step.TryOpen) return;", StringComparison.Ordinal);
        Check(iSet > 0 && iStop > iSet && iClose > iStop && iOpen > iClose && !Body(pl, "private static void HostHeldSet(").Contains("TidyWaitClose"),
            "FIX1 상-1 wiring: the game side runs After in its order — set, stop the body, close, then the open (HostHeldSet no longer closes before the stop)");
        // 중-1 (HEAD): a (가) report not taken (a bridge error, 409, a time-out: the same trigger sent again) carries tidy_ask again; its signature back
        var led = new AIBagStash(); led.EndAsk = true;
        string k1 = led.TakeAsk("plan_done", false);
        led.Asked(12, "Mushroom:8", new List<string> { "Torch" }, 1, 0f, "plan_done");
        bool sigNow = !led.BagShows("Mushroom:8", 5f);
        led.AskDropped(true);   // the answer did not come (an error): the same trigger queued again (고침 2)
        bool sigBack = led.BagShows("Mushroom:8", 6f);
        string k2 = led.TakeAsk("plan_done", false);   // the same report sent again
        string k3 = led.TakeAsk("plan_done", false);   // a later plan_done of no end mark: nothing
        var ledB = new AIBagStash(); ledB.Asked(3, "A:1", null, 1, 0f, "plan_done"); ledB.AskDropped(true);
        string kOther = ledB.TakeAsk("host_said", false), kAfter = ledB.TakeAsk("plan_done", false);   // another trigger first: the once is gone
        var ledC = new AIBagStash(); ledC.Asked(4, "A:1", null, 1, 0f, "periodic"); ledC.AskDropped();
        string kRetry = ledC.TakeAsk("retry", false);   // a dropped answer's retry report (as before)
        var ledD = new AIBagStash(); ledD.EndAsk = true; string kHost = ledD.TakeAsk("host_said", false), kLate = ledD.TakeAsk("plan_done", false);   // host_said won: (가) dropped
        Check(k1 == "가" && sigNow && sigBack && k2 == "retry" && k3 == null && kOther == null && kAfter == null && kRetry == "retry" && kHost == null && kLate == null
            && new AIBagStash().TakeAsk("periodic", true) == "나" && new AIBagStash().TakeAsk("periodic", false) == null,
            $"FIX1 중-1 TakeAsk: (가) once; not taken → its signature back and the same trigger sent again carries it ({k2}), once; another trigger first drops it; a dropped answer's retry as before; host_said winning drops (가)");
        string pc = Src("AIPlanner.cs") + "\n" + Src("AIPlanner.Delivery.cs"), rep = Body(pl, "internal static BagTidyDraft BagTidyGather(");
        Check(rep.Contains("led.Asked(reportId, showBag ? sig : null, showSoon ? soon.ConvertAll(x => x.Item) : null, showBag ? bag.Count : 0, now, trigger);")
            && rep.Contains("bool showBag = bag.Count > 0 && (retry || led.BagShows(sig, now))")
            && pc.Contains("if (code == 409) {") && pc.Contains("PauseSettle(rid, now);") && pc.Contains("BagTidyAnswerEnd(rid, alertsAccepted);"),
            "FIX1 중-1 wiring: the report notes its trigger; every answer not taken (409, error, time-out return before Apply) ends in BagTidyAnswerEnd → AskDropped; the re-sent report carries the bag past the signature");
        // 고침 2 (하-6): a dropped answer (retry queued, or nothing) whose next report happens to be the same trigger carries nothing; its retry does
        var ledE = new AIBagStash(); ledE.Asked(21, "Mushroom:8", null, 1, 0f, "plan_done"); ledE.AskDropped(false);
        string kSame = ledE.TakeAsk("plan_done", false);
        var ledF = new AIBagStash(); ledF.Asked(22, "Mushroom:8", null, 1, 0f, "plan_done"); ledF.AskDropped(false);
        string kRetryF = ledF.TakeAsk("retry", false);
        string endBody = Body(pl, "private static void BagTidyAnswerEnd(int report, bool taken)");
        Check(kSame == null && kRetryF == "retry" && endBody.Contains("led.AskDropped(taken == false && _pendingTrigger != null && _pendingTrigger == led.AskTrigger);"),
            "FIX1 하-6 the same trigger carries the lines only when the answer's end queued that very trigger again (409, error, time-out); a dropped answer's next report of the same trigger by chance: none (its retry: yes)");
        // 하-1: a report cut (/ai stop, the test hold, /ai upper off) or aborted during build/send prep ends its tidy_ask as not taken
        string settleBody = Body(pc, "private static void SettleDelivery("), upperOffBody = Body(pc, "private static void DiscardForUpperOff("), rollbackBody = Body(pc, "private static void RollbackUnbuilt(");
        Check(settleBody.Contains("AlertsSettled(rid, alertsAccepted);") && settleBody.Contains("BagTidyAnswerEnd(rid, alertsAccepted);")
              && upperOffBody.Contains("AlertsSettled(rid, false);") && upperOffBody.Contains("BagTidyAnswerEnd(rid, false);")
              && rollbackBody.Contains("AlertsSettled(rid, false);") && rollbackBody.Contains("BagTidyAnswerEnd(rid, false);")
              && Body(pl, "private static void BagTidyAnswerEnd(int report, bool taken)").Contains("if (!taken) led.PutDropped();")
              && Body(pl, "private static void BagTidyAnswerEnd(int report, bool taken)").Contains("if (!taken) led.KeptDropped();"),
            "FIX1 하-1 the cuts/held-send failure of a report on the way and the report-build catch put tidy_ask/tidy_put/stash_kept back");
        // 하-2: an overlap answer whose steps were all done already stays a keep — its stash joins the running plan, the host's stop and ⑥ untouched
        string ok2 = Body(pl, "private static void BagTidyOverlapKeep(");
        int credited = pc.IndexOf("AddEventRecord(EventRecord.CraftSmeltAllCredited(_reqReport, S.Plan.Source), force: true);", StringComparison.Ordinal), keepCall = pc.IndexOf("BagTidyOverlapKeep();", StringComparison.Ordinal), release = pc.IndexOf("HostHeldRelease(\"set\");", StringComparison.Ordinal);
        Check(credited > 0 && keepCall > credited && release > keepCall && ok2.Contains("led.Add(S.Plan.Keeps ? S.Plan.KeepsSource ?? \"\" : \"\", taken,") && !ok2.Contains("HostHeldRelease") && !ok2.Contains("TidyWaitClose") && !ok2.Contains("led.Set("),
            "FIX1 하-2 an overlap answer kept as keep: its stash added to the running plan (not Set over it), no release, ⑥ left; the set's release comes after that branch");
        // 하-3: ② keeps this plan's takes (PlanTaken), and T2 with chest sorting active
        var plan = new AIPlanQueue(); plan.Set("llm:a#2", new List<PlanStep> { St("take", "CopperBar", 6) });
        var needs = new TidyBagNeeds(null, null, TidyBagNeeds.Taken(plan, true));
        var row = needs.Row("CopperBar", ShareKind.Material, 6, 0, out int takenCount);
        row.On = true; row.Stash = 0;
        Check(takenCount == 6 && AIShareRules.TidyPlan(new List<TidyItem> { row }, null, AIShareRules.TidyAt.StepEnd).Count == 0
            && TidyBagNeeds.Taken(plan, false).Count == 0,
            "FIX1 하-3 completing a take protects all six bars even with a stash of zero; before completion the current take adds nothing");
        // 하-4: at the cap the names of a plan that is neither the running one nor the stopped one T3 guards go first
        var full = new AIBagStash();
        // 재검수 6 사소-C: the oldest plan's names sort last by name (Zold…), and the plans end at different times (5 · 8 · 10) — the time decides
        var old = new Dictionary<string, int>(); for (int i = 0; i < 20; i++) old["Zold" + i.ToString("D2")] = 0;
        var t3 = new Dictionary<string, int>(); for (int i = 0; i < 5; i++) t3["Stop" + i] = 0;
        var cur = new Dictionary<string, int>(); for (int i = 0; i < 5; i++) cur["Cur" + i] = 0;
        full.Add("llm:a#1", old, "plan #1", 0f); full.Add("llm:a#2", t3, "plan #2", 5f); full.Add("llm:a#3", cur, "plan #3", 8f);   // #1 carried at 5, #2 at 8
        full.Carry(null, 10f);   // #3 stopped at 10 (the hold's caller carries by the plan running: none)
        var over = full.Add("", new Dictionary<string, int> { ["Furnace"] = 0, ["Slime"] = 1 }, "hold #9", 10f, "llm:a#2");
        // 가방 남김 D5 · 재검수 5 사소-2: the earlier plans' names are carried (not dropped as stale); at the cap the oldest carried names make room
        Check(over.Count == 0 && full.KeepFor("Furnace", "", 11f) == 0 && full.Named("Stop0", "llm:a#2", 11f) && full.Named("Cur0", "llm:a#3", 11f) && full.Named("Cur4", "", 11f)
              && !full.Named("Zold00", "llm:a#1", 11f) && !full.Named("Zold01", "", 11f) && full.Named("Zold02", "", 11f) && full.Count == AIBagStash.MaxItems,
            $"FIX1 하-4 at the cap (D5): the earlier plans' names carried, the two carried longest ago (plan #1, at 5) make room — the later stopped plans kept by time, none refused ({full.Count} names)");
        // 하-5: the look times are out of the captured state (no field changing every second in BagStash / TidyWait)
        Check(typeof(AIBagStash).GetField("LookAt") == null && typeof(TidyWaitState).GetField("LookAt") == null && pl.Contains("private static readonly Dictionary<string, float[]> _bagLooks"),
            "FIX1 하-5 the planner's look times live in a static table, not in BagStash / TidyWait (the W capture of them does not change every second)");
    }
}
