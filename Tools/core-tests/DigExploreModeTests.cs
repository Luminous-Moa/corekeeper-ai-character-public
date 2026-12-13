using System;
using System.Collections.Generic;

public static class DigExploreModeTests
{
    public static void Run()
    {
        TestExplorePlanContract();
        TestExperienceKey();
        TestBlindRules();
        TestExploreStepPriority();
        TestMoveRunWaitAndSwitchGuard();
        TestDeepTierBoostAndWallTally();
    }

    static void TestExplorePlanContract()
    {
        var omitted = new PlanStep("explore", null, 0);
        var emptyMode = new PlanStep("explore", null, 0, mode: "");
        var nullTextMode = new PlanStep("explore", null, 0, mode: "null");
        var digMode = new PlanStep("explore", null, 0, mode: "dig");
        var badMode = new PlanStep("explore", null, 0, mode: "fast");
        var withSecond = new PlanStep("explore", null, 0, mode: "dig", second: "x");
        var badTypeMode = new PlanStep("explore", null, 0, mode: AILifeGoalForm.InvalidSelector);
        var badTypeSecond = new PlanStep("explore", null, 0, second: AILifeGoalForm.InvalidSelector);

        Program.Check(
            omitted.Mode == null && AILifeGoalForm.Check(omitted) == null
            && emptyMode.Mode == null && AILifeGoalForm.Check(emptyMode) == null
            && nullTextMode.Mode == null && AILifeGoalForm.Check(nullTextMode) == null
            && digMode.Mode == "dig" && AILifeGoalForm.Check(digMode) == null && digMode.Text == "explore mode=dig",
            "DIGEX-1 AILifeGoalForm.Check: accepts explore with omitted/empty/'null'/'dig' mode");

        Program.Check(
            AILifeGoalForm.Check(badMode) != null
            && AILifeGoalForm.Check(withSecond) != null
            && AILifeGoalForm.Check(badTypeMode) != null
            && AILifeGoalForm.Check(badTypeSecond) != null,
            "DIGEX-2 AILifeGoalForm.Check: rejects unknown explore mode, second, and invalid selector types");
    }

    static void TestExperienceKey()
    {
        Program.Check(
            AIGoalKinds.ExperienceKey(GoalKind.Explore, "", false) == "explore"
            && AIGoalKinds.ExperienceKey(GoalKind.Explore, "", false, null) == "explore"
            && AIGoalKinds.ExperienceKey(GoalKind.Explore, "", false, "") == "explore"
            && AIGoalKinds.ExperienceKey(GoalKind.Explore, "", false, "dig") == "explore:dig",
            "DIGEX-3 ExperienceKey: separates explore from explore:dig");
    }

