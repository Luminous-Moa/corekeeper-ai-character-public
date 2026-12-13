using System;
using System.Collections.Generic;
using System.IO;

public static class UnequipScriptTests
{
    static string Src(string name) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
    static string Between(string s, string a, string b)
    {
        int i = s.IndexOf(a, StringComparison.Ordinal);
        if (i < 0) return "";
        if (string.IsNullOrEmpty(b)) return s.Substring(i);
        int j = s.IndexOf(b, i + a.Length, StringComparison.Ordinal);
        return j < 0 ? s.Substring(i) : s.Substring(i, j - i);
    }

    public static void Run()
    {
        OwnershipAndDecide();
        UnequipMetCombinations();
        WiringGuards();
    }

    static CraftFacts BaseFacts(GoalKind kind, UnequipBlockKind block = UnequipBlockKind.None, string why = "")
        => new CraftFacts
        {
            Step = kind,
            StepKey = "1:" + kind,
            Now = 10f,
            Hp = 100,
            MaxHp = 100,
            Hunger = 80,
            UnequipBlock = block,
            UnequipBlockWhy = why
        };

    static void OwnershipAndDecide()
    {
        Program.Check(CraftStepRules.It.Owns(GoalKind.Unequip) && ReferenceEquals(AIStepScripts.For(GoalKind.Unequip), CraftStepRules.It),
            "UNEQUIP 1a: CraftStepRules owns GoalKind.Unequip");

        var rows = new List<CraftRow>
        {
            new CraftRow { Kind = "wait", Key = "wait", ExKey = "wait" },
            new CraftRow { Kind = "inventory", Key = "inventory:unequip:50:12", ExKey = "inventory:unequip:50:12", Role = CraftRole.Direct }
        };
        var pick = new CraftScriptState(1).Decide(rows, BaseFacts(GoalKind.Unequip), CraftScriptParams.Default);
        Program.Check(!pick.Blocked && pick.Index == 1 && pick.Rule == "C8-바로" && pick.Why == "장비 해제 바로 줄",
            "UNEQUIP 1b: direct unequip row picked with C8-바로");

        var noRows = new List<CraftRow> { new CraftRow { Kind = "wait", Key = "wait", ExKey = "wait" } };
        var noRoom = new CraftScriptState(1).Decide(noRows, BaseFacts(GoalKind.Unequip, UnequipBlockKind.NoRoom), CraftScriptParams.Default);
        Program.Check(noRoom.Blocked && noRoom.BlockedWhy == "장비 해제할 빈 가방 칸이 없음" && noRoom.BlockedKind == StepWhy.RuleGap,
            "UNEQUIP 1c: NoRoom reports exact empty-slot block message");

        string staleWhy = "가방/파우치 축소로 물건이 떨어질 슬롯이 있음: 40";
        var rejected = new CraftScriptState(1).Decide(noRows, BaseFacts(GoalKind.Unequip, UnequipBlockKind.Rejected, staleWhy), CraftScriptParams.Default);
        Program.Check(rejected.Blocked && rejected.BlockedWhy == "장비 해제 거절: " + staleWhy && rejected.BlockedKind == StepWhy.RuleGap,
            "UNEQUIP 1d: Rejected reports Stale reason prefixed with 장비 해제 거절");

        var rejectedEmpty = new CraftScriptState(1).Decide(noRows, BaseFacts(GoalKind.Unequip, UnequipBlockKind.Rejected, ""), CraftScriptParams.Default);
        Program.Check(rejectedEmpty.Blocked && rejectedEmpty.BlockedWhy == "장비 해제할 빈 칸은 있으나 게임 규칙상 거절됨" && rejectedEmpty.BlockedKind == StepWhy.RuleGap,
            "UNEQUIP 1e: Rejected without detail falls back to generic rule-rejection message");

        var unreadable = new CraftScriptState(1).Decide(noRows, BaseFacts(GoalKind.Unequip, UnequipBlockKind.Unreadable), CraftScriptParams.Default);
        Program.Check(unreadable.Blocked && unreadable.BlockedWhy == "가방·장비 슬롯을 읽지 못해 해제할 수 없음" && unreadable.BlockedKind == StepWhy.RuleGap,
            "UNEQUIP 1f: Unreadable reports slot-read-failure block message");

        var generic = new CraftScriptState(1).Decide(noRows, BaseFacts(GoalKind.Unequip, UnequipBlockKind.None), CraftScriptParams.Default);
        Program.Check(generic.Blocked && generic.BlockedWhy == "장비 해제 바로 줄 없음" && generic.BlockedKind == StepWhy.RuleGap,
            "UNEQUIP 1g: None without direct row reports generic unequip block message");

        var equipPick = new CraftScriptState(1).Decide(rows, BaseFacts(GoalKind.Equip), CraftScriptParams.Default);
        var holdBlock = new CraftScriptState(1).Decide(noRows, BaseFacts(GoalKind.Hold), CraftScriptParams.Default);
        Program.Check(!equipPick.Blocked && equipPick.Why == "착용·들기 바로 줄" && holdBlock.Blocked && holdBlock.BlockedWhy == "착용·들기 바로 줄 없음",
            "UNEQUIP 1h: Equip and Hold messages remain byte-identical");
    }

