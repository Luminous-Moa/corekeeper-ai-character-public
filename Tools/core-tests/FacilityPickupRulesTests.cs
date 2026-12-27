// FACILITYPICKUP: pure rules and product wiring for selective auto-pickup suppression during base facility recovery.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

public static class FacilityPickupRulesTests
{
    private const string Main = "main", Out = "out1", Chest = "InventoryChest", Anvil = "IronAnvil";

    private static void Check(bool ok, string what) => Program.Check(ok, "FACILITYPICKUP " + what);

    private static string BaseOf(int x, int y) => x < 100 ? Main : Out;

    private static AIPlacedObjects BookWith(params FacilityGone[] lines)
    {
        var book = new AIPlacedObjects();
        for (int i = 0; i < lines.Length; i++) book.Gone.Add(lines[i]);
        return book;
    }

    private static FacilityGone Line(int n, string item, int x, int y, string state = FacilityGone.Wait, string claimBy = "") =>
        new FacilityGone { N = n, Item = item, X = x, Y = y, State = state, ClaimBy = claimBy };

    private static FacilityPlace PlaceOf(PlanStep s)
    {
        if (s == null || s.Do != "place" || string.IsNullOrEmpty(s.Item)) return null;
        string baseId = s.Where == "out" ? Out : s.Where == "any" ? FacilityPlace.AnyBase : Main;
        return new FacilityPlace { Item = s.Item, Count = Math.Max(1, s.Count), Base = baseId };
    }

    private static FacilityPickupInput BaseRecoveryPlace(int remainingToPlace = 1, int remainingToPickUp = 1) =>
        new FacilityPickupInput
        {
            Joined = true,
            EntityAlive = true,
            GoalKind = GoalKind.Place,
            GoalMatchesRecoveryLine = true,
            RemainingToPlace = remainingToPlace,
            RemainingToPickUp = remainingToPickUp,
        };

