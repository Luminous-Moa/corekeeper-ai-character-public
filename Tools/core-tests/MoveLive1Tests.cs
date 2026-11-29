// MVL1: 이동탐험 실기 1 결함 (2026-11-13 live-result-1.md 6절 D1~D6, fix-live1.md) — each failing scene of the live run as it was
// logged (evidence-live1 B1 / B2 Player.log), on the move rules (Core/AIMoveRun.cs, Core/AIMoveScript.cs) and the record lines
// (Core/AIMoveFork.cs).
//   D3  B1 #277 t=570.4: the halted run's restart back into the room before (M-포기한땅뿐) was the score's pick and the other
//       walks to new ground of the same look were never looked at — the run was stopped and 'no walk to new ground' said
//       upward; the next look took (-64,61). Now the next walk to new ground is taken in the same look
//   D4  B2 #340~#342 t=701.9~703.6: the run from room 854 through (2,81) ended in a dead end, the dead end's leave-out
//       'exit:2,81' also held the corridor's one way back into 854 — the body stood 62 s (M-할일없음). Now the way back out
//       (the same gate offered from the corridor) is walked; from the room the dead end stays left out
//   D5  MOVE-FORK picked=- for a 'continue' (digin B2 #31 t=199.0), a dig at a halt (B2 #165 t=392.9): those are options now
using System;
using System.Collections.Generic;
using System.Linq;

public static class MoveLive1Tests
{
    static readonly MoveRunParams P = MoveRunParams.Default;

    // a walking exit as the move wiring makes it (MoveRunRow: Side = the room it is offered for, 0 a corridor way)
    static MoveRunRow X(string key, int gx, int gy, int side, int gate, int path, int fx, int fy, bool known = false, bool entrance = false, int visits = 0, int[] to = null)
    {
        var r = new MoveRunRow { Kind = "explore", Key = key, ExKey = MoveRunState.ExKeyOf("explore", key, gx, gy), Dist = gate, X = gx, Y = gy, GateSteps = gate, Path = path,
            ExitMark = known ? AIExploreJudge.ExitKnown : AIExploreJudge.ExitNew, Entrance = entrance, Visits = visits, ToRooms = to, Side = side };
        if (!known) { r.FX = fx; r.FY = fy; r.HasFrontier = true; }
        return r;
    }
    static MoveRunRow Ctl(string kind, string key) => new MoveRunRow { Kind = kind, Key = key, ExKey = key };
    static MoveRunFacts F(float now, float x, float y, int room, string running = "", MoveHalt halt = MoveHalt.None, string haltId = "", bool standing = false, int seen = 3470)
        => new MoveRunFacts { Now = now, X = x, Y = y, Hp = 75, MaxHp = 121, Hunger = 44, RunningKey = running, SeenCells = seen, Room = room, Halt = halt, HaltId = haltId, Standing = standing };
    static List<MoveRow> L(params MoveRow[] r) => new List<MoveRow>(r);

    public static void Run() { D3(); D4(); D5(); D1(); D3b(); R1(); R2(); SG(); }

    static void D3()
    {
        // B1 ex2-a: the head (-80,79) let go twice in room 600 (#274 '120초 뺌'), the body crossed 600 → 578 → 592 and the exit
        // (-65,65) was blocked while crossing (#277 halt=Blocked). Here the ground near (-80,79) is given up by a failed run in 600
        var st = new MoveRunState(2048716873u);
        var x = X("travel:area:600:-65,65", -65, 65, 600, 2, 70, -80, 79);
        st.Decide(L(x), F(560f, -63f, 63f, room: 600), P);
        st.NoteEnd(x.Key, 1, "시험: 갈래를 놓음", 561f, P);
        // #277: the halted run's restarts from (-62,62) in room 592 (MOVE-FORK id=70): (-62,63) back into 600 (back=y), the
        // three others to the same given-up ground on their own ways
        var rows = L(
            X("travel:restart:84:-62,63", -62, 63, 592, 1, 45, -79, 77, visits: 1, to: new[] { 600 }),
            X("travel:restart:84:-64,61", -64, 61, 592, 3, 51, -78, 78, visits: 1, to: new[] { 587 }),
            X("travel:restart:84:-61,59", -61, 59, 592, 4, 60, -77, 80, to: new[] { 571 }),
            X("travel:restart:84:-60,60", -60, 60, 592, 4, 62, -79, 81, to: new[] { 572 }),
            Ctl("stop_action", "control:stop:84"));
        var p = st.Decide(rows, F(570.4f, -62f, 62f, room: 592, running: "travel:explore:-64,79:-63,79", halt: MoveHalt.Blocked, haltId: "84:gone:-62,62", standing: true), P);
        Program.Check(st.PrevRoom == 600 && p.Index >= 1 && p.Index <= 3 && p.Rule == "M-걸어서새곳" && !p.Nothing && !p.Replan && st.Replans == 0 && p.Why.Contains("'exit:-62,63'은(는) 직전에 머문 방(600)으로 돌아가 포기한 땅 쪽으로만 이어져 건너뜀")
            && !st.Excluded("exit:-62,63", 571f),
            $"MVL1 D3 (B1 #277): the walk back into the room before (M-포기한땅뿐) is passed over for the next walk to new ground of the same look — no stop, nothing said upward: {p.Rule} {(p.Index >= 0 ? rows[p.Index].Key : "none")} replan {p.Replan} '{p.Why}'");
        // the same look with that walk alone: as before (left out until the give-up ends, the run that only stands is stopped)
        var st2 = new MoveRunState(2048716873u);
        st2.Decide(L(X(x.Key, -65, 65, 600, 2, 70, -80, 79)), F(560f, -63f, 63f, room: 600), P);
        st2.NoteEnd(x.Key, 1, "시험: 갈래를 놓음", 561f, P);
        var alone = L(rows[0], rows[4]);
        var p2 = st2.Decide(alone, F(570.4f, -62f, 62f, room: 592, running: "travel:explore:-64,79:-63,79", halt: MoveHalt.Blocked, haltId: "84:gone:-62,62", standing: true), P);
        Program.Check(p2.Rule == "M-탐색멈춤" && st2.Excluded("exit:-62,63", 571f) && st2.BackOnly,
            $"MVL1 D3: with no other walk to new ground the walk back stays M-포기한땅뿐's as before (left out, the standing run stopped): {p2.Rule}");
    }

