// SideFactsDumpTool — emits raw BridgeJson outputs from all five C# side-fact producers
// (goal, gear, stock, vitals, world) for offline C# <-> JS round-trip verification.
using System;
using System.Collections.Generic;

public static class SideFactsDumpTool
{
    public static int Run()
    {
        Func<string, string> esc = AIReportStock.Esc;

        string goalOk = AIReportGoal.BridgeJson(BuildGoalOk(), esc);
        string gearOk = AIReportGear.BridgeJson(BuildGearOk(), esc);
        string stockOk = AIReportStock.BridgeJson(BuildStockOk());
        string vitalsOk = AIReportVitals.BridgeJson(BuildVitalsOk(), esc);
        string worldOk = AIReportWorld.BridgeJson(BuildWorldOk(), esc);

        string gearBroken = AIReportGear.BridgeJson(BuildGearBroken(), esc);
        string gearNoInv = AIReportGear.BridgeJson(BuildGearReadFailed(), esc);
        string goalIdle = AIReportGoal.BridgeJson(new GoalFacts { Real = false, LastEnd = null }, esc);
        var heldGoal = BuildHeldMaintGoal();
        string goalHeldMaint = AIReportGoal.BridgeJson(heldGoal, esc);
        string gearHeldMatch = AIReportGear.BridgeJson(BuildHeldMaintGear(heldGoal, "repair", "CopperMiningPick", 14), esc);
        string gearHeldWrongSlot = AIReportGear.BridgeJson(BuildHeldMaintGear(heldGoal, "repair", "CopperMiningPick", 5), esc);
        string gearHeldWrongMode = AIReportGear.BridgeJson(BuildHeldMaintGear(heldGoal, "upgrade", "CopperMiningPick", 14), esc);

        string goalNull = AIReportGoal.BridgeJson(null, esc);
        string gearNull = AIReportGear.BridgeJson(null, esc);
        string stockNull = AIReportStock.BridgeJson(null);
        string vitalsNull = AIReportVitals.BridgeJson(null, esc);
        string worldNull = AIReportWorld.BridgeJson(null, esc);

        Console.WriteLine(
            "{\"ok_cases\":{\"goal\":" + goalOk
            + ",\"gear\":" + gearOk
            + ",\"stock\":" + stockOk
            + ",\"vitals\":" + vitalsOk
            + ",\"world\":" + worldOk
            + "},\"edge_cases\":{\"gear_broken\":" + gearBroken
            + ",\"gear_read_failed\":" + gearNoInv
            + ",\"goal_idle\":" + goalIdle
            + ",\"held_maint_goal\":" + goalHeldMaint
            + ",\"held_maint_gear_match\":" + gearHeldMatch
            + ",\"held_maint_gear_wrong_slot\":" + gearHeldWrongSlot
            + ",\"held_maint_gear_wrong_mode\":" + gearHeldWrongMode
            + "},\"null_cases\":{\"goal\":" + goalNull
            + ",\"gear\":" + gearNull
            + ",\"stock\":" + stockNull
            + ",\"vitals\":" + vitalsNull
            + ",\"world\":" + worldNull
            + "}}");
        return 0;
    }

    static GoalFacts BuildGoalOk()
    {
        return new GoalFacts
        {
            Real = true,
            Do = "maintain",
            Item = "CopperMiningPick",
            Count = 1,
            CountIs = "make",
            Mode = "repair",
            Slot = 3,
            LastEnd = new StepResult
            {
                Ended = new EndedGoal { Do = "smelt", Item = "CopperBar", Mode = "put", Slot = -1 },
            },
            Steps = new List<SideStep>
            {
                new SideStep
                {
                    Do = "smelt",
                    Item = "CopperBar",
                    Count = 4,
                    CountIs = "make",
                    Mode = "put",
                    Where = "station:Furnace@3,0\n\"quoted\"\\dir",
                    At = "next",
                },
                new SideStep
                {
                    Do = "maintain",
                    Item = "CopperMiningPick",
                    Count = 1,
                    CountIs = "",
                    Mode = "repair",
                    Where = "station:SalvageAndRepairStation@6,-4",
                    Slot = 5,
                    At = "held",
                },
                new SideStep
                {
                    Do = "craft",
                    Item = "CopperHelm",
                    Count = 1,
                    CountIs = "have",
                    Mode = "",
                    Where = "station:CopperAnvil@4,1",
                    Slot = -1,
                    At = "left",
                },
            },
            SideOrders = new List<SideOrder>
            {
                new SideOrder
                {
                    Id = 11,
                    State = "받음",
                    Goal = new OrderGoal { Do = "maintain", Item = "CopperMiningPick", Count = 1 },
                },
                new SideOrder
                {
                    Id = 12,
                    State = "진행중",
                    Goal = null,
                },
            },
        };
    }

