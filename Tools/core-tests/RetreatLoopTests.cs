// RLP: 물러나기 3회 뒤 싸우기 (2026-11-29, the user) — the low-health retreats started because of one enemy that does not target
// the character are counted (Core/AIRetreatLoop.cs); after RetreatLoop.LoopMax of them the step rules' R1 (Core/AIStepScript.cs
// Interrupts) asks for a fight with it instead (R1-싸우기), in the gather, craft and move areas alike; the approach rules start it
// as a pre-strike entry kept out of gathering (Core/AIApproachEnd.cs Loop), say not now, or refuse it. Unity-free; the wiring is
// read as text.
using System;
using System.Collections.Generic;
using System.IO;

public static class RetreatLoopTests
{
    static readonly GatherScriptParams GP = GatherScriptParams.Default;
    static readonly ApproachParams A = ApproachParams.Default;
    static readonly long E = RetreatLoop.Key(5, 1), L9 = RetreatLoop.Key(9, 1);
    // a view centred on (0, 0) with the fallback half extents (15 × 8.5 tiles)
    const float HX = 15f, HY = 8.5f;

    public static void Run()
    {
        Count(); Due(); Tick(); Gather(); Areas(); Ends(); Wiring();
    }

    static RetreatLoop New(List<string> lines) { var l = new RetreatLoop(); l.Log = s => lines.Add(s); return l; }
    static void T(RetreatLoop l, bool recovered, HashSet<long> seen, float now, Func<long, int> alive = null) => l.Tick(recovered, seen, now, 0f, 0f, HX, HY, alive);

    // RLP1: each new retreat counts once, a retreat noted again within 3 s is the same one, per enemy
    static void Count()
    {
        var lines = new List<string>();
        var l = New(lines);
        Program.Check(RetreatLoop.LoopMax == 3 && RetreatLoop.ClearSeconds == 120f && RetreatLoop.NoteGapSeconds == GP.RetreatHoldSeconds,
            "RLP1: three retreats, the count goes 120 s after the last, a note again within the retreat hold (3 s) is the same retreat");
        int a = l.Note(E, "Slime", "retreat", 0f), b = l.Note(E, "Slime", "retreat", 1f), c = l.Note(E, "Slime", "away:far", 10f), d = l.Note(E, "Slime", "away:near", 20f);
        Program.Check(a == 1 && b == 1 && c == 2 && d == 3 && l.Count(E) == 3, $"RLP1: 1, again within 3 s still 1, then 2, 3 ({a} {b} {c} {d})");
        Program.Check(l.Note(L9, "Larva", "retreat", 21f) == 1 && l.Count(E) == 3 && l.Count(L9) == 1, "RLP1: another enemy has its own count");
        Program.Check(l.Note(RetreatLoop.Key(5, 2), "Slime", "retreat", 22f) == 1 && l.Count(E) == 3 && RetreatLoop.Idx(E) == 5,
            "RLP1: the same entity index with another version (a new enemy) has its own count");
        Program.Check(lines.Count == 5 && lines[0] == "R1 loop e=5 Slime n=1/3 (물러남 retreat)" && lines[2] == "R1 loop e=5 Slime n=3/3 (물러남 away:near)",
            "RLP1: one line per counted retreat: " + string.Join(" | ", lines));
        Program.Check(l.Note(-1, "", "retreat", 30f) == 0, "RLP1: no enemy (-1) is not counted");
    }

    // RLP2: due at 3 within 120 s, not at 2, not refused; the ask, a stale ask, and the answers
    static void Due()
    {
        var lines = new List<string>();
        var l = New(lines);
        l.Note(E, "Slime", "retreat", 0f); l.Note(E, "Slime", "retreat", 10f);
        Program.Check(!l.FightDue(E, 15f), "RLP2: two retreats → not due");
        l.Note(E, "Slime", "retreat", 20f);
        Program.Check(l.FightDue(E, 25f) && !l.FightDue(L9, 25f), "RLP2: three → the next R1 fights it (that enemy only)");
        l.Ask(E, 25f); l.Ask(E, 26f);
        Program.Check(l.FightAsk == E && l.AskAt == 25f, "RLP2: asked; asked again while it waits keeps the first time");
        l.DropStale(26.5f);
        Program.Check(l.FightAsk == E, "RLP2: an ask 1.5 s old is kept");
        l.DropStale(27.5f);
        Program.Check(l.FightAsk == -1 && !l.Refused(E) && l.FightDue(E, 28f) && lines[lines.Count - 1].Contains("ask dropped"),
            "RLP2: an ask not judged within 2 s is dropped, not refused — the next R1 asks afresh: " + lines[lines.Count - 1]);
        var m = New(lines);
        m.Note(E, "Slime", "retreat", 0f); m.Note(E, "Slime", "retreat", 10f); m.Note(E, "Slime", "retreat", 20f);
        m.Ask(E, 25f); m.Answer(E, false, false);
        Program.Check(m.FightAsk == -1 && !m.Refused(E) && m.WaitsNote(E) && !m.FightDue(E, 26f) && !m.FightDue(E, 27f) && !m.FightDue(E, 40f),
            "RLP2: not now → not asked again (however many R1 come) before the next counted retreat");
        m.Note(E, "Slime", "retreat", 41f);
        Program.Check(!m.WaitsNote(E) && m.Count(E) == 4 && m.FightDue(E, 42f), "RLP2: … a counted retreat after it → the next R1 asks again");
        m.Ask(E, 42f); m.Answer(E, false, true);
        Program.Check(m.Refused(E) && !m.FightDue(E, 43f) && m.Count(E) == 4, "RLP2: refused (a boss, …) → retreats again, the count stays");
        var n = New(lines);
        n.Note(E, "Slime", "retreat", 0f); n.Note(E, "Slime", "retreat", 10f); n.Note(E, "Slime", "retreat", 20f);
        n.Ask(E, 25f); n.Answer(E, true, false);
        Program.Check(n.Count(E) == 0 && n.FightAsk == -1 && lines[lines.Count - 1].StartsWith("R1 loop clear e=5 Slime n=3 why=싸움 시작", StringComparison.Ordinal), "RLP2: the fight started → the count goes: " + lines[lines.Count - 1]);
        var o = New(lines);
        o.Note(E, "Slime", "retreat", 0f); o.Note(E, "Slime", "retreat", 10f); o.Note(E, "Slime", "retreat", 20f);
        Program.Check(!o.FightDue(E, 141f) && o.Count(E) == 0 && lines[lines.Count - 1].Contains("why=2분 지남"), "RLP2: 120 s after the last retreat → not due, the count goes");
        var q = New(lines);
        q.Note(E, "Slime", "retreat", 0f); q.Note(E, "Slime", "retreat", 10f);
        Program.Check(q.Note(E, "Slime", "retreat", 140f) == 1, "RLP2: a retreat 120 s after the last starts the count at 1");
    }

