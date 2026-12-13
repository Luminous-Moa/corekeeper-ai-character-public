// BRS: 버섯 부수기 무진척 (실플레이 2026-11-22, work/2026-11/2026-11-22-버섯-부수기-오류). The live run's values: ChatGPT swung a
// WoodSword at Mushroom (10,1) from (9.05,0.00) 31 s and at Mushroom (28,8) from (27.03,7.07) 22.8 s with health 10→10
// (both on the target's (-1,-1) diagonal cell, d 1.34–1.38); the same sword broke mushrooms from a side cell in 0.5–3.6 s
// ((25,6) from (24.79,7.24), (25,1) from (25.15,2.37), (19,-14) from (18.85,-12.83)). The no-progress step left out
// 'group:Mushroom@28,8' and the next look (#220) took the single 'break:58970' of the same mushroom; the second break ended
// "Mushroom 부숨 · 가방 변화 없음" with its health never taken.
using System;
using System.Collections.Generic;

public static class MushroomBreakTests
{
    public static void Run()
    {
        Stand();
        First();
        Clock();
        Gone();
        Exclusion();
        FailPath();
        Review2();
        Wiring();
    }

    // 1: the diagonal cell is told apart from the side cells of the live run, and the side cell nearest is tried first
    static void Stand()
    {
        Program.Check(AIBreakStand.Diagonal(10f - 9.05f, 1f - 0f) && AIBreakStand.Diagonal(28f - 27.03f, 8f - 7.07f),
            "BRS stand: both live stalls stood on the target's diagonal cell");
        Program.Check(!AIBreakStand.Diagonal(25f - 24.79f, 6f - 7.24f) && !AIBreakStand.Diagonal(25f - 25.15f, 1f - 2.37f) && !AIBreakStand.Diagonal(19f - 18.85f, -14f + 12.83f),
            "BRS stand: the three live breaks stood on a side cell (offset across the facing ≤ 0.21)");
        var sides = AIBreakStand.SideCells(10, 1, 9.05f, 0f, (x, y) => true, new List<(int x, int y)> { (9, 0) });
        Program.Check(sides.Count == 4 && sides[0] == (10, 0) && sides[1] == (9, 1), "BRS stand: from (9.05,0) the side cells of (10,1), nearest first: " + string.Join(" ", sides));
        sides = AIBreakStand.SideCells(10, 1, 9.05f, 0f, (x, y) => !(x == 10 && y == 0), new List<(int x, int y)> { (9, 1) });
        Program.Check(sides.Count == 2 && !sides.Contains((10, 0)) && !sides.Contains((9, 1)), "BRS stand: a cell that cannot be stood on and a tried cell are not offered: " + string.Join(" ", sides));
        Program.Check(AIBreakStand.SideCells(10, 1, 9f, 0f, (x, y) => false, null).Count == 0, "BRS stand: no side cell open: none");
        Program.Check(!AIBreakStand.SideCells(10, 1, 9f, 0f, (x, y) => true, null).Contains((10, 1)), "BRS stand: never the target's own cell");
    }

