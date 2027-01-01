// FARMBEDS: the farm_plan answer's beds (Core/AIFarmBeds.cs) — the shape read, the beds kept (seed, ground), the bed tiles (crop,
// rail, outside the zone, overlap, water and no-dig), the crop's tiles and the 40 fix cap, the block simulation with the dug blocks
// used again (the host's bag not counted), no beds, the ground fix off, the zone not known, widening; the blocks to spare (F6); the record.
using System;
using System.Collections.Generic;
using System.Linq;

public static class FarmBedsTests
{
    public static void Run() { ReadShape(); ValidBeds(); BadTiles(); PlantedTiles(); Overlap(); WaterNoDig(); CropTiles(); FixCap(); Blocks(); Reuse(); NoBeds(); TilledFix(); GroundOff(); NotKnown(); ManyGrounds(); Widen(); Spare(); GroundRows(); }

    static FarmFit Fit(params (int x, int y, char code, string ground)[] tiles)
    {
        var f = new FarmFit { Known = true, DigOn = false };
        f.SeedGrounds["CarrockSeed"] = new List<string> { "Stone" };
        f.SeedGrounds["HeartBerrySeed"] = new List<string> { "Dirt" };
        f.SeedGrounds["MixSeed"] = new List<string> { "Dirt", "Sand" };
        foreach (var t in tiles) f.Zone.Add(new FarmZoneTile { X = t.x, Y = t.y, Code = t.code, Ground = t.ground });
        return f;
    }
    static (int, int, char, string)[] Row(int y, int x0, int x1, string ground, char code = '.')
    {
        var l = new List<(int, int, char, string)>();
        for (int x = x0; x <= x1; x++) l.Add((x, y, code, ground));
        return l.ToArray();
    }
    static FarmPlanVerdict V(params (string seed, int tiles)[] crops)
    {
        var v = new FarmPlanVerdict { Result = FarmPlanVerdict.Kind.Accept };
        foreach (var c in crops) v.Crops.Add((c.seed, c.tiles, "w"));
        return v;
    }
    static FarmBed Bed(string seed, string ground, params (int, int, int, int)[] rects)
    {
        var b = new FarmBed { Seed = seed, Ground = ground };
        b.Rects.AddRange(rects);
        return b;
    }
    static FarmBedStock Stock(params (string ts, int usable, int host)[] s)
    {
        var st = new FarmBedStock();
        foreach (var x in s) { st.Usable[x.ts] = x.usable; st.Host[x.ts] = x.host; st.Item[x.ts] = "Wall" + x.ts + "Block"; }
        return st;
    }
    static FarmBedsResult Run1(FarmPlanVerdict v, FarmFit f, FarmBedStock s, params FarmBed[] beds) => AIFarmBeds.Check(v, AIFarmBeds.Valid(beds, v, f, null), f, s);
    static FarmFitCrop Crop(FarmBedsResult r, string seed) => r.Crops.Find(c => c.Seed == seed);
    static string Xs(IEnumerable<FarmBedFix> f) => string.Join(",", f.Select(x => x.X));