    static void TestBlindRules()
    {
        var pDig = MoveBlindRules.EffectiveParams(MoveRunParams.Default, false, unlimitedWalls: true);
        var pNorm = MoveBlindRules.EffectiveParams(MoveRunParams.Default, false, unlimitedWalls: false);
        var pDisabled = new MoveRunParams { DigBlindMaxWalls = 0, DigBlindMaxFills = 0, DigPendingWaitSeconds = 3.5f };
        var pWatchDig = MoveBlindRules.EffectiveParams(pDisabled, true, unlimitedWalls: true);

        Program.Check(
            pDig != MoveRunParams.Default
            && pDig.DigBlindUnlimitedWalls
            && !MoveRunParams.Default.DigBlindUnlimitedWalls
            && !pNorm.DigBlindUnlimitedWalls
            && pWatchDig.DigBlindUnlimitedWalls
            && pWatchDig.DigBlindMaxWalls == MoveRunParams.DefaultDigBlindMaxWalls
            && pWatchDig.DigBlindMaxFills == MoveRunParams.DefaultDigBlindMaxFills
            && Math.Abs(pWatchDig.DigPendingWaitSeconds - 3.5f) < 0.001f,
            "DIGEX-4 EffectiveParams: preserves MoveRunParams.Default immutability across alternating members and watch recovery");

        Program.Check(
            MoveBlindRules.Reachable(0, 0, 120, 0, pDig)
            && MoveBlindRules.Reachable(0, 0, 60, 60, pDig)
            && !MoveBlindRules.Reachable(0, 0, 121, 0, pDig)
            && !MoveBlindRules.Reachable(0, 0, 120, 0, pNorm),
            "DIGEX-5 Reachable: unlimited walls uses 120-tile Manhattan bound");

        Program.Check(
            MoveBlindRules.WayNo(17, 0, 20, pDig, pureWallEnd: true) == null
            && MoveBlindRules.WayNo(17, 1, 20, pDig, pureWallEnd: true) != null
            && MoveBlindRules.WayNo(17, 0, 20, pDig, pureWallEnd: false) != null
            && MoveBlindRules.WayNo(0, 17, 20, pDig, pureWallEnd: true) != null
            && MoveBlindRules.WayNo(17, 0, 98, pDig, pureWallEnd: true) != null,
            "DIGEX-6 WayNo: unlimited walls applies only to pure wall ends with 0 fills while keeping fill and walk caps");

        Program.Check(
            MoveBlindRules.FrontierJobStale(1, 1, false, false, 10, 10, false, true)
            && MoveBlindRules.FrontierJobStale(1, 1, false, false, 10, 10, true, false)
            && !MoveBlindRules.FrontierJobStale(1, 1, false, false, 10, 10, true, true)
            && !MoveBlindRules.FrontierCacheValid(true, 1, 1, false, false, 10, 10, false, true)
            && !MoveBlindRules.FrontierCacheValid(true, 1, 1, false, false, 10, 10, true, false)
            && MoveBlindRules.FrontierCacheValid(true, 1, 1, false, false, 10, 10, true, true),
            "DIGEX-7 FrontierJobStale/FrontierCacheValid: invalidates on both normal->dig and dig->normal switches");
    }

    static void TestExploreStepPriority()
    {
        var P = new MoveRunParams();
        var fDig = new MoveRunFacts { Step = GoalKind.Explore, Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, DigMode = true };

        var walkShort = new MoveRunRow { Kind = "explore", Key = "travel:area:1:4,0", ExKey = "exit:4,0", X = 4, Y = 0, Path = 17, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 21, FY = 0 };
        var pureWallMass = new MoveRunRow { Kind = "dig", Key = "dig:12,0", ExKey = "dig:12,0", X = 12, Y = 0, DigOut = true, Blind = true, DigWall = true, HasFill = false, EstSeconds = 15f };
        var fastFill = new MoveRunRow { Kind = "dig", Key = "dig:5,0", ExKey = "dig:5,0", X = 5, Y = 0, DigOut = true, Blind = true, DigWall = false, HasFill = true, EstSeconds = 2f };
        var thinObservedWall = new MoveRunRow { Kind = "dig", Key = "dig:3,0", ExKey = "dig:3,0", X = 3, Y = 0, DigMark = AIExploreJudge.DigNew, Blind = false, DigWall = true, HasFill = false, EstSeconds = 15f };

        // DigMode=true with PreferDig=false and PreferDig=true: pure wall mass beats short open walk and faster mixed fill dig
        var st1 = new MoveRunState(101);
        var p1 = st1.Decide(new List<MoveRow> { walkShort, pureWallMass }, fDig, P);
        var st2 = new MoveRunState(102) { PreferDig = true };
        var p2 = st2.Decide(new List<MoveRow> { walkShort, fastFill, pureWallMass }, fDig, P);
        Program.Check(
            p1.Index == 1 && p1.Rule == "M-못본곳파기"
            && p2.Index == 2 && p2.Rule == "M-못본곳파기",
            $"DIGEX-8 ExploreStep DigMode priority: pure wall mass wins over open walk and faster mixed fill (PreferDig=false:{p1.Rule}, PreferDig=true:{p2.Rule} idx={p2.Index})");

        // DigMode=true: pure wall mass (15s) beats fast fill (2s) and walk (10s); without pure wall mass, fast fill (2s) beats walk (10s)
        var walk10s = new MoveRunRow { Kind = "explore", Key = "travel:area:1:4,0", ExKey = "exit:4,0", X = 4, Y = 0, Path = 57, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 61, FY = 0 };
        var p3 = new MoveRunState(103).Decide(new List<MoveRow> { walk10s, pureWallMass, fastFill }, fDig, P);
        var p4 = new MoveRunState(104).Decide(new List<MoveRow> { walk10s, fastFill }, fDig, P);
        Program.Check(
            p3.Index == 1 && p3.Rule == "M-못본곳파기"
            && p4.Index == 1 && p4.Rule == "M-못본곳파기",
            $"DIGEX-9 ExploreStep fill contrast: with pure wall picks wall ({p3.Index}), without pure wall picks fast fill ({p4.Index})");

        // DigMode=true: thin observed wall (Blind=false, 15s) does NOT beat open walk (3s)
        var p5 = new MoveRunState(105).Decide(new List<MoveRow> { walkShort, thinObservedWall }, fDig, P);
        Program.Check(
            p5.Index == 0 && p5.Rule == "M-걸어서새곳",
            $"DIGEX-10 ExploreStep observed wall: thin observed wall falls back to normal open walk ({p5.Rule})");
    }

