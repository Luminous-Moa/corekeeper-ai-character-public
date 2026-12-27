// Unit and AST wiring tests for Core/AIMaintenanceScript.cs and AIBrain.MaintenanceScript.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class MaintenanceScriptTests
{
    static readonly MaintenanceScriptParams P = MaintenanceScriptParams.Default;

    static MaintRow Row(MaintRole role, string key, string kind = "maintain", float dist = 1f, float enemyDist = -1f, bool oneHit = false)
        => new MaintRow { Role = role, Key = key, ExKey = key, Kind = kind, Dist = dist, EnemyDist = enemyDist, OneHitEnemy = oneHit };

    static MaintScriptFacts Facts(float now = 0f, string mode = "repair", string stepKey = "maint:1")
        => new MaintScriptFacts { Now = now, Mode = mode, StepKey = stepKey, Hp = 100, MaxHp = 100, Hunger = 80 };

    static string ReadS(string file) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", file)).Replace("\r\n", "\n");

    public static void Run()
    {
        TestRegistryAndClsOf();
        TestRepairOrderAndThreshold();
        TestGoalRepairStateAndCaps();
        TestStationSelectionAndCanAct();
        TestDecisionOrderAndInFlightGuard();
        TestWiringAstPins();
        TestBatchContractAndScrapChecks();
        TestScrapFailures();
        TestFacilityAccess();
    }

    static void TestRegistryAndClsOf()
    {
        var areas = StepAreaWiringTests.AreaNames();
        bool allRealOwned = Enum.GetValues(typeof(GoalKind)).Cast<GoalKind>()
            .Where(k => k != GoalKind.None && k != GoalKind.Free)
            .All(k => StepAreaWiringTests.OwnerOf(k) != "");
        Program.Check(areas.Count == 6
            && areas[4] == "maintenance"
            && MaintenanceStepRules.It.Owns(GoalKind.Maintenance)
            && !MaintenanceStepRules.It.Owns(GoalKind.Craft)
            && StepAreaWiringTests.OwnerOf(GoalKind.Maintenance) == "maintenance"
            && StepAreaWiringTests.OwnerOf(GoalKind.None) == ""
            && allRealOwned,
            "MS-1: 'maintenance' is the 5th area of _stepAreas, MaintenanceStepRules owns its goal kind and all real GoalKinds are owned");

        // Six maintenance block outcomes pinned to existing StepWhy enum values and AIStepResult.ClsOf strings.
        Program.Check(
            AIStepResult.ClsOf(StepWhy.MaterialShort) == "cannot_craft"
            && AIStepResult.ClsOf(StepWhy.NoItem) == "no_item"
            && AIStepResult.ClsOf(StepWhy.WrongWhere) == "wrong_where"
            && AIStepResult.ClsOf(StepWhy.Stalled) == "stalled"
            && AIStepResult.ClsOf(StepWhy.NothingToDo) == "only_wait",
            "MS-2: StepWhy -> AIStepResult.ClsOf mapping pinned for all maintenance block categories");
    }

    static void TestRepairOrderAndThreshold()
    {
        // Auto-repair threshold: strictly below 60% (59/100 included, 60/100 excluded); explicit target allows < 100%.
        Program.Check(
            AIMaintenanceScript.AutoRepairPercent == 60
            && AIMaintenanceScript.NeedsAutoRepair(0, 100)
            && AIMaintenanceScript.NeedsAutoRepair(59, 100)
            && !AIMaintenanceScript.NeedsAutoRepair(60, 100)
            && !AIMaintenanceScript.NeedsAutoRepair(90, 100)
            && AIMaintenanceScript.NeedsExplicitRepair(90, 100)
            && !AIMaintenanceScript.NeedsExplicitRepair(100, 100),
            "MS-3: AutoRepairPercent=60 includes 0% and 59%, excludes 60%; explicit target includes 90% and excludes 100%");

        var items = new List<MaintSlotRank>
        {
            new MaintSlotRank { Slot = 5, ItemId = "CopperSword", Level = 10, Rarity = 2, Amount = 50, MaxDurability = 100 },
            new MaintSlotRank { Slot = 3, ItemId = "IronPick", Level = 12, Rarity = 1, Amount = 59, MaxDurability = 100 },
            new MaintSlotRank { Slot = 7, ItemId = "IronHelm", Level = 12, Rarity = 3, Amount = 40, MaxDurability = 100 },
            new MaintSlotRank { Slot = 9, ItemId = "IronArmor", Level = 12, Rarity = 3, Amount = 0, MaxDurability = 100 },
            new MaintSlotRank { Slot = 2, ItemId = "IronBoots", Level = 12, Rarity = 3, Amount = 20, MaxDurability = 100 },
            new MaintSlotRank { Slot = 1, ItemId = "IronRing", Level = 12, Rarity = 3, Amount = 20, MaxDurability = 100 },
            new MaintSlotRank { Slot = 4, ItemId = "HighWear", Level = 15, Rarity = 4, Amount = 60, MaxDurability = 100 },
            new MaintSlotRank { Slot = 6, ItemId = "NinetyPct", Level = 16, Rarity = 4, Amount = 90, MaxDurability = 100 },
        };

        var autoOrder = AIMaintenanceScript.PickRepairOrder(items, "", explicitTarget: false);
        var autoSlots = autoOrder.Select(x => x.Slot).ToArray();
        // Expected: Level 12 Rarity 3 -> Broken(9) -> Ratio 20% Slot 1 -> Ratio 20% Slot 2 -> Ratio 40% Slot 7 -> Level 12 Rarity 1 (3) -> Level 10 (5). Slots 4(60%) & 6(90%) excluded.
        Program.Check(autoSlots.SequenceEqual(new[] { 9, 1, 2, 7, 3, 5 }),
            $"MS-4: 4-tier sort order (Level desc -> Rarity desc -> Broken desc -> Ratio asc -> Slot asc) with <60% filter: [{string.Join(",", autoSlots)}]");

        var explicitOrder = AIMaintenanceScript.PickRepairOrder(items, "NinetyPct", explicitTarget: true);
        Program.Check(explicitOrder.Count == 1 && explicitOrder[0].Slot == 6,
            "MS-5: explicit item filter allows >=60% damaged item (90%)");
    }

    static void TestGoalRepairStateAndCaps()
    {
        // 5-scenario confirmation counting with zero duplicates.
        var rg = new GoalRepairState { GoalRev = 7, IsBatch = true };
        rg.Queue.Add(new RepairPin(4, "IronPick", 5, 11));
        rg.Queue.Add(new RepairPin(51, "CopperSword", 3, 22));
        rg.Queue.Add(new RepairPin(53, "CopperHelm", 2, 33));

        // 1) Normal confirmation (+1)
        bool s1 = rg.RecordConfirmed(101, postedRev: 7, repaired: true, slot: 4, itemId: "IronPick");
        // 2) Duplicate confirmation of same run after skill interruption (0) + fresh late confirmation of run 102 (+1)
        bool s2Dup = rg.RecordConfirmed(101, postedRev: 7, repaired: true, slot: 4, itemId: "IronPick");
        bool s2Late = rg.RecordConfirmed(102, postedRev: 7, repaired: true, slot: 51, itemId: "CopperSword");
        // 3) Goal replaced (postedRev mismatch -> 0)
        bool s3Old = rg.RecordConfirmed(103, postedRev: 6, repaired: true, slot: 53, itemId: "CopperHelm");
        // 4) Unconfirmed repair (repaired == false -> 0)
        bool s4Unconf = rg.RecordConfirmed(104, postedRev: 7, repaired: false, slot: 53, itemId: "CopperHelm");
        // 5) ScrapFetch never calls RecordConfirmed; RemainingSlots still has [53]
        int[] rem = rg.RemainingSlots();
        Program.Check(s1 && !s2Dup && s2Late && !s3Old && !s4Unconf
            && rg.DoneItems.Count == 2 && rg.Cursor == 2
            && rem.SequenceEqual(new[] { 53 })
            && rg.PartialDoneWords().Contains("슬롯 4 IronPick") && rg.PartialDoneWords().Contains("슬롯 51 CopperSword"),
            "MS-6: GoalRepairState 5-path count guarantees zero duplicates and tracks RemainingSlots");

        // AllSkippedFull -> not completed, Decide blocks with StepWhy.NothingToDo (prevents false goal_done).
        var fullState = new GoalRepairState { GoalRev = 8, IsBatch = true };
        fullState.Queue.Add(new RepairPin(1, "IronPick", 5, 1));
        fullState.Queue.Add(new RepairPin(2, "CopperSword", 3, 2));
        fullState.SkipCurrentFull();
        fullState.SkipCurrentFull();
        var stFull = new MaintenanceScriptState(1);
        var pFull = stFull.Decide(new List<MaintRow>(), new MaintScriptFacts { Now = 1f, StepKey = "m:full", Hp = 100, MaxHp = 100, Hunger = 80, AllSkippedFull = fullState.AllSkippedFull }, P);
        Program.Check(fullState.AllSkippedFull && !fullState.IsCompleted
            && pFull.Kind == MaintPickKind.Block && pFull.BlockedKind == StepWhy.NothingToDo,
            "MS-7: AllSkippedFull prevents false goal_done and blocks with StepWhy.NothingToDo");

        // SkippedChanged prevents IsCompleted.
        var changedState = new GoalRepairState { GoalRev = 9, IsBatch = true };
        changedState.Queue.Add(new RepairPin(1, "IronPick", 5, 1));
        changedState.Queue.Add(new RepairPin(2, "CopperSword", 3, 2));
        changedState.RecordConfirmed(201, 9, true, 1, "IronPick");
        changedState.SkipCurrentChanged();
        Program.Check(!changedState.IsCompleted && changedState.EndedWithSkippedChanged && changedState.SkippedChangedWords().Contains("슬롯 2 CopperSword"),
            "MS-8: SkippedChanged blocks IsCompleted and formats changed slots");

        // Posted wait timeout cap (15s) even while a maintenance skill is running, same-key repeat cap, and per-runId unconfirmed retry deduplication.
        var stWait = new MaintenanceScriptState(2);
        var fw1 = Facts(now: 10f, stepKey: "m:wait"); fw1.PostedWaiting = true;
        var pw1 = stWait.Decide(new List<MaintRow>(), fw1, P);
        var fw2 = Facts(now: 24f, stepKey: "m:wait"); fw2.PostedWaiting = true;
        var pw2 = stWait.Decide(new List<MaintRow>(), fw2, P);
        var fw3 = Facts(now: 25f, stepKey: "m:wait"); fw3.PostedWaiting = true;
        var pw3 = stWait.Decide(new List<MaintRow>(), fw3, P);

        var stRunWait = new MaintenanceScriptState(21);
        var runRows = new List<MaintRow> { new MaintRow { Kind = "continue", Key = "maintain:repair:s53", ExKey = "maintain:repair:s53" } };
        var frw1 = Facts(now: 10f, stepKey: "m:runwait"); frw1.Running = true; frw1.RunningKey = "maintain:repair:s53"; frw1.RunningMaintWork = true; frw1.PostedWaiting = true;
        var prw1 = stRunWait.Decide(runRows, frw1, P);
        var frw2 = Facts(now: 25.5f, stepKey: "m:runwait"); frw2.Running = true; frw2.RunningKey = "maintain:repair:s53"; frw2.RunningMaintWork = true; frw2.PostedWaiting = true;
        var prw2 = stRunWait.Decide(runRows, frw2, P);

        var stRepeat = new MaintenanceScriptState(22);
        var repRows = new List<MaintRow> { Row(MaintRole.Repair, "maintain:repair:loop") };
        for (int k = 0; k < P.MaxSameKeyRepeats; k++)
        {
            var pk = stRepeat.Decide(repRows, Facts(now: 100f + k * 10f, stepKey: "m:rep"), P);
            stRepeat.NoteDiscard("maintain:repair:loop", 100f + k * 10f, P);
        }
        var pRepBlock = stRepeat.Decide(repRows, Facts(now: 200f, stepKey: "m:rep"), P);

        // two rows failing in turn: each one's own failures count until something is done
        MaintPick InTurn(bool doneBetween)
        {
            var st = new MaintenanceScriptState(23); float t = 100f;
            for (int k = 0; k < P.MaxSameKeyRepeats; k++)
            {
                foreach (var key in new[] { "take:a", "take:b" })
                {
                    st.Decide(new List<MaintRow> { Row(MaintRole.UnusedTake, key) }, Facts(now: t, stepKey: "m:turn"), P);
                    st.NoteEnd(key, 1, "fail", t, P);
                    t += 1f;
                }
                if (doneBetween && k == 2) st.NoteEnd("take:c", 0, "", t, P);
            }
            return st.Decide(new List<MaintRow> { Row(MaintRole.UnusedTake, "take:d") }, Facts(now: t, stepKey: "m:turn"), P);
        }
        var pTurnBlock = InTurn(false); var pTurnDone = InTurn(true);

        int retry1 = rg.NoteUnconfirmedRetry(501, 53);
        int retry1Dup = rg.NoteUnconfirmedRetry(501, 53);
        int retry2 = rg.NoteUnconfirmedRetry(502, 53);
        Program.Check(pw1.Kind == MaintPickKind.StandRetry && pw1.RetrySeconds == 0.5f
            && pw2.Kind == MaintPickKind.StandRetry
            && pw3.Kind == MaintPickKind.Block && pw3.BlockedKind == StepWhy.Stalled
            && prw1.Kind == MaintPickKind.Action && prw1.Rule == "M-진행중계속"
            && prw2.Kind == MaintPickKind.Block && prw2.Rule == "M-게시처리초과" && prw2.BlockedKind == StepWhy.Stalled
            && pRepBlock.Kind == MaintPickKind.Block && pRepBlock.Rule == "M-같은키반복막힘" && pRepBlock.BlockedKind == StepWhy.Stalled
            && pTurnBlock.Rule == "M-같은키반복막힘" && pTurnDone.Kind == MaintPickKind.Action
            && retry1 == 1 && retry1Dup == 1 && retry2 == 2 && P.MaxNoConfirmRetries == 2,
            "MS-9: posted wait blocks after 15s even with running skill, same-key discards and rows failing in turn hit the stall cap, and unconfirmed retries count once per runId");
    }

    static void TestStationSelectionAndCanAct()
    {
        // Bare where + 2 stations: A closer without route, B farther with cached route -> picks B, DirectNamed == false.
        var opts = new List<MaintStationOption>
        {
            new MaintStationOption { Where = "station:SalvageAndRepairStation@5,0", X = 5, Y = 0, InView = false, CanActNow = false, HasCachedRoute = false, RouteSteps = -1, Dist = 5f },
            new MaintStationOption { Where = "station:SalvageAndRepairStation@20,0", X = 20, Y = 0, InView = false, CanActNow = false, HasCachedRoute = true, RouteSteps = 12, Dist = 20f },
        };
        int picked = AIMaintenanceScript.ChooseMaintenanceStation(opts, "station:SalvageAndRepairStation", "", out bool directNamed, out bool hasAlt);
        Program.Check(picked == 1 && !directNamed && !hasAlt,
            $"MS-10: bare where + 2 stations (A nearer no-route, B cached route) picks B with DirectNamed=false (picked={picked}, direct={directNamed})");

        // Non-explicit pinned station switches when an alternative has a higher reachability tier, stays when in the same tier,
        // and falls back on exhaustion; explicit @x,y always stays pinned; ReplanPending with 0 candidates waits.
        int switchToHigherTier = AIMaintenanceScript.ChooseMaintenanceStation(opts, "", "station:SalvageAndRepairStation@5,0", out _, out _);
        var sameTierOpts = new List<MaintStationOption>
        {
            new MaintStationOption { Where = "station:SalvageAndRepairStation@5,0", X = 5, Y = 0, InView = false, CanActNow = false, HasCachedRoute = true, RouteSteps = 8, Dist = 5f },
            new MaintStationOption { Where = "station:SalvageAndRepairStation@20,0", X = 20, Y = 0, InView = false, CanActNow = false, HasCachedRoute = true, RouteSteps = 12, Dist = 20f },
        };
        int sameTierKeep = AIMaintenanceScript.ChooseMaintenanceStation(sameTierOpts, "", "station:SalvageAndRepairStation@20,0", out _, out bool sameTierAlt);
        var optsExhausted = new List<MaintStationOption>(sameTierOpts);
        var bEx = optsExhausted[1]; bEx.Exhausted = true; optsExhausted[1] = bEx;
        int afterExhaust = AIMaintenanceScript.ChooseMaintenanceStation(optsExhausted, "", "station:SalvageAndRepairStation@20,0", out _, out _);
        var stReplan = new MaintenanceScriptState(11);
        var fReplan = Facts(now: 1f, mode: "repair", stepKey: "m:replan");
        fReplan.ReplanPending = true;
        var pReplan = stReplan.Decide(new List<MaintRow>(), fReplan, P);
        Program.Check(switchToHigherTier == 1 && sameTierKeep == 1 && sameTierAlt && afterExhaust == 0
            && pReplan.Kind == MaintPickKind.StandRetry && pReplan.Rule == "M-재계획대기",
            $"MS-11: PinnedWhere switches when an alternative is in a higher tier ({switchToHigherTier}), sticks within the same tier ({sameTierKeep}), falls back on exhaustion ({afterExhaust}), and waits on ReplanPending ({pReplan.Rule})");

        // Direct named (@x,y) never substitutes another station.
        int directHit = AIMaintenanceScript.ChooseMaintenanceStation(opts, "station:SalvageAndRepairStation@5,0", "", out bool dnHit, out _);
        int directMiss = AIMaintenanceScript.ChooseMaintenanceStation(opts, "station:SalvageAndRepairStation@99,99", "", out bool dnMiss, out _);
        Program.Check(directHit == 0 && dnHit && directMiss == -1 && dnMiss,
            "MS-12: direct @x,y where picks only exact coordinate and never substitutes");

        // Behind-wall in-view station without walk-only route -> CanActAtVisible == false (no false handback).
        Program.Check(
            !AIMaintenanceScript.CanActAtVisible(distToStation: 6f, stationRange: 2.5f, hasWalkOnlyRoute: false)
            && AIMaintenanceScript.CanActAtVisible(distToStation: 2.0f, stationRange: 2.5f, hasWalkOnlyRoute: false)
            && AIMaintenanceScript.CanActAtVisible(distToStation: 6f, stationRange: 2.5f, hasWalkOnlyRoute: true),
            "MS-13: visible station behind wall with no walk-only route reports CanActNow=false");
    }

    static void TestDecisionOrderAndInFlightGuard()
    {
        // In-flight maintenance / ScrapFetch skill keeps continue during heartbeat even when UpgradePendingHold or BlockedNow is set.
        var st = new MaintenanceScriptState(3);
        var rows = new List<MaintRow>
        {
            new MaintRow { Kind = "continue", Key = "maintain:upgrade:1", ExKey = "maintain:upgrade:1" },
            Row(MaintRole.Upgrade, "maintain:upgrade:2"),
        };
        var f = Facts(now: 5f, mode: "upgrade", stepKey: "m:run");
        f.Running = true;
        f.RunningKey = "maintain:upgrade:1";
        f.RunningMaintWork = true;
        f.UpgradePendingHold = true;
        f.BlockedNow = true;
        f.BlockedKind = StepWhy.Stalled;
        var pCont = st.Decide(rows, f, P);
        Program.Check(pCont.Kind == MaintPickKind.Action && pCont.Index == 0 && pCont.Rule == "M-진행중계속",
            $"MS-14: running maintenance/ScrapFetch skill keeps continue on heartbeat without blocking (kind={pCont.Kind}, rule={pCont.Rule})");

        // Unrecovered upgrade pending when NOT running -> immediate Block(StepWhy.Stalled).
        var stHold = new MaintenanceScriptState(4);
        var fHold = Facts(now: 1f, mode: "upgrade", stepKey: "m:hold");
        fHold.UpgradePendingHold = true;
        fHold.UpgradePendingItem = "IronPick";
        var pHold = stHold.Decide(new List<MaintRow>(), fHold, P);
        Program.Check(pHold.Kind == MaintPickKind.Block && pHold.BlockedKind == StepWhy.Stalled
            && pHold.RelatedItems != null && pHold.RelatedItems.Contains("IronPick"),
            "MS-15: unrecovered upgrade pending immediately blocks with StepWhy.Stalled");

        // Priority order: Recover > Repair > ScrapFetch > StationWalk.
        var stPri = new MaintenanceScriptState(5);
        var rAll = new List<MaintRow>
        {
            Row(MaintRole.StationWalk, "dig:10,10", kind: "dig", dist: 1f),
            Row(MaintRole.ScrapFetch, "inventory:errand_take:1,1", kind: "inventory", dist: 1f),
            Row(MaintRole.Repair, "maintain:repair:1", kind: "maintain", dist: 2f),
            Row(MaintRole.Recover, "maintain:recover:1", kind: "maintain", dist: 3f),
        };
        var p1 = stPri.Decide(rAll, Facts(1f, "repair", "m:pri"), P);
        rAll.RemoveAt(3);
        var p2 = stPri.Decide(rAll, Facts(2f, "repair", "m:pri"), P);
        rAll.RemoveAt(2);
        var p3 = stPri.Decide(rAll, Facts(3f, "repair", "m:pri"), P);
        rAll.RemoveAt(1);
        var p4 = stPri.Decide(rAll, Facts(4f, "repair", "m:pri"), P);
        Program.Check(p1.Rule == "M-회수" && p2.Rule == "M-수리" && p3.Rule == "M-폐품꺼내기" && p4.Rule == "M-시설이동",
            $"MS-16: candidate priority order Recover > Repair > ScrapFetch > StationWalk ({p1.Rule}, {p2.Rule}, {p3.Rule}, {p4.Rule})");
    }

    static void TestWiringAstPins()
    {
        var ss = RoslynRules.Parse("AIBrain.StepScript.cs");
        var areaInits = ss.DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
            .Where(o => o.Initializer != null && RoslynRules.HasAssignmentTo(o.Initializer, "Name"))
            .ToList();
        var maintArea = areaInits.FirstOrDefault(o => RoslynRules.HasStringLiteral(o, "maintenance", substring: false));
        bool areaHooks = maintArea != null
            && RoslynRules.HasAssignmentTo(maintArea, "InCharge")
            && RoslynRules.HasIdentifier(maintArea, "MaintenanceScriptPickSafe")
            && RoslynRules.HasIdentifier(maintArea, "MaintenanceScriptApply")
            && RoslynRules.HasIdentifier(maintArea, "MaintenanceScriptFrame")
            && RoslynRules.HasIdentifier(maintArea, "MaintenanceScriptEnded")
            && RoslynRules.HasIdentifier(maintArea, "MaintenanceScriptLoad")
            && RoslynRules.HasAssignmentTo(maintArea, "DropPick")
            && RoslynRules.HasAssignmentTo(maintArea, "Heartbeat")
            && RoslynRules.HasIdentifier(maintArea, "MaintenanceScriptHeartbeatSeconds")
            && RoslynRules.HasIdentifier(maintArea, "MaintenanceScriptInCharge")
            && RoslynRules.HasAssignmentTo(maintArea, "KeepGoalDirect")
            && RoslynRules.HasAssignmentTo(maintArea, "SuppressAfterBuildCheck")
            && RoslynRules.HasAssignmentTo(maintArea, "HasPendingPick")
            && RoslynRules.HasIdentifier(maintArea, "_mtsRuns");
        Program.Check(areaHooks, "MS-17: StepArea('maintenance') wires all required hooks in AIBrain.StepScript.cs");

        string maintBrain = ReadS("AIBrain.MaintenanceScript.cs");
        string destApproach = ReadS("AIBrain.DestApproach.cs");
        var mbTree = CSharpSyntaxTree.ParseText(maintBrain).GetRoot();
        var pickSafe = mbTree.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.ValueText == "MaintenanceScriptPickSafe");
        int returnFalseCount = pickSafe == null ? -1 : pickSafe.DescendantNodes().OfType<ReturnStatementSyntax>()
            .Count(r => r.Expression is LiteralExpressionSyntax lit && lit.Kind() == SyntaxKind.FalseLiteralExpression);
        var regExtra = mbTree.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.ValueText == "RegisterExtraDestApproachAreas");
        bool regExtraCallsMaint = regExtra?.Body != null && regExtra.Body.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Any(inv => inv.Expression is IdentifierNameSyntax id && id.Identifier.ValueText == "RegisterMaintenanceDestApproachArea");
        bool destRegPin = regExtra != null
            && regExtraCallsMaint
            && maintBrain.Contains("Id = \"maintenance\"")
            && maintBrain.Contains("Probe = MaintenanceDestApproachProbe")
            && maintBrain.Contains("OnHandback = MaintenanceDestApproachOnHandback")
            && maintBrain.Contains("OnBlocked = MaintenanceScriptBlockFromApproach")
            && !destApproach.Contains("RegisterMaintenanceDestApproachArea");
        Program.Check(pickSafe != null && returnFalseCount == 0 && destRegPin,
            $"MS-18: MaintenanceScriptPickSafe has 0 return-false ({returnFalseCount}) and registers 'maintenance' via RegisterExtraDestApproachAreas ({destRegPin})");

        string goalFeatures = ReadS("AIGoalFeatures.cs");
        string maintReport = ReadS("AIMaintenance.Report.cs");
        string goals = ReadS("AIGoals.cs");
        string maintSrc = ReadS("AIMaintenance.cs");
        string salvSrc = ReadS("AIMaintenance.Salvage.cs");
        bool guardsAndHooks = !goalFeatures.Contains("AIMaintenance.ExactCandidate(") && !goalFeatures.Contains("MaintenanceScriptOwnsCandidates")
            && maintReport.Contains("if (use == AIMaintenanceRules.LastRecheck && !AIBrain.MaintenanceScriptOwnsCandidates)")
            && goals.Contains("if (MaintenanceStepRules.It.Owns(k)) return \"정비 규칙으로\";")
            && goals.Contains("AIBrain.MaintenanceScriptOnGoalEnded(")
            && goals.Contains("if (g.kind == GoalKind.Maintenance) AIMaintenance.OnGoalSet(server, player, g, pins);")
            && maintSrc.Contains("AIApproach.FirstCached(world, player, stands, out _, out _, walkOnly: true)")
            && maintSrc.Contains("AIInventoryMenu.TakeStock(world, player, m, cost.Item")
            && maintSrc.Contains("box.BlockedKind = scrapBlock?.Kind ?? StepWhy.MaterialShort;")
            && maintSrc.Contains("box.MoveBlocked = scrapBlock?.MoveBlocked == true;")
            && maintBrain.Contains("AIBase.ErrandFailedFor(Goal)") && maintBrain.Contains("ChestBlock.FromErrand(")
            && maintSrc.Contains("AIBrain.LastScrapFailure(out triedItem)") && maintSrc.Contains("scrapBlock = AIRepairFacts.AfterTried(scrapBlock, tried);")
            && maintSrc.Contains("FindAt(world, facility, tile, includeDisabled: true) == Entity.Null")
            && maintSrc.Contains("EntityDestroyedCD")
            && salvSrc.Contains("AIMaintenanceRules.WhereMatches(g.where, p.Request.Where)")
            && salvSrc.Contains("salvgone:{AIAgent.Cur?.Id}:");
        var wtable = AIWFields.Parse();
        bool wfieldsOk = wtable.TryGetValue("AIMaintenance.State.RepairGoal", out var rgLine) && rgLine.Kind == AIWFields.S;
        Program.Check(guardsAndHooks && wfieldsOk,
            $"MS-19: OwnsCandidates guards, AIGoals hooks, walkOnly CanActAtVisibleStation, ScrapFetch/board-view/salvage-where guards, and AIWFields RepairGoal wired (guards={guardsAndHooks}, wfields={wfieldsOk})");
    }

    static void TestBatchContractAndScrapChecks()
    {
        // MS-20: Roslyn AST pin — AIPlanner's SetGoalFrom and CheckGoal take the PlanStep itself (no field such as Slots or All can be
        // left out at a call site), and every call names the count beside the step it hands over: what is left of the step
        // (GoalCount) where a plan step starts, the step's own Count everywhere else.
        string scriptsDir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var plannerFiles = Directory.GetFiles(scriptsDir, "AIPlanner*.cs");
        var stepStarts = new HashSet<string> { "PreparePlannedStep", "StartNextStep", "StartMovedStep", "StartCurrentStep" };
        int setGoalFromCalls = 0, checkGoalCalls = 0, restCalls = 0;
        var badCalls = new List<string>();
        foreach (var file in plannerFiles)
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();
            foreach (var inv in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                // AIPlanner's own two only: unqualified calls (AIInventory.CheckGoal and the like are other functions)
                string callee = inv.Expression is IdentifierNameSyntax id ? id.Identifier.ValueText : "";
                if (callee != "SetGoalFrom" && callee != "CheckGoal") continue;
                bool setGoal = callee == "SetGoalFrom";
                if (setGoal) setGoalFromCalls++; else checkGoalCalls++;
                string at = Path.GetFileName(file) + ":" + (inv.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
                var args = inv.ArgumentList.Arguments;
                if (args.Count != (setGoal ? 5 : 4)) { badCalls.Add(at + "(args)"); continue; }
                string step = RoslynRules.Compact(args[2].Expression), count = RoslynRules.Compact(args[3].Expression);
                bool rest = count == step + ".GoalCount";
                if (!rest && count != step + ".Count") { badCalls.Add(at + "(count " + count + ")"); continue; }
                if (rest) restCalls++;
                string method = inv.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText ?? "";
                if (rest != stepStarts.Contains(method)) badCalls.Add(at + "(" + method + " passes " + count + ")");
            }
        }
        var plannerRoot = RoslynRules.Parse("AIPlanner.cs");
        string ParamTypes(string name) => string.Join(",", RoslynRules.FindMethod(plannerRoot, name, "AIPlanner").ParameterList.Parameters.Select(p => p.Type.ToString()));
        string setGoalFromSig = ParamTypes("SetGoalFrom"), checkGoalSig = ParamTypes("CheckGoal");
        Program.Check(setGoalFromCalls == 5 && checkGoalCalls == 7 && restCalls == 4 && badCalls.Count == 0
            && setGoalFromSig == "World,Entity,PlanStep,int,string" && checkGoalSig == "World,Entity,PlanStep,int",
            $"MS-20: AIPlanner*.cs SetGoalFrom (5) and CheckGoal (7) call sites hand over the whole PlanStep with its Count, or its GoalCount at the 4 step starts (SetGoalFrom={setGoalFromCalls}, CheckGoal={checkGoalCalls}, rest={restCalls}, bad=[{string.Join(",", badCalls)}], sig={setGoalFromSig}|{checkGoalSig})");

        // MS-21: SameRepairSlots order sensitivity ([4,51] != [51,4]) and AIGoals.SameAim AST pin.
        Program.Check(
            AIMaintenanceScript.SameRepairSlots(null, null)
            && AIMaintenanceScript.SameRepairSlots(null, new int[0])
            && AIMaintenanceScript.SameRepairSlots(new[] { 4, 51 }, new[] { 4, 51 })
            && !AIMaintenanceScript.SameRepairSlots(new[] { 4, 51 }, new[] { 51, 4 })
            && !AIMaintenanceScript.SameRepairSlots(new[] { 4 }, new[] { 4, 51 }),
            "MS-21a: SameRepairSlots compares length and exact order ([4,51] != [51,4])");
        var goalsRoot = CSharpSyntaxTree.ParseText(ReadS("AIGoals.cs")).GetRoot();
        var sameAim = goalsRoot.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.ValueText == "SameAim");
        string sameAimText = sameAim != null ? sameAim.ToString() : "";
        Program.Check(sameAimText.Contains("a.all == b.all") && sameAimText.Contains("AIMaintenanceScript.SameRepairSlots(a.slots, b.slots)"),
            "MS-21b: AIGoals.SameAim compares both all and ordered slots");

        // MS-22: PlanStep.CopyOf deep-copy / Text byte immutability & BridgeJson v5 optional keys.
        var singleStep = new PlanStep("maintain", "IronPick", 1, "station:SalvageAndRepairStation@1,2", -1, 4, "repair");
        Program.Check(singleStep.Text == "maintain IronPick 1 station:SalvageAndRepairStation@1,2 slot=4 mode=repair",
            $"MS-22a: single maintain PlanStep.Text is byte-identical ({singleStep.Text})");
        var srcSlots = new[] { 4, 51 };
        var batchStep = new PlanStep("maintain", null, -1, null, -1, -1, "repair")
        {
            Slots = srcSlots, All = false, SlotsInvalid = false, AllInvalid = false, AllGiven = true, CountGiven = false,
        };
        var copyStep = PlanStep.CopyOf(batchStep);
        srcSlots[0] = 99;
        var allStep = new PlanStep("maintain", "IronPick", -1, null, -1, -1, "repair") { All = true, AllGiven = true };
        var invStep = new PlanStep("maintain", null, -1, null, -1, -1, "repair") { SlotsInvalid = true, AllInvalid = true };
        Program.Check(copyStep.Slots != null && copyStep.Slots.SequenceEqual(new[] { 4, 51 })
            && copyStep.AllGiven && !copyStep.All && !copyStep.CountGiven
            && copyStep.Text.Contains(" slots=4,51") && !copyStep.Text.Contains("all=true")
            && allStep.Text.Contains(" all=true")
            && !invStep.Text.Contains("Invalid"),
            "MS-22b: PlanStep.CopyOf deep-copies Slots and Text appends slots/all without invalid markers");

        var singleGoal = new GoalFacts
        {
            Real = true, Do = "maintain", Item = "IronPick", Count = 1, Mode = "repair", Slot = 4,
        };
        string singleJson = AIReportGoal.BridgeJson(singleGoal, s => s,
            AIReportFourZone.Render(new FourZoneInput { Goal = singleGoal, Esc = s => s }).Exposure);
        var batchGoal = new GoalFacts
        {
            Real = true, Do = "maintain", Item = "", Count = 1, Mode = "repair", Slot = -1,
            Slots = new[] { 4, 51 }, All = true, RepairSlots = new[] { 51 },
            LastEnd = new StepResult { GoalDo = "maintain", TimelineSeq = 1, Ended = new EndedGoal { Do = "maintain", Mode = "repair", Slot = -1, Slots = new[] { 4, 51 }, All = true } },
            Steps = new List<SideStep> { new SideStep { Do = "maintain", Mode = "repair", Slot = -1, Slots = new[] { 9, 10 }, All = false, At = "next" } },
        };
        string batchJson = AIReportGoal.BridgeJson(batchGoal, s => s,
            AIReportFourZone.Render(new FourZoneInput { Goal = batchGoal, Esc = s => s }).Exposure);
        Program.Check(!singleJson.Contains("\"slots\"") && !singleJson.Contains("\"all\"") && !singleJson.Contains("\"repair_slots\"")
            && batchJson.Contains("\"slots\":[4,51]") && batchJson.Contains("\"all\":true") && batchJson.Contains("\"repair_slots\":[51]")
            && batchJson.Contains("\"slots\":[9,10]"),
            "MS-22c: AIReportGoal.BridgeJson omits optional keys on single repair and emits slots/all/repair_slots on batch repair");

        // MS-23: Combined queue ScrapFetch math and top-priority shortfall immediate stop.
        AIRepairFacts.BatchScrapNeed(new[] { 4, 4 }, bagScrap: 3, out int firstNeed, out int totalNeed, out int firstShort, out int totalShort);
        var chestsEnough = new List<AIRepairFacts.ScrapChest>
        {
            new AIRepairFacts.ScrapChest { Key = "chest:1,1", X = 1, Y = 1, Seen = 6, May = 6 },
        };
        var planEnough = AIRepairFacts.PlanScrap(chestsEnough, totalShort, 0, 0, 0, 0);
        AIRepairFacts.BatchScrapNeed(new[] { 5, 2 }, bagScrap: 1, out int f2, out int t2, out int fs2, out int ts2);
        var chestsShortFirst = new List<AIRepairFacts.ScrapChest>
        {
            new AIRepairFacts.ScrapChest { Key = "chest:1,1", X = 1, Y = 1, Seen = 3, May = 3 },
        };
        var planShortFirst = AIRepairFacts.PlanScrap(chestsShortFirst, ts2, 0, 0, 0, 0);
        string maintSrc = ReadS("AIMaintenance.cs");
        Program.Check(firstNeed == 4 && totalNeed == 8 && firstShort == 1 && totalShort == 5
            && planEnough.Take == 5 && planEnough.Still == 0
            && f2 == 5 && t2 == 7 && fs2 == 4 && ts2 == 6
            && planShortFirst.Total == 3 && planShortFirst.Total < fs2
            && AIRepairFacts.ScrapBlock(planShortFirst, chestsShortFirst, fs2, false, new ChestBlocks(), 100).Words.Contains("1개 모자람")
            && maintSrc.Contains("AIRepairFacts.BatchScrapNeed(")
            && maintSrc.Contains("var cannot = plans.FindAll(p => p.Plan.Total < p.First);"),
            "MS-23: BatchScrapNeed computes combined shortfall (4+4 with bag 3 -> 5) and stops immediately when chests cannot cover 1st-priority shortfall");

        // MS-24: Real GoalRepairState + InitRepairQueue + AdvanceRepairQueue(Probe count=false vs Load count=true) + FormatRepairDoneNote flows.
        // Case A: [readFail(4), normal(51)] preserves slot 4 via PendingRead, Probe does not bump ReadFailCount, Load bumps 1 per reread.
        // Branch A1: repeated read failure reaches cap and blocks with StepWhy.Stalled without skipping to slot 51.
        var rgFail = new GoalRepairState { GoalRev = 40, IsBatch = true };
        var probesA = new Dictionary<int, RepairSlotProbe>
        {
            [4] = new RepairSlotProbe { ReadFailed = true },
            [51] = new RepairSlotProbe { Eligible = true, ItemId = "CopperSword", Variation = 3, AuxDataIndex = 22 },
        };
        AIMaintenanceScript.InitRepairQueue(rgFail, new[] { 4, 51 }, false, -1, "", sl => probesA[sl], () => (new List<MaintSlotRank>(), false));
        bool initPreserved = rgFail.Queue.Count == 2 && rgFail.Queue[0].Slot == 4 && rgFail.Queue[0].PendingRead
            && rgFail.Queue[1].Slot == 51 && rgFail.ReadFailed && rgFail.ReadFailCount == 1;
        // Probe (countReadFailure: false) must NOT increment ReadFailCount.
        bool probeA = AIMaintenanceScript.AdvanceRepairQueue(rgFail, new[] { 4, 51 }, false, -1, "", false, sl => probesA[sl], () => (new List<MaintSlotRank>(), false), P.MaxNoConfirmRetries,
            out _, out bool rfProbe, out int rfProbeCount, out _, out _, out _, out _);
        // Load #1 (countReadFailure: true) -> count 2 -> StandRetry.
        bool loadA1 = AIMaintenanceScript.AdvanceRepairQueue(rgFail, new[] { 4, 51 }, false, -1, "", true, sl => probesA[sl], () => (new List<MaintSlotRank>(), false), P.MaxNoConfirmRetries,
            out _, out bool rfLoad1, out int rfLoad1Count, out _, out _, out _, out _);
        var stRead = new MaintenanceScriptState(6);
        var fRead2 = Facts(now: 1f, mode: "repair", stepKey: "m:read"); fRead2.ReadFailed = rfLoad1; fRead2.ReadFailCount = rfLoad1Count;
        var pRead2 = stRead.Decide(new List<MaintRow>(), fRead2, P);
        // Load #2 (countReadFailure: true) -> count 3 -> Block(StepWhy.Stalled).
        bool loadA2 = AIMaintenanceScript.AdvanceRepairQueue(rgFail, new[] { 4, 51 }, false, -1, "", true, sl => probesA[sl], () => (new List<MaintSlotRank>(), false), P.MaxNoConfirmRetries,
            out _, out bool rfLoad2, out int rfLoad2Count, out _, out _, out _, out _);
        var fRead3 = Facts(now: 3f, mode: "repair", stepKey: "m:read"); fRead3.ReadFailed = rfLoad2; fRead3.ReadFailCount = rfLoad2Count;
        var pRead3 = stRead.Decide(new List<MaintRow>(), fRead3, P);

        // Branch A2: slot 4 recovers on reread -> resolves pin and completes both slots.
        var rgRecover = new GoalRepairState { GoalRev = 41, IsBatch = true };
        AIMaintenanceScript.InitRepairQueue(rgRecover, new[] { 4, 51 }, false, -1, "", sl => probesA[sl], () => (new List<MaintSlotRank>(), false));
        probesA[4] = new RepairSlotProbe { Eligible = true, ItemId = "IronPick", Variation = 5, AuxDataIndex = 11 };
        bool recOk = AIMaintenanceScript.AdvanceRepairQueue(rgRecover, new[] { 4, 51 }, false, -1, "", true, sl => probesA[sl], () => (new List<MaintSlotRank>(), false), P.MaxNoConfirmRetries,
            out _, out bool rfRec, out _, out _, out _, out _, out _);
        bool pinResolved = recOk && !rfRec && !rgRecover.CurrentPin.PendingRead && rgRecover.CurrentPin.Slot == 4 && rgRecover.CurrentPin.ItemId == "IronPick";
        rgRecover.RecordConfirmed(601, 41, true, 4, "IronPick");
        rgRecover.RecordConfirmed(602, 41, true, 51, "CopperSword");

        // Case B: [fullAtStart(4), fullMidRun(51)] -> AllSkippedFull == true -> Block(StepWhy.NothingToDo).
        var rgMixedFull = new GoalRepairState { GoalRev = 42, IsBatch = true };
        var probesB = new Dictionary<int, RepairSlotProbe>
        {
            [4] = new RepairSlotProbe { AlreadyFull = true, ItemId = "IronPick", Variation = 5, AuxDataIndex = 11 },
            [51] = new RepairSlotProbe { Eligible = true, ItemId = "CopperSword", Variation = 3, AuxDataIndex = 22 },
        };
        AIMaintenanceScript.InitRepairQueue(rgMixedFull, new[] { 4, 51 }, false, -1, "", sl => probesB[sl], () => (new List<MaintSlotRank>(), false));
        probesB[51] = new RepairSlotProbe { AlreadyFull = true, ItemId = "CopperSword", Variation = 3, AuxDataIndex = 22 };
        bool mixedFullAdvance = AIMaintenanceScript.AdvanceRepairQueue(rgMixedFull, new[] { 4, 51 }, false, -1, "", true, sl => probesB[sl], () => (new List<MaintSlotRank>(), false), P.MaxNoConfirmRetries,
            out bool allFullOut, out _, out _, out _, out _, out _, out _);
        var fFull = Facts(now: 4f, mode: "repair", stepKey: "m:full2"); fFull.AllSkippedFull = allFullOut;
        var pFull2 = stRead.Decide(new List<MaintRow>(), fFull, P);

        // Case C: [repaired(51), fullAtStart(4)] -> IsCompleted == true and GoalDone note includes skipped slot and reason.
        var rgPartFull = new GoalRepairState { GoalRev = 43, IsBatch = true };
        var probesC = new Dictionary<int, RepairSlotProbe>
        {
            [4] = new RepairSlotProbe { AlreadyFull = true, ItemId = "IronPick", Variation = 5, AuxDataIndex = 11 },
            [51] = new RepairSlotProbe { Eligible = true, ItemId = "CopperSword", Variation = 3, AuxDataIndex = 22 },
        };
        AIMaintenanceScript.InitRepairQueue(rgPartFull, new[] { 4, 51 }, false, -1, "", sl => probesC[sl], () => (new List<MaintSlotRank>(), false));
        bool partAdvance = AIMaintenanceScript.AdvanceRepairQueue(rgPartFull, new[] { 4, 51 }, false, -1, "", true, sl => probesC[sl], () => (new List<MaintSlotRank>(), false), P.MaxNoConfirmRetries,
            out _, out _, out _, out _, out _, out _, out _);
        bool atSlot51 = partAdvance && rgPartFull.CurrentPin.Slot == 51 && rgPartFull.SkippedFull.Count == 1;
        rgPartFull.RecordConfirmed(603, 43, true, 51, "CopperSword");
        string doneNote = AIMaintenanceScript.FormatRepairDoneNote(rgPartFull, "장비 정비: 자기 pending 없음");
        bool doneNoteOk = rgPartFull.IsCompleted
            && doneNote.Contains("1개 수리 완료(슬롯 51 CopperSword)")
            && doneNote.Contains("이미 최대 내구도 건너뜀(슬롯 4 IronPick)");

        // Case D: all=true empty queue with initial read failure refreshes on reread when DB recovers.
        var rgAllRefresh = new GoalRepairState { GoalRev = 44, IsBatch = true };
        bool dbReady = false;
        (List<MaintSlotRank> ranks, bool readFailed) CollectMock() => dbReady
            ? (new List<MaintSlotRank> { new MaintSlotRank { Slot = 7, ItemId = "IronHelm", Level = 10, Rarity = 2, Amount = 20, MaxDurability = 100 } }, false)
            : (new List<MaintSlotRank>(), true);
        AIMaintenanceScript.InitRepairQueue(rgAllRefresh, null, true, -1, "", _ => new RepairSlotProbe { Eligible = true, ItemId = "IronHelm" }, CollectMock);
        bool refreshFlag = rgAllRefresh.NeedsQueueRefresh && rgAllRefresh.ReadFailCount == 1;
        dbReady = true;
        bool refreshedOk = AIMaintenanceScript.AdvanceRepairQueue(rgAllRefresh, null, true, -1, "", true, _ => new RepairSlotProbe { Eligible = true, ItemId = "IronHelm" }, CollectMock, P.MaxNoConfirmRetries,
            out _, out bool rfAfterRefresh, out _, out _, out _, out _, out _)
            && !rfAfterRefresh && !rgAllRefresh.NeedsQueueRefresh && rgAllRefresh.Queue.Count == 1 && rgAllRefresh.CurrentPin.Slot == 7;

        Program.Check(initPreserved && !probeA && rfProbe && rfProbeCount == 1
            && !loadA1 && rfLoad1 && rfLoad1Count == 2 && pRead2.Kind == MaintPickKind.StandRetry
            && !loadA2 && rfLoad2 && rfLoad2Count == 3 && pRead3.Kind == MaintPickKind.Block && pRead3.BlockedKind == StepWhy.Stalled
            && pinResolved && rgRecover.IsCompleted
            && !mixedFullAdvance && allFullOut && rgMixedFull.AllSkippedFull && pFull2.Kind == MaintPickKind.Block && pFull2.BlockedKind == StepWhy.NothingToDo
            && atSlot51 && doneNoteOk
            && refreshFlag && refreshedOk
            && maintSrc.Contains("countReadFailure: false") && maintSrc.Contains("countReadFailure: true")
            && maintSrc.Contains("MaintenanceDoneKind.BatchRepairDone")
            && maintSrc.Contains("MaintenanceDoneKind.SingleRepairDone"),
            "MS-24: repair queue preserves PendingRead/FullAtStart slots, counts 1 failure per Load reread (0 on Probe), resolves mixed full to NothingToDo, and reports skipped full slots on GoalDone");
    }

    static void TestScrapFailures()
    {
        var stock = new AIRepairFacts.ScrapChest { X = 1, Y = 2, Seen = 8, May = 8, OpenedUnix = 90 };
        var empty = new AIRepairFacts.ScrapChest { X = 3, Y = 4, Seen = 0, Live = true };
        var unknown = new AIRepairFacts.ScrapChest { X = 5, Y = 6, Seen = -1 };
        ChestBlock Block(int cap, bool routeLimited, params AIRepairFacts.ScrapChest[] chests)
        {
            var plan = AIRepairFacts.PlanScrap(chests, 3, 0, 0, 0, 0, cap);
            return AIRepairFacts.ScrapBlock(plan, chests, 3, routeLimited, new ChestBlocks(), 100);
        }
        var zero = Block(0, false, empty);
        var unknownStock = Block(0, false, empty, unknown);
        var share = Block(2, false, stock);
        stock.NoWay = true;
        var way = Block(0, true, stock);
        Program.Check(zero.Kind == StepWhy.MaterialShort && zero.Words.Contains("3개 모자람")
            && AIReportGear.ShortageHint("repair", true, zero).Contains("분해")
            && unknownStock.Kind == StepWhy.ChestUnknown && !unknownStock.Words.Contains("모자람")
            && Block(0, false).Kind == StepWhy.ChestUnknown
            && share.Kind == StepWhy.ShareShort && share.Words.Contains("8개") && share.Words.Contains("2개")
            && way.Kind == StepWhy.ChestNoWay && way.MoveBlocked && way.Words.Contains("(1,2)") && !way.Words.Contains("내 몫 8개"),
            "MS-Scrap: distinguish actual shortage, unknown, share cap and route discount");

        stock.NoWay = false;
        var full = new ChestBlock(StepWhy.BagNoRoom, "받을 칸 없음");
        foreach (int request in new[] { 3, 12 })
        {
            var plan = AIRepairFacts.PlanScrap(new[] { stock }, request, 0, 0, 0, 0, 8);
            var refused = new ChestBlocks();
            plan.Order[0].Note(refused, full);
            var result = AIRepairFacts.ScrapBlock(plan, new[] { stock }, 3, false, refused, 100);
            Program.Check(plan.Take == Math.Min(8, request) && result.Kind == StepWhy.BagNoRoom
                && result.Words.Contains("8개") && result.Words.Contains("10초 전") && !result.Words.Contains("모자람"),
                "MS-Scrap: single or batch can pay for first item but no room — " + result.Words);
        }
        foreach (var reason in new[] { unknownStock, share, way, full })
        {
            var fact = Facts();
            fact.BlockedKind = reason.Kind;
            fact.BlockedWhy = reason.Words;
            fact.MoveBlocked = reason.MoveBlocked;
            foreach (bool blocked in new[] { true, false })
            {
                fact.BlockedNow = blocked;
                var pick = new MaintenanceScriptState(1).Decide(new List<MaintRow>(), fact, P);
                Program.Check(pick.Kind == MaintPickKind.Block && pick.BlockedKind == reason.Kind
                    && !pick.FacilityAccess && pick.MoveBlocked == (reason == way)
                    && !AIRepairFacts.NeedsMaterials(reason) && AIReportGear.ShortageHint("repair", true, reason) == "",
                    "MS-Scrap: no repair station or salvage advice for " + reason.Kind + " / " + pick.Rule);
            }
        }
    }

    static void TestFacilityAccess()
    {
        const string repairStation = "station:SalvageAndRepairStation@-7,-3";
        const string otherStation = "station:SalvageAndRepairStation@9,9";

        var preMove = Facts(1f, "repair", "fa:pre1");
        preMove.NamedStationWhere = repairStation; preMove.BlockedNow = true; preMove.MoveBlocked = true; preMove.BlockedWhy = "접근 소진";
        var pPreMove = new MaintenanceScriptState(1).Decide(new List<MaintRow>(), preMove, P);
        var preShort = Facts(1f, "repair", "fa:pre2");
        preShort.NamedStationWhere = repairStation; preShort.BlockedNow = true; preShort.MoveBlocked = false; preShort.BlockedKind = StepWhy.MaterialShort; preShort.BlockedWhy = "재료 부족";
        var pPreShort = new MaintenanceScriptState(1).Decide(new List<MaintRow>(), preShort, P);
        var noCandMove = Facts(1f, "repair", "fa:nc1");
        noCandMove.NamedStationWhere = repairStation; noCandMove.MoveBlocked = true; noCandMove.BlockedWhy = "길 없음";
        var pNoCandMove = new MaintenanceScriptState(1).Decide(new List<MaintRow>(), noCandMove, P);
        var noCandOther = Facts(1f, "repair", "fa:nc2");
        noCandOther.NamedStationWhere = repairStation; noCandOther.MoveBlocked = false;
        var pNoCandOther = new MaintenanceScriptState(1).Decide(new List<MaintRow>(), noCandOther, P);
        Program.Check(pPreMove.Kind == MaintPickKind.Block && pPreMove.FacilityAccess
            && pPreShort.Kind == MaintPickKind.Block && !pPreShort.FacilityAccess
            && pNoCandMove.Kind == MaintPickKind.Block && pNoCandMove.FacilityAccess
            && pNoCandOther.Kind == MaintPickKind.Block && !pNoCandOther.FacilityAccess,
            "MS-FA1: MoveBlocked controls FacilityAccess for M-사전막힘 and M-후보없음");

        MaintPick RepeatFail(MaintRole role, string rowWhere, string namedWhere, bool walkFailure)
        {
            var st = new MaintenanceScriptState(2);
            var row = Row(role, "maint:k1", kind: role == MaintRole.StationWalk ? "dig" : "maintain");
            row.StationWhere = rowWhere;
            var rows = new List<MaintRow> { row };
            float t = 1f;
            for (int k = 0; k < P.MaxSameKeyRepeats; k++)
            {
                var f = Facts(t, "repair", "fa:rep"); f.NamedStationWhere = namedWhere;
                var pick = st.Decide(rows, f, P);
                Program.Check(pick.Kind == MaintPickKind.Action, "MS-FA2 setup action " + k);
                st.NoteEnd(row.Key, 1, "fail", t + 0.5f, P, walkFailure: walkFailure);
                t += P.FailExcludeSeconds + 1f;
            }
            var fin = Facts(t, "repair", "fa:rep"); fin.NamedStationWhere = namedWhere;
            if (role == MaintRole.ScrapFetch) fin.ScrapFailure = ChestBlock.FromErrand(ErrandFailKind.WalkBlocked, "상자 경로 막힘");
            return st.Decide(rows, fin, P);
        }
        var repWalk = RepeatFail(MaintRole.Repair, repairStation, repairStation, walkFailure: true);
        var repStationWalk = RepeatFail(MaintRole.StationWalk, repairStation, repairStation, walkFailure: false);
        var repUseFail = RepeatFail(MaintRole.Repair, repairStation, repairStation, walkFailure: false);
        var repWrongStation = RepeatFail(MaintRole.Repair, otherStation, repairStation, walkFailure: true);
        var repScrapFetch = RepeatFail(MaintRole.ScrapFetch, repairStation, repairStation, walkFailure: true);
        Program.Check(repWalk.Rule == "M-같은키반복막힘" && repWalk.FacilityAccess
            && repStationWalk.Rule == "M-같은키반복막힘" && repStationWalk.FacilityAccess
            && repUseFail.Rule == "M-같은키반복막힘" && !repUseFail.FacilityAccess
            && repWrongStation.Rule == "M-같은키반복막힘" && !repWrongStation.FacilityAccess
            && repScrapFetch.Rule == "M-같은키반복막힘" && !repScrapFetch.FacilityAccess
            && repScrapFetch.BlockedKind == StepWhy.ChestNoWay && repScrapFetch.MoveBlocked
            && repScrapFetch.BlockedWhy.Contains("상자 경로 막힘"),
            "MS-FA2: M-같은키반복막힘 sets FacilityAccess only for named station walk failures");

        var stRetryExcl = new MaintenanceScriptState(3);
        var rWalk = Row(MaintRole.Repair, "maint:r1"); rWalk.StationWhere = repairStation;
        var rowsExcl = new List<MaintRow> { rWalk };
        var fStart = Facts(1f, "repair", "fa:excl"); fStart.NamedStationWhere = repairStation;
        stRetryExcl.Decide(rowsExcl, fStart, P);
        stRetryExcl.NoteEnd(rWalk.Key, 1, "walk fail", 1.2f, P, walkFailure: true);
        MaintPick lastExcl = null;
        for (int k = 0; k <= P.MaxStandRetries; k++)
        {
            var fw = Facts(1.3f + k * 0.1f, "repair", "fa:excl"); fw.NamedStationWhere = repairStation;
            lastExcl = stRetryExcl.Decide(rowsExcl, fw, P);
        }
        Program.Check(lastExcl != null && lastExcl.Rule == "M-재시도초과" && lastExcl.FacilityAccess,
            "MS-FA3: M-재시도초과 from M-제외만료대기 after named walk failure sets FacilityAccess = true");

        var stEnemy = new MaintenanceScriptState(4);
        var rEnemy = Row(MaintRole.Repair, "maint:e1", enemyDist: 1f, oneHit: true); rEnemy.StationWhere = repairStation;
        var rNamed = Row(MaintRole.Repair, "maint:n1"); rNamed.StationWhere = repairStation;
        var fn0 = Facts(1f, "repair", "fa:enemy"); fn0.NamedStationWhere = repairStation;
        stEnemy.Decide(new List<MaintRow> { rNamed }, fn0, P);
        stEnemy.NoteEnd(rNamed.Key, 1, "walk fail", 1.1f, P, walkFailure: true);
        MaintPick lastEnemy = null;
        for (int k = 0; k <= P.MaxStandRetries; k++)
        {
            var fe = Facts(1.2f + k * 0.1f, "repair", "fa:enemy"); fe.NamedStationWhere = repairStation;
            lastEnemy = stEnemy.Decide(new List<MaintRow> { rEnemy }, fe, P);
        }
        var stFiltered = new MaintenanceScriptState(5);
        var ff0 = Facts(1f, "repair", "fa:filt"); ff0.NamedStationWhere = repairStation;
        stFiltered.Decide(new List<MaintRow> { rNamed }, ff0, P);
        stFiltered.NoteEnd(rNamed.Key, 1, "walk fail", 1.1f, P, walkFailure: true);
        MaintPick lastFiltered = null;
        for (int k = 0; k <= P.MaxStandRetries; k++)
        {
            var ff = Facts(1.2f + k * 0.1f, "repair", "fa:filt"); ff.NamedStationWhere = repairStation; ff.FilteredAllRows = true;
            lastFiltered = stFiltered.Decide(new List<MaintRow>(), ff, P);
        }
        Program.Check(lastEnemy != null && lastEnemy.Rule == "M-재시도초과" && !lastEnemy.FacilityAccess
            && lastFiltered != null && lastFiltered.Rule == "M-재시도초과" && !lastFiltered.FacilityAccess,
            "MS-FA4: M-적회피대기 and FilteredAllRows M-잠시대기 never set FacilityAccess on M-재시도초과");

        var stDiscard = new MaintenanceScriptState(6);
        var fd0 = Facts(1f, "repair", "fa:disc"); fd0.NamedStationWhere = repairStation;
        stDiscard.Decide(rowsExcl, fd0, P);
        stDiscard.NoteEnd(rWalk.Key, 1, "walk fail", 1.1f, P, walkFailure: true);
        stDiscard.NoteDiscard(rWalk.Key, 1.2f, P);
        stDiscard.ConsecutiveSameKeyFails = P.MaxSameKeyRepeats;
        var pAfterDiscard = stDiscard.Decide(rowsExcl, Facts(1.3f, "repair", "fa:disc"), P);

        var stProg = new MaintenanceScriptState(7);
        var fp0 = Facts(1f, "repair", "fa:prog"); fp0.NamedStationWhere = repairStation;
        stProg.Decide(rowsExcl, fp0, P);
        stProg.NoteEnd(rWalk.Key, 1, "walk fail", 1.1f, P, walkFailure: true);
        var fp1 = Facts(1.2f, "repair", "fa:prog"); fp1.NamedStationWhere = repairStation; fp1.ConfirmedCount = 1;
        stProg.Decide(rowsExcl, fp1, P);
        stProg.ConsecutiveSameKeyFails = P.MaxSameKeyRepeats;
        var fp2 = Facts(1.3f, "repair", "fa:prog"); fp2.ConfirmedCount = 1;
        var pAfterProg = stProg.Decide(rowsExcl, fp2, P);

        var stStepChg = new MaintenanceScriptState(8);
        var fs0 = Facts(1f, "repair", "fa:s1"); fs0.NamedStationWhere = repairStation;
        stStepChg.Decide(rowsExcl, fs0, P);
        stStepChg.NoteEnd(rWalk.Key, 1, "walk fail", 1.1f, P, walkFailure: true);
        var pAfterStep = stStepChg.Decide(rowsExcl, Facts(1.2f, "repair", "fa:s2"), P);

        var fFull = Facts(1f, "repair", "fa:full"); fFull.AllSkippedFull = true;
        var fHold = Facts(1f, "upgrade", "fa:hold"); fHold.UpgradePendingHold = true;
        var fPost = Facts(20f, "repair", "fa:post"); fPost.PostedWaiting = true; fPost.PostedWaitElapsed = P.MaxPostedWaitSeconds + 1f;
        var fUnc = Facts(1f, "repair", "fa:unc"); fUnc.BlockedNow = true; fUnc.UnconfirmedLimitBlocked = true; fUnc.MoveBlocked = true; fUnc.BlockedWhy = "미확인 초과";
        Program.Check(pAfterDiscard.Rule == "M-같은키반복막힘" && !pAfterDiscard.FacilityAccess
            && pAfterProg.Rule == "M-같은키반복막힘" && !pAfterProg.FacilityAccess
            && pAfterStep.Kind != MaintPickKind.Block
            && !new MaintenanceScriptState(9).Decide(new List<MaintRow>(), fFull, P).FacilityAccess
            && !new MaintenanceScriptState(10).Decide(new List<MaintRow>(), fHold, P).FacilityAccess
            && !new MaintenanceScriptState(11).Decide(new List<MaintRow>(), fPost, P).FacilityAccess
            && !new MaintenanceScriptState(12).Decide(new List<MaintRow>(), fUnc, P).FacilityAccess,
            "MS-FA5: NoteDiscard, progress, step change, and non-access blocks keep FacilityAccess false");
    }
}
