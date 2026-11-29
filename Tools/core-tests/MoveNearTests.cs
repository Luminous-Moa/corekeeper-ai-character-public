// MVN: 이동탐험 커밋 2b — the two functions the gather side asked for (채집 손 규칙 설계 handrule-design.md 개정 3, A1 · A4);
// nothing calls them yet.
//   A1 MoveScriptState.NewGroundNear: the nearest new ground on foot of a look — the exits filtered as ExploreStep does, the
//      exploration that runs counted by what is left to its gate; it reads only
//   A4 MoveScriptState.HoldHeadClock: the head's clock put off by seconds spent on something else
// Both are protected: the checks go through a small state of the move side's own (Probe).
using System;
using System.Collections.Generic;

public static class MoveNearTests
{
    sealed class Probe : MoveScriptState
    {
        public Probe(uint seed) : base(seed) { }
        public readonly HashSet<string> Out = new HashSet<string>();
        public bool Asks;
        ExploreAsk Ask(IList<MoveRow> rows, MoveFacts f) => new ExploreAsk
        {
            Asks = Asks, Words = "시험",
            Usable = r => !Out.Contains(r.ExKey) && !(f.RunningKey != "" && r.Key == f.RunningKey),
            Take = (i, rule, why, cat, tier) =>
            {
                var r = rows[i];
                CommitKey = r.ExKey; CommitCat = cat; CommitTier = tier; CommitAt = f.Now; CommitRunKey = r.Kind == "travel_turn" ? f.RunningKey : r.Key;
                return new MovePick { Index = i, Rule = rule, Why = why, Tier = tier };
            },
        };
        public NewGround Near(List<MoveRow> rows, MoveFacts f) => NewGroundNear(rows, f, P, Ask(rows, f));
        public MovePick Step(List<MoveRow> rows, MoveFacts f) => ExploreStep(rows, f, P, Ask(rows, f), new MovePick(), out _);
        public void Hold(float s) => HoldHeadClock(s);
        public void GiveUp(float now) => DropHead("시험: 포기", now, true, P);
        public void Dig() => PreferDig = true;
        public void Commit(string key, string cat, string run) { CommitKey = key; CommitCat = cat; CommitRunKey = run; }
        public string Sig() => $"{Draws}|{HeadOn}|{HeadX},{HeadY}|{HeadAt}|{HeadTurns}|{HeadDropWhy}|{KnownExitPicks}|{_loop.Count}|{_repKey}|{_repN}|{PreferDig}|{CommitKey}|{CommitCat}|{CommitRunKey}|{StallSteps}|{ExcludedCount(0f)}|{Decisions}";
    }
    static readonly MoveScriptParams P = new MoveScriptParams();