    // RLP3: the clearing — dead (read directly; else gone from a place well in view it was seen at on the build just before),
    // health back at 50 %, 120 s; out of view only, or a stale last place, keeps it
    static void Tick()
    {
        var lines = new List<string>();
        var l = New(lines);
        l.Note(E, "Slime", "retreat", 0f); l.Note(L9, "Larva", "retreat", 0f);
        T(l, false, new HashSet<long> { E, L9 }, 5f);
        Program.Check(l.Count(E) == 1 && l.Count(L9) == 1, "RLP3: under 50 %, both in view → kept");
        T(l, false, new HashSet<long> { L9 }, 6f);
        Program.Check(l.Count(E) == 1, "RLP3: not seen and no place known → kept (2 minutes decide)");
        l.See(E, 14f, 0f); T(l, false, new HashSet<long> { E, L9 }, 7f);   // seen 14 tiles across: beyond the view edge less the margin (15 − 2)
        T(l, false, new HashSet<long> { L9 }, 7.5f);
        Program.Check(l.Count(E) == 1, "RLP3: gone right after being seen near the view's edge → walked off or out of view, kept");
        l.See(E, 4f, 3f); T(l, false, new HashSet<long> { E, L9 }, 8f);
        T(l, false, new HashSet<long> { L9 }, 8.5f);
        Program.Check(l.Count(E) == 0 && l.Count(L9) == 1 && lines[lines.Count - 1].Contains("why=처치(시야 안에서 사라짐)"),
            "RLP3: life not readable, gone right after being seen well inside the view → dead, its count goes: " + lines[lines.Count - 1]);
        // a stale last place (N1): seen well inside, then the character went off and came back while the enemy wandered out
        var w = New(lines);
        w.Note(E, "Slime", "retreat", 0f); w.See(E, 4f, 3f); T(w, false, new HashSet<long> { E }, 1f);
        w.Tick(false, new HashSet<long>(), 5f, 0f, 20f, HX, HY);   // the character 20 tiles up: (4, 3) is out of its view
        Program.Check(w.Count(E) == 1, "RLP3: the character moved off — its old place is out of view now → kept");
        T(w, false, new HashSet<long>(), 30f);   // back: (4, 3) is well in view again, the enemy not there
        Program.Check(w.Count(E) == 1, "RLP3: back where its old place is in view, not seen since two builds → a stale place, kept (no false kill)");
        // the life read directly
        var d = New(lines);
        d.Note(E, "Slime", "retreat", 0f); d.Note(L9, "Larva", "retreat", 0f);
        T(d, false, new HashSet<long>(), 5f, k => k == E ? 0 : 1);
        Program.Check(d.Count(E) == 0 && d.Count(L9) == 1 && lines[lines.Count - 1].Contains("why=처치(죽음 확인)"),
            "RLP3: not seen, read dead → its count goes wherever it was; read alive → kept: " + lines[lines.Count - 1]);
        var d2 = New(lines);
        d2.Note(E, "Slime", "retreat", 0f); d2.See(E, 4f, 3f); T(d2, false, new HashSet<long> { E }, 1f, k => 1);
        T(d2, false, new HashSet<long>(), 1.5f, k => 1);
        Program.Check(d2.Count(E) == 1, "RLP3: gone from a place well in view but read alive → walked off, kept");
        l.Note(E, "Slime", "retreat", 9f); l.Ask(E, 9.5f);
        T(l, true, new HashSet<long> { E, L9 }, 10f);
        Program.Check(l.Count(E) == 0 && l.Count(L9) == 0 && l.FightAsk == -1 && lines[lines.Count - 1].Contains("why=체력 50% 넘음"), "RLP3: health back at 50 % → every count and the ask go");
        l.Note(E, "Slime", "retreat", 11f);
        T(l, false, new HashSet<long> { E }, 132f);
        Program.Check(l.Count(E) == 0 && lines[lines.Count - 1].Contains("why=2분 지남"), "RLP3: 120 s after the last retreat → the count goes at the tick too");
        var r = New(lines);
        r.Note(E, "Slime", "retreat", 0f); r.Note(E, "Slime", "retreat", 10f); r.Note(E, "Slime", "retreat", 20f); r.Ask(E, 21f); r.Answer(E, false, true);
        T(r, false, new HashSet<long>(), 22f);
        Program.Check(r.Refused(E) && r.Count(E) == 3, "RLP3: a refused enemy only out of view keeps its count and its refusal");
        var s = New(lines);
        s.Note(E, "Slime", "retreat", 0f); s.Note(E, "Slime", "retreat", 10f); s.Note(E, "Slime", "retreat", 20f); s.Ask(E, 21f);
        T(s, false, new HashSet<long>(), 21.5f);
        Program.Check(s.FightAsk == -1 && s.Count(E) == 3 && !s.Refused(E), "RLP3: an ask of an enemy not seen goes (the count stays, not refused)");
        var fl = New(lines); fl.Fleeing = true;
        T(fl, true, new HashSet<long>(), 1f);
        Program.Check(!fl.Fleeing, "RLP3: health back at 50 % ends the character's flee too");
        // the frame's health check (no step build between): Recovered clears every count, the ask, the not-now and the flee
        var hv = New(lines);
        Program.Check(!hv.Any, "RLP3: nothing counted → nothing for the frame's health check (Any false)");
        hv.Note(E, "Slime", "retreat", 0f); hv.Note(L9, "Larva", "retreat", 0f); hv.Fleeing = true; hv.Ask(E, 1f);
        Program.Check(hv.Any, "RLP3: a count → Any");
        hv.Recovered();
        Program.Check(hv.Count(E) == 0 && hv.Count(L9) == 0 && hv.FightAsk == -1 && !hv.Fleeing && !hv.Any && lines[lines.Count - 1].Contains("why=체력 50% 넘음"),
            "RLP3: health back at 50 % read on a frame with no step build → every count, the ask and the flee go: " + lines[lines.Count - 1]);
        hv.Note(E, "Slime", "retreat", 2f);
        Program.Check(hv.Count(E) == 1, "RLP3: … the next retreat after it starts at 1");
    }

