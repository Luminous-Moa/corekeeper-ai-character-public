// BASEWIDENFIX1 (고침1, 2026-11-20 넓히기-맡지않음-조사): the host's '/ai <멤버> stop' rests nobody from widening (사용자 결정: "기다려중인 멤버를
// 만들지 마") — a member with no job is untouched, a worker lets its job go (open, picked again); Pick naming nobody says each member's why
// once (NoPickWhy, the pick itself unchanged); the test command 'widen' reached; the start notice's added words before the stop command.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class BaseWidenTests
{
    public static void RunFix1() { Fix1Stop(); Fix1NoPick(); Fix1Words(); Fix1Wired(); }

    static List<WidenMember> Fix1Members() => new List<WidenMember> { M("Claude", 11, 0), M("Gemini", 30, 0) };

    // 1: '/ai X stop' — no rest; a worker's job let go and open, the next pick takes a worker again (this member too)
    static void Fix1Stop()
    {
        var s = new WidenState(); var d = Job(Rect(11, -1, 12, 1)); var r = new BasePlanRecord(); r.Digs.Add(d);
        var none = AIBaseWiden.MemberStop(s, r, "Claude");
        string p0 = AIBaseWiden.Pick(d, s, Fix1Members(), 0, U, 11, 0), p1 = AIBaseWiden.Pick(d, s, Fix1Members(), 0, U + AIBaseWiden.WaiterSeconds, 11, 0);
        Program.Check(none == null && !s.Resting("Claude", U) && !s.Resting("Claude", U + 1) && p0 == null && p1 == "Claude" && s.Worker(d.Id) == null,
            "BASEWIDENFIX1 '/ai X stop' to a member with no job (사용자 결정 2026-11-20): nothing let go, no rest — after the 2 min wait it is the nearest and picked");

        var s2 = new WidenState(); var d2 = Job(Rect(11, -1, 12, 1)); var r2 = new BasePlanRecord(); r2.Digs.Add(d2);
        AIBaseWiden.Claim(d2, s2, "Claude", U);
        var let = AIBaseWiden.MemberStop(s2, r2, "Claude");
        bool open = let == d2 && d2.Open && s2.Worker(d2.Id) == null && s2.JobOf("Claude") == null && !s2.Resting("Claude", U + 1);
        string q0 = AIBaseWiden.Pick(d2, s2, Fix1Members(), 0, U + 1, 11, 0), q1 = AIBaseWiden.Pick(d2, s2, Fix1Members(), 0, U + 1 + AIBaseWiden.WaiterSeconds, 11, 0);
        var waiting = Fix1Members(); waiting[1].Waiting = true;
        var s3 = new WidenState(); var d3 = Job(Rect(11, -1, 12, 1)); var r3 = new BasePlanRecord(); r3.Digs.Add(d3); AIBaseWiden.Claim(d3, s3, "Gemini", U);
        AIBaseWiden.MemberStop(s3, r3, "Gemini");
        Program.Check(open && q0 == null && q1 == "Claude" && AIBaseWiden.Pick(d3, s3, waiting, 0, U + 1, 11, 0) == "Gemini",
            "BASEWIDENFIX1 '/ai X stop' to the worker: its job let go and open (no rest) — not taken again at once; the next pick takes a worker after the 2 min wait as for any member (a waiting one at once; 고침2: no worker-before turn for it)");
        var s4 = new WidenState(); AIBaseWiden.Claim(d, s4, "Claude", U);
        Program.Check(AIBaseWiden.MemberStop(s4, null, "Claude") == null && AIBaseWiden.MemberStop(s4, r, "") == null && AIBaseWiden.MemberStop(null, r, "Claude") == null && s4.Worker(d.Id) == "Claude",
            "BASEWIDENFIX1 MemberStop with no record, no member or no state: nothing done");
    }

    // 2: the nobody-picked line — the members' whys (the first failing check each), the waits, a key without clocks; the pick unchanged
    static void Fix1NoPick()
    {
        var s = new WidenState(); var d = Job(Rect(11, -1, 12, 1));
        AIBaseWiden.Rest(s, "Grok", U);
        var busy = M("Claude", 11, 0, pick: 40); busy.Busy = true;
        var far = M("Gemini", 11, 0); far.InBase = false;
        var stale = new WidenMember { Name = "ChatGPT", Busy = true, Stale = true };
        var poor = M("Cody", 11, 0, pick: 20);
        var ms = new List<WidenMember> { M("Grok", 11, 0, pick: 40), busy, far, stale, poor };
        string w0 = AIBaseWiden.Pick(d, s, ms, 30, U, 11, 0);
        var a = AIBaseWiden.NoPickWhy(d, s, ms, 30, U);
        long since = s.NoWaiterAt(d.Id);
        var b = AIBaseWiden.NoPickWhy(d, s, ms, 30, U + 130);
        string w1 = AIBaseWiden.Pick(d, s, ms, 30, U + 130, 11, 0);
        var c = AIBaseWiden.NoPickWhy(d, s, ms, 30, U + 200);
        Program.Check(w0 == null && w1 == null && since == U && s.NoWaiterAt(d.Id) == U
                      && a.key.Contains("|wait|") && a.line.Contains("wait 2min for a waiting member: 120s left") && a.line.Contains("minRed 30")
                      && b.key.Contains("|none|") && c.key == b.key && c.line != b.line
                      && b.line.StartsWith("dig d1: nobody picked (minRed 30) — Grok: rest 28m · Claude: busy · Gemini: out of base · ChatGPT: stale(no look 3s) · Cody: pick 20<=30", StringComparison.Ordinal)
                      && b.key.Contains("Grok:rest") && b.key.Contains("Cody:pick") && !b.key.Contains("28"),
            $"BASEWIDENFIX1 nobody picked (조사 4절 줄 A): the 2 min wait with its seconds left, then each member's why (rest with its minutes, busy, out of base, a stale look, the pickaxe) — the key without clocks (said again only when it changes), Pick itself unchanged — '{b.line}'");

        var g = new WidenState(); var dg = Job(Rect(11, -1, 12, 1)); AIBaseWiden.TurnEnd(dg, g, "Claude", U);
        var gap = AIBaseWiden.NoPickWhy(dg, g, Fix1Members(), 0, U + 1);
        Program.Check(AIBaseWiden.Pick(dg, g, Fix1Members(), 0, U + 1, 11, 0) == null && gap.key == null && gap.line == null,
            "BASEWIDENFIX1 nobody picked in the 3 s after a turn: no line (고침3, HEAD: a planned wait, not a why)");

        var se = new WidenState(); var ds = Job(Rect(11, -1, 12, 1)); ds.Phase = AIBaseWiden.PhSeal; ds.SealShort = 6;
        var lo = M("Claude", 11, 0); lo.Blocks = 2;
        var sl = AIBaseWiden.NoPickWhy(ds, se, new List<WidenMember> { lo }, 0, U);
        Program.Check(AIBaseWiden.Pick(ds, se, new List<WidenMember> { lo }, 0, U, 11, 0) == null && sl.line.Contains("seal d1: nobody picked (seal short 6) — Claude: blocks 2<6") && !sl.line.Contains("minRed"),
            "BASEWIDENFIX1 nobody picked in seal short of blocks: each member's blocks against the short");

        var ok = new WidenState(); var dn = Job(Rect(11, -1, 12, 1)); dn.State = BasePlanDig.Done;
        var fails = new WidenState(); AIBaseWiden.WorkerFailed(fails, "Claude", "no stand", U);
        var rt = AIBaseWiden.NoPickWhy(Job(Rect(11, -1, 12, 1)), fails, new List<WidenMember> { M("Claude", 11, 0) }, 0, U + 1);
        Program.Check(AIBaseWiden.NoPickWhy(dn, ok, Fix1Members(), 0, U).key == null && AIBaseWiden.NoPickWhy(null, ok, Fix1Members(), 0, U).key == null
                      && rt.line.Contains("Claude: retry 59s (no stand)") && AIBaseWiden.NoPickWhy(Job(Rect(11, -1, 12, 1)), ok, new List<WidenMember>(), 0, U).line.Contains("no member"),
            "BASEWIDENFIX1 nobody picked: a failed start's retry wait told with its why; no open job → nothing said; no member → said");
    }

    // 4: the start notice — the added words before the stop command (not run on after '…캐기 멈춤')
    static void Fix1Words()
    {
        var input = DoorScene();
        var todo = Rect(5, 1, 5, 2).Concat(Rect(11, -1, 12, 1)).ToList();
        var d = Job(todo); AIBaseWiden.Snapshot(d, input.Area, AIBaseDigRules.Context(input, null).Base);
        string more = AIBaseWiden.StartMore(d), t = AIBaseWiden.StartText("", "서", 4, more);
        Program.Check(more != "" && t == "[기지 설계] 기지를 넓히려고 서쪽 벽 4칸을 캐낼게." + more + " 멈추려면 /ai base 캐기 멈춤" && t.Contains("캐낼게. 다 캔 뒤 넓힌 곳 둘레를 막을게.") && !t.Contains("멈춤 다 캔")
                      && AIBaseWiden.StartText("", "서", 4) == AIBaseWiden.StartText("", "서", 4, "") && AIBaseWiden.StartText("", "서", 4, null) == "[기지 설계] 기지를 넓히려고 서쪽 벽 4칸을 캐낼게. 멈추려면 /ai base 캐기 멈춤",
            $"BASEWIDENFIX1 the start notice: StartMore's words after '…캐낼게.' and the stop command last — '{t}'");
    }

    static void Fix1Wired()
    {
        string run = NoComments(Src("AIBaseWidenRun.cs")), plan = BasePlanSources.Commands, flow = NoComments(Src("Core/AIBasePlanFlow.cs"));
        string hs = Body(run, "public static void HostStop()");
        Program.Check(hs.Contains("var d = AIBaseWiden.MemberStop(AIBasePlan.Widen, AIBasePlan.WidenRecord(), me);") && !hs.Contains("Rest(") && !Regex.IsMatch(run, @"AIBaseWiden\.Rest\(")
                      && hs.Contains("let go by the host (/ai stop) — the job stays open for another member"),
            "BASEWIDENFIX1 wired: '/ai X stop' lets the job go through Core MemberStop (its line kept), no rest anywhere in the run");
        Program.Check(Regex.Matches(run, @"if \(who == null\) NoPick\(").Count == 2 && run.Contains("string line = AIBaseWiden.NoPickSay(d, ws, members, minRed, unix);")
                      && run.Contains("if (line != null) Log(line);") && run.Contains("Busy = true, Stale = true"),
            "BASEWIDENFIX1 wired: a null pick (the dig's and the steps' after) says its why, once while the words stay the same; a stale look marked");
        Program.Check(plan.Contains("\"move\", \"dig\", \"widen\", \"groundpit\" }, sub)") && plan.Contains("| widen seal <일감 id> | groundpit <x> <y> <바닥>\";") && plan.Contains("case \"widen\":")
                      && plan.Contains("pg.all, AIBaseWiden.StartMore(dj)) });") && flow.Contains("AIBaseWiden.Progress(made).all, AIBaseWiden.StartMore(made)));")
                      && !BasePlanSources.AllCode.Contains(") + AIBaseWiden.StartMore(") && !flow.Contains(") + AIBaseWiden.StartMore("),
            "BASEWIDENFIX1 wired: '/ai baseplan widen seal' reached (the allow list and the usage); both start notices put StartMore before the stop command");
    }
}
