// DestStateTests (DST): structured DestState/DestFence replacing DestHeld string,
// outside-window Unknown vs inside-window NoWay split, Est-isolated Held check,
// 3c-5 DestRestWait/early-return preservation, and MoveOthersRound r.Way sync.
using System;
using System.Collections.Generic;
using System.IO;

public static class DestStateTests
{
    static readonly MoveRunParams P = new MoveRunParams();
    static void Check(bool ok, string what) => Program.Check(ok, what);
    static List<MoveRow> L(params MoveRow[] rs) => new List<MoveRow>(rs);
    static MoveRunRow Ctl(string kind, string key = "") => new MoveRunRow { Kind = kind, Key = key != "" ? key : kind, ExKey = key != "" ? key : kind };
    static MoveRunRow Walk(int x, int y, int steps, int walls = 0, WayValue? way = null) =>
        new MoveRunRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", X = x, Y = y, Dest = true, DestSteps = steps, DestWalls = walls, Way = way };
    static MoveRunRow Exit(int gx, int gy, int path, int fx, int fy) =>
        new MoveRunRow { Kind = "explore", Key = $"travel:area:1:{gx},{gy}", ExKey = $"exit:{gx},{gy}", X = gx, Y = gy, GateSteps = 2, Path = path, ExitMark = AIExploreJudge.ExitNew, FX = fx, FY = fy, HasFrontier = true };

    public static void Run()
    {
        Dst1_NoWayCases();
        Dst2_OutsideWindowUnknown();
        Dst3_HeldIgnoresEstimate();
        Dst4_RestingAndEarlyReturnClear();
        Dst5_FenceNoDestHeldAndWiring();
    }

    static void Dst1_NoWayCases()
    {
        // (a) Inside window & DestJudged=true -> NoWay + NoPath recorded
        var me = new WayMemoryTests.Me();
        var mem1 = new AIWayMemory();
        var f1 = new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 1f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, SeenCells = 100,
            HasDest = true, DestX = 20f, DestY = 0f, DestLabel = "시험 장소", DestJudged = true,
            Way = mem1, WayNow = new WayNowAt(me, 1f),
        };
        var p1 = new MoveRunState(101).Decide(L(Ctl("wait")), f1, P);
        var rec1 = mem1.Find(WayPlace.Tile(20, 0), new WayNowAt(me, 2f));
        Check(p1.DestState != null && p1.DestState.Kind == DestStateKind.NoWay
              && p1.Nothing && p1.Replan && p1.ReplanReason.Contains("시험 장소까지 아는 길 없음")
              && rec1 != null && rec1.Reason == WayReason.NoPath,
            $"DST1a inside DestJudged=true -> NoWay + NoPath ({p1.DestState?.Kind}, rec={rec1?.Reason})");

