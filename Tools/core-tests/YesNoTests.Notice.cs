// YN: when the yes/no path's call trouble is told in chat (Core/AIYesNoNotice.cs), through the engine with the fake transport.
using System.Collections.Generic;
using System.Linq;

public static partial class YesNoTests
{
    // a rig whose engine's decisions go to a notice; Lines: what would be said in chat
    sealed class NoticeRig
    {
        public Rig R; public AIYesNoNotice N = new AIYesNoNotice { KeyVariable = () => "CELERIS_API_KEY", CapUsd = () => 20 };
        public List<string> Lines = new List<string>();
        public NoticeRig(System.Func<int, bool, Plan> reply)
        {
            R = new Rig { Reply = reply };
            R.E.Decided = res => { var l = N.Observe(res, R.T); if (l != null) Lines.Add(l); };
        }
        public AIYesNoResult Ask(string key, string who = "m1") => R.Wait(R.Ask(key, false, null, who), 2);
        // a group of items asked at once, read every 0.05s until all are decided
        public AIYesNoResult[] Group(string key, params string[] items)
        {
            var g = R.E.AskGroup("m1", key, items, items.Select(_ => Text()).ToArray(), false, null, R.T);
            AIYesNoResult[] res;
            for (double end = R.T + 3; !R.E.TryGetGroup(g, R.T, out res) && R.T < end; R.T = System.Math.Round(R.T + 0.05, 6)) { }
            return res;
        }
        // several members ask at the same moment, then everything is read every 0.05s until all are decided
        public AIYesNoResult[] Together(string key, params string[] members)
        {
            var hs = members.Select(m => R.Ask(key, false, null, m)).ToArray();
            for (double end = R.T + 3; hs.Any(h => !h.Done) && R.T < end; R.T = System.Math.Round(R.T + 0.05, 6)) R.E.Pump(R.T);
            return hs.Select(h => h.Result).ToArray();
        }
    }

    static void NoticeOverlap()
    {
        // (A) one group of three items, the server gives nothing back: one slow moment, not three timeouts in a row
        var a = new NoticeRig((i, yf) => new Plan { Never = true });
        var ga = a.Group("g1", "x", "y", "z");
        Program.Check(ga != null && ga.All(r => r.Source == AIYesNoSource.Timeout) && a.Lines.Count == 0, "notice: one group of three items with nothing back → no line (the items were out at the same moment: one timeout)");
        a.Group("g2", "x", "y", "z"); a.Group("g3", "x", "y", "z");
        Program.Check(a.Lines.Count == 1 && a.Lines[0].Contains("(응답 없음)"), "notice: … three such groups one after another → the 'no answer' line");

        // (B) three members ask at the same moment and the server is late once (1.0s, the limit 0.8s)
        int n = 0;
        var b = new NoticeRig((i, yf) => new Plan { Delay = n == 0 ? 1.0 : 0.2, P = 0.9 });
        var rb = b.Together("k", "m1", "m2", "m3");
        Program.Check(rb.All(r => r.Source == AIYesNoSource.Timeout) && b.Lines.Count == 0, "notice: three members at the same moment, the server late once → no line (one slow moment)");
        n = 1; b.Ask("k2");
        Program.Check(b.Lines.Count == 0, "notice: … and the next call that works says nothing (nothing was told)");

        // (C) the server answers in 0.5s, but the calls-in-flight cap holds questions back past their limit: the engine's guard
        var c = new NoticeRig((i, yf) => new Plan { Delay = 0.5, P = 0.9 });
        c.R.E.Config.MaxConcurrentCalls = 2;
        var rc = c.Together("k", "m1", "m2", "m3", "m4");
        Program.Check(rc.Count(r => r.Source == AIYesNoSource.Timeout) >= 3 && c.Lines.Count == 0, $"notice: questions held back by the calls-in-flight cap past their limit (server fine) → no line ({rc.Count(r => r.Source == AIYesNoSource.Timeout)} timeouts)");
        c.Together("k2", "m1", "m2", "m3", "m4"); c.Together("k3", "m1", "m2", "m3", "m4");
        Program.Check(c.Lines.Count == 0, "notice: … not even when it happens three times one after another");

        // the four the first checks did not cover
        var g = new NoticeRig((i, yf) => new Plan { Http = "HTTP 503 upstream down" });
        g.Group("g", "x", "y", "z");
        Program.Check(g.Lines.Count == 1 && g.Lines[0].Contains("(HTTP 503 upstream down)"), "notice: a group whose items all fail → one line");
        var s = new NoticeRig((i, yf) => new Plan()); s.R.ThrowOnSend = true;
        var hs = s.R.Ask("k");
        Program.Check(hs.Done && hs.Result.Stop == AIYesNoStop.Failed && s.Lines.Count == 1 && s.Lines[0] == "AI: Celeris 예/아니오 판단 호출이 실패해(send InvalidOperationException) 기본값으로 진행합니다.", "notice: every send throwing (stop failed) → one line with the cause");
        bool half = false;
        var o = new NoticeRig((i, yf) => !half ? new Plan { Http = "HTTP 500" } : new Plan { P = 0.9, Http = yf ? null : "HTTP 429" });
        o.Ask("a"); half = true; var ro = o.Ask("b");
        Program.Check(ro.Source == AIYesNoSource.OneOrder && o.Lines.Count == 2 && o.Lines[1] == "AI: Celeris 예/아니오 판단이 다시 됩니다.", "notice: answers of one order only after a shown failure → 'works again' (the server answers)");
        bool slow = true;
        var t = new NoticeRig((i, yf) => slow ? new Plan { Never = true } : new Plan { P = 0.9 });
        t.Ask("a"); t.Ask("b"); slow = false; t.Ask("c"); slow = true; t.Ask("d");
        Program.Check(t.Lines.Count == 0, "notice: timeout, timeout, a call that works, timeout → no line (a call that works starts the count again)");
    }