    static void TestMoveRunWaitAndSwitchGuard()
    {
        var P = new MoveRunParams();
        MoveRunRow ExitRow(int path) => new MoveRunRow { Kind = "explore", Key = "travel:area:1:4,0", ExKey = "exit:4,0", X = 4, Y = 0, Path = path, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 4 + path, FY = 0 };
        MoveRunRow ContRow() => new MoveRunRow { Kind = "continue", Key = "continue", ExKey = "continue" };
        MoveRunRow WaitRow() => new MoveRunRow { Kind = "wait", Key = "wait", ExKey = "wait" };
        MoveRunRow PureWallRow(float est) => new MoveRunRow { Kind = "dig", Key = "dig:12,0", ExKey = "dig:12,0", X = 12, Y = 0, DigOut = true, Blind = true, DigWall = true, HasFill = false, EstSeconds = est };
        MoveRunRow FillBlindRow(float est) => new MoveRunRow { Kind = "dig", Key = "dig:12,0", ExKey = "dig:12,0", X = 12, Y = 0, DigOut = true, Blind = true, DigWall = false, HasFill = true, EstSeconds = est };

        // 1) Idle BlindPending wait: holds within 2s (Nothing=false, Replan=false), falls back to walk after 2s
        var stIdle = new MoveRunState(201);
        var fPend0 = new MoveRunFacts { Step = GoalKind.Explore, Now = 10.0f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, DigMode = true, BlindPending = true };
        var fPend1 = new MoveRunFacts { Step = GoalKind.Explore, Now = 11.5f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, DigMode = true, BlindPending = true };
        var fPend2 = new MoveRunFacts { Step = GoalKind.Explore, Now = 12.1f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, DigMode = true, BlindPending = true };
        var pw0 = stIdle.Decide(new List<MoveRow> { ExitRow(10), WaitRow() }, fPend0, P);
        var pw1 = stIdle.Decide(new List<MoveRow> { ExitRow(10), WaitRow() }, fPend1, P);
        var pw2 = stIdle.Decide(new List<MoveRow> { ExitRow(10), WaitRow() }, fPend2, P);
        Program.Check(
            pw0.Rule == "M-채굴후보대기" && pw0.Index == 1 && !pw0.Nothing && !pw0.Replan
            && pw1.Rule == "M-채굴후보대기" && pw1.Index == 1 && !pw1.Nothing && !pw1.Replan
            && pw2.Rule == "M-걸어서새곳" && pw2.Index == 0 && pw2.Why.Contains("대기 상한"),
            $"DIGEX-11 BlindPending idle wait: t0={pw0.Rule}, t1.5={pw1.Rule}, t2.1={pw2.Rule} why={pw2.Why}");

        // 1b) AwayAt resets _digWaitSince so wait restarts cleanly after interruption
        var stAway = new MoveRunState(206);
        var pa0 = stAway.Decide(new List<MoveRow> { ExitRow(10), WaitRow() }, new MoveRunFacts { Step = GoalKind.Explore, Now = 10.0f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, DigMode = true, BlindPending = true }, P);
        stAway.AwayAt(11.5f);
        var pa1 = stAway.Decide(new List<MoveRow> { ExitRow(10), WaitRow() }, new MoveRunFacts { Step = GoalKind.Explore, Now = 12.5f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, DigMode = true, BlindPending = true }, P);
        var pa2 = stAway.Decide(new List<MoveRow> { ExitRow(10), WaitRow() }, new MoveRunFacts { Step = GoalKind.Explore, Now = 14.6f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, DigMode = true, BlindPending = true }, P);
        Program.Check(
            pa0.Rule == "M-채굴후보대기"
            && pa1.Rule == "M-채굴후보대기"
            && pa2.Rule == "M-걸어서새곳" && pa2.Why.Contains("대기 상한"),
            $"DIGEX-11b AwayAt resets dig wait timer: t10={pa0.Rule}, afterAway t12.5={pa1.Rule}, t14.6={pa2.Rule}");

        // 2) Running travel with cont>=0 (PreferDig=true reaches wait guard): takes cont during wait, falls back after 2s
        var stRun = new MoveRunState(202) { PreferDig = true };
        var fRunPend0 = new MoveRunFacts { Step = GoalKind.Explore, Now = 20.0f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, DigMode = true, BlindPending = true, RunningKey = "travel:area:1:9,9" };
        var fRunPend1 = new MoveRunFacts { Step = GoalKind.Explore, Now = 21.0f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, DigMode = true, BlindPending = true, RunningKey = "travel:area:1:9,9" };
        var fRunPend2 = new MoveRunFacts { Step = GoalKind.Explore, Now = 22.5f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, DigMode = true, BlindPending = true, RunningKey = "travel:area:1:9,9" };
        var pr0 = stRun.Decide(new List<MoveRow> { ContRow(), ExitRow(10) }, fRunPend0, P);
        var pr1 = stRun.Decide(new List<MoveRow> { ContRow(), ExitRow(10) }, fRunPend1, P);
        var pr2 = stRun.Decide(new List<MoveRow> { ContRow(), ExitRow(10) }, fRunPend2, P);
        Program.Check(
            pr0.Rule == "M-채굴후보대기" && pr0.Index == 0 && !pr0.Nothing && !pr0.Replan
            && pr1.Rule == "M-채굴후보대기" && pr1.Index == 0 && !pr1.Nothing && !pr1.Replan
            && pr2.Rule == "M-걸어서새곳" && pr2.Index == 1,
            $"DIGEX-12 BlindPending travelRuns wait: t0={pr0.Rule}({pr0.Index}), t1={pr1.Rule}({pr1.Index}), t2.5={pr2.Rule}({pr2.Index})");

        // 3) Early switch guard: DigMode=true blocks switch on pure wall mass; identical rows/timestamp with DigMode=false switches
        var stDigHold = new MoveRunState(203);
        stDigHold.Decide(new List<MoveRow> { PureWallRow(10f) }, new MoveRunFacts { Step = GoalKind.Explore, Now = 0f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, DigMode = true }, P);
        var pHold = stDigHold.Decide(new List<MoveRow> { ContRow(), ExitRow(6) }, new MoveRunFacts { Step = GoalKind.Explore, Now = 3f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, DigMode = true, RunningKey = "dig:12,0" }, P);

        var stNormSw = new MoveRunState(204);
        stNormSw.Decide(new List<MoveRow> { PureWallRow(10f) }, new MoveRunFacts { Step = GoalKind.Explore, Now = 0f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, DigMode = false }, P);
        var pSw = stNormSw.Decide(new List<MoveRow> { ContRow(), ExitRow(6) }, new MoveRunFacts { Step = GoalKind.Explore, Now = 3f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, DigMode = false, RunningKey = "dig:12,0" }, P);

        // 4) Fill blind dig is NOT blocked from early switch even in DigMode=true
        var stFillSw = new MoveRunState(205);
        stFillSw.Decide(new List<MoveRow> { FillBlindRow(10f) }, new MoveRunFacts { Step = GoalKind.Explore, Now = 0f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, DigMode = true }, P);
        var pFillSw = stFillSw.Decide(new List<MoveRow> { ContRow(), ExitRow(6) }, new MoveRunFacts { Step = GoalKind.Explore, Now = 3f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, DigMode = true, RunningKey = "dig:12,0" }, P);

        Program.Check(
            pHold.Rule == "M-탐험계속" && pHold.Index == 0 && pHold.Why.Contains("[채굴 모드: 벽 덩어리 굴착 유지(열린 길 조기 전환 차단)]")
            && pSw.Rule == "M-걸어서새곳" && pSw.Index == 1
            && pFillSw.Rule == "M-걸어서새곳" && pFillSw.Index == 1,
            $"DIGEX-13 Early switch guard: digWallHold={pHold.Rule}, normalControl={pSw.Rule}, fillSwitch={pFillSw.Rule}");
    }

