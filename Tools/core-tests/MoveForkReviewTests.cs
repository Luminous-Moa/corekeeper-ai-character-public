// MVF7: 이동탐험 커밋 7 검수 7 (review-7.md) — the record lines' fixes (Core/AIMoveFork.cs, AIBrain.MoveFork.cs).
//   K1  a fold's pick of another row of the same way (a longer walk, a known exit, another dig, stop_action) is that way
//   2   a moment whose answer never came gives its places back (digin 30 s, halt, known 30 s / room, fold edge / 60 s)
//   3   the switch going off drops what is open (wiring)
//   4   a move rules pick from an open list / the minimal set is left out as on the model's side (wiring)
//   5   a walking exit's own record (the last result) as a value, never cut
//   (4b) known beside a halt: the halt line takes the known place; (6) '=' in a choice's words does not leak into the shape
using System;
using System.Collections.Generic;
using System.Linq;

public static class MoveForkReviewTests
{
    const int New = AIExploreJudge.ExitNew, Kn = AIExploreJudge.ExitKnown;
    static MoveForkRow Exit(int i, int gx, int gy, int mark, int path, int gate, string head = "travel:area:1:")
        => new MoveForkRow { Index = i, Value = "v" + i, Kind = "explore", Key = head + gx + "," + gy, ExitMark = mark, Path = path, GateSteps = gate, Visits = 0, Text = "출구 " + gx + "," + gy };
    static MoveForkRow Dig(int i, int x, int y, bool nw, int walls, int steps)
        => new MoveForkRow { Index = i, Value = "v" + i, Kind = "dig", Key = $"dig:{x},{y}", DigMark = nw ? AIExploreJudge.DigNew : AIExploreJudge.DigOut, Text = $"벽을 파서 — 벽 {walls}칸 뒤 ({x},{y}), 여기서 {steps}칸." };
    static MoveForkRow Ctl(int i, string kind) => new MoveForkRow { Index = i, Value = "v" + i, Kind = kind, Key = kind, Text = kind };
    static MoveForkLook Look(float now, int req) => new MoveForkLook { Now = now, ReqId = req, Room = 1 };
    static MoveForkFacts Facts() => new MoveForkFacts { Hp = 100, MaxHp = 100, Hunger = 80 };

    public static void Run() { FoldWay(); GiveBack(); KnownBesideHalt(); Record(); Wiring(); }

    // the review's failing scene: two walks to new ground (5 and 9 steps), wait, request_plan; the 60 s fold; the model picks the 9
    static string FoldPick(List<MoveForkRow> rows, int row)
    {
        var log = new MoveForkLog();
        log.Moments(rows, Look(0f, 1), Facts(), 1);
        log.Moments(rows, Look(60f, 2), Facts(), 1);
        var c = row >= 0 ? rows[row] : null;
        var f = log.Pick(2, row, false, c?.Kind ?? "", c?.Key ?? "", "model", "model").FirstOrDefault(x => x.Kind == "fold");
        return f == null ? "(no fold)" : f.PickedText;
    }
    static void FoldWay()
    {
        var rows = new List<MoveForkRow> { Exit(0, 1, 1, New, 5, 2), Exit(1, 2, 2, New, 9, 3), Ctl(2, "wait"), Ctl(3, "request_plan") };
        Program.Check(FoldPick(rows, 1) == "1", "MVF7 K1 (review-7 scene): the model's pick of the longer walk to new ground is fold way 1 (was picked=-): " + FoldPick(rows, 1));
        Program.Check(FoldPick(rows, 0) == "1" && FoldPick(rows, 2) == "3" && FoldPick(rows, 3) == "4", "MVF7 K1: the shown rows keep their numbers (the shortest walk 1, wait 3, request_plan 4)");
        var mixed = new List<MoveForkRow> { Exit(0, 1, 1, New, 5, 2), Exit(1, 3, 3, Kn, -1, 4), Dig(2, 7, 7, true, 1, 3), Dig(3, 8, 8, true, 4, 9), Ctl(4, "wait"), Ctl(5, "stop_action"), Ctl(6, "eat"), Ctl(7, "continue") };
        string known = FoldPick(mixed, 1), dig = FoldPick(mixed, 3), stop = FoldPick(mixed, 5), eat = FoldPick(mixed, 6), cont = FoldPick(mixed, 7);
        Program.Check(known == "1" && dig == "2" && stop == "3" && cont == "1" && eat == "-",
            $"MVF7 K1: by the picked choice's kind — a known exit while a new walk is shown 1, the other dig 2, stop_action beside wait 3, continue 1, eat (none of the four) '-' ({known} {dig} {stop} {cont} {eat})");
        Program.Check(MoveForkLog.FoldWay("travel_turn") == 1 && MoveForkLog.FoldWay("explore") == 1 && MoveForkLog.FoldWay("dig") == 2 && MoveForkLog.FoldWay("retreat") == 0, "MVF7 K1: the kinds of the four ways");
        // other kinds keep picked='-' for a row that is not an option (digin: a known exit is not one of its options)
        var log = new MoveForkLog();
        var dr = new List<MoveForkRow> { Exit(0, 1, 1, New, 5, 2), Exit(1, 3, 3, Kn, -1, 4), Dig(2, 7, 7, true, 1, 3) };
        log.Moments(dr, Look(0f, 1), Facts(), 1);
        var d = log.Pick(1, 1, false, "explore", dr[1].Key, "model", "model").First(x => x.Kind == "digin");
        Program.Check(d.PickedText == "-", "MVF7 K1: only fold reads the kind — a digin pick outside its options stays '-'");
    }