    static GatherRow Retreat() => new GatherRow { Kind = "retreat", Key = "retreat:0,0", ExKey = "retreat:0,0" };
    static GatherRow Away() => new GatherRow { Kind = "away", Key = "away:far", ExKey = "away:far" };
    static GatherRow Mine() => new GatherRow { Kind = "mine", Key = "mine:2,0", ExKey = "mine:2,0", Progress = true, Dist = 2f, X = 2, HasPos = true };
    static GatherRow Wait() => new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" };
    static GatherRow Cont() => new GatherRow { Kind = "continue", Key = "continue", ExKey = "continue" };
    static List<GatherRow> awayRowsFar() => new List<GatherRow> { Away(), Mine(), Wait() };
    // dist < 0: no enemy with a way (the danger ends)
    static GatherFacts F(float now, int hp, RetreatLoop loop, float dist = 6f, bool unaware = true, bool oneHit = false, long e = -2, string running = "")
        => new GatherFacts { Now = now, Hp = hp, MaxHp = 100, Hunger = 80, EnemyDist = -1f, EnemyDistWay = dist, EnemyDistAware = -1f, EnemyWayUnaware = unaware, OneHitNear = oneHit, EnemyWayE = dist >= 0f ? (e == -2 ? E : e) : -1, EnemyWayName = dist >= 0f ? "Slime" : "", Loop = loop, SeenCells = 100, RunningKey = running };

    // one loop: the enemy 6 tiles off (R1), then gone beyond the danger (the flee ends) — every 5 s, inside the 30 s no-progress step
    static List<string> Loops(GatherScriptState st, List<GatherRow> rows, RetreatLoop l, int n, bool unaware = true, bool oneHit = false)
    {
        var picks = new List<string>();
        for (int k = 0; k < n; k++)
        {
            picks.Add(st.Decide(rows, F(k * 5f, 30, l, 6f, unaware, oneHit), GP).Rule);
            if (k < n - 1) st.Decide(rows, F(k * 5f + 2f, 30, l, -1f), GP);
        }
        return picks;
    }