    static void D4()
    {
        // B2 ex2-corr #340 t=701.9: in room 854 the exit (2,81) is the lowest score (new ground 20 steps, head (6,92))
        var st = new MoveRunState(2280243312u);
        var start = X("travel:area:854:2,81", 2, 81, 854, 1, 20, 6, 92);
        var other = X("travel:area:854:4,84", 4, 84, 854, 4, 0, 0, 0, known: true, to: new[] { 844 });
        var p0 = st.Decide(L(start, other, Ctl("wait", "wait")), F(701.9f, 2.34f, 80.07f, room: 854, seen: 2487), P);
        // #341 t=702.8: the run halted at once in a dead end (the body on (1,81), a corridor): restarts east (2,81) — the way in —
        // and north (1,82), known (MOVE-FORK id=106)
        var rest1 = L(X("travel:restart:107:2,81", 2, 81, 0, 1, 21, 6, 92, entrance: true), X("travel:restart:107:1,82", 1, 82, 0, 1, 0, 0, 0, known: true), Ctl("stop_action", "control:stop:107"));
        var p1 = st.Decide(rest1, F(702.8f, 0.88f, 81.02f, room: 0, running: start.Key, halt: MoveHalt.DeadEnd, haltId: "107:end:1,81", standing: true, seen: 2524), P);
        // #342 t=703.6: north was a dead end too; the one restart left is east (2,81), back into 854 (MOVE-FORK id=107)
        var rest2 = L(X("travel:restart:108:2,81", 2, 81, 0, 1, 21, 6, 92), Ctl("stop_action", "control:stop:108"));
        var p2 = st.Decide(rest2, F(703.6f, 0.88f, 81.02f, room: 0, running: rest1[1].Key, halt: MoveHalt.DeadEnd, haltId: "108:end:1,81", standing: true, seen: 2524), P);
        Program.Check(p0.Index == 0 && p1.Rule == "M-가본출구" && p1.Index == 1 && st.Excluded("exit:2,81", 703.6f) && p2.Index == 0 && (p2.Rule == "M-걸어서새곳" || p2.Rule == "M-갈래유지") && !p2.Replan && !p2.Nothing,
            $"MVL1 D4 (B2 #340~#342): the dead end gone into from room 854 through (2,81) does not hold the corridor's way back out through the same gate — it is walked (was M-탐색멈춤 and 62 s of M-할일없음): {p1.Rule} → {p2.Rule} {(p2.Index >= 0 ? rest2[p2.Index].Key : "none")} replan {p2.Replan}");
        // back in 854 (t=705): the dead end stays left out from the room's side; the other exit is taken
        var p3 = st.Decide(L(X("travel:area:854:2,81", 2, 81, 854, 1, 20, 6, 92), X("travel:area:854:4,84", 4, 84, 854, 4, 30, 20, 100)), F(705f, 2.3f, 80.1f, room: 854, seen: 2530), P);
        Program.Check(p3.Index == 1, "MVL1 D4: from room 854 the exit into the dead end stays left out (120 s) — the other exit: " + p3.Rule + " " + p3.Index);
        // the rows the gather-like tests make (MoveRow, no side) and a dead end recorded on the row itself: left out as before
        var s4 = new MoveRunState(5);
        s4.Decide(L(X("travel:area:854:2,81", 2, 81, 854, 1, 20, 6, 92)), F(0f, 2f, 80f, room: 854), P);
        s4.Decide(L(X("travel:restart:107:1,82", 1, 82, 0, 1, 0, 0, 0, known: true)), F(1f, 1f, 81f, room: 0, running: "travel:area:854:2,81", halt: MoveHalt.DeadEnd, haltId: "107:end:1,81", standing: true), P);
        var plain = new MoveRow { Kind = "explore", Key = "travel:restart:108:2,81", ExKey = "exit:2,81", X = 2, Y = 81, GateSteps = 1, Path = 21, FX = 6, FY = 92, HasFrontier = true, ExitMark = AIExploreJudge.ExitNew, Visits = 0 };
        var deadOwn = X("travel:restart:108:2,81", 2, 81, 0, 1, 21, 6, 92); deadOwn.DeadEnd = true;
        var p4 = s4.Decide(L(plain, Ctl("wait", "wait")), F(2f, 1f, 81f, room: 0), P);
        var p5 = s4.Decide(L(deadOwn, Ctl("wait", "wait")), F(3f, 1f, 81f, room: 0), P);
        Program.Check(p4.Index != 0 && p5.Index != 0, $"MVL1 D4: a row without a side, or one whose own record says dead end, is not the way back out: {p4.Rule} {p5.Rule}");
    }

