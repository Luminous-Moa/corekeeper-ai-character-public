// BASEPLANFACTS: 기지 설계 ①단계 B8b (Core/AIBasePlanFacts.cs, design.md 2026-11-15-기지설계-1단계 고침 6 B8b · 3.2 · 6A.2 · 6A.3;
// plan-b8.md 1.4 '읽기 끝 콜백', 7장 4): what the game's read adds to the base_plan input — the boxes and tiles read for the overlay,
// one read cell → its PlanTile (tilled, crop, not hoeable, the ground's tileset), the map's marks from it ('d' ',' 'p', the ground
// line), the immune tiles, the dig facts from the game's tables (the ledger null → nothing dug; a copy; the rows' lookups; the map
// before: PrevCode; the tiles read: ImmuneRead), the made-wall rule, PlacedBy from the board, water out of the read, and brain.Gear
// (review-b8b 확인 2: a stuck key keeps the pickaxe value it went stuck with — released only by a better one, across sessions too).
using System;
using System.Collections.Generic;

public static class BasePlanFactsTests
{
    public static void Run() { Boxes(); Crops(); ToRead(); TileOf(); MapMarks(); Facts(); NoLedger(); Made(); PlacedBy(); Gear(); }

    static PlanCellRead Ground(string ts = "Dirt", bool? hoe = true) => new PlanCellRead { Loaded = true, TopGround = true, TopTileset = ts, Hoeable = hoe };

    // the window of the map (range box + 6) and 2 more, clipped to the area
    static void Boxes()
    {
        var input = BasePlanMapTests.Room();   // range x -10..10, y -8..8 in a ±40 area
        var b = AIBasePlanFacts.ReadBoxes(input);
        var w = AIBasePlanMap.WindowBoxes(input);
        Program.Check(w.Count == 1 && w[0] == (-16, -14, 16, 14) && b.Count == 1 && b[0] == (-18, -16, 18, 16),
            $"BASEPLANFACTS boxes: the map's window (range box + 6: {(w.Count > 0 ? w[0].ToString() : "none")}) and 2 tiles more are read ({(b.Count > 0 ? b[0].ToString() : "none")})");
        var small = BasePlanMapTests.Room(12);
        var sb = AIBasePlanFacts.ReadBoxes(small);
        Program.Check(sb.Count == 1 && sb[0] == (-12, -12, 12, 12) && AIBasePlanFacts.ReadBoxes(new BasePlanInput()).Count == 0,
            "BASEPLANFACTS boxes: clipped to the area (±12); no area → none");
    }

    // a crop is a 'plant' object that is not a planter
    static void Crops()
    {
        var input = BasePlanMapTests.Room(); var a = input.Area;
        BasePlanMapTests.Obj(a, "CarrockSeed", "plant", 2, 2);
        BasePlanMapTests.Obj(a, "PlanterBox", "plant", 4, 2);
        BasePlanMapTests.Obj(a, "Chest", "chest", 6, 2);
        var c = AIBasePlanFacts.CropTiles(a);
        Program.Check(c.Count == 1 && c.Contains((2, 2)) && AIBasePlanFacts.CropTiles(null).Count == 0,
            "BASEPLANFACTS crops: a plant object on tilled ground is a crop; a planter box and a chest are not");
    }

    // '.' '#' and the crop tiles, each once; not '=' (the area-input's rails), not water / lava (the moat), not other objects
    static void ToRead()
    {
        var input = BasePlanMapTests.Room(); var a = input.Area;
        a.Set(1, 1, '='); a.rails.Add((1, 1));
        a.Set(2, 1, '~'); a.Set(3, 1, '^');
        BasePlanMapTests.Obj(a, "CarrockSeed", "plant", 2, 2);
        BasePlanMapTests.Obj(a, "Chest", "chest", 6, 2);
        var crops = AIBasePlanFacts.CropTiles(a);
        var boxes = new List<(int x0, int y0, int x1, int y1)> { (0, 0, 6, 2), (0, 0, 6, 2) };
        var t = AIBasePlanFacts.TilesToRead(a, boxes, crops);
        var set = new HashSet<(int x, int y)>(t);
        Program.Check(set.Count == t.Count && t.Count == 21 - 4 && set.Contains((0, 0)) && set.Contains((2, 2)) && !set.Contains((1, 1)) && !set.Contains((2, 1)) && !set.Contains((3, 1)) && !set.Contains((6, 2)),
            $"BASEPLANFACTS tiles to read: '.', '#' and a crop's tile, each once over two boxes ({t.Count}); a rail '=' (the area-input's rails), the moat's water '~' / lava '^' and a chest are not read");
        a.Set(-18, -16, '#');
        var edge = AIBasePlanFacts.TilesToRead(a, AIBasePlanFacts.ReadBoxes(input), crops);
        Program.Check(edge.Contains((-18, -16)) && !edge.Contains((-19, -16)), "BASEPLANFACTS tiles to read: the boxes' walls too (the immune layer), none past them");
        a.Set(4, 1, 'B');
        Program.Check(AIBasePlanFacts.TilesToRead(a, boxes, crops).Contains((4, 1)), "BASEPLANFACTS tiles to read (review-b8b 좋음 5): a made wall 'B' too — user_walls may dig it, so its immune layer is read");
    }