    // RLP4: the gather area — three retreats, the fourth fights; what is not counted
    static void Gather()
    {
        var lines = new List<string>();
        var rows = new List<GatherRow> { Retreat(), Mine(), Wait() };
        var l = New(lines);
        var picks = Loops(new GatherScriptState(1), rows, l, 4);
        Program.Check(picks[0] == "R1-위급물러남" && picks[1] == "R1-위급물러남" && picks[2] == "R1-위급물러남" && picks[3] == StepScriptState.RuleLoopFight && l.FightAsk == E,
            "RLP4: 30 %, a still enemy with a way 6 tiles off, the retreat row usable — retreat, retreat, retreat, then the fourth asks to fight it: " + string.Join(",", picks));
        var st2 = new GatherScriptState(1); var l2 = New(lines);
        Loops(st2, rows, l2, 3);
        st2.Decide(rows, F(12f, 30, l2, -1f), GP);
        var p = st2.Decide(rows, F(15f, 30, l2), GP);
        Program.Check(p.Rule == StepScriptState.RuleLoopFight && p.Index == 2 && p.Why.Contains("같은 적(Slime 6.0칸, 노리지 않는 적) 때문에 물러나기 3번") && p.Why.Contains("이번엔 물러나지 않고 싸움"),
            "RLP4: the fight pick is the wait row (no commit of its own), said as the user's rule: " + p.Rule + " " + p.Index + " " + p.Why);
        var noWait = new List<GatherRow> { Retreat(), Mine() };
        var l3 = New(lines);
        picks = Loops(new GatherScriptState(1), noWait, l3, 4);
        var st3 = new GatherScriptState(1); var l3b = New(lines);
        Loops(st3, noWait, l3b, 3); st3.Decide(noWait, F(12f, 30, l3b, -1f), GP);
        p = st3.Decide(noWait, F(15f, 30, l3b), GP);
        Program.Check(picks[3] == StepScriptState.RuleLoopFight && p.Index == -1, "RLP4: no wait row → stand (Index -1) while the fight is judged: " + picks[3] + " " + p.Index);
        picks = Loops(new GatherScriptState(1), rows, null, 4);
        Program.Check(picks[3] == "R1-위급물러남", "RLP4: no count (retreatloop.off, or the combat script off) → the fourth retreats as before: " + picks[3]);
        var l5 = New(lines);
        picks = Loops(new GatherScriptState(1), rows, l5, 4, unaware: false);
        Program.Check(picks[3] == "R1-위급물러남" && l5.Count(E) == 0, "RLP4: an enemy that targets me is not counted (the usual entry fights it): " + picks[3]);
        var l6 = New(lines);
        picks = Loops(new GatherScriptState(1), rows, l6, 4, oneHit: true);
        Program.Check(picks[3] == "R1-위급물러남" && l6.Count(E) == 0, "RLP4: beside a one-hit enemy kind → not counted, always retreats");

        // one flee is one retreat: the R1 picked again while fleeing (the enemy still within 12 tiles) is not counted
        var st7 = new GatherScriptState(1); var l7 = New(lines);
        var f1 = st7.Decide(rows, F(0f, 30, l7, 6f), GP).Rule;
        var f2 = st7.Decide(rows, F(4f, 30, l7, 9f), GP).Rule;
        var f3 = st7.Decide(rows, F(8f, 30, l7, 11f), GP).Rule;
        Program.Check(f1 == "R1-위급물러남" && f2 == "R1-위급물러남" && f3 == "R1-위급물러남" && l7.Count(E) == 1,
            $"RLP4: three R1 picks in one flee (6 → 9 → 11 tiles) count once: {f1},{f2},{f3} n={l7.Count(E)}");
        // the move-away stops short of 12 tiles (no open tile further), the next decision has no retreat row and goes back to
        // the work while the enemy is still near — that is one loop; the 4th R1 fights
        var stL = new GatherScriptState(1); var lL = New(lines);
        var work = new List<GatherRow> { Mine(), Wait() };
        var lp = new List<string>();
        for (int k = 0; k < 4; k++)
        {
            lp.Add(stL.Decide(rows, F(k * 5f, 30, lL, 6f), GP).Rule);
            if (k < 3) lp.Add(stL.Decide(work, F(k * 5f + 2f, 30, lL, 11f), GP).Rule);
        }
        Program.Check(lp[0] == "R1-위급물러남" && lp[2] == "R1-위급물러남" && lp[4] == "R1-위급물러남" && lp[6] == StepScriptState.RuleLoopFight
            && !(lp[1] ?? "").StartsWith("R1", StringComparison.Ordinal) && !(lp[3] ?? "").StartsWith("R1", StringComparison.Ordinal) && !(lp[5] ?? "").StartsWith("R1", StringComparison.Ordinal) && lL.Count(E) == 3,
            "RLP4: retreat → back to work (enemy 11 tiles, no retreat row) ×3 → the 4th R1 fights (the flee ends when the work is picked): " + string.Join(",", lp));
        // retreat picks one after another (away:near → away:far, the enemy within 12 tiles, no other pick between) stay one flee
        var stA = new GatherScriptState(1); var lA = New(lines);
        var near = new List<GatherRow> { new GatherRow { Kind = "away", Key = "away:near", ExKey = "away:near" }, Mine(), Wait() };
        var a1n = stA.Decide(near, F(0f, 30, lA, 4f), GP).Rule;
        var a2f = stA.Decide(awayRowsFar(), F(4f, 30, lA, 6.5f), GP).Rule;
        var a3f = stA.Decide(awayRowsFar(), F(8f, 30, lA, 9f), GP).Rule;
        Program.Check(a1n == "R1-위급물러남" && a2f == "R1-위급물러남" && a3f == "R1-위급물러남" && lA.Count(E) == 1,
            $"RLP4: away:near then away:far, one after another with no work between → one flee, counted once: {a1n},{a2f},{a3f} n={lA.Count(E)}");
        // a wait between two retreats (danger, no retreat row: the area waits) ends the flee too — retreat → wait → retreat counts 2
        var stW = new GatherScriptState(1); var lW = New(lines);
        var waitOnly = new List<GatherRow> { Wait() };
        var w1 = stW.Decide(rows, F(0f, 30, lW, 6f), GP).Rule;
        var w2 = stW.Decide(waitOnly, F(4f, 30, lW, 6f), GP).Rule;
        var w3 = stW.Decide(rows, F(8f, 30, lW, 6f), GP).Rule;
        Program.Check(w1 == "R1-위급물러남" && !(w2 ?? "").StartsWith("R1", StringComparison.Ordinal) && w3 == "R1-위급물러남" && lW.Count(E) == 2,
            $"RLP4: retreat → wait (no retreat row, still in danger) → retreat counts twice: {w1},{w2},{w3} n={lW.Count(E)}");
        // a retreat or keep-away skill still running (not the area's own commit) keeps the flee: the next R1 is not a new one
        var stR = new GatherScriptState(1); var lR = New(lines);
        var r1 = stR.Decide(rows, F(0f, 30, lR, 6f), GP).Rule;
        var r2 = stR.Decide(waitOnly, F(4f, 30, lR, 6f, running: "away:far"), GP).Rule;
        var r3 = stR.Decide(rows, F(8f, 30, lR, 6f), GP).Rule;
        Program.Check(r1 == "R1-위급물러남" && r3 == "R1-위급물러남" && lR.Count(E) == 1,
            $"RLP4: a keep-away skill running through a decision with no retreat keeps the flee (counted once): {r1},{r2},{r3} n={lR.Count(E)}");
        Program.Check(StepScriptState.IsRetreatKey("retreat:-89,57") && StepScriptState.IsRetreatKey("away:near") && StepScriptState.IsRetreatKey("away:far") && !StepScriptState.IsRetreatKey("mine:3,4") && !StepScriptState.IsRetreatKey("") && !StepScriptState.IsRetreatKey(null),
            "RLP4: IsRetreatKey — retreat:x,y and away:* are retreat skills, others not");
        // while fleeing at the count of three, no fight is asked (only a newly started R1 within 8 tiles asks)
        var st7b = new GatherScriptState(1); var l7b = New(lines);
        Loops(st7b, rows, l7b, 3);
        var mid = st7b.Decide(rows, F(14f, 30, l7b, 10f), GP);
        Program.Check(mid.Rule == "R1-위급물러남" && l7b.FightAsk == -1 && l7b.Count(E) == 3, "RLP4: the third flee goes on at 10 tiles — a retreat, no ask: " + mid.Rule);
        // the retreat kept (R1-물러남유지): what the script started still runs
        var st8 = new GatherScriptState(1); var l8 = New(lines);
        var keepRows = new List<GatherRow> { Retreat(), Mine(), Wait(), Cont() };
        st8.Decide(keepRows, F(0f, 30, l8), GP);
        var kp = st8.Decide(keepRows, F(1f, 30, l8, 6f, running: st8.CommitRunKey), GP);
        Program.Check(kp.Rule == "R1-물러남유지" && l8.Count(E) == 1, "RLP4: the retreat kept while it runs is not counted again: " + kp.Rule + " n=" + l8.Count(E));

        var st9 = new GatherScriptState(1); var l9 = New(lines);
        var awayRows = new List<GatherRow> { Away(), Mine(), Wait() };
        Loops(st9, awayRows, l9, 3);
        Program.Check(l9.Count(E) == 3 && lines.Exists(s => s.Contains("(물러남 away:far)")), "RLP4: the far keep-away counts as a retreat too");
        l9.Ask(E, 11f); l9.Answer(E, false, true);
        st9.Decide(awayRows, F(12f, 30, l9, -1f), GP);
        p = st9.Decide(awayRows, F(15f, 30, l9), GP);
        Program.Check(p.Rule == "R1-위급물러남" && l9.Count(E) == 4, "RLP4: refused → the fourth retreats (counted on): " + p.Rule);

        // not now (another enemy, just let go, no way, one hit): not asked again before the next counted retreat (the next R1 retreats, counted)
        var st10 = new GatherScriptState(1); var l10 = New(lines);
        Loops(st10, rows, l10, 3);
        st10.Decide(rows, F(12f, 30, l10, -1f), GP);
        var a1 = st10.Decide(rows, F(15f, 30, l10), GP).Rule;
        l10.Answer(E, false, false);
        var a2 = st10.Decide(rows, F(15.2f, 30, l10), GP).Rule;
        st10.Decide(rows, F(18f, 30, l10, -1f), GP);
        var a3 = st10.Decide(rows, F(21f, 30, l10), GP).Rule;
        Program.Check(a1 == StepScriptState.RuleLoopFight && a2 == "R1-위급물러남" && a3 == StepScriptState.RuleLoopFight && l10.FightAsk == E && l10.Count(E) == 4,
            $"RLP4: asked → not now → retreats → asks again: {a1},{a2},{a3} n={l10.Count(E)}");
        // not now with no retreat row (another enemy stays in the sense): no standing on every other decision
        var st12 = new GatherScriptState(1); var l12 = New(lines);
        l12.Note(E, "Slime", "retreat", 0f); l12.Note(E, "Slime", "retreat", 5f); l12.Note(E, "Slime", "retreat", 10f);
        var noRet = new List<GatherRow> { Mine(), Wait() };
        var b1 = st12.Decide(noRet, F(15f, 30, l12), GP).Rule;
        l12.Answer(E, false, false);
        var later = new List<string>();
        for (int k = 1; k <= 4; k++) later.Add(st12.Decide(noRet, F(15f + k, 30, l12), GP).Rule);
        Program.Check(b1 == StepScriptState.RuleLoopFight && !later.Contains(StepScriptState.RuleLoopFight) && l12.FightAsk == -1 && l12.WaitsNote(E),
            "RLP4: not now and no retreat row → not asked again (no standing every other decision) until a counted retreat: " + b1 + " | " + string.Join(",", later));

        var st11 = new GatherScriptState(1); var l11 = New(lines);
        Loops(st11, rows, l11, 3);
        l11.Note(L9, "Larva", "retreat", 11f);
        st11.Decide(rows, F(12f, 30, l11, -1f), GP);
        p = st11.Decide(rows, F(15f, 30, l11, e: L9), GP);
        Program.Check(p.Rule == "R1-위급물러남" && l11.Count(L9) == 2, "RLP4: the nearest enemy now is another one → its own count, a retreat: " + p.Rule);
        Program.Check(StepScriptState.IsRetreatRule("R1-위급물러남") && StepScriptState.IsRetreatRule("R1-물러남유지") && !StepScriptState.IsRetreatRule(StepScriptState.RuleLoopFight) && !StepScriptState.IsRetreatRule("R3-체력낮아먹음") && !StepScriptState.IsRetreatRule(null),
            "RLP4: R1-싸우기 is not read as a retreat (the head drop, the gather-on stop)");
    }

