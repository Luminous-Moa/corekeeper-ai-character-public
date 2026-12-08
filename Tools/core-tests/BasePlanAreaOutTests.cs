// BASEPLANAREAOUT: P4 when the base range changes under a design (Core/AIBasePlanFlow.cs BasePlanBrain.Look · AreaWhy) on the
// runner and brain of BASEPLANFLOW (a fake clock, made-up bridge replies). The range losing design zones within 20 min of the
// base's last base_plan start: a redesign on the host gap (60 s), not the auto gap; a placed slot out of the range: P4 only when
// an AI member's (the placed-object ledger); the redesign's read lists that station as a move fact ('기지 범위 밖') to move inside.
using System;
using System.Collections.Generic;
using System.Linq;

public static class BasePlanAreaOutTests
{
    public static void Run() { ZonesOut(); AiStationOut(); }

    // the design accepted on the room's range (llm, Rev 1); t0: its base_plan's start
    static BasePlanFlowTests.W Designed(out BasePlanRecord r, out long t0)
    {
        var w = new BasePlanFlowTests.W("llm");
        t0 = w.Now;
        w.B.Look(null, w.Look, w.Now);
        var d = BasePlanFlowTests.Judge(w, BasePlanFlowTests.Answer());
        r = d.Act == JudgeAct.Accept ? w.B.Done(w.Set, d, w.Look, w.Unix) : null;
        return w;
    }

    static void ZonesOut()
    {
        var w = Designed(out var r, out long t0);
        if (r == null) { Program.Check(false, "BASEPLANAREAOUT harness: the first design was not accepted"); return; }
        // the range loses the north half (y ≥ 2: the craft and store zones) — Look.InRange reads the same set
        foreach (var t in w.In.Range.Where(t => t.y >= 2).ToList()) w.In.Range.Remove(t);
        w.Look.AreaRev = 2;
        long soonAt = w.Now;
        int lines = w.L.Count;
        var soon = w.B.Look(r, w.Look, soonAt);
        int quiet = w.L.Count - lines;
        var later = w.B.Look(r, w.Look, t0 + 8 * 60_000);
        var job = w.F.Jobs.FirstOrDefault(j => j.Kind == AIBasePlanFlow.BasePlan);
        Program.Check(soonAt - t0 < AIBasePlanFlow.HostGapMs && soon == JudgeTrig.Limited && quiet == 0 && later == JudgeTrig.Queued
                      && job != null && job.Why == JudgeWhy.Changed && w.Logged("P4 구역 craft의 100%가 기지 범위 밖") && r.AreaRev == 1,
            $"BASEPLANAREAOUT zones out: the range lost the craft and store zones {(soonAt - t0) / 1000} s after the base_plan start — quiet within the host gap ({soon}, {quiet} line(s)), 8 min after it a redesign ({later}), not the 20 min auto gap; the record keeps its area_rev {r.AreaRev} till the redesign");
        // the stand-in turning llm still waits the auto gap (BASEPLANFLOW Happy): only design tiles out of the range skip it
        var rec = new BasePlanRecord { BaseX = 0, BaseY = 0, AreaRev = 1, AreaSource = "fallback" };
        var look = new BasePlanLook { On = true, AreaOn = true, AreaSource = "llm", AreaRev = 2, InRange = (x, y) => true };
        string fb = AIBasePlanFlow.AreaWhy(rec, look, out bool fbOut);
        Program.Check(fb != null && fb.Contains("fallback") && !fbOut, $"BASEPLANAREAOUT: the stand-in turning llm is a P4 why but not 'outside' ({fb})");
    }

    static void AiStationOut()
    {
        var w = Designed(out var r, out long t0);
        var s = r?.Slots.Find(x => x.Zone == "craft");
        if (s == null) { Program.Check(false, "BASEPLANAREAOUT harness: no craft slot in the first design"); return; }
        // a member placed a furnace in the slot (the ledger says AI); the range then loses that one tile only (the zone under 20 % out)
        s.State = BasePlanSlot.Placed; s.Seen = "Furnace";
        var led = new AIPlacedObjects(); led.Note(s.X, s.Y, "Furnace", "Gemini", AIPlacedObjects.Ai, w.Unix, 0, new[] { (0, 0) });
        w.In.Range.Remove((s.X, s.Y));
        w.Look.AreaRev = 2;
        string person = AIBasePlanFlow.AreaWhy(r, w.Look);   // no ledger, no placed_by: not known as an AI's → nothing
        w.Look.Ledger = led;
        string why = AIBasePlanFlow.AreaWhy(r, w.Look, out bool outside);
        w.Now = t0 + 5 * 60_000;
        var tr = w.B.Look(r, w.Look, w.Now);
        Program.Check(person == null && why == $"자리 {s.Id}에 AI가 놓은 Furnace가 기지 범위 밖" && outside && tr == JudgeTrig.Queued && w.Logged("P4 자리 " + s.Id + "에 AI가 놓은 Furnace"),
            $"BASEPLANAREAOUT AI station out: a placed slot out of the range — a person's (not known) asks nothing ({person ?? "none"}), an AI member's starts P4 5 min after the last start ('{why}', {tr})");
        // the redesign's read: the furnace stands there, the move switch on — its fact line says '기지 범위 밖' and it may be moved
        BasePlanMapTests.Obj(w.In.Area, "Furnace", "station", s.X, s.Y);
        w.In.Move = true; w.In.Ledger = led; w.In.Now = w.Unix; w.In.Previous = r;
        var send = BasePlanFlowTests.ReadSend(w);
        var g = (send?.Map as BasePlanJudgeMap)?.Grid;
        var fur = g == null ? null : AIBasePlanMove.Objects(g).Find(o => o.Obj.id == "Furnace");
        string text = g == null ? "" : AIBasePlanMap.Prompt(g);
        Program.Check(send != null && send.Job.Why == JudgeWhy.Changed && fur != null && fur.Outside && fur.Movable && fur.Owner == BasePlanMove.OwnerAi && text.Contains(AIBasePlanMove.Line(fur)) && AIBasePlanMove.Line(fur).Contains("기지 범위 밖"),
            $"BASEPLANAREAOUT AI station out: the P4 redesign is sent with the furnace as a move fact to bring inside ({(fur == null ? "none" : AIBasePlanMove.Line(fur))})");
    }
}