    // the shape: no beds → none; an item not an object, no seed, no rects, a bad rect dropped; merge before limiting each bed; corners in any order
    static void ReadShape()
    {
        var w = new List<string>();
        var none = AIFarmBeds.Read(ExpJson.Parse("{\"crops\":[]}") as Dictionary<string, object>, w);
        var d = ExpJson.Parse("{\"beds\":[1,{\"ground\":\"Stone\",\"rects\":[[0,0,1,1]]},{\"seed\":\"CarrockSeed\"},{\"seed\":\"CarrockSeed\",\"rects\":[[0,0,1.5,1]]},"
            + "{\"seed\":\"CarrockSeed\",\"ground\":\"Stone\",\"rects\":[[5,6,2,-1],[0,0,0,0],[1,1,1,1],[2,2,2,2],[3,3,3,3]]}]}") as Dictionary<string, object>;
        var beds = AIFarmBeds.Read(d, w);
        Program.Check(none.Count == 0 && beds.Count == 1 && beds[0].Seed == "CarrockSeed" && beds[0].Ground == "Stone" && AIFarmBeds.MaxRects == 16 && beds[0].Rects.Count == 5 && beds[0].Rects[0] == (2, -1, 5, 6) && w.Count == 5,
            $"FB1 답 꼴: beds:[{{seed, ground, rects}}] read; bad items dropped with a warning each, five rects kept, corners ordered ({w.Count}: {string.Join(" | ", w)})");

        FarmBed Read(string rects)
        {
            w.Clear();
            var answer = ExpJson.Parse("{\"beds\":[{\"seed\":\"CarrockSeed\",\"rects\":[" + rects + "]}]}") as Dictionary<string, object>;
            return AIFarmBeds.Read(answer, w).Single();
        }
        var actual = Read("[-1,-5,0,-5],[2,-5,2,-5],[1,-6,2,-6],[-4,-7,2,-7],[-4,-8,2,-8]");
        Program.Check(w.Count == 0 && actual.Rects.SequenceEqual(new[] { (-1,-5,0,-5), (2,-5,2,-5), (1,-6,2,-6), (-4,-8,2,-7) }),
            "FB1 adjacent rows merge without losing the last row or filling gaps");
        var chain = Read("[0,0,3,0],[0,1,1,1],[3,1,2,1],[1,0,3,1]");
        Program.Check(w.Count == 0 && chain.Rects.Single() == (0,0,3,1), "FB1 merge across both axes and overlapping spans until stable");
        string spaced = string.Join(",", Enumerable.Range(0, 17).Select(x => $"[{2*x},0,{2*x},0]"));
        var merged = Read(spaced + ",[31,0,31,0]");
        Program.Check(w.Count == 0 && merged.Rects.Count == 16 && merged.Rects[15] == (30,0,32,0), "FB1 late bridge merges before the cap");
        var capped = Read(spaced + ",[32,0,33,0]");
        Program.Check(capped.Rects.SequenceEqual(Enumerable.Range(0, 16).Select(x => (2*x,0,2*x,0)))
            && w.Count == 1 && w[0].Contains("직사각형 17개 중 앞 16개만 씀"), "FB1 cap and warning use the merged count");
    }

    // kept: a seed of the crops on one of its grounds; no ground — the one ground, or none with several
    static void ValidBeds()
    {
        var f = Fit(); var v = V(("CarrockSeed", 4), ("MixSeed", 2), ("HeartBerrySeed", 2)); var w = new List<string>();
        var l = AIFarmBeds.Valid(new[] { Bed("SunSeed", "Stone", (0, 0, 0, 0)), Bed("CarrockSeed", "Dirt", (0, 0, 0, 0)), Bed("CarrockSeed", "", (0, 0, 0, 0)), Bed("MixSeed", "", (0, 0, 0, 0)), Bed("HeartBerrySeed", "Dirt", (0, 0, 0, 0)) }, v, f, w);
        Program.Check(l.Count == 3 && l[0].Seed == "CarrockSeed" && l[0].Ground == "Stone" && l[1].Seed == "MixSeed" && l[1].Ground == "" && l[2].Ground == "Dirt" && w.Count == 2,
            "FB2 bed 검사 1: a seed not in crops and a ground not the seed's — dropped; no ground: the seed's one ground, '' with several");
    }

    // a crop tile ('p'), a tile near rail or laid floor, a tile outside the zone: not a bed tile; a bed with no tile left: dropped
    static void BadTiles()
    {
        var f = Fit((0, 0, 'p', "Dirt"), (1, 0, '.', "Dirt"), (2, 0, '.', "Dirt"));
        f.Zone[1] = new FarmZoneTile { X = 1, Y = 0, Code = '.', Ground = "Dirt", NearRail = true };
        var r = Run1(V(("CarrockSeed", 3)), f, Stock(("Stone", 9, 0)), Bed("CarrockSeed", "Stone", (0, 0, 5, 0)), Bed("CarrockSeed", "Stone", (20, 20, 30, 30)));
        Program.Check(Xs(r.Fixes) == "2" && r.Warnings.Exists(x => x.Contains("쓸 칸이 없음")),
            $"FB3 칸 거르기: of x 0..5 only x2 is a fix tile (x0 a crop, x1 near rail, 3..5 outside); a bed all outside — dropped ({Xs(r.Fixes)})");
    }