    // RLP5: the craft and move areas take the same R1-싸우기 (the frame's interrupts are shared)
    static void Areas()
    {
        var lines = new List<string>();
        var lc = New(lines);
        lc.Note(E, "Slime", "retreat", 0f); lc.Note(E, "Slime", "retreat", 10f); lc.Note(E, "Slime", "retreat", 20f);
        var crows = new List<CraftRow> { new CraftRow { Kind = "x", Key = "craft:x", ExKey = "craft:x", Role = CraftRole.Exact }, new CraftRow { Kind = "retreat", Key = "retreat", ExKey = "retreat" }, new CraftRow { Kind = "wait", Key = "wait", ExKey = "wait" } };
        var cf = new CraftFacts { Step = GoalKind.Craft, Mode = "", Now = 30f, RunningKey = "", StepKey = "s1", Hp = 20, MaxHp = 100, Hunger = 80, EnemyDist = -1f, EnemyDistWay = 6f, EnemyDistAware = -1f, EnemyWayUnaware = true, EnemyWayE = E, EnemyWayName = "Slime", Loop = lc };
        var cp = new CraftScriptState(1).Decide(crows, cf, CraftScriptParams.Default);
        Program.Check(cp.Rule == "R1-싸우기" && cp.Index == 2 && lc.FightAsk == E, "RLP5: the craft area — the fourth R1 fights too: " + cp.Rule);
        var lm = New(lines);
        lm.Note(E, "Slime", "retreat", 0f); lm.Note(E, "Slime", "retreat", 10f); lm.Note(E, "Slime", "retreat", 20f);
        var exit = new MoveRow { Kind = "explore", Key = "travel:area:1:10,0", ExKey = MoveRunState.ExKeyOf("explore", "travel:area:1:10,0", 10, 0), Dist = 5, X = 10, Y = 0, GateSteps = 5, Path = 20, ExitMark = AIExploreJudge.ExitNew, FX = 30, FY = 0, HasFrontier = true };
        var mrows = new List<MoveRow> { exit, new MoveRow { Kind = "retreat", Key = "retreat:1", ExKey = "retreat:1" }, new MoveRow { Kind = "wait", Key = "wait", ExKey = "wait" } };
        var mf = new MoveRunFacts { Now = 30f, X = 0, Y = 0, Hp = 20, MaxHp = 100, Hunger = 80, EnemyDist = -1f, EnemyDistWay = 6f, EnemyDistAware = -1f, EnemyWayUnaware = true, EnemyWayE = E, EnemyWayName = "Slime", Loop = lm, RunningKey = "", SeenCells = 100 };
        var mp = new MoveRunState(8).Decide(mrows, mf, MoveRunParams.Default);
        Program.Check(mp.Rule == "R1-싸우기" && mp.Index == 2 && lm.FightAsk == E, "RLP5: the move area — the fourth R1 fights too: " + mp.Rule);
        var ln = New(lines);
        var mf2 = new MoveRunFacts { Now = 0f, X = 0, Y = 0, Hp = 20, MaxHp = 100, Hunger = 80, EnemyDist = -1f, EnemyDistWay = 6f, EnemyDistAware = -1f, EnemyWayUnaware = true, EnemyWayE = E, EnemyWayName = "Slime", Loop = ln, RunningKey = "", SeenCells = 100 };
        mp = new MoveRunState(8).Decide(mrows, mf2, MoveRunParams.Default);
        Program.Check(mp.Rule == "R1-위급물러남" && ln.Count(E) == 1, "RLP5: the move area counts its retreats: " + mp.Rule);
        // one flee across the areas is one retreat; a stale flee mark of an area left does not hide the next one
        var la = New(lines); var gst = new GatherScriptState(1);
        var grows = new List<GatherRow> { Retreat(), Mine(), Wait() };
        var g1 = gst.Decide(grows, F(0f, 30, la, 6f), GP).Rule;
        var mf3 = new MoveRunFacts { Now = 1f, X = 0, Y = 0, Hp = 30, MaxHp = 100, Hunger = 80, EnemyDist = -1f, EnemyDistWay = 7f, EnemyDistAware = -1f, EnemyWayUnaware = true, EnemyWayE = E, EnemyWayName = "Slime", Loop = la, RunningKey = "", SeenCells = 100 };
        var mst = new MoveRunState(8);
        var m1 = mst.Decide(mrows, mf3, MoveRunParams.Default).Rule;
        Program.Check(g1 == "R1-위급물러남" && m1 == "R1-위급물러남" && la.Count(E) == 1 && la.Fleeing,
            $"RLP5: a flee started in the gather area and picked again in the move area (7 tiles) counts once: {g1},{m1} n={la.Count(E)}");
        var mf4 = new MoveRunFacts { Now = 3f, X = 0, Y = 0, Hp = 30, MaxHp = 100, Hunger = 80, EnemyDist = -1f, EnemyDistWay = -1f, EnemyDistAware = -1f, EnemyWayUnaware = false, EnemyWayE = -1, EnemyWayName = "", Loop = la, RunningKey = "", SeenCells = 100 };
        mst.Decide(mrows, mf4, MoveRunParams.Default);
        Program.Check(!la.Fleeing, "RLP5: no enemy with a way within 12 tiles (the move area) → the character's flee ended");
        var g2 = gst.Decide(grows, F(8f, 30, la, 6f), GP).Rule;
        Program.Check(g2 == "R1-위급물러남" && la.Count(E) == 2, $"RLP5: back in the gather area (its own flee mark stale) a new flee counts: {g2} n={la.Count(E)}");
    }

