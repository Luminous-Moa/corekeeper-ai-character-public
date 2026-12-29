// SideFactsDumpTool — emits raw BridgeJson outputs from all five C# side-fact producers
// (goal, gear, stock, vitals, world) for offline C# <-> JS round-trip verification.
using System;
using System.Collections.Generic;

public static class SideFactsDumpTool
{
    public static int Run()
    {
        Func<string, string> esc = AIReportStock.Esc;

        static string GoalBridge(GoalFacts g, Func<string, string> escFn)
            => g == null
                ? AIReportGoal.BridgeJson(null, escFn, null)
                : AIReportGoal.BridgeJson(g, escFn, AIReportFourZone.Render(new FourZoneInput { Goal = g, NowT = g.NowT, Unix = g.Unix, Esc = escFn }).Exposure);

        string goalOk = GoalBridge(BuildGoalOk(), esc);
        string eventsOk = AIReportEvents.BridgeJson(BuildEventsOk(), BuildChatOk(), esc);
        string gearOk = AIReportGear.BridgeJson(BuildGearOk(), esc);
        string stockOk = AIReportStock.BridgeJson(BuildStockOk());
        string vitalsOk = AIReportVitals.BridgeJson(BuildVitalsOk(), esc);
        string worldOk = AIReportWorld.BridgeJson(BuildWorldOk(), esc);
        string obsOk = AIReportObs.BridgeJson(BuildObsOk(), esc);

        string gearBroken = AIReportGear.BridgeJson(BuildGearBroken(), esc);
        string gearNoInv = AIReportGear.BridgeJson(BuildGearReadFailed(), esc);
        string goalIdle = GoalBridge(new GoalFacts { Real = false, LastEnd = null }, esc);
        string eventsEmpty = AIReportEvents.BridgeJson(new ReportEventsFacts(null, 0, 0), new ReportChatFacts(null, 0, 0, 0f), esc);
        string obsEmpty = AIReportObs.BridgeJson(ReportObsFacts.Empty, esc);
        string fourZoneScene = BuildFourZoneSceneJson(esc);
        string r20Paths = BuildR20PathsJson(esc);
        string goalV5Stops = BuildGoalV5StopsJson(esc);
        var heldGoal = BuildHeldMaintGoal();
        string goalHeldMaint = GoalBridge(heldGoal, esc);
        string gearHeldMatch = AIReportGear.BridgeJson(BuildHeldMaintGear(heldGoal, "repair", "CopperMiningPick", 14), esc);
        string gearHeldWrongSlot = AIReportGear.BridgeJson(BuildHeldMaintGear(heldGoal, "repair", "CopperMiningPick", 5), esc);
        string gearHeldWrongMode = AIReportGear.BridgeJson(BuildHeldMaintGear(heldGoal, "upgrade", "CopperMiningPick", 14), esc);

        string goalNull = GoalBridge(null, esc);
        string eventsNull = AIReportEvents.BridgeJson(null, null, esc);
        string gearNull = AIReportGear.BridgeJson(null, esc);
        string stockNull = AIReportStock.BridgeJson(null);
        string vitalsNull = AIReportVitals.BridgeJson(null, esc);
        string worldNull = AIReportWorld.BridgeJson(null, esc);
        string obsNull = AIReportObs.BridgeJson(null, esc);

        Console.WriteLine(
            "{\"ok_cases\":{\"goal\":" + goalOk
            + ",\"events\":" + eventsOk
            + ",\"gear\":" + gearOk
            + ",\"stock\":" + stockOk
            + ",\"vitals\":" + vitalsOk
            + ",\"world\":" + worldOk
            + ",\"obs\":" + obsOk
            + "},\"edge_cases\":{\"gear_broken\":" + gearBroken
            + ",\"gear_read_failed\":" + gearNoInv
            + ",\"goal_idle\":" + goalIdle
            + ",\"events_empty\":" + eventsEmpty
            + ",\"obs_empty\":" + obsEmpty
            + ",\"four_zone_scene\":" + fourZoneScene
            + ",\"r20_paths\":" + r20Paths
            + ",\"goal_v5_stops\":" + goalV5Stops
            + ",\"held_maint_goal\":" + goalHeldMaint
            + ",\"held_maint_gear_match\":" + gearHeldMatch
            + ",\"held_maint_gear_wrong_slot\":" + gearHeldWrongSlot
            + ",\"held_maint_gear_wrong_mode\":" + gearHeldWrongMode
            + "},\"null_cases\":{\"goal\":" + goalNull
            + ",\"events\":" + eventsNull
            + ",\"gear\":" + gearNull
            + ",\"stock\":" + stockNull
            + ",\"vitals\":" + vitalsNull
            + ",\"world\":" + worldNull
            + ",\"obs\":" + obsNull
            + "}}");
        return 0;
    }

