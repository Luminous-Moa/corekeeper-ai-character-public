using System;

public static class StaleObstacleTests
{
    public static void Run()
    {
        RestChangedBreakDetection();
        TargetGoneOutcomeAndCooldowns();
        AlreadyResolvedChecks();
    }

    private static void RestChangedBreakDetection()
    {
        var kinds = new[]
        {
            AITrip.RestTile.Open,
            AITrip.RestTile.Wall,
            AITrip.RestTile.Break,
            AITrip.RestTile.Open,
        };
        var walk = new[] { true, false, false, true };
        var wall = new[] { false, true, false, false };
        var brk = new[] { false, false, true, false };
        Func<int, AITrip.RestTile> planned = i => kinds[i];

        int allHold = AITrip.RestChanged(kinds.Length, planned, i => walk[i], i => wall[i], i => brk[i]);
        brk[2] = false;
        int breakGone = AITrip.RestChanged(kinds.Length, planned, i => walk[i], i => wall[i], i => brk[i]);
        brk[2] = true;
        wall[1] = false;
        int wallGone = AITrip.RestChanged(kinds.Length, planned, i => walk[i], i => wall[i], i => brk[i]);
        wall[1] = true;
        walk[3] = false;
        int openBlocked = AITrip.RestChanged(kinds.Length, planned, i => walk[i], i => wall[i], i => brk[i]);

        // Legacy 4-argument overload keeps ignoring RestTile.Break when no callback is supplied.
        walk[3] = true;
        int legacyOk = AITrip.RestChanged(kinds.Length, planned, i => walk[i], i => wall[i]);

        Program.Check(allHold == -1 && breakGone == 2 && wallGone == 1 && openBlocked == 3 && legacyOk == -1,
            $"STALE-1. AITrip.RestChanged detects gone RestTile.Break (all={allHold}, breakGone={breakGone}, wallGone={wallGone}, openBlocked={openBlocked}, legacy={legacyOk})");
    }

