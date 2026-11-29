// K3BW: 제작K3-기지벽 (2026-11-16, review-g1-3 D4; work/2026-11/2026-11-16-제작K3-기지벽.md). Before, K3Rule screened base walls on the
// remembered way only: an ore in view behind a base wall opened the K3 gather step, which the gather side's G-1 (HandBaseOut) then
// left out — 240 s of exploring, twice per blocked step (MaxPerBlock), nothing asked upward. Now the ores in view are read as the
// gather step's rows (AIBrain.K3SeenRow → GatherRow.BaseWalls / BaseCell) and K3Rule.PickSeen leaves out what GatherScriptState.BaseCut
// leaves out (nothing while trapped in a base); all left out → as with no ore in view (the remembered way read; none / base walls → no).
// K3 reads the observed walls after its preliminary checks.
using System;
using System.Collections.Generic;

public static class K3BaseWallTests
{
    static K3Facts Base() => new K3Facts
    {
        Step = "craft CopperHelm 1 station:Anvil@1,0", StepNo = 1, PlanCount = 2, Why = "실행기 막힘: 재료 부족", Source = "llm:a#1",
        Short = new List<K3ShortRow> { new K3ShortRow { Item = "CopperBar", Missing = 3, Raw = "CopperOre", Per = 1, RawNeed = 3, Smelted = true } },
        Hp = 100, HpMax = 100, Enemies = 0, Pick = "CopperMiningPick",
    };
    // an ore in view with its gather row's base wall facts (-1: not read)
    static K3SeenOre Ore(int x, int y, double d, int walls, int cell) => new K3SeenOre { X = x, Y = y, Dist = d, Row = new GatherRow { BaseWalls = walls, BaseCell = cell } };

    public static void Run() { Rule(); MissingRows(); Stand(); Reads(); Wiring(); }