    // 1b (사용자 결정 2026-11-22): a break that starts on a diagonal cell moves to the nearest side cell before the first swing;
    // no side cell: it swings where it is; on a side cell already: as is
    static void First()
    {
        var sides = AIBreakStand.SideCells(28, 8, 27.03f, 7.07f, (x, y) => true, new List<(int x, int y)> { (27, 7) });
        Program.Check(AIBreakStand.FirstStand(28f - 27.03f, 8f - 7.07f, sides, out var to) && (to == (28, 7) || to == (27, 8)) && to == sides[0],
            $"BRS first: the live (28,8) start on the diagonal (27.03,7.07) moves first to the nearest side cell {to}");
        Program.Check(!AIBreakStand.FirstStand(28f - 27.03f, 8f - 7.07f, new List<(int x, int y)>(), out _), "BRS first: no side cell open: swings where it is");
        Program.Check(!AIBreakStand.FirstStand(25f - 24.79f, 6f - 7.24f, AIBreakStand.SideCells(25, 6, 24.79f, 7.24f, (x, y) => true, null), out _),
            "BRS first: already on a side cell ((25,6) from (24.79,7.24)): as is");
        var c = new AIBreakStand.Clock(10);
        c.Tick(true, 10, true, 0f, 0); c.Tick(true, 10, true, 0.1f, 1); c.Restart();
        Program.Check(c.Restands == 0 && c.Stalled(1f) == 0f && c.Tick(true, 10, true, 1f, 1) == AIBreakStand.Verdict.Swing && c.Tick(true, 10, true, 1.1f, 2) == AIBreakStand.Verdict.Swing && c.Tick(true, 10, true, 3.2f, 6) == AIBreakStand.Verdict.Restand,
            "BRS first: the first move is not counted as a restand; the side cell still gets its 2 s and the MaxRestands moves");
        string b = BagTidyTests.Src("AIBreakSkills.cs");
        int first = b.IndexOf("if (_clock != null && inReach && !_firstChecked && !_walk.HoldsDoor)", StringComparison.Ordinal), swing = b.IndexOf("primary = press, aim = true", StringComparison.Ordinal);
        Program.Check(first > 0 && first < swing && b.Contains("AIBreakStand.FirstStand(tp.x - me.x, tp.z - me.z, SideCells(server, player, me, tp), out var to)") && b.Contains("_clock.Restart();")
            && b.Contains("Facts.Add(AIBreakStand.FirstStandNoneText);"),
            "BRS first wiring: the diagonal check comes before the swing input, walks to the side cell, else swings in place");
    }

    // 2: the no-damage clock — the live stall (health 10 throughout) moves after RestandSeconds, at most MaxRestands times,
    // then fails; a health drop keeps the stand. 검수 1 중2 (a): the clock runs from the first swing that goes out at the
    // stand (the swing counter moved), not from the arrival or the reach (the times are the user's: 2 s, 2 moves, 5 s)
    static void Clock()
    {
        var c = new AIBreakStand.Clock(10);
        Program.Check(c.Tick(true, 10, true, 0f, 7) == AIBreakStand.Verdict.Swing && c.Tick(true, 10, true, 2.8f, 7) == AIBreakStand.Verdict.Swing && c.Stalled(2.8f) == 0f && c.Stands == 0,
            "BRS clock: in reach 2.8 s with no swing out yet (the hand still changing): no clock, no move");
        Program.Check(c.Tick(true, 10, true, 2.9f, 8) == AIBreakStand.Verdict.Swing && c.Stands == 1 && c.Tick(true, 10, true, 4.8f, 11) == AIBreakStand.Verdict.Swing,
            "BRS clock: from the first swing (t 2.9), 1.9 s of swings: goes on");
        Program.Check(c.Tick(true, 10, true, 4.95f, 12) == AIBreakStand.Verdict.Restand, "BRS clock: 2 s of swings with health 10→10: another stand (the live run swung 22.8 / 31 s)");
        c.Moved();
        Program.Check(c.Tick(false, 10, true, 5.5f, 12) == AIBreakStand.Verdict.Swing && c.Stalled(5.5f) == 0f, "BRS clock: walking to the side cell does not count");
        c.Tick(true, 10, true, 6f, 12);
        Program.Check(c.Tick(true, 10, true, 8f, 12) == AIBreakStand.Verdict.Swing, "BRS clock: arrived but the next swing not out yet: the arrival does not start the clock");
        c.Tick(true, 10, true, 8.1f, 13);
        Program.Check(c.Tick(true, 10, true, 10.15f, 17) == AIBreakStand.Verdict.Restand, "BRS clock: the second stand stalls too: once more");
        c.Moved(); c.Tick(true, 10, true, 11f, 17); c.Tick(true, 10, true, 11.2f, 18);
        Program.Check(c.Restands == AIBreakStand.MaxRestands && c.Tick(true, 10, true, 14f, 23) == AIBreakStand.Verdict.Swing, "BRS clock: no third move");
        Program.Check(c.Tick(true, 10, true, 11.25f + AIBreakStand.FailSeconds, 28) == AIBreakStand.Verdict.Fail && c.Stands == 3, "BRS clock: the last stand without a drop for FailSeconds: the break fails (3 stands swung at)");
        var n = new AIBreakStand.Clock(10);
        n.Tick(true, 10, false, 0f, 0); n.Tick(true, 10, false, 0.2f, 1);
        Program.Check(n.Tick(true, 10, false, 3f, 6) == AIBreakStand.Verdict.Swing && n.Tick(true, 10, false, 5.25f, 10) == AIBreakStand.Verdict.Fail,
            "BRS clock: no side cell to go to: swings on, fails FailSeconds after the first swing");
        var d = new AIBreakStand.Clock(200);
        d.Tick(true, 200, true, 0f, 0); d.Tick(true, 200, true, 0.1f, 1); d.Tick(true, 190, true, 1.5f, 3); d.Tick(true, 180, true, 3.0f, 6);
        Program.Check(d.Tick(true, 180, true, 4.0f, 8) == AIBreakStand.Verdict.Swing && d.Damaged && d.Restands == 0, "BRS clock: health dropping keeps the stand (a big object takes many hits)");
        Program.Check(d.Tick(true, 180, true, 5.05f, 10) == AIBreakStand.Verdict.Restand, "BRS clock: the drops stop for RestandSeconds: another stand");
        // 검수 1 중2: the slow first hit of the live run (3.6 s from the start, walking included) — a side cell, one hit
        var slow = new AIBreakStand.Clock(10);
        slow.Tick(true, 10, true, 2.5f, 40); slow.Tick(true, 10, true, 3.0f, 40); slow.Tick(true, 10, true, 3.1f, 41);
        Program.Check(slow.Stalled(3.6f) < AIBreakStand.RestandSeconds && AIBreakStand.WhoseBreak(false, false, false, false, slow.Stalled(3.6f)) == AIBreakStand.Gone.Mine,
            "BRS clock: gone 0.5 s after the first swing (in reach 1.1 s): this body's break, no restand");
    }

