using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

// 보고 사실 층 상자 재료 실기 고침: STK-named — a take naming one chest no one read inside goes there and opens it (있으면 꺼냄,
// 없으면 본 내용이 남고 막힘); a take with no where or a base where still never walks to a chest it does not know.
public static class StockNamedTests
{
    static string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");
    static string Body(string src, string head) { int i = src.IndexOf(head, StringComparison.Ordinal); if (i < 0) return ""; int j = src.IndexOf("\n    }\n", i, StringComparison.Ordinal); return j < 0 ? src.Substring(i) : src.Substring(i, j - i); }

    public static void RunNamed()
    {
        // the rule: only a take naming this very chest, not read inside, goes there to open it — the goal's rest (1 with no count)
        Program.Check(AIBaseStockTake.UnseenNamedTakeCount(true, false, 3, 0) == 3 && AIBaseStockTake.UnseenNamedTakeCount(true, false, 3, 1) == 2
                      && AIBaseStockTake.UnseenNamedTakeCount(true, false, 0, 0) == 1 && AIBaseStockTake.UnseenNamedTakeCount(true, false, 3, 3) == 0
                      && AIBaseStockTake.UnseenNamedTakeCount(true, true, 3, 0) == -1 && AIBaseStockTake.UnseenNamedTakeCount(false, false, 3, 0) == -1,
            "STK-named a take naming an unseen chest goes there for its rest (3, 2 after 1, 1 with no count, 0 met → no row); an opened chest or a chest it does not name: no such errand");
        // the game side: the goal chest's errand row (ChestErrand) uses the rule with the goal's own chest; the take naming no chest or a base
        // still offers only chests seen holding the item (ScriptChestErrand, PickedBaseErrand)
        string menu = NoComments(Src("AIInventoryMenu.cs"));
        string ce = Body(menu, "private static AICandidate ChestErrandCore(");
        Program.Check(ce.Contains("bool directNamed = !g.byCode && AIInventory.GoalChestWhere(store ? \"store\" : \"take\", out int2 goalTile) != null && math.all(goalTile == memory.tile);")
                      && ce.Contains("bool allowUnopened = directNamed || (visible == Entity.Null && memory.openedUnix == 0);")
                      && ce.Contains("int unseen = seen <= 0 ? AIBaseStockTake.UnseenNamedTakeCount(allowUnopened, confirmed, g.count, AIInventory.MovedForGoal(g)) : -1;")
                      && ce.Contains("if (seen <= 0 && unseen < 0) return null;"),
            "STK-named the goal chest's errand: a named unconfirmed chest (and unopened non-named chest) gets the take errand (walk, open, take what is there)");
        Program.Check(Body(menu, "internal static AICandidate ScriptChestErrand(").Contains("bool unopened = vis == Entity.Null && memory.openedUnix == 0;")
                      && Body(menu, "internal static AICandidate PickedBaseErrand(").Contains("bool unopened = vis == Entity.Null && memory.openedUnix == 0;")
                      && !NoComments(Src("Core/AICraftScript.cs")).Contains("C6-상자열어보기"),
            "STK-named non-named take tries holding chests first then unopened chests without a separate C6-상자열어보기 rule");
        // at the chest: less than the take wants takes nothing and says what is there (the errand's existing end); the chest is read then
        string inv = Src("AIInventory.cs");
        Program.Check(inv.Contains("if (has < _move.count)") && inv.Contains("기억 {(_move.errandRemembered >= 0 ? _move.errandRemembered + \"개\" : \"모름\")} → 지금 {has}개")
                      && inv.Contains("var seen = AIBase.NoteOpened(world, _errandBox);"),
            "STK-named at the chest: it is opened and read (NoteOpened); fewer than wanted → nothing taken, '기억 모름 → 지금 n개'");
        // after the look: the named chest is counted, so the block names it as seen — no '안을 모르는 상자' any more
        var seenChest = StockScopeTests.Chest(42, 2, "", true);
        var part = AIStockScope.Part(AIStockScope.TakeKey("chest:42,2"), AIStockScope.TakeLabel("chest:42,2"), new[] { seenChest }, true);
        string after = AIStockWords.TakeBlockNote(part.Label, part.Summed, "ScarletOre", false, false, null, null, part.Unseen);
        var unseenPart = AIStockScope.Part(AIStockScope.TakeKey("chest:42,2"), AIStockScope.TakeLabel("chest:42,2"), new[] { StockScopeTests.Chest(42, 2, "", false) }, true);
        string before = AIStockWords.TakeBlockNote(unseenPart.Label, unseenPart.Summed, "ScarletOre", false, false, null, null, unseenPart.Unseen);
        Program.Check(after == "꺼낼 상자(where chest:42,2) 1개에 ScarletOre 없음"
                      && before == "꺼낼 상자(where chest:42,2) 0개에 ScarletOre 없음; 안을 모르는 상자 1개((42,2))",
            "STK-named the block after opening says the chest was looked in (1개에 없음), not '안을 모르는 상자': " + after);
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

    // the block of a take naming an unseen chest with no way to it: the place is said with 'no way' and the walk's reason (no relative
    // time — why_ended); its way is asked once in the block (recorded when none is found)
    public static void RunNamedWay()
    {
        var u = StockScopeTests.Chest(42, 2, "", false);
        var part = AIStockScope.Part(AIStockScope.TakeKey("chest:42,2"), AIStockScope.TakeLabel("chest:42,2"), new[] { u }, true);
        var way = new ChestWay(true, 1700000000, true, 0, -3, "뚫을 수 있는 길 없음: 목표 쪽 도구 부족 벽 16개");
        string noWay = AIStockWords.TakeBlockNote(part.Label, part.Summed, "ScarletOre", false, false, null, null, part.Unseen, unseenWay: new Dictionary<string, ChestWay> { [u.Key] = way });
        string withWay = AIStockWords.TakeBlockNote(part.Label, part.Summed, "ScarletOre", false, false, null, null, part.Unseen);
        Program.Check(noWay == "꺼낼 상자(where chest:42,2) 0개에 ScarletOre 없음; 안을 모르는 상자 1개((42,2) 가는 길 없음 — (0,-3)에서 길 못 찾음(뚫을 수 있는 길 없음: 목표 쪽 도구 부족 벽 16개))"
                      && withWay == "꺼낼 상자(where chest:42,2) 0개에 ScarletOre 없음; 안을 모르는 상자 1개((42,2))"
                      && !Regex.IsMatch(noWay, "[0-9]+(초|분|시간) 전"),
            "STK-named the block of a named unseen chest with no way says so and why: " + noWay);
        string cs = NoComments(Src("AIBrain.CraftScript.cs"));
        Program.Check(cs.Contains("if (scope != null && AIInventory.GoalChestWhere(\"take\", out int2 named) != null)") && cs.Contains("var way = u.Way.NoWay ? u.Way : mem != null ? AIChestWay.Check(server, player, mem) : default(ChestWay);")
                      && cs.Contains("scope?.Unseen, unseenWay: unseenWay, seen: seen, nowUnix: nowUnix)"),
            "STK-named the game side: only the take's named unseen chest has its way asked (AIChestWay.Check records none found) in the block");
    }
}
