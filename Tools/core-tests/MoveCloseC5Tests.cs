using System;
using System.Collections.Generic;
using System.IO;

public static class MoveCloseC5Tests
{
    static void Check(bool ok, string what) => Program.Check(ok, "MVC5 " + what);
    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    public static void Run()
    {
        SharedEnemyPredicateBranches();
        MoveAndGatherDifferencesPreserved();
        ConstantDefaultsAndNonDefaultOverrides();
        SharedPredicateAndConstantWiring();
    }

    static void SharedEnemyPredicateBranches()
    {
        // EnemyDist < 0 never triggers even with OneHitEnemy or Careful
        var noEnemy = new StepRow { EnemyDist = -1f, OneHitEnemy = true };
        bool negOk = !StepScriptState.RowNearEnemy(noEnemy, careful: false, dangerTiles: 8f)
            && !StepScriptState.RowNearEnemy(noEnemy, careful: true, dangerTiles: 8f)
            && !StepScriptState.RowNearEnemy(null, careful: true, dangerTiles: 8f);

        // OneHitEnemy branch triggers regardless of Careful or distance beyond dangerTiles
        var oneHit = new StepRow { EnemyDist = 15f, OneHitEnemy = true };
        bool oneHitOk = StepScriptState.RowNearEnemy(oneHit, careful: false, dangerTiles: 8f)
            && StepScriptState.RowNearEnemy(oneHit, careful: true, dangerTiles: 8f);

        // Careful + DangerTiles boundary branch
        var atEdge = new StepRow { EnemyDist = 8f, OneHitEnemy = false };
        var outside = new StepRow { EnemyDist = 8.1f, OneHitEnemy = false };
        bool carefulOk = !StepScriptState.RowNearEnemy(atEdge, careful: false, dangerTiles: 8f)
            && StepScriptState.RowNearEnemy(atEdge, careful: true, dangerTiles: 8f)
            && !StepScriptState.RowNearEnemy(outside, careful: true, dangerTiles: 8f);

        Check(negOk && oneHitOk && carefulOk,
            $"RowNearEnemy branches (neg={negOk}, oneHit={oneHitOk}, careful={carefulOk})");
    }