    // 3: the end report — gone after 22.8 s of swings that never took its health, bag unchanged, nothing new on the ground:
    // a failure, not "부숨"; 검수 1 중2 (b): a drop left by the target (a full bag) is this body's, one pulled to another is not
    static void Gone()
    {
        Program.Check(AIBreakStand.WhoseBreak(false, false, false, false, 22.8f) == AIBreakStand.Gone.Other, "BRS gone: the live (28,8) end (health 10→10 for 22.8 s, bag 변화 없음, no drop) is not this body's break");
        Program.Check(AIBreakStand.WhoseBreak(false, false, false, false, 0.5f) == AIBreakStand.Gone.Mine, "BRS gone: one hit takes a 10-health mushroom (no drop seen first): its own break");
        Program.Check(AIBreakStand.WhoseBreak(false, false, true, false, 4.5f) == AIBreakStand.Gone.Mine, "BRS gone: a full bag — the drop lies by the target, 4.5 s after the first swing: its own break");
        Program.Check(AIBreakStand.WhoseBreak(false, false, false, true, 0.5f) == AIBreakStand.Gone.Other, "BRS gone: its drop pulled to another player: another's break, however short");
        Program.Check(AIBreakStand.WhoseBreak(true, false, false, false, 22.8f) == AIBreakStand.Gone.Mine && AIBreakStand.WhoseBreak(false, true, false, true, 22.8f) == AIBreakStand.Gone.Mine,
            "BRS gone: a drop of its health seen, or the bag changed: its own break");
        string t = AIBreakStand.GoneNotMineText("Mushroom", 10, 10, 22.8f, false), t2 = AIBreakStand.GoneNotMineText("Mushroom", 10, 10, 0.5f, true);
        Program.Check(t.Contains("체력 10→10") && t.Contains("가방 변화 없음") && !t.Contains("Mushroom 부숨") && AIBreakStand.IsGoneOther(t) && AIBreakStand.IsGoneOther(t2) && !AIBreakStand.IsNoHit(t),
            "BRS gone: the failure says the health was not taken and carries the gone-other words: " + t + " / " + t2);
        string f = AIBreakStand.FailText("Mushroom", 10, 10, 3, 5f);
        Program.Check(f.Contains("3곳") && f.Contains("체력 10→10") && AIBreakStand.IsNoHit(f) && !AIBreakStand.IsGoneOther(f) && AIBreakStand.IsNoHit("선택 묶음 1번째 채집 실패: " + f + ". 완료 대상 1/2"),
            "BRS gone: the fail text names the stands and carries the no-hit words (also inside a group's failure): " + f);
    }

