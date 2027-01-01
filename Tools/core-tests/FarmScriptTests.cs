// FS: unit tests for Core/AIFarmScript.cs single-point decision rules, seed selector, end rules, stall guards, and C2 wiring.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Unity.Mathematics;

public static class FarmScriptTests
{
    static readonly FarmScriptParams P = FarmScriptParams.Default;

    static FarmRow Row(FarmRole role, string key, string kind = "farm", float dist = 1f, int seedRank = int.MaxValue, bool useSeeder = false, bool isFarmWait = false, int cx = 0, int cy = 0)
        => new FarmRow
        {
            Role = role,
            Kind = kind,
            Key = key,
            ExKey = key,
            Dist = dist,
            SeedRank = seedRank,
            UseSeeder = useSeeder,
            IsFarmWait = isFarmWait,
            ChestX = cx,
            ChestY = cy,
        };

    static FarmRow Cont(string key) => new FarmRow { Kind = "continue", Key = key, ExKey = key };

    static FarmScriptFacts Facts(float now = 0f, string mode = "", string stepKey = "farm:1")
        => new FarmScriptFacts
        {
            Now = now,
            Mode = mode,
            StepKey = stepKey,
            Hp = 100,
            MaxHp = 100,
            Hunger = 80,
            HasHoe = true,
            HasCan = true,
        };

    static string PickKey(List<FarmRow> rows, FarmPick p)
        => p.Index >= 0 && p.Index < rows.Count ? rows[p.Index].Key : p.Kind.ToString();

    public static void Run()
    {
        FS1_AutoPriorityAndNeedTool();
        FS2_SeedSelect();
        FS2b_SeedNeed();
        FS3_HoeAndGroundFix();
        FS4_EndRuleAndTransient();
        FS5_StallInterruptAndFarmWait();
        FS6_WiringAndContracts();
        FS7_DestApproachAndStage2Contracts();
        FS8_WaterModeAutoFillAndTransientBlocker();
    }

    // FS1: mode == "" full priority chain (pairwise & full drain), bare watering, auto fill without dry crops, PlantOut.
    static void FS1_AutoPriorityAndNeedTool()
    {
        Program.Check(
            FarmStepRules.It.Owns(GoalKind.Farm)
            && !FarmStepRules.It.Owns(GoalKind.Craft)
            && !FarmStepRules.It.Owns(GoalKind.Gather)
            && StepAreaWiringTests.AreaNames().Count == 6
            && StepAreaWiringTests.AreaNames()[3] == "farm"
            && StepAreaWiringTests.AreaNames()[4] == "maintenance"
            && StepAreaWiringTests.OwnerOf(GoalKind.Farm) == "farm"
            && StepAreaWiringTests.OwnerOf(GoalKind.Maintenance) == "maintenance",
            "FS1: FarmStepRules owns GoalKind.Farm and 'farm' is the 4th area ('maintenance' the 5th) of _stepAreas");

        var chain = new List<(string key, FarmRow row)>
        {
            ("root_auto", Row(FarmRole.RootAuto, "root_auto")),
            ("harvest", Row(FarmRole.Harvest, "harvest")),
            ("plant", Row(FarmRole.Plant, "plant", seedRank: 0)),
            ("seed_fetch", Row(FarmRole.SeedFetch, "seed_fetch", seedRank: 0)),
            ("plant_out", Row(FarmRole.PlantOutWalk, "plant_out", kind: "dig")),
            ("water", Row(FarmRole.Water, "water")),
            ("fill", Row(FarmRole.Fill, "fill")),
            ("fill_walk", Row(FarmRole.FillWalk, "fill_walk", kind: "dig")),
            ("hoe", Row(FarmRole.Hoe, "hoe")),
            ("room_out", Row(FarmRole.PlanRoomOutWalk, "room_out", kind: "dig")),
            ("ground_fix", Row(FarmRole.GroundFix, "ground_fix", kind: "groundfix")),
            ("ground_take", Row(FarmRole.GroundFixTake, "ground_take", kind: "take")),
            ("ground_out", Row(FarmRole.GroundOutWalk, "ground_out", kind: "dig")),
            ("zone_only", Row(FarmRole.ZoneOnlyWalk, "zone_only", kind: "dig")),
            ("base_home", Row(FarmRole.BaseHomeWalk, "base_home", kind: "dig")),
            ("wild_seed", Row(FarmRole.WildSeed, "wild_seed", kind: "break")),
            ("field_walk", Row(FarmRole.FieldWalk, "field_walk", kind: "dig")),
            ("unchecked_walk", Row(FarmRole.UncheckedPlotWalk, "unchecked_walk", kind: "dig")),
        };

        FarmScriptFacts AutoAllFacts()
        {
            var f = Facts(now: 10f, mode: "");
            f.HasHoe = true;
            f.HasCan = false;
            f.CanWantsWater = true;
            f.CanWater = 0;
            f.DryCount = 1;
            f.WaterTileCount = 1;
            f.WaterKnownCount = 1;
            f.PlanActive = false;
            f.Want = 3;
            f.SeedsAvail = false;
            return f;
        }

        // Full drain from reversed list order must produce exact priority order.
        var reversed = new List<FarmRow>();
        for (int i = chain.Count - 1; i >= 0; i--) reversed.Add(chain[i].row);
        var drained = new List<string>();
        while (reversed.Count > 0)
        {
            var st = new FarmScriptState(1);
            var p = st.Decide(reversed, AutoAllFacts(), P);
            Program.Check(p.Kind == FarmPickKind.Action && p.Index >= 0, "FS1 drain: expected Action pick at step " + drained.Count);
            drained.Add(reversed[p.Index].Key);
            reversed.RemoveAt(p.Index);
        }
        var expected = new List<string>();
        for (int i = 0; i < chain.Count; i++) expected.Add(chain[i].key);
        Program.Check(string.Join(",", drained) == string.Join(",", expected),
            "FS1: mode==\"\" full priority drain order mismatch: got [" + string.Join(",", drained) + "]");

        // Pairwise check for every adjacent pair (higher vs lower placed in reversed order).
        bool allPairsOk = true;
        string pairErr = "";
        for (int i = 0; i < chain.Count - 1; i++)
        {
            var pairRows = new List<FarmRow> { chain[i + 1].row, chain[i].row };
            var p = new FarmScriptState(1).Decide(pairRows, AutoAllFacts(), P);
            if (p.Kind != FarmPickKind.Action || pairRows[p.Index].Key != chain[i].key)
            {
                allPairsOk = false;
                pairErr = $"{chain[i].key} vs {chain[i + 1].key} -> got {PickKey(pairRows, p)}";
                break;
            }
        }
        Program.Check(allPairsOk, "FS1: every adjacent priority pair strictly prefers higher priority" + (pairErr != "" ? " (" + pairErr + ")" : ""));

        // Bare plots watering: DryCount == 0, WaterBareCount > 0 still picks Water before Hoe.
        {
            var f = Facts(now: 1f, mode: "");
            f.DryCount = 0;
            f.WaterBareCount = 2;
            var rows = new List<FarmRow> { Row(FarmRole.Hoe, "hoe:1"), Row(FarmRole.Water, "water:bare") };
            var p = new FarmScriptState(1).Decide(rows, f, P);
            Program.Check(p.Kind == FarmPickKind.Action && PickKey(rows, p) == "water:bare",
                "FS1: Water picks bare plots even when DryCount == 0: " + PickKey(rows, p));
        }

        // Auto fill without dry crops: partially-filled can + visible water or remembered water.
        {
            var fVis = Facts(now: 1f, mode: "");
            fVis.DryCount = 0;
            fVis.WaterBareCount = 0;
            fVis.CanWantsWater = true;
            fVis.CanWater = 10;
            fVis.WaterTileCount = 1;
            var rows = new List<FarmRow> { Row(FarmRole.Hoe, "hoe:1"), Row(FarmRole.FillWalk, "fill:walk", "dig"), Row(FarmRole.Fill, "fill:vis") };
            var pVis = new FarmScriptState(1).Decide(rows, fVis, P);
            Program.Check(pVis.Kind == FarmPickKind.Action && PickKey(rows, pVis) == "fill:vis",
                "FS1: mode==\"\" auto fill with partially full can & visible water picks Fill: " + PickKey(rows, pVis));

            var fKnown = Facts(now: 1f, mode: "");
            fKnown.DryCount = 0;
            fKnown.WaterBareCount = 0;
            fKnown.CanWantsWater = true;
            fKnown.CanWater = 10;
            fKnown.WaterTileCount = 0;
            fKnown.WaterKnownCount = 2;
            var rowsKnown = new List<FarmRow> { Row(FarmRole.Hoe, "hoe:1"), Row(FarmRole.FillWalk, "fill:walk", "dig") };
            var pKnown = new FarmScriptState(1).Decide(rowsKnown, fKnown, P);
            Program.Check(pKnown.Kind == FarmPickKind.Action && PickKey(rowsKnown, pKnown) == "fill:walk",
                "FS1: mode==\"\" auto fill with partially full can & remembered water picks FillWalk: " + PickKey(rowsKnown, pKnown));

            var fFull = Facts(now: 1f, mode: "");
            fFull.CanWantsWater = false;
            fFull.CanWater = 20;
            fFull.WaterTileCount = 1;
            var pFull = new FarmScriptState(1).Decide(rows, fFull, P);
            Program.Check(pFull.Kind == FarmPickKind.Action && PickKey(rows, pFull) == "hoe:1",
                "FS1: full can skips Fill/FillWalk and moves to Hoe: " + PickKey(rows, pFull));
        }

        // PlantOutWalk blocked/excluded falls through immediately to Water.
        {
            var st = new FarmScriptState(1);
            st.Leave("plant_out:1", 30f, "no way", 10f);
            var f = Facts(now: 11f, mode: "");
            f.DryCount = 1;
            var rows = new List<FarmRow> { Row(FarmRole.PlantOutWalk, "plant_out:1", "dig"), Row(FarmRole.Water, "water:1") };
            var p = st.Decide(rows, f, P);
            Program.Check(p.Kind == FarmPickKind.Action && PickKey(rows, p) == "water:1",
                "FS1: excluded PlantOutWalk falls through to Water in same build: " + PickKey(rows, p));
        }
    }

    // FS2: FarmSeedSelect.Pick raw inputs — K2 plan existence gate, bag-total chest gate, tie-breaks, plan order fallback, zero non-plan leak, bag > chest.
    static void FS2_SeedSelect()
    {
        var elig = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            { "HeartBerrySeed", 4 },
            { "GlowTulipSeed", 3 },
            { "BombPepperSeed", 5 },
        };

        // 1. K2: farmPlanExists && !planActive must NOT open non-plan chests or pick non-plan bag seeds.
        {
            var bag = new List<FarmBagSeed> { new FarmBagSeed("BombPepperSeed", 0, 10) };
            var chests = new List<FarmChestSeed> { new FarmChestSeed("HeartBerrySeed", 20, 1, 1) };
            var c1 = FarmSeedSelect.Pick("", farmPlanExists: true, planActive: false, null, bag, 10, chests, OwnTiles(elig));
            var c2 = FarmSeedSelect.Pick("", farmPlanExists: true, planActive: false, null, new List<FarmBagSeed>(), 0, chests, OwnTiles(elig));
            Program.Check(!c1.Found && !c2.Found,
                "FS2: farmPlanExists && !planActive blocks both non-plan bag and non-plan chest selection");
        }

        // 2. K2: !farmPlanExists && totalConfirmedBagSeeds > 0 blocks non-plan chest even if bag seeds have 0 eligible tiles.
        {
            var bag = new List<FarmBagSeed> { new FarmBagSeed("MoldSeed", 0, 5) };
            var chests = new List<FarmChestSeed> { new FarmChestSeed("HeartBerrySeed", 12, 2, 3) };
            var eligOnlyHeart = new Dictionary<string, int>(StringComparer.Ordinal) { { "HeartBerrySeed", 4 }, { "MoldSeed", 0 } };
            var cBlocked = FarmSeedSelect.Pick("", farmPlanExists: false, planActive: false, null, bag, 5, chests, OwnTiles(eligOnlyHeart));
            var cBlockedByTotal = FarmSeedSelect.Pick("", farmPlanExists: false, planActive: false, null, new List<FarmBagSeed>(), 3, chests, OwnTiles(eligOnlyHeart));
            Program.Check(!cBlocked.Found && !cBlockedByTotal.Found,
                "FS2: !farmPlanExists && totalConfirmedBagSeeds > 0 blocks non-plan chest fetch");
        }

        // 3. K2: !farmPlanExists && totalConfirmedBagSeeds == 0 opens non-plan chest with count desc -> cx asc -> cy asc.
        {
            var chests = new List<FarmChestSeed>
            {
                new FarmChestSeed("GlowTulipSeed", 8, 5, 1),
                new FarmChestSeed("HeartBerrySeed", 8, 2, 9),
                new FarmChestSeed("BombPepperSeed", 8, 2, 4),
                new FarmChestSeed("HeartBerrySeed", 3, 0, 0),
            };
            var c = FarmSeedSelect.Pick("", farmPlanExists: false, planActive: false, null, new List<FarmBagSeed>(), 0, chests, OwnTiles(elig));
            Program.Check(c.Found && c.Source == FarmSeedSource.Chest && c.Seed == "BombPepperSeed" && c.ChestX == 2 && c.ChestY == 4,
                $"FS2: non-plan chest tie-break picks count desc then (cx,cy) asc: got {c.Seed}@({c.ChestX},{c.ChestY})");

            // Higher count beats smaller coordinates.
            chests.Add(new FarmChestSeed("GlowTulipSeed", 15, 9, 9));
            var cHigh = FarmSeedSelect.Pick("", farmPlanExists: false, planActive: false, null, new List<FarmBagSeed>(), 0, chests, OwnTiles(elig));
            Program.Check(cHigh.Found && cHigh.Source == FarmSeedSource.Chest && cHigh.Seed == "GlowTulipSeed" && cHigh.ChestX == 9 && cHigh.ChestY == 9,
                $"FS2: non-plan chest higher count wins: got {cHigh.Seed}@({cHigh.ChestX},{cHigh.ChestY})");
        }

        // 4. Non-plan bag tie-break: count desc -> earliest main slot index asc.
        {
            var bag = new List<FarmBagSeed>
            {
                new FarmBagSeed("GlowTulipSeed", slot: 6, count: 5),
                new FarmBagSeed("BombPepperSeed", slot: 2, count: 5),
                new FarmBagSeed("HeartBerrySeed", slot: 0, count: 4),
            };
            var c = FarmSeedSelect.Pick("", farmPlanExists: false, planActive: false, null, bag, 14, null, OwnTiles(elig));
            Program.Check(c.Found && c.Source == FarmSeedSource.Bag && c.Seed == "BombPepperSeed" && c.Slot == 2,
                $"FS2: non-plan bag tie picks earliest main slot: got {c.Seed} slot={c.Slot}");
        }

        // 5. Plan active: planOrder[0] eligible == 0 falls through to planOrder[1]; zero non-plan leakage; bag > chest.
        {
            var planOrder = new List<string> { "HeartBerrySeed", "GlowTulipSeed" };
            var eligZeroFirst = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                { "HeartBerrySeed", 0 },
                { "GlowTulipSeed", 2 },
                { "BombPepperSeed", 10 },
            };
            var bag = new List<FarmBagSeed>
            {
                new FarmBagSeed("BombPepperSeed", 0, 50),
                new FarmBagSeed("HeartBerrySeed", 1, 20),
            };
            var chests = new List<FarmChestSeed>
            {
                new FarmChestSeed("BombPepperSeed", 99, 0, 0),
                new FarmChestSeed("GlowTulipSeed", 4, 3, 2),
            };
            var c = FarmSeedSelect.Pick("", farmPlanExists: true, planActive: true, planOrder, bag, 70, chests, OwnTiles(eligZeroFirst));
            Program.Check(c.Found && c.Source == FarmSeedSource.Chest && c.Seed == "GlowTulipSeed" && c.ChestX == 3 && c.ChestY == 2,
                $"FS2: planOrder[0] with 0 eligible moves to planOrder[1] without leaking BombPepperSeed: got {c.Source}:{c.Seed}");

            // When planOrder[1] is in bag and planOrder[0] is only in chest (both eligible), bag still beats chest.
            var bagSecond = new List<FarmBagSeed>
            {
                new FarmBagSeed("BombPepperSeed", 0, 50),
                new FarmBagSeed("GlowTulipSeed", 3, 2),
            };
            var chestFirst = new List<FarmChestSeed> { new FarmChestSeed("HeartBerrySeed", 30, 1, 1) };
            var cBagOverChest = FarmSeedSelect.Pick("", farmPlanExists: true, planActive: true, planOrder, bagSecond, 52, chestFirst, OwnTiles(elig));
            Program.Check(cBagOverChest.Found && cBagOverChest.Source == FarmSeedSource.Bag && cBagOverChest.Seed == "GlowTulipSeed",
                $"FS2: bag beats chest even when chest holds earlier planOrder seed: got {cBagOverChest.Source}:{cBagOverChest.Seed}");