    static void MoveAndGatherDifferencesPreserved()
    {
        // MoveRunState preserves skipping stop_action while avoiding normal rows near enemies
        var mp = new MoveRunParams { AvoidSeconds = 25f, DangerTiles = 8f };
        var mst = new MoveRunState(1);
        var stopRow = new MoveRunRow { Kind = "stop_action", Key = "stop_action", ExKey = "stop_action", EnemyDist = 2f, OneHitEnemy = true };
        var exitHot = new MoveRunRow
        {
            Kind = "explore", Key = "travel:area:1:10,0", ExKey = "exit:10,0",
            ExitMark = AIExploreJudge.ExitNew, Dist = 4f, Path = 4, X = 10f, Y = 0f, HasFrontier = true, FX = 14f, FY = 0f,
            EnemyDist = 3f, OneHitEnemy = true,
        };
        var exitSafe = new MoveRunRow
        {
            Kind = "explore", Key = "travel:area:1:-10,0", ExKey = "exit:-10,0",
            ExitMark = AIExploreJudge.ExitNew, Dist = 6f, Path = 6, X = -10f, Y = 0f, HasFrontier = true, FX = -14f, FY = 0f,
            EnemyDist = -1f,
        };
        var mf = new MoveRunFacts { Now = 10f, Hp = 100, MaxHp = 100, X = 0f, Y = 0f, Way = new AIWayMemory() };
        var mPick = mst.Decide(new MoveRow[] { stopRow, exitHot, exitSafe }, mf, mp);
        bool moveOk = !mst.Excluded("stop_action", 10f)
            && mst.Excluded("exit:10,0", 10f)
            && !mst.Excluded("exit:10,0", 10f + 25f + 1f)
            && mPick.Index == 2;
        Check(moveOk, "MoveRunState uses RowNearEnemy, skips stop_action, and excludes enemy-adjacent exit for AvoidSeconds");

        // GatherScriptState preserves _fightOut recording under Careful and immediate restore once HP recovers past FleeHpEnd
        var gp = new GatherScriptParams { AvoidSeconds = 40f, DangerTiles = 8f, FightAvoidTiles = 10f, FleeHpStart = 0.35f, FleeHpEnd = 0.50f };
        var gst = new GatherScriptState(1);
        var fightRow = new GatherRow
        {
            Kind = "mine", Key = "mine:5,0", ExKey = "mine:5,0", Progress = true, Dist = 5f, HasPos = true, X = 5f, Y = 0f,
            EnemyDist = -1f, FightDist = 4f,
        };
        var enemyRow = new GatherRow
        {
            Kind = "mine", Key = "mine:6,0", ExKey = "mine:6,0", Progress = true, Dist = 6f, HasPos = true, X = 6f, Y = 0f,
            EnemyDist = 3f, OneHitEnemy = false, FightDist = -1f,
        };
        var waitRow = new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" };

        // At low HP (30/100 <= FleeHpStart): Careful activates; both fightRow (nearFight) and enemyRow (nearEnemy) are excluded
        var gfLow = new GatherFacts { Now = 10f, Hp = 30, MaxHp = 100, X = 0f, Y = 0f, Way = new AIWayMemory() };
        gst.Decide(new[] { fightRow, enemyRow, waitRow }, gfLow, gp);
        bool bothExcludedLow = gst.Careful && gst.Excluded("mine:5,0", 11f) && gst.Excluded("mine:6,0", 11f);

        // At recovered HP (60/100 >= FleeHpEnd) at t=15 (< 10+40): Careful clears, _fightOut restores mine:5,0 while mine:6,0 stays excluded
        var fightRowClear = new GatherRow
        {
            Kind = "mine", Key = "mine:5,0", ExKey = "mine:5,0", Progress = true, Dist = 5f, HasPos = true, X = 5f, Y = 0f,
            EnemyDist = -1f, FightDist = -1f,
        };
        var enemyRowClear = new GatherRow
        {
            Kind = "mine", Key = "mine:6,0", ExKey = "mine:6,0", Progress = true, Dist = 6f, HasPos = true, X = 6f, Y = 0f,
            EnemyDist = -1f, FightDist = -1f,
        };
        var gfHigh = new GatherFacts { Now = 15f, Hp = 60, MaxHp = 100, X = 0f, Y = 0f, Way = new AIWayMemory() };
        var gPick = gst.Decide(new[] { fightRowClear, enemyRowClear, waitRow }, gfHigh, gp);
        bool gatherOk = bothExcludedLow
            && !gst.Careful
            && !gst.Excluded("mine:5,0", 15f)
            && gst.Excluded("mine:6,0", 15f)
            && gPick.Index == 0;
        Check(gatherOk, "GatherScriptState preserves _fightOut restore on recovery while keeping nearEnemy exclusion until AvoidSeconds");
    }