    static GatherRow Break(int index, int x, int y, float dist) => new GatherRow { Kind = "break", Key = "break:" + index, ExKey = "break:" + index, Progress = true, HasPos = true, X = x, Y = y, Dist = dist };
    static GatherFacts F(float now, string running = "", string runObject = "", bool watch = false)
        => new GatherFacts { Now = now, X = 27.03f, Y = 7.07f, Hp = 116, MaxHp = 116, Hunger = 57, RunningKey = running, RunObject = runObject, StallObjects = true, GoalCount = 4, WatchStalled = watch };

    // 4: the no-progress step leaves out the object, not only the group key (#220: 'group:Mushroom@28,8' out, break:58970 taken)
    static void Exclusion()
    {
        Program.Check(GatherScriptState.MemberObjectKey("break:58970:6") == "break:58970" && GatherScriptState.MemberObjectKey("mine:3,4") == "mine:3,4" && GatherScriptState.MemberObjectKey("root:-13,-10") == "root:-13,-10",
            "BRS keys: a group member's key as its single choice's key");
        string gk = "gather:break:36552:6|break:58970:6|break:59848:5";
        Program.Check(string.Join(",", GatherScriptState.ObjectKeys(gk, "group:Mushroom@28,8", "break:58970:6")) == "break:58970", "BRS keys: the member the group works on now only");
        Program.Check(string.Join(",", GatherScriptState.ObjectKeys(gk, "group:Mushroom@28,8", "")) == "break:36552,break:58970,break:59848", "BRS keys: unknown member: every member");
        Program.Check(string.Join(",", GatherScriptState.ObjectKeys("break:58970", "break:58970")) == "break:58970" && GatherScriptState.ObjectKeys("travel:area:1:2,3", "exit:2,3").Count == 0,
            "BRS keys: a single target its own key; an exit no object");

        var P = new GatherScriptParams();
        var rows = new List<GatherRow>
        {
            new GatherRow { Kind = "gather_group", Key = "gather:break:58970:6|break:59848:5", ExKey = "group:Mushroom@28,8", Progress = true, HasPos = true, X = 28, Y = 8, Dist = 1.34f, Group = 2 },
            Break(58970, 28, 8, 1.34f),
            Break(59848, 29, 8, 2.1f),
            Break(49914, 25, 1, 6.4f),
            new GatherRow { Kind = "continue", Key = "continue", ExKey = "continue" },
            new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" },
        };
        var s = new GatherScriptState(82122700);
        var first = s.Decide(rows, F(468f), P);
        Program.Check(first.Index == 0 && s.CommitKey == "group:Mushroom@28,8", $"BRS scene: the group is taken first ({first.Rule} {(first.Index >= 0 ? rows[first.Index].Key : "-")})");
        string runKey = rows[0].Key;
        GatherPick p = first;
        float t = 470.5f;
        for (; t < 468f + P.StallSeconds + 5f; t += 2.5f)
        {
            p = s.Decide(rows, F(t, runKey, "break:58970:6"), P);
            if (p.Why != null && p.Why.Contains("자체 복구")) break;
        }
        string took = p.Index >= 0 ? rows[p.Index].Key : "-";
        Program.Check(p.Why != null && p.Why.Contains("자체 복구 1단계") && p.Why.Contains("group:Mushroom@28,8"), $"BRS scene: the stall step comes ({t - 468f:F1} s): {p.Why}");
        Program.Check(took != "break:58970" && took != runKey, $"BRS scene: the next pick is not the same mushroom's single break (was #220 break:58970): took {took} ({p.Rule})");
        Program.Check(s.Excluded("break:58970", t) && !s.Excluded("break:59848", t), "BRS scene: the mushroom worked on is left out, the group's other member is not");

        // the reverse: a single break stalls — every group holding that mushroom is left out with it
        var s2 = new GatherScriptState(3838803937);
        var rows2 = new List<GatherRow>
        {
            Break(29032, 10, 1, 1.38f),
            new GatherRow { Kind = "gather_group", Key = "gather:break:29032:1|break:29040:1", ExKey = "group:Mushroom@10,1", Progress = true, HasPos = true, X = 10, Y = 1, Dist = 5f, Group = 2 },
            Break(29040, 13, 4, 4.3f),
            new GatherRow { Kind = "continue", Key = "continue", ExKey = "continue" },
            new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" },
        };
        var a = s2.Decide(rows2, F(393.3f), P);
        Program.Check(a.Index == 0, $"BRS scene 2: the near single break is taken ({a.Rule} {(a.Index >= 0 ? rows2[a.Index].Key : "-")})");
        GatherPick q = a; float u = 395.8f;
        for (; u < 393.3f + P.StallSeconds + 5f; u += 2.5f)
        {
            q = s2.Decide(rows2, F(u, "break:29032"), P);
            if (q.Why != null && q.Why.Contains("자체 복구")) break;
        }
        string took2 = q.Index >= 0 ? rows2[q.Index].Key : "-";
        Program.Check(q.Why != null && q.Why.Contains("'break:29032'") && took2 != "break:29032" && took2 != rows2[1].Key, $"BRS scene 2: after the single's stall neither it nor a group holding it is taken: took {took2} ({q.Rule}) {q.Why}");
    }

// 4b (검수 1 중1): the failure path — BreakSkill now fails by itself in about 10 s, long before the 30 s stall step. A
    // no-hit failure of a group's member leaves that mushroom out of the single and every group at once; an ordinary
    // failure counts its tries per object (group → single → group of one mushroom is the same object); someone else's break
    // is no failure.
    static void FailPath()
    {
        var P = new GatherScriptParams();
        List<GatherRow> Rows() => new List<GatherRow>
        {
            new GatherRow { Kind = "gather_group", Key = "gather:break:58970:6|break:59848:5", ExKey = "group:Mushroom@28,8", Progress = true, HasPos = true, X = 28, Y = 8, Dist = 1.34f, Group = 2 },
            Break(58970, 28, 8, 1.34f),
            Break(49914, 25, 1, 6.4f),
            new GatherRow { Kind = "continue", Key = "continue", ExKey = "continue" },
            new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" },
        };
        string gk = "gather:break:58970:6|break:59848:5";
        string Took(GatherPick p, List<GatherRow> r) => p.Index >= 0 ? r[p.Index].Key : "-";

        // no-hit: one failure leaves the object out (single and groups)
        var rows = Rows(); var s = new GatherScriptState(82122700);
        var p0 = s.Decide(rows, F(468f), P);
        s.Decide(rows, F(470.5f, gk, "break:58970:6"), P);
        s.NoteEnd(gk, 1, "선택 묶음 1번째 채집 실패: " + AIBreakStand.FailText("Mushroom", 10, 10, 3, 5f) + ". 완료 대상 0/2", 478f, P);
        var p1 = s.Decide(rows, F(478.5f), P);
        Program.Check(Took(p0, rows) == gk && Took(p1, rows) == "break:49914" && s.Excluded("break:58970", 478.5f),
            $"BRS fail: a no-hit failure of the group's member leaves that mushroom out at once (single and group): first {Took(p0, rows)}, then {Took(p1, rows)} ({p1.Rule})");

        // an ordinary failure: tries per object — group fails, then the same mushroom's next choice fails: out (single and group)
        rows = Rows(); s = new GatherScriptState(82122700);
        s.Decide(rows, F(468f), P);
        s.Decide(rows, F(470.5f, gk, "break:58970:6"), P);
        s.NoteEnd(gk, 1, "선택 묶음 1번째 채집 실패: 다가가기 실패: 길 없음. 완료 대상 0/2", 472f, P);
        var q1 = s.Decide(rows, F(472.5f), P);
        string k1 = Took(q1, rows);
        Program.Check(k1 == gk || k1 == "break:58970", $"BRS fail: after the first ordinary failure the same mushroom may be tried once more (took {k1})");
        if (k1 == gk) s.Decide(rows, F(474f, gk, "break:58970:6"), P);
        s.NoteEnd(k1, 1, k1 == gk ? "선택 묶음 1번째 채집 실패: 다가가기 실패: 길 없음. 완료 대상 0/2" : "다가가기 실패: 길 없음", 476f, P);
        var q2 = s.Decide(rows, F(476.5f), P);
        Program.Check(Took(q2, rows) == "break:49914" && s.Excluded("break:58970", 476.5f),
            $"BRS fail: the second failure of the same mushroom (through {k1}) leaves it out of the single and the group: took {Took(q2, rows)} ({q2.Rule})");

        // someone else broke the single target: no failure, nothing left out
        rows = Rows(); s = new GatherScriptState(5);
        var r0 = s.Decide(new List<GatherRow> { rows[1], rows[2], rows[3], rows[4] }, F(468f), P);
        s.NoteEnd("break:58970", 1, AIBreakStand.GoneNotMineText("Mushroom", 10, 10, 22.8f, false), 490f, P);
        Program.Check(r0.Index == 0 && !s.Excluded("break:58970", 490.5f) && s.FailsInRow == 0, "BRS fail: a target someone else broke is not counted as a failure of the object");
    }

