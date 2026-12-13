// MVW — the move rules on the member's failure memory (Core/AIMoveRun.cs with Core/AIWayMemory.cs): a dead end per way out and
// until its ground changes (MVW1), the same memory after the goal changed (MVW2), the named destination never left out (MVW3), the
// 'no known way' noted (MVW4), waiting for what comes back by itself and one clock (MVW5), '잠시 뺀 것' (MVW6), ground given up
// (MVW7), the blind dig's failures (MVW8), the rows not asked (MVW9), time from the handling look (MVW10), a failed walk twice
// (MVW11), SideNone with its head (MVW12), a fled place's deferral (MVW13), the other commits' failures (MVW14), the time-only reasons (MVW15),
// a SideNone exit's ring round the chosen side's last cell (MVW16).
using System;
using System.Collections.Generic;

public static class MoveWayTests
{
    static readonly MoveRunParams P = MoveRunParams.Default;
    static void Check(bool ok, string what) => Program.Check(ok, "MVW " + what);

    // a walking exit: its gate, the way out (dir), new ground through it (or a known exit)
    static MoveRunRow Ex(int gx, int gy, int dir, string head = "travel:area:1:", bool known = false, int fx = 0, int fy = 30, int[] to = null)
    {
        var r = new MoveRunRow { Kind = "explore", Key = head + gx + "," + gy, ExKey = "exit:" + gx + "," + gy, Dist = 3, X = gx, Y = gy, GateSteps = 3, Path = 20,
            ExitMark = known ? AIExploreJudge.ExitKnown : AIExploreJudge.ExitNew, Mouth = new[] { (gx, gy, dir) }, ToRooms = to };
        if (!known) { r.FX = fx; r.FY = fy; r.HasFrontier = true; }
        return r;
    }
    static MoveRunRow Ctl(string kind, string key = null) => new MoveRunRow { Kind = kind, Key = key ?? kind, ExKey = key ?? kind };
    static MoveRunFacts F(float now, AIWayMemory way, IWayNow me, float x = 0f, float y = 0f, string running = "", bool standing = false, int room = 1, int seen = 100)
        => new MoveRunFacts { Now = now, X = x, Y = y, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = seen, RunningKey = running, Standing = standing, Room = room, Way = way, WayNow = me };
    static List<MoveRow> L(params MoveRow[] r) => new List<MoveRow>(r);
    static WalkEnd Halt(MoveHalt h, string run, float t, (int x, int y, int dir)[] mouth = null, (int x, int y)[] corridor = null, (int x, int y) at = default)
        => new WalkEnd { Status = WalkEndStatus.Halted, Halt = h, HaltId = run + ":" + h + ":" + t, RunKey = run, Time = t, At = at, Mouth = mouth, Corridor = corridor };
    static WalkEnd Fail(string run, string reason = "길 없음") => new WalkEnd { RunKey = run, ChoiceKey = run, Status = WalkEndStatus.Failed, Reason = reason, FailKey = reason };
    static void EndViaEntrance(MoveRunState st, AIWayMemory m, IWayNow me, WalkEnd e, float now, int act)
    {
        (int x, int y, string key)? dest = st.TryGetDestInfo(e.RunKey, out int dx, out int dy, out string dk) ? (dx, dy, dk) : ((int x, int y, string key)?)null;
        if (WayNotes.PlanEndRecord(e, walk: true, notWalk: false, blastHeld: false, dest, out var why, out var place, out var ev))
        {
            string fk = e.FailKey ?? "";
            string sub = WayNotes.Shape(fk.Length > 80 ? fk.Substring(0, 80) : fk);
            var r = m.Note(place, why, sub, ev, act, "실패: " + (e.Reason ?? ""), now, me.Unix + (long)now);
            e.WayId = r?.Id ?? -1;
        }
        st.NoteEnd(e, 1, now, P);
    }
    static bool Picked(List<MoveRow> rows, MovePick p, MoveRow r) => p.Index >= 0 && rows[p.Index] == r;

    public static void Run()
    {
        DeadEnd(); GoalChange(); Named(); NoWayNoted(); Waiting(); LeftOutWords(); GroundGivenUp(); Blind(); NotAsked(); HandledTime(); NavTwice(); SideHead(); FledDefer(); OtherCommits(); TimeOnly(); SideEndRing();
        NoPathToolRelease(); BlindDigToolRelease(); ToolUnknownProtected(); NoteEndDownSkipped(); NoteEndFailKeyShaped();
    }

    // a state that started the exit (10,0) east (its run halts next), on memory M with map me
    static (MoveRunState st, MoveRunRow own) Started(AIWayMemory m, IWayNow me, uint seed = 1)
    {
        var st = new MoveRunState(seed); var own = Ex(10, 0, 0);
        st.Decide(L(own), F(0f, m, me), P);
        return (st, own);
    }