    static void Rule()
    {
        // 1. the only ores in view are behind a base wall (one breaks a ring wall, one is a perimeter cell) → not opened at once; read
        var f = Base(); f.SeenDist = 6; f.SeenX = -72; f.SeenY = 26;   // what K3Collect sets as before (the nearest in view)
        f.Seen = new List<K3SeenOre> { Ore(-72, 26, 6, 2, 0), Ore(-73, 26, 7.5, 0, 1) };
        var pre = K3Rule.Pre(f);
        Program.Check(pre.Verdict == K3Verdict.Read && !f.SeenDist.HasValue && f.SeenCut == 2,
            $"K3BW: ores in view only behind base walls → not decided at once (the remembered way is read, as with none in view) ({pre.Verdict} {pre.Line}, cut {f.SeenCut})");
        // nothing remembered (or the read finds no way) → no: the stop as before (give-first, the goal_stalled report upward)
        var nw = K3Flow.Start(f, new RememberedWayJob(new GatherWayFact { Found = false, Why = "기억한 광석 없음" }));
        Program.Check(nw.Verdict == K3Verdict.No && nw.Line == "way" && nw.Why.Contains("보이는 CopperOre 2곳은") && nw.Why.Contains("기지 벽"),
            $"K3BW: … and nothing remembered → no 'way', the ores left out said ({nw.Why})");
        // the remembered way breaks base walls too → no 'basewall' (as before for that way)
        f.Way = new GatherWayFact { Found = true, TileX = -80, TileY = 20, Walk = 20, Walls = 3, Hits = 6, Cost = 23, Durability = 300, BaseWalls = 1 };
        var bw = K3Rule.Final(f);
        Program.Check(bw.Verdict == K3Verdict.No && bw.Line == "basewall" && bw.Why.Contains("2곳은"), $"K3BW: … the remembered way breaks base walls too → no 'basewall' ({bw.Why})");
        // a remembered ore with a clean way → that one (the gather step goes there too: its Q1 line bw passes it)
        f.Way.BaseWalls = 0;
        var mem = K3Rule.Final(f);
        Program.Check(mem.Verdict == K3Verdict.Yes && mem.Place == "기억" && mem.X == -80, $"K3BW: … a remembered ore with a clean way → yes there, not the walled-in one in view ({mem.Why})");
        var json = K3Json.Facts(f, bw, "");
        Program.Check(json.Contains("\"보임\":null") && json.Contains("\"보임기지벽뺌\":2") && json.Contains("\"기지갇힘\":false"), "K3BW record: 보임 null, 보임기지벽뺌 2, 기지갇힘 false");

        // 2. one ore in view inside (its way breaks no base wall), farther than the walled one → opened toward that one
        var g = Base(); g.Seen = new List<K3SeenOre> { Ore(-72, 26, 6, 2, 0), Ore(-79, 33, 9.5, 0, 0) };
        var y = K3Rule.Pre(g);
        Program.Check(y.Verdict == K3Verdict.Yes && y.Place == "보임" && y.X == -79 && y.Y == 33 && y.Cost == 9.5 && g.SeenCut == 1,
            $"K3BW: one ore in view inside the walls (9.5 tiles) beside one behind them (6) → yes, the inside one ({y.Why})");
        // the order given does not matter (nearest first)
        var g2 = Base(); g2.Seen = new List<K3SeenOre> { Ore(-79, 33, 9.5, 0, 0), Ore(-77, 30, 8, 0, 0), Ore(-72, 26, 6, 0, 1) };
        var y2 = K3Rule.Pre(g2);
        Program.Check(y2.Verdict == K3Verdict.Yes && y2.X == -77 && g2.SeenCut == 1, "K3BW: the nearest the gather step keeps (8 tiles), the perimeter cell (6) left out");

        // 3. trapped in a base (no way out on foot): the gather side leaves nothing out (it digs out) → the nearest as before
        var tr = Base(); tr.BaseTrapped = true; tr.Seen = new List<K3SeenOre> { Ore(-72, 26, 6, 2, 1) };
        var yt = K3Rule.Pre(tr);
        Program.Check(yt.Verdict == K3Verdict.Yes && yt.X == -72 && tr.SeenCut == 0, "K3BW: trapped in a base → the walled ore in view is kept (the gather step digs out to it)");

        // 4. rows not read (-1) or 0 → never left out (the gather side's BaseCut false)
        var nr = Base(); nr.Seen = new List<K3SeenOre> { Ore(-72, 26, 6, -1, -1), Ore(-79, 33, 9, 0, 0) };
        var yn = K3Rule.Pre(nr);
        Program.Check(yn.Verdict == K3Verdict.Yes && yn.X == -72 && nr.SeenCut == 0, "K3BW: a row not read (-1) is not left out (as the gather side)");

        // 5. the same predicate on both sides: what K3 leaves out is exactly what the gather side's BaseCut leaves out
        bool same = true;
        foreach (var w in new[] { -1, 0, 1, 3 }) foreach (var c in new[] { -1, 0, 1 })
        {
            var h = Base(); h.Seen = new List<K3SeenOre> { Ore(1, 1, 5, w, c) }; K3Rule.Pre(h);
            same &= (h.SeenCut == 1) == GatherScriptState.BaseCut(h.Seen[0].Row) && h.SeenDist.HasValue == !GatherScriptState.BaseCut(h.Seen[0].Row);
        }
        Program.Check(same, "K3BW: left out ⇔ GatherScriptState.BaseCut of the same row (BaseWalls × BaseCell, -1 · 0 · >0)");
    }

    // K3SeenBase retains the nearest observed ore if it cannot read the base walls.
    static void MissingRows()
    {
        // A failed wall read gives no rows (f.Seen null) → SeenDist as before: the walled ore in view opens K3 as it did
        var f = Base(); f.SeenDist = 6; f.SeenX = -72; f.SeenY = 26;
        var s = K3Rule.Pre(f);
        Program.Check(s.Verdict == K3Verdict.Yes && s.Place == "보임" && s.X == -72 && f.SeenCut == 0, $"K3BW missing rows: no rows given → the nearest ore in view as before ({s.Why})");
        var json = K3Json.Facts(f, s, "");
        Program.Check(json.Contains("\"보임기지벽뺌\":0"), "K3BW missing rows record: 보임기지벽뺌 0");
    }

