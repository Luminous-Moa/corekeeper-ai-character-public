using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

// Named and scoped takes prefer known stock and keep missing observations separate from zero stock.
public static class StockNamedTests
{
    static string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");

    public static void RunNamed()
    {
        // the rule: only a take naming this very chest, not read inside, goes there to open it — the goal's rest (1 with no count)
        Program.Check(AIBaseStockTake.UnseenNamedTakeCount(true, false, 3, 0) == 3 && AIBaseStockTake.UnseenNamedTakeCount(true, false, 3, 1) == 2
                      && AIBaseStockTake.UnseenNamedTakeCount(true, false, 0, 0) == 1 && AIBaseStockTake.UnseenNamedTakeCount(true, false, 3, 3) == 0
                      && AIBaseStockTake.UnseenNamedTakeCount(true, true, 3, 0) == -1 && AIBaseStockTake.UnseenNamedTakeCount(false, false, 3, 0) == -1,
            "STK-named a take naming an unseen chest goes there for its rest (3, 2 after 1, 1 with no count, 0 met → no row); an opened chest or a chest it does not name: no such errand");
        var blocks = new ChestBlocks();
        string label = AIStockScope.TakeLabel("chest:42,2");
        blocks.Note(42, 2, "ScarletOre", -1, -1, 0, false, ChestBlock.Unknown());
        var before = blocks.Summary(false, label, 100);
        blocks.Note(42, 2, "ScarletOre", 0, -1, 100, true, new ChestBlock(StepWhy.NotInChest, "꺼낼 품목 없음"));
        var after = blocks.Summary(false, label, 100);
        Program.Check(before.Kind == StepWhy.ChestUnknown && !before.Words.Contains("재고 0개")
                      && after.Kind == StepWhy.NotInChest && after.Words.Contains("재고 0개") && after.Words.Contains("(42,2)")
                      && !after.Words.Contains("미확인"),
            "STK-named opening the chest replaces the unknown count with a confirmed zero: " + after.Words);
    }

    // the plan check on a take naming an unseen chest: no shortage is counted at it (what it holds is not known), so no preparation from
    // another chest stands in for it and no '계획 재료 부족 예상' goes up; a named chest read empty is short as before
    public static void RunNamedPlan()
    {
        PlanWorld W(bool unseen)
        {
            var w = new PlanWorld { TakeLabel = AIStockScope.TakeLabel };
            w.Chests.Add(new PlanChest { Key = "5,5", X = 5, Y = 5, Items = { ["ScarletOre"] = 9 } });
            if (unseen) w.Unseen.Add("42,2");
            w.Craft = (i, x) => null; w.Smelt = (o, x) => null;
            return w;
        }
        var take = new PlanStep("take", "ScarletOre", 3, "chest:42,2");
        var steps = new List<PlanStep> { take, new PlanStep("give", "ScarletOre", 3, "Luminous") };
        var f = AIPlanMaterials.Fill(steps, W(true));
        var q = new AIPlanQueue(); q.Set("llm:gemini#11", steps);
        foreach (var ins in f.Inserts) q.InsertFill(f, ins.before, ins.steps);
        Program.Check(!f.Inserted && f.Covered.Count == 0 && take.Covered == 0 && take.GoalCount == 3 && !f.Before.Short && AIPlanMaterials.ShortText(f.Before) == null
                      && AIPlanMaterials.LogLine(f) == "short: none" && q.Count == 2,
            "STK-named the plan check: a take naming an unseen chest is no shortage — no preparation from (5,5) stands in for it, the take goes to open (42,2), no '부족 예상': " + AIPlanMaterials.LogLine(f));
        var read = AIPlanMaterials.Fill(new List<PlanStep> { new PlanStep("take", "ScarletOre", 3, "chest:42,2") }, W(false));
        Program.Check(read.Before.Short && read.Before.Direct[0].Need == 3,
            "STK-named a named chest that is read (not unseen) and lacks the item is short as before");
        Program.Check(NoComments(Src("AIPlanner.Materials.cs")).Contains("if (!ch.Opened) { w.Unseen.Add($\"{ch.X},{ch.Y}\"); continue; }"),
            "STK-named the game side: the plan world lists the report's unseen chests (AIChestStock: no one read inside)");
    }

    public static void RunNamedWay()
    {
        var blocks = new ChestBlocks();
        const string reason = "뚫을 수 있는 길 없음: 목표 쪽 도구 부족 벽 16개";
        blocks.Note(42, 2, "ScarletOre", -1, -1, 0, false, new ChestBlock(StepWhy.ChestNoWay, reason, true));
        var failure = blocks.Summary(false, AIStockScope.TakeLabel("chest:42,2"), 100);
        var facts = new CraftFacts { Step = GoalKind.Take, StepKey = "take", Hp = 100, MaxHp = 100, Hunger = 80,
            ChestFailure = failure, ChestNoWay = true };
        var pick = new CraftScriptState(1).Decide(new List<CraftRow>(), facts, CraftScriptParams.Default);
        Program.Check(pick.BlockedKind == StepWhy.ChestNoWay && pick.MoveBlocked && pick.FacilityAccess
                      && pick.BlockedWhy.Contains(reason) && pick.BlockedWhy.Contains("(42,2)")
                      && pick.BlockedWhy.Contains("미확인") && !pick.BlockedWhy.Contains("재고 0개"),
            "STK-named the unobserved chest retains its route failure and an unknown count: " + pick.BlockedWhy);
    }
}