    static void D5()
    {
        const int New = AIExploreJudge.ExitNew, Kn = AIExploreJudge.ExitKnown;
        MoveForkRow Exit(int i, string key, int mark, int path, bool entrance = false) => new MoveForkRow { Index = i, Value = "c" + (i + 1), Kind = key.StartsWith("travel:turn:", StringComparison.Ordinal) ? "travel_turn" : "explore", Key = key, ExitMark = mark, Path = path, GateSteps = 1, Entrance = entrance, Visits = 0,
            Text = mark == New ? $"출구 — 걸어서 갈 수 있는 새 곳 — 안 본 영역까지 경로 {path}칸." : "출구 — 가 본 곳으로 돌아감 — 이 길로 걸어서 닿는 새 곳은 없음." };
        MoveForkRow Dig(int i, string key, int walls, int steps) => new MoveForkRow { Index = i, Value = "c" + (i + 1), Kind = "dig", Key = key, DigMark = AIExploreJudge.DigNew, Text = $"벽을 파서 새 곳으로 나아가기 — 북쪽 벽 {walls}칸 뒤 안 본 영역으로 이어지는 땅, 여기서 {steps}칸." };
        MoveForkRow Ctl(int i, string kind, string key) => new MoveForkRow { Index = i, Value = "c" + (i + 1), Kind = kind, Key = key, Text = kind };
        var facts = new MoveForkFacts { Hp = 69, MaxHp = 121, Hunger = 48 };
        // digin (B2 #31 t=199.0, rule M-최소유지): the turn to new ground, the dig — and the run's continue
        var log = new MoveForkLog();
        var rows = new List<MoveForkRow> { Ctl(0, "continue", "travel:restart:6:-64,51"), Exit(2, "travel:turn:7:498#7#13:-63,63", New, 46), Dig(3, "dig:-64,82", 3, 24), Ctl(4, "stop_action", "control:stop:7") };
        var made = log.Moments(rows, new MoveForkLook { Now = 199f, ReqId = 31, TravelMoving = true, ByScript = true, Rule = "M-최소유지" }, facts, 1);
        var d = log.Pick(31, 0, false, "continue", "travel:restart:6:-64,51", "M-최소유지", "script").FirstOrDefault(f => f.Kind == "digin");
        Program.Check(made.Any(f => f.Kind == "digin") && d != null && d.PickedText == "3" && d.Line.Contains(" | 3:c1 [continue travel:restart:6:-64,51] continue]"),
            "MVL1 D5 (B2 #31): a digin pick of the running exploration's continue is its own option (last) — was picked=-: " + (d?.Line ?? "none"));
        // halt (B2 #165 t=392.9, DeadEnd, rule M-파서새곳): the restarts, then the dig and the stop
        var log2 = new MoveForkLog();
        var rows2 = new List<MoveForkRow> { Exit(3, "travel:restart:64:4,-60", New, 37, entrance: true), Exit(5, "travel:restart:64:4,-62", Kn, -1), Dig(6, "dig:9,-51", 2, 12), Ctl(7, "stop_action", "control:stop:64") };
        log2.Moments(rows2, new MoveForkLook { Now = 392.9f, ReqId = 165, HaltId = "64:end:4,-61", HaltWhy = "DeadEnd", ByScript = true, Rule = "M-파서새곳" }, facts, 1);
        var h = log2.Pick(165, 6, false, "dig", "dig:9,-51", "M-파서새곳", "script").FirstOrDefault(f => f.Kind == "halt");
        Program.Check(h != null && h.PickedText == "3" && h.Line.Contains(" | 3:c7 [dig dig:9,-51] ") && h.Line.Contains(" | 4:c8 [stop_action control:stop:64] stop_action]") && h.Line.Contains("1:c4 [explore travel:restart:64:4,-60]"),
            "MVL1 D5 (B2 #165): a dig picked at a halt is one of the halt's options (after the restarts; the stop last) — was picked=-: " + (h?.Line ?? "none"));
        // known: the continue too; eat stays outside (picked=-)
        var log3 = new MoveForkLog();
        var rows3 = new List<MoveForkRow> { Exit(0, "travel:turn:9:910#9#5:74,52", Kn, -1), Ctl(1, "continue", "travel:restart:8:70,38"), Ctl(2, "eat", "eat:Mushroom") };
        log3.Moments(rows3, new MoveForkLook { Now = 745f, ReqId = 392, ByScript = true, Rule = "M-가본출구", Room = 910 }, facts, 1);
        var k = log3.Pick(392, 1, false, "continue", "travel:restart:8:70,38", "M-탐험계속", "script").FirstOrDefault(f => f.Kind == "known");
        var log4 = new MoveForkLog();
        log4.Moments(rows3, new MoveForkLook { Now = 745f, ReqId = 393, ByScript = true, Rule = "M-가본출구", Room = 910 }, facts, 1);
        var ke = log4.Pick(393, 2, false, "eat", "eat:Mushroom", "R3-체력낮아먹음", "script").FirstOrDefault(f => f.Kind == "known");
        Program.Check(k != null && k.PickedText == "2" && ke != null && ke.PickedText == "-", $"MVL1 D5: known lists the continue (picked {k?.PickedText}); eating, outside the exploration's ways, stays '-' ({ke?.PickedText})");
    }

