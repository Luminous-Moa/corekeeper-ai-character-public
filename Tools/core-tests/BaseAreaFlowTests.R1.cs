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
        for (int i = 0; i < JudgeFlow.HourCalls; i++)
        {
            w.Trigger(b, "base", 0, 0, JudgeWhy.Test, w.Now);
            var d = w.Until(30_000);
            if (d.Act == JudgeAct.Read) { w.F.MapRead(d.Job, M(), w.Now); d = w.Tick(); }
            if (d.Act != JudgeAct.Send) break;
            w.F.Replied(d.Send, Ok(d.Send, "ok"), w.Now); w.Tick();
            w.Now += 1000;
        }
        long capStart = w.Now;
        // an automatic job takes the runner's slot (read, ready, capped), then the host's test of base_plan comes and bypasses the cap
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
        Program.Check(ta == JudgeTrig.Queued && tb == JudgeTrig.Queued && wait > 0 && wait <= 60 * 60_000 && first != null && first.Kind == "base_plan" && first.SentAt - capStart < 60_000,
            $"BASEAREAFLOW R1: under the hourly cap ({JudgeFlow.HourCalls}) the test judgement preempts the automatic one and sends immediately ({first?.Kind} after {(first == null ? -1 : first.SentAt - capStart)} ms); the cap wait is readable ({wait / 60_000} min)");
        CapPriorityAndMerge();
    }

    static void CapPriorityAndMerge()
    {
        // 1. 3-tier priority (BypassCap/Test = 2 > Asked = 1 > Auto = 0) yield & preemption under cap 50
        var autoK = Fake("k_auto", 0, false); var askedK = Fake("k_asked", 1, false); var hostK = Fake("k_host", 2, false);
        var w = new W();
        var sentTimes = new List<long>();
        for (int i = 0; i < JudgeFlow.HourCalls; i++)
        {
            w.Trigger(hostK, "fill", 0, 0, JudgeWhy.Test, w.Now);
            var s = Send(w);
            sentTimes.Add(s.SentAt);
            w.F.Replied(s, Ok(s, "ok"), w.Now); w.Tick();
            w.Now += 1000;
        }
        long capStart = w.Now;
        w.Trigger(autoK, "base", 0, 0, JudgeWhy.First, w.Now);
        var da = w.Until(30_000);
        if (da.Act == JudgeAct.Read) { w.F.MapRead(da.Job, M(), w.Now); w.Tick(); }   // autoK Ready, capped
        w.Trigger(askedK, "base", 0, 0, JudgeWhy.HostAgain, w.Now);                   // Priority 1 (non-bypass)
        var dq = w.Until(30_000);                                                     // autoK yields, askedK reads
        bool autoYielded = da.Job.State == JudgeState.Resting && dq.Act == JudgeAct.Read && dq.Job.Kind == askedK;
        if (dq.Act == JudgeAct.Read) { w.F.MapRead(dq.Job, M(), w.Now); w.Tick(); }   // askedK Ready, capped
        w.Trigger(hostK, "base", 0, 0, JudgeWhy.HostAgain, w.Now, bypassCap: true);   // Priority 2 (host bypass)
        var dh = w.Until(30_000);                                                     // askedK yields, hostK reads
        bool askedYielded = dq.Job.State == JudgeState.Resting && dh.Act == JudgeAct.Read && dh.Job.Kind == hostK;
        JudgeSend hostSend = null;
        if (dh.Act == JudgeAct.Read) { w.F.MapRead(dh.Job, M(), w.Now); var hs = w.Tick(); hostSend = hs.Act == JudgeAct.Send ? hs.Send : null; }
        if (hostSend != null) { sentTimes.Add(hostSend.SentAt); w.F.Replied(hostSend, Ok(hostSend, "ok"), w.Now); w.Tick(); }
        // Another bypass send so _calls.Count == HourCalls + 2 (52) — verify HourWaitMs uses _calls[_calls.Count - HourCalls] (sentTimes[2])
        w.Now += 61_000;
        w.Trigger(hostK, "base", 0, 0, JudgeWhy.HostAgain, w.Now, bypassCap: true);
        var hostSend2 = Send(w);
        if (hostSend2 != null) { sentTimes.Add(hostSend2.SentAt); w.F.Replied(hostSend2, Ok(hostSend2, "ok"), w.Now); w.Tick(); }
        long expectWait = sentTimes[2] + JudgeFlow.HourMs - w.Now;
        long gotWait = w.F.HourWaitMs(w.Now);
        w.Now = sentTimes[0] + JudgeFlow.HourMs + 500;   // oldest pruned (51 left) — still capped until sentTimes[2] + HourMs
        long waitAt51 = w.F.HourWaitMs(w.Now);
        long expectAt51 = sentTimes[2] + JudgeFlow.HourMs - w.Now;
        // Advance until next send: askedK (Priority 1) must go before autoK (Priority 0)
        JudgeSend afterCap = null;
        for (int t = 0; t < 120 && afterCap == null; t++)
        {
            var d = w.Tick();
            if (d.Act == JudgeAct.Read) { w.F.MapRead(d.Job, M(), w.Now); continue; }
            if (d.Act == JudgeAct.Send) { afterCap = d.Send; break; }
            w.Now += 1000;
        }
        Program.Check(autoYielded && askedYielded && hostSend != null && hostSend.SentAt - capStart < 60_000
                      && gotWait == expectWait && waitAt51 == expectAt51 && waitAt51 > 0
                      && afterCap != null && afterCap.Kind == "k_asked",
            $"BASEAREAFLOW cap priority & wait: autoYielded={autoYielded} askedYielded={askedYielded} hostImmediate={hostSend != null} wait52={gotWait}/{expectWait} wait51={waitAt51}/{expectAt51} afterCap={afterCap?.Kind}");

        // 2. BypassCap propagation & NotBefore shortening on Queued, Resting, and Sent merges
        var k = Fake("k_merge", 0, false);
        var m = new W();
        // Complete one First job to set the 30-min auto gap, then queue another First (Later)
        m.Trigger(k, "base", 0, 0, JudgeWhy.First, m.Now);
        var s0 = Send(m); m.F.Replied(s0, Ok(s0, "ok"), m.Now); m.Tick();
        m.Now += 61_000;
        var qTr = m.Trigger(k, "base", 0, 0, JudgeWhy.First, m.Now);   // Later, NotBefore = t0 + 30 min
        // Fill remaining calls to HourCalls with Test on another base
        for (int i = 1; i < JudgeFlow.HourCalls; i++)
        {
            m.Trigger(k, "other", 0, 0, JudgeWhy.Test, m.Now);
            var fs = Send(m); m.F.Replied(fs, Ok(fs, "ok"), m.Now); m.Tick();
        }
        long beforeMerge = m.Now;
        var qMerge = m.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, m.Now, bypassCap: true);
        var qSend = Send(m);
        bool queuedOk = qTr == JudgeTrig.Later && qMerge == JudgeTrig.Merged && qSend != null && qSend.Job.BypassCap && qSend.SentAt - beforeMerge < 30_000;
        // Now qSend is Sent — merge another bypassCap host command to test Sent -> MoreBypassCap -> follow-up bypasses cap
        var sMerge = m.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, m.Now, bypassCap: true);
        bool moreFlag = qSend != null && qSend.Job.More && qSend.Job.MoreBypassCap;
        if (qSend != null) { m.F.Replied(qSend, Ok(qSend, "ok"), m.Now); m.Tick(); }
        m.Now += 61_000;
        var followSend = Send(m);
        bool sentOk = sMerge == JudgeTrig.Merged && moreFlag && followSend != null && followSend.Job.BypassCap;
        if (followSend != null) { m.F.Replied(followSend, Ok(followSend, "ok"), m.Now); m.Tick(); }
        // Resting merge: fill to HourCalls - 1, fail a non-bypass job (hitting HourCalls) so it rests 60 s, then wake immediately with bypassCap: true
        var r = new W();
        var rk = Fake("k_rest", 0, false);
        for (int i = 0; i < JudgeFlow.HourCalls - 1; i++)
        {
            r.Trigger(rk, "other", 0, 0, JudgeWhy.Test, r.Now);
            var fs = Send(r); r.F.Replied(fs, Ok(fs, "ok"), r.Now); r.Tick();
        }
        r.Trigger(rk, "base", 0, 0, JudgeWhy.First, r.Now);
        var rs = Send(r); r.F.Replied(rs, Err(409, "busy"), r.Now); r.Tick();   // Resting for 1 min, CallsInHour == HourCalls
        long restStart = r.Now;
        var rMerge = r.Trigger(rk, "base", 0, 0, JudgeWhy.HostAgain, r.Now, bypassCap: true);
        var rSend = Send(r);
        bool restingOk = rMerge == JudgeTrig.Merged && rSend != null && rSend.Job.BypassCap && rSend.SentAt - restStart < 30_000;
        Program.Check(queuedOk && sentOk && restingOk,
            $"BASEAREAFLOW bypass merge: queued={queuedOk} sent={sentOk} resting={restingOk}");
    }
}
