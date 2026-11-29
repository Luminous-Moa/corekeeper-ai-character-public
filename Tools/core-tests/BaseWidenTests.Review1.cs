// BASEWIDEN R (review-1 꼭1 · 꼭2, 2026-11-17-기지넓히기 review-1.md): a breach's put-back cut off stays pending in the job (the next
// turn puts it back first, never 'open already'; the host told once), and an S-slot key nobody waits on any more leaves the 60 s count
// (no try after the widening, no false stuck, no P3 every 30 min).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class BaseWidenTests
{
    public static void RunReview1() { Unwaited(); UnwaitedWired(); }   // 꼭1 (the put-back pending) went with the put-back (X6, plan-6 3.13)

    // 꼭1 Core: the pending put-back — out of the tiles to dig, first next turn, told once, kept in the file, the job not ended by it
    static void Unwaited()
    {
        var m = new Dictionary<string, bool> { ["slot:station2x2"] = true, ["slot:chest1x1"] = true, ["slot:station1x1"] = false };
        var out1 = AIBaseWiden.Unwaited(m, k => k == "slot:chest1x1");
        Program.Check(out1.SequenceEqual(new[] { "slot:station2x2" }) && !m.ContainsKey("slot:station2x2") && m["slot:chest1x1"] && m.ContainsKey("slot:station1x1") && AIBaseWiden.Unwaited(null, k => true).Count == 0,
            "BASEWIDEN R 꼭2: a standing S-slot key nobody waits on leaves the count; a waited one stays; one seen gone stays (the count drops it as before)");
        foreach (bool waiting in new[] { false, true })
        {
            const string east = "[{\"for\":\"craft\",\"rects\":[[11,-2,12,2]]}]";
            var w = new BasePlanFlowTests.W("llm"); w.B.SlotP3 = true;
            w.B.Look(null, w.Look, w.Now); w.B.Done(w.Set, BasePlanFlowTests.Judge(w, BasePlanFlowTests.Answer()), w.Look, w.Unix);
            var slotNow = new Dictionary<string, bool> { ["slot:station1x1"] = true };
            List<SignalNow> Count() { AIBaseWiden.Unwaited(slotNow, k => waiting); return slotNow.Select(kv => new SignalNow { Key = kv.Key, Stands = kv.Value, Worker = true }).ToList(); }
            w.Pass(60_000);
            w.B.Signals(w.Rec, w.Look, new[] { SignalNow.Slot("Workbench", 1, 1, true) }, w.Now, w.Unix);   // at once (NoteSlot: the waiter itself)
            var job = w.B.Done(w.Set, BasePlanFlowTests.Judge(w, BasePlanFlowTests.Answer(digs: east)), w.Look, w.Unix)?.Digs.LastOrDefault();
            var ws = new WidenState(); foreach (var t in AIBaseWiden.Tiles(job.Todo).ToList()) AIBaseWiden.Dug(job, ws, t, "Claude", w.Unix + 100);
            AIBaseWiden.Clock(job, ws, w.Unix + 101);
            var calls = new List<string>();
            for (int i = 1; i <= 5; i++) { w.Pass(60_000); calls.AddRange(w.B.Signals(w.Rec, w.Look, Count(), w.Now, w.Unix + 100 + i * 60)); }
            var sig = w.Rec.Signal("slot:station1x1");
            if (!waiting)
                Program.Check(job.State == BasePlanDig.Done && calls.Count == 0 && sig != null && sig.Tries == 0 && !sig.Stuck && !w.B.Notices.Exists(n => n.Key == "slot:station1x1"),
                    "BASEWIDEN R 꼭2: the waiting member went off while the job was dug — after done no try, no P3 again, no stuck notice (the 11-16 scene's false 'stuck')");
            else
                Program.Check(job.State == BasePlanDig.Done && calls.Count >= 1 && sig != null && sig.Tries >= 1,
                    "BASEWIDEN R 꼭2: a member still waits on the key — after done the count goes on as before (a try, P3 again)");
        }
        // no worker for 30 min, nobody waits: no new P3, no new 'I will dig' line
        var x = new BasePlanFlowTests.W("llm"); x.B.SlotP3 = true;
        x.B.Look(null, x.Look, x.Now); x.B.Done(x.Set, BasePlanFlowTests.Judge(x, BasePlanFlowTests.Answer()), x.Look, x.Unix);
        x.Pass(60_000);
        x.B.Signals(x.Rec, x.Look, new[] { SignalNow.Slot("Workbench", 1, 1, true) }, x.Now, x.Unix);
        var j2 = x.B.Done(x.Set, BasePlanFlowTests.Judge(x, BasePlanFlowTests.Answer(digs: "[{\"for\":\"craft\",\"rects\":[[11,-2,12,2]]}]")), x.Look, x.Unix)?.Digs.LastOrDefault();
        AIBaseWiden.Clock(j2, new WidenState(), x.Unix + 1801);
        var sn = new Dictionary<string, bool> { ["slot:station1x1"] = true };
        AIBaseWiden.Unwaited(sn, k => false);
        x.Pass(60_000); var again = x.B.Signals(x.Rec, x.Look, sn.Select(kv => new SignalNow { Key = kv.Key, Stands = kv.Value, Worker = true }).ToList(), x.Now, x.Unix + 1860);
        int digLines = x.B.Notices.Count(n => n.Key.StartsWith("dig:", StringComparison.Ordinal));
        Program.Check(j2 != null && j2.StopWhy == BasePlanDig.NoWorker && again.Count == 0 && digLines == 1,
            "BASEWIDEN R 꼭2: stopped no_worker and nobody waits on the key — no new P3, no new dig line (not every 30 min)");
    }

    static void UnwaitedWired()
    {
        string plan = BasePlanSources.Placement;
        string sl = Body(plan, "static void SignalLook(World server, BasePlanRecord rec, BasePlanLook l, string only)"), sw = Body(plan, "static bool SlotWaitedByHook(string key)");
        int un = sl.IndexOf("if (only == null) foreach (var k in AIBaseWiden.Unwaited(_slotNow, key => SlotWaited(key) || deferKeys.Contains(key)))", StringComparison.Ordinal), build = sl.IndexOf("var now = new List<SignalNow>();", StringComparison.Ordinal);
        Program.Check(un > 0 && build > un && sw.Contains("if (AIPlayerSpikeMod.IsJoined(a) && AIBasePlanPlace.WaitKey(a.Name, judgementOnly: true) == key) return true;")
                      && NoComments(Src("AIBasePlanPlace.cs")).Contains("if (a.Key != \"\") _waitKey[member] = (a.Key, Time.realtimeSinceStartup, ask.Digging);"),
            "BASEWIDEN R 꼭2 wired: the 60 s count requires a member waiting for a new judgment. A member waiting on its existing dig can work it without starting another P3.");
    }
}
