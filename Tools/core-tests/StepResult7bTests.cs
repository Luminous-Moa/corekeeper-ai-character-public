// StepResult7bTests — offline checks for structured StepResult.MoveBlocked / RelatedItems,
// AIStepRefusal lifecycle, AIReportGoal.BridgeJson v5 serialization, and mod wiring invariants.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;

public static class StepResult7bTests
{
    static void Check(bool ok, string what) => Program.Check(ok, what);
    static string Esc(string s) => TestReportInputs.Esc(s);

    public static void Run()
    {
        PastBasisVsCurrentBlock();
        ChestApproachAndCraftScript();
        CookAndCraftRelatedItems();
        RefusalLifecycleAndWiring();
        PlaceNoWalkCachePreservesNoWay();
        BridgeJsonV6();
        CraftShortageMultiCallParity();
        CraftShortageOneCallFeasibility();
        CraftShortageK2Boundaries();
        SmeltTakeEmptyBranches();
    }

    static void PastBasisVsCurrentBlock()
    {
        var mem = new AIWayMemory();
        var basis = new StepBasisWay(() => mem);
        long u0 = 1700001000L;
        var me = new WayMemoryTests.Me { T = 0f, U = u0, B = (0, 0) };
        mem.Note(WayPlace.Tile(2, -12), WayReason.Failed, "", new WayEvidence { Blocks = "걸음 막힘" }, 0, "걸음 실패", 0f, u0);

        // Chest full (NoChestRoom) with historical Failed basis on the same chest tile must NOT mark MoveBlocked
        var fullIn = new StepEndIn
        {
            Path = StepPath.ExecBlocked, Why = StepWhy.NoChestRoom, GoalDo = "store", Where = "chest:2,-12",
            Step = "store Wood 7 chest:2,-12", Detail = "넣을 상자 없음 — 가득 참", Unix = u0 + 60,
            DoneN = -1, GroundCut = -1, HeldCut = -1,
        };
        var fullBasis = basis.Of(fullIn);
        fullIn.Basis = fullBasis.Words;
        fullIn.BasisReason = fullBasis.Reason;
        var fullRes = AIStepResult.Decide(fullIn);
        Check(fullBasis.Reason == "Failed" && !fullRes.MoveBlocked,
            "SR7B-1 full chest (NoChestRoom) with past Failed basis stays MoveBlocked=false");

        // Even with a past PlanNone on the chest tile, NoChestRoom / NotInChest without explicit MoveBlocked stays false
        me.T = 10f;
        mem.NotePlanNone(me, 2, -12, "벽 막힘", "chest:2,-12", (0, 0), true, 1);
        var fullIn2 = new StepEndIn
        {
            Path = StepPath.ExecBlocked, Why = StepWhy.NoChestRoom, GoalDo = "store", Where = "chest:2,-12",
            Step = "store Wood 7 chest:2,-12", Detail = "넣을 상자 없음 — 가득 참", Unix = u0 + 70,
            DoneN = -1, GroundCut = -1, HeldCut = -1,
        };
        var bPlan = basis.Of(fullIn2);
        fullIn2.Basis = bPlan.Words;
        fullIn2.BasisReason = bPlan.Reason;
        var fullRes2 = AIStepResult.Decide(fullIn2);
        Check(bPlan.Reason == "PlanNone" && !fullRes2.MoveBlocked,
            "SR7B-1b full chest (NoChestRoom) with past PlanNone basis stays MoveBlocked=false");

        // Pre-start CannotStart with past PlanNone/Failed basis and MoveBlocked=false stays false
        var cannotIn = new StepEndIn
        {
            Path = StepPath.CannotStart, Why = StepWhy.None, GoalDo = "store", Where = "chest:2,-12",
            Step = "store Wood 7 chest:2,-12", Detail = "넣을 상자 없음", Unix = u0 + 75,
            DoneN = -1, GroundCut = -1, HeldCut = -1,
        };
        var bCannot = basis.Of(cannotIn);
        cannotIn.Basis = bCannot.Words;
        cannotIn.BasisReason = bCannot.Reason;
        var cannotRes = AIStepResult.Decide(cannotIn);
        Check(!cannotRes.MoveBlocked, "SR7B-1c CannotStart with past tile basis alone stays MoveBlocked=false");

        // Generic ExecBlocked with only historical Failed ("걸음 실패") basis and MoveBlocked=false stays false
        var failedOnlyRes = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked, Why = StepWhy.None, GoalDo = "store", Where = "chest:2,-12",
            BasisReason = "Failed", MoveBlocked = false, Step = "store Wood 7 chest:2,-12",
            DoneN = -1, GroundCut = -1, HeldCut = -1,
        });
        Check(!failedOnlyRes.MoveBlocked, "SR7B-1d bare Failed basis without MoveBlocked stays MoveBlocked=false");

        // Gather/goto ExecBlocked with PlanNone or TripStop basis and Why=None/Stalled marks MoveBlocked=true
        me.T = 20f;
        mem.NoteTripStop(me, (50, 20), (20, 10), (25, 10), 25, "용암으로 막힘", "dig:50,20");
        var gatherIn = new StepEndIn
        {
            Path = StepPath.ExecBlocked, Why = StepWhy.Stalled, GoalDo = "gather", Where = "tile:50,20",
            Step = "gather CopperOre 5", Unix = u0 + 90, DoneN = -1, GroundCut = -1, HeldCut = -1,
        };
        var bGather = basis.Of(gatherIn);
        gatherIn.Basis = bGather.Words;
        gatherIn.BasisReason = bGather.Reason;
        var gatherRes = AIStepResult.Decide(gatherIn);
        Check(bGather.Reason == "TripStop" && gatherRes.MoveBlocked,
            "SR7B-1e ExecBlocked gather with TripStop basis marks MoveBlocked=true");

        // Goto/explore/home/recover_grave ExecBlocked + Stalled marks MoveBlocked=true even without basis
        bool moveStallAll = true;
        foreach (var d in new[] { "goto", "explore", "home", "recover_grave" })
        {
            var r = AIStepResult.Decide(new StepEndIn
            {
                Path = StepPath.ExecBlocked, Why = StepWhy.Stalled, GoalDo = d, Step = d,
                DoneN = -1, GroundCut = -1, HeldCut = -1,
            });
            if (!r.MoveBlocked) moveStallAll = false;
        }
        var craftStall = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked, Why = StepWhy.Stalled, GoalDo = "craft", Step = "craft Torch 1",
            DoneN = -1, GroundCut = -1, HeldCut = -1,
        });
        Check(moveStallAll && !craftStall.MoveBlocked,
            "SR7B-1f ExecBlocked+Stalled marks MoveBlocked=true for goto/explore/home/recover_grave and false for craft");
    }

    static void ChestApproachAndCraftScript()
    {
        // Chest approach blocked explicitly passes MoveBlocked=true -> StepResult.MoveBlocked=true
        var approachRes = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked, Why = StepWhy.NoChestRoom, GoalDo = "store", Where = "chest:2,-12",
            MoveBlocked = true, Step = "store Wood 7 chest:2,-12", Detail = "지목 상자 접근 실패",
            DoneN = -1, GroundCut = -1, HeldCut = -1,
        });
        Check(approachRes.MoveBlocked, "SR7B-2a chest approach MoveBlocked=true sets StepResult.MoveBlocked=true");

        // CraftScriptState.Decide: Store with ChestNoWay=true vs ChestNoWay=false
        var rows = new List<CraftRow>();
        var noWayPick = new CraftScriptState(1).Decide(rows, new CraftFacts
        {
            Step = GoalKind.Store, StepKey = "1:store", Now = 10f, Hp = 100, MaxHp = 100, Hunger = 80,
            ChestFailure = new ChestBlock(StepWhy.ChestNoWay, "지목한 상자 chest:2,-12로 가는 길 없음", true), ChestNoWay = true,
        }, CraftScriptParams.Default);
        var fullPick = new CraftScriptState(1).Decide(rows, new CraftFacts
        {
            Step = GoalKind.Store, StepKey = "2:store", Now = 10f, Hp = 100, MaxHp = 100, Hunger = 80,
            ChestFailure = new ChestBlock(StepWhy.NoChestRoom, "지목한 상자 chest:2,-12는 지금 열어 봤을 때 빈 칸 없음"),
        }, CraftScriptParams.Default);
        Check(noWayPick.Blocked && noWayPick.MoveBlocked && fullPick.Blocked && !fullPick.MoveBlocked,
            "SR7B-2b CraftScriptState sets MoveBlocked=true on ChestNoWay and false on full chest");

        // Wiring check: CraftScriptBlockFromApproach sets MoveBlocked=true and EndBlocked forwards MoveBlocked/RelatedItems
        var cs = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var approachFn = RoslynRules.FindMethod(cs, "CraftScriptBlockFromApproach");
        var applyFn = RoslynRules.FindMethod(cs, "CraftScriptApply");
        Check(approachFn != null && RoslynRules.HasAssignmentTo(approachFn, "MoveBlocked")
              && applyFn != null && RoslynRules.HasCall(applyFn, "AIGoals.EndBlocked"),
            "SR7B-2c CraftScriptBlockFromApproach sets MoveBlocked and CraftScriptApply calls AIGoals.EndBlocked");
    }

    static void CookAndCraftRelatedItems()
    {
        // Cook blocked emits CookingPot in RelatedItems with MoveBlocked=false
        var cookPick = new CraftScriptState(1).Decide(new List<CraftRow>(), new CraftFacts
        {
            Step = GoalKind.Cook, Mode = "put", StepKey = "1:cook Mushroom 1", Now = 10f, Hp = 100, MaxHp = 100, Hunger = 80,
        }, CraftScriptParams.Default);
        var cookRes = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked, Why = cookPick.BlockedKind, GoalDo = "cook",
            MoveBlocked = cookPick.MoveBlocked, RelatedItems = cookPick.RelatedItems,
            Step = "cook Mushroom 1", DoneN = -1, GroundCut = -1, HeldCut = -1,
            Ended = new EndedGoal { Do = "cook", Item = "Mushroom" },
        });
        Check(cookPick.Blocked && !cookPick.MoveBlocked && !cookRes.MoveBlocked
              && cookRes.RelatedItems.Count == 1 && cookRes.RelatedItems[0] == "CookingPot",
            "SR7B-3a cook block carries CookingPot in RelatedItems with MoveBlocked=false");

        // Craft material short collects ShortItems + StationId, deduplicating and preserving order
        var craftPick = new CraftScriptState(1).Decide(new List<CraftRow>(), new CraftFacts
        {
            Step = GoalKind.Craft, StepKey = "2:craft CopperSword", Now = 10f, Hp = 100, MaxHp = 100, Hunger = 80,
            MaterialShort = true, ShortItem = "CopperBar",
            ShortItems = new List<string> { "CopperBar", "Wood", "CopperBar" },
            StationId = "CopperWorkbench",
        }, CraftScriptParams.Default);
        Check(craftPick.Blocked && !craftPick.MoveBlocked
              && craftPick.RelatedItems.SequenceEqual(new[] { "CopperBar", "Wood", "CopperWorkbench" }),
            "SR7B-3b craft material shortage deduplicates ShortItems + StationId in order");

        // CleanRelatedItems filters non-ObjectID tokens and CopyOf deep-copies non-null list
        var mixed = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked, Why = StepWhy.MaterialShort, GoalDo = "craft", Step = "craft X 1",
            RelatedItems = new List<string> { "", null, "나무", "lowerCase", "chest:1,2", "CopperOre", "Wood", "CopperOre" },
            DoneN = -1, GroundCut = -1, HeldCut = -1,
        });
        var copied = StepResult.CopyOf(mixed);
        copied.RelatedItems.Add("TinOre");
        var nullItems = new StepResult { RelatedItems = null };
        var nullCopied = StepResult.CopyOf(nullItems);
        Check(mixed.RelatedItems.SequenceEqual(new[] { "CopperOre", "Wood" })
              && copied.RelatedItems.SequenceEqual(new[] { "CopperOre", "Wood", "TinOre" })
              && nullCopied.RelatedItems != null && nullCopied.RelatedItems.Count == 0,
            "SR7B-3c CleanRelatedItems keeps English ObjectIDs only and CopyOf deep-copies non-null list");
    }

    static void RefusalLifecycleAndWiring()
    {
        AIStepRefusal.Clear();
        string iw = AIStepRefusal.ItemWords("시설 부족", "CookingPot", "Furnace");
        AIStepRefusal.AddItem("CopperOre");
        AIStepRefusal.AddItems(new[] { "TinOre" });
        Check(iw == "시설 부족"
              && AIStepRefusal.RelatedItems != null && AIStepRefusal.RelatedItems.Count == 4,
            "SR7B-4a ItemWords, AddItem, and AddItems record RelatedItems while returning words verbatim");

        var first = AIStepRefusal.Take();
        var second = AIStepRefusal.Take();
        Check(first.RelatedItems.SequenceEqual(new[] { "CookingPot", "Furnace", "CopperOre", "TinOre" })
              && second.RelatedItems != null && second.RelatedItems.Count == 0
              && AIStepRefusal.RelatedItems == null,
            "SR7B-4b Take returns RelatedItems and clears all refusal marks");

        // Dead APIs removed: AIStepRefusal has no MoveWords/MoveBlocked and CraftFacts has no RelatedItems
        Check(typeof(AIStepRefusal).GetMethod("MoveWords", BindingFlags.Public | BindingFlags.Static) == null
              && typeof(AIStepRefusal).GetProperty("MoveBlocked", BindingFlags.Public | BindingFlags.Static) == null
              && typeof(AIStepRefusal.Mark).GetField("MoveBlocked", BindingFlags.Public | BindingFlags.Instance) == null
              && typeof(CraftFacts).GetField("RelatedItems", BindingFlags.Public | BindingFlags.Instance) == null,
            "SR7B-4c dead producer-less MoveWords, Mark.MoveBlocked, and CraftFacts.RelatedItems are removed");

        // Roslyn wiring checks: Basis.Of called once in DecideNow, StepCannotStart sets MoveBlocked=false and forwards mark.RelatedItems, no direct reads
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var decideNow = RoslynRules.FindMethod(sr, "DecideNow");
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var scs = RoslynRules.FindMethod(pl, "StepCannotStart");
        var directReaders = new List<string>();
        foreach (var f in Directory.GetFiles(RoslynScene.ScriptsRoot, "*.cs", SearchOption.AllDirectories))
        {
            var r = RoslynRules.ParseFullPath(f);
            if (RoslynRules.HasMemberAccess(r, "AIStepRefusal.RelatedItems"))
                directReaders.Add(Path.GetFileName(f));
        }
        Check(decideNow != null && RoslynRules.CountCalls(decideNow, "Basis.Of") == 1
              && RoslynRules.HasAssignmentTo(decideNow, "x.Basis") && RoslynRules.HasAssignmentTo(decideNow, "x.BasisReason")
              && scs != null && RoslynRules.HasMemberAccess(scs, "mark.RelatedItems") && !RoslynRules.HasMemberAccess(scs, "mark.MoveBlocked")
              && directReaders.Count == 0,
            "SR7B-4d DecideNow calls Basis.Of once for Words+Reason, StepCannotStart forwards mark.RelatedItems with MoveBlocked=false, no direct refusal reads");
    }

    static void PlaceNoWalkCachePreservesNoWay()
    {
        string cacheSrc = RoslynScene.Method("AIPlaces.cs", "AIPlaceGoal", "TryAreaGoCached", 6);
        string driver = @"
using System;
using System.Text;
using Unity.Mathematics;

namespace PlaceNoWalkCacheSceneNS
{
    public sealed class State
    {
        public PlaceNoChoiceFact LastWhy = PlaceNoChoiceFact.Empty;
        public bool LastWhyNoWay;
        public string NoWalkAsk = """";
        public PlaceNoChoiceFact NoWalkWhy = PlaceNoChoiceFact.Empty;
        public bool NoWalkNoWay;
        public float NoWalkAt;
        public int2 NoWalkFrom;
    }

    public static class AIPlaceGoal
    {
        " + cacheSrc + @"

        public static bool Run(out string detail)
        {
            var st = new State();
            var ask = new StringBuilder(""a|1,2|3,4"");
            var noRoute = new PlaceNoChoiceFact(false, PlaceNoChoiceKind.NoRoute, ""기지(으)로 갈 길 없음"");
            int goCalls = 0;

            bool r1 = TryAreaGoCached(st, ask, 10f, new int2(0, 0), () => { goCalls++; st.LastWhy = noRoute; st.LastWhyNoWay = true; }, () => false);
            bool saveOk = !r1 && goCalls == 1 && st.NoWalkAsk == ""a|1,2|3,4"" && ReferenceEquals(st.NoWalkWhy, noRoute) && st.NoWalkNoWay && st.LastWhyNoWay;

            // Simulate next build resetting LastWhyNoWay=false before cache hit
            st.LastWhy = PlaceNoChoiceFact.Empty;
            st.LastWhyNoWay = false;
            bool r2 = TryAreaGoCached(st, ask, 11f, new int2(0, 0), () => { goCalls++; }, () => false);
            bool hitOk = !r2 && goCalls == 1 && ReferenceEquals(st.LastWhy, noRoute) && st.LastWhyNoWay;

            // Move outside cache range and succeed -> clears NoWalkAsk and NoWalkNoWay while restoring previous state
            var prevWhy = new PlaceNoChoiceFact(false, PlaceNoChoiceKind.NoSpot, ""이전 사유"");
            st.LastWhy = prevWhy;
            st.LastWhyNoWay = false;
            bool r3 = TryAreaGoCached(st, ask, 12f, new int2(50, 50), () => { goCalls++; }, () => true);
            bool missOk = r3 && goCalls == 2 && ReferenceEquals(st.LastWhy, prevWhy) && !st.LastWhyNoWay && st.NoWalkAsk == """" && !st.NoWalkNoWay;

            detail = $""save={saveOk} hit={hitOk} miss={missOk} goCalls={goCalls}"";
            return saveOk && hitOk && missOk;
        }
    }
}
";
        var asm = RoslynScene.Compile("PlaceNoWalkCacheScene", driver);
        var mi = asm.GetType("PlaceNoWalkCacheSceneNS.AIPlaceGoal").GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
        var args = new object[] { null };
        bool sceneOk = (bool)mi.Invoke(null, args);
        bool fieldReg = AIWFields.Table.Any(l => l.StartsWith("AIPlaceGoal.State.NoWalkNoWay\t", StringComparison.Ordinal));
        Check(sceneOk && fieldReg,
            $"SR7B-4e AIPlaceGoal NoWalk cache saves and restores LastWhyNoWay on hit and clears on miss ({args[0]})");
    }

    static void BridgeJsonV6()
    {
        Check(AIReportGoal.SideV == 6, "SR7B-5a AIReportGoal.SideV is 6");

        // Held plan: both last and stopped carry move_blocked=true and items=["CopperOre","Furnace"]
        var heldRes = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked, Why = StepWhy.NoChestRoom, GoalDo = "store", Where = "chest:2,-12",
            MoveBlocked = true, RelatedItems = new List<string> { "CopperOre", "Furnace" },
            Step = "store Wood 7 chest:2,-12", Source = "llm:claude#1",
            DoneN = -1, GroundCut = -1, HeldCut = -1, Ended = new EndedGoal { Do = "store", Item = "Wood" },
        });
        var heldPlan = new AIPlanQueue();
        heldPlan.Set("llm:claude#1", new List<PlanStep> { new PlanStep("store", "Wood", 7, "chest:2,-12") });
        heldPlan.Hold(heldRes, 100f);
        var heldGoalFacts = new GoalFacts
        {
            Real = false, LastEnd = heldRes, Plan = heldPlan, NowT = 100f, Unix = 1733500100L,
        };
        var heldDoc = JsonDocument.Parse(AIReportGoal.BridgeJson(heldGoalFacts, Esc, AIReportFourZone.Render(new FourZoneInput { Goal = heldGoalFacts, NowT = 100f, Unix = 1733500100L, Esc = Esc }).Exposure)).RootElement;
        var hLast = heldDoc.GetProperty("last");
        var hStop = heldDoc.GetProperty("stopped");
        Check(heldDoc.GetProperty("v").GetInt32() == 6
              && hLast.GetProperty("move_blocked").GetBoolean()
              && hLast.GetProperty("items").GetArrayLength() == 2
              && hLast.GetProperty("items")[0].GetString() == "CopperOre"
              && hLast.GetProperty("items")[1].GetString() == "Furnace"
              && hStop.GetProperty("move_blocked").GetBoolean()
              && hStop.GetProperty("items").GetArrayLength() == 2
              && hStop.GetProperty("items")[0].GetString() == "CopperOre"
              && hStop.GetProperty("items")[1].GetString() == "Furnace",
            "SR7B-5b BridgeJson v6 serializes move_blocked and items on both last and held stopped");

        // Non-held stopped plan: stopped always emits move_blocked=false, items=[]
        var stopPlan = new AIPlanQueue();
        stopPlan.Set("llm:claude#2", new List<PlanStep> { new PlanStep("gather", "Wood", 5) });
        stopPlan.Stop("hold: test", answerReport: 2, head: "hold");
        var stopGoalFacts = new GoalFacts
        {
            Real = false, LastEnd = heldRes, Plan = stopPlan, NowT = 100f, Unix = 1733500100L,
        };
        var stopDoc = JsonDocument.Parse(AIReportGoal.BridgeJson(stopGoalFacts, Esc, AIReportFourZone.Render(new FourZoneInput { Goal = stopGoalFacts, NowT = 100f, Unix = 1733500100L, Esc = Esc }).Exposure)).RootElement;
        var nhStop = stopDoc.GetProperty("stopped");
        Check(!nhStop.GetProperty("move_blocked").GetBoolean() && nhStop.GetProperty("items").GetArrayLength() == 0,
            "SR7B-5c BridgeJson v5 emits move_blocked=false and items=[] for non-held stopped plan");
    }

    static void CraftShortageMultiCallParity()
    {
        const string stationWhere = "station:WoodenWorkbench@0,0";
        var rows = new List<CraftMaterialRow> { new CraftMaterialRow("Wood", 3, 1, 0) };
        int remMore = AIGoalCount.NeedToAdd(AIGoalCount.More, 10, 0, 0);
        int calls = AICraftShortage.RemainingCalls(remMore, 3);
        var eval = AICraftShortage.Evaluate(rows, remMore, 3, true, AIStockScope.NearCraftLabel);

        var planStep = new PlanStep("craft", "Torch", 10, stationWhere) { CountIs = AIGoalCount.More };
        var w = new PlanWorld
        {
            Craft = (it, wh) => it == "Torch" ? new PlanCraftCost { OutPerCall = 3, Costs = { ("Wood", 3) } } : null,
        };
        w.BagMaterial["Wood"] = 1;
        w.BagTotal["Wood"] = 1;
        var walk = AIPlanMaterials.Walk(new List<PlanStep> { planStep }, w);

        var facts = new CraftFacts
        {
            Step = GoalKind.Craft, StepKey = "1:craft Torch 10", Now = 10f, Hp = 100, MaxHp = 100, Hunger = 80,
            MaterialShort = eval.MaterialShort, ShortItem = eval.ShortItem, ShortText = eval.ShortText,
            ShortItems = new List<string>(eval.ShortItems), StationKnown = true, StationId = "WoodenWorkbench",
        };
        var pick = new CraftScriptState(1).Decide(new List<CraftRow>(), facts, CraftScriptParams.Default);
        Check(calls == 4 && eval.MaterialShort && eval.ShortItem == "Wood"
              && eval.ShortItems.SequenceEqual(new[] { "Wood" })
              && eval.ShortText == "Wood 1/12(가방 1, 제작대 10칸 안 상자 0)"
              && walk.Direct.Count == 1 && walk.Direct[0].Item == "Wood" && walk.Direct[0].Have == 1 && walk.Direct[0].Need == 12
              && eval.ShortText.StartsWith($"{walk.Direct[0].Item} {walk.Direct[0].Have}/{walk.Direct[0].Need}(", StringComparison.Ordinal)
              && pick.Blocked && pick.BlockedWhy.Contains("Wood 1/12("),
            "SR7B-6a multi-call craft shortage expands to all remaining calls (Wood 1/12) matching plan.short");

        // Total count mode: already holding 4 of 10 -> remaining 6 -> 2 calls -> Wood 1/6
        int remTotal = AIGoalCount.NeedToAdd(AIGoalCount.Total, 10, 4, 0);
        var evalTotal = AICraftShortage.Evaluate(rows, remTotal, 3, true, AIStockScope.NearCraftLabel);
        var totalStep = new PlanStep("craft", "Torch", 10, stationWhere) { CountIs = AIGoalCount.Total };
        w.BagMaterial["Torch"] = 4;
        w.BagTotal["Torch"] = 4;
        var walkTotal = AIPlanMaterials.Walk(new List<PlanStep> { totalStep }, w);
        Check(remTotal == 6 && AICraftShortage.RemainingCalls(remTotal, 3) == 2
              && evalTotal.ShortText == "Wood 1/6(가방 1, 제작대 10칸 안 상자 0)"
              && walkTotal.Direct.Count == 1 && walkTotal.Direct[0].Have == 1 && walkTotal.Direct[0].Need == 6,
            "SR7B-6b total count mode craft shortage matches remaining NeedToAdd calls (Wood 1/6)");

        // Wiring check: CraftMaterialFacts calls StepProgress, NeedToAdd, sel.BaseOutput, and AICraftShortage
        var cs = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var matFn = RoslynRules.FindMethod(cs, "CraftMaterialFacts", "AIBrain");
        Check(RoslynRules.HasCall(matFn, "AIGoals.StepProgress")
              && RoslynRules.HasCall(matFn, "AIGoalCount.NeedToAdd")
              && RoslynRules.HasMemberAccess(matFn, "sel.BaseOutput")
              && RoslynRules.HasCall(matFn, "AICraftShortage.Evaluate")
              && RoslynRules.HasCall(matFn, "AICraftShortage.ApplyShareShort"),
            "SR7B-6c CraftMaterialFacts wires StepProgress, NeedToAdd, sel.BaseOutput, and AICraftShortage");
    }

    static void CraftShortageOneCallFeasibility()
    {
        // 1 of 2 materials short for 1 call, 2nd enough for 1 call but short for 4 calls; 3rd sufficient for all 4 calls
        var rowsA = new List<CraftMaterialRow>
        {
            new CraftMaterialRow("Wood", 3, 1, 0),
            new CraftMaterialRow("CopperBar", 2, 2, 0),
            new CraftMaterialRow("Slime", 1, 10, 0),
        };
        var evalA = AICraftShortage.Evaluate(rowsA, 10, 3, true, AIStockScope.NearCraftLabel);
        Check(evalA.MaterialShort && evalA.ShortItem == "Wood"
              && evalA.ShortItems.SequenceEqual(new[] { "Wood", "CopperBar" })
              && evalA.ShortText.Contains("Wood 1/12(") && evalA.ShortText.Contains("CopperBar 2/8(")
              && !evalA.ShortText.Contains("Slime"),
            "SR7B-7a one-call short triggers block and reports all materials short across total calls");

        // Reverse order: total-only short item first, one-call short item second -> ShortItem preserves one-call repeat key
        var rowsB = new List<CraftMaterialRow>
        {
            new CraftMaterialRow("CopperBar", 2, 2, 0),
            new CraftMaterialRow("Wood", 3, 1, 0),
        };
        var evalB = AICraftShortage.Evaluate(rowsB, 10, 3, true, AIStockScope.NearCraftLabel);
        Check(evalB.MaterialShort && evalB.ShortItem == "Wood"
              && evalB.ShortItems.SequenceEqual(new[] { "CopperBar", "Wood" })
              && evalB.ShortText.Contains("CopperBar 2/8(") && evalB.ShortText.Contains("Wood 1/12("),
            "SR7B-7b ShortItem repeat key prefers first one-call short item over earlier total-only short item");

        // Sufficient for 1 call (Wood 6 >= 3) even though short for 4 calls (6 < 12) -> NOT blocked
        var rowsC = new List<CraftMaterialRow> { new CraftMaterialRow("Wood", 3, 6, 0) };
        var evalC = AICraftShortage.Evaluate(rowsC, 10, 3, true, AIStockScope.NearCraftLabel);
        Check(!evalC.MaterialShort && evalC.ShortItem == "" && evalC.ShortText == "" && evalC.ShortItems.Count == 0,
            "SR7B-7c one-call sufficient with total shortage keeps MaterialShort=false");
    }

    static void CraftShortageK2Boundaries()
    {
        // where == "" (chestsCounted == false) keeps bag-only wording without chest scope
        var rows = new List<CraftMaterialRow> { new CraftMaterialRow("Wood", 3, 1, 0) };
        var noWhere = AICraftShortage.Evaluate(rows, 10, 3, false, "");
        Check(noWhere.MaterialShort
              && noWhere.ShortText == "Wood 1/12(가방 1개; 목표가 만들 곳 where를 정하지 않아 상자는 셈에 넣지 않음)"
              && !noWhere.ShortText.Contains(AIStockScope.NearCraftLabel),
            "SR7B-8a unset where keeps bag-only wording without chest counts");

        // Three non-count share constraint branches executed through production AIBrain.CraftMaterialFacts via RoslynScene
        string matSrc = RoslynScene.Method("AIBrain.CraftScript.cs", "AIBrain", "CraftMaterialFacts", 4);
        string shareDriver = @"
namespace Unity.Transforms
{
    public struct LocalTransform { public Unity.Mathematics.float3 Position; }
}

namespace CraftShare3SceneNS
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Unity.Mathematics;

    public enum ObjectID { None = 0, Torch, Wood, CopperBar, TinBar, WoodenWorkbench }

    public struct Entity
    {
        public int Id;
        public static readonly Entity Null = new Entity { Id = 0 };
        public static bool operator ==(Entity a, Entity b) => a.Id == b.Id;
        public static bool operator !=(Entity a, Entity b) => a.Id != b.Id;
        public override bool Equals(object o) => o is Entity e && e.Id == Id;
        public override int GetHashCode() => Id;
    }

    public sealed class EntityMgr
    {
        public Unity.Transforms.LocalTransform GetComponentData<T>(Entity e) => new Unity.Transforms.LocalTransform();
    }

    public sealed class World { public EntityMgr EntityManager = new EntityMgr(); }
    public sealed class AIObservation { public float3 pos; }
    public sealed class GoalData
    {
        public GoalKind kind = GoalKind.Craft;
        public ObjectID item = ObjectID.Torch;
        public string where = """";
        public string countIs = AIGoalCount.More;
        public int count = 10;
    }
    public sealed class SelStub
    {
        public int BaseOutput = 1;
        public List<(ObjectID id, int need)> Costs = new List<(ObjectID id, int need)>();
    }
    public sealed class HaveStub { public long Total; }

    public static class AIBody
    {
        public static Dictionary<ObjectID, int> Inv = new Dictionary<ObjectID, int>();
        public static Dictionary<ObjectID, int> InventoryCounts(World s, Entity p) => Inv;
        public static int2 TileOf(float3 p) => new int2((int)p.x, (int)p.z);
    }

    public static class AIMemory
    {
        public static List<(ObjectID id, int2 tile)> Stations = new List<(ObjectID id, int2 tile)>();
        public static List<(ObjectID id, int2 tile)> RememberedStations(float3 pos) => Stations;
    }

    public static class AIChestStock
    {
        public static StockPart NextNear;
        public static StockPart Near(int2 at, string label, AIStockScope.NearKind kind) => NextNear;
        public static StockPart NearNow(World s, Entity p, Entity st, StockPart near) => near;
        public static StockPart BaseOfTile(int x, int y) => null;
    }

    public static class AIGoals
    {
        public static void StepProgress(World s, Entity p, out HaveStub have, out long got, out int c, out int m)
        { have = new HaveStub(); got = 0; c = 0; m = 0; }
    }

    public static class AICraft
    {
        public static SelStub NextSel;
        public static Entity NextRead = Entity.Null;
        public static List<(ObjectID id, int need, int have)> NextMaterials = new List<(ObjectID id, int need, int have)>();
        public static string NextShareDraw;
        public static int NextDepCalls = 1;
        public static string NextDepMsg;
        public static string NextShareAt;

        public static SelStub StepRecipe(World s, Entity p, ObjectID item, string where, out Entity read)
        { read = NextRead; return NextSel; }
        public static List<(ObjectID id, int need, int have)> Materials(World s, Entity p, ObjectID item, int n) => NextMaterials;
        public static List<(ObjectID id, int need, int have)> RememberedUnitMaterials(World s, Entity p, ObjectID item, int2 tile, ObjectID stationId) => NextMaterials;
        public static string ShareDrawShort(World s, Entity p, SelStub sel) => NextShareDraw;
        public static int DepositFirstCalls(SelStub sel, out string msg) { msg = NextDepMsg; return NextDepCalls; }
        public static string ShareDrawShortAt(int2 tile, List<(string item, int need, int bag, int chests)> counted) => NextShareAt;
        public static List<(ObjectID id, int2 tile)> KnownMemoryAndBaseStations(float3 pos) => AIMemory.RememberedStations(pos);
        public static List<(ObjectID id, int2 tile)> RememberedStationsFor(World s, Entity p, ObjectID item, string kindFilter = """") => new List<(ObjectID id, int2 tile)>();
        public struct ButtonCostContext { }
        public static ButtonCostContext CaptureButtonCostContext(World s, Entity p) => default;
        public static bool TryPrefabUnitButtonCosts(World s, Entity p, ObjectID sid, int2 tile, ObjectID item, in ButtonCostContext ctx, out int baseOut, out List<(ObjectID id, int need)> costs)
        { baseOut = 1; costs = null; return false; }
        public static bool IsMaterialShortAt(World s, Entity p, ObjectID item, int2 at, string where, ObjectID stationId = ObjectID.None) => false;
        public static bool IsLockedByInactiveBossStatue(World s, Entity p, ObjectID item) => false;
    }

    public static class AIBrain
    {
        public static GoalData Goal = new GoalData();
        private static void CraftStationFacts(World server, Entity player, AIObservation o, Entity read, bool hand, string where, int2? memTile, ObjectID memId, CraftFacts f) { }
        private static string BaseNote(StockPart basePart, StockPart near, string id) => """";
        " + matSrc + @"

        public static bool RunShareBranches(out string detail)
        {
            var w = new World();
            var obs = new AIObservation();
            string shareMsg = ""공용: 남의 계획 몫이라 쓰지 않음 — CopperBar 모자람 6(곁 상자 6 중 남의 계획 몫으로 잡힌 수 6)"";
            string depMsg = AIPlanShare.CraftDepositFirstText(""TinBar"", 4, 4);
            var costs = new List<(ObjectID id, int need)>
            {
                (ObjectID.Wood, 2), (ObjectID.CopperBar, 2), (ObjectID.TinBar, 2),
            };
            StockPart MakeNearWithUnseen()
            {
                var sp = new StockPart { Label = AIStockScope.NearCraftLabel };
                sp.Items[""Wood""] = 10; sp.Items[""CopperBar""] = 10; sp.Items[""TinBar""] = 10;
                sp.Unseen.Add(new StockChest());
                return sp;
            }

            // Branch 1: ShareDrawShort -> MaterialShort=true, ChestUnknown cleared (true -> false)
            Goal = new GoalData { kind = GoalKind.Craft, item = ObjectID.Torch, where = ""station:WoodenWorkbench@3,4"" };
            AIBody.Inv = new Dictionary<ObjectID, int> { { ObjectID.Wood, 1 }, { ObjectID.CopperBar, 1 }, { ObjectID.TinBar, 1 } };
            AIChestStock.NextNear = MakeNearWithUnseen();
            AICraft.NextSel = new SelStub { BaseOutput = 1, Costs = costs };
            AICraft.NextRead = new Entity { Id = 7 };
            AICraft.NextShareDraw = shareMsg;
            AICraft.NextDepCalls = 1; AICraft.NextDepMsg = null; AICraft.NextShareAt = null;
            var fDraw = new CraftFacts();
            CraftMaterialFacts(w, Entity.Null, obs, fDraw);

            // Branch 2: DepositFirstCalls <= 0 -> MaterialShort=true, ChestUnknown cleared (true -> false)
            AIChestStock.NextNear = MakeNearWithUnseen();
            AICraft.NextShareDraw = null;
            AICraft.NextDepCalls = 0; AICraft.NextDepMsg = depMsg;
            var fDep = new CraftFacts();
            CraftMaterialFacts(w, Entity.Null, obs, fDep);

            // Branch 3: Remembered station out of view (ShareDrawShortAt) -> MaterialShort=true, ChestUnknown preserved (true)
            AIChestStock.NextNear = MakeNearWithUnseen();
            AICraft.NextSel = null;
            AICraft.NextRead = Entity.Null;
            AICraft.NextMaterials = new List<(ObjectID id, int need, int have)>
            {
                (ObjectID.Wood, 2, 1), (ObjectID.CopperBar, 2, 1), (ObjectID.TinBar, 2, 1),
            };
            AIMemory.Stations = new List<(ObjectID id, int2 tile)> { (ObjectID.WoodenWorkbench, new int2(3, 4)) };
            AICraft.NextShareDraw = null; AICraft.NextDepCalls = 1; AICraft.NextDepMsg = null;
            AICraft.NextShareAt = shareMsg;
            var fMem = new CraftFacts();
            CraftMaterialFacts(w, Entity.Null, obs, fMem);

            detail = $""draw=({fDraw.MaterialShort},{fDraw.ChestUnknown},{fDraw.ShortItem}) dep=({fDep.MaterialShort},{fDep.ChestUnknown},{fDep.ShortItem}) mem=({fMem.MaterialShort},{fMem.ChestUnknown},{fMem.ShortItem})"";
            return fDraw.MaterialShort && !fDraw.ChestUnknown && fDraw.ShortText == shareMsg
                && fDraw.ShortItem == ""CopperBar"" && fDraw.ShortItems.SequenceEqual(new[] { ""CopperBar"" })
                && fDep.MaterialShort && !fDep.ChestUnknown && fDep.ShortText == depMsg
                && fDep.ShortItem == ""TinBar"" && fDep.ShortItems.SequenceEqual(new[] { ""TinBar"" })
                && fMem.MaterialShort && fMem.ChestUnknown && fMem.ShortText == shareMsg
                && fMem.ShortItem == ""CopperBar"" && fMem.ShortItems.SequenceEqual(new[] { ""CopperBar"" });
        }
    }
}
";
        var shareAsm = RoslynScene.Compile("CraftShare3Scene", shareDriver);
        var shareMi = shareAsm.GetType("CraftShare3SceneNS.AIBrain").GetMethod("RunShareBranches", BindingFlags.Public | BindingFlags.Static);
        var shareArgs = new object[] { null };
        bool shareOk = (bool)shareMi.Invoke(null, shareArgs);
        Check(shareOk,
            $"SR7B-8b production CraftMaterialFacts share branches (ShareDrawShort / DepositFirstCalls / ShareDrawShortAt) preserve text, ShortItem, and ChestUnknown ({shareArgs[0]})");

        // Out-of-view remembered station fallback (sel == null -> per = 1) vs plan remembered recipe (OutPerCall = 3)
        var fallbackEval = AICraftShortage.Evaluate(rows, 10, 1, true, AIStockScope.NearCraftLabel);
        var w = new PlanWorld
        {
            Craft = (it, wh) => it == "Torch" ? new PlanCraftCost { OutPerCall = 3, Costs = { ("Wood", 3) } } : null,
        };
        w.BagMaterial["Wood"] = 1;
        w.BagTotal["Wood"] = 1;
        var planWalk = AIPlanMaterials.Walk(new List<PlanStep> { new PlanStep("craft", "Torch", 10, "station:WoodenWorkbench@0,0") { CountIs = AIGoalCount.More } }, w);
        Check(AICraftShortage.RemainingCalls(10, 1) == 10
              && fallbackEval.ShortText == "Wood 1/30(가방 1, 제작대 10칸 안 상자 0)"
              && planWalk.Direct.Count == 1 && planWalk.Direct[0].Need == 12,
            "SR7B-8c out-of-view station fallback uses per=1 (Wood 1/30) while plan remembered recipe uses OutPerCall=3 (1/12)");
    }

    static void SmeltTakeEmptyBranches()
    {
        string branchSrc = RoslynScene.Method("AIBrain.CraftScript.cs", "AIBrain", "ApplyEmptyTakeRecheckBranch", 4);
        string driver = @"
using System;

namespace SmeltEmptyBranchSceneNS
{
    public static class AIBrain
    {
        " + branchSrc + @"
        public static int Call(string why, bool emptyPassed, string emptyText, Func<string, bool> blockedRecheck, out string whyOut)
        {
            whyOut = why;
            return ApplyEmptyTakeRecheckBranch(ref whyOut, emptyPassed, emptyText, blockedRecheck);
        }
    }
}
";
        var asm = RoslynScene.Compile("SmeltEmptyBranchScene", driver);
        var callMi = asm.GetType("SmeltEmptyBranchSceneNS.AIBrain")
            .GetMethod("Call", BindingFlags.Public | BindingFlags.Static);

        const string baseWhy = "꺼낼 것도 기다릴 가공도 없음";
        const string emptyNote = "station:Furnace@3,0에서 내가 꺼낼 CopperBar이(가) 없음 — 이번 단계 가방 확보 0개라 완료가 아님(빈손 꺼내기).";

        // Branch 1: EmptyTakeRecheck == true -> early return (1), no C5 call, why unchanged
        int c5Count1 = 0;
        var args1 = new object[] { baseWhy, true, emptyNote, (Func<string, bool>)(_ => { c5Count1++; return true; }), null };
        int rc1 = (int)callMi.Invoke(null, args1);
        string why1 = (string)args1[4];
        Check(rc1 == 1 && why1 == baseWhy && c5Count1 == 0,
            "SR7B-9a empty-take branch 1: EmptyTakeRecheck true returns early without calling C5");

        // Branch 2: EmptyTakeRecheck == false && emptyText != null -> appends " · " + emptyText, no "smelt_take_empty", skips C5, proceeds to EndBlocked (0)
        int c5Count2 = 0;
        var args2 = new object[] { baseWhy, false, emptyNote, (Func<string, bool>)(_ => { c5Count2++; return true; }), null };
        int rc2 = (int)callMi.Invoke(null, args2);
        string why2 = (string)args2[4];
        Check(rc2 == 0 && why2 == baseWhy + " · " + emptyNote
              && !why2.Contains("smelt_take_empty") && !why2.Contains(AISmeltRules.TakeEmptyHead)
              && c5Count2 == 0,
            "SR7B-9b empty-take branch 2: false with emptyText appends plain text without smelt_take_empty and skips C5");

        // Branch 3a & 3b: EmptyTakeRecheck == false && emptyText == null -> calls C5 (2 when inserted, 0 when not)
        int c5Count3a = 0; string c5Why3a = null;
        var args3a = new object[] { baseWhy, false, null, (Func<string, bool>)(w => { c5Count3a++; c5Why3a = w; return true; }), null };
        int rc3a = (int)callMi.Invoke(null, args3a);
        string why3a = (string)args3a[4];

        int c5Count3b = 0; string c5Why3b = null;
        var args3b = new object[] { baseWhy, false, null, (Func<string, bool>)(w => { c5Count3b++; c5Why3b = w; return false; }), null };
        int rc3b = (int)callMi.Invoke(null, args3b);
        string why3b = (string)args3b[4];

        Check(rc3a == 2 && why3a == baseWhy && c5Count3a == 1 && c5Why3a == baseWhy
              && rc3b == 0 && why3b == baseWhy && c5Count3b == 1 && c5Why3b == baseWhy,
            "SR7B-9c empty-take branch 3: false with null emptyText calls C5 and returns inserted (2) or EndBlocked (0)");

        // Wiring check: CraftScriptApply orders EmptyTakeRecheck -> ApplyEmptyTakeRecheckBranch -> BlockedRecheck -> EndBlocked,
        // AIBrain.CraftScript.cs has no TakeEmptyHead / smelt_take_empty, and AISmelt.cs retains Player.log constant usage
        var cs = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var applyFn = RoslynRules.FindMethod(cs, "CraftScriptApply", "AIBrain");
        var smelt = RoslynRules.Parse("AISmelt.cs");
        bool orderOk = RoslynRules.OrderOk(applyFn,
            n => RoslynRules.CallSpan(n, "AIPlanner.EmptyTakeRecheck"),
            n => RoslynRules.CallSpan(n, "ApplyEmptyTakeRecheckBranch"),
            n => RoslynRules.CallSpan(n, "AIPlanner.BlockedRecheck"),
            n => RoslynRules.CallSpan(n, "AIGoals.EndBlocked"));
        Check(orderOk
              && !RoslynRules.HasMemberAccess(cs, "AISmeltRules.TakeEmptyHead")
              && !RoslynRules.HasStringLiteral(cs, "smelt_take_empty")
              && RoslynRules.HasMemberAccess(smelt, "AISmeltRules.TakeEmptyHead"),
            "SR7B-9d CraftScriptApply preserves 3-branch wiring without TakeEmptyHead while AISmelt keeps Player.log prefix");
    }
}