    static void D1()
    {
        // B1 ex2-a t=514.6: crossing 467 from its contact gate (-27,64) to (-25,68), the walk stepped on (-26,64) of 447 0.3 s
        // later, 1 cell from the last cell in 467 (B2 ex2-a 519.5, ex2-corr 680.1 the same cells; B2 ex3-far 463.0: crossing 5 from
        // (42,-32) to (39,-29), (42,-31) of room 2) — a corner of the room beside, no new visit
        bool b1 = AITravelRules.CrossDip(true, false, 0.3f, 1), ex3 = AITravelRules.CrossDip(true, false, 0.1f, 1);
        // the exit crossed to leads into the room stepped on (447's contact gate (-27,64) is a cell of 467: #227 → 514.4 a visit),
        // later, deeper, not crossing, never in the room crossed: a visit as before
        bool into = AITravelRules.CrossDip(true, true, 0.3f, 1), late = AITravelRules.CrossDip(true, false, 2.1f, 1), deep = AITravelRules.CrossDip(true, false, 0.3f, 3),
            notCross = AITravelRules.CrossDip(false, false, 0.3f, 1), never = AITravelRules.CrossDip(true, false, -1f, 1);
        Program.Check(b1 && ex3 && !into && !late && !deep && !notCross && !never,
            "MVL1 D1 (B1 #228~#233): crossing a room to an exit, a step on a cell of the room beside within 2 s and 2 cells of the room crossed is not a new visit (no new question) — unless the exit leads into it, later, deeper, or not crossing");
        string t = NoProgressTests.Src("AITravel.cs");
        int iDip = t.IndexOf("if (entering && id != _visitArea && _mode == Mode.Cross && _crossing != null && AIBrain.MoveRulesWalk", StringComparison.Ordinal);
        Program.Check(iDip > 0 && iDip < t.IndexOf("bounce = AITravelRules.BounceBack(", StringComparison.Ordinal) && t.Contains("&& AITravelRules.CrossDip(true, CrossLeadsInto(map, area), _visitAt < 0f ? -1f : now - _visitAt, AIAreaRules.Dist(here, _visitCell)))")
            && t.Contains("if (area != null && id == _visitArea) _visitAt = now;") && System.Text.RegularExpressions.Regex.Matches(t, "cross-dip-ignored").Count == 1,
            "MVL1 D1 wiring: asked before the bounce test, only while crossing and behind MoveRulesWalk (MoveScriptInCharge without movecommon.on: off = as before), one line per cell (cross-dip-ignored)");
    }

    static void D3b()
    {
        // B1 ex2-corr #396 t=750.8: the run stood for the exit answer of room 910 and every asked exit was left out — the run is
        // stopped and nothing is said upward at the stop (검수 4 K2); the next look (#397, no run, the start rows of 910) says it
        var st = new MoveRunState(1858419988u);
        var x = X("travel:area:909:75,51", 75, 51, 909, 1, 78, 59, 98);
        st.Decide(L(x), F(748f, 75f, 51f, room: 909), P);
        st.Leave("exit:75,53", 100f, "시험", 749f); st.Leave("exit:74,52", 100f, "시험", 749f);
        var turns = L(X("travel:turn:124:910#124#7:75,53", 75, 53, 910, 1, 76, 59, 98), X("travel:turn:124:910#124#7:74,52", 74, 52, 910, 1, 0, 0, 0, known: true), Ctl("stop_action", "control:stop:124"));
        foreach (var r in turns) r.Kind = r.Kind == "explore" ? "travel_turn" : r.Kind;
        var p = st.Decide(turns, F(750.8f, 75f, 52f, room: 910, running: x.Key, standing: true), P);
        var starts = L(X("travel:area:910:75,53", 75, 53, 910, 1, 76, 59, 98), X("travel:area:910:74,52", 74, 52, 910, 1, 0, 0, 0, known: true), Ctl("wait", "wait"));
        var n = st.Decide(starts, F(751.5f, 75f, 52f, room: 910), P);
        Program.Check(p.Rule == "M-탐색멈춤" && !p.Nothing && !p.Replan && st.Replans == 1 && n.Nothing && n.Replan && n.Index != 0,
            $"MVL1 D3 (B1 #396 → #397): the standing run is stopped without a word upward; the next look on the start rows says it: {p.Rule} replan {p.Replan} → {n.Rule} replan {n.Replan}");
    }

