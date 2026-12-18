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

        // ---- PlanBatch.ReadFact (in-view live read vs out-of-view memory-only path)
        string fact = Body(tunBatch, "private TileFact ReadFact(int2 t, HashSet<int2> blocked, HashSet<int2> occupied, TileFact? validated = null)", "\n        }\n");
        string seenPart = Body(fact, "if (f.Seen)\n            {", "\n            }\n");
        int seenEnd = fact.IndexOf("\n            }\n", StringComparison.Ordinal);
        string oovPart = seenEnd >= 0 ? fact.Substring(seenEnd) : "";
        Program.Check(fact.Length > 0 && Count(fact, "tr.Read(") == 1 && Count(seenPart, "tr.Read(t, out var cell);") == 1
            && !oovPart.Contains("tr.Read(") && !fact.Contains("tr.Layers(") && !fact.Contains("tr.HasWall(") && !fact.Contains("tr.Walkable(") && !fact.Contains("tr.Top("),
            "TR3a. ReadFact calls tr.Read once inside if (f.Seen) only; out-of-view branch makes 0 tr.Read calls");
        Program.Check(InOrder(seenPart, "tr.Read(t, out var cell);", "if (cell.HasWall)", "PopulateWallFact(ref f, cell.Wall.tileset);",
                "return f;", "f.Walkable = cell.Walkable;", "if (!f.Walkable)", "if (cell.HasRoot)", "PopulateRootFact(ref f, cell.Root.tileset);", "return f;")
            && oovPart.Contains("AITravel.TryGetObservedTile(t, out var obs)"),
            "TR3b. ReadFact in-view reads wall -> walkable -> root/fill; out-of-view builds TileFact from AITravel.TryGetObservedTile");
        // ---- FrontierJob (shares PlanBatch.ForFrontier / ReadFact / CostOf; zero AIWayLayer references)
        string tunJob = NoProgressTests.Src("AITunnel.Job.cs").Replace("\r\n", "\n");
        int fj = tun.IndexOf("public FrontierJob(World server, Entity player, Func<int2, ObjectID, bool> closeWall, bool allowEdge, int maxFills = MoveRunParams.DefaultDigBlindMaxFills, int fillSig = 0, FillCaps existingFillCaps = null, bool unlimitedWalls = false)", StringComparison.Ordinal);
        string evalCost = fj < 0 ? "" : Body(tun, "private int EvalCost(int2 t, out bool breaks, out bool isWall, out FillKind fillKind)", "\n        }\n", fj);
        string fjStep = fj < 0 ? "" : Body(tun, "public bool Step(int n, double maxMs = 0)", "\n        }\n", fj);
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

        // ---- TR3f: Static audit of all out-of-view tr.Read removal sites and LayerSig visibility guard
        string exp = NoProgressTests.Src("AIBrain.Candidates.Explore.cs").Replace("\r\n", "\n");
        string pol = NoProgressTests.Src("AIWayLayer.Policy.cs").Replace("\r\n", "\n");
        string wmem = NoProgressTests.Src("AIWayLayer.Memory.cs").Replace("\r\n", "\n");
        string hc = NoProgressTests.Src("AIHomeCost.cs").Replace("\r\n", "\n");
        string tsk = NoProgressTests.Src("AITunnelSkill.cs").Replace("\r\n", "\n");
        string fcg = NoProgressTests.Src("AIFillCrossGame.cs").Replace("\r\n", "\n");
        string share = NoProgressTests.Src("AIPlanner.Share.cs").Replace("\r\n", "\n");
        string hcMap = Body(hc, "internal static int Map(int2 t)", "\n    }\n");
        string nearWalls = Body(fcg, "public static Dictionary<string, int> NearWalls(int x, int y)", "\n    }\n");
        string layerSig = Body(wmem, "static long LayerSig(bool bodyKnown, int x, int y)", "\n        }\n");
        string trapCell = Body(pol, "private static bool CanPassTrappedCell(", "\n    }\n");
        string stepOf = Body(exp, "Func<AITravelRules.Cell, AIExploreJudge.DigStep> stepOf = c =>", "\n            };");
        Program.Check(
            hcMap.Length > 0 && !hcMap.Contains("tr.Read") && hcMap.Contains("AITravel.TryGetObservedTile(t, out var obs)")
            && InOrder(hcMap, "if (obs.WaterOverGround) return -1;", "AIEdge.PassDoorTile(t)")
            && InOrder(oovPart, "if (waterOverGround)", "if (why == AIMapWhy.Wall)", "bool passDoor = AIEdge.PassDoorTile(t);")
            && nearWalls.Length > 0 && !nearWalls.Contains("tr.Read") && !nearWalls.Contains("new AITileReader") && nearWalls.Contains("AITravel.TryGetObservedTile")
            && InOrder(share, "AITravel.ObserveView(server, player, true);", "AIFillCrossGame.NearWalls(dx, dy)")
            && !tsk.Contains("KindAt(") && tsk.Contains("_kindFails.AnyOff && _kindFails.Off(k)") && tunJob.Contains("banFill(t, f.Fill)")
            && tsk.Contains("AIVision.CanSee(pos, p.path[i]) ? tr.HasWall(p.path[i], out _, out _, out _) : AITravel.MapWhy(p.path[i]) == AIMapWhy.Wall")
            && exp.Contains("if (AIVision.CanSee(o.pos, f.t))") && exp.Contains("mapWhy == AIMapWhy.Wall")
            && stepOf.Contains("if (AIVision.CanSee(o.pos, t))") && stepOf.Contains("AITravel.TryGetObservedTile(t, out var obs)")
            && trapCell.Contains("bool seen = AIVision.CanSee(pos, (float2)t, halfView);") && trapCell.IndexOf("bool seen =", StringComparison.Ordinal) < trapCell.IndexOf("tr.Read(", StringComparison.Ordinal)
            && trapCell.Contains("AITravel.TryGetObservedTile(t, out var obs)")
            && layerSig.Length > 0 && InOrder(layerSig, "if (!bodyKnown) return 0;", "if (!AIVision.CanSee(me, p)) return 0;", "new AITileReader(server).Read("),
            "TR3f. all navigation/explore consumers and LayerSig guard tr.Read with AIVision.CanSee, and ReadFact/AIHomeCost check terrain before PassDoorTile");
    }
}