    static void Notice()
    {
        bool down = true;
        var n = new NoticeRig((i, yf) => down ? new Plan { Http = "HTTP 503 upstream down" } : new Plan { P = 0.9 });
        n.Ask("a");
        Program.Check(n.Lines.Count == 1 && n.Lines[0] == "AI: Celeris 예/아니오 판단 호출이 실패해(HTTP 503 upstream down) 기본값으로 진행합니다.",
            "notice: the first failed call → one chat line with the cause");
        int calls = n.R.Calls.Count;
        var held = n.R.Ask("a");
        Program.Check(held.Done && held.Result.Held && n.R.Calls.Count == calls && n.Lines.Count == 1, "notice: the default given again while the failure is held is not a new failure (no line)");
        n.Ask("b"); n.Ask("c", "m2"); n.Ask("d", "m3");
        Program.Check(n.Lines.Count == 1, "notice: more failures within five minutes, other keys and other members too → no more lines (one notice for all members)");
        n.R.T += 300; n.Ask("e", "m2");
        Program.Check(n.Lines.Count == 2 && n.Lines[1].StartsWith("AI: Celeris 예/아니오 판단 호출이 실패해(") && !n.Lines[1].Contains("[m2]"), "notice: still failing after five minutes → one line again, with no member name");
        down = false; n.Ask("f");
        Program.Check(n.Lines.Count == 3 && n.Lines[2] == "AI: Celeris 예/아니오 판단이 다시 됩니다.", "notice: a call that works after a shown failure → one 'works again' line");
        n.Ask("g"); n.Ask("h", "m2");
        Program.Check(n.Lines.Count == 3, "notice: calls that keep working say nothing more");
        down = true; n.R.T += 1; n.Ask("i");
        Program.Check(n.Lines.Count == 3, "notice: failing again within five minutes of the last failure line → no line (a server that flaps does not fill the chat)");
        down = false; n.Ask("j");
        Program.Check(n.Lines.Count == 3, "notice: … and no 'works again' line for a failure that was not told");

        var k = new NoticeRig((i, yf) => new Plan { P = 0.9 });
        k.R.E.KeyMissing = () => true;
        k.Ask("a"); k.Ask("b"); k.Ask("c", "m2");
        Program.Check(k.Lines.Count == 1 && k.Lines[0] == "AI: CELERIS_API_KEY 가 없어 Celeris 예/아니오 판단을 쉬고 기본값으로 진행합니다." && k.R.Calls.Count == 0,
            "notice: no key → one line naming the key variable, not repeated by every question");
        k.R.E.KeyMissing = null; k.R.E.OverBudget = () => true; k.R.T += 1; k.Ask("d");
        Program.Check(k.Lines.Count == 2 && k.Lines[1] == "AI: 이달 Celeris 비용 상한($20)에 닿아 예/아니오 판단을 쉬고 기본값으로 진행합니다.", "notice: another kind (the cost cap) is told at once, with its own line");
        k.R.E.OverBudget = null; k.Ask("e");
        Program.Check(k.Lines.Count == 3 && k.Lines[2] == "AI: Celeris 예/아니오 판단이 다시 됩니다.", "notice: the key or the cap fixed → 'works again' at the first call that works");

        var t = new NoticeRig((i, yf) => new Plan { Never = true });
        t.Ask("a"); t.Ask("b");
        Program.Check(t.Lines.Count == 0, "notice: one or two questions with nothing back in time → no line (a slow moment is not a dead server)");
        t.Ask("c");
        Program.Check(t.Lines.Count == 1 && t.Lines[0] == "AI: Celeris 예/아니오 판단 호출이 실패해(응답 없음) 기본값으로 진행합니다.", "notice: three questions in a row with nothing back → told as a failure (a server that hangs)");

        var g = new NoticeRig((i, yf) => new Plan { P = 0.9 });
        g.R.E.On = false; g.Ask("a");
        g.R.E.On = true; g.R.E.Config.QuestionsPerMinute = 1; g.Ask("b"); g.Ask("c");
        var bad = g.R.E.Ask("m1", "d", new AIYesNoText { Situation = "s", Question = "q", Yes = "y", No = " " }, false, null, g.R.T);
        Program.Check(g.Lines.Count == 0 && bad.Result.Source == AIYesNoSource.Error, "notice: the switch file, the per-minute guard and a bad question text are not call trouble → no line");

        var x = new AIYesNoNotice();
        string l1 = x.Exception("NullReferenceException", 10), l2 = x.Exception("NullReferenceException", 20);
        Program.Check(l1 == "AI: Celeris 예/아니오 판단 호출이 실패해(NullReferenceException) 기본값으로 진행합니다." && l2 == null, "notice: an exception around the engine counts as a failure, under the same five minutes");
        var y = new NoticeRig((i, yf) => new Plan { Http = new string('x', 100) });
        y.Ask("a");
        Program.Check(y.Lines.Count == 1 && y.Lines[0].Contains("(" + new string('x', 40) + "...)"), "notice: a long cause is cut to 40 characters");
    }
}