        // (b) Inside window & DestJudged=false (e.g. explosive dest row) -> NoWay, NO NoPath recorded
        var mem2 = new AIWayMemory();
        var boom = Walk(20, 0, 20); boom.Explosive = true;
        var f2 = new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 1f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, SeenCells = 100,
            HasDest = true, DestX = 20f, DestY = 0f, DestLabel = "폭발 장소", DestJudged = false,
            Way = mem2, WayNow = new WayNowAt(me, 1f),
        };
        var p2 = new MoveRunState(102).Decide(L(boom, Ctl("wait")), f2, P);
        Check(p2.DestState != null && p2.DestState.Kind == DestStateKind.NoWay
              && p2.Nothing && p2.Replan && p2.ReplanReason.Contains("폭발 장소까지 아는 길 없음")
              && mem2.Live.Count == 0,
            $"DST1b inside !DestJudged -> NoWay without NoPath ({p2.DestState?.Kind}, live={mem2.Live.Count})");

        // (c) !HasDest -> NoWay, NO NoPath recorded
        var mem3 = new AIWayMemory();
        var f3 = new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 1f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, SeenCells = 100,
            HasDest = false, DestJudged = false,
            Way = mem3, WayNow = new WayNowAt(me, 1f),
        };
        var p3 = new MoveRunState(103).Decide(L(Ctl("wait")), f3, P);
        Check(p3.DestState != null && p3.DestState.Kind == DestStateKind.NoWay
              && p3.ReplanReason.Contains("목적지까지 아는 길 없음") && mem3.Live.Count == 0,
            $"DST1c !HasDest -> NoWay without NoPath ({p3.DestState?.Kind})");
    }

    static void Dst2_OutsideWindowUnknown()
    {
        var me = new WayMemoryTests.Me();
        var mem = new AIWayMemory();
        var f = new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 1f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, SeenCells = 100,
            HasDest = true, DestX = AIWindowLeg.Radius + 20, DestY = 0f, DestLabel = "먼 목적지",
            DestJudged = false, Way = mem, WayNow = new WayNowAt(me, 1f),
        };
        var p = new MoveRunState(201).Decide(L(Ctl("wait")), f, P);
        Check(p.DestState != null && p.DestState.Kind == DestStateKind.Unknown
              && p.Nothing && p.Replan
              && p.ReplanReason.Contains($"먼 목적지는 판단 창(반경 {AIWindowLeg.Radius}칸) 밖이라 지금 길을 알 수 없음")
              && !p.ReplanReason.Contains("먼 목적지까지 아는 길 없음")
              && mem.Live.Count == 0,
            $"DST2 outside-window unjudged -> Unknown, no NoPath ('{p.ReplanReason}')");

        // Exact boundary chebyshev == Radius is inside window -> NoWay
        var fb = new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 1f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, SeenCells = 100,
            HasDest = true, DestX = AIWindowLeg.Radius, DestY = 0f, DestLabel = "경계 목적지",
            DestJudged = false,
        };
        var pb = new MoveRunState(202).Decide(L(Ctl("wait")), fb, P);
        Check(pb.DestState != null && pb.DestState.Kind == DestStateKind.NoWay,
            $"DST2 exact boundary chebyshev=={AIWindowLeg.Radius} stays NoWay ({pb.DestState?.Kind})");
    }

    static void Dst3_HeldIgnoresEstimate()
    {
        var f = new MoveRunFacts { Step = GoalKind.Goto, Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, SeenCells = 100, HasDest = true, DestX = 60f, DestLabel = "시험 장소" };
        // Partial way with KnownWalls=6 (>4) and huge EstTiles=999 -> Held
        var partialOver = AIWayRules.FromPartial(35, new WayWalls(natural: 6), 3f, 0, 0f, WayCut.WindowEdge, 999, 0f);
        var pOver = new MoveRunState(301).Decide(L(Walk(35, 0, 35, walls: 6, way: partialOver), Exit(3, 0, 25, 40, 0), Ctl("wait")), f, P);
        Check(pOver.Rule == "M-목적지쪽탐험" && pOver.DestState != null && pOver.DestState.Kind == DestStateKind.Held
              && pOver.DestState.Way.HasValue && pOver.DestState.Way.Value.KnownWalls.Total == 6
              && DestStateWords.HeldWay(pOver.DestState).Contains("창 밖 남은 거리 어림 999칸"),
            $"DST3 Held on KnownWalls>BreakMaxWalls with partial way ({pOver.DestState?.Kind}, '{DestStateWords.HeldWay(pOver.DestState)}')");

        // Partial way with KnownWalls=3 (<=4) and huge EstTiles=999 -> NOT Held (taken directly as Known)
        var partialUnder = AIWayRules.FromPartial(35, new WayWalls(natural: 3), 1.5f, 0, 0f, WayCut.WindowEdge, 999, 0f);
        var pUnder = new MoveRunState(302).Decide(L(Walk(35, 0, 35, walls: 3, way: partialUnder), Exit(3, 0, 25, 40, 0), Ctl("wait")), f, P);
        Check(pUnder.Rule == "M-목적지로" && pUnder.DestState != null && pUnder.DestState.Kind == DestStateKind.Known,
            $"DST3 KnownWalls<=BreakMaxWalls is NOT held even with EstTiles=999 ({pUnder.Rule}, {pUnder.DestState?.Kind})");
    }

    static void Dst4_RestingAndEarlyReturnClear()
    {
        var me = new WayMemoryTests.Me();
        var mem = new AIWayMemory();
        MoveRunFacts F(float now, string running = "") => new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = now, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, SeenCells = 100,
            HasDest = true, DestX = 20f, DestY = 0f, DestLabel = "시험 장소", DestJudged = true,
            RunningKey = running, Way = mem, WayNow = new WayNowAt(me, now),
        };
        var st = new MoveRunState(401);
        st.Decide(L(Walk(18, 0, 20)), F(0f), P);
        st.NoteEnd(new WalkEnd { RunKey = "dig:18,0", Status = WalkEndStatus.Failed, Reason = "길 막힘" }, 1, 1f, P);
        var p1 = st.Decide(L(Walk(18, 0, 20), Ctl("wait")), F(5f), P);
        var p2 = st.Decide(L(Walk(18, 0, 20), Ctl("wait")), F(20f), P);
        bool noPathRecorded = false;
        foreach (var r in mem.Live) if (r.Reason == WayReason.NoPath) noPathRecorded = true;
        Check(p1.DestState != null && p1.DestState.Kind == DestStateKind.Resting && p1.DestRestWait
              && !p1.Nothing && p1.Replan && p1.ReplanReason.Contains("잠시 쉬는 중") && !noPathRecorded
              && !p2.Replan,
            $"DST4 Resting: Kind=Resting, Nothing=false, no NoPath, single notice (p1={p1.DestState?.Kind}/{p1.Replan}, p2={p2.Replan}, noPath={noPathRecorded})");

        // Early returns clear Resting
        var stKeep = new MoveRunState(402);
        stKeep.Decide(L(Walk(18, 0, 20)), F(0f), P);
        stKeep.NoteEnd("dig:18,0", 1, "길 막힘", 1f, P);
        var pk = stKeep.Decide(L(Walk(18, 0, 20), Ctl("continue", "other:1")), F(2f, "other:1"), P);
        var stStop = new MoveRunState(403);
        stStop.Decide(L(Walk(18, 0, 20)), F(0f), P);
        stStop.NoteEnd("dig:18,0", 1, "길 막힘", 1f, P);
        var fStop = F(2f, "travel:area:1:3,0"); fStop.Standing = true;
        var ps = stStop.Decide(L(Walk(18, 0, 20), Ctl("stop_action", "travel:area:1:3,0")), fStop, P);
        Check(pk.Rule == "M-하던일유지" && pk.DestState != null && pk.DestState.Kind != DestStateKind.Resting && !pk.DestRestWait
              && ps.Rule == "M-탐색멈춤" && ps.DestState != null && ps.DestState.Kind != DestStateKind.Resting && !ps.DestRestWait,
            $"DST4 early returns clear Resting (keep={pk.DestState?.Kind}, stop={ps.DestState?.Kind})");
    }

    static void Dst5_FenceNoDestHeldAndWiring()
    {
        // DestFence populated when DriftTiles active and exits fenced
        var st = new MoveRunState(501);
        var f1 = new MoveRunFacts { Step = GoalKind.Goto, Now = 0f, X = 50f, Y = 0f, Hp = 100, MaxHp = 100, SeenCells = 100, HasDest = true, DestX = 60f, DestLabel = "시험 장소" };
        st.Decide(L(Ctl("wait")), f1, P);
        var f2 = new MoveRunFacts { Step = GoalKind.Goto, Now = 1f + P.ReplanGapSeconds, X = 48f, Y = 0f, Hp = 100, MaxHp = 100, SeenCells = 101, HasDest = true, DestX = 60f, DestLabel = "시험 장소" };
        var p2 = st.Decide(L(Exit(47, 0, 3, 20, 0), Ctl("wait")), f2, P);
        Check(p2.DestState != null && p2.DestState.Fence.Active && p2.DestState.Fence.FencedExits == 1
              && Math.Abs(p2.DestState.Fence.Nearest - 10f) < 0.1f && Math.Abs(p2.DestState.Fence.Limit - P.DriftTiles) < 0.1f,
            $"DST5 DestFence populated (active={p2.DestState?.Fence.Active}, fenced={p2.DestState?.Fence.FencedExits}, near={p2.DestState?.Fence.Nearest})");

        // No DestHeld field on MoveRunPick
        bool noDestHeld = typeof(MoveRunPick).GetField("DestHeld") == null && typeof(MoveRunPick).GetProperty("DestHeld") == null;

        // Wiring in AIBrain.MoveScript.cs: both MoveDestRow and MoveOthersRound sync r.Way
        string ms = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.MoveScript.cs"));
        string destRowBody = ExtractMethod(ms, "private static void MoveDestRow(");
        string roundBody = ExtractMethod(ms, "private static void MoveOthersRound(");
        Check(noDestHeld
              && destRowBody.Contains("r.Way = AIWayLayer.Facts.FromPlan(way")
              && roundBody.Contains("r.Way = AIWayLayer.Facts.FromPlan(rd.Plan"),
            $"DST5 MoveRunPick has no DestHeld ({noDestHeld}), MoveDestRow & MoveOthersRound sync r.Way");
    }

    static string ExtractMethod(string src, string signature)
    {
        int start = src.IndexOf(signature, StringComparison.Ordinal);
        if (start < 0) return "";
        int open = src.IndexOf('{', start);
        if (open < 0) return "";
        int depth = 0;
        for (int i = open; i < src.Length; i++)
        {
            if (src[i] == '{') depth++;
            else if (src[i] == '}' && --depth == 0) return src.Substring(start, i - start + 1);
        }
        return "";
    }
}