    // one cell → its overlay
    static void TileOf()
    {
        var tilled = AIBasePlanFacts.TileOf('.', new PlanCellRead { Loaded = true, Dug = true, TopDug = true, TopTileset = "Dirt" }, false);
        var bare = AIBasePlanFacts.TileOf('.', Ground(), false);
        var noHoe = AIBasePlanFacts.TileOf('.', Ground("Sand", false), false);
        var unknownList = AIBasePlanFacts.TileOf('.', Ground("Sand", null), false);
        var notGround = AIBasePlanFacts.TileOf('.', new PlanCellRead { Loaded = true }, false);
        var crop = AIBasePlanFacts.TileOf('O', new PlanCellRead { Loaded = true, Dug = true, TopDug = true, TopTileset = "Dirt" }, true);
        bool unloaded = AIBasePlanFacts.TileOf('.', new PlanCellRead { Loaded = false, Dug = true }, false) == null;
        Program.Check(tilled != null && tilled.Tilled && !tilled.NoHoe && tilled.Ground == "Dirt"
                      && bare != null && !bare.Tilled && !bare.NoHoe && bare.Ground == "Dirt"
                      && noHoe != null && noHoe.NoHoe && noHoe.Ground == "Sand"
                      && unknownList != null && !unknownList.NoHoe
                      && notGround != null && notGround.NoHoe && notGround.Ground == ""
                      && crop != null && crop.Crop && crop.Tilled && crop.Ground == "Dirt"
                      && unloaded && AIBasePlanFacts.TileOf('O', Ground(), false) == null && AIBasePlanFacts.TileOf('#', new PlanCellRead { Loaded = true, Immune = true }, false) == null,
            "BASEPLANFACTS tile: tilled (a dug layer) · bare ground (its tileset) · not hoeable (its tileset not in the hoe's list, or not ground on top) · the list unknown → the hoe may try · a crop's object tile (crop, tilled) · unloaded, another object, a wall → nothing");
    }

    // the map from the overlay: 'd' tilled, ',' not hoeable, 'p' a crop's object tile, '.' bare; the ground line; the immune tiles back
    static void MapMarks()
    {
        var input = BasePlanMapTests.Room(); var a = input.Area;
        BasePlanMapTests.Obj(a, "CarrockSeed", "plant", 2, 2);
        a.Set(5, -8, '#'); a.tilesets[AreaInput.TileKey(5, -8)] = "Dirt";
        var crops = AIBasePlanFacts.CropTiles(a);
        var tiles = AIBasePlanFacts.TilesToRead(a, AIBasePlanFacts.ReadBoxes(input), crops);
        PlanCellRead Read(int x, int y)
        {
            if ((x, y) == (5, -8)) return new PlanCellRead { Loaded = true, Immune = true };
            if ((x, y) == (2, 2) || (x, y) == (1, 0)) return new PlanCellRead { Loaded = true, Dug = true, TopDug = true, TopTileset = "Dirt" };
            if ((x, y) == (3, 0)) return Ground("Sand", false);
            if ((x, y) == (4, 0)) return new PlanCellRead { Loaded = false };
            return Ground();
        }
        var readOk = new HashSet<(int x, int y)>();
        var immune = AIBasePlanFacts.Overlay(input, tiles, crops, Read, readOk);
        var g = AIBasePlanMap.Build(input);
        Program.Check(g.At(1, 0) == 'd' && g.At(3, 0) == ',' && g.At(2, 2) == 'p' && g.At(0, 0) == '.' && g.At(4, 0) == '.' && immune.Count == 1 && immune.Contains((5, -8)),
            $"BASEPLANFACTS map: tilled 'd' ({g.At(1, 0)}), not hoeable ',' ({g.At(3, 0)}), a crop 'p' ({g.At(2, 2)}), bare '.', an unloaded tile as the area code; the immune wall back ({immune.Count})");
        Program.Check(readOk.Count == tiles.Count - 1 && !readOk.Contains((4, 0)) && readOk.Contains((5, -8)) && readOk.Contains((0, 0)),
            $"BASEPLANFACTS map (review-b8b 좋음 5): the tiles read are given back (ImmuneRead: {readOk.Count} of {tiles.Count}) — an unloaded tile is not among them");
        var plain = BasePlanMapTests.Room(); BasePlanMapTests.Obj(plain.Area, "CarrockSeed", "plant", 2, 2);
        Program.Check(AIBasePlanMap.Build(plain).At(2, 2) == '*', "BASEPLANFACTS map: with no overlay a plant object stays '*' (B6 and the tests before, byte for byte)");
    }