    // 검수 M1: a wall ore the body stands next to on foot is the gather side's 'mine' row — its own cell only, no plan, BaseWalls -1.
    // The scene: the body in a base, an ore outside reached on foot through the door; the planner's dig would break one ring wall
    // (cheaper than the door's step cost) — the gather step mines it standing, so K3 keeps it too
    static void Stand()
    {
        bool dug = false;
        var door = K3Rule.SeenRow(true, () => 0, r => { dug = true; r.BaseWalls = 1; r.BaseCell = 0; });
        Program.Check(!dug && door.BaseWalls == -1 && door.BaseCell == 0 && !GatherScriptState.BaseCut(door),
            $"K3BW M1: an ore stood next to on foot (through the base door) → a 'mine' row: no dig plan, BaseWalls -1, its cell not on a perimeter ({door.BaseWalls}/{door.BaseCell})");
        var f = Base(); f.Seen = new List<K3SeenOre> { new K3SeenOre { X = -70, Y = 30, Dist = 8, Row = door } };
        var y = K3Rule.Pre(f);
        Program.Check(y.Verdict == K3Verdict.Yes && y.Place == "보임" && y.X == -70 && f.SeenCut == 0, $"K3BW M1: … not left out — K3 opens toward it, as the gather step mines it ({y.Why})");
        var ring = K3Rule.SeenRow(true, () => 1, r => { dug = true; });
        Program.Check(!dug && ring.BaseCell == 1 && GatherScriptState.BaseCut(ring), "K3BW M1: an ore stood next to that is itself a perimeter cell → left out (the mine row's BaseCell)");
        var dig = K3Rule.SeenRow(false, () => 0, r => { dug = true; r.BaseWalls = 1; r.BaseCell = 0; });
        Program.Check(dug && dig.BaseWalls == 1 && GatherScriptState.BaseCut(dig), "K3BW M1: an ore not stood next to → its dig way read (1 base wall) → left out");
    }

    // 검수 L4 · L2: the reads — none while trapped (cost only), nearest first until one kept, at most SeenBaseTries
    static void Reads()
    {
        int reads = 0;
        GatherRow Cut(K3SeenOre s) { reads++; return new GatherRow { BaseWalls = 1, BaseCell = 0 }; }
        var four = new List<K3SeenOre> { new K3SeenOre { X = 4, Dist = 9 }, new K3SeenOre { X = 1, Dist = 3 }, new K3SeenOre { X = 2, Dist = 5 }, new K3SeenOre { X = 3, Dist = 7 } };
        var tr = K3Rule.ReadSeen(four, true, Cut);
        Program.Check(reads == 0 && tr.Count == 1 && tr[0].X == 1 && tr[0].Row.BaseWalls == -1, $"K3BW L4: trapped in a base → no read at all (no plan, no flood), the nearest alone ({reads} reads)");
        reads = 0; var all = K3Rule.ReadSeen(four, false, Cut);
        Program.Check(reads == K3Params.SeenBaseTries && all.Count == 3 && all[0].X == 1 && all[2].X == 3, $"K3BW L2: all walled → at most {K3Params.SeenBaseTries} reads, nearest first ({reads})");
        reads = 0; var two = K3Rule.ReadSeen(four, false, s => { reads++; return s.X == 2 ? new GatherRow { BaseWalls = 0, BaseCell = 0 } : new GatherRow { BaseWalls = 2 }; });
        Program.Check(reads == 2 && two.Count == 2 && two[1].X == 2, "K3BW: the reads stop at the first one kept");
        // 검수 L1: the screens alone, before any read
        var hp = Base(); hp.Hp = 10;
        Program.Check(K3Rule.Screens(hp)?.Line == "hp" && K3Rule.Screens(Base()) == null, "K3BW L1: Screens says the screens' no (hp) and null when none says no");
    }

