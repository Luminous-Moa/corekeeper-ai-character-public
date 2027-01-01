// BaseAreaReadTests — 기지범위LLM S2 (Core/AIBaseAreaScan.cs; the game side AIBaseAreaRead.cs): the rules of the game read
// without Unity — tiles and objects to area-input codes and kinds, the load verdict written into the dump, the read split over
// frames, the dump file as judge-run reads it, and the wiring (only '/ai basearea dump' reaches the new code; ObjectsInWindow's
// old call is the same call).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

public static class BaseAreaReadTests
{
    public static void Run() { Codes(); Kinds(); LowFixes(); Frames(); Overlay(); Verdict(); World(); DumpFile(); Rails(); Wiring(); }

    static AreaCell Ground => new AreaCell { loaded = true };
    static AreaCell Wall(string set) => new AreaCell { loaded = true, wall = true, wallTileset = set };

    static void Codes()
    {
        var wc = new List<string>();
        foreach (var (set, want) in new[] { ("Dirt", '#'), ("Stone", '#'), ("Clay", '#'), ("Obsidian", '#'), ("DarkStone", '#'), ("Explosive", '#'), ("", '#'), (null, '#'),
                                            ("BaseBuildingWood", 'B'), ("BaseBuildingStone", 'B'), ("BasebuildingGleamWood", 'B'), ("BaseBuildingExcavation", 'B'), ("Glass", 'B'), ("GlassBlue", 'B'),
                                            ("DesertTemple", 'S'), ("DesertTemple2", 'S'), ("City", 'S'), ("LarvaHive", 'S'), ("Alien", 'S'), ("Excavation", 'S'), ("ExcavationVoid", 'S'), ("ExcavationBorder", 'S') })
            if (AIBaseAreaScan.WallCode(set) != want) wc.Add($"{set}:{AIBaseAreaScan.WallCode(set)}");
        Program.Check(wc.Count == 0, $"BASEAREAREAD codes: wall tilesets — natural / placed dirt and stone '#', BaseBuilding* (any case) and Glass* 'B', structure-only 'S' ({string.Join(" ", wc)})");

        var cases = new List<(string what, AreaCell c, char want)>
        {
            ("not loaded", new AreaCell { loaded = false, wall = true, wallTileset = "Dirt" }, '?'),
            ("dirt wall", Wall("Dirt"), '#'),
            ("made wall", Wall("BaseBuildingWood"), 'B'),
            ("temple wall", Wall("DesertTemple"), 'S'),
            ("great wall", new AreaCell { loaded = true, greatWall = true }, 'S'),
            ("bare (the reader's default tile: an Obsidian wall)", new AreaCell { loaded = true, bare = true, wall = true, wallTileset = "Obsidian" }, '#'),
            ("wall over a floor", new AreaCell { loaded = true, wall = true, wallTileset = "Stone", floor = true }, '#'),
            ("fence", new AreaCell { loaded = true, fence = true }, 'f'),
            ("fence on a floor", new AreaCell { loaded = true, fence = true, floor = true }, 'f'),
            ("lava", new AreaCell { loaded = true, lava = true }, '^'),
            ("pit", new AreaCell { loaded = true, pit = true }, '^'),
            ("water", new AreaCell { loaded = true, water = true }, '~'),
            ("spawn pad", new AreaCell { loaded = true, spawnPad = true }, 'N'),
            ("immune", new AreaCell { loaded = true, immune = true, floor = true }, 'N'),
            ("laid floor (a bridge on water reads its top: not water)", new AreaCell { loaded = true, floor = true }, '='),
            ("ground", Ground, '.'),
        };
        var bad = new List<string>();
        foreach (var k in cases) { char c = AIBaseAreaScan.Code(k.c); if (c != k.want || AreaInput.Codes.IndexOf(c) < 0) bad.Add($"{k.what}={c}"); }
        Program.Check(bad.Count == 0, $"BASEAREAREAD codes: one tile's code ({cases.Count} cases: '?' first, walls over all on the tile, fence, lava/pit, water, spawn pad / immune, floor, ground){(bad.Count > 0 ? ": " + string.Join(", ", bad) : "")}");
    }