    // the dig facts from the tables: lookups only, the ledger a copy, the map before
    static void Facts()
    {
        var ledger = new AIPlacedWalls();
        ledger.Note(11, 0, "WallDirtBlock", "Gemini", 1, new[] { (0, 0) });
        var rows = new Dictionary<string, AIBasePlanFacts.WallRow>(StringComparer.Ordinal)
        {
            ["Dirt"] = new AIBasePlanFacts.WallRow { Known = true, Health = 50 },
            ["Stone"] = new AIBasePlanFacts.WallRow { Known = true, Health = 100, Reduction = 30 },
            ["Clay"] = new AIBasePlanFacts.WallRow { Known = true, Health = 60, Made = true },
            ["Boom"] = new AIBasePlanFacts.WallRow { Known = true, Health = 40, Explosive = true },
            ["Hard"] = new AIBasePlanFacts.WallRow { Known = false },
        };
        var before = AreaInput.Blank("w", 0, 0, 3, '.'); before.Set(1, 1, '#');
        var f = AIBasePlanFacts.DigFacts(ledger, new HashSet<(int x, int y)> { (9, 9) }, rows, 25, new HashSet<(int x, int y)> { (7, 7) }, before);
        ledger.Note(12, 0, "WallDirtBlock", "Gemini", 2, new[] { (0, 0) });    // after: the facts keep their copy
        rows["Dirt"] = new AIBasePlanFacts.WallRow();
        Program.Check(f.Ready && f.Ledger.Count == 1 && f.Ledger.Contains(11, 0) && !f.Ledger.Contains(12, 0) && f.Remembered.Contains((9, 9)) && f.Immune.Contains((7, 7)) && f.BestDamage == 25
                      && f.WallData("Dirt") == (50, 0) && f.WallData("Stone") == (100, 30) && f.WallData("Hard") == null && f.WallData("Nope") == null && f.WallData(null) == null
                      && f.MadeTileset("Clay") && !f.MadeTileset("Dirt") && !f.MadeTileset("Nope") && f.Explosive("Boom") && !f.Explosive("Dirt")
                      && f.PrevCode(0, 0) == '.' && f.PrevCode(1, 1) == '#' && f.PrevCode(9, 9) == '\0',
            "BASEPLANFACTS dig facts: ready; the ledger and the rows are copies (a wall noted, a row changed after: not seen); wall data · made · explosive by tileset (unknown: none); remembered, immune, the best pickaxe; PrevCode the map before ('\\0' outside)");
        var noPrev = AIBasePlanFacts.DigFacts(ledger, null, null, 0, null, null);
        Program.Check(noPrev.Ready && noPrev.PrevCode == null && noPrev.Remembered == null && noPrev.Immune == null && noPrev.WallData("Dirt") == null && noPrev.ImmuneRead == null,
            "BASEPLANFACTS dig facts: nothing known → none given (no map before, no rows: no wall data, so Check digs no tile)");
        var read = new HashSet<(int x, int y)> { (1, 1) };
        var withRead = AIBasePlanFacts.DigFacts(ledger, null, null, 0, null, null, read);
        read.Add((2, 2));
        Program.Check(withRead.ImmuneRead != null && withRead.ImmuneRead.Contains((1, 1)) && !withRead.ImmuneRead.Contains((2, 2)),
            "BASEPLANFACTS dig facts (review-b8b 좋음 5): the tiles read go in as ImmuneRead (a copy)");
    }