    static void PlantedTiles()
    {
        // 1) All-'p' same-ground bed with own CropSeed: 0 bed-drop warnings, 0 Fixes, all 4 tiles taken
        var fAllP = Fit(Row(0, 0, 3, "Dirt", 'p'));
        for (int i = 0; i < fAllP.Zone.Count; i++) { var z = fAllP.Zone[i]; z.CropSeed = "HeartBerrySeed"; fAllP.Zone[i] = z; }
        var rAllP = Run1(V(("HeartBerrySeed", 4)), fAllP, Stock(("Dirt", 0, 0)), Bed("HeartBerrySeed", "Dirt", (0, 0, 3, 0)));
        var cAllP = Crop(rAllP, "HeartBerrySeed");
        bool allPOk = rAllP.Fixes.Count == 0 && !rAllP.Warnings.Exists(w => w.Contains("버림")) && cAllP.Taken.Count == 4 && cAllP.Tiles == 4;

        // 2) 'p' tile belonging to another bed's seed is not stolen; unknown or non-bed CropSeed on matching ground is accepted with fix=false
        var fMix = Fit((0, 0, 'p', "Dirt"), (1, 0, 'p', "Dirt"), (2, 0, 'p', "Dirt"), (3, 0, 'p', "Dirt"), (4, 0, 'p', "Stone"));
        void SetSeed(int idx, string seed) { var z = fMix.Zone[idx]; z.CropSeed = seed; fMix.Zone[idx] = z; }
        SetSeed(0, "HeartBerrySeed");
        SetSeed(1, "CarrockSeed"); // belongs to another bed
        SetSeed(2, "");            // unknown crop
        SetSeed(3, "WildSeed");    // not in bedSeeds
        SetSeed(4, "CarrockSeed");
        var rMix = Run1(
            V(("HeartBerrySeed", 4), ("CarrockSeed", 2)),
            fMix,
            Stock(("Dirt", 5, 0), ("Stone", 5, 0)),
            Bed("HeartBerrySeed", "Dirt", (0, 0, 3, 0)),
            Bed("CarrockSeed", "Stone", (1, 0, 4, 0)));
        var cHb = Crop(rMix, "HeartBerrySeed");
        var cCr = Crop(rMix, "CarrockSeed");
        bool noStealOk = cHb.Taken.Contains((0, 0)) && !cHb.Taken.Contains((1, 0)) && cHb.Taken.Contains((2, 0)) && cHb.Taken.Contains((3, 0))
            && cCr.Taken.Contains((4, 0)) && rMix.Fixes.Count == 0;

        // 3) RefitFarm with 0-stock saved seed: when fit.SeedGrounds includes the saved seed, planted 'p' bed & patches are preserved (omitting it would drop Total to 0).
        var savedFarm = new BasePlanFarm { Total = 4, Unix = 100 };
        savedFarm.Crops.Add(new BasePlanCrop { Seed = "CarrockSeed", Tiles = 4 });
        savedFarm.Beds.Add(Bed("CarrockSeed", "", (0, 0, 3, 0)));
        var fZeroStock = Fit(Row(0, 0, 3, "Stone", 'p'));
        for (int i = 0; i < fZeroStock.Zone.Count; i++) { var z = fZeroStock.Zone[i]; z.CropSeed = "CarrockSeed"; fZeroStock.Zone[i] = z; }
        AIBasePlanFlow.RefitFarm(savedFarm, fZeroStock);
        bool refitKept = savedFarm.Total == 4 && savedFarm.Crops.Count == 1 && savedFarm.Beds.Count == 1 && savedFarm.Patches.Count == 1 && savedFarm.Fixes.Count == 0;

        var savedFarmMissing = new BasePlanFarm { Total = 4, Unix = 100 };
        savedFarmMissing.Crops.Add(new BasePlanCrop { Seed = "CarrockSeed", Tiles = 4 });
        savedFarmMissing.Beds.Add(Bed("CarrockSeed", "", (0, 0, 3, 0)));
        var fMissingGround = Fit(Row(0, 0, 3, "Stone", 'p'));
        fMissingGround.SeedGrounds.Remove("CarrockSeed");
        for (int i = 0; i < fMissingGround.Zone.Count; i++) { var z = fMissingGround.Zone[i]; z.CropSeed = "CarrockSeed"; fMissingGround.Zone[i] = z; }
        AIBasePlanFlow.RefitFarm(savedFarmMissing, fMissingGround);
        bool missingWouldDrop = savedFarmMissing.Total == 0;

        // 4) Planted 'p' tiles whose old crop is removed or shrunk out of its bed can schedule deferred ground fixes (runtime Mark still protects growing crops until harvested)
        var fSwap = Fit((0, 0, 'p', "Dirt"), (1, 0, 'p', "Dirt"), (2, 0, 'p', "Dirt"), (3, 0, 'p', "Dirt"));
        void SetSwap(int idx, string seed) { var z = fSwap.Zone[idx]; z.CropSeed = seed; fSwap.Zone[idx] = z; }
        SetSwap(0, "GlowingTulipSeed"); // removed from plan
        SetSwap(1, "GlowingTulipSeed"); // removed from plan
        SetSwap(2, "HeartBerrySeed");   // shrunk out of HeartBerrySeed's new bed (only x=3 stays)
        SetSwap(3, "HeartBerrySeed");   // stays in HeartBerrySeed's new bed
        var rSwap = Run1(
            V(("CarrockSeed", 3), ("HeartBerrySeed", 1)),
            fSwap,
            Stock(("Stone", 10, 0)),
            Bed("CarrockSeed", "Stone", (0, 0, 2, 0)),
            Bed("HeartBerrySeed", "Dirt", (3, 0, 3, 0)));
        bool swapFixOk = Xs(rSwap.Fixes) == "0,1,2"
            && Crop(rSwap, "CarrockSeed").Tiles == 3 && Crop(rSwap, "CarrockSeed").Taken.Count == 3
            && Crop(rSwap, "HeartBerrySeed").Tiles == 1 && Crop(rSwap, "HeartBerrySeed").Taken.Contains((3, 0));

        // 5) Planted 'p' tile belonging to another crop's own new bed is NOT stolen for a ground fix
        var fProtect = Fit((0, 0, 'p', "Dirt"), (1, 0, 'p', "Dirt"));
        { var z0 = fProtect.Zone[0]; z0.CropSeed = "HeartBerrySeed"; fProtect.Zone[0] = z0; }
        { var z1 = fProtect.Zone[1]; z1.CropSeed = "GlowingTulipSeed"; fProtect.Zone[1] = z1; }
        var rProtect = Run1(
            V(("CarrockSeed", 2), ("HeartBerrySeed", 1)),
            fProtect,
            Stock(("Stone", 10, 0)),
            Bed("CarrockSeed", "Stone", (0, 0, 1, 0)),
            Bed("HeartBerrySeed", "Dirt", (0, 0, 0, 0)));
        bool protectFixOk = Xs(rProtect.Fixes) == "1" && Crop(rProtect, "HeartBerrySeed").Taken.Contains((0, 0));

        Program.Check(allPOk && noStealOk && refitKept && missingWouldDrop && swapFixOk && protectFixOk,
            $"FB3b planted 'p' beds & deferred ground fixes: all-p ({allPOk}), no-steal ({noStealOk}), zero-stock RefitFarm kept ({refitKept}), missing SeedGrounds drops ({missingWouldDrop}), swap-fix ({swapFixOk}: {Xs(rSwap.Fixes)}), protect-own ({protectFixOk}: {Xs(rProtect.Fixes)})");
    }

