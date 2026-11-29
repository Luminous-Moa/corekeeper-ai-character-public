// SORD 고침 1 (review-impl.md 하1 · 하2 · 하5 · 하6 · 하8): a hold saved with no line comes back as the member's own, the switch's first read,
// no pickup with no chest, an order move after the base rank, the order log's own set and pace.
using System;
using System.Collections.Generic;

public static partial class SmeltOrderTests
{
    public static void RunFix4() { RejoinHold(); BaseRank(); Wiring8(); }

    static void RejoinHold()
    {
        var b = new SmeltOrderBook();
        SmeltOrderBook.FromSaved(new[] { SmeltOrderBook.HoldMark, F, Bar }, new long[] { 500, 0, 0, 0, 0, 0, 0, 0, 0 }, out var lines, out var holds);
        string how = b.Rejoin("Grok", lines, holds);
        Program.Check(lines.Count == 0 && holds.Count == 1 && how == "saved" && b.HoldsOf("Grok").Count == 1 && b.HoldsOf("").Count == 0,
            "SORD-FIX4 (하1) a saved hold with no line comes back as the member's own (not an owner \"\")");
    }

    static void BaseRank()
    {
        var r = new ShareRegistry();
        r.AddOwed("ChatGPT", Bar, 2, "Claude", Chest, "order", 0, from: F2, fromOrder: true);   // moved at another base's station: rank 1 here
        r.AddOwed("ChatGPT", Bar, 2, "Gemini", Chest, "old", 0, from: F);                      // this base: rank 0
        r.StoreConfirmed("ChatGPT", Bar, 2, Chest, true, 10, o => o.From == F ? 0 : 1);
        var r2 = new ShareRegistry();
        r2.AddOwed("ChatGPT", Bar, 2, "Claude", Chest, "order", 0, from: F, fromOrder: true); r2.AddOwed("ChatGPT", Bar, 2, "Gemini", Chest, "old", 0, from: F);
        r2.StoreConfirmed("ChatGPT", Bar, 2, Chest, true, 10, o => 0);
        Program.Check(r.DepositFor("Gemini").Count == 1 && r.DepositFor("Claude").Count == 0 && r2.DepositFor("Claude").Count == 1 && r2.DepositFor("Gemini").Count == 0,
            "SORD-FIX4 (하6) the base rank first (another base's order move waits for its own base's chest), the order move first within a rank");
    }

    static void Wiring8()
    {
        var so = Src("AIShare.SmeltOrder.cs"); var pso = Src("AIPlanner.SmeltOrder.cs"); var sm = Src("AISmelt.cs");
        Program.Check(so.Contains("get { if (!_sordSaid) SmeltOrderSwitch(Time.realtimeSinceStartup);") && so.Contains("private static float _sordAt = float.NegativeInfinity;"),
            "SORD-FIX4 (하2) the switch file is read at the first SmeltOrderOn read (the planner runs before the first share tick): no frame on with smeltorder.off");
        Program.Check(pso.Contains("if (where == null) return null;   // 고침 1 (하5)") && sm.Contains("foreach (var t in S.orderLog.Offer(text, NowMs))") && sm.Contains("OrderLogFlush();"),
            "SORD-FIX4 (하5 · 하8) no pickup step with no chest; the order log has its own set and says a head no oftener than every 10 s");
    }
}
