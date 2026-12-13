using System;
using System.Collections.Generic;
using Unity.Mathematics;

// Behavioral tests for 걷기-실행-통합 단계 1a (tile-based ObservedGrid.CountUnknown, AIViewRect.NoveltyRect,
// AIExploreJudge forceNothingNew, ProgressBucket boundaries, and progress consumer transitions).
public static class TravelMapStage1aTests
{
    public static void Run()
    {
        CountUnknownExhaustive();
        NoveltyRectBoundaries();
        ExploreJudgeForceNothingNew();
        ProgressBucketBoundaries();
        ProgressConsumerTransitions();
        KnownVsSeenTileBidirectionalBoundary();
    }

    static void CountUnknownExhaustive()
    {
        var grid = new ObservedGrid();
        var known = new HashSet<(int, int)>();
        void Mark(int x, int y, bool walk)
        {
            grid.Set(new AITravelRules.Cell(x, y), walk);
            known.Add((x, y));
        }

        // Empty rectangles return 0
        Program.Check(grid.CountUnknown(5, 0, 4, 10) == 0 && grid.CountUnknown(0, 5, 10, 4) == 0,
            "TM1a-1 CountUnknown: empty rectangle returns 0");

        // All-missing chunks return full area (including negative coordinates crossing block boundaries -33/-32/-1/0)
        Program.Check(grid.CountUnknown(-35, -35, 70, 70) == 106 * 106,
            "TM1a-2 CountUnknown: missing chunks across >4 chunks (16 blocks) return exact full area");

        // Populate mix of walkable and blocked tiles across multiple chunk boundaries (-33..-32, -1..0, 31..32, 63..64)
        for (int x = -34; x <= 68; x += 3)
            for (int y = -33; y <= 67; y += 5)
                Mark(x, y, (x + y) % 2 == 0);
        // Mark full 3x3 patch around (-32, -32) and (0, 0) with blocked + walkable
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                Mark(-32 + dx, -32 + dy, dx == 0);
                Mark(dx, dy, false);
            }

        int Brute(int x0, int y0, int x1, int y1)
        {
            int n = 0;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (!known.Contains((x, y))) n++;
            return n;
        }