    // overlap: the bed before wins
    static void Overlap()
    {
        var f = Fit(Row(0, 0, 3, "Dirt"));
        var r = Run1(V(("CarrockSeed", 2), ("HeartBerrySeed", 4)), f, Stock(("Stone", 5, 0)), Bed("CarrockSeed", "Stone", (0, 0, 1, 0)), Bed("HeartBerrySeed", "Dirt", (0, 0, 3, 0)));
        var hb = Crop(r, "HeartBerrySeed");
        Program.Check(Xs(r.Fixes) == "0,1" && hb.Taken.Select(t => t.x).OrderBy(x => x).SequenceEqual(new[] { 2, 3 }) && hb.Tiles == 2,
            "FB4 겹침: Carrock's bed takes x0,x1 first; HeartBerry's bed over them keeps x2,x3 only");
    }

    // a fix tile next to water or on ground the shovel cannot dig: dropped (the warning); a tile of the right ground there: kept
    static void WaterNoDig()
    {
        var f = Fit(Row(0, 0, 3, "Dirt"));
        f.Zone[0] = new FarmZoneTile { X = 0, Y = 0, Code = '.', Ground = "Dirt", NearWater = true };
        f.Zone[1] = new FarmZoneTile { X = 1, Y = 0, Code = '.', Ground = "Dirt", NoDig = true };
        f.Zone[3] = new FarmZoneTile { X = 3, Y = 0, Code = '.', Ground = "Stone", NearWater = true };
        var r = Run1(V(("CarrockSeed", 4)), f, Stock(("Stone", 5, 0)), Bed("CarrockSeed", "Stone", (0, 0, 3, 0)));
        var c = Crop(r, "CarrockSeed");
        Program.Check(Xs(r.Fixes) == "2" && c.Taken.Contains((3, 0)) && r.Warnings.Exists(x => x.Contains("2칸은 물 옆·삽 불가라 못 팜")),
            "FB5 물 옆: the fix tiles near water / no-dig dropped with a warning; the Stone tile near water still the crop's");
    }