    // MVW1
    static void DeadEnd()
    {
        var me = new WayMemoryTests.Me(); var cor = WayMemoryTests.Corridor(me, 11, 16, 0); var m = new AIWayMemory();
        var (st, own) = Started(m, me);
        st.Take(Halt(MoveHalt.DeadEnd, own.Key, 5f, new[] { (10, 0, 0) }, cor, (16, 0)), 5f, P);
        var east = Ex(10, 0, 0, "travel:restart:8:"); var west = Ex(10, 0, 1, "travel:area:2:", fy: -30);
        var r1 = L(east, west, Ctl("wait"));
        var p1 = st.Decide(r1, F(6f, m, me, 16f, 0f, room: 0), P);
        var r2 = L(east, Ctl("wait"));
        bool held120 = !Picked(r2, st.Decide(r2, F(130f, m, me), P), east), held1h = !Picked(r2, st.Decide(r2, F(3600f, m, me), P), east);
        var rec = m.Find(WayPlace.Gate(10, 0, 0), new WayNowAt(me, 3600f));
        me.Map[(13, 1)] = WayRing.Walk; me.Why.Remove((13, 1));   // a side wall of the corridor dug
        var p2 = st.Decide(r2, F(3606f, m, me), P);
        Check(Picked(r1, p1, west) && held120 && held1h && rec != null && rec.Reason == WayReason.DeadEnd && Picked(r2, p2, east),
            $"MVW1 [R13][N-1] a dead end (every blocked cell beside the corridor a wall): that way out not picked — 120 s, an hour later — the other way out of the gate is (back out: {p1.Index}); a wall beside the corridor dug: picked again ({p2.Rule})");
        // a critter beside the corridor: held by a thing — 120 s
        var me2 = new WayMemoryTests.Me(); var cor2 = WayMemoryTests.Corridor(me2, 11, 16, 0); me2.Why[(13, 1)] = AIMapWhy.Critter; var m2 = new AIWayMemory();
        var (s2, own2) = Started(m2, me2, 2);
        s2.Take(Halt(MoveHalt.DeadEnd, own2.Key, 5f, new[] { (10, 0, 0) }, cor2, (16, 0)), 5f, P);
        bool thing = !Picked(r2, s2.Decide(r2, F(6f, m2, me2), P), east) && m2.Find(WayPlace.Gate(10, 0, 0), new WayNowAt(me2, 7f))?.Reason == WayReason.DeadEndByThing;
        bool after = Picked(r2, s2.Decide(r2, F(127f, m2, me2), P), east);
        // a loop: one reason, until its ground changes
        var me3 = new WayMemoryTests.Me(); var cor3 = WayMemoryTests.Corridor(me3, 11, 16, 0); var m3 = new AIWayMemory();
        var (s3, own3) = Started(m3, me3, 3);
        s3.Take(Halt(MoveHalt.Loop, own3.Key, 5f, new[] { (10, 0, 0) }, cor3, (16, 0)), 5f, P);
        s3.Decide(r2, F(6f, m3, me3), P);
        bool loop = m3.Find(WayPlace.Gate(10, 0, 0), new WayNowAt(me3, 3000f))?.Reason == WayReason.Loop && !Picked(r2, s3.Decide(r2, F(3000f, m3, me3), P), east);
        Check(thing && after && loop, $"MVW1 [N-1] walls beside the corridor and a critter in the middle: held by a thing (120 s, then picked: {after}); a loop: Loop until its ground changes ({loop})");
    }

    // MVW2
    static void GoalChange()
    {
        var me = new WayMemoryTests.Me(); var cor = WayMemoryTests.Corridor(me, 11, 16, 0); var m = new AIWayMemory();
        var (st, own) = Started(m, me);
        st.Take(Halt(MoveHalt.DeadEnd, own.Key, 5f, new[] { (10, 0, 0) }, cor, (16, 0)), 5f, P);
        st.Decide(L(Ctl("wait")), F(6f, m, me), P);
        var go = new MoveRunState(9); var east = Ex(10, 0, 0);
        var rows = L(east, Ctl("wait"));
        var f = F(7f, m, me); f.Step = GoalKind.Goto; f.HasDest = true; f.DestX = 40f; f.DestY = 0f;
        var p = go.Decide(rows, f, P);
        var rec = m.Find(WayPlace.Gate(10, 0, 0), new WayNowAt(me, 8f));
        Check(!Picked(rows, p, east) && rec != null && rec.Acts == WayNotes.ActExplore && p.MemSkips.Exists(s => s.key == "exit:10,0"),
            $"MVW2 the goal changed (a new goto state on the same memory): the dead end the exploration noted is not picked ({p.Rule}), the record its own");
    }