    static void Kinds()
    {
        var cases = new List<(string what, string got, string want)>
        {
            ("KindOf's chest stays", AIBaseAreaScan.Kind("chest", true, false, false, false, false, true), "chest"),
            ("station", AIBaseAreaScan.Kind("station", true, false, false, false, false, true), "station"),
            ("light", AIBaseAreaScan.Kind("light", true, false, false, false, false, true), "light"),
            ("pot", AIBaseAreaScan.Kind("pot", true, false, false, false, false, true), "pot"),
            ("statue", AIBaseAreaScan.Kind("statue", false, false, false, false, false, false), "statue"),
            ("door", AIBaseAreaScan.Kind("door", true, false, false, false, false, false), "door"),
            ("owndoor", AIBaseAreaScan.Kind("owndoor", true, false, false, false, false, true), "owndoor"),
            ("core", AIBaseAreaScan.Kind("core", false, false, false, false, false, false), "core"),
            ("a chest with a bed's mark keeps KindOf's word", AIBaseAreaScan.Kind("chest", true, true, false, false, false, true), "chest"),
            ("bed", AIBaseAreaScan.Kind("object", true, true, false, false, false, true), "bed"),
            ("a sown crop on tilled ground (not crafted: the tilling is the trace)", AIBaseAreaScan.Kind("object", true, false, true, true, false, false), "plant"),
            ("a planter box", AIBaseAreaScan.Kind("object", true, false, false, false, AIBaseAreaScan.IsPlanterName("PlanterBox"), true), "plant"),
            ("a wild plant (untilled ground)", AIBaseAreaScan.Kind("object", true, false, true, false, false, true), "object"),
            ("another PlaceablePrefab someone can make", AIBaseAreaScan.Kind("object", true, false, false, false, false, true), "placeable"),
            ("a collider that is no PlaceablePrefab (a boss statue, a rock)", AIBaseAreaScan.Kind("object", false, false, false, false, false, true), "object"),
            ("no kind", AIBaseAreaScan.Kind(null, true, false, false, false, false, true), "placeable"),
            // 검수 반영 높음 1: nobody can make it → 기타 물체, whatever KindOf's name rule said
            ("a PlaceablePrefab nobody makes", AIBaseAreaScan.Kind("object", true, false, false, false, false, false), "object"),
            ("a table by name nobody makes (RuinsTable)", AIBaseAreaScan.Kind("station", true, false, false, false, false, false), "object"),
            ("a lamp by name nobody makes", AIBaseAreaScan.Kind("light", true, false, false, false, false, false), "object"),
            ("a chest by name nobody makes (a boss chest)", AIBaseAreaScan.Kind("chest", true, false, false, false, false, false), "object"),
            ("a bed nobody makes", AIBaseAreaScan.Kind("object", true, true, false, false, false, false), "object"),
            ("a planter nobody makes", AIBaseAreaScan.Kind("object", true, false, false, false, true, false), "object"),
            ("a pot nobody makes", AIBaseAreaScan.Kind("pot", true, false, false, false, false, false), "object"),
        };
        var bad = new List<string>();
        foreach (var k in cases) if (k.got != k.want) bad.Add($"{k.what}: {k.got}");
        Program.Check(bad.Count == 0 && !AIBaseAreaScan.IsPlanterName("DecorativePot") && !AIBaseAreaScan.IsPlanterName(null),
            $"BASEAREAREAD kinds: KindOf's kinds stay for what someone can make; its 'object' sorts into bed · plant (tilled or a planter) · placeable · object; nobody can make it → object ({cases.Count} cases){(bad.Count > 0 ? ": " + string.Join("; ", bad) : "")}");
        // the person's-trace split of S1 (impl-s1 9장): the new kinds are traces, 'object' is not
        Program.Check(AIBaseAreaMap.HumanKinds.Contains("bed") && AIBaseAreaMap.HumanKinds.Contains("plant") && AIBaseAreaMap.HumanKinds.Contains("placeable") && !AIBaseAreaMap.HumanKinds.Contains("object") && !AIBaseAreaMap.HumanKinds.Contains("statue"),
            "BASEAREAREAD kinds: bed, plant, placeable are a person's trace in S1's zones; object and statue are not");
        var need = new List<string>(); foreach (var k in AIBaseAreaMap.HumanKinds) if (!AIBaseAreaScan.NeedsCraft(k)) need.Add(k);
        Program.Check(need.Count == 0, $"BASEAREAREAD kinds: every person's kind of S1 needs a maker ({string.Join(",", need)})");
        Craftables();
    }

