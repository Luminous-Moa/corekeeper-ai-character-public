// NoneScriptTests — unit and AST wiring checks for GoalKind.None reflex script and shared idle reflexes.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class NoneScriptTests
{
    static readonly NoneScriptParams P = NoneScriptParams.Default;

    static NoneRow Row(string kind, string key, float dist = 3f, bool edgeRepair = false, bool edgeOutside = false,
        bool ownGrave = false, bool heal = false, int healHp = 0, int hungerAdd = -1, int effSec = 0, float enemyDist = -1f, bool oneHit = false)
        => new NoneRow
        {
            Kind = kind,
            Key = key,
            ExKey = key,
            Dist = dist,
            EdgeRepair = edgeRepair,
            EdgeOutside = edgeOutside,
            OwnGrave = ownGrave,
            Heal = heal,
            HealHp = healHp,
            HungerAdd = hungerAdd,
            EffectSeconds = effSec,
            EnemyDist = enemyDist,
            OneHitEnemy = oneHit,
        };

    static NoneFacts Facts(float now = 10f, int hp = 100, int maxHp = 100, int hunger = 80,
        float enemyDist = -1f, bool oneHitNear = false, string runningKey = "")
        => new NoneFacts
        {
            Now = now,
            Hp = hp,
            MaxHp = maxHp,
            Hunger = hunger,
            EnemyDist = enemyDist,
            OneHitNear = oneHitNear,
            RunningKey = runningKey,
        };

    static List<NoneRow> L(params NoneRow[] rows) => new List<NoneRow>(rows);

    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");

    public static void Run()
    {
        RegistryAndWFields();
        PriorityAndRules();
        RepeatLoopGuard();
        F1IdleYieldAndRecovery();
        F2ReobserveAndCombatRecovery();
        F3GraveTriggerAndWatch();
        F4IssueConsumptionBoundaries();
        F5ExceptionSealing();
        Q2IdleNonInterference();
        EmergencyPotionDeferAndCooldown();
    }

    static void RegistryAndWFields()
    {
        var areaNames = StepAreaWiringTests.AreaNames();
        Program.Check(areaNames.Count == 6 && areaNames.IndexOf("none") == 5 && StepAreaWiringTests.OwnerOf(GoalKind.None) == "",
            "NONE registry: 'none' is the last of the 6 areas of _stepAreas and no area with rules owns GoalKind.None");
        Program.Check(NoneScriptParams.Default != null && NoneScriptParams.Default is StepScriptParams,
            "NONE params: NoneScriptParams.Default exists as a StepScriptParams");

        var ss = RoslynRules.Parse("AIBrain.StepScript.cs");
        var areaInits = ss.DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
            .Where(o => o.Initializer != null && RoslynRules.HasAssignmentTo(o.Initializer, "Name"))
            .ToList();
        var noneInit = areaInits.FirstOrDefault(o => RoslynRules.HasStringLiteral(o, "none", substring: false));
        Program.Check(noneInit != null
            && RoslynRules.HasAssignmentTo(noneInit, "InCharge")
            && RoslynRules.HasIdentifier(noneInit, "NoneScriptPickSafe")
            && RoslynRules.HasIdentifier(noneInit, "NoneScriptApply")
            && RoslynRules.HasIdentifier(noneInit, "NoneScriptFrame")
            && RoslynRules.HasIdentifier(noneInit, "NoneScriptEnded")
            && RoslynRules.HasIdentifier(noneInit, "NoneScriptDropPick")
            && RoslynRules.HasIdentifier(noneInit, "NoneIssueInCharge")
            && !RoslynRules.HasAssignmentTo(noneInit, "Load")
            && !RoslynRules.HasAssignmentTo(noneInit, "SuppressAfterBuildCheck")
            && !RoslynRules.HasAssignmentTo(noneInit, "Heartbeat")
            && !RoslynRules.HasAssignmentTo(noneInit, "KeepGoalDirect"),
            "NONE wiring: _stepAreas registers 'none' with Frame=NoneScriptFrame and without Load/SuppressAfterBuildCheck/Heartbeat/KeepGoalDirect");

        var farmInit = areaInits.FirstOrDefault(o => RoslynRules.HasStringLiteral(o, "farm", substring: false));
        Program.Check(farmInit != null
            && RoslynRules.HasAssignmentTo(farmInit, "HasPendingPick")
            && RoslynRules.HasIdentifier(farmInit, "_fsRuns")
            && areaInits.All(o => RoslynRules.HasAssignmentTo(o.Initializer, "HasPendingPick")),
            "NONE F6(a) wiring: every _stepAreas entry (including farm/_fsRuns) wires HasPendingPick");

        var wtable = AIWFields.Parse();
        string[] sFields =
        {
            "AIBrain.State._issueSeq",
            "AIBrain.State._heldFromNone",
            "AIBrain.State._heldNoneObsSeq",
            "AIBrain.State._heldNoneRev",
            "AIBrain.State._heldReflexPreempt",
            "AIBrain.State._reflexStart",
        };
        Program.Check(sFields.All(k => wtable.TryGetValue(k, out var line) && line.Kind == AIWFields.S)
            && wtable.TryGetValue("AIBrain.State._seenGraves", out var gLine) && gLine.Kind == AIWFields.M,
            "NONE WFields: all 7 new AIBrain.State fields registered (6 S + _seenGraves M)");
    }

    static void PriorityAndRules()
    {
        // 1. R1 retreat beats R3/R4/grave/repair when careful + enemy near
        {
            var st = new NoneIssueState(1);
            var rows = L(
                Row("retreat", "retreat:10,0", dist: 4f),
                Row("eat", "eat:HeartBerry", heal: true, healHp: 50, hungerAdd: 10),
                Row("grave", "grave:1", dist: 2f, ownGrave: true),
                Row("edgerepair", "edgerepair:1,2", dist: 1f, edgeRepair: true),
                Row("wait", "wait"));
            var p = st.Decide(rows, Facts(now: 10f, hp: 30, maxHp: 100, hunger: 10, enemyDist: 5f), P);
            Program.Check(p.Index == 0 && p.Rule == "R1-위급물러남" && !p.ClearIssue,
                "NONE priority: R1 retreat beats R3/R4/grave/repair (" + p.Rule + ")");
        }

        // 2. R3 healing eat beats R4/grave/repair when safe and missing >= 85% heal
        {
            var st = new NoneIssueState(2);
            var rows = L(
                Row("eat", "eat:Mushroom", heal: false, healHp: 0, hungerAdd: 10),
                Row("eat", "eat:HeartBerry", heal: true, healHp: 20, hungerAdd: 10),
                Row("grave", "grave:1", dist: 2f, ownGrave: true),
                Row("edgerepair", "edgerepair:1,2", dist: 1f, edgeRepair: true),
                Row("wait", "wait"));
            var p = st.Decide(rows, Facts(now: 10f, hp: 80, maxHp: 100, hunger: 10, enemyDist: -1f), P);
            Program.Check(p.Index == 1 && p.Rule == StepHealRule.FitRule && !p.ClearIssue,
                "NONE priority: R3 healing food beats R4/grave/repair (" + p.Rule + ")");
        }

        // 3. R4 hunger eat beats grave/repair when hungry and no R3 fit
        {
            var st = new NoneIssueState(3);
            var rows = L(
                Row("eat", "eat:Mushroom", heal: false, healHp: 0, hungerAdd: 10),
                Row("grave", "grave:1", dist: 2f, ownGrave: true),
                Row("edgerepair", "edgerepair:1,2", dist: 1f, edgeRepair: true),
                Row("wait", "wait"));
            var p = st.Decide(rows, Facts(now: 10f, hp: 100, maxHp: 100, hunger: 20, enemyDist: -1f), P);
            Program.Check(p.Index == 0 && p.Rule == "R4-배고파먹음" && !p.ClearIssue,
                "NONE priority: R4 hunger food beats grave/repair (" + p.Rule + ")");
        }

        // 4. N-하던일계속 keeps running grave / repair
        {
            var st = new NoneIssueState(4);
            var rows1 = L(Row("edgerepair", "edgerepair:1,2", dist: 3f, edgeRepair: true), Row("wait", "wait"));
            var p1 = st.Decide(rows1, Facts(now: 10f), P);
            var rows2 = L(Row("continue", "edgerepair:1,2"), Row("grave", "grave:1", dist: 1f, ownGrave: true), Row("wait", "wait"));
            var p2 = st.Decide(rows2, Facts(now: 12f, runningKey: "edgerepair:1,2"), P);
            Program.Check(p1.Rule == "N-둘레보수" && p2.Index == 0 && p2.Rule == "N-하던일계속" && !p2.ClearIssue,
                "NONE priority: N-하던일계속 keeps committed edge repair running (" + p2.Rule + ")");
        }

        // 5. N-내무덤열기 picks nearest grave and beats N-둘레보수
        {
            var st = new NoneIssueState(5);
            var rows = L(
                Row("edgerepair", "edgerepair:1,2", dist: 1f, edgeRepair: true),
                Row("grave", "grave:far", dist: 7f, ownGrave: true),
                Row("grave", "grave:near", dist: 2.5f, ownGrave: true),
                Row("wait", "wait"));
            var p = st.Decide(rows, Facts(now: 10f), P);
            Program.Check(p.Index == 2 && p.Rule == "N-내무덤열기" && st.CommitCat == NoneIssueState.CatGrave,
                "NONE priority: N-내무덤열기 picks nearest grave before edge repair (" + p.Rule + ", idx=" + p.Index + ")");
        }

        // 6. N-둘레보수 prefers inside (!EdgeOutside) over closer outside, then nearest
        {
            var st = new NoneIssueState(6);
            var rows = L(
                Row("edgerepair", "edgerepair:5,5:out", dist: 1f, edgeRepair: true, edgeOutside: true),
                Row("edgerepair", "edgerepair:8,8", dist: 6f, edgeRepair: true, edgeOutside: false),
                Row("place", "place:Door@3,3", dist: 3f, edgeRepair: true, edgeOutside: false),
                Row("wait", "wait"));
            var p = st.Decide(rows, Facts(now: 10f), P);
            Program.Check(p.Index == 2 && p.Rule == "N-둘레보수" && st.CommitCat == NoneIssueState.CatEdge,
                "NONE priority: N-둘레보수 prefers inside repair over closer outside and picks nearest inside (" + p.Index + ")");
        }

        // 7. Careful / OneHitNear / RowNearEnemy skip grave and edge repair; Decide settles with N-이슈정리대기, DecideReflex returns null
        {
            var st = new NoneIssueState(7);
            var rows = L(
                Row("grave", "grave:1", dist: 2f, ownGrave: true),
                Row("edgerepair", "edgerepair:1,2", dist: 2f, edgeRepair: true),
                Row("wait", "wait"));
            var lowReflex = st.DecideReflex(rows, Facts(now: 10f, hp: 30, maxHp: 100), P);
            var lowDecide = st.Decide(rows, Facts(now: 11f, hp: 30, maxHp: 100), P);
            var st2 = new NoneIssueState(8);
            var rowsNear = L(Row("edgerepair", "edgerepair:1,2", dist: 2f, edgeRepair: true, enemyDist: 3f, oneHit: true), Row("wait", "wait"));
            var nearDecide = st2.Decide(rowsNear, Facts(now: 10f), P);
            Program.Check(lowReflex == null && lowDecide.Index == -1 && lowDecide.Rule == "N-이슈정리대기" && lowDecide.ClearIssue
                && nearDecide.Index == -1 && nearDecide.Rule == "N-이슈정리대기" && nearDecide.ClearIssue && st2.Excluded("edgerepair:1,2", 11f),
                "NONE settle: Careful/RowNearEnemy skip grave & repair; DecideReflex=null, Decide=N-이슈정리대기(ClearIssue=true)");
        }

        // 8. NoneRowPos uses tiles[0] for edgerepair and tile for DoorRepair/grave; no c.desc parsing in AIBrain.NoneScript.cs
        var ns = RoslynRules.Parse("AIBrain.NoneScript.cs");
        var posMethod = RoslynRules.FindMethod(ns, "NoneRowPos");
        var buildMethod = RoslynRules.FindMethod(ns, "BuildNoneRowsAndFacts");
        Program.Check(RoslynRules.HasStringLiteral(posMethod, "edgerepair", substring: false)
            && RoslynRules.HasMemberAccess(posMethod, "c.tiles")
            && RoslynRules.HasMemberAccess(posMethod, "EdgeCandidateRole.DoorRepair")
            && RoslynRules.HasStringLiteral(posMethod, "grave", substring: false)
            && !RoslynRules.HasMemberAccess(buildMethod, "c.desc"),
            "NONE wiring: NoneRowPos extracts edgerepair tiles[0] and DoorRepair/grave tile; BuildNoneRowsAndFacts does not parse c.desc");
    }

    static void RepeatLoopGuard()
    {
        // 1. Same key repeating Done > 2 times is excluded and settles to N-이슈정리대기
        {
            var st = new NoneIssueState(11);
            var rows = L(Row("edgerepair", "edgerepair:1,2", dist: 2f, edgeRepair: true), Row("wait", "wait"));
            var p1 = st.Decide(rows, Facts(now: 10f), P);
            st.NoteEnd("edgerepair:1,2", 0, false, 12f, P);
            var p2 = st.Decide(rows, Facts(now: 13f), P);
            st.NoteEnd("edgerepair:1,2", 0, false, 15f, P);
            var p3 = st.Decide(rows, Facts(now: 16f), P);
            Program.Check(p1.Rule == "N-둘레보수" && p2.Rule == "N-둘레보수"
                && p3.Index == -1 && p3.Rule == "N-이슈정리대기" && p3.ClearIssue && st.Excluded("edgerepair:1,2", 16f),
                "NONE K1: same repair key capped at 2 consecutive Done runs, then excluded and settled (" + p3.Rule + ")");
        }

        // 1b. R1: 16s-long reactions (> AwaySeconds=15s) still hit the consecutive Done cap for both same repair key and changing retreat keys
        {
            var st = new NoneIssueState(111);
            var rows = L(Row("edgerepair", "edgerepair:1,2", dist: 2f, edgeRepair: true), Row("wait", "wait"));
            var p1 = st.Decide(rows, Facts(now: 10f), P);
            st.NoteEnd("edgerepair:1,2", 0, false, 26f, P);
            var p2 = st.Decide(rows, Facts(now: 26.1f), P); // 16.1s since last decision (> AwaySeconds=15s)
            st.NoteEnd("edgerepair:1,2", 0, false, 42.1f, P);
            var p3 = st.Decide(rows, Facts(now: 42.2f), P);
            Program.Check(p1.Rule == "N-둘레보수" && p2.Rule == "N-둘레보수"
                && p3.Index == -1 && p3.Rule == "N-이슈정리대기" && p3.ClearIssue && st.Excluded("edgerepair:1,2", 42.2f),
                "NONE R1: 16s-interval repeated repair still hits cap and settles (" + p3.Rule + ")");

            var stR = new NoneIssueState(112);
            var r1 = stR.Decide(L(Row("retreat", "retreat:10,0"), Row("wait", "wait")), Facts(now: 10f, hp: 30, maxHp: 100, enemyDist: 5f), P);
            stR.NoteEnd("retreat:10,0", 0, false, 26f, P);
            var r2 = stR.Decide(L(Row("retreat", "retreat:14,0"), Row("wait", "wait")), Facts(now: 26.1f, hp: 30, maxHp: 100, enemyDist: 5f), P);
            stR.NoteEnd("retreat:14,0", 0, false, 42.1f, P);
            var r3 = stR.Decide(L(Row("retreat", "retreat:18,0"), Row("wait", "wait")), Facts(now: 42.2f, hp: 30, maxHp: 100, enemyDist: 5f), P);
            Program.Check(r1.Rule == "R1-위급물러남" && r2.Rule == "R1-위급물러남"
                && r3.Index == -1 && r3.Rule == "N-이슈정리대기" && r3.ClearIssue,
                "NONE R1: 16s-interval changing retreat keys still hit cap and settle (" + r3.Rule + ")");
        }

        // 2. R2: CatEat is exempt from consecutive Done repeat cap (single food kind eats 3+ times while low HP)
        {
            var st = new NoneIssueState(113);
            var rows = L(Row("eat", "eat:HeartBerry", heal: true, healHp: 15, hungerAdd: 5), Row("wait", "wait"));
            var e1 = st.Decide(rows, Facts(now: 10f, hp: 20, maxHp: 100), P);
            st.NoteEnd("eat:HeartBerry", 0, false, 11.5f, P);
            var e2 = st.Decide(rows, Facts(now: 19f, hp: 35, maxHp: 100), P);
            st.NoteEnd("eat:HeartBerry", 0, false, 20.5f, P);
            var e3 = st.Decide(rows, Facts(now: 28f, hp: 50, maxHp: 100), P);
            Program.Check(e1.Rule == StepHealRule.LowRule && e2.Rule == StepHealRule.LowRule && e3.Rule == StepHealRule.FitRule
                && !st.Excluded("eat:HeartBerry", 28f),
                "NONE R2: single healing food is never blocked by consecutive Done cap (" + e3.Rule + ")");
        }

        // 3. Distinct repair keys are NOT blocked by the per-key repeat guard
        {
            var st = new NoneIssueState(12);
            var p1 = st.Decide(L(Row("edgerepair", "edgerepair:1,2", edgeRepair: true)), Facts(now: 10f), P);
            st.NoteEnd("edgerepair:1,2", 0, false, 11f, P);
            var p2 = st.Decide(L(Row("edgerepair", "edgerepair:5,6", edgeRepair: true)), Facts(now: 12f), P);
            st.NoteEnd("edgerepair:5,6", 0, false, 13f, P);
            var p3 = st.Decide(L(Row("edgerepair", "edgerepair:9,10", edgeRepair: true)), Facts(now: 14f), P);
            Program.Check(p1.Rule == "N-둘레보수" && p2.Rule == "N-둘레보수" && p3.Rule == "N-둘레보수",
                "NONE K1: distinct repair gaps are not blocked by consecutive same-key guard");
        }

        // 4. Changing retreat tile keys (retreat:10,0 -> retreat:14,0 -> retreat:18,0) stop after 2 consecutive retreats
        {
            var st = new NoneIssueState(13);
            var p1 = st.Decide(L(Row("retreat", "retreat:10,0"), Row("wait", "wait")), Facts(now: 10f, hp: 30, maxHp: 100, enemyDist: 5f), P);
            st.NoteEnd("retreat:10,0", 0, false, 12f, P);
            var p2 = st.Decide(L(Row("retreat", "retreat:14,0"), Row("wait", "wait")), Facts(now: 13f, hp: 30, maxHp: 100, enemyDist: 6f), P);
            st.NoteEnd("retreat:14,0", 0, false, 15f, P);
            var p3 = st.Decide(L(Row("retreat", "retreat:18,0"), Row("wait", "wait")), Facts(now: 16f, hp: 30, maxHp: 100, enemyDist: 6f), P);
            Program.Check(p1.Rule == "R1-위급물러남" && p2.Rule == "R1-위급물러남"
                && p3.Index == -1 && p3.Rule == "N-이슈정리대기" && p3.ClearIssue,
                "NONE K1: changing retreat keys capped at 2 consecutive Done runs, then settled (" + p3.Rule + ")");
        }

        // 5. Failed excludes immediately; Cancelled does not exclude; mismatched runKey is ignored
        {
            var st = new NoneIssueState(14);
            var rows = L(Row("edgerepair", "edgerepair:1,2", edgeRepair: true), Row("wait", "wait"));
            st.Decide(rows, Facts(now: 10f), P);
            st.NoteEnd("other:key", 1, false, 11f, P);
            bool keptAfterOther = st.CommitRunKey == "edgerepair:1,2" && !st.Excluded("edgerepair:1,2", 11f);
            st.NoteEnd("edgerepair:1,2", 2, false, 12f, P);
            bool retryAfterCancel = !st.Excluded("edgerepair:1,2", 12f) && st.Decide(rows, Facts(now: 13f), P).Rule == "N-둘레보수";
            st.NoteEnd("edgerepair:1,2", 1, false, 14f, P);
            bool excludedAfterFail = st.Excluded("edgerepair:1,2", 15f) && st.Decide(rows, Facts(now: 15f), P).Rule == "N-이슈정리대기";
            Program.Check(keptAfterOther && retryAfterCancel && excludedAfterFail,
                "NONE K1/F2: NoteEnd ignores mismatched runKey, does not exclude Cancelled, excludes Failed");
        }
    }

    static void F1IdleYieldAndRecovery()
    {
        // Behavioral (R7): invoke actual NoneReflexFlow end handlers for deposit/unused/reflex
        var idle = new IdleWorkState();
        idle.Start("blocked", 10f);
        idle.DepositRunning = true;
        int depYields = 0, depNormals = 0;
        NoneReflexFlow.HandleIdleDepositEnd(reflexYield: true, idle, () => depYields++, () => { depNormals++; idle.DepositEnded(false, 11f, IdleWorkParams.Default); });
        bool depYieldOk = !idle.DepositRunning && idle.DepositRestUntil < 0f && depYields == 1 && depNormals == 0;
        idle.DepositRunning = true;
        NoneReflexFlow.HandleIdleDepositEnd(reflexYield: false, idle, () => depYields++, () => { depNormals++; idle.DepositEnded(false, 12f, IdleWorkParams.Default); });
        bool depNormalOk = idle.DepositRestUntil > 12f && depNormals == 1;

        int unusedYields = 0, unusedNormals = 0;
        NoneReflexFlow.HandleIdleUnusedEnd(reflexYield: true, () => unusedYields++, () => unusedNormals++);
        bool unusedYieldOk = unusedYields == 1 && unusedNormals == 0;
        NoneReflexFlow.HandleIdleUnusedEnd(reflexYield: false, () => unusedYields++, () => unusedNormals++);
        unusedYieldOk = unusedYieldOk && unusedYields == 1 && unusedNormals == 1;

        bool needCallAfterReflex = false, needCallDuringNested = false;
        NoneReflexFlow.HandleIdleReflexEnded(reflexStart: false, inCharge: true, () => needCallAfterReflex = true);
        NoneReflexFlow.HandleIdleReflexEnded(reflexStart: true, inCharge: true, () => needCallDuringNested = true);

        Program.Check(depYieldOk && depNormalOk && unusedYieldOk && needCallAfterReflex && !needCallDuringNested,
            "NONE F1 behavioral: actual NoneReflexFlow end handlers preserve zero failures/backoff on yield and restore _needCall on reflex end");

        // AST checks on CraftScriptEnded, ApplyIdleReflex, TryApplyHeld, and the 4 Yield helpers
        var cs = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var ended = RoslynRules.FindMethod(cs, "CraftScriptEnded");
        var applyReflex = RoslynRules.FindMethod(cs, "ApplyIdleReflex");
        var onReflexApplied = RoslynRules.FindMethod(cs, "OnIdleReflexSkillApplied");
        var motion = RoslynRules.Parse("AIBrain.Loop.Motion.cs");
        var tryHeld = RoslynRules.FindMethod(motion, "TryApplyHeld");

        Program.Check(RoslynRules.HasMemberAccess(ended, "S._reflexStart")
            && RoslynRules.HasCall(ended, "NoneReflexFlow.HandleIdleReflexEnded")
            && RoslynRules.HasCall(ended, "NoneReflexFlow.TryYieldIdleDeposit")
            && RoslynRules.HasCall(ended, "NoneReflexFlow.HandleIdleUnusedEnd")
            && RoslynRules.HasCall(ended, "AIShare.DeferIdleYield")
            && RoslynRules.HasCall(ended, "AIPlanner.UnusedTakeYield")
            && RoslynRules.HasMemberAccess(ended, "rrun.IdleReflexRun")
            && RoslynRules.HasCall(ended, "NoteEnd"),
            "NONE F1 wiring: CraftScriptEnded routes through NoneReflexFlow end handlers to DeferIdleYield/UnusedTakeYield and restores idle work");

        Program.Check(RoslynRules.HasAssignmentTo(applyReflex, "S._reflexStart")
            && RoslynRules.HasAssignmentTo(applyReflex, "S._heldReflexPreempt")
            && RoslynRules.HasCall(applyReflex, "OnIdleReflexSkillApplied")
            && RoslynRules.HasCall(onReflexApplied, "ConfirmIdleSkillStarted")
            && onReflexApplied.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv =>
                inv.Expression is MemberBindingExpressionSyntax call && call.Name.Identifier.ValueText == "Leave"
                && inv.ArgumentList.Arguments.Count == 4 && inv.ArgumentList.Arguments[1].Expression is LiteralExpressionSyntax duration
                && duration.Token.Value is float seconds && seconds == 5f)
            && RoslynRules.HasMemberAccess(tryHeld, "S._heldReflexPreempt")
            && RoslynRules.HasAssignmentTo(tryHeld, "S._reflexStart")
            && RoslynRules.HasCall(tryHeld, "OnIdleReflexSkillApplied")
            && RoslynRules.HasCall(tryHeld, "StepScriptOwner") && RoslynRules.HasMemberAccess(tryHeld, "S._heldOwner")
            && RoslynRules.HasIdentifier(tryHeld, "IdleInCharge"),
            "NONE F1/Q1/Q4 wiring: S._reflexStart scoped in ApplyIdleReflex/TryApplyHeld, start refusal leaves 5s, held re-checks ownership");

        var deferYield = RoslynRules.FindMethod(RoslynRules.Parse("AIShare.ChestSortDefer.cs"), "DeferIdleYield");
        var unusedYield = RoslynRules.FindMethod(RoslynRules.Parse("AIPlanner.UnusedCarry.cs"), "UnusedTakeYield");
        Program.Check(!RoslynRules.HasCall(deferYield, "DeferDepositFailed") && !RoslynRules.HasCall(deferYield, "AddEventRecord")
            && !RoslynRules.HasCall(unusedYield, "UnusedTakeFailed") && !RoslynRules.HasCall(unusedYield, "AddEventRecord"),
            "NONE F1 yield helpers record zero failures/events");
    }

    static void F2ReobserveAndCombatRecovery()
    {
        // Behavioral: R3 Done -> re-observe picks remaining grave -> Done -> re-observe picks repair -> Done -> re-observe picks R4 -> settles
        var st = new NoneIssueState(21);
        var healFood = Row("eat", "eat:HeartBerry", heal: true, healHp: 20, hungerAdd: 10);
        var plainFood = Row("eat", "eat:Mushroom", heal: false, healHp: 0, hungerAdd: 10);
        var grave = Row("grave", "grave:1", dist: 2f, ownGrave: true);
        var repair = Row("edgerepair", "edgerepair:1,2", dist: 3f, edgeRepair: true);
        var wait = Row("wait", "wait");

        var p1 = st.Decide(L(healFood, plainFood, grave, repair, wait), Facts(now: 10f, hp: 80, maxHp: 100, hunger: 20), P);
        st.NoteEnd("eat:HeartBerry", 0, false, 11.5f, P);
        // Immediate re-observe: eat gap blocks R4 for 3s, so grave is picked right away
        var p2 = st.Decide(L(plainFood, grave, repair, wait), Facts(now: 11.6f, hp: 100, maxHp: 100, hunger: 20), P);
        st.NoteEnd("grave:1", 0, false, 13.5f, P);
        // After EatGapSeconds (13.6 - 10 >= 3), R4 hunger runs before remaining repair
        var p3 = st.Decide(L(plainFood, repair, wait), Facts(now: 13.6f, hp: 100, maxHp: 100, hunger: 20), P);
        st.NoteEnd("eat:Mushroom", 0, false, 15.0f, P);
        // Re-observe picks remaining repair
        var p4 = st.Decide(L(repair, wait), Facts(now: 15.1f, hp: 100, maxHp: 100, hunger: 35), P);
        st.NoteEnd("edgerepair:1,2", 0, false, 17.0f, P);
        // Re-observe with nothing left settles
        var p5 = st.Decide(L(wait), Facts(now: 17.1f, hp: 100, maxHp: 100, hunger: 35), P);
        Program.Check(p1.Rule == StepHealRule.FitRule && p2.Rule == "N-내무덤열기" && p3.Rule == "R4-배고파먹음"
            && p4.Rule == "N-둘레보수" && p5.Rule == "N-이슈정리대기" && p5.ClearIssue,
            $"NONE F2 chain: R3({p1.Rule}) -> grave({p2.Rule}) -> R4({p3.Rule}) -> repair({p4.Rule}) -> settle({p5.Rule})");

        // Behavioral R3(a): HP 35% -> 45% (still Careful, blocked by 8s heal gap) defers instead of clearing issue -> R3 -> HP 55% -> grave -> repair
        {
            var st3 = new NoneIssueState(22);
            var berry = Row("eat", "eat:HeartBerry", heal: true, healHp: 10, hungerAdd: 5);
            var d1 = st3.Decide(L(berry, grave, repair, wait), Facts(now: 10f, hp: 35, maxHp: 100), P);
            st3.NoteEnd("eat:HeartBerry", 0, false, 11.5f, P);
            var d2 = st3.Decide(L(berry, grave, repair, wait), Facts(now: 11.6f, hp: 45, maxHp: 100), P);
            float wakeAt = 11.6f + d2.DeferSeconds;
            var d3 = st3.Decide(L(berry, grave, repair, wait), Facts(now: wakeAt, hp: 45, maxHp: 100), P);
            st3.NoteEnd("eat:HeartBerry", 0, false, wakeAt + 1.5f, P);
            var d4 = st3.Decide(L(berry, grave, repair, wait), Facts(now: wakeAt + 1.6f, hp: 55, maxHp: 100), P);
            st3.NoteEnd("grave:1", 0, false, wakeAt + 3.5f, P);
            var d5 = st3.Decide(L(berry, repair, wait), Facts(now: wakeAt + 3.6f, hp: 55, maxHp: 100), P);
            Program.Check(d1.Rule == StepHealRule.LowRule
                && !d2.ClearIssue && d2.DeferSeconds > 6f && d2.Rule == "N-간격대기재관측"
                && d3.Rule == StepHealRule.FitRule
                && d4.Rule == "N-내무덤열기" && d5.Rule == "N-둘레보수",
                $"NONE R3(a): 35%->45% defers({d2.DeferSeconds:F1}s) -> R3({d3.Rule}) -> 55% grave({d4.Rule}) -> repair({d5.Rule})");
        }

        // Behavioral R3(b): R3 -> R4 only remaining (blocked by 3s eat gap) defers then eats R4
        {
            var st4 = new NoneIssueState(23);
            var d1 = st4.Decide(L(healFood, plainFood, wait), Facts(now: 10f, hp: 80, maxHp: 100, hunger: 20), P);
            st4.NoteEnd("eat:HeartBerry", 0, false, 11.5f, P);
            var d2 = st4.Decide(L(plainFood, wait), Facts(now: 11.6f, hp: 100, maxHp: 100, hunger: 20), P);
            float wakeAt = 11.6f + d2.DeferSeconds;
            var d3 = st4.Decide(L(plainFood, wait), Facts(now: wakeAt, hp: 100, maxHp: 100, hunger: 20), P);
            Program.Check(d1.Rule == StepHealRule.FitRule
                && !d2.ClearIssue && d2.DeferSeconds > 1f && d2.Rule == "N-간격대기재관측"
                && d3.Rule == "R4-배고파먹음",
                $"NONE R3(b): R3 -> eat-gap defer({d2.DeferSeconds:F1}s) -> R4({d3.Rule})");
        }

        // Behavioral R3(c): no usable food & no HoT at 45% settles immediately; defer cap (2) settles on 3rd try
        {
            var st5 = new NoneIssueState(24);
            var berry = Row("eat", "eat:HeartBerry", heal: true, healHp: 10, hungerAdd: 5);
            st5.Decide(L(berry, grave, wait), Facts(now: 10f, hp: 35, maxHp: 100), P);
            st5.NoteEnd("eat:HeartBerry", 0, false, 11.5f, P);
            var noFoodSettle = st5.Decide(L(grave, wait), Facts(now: 11.6f, hp: 45, maxHp: 100), P);

            var st6 = new NoneIssueState(25);
            st6.Decide(L(berry, grave, wait), Facts(now: 10f, hp: 35, maxHp: 100), P);
            st6.NoteEnd("eat:HeartBerry", 0, false, 11.5f, P);
            var def1 = st6.Decide(L(berry, grave, wait), Facts(now: 11.6f, hp: 45, maxHp: 100), P);
            var def2 = st6.Decide(L(berry, grave, wait), Facts(now: 12.0f, hp: 45, maxHp: 100), P);
            var capSettle = st6.Decide(L(berry, grave, wait), Facts(now: 12.5f, hp: 45, maxHp: 100), P);
            Program.Check(noFoodSettle.ClearIssue && noFoodSettle.DeferSeconds == 0f
                && !def1.ClearIssue && def1.DeferSeconds > 0f
                && !def2.ClearIssue && def2.DeferSeconds > 0f
                && capSettle.ClearIssue && capSettle.Rule == "N-이슈정리대기",
                "NONE R3(c): hopeless 45% settles immediately and defer re-observe caps at MaxDeferReobserves=2");
        }

        // Behavioral R3(d): defer consumes _issuePending so AIRunGate.IdleHold == true during the wait (0 rebuilds),
        // then TickNoneDeferFrame re-arms _issuePending == true (IdleHold == false) at expiry; newer issue seq stays unconsumed
        {
            bool issuePending = true, needCall = true;
            int issueSeq = 5, rev = 2;
            float deferAt = -1f;
            void Consume(int obsSeq, int pickRev)
            {
                if (pickRev == rev && issueSeq == obsSeq) issuePending = false;
                else needCall = true;
            }
            NoneReflexFlow.ApplyNoneDefer(11.6f, 6.5f, obsIssueSeq: 5, pickRev: 2, curIssueSeq: issueSeq, curRev: rev,
                ref deferAt, () => Consume(5, 2), () => needCall = false, () => needCall = true);
            bool heldDuringWait = !issuePending && !needCall && deferAt > 18.0f
                && AIRunGate.IdleHold(false, true, false, false, issuePending, false, false);
            bool notEarly = !NoneReflexFlow.TickNoneDeferFrame(15.0f, true, false, ref deferAt, () => { issuePending = true; issueSeq++; needCall = true; })
                && !issuePending && AIRunGate.IdleHold(false, true, false, false, issuePending, false, false);
            bool rearmedAtExpiry = NoneReflexFlow.TickNoneDeferFrame(18.2f, true, false, ref deferAt, () => { issuePending = true; issueSeq++; needCall = true; })
                && issuePending && issueSeq == 6 && needCall && deferAt < 0f
                && !AIRunGate.IdleHold(false, true, false, false, issuePending, false, false);
            // Newer issue arrived before apply (curIssueSeq 7 != obsIssueSeq 6): stays unconsumed + immediate rebuild
            issueSeq = 7; issuePending = true; needCall = false; float deferAt2 = -1f;
            NoneReflexFlow.ApplyNoneDefer(20f, 6.5f, obsIssueSeq: 6, pickRev: 2, curIssueSeq: issueSeq, curRev: rev,
                ref deferAt2, () => Consume(6, 2), () => needCall = false, () => needCall = true);
            bool newIssueKept = issuePending && needCall && !AIRunGate.IdleHold(false, true, false, false, issuePending, false, false);
            Program.Check(heldDuringWait && notEarly && rearmedAtExpiry && newIssueKept,
                "NONE R3(d): defer clears _issuePending (IdleHold=true during wait), re-arms at DeferReobserveAt, and preserves newer issue seq");
        }

        // AST checks on NoneScriptEnded, NoneScriptFrame, NoneScriptApply (R3 defer) and SelfDefenceEnd (R4)
        var ns = RoslynRules.Parse("AIBrain.NoneScript.cs");
        var ended = RoslynRules.FindMethod(ns, "NoneScriptEnded");
        var frame = RoslynRules.FindMethod(ns, "NoneScriptFrame");
        var apply = RoslynRules.FindMethod(ns, "NoneScriptApply");
        var motion = RoslynRules.Parse("AIBrain.Loop.Motion.cs");
        var sdEnd = RoslynRules.FindMethod(motion, "SelfDefenceEnd");
        Program.Check(RoslynRules.HasMemberAccess(ended, "run.ActiveRun")
            && RoslynRules.HasMemberAccess(ended, "s.Run")
            && RoslynRules.HasAssignmentTo(ended, "run.ReobserveAfterCombat")
            && RoslynRules.HasCall(ended, "WakeNoneIssue")
            && RoslynRules.HasMemberAccess(frame, "run.ReobserveAfterCombat")
            && RoslynRules.HasCall(frame, "NoneReflexFlow.TickNoneDeferFrame")
            && RoslynRules.HasIdentifier(frame, "NoneIssueInCharge")
            && RoslynRules.HasCall(frame, "WakeNoneIssue")
            && RoslynRules.HasMemberAccess(apply, "d.DeferSeconds")
            && RoslynRules.HasCall(apply, "NoneReflexFlow.ApplyNoneDefer")
            && RoslynRules.HasCall(apply, "ConsumeNoneIssue")
            && RoslynRules.HasCall(sdEnd, "CancelPendingChoices")
            && RoslynRules.HasCall(sdEnd, "NoteNoneReobserveAfterCombat"),
            "NONE F2/R3/R4/Q5 wiring: NoneScriptEnded/NoneScriptFrame/NoneScriptApply route defer through NoneReflexFlow with ConsumeNoneIssue; SelfDefenceEnd cancels in-flight prep and marks ReobserveAfterCombat");
    }

    static void F3GraveTriggerAndWatch()
    {
        var grave = RoslynRules.Parse("AIGrave.cs");
        var visLost = RoslynRules.FindMethod(grave, "VisibleLostGraves");
        Program.Check(RoslynRules.HasCall(visLost, "AIVitals.TrackedGraves")
            && RoslynRules.HasCall(visLost, "InView")
            && RoslynRules.HasCall(visLost, "LostOnDownInView"),
            "NONE F3 wiring: AIGrave.VisibleLostGraves reuses TrackedGraves, InView, and LostOnDownInView");

        var loop = RoslynRules.Parse("AIBrain.Loop.cs");
        var watch = RoslynRules.FindMethod(loop, "NoGoalWatch");
        var tick = RoslynRules.FindMethod(loop, "Tick", "AIBrain");
        var defence = RoslynRules.FindMethod(RoslynRules.Parse("AIBrain.Loop.Motion.cs"), "SelfDefence", "AIBrain");
        var breach = RoslynRules.FindMethod(loop, "NoteBreach", "AIBrain");
        bool Wakes(SyntaxNode parent, string condition, string wake)
            => parent.DescendantNodes().OfType<IfStatementSyntax>().Any(i => RoslynRules.HasIdentifier(i.Condition, condition)
                && RoslynRules.HasCall(i.Statement, wake));
        Program.Check(Wakes(tick, "_wasDown", "WakeNoneIssue"),
            "NONE F3: recovery from a down state wakes an idle member");
        Program.Check(RoslynRules.HasCall(tick, "AIEdge.NewBreach") && RoslynRules.HasCall(tick, "NoteBreach")
            && RoslynRules.HasAssignmentTo(breach, "S._needBreach") && RoslynRules.HasCall(breach, "WakeNoneIssue"),
            "NONE F3: a newly damaged perimeter wakes the idle owner");
        Program.Check(Wakes(defence, "Started", "WakeThreatIssue") && Wakes(defence, "Started", "ConsumeCombatIssue"),
            "NONE F3: self-defence takes the threat event when it starts");
        foreach (var source in new[] { tick, watch })
        {
            Program.Check(Wakes(source, "LostSince", "WakeThreatIssue"),
                $"NONE F3: a health loss wakes the threat response in {source.Identifier}");
            Program.Check(source.DescendantNodes().OfType<ForEachStatementSyntax>().Any(f =>
                    RoslynRules.HasCall(f, "_seenEnemies.Add") && RoslynRules.HasCall(f, "WakeThreatIssue")),
                $"NONE F3: a newly seen enemy wakes the threat response in {source.Identifier}");
        }
        Program.Check(RoslynRules.HasCall(watch, "AIVitals.TrackedGraves")
            && RoslynRules.HasCall(watch, "AIGrave.VisibleLostGraves")
            && RoslynRules.HasMemberAccess(watch, "S._seenGraves")
            && Wakes(watch, "TrackedGraves", "WakeNoneIssue")
            && RoslynRules.OrderOk(watch, n => n.DescendantNodes().OfType<IfStatementSyntax>()
                    .Single(i => RoslynRules.HasIdentifier(i.Condition, "StepScriptBlockedByCombat")).SpanStart,
                n => RoslynRules.CallSpan(n, "AIGrave.VisibleLostGraves"), n => RoslynRules.CallSpan(n, "S._seenGraves.Add")),
            "NONE F3 wiring: NoGoalWatch guards on TrackedGraves().Count > 0 and fires '내 무덤 보임' once per seen grave");
    }

    static void F4IssueConsumptionBoundaries()
    {
        var brain = RoslynRules.Parse("AIBrain.cs");
        var mark = RoslynRules.FindMethod(brain, "WakeNoneIssue");
        var prep = RoslynRules.Parse("AIBrain.Preparation.cs");
        var ns = RoslynRules.Parse("AIBrain.NoneScript.cs");
        var consume = RoslynRules.FindMethod(ns, "ConsumeNoneIssue");
        var apply = RoslynRules.FindMethod(ns, "NoneScriptApply");
        var confirm = RoslynRules.FindMethod(ns, "ConfirmNoneSkillStarted");
        var motion = RoslynRules.Parse("AIBrain.Loop.Motion.cs");
        var applyOrHold = RoslynRules.FindMethod(motion, "ApplyOrHold");
        var tryHeld = RoslynRules.FindMethod(motion, "TryApplyHeld");

        // Boundary 1: IssueSeq captured at Preparation start; ConsumeNoneIssue checks S._issueSeq == obsIssueSeq + Q4 WithPendingBreach("")
        Program.Check(RoslynRules.HasMemberAccess(mark, "S._issueSeq")
            && RoslynRules.HasIdentifier(prep, "IssueSeq")
            && RoslynRules.HasMemberAccess(prep, "S._issueSeq")
            && RoslynRules.HasMemberAccess(consume, "S._issueSeq") && RoslynRules.HasIdentifier(consume, "Revision")
            && RoslynRules.HasAssignmentTo(consume, "_issuePending")
            && RoslynRules.HasCall(consume, "AIEdge.WithPendingBreach")
            && RoslynRules.HasStringLiteral(consume, "", substring: false),
            "NONE F4-1/Q4: WakeNoneIssue bumps _issueSeq, Preparation captures IssueSeq, ConsumeNoneIssue checks seq match and clears pending breach");

        // Boundary 2: Recheck runs before ApplyOrHold; stale returns without consuming
        Program.Check(RoslynRules.OrderOk(apply,
            n => RoslynRules.CallSpan(n, "run.Recheck"),
            n => RoslynRules.CallSpan(n, "ApplyOrHold")),
            "NONE F4-2: NoneScriptApply runs Recheck before ApplyOrHold so stale picks do not consume issue");

        // Boundary 3: Hold defers consumption to TryApplyHeld; stale held drop preserves _issuePending
        Program.Check(applyOrHold.ReturnType.ToString() == "AnswerOutcome"
            && RoslynRules.HasAssignmentTo(apply, "S._heldFromNone")
            && RoslynRules.HasAssignmentTo(apply, "S._heldNoneObsSeq")
            && RoslynRules.HasAssignmentTo(apply, "S._heldNoneRev")
            && RoslynRules.HasMemberAccess(tryHeld, "S._heldFromNone")
            && RoslynRules.HasCall(tryHeld, "OnNoneSkillApplied")
            && !RoslynRules.HasAssignmentTo(tryHeld, "_issuePending"),
            "NONE F4-3: Hold defers issue consumption to TryApplyHeld; stale held drop never clears _issuePending");

        // Boundary 4: Start refusal leaves _issuePending unconsumed and excludes for 5s
        Program.Check(RoslynRules.HasMemberAccess(confirm, "SkillStatus.Running")
            && RoslynRules.HasCall(confirm, "ConsumeNoneIssue")
            && RoslynRules.HasCall(confirm, "Leave")
            && RoslynRules.HasAssignmentTo(confirm, "_needCall"),
            "NONE F4-4: ConfirmNoneSkillStarted consumes issue only on confirmed running skill; start refusal excludes and re-observes");

        var cancelPending = RoslynRules.FindMethod(brain, "CancelPendingChoices");
        var drop = RoslynRules.FindMethod(motion, "DropHeld");
        var clear = RoslynRules.FindMethod(motion, "ClearHeld");
        Program.Check(RoslynRules.HasCall(cancelPending, "DropHeld") && RoslynRules.HasCall(drop, "ClearHeld")
            && RoslynRules.HasCall(applyOrHold, "DropHeld") && RoslynRules.HasCall(tryHeld, "ClearHeld")
            && RoslynRules.HasAssignmentTo(clear, "_held") && RoslynRules.HasAssignmentTo(clear, "S._heldOwner")
            && RoslynRules.HasAssignmentTo(clear, "S._heldFromNone") && RoslynRules.HasAssignmentTo(clear, "S._heldReflexPreempt"),
            "NONE F4 cleanup: cancellation and replacement clear the held action, owner and reflex flags");
    }

    static void F5ExceptionSealing()
    {
        bool idleSealOk = true;
        {
            foreach (bool afterPost in new[] { false, true })
            {
                bool pending = false; string pick = null; IdleDecision idleD = null;
                float retryAt = -1f; bool needCall = false; int errors = 0;
                bool handled = NoneReflexFlow.RunIdlePickSealed(
                    now: 20f,
                    runPick: () =>
                    {
                        if (afterPost)
                        {
                            pending = true; pick = "eat:HeartBerry";
                            idleD = new IdleDecision { Action = "reflex" };
                        }
                        throw new InvalidOperationException("injected wait exception");
                    },
                    clearPending: () => { pending = false; pick = null; idleD = null; },
                    setRetry: t => retryAt = t,
                    requestNeedCall: () => needCall = true,
                    onError: e => { if (e is InvalidOperationException && e.Message == "injected wait exception") errors++; });
                if (!handled || errors != 1 || pending || pick != null || idleD != null || retryAt != 22f || !needCall)
                    idleSealOk = false;
            }
        }
        Program.Check(idleSealOk, "NONE F5: Idle work exceptions clear partial choices, report once and retry after two seconds");

        // Behavioral (R7/Q7): NoneReflexFlow.RunNonePickSealed clears partial pending, caps at 2 retries then settles, resets only after full success
        {
            int errs = 0, settled = 0;
            bool pending = false; string pick = null; float retryAt = -1f;
            void Clear() { pending = false; pick = null; }
            bool h1 = NoneReflexFlow.RunNonePickSealed(ref errs, 10f, () => throw new InvalidOperationException("build"), Clear, t => retryAt = t, () => settled++, null);
            bool ok1 = h1 && errs == 1 && !pending && retryAt == 12f && settled == 0;
            bool h2 = NoneReflexFlow.RunNonePickSealed(ref errs, 12f, () => { pending = true; pick = "grave:1"; throw new InvalidOperationException("post"); }, Clear, t => retryAt = t, () => settled++, null);
            bool ok2 = h2 && errs == 2 && !pending && pick == null && retryAt == 14f && settled == 0;
            bool h3 = NoneReflexFlow.RunNonePickSealed(ref errs, 14f, () => throw new InvalidOperationException("third"), Clear, t => retryAt = t, () => settled++, null);
            bool ok3 = h3 && errs == 0 && settled == 1;
            // Verify counter is NOT reset before throw in post-decide stage, and IS reset after full success
            NoneReflexFlow.RunNonePickSealed(ref errs, 16f, () => throw new InvalidOperationException("once"), Clear, t => retryAt = t, () => settled++, null);
            bool okBeforeSuccess = errs == 1;
            NoneReflexFlow.RunNonePickSealed(ref errs, 18f, () => { pending = true; pick = "eat:Berry"; }, Clear, t => retryAt = t, () => settled++, null);
            bool okAfterSuccess = errs == 0 && pending && pick == "eat:Berry";
            Program.Check(ok1 && ok2 && ok3 && okBeforeSuccess && okAfterSuccess,
                "NONE F5/Q7 behavioral: None pick sealing drops partial pending, settles on 3rd error, resets error count only after full pick success");
        }

        var ns = RoslynRules.Parse("AIBrain.NoneScript.cs");
        var pickSafe = RoslynRules.FindMethod(ns, "NoneScriptPickSafe");
        var pickMethod = RoslynRules.FindMethod(ns, "NoneScriptPick");
        var idleReflex = RoslynRules.FindMethod(ns, "TryBuildIdleReflex");
        var cs = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var csPickSafe = RoslynRules.FindMethod(cs, "CraftScriptPickSafe");

        var noneFalseReturns = pickSafe.DescendantNodes().OfType<ReturnStatementSyntax>()
            .Count(r => r.Expression != null && RoslynRules.Compact(r.Expression) == "false");
        Program.Check(noneFalseReturns == 0
            && RoslynRules.HasCall(pickSafe, "NoneReflexFlow.RunNonePickSealed")
            && RoslynRules.HasCall(pickSafe, "ConsumeNoneIssue")
            && !RoslynRules.HasAssignmentTo(pickMethod, "_issuePending")
            && !RoslynRules.HasAssignmentTo(pickMethod, "run.ConsecutiveErrors")
            && idleReflex.DescendantNodes().OfType<TryStatementSyntax>().Any(t => t.Catches.Count > 0)
            && RoslynRules.HasCall(csPickSafe, "NoneReflexFlow.RunIdlePickSealed")
            && RoslynRules.HasIdentifier(csPickSafe, "IdleInCharge"),
            "NONE F5/Q7 wiring: NoneScriptPickSafe/CraftScriptPickSafe delegate to NoneReflexFlow sealed runners with seq-checked settlement");
    }

    static void Q2IdleNonInterference()
    {
        var cs = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var idlePick = RoslynRules.FindMethod(cs, "IdlePick");
        var idleApply = RoslynRules.FindMethod(cs, "IdleApply");
        Program.Check(RoslynRules.HasCall(idlePick, "TryBuildIdleReflex")
            && RoslynRules.HasStringLiteral(idleApply, "reflex", substring: false),
            "NONE Q2 idle work builds and applies reflex actions");

        // Non-interference: debt runs before _stepAreas; chat-only idle remains held; NoneIssueInCharge excludes idle/combat/menus
        var ss = RoslynRules.Parse("AIBrain.StepScript.cs");
        var stepPick = RoslynRules.FindMethod(ss, "StepScriptPickSafe");
        string nsSrc = Src("AIBrain.NoneScript.cs");
        Program.Check(RoslynRules.OrderOk(stepPick,
                n => RoslynRules.CallSpan(n, "TryPickBaseFill"),
                n => RoslynRules.CallSpan(n, "IdleHold"),
                n => RoslynRules.CallSpan(n, "StepScriptOwner"))
            && nsSrc.Contains("Goal.kind == GoalKind.None && !IdleInCharge")
            && AIRunGate.IdleHold(false, true, false, false, false, false, false),
            "NONE non-interference: debt precedes _stepAreas, NoneIssueInCharge excludes idle/combat, and issue-free idle stays held");
    }

    static void EmergencyPotionDeferAndCooldown()
    {
        var potRow = new NoneRow
        {
            Kind = "eat",
            Key = "eat:HealingPotion",
            ExKey = "eat:HealingPotion",
            Heal = true,
            HealHp = 30,
            HealsOverTime = false,
            HungerAdd = 0,
            Medicine = true,
        };
        var rows = L(potRow, Row("wait", "wait"));

        // Ready cooldown at low HP (20/100) drinks immediately with R3-비상물약
        var stReady = new NoneIssueState(301);
        var fReady = Facts(now: 10f, hp: 20, maxHp: 100);
        fReady.PotionCooldownLeft = 0f;
        var pReady = stReady.Decide(rows, fReady, P);
        Program.Check(pReady.Index == 0 && pReady.Rule == StepHealRule.EmergencyPotionRule && !pReady.ClearIssue,
            $"NONE S13 ready potion: rule={pReady.Rule}, idx={pReady.Index}");

        // On cooldown (5s left) with no regular food: defers reobserve instead of clearing issue
        var stCool = new NoneIssueState(302);
        var fCool = Facts(now: 10f, hp: 20, maxHp: 100);
        fCool.PotionCooldownLeft = 5f;
        var pCool = stCool.Decide(rows, fCool, P);
        Program.Check(pCool.Index == -1 && !pCool.ClearIssue && pCool.DeferSeconds >= 5f && pCool.Why.Contains("비상 치유 물약"),
            $"NONE S13 cooldown defer (potion only): defer={pCool.DeferSeconds:F1}s, clear={pCool.ClearIssue}, why='{pCool.Why}'");

        // Normal food eat-gap (8s/3s) does NOT block R3-비상물약; only EmergencyPotionGapSeconds (1.5s) defers reobserve
        var stFoodGap = new NoneIssueState(303);
        stFoodGap.LastHealEatAt = 5f;
        stFoodGap.LastEatAt = 5f;
        var fFoodGap = Facts(now: 10f, hp: 20, maxHp: 100);
        var pFoodGap = stFoodGap.Decide(rows, fFoodGap, P);
        Program.Check(pFoodGap.Index == 0 && pFoodGap.Rule == StepHealRule.EmergencyPotionRule && !pFoodGap.ClearIssue,
            $"NONE S13 emergency potion bypasses regular food 8s/3s gap: rule={pFoodGap.Rule}, idx={pFoodGap.Index}");

        var stPotGap = new NoneIssueState(306);
        stPotGap.LastEmergencyPotionAt = 9.2f;
        var fPotGap = Facts(now: 10f, hp: 20, maxHp: 100);
        var pPotGap = stPotGap.Decide(rows, fPotGap, P);
        Program.Check(pPotGap.Index == -1 && !pPotGap.ClearIssue && pPotGap.DeferSeconds >= 0.69f && pPotGap.DeferSeconds <= 0.8f && pPotGap.Why.Contains("비상 치유 물약"),
            $"NONE S13 emergency potion gap defer (1.5s): defer={pPotGap.DeferSeconds:F2}s, clear={pPotGap.ClearIssue}, why='{pPotGap.Why}'");

        // Even if the potion key was left out temporarily, active cooldown still schedules deferred reobserve instead of ClearIssue
        var stEx = new NoneIssueState(305);
        stEx.Leave("eat:HealingPotion", 5f, "시작 거절", 10f);
        var fEx = Facts(now: 10.5f, hp: 20, maxHp: 100);
        fEx.PotionCooldownLeft = 4f;
        var pEx = stEx.Decide(rows, fEx, P);
        Program.Check(pEx.Index == -1 && !pEx.ClearIssue && pEx.DeferSeconds >= 4f && pEx.Why.Contains("비상 치유 물약"),
            $"NONE S13 excluded-but-cooling preserves defer: defer={pEx.DeferSeconds:F1}s, clear={pEx.ClearIssue}");

        // Non-emergency HP (60/100) with potion only on cooldown: 0 defer
        var stCalm = new NoneIssueState(304);
        var fCalm = Facts(now: 10f, hp: 60, maxHp: 100);
        fCalm.PotionCooldownLeft = 5f;
        var pCalm = stCalm.Decide(rows, fCalm, P);
        Program.Check(pCalm.Index == -1 && pCalm.DeferSeconds == 0f,
            $"NONE S13 calm HP schedules no potion defer: defer={pCalm.DeferSeconds:F1}s");

        // Cross-area recent eat settle (0.5s): regular food defers while emergency potion after normal food still drinks immediately
        var berryRow = Row("eat", "eat:HeartBerry", heal: true, healHp: 20, hungerAdd: 10);
        var fCrossFood = Facts(now: 10f, hp: 35, maxHp: 100);
        fCrossFood.LastAteAgo = 0.1f;
        var pCrossFood = new NoneIssueState(307).Decide(L(berryRow, Row("wait", "wait")), fCrossFood, P);
        var fCrossPotOk = Facts(now: 10f, hp: 20, maxHp: 100);
        fCrossPotOk.LastAteAgo = 0.1f;
        fCrossPotOk.LastInstantPotionAteAgo = -1f;
        var pCrossPotOk = new NoneIssueState(308).Decide(rows, fCrossPotOk, P);
        var fCrossPotDefer = Facts(now: 10f, hp: 20, maxHp: 100);
        fCrossPotDefer.LastAteAgo = 0.1f;
        fCrossPotDefer.LastInstantPotionAteAgo = 0.1f;
        var pCrossPotDefer = new NoneIssueState(309).Decide(rows, fCrossPotDefer, P);
        Program.Check(pCrossFood.Index == -1 && !pCrossFood.ClearIssue && pCrossFood.DeferSeconds >= 0.45f && pCrossFood.DeferSeconds <= 0.60f
            && pCrossPotOk.Index == 0 && pCrossPotOk.Rule == StepHealRule.EmergencyPotionRule
            && pCrossPotDefer.Index == -1 && !pCrossPotDefer.ClearIssue && pCrossPotDefer.DeferSeconds >= 0.45f && pCrossPotDefer.DeferSeconds <= 0.60f,
            $"NONE S13 cross-area eat settle: foodDefer={pCrossFood.DeferSeconds:F2}s, potAfterFood={pCrossPotOk.Rule}, potDefer={pCrossPotDefer.DeferSeconds:F2}s");
    }
}
