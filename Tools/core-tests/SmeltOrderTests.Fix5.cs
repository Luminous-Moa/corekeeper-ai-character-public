// SORD 고침 2 (review-impl-2.md 하-1, 하-4 · 하-5 문구): the order log says a text only when it says it; one held back by the 10 s pace is said once
// the pace allows — the state the log ends on is in it.
using System;
using System.Collections.Generic;

public static partial class SmeltOrderTests
{
    public static void RunFix5() { LogGate(); Words5(); }

    static void LogGate()
    {
        var g = new SmeltOrderLogGate();
        var a = g.Offer("take CopperBar at F: [Claude 3]", 0);
        var b = g.Offer("take CopperBar at F: [Claude 2]", 3000);    // held (pace)
        var c = g.Offer("take CopperBar at F: [Claude 1]", 6000);    // held, replaces the one before
        var d = g.Flush(9000);                                        // not yet
        var e = g.Flush(10500);                                       // the pace allows: the last held once
        var f = g.Flush(30000);
        var h = g.Offer("take CopperBar at F: [Claude 1]", 40000);   // said already
        var k = g.Offer("take CopperBar at F: [Claude 2]", 41000);   // never said before (it was only held): said now
        var o = g.Offer("herewait over at F (CopperBar 2)", 3500);  // another head: its own pace
        Program.Check(a.Count == 1 && b.Count == 0 && c.Count == 0 && d.Count == 0 && e.Count == 1 && e[0].EndsWith("[Claude 1]") && f.Count == 0 && h.Count == 0 && k.Count == 1 && o.Count == 1,
            "SORD-FIX5 (하-1) a text held back by the 10 s pace is not marked said; the head's last held text is said once the pace allows; a text said is not said again");
    }

    static void Words5()
    {
        var sm = Src("AISmelt.cs"); var pso = Src("AIPlanner.SmeltOrder.cs");
        Program.Check(sm.Contains("초 더 보이지 않으면 '옮겨진 뒤 행방 모름'으로 이 단계는 끝남)") && Src("Core/AIReportWorld.cs").Contains("{(left > 0 || there > 0 ? \" — smelt take나 그 몫이 든 상자에서 take로"),
            "SORD-FIX5 (하-4 · 하-5) the Unsure wait says its own end; a deferred hold line with no reservation has no 'still mine' tail");
    }
}