    static MoveRow Exit(int gx, int gy, int gateSteps, int path, int fx, int fy, string kind = "explore", bool known = false, bool entrance = false, bool cell = true)
    {
        string key = kind == "travel_turn" ? $"travel:turn:7:1#{gx}#{gy}:{gx},{gy}" : $"travel:area:1:{gx},{gy}";
        var r = new MoveRow { Kind = kind, Key = key, ExKey = $"exit:{gx},{gy}", Dist = gateSteps, X = gx, Y = gy, GateSteps = gateSteps, Path = path,
            ExitMark = known ? AIExploreJudge.ExitKnown : AIExploreJudge.ExitNew, Entrance = entrance, Visits = 0 };
        if (cell) { r.FX = fx; r.FY = fy; r.HasFrontier = true; }
        return r;
    }
    static MoveRow Dig(int x, int y, bool nw) => new MoveRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Dist = 6f, X = x, Y = y, DigMark = nw ? AIExploreJudge.DigNew : AIExploreJudge.DigOut, DigOut = !nw, Path = 9 };
    static MoveFacts F(float now, float x, float y, string running = "") => new MoveFacts { Now = now, X = x, Y = y, Hp = 100, MaxHp = 100, RunningKey = running };
    static string T(NewGround g) => !g.Found ? "none" : $"{(g.Running ? "run" : "row " + g.Row)} gate {g.GateX},{g.GateY} steps {g.GateSteps:F1} path {g.Path} cell {(g.HasCell ? g.FX + "," + g.FY : "-")} line {g.CellLine:F1} man {g.GateMan}";

    public static void Run() { Nearest(); Filter(); GivenUp(); Running(); RunningEnds(); ReadOnly(); HeadClock(); }

    static void Nearest()
    {
        var st = new Probe(3);
        var rows = new List<MoveRow> { Exit(10, 0, 12, 20, 30, 0), Exit(0, 5, 6, 60, 0, 40), Exit(-7, 0, 6, 9, -20, 0), new MoveRow { Kind = "wait", Key = "wait", ExKey = "wait" }, Dig(3, 3, true) };
        var g = st.Near(rows, F(10f, 1f, 1f));
        Program.Check(g.Found && !g.Running && g.Row == 1 && g.GateSteps == 6f && g.Path == 60 && g.GateX == 0f && g.GateY == 5f && g.HasCell && g.FX == 0f && g.FY == 40f && g.GateMan == 5 && Math.Abs(g.CellLine - 39.01f) < 0.01f,
            "MVN A1: the nearest new ground on foot is the exit with the fewest steps to its gate (not the shortest way to new ground; the first of equals) — its row, GateSteps, Path, gate, new ground's cell, the two record values: " + T(g));
        var noSteps = new List<MoveRow> { Exit(10, 0, 12, 20, 30, 0), Exit(4, 0, -1, 9, 9, 0, cell: false) }; noSteps[1].Dist = 3.5f;
        var g2 = st.Near(noSteps, F(10f, 0f, 0f));
        Program.Check(g2.Row == 1 && g2.GateSteps == 3.5f && !g2.HasCell && g2.CellLine == -1f, "MVN A1: steps not measured → the row's distance; a row without the verdict's cell tells none: " + T(g2));
        Program.Check(!st.Near(new List<MoveRow> { Dig(3, 3, true), Dig(4, 4, false), Exit(2, 2, 3, 9, 0, 0, known: true) }, F(10f, 0f, 0f)).Found && st.Near(new List<MoveRow>(), F(10f, 0f, 0f)).Row == -1,
            "MVN A1: digs (to new ground or out) and known exits are no new ground on foot → none (row -1)");
    }

    static void Filter()
    {
        var st = new Probe(3);
        var rows = new List<MoveRow> { Exit(1, 0, 1, 9, 9, 0, entrance: true), Exit(2, 0, 2, 9, 9, 9, known: true), Exit(3, 0, 3, 9, 30, 0), Exit(8, 0, 8, 9, 0, 30, kind: "travel_turn"), Exit(9, 0, 9, 9, 0, -30) };
        var a = st.Near(rows, F(10f, 0f, 0f));
        st.Out.Add("exit:3,0"); var b = st.Near(rows, F(10f, 0f, 0f));
        st.Out.Clear(); st.Asks = true; var c = st.Near(rows, F(10f, 0f, 0f));
        var d = st.Near(rows, F(10f, 0f, 0f, running: rows[3].Key));
        Program.Check(a.Row == 2 && b.Row == 3 && c.Row == 3 && !d.Found,
            $"MVN A1: the filter is ExploreStep's — not the way in, not a known exit ({a.Row}); not one the caller's Usable leaves out ({b.Row}); only travel_turn rows while an exit is asked ({c.Row}; the row that runs is not usable: {(d.Found ? "found" : "none")})");
        // the same rows: ExploreStep's walk-new candidates and NewGroundNear's are the same set
        st.Asks = false;
        var p = new Probe(3).Step(rows, F(10f, 0f, 0f));
        Program.Check(p != null && p.Tier == "walk-new" && (p.Index == 2 || p.Index == 3 || p.Index == 4), "MVN A1: ExploreStep picks its walk-new exit among the same three rows: " + (p == null ? "none" : p.Index + " " + p.Rule));
    }

    static void GivenUp()
    {
        var st = new Probe(3);
        var rows = new List<MoveRow> { Exit(3, 0, 3, 9, 30, 0), Exit(0, 9, 9, 9, 0, 40) };
        var p = st.Step(rows, F(10f, 0f, 0f));
        bool head = st.HeadOn && st.HeadX == 30f;
        st.GiveUp(11f); st.Commit("", "", "");
        var g = st.Near(rows, F(12f, 0f, 0f)); var near = st.Near(new List<MoveRow> { Exit(3, 0, 3, 9, 34, 3) }, F(12f, 0f, 0f));
        var later = st.Near(rows, F(12f + P.HeadDropSeconds, 0f, 0f));
        Program.Check(p.Index == 0 && head && g.Row == 1 && !near.Found && later.Row == 0,
            $"MVN A1: an exit whose new ground is within HeadMatchTiles of a head given up is not counted ({T(g)}; one 5 tiles from it: {(near.Found ? "found" : "none")}); after HeadDropSeconds it is again (row {later.Row})");
    }

    static void Running()
    {
        var st = new Probe(3);
        var rows = new List<MoveRow> { Exit(3, 0, 3, 38, 35, 0), Exit(0, 20, 20, 60, 0, 45) };
        var p = st.Step(rows, F(10f, 0f, 0f));
        string run = rows[0].Key;
        // the run goes on: the build offers no start row for it (and Usable leaves the running row out)
        var others = new List<MoveRow> { rows[1] };
        var g0 = st.Near(others, F(10.5f, 0f, 0f, run));
        var g1 = st.Near(new List<MoveRow> { rows[0], rows[1] }, F(10.6f, 1f, 0f, run));
        Program.Check(p.Index == 0 && g0.Found && g0.Running && g0.Row == -1 && g0.GateSteps == 3f && g0.Path == 38 && g0.GateX == 3f && g0.FX == 35f && g0.HasCell && g0.CellLine == 35f && g0.GateMan == 3 && g1.Running && g1.GateSteps == 2f,
            "MVN A1 running: the exploration the script took and that still runs is the nearest new ground — row -1 and the mark, its distance the straight line left to its gate (3, then 2), not to its new ground 35 away: " + T(g0) + " / " + T(g1));
        var at = st.Near(others, F(11f, 2f, 1f, run));            // 1.41 tiles from the gate
        var past = st.Near(others, F(14f, 20f, 0f, run));         // 17 tiles past the gate, on toward the new ground
        Program.Check(at.Running && at.GateSteps == 0f && past.Running && past.GateSteps == 0f && past.CellLine == 15f && past.GateMan == 17,
            $"MVN A1 running: once the body was within {MoveScriptState.NewGroundPassTiles} tiles of the gate what is left is 0 from then on (at the gate {at.GateSteps}, 17 tiles past it {past.GateSteps}; the record values go on: line {past.CellLine}, man {past.GateMan})");
        var nearer = st.Near(new List<MoveRow> { Exit(21, 0, 1, 9, 21, 30) }, F(14.5f, 20f, 0f, run));
        var st2 = new Probe(3); st2.Step(rows, F(10f, 0f, 0f));
        var rowWins = st2.Near(new List<MoveRow> { Exit(1, 1, 2, 9, -30, 0) }, F(10.5f, 0f, 0f, run));
        var tie = st2.Near(new List<MoveRow> { Exit(1, 1, 3, 9, -30, 0) }, F(10.5f, 0f, 0f, run));
        Program.Check(nearer.Running && rowWins.Row == 0 && !rowWins.Running && tie.Row == 0 && !tie.Running,
            "MVN A1 running: it is compared with the other exits by the same number — a passed gate (0) stays nearest; an exit nearer than what is left wins, and one as near too (a row before the run)");
        // a dig to new ground that runs: its cell is the gate
        var dg = new Probe(3); dg.Dig();
        var drows = new List<MoveRow> { Exit(9, 9, 9, 30, 0, 45), Dig(4, 0, true) };
        var dp = dg.Step(drows, F(10f, 0f, 0f));
        var dn = dg.Near(new List<MoveRow> { drows[0] }, F(11f, 1f, 0f, "dig:4,0"));
        Program.Check(dp.Tier == "dig-new" && dn.Running && dn.GateX == 4f && dn.GateY == 0f && dn.GateSteps == 3f && !dn.HasCell,
            "MVN A1 running: a dig to new ground (R6d) that runs counts with its cell as the gate: " + T(dn));
    }

    static void RunningEnds()
    {
        var rows = new List<MoveRow> { Exit(3, 0, 3, 38, 35, 0), Exit(0, 20, 20, 60, 0, 45) };
        string run = rows[0].Key; var others = new List<MoveRow> { rows[1] };
        var st = new Probe(3); st.Step(rows, F(10f, 0f, 0f));
        var ended = st.Near(others, F(11f, 1f, 0f));                       // nothing runs
        var other = st.Near(others, F(11f, 1f, 0f, "mine:1,1"));           // something else runs
        st.Commit("mine:1,1", "target", "mine:1,1");
        var taken = st.Near(others, F(11f, 1f, 0f, run));                  // the script committed something else since
        Program.Check(ended.Row == 0 && !ended.Running && other.Row == 0 && taken.Row == 0,
            "MVN A1 running: an exploration that ended, another action running, or another commit since — it is not counted (the other exit is told)");
        // a known exit or a dig out taken through ExploreStep is no run to new ground; a new take starts the mark over
        var kn = new Probe(3); var krows = new List<MoveRow> { Exit(2, 0, 2, 9, 0, 0, known: true, cell: false) };
        var kp = kn.Step(krows, F(10f, 0f, 0f));
        var kg = kn.Near(new List<MoveRow>(), F(11f, 0f, 0f, krows[0].Key));
        var re = new Probe(3); re.Step(rows, F(10f, 0f, 0f)); re.Near(others, F(11f, 3f, 0f, run));   // passed
        re.Commit("", "", ""); re.Step(rows, F(40f, 0f, 0f));                                          // taken again from afar (the head is kept)
        var again = re.Near(others, F(40.5f, 0f, 0f, run));
        Program.Check(kp.Tier == "known-exit" && !kg.Found && again.Running && again.GateSteps == 3f,
            $"MVN A1 running: a known exit that runs is no new ground (none); an exit taken again starts its 'was at the gate' mark over (left {again.GateSteps})");
        // the run's new ground given up meanwhile (the head blocked): not counted
        var gu = new Probe(3); gu.Step(rows, F(10f, 0f, 0f)); gu.GiveUp(11f);
        var gg = gu.Near(new List<MoveRow>(), F(12f, 1f, 0f, run));
        Program.Check(!gg.Found, "MVN A1 running: a run whose new ground was given up is not counted either");
    }

    static void ReadOnly()
    {
        var st = new Probe(77);
        var rows = new List<MoveRow> { Exit(3, 0, 3, 38, 35, 0), Exit(0, 20, 20, 60, 0, 45), Exit(5, 5, 4, 9, 0, 0, known: true, cell: false), Exit(6, 5, 4, 9, 0, 0, known: true, cell: false) };
        st.Step(rows, F(10f, 0f, 0f));
        string before = st.Sig(); uint seed = st.Seed;
        for (int i = 0; i < 50; i++) { st.Near(rows, F(10f + i, i % 7, i % 3, i % 2 == 0 ? rows[0].Key : "")); st.Near(new List<MoveRow> { rows[2], rows[3] }, F(10f + i, 0f, 0f)); }
        Program.Check(st.Sig() == before && st.Seed == seed,
            "MVN A1: 100 calls change nothing a rule reads — no draw, the head, the exit picks, KnownExitPicks, the commit, the leave-outs, the counts: " + before);
        // and the next pick is what it would have been without them
        var a = new Probe(77); var b = new Probe(77);
        a.Step(rows, F(10f, 0f, 0f)); b.Step(rows, F(10f, 0f, 0f));
        for (int i = 0; i < 20; i++) b.Near(rows, F(10.5f, 2f, 0f, rows[0].Key));
        var knownOnly = new List<MoveRow> { rows[2], rows[3] };
        var pa = a.Step(knownOnly, F(12f, 2f, 0f)); var pb = b.Step(knownOnly, F(12f, 2f, 0f));
        Program.Check(pa.Index == pb.Index && pa.Rule == pb.Rule && pa.Why == pb.Why && pa.Draw == pb.Draw && a.Sig() == b.Sig(), "MVN A1: the look after is picked the same with and without the calls (the same draw): " + pb.Rule + " " + pb.Index);
    }

    static void HeadClock()
    {
        var rows = new List<MoveRow> { Exit(3, 0, 3, 38, 35, 0) };
        var a = new Probe(5); var b = new Probe(5);
        a.Step(rows, F(10f, 0f, 0f)); b.Step(rows, F(10f, 0f, 0f));
        float at = b.HeadAt; string sig = b.Sig();
        b.Hold(20f);
        bool only = b.HeadAt == at + 20f && b.HeadOn && b.HeadX == 35f && b.Sig().Replace("|" + b.HeadAt + "|", "|" + at + "|") == sig;
        b.Hold(0f); b.Hold(-5f);
        // 70 s later with no way gained (the same steps): the head is too old without the hold, kept with it
        var pa = a.Step(rows, F(10f + P.HeadMaxSeconds + 10f, 0f, 0f)); var pb = b.Step(rows, F(10f + P.HeadMaxSeconds + 10f, 0f, 0f));
        var none = new Probe(5); none.Hold(20f);
        Program.Check(only && b.HeadAt >= at + 20f && a.HeadDropWhy.Contains("못 닿음") && pb.Rule == "R6c-갈래유지" && b.HeadDropWhy == "" && none.HeadAt == 0f && !none.HeadOn,
            $"MVN A4: HoldHeadClock puts the head's clock off by the seconds given and changes nothing else (0 and less: nothing; no head: nothing) — after {P.HeadMaxSeconds + 10f:F0} s the head held 20 s is kept ({pb.Rule}), the other is given up as too long ({pa.Rule})");
    }
}
