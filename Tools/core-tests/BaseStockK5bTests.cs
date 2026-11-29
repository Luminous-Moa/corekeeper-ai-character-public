using System;
using System.Collections.Generic;
using System.IO;

// 기지 자원 동기화 K5b 실기 고침 (2026-11-16, live-k5/live-k5b-result.md 결함 목록 N2 · N1): the take base that did not end at its count
// (N2) and the report's chest_ids that kept a base chest the table had dropped (N1). The rules are Core (AIBaseStockTake · AIBaseStock)
// and run here; the game files only ask them — their lines are pinned. Off (basestock.on missing) as before.
public static class BaseStockK5bTests
{
    static string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }

    public static void Run()
    {
        string menu = Src("AIInventoryMenu.cs"), inv = Src("AIInventory.cs");

        // K5B-N2 (P3r t=3167.0~3168.7): 'take Wood 2 base' took 2/2 at the table chest (-76,38) — Claude at (-77.0,36.9), 6 tiles off the
        // base centre (-81,32) — and GoalDone held it back ('명시한 기지 기준점에 아직 도착하지 않음': HomeArrive 0.7); the ① rules then
        // made the errand of the goal's 'rest' 0 = all seen (errand_take:-76,38:…:9), took 9 and ended blocked. Now with basestock.on a take
        // base is done where its count is met, and a met take gets no errand; a store keeps the arrival gate; off: both as before.
        {
            bool gate = AIBaseStockTake.BaseArrivalGates(true, true) == false        // on, take base: no centre gate (③-1 table chests)
                && !AIBaseStockTake.BaseArrivalGates(true, false)                   // 보관base-통합: a store base never waits for the core (on or off)
                && AIBaseStockTake.BaseArrivalGates(false, true) && !AIBaseStockTake.BaseArrivalGates(false, false)   // off: a take as before
                && AIBaseStockTake.BaseGate(true, true, false) && AIBaseStockTake.BaseGate(false, true, false)   // a take lists its chests at the core (on or off)
                && !AIBaseStockTake.BaseGate(true, false, false) && !AIBaseStockTake.BaseGate(false, false, false);   // a store lists them from anywhere
            bool count = AIBaseStockTake.ErrandTakeCount(true, 2, 2, 9) == 0         // P3r: 2/2 met — no second errand (was 9)
                && AIBaseStockTake.ErrandTakeCount(true, 2, 3, 9) == 0
                && AIBaseStockTake.ErrandTakeCount(true, 2, 0, 11) == 2              // the first errand: 2 of 11
                && AIBaseStockTake.ErrandTakeCount(true, 10, 2, 8) == 8              // P4: onward, the rest 8
                && AIBaseStockTake.ErrandTakeCount(true, 0, 0, 5) == 5               // no count: all seen
                && AIBaseStockTake.ErrandTakeCount(false, 2, 2, 9) == 9              // off: as before (left 0 → seen)
                && AIBaseStockTake.ErrandTakeCount(false, 2, 0, 11) == 2 && AIBaseStockTake.ErrandTakeCount(false, 10, 4, 3) == 3;
            string done = Body(inv, "public static bool GoalDone(World world, Entity player, out string note)");
            string errand = Body(menu, "private static AICandidate ChestErrand(");
            bool wired = done.Contains("if (g != null && (g.kind == GoalKind.Store || g.kind == GoalKind.Take) && !AtBaseFor(world, player, g.where, g.kind == GoalKind.Store, true)) { note = \"명시한 기지 기준점에 아직 도착하지 않음\"; return false; }")
                && inv.Contains("=> !IsBaseWhere(where) || !AIBaseStockTake.BaseGate(AITestSwitches.BaseStock, !store, forDone) || AIBase.ArrivedAtBase(world, player, out _);")
                && errand.Contains("int count = AIBaseStockTake.ErrandTakeCount(AITestSwitches.BaseStock, g.count, AIInventory.MovedForGoal(g), seen); if (count <= 0) return null;")
                && !errand.Contains("int count = left > 0 ? math.min(left, seen) : seen;")
                && errand.Contains("count = AIInventory.ShareTakeCap(memory.tile, it, seen, count); if (count <= 0) return null;");
            Program.Check(gate && count && wired,
                $"K5B-N2. take base with basestock.on: done where its count is met (no base-centre gate; a store never waits for the core — 보관base-통합), a met take gets no errand (2/2 → {AIBaseStockTake.ErrandTakeCount(true, 2, 2, 9)}, was 9); off as before{(gate ? "" : " — gate FAILED")}{(count ? "" : " — count FAILED")}{(wired ? "" : " — wiring FAILED")}");
        }

        // K5B-N1 (P2 t=2470.8 'gone chest:InventoryChest@-80,37' → ChatGPT r1~r11 chest_ids kept 'chest:-80,37 InventoryChest 공용, 안 열어
        // 봄' → 'store Wood 8 chest:-80,37' refused 3 times (t=2570.7·2596.0·2631.3) '알고 있는 상자 식별자가 아님'): the report's chest_ids
        // were the memory (OwnChests), the executor's ids KnownChests (a base chest the table has no row for left out). With basestock.on
        // chest_ids now carry only the memory chests the executor knows by tile; nothing is added (a table-only chest stays out); off: the
        // memory as before (the filter is not asked).
        {
            // ChatGPT's memory: A (-80,37) gone from the table, B (-76,38) a table chest, D (-87,55) outside the bases; the table also has C (-81,50)
            var memory = new List<(string id, int x, int y)> { ("A", -80, 37), ("B", -76, 38), ("D", -87, 55) };
            var known = new List<(int x, int y)> { (-76, 38), (-81, 50), (-87, 55) };   // KnownChests: the table's B · C, then D outside
            var got = AIBaseStock.ReportChests(memory, m => (m.x, m.y), known);
            string ids = string.Join(",", got.ConvertAll(m => m.id));
            bool rule = ids == "B,D" && AIBaseStock.ReportChests(memory, m => (m.x, m.y), null).Count == 0 && AIBaseStock.ReportChests<(string, int, int)>(null, m => (m.Item2, m.Item3), known).Count == 0;
            string report = Body(inv, "public static string ReportJson(World world, Entity player)");
            int own = report.IndexOf("var all = AIBase.OwnChests();", StringComparison.Ordinal), filter = report.IndexOf("if (AITestSwitches.BaseStock) all = AIBaseStock.ReportChests(all, c => (c.tile.x, c.tile.y), AIBase.KnownChests().ConvertAll(c => (c.tile.x, c.tile.y)));", StringComparison.Ordinal), split = report.IndexOf("var areas = AIChestAreas.Split(all, AIInventory.ChestTile, null);", StringComparison.Ordinal);
            bool wired = own > 0 && filter > own && split > filter
                && inv.Contains("return AIBase.KnownChests().Exists(c => where == $\"chest:{c.tile.x},{c.tile.y}\");");   // the executor's set the filter follows
            Program.Check(rule && wired,
                $"K5B-N1. chest_ids with basestock.on: the memory chests the executor knows (A gone from the table left out, D outside kept, table-only C not added: {ids}); off: the memory as before{(rule ? "" : " — rule FAILED")}{(wired ? "" : " — wiring FAILED")}");
        }
    }

    static string Body(string src, string head) { int i = src.IndexOf(head, StringComparison.Ordinal); if (i < 0) return ""; int j = src.IndexOf("\n    }\n", i, StringComparison.Ordinal); return j < 0 ? src.Substring(i) : src.Substring(i, j - i); }
}
