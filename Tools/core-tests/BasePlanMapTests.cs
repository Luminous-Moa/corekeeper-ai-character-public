// BASEPLANMAP: 기지 설계 ①단계 B3 (design.md 2026-11-15-기지설계-1단계 3.2 · 3.3 · 3.4 · 6.1, 9장 B3 줄; Core/AIBasePlanMap.cs,
// Core/AIBasePlanRules.cs). Synthetic maps: one base room (x -10..10, y -8..8, base point (0,0)) in dirt rock, a side room and
// corridors where a case needs them. The marks, the window (64, the widen band, no range, no zone), Check 1~12 one case each,
// a slot behind another's door, the base point's side, an S-slot answer that makes no slot (ask again), the S2 dump's map text
// byte for byte (fixtures/baseplan/core-bed-r64.*). Nothing in the mod calls these yet (B7 / B9); the checks read the Core only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class BasePlanMapTests
{
    // 3판 4.7 G5: a protected passage (a row aisle, a path) is no tile the widening walls (kept from the Starter tests it sat in)
    static void SealKeepsOpen()
    {
        var protectedGround = SealCell.Of('.');
        protectedGround.KeepOpen = true;
        Program.Check(AIBaseWiden.SealKind(protectedGround) == SealKindOf.Pull,
            "BASEPLAN widening does not select a protected passage for wall placement");
    }

    public static void Run() { Marks(); Window(); Good(); R1(); R2(); R3(); R4(); R5(); R6(); R7(); R8(); R9(); R10(); R11(); R12(); DefaultIsB4(); UserWallItems(); DigTotal(); RailSlot(); RailFromArea(); OtherDoor(); CoreOnBase(); PadOrder(); ZoneCutOff(); ZoneCutOffWall(); ZoneRim(); BadJson(); Facts(); PrevRowOpenSegments(); S2Dump(); NotWired(); OneByOne(); SignalKind(); CutOff1x1(); SealKeepsOpen(); LargestEmptyBox(); }

    static void LargestEmptyBox()
    {
        // an empty box (x1 < x0 or y1 < y0) gives area 0 instead of throwing (a live run threw OverflowException here)
        bool threw = false; (int x0, int y0, int x1, int y1, int area) a = default, b = default, c = default;
        try { a = AIBasePlanSpace.Largest((5, 0, 2, 3), (x, y) => true); b = AIBasePlanSpace.Largest((0, 5, 3, 2), (x, y) => true); c = AIBasePlanSpace.Largest((0, 0, 1, 1), (x, y) => true); }
        catch (Exception) { threw = true; }
        Program.Check(!threw && a.area == 0 && b.area == 0 && c.area == 4, "BASEPLANMAP LargestEmptyBox: an empty box gives area 0, a 2×2 box still gives 4");
    }


    // ------------------------------------------------------------------ builders

    internal static void Fill(AreaInput a, int x0, int y0, int x1, int y1, char c, string tileset = null)
    {
        for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
            {
                a.Set(x, y, c);
                string k = AreaInput.TileKey(x, y);
                if (c == '#') a.tilesets[k] = tileset ?? "Dirt"; else a.tilesets.Remove(k);
            }
    }
    internal static AreaObject Obj(AreaInput a, string id, string kind, int x, int y, int w = 1, int h = 1)
    {
        var o = new AreaObject { id = id, kind = kind };
        for (int i = 0; i < w; i++) for (int j = 0; j < h; j++) { o.tiles.Add((x + i, y + j)); a.Set(x + i, y + j, kind == "door" || kind == "owndoor" ? 'D' : 'O'); }
        a.objects.Add(o);
        return o;
    }
    // the base room in dirt rock; the range is the room
    internal static BasePlanInput Room(int r = 40)
    {
        var a = AreaInput.Blank("plan-test", 0, 0, r);
        Fill(a, -r, -r, r, r, '#', "Dirt");
        Fill(a, -10, -8, 10, 8, '.');
        a.hasCore = false;
        var input = new BasePlanInput { Area = a, Members = 3, Range = new HashSet<(int x, int y)>(), DigFacts = Ready() };
        for (int x = -10; x <= 10; x++) for (int y = -8; y <= 8; y++) input.Range.Add((x, y));
        return input;
    }
    // the B4 facts a dig needs, all there (no ledger wall, any natural wall 50 hp / 0 reduction, a pickaxe of 25)
    internal static BaseDigFacts Ready() => new BaseDigFacts { Ledger = new AIPlacedWalls(), MadeTileset = ts => false, WallData = ts => ((int, int)?)(50, 0), Explosive = ts => false, BestDamage = 25 };
    internal static void AddRange(BasePlanInput input, int x0, int y0, int x1, int y1) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) input.Range.Add((x, y)); }

    // 3판 2.5: a make row along the craft zone's north side and a chest row along the store's (fronts south, inside the zones; 8 tiles apart: N2 holds)
    internal const string StdRows = "[{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[-6,7],\"to\":[-3,7],\"front\":\"S\"},{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[2,7],\"to\":[6,7],\"front\":\"S\"}]";
    const string GoodAnswer = "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-9,2,-2,7]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[2,2,9,7]]}," +
                              "{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-9,-7,9,-3]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[-10,0,10,1],[0,-2,0,8]]}],\"rows\":" + StdRows + ",\"slots\":[],\"digs\":[],\"keep\":false,\"why\":\"t\"}";
    static string Answer(string craft = "[[-9,2,-2,7]]", string store = "[[2,2,9,7]]", string farm = "[[-9,-7,9,-3]]", string path = "[[-10,0,10,1],[0,-2,0,8]]", string slots = "[]", string digs = "[]", string extra = "", string rows = null) =>
        "{\"zones\":[" + (craft != null ? "{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":" + craft + "}," : "") + (store != null ? "{\"id\":\"store\",\"kind\":\"store\",\"rects\":" + store + "}," : "") +
        (farm != null ? "{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":" + farm + "}," : "") + "{\"id\":\"path1\",\"kind\":\"path\",\"rects\":" + path + "}" + extra + "],\"rows\":" + (rows ?? (craft == "[[-9,2,-2,7]]" && store == "[[2,2,9,7]]" ? StdRows : "[]")) + ",\"slots\":" + slots + ",\"digs\":" + digs + ",\"keep\":false,\"why\":\"t\"}";

    // 3판 2.5: one row of an answer
    internal static string Row(string zone, string kind, int x0, int y0, int x1, int y1, char front) =>
        $"{{\"zone\":\"{zone}\",\"kind\":\"{kind}\",\"from\":[{x0},{y0}],\"to\":[{x1},{y1}],\"front\":\"{front}\"}}";
    static BasePlanVerdict Check(BasePlanInput input, string raw, BasePlanAsk ask = null) => AIBasePlanRules.Check(AIBasePlanMap.Build(input), raw, ask);
    static bool Covers(BasePlanSlot s, int x, int y) => x >= s.X && y >= s.Y && x < s.X + s.W && y < s.Y + s.H;
    static bool AnyCovers(BasePlanVerdict v, int x, int y) => v.Slots.Exists(s => Covers(s, x, y));

    // the walk of the test (independent of the Filler): open tiles, the slots blocked
    internal static HashSet<(int x, int y)> Walk(BasePlanGrid g, BasePlanVerdict v, bool afterDig)
    {
        var dig = new HashSet<(int x, int y)>(); foreach (var d in v.Digs) foreach (var t in d.tiles) dig.Add(t);
        bool Open(int x, int y)
        {
            if (!g.InPlan(x, y) || AnyCovers(v, x, y)) return false;
            char c = afterDig && dig.Contains((x, y)) ? 'g' : g.At(x, y);
            return ".,dpg=rNT".IndexOf(c) >= 0 || c == 'D';
        }
        var seen = new HashSet<(int x, int y)>(); var q = new Queue<(int x, int y)>();
        if (Open(g.A.baseX, g.A.baseY)) { seen.Add((g.A.baseX, g.A.baseY)); q.Enqueue((g.A.baseX, g.A.baseY)); }
        while (q.Count > 0)
        {
            var t = q.Dequeue();
            foreach (var n in new[] { (t.x + 1, t.y), (t.x - 1, t.y), (t.x, t.y + 1), (t.x, t.y - 1) })
                if (!seen.Contains(n) && Open(n.Item1, n.Item2)) { seen.Add(n); q.Enqueue(n); }
        }
        return seen;
    }
    static bool AllStandsReached(BasePlanVerdict v, HashSet<(int x, int y)> r) => v.Slots.Where(s => s.By != "seen").All(s =>
    {
        for (int x = s.X; x < s.X + s.W; x++) if (r.Contains((x, s.Y - 1)) || r.Contains((x, s.Y + s.H))) return true;
        for (int y = s.Y; y < s.Y + s.H; y++) if (r.Contains((s.X - 1, y)) || r.Contains((s.X + s.W, y))) return true;
        return false;
    });

    // ------------------------------------------------------------------ cases

    static void Marks()
    {
        var input = Room();
        var a = input.Area;
        Fill(a, 11, -2, 11, 2, '#', "Stone"); Fill(a, 12, -2, 12, 2, '#', "Clay"); Fill(a, 13, 0, 13, 0, '#', "Obsidian");
        a.Set(14, 0, '#'); a.tilesets.Remove(AreaInput.TileKey(14, 0));              // a wall with no tileset known → H
        a.Set(-10, 8, 'B'); a.Set(-9, 8, 'S'); a.Set(-8, 8, 'f'); a.Set(-7, 8, '~'); a.Set(-6, 8, '^'); a.Set(-5, 8, 'N'); a.Set(-4, 8, '?');
        a.Set(5, -8, '='); a.Set(6, -8, '=');
        input.Tiles[(5, -8)] = new PlanTile { Rail = true };
        input.Tiles[(-3, -6)] = new PlanTile { Tilled = true }; input.Tiles[(-2, -6)] = new PlanTile { Tilled = true, Crop = true }; input.Tiles[(-1, -6)] = new PlanTile { NoHoe = true };
        Obj(a, "WorkBench", "station", -9, 5, 2, 2); Obj(a, "WoodenChest", "chest", 9, 5); Obj(a, "CookingPot", "pot", 7, 5); Obj(a, "Torch", "light", 7, 3); Obj(a, "Statue", "statue", 7, 1);
        Obj(a, "WoodDoor", "door", 0, 8); Obj(a, "WoodDoor", "owndoor", 1, 8);
        Fill(a, 20, 0, 22, 0, '.');                         // open ground outside the range → x
        a.Set(11, 3, '.'); input.Dug.Add((11, 3));          // a tile the AI dug, outside the range → g
        input.KeepWall = (x, y) => x == 12 && y == 2;       // B4's rule: keep this clay wall → H
        var g = AIBasePlanMap.Build(input);
        string got = new string(new[] { g.At(11, 0), g.At(12, 0), g.At(13, 0), g.At(14, 0), g.At(12, 2), g.At(-10, 8), g.At(-9, 8), g.At(-8, 8), g.At(-7, 8), g.At(-6, 8), g.At(-5, 8), g.At(-4, 8),
                                        g.At(5, -8), g.At(6, -8), g.At(-3, -6), g.At(-2, -6), g.At(-1, -6), g.At(0, 0), g.At(-9, 5), g.At(9, 5), g.At(7, 5), g.At(7, 3), g.At(7, 1), g.At(0, 8), g.At(1, 8), g.At(21, 0), g.At(11, 3) });
        Program.Check(got == "32aHHBSf~^N?r=dp,.WCKT*DDxg",
            $"BASEPLANMAP marks: Stone 3, Clay 2, another natural tileset a letter, no tileset H, KeepWall H, B S f ~ ^ N ? kept, rail r, laid floor =, tilled d, crop p, not hoeable ',', W C K T *, doors D, outside the range x, dug g — got '{got}'");
        string text = AIBasePlanMap.MapText(g);
        Program.Check(text.Contains("[재료 벽] 1 Dirt · 2 Clay · 3 Stone · a Obsidian") && text.Contains("[지도] x=-16..16, y=-14..14"),
            "BASEPLANMAP marks: the legend names only the window's materials (fixed 1 Dirt 2 Clay 3 Stone; the others by name); the window is the range's box + 6");
        var rowsText = AIBasePlanMap.Rows(g, (-2, 7, 2, 8));
        Program.Check(rowsText == "      21012\n    8 ..DD.\n    7 .....\n",
            "BASEPLANMAP marks: rows with y in front and the x's last digit above (negative x by its digit)");
    }

    static void Window()
    {
        // a range wider than 64: 64×64 round the base point + the farm band
        var a = AreaInput.Blank("wide", 0, 0, 90);
        Fill(a, -90, -90, 90, 90, '#', "Dirt"); Fill(a, -40, -8, 80, 8, '.');
        var input = new BasePlanInput { Area = a, Range = new HashSet<(int x, int y)>(), Signal = "farm" };
        for (int x = -40; x <= 80; x++) for (int y = -8; y <= 8; y++) input.Range.Add((x, y));
        var prev = new BasePlanRecord(); var fz = new BasePlanZone { Id = "farm1", Kind = "farm" }; fz.Rects.Add((60, -6, 70, 6)); prev.Zones.Add(fz);
        var cz = new BasePlanZone { Id = "craft", Kind = "craft" }; cz.Rects.Add((-6, 2, -2, 6)); prev.Zones.Add(cz);
        var pz = new BasePlanZone { Id = "path1", Kind = "path" }; pz.Rects.Add((-60, 0, -20, 0)); prev.Zones.Add(pz);
        input.Previous = prev;
        var g = AIBasePlanMap.Build(input);
        Program.Check(g.Main == (-32, -32, 31, 31) && g.HasBand && g.Band == (48, -18, 82, 18) && g.Summary.Count == 1 && g.Summary[0].StartsWith("path1(path)"),
            $"BASEPLANMAP window: a range over 64 → 64×64 round the base point {g.Main}, the farm band = the farm zones' box + 12 {g.Band}; a zone outside both a summary line");
        Program.Check(AIBasePlanMap.MapText(g).Contains("[넓힐 쪽 띠] 밭 구역 둘레(밭을 넓힐 쪽): x=48..82, y=-18..18") && AIBasePlanMap.MapText(g).Contains("[구역 요약]"), "BASEPLANMAP window: the band and the summary in the map text");
        input.Signal = ""; g = AIBasePlanMap.Build(input);
        Program.Check(!g.HasBand && g.Main == (-32, -32, 31, 31), "BASEPLANMAP window: no signal → no band");
        // no range: the base point's zone box + 6
        var r = Room(); r.Range = null;
        g = AIBasePlanMap.Build(r);
        Program.Check(g.Main == (-16, -14, 16, 14), $"BASEPLANMAP window: no range → the base point's zone (the room) box + 6 {g.Main}");
        // no range and the base point in a wall: ±20
        var w = Room(); w.Range = null; w.Area.Set(0, 0, '#'); w.Area.tilesets[AreaInput.TileKey(0, 0)] = "Dirt"; w.Area.baseX = 0;
        Fill(w.Area, 0, 0, 0, 0, '#');
        g = AIBasePlanMap.Build(w);
        Program.Check(g.Main == (-20, -20, 20, 20), $"BASEPLANMAP window: no range and no zone at the base point → ±20 {g.Main}");
    }

    // 기지 설계 ②단계 B-fix 1x1 (design.md 고침 5, m0-result.md F: 작업대·화로·솥·상자 모두 1×1): the generic station slot is 1×1 by
    // default (it was 2×2 — a 1×1 station took a 2×2 slot's anchor and left three tiles, 4×4 with the ring); a 2×2 ask still gives 2×2
    static void OneByOne()
    {
        // 3판 2.5 · F4: a row tile is one 1×1 slot whatever the generic station size; an answer's "station" slot takes the game's size
        var v1 = AIBasePlanRules.Check(AIBasePlanMap.Build(Room()), GoodAnswer, new BasePlanAsk());
        var v2 = AIBasePlanRules.Check(AIBasePlanMap.Build(Room()), Answer(slots: "[{\"item\":\"station\",\"x\":-9,\"y\":2}]"), new BasePlanAsk { StationSize = (2, 2) });
        var gen1 = v1.Slots.FindAll(s => s.Item == "station" && s.Zone == "craft");
        Program.Check(v1.Result == BasePlanVerdict.Kind.Accept && gen1.Count == 4 && gen1.TrueForAll(s => s.W == 1 && s.H == 1) && v2.Slots.Exists(s => s.Item == "station" && s.X == -9 && s.W == 2 && s.H == 2),
            $"BASEPLANMAP B-fix 1x1 (3판): a row tile is a 1×1 slot ({gen1.Count}); an answer's generic station slot is the game's size (2×2 when asked)");
        Program.Check(AIBasePlanRules.CommonSize(new[] { (1, 1), (2, 2), (1, 1) }) == (1, 1) && AIBasePlanRules.CommonSize(new[] { (2, 2), (2, 2), (1, 1) }) == (2, 2)
                      && AIBasePlanRules.CommonSize(new[] { (2, 2), (1, 1) }) == (1, 1) && AIBasePlanRules.CommonSize(new[] { (2, 1), (1, 2) }) == (1, 2)
                      && AIBasePlanRules.CommonSize(new (int, int)[0]) == (1, 1) && AIBasePlanRules.CommonSize(null) == (1, 1) && AIBasePlanRules.CommonSize(new[] { (0, 0) }) == (1, 1),
            "BASEPLANMAP B-fix 1x1: CommonSize — the commonest, a tie to the smaller area then the narrower, none (or 0×0) → 1×1");
        var a = Room().Area;
        Obj(a, "CartographyTable", "station", -5, 5, 2, 2); Obj(a, "Anvil", "station", -2, 5, 2, 2); Obj(a, "WoodenChest", "chest", 5, 5); Obj(a, "CookingPot", "pot", 7, 5);
        (int w, int h)? Game(string id) => id == "CartographyTable" || id == "Anvil" ? (2, 2) : id == "Unknown" ? ((int, int)?)null : (1, 1);
        var bigTwo = AIBasePlanRules.StationSizeOf(a.objects, Game);
        Obj(a, "Loom", "station", 0, -5, 2, 2); Obj(a, "Kiln", "station", 3, -5, 2, 2);
        (int w, int h)? Game2(string id) => id == "WoodenWorkBench" || id == "Furnace" || id == "CookingPot" || id == "WoodenChest" ? (1, 1) : (2, 2);
        var bigFour = AIBasePlanRules.StationSizeOf(a.objects, Game2);
        var none = AIBasePlanRules.StationSizeOf(a.objects, id => null);
        var noRead = AIBasePlanRules.StationSizeOf(null, Game);
        Program.Check(bigTwo == (1, 1) && bigFour == (2, 2) && none == (1, 1) && noRead == (1, 1) && AIBasePlanRules.StationSizeOf(a.objects, null) == (1, 1)
                      && AIBasePlanRules.StationSizeOf(a.objects, id => throw new InvalidOperationException()) == (1, 1),
            $"BASEPLANMAP B-fix 1x1: StationSizeOf — the read's stations and pots with WoodenWorkBench · Furnace, chests not counted ({bigTwo} · {bigFour}); nothing known, no read, a size reader that throws → 1×1");
        var sig = Room(); sig.Signal = "slot:station1x1";
        var vs = AIBasePlanRules.Check(AIBasePlanMap.Build(sig), GoodAnswer, new BasePlanAsk());
        Program.Check(AIBasePlanSlots.Key("WoodenWorkBench", 1, 1) == "slot:station1x1" && vs.Result == BasePlanVerdict.Kind.Accept && vs.SignalSolved
                      && AIBasePlanRules.SlotSignal("slot:station2x2") == (true, "station", 2, 2, "craft"),
            "BASEPLANMAP B-fix 1x1: the S-slot key of a 1×1 station is slot:station1x1 and a design with a station row solves it; slot:station2x2 (an old record's signal) still reads");
    }

    // 검수 A 꼭 1: Check 12 solves an S-slot signal only with a free slot of the signal's kind too — since the generic station slot is
    // 1×1 like the chest slot, a full store zone must not read as solved by a free 1×1 station slot of the craft zone (and a full
    // craft zone not by a store's chest slot: ①'s own fault, the game's key being 1×1 already)
    static void SignalKind()
    {
        // 검수 A 꼭 1 (3판): an S-slot signal is solved only by a free slot of its kind — chest slots do not solve a station signal, nor the reverse
        var full = Room(); full.Signal = "slot:station1x1";
        var vs = Check(full, Answer(rows: "[" + Row("store", "chest", 2, 7, 6, 7, 'S') + "]"));
        Program.Check(vs.Result == BasePlanVerdict.Kind.Accept && !vs.SignalSolved && vs.Warnings.Exists(w => w.Contains("station 1×1 자리가 남지 않음")) && vs.Slots.Exists(s => s.Zone == "store"),
            $"BASEPLANMAP 12 (검수 A 꼭 1): a station signal is not solved by the store's free chest slots — warned ({vs.SignalWhy})");
        var fullC = Room(); fullC.Signal = "slot:chest1x1";
        var vc = Check(fullC, Answer(rows: "[" + Row("craft", "make", -6, 7, -3, 7, 'S') + "]"));
        Program.Check(vc.Result == BasePlanVerdict.Kind.Accept && !vc.SignalSolved && vc.Warnings.Exists(w => w.Contains("chest 1×1 자리가 남지 않음")) && vc.Slots.Exists(s => s.Zone == "craft" && s.Item == "station" && s.W == 1 && s.H == 1),
            $"BASEPLANMAP 12 (검수 A 꼭 1): a chest signal is not solved by the craft zone's free 1×1 station slots — warned ({vc.SignalWhy})");
    }

    // 검수 A 꼭 2: Check 7 (no slot closes a way) with the 1×1 default — a 1-tile corridor to the farm room gets no slot, and a 1-tile
    // pocket's mouth stays free (R7 · ZoneCutOff · ZoneCutOffWall keep 2×2 stations; these are their 1×1 cases)
    static void CutOff1x1()
    {
        // 3판 C7b (B): a row that closes the 1-tile corridor to the farm room is laid, the farm warned as cut off
        var input = Room();
        Fill(input.Area, 11, 0, 20, 0, '.'); Fill(input.Area, 21, -6, 30, 6, '.');
        AddRange(input, 11, 0, 20, 0); AddRange(input, 21, -6, 30, 6);
        var v = Check(input, Answer(craft: "[[11,0,20,0],[-9,2,-6,4]]", farm: "[[22,-5,29,5]]", path: "[[-10,-1,-10,-1]]", store: "[[2,2,9,7]]", rows: "[" + Row("craft", "station", 14, 0, 14, 0, 'N') + "]"));
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.Slots.Exists(s => s.X == 14 && s.Y == 0) && v.Warnings.Exists(w => w.StartsWith("farm1: 놓인 자리 때문에")),
            $"BASEPLANMAP 7 (3판 C7b, 1×1): a slot that closes the 1-tile corridor to the farm is laid, the farm warned — {string.Join(" | ", v.Warnings)}");
        var p = Room();
        Fill(p.Area, -14, 0, -11, 0, '.'); AddRange(p, -14, 0, -11, 0);
        var vp = Check(p, Answer(craft: "[[-10,0,-9,0]]", store: "[[-14,0,-12,0]]", path: "[[-8,-2,8,-2]]", rows: "[" + Row("store", "chest", -14, 0, -12, 0, 'N') + "]"));
        Program.Check(vp.Result == BasePlanVerdict.Kind.Accept && vp.Slots.Count(s => s.Zone == "store") == 3 && vp.Warnings.Exists(w => w.Contains("앞 칸이 막힌 자리 3칸")),
            $"BASEPLANMAP 7 (3판 4.0 B): a chest row whose fronts are wall is laid, warned (front blocked) — {string.Join(" | ", vp.Warnings)}");
    }

    static void Good()
    {
        // 3판 2.5 · 4.3: the slots are the answer's rows tile by tile (no code-made slot); the station to place named on its row
        var input = Room();
        input.ToPlace.Add(("Furnace", 1, 1));
        var g = AIBasePlanMap.Build(input);
        string rows = "[" + Row("craft", "make", -6, 7, -3, 7, 'S') + "," + Row("craft", "smelt", -6, 4, -4, 4, 'N') + "," + Row("store", "chest", 2, 7, 6, 7, 'S') + "]";
        var v = AIBasePlanRules.Check(g, Answer(rows: rows), new BasePlanAsk());
        var r = Walk(g, v, false);
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.Zones.Count == 4 && v.Slots.Count == 12 && v.Rows.Count == 3 && v.Slots.TrueForAll(s => s.By == "llm" && s.W == 1 && s.H == 1)
                      && v.Slots.Exists(s => s.Item == "Furnace" && s.Use == "smelt" && s.X == -6 && s.Y == 4) && v.Slots.FindAll(s => s.Zone == "store").TrueForAll(s => s.Item == "chest" && s.Use == "") && !v.NeedsTurn2,
            $"BASEPLANMAP good answer (3판): Accept, 4 zones, a slot a row tile (make · smelt · chest), the station to place named on the first tile of its kind's row, no warning of its own (no turn 2) — {v.Slots.Count} slots, warnings: {string.Join(" | ", v.Warnings)}");
        Program.Check(AllStandsReached(v, r) && v.Slots.TrueForAll(s => s.Id.StartsWith("s")) && v.Slots[0].X == -6 && v.Slots[0].Y == 7,
            "BASEPLANMAP good answer: the rows laid side by side from → to (no gap), every slot's stand reached from the base point, ids in the rows' order");
    }

    static void R1()
    {
        // 3판 C1c (B): no limit to a zone's rects (the 4 gone); an unknown kind and a non-whole number still drop that zone (A)
        string extra = ",{\"id\":\"g\",\"kind\":\"garden\",\"rects\":[[1,1,2,2]]},{\"id\":\"many\",\"kind\":\"path\",\"rects\":[[1,1,1,1],[2,-2,2,-2],[3,-3,3,-3],[4,-4,4,-4],[5,-5,5,-5]]},{\"id\":\"half\",\"kind\":\"path\",\"rects\":[[1.5,1,2,2]]}";
        var v = Check(Room(), Answer(extra: extra));
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.Zones.Count == 5 && v.Zones.Exists(z => z.Id == "many") && v.Warnings.Exists(w => w.Contains("모르는 구역 종류 'garden'"))
                      && !v.Warnings.Exists(w => w.Contains("직사각형 5개")) && v.Warnings.Exists(w => w.Contains("정수 네 개가 아님")),
            "BASEPLANMAP 1 (3판): an unknown kind, a non-whole number — that zone dropped (a warning); five rects in a zone kept (no 4 limit)");
    }

    static void R2()
    {
        var v = Check(Room(), Answer(craft: "[[-14,2,-2,7]]", extra: ",{\"id\":\"far\",\"kind\":\"path\",\"rects\":[[25,25,30,30]]}"));
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.ZoneTiles["craft"].All(t => t.x >= -10) && v.ZoneTiles["craft"].Count == 9 * 6 && v.Warnings.Exists(w => w.StartsWith("craft: 창·기지 범위 밖"))
                      && !v.Zones.Exists(z => z.Id == "far") && v.Warnings.Exists(w => w.StartsWith("far 버림")),
            "BASEPLANMAP 2: a zone cut to the range (a warning); a zone with nothing left in the window and range dropped");
    }

    static void R3()
    {
        var v = Check(Room(), Answer(farm: "[[-9,-7,9,1]]", craft: "[[-9,-2,-2,7]]"));
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && !v.ZoneTiles["farm1"].Contains((0, -2)) && !v.ZoneTiles["farm1"].Contains((-5, 0)) && !v.ZoneTiles["craft"].Contains((-5, -1)) && v.ZoneTiles["farm1"].Contains((-5, -1))
                      && v.ZoneTiles["path1"].Contains((-5, 0)),
            "BASEPLANMAP 3: overlaps — path > farm > craft (the path keeps its tiles, the farm keeps what the craft zone overlapped)");
    }

    static void R4()
    {
        // 3판 C4: ground only (A: rail, objects cut); within 2 of rail kept with a warning (C4b, B); ',' kept and marked ground-fix
        var input = Room();
        input.Area.Set(-9, -7, '='); input.Tiles[(-9, -7)] = new PlanTile { Rail = true };
        input.Tiles[(5, -5)] = new PlanTile { NoHoe = true };
        Obj(input.Area, "Rock", "object", 8, -4);
        var v = Check(input, Answer());
        var f = v.ZoneTiles["farm1"];
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && !f.Contains((-9, -7)) && f.Contains((-7, -5)) && f.Contains((-8, -6)) && f.Contains((-6, -7)) && !f.Contains((8, -4)) && f.Contains((5, -5))
                      && v.Warnings.Exists(w => w.StartsWith("farm1: 레일·깐 바닥 2칸 안") && w.Contains("일구지 않음")) && v.NeedsTurn2,
            "BASEPLANMAP 4 (3판 C4b): farm tiles — rail and objects cut; within 2 of rail kept with a warning (the script does not till them); ',' kept (a fix tile when a bed asks for it)");
    }

    static void R5()
    {
        // 3판 4.0: a row over water and the base point's 4 is cut there (A); next to a door it is laid (C5c gone)
        var input = Room();
        input.Area.Set(-5, 4, '~');
        Obj(input.Area, "WoodDoor", "owndoor", -10, 4);
        var v = Check(input, Answer(craft: "[[-10,-1,2,7]]", path: "[[-10,-8,-10,-8]]", farm: "[[2,-7,9,-3]]",
            rows: "[" + Row("craft", "make", -9, 4, -2, 4, 'N') + "," + Row("craft", "station", -1, 1, 1, 1, 'N') + "]"));
        bool cut = !AnyCovers(v, -5, 4) && !AnyCovers(v, 0, 1) && v.Cuts.Exists(c => c.x == -5 && c.y == 4 && c.why.StartsWith("놓을 수 없는 칸")) && v.Cuts.Exists(c => c.x == 0 && c.y == 1 && c.why == "기지 지점·그 4방");
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && AnyCovers(v, -9, 4) && AnyCovers(v, -1, 1) && AnyCovers(v, 1, 1) && cut && v.NeedsTurn2,
            "BASEPLANMAP 5 · 4.0 (3판): a row tile on water or the base point's 4 is cut (warned, turn 2); beside a door it is laid (no door ring)");
    }

    static void R6()
    {
        // 3판 C6: the answer's slots — size and footprint (A: unknown size, an object under it → left out), outside its own zone (B: kept, warned)
        var input = Room();
        Obj(input.Area, "Statue", "statue", -6, 5);
        var ask = new BasePlanAsk { SizeOf = item => item == "Workbench" || item == "Anvil" ? (2, 2) : item == "Mystery" ? ((int, int)?)null : (1, 1) };
        string slots = "[{\"item\":\"Workbench\",\"x\":-9,\"y\":5},{\"item\":\"Anvil\",\"x\":5,\"y\":4},{\"item\":\"Anvil\",\"x\":-7,\"y\":4},{\"item\":\"Mystery\",\"x\":-4,\"y\":3},{\"item\":\"WoodenChest\",\"x\":8,\"y\":5}]";
        var v = Check(input, Answer(slots: slots, rows: "[]"), ask);
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.Slots.Exists(s => s.By == "llm" && s.Item == "Workbench" && s.X == -9 && s.Y == 5) && v.Slots.Exists(s => s.By == "llm" && s.Item == "WoodenChest" && s.X == 8 && s.Y == 5)
                      && v.Slots.Exists(s => s.Item == "Anvil" && s.X == 5 && s.Y == 4 && s.Zone == "store") && v.Warnings.Exists(w => w.Contains("Anvil (5,4): 제 구역(craft) 밖")) && v.Warnings.Exists(w => w.Contains("Anvil (-7,4) 버림"))
                      && v.Warnings.Exists(w => w.Contains("Mystery (-4,3) 버림: 크기를 모름")) && !v.Slots.Exists(s => s.By == "code"),
            "BASEPLANMAP 6 (3판): the answer's slots (by llm); one outside its own zone kept with a warning, one over an object and one of unknown size dropped; the code fills nothing");
    }

    static void R7()
    {
        // the craft zone is the corridor to the side room where the farm is: no slot may close it
        var input = Room();
        Fill(input.Area, 11, 0, 20, 1, '.'); Fill(input.Area, 21, -6, 30, 6, '.');
        AddRange(input, 11, 0, 20, 1); AddRange(input, 21, -6, 30, 6);
        var v = Check(input, Answer(craft: "[[11,0,20,1],[-9,2,-6,4]]", farm: "[[22,-5,29,5]]", path: "[[-10,-1,-10,-1]]", store: "[[2,2,9,7]]"), new BasePlanAsk { StationSize = (2, 2) });   // 검수 A 꼭 2: a 2-row corridor is closed by a 2×2 slot only (the 1×1 case: CutOff1x1)
        var g = AIBasePlanMap.Build(input);
        var r = Walk(g, v, false);
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && r.Contains((22, 0)) && AllStandsReached(v, r) && !v.Slots.Exists(s => s.X >= 11 && s.X <= 20 && s.H == 2 && s.Y == 0),
            $"BASEPLANMAP 7: a slot that would close the corridor to the farm is not placed (the farm, every stand still reached) — {v.Slots.Count(s => s.X >= 11 && s.X <= 20)} slots in the corridor");
    }

    static void R8()
    {
        // 3판 2.6 · C8 (C): no store 20 tiles — a store zone far out in the range is kept whole
        var input = Room();
        Fill(input.Area, 11, 2, 30, 7, '.'); AddRange(input, 11, 2, 30, 7);
        var v = Check(input, Answer(store: "[[12,2,30,7]]"));
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.ZoneTiles["store"].Count == 19 * 6 && v.ZoneTiles["store"].Contains((30, 7)) && !v.Warnings.Exists(w => w.Contains("20칸 밖")),
            "BASEPLANMAP 8 (3판 C8 gone): store tiles beyond 20 of the base point are kept (the range is the base)");
    }

    static void R9()
    {
        // 3판 C9b (B, conditional) · C9 (B): no zone is a must — a missing farm with no farm plan is fine, with one it is warned; a zone
        // the base point does not reach is kept with a warning
        var v = Check(Room(), Answer(farm: null));
        var plan = Room(); plan.FarmLines.Add("밭 계획 합계 24칸: HeartBerrySeed 24칸");
        var v2 = Check(plan, Answer(farm: null));
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && !v.Warnings.Exists(w => w.Contains("farm 구역")) && v2.Result == BasePlanVerdict.Kind.Accept && v2.Warnings.Contains("밭 계획이 있는데 farm 구역이 없음"),
            "BASEPLANMAP 9 (3판 C9b): no farm zone → taken; with a farm plan → taken with a warning (no ask again)");
        var input = Room(); Fill(input.Area, 15, -5, 25, 5, '.'); AddRange(input, 15, -5, 25, 5);
        var v3 = Check(input, Answer(farm: "[[16,-4,24,4]]"));
        Program.Check(v3.Result == BasePlanVerdict.Kind.Accept && v3.Zones.Exists(z => z.Id == "farm1") && v3.Warnings.Exists(w => w.StartsWith("farm1: 기지 지점에서")),
            "BASEPLANMAP 9 (3판 C9): a farm zone the base point does not reach is kept with a warning");
    }

    static void R10()
    {
        // 3판 T8 (늘): the dig tiles are those of a zone's rects — the craft zone takes the dug rows too
        var input = Room();
        Fill(input.Area, -4, 9, 4, 11, '#', "Dirt");
        input.Area.Set(-4, 9, 'B'); input.Area.tilesets.Remove(AreaInput.TileKey(-4, 9));
        input.Area.Set(-3, 9, '#'); input.Area.tilesets.Remove(AreaInput.TileKey(-3, 9));   // no tileset → H
        const string craft = "[[-9,2,-2,7],[-4,9,4,10]]";
        var v = Check(input, Answer(craft: craft, digs: "[{\"for\":\"craft\",\"rects\":[[-4,9,4,10]],\"user_walls\":false}]"));
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.Digs.Count == 1 && v.DigTiles == 16 && v.DigSkips.Count == 2 && v.DigSkips.Exists(s => s.X == -4 && s.Why == "만든 벽(B)") && v.DigSkips.Exists(s => s.X == -3 && s.Why == "재료를 모르는 벽"),
            "BASEPLANMAP 10 (검수 K2): no rule given → B4's on the input — the natural walls kept, B (user_walls false) and the unknown tileset skipped (each one said)");
        var on = Check(input, Answer(craft: craft, digs: "[{\"for\":\"craft\",\"rects\":[[-4,9,4,10]]}]"));
        Program.Check(on.Result == BasePlanVerdict.Kind.Accept && on.DigTiles == 16 && on.DigSkips.Exists(s => s.X == -4 && s.Y == 9 && s.Why == "재료를 모르는 벽") && !on.DigSkips.Exists(s => s.Why == "만든 벽(B)"),
            "BASEPLANMAP 10 (B7): user_walls absent → on: B is not kept for being made (skipped only as its material is not known)");
        var withRule = Check(input, Answer(craft: craft, digs: "[{\"for\":\"craft\",\"rects\":[[-4,9,4,10]]}]"), new BasePlanAsk { DigFilter = (g, tiles, skipped, uw, ud) => { var k = tiles.FindAll(t => t.y == 9); foreach (var t in tiles) if (t.y != 9) skipped.Add(new BasePlanSkip { X = t.x, Y = t.y, Why = "한 겹" }); return k; } });
        Program.Check(withRule.DigTiles == 9 && withRule.DigSkips.Count == 9, "BASEPLANMAP 10: a dig rule given decides the tiles");
        // 3판 T8: a dig outside every zone's rects is not dug (warned)
        var loose = Check(input, Answer(digs: "[{\"for\":\"craft\",\"rects\":[[-4,9,4,10]]}]"));
        Program.Check(loose.DigTiles == 0 && loose.Warnings.Exists(w => w.StartsWith("digs: 구역 rects에 들지 않는 캘 칸")),
            "BASEPLANMAP 10 (3판 T8): dig tiles no zone's rects take are not dug, with a warning");
        input.DigFacts = null;
        var closed = Check(input, Answer(craft: craft, digs: "[{\"for\":\"craft\",\"rects\":[[-4,9,4,10]]}]"));
        var g0 = AIBasePlanMap.Build(input);
        Program.Check(closed.Result == BasePlanVerdict.Kind.Accept && closed.DigTiles == 0 && closed.Digs.Count == 0 && closed.DigSkips.Count == 18 && closed.DigSkips.TrueForAll(k => k.Why.StartsWith("캐기 사실 없음")) && g0.At(0, 9) == 'H' && g0.At(20, 20) == 'H',
            "BASEPLANMAP 10 (검수 K2 · G1): no dig facts → nothing dug (every tile said), the map draws every natural wall H");
        input.KeepWall = (x, y) => false;
        var g1 = AIBasePlanMap.Build(input);
        var v1 = AIBasePlanRules.Check(g1, Answer());
        input.DigFacts = Ready(); input.DigFacts.Ledger = null;
        var g2 = AIBasePlanMap.Build(input);
        input.DigFacts = Ready();
        var g3 = AIBasePlanMap.Build(input);
        Program.Check(g1.At(0, 9) == 'H' && g1.Warnings.Count == 1 && g1.Warnings[0].StartsWith("캐기 사실 없음 — 지도의 자연 벽을 모두 H로") && v1.Warnings.Contains(g1.Warnings[0]) && !v1.Mine(g1.Warnings[0])
                      && g2.At(0, 9) == 'H' && g2.Warnings.Exists(w => w.Contains("놓은 벽 장부를 아직 읽지 못함")) && g3.At(0, 9) == '1' && g3.Warnings.Count == 0,
            "BASEPLANMAP map (재검수 G8): KeepWall without the dig facts (or with one missing) → every natural wall H and a warning the check carries (3판: the map's, not the answer's — no turn 2); with them whole the KeepWall draws");
    }

    // 검수 K2: the review's scene — a cave east of the room, the default ask, digs up to the cave: the last layer and the ledger wall stay
    static void DefaultIsB4()
    {
        // 3판 T8: the farm zone [11,-3,19,3] is in the window up to x = 16 (range box + 6) — the dig tiles past it are not dug
        var input = Room();
        Fill(input.Area, 20, -5, 30, 5, '.');
        input.DigFacts.Ledger.Note(11, 0, "WallDirtBlock", "Gemini", 1, new[] { (0, 0) });
        string dig = Answer(farm: "[[-9,-7,9,-3],[11,-3,19,3]]", digs: "[{\"for\":\"farm1\",\"rects\":[[11,-3,19,3]],\"user_walls\":false}]");
        var v = Check(input, dig);
        var g = AIBasePlanMap.Build(input);
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.DigTiles == 41 && !v.Digs[0].tiles.Exists(t => t.x > 16) && !v.Digs[0].tiles.Contains((11, 0))
                      && v.DigSkips.Exists(s => s.X == 11 && s.Y == 0 && s.Why.StartsWith("놓은 벽 장부")) && g.At(11, 0) == 'U' && g.At(12, 0) == '1'
                      && v.UserWallsOff && v.UserWallTiles.Count == 0 && v.KeepUserWalls.Count == 41,
            $"BASEPLANMAP 10 (검수 K2, B7 user_walls false): the default ask keeps the ledger wall; the map draws it U; the dig tiles out of the window (no zone takes them, 3판 T8) not dug — {v.DigTiles} dig tiles {v.Digs[0].tiles.Exists(t => t.x > 16)} {v.Digs[0].tiles.Contains((11, 0))} {g.At(11, 0)} {g.At(12, 0)} {v.UserWallsOff} {v.UserWallTiles.Count} {v.KeepUserWalls.Count} {string.Join(",", v.DigSkips.ConvertAll(k => k.X + ":" + k.Y + ":" + k.Why))}");
        foreach (string uw in new[] { "", ",\"user_walls\":true" })
        {
            var on = Check(input, Answer(farm: "[[-9,-7,9,-3],[11,-3,19,3]]", digs: "[{\"for\":\"farm1\",\"rects\":[[11,-3,19,3]]" + uw + "}]"));
            Program.Check(on.Result == BasePlanVerdict.Kind.Accept && on.DigTiles == 42 && on.Digs[0].tiles.Contains((11, 0)) && !on.Digs[0].tiles.Exists(t => t.x > 16)
                          && on.UserWallTiles.SetEquals(new[] { (11, 0) }) && on.KeepUserWalls.Count == 0 && !on.UserWallsOff && on.Warnings.Exists(w => w.Contains("사람이 놓았을 수 있는 벽 1칸도 캠")),
                $"BASEPLANMAP 10 (B7 user_walls {(uw == "" ? "absent" : "true")} → on): the ledger wall (11,0) is dug — {on.DigTiles} dig tiles");
        }
        var odd = Check(input, Answer(farm: "[[-9,-7,9,-3],[11,-3,19,3]]", digs: "[{\"for\":\"farm1\",\"rects\":[[11,-3,19,3]],\"user_walls\":\"yes\"}]"));
        Program.Check(odd.DigTiles == 41 && !odd.Digs[0].tiles.Contains((11, 0)) && odd.UserWallsOff && odd.Warnings.Exists(w => w.Contains("user_walls 값이 true·false가 아님")),
            "BASEPLANMAP 10 (B7): user_walls neither true nor false → off, said");
    }

    // B7 (사용자 결정): user_walls per digs item — two items over the same wall, one off: off wins on the shared tiles; an item on digs
    // its own person's walls; the made wall B with a known material is dug when on
    static void UserWallItems()
    {
        var input = Room();
        input.DigFacts.Ledger.Note(11, 0, "WallDirtBlock", "Gemini", 1, new[] { (0, 0) });
        input.DigFacts.Ledger.Note(11, 5, "WallDirtBlock", "Gemini", 1, new[] { (0, 0) });
        input.Area.Set(-11, 0, 'B'); input.Area.tilesets[AreaInput.TileKey(-11, 0)] = "BaseBuildingWood";
        input.Area.Set(-11, 2, 'S'); input.Area.tilesets[AreaInput.TileKey(-11, 2)] = "City";
        input.Area.Set(-11, 4, 'f');
        string digs = "[{\"for\":\"farm1\",\"rects\":[[11,-2,13,2]],\"user_walls\":false},{\"for\":\"farm1\",\"rects\":[[11,0,13,6]]},{\"for\":\"craft\",\"rects\":[[-12,-1,-11,5]]}]";
        // 3판 T8: the dig rects are in the zones' rects (the craft zone takes the west column)
        var v = Check(input, Answer(craft: "[[-9,2,-2,7],[-12,-1,-11,5]]", farm: "[[-9,-7,9,-3],[11,-2,13,6]]", digs: digs));
        var g = AIBasePlanMap.Build(input);
        bool sharedKept = !v.DigTiles.Equals(0) && !v.Digs.Exists(d => d.tiles.Contains((11, 0))) && v.DigSkips.Exists(s => s.X == 11 && s.Y == 0 && s.Why.StartsWith("놓은 벽 장부"));
        bool ownDug = v.Digs.Exists(d => d.tiles.Contains((11, 5))) && v.UserWallTiles.Contains((11, 5));
        bool made = v.Digs.Exists(d => d.tiles.Contains((-11, 0))) && v.UserWallTiles.Contains((-11, 0));
        bool kept = v.DigSkips.Exists(s => s.X == -11 && s.Y == 2 && s.Why == "구조물 벽(S)") && v.DigSkips.Exists(s => s.X == -11 && s.Y == 4 && s.Why == "울타리(f)");
        bool keepSet = v.KeepUserWalls.Contains((12, 1)) && !v.KeepUserWalls.Contains((12, 4)) && !v.KeepUserWalls.Contains((11, 5));
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && sharedKept && ownDug && made && kept && keepSet && g.At(11, 0) == 'U' && g.At(-11, 0) == 'B',
            $"BASEPLANMAP 10 (B7): per item — the tile under an item with user_walls false stays (off wins), the other item's ledger wall (11,5) and the made wall B with its material are dug, S and f never; keep_user_walls = the off item's dug tiles ({sharedKept} {ownDug} {made} {kept} {keepSet})");
        // 3판 3.2-6: the prompt says the dig facts as facts (rev 4)
        string p = AIBasePlanMap.Prompt(g);
        Program.Check(AIBasePlanMap.PromptRev == 4 && p.Contains("U·B 벽은 digs의 user_walls가 true일 때 캐진다") && p.Contains("H·S·f는 캐지지 않는다") && p.Contains("\"user_walls\":true|false")
                      && p.Contains("U 사람이 놓았을 수 있는 벽") && p.Contains("캔 칸은 어느 구역의 rects에 들어 있을 때 그 구역이 된다"),
            "BASEPLANMAP prompt (3판 rev 4): the digs item's user_walls, U · B dug with it, H · S · f never, the dug tiles a zone's by its rects, the answer shape");
    }

    // 검수 G3: the 80 tiles of a dig job are the answer's total, however many digs it gives
    static void DigTotal()
    {
        // 3판 D7 (B): past one job's 80 tiles · 10 min — kept and warned (the time it takes); the digs in a zone's rects (T8)
        var v = Check(Room(), Answer(craft: "[[-9,2,-2,7],[-9,9,10,11]]", farm: "[[-9,-7,9,-3],[-9,-11,10,-9]]", digs: "[{\"for\":\"craft\",\"rects\":[[-9,9,10,11]]},{\"for\":\"farm1\",\"rects\":[[-9,-11,10,-9]]}]"));
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.DigTiles == 120 && v.Digs.Count == 2 && !v.DigSkips.Exists(s => s.Why.StartsWith("한 일감")) && v.Warnings.Exists(w => w.StartsWith("digs: 캘 칸 120칸") && w.Contains("공사가 오래 걸림")),
            $"BASEPLANMAP 10 (3판 D7): two digs of 60 + 60 walls → all 120 kept, warned past one job's size ({v.DigTiles}, {v.Digs.Count} digs) — {string.Join(" | ", v.Warnings)}");
    }

    // 검수 G7: rule 5 — no slot on rail
    static void RailSlot()
    {
        var input = Room();
        for (int x = -9; x <= -2; x++) { input.Area.Set(x, 4, '='); input.Tiles[(x, 4)] = new PlanTile { Rail = true }; }
        var v = Check(input, Answer());
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.Slots.Exists(t => t.Zone == "craft") && !v.Slots.Exists(t => t.Y <= 4 && t.Y + t.H - 1 >= 4 && t.X <= -2 && t.X + t.W - 1 >= -9),
            "BASEPLANMAP 5 (검수 G7): no slot covers a rail tile (the craft zone's rail row)");
    }

    // 검수 G4 (B7): the rail from the area-input's rails alone (S4 C2, no overlay) — drawn 'r', no slot on it, no farm within 2
    static void RailFromArea()
    {
        var input = Room();
        for (int x = -9; x <= -2; x++) { input.Area.Set(x, 4, '='); input.Area.rails.Add((x, 4)); }
        input.Area.Set(5, -5, '='); input.Area.rails.Add((5, -5));
        var g = AIBasePlanMap.Build(input);
        var v = Check(input, Answer(rows: "[" + Row("craft", "make", -6, 4, -3, 4, 'N') + "]"));
        var farm = v.ZoneTiles.TryGetValue("farm1", out var ft) ? ft : new HashSet<(int x, int y)>();
        Program.Check(g.At(-5, 4) == 'r' && g.At(5, -5) == 'r' && input.Rail(5, -5) && !input.Rail(5, -4) && v.Result == BasePlanVerdict.Kind.Accept && !v.Slots.Exists(t => t.Y == 4)
                      && v.Cuts.Count == 4 && v.Cuts.TrueForAll(c => c.y == 4 && c.why.StartsWith("놓을 수 없는 칸")) && !farm.Contains((5, -5)) && farm.Contains((5, -4))
                      && v.Warnings.Exists(w => w.StartsWith("farm1: 레일·깐 바닥 2칸 안")),
            "BASEPLANMAP G4 (3판): rails only in AreaInput.rails → 'r' on the map; a row over them is cut there (C5a); the farm keeps the tiles within 2 with a warning (C4b), not the rail itself");
    }

    static void R11()
    {
        // the craft zone lies in rock the answer digs: its row is laid on the map after the digs
        var input = Room();
        var v = Check(input, Answer(craft: "[[-9,9,-2,14]]", digs: "[{\"for\":\"craft\",\"rects\":[[-9,9,-2,14]]}]", rows: "[" + Row("craft", "make", -8, 11, -3, 11, 'S') + "]"));
        var g = AIBasePlanMap.Build(input);
        var after = Walk(g, v, true);
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.DigTiles == 48 && v.Slots.Count(s => s.Zone == "craft" && s.Y == 11) == 6 && AllStandsReached(v, after),
            $"BASEPLANMAP 11: zone tiles on dig tiles count (rule 2), its row laid on the map after the digs, stands reached after — {v.Slots.Count(s => s.Zone == "craft")} craft slots");
        // C7a (A): a row tile that cuts the base point from the window's edge (a corridor out of the range to x = 16) is cut
        var p = Room();
        Fill(p.Area, 11, 0, 16, 0, '.');
        var v3 = Check(p, Answer(rows: "[" + Row("craft", "station", 10, 0, 10, 0, 'W') + "]"));
        Program.Check(v3.Result == BasePlanVerdict.Kind.Accept && !v3.Slots.Exists(s => s.X == 10 && s.Y == 0) && v3.Cuts.Exists(c => c.x == 10 && c.y == 0 && c.why.StartsWith("길을 끊음")),
            $"BASEPLANMAP 11 · C7a (A): a row tile that closes the way to the window's edge is cut — {string.Join(" | ", v3.Warnings)}");
    }

    static void R12()
    {
        // 3판 C12 (B): a signal not solved is taken with a warning (SignalSolved false — the brain counts the try); no ask again
        var input = Room(); input.Signal = "farm";
        var v = Check(input, Answer(), new BasePlanAsk { FarmTotal = 500 });
        var v3 = Check(input, Answer(), new BasePlanAsk { FarmTotal = 50 });
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && !v.SignalSolved && v.Warnings.Exists(w => w.StartsWith("넓힐 까닭을 풀지 못함") && w.Contains("< 밭 계획 500칸")) && v.NeedsTurn2
                      && v3.Result == BasePlanVerdict.Kind.Accept && v3.SignalSolved,
            "BASEPLANMAP 12 S-farm (3판): room < the plan's total → taken, SignalSolved false, warned (turn 2); room ≥ total → solved");
        var dig = Answer(farm: "[[-9,-7,9,-3],[-9,-14,9,-9]]", digs: "[{\"for\":\"farm1\",\"rects\":[[-9,-14,9,-9]]}]");
        var yes = Check(input, dig, new BasePlanAsk { FarmTotal = 150 });
        var no = Check(input, dig, new BasePlanAsk { FarmTotal = 150, DigGroundOk = (x, y) => false });
        Program.Check(yes.SignalSolved && yes.Result == BasePlanVerdict.Kind.Accept && !no.SignalSolved && no.Result == BasePlanVerdict.Kind.Accept,
            "BASEPLANMAP 12 S-farm: dig tiles count as room only where their ground can be made right (DigGroundOk)");
        var s = Room(); s.Signal = "slot:station1x1";
        var vs = Check(s, Answer(rows: "[" + Row("store", "chest", 2, 7, 6, 7, 'S') + "]"));
        var vs2 = Check(s, Answer());
        Program.Check(!vs.SignalSolved && vs.Warnings.Exists(w => w.Contains("station 1×1 자리가 남지 않음")) && vs2.SignalSolved,
            "BASEPLANMAP 12 S-slot (3판): an answer with no station row leaves no station slot → warned; a make row solves it");
        Program.Check(AIBasePlanRules.SlotSignal("slot:chest1x1") == (true, "chest", 1, 1, "store") && !AIBasePlanRules.SlotSignal("farm").ok, "BASEPLANMAP 12: the S-slot key (station2x2, chest1x1)");
    }

    static void OtherDoor()
    {
        // the craft zone goes on into a side room behind a door: every door is walked through, whoever hung it — a host's
        // door ("door"), another AI's (also "door" to this reader) and the reader's own ("owndoor") all reach the room
        string rows = "[" + Row("craft", "make", -18, 6, -14, 6, 'S') + "]";
        foreach (var kind in new[] { "door", "owndoor" })
        {
            var input = Room();
            Fill(input.Area, -20, 2, -12, 7, '.'); AddRange(input, -20, 2, -12, 7);
            Obj(input.Area, "WoodDoor", kind, -11, 4);
            var g = AIBasePlanMap.Build(input);
            var v = Check(input, Answer(craft: "[[-20,2,-12,7],[-9,2,-7,3]]", rows: rows));
            var facts = AIBasePlanMap.Facts(g);
            Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.Slots.Count(sl => sl.X <= -12) == 5 && !v.Warnings.Exists(w => w.Contains("닿지 않음"))
                && g.Doors.Contains((-11, 4)) && facts.Exists(l => l.Contains("(-11,4) 문")) && !facts.Exists(l => l.Contains("남의 문") || l.Contains("AI 문"))
                && AIBasePlanMap.Prompt(g).Contains("문(D, [사실]의 문 줄)은 누가 달았든 지나갈 수 있다.") && !AIBasePlanMap.Prompt(g).Contains("남의 문"),
                $"BASEPLANMAP a door ({kind}): the room behind it gets the row, reached; the fact line names it '문' with no owner — {string.Join(" | ", v.Warnings)}");
            // the space table (AIBasePlanSpace.Walkable): the side room and the room before the door are one open space R
            var sp = Room();
            Fill(sp.Area, -20, 2, -12, 7, '.'); AddRange(sp, -20, 2, -12, 7); AddRange(sp, -11, 4, -11, 4);
            Obj(sp.Area, "WoodDoor", kind, -11, 4);
            var space = AIBasePlanSpace.Read(AIBasePlanMap.Build(sp));
            Program.Check(space.Rooms.Exists(r => r.BX0 <= -12 && r.BX1 >= -10) && !space.Rooms.Exists(r => r.BX1 <= -12),
                $"BASEPLANMAP a door ({kind}) in the space table: the room behind it and the room before it are one R — {string.Join(" | ", space.Rooms.ConvertAll(r => $"{r.Id} {r.BX0}..{r.BX1}"))}");
        }
    }

    // B6 (S2 덤프에서 찾음): the base point on the 5×5 core — the walk starts from the ring round the core (its middle and the 8
    // tiles round the base point are all core), the core's side is that ring; before the fix every zone was 'not reached'
    static void CoreOnBase()
    {
        var input = Room();
        var a = input.Area;
        a.hasCore = true; a.coreX = 0; a.coreY = 0;
        Obj(a, "TheCore", "core", -2, -2, 5, 5);
        var v = Check(input, Answer(path: "[[-10,3,10,3],[3,-2,3,2]]", craft: "[[-9,4,-2,7]]", store: "[[4,4,9,7]]", rows: "[" + Row("craft", "make", -8, 7, -4, 7, 'S') + "," + Row("store", "chest", 5, 7, 8, 7, 'S') + "]"));
        var g = AIBasePlanMap.Build(input);
        var f = new AIBasePlanRules.Filler(g, g.Sym);
        var r = f.Reach();
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.Zones.Count == 4 && r[g.Idx(-3, 0)] && r[g.Idx(0, 3)] && !r[g.Idx(0, 0)] && f.Side(0, 0).Count == 20 && v.Slots.Count == 9 && !v.Warnings.Exists(w => w.Contains("닿지 않음")),
            $"BASEPLANMAP core on the base point (B6): the walk starts at the ring round the 5×5 core (20 tiles), the zones are reached, Accept — {v.Result} {v.Error} {string.Join(" | ", v.Warnings)}");
        string dir = Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "baseplan");
        AreaInput.TryRead(File.ReadAllText(Path.Combine(dir, "core-bed-r64.area-input.json")), out var s2, out _);
        var si = new BasePlanInput { Area = s2, Members = 3, DigFacts = Ready() };
        var sg = AIBasePlanMap.Build(si);
        var sf = new AIBasePlanRules.Filler(sg, sg.Sym);
        var sr = sf.Reach();
        int reached = 0; foreach (bool b in sr) if (b) reached++;
        Program.Check(reached > 100 && sr[sg.Idx(0, 0)] && sg.At(0, 0) == 'N' && sg.At(1, 1) == 'N' && sg.At(0, 4) == '*',
            $"BASEPLANMAP spawn pads (B6): the S2 base point stands on the respawn point among spawn pads — drawn N (walked on), the walk reaches {reached} tiles; the core stays '*'");
    }

    // 검수 좋음 1: 'N' does not hang on the objects' order — a chest on a pad is a chest (before or after the pad in the list), the
    // WayPoint over the pads stays N, a WayPoint alone is an object
    static void PadOrder()
    {
        string Marks(bool chestFirst)
        {
            var input = Room();
            var a = input.Area;
            if (chestFirst) Obj(a, "WoodenChest", "chest", 1, 1);
            Obj(a, "WayPoint", "object", -1, -1, 3, 3);
            Obj(a, "스폰 받침(3x3)", "spawnpad", -1, -1, 3, 3);
            Obj(a, "부활 자리(0,0)", "respawn", 0, 0);
            if (!chestFirst) Obj(a, "WoodenChest", "chest", 1, 1);
            Obj(a, "WayPoint", "object", 6, 6);
            var g = AIBasePlanMap.Build(input);
            var r = new AIBasePlanRules.Filler(g, g.Sym).Reach();
            return new string(new[] { g.At(1, 1), g.At(0, 0), g.At(-1, -1), g.At(1, 0), g.At(6, 6) }) + (r[g.Idx(1, 1)] ? "+walk" : "-walk") + (r[g.Idx(0, 0)] ? "+base" : "-base");
        }
        string first = Marks(true), last = Marks(false);
        Program.Check(first == "CNNN*-walk+base" && last == first,
            $"BASEPLANMAP spawn pads (검수 좋음 1): a chest on a pad is C and not walked whether it comes before or after the pad ({first} / {last}); the pads under the WayPoint are N; a WayPoint alone '*'");
    }

    // B6 (s2-core #2 실제 답): a craft slot at the mouth of the pocket where the store zone is would cut the store off (the store
    // then gets no slot at all and the check still accepted) — rule 7 keeps every craft · store zone reached, so that slot is not
    // placed and the store zone gets its chests
    static void ZoneCutOff()
    {
        // 3판 C7b (B): a row at the pocket's mouth that cuts the store zone off is laid, warned (no longer left out)
        var input = Room();
        Fill(input.Area, -14, 0, -11, 1, '.'); AddRange(input, -14, 0, -11, 1);
        var v = Check(input, Answer(craft: "[[-10,0,-9,1]]", store: "[[-14,0,-12,1]]", path: "[[-8,-2,8,-2]]", rows: "[" + Row("craft", "make", -10, 0, -10, 1, 'E') + "]"));
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.Slots.Count(s => s.X == -10) == 2 && v.Warnings.Exists(w => w.StartsWith("store: 놓인 자리 때문에 기지 지점에서 닿지 않음")) && v.NeedsTurn2,
            $"BASEPLANMAP 7 (3판 C7b): a row that closes the store zone's pocket is laid with a warning (turn 2) — {string.Join(" | ", v.Warnings)}");
    }

    // 검수 9100398d 꼭 1: the same pocket with the wall row above it in range, the store zone drawn over that wall row too — the wall
    // tile (-11,2)'s neighbour (-10,2) is a room tile, but a wall's neighbour does not reach the zone: the craft slot at the mouth
    // still cuts the store off and is not placed (before the fix: Accept with that craft slot and no chest at all)
    static void ZoneCutOffWall()
    {
        var input = Room();
        Fill(input.Area, -14, 0, -11, 1, '.'); AddRange(input, -14, 0, -11, 1); AddRange(input, -14, 2, -11, 2);
        var v = Check(input, Answer(craft: "[[-10,0,-9,1]]", store: "[[-14,0,-11,2]]", path: "[[-8,-2,8,-2]]", rows: "[" + Row("craft", "make", -10, 0, -10, 1, 'E') + "]"));
        Program.Check(v.Warnings.Exists(w => w.StartsWith("store: 놓인 자리 때문에 기지 지점에서 닿지 않음")),
            $"BASEPLANMAP 7 (검수 9100398d 꼭 1 · 3판 C7b): a wall tile of the store zone does not reach it through the room behind the wall — the row at the pocket's mouth cuts it off, warned — {string.Join(" | ", v.Warnings)}");
    }

    // 검수 9100398d 좋음 2 (the rim kept): a 1×1 store zone its own chest fills is reached at its rim — the chest is placed
    static void ZoneRim()
    {
        var input = Room();
        var v = Check(input, Answer(store: "[[5,5,5,5]]", rows: "[" + Row("store", "chest", 5, 5, 5, 5, 'S') + "]"));
        var g = AIBasePlanMap.Build(input);
        var r = Walk(g, v, false);
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.Slots.Exists(s => s.Zone == "store" && s.X == 5 && s.Y == 5) && AllStandsReached(v, r) && !v.Warnings.Exists(w => w.StartsWith("store:")),
            $"BASEPLANMAP 7 (검수 9100398d 좋음 2): a 1×1 store zone filled by its own chest is reached at its rim — the chest at (5,5) is placed — {string.Join(" | ", v.Warnings)}");
    }

    static void BadJson()
    {
        var v = Check(Room(), GoodAnswer + " " + GoodAnswer);
        var w = Check(Room(), "구역은 이렇게: craft 왼쪽");
        Program.Check(v.Result == BasePlanVerdict.Kind.AskAgain && v.Error == "JSON 객체가 둘 이상" && w.Result == BasePlanVerdict.Kind.AskAgain && w.Error == "JSON 객체가 아님",
            "BASEPLANMAP answer: two JSON objects or none → ask again (the S1 one-object rule)");
        var fence = Check(Room(), "```json\n" + GoodAnswer + "\n```");
        Program.Check(fence.Result == BasePlanVerdict.Kind.Accept, "BASEPLANMAP answer: a code fence round the object is fine");
    }

    static void Facts()
    {
        var input = Room();
        for (int i = 0; i < 10; i++) input.HostNotes.Add(new string('가', 100) + i);
        for (int i = 0; i < 15; i++) input.FarmLines.Add($"작물 {i}: 심는 바닥 Dirt");
        for (int i = 0; i < 12; i++) Obj(input.Area, "WoodDoor", "door", -6 + i, -8);
        Obj(input.Area, "WorkBench", "station", -9, 5, 2, 2); input.PlacedBy[(-9, 5)] = "Gemini";
        Obj(input.Area, "WoodenChest", "chest", 9, 5);
        for (int i = 0; i < 25; i++) Obj(input.Area, $"Chest{i}", "chest", 2 + (i % 5), 3 + (i / 5));
        input.Previous = new BasePlanRecord { BaseId = "base" };
        var z = new BasePlanZone { Id = "craft", Kind = "craft" }; z.Rects.Add((-9, 2, -2, 7)); input.Previous.Zones.Add(z);
        input.Previous.Rows.Add(new BasePlanRow { Zone = "craft", Kind = "make", X0 = -6, Y0 = 7, X1 = -3, Y1 = 7, Front = 'S' });
        input.Signal = "slot:chest1x1";
        var f = AIBasePlanMap.Facts(AIBasePlanMap.Build(input));
        string host = f.Find(l => l.StartsWith("호스트 말:")) ?? "";
        string doorsLine = f.Find(l => l.StartsWith("문: ")) ?? "";
        bool allDoors = !doorsLine.Contains(" 외 ") && doorsLine.Contains("(-6,-8) 문") && doorsLine.Contains("(2,-8) 문") && doorsLine.Contains("(5,-8) 문");
        bool allObjects = f.Contains("  WorkBench (-9,5) 2×2") && f.Contains("  WoodenChest (9,5) 1×1")
            && f.Contains("  Chest0 (2,3) 1×1") && f.Contains("  Chest12 (4,5) 1×1") && f.Contains("  Chest24 (6,7) 1×1") && !f.Exists(l => l.StartsWith("  외 "));
        Program.Check(f.Count > 30 && !f.Exists(l => l.Contains("줄 줄임"))
            && allDoors && allObjects
            && f.Contains("지금 기지 안 물건(옮기기 꺼짐 — 옮기지 않음):") && !f.Exists(l => l.Contains("놓음"))
            && f.Exists(l => l.StartsWith("앞 설계: ")) && f.Exists(l => l.StartsWith("앞 설계 줄: ")) && f.Exists(l => l.StartsWith("넓힐 까닭: "))
            && host.Length <= 7 + 600 + 5 * 3 && host.Contains("가9"),
            $"BASEPLANMAP facts: no 30-line / 8-door / 10-object cap ({f.Count} lines), preserves prev zones/rows/signal, keeps host notes within 6 · 600 chars");
        string p = AIBasePlanMap.Prompt(AIBasePlanMap.Build(Room()));
        Program.Check(p.StartsWith(AIBasePlanMap.Intro) && p.Contains("[게임 사실]") && p.Contains("[답 형식]") && p.Contains("[사실]") && p.Contains("[지도]") && p.Contains("[공간 표]") && !p.Contains("[상황]") && !p.Contains("넓힐 까닭"),
            "BASEPLANMAP prompt (3판 3.1): the purpose, [게임 사실], [답 형식], [사실], the map, [공간 표]; no [상황] without a signal or '설계 다시'");
    }

    static void PrevRowOpenSegments()
    {
        var partial = Room();
        Obj(partial.Area, "WoodenChest", "chest", -5, 7);
        Obj(partial.Area, "WoodenChest", "chest", -3, 7);
        partial.Previous = new BasePlanRecord { BaseId = "base" };
        partial.Previous.Rows.Add(new BasePlanRow { Zone = "craft", Kind = "make", X0 = -6, Y0 = 7, X1 = -2, Y1 = 7, Front = 'S' });
        partial.Previous.Rows.Add(new BasePlanRow { Zone = "craft", Kind = "make", X0 = -6, Y0 = 7, X1 = -2, Y1 = 7, Front = 'S' });
        var fPartial = AIBasePlanMap.Facts(AIBasePlanMap.Build(partial));
        string partialLine = fPartial.Find(l => l.StartsWith("앞 설계 줄: ")) ?? "";
        Program.Check(partialLine == "앞 설계 줄: craft make [-6,7]→[-6,7] front S · craft make [-4,7]→[-4,7] front S · craft make [-2,7]→[-2,7] front S",
            $"BASEPLANMAP OpenRowSegments partial: emits deduplicated unoccupied contiguous segments ({partialLine})");

        var full = Room();
        for (int x = 2; x <= 4; x++) Obj(full.Area, "WoodenChest", "chest", x, 7);
        full.Previous = new BasePlanRecord { BaseId = "base" };
        full.Previous.Rows.Add(new BasePlanRow { Zone = "store", Kind = "chest", X0 = 2, Y0 = 7, X1 = 4, Y1 = 7, Front = 'S' });
        var fFull = AIBasePlanMap.Facts(AIBasePlanMap.Build(full));
        Program.Check(!fFull.Exists(l => l.StartsWith("앞 설계 줄: ")),
            "BASEPLANMAP OpenRowSegments full: omits '앞 설계 줄:' when every tile of every previous row holds an object");
    }

    static void S2Dump()
    {
        string dir = Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "baseplan");
        bool read = AreaInput.TryRead(File.ReadAllText(Path.Combine(dir, "core-bed-r64.area-input.json")), out var a, out string why);
        if (!read) { Program.Check(false, "BASEPLANMAP S2 dump: the area-input reads — " + why); return; }
        var input = new BasePlanInput { Area = a, Members = 3, DigFacts = Ready() };   // 검수 K2: the map with B4's marks (H by its rule)
        var dump = ExpJson.GetO(ExpJson.Parse(File.ReadAllText(Path.Combine(dir, "core-bed-r64.area-input.json"))) as Dictionary<string, object>, "dump");
        input.CraftableCatalog = ExpJson.GetI(dump, "craftable_catalog", -1);   // 재검수 G9: 543 — the cave's mushrooms are no person's
        var g = AIBasePlanMap.Build(input);
        string text = AIBasePlanMap.MapText(g);
        string want = Path.Combine(dir, "core-bed-r64.map.txt");
        string have = File.Exists(want) ? File.ReadAllText(want).Replace("\r\n", "\n") : null;
        if (have != text) File.WriteAllText(Path.Combine(Path.GetTempPath(), "core-bed-r64.map.txt"), text);
        Program.Check(have == text, $"BASEPLANMAP S2 dump: the map text of core-bed-r64 (no range, no overlay, the dig facts all there) is the fixture byte for byte ({text.Length} chars; a different one is in {Path.Combine(Path.GetTempPath(), "core-bed-r64.map.txt")})");
        string prompt = AIBasePlanMap.Prompt(g);
        Program.Check(g.Main.x1 - g.Main.x0 + 1 <= 64 && g.Main.y1 - g.Main.y0 + 1 <= 64 && prompt.Length < 12000, $"BASEPLANMAP S2 dump: the window is at most 64×64 {g.Main}, the whole prompt {prompt.Length} chars");
    }

    static void NotWired()
    {
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var users = new List<string>();
        foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            if (f.Contains(Path.DirectorySeparatorChar + "Core" + Path.DirectorySeparatorChar)) continue;
            string s = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(f), @"//[^\n]*", "");
            if (System.Text.RegularExpressions.Regex.IsMatch(s, @"\b(AIBasePlanMap|AIBasePlanRules|BasePlanInput|BasePlanGrid|BasePlanVerdict|AIFarmPlanRules|FarmPlanInput|FarmPlanVerdict)\b")) users.Add(f);
        }
        // 기지 설계 B8a: the game state AIBasePlan.cs builds the input (BasePlanInput) and the prompt for a send; the placing (B9) still calls nothing
        Program.Check(BasePlanSources.OnlyFiles(dir, users, "AIBasePlan.Farm.cs", "AIBasePlan.Judge.cs", "AIBasePlan.Placement.cs", "AIBasePlan.Widen.cs"),
            "Base plan map input wiring: staging the game state only in the owning source files — " + string.Join(", ", users));
    }
}