    // 검수 review-fix1.md 3절 D3 (가) 위험 (fix-risk12.md): the look that passes over the walk back (M-포기한땅뿐) must not
    // run the head's pick (WalkNewPick: it sets, moves and lets go the head, counts its turns, empties the let-go note) once
    // for the caught exit and again for the others — 'the score as before, without it' is one pick among the others
    static void R1()
    {
        // a head held at (-70,79) in room 592; the ground (-80,79) near it was given up (a failed run from room 600). Two walks
        // to new ground: A (-61,74) back into 600, its ground (-73,79) 3 from the head and 7 from the given-up ground, the
        // head's shortest way — caught; B (-50,74) into 571, its ground (-64,79) 6 from the head (the same ground)
        var st = new MoveRunState(2048716873u);
        var g = X("travel:area:600:-62,79", -62, 79, 600, 1, 18, -80, 79);
        st.Decide(L(g), F(100f, -60f, 79f, room: 600), P);
        st.NoteEnd(g.Key, 1, "시험: 갈래를 놓음", 101f, P);
        var y = X("travel:area:592:-60,72", -60, 72, 592, 1, 15, -70, 79, to: new[] { 571 });
        var p0 = st.Decide(L(y), F(110f, -55f, 70f, room: 592), P);
        string dropWhy = st.HeadDropWhy;
        var rows = L(
            X("travel:area:592:-61,74", -61, 74, 592, 1, 14, -73, 79, to: new[] { 600 }),
            X("travel:area:592:-50,74", -50, 74, 592, 6, 20, -64, 79, to: new[] { 571 }),
            Ctl("wait", "wait"));
        var p = st.Decide(rows, F(113f, -60f, 73f, room: 592), P);
        Program.Check(p0.Rule == "M-걸어서새곳" && st.PrevRoom == 600 && p.Index == 1 && p.Rule == "M-갈래유지" && st.HeadOn && st.HeadDropWhy == dropWhy && st.HeadTurns == 1
            && p.Why.Contains("'exit:-61,74'은(는) 직전에 머문 방(600)으로 돌아가 포기한 땅 쪽으로만 이어져 건너뜀") && !st.Excluded("exit:-61,74", 114f),
            $"MVL1 R1 (D3 가): with a head held and the walk back its shortest way, the other walk to its ground keeps the head — not let go in the same look by a second pick: {p.Rule} {(p.Index >= 0 ? rows[p.Index].Key : "none")} head {st.HeadOn} ({st.HeadX:F0},{st.HeadY:F0}) turns {st.HeadTurns} drop '{st.HeadDropWhy}' '{p.Why}'");
        // without a head (B1 #277 as in D3): the let-go note of the failed run is said on the pick that is walked
        var s2 = new MoveRunState(2048716873u);
        var x = X("travel:area:600:-65,65", -65, 65, 600, 2, 70, -80, 79);
        s2.Decide(L(x), F(560f, -63f, 63f, room: 600), P);
        s2.NoteEnd(x.Key, 1, "시험: 갈래를 놓음", 561f, P);
        var rows2 = L(
            X("travel:restart:84:-62,63", -62, 63, 592, 1, 45, -79, 77, visits: 1, to: new[] { 600 }),
            X("travel:restart:84:-64,61", -64, 61, 592, 3, 51, -78, 78, visits: 1, to: new[] { 587 }),
            Ctl("stop_action", "control:stop:84"));
        var q = s2.Decide(rows2, F(570.4f, -62f, 62f, room: 592, running: "travel:explore:-64,79:-63,79", halt: MoveHalt.Blocked, haltId: "84:gone:-62,62", standing: true), P);
        Program.Check(q.Index == 1 && q.Why.Contains("[앞 갈래: 탐험이 실패함: 시험: 갈래를 놓음]"),
            $"MVL1 R1 (D3 가): the note of the head let go before ('[앞 갈래: …]') stays on the pick walked after the walk back is passed over: '{q.Why}'");
        // the pick itself gives the head's ground up (HeadMaxSeconds) and so catches the walk it scored first: the next walk not
        // caught is walked in the same look, without a second pick
        var s3 = new MoveRunState(2048716873u);
        s3.Decide(L(Ctl("wait", "wait")), F(100f, -60f, 79f, room: 600), P);
        s3.Decide(L(X("travel:area:592:-60,72", -60, 72, 592, 1, 15, -70, 79, to: new[] { 571 })), F(110f, -55f, 70f, room: 592), P);
        var rows3 = L(
            X("travel:area:592:-61,74", -61, 74, 592, 1, 14, -72, 80, to: new[] { 600 }),
            X("travel:area:592:-50,74", -50, 74, 592, 6, 20, -66, 80, to: new[] { 571 }),
            Ctl("wait", "wait"));
        var r3 = s3.Decide(rows3, F(175f, -60f, 73f, room: 592), P);
        Program.Check(r3.Index == 1 && r3.Rule == "M-걸어서새곳" && !s3.HeadOn && r3.Why.Contains("'exit:-61,74'은(는) 직전에 머문 방(600)으로 돌아가 포기한 땅 쪽으로만 이어져 건너뜀") && !s3.Excluded("exit:-61,74", 176f),
            $"MVL1 R1 (D3 가): a walk caught by the pick's own give-up (the head held too long) is passed over for the next walk in the same look: {r3.Rule} {(r3.Index >= 0 ? rows3[r3.Index].Key : "none")} head {s3.HeadOn} '{r3.Why}'");
    }

