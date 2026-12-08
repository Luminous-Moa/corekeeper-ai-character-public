// CaptureTests — offline execution checks for AISmelt.Facts, AICook.Facts, and AIReportWorld.Facts.
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

public static class CaptureTests
{
    public static void Run()
    {
        TestSmeltCaptureCanDo();
        TestSmeltCaptureStations();
        TestCookCaptureReport();
        TestWorldGatherCapture();
        TestGearReadAndHeldShortageCapture();
    }

    static void TestSmeltCaptureCanDo()
    {
        AISmelt.Reset();
        var world = new World();
        var player = world.EntityManager.New();
        var liveEnt = world.EntityManager.New();
        var bar = new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);

        AISmelt.Now = 1000;
        AISmelt.OnStationRecipes = (_, id) => id == ObjectID.Furnace
            ? new[] { ObjectID.CopperBar, ObjectID.Glass, ObjectID.TinBar }
            : new[] { ObjectID.CopperBar };
        AISmelt.OnRecipe = (_, id, item) => item == ObjectID.CopperBar ? bar : null;
        AISmelt.OnUnsupportedWhy = (_, id, item) => item == ObjectID.Glass ? "태그 레시피" : null;
        AISmelt.OnSlotRoom = (_, e, slot, unit) => e == liveEnt && slot == 0 ? 777 : 0;
        AISmelt.OnMaterials = (k, mat) => (bag: 10, chests: 5, word: AIStockScope.NearSmeltLabel, unseen: "안을 모르는 상자 1개((2,3))");

        var known = new List<AISmelt.Known>();
        // Index 0: live furnace (live != null -> uses SlotRoom)
        known.Add(new AISmelt.Known
        {
            key = "station:Furnace@1,0",
            id = ObjectID.Furnace,
            tile = new int2(1, 0),
            live = new AISmelt.Live { entity = liveEnt },
            view = new SmeltView { Key = "station:Furnace@1,0", Station = "Furnace", InputItem = "CopperOre", InputN = 10, TimerLeft = 3f, Visible = true, SeenUnix = 1000 },
        });
        // Index 1: remembered furnace (live == null -> uses AISmeltRules.RememberedInputRoom)
        var memView = new SmeltView { Key = "station:SmelterKiln@2,0", Station = "SmelterKiln", InputItem = "CopperOre", InputN = 15, TimerLeft = 4f, Visible = false, SeenUnix = 996 };
        known.Add(new AISmelt.Known
        {
            key = "station:SmelterKiln@2,0",
            id = ObjectID.SmelterKiln,
            tile = new int2(2, 0),
            live = null,
            view = memView,
        });
        // Indices 2..6: total 7 stations to verify 6-station cap
        for (int i = 2; i < 7; i++)
        {
            known.Add(new AISmelt.Known
            {
                key = $"station:SmelterKiln@{i + 1},0",
                id = ObjectID.SmelterKiln,
                tile = new int2(i + 1, 0),
                live = null,
                view = null,
            });
        }

        var emptyRes = AISmelt.CaptureCanDo(world, player, null);
        var res = AISmelt.CaptureCanDo(world, player, known);
        int expectedMemRoom = AISmeltRules.RememberedInputRoom(memView, bar);

        Program.Check(emptyRes.Count == 0 && res.Count == 6 && !res.Exists(x => x.Key == "station:SmelterKiln@7,0"),
            "RC1 AISmelt.CaptureCanDo handles null input and truncates station list to top 6");

        var st0 = res[0];
        var supportedRow = st0.Rows.Find(r => r.Output == "CopperBar");
        var unsupportedRow = st0.Rows.Find(r => r.Output == "Glass");
        Program.Check(st0.Rows.Count == 2
            && supportedRow != null && supportedRow.UnsupportedWhy == null
            && unsupportedRow != null && unsupportedRow.UnsupportedWhy == "태그 레시피"
            && !st0.Rows.Exists(r => r.Output == "TinBar"),
            "RC2 AISmelt.CaptureCanDo emits UnsupportedWhy rows and skips null-why recipes");

