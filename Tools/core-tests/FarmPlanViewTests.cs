// FARMVIEW: 기지 설계 ①단계 B11 (design.md 2026-11-15-기지설계-1단계 6.2 'PlanView' 고침 2 M5·M6 · 고침 3 N4·H9·G8·G9·N3, 9장 B11 줄;
// Core/AIFarmPlanView.cs, the patches of Core/AIFarmPlanFacts.Attach, AIFarmPlotOrder.PlanRoom). The farm goal's counts by the farm
// plan (Want · SeedsAvail · the end · the hoe's tiles · plant on the patch · the walk to the zone · the report line), and from the
// sources the game's lines in AIFarm.cs / AIBasePlan.cs (baseplan.off: AIFarm as before).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class FarmPlanViewTests
{
    public static void Run() { Patches(); SeedsOverPlan(); KeepOnly(); OthersTilled(); OldPlots(); RoomRule(); RoomOut(); WantRoom(); Order(); Tiles(); CutPatch(); Wired();
        PlantLeft(); TakeEnds(); WantByCrop(); Settle(); Rezone(); NoPatchPlant(); NoPatchTiles(); FixWired(); ZoneWalk(); }

    // HEAD 추가 고침 (확인 4 벗어난 점 2): a design and no farm plan to go by, no tile to till in view — walk to the nearest farm zone
    // tile out of view (not stand waiting); the zone all in view: no walk
    static void ZoneWalk()
    {
        var rects = new[] { (10, 0, 12, 2), (20, 5, 20, 5) };
        bool far = FarmPlanView.NearestZoneTile(rects, 0, 1, null, out var a);
        bool skip = FarmPlanView.NearestZoneTile(rects, 0, 1, (x, y) => x <= 11, out var b);
        bool none = FarmPlanView.NearestZoneTile(rects, 0, 1, (x, y) => true, out _);
        string farm = NoComments(Src("AIFarm.cs")), plan = BasePlanSources.Farm;
        string exact = Body(farm, "public static AICandidate ExactCandidate(World w, Entity p, AIObservation o, string curKey, LifeSelection request)");
        string zr = Body(plan, "public static List<(int x1, int y1, int x2, int y2)> FarmZoneRects(Unity.Mathematics.int2 meTile)");
        Program.Check(far && a == (10, 1) && skip && b == (12, 1) && !none && !FarmPlanView.NearestZoneTile(null, 0, 0, null, out _)
                      && exact.Contains("if (snap.plan == null && snap.zoneOnly != null && request.Mode == \"hoe\" && snap.Want > 0)")
                      && exact.Contains("FarmPlanView.NearestZoneTile(AIBasePlan.FarmZoneRects(me), me.x, me.y, (x, y) => AIVision.CanSee(o.pos, new int2(x, y)), out var zt)")
                      && zr.Contains("if (rec == null) return null;") && zr.Contains("if (rec.Farm != null && rec.Farm.Total > 0) return null;")
                      && zr.Contains("if (AIBasePlanFlow.FirstFarmReady(rec, null) != true) return new List<") && zr.Contains("(FarmRects(rec))"),
            "FARMVIEW HEAD 추가 고침: a design and no farm plan (judging, resting, total 0) with nothing to till in view — walk to the farm zone tile nearest out of view, not stand waiting; all in view: no walk");
    }

    static BasePlanFarm Farm(params (string seed, int tiles)[] crops)
    {
        var f = new BasePlanFarm();
        foreach (var c in crops) { f.Crops.Add(new BasePlanCrop { Seed = c.seed, Tiles = c.tiles }); f.Total += Math.Max(0, c.tiles); }
        return f;
    }
    static FarmPlanTile T(int x, string seed, bool tilled = false, bool crop = false, bool mine = false, bool room = false, bool inView = true) =>
        new FarmPlanTile { X = x, Y = 0, Seed = seed, Tilled = tilled, Crop = crop, Mine = mine, Room = room, InView = inView };
    static FarmPlanView View(BasePlanFarm f, IEnumerable<FarmPlanTile> tiles, (string seed, int n)[] seeds, int zonePlots = 0, int zoneInView = 0)
    {
        var i = new FarmPlanViewInput { Farm = f, ZonePlots = zonePlots, ZoneInView = zoneInView };
        i.Tiles.AddRange(tiles);
        foreach (var s in seeds) i.Seeds[s.seed] = s.n;
        return FarmPlanView.Make(i);
    }

    // 2.2 patches (5.4-2 '칸 나누기'): the fit's tiles per crop are the record's patches, as runs; read back the same; a fit not known: none
    static void Patches()
    {
        var fit = new FarmFit { Known = true };
        fit.SeedGrounds["HeartBerrySeed"] = new List<string> { "Dirt" }; fit.SeedGrounds["RockSeed"] = new List<string> { "Stone" };
        foreach (var (x, y, g) in new[] { (0, 1, "Dirt"), (1, 1, "Dirt"), (2, 1, "Dirt"), (0, 0, "Dirt"), (1, 0, "Stone"), (2, 0, "Stone") })
            fit.Zone.Add(new FarmZoneTile { X = x, Y = y, Code = '.', Ground = g });
        fit.Region.Add("Dirt"); fit.Region.Add("Stone");
        var v = new FarmPlanVerdict { Result = FarmPlanVerdict.Kind.Accept };
        v.Crops.Add(("HeartBerrySeed", 4, "w")); v.Crops.Add(("RockSeed", 2, "w"));
        var rec = new BasePlanRecord();
        AIBasePlanFlow.ApplyFarm(rec, v, "h", 1, fit);
        var p = rec.Farm.Patches;
        var set = new AIBasePlanSet(); set.Put(rec);
        var back = AIBasePlanSet.TryRead(set.Write(), out var read) == AIBasePlanSet.ReadResult.Ok ? read.Find("base")?.Farm : null;
        var none = new BasePlanRecord(); AIBasePlanFlow.ApplyFarm(none, v, "h", 1, null);
        Program.Check(p.Count == 2 && p[0].Seed == "HeartBerrySeed" && p[0].Runs.SequenceEqual(new[] { (1, 0, 2), (0, 0, 0) }) && p[1].Seed == "RockSeed" && p[1].Runs.SequenceEqual(new[] { (0, 1, 2) })
                      && back != null && back.Patches.Count == 2 && back.Patches[0].Runs.SequenceEqual(p[0].Runs) && none.Farm.Patches.Count == 0
                      && AIFarmPlanFacts.Runs(new[] { (3, 5), (1, 5), (2, 5), (2, 5), (9, 2) }).SequenceEqual(new[] { (5, 1, 3), (2, 9, 9) }),
            "FARMVIEW patches (2.2 · 5.4-2): the fit's tiles of each crop are its patch in runs (rows high y first, x joined, a tile once), read back the same; a fit not known: no patch");
    }

    // M5: seeds over the plan — the plan's tiles all tilled and planted, 10 seeds in hand: nothing worth digging, the goal ends
    // (before: Want = seeds − empty = 10, never done)
    static void SeedsOverPlan()
    {
        var f = Farm(("HeartBerrySeed", 4));
        var tiles = Enumerable.Range(0, 4).Select(x => T(x, "HeartBerrySeed", tilled: true, crop: true, mine: true));
        var v = View(f, tiles, new[] { ("HeartBerrySeed", 10) }, 4, 4);
        Program.Check(v.Want == 0 && !v.SeedsAvail && v.NothingLeft && v.Plots == 4 && v.InView == 4 && v.Short["HeartBerrySeed"] == 0 && v.PlanSeeds == 10,
            "FARMVIEW seeds over the plan (M5): the plan tilled and planted, 10 seeds in hand — Want 0, no seed to plant, nothing left: the farm goal ends");
    }

    // M5: only keep_seeds in hand — not plan seeds: none counted, nothing to plant, the goal ends
    static void KeepOnly()
    {
        var f = Farm(("HeartBerrySeed", 4)); f.KeepSeeds.Add("BombPepperSeed");
        var tiles = new[] { T(0, "HeartBerrySeed", tilled: true, crop: true, mine: true), T(1, "HeartBerrySeed", tilled: true, mine: true), T(2, "HeartBerrySeed", room: true), T(3, "HeartBerrySeed", room: true) };
        var v = View(f, tiles, new[] { ("BombPepperSeed", 20) }, 2, 2);
        // review-b11 좋음 12: the design's '끝남' (9장 B11 'keep_seeds만 있을 때 끝남') — room left but no plan seed to till it for: ends
        Program.Check(v.PlanSeeds == 0 && !v.SeedsAvail && v.Want == 0 && v.Empty.Count == 1 && v.Order.Count == 0 && v.NothingLeft && v.Room == 2 && v.Hoe.Count == 0 && v.Ends(0, 0),
            "FARMVIEW keep_seeds only (M5): seeds kept for the chests are not the plan's — PlanSeeds 0, no seed to plant, Want 0, nothing to hoe: room left, the goal still ends");
        var none = View(f, tiles.Select(t => { t.Room = false; return t; }), new[] { ("BombPepperSeed", 20) }, 2, 2);
        Program.Check(none.NothingLeft && none.Want == 0,
            "FARMVIEW keep_seeds only (M5): no room and no plan seed for my empty plan tile — nothing left, the goal ends");
    }

    // N4 '남이 계획을 다 일굼': others tilled every plan tile — nothing for me, my plots 0: the goal ends
    static void OthersTilled()
    {
        var f = Farm(("HeartBerrySeed", 3));
        var v = View(f, Enumerable.Range(0, 3).Select(x => T(x, "HeartBerrySeed", tilled: true, crop: true)), new[] { ("HeartBerrySeed", 5) });
        Program.Check(v.Tilled == 3 && v.Room == 0 && v.Want == 0 && v.NothingLeft && v.Plots == 0 && v.Empty.Count == 0,
            "FARMVIEW others tilled the plan (N4): the plan's tiles all tilled by others — Want 0, nothing left for me with my plots 0: the goal ends");
    }

    // N4 '계획 밖 옛 빈 칸 · 화면 밖 옛 칸': my old plots outside the plan are not tiles of it (not empty, not counted); plots and in view
    // are the farm zones' (the game counts them) — an old plot out of view outside the zones does not hold the goal
    static void OldPlots()
    {
        var f = Farm(("HeartBerrySeed", 2));
        var tiles = new[] { T(0, "HeartBerrySeed", tilled: true, crop: true, mine: true), T(1, "HeartBerrySeed", tilled: true, crop: true, mine: true) };
        var v = View(f, tiles, new[] { ("HeartBerrySeed", 3) }, zonePlots: 2, zoneInView: 2);
        var over = View(f, tiles, new[] { ("HeartBerrySeed", 3) }, zonePlots: 1, zoneInView: 5);
        Program.Check(v.Empty.Count == 0 && v.NothingLeft && v.Plots == 2 && v.InView == 2 && over.InView == 1,
            "FARMVIEW old plots (N4): an old empty plot outside the plan is not an empty plan tile; plots · in view are the zones' only (in view never over plots)");
    }

    // H9: FarmRoom is the hoe's rule — PlanHoe = NewPlot (the scan's rule) and the crop's ground; PlanRoom = it without the view
    static void RoomRule()
    {
        bool same = true;
        for (int m = 0; m < 128; m++)
        {
            bool inView = (m & 1) != 0, isPlot = (m & 2) != 0, blocked = (m & 4) != 0, ground = (m & 8) != 0, hoeable = (m & 16) != 0, stand = (m & 32) != 0, fits = (m & 64) != 0;
            same &= AIFarmPlotOrder.PlanHoe(inView, isPlot, blocked, ground, hoeable, stand, fits) == (AIFarmPlotOrder.NewPlot(inView, isPlot, blocked, ground, hoeable, stand) && fits);
            same &= AIFarmPlotOrder.PlanRoom(isPlot, blocked, ground, hoeable, stand, fits) == AIFarmPlotOrder.PlanHoe(true, isPlot, blocked, ground, hoeable, stand, fits);
        }
        Program.Check(same, "FARMVIEW room rule (H9): a plan tile is farm room iff the hoe would pick it in view (NewPlot) and it is the crop's ground — 'room left but the hoe picks none' only out of view");
    }

    // G8: the plan's tiles left to till are all out of view — the walk's tiles (RoomOut), none to hoe here
    static void RoomOut()
    {
        var f = Farm(("HeartBerrySeed", 3));
        var v = View(f, new[] { T(0, "HeartBerrySeed", tilled: true, crop: true, mine: true), T(1, "HeartBerrySeed", room: true, inView: false), T(2, "HeartBerrySeed", room: true, inView: false) }, new[] { ("HeartBerrySeed", 4) }, 1, 1);
        Program.Check(v.RoomInView == 0 && v.Hoe.Count == 0 && v.RoomOut.SequenceEqual(new[] { (1, 0), (2, 0) }) && v.Room == 2 && v.Want == 2 && !v.NothingLeft,
            "FARMVIEW room out of view (G8): the plan's room all out of view — nothing to hoe here, the walk's tiles listed, the goal not done");
    }

    // Want = min(total − tilled, plan seeds − my empty), at most the room (no hoe asked for tiles the hoe cannot take)
    static void WantRoom()
    {
        var f = Farm(("HeartBerrySeed", 6));
        var tiles = new List<FarmPlanTile> { T(0, "HeartBerrySeed", tilled: true, mine: true), T(1, "HeartBerrySeed", room: true), T(2, "HeartBerrySeed", room: true), T(3, "HeartBerrySeed"), T(4, "HeartBerrySeed"), T(5, "HeartBerrySeed") };
        var v = View(f, tiles, new[] { ("HeartBerrySeed", 10) }, 1, 1);
        var few = View(f, tiles, new[] { ("HeartBerrySeed", 2) }, 1, 1);
        Program.Check(v.Want == 2 && v.Left == 5 && v.Hoe.Count == 2 && v.Empty.SequenceEqual(new[] { (0, 0) }) && few.Want == 1 && v.SeedsAvail,
            "FARMVIEW want (M5): min(plan total − tilled, plan seeds − my empty) and no more than the room — 5 left, room 2 → 2; 2 seeds with 1 empty → 1");
    }

    // plant without an item: the plan's seeds I have, the most short first (keep_seeds, seeds out of the plan not listed)
    static void Order()
    {
        var f = Farm(("HeartBerrySeed", 2), ("RockSeed", 4), ("SunSeed", 3)); f.KeepSeeds.Add("BombPepperSeed");
        var tiles = new[] { T(0, "HeartBerrySeed", tilled: true, crop: true), T(1, "RockSeed", tilled: true, crop: true), T(2, "SunSeed", tilled: true, crop: true) };
        var v = View(f, tiles, new[] { ("HeartBerrySeed", 1), ("RockSeed", 1), ("BombPepperSeed", 9), ("SunSeed", 1) });
        Program.Check(v.Order.SequenceEqual(new[] { "RockSeed", "SunSeed", "HeartBerrySeed" }) && v.PlantOn((1, 0), "RockSeed") && !v.PlantOn((1, 0), "SunSeed") && v.PlantOn((1, 0), null),
            "FARMVIEW plant order (6.2 plant): the plan's seeds in hand, the most short first (Rock 3, Sun 2, Heart 1); a seed plants on its own patch only");
    }

    // the plan's tiles: each patch inside the zones (a tile once), no patch → the zone tiles for any plan crop (seed "")
    static void Tiles()
    {
        var f = Farm(("HeartBerrySeed", 3), ("RockSeed", 2));
        var p1 = new BasePlanPatch { Seed = "HeartBerrySeed" }; p1.Runs.Add((0, 0, 3)); f.Patches.Add(p1);
        var p2 = new BasePlanPatch { Seed = "RockSeed" }; p2.Runs.Add((0, 3, 4)); f.Patches.Add(p2);
        var t = FarmPlanView.PlanTiles(f, (x, y) => x <= 3, null, 100);
        var none = FarmPlanView.PlanTiles(Farm(("HeartBerrySeed", 3)), null, new[] { (7, 7), (8, 7) }, 100);
        var cap = FarmPlanView.PlanTiles(Farm(("HeartBerrySeed", 3)), null, new[] { (7, 7), (8, 7), (9, 7) }, 2);
        var v = View(Farm(("HeartBerrySeed", 3)), new[] { T(7, "", tilled: true, crop: true), T(8, "", tilled: true, mine: true) }, new[] { ("HeartBerrySeed", 1) }, 1, 1);
        Program.Check(t.Count == 4 && t[3] == (3, 0, "HeartBerrySeed") && !t.Exists(x => x.seed == "RockSeed") && none.SequenceEqual(new[] { (7, 7, ""), (8, 7, "") }) && cap.Count == 2
                      && v.Empty.Count == 1 && v.PlantOn((8, 0), "HeartBerrySeed") && v.Short["HeartBerrySeed"] == 1 && !v.NothingLeft,
            "FARMVIEW plan tiles: the patches inside the zones (a tile taken once, the first patch keeps it); no patch: the zone's tiles for any plan crop, the tilled ones given to the crops in order");
    }

    // a crop cut to 0 tiles keeps its row (F6 waits for blocks) — its patch tiles are no room to till
    static void CutPatch()
    {
        var f = Farm(("HeartBerrySeed", 1)); f.Crops.Add(new BasePlanCrop { Seed = "SunSeed", Tiles = 0, Short = 3, Blocks = 0 });
        var v = View(f, new[] { T(0, "HeartBerrySeed", tilled: true, crop: true), T(1, "SunSeed", room: true), T(2, "SunSeed", room: true) }, new[] { ("SunSeed", 5), ("HeartBerrySeed", 1) });
        Program.Check(v.Room == 0 && v.Want == 0 && !v.Short.ContainsKey("SunSeed") && v.Order.SequenceEqual(new[] { "HeartBerrySeed" }) && v.NothingLeft,
            "FARMVIEW cut crop: a crop cut to 0 keeps its row but its patch is no room and its seed is not planted");
    }

    // ------------------------------------------------------------------ review-b11 (the reviewer's probe scenes, HEAD's decisions)

    // 꼭 1: the plan's tiles all tilled, some still empty with their seed in hand — not done, seeds still to plant (scenes 1 · 2)
    static void PlantLeft()
    {
        var f = Farm(("HeartBerrySeed", 8));
        var tiles = Enumerable.Range(0, 8).Select(x => T(x, "HeartBerrySeed", tilled: true, crop: x < 6, mine: true));
        var v = View(f, tiles, new[] { ("HeartBerrySeed", 4) }, 8, 8);
        var f2 = Farm(("AId", 6), ("BId", 6));
        var t2 = Enumerable.Range(0, 6).Select(x => T(x, "AId", tilled: true, crop: true, mine: true)).Concat(Enumerable.Range(6, 6).Select(x => T(x, "BId", tilled: true, mine: true)));
        var v2 = View(f2, t2, new[] { ("BId", 6) }, 12, 12);
        var other = View(f2, t2, new[] { ("AId", 6) }, 12, 12);   // only the other crop's seed: nothing of mine to plant
        Program.Check(v.Empty.Count == 2 && v.Plantable && v.SeedsAvail && !v.NothingLeft && !v.Ends(0, 0) && v.Want == 0
                      && v2.Plantable && v2.SeedsAvail && !v2.Ends(0, 0) && !other.Plantable && other.NothingLeft && other.Ends(0, 0),
            "FARMVIEW review-b11 꼭 1: the plan tilled, my empty plan tiles with their seed in hand — still to plant (not done, the goal taken again); the other crop's seed only: done");
    }

    // 꼭 2: the goal is taken (CanFarm = !Ends) only when the end would not come at once — the plan bigger than the zone, the room all
    // fix tiles (scenes 3 · 4); something ripe or dry holds it
    static void TakeEnds()
    {
        var f = Farm(("HeartBerrySeed", 10));
        var full = View(f, Enumerable.Range(0, 6).Select(x => T(x, "HeartBerrySeed", tilled: true, crop: true, mine: true)), new[] { ("HeartBerrySeed", 5) }, 6, 6);
        var fix = View(Farm(("HeartBerrySeed", 4)), Enumerable.Range(0, 4).Select(x => T(x, "HeartBerrySeed")), new[] { ("HeartBerrySeed", 4) });
        bool same = true;
        foreach (var v in new[] { full, fix }) for (int r = 0; r < 2; r++) for (int d = 0; d < 2; d++) same &= v.Ends(r, d) == (v.NothingLeft && r == 0 && d == 0);
        Program.Check(full.SeedsAvail && full.NothingLeft && full.Ends(0, 0) && !full.Ends(1, 0) && !full.Ends(0, 1) && fix.NothingLeft && fix.Ends(0, 0) && same,
            "FARMVIEW review-b11 꼭 2: a plan bigger than the zone (all tilled and planted, seeds left) or room only in fix tiles — the goal ends and is not taken (one count); ripe or dry holds it");
    }

    // 꼭 2 · 확인 6: Want by crop — a crop's room is tilled only for its seeds (no hoeing A's patch with B's seeds)
    static void WantByCrop()
    {
        var f = Farm(("AId", 3), ("BId", 2));
        var tiles = new[] { T(0, "AId", room: true), T(1, "AId", room: true), T(2, "AId", room: true), T(3, "BId", tilled: true, crop: true), T(4, "BId", tilled: true, crop: true) };
        var onlyB = View(f, tiles, new[] { ("BId", 5) });
        var someA = View(f, tiles, new[] { ("AId", 2), ("BId", 5) });
        Program.Check(onlyB.Want == 0 && onlyB.Hoe.Count == 0 && onlyB.NothingLeft && onlyB.Room == 3 && someA.Want == 2 && someA.Hoe.Count == 3 && !someA.NothingLeft,
            "FARMVIEW review-b11 Want by crop: A's patch is not tilled for B's seeds (Want 0, nothing to hoe, done); with 2 of A's seeds → 2");
    }

    // 꼭 3: every plan crop's ground list read empty — not known (all null, the tile fits), as B10's Settle; one list known: kept
    static void Settle()
    {
        var all = new Dictionary<string, List<string>> { ["AId"] = new List<string>(), ["BId"] = new List<string>() };
        var one = new Dictionary<string, List<string>> { ["AId"] = new List<string>(), ["BId"] = new List<string> { "Dirt" } };
        var nul = new Dictionary<string, List<string>> { ["AId"] = new List<string>(), ["BId"] = null };
        Program.Check(FarmPlanView.SettleGrounds(all) && all.Values.All(g => g == null) && !FarmPlanView.SettleGrounds(one) && one["AId"].Count == 0 && one["BId"].Count == 1
                      && !FarmPlanView.SettleGrounds(nul) && nul["AId"] != null && !FarmPlanView.SettleGrounds(new Dictionary<string, List<string>>()),
            "FARMVIEW review-b11 꼭 3: every plan crop's ground list empty → all not known (the hoe tills any zone ground); a list with a ground or one not read: as they are");
    }

    // 확인 5: a same point design moved the farm zones — the patches dropped and the fit made again (RefitFarm); a fit not known: dropped
    static void Rezone()
    {
        BasePlanRecord Rec(params (int x1, int y1, int x2, int y2)[] rects) { var r = new BasePlanRecord(); var z = new BasePlanZone { Id = "f", Kind = "farm" }; z.Rects.AddRange(rects); r.Zones.Add(z); return r; }
        var a = Rec((0, 0, 3, 0)); var b = Rec((0, 0, 1, 0), (2, 0, 3, 0)); var c = Rec((0, 1, 3, 1));
        var fit = new FarmFit { Known = true };
        fit.SeedGrounds["HeartBerrySeed"] = new List<string> { "Dirt" };
        foreach (var x in Enumerable.Range(0, 4)) fit.Zone.Add(new FarmZoneTile { X = x, Y = 1, Code = '.', Ground = "Dirt" });
        fit.Region.Add("Dirt");
        var f = Farm(("HeartBerrySeed", 3)); f.Why = "w"; f.Unix = 7; f.Seen.Add("HeartBerrySeed");
        var p = new BasePlanPatch { Seed = "HeartBerrySeed" }; p.Runs.Add((0, 0, 2)); f.Patches.Add(p); f.Refit = true;
        AIBasePlanFlow.RefitFarm(f, fit);
        var g = Farm(("HeartBerrySeed", 3)); g.Refit = true;
        AIBasePlanFlow.RefitFarm(g, new FarmFit { Known = false });
        Program.Check(!FarmPlanView.ZonesDiffer(a, b) && FarmPlanView.ZonesDiffer(a, c) && !f.Refit && f.Patches.Count == 1 && f.Patches[0].Runs.SequenceEqual(new[] { (1, 0, 2) }) && f.Total == 3
                      && f.Unix == 7 && f.Why == "w" && f.Seen.SequenceEqual(new[] { "HeartBerrySeed" }) && !g.Refit && g.Patches.Count == 0 && g.Total == 3,
            "FARMVIEW review-b11 확인 5: the farm zones' tiles compared (the same tiles in other rects: not moved); the fit made again on the new zone — the patch remade there, the plan's words and time kept; a fit not known: no patch (the zone for every crop)");
    }

    // 확인 8: with no patch the plan's tiles take the plan's crops only — not keep_seeds or seeds out of the plan
    static void NoPatchPlant()
    {
        var f = Farm(("HeartBerrySeed", 2)); f.KeepSeeds.Add("BombPepperSeed");
        var v = View(f, new[] { T(0, "", tilled: true, mine: true), T(1, "", room: true) }, new[] { ("HeartBerrySeed", 3) }, 1, 1);
        Program.Check(v.PlantOn((0, 0), "HeartBerrySeed") && !v.PlantOn((0, 0), "BombPepperSeed") && !v.PlantOn((0, 0), "SunSeed") && v.PlantOn((0, 0), null) && v.IsPlanSeed("HeartBerrySeed") && !v.IsPlanSeed("BombPepperSeed"),
            "FARMVIEW review-b11 확인 8 (Q6): a tile with no patch takes the plan's crops only — keep_seeds and seeds out of the plan not");
    }

    // 좋음 9: a crop whose lists were not read (no patch) next to crops with patches — the zone tiles no patch holds are its tiles
    static void NoPatchTiles()
    {
        var f = Farm(("HeartBerrySeed", 2), ("UId", 2));
        var p = new BasePlanPatch { Seed = "HeartBerrySeed" }; p.Runs.Add((0, 0, 1)); f.Patches.Add(p);
        var t = FarmPlanView.PlanTiles(f, null, new[] { (0, 0), (1, 0), (2, 0), (3, 0) }, 100);
        var only = Farm(("HeartBerrySeed", 2)); only.Patches.Add(p);
        var none = FarmPlanView.PlanTiles(only, null, new[] { (0, 0), (5, 0) }, 100);
        var v = View(f, new[] { T(0, "HeartBerrySeed", tilled: true, crop: true), T(1, "HeartBerrySeed", tilled: true, crop: true), T(2, "?", room: true), T(3, "?", tilled: true, mine: true) }, new[] { ("UId", 3), ("HeartBerrySeed", 1) }, 1, 1);
        Program.Check(FarmPlanView.NoPatchCrops(f).SequenceEqual(new[] { "UId" }) && t.Count == 4 && t[2] == (2, 0, "?") && t[3] == (3, 0, "?") && none.Count == 2
                      && v.Want == 1 && v.Hoe.SequenceEqual(new[] { (2, 0) }) && v.PlantOn((3, 0), "UId") && !v.PlantOn((3, 0), "HeartBerrySeed") && v.Short["UId"] == 1 && v.Plantable,
            "FARMVIEW review-b11 좋음 9: a crop with no patch among patched ones gets the zone tiles no patch holds (its seeds only, tilled and planted there); none without such a crop");
    }

    // ------------------------------------------------------------------ the game's lines (sources)

    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");
    static string Between(string s, string a, string b)
    {
        int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return "";
        int j = s.IndexOf(b, i, StringComparison.Ordinal);
        return j > i ? s.Substring(i, j - i) : s.Substring(i);
    }
    static string Body(string s, string head)
    {
        int i = s.IndexOf(head, StringComparison.Ordinal); if (i < 0) return "";
        int b = s.IndexOf('{', i), d = 0;
        for (int k = b; k < s.Length; k++) { if (s[k] == '{') d++; else if (s[k] == '}' && --d == 0) return s.Substring(i, k - i + 1); }
        return "";
    }

    // review-b11 확인 4 · 5 · 6 · 7 · 8 · 꼭 2 · 3 · 좋음 10 · 11 (the game's side of the fixes)
    static void FixWired()
    {
        string farm = NoComments(Src("AIFarm.cs")), plan = BasePlanSources.Farm, flow = NoComments(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIBasePlanFlow.cs")));
        string take = Body(farm, "public static Snap Take(World server, Entity player, float3 me)"), pt = Body(farm, "static void PlanTake(World server, Entity player, float3 me, Snap s, AITileReader tr)");
        string npt = Body(farm, "private static List<int2> NewPlotTiles(World server, Entity player, float3 me, int n, out List<int2> avoided, Snap snap = null, bool designated = false)"), can = Body(farm, "public static string CanFarm(Snap s)");
        string cands = Body(farm, "public static List<AICandidate> Candidates(World w, Entity p, AIObservation o, string curKey)");
        string recAt = Body(plan, "static BasePlanRecord FarmRecAt(Unity.Mathematics.int2 meTile, out BasePlanLook l)"), zo = Body(plan, "public static Func<int, int, bool> FarmZoneOnly(Unity.Mathematics.int2 meTile)");
        string at = Body(plan, "public static FarmPlanNow FarmPlanAt(World server, Entity player, Unity.Mathematics.int2 meTile)"), widen = Body(plan, "public static string FarmWidenLine(Unity.Mathematics.int2 me)");
        string activeRec = Body(plan, "internal static BasePlanRecord ActiveMainRecord(out BasePlanLook l)");
        string inBase = Between(plan, "internal static bool InBaseOrFarm(", "public static Func<Unity.Mathematics.int2, bool> MainFarmZonePred()");
        string usableHelper = Between(plan, "internal static bool IsFarmZone(", "static BasePlanRecord FarmRecAt(");
        Program.Check(take.Contains("if (s.plan == null) s.zoneOnly = AIBasePlan.FarmZoneOnly(AIBody.TileOf(me));") && npt.Contains("if (zoneOnly != null && !zoneOnly(t.x, t.y) || !spots(t)) continue;")
                      && recAt.Contains("ActiveMainRecord(out l)") && activeRec.Contains("!CurrentWorldLoaded")
                      && zo.Contains("var rects = FarmZoneRects(meTile);") && zo.Contains("if (rects == null) return null;") && at.Contains("var rec = FarmRecAt(meTile, out var l);"),
            "FARMVIEW review-b11 확인 4 · 좋음 10: a design with a farm zone and no farm plan to go by (none, resting, every crop cut) — the hoe inside the zones; baseplan.off, no design or a plan: as before");
        Program.Check(recAt.Contains("InBaseOrFarm(rec, meTile)") && inBase.Contains("AIBasePlanPlace.InMain(t)") && inBase.Contains("InUsableFarmZone(rec.Zones, t)") && usableHelper.Contains("z.Kind == \"farm\"") && usableHelper.Contains("ContainsUsable(t.x, t.y)"),
            "FARMVIEW review-b11 확인 7: a member standing in a farm zone goes by the plan (past InMainBase's 20 tiles, with no outpost too)");
        Program.Check(at.Contains("if (rec.Farm.Refit)") && at.Contains("AIBasePlanFlow.RefitFarm(rec.Farm, fit);") && at.Contains("FarmPlanView.SettleGrounds(n.Grounds)")
                      && flow.Contains("if (same && prev.Farm != null && prev.Farm.Patches.Count > 0 && FarmPlanView.ZonesDiffer(prev, r)) { prev.Farm.Patches.Clear(); prev.Farm.Refit = true; }"),
            "FARMVIEW review-b11 확인 5 · 꼭 3: a same point design that moved the farm zones drops the patches and the fit is made again at the next read; every list empty: not known");
        string fetchSrc = NoComments(Src("AIFarmSeedFetch.cs"));
        Program.Check(pt.Contains("var chest = AIFarmSeedFetch.CountedSeeds(plan);") && pt.Contains("input.Bag[k] = b;") && !pt.Contains("OwnChests()") && !Regex.IsMatch(farm + plan, @"\bnow\.Chest\b|ChestSeeds\(")
                      && fetchSrc.Contains("public static bool Counted(AIBase.ChestMem c) => c != null && c.openedUnix != 0 && AIBasePlanPlace.InMain(c.tile);")
                      && fetchSrc.Contains("public static bool CountedReachable(AIBase.ChestMem c) => Counted(c) && !AIChestWay.Of(c.tile).NoWay;")
                      && fetchSrc.Contains("foreach (var c in AIBase.KnownChests())") && fetchSrc.Contains("if (!Counted(c)) continue;")
                      && fetchSrc.Contains("AIBase.ItemTakeCandidates(w, p, o, curKey, id => fetch.Contains(id.ToString()), 10,") && fetchSrc.Contains(", true, Counted, out bool anyRunning, out bool budgetExhausted, out string noRouteWhy);")
                      && cands.Contains("if (byPlan && !snap.plan.IsPlanSeed(seed.item.objectID.ToString())) continue;") && cands.Contains("if (byPlan) AIFarmSeedFetch.Candidates(w, p, o, curKey, snap, result);")
                      && !farm.Contains("planBag") && !farm.Contains("planChest"),
            "FARMVIEW review-b11 확인 6 · 8: the plan seeds counted are my bag's and the counted main base chests' — the chests the fetch takes from (known, opened, in the main base; one with no route lately leaves the count); with the plan only plan seeds are planted, and what is fetched is the plan view's Fetch");
        Program.Check(Regex.IsMatch(can, @"if \(s\.plan != null\) return !AIFarmPlotBook\.PlanEnds\(s, FieldSeen\(s\)\) \? null :") && can.IndexOf("s.plan != null", StringComparison.Ordinal) < can.IndexOf("s.SeedsAvail) return null;", StringComparison.Ordinal)
                      && !widen.Contains("캐기 동작은 아직 없음") && widen.Contains("AIBaseWiden.Line(wj)") && widen.Contains("(캐기 꺼짐 — 일감은 열어 둠)") && widen.Contains("판단 기다림") && !widen.Contains("넓히는 중"),   /* 기지 넓히기 W4: the job is dug now — its progress n/m */
            "FARMVIEW review-b11 꼭 2 · 좋음 11 · 기지 넓히기 W4: CanFarm with the plan is GoalDone's own count (!Ends); the widen line says what is so (the dig job's progress, digging off: left open; the judgement waited for)");
    }

    static void Wired()
    {
        string farm = NoComments(Src("AIFarm.cs")), plan = BasePlanSources.Farm;
        string take = Body(farm, "public static Snap Take(World server, Entity player, float3 me)"), pt = Body(farm, "static void PlanTake(World server, Entity player, float3 me, Snap s, AITileReader tr)");
        string done = Body(farm, "public static bool GoalDone(World server, Entity player, out string text)"), npt = Body(farm, "private static List<int2> NewPlotTiles(World server, Entity player, float3 me, int n, out List<int2> avoided, Snap snap = null, bool designated = false)");
        string elig = Body(farm, "private static List<int2> Eligible(World w, Entity p, float3 me, LifeSelection request, Snap snap, out List<int2> avoided, bool bound = true)"), life = Body(farm, "public static List<AILife.Entry> LifeEntries(");
        string exact = Body(farm, "public static AICandidate ExactCandidate(World w, Entity p, AIObservation o, string curKey, LifeSelection request)");
        string at = Body(plan, "public static FarmPlanNow FarmPlanAt(World server, Entity player, Unity.Mathematics.int2 meTile)"), widen = Body(plan, "public static string FarmWidenLine(Unity.Mathematics.int2 me)");
        int nothing = done.IndexOf("if (AIFarmPlotBook.PlanEnds(s, FieldSeen(s)))", StringComparison.Ordinal), plots = done.IndexOf("if (s.plots == 0 || !FieldSeen(s)) return false;", StringComparison.Ordinal);
        string recAt = Body(plan, "static BasePlanRecord FarmRecAt(Unity.Mathematics.int2 meTile, out BasePlanLook l)");   // review-b11 확인 7: the conditions in one place
        string activeRec = Body(plan, "internal static BasePlanRecord ActiveMainRecord(out BasePlanLook l)");
        string inBase = Between(plan, "internal static bool InBaseOrFarm(", "public static Func<Unity.Mathematics.int2, bool> MainFarmZonePred()");
        Program.Check(Regex.IsMatch(at, @"\{\s*var rec = FarmRecAt\(meTile, out var l\);\s*if \(rec\?\.Farm == null \|\| rec\.Farm\.Total <= 0 \|\| AIBasePlanFlow\.FirstFarmReady\(rec, null\) != true\) return null;")
                      && recAt.Contains("ActiveMainRecord(out l)") && activeRec.Contains("!CurrentWorldLoaded")
                      && recAt.Contains("InBaseOrFarm(rec, meTile)") && inBase.Contains("AIBasePlanPlace.InMain(t)")
                      && take.Contains("PlanTake(server, player, me, s, tr);") && Regex.IsMatch(pt, @"\{\s*var now = AIBasePlan\.FarmPlanAt\(server, player, AIBody\.TileOf\(me\)\);\s*if \(now == null\) return;")
                      && pt.Contains("ft.Room = AIFarmPlotOrder.PlanRoom(") && Regex.Matches(farm, @"AIFarmPlotOrder\.PlanRoom\(").Count == 1 && pt.Contains("v = FarmPlanView.Make(input);"),
            "FARMVIEW wired: the plan only with the switch on, a design and farm plan of the base point now and the member in the main base (M7); Take lays it over last (null: the snapshot as before); the room by the one rule (H9)");
        Program.Check(nothing > 0 && plots > nothing && npt.Contains("if (snap?.plan != null)\n") && npt.Contains("foreach (var h in snap.plan.Hoe)") && npt.Contains("if (snap.planNow.InZone(k.x, k.y)) zonePlots.Add(k);")
                      && elig.Contains("NewPlotTiles(w, p, me, count, out var hoeHeld, snap, designated)") && elig.Contains("snap.plan.PlantOn((t.x, t.y)") && elig.Contains("else tiles.AddRange(snap.emptyAll ?? snap.empty);")
                      && life.Contains("bool byPlan = snap.plan != null && !ExplicitItem(request);") && life.Contains("if (byPlan && !snap.plan.Order.Contains(seed.item.objectID.ToString())) continue;")
                      && life.Contains("var ps = AIBasePlan.On ? Take(w, p, o.pos) : null;")
                      && exact.Contains("if (snap.plan != null && request.Mode == \"hoe\" && snap.plan.Want > 0 && snap.plan.Hoe.Count == 0 && snap.plan.RoomOut.Count > 0)"),
            "FARMVIEW wired: the end of nothing left before the plots-in-view rule (N4); the hoe's candidates are the plan's tiles in view, ordered against the zones' plots (M6); plant on the item's patch, an explicit item anywhere (Q6); the seeds listed by the plan; the walk to the zone (G8); the widen line only with the switch on");
        Program.Check(widen.Contains("d.State != BasePlanDig.Planned && d.State != BasePlanDig.Doing && d.State != BasePlanDig.Paused") && widen.Contains("_brain.Pending(AIBasePlanFlow.BasePlan, l.BaseId)")
                      && Regex.IsMatch(widen, @"\{\s*if \(!On \|\|"),
            "FARMVIEW wired: the widen line takes planned · doing · paused dig jobs (N3), else the widen judgement on its way (G9); nothing with the switch off");
    }
}
