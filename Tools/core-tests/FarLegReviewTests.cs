using System;
using System.Collections.Generic;

// farleg 검수 반영 (review-farleg.md 재현 장면 A·B·C): the front gate (Core AIWindowLeg.FrontJob) on the reviewer's three worlds. Only the
// API that 19d5c52c already had (FrontJob(start, lo, hi, target, dist, parent, hint, classify), Result.Found / Tile) is used, so this file
// also builds against that commit — where all three fail (impl-6-farleg.md 검수 반영: run on a copy of 19d5c52c).
public static class FarLegReviewTests
{
    static AIWindowLeg.Gate Front(Func<int, int, int> cost, Func<int, int, AIWindowLeg.Block> kind, (int x, int y) start, (int x, int y) target, AILegHint hint = null)
    {
        var lo = AIWindowLeg.Lo(start, AIWindowLeg.Radius); var hi = AIWindowLeg.Hi(start, AIWindowLeg.Radius);
        var job = new AITunnelSearch.FindJob(start, target, lo, hi, cost);
        while (!job.Step(int.MaxValue)) { }
        var fj = new AIWindowLeg.FrontJob(start, lo, hi, target, job.TryDistance, job.ParentOf, hint, (x, y) => kind(x, y));
        while (!fj.Step(32)) { }
        return fj.Result;
    }

    public static void Run()
    {
        // ---------------------------------------------------------------- A (검수 M1): a pocket's end against unseen ground's end
        {
            // a corridor y 0, x -2..30, shut by tool-short walls all round (the end (31,0) too); a branch north at x 10 to y 25, east to
            // x 20 — past it (x > 20, y ≥ 20) unseen ground. The target (200,0)
            var open = new HashSet<(int, int)>();
            for (int x = -2; x <= 30; x++) open.Add((x, 0));
            for (int y = 1; y <= 25; y++) open.Add((10, y));
            for (int x = 10; x <= 20; x++) open.Add((x, 25));
            Func<int, int, bool> unseen = (x, y) => x > 20 && y >= 20;
            var g = Front((x, y) => open.Contains((x, y)) ? 1 : -1, (x, y) => unseen(x, y) ? AIWindowLeg.Block.Unknown : AIWindowLeg.Block.ToolShort, (0, 0), (200, 0));
            Program.Check(g.Found && g.Tile == (20, 25),
                $"REV-A (검수 M1). the end of a pocket shut by tool-short walls ((30,0): closer, but nothing goes on past it) comes after the end that touches unseen ground: the gate {g.Tile} (19d5c52c: (30,0), then 'no closer way' there)");
        }
        // ---------------------------------------------------------------- B (검수 H2): more than 64 better candidates whose ways drift
        {
            // start (0,0), target (100,0): a dead end straight on (x -17..5, y 0); a way 17 tiles back round ((-17, 0..5), then y 5 to
            // x 38) into a room x 20..38, y -20..5 — the room's 500 tiles score better, every way to them goes 17 past the start
            var open = new HashSet<(int, int)>();
            for (int x = -17; x <= 5; x++) open.Add((x, 0));
            for (int y = 0; y <= 5; y++) open.Add((-17, y));
            for (int x = -17; x <= 38; x++) open.Add((x, 5));
            for (int x = 20; x <= 38; x++) for (int y = -20; y <= 5; y++) open.Add((x, y));
            var g = Front((x, y) => open.Contains((x, y)) ? 1 : -1, (x, y) => AIWindowLeg.Block.Unknown, (0, 0), (100, 0));
            Program.Check(g.Found && g.Tile == (5, 0),
                $"REV-B (검수 H2). with more than 64 candidates scoring better whose ways all drift past +16, the checks go on past 64 (64 a round, not a cap) to the way that holds: {(g.Found ? g.Tile.ToString() : "none")} (19d5c52c: none — 'no closer way', checked 64)");
        }
        // ---------------------------------------------------------------- C (검수 M2): the gate just reached is the start — its taboo pushes nothing
        {
            // ahead x -5..6 on y 0; round the side (-5, 0..14) and (-5..8, 14). The last direction east; the taboo place (0,0) is where
            // this plan starts (the gate reached)
            var open = new HashSet<(int, int)>();
            for (int x = -5; x <= 6; x++) open.Add((x, 0));
            for (int y = 0; y <= 14; y++) open.Add((-5, y));
            for (int x = -5; x <= 8; x++) open.Add((x, 14));
            var hint = new AILegHint { LastDir = (5, 0) }; hint.Taboo.Add((0, 0));
            var g = Front((x, y) => open.Contains((x, y)) ? 1 : -1, (x, y) => AIWindowLeg.Block.Unknown, (0, 0), (100, 0), hint);
            var far = new AILegHint { LastDir = (5, 0) }; far.Taboo.Add((12, 0));   // a taboo place away from the start still pushes
            var g2 = Front((x, y) => open.Contains((x, y)) ? 1 : -1, (x, y) => AIWindowLeg.Block.Unknown, (0, 0), (100, 0), far);
            Program.Check(g.Found && g.Tile == (6, 0) && g2.Found && g2.Tile != (6, 0),
                $"REV-C (검수 M2). the taboo place the plan starts on (the gate just reached) does not push the candidates round it: {g.Tile} straight on (19d5c52c: (8,14) round the side); one away from the start still does ({g2.Tile})");
        }
    }
}