    static void ConstantDefaultsAndNonDefaultOverrides()
    {
        var wm = WayMemoryParams.Default;
        var sp = new StepScriptParams();
        var mr = MoveRunParams.Default;
        var gs = GatherScriptParams.Default;
        var cs = CraftScriptParams.Default;

        bool defaultsMatch = wm.FailSeconds == 45f && wm.StallSeconds == 60f && wm.ThingSeconds == 120f
            && wm.HeadLostSeconds == 120f && wm.BlindNearSeconds == 90f
            && wm.FarmSeconds == 120f && wm.FarmAgainSeconds == 600f && wm.PlanNoneSeconds == 180f
            && sp.FailExcludeSeconds == wm.FailSeconds && mr.FailExcludeSeconds == wm.FailSeconds
            && gs.FailExcludeSeconds == wm.FailSeconds && cs.FailExcludeSeconds == wm.FailSeconds
            && sp.StallExcludeSeconds == wm.StallSeconds && mr.StallExcludeSeconds == wm.StallSeconds
            && gs.StallExcludeSeconds == wm.StallSeconds && cs.StallExcludeSeconds == wm.StallSeconds
            && mr.LoopExcludeSeconds == wm.ThingSeconds && gs.LoopExcludeSeconds == wm.ThingSeconds
            && mr.HeadDropSeconds == wm.HeadLostSeconds && gs.HeadDropSeconds == wm.HeadLostSeconds
            && MoveBlindRules.FailedSeconds == wm.BlindNearSeconds;
        Check(defaultsMatch, "WayMemoryParams defaults and script/blind mirrored time constants match with unchanged values");

        // Non-default FailExcludeSeconds = 17s shifts expiry boundary to t=27s (before default 45s)
        var customMove = new MoveRunParams { FailExcludeSeconds = 17f };
        var moveSt = new MoveRunState(1) { CommitKey = "exit:4,0", CommitRunKey = "travel:area:1:4,0" };
        moveSt.NoteEnd("travel:area:1:4,0", 1, "길 막힘", 10f, customMove);
        var exitRow = new MoveRunRow
        {
            Kind = "explore", Key = "travel:area:1:4,0", ExKey = "exit:4,0",
            ExitMark = AIExploreJudge.ExitNew, Dist = 4f, Path = 4, X = 4f, Y = 0f, HasFrontier = true, FX = 8f, FY = 0f,
        };
        var waitMove = new MoveRunRow { Kind = "wait", Key = "wait", ExKey = "wait" };
        var pBefore = moveSt.Decide(new MoveRow[] { exitRow, waitMove }, new MoveRunFacts { Now = 26.9f, Hp = 100, MaxHp = 100, Way = new AIWayMemory() }, customMove);
        var pAt = moveSt.Decide(new MoveRow[] { exitRow, waitMove }, new MoveRunFacts { Now = 27f, Hp = 100, MaxHp = 100, Way = new AIWayMemory() }, customMove);
        bool failOverrideOk = moveSt.Excluded("exit:4,0", 26.9f) && pBefore.Index != 0
            && !moveSt.Excluded("exit:4,0", 27f) && pAt.Index == 0;
        Check(failOverrideOk, "Non-default FailExcludeSeconds (17s) expires exactly at t=27s before 45s default");

        // Non-default StallExcludeSeconds = 23s shifts GatherScriptState stall expiry boundary to t=43s (before default 60s)
        var customGather = new GatherScriptParams { StallExcludeSeconds = 23f, StallSeconds = 5f, StallStepGapSeconds = 1f, MinHoldSeconds = 1f };
        var gatherSt = new GatherScriptState(1);
        var oreRow = new GatherRow { Kind = "mine", Key = "mine:3,0", ExKey = "mine:3,0", Progress = true, Dist = 3f, HasPos = true, X = 3f, Y = 0f };
        var waitGather = new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" };
        // Start at t=10 -> commit mine:3,0
        gatherSt.Decide(new[] { oreRow, waitGather }, new GatherFacts { Now = 10f, Hp = 100, MaxHp = 100, Way = new AIWayMemory() }, customGather);
        // Stall at t=20 (10s >= StallSeconds 5s) -> excludes mine:3,0 for 23s (until t=43)
        gatherSt.Decide(new[] { oreRow, waitGather }, new GatherFacts { Now = 20f, Hp = 100, MaxHp = 100, RunningKey = "mine:3,0", Way = new AIWayMemory() }, customGather);
        var gBefore = gatherSt.Decide(new[] { oreRow, waitGather }, new GatherFacts { Now = 42.9f, Hp = 100, MaxHp = 100, Way = new AIWayMemory() }, customGather);
        var gAt = gatherSt.Decide(new[] { oreRow, waitGather }, new GatherFacts { Now = 43f, Hp = 100, MaxHp = 100, Way = new AIWayMemory() }, customGather);
        bool stallOverrideOk = gatherSt.Excluded("mine:3,0", 42.9f) && gBefore.Index != 0
            && !gatherSt.Excluded("mine:3,0", 43f) && gAt.Index == 0;
        Check(stallOverrideOk, "Non-default StallExcludeSeconds (23s) expires exactly at t=43s before 60s default");

        // Non-default LoopExcludeSeconds = 31s shifts dead-end exclusion expiry boundary to t=41s (before default 120s)
        var customLoop = new MoveRunParams { LoopExcludeSeconds = 31f };
        var loopSt = new MoveRunState(1);
        var deadRow = new MoveRunRow
        {
            Kind = "explore", Key = "travel:area:1:9,0", ExKey = "exit:9,0",
            ExitMark = AIExploreJudge.ExitKnown, DeadEnd = true, Dist = 4f, Path = 4, X = 9f, Y = 0f,
        };
        loopSt.Decide(new MoveRow[] { deadRow, waitMove }, new MoveRunFacts { Now = 10f, Hp = 100, MaxHp = 100, Way = new AIWayMemory() }, customLoop);
        bool loopOverrideOk = loopSt.Excluded("exit:9,0", 40.9f) && !loopSt.Excluded("exit:9,0", 41f);
        Check(loopOverrideOk, "Non-default LoopExcludeSeconds (31s) expires exactly at t=41s before 120s default");

        // Non-default WayMemoryParams (FailSeconds=19, StallSeconds=29) drives AIWayMemory expiry boundaries (29s/39s) directly
        var customWm = new WayMemoryParams { FailSeconds = 19f, StallSeconds = 29f };
        var mem = new AIWayMemory(customWm);
        var failPlace = WayPlace.Choice("walk:1,2", (1, 2));
        var stallPlace = WayPlace.Choice("walk:3,4", (3, 4));
        mem.Note(failPlace, WayReason.Failed, "", new WayEvidence(), 0, "fail", 10f, 1000);
        mem.Note(stallPlace, WayReason.Stall, "", new WayEvidence(), 0, "stall", 10f, 1000);
        WayFail fRec = null, sRec = null;
        foreach (var r in mem.Live) { if (r.Reason == WayReason.Failed) fRec = r; else if (r.Reason == WayReason.Stall) sRec = r; }
        bool wmOverrideOk = fRec != null && sRec != null
            && Math.Abs(mem.ReleaseIn(fRec, 10f) - 19f) < 0.01f
            && mem.ReleaseIn(fRec, 28.9f) > 0f && mem.ReleaseIn(fRec, 29f) <= 0f
            && Math.Abs(mem.ReleaseIn(sRec, 10f) - 29f) < 0.01f
            && mem.ReleaseIn(sRec, 38.9f) > 0f && mem.ReleaseIn(sRec, 39f) <= 0f;
        Check(wmOverrideOk, "Non-default WayMemoryParams (19s/29s) expires at exact boundaries (29s/39s)");
    }

