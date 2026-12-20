// BASEPLANTOOLS: M0 + M1a deterministic regression suite covering C# Core rules,
// electrical power BFS, D1-A flexible protection, R* step fix, 2-line ruler, real vs planned TenTiles,
// 20-chest overflow/tie/unopened, 5x5 sprinkler + NearRail fix, 64+ out-of-window + DoorWait preservation,
// AIBasePlanTools (find_sites, inspect_region, simulate_plan, inspect_base, commit), and BasePlanTool CLI.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

public static class BasePlanToolsTests
{
    public static void Run()
    {
        R01_FirstDesignNoDig();
        R02_RoomRectStepDistanceFix();
        R03_UnifiedWalkable();
        R04_TwoLineCoordinateRuler();
        R05_PowerRoleAndRowKinds();
        R06_SlotSignalUnderscoreAndUnifiedStands();
        R07_DedicatedSlotProtection();
        R08_D1AFlexiblePowerProtection();
        R09_ExactElectricalPowerBfs();
        R10_GeneratorTClusterVsLoweredCross();
        R11_RealVsPlannedTenTiles();
        R12_TwentyChestOverflowTieAndUnopened();
        R13_FarmNearRailConsistency();
        R14_SprinklerCenterAndBareAisle();
        R15_OutOfWindowAndDoorWaitPreservation();
        R16_InputHashIgnoresVolatileChestCounts();
        R17_IslandAndExtensionRowDiscovery();
        R18_InspectRegionClampAndOutOfWindow();
        R19_SimulatePlanReadOnlyAndScorecard();
        R20_CommitSingleSlotAndInvalidationAndBatchCap();
        R21_AutomationFactsNoHardLockAndCliRoundTrip();
        R22_BoundaryWallsDoorsAndFindSites();
        R23_FullMovesAndMisfitPrioritization();
        R24_StrictCommittableChecklist();
        R25_CropAndFarmConstruction();
        R26_AccessToExistingFacilitiesAndDoors();
        R27_ExcavationAndUnknownGround();
        R28_ReplayExpansionCandidates();
        R29_ExplicitSlotDemand();
        R30_ExistingPowerAndNewGenerators();
        R31_StockLinksByUse();
        R32_RequiredItemMustFit();
        R33_CompareExpansionSpace();
        R34_ElectricToPlaceStationRowFallback();
        R35_PowerSourceAndNormalDistanceMisfitZero();
        R36_ExtremeCoordOverflowAndMovedEmptyChestTenTiles();
        R37_CoreStepsSeedWalkAndPowerSitesDeterminism();
    }