    // RLP6: the loop's pre-strike entry — kept out of gathering, LoopFightTiles before the take, PreStrikeKeepTiles after
    static void Ends()
    {
        Program.Check(A.LoopFightTiles == GP.DangerEndTiles, "RLP6: the loop fight's tiles before the take = the danger's end (12)");
        var e = new ApproachEntry { Kind = ApproachKind.PreStrike, Loop = true };
        Program.Check(AIApproachEnd.Step(e, new ApproachEndIn { Now = 0.1f, InSense = true, Dist = 7f, Comes = true, Gathering = false }, A) == ApproachEndStep.Keep
            && AIApproachEnd.Step(e, new ApproachEndIn { Now = 0.2f, InSense = true, Dist = 11f, Comes = true, Gathering = false }, A) == ApproachEndStep.Keep
            && AIApproachEnd.Step(e, new ApproachEndIn { Now = 0.3f, InSense = true, Dist = 12.5f, Comes = true, Gathering = false }, A) == ApproachEndStep.PreDropFar,
            "RLP6: not taken yet — not gathering is no drop, 11 tiles kept, beyond 12 dropped");
        var t = new ApproachEntry { Kind = ApproachKind.PreStrike, Loop = true };
        AIApproachEnd.Step(t, new ApproachEndIn { Now = 0.1f, InSense = true, Dist = 7f, Comes = true, ModeOn = true, ScriptHolds = true }, A);
        Program.Check(t.Taken && AIApproachEnd.Step(t, new ApproachEndIn { Now = 0.2f, InSense = true, Dist = 10.5f, Comes = true, ModeOn = true, ScriptHolds = true }, A) == ApproachEndStep.PreDropFar,
            "RLP6: taken (mode on) — kept to 10 tiles like a pre-strike");
        Program.Check(AIApproachEnd.Step(new ApproachEntry { Kind = ApproachKind.PreStrike }, new ApproachEndIn { Now = 0.1f, InSense = true, Dist = 3f, Comes = true, Gathering = false }, A) == ApproachEndStep.PreDropNotGathering
            && AIApproachEnd.Step(new ApproachEntry { Kind = ApproachKind.PreStrike }, new ApproachEndIn { Now = 0.1f, InSense = true, Dist = 4.5f, Comes = true, Gathering = true }, A) == ApproachEndStep.PreDropFar,
            "RLP6: the pre-strike while gathering is as before (not gathering → dropped, beyond 4 tiles → dropped)");
    }

    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");