    // a bed over its crop's tiles: the fix tiles cut from the back first
    static void CropTiles()
    {
        var f = Fit((0, 0, '.', "Stone"), (1, 0, '.', "Stone"), (2, 0, '.', "Dirt"), (3, 0, '.', "Dirt"));
        var r = Run1(V(("CarrockSeed", 3)), f, Stock(("Stone", 5, 0)), Bed("CarrockSeed", "Stone", (0, 0, 3, 0)));
        var c = Crop(r, "CarrockSeed");
        Program.Check(Xs(r.Fixes) == "2" && c.Tiles == 3 && c.Taken.Count == 3 && !c.Taken.Contains((3, 0)),
            "FB6 tiles 넘음: 4 bed tiles for 3 — the last fix tile (x3) cut, the right tiles kept");
    }

    // over 40 fix tiles in one answer: cut from the back
    static void FixCap()
    {
        var f = Fit(Row(0, 0, 49, "Dirt"));
        var r = Run1(V(("CarrockSeed", 50)), f, Stock(("Stone", 100, 0)), Bed("CarrockSeed", "Stone", (0, 0, 49, 0)));
        Program.Check(r.Fixes.Count == 40 && r.Fixes.Last().X == 39 && r.Warnings.Exists(x => x.Contains("40칸을 넘어")),
            $"FB7 40칸 한도: 50 fix tiles → the first 40 ({r.Fixes.Count})");
    }

    // the simulation: Stone 2 for 4 Dirt tiles to Stone — 2 fixed, the crop cut with the blocks line (the host's 5 not counted)
    static void Blocks()
    {
        var f = Fit(Row(0, 0, 3, "Dirt"));
        var r = Run1(V(("CarrockSeed", 4)), f, Stock(("Stone", 2, 5), ("Dirt", 0, 0)), Bed("CarrockSeed", "Stone", (0, 0, 3, 0)));
        var c = Crop(r, "CarrockSeed");
        Program.Check(Xs(r.Fixes) == "0,1" && r.Fixes[0].Was == "Dirt" && r.Fixes[0].To == "Stone" && c.Tiles == 2 && c.Short == 2 && c.Blocks == 0
                      && r.Spare["Stone"] == 0 && r.Spare["Dirt"] == 2 && c.Warning.Contains("WallStoneBlock 2개 더 있으면 CarrockSeed 2칸(호스트 가방에 5)"),
            $"FB8 블록 시뮬레이션: 2 usable Stone blocks — 2 tiles, the 2 dug Dirt blocks spare, the host's bag in the words only ({c.Warning})");
    }