    static void UnequipMetCombinations()
    {
        var emptyWorn = new List<HandItem>();
        var wornHelm = new List<HandItem> { new HandItem(50, "CopperHelm", 90, 90, "head", true) };
        var wornOtherSlot = new List<HandItem> { new HandItem(51, "CopperBreastArmor", 90, 90, "chest", false) };

        Program.Check(HandStepDone.UnequipMet(false, "CopperHelm", "head", 50, emptyWorn) == null
            && HandStepDone.UnequipMet(true, "CopperHelm", "head", 50, null) == null,
            "UNEQUIP 2a: unreadable gear or null list never falsely completes");

        Program.Check(HandStepDone.UnequipMet(true, "", "", -1, emptyWorn) == null
            && HandStepDone.UnequipMet(true, "", "null", -1, emptyWorn) == null,
            "UNEQUIP 2b: unspecified target never falsely completes");

        Program.Check(HandStepDone.UnequipMet(true, "CopperHelm", "", -1, wornHelm) == null
            && HandStepDone.UnequipMet(true, "", "head", -1, wornHelm) == null
            && HandStepDone.UnequipMet(true, "", "", 50, wornHelm) == null
            && HandStepDone.UnequipMet(true, "CopperHelm", "head", 50, wornHelm) == null,
            "UNEQUIP 2c: matching worn item prevents completion");

        Program.Check(HandStepDone.UnequipMet(true, "CopperHelm", "head", 50, wornOtherSlot) == "이미 착용 해제함: CopperHelm(head, 슬롯 50)"
            && HandStepDone.UnequipMet(true, "CopperHelm", "head", -1, wornOtherSlot) == "이미 착용 해제함: CopperHelm(head)"
            && HandStepDone.UnequipMet(true, "CopperHelm", "", 50, wornOtherSlot) == "이미 착용 해제함: CopperHelm(슬롯 50)"
            && HandStepDone.UnequipMet(true, "CopperHelm", "", -1, wornOtherSlot) == "이미 착용 해제함: CopperHelm"
            && HandStepDone.UnequipMet(true, "", "head", 50, wornOtherSlot) == "이미 착용 해제함: head(슬롯 50)"
            && HandStepDone.UnequipMet(true, "", "head", -1, wornOtherSlot) == "이미 착용 해제함: head"
            && HandStepDone.UnequipMet(true, "", "", 50, wornOtherSlot) == "이미 착용 해제함: 슬롯 50",
            "UNEQUIP 2d: all 7 combinations of item/where/slot produce exact completion text");
    }