    // 검수 2: 중4 — a side cell the walk could not reach (A) is not taken first again: the other cell of the same distance (B)
    // comes before it; equal distances in a fixed order; A only once more when nothing else is left. 하14 — no swing ever
    // seen: the clock starts 3 s after the reach and the break still ends. 하12 — the drops are watched through the wait.
    static void Review2()
    {
        var all = AIBreakStand.SideCells(10, 1, 9f, 0f, (x, y) => true, new List<(int x, int y)> { (9, 0) });
        Program.Check(all.Count == 4 && all[0] == (9, 1) && all[1] == (10, 0), "BRS r2 order: from the exact diagonal (9,0) the two side cells at 1.0 come in the fixed order (left (9,1), then back (10,0)): " + string.Join(" ", all));
        Program.Check(string.Join(" ", AIBreakStand.SideCells(10, 1, 9f, 0f, (x, y) => true, new List<(int x, int y)> { (9, 0) })) == string.Join(" ", all), "BRS r2 order: the same every time");
        var a = all[0]; var b = all[1];
        var later = new List<(int x, int y)> { a };
        var next = AIBreakStand.SideCells(10, 1, 9f, 0f, (x, y) => true, new List<(int x, int y)> { (9, 0) }, later);
        Program.Check(next[0] == b && next[next.Count - 1] == a, $"BRS r2 A/B: A {a} could not be reached: B {b} is taken next, A last ({string.Join(" ", next)})");
        var onlyA = AIBreakStand.SideCells(10, 1, 9f, 0f, (x, y) => (x, y) == a || (x, y) == b, new List<(int x, int y)> { (9, 0), b }, later);
        Program.Check(onlyA.Count == 1 && onlyA[0] == a && AIBreakStand.UnreachTries == 2, "BRS r2 A/B: B stood at and given up — A (blocked once) is tried once more (하9), not a third time (UnreachTries 2)");
        string bs = BagTidyTests.Src("AIBreakSkills.cs");
        Program.Check(bs.Contains("if (n < AIBreakStand.UnreachTries) _tried.Remove(c);") && bs.Contains("tried, _unreach.Keys);") && bs.Contains("UnreachableStand(); _walk.Stop();"),
            "BRS r2 wiring: a failed walk keeps the cell for later (once), the side cells read it");

        var c = new AIBreakStand.Clock(10);
        Program.Check(c.Tick(true, 10, true, 0f, 5) == AIBreakStand.Verdict.Swing && c.Tick(true, 10, true, 2.9f, 5) == AIBreakStand.Verdict.Swing && c.Stands == 0,
            "BRS r2 no swing: under NoSwingSeconds in reach without a swing seen: no clock yet");
        c.Tick(true, 10, true, 3.0f, 5);
        Program.Check(c.Stands == 1 && c.Tick(true, 10, true, 5.1f, 5) == AIBreakStand.Verdict.Restand, "BRS r2 no swing: the clock starts at 3 s in reach without a swing, the restand comes 2 s later");
        var n = new AIBreakStand.Clock(10);
        n.Tick(true, 10, false, 0f, 0); n.Tick(true, 10, false, 3.0f, 0);
        Program.Check(n.Tick(true, 10, false, 8.1f, 0) == AIBreakStand.Verdict.Fail, "BRS r2 no swing: no side cell and never a swing seen: the break still fails (3 s + 5 s)");
        int look = bs.IndexOf("_dropMineSeen |= dm; _dropOtherSeen |= dot;", StringComparison.Ordinal), wait = bs.IndexOf("if (diff == \"변화 없음\" && now - _goneAt < 3f) return BodyInput.Idle;", StringComparison.Ordinal);
        Program.Check(look > 0 && look < wait && bs.Contains("bool dropMine = _dropMineSeen, dropOther = _dropOtherSeen;"),
            "BRS r2 하12 wiring: the drops are looked at every tick of the pickup wait, a pull to another seen once is kept");
    }