    // 검수 review-fix1.md 3절 D3 (나) 위험 (fix-risk12.md): the stop of a run that only stands says nothing upward and the next
    // look on the start rows says it — unless that look opens a new run (a known exit) that stands again. Looped stop → new run
    // → stop: is it said upward in the end, and how soon (0.7 s a look as B1 #396 → #397; the reviewer's mark: 10 s)
    static void R2()
    {
        // (a) one room 910: its walk to new ground left out (300 s, not 'resting'), one known exit (74,52); the run through it
        // asks the next room's exits, all left out — it stands
        var st = new MoveRunState(1858419988u);
        var x = X("travel:area:909:75,51", 75, 51, 909, 1, 78, 59, 98);
        st.Decide(L(x), F(748f, 75f, 51f, room: 909), P);
        foreach (var k in new[] { "exit:75,53", "exit:76,58", "exit:73,58" }) st.Leave(k, 300f, "시험", 749f);
        var known = X("travel:area:910:74,52", 74, 52, 910, 1, 0, 0, 0, known: true, to: new[] { 911 });
        var starts = L(X("travel:area:910:75,53", 75, 53, 910, 1, 76, 59, 98), known, Ctl("wait", "wait"));
        MoveRunRow T(string k, int gx, int gy) { var r = X(k, gx, gy, 911, 1, 60, 60, 110); r.Kind = "travel_turn"; return r; }
        var turns = L(T("travel:turn:130:911#130#1:76,58", 76, 58), T("travel:turn:130:911#130#1:73,58", 73, 58), Ctl("stop_action", "control:stop:130"));
        float t = 750f, first = -1f, said = -1f; var seq = new List<string>();
        for (int i = 0; i < 12 && said < 0; i++)
        {
            bool stand = i % 2 == 1;
            var p = stand ? st.Decide(turns, F(t, 74f, 55f, room: 910, running: known.Key, standing: true), P) : st.Decide(starts, F(t, 75f, 52f, room: 910), P);
            seq.Add(p.Rule + (p.Replan ? "!" : ""));
            if (stand && p.Rule == "M-탐색멈춤" && first < 0) first = t;
            if (p.Replan) said = t;
            t += 0.7f;
        }
        Program.Check(first > 0 && said > 0 && said - first <= 10f && st.Replans == 1,
            $"MVL1 R2 (D3 나) one room: stop → a known exit → stand → stop … is said upward in the end, within 10 s of the first stop ({(said > 0 ? (said - first).ToString("F1") + " s" : "never")}): {string.Join(" ", seq)}");
        // (b) two rooms 910 · 930 twenty tiles apart (no wander watch: farther than MoveTiles), each with a known exit into the
        // other and its walk to new ground left out; each run stands at the next room's asked exits. New cells are seen on the
        // first two walks (the known-exit count starts over), none after — 4 s a look
        var s2 = new MoveRunState(1858419988u);
        s2.Decide(L(x), F(748f, 75f, 51f, room: 909), P);
        foreach (var k in new[] { "exit:75,53", "exit:95,53", "exit:76,58", "exit:96,58" }) s2.Leave(k, 600f, "시험", 749f);
        var kA = X("travel:area:910:74,52", 74, 52, 910, 1, 0, 0, 0, known: true, to: new[] { 930 });
        var kB = X("travel:area:930:94,52", 94, 52, 930, 1, 0, 0, 0, known: true, to: new[] { 910 });
        var stA = L(X("travel:area:910:75,53", 75, 53, 910, 1, 76, 59, 98), kA, Ctl("wait", "wait"));
        var stB = L(X("travel:area:930:95,53", 95, 53, 930, 1, 76, 79, 98), kB, Ctl("wait", "wait"));
        var tuA = L(T("travel:turn:140:930#140#1:96,58", 96, 58), Ctl("stop_action", "control:stop:140"));   // standing in 930, asked its exits
        var tuB = L(T("travel:turn:141:910#141#1:76,58", 76, 58), Ctl("stop_action", "control:stop:141"));   // standing in 910
        t = 750f; first = -1f; said = -1f; seq.Clear(); int seen = 3470, cyc = 0;
        for (int i = 0; i < 24 && said < 0; i++)
        {
            bool inA = cyc % 2 == 0, stand = i % 2 == 1;
            MoveRunPick p;
            if (!stand) p = s2.Decide(inA ? stA : stB, F(t, inA ? 75f : 95f, 52f, room: inA ? 910 : 930, seen: seen), P);
            else
            {
                if (cyc < 2) seen += 5;
                p = s2.Decide(inA ? tuA : tuB, F(t, inA ? 95f : 75f, 55f, room: inA ? 930 : 910, running: (inA ? kA : kB).Key, standing: true, seen: seen), P);
                cyc++;
            }
            seq.Add(p.Rule + (p.Replan ? "!" : ""));
            if (stand && p.Rule == "M-탐색멈춤" && first < 0) first = t;
            if (p.Replan) said = t;
            t += 4f;
        }
        Program.Check(first > 0 && said > 0 && s2.Replans == 1,
            $"MVL1 R2 (D3 나) two rooms: stop → the known exit into the other room → stand → stop … is said upward in the end ({(said > 0 ? (said - first).ToString("F0") + " s after the first stop" : "never")}): {string.Join(" ", seq)}");
        // (c) the same two rooms, each with a walk to new ground (not a known exit: no known-exit count) through the other room,
        // whose asked exits are all left out — no new cells, 4 s a look
        var s3 = new MoveRunState(1858419988u);
        s3.Decide(L(x), F(748f, 75f, 51f, room: 909), P);
        foreach (var k in new[] { "exit:76,58", "exit:96,58" }) s3.Leave(k, 600f, "시험", 749f);
        var wA = L(X("travel:area:910:76,52", 76, 52, 910, 1, 40, 100, 70, to: new[] { 930 }), Ctl("wait", "wait"));
        var wB = L(X("travel:area:930:94,52", 94, 52, 930, 1, 40, 70, 70, to: new[] { 910 }), Ctl("wait", "wait"));
        t = 750f; first = -1f; said = -1f; seq.Clear(); cyc = 0;
        for (int i = 0; i < 60 && said < 0; i++)
        {
            bool inA = cyc % 2 == 0, stand = i % 2 == 1;
            MoveRunPick p;
            if (!stand) p = s3.Decide(inA ? wA : wB, F(t, inA ? 75f : 95f, 52f, room: inA ? 910 : 930), P);
            else { p = s3.Decide(inA ? tuA : tuB, F(t, inA ? 95f : 75f, 55f, room: inA ? 930 : 910, running: (inA ? wA : wB)[0].Key, standing: true), P); cyc++; }
            seq.Add(p.Rule + (p.Replan ? "!" : ""));
            if (stand && p.Rule == "M-탐색멈춤" && first < 0) first = t;
            if (p.Replan) said = t;
            t += 4f;
        }
        Program.Check(first > 0 && said > 0 && s3.Replans == 1,
            $"MVL1 R2 (D3 나) two rooms, walks to new ground: stop → the walk through the other room → stand → stop … is said upward in the end ({(said > 0 ? (said - first).ToString("F0") + " s after the first stop" : "never")}): {string.Join(" ", seq)}");
    }
    // 이동탐험 실기 2 점검표 44 (live-result-2.md 6-3, fix-stopgap.md): B3 ex2-a t=445.3~580.2 — M-탐색멈춤 five times in rooms
    // 0 · 240 with no request upward for 134.9 s (new cells kept coming a little, so no count ran out). 검수 review-risk12 (2):
    // R2 (b) grows with the look gap (DT × 9), (c) falls back on GlobalStallSeconds (~140 s) from DT 6. Now a chain of stops
    // (each within StopChainLinkSeconds of the last, none said upward since its first) is said upward once it lasts
    // StopChainSeconds (60 s): the first stop to the request is at most 60 s + one look gap, whatever the gap and the rooms
    static void SG()
    {
        foreach (float dt in new[] { 2f, 6f, 10f, 20f })
        {
            var (first, said, seq, n) = TwoRoomsKnown(dt);
            Program.Check(first > 0 && said > 0 && said - first <= 60f + dt + 0.01f && n == 1,
                $"MVL1 SG R2 (b) two rooms, known exits, a look every {dt:F0} s: said upward within 60 s + one look of the first stop ({(said > 0 ? (said - first).ToString("F0") + " s" : "never")}, replans {n}): {string.Join(" ", seq)}");
        }
        foreach (float dt in new[] { 6f, 8f, 12f, 20f })
        {
            var (first, said, seq, n) = TwoRoomsWalk(dt);
            Program.Check(first > 0 && said > 0 && said - first <= 60f + dt + 0.01f && n == 1,
                $"MVL1 SG R2 (c) two rooms, walks to new ground, a look every {dt:F0} s (> 5 s: the head's second let-go is out of HeadAgainSeconds): said upward within 60 s + one look of the first stop ({(said > 0 ? (said - first).ToString("F0") + " s" : "never")}, replans {n}): {string.Join(" ", seq)}");
        }
        // B3 ex2-a as it ran: room 240 and the corridor beside it (room 0), five stops at 445.3 496.5 528.3 543.7 579.6, a walk to
        // new ground and its run between them, a few new cells on every walk, the scene ends at 585.6 (its goal cleared: no look
        // there). combat: the two fights of the log inside the chain (COMBAT MODE #11 476.9~489.6, #12 554.5~558.4 — no script
        // look, Away() every frame: 검수 review-stopgap 1). sceneAsk: the scene's own request at 435.8 (#307, M-기다림) — then
        // the chain's request waits for ReplanGapSeconds (120 s: from 555.8 on), and with the second fight for its end (558.4)
        var stops = new[] { 445.3f, 496.5f, 528.3f, 543.7f, 579.6f };
        foreach (bool combat in new[] { false, true })
        foreach (bool sceneAsk in new[] { false, true })
        {
            var st = new MoveRunState(3736177680u);
            var seq = new List<string>(); var asked = new List<(float t, string why)>();
            int seen = 3400;
            bool InCombat(float u) => combat && (u >= 476.9f && u <= 489.6f || u >= 554.5f && u <= 558.4f);
            void Look(List<MoveRow> rows, MoveRunFacts f)
            {
                var p = st.Decide(rows, f, P);
                seq.Add($"{f.Now:F1}:{p.Rule}{(p.Replan ? "!" : "")}");
                if (p.Replan) asked.Add((f.Now, p.ReplanReason));
            }
            if (sceneAsk) Look(L(Ctl("wait", "wait")), F(435.8f, -63f, -10f, room: 240, seen: seen));
            float t = 436.5f;
            for (int k = 0; k < stops.Length; k++)
            {
                bool inRoom = k % 2 == 0;   // 240 → the corridor → 240 …
                int room = inRoom ? 240 : 0, gx = inRoom ? -73 : -84, gy = inRoom ? -1 : -10;
                var walk = X($"travel:area:{(inRoom ? 240 : 862)}:{gx},{gy}", gx, gy, room, 2, 38, inRoom ? -95 : -60, inRoom ? 4 : -25, to: new[] { inRoom ? 862 : 240 });
                Look(L(walk, Ctl("wait", "wait")), F(t, inRoom ? -69f : -80f, inRoom ? -1f : -12f, room: room, seen: seen));
                // the run walks and sees a little (M-최소유지 / M-탐험계속), a look every 3 s, until it stands at its asked exits
                float x = inRoom ? -69f : -80f;
                for (float u = t + 3f; u < stops[k] - 0.5f; u += 3f)
                {
                    seen += 2; x += inRoom ? -1f : 1f;
                    if (InCombat(u)) { st.Away(); seq.Add($"{u:F1}:COMBAT"); continue; }
                    Look(L(Ctl("continue", walk.Key), Ctl("stop_action", "control:stop:" + k)), F(u, x, -5f, room: 0, running: walk.Key, seen: seen));
                }
                var turn = X($"travel:turn:{k}:239#{k}#1:-84,-1", -84, -1, 239, 1, 63, -100, 0); turn.Kind = "travel_turn";
                st.Leave(turn.ExKey, 600f, "시험: 물은 출구 모두 빠짐", stops[k] - 0.1f);
                Look(L(turn, Ctl("stop_action", "control:stop:" + k)), F(stops[k], x, -5f, room: inRoom ? 0 : 240, running: walk.Key, standing: true, seen: seen));
                t = stops[k] + 0.5f;
            }
            int nStop = seq.Count(s => s.Contains("M-탐색멈춤"));
            var chainAsk = asked.Where(a => a.t > 440f).ToList();
            float from = sceneAsk ? (combat ? 558.4f : 555.8f) : 505.3f;
            bool when = chainAsk.Count == 1 && chainAsk[0].t >= from && chainAsk[0].t <= from + 3.1f;
            Program.Check(nStop == 5 && when && chainAsk[0].why.Contains("서서 기다리기만 하는 탐색을") && chainAsk[0].why.Contains("위쪽 알림 없이"),
                $"MVL1 SG B3 ex2-a{(combat ? " with its two fights (476.9~489.6, 554.5~558.4)" : " without fights")}{(sceneAsk ? " and the scene's request at 435.8" : "")}: five stops in 240 and the corridor, new cells all along — the chain is said upward once before the scene ends, at the first look from {from:F1}{(sceneAsk ? combat ? " (the 120 s gap, then the fight's end)" : " (the 120 s gap)" : " (60 s after the first stop)")}: stops {nStop}, asked [{string.Join(", ", asked.Select(a => a.t.ToString("F1")))}] '{(chainAsk.Count > 0 ? chainAsk[0].why : "")}' — {string.Join(" ", seq.Where(s => !s.Contains("M-탐험계속") && !s.Contains("M-최소유지")))}");
        }
    }

    // R2 (b) with the look gap dt: two rooms 910 · 930, each with a known exit into the other and its walk to new ground left
    // out; each run stands at the next room's asked exits; new cells on the first two walks, none after
    static (float first, float said, List<string> seq, int replans) TwoRoomsKnown(float dt)
    {
        var x = X("travel:area:909:75,51", 75, 51, 909, 1, 78, 59, 98);
        MoveRunRow T(string k, int gx, int gy) { var r = X(k, gx, gy, 911, 1, 60, 60, 110); r.Kind = "travel_turn"; return r; }
        var s2 = new MoveRunState(1858419988u);
        s2.Decide(L(x), F(748f, 75f, 51f, room: 909), P);
        foreach (var k in new[] { "exit:75,53", "exit:95,53", "exit:76,58", "exit:96,58" }) s2.Leave(k, 900f, "시험", 749f);
        var kA = X("travel:area:910:74,52", 74, 52, 910, 1, 0, 0, 0, known: true, to: new[] { 930 });
        var kB = X("travel:area:930:94,52", 94, 52, 930, 1, 0, 0, 0, known: true, to: new[] { 910 });
        var stA = L(X("travel:area:910:75,53", 75, 53, 910, 1, 76, 59, 98), kA, Ctl("wait", "wait"));
        var stB = L(X("travel:area:930:95,53", 95, 53, 930, 1, 76, 79, 98), kB, Ctl("wait", "wait"));
        var tuA = L(T("travel:turn:140:930#140#1:96,58", 96, 58), Ctl("stop_action", "control:stop:140"));
        var tuB = L(T("travel:turn:141:910#141#1:76,58", 76, 58), Ctl("stop_action", "control:stop:141"));
        float t = 750f, first = -1f, said = -1f; var seq = new List<string>(); int seen = 3470, cyc = 0;
        for (int i = 0; i < 80 && said < 0; i++)
        {
            bool inA = cyc % 2 == 0, stand = i % 2 == 1;
            MoveRunPick p;
            if (!stand) p = s2.Decide(inA ? stA : stB, F(t, inA ? 75f : 95f, 52f, room: inA ? 910 : 930, seen: seen), P);
            else
            {
                if (cyc < 2) seen += 5;
                p = s2.Decide(inA ? tuA : tuB, F(t, inA ? 95f : 75f, 55f, room: inA ? 930 : 910, running: (inA ? kA : kB).Key, standing: true, seen: seen), P);
                cyc++;
            }
            seq.Add(p.Rule + (p.Replan ? "!" : ""));
            if (stand && p.Rule == "M-탐색멈춤" && first < 0) first = t;
            if (p.Replan) said = t;
            t += dt;
        }
        return (first, said, seq, s2.Replans);
    }

    // R2 (c) with the look gap dt: the same two rooms, each with a walk to new ground through the other room, whose asked exits
    // are all left out — no new cells
    static (float first, float said, List<string> seq, int replans) TwoRoomsWalk(float dt)
    {
        var x = X("travel:area:909:75,51", 75, 51, 909, 1, 78, 59, 98);
        MoveRunRow T(string k, int gx, int gy) { var r = X(k, gx, gy, 911, 1, 60, 60, 110); r.Kind = "travel_turn"; return r; }
        var s3 = new MoveRunState(1858419988u);
        s3.Decide(L(x), F(748f, 75f, 51f, room: 909), P);
        foreach (var k in new[] { "exit:76,58", "exit:96,58" }) s3.Leave(k, 900f, "시험", 749f);
        var wA = L(X("travel:area:910:76,52", 76, 52, 910, 1, 40, 100, 70, to: new[] { 930 }), Ctl("wait", "wait"));
        var wB = L(X("travel:area:930:94,52", 94, 52, 930, 1, 40, 70, 70, to: new[] { 910 }), Ctl("wait", "wait"));
        var tuA = L(T("travel:turn:140:930#140#1:96,58", 96, 58), Ctl("stop_action", "control:stop:140"));
        var tuB = L(T("travel:turn:141:910#141#1:76,58", 76, 58), Ctl("stop_action", "control:stop:141"));
        float t = 750f, first = -1f, said = -1f; var seq = new List<string>(); int cyc = 0;
        for (int i = 0; i < 80 && said < 0; i++)
        {
            bool inA = cyc % 2 == 0, stand = i % 2 == 1;
            MoveRunPick p;
            if (!stand) p = s3.Decide(inA ? wA : wB, F(t, inA ? 75f : 95f, 52f, room: inA ? 910 : 930), P);
            else { p = s3.Decide(inA ? tuA : tuB, F(t, inA ? 95f : 75f, 55f, room: inA ? 930 : 910, running: (inA ? wA : wB)[0].Key, standing: true), P); cyc++; }
            seq.Add(p.Rule + (p.Replan ? "!" : ""));
            if (stand && p.Rule == "M-탐색멈춤" && first < 0) first = t;
            if (p.Replan) said = t;
            t += dt;
        }
        return (first, said, seq, s3.Replans);
    }
}