    // the dug blocks used again: a bed before that turns Stone tiles to Dirt gives the Stone blocks the next bed uses
    static void Reuse()
    {
        var f = Fit(Row(1, 0, 1, "Stone").Concat(Row(0, 0, 3, "Dirt")).ToArray());
        var r = Run1(V(("HeartBerrySeed", 2), ("CarrockSeed", 4)), f, Stock(("Stone", 2, 0), ("Dirt", 2, 0)), Bed("HeartBerrySeed", "Dirt", (0, 1, 1, 1)), Bed("CarrockSeed", "Stone", (0, 0, 3, 0)));
        Program.Check(r.Fixes.Count == 6 && Crop(r, "CarrockSeed").Tiles == 4 && Crop(r, "CarrockSeed").Short == 0,
            $"FB9 판 블록 재사용: HeartBerry's 2 Stone→Dirt tiles give 2 Stone blocks — Carrock gets 4 tiles from 2 blocks ({r.Fixes.Count})");
    }

    // no beds: the crops take the tiles already of their ground only (no fix tile)
    static void NoBeds()
    {
        var f = Fit((0, 0, '.', "Dirt"), (1, 0, '.', "Stone"), (2, 0, 'd', "Stone"));
        var r = Run1(V(("CarrockSeed", 4)), f, Stock(("Stone", 9, 0)));
        var c = Crop(r, "CarrockSeed");
        Program.Check(r.Fixes.Count == 0 && c.Tiles == 2 && c.Taken.Count == 2 && !c.Taken.Contains((0, 0)) && c.Warning != "",
            "FB10 beds 없음: no fix tile, the 2 Stone tiles only (the crop cut to 2)");
    }

    // a tilled empty tile of the wrong ground is a fix tile too
    static void TilledFix()
    {
        var f = Fit((0, 0, 'd', "Dirt"));
        var r = Run1(V(("CarrockSeed", 1)), f, Stock(("Stone", 1, 0)), Bed("CarrockSeed", "Stone", (0, 0, 0, 0)));
        Program.Check(Xs(r.Fixes) == "0" && Crop(r, "CarrockSeed").Tiles == 1, "FB11 일군 빈 칸도 바꿀 칸: a tilled Dirt tile in a Stone bed is fixed");
    }

    // the ground fix off: no fix tile, the right tiles of the bed kept
    static void GroundOff()
    {
        var f = Fit((0, 0, '.', "Stone"), (1, 0, '.', "Dirt")); f.GroundOn = false;
        var r = Run1(V(("CarrockSeed", 2)), f, Stock(("Stone", 9, 0)), Bed("CarrockSeed", "Stone", (0, 0, 1, 0)));
        var c = Crop(r, "CarrockSeed");
        Program.Check(r.Fixes.Count == 0 && c.Tiles == 1 && c.Taken.Contains((0, 0)) && c.Warning.Contains("baseplan-ground.off"), "FB12 ground.off: fix tiles 0, the Stone tile kept, the crop cut with the off line");
    }

    // the zone not read whole (or the table not known): the crops as answered, no tile, no fix
    static void NotKnown()
    {
        var f = Fit(Row(0, 0, 3, "Dirt")); f.ZoneKnown = false;
        var r = Run1(V(("CarrockSeed", 4)), f, Stock(("Stone", 9, 0)), Bed("CarrockSeed", "Stone", (0, 0, 3, 0)));
        Program.Check(r.Fixes.Count == 0 && Crop(r, "CarrockSeed").Tiles == 4 && Crop(r, "CarrockSeed").Taken.Count == 0, "FB13 구역 모름: as answered, no fix");
    }

    // a bed with no ground for a seed of several grounds: its tiles of those grounds only
    static void ManyGrounds()
    {
        var f = Fit((0, 0, '.', "Stone"), (1, 0, '.', "Sand"), (2, 0, '.', "Dirt"));
        var r = Run1(V(("MixSeed", 3)), f, Stock(("Dirt", 9, 0), ("Sand", 9, 0)), Bed("MixSeed", "", (0, 0, 2, 0)));
        var c = Crop(r, "MixSeed");
        Program.Check(r.Fixes.Count == 0 && c.Taken.Count == 2 && !c.Taken.Contains((0, 0)), "FB14 ground 없음·여럿: the Sand and Dirt tiles, the Stone tile not changed");
    }