    static ReportGearFacts BuildGearOk()
    {
        return new ReportGearFacts
        {
            Hand = new HandSnapshot
            {
                ItemId = "CopperMiningPick",
                Slot = 0,
                Amount = 20,
                Max = 100,
                Role = GearRole.Pick,
            },
            Inventory = new GearInventorySnapshot
            {
                Items = new List<GearItemFact>
                {
                    new GearItemFact { Slot = 1, ItemId = "TinMiningPick", Role = GearRole.Pick, Amount = 90, Max = 100 },
                    new GearItemFact { Slot = 2, ItemId = "WoodMiningPick", Role = GearRole.Pick, Amount = 0, Max = 50 },
                },
                WornItemIds = new List<string> { "CopperMiningPick" },
                BrokenBagSlots = new List<int> { 2, 5 },
                HasDamagedGear = true,
            },
            AlertEvents = new List<GearAlertEvent>
            {
                new GearAlertEvent
                {
                    Trigger = "gear_broken",
                    Items = new List<GearAlertItemFact>
                    {
                        new GearAlertItemFact { Slot = 2, ItemId = "WoodMiningPick", Broken = true },
                    },
                },
            },
            RepairStation = new RepairStationSnapshot
            {
                HasKnown = true,
                KnownX = 6,
                KnownY = -4,
                StationInMyBag = false,
                BoardStationInBase = true,
            },
            MaintainOptions = new MaintainOptionsSnapshot
            {
                ShowFull = true,
                Cases = new List<GearCaseFact>
                {
                    new GearCaseFact { ItemId = "CopperMiningPick", Slot = 0 },
                    new GearCaseFact { ItemId = "WoodMiningPick", Slot = 2 },
                },
            },
            Maintenance = new MaintenanceStateSnapshot
            {
                Pending = new MaintenanceSlotFact { Kind = "repair" },
                Salvage = new MaintenanceSlotFact { Kind = "salvage" },
                Repair = null,
            },
            Shortage = new MaintenanceShortageFact
            {
                Mode = "repair",
                TargetItemId = "WoodMiningPick",
                TargetSlot = 2,
                Items = new List<ShortageItemFact>
                {
                    new ShortageItemFact { ItemId = "ScrapParts", Need = 5, Have = 2, Lack = 3 },
                },
            },
            FirstRepair = new FirstRepairSnapshot
            {
                Form = 'F',
                Field = "first_repair",
            },
        };
    }

    static ReportGearFacts BuildGearBroken()
    {
        return new ReportGearFacts
        {
            Hand = new HandSnapshot
            {
                ItemId = "CopperMiningPick",
                Slot = 0,
                Amount = 0,
                Max = 100,
                Role = GearRole.Pick,
            },
            Inventory = new GearInventorySnapshot(),
            RepairStation = new RepairStationSnapshot
            {
                HasKnown = false,
                StationInMyBag = true,
            },
            Shortage = null,
        };
    }