    static void GiveBack()
    {
        var digRows = new List<MoveForkRow> { Exit(0, 1, 1, New, 5, 2), Dig(1, 7, 7, true, 1, 3) };
        // digin: unanswered → the next decision (the one asked again, 4 s on) gets its line; answered → it keeps the place
        var a = new MoveForkLog();
        a.Moments(digRows, Look(0f, 1), Facts(), 1);
        var gone = a.Unanswered(2, 4f, 1);
        int again = a.Moments(digRows, Look(4f, 2), Facts(), 1).Count(f => f.Kind == "digin");
        var b = new MoveForkLog();
        b.Moments(digRows, Look(0f, 1), Facts(), 1); b.Pick(1, 1, false, "dig", "dig:7,7", "model", "model");
        int kept = b.Moments(digRows, Look(4f, 2), Facts(), 1).Count(f => f.Kind == "digin");
        Program.Check(gone.Count == 1 && gone[0].PickedText == "?" && again == 1 && kept == 0, $"MVF7 (2) digin: a moment with no answer (picked=?) gives the 30 s place back; one with an answer keeps it ({again} {kept})");
        // known
        var knownRows = new List<MoveForkRow> { Exit(0, 1, 1, Kn, -1, 2), Ctl(1, "wait") };
        var c = new MoveForkLog();
        c.Moments(knownRows, Look(0f, 1), Facts(), 1); c.Unanswered(2, 3f, 1);
        int k2 = c.Moments(knownRows, Look(3f, 2), Facts(), 1).Count(f => f.Kind == "known");
        Program.Check(k2 == 1, "MVF7 (2) known: no answer → the decision asked again gets the known line");
        // fold edge (the first moment of a reason)
        var foldRows = new List<MoveForkRow> { Ctl(0, "wait"), Ctl(1, "request_plan") };
        var e = new MoveForkLog();
        var f1 = e.Moments(foldRows, Look(10f, 1), Facts(), 1).FirstOrDefault(f => f.Kind == "fold");
        e.Unanswered(2, 13f, 1);
        var f2 = e.Moments(foldRows, Look(13f, 2), Facts(), 1).FirstOrDefault(f => f.Kind == "fold");
        Program.Check(f1 != null && f1.Cause == "nothing-to-go" && f2 != null && f2.Cause == "nothing-to-go", "MVF7 (2) fold: no answer → the edge is given back, the next decision is the first moment of the reason again");
        // fold every 60 s
        var walk = new List<MoveForkRow> { Exit(0, 1, 1, New, 5, 2) };
        var g = new MoveForkLog();
        g.Moments(walk, Look(0f, 1), Facts(), 1);
        var p1 = g.Moments(walk, Look(60f, 2), Facts(), 1).FirstOrDefault(f => f.Kind == "fold");
        g.Unanswered(3, 62f, 1);
        var p2 = g.Moments(walk, Look(62f, 3), Facts(), 1).FirstOrDefault(f => f.Kind == "fold");
        Program.Check(p1 != null && p2 != null && p2.Cause == "60s", "MVF7 (2) fold: no answer → the 60 s moment comes again with the next decision");
        // halt
        var haltRows = new List<MoveForkRow> { Exit(0, 1, 1, New, 5, 2, "travel:restart:3:") };
        var h = new MoveForkLog();
        var kh = Look(0f, 1); kh.HaltId = "3:end"; kh.HaltWhy = "DeadEnd";
        h.Moments(haltRows, kh, Facts(), 1); h.Unanswered(2, 2f, 1);
        var kh2 = Look(2f, 2); kh2.HaltId = "3:end"; kh2.HaltWhy = "DeadEnd";
        Program.Check(h.Moments(haltRows, kh2, Facts(), 1).Count(f => f.Kind == "halt") == 1, "MVF7 (2) halt: no answer → the same halt is said again with the decision asked again");
        // a later moment's place is not undone by an older one
        var m = new MoveForkLog();
        m.Moments(digRows, Look(0f, 1), Facts(), 1); m.Pick(1, 1, false, "dig", "dig:7,7", "model", "model");
        m.Moments(digRows, Look(31f, 2), Facts(), 1); m.Pick(2, 1, false, "dig", "dig:7,7", "model", "model");
        Program.Check(m.Moments(digRows, Look(40f, 3), Facts(), 1).Count(f => f.Kind == "digin") == 0, "MVF7 (2): answered moments keep their places (31 s on: said; 40 s: not again)");
    }

