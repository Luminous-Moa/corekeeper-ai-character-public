// InRangeFarTests (IRF): in-range PlanNone stays active when queried from outside the decision window,
// re-checks when moved inside the window, does not persist when recorded outside, and wires chest paths cleanly.
using System;
using System.IO;
using System.Text.RegularExpressions;

public static class InRangeFarTests
{
    static void Check(bool ok, string what) => Program.Check(ok, what);

    public static void Run()
    {
        Irf1_InRangePlanNoneSurvivesOutsideWindow();
        Irf2_InRangePlanNoneRechecksInsideWindow();
        Irf3_OutOfRangePlanNoneDoesNotSurviveMove();
        Irf4_ChestWiringAndContracts();
    }

    static void Irf1_InRangePlanNoneSurvivesOutsideWindow()
    {
        var me = new GatherWayTests.Here();
        var mem = new AIWayMemory();
        me.M.T = 10f;
        me.M.B = (20, 16); // distance 11 <= 40 (inside window) to chest (31,16)
        mem.NotePlanNone(me, 31, 16, "목표 쪽 도구 부족 벽 22개", "chest:31,16", (20, 16), false, 1);

        // Move far outside window (124 tiles away)
        me.M.T = 20f;
        me.M.B = (155, 16);
        bool outFlag = mem.PlanNoneOut(me, 31, 16, false, out var rec);
        var tiles = mem.PlanNoneTiles(me, false);
        var askCode = mem.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "dig", Key = "chest:31,16", HasTile = true, X = 31, Y = 16 }, me);
        var askNamed = mem.AskChoice(WayChooser.Named, new WayChoiceAsk { Kind = "dig", Key = "chest:31,16", HasTile = true, X = 31, Y = 16 }, me);

        Check(outFlag && rec != null && rec.Ev.InRange
              && tiles.Contains((31, 16))
              && askCode.Skip && askCode.Rec != null
              && !askNamed.Skip && askNamed.Kind == WayVerdictKind.UseWithFact && askNamed.Rec != null,
            $"IRF1 in-range PlanNone survives outside window: out={outFlag}, tiles={tiles.Contains((31, 16))}, code={askCode.Kind}, named={askNamed.Kind}");
    }

    static void Irf2_InRangePlanNoneRechecksInsideWindow()
    {
        var me = new GatherWayTests.Here();
        var mem = new AIWayMemory();
        me.M.T = 10f;
        me.M.B = (20, 16); // inside window to (31,16)
        mem.NotePlanNone(me, 31, 16, "목표 쪽 도구 부족 벽 22개", "chest:31,16", (20, 16), false, 1);

        // Move to another spot STILL inside window (chebyshev 15 <= 40, but moved > 6 tiles from (20,16))
        me.M.T = 20f;
        me.M.B = (46, 16);
        bool outFlag = mem.PlanNoneOut(me, 31, 16, false, out _);
        var askCode = mem.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "dig", Key = "chest:31,16", HasTile = true, X = 31, Y = 16 }, me);

        Check(!outFlag && !askCode.Skip,
            $"IRF2 in-range PlanNone re-checks when moved to another spot inside window: out={outFlag}, codeSkip={askCode.Skip}");
    }

    static void Irf3_OutOfRangePlanNoneDoesNotSurviveMove()
    {
        var me = new GatherWayTests.Here();
        var mem = new AIWayMemory();
        me.M.T = 10f;
        me.M.B = (100, 16); // distance 69 > 40 (outside window)
        mem.NotePlanNone(me, 31, 16, "목표 쪽 막힘", "chest:31,16", (100, 16), false, 1);

        // Move past scaled distance threshold (> max(6, 69/8=8.6)) while still outside window
        me.M.T = 20f;
        me.M.B = (120, 16);
        bool outFlag = mem.PlanNoneOut(me, 31, 16, false, out _);
        var askCode = mem.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "dig", Key = "chest:31,16", HasTile = true, X = 31, Y = 16 }, me);

        Check(!outFlag && !askCode.Skip,
            $"IRF3 out-of-range PlanNone (InRange=false) does not survive move: out={outFlag}, codeSkip={askCode.Skip}");
    }

    static string NoComments(string s) => Regex.Replace(s.Replace("\r\n", "\n"), @"//[^\n]*|/\*[\s\S]*?\*/", "");

    static void Irf4_ChestWiringAndContracts()
    {
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string bas = File.ReadAllText(Path.Combine(scripts, "AIBase.cs")).Replace("\r\n", "\n");
        string inv = File.ReadAllText(Path.Combine(scripts, "AIInventory.cs")).Replace("\r\n", "\n");
        string tgt = File.ReadAllText(Path.Combine(scripts, "AIWayLayer.Targets.cs")).Replace("\r\n", "\n");
        string facts = File.ReadAllText(Path.Combine(scripts, "AIWayLayer.Facts.cs")).Replace("\r\n", "\n");

        bool noPartialInBaseOrInv = !NoComments(bas).Contains(".partial") && !NoComments(inv).Contains(".partial");

        int notFoundStore = bas.IndexOf("AIChestWay.NotFound(m.tile, AIBody.TileOf(pos), why);", StringComparison.Ordinal);
        int skipStore = bas.IndexOf("if (!designated && AIWayLayer.Memory.SkipPartialPlanNone(m.tile, plan)) continue;", StringComparison.Ordinal);
        bool storeOrder = notFoundStore >= 0 && skipStore > notFoundStore;

        int notFoundTake = bas.IndexOf("AIChestWay.NotFound(c.tile, AIBody.TileOf(pos), w);", StringComparison.Ordinal);
        int skipTake = bas.IndexOf("if (AIWayLayer.Memory.SkipPartialPlanNone(c.tile, plan)) { noRoute = false;", StringComparison.Ordinal);
        bool takeOrder = notFoundTake >= 0 && skipTake > notFoundTake;

        bool designatedCheck = bas.Contains("bool designated = AIChestSort.StoreNamesPlace(g.where, baseWords);")
            && bas.Contains("AIWayLayer.Memory.InRangePlanNoneNote(m.tile)");
        bool invDelegate = inv.Contains("return AIWayLayer.Facts.ErrandRouteWords(world, player, memory.tile, plan);");
        bool targetGuards = tgt.Contains("InRangePlanNone(")
            && tgt.Contains("m != null && !me.InRange(t.x, t.y)")
            && tgt.Contains("WayWords.InRangePlanNoneLine(");
        bool factsNote = facts.Contains("Memory.InRangePlanNoneNote(chestTile)");

        Check(noPartialInBaseOrInv && storeOrder && takeOrder && designatedCheck && invDelegate && targetGuards && factsNote,
            $"IRF4 chest wiring: noPartial={noPartialInBaseOrInv}, storeOrder={storeOrder}, takeOrder={takeOrder}, designated={designatedCheck}, invDelegate={invDelegate}, targetGuards={targetGuards}, factsNote={factsNote}");
    }
}
