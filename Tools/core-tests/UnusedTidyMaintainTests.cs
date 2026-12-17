// Verifies unused-gear plan-use protection for maintain (salvage/upgrade/repair, excluding recover), drop, use,
// case-insensitive item matching, idle cache invalidation, and exclusion of code-inserted tidy steps.
using System;
using System.Collections.Generic;

public static class UnusedTidyMaintainTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "UNUSED-TM " + what);

    static GearPiece Bag(string item, int slot, int amount, int max = 200, string kind = "MiningPick")
        => new GearPiece { Item = item, Kind = kind, At = GearAt.Bag, Owner = "Gemini", Slot = slot, Amount = amount, Max = max };

    public static void Run()
    {
        MaintainSalvageAndUpgrade();
        MaintainRepairVariants();
        MaintainRecoverIgnored();
        DropAndUseAndCaseInsensitive();
        UnusedAskRefusesPlanBoundMaintain();
        SelfBlockTidyStepsExcluded();
        IdleCacheInvalidationSig();
        Wiring();
    }

    static void MaintainSalvageAndUpgrade()
    {
        var pick4 = Bag("WoodMiningPick", 4, 87, 200);
        var pick8 = Bag("WoodMiningPick", 8, 87, 200);
        var broken4 = Bag("WoodMiningPick", 4, 0, 200);
        var salvage4 = new List<PlanStep> { new PlanStep("maintain", "WoodMiningPick", 1, null, slot: 4, mode: "salvage") };

        Check(AIUnusedGear.PlanUseOf(pick4, salvage4, null, true).Text == "남은 단계 maintain WoodMiningPick",
            "maintain salvage binds the exact target slot");
        Check(AIUnusedGear.PlanUseOf(broken4, salvage4, null, true).Text == "남은 단계 maintain WoodMiningPick",
            "maintain salvage binds a broken piece at the target slot");
        Check(AIUnusedGear.PlanUseOf(pick8, salvage4, null, true).Text == "",
            "maintain salvage does not bind another slot of the same item");

        // End-to-end BagMovesStructured: slot 4 is deferred while slot 8 moves to [안 씀].
        var j = new GearJudged();
        j.Answer(pick4, Judge.Unused, 42, "Gemini", 1000);
        j.Answer(pick8, Judge.Unused, 42, "Gemini", 1000);
        pick4.PlanUse = AIUnusedGear.PlanUseOf(pick4, salvage4, null, true);
        pick8.PlanUse = AIUnusedGear.PlanUseOf(pick8, salvage4, null, true);
        var unusedChest = new SortChest { Key = "chest:InventoryChest@5,-1", X = 5, Y = -1, Opened = true, Free = 10 };
        var deferred = new List<GearMoveDeferredNote>();
        var moves = AIUnusedMove.BagMovesStructured(j, new List<GearPiece> { pick4, pick8 }, "Gemini", () => unusedChest, _ => null, null, null, out int waiting, deferred);
        Check(moves.Count == 1 && moves[0].Slot == 8 && waiting == 0
            && deferred.Count == 1 && deferred[0].Slot == 4 && deferred[0].DeferKind == GearDeferKind.PlanUse && deferred[0].PlanUse.Do == "maintain",
            "BagMovesStructured defers salvage slot 4 and moves unmarked-by-plan slot 8");

        var sword2 = Bag("CopperSword", 2, 91, 250, "MeleeWeapon");
        var sword7 = Bag("CopperSword", 7, 250, 250, "MeleeWeapon");
        var upgrade2 = new List<PlanStep> { new PlanStep("maintain", "CopperSword", 1, null, slot: 2, mode: "upgrade") };
        Check(AIUnusedGear.PlanUseOf(sword2, upgrade2, null, true).Text == "남은 단계 maintain CopperSword"
            && AIUnusedGear.PlanUseOf(sword7, upgrade2, null, true).Text == "",
            "maintain upgrade binds its target slot only");
    }

    static void MaintainRepairVariants()
    {
        var worn4 = Bag("WoodMiningPick", 4, 119, 200);               // 59.5% (< 60%, auto-repair eligible)
        var exact60 = Bag("WoodMiningPick", 5, 120, 200);             // exactly 60% (not auto-repair eligible)
        var broken8 = Bag("CopperSword", 8, 0, 250, "MeleeWeapon");   // 0% (< 60%)
        var light9 = Bag("CopperSword", 9, 200, 250, "MeleeWeapon");  // 80% (>= 60%, explicit-repair only)
        var full10 = Bag("CopperSword", 10, 250, 250, "MeleeWeapon"); // 100% (no repair needed)
        var noDur11 = Bag("SmallLantern", 11, 1, 0, "Lantern");       // Max 0 (no durability)

        // 1. item + slot match and mismatch
        var itemSlot = new List<PlanStep> { new PlanStep("maintain", "WoodMiningPick", 1, null, slot: 4, mode: "repair") };
        var wrongItemSlot = new List<PlanStep> { new PlanStep("maintain", "CopperSword", 1, null, slot: 4, mode: "repair") };
        Check(AIUnusedGear.PlanUseOf(worn4, itemSlot, null, true).Text == "남은 단계 maintain WoodMiningPick"
            && AIUnusedGear.PlanUseOf(exact60, itemSlot, null, true).Text == ""
            && AIUnusedGear.PlanUseOf(worn4, wrongItemSlot, null, true).Text == "",
            "maintain repair item+slot binds exact matching slot and item only");

        // 2. slot only (Item null / "null")
        var slotOnly = new List<PlanStep> { new PlanStep("maintain", null, 1, null, slot: 4, mode: "repair") };
        var slotNullText = new List<PlanStep> { new PlanStep("maintain", "null", 1, null, slot: 4, mode: "repair") };
        Check(AIUnusedGear.PlanUseOf(worn4, slotOnly, null, true).Text == "남은 단계 maintain WoodMiningPick"
            && AIUnusedGear.PlanUseOf(worn4, slotNullText, null, true).Text == "남은 단계 maintain WoodMiningPick"
            && AIUnusedGear.PlanUseOf(broken8, slotOnly, null, true).Text == "",
            "maintain repair with slot only binds that slot even when item is empty or 'null'");

        // 3. slots array (Item null, count -1)
        var slotsStep = new PlanStep("maintain", null, -1, null, mode: "repair") { Slots = new[] { 4, 8 } };
        var slotsList = new List<PlanStep> { slotsStep };
        Check(AIUnusedGear.PlanUseOf(worn4, slotsList, null, true).Text == "남은 단계 maintain WoodMiningPick"
            && AIUnusedGear.PlanUseOf(broken8, slotsList, null, true).Text == "남은 단계 maintain CopperSword"
            && AIUnusedGear.PlanUseOf(light9, slotsList, null, true).Text == "",
            "maintain repair slots=[4,8] binds listed slots only");

        // 4. item only (explicit repair: < 100%)
        var itemOnly = new List<PlanStep> { new PlanStep("maintain", "CopperSword", 1, null, mode: "repair") };
        Check(AIUnusedGear.PlanUseOf(broken8, itemOnly, null, true).Text == "남은 단계 maintain CopperSword"
            && AIUnusedGear.PlanUseOf(light9, itemOnly, null, true).Text == "남은 단계 maintain CopperSword"
            && AIUnusedGear.PlanUseOf(full10, itemOnly, null, true).Text == ""
            && AIUnusedGear.PlanUseOf(worn4, itemOnly, null, true).Text == "",
            "maintain repair by item binds damaged/broken copies of that item, not full-durability or other items");

        // 5. all=true (no item, count -1) and bare maintain mode=repair: auto-repair threshold (< 60%)
        var allStep = new List<PlanStep> { new PlanStep("maintain", null, -1, null, mode: "repair") { All = true } };
        var bareStep = new List<PlanStep> { new PlanStep("maintain", null, -1, null, mode: "repair") };
        foreach (var steps in new[] { allStep, bareStep })
        {
            Check(AIUnusedGear.PlanUseOf(worn4, steps, null, true).Text == "남은 단계 maintain WoodMiningPick"
                && AIUnusedGear.PlanUseOf(exact60, steps, null, true).Text == ""
                && AIUnusedGear.PlanUseOf(broken8, steps, null, true).Text == "남은 단계 maintain CopperSword"
                && AIUnusedGear.PlanUseOf(light9, steps, null, true).Text == ""
                && AIUnusedGear.PlanUseOf(full10, steps, null, true).Text == ""
                && AIUnusedGear.PlanUseOf(noDur11, steps, null, true).Text == "",
                "maintain repair all=true / bare binds only gear strictly below 60% auto-repair threshold");
        }

        // 6. all=true with item filter (count -1)
        var allFiltered = new List<PlanStep> { new PlanStep("maintain", "CopperSword", -1, null, mode: "repair") { All = true } };
        Check(AIUnusedGear.PlanUseOf(broken8, allFiltered, null, true).Text == "남은 단계 maintain CopperSword"
            && AIUnusedGear.PlanUseOf(worn4, allFiltered, null, true).Text == ""
            && AIUnusedGear.PlanUseOf(light9, allFiltered, null, true).Text == "",
            "maintain repair all=true with item filter respects both item name and auto-repair threshold");
    }

    static void MaintainRecoverIgnored()
    {
        var sword2 = Bag("CopperSword", 2, 91, 250, "MeleeWeapon");
        var recover = new List<PlanStep>
        {
            new PlanStep("maintain", "CopperSword", 1, null, slot: 2, mode: "recover"),
            new PlanStep("maintain", null, 1, null, mode: "recover"),
        };
        Check(AIUnusedGear.PlanUseOf(sword2, recover, null, true).Text == ""
            && AIUnusedGear.PlanUseOf("CopperSword", recover, null).Text == "",
            "maintain recover does not bind bag gear");
    }

    static void DropAndUseAndCaseInsensitive()
    {
        var pick4 = Bag("WoodMiningPick", 4, 0, 200);
        var pick8 = Bag("WoodMiningPick", 8, 100, 200);
        var drop4 = new List<PlanStep> { new PlanStep("drop", "woodminingpick", 1, null, slot: 4) };
        var dropByName = new List<PlanStep> { new PlanStep("drop", "WOODMININGPICK", 1, null) };
        var use4 = new List<PlanStep> { new PlanStep("use", "woodminingpick", 1, null, slot: 4) };
        var useByName = new List<PlanStep> { new PlanStep("use", "WoodMiningPick", 1, null) };
        var salvageLower = new List<PlanStep> { new PlanStep("maintain", "woodminingpick", 1, null, slot: 4, mode: "salvage") };
        var repairLower = new List<PlanStep> { new PlanStep("maintain", "woodminingpick", 1, null, mode: "repair") };

        Check(AIUnusedGear.PlanUseOf(pick4, drop4, null, true).Text == "남은 단계 drop WoodMiningPick"
            && AIUnusedGear.PlanUseOf(pick8, drop4, null, true).Text == ""
            && AIUnusedGear.PlanUseOf(pick4, dropByName, null, true).Text == "남은 단계 drop WoodMiningPick"
            && AIUnusedGear.PlanUseOf(pick4, use4, null, true).Text == "남은 단계 use WoodMiningPick"
            && AIUnusedGear.PlanUseOf(pick8, use4, null, true).Text == ""
            && AIUnusedGear.PlanUseOf(pick8, useByName, null, true).Text == "남은 단계 use WoodMiningPick"
            && AIUnusedGear.PlanUseOf(pick4, salvageLower, null, true).Text == "남은 단계 maintain WoodMiningPick"
            && AIUnusedGear.PlanUseOf(pick8, repairLower, null, true).Text == "남은 단계 maintain WoodMiningPick",
            "drop, use, and maintain match item names case-insensitively and respect slot bounds");

        var takenLower = new Dictionary<string, int>(StringComparer.Ordinal) { ["woodminingpick"] = 1 };
        Check(AIUnusedGear.PlanUseOf("WoodMiningPick", salvageLower, null).Text == "남은 단계 maintain WoodMiningPick"
            && AIUnusedGear.PlanUseOf("WoodMiningPick", dropByName, null).Text == "남은 단계 drop WoodMiningPick"
            && AIUnusedGear.PlanUseOf("WoodMiningPick", useByName, null).Text == "남은 단계 use WoodMiningPick"
            && AIUnusedGear.PlanUseOf("WoodMiningPick", null, takenLower).Text == "이번 계획 take가 꺼낸 WoodMiningPick",
            "string overload matches maintain (non-recover), drop, use, and taken case-insensitively");
    }

    static void UnusedAskRefusesPlanBoundMaintain()
    {
        var pick4 = Bag("WoodMiningPick", 4, 87, 200);
        var salvage4 = new List<PlanStep> { new PlanStep("maintain", "WoodMiningPick", 1, null, slot: 4, mode: "salvage") };
        pick4.PlanUse = AIUnusedGear.PlanUseOf(pick4, salvage4, null, true);

        var asked = new AIUnusedAsked();
        asked.Asked(81, new GearLines { Asked = new List<GearPiece> { pick4 }, Sig = "sig" }, 10f);
        var res = AIUnusedAsk.Take(asked, 81, new Dictionary<string, string> { ["u1"] = "unused" }, null, _ => pick4);
        Check(res.Taken.Count == 0 && res.Refused.Count == 1
            && res.Refused[0].Kind == GearRefuseKind.PlanUse
            && res.Refused[0].PlanUse.Do == "maintain"
            && res.NoAnswer.Count == 1,
            "AIUnusedAsk.Take refuses non-keep judgment while maintain targets that piece");
    }

    static void SelfBlockTidyStepsExcluded()
    {
        // Active plan: code-inserted tidy store for slot 8 alongside LLM maintain salvage for slot 4.
        var q = new AIPlanQueue();
        var maint4 = new PlanStep("maintain", "WoodMiningPick", 1, null, slot: 4, mode: "salvage");
        var llmStore9 = new PlanStep("store", "WoodMiningPick", 1, "chest:5,-1", slot: 9);
        q.Set("llm:gemini#81", new List<PlanStep> { maint4, llmStore9 });

        var tidy8 = new PlanStep("store", "WoodMiningPick", 1, "chest:5,-1", slot: 8);
        q.InsertBefore(0, new List<PlanStep> { tidy8 }, AIPlanCode.Tidy);

        var rawLeft = new List<PlanStep> { q.Current };
        rawLeft.AddRange(q.Rest());
        var filtered = AIUnusedGear.FilterPlanStepsForUse(rawLeft, q.KindOf);

        Check(!filtered.Contains(tidy8) && filtered.Contains(maint4) && filtered.Contains(llmStore9),
            "FilterPlanStepsForUse removes code-inserted tidy steps while keeping maintain and LLM store steps");

        var pick8 = Bag("WoodMiningPick", 8, 87, 200);
        pick8.PlanUse = AIUnusedGear.PlanUseOf(pick8, filtered, null, true);
        var mv8 = new GearMove { Key = pick8.Key, Item = "WoodMiningPick", Variation = 0, Slot = 8, Dur = 87, Max = 200, Value = Judge.Unused, To = "chest:5,-1", ToKey = "chest:InventoryChest@5,-1" };
        Check(AIUnusedMove.StepCheck(mv8, pick8, true) == AIUnusedMove.StepWhy.Go,
            "UnusedStepGate StepCheck returns Go for a tidy step instead of self-blocking with PlanUse");

        var pick9 = Bag("WoodMiningPick", 9, 87, 200);
        pick9.PlanUse = AIUnusedGear.PlanUseOf(pick9, filtered, null, true);
        var mv9 = new GearMove { Key = pick9.Key, Item = "WoodMiningPick", Variation = 0, Slot = 9, Dur = 87, Max = 200, Value = Judge.Unused, To = "chest:5,-1", ToKey = "chest:InventoryChest@5,-1" };
        Check(AIUnusedMove.StepCheck(mv9, pick9, true) == AIUnusedMove.StepWhy.PlanUse,
            "LLM store step still binds its slot as PlanUse");

        // Route-expanded LLM store (AIPlanCode.Route) is preserved, not filtered out as Tidy.
        var routeStep = new PlanStep("store", "WoodMiningPick", 1, "chest:5,-1", slot: 9);
        q.InsertBefore(q.Count, new List<PlanStep> { routeStep }, AIPlanCode.Route);
        var withRoute = AIUnusedGear.FilterPlanStepsForUse(new List<PlanStep> { tidy8, routeStep }, q.KindOf);
        Check(withRoute.Count == 1 && ReferenceEquals(withRoute[0], routeStep),
            "AIPlanCode.Route (expanded LLM store) is preserved by FilterPlanStepsForUse");

        // Held plan retains CodeKind so code-inserted tidy steps remain excluded while maintain stays protected.
        var qHeld = new AIPlanQueue();
        var hMaint4 = new PlanStep("maintain", "WoodMiningPick", 1, null, slot: 4, mode: "salvage");
        qHeld.Set("llm:gemini#82", new List<PlanStep> { hMaint4 });
        var hTidy8 = new PlanStep("store", "WoodMiningPick", 1, "chest:5,-1", slot: 8);
        qHeld.InsertBefore(0, new List<PlanStep> { hTidy8 }, AIPlanCode.Tidy);
        var heldRes = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = hTidy8.Text, InPlan = true, PlanAt = 1, PlanOf = 2, Detail = "막힘" });
        qHeld.Hold(heldRes, 10f);
        var heldRaw = new List<PlanStep>();
        if (qHeld.HeldStep != null) heldRaw.Add(qHeld.HeldStep);
        heldRaw.AddRange(qHeld.HeldRest());
        var heldFiltered = AIUnusedGear.FilterPlanStepsForUse(heldRaw, qHeld.KindOf);
        Check(!heldFiltered.Contains(hTidy8) && heldFiltered.Contains(hMaint4),
            "held plan retains CodeKind so tidy steps stay excluded while held maintain stays protected");

        // Stopped plan also retains CodeKind so code-inserted tidy steps remain excluded.
        q.Stop("test");
        var stoppedLeft = new List<PlanStep>();
        if (q.StoppedAt != null) stoppedLeft.Add(q.StoppedAt);
        if (q.StoppedRest != null) stoppedLeft.AddRange(q.StoppedRest);
        var stoppedFiltered = AIUnusedGear.FilterPlanStepsForUse(stoppedLeft, q.KindOf);
        Check(!stoppedFiltered.Contains(tidy8) && stoppedFiltered.Contains(maint4),
            "stopped plan retains CodeKind so tidy steps stay excluded while real steps remain protected");
    }

    static void IdleCacheInvalidationSig()
    {
        var q = new AIPlanQueue();
        string sigIdle = AIUnusedGear.PlanUseSig(q);
        q.Set("llm:gemini#81", new List<PlanStep> { new PlanStep("maintain", "WoodMiningPick", 1, null, slot: 4, mode: "salvage") });
        string sigActive = AIUnusedGear.PlanUseSig(q);
        var res = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "maintain", InPlan = true, PlanAt = 1, PlanOf = 1, Detail = "막힘" });
        q.Hold(res, 10f);
        string sigHeld = AIUnusedGear.PlanUseSig(q);
        q.ReleaseHeld("test");
        string sigStopped = AIUnusedGear.PlanUseSig(q);
        Check(sigIdle != sigActive && sigActive != sigHeld && sigHeld != sigStopped,
            "PlanUseSig changes across idle -> active -> held -> stopped transitions");
    }

    static void Wiring()
    {
        string us = BagTidyTests.Src("AIShare.Unused.cs");
        string mv = BagTidyTests.Src("AIPlanner.UnusedMove.cs");
        Check(us.Contains("left = AIUnusedGear.FilterPlanStepsForUse(left, plan.KindOf);"),
            "wiring: AIShare.Unused filters code-inserted tidy steps before calling PlanUseOf");
        Check(mv.Contains("AIUnusedGear.PlanUseSig(S.Plan)") && mv.Contains("run.RowsPlanSig != planSig")
            && mv.Contains("AIUnusedMove.StepCheck(mv, now, true) == AIUnusedMove.StepWhy.Go"),
            "wiring: UnusedRows invalidates cache on plan changes and UnusedRowSlot re-checks Guard/PlanUse via StepCheck");
    }
}