    static void KnownBesideHalt()
    {
        var rows = new List<MoveForkRow> { Exit(0, 1, 1, Kn, -1, 2, "travel:restart:3:"), Ctl(1, "wait") };
        MoveForkLook K(float t, int req) { var k = Look(t, req); k.HaltId = "3:end"; k.HaltWhy = "DeadEnd"; return k; }
        var log = new MoveForkLog();
        var first = log.Moments(rows, K(0f, 1), Facts(), 1);
        log.Pick(1, 0, false, "explore", rows[0].Key, "model", "model");
        int next = log.Moments(rows, K(5f, 2), Facts(), 1).Count(f => f.Kind == "known");
        int late = log.Moments(rows, K(31f, 3), Facts(), 1).Count(f => f.Kind == "known");
        Program.Check(first.Count(f => f.Kind == "halt") == 1 && first.Count(f => f.Kind == "known") == 0 && next == 0 && late == 1,
            $"MVF7 (4b) known beside a halt: the halt line's build has no known line and takes its place; later builds of the same halt follow the room / 30 s rule ({next} {late})");
        var log2 = new MoveForkLog();
        log2.Moments(rows, K(0f, 1), Facts(), 1); log2.Unanswered(2, 3f, 1);
        var re = log2.Moments(rows, K(3f, 2), Facts(), 1);
        Program.Check(re.Count(f => f.Kind == "halt") == 1 && re.Count(f => f.Kind == "known") == 0, "MVF7 (4b): an unanswered halt gives both places back — the decision asked again has the halt line again (and no known beside it)");
    }

    static void Record()
    {
        string longText = string.Concat(Enumerable.Repeat("멈춘 곳에서 다시 출발 — 걸어서 갈 수 있는 새 곳. ", 8));
        var r = Exit(0, 1, 1, Kn, -1, 2, "travel:restart:3:"); r.Text = longText; r.Last = "2번 감, 마지막: 막다른 통로에서 멈춤 — 보이는 데까지 끝이 막힘(12칸).";
        var log = new MoveForkLog();
        var k = Look(0f, 1); k.HaltId = "3:end"; k.HaltWhy = "DeadEnd";
        log.Moments(new List<MoveForkRow> { r }, k, Facts(), 1);
        string line = log.Pick(1, 0, false, "explore", r.Key, "model", "model").First(f => f.Kind == "halt").Line;
        Program.Check(line.Contains("info{verdict=known visits=0 dead=n in=n back=n last=2번 감, 마지막: 막다른 통로에서 멈춤 — 보이는 데까지 끝이 막힘(12칸).}") && line.Contains("…"),
            "MVF7 (5) halt: each restart's last result as its own value (last=…, never cut); a choice text over 120 characters is cut with '…' as the mark: " + line);
        var q = Ctl(0, "continue"); q.Text = "계속 (a=b) x=y";
        var log2 = new MoveForkLog();
        var walk = new List<MoveForkRow> { q };
        log2.Moments(walk, Look(0f, 1), Facts(), 1);
        var f60 = log2.Moments(walk, Look(60f, 2), Facts(), 1).First(f => f.Kind == "fold");
        string l2 = log2.Pick(2, 0, false, "continue", "continue", "model", "model").First(f => f.Kind == "fold").Line;
        int opt = l2.IndexOf(" options[", StringComparison.Ordinal);
        Program.Check(l2.Contains("계속 (a＝b) x＝y") && !l2.Substring(opt).Contains("a=b") && !l2.Substring(opt).Contains(" x=y"),
            "MVF7 (6): '=' in a choice's words is written as '＝' (an option without braces cannot add a key to the line's shape): " + l2);
    }

    static void Wiring()
    {
        string w = NoProgressTests.Src("AIBrain.MoveFork.cs"), ms = NoProgressTests.Src("AIBrain.MoveScript.cs"), travel = NoProgressTests.Src("AITravel.cs");
        Program.Check(w.Contains("if (!_mfSwitch.On) _mfRuns.Clear();"), "MVF7 (3): while the switch is off nothing open is kept (no stale moment or after=500 result when the file comes back)");
        Program.Check(w.Contains("&& ms.Decision != null && !ms.Partial;") && ms.Contains("public bool Partial;")
            && ms.Replace("\r", "").Contains("run.Rev = Revision;\n        run.Partial = partial;") && ms.Contains("bool partial = AIExpedition.Active || S._buildMinimalLast;"),
            "MVF7 (4): the rules' pick from an open list / the minimal set (MoveScriptPick's own 'partial') is left out of the record, as the model's side is");
        int a = travel.IndexOf("internal static string ExitFacts(", StringComparison.Ordinal);
        string facts = a < 0 ? "" : travel.Substring(a, travel.IndexOf("\n    }", a, StringComparison.Ordinal) - a);
        Program.Check(w.Contains("AITravel.ExitFacts(") && facts.Length > 0 && !facts.Contains("Dirty") && !facts.Contains(".Visits++") && !facts.Contains("Seq = ") && !facts.Contains("s.Exits[") && !facts.Contains("Outcome = "),
            "MVF7 (5): the last result is read with AITravel.ExitFacts, which writes nothing (no record changed, nothing marked dirty)");
    }
}