    private static void TargetGoneOutcomeAndCooldowns()
    {
        bool noPathClass = !AIOutcomes.NoPath(SkillEnd.TargetGone)
            && !AIOutcomes.NoPath(SkillEnd.None)
            && !AIOutcomes.NoPath(SkillEnd.Down)
            && !AIOutcomes.NoPath(SkillEnd.Killed)
            && AIOutcomes.NoPath(SkillEnd.NoPath)
            && AIOutcomes.NoPath(SkillEnd.Stuck)
            && AIOutcomes.NoPath(SkillEnd.Timeout);
        Program.Check(noPathClass, "STALE-2a. SkillEnd.TargetGone is not classified as AIOutcomes.NoPath");

        // GatherScriptState: TargetGone clears commit & HeadKey without FailRest or FailsInRow.
        var gp = new GatherScriptParams { RouteOrder = false, FailExcludeSeconds = 45f };
        var gs = new GatherScriptState(1);
        gs.CommitKey = "root:3,4";
        gs.CommitRunKey = "root:3,4";
        gs.CommitCat = GatherScriptState.CatTarget;
        gs.HeadKey = "root:3,4";
        gs.NoteEnd("root:3,4", 1, "그 칸에 큰 뿌리가 없음", 10f, gp, end: SkillEnd.TargetGone);
        bool gatherExempt = gs.FailsInRow == 0
            && !gs.Excluded("root:3,4", 11f)
            && gs.CommitRunKey == ""
            && gs.HeadKey == "";

        // Normal failure still applies FailRest and increments FailsInRow.
        gs.CommitKey = "root:3,5";
        gs.CommitRunKey = "root:3,5";
        gs.CommitCat = GatherScriptState.CatTarget;
        gs.NoteEnd("root:3,5", 1, "도구 부족", 12f, gp, end: SkillEnd.None);
        bool gatherNormalFails = gs.FailsInRow == 1 && gs.Excluded("root:3,5", 13f);
        Program.Check(gatherExempt && gatherNormalFails,
            $"STALE-2b. GatherScriptState.NoteEnd exempts TargetGone from FailRest/FailsInRow while keeping normal failure cooldowns (exempt={gatherExempt}, normal={gatherNormalFails})");

        // MoveRunState: TargetGone clears commit without FailRest.
        var mp = new MoveRunParams { FailExcludeSeconds = 45f };
        var ms = new MoveRunState(2);
        ms.CommitKey = "dig:5,6";
        ms.CommitRunKey = "dig:5,6";
        ms.CommitCat = MoveRunState.CatDest;
        ms.NoteEnd(new WalkEnd { RunKey = "dig:5,6", Reason = "그 칸에 큰 뿌리가 없음", End = SkillEnd.TargetGone }, 1, 20f, mp);
        bool moveExempt = !ms.Excluded("dig:5,6", 21f) && ms.CommitRunKey == "";

        ms.CommitKey = "dig:5,7";
        ms.CommitRunKey = "dig:5,7";
        ms.CommitCat = MoveRunState.CatDest;
        ms.NoteEnd(new WalkEnd { RunKey = "dig:5,7", Reason = "막힘", End = SkillEnd.NoPath }, 1, 22f, mp);
        bool moveNormalFails = ms.Excluded("dig:5,7", 23f);
        Program.Check(moveExempt && moveNormalFails,
            $"STALE-2c. MoveRunState.NoteEnd exempts TargetGone from FailRest while keeping normal failure cooldowns (exempt={moveExempt}, normal={moveNormalFails})");

        // FarmScriptState: TargetGone clears commit without FailRest.
        var fp = new FarmScriptParams { FailExcludeSeconds = 45f };
        var fs = new FarmScriptState(3);
        fs.CommitKey = "root:7,8";
        fs.CommitRunKey = "root:7,8";
        fs.NoteEnd("root:7,8", 1, "그 칸에 큰 뿌리가 없음", false, 30f, fp, SkillEnd.TargetGone);
        bool farmExempt = !fs.Excluded("root:7,8", 31f) && fs.CommitRunKey == "";

        fs.CommitKey = "root:7,9";
        fs.CommitRunKey = "root:7,9";
        fs.NoteEnd("root:7,9", 1, "도구 부족", false, 32f, fp, SkillEnd.None);
        bool farmNormalFails = fs.Excluded("root:7,9", 33f);
        Program.Check(farmExempt && farmNormalFails,
            $"STALE-2d. FarmScriptState.NoteEnd exempts TargetGone from FailRest while keeping normal failure cooldowns (exempt={farmExempt}, normal={farmNormalFails})");
    }

    private static void AlreadyResolvedChecks()
    {
        bool sealResolved = AIBaseWiden.SealAlreadyResolved(SkillEnd.TargetGone, false, isPlace: false)
            && !AIBaseWiden.SealAlreadyResolved(SkillEnd.None, false, isPlace: false)
            && !AIBaseWiden.SealAlreadyResolved(SkillEnd.None, true, isPlace: false)
            && AIBaseWiden.SealAlreadyResolved(SkillEnd.TargetGone, false, isPlace: true)
            && AIBaseWiden.SealAlreadyResolved(SkillEnd.None, true, isPlace: true)
            && !AIBaseWiden.SealAlreadyResolved(SkillEnd.None, false, isPlace: true);
        Program.Check(sealResolved, "STALE-3a. AIBaseWiden.SealAlreadyResolved handles TargetGone and already-walled place checks");

        var debt = new DigFillDebt();
        debt.Add(10, 20, 100, 1, "dig:10,20", DigFillWhyKind.WalkStopped, "test", placed: true);
        bool notResolved = !DigFillRules.DebtAlreadyResolved(SkillEnd.None)
            && !DigFillRules.DebtAlreadyResolved(SkillEnd.NoPath)
            && !debt.ResolveIfTargetGone(10, 20, SkillEnd.None)
            && debt.Has(10, 20)
            && debt.Items[0].Tries == 0;
        bool resolved = DigFillRules.DebtAlreadyResolved(SkillEnd.TargetGone)
            && debt.ResolveIfTargetGone(10, 20, SkillEnd.TargetGone)
            && !debt.Has(10, 20)
            && debt.Count == 0;
        Program.Check(notResolved && resolved, "STALE-3b. AIDigFill resolves owed cells on TargetGone without incrementing Tries");
    }
}