            // Non-plan only present -> Found == false (zero leak).
            var bagNonPlanOnly = new List<FarmBagSeed> { new FarmBagSeed("BombPepperSeed", 0, 10) };
            var chestNonPlanOnly = new List<FarmChestSeed> { new FarmChestSeed("BombPepperSeed", 10, 1, 1) };
            var cNoLeak = FarmSeedSelect.Pick("", farmPlanExists: true, planActive: true, planOrder, bagNonPlanOnly, 10, chestNonPlanOnly, OwnTiles(elig));
            Program.Check(!cNoLeak.Found, "FS2: plan active leaks zero non-plan seeds from bag or chest");
        }

        // 6. Explicit goalItem selects only goalItem, allowing chest fetch when bag has 0.
        {
            var bagOther = new List<FarmBagSeed> { new FarmBagSeed("BombPepperSeed", 0, 20) };
            var chestTarget = new List<FarmChestSeed> { new FarmChestSeed("HeartBerrySeed", 6, 4, 5) };
            var cGoal = FarmSeedSelect.Pick("HeartBerrySeed", farmPlanExists: false, planActive: false, null, bagOther, 20, chestTarget, OwnTiles(elig));
            Program.Check(cGoal.Found && cGoal.Source == FarmSeedSource.Chest && cGoal.Seed == "HeartBerrySeed" && cGoal.ChestX == 4 && cGoal.ChestY == 5,
                $"FS2: explicit goalItem allows chest fetch even when other seeds are in bag: got {cGoal.Source}:{cGoal.Seed}");
        }
    }

    static FarmSeedDemand OwnTiles(Dictionary<string, int> eligible)
    {
        var d = new FarmSeedDemand(); int row = 0;
        foreach (var kv in eligible) { for (int i = 0; i < kv.Value; i++) d.AddTile(kv.Key, i, row); row++; }
        return d;
    }

    // FS2b: a chest fetch takes only the seeds my bag is short of for the tiles to plant.
    static void FS2b_SeedNeed()
    {
        FarmSeedDemand Demand(params (string seed, int from, int n)[] rows)
        {
            var d = new FarmSeedDemand();
            foreach (var r in rows) for (int i = 0; i < r.n; i++) d.AddTile(r.seed, r.from + i, 0);
            return d;
        }
        int Need(string goal, string[] plan, FarmSeedDemand d, FarmBagSeed[] bag, string seed)
        {
            int total = 0; foreach (var b in bag) total += b.Count;
            var chest = new[] { new FarmChestSeed("HeartBerrySeed", 247, 9, -2), new FarmChestSeed("GrubKapokSeed", 81, 9, -2) };
            foreach (var c in FarmSeedSelect.Rank(goal, plan != null, plan != null, plan, bag, total, chest, d))
                if (c.Source == FarmSeedSource.Chest && c.Seed == seed) return c.Need;
            return 0;
        }
        var both = new[] { "HeartBerrySeed", "GrubKapokSeed" };
        FarmBagSeed[] Bag(int heart, int grub) => new[] { new FarmBagSeed("HeartBerrySeed", 0, heart), new FarmBagSeed("GrubKapokSeed", 1, grub) };

        // 10 tiles: 0 in the bag takes 10, 4 takes 6, 10 or more takes none.
        int n0 = Need("", both, Demand(("HeartBerrySeed", 0, 10)), Bag(0, 0), "HeartBerrySeed");
        int n4 = Need("", both, Demand(("HeartBerrySeed", 0, 10)), Bag(4, 0), "HeartBerrySeed");
        int n10 = Need("", both, Demand(("HeartBerrySeed", 0, 10)), Bag(10, 0), "HeartBerrySeed");
        int nVar = Need("", both, Demand(("HeartBerrySeed", 0, 10)), new[] { new FarmBagSeed("HeartBerrySeed#v2", 0, 7) }, "HeartBerrySeed");
        Program.Check(n0 == 10 && n4 == 6 && n10 == 0 && nVar == 3, $"FS2b: takes only what is short ({n0}/{n4}/{n10}, variation {nVar})");

        // Each seed's own tiles are counted apart; tiles either seed can take are counted once.
        int own = Need("", both, Demand(("HeartBerrySeed", 0, 10), ("GrubKapokSeed", 10, 5)), Bag(40, 2), "GrubKapokSeed");
        int shared = Need("", both, Demand(("HeartBerrySeed", 0, 10), ("GrubKapokSeed", 0, 10)), Bag(10, 0), "GrubKapokSeed");
        int kept = Need("", both, Demand(("HeartBerrySeed", 0, 10), ("GrubKapokSeed", 5, 10)), Bag(5, 10), "HeartBerrySeed");
        Program.Check(own == 3 && shared == 0 && kept == 0, $"FS2b: own tiles {own}, shared tiles once {shared}, a seed kept for the tiles only it can take {kept}");

        // Tiles still to till are taken along; a count limits the take; another item in the bag does not cover the goal's item.
        var till = Demand(("HeartBerrySeed", 0, 1)); till.Till["HeartBerrySeed"] = 27;
        int ahead = Need("", both, till, Bag(0, 0), "HeartBerrySeed"), aheadBag = Need("", both, till, Bag(28, 0), "HeartBerrySeed");
        var limited = Demand(("HeartBerrySeed", 0, 10)); limited.Limit = 5;
        int lim = Need("", both, limited, Bag(2, 0), "HeartBerrySeed");
        int goal = Need("HeartBerrySeed", null, Demand(("HeartBerrySeed", 0, 6), ("GrubKapokSeed", 0, 6)), Bag(0, 30), "HeartBerrySeed");
        Program.Check(ahead == 28 && aheadBag == 0 && lim == 3 && goal == 6, $"FS2b: to till {ahead}/{aheadBag}, count {lim}, goal item {goal}");

        // Only tiles to till: taken before the first is tilled. Shared ones: 10 seeds of two crops cover 1 empty tile and 9 to till.
        var tillOnly = new FarmSeedDemand(); tillOnly.Till["GrubKapokSeed"] = 4;
        int only = Need("", both, tillOnly, Bag(3, 1), "GrubKapokSeed");
        var mix = Demand(("HeartBerrySeed", 0, 1), ("GrubKapokSeed", 0, 1));
        mix.Till["HeartBerrySeed"] = 5; mix.Till["GrubKapokSeed"] = 4; mix.TillShared.UnionWith(both); mix.TillSharedTiles = 9;
        int mixH = Need("", both, mix, Bag(6, 4), "HeartBerrySeed"), mixG = Need("", both, mix, Bag(6, 4), "GrubKapokSeed"), mixShort = Need("", both, mix, Bag(6, 2), "GrubKapokSeed");
        Program.Check(only == 3 && mixH == 0 && mixG == 0 && mixShort == 2, $"FS2b: only to till {only}, shared to till covered {mixH}/{mixG}, short of two {mixShort}");

        // The live loop of 1229-S3 (mode=plant beside the chest): each take is followed by a new count, and it ends at the tiles to plant.
        int heart = 5, takes = 0;
        while (takes < 40)
        {
            int k = Need("", both, Demand(("HeartBerrySeed", 0, 15)), Bag(heart, 0), "HeartBerrySeed");
            if (k == 0) break;
            heart += k; takes++;
        }
        Program.Check(takes == 1 && heart == 15, $"FS2b: repeated mode=plant decisions take {takes} time(s), bag {heart} for 15 tiles");

        // The plan's tiles to till by seed: the patch's own seed, and with no patches the crops' shorts in the plan's order.
        var fp = new BasePlanFarm { Total = 5, Unix = 10 };
        fp.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 3 });
        fp.Crops.Add(new BasePlanCrop { Seed = "GrubKapokSeed", Tiles = 2 });
        FarmPlanView View(bool patches)
        {
            var vi = new FarmPlanViewInput { Farm = fp };
            vi.Seeds["HeartBerrySeed"] = 90; vi.Seeds["GrubKapokSeed"] = 90;
            for (int x = 0; x < 5; x++)
                vi.Tiles.Add(new FarmPlanTile { X = x, Y = 0, Seed = !patches ? "" : x < 3 ? "HeartBerrySeed" : "GrubKapokSeed", InView = true, Room = true });
            return FarmPlanView.Make(vi);
        }
        var nw = new FarmPlanViewInput { Farm = fp };
        nw.Seeds["HeartBerrySeed"] = 9; nw.NoWalk.Add((0, 0));
        for (int x = 0; x < 2; x++) nw.Tiles.Add(new FarmPlanTile { X = x, Y = 0, Seed = "HeartBerrySeed", Tilled = true, Mine = true, Seen = true });
        Program.Check(FarmPlanView.Make(nw).EmptyOutForSeed("HeartBerrySeed").Count == 1, "FS2b: a tile the walk to failed is not a tile to take a seed for");
        foreach (bool patches in new[] { true, false })
        {
            var v = View(patches);
            v.TillFor.TryGetValue("HeartBerrySeed", out int th); v.TillFor.TryGetValue("GrubKapokSeed", out int tg);
            Program.Check(v.TillShared.Count == (patches ? 0 : 2) && v.TillForSeed("HeartBerrySeed", (x, y) => x < 2) == 2 && v.TillForSeed("HeartBerrySeed", (x, y) => x > 90) == 0,
                $"FS2b: tiles to till inside a named area (patches={patches})");
            Program.Check(v.Want == 5 && th == 3 && tg == 2, $"FS2b: tiles to till by seed (patches={patches}) want {v.Want} = {th}+{tg}");
        }

        // Shared tiles are counted once: any plan seed in the bag covers one, also a seed the plan counts as all tilled.
        FarmSeedDemand SharedOf(FarmPlanView v, Func<int, int, bool> area)
        {
            var d = new FarmSeedDemand { TillSharedTiles = v.TillSharedTiles(area) };
            d.TillShared.UnionWith(v.TillShared);
            foreach (var s in both) d.Till[s] = v.TillForSeed(s, area);
            return d;
        }
        var two = SharedOf(View(false), (x, y) => x < 2);
        int areaH = Need("", both, two, Bag(2, 0), "HeartBerrySeed"), areaG = Need("", both, two, Bag(2, 0), "GrubKapokSeed"), areaNone = Need("", both, two, Bag(0, 0), "HeartBerrySeed");
        Program.Check(areaH == 0 && areaG == 0 && areaNone == 2, $"FS2b: two shared tiles named, two seeds in the bag {areaH}/{areaG}, none in the bag {areaNone}");
        // 3 of the 5 tiles tilled and planted (counted as HeartBerry's, in the plan's order): 1 + 1 seeds cover the 2 left, and the mix is kept when short.
        var sown = new FarmPlanViewInput { Farm = fp };
        sown.Seeds["HeartBerrySeed"] = 90; sown.Seeds["GrubKapokSeed"] = 90;
        for (int x = 0; x < 5; x++) sown.Tiles.Add(new FarmPlanTile { X = x, Y = 0, Seed = "", InView = true, Room = x >= 3, Tilled = x < 3, Crop = x < 3, Mine = true });
        var rest = SharedOf(FarmPlanView.Make(sown), (x, y) => true);
        var fresh = SharedOf(View(false), (x, y) => true);
        int restG = Need("", both, rest, Bag(1, 1), "GrubKapokSeed"), restShort = Need("", both, rest, Bag(1, 0), "GrubKapokSeed");
        int freshH = Need("", both, fresh, Bag(0, 0), "HeartBerrySeed"), freshG = Need("", both, fresh, Bag(0, 0), "GrubKapokSeed");
        Program.Check(restG == 0 && restShort == 1 && freshH == 3 && freshG == 2, $"FS2b: shared tiles partly planted {restG}, one short {restShort}, a new field keeps the plan's mix {freshH}+{freshG}");
    }

    // FS3: mode == "hoe" + GroundFix absorption, !HasHoe independence, K5 exclusion fallback, BaseHome Want > 0, harvest FarmWait.
    static void FS3_HoeAndGroundFix()
    {
        // 1. !HasHoe still picks GroundFix, then GroundFixTake, then GroundOutWalk (no tool preparation row).
        {
            var f = Facts(now: 1f, mode: "hoe");
            f.HasHoe = false;
            var rows = new List<FarmRow>
            {
                Row(FarmRole.GroundOutWalk, "ground:out", "dig"),
                Row(FarmRole.GroundFixTake, "ground:take", "take"),
                Row(FarmRole.GroundFix, "ground:fix", "groundfix"),
            };
            var p1 = new FarmScriptState(1).Decide(rows, f, P);
            Program.Check(p1.Kind == FarmPickKind.Action && PickKey(rows, p1) == "ground:fix",
                "FS3: hoe with !HasHoe picks GroundFix: " + PickKey(rows, p1));

            rows.RemoveAt(2);
            var p2 = new FarmScriptState(1).Decide(rows, f, P);
            Program.Check(p2.Kind == FarmPickKind.Action && PickKey(rows, p2) == "ground:take",
                "FS3: hoe with !HasHoe picks GroundFixTake before GroundOutWalk: " + PickKey(rows, p2));

            rows.RemoveAt(1);
            var p3 = new FarmScriptState(1).Decide(rows, f, P);
            Program.Check(p3.Kind == FarmPickKind.Action && PickKey(rows, p3) == "ground:out",
                "FS3: hoe with !HasHoe picks GroundOutWalk: " + PickKey(rows, p3));
        }

        // 2. K5: PlanRoomOutWalk excluded -> same build immediately chooses GroundFix.
        {
            var st = new FarmScriptState(1);
            st.Leave("room:out", 30f, "no route", 10f);
            var f = Facts(now: 12f, mode: "hoe");
            f.HasHoe = false;
            var rows = new List<FarmRow>
            {
                Row(FarmRole.PlanRoomOutWalk, "room:out", "dig"),
                Row(FarmRole.GroundFix, "ground:fix", "groundfix"),
            };
            var p = st.Decide(rows, f, P);
            Program.Check(p.Kind == FarmPickKind.Action && PickKey(rows, p) == "ground:fix",
                "FS3: excluded PlanRoomOutWalk falls through to GroundFix in same build: " + PickKey(rows, p));
        }

        // 3. BaseHomeWalk requires Want > 0; ZoneOnlyWalk requires !PlanActive && Want > 0.
        {
            var rows = new List<FarmRow> { Row(FarmRole.BaseHomeWalk, "base:home", "dig") };
            var fZero = Facts(now: 1f, mode: "hoe");
            fZero.Want = 0;
            fZero.EmptyCode = "0";
            fZero.IsCountless = true;
            fZero.ConfirmedWork = 1;
            var pZero = new FarmScriptState(1).Decide(rows, fZero, P);
            Program.Check(pZero.Kind == FarmPickKind.Complete,
                "FS3: BaseHomeWalk skipped when Want == 0: got " + pZero.Kind);

            var fWant = Facts(now: 1f, mode: "hoe");
            fWant.Want = 2;
            var pWant = new FarmScriptState(1).Decide(rows, fWant, P);
            Program.Check(pWant.Kind == FarmPickKind.Action && PickKey(rows, pWant) == "base:home",
                "FS3: BaseHomeWalk picked when Want > 0: " + PickKey(rows, pWant));

            var zoneRows = new List<FarmRow> { Row(FarmRole.ZoneOnlyWalk, "zone:walk", "dig"), Row(FarmRole.BaseHomeWalk, "base:home", "dig") };
            var fPlan = Facts(now: 1f, mode: "hoe");
            fPlan.PlanActive = true;
            fPlan.Want = 2;
            var pPlan = new FarmScriptState(1).Decide(zoneRows, fPlan, P);
            Program.Check(pPlan.Kind == FarmPickKind.Action && PickKey(zoneRows, pPlan) == "base:home",
                "FS3: ZoneOnlyWalk skipped when PlanActive == true: " + PickKey(zoneRows, pPlan));

            var fNoPlan = Facts(now: 1f, mode: "hoe");
            fNoPlan.PlanActive = false;
            fNoPlan.Want = 2;
            var pNoPlan = new FarmScriptState(1).Decide(zoneRows, fNoPlan, P);
            Program.Check(pNoPlan.Kind == FarmPickKind.Action && PickKey(zoneRows, pNoPlan) == "zone:walk",
                "FS3: ZoneOnlyWalk picked when !PlanActive && Want > 0: " + PickKey(zoneRows, pNoPlan));
        }

        // 4. mode == "harvest": FarmWait (HarvestWaitSec > 0) precedes UncheckedPlotWalk; Plant prefers UseSeeder on equal SeedRank.
        {
            var hRows = new List<FarmRow>
            {
                Row(FarmRole.UncheckedPlotWalk, "plot:unchecked", "dig"),
                Row(FarmRole.None, "farmwait:1", "farmwait", isFarmWait: true),
            };
            var fWait = Facts(now: 1f, mode: "harvest");
            fWait.HarvestWaitSec = 4;
            var pWait = new FarmScriptState(1).Decide(hRows, fWait, P);
            Program.Check(pWait.Kind == FarmPickKind.Action && PickKey(hRows, pWait) == "farmwait:1",
                "FS3: harvest picks FarmWait before UncheckedPlotWalk when HarvestWaitSec > 0: " + PickKey(hRows, pWait));

            var fNoWait = Facts(now: 1f, mode: "harvest");
            fNoWait.HarvestWaitSec = 0;
            var pNoWait = new FarmScriptState(1).Decide(hRows, fNoWait, P);
            Program.Check(pNoWait.Kind == FarmPickKind.Action && PickKey(hRows, pNoWait) == "plot:unchecked",
                "FS3: harvest skips FarmWait when HarvestWaitSec == 0 and picks UncheckedPlotWalk: " + PickKey(hRows, pNoWait));

            var pRows = new List<FarmRow>
            {
                Row(FarmRole.Plant, "plant:hand", seedRank: 0, useSeeder: false),
                Row(FarmRole.Plant, "plant:seeder", seedRank: 0, useSeeder: true),
            };
            var pPlant = new FarmScriptState(1).Decide(pRows, Facts(now: 1f, mode: "plant"), P);
            Program.Check(pPlant.Kind == FarmPickKind.Action && PickKey(pRows, pPlant) == "plant:seeder",
                "FS3: plant prefers UseSeeder on equal SeedRank: " + PickKey(pRows, pPlant));
        }
    }

    // FS4: K1 end order, NotDone + full overlap, fill count:1 vs countless, ConfirmedWork 0 vs 1, transient StandRetry, StepWhy/RelatedItems/WriteEmptyAct.
    static void FS4_EndRuleAndTransient()
    {
        var emptyRows = new List<FarmRow>();

        // 1. Measured / auto GoalDone -> TriggerCheckDone.
        {
            var fSat = Facts(now: 1f, mode: "water");
            fSat.Count = 3;
            fSat.Remaining = 0;
            fSat.RequestSatisfied = true;
            var pSat = new FarmScriptState(1).Decide(emptyRows, fSat, P);
            Program.Check(pSat.Kind == FarmPickKind.TriggerCheckDone, "FS4: RequestSatisfied -> TriggerCheckDone: " + pSat.Kind);

            var fAutoDone = Facts(now: 1f, mode: "");
            fAutoDone.IsCountless = false;
            fAutoDone.GoalDoneNow = true;
            string wait = "바닥 고르기 남은 11칸을 지금 할 수 없음(가방·기지 상자·동료 모두 삽 없음)";
            fAutoDone.GoalDoneFact = FarmGoalDoneFact.PlanEnded(48, 37, 37, 0, null, null, "", wait);
            var pAuto = new FarmScriptState(1).Decide(emptyRows, fAutoDone, P);
            Program.Check(pAuto.Kind == FarmPickKind.TriggerCheckDone && pAuto.CompletedWhy.Contains(wait),
                "FS4: a missing shovel is reported on normal plan completion: " + pAuto.Kind);
        }

        // 2. K1: NotDone > 0 overlaps with fill/full -> CompleteWithAreaVerdict MUST win over Complete.
        {
            var fOverlap = Facts(now: 1f, mode: "fill");
            fOverlap.IsCountless = true;
            fOverlap.EmptyCode = "full";
            fOverlap.HeldCount = 1;
            fOverlap.NotDoneCount = 1;
            var pOverlap = FarmEndRule.Resolve(fOverlap);
            Program.Check(pOverlap.Kind == FarmPickKind.CompleteWithAreaVerdict && pOverlap.BlockedKind == StepWhy.HeldTiles && !pOverlap.WriteEmptyAct,
                "FS4: NotDone > 0 overrides fill/full -> CompleteWithAreaVerdict: " + pOverlap.Kind + "/" + pOverlap.BlockedKind);

            // GroundCutCount > 0 sets GroundMismatch, WriteEmptyAct == true, and English ObjectID related item.
            var fCut = Facts(now: 1f, mode: "plant");
            fCut.IsCountless = true;
            fCut.EmptyCode = "0";
            fCut.ConfirmedWork = 4;
            fCut.GroundCutCount = 2;
            fCut.NotDoneCount = 2;
            fCut.SelectedPlantSeed = "HeartBerrySeed#v0";
            var pCut = FarmEndRule.Resolve(fCut);
            Program.Check(pCut.Kind == FarmPickKind.CompleteWithAreaVerdict
                && pCut.BlockedKind == StepWhy.GroundMismatch
                && pCut.WriteEmptyAct
                && pCut.RelatedItems != null && pCut.RelatedItems.Count == 1 && pCut.RelatedItems[0] == "HeartBerrySeed",
                "FS4: GroundCut > 0 -> CompleteWithAreaVerdict(GroundMismatch, WriteEmptyAct=true, HeartBerrySeed)");

            // RootLeftCount > 0 without ground cut -> RootCovered, WriteEmptyAct == false.
            var fRoot = Facts(now: 1f, mode: "hoe");
            fRoot.IsCountless = true;
            fRoot.EmptyCode = "0";
            fRoot.RootLeftCount = 1;
            fRoot.NotDoneCount = 1;
            var pRoot = FarmEndRule.Resolve(fRoot);
            Program.Check(pRoot.Kind == FarmPickKind.CompleteWithAreaVerdict
                && pRoot.BlockedKind == StepWhy.RootCovered
                && !pRoot.WriteEmptyAct
                && pRoot.RelatedItems == null,
                "FS4: RootLeft > 0 -> CompleteWithAreaVerdict(RootCovered, WriteEmptyAct=false)");
        }

        {
            var patch = new int2(-4, -6);
            var other = new int2(-3, -6);
            var cuts = new[] { (patch.x, patch.y, "Stone"), (10, 20, "Crystal") };
            FarmPick CountedPlant(int2[] candidates, (int x, int y, string ground)[] mismatches)
            {
                var f = Facts(mode: "plant");
                f.Count = f.Remaining = 1;
                f.SelectedPlantSeed = "HeartBerrySeed";
                f.GroundCutCount = mismatches.Length;
                var input = new AIFarmPlotOrder.EmptyIn
                {
                    Mode = f.Mode, Item = f.SelectedPlantSeed,
                    Eligible = AIFarmPlotOrder.PlantEligibleCount(candidates, mismatches),
                };
                AIFarmPlotOrder.EmptyVerdict(input, out f.EmptyCode, out _);
                return FarmEndRule.Resolve(f);
            }
            var mismatch = CountedPlant(new[] { patch }, cuts);
            var noSeed = CountedPlant(new[] { patch }, Array.Empty<(int, int, string)>());
            var mixed = CountedPlant(new[] { patch, other }, cuts);
            Program.Check(mismatch.Kind == FarmPickKind.Block && mismatch.BlockedKind == StepWhy.GroundMismatch
                && mismatch.WriteEmptyAct && mismatch.EmptyActCode == "0"
                && noSeed.BlockedKind == StepWhy.NoItem && noSeed.EmptyActCode == "tool"
                && mixed.BlockedKind == StepWhy.NoItem && mixed.EmptyActCode == "tool",
                "Counted itemless planting excludes only matching cut coordinates. A usable plot without seed still needs an item");
        }

        // 3. fill count:1 already full -> Block (NEVER false Complete) vs countless fill full -> Complete.
        {
            var fFillCount = Facts(now: 1f, mode: "fill");
            fFillCount.Count = 1;
            fFillCount.Remaining = 1;
            fFillCount.IsCountless = false;
            fFillCount.EmptyCode = "full";
            fFillCount.CanItem = "WaterCan";
            var pFillCount = FarmEndRule.Resolve(fFillCount);
            Program.Check(pFillCount.Kind == FarmPickKind.Block
                && pFillCount.BlockedKind == StepWhy.NothingToDo
                && !pFillCount.WriteEmptyAct
                && pFillCount.RelatedItems != null && pFillCount.RelatedItems.Count == 1 && pFillCount.RelatedItems[0] == "WaterCan",
                "FS4: fill count:1 full -> Block(NothingToDo, WaterCan, WriteEmptyAct=false): " + pFillCount.Kind);

            var fFillCountless = Facts(now: 1f, mode: "fill");
            fFillCountless.Count = 0;
            fFillCountless.IsCountless = true;
            fFillCountless.NotDoneCount = 0;
            fFillCountless.EmptyCode = "full";
            var pFillCountless = FarmEndRule.Resolve(fFillCountless);
            Program.Check(pFillCountless.Kind == FarmPickKind.Complete && pFillCountless.CompletedWhy.Contains("확인한 작업 0칸"),
                "FS4: countless fill full -> Complete with confirmed work count: " + pFillCountless.CompletedWhy);
        }

        // 4. Countless ConfirmedWork 0 vs 1 across "0", "0:late", "0:unknown", plus count > 0 Remaining > 0 -> Block.
        {
            foreach (string code in new[] { "0", "0:late", "0:unknown" })
            {
                var f0 = Facts(now: 1f, mode: "harvest");
                f0.IsCountless = true;
                f0.EmptyCode = code;
                f0.ConfirmedWork = 0;
                var p0 = FarmEndRule.Resolve(f0);
                Program.Check(p0.Kind == FarmPickKind.Block && p0.BlockedKind == StepWhy.NothingToDo && !p0.WriteEmptyAct,
                    $"FS4: countless {code} with ConfirmedWork==0 -> Block(NothingToDo, WriteEmptyAct=false)");

                var f1 = Facts(now: 1f, mode: "harvest");
                f1.IsCountless = true;
                f1.EmptyCode = code;
                f1.ConfirmedWork = 1;
                var p1 = FarmEndRule.Resolve(f1);
                Program.Check(p1.Kind == FarmPickKind.Complete && p1.CompletedWhy.Contains("확인한 작업 1칸"),
                    $"FS4: countless {code} with ConfirmedWork==1 -> Complete with confirmed count");
            }

            // EmptyWhy that already contains the confirmed count must NOT duplicate it.
            {
                var fDup = Facts(now: 1f, mode: "harvest");
                fDup.IsCountless = true;
                fDup.EmptyCode = "0";
                fDup.ConfirmedWork = 1;
                fDup.EmptyWhy = "거두기 · 범위 정하지 않음: 범위 안 다 자란 칸 0. 정한 칸 수 없음(확인한 작업 1칸).";
                var pDup = FarmEndRule.Resolve(fDup);
                int firstIdx = pDup.CompletedWhy.IndexOf("확인한 작업", StringComparison.Ordinal);
                int secondIdx = firstIdx >= 0 ? pDup.CompletedWhy.IndexOf("확인한 작업", firstIdx + 1, StringComparison.Ordinal) : -1;
                Program.Check(pDup.Kind == FarmPickKind.Complete && firstIdx >= 0 && secondIdx < 0,
                    "FS4: confirmed work count appears exactly once in CompletedWhy: " + pDup.CompletedWhy);
            }

            // Pouch-only full water can (0 working main-slot cans) -> CanNone=true, CanFull=false -> EmptyVerdict "nocan" -> Block(NoItem), never Complete.
            {
                var emptyIn = new AIFarmPlotOrder.EmptyIn
                {
                    Mode = "fill",
                    Item = "",
                    Eligible = 0,
                    Unseen = 0,
                    CanNone = true,
                    CanFull = false,
                    WaterKnown = true,
                };
                bool asked = AIFarmPlotOrder.EmptyVerdict(emptyIn, out string fillCode, out _);
                var fNoCan = Facts(now: 1f, mode: "fill");
                fNoCan.IsCountless = true;
                fNoCan.HasCan = false;
                fNoCan.EmptyCode = fillCode;
                fNoCan.NeedToolItems.Add("WaterCan");
                var pNoCan = FarmEndRule.Resolve(fNoCan);
                Program.Check(asked && fillCode == "nocan" && pNoCan.Kind == FarmPickKind.Block
                    && pNoCan.BlockedKind == StepWhy.NoItem
                    && pNoCan.RelatedItems != null && pNoCan.RelatedItems.Count == 1 && pNoCan.RelatedItems[0] == "WaterCan",
                    $"FS4: execution-slot no working can -> nocan -> Block(NoItem, WaterCan), never Complete: code={fillCode} kind={pNoCan.Kind}");
            }

            // NoteEnd failure and noGain exclusions.
            {
                var stEnd = new FarmScriptState(1);
                var wildRows = new List<FarmRow> { Row(FarmRole.WildSeed, "break:99", "break") };
                var fWild = Facts(now: 10f, mode: "");
                fWild.SeedsAvail = false;
                var pStart = stEnd.Decide(wildRows, fWild, P);
                stEnd.NoteEnd("break:99", status: 1, reason: "막힘", noGain: false, now: 12f, P: P);
                bool exclOnFail = stEnd.Excluded("break:99", 13f) && !stEnd.Excluded("break:99", 12f + P.FailExcludeSeconds + 1f);

                var stNoGain = new FarmScriptState(1);
                stNoGain.Decide(wildRows, fWild, P);
                stNoGain.NoteEnd("break:99", status: 0, reason: "완료", noGain: true, now: 20f, P: P);
                bool exclOnNoGain = stNoGain.Excluded("break:99", 21f) && stNoGain.Excluded("break:99", 20f + P.StallSeconds - 1f)
                    && !stNoGain.Excluded("break:99", 20f + P.StallSeconds + 1f);
                Program.Check(pStart.Kind == FarmPickKind.Action && exclOnFail && exclOnNoGain,
                    $"FS4: NoteEnd excludes on failure ({exclOnFail}) and on Done+noGain ({exclOnNoGain})");
            }

            var fRem = Facts(now: 1f, mode: "water");
            fRem.Count = 5;
            fRem.Remaining = 2;
            fRem.ConfirmedWork = 3;
            fRem.IsCountless = false;
            fRem.EmptyCode = "0";
            var pRem = FarmEndRule.Resolve(fRem);
            Program.Check(pRem.Kind == FarmPickKind.Block && pRem.BlockedKind == StepWhy.NothingToDo && !pRem.WriteEmptyAct,
                "FS4: count > 0 with Remaining > 0 -> Block even when ConfirmedWork > 0");
        }

        // 5. Transient flags MUST yield StandRetry (including CheckDoneDeferred overriding RequestSatisfied).
        {
            var cases = new (string name, Action<FarmScriptFacts> set)[]
            {
                ("Running", f => f.Running = true),
                ("AnyWalking", f => f.AnyWalking = true),
                ("BudgetExhausted", f => f.BudgetExhausted = true),
                ("CheckDoneDeferred", f => { f.CheckDoneDeferred = true; f.RequestSatisfied = true; }),
                ("MinimalBuild", f => f.MinimalBuild = true),
                ("FilteredAllFarmRows", f => { f.FilteredAllFarmRows = true; f.EmptyCode = "tool"; }),
            };
            foreach (var c in cases)
            {
                var f = Facts(now: 1f, mode: "water");
                f.IsCountless = true;
                f.EmptyCode = "0";
                c.set(f);
                var p = new FarmScriptState(1).Decide(emptyRows, f, P);
                Program.Check(p.Kind == FarmPickKind.StandRetry && p.RetrySeconds > 0f,
                    $"FS4: transient flag {c.name} -> StandRetry: got {p.Kind}");
            }
        }

        // 6. EmptyCode -> StepWhy, MoveBlocked, RelatedItems (ASCII ObjectID only), WriteEmptyAct table verification.
        {
            void CheckCode(string code, string mode, StepWhy expWhy, bool expMove, string expItem, bool expAct, string needTool = "", string item = "", string canItem = "")
            {
                var f = Facts(now: 1f, mode: mode);
                f.IsCountless = true;
                f.EmptyCode = code;
                if (needTool != "") f.NeedToolItems.Add(needTool);
                f.CanItem = canItem;
                f.Item = item;
                var p = FarmEndRule.Resolve(f);
                bool itemOk = expItem == null
                    ? (p.RelatedItems == null || p.RelatedItems.Count == 0)
                    : (p.RelatedItems != null && p.RelatedItems.Count == 1 && p.RelatedItems[0] == expItem);
                Program.Check(p.Kind == FarmPickKind.Block && p.BlockedKind == expWhy && p.MoveBlocked == expMove && itemOk && p.WriteEmptyAct == expAct,
                    $"FS4 table {code}: kind={p.Kind} why={p.BlockedKind} move={p.MoveBlocked} act={p.WriteEmptyAct} item={(p.RelatedItems != null && p.RelatedItems.Count > 0 ? p.RelatedItems[0] : "null")}");
            }

            CheckCode("noplot", "water", StepWhy.WrongWhere, false, null, true);
            CheckCode("away", "water", StepWhy.Stalled, true, null, true);
            CheckCode("noway", "fill", StepWhy.Stalled, true, null, true);
            CheckCode("nocan", "fill", StepWhy.NoItem, false, "WaterCan", true, needTool: "WaterCan");
            CheckCode("nocan", "fill", StepWhy.NoItem, false, null, true);
            CheckCode("tool", "hoe", StepWhy.NoItem, false, "CopperHoe", true, needTool: "CopperHoe");
            CheckCode("tool", "hoe", StepWhy.NoItem, false, "CopperShovel", true, needTool: "CopperShovel");
            CheckCode("tool", "water", StepWhy.NoItem, false, "WaterCan", true, needTool: "WaterCan");
            CheckCode("tool", "plant", StepWhy.NoItem, false, "HeartBerrySeed", true, item: "HeartBerrySeed#v0");
            CheckCode("nowater", "fill", StepWhy.NoSpot, false, "WaterCan", true, canItem: "WaterCan");

            // auto mode: a stall block carrying missing tool facts is classed NoItem with those tools (the facts come from the farm wiring,
            // execution-tests FarmBoundaryTests 'farm auto …'); with none, a stall as before
            var fs = Facts(now: 1f, mode: ""); fs.IsCountless = true; fs.StallWhy = "할 수 있는 밭 일이 없음";
            var ps = FarmEndRule.Resolve(fs);
            fs.NeedToolItems.Add("CopperHoe"); var pt = FarmEndRule.Resolve(fs);
            Program.Check(ps.BlockedKind == StepWhy.Stalled && ps.RelatedItems == null && pt.BlockedKind == StepWhy.NoItem && pt.RelatedItems != null && string.Join(",", pt.RelatedItems) == "CopperHoe",
                $"FS4 auto stall: Stalled without tools ({ps.BlockedKind}), NoItem with the missing tools as related items ({pt.BlockedKind})");

            // Korean text must never leak into RelatedItems.
            var fKo = Facts(now: 1f, mode: "plant");
            fKo.IsCountless = true;
            fKo.EmptyCode = "0";
            fKo.Item = "심장열매 씨앗";
            fKo.SelectedPlantSeed = "잘못된 이름";
            var pKo = FarmEndRule.Resolve(fKo);
            Program.Check(pKo.RelatedItems == null, "FS4: non-ASCII item names are filtered out of RelatedItems");
        }
    }

    // FS5: 60s stall clock, 12 vs 13 StandRetry boundary, RunningWalkingForward/RunningFarmWait exemption, Away() reset, R1/R3/R4 interrupts, farmwait continue guard.
    static void FS5_StallInterruptAndFarmWait()
    {
        var emptyRows = new List<FarmRow>();

        // 1. Exact 12 vs 13 boundary for consecutive StandRetry.
        {
            var st = new FarmScriptState(1);
            bool first12Ok = true;
            for (int n = 1; n <= 12; n++)
            {
                var f = Facts(now: n * 1f, mode: "water");
                f.Running = true;
                var p = st.Decide(emptyRows, f, P);
                if (p.Kind != FarmPickKind.StandRetry || st.ConsecutiveStandRetries != n) { first12Ok = false; break; }
            }
            var f13 = Facts(now: 13f, mode: "water");
            f13.Running = true;
            var p13 = st.Decide(emptyRows, f13, P);
            Program.Check(first12Ok && p13.Kind == FarmPickKind.Block && p13.BlockedKind == StepWhy.Stalled,
                $"FS5: 1..12 StandRetry and 13th Block(Stalled): first12Ok={first12Ok}, 13th={p13.Kind}/{p13.BlockedKind}");
        }

        // 2. Progress token resets retry counter and stall clock.
        {
            var st = new FarmScriptState(1);
            for (int n = 1; n <= 10; n++)
            {
                var f = Facts(now: n * 2f, mode: "water");
                f.Running = true;
                st.Decide(emptyRows, f, P);
            }
            var fProg = Facts(now: 25f, mode: "water");
            fProg.Running = true;
            fProg.BagSeedCount = 1;
            var pProg = st.Decide(emptyRows, fProg, P);
            Program.Check(pProg.Kind == FarmPickKind.StandRetry && st.ConsecutiveStandRetries == 1 && st.NoProgressSince == 25f,
                $"FS5: progress token resets stall clock & retries: retries={st.ConsecutiveStandRetries}, since={st.NoProgressSince}");
        }

        // 3. 60s stall clock triggers Block(Stalled) even with fewer than 12 retries.
        {
            var st = new FarmScriptState(1);
            var f0 = Facts(now: 0f, mode: "water"); f0.AnyWalking = true;
            var f50 = Facts(now: 50f, mode: "water"); f50.AnyWalking = true;
            var f60 = Facts(now: 60f, mode: "water"); f60.AnyWalking = true;
            var p0 = st.Decide(emptyRows, f0, P);
            // Keep within AwaySeconds (15s) steps so Away reset does not fire.
            for (float t = 10f; t <= 50f; t += 10f)
            {
                var ft = Facts(now: t, mode: "water"); ft.AnyWalking = true;
                var pt = st.Decide(emptyRows, ft, P);
                Program.Check(pt.Kind == FarmPickKind.StandRetry, $"FS5: t={t}s < 60s stays StandRetry: got {pt.Kind}");
            }
            var p60 = st.Decide(emptyRows, f60, P);
            Program.Check(p0.Kind == FarmPickKind.StandRetry && p60.Kind == FarmPickKind.Block && p60.BlockedKind == StepWhy.Stalled,
                $"FS5: 60s no-progress triggers Block(Stalled): got {p60.Kind}/{p60.BlockedKind}");
        }

        // 4. RunningWalkingForward and RunningFarmWait are exempt from both 60s clock and 12-retry limit.
        {
            foreach (bool isWait in new[] { false, true })
            {
                var st = new FarmScriptState(1);
                bool allExempt = true;
                for (int n = 0; n < 20; n++)
                {
                    var f = Facts(now: n * 5f, mode: "harvest");
                    f.Running = true;
                    f.RunningWalkingForward = !isWait;
                    f.RunningFarmWait = isWait;
                    var p = st.Decide(emptyRows, f, P);
                    if (p.Kind != FarmPickKind.StandRetry || st.ConsecutiveStandRetries != 0) { allExempt = false; break; }
                }
                Program.Check(allExempt, $"FS5: {(isWait ? "RunningFarmWait" : "RunningWalkingForward")} exempt from 60s and 12-retry limits");
            }
        }

        // 5. Away() resets retry count and no-progress clock (both direct and via StepScriptState base).
        {
            var st = new FarmScriptState(1);
            for (int n = 1; n <= 11; n++)
            {
                var f = Facts(now: n * 5f, mode: "water");
                f.Running = true;
                st.Decide(emptyRows, f, P);
            }
            st.Away();
            var fAfter = Facts(now: 62f, mode: "water");
            fAfter.Running = true;
            var pAfter = st.Decide(emptyRows, fAfter, P);
            Program.Check(pAfter.Kind == FarmPickKind.StandRetry && st.ConsecutiveStandRetries == 1,
                $"FS5: direct Away() resets stall clock and retries: kind={pAfter.Kind} retries={st.ConsecutiveStandRetries}");

            // Polymorphic ((StepScriptState)st).Away() also resets clocks on next Decide.
            for (int n = 2; n <= 11; n++)
            {
                var f = Facts(now: 62f + n * 4f, mode: "water");
                f.Running = true;
                st.Decide(emptyRows, f, P);
            }
            ((StepScriptState)st).Away();
            var fBase = Facts(now: 112f, mode: "water");
            fBase.Running = true;
            var pBase = st.Decide(emptyRows, fBase, P);
            Program.Check(pBase.Kind == FarmPickKind.StandRetry && st.ConsecutiveStandRetries == 1,
                $"FS5: base StepScriptState.Away() resets stall clock and retries: kind={pBase.Kind} retries={st.ConsecutiveStandRetries}");
        }

        // 6. R1, R3, R4 interrupts take strict precedence over farm rows.
        {
            // R1: low HP + enemy near -> retreat beats Harvest.
            var r1Rows = new List<FarmRow>
            {
                Row(FarmRole.Harvest, "harvest:1"),
                new FarmRow { Kind = "retreat", Key = "retreat:1", ExKey = "retreat:1" },
            };
            var f1 = Facts(now: 10f, mode: "");
            f1.Hp = 30; f1.MaxHp = 100; f1.EnemyDist = 5f;
            var p1 = new FarmScriptState(1).Decide(r1Rows, f1, P);
            Program.Check(p1.Kind == FarmPickKind.Action && PickKey(r1Rows, p1) == "retreat:1" && p1.Rule.StartsWith("R1", StringComparison.Ordinal),
                "FS5: R1 danger retreat overrides farm Harvest: " + p1.Rule + "/" + PickKey(r1Rows, p1));

            // R3: heal food fits lost HP with no enemy near -> eat beats Harvest.
            var r3Rows = new List<FarmRow>
            {
                Row(FarmRole.Harvest, "harvest:1"),
                new FarmRow { Kind = "eat", Key = "eat:berry", ExKey = "eat:berry", Heal = true, HealHp = 20, HungerAdd = 10 },
            };
            var f3 = Facts(now: 20f, mode: "");
            f3.Hp = 75; f3.MaxHp = 100; f3.EnemyDist = -1f;
            var p3 = new FarmScriptState(1).Decide(r3Rows, f3, P);
            Program.Check(p3.Kind == FarmPickKind.Action && PickKey(r3Rows, p3) == "eat:berry" && p3.Rule.StartsWith("R3", StringComparison.Ordinal),
                "FS5: R3 heal eat overrides farm Harvest: " + p3.Rule + "/" + PickKey(r3Rows, p3));

            // R4: hungry -> eat beats Harvest.
            var r4Rows = new List<FarmRow>
            {
                Row(FarmRole.Harvest, "harvest:1"),
                new FarmRow { Kind = "eat", Key = "eat:mushroom", ExKey = "eat:mushroom", HungerAdd = 12, EffectSeconds = 0 },
            };
            var f4 = Facts(now: 30f, mode: "");
            f4.Hp = 100; f4.MaxHp = 100; f4.Hunger = 20; f4.EnemyDist = -1f;
            var p4 = new FarmScriptState(1).Decide(r4Rows, f4, P);
            Program.Check(p4.Kind == FarmPickKind.Action && PickKey(r4Rows, p4) == "eat:mushroom" && p4.Rule.StartsWith("R4", StringComparison.Ordinal),
                "FS5: R4 hunger eat overrides farm Harvest: " + p4.Rule + "/" + PickKey(r4Rows, p4));
        }

        // 7. farmwait end-frame continue coexistence guard: switches immediately when Harvest appears, holds continue when not.
        {
            var st = new FarmScriptState(1);
            var fStart = Facts(now: 10f, mode: "harvest");
            fStart.HarvestWaitSec = 3;
            var startRows = new List<FarmRow> { Row(FarmRole.None, "farmwait:1", "farmwait", isFarmWait: true) };
            var pStart = st.Decide(startRows, fStart, P);
            Program.Check(pStart.Kind == FarmPickKind.Action && PickKey(startRows, pStart) == "farmwait:1",
                "FS5: farmwait started: " + PickKey(startRows, pStart));

            // Still waiting, no ripe crop -> holds continue.
            var fStill = Facts(now: 11f, mode: "harvest");
            fStill.RunningKey = "farmwait:1";
            fStill.RunningFarmWait = true;
            fStill.HarvestWaitSec = 2;
            var stillRows = new List<FarmRow>
            {
                Cont("farmwait:1"),
                Row(FarmRole.None, "farmwait:1", "farmwait", isFarmWait: true),
            };
            var pStill = st.Decide(stillRows, fStill, P);
            Program.Check(pStill.Kind == FarmPickKind.Action && pStill.Index == 0 && pStill.Rule == "F-대기유지",
                "FS5: farmwait with no new action holds continue: " + pStill.Rule);

            // End-frame coexistence: continue("farmwait:1") + new Harvest row within MinHoldSeconds -> switches to Harvest.
            var fRipe = Facts(now: 11.5f, mode: "harvest");
            fRipe.RunningKey = "farmwait:1";
            fRipe.RunningFarmWait = true;
            var ripeRows = new List<FarmRow>
            {
                Cont("farmwait:1"),
                Row(FarmRole.Harvest, "farm:harvest:2,3"),
            };
            var pRipe = st.Decide(ripeRows, fRipe, P);
            Program.Check(pRipe.Kind == FarmPickKind.Action && PickKey(ripeRows, pRipe) == "farm:harvest:2,3" && pRipe.Rule == "F-수확",
                "FS5: farmwait end-frame coexistence switches to ready Harvest instead of sticking to continue: " + pRipe.Rule + "/" + PickKey(ripeRows, pRipe));

            // farmwait stays on F-대기유지 when only UncheckedPlotWalk is present, but switches on DesignatedTileWalk / FieldWalk.
            {
                var stW = new FarmScriptState(1);
                var fW0 = Facts(now: 10f, mode: "harvest"); fW0.HarvestWaitSec = 3;
                stW.Decide(new List<FarmRow> { Row(FarmRole.None, "farmwait:2", "farmwait", isFarmWait: true) }, fW0, P);

                var fW1 = Facts(now: 11f, mode: "harvest");
                fW1.RunningKey = "farmwait:2"; fW1.RunningFarmWait = true; fW1.HarvestWaitSec = 2;
                var uncheckedOnly = new List<FarmRow> { Cont("farmwait:2"), Row(FarmRole.UncheckedPlotWalk, "dig:9,9", "dig") };
                var pKeep = stW.Decide(uncheckedOnly, fW1, P);

                var fieldReady = new List<FarmRow> { Cont("farmwait:2"), Row(FarmRole.FieldWalk, "dig:3,3", "dig") };
                var pSwitchField = stW.Decide(fieldReady, fW1, P);
                var rootHarvestReady = new List<FarmRow> { Cont("farmwait:2"), Row(FarmRole.RootHarvest, "root:4,4", "root") };
                var pSwitchRootH = stW.Decide(rootHarvestReady, fW1, P);
                var rootAutoReady = new List<FarmRow> { Cont("farmwait:2"), Row(FarmRole.RootAuto, "root:4,5", "root") };
                var fWAuto = Facts(now: 11f, mode: "");
                fWAuto.RunningKey = "farmwait:2"; fWAuto.RunningFarmWait = true; fWAuto.HarvestWaitSec = 2;
                var pSwitchRootA = stW.Decide(rootAutoReady, fWAuto, P);
                Program.Check(pKeep.Kind == FarmPickKind.Action && pKeep.Rule == "F-대기유지"
                    && pSwitchField.Kind == FarmPickKind.Action && PickKey(fieldReady, pSwitchField) == "dig:3,3"
                    && pSwitchRootH.Kind == FarmPickKind.Action && PickKey(rootHarvestReady, pSwitchRootH) == "root:4,4" && pSwitchRootH.Rule == "F-큰뿌리제거"
                    && pSwitchRootA.Kind == FarmPickKind.Action && PickKey(rootAutoReady, pSwitchRootA) == "root:4,5" && pSwitchRootA.Rule == "F-큰뿌리제거",
                    $"FS5: farmwait ignores UncheckedPlotWalk ({pKeep.Rule}) but switches on FieldWalk ({PickKey(fieldReady, pSwitchField)}), RootHarvest ({pSwitchRootH.Rule}), and RootAuto ({pSwitchRootA.Rule})");
            }

            // mode == "harvest" priority: DesignatedTileWalk > RootHarvest > Harvest.
            {
                var hRows = new List<FarmRow>
                {
                    Row(FarmRole.Harvest, "farm:harvest:2,2"),
                    Row(FarmRole.RootHarvest, "root:2,1", "root"),
                    Row(FarmRole.DesignatedTileWalk, "dig:9,9", "dig"),
                };
                var pDesig = new FarmScriptState(1).Decide(hRows, Facts(now: 12f, mode: "harvest"), P);
                hRows.RemoveAt(2);
                var pRoot = new FarmScriptState(1).Decide(hRows, Facts(now: 12f, mode: "harvest"), P);
                hRows.RemoveAt(1);
                var pHarv = new FarmScriptState(1).Decide(hRows, Facts(now: 12f, mode: "harvest"), P);
                Program.Check(pDesig.Kind == FarmPickKind.Action && PickKey(new List<FarmRow> { Row(FarmRole.Harvest, "farm:harvest:2,2"), Row(FarmRole.RootHarvest, "root:2,1", "root"), Row(FarmRole.DesignatedTileWalk, "dig:9,9", "dig") }, pDesig) == "dig:9,9"
                    && pRoot.Kind == FarmPickKind.Action && pRoot.Rule == "F-큰뿌리제거"
                    && pHarv.Kind == FarmPickKind.Action && pHarv.Rule == "F-수확",
                    $"FS5: mode==harvest chooses DesignatedTileWalk ({pDesig.Rule}) > RootHarvest ({pRoot.Rule}) > Harvest ({pHarv.Rule})");
            }

            // Control check: non-wait running farm skill holds continue instead of switching to another row.
            var stNorm = new FarmScriptState(1);
            var normStartRows = new List<FarmRow> { Row(FarmRole.Water, "farm:water:1,1") };
            stNorm.Decide(normStartRows, Facts(now: 20f, mode: ""), P);
            var fNorm = Facts(now: 21f, mode: "");
            fNorm.RunningKey = "farm:water:1,1";
            var normContRows = new List<FarmRow>
            {
                Cont("farm:water:1,1"),
                Row(FarmRole.Harvest, "farm:harvest:2,2"),
            };
            var pNorm = stNorm.Decide(normContRows, fNorm, P);
            Program.Check(pNorm.Kind == FarmPickKind.Action && pNorm.Index == 0 && pNorm.Rule == "F-하던일계속",
                "FS5: normal running farm skill keeps continue: " + pNorm.Rule);
        }

        // 8. ExcludedOnly yields StandRetry capped at min(remaining, 3s).
        {
            var st = new FarmScriptState(1);
            st.Leave("hoe:1", 10f, "failed", 10f);
            var rows = new List<FarmRow> { Row(FarmRole.Hoe, "hoe:1") };
            var pCap = st.Decide(rows, Facts(now: 11f, mode: "hoe"), P);
            var pShort = st.Decide(rows, Facts(now: 19f, mode: "hoe"), P);
            Program.Check(pCap.Kind == FarmPickKind.StandRetry && pCap.RetrySeconds == 3f
                && pShort.Kind == FarmPickKind.StandRetry && pShort.RetrySeconds <= 1.05f && pShort.RetrySeconds >= 0.95f,
                $"FS5: ExcludedOnly retry capped to min(remaining, 3s): cap={pCap.RetrySeconds}, short={pShort.RetrySeconds}");
        }

        // 9. Running 60s stall clock: 8 consecutive root cuts finishing cleanly over >60s never block, while one stuck RunningKey for 61s blocks.
        {
            var stRoots = new FarmScriptState(1);
            bool allRootsOk = true;
            float t = 0f;
            for (int i = 1; i <= 8; i++)
            {
                string rkey = "root:" + i;
                var startRows = new List<FarmRow> { Row(FarmRole.RootAuto, rkey, "root") };
                var pPick = stRoots.Decide(startRows, Facts(now: t, mode: ""), P);
                if (pPick.Kind != FarmPickKind.Action || PickKey(startRows, pPick) != rkey) { allRootsOk = false; break; }
                // Mid-execution heartbeat 5s later (ProgressToken unchanged)
                var fMid = Facts(now: t + 5f, mode: "");
                fMid.Running = true;
                fMid.RunningKey = rkey;
                var pMid = stRoots.Decide(new List<FarmRow> { Cont(rkey) }, fMid, P);
                if (pMid.Kind != FarmPickKind.Action || pMid.Rule != "F-하던일계속") { allRootsOk = false; break; }
                // Normal Done resets NoProgressSince and SameRunningKey
                t += 10f;
                stRoots.NoteEnd(rkey, status: 0, reason: "완료", noGain: false, now: t, P: P);
            }
            Program.Check(allRootsOk && t == 80f,
                $"FS5: 8 consecutive clean root cuts over 80s (>60s, unchanged ProgressToken) never stall: ok={allRootsOk}");

            var stStuck = new FarmScriptState(1);
            var hoeRows = new List<FarmRow> { Row(FarmRole.Hoe, "farm:hoe:1,1") };
            stStuck.Decide(hoeRows, Facts(now: 0f, mode: "hoe"), P);
            bool heldBefore60 = true;
            for (float s = 10f; s <= 50f; s += 10f)
            {
                var fs = Facts(now: s, mode: "hoe");
                fs.Running = true;
                fs.RunningKey = "farm:hoe:1,1";
                var ps = stStuck.Decide(new List<FarmRow> { Cont("farm:hoe:1,1") }, fs, P);
                if (ps.Kind != FarmPickKind.Action || ps.Rule != "F-하던일계속") { heldBefore60 = false; break; }
            }
            var f61 = Facts(now: 61f, mode: "hoe");
            f61.Running = true;
            f61.RunningKey = "farm:hoe:1,1";
            var p61 = stStuck.Decide(new List<FarmRow> { Cont("farm:hoe:1,1") }, f61, P);
            Program.Check(heldBefore60 && p61.Kind == FarmPickKind.Block && p61.BlockedKind == StepWhy.Stalled,
                $"FS5: same RunningKey running 61s without progress blocks with Stalled: heldBefore60={heldBefore60}, p61={p61.Kind}/{p61.BlockedKind}");
        }

        // 10. Walk alternative and Seeder -> hand-plant same-build fallback when first key is excluded.
        {
            var stWalk = new FarmScriptState(1);
            stWalk.Leave("dig:1,1", 30f, "failed", 10f);
            var walkRows = new List<FarmRow>
            {
                Row(FarmRole.FillWalk, "dig:1,1", "dig"),
                Row(FarmRole.FillWalk, "dig:2,2", "dig"),
            };
            var fW = Facts(now: 11f, mode: "fill");
            fW.CanWantsWater = true;
            var pW = stWalk.Decide(walkRows, fW, P);
            Program.Check(pW.Kind == FarmPickKind.Action && PickKey(walkRows, pW) == "dig:2,2",
                "FS5: excluded first walk key falls back to second walk key in same build: " + PickKey(walkRows, pW));

            var stSeed = new FarmScriptState(1);
            stSeed.Leave("farm:plant:seeder:1", 30f, "failed", 10f);
            var plantRows = new List<FarmRow>
            {
                Row(FarmRole.Plant, "farm:plant:seeder:1", seedRank: 0, useSeeder: true),
                Row(FarmRole.Plant, "farm:plant:hand:1", seedRank: 0, useSeeder: false),
            };
            var pHand = stSeed.Decide(plantRows, Facts(now: 11f, mode: "plant"), P);
            Program.Check(pHand.Kind == FarmPickKind.Action && PickKey(plantRows, pHand) == "farm:plant:hand:1" && pHand.Rule == "F-심기",
                "FS5: excluded Seeder key falls back to same-seed hand plant in same build: " + PickKey(plantRows, pHand));
        }
    }

    static string ScriptSrc(params string[] parts)
    {
        var full = new string[parts.Length + 4];
        full[0] = Repo.Root; full[1] = "Assets"; full[2] = "AIPlayerSpike"; full[3] = "Scripts";
        Array.Copy(parts, 0, full, 4, parts.Length);
        return File.ReadAllText(Path.Combine(full)).Replace("\r\n", "\n");
    }

    // FS6: C2 wiring, AST invariants, K1-K13 contracts (no-Post PickSafe, StepArea("farm"), Seeder PatchOk, AreaVerdict dedup, fetch isolation).
    static void FS6_WiringAndContracts()
    {
        string farmBrain = ScriptSrc("AIBrain.FarmScript.cs");
        string stepScript = ScriptSrc("AIBrain.StepScript.cs");
        string loopBuild = ScriptSrc("AIBrain.Loop.Build.cs");
        string loopCycle = ScriptSrc("AIBrain.Loop.Cycle.cs");
        string candRows = ScriptSrc("AIBrain.Candidates.cs");
        string prep = ScriptSrc("AIBrain.Preparation.cs");
        string aiLife = ScriptSrc("AILife.cs");
        string goals = ScriptSrc("AIGoals.cs");
        string farmFetch = ScriptSrc("AIFarmFetch.cs");
        string farmRoots = ScriptSrc("AIFarmRoots.cs");
        string farmGf = ScriptSrc("AIFarmGroundFixRun.cs");
        string farmSkills = ScriptSrc("AIFarm.Skills.cs");
        string farmActs = ScriptSrc("AIFarm.Acts.cs");
        string farmStep = ScriptSrc("AIFarm.StepResult.cs");
        string farmSrc = ScriptSrc("AIFarm.cs");
        string farmMem = ScriptSrc("AIFarm.Memory.cs");
        string basePlanFarm = ScriptSrc("AIBasePlan.Farm.cs");
        string combatScript = ScriptSrc("AIBrain.CombatScript.cs");
        string loopMotion = ScriptSrc("AIBrain.Loop.Motion.cs");

        // 1. StepArea("farm") hooks, PickerWords, and StepArea.SuppressAfterBuildCheck generalization.
        var ssTree = CSharpSyntaxTree.ParseText(stepScript).GetRoot();
        var farmArea = ssTree.DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
            .FirstOrDefault(o => o.Initializer != null && RoslynRules.HasStringLiteral(o, "farm", substring: false));
        bool areaHooks = farmArea != null
            && RoslynRules.HasAssignmentTo(farmArea, "InCharge")
            && RoslynRules.HasIdentifier(farmArea, "FarmScriptPickSafe")
            && RoslynRules.HasIdentifier(farmArea, "FarmScriptApply")
            && RoslynRules.HasIdentifier(farmArea, "FarmScriptFrame")
            && RoslynRules.HasIdentifier(farmArea, "FarmScriptEnded")
            && RoslynRules.HasIdentifier(farmArea, "FarmScriptLoad")
            && RoslynRules.HasAssignmentTo(farmArea, "DropPick")
            && RoslynRules.HasIdentifier(farmArea, "FarmScriptHeartbeatSeconds")
            && RoslynRules.HasIdentifier(farmArea, "FarmScriptInCharge")
            && RoslynRules.HasAssignmentTo(farmArea, "KeepGoalDirect")
            && RoslynRules.HasAssignmentTo(farmArea, "SuppressAfterBuildCheck");
        bool pickerWords = goals.Contains("if (FarmStepRules.It.Owns(k)) return \"농사 규칙으로\";");
        bool suppressHook = loopCycle.Contains("!StepScriptSuppressAfterBuildCheck())") && loopCycle.Contains("CheckGoalAfterBuild(server, player, now, cands);")
            && !stepScript.Contains("StepScriptHasPendingEnd");
        Program.Check(areaHooks && pickerWords && suppressHook,
            $"FS6-1: StepArea('farm') wires all hooks ({areaHooks}), PickerWords ({pickerWords}), StepArea.SuppressAfterBuildCheck ({suppressHook})");

        // 2. FarmScriptPickSafe has zero return-false, StandRetry wakes brain, combat clears farm retry, control group Farm vs Follow.
        var fbTree = CSharpSyntaxTree.ParseText(farmBrain).GetRoot();
        var pickSafe = fbTree.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.ValueText == "FarmScriptPickSafe");
        int returnFalseCount = pickSafe == null ? -1 : pickSafe.DescendantNodes().OfType<ReturnStatementSyntax>()
            .Count(r => r.Expression is LiteralExpressionSyntax lit && lit.Kind() == SyntaxKind.FalseLiteralExpression);
        bool standRetryWakes = farmBrain.Contains("_retryAt = run.RetryUntil;") && farmBrain.Contains("_needCall = true;");
        bool combatClearsRetry = !combatScript.Contains("ClearFarmRetryIfCombat")
            && farmBrain.Contains("AICombatEvents.Taken += t => FarmScriptCombatAway(t.Member);")
            && farmBrain.Contains("ClearFarmRetry(member);")
            && farmBrain.Contains("ClearFarmRetry();");
        bool allRealOwned = Enum.GetValues(typeof(GoalKind)).Cast<GoalKind>()
            .Where(k => k != GoalKind.None && k != GoalKind.Free)
            .All(k => StepAreaWiringTests.OwnerOf(k) != "");
        bool controlGroup = StepAreaWiringTests.OwnerOf(GoalKind.Farm) == "farm"
            && StepAreaWiringTests.OwnerOf(GoalKind.Maintenance) == "maintenance"
            && StepAreaWiringTests.OwnerOf(GoalKind.None) == ""
            && allRealOwned;
        Program.Check(pickSafe != null && returnFalseCount == 0 && standRetryWakes && combatClearsRetry && controlGroup,
            $"FS6-2: PickSafe has 0 return-false ({returnFalseCount}), StandRetry wakes ({standRetryWakes}), combat/goal-end clear retry via event ({combatClearsRetry}), all real GoalKinds owned ({controlGroup})");

        // 3. Itemless area plant adopted seed + AIAreaVerdict dedup -> DoneN=2, DoneM=3, ground_mismatch, plan held.
        {
            var groundCut = new List<(int x, int y, string ground)> { (3, 1, "Turf") };
            var vArea = AIAreaVerdict.Of(doneN: 2, ground: groundCut, held: new List<(int x, int y)>(), inArea: null, root: null);
            var stepIn = new StepEndIn
            {
                Path = StepPath.AreaEnd, AreaStep = true, Step = "씨앗 심기", GoalDo = "farm",
                DoneN = vArea.DoneN, GroundCut = vArea.Ground.Count, HeldCut = vArea.Held.Count, RootCut = vArea.Root.Count,
                CutTiles = vArea.Ground, HeldTiles = vArea.Held, RootTiles = vArea.Root, Basis = "바닥 불일치",
            };
            var res = AIStepResult.Decide(stepIn);
            bool areaSeedWire = farmSrc.Contains("string scriptSeed = ScriptPlantSeedFor(g, snap,")
                && farmBrain.Contains("if (meta.Role == FarmRole.Plant && !string.IsNullOrEmpty(meta.SeedId))")
                && farmBrain.Contains("AIFarm.SetScriptPlantSeed(meta.SeedId);")
                && !farmBrain.Contains("AIFarm.SetScriptPlantSeed(box.SelectedPlantSeed);")
                && farmMem.Contains("internal static string ScriptPlantSeedFor(")
                && farmMem.Contains("if (!AIBrain.FarmScriptInCharge) return \"\";");
            // Overlapping tiles still dedup cleanly.
            var ov = AIAreaVerdict.Of(doneN: 3, ground: new List<(int x, int y, string)> { (3, 4, "Turf"), (5, 6, "Turf") },
                held: new List<(int x, int y)> { (1, 2), (3, 4) }, inArea: null, root: new List<(int x, int y)> { (5, 6), (7, 8) });
            Program.Check(vArea.DoneN == 2 && vArea.DoneM == 3 && res.Outcome == "blocked" && res.Cls == "ground_mismatch" && res.Holds
                && ov.DoneN == 3 && ov.DoneM == 7 && areaSeedWire,
                $"FS6-3: itemless area plant ground mismatch yields DoneN=2/DoneM=3 ground_mismatch held ({res.DoneN}/{res.DoneM}/{res.Cls}/holds={res.Holds}), dedup 3/7 ({ov.DoneN}/{ov.DoneM}), AreaJudge seed wire ({areaSeedWire})");
        }

        // 4. RefitFarm Total==0 keeps plan-exists true and blocks non-plan seeds; EmptyOut feeds SeedFetch; seed variation matches base ID while preserving variation.
        {
            var rec = new BasePlanRecord { BaseId = "main", Unix = 100 };
            rec.Zones.Add(new BasePlanZone { Kind = "farm", Rects = { (0, 0, 3, 3) } });
            rec.Farm = new BasePlanFarm { Total = 4, Unix = 100, Refit = true };
            rec.Farm.Crops.Add(new BasePlanCrop { Seed = "CarrockSeed", Tiles = 4 });
            var fit = new FarmFit { Known = true, ZoneKnown = true };
            for (int x = 0; x <= 3; x++)
                for (int y = 0; y <= 3; y++)
                    fit.Zone.Add(new FarmZoneTile { X = x, Y = y, Code = '.', Ground = "Dirt" });
            fit.SeedGrounds["CarrockSeed"] = new List<string> { "Stone" }; // incompatible -> refit reduces Total to 0
            AIBasePlanFlow.RefitFarm(rec.Farm, fit);
            bool refitZeroPlanExists = rec.Farm != null && rec.Farm.Total == 0 && AIBasePlanFlow.HasFarmPlanOrPending(rec, false);
            var blockedWhenRefitZero = FarmSeedSelect.Rank("", farmPlanExists: refitZeroPlanExists, planActive: false, planOrder: null,
                new[] { new FarmBagSeed("HeartBerrySeed", 0, 5) }, 5,
                new[] { new FarmChestSeed("HeartBerrySeed", 10, 2, 2) },
                OwnTiles(new Dictionary<string, int> { ["HeartBerrySeed"] = 4 }));
            bool noPlanExists = !AIBasePlanFlow.HasFarmPlanOrPending(new BasePlanRecord { BaseId = "main", Zones = { new BasePlanZone { Kind = "farm", Rects = { (0, 0, 2, 2) } } } }, false);

            // EmptyOut feeds SeedFetch when in-view empty == 0 and bag == 0.
            var fp = new BasePlanFarm { Total = 2, Unix = 10 };
            fp.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 2 });
            fp.Patches.Add(new BasePlanPatch { Seed = "HeartBerrySeed", Runs = { (10, 10, 11) } });
            var pvIn = new FarmPlanViewInput { Farm = fp };
            pvIn.Seeds["HeartBerrySeed"] = 5;
            pvIn.Bag["HeartBerrySeed"] = 0;
            pvIn.Tiles.Add(new FarmPlanTile { X = 10, Y = 10, Seed = "HeartBerrySeed", InView = false, Tilled = true, Mine = true, Seen = true });
            pvIn.Tiles.Add(new FarmPlanTile { X = 11, Y = 10, Seed = "HeartBerrySeed", InView = false, Tilled = true, Mine = true, Seen = true });
            var pv = FarmPlanView.Make(pvIn);
            int emptyOutElig = pv.EmptyOutForSeed("HeartBerrySeed").Count;
            var fetchRank = FarmSeedSelect.Rank("", farmPlanExists: true, planActive: true, pv.Order,
                Array.Empty<FarmBagSeed>(), 0,
                new[] { new FarmChestSeed("HeartBerrySeed", 5, 1, 1) },
                OwnTiles(new Dictionary<string, int> { ["HeartBerrySeed"] = emptyOutElig }));

            // Variation seed (#v2) matches base plan/goal ID and preserves variation in choice.
            var varPlan = FarmSeedSelect.Rank("", farmPlanExists: true, planActive: true, new[] { "HeartBerrySeed" },
                new[] { new FarmBagSeed("HeartBerrySeed#v2", 1, 4) }, 4, Array.Empty<FarmChestSeed>(),
                OwnTiles(new Dictionary<string, int> { ["HeartBerrySeed"] = 3 }));
            var varGoal = FarmSeedSelect.Rank("HeartBerrySeed", farmPlanExists: false, planActive: false, null,
                new[] { new FarmBagSeed("HeartBerrySeed#v2", 1, 4) }, 4, Array.Empty<FarmChestSeed>(),
                OwnTiles(new Dictionary<string, int> { ["HeartBerrySeed"] = 3 }));

            Program.Check(refitZeroPlanExists && blockedWhenRefitZero.Count == 0 && noPlanExists
                && pv.Empty.Count == 0 && pv.EmptyOut.Count == 2 && emptyOutElig == 2
                && fetchRank.Count == 1 && fetchRank[0].Source == FarmSeedSource.Chest && fetchRank[0].Seed == "HeartBerrySeed"
                && varPlan.Count == 1 && varPlan[0].Seed == "HeartBerrySeed#v2"
                && varGoal.Count == 1 && varGoal[0].Seed == "HeartBerrySeed#v2",
                $"FS6-4: RefitFarm Total=0 keeps plan-exists & blocks non-plan ({refitZeroPlanExists}/{blockedWhenRefitZero.Count}), EmptyOut->SeedFetch ({emptyOutElig}/{fetchRank.Count}), variation match ({varPlan.Count}/{varGoal.Count})");
        }

        // 5. Seeder 0-leak: cache-expired new plan object blocks neighbor patch, unread range blocked, swapped seed blocked, 3 seeds < 4 gain blocked, Seeding Size/Recheck skip records 0 tile fails.
        {
            var farm1 = new BasePlanFarm { Unix = 500, Total = 4 };
            farm1.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 2 });
            farm1.Crops.Add(new BasePlanCrop { Seed = "GlowTulipSeed", Tiles = 2 });
            farm1.Patches.Add(new BasePlanPatch { Seed = "HeartBerrySeed", Runs = { (0, 0, 1) } });
            farm1.Patches.Add(new BasePlanPatch { Seed = "GlowTulipSeed", Runs = { (0, 1, 1) } });
            var tiles1 = new List<(int x, int y, string seed)> { (0, 0, "HeartBerrySeed"), (1, 0, "HeartBerrySeed"), (0, 1, "GlowTulipSeed"), (1, 1, "GlowTulipSeed") };
            var pvIn1 = new FarmPlanViewInput { Farm = farm1 };
            foreach (var t in tiles1) pvIn1.Tiles.Add(new FarmPlanTile { X = t.x, Y = t.y, Seed = t.seed, InView = true, Tilled = true, Mine = true });
            var cachedView = FarmPlanView.Make(pvIn1);
            string key1 = FarmPlanView.StructuralKey(farm1);

            // Simulate 2s cache expiration: brand new BasePlanFarm instance with identical content.
            var farm2 = new BasePlanFarm { Unix = 500, Total = 4 };
            farm2.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 2 });
            farm2.Crops.Add(new BasePlanCrop { Seed = "GlowTulipSeed", Tiles = 2 });
            farm2.Patches.Add(new BasePlanPatch { Seed = "HeartBerrySeed", Runs = { (0, 0, 1) } });
            farm2.Patches.Add(new BasePlanPatch { Seed = "GlowTulipSeed", Runs = { (0, 1, 1) } });
            string key2 = FarmPlanView.StructuralKey(farm2);
            var predExpired = FarmPlanView.SeedPatchPredicate(farm2, tiles1, "HeartBerrySeed", cachedView, key1, key2);
            var predNoCache = FarmPlanView.SeedPatchPredicate(farm2, tiles1, "HeartBerrySeed", null, "", key2);
            var predMissing = FarmPlanView.SeedPatchPredicate(null, null, "HeartBerrySeed");

            var cells4 = new AIFarmRange.Cell[4];
            for (int i = 0; i < 4; i++) cells4[i] = new AIFarmRange.Cell { Dug = true, Ground = true };
            var jNeighbor = AIFarmRange.Judge(AIFarmRange.Purpose.Seed, cells4, new int2(0, 0), 2, new AIFarmRange.JudgeCtx { Left = -1, PatchOk = t => predExpired((t.x, t.y)) });
            var jNoCache = AIFarmRange.Judge(AIFarmRange.Purpose.Seed, cells4, new int2(0, 0), 2, new AIFarmRange.JudgeCtx { Left = -1, PatchOk = t => predNoCache((t.x, t.y)) });
            var jValid4 = AIFarmRange.Judge(AIFarmRange.Purpose.Seed, cells4, new int2(0, 0), 2, new AIFarmRange.JudgeCtx { Left = -1, PatchOk = _ => true });

            bool rejectUnread = !AIFarmRange.SeederPrePressAllowed(rangeExact: false, hasFirstSeed: true, "HeartBerrySeed#v0", "HeartBerrySeed#v0", 10, jValid4, out _);
            bool rejectSwap = !AIFarmRange.SeederPrePressAllowed(rangeExact: true, hasFirstSeed: true, "HeartBerrySeed#v0", "GlowTulipSeed#v0", 10, jValid4, out _);
            bool reject3of4 = !AIFarmRange.SeederPrePressAllowed(rangeExact: true, hasFirstSeed: true, "HeartBerrySeed#v0", "HeartBerrySeed#v0", 3, jValid4, out _);
            bool allow4of4 = AIFarmRange.SeederPrePressAllowed(rangeExact: true, hasFirstSeed: true, "HeartBerrySeed#v0", "HeartBerrySeed#v0", 4, jValid4, out _);

            // AST check: in FarmSkill.Size and Recheck, Seeding returns early on Skip before _fails.Add / NoteFarmFail.
            var skTree = CSharpSyntaxTree.ParseText(farmSkills).GetRoot();
            var sizeMethod = skTree.DescendantNodes().OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.ValueText == "Size");
            var recheckMethod = skTree.DescendantNodes().OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.ValueText == "Recheck");
            string sizeBody = sizeMethod?.ToFullString() ?? "";
            string recheckBody = recheckMethod?.ToFullString() ?? "";
            bool seederNoTileFail = sizeBody.Contains("if (Seeding && !ht.Read)")
                && sizeBody.IndexOf("if (Seeding)", StringComparison.Ordinal) < sizeBody.IndexOf("AIFarm.NoteFarmFail", StringComparison.Ordinal)
                && recheckBody.Contains("if (c == FarmCheck.Skip)")
                && recheckBody.IndexOf("if (Seeding)", recheckBody.IndexOf("if (c == FarmCheck.Skip)", StringComparison.Ordinal), StringComparison.Ordinal)
                    < recheckBody.IndexOf("AIFarm.NoteFarmFail", StringComparison.Ordinal);

            bool planReqAttr = !FarmPlanView.SeederPlanRequired(false, false, false, false, true)
                && !FarmPlanView.SeederPlanRequired(true, true, true, true, true)
                && FarmPlanView.SeederPlanRequired(true, false, false, true, true)
                && farmSrc.Contains("if (!sel.PlanRequired) return null;")
                && !farmBrain.Contains("FarmPlanRequiredForSeeder");
            bool rangeResolve = !AIToolSize.ResolveRange(3, prefabRead: true, resizable: true, bufferRead: false, variation: -1, out _)
                && !AIToolSize.ResolveRange(3, prefabRead: false, resizable: false, bufferRead: true, variation: 0, out _)
                && AIToolSize.ResolveRange(1, prefabRead: false, resizable: false, bufferRead: false, variation: -1, out int kFixed1) && kFixed1 == 1
                && AIToolSize.ResolveRange(3, prefabRead: true, resizable: true, bufferRead: true, variation: 1, out int kFull) && kFull == 2
                && farmSrc.Contains("AIToolSize.ResolveRange(");
            bool fullPlanKey = FarmPlanView.StructuralKey(farm1, null, "b1", 10) != FarmPlanView.StructuralKey(farm1, null, "b2", 10)
                && FarmPlanView.StructuralKey(farm1, null, "b1", 10) != FarmPlanView.StructuralKey(farm1, null, "b1", 11);

            Program.Check(key1 == key2 && !jNeighbor.Ok && !jNoCache.Ok && !predMissing((0, 0))
                && rejectUnread && rejectSwap && reject3of4 && allow4of4 && seederNoTileFail
                && planReqAttr && rangeResolve && fullPlanKey,
                $"FS6-5: Seeder 0-leak (cache-expired={!jNeighbor.Ok}, noCache={!jNoCache.Ok}, missingPlan={!predMissing((0, 0))}, unread={rejectUnread}, swap={rejectSwap}, 3<4={reject3of4}, 4>=4={allow4of4}, noTileFail={seederNoTileFail}, planReqAttr={planReqAttr}, rangeResolve={rangeResolve}, fullPlanKey={fullPlanKey})");
        }

        // 6. GoOption 4-way classification (0 fail writes for running/capped/other-route) + designated hoe 9+ unseen tile exhaustion -> away.
        {
            int failWrites = 0;
            void RecordIfFinal(FarmGoOutcome o) { if (FarmGoRules.ShouldRecordFail(o)) failWrites++; }

            // 1) Running (before search)
            var oRun = FarmGoRules.Classify(alreadyRunning: true, outerBudgetExhausted: false, planFound: false, innerCapped: false);
            RecordIfFinal(oRun);
            // 2) Inner search cap via FirstOfThreeCapped
            var cappedPlan = AIApproachSearch.FirstOfThreeCapped<int2, object>(new[] { new int2(1, 0), new int2(2, 0) },
                (int2 _, out string why, out bool cap) => { why = "탐색 상한, 길 없음은 미확정"; cap = true; return null; }, out _, out _, out bool anyCap);
            var oCap = FarmGoRules.Classify(alreadyRunning: false, outerBudgetExhausted: false, planFound: cappedPlan != null, innerCapped: anyCap);
            RecordIfFinal(oCap);
            // 3) First stand fails/caps, second known stand succeeds
            int standTry = 0;
            var altPlan = AIApproachSearch.FirstOfThreeCapped<int2, object>(new[] { new int2(1, 0), new int2(2, 0) },
                (int2 _, out string why, out bool cap) => { standTry++; if (standTry == 1) { why = "상한"; cap = true; return null; } why = ""; cap = false; return new object(); }, out _, out _, out bool altCap);
            var oAlt = FarmGoRules.Classify(alreadyRunning: false, outerBudgetExhausted: false, planFound: altPlan != null, innerCapped: altCap);
            RecordIfFinal(oAlt);
            bool firstThreeZero = failWrites == 0 && oRun == FarmGoOutcome.Running && oCap == FarmGoOutcome.BudgetExhausted && oAlt == FarmGoOutcome.Found;
            // 4) Final no-route
            var oNo = FarmGoRules.Classify(alreadyRunning: false, outerBudgetExhausted: false, planFound: false, innerCapped: false);
            RecordIfFinal(oNo);

            // Designated hoe 9 unseen tiles all unreachable with per-build budget 8 -> Build 1 tries 8 (BudgetExhausted -> StandRetry), Build 2 tries 9th -> exhausted -> away Block(Stalled, MoveBlocked=true).
            var allUnseen = new List<int2>();
            for (int i = 0; i < 9; i++) allUnseen.Add(new int2(20 + i, 20));
            var noRouteSet = new HashSet<int2>();
            var stHoe = new FarmScriptState(1);
            FarmPick RunHoeBuild(float now)
            {
                int budget = 8;
                bool budEx = false;
                for (int i = 0; i < allUnseen.Count; i++)
                {
                    if (noRouteSet.Contains(allUnseen[i])) continue;
                    if (budget <= 0) { budEx = true; break; }
                    budget--;
                    noRouteSet.Add(allUnseen[i]);
                }
                var f = Facts(now: now, mode: "hoe");
                f.IsCountless = true;
                f.IsDesignated = true;
                f.BudgetExhausted = budEx;
                if (!budEx && noRouteSet.Count == allUnseen.Count)
                {
                    AIFarmPlotOrder.EmptyVerdict(new AIFarmPlotOrder.EmptyIn { Mode = "hoe", Away = true }, out string code, out _);
                    f.EmptyCode = code;
                    f.EmptyWhy = "지정한 일굴 칸이 화면 밖이고 이동할 수 없음";
                }
                return stHoe.Decide(new List<FarmRow>(), f, P);
            }
            var b1 = RunHoeBuild(10f);
            var b2 = RunHoeBuild(12f);
            Program.Check(firstThreeZero && failWrites == 1 && oNo == FarmGoOutcome.NoRoute
                && b1.Kind == FarmPickKind.StandRetry && noRouteSet.Count == 9
                && b2.Kind == FarmPickKind.Block && b2.BlockedKind == StepWhy.Stalled && b2.MoveBlocked && !b2.BlockedWhy.Contains("13회"),
                $"FS6-6: GoOption 4-way ({firstThreeZero}/finalFail={failWrites}), designated hoe 9-tile exhaustion -> b1={b1.Kind}, b2={b2.Kind}/{b2.BlockedKind}/move={b2.MoveBlocked}");
        }

        // 7. Fetch settlement & PendingStart safety: cancel consumes key (no cross-item pollution), TakeSkill route fail releases on MapRev/ChestWayVer bump, PendingStart candidate+rev bound.
        {
            var book = new FarmFetchBook();
            book.OfferFetch(revision: 5, key: "dig:5,5", seed: "SeedA", cx: 5, cy: 5);
            book.Consume(revision: 5, key: "dig:5,5"); // SeedA walk cancelled
            bool crossHit = book.Failed(revision: 5, key: "dig:5,5", why: "BlockB failed", isRoute: true, mapRev: 1, chestWayVer: 1);
            bool seedAClean = !crossHit && !book.IsChestBlocked(5, "SeedA", 5, 5, 1, 1);

            bool takeWalkIsRoute = FarmFetchBook.IsRouteSkillFailure(isTunnel: false, isWalkSkill: false, hasWalkFail: true, end: SkillEnd.NoPath, stop: WalkStop.None);
            bool takeEmptyNotRoute = !FarmFetchBook.IsRouteSkillFailure(isTunnel: false, isWalkSkill: false, hasWalkFail: false, end: SkillEnd.None, stop: WalkStop.None);
            book.NoFetchChest(5, "SeedB", 7, 7, "상자로 가지 못함", isRoute: takeWalkIsRoute, mapRev: 10, chestWayVer: 3);
            bool blockedBeforeBump = book.IsChestBlocked(5, "SeedB", 7, 7, mapRev: 10, chestWayVer: 3);
            bool releasedAfterBump = !book.IsChestBlocked(5, "SeedB", 7, 7, mapRev: 11, chestWayVer: 3);

            bool fetchSingleSettler = !farmFetch.Contains("AIFarmSeedFetch.NoteOfferFetch")
                && farmFetch.Contains("FARM FETCH START:")
                && farmFetch.Contains("FarmFetchBook.IsRouteSkillFailure(");
            bool pendingStartBound = farmBrain.Contains("ReferenceEquals(run.PendingStartCandidate, c)")
                && farmBrain.Contains("run.PendingStartRev != AIGoals.GoalRevision")
                && loopMotion.Contains("FarmScriptClearPendingStartIf(");
            Program.Check(seedAClean && takeWalkIsRoute && takeEmptyNotRoute && blockedBeforeBump && releasedAfterBump && fetchSingleSettler && pendingStartBound,
                $"FS6-7: fetch cancel clean ({seedAClean}), TakeSkill route fail releases on MapRev ({blockedBeforeBump}->{releasedAfterBump}), single settler ({fetchSingleSettler}), PendingStart ref+rev bound ({pendingStartBound})");
        }

        // 8. Wiring invariants: DownLossPending defer, OfferForScript propagation, FarmBox reset, Ban defer, no farm tool preparation rows, ClearGoal stats, unified tool slots, dual plant supply.
        {
            bool toolSlots = farmSrc.Contains("AIInventory.MainStart(server, player)")
                && farmSrc.Contains("if (PlayerController.ItemIsBroken(buf[i].objectData)) continue;")
                && farmBrain.Contains("box.HasHoe = AIFarm.Hoe(server, player) != ObjectID.None;")
                && farmBrain.Contains("box.HasCan = AIFarm.WaterCan(server, player, out _, out box.CanWater, out box.CanMax, out _);")
                && !farmActs.Contains("MainWorking") && !farmSrc.Contains("MainWorking") && !farmBrain.Contains("MainWorking");
            bool deferWire = farmBrain.Contains("AIVitals.DownLossPending")
                && farmBrain.Contains("if (IsCheckDoneDeferred(server, player))")
                && !farmGf.Contains("bool ignoreRoomOut")
                && !farmGf.Contains("groundfix: script offer failed");
            bool auxWire = loopBuild.Contains("if (_buildingJob != null) _buildingJob.FarmBox = null;")
                && farmGf.Contains("if (run || bud) continue;")
                && !farmBrain.Contains("AnnotateExistingPrepRows")
                && goals.Contains("AIBrain.FarmScriptOnGoalEnded(")
                && farmSrc.Contains("MakePlantCandidatesForScript(")
                && farmBrain.Contains("MakePlantCandidatesForScript(");
            bool menuWire = candRows.Contains("if (!MaintenanceScriptInCharge && !FarmScriptInCharge)\n                using (AIFrameProf.S(\"cand.asm.life\")) list.RemoveAll(c => c.life != null && AILife.RequestSatisfied(c.life));")
                && !loopBuild.Contains("if (FarmScriptInCharge) return candidates;") && !loopBuild.Contains("TreeOnly")
                && aiLife.Contains("bool current = binding.GoalRevision == AIGoals.GoalRevision")
                && aiLife.Contains("if (s.FailRepeats == 2 && !(binding.Branch == \"farm\" && binding.MatchesGoal))")
                && prep.Contains("internal FarmBuildBox FarmBox;")
                && farmRoots.Contains("internal static void NoteOffered(int2 t)");
            Program.Check(toolSlots && deferWire && auxWire && menuWire,
                $"FS6-8: unified tool slots ({toolSlots}), DownLossPending/OfferForScript ({deferWire}), build/groundfix/root/stats/plant wiring ({auxWire}), menu/attribution/FarmBox ({menuWire})");
        }

        // 9. Live-run regression guards (C5/C6): out-of-view GroundOut chest fetch beats PlanRoomOutWalk(!HasHoe) and GroundOutWalk
        // (no farm<->chest ping-pong), no farm tool material fetch is offered,
        // designated where excludes base-plan GroundFix/walks, and direct take SeedFetch beats DesignatedTileWalk.
        {
            // Core Pick: standing at far chest with !HasHoe, RoomOut and GroundOut tiles, and no block in bag
            // -> GroundFixTake wins over PlanRoomOutWalk and GroundOutWalk.
            var rows = new List<FarmRow>
            {
                Row(FarmRole.PlanRoomOutWalk, "dig:18,-3", "dig"),
                Row(FarmRole.GroundFixTake, "take:chest:WallDirtBlock", "take"),
                Row(FarmRole.GroundOutWalk, "dig:16,-4", "dig"),
            };
            var fHoeNoBlock = Facts(now: 1f, mode: "hoe");
            fHoeNoBlock.IsCountless = true;
            fHoeNoBlock.HasHoe = false;
            var pTake = new FarmScriptState(1).Decide(rows, fHoeNoBlock, P);

            // When HasHoe == true, PlanRoomOutWalk is eligible and precedes GroundFixTake as designed.
            var fHoeWithHoe = Facts(now: 1f, mode: "hoe");
            fHoeWithHoe.IsCountless = true;
            fHoeWithHoe.HasHoe = true;
            var pWalk = new FarmScriptState(1).Decide(rows, fHoeWithHoe, P);

            // Direct chest SeedFetch (kind=="take") beats DesignatedTileWalk so arrival at chest takes seeds instead of bouncing back.
            var plantRows = new List<FarmRow>
            {
                Row(FarmRole.DesignatedTileWalk, "dig:14,-6", "dig"),
                Row(FarmRole.SeedFetch, "take:chest:HeartBerrySeed", "take", seedRank: 0),
            };
            var fPlant = Facts(now: 1f, mode: "plant");
            var pSeedTake = new FarmScriptState(1).Decide(plantRows, fPlant, P);

            bool gfOutFetch = farmGf.Contains("bool outTile = !here && plan.GroundOut.Contains((f.X, f.Y));");
            bool toolAfterFetch = farmBrain.Contains("AIFarmGroundFixRun.OfferForScript(") && farmBrain.Contains("AIFarmFetch.SeedFetchCandidates(")
                && !farmBrain.Contains("ToolMaterialCandidates") && !farmFetch.Contains("ToolMaterialCandidates");
            bool designatedGuard = farmBrain.Contains("if (!designated && snap.plan != null && snap.plan.GroundTodo > 0)")
                && farmBrain.Contains("if (!designated && box.HasHoe && snap.plan != null && snap.plan.Want > 0 && snap.plan.RoomOut.Count > 0)")
                && farmBrain.Contains("if (!designated && snap.plan != null && snap.plan.PlantOut.Count > 0)");
            Program.Check(pTake.Kind == FarmPickKind.Action && pTake.Rule == "F-바닥블록꺼내기"
                && pWalk.Kind == FarmPickKind.Action && pWalk.Rule == "F-계획일굴칸이동"
                && pSeedTake.Kind == FarmPickKind.Action && pSeedTake.Rule == "F-씨앗꺼내기"
                && gfOutFetch && toolAfterFetch && designatedGuard,
                $"FS6-9: !HasHoe GroundFixTake ({pTake.Rule}), HasHoe PlanRoomOutWalk ({pWalk.Rule}), direct SeedFetch ({pSeedTake.Rule}), GroundOut fetch ({gfOutFetch}), no tool material fetch ({toolAfterFetch}), !designated+hasHoe guard ({designatedGuard})");
        }

        // 10. Ground-fix batch fetch rules, the hoe chain without a hoe, and AIFarmFetch AST pins.
        {
            int askFull = FarmGroundFixBatchRules.AskCount(2, 9999, out bool bfFull);
            int askClamp = FarmGroundFixBatchRules.AskCount(5, 2, out bool bfClamp);
            int askOne = FarmGroundFixBatchRules.AskCount(2, 1, out bool bfOne);
            int askMin = FarmGroundFixBatchRules.AskCount(0, 5, out bool bfMin);
            int askZero = FarmGroundFixBatchRules.AskCount(2, 0, out bool bfZero);
            int askNeg = FarmGroundFixBatchRules.AskCount(2, -1, out bool bfNeg);
            bool askOk = askFull == 2 && !bfFull
                && askClamp == 2 && !bfClamp
                && askOne == 1 && !bfOne
                && askMin == 1 && !bfMin
                && askZero == 0 && bfZero
                && askNeg == 0 && bfNeg;

            bool chestPriorityOk =
                FarmGroundFixBatchRules.CompareChestPriority(2, 25f, 10, 10, 1, 3f, 1, 1, 2) < 0
                && FarmGroundFixBatchRules.CompareChestPriority(1, 3f, 1, 1, 2, 25f, 10, 10, 2) > 0
                && FarmGroundFixBatchRules.CompareChestPriority(5, 4f, 9, 9, 50, 12f, 0, 0, 2) < 0
                && FarmGroundFixBatchRules.CompareChestPriority(1, 4f, 9, 9, 1, 8f, 0, 0, 3) < 0
                && FarmGroundFixBatchRules.CompareChestPriority(3, 5f, 2, 9, 3, 5f, 4, 1, 2) < 0
                && FarmGroundFixBatchRules.CompareChestPriority(3, 5f, 2, 1, 3, 5f, 2, 4, 2) < 0
                && FarmGroundFixBatchRules.CompareChestPriority(3, 5f, 2, 1, 3, 5f, 2, 1, 2) == 0;

            var hoeChain = new List<FarmRow>
            {
                Row(FarmRole.GroundOutWalk, "dig:groundout", "dig"),
                Row(FarmRole.GroundFixTake, "dig:chest", "dig"),
                Row(FarmRole.GroundFixTake, "take:block", "take"),
                Row(FarmRole.GroundFix, "ground:fix", "groundfix"),
            };
            var hoeOrder = new List<string>();
            while (hoeChain.Count > 0)
            {
                var fHoe = Facts(now: 1f, mode: "hoe");
                fHoe.HasHoe = false;
                var p = new FarmScriptState(1).Decide(hoeChain, fHoe, P);
                if (p.Kind != FarmPickKind.Action || p.Index < 0) break;
                hoeOrder.Add(hoeChain[p.Index].Key);
                hoeChain.RemoveAt(p.Index);
            }
            bool hoeOrderOk = hoeOrder.SequenceEqual(new[] { "ground:fix", "take:block", "dig:chest", "dig:groundout" });

            var autoTakeRows = new List<FarmRow>
            {
                Row(FarmRole.GroundFixTake, "dig:chest", "dig"),
                Row(FarmRole.GroundFixTake, "take:block", "take"),
            };
            var pAutoTake = new FarmScriptState(1).Decide(autoTakeRows, Facts(now: 1f, mode: ""), P);
            bool autoTakeOk = PickKey(autoTakeRows, pAutoTake) == "take:block";

            var fetchRoot = CSharpSyntaxTree.ParseText(farmFetch).GetRoot();
            var gfMethod = fetchRoot.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .FirstOrDefault(m => m.Identifier.ValueText == "GroundFixBlockCandidate");
            bool callsAsk = false, callsCmp = false, callsRoom = false;
            if (gfMethod != null)
            {
                foreach (var inv in gfMethod.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (inv.Expression is MemberAccessExpressionSyntax ma)
                    {
                        string expr = ma.Expression.ToString();
                        string name = ma.Name.Identifier.ValueText;
                        if (expr == "FarmGroundFixBatchRules" && name == "AskCount") callsAsk = true;
                        else if (expr == "FarmGroundFixBatchRules" && name == "CompareChestPriority") callsCmp = true;
                        else if (expr == "RootPull" && name == "RoomUnits") callsRoom = true;
                    }
                }
            }
            int forceOneAssigns = fetchRoot.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                .Count(a => a.Left is MemberAccessExpressionSyntax ma
                    && ma.Name.Identifier.ValueText == "itemCount"
                    && a.Right is LiteralExpressionSyntax lit
                    && lit.Kind() == SyntaxKind.NumericLiteralExpression
                    && lit.Token.ValueText == "1");
            bool fetchAstOk = callsAsk && callsCmp && callsRoom && forceOneAssigns == 0 && !farmFetch.Contains("cand.itemCount = 1;");

            Program.Check(askOk && chestPriorityOk && hoeOrderOk && autoTakeOk && fetchAstOk,
                $"FS6-10: AskCount ({askOk}), CompareChestPriority ({chestPriorityOk}), hoe chain ({hoeOrderOk}: {string.Join(">", hoeOrder)}), auto GroundFixTake(take) ({autoTakeOk}), AIFarmFetch AST ({fetchAstOk}: ask={callsAsk}, cmp={callsCmp}, room={callsRoom}, force1={forceOneAssigns})");
        }

        // 11. Structured TileFailures.Added whyCode wiring and removal of capped tunnel/approach/reason helpers.
        {
            var received = new List<(int x, int y, string code)>();
            var tf = new TileFailures("일굴 칸");
            tf.Added = (x, y, c, d, code) => received.Add((x, y, code));
            tf.Add(1, 2, "눌러도 칸 상태가 바뀌지 않음", "4번 누름", whyCode: "no_change");
            tf.Add(1, 2, "중복 칸", "무시됨", whyCode: "harm");
            tf.Add(2, 3, "손 칸 없음", whyCode: "no_hand");
            tf.Add(3, 4, "범위 누름 해침", "해칠 칸 (3,5)", whyCode: "harm");
            tf.Add(4, 5, "크기 막힘", "사유", whyCode: "size");
            tf.Add(5, 6, "직전 확인 멈춤", "마지막", whyCode: "hold");
            tf.Add(6, 7, "가지 못함", "길 없음", whyCode: "no_reach");
            tf.Add(7, 8, "기본 코드 없음");
            var expectedEvents = new (int x, int y, string code)[]
            {
                (1, 2, "no_change"),
                (2, 3, "no_hand"),
                (3, 4, "harm"),
                (4, 5, "size"),
                (5, 6, "hold"),
                (6, 7, "no_reach"),
                (7, 8, null),
            };
            bool addedOk = received.SequenceEqual(expectedEvents);

            var skRoot = CSharpSyntaxTree.ParseText(farmSkills).GetRoot();
            var skillCalls = new List<(string method, string code)>();
            foreach (var inv in skRoot.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (inv.Expression is MemberAccessExpressionSyntax ma
                    && ma.Expression is IdentifierNameSyntax id
                    && id.Identifier.ValueText == "_fails"
                    && ma.Name.Identifier.ValueText == "Add")
                {
                    string method = inv.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText ?? "";
                    var whyArg = inv.ArgumentList.Arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == "whyCode");
                    string code = whyArg?.Expression is LiteralExpressionSyntax lit && lit.Kind() == SyntaxKind.StringLiteralExpression
                        ? lit.Token.ValueText
                        : null;
                    skillCalls.Add((method, code));
                }
            }
            var expectedSkillCalls = new (string method, string code)[]
            {
                ("GaveUp", "no_change"),
                ("TileMode", "no_hand"),
                ("HoldBack", "harm"),
                ("Size", "size"),
                ("Size", "no_reach"),
                ("Recheck", "hold"),
                ("WalkFail", "no_reach"),
            };
            bool skillMapOk = skillCalls.Count == 7 && skillCalls.SequenceEqual(expectedSkillCalls);

            bool actsWired = !farmActs.Contains("FarmWhyCode")
                && farmActs.Contains("void ActFail(int x, int y, string cause, string detail, string code)")
                && farmActs.Contains("string.IsNullOrEmpty(code) ? \"no_reach\" : code");

            string aiTunnel = ScriptSrc("AITunnel.cs");
            string aiApproach = ScriptSrc("AIApproach.cs");
            string farmScriptCore = ScriptSrc("Core", "AIFarmScript.cs");
            bool removedCapped = !aiTunnel.Contains("out bool capped")
                && !aiApproach.Contains("FirstImmediate")
                && !farmScriptCore.Contains("IsSearchCapReason")
                && !farmFetch.Contains("IsSearchCapReason")
                && !farmSrc.Contains("IsSearchCapReason")
                && !farmSrc.Contains("FirstImmediate")
                && farmSrc.Contains("AIApproach.FirstCached(server, player, stands, out st, out w)");

            Program.Check(addedOk && skillMapOk && actsWired && removedCapped,
                $"FS6-11: TileFailures.Added whyCode ({addedOk}), Skills 7-site map ({skillMapOk}, count={skillCalls.Count}), Acts 0 FarmWhyCode ({actsWired}), removed capped/FirstImmediate/IsSearchCapReason ({removedCapped})");
        }
    }

    // FS7: Destination approach decision rules (direct-named vs non-direct chain, pre-block filter, FarmEndRule stage 1.5, and AST/source pins).
    static void FS7_DestApproachAndStage2Contracts()
    {
        // 1. Direct-named target enters RequestApproach immediately, bypassing non-designated rows, BudgetExhausted, and Excluded rows.
        {
            var st = new FarmScriptState(1);
            st.Leave("farm:other:1,1", 20f, "failed", 10f);
            var rows = new List<FarmRow>
            {
                Row(FarmRole.FieldWalk, "dig:9,9", "dig"),
                Row(FarmRole.Hoe, "farm:other:1,1", "farm"),
            };
            var f = Facts(now: 11f, mode: "hoe");
            f.HasApproachTarget = true;
            f.ApproachDirectNamed = true;
            f.ApproachRole = FarmRole.DesignatedHoeWalk;
            f.ApproachTargetLabel = "지정 일굴 칸 (20,5)";
            f.BudgetExhausted = true;
            var p = st.Decide(rows, f, P);
            Program.Check(p.Kind == FarmPickKind.RequestApproach && p.Rule == "F-지정목적지접근" && p.Tier == "dest-approach",
                $"FS7-1a: direct-named bypasses non-designated/budget/excluded -> kind={p.Kind} rule={p.Rule} tier={p.Tier}");

            // Direct-named still runs direct designated rows before approaching.
            var directRow = Row(FarmRole.Hoe, "farm:hoe:20,5", "farm");
            directRow.IsDesignated = true;
            var pDirect = new FarmScriptState(1).Decide(new List<FarmRow> { Row(FarmRole.FieldWalk, "dig:9,9", "dig"), directRow }, f, P);

            // SeedFetch for direct-named plant: kind=="take" or BagSeedCount==0 runs before approach; walk with BagSeedCount>0 enters approach.
            var fPlantBag = Facts(now: 11f, mode: "plant");
            fPlantBag.SeedsAvail = true;
            fPlantBag.BagSeedCount = 5;
            fPlantBag.HasApproachTarget = true;
            fPlantBag.ApproachDirectNamed = true;
            fPlantBag.ApproachRole = FarmRole.DesignatedTileWalk;
            fPlantBag.ApproachTargetLabel = "기억한 밭 (20,5)";
            var pSeedTake = new FarmScriptState(1).Decide(new List<FarmRow> { Row(FarmRole.SeedFetch, "take:seed", "take", seedRank: 0) }, fPlantBag, P);
            var pSeedWalkHasBag = new FarmScriptState(1).Decide(new List<FarmRow> { Row(FarmRole.SeedFetch, "dig:chest", "dig", seedRank: 0) }, fPlantBag, P);
            var fPlantEmptyBag = Facts(now: 11f, mode: "plant");
            fPlantEmptyBag.SeedsAvail = true;
            fPlantEmptyBag.BagSeedCount = 0;
            fPlantEmptyBag.HasApproachTarget = true;
            fPlantEmptyBag.ApproachDirectNamed = true;
            fPlantEmptyBag.ApproachRole = FarmRole.DesignatedTileWalk;
            fPlantEmptyBag.ApproachTargetLabel = "기억한 밭 (20,5)";
            var pSeedWalkNoBag = new FarmScriptState(1).Decide(new List<FarmRow> { Row(FarmRole.SeedFetch, "dig:chest", "dig", seedRank: 0) }, fPlantEmptyBag, P);

            Program.Check(
                pDirect.Kind == FarmPickKind.Action && pDirect.Rule == "F-일구기"
                && pSeedTake.Kind == FarmPickKind.Action && pSeedTake.Rule == "F-씨앗꺼내기"
                && pSeedWalkHasBag.Kind == FarmPickKind.RequestApproach && pSeedWalkHasBag.Rule == "F-지정목적지접근"
                && pSeedWalkNoBag.Kind == FarmPickKind.Action && pSeedWalkNoBag.Rule == "F-씨앗꺼내기",
                $"FS7-1b: direct-named action/SeedFetch precedence (direct={pDirect.Rule} seedTake={pSeedTake.Rule} walkHasBag={pSeedWalkHasBag.Rule} walkNoBag={pSeedWalkNoBag.Rule})");
        }

        // 2. Non-direct target enters RequestApproach only at the end of the priority chain (never before usable/transient/excluded rows).
        {
            var f = Facts(now: 11f, mode: "");
            f.HasApproachTarget = true;
            f.ApproachDirectNamed = false;
            f.ApproachRole = FarmRole.FieldWalk;
            f.ApproachTargetLabel = "밭 (20,5)";

            var pHasRow = new FarmScriptState(1).Decide(new List<FarmRow> { Row(FarmRole.Harvest, "farm:harvest:1,1") }, f, P);

            var stExcl = new FarmScriptState(1);
            stExcl.Leave("farm:harvest:1,1", 20f, "failed", 10f);
            var pExcl = stExcl.Decide(new List<FarmRow> { Row(FarmRole.Harvest, "farm:harvest:1,1") }, f, P);

            var fBud = Facts(now: 11f, mode: "");
            fBud.HasApproachTarget = true;
            fBud.ApproachDirectNamed = false;
            fBud.BudgetExhausted = true;
            var pBud = new FarmScriptState(1).Decide(new List<FarmRow>(), fBud, P);

            var pEnd = new FarmScriptState(1).Decide(new List<FarmRow>(), f, P);

            Program.Check(
                pHasRow.Kind == FarmPickKind.Action && pHasRow.Rule == "F-수확"
                && pExcl.Kind == FarmPickKind.StandRetry && pExcl.Rule == "F-제외만료대기"
                && pBud.Kind == FarmPickKind.StandRetry && pBud.Rule == "F-잠시대기"
                && pEnd.Kind == FarmPickKind.RequestApproach && pEnd.Rule == "F-목적지접근" && pEnd.Tier == "dest-approach",
                $"FS7-2: non-direct priority chain (row={pHasRow.Rule} excl={pExcl.Rule} bud={pBud.Rule} end={pEnd.Kind}/{pEnd.Rule})");
        }

        // 3. Pre-block filter and GoalDoneNow/RequestSatisfied suppress RequestApproach.
        {
            FarmPick EvalApproach(string mode, bool direct, bool hasHoe, bool hasCan, bool seedsAvail, FarmRole role, string emptyCode = "", bool doneNow = false, bool reqSat = false)
            {
                var f = Facts(now: 10f, mode: mode);
                f.HasHoe = hasHoe;
                f.HasCan = hasCan;
                f.SeedsAvail = seedsAvail;
                f.EmptyCode = emptyCode;
                f.GoalDoneNow = doneNow;
                f.RequestSatisfied = reqSat;
                f.HasApproachTarget = true;
                f.ApproachDirectNamed = direct;
                f.ApproachRole = role;
                f.ApproachTargetLabel = "대상 (10,10)";
                return new FarmScriptState(1).Decide(new List<FarmRow>(), f, P);
            }

            var pHoeNoTool = EvalApproach("hoe", true, false, true, true, FarmRole.DesignatedHoeWalk);
            var pHoeGroundOut = EvalApproach("hoe", false, false, true, true, FarmRole.GroundOutWalk);
            var pWaterNoCan = EvalApproach("water", true, true, false, true, FarmRole.DesignatedTileWalk);
            var pFillNoCan = EvalApproach("fill", false, true, false, true, FarmRole.FillWalk);
            var pPlantNoSeed = EvalApproach("plant", true, true, true, false, FarmRole.DesignatedTileWalk);
            var pNoPlot = EvalApproach("hoe", true, true, true, true, FarmRole.DesignatedHoeWalk, emptyCode: "noplot");
            var pDone = EvalApproach("hoe", true, true, true, true, FarmRole.DesignatedHoeWalk, doneNow: true);
            var pSat = EvalApproach("hoe", false, true, true, true, FarmRole.FieldWalk, reqSat: true);

            Program.Check(
                pHoeNoTool.Kind != FarmPickKind.RequestApproach
                && pHoeGroundOut.Kind == FarmPickKind.RequestApproach
                && pWaterNoCan.Kind != FarmPickKind.RequestApproach
                && pFillNoCan.Kind != FarmPickKind.RequestApproach
                && pPlantNoSeed.Kind != FarmPickKind.RequestApproach
                && pNoPlot.Kind != FarmPickKind.RequestApproach
                && pDone.Kind == FarmPickKind.TriggerCheckDone
                && pSat.Kind == FarmPickKind.TriggerCheckDone,
                $"FS7-3: preBlocked & done/satisfied guard (hoeNoTool={pHoeNoTool.Kind} hoeGround={pHoeGroundOut.Kind} waterNoCan={pWaterNoCan.Kind} fillNoCan={pFillNoCan.Kind} plantNoSeed={pPlantNoSeed.Kind} noplot={pNoPlot.Kind} done={pDone.Kind} sat={pSat.Kind})");
        }

        // 4. FarmEndRule stage 1.5: ApproachBlockedWhy blocks with MoveBlocked=true, appends area progress n/m for FarmAreaStep and work summary for non-area countless steps, while preserving fill+full and specific non-move causes.
        {
            const string approachWhy = "농사 자리 접근: 지정 일굴 칸 (20,5)까지 갈 길을 찾지 못함";

            // (a) Countless, ConfirmedWork>0, NotDone=0, code="0", ApproachBlockedWhy!="" -> Block(Stalled, MoveBlocked=true), NOT Complete.
            var fZeroNotDone = Facts(now: 20f, mode: "hoe");
            fZeroNotDone.IsCountless = true;
            fZeroNotDone.ConfirmedWork = 1;
            fZeroNotDone.NotDoneCount = 0;
            fZeroNotDone.EmptyCode = "0";
            fZeroNotDone.ApproachBlockedWhy = approachWhy;
            var rZero = FarmEndRule.Resolve(fZeroNotDone);

            // (b) Designated area step (Count=0, IsCountless=false, AreaTileCount=12, ConfirmedWork=4, NotDone=0) -> appends range progress 4/12.
            var fAreaStep = Facts(now: 20f, mode: "hoe");
            fAreaStep.Count = 0;
            fAreaStep.IsCountless = false;
            fAreaStep.AreaTileCount = 12;
            fAreaStep.ConfirmedWork = 4;
            fAreaStep.NotDoneCount = 0;
            fAreaStep.ApproachBlockedWhy = approachWhy;
            var rAreaStep = FarmEndRule.Resolve(fAreaStep);

            // (c) Non-area countless step with NotDone>0 -> appends confirmed work summary without range progress wording.
            var fWithNotDone = Facts(now: 20f, mode: "hoe");
            fWithNotDone.IsCountless = true;
            fWithNotDone.ConfirmedWork = 1;
            fWithNotDone.NotDoneCount = 3;
            fWithNotDone.GroundCutCount = 0;
            fWithNotDone.ApproachBlockedWhy = approachWhy;
            var rNotDone = FarmEndRule.Resolve(fWithNotDone);

            // (d) Specific non-move causes (tool/nocan/noseed/noplot/nowater/full/GroundCutCount>0) override ApproachBlockedWhy.
            var fTool = Facts(now: 20f, mode: "hoe");
            fTool.EmptyCode = "tool";
            fTool.EmptyWhy = "괭이 없음";
            fTool.ApproachBlockedWhy = approachWhy;
            var rTool = FarmEndRule.Resolve(fTool);

            var fGround = Facts(now: 20f, mode: "plant");
            fGround.IsCountless = true;
            fGround.ConfirmedWork = 2;
            fGround.NotDoneCount = 1;
            fGround.GroundCutCount = 1;
            fGround.ApproachBlockedWhy = approachWhy;
            var rGround = FarmEndRule.Resolve(fGround);

            var fFillFull = Facts(now: 20f, mode: "fill");
            fFillFull.IsCountless = true;
            fFillFull.EmptyCode = "full";
            fFillFull.ConfirmedWork = 0;
            fFillFull.ApproachBlockedWhy = approachWhy;
            var rFillFull = FarmEndRule.Resolve(fFillFull);

            // (e) Measured RequestSatisfied (Count>0) still wins stage 1 (TriggerCheckDone).
            var fSat = Facts(now: 20f, mode: "hoe");
            fSat.Count = 5;
            fSat.AreaTileCount = 0;
            fSat.RequestSatisfied = true;
            fSat.ApproachBlockedWhy = approachWhy;
            var rSat = FarmEndRule.Resolve(fSat);

            Program.Check(
                rZero.Kind == FarmPickKind.Block && rZero.Rule == "F-접근막힘" && rZero.BlockedKind == StepWhy.Stalled && rZero.MoveBlocked && !rZero.WriteEmptyAct && rZero.BlockedWhy == approachWhy
                && rAreaStep.Kind == FarmPickKind.Block && rAreaStep.Rule == "F-접근막힘" && rAreaStep.BlockedKind == StepWhy.Stalled && rAreaStep.MoveBlocked && !rAreaStep.WriteEmptyAct
                && rAreaStep.BlockedWhy.Contains(approachWhy) && rAreaStep.BlockedWhy.Contains("범위 진행 4/12(남은 8칸)")
                && rNotDone.Kind == FarmPickKind.Block && rNotDone.Rule == "F-접근막힘" && rNotDone.BlockedKind == StepWhy.Stalled && rNotDone.MoveBlocked && !rNotDone.WriteEmptyAct
                && rNotDone.BlockedWhy.Contains(approachWhy) && rNotDone.BlockedWhy.Contains("확인한 작업 1칸(안 된 칸 3칸 남음)") && !rNotDone.BlockedWhy.Contains("범위 진행")
                && rTool.Kind == FarmPickKind.Block && rTool.BlockedKind == StepWhy.NoItem && !rTool.MoveBlocked
                && rGround.Kind == FarmPickKind.CompleteWithAreaVerdict && rGround.BlockedKind == StepWhy.GroundMismatch
                && rFillFull.Kind == FarmPickKind.Complete && rFillFull.Rule == "F-단계끝"
                && rSat.Kind == FarmPickKind.TriggerCheckDone,
                $"FS7-4: FarmEndRule 1.5 (zero={rZero.Kind}/{rZero.Rule}/move={rZero.MoveBlocked}, area={rAreaStep.Kind}/{rAreaStep.BlockedWhy}, notDone={rNotDone.Kind}/{rNotDone.BlockedWhy}, tool={rTool.BlockedKind}, ground={rGround.Kind}/{rGround.BlockedKind}, fillFull={rFillFull.Kind}/{rFillFull.Rule}, sat={rSat.Kind})");
        }

        // 5. AST & source pins for destination approach wiring, unified stand selection, uncapped multi-candidate loops, and deferred loop guards.
        {
            string destApproach = ScriptSrc("AIBrain.DestApproach.cs");
            string goalFeatures = ScriptSrc("AIGoalFeatures.cs");
            string farmBrain = ScriptSrc("AIBrain.FarmScript.cs");
            string stepScriptSrcForOwns = ScriptSrc("AIBrain.StepScript.cs");
            string farmCore = ScriptSrc("Core", "AIFarmScript.cs");
            string aiTunnel = ScriptSrc("AITunnel.cs");
            string aiApproach = ScriptSrc("AIApproach.cs");
            string farmActs = ScriptSrc("AIFarm.Acts.cs");
            string farmSrc = ScriptSrc("AIFarm.cs");
            string farmGf = ScriptSrc("AIFarmGroundFixRun.cs");

            var daRoot = CSharpSyntaxTree.ParseText(destApproach).GetRoot();
            var ensureMethod = daRoot.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .FirstOrDefault(m => m.Identifier.ValueText == "EnsureDestApproachAreas");
            bool destRegPin = destApproach.Contains("static partial void RegisterExtraDestApproachAreas();")
                && destApproach.Contains("static partial void RegisterFarmDestApproachArea();")
                && ensureMethod != null
                && RoslynRules.HasCall(ensureMethod, "RegisterCraftDestApproachArea")
                && RoslynRules.HasCall(ensureMethod, "RegisterFarmDestApproachArea")
                && RoslynRules.HasCall(ensureMethod, "RegisterExtraDestApproachAreas");

            bool ownsCandPin = !goalFeatures.Contains("AIFarm.Candidates(") && !goalFeatures.Contains("FarmScriptOwnsCandidates") && !farmBrain.Contains("FarmScriptOwnsCandidates")
                && !farmSrc.Contains("public static List<AICandidate> Candidates(") && !farmSrc.Contains("ExactCandidate(")
                && farmBrain.Contains("if (b == null || !FarmScriptInCharge) return;")
                && stepScriptSrcForOwns.Contains("InCharge = () => FarmScriptInCharge,");

            var fbRoot = CSharpSyntaxTree.ParseText(farmBrain).GetRoot();
            var farmSrcRoot = CSharpSyntaxTree.ParseText(farmSrc).GetRoot();
            var farmGfRoot = CSharpSyntaxTree.ParseText(farmGf).GetRoot();

            var probeMethod = RoslynRules.FindMethod(fbRoot, "FarmDestApproachProbe");
            var tryMethod = RoslynRules.FindMethod(fbRoot, "TryFarmApproach");
            var loadMethod = RoslynRules.FindMethod(fbRoot, "FarmScriptLoad");
            var endedMethod = RoslynRules.FindMethod(fbRoot, "FarmScriptEnded");
            var pickMethod = RoslynRules.FindMethod(fbRoot, "FarmScriptPick");
            var desigHoeMethod = RoslynRules.FindMethod(fbRoot, "LoadDesignatedHoeWalks");
            var roomOutMethod = RoslynRules.FindMethod(fbRoot, "LoadPlanRoomOutWalks");
            var runClass = fbRoot.DescendantNodes().OfType<ClassDeclarationSyntax>()
                .FirstOrDefault(c => c.Identifier.ValueText == "FarmScriptRun");

            bool byCodePin = probeMethod.ToFullString().Contains("Goal.byCode")
                && tryMethod.ToFullString().Contains("!Goal.byCode");
            bool prepChangedPin = loadMethod.DescendantNodes().OfType<CatchClauseSyntax>()
                .Any(c => c.Declaration?.Type.ToString() == "PreparationChanged"
                    && c.Block.DescendantNodes().OfType<ThrowStatementSyntax>().Any());
            bool progressPin = !endedMethod.ToFullString().Contains("NotifyDestApproachProgress")
                && pickMethod.ToFullString().Contains("NotifyDestApproachProgress(run.ApproachTargetKey)")
                && !farmBrain.Contains("NotifyDestApproachProgress()")
                && !farmBrain.Contains("ApproachWorkPlots")
                && RoslynRules.HasCall(pickMethod, "AIFarm.AreaTileCountForScript");
            bool mapRevPin = tryMethod.ToFullString().Contains("AITravel.MapRev")
                && tryMethod.ToFullString().Contains("ApproachDeferredMapRev");
            bool noRunDirectNamed = runClass != null
                && !runClass.DescendantNodes().OfType<VariableDeclaratorSyntax>().Any(v => v.Identifier.ValueText == "ApproachDirectNamed");

            // Stand reach unification: CanWalkReachStandForScript picks the exact single stand via GroundFixSkill.TryNearestStand or StandFor and checks walkOnly PlanC with no fallback loop.
            var reachMethod = RoslynRules.FindMethod(farmSrcRoot, "CanWalkReachStandForScript");
            var gfStandMethod = RoslynRules.FindMethod(farmGfRoot, "StandFor", "GroundFixSkill");
            bool reachHasRole = reachMethod.ParameterList.Parameters.Any(p => p.Type?.ToString() == "FarmRole");
            bool reachWalkOnlyPlanC = reachMethod.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Any(inv => RoslynRules.MatchesCall(inv, "AIBrain.PlanC")
                    && inv.ArgumentList.Arguments.Any(a => a.NameColon?.Name.Identifier.ValueText == "walkOnly"
                        && a.Expression.Kind() == SyntaxKind.TrueLiteralExpression));
            bool reachNoLoop = !reachMethod.DescendantNodes().OfType<ForStatementSyntax>().Any()
                && !reachMethod.DescendantNodes().OfType<ForEachStatementSyntax>().Any()
                && !reachMethod.DescendantNodes().OfType<WhileStatementSyntax>().Any()
                && !reachMethod.ToFullString().Contains("limit");
            bool standUnifiedPin = reachHasRole
                && RoslynRules.HasCall(reachMethod, "GroundFixSkill.TryNearestStand")
                && RoslynRules.HasCall(reachMethod, "StandFor")
                && reachWalkOnlyPlanC
                && reachNoLoop
                && RoslynRules.HasCall(gfStandMethod, "TryNearestStand");

            // Non-designated multi-candidate roles do not truncate candidate lists before budget exhaustion.
            var fillOrderMethod = RoslynRules.FindMethod(farmSrcRoot, "FillWaterWalkOrder");
            bool fillUsesAllFar = fillOrderMethod.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Any(inv => RoslynRules.MatchesCall(inv, "AIFarmPlotOrder.WaterOrder")
                    && inv.ArgumentList.Arguments.Any(a => RoslynRules.Compact(a.Expression) == "far.Count"))
                && !fillOrderMethod.ToFullString().Contains("FillWalkTries");
            bool uncappedPin = !RoslynRules.Compact(roomOutMethod).Contains("i<6")
                && !RoslynRules.Compact(loadMethod).Contains("fieldTargets.Count<4")
                && fillUsesAllFar;

            // Designated loops break at 3 deferred candidates and record permanent no-route notes only after the deferred branch.
            bool HasDeferBreak(ForStatementSyntax loop) => loop != null
                && loop.DescendantNodes().OfType<IfStatementSyntax>()
                    .Any(ifs => RoslynRules.Compact(ifs.Condition).Contains("++deferredInLoop>=3")
                        && ifs.Statement.DescendantNodesAndSelf().OfType<BreakStatementSyntax>().Any());
            bool HasNoteAfterDeferredContinue(ForStatementSyntax loop, string deferCond, string noteTarget)
            {
                if (loop == null || !(loop.Statement is BlockSyntax block)) return false;
                int deferIdx = -1, noteIdx = -1;
                for (int i = 0; i < block.Statements.Count; i++)
                {
                    var st = block.Statements[i];
                    if (st is IfStatementSyntax ifs
                        && RoslynRules.Compact(ifs.Condition) == deferCond
                        && ifs.Statement.DescendantNodesAndSelf().OfType<ContinueStatementSyntax>().Any())
                    {
                        deferIdx = i;
                        if (RoslynRules.HasCall(ifs.Statement, noteTarget)) return false;
                    }
                    else if (RoslynRules.HasCall(st, noteTarget))
                    {
                        noteIdx = i;
                    }
                }
                return deferIdx >= 0 && noteIdx > deferIdx;
            }
            var hoeLoop = desigHoeMethod.DescendantNodes().OfType<ForStatementSyntax>().FirstOrDefault();
            var fieldLoop = loadMethod.DescendantNodes().OfType<ForStatementSyntax>()
                .FirstOrDefault(l => RoslynRules.Compact(l.Condition).Contains("fieldTargets.Count"));
            var uncheckedLoop = loadMethod.DescendantNodes().OfType<ForStatementSyntax>()
                .FirstOrDefault(l => RoslynRules.Compact(l.Condition).Contains("farUnchecked.Count"));
            var plantOutLoop = loadMethod.DescendantNodes().OfType<ForStatementSyntax>()
                .FirstOrDefault(l => RoslynRules.Compact(l.Condition).Contains("outs.Count"));
            bool deferredLoopsPin = HasDeferBreak(hoeLoop)
                && HasNoteAfterDeferredContinue(hoeLoop, "dhDeferred", "AIFarm.NoteHoeTileNoRoute")
                && HasDeferBreak(fieldLoop)
                && HasDeferBreak(uncheckedLoop)
                && HasNoteAfterDeferredContinue(uncheckedLoop, "uDeferred", "AIFarm.NoteUncheckedNoWay")
                && plantOutLoop != null
                && plantOutLoop.DescendantNodes().OfType<IfStatementSyntax>()
                    .Any(ifs => RoslynRules.Compact(ifs.Condition) == "!poDeferred"
                        && RoslynRules.HasCall(ifs.Statement, "AIFarmSeedFetch.NoteNoWalk"));

            bool cleanupPin = !aiTunnel.Contains("out bool capped")
                && !aiApproach.Contains("FirstImmediate")
                && !farmCore.Contains("IsSearchCapReason")
                && !farmCore.Contains("_excl")
                && !farmActs.Contains("FarmWhyCode")
                && farmSrc.Contains("CanWalkReachStandForScript(")
                && farmSrc.Contains("CollectGoStandsForScript(")
                && noRunDirectNamed;

            Program.Check(destRegPin && ownsCandPin && byCodePin && prepChangedPin && progressPin && mapRevPin
                && standUnifiedPin && uncappedPin && deferredLoopsPin && cleanupPin,
                $"FS7-5: AST/source pins (destReg={destRegPin} ownsCand={ownsCandPin} byCode={byCodePin} prepChanged={prepChangedPin} progress={progressPin} mapRev={mapRevPin} standUnified={standUnifiedPin} uncapped={uncappedPin} deferLoops={deferredLoopsPin} cleanup={cleanupPin})");

            // Checked plots: Load only reads them — the idle plots of the build by FarmWorkTiles, no check note in Load; the
            // notes are made when a farm row starts (FarmScriptOnStarting) and when a farm skill of the step's act ends.
            var startMethod = RoslynRules.FindMethod(fbRoot, "FarmScriptOnStarting");
            var doneMethod = RoslynRules.FindMethod(fbRoot, "FarmScriptNoteDoneTiles");
            string loadText = RoslynRules.Compact(loadMethod);
            bool loadNoNote = !RoslynRules.HasCall(loadMethod, "AIFarm.NotePlotsChecked") && !loadText.Contains("checkedPlots.Note")
                && RoslynRules.HasCall(loadMethod, "FarmWorkTiles") && loadText.Contains("box.InViewIdlePlots=");
            bool notesAtStartEnd = RoslynRules.CountCalls(startMethod, "AIFarm.NotePlotsChecked") == 2
                && RoslynRules.HasCallWithArg(startMethod, "AIFarm.NotePlotsChecked", 4, "box.InViewIdlePlots")
                && doneMethod != null && RoslynRules.HasCall(doneMethod, "AIFarm.NotePlotsChecked") && RoslynRules.HasCall(doneMethod, "FarmWorkTiles")
                && RoslynRules.HasCall(endedMethod, "FarmScriptNoteDoneTiles");
            Program.Check(loadNoNote && notesAtStartEnd,
                $"FS7-6: checked plots — no check note in Load, the idle plots built there by FarmWorkTiles {loadNoNote}; noted at a row's start (idle / walk) and a farm skill's end through FarmWorkTiles {notesAtStartEnd}");

            // FS7-7: RunningUnownedTravel does not deadlock RequestApproach or terminal end in F-잠시대기, while owned running / transient flags still wait and usable rows still win.
            {
                var st = new FarmScriptState(42);
                var p = FarmScriptParams.Default;

                var fWalk = new FarmScriptFacts
                {
                    Now = 10f, Hp = 100, MaxHp = 100, Hunger = 80, StepKey = "farm:1:::0",
                    HasHoe = true, Want = 4,
                    Running = true, RunningUnownedTravel = true, RunningKey = "travel",
                    HasApproachTarget = true, ApproachTargetLabel = "기지 밭 자리 (0,0)",
                };
                var walkRows = new List<FarmRow>
                {
                    new FarmRow { Kind = "dig", Key = "dig:10,0", ExKey = "dig:10,0", Role = FarmRole.BaseHomeWalk },
                };
                var dPick = st.Decide(walkRows, fWalk, p);

                var st2 = new FarmScriptState(43);
                var fReenter = new FarmScriptFacts
                {
                    Now = 10f, Hp = 100, MaxHp = 100, Hunger = 80, StepKey = "farm:2:::0",
                    Running = true, RunningUnownedTravel = true, RunningKey = "travel",
                    HasApproachTarget = true, ApproachDirectNamed = false, ApproachTargetLabel = "기지 밭 자리 (0,0)",
                };
                var dReenter = st2.Decide(new List<FarmRow>(), fReenter, p);

                var st3 = new FarmScriptState(44);
                var fDirect = new FarmScriptFacts
                {
                    Now = 10f, Hp = 100, MaxHp = 100, Hunger = 80, StepKey = "farm:3:hoe::0", Mode = "hoe", HasHoe = true,
                    Running = true, RunningUnownedTravel = true, RunningKey = "travel",
                    HasApproachTarget = true, ApproachDirectNamed = true, ApproachTargetLabel = "지정 일굴 칸 (8,0)",
                };
                var dDirect = st3.Decide(new List<FarmRow>(), fDirect, p);

                var st4 = new FarmScriptState(45);
                var fOwned = new FarmScriptFacts
                {
                    Now = 10f, Hp = 100, MaxHp = 100, Hunger = 80, StepKey = "farm:4:::0",
                    Running = true, RunningUnownedTravel = false, RunningKey = "farm:hoe:1,1",
                    HasApproachTarget = true, ApproachDirectNamed = false, ApproachTargetLabel = "기지 밭 자리 (0,0)",
                };
                var dOwned = st4.Decide(new List<FarmRow>(), fOwned, p);

                var st5 = new FarmScriptState(46);
                var fMin = new FarmScriptFacts
                {
                    Now = 10f, Hp = 100, MaxHp = 100, Hunger = 80, StepKey = "farm:5:::0",
                    Running = true, RunningUnownedTravel = true, RunningKey = "travel", MinimalBuild = true,
                    HasApproachTarget = true, ApproachDirectNamed = false, ApproachTargetLabel = "기지 밭 자리 (0,0)",
                };
                var dMin = st5.Decide(new List<FarmRow>(), fMin, p);

                var st6 = new FarmScriptState(47);
                var fEnd = new FarmScriptFacts
                {
                    Now = 10f, Hp = 100, MaxHp = 100, Hunger = 80, StepKey = "farm:6:::0",
                    Running = true, RunningUnownedTravel = true, RunningKey = "travel",
                    HasApproachTarget = false, GoalDoneNow = true, GoalDoneFact = FarmGoalDoneFact.Empty,
                };
                var dEnd = st6.Decide(new List<FarmRow>(), fEnd, p);

                Program.Check(dPick.Kind == FarmPickKind.Action && dPick.Index == 0
                    && dReenter.Kind == FarmPickKind.RequestApproach && dReenter.Rule == "F-목적지접근"
                    && dDirect.Kind == FarmPickKind.RequestApproach && dDirect.Rule == "F-지정목적지접근"
                    && dOwned.Kind == FarmPickKind.StandRetry && dOwned.Rule == "F-잠시대기"
                    && dMin.Kind == FarmPickKind.StandRetry && dMin.Rule == "F-잠시대기"
                    && dEnd.Kind == FarmPickKind.TriggerCheckDone,
                    $"FS7-7: RunningUnownedTravel matrix (pick={dPick.Kind}, reenter={dReenter.Kind}/{dReenter.Rule}, direct={dDirect.Kind}/{dDirect.Rule}, owned={dOwned.Kind}, min={dMin.Kind}, end={dEnd.Kind})");
            }

            // 8. Duplicate candidate key in FarmScriptLoad (e.g. generic break:<entity> progress=false colliding with WildSeed progress=true)
            // must promote existing.progress so RefineForGoal keeps the farm row instead of dropping it and triggering FilteredAllFarmRows stall.
            {
                var farmGoal = new FieldGoal { kind = GoalKind.Farm, item = "" };
                var cNoProgress = AIFieldChoices.Describe("break", "break:42", false, false, null, null, "HeartBerryPlant", progress: false, hungerFood: false, _ => false);
                var cPromoted = AIFieldChoices.Describe("break", "break:42", false, false, null, null, "HeartBerryPlant", progress: true, hungerFood: false, _ => false);
                string dropNoProg = AIFieldChoices.Refine(new List<FieldChoice> { cNoProgress }, farmGoal);
                string dropPromoted = AIFieldChoices.Refine(new List<FieldChoice> { cPromoted }, farmGoal);

                string farmScriptSrc = System.IO.File.ReadAllText(System.IO.Path.Combine(
                    System.AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts", "AIBrain.FarmScript.cs"));
                bool promotesProgress = farmScriptSrc.Contains("existingByKey.TryGetValue(c.key, out var existing)")
                    && farmScriptSrc.Contains("if (c.progress) existing.progress = true;");

                Program.Check(cNoProgress.removed && dropNoProg.Contains("break")
                    && !cPromoted.removed && string.IsNullOrEmpty(dropPromoted)
                    && promotesProgress,
                    $"FS7-8: WildSeed duplicate key progress promotion prevents RefineForGoal drop/FilteredAllFarmRows stall (noProgDrop='{dropNoProg}', promotedDrop='{dropPromoted}', wiring={promotesProgress})");
            }

            // 9. FARM2-C1: PeerClaimedDeferred avoids false F-막힘 when a peer holds the sole remaining farm work in auto-farm,
            // still allows other usable rows immediately, and suppresses unnecessary SeedFetch when all plant tiles are peer-claimed.
            {
                var p = FarmScriptParams.Default;
                var stWait = new FarmScriptState(48);
                var fDeferred = new FarmScriptFacts
                {
                    Now = 10f, Hp = 100, MaxHp = 100, Hunger = 80, StepKey = "farm:9:::0",
                    Mode = "", PeerClaimedDeferred = true, GoalDoneNow = false,
                };
                var dWait = stWait.Decide(new List<FarmRow>(), fDeferred, p);

                var stOther = new FarmScriptState(49);
                var waterRows = new List<FarmRow>
                {
                    new FarmRow { Kind = "farm", Key = "farm:water:1,1", ExKey = "farm:water:1,1", Role = FarmRole.Water },
                };
                var dWater = stOther.Decide(waterRows, fDeferred, p);

                // When all empty plots are peer-claimed, eligibleBySeed is 0 for both bag and chest seeds -> Rank emits 0 (no SeedFetch).
                var bag = new List<FarmBagSeed> { new FarmBagSeed { Seed = "HeartBerrySeed", Slot = 0, Count = 4 } };
                var chest = new List<FarmChestSeed>
                {
                    new FarmChestSeed { Seed = "HeartBerrySeed", Count = 8, ChestX = 2, ChestY = -12 },
                    new FarmChestSeed { Seed = "BombPepperSeed", Count = 8, ChestX = 2, ChestY = -12 },
                };
                var eligZero = new Dictionary<string, int>(StringComparer.Ordinal) { ["HeartBerrySeed"] = 0, ["BombPepperSeed"] = 0 };
                var rankedEmpty = FarmSeedSelect.Rank("", farmPlanExists: true, planActive: true, new[] { "HeartBerrySeed", "BombPepperSeed" }, bag, 4, chest, OwnTiles(eligZero));

                string farmScriptSrc = System.IO.File.ReadAllText(System.IO.Path.Combine(
                    System.AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts", "AIBrain.FarmScript.cs"));
                string farmSkillsSrc = System.IO.File.ReadAllText(System.IO.Path.Combine(
                    System.AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts", "AIFarm.Skills.cs"));
                bool wired = farmScriptSrc.Contains("PeerClaimedDeferred = box?.PeerClaimedDeferred ?? false")
                    && RoslynRules.HasCall(RoslynRules.FindMethod(RoslynRules.Parse("AIBrain.FarmScript.cs"), "FarmScriptLoad"), "AIFarm.EligibleTilesForSeed")
                    && farmScriptSrc.Contains("if (string.IsNullOrEmpty(mode) && box.HasHoe && !peerAll && snap.Want > 0)")
                    && farmSkillsSrc.Contains("logKind == \"fixed-start\" ? \", re-aiming\" : \", size planned again\"");

                Program.Check(dWait.Kind == FarmPickKind.StandRetry && dWait.Rule == "F-잠시대기" && dWait.Why.Contains("다른 동료가 남은 밭 칸을 처리 중")
                    && dWater.Kind == FarmPickKind.Action && dWater.Index == 0
                    && rankedEmpty.Count == 0
                    && wired,
                    $"FS7-9: FARM2-C1 PeerClaimedDeferred wait={dWait.Kind}/{dWait.Rule}, otherWork={dWater.Kind}, rankedEmpty={rankedEmpty.Count}, wired={wired}");
            }
        }
    }

    // FS8: mode == "water" watering can auto-fill (Fill / FillWalk) + generic TransientBlockedDeferred wait & stall detail.
    static void FS8_WaterModeAutoFillAndTransientBlocker()
    {
        // 1. mode == "water" with empty can (0/100) and remaining work picks Fill when visible water exists.
        {
            var f = Facts(now: 10f, mode: "water");
            f.HasCan = true;
            f.CanWater = 0;
            f.CanWantsWater = true;
            f.HasWaterWorkLeft = true;
            f.DryCount = 3;
            var rows = new List<FarmRow>
            {
                Row(FarmRole.FieldWalk, "field_walk", kind: "dig"),
                Row(FarmRole.FillWalk, "fill_walk", kind: "dig"),
                Row(FarmRole.Fill, "fill"),
            };
            var p = new FarmScriptState(101).Decide(rows, f, P);
            Program.Check(p.Kind == FarmPickKind.Action && PickKey(rows, p) == "fill" && p.Rule == "F-물채우기",
                $"FS8-1: mode=water empty can picks Fill first: {p.Kind}/{p.Rule}/{PickKey(rows, p)}");
        }

        // 2. mode == "water" with empty can and no visible water picks FillWalk over FieldWalk.
        {
            var f = Facts(now: 10f, mode: "water");
            f.HasCan = true;
            f.CanWater = 0;
            f.CanWantsWater = true;
            f.HasWaterWorkLeft = true;
            f.WaterKnownCount = 64;
            var rows = new List<FarmRow>
            {
                Row(FarmRole.FieldWalk, "field_walk", kind: "dig"),
                Row(FarmRole.FillWalk, "fill_walk", kind: "dig"),
            };
            var p = new FarmScriptState(102).Decide(rows, f, P);
            Program.Check(p.Kind == FarmPickKind.Action && PickKey(rows, p) == "fill_walk" && p.Rule == "F-물칸이동",
                $"FS8-2: mode=water empty can picks FillWalk when no visible water: {p.Kind}/{p.Rule}/{PickKey(rows, p)}");
        }

        // 3. mode == "water" with enough water (>= WaterPerUse) does NOT fill even if CanWantsWater is true.
        {
            var f = Facts(now: 10f, mode: "water");
            f.HasCan = true;
            f.CanWater = P.WaterPerUse;
            f.CanWantsWater = true;
            f.HasWaterWorkLeft = true;
            var rows = new List<FarmRow>
            {
                Row(FarmRole.Fill, "fill"),
                Row(FarmRole.FillWalk, "fill_walk", kind: "dig"),
                Row(FarmRole.FieldWalk, "field_walk", kind: "dig"),
            };
            var p = new FarmScriptState(103).Decide(rows, f, P);
            Program.Check(p.Kind == FarmPickKind.Action && PickKey(rows, p) == "field_walk",
                $"FS8-3: mode=water with usable water skips Fill/FillWalk: {p.Kind}/{p.Rule}/{PickKey(rows, p)}");
        }

        // 4a. mode == "water" already GoalDoneNow with empty can completes instead of refilling.
        {
            var f = Facts(now: 10f, mode: "water");
            f.HasCan = true;
            f.CanWater = 0;
            f.CanWantsWater = true;
            f.HasWaterWorkLeft = true;
            f.GoalDoneNow = true;
            var rows = new List<FarmRow>
            {
                Row(FarmRole.Fill, "fill"),
                Row(FarmRole.FillWalk, "fill_walk", kind: "dig"),
            };
            var p = new FarmScriptState(104).Decide(rows, f, P);
            Program.Check(p.Kind == FarmPickKind.TriggerCheckDone && p.Rule == "F-완료확인",
                $"FS8-4a: mode=water GoalDoneNow completes without refilling: {p.Kind}/{p.Rule}");
        }

        // 4b. FA-C2: countless mode == "water" right after watering the last dry tile (0/100, HasWaterWorkLeft == false) finishes without refilling.
        {
            var f = Facts(now: 10f, mode: "water");
            f.HasCan = true;
            f.CanWater = 0;
            f.CanWantsWater = true;
            f.HasWaterWorkLeft = false;
            f.IsCountless = true;
            f.GoalDoneNow = false;
            f.EmptyCode = "0";
            f.ConfirmedWork = 1;
            var rows = new List<FarmRow>
            {
                Row(FarmRole.Fill, "fill"),
                Row(FarmRole.FillWalk, "fill_walk", kind: "dig"),
            };
            var p = new FarmScriptState(108).Decide(rows, f, P);
            Program.Check(p.Kind == FarmPickKind.Complete,
                $"FS8-4b: mode=water with HasWaterWorkLeft=false finishes without refilling: {p.Kind}/{p.Rule}");
        }

        // 5a. mode == "water" with DirectNamed approach target and empty can runs Fill/FillWalk as direct prep.
        {
            var f = Facts(now: 10f, mode: "water");
            f.HasCan = true;
            f.CanWater = 0;
            f.CanWantsWater = true;
            f.HasWaterWorkLeft = true;
            f.HasApproachTarget = true;
            f.ApproachDirectNamed = true;
            var rows = new List<FarmRow>
            {
                Row(FarmRole.FillWalk, "fill_walk", kind: "dig"),
            };
            var p = new FarmScriptState(105).Decide(rows, f, P);
            Program.Check(p.Kind == FarmPickKind.Action && PickKey(rows, p) == "fill_walk",
                $"FS8-5a: mode=water DirectNamed empty can runs FillWalk prep: {p.Kind}/{p.Rule}/{PickKey(rows, p)}");
        }

        // 5b. FA-C3: mode == "water" with empty can + EmptyCode=="tool" + FillWalk approach target enters RequestApproachPick (not preBlocked).
        {
            var f = Facts(now: 10f, mode: "water");
            f.HasCan = true;
            f.CanWater = 0;
            f.CanWantsWater = true;
            f.HasWaterWorkLeft = true;
            f.EmptyCode = "tool";
            f.HasApproachTarget = true;
            f.ApproachRole = FarmRole.FillWalk;
            f.ApproachTargetLabel = "기억한 물";
            var p = new FarmScriptState(109).Decide(new List<FarmRow>(), f, P);
            Program.Check(p.Kind == FarmPickKind.RequestApproach && p.Rule == "F-목적지접근",
                $"FS8-5b: mode=water EmptyCode=tool with FillWalk approach enters RequestApproach: {p.Kind}/{p.Rule}");
        }

        // 5c. FA-C4: where=tile:x,y out-of-view arrival at water with DesignatedTileWalk + Fill both present picks Fill before DesignatedTileWalk.
        {
            var f = Facts(now: 10f, mode: "water");
            f.HasCan = true;
            f.CanWater = 0;
            f.CanWantsWater = true;
            f.HasWaterWorkLeft = true;
            f.IsDesignated = true;
            var rows = new List<FarmRow>
            {
                Row(FarmRole.DesignatedTileWalk, "dest_walk", kind: "dig"),
                Row(FarmRole.Fill, "fill"),
            };
            var p = new FarmScriptState(110).Decide(rows, f, P);
            Program.Check(p.Kind == FarmPickKind.Action && PickKey(rows, p) == "fill" && p.Rule == "F-물채우기",
                $"FS8-5c: mode=water empty can prefers Fill over DesignatedTileWalk to avoid ping-pong: {p.Kind}/{p.Rule}/{PickKey(rows, p)}");
        }

        // 6. TransientBlockedDeferred waits with F-점유대기, runs other usable work immediately, and reports blocker on stall cap.
        {
            var st = new FarmScriptState(106);
            var f = Facts(now: 10f, mode: "plant");
            f.TransientBlockedDeferred = true;
            f.TransientBlockedWhy = "Cow이(가) (1,-8) 칸 점유 중";
            f.HeldCount = 0;

            // Other usable work runs immediately instead of waiting.
            var otherRows = new List<FarmRow> { Row(FarmRole.Plant, "plant:2,-8") };
            var dOther = st.Decide(otherRows, f, P);
            Program.Check(dOther.Kind == FarmPickKind.Action && dOther.Index == 0,
                $"FS8-6a: usable work runs before transient wait: {dOther.Kind}");

            // When only transient-blocked tiles remain, StandRetry with F-점유대기 up to MaxStandRetries, then StallBlock with blocker detail.
            var stWait = new FarmScriptState(107);
            FarmPick firstWait = null;
            FarmPick capped = null;
            for (int i = 0; i <= P.MaxStandRetries; i++)
            {
                f.Now = 10f + i * P.RetrySeconds;
                var d = stWait.Decide(new List<FarmRow>(), f, P);
                if (i == 0) firstWait = d;
                if (i == P.MaxStandRetries) capped = d;
            }
            Program.Check(
                firstWait != null && firstWait.Kind == FarmPickKind.StandRetry && firstWait.Rule == "F-점유대기" && firstWait.Why.Contains("Cow")
                && capped != null && capped.Kind == FarmPickKind.Block && capped.Rule == "F-무진척막힘" && capped.BlockedWhy.Contains("Cow"),
                $"FS8-6b: transient wait first={firstWait?.Kind}/{firstWait?.Rule}, capped={capped?.Kind}/{capped?.Rule} ('{capped?.BlockedWhy}')");
        }

        // 7. Source wiring check: FillSubReq detaches goal attribution, water fill is gated by HasWaterWorkLeft, and AIFarm.Skills uses AITileBlocker + group key.
        {
            string farmScriptSrc = System.IO.File.ReadAllText(System.IO.Path.Combine(
                System.AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts", "AIBrain.FarmScript.cs"));
            string farmSkillsSrc = System.IO.File.ReadAllText(System.IO.Path.Combine(
                System.AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts", "AIFarm.Skills.cs"));
            Program.Check(
                farmScriptSrc.Contains("FillSubReq(request, detachGoal: mode == \"water\")")
                && farmScriptSrc.Contains("q.MatchesGoal = false;")
                && farmScriptSrc.Contains("box.HasWaterWorkLeft = hasWork;")
                && farmScriptSrc.Contains("TransientBlockedDeferred = box?.TransientBlockedDeferred ?? false")
                && farmSkillsSrc.Contains("AITileBlocker.InspectTile(")
                && farmSkillsSrc.Contains("key: \"눌러도 칸 상태가 바뀌지 않음\""),
                "FS8-7: AIBrain.FarmScript and AIFarm.Skills wiring verified");
        }
    }
}
