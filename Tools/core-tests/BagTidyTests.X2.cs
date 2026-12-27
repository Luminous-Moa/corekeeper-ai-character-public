// Plan hooks and idle work must leave ordinary inventory alone.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BagTidyTests
{
    static readonly IdleWorkParams IP = IdleWorkParams.Default;
    static IdleWorkState IdleOn() { var st = new IdleWorkState(); st.Start("계획 3/5단계에서 막힘", 0f); return st; }
    internal static string Body(string src, string head)
    {
        int a = src.IndexOf(head, StringComparison.Ordinal); if (a < 0) return "";
        int b = src.IndexOf("\n    }\n", a, StringComparison.Ordinal); return b < 0 ? src.Substring(a) : src.Substring(a, b - a);
    }

    public static void RunX2()
    {
        var st = IdleOn();
        var f = new IdleFacts { InBase = true, InBag = i => 5, WaitRow = 2 };
        f.Deposits.Add(("CopperBar", 2, "chest:1,1", -1));
        f.UnusedTake = () => new IdleUnusedPick { Item = "TinSword", From = "chest:4,4", Slot = 2 };
        var deposit = AIIdleWork.Decide(st, f, IP);
        f.Deposits.Clear();
        var unused = AIIdleWork.Decide(st, f, IP);
        f.UnusedTake = null;
        var wait = AIIdleWork.Decide(st, f, IP);
        Check(deposit.Action == "deposit" && deposit.DepositCount == 2 && deposit.DepositSlot == -1 && unused.Action == "unused" &&
            unused.Unused.Item == "TinSword" && wait.Action == "wait" && wait.Row == 2,
            "X2-1 idle with a full bag only returns owed items, takes a marked chest gear out or waits");

        string pc = Src("AIPlanner.cs"), pl = Src("AIPlanner.BagTidy.cs"), sh = Src("AIPlanner.Share.cs");
        string front = Body(sh, "private static void ShareSetFront("), after = Body(sh, "private static void ShareAfterDone(");
        string before = Body(sh, "private static PlanStep ShareBeforeStep(");
        Check(front.Contains("AIPlanRules.IsHostTrigger(S.PlanTrigger)") && front.Contains("AIShare.DepositSteps(true)")
            && after.Contains("AIShare.DepositSteps(false)") && after.Contains("PickupAfterDone(")
            && before.Contains("PickupAtStart(") && before.Contains("AIShare.DepositSteps(true, true)")
            && new[] { front, after, before }.All(body => !body.Contains("TidySteps(") && !body.Contains("ShareFrontTidy(") && !body.Contains("BlockRefill(")),
            "X2-2 start, step end and departure preserve deposits and pickups without automatic store or refill");
        Check(BagTidyLedger.ShouldAskGear(true, false) && !BagTidyLedger.ShouldAskGear(true, true) && !BagTidyLedger.ShouldAskGear(false, false)
            && after.Contains("if (AIPlanShare.T1(true, S.Plan.HasNext, AtMainBase(server, player), kind))")
            && after.Contains("BagTidyT1Held();") && Src("AIPlanner.StepResult.cs").Contains("BagTidyPlanDone(S.Plan.Source);"),
            "X2-3 a completed non-host plan at the main base still triggers gear review");
        Check(BagTidyLedger.ShouldHold("hold", true, true, true, false, false)
            && !BagTidyLedger.ShouldHold("hold", true, false, false, false, false)
            && !BagTidyLedger.ShouldHold("hold", false, true, false, false, false),
            "X2-12 only a stopping hold from the host sets the host stop");
        // 12c. released at six places only: set taken (beside HeldWatch = false), /ai goal, a real goal, the idle work, /ai stop, a reset — not keep / ask / periodic / a down
        var rel = new[] { pc.Contains("        HostHeldRelease(\"set\"); BagTidyAskTaken();"), pc.Contains("S.HeldWatch = false;\n        HostHeldRelease(\"host_goal\");"),
            Src("AIGoals.cs").Contains("        Goal = g;\n        if (g.IsReal) AIPlanner.HostHeldRelease(\"goal\");"), pc.Contains("HostHeldRelease(\"idle\");"),
            pc.Contains("HostHeldRelease(\"stop\");"), pc.Contains("HostHeldRelease(\"reset\");") };
        int releases = Count(pc + pl + Src("AIGoals.cs"), "HostHeldRelease(\"");
        Check(rel.All(x => x) && releases == 6,
            $"X2-12c the host's stop is released at the six places only ({string.Join("", rel.Select(x => x ? "1" : "0"))}, {releases} calls): no keep / ask / periodic / down release");
        int setAt = pc.IndexOf("        HostHeldRelease(\"set\");", StringComparison.Ordinal), limit = pc.IndexOf("var limitReject = AIExpedition.BindPlanLimits(steps, carry);", StringComparison.Ordinal), refused = pc.IndexOf("        if (refusedAll)\n", StringComparison.Ordinal);
        int overlapKeep = pc.IndexOf("            BagTidyAskTaken();\n            Applied++;", StringComparison.Ordinal), planSet = pc.IndexOf("        S.Plan.Set(src, steps); S.PlanTrigger = _reqTrigger;", StringComparison.Ordinal);
        Check(setAt > limit && limit > refused && refused > 0 && overlapKeep > limit && setAt > overlapKeep && planSet > setAt, "X2-12c a set not taken (limitOwner), refusedAll, TalkOnly and an overlap answer kept as keep (고침 1 하-2) return before the release line; the release right before the plan is set");
        foreach (string decision in new[] { "keep", "ask" })
            Check(BagTidyLedger.ShouldHold(decision, true, false, false, false, false)
                && !BagTidyLedger.ShouldHold(decision, true, false, true, false, false)
                && !BagTidyLedger.ShouldHold(decision, true, false, false, true, false)
                && !BagTidyLedger.ShouldHold(decision, true, false, false, false, true)
                && !BagTidyLedger.ShouldHold(decision, false, false, false, false, false),
                $"X2-12f only a host {decision} with no ongoing work sets the host stop");
    }
}