    static GoalFacts BuildHeldMaintGoal()
    {
        var plan = new AIPlanQueue();
        plan.Set("llm:a#1", new List<PlanStep>
        {
            new PlanStep("maintain", "CopperMiningPick", 1) { Mode = "repair", Slot = 14, Where = "station:SalvageAndRepairStation@-40,15" },
            new PlanStep("home", "", 0),
        });
        var stopped = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked,
            Step = "maintain CopperMiningPick slot=14 mode=repair",
            Source = "llm:a#1",
            GoalDo = "maintain",
            Detail = "ScrapPart 1개 부족(main 0/1)",
            At = 10f,
            Unix = 1000,
            InPlan = true,
            PlanAt = 1,
            PlanOf = 2,
            DoneN = -1,
            GroundCut = -1,
            HeldCut = -1,
        });
        plan.Hold(stopped, 10f);
        return new GoalFacts
        {
            Real = true,
            Do = "gather",
            Item = "Wood",
            Count = 5,
            CountIs = "total",
            Mode = "",
            Slot = -1,
            LastEnd = new StepResult
            {
                Ended = new EndedGoal { Do = "store", Item = "Wood", Mode = "", Slot = -1 },
            },
            Steps = AIReportGoal.StepsOf(plan),
        };
    }

    static ReportGearFacts BuildHeldMaintGear(GoalFacts goalFacts, string shortageMode, string shortageItem, int shortageSlot)
    {
        int use = AIMaintenanceRules.LastResultUse(textRev: 3, goalRev: 5, goalRuns: true, costGoal: false, rechecked: false);
        var lastShortage = new MaintenanceShortageFact
        {
            GoalRev = 3,
            Mode = shortageMode,
            TargetItemId = shortageItem,
            TargetSlot = shortageSlot,
            Where = "station:SalvageAndRepairStation@-40,15",
            Items = new List<ShortageItemFact>
            {
                new ShortageItemFact { ItemId = "ScrapPart", Need = 1, Have = 0, Lack = 1 },
            },
        };
        var carried = AIReportGear.ShouldCarryShortage(use, lastShortage, lastResultRev: 3, goalFacts.Steps)
            ? lastShortage.Clone()
            : null;
        return new ReportGearFacts
        {
            Inventory = new GearInventorySnapshot
            {
                BrokenBagSlots = new List<int> { 5 },
                HasDamagedGear = true,
            },
            Shortage = carried,
        };
    }

    static ReportGearFacts BuildGearReadFailed()
    {
        return new ReportGearFacts
        {
            Hand = new HandSnapshot(),
            Inventory = null,
            RepairStation = new RepairStationSnapshot(),
            Shortage = null,
        };
    }

    static ReportStockFacts BuildStockOk()
    {
        var knowPart = new StockPart
        {
            Scope = AIStockScope.KnowKey,
            Label = AIStockScope.KnowLabel,
            Summed = 2,
            Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperOre"] = 18, ["Wood"] = 40 },
            Unseen = new List<StockChest> { new StockChest { X = 8, Y = -6, BaseId = "base" } },
            NoWay = new List<StockChest>
            {
                new StockChest
                {
                    X = 31,
                    Y = 16,
                    Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperOre"] = 5 },
                },
            },
        };
        var basePart = new StockPart
        {
            Scope = AIStockScope.BaseKey("base"),
            Label = AIStockScope.BaseMainLabel,
            Summed = 1,
            Read = true,
            ReadMs = 1700000150000L, // ahead of AsOfUnixMs to verify non-negative elapsed clamp
            Stale = false,
            Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperOre"] = 10 },
        };
        var nearPart = new StockPart
        {
            Scope = AIStockScope.NearKey("station:Furnace@3,0"),
            Label = AIStockScope.NearSmeltLabel,
            Summed = 1,
            Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperOre"] = 10 },
        };
        return new ReportStockFacts
        {
            AsOfUnixMs = 1700000100000L,
            AsOfUnix = 1700000100L,
            Scopes = new List<StockPart> { knowPart, basePart, nearPart },
            OutsideLines = new List<StockOutsideLine>
            {
                new StockOutsideLine
                {
                    X = -20,
                    Y = 15,
                    Line = 2,
                    Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["TinOre"] = 7 },
                },
            },
            Stations = new List<StockStationRow>
            {
                new StockStationRow { Key = "station:Furnace@3,0", Kind = "station", Id = "Furnace", X = 3, Y = 0, InView = true },
                new StockStationRow { Key = "", Kind = "pot", Id = "CookingPot", X = 0, Y = 0, InView = true },
            },
            Chests = new List<StockChestRow>
            {
                new StockChestRow { Key = "chest:InventoryChest@2,1", Id = "InventoryChest", X = 2, Y = 1, BaseId = "base" },
                new StockChestRow { Key = "chest:InventoryChest@-20,15", Id = "InventoryChest", X = -20, Y = 15, BaseId = "" },
            },
        };
    }

    static ReportVitalsFacts BuildVitalsOk()
    {
        return new ReportVitalsFacts
        {
            Unix = 1700000200L,
            CanRecoverGrave = true,
            FightsMore = 1,
            LastFightMyDowns = 1,
            DownsMore = 2,
            Hp = new HpFact
            {
                Hp = 45,
                MaxHp = 120,
                TileX = -5,
                TileY = 12,
                HasRegenCd = true,
                RegenDelaySec = 6f,
                RegenPctPer5Sec = 5f,
                SteadyRegenApplies = true,
                SteadyRegenPerSec = 0.5f,
                HasHpSample = true,
                StillSeconds = 75f,
                BagHeals = new List<BagHealFood>
                {
                    new BagHealFood { ItemId = "HeartBerry", Count = 3, HealInfo = "즉시 +12" },
                },
            },
            Fights = new List<FightFact>
            {
                new FightFact
                {
                    Unix = 1700000170L,
                    AgoSeconds = 30,
                    Secs = 12.4f,
                    TopEnemy = "Slime",
                    Enemies = new Dictionary<string, int> { ["Slime"] = 2 },
                    Fell = new Dictionary<string, int> { ["Slime"] = 1 },
                    Downs = 1,
                    Damage = 80,
                    EndHp = 45,
                    MaxHp = 120,
                },
            },
            Downs = new List<DownFact>
            {
                new DownFact
                {
                    Unix = 1700000180L,
                    WallText = "2026-12-07 10:00:00",
                    HasSpot = true,
                    X = -4,
                    Z = 11,
                    Killer = "Slime",
                    Enemies = new List<string> { "Slime" },
                },
            },
            Losses = new List<DownLossFact>
            {
                new DownLossFact
                {
                    Down = 1,
                    AgoSeconds = 20,
                    FellX = -4,
                    FellZ = 11,
                    ItemsCount = 7,
                    GraveFound = true,
                    GraveGone = false,
                    GraveState = "있음",
                    GraveX = -4,
                    GraveZ = 11,
                    RecoverDowns = 1,
                    HasGroundLeft = false,
                    GroundNearTile = "",
                },
            },
            OpenRequests = new List<GraveAskFact>
            {
                new GraveAskFact
                {
                    GraveTile = "tile:-4,11",
                    AskedUnix = 1700000185L,
                    Times = 1,
                    Downs = 1,
                    Heard = true,
                },
            },
        };
    }

    static ReportWorldFacts BuildWorldOk()
    {
        var bar = new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
        var stTop = AIReportWorld.MakeStationFact(
            "station:Furnace@3,0", "Furnace", 3, 0,
            new SmeltView { Key = "station:Furnace@3,0", Station = "Furnace", InputItem = "CopperOre", InputN = 25, OutputItem = "CopperBar", OutputN = 1, TimerLeft = 3f, Visible = true, SeenUnix = 1000 },
            bar, null, 1000, true);
        var st7th = AIReportWorld.MakeStationFact(
            "station:Furnace@70,0", "Furnace", 70, 0,
            new SmeltView { Key = "station:Furnace@70,0", Station = "Furnace", InputItem = "CopperOre", InputN = 5, OutputItem = "", OutputN = 0, TimerLeft = 0.3f, Visible = true, SeenUnix = 1000 },
            bar, null, 1000, false);
        var stLoadOnly = new SmeltStationFact
        {
            Key = "station:Furnace@99,0",
            FromLoadOnly = true,
            Load = new SmeltLoad { Key = "station:Furnace@99,0", Output = "TinBar", Expected = 3 },
            NowUnix = 1000,
        };
        return new ReportWorldFacts
        {
            Unix = 1000,
            SmeltEvents = new SmeltEventFacts { AlertText = "alert", OverlapText = "overlap", DeferredText = "" },
            Smelt = new SmeltStateFacts { Stations = new List<SmeltStationFact> { stTop, st7th, stLoadOnly } },
            Cook = new CookFacts { HasOutput = true },
            Food = new FoodFacts { Hunger = 68 },
            Farm = new FarmFacts { Ripe = 2, CanFarm = true },
            Experience = new ExpReportFacts
            {
                RecentFacts = new List<ExpRecentFact>
                {
                    new ExpRecentFact { Index = 0, WireKind = "follow", Item = "", Count = 0, AgoSeconds = 40, Done = false },
                    new ExpRecentFact { Index = 1, WireKind = "maintain", Item = "CopperMiningPick", Count = 1, AgoSeconds = 50, Done = false },
                    new ExpRecentFact { Index = 2, WireKind = "smelt", Item = "CopperBar", Count = 4, AgoSeconds = 0, Done = true },
                },
            },
        };
    }
}
