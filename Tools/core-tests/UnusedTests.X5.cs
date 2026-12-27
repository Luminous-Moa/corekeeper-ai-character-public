// 안 쓰는 물건 정리 X5 (design.md 6장 · 2-7, 8-1 X5 '부르는 곳 + kgdump 대조'): the game reads of the gear facts (AIUnusedGearFacts.cs,
// AIShare.Unused.cs) — the Core parts by value (a plan's piece, the main value of a kind), the reads by where they are called and what they
// read (no game here; the kgdump comparison is /ai <member> unused facts in the 실기, 7-3).
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class UnusedTests
{
    public static void RunX5()
    {
        // ---- Core by value: what of a plan uses a piece (2-7 M4), the kind's main value word (6장)
        var left = new List<PlanStep> { new PlanStep("goto", null, 0, "base"), new PlanStep("give", "CopperSword", 1, "member:Gemini"), new PlanStep("craft", "TinMiningPick", 1, null) };
        var taken = new Dictionary<string, int> { ["WoodMiningPick"] = 1 };
        Check(AIUnusedGear.PlanUseOf("CopperSword", left, taken).Text == "남은 단계 give CopperSword" && AIUnusedGear.PlanUseOf("WoodMiningPick", left, taken).Text == "이번 계획 take가 꺼낸 WoodMiningPick"
            && AIUnusedGear.PlanUseOf("TinMiningPick", left, taken).Text == "" && AIUnusedGear.PlanUseOf("CopperSword", null, null).Text == "",
            "X5 a plan's piece: a give / equip / hold / place / store step left names it, or this plan's take took it out (a craft output is not 'used')");
        Check(AIUnusedGear.ValueWordOf("MeleeWeapon") == "피해" && AIUnusedGear.ValueWordOf("BeamWeapon") == "피해" && AIUnusedGear.ValueWordOf("MiningPick") == "캐기" && AIUnusedGear.ValueWordOf("Helm") == "방어"
            && AIUnusedGear.ValueWordOf("PantsArmor") == "방어" && AIUnusedGear.ValueWordOf("Ring") == "" && AIUnusedGear.ValueWordOf("Lantern") == "" && AIUnusedGear.ValueWordOf("Offhand") == "",
            "X5 the main value (6장): weapons damage, mining tools mining, armor armor; rings · lanterns · shields effects only");
        // ---- the reads (sources)
        string fx = BagTidyTests.Src("AIUnusedGearFacts.cs"), us = BagTidyTests.Src("AIShare.Unused.cs"), inv = BagTidyTests.Src("AIInventory.cs"), chat = BagTidyTests.Src("AIPlayerSpikeMod.Chat.cs");
        Check(fx.Contains("AIGameData.WeaponDamage(em, prefab, x.variation, out int dmg, out _)") && fx.Contains("ConditionID.MiningIncrease") && fx.Contains("ConditionID.ArmorIncrease")
            && fx.Contains("AIGameData.LevelEntity(em, prefab, x.variation, out int level)") && fx.Contains("AIGearState.MaxDurability(x)") && fx.Contains("GivesConditionsWhenEquippedBuffer"),
            "X5 one piece: the weapon damage at its level, MiningIncrease / ArmorIncrease from the equip conditions (level entity, else prefab), level, durability, the other effects");
        Check(fx.Contains("AIPlayerSpikeMod.Joined()") && fx.Contains("AIPlayerSpikeMod.ServerPlayerOf(a)") && fx.Contains("f.Unread.Add(a.Name)") && fx.Contains("AIInventory.SlotsFor(server, pl, SlotAct.Ledger)")
            && fx.Contains("using (AIFrameProf.S(\"unused.facts\"))") && !fx.Contains("AIBaseStock.ReadOne") && !fx.Contains("AIBaseStockReader.Read"),
            "X5 every joined AI member's bag and worn slots on the server World (not read: 모름), PERF section unused.facts, kept apart from the base stock reads (검수 3-2)");
        Check(fx.Contains("EntityQueryOptions.IncludeDisabledEntities") && fx.Contains("AIBaseStockReader.BaseOf(t.x, t.y) != mainId") && fx.Contains("var into = unused ? f.UnusedPieces : f.Pieces;") && fx.Contains("if (roles != null) f.ChestsRead.Add(key);"),
            "X5 the chests: the main base's (Disabled ones too, as the base stock reader), the [안 씀] chests' gear apart (for the ledger); read only when the roles are known");
        int cs = inv.IndexOf("internal static void ChosenSlots(", StringComparison.Ordinal);
        string chosen = cs > 0 ? inv.Substring(cs, inv.IndexOf('\n', cs) - cs) : "";
        Check(chosen.Contains("S.mining?.slot") && chosen.Contains("WeaponHand()?.slot") && !chosen.Contains("TryChosenHand"), "X5 the chosen hands read as recorded (TryChosenHand would forget a stale record — not called)");
        Check(us.Contains("equippedSlotIndex") && us.Contains("AIInventory.ChosenSlots(out int chosenMine, out int chosenWeapon)") && us.Contains("picks == 1") && us.Contains("melees == 1")
            && us.Contains("p.PlanUse = AIUnusedGear.PlanUseOf(p, left, taken, ") && us.Contains("AIPlanner.GearStepsLeft(false)") && BagTidyTests.Src("AIPlanner.Unused.cs").Contains("plan.StoppedRest") && us.Contains("PlanTakenNow()"),
            "X5 (2-7) the guards: the hand, the chosen hands, the only usable pick / melee; the plan pieces of the running and the stopped plan, PlanTaken");
        Check(chat.Contains("case \"unused\":") && chat.Contains("if (!AITestSwitches.ChestSortActive) goto default;") && chat.Contains("AIUnusedGearFacts.Command(server, _serverPlayer, parts)"),
            "X5 /ai <member> unused facts only while chest sorting is active (off: the default branch as before)");
        // who calls the reader: the command and (X6) the report — both behind ChestSortActive; 묶음 ③ X7a · X7b: the moves (AIPlanner.UnusedMove.cs · UnusedCarry.cs, behind ChestSortActive)
        var callers = new List<string>();
        foreach (var f in System.IO.Directory.GetFiles(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", System.IO.SearchOption.AllDirectories))
            if (!f.EndsWith("AIUnusedGearFacts.cs") && System.IO.File.ReadAllText(f).Contains("AIUnusedGearFacts.Read(")) callers.Add(System.IO.Path.GetFileName(f));
        Check(callers.All(c => c == "AIPlanner.Unused.cs" || c == "AIPlanner.UnusedMove.cs" || c == "AIPlanner.UnusedCarry.cs" || c == "AIGearSets.cs"), $"X5 the reader is called by the command, the report, the moves and the gear sets' chest take only ({string.Join(",", callers)})");
    }
}