    // RLP7: the wiring
    static void Wiring()
    {
        string rules = Src("AIApproachRules.cs"), sw = Src("AICombatSwitch.cs"), reach = Src("AIEdge.Reach.cs"), core = Src("Core/AIStepScript.cs");
        Program.Check(rules.Contains("wayE = RetreatLoop.Key(e.entity.Index, e.entity.Version); wayName = e.id.ToString();") && rules.Contains("f.EnemyWayE = way >= 0f ? wayE : -1;")
            && rules.Contains("if (!AICombatSwitch.RetreatLoop || !AITestSwitches.CombatScript) return;")
            && rules.Contains("long k = RetreatLoop.Key(e.entity.Index, e.entity.Version); _seen.Add(k); if (loop.Count(k) > 0) loop.See(k, e.pos.x, e.pos.z);")
            && rules.Contains("loop.Tick(f.MaxHp > 0 && f.Hp >= P.FleeHpEnd * f.MaxHp, _seen, f.Now, o.pos.x, o.pos.z, o.half.x, o.half.y, key => Alive(server, key));")
            && rules.Contains("if (!em.Exists(e)) return 0;") && rules.Contains("return em.GetComponentData<HealthCD>(e).health > 0 ? 1 : 0;") && rules.Contains("f.Loop = loop;"),
            "RLP7: FillStepEnemies gives the step facts the way enemy and the count (switch on, the combat script on), the counted enemies' places, and ticks it with the observation's view and each counted enemy's life read from the world");
        int ret = rules.IndexOf("if (modeOn || sense == null) return;", StringComparison.Ordinal), drop = rules.IndexOf("run.Loop.DropStale(now);", StringComparison.Ordinal),
            ask = rules.IndexOf("if (AICombatSwitch.RetreatLoop && run.Loop.FightAsk >= 0 && JudgeLoop(server, player, sense, now, range, run))", StringComparison.Ordinal), ent = rules.IndexOf("enter(\"loopfight\");", StringComparison.Ordinal);
        Program.Check(ret > 0 && drop > ret && ask > drop && ent > ask, "RLP7: with the combat mode off a stale ask goes first, then the asked fight is judged in Frame (only with retreatloop on) and starts the mode (loopfight)");
        int hpChk = rules.IndexOf("if (sense != null && run.Loop.Any && sense.Hp >= 0 && sense.PrevMax > 0 && sense.Hp >= LoopP.FleeHpEnd * sense.PrevMax) run.Loop.Recovered();", StringComparison.Ordinal);
        Program.Check(hpChk > 0 && hpChk < ret && rules.Contains("static readonly StepScriptParams LoopP = new StepScriptParams();"),
            "RLP7: Frame reads the health line on every frame (also with the combat mode on, before its return) — only when the loop has something (Any)");
        int jl = rules.IndexOf("static bool JudgeLoop(", StringComparison.Ordinal);
        int je = jl > 0 ? rules.IndexOf("static void SaySkip(", jl, StringComparison.Ordinal) : -1;
        string judge = jl > 0 && je > jl ? rules.Substring(jl, je - jl) : "";
        Program.Check(judge.Contains("string why = null; bool refuse = false;")
            && judge.Contains("why = \"동료를 노림 → 보호 규칙\"; refuse = true;") && judge.Contains("why = \"스크립트가 맡지 않는 종\"; refuse = true;") && judge.Contains("why = \"보스\"; refuse = true;")
            && judge.Contains("else if (others > 0) why = $\"다른 적 {others}마리\";") && judge.Contains("else if (run.Bans.Banned(f.E, now)) why = \"방금 놓음(전투 스크립트가 맡지 않음)\";")
            && judge.Contains("if (!comes) why = \"올 길 없음\";") && judge.Contains("else if (oneHit) why = \"한 대에 쓰러질 수 있음\";")
            && !judge.Contains("chaseDisabled") && !judge.Contains("ChaseDisabled"),
            "RLP7: refused for a mate's enemy, a kind the script does not take or a boss; not now for another enemy, just let go, no way or one hit; a kind that does not chase is fought");
        Program.Check(rules.Contains("run.Pre[f.E] = new ApproachEntry { Kind = ApproachKind.PreStrike, Loop = true,") && rules.Contains("run.Loop.Answer(id, true, false);") && rules.Contains("run.Loop.Answer(id, false, refuse);"),
            "RLP7: the loop fight is a pre-strike entry with Loop");
        Program.Check(rules.Contains("{(kv.Value.Loop ? \" kind=loop\" : \"\")}") && reach.Contains("AIApproachRules.IsLoopFight(e) ?") && rules.Contains("public static bool IsLoopFight(Entity e)"),
            "RLP7: the end lines say kind=loop, the entry words say the retreat loop");
        Program.Check(sw.Contains("rloop = !AIFileFlags.Exists(Path.Combine(dir, \"retreatloop.off\"));") && sw.Contains("public static bool RetreatLoop = true;") && sw.Contains("SWITCH-FILE retreat loop"),
            "RLP7: retreatloop.off (기본 켬), one SWITCH-FILE line");
        Program.Check(core.Contains("bool loop = f.Loop != null && unaware && !f.OneHitNear && f.EnemyWayE >= 0 && !f.Loop.Fleeing;")
            && core.Contains("if (r >= 0) { Fleeing = true; if (f.Loop != null) f.Loop.Fleeing = true;")
            && core.Contains("if (f.Loop != null && f.Loop.Fleeing && !(Careful && ed >= 0f && ed <= P.DangerEndTiles)) f.Loop.Fleeing = false;")
            && core.Contains("if (loop && ed <= P.DangerTiles && f.Loop.FightDue(f.EnemyWayE, now))")
            && core.IndexOf("f.Loop.FightDue(f.EnemyWayE, now)", StringComparison.Ordinal) < core.IndexOf("int r = FindKind(rows, \"retreat\", usable);", StringComparison.Ordinal)
            && core.Contains("if (r >= 0 && loop) f.Loop.Note(f.EnemyWayE,")
            && core.IndexOf("if (f.Loop != null && !IsRetreatKey(f.RunningKey)) f.Loop.Fleeing = false;", StringComparison.Ordinal) > core.IndexOf("noRetreat = \" 위급(\" + dangerWhy + \")인데 물러날 선택지가 없음.\";", StringComparison.Ordinal)
            && core.IndexOf("if (f.Loop != null && !IsRetreatKey(f.RunningKey)) f.Loop.Fleeing = false;", StringComparison.Ordinal) < core.IndexOf("// ---- R3 / R4 eating", StringComparison.Ordinal),
            "RLP7: Interrupts asks (a newly started R1 within 8 tiles) before it looks for a retreat row, and counts only a retreat it starts while the character is not fleeing (one mark across the areas)");
        string gs = Src("Core/AIGatherScript.cs"), mr = Src("Core/AIMoveRun.cs"), gm = Src("AIBrain.GatherMore.cs");
        Program.Check(gs.Contains("if (IsRetreatRule(interrupt.Rule)) DropHead(") && mr.Contains("if (IsRetreatRule(interrupt.Rule)) DropHead(") && gm.Contains("if (StepScriptState.IsRetreatRule(d.Rule) && !run.Retreated)"),
            "RLP7: the head drop (gather, move) and the gather-on stop read only a retreat as R1, not R1-싸우기");
    }
}