    static MoveRunRow DestRow(int x, int y) => new MoveRunRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", X = x, Y = y, Dist = 30, Progress = true, Dest = true, DestSteps = 30, DestWalls = 1 };
    static MoveRunFacts Goto(float now, AIWayMemory m, IWayNow me, bool judged = false)
    {
        var f = F(now, m, me); f.Step = GoalKind.Goto; f.HasDest = true; f.DestX = 0f; f.DestY = 52f; f.DestLabel = "시험 장소"; f.DestJudged = judged;
        return f;
    }
    // MVW3
    static void Named()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        m.Note(WayPlace.Tile(0, 52), WayReason.NoPath, "", new WayEvidence(), WayNotes.ActDest, "아는 길 없음", 0f, me.Unix);
        var st = new MoveRunState(31); var d = DestRow(0, 50); var rows = L(d, Ctl("wait"));
        var p0 = st.Decide(rows, Goto(1f, m, me), P);
        EndViaEntrance(st, m, me, Fail(st.CommitRunKey), 2f, WayNotes.ActDest);
        var p1 = st.Decide(rows, Goto(30f, m, me), P);
        var p2 = st.Decide(rows, Goto(48f, m, me), P);
        var atDest = m.Facts(WayPlace.Tile(0, 52), new WayNowAt(me, 48f));
        bool oneTile = atDest.Exists(r => r.Reason == WayReason.Failed) && m.Find(WayPlace.Tile(0, 50), new WayNowAt(me, 48f)) == null;
        var again = new MoveRunState(32); var p3 = again.Decide(rows, Goto(49f, m, me), P);
        Check(Picked(rows, p0, d) && !Picked(rows, p1, d) && Picked(rows, p2, d) && oneTile && Picked(rows, p3, d) && p3.Why.Contains("[지난 실패:") && p3.NamedFacts.Count >= 2
              && p0.MemSkips.Count == 0,
            $"MVW3 [M-6][M-10] the named destination: walked with a no-way on record ({p0.Rule}); its walk failed — rested 45 s within the step ({p1.Rule}), then walked again, its no-way on record ({p2.Rule}); noted at the destination's tile only ({oneTile}); named again: walked at once with its past said ('{p3.Why}')");
    }

    // MVW4
    static void NoWayNoted()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        var st = new MoveRunState(41);
        var p = st.Decide(L(Ctl("wait")), Goto(1f, m, me, judged: true), P);
        var rec = m.Find(WayPlace.Tile(0, 52), new WayNowAt(me, 2f));
        var p2 = st.Decide(L(Ctl("wait")), Goto(130f, m, me, judged: true), P);
        var m2 = new AIWayMemory(); var s2 = new MoveRunState(42);
        var od = DestRow(0, 50); od.OthersWalls = 1; od.OthersAt = "(0,40)"; od.Explosive = true;   // not walked, its wall named
        var q = s2.Decide(L(od, Ctl("wait")), Goto(1f, m2, me, judged: true), P);
        var m3 = new AIWayMemory(); var q3 = new MoveRunState(43).Decide(L(Ctl("wait")), Goto(1f, m3, me, judged: false), P);
        // the stall's words (DestWhy: the base's chests and the preparation for a home step) said whole in the head, not kept in the record
        string destWhy = "기지로 갈 방법이 없음 — 기지 (0,52) 52칸, 기지 상자 2개(chest (1,52) 52칸: 열어 봄 빈 칸 3/18, 든 것 Wood 5; chest (2,52) 52칸: 안을 아직 못 봄), 만들 수 있는 상자 Chest, 준비: 없음";
        var m4 = new AIWayMemory(); var f4 = Goto(1f, m4, me, judged: true); f4.DestWhy = destWhy;
        var p4 = new MoveRunState(44).Decide(L(Ctl("wait")), f4, P);
        var rec4 = m4.Find(WayPlace.Tile(0, 52), new WayNowAt(me, 2f));
        Check(p4.ReplanReason.Contains("시험 장소까지 아는 길 없음(" + destWhy + ")") && rec4 != null && rec4.Reason == WayReason.NoPath && rec4.Words == "아는 길 없음",
            $"MVW4 the destination's stall words said whole in the head, the NoPath record's words '아는 길 없음' only ('{rec4?.Words}')");
        Check(p.Replan && p.ReplanReason.Contains("아는 길 없음") && rec != null && rec.Reason == WayReason.NoPath && p2.Replan && p2.ReplanReason.Contains("이 목적지 지난 실패:")
              && q.Replan && q.ReplanReason.Contains("놓인 벽") && m2.Live.Count == 0 && q3.Replan && q3.DestState != null && q3.DestState.Kind == DestStateKind.Unknown && q3.ReplanReason.Contains("판단 창(반경 40칸) 밖이라 지금 길을 알 수 없음") && m3.Live.Count == 0,
            $"MVW4 [M-11] 'no known way' judged in the window: NoPath at the destination, the next ask carries '이 목적지 지난 실패' ('{p2.ReplanReason}'); past placed walls only, or outside window unjudged (Unknown): nothing noted");
    }

    // MVW5
    static void Waiting()
    {
        (MoveRunPick p, MoveRunPick far) Look(WayReason w)
        {
            var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
            m.Note(WayPlace.Gate(10, 0, -1), w, "", new WayEvidence(), 1, w.ToString(), 0f, me.Unix);
            var st = new MoveRunState(51); var x = Ex(10, 0, 0); var rows = L(x, Ctl("wait"));
            var p = st.Decide(rows, F(10f, m, me), P);
            var me2 = new WayMemoryTests.Me { T = 5000f }; var m2 = new AIWayMemory();
            m2.Note(WayPlace.Gate(10, 0, -1), w, "", new WayEvidence(), 1, w.ToString(), 0f, me2.Unix);
            var far = new MoveRunState(51).Decide(rows, F(10f, m2, me2), P);   // the knowledge's own clock far off: the look's clock is the one read
            return (p, far);
        }
        var (t, tFar) = Look(WayReason.NavFailed); var (e, eFar) = Look(WayReason.DeadEnd);
        Check(t.Rule == "M-기다림" && !t.Nothing && t.Why.Contains("풀리기를 기다림") && e.Nothing && !e.Why.Contains("풀리기를 기다림")
              && tFar.Rule == t.Rule && tFar.Nothing == t.Nothing && eFar.Nothing == e.Nothing,
            $"MVW5 [M-5] a new exit left out by a time-capped record (35 s left) is waited for ({t.Rule}); one left out until its ground changes is said upward ({e.Rule}, nothing {e.Nothing}); one clock — the look's ({tFar.Rule} {eFar.Nothing})");
    }

    // MVW6
    static void LeftOutWords()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        m.Note(WayPlace.Gate(10, 0, -1), WayReason.Stall, "", new WayEvidence(), 1, "진척 없음", 0f, me.Unix);
        m.Note(WayPlace.Gate(20, 0, 0), WayReason.DeadEnd, "", new WayEvidence(), 1, "막다른 길", 0f, me.Unix);
        var st = new MoveRunState(61); st.Leave("exit:30,0", 120f, "맴돌기", 0f);
        var p = st.Decide(L(Ex(10, 0, 0), Ex(20, 0, 0), Ex(30, 0, 0), Ctl("wait")), F(10f, m, me), P);
        Check(p.Replan && p.ReplanReason.Contains("잠시 뺀 것 3개: 출구 (30,0): 맴돌기 — 110초 뒤 다시 고름, 출구 (10,0): 진척 없음 — 50초 뒤 다시 고름, 출구 (20,0): 막다른 길 — 그 통로 둘레가 바뀌면(파거나 새로 보면) 다시 고름"),
            $"MVW6 [Q5] '잠시 뺀 것': the leave-out table first, then the memory's rows — the time-capped one as before, the evidence one 'until its ground changes': '{p.ReplanReason}'");
    }

    // MVW7
    static void GroundGivenUp()
    {
        var me = new WayMemoryTests.Me(); me.Fill(22, -8, 38, 0, WayRing.Walk); var m = new AIWayMemory();
        var st = new MoveRunState(71); var x = Ex(10, 0, 0, fx: 30, fy: 0);
        st.Decide(L(x), F(0f, m, me), P);
        st.Take(Halt(MoveHalt.SideNone, x.Key, 5f, at: (20, 0)), 5f, P);
        st.Decide(L(Ctl("wait")), F(5f, m, me, 20f, 0f), P);
        me.Fill(22, 1, 38, 8, WayRing.Walk);
        bool floor = st.GaveUpNear(30f, 0f, 120f, P);
        bool released = !st.GaveUpNear(30f, 0f, 130f, P);
        // a failed walk's give-up: 120 s (not the 45 s of the walk's own record)
        var m2 = new AIWayMemory(); var s2 = new MoveRunState(72); var x2 = Ex(10, 0, 0, fx: 30, fy: 0);
        s2.Decide(L(x2), F(0f, m2, me), P);
        s2.Take(Halt(MoveHalt.NavFail, x2.Key, 5f), 5f, P); s2.Decide(L(Ctl("wait")), F(5f, m2, me), P);
        bool nav = s2.GaveUpNear(30f, 0f, 124f, P) && !s2.GaveUpNear(30f, 0f, 126f, P);
        // a known exit into the space of ground given up is not walked while another is there (2B #63)
        var m3 = new AIWayMemory(); var s3 = new MoveRunState(73); var x3 = Ex(10, 0, 0, fx: 30, fy: 0);
        var f3 = F(0f, m3, me); f3.RoomAt = (gx, gy) => gx == 30 && gy == 0 ? 77 : 0;
        s3.Decide(L(x3), f3, P);
        s3.NoteEnd(Fail(x3.Key), 1, 1f, P);
        var into = Ex(-5, 0, 1, known: true, to: new[] { 77 }); var away = Ex(0, -5, 3, known: true, to: new[] { 5 });
        int intoN = 0;
        string dbg = "";
        for (int i = 0; i < 3; i++) { var f = F(2f + i, m3, me); f.RoomAt = f3.RoomAt; var pk = s3.Decide(L(into, away, Ctl("wait")), f, P); if (pk.Index == 0) intoN++; dbg += pk.Rule + pk.Index + " "; s3.KnownExitPicks = 0; }
        Check(floor && released && nav && intoN == 0,
            $"MVW7 [N-5] ground given up for SideNone: held through 120 s whatever is seen, then let go when its ground was seen ({floor} {released}); a failed walk's give-up 120 s ({nav}); a known exit into the given-up ground's space is passed over for another ({intoN} of 3 looks: {dbg})");
    }

    // MVW8
    static void Blind()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        MoveRunRow B(int x, int y) => new MoveRunRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", X = x, Y = y, Dist = 6f, DigMark = AIExploreJudge.DigOut, DigOut = true, Blind = true, Path = 9 };
        var b = B(12, 0); var bn = B(15, 3); var bf = B(-20, 0);
        // two states of the member on the same dig (the goal changed while it ran): the first failure, then a second within 90 s
        var a = new MoveRunState(81); a.Decide(L(b, Ctl("wait")), F(0f, m, me), P);
        var c = new MoveRunState(82); c.Decide(L(b, Ctl("wait")), F(1f, m, me), P);
        a.NoteEnd(Fail(b.Key), 1, 2f, P); var first = m.Find(WayPlace.Tile(12, 0, 0f, true), new WayNowAt(me, 3f));
        c.NoteEnd(Fail(b.Key), 1, 3f, P);
        var fail = m.Live; bool twice = new List<WayFail>(fail).Exists(r => r.Reason == WayReason.BlindDigFail);
        var rows = L(b, bn, bf, Ctl("wait"));
        var p = new MoveRunState(83).Decide(rows, F(500f, m, me), P);
        // a second failure past 90 s in another step (a new state) counts as a first again
        var m2 = new AIWayMemory();
        var d = new MoveRunState(84); d.Decide(L(b, Ctl("wait")), F(0f, m2, me), P); d.NoteEnd(Fail(b.Key), 1, 2f, P);
        var e = new MoveRunState(85); e.Decide(L(b, Ctl("wait")), F(100f, m2, me), P); e.NoteEnd(Fail(b.Key), 1, 101f, P);
        bool againFirst = !new List<WayFail>(m2.Live).Exists(r => r.Reason == WayReason.BlindDigFail) && new List<WayFail>(m2.Live).Exists(r => r.Reason == WayReason.BlindDigNear);
        Check(first != null && first.Reason == WayReason.BlindDigNear && twice && Picked(rows, p, bf) && againFirst,
            $"MVW8 [M-13] a blind dig's first failure: BlindDigNear (6 tiles, 90 s); a second within 90 s: BlindDigFail — after the goal changed its 6 tiles are still not dug ({p.Index}); a second past 90 s in another step: a first again (within a step: MVG 못 본 곳 파기)");
    }

    // MVW9
    static void NotAsked()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        foreach (var at in new[] { WayPlace.Tile(0, 0), WayPlace.Gate(0, 0, -1), WayPlace.Ground(0, 0, 8f) }) m.Note(at, WayReason.Failed, "", new WayEvidence(), 1, "x", 0f, me.Unix);
        var st = new MoveRunState(91);
        var retreat = new MoveRunRow { Kind = "retreat", Key = "retreat:0,0", ExKey = "retreat:0,0" };
        var f = F(1f, m, me); f.Hp = 20; f.EnemyDist = 3f;
        var p = st.Decide(L(retreat, Ctl("wait")), f, P);
        var eat = new MoveRunRow { Kind = "eat", Key = "eat:0", ExKey = "eat:0", HungerAdd = 20 };
        var fh = F(2f, m, me); fh.Hunger = 10;
        var pe = new MoveRunState(92).Decide(L(eat, Ctl("wait")), fh, P);
        var pw = new MoveRunState(93).Decide(L(Ctl("wait")), F(3f, m, me), P);
        Check(p.Rule == "R1-위급물러남" && p.Index == 0 && pe.Index == 0 && pw.Index == 0 && p.MemSkips.Count == 0,
            $"MVW9 [B2] rows with no place (retreat, eat, wait) are not asked: a record at (0,0) of every kind leaves none out ({p.Rule} {pe.Rule} {pw.Rule})");
    }

    // MVW10
    static void HandledTime()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        var (st, own) = Started(m, me);
        st.Take(Halt(MoveHalt.Gone, own.Key, 5f), 5f, P); st.AwayAt(5f);
        var x = Ex(10, 0, 0, "travel:restart:9:"); var rows = L(x, Ctl("wait"));
        var p0 = st.Decide(rows, F(175f, m, me), P);
        var p1 = st.Decide(rows, F(219f, m, me), P);
        var p2 = st.Decide(rows, F(221f, m, me), P);
        Check(!Picked(rows, p0, x) && !Picked(rows, p1, x) && Picked(rows, p2, x) && p0.Why.Contains("늦게 처리"),
            $"MVW10 [M-3] a halt held over 170 s away: its 45 s count from the look that handled it (175 s: out, 219 s: out, 221 s: {p2.Rule})");
    }

    // MVW11
    static void NavTwice()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        var (st, own) = Started(m, me);
        st.Take(Halt(MoveHalt.NavFail, own.Key, 5f), 5f, P); st.Decide(L(Ctl("wait")), F(5f, m, me), P);
        var x = Ex(10, 0, 0, "travel:restart:9:"); var rows = L(x, Ctl("wait"));
        var p1 = st.Decide(rows, F(40f, m, me), P);
        var p2 = st.Decide(rows, F(51f, m, me), P);
        st.Take(Halt(MoveHalt.NavFail, x.Key, 52f), 52f, P);
        var p3 = st.Decide(L(Ctl("wait")), F(53f, m, me), P);
        Check(!Picked(rows, p1, x) && Picked(rows, p2, x) && st.PreferDig && p3.Why.Contains("같은 출구에서 2번째라 파기를 먼저 봄"),
            $"MVW11 [M-2] a failed walk's exit out 45 s, picked again after; failing again — digging first: '{p3.Why}'");
    }

    // MVW12
    static void SideHead()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        var (st, own) = Started(m, me);
        bool head = st.HeadOn;
        st.Take(Halt(MoveHalt.SideNone, own.Key, 5f, new[] { (10, 0, 0) }, at: (20, 0)), 5f, P);
        st.Decide(L(Ctl("wait")), F(5f, m, me, 20f, 0f), P);
        bool gateFree = m.Find(WayPlace.Gate(10, 0, 0), new WayNowAt(me, 6f)) == null;
        bool ground = m.Find(WayPlace.Ground(0, 30, 0f), new WayNowAt(me, 6f))?.Reason == WayReason.SideNone;
        Check(head && gateFree && ground && st.PreferDig, $"MVW12 [M-8] SideNone with the head held: the run's gate not noted ({gateFree}), the head's ground given up for SideNone ({ground}), digging first");
    }

    // MVW13
    static void FledDefer()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        var st = new MoveRunState(131); var a = Ex(-10, 0, 1, fx: -30, fy: 0); var b = Ex(0, 10, 2, fx: 0, fy: 30);
        st.Decide(L(a), F(0f, m, me), P);
        m.NoteFlight(60f, 0f, CombatFleeCause.Health, 1f, FightSpotParams.Default); m.NoteFlight(60f, 0f, CombatFleeCause.Health, 2f, FightSpotParams.Default);
        var rows = L(a, b, Ctl("wait"));
        var p = st.Decide(rows, F(3f, m, me), P);
        var p2 = st.Decide(rows, F(123f, m, me), P);
        var gs = new MoveRunState(132); var d = DestRow(0, 50);
        gs.Decide(L(d, Ctl("wait")), Goto(0f, m, me), P);
        m.NoteFlight(40f, 40f, CombatFleeCause.Health, 4f, FightSpotParams.Default); m.NoteFlight(40f, 40f, CombatFleeCause.Health, 5f, FightSpotParams.Default);
        var pg = gs.Decide(L(d, Ctl("wait")), Goto(6f, m, me), P);
        Check(Picked(rows, p, b) && Picked(rows, p2, a) && Picked(L(d), pg, d) && pg.Rule == "M-목적지로" && gs.CommitCat == MoveRunState.CatDest,
            $"MVW13 [M-6] a second flight: the exploration committed (not crossing the spot) left out for the deferral, another taken ({p.Rule}), back after 120 s ({p2.Rule}); a destination walk committed goes on ({pg.Rule})");
    }

    // MVW16: a SideNone exit's ring is round the cell the run stood on and the chosen side's last cell — that side's ground changing
    // past the floor lets it go even 30 tiles from where the run stood
    static void SideEndRing()
    {
        bool LetGo(bool withEnd)
        {
            var me = new WayMemoryTests.Me(); me.Fill(-8, -8, 8, 8, WayRing.Walk); me.Fill(22, -8, 38, 0, WayRing.Walk); var m = new AIWayMemory();
            var st = new MoveRunState(161);
            var e = Halt(MoveHalt.SideNone, "travel:area:9:5,5", 1f, at: (0, 0)); if (withEnd) e.SideEnd = (30, 0);
            st.Take(e, 1f, P); st.Decide(L(Ctl("wait")), F(1f, m, me), P);
            bool held = m.Find(WayPlace.Gate(5, 5, -1), new WayNowAt(me, 125f)) != null;
            me.Fill(28, 3, 33, 3, WayRing.Walk);
            return held && m.Find(WayPlace.Gate(5, 5, -1), new WayNowAt(me, 131f)) == null;
        }
        bool with = LetGo(true), without = LetGo(false);
        Check(with && !without, $"MVW16 [N-3] a SideNone exit's ring takes in the chosen side's last cell: its ground seen there lets it go ({with}); round the halt cell only it would not ({without})");
    }

    // MVW14
    static void OtherCommits()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        var eat = new MoveRunRow { Kind = "eat", Key = "eat:7", ExKey = "eat:7", HungerAdd = 20 };
        var st = new MoveRunState(141); var rows = L(eat, Ctl("wait"));
        MoveRunFacts H(float t) { var f = F(t, m, me); f.Hunger = 10; return f; }
        var p0 = st.Decide(rows, H(0f), P);
        st.NoteEnd(Fail("eat:7", "먹지 못함"), 1, 1f, P);
        var p1 = st.Decide(rows, H(40f), P);
        var p2 = st.Decide(rows, H(47f), P);
        Check(p0.Index == 0 && p1.Index != 0 && p2.Index == 0 && m.Live.Count == 0,
            $"MVW14 [N-4] a commit that is no walk (eating) failed: its row left out 45 s by the leave-out table ({p1.Rule}), picked after ({p2.Rule}); nothing in the failure memory");
    }

    // MVW15
    static void TimeOnly()
    {
        var me = new WayMemoryTests.Me(); var cor = WayMemoryTests.Corridor(me, 11, 16, 0); var m = new AIWayMemory();
        var (st, own) = Started(m, me);
        st.Take(Halt(MoveHalt.NavFail, own.Key, 5f), 5f, P); st.Decide(L(Ctl("wait")), F(5f, m, me), P);
        me.Fill(5, -9, 18, 9, WayRing.Walk);   // the gate's ground all seen anew
        var x = Ex(10, 0, 0, "travel:restart:9:"); var rows = L(x, Ctl("wait"));
        var p1 = st.Decide(rows, F(30f, m, me), P);
        var p2 = st.Decide(rows, F(51f, m, me), P);
        Check(!Picked(rows, p1, x) && Picked(rows, p2, x), $"MVW15 [N-2] a failed walk's exit: the ground round its gate seen anew does not let it go early — out at 30 s ({p1.Rule}), picked after 45 s ({p2.Rule})");
    }

    // NoPath records the observed tool tier and releases immediately when a stronger tool is equipped.
    static void NoPathToolRelease()
    {
        var me = new WayMemoryTests.Me { ToolV = 50 }; var m = new AIWayMemory();
        var st = new MoveRunState(171);
        st.Decide(L(Ctl("wait")), Goto(1f, m, me, judged: true), P);
        var rec = m.Find(WayPlace.Tile(0, 52), new WayNowAt(me, 2f));
        var still = m.Ask(WayChooser.Code, WayPlace.Tile(0, 52), new WayNowAt(me, 3f));
        me.ToolV = 80;
        var after = m.Ask(WayChooser.Code, WayPlace.Tile(0, 52), new WayNowAt(me, 4f));
        Check(rec != null && rec.Reason == WayReason.NoPath && rec.Ev.Tool == 50 && still.Skip && after.Kind == WayVerdictKind.Use && rec.ReleasedBy == "tool",
            $"MVW17 NoPath tool release: Ev.Tool={rec?.Ev.Tool}, sameToolSkip={still.Skip}, strongerTool={after.Kind}, releasedBy='{rec?.ReleasedBy}'");
    }

    // BlindDigFail records the observed tool tier and releases immediately when a stronger tool is equipped.
    static void BlindDigToolRelease()
    {
        var me = new WayMemoryTests.Me { ToolV = 50 }; var m = new AIWayMemory();
        MoveRunRow B(int x, int y) => new MoveRunRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", X = x, Y = y, Dist = 6f, DigMark = AIExploreJudge.DigOut, DigOut = true, Blind = true, Path = 9 };
        var b = B(12, 0); var bf = B(-20, 0);
        var a = new MoveRunState(181); a.Decide(L(b, Ctl("wait")), F(0f, m, me), P);
        var c = new MoveRunState(182); c.Decide(L(b, Ctl("wait")), F(1f, m, me), P);
        a.NoteEnd(Fail(b.Key), 1, 2f, P);
        c.NoteEnd(Fail(b.Key), 1, 3f, P);
        WayFail rec = null;
        foreach (var r in m.Live) if (r.Reason == WayReason.BlindDigFail) rec = r;
        var rows = L(b, bf, Ctl("wait"));
        var held = new MoveRunState(183).Decide(rows, F(500f, m, me), P);
        me.ToolV = 80;
        var released = new MoveRunState(184).Decide(rows, F(501f, m, me), P);
        Check(rec != null && rec.Ev.Tool == 50 && Picked(rows, held, bf) && Picked(rows, released, b) && rec.ReleasedBy == "tool",
            $"MVW18 BlindDigFail tool release: Ev.Tool={rec?.Ev.Tool}, heldPick={held.Index}, strongerPick={released.Index}, releasedBy='{rec?.ReleasedBy}'");
    }

    // NoPath and BlindDigFail noted without an observed tool tier (-1) stay held even after a tool tier is later observed.
    static void ToolUnknownProtected()
    {
        var me = new WayMemoryTests.Me { ToolV = -1 }; var m = new AIWayMemory();
        new MoveRunState(191).Decide(L(Ctl("wait")), Goto(1f, m, me, judged: true), P);
        var noPath = m.Find(WayPlace.Tile(0, 52), new WayNowAt(me, 2f));
        MoveRunRow B(int x, int y) => new MoveRunRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", X = x, Y = y, Dist = 6f, DigMark = AIExploreJudge.DigOut, DigOut = true, Blind = true, Path = 9 };
        var b = B(12, 0);
        var a = new MoveRunState(192); a.Decide(L(b, Ctl("wait")), F(0f, m, me), P);
        var c = new MoveRunState(193); c.Decide(L(b, Ctl("wait")), F(1f, m, me), P);
        a.NoteEnd(Fail(b.Key), 1, 2f, P);
        c.NoteEnd(Fail(b.Key), 1, 3f, P);
        WayFail blind = null;
        foreach (var r in m.Live) if (r.Reason == WayReason.BlindDigFail) blind = r;
        me.ToolV = 50;
        var vNoPath = m.Ask(WayChooser.Code, WayPlace.Tile(0, 52), new WayNowAt(me, 10f));
        var vBlind = m.Ask(WayChooser.Code, WayPlace.Tile(12, 0, 0f, true), new WayNowAt(me, 500f));
        Check(noPath != null && noPath.Ev.Tool == -1 && blind != null && blind.Ev.Tool == -1 && vNoPath.Skip && vBlind.Skip && noPath.Live && blind.Live,
            $"MVW19 unknown tool (-1) protected: NoPath={noPath?.Ev.Tool}/{vNoPath.Kind}, BlindDigFail={blind?.Ev.Tool}/{vBlind.Kind}");
    }

    // SkillEnd.Down clears the active commit without recording failure memory, head drop, exclusion, or blind dig failures.
    static void NoteEndDownSkipped()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        var (st, own) = Started(m, me, 201);
        bool headBefore = st.HeadOn;
        st.NoteEnd(new WalkEnd { RunKey = own.Key, Status = WalkEndStatus.Failed, End = SkillEnd.Down, Reason = "쓰러짐", FailKey = "쓰러짐" }, 1, 5f, P);
        bool exploreOk = st.CommitRunKey == "" && m.Live.Count == 0 && st.HeadOn == headBefore && !st.GaveUpNear(0f, 30f, 6f, P) && st.ExcludedCount(6f) == 0;

        var m2 = new AIWayMemory();
        var blindRow = new MoveRunRow { Kind = "dig", Key = "dig:12,0", ExKey = "dig:12,0", X = 12, Y = 0, Dist = 6f, DigMark = AIExploreJudge.DigOut, DigOut = true, Blind = true, Path = 9 };
        var sb = new MoveRunState(202); sb.Decide(L(blindRow, Ctl("wait")), F(0f, m2, me), P);
        sb.NoteEnd(new WalkEnd { RunKey = blindRow.Key, Status = WalkEndStatus.Failed, End = SkillEnd.Down, Reason = "쓰러짐", FailKey = "쓰러짐" }, 1, 2f, P);
        bool blindOk = sb.CommitRunKey == "" && m2.Live.Count == 0 && sb.ExcludedCount(3f) == 0;

        var m3 = new AIWayMemory();
        var sd = new MoveRunState(203); var d = DestRow(0, 50);
        sd.Decide(L(d, Ctl("wait")), Goto(0f, m3, me), P);
        sd.NoteEnd(new WalkEnd { RunKey = sd.CommitRunKey, Status = WalkEndStatus.Failed, End = SkillEnd.Down, Reason = "쓰러짐", FailKey = "쓰러짐" }, 1, 2f, P);
        bool destOk = sd.CommitRunKey == "" && m3.Live.Count == 0 && sd.ExcludedCount(3f) == 0;

        Check(exploreOk && blindOk && destOk,
            $"MVW20 NoteEnd skips SkillEnd.Down: explore={exploreOk}, blind={blindOk}, dest={destOk}");
    }

    // NoteEnd normalizes numeric tokens in FailKey with WayNotes.Shape so repeated and entrance failures merge into one record.
    static void NoteEndFailKeyShaped()
    {
        var me = new WayMemoryTests.Me();
        var md = new AIWayMemory();
        var sd = new MoveRunState(211); var d = DestRow(0, 50);
        sd.Decide(L(d, Ctl("wait")), Goto(0f, md, me), P);
        EndViaEntrance(sd, md, me, new WalkEnd { RunKey = sd.CommitRunKey, ChoiceKey = sd.CommitRunKey, Status = WalkEndStatus.Failed, Reason = "막힘", FailKey = "막힘(3,4에서 0.1초)" }, 2f, WayNotes.ActDest);
        var sd2 = new MoveRunState(214);
        sd2.Decide(L(d, Ctl("wait")), Goto(10f, md, me), P);
        EndViaEntrance(sd2, md, me, new WalkEnd { RunKey = sd2.CommitRunKey, ChoiceKey = sd2.CommitRunKey, Status = WalkEndStatus.Failed, Reason = "막힘", FailKey = "막힘(7,8에서 2.5초)" }, 12f, WayNotes.ActDest);
        int destCount2 = md.Live.Count;
        var destRec = md.Find(WayPlace.Tile(0, 52), new WayNowAt(me, 13f));
        int destHits2 = destRec?.Count ?? 0;
        md.Note(WayPlace.Tile(0, 52), WayReason.Failed, WayNotes.Shape("막힘(9,1에서 9.9초)"), new WayEvidence(), WayNotes.ActOther, "실패: 막힘", 14f, me.Unix + 14);
        int destCount3 = md.Live.Count;
        int destHits3 = destRec?.Count ?? 0;

        var mx = new AIWayMemory();
        var (sx, own) = Started(mx, me, 212);
        var sx2 = new MoveRunState(213); var ex2 = Ex(10, 0, 0);
        sx2.Decide(L(ex2, Ctl("wait")), F(1f, mx, me), P);
        EndViaEntrance(sx, mx, me, new WalkEnd { RunKey = own.Key, ChoiceKey = own.ExKey, Status = WalkEndStatus.Failed, Reason = "막힘", FailKey = "막힘(3,4에서 0.1초)" }, 2f, WayNotes.ActExplore);
        EndViaEntrance(sx2, mx, me, new WalkEnd { RunKey = ex2.Key, ChoiceKey = ex2.ExKey, Status = WalkEndStatus.Failed, Reason = "막힘", FailKey = "막힘(7,8에서 2.5초)" }, 12f, WayNotes.ActExplore);
        int expCount2 = 0; WayFail expRec = null;
        foreach (var r in mx.Live) if (r.Reason == WayReason.Failed) { expCount2++; expRec = r; }
        int expHits2 = expRec?.Count ?? 0;
        mx.Note(WayPlace.Gate(10, 0, -1), WayReason.Failed, WayNotes.Shape("막힘(9,1에서 9.9초)"), new WayEvidence(), WayNotes.ActExplore, "실패: 막힘", 14f, me.Unix + 14);
        int expCount3 = 0;
        foreach (var r in mx.Live) if (r.Reason == WayReason.Failed) expCount3++;
        int expHits3 = expRec?.Count ?? 0;

        Check(destCount2 == 1 && destHits2 == 2 && destCount3 == 1 && destHits3 == 3
              && expCount2 == 1 && expHits2 == 2 && expCount3 == 1 && expHits3 == 3
              && destRec?.Sub == "막힘(#,#에서 #초)" && expRec?.Sub == "막힘(#,#에서 #초)",
            $"MVW21 NoteEnd shapes FailKey: dest={destCount2}/{destHits2}->{destCount3}/{destHits3} ('{destRec?.Sub}'), explore={expCount2}/{expHits2}->{expCount3}/{expHits3} ('{expRec?.Sub}')");
    }
}