    static GoalFacts BuildGoalOk()
    {
        var stoppedPlan = new AIPlanQueue();
        stoppedPlan.Set("llm:claude#12", new List<PlanStep>
        {
            new PlanStep("gather", "Wood", 10),
            new PlanStep("home", null, 0),
        });
        stoppedPlan.Stop("hold: 원문 why", answerReport: 12, head: "hold");
        var lastEnd = AIStepResult.Cleared("cancelled", EndBy.Hold, "", "smelt CopperBar", "llm:claude#12", 98f, 1733500040L, null, timelineSeq: 1L);
        lastEnd.Answer = 12;
        lastEnd.AnswerWhy = "원문 why";
        lastEnd.Ended = new EndedGoal { Do = "smelt", Item = "CopperBar", Mode = "put", Where = "station:Furnace@3,0", Slot = -1 };
        return new GoalFacts
        {
            NowT = 100f,
            Unix = 1733500042L,
            Real = true,
            Do = "maintain",
            Item = "CopperMiningPick",
            Count = 1,
            CountIs = "make",
            Mode = "repair",
            Slot = 3,
            LastEnd = lastEnd,
            Plan = stoppedPlan,
            Ended = new List<AIGoalCount.EndedRow>
            {
                new AIGoalCount.EndedRow { Do = "gather", Item = "Wood", Count = 10, CountIs = "total", End = "completed", At = 95f, Unix = 1733500037L },
            },
            LastDecision = new DecisionFacts
            {
                Report = 12,
                Decision = "hold",
                Order = "defer",
                Why = "원문 why",
                Steps = new List<PlanStep> { new PlanStep("gather", "Wood", 10) },
                At = 99f,
                Unix = 1733500041L,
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
                    At = "next",
                },
                new SideStep
                {
                    Do = "maintain",
                    Item = "CopperMiningPick",
                    Count = 1,
                    CountIs = "",
                    Mode = "repair",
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
                    Text = "/ai goal maintain CopperMiningPick 1",
                    IsCmd = true,
                    AgoS = 3,
                    Unix = 1733500039L,
                    Goal = new OrderGoal { Do = "maintain", Item = "CopperMiningPick", Count = 1 },
                },
                new SideOrder
                {
                    Id = 12,
                    State = "진행중",
                    Text = "@Claude 구리 광석 캐 줘",
                    IsCmd = false,
                    AgoS = 1,
                    Unix = 1733500041L,
                    Goal = null,
                },
            },
        };
    }

    static ReportEventsFacts BuildEventsOk()
    {
        var ord = new HostOrder { Id = 5, Text = "@Claude 구리 캐 줘", State = "미룸", NoteReport = 12, NoteWhy = "원문 why" };
        var evs = new List<EventRecord>
        {
            EventRecord.FromOrderChanged(ord, "hold: 원문 why", "llm:claude#11", unix: 1733500041L, goalRev: 2),
            EventRecord.PlanAllDone(2, "llm:claude#11", unix: 1733500042L, goalRev: 2),
        };
        return new ReportEventsFacts(evs, latestResultEventSeq: 0, lastDecisionReport: 12);
    }

    static ReportChatFacts BuildChatOk()
    {
        var chat = new AIChatLog();
        chat.Add(10f, "host", "Luminous", new List<string> { "claude" }, false, "@Claude 구리 광석 캐 줘", unix: 1733500030L);
        chat.Add(12f, "host", "호스트", new List<string> { "claude" }, false, "@Claude 이름 미확인 줄", unix: 1733500032L);
        chat.Add(14f, "claude", "Claude", null, false, "알겠어!", unix: 1733500034L);
        chat.Add(16f, "gpt", "ChatGPT", null, false, "나도 도울게", unix: 1733500036L);
        return chat.Capture(20f, "claude", seenSeq: 0, slim: false);
    }

    static string BuildFourZoneSceneJson(Func<string, string> esc)
    {
        var gf = BuildGoalOk();
        var ef = BuildEventsOk();
        var cf = BuildChatOk();
        var wf = BuildWorldOk();
        wf.Experience.Recent.Add(new ExpRun { run = "r-prev", key = "gather:Wood", kind = "gather", item = "Wood", count = 10, outcome = "completed", play1 = 900, t1 = 1733500000L, TimelineSeq = 0 });
        wf.Experience.PlayNow = 1000;
        wf.Experience.UnixNow = 1733500042L;
        var sf = BuildStockOk();
        var rendered = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic",
            Unix = 1733500042L,
            NowT = 100f,
            LastAnsweredTimelineSeq = 0,
            Goal = gf,
            Events = ef,
            Chat = cf,
            World = wf,
            Stock = sf,
            Esc = esc,
        });
        string goalV6 = AIReportGoal.BridgeJson(gf, esc, rendered.Exposure);
        string eventsV2 = AIReportEvents.BridgeJson(ef, cf, esc);
        string worldV5 = AIReportWorld.BridgeJson(wf, esc, rendered.Exposure.FilteredExpRecentFacts);
        string stockV2 = AIReportStock.BridgeJson(sf, !rendered.Team.Succeeded);
        return "{\"report\":" + rendered.ReportJson
            + ",\"goal_facts\":" + goalV6
            + ",\"events_facts\":" + eventsV2
            + ",\"world_facts\":" + worldV5
            + ",\"stock\":" + stockV2 + "}";
    }

    static string BuildR20PathsJson(Func<string, string> esc)
    {
        static string GoalBridge(GoalFacts g, Func<string, string> escFn)
            => AIReportGoal.BridgeJson(g, escFn, AIReportFourZone.Render(new FourZoneInput { Goal = g, NowT = g.NowT, Unix = g.Unix, Esc = escFn }).Exposure);

        // 1) Normal stopped plan with padded uppercase item " Wood "
        var pStopped = new AIPlanQueue();
        pStopped.Set("llm:claude#20", new List<PlanStep> { new PlanStep("gather", " Wood ", 3), new PlanStep("home", null, 0) });
        pStopped.Stop("hold: 멈춤", answerReport: 20, head: "hold");
        string gStopped = GoalBridge(new GoalFacts { Real = false, Plan = pStopped, NowT = 100f, Unix = 1733500100L }, esc);

        // 2) Held plan with lowercase item "wood" (must stay g:gather, never g:gather:wood)
        var pHeld = new AIPlanQueue();
        pHeld.Set("llm:claude#21", new List<PlanStep> { new PlanStep("gather", "wood", 3), new PlanStep("home", null, 0) });
        var heldRes = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "gather wood 3", Source = "llm:claude#21", DoneN = -1, GroundCut = -1, HeldCut = -1 });
        pHeld.Hold(heldRes, 100f);
        string gHeld = GoalBridge(new GoalFacts { Real = false, Plan = pHeld, NowT = 100f, Unix = 1733500100L }, esc);

        // 3) Active plan with padded uppercase item " Wood "
        var pActive = new AIPlanQueue();
        pActive.Set("llm:claude#22", new List<PlanStep> { new PlanStep("gather", " Wood ", 5), new PlanStep("home", null, 0) });
        string gActive = GoalBridge(new GoalFacts { Real = true, Do = "gather", Item = " Wood ", Count = 5, Plan = pActive, NowT = 100f, Unix = 1733500100L }, esc);

        // 4) Recent ended (no active/stopped plan)
        var recentList = new List<AIGoalCount.EndedRow>
        {
            new AIGoalCount.EndedRow { Do = "craft", Item = "CopperHelm", Count = 1, CountIs = "have", End = "completed", At = 95f, Unix = 1733500095L },
        };
        string gRecent = GoalBridge(new GoalFacts { Real = false, Ended = recentList, NowT = 100f, Unix = 1733500100L }, esc);

        return "{\"stopped_padded\":" + gStopped + ",\"held_lower\":" + gHeld + ",\"active_padded\":" + gActive + ",\"recent_only\":" + gRecent + "}";
    }

    static string BuildGoalV5StopsJson(Func<string, string> esc)
    {
        static string GoalBridge(GoalFacts g, Func<string, string> escFn)
            => AIReportGoal.BridgeJson(g, escFn, AIReportFourZone.Render(new FourZoneInput { Goal = g, NowT = g.NowT, Unix = g.Unix, Esc = escFn }).Exposure);

        // 1) Store chest full (NoChestRoom, move_blocked=false, items=[])
        var pFull = new AIPlanQueue();
        pFull.Set("llm:claude#30", new List<PlanStep> { new PlanStep("store", "Wood", 7, "base") });
        var fullRes = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked, Why = StepWhy.NoChestRoom, GoalDo = "store", Where = "chest:2,-12",
            BasisReason = "Failed", MoveBlocked = false, Step = "store Wood 7 base", Source = "llm:claude#30",
            DoneN = -1, GroundCut = -1, HeldCut = -1, Ended = new EndedGoal { Do = "store", Item = "Wood" }, TimelineSeq = 1,
        });
        pFull.Hold(fullRes, 100f);
        string chestFull = GoalBridge(new GoalFacts { Real = false, LastEnd = fullRes, Plan = pFull, NowT = 100f, Unix = 1733500100L }, esc);

        // 2) Store chest approach blocked (move_blocked=true, items=[])
        var pApproach = new AIPlanQueue();
        pApproach.Set("llm:claude#31", new List<PlanStep> { new PlanStep("store", "Wood", 7, "chest:2,-12") });
        var approachRes = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked, Why = StepWhy.NoChestRoom, GoalDo = "store", Where = "chest:2,-12",
            MoveBlocked = true, Step = "store Wood 7 chest:2,-12", Source = "llm:claude#31",
            DoneN = -1, GroundCut = -1, HeldCut = -1, Ended = new EndedGoal { Do = "store", Item = "Wood" }, TimelineSeq = 1,
        });
        pApproach.Hold(approachRes, 100f);
        string chestApproach = GoalBridge(new GoalFacts { Real = false, LastEnd = approachRes, Plan = pApproach, NowT = 100f, Unix = 1733500100L }, esc);

        // 3) Cook blocked (move_blocked=false, items=["CookingPot"])
        var pCook = new AIPlanQueue();
        pCook.Set("llm:claude#32", new List<PlanStep> { new PlanStep("cook", "Mushroom", 1) });
        var cookPick = new CraftScriptState(1).Decide(new List<CraftRow>(), new CraftFacts
        {
            Step = GoalKind.Cook, Mode = "put", StepKey = "1:cook Mushroom 1", Now = 100f, Hp = 100, MaxHp = 100, Hunger = 80,
            StationId = "CookingPot",
        }, CraftScriptParams.Default);
        var cookRes = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked, Why = cookPick.BlockedKind, GoalDo = "cook",
            MoveBlocked = cookPick.MoveBlocked, RelatedItems = cookPick.RelatedItems,
            Step = "cook Mushroom 1", Source = "llm:claude#32",
            DoneN = -1, GroundCut = -1, HeldCut = -1, Ended = new EndedGoal { Do = "cook", Item = "Mushroom" }, TimelineSeq = 1,
        });
        pCook.Hold(cookRes, 100f);
        string cookStall = GoalBridge(new GoalFacts { Real = false, LastEnd = cookRes, Plan = pCook, NowT = 100f, Unix = 1733500100L }, esc);

        // 4) Craft material shortage (move_blocked=false, items=["CopperBar", "CopperWorkbench"])
        var pCraft = new AIPlanQueue();
        pCraft.Set("llm:claude#33", new List<PlanStep> { new PlanStep("craft", "CopperSword", 1) });
        var craftPick = new CraftScriptState(1).Decide(new List<CraftRow>(), new CraftFacts
        {
            Step = GoalKind.Craft, StepKey = "2:craft CopperSword 1", Now = 100f, Hp = 100, MaxHp = 100, Hunger = 80,
            MaterialShort = true, ShortItem = "CopperBar", ShortItems = new List<string> { "CopperBar", "Wood" }, StationId = "CopperWorkbench",
        }, CraftScriptParams.Default);
        var craftRes = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked, Why = craftPick.BlockedKind, GoalDo = "craft",
            MoveBlocked = craftPick.MoveBlocked, RelatedItems = craftPick.RelatedItems,
            Step = "craft CopperSword 1", Source = "llm:claude#33",
            DoneN = -1, GroundCut = -1, HeldCut = -1, Ended = new EndedGoal { Do = "craft", Item = "CopperSword" }, TimelineSeq = 1,
        });
        pCraft.Hold(craftRes, 100f);
        string craftShort = GoalBridge(new GoalFacts { Real = false, LastEnd = craftRes, Plan = pCraft, NowT = 100f, Unix = 1733500100L }, esc);

        return "{\"chest_full\":" + chestFull + ",\"chest_approach\":" + chestApproach + ",\"cook_stall\":" + cookStall + ",\"craft_short\":" + craftShort + "}";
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
                EmptySlots = new List<string> { "necklace", "ring2" },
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
                    new ShortageItemFact { ItemId = "ScrapParts", Need = 5, Have = 2, Lack = 3, Bag = 2 },
                },
            },
            FirstRepair = new FirstRepairSnapshot
            {
                Form = 'F',
            },
            Calc = new GearCalcFacts
            {
                Base = "base",
                Mine = { ("IronHelm", 9, 1, "set:전투용"), ("BattleAxe", 0, -1, "bag") },
                Odd = { ("chest:InventoryChest@2,-13", "IronHelm", 9, 0) },
                Tool = ("IronMiningPick", 0, 0),
                Last = { [116] = 34, [9] = -47 }, Sum = { [6] = 44 },
                Bow = ("IronBow", 0, 1), Shoots = { "IronBow", "FlintlockMusket" },
                Sets = { new GearCalcSet { Name = "전투용", Worn = true, Want = { ("head", "IronHelm") }, Weapon = "BattleAxe" } }, Others = { "IronHelm", "IronHelm" },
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
        var baseChestRow = new TeamBaseRow
        {
            Kind = "chest",
            Chest = true,
            BaseId = "base",
            Table = true,
            ChestHead = "공용 상자 1개(0초 전 읽음)",
            SumText = AIStockWords.SumPartItems(basePart),
            ChestCount = 1,
            OpenedCount = 1,
            TotalFree = 10,
            Items = { new TeamBaseItem { Key = "chest:InventoryChest@2,1", X = 2, Y = 1, Mine = true } },
        };
        var team = new TeamFacts(
            keptBaseRows: new[] { baseChestRow },
            headLines: new[] { new TeamChestHeadFact { Fill = new ChestFill { Chests = 1, Slots = 18, Free = 10 } } },
            shownIds: new[] { "chest:InventoryChest@2,1" });
        return new ReportStockFacts
        {
            AsOfUnix = 1700000100L,
            Team = team,
            StandingBaseId = "base",
            BaseBounds = new List<StockBaseBound>
            {
                new StockBaseBound
                {
                    Id = "base",
                    X = 0,
                    Y = 0,
                    R = 20,
                    Boxes = new List<(int x1, int y1, int x2, int y2)> { (-10, -10, 10, 10) },
                },
            },
            Targeted = new List<(int x, int y)> { (-20, 15) },
            TargetedTakes = new List<(string item, int x, int y)> { ("TinOre", -20, 15) },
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
                new StockChestRow
                {
                    Key = "chest:InventoryChest@2,1",
                    Id = "InventoryChest",
                    X = 2,
                    Y = 1,
                    BaseId = "base",
                    Opened = true,
                    FromTable = true,
                    TableLive = true,
                    TableStale = false,
                    Free = 10,
                    Slots = 18,
                    OpenedUnix = 1700000095L,
                    Role = ChestRoleFact.Group(ChestGroup.Mineral),
                    RoleTag = "[광물]",
                    ShownInTeam = true,
                    Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperOre"] = 10 },
                },
                new StockChestRow
                {
                    Key = "chest:InventoryChest@-20,15",
                    Id = "InventoryChest",
                    X = -20,
                    Y = 15,
                    BaseId = "",
                    Opened = true,
                    FromTable = false,
                    Free = 8,
                    Slots = 12,
                    OpenedUnix = 1700000040L,
                    InView = true,
                    GoalTargeted = true,
                    Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["TinOre"] = 7 },
                },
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
            "station:Furnace@3,0", 3, 0,
            new SmeltView { Key = "station:Furnace@3,0", Station = "Furnace", InputItem = "CopperOre", InputN = 25, OutputItem = "CopperBar", OutputN = 1, TimerLeft = 3f, Visible = true, SeenUnix = 1000 },
            bar, null, 1000, true, inBase: true);
        var st7th = AIReportWorld.MakeStationFact(
            "station:Furnace@70,0", 70, 0,
            new SmeltView { Key = "station:Furnace@70,0", Station = "Furnace", InputItem = "CopperOre", InputN = 5, OutputItem = "", OutputN = 0, TimerLeft = 0.3f, Visible = true, SeenUnix = 1000 },
            bar, null, 1000, false, inBase: true);
        var stUnkBase = AIReportWorld.MakeBaseStationFact("station:Furnace@5,-2", 5, -2, null, null, null, 1000, false);
        var stLoadOnly = new SmeltStationFact
        {
            Key = "station:Furnace@99,0",
            FromLoadOnly = true,
            Load = new SmeltLoad { Key = "station:Furnace@99,0", Output = "TinBar", Expected = 3 },
            NowUnix = 1000,
        };
        var stationsList = new List<SmeltStationFact> { stTop, st7th, stUnkBase, stLoadOnly };
        var dumpReg = new ShareRegistry();
        dumpReg.Publish(new SharePublish { Member = "Claude", Index = 0, Source = "llm:claude#1" }, 1_000_000L);
        dumpReg.Publish(new SharePublish { Member = "Gemini", Index = 1, Source = "llm:gemini#1" }, 1_000_000L);
        var dumpOrder = new SmeltOrderBook();
        dumpOrder.NotePut("Gemini", "station:Furnace@3,0", "CopperBar", "CopperOre", 3, 990_000L, per: 5);
        var gemSig = new SmeltOrderSignal { Member = "Gemini" };
        gemSig.Holds.Add(SmeltOrderBook.KeyOf("station:Furnace@3,0", "CopperBar"));
        dumpOrder.Signals["Gemini"] = gemSig;
        var dumpUsable = AIShareClaims.ComputeReportSmeltUsable(
            dumpReg,
            null,
            AIShareClaims.StationsFromFacts(stationsList),
            "Claude",
            1_000_000L,
            smeltOrderOn: true,
            dumpOrder,
            e => dumpOrder.StateOf(e, m => dumpReg.Get(m) != null));
        return new ReportWorldFacts
        {
            Unix = 1000,
            SmeltEvents = new SmeltEventFacts
            {
                Alerts = new[] { new SmeltAlertEvent { StationKey = "station:Furnace@3,0", Output = "CopperBar", Expected = 2, PutUnix = 980, AlertedAtUnix = 1000 } },
                Overlaps = new[] { new OverlapAlertEvent(1, 1000, 1, "m|station:Furnace@3,0|CopperBar#1", "", 995, "", -1f, 100f, new OverlapFacts { Station = "station:Furnace@3,0", Output = "CopperBar", W = 100f }) },
            },
            Smelt = new SmeltStateFacts { Stations = stationsList, Usable = dumpUsable },
            Cook = new CookFacts
            {
                HasOutput = true,
                Ingredients = new List<(string, int)> { ("HeartBerry", 4) },
                BaseChestIngredients = new List<(string, int)> { ("BombPepper", 12), ("Mushroom", 20) },
                BaseChestScope = "base",
            },
            Food = new FoodFacts { Hunger = 68 },
            Farm = new FarmFacts { Ripe = 2, CanFarm = true },
            Hub = new WorldHubFacts
            {
                AppliedRev = 2,
                Released = new List<string> { "CopperOre" },
                StockReady = true,
                SharedStock = new Dictionary<string, int> { ["DirtBlock"] = 950, ["CopperOre"] = 85 },
                GearNeeded = new List<string> { "IronHelm" },
                MainStations = new List<string> { "AlchemyTable", "CookingPot" },
            },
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

    static ReportObsFacts BuildObsOk()
    {
        var entries = new List<CraftPrepEntry>
        {
            CraftPrepEntry.CraftShortage("CopperPick", "목표 품목", true, "", 0f, 0f, 0f, true, AIStockScope.NearKind.Hand, new[]
            {
                new CraftPrepShortageItem("Wood", 4),
                new CraftPrepShortageItem("CopperBar", 2),
            }, "", isPlainCurrentCraftShortage: true),
            CraftPrepEntry.CraftShortage("TinHelm", "목표 품목", true, "", 0f, 0f, 0f, true, AIStockScope.NearKind.Hand, new[]
            {
                new CraftPrepShortageItem("TinBar", 3),
            }, "", isPlainCurrentCraftShortage: true),
            CraftPrepEntry.NoMakePlace("CopperWorkbench", "목표 품목", "CopperWorkbench은(는) TinWorkbench에서 만듦(재료 정보 없음)"),
        };
        var planMiss = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperBar"] = 2, ["Wood"] = 4 };
        var prep = new CraftPrepFacts(true, 5, 5, entries, true, planMiss);
        return new ReportObsFacts(ExpeditionObsFact.Empty, LifeObsFact.Empty, GoalObsFact.Empty, ExecutionObsFact.Empty, prep);
    }
}