    // still short with widening able to bring the ground (digging on, the ground around the zones): kept, not cut
    static void Widen()
    {
        var f = Fit(Row(0, 0, 3, "Dirt")); f.DigOn = true; f.Region.Add("Stone");
        var r = Run1(V(("CarrockSeed", 4)), f, Stock(("Stone", 2, 0)), Bed("CarrockSeed", "Stone", (0, 0, 3, 0)));
        var c = Crop(r, "CarrockSeed");
        Program.Check(r.Fixes.Count == 2 && c.Tiles == 4 && c.Short == 0 && c.Warning == "", "FB15 넓히기: short of blocks with Stone around and digging on — the crop kept at 4");
    }

    // the blocks to spare: the stock after the fix tiles still to do took theirs (a dug block given back used again), never above the stock now
    static void Spare()
    {
        var fixes = new[] { new FarmBedFix(0, 0, "Dirt", "Stone", "CarrockSeed"), new FarmBedFix(1, 0, "Dirt", "Stone", "CarrockSeed"), new FarmBedFix(0, 1, "Stone", "Dirt", "HeartBerrySeed") };
        var s = AIFarmBeds.Spare(fixes, new Dictionary<string, int> { ["Stone"] = 5, ["Dirt"] = 1 });
        var none = AIFarmBeds.Spare(null, new Dictionary<string, int> { ["Stone"] = 2 });
        var short1 = AIFarmBeds.Spare(fixes, new Dictionary<string, int> { ["Stone"] = 1 });
        Program.Check(s["Stone"] == 3 && s["Dirt"] == 0 && none["Stone"] == 2 && short1["Stone"] == 0 && !short1.ContainsKey("Dirt"),
            $"FB16 남는 블록(Spare): Stone 5 less the 2 fixes to Stone = 3; Dirt 1 less the fix to Dirt = 0; no fixes: the stock; a stock short — 0 ({s["Stone"]},{s["Dirt"]})");
    }

    // the grounds record: to and the wall · water states written and read back; an unknown state still dropped
    static void GroundRows()
    {
        var rec = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0 };
        rec.Grounds.Add(new BasePlanGround { X = 1, Y = 2, Was = "Dirt", To = "Stone", State = BasePlanGround.Wall, By = "A", Unix = 5 });
        rec.Grounds.Add(new BasePlanGround { X = 3, Y = 4, Was = "Dirt", To = "Stone", Now = "water/0", State = BasePlanGround.Water, By = "A", Unix = 6 });
        rec.Farm = new BasePlanFarm(); rec.Farm.Fixes.Add(new FarmBedFix(1, 2, "Dirt", "Stone", "CarrockSeed"));
        var set = new AIBasePlanSet(); set.Put(rec);
        string t = set.Write();
        var back = AIBasePlanSet.TryRead(t, out var read) == AIBasePlanSet.ReadResult.Ok ? read.Find("base") : null;
        string bad = t.Replace("\"state\":\"water\"", "\"state\":\"lake\"");
        var badBack = AIBasePlanSet.TryRead(bad, out var read2) == AIBasePlanSet.ReadResult.Ok ? read2.Find("base") : null;
        Program.Check(back != null && back.Grounds.Count == 2 && back.Grounds[0].To == "Stone" && back.Grounds[0].State == BasePlanGround.Wall && back.Grounds[1].State == BasePlanGround.Water
                      && back.Grounds[1].Now == "water/0" && back.Farm.Fixes.Count == 1 && back.Farm.Fixes[0].To == "Stone" && back.Farm.Fixes[0].Was == "Dirt" && read.Write() == t
                      && badBack != null && badBack.Grounds.Count == 1,
            "FB17 기록: grounds to · wall · water and the farm plan's fixes written and read back the same; an unknown state dropped");
    }
}