        var boxes = new[]
        {
            (-35, -35, 70, 70),   // 4x4 = 16 chunks (>4 chunks)
            (-33, -33, -31, -31), // negative chunk seam -33/-32
            (-1, -1, 1, 1),       // fully observed (all blocked) -> 0
            (31, 31, 33, 33),     // positive chunk seam 31/32
            (200, -200, 210, -195), // completely unobserved chunks
        };
        bool allMatch = true;
        foreach (var (x0, y0, x1, y1) in boxes)
        {
            int got = grid.CountUnknown(x0, y0, x1, y1);
            int want = Brute(x0, y0, x1, y1);
            if (got != want) allMatch = false;
        }
        Program.Check(allMatch && grid.CountUnknown(-1, -1, 1, 1) == 0,
            "TM1a-3 CountUnknown: matches brute-force across negative seams, blocked tiles, missing chunks, and >4 chunks");
    }

    static void NoveltyRectBoundaries()
    {
        var normal = AIViewRect.NoveltyRect(new float2(10f, -5f), new float2(15f, 8.5f));
        var wantNormal = AIViewRect.Of(new float2(10f, -5f), new float2(13f, 6.5f));
        Program.Check(normal.X0 == wantNormal.X0 && normal.X1 == wantNormal.X1 && normal.Y0 == wantNormal.Y0 && normal.Y1 == wantNormal.Y1,
            "TM1a-4 NoveltyRect: matches AIViewRect.Of(at, half - 2) for normal half-extents");

        var narrowX = AIViewRect.NoveltyRect(new float2(0f, 0f), new float2(1.5f, 8f));
        var narrowY = AIViewRect.NoveltyRect(new float2(0f, 0f), new float2(8f, 1.9f));
        var zero = AIViewRect.NoveltyRect(new float2(0f, 0f), new float2(0f, 0f));
        var grid = new ObservedGrid();
        Program.Check(narrowX.Empty && narrowY.Empty && zero.Empty
            && grid.CountUnknown(narrowX.X0, narrowX.Y0, narrowX.X1, narrowX.Y1) == 0
            && grid.CountUnknown(narrowY.X0, narrowY.Y0, narrowY.X1, narrowY.Y1) == 0,
            "TM1a-5 NoveltyRect: half < 2 on either axis yields empty rect and 0 unknown count");

        // Exact 0 guarantee: all tiles inside NoveltyRect observed -> 0; one missing -> 1
        var r = AIViewRect.NoveltyRect(new float2(5f, 5f), new float2(4f, 4f));
        for (int x = r.X0; x <= r.X1; x++)
            for (int y = r.Y0; y <= r.Y1; y++)
                if (!(x == r.X1 && y == r.Y1)) grid.Set(new AITravelRules.Cell(x, y), true);
        int oneMissing = grid.CountUnknown(r.X0, r.Y0, r.X1, r.Y1);
        grid.Set(new AITravelRules.Cell(r.X1, r.Y1), false);
        int zeroMissing = grid.CountUnknown(r.X0, r.Y0, r.X1, r.Y1);
        Program.Check(oneMissing == 1 && zeroMissing == 0,
            "TM1a-6 NoveltyRect + CountUnknown: 0 iff every tile inside shrunk rect is observed (walkable or blocked)");
    }

    static void ExploreJudgeForceNothingNew()
    {
        var grid = new ObservedGrid();
        // Walkable corridor east to an unobserved frontier at x=6, plus a wall at x=-2 with an observed walkable pocket behind it opening to unobserved at x=-6
        for (int x = -1; x <= 5; x++) grid.Set(new AITravelRules.Cell(x, 0), true);
        grid.Set(new AITravelRules.Cell(-2, 0), false);
        for (int x = -5; x <= -3; x++) grid.Set(new AITravelRules.Cell(x, 0), true);
        // Seal north/south of the room/corridor so frontiers are only at x=6 and x=-6
        for (int x = -5; x <= 5; x++) { grid.Set(new AITravelRules.Cell(x, 1), false); grid.Set(new AITravelRules.Cell(x, -1), false); }

        var at = new AITravelRules.Cell(0, 0);
        var gate = new AITravelRules.Cell(1, 0);
        Func<AITravelRules.Cell, int> wallHits = c => c.X == -2 && c.Y == 0 ? 1 : 0;

        var lookNormal = AIExploreJudge.LookFrom(at, grid, 12, forceNothingNew: false);
        var exitNormal = lookNormal.Exit(gate, c => c.Equals(at));
        var digsNormal = lookNormal.Digs(wallHits);

        var lookForced = AIExploreJudge.LookFrom(at, grid, 12, forceNothingNew: true);
        var exitForced = lookForced.Exit(gate, c => c.Equals(at));
        var digsForced = lookForced.Digs(wallHits);

        var lookRestored = AIExploreJudge.LookFrom(at, grid, 12, forceNothingNew: false);
        var exitRestored = lookRestored.Exit(gate, c => c.Equals(at));

        Program.Check(lookNormal.Walk.New && exitNormal.New && digsNormal.Exists(d => d.New)
            && !lookForced.Walk.New && !exitForced.New && digsForced.TrueForAll(d => !d.New)
            && lookRestored.Walk.New && exitRestored.New,
            "TM1a-7 AIExploreJudge.LookFrom(forceNothingNew): turns Walk.New, Exit.New, and Dig.New false before first Flood and restores when off");
    }

    static void ProgressBucketBoundaries()
    {
        Program.Check(AITravelRules.ProgressBucket(0) == 0
            && AITravelRules.ProgressBucket(15) == 0
            && AITravelRules.ProgressBucket(16) == 1
            && AITravelRules.ProgressBucket(31) == 1
            && AITravelRules.ProgressBucket(32) == 2,
            "TM1a-8 ProgressBucket: exact 16-tile quantization boundaries (15->16, 16->31, 31->32)");
    }

    static void ProgressConsumerTransitions()
    {
        // 1) NoProgressWatch: bucket 0 (15) -> 1 (16) resets window; 1 (16->31) keeps window; 1->2 (31->32) resets
        var np = new NoProgressWatch();
        NoProgressFacts Npf(float t, int obs) => new NoProgressFacts
        {
            at = t, goalKind = GoalKind.Explore, goalRev = 1, seenCells = AITravelRules.ProgressBucket(obs),
            bag = new Dictionary<string, int>()
        };
        np.Note(0f, 0f, 0f, "explore", "travel:area:1:1,0", Npf(0f, 15));
        np.Note(5f, 0f, 0f, "explore", "travel:area:1:1,0", Npf(5f, 15));
        int before16 = np.Count;
        np.Note(10f, 0f, 0f, "explore", "travel:area:1:1,0", Npf(10f, 16));   // 15 -> 16: bucket 0 -> 1 (resets)
        int at16 = np.Count; string reset16 = np.LastReset;
        np.Note(15f, 0f, 0f, "explore", "travel:area:1:1,0", Npf(15f, 31));   // 16 -> 31: bucket stays 1 (window grows)
        int at31 = np.Count;
        np.Note(20f, 0f, 0f, "explore", "travel:area:1:1,0", Npf(20f, 32));   // 31 -> 32: bucket 1 -> 2 (resets)
        int at32 = np.Count; string reset32 = np.LastReset;
        Program.Check(before16 == 2 && at16 == 1 && reset16.Contains("+1") && at31 == 2 && at32 == 1 && reset32.Contains("+1"),
            $"TM1a-9 NoProgressWatch + ProgressBucket: 15->16 resets ({before16}->{at16}, {reset16}), 16->31 keeps ({at31}), 31->32 resets ({at32}, {reset32})");

        // 2) MoveRunState: bucket 16->31 keeps StallSteps/PreferDig; 31->32 resets StallSteps=0 & PreferDig=false
        var mp = MoveRunParams.Default;
        var mr = new MoveRunState(1u);
        List<MoveRow> MRows(int k) => new List<MoveRow> { new MoveRow { Kind = "explore", Key = $"travel:area:{k}:{4 + k},0", ExKey = $"travel:area:{k}:{4 + k},0", ExitMark = AIExploreJudge.ExitNew, Path = 5, Dist = 5f, X = 4 + k, Y = 0 } };
        MoveRunFacts Mrf(float t, int obs) => new MoveRunFacts { Now = t, Step = GoalKind.Explore, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f, SeenCells = AITravelRules.ProgressBucket(obs), X = 0f, Y = 0f };
        mr.Decide(MRows(1), Mrf(0f, 15), mp);
        mr.StallSteps = 2; mr.PreferDig = true;
        mr.Decide(MRows(2), Mrf(1f, 16), mp);   // 15->16 resets
        bool mReset16 = mr.StallSteps == 0 && !mr.PreferDig;
        mr.StallSteps = 2; mr.PreferDig = true;
        mr.Decide(MRows(3), Mrf(2f, 31), mp);   // 16->31 keeps
        bool mKeep31 = mr.StallSteps == 2 && mr.PreferDig;
        mr.Decide(MRows(4), Mrf(3f, 32), mp);   // 31->32 resets
        bool mReset32 = mr.StallSteps == 0 && !mr.PreferDig;
        Program.Check(mReset16 && mKeep31 && mReset32,
            $"TM1a-10 MoveRunState + ProgressBucket: 15->16 resets ({mReset16}), 16->31 keeps ({mKeep31}), 31->32 resets ({mReset32})");

        // 3) GatherScriptState: bucket 16->31 keeps StallSteps/PreferDig; 31->32 resets when _sawGuard is off
        var gp = GatherScriptParams.Default;
        var gs = new GatherScriptState(1u);
        List<GatherRow> GRows(int k) => new List<GatherRow> { new GatherRow { Kind = "explore", Key = $"travel:area:{k}:{4 + k},0", ExitMark = AIExploreJudge.ExitNew, Path = 5, Dist = 5f, X = 4 + k, Y = 0, HasPos = true, ExKey = $"travel:area:{k}:{4 + k},0" } };
        GatherFacts Gf(float t, int obs) => new GatherFacts { Now = t, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f, GoalCount = 0, SeenCells = AITravelRules.ProgressBucket(obs), X = 0f, Y = 0f };
        gs.Decide(GRows(1), Gf(0f, 15), gp);
        gs.StallSteps = 2; gs.PreferDig = true;
        gs.Decide(GRows(2), Gf(1f, 16), gp);   // 15->16 resets
        bool gReset16 = gs.StallSteps == 0 && !gs.PreferDig;
        gs.StallSteps = 2; gs.PreferDig = true;
        gs.Decide(GRows(3), Gf(2f, 31), gp);   // 16->31 keeps
        bool gKeep31 = gs.StallSteps == 2 && gs.PreferDig;
        gs.Decide(GRows(4), Gf(3f, 32), gp);   // 31->32 resets
        bool gReset32 = gs.StallSteps == 0 && !gs.PreferDig;
        Program.Check(gReset16 && gKeep31 && gReset32,
            $"TM1a-11 GatherScriptState + ProgressBucket: 15->16 resets ({gReset16}), 16->31 keeps ({gKeep31}), 31->32 resets ({gReset32})");
    }

    static void KnownVsSeenTileBidirectionalBoundary()
    {
        // Direction 1 (eliminates 4x4 false positive): standing at (0,0) with half=(17.6, 8.5),
        // the 4x4 cell (4,0) has centre (17.5, 1.5) inside view, while tile (19,1) is out of view (19 > 17).
        var viewA = AIViewRect.Of(new float2(0f, 0f), new float2(17.6f, 8.5f));
        bool oldCentreSeenA = AIViewRect.Sees(new float2(0f, 0f), new float2(17.5f, 1.5f), new float2(17.6f, 8.5f));
        bool tileInViewA = viewA.Contains(new int2(19, 1));
        byte mapStateA = tileInViewA ? AIWayRules.MapWalk : AIWayRules.MapUnknown;
        bool newKnownA = AIWayRules.IsCellKnown(false, mapStateA);

        // Direction 2 (eliminates 4x4 false negative): standing at (0,0) with half=(16.5, 8.5),
        // tile (16,1) is inside view (observed as blocked wall or walkable), while 4x4 cell (4,0) centre (17.5, 1.5) is outside view.
        var viewB = AIViewRect.Of(new float2(0f, 0f), new float2(16.5f, 8.5f));
        bool oldCentreSeenB = AIViewRect.Sees(new float2(0f, 0f), new float2(17.5f, 1.5f), new float2(16.5f, 8.5f));
        bool tileInViewB = viewB.Contains(new int2(16, 1));
        bool newKnownBWalk = AIWayRules.IsCellKnown(false, tileInViewB ? AIWayRules.MapWalk : AIWayRules.MapUnknown);
        bool newKnownBBlocked = AIWayRules.IsCellKnown(false, tileInViewB ? AIWayRules.MapBlocked : AIWayRules.MapUnknown);

        // In-view tile passes on seen=true even before map write
        bool inViewPasses = AIWayRules.IsCellKnown(true, AIWayRules.MapUnknown);

        Program.Check(oldCentreSeenA && !tileInViewA && !newKnownA
            && !oldCentreSeenB && tileInViewB && newKnownBWalk && newKnownBBlocked
            && inViewPasses,
            "TM1a-12 Known vs 4x4 SeenTile bidirectional boundary: centre-only out-of-view tile is unknown; edge tile outside 4x4 centre is known (walk & blocked); in-view always passes");
    }
}
