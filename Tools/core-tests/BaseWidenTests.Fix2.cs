// BASEWIDENFIX2 (고침2, 2026-11-20 고침1 검수): the host's stop also drops the member as a job's worker before (중 1: not taken again by ② a
// second later); a member working what the host asked (WidenMember.Host — a /ai goal, or a goal / plan carrying a followed host instruction) is
// no widen candidate (사용자 결정 "호스트가 시킨 일을 하는 도중에는 안 끌어가게 해": Can for dig · seal · door · store, FreeNow, door_wait's
// waitOk, ③'s waiting members), said 'host' in the nobody-picked line; the line's smaller fixes (하1 busy last and folded in the key, 하2 a pick
// clears it, 하4 the first member null, widen seal any case).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class BaseWidenTests
{
    public static void RunFix2() { Fix2Prev(); Fix2Host(); Fix2Line(); Fix2Wired(); Fix2Asked(); Fix2LetGo(); }

    // 중 1: the worker before — Claude's turn ended, ② took it again, the host stops it mid-turn → no ② a second later
    static void Fix2Prev()
    {
        var s = new WidenState(); var d = Job(Rect(11, -1, 12, 1)); var r = new BasePlanRecord(); r.Digs.Add(d);
        AIBaseWiden.TurnEnd(d, s, "Claude", U);
        string again = AIBaseWiden.Pick(d, s, Fix1Members(), 0, U + 3, 11, 0);
        AIBaseWiden.Claim(d, s, "Claude", U + 3);
        var let = AIBaseWiden.MemberStop(s, r, "Claude");
        string p1 = AIBaseWiden.Pick(d, s, Fix1Members(), 0, U + 11, 11, 0), p2 = AIBaseWiden.Pick(d, s, Fix1Members(), 0, U + 60, 11, 0);
        Program.Check(again == "Claude" && let == d && s.Prev(d.Id).member == null && p1 == null && p2 == null && s.Worker(d.Id) == null && d.Open,
            "BASEWIDENFIX2 중 1: the host stops the worker taken again as the worker before — the worker-before record dropped too: not taken again a second (or a minute) later");
        var s2 = new WidenState(); var d2 = Job(Rect(11, -1, 12, 1)); var r2 = new BasePlanRecord(); r2.Digs.Add(d2);
        AIBaseWiden.TurnEnd(d2, s2, "Claude", U);
        var none = AIBaseWiden.MemberStop(s2, r2, "Claude");
        var s3 = new WidenState(); AIBaseWiden.TurnEnd(d2, s3, "Gemini", U); AIBaseWiden.MemberStop(s3, r2, "Claude");
        Program.Check(none == null && s2.Prev(d2.Id).member == null && AIBaseWiden.Pick(d2, s2, Fix1Members(), 0, U + 4, 11, 0) == null
                      && s3.Prev(d2.Id).member == "Gemini" && AIBaseWiden.Pick(d2, s3, Fix1Members(), 0, U + 4, 11, 0) == "Gemini",
            "BASEWIDENFIX2 중 1: a stop between turns (only the worker before) drops that record (no ② after the 3 s gap); another member's worker-before record stays");
    }

    // 사용자 결정: a member on the host's work is no candidate — ② ③ ④, seal, FreeNow; ended → a candidate again; the worker itself kept (①)
    static void Fix2Host()
    {
        var s = new WidenState(); var d = Job(Rect(11, -1, 12, 1));
        var hostW = M("Claude", 11, 0, waiting: true); hostW.Host = true;
        var other = M("Gemini", 30, 0);
        string w3 = AIBaseWiden.Pick(d, s, new List<WidenMember> { hostW, other }, 0, U, 11, 0);
        string w4 = AIBaseWiden.Pick(d, s, new List<WidenMember> { hostW, other }, 0, U + AIBaseWiden.WaiterSeconds, 11, 0);
        var s2 = new WidenState(); var d2 = Job(Rect(11, -1, 12, 1)); AIBaseWiden.TurnEnd(d2, s2, "Claude", U);
        var h2 = M("Claude", 11, 0); h2.Host = true;
        string w2 = AIBaseWiden.Pick(d2, s2, new List<WidenMember> { h2 }, 0, U + 3, 11, 0);
        var lone = M("Claude", 11, 0); lone.Host = true;
        var s5 = new WidenState(); var d5 = Job(Rect(11, -1, 12, 1));
        string only = AIBaseWiden.Pick(d5, s5, new List<WidenMember> { lone }, 0, U + AIBaseWiden.WaiterSeconds, 11, 0);
        string only2 = AIBaseWiden.Pick(d5, s5, new List<WidenMember> { lone }, 0, U + 2 * AIBaseWiden.WaiterSeconds, 11, 0);
        lone.Host = false;
        string back = AIBaseWiden.Pick(d5, s5, new List<WidenMember> { lone }, 0, U + 2 * AIBaseWiden.WaiterSeconds + 1, 11, 0);
        Program.Check(w3 == null && w4 == "Gemini" && w2 == null && only == null && only2 == null && back == "Claude",
            "BASEWIDENFIX2 사용자 결정 (호스트가 시킨 일 도중): not the waiting member ③, not the worker before ②, not the nearest ④ — another member takes it; the host's work ended → a candidate again");
        var se = new WidenState(); var ds = Job(Rect(11, -1, 12, 1)); ds.Phase = AIBaseWiden.PhSeal; ds.SealShort = 2;
        var rich = M("Claude", 11, 0); rich.Blocks = 9; rich.Host = true;
        var dd = Job(Rect(11, -1, 12, 1)); dd.Phase = AIBaseWiden.PhDoor; var sdoor = new WidenState();
        var hd = M("Claude", 11, 0); hd.Host = true;
        var sw = new WidenState(); var dw = Job(Rect(11, -1, 12, 1)); AIBaseWiden.Claim(dw, sw, "Claude", U);
        Program.Check(AIBaseWiden.Pick(ds, se, new List<WidenMember> { rich }, 0, U, 11, 0) == null
                      && AIBaseWiden.Pick(dd, sdoor, new List<WidenMember> { hd }, 0, U, 11, 0) == null && AIBaseWiden.Pick(dd, sdoor, new List<WidenMember> { hd }, 0, U + AIBaseWiden.WaiterSeconds, 11, 0) == null
                      && !AIBaseWiden.FreeNow(hd, null, U) && AIBaseWiden.FreeNow(M("Claude", 11, 0), null, U)
                      && AIBaseWiden.DoorBags(new List<WidenMember> { new WidenMember { Name = "Gemini", InBase = true, Doors = 1, Host = true } }, "Claude", null, U, 0, 0).Count == 0
                      && AIBaseWiden.Pick(dw, sw, new List<WidenMember> { hd }, 0, U + 1, 11, 0) == null && sw.Worker(dw.Id) == null && sw.Prev(dw.Id).member == "Claude" && dw.Open,
            "BASEWIDENFIX2 사용자 결정: the seal (blocks enough), the door step, FreeNow (the door step's member, ③'s bags, door_store's carrier) leave a member on the host's work out; the worker now (①) on the host's work is not started again — its turn ends (the worker before kept; 고침3 하1)");
    }

    // 하1 · 하2 · 하4: the line
    static void Fix2Line()
    {
        var s = new WidenState(); var d = Job(Rect(11, -1, 12, 1));
        var a = M("Claude", 11, 0); var h = M("Gemini", 11, 0); h.Host = true; h.Busy = true;
        AIBaseWiden.Pick(d, s, new List<WidenMember> { a, h }, 0, U, 11, 0);
        var k1 = AIBaseWiden.NoPickWhy(d, s, new List<WidenMember> { a, h }, 0, U + 5);
        a.Busy = true;
        var k2 = AIBaseWiden.NoPickWhy(d, s, new List<WidenMember> { a, h }, 0, U + 6);
        var poor = M("Cody", 11, 0, pick: 20); poor.Busy = true;
        var k3 = AIBaseWiden.NoPickWhy(d, s, new List<WidenMember> { poor }, 30, U + 7);
        poor.Busy = false;
        var k4 = AIBaseWiden.NoPickWhy(d, s, new List<WidenMember> { poor }, 30, U + 8);
        var nul = AIBaseWiden.NoPickWhy(d, s, new List<WidenMember> { null, M("Claude", 11, 0) }, 0, U + 9);
        Program.Check(k1.key == k2.key && k1.line.Contains("Claude: ok") && k2.line.Contains("Claude: busy") && k1.line.Contains("Gemini: host") && k1.key.Contains("Gemini:host")
                      && k3.key == k4.key && k3.line.Contains("Cody: pick 20<=30") && nul.line.Contains("— Claude: ok") && !nul.line.Contains("— ·"),
            $"BASEWIDENFIX2 the line: 'host' told; busy last and busy · ok one code in the key (a skill's boundaries never say it again; the pickaxe stays the why); the first member null: no stray separator — '{k1.line}'");
    }

    static void Fix2Wired()
    {
        string run = NoComments(Src("AIBaseWidenRun.cs")), plan = BasePlanSources.Commands, core = NoComments(Src("Core/AIBaseWiden.cs"));
        string owns = Body(run, "public static bool Owns(World server, Entity player, float now)"), hw = Body(run, "internal static bool HostWork()");
        Program.Check(owns.Contains("bool host = HostWork();") && owns.Contains("Busy = running || moving, Host = host,") && owns.Contains("bool waitOk = !ws.Resting(Me, unix) && !host &&")
                      && hw.Contains("if (real && GoalSource.IsHost(g.source)) return true;") && hw.Contains("return AIBaseWiden.HostWorkOf(real, g?.source, p.Plan.Active, p.Plan.Source, p.Orders, Time.realtimeSinceStartup, AnsweredSeq(p), p.Delivery != null);")
                      && core.Contains("!m.Busy && !m.Host && !m.Limit && m.Pick > minReduction") && NoComments(Src("Core/AIBaseWidenDoor.cs")).Contains("!m.Busy && !m.Host && !m.Limit && (s == null"),
            "BASEWIDENFIX2 wired: each member's own look reads the host's work (its /ai goal, or a goal / plan carrying a followed host instruction) into the pick and the door_wait gate");
        Program.Check(Regex.Matches(run, @"if \(who == null\) NoPick\([^;]*\); else (ws|AIBasePlan\.Widen)\.NoPickForget\(d\.Id\);").Count == 2 && core.Contains("s.DropPrev(member);")
                      && plan.Contains("parts[3].ToLowerInvariant() != \"seal\")"),
            "BASEWIDENFIX2 wired: a pick made clears the nobody-picked memory (하2); the stop drops the worker before (중 1); widen seal in any case (하4)");
    }

    // 보강 1 (HEAD): an instruction received (받음, its answer not in yet) is the host's work — while a report of the member is on its way, else for 180 s
    static void Fix2Asked()
    {
        var o = new AIHostOrders();
        bool empty = AIBaseWiden.HostAsked(o, 100f) || AIBaseWiden.HostAsked(null, 100f);
        var got = new HostOrder { Id = 1, Text = "구리 10개 캐 줘", At = 100f, State = "받음" };
        o.Add(got, null);
        bool now = AIBaseWiden.HostAsked(o, 101f), late = AIBaseWiden.HostAsked(o, 100f + AIPlanRules.PauseMaxSeconds - 1f), over = AIBaseWiden.HostAsked(o, 100f + AIPlanRules.PauseMaxSeconds), waits = AIBaseWiden.HostAsked(o, 1000f, 0, true);
        AIHostOrders.Change(got, "따름", "", "followed", null);
        bool followed = AIBaseWiden.HostAsked(o, 101f, 0, true);   // carried by a goal / plan from here on (Carried — HostWork's other lines)
        var o2 = new AIHostOrders(); var a2 = new HostOrder { Id = 2, Text = "기다려", At = 100f, State = "받음" }; o2.Add(a2, null); AIHostOrders.Change(a2, "답함", "", "talk", null);
        var o3 = new AIHostOrders(); var a3 = new HostOrder { Id = 3, Text = "나중에 문 만들어", At = 100f, State = "받음" }; o3.Add(a3, null); AIHostOrders.Change(a3, "미룸", "", "later", null);
        Program.Check(!empty && now && late && !over && waits && !followed && !AIBaseWiden.HostAsked(o2, 101f) && !AIBaseWiden.HostAsked(o3, 101f) && AIPlanRules.PauseMaxSeconds == 180f,
            "BASEWIDENFIX2 보강 1: an instruction received and not answered (받음) is the host's work while a report of the member is on its way, with none for 180 s, then never again; answered (답함), put off (미룸) or followed (then its goal / plan carries it) — not this check");
        string hw = Body(NoComments(Src("AIBaseWidenRun.cs")), "internal static bool HostWork()");
        Program.Check(hw.Contains("p.Orders, Time.realtimeSinceStartup, AnsweredSeq(p), p.Delivery != null)") && NoComments(Src("AIPlanner.cs")).Contains("At = now, State = \"받음\"") && NoComments(Src("AIPlanner.cs")).Contains("float now = Time.realtimeSinceStartup;"),
            "BASEWIDENFIX2 보강 1 wired: HostWork counts a received instruction on the realtime clock its At was taken on");
    }

    // 보강 2 (HEAD): the worker's turn let go at once when the host's work comes — the same way a fight lets it go (dig: released; after the
    // dig: the worker before), one line said
    static void Fix2LetGo()
    {
        string owns = Body(NoComments(Src("AIBaseWidenRun.cs")), "public static bool Owns(World server, Entity player, float now)");
        int host = owns.IndexOf("bool host = HostWork();", StringComparison.Ordinal), mine = owns.IndexOf("if (mine)", StringComparison.Ordinal);
        int hold = owns.IndexOf("if (!down && !combat && !danger && !host) return true;", StringComparison.Ordinal);
        int turn = owns.IndexOf("if (myJob) AIBaseWiden.TurnEnd(d, ws, Me, AIBasePlan.Unix);", StringComparison.Ordinal);
        int said = owns.IndexOf("if (_hostLetGo.Add(Me)) Log($\"skill let go (host work) {Me}", StringComparison.Ordinal), stop = owns.IndexOf("AIBody.Stop(server, player, now, \"기지 넓히기 놓음(호스트가 시킨 일 먼저)\");", StringComparison.Ordinal);
        int fight = owns.IndexOf("if (myJob) AIBaseWiden.TurnEnd(d, ws, Me, AIBasePlan.Unix);", stop, StringComparison.Ordinal), rel = owns.IndexOf("Log($\"skill let go ({(down", StringComparison.Ordinal);   // 고침4: the fight branch a turn's end in every phase too
        Program.Check(host > 0 && host < mine && mine < hold && hold < turn && turn < said && said < stop && stop < fight && fight < rel && Regex.Matches(owns, @"bool host = HostWork\(\);").Count == 1
                      && owns.Contains("Busy = running || moving, Host = host,") && owns.Contains("bool waitOk = !ws.Resting(Me, unix) && !host &&")
                      && owns.IndexOf("if (!mine) _hostLetGo.Remove(Me);", StringComparison.Ordinal) is int fo && fo > 0 && fo < host && owns.Contains("Log($\"skill let go ({(down ? \"down\" : combat ? \"combat\" : \"danger\")}) {Me} — taken up again after\");"),
            "BASEWIDENFIX2 보강 2 · 고침3 (하2 · 하3): a widen skill running when the host's work comes lets go now — every phase as a turn's end (the worker before kept), one 'let go (host work)' line a let go (said again only after the skill is gone), the skill stopped; the fight's branch after it (고침4: a turn's end in the dig too)");
        // the Core side of that let go (고침3 하2: a turn's end in every phase): the job open, the member the worker before
        var s = new WidenState(); var d = Job(Rect(11, -1, 12, 1)); AIBaseWiden.Claim(d, s, "Claude", U);
        AIBaseWiden.TurnEnd(d, s, "Claude", U);
        var me = M("Claude", 11, 0); me.Host = true; var other = M("Gemini", 30, 0);
        string p0 = AIBaseWiden.Pick(d, s, new List<WidenMember> { me, other }, 0, U + 5, 11, 0), p1 = AIBaseWiden.Pick(d, s, new List<WidenMember> { me, other }, 0, U + 5 + AIBaseWiden.WaiterSeconds, 11, 0);
        var s2 = new WidenState(); var d2 = Job(Rect(11, -1, 12, 1)); AIBaseWiden.Claim(d2, s2, "Claude", U); AIBaseWiden.TurnEnd(d2, s2, "Claude", U);
        var asked = M("Claude", 11, 0); asked.Host = true;
        string a0 = AIBaseWiden.Pick(d2, s2, new List<WidenMember> { asked, other }, 0, U + 4, 11, 0);
        asked.Host = false;   // the answer came with no order: no longer the host's work
        string a1 = AIBaseWiden.Pick(d2, s2, new List<WidenMember> { asked, other }, 0, U + 9, 11, 0);
        Program.Check(s.Worker(d.Id) == null && d.Open && s.Prev(d.Id).member == "Claude" && p0 == null && p1 == "Gemini" && a0 == null && a1 == "Claude",
            "BASEWIDENFIX2 보강 2 · 고침3 하2: after the let go the job stays open with the member as the worker before — while on the host's work another member takes it after the 2 min wait; the host's work gone (an answer with no order) → ② takes the member back at once, no 2 min wait");
    }
}