    // code lines only (a commented-out line passes no wiring check: 검수 L4), each trimmed
    static string Code(string src)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var line in src.Split('\n')) { var t = line.Trim(); if (t.Length == 0 || t.StartsWith("//", StringComparison.Ordinal)) continue; sb.Append(t).Append('\n'); }
        return sb.ToString();
    }

    static void Wiring()
    {
        string Src(string f) => Code(System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n"));
        string k3 = Src("AIPlanner.CraftK3.cs"), bw = Src("AIBrain.BaseWalls.cs"), gs = Src("AIBrain.GatherScript.cs"), gsc = Src("Core/AIGatherScript.cs"), core = Src("Core/AICraftK3.cs"),
            cand = Src("AIBrain.Candidates.cs"), loop = Src("AIBrain.Loop.cs"), watch = Src("Core/AIPerfWatch.cs");
        // 검수 L1: only after the screens, in its own watched PERF section; the collect gives the ores, it does not read them
        string blocked = k3.Substring(Math.Max(0, k3.IndexOf("private static bool K3Blocked(", StringComparison.Ordinal)));
        int col = blocked.IndexOf("var f = K3Collect(server, player, st, why, source, out var seenAll, out var obs);", StringComparison.Ordinal),
            gate = blocked.IndexOf("if (seenAll.Count > 0 && K3Rule.Screens(f) == null)\nusing (AIFrameProf.S(\"planner.k3.seen\")) K3SeenBase(server, player, f, seenAll, obs);", StringComparison.Ordinal),
            pre = blocked.IndexOf("var pre = K3Rule.Pre(f);", StringComparison.Ordinal);
        Program.Check(col >= 0 && gate > col && pre > gate && !k3.Contains("K3SeenBase(server, player, f, seen);") && watch.Contains("\"planner.k3.seen\""),
            "K3BW wiring L1: K3Blocked reads the ores in view after K3Collect, only when the screens say nothing, inside the watched PERF section planner.k3.seen, before Pre");
        Program.Check(k3.Contains("var l = K3Rule.ReadSeen(seen, trapped, s =>") && k3.Contains("return AIBrain.K3SeenRow(server, player, new int2(s.X, s.Y), reach, bases, plans, isWall);") && k3.Contains("var isWall = AIBrain.BaseWallReader(server);")
            && k3.Contains("try { trapped = AIBrain.K3BaseTrapped(server, player, plans); }") && k3.Contains("if (reach == null) { try { reach = AIBrain.K3StandReach(server, player, o); }"),
            "K3BW wiring: K3SeenBase reads by K3Rule.ReadSeen (trapped: none), each row by the gather side's reads, the walk flood made once on the first read");
        // 검수 M1: the stand test is the build's own (one function), the flood the build's own (its lengths kept apart)
        Program.Check(cand.Contains("bool StandReachable(int2 w) => StandReachableIn(reach, w);") && bw.Contains("internal static bool StandReachableIn(HashSet<int2> reach, int2 w)")
            && loop.Contains("private static HashSet<int2> ReachableInView(AITileReader tr, AIObservation o, int2 me, HashSet<int2> objBlocked)") && cand.Contains("reach = ReachableInView(tr, o, me, objBlocked);")
            && bw.Contains("=> K3Rule.SeenRow(reach != null && StandReachableIn(reach, tile),") && bw.Contains("() => BasePlanMap.PerimeterCount(new List<(int x, int y)> { (tile.x, tile.y) }, plans, isWall),")
            && bw.Contains("try { return ReachableInView(new AITileReader(server), o, AIEdge.StandTile(server, o.pos), AIObjects.BlockedInView(server, player, out _)); }")
            && bw.Contains("finally { _reachDist.Clear(); foreach (var kv in keep) _reachDist[kv.Key] = kv.Value; }"),
            "K3BW wiring M1: K3's ore in view stood next to by the build's own test and flood (the build's walk lengths put back) → the mine row (its own cell only)");
        Program.Check(bw.Contains("DigRowBase(server, player, plan, t.tile, bases, plans, rows[i], isWall);") && bw.Contains("DigRowBase(server, player, plan, tile, bases, plans, row, isWall);")
            && bw.Contains("GatherBaseTrapped(server, player, plans, f);"),
            "K3BW wiring: the gather rows and K3's ore in view fill their base wall facts by one function (DigRowBase); trapped by GatherBaseTrapped");
        // a K3 step fills the hand facts with or without gatherhand
        Program.Check(gs.Contains("if (AITestSwitches.GatherHand || Goal.fromAbove) GatherHandFill(") && gsc.Contains("bool hand = f.Hand;\nif (hand) stepNote += HandBaseOut("),
            "K3BW wiring: the gather side cuts at a K3 step (any gatherhand)");
        int pick = core.IndexOf("\nPickSeen(f);", StringComparison.Ordinal), at = core.IndexOf("\nif (f.SeenDist.HasValue) return Final(f);", StringComparison.Ordinal);
        Program.Check(pick > 0 && at > pick, "K3BW wiring: K3Rule.Pre picks the ore in view before deciding on it (a code line, not a comment)");
    }
}