    // 시험 14 (plan-b8 5장): the ledger not read or broken (.bad) → null → nothing dug, every natural wall H
    static void NoLedger()
    {
        var f = AIBasePlanFacts.DigFacts(null, null, new Dictionary<string, AIBasePlanFacts.WallRow> { ["Dirt"] = new AIBasePlanFacts.WallRow { Known = true, Health = 50 } }, 25, null, null);
        var input = BasePlanMapTests.Room(); input.DigFacts = f;
        var g = AIBasePlanMap.Build(input);
        bool allH = true;
        for (int x = -16; x <= 16; x++) for (int y = -14; y <= 14; y++) if (input.Area.At(x, y) == '#' && g.At(x, y) != 'H' && g.At(x, y) != 'x') allH = false;
        var ok = AIBasePlanFacts.DigFacts(new AIPlacedWalls(), null, new Dictionary<string, AIBasePlanFacts.WallRow> { ["Dirt"] = new AIBasePlanFacts.WallRow { Known = true, Health = 50 } }, 25, null, null);
        var input2 = BasePlanMapTests.Room(); input2.DigFacts = ok;
        var g2 = AIBasePlanMap.Build(input2);
        bool someDig = Array.Exists(g2.Sym, c => AIBasePlanMap.IsMaterial(c)), noneDig = !Array.Exists(g.Sym, c => AIBasePlanMap.IsMaterial(c));
        Program.Check(!f.Ready && f.Missing().Contains("놓은 벽 장부를 아직 읽지 못함") && allH && noneDig && g.Warnings.Exists(w => w.Contains("장부")) && ok.Ready && someDig,
            "BASEPLANFACTS no ledger (시험 14): the ledger null (not read, or broken: .bad) → not ready, every natural wall H (no material mark) and a warning; with a ledger the room's dirt walls may be dug (material marks)");
    }

    // a wall item made by a recipe, not the natural ones that are craftable too
    static void Made()
    {
        Program.Check(AIBasePlanFacts.MadeWall("WallWoodBlock", true) && !AIBasePlanFacts.MadeWall("WallWoodBlock", false) && !AIBasePlanFacts.MadeWall("WallSnowBlock", true)
                      && !AIBasePlanFacts.MadeWall("WallForestExplosiveBlock", true) && !AIBasePlanFacts.MadeWall("", true) && !AIBasePlanFacts.MadeWall(null, true),
            "BASEPLANFACTS made wall: craftable and not in AIBaseWalls.NaturalMadeWalls (snow, the two natural explosive walls)");
    }

    // the board's stations an AI placed → the facts line says who
    static void PlacedBy()
    {
        var input = BasePlanMapTests.Room(); var a = input.Area;
        BasePlanMapTests.Obj(a, "Furnace", "station", 2, 2, 2, 2);
        BasePlanMapTests.Obj(a, "Chest", "chest", 6, 2);
        AIBasePlanFacts.PlacedBy(input, new[] { (2, 2, "Gemini"), (2, 2, "Grok"), (6, 2, ""), (30, 30, "Claude") });
        var facts = string.Join("\n", AIBasePlanMap.Facts(AIBasePlanMap.Build(input)));
        Program.Check(input.PlacedBy.Count == 2 && input.PlacedBy[(2, 2)] == "Gemini" && !input.PlacedBy.ContainsKey((6, 2)) && facts.Contains("지금 기지 안 물건(옮기기 꺼짐 — 옮기지 않음):\n  Furnace (2,2) 2×2\n  Chest (6,2) 1×1") && !facts.Contains("놓음"),
            "BASEPLANFACTS placed by: a station's tile → the member who placed it (the first one; no name: none); the move-off facts lines name no owner");
    }