    // 검수 반영 높음 1 on the game's own data: the recipe catalogue of the KG graph (fixtures/basearea/craftable-26332184.txt, the
    // same rule as AIObjects.Craftable: hand recipes + station recipe lists); KindOf's kind by its name rules given by hand
    static void Craftables()
    {
        var made = new HashSet<string>(StringComparer.Ordinal);
        foreach (var l in File.ReadAllLines(Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "basearea", "craftable-26332184.txt")))
            if (l.Length > 0 && l[0] != '#') made.Add(l.Trim());
        string K(string id, string mapKind) => AIBaseAreaScan.Kind(mapKind, true, false, false, false, AIBaseAreaScan.IsPlanterName(id), made.Contains(id));
        bool Human(string id, string mapKind, bool scene = false) => AIBaseAreaMap.HumanKinds.Contains(K(id, mapKind)) && !scene;
        var notHuman = new[] { ("WoodenDestructible", "object"), ("CopperOreBoulder", "object"), ("TinOreBoulder", "object"), ("IronOreBoulder", "object"), ("ScarletOreBoulder", "object"), ("SolariteOreBoulder", "object"),
                               ("Stalagmite", "object"), ("OasisStalagmite", "object"), ("RuinsPiece1", "object"), ("RuinsPiece2", "object"), ("RuinsPiece3", "object"), ("RuinsPiece4", "object"),
                               ("RuinsTable", "station"), ("GrimyStoneTable", "station"), ("NatureDestructible", "object"), ("BrokenStonePillar", "object") };
        var wrong = new List<string>(); foreach (var (id, k) in notHuman) if (Human(id, k)) wrong.Add(id);
        bool none = true; foreach (var id in made) if (id.EndsWith("OreBoulder", StringComparison.Ordinal) || id.StartsWith("RuinsPiece", StringComparison.Ordinal) || id.EndsWith("Destructible", StringComparison.Ordinal)) none = false;
        Program.Check(made.Count > 400 && wrong.Count == 0 && none,
            $"BASEAREAREAD craftable: the review's natural objects are no person's trace (WoodenDestructible, *OreBoulder, Stalagmite, RuinsPiece*, RuinsTable …: nobody makes them; catalogue {made.Count} ids){(wrong.Count > 0 ? ": " + string.Join(",", wrong) : "")}");
        Program.Check(Human("InventoryChest", "chest") && Human("WoodenWorkBench", "station") && Human("Torch", "light") && K("Bed", "object") == "placeable" && made.Contains("Bed") && made.Contains("CookingPot"),
            "BASEAREAREAD craftable: the wooden chest (InventoryChest), the workbench and the torch are a person's trace; Bed and CookingPot are in the catalogue");
        // 남김 (impl-s2 검수 반영): StoneLantern is in the game's recipe lists (crafted at PassageCraftingStatue) — the catalogue cannot
        // tell the natural one; only its scene mark can. Pinned here as it is.
        Program.Check(made.Contains("StoneLantern") && Human("StoneLantern", "light") && !Human("StoneLantern", "light", scene: true),
            "BASEAREAREAD craftable (남김): StoneLantern is craftable in the game data, so an unmarked one counts as a light; with the scene mark it does not");
    }

    // 검수 반영 낮음 1·3·5: the tile type table (ancientCrystal / bigRoot block, rail / circuitPlate are laid floor) and the
    // frame's work outside Step counted in that frame
    static void LowFixes()
    {
        AreaCell L(params int[] types) { var c = new AreaCell { loaded = true }; foreach (int t in types) AIBaseAreaScan.Layer(ref c, t); return c; }
        var cases = new List<(string what, AreaCell c, char want)>
        {
            ("ancient crystal", L(46, AIBaseAreaScan.TileAncientCrystal), '#'),
            ("big root", L(46, AIBaseAreaScan.TileBigRoot), '#'),
            ("rail", L(46, AIBaseAreaScan.TileRail), '='),
            ("circuit plate", L(46, AIBaseAreaScan.TileCircuitPlate), '='),
            ("ancient circuit plate (63, natural): ground", L(46, 63), '.'),
            ("floor / rug / bridge / lit / loose", L(AIBaseAreaScan.TileFloor), '='),
            ("rug", L(AIBaseAreaScan.TileRug), '='), ("bridge", L(AIBaseAreaScan.TileBridge), '='), ("lit floor", L(AIBaseAreaScan.TileLitFloor), '='), ("loose flooring", L(AIBaseAreaScan.TileLooseFlooring), '='),
            ("fence", L(46, AIBaseAreaScan.TileFence), 'f'), ("thin wall", L(46, AIBaseAreaScan.TileThinWall), 'f'),
            ("great wall", L(AIBaseAreaScan.TileGreatWall), 'S'),
            ("a root over a floor", L(AIBaseAreaScan.TileFloor, AIBaseAreaScan.TileBigRoot), '#'),
            ("ground (46), small stones (68), grass (69), debris (71)", L(46, 68, 69, 71), '.'),
        };
        var bad = new List<string>();
        foreach (var k in cases) { char c = AIBaseAreaScan.Code(k.c); if (c != k.want) bad.Add($"{k.what}={c}"); }
        Program.Check(bad.Count == 0, $"BASEAREAREAD low 1·5: layers to codes — ancientCrystal / bigRoot block ('#'), rail / circuitPlate are laid floor, the ancient plate is not ({cases.Count} cases){(bad.Count > 0 ? ": " + string.Join(", ", bad) : "")}");
        // the values against PugTilemap.TileType (the decompile, when on this machine; the game checks them before a read too)
        string tt = @"C:\Dev\_ref\corekeeper-decomp\Pug.Base\PugTilemap\TileType.cs";
        string rd = Src("AIBaseAreaRead.cs");
        int checks = Regex.Matches(rd, @"C\(""\w+"", TileType\.\w+, AIBaseAreaScan\.Tile\w+\)").Count;
        if (File.Exists(tt))
        {
            string src = File.ReadAllText(tt); var diff = new List<string>();
            foreach (var (n, v) in new[] { ("pit", AIBaseAreaScan.TilePit), ("wall", AIBaseAreaScan.TileWall), ("thinWall", AIBaseAreaScan.TileThinWall), ("circuitPlate", AIBaseAreaScan.TileCircuitPlate), ("floor", AIBaseAreaScan.TileFloor),
                                           ("bridge", AIBaseAreaScan.TileBridge), ("fence", AIBaseAreaScan.TileFence), ("rug", AIBaseAreaScan.TileRug), ("rail", AIBaseAreaScan.TileRail), ("greatWall", AIBaseAreaScan.TileGreatWall),
                                           ("litFloor", AIBaseAreaScan.TileLitFloor), ("looseFlooring", AIBaseAreaScan.TileLooseFlooring), ("immune", AIBaseAreaScan.TileImmune), ("bigRoot", AIBaseAreaScan.TileBigRoot), ("ancientCrystal", AIBaseAreaScan.TileAncientCrystal) })
                if (!Regex.IsMatch(src, @"\b" + n + @"\s*=\s*" + v + @"\b")) diff.Add(n);
            Program.Check(diff.Count == 0 && checks == 15, $"BASEAREAREAD low 1·5: the 15 tile type values equal PugTilemap.TileType, and the game checks all 15 before a read ({string.Join(",", diff)}; {checks})");
        }
        else Program.Check(checks == 15, $"BASEAREAREAD low 1·5: the game checks all 15 tile type values before a read ({checks}; the decompile is not on this machine)");
        // 낮음 3
        var job = new AreaReadJob("w", 0, 0, 2);
        double t = 0;
        job.Step(() => t, y => { t += 1; for (int x = -2; x <= 2; x++) job.Put(x, y, Ground); }, 2.0, 48);
        job.AddToLastFrame(1.5);
        Program.Check(job.FrameLog.Count == 1 && Math.Abs(job.FrameLog[0].ms - 3.5) < 1e-9 && Math.Abs(job.TileMs - 3.5) < 1e-9 && Math.Abs(job.MaxFrameMs - 3.5) < 1e-9 && Src("AIBaseAreaRead.cs").Contains("job.AddToLastFrame(setup);"),
            "BASEAREAREAD low 3: the reader's making (its registry sync) is added to that frame's ms, the sum and the most");
    }

    // a fake clock: every readRow costs `rowMs`
    static (AreaReadJob job, List<int> ys) Split(int r, double rowMs, double budget = AIBaseAreaScan.BudgetMs, int maxRows = AIBaseAreaScan.MaxRowsPerFrame)
    {
        var job = new AreaReadJob("w", 10, -5, r);
        double t = 0; var ys = new List<int>();
        int guard = 0;
        while (!job.TilesDone && guard++ < 10000)
            job.Step(() => t, y => { ys.Add(y); t += rowMs; for (int x = job.LoX; x < job.LoX + job.N; x++) job.Put(x, y, Ground); }, budget, maxRows);
        return (job, ys);
    }

    static void Frames()
    {
        var (j1, y1) = Split(10, 1.0);   // n=21, 1 ms a row, budget 4 ms: 4 rows a frame (the 4th reaches the budget)
        int sum = 0; foreach (var f in j1.FrameLog) sum += f.rows;
        bool order = y1.Count == 21; for (int i = 0; i < y1.Count && order; i++) order = y1[i] == -5 + 10 - i;
        Program.Check(j1.Frames == 6 && j1.FrameLog[0].rows == 4 && j1.FrameLog[5].rows == 1 && sum == 21 && Math.Abs(j1.TileMs - 21) < 1e-9 && Math.Abs(j1.MaxFrameMs - 4) < 1e-9 && order,
            $"BASEAREAREAD frames: 21 rows at 1 ms, budget 4 ms → 6 frames (4,4,4,4,4,1), every row once from the top (y {y1[0]}..{y1[y1.Count - 1]}), 21 ms in all, 4 ms the most a frame (frames {j1.Frames})");
        var (j2, _) = Split(AIBaseAreaMap.Radius, 0.0);   // free rows: the row cap
        Program.Check(j2.N == 129 && j2.Frames == 3 && j2.FrameLog[0].rows == AIBaseAreaScan.MaxRowsPerFrame && j2.FrameLog[2].rows == 129 - 2 * AIBaseAreaScan.MaxRowsPerFrame,
            $"BASEAREAREAD frames: r=64 (129 rows) with no cost → the cap of {AIBaseAreaScan.MaxRowsPerFrame} rows a frame, 3 frames");
        var (j3, _) = Split(5, 10.0);   // a row over the budget: one row a frame, never none
        Program.Check(j3.Frames == 11 && j3.FrameLog.TrueForAll(f => f.rows == 1) && Math.Abs(j3.MaxFrameMs - 10) < 1e-9,
            "BASEAREAREAD frames: a row longer than the budget → one row a frame (at least one), its ms kept");
        double t = 0; int before = j1.Frames;
        Program.Check(j1.Step(() => t, y => throw new Exception("read after done")) == 0 && j1.Frames == before && j1.RowsLeft == 0,
            "BASEAREAREAD frames: a step after the last row reads nothing and counts no frame");
        var (j4, _) = Split(AIBaseAreaMap.WideRadius, 0.25);   // r=96 (193 rows) at 0.25 ms a row: 16 rows a frame
        Program.Check(j4.N == 193 && j4.FrameLog[0].rows == 16 && j4.Frames == 13 && j4.MaxFrameMs <= AIBaseAreaScan.BudgetMs + 1e-9,
            $"BASEAREAREAD frames: r=96 at 0.25 ms a row → 16 rows a frame, 13 frames, no frame over the budget (max {j4.MaxFrameMs} ms)");
    }

    static AreaObject O(string id, string kind, params (int, int)[] tiles) { var o = new AreaObject { id = id, kind = kind }; foreach (var t in tiles) o.tiles.Add(t); return o; }

    static void Overlay()
    {
        var job = new AreaReadJob("w", 0, 0, 4);   // x,y -4..4
        for (int y = -4; y <= 4; y++) for (int x = -4; x <= 4; x++)
        {
            AreaCell c = x == 4 ? Wall("Dirt") : x == -4 && y == -4 ? new AreaCell { loaded = false } : Ground;
            if (x == 3 && y == 3) c = Wall("BaseBuildingWood");
            job.Put(x, y, c);
        }
        job.Objects.Add(O("WoodenChest", "chest", (-2, 2), (-1, 2)));     // ground → O
        job.Objects.Add(O("Torch", "light", (4, 0)));                       // on a wall: the wall stays
        job.Objects.Add(O("WoodDoor", "door", (3, 3)));                     // a door over a made wall: D, its tileset gone
        job.Objects.Add(O("WoodDoor", "owndoor", (-3, 0)));
        job.Objects.Add(O("Statue", "statue", (-4, -4)));                   // on the unloaded: '?'
        job.Objects.Add(O("Far", "placeable", (40, 40)));                   // outside the window: nothing
        var pad = O("스폰 받침(3x3)", "spawnpad"); for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) pad.tiles.Add((x, y));
        job.Objects.Add(pad); job.Objects.Add(O("부활 자리(0,0)", "respawn", (0, 0)));
        job.Objects.Add(O("TheCore", "core", (0, 1), (1, 1)));              // the core over the pad's row: O (objects after the pad)
        job.Scenes.Add(new AreaScene { name = "DirtRuins1", x = 2, y = -2 });
        var a = job.Finish("base", true, 0, 0, true, 2, 2, 123);
        bool ok = a.At(-2, 2) == 'O' && a.At(-1, 2) == 'O' && a.At(4, 0) == '#' && a.Tileset(4, 0) == "Dirt" && a.At(3, 3) == 'D' && a.Tileset(3, 3) == ""
                  && a.At(-3, 0) == 'D' && a.At(-4, -4) == '?' && a.At(-1, -1) == 'N' && a.At(0, 0) == 'N' && a.At(0, 1) == 'O' && a.At(1, 1) == 'O' && a.At(-1, 1) == 'N'
                  && a.At(2, 0) == '.' && a.objects.Count == 9 && a.scenes.Count == 1 && a.unloaded == 1 && a.n == 9 && a.loX == -4 && a.hasHost && a.hostX == 2 && a.unix == 123
                  && a.tilesets.Count == 9 && a.rows.Count == 9 && a.rows.TrueForAll(r => r.Length == 9);
        Program.Check(ok, "BASEAREAREAD overlay: objects O on open tiles only (a wall keeps its code and tileset), doors D (a door over a wall drops its tileset), the spawn pad N under the core's O, '?' and the outside untouched; tilesets for the walls left");
        Program.Check(AreaInput.TryRead(AreaInput.Write(a), out var back, out string why) && AreaInput.Write(back) == AreaInput.Write(a), $"BASEAREAREAD overlay: the job's input is area-input v1 (reads back the same, {why})");
    }

    // a window whose columns x < cutX are not loaded
    static AreaReadJob Cut(int r, int cutX, int bx = 0, int by = 0, bool baseUnloaded = false)
    {
        var job = new AreaReadJob("w", bx, by, r);
        for (int y = by - r; y <= by + r; y++) for (int x = bx - r; x <= bx + r; x++)
            job.Put(x, y, x < cutX || baseUnloaded && x == bx && y == by ? new AreaCell { loaded = false } : Ground);
        return job;
    }

    static void Verdict()
    {
        var a0 = Cut(64, -1000).Finish("base", true, 0, 0, false, 0, 0, 0);
        Program.Check(a0.unloaded == 0 && AIBaseAreaMap.CanJudge(a0, out _), "BASEAREAREAD verdict: everything loaded → judged");
        // 129×129 = 16641: unloaded counted per tile — 기지범위 v2: no 5% gate any more (six columns 774 and seven 903 both judged)
        var a6 = Cut(64, -64 + 6).Finish("base", true, 0, 0, false, 0, 0, 0);
        var a7 = Cut(64, -64 + 7).Finish("base", true, 0, 0, false, 0, 0, 0);
        Program.Check(a6.unloaded == 774 && AIBaseAreaMap.CanJudge(a6, out _) && a7.unloaded == 903 && AIBaseAreaMap.CanJudge(a7, out _),
            "BASEAREAREAD verdict: unloaded counted per tile — 774 (4.7%) and 903 (5.4%) both judged (기지범위 v2: the '?' tiles are masked on purpose)");
        var ab = Cut(64, -1000, baseUnloaded: true).Finish("base", true, 0, 0, false, 0, 0, 0);
        Program.Check(ab.unloaded == 1 && !AIBaseAreaMap.CanJudge(ab, out string wb) && wb.Contains("기지 지점"), "BASEAREAREAD verdict: the base tile unloaded alone → not judged");
        // the verdict is written into the dump, which is written anyway (기지범위 v2: a base tile not loaded is the one 'not judged')
        var info = new AIBaseAreaScan.DumpInfo { file = "basearea-dump-x-r64.json" };
        var a7b = Cut(64, -64 + 7, baseUnloaded: true).Finish("base", true, 0, 0, false, 0, 0, 0);
        info.canJudge = AIBaseAreaMap.CanJudge(a7b, out info.canJudgeWhy);
        var d = ExpJson.GetO(ExpJson.Parse(AIBaseAreaScan.Dump(a7b, info)) as Dictionary<string, object>, "dump");
        string sum = AIBaseAreaScan.Summary(a7b, info);
        Program.Check(d != null && d["can_judge"] is bool cj && !cj && ExpJson.GetS(d, "can_judge_why").Contains("기지 지점") && ExpJson.GetI(d, "unloaded") == 904
                      && sum.Contains("로드 안 됨 5.4%(904칸)") && sum.Contains("판단 안 함") && sum.Contains(info.file),
            $"BASEAREAREAD verdict: a base not judged is dumped with can_judge false, the reason, the count; the chat line says so ({sum})");
    }

    // a small world: the k3n room (two dirt rings), a made-wall store by a door, a ruin of temple walls with a scene chest, a cave
    static AreaCell WorldCell(int x, int y)
    {
        bool Ring(int x0, int y0, int x1, int y1) => (x == x0 || x == x1) && y >= y0 && y <= y1 || (y == y0 || y == y1) && x >= x0 && x <= x1;
        bool In(int x0, int y0, int x1, int y1) => x >= x0 && x <= x1 && y >= y0 && y <= y1;
        if (x < -100) return new AreaCell { loaded = false };
        if (Ring(-87, 25, -73, 39) || Ring(-88, 24, -72, 40)) return Wall("Dirt");
        if (In(-86, 26, -74, 38)) return new AreaCell { loaded = true, floor = In(-82, 30, -78, 34) };
        if (Ring(-71, 28, -64, 36) && !(x == -71 && y == 32)) return Wall("BaseBuildingWood");
        if (In(-70, 29, -65, 35)) return Ground;
        if (Ring(-96, 26, -90, 34)) return Wall("DesertTemple");
        if (In(-95, 27, -91, 33)) return Ground;
        if (In(-80, 45, -60, 52)) return Ground;   // a cave north
        return Wall("Stone");
    }

    static AreaInput WorldInput(out AreaReadJob job)
    {
        job = new AreaReadJob("b39072f4", -80, 33, 20);
        var jb = job;
        double t = 0;
        while (!jb.TilesDone) jb.Step(() => t, y => { t += 0.5; for (int x = jb.LoX; x < jb.LoX + jb.N; x++) jb.Put(x, y, WorldCell(x, y)); });
        // the k3n room's doors: east to the store, the store's door tile (-71,32) (a gap in its made wall); a wall door (-72/-73 rings) too
        jb.Objects.Add(O("WoodDoor", "door", (-71, 32)));
        jb.Objects.Add(O("WoodDoor", "door", (-73, 32))); jb.Objects.Add(O("WoodDoor", "door", (-72, 32)));
        jb.Objects.Add(O("WorkBench", "station", (-82, 35))); jb.Objects.Add(O("WoodenChest", "chest", (-84, 30)));
        jb.Objects.Add(new AreaObject { id = "Bed", kind = "bed", claimed = true, tiles = { (-76, 30), (-76, 31) } });
        jb.Objects.Add(O("WoodenChest", "chest", (-68, 30)));
        jb.Objects.Add(new AreaObject { id = "WoodenChest", kind = "chest", scene = true, tiles = { (-93, 30) } });
        jb.Objects.Add(O("Torch", "light", (-70, 48)));
        jb.Scenes.Add(new AreaScene { name = "DesertTemple1", x = -93, y = 30 });
        return jb.Finish("base", true, 0, 0, true, -80, 30, 1794621560);
    }

    static void World()
    {
        var a = WorldInput(out var job);
        var m = AIBaseAreaMap.Build(a);
        var zA = m.Base;
        var store = m.ZoneAt(-68, 31);
        var ruin = m.ZoneAt(-93, 29);
        var cave = m.ZoneAt(-70, 47);
        string line = zA == null ? "" : AIBaseAreaMap.ZoneLine(m, zA);
        Program.Check(a.unloaded == 0 && job.Frames == 6 && job.FrameLog[0].rows == 8 && zA != null && zA.id == "A" && zA.Area == 169 && zA.floor == 25 && zA.claimed == 1
                      && store != null && store != zA && zA.byDoor.Contains(store.index) && store.Placed == 1 && ruin != null && ruin.SceneObjects == 1 && ruin.Placed == 0 && ruin.wallS > 0
                      && cave != null && cave.Human && line.Contains("@스캔 시작") && AIBaseAreaMap.CanJudge(a, out _),
            $"BASEAREAREAD world: the read job's input makes S1's zones — the k3n room A (169 tiles, 25 floor, a claimed bed), the store through the door, the temple ruin (S walls, a scene chest only), the lit cave; 6 frames (8 rows, the last 1) ({line})");
        var keys = new List<string>(a.tilesets.Keys); bool setsOk = keys.Count > 0;
        foreach (var k in keys) { var p = k.Split(','); char c = a.At(int.Parse(p[0]), int.Parse(p[1])); if (c != '#' && c != 'B' && c != 'S') setsOk = false; }
        Program.Check(setsOk && a.Tileset(-87, 30) == "Dirt" && a.Tileset(-71, 30) == "BaseBuildingWood" && a.Tileset(-96, 30) == "DesertTemple" && a.Tileset(-71, 32) == "",
            "BASEAREAREAD world: tilesets only on wall tiles (# B S), by name; the door gap has none");
    }

    static void DumpFile()
    {
        var a = WorldInput(out var job);
        var m = AIBaseAreaMap.Build(a, AIBaseAreaMap.MapVer);   // the dump's map as the mod builds it (map version 3)
        var info = new AIBaseAreaScan.DumpInfo { member = "claude", file = "basearea-dump-20261114-120000-r20.json", job = job, zones = m.Zones.Count, unnamed = m.Unnamed, named = m.Zones.Count - m.Unnamed, objectsMs = 1.5, scenesMs = 0.25, buildMs = 3 };
        info.canJudge = AIBaseAreaMap.CanJudge(a, out info.canJudgeWhy);
        info.needsWider = AIBaseAreaMap.NeedsWider(m, out info.needsWiderWhy);
        info.diag.scenes = 7; info.diag.scenesWithTransform = 7; info.diag.scenesNear = 1; info.diag.sceneObjects = 40; info.diag.sceneObjectsInWindow = 1; info.diag.beds = 1; info.diag.bedsWithClaim = 1; info.diag.bedsClaimed = 1;
        string text = AIBaseAreaScan.Dump(a, info);
        bool read = AreaInput.TryRead(text, out var back, out string why);
        Program.Check(read && AreaInput.Write(back) == AreaInput.Write(a) && AIBaseAreaMap.MapHash(back) == AIBaseAreaMap.MapHash(a) && text.StartsWith(AreaInput.Write(a).TrimEnd().TrimEnd('}'), StringComparison.Ordinal),
            $"BASEAREAREAD dump: area-input v1 byte for byte, one field \"dump\" more; it reads back the same input and map hash ({why})");
        var top = ExpJson.Parse(text) as Dictionary<string, object>;
        var d = ExpJson.GetO(top, "dump"); var cost = ExpJson.GetO(d, "cost"); var sd = ExpJson.GetO(d, "scene_diag"); var kinds = ExpJson.GetO(d, "kinds");
        var per = cost != null && cost.TryGetValue("per_frame", out var pv) ? pv as List<object> : null;
        Program.Check(d != null && ExpJson.GetS(d, "member") == "claude" && ExpJson.GetI(d, "r") == 20 && ExpJson.GetI(d, "cells") == 41 * 41 && d["can_judge"] is bool cj && cj
                      && ExpJson.GetI(d, "zones") == m.Zones.Count && ExpJson.GetS(d, "map_hash") == AIBaseAreaMap.MapHash(a) && ExpJson.GetI(d, "prompt_rev") == AIBaseAreaMap.PromptRev
                      && cost != null && ExpJson.GetI(cost, "frames") == 6 && per != null && per.Count == 6 && sd != null && ExpJson.GetI(sd, "custom_scene") == 7 && ExpJson.GetI(sd, "beds_claimed") == 1
                      && kinds != null && ExpJson.GetO(kinds, "chest") is Dictionary<string, object> ch && ch.ContainsKey("WoodenChest") && ch.ContainsKey("WoodenChest*") && ExpJson.GetO(kinds, "bed") != null,
            "BASEAREAREAD dump: the field \"dump\" — member, r, cells, the verdict, zones, map hash, prompt rev, the frame costs (one entry a frame), the scene diagnosis, the kinds read (scene ids with '*')");
        // judge-run: the dump copied as <case>/area-input.json makes the same prompt the mod writes beside it (.txt)
        string dir = Path.Combine(Path.GetTempPath(), "basearea-s2-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            string input = Path.Combine(dir, "area-input.json");
            File.WriteAllText(input, text, new UTF8Encoding(false));
            int code;
            var so = Console.Out; var sw = new StringWriter(); Console.SetOut(sw);
            try { code = BaseAreaTool.Prep(input, Path.Combine(dir, "out"), new List<string>()); } finally { Console.SetOut(so); }
            string prompt = File.ReadAllText(Path.Combine(dir, "out", "prompt.txt"), Encoding.UTF8);
            var meta = ExpJson.Parse(File.ReadAllText(Path.Combine(dir, "out", "meta.json"), Encoding.UTF8)) as Dictionary<string, object>;
            Program.Check(code == 0 && prompt == AIBaseAreaMap.Prompt(m) && ExpJson.GetS(meta, "map_hash") == AIBaseAreaMap.MapHash(a) && ExpJson.GetS(meta, "world") == "b39072f4",
                "BASEAREAREAD dump: judge-run's --base-area-prep reads the dump as area-input.json; its prompt is the .txt the mod writes (AIBaseAreaMap.Prompt), the same map hash");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
        string sum = AIBaseAreaScan.Summary(a, info);
        Program.Check(sum.Contains("r=20") && sum.Contains("(-80,33)") && sum.Contains("칸 1681") && sum.Contains($"구역 {m.Zones.Count}개") && sum.Contains("로드 안 됨 0.0%(0칸)") && sum.Contains("판단할 수 있음") && sum.EndsWith(info.file, StringComparison.Ordinal),
            $"BASEAREAREAD dump: the chat line — r, base, tiles, zones, unloaded share, verdict, file ({sum})");
        info.needsWider = true; info.autoWider = true; info.wideRadius = 96;
        Program.Check(AIBaseAreaScan.Summary(a, info).Contains("r=96로 한 번 더") && ExpJson.GetI(ExpJson.GetO(ExpJson.Parse(AIBaseAreaScan.Dump(a, info)) as Dictionary<string, object>, "dump"), "wider_next") == 96,
            "BASEAREAREAD dump: a read that goes on at r=96 says so (chat line, wider_next)");
    }

    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    // S4 C4 (설계 5장, 검수 L3): the rail layer is floor ('=') and its tiles go into area-input rails (not the map text, not the hash);
    // an object standing on a rail tile keeps 'O' there and the tile is no rail floor
    static void Rails()
    {
        var c = new AreaCell { loaded = true };
        AIBaseAreaScan.Layer(ref c, AIBaseAreaScan.TileRail);
        var f = new AreaCell { loaded = true };
        AIBaseAreaScan.Layer(ref f, AIBaseAreaScan.TileFloor);
        var job = new AreaReadJob("w", 0, 0, 8);
        for (int y = job.LoY; y < job.LoY + job.N; y++) for (int x = job.LoX; x < job.LoX + job.N; x++) job.Put(x, y, Ground);
        for (int x = -3; x <= 3; x++) job.Put(x, 2, c);
        job.Put(0, -2, f);
        var o = new AreaObject { id = "Torch", kind = "light" }; o.tiles.Add((3, 2)); job.Objects.Add(o);
        var a = job.Finish("base", true, 0, 0, false, 0, 0, 1);
        var plain = new AreaReadJob("w", 0, 0, 8);
        for (int y = plain.LoY; y < plain.LoY + plain.N; y++) for (int x = plain.LoX; x < plain.LoX + plain.N; x++) plain.Put(x, y, Ground);
        for (int x = -3; x <= 3; x++) plain.Put(x, 2, f);
        plain.Put(0, -2, f); plain.Objects.Add(o);
        var b = plain.Finish("base", true, 0, 0, false, 0, 0, 1);
        string text = AreaInput.Write(a);
        bool back = AreaInput.TryRead(text, out var r, out _);
        var info = new AIBaseAreaScan.DumpInfo { job = job };
        string dump = AIBaseAreaScan.Dump(a, info);
        Program.Check(c.floor && c.rail && f.floor && !f.rail && AIBaseAreaScan.Code(c) == '=' && job.Rails == 7 && a.rails.Count == 6 && !a.rails.Contains((3, 2)) && a.At(3, 2) == 'O'
                      && !a.rails.Contains((0, -2)) && b.rails.Count == 0 && AIBaseAreaMap.MapHash(a) == AIBaseAreaMap.MapHash(b) && string.Join("|", a.rows) == string.Join("|", b.rows)
                      && back && r.rails.SetEquals(a.rails) && dump.StartsWith(text.TrimEnd().Substring(0, text.TrimEnd().Length - 1)) && !AreaInput.Write(b).Contains("rails"),
            $"BASEAREAREAD rails (S4 C4): a rail layer is floor '=' and a rail tile ({a.rails.Count} of 7 read: the torch's tile is 'O'); rows and hash as without rails; area-input rails read back; the dump is the area-input with rails in it");
        // the dump's cost has the game thread's finish beside the worker thread's build
        var d2 = ExpJson.GetO(ExpJson.GetO(ExpJson.Parse(AIBaseAreaScan.Dump(a, new AIBaseAreaScan.DumpInfo { job = job, finishMs = 1.25, buildMs = 7.5 })) as Dictionary<string, object>, "dump"), "cost");
        Program.Check(d2 != null && Math.Abs(ExpJson.GetD(d2, "finish_ms") - 1.25) < 1e-9 && Math.Abs(ExpJson.GetD(d2, "build_ms") - 7.5) < 1e-9,
            "BASEAREAREAD rails: the dump's cost says finish_ms (the game thread, basearea.finish) and build_ms (the worker thread now)");
    }

    static void Wiring()
    {
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var users = new List<string>();
        var newNames = new[] { "AIBaseAreaRead", "AIBaseAreaScan", "AreaReadJob", "AreaCell", "AreaSceneDiag" };
        foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(f);
            if (name == "AIBaseAreaRead.cs" || name == "AIBaseAreaScan.cs") continue;
            string s = Regex.Replace(File.ReadAllText(f), @"//[^\n]*", "");
            foreach (var t in newNames) foreach (Match mt in Regex.Matches(s, @"\b" + t + @"\b[^\n]*")) users.Add(name + ": " + mt.Value.Trim());
        }
        users.Sort(StringComparer.Ordinal);
        // S4 C5: the frame and the judgement's read are AIBaseArea's (its Frame, called from AIPlayerSpikeMod.Update right after AITestControl.Frame)
        // 기지 설계 B8a: the base design's read (AIBasePlan.cs) is the judgement's read — one line, at the job's base
        const string planRead = "AIBasePlan.Judge.cs: AIBaseAreaRead.Read(server, player, reader, AIBaseArea.JoinedDoors(), job.BaseId, job.X, job.Y, job.R, (a, rj) => ReadDone(flow, job, a), out string why);";
        bool planOne = users.FindAll(u => u.StartsWith("AIBasePlan.Judge.cs: ", StringComparison.Ordinal)).Count == 1 && users.Remove(planRead);
        // 기지 설계 B8b: the base design's facts (Core AIBasePlanFacts.cs) take S1's planter rule for a crop's tiles — one line, no read
        const string planCrop = "AIBasePlanFacts.cs: AIBaseAreaScan.IsPlanterName(o.id))";
        bool cropOne = users.FindAll(u => u.StartsWith("AIBasePlanFacts.cs: ", StringComparison.Ordinal)).Count == 1 && users.Remove(planCrop);
        // 기지 넓히기 W2: the widen dig run reads a tile's code as it is now (Recheck, the breach look) — one line, no read
        const string widenLive = "AIBaseWidenRun.cs: AIBaseAreaRead.LiveCode(tr, x, y);";
        bool widenOne = users.FindAll(u => u.StartsWith("AIBaseWidenRun.cs: ", StringComparison.Ordinal)).Count == 1 && users.Remove(widenLive);
        var other = users.FindAll(u => !u.StartsWith("AIBaseArea.cs: ", StringComparison.Ordinal));
        var area = users.FindAll(u => u.StartsWith("AIBaseArea.cs: ", StringComparison.Ordinal));
        Program.Check(planOne && cropOne && widenOne && other.Count == 1 && other[0] == "AIBody.Commands.cs: AIBaseAreaRead.Command(server, player, parts);"
                      && area.FindAll(u => u.Contains("AIBaseAreaRead.Frame(")).Count == 1 && area.Exists(u => u.Contains("AIBaseAreaRead.Frame(server, now);"))
                      && area.FindAll(u => u.Contains("AIBaseAreaRead.Read(")).Count == 2 && area.Exists(u => u.Contains("AIBaseAreaRead.Read(server, player, reader, JoinedDoors(), job.BaseId, job.X, job.Y, job.R,"))
                      && area.Exists(u => u.Contains("AIBaseAreaRead.Read(server, player, reader, JoinedDoors(), Main, rec.X, rec.Y, r, (a, rj) => WatchRead(gen, a), out why, mask: true)"))   // S4 C7: the 10-minute watch reads the same way (기지범위 v2: masked)
                      && area.TrueForAll(u => u.Contains("AIBaseAreaRead.Frame(") || u.Contains("AIBaseAreaRead.Read(") || u.Contains("AIBaseAreaRead.MinRadius") || u.Contains("AIBaseAreaRead.LiveCode(tr, x, y)") || u.Contains("AIBaseAreaRead.Busy) { WatchNext("))   // S4 C5b: PinTiles reads the dug tiles live
                      && !Src("AIPlayerSpikeMod.cs").Contains("AIBaseAreaRead") && Src("AIPlayerSpikeMod.cs").Contains("try { AIBaseArea.Frame(hosted, server); }"),
            $"BASEAREAREAD wiring: the new code is reached only by '/ai basearea' (AIBody.Commands) and AIBaseArea (its Frame carries a started read on; its judgement's read at the job's base; S4 C5) — {string.Join(" | ", users)}");
        string body = Src("AIBody.cs"), cmds = Src("AIBody.Commands.cs"), rd = Src("AIBaseAreaRead.cs");
        int tc = body.IndexOf("public static readonly string[] TestCommands", StringComparison.Ordinal);
        Program.Check(tc > 0 && body.IndexOf("\"basearea\",", tc, StringComparison.Ordinal) > tc && body.IndexOf("\"basearea\",", tc, StringComparison.Ordinal) < body.IndexOf("};", tc, StringComparison.Ordinal)
                      && cmds.Contains("case \"hunger\": case \"baseprobe\": case \"edge\": case \"basearea\":"),
            "BASEAREAREAD wiring: 'basearea' is a test command (TestCommands: refused without testcmds.on) and a member command");
        int fr = rd.IndexOf("public static void Frame(World server, float now)", StringComparison.Ordinal);
        Program.Check(fr > 0 && rd.IndexOf("if (run == null) return;", fr, StringComparison.Ordinal) - fr < 120 && Regex.Matches(rd, @"\b_run = run;").Count == 1
                      && Regex.Matches(rd, @"\bStart\(").Count == 4 && rd.Contains("if (run.dump && !AIBody.TestCommandsOn) { Drop(\"testcmds.on 없음\"); return; }")
                      && rd.Contains("public static bool Read(World server, Entity player, string readerId, HashSet<int2> ownDoors, string baseId, int x, int y, int r, Action<AreaInput, AreaReadJob> done, out string why, bool mask = false)") && rd.Contains("_run.dump = false; _run.done = done; _run.mask = mask;")
                      && rd.Contains("if (!run.dump) { Done(run, null); return; }") && rd.Contains("try { d(a, run.job); }") && !rd.Contains("AIAgent.InScope == null")
                      && rd.Contains("if (dump) AIPlayerSpikeMod.Reply($\"[시험용] 기지 범위 읽기 시작")
                      && !Src("AITestControl.cs").Contains("AIBaseAreaRead"),
            "BASEAREAREAD wiring: the frame does nothing without a read; a read is set only by Start (the command, once more at r=96 after one, and S4 C4's Read for C5, at the judgement's base, with no character scope needed (묶음 1: the reader entity and the owndoor tiles given), telling a stop as done(null): C4 검수 M1); the '[시험용]' start line for the dump only; testcmds.on stops a dump only; the frame is no longer in AITestControl");
        // the widened ObjectsInWindow: the old call forwards (Window, null); the body names no Window but the value; the only addition is each?.Invoke
        string edge = Src("AIEdge.cs");
        int a0 = edge.IndexOf("public static List<MapObject> ObjectsInWindow(World server, int2 seed, int window, Action<Entity, ObjectInfo, MapObject> each, Func<int2, bool> ownDoor = null)", StringComparison.Ordinal);
        int a1 = edge.IndexOf("private static string KindOf(", StringComparison.Ordinal);
        string wide = a0 > 0 && a1 > a0 ? Regex.Replace(edge.Substring(a0, a1 - a0), @"//[^\n]*", "") : "";
        Program.Check(edge.Contains("public static List<MapObject> ObjectsInWindow(World server, int2 seed) => ObjectsInWindow(server, seed, Window, null);")
                      && wide != "" && !Regex.IsMatch(wide, @"\bWindow\b") && Regex.Matches(wide, @"\bwindow\b").Count == 5 && Regex.Matches(wide, @"\beach\b").Count == 2 && wide.Contains("each?.Invoke(e, info, mo);")
                      && Regex.Matches(edge, @"\bObjectsInWindow\(").Count == 4 &&edge.Contains("s.objects = ObjectsInWindow(server, seed);"),
            "BASEAREAREAD wiring: ObjectsInWindow(server, seed) is ObjectsInWindow(server, seed, Window, null) — the window's size a value (5 uses), each null does nothing; BuildGrid's call unchanged");
        int loadedUsers = 0;
        foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            string file = File.ReadAllText(f);
            int reads = Regex.Matches(file, @"\.Loaded\(\w+, out ").Count;
            if (reads == 0) continue;
            bool expected = Path.GetFileName(f) == "AIBaseAreaRead.cs" ||
                Path.GetFileName(f) == "AIReportGoalGroundGather.cs" && file.Contains("bool loaded = tr.Loaded(p, out bool bare) && !bare;") ||
                BasePlanSources.IsFile(dir, f, "AIBasePlan.Judge.cs") && file.Contains("var r = new PlanCellRead { Loaded = tr.Loaded(p, out _) };") ||
                BasePlanSources.IsFile(dir, f, "AIBasePlan.Placement.cs") && file.Contains("if (!tr.Loaded(t, out _)) return false;") ||
                Path.GetFileName(f) == "AIFarmGroundFixRun.cs" && file.Contains("bool loaded = tr.Loaded(_t, out bool bare) && !bare;") ||
                f == Path.Combine(dir, "AIFarm.StepResult.cs") && file.Contains("if (dug == null && ground == null && !tr.Loaded(t, out _)) return null;") ||
                Path.GetFileName(f) == "AITileReader.cs" && file.Contains("bool loaded = tr.Loaded(p, out bool bare);") ||
                Path.GetFileName(f) == "AITileBlocker.cs" && file.Contains("if (!tr.Ok || !tr.Loaded(tile, out bool bare) || bare)") ||
                Path.GetFileName(f) == "AIPlaces.cs" && file.Contains("if (!tr.Loaded(at, out _))") ||
                Path.GetFileName(f) == "AIMemory.cs" && file.Contains("if (!tr.Loaded(p, out _)) continue;") ||
                Path.GetFileName(f) == "AIClearFloor.cs" && file.Contains("if (!tr.Loaded(t, out bool bare) || bare) continue;");
            loadedUsers += expected && reads == 1 ? 1 : 100;
        }
        Program.Check(loadedUsers == 11 && Src("AITileReader.cs").Contains("public bool Loaded(int2 p, out bool bare)"),
            "BASEAREAREAD wiring: the dump, the base design overlay, the wall access check, the ground fix's stop, the farm range comparison, goal ground, AIWallData.TryReadLoadedWall, AITileBlocker, AIPlaces, and AIMemory read whether a tile is loaded");
    }
}