        var st1 = res[1];
        var memRow = st1.Rows[0];
        Program.Check(AISmelt.SlotRoomCalls == 1
            && supportedRow.InputRoom == 777
            && memRow.InputRoom == expectedMemRoom
            && supportedRow.ChestWord == AIStockScope.NearSmeltLabel
            && supportedRow.Bag == 10 && supportedRow.Chests == 5
            && supportedRow.Unseen.Contains("(2,3)")
            && supportedRow.LeftNow > 0f && res[2].Rows[0].LeftNow == 0f,
            "RC3 AISmelt.CaptureCanDo branches live SlotRoom vs RememberedInputRoom and passes AIStockScope.NearSmeltLabel");
    }

    static void TestSmeltCaptureStations()
    {
        AISmelt.Reset();
        var world = new World();
        var bar = new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
        AISmelt.OnInputRecipe = (_, id, v) => v.InputItem == "CopperOre" ? bar : null;

        // One load matching a known station (not duplicated as FromLoadOnly) and one load-only station
        AISmelt.S.loads["station:Furnace@1,0"] = new SmeltLoad { Key = "station:Furnace@1,0", Output = "CopperBar", Input = "CopperOre", PerOutput = 5, Seconds = 4f, Expected = 2 };
        AISmelt.S.loads["station:Furnace@99,0"] = new SmeltLoad { Key = "station:Furnace@99,0", Output = "TinBar", Input = "TinOre", PerOutput = 5, Seconds = 4f, Expected = 3 };
        // Known station whose InputRecipe returns null so it falls back to SmeltLoad
        AISmelt.S.loads["station:Furnace@2,0"] = new SmeltLoad { Key = "station:Furnace@2,0", Output = "TinBar", Input = "TinOre", PerOutput = 5, Seconds = 4f, Expected = 2 };

        var known = new List<AISmelt.Known>();
        for (int i = 0; i < 7; i++)
        {
            string key = $"station:Furnace@{i + 1},0";
            string input = i == 1 ? "TinOre" : "CopperOre";
            known.Add(new AISmelt.Known
            {
                key = key,
                id = ObjectID.Furnace,
                tile = new int2(i + 1, 0),
                view = new SmeltView { Key = key, Station = "Furnace", InputItem = input, InputN = 10, OutputItem = "", OutputN = 0, TimerLeft = 2f, Visible = true, SeenUnix = 1000 },
            });
        }

        var stations = AISmelt.CaptureStations(world, known, 1000);
        int top6Count = 0;
        for (int i = 0; i < 6; i++) if (stations[i].InTop6 && !stations[i].FromLoadOnly) top6Count++;
        var seventh = stations[6];
        var loadOnly = stations.FindAll(s => s.FromLoadOnly);

        Program.Check(stations.Count == 8
            && top6Count == 6
            && seventh.Key == "station:Furnace@7,0" && !seventh.InTop6 && !seventh.FromLoadOnly && seventh.HasView
            && stations[1].PendingItem == "TinBar" && stations[1].Pending == 2
            && loadOnly.Count == 1 && loadOnly[0].Key == "station:Furnace@99,0" && loadOnly[0].Load?.Expected == 3,
            "RC4 AISmelt.CaptureStations marks top 6 InTop6=true, 7th InTop6=false, falls back to load recipe, and appends S.loads-only entries as FromLoadOnly=true");

        var wf = new ReportWorldFacts { Unix = 1000, Smelt = new SmeltStateFacts { Stations = stations } };
        string reportJson = AIReportWorld.SmeltStationsJson(wf, null, s => s);
        string bridgeJson = AIReportWorld.BridgeJson(wf, s => s);
        Program.Check(!reportJson.Contains("station:Furnace@7,0") && reportJson.Contains("station:Furnace@99,0")
            && bridgeJson.Contains("station:Furnace@7,0") && !bridgeJson.Contains("station:Furnace@99,0"),
            "RC5 CaptureStations output routes 7th observed station to BridgeJson and FromLoadOnly station to report text");
    }

    static void TestCookCaptureReport()
    {
        AICook.Reset();
        var world = new World();
        var player = world.EntityManager.New();

        AICook.Ingredients.Add(ObjectID.HeartBerry);
        AICook.Ingredients.Add(ObjectID.Mushroom);
        AICook.OnPredict = (a, b) =>
        {
            if (a == ObjectID.HeartBerry && b == ObjectID.Mushroom)
                return new AICook.Pair { better = true, cookedHunger = 40, rawA = 10, rawB = 10, label = "HeartBerry+Mushroom", why = "배고픔 이득" };
            if (a == ObjectID.Mushroom && b == ObjectID.Mushroom)
                return new AICook.Pair { better = true, cookedHunger = 25, rawA = 8, rawB = 8, label = "Mushroom+Mushroom", why = "괜찮음" };
            return null;
        };

        // Case A: HungerCD absent x bagFoodCount (1 vs 0) with another member's output in an in-view pot
        AICook.InViewPotsList = new List<AICook.PotView>
        {
            new AICook.PotView { tile = new int2(1, 2), outN = 2, Empty = true, Text = "CookingPot (1,2)", useKind = PotUseKind.Use, outputMine = false },
        };
        AIInventory.MainBag = new List<ContainedObjectsBuffer>();
        var invEmpty = new Dictionary<ObjectID, int>();

        var noCdWithBag = AICook.CaptureReport(world, player, invEmpty, bagFoodCount: 1, hungerFromObs: 10, nowUnix: 10000);
        var noCdEmptyBag = AICook.CaptureReport(world, player, invEmpty, bagFoodCount: 0, hungerFromObs: 10, nowUnix: 10000);

        // Case B: HungerCD present at boundary 74 (hungry) vs 75 (not hungry when bagFoodCount > 0)
        world.EntityManager.AddComponent<HungerCD>(player);
        var cdHungry = AICook.CaptureReport(world, player, invEmpty, bagFoodCount: 1, hungerFromObs: 74, nowUnix: 10000);
        var cdFull = AICook.CaptureReport(world, player, invEmpty, bagFoodCount: 1, hungerFromObs: 75, nowUnix: 10000);

        Program.Check(!noCdWithBag.CanCook && noCdWithBag.HasOutput
            && noCdEmptyBag.CanCook && noCdEmptyBag.HasOutput
            && cdHungry.CanCook && !cdFull.CanCook,
            "RC6 AICook.CaptureReport evaluates HungerCD presence x empty-bag rule and EatBelow boundary");

        // Case C: SelectCookPairs full-bag-only vs split main slots + MemPots Avoid/AgoText formatting
        AICook.InViewPotsList = new List<AICook.PotView>
        {
            new AICook.PotView { tile = new int2(4, 4), outN = 0, Empty = true, Text = "CookingPot (4,4)", useKind = PotUseKind.Use, outputMine = false },
        };
        AICook.S.pots["pot:sec"] = new AICook.PotMem { tile = new int2(1, 1), seenUnix = 9955, last = "비어 있음", avoid = "" };
        AICook.S.pots["pot:min"] = new AICook.PotMem { tile = new int2(2, 2), seenUnix = 9700, last = "출력 CookedSoup 1", avoid = "피할 구역", outN = 0, busy = true };
        AICook.S.pots["pot:hr"] = new AICook.PotMem { tile = new int2(3, 3), seenUnix = 2800, last = "비어 있음", avoid = "", busy = false };

        var fullBagInv = new Dictionary<ObjectID, int>
        {
            [ObjectID.HeartBerry] = 2,
            [ObjectID.Mushroom] = 2,
            [ObjectID.Wood] = 10, // non-ingredient must be filtered out
        };
        // Full bag has pair, main slots empty -> BestText populated, CanCook stays false
        AIInventory.MainBag = new List<ContainedObjectsBuffer>();
        var bagOnlyRes = AICook.CaptureReport(world, player, fullBagInv, bagFoodCount: 1, hungerFromObs: 80, nowUnix: 10000);

        // Split same ingredient across two main slots (1 + 1) -> hasValidMainPair true -> CanCook true
        AIInventory.MainBag = new List<ContainedObjectsBuffer>
        {
            new ContainedObjectsBuffer { objectID = ObjectID.Mushroom, amount = 1 },
            new ContainedObjectsBuffer { objectID = ObjectID.Mushroom, amount = 1 },
        };
        var mainSplitRes = AICook.CaptureReport(world, player, new Dictionary<ObjectID, int> { [ObjectID.Mushroom] = 2 }, bagFoodCount: 1, hungerFromObs: 80, nowUnix: 10000);

        var memSec = bagOnlyRes.MemPots.Find(m => m.X == 1 && m.Y == 1);
        var memMin = bagOnlyRes.MemPots.Find(m => m.X == 2 && m.Y == 2);
        var memHr = bagOnlyRes.MemPots.Find(m => m.X == 3 && m.Y == 3);

        Program.Check(bagOnlyRes.Ingredients.Count == 2
            && bagOnlyRes.BestText == "HeartBerry+Mushroom x2" && bagOnlyRes.BestWhy == "배고픔 이득"
            && !bagOnlyRes.CanCook
            && mainSplitRes.BestText == "Mushroom+Mushroom x1" && mainSplitRes.CanCook
            && memSec != null && memSec.AgoText == "45초 전" && memSec.Avoid == ""
            && memMin != null && memMin.AgoText == "5분 전" && memMin.Avoid == "피할 구역"
            && memHr != null && memHr.AgoText == "2시간 전",
            "RC7 AICook.CaptureReport distinguishes full-bag vs main-slot cook pairs, filters non-ingredients, and formats MemPots AgoText/Avoid");
    }

    static void TestWorldGatherCapture()
    {
        var world = new World();
        var player = world.EntityManager.New();

        // 1. CaptureNearStationKeys
        var nearKeys = AIReportWorldGather.CaptureNearStationKeys(new List<AICraft.Station>
        {
            new AICraft.Station { id = ObjectID.Furnace, pos = new float3(3.7f, 0f, -2.2f) },
            new AICraft.Station { id = ObjectID.WoodenWorkBench, pos = new float3(0.1f, 0f, 5.9f) },
        });
        Program.Check(AIReportWorldGather.CaptureNearStationKeys(null).Count == 0
            && nearKeys.Count == 2
            && nearKeys[0] == "station:Furnace@4,-2"
            && nearKeys[1] == "station:WoodenWorkBench@0,6",
            "RC8 AIReportWorldGather.CaptureNearStationKeys maps station positions through AIBody.TileOf (math.round) into station keys");

        // 2. CaptureFoodSources (visible + learned drops + dropped items -> gather dedup)
        AIMemory.LoadCalls = 0;
        AIFood.HungerMap = new Dictionary<ObjectID, int>
        {
            [ObjectID.Mushroom] = 10,
            [ObjectID.HeartBerry] = 12,
            [ObjectID.GlowTulip] = 8,
            [ObjectID.Wood] = 0,
        };
        AIFoodSource.Entries = new List<AIFoodSource.Entry>
        {
            new AIFoodSource.Entry { info = new AIFoodSource.Info { food = ObjectID.Mushroom }, how = "땅에 난 Mushroom", pos = new float3(4f, 0f, -7f), dist = 5.4f },
        };
        AIDrops.Entries = new List<AIDrops.Entry>
        {
            new AIDrops.Entry { source = AIDrops.RootSource, item = ObjectID.HeartBerry },
            new AIDrops.Entry { source = (int)ObjectID.HeartBerryPlant, item = ObjectID.Mushroom }, // duplicate food id for gather dedup
            new AIDrops.Entry { source = (int)ObjectID.HeartBerryPlant, item = ObjectID.Wood }, // HungerAdd <= 0 skipped
        };
        var obs = new AIObservation
        {
            pos = new float3(0f, 0f, 0f),
            hunger = 65,
            items = new List<AIObservation.DropItem>
            {
                new AIObservation.DropItem { id = ObjectID.GlowTulip, amount = 2, dist = 3.1f },
                new AIObservation.DropItem { id = ObjectID.Wood, amount = 5, dist = 2.0f },
            },
        };
        var gather = new List<string>();
        AIReportWorldGather.CaptureFoodSources(world, player, obs, gather, out var vis, out var drp, out var lrn, out bool visFail, out bool lrnFail);
        Program.Check(AIMemory.LoadCalls == 1
            && !visFail && !lrnFail
            && vis.Count == 1 && vis[0].How == "땅에 난 Mushroom"
            && lrn.Count == 2 && lrn[0].Source == "bigRoot" && lrn[0].Item == "HeartBerry" && lrn[1].Source == "HeartBerryPlant"
            && drp.Count == 1 && drp[0].Id == "GlowTulip" && drp[0].Hunger == 8
            && gather.Count == 3 && gather.Contains("Mushroom") && gather.Contains("HeartBerry") && gather.Contains("GlowTulip"),
            "RC9 AIReportWorldGather.CaptureFoodSources gathers visible, learned (including bigRoot), and dropped foods and deduplicates gather IDs");

        // Isolated failure flags: visible exception leaves learned intact, learned exception leaves visible intact
        var gatherVisErr = new List<string>();
        AIFoodSource.OnVisible = () => throw new InvalidOperationException("vis boom");
        AIReportWorldGather.CaptureFoodSources(world, player, obs, gatherVisErr, out var visE, out _, out var lrnE, out bool vfE, out bool lfE);
        AIFoodSource.OnVisible = null;
        var gatherLrnErr = new List<string>();
        AIDrops.OnSeen = () => throw new InvalidOperationException("lrn boom");
        AIReportWorldGather.CaptureFoodSources(world, player, obs, gatherLrnErr, out var visL, out _, out var lrnL, out bool vfL, out bool lfL);
        AIDrops.OnSeen = null;
        Program.Check(vfE && !lfE && visE.Count == 0 && lrnE.Count == 2
            && !vfL && lfL && visL.Count == 1 && lrnL.Count == 0,
            "RC9b CaptureFoodSources isolates visible vs learned failures independently");
        AIPlayerSpikeMod.Errors.Clear();

        // 3. CapturePlaces (pot-tile station dedup, craft vs maintenance vs non-station, main vs outpost InMain, ores, water, farm)
        AIPlaceGoal.CraftStations = new HashSet<ObjectID> { ObjectID.WoodenWorkBench };
        AIBasePlanPlace.OnInMain = t => t.x <= 10;
        AIEdge.PlanActive = true;
        AIFarm.FieldTilesList = new List<int2> { new int2(3, 4), new int2(10, 0) };
        AIMemory.Ores = new List<(int2, AIMemory.Ore)>
        {
            (new int2(12, -3), new AIMemory.Ore { ore = ObjectID.CopperOre, seenUnix = 950 }),
        };
        AIFarm.KnownWaterTiles = new List<int2> { new int2(0, 6), new int2(0, 8) };

        var rfPlaces = new ReportFacts
        {
            O = new AIObservation { pos = new float3(0f, 0f, 0f) },
            BaseText = "(-5,0)",
            BaseTile = new int2(-5, 0),
            StandingBase = ("base:2", false, 20, 0),
            WorldBases = new List<(string id, bool main, int x, int y, long unix, string by)>
            {
                ("base", true, -5, 0, 100, ""),
                ("base:2", false, 20, 0, 200, "Claude"),
            },
            KnownPots = new List<AICook.PotMem>
            {
                new AICook.PotMem { id = ObjectID.CookingPot, tile = new int2(2, 0), seenUnix = 980, avoid = "보스" },
            },
            MemoryStations = new List<AIMemory.Station>
            {
                new AIMemory.Station { id = ObjectID.WoodenWorkBench, tile = new int2(2, 0), seenUnix = 980 }, // same tile as pot -> excluded
                new AIMemory.Station { id = ObjectID.Torch, tile = new int2(3, 0), seenUnix = 980 }, // not craft/maintenance -> excluded
                new AIMemory.Station { id = ObjectID.WoodenWorkBench, tile = new int2(4, 0), seenUnix = 970 }, // main base craft station
                new AIMemory.Station { id = ObjectID.SalvageAndRepairStation, tile = new int2(22, 0), seenUnix = 960 }, // outpost maintenance facility
            },
        };
        var placesSnap = AIReportWorldGather.CapturePlaces(world, rfPlaces);
        Program.Check(placesSnap.EdgePlanActive
            && placesSnap.Outposts.Count == 1 && placesSnap.Outposts[0].Id == "base:2" && placesSnap.Outposts[0].By == "Claude"
            && placesSnap.FarmCount == 2 && Math.Abs(placesSnap.FarmMinDist - 5f) < 0.01f
            && placesSnap.Pots.Count == 1 && placesSnap.Pots[0].InMain && placesSnap.Pots[0].Avoid == "보스"
            && placesSnap.Stations.Count == 2
            && placesSnap.Stations[0].Id == "WoodenWorkBench" && placesSnap.Stations[0].X == 4 && placesSnap.Stations[0].InMain
            && placesSnap.Stations[1].Id == "SalvageAndRepairStation" && placesSnap.Stations[1].X == 22 && !placesSnap.Stations[1].InMain
            && placesSnap.Ores.Count == 1 && placesSnap.Ores[0].Ore == "CopperOre"
            && placesSnap.Waters.Count == 2,
            "RC10 AIReportWorldGather.CapturePlaces excludes pot-tile and non-facility stations, separates main vs outpost InMain, and captures ores/water/farm");

        // 4. WorldFactsGather (FarmFacts EmptyAll with/without plan, SeedsInChests = AIReportStock.FarmSeedsCount, CanHome/CanStore/CanCook)
        var pf = new BasePlanFarm { Total = 2 };
        pf.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 2 });
        var pvInput = new FarmPlanViewInput { Farm = pf };
        pvInput.Seeds["HeartBerrySeed"] = 2;
        pvInput.Tiles.Add(new FarmPlanTile { X = 0, Y = 0, Seed = "HeartBerrySeed", InView = true, Tilled = true, Mine = false });
        var planView = FarmPlanView.Make(pvInput);

        var stockWithData = new ReportStockFacts
        {
            FarmSeedsInChests = 19,
            BagStorable = new List<StockBagStorable> { new StockBagStorable { Item = "CopperOre", Count = 4 } },
            PlaceChests = new List<StockPlaceChestRow>
            {
                new StockPlaceChestRow { Key = "chest:InventoryChest@2,0", Dist = 2f, Text = "chest:InventoryChest@2,0 공용 상자, 2칸" },
            },
        };
        var rfWithPlan = new ReportFacts
        {
            Unix = 5000,
            O = new AIObservation { pos = new float3(20f, 0f, 0f), hunger = 60 },
            BaseTile = new int2(0, 0), // dist 20 > StandArrive -> CanHome = true
            Host = new float3(26f, 0f, 8f), // dist 10
            PlacesSnap = new PlacesFacts(),
            Stock = stockWithData,
            CookSnap = new CookFacts { CanCook = true, HasOutput = true },
            FarmWaterKnown = 42,
            FarmPlanText = "밭 계획",
            Farm = new AIFarm.Snap
            {
                plots = 10,
                inView = 8,
                empty = new List<int2> { new int2(0, 0) },
                emptyAll = new List<int2> { new int2(0, 0), new int2(1, 0), new int2(2, 0) },
                growing = new List<int2> { new int2(3, 0) },
                dry = new List<int2>(),
                ripe = new List<int2> { new int2(4, 0) },
                nextRipe = 12.6f,
                seeds = new List<(ObjectID, int)> { (ObjectID.HeartBerrySeed, 5) },
                hoe = ObjectID.WoodHoe,
                can = ObjectID.WaterCan,
                water = 40,
                waterMax = 100,
                plan = planView,
            },
        };
        var wfWithPlan = AIReportWorldGather.WorldFactsGather(rfWithPlan);

        var rfNoPlan = new ReportFacts
        {
            Unix = 5000,
            O = new AIObservation { pos = new float3(0.5f, 0f, 0f), hunger = 70 },
            BaseTile = new int2(0, 0), // dist 0.5 <= StandArrive (0.7) -> CanHome = false
            Host = new float3(1f, 0f, 0f),
            Stock = new ReportStockFacts { FarmSeedsInChests = 11 }, // empty BagStorable -> CanStore = false
            CookSnap = new CookFacts { CanCook = false },
            CanFarmWhy = "할 일 없음",
            Farm = new AIFarm.Snap
            {
                plots = 4,
                inView = 4,
                empty = new List<int2> { new int2(0, 0) },
                emptyAll = new List<int2> { new int2(0, 0), new int2(1, 0) },
                plan = null,
            },
        };
        var wfNoPlan = AIReportWorldGather.WorldFactsGather(rfNoPlan);

        var rfNullFarm = new ReportFacts
        {
            Unix = 5000,
            O = new AIObservation { pos = new float3(0f, 0f, 0f), hunger = 70 },
            BaseTile = new int2(0, 0),
            Stock = new ReportStockFacts { FarmSeedsInChests = 7 },
            Farm = null,
            CanFarmWhy = "밭 없음",
            CookSnap = null,
        };
        var wfNullFarm = AIReportWorldGather.WorldFactsGather(rfNullFarm);

        Program.Check(wfWithPlan.Farm.EmptyAll == 3
            && wfWithPlan.Farm.CanFarm
            && wfWithPlan.Farm.SeedsInChests == AIReportStock.FarmSeedsCount(stockWithData)
            && wfWithPlan.Farm.NextRipeSeconds == 13
            && wfWithPlan.HostDistance == 10
            && wfWithPlan.Places.ChestLines.Count == 1
            && wfWithPlan.CanDo.CanHome && wfWithPlan.CanDo.CanStore && wfWithPlan.CanDo.CanCook
            && wfNoPlan.Farm.EmptyAll == -1 && !wfNoPlan.Farm.CanFarm
            && wfNoPlan.Farm.SeedsInChests == 11
            && !wfNoPlan.CanDo.CanHome && !wfNoPlan.CanDo.CanStore && !wfNoPlan.CanDo.CanCook
            && wfNullFarm.Farm.SeedsInChests == 7 && !wfNullFarm.Farm.CanFarm && !wfNullFarm.CanDo.CanCook
            && AIPlayerSpikeMod.Errors.Count == 0,
            "RC11 AIReportWorldGather.WorldFactsGather sets FarmFacts CanFarm and EmptyAll, SeedsInChests from AIReportStock.FarmSeedsCount, and CanHome/CanStore/CanCook");

        // Per-station exception isolation in AISmelt.CaptureCanDo & CaptureStations
        AISmelt.Reset();
        var sList = new List<AISmelt.Known>();
        for (int i = 0; i < 8; i++)
            sList.Add(new AISmelt.Known { key = $"station:Furnace@{i},0", id = ObjectID.Furnace, tile = new int2(i, 0), view = new SmeltView { InputItem = "CopperOre", InputN = 5 } });
        AISmelt.OnStationRecipes = (sw, sid) => new[] { ObjectID.CopperBar };
        AISmelt.OnRecipe = (sw, sid, sit) => new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
        AISmelt.OnMaterials = (sk, smat) => sk.key == "station:Furnace@2,0" ? throw new InvalidOperationException("bad smelt") : (10, 0, "", "");
        AISmelt.OnInputRecipe = (sw, sid, sv) => new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
        var cdIso = AISmelt.CaptureCanDo(world, player, sList);
        AISmelt.OnInputRecipe = (sw, sid, sv) => sv == sList[6].view ? throw new InvalidOperationException("7th fail") : new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
        var stIso = AISmelt.CaptureStations(world, sList, 1000);
        Program.Check(cdIso.Count == 5 && !cdIso.Exists(x => x.Key == "station:Furnace@2,0")
            && stIso.Count == 7 && stIso.FindAll(x => x.InTop6).Count == 6 && !stIso.Exists(x => x.Key == "station:Furnace@6,0"),
            "RC12 AISmelt.CaptureCanDo and CaptureStations isolate per-station exceptions without dropping healthy stations");
        AIPlayerSpikeMod.Errors.Clear();
    }

    static void TestGearReadAndHeldShortageCapture()
    {
        AIInventory.Reset();
        PugDatabase.Reset();
        AIMaintenance.Reset();
        PugDatabase.InfoMap[ObjectID.CopperMiningPick] = new ObjectInfo { isStackable = false, objectType = ObjectType.MiningPick };
        PugDatabase.InfoMap[ObjectID.CopperHelm] = new ObjectInfo { isStackable = false, objectType = ObjectType.Helm };
        PugDatabase.InfoMap[ObjectID.Wood] = new ObjectInfo { isStackable = true, objectType = ObjectType.NonUsable };
        PugDatabase.DurabilityMap[ObjectID.CopperMiningPick] = 90;
        PugDatabase.DurabilityMap[ObjectID.CopperHelm] = 100;

        // 1. Missing ContainedObjectsBuffer -> TryRead false, Inventory == null, BridgeJson has_damaged_gear: null
        var world = new World();
        var playerNoBuf = world.EntityManager.New();
        bool readNoBuf = AIGearState.TryRead(world, playerNoBuf, out var itemsNoBuf);
        var rfNoBuf = new ReportFacts { Unix = 1000, O = new AIObservation(), GearItems = itemsNoBuf };
        var gearNoBuf = AIMaintenance.GearFactsGather(world, playerNoBuf, rfNoBuf);
        string jsonNoBuf = AIReportGear.BridgeJson(gearNoBuf, s => s);
        Program.Check(!readNoBuf && itemsNoBuf == null && gearNoBuf.Inventory == null && jsonNoBuf.Contains("\"has_damaged_gear\":null"),
            "RC13 missing ContainedObjectsBuffer yields TryRead=false, Inventory=null, and has_damaged_gear:null");

        // Even if a non-null empty item list is passed while ContainedObjectsBuffer is absent, ReadInventorySnapshot returns null
        var gearMissingBufDirect = AIMaintenance.GearFactsGather(world, playerNoBuf, new ReportFacts { Unix = 1000, O = new AIObservation(), GearItems = new List<GearItem>() });
        Program.Check(gearMissingBufDirect.Inventory == null,
            "RC13b ReadInventorySnapshot returns null when ContainedObjectsBuffer is absent");

        // 2. Completely readable healthy bag -> Inventory != null, has_damaged_gear: false
        var player = world.EntityManager.New();
        var buf = new DynamicBuffer<ContainedObjectsBuffer>();
        buf.Add(new ContainedObjectsBuffer { objectID = ObjectID.CopperMiningPick, amount = 90 });
        buf.Add(new ContainedObjectsBuffer { objectID = ObjectID.Wood, amount = 10 });
        buf.Add(new ContainedObjectsBuffer { objectID = ObjectID.CopperHelm, amount = 100 });
        world.EntityManager.PutBuffer(player, buf);
        AIInventory.GearSlotsList = new List<(string, int, ObjectType)> { ("head", 2, ObjectType.Helm) };

        bool readHealthy = AIGearState.TryRead(world, player, out var itemsHealthy);
        var gearHealthy = AIMaintenance.GearFactsGather(world, player, new ReportFacts { Unix = 1000, O = new AIObservation(), GearItems = itemsHealthy });
        string jsonHealthy = AIReportGear.BridgeJson(gearHealthy, s => s);
        Program.Check(readHealthy && gearHealthy.Inventory != null && !gearHealthy.Inventory.HasDamagedGear && jsonHealthy.Contains("\"has_damaged_gear\":false"),
            "RC14 completely readable healthy bag yields has_damaged_gear:false");

        // 3. Valid slot read failure in main bag or gear slots -> Inventory == null, has_damaged_gear: null
        AIInventory.OnReadFailSlot = slot => slot == 1;
        var gearMainFail = AIMaintenance.GearFactsGather(world, player, new ReportFacts { Unix = 1000, O = new AIObservation(), GearItems = itemsHealthy });
        AIInventory.OnReadFailSlot = slot => slot == 2;
        var gearWornFail = AIMaintenance.GearFactsGather(world, player, new ReportFacts { Unix = 1000, O = new AIObservation(), GearItems = itemsHealthy });
        AIInventory.OnReadFailSlot = null;
        AIInventory.OnGearSlots = (_, __) => throw new InvalidOperationException("gear slots read error");
        var gearSlotsEx = AIMaintenance.GearFactsGather(world, player, new ReportFacts { Unix = 1000, O = new AIObservation(), GearItems = itemsHealthy });
        AIInventory.OnGearSlots = null;
        Program.Check(gearMainFail.Inventory == null && AIReportGear.BridgeJson(gearMainFail, s => s).Contains("\"has_damaged_gear\":null")
            && gearWornFail.Inventory == null && AIReportGear.BridgeJson(gearWornFail, s => s).Contains("\"has_damaged_gear\":null")
            && gearSlotsEx.Inventory == null && AIReportGear.BridgeJson(gearSlotsEx, s => s).Contains("\"has_damaged_gear\":null"),
            "RC15 main-slot read failure, gear-slot read failure, and GearSlots exception all yield Inventory=null and has_damaged_gear:null");

        // 4. Bag with damaged item -> Inventory != null, has_damaged_gear: true
        buf[0] = new ContainedObjectsBuffer { objectID = ObjectID.CopperMiningPick, amount = 10 };
        bool readDamaged = AIGearState.TryRead(world, player, out var itemsDamaged);
        var gearDamaged = AIMaintenance.GearFactsGather(world, player, new ReportFacts { Unix = 1000, O = new AIObservation(), GearItems = itemsDamaged });
        string jsonDamaged = AIReportGear.BridgeJson(gearDamaged, s => s);
        Program.Check(readDamaged && gearDamaged.Inventory != null && gearDamaged.Inventory.HasDamagedGear && jsonDamaged.Contains("\"has_damaged_gear\":true"),
            "RC16 bag with worn item yields has_damaged_gear:true");

        // 5. Production ReadMaintenanceState carries shortage for matching held maintenance step under LastHide without leaking LastResult text
        var owner = AIAgent.Cur = new AIAgent { Name = "cap-tester" };
        var shortMatch = new MaintenanceShortageFact
        {
            GoalRev = 3,
            Mode = "repair",
            TargetItemId = "CopperMiningPick",
            TargetSlot = 14,
            Items = new List<ShortageItemFact> { new ShortageItemFact { ItemId = "ScrapPart", Need = 1, Have = 0, Lack = 1 } },
        };
        AIMaintenance.States[owner] = new AIMaintenance.State
        {
            LastResult = "수리 재료 부족 문장",
            LastResultRev = 3,
            LastShortage = shortMatch,
        };
        var heldGoal = new GoalFacts
        {
            Steps = new List<SideStep>
            {
                new SideStep { At = "held", Do = "maintain", Mode = "repair", Item = "CopperMiningPick", Slot = 14 },
                new SideStep { At = "left", Do = "home", Slot = -1 },
            },
        };
        var rfHeldMatch = new ReportFacts
        {
            Unix = 1000,
            O = new AIObservation(),
            GearItems = itemsDamaged,
            MaintUse = AIMaintenanceRules.LastHide,
            Goal = heldGoal,
        };
        var gearHeldMatch = AIMaintenance.GearFactsGather(world, player, rfHeldMatch);

        var shortWrongSlot = shortMatch.Clone(); shortWrongSlot.TargetSlot = 5;
        AIMaintenance.States[owner].LastShortage = shortWrongSlot;
        var gearHeldWrongSlot = AIMaintenance.GearFactsGather(world, player, rfHeldMatch);

        var shortWrongMode = shortMatch.Clone(); shortWrongMode.Mode = "upgrade";
        AIMaintenance.States[owner].LastShortage = shortWrongMode;
        var gearHeldWrongMode = AIMaintenance.GearFactsGather(world, player, rfHeldMatch);

        Program.Check(gearHeldMatch.Maintenance.LastResult == ""
            && gearHeldMatch.Shortage != null && gearHeldMatch.Shortage.TargetSlot == 14 && gearHeldMatch.Shortage.Mode == "repair" && gearHeldMatch.Shortage.Items.Count == 1
            && gearHeldWrongSlot.Shortage == null
            && gearHeldWrongMode.Shortage == null,
            "RC17 production ReadMaintenanceState carries shortage for matching held maintenance step under LastHide, keeps LastResult hidden, and rejects wrong slot/mode");

        AIInventory.Reset();
        PugDatabase.Reset();
        AIMaintenance.Reset();
    }
}
