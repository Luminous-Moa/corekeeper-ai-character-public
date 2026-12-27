// BASEWIDENFIX3 (고침3, 2026-11-20 고침2 재검수): no nobody-picked line in the 3 s turn gap (중 1 — not one a turn), the line's memory in Core
// (said once while the words stay, forgotten by a pick); the host-work rule in Core from values (하5 — the table); a received instruction (받음)
// ends with its member's answer too (하2), the worker on the host's work not started again by Pick ① (하1).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class BaseWidenTests
{
    public static void RunFix3() { Fix3Turns(); Fix3HostTable(); Fix3Asked(); Fix3Wired(); }

    // 중 1: turns one after another — no line in any gap; a real block said once, again only after a pick
    static void Fix3Turns()
    {
        var s = new WidenState(); var d = Job(Rect(11, -1, 20, 1)); var ms = Fix1Members();
        int lines = 0; var said = new List<string>();
        for (int k = 0; k < 4; k++)
        {
            long t = U + k * 100;
            AIBaseWiden.Claim(d, s, "Claude", t); AIBaseWiden.TurnEnd(d, s, "Claude", t + 50);
            for (long g = 1; g < AIBaseWiden.TurnGapSeconds; g++)
            {
                string who = AIBaseWiden.Pick(d, s, ms, 0, t + 50 + g, 11, 0);
                if (who == null) { var l = AIBaseWiden.NoPickSay(d, s, ms, 0, t + 50 + g); if (l != null) { lines++; said.Add(l); } } else s.NoPickForget(d.Id);
            }
            string back = AIBaseWiden.Pick(d, s, ms, 0, t + 50 + AIBaseWiden.TurnGapSeconds, 11, 0);
            if (back != null) s.NoPickForget(d.Id);
            if (back != "Claude") lines += 100;
        }
        Program.Check(lines == 0, $"BASEWIDENFIX3 중 1: four turns one after another — no nobody-picked line in any 3 s gap, ② takes the worker back each time ({lines}: {string.Join(" / ", said)})");

        var s2 = new WidenState(); var d2 = Job(Rect(11, -1, 12, 1)); var busy = new List<WidenMember> { M("Claude", 11, 0, pick: 10) };
        AIBaseWiden.Pick(d2, s2, busy, 30, U, 11, 0);
        string l1 = AIBaseWiden.NoPickSay(d2, s2, busy, 30, U), l2 = AIBaseWiden.NoPickSay(d2, s2, busy, 30, U + 1);
        s2.NoPickForget(d2.Id);
        string l3 = AIBaseWiden.NoPickSay(d2, s2, busy, 30, U + 2);
        s2.Clear();
        string l4 = AIBaseWiden.NoPickSay(d2, s2, busy, 30, U + 3);
        Program.Check(l1 != null && l1.Contains("Claude: pick 10<=30") && l2 == null && l3 != null && l4 != null,
            "BASEWIDENFIX3 the line's memory (Core): said once while the words stay; a pick made (NoPickForget) or the state cleared → said again");
    }

    // 하5: the rule as a table (goal real/source, plan active/source, the orders, now, the answered seq)
    static void Fix3HostTable()
    {
        AIHostOrders O(params HostOrder[] os) { var o = new AIHostOrders(); foreach (var x in os) o.Add(x, null); return o; }
        HostOrder H(int id, string st, string src = null, float at = 100f) => new HostOrder { Id = id, Text = "말 " + id, At = at, State = st, Source = src };
        const string Llm = "llm:Claude#4", Plan = "llm:Claude#5";
        var rows = new (string name, bool want, bool got)[]
        {
            ("host goal", true, AIBaseWiden.HostWorkOf(true, "host", false, null, null, 101f, 0)),
            ("host goal ended (not real)", false, AIBaseWiden.HostWorkOf(false, "host", false, null, O(), 101f, 0)),
            ("llm goal of its own", false, AIBaseWiden.HostWorkOf(true, Llm, false, null, O(), 101f, 0)),
            ("llm goal carrying a followed instruction", true, AIBaseWiden.HostWorkOf(true, Llm, false, null, O(H(1, "따름", Llm)), 101f, 0)),
            ("llm goal, the instruction carried by another source", false, AIBaseWiden.HostWorkOf(true, Llm, false, null, O(H(1, "따름", "llm:Claude#9")), 101f, 0)),
            ("plan carrying a followed instruction (goal between steps)", true, AIBaseWiden.HostWorkOf(false, null, true, Plan, O(H(1, "따름", Plan)), 101f, 0)),
            ("plan stopped, its instruction still marked", false, AIBaseWiden.HostWorkOf(false, null, false, Plan, O(H(1, "따름", Plan)), 101f, 0)),
            ("received 1 s ago", true, AIBaseWiden.HostWorkOf(false, null, false, null, O(H(1, "받음")), 101f, 0)),
            ("received 179 s ago", true, AIBaseWiden.HostWorkOf(false, null, false, null, O(H(1, "받음")), 279f, 0)),
            ("received 180 s ago", false, AIBaseWiden.HostWorkOf(false, null, false, null, O(H(1, "받음")), 280f, 0)),
            ("received 15 min ago, a report on its way", true, AIBaseWiden.HostWorkOf(false, null, false, null, O(H(1, "받음")), 1000f, 0, true)),
            ("received, its answer came, the next report on its way", false, AIBaseWiden.HostWorkOf(false, null, false, null, O(H(1, "받음")), 101f, 1, true)),
            ("received, its answer came (no order)", false, AIBaseWiden.HostWorkOf(false, null, false, null, O(H(1, "받음")), 101f, 1)),
            ("received after the answered report", true, AIBaseWiden.HostWorkOf(false, null, false, null, O(H(2, "받음")), 101f, 1)),
            ("put off (미룸)", false, AIBaseWiden.HostWorkOf(true, Llm, false, null, O(H(1, "미룸", Llm)), 101f, 0)),
            ("stuck (막힘)", false, AIBaseWiden.HostWorkOf(true, Llm, true, Llm, O(H(1, "막힘", Llm)), 101f, 0)),
            ("closed (끝남 / 멈춤 / 답함)", false, AIBaseWiden.HostWorkOf(true, Llm, true, Llm, O(H(1, "끝남", Llm), H(2, "멈춤", Llm), H(3, "답함", Llm)), 101f, 0)),
        };
        var bad = rows.Where(r => r.want != r.got).Select(r => r.name).ToList();
        Program.Check(bad.Count == 0, $"BASEWIDENFIX3 하5 the host-work table ({rows.Length} rows: host goal, an llm goal of its own not, followed instructions on a goal / plan, received in / past 180 s, with a report on its way or answered, put off / stuck / closed not){(bad.Count > 0 ? " — wrong: " + string.Join(", ", bad) : "")}");
    }

    // 하2: 받음 ends with the answer (the planner's AnsweredOrderSeq: the report's _reqOrderSeq, set when any answer is applied)
    static void Fix3Asked()
    {
        var o = new AIHostOrders(); o.Add(new HostOrder { Id = 3, Text = "@모두 안녕", At = 100f, State = "받음" }, null);
        Program.Check(AIBaseWiden.HostAsked(o, 101f, 2) && !AIBaseWiden.HostAsked(o, 101f, 3) && !AIBaseWiden.HostAsked(o, 101f, 7) && AIBaseWiden.HostAsked(o, 101f),
            "BASEWIDENFIX3 하2: a received instruction stops counting once an answer came to a report that carried it (seq ≥ its id), an order in the answer or not; a report sent before it (seq < id) does not end it");
        string pl = NoComments(Src("AIPlanner.cs")), plDel = NoComments(Src("AIPlanner.Delivery.cs")), apply = Body(pl, "private static void Apply(World server, Entity player, float now, PlanReply reply, float secs)");
        string ex = Body(NoComments(Src("AIExpedition.cs")), "public static void UpperAnswered(int reportId)"), run = NoComments(Src("AIBaseWidenRun.cs"));
        Program.Check(apply.IndexOf("AIExpedition.UpperAnswered(_reqReport);", StringComparison.Ordinal) is int ua && ua >= 0 && ua < apply.IndexOf("CheckReason(", StringComparison.Ordinal)
                      && ex.Contains("AIBaseWidenRun.UpperAnswered();") && plDel.Contains("OrderSeq = S.HostOrderSeq,") && plDel.Contains("S._reqOrderSeq = d.OrderSeq;") && !pl.Contains("AnsweredOrderSeq") && !plDel.Contains("AnsweredOrderSeq")
                      && Body(run, "internal static void UpperAnswered()").Contains("if (p != null && p._reqOrderSeq > AnsweredSeq(p)) _answered[Me] = (p, p._reqOrderSeq);")
                      && run.Contains("static int AnsweredSeq(object st) => _answered.TryGetValue(Me, out var v) && ReferenceEquals(v.st, st) ? v.seq : 0;"),
            "BASEWIDENFIX3 하2 wired: every answer applied (set, hold, talk, rejected or stale alike — AIPlanner.Apply's first line, AIExpedition.UpperAnswered) marks the instructions its report carried as answered, kept with that planner state; a failed call does not (180 s then)");
    }

    static void Fix3Wired()
    {
        string run = NoComments(Src("AIBaseWidenRun.cs")), core = NoComments(Src("Core/AIBaseWiden.cs"));
        string pick = Body(core, "public static string Pick(BasePlanDig d, WidenState s, IList<WidenMember> members, int minReduction, long unix, float atX, float atY)");
        Program.Check(pick.Contains("if (wm != null && wm.InWorld && wm.Host) { TurnEnd(d, s, w, unix); return null; }")
                      && pick.IndexOf("wm.Host) { TurnEnd", StringComparison.Ordinal) < pick.IndexOf("(!shortOf || wm.Blocks >= d.SealShort)) return w;", StringComparison.Ordinal)
                      && !run.Contains("_noPick") && run.Contains("string line = AIBaseWiden.NoPickSay(d, ws, members, minRed, unix);")
                      && Body(core, "public static (string key, string line) NoPickWhy(").Contains("if (pv.member != null && unix - pv.unix < TurnGapSeconds) return (null, null);")
                      && NoComments(Src("Core/AIHostOrders.cs")).Contains("public IReadOnlyList<HostOrder> All => _list;"),
            "BASEWIDENFIX3 wired: Pick ① ends the turn of a worker on the host's work (하1); the line's memory in Core, nothing in the gap (중 1); the orders read with no new list (하6)");
    }
}