    // 5: the game-side wiring (AIBreakSkills.cs, AIBrain.GatherScript.cs, AIGathering.cs)
    static void Wiring()
    {
        string b = BagTidyTests.Src("AIBreakSkills.cs"), g = BagTidyTests.Src("AIBrain.GatherScript.cs"), gs = BagTidyTests.Src("AIGathering.cs");
        Program.Check(b.Contains("_clock.Tick(inReach, hp, _sides == null || _sides.Count > 0, now, AIMotion.SwingSeq)") && b.Contains("AIBreakStand.Verdict.Restand") && b.Contains("_walk.Start(server, player, _stand, 0.3f, now)"),
            "BRS wiring: BreakSkill runs the no-damage clock and walks to a side cell on Restand");
        Program.Check(b.Contains("return Finish(SkillStatus.Failed, AIBreakStand.FailText(") && b.Contains("AIBreakStand.WhoseBreak(_clock.Damaged, diff != \"변화 없음\", dropMine, dropOther, _goneStalled) == AIBreakStand.Gone.Other"),
            "BRS wiring: no stand left fails; a target gone without its health taken and no bag change fails (not '부숨')");
        Program.Check(b.IndexOf("AIBreakStand.WhoseBreak(", StringComparison.Ordinal) < b.IndexOf("AIDrops.Note((int)_id, _before, after);", StringComparison.Ordinal),
            "BRS wiring: the not-mine end records no drop result");
        Program.Check(g.Contains("f.StallObjects = true; if (cur is AIGatherSkill nowGroup) f.RunObject = nowGroup.NowKey;") && gs.Contains("public string NowKey => _index < _targets.Length ? _targets[_index].Key : \"\";"),
            "BRS wiring: the running group's member goes to the gather script");
        string tu = BagTidyTests.Src("AITunnelSkill.cs"), bw = BagTidyTests.Src("AIBaseWidenSteps.cs");
        Program.Check(gs.Contains("bool goneOther = !success && BreakSkill.GoneOther(_child);") && gs.Contains("if (goneOther) { _skipped++;")
            && tu.Contains("if (c.Status == SkillStatus.Done || BreakSkill.GoneOther(c))") && bw.Contains("if (!ok && !BreakSkill.GoneOther(s)) { Miss("),
            "BRS wiring (검수 1 중2 (c)): a target someone else broke lets the gather group, the tunnel and the base widen go on");
    }
}