    static void TestDeepTierBoostAndWallTally()
    {
        int SimDigOut(bool digMode, (bool isWall, int fills)[] direct, (bool isWall, int fills)[] deep, int choiceCap = 2)
        {
            int added = 0, addedWallMass = 0, tier0Added = 0;
            for (int tier = 0; tier < 2; tier++)
            {
                if (tier == 1 && !MoveBlindRules.ShouldEnterDeepTier(digMode, added, addedWallMass, deep.Length)) break;
                bool bonusOnly = MoveBlindRules.IsPureWallBonusTier(tier, digMode, tier0Added);
                var ends = tier == 0 ? direct : deep;
                foreach (var e in ends)
                {
                    if (bonusOnly ? addedWallMass >= 1 : added >= choiceCap) break;
                    if (bonusOnly && (!e.isWall || e.fills > 0)) continue;
                    added++;
                    if (e.isWall && e.fills == 0) addedWallMass++;
                }
                if (tier == 0) tier0Added = added;
            }
            return added;
        }

        int mixedOnly = SimDigOut(digMode: true,
            direct: new[] { (true, 1) },
            deep: new[] { (true, 1) });
        int twoMixedPlusPure = SimDigOut(digMode: true,
            direct: new[] { (true, 1), (true, 1) },
            deep: new[] { (true, 1), (true, 0), (true, 0) });
        int emptyDirectFallback = SimDigOut(digMode: true,
            direct: Array.Empty<(bool, int)>(),
            deep: new[] { (true, 1), (false, 1), (true, 0) });

        Program.Check(
            !MoveBlindRules.ShouldEnterDeepTier(digMode: false, added: 2, addedWallMass: 0, deepCount: 3)
            && MoveBlindRules.ShouldEnterDeepTier(digMode: true, added: 2, addedWallMass: 0, deepCount: 3)
            && !MoveBlindRules.ShouldEnterDeepTier(digMode: true, added: 2, addedWallMass: 1, deepCount: 3)
            && MoveBlindRules.IsPureWallBonusTier(tier: 1, digMode: true, tier0Added: 1)
            && !MoveBlindRules.IsPureWallBonusTier(tier: 1, digMode: true, tier0Added: 0)
            && !MoveBlindRules.IsPureWallBonusTier(tier: 1, digMode: false, tier0Added: 1)
            && mixedOnly == 1
            && twoMixedPlusPure == 3
            && emptyDirectFallback == 2,
            $"DIGEX-14 Deep-tier pure-wall bonus: mixedOnly={mixedOnly} (exp 1), twoMixedPlusPure={twoMixedPlusPure} (exp 3), emptyDirectFallback={emptyDirectFallback} (exp 2)");

        Program.Check(
            MoveBlindRules.ShouldSetFrontierPending(true, true, digMode: true)
            && !MoveBlindRules.ShouldSetFrontierPending(true, true, digMode: false)
            && !MoveBlindRules.ShouldSetFrontierPending(true, true),
            "DIGEX-14b ShouldSetFrontierPending: digMode forces urgent frontier pending even when open walk and judge dig exist");

        int finished = 5;
        int runningTotal = MoveBlindRules.DigExploreTotalWalls(finished, currentWalls: 3, currentRunning: true);
        finished += 3;
        int endedTotal = MoveBlindRules.DigExploreTotalWalls(finished, currentWalls: 3, currentRunning: false);
        Program.Check(
            runningTotal == 8 && endedTotal == 8,
            $"DIGEX-15 Cumulative wall count: running={runningTotal}, ended={endedTotal} (no double-count)");
    }
}
