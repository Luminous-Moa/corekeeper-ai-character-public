// BASEAREAFLOW 기지설계 ②단계 TPC 1판 R1 (live-2-result-r1.md 결함 후보 1): the hourly cap (8 calls a world runner) is kept, but a test or
// a host's judgement waiting under it is not stuck behind an automatic one that holds the runner's one slot (the farm plan that took the
// last slot of the hour was 'active' and the base_plan test queued behind it, unseen — "판단 중 · 줄 2 · 가는 요청 없음"); how long the cap
// holds is readable (the game says it).
using System;
using System.Collections.Generic;

public static partial class BaseAreaFlowTests
{
    static void HourR1()
    {
        var a = Fake("area_auto", 0, false); var b = Fake("base_plan", 1, false);   // an automatic kind before base_plan in the kinds' order
        var w = new W();
        for (int i = 0; i < 8; i++)
        {
            w.Trigger(b, "base", 0, 0, JudgeWhy.Test, w.Now);
            var d = w.Until(30_000);
            if (d.Act == JudgeAct.Read) { w.F.MapRead(d.Job, M(), w.Now); d = w.Tick(); }
            if (d.Act != JudgeAct.Send) break;
            w.F.Replied(d.Send, Ok(d.Send, "ok"), w.Now); w.Tick();
            w.Now += 1000;
        }
        long capStart = w.Now;
        // an automatic farm plan takes the runner's slot (read, ready, capped), then the host's test of the base plan comes
        var ta = w.Trigger(a, "base", 0, 0, JudgeWhy.First, w.Now);
        var da = w.Until(30_000);
        if (da.Act == JudgeAct.Read) { w.F.MapRead(da.Job, M(), w.Now); w.Tick(); }
        long wait = w.F.HourWaitMs(w.Now);
        var tb = w.Trigger(b, "base", 0, 0, JudgeWhy.Test, w.Now);
        JudgeSend first = null;
        for (int t = 0; t < 7200 && first == null; t++)
        {
            var d = w.Tick();
            if (d.Act == JudgeAct.Read) { w.F.MapRead(d.Job, M(), w.Now); continue; }
            if (d.Act == JudgeAct.Send) { first = d.Send; break; }
            w.Now += 1000;
        }
        Program.Check(ta == JudgeTrig.Queued && tb == JudgeTrig.Queued && wait > 0 && wait <= 60 * 60_000 && first != null && first.Kind == "base_plan" && first.SentAt - capStart < 70 * 60_000,
            $"BASEAREAFLOW R1: under the hourly cap the test (or host) judgement goes before the automatic one holding the slot ({first?.Kind} after {(first == null ? -1 : (first.SentAt - capStart) / 60_000)} min); the cap's wait is readable ({wait / 60_000} min)");
    }
}