    // B8b gear · review-b8b 확인 2 (HEAD): a stuck key keeps the pickaxe value it went stuck with (Pick, in the record); a gear look
    // releases it only when the members' best is higher than that — a new session neither releases it for nothing nor misses a
    // pickaxe made in between; a key with no Pick (an older record) takes the value seen; a dig_off key stays
    static void Gear()
    {
        var w = new BasePlanFlowTests.W("llm");
        var rec = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0, AreaRev = 1, AreaSource = "llm" }; w.Set.Put(rec);
        var s = new BasePlanSignal { Key = "slot:station9x9", Tries = 2, Stuck = true, Said = true };             // an older record: no Pick
        var off = new BasePlanSignal { Key = "slot:station2x2", Tries = 1, Stuck = true, StuckWhy = BasePlanSignal.DigOff, Said = true };
        rec.Signals.Add(s); rec.Signals.Add(off);
        var first = w.B.Gear(rec, w.Look, 40);          // no Pick: it takes 40 (the record to be saved), nothing released
        bool took = first.Count == 0 && s.Stuck && s.Pick == 40 && off.Pick == 0 && w.B.TakeChanged();
        var same = w.B.Gear(rec, w.Look, 40);
        var down = w.B.Gear(rec, w.Look, 20);           // what they carry went down (a pickaxe broke, a member left)
        var back = w.B.Gear(rec, w.Look, 40);
        bool held = s.Stuck && s.Pick == 40 && same.Count == 0 && down.Count == 0 && back.Count == 0 && !w.B.TakeChanged();
        var better = w.B.Gear(rec, w.Look, 60);
        bool freed = better.Count == 1 && better[0] == "slot:station9x9" && !s.Stuck && s.Tries == 0 && !s.Said && s.Pick == 0 && off.Stuck && w.B.TakeChanged()
                     && w.Logged("stuck released (a better pickaxe: mining damage now 60; was slot:station9x9 40)");
        s.Stuck = true; s.Pick = 60;
        var away = new BasePlanLook { On = true, BaseId = "base", X = 30, Y = 0, AreaOn = true, AreaSource = "llm", AreaRev = 1 };
        var other = w.B.Gear(rec, away, 80);            // another base point: the record is not of it
        var none = w.B.Gear(rec, new BasePlanLook { On = false, BaseId = "base" }, 999);
        Program.Check(took && held && freed && other.Count == 0 && s.Stuck && none.Count == 0 && w.B.Gear(rec, w.Look, 0).Count == 0,
            "BASEPLANFACTS gear (review-b8b 확인 2): a stuck key with no Pick takes the value seen (saved, nothing released); the same, lower and back again release nothing; higher than its Pick → released (tries 0, said again, Pick cleared; a dig_off key stays) and saved; another base point, the switch off, 0 → nothing");

        // a new session (review-b8b 좋음 4 (가)·(나), by the same rule): the record's Pick 60 — the first look at 60 releases nothing
        // (no release for nothing); a pickaxe made while away (80 at the first look) releases at once
        var w2 = new BasePlanFlowTests.W("llm");
        var rec2 = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0, AreaRev = 1, AreaSource = "llm" }; w2.Set.Put(rec2);
        var k = new BasePlanSignal { Key = "slot:station9x9", Tries = 2, Stuck = true, Pick = 60 }; rec2.Signals.Add(k);
        bool kept = w2.B.Gear(rec2, w2.Look, 60).Count == 0 && k.Stuck && !w2.B.TakeChanged();
        var w3 = new BasePlanFlowTests.W("llm");
        var rec3 = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0, AreaRev = 1, AreaSource = "llm" }; w3.Set.Put(rec3);
        var k3 = new BasePlanSignal { Key = "slot:station9x9", Tries = 2, Stuck = true, Pick = 60 }; rec3.Signals.Add(k3);
        bool made = w3.B.Gear(rec3, w3.Look, 80).Count == 1 && !k3.Stuck;
        Program.Check(kept && made, "BASEPLANFACTS gear (review-b8b 확인 2): across sessions by the record's Pick — the first look at the same value releases nothing; a better pickaxe made in between releases at once");

        // a key that goes stuck keeps the value the last gear look saw (the answer has no dig tile: stuck at once)
        var w4 = new BasePlanFlowTests.W("llm");
        var rec4 = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0, AreaRev = 1, AreaSource = "llm" }; w4.Set.Put(rec4);
        w4.B.Gear(rec4, w4.Look, 30);
        w4.B.Judged(rec4, "slot:station9x9", new BasePlanVerdict { SignalSolved = false, SignalWhy = "자리 없음" }, "");
        var k4 = rec4.Signal("slot:station9x9");
        bool keeps = k4 != null && k4.Stuck && k4.Pick == 30;
        // the record keeps it (stuck_pick, only when set); an older file without it reads 0
        var set = new AIBasePlanSet(); set.Put(rec4);
        string text = set.Write();
        bool round = AIBasePlanSet.TryRead(text, out var back4) == AIBasePlanSet.ReadResult.Ok && back4.Find("base").Signal("slot:station9x9")?.Pick == 30 && text.Contains("\"stuck_pick\":30");
        var plain = new AIBasePlanSet(); plain.Put(new BasePlanRecord { BaseId = "base", Signals = { new BasePlanSignal { Key = "farm", Stuck = true } } });
        string ptext = plain.Write();
        bool none0 = !ptext.Contains("stuck_pick") && AIBasePlanSet.TryRead(ptext, out var pb) == AIBasePlanSet.ReadResult.Ok && pb.Find("base").Signal("farm")?.Pick == 0;
        Program.Check(keeps && round && none0,
            "BASEPLANFACTS gear (review-b8b 확인 2): a key that goes stuck keeps the last gear look's value (Pick 30); the record writes it as stuck_pick and reads it back; with no value nothing is written and an older file reads 0");
    }
}