    private static string Src(string rel) =>
        Regex.Replace(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n"), @"//[^\n]*", "");

    private static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal);
        if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int j = b; j < src.Length; j++)
        {
            if (src[j] == '{') depth++;
            else if (src[j] == '}' && --depth == 0) return src.Substring(i, j - i + 1);
        }
        return "";
    }

    public static void Run()
    {
        // FP01: recovery place needing ground drop
        var d01 = FacilityPickupRules.Evaluate(BaseRecoveryPlace(1, 1));
        Check(d01.Suppress && d01.AllowTargetFacilityPickup && d01.MaxTargetPickups == 1 && d01.Reason == FacilitySuppressReason.PlaceNeedDrop,
            "FP01 recovery place needing drop enables suppression and target facility pickup");

        // FP02: recovery place carrying item in bag
        var d02 = FacilityPickupRules.Evaluate(BaseRecoveryPlace(1, 0));
        Check(d02.Suppress && !d02.AllowTargetFacilityPickup && d02.MaxTargetPickups == 0 && d02.Reason == FacilitySuppressReason.PlaceCarrying,
            "FP02 recovery place carrying item suppresses non-targets without promoting ground facilities");

        // FP03: ContentsGoing / placing done releases suppression
        var in03 = BaseRecoveryPlace(1, 1);
        in03.PlacingDoneOrContents = true;
        var d03 = FacilityPickupRules.Evaluate(in03);
        Check(!d03.Suppress && !d03.AllowTargetFacilityPickup && d03.Reason == FacilitySuppressReason.None,
            "FP03 placing done or chest contents pickup disables suppression");

        // FP04: single recovery place completed with no immediate next recovery place
        var d04 = FacilityPickupRules.Evaluate(BaseRecoveryPlace(0, 0));
        Check(!d04.Suppress && !d04.AllowTargetFacilityPickup && d04.Reason == FacilitySuppressReason.None,
            "FP04 completed recovery place with no immediate next recovery disables suppression");

        // FP05: consecutive recovery place 1-tick boundary stays suppressed
        var in05 = BaseRecoveryPlace(0, 0);
        in05.ImmediateNextRecoveryPlace = true;
        var d05 = FacilityPickupRules.Evaluate(in05);
        Check(d05.Suppress && !d05.AllowTargetFacilityPickup && d05.MaxTargetPickups == 0 && d05.Reason == FacilitySuppressReason.PlaceToNextRecovery,
            "FP05 completed recovery place before immediate next recovery holds suppression");

        // FP06: normal place or shape place does not suppress
        var in06a = BaseRecoveryPlace(1, 1);
        in06a.GoalMatchesRecoveryLine = false;
        var in06b = BaseRecoveryPlace(1, 1);
        in06b.IsShapePlace = true;
        Check(!FacilityPickupRules.Evaluate(in06a).Suppress && !FacilityPickupRules.Evaluate(in06b).Suppress,
            "FP06 non-recovery place and shape place never suppress");

        // FP07: direct recovery prep plans (store, take, drop, home, goto)
        var ledger = BookWith(Line(1, Chest, 10, 10));
        var prepPlans = new[]
        {
            new List<PlanStep> { new PlanStep("store", "", 0), new PlanStep("place", Chest, 1) },
            new List<PlanStep> { new PlanStep("store", "", 0), new PlanStep("take", Chest, 1), new PlanStep("place", Chest, 1) },
            new List<PlanStep> { new PlanStep("take", Chest, 1), new PlanStep("place", Chest, 1) },
            new List<PlanStep> { new PlanStep("drop", "DirtBlock", 1), new PlanStep("place", Chest, 1) },
            new List<PlanStep> { new PlanStep("home", "", 0), new PlanStep("place", Chest, 1) },
            new List<PlanStep> { new PlanStep("goto", "", 0, "base"), new PlanStep("place", Chest, 1) },
        };
        bool allPrepPath = true;
        for (int i = 0; i < prepPlans.Length; i++)
            if (!FacilityPickupRules.HasFollowingRecoveryPlace(prepPlans[i], 0, ledger, "Gemini", PlaceOf, BaseOf)) allPrepPath = false;
        var prepKinds = new[] { GoalKind.Store, GoalKind.Take, GoalKind.Drop, GoalKind.Goto, GoalKind.Home };
        bool allPrepEval = true;
        for (int i = 0; i < prepKinds.Length; i++)
        {
            var dp = FacilityPickupRules.Evaluate(new FacilityPickupInput
            {
                Joined = true,
                EntityAlive = true,
                GoalKind = prepKinds[i],
                HasPrepPathToRecovery = true,
            });
            if (!dp.Suppress || dp.AllowTargetFacilityPickup || dp.Reason != FacilitySuppressReason.PlanPrep) allPrepEval = false;
        }
        Check(allPrepPath && allPrepEval, "FP07 direct prep steps leading to recovery place suppress as PlanPrep");

        // FP08: normal place, craft, gather break the prep chain; non-prep goal kinds never suppress
        var brokenByNormalPlace = new List<PlanStep> { new PlanStep("store", "", 0), new PlanStep("place", Anvil, 1), new PlanStep("place", Chest, 1) };
        var brokenByCraft = new List<PlanStep> { new PlanStep("store", "", 0), new PlanStep("craft", Anvil, 1), new PlanStep("place", Chest, 1) };
        var brokenByGather = new List<PlanStep> { new PlanStep("store", "", 0), new PlanStep("gather", "Wood", 5), new PlanStep("place", Chest, 1) };
        bool cutOk = !FacilityPickupRules.HasFollowingRecoveryPlace(brokenByNormalPlace, 0, ledger, "Gemini", PlaceOf, BaseOf)
            && !FacilityPickupRules.HasFollowingRecoveryPlace(brokenByCraft, 0, ledger, "Gemini", PlaceOf, BaseOf)
            && !FacilityPickupRules.HasFollowingRecoveryPlace(brokenByGather, 0, ledger, "Gemini", PlaceOf, BaseOf);
        var nonPrepKinds = new[] { GoalKind.Gather, GoalKind.Explore, GoalKind.Farm, GoalKind.Hunt, GoalKind.Grave, GoalKind.Give, GoalKind.Pickup };
        bool nonPrepOff = true;
        for (int i = 0; i < nonPrepKinds.Length; i++)
        {
            var dn = FacilityPickupRules.Evaluate(new FacilityPickupInput
            {
                Joined = true,
                EntityAlive = true,
                GoalKind = nonPrepKinds[i],
                HasPrepPathToRecovery = true,
            });
            if (dn.Suppress) nonPrepOff = false;
        }
        Check(cutOk && nonPrepOff, "FP08 non-recovery intermediate steps cut prep chain and non-prep goals never suppress");

        // FP09: GoalKind.None 1-tick transition boundary
        var trPlan = new List<PlanStep> { new PlanStep("store", "", 0), new PlanStep("take", Chest, 1), new PlanStep("place", Chest, 1) };
        var normalPlan = new List<PlanStep> { new PlanStep("store", "", 0), new PlanStep("craft", Anvil, 1) };
        bool trStepsOk = FacilityPickupRules.IsRecoveryTransitionStep(trPlan, 0, ledger, "Gemini", PlaceOf, BaseOf)
            && FacilityPickupRules.IsRecoveryTransitionStep(trPlan, 1, ledger, "Gemini", PlaceOf, BaseOf)
            && FacilityPickupRules.IsRecoveryTransitionStep(trPlan, 2, ledger, "Gemini", PlaceOf, BaseOf)
            && !FacilityPickupRules.IsRecoveryTransitionStep(normalPlan, 0, ledger, "Gemini", PlaceOf, BaseOf)
            && !FacilityPickupRules.IsRecoveryTransitionStep(normalPlan, 1, ledger, "Gemini", PlaceOf, BaseOf);
        var d09On = FacilityPickupRules.Evaluate(new FacilityPickupInput
        {
            Joined = true,
            EntityAlive = true,
            GoalKind = GoalKind.None,
            IsRecoveryPlanTransition = true,
        });
        var d09Off = FacilityPickupRules.Evaluate(new FacilityPickupInput
        {
            Joined = true,
            EntityAlive = true,
            GoalKind = GoalKind.None,
            IsRecoveryPlanTransition = false,
        });
        Check(trStepsOk && d09On.Suppress && !d09On.AllowTargetFacilityPickup && d09On.Reason == FacilitySuppressReason.PlanTransition && !d09Off.Suppress,
            "FP09 GoalKind.None suppresses only on active recovery plan transition");

        // FP10: safety gates and skill blacklist
        var inNotJoined = BaseRecoveryPlace(1, 1); inNotJoined.Joined = false;
        var inDead = BaseRecoveryPlace(1, 1); inDead.EntityAlive = false;
        var inCombat = BaseRecoveryPlace(1, 1); inCombat.InCombatOrSurvival = true;
        var inSkill = BaseRecoveryPlace(1, 1); inSkill.SkillDisqualified = true;
        bool gatesOk = !FacilityPickupRules.Evaluate(inNotJoined).Suppress
            && !FacilityPickupRules.Evaluate(inDead).Suppress
            && !FacilityPickupRules.Evaluate(inCombat).Suppress
            && !FacilityPickupRules.Evaluate(inSkill).Suppress;
        bool allowedSkillsOk = !FacilityPickupRules.IsSkillDisqualified(null, false)
            && !FacilityPickupRules.IsSkillDisqualified("EatSkill", false)
            && !FacilityPickupRules.IsSkillDisqualified("BagTidySkill", false)
            && !FacilityPickupRules.IsSkillDisqualified("RootSkill", false)
            && !FacilityPickupRules.IsSkillDisqualified("TunnelSkill", false)
            && !FacilityPickupRules.IsSkillDisqualified("PlaceSkill", false)
            && !FacilityPickupRules.IsSkillDisqualified("InventorySkill", false);
        bool blockedSkillsOk = FacilityPickupRules.IsSkillDisqualified("CombatScriptSkill", false)
            && FacilityPickupRules.IsSkillDisqualified("RetreatSkill", false)
            && FacilityPickupRules.IsSkillDisqualified("KeepAwaySkill", false)
            && FacilityPickupRules.IsSkillDisqualified("DodgeSkill", false)
            && FacilityPickupRules.IsSkillDisqualified("HazardStepSkill", false)
            && FacilityPickupRules.IsSkillDisqualified("DetonateSkill", false)
            && FacilityPickupRules.IsSkillDisqualified("AIGatherSkill", false)
            && FacilityPickupRules.IsSkillDisqualified("PickupSkill", false)
            && FacilityPickupRules.IsSkillDisqualified("InventorySkill", true);
        Check(gatesOk && allowedSkillsOk && blockedSkillsOk,
            "FP10 safety gates and skill blacklist match allowed and disqualified skills");

        // FP11: self-drop re-entry block state transitions
        bool selfDropBase = FacilityPickupRules.NextSelfDropBlock(SelfDropBlockState.Start, 0.5f, 1.4f) == SelfDropBlockState.Start
            && FacilityPickupRules.NextSelfDropBlock(SelfDropBlockState.Start, 2.25f, 1.4f) == SelfDropBlockState.None;
        bool selfDropBonus = FacilityPickupRules.NextSelfDropBlock(SelfDropBlockState.Start, 1.0f, 2.0f) == SelfDropBlockState.Start
            && FacilityPickupRules.NextSelfDropBlock(SelfDropBlockState.Start, 3.0f, 2.0f) == SelfDropBlockState.HasMovedAway
            && FacilityPickupRules.NextSelfDropBlock(SelfDropBlockState.Start, 4.5f, 2.0f) == SelfDropBlockState.None
            && FacilityPickupRules.NextSelfDropBlock(SelfDropBlockState.HasMovedAway, 3.0f, 2.0f) == SelfDropBlockState.HasMovedAway
            && FacilityPickupRules.NextSelfDropBlock(SelfDropBlockState.HasMovedAway, 1.0f, 2.0f) == SelfDropBlockState.None
            && FacilityPickupRules.NextSelfDropBlock(SelfDropBlockState.HasMovedAway, 4.5f, 2.0f) == SelfDropBlockState.None;
        Check(selfDropBase && selfDropBonus, "FP11 self-drop block state preserves re-entry rules for base and bonus pickup radius");

        // FP12: shared open-line ownership check matches ForPlace
        var hostLine = Line(1, Chest, 10, 10, FacilityGone.Host, "");
        var otherLine = Line(2, Chest, 12, 10, FacilityGone.Wait, "Grok");
        var freeLine = Line(3, Chest, 14, 10, FacilityGone.Wait, "");
        var mineLine = Line(4, Chest, 16, 10, FacilityGone.Wait, "Gemini");
        var outLine = Line(5, Chest, 120, 10, FacilityGone.Wait, "");
        var ownBook = BookWith(hostLine, otherLine, freeLine, mineLine, outLine);
        bool lineChecks = !AIFacilityLines.IsMemberWaitLine(hostLine, Chest, Main, "Gemini", BaseOf)
            && !AIFacilityLines.IsMemberWaitLine(otherLine, Chest, Main, "Gemini", BaseOf)
            && AIFacilityLines.IsMemberWaitLine(freeLine, Chest, Main, "Gemini", BaseOf)
            && AIFacilityLines.IsMemberWaitLine(mineLine, Chest, Main, "Gemini", BaseOf)
            && !AIFacilityLines.IsMemberWaitLine(outLine, Chest, Main, "Gemini", BaseOf)
            && AIFacilityLines.IsMemberWaitLine(outLine, Chest, FacilityPlace.AnyBase, "Gemini", BaseOf)
            && FacilityPickupRules.HasOpenRecoveryLine(ownBook, Chest, Main, "Gemini", BaseOf)
            && !FacilityPickupRules.HasOpenRecoveryLine(BookWith(hostLine, otherLine), Chest, Main, "Gemini", BaseOf);
        var ground = new List<FacilityDrop> { new FacilityDrop { Item = Chest, X = 14f, Y = 10f, Count = 1 } };
        var forPlace = AIFacilityLines.ForPlace(ownBook, ground, Chest, Main, "Gemini", BaseOf);
        Check(lineChecks && forPlace.Count == 1 && ReferenceEquals(forPlace[0].line, freeLine),
            "FP12 IsMemberWaitLine and HasOpenRecoveryLine agree with ForPlace");
        var spillOnlyBook = new AIPlacedObjects();
        spillOnlyBook.Spills.Add(new FacilitySpill { N = 1, X = 10, Y = 10, Item = Chest, Items = new Dictionary<string, int> { { "Wood", 3 } } });
        Check(!FacilityPickupRules.HasOpenRecoveryLine(spillOnlyBook, Chest, Main, "Gemini", BaseOf)
            && !FacilityPickupRules.IsPrepGoalKind(GoalKind.Pickup)
            && !FacilityPickupRules.Evaluate(new FacilityPickupInput { Joined = true, EntityAlive = true, GoalKind = GoalKind.Pickup, HasPrepPathToRecovery = true }).Suppress,
            "FP12b L5 spill lines and GoalKind.Pickup never trigger L4 auto-pickup suppression");

        // FP13: deterministic contention winner
        int emptyWin = FacilityPickupRules.SelectContentionWinner(new List<FacilityPickupCandidate>());
        int distWin = FacilityPickupRules.SelectContentionWinner(new[]
        {
            new FacilityPickupCandidate { DistSq = 1.5f, AgentIndex = 0 },
            new FacilityPickupCandidate { DistSq = 0.8f, AgentIndex = 3 },
            new FacilityPickupCandidate { DistSq = 1.2f, AgentIndex = 1 },
        });
        int tieWin = FacilityPickupRules.SelectContentionWinner(new[]
        {
            new FacilityPickupCandidate { DistSq = 1.0f, AgentIndex = 2 },
            new FacilityPickupCandidate { DistSq = 1.0f, AgentIndex = 1 },
            new FacilityPickupCandidate { DistSq = 1.0f, AgentIndex = 3 },
        });
        Check(emptyWin == -1 && distWin == 1 && tieWin == 1,
            "FP13 SelectContentionWinner chooses minimum DistSq then minimum AgentIndex");

        // FP14: pickup distance formula and pickup tick cadence
        bool calcOk = Math.Abs(FacilityPickupRules.CalcPickupDistance(0) - 1.4f) < 0.0001f
            && Math.Abs(FacilityPickupRules.CalcPickupDistance(50) - 2.1f) < 0.0001f
            && Math.Abs(FacilityPickupRules.CalcPickupDistance(-200) - (-1.4f)) < 0.0001f
            && FacilityPickupRules.IsPickUpTick(false, 1u)
            && FacilityPickupRules.IsPickUpTick(true, 0u)
            && !FacilityPickupRules.IsPickUpTick(true, 1u)
            && FacilityPickupRules.IsPickUpTick(true, 2u)
            && !FacilityPickupRules.IsPickUpTick(true, 101u);
        Check(calcOk, "FP14 CalcPickupDistance and IsPickUpTick match game formulas");

        // FP15: product source wiring
        string modUpdate = Body(Src("AIPlayerSpikeMod.cs"), "public void Update()");
        int deathIdx = modUpdate.IndexOf("AIFacilityDeath.Frame(server);", StringComparison.Ordinal);
        int pickupIdx = modUpdate.IndexOf("AIFacilityPickup.Frame(server,", StringComparison.Ordinal);
        int loopIdx = modUpdate.IndexOf("foreach (var a in AIAgent.All)", StringComparison.Ordinal);
        bool modWired = deathIdx > 0 && pickupIdx > deathIdx && loopIdx > pickupIdx
            && Regex.Matches(modUpdate, @"AIFacilityPickup\.Frame\(").Count == 1;

        string shareClear = Body(Src("AIShare.cs"), "public static void Clear()");
        bool shareWired = shareClear.Contains("AIFacilityPickup.Clear();");

        string fpSrc = Src("AIFacilityPickup.cs");
        bool preAttrs = fpSrc.Contains("[DisableAutoCreation]\n[UpdateInGroup(typeof(PredictedSimulationSystemGroup))]\n[UpdateBefore(typeof(PickUpItemSystem))]\npublic sealed partial class FacilityPickupSuppressPreSystem : SystemBase")
            && !fpSrc.Contains("[UpdateAfter(typeof(InventoryDeliverySourceObservationSystem))]");
        bool postAttrs = fpSrc.Contains("[DisableAutoCreation]\n[UpdateInGroup(typeof(PredictedSimulationSystemGroup))]\n[UpdateAfter(typeof(PickUpItemSystem))]\n[UpdateBefore(typeof(EndPredictedSimulationSystemGroup))]\npublic sealed partial class FacilityPickupSuppressPostSystem : SystemBase");
        string postBody = Body(fpSrc, "internal static void OnPostUpdate(");
        bool gameApis = fpSrc.Contains("FacilityPickupRules.IsPickUpTick(")
            && fpSrc.Contains("InventoryUtility.HasRoomForObject(")
            && fpSrc.Contains("buf.Length <=")
            && fpSrc.Contains("entry.InFlightFacilities.Sort(")
            && postBody.Contains("RestoreAll(")
            && Regex.Matches(fpSrc, @"RestoreAll\(").Count >= 5;

        string giveSrc = Src("AIInventory.GiveSpot.cs");
        bool sourceObsAttrs = giveSrc.Contains("[DisableAutoCreation]\n[UpdateInGroup(typeof(Unity.NetCode.PredictedSimulationSystemGroup))]\n[UpdateBefore(typeof(FacilityPickupSuppressPreSystem))]\n[UpdateBefore(typeof(PickUpItemSystem))]\npublic sealed partial class InventoryDeliverySourceObservationSystem : InventoryDeliveryWatchSystem");
        string invBody = Body(giveSrc, "public sealed partial class InventorySkill");
        string watchBody = Body(giveSrc, "public abstract partial class InventoryDeliveryWatchSystem : SystemBase");
        bool giveWatchWired = watchBody.Contains("TryGetActiveGiveRecipient(");
        bool errandDigFillWired = invBody.Contains("TryGetActiveDigFillMine(")
            && invBody.Contains("HasDugCellFor(")
            && invBody.Contains("_errandWalk.TryGetActiveDigFillMine(")
            && invBody.Contains("_errandWalk.HasDugCellFor(");

        string planFacBody = Body(Src("AIPlanner.Facility.cs"), "internal static void PeekRecoveryPrep(");
        bool planTransitionWired = planFacBody.Contains("!s._shareFrontPending");

        Check(modWired && shareWired && preAttrs && postAttrs && sourceObsAttrs && gameApis && giveWatchWired && errandDigFillWired && planTransitionWired,
            $"FP15 wiring: mod={modWired} share={shareWired} pre={preAttrs} post={postAttrs} srcObs={sourceObsAttrs} apis={gameApis} giveWatch={giveWatchWired} errandDigFill={errandDigFillWired} planTransition={planTransitionWired}");
    }
}
