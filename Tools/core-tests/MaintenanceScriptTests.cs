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
    }

    static void TestRegistryAndClsOf()
    {
        var rules = AIStepScripts.Rules;
        bool allRealOwned = Enum.GetValues(typeof(GoalKind)).Cast<GoalKind>()
            .Where(k => k != GoalKind.None && k != GoalKind.Free)
            .All(k => AIStepScripts.For(k) != null);
        Program.Check(rules.Count == 5
            && rules[4] == MaintenanceStepRules.It
            && MaintenanceStepRules.It.Area == "maintenance"
            && MaintenanceStepRules.It.Owns(GoalKind.Maintenance)
            && !MaintenanceStepRules.It.Owns(GoalKind.Craft)
            && AIStepScripts.For(GoalKind.Maintenance) == MaintenanceStepRules.It
            && AIStepScripts.For(GoalKind.None) == null
            && allRealOwned,
            "MS-1: MaintenanceStepRules is 5th in AIStepScripts._rules and all real GoalKinds are owned");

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

        int retry1 = rg.NoteUnconfirmedRetry(501, 53);
        int retry1Dup = rg.NoteUnconfirmedRetry(501, 53);
        int retry2 = rg.NoteUnconfirmedRetry(502, 53);
        Program.Check(pw1.Kind == MaintPickKind.StandRetry && pw1.RetrySeconds == 0.5f
            && pw2.Kind == MaintPickKind.StandRetry
            && pw3.Kind == MaintPickKind.Block && pw3.BlockedKind == StepWhy.Stalled
            && prw1.Kind == MaintPickKind.Action && prw1.Rule == "M-진행중계속"
            && prw2.Kind == MaintPickKind.Block && prw2.Rule == "M-게시처리초과" && prw2.BlockedKind == StepWhy.Stalled
            && pRepBlock.Kind == MaintPickKind.Block && pRepBlock.Rule == "M-같은키반복막힘" && pRepBlock.BlockedKind == StepWhy.Stalled
            && retry1 == 1 && retry1Dup == 1 && retry2 == 2 && P.MaxNoConfirmRetries == 2,
            "MS-9: posted wait blocks after 15s even with running skill, same-key discards hit stall cap, and unconfirmed retries count once per runId");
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
            && goals.Contains("if (g.kind == GoalKind.Maintenance) AIMaintenance.OnGoalSet(server, player, g);")
            && maintSrc.Contains("AIApproach.FirstCached(world, player, stands, out _, out _, walkOnly: true)")
            && maintSrc.Contains("still = AIRepairFacts.StillShortWords(firstShortBy, 0);")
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
        // MS-20: Roslyn AST pin ensuring every SetGoalFrom call across AIPlanner*.cs forwards Slots and All.
        string scriptsDir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var plannerFiles = Directory.GetFiles(scriptsDir, "AIPlanner*.cs");
        int setGoalFromCalls = 0;
        var missingForward = new List<string>();
        foreach (var file in plannerFiles)
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();
            foreach (var inv in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                string callee = inv.Expression is IdentifierNameSyntax id ? id.Identifier.ValueText
                    : inv.Expression is MemberAccessExpressionSyntax ma ? ma.Name.Identifier.ValueText : "";
                if (callee != "SetGoalFrom") continue;
                setGoalFromCalls++;
                string argsText = inv.ArgumentList.ToString();
                if (!argsText.Contains(".Slots") || !argsText.Contains(".All"))
                    missingForward.Add(Path.GetFileName(file) + ":" + inv.GetLocation().GetLineSpan().StartLinePosition.Line);
            }
        }
        Program.Check(setGoalFromCalls == 6 && missingForward.Count == 0,
            $"MS-20: all 6 AIPlanner*.cs SetGoalFrom call sites forward Slots and All (calls={setGoalFromCalls}, missing=[{string.Join(",", missingForward)}])");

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

        string singleJson = AIReportGoal.BridgeJson(new GoalFacts
        {
            Real = true, Do = "maintain", Item = "IronPick", Count = 1, Mode = "repair", Slot = 4,
        }, s => s);
        string batchJson = AIReportGoal.BridgeJson(new GoalFacts
        {
            Real = true, Do = "maintain", Item = "", Count = 1, Mode = "repair", Slot = -1,
            Slots = new[] { 4, 51 }, All = true, RepairSlots = new[] { 51 },
            LastEnd = new StepResult { GoalDo = "maintain", Ended = new EndedGoal { Do = "maintain", Mode = "repair", Slot = -1, Slots = new[] { 4, 51 }, All = true } },
            Steps = new List<SideStep> { new SideStep { Do = "maintain", Mode = "repair", Slot = -1, Slots = new[] { 9, 10 }, All = false, At = "next" } },
        }, s => s);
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
            && AIRepairFacts.StillShortWords(fs2, planShortFirst.Total) == "공용 상자에서 꺼낼 수 있는 폐품 조각 3개, 그 뒤에도 1개 모자람"
            && maintSrc.Contains("AIRepairFacts.BatchScrapNeed(")
            && maintSrc.Contains("if (plan.Total < firstShortBy)"),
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
}