    static void SharedPredicateAndConstantWiring()
    {
        string step = Src("Core/AIStepScript.cs");
        string moveScript = Src("Core/AIMoveScript.cs");
        string moveRun = Src("Core/AIMoveRun.cs");
        string gather = Src("Core/AIGatherScript.cs");
        string blind = Src("Core/AIMoveBlind.cs");

        bool predicateWired = step.Contains("public static bool RowNearEnemy(StepRow r, bool careful, float dangerTiles)")
            && moveRun.Contains("bool nearEnemy = RowNearEnemy(r, P);")
            && gather.Contains("bool nearEnemy = RowNearEnemy(r, P);")
            && !moveRun.Contains("r.OneHitEnemy || Careful && r.EnemyDist <= P.DangerTiles")
            && !gather.Contains("r.OneHitEnemy || Careful && r.EnemyDist <= P.DangerTiles");

        bool constantsWired = step.Contains("public float FailExcludeSeconds = WayMemoryParams.Default.FailSeconds;")
            && step.Contains("public float StallExcludeSeconds = WayMemoryParams.Default.StallSeconds;")
            && moveScript.Contains("LoopExcludeSeconds = WayMemoryParams.Default.ThingSeconds")
            && moveScript.Contains("HeadDropSeconds = WayMemoryParams.Default.HeadLostSeconds")
            && blind.Contains("FailedSeconds = WayMemoryParams.DefaultBlindNearSeconds;")
            && moveScript.Contains("HeadMatchTiles = 8f")
            && moveScript.Contains("public float HeadAgainTiles = 3f;")
            && blind.Contains("public const int ClusterTiles = 6;");

        Check(predicateWired && constantsWired,
            $"Shared predicate and constant references wired in Core (predicate={predicateWired}, constants={constantsWired})");
    }
}
