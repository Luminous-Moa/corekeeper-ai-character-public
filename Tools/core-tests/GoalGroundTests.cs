using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using static AIReportGoalGround;

public static class GoalGroundTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "GOAL-GROUND " + what);
    static string Json(GoalGroundFacts f) => RenderJson(f, AIReportStock.Esc);

    public static void Run()
    {
        Targets();
        Planting();
        Visibility();
        Objects();
        ToolLevel();
        NoSpotResolved();
    }

    static void Targets()
    {
        foreach (var (verb, where) in new[] { ("farm","farm"), ("farm",""), ("farm","line:1,1,2,1"),
            ("gather","tile:1,1"), ("store","tile:1,1"), ("place","base"), ("place","boss:Glurch@1,2"),
            ("goto","core"), ("goto","rect:1,1,2,2"), ("goto","plan:a"), ("place","plan:missing") })
            Check(TryResolveSpec(verb, where) == null, "skip " + verb + " " + where);
        foreach (var where in new[] { "tile:2,3", "water:2,3", "chest:Chest@2,3", "station:Furnace@2,3",
            "pot:CookingPot@2,3", "ore:CopperOre@2,3", "boss:Glurch@2,3" })
            Check(TryResolveSpec("goto", where) != null && (where.StartsWith("boss:") || TryResolveSpec("place", where) != null), where);
        var slot = TryResolveSpec("place", "plan:bench", id => id == "bench" ? new BasePlanSlot { X = 4, Y = 3, W = 3, H = 2 } : null);
        var hits = CollectVisibleTargetTiles(slot, 5, 3, 8, 5, out long total, out long outside);
        Check(total == 6 && outside == 2 && hits.Count == 4 && hits.Contains((6,4)), "slot footprint");
        var unit = TryResolveSpec("place", "plan:single", id => new BasePlanSlot { W = 0, H = -1 });
        Check(CollectVisibleTargetTiles(unit, 0, 0, 1, 1, out total, out outside).Single() == (0,0) &&
            total == 1 && outside == 0, "minimum slot size");
        var huge = TryResolveSpec("farm", "rect:-10000,-10000,10000,10000");
        hits = CollectVisibleTargetTiles(huge, -1, -2, 1, 2, out total, out outside);
        Check(total == 400040001L && hits.Count == 15 && outside == total - 15, "clip before enumerating");
        hits = CollectVisibleTargetTiles(TryResolveSpec("place", "line:4,8,-2,8"), 0, 8, 2, 9, out total, out outside);
        Check(total == 7 && outside == 4 && hits.Count == 3, "reversed line");
        hits = CollectVisibleTargetTiles(TryResolveSpec("farm", "region:0,0;0,0;2,2"), 0, 0, 1, 1, out total, out outside);
        Check(total == 2 && outside == 1 && hits.Single() == (0,0), "internal region deduplication");
        hits = CollectVisibleTargetTiles(TryResolveSpec("goto", "tile:2147483647,1"), int.MaxValue, 1, int.MaxValue, 1, out total, out outside);
        Check(total == 1 && hits.Count == 1 && outside == 0, "inclusive integer endpoint");
    }

    static void Planting()
    {
        var spec = TryResolveSpec("farm", "rect:2,0,3,2");
        var cells = CollectVisibleTargetTiles(spec, 0, 0, 5, 5, out long total, out long outside);
        var tiles = cells.Select(p => new Tile { Ground = p.y == 2 ? "GroundDirtBlock" : "GroundStoneBlock",
            Dug = p.y == 2, Fits = p.y != 2, Hoeable = true, InPlan = false }).ToList();
        var n = Summarize(total, outside, tiles, "farm", "CarrockSeed");
        Check(n.Ground == "GroundStoneBlock 4칸(일굴 수 있음), GroundDirtBlock 2칸(일굴 수 있음)" &&
            n.Farm == "일군 빈 밭 2칸(마름), 밭 아님 4칸 · 밭 계획 안 0칸 / 밖 6칸" &&
            n.SeedFit == "CarrockSeed 심기 가능 빈 밭 0칸, 미경작 적합 4칸(GroundStoneBlock), 부적합 2칸(GroundDirtBlock)" &&
            !Json(n).Contains("\"where\""), "N06 stone and tilled dirt");
        foreach (var (mode, actual) in new[] { ("water",true), ("harvest",true), ("plant",false) })
        {
            string seed = CheckSeed("farm", mode, () => actual) ? "CarrockSeed" : null;
            Check(!Json(Summarize(6, 0, tiles, "farm", seed)).Contains("seed_fit"), "no seed fit for filter " + mode);
        }
        Check(CheckSeed("farm", "plant", () => true) &&
            !Json(Summarize(1, 0, new List<Tile> { new Tile() }, "farm", "CarrockSeed")).Contains("seed_fit"), "unknown fit");
        tiles = Enumerable.Range(0,4).Select(i => new Tile { Ground = "Stone", Fits = true, Dug = true }).ToList();
        tiles[0].Crop = "Carrock"; tiles[0].Ripe = true; tiles[1].Root = true;
        tiles[2].Objects.Add("WoodenWorkBench"); tiles[3].Wet = true; tiles[3].Field = true;
        n = Summarize(4, 0, tiles, "farm", "CarrockSeed");
        Check(n.SeedFit == "CarrockSeed 심기 가능 빈 밭 1칸, 점유 적합 3칸(Stone)" &&
            n.Farm.Contains("일군 빈 밭 1칸(물 줌)") && n.Farm.Contains("Carrock 익음") && n.Farm.Contains("큰뿌리") &&
            n.Farm.Contains("담당 밭 안 1칸 / 밖 3칸") && !n.Farm.Contains("계획"), "crop, root and facility occupy suitable soil");
        var protectedPlot = new Tile { Ground = "Stone", Fits = true, Dug = true, Immune = true };
        n = Summarize(1, 0, new[] { protectedPlot }, "farm", "CarrockSeed");
        Check(n.SeedFit == "CarrockSeed 심기 가능 빈 밭 0칸, 점유 적합(Stone)" &&
            n.Farm.EndsWith("담당 밭 밖") && !n.Farm.Contains("일군 빈 밭"), "protected plot cannot be planted");
        Check(Summarize(1, 0, new[] { tiles[3] }, "farm", null).Farm.EndsWith("담당 밭 안"), "assigned field");
    }

    static void Visibility()
    {
        foreach (var (outside, loaded, note) in new[] { (3,0,"화면 밖(미확인)"), (0,0,"청크 미로드(미확인)"),
            (2,0,"화면 밖·미로드(미확인)"), (1,1,null), (2,1,null), (0,1,null), (0,3,null) })
        {
            var tiles = Enumerable.Range(0,loaded).Select(i => new Tile { Ground = "Stone" }).ToList();
            var f = Summarize(3, outside, tiles, "goto", null);
            using var doc = JsonDocument.Parse(Json(f));
            var j = doc.RootElement;
            Check(f.Tiles == f.InView + f.OutOfView + f.Unloaded && j.GetProperty("in_view").GetInt64() == loaded &&
                j.TryGetProperty("out_of_view", out _) == (outside > 0) &&
                j.TryGetProperty("unloaded", out _) == (3 > outside + loaded) &&
                (note == null ? !j.TryGetProperty("note", out _) && f.Ground == $"Stone {loaded}칸" :
                    j.GetProperty("note").GetString() == note && !j.TryGetProperty("ground", out _)) &&
                !j.TryGetProperty("objects", out _) && !j.TryGetProperty("farm", out _) && !j.TryGetProperty("seed_fit", out _),
                $"outside {outside}, loaded {loaded}");
        }
        var one = Summarize(1, 0, new List<Tile> { new Tile { Wall = "Stone", Ore = true } }, "goto", null);
        Check(one.Ground == "벽 Stone·광석" && !Json(one).Contains("1칸"), "single tile");
        Check(Summarize(1, 0, new[] { new Tile { Lava = true } }, "goto", null).Ground == "용암", "lava alone");
        Check(Summarize(1, 0, new[] { new Tile { Water = true, Pit = true } }, "goto", null).Ground == "물·구덩이",
            "water and pit layers coexist");
    }

    static void Objects()
    {
        var wide = Footprint(10,10,-1,0,4,1).ToList();
        Check(wide.SequenceEqual(new[] { (9,10), (10,10), (11,10), (12,10) }), "even width uses the prefab offset");
        var visible = CollectVisibleTargetTiles(TryResolveSpec("place", "line:9,10,12,10"), 12, 9, 14, 11, out _, out _);
        Check(!visible.Contains((10,10)) && wide.Intersect(visible).Single() == (12,10), "only the far edge is visible");

        var overlap = new Tile { Immune = true, Pad = true };
        Check(Summarize(1, 0, new[] { overlap }, "place", null).Objects == "놓기 불가(코어 받침)", "pad takes priority");
        var targets = new Dictionary<(int,int), Tile> { [(1,1)] = new Tile { Pad = true }, [(1,2)] = new Tile { Immune = true } };
        Check(Summarize(2, 0, targets.Values, "place", null).Objects == "놓기 불가(코어 받침) 1칸, 놓기 불가(보호구역) 1칸",
            "distinct restrictions are both reported");
        var rotated = Footprint(1,0,0,-1,2,4).ToList();
        Check(rotated.Count == 8 && rotated.Contains((1,-1)) && rotated.Contains((2,2)) &&
            !rotated.Contains((3,0)), "rotated 4 by 2 footprint with vertical offset");
        foreach (var p in rotated)
            if (targets.TryGetValue(p, out var hit)) hit.Objects.Add("WoodenWorkBench");
        for (int i = 0; i < 10; i++) targets[(1,1)].Objects.Add("Item" + i);
        var f = Summarize(2, 0, targets.Values.ToList(), "place", null);
        Check(f.Objects.StartsWith("놓기 불가(코어 받침) 1칸, 놓기 불가(보호구역) 1칸, WoodenWorkBench 2칸") &&
            f.Objects.EndsWith("외 3종") && f.Objects.Contains("Item6") && !f.Objects.Contains("Item7"), "rotated non-anchor overlap and limits");
    }

    static void ToolLevel()
    {
        var blocks = new List<ExpRun> { new ExpRun { key = "gather:CopperOre", outcome = "blocked", cls = "tool_weak",
            c1 = new ExpCond { toolLv = 2, hpMax = 100 } } };
        ExpVerdict Judge(int level, double age) => ExpResolve.Judge(blocks, new ExpCond { toolLv = level, hpMax = 100 },
            age, -1, -1, -1, out _, out _);
        double late = ExpResolve.Wait("tool_weak", 1) + 1;
        Check(Judge(3,0) == ExpVerdict.Changed && Judge(2,late) == ExpVerdict.Standing &&
            Judge(1,late) == ExpVerdict.Standing && Judge(-1,0) == ExpVerdict.Standing &&
            Judge(-1,late) == ExpVerdict.Stale, "tool level rise, unchanged, lower and unknown");
    }

    static void NoSpotResolved()
    {
        var mainBlocks = new List<ExpRun>
        {
            new ExpRun { run = "r1", key = "place:TinWorkbench", outcome = "blocked", cls = "no_spot", placeSlot = 0, c1 = new ExpCond { hpMax = 100, seen = 100, seenUnit = 1 } },
            new ExpRun { run = "r2", key = "place:TinWorkbench", outcome = "blocked", cls = "no_spot", placeSlot = 0, c1 = new ExpCond { hpMax = 100, seen = 100, seenUnit = 1 } },
        };
        var outBlocks = new List<ExpRun>
        {
            new ExpRun { run = "r3", key = "place:TinWorkbench", outcome = "blocked", cls = "no_spot", placeSlot = -1, c1 = new ExpCond { hpMax = 100, seen = 100, seenUnit = 1 } },
        };
        var sameLand = new ExpCond { hpMax = 100, seen = 100, seenUnit = 1 };
        var moreLand = new ExpCond { hpMax = 100, seen = 100 + ExpResolve.SeenStep, seenUnit = 1 };
        var open = ExpResolve.Judge(mainBlocks, sameLand, 60, -1, -1, -1, out string whyOpen, out _, placeSlotLater: 1);
        var closed = ExpResolve.Judge(mainBlocks, moreLand, 60, -1, -1, -1, out _, out _, placeSlotLater: 0);
        var unknownNewLand = ExpResolve.Judge(mainBlocks, moreLand, 60, -1, -1, -1, out _, out _, placeSlotLater: -1);
        var outMoreLand = ExpResolve.Judge(outBlocks, moreLand, 60, -1, -1, -1, out _, out _, placeSlotLater: 0);
        var outMainOpen = ExpResolve.Judge(outBlocks, sameLand, 60, -1, -1, -1, out _, out _, placeSlotLater: 1);
        var roundTrip0 = ExpRun.From(ExpJson.Parse(mainBlocks[0].ToJson()) as Dictionary<string, object>);
        var roundTripNeg = ExpRun.From(ExpJson.Parse(outBlocks[0].ToJson()) as Dictionary<string, object>);
        Check(open == ExpVerdict.Changed && whyOpen.Contains("놓을 자리가 생김") && closed == ExpVerdict.Standing
              && unknownNewLand == ExpVerdict.Changed && outMoreLand == ExpVerdict.Changed && outMainOpen == ExpVerdict.Standing
              && roundTrip0?.placeSlot == 0 && roundTripNeg?.placeSlot == -1,
            $"no_spot resolution: main plan open -> Changed ({whyOpen}), closed -> Standing, outpost unaffected by main plan, ps JSON roundtrip ok");
    }
}
