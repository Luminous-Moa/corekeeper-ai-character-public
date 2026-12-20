// FarmRootConfirmTests — pre-execution 1-time confirmation gate for root-spreading seed planting outside farm_plan.Crops.
using System;
using System.Collections.Generic;

internal static class FarmRootConfirmTests
{
    static readonly Func<string, string> ResolveRoot = raw =>
    {
        if (string.Equals(raw, "RootSeed", StringComparison.OrdinalIgnoreCase)) return "RootSeed";
        if (string.Equals(raw, "CoralRootSeed", StringComparison.OrdinalIgnoreCase)) return "CoralRootSeed";
        if (string.Equals(raw, "GleamRootSeed", StringComparison.OrdinalIgnoreCase)) return "GleamRootSeed";
        if (string.Equals(raw, "ExtraRootSeed", StringComparison.OrdinalIgnoreCase)) return "ExtraRootSeed";
        return null;
    };

    static readonly Func<string, bool> RootPredicate = s => ResolveRoot(s) != null;

    static BasePlanFarm SamplePlan()
    {
        var f = new BasePlanFarm { Total = 16 };
        f.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 8 });
        f.Crops.Add(new BasePlanCrop { Seed = "CarrockSeed", Tiles = 8 });
        f.KeepSeeds.Add("RootSeed");
        f.KeepSeeds.Add("GrubKapokSeed");
        return f;
    }

    public static void Run()
    {
        Action<bool, string> Check = Program.Check;
        var farmPlan = SamplePlan();

        // FRC1: First autonomous plant of root-spreading seed holds once with original where/count, base/outpost area rule, host-request opt-in guidance, and cut prefix bound
        {
            var gate = new FarmRootConfirmGate();
            var steps1 = new List<PlanStep> { new PlanStep("farm", "RootSeed", 4, "farm", -1, -1, "plant") };
            var d1 = gate.Evaluate(steps1, steps1.Count, ResolveRoot, farmPlan);
            Check(d1.Hold
                  && d1.Seeds.Count == 1 && d1.Seeds[0] == "RootSeed"
                  && d1.Reason.Contains("RootSeed(위치 farm, 4칸)")
                  && d1.Reason.Contains("큰 뿌리가 번식")
                  && d1.Reason.Contains("상자에 남길 씨앗")
                  && d1.Reason.Contains("HeartBerrySeed 8칸")
                  && d1.Reason.Contains("호스트 요청")
                  && d1.Reason.Contains("기지·전초기지 농사 가능 범위 안")
                  && d1.Reason.Contains("그대로 실행"),
                "FRC1a first out-of-plan single-step RootSeed plant holds once with original where/count, host-request/base-outpost opt-in guidance");

            var gate2 = new FarmRootConfirmGate();
            var steps2 = new List<PlanStep>
            {
                new PlanStep("goto", null, 0, "base"),
                new PlanStep("farm", "RootSeed", 2, "farm", -1, -1, "plant"),
            };
            var d2 = gate2.Evaluate(steps2, steps2.Count, ResolveRoot, farmPlan);
            Check(d2.Hold && d2.Seeds.Count == 1 && d2.Seeds[0] == "RootSeed",
                "FRC1b multi-step plan containing RootSeed plant holds before step 1 runs");

            var gateCut = new FarmRootConfirmGate();
            var dCut = gateCut.Evaluate(steps2, 1, ResolveRoot, farmPlan);
            Check(!dCut.Hold, "FRC1c steps beyond cut maxCount are not held");
        }

        // FRC2: Canonical item resolution (case-insensitive) + reaffirmation with adjusted where/count executes and consumes warning
        {
            var gate = new FarmRootConfirmGate();
            var firstLower = new List<PlanStep> { new PlanStep("farm", "rootseed", 5, "farm", -1, -1, "plant") };
            var d1 = gate.Evaluate(firstLower, firstLower.Count, ResolveRoot, farmPlan);
            var adjusted = new List<PlanStep>
            {
                new PlanStep("goto", null, 0, "rect:-14,-14,-12,-12"),
                new PlanStep("farm", "RootSeed", 2, "rect:-14,-14,-12,-12", -1, -1, "plant"),
            };
            var d2 = gate.Evaluate(adjusted, adjusted.Count, ResolveRoot, farmPlan);
            bool clearedAfterReaffirm = !gate.HasWarned && gate.RoundReasks == 0;
            var d3 = gate.Evaluate(firstLower, firstLower.Count, ResolveRoot, farmPlan);
            Check(d1.Hold && d1.Seeds.Count == 1 && d1.Seeds[0] == "RootSeed"
                  && d1.Reason.Contains("RootSeed(위치 farm, 5칸)")
                  && !d2.Hold && clearedAfterReaffirm && d3.Hold,
                "FRC2 case-insensitive item normalizes to canonical RootSeed, reaffirming adjusted where/count passes, and gate re-arms afterward");
        }

        // FRC3: Clear re-arms confirmation; without Clear, pending confirmation survives until answered (no time-based TTL expiry)
        {
            var gate = new FarmRootConfirmGate();
            var plant = new List<PlanStep> { new PlanStep("farm", "RootSeed", 3, "farm", -1, -1, "plant") };
            var d1 = gate.Evaluate(plant, plant.Count, ResolveRoot, farmPlan);
            gate.Clear();
            var dAfterClear = gate.Evaluate(plant, plant.Count, ResolveRoot, farmPlan);
            var dReaffirm = gate.Evaluate(plant, plant.Count, ResolveRoot, farmPlan);
            Check(d1.Hold && dAfterClear.Hold && !dReaffirm.Hold && !gate.HasWarned,
                "FRC3 Clear re-arms confirmation and pending warning persists cleanly across retry delays without TTL re-hold");
        }

        // FRC4: Non-root keep_seeds, non-seed crop objects, in-plan crops, non-plant modes, empty item pass; mode="" explicit RootSeed holds
        {
            var gate = new FarmRootConfirmGate();
            var nonRootKeep = new List<PlanStep> { new PlanStep("farm", "GrubKapokSeed", 3, "farm", -1, -1, "plant") };
            var nonSeedPlant = new List<PlanStep> { new PlanStep("farm", "RootPlant", 3, "farm", -1, -1, "plant") };
            var inPlan = new List<PlanStep> { new PlanStep("farm", "HeartBerrySeed", 3, "farm", -1, -1, "plant") };
            var harvest = new List<PlanStep> { new PlanStep("farm", "RootSeed", 3, "farm", -1, -1, "harvest") };
            var water = new List<PlanStep> { new PlanStep("farm", "RootSeed", 3, "farm", -1, -1, "water") };
            var hoe = new List<PlanStep> { new PlanStep("farm", "RootSeed", 3, "farm", -1, -1, "hoe") };
            var fill = new List<PlanStep> { new PlanStep("farm", "RootSeed", 3, "farm", -1, -1, "fill") };
            var emptyItem = new List<PlanStep> { new PlanStep("farm", "", 3, "farm", -1, -1, "plant") };
            var rootInPlan = new BasePlanFarm { Total = 4 };
            rootInPlan.Crops.Add(new BasePlanCrop { Seed = "RootSeed", Tiles = 4 });
            var rootPlant = new List<PlanStep> { new PlanStep("farm", "rootseed", 3, "farm", -1, -1, "plant") };
            var emptyModeRoot = new List<PlanStep> { new PlanStep("farm", "RootSeed", 3, "farm", -1, -1, "") };

            Check(!gate.Evaluate(nonRootKeep, 1, ResolveRoot, farmPlan).Hold
                  && !gate.Evaluate(nonSeedPlant, 1, ResolveRoot, farmPlan).Hold
                  && !gate.Evaluate(inPlan, 1, ResolveRoot, farmPlan).Hold
                  && !gate.Evaluate(harvest, 1, ResolveRoot, farmPlan).Hold
                  && !gate.Evaluate(water, 1, ResolveRoot, farmPlan).Hold
                  && !gate.Evaluate(hoe, 1, ResolveRoot, farmPlan).Hold
                  && !gate.Evaluate(fill, 1, ResolveRoot, farmPlan).Hold
                  && !gate.Evaluate(emptyItem, 1, ResolveRoot, farmPlan).Hold
                  && !gate.Evaluate(rootPlant, 1, ResolveRoot, rootInPlan).Hold
                  && gate.Evaluate(emptyModeRoot, 1, ResolveRoot, farmPlan).Hold,
                "FRC4 non-root keep_seeds, non-seed objects, in-plan crops (incl. case mismatch), non-plant modes, and empty item pass; empty mode RootSeed holds");
        }

        // FRC5: No natural-language text scraping bypass — out-of-plan RootSeed holds once and executes on reaffirmation without blocking
        {
            var gate = new FarmRootConfirmGate();
            var plant = new List<PlanStep> { new PlanStep("farm", "RootSeed", 3, "farm", -1, -1, "plant") };
            var d1 = gate.Evaluate(plant, 1, ResolveRoot, farmPlan);
            var d2 = gate.Evaluate(plant, 1, ResolveRoot, farmPlan);
            Check(d1.Hold && d1.Reason.Contains("호스트 요청") && !d2.Hold && !gate.HasWarned,
                "FRC5 out-of-plan RootSeed holds once with host-request guidance and passes unconditionally on reaffirmation");
        }

        // FRC6: Structural zero-tiles entry in farm_plan.Crops does not exempt confirmation; positive tiles does
        {
            var gate = new FarmRootConfirmGate();
            var zeroTilesPlan = new BasePlanFarm { Total = 8 };
            zeroTilesPlan.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 8 });
            zeroTilesPlan.Crops.Add(new BasePlanCrop { Seed = "RootSeed", Tiles = 0 });
            var plant = new List<PlanStep> { new PlanStep("farm", "RootSeed", 2, "farm", -1, -1, "plant") };
            Check(gate.Evaluate(plant, 1, ResolveRoot, zeroTilesPlan).Hold,
                "FRC6 zero-tiles farm_plan.Crops entry does not structurally exempt RootSeed confirmation");
        }

        // FRC7: AIFarmPlanFacts.Report marks root-spreading keep_seeds when predicate is given and keeps default overload byte-identical
        {
            string plain = AIFarmPlanFacts.Report(farmPlan);
            string tagged = AIFarmPlanFacts.Report(farmPlan, RootPredicate);
            Check(plain == "밭 계획 16칸: HeartBerrySeed 8칸, CarrockSeed 8칸 · 상자에 남길 씨앗 RootSeed, GrubKapokSeed"
                  && tagged == "밭 계획 16칸: HeartBerrySeed 8칸, CarrockSeed 8칸 · 상자에 남길 씨앗 RootSeed(큰 뿌리 번식), GrubKapokSeed",
                "FRC7 AIFarmPlanFacts.Report annotates root-spreading keep_seeds with predicate and keeps default output unchanged");
        }

        // FRC8: Alternating multiple root seeds accumulates warned set and bounds re-asks per round (no infinite re-ask loop)
        {
            var gate = new FarmRootConfirmGate();
            var sRoot = new List<PlanStep> { new PlanStep("farm", "RootSeed", 2, "farm", -1, -1, "plant") };
            var sCoral = new List<PlanStep> { new PlanStep("farm", "CoralRootSeed", 2, "farm", -1, -1, "plant") };
            var sGleam = new List<PlanStep> { new PlanStep("farm", "GleamRootSeed", 2, "farm", -1, -1, "plant") };
            var sExtra = new List<PlanStep> { new PlanStep("farm", "ExtraRootSeed", 2, "farm", -1, -1, "plant") };

            var a1 = gate.Evaluate(sRoot, 1, ResolveRoot, farmPlan);
            var a2 = gate.Evaluate(sCoral, 1, ResolveRoot, farmPlan);
            var a3BackToRoot = gate.Evaluate(sRoot, 1, ResolveRoot, farmPlan);
            Check(a1.Hold && a2.Hold && !a3BackToRoot.Hold && !gate.HasWarned,
                "FRC8a alternating RootSeed -> CoralRootSeed -> RootSeed keeps RootSeed warned and allows turn 3 immediately");

            var b1 = gate.Evaluate(sRoot, 1, ResolveRoot, farmPlan);
            var b2 = gate.Evaluate(sCoral, 1, ResolveRoot, farmPlan);
            var b3 = gate.Evaluate(sGleam, 1, ResolveRoot, farmPlan);
            var b4Cap = gate.Evaluate(sExtra, 1, ResolveRoot, farmPlan);
            Check(b1.Hold && b2.Hold && b3.Hold && !b4Cap.Hold && !gate.HasWarned,
                "FRC8b distinct root seed sequence hits MaxReasksPerRound cap and allows instead of looping");
        }
    }
}