    static void WiringGuards()
    {
        string menu = Src("AIInventoryMenu.cs");
        string goalDirect = Between(menu, "private static AICandidate GoalDirectLeaf(", "private static AICandidate GoalUnequipDirectLeaf(");
        string goalUnequip = Between(menu, "private static AICandidate GoalUnequipDirectLeaf(", "private static AICandidate GoalChestErrand(");
        string scriptDirect = Between(menu, "internal static AICandidate ScriptDirectLeaf(", "internal static AICandidate ScriptChestErrand(");
        Program.Check(goalDirect.Contains("if (g.kind == GoalKind.Unequip)")
            && goalDirect.Contains("return GoalUnequipDirectLeaf(world, player, currentKey, g);")
            && goalUnequip.Contains("AIInventory.MatchesUnequipGear(g, gear.slot, gear.name, item.value.objectID)")
            && goalUnequip.Contains("AIInventory.MenuMoves(world, player, player, item.slot, \"unequip\"")
            && scriptDirect.Contains("g.kind != GoalKind.Unequip"),
            "UNEQUIP 3a wiring: GoalDirectLeaf / GoalUnequipDirectLeaf / ScriptDirectLeaf support Unequip including item==None");

        string brain = Src("AIBrain.CraftScript.cs");
        string load = Between(brain, "switch (Goal.kind)", "catch (Exception e)");
        string roleOf = Between(brain, "private static string CraftRoleOf(", "private static void CraftMaterialFacts(");
        Program.Check(load.Contains("case GoalKind.Equip: case GoalKind.Hold: case GoalKind.Unequip:")
            && roleOf.Contains("case GoalKind.Equip: case GoalKind.Hold: case GoalKind.Unequip:")
            && roleOf.Contains("c.inventory.mode == \"unequip\""),
            "UNEQUIP 3b wiring: CraftScriptLoad and CraftRoleOf wire GoalKind.Unequip to Direct");

        string pick = Between(brain, "if (Goal.kind == GoalKind.Place)", "if (Goal.kind == GoalKind.Cook)");
        string inv = Src("AIInventory.cs");
        string unequipCs = Src("AIInventory.Unequip.cs");
        string menuGoalNow = Between(inv, "private static AIGoal MenuGoalNow(", "internal static int MenuRequestedCount(");
        string menuMovesUnequip = Between(inv, "case \"unequip\":", "case \"hold\":");
        string targetSlots = Between(unequipCs, "internal static List<int> UnequipTargetSlots(", "internal static string UnequipAlready(");
        string blockFact = Between(unequipCs, "internal static void UnequipBlockFact(", "");
        Program.Check(pick.Contains("if (Goal.kind == GoalKind.Unequip) AIInventory.UnequipBlockFact(server, player, Goal, out f.UnequipBlock, out f.UnequipBlockWhy);")
            && menuMovesUnequip.Contains("UnequipTargetSlots(world, player, sourceSlot)")
            && !menuMovesUnequip.Contains("CarriedSlots(world, player)")
            && menuGoalNow.Contains("MatchesUnequipGear(g, slot.slot, slot.name, move.beforeFrom.objectID)")
            && targetSlots.Contains("pouch.provider == sourceSlot")
            && blockFact.Contains("MatchesUnequipGear(g, gear.slot, gear.name, v.objectID)")
            && blockFact.Contains("UnequipTargetSlots(world, player, gearSlot)")
            && blockFact.Contains("Stale(world, player, move)"),
            "UNEQUIP 3c wiring: CraftScriptPick facts, shared MatchesUnequipGear, pouch self-slot exclusion, and Stale rejection");

        string goalDone = Between(inv, "public static bool GoalDone(World world, Entity player, out string note)", "public static string StallNote(");
        string handAlready = Between(inv, "internal static string HandAlready(", "public static string StallNote(");
        string unequipAlready = Between(unequipCs, "internal static string UnequipAlready(", "internal static void UnequipBlockFact(");
        Program.Check(goalDone.Contains("g.kind == GoalKind.Unequip")
            && handAlready.Contains("if (kind == GoalKind.Unequip) return UnequipAlready(world, player, item, where, slot);")
            && unequipAlready.Contains("HandStepDone.UnequipMet("),
            "UNEQUIP 3d wiring: GoalDone -> HandAlready -> UnequipAlready -> HandStepDone.UnequipMet");
    }
}