    static string Ans(string rows, string craft = "[[-9,2,-2,7]]", string store = "[[2,2,9,7]]", string digs = "[]", string farm = "[[-9,-7,9,-3]]", string path = "[[-10,0,10,1],[0,-2,0,8]]") =>
        "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":" + craft + "},{\"id\":\"store\",\"kind\":\"store\",\"rects\":" + store + "},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":" + farm + "}," +
        "{\"id\":\"path1\",\"kind\":\"path\",\"rects\":" + path + "}],\"rows\":" + rows + ",\"slots\":[],\"digs\":" + digs + ",\"keep\":false,\"why\":\"t\"}";

    static string Boundary(string draft, string walls = "[]", string doors = "[]") =>
        draft.TrimEnd('}') + ",\"walls\":" + walls + ",\"doors\":" + doors + "}";

    static ToolBatchResult Submit(BasePlanContext ctx, string draft) =>
        AIBasePlanTools.ExecuteBatch(ctx, new BasePlanToolSession(), draft);

    static void Verify(bool ok, string expected, string observed) =>
        Program.Check(ok, ok ? expected : expected + "\n  Observed " + observed);

    static void R01_FirstDesignNoDig()
    {
        var inp = BasePlanMapTests.Room();
        inp.ForMainBase = true;
        inp.DigFacts = BasePlanMapTests.Ready();
        inp.FirstDesign = AIBasePlanFlow.FirstDesign(inp);
        var g = AIBasePlanMap.Build(inp);
        AIBasePlanMap.PromptForArm(g, "combined", out string prefix, out string turn);
        var v = AIBasePlanRules.Check(g, Ans("[]", digs: "[{\"for\":\"craft\",\"rects\":[[11,-2,12,2]]}]"));
        var ctx = new BasePlanContext(g);
        string exp = AIBasePlanTools.FindSites(ctx, new Dictionary<string, object> { ["kind"] = "expand" });
        var blocked = Submit(ctx, "{\"tool\":\"find_sites\",\"args\":{\"kind\":\"expand\"}}");
        Verify(inp.FirstDesign && v.DigTiles == 0 && !prefix.Contains("[도구 사용 형식]") && turn.Contains("최종 기지 설계") && exp.Contains("굴착 후보 없음")
               && blocked.Status == "invalid" && blocked.CallsExecuted == 0 && blocked.Error.Contains("첫 설계"),
            "R01 first design drops digs, exposes no tool loop and rejects a direct tool call",
            $"digs={v.DigTiles}, calls={blocked.CallsExecuted}, status={blocked.Status}, error={blocked.Error}, expand={exp}");
    }

    static void R02_RoomRectStepDistanceFix()
    {
        // Narrow 1-tile corridor from (0,0) east to x=15, opening into a large chamber x=16..24, y=-4..4.
        // The largest rectangle lies inside x=16..24 (steps >= 16), NOT at the corridor entrance (step 0).
        var a = AreaInput.Blank("r02", 0, 0, 30);
        BasePlanMapTests.Fill(a, -30, -30, 30, 30, '#', "Dirt");
        BasePlanMapTests.Fill(a, -1, -1, 1, 1, '.');
        BasePlanMapTests.Fill(a, 1, 0, 16, 0, '.');
        BasePlanMapTests.Fill(a, 16, -4, 24, 4, '.');
        a.hasCore = false;
        var range = new HashSet<(int x, int y)>();
        for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) range.Add((x, y));
        for (int x = 1; x <= 16; x++) range.Add((x, 0));
        for (int x = 16; x <= 24; x++) for (int y = -4; y <= 4; y++) range.Add((x, y));
        var inp = new BasePlanInput { Area = a, Range = range, DigFacts = BasePlanMapTests.Ready() };
        var g = AIBasePlanMap.Build(inp);
        var sp = AIBasePlanSpace.Read(g);
        var r1 = sp.Rooms.FirstOrDefault();
        Program.Check(r1 != null && r1.X0 == 16 && r1.X1 == 24 && r1.Steps >= 16,
            $"R02 R* step fix: eastern chamber rect [{r1?.X0}..{r1?.X1}] reports steps inside rect ({r1?.Steps}) instead of component entrance 0");
    }

    static void R03_UnifiedWalkable()
    {
        var inp = BasePlanMapTests.Room();
        BasePlanMapTests.Obj(inp.Area, "WoodDoor", "door", 3, 0);
        BasePlanMapTests.Obj(inp.Area, "Torch", "light", 4, 0);
        BasePlanMapTests.Obj(inp.Area, "WayPoint", "object", 5, 0);
        BasePlanMapTests.Obj(inp.Area, "UndergroundElectricityGenerator", "station", 6, 0);
        inp.WalkablePowerTiles.Add((6, 0));
        inp.Wires.Add((7, 0));
        BasePlanMapTests.Obj(inp.Area, "WoodenChest", "chest", 8, 0);
        var g = AIBasePlanMap.Build(inp);
        var fill = new AIBasePlanRules.Filler(g, g.Sym);
        bool allPass = g.Walkable(3, 0) && g.Walkable(4, 0) && g.Walkable(5, 0) && g.Walkable(6, 0) && g.Walkable(7, 0) && !g.Walkable(8, 0);
        bool spaceSync = AIBasePlanSpace.Walkable(g, 3, 0) && AIBasePlanSpace.Walkable(g, 4, 0) && AIBasePlanSpace.Walkable(g, 5, 0)
                      && AIBasePlanSpace.Walkable(g, 6, 0) && AIBasePlanSpace.Walkable(g, 7, 0) && !AIBasePlanSpace.Walkable(g, 8, 0);
        bool fillerSync = fill.Walkable(g.Idx(3, 0)) && fill.Walkable(g.Idx(4, 0)) && fill.Walkable(g.Idx(5, 0))
                       && fill.Walkable(g.Idx(6, 0)) && fill.Walkable(g.Idx(7, 0)) && !fill.Walkable(g.Idx(8, 0));
        Program.Check(allPass && spaceSync && fillerSync,
            "R03 unified Walkable: BasePlanGrid, AIBasePlanSpace, and Filler agree on doors, lights, WayPoint, lowered generator, wires, and blocking chests");
    }

    static void R04_TwoLineCoordinateRuler()
    {
        var inp = BasePlanMapTests.Room();
        var g = AIBasePlanMap.Build(inp);
        string one = AIBasePlanMap.Rows(g, (-2, 7, 2, 7));
        string two = AIBasePlanMap.RowsTwoLine(g, (-12, 7, 12, 7));
        var lines = two.Split('\n');
        // x=-12..-10 -> '1', -9..-1 -> '-', 0..9 -> ' ', 10..12 -> '1'
        string wantTens = "      111---------          111";
        string wantOnes = "      2109876543210123456789012";
        Program.Check(one == "      21012\n    7 .....\n" && lines.Length >= 3 && lines[0] == wantTens && lines[1] == wantOnes,
            $"R04 2-line x ruler: 1-line Rows unchanged; 2-line RowsTwoLine emits exact tens/sign and ones lines");
    }

    static void R05_PowerRoleAndRowKinds()
    {
        bool roles = AIFacilityRules.PowerRoleOf(false, true, false) == PowerRole.Unknown
                  && AIFacilityRules.PowerRoleOf(true, true, false) == PowerRole.Source
                  && AIFacilityRules.PowerRoleOf(true, false, true) == PowerRole.Consumer
                  && AIFacilityRules.PowerRoleOf(true, false, false) == PowerRole.None;
        bool rowKinds = AIFacilityRules.RowKindFor(false, false, true, false, false, false) == "power_src"
                     && AIFacilityRules.RowKindFor(false, false, false, true, true, false) == "power_use"
                     && AIFacilityRules.RowKindFor(false, false, false, false, false, true) == "make"
                     && AIBasePlanRules.RowKindByName("ElectronicsTable") == "make"
                     && AIBasePlanRules.RowKindByName("AutomationTable") == "make"
                     && AIBasePlanRules.RowKindByName("ElectricityGenerator") == "power_src"
                     && AIBasePlanRules.RowKindByName("UndergroundElectricityGenerator") == "power_src"
                     && AIBasePlanRules.RowKindByName("TableSaw") == "power_use"
                     && AIBasePlanRules.RowKindByName("RobotArm") == "power_use";
        var inp = BasePlanMapTests.Room();
        var v = AIBasePlanRules.Check(AIBasePlanMap.Build(inp), Ans(
            "[{\"zone\":\"craft\",\"kind\":\"power_src\",\"from\":[-6,7],\"to\":[-6,7],\"front\":\"S\"}," +
            "{\"zone\":\"craft\",\"kind\":\"power_use\",\"from\":[-5,7],\"to\":[-4,7],\"front\":\"S\"}," +
            "{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[2,7],\"to\":[4,7],\"front\":\"S\"}]"));
        Program.Check(roles && rowKinds && v.Result == BasePlanVerdict.Kind.Accept && v.Cuts.Count == 0
                      && v.Slots.Exists(s => s.Use == "power_src") && v.Slots.Count(s => s.Use == "power_use") == 2,
            "R05 PowerRole & RowKinds: power_src/power_use valid in craft zone; ElectronicsTable/AutomationTable -> make");
    }

    static void R06_SlotSignalUnderscoreAndUnifiedStands()
    {
        var pUse = AIBasePlanRules.SlotSignal("slot:power_use1x1");
        var pSrc = AIBasePlanRules.SlotSignal("slot:power_src1x1");
        var st = AIBasePlanRules.SlotSignal("slot:station1x1");
        var slots = new List<BasePlanSlot>
        {
            new BasePlanSlot { Id = "p1", Zone = "craft", Item = "station", Use = "power_src", X = -5, Y = 5, W = 1, H = 1, State = BasePlanSlot.Free },
        };
        // A free power_src slot MUST satisfy slot:power_src1x1 (Stands=false), MUST NOT satisfy slot:station1x1 (Stands=true) or slot:power_use1x1 (Stands=true).
        bool standsSrc = PlanDefers.Stands(slots, "slot:power_src1x1", null) == false;
        bool standsStation = PlanDefers.Stands(slots, "slot:station1x1", null) == true;
        bool standsUse = PlanDefers.Stands(slots, "slot:power_use1x1", null) == true;
        bool usableSync = AIBasePlanSlots.HasUsableSlot(slots, "ElectricityGenerator", 1, 1, "power_src")
                       && !AIBasePlanSlots.HasUsableSlot(slots, "WoodenWorkBench", 1, 1, "make")
                       && !AIBasePlanSlots.HasUsableSlot(slots, "TableSaw", 1, 1, "power_use");
        Program.Check(pUse == (true, "power_use", 1, 1, "craft") && pSrc == (true, "power_src", 1, 1, "craft") && st == (true, "station", 1, 1, "craft")
                      && standsSrc && standsStation && standsUse && usableSync,
            "R06 SlotSignal underscore + unified Stands/HasUsableSlot: power_src slot satisfies power_src only, never station/make/power_use");
    }

    static void R07_DedicatedSlotProtection()
    {
        var slots = new List<BasePlanSlot>
        {
            new BasePlanSlot { Id = "ps", Zone = "craft", Item = "station", Use = "power_src", X = 0, Y = 5, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "pu", Zone = "craft", Item = "station", Use = "power_use", X = 1, Y = 5, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "sm", Zone = "craft", Item = "station", Use = "smelt", X = 2, Y = 5, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "ck", Zone = "craft", Item = "station", Use = "cook", X = 3, Y = 5, W = 1, H = 1, State = BasePlanSlot.Free },
        };
        var reserved = new SlotMatchOptions { ReservedUses = new HashSet<string> { "smelt", "cook", "make" } };
        var wbNone = AIBasePlanSlots.Ordered(slots, "ElectronicsTable", 1, 1, "A", 0, null, use: "make", match: reserved);
        var furOk = AIBasePlanSlots.Ordered(slots, "Furnace", 1, 1, "A", 0, null, use: "smelt", match: reserved);
        var potOk = AIBasePlanSlots.Ordered(slots, "CookingPot", 1, 1, "A", 0, null, use: "cook", match: reserved);
        // Without reserved smelt/cook, non-electric still NEVER steals power_src or power_use
        var wbUnreserved = AIBasePlanSlots.Ordered(slots, "WoodenWorkBench", 1, 1, "A", 0, null, use: "make");
        Program.Check(wbNone.Count == 0 && furOk.Count == 1 && furOk[0].Id == "sm" && potOk.Count == 1 && potOk[0].Id == "ck"
                      && !wbUnreserved.Exists(s => s.Id == "ps" || s.Id == "pu"),
            "R07 dedicated protection: non-electric never steals power_src/power_use; reserved smelt/cook/make protected from cross-stealing");
    }

    static void R08_D1AFlexiblePowerProtection()
    {
        var slots = new List<BasePlanSlot>
        {
            new BasePlanSlot { Id = "gen_free", Zone = "craft", Item = "station", Use = "", X = -5, Y = 5, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "pu_unpow", Zone = "craft", Item = "station", Use = "power_use", X = -4, Y = 5, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "pu_pow", Zone = "craft", Item = "station", Use = "power_use", X = 5, Y = 5, W = 1, H = 1, State = BasePlanSlot.Free },
        };
        // 1. Generator exists & powered slot available -> picks powered power_use first
        var opt1 = new SlotMatchOptions { HasPowerSource = true, AllowUnpoweredFallback = false, IsPowered = s => s.Id == "pu_pow" };
        var pick1 = AIBasePlanSlots.Ordered(slots, "TableSaw", 1, 1, "A", 0, null, use: "power_use", match: opt1);
        // 2. Generator exists & NO powered slot -> blocks (requests redesign) when AllowUnpoweredFallback=false
        var opt2 = new SlotMatchOptions { HasPowerSource = true, AllowUnpoweredFallback = false, IsPowered = s => false };
        var pick2 = AIBasePlanSlots.Ordered(slots, "TableSaw", 1, 1, "A", 0, null, use: "power_use", match: opt2);
        // 3. No generator in base -> falls back with UsedUnpoweredFallback=true (prevents permanent stuck!)
        var opt3 = new SlotMatchOptions { HasPowerSource = false, AllowUnpoweredFallback = false, IsPowered = s => false };
        var pick3 = AIBasePlanSlots.Ordered(slots, "TableSaw", 1, 1, "A", 0, null, use: "power_use", match: opt3);
        // 4. Generator exists, AllowUnpoweredFallback=true -> falls back cleanly
        var opt4 = new SlotMatchOptions { HasPowerSource = true, AllowUnpoweredFallback = true, IsPowered = s => false };
        var pick4 = AIBasePlanSlots.Ordered(slots, "TableSaw", 1, 1, "A", 0, null, use: "power_use", match: opt4);
        Program.Check(pick1.Count == 1 && pick1[0].Id == "pu_pow" && !opt1.UsedUnpoweredFallback
                      && pick2.Count == 0
                      && pick3.Count >= 1 && pick3[0].Id == "pu_unpow" && opt3.UsedUnpoweredFallback
                      && pick4.Count >= 1 && opt4.UsedUnpoweredFallback,
            "R08 D1-A flexible power protection: prefers powered power_use, blocks unpowered when generator exists, falls back cleanly when no generator or fallback enabled");
    }

    static void R09_ExactElectricalPowerBfs()
    {
        // Chain: generator at (0,0), 23 wires at (1..23, 0), consumer at (24, 0) -> P(24) = 2 > 1 -> POWERED.
        var nodes23 = new List<PowerNode> { new PowerNode { X = 0, Y = 0, Id = "ElectricityGenerator", Role = PowerRole.Source } };
        for (int x = 1; x <= 23; x++) nodes23.Add(new PowerNode { X = x, Y = 0, Id = "ElectricalWire", IsWire = true });
        nodes23.Add(new PowerNode { X = 24, Y = 0, Id = "TableSaw", Role = PowerRole.Consumer });
        // Consumer at (25, 0) behind consumer at (24, 0) -> consumers do NOT conduct -> UNPOWERED.
        nodes23.Add(new PowerNode { X = 25, Y = 0, Id = "Drill", Role = PowerRole.Consumer });
        var rep23 = AIFacilityRules.EvaluatePower(nodes23);

        // 24 wires at (1..24, 0), consumer at (25, 0) -> P(25) = 25 - 24 = 1 (NOT > 1) -> UNPOWERED.
        var nodes24 = new List<PowerNode> { new PowerNode { X = 0, Y = 0, Id = "ElectricityGenerator", Role = PowerRole.Source } };
        for (int x = 1; x <= 24; x++) nodes24.Add(new PowerNode { X = x, Y = 0, Id = "ElectricalWire", IsWire = true });
        nodes24.Add(new PowerNode { X = 25, Y = 0, Id = "TableSaw", Role = PowerRole.Consumer });
        var rep24 = AIFacilityRules.EvaluatePower(nodes24);

        // AncientWire does NOT conduct ElectricalWire network; overlap on same tile detected.
        var nodesAnc = new List<PowerNode>
        {
            new PowerNode { X = 0, Y = 0, Id = "ElectricityGenerator", Role = PowerRole.Source },
            new PowerNode { X = 1, Y = 0, Id = "AncientWire", IsAncientWire = true },
            new PowerNode { X = 2, Y = 0, Id = "TableSaw", Role = PowerRole.Consumer },
            new PowerNode { X = 0, Y = 1, Id = "ElectricalWire", IsWire = true },
            new PowerNode { X = 0, Y = 1, Id = "Drill", Role = PowerRole.Consumer },
        };
        var repAnc = AIFacilityRules.EvaluatePower(nodesAnc);

        Program.Check(rep23.PowerOf(24, 0) == 2 && rep23.PoweredConsumers.Exists(c => c.X == 24) && rep23.UnpoweredConsumers.Exists(c => c.X == 25)
                      && rep24.PowerOf(25, 0) == 1 && rep24.UnpoweredConsumers.Exists(c => c.X == 25) && !rep24.IsPowered(25, 0)
                      && repAnc.UnpoweredConsumers.Exists(c => c.X == 2) && repAnc.ElectronicOverlaps.Count == 1,
            $"R09 exact power BFS: 23 wires d=24 P={rep23.PowerOf(24, 0)} powered, 24 wires d=25 P={rep24.PowerOf(25, 0)} unpowered, no consumer chain, AncientWire isolated, overlap detected");
    }

    static void R10_GeneratorTClusterVsLoweredCross()
    {
        var inp = BasePlanMapTests.Room();
        var ctx = new BasePlanContext(AIBasePlanMap.Build(inp));
        var tSites = AIBasePlanTools.FindPowerSites(ctx, loweredGenerator: false, needConsumers: 3, nearGroup: "", limit: 3);
        var crossSites = AIBasePlanTools.FindPowerSites(ctx, loweredGenerator: true, needConsumers: 4, nearGroup: "", limit: 3);
        var net = AIFacilityRules.EvaluatePower(new[]
        {
            new PowerNode { X = 0, Y = 5, Id = "ElectricityGenerator", Role = PowerRole.Source, WalkablePower = false },
            new PowerNode { X = 5, Y = 5, Id = "UndergroundElectricityGenerator", Role = PowerRole.Source, WalkablePower = true },
        });
        Program.Check(tSites.Count > 0 && tSites[0].Pattern == "T-3" && tSites[0].Consumers.Count == 3
                      && crossSites.Count > 0 && crossSites[0].Pattern == "cross-4" && crossSites[0].Consumers.Count == 4
                      && net.GeneratorNeighbors[0].maxNeighbors == 3 && net.GeneratorNeighbors[1].maxNeighbors == 4,
            "R10 generator cluster patterns: regular generator T-3 (3 consumers + 1 open aisle), walkable lowered generator cross-4");
    }

    static void R11_RealVsPlannedTenTiles()
    {
        // Existing base with real chest at (-9, 5); new station at (8, 5) + planned empty chest at (9, 5) -> MUST warn N2 real chest unmet!
        var inp = BasePlanMapTests.Room();
        BasePlanMapTests.Obj(inp.Area, "WoodenChest", "chest", -9, 5);
        inp.ChestStocks.Add(new ChestStockFact { X = -9, Y = 5, Opened = true, Total = 839, Group = "블록" });
        var vExist = AIBasePlanRules.Check(AIBasePlanMap.Build(inp), Ans(
            "[{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[7,5],\"to\":[8,5],\"front\":\"S\"}," +
            "{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[9,5],\"to\":[9,5],\"front\":\"S\"}]",
            craft: "[[6,4,8,6]]", store: "[[9,4,9,6]]"));
        // Fresh base (0 real chests) with planned chest within 10 tiles -> passes cleanly
        var fresh = BasePlanMapTests.Room();
        var vFresh = AIBasePlanRules.Check(AIBasePlanMap.Build(fresh), Ans(BasePlanMapTests.StdRows));
        Program.Check(vExist.TenTilesInfo != null && vExist.TenTilesInfo.Basis == "real" && vExist.TenTilesInfo.RealUnmet.Count == 2
                      && vExist.Warnings.Exists(w => w.Contains("실제 상자가 없음"))
                      && vFresh.TenTilesInfo != null && vFresh.TenTilesInfo.Basis == "planned_fresh" && vFresh.NearUnmet.Count == 0 && !vFresh.NeedsTurn2,
            "R11 real vs planned TenTiles: existing base rejects planned-only illusion (warns real chest > 10), fresh base accepts planned chests cleanly");
    }

    static void R12_TwentyChestOverflowTieAndUnopened()
    {
        var inp = BasePlanMapTests.Room();
        // Place 19 closer chests (distances 2..5) + 2 tied chests at distance 6: (-6, 5) and (6, 5), with material in (6, 5) and one unopened chest.
        int placed = 0;
        for (int dx = -4; dx <= 4 && placed < 19; dx++)
            for (int dy = 2; dy <= 4 && placed < 19; dy++)
            {
                if (dx == 0 && dy == 5) continue;
                BasePlanMapTests.Obj(inp.Area, "WoodenChest", "chest", dx, dy);
                inp.ChestStocks.Add(new ChestStockFact { X = dx, Y = dy, Opened = placed != 0, Total = 5, Group = "장비" });
                placed++;
            }
        // Rank 20 & 21 tied at Euclidean distance 6.0 from (0, 5)
        BasePlanMapTests.Obj(inp.Area, "WoodenChest", "chest", -6, 5);
        inp.ChestStocks.Add(new ChestStockFact { X = -6, Y = 5, Opened = true, Total = 10, Group = "장비" });
        BasePlanMapTests.Obj(inp.Area, "WoodenChest", "chest", 6, 5);
        inp.ChestStocks.Add(new ChestStockFact { X = 6, Y = 5, Opened = true, Total = 500, Group = "블록" });
        var g = AIBasePlanMap.Build(inp);
        var slots = new List<BasePlanSlot> { new BasePlanSlot { Id = "s1", Zone = "craft", Item = "WoodenWorkBench", X = 0, Y = 5, W = 1, H = 1, By = "llm" } };
        var rep = AIBasePlanRules.AnalyzeTenTiles(g, slots);
        var st = rep.Stations.Find(s => s.Item == "WoodenWorkBench");
        Program.Check(st != null && st.NearTotalCount == 21 && st.OverflowCount == 1 && st.OverflowMaterialCount == 1
                      && st.Rank20Tie && st.UnopenedNearCount == 1 && rep.OverflowWarnings.Count > 0 && rep.TieWarnings.Count > 0,
            $"R12 20-chest simulation: total={st?.NearTotalCount} overflow={st?.OverflowCount} matOverflow={st?.OverflowMaterialCount} tie={st?.Rank20Tie} unopened={st?.UnopenedNearCount}");
    }

    static void R13_FarmNearRailConsistency()
    {
        var fit = new FarmFit { Known = true, ZoneKnown = true, GroundOn = true, DigOn = false };
        fit.SeedGrounds["HeartBerrySeed"] = new List<string> { "Dirt" };
        fit.Zone.Add(new FarmZoneTile { X = 0, Y = 0, Code = '.', Ground = "Dirt", NearRail = false });
        fit.Zone.Add(new FarmZoneTile { X = 1, Y = 0, Code = '.', Ground = "Dirt", NearRail = true });
        fit.Zone.Add(new FarmZoneTile { X = 2, Y = 0, Code = 'd', Ground = "Dirt", NearRail = true });
        int okCount = AIFarmPlanFacts.Ok(fit, "HeartBerrySeed");
        var v = new FarmPlanVerdict { Result = FarmPlanVerdict.Kind.Accept };
        v.Crops.Add(("HeartBerrySeed", 3, "t"));
        var res = AIFarmBeds.Check(v, new List<FarmBed>(), fit, new FarmBedStock());
        Program.Check(okCount == 1 && res.Crops[0].Tiles == 1 && res.Crops[0].Taken.Count == 1 && res.Crops[0].Taken[0] == (0, 0),
            $"R13 Farm NearRail consistency: Ok={okCount} and AIFarmBeds fallback Taken={res.Crops[0].Taken.Count} both exclude NearRail tiles");
    }

    static void R14_SprinklerCenterAndBareAisle()
    {
        // Isolated 5x5 dirt pocket [-8..-4, -7..-3] connected to base (0,0) via a 1-tile corridor.
        var a = AreaInput.Blank("r14", 0, 0, 14);
        BasePlanMapTests.Fill(a, -14, -14, 14, 14, '#', "Dirt");
        BasePlanMapTests.Fill(a, -8, -7, -4, -3, '.');
        BasePlanMapTests.Fill(a, -3, -5, 0, -5, '.');
        BasePlanMapTests.Fill(a, 0, -5, 0, 0, '.');
        a.hasCore = false;
        var range = new HashSet<(int x, int y)>();
        for (int x = -8; x <= -4; x++) for (int y = -7; y <= -3; y++) range.Add((x, y));
        for (int x = -3; x <= 0; x++) range.Add((x, -5));
        for (int y = -5; y <= 0; y++) range.Add((0, y));

        var gBare = AIBasePlanMap.Build(new BasePlanInput { Area = a, Range = range, DigFacts = BasePlanMapTests.Ready() });
        var bareSites = AIBasePlanSpace.FindSprinklerFarmSites(gBare, 6);

        // Place laid floor '=' on one outer-ring tile (-9,-7) inside base range: blocks 6 corner crops within FarmGap=2 (24 -> 18) and marks BareAisleOk=false.
        a.Set(-9, -7, '=');
        range.Add((-9, -7));
        var gHard = AIBasePlanMap.Build(new BasePlanInput { Area = a, Range = range, DigFacts = BasePlanMapTests.Ready() });
        var hardSites = AIBasePlanSpace.FindSprinklerFarmSites(gHard, 6);

        var bare = bareSites.FirstOrDefault();
        var hard = hardSites.FirstOrDefault();
        Program.Check(bare != null && bare.CropTiles == 24 && bare.BareAisleOk && bare.OuterHardTiles == 0
                      && bare.CenterX == -6 && bare.CenterY == -5 && bare.Steps >= 0
                      && hard != null && hard.CropTiles == 18 && !hard.BareAisleOk && hard.OuterHardTiles == 1
                      && hard.CenterX == -6 && hard.CenterY == -5,
            $"R14 5x5 sprinkler via FindSprinklerFarmSites: bare={bare?.CropTiles}/24 ok={bare?.BareAisleOk} hard={hard?.CropTiles}/24 ok={hard?.BareAisleOk} outer={hard?.OuterHardTiles}");
    }

    static void R15_OutOfWindowAndDoorWaitPreservation()
    {
        var a = AreaInput.Blank("big64", 0, 0, 60);
        BasePlanMapTests.Fill(a, -60, -60, 60, 60, '#', "Dirt");
        BasePlanMapTests.Fill(a, -50, -8, 50, 8, '.');
        var range = new HashSet<(int x, int y)>();
        for (int x = -50; x <= 50; x++) for (int y = -8; y <= 8; y++) range.Add((x, y));
        var prev = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0, Gen = 1 };
        var farZone = new BasePlanZone { Id = "far_store", Kind = "store" }; farZone.Rects.Add((40, -4, 46, 4));
        prev.Zones.Add(farZone);
        // Straddling zone (g.Main x=-32..31): x=28..38 straddles the east edge at 31|32
        var bridgeZone = new BasePlanZone { Id = "bridge_store", Kind = "store" }; bridgeZone.Rects.Add((28, -2, 38, 2));
        prev.Zones.Add(bridgeZone);
        // Straddling zone with explicit Inside runs: only y=4, x=29..36 usable -> x=32..36 preserved
        var insideZone = new BasePlanZone { Id = "bridge_craft", Kind = "craft" };
        insideZone.Rects.Add((28, 3, 38, 5));
        insideZone.Inside = new List<(int y, int x0, int x1)> { (4, 29, 36) };
        prev.Zones.Add(insideZone);
        prev.Rows.Add(new BasePlanRow { Zone = "far_store", Kind = "chest", X0 = 40, Y0 = 2, X1 = 44, Y1 = 2, Front = 'S' });
        // Straddling row: x=29..36 -> out-of-window contiguous segment 32..36 preserved
        prev.Rows.Add(new BasePlanRow { Zone = "bridge_store", Kind = "chest", X0 = 29, Y0 = 2, X1 = 36, Y1 = 2, Front = 'S' });
        prev.Slots.Add(new BasePlanSlot { Id = "s99", Zone = "far_store", Item = "chest", X = 40, Y = 2, W = 1, H = 1, State = BasePlanSlot.Free, ForMove = "m_stale" });
        // Multi-tile 2x2 slot anchored at (-33,0) outside window, but (-32,0) & (-32,1) are inside g.Main -> MUST NOT be preserved
        prev.Slots.Add(new BasePlanSlot { Id = "s98", Zone = "far_store", Item = "Workbench", X = -33, Y = 0, W = 2, H = 2, State = BasePlanSlot.Free });
        // Multi-tile 2x2 slot fully outside window at (42,0) with stale ForMove -> preserved with ForMove cleared
        prev.Slots.Add(new BasePlanSlot { Id = "s97", Zone = "far_store", Item = "Workbench", X = 42, Y = 0, W = 2, H = 2, State = BasePlanSlot.Free, ForMove = "m_old" });
        prev.DoorWait.Add(new WidenDoorWait { X = 12, Y = 0, Dig = "d1" });
        prev.DoorStore.Add(new WidenDoorStore { Item = "WoodDoor", Member = "Claude", N = 1 });
        prev.DoorStore.Add(new WidenDoorStore { Item = "StoneDoor", Member = "Grok", N = 0 });

        var inp = new BasePlanInput { Area = a, Range = range, Previous = prev, DigFacts = BasePlanMapTests.Ready() };
        var g = AIBasePlanMap.Build(inp);
        var v = AIBasePlanRules.Check(g, Ans(BasePlanMapTests.StdRows));
        var job = new JudgeJob { BaseId = "base", X = 0, Y = 0, Kind = AIBasePlanFlow.BasePlan };
        var rec = AIBasePlanFlow.ApplyDesign(prev, job, v, new BasePlanJudgeMap { Input = inp, Grid = g }, 1794800100, "");
        var rBridge = rec.Zone("bridge_store");
        var rInside = rec.Zone("bridge_craft");
        var rSplitRow = rec.Rows.Find(r => r.Zone == "bridge_store");
        var sFar1 = rec.Slots.Find(s => s.X == 40 && s.Y == 2);
        var sFar2 = rec.Slots.Find(s => s.X == 42 && s.Y == 0);
        Program.Check(v.OutOfWindowZones.Exists(z => z.Id == "far_store")
                      && v.OutOfWindowZones.Exists(z => z.Id == "bridge_store" && z.Inside != null && z.ContainsUsable(32, 0) && z.ContainsUsable(38, 2) && !z.ContainsUsable(31, 0))
                      && v.OutOfWindowZones.Exists(z => z.Id == "bridge_craft" && z.ContainsUsable(32, 4) && z.ContainsUsable(36, 4) && !z.ContainsUsable(31, 4) && !z.ContainsUsable(37, 4))
                      && v.OutOfWindowRows.Count == 2 && v.OutOfWindowRows.Exists(r => r.Zone == "bridge_store" && r.X0 == 32 && r.X1 == 36 && r.Y0 == 2)
                      && v.OutOfWindowSlots.Count == 2 && !v.OutOfWindowSlots.Exists(s => s.X == -33 && s.Y == 0)
                      && v.OutOfWindowSlots.All(s => s.ForMove == "")
                      && rec.Zone("far_store") != null && rBridge != null && rBridge.ContainsUsable(32, 0) && !rBridge.ContainsUsable(31, 0)
                      && rInside != null && rInside.ContainsUsable(32, 4) && rInside.ContainsUsable(36, 4) && !rInside.ContainsUsable(37, 4)
                      && rSplitRow != null && rSplitRow.X0 == 32 && rSplitRow.X1 == 36
                      && sFar1 != null && sFar1.ForMove == "" && sFar2 != null && sFar2.ForMove == "" && !rec.Slots.Exists(s => s.X == -33 && s.Y == 0)
                      && rec.DoorWait.Count == 1 && rec.DoorStore.Count == 1 && rec.DoorStore[0].Item == "WoodDoor" && rec.DoorStore[0].N == 1,
            "R15 64+ out-of-window straddling zone/row/multi-tile slot, ForMove reset, and DoorStore N=0 filter");
    }

    static void R16_InputHashIgnoresVolatileChestCounts()
    {
        var i1 = BasePlanMapTests.Room();
        i1.ChestStocks.Add(new ChestStockFact { X = 4, Y = 4, Opened = true, Total = 100, Group = "블록" });
        var i2 = BasePlanMapTests.Room();
        i2.ChestStocks.Add(new ChestStockFact { X = 4, Y = 4, Opened = true, Total = 999, Group = "광물" });
        string h1 = AIBasePlanMap.InputHash(AIBasePlanMap.Build(i1));
        string h2 = AIBasePlanMap.InputHash(AIBasePlanMap.Build(i2));
        Program.Check(h1 == h2, $"R16 InputHash stability: volatile chest item counts excluded from InputHash ({h1} == {h2})");
    }

    static void R17_IslandAndExtensionRowDiscovery()
    {
        var inp = BasePlanMapTests.Room();
        inp.Previous = new BasePlanRecord { BaseId = "base" };
        inp.Previous.Rows.Add(new BasePlanRow { Zone = "craft", Kind = "make", X0 = -6, Y0 = 7, X1 = -4, Y1 = 7, Front = 'S' });
        var ctx = new BasePlanContext(AIBasePlanMap.Build(inp));
        var all = AIBasePlanSpace.FindRowCandidates(ctx.Grid, minLen: 2, allowIsland: true, extendExisting: true, limit: 20);
        bool hasWall = all.Exists(c => c.Kind == "wall");
        bool hasIsland = all.Exists(c => c.Kind == "island");
        bool hasExtend = all.Exists(c => c.Kind == "extend");
        string toolOut = AIBasePlanTools.FindSites(ctx, new Dictionary<string, object> { ["kind"] = "row", ["count"] = 2.0, ["limit"] = 10.0 });
        Program.Check(hasWall && hasIsland && hasExtend && toolOut.Contains("\"from\":[") && toolOut.Contains("\"front\":"),
            $"R17 island & extension discovery: wall={hasWall} island={hasIsland} extend={hasExtend}");
    }

    static void R18_InspectRegionClampAndOutOfWindow()
    {
        var a = AreaInput.Blank("big64", 0, 0, 60);
        BasePlanMapTests.Fill(a, -60, -60, 60, 60, '#', "Dirt");
        BasePlanMapTests.Fill(a, -50, -6, 50, 6, '.');
        BasePlanMapTests.Obj(a, "WoodenChest", "chest", 42, 0);
        var range = new HashSet<(int x, int y)>();
        for (int x = -50; x <= 50; x++) for (int y = -6; y <= 6; y++) range.Add((x, y));
        var inp = new BasePlanInput { Area = a, Range = range, DigFacts = BasePlanMapTests.Ready() };
        inp.ChestStocks.Add(new ChestStockFact { X = 42, Y = 0, Opened = true, Total = 321, Group = "광물" });
        inp.Devices.Add(new DeviceFact { X = 43, Y = 0, Id = "RobotArm", Category = "automation", PowerRole = PowerRole.Consumer, Active = true });
        var ctx = new BasePlanContext(AIBasePlanMap.Build(inp));
        string big = AIBasePlanTools.InspectRegion(ctx, new Dictionary<string, object> { ["rect"] = new List<object> { -20.0, -20.0, 20.0, 20.0 } });
        string far = AIBasePlanTools.InspectRegion(ctx, new Dictionary<string, object> { ["rect"] = new List<object> { 38.0, -4.0, 46.0, 4.0 } });
        Program.Check(big.Contains("17×17") && big.Contains("최대 17×17로 자름")
                      && far.Contains("64×64 본 창 밖") && far.Contains("WoodenChest") && far.Contains("RobotArm") && far.Contains("광물"),
            "R18 inspect_region: clamps to 17x17, inspects outside 64x64 Main window, reports chest stock & active device facts");
    }

    static void R19_SimulatePlanReadOnlyAndScorecard()
    {
        var inp = BasePlanMapTests.Room();
        inp.ToPlace.Add(("WoodenWorkBench", 1, 1));
        inp.ToPlace.Add(("Furnace", 1, 1));
        inp.ToPlace.Add(("InventoryChest", 1, 1));
        var g = AIBasePlanMap.Build(inp);
        string symBefore = new string(g.Sym);
        var ctx = new BasePlanContext(g);
        var sess = new BasePlanToolSession();
        string draft = Ans(
            "[{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[-6,7],\"to\":[-4,7],\"front\":\"S\"}," +
            "{\"zone\":\"craft\",\"kind\":\"smelt\",\"from\":[-6,4],\"to\":[-4,4],\"front\":\"N\"}," +
            "{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[2,7],\"to\":[5,7],\"front\":\"S\"}]");
        var res = AIBasePlanTools.ExecuteBatch(ctx, sess,
            "{\"action\":\"tools\",\"calls\":[{\"tool\":\"simulate_plan\",\"args\":{\"draft\":" + draft + ",\"render_crop\":true}}]}");
        Program.Check(res.Status == "tools" && new string(g.Sym) == symBefore && sess.HasDraft && sess.DraftCommittable
                      && res.ToolOutput.Contains("committable=true") && res.ToolOutput.Contains("[설치 순서 시뮬레이션]")
                      && res.ToolOutput.Contains("[정돈 성적표]") && res.ToolOutput.Contains("[변경부 미니 결과 지도]"),
            "R19 simulate_plan: read-only non-mutation, committable=true, forward/reverse order sim, scorecard, <=21x21 crop map");
    }

    static void R20_CommitSingleSlotAndInvalidationAndBatchCap()
    {
        var inp = BasePlanMapTests.Room();
        inp.HostNotes.Add("남쪽 밭 유지");
        var g = AIBasePlanMap.Build(inp);
        var ctx1 = new BasePlanContext(g, jobId: "j1", generation: 1);
        var sess = new BasePlanToolSession();
        // 5 calls in one batch -> capped at 4
        var batch5 = AIBasePlanTools.ExecuteBatch(ctx1, sess,
            "{\"action\":\"tools\",\"calls\":[" +
            "{\"tool\":\"find_sites\",\"args\":{\"kind\":\"row\"}}," +
            "{\"tool\":\"find_sites\",\"args\":{\"kind\":\"farm\"}}," +
            "{\"tool\":\"inspect_base\",\"args\":{\"detail\":\"summary\"}}," +
            "{\"tool\":\"simulate_plan\",\"args\":{\"draft\":" + Ans(BasePlanMapTests.StdRows) + ",\"render_crop\":false}}," +
            "{\"tool\":\"find_sites\",\"args\":{\"kind\":\"power\"}}]}");
        // Commit on same context -> succeeds
        var commitOk = AIBasePlanTools.ExecuteBatch(ctx1, sess, "{\"action\":\"commit\",\"why\":\"깔끔함\"}");
        var repeat = AIBasePlanTools.ExecuteBatch(ctx1, sess, "{\"action\":\"commit\",\"why\":\"깔끔함\"}");
        // Commit after generation bump -> invalidated!
        var ctx2 = new BasePlanContext(g, jobId: "j1", generation: 2);
        var commitStale = AIBasePlanTools.ExecuteBatch(ctx2, sess, "{\"action\":\"commit\",\"why\":\"stale\"}");
        // Defensive parsing: top-level "zones" treated as final even if "action":"tools"
        string withAction = "{\"action\":\"tools\",\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-9,2,-2,7]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[2,2,9,7]]}],\"rows\":" + BasePlanMapTests.StdRows + ",\"slots\":[],\"digs\":[],\"keep\":false,\"why\":\"direct\"}";
        var direct = AIBasePlanTools.ExecuteBatch(ctx2, sess, withAction);
        Program.Check(batch5.CallsExecuted == 4 && batch5.ToolOutput.Contains("최대 4개 호출")
                      && batch5.ToolOutput.Contains("find_sites(kind=farm, 5x5 스프링클러 모듈):")
                      && batch5.ToolOutput.Contains("sprinkler_center=[") && batch5.ToolOutput.Contains("작물칸=24/24")
                      && batch5.ToolOutput.Contains("### (3) inspect_base") && batch5.ToolOutput.Contains("[사실]")
                      && batch5.ToolOutput.Contains("호스트 말:") && batch5.ToolOutput.Contains("남쪽 밭 유지")
                      && commitOk.Status == "final" && commitOk.Committed && commitOk.Verdict?.Result == BasePlanVerdict.Kind.Accept
                      && repeat.Committed && repeat.FinalJson == commitOk.FinalJson
                      && commitStale.Status == "invalid" && commitStale.Error.Contains("무효화")
                      && direct.Status == "final" && !direct.Committed && direct.Verdict?.Result == BasePlanVerdict.Kind.Accept,
            "R20 commit & batch cap: max 4 calls/round, farm/inspect_base return real facts, single-slot commit re-checks, generation change invalidates, top-level zones always final");
        AIBasePlanTools.SimulatePlan(ctx2, sess, new Dictionary<string, object> { ["draft"] = Ans(BasePlanMapTests.StdRows) });
        bool ready = sess.DraftCommittable;
        string failed = AIBasePlanTools.SimulatePlan(ctx2, sess, new Dictionary<string, object>());
        var retry = AIBasePlanTools.ExecuteBatch(ctx2, sess, "{\"action\":\"commit\"}");
        Verify(ready && !sess.HasDraft && retry.Status == "invalid" && !retry.Committed && retry.FinalJson == "",
            "R20 missing simulation input invalidates the preceding committable draft",
            $"ready={ready}, failed={failed}, retry={retry.Status}, committed={retry.Committed}");
    }

    static void R21_AutomationFactsNoHardLockAndCliRoundTrip()
    {
        var inp = BasePlanMapTests.Room();
        BasePlanMapTests.Obj(inp.Area, "ElectricityGenerator", "station", -7, 7);
        BasePlanMapTests.Obj(inp.Area, "InventoryChest", "chest", 2, 4);
        inp.Devices.Add(new DeviceFact { X = -6, Y = 7, Id = "RobotArm", Category = "automation", PowerRole = PowerRole.Consumer, Active = true, Detail = "자동화 투입" });
        var ctx = new BasePlanContext(AIBasePlanMap.Build(inp));
        string overlap = Ans(BasePlanMapTests.StdRows);
        string clear = Ans(BasePlanMapTests.StdRows.Replace("[-6,7]", "[-5,7]"));
        var res = Submit(ctx, overlap);
        bool defaultUserWallsOn = AIBasePlanRules.UserWallsOn(new Dictionary<string, object>(), out _);
        Verify(defaultUserWallsOn && res.Status == "final" && res.Verdict?.Result == BasePlanVerdict.Kind.Accept
               && !res.Scorecard.Committable && res.Scorecard.PoweredConsumers == 1 && res.Scorecard.UnpoweredConsumers == 0
               && res.Scorecard.AutomationOverlaps.Exists(x => x.Contains("RobotArm") && x.Contains("(-6,7)")),
            "R21 user_walls defaults on, direct overlap is Accept with a powered RobotArm conflict at (-6,7)",
            $"user_walls={defaultUserWallsOn}, {res.Error} {res.ToolOutput}");

        // End-to-end BasePlanTool PrepArm & ToolExec file round-trip in temp dir
        string tmp = Path.Combine(Path.GetTempPath(), "bp_tools_r21_" + Guid.NewGuid().ToString("N").Substring(0, 8));
        try
        {
            string caseDir = Path.Combine(tmp, "case");
            string prepDir = Path.Combine(tmp, "prep");
            Directory.CreateDirectory(caseDir);
            File.WriteAllText(Path.Combine(caseDir, "area-input.json"), AreaInput.Write(inp.Area));
            File.WriteAllText(Path.Combine(caseDir, "case.json"),
                "{\"kind\":\"base_plan\",\"members\":3,\"redesign\":true,\"range\":{\"rects\":[[-10,-8,10,8]]}," +
                "\"chest_contents\":[{\"x\":2,\"y\":4,\"group\":\"블록\",\"total\":200,\"opened\":true,\"items\":{\"Wood\":200}}]," +
                "\"power_roles\":{\"ElectricityGenerator\":\"source\",\"TableSaw\":\"consumer\"}," +
                "\"wires\":[[1,1],[2,1]],\"automation_facts\":[{\"id\":\"RobotArm\",\"x\":-6,\"y\":7,\"category\":\"automation\",\"active\":true}]}");
            int prepRc = BasePlanTool.PrepArm(caseDir, "combined", prepDir);
            string statePath = Path.Combine(tmp, "session.json");
            JsonElement Run(string name, string raw)
            {
                string reply = Path.Combine(tmp, name + ".txt");
                string dir = Path.Combine(tmp, name);
                File.WriteAllText(reply, raw);
                int rc = BasePlanTool.ToolExec(caseDir, statePath, reply, dir);
                if (rc != 0) throw new InvalidOperationException($"R21 ToolExec {name} exited {rc}");
                return JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(dir, "result.json")));
            }
            BasePlanToolSession State() => BasePlanToolSession.ReadJson(File.ReadAllText(statePath));
            string Preview(string draft) => "{\"action\":\"tools\",\"calls\":[{\"tool\":\"simulate_plan\",\"args\":{\"draft\":" + draft + "}}]}";
            const string commit = "{\"action\":\"commit\",\"why\":\"ok\"}";
            var first = Run("overlap", Preview(overlap));
            var bad = State();
            var denied = Run("denied", commit);
            Verify(prepRc == 0 && File.Exists(Path.Combine(prepDir, "prefix.txt")) && File.Exists(Path.Combine(prepDir, "turn.txt"))
                   && first.GetProperty("status").GetString() == "tools" && bad.HasDraft && !bad.DraftCommittable
                   && first.GetProperty("tool_output").GetString().Contains("RobotArm (-6,7)")
                   && denied.GetProperty("status").GetString() == "invalid" && !denied.GetProperty("committed").GetBoolean()
                   && denied.GetProperty("verdict").GetProperty("result").GetString() == "Accept"
                   && !denied.GetProperty("scorecard").GetProperty("committable").GetBoolean()
                   && !State().HasDraft && !File.Exists(Path.Combine(tmp, "denied", "final-raw.txt")),
                "R21 CLI rejects and clears the overlapping draft without writing a final answer",
                $"{first.GetProperty("tool_output")} {denied.GetProperty("error")}");
            var next = Run("revised", Preview(clear));
            var good = State();
            var final = Run("accepted", commit);
            string saved = Path.Combine(tmp, "accepted", "final-raw.txt");
            Verify(next.GetProperty("status").GetString() == "tools" && good.DraftCommittable && good.DraftRaw != bad.DraftRaw
                   && final.GetProperty("status").GetString() == "final" && final.GetProperty("committed").GetBoolean()
                   && final.GetProperty("scorecard").GetProperty("committable").GetBoolean()
                   && final.GetProperty("scorecard").GetProperty("automation_overlaps").GetArrayLength() == 0
                   && File.Exists(saved) && File.ReadAllText(saved) == good.DraftRaw && File.Exists(Path.Combine(tmp, "accepted", "picture.txt")),
                "R21 CLI rechecks and saves only the corrected row starting at (-5,7)",
                $"{next.GetProperty("tool_output")} {final.GetProperty("error")}");
        }
        finally
        {
            try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
        }
    }

    static void R22_BoundaryWallsDoorsAndFindSites()
    {
        string inner = Ans("[" + BasePlanMapTests.Row("craft", "make", -6, 5, -3, 5, 'S') + "," +
                           BasePlanMapTests.Row("store", "chest", 2, 5, 5, 5, 'S') + "]",
            craft: "[[-6,2,-2,5]]", store: "[[2,2,6,5]]", farm: "[[-6,-5,6,-3]]", path: "[[-6,0,6,1],[0,-2,0,5]]");
        foreach (bool extended in new[] { false, true })
        {
            var inp = BasePlanMapTests.Room();
            BasePlanMapTests.Fill(inp.Area, 0, 9, 0, 16, '.');
            BasePlanMapTests.Fill(inp.Area, 11, 0, 16, 0, '.');
            if (extended)
            {
                BasePlanMapTests.AddRange(inp, 0, 9, 0, 11);
                BasePlanMapTests.AddRange(inp, 11, 0, 13, 0);
            }
            string where = extended ? "inside range" : "just outside range";
            var g = AIBasePlanMap.Build(inp);
            var ctx = new BasePlanContext(g);
            var legacy = AIBasePlanRules.Check(g, inner);
            Verify(legacy.Result == BasePlanVerdict.Kind.Accept && !legacy.Warnings.Exists(w => w.Contains("경계") || w.Contains("doors") || w.Contains("walls")),
                $"R22 {where} legacy answer omits boundaries without new warnings", legacy.Error + string.Join(", ", legacy.Warnings));

            var bc = AIBasePlanTools.FindBoundarySite(ctx);
            var sites = AIBasePlanPerimeter.Options(ctx, legacy, 4);
            var tool = AIBasePlanTools.FindSites(ctx, new Dictionary<string, object> { ["kind"] = "boundary", ["limit"] = 1.0 });
            bool BothNecks(AIBasePlanTools.BoundarySiteCandidate site) => site.Mode == "cave_seal"
                && site.Doors.Exists(t => t.x == 0 && t.y >= 9) && site.Doors.Exists(t => t.x >= 11 && t.y == 0);
            Verify(BothNecks(bc) && sites.Exists(BothNecks) && tool.Contains("kind=boundary") && tool.Contains(AIBasePlanPerimeter.Fields(bc)),
                $"R22 {where} offers a door through both the north and east necks",
                $"single={AIBasePlanPerimeter.Describe(bc)}, options={string.Join(" / ", sites.Select(AIBasePlanPerimeter.Describe))}\n{tool}");
            int index = 0;
            foreach (var site in sites.Prepend(bc))
            {
                string raw = inner.TrimEnd('}') + "," + AIBasePlanPerimeter.Fields(site) + "}";
                var replay = Submit(ctx, raw);
                var v = replay.Verdict;
                Verify(site.Closed && site.Leaks == 0 && site.DoorErrors == 0 && replay.Scorecard?.Committable == true
                       && v.BoundaryClosed && v.BoundaryLeaks == 0 && v.DoorErrors == 0 && v.OutsideZoneTiles == 0
                       && v.Walls.ToHashSet().SetEquals(site.WallTiles) && v.Doors.ToHashSet().SetEquals(site.Doors)
                       && site.Doors.All(replay.Scorecard.Access.Steps.ContainsKey),
                    $"R22 {where} {site.Mode} #{++index} replays all walls, doors and occupied zones with reachable exits",
                    $"{raw}\n{replay.Error} {replay.ToolOutput}");
            }

            var leaky = AIBasePlanRules.Check(g, Boundary(inner, "[[0,8]]"));
            int east = extended ? 14 : 11;
            Verify(!leaky.BoundaryClosed && leaky.BoundaryLeaks == 1 && leaky.BoundaryLeakSamples.Contains((east, 0))
                   && leaky.Warnings.Exists(w => w.Contains("기지 경계 미마감")),
                $"R22 {where} closing north leaves one leak east at ({east},0)", string.Join(", ", leaky.Warnings));
            var blocked = Submit(ctx, Boundary(inner, "[[0,8],[10,0]]"));
            Verify(blocked.Verdict.BoundaryClosed && !blocked.Scorecard.PathOk && !blocked.Scorecard.Committable
                   && blocked.Scorecard.Access.Issues.Exists(s => s.Contains("모든 출구")),
                $"R22 {where} sealing both exits without a door blocks access", blocked.ToolOutput);
            var bad = AIBasePlanRules.Check(g, Boundary(inner, "[[0,8],[10,0]]", "[[3,0]]"));
            AIBasePlanRules.CheckBoundary(g, bad, null);
            Verify(bad.DoorErrors == 1 && bad.Doors.Count == 0 && bad.Warnings.Exists(w => w.Contains("(3,0)") && w.Contains("ExitSpotOk")),
                $"R22 {where} rechecking a door without jambs reports exactly one error at (3,0)",
                $"errors={bad.DoorErrors}, {string.Join(", ", bad.Warnings)}");

            if (extended)
            {
                string northOnly = Boundary(inner, walls: "[[12,0]]", doors: "[[0,10]]");
                void CheckExits(BasePlanContext map, string plan, bool eastLost, string label)
                {
                    var result = Submit(map, plan);
                    var access = result.Scorecard.Access;
                    Verify(result.Scorecard.Committable && access.OutsideContacts == 2 && access.Steps.ContainsKey((0, 12))
                           && access.Steps.ContainsKey((14, 0)) == !eastLost
                           && (eastLost ? access.LostOutside.SequenceEqual(new[] { (14, 0) }) : access.LostOutside.Count == 0),
                        $"R22 {label} keeps north (0,12) and remains committable, lost east (14,0)={eastLost}",
                        $"contacts={access.OutsideContacts}, lost={string.Join(", ", access.LostOutside)} {result.ToolOutput}");
                }
                CheckExits(ctx, Boundary(inner, doors: "[[0,10],[12,0]]"), false, "two doors");
                CheckExits(ctx, northOnly, true, "east wall");
                BasePlanMapTests.Fill(inp.Area, 0, 14, 15, 14, '.');
                BasePlanMapTests.Fill(inp.Area, 15, 0, 15, 14, '.');
                CheckExits(new BasePlanContext(AIBasePlanMap.Build(inp)), northOnly, false, "east wall with outside detour");
            }
        }

        var room = BasePlanMapTests.Room();
        room.MaxMoveObjects = 40;
        room.OfflineAllMoves = true;
        var wide = new BasePlanContext(AIBasePlanMap.Build(room));
        var options = AIBasePlanPerimeter.Options(wide, null, 4);
        var natural = Submit(wide, inner);
        Verify(options.Exists(s => s.Closed && s.WallTiles.Count == 0 && s.Doors.Count == 0)
               && natural.Scorecard.Committable && natural.Verdict.BoundaryClosed && natural.Scorecard.Access.Summary().Contains("자연 밀폐"),
            "R22 a naturally sealed full redesign needs zero new walls and doors", natural.ToolOutput + natural.Scorecard.Access?.Summary());
        var box = AIBasePlanTools.FindBoundarySite(wide);
        var built = Submit(wide, "{\"zones\":[]," + AIBasePlanPerimeter.Fields(box) + "}");
        Verify(box.Mode == "perimeter_box" && box.Doors.Count >= 2 && box.Closed && box.DoorErrors == 0
               && built.Scorecard.Committable && built.Verdict.BoundaryClosed && built.Verdict.Doors.ToHashSet().SetEquals(box.Doors)
               && built.Verdict.Walls.ToHashSet().SetEquals(box.WallTiles),
            "R22 a wide room also offers a buildable rectangular perimeter with multiple doors",
            AIBasePlanPerimeter.Describe(box) + built.ToolOutput);
    }

    static void R23_FullMovesAndMisfitPrioritization()
    {
        var a = AreaInput.Blank("r23", 0, 0, 24);
        BasePlanMapTests.Fill(a, -24, -24, 24, 24, '#', "Dirt");
        BasePlanMapTests.Fill(a, -10, -8, 18, 8, '.');
        var range = new HashSet<(int x, int y)>();
        for (int x = -10; x <= 18; x++) for (int y = -8; y <= 8; y++) range.Add((x, y));
        var inp = new BasePlanInput
        {
            Area = a, Range = range, DigFacts = BasePlanMapTests.Ready(),
            Move = true, Now = 1794800000, Ledger = new AIPlacedObjects(),
        };
        inp.PowerRoles["ElectricityGenerator"] = PowerRole.Source;
        inp.PowerRoles["ElectronicsTable"] = PowerRole.None;
        inp.PowerRoles["Furnace"] = PowerRole.None;
        inp.PowerRoles["IronWorkBench"] = PowerRole.None;
        inp.PowerRoles["IronAnvil"] = PowerRole.None;

        // 10 main-base chests so total objects > 10
        for (int i = 0; i < 10; i++)
        {
            int cx = -6 + i, cy = -3;
            BasePlanMapTests.Obj(a, "InventoryChest", "chest", cx, cy);
            inp.ChestStocks.Add(new ChestStockFact { X = cx, Y = cy, Opened = true, Total = 50, Group = "재료" });
            inp.ObjFacts[(cx, cy)] = new PlanObjectFact { InnerKnown = true, Inner = 50 };
        }
        // Generator at (6,0) with non-electric ElectronicsTable wedged right beside it at (7,0)
        BasePlanMapTests.Obj(a, "ElectricityGenerator", "station", 6, 0);
        BasePlanMapTests.Obj(a, "ElectronicsTable", "station", 7, 0);
        inp.Ledger.Note(7, 0, "ElectronicsTable", "Grok", "ai", inp.Now - 50000, 0, new[] { (0, 0) });
        // 3 detached distant stations at (14..16, -4) (>10 tiles from closest chest at (3,-3), manh 18..20 > 12)
        BasePlanMapTests.Obj(a, "Furnace", "station", 14, -4);
        BasePlanMapTests.Obj(a, "IronWorkBench", "station", 15, -4);
        BasePlanMapTests.Obj(a, "IronAnvil", "station", 16, -4);
        inp.Ledger.Note(14, -4, "Furnace", "ChatGPT", "ai", inp.Now - 50000, 0, new[] { (0, 0) });
        inp.Ledger.Note(15, -4, "IronWorkBench", "Gemini", "ai", inp.Now - 50000, 0, new[] { (0, 0) });
        inp.Ledger.Note(16, -4, "IronAnvil", "Gemini", "ai", inp.Now - 50000, 0, new[] { (0, 0) });

        // Default cap=10 vs upgraded cap=40
        var g10 = AIBasePlanMap.Build(inp);
        int count10 = AIBasePlanMove.Objects(g10).Count;
        inp.MaxMoveObjects = 40;
        inp.OfflineAllMoves = true;
        var g40 = AIBasePlanMap.Build(inp);
        var objs40 = AIBasePlanMove.Objects(g40);
        var top4 = objs40.Take(4).Select(o => o.Obj.id).ToList();
        bool top4AreMisfits = top4.Contains("ElectronicsTable") && top4.Contains("Furnace") && top4.Contains("IronWorkBench") && top4.Contains("IronAnvil");
        var elec = objs40.Find(o => o.Obj.id == "ElectronicsTable");
        var wb = objs40.Find(o => o.Obj.id == "IronWorkBench");

        string rows = "[{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[-6,6],\"to\":[-2,6],\"front\":\"S\"}," +
                      "{\"zone\":\"craft\",\"kind\":\"smelt\",\"from\":[-6,4],\"to\":[-4,4],\"front\":\"S\"}," +
                      "{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[2,6],\"to\":[5,6],\"front\":\"S\"}]";
        string movesJson = "[" + string.Join(",", objs40.Take(4).Select(o => $"{{\"n\":{o.N},\"to\":\"craft\",\"why\":\"본 기지 이전\"}}")) + "]";
        string withMoves = Ans(rows).TrimEnd('}') + ",\"moves\":" + movesJson + "}";
        string noMoves = Ans(rows);

        var ctx = new BasePlanContext(g40);
        var vMoved = AIBasePlanRules.Check(g40, withMoves);
        var scMoved = AIBasePlanTools.EvaluateScorecard(ctx, vMoved);
        var vUnmoved = AIBasePlanRules.Check(g40, noMoves);
        var scUnmoved = AIBasePlanTools.EvaluateScorecard(ctx, vUnmoved);

        Program.Check(count10 == 10 && objs40.Count == 15 && top4AreMisfits
                      && elec.Misfit.Contains("발전기 옆 비전기 시설(전기 자리 낭비)")
                      && wb.Misfit.Contains("실제 상자 10칸 밖")
                      && vMoved.Moves.Count == 4 && !vMoved.Warnings.Exists(w => w.Contains("넘게 옮김"))
                      && scMoved.RemainingMisfits == 0 && scMoved.Real10Unmet == 0
                      && scUnmoved.RemainingMisfits == 4,
            $"R23 full_moves & misfits: cap10={count10} cap40={objs40.Count} top4={string.Join(",", top4)} moved={vMoved.Moves.Count} remMoved={scMoved.RemainingMisfits} remUnmoved={scUnmoved.RemainingMisfits}");
    }

    static void R24_StrictCommittableChecklist()
    {
        var inp = BasePlanMapTests.Room();
        BasePlanMapTests.Fill(inp.Area, 0, 9, 0, 12, '.');
        BasePlanMapTests.AddRange(inp, 0, 9, 0, 10);
        inp.Move = true;
        inp.MaxMoveObjects = 40;
        inp.OfflineAllMoves = true;
        inp.FirstDesign = false;
        inp.Now = 1794800000;
        inp.Ledger = new AIPlacedObjects();
        inp.PowerRoles["ElectricityGenerator"] = PowerRole.Source;
        inp.PowerRoles["TableSaw"] = PowerRole.Consumer;
        inp.PowerRoles["ElectronicsTable"] = PowerRole.None;
        BasePlanMapTests.Obj(inp.Area, "InventoryChest", "chest", 2, 4);
        inp.ChestStocks.Add(new ChestStockFact { X = 2, Y = 4, Opened = true, Total = 200, Group = "재료" });
        inp.ObjFacts[(2, 4)] = new PlanObjectFact { InnerKnown = true, Inner = 200 };
        BasePlanMapTests.Obj(inp.Area, "ElectricityGenerator", "station", 6, 4);
        BasePlanMapTests.Obj(inp.Area, "ElectronicsTable", "station", 7, 4); // misfit: non-electric beside generator
        inp.Ledger.Note(7, 4, "ElectronicsTable", "Grok", "ai", inp.Now - 50000, 0, new[] { (0, 0) });

        var g = AIBasePlanMap.Build(inp);
        var ask = new BasePlanAsk { FarmTotal = 24 };
        var ctx = new BasePlanContext(g, ask);
        var objs = AIBasePlanMove.Objects(g);
        int elecN = objs.Find(o => o.Obj.id == "ElectronicsTable").N;

        string badDraft = Ans(
            "[{\"zone\":\"craft\",\"kind\":\"power_use\",\"from\":[-5,6],\"to\":[-5,6],\"front\":\"S\"}," +
            "{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[3,6],\"to\":[4,6],\"front\":\"S\"}]",
            farm: "[[-5,-5,-4,-4]]");
        var sBad = new BasePlanToolSession();
        string outBad = AIBasePlanTools.SimulatePlan(ctx, sBad, new Dictionary<string, object> { ["draft"] = badDraft, ["render_crop"] = false });
        var bad = Submit(ctx, badDraft).Scorecard;
        Verify(!sBad.DraftCommittable && !bad.Committable && bad.Accepted && bad.PathOk
               && bad.UnpoweredConsumers == 1 && bad.FarmRoom == 4 && !bad.FarmOk
               && bad.BoundaryLeaks == 1 && !bad.BoundaryClosed && bad.RemainingMisfits == 1
               && outBad.Contains("[수정 필요]") && outBad.Contains("미통전 전기 소비 시설")
               && outBad.Contains("밭 부족") && outBad.Contains("경계 미마감") && outBad.Contains("(0,11)")
               && outBad.Contains("미해결 동떨어진/꼬인 시설"),
            "R24 rejects an unpowered row, farm 4/24, one north leak (0,11) and one unmoved station", outBad);

        string goodDraft =
            "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-6,2,-2,6],[5,3,7,6]]}," +
            "{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[1,2,4,6]]}," +
            "{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-7,-6,1,-3]]}," +
            "{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[-7,-1,7,1]]}]," +
            "\"rows\":[{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[-6,6],\"to\":[-3,6],\"front\":\"S\"}," +
            "{\"zone\":\"craft\",\"kind\":\"power_use\",\"from\":[6,5],\"to\":[6,5],\"front\":\"N\"}," +
            "{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[1,6],\"to\":[4,6],\"front\":\"S\"}]," +
            "\"slots\":[],\"digs\":[],\"moves\":[{\"n\":" + elecN + ",\"to\":\"craft\",\"why\":\"발전기 옆 자리 비우기\"}]," +
            "\"walls\":[],\"doors\":[[0,10]],\"keep\":false,\"why\":\"clean\"}";
        var sGood = new BasePlanToolSession();
        string outGood = AIBasePlanTools.SimulatePlan(ctx, sGood, new Dictionary<string, object> { ["draft"] = goodDraft, ["render_crop"] = false });

        var commit = AIBasePlanTools.ExecuteBatch(ctx, sGood, "{\"action\":\"commit\"}");
        var good = commit.Scorecard;
        Verify(sGood.DraftCommittable && outGood.Contains("committable=true") && commit.Committed
               && good.PoweredConsumers == 1 && good.FarmRoom == 36 && good.BoundaryClosed && good.BoundaryDoors == 1
               && good.Access.Steps.ContainsKey((0, 11)) && good.MovesCount == 1 && good.RemainingMisfits == 0
               && good.Access.Walk(7, 4) && !good.Access.Walk(-6, 6),
            "R24 commit powers (6,5), keeps 36 farm tiles, opens the exit and moves the table from (7,4) to (-6,6)",
            outGood + commit.Error + commit.ToolOutput);
        var wrong = Submit(ctx, goodDraft.Replace("\"kind\":\"make\"", "\"kind\":\"smelt\""));
        Verify(!wrong.Scorecard.Committable && wrong.Verdict.Moves.Count == 0 && !wrong.Scorecard.Access.Walk(7, 4)
               && wrong.Scorecard.Access.Issues.Exists(s => s.Contains("예약 자리 없음") && s.Contains("ElectronicsTable") && s.Contains("(7,4)")),
            "R24 a smelting row cannot receive the table, the rejected move leaves it at (7,4)", wrong.ToolOutput);
    }

    static void R25_CropAndFarmConstruction()
    {
        string draft = Ans("[]", farm: "[[3,-5,3,-5],[5,-5,5,-5],[7,-5,7,-5]]");
        foreach (bool planted in new[] { true, false })
        {
            var inp = BasePlanMapTests.Room();
            BasePlanMapTests.Fill(inp.Area, 4, -5, 4, -5, '#');
            BasePlanMapTests.Fill(inp.Area, 6, -5, 6, -5, '#');
            if (planted)
            {
                BasePlanMapTests.Obj(inp.Area, "HeartBerryPlant", "plant", 5, -5);
                inp.Tiles[(5, -5)] = new PlanTile { Crop = true, Tilled = true };
            }
            var ctx = new BasePlanContext(AIBasePlanMap.Build(inp), new BasePlanAsk { FarmTotal = 3 });
            var baseline = Submit(ctx, draft).Scorecard;
            Verify(baseline.Committable && baseline.Access.Steps.ContainsKey((5, -5)) && baseline.FarmRoom == 3
                   && baseline.FarmRetained == (planted ? 1 : 0) && ctx.Grid.At(5, -5) == (planted ? 'p' : '.'),
                $"R25 planted={planted} all three farm tiles are usable and reachable", baseline.ToJson());
            foreach (bool door in new[] { false, true })
            {
                string kind = door ? "door" : "wall";
                var build = Submit(ctx, door ? Boundary(draft, doors: "[[5,-5]]") : Boundary(draft, walls: "[[5,-5]]"));
                var sc = build.Scorecard;
                if (planted)
                    Verify(sc.Accepted && !sc.Committable && !sc.PathOk && sc.FarmRoom == 3 && sc.BoundaryWalls + sc.BoundaryDoors == 0
                           && sc.Access.Issues.Exists(x => x.Contains("(5,-5)") && x.Contains("작물")),
                        $"R25 reject {kind} on crop (5,-5) with coordinates and keep its farm tile", build.ToolOutput);
                else
                    Verify(sc.PathOk && !sc.Committable && !sc.FarmOk && sc.FarmRoom == 2
                           && (door ? build.Verdict.Doors : build.Verdict.Walls).Contains((5, -5)) && sc.Access.Walk(5, -5) == door,
                        $"R25 accepted {kind} on bare plot (5,-5) reduces farm capacity to 2/3", build.ToolOutput);
            }
        }
    }

    static void R26_AccessToExistingFacilitiesAndDoors()
    {
        var inp = BasePlanMapTests.Room();
        BasePlanMapTests.Obj(inp.Area, "InventoryChest", "chest", 6, 5, 2);
        var ctx = new BasePlanContext(AIBasePlanMap.Build(inp));
        string draft = Ans("[]", store: "[[6,5,7,5]]");
        const string around = "[[5,5],[6,4,7,4],[6,6,7,6]";
        var usable = Submit(ctx, Boundary(draft, around + "]"));
        var trapped = Submit(ctx, Boundary(draft, around + ",[8,5]]"));
        Verify(usable.Scorecard.Committable && usable.Scorecard.Access.Steps.ContainsKey((8, 5))
               && !trapped.Scorecard.PathOk && !trapped.Scorecard.Committable
               && trapped.Scorecard.Access.Issues.Exists(s => s.Contains("InventoryChest") && s.Contains("곁칸")),
            "R26 a 2x1 chest filling its store stays usable from (8,5) until its last standing tile is walled off",
            $"usable={usable.ToolOutput} trapped={trapped.ToolOutput}");

        var passage = BasePlanMapTests.Room();
        BasePlanMapTests.Obj(passage.Area, "WoodDoor", "door", 11, 3);
        BasePlanMapTests.Fill(passage.Area, 12, 3, 12, 3, '.');
        BasePlanMapTests.AddRange(passage, 11, 3, 12, 3);
        var doors = new BasePlanContext(AIBasePlanMap.Build(passage));
        string inner = Ans("[]", store: "[[12,3,12,3]]");
        var through = Submit(doors, inner);
        var blocked = Submit(doors, Boundary(inner, "[[12,3]]"));
        Verify(through.Scorecard.Committable && through.Scorecard.Access.Inside.Contains((12, 3))
               && through.Scorecard.Access.Steps.ContainsKey((12, 3)) && through.Scorecard.Access.Summary().Contains("중문")
               && !blocked.Scorecard.Committable && !blocked.Scorecard.PathOk && blocked.Scorecard.DoorErrors == 1
               && blocked.Scorecard.Access.Issues.Exists(s => s.Contains("기존 문") && s.Contains("(11,3)")),
            "R26 detect obstruction behind existing door (11,3) into a one-tile inner room",
            through.Scorecard.Access?.Summary() + blocked.ToolOutput);
    }

    static void R27_ExcavationAndUnknownGround()
    {
        var inp = BasePlanMapTests.Room();
        BasePlanMapTests.Fill(inp.Area, 11, 2, 11, 2, '.');
        inp.Dug.Add((11, 2));
        inp.DigFacts.Remembered = new HashSet<(int, int)> { (11, 4) };
        var ctx = new BasePlanContext(AIBasePlanMap.Build(inp));
        string draft = Ans("[]", store: "[[9,2,11,4],[12,3,12,3]]",
            digs: "[{\"for\":\"store\",\"rects\":[[11,2,11,4],[11,3,12,3]]}]");
        var all = Submit(ctx, draft);
        var off = Submit(ctx, draft.Replace("\"for\":\"store\"", "\"for\":\"store\",\"user_walls\":false"));
        Verify(all.Scorecard.Committable && all.Verdict.DigTiles == 3
               && all.Verdict.Digs.SelectMany(d => d.tiles).ToHashSet().SetEquals(new[] { (11, 3), (12, 3), (11, 4) })
               && all.Verdict.UserWallTiles.SetEquals(new[] { (11, 4) }) && all.Scorecard.Access.Inside.Contains((11, 2))
               && all.Scorecard.Access.Steps.ContainsKey((12, 3)) && !all.Scorecard.Access.Walk(12, 4)
               && !off.Scorecard.Committable && off.Verdict.DigTiles == 2 && !off.Scorecard.Access.Walk(11, 4)
               && off.Verdict.DigSkips.Exists(s => s.X == 11 && s.Y == 4 && s.Why.Contains("기억")),
            "R27 count three unique new digs, omit old (11,2), keep (12,4) solid and protect (11,4) with user_walls=false",
            $"default={all.ToolOutput} {all.Scorecard.Access?.Summary()} off={off.ToolOutput}");

        void Deny(Action<BasePlanInput> setup, string reason, bool noCandidates = false)
        {
            var map = BasePlanMapTests.Room();
            setup(map);
            var here = new BasePlanContext(AIBasePlanMap.Build(map));
            var attempt = Submit(here, Ans("[]", store: "[[9,2,11,3]]", digs: "[{\"for\":\"store\",\"rects\":[[11,3,11,3]]}]"));
            string expand = noCandidates ? AIBasePlanTools.FindSites(here, new Dictionary<string, object> { ["kind"] = "expand" }) : "";
            Verify(attempt.Scorecard.Accepted && !attempt.Scorecard.Committable && attempt.Verdict.DigTiles == 0
                   && !attempt.Scorecard.Access.Walk(11, 3)
                   && attempt.Scorecard.Access.Issues.Exists(x => x.Contains("(11,3)") && x.Contains(reason))
                   && (!noCandidates || expand.Contains("굴착 후보 없음") && !expand.Contains("\"digs\"")),
                $"R27 rejected dig (11,3) leaves wall intact and reports {reason}", attempt.ToolOutput + expand);
        }
        Deny(i => i.NoDig = true, "캐기 꺼짐", true);
        Deny(i => i.FirstDesign = true, "첫 설계", true);
        Deny(i => i.DigFacts.WallData = null, "벽 자료 없음", true);
        Deny(i => i.DigFacts.BestDamage = 0, "도구 부족");
        Deny(i => i.DigFacts.Immune = new HashSet<(int, int)> { (11, 3) }, "보호 칸");
        Deny(i => i.Tiles[(10, 3)] = new PlanTile { Rail = true }, "레일 옆");
        Deny(i => i.Area.Set(11, 4, '~'), "물·용암·구덩이 옆");

        var unknown = BasePlanMapTests.Room();
        unknown.MaxMoveObjects = 40;
        unknown.OfflineAllMoves = true;
        unknown.Move = true;
        unknown.Area.Set(0, 9, '?');
        var check = Submit(new BasePlanContext(AIBasePlanMap.Build(unknown)), Ans("[]"));
        Verify(!check.Scorecard.Committable && !check.Scorecard.BoundaryClosed && check.Scorecard.BoundaryLeaks == 1
               && check.Verdict.BoundaryLeakSamples.Contains((0, 8)) && check.Scorecard.Access.Summary().Contains("미관측 1"),
            "R27 unknown ground north of (0,8) prevents a full redesign claiming natural closure", check.ToolOutput);
        var space = JsonSerializer.Deserialize<JsonElement>(check.Scorecard.ToJson()).GetProperty("space");
        Verify(new[] { "indoor", "no_dig_example", "added", "excluded", "net", "dug_inside" }
               .All(k => space.GetProperty(k).ValueKind == JsonValueKind.Null),
            "R27 unverified closure leaves indoor area and its comparison unknown", space.ToString());
    }

    static void R28_ReplayExpansionCandidates()
    {
        foreach (bool corridor in new[] { true, false })
        {
            var inp = BasePlanMapTests.Room();
            string use = corridor ? "path" : "make";
            var allowed = corridor ? new HashSet<(int, int)> { (11, 3), (12, 3), (13, 3), (13, 4) }
                                   : new HashSet<(int, int)> { (3, 9), (4, 9), (5, 9) };
            inp.DigFacts.ImmuneRead = new HashSet<(int, int)>(allowed);
            if (corridor)
            {
                BasePlanMapTests.Fill(inp.Area, 13, 5, 14, 6, '.');
                BasePlanMapTests.AddRange(inp, 13, 5, 14, 6);
            }
            var ctx = new BasePlanContext(AIBasePlanMap.Build(inp));
            var session = new BasePlanToolSession();
            string draft = Ans(BasePlanMapTests.StdRows);
            AIBasePlanTools.SimulatePlan(ctx, session, new Dictionary<string, object> { ["draft"] = draft });
            string request = "{\"tool\":\"find_sites\",\"args\":{\"kind\":\"expand\",\"count\":3,\"limit\":1,\"use\":\"" + use + "\"}}";
            string text = AIBasePlanTools.ExecuteBatch(ctx, session, request).ToolOutput;
            var candidates = text.Split('\n').Where(line => line.StartsWith("{", StringComparison.Ordinal)).ToList();
            Verify(candidates.Count == 1 && session.DraftCommittable && session.DraftRaw == draft,
                $"R28 {use} expansion supplies one replayable plan and preserves the prior validated draft", text);
            foreach (string raw in candidates)
            {
                var json = JsonSerializer.Deserialize<JsonElement>(raw);
                var requested = new HashSet<(int, int)>();
                foreach (var dig in json.GetProperty("digs").EnumerateArray())
                    foreach (var r in dig.GetProperty("rects").EnumerateArray())
                        for (int x = r[0].GetInt32(); x <= r[2].GetInt32(); x++)
                            for (int y = r[1].GetInt32(); y <= r[3].GetInt32(); y++) requested.Add((x, y));
                var replay = Submit(ctx, raw);
                var v = replay.Verdict;
                var sc = replay.Scorecard;
                Verify(sc.Committable && sc.BoundaryClosed && sc.OutsideZoneTiles == 0 && sc.DoorErrors == 0
                       && requested.Count > 0 && requested.IsSubsetOf(allowed) && requested.SetEquals(v.Digs.SelectMany(d => d.tiles))
                       && v.DigSkips.Count == 0 && text.Contains($"굴착 {requested.Count}칸") && sc.DigTiles == requested.Count
                       && v.ZoneTiles.TryGetValue("path", out var path) && path.Count > 0
                       && path.All(t => sc.Access.Inside.Contains(t) && sc.Access.Steps.ContainsKey(t)),
                    $"R28 {use} exact excavation rectangles, displayed cost, sealed room and reachable aisle agree after replay",
                    text + replay.Error + replay.ToolOutput);
                if (corridor)
                    Verify(requested.SetEquals(allowed) && ctx.StepOf(13, 5) == -1 && sc.Access.Steps.ContainsKey((13, 5))
                           && sc.NewDigAisles == 4 && !sc.Access.Walk(11, 4) && !sc.Access.Walk(12, 4),
                        "R28 four L-shaped digs reach (13,5) without cutting either extra wall in the bounding rectangle",
                        text + sc.ToJson());
                else
                    Verify(v.Rows.Count > 0 && v.Rows.Count == json.GetProperty("rows").GetArrayLength()
                           && v.Rows.All(row => row.Kind == "make" && row.Tiles().Count >= 3 && row.Tiles().All(t =>
                               v.Slots.Exists(s => s.Use == "make" && s.Covers(t.x, t.y)) &&
                               sc.Access.Steps.ContainsKey((t.x + BasePlanRow.Dx(row.Front), t.y + BasePlanRow.Dy(row.Front))))),
                        "R28 each advertised make row replays with at least three real slots and an open front for every slot",
                        text + sc.ToJson());
            }
        }
    }

    static void R29_ExplicitSlotDemand()
    {
        ToolBatchResult Extractors(int demand, bool spare = false, bool occupied = false)
        {
            var inp = BasePlanMapTests.Room();
            BasePlanMapTests.Obj(inp.Area, "ElectricityGenerator", "station", -6, 5);
            inp.Wires.Add((-5, 5));
            for (int i = 0; i < demand; i++) inp.ToPlace.Add(("SeedExtractor", 1, 1));
            var ctx = new BasePlanContext(AIBasePlanMap.Build(inp), new BasePlanAsk { SizeOf = item => (1, 1) });
            string rows = occupied ? "[]" : "[" + BasePlanMapTests.Row("craft", "power_use", -6, 6, spare ? -5 : -6, 6, 'N') + "]";
            string slot = "{\"item\":\"SeedExtractor\",\"x\":-6,\"y\":" + (occupied ? 5 : 6) + "}";
            return Submit(ctx, Ans(rows).Replace("\"slots\":[]", "\"slots\":[" + slot + "]"));
        }

        void CheckDemand(ToolBatchResult result, string item, int placed, int missing, string label)
        {
            var v = result.Verdict;
            var sc = result.Scorecard;
            bool Matches(OrderSimResult order) => order.Placed == placed && order.Unplaced == missing && order.Fallbacks == 0;
            Verify(sc.Accepted && v.Slots.Count(s => s.Item == item && s.State == BasePlanSlot.Free && s.ForMove == "") == placed
                   && v.Unplaced.Count == missing && v.Unplaced.All(s => s.Contains(item))
                   && Matches(sc.ForwardOrder) && Matches(sc.ReverseOrder),
                $"R29 {label} expects {placed} new {item} slots and {missing} missing in both orders",
                $"slots={string.Join(", ", v.Slots.Select(s => $"{s.Item} ({s.X},{s.Y}) {s.By} {s.ForMove}"))} " +
                $"missing={string.Join(", ", v.Unplaced)} {string.Join(", ", v.Warnings)} {sc.ToJson()}");
        }

        var one = Extractors(1);
        Verify(one.Scorecard.Committable && one.Scorecard.PoweredConsumers == 1
               && one.Verdict.Slots.Exists(s => s.Item == "SeedExtractor" && s.Use == "power_use" && s.Covers(-6, 6)),
            "R29 the named slot and overlapping power row at (-6,6) describe one powered extractor", one.ToolOutput);
        CheckDemand(one, "SeedExtractor", 1, 0, "explicit slot on a row");
        CheckDemand(Extractors(2), "SeedExtractor", 1, 1, "two requests sharing one explicit slot");
        CheckDemand(Extractors(2, spare: true), "SeedExtractor", 2, 0, "explicit slot plus a second row tile");
        var denied = Extractors(1, occupied: true);
        Verify(!denied.Scorecard.Committable && denied.Scorecard.Access.Issues.Exists(x => x.Contains("SeedExtractor") && x.Contains("(-6,5)")),
            "R29 the generator at (-6,5) blocks the requested extractor slot", denied.ToolOutput);
        CheckDemand(denied, "SeedExtractor", 0, 1, "rejected explicit slot");

        var tunnel = BasePlanMapTests.Room();
        BasePlanMapTests.Fill(tunnel.Area, 11, 3, 14, 3, '.');
        BasePlanMapTests.Obj(tunnel.Area, "WoodDoor", "door", 13, 3);
        BasePlanMapTests.AddRange(tunnel, 11, 3, 14, 3);
        tunnel.ToPlace.Add(("Furnace", 1, 1));
        var beforeDig = new BasePlanContext(AIBasePlanMap.Build(tunnel), new BasePlanAsk { SizeOf = item => (1, 1) });
        string detour = Ans("[]", craft: "[[10,3,11,4]]", digs: "[{\"for\":\"craft\",\"rects\":[[11,4,11,4]]}]");
        var cut = Submit(beforeDig, detour.Replace("\"slots\":[]", "\"slots\":[{\"item\":\"Furnace\",\"x\":10,\"y\":3}]"));
        Verify(cut.Verdict.DigTiles == 1 && cut.Verdict.Cuts.Exists(c => c.x == 10 && c.y == 3 && c.why.Contains("캐기 전")),
            "R29 remove the slot blocking the existing door before the bypass at (11,4) can be dug", cut.ToolOutput);
        CheckDemand(cut, "Furnace", 0, 1, "slot removed by the pre-dig access check");

        var move = BasePlanMapTests.Room();
        move.Move = true;
        BasePlanMapTests.Obj(move.Area, "Furnace", "station", -8, 4);
        move.ToPlace.Add(("Furnace", 1, 1));
        var moveCtx = new BasePlanContext(AIBasePlanMap.Build(move));
        string row = BasePlanMapTests.Row("craft", "smelt", -6, 6, -6, 6, 'S');
        var reserved = Submit(moveCtx, Ans("[" + row + "]").TrimEnd('}') + ",\"moves\":[{\"n\":1,\"to\":\"craft\"}]}");
        var v = reserved.Verdict;
        Verify(v.Moves.Count == 1 && v.Slots.Exists(s => s.Item == "Furnace" && s.By == "seen")
               && v.Slots.Exists(s => s.ForMove == v.Moves[0].Id && s.Covers(-6, 6)),
            "R29 the existing furnace owns the sole smelt tile through its move reservation",
            reserved.ToolOutput + string.Join(", ", v.Warnings));
        CheckDemand(reserved, "Furnace", 0, 1, "existing furnace and its reserved destination");
    }

    static void R30_ExistingPowerAndNewGenerators()
    {
        var inp = BasePlanMapTests.Room();
        BasePlanMapTests.Obj(inp.Area, "ElectricityGenerator", "station", -5, 5);
        var ctx = new BasePlanContext(AIBasePlanMap.Build(inp));
        string report = Submit(ctx, "{\"tool\":\"find_sites\",\"args\":{\"kind\":\"power\",\"limit\":8}}").ToolOutput;
        var lines = report.Split('\n');
        var extensions = lines.Where(s => s.Contains("[extend-powered]")).ToList();
        Verify(extensions.Count > 0 && extensions.All(line => !line.Contains("generator=")
                   && ctx.BasePowerNet.PoweredTiles.Any(t => line.Contains($"consumers=[[{t.x},{t.y}]]")))
               && lines.Any(s => s.Contains("[T-3]") && s.Contains("generator=[") && s.Contains("consumers=[[")),
            "R30 existing power offers only powered consumer tiles, new T-3 clusters retain generator coordinates", report);
    }

    static void R31_StockLinksByUse()
    {
        foreach (var (group, oreOpened) in new[] { ("재료", false), ("블록", true) })
        {
            var inp = BasePlanMapTests.Room();
            void Chest(int x, int y, string stock, bool opened)
            {
                BasePlanMapTests.Obj(inp.Area, "InventoryChest", "chest", x, y);
                inp.ChestStocks.Add(new ChestStockFact { X = x, Y = y, Group = stock, Opened = opened, Total = 10 });
            }
            Chest(-9, 5, "음식", true);
            Chest(9, 5, group, true);
            Chest(9, 7, "광물", oreOpened);
            string Row(string use, int x, int y) => BasePlanMapTests.Row("craft", use, x, y, x, y, 'S');
            string draft = Ans("[" + string.Join(",", Row("make", -7, 5), Row("make", 7, 5), Row("cook", -7, 3), Row("smelt", 7, 7)) + "]",
                craft: "[[-8,2,-5,7],[5,2,8,7]]", store: "[[-9,5,-9,5],[9,5,9,7]]");
            var ctx = new BasePlanContext(AIBasePlanMap.Build(inp));
            var sc = Submit(ctx, draft).Scorecard;
            string report = AIBasePlanTools.SimulatePlan(ctx, new BasePlanToolSession(), new Dictionary<string, object> { ["draft"] = draft });
            if (!JsonSerializer.Deserialize<JsonElement>(sc.ToJson()).TryGetProperty("stock_links", out var links))
            {
                Program.Check(false, "R31 missing scorecard.stock_links for " + group + "\n" + report);
                continue;
            }
            var issues = links.GetProperty("issues");
            bool Counts(string use, int checkedCount, int linked, int unknown) =>
                links.GetProperty(use).GetProperty("checked").GetInt32() == checkedCount
                && links.GetProperty(use).GetProperty("linked").GetInt32() == linked
                && links.GetProperty(use).GetProperty("unknown").GetInt32() == unknown;
            Verify(sc.Committable && sc.Real10Unmet == 0 && Counts("make", 2, 1, 0) && Counts("cook", 1, 1, 0)
                   && (oreOpened ? Counts("smelt", 1, 1, 0) : Counts("smelt", 0, 0, 1))
                   && issues.GetArrayLength() == 1 && issues[0].GetProperty("use").GetString() == "make"
                   && issues[0].GetProperty("x").GetInt32() == -7 && issues[0].GetProperty("y").GetInt32() == 5
                   && issues[0].GetProperty("reason").GetString() == "out_of_range"
                   && report.Contains("make 1/2") && report.Contains("(-7,5)") && report.Contains("10칸 밖"),
                $"R31 food supplies cook, {group} misses make (-7,5), smelt ore opened={oreOpened}, commit stays valid",
                links + "\n" + report);
        }
    }

    static void R32_RequiredItemMustFit()
    {
        var inp = BasePlanMapTests.Room();
        inp.ToPlace.Add(("WoodenWorkBench", 1, 1));
        var ctx = new BasePlanContext(AIBasePlanMap.Build(inp));
        string chest = BasePlanMapTests.Row("store", "chest", 2, 5, 2, 5, 'S');
        string bench = BasePlanMapTests.Row("craft", "make", -3, 5, -3, 5, 'S');
        foreach (bool supplied in new[] { false, true })
        {
            var res = Submit(ctx, Ans("[" + chest + (supplied ? "," + bench : "") + "]"));
            var sc = res.Scorecard;
            int missing = supplied ? 0 : 1;
            Verify(res.Verdict.Result == BasePlanVerdict.Kind.Accept && sc.PathOk && sc.SignalSolved && sc.Cuts == 0
                   && res.Verdict.Unplaced.Count == missing && res.Verdict.Unplaced.All(s => s.Contains("WoodenWorkBench"))
                   && sc.ForwardOrder.Unplaced == missing && sc.ReverseOrder.Unplaced == missing
                   && sc.ForwardOrder.Placed == 1 - missing && sc.ReverseOrder.Placed == 1 - missing
                   && sc.Committable == supplied,
                $"R32 accepted plan with {missing} unplaced workbenches in both orders expects committable={supplied}",
                $"unplaced={string.Join(", ", res.Verdict.Unplaced)} {sc.ToJson()} {res.ToolOutput}");
        }
    }

    static void R33_CompareExpansionSpace()
    {
        var inp = BasePlanMapTests.Room();
        inp.Move = true;
        inp.ToPlace.Add(("InventoryChest", 1, 1));
        var ctx = new BasePlanContext(AIBasePlanMap.Build(inp));
        var session = new BasePlanToolSession();
        string row = BasePlanMapTests.Row("store", "chest", 11, 3, 11, 5, 'W');
        string expanded = Boundary(Ans("[" + row + "]", store: "[[11,3,11,5]]",
            digs: "[{\"for\":\"store\",\"rects\":[[11,3,11,5]]}]"), walls: "[[10,-8]]");
        string Preview(string draft) => "{\"tool\":\"simulate_plan\",\"args\":{\"render_crop\":false,\"draft\":" + draft + "}}";
        AIBasePlanMap.PromptForArm(ctx.Grid, "combined", out string prefix, out _, ctx.Ask);
        var batch = AIBasePlanTools.ExecuteBatch(ctx, session, "{\"action\":\"tools\",\"calls\":[" +
            Preview(Ans(BasePlanMapTests.StdRows)) + "," + Preview(expanded) + ",{\"tool\":\"find_sites\",\"args\":{\"kind\":\"boundary\"}}]}");
        var candidates = batch.ToolOutput.Split('\n').Where(s => s.StartsWith("{", StringComparison.Ordinal)).ToList();
        Verify(batch.Status == "tools" && batch.CallsExecuted == 3 && batch.Verdict == null && !batch.Committed
               && candidates.Count > 0 && candidates.All(prefix.Contains) && session.DraftCommittable && batch.Scorecard?.DigTiles == 3,
            "R33 automatic boundary examples agree with the prepared map and preserve the last simulation", batch.ToolOutput);
        if (batch.Scorecard == null) return;
        var space = JsonSerializer.Deserialize<JsonElement>(batch.Scorecard.ToJson()).GetProperty("space");
        int N(string key) => space.GetProperty(key).GetInt32();
        var commit = AIBasePlanTools.ExecuteBatch(ctx, session, "{\"action\":\"commit\"}");
        Verify(commit.Committed && commit.Verdict.DigTiles == 3 && N("no_dig_example") == inp.Range.Count
               && N("indoor") == commit.Scorecard.Access.Inside.Count && N("added") == 3 && N("excluded") == 1
               && N("net") == N("added") - N("excluded") && N("net") == N("indoor") - N("no_dig_example")
               && N("dug_inside") == 3 && N("dug_fitted") == 1 && N("dug_reserve") == 2,
            "R33 final preview and commit add three indoor tiles, exclude one and distinguish one chest from two spare slots",
            space + "\n" + commit.Error + commit.ToolOutput);
    }

    static void R34_ElectricToPlaceStationRowFallback()
    {
        // BP-C1: electric ToPlace (power_src / power_use) with a legacy generic "station" row falls back cleanly (Unplaced=0, no turn 2).
        var inp = BasePlanMapTests.Room();
        inp.ToPlace.Add(("ElectricityGenerator", 1, 1));
        inp.ToPlace.Add(("TableSaw", 1, 1));
        var g = AIBasePlanMap.Build(inp);
        string rows = "[{\"zone\":\"craft\",\"kind\":\"station\",\"from\":[-6,6],\"to\":[-4,6],\"front\":\"S\"}," +
                      "{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[2,6],\"to\":[4,6],\"front\":\"S\"}]";
        var v = AIBasePlanRules.Check(g, Ans(rows));
        Verify(v.Result == BasePlanVerdict.Kind.Accept && v.Unplaced.Count == 0 && !v.NeedsTurn2
               && v.Slots.Exists(s => s.Item == "ElectricityGenerator")
               && v.Slots.Exists(s => s.Item == "TableSaw"),
            "R34 BP-C1: electric ToPlace falls back onto generic station row with Unplaced=0 and no turn 2",
            $"unplaced={string.Join(", ", v.Unplaced)} warnings={string.Join(" | ", v.Warnings)}");
    }

    static void R35_PowerSourceAndNormalDistanceMisfitZero()
    {
        // BP-C3: standalone generator > 10 tiles from chests and normal station within 10 tiles of a real chest (even manh > 12 from base) report 0 misfit.
        var a = AreaInput.Blank("r35", 0, 0, 24);
        BasePlanMapTests.Fill(a, -24, -24, 24, 24, '#', "Dirt");
        BasePlanMapTests.Fill(a, -10, -8, 18, 8, '.');
        var range = new HashSet<(int x, int y)>();
        for (int x = -10; x <= 18; x++) for (int y = -8; y <= 8; y++) range.Add((x, y));
        var inp = new BasePlanInput
        {
            Area = a, Range = range, DigFacts = BasePlanMapTests.Ready(),
            Move = true, Now = 1794800000, Ledger = new AIPlacedObjects(),
        };
        inp.PowerRoles["ElectricityGenerator"] = PowerRole.Source;
        inp.PowerRoles["Furnace"] = PowerRole.None;
        // Main base chest at (0, 3) activates rich misfit checks; secondary chest at (8, 0) serves station at (14, 0) (dist=6 <= 10, manh from base=14 > 12).
        BasePlanMapTests.Obj(a, "InventoryChest", "chest", 0, 3);
        inp.ChestStocks.Add(new ChestStockFact { X = 0, Y = 3, Opened = true, Total = 100, Group = "재료" });
        BasePlanMapTests.Obj(a, "InventoryChest", "chest", 8, 0);
        inp.ChestStocks.Add(new ChestStockFact { X = 8, Y = 0, Opened = true, Total = 50, Group = "광물" });
        // Standalone generator at (-9, -6): > 10 tiles from both chests, must NOT be misfit.
        BasePlanMapTests.Obj(a, "ElectricityGenerator", "station", -9, -6);
        inp.Ledger.Note(-9, -6, "ElectricityGenerator", "Claude", "ai", inp.Now - 50000, 0, new[] { (0, 0) });
        // Normal station at (14, 0): 6 tiles from chest (8, 0) (within 10), manh 14 from (0,0) -> must NOT be misfit.
        BasePlanMapTests.Obj(a, "Furnace", "station", 14, 0);
        inp.Ledger.Note(14, 0, "Furnace", "Claude", "ai", inp.Now - 50000, 0, new[] { (0, 0) });

        var g = AIBasePlanMap.Build(inp);
        var all = AIBasePlanMove.AllObjects(g);
        var gen = all.Find(o => o.Obj.id == "ElectricityGenerator");
        var fur = all.Find(o => o.Obj.id == "Furnace");
        var v = AIBasePlanRules.Check(g, Ans(BasePlanMapTests.StdRows));
        Verify(gen != null && gen.Misfit.Count == 0 && fur != null && fur.Misfit.Count == 0 && v.MovesLeft == 0,
            "R35 BP-C3: standalone generator (>10 from chests) and normal-distance furnace (<=10 from real chest, manh>12) have 0 misfits",
            $"gen=[{string.Join(",", gen?.Misfit ?? new List<string>())}] fur=[{string.Join(",", fur?.Misfit ?? new List<string>())}] movesLeft={v.MovesLeft}");
    }

    static void R36_ExtremeCoordOverflowAndMovedEmptyChestTenTiles()
    {
        // BP-C6 part 1: extreme int.MaxValue / int.MinValue coordinates terminate cleanly with no infinite loop or OverflowException.
        var inp = BasePlanMapTests.Room();
        var g = AIBasePlanMap.Build(inp);
        string extreme = "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-9,2,-2,7],[2147483647,0,2147483647,0],[-2147483648,0,-2147483648,0]]}," +
                         "{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[2,2,9,7]]}]," +
                         "\"rows\":[{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[-2147483648,0],\"to\":[2147483647,0],\"front\":\"S\"}," +
                         "{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[-6,6],\"to\":[-4,6],\"front\":\"S\"}," +
                         "{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[2,6],\"to\":[4,6],\"front\":\"S\"}]," +
                         "\"slots\":[{\"item\":\"station\",\"x\":2147483647,\"y\":0},{\"item\":\"station\",\"x\":-2147483648,\"y\":0}]," +
                         "\"digs\":[{\"for\":\"craft\",\"rects\":[[2147483647,0,2147483647,0],[-2147483648,0,-2147483648,0]]}]," +
                         "\"walls\":[[2147483647,0,2147483647,0],[-2147483648,0,-2147483648,0],{\"from\":[-2147483648,0],\"to\":[2147483647,0]}]," +
                         "\"doors\":[[2147483647,0],[-2147483648,0]],\"keep\":false,\"why\":\"extreme\"}";
        var vExt = AIBasePlanRules.Check(g, extreme);
        Verify(vExt.Result == BasePlanVerdict.Kind.Accept && vExt.Walls.Count == 0 && vExt.Doors.Count == 0,
            "R36 BP-C6: int.MaxValue / int.MinValue rects, walls, digs, rows, slots terminate safely without wrap or OverflowException",
            $"result={vExt.Result} error={vExt.Error} walls={vExt.Walls.Count}");

        // BP-C6 part 2: accepted move of an empty chest removes its source from realChests so it is not double-counted (source + dest).
        var mInp = BasePlanMapTests.Room();
        mInp.Move = true;
        mInp.Now = 1794800000;
        mInp.Ledger = new AIPlacedObjects();
        // Empty movable chest at (-9, 5) near west; permanent chest at (9, 5) on east.
        BasePlanMapTests.Obj(mInp.Area, "WoodenChest", "chest", -9, 5);
        mInp.ObjFacts[(-9, 5)] = new PlanObjectFact { InnerKnown = true, Inner = 0 };
        mInp.Ledger.Note(-9, 5, "WoodenChest", "Claude", "ai", mInp.Now - 50000, 0, new[] { (0, 0) });
        mInp.ChestStocks.Add(new ChestStockFact { X = -9, Y = 5, Opened = true, Total = 0, EmptyMovable60s = true });
        BasePlanMapTests.Obj(mInp.Area, "WoodenChest", "chest", 9, 5);
        mInp.ObjFacts[(9, 5)] = new PlanObjectFact { InnerKnown = true, Inner = 100 };
        mInp.ChestStocks.Add(new ChestStockFact { X = 9, Y = 5, Opened = true, Total = 100, Group = "재료" });
        var mg = AIBasePlanMap.Build(mInp);
        var moveObjs = AIBasePlanMove.Objects(mg);
        int emptyN = moveObjs.Find(o => o.X == -9 && o.Y == 5).N;
        // Move empty chest from (-9,5) to store row at (5,5); station at (-8,5) is 17 tiles from (9,5) and 13 tiles from (5,5) -> must NOT count vacated (-9,5)!
        string mPlan = "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-9,2,-5,7]]}," +
                       "{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[4,2,9,7]]}]," +
                       "\"rows\":[{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[-8,5],\"to\":[-8,5],\"front\":\"S\"}," +
                       "{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[5,5],\"to\":[5,5],\"front\":\"S\"}]," +
                       "\"slots\":[],\"digs\":[],\"moves\":[{\"n\":" + emptyN + ",\"to\":\"store\",\"why\":\"집결\"}],\"keep\":false,\"why\":\"move-empty\"}";
        var mv = AIBasePlanRules.Check(mg, mPlan);
        var tt = mv.TenTilesInfo;
        var st = tt?.Stations.Find(s => s.X == -8 && s.Y == 5);
        Verify(mv.Moves.Count == 1 && tt != null && tt.RealChestCount == 1 && tt.PlannedChestCount == 1
               && st != null && st.NearRealCount == 0 && st.NearTotalCount == 0 && tt.RealUnmet.Count == 1,
            "R36 BP-C6: moved empty chest excluded from source realChests and counted once at destination",
            $"moves={mv.Moves.Count} real={tt?.RealChestCount} planned={tt?.PlannedChestCount} stNear={st?.NearTotalCount} unmet={tt?.RealUnmet.Count}");
    }

    static void R37_CoreStepsSeedWalkAndPowerSitesDeterminism()
    {
        // R-3 part 1: 5x5 TheCore covering base point (0,0) and its 4 neighbors -> AIBasePlanSpace.Steps uses SeedWalk so open rooms are reachable.
        var inp = BasePlanMapTests.Room();
        BasePlanMapTests.Obj(inp.Area, "TheCore", "core", -2, -2, 5, 5);
        inp.Area.hasCore = true;
        inp.Area.coreX = 0; inp.Area.coreY = 0;
        var gCore = AIBasePlanMap.Build(inp);
        var steps = AIBasePlanSpace.Steps(gCore, (x, y) => gCore.Walkable(x, y));
        var space = AIBasePlanSpace.Read(gCore);
        Verify(steps.ContainsKey((3, 0)) && steps[(3, 0)] == 0 && steps.ContainsKey((5, 0)) && space.Rooms.Count > 0 && space.Rooms[0].Steps >= 0,
            "R37 R-3: Steps shares SeedWalk contract around 5x5 TheCore so rooms and candidates stay reachable",
            $"count={steps.Count} rooms={space.Rooms.Count} r0Steps={(space.Rooms.Count > 0 ? space.Rooms[0].Steps : -99)}");

        // R-3 part 2: FindPowerSites deterministically orders both existing powered tiles and new generator clusters by coordinates before limit.
        var pInp = BasePlanMapTests.Room();
        BasePlanMapTests.Obj(pInp.Area, "ElectricityGenerator", "station", -4, 4);
        BasePlanMapTests.Obj(pInp.Area, "ElectricityGenerator", "station", 4, 4);
        var pCtx = new BasePlanContext(AIBasePlanMap.Build(pInp));
        var a1 = AIBasePlanTools.FindPowerSites(pCtx, false, 1, "", 6);
        var a2 = AIBasePlanTools.FindPowerSites(pCtx, false, 1, "", 6);
        bool same = a1.Count == 6 && a1.Count == a2.Count
            && Enumerable.Range(0, a1.Count).All(i => a1[i].Pattern == a2[i].Pattern && a1[i].GenX == a2[i].GenX && a1[i].GenY == a2[i].GenY
                && a1[i].Consumers.SequenceEqual(a2[i].Consumers));
        // Existing powered tiles with equal RealChests10 (0) and equal Steps must be sorted by (x, y).
        var ext = a1.Where(c => c.Pattern == "extend-powered").ToList();
        bool extSorted = ext.Count >= 2;
        for (int i = 1; i < ext.Count && extSorted; i++)
        {
            var prev = ext[i - 1]; var cur = ext[i];
            if (prev.RealChests10 == cur.RealChests10 && prev.Steps == cur.Steps)
                extSorted &= prev.Consumers[0].x < cur.Consumers[0].x || (prev.Consumers[0].x == cur.Consumers[0].x && prev.Consumers[0].y <= cur.Consumers[0].y);
        }
        Verify(same && extSorted,
            "R37 R-3: FindPowerSites sorts existing and new power candidates deterministically by coordinates before limit truncation",
            $"count={a1.Count} ext={ext.Count} same={same} extSorted={extSorted}");
    }
}
