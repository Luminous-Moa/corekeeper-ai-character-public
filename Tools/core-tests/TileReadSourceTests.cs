// 칸 읽기 빠른 길 3 (2026-11-15, tileread3-impl.md; tileread-review.md 지적 2): the tunnel planner's two tile reads,
// PlanBatch.ReadFact and FrontierJob.Cost (AITunnel.cs), are run in the tileread bench (monocheck/tileread.sh) only as
// copies (TileReadBench.cs ReadFactTiles / FrontierTiles, the NEWREADER branch). These checks hold the real code and the
// copies to the same shape, so a change of either (e.g. the root looked at before the walkable top) fails here even where
// the bench still says IDENTICAL:
//   ReadFact: one Read per cell; the wall first and its return; then Walkable; the first big root only on an unwalkable cell.
//   Cost: one Read; the wall first; then walkable (and not an object's cell).
using System;
using System.IO;

public static class TileReadSourceTests
{
    // the text from `start` to the first `end` after it ("" when either is missing)
    static string Body(string text, string start, string end, int from = 0)
    {
        int a = text.IndexOf(start, from, StringComparison.Ordinal);
        if (a < 0) return "";
        int b = text.IndexOf(end, a + start.Length, StringComparison.Ordinal);
        return b < 0 ? "" : text.Substring(a, b - a);
    }
    // the parts appear in this order, each after the one before
    static bool InOrder(string body, params string[] parts)
    {
        int at = 0;
        foreach (var p in parts) { int i = body.IndexOf(p, at, StringComparison.Ordinal); if (i < 0) return false; at = i + p.Length; }
        return true;
    }
    static int Count(string body, string part)
    {
        int n = 0;
        for (int i = body.IndexOf(part, StringComparison.Ordinal); i >= 0; i = body.IndexOf(part, i + part.Length, StringComparison.Ordinal)) n++;
        return n;
    }

    public static void Run()
    {
        string tun = NoProgressTests.Src("AITunnel.cs").Replace("\r\n", "\n");
        string tunBatch = NoProgressTests.Src("AITunnel.Batch.cs").Replace("\r\n", "\n");
        string bench = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "core-tests", "monocheck", "TileReadBench.cs")).Replace("\r\n", "\n");

        // ---- PlanBatch.ReadFact (the search's and the end validation's tile facts)
        string fact = Body(tunBatch, "private TileFact ReadFact(int2 t, HashSet<int2> blocked, bool cached, byte? mapped = null, byte? mappedWhy = null)", "\n        }\n");
        Program.Check(fact.Length > 0 && Count(fact, "tr.Read(") == 1 && Count(fact, "tr.Read(t, out var cell);") == 1
            && !fact.Contains("tr.Layers(") && !fact.Contains("tr.HasWall(") && !fact.Contains("tr.Walkable(") && !fact.Contains("tr.Top("),
            "TR3a. ReadFact reads its cell once (tr.Read(t, out var cell)); no Layers / HasWall / Walkable / Top of its own");
        Program.Check(InOrder(fact, "if (!f.Known) return f;", "tr.Read(t, out var cell);", "f.Wall = cell.HasWall;", "if (f.Wall)", "var w = cell.Wall;",
                "f.Tileset = w.tileset;", "return f;", "f.Walkable = cell.Walkable;", "if (!f.Walkable)", "if (cell.HasRoot)", "var layer = cell.Root;",
                "f.Break = PathBreak.RootTile; f.Tileset = layer.tileset;", "return f;"),
            "TR3b. ReadFact: the wall first (the last wall's tileset, then return), then the walkable top, the first big root only when not walkable");
        // ---- FrontierJob (shares PlanBatch.ForFrontier / ReadFact / CostOf; zero AIWayLayer references)
        string tunJob = NoProgressTests.Src("AITunnel.Job.cs").Replace("\r\n", "\n");
        int fj = tun.IndexOf("public FrontierJob(World server, Entity player, Func<int2, ObjectID, bool> closeWall, bool allowEdge, int maxFills = MoveRunParams.DefaultDigBlindMaxFills, int fillSig = 0, FillCaps existingFillCaps = null, bool unlimitedWalls = false)", StringComparison.Ordinal);
        string evalCost = fj < 0 ? "" : Body(tun, "private int EvalCost(int2 t, out bool breaks, out bool isWall, out FillKind fillKind)", "\n        }\n", fj);
        string fjStep = fj < 0 ? "" : Body(tun, "public bool Step(int n)", "\n        }\n", fj);
        Program.Check(fj >= 0 && !tun.Contains("public FrontierJob(World server, Entity player, Func<int2, bool> skip)")
            && evalCost.Length > 0 && evalCost.Contains("_batch.Fact(t)") && evalCost.Contains("_batch.CostOf(f, _batch.Damage)")
            && evalCost.Contains("AIWallData.IsExplosive(_server, f.Object)") && evalCost.Contains("_batch.OpensEdge(t)")
            && evalCost.Contains("_nodes") && tun.Contains("public FrontierBlockedCounts Blocked")
            && fjStep.Contains("_batch.BeginReadStep()") && tunBatch.Contains("internal static PlanBatch ForFrontier(")
            && !tun.Contains("AIWayLayer") && !tunBatch.Contains("AIWayLayer") && !tunJob.Contains("AIWayLayer"),
            "TR3c. FrontierJob: single fill-aware ctor sharing PlanBatch.ForFrontier (Fact/CostOf/BeginReadStep/IsExplosive/_nodes/Blocked) with zero AIWayLayer refs");
        // ---- the bench's copies (what the tileread bench runs in their place) keep the same order
        string bFact = Body(bench, "static Fact ReadFactTiles(AITileReader tr, int2 t)", "#else");
        string bCost = Body(bench, "static int FrontierTiles(AITileReader tr, int2 t)", "#else");
        Program.Check(InOrder(bFact, "#if NEWREADER", "tr.Read(t, out var cell);", "f.Wall = cell.HasWall;", "if (f.Wall) { f.Ts = cell.Wall.tileset; return f; }",
                "f.Walkable = cell.Walkable;", "if (!f.Walkable && cell.HasRoot) { f.Root = true; f.Ts = cell.Root.tileset; }") && Count(bFact, "tr.Read(") == 1,
            "TR3d. the bench's ReadFact copy: the same order (one Read, wall and return, walkable, the first root when not walkable)");
        Program.Check(InOrder(bCost, "#if NEWREADER", "tr.Read(t, out var cell);", "if (cell.HasWall) return 100 + cell.Wall.tileset;", "return cell.Walkable ? 1 : -1;") && Count(bCost, "tr.Read(") == 1,
            "TR3e. the bench's FrontierTiles copy: one Read, wall by its tileset, then walkable");
    }
}
