// SORD 고침 1 (review-impl.md 중1): the deposit part written by what was split when sent (SmeltOrderPlan.Deposit carried by the Sent record), not
// by a read again at the confirm — (가) the owner came beside between the send and the confirm, (나) the piece in process (D6) the confirm's
// read leaves out.
using System;
using System.Collections.Generic;

public static partial class SmeltOrderTests
{
    public static void RunFix2() { SentPlanA(); SentPlanB(); Wiring6(); }

    // (가) Claude (Away, first) 3 and my (ChatGPT's) 2 out; I send my finishing take 2 + Claude's 3; before the confirm Claude stands beside (Here)
    static void SentPlanA()
    {
        SmeltOrderBook B() { var b = new SmeltOrderBook(); b.NotePut("Claude", F, Bar, Ore, 3, 0); b.NotePut("ChatGPT", F, Bar, Ore, 2, 1000); return b; }
        var away = new Dictionary<string, SmeltLineState> { ["Claude"] = SmeltLineState.Away, ["ChatGPT"] = SmeltLineState.Here };
        var here = new Dictionary<string, SmeltLineState> { ["Claude"] = SmeltLineState.Here, ["ChatGPT"] = SmeltLineState.Here };
        var b1 = B(); var a1 = b1.Allocate(F, Bar, 5, 0, "ChatGPT", 0, null, States(b1, away));
        var plan = SmeltOrderPlan.Deposit(a1, "ChatGPT", 2, 3, false);
        var t1 = b1.NoteTake("ChatGPT", F, Bar, 5, 2, 5, 0, States(b1, here), plan: plan);
        var b0 = B(); var t0 = b0.NoteTake("ChatGPT", F, Bar, 5, 2, 5, 0, States(b0, here));
        Program.Check(plan.Count == 1 && plan[0].E.Member == "Claude" && plan[0].N == 3 && plan[0].Move && t1.MovedAll == 3 && t1.Moved[0].Member == "Claude" && t1.UnknownDeposit == 0 && b1.Lines(F, Bar)[0].MovedOpen == 3
            && t0.MovedAll == 0 && t0.UnknownDeposit == 3,
            $"SORD-FIX2 (중1 가) Claude came beside between my send and its confirm: its 3 sent for it stay its reservation (moved {t1.MovedAll}); by a read at the confirm they went public ({t0.UnknownDeposit})");
        // fewer came than sent: the plan's back shrinks first
        var b2 = B(); var a2 = b2.Allocate(F, Bar, 5, 0, "ChatGPT", 0, null, States(b2, away));
        var t2 = b2.NoteTake("ChatGPT", F, Bar, 4, 2, 5, 0, States(b2, here), plan: SmeltOrderPlan.Deposit(a2, "ChatGPT", 2, 3, false));
        Program.Check(t2.Mine == 2 && t2.MovedAll == 2 && t2.UnknownDeposit == 0, "SORD-FIX2 4 of 5 came: mine 2, then 2 of Claude's 3 (the plan's back is what did not come)");
    }

    // (나) Claude (Away) 2, me 1, Gemini 2 — out 3 (Claude's 2, my 1), Gemini's first piece in process (D6: out of the input, not in the output), input 1
    static void SentPlanB()
    {
        SmeltOrderBook B() { var b = new SmeltOrderBook(); b.NotePut("Claude", F, Bar, Ore, 2, 0); b.NotePut("ChatGPT", F, Bar, Ore, 1, 1000); b.NotePut("Gemini", F, Bar, Ore, 2, 2000); return b; }
        var st = new Dictionary<string, SmeltLineState> { ["Claude"] = SmeltLineState.Away, ["ChatGPT"] = SmeltLineState.Here, ["Gemini"] = SmeltLineState.Here };
        var b1 = B(); var a1 = b1.Allocate(F, Bar, 3, 1, "ChatGPT", 1, null, States(b1, st));   // the send's read: my take's in-process piece counted (TakeShareOf)
        var t1 = b1.NoteTake("ChatGPT", F, Bar, 3, 1, 3, 1, States(b1, st), plan: SmeltOrderPlan.Deposit(a1, "ChatGPT", 1, 2, false));
        var b0 = B(); var t0 = b0.NoteTake("ChatGPT", F, Bar, 3, 1, 3, 1, States(b0, st));
        Program.Check(a1.CutInRead == 0 && t1.MovedAll == 2 && b1.Lines(F, Bar)[0].Moved == 2 && t0.MovedAll == 1,
            $"SORD-FIX2 (중1 나) the D6 piece: Claude's 2 moved as sent (moved {t1.MovedAll}); a read at the confirm without the piece cut Claude's line to 1 (moved {t0.MovedAll})");
    }

    static void Wiring6()
    {
        var sm = Src("AISmelt.cs");
        Program.Check(sm.Contains("x.Plan = AIShare.SmeltOrderOn && t.Alloc != null ? SmeltOrderPlan.Deposit(t.Alloc, OrderMe, again.Mine, again.Deposit, false) : null;")
            && sm.Contains("x.Plan = SmeltOrderPlan.Deposit(a, OrderMe, mine, Math.Max(0, x.Amount - mine), x.HereToo);")
            && sm.Contains("Plan = _x.Plan });") && sm.Contains("HereToo = sent.HereToo, Plan = sent.Plan }")
            && sm.Contains("AIShare.OrderStateOf, hereToo, x.Plan);"),
            "SORD-FIX2 wiring: the split right before sending (take) and the clear's send make the plan; the Sent record and its late confirm carry it; the confirm writes by it");
    }
}
