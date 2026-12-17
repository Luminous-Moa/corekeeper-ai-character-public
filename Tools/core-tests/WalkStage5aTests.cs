// W5A — walk stage 5a tests (W5a-1..W5a-10, excluding W5a-7):
//   W5a-1: AIDestApproachRules BeginBuild revision reset, handback gates, ExhaustedKeys set (A->B->A block), sticky target & A/B alternating handback finite exhaustion
//   W5a-2: 90s no-closer clock, MaxTickDt clamp, Away combat exclusion, NotifyProgress, 1-tick x N round-trip cap vs multi-leg progress control
//   W5a-3: AIMoveRun two-contract separation (WorkApproach=false vs true, Way.HasSay/driftSay consumption, 120s bypass, Partial/ReplanPending guard, DestWalkOnly guard)
//   W5a-4: Real Decide(WorkApproach=true) outputs through FormatBlockReason + FormatNoCloserReason (4 causes, tail-strip before blockedTargets, 5-input UTF-8 parity)
//   W5a-5: Structured unseen chest errand classification (6 cases) & target-key-scoped RecordUnseenHandback
//   W5a-6: 6-area shared probes (byCode, pre-filters, and smelt/take/place/cook/store counterexamples via real ApproachScene)
//   W5a-8: Pure consumer lifecycles (maintenance and farm sequences) + CraftScript registration verification
//   W5a-9: CraftScriptState + ReleaseFailRest + CraftPick / CleanRelatedItems contract
//   W5a-10: Roslyn AST permanent structural & 4-site wiring guards + synthetic negative-snippet self-verification
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Unity.Mathematics;

public static class WalkStage5aTests
{
    static string ScriptsRoot => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
    static void Check(bool ok, string what) => Program.Check(ok, what);

    public static void Run()
    {
        W5a_1_BeginBuildHandbackExhaustedSetAndAlternatingClocks();
        W5a_2_NoCloserClockAwayNotifyAndOneTickRoundTripCap();
        W5a_3_MoveRunTwoContractSeparationPartialAndWalkOnly();
        W5a_4_RealDecideOutputFormattingAndFiveInputUtf8Parity();
        W5a_5_StructuredUnseenFailAndKeyScopedHandback();
        W5a_6_SixAreaProbesByCodeAndCounterexamples();
        W5a_8_ConsumerLifecyclesMaintenanceAndFarm();
        W5a_9_CraftScriptBlockPickAndReleaseFailRest();
        W5a_10_RoslynAstStructuralWiringGuardsAndSelfVerification();
        W5a_11_Delta1PlaceShapeAndPlanSlotChecks();
        W5a_12_Delta1DigFillUnseenAndReplanPendingChecks();
        S6_1_ReentryBoundaryAndPlaceShapeChestSkipChecks();
        ApproachRouteUnificationAndHandbackChecks();
        MidBuildWorkSkillFailAndCraftSafetyNetWiringChecks();
    }

    static DestApproachProbe MakeProbe(string key, int x, int y, bool eligible = true, bool direct = false, bool hasAlt = false,
        bool canActNow = false, int routeSteps = -1, string prefix = "상자 접근", bool walkOnly = false, string stationId = "")
        => new DestApproachProbe
        {
            Eligible = eligible,
            DirectNamed = direct,
            HasAlternative = hasAlt,
            CanActNow = canActNow,
            RouteSteps = routeSteps,
            X = x,
            Y = y,
            Prefix = prefix,
            TargetLabel = $"{prefix} ({x},{y})",
            TargetKey = key,
            RouteWhy = routeSteps < 0 ? "길 없음" : "",
            StationId = stationId,
            WalkOnly = walkOnly,
        };

    static MoveRunRow MoveExplore(int gx, int gy, int dir = 0, int fx = 25, int fy = 0)
        => new MoveRunRow
        {
            Kind = "explore",
            Key = $"travel:area:1:{gx},{gy}",
            ExKey = $"exit:{gx},{gy}",
            Dist = 3f,
            X = gx,
            Y = gy,
            GateSteps = 3,
            Path = 12,
            ExitMark = AIExploreJudge.ExitNew,
            HasFrontier = true,
            FX = fx,
            FY = fy,
            Mouth = new[] { (gx, gy, dir) },
        };

    static MoveRunRow MoveDestRow(int x, int y, bool walkOnly = false, int steps = 15, int walls = 1)
        => new MoveRunRow
        {
            Kind = "dig",
            Key = $"dig:{x},{y}",
            ExKey = $"dig:{x},{y}",
            X = x,
            Y = y,
            Dist = steps,
            Progress = true,
            Dest = true,
            DestSteps = steps,
            DestWalls = walls,
            WalkOnly = walkOnly,
        };

    static MoveRunRow MoveWait() => new MoveRunRow { Kind = "wait", Key = "wait", ExKey = "wait" };

    static MoveRunRow MoveContinue(bool walkOnly = false)
        => new MoveRunRow { Kind = "continue", Key = "continue", ExKey = "continue", WalkOnly = walkOnly };

    static int CountOccurrences(string text, string sub)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(sub)) return 0;
        int count = 0, idx = 0;
        while ((idx = text.IndexOf(sub, idx, StringComparison.Ordinal)) >= 0)
        {
            count++;
            idx += sub.Length;
        }
        return count;
    }

    static bool Utf8Equal(string actual, string expected)
        => Encoding.UTF8.GetBytes(actual ?? "").SequenceEqual(Encoding.UTF8.GetBytes(expected ?? ""));

    // W5a-1: BeginBuild revision reset, handback gates, ExhaustedKeys set (A->B->A block), and per-key alternating clocks.
    static void W5a_1_BeginBuildHandbackExhaustedSetAndAlternatingClocks()
    {
        var st = new DestApproachState();
        var pA = MakeProbe("chest:10,0", 10, 0, direct: true);
        var pB = MakeProbe("chest:0,20", 0, 20, direct: true);

        // First build on a fresh goal revision activates immediately.
        bool onA = AIDestApproachRules.BeginBuild(st, 1, "craft", in pA, 20f, out bool enteredA, out bool hbA, out bool reA);
        bool firstBuildOk = onA && enteredA && !hbA && !reA && st.Active && st.GoalRev == 1 && st.TargetKey == "chest:10,0";

        // Handback conditions: CanActNow, RouteSteps >= 0 (0 and positive), and !DirectNamed && HasAlternative.
        var pAct = MakeProbe("chest:10,0", 10, 0, direct: true, canActNow: true, routeSteps: -1);
        bool hbActOk = !AIDestApproachRules.BeginBuild(st, 1, "craft", in pAct, 20f, out _, out bool hb1, out _) && hb1 && !st.Active;

        // Re-activate at improved distance so handback count resets, then hand back via RouteSteps == 0 and RouteSteps == 7.
        AIDestApproachRules.BeginBuild(st, 1, "craft", in pA, 15f, out _, out _, out _);
        var pRoute0 = MakeProbe("chest:10,0", 10, 0, direct: true, routeSteps: 0);
        bool hbRoute0Ok = !AIDestApproachRules.BeginBuild(st, 1, "craft", in pRoute0, 15f, out _, out bool hb2, out _) && hb2 && !st.Active;

        AIDestApproachRules.BeginBuild(st, 1, "craft", in pA, 10f, out _, out _, out _);
        var pRoute7 = MakeProbe("chest:10,0", 10, 0, direct: true, routeSteps: 7);
        bool hbRoute7Ok = !AIDestApproachRules.BeginBuild(st, 1, "craft", in pRoute7, 10f, out _, out bool hb3, out _) && hb3 && !st.Active;

        // Non-named with alternative hands back; direct-named with alternative stays active.
        var pNonNamed = MakeProbe("station:Furnace@10,0", 10, 0, direct: false, hasAlt: false, routeSteps: -1);
        var pNonNamedAlt = MakeProbe("station:Furnace@10,0", 10, 0, direct: false, hasAlt: true, routeSteps: -1);
        var pDirectAlt = MakeProbe("station:Furnace@10,0", 10, 0, direct: true, hasAlt: true, routeSteps: -1);
        var stAlt = new DestApproachState();
        AIDestApproachRules.BeginBuild(stAlt, 2, "craft", in pNonNamed, 20f, out _, out _, out _);
        bool hbAltOk = !AIDestApproachRules.BeginBuild(stAlt, 2, "craft", in pNonNamedAlt, 20f, out _, out bool hb4, out _) && hb4 && !stAlt.Active;
        bool directIgnoresAltOk = AIDestApproachRules.BeginBuild(stAlt, 2, "craft", in pDirectAlt, 15f, out _, out bool hb5, out _) && !hb5 && stAlt.Active;

        // ExhaustedKeys set blocks A -> B -> A reentry within the same goal revision.
        var stEx = new DestApproachState();
        bool exOnA = AIDestApproachRules.BeginBuild(stEx, 5, "craft", in pA, 20f, out _, out _, out _);
        AIDestApproachRules.MarkExhausted(stEx);
        bool exOnB = AIDestApproachRules.BeginBuild(stEx, 5, "craft", in pB, 25f, out _, out _, out _);
        AIDestApproachRules.MarkExhausted(stEx);
        bool exReenterABlocked = !AIDestApproachRules.BeginBuild(stEx, 5, "craft", in pA, 20f, out _, out _, out _)
            && !stEx.Active
            && stEx.ExhaustedKeys.Contains("chest:10,0")
            && stEx.ExhaustedKeys.Contains("chest:0,20");
        // Switching to goalRev 6 clears ExhaustedKeys and activates A on first build immediately.
        bool newRevClearsEx = AIDestApproachRules.BeginBuild(stEx, 6, "craft", in pA, 20f, out bool enteredNewRev, out _, out _)
            && enteredNewRev && stEx.Active && stEx.ExhaustedKeys.Count == 0;

        // A/B alternating handback loop must exhaust finitely via per-key KeyClocks (fails with a single-slot clock).
        var stLoop = new DestApproachState();
        var pLoopA = MakeProbe("chest:10,0", 10, 0, direct: false);
        var pLoopAHb = MakeProbe("chest:10,0", 10, 0, direct: false, routeSteps: 3);
        var pLoopB = MakeProbe("chest:0,20", 0, 20, direct: false);
        var pLoopBHb = MakeProbe("chest:0,20", 0, 20, direct: false, routeSteps: 4);

        bool loopAExhausted = false, loopBExhausted = false;
        int loopRounds = 0;
        for (int round = 0; round < 6; round++)
        {
            loopRounds++;
            if (!loopAExhausted)
            {
                bool aOn = AIDestApproachRules.BeginBuild(stLoop, 10, "craft", in pLoopA, 20f, out _, out _, out bool aReEx);
                if (aReEx) loopAExhausted = true;
                else if (aOn) AIDestApproachRules.BeginBuild(stLoop, 10, "craft", in pLoopAHb, 20f, out _, out _, out _);
            }
            if (!loopBExhausted)
            {
                bool bOn = AIDestApproachRules.BeginBuild(stLoop, 10, "craft", in pLoopB, 25f, out _, out _, out bool bReEx);
                if (bReEx) loopBExhausted = true;
                else if (bOn) AIDestApproachRules.BeginBuild(stLoop, 10, "craft", in pLoopBHb, 25f, out _, out _, out _);
            }
            if (loopAExhausted && loopBExhausted) break;
        }
        bool altReentryOk = loopAExhausted && loopBExhausted
            && loopRounds == AIDestApproachRules.MaxNoProgressReentries + 2
            && stLoop.ExhaustedKeys.Contains("chest:10,0")
            && stLoop.ExhaustedKeys.Contains("chest:0,20");

        // Per-key accumulated NoCloserElapsed survives A -> handback -> B -> handback -> A alternation.
        var stClockAlt = new DestApproachState();
        AIDestApproachRules.BeginBuild(stClockAlt, 11, "craft", in pLoopA, 20f, out _, out _, out _);
        for (float t = 0f; t <= 50f; t += 0.5f) AIDestApproachRules.TickProgress(stClockAlt, 20f, t);
        float aElapsedBefore = stClockAlt.NoCloserElapsed;
        AIDestApproachRules.BeginBuild(stClockAlt, 11, "craft", in pLoopAHb, 20f, out _, out _, out _);

        AIDestApproachRules.BeginBuild(stClockAlt, 11, "craft", in pLoopB, 25f, out _, out _, out _);
        for (float t = 100f; t <= 130f; t += 0.5f) AIDestApproachRules.TickProgress(stClockAlt, 25f, t);
        AIDestApproachRules.BeginBuild(stClockAlt, 11, "craft", in pLoopBHb, 25f, out _, out _, out _);

        AIDestApproachRules.BeginBuild(stClockAlt, 11, "craft", in pLoopA, 20f, out _, out _, out _);
        float aElapsedRestored = stClockAlt.NoCloserElapsed;
        for (float t = 200f; t <= 240f; t += 0.5f) AIDestApproachRules.TickProgress(stClockAlt, 20f, t);
        bool altClockOk = Math.Abs(aElapsedBefore - 50f) < 0.01f
            && Math.Abs(aElapsedRestored - 50f) < 0.01f
            && AIDestApproachRules.IsNoCloserExhausted(stClockAlt);

        Check(firstBuildOk && hbActOk && hbRoute0Ok && hbRoute7Ok && hbAltOk && directIgnoresAltOk
            && exOnA && exOnB && exReenterABlocked && newRevClearsEx && altReentryOk && altClockOk,
            $"W5a-1. BeginBuild/handback/ExhaustedKeys/AB-alternation (first={firstBuildOk} hb={hbActOk && hbRoute0Ok && hbRoute7Ok && hbAltOk && directIgnoresAltOk} exSet={exReenterABlocked && newRevClearsEx} altReentry={altReentryOk} altClock={altClockOk})");
    }

    // W5a-2: 90s no-closer clock, MaxTickDt clamp, Away combat exclusion, NotifyProgress, 1-tick round-trip cap vs progress control.
    static void W5a_2_NoCloserClockAwayNotifyAndOneTickRoundTripCap()
    {
        var st = new DestApproachState();
        var p = MakeProbe("station:Furnace@30,0", 30, 0, direct: true);
        AIDestApproachRules.BeginBuild(st, 1, "craft", in p, 30f, out _, out _, out _);

        // First tick records LastTickAt with dt=0; a 10s jump clamps to MaxTickDt (0.5s).
        AIDestApproachRules.TickProgress(st, 30f, 10f);
        bool firstTickZero = st.NoCloserElapsed == 0f;
        AIDestApproachRules.TickProgress(st, 30f, 20f);
        bool clampedDt = Math.Abs(st.NoCloserElapsed - AIDestApproachRules.MaxTickDt) < 0.001f;

        // Distance improvement < 2 tiles does not reset; >= 2 tiles resets BestDist and NoCloserElapsed.
        AIDestApproachRules.TickProgress(st, 28.1f, 20.5f);
        bool smallGainKept = Math.Abs(st.BestDist - 30f) < 0.001f && Math.Abs(st.NoCloserElapsed - 1.0f) < 0.001f;
        AIDestApproachRules.TickProgress(st, 28.0f, 21.0f);
        bool gainResets = Math.Abs(st.BestDist - 28f) < 0.001f && st.NoCloserElapsed == 0f && st.NoProgressReentries == 0;

        // Tick 60s -> Away() -> 120s combat gap -> resume ticking 30s -> reaches 90s exact.
        float t = 100f;
        AIDestApproachRules.Away(st);
        for (int i = 0; i <= 120; i++, t += 0.5f) AIDestApproachRules.TickProgress(st, 28f, t);
        bool at60 = Math.Abs(st.NoCloserElapsed - 60f) < 0.01f && !AIDestApproachRules.IsNoCloserExhausted(st);
        AIDestApproachRules.Away(st);
        // 120s combat passes; first tick after combat adds 0s and preserves 60s.
        t += 120f;
        AIDestApproachRules.TickProgress(st, 28f, t);
        bool combatExcluded = Math.Abs(st.NoCloserElapsed - 60f) < 0.01f;
        for (int i = 0; i < 59; i++) { t += 0.5f; AIDestApproachRules.TickProgress(st, 28f, t); }
        bool before90 = !AIDestApproachRules.IsNoCloserExhausted(st) && Math.Abs(st.NoCloserElapsed - 89.5f) < 0.01f;
        t += 0.5f;
        AIDestApproachRules.TickProgress(st, 28f, t);
        bool at90 = AIDestApproachRules.IsNoCloserExhausted(st) && Math.Abs(st.NoCloserElapsed - 90f) < 0.01f;

        // NotifyProgress resets target key clock while keeping another key's clock intact.
        var pOther = MakeProbe("station:Anvil@5,5", 5, 5, direct: false);
        AIDestApproachRules.BeginBuild(st, 1, "craft", in pOther, 12f, out _, out _, out _);
        AIDestApproachRules.TickProgress(st, 12f, 500f);
        AIDestApproachRules.TickProgress(st, 12f, 500.5f);
        AIDestApproachRules.NotifyProgress(st, "station:Furnace@30,0");
        bool targetedNotifyOk = st.KeyClocks["station:Furnace@30,0"].NoCloserElapsed == 0f
            && st.KeyClocks["station:Furnace@30,0"].BestDist < 0f
            && Math.Abs(st.KeyClocks["station:Anvil@5,5"].NoCloserElapsed - 0.5f) < 0.001f;
        AIDestApproachRules.NotifyProgress(st, null);
        bool globalNotifyOk = st.NoCloserElapsed == 0f && st.BestDist < 0f && st.KeyClocks.Count == 0;

        // 1-tick active x N round trips (dt=0, 0s elapsed): exhausts immediately on reentry > MaxNoProgressReentries(3).
        var stOneTick = new DestApproachState();
        var pOne = MakeProbe("chest:40,0", 40, 0, direct: true);
        var pOneHb = MakeProbe("chest:40,0", 40, 0, direct: true, routeSteps: 5);
        bool firstEnter = AIDestApproachRules.BeginBuild(stOneTick, 2, "craft", in pOne, 30f, out _, out _, out bool re0);
        AIDestApproachRules.BeginBuild(stOneTick, 2, "craft", in pOneHb, 30f, out _, out _, out _);
        bool r1 = AIDestApproachRules.BeginBuild(stOneTick, 2, "craft", in pOne, 30f, out _, out _, out bool re1);
        AIDestApproachRules.BeginBuild(stOneTick, 2, "craft", in pOneHb, 30f, out _, out _, out _);
        bool r2 = AIDestApproachRules.BeginBuild(stOneTick, 2, "craft", in pOne, 30f, out _, out _, out bool re2);
        AIDestApproachRules.BeginBuild(stOneTick, 2, "craft", in pOneHb, 30f, out _, out _, out _);
        bool r3 = AIDestApproachRules.BeginBuild(stOneTick, 2, "craft", in pOne, 30f, out _, out _, out bool re3);
        AIDestApproachRules.BeginBuild(stOneTick, 2, "craft", in pOneHb, 30f, out _, out _, out _);
        bool r4 = AIDestApproachRules.BeginBuild(stOneTick, 2, "craft", in pOne, 30f, out _, out _, out bool re4);
        bool oneTickExhausted = firstEnter && !re0 && r1 && !re1 && r2 && !re2 && r3 && !re3
            && !r4 && re4
            && stOneTick.NoCloserElapsed == 0f
            && stOneTick.ExhaustedKeys.Contains("chest:40,0");

        // Control: multi-leg progress shortening by >= 2 tiles each leg succeeds across 6 round trips with NoProgressReentries == 0.
        var stProg = new DestApproachState();
        bool progOk = true;
        float[] legDists = { 40f, 36f, 32f, 28f, 24f, 20f, 16f };
        for (int i = 0; i < legDists.Length; i++)
        {
            bool active = AIDestApproachRules.BeginBuild(stProg, 3, "craft", in pOne, legDists[i], out _, out _, out bool reEx);
            progOk &= active && !reEx && stProg.NoProgressReentries == 0;
            AIDestApproachRules.BeginBuild(stProg, 3, "craft", in pOneHb, legDists[i], out _, out _, out _);
        }
        progOk &= !stProg.ExhaustedKeys.Contains("chest:40,0");

        Check(firstTickZero && clampedDt && smallGainKept && gainResets && at60 && combatExcluded && before90 && at90
            && targetedNotifyOk && globalNotifyOk && oneTickExhausted && progOk,
            $"W5a-2. 90s clock/Away/NotifyProgress/1-tick cap (clamp={firstTickZero && clampedDt} gain={smallGainKept && gainResets} away90={at60 && combatExcluded && before90 && at90} notify={targetedNotifyOk && globalNotifyOk} oneTickCap={oneTickExhausted} progCtrl={progOk})");
    }

    // W5a-3: AIMoveRun two-contract separation, intermediate notice consumption, cooldown bypass, partial guard, and DestWalkOnly guard.
    static void W5a_3_MoveRunTwoContractSeparationPartialAndWalkOnly()
    {
        var P = MoveRunParams.Default;

        // 1) WorkApproach = false preserves 120s ReplanGapSeconds, driftSay, and Way.HasSay.
        var memStd = new AIWayMemory();
        var stStd = new MoveRunState(1) { Way = memStd };
        var exRows = new List<MoveRow> { MoveExplore(3, 0), MoveExplore(0, 3, dir: 2, fx: 10, fy: 15), MoveWait() };
        stStd.Decide(exRows, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = false, HasDest = true, DestX = 10f, DestY = 0f, DestLabel = "지점",
            Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50, Way = memStd,
        }, P);
        // Drift from 10 to 30 (> 10 + 16) triggers driftSay and sets LastReplanAt = 15.
        var stdDrift = stStd.Decide(exRows, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = false, HasDest = true, DestX = 10f, DestY = 0f, DestLabel = "지점",
            Now = 15f, X = -20f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50, Way = memStd,
        }, P);
        // 1s later at now=16 with Nothing is suppressed by 120s ReplanGapSeconds.
        var stdCooldown = stStd.Decide(new List<MoveRow> { MoveWait() }, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = false, HasDest = true, DestX = 10f, DestY = 0f, DestLabel = "지점",
            Now = 16f, X = -20f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50, Way = memStd,
        }, P);
        bool stdPreserved = stdDrift.Replan && Math.Abs(stStd.LastReplanAt - 15f) < 0.01f && !stdCooldown.Replan;

        // 2) WorkApproach = true consumes driftSay + Way.HasSay without replan or LastReplanAt update,
        //    preserves AIWayMemory fled spot, and leaks 0 action_replan to a subsequent fresh goto state.
        var memWork = new AIWayMemory();
        var stWork = new MoveRunState(2) { Way = memWork, LastReplanAt = 100f };
        stWork.Decide(exRows, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, HasDest = true, DestX = 10f, DestY = 0f, DestLabel = "지목 상자 (10,0)",
            Now = 100f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50, Way = memWork,
        }, P);
        // Record two flights at (50, 50) (far from MoveExplore(3, 0) so the explore row stays usable).
        memWork.NoteFlight(50f, 50f, CombatFleeCause.Health, 100.2f, FightSpotParams.Default);
        memWork.NoteFlight(50f, 50f, CombatFleeCause.Health, 100.5f, FightSpotParams.Default);
        bool hadSayBefore = memWork.HasSay && memWork.FledSpots.Count == 1;
        // Trigger both driftSay (distance 10 -> 30) and Way.HasSay simultaneously.
        var workMid = stWork.Decide(exRows, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, HasDest = true, DestX = 10f, DestY = 0f, DestLabel = "지목 상자 (10,0)",
            Now = 101f, X = -20f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50, Way = memWork,
        }, P);
        bool workConsumed = hadSayBefore && !workMid.Replan
            && Math.Abs(stWork.LastReplanAt - 100f) < 0.01f
            && !memWork.HasSay
            && memWork.FledSpots.Count == 1 && memWork.FledSpots[0].Live;

        // New goto MoveRunState sharing the same AIWayMemory gets 0 leaked action_replan.
        var stFollowupGoto = new MoveRunState(3) { Way = memWork };
        var followupPick = stFollowupGoto.Decide(exRows, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = false, HasDest = true, DestX = 20f, DestY = 0f, DestLabel = "새 목적지",
            Now = 105f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50, Way = memWork,
        }, P);
        bool zeroLeakToNextGoto = !followupPick.Replan && memWork.FledSpots.Count == 1;

        // 3) 1s after LastReplanAt=100, Nothing / DestRestWait / Stall all bypass 120s gap immediately with exact WorkCause and untouched LastReplanAt.
        var stNothing = new MoveRunState(4) { LastReplanAt = 100f };
        var pNothing = stNothing.Decide(new List<MoveRow> { MoveWait() }, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, HasDest = true, DestX = 12f, DestY = -8f, DestLabel = "제작대 (12,-8)", DestJudged = true,
            Now = 101f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50,
        }, P);

        var stRest = new MoveRunState(5) { LastReplanAt = 100f };
        var dRow = MoveDestRow(12, -8);
        stRest.Leave(dRow.ExKey, 45f, "실패: 막힘", 100f);
        var pRest = stRest.Decide(new List<MoveRow> { dRow, MoveWait() }, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, HasDest = true, DestX = 12f, DestY = -8f, DestLabel = "제작대 (12,-8)", DestJudged = true,
            Now = 101f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50,
        }, P);

        var stStall = new MoveRunState(6) { LastReplanAt = 100f, StallSteps = P.MaxSelfSteps + 1 };
        var pStall = stStall.Decide(exRows, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, HasDest = true, DestX = 12f, DestY = -8f, DestLabel = "제작대 (12,-8)",
            Now = 101f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50,
        }, P);

        bool bypass3CausesOk = pNothing.Replan && pNothing.WorkCause == DestApproachCause.Nothing && Math.Abs(stNothing.LastReplanAt - 100f) < 0.01f
            && pRest.Replan && pRest.WorkCause == DestApproachCause.Rest && Math.Abs(stRest.LastReplanAt - 100f) < 0.01f
            && pStall.Replan && pStall.WorkCause == DestApproachCause.Stall && Math.Abs(stStall.LastReplanAt - 100f) < 0.01f;

        // 4) Partial = true or ReplanPending = true with Nothing -> Replan == false and 0 NoteWay(NoPath).
        var memPartial = new AIWayMemory();
        var stPartial = new MoveRunState(7) { Way = memPartial };
        var pPart = stPartial.Decide(new List<MoveRow> { MoveWait() }, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, Partial = true,
            HasDest = true, DestX = 10f, DestY = 0f, DestLabel = "상자 (10,0)", DestJudged = true,
            Now = 50f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50, Way = memPartial,
        }, P);
        var pPend = stPartial.Decide(new List<MoveRow> { MoveWait() }, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, ReplanPending = true,
            HasDest = true, DestX = 10f, DestY = 0f, DestLabel = "상자 (10,0)", DestJudged = true,
            Now = 51f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50, Way = memPartial,
        }, P);
        bool partialGuardOk = !pPart.Replan && pPart.WorkCause == DestApproachCause.None
            && !pPend.Replan && pPend.WorkCause == DestApproachCause.None
            && memPartial.Live.Count == 0;

        // 5) DestWalkOnly = true blocks takeover/continuation of a running non-WalkOnly dig and non-WalkOnly dig rows,
        //    while permitting WalkOnly = true dig rows and continuing a running WalkOnly = true dig.
        var stWo = new MoveRunState(8);
        var digBreak = MoveDestRow(10, 0, walkOnly: false, steps: 8, walls: 2);
        var digWalk = MoveDestRow(11, 0, walkOnly: true, steps: 12, walls: 0);
        // Start with non-WalkOnly dig committed.
        stWo.Decide(new List<MoveRow> { digBreak, MoveWait() }, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, DestWalkOnly = false,
            HasDest = true, DestX = 10f, DestY = 0f, DestLabel = "기지 자리",
            Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50,
        }, P);
        // Now DestWalkOnly flips true while dig:10,0 is running (continue.WalkOnly == false): must NOT continue or pick digBreak; picks digWalk.
        var rowsWo = new List<MoveRow> { MoveContinue(walkOnly: false), digBreak, digWalk, MoveWait() };
        var pickWo = stWo.Decide(rowsWo, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, DestWalkOnly = true, RunningKey = digBreak.Key,
            HasDest = true, DestX = 10f, DestY = 0f, DestLabel = "기지 자리",
            Now = 11f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50,
        }, P);
        // Next tick digWalk is running with continue.WalkOnly == true: DestWalkOnly allows continuing it!
        var rowsWoCont = new List<MoveRow> { MoveContinue(walkOnly: true), digBreak, digWalk, MoveWait() };
        var pickWoCont = stWo.Decide(rowsWoCont, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, DestWalkOnly = true, RunningKey = digWalk.Key,
            HasDest = true, DestX = 10f, DestY = 0f, DestLabel = "기지 자리",
            Now = 12f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50,
        }, P);
        // follow: non-WalkOnly running skill under DestWalkOnly=true MUST NOT be continued or inherited!
        var rowsFollowWo = new List<MoveRow> { MoveContinue(walkOnly: false), digBreak, digWalk, MoveWait() };
        var pickFollowWo = stWo.Decide(rowsFollowWo, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, DestWalkOnly = true, RunningKey = "follow:member1",
            HasDest = true, DestX = 10f, DestY = 0f, DestLabel = "기지 자리",
            Now = 13f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50,
        }, P);
        bool walkOnlyOk = pickWo.Index == 2 && rowsWo[pickWo.Index].WalkOnly
            && pickWoCont.Index == 0 && rowsWoCont[pickWoCont.Index].Kind == "continue"
            && pickFollowWo.Index == 2 && rowsFollowWo[pickFollowWo.Index].WalkOnly;

        Check(stdPreserved && workConsumed && zeroLeakToNextGoto && bypass3CausesOk && partialGuardOk && walkOnlyOk,
            $"W5a-3. MoveRun two-contract separation (std={stdPreserved} consume={workConsumed} noLeak={zeroLeakToNextGoto} bypass3={bypass3CausesOk} partial={partialGuardOk} walkOnly={walkOnlyOk})");
    }

    // W5a-4: Feed REAL Decide(WorkApproach=true) outputs into FormatBlockReason + FormatNoCloserReason + 5-input UTF-8 byte parity.
    static void W5a_4_RealDecideOutputFormattingAndFiveInputUtf8Parity()
    {
        var P = MoveRunParams.Default;
        const string blockedList = "문 (5,-3)";

        // 1) Real Nothing output
        var stN = new MoveRunState(10);
        var pN = stN.Decide(new List<MoveRow> { MoveWait() }, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, HasDest = true, DestX = 12f, DestY = -8f,
            DestLabel = "제작대 CopperWorkbench (12,-8)", DestWhy = "벽으로 막힘", DestJudged = true,
            Now = 20f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50,
        }, P);
        string msgN = AIDestApproachRules.FormatBlockReason("제작대 접근", pN.ReplanReason, "제작대 CopperWorkbench (12,-8)", 12, -8, blockedList);

        // 2) Real Rest output
        var stR = new MoveRunState(11);
        var dr = MoveDestRow(12, -8);
        stR.Leave(dr.ExKey, 45f, "실패: 막힘", 20f);
        var pR = stR.Decide(new List<MoveRow> { dr, MoveWait() }, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, HasDest = true, DestX = 12f, DestY = -8f,
            DestLabel = "가공 시설 Furnace (12,-8)", DestJudged = true,
            Now = 25f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50,
        }, P);
        string msgR = AIDestApproachRules.FormatBlockReason("가공 시설 접근", pR.ReplanReason, "가공 시설 Furnace (12,-8)", 12, -8, blockedList);

        // 3) Real Stall output
        var stS = new MoveRunState(12) { StallSteps = P.MaxSelfSteps + 1 };
        var pS = stS.Decide(new List<MoveRow> { MoveExplore(3, 0), MoveWait() }, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, HasDest = true, DestX = 12f, DestY = -8f,
            DestLabel = "요리 솥 (12,-8)",
            Now = 40f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50,
        }, P);
        string msgS = AIDestApproachRules.FormatBlockReason("요리 솥 접근", pS.ReplanReason, "요리 솥 (12,-8)", 12, -8, blockedList);

        // 4) NoCloser & 5) Reentry standalone reasons
        string msgNoCloser = AIDestApproachRules.FormatNoCloserReason("놓기 자리 접근", "놓기 자리 (12,-8)", 12, -8, 90f, 18f, 20f, blockedList);
        string msgReentry = AIDestApproachRules.FormatReentryReason("상자 접근", "상자 (12,-8)", 12, -8, AIDestApproachRules.MaxNoProgressReentries, 18f, 20f, blockedList);

        // Also test tail-strip ordering when a raw reason carries the waiting tail.
        string msgWithTail = AIDestApproachRules.FormatBlockReason("지목 상자 접근", pN.ReplanReason + " 스크립트는 답을 기다리는 동안 서 있음.", "지목 상자 (12,-8)", 12, -8, blockedList);

        const string wantN = "제작대 접근: 제작대 CopperWorkbench (12,-8)까지 아는 길 없음(벽으로 막힘). 목적지 쪽 탐험 0번, 파기 0번 해 봄. 지금 목적지에서 14칸. 못 본 곳 파기 0번 해 봄. 이 목적지까지 길 없음으로 판정. 스스로 바꿔 본 횟수 0(한도 3), 잠시 뺀 것 0개. 갈 수 없는 곳: 문 (5,-3)";
        const string wantR = "가공 시설 접근: 가공 시설 Furnace (12,-8)로 가는 길이 실패해 잠시 쉬는 중(실패: 막힘, 40초 남음) — 다른 접근 후보가 없어 중단. 지금 목적지에서 14칸. 스스로 바꿔 본 횟수 0(한도 3), 잠시 뺀 것 1개: 파기 칸 (12,-8): 실패: 막힘 — 40초 뒤 다시 고름. 갈 수 없는 곳: 문 (5,-3)";
        const string wantS = "요리 솥 접근: 요리 솥 (12,-8) 쪽으로 진척 없이 0초. 목적지 쪽 탐험 1번, 파기 0번 해 봄. 지금 목적지에서 14칸. 못 본 곳 파기 0번 해 봄. 스스로 바꿔 본 횟수 4(한도 3), 잠시 뺀 것 0개. 갈 수 없는 곳: 문 (5,-3)";
        const string wantNoCloser = "놓기 자리 접근: 놓기 자리 (12,-8) 쪽으로 90초 동안 더 다가가지 못함(가장 가까웠던 18칸, 지금 20칸) 갈 수 없는 곳: 문 (5,-3)";
        const string wantReentry = "상자 접근: 상자 (12,-8) 쪽으로 진척 없이 재진입 4회(상한 3회, 가장 가까웠던 18칸, 지금 20칸) 갈 수 없는 곳: 문 (5,-3)";
        const string wantWithTail = "지목 상자 접근: 제작대 CopperWorkbench (12,-8)까지 아는 길 없음(벽으로 막힘). 목적지 쪽 탐험 0번, 파기 0번 해 봄. 지금 목적지에서 14칸. 못 본 곳 파기 0번 해 봄. 이 목적지까지 길 없음으로 판정. 스스로 바꿔 본 횟수 0(한도 3), 잠시 뺀 것 0개. 갈 수 없는 곳: 문 (5,-3)";

        bool exactAll5Ok = pN.WorkCause == DestApproachCause.Nothing && msgN == wantN
            && pR.WorkCause == DestApproachCause.Rest && msgR == wantR
            && pS.WorkCause == DestApproachCause.Stall && msgS == wantS
            && msgNoCloser == wantNoCloser
            && msgReentry == wantReentry
            && msgWithTail == wantWithTail;

        // Exact UTF-8 byte-for-byte parity with legacy AIChestApproachRules.FormatBlockReason across all 5 inputs.
        string inNull = AIDestApproachRules.FormatBlockReason("지목 상자 접근", null, "지목 상자 (7,-3)", 7, -3);
        string inEmpty = AIDestApproachRules.FormatBlockReason("지목 상자 접근", "", "지목 상자 (7,-3)", 7, -3);
        string inSpaces = AIDestApproachRules.FormatBlockReason("지목 상자 접근", "   ", "지목 상자 (7,-3)", 7, -3);
        string inNoGap = AIDestApproachRules.FormatBlockReason("지목 상자 접근", "가기:막힘", "지목 상자 (7,-3)", 7, -3);
        string inTrimmed = AIDestApproachRules.FormatBlockReason("지목 상자 접근", "  가기: 막힘  ", "지목 상자 (7,-3)", 7, -3);
        string inAlready = AIDestApproachRules.FormatBlockReason("지목 상자 접근", "지목 상자 접근: 이미 붙음", "지목 상자 (7,-3)", 7, -3);
        string inTailed = AIDestApproachRules.FormatBlockReason("지목 상자 접근", "가기: 막힘. 스크립트는 답을 기다리는 동안 서 있음.", "지목 상자 (7,-3)", 7, -3);

        bool parityOk = Utf8Equal(inNull, "지목 상자 접근: 지목 상자 (7,-3)까지 갈 길을 찾지 못함")
            && Utf8Equal(inEmpty, "지목 상자 접근: 지목 상자 (7,-3)까지 갈 길을 찾지 못함")
            && Utf8Equal(inSpaces, "지목 상자 접근: 지목 상자 (7,-3)까지 갈 길을 찾지 못함")
            && Utf8Equal(inNoGap, "지목 상자 접근:막힘")
            && Utf8Equal(inTrimmed, "지목 상자 접근: 막힘")
            && Utf8Equal(inAlready, "지목 상자 접근: 이미 붙음")
            && Utf8Equal(inTailed, "지목 상자 접근: 막힘.");

        Check(exactAll5Ok && parityOk,
            $"W5a-4. Real Decide->FormatBlockReason exact full-string 5 kinds + 5-input UTF-8 parity (exact5={exactAll5Ok} parity={parityOk})");

        // Q1: first NoPath sets NoPathJudged=true, copies prior '지난 실패' before NoteWay (no duplicate self-cite),
        // handles null NoteWay (sentence shown, WorkWay empty), and renders sentence on non-WorkApproach dest too.
        var stPrior = new MoveRunState(13);
        var wmPrior = new AIWayMemory();
        var pFirst = stPrior.Decide(new List<MoveRow> { MoveWait() }, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, HasDest = true, DestX = 12f, DestY = -8f,
            DestLabel = "제작대 CopperWorkbench (12,-8)",
            DestJudged = true, DestWhy = "벽으로 막힘",
            Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50,
            Way = wmPrior,
        }, P);
        var stNullSave = new MoveRunState(14);
        var wmZeroId = new AIWayMemory { NextId = 0 };
        var pNullSave = stNullSave.Decide(new List<MoveRow> { MoveWait() }, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, HasDest = true, DestX = 12f, DestY = -8f,
            DestLabel = "제작대 CopperWorkbench (12,-8)",
            DestJudged = true, DestWhy = "벽으로 막힘",
            Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50,
            Way = wmZeroId,
        }, P);
        var stPlainDest = new MoveRunState(15);
        var pPlainDest = stPlainDest.Decide(new List<MoveRow> { MoveWait() }, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = false, HasDest = true, DestX = 12f, DestY = -8f,
            DestLabel = "목적지 (12,-8)",
            DestJudged = true, DestWhy = "벽으로 막힘",
            Now = 20f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50,
            Way = new AIWayMemory(),
        }, P);
        Check(pFirst.NoPathJudged && pFirst.WorkWay.id > 0 && pFirst.ReplanReason.Contains(AIFacilityNoPath.JudgedLine) && !pFirst.ReplanReason.Contains("지난 실패")
            && pNullSave.NoPathJudged && pNullSave.WorkWay.id == 0 && pNullSave.ReplanReason.Contains(AIFacilityNoPath.JudgedLine)
            && pPlainDest.NoPathJudged && pPlainDest.ReplanReason.Contains(AIFacilityNoPath.JudgedLine),
            "W5a-4 Q1. first NoPath copies past before NoteWay, renders JudgedLine without self-cite, handles zero-id save without identity, and covers non-WorkApproach dest");
    }

    // W5a-5: Structured unseen errand fail (6 cases) and target-key-scoped RecordUnseenHandback.
    static void W5a_5_StructuredUnseenFailAndKeyScopedHandback()
    {
        var nwUnseenBlock = new NoWayFacts { Start = (0, 0), Goal = (10, 0), Closest = (5, 0), GoalOpen = true };
        nwUnseenBlock.Blocks.Add((NoWayBlock.Unseen, "", "", new List<(int x, int y)> { (6, 0) }));

        var nwUnseenGoal = new NoWayFacts { Start = (0, 0), Goal = (10, 0), Closest = (9, 0), GoalOpen = false, GoalBlock = (NoWayBlock.Unseen, "", "") };

        // Case 4: all neighbors observed non-walkable (Water/Wall), even if display text mentions no stand.
        var nwObservedWaterWall = new NoWayFacts { Start = (0, 0), Goal = (10, 0), Closest = (5, 0), GoalOpen = true };
        nwObservedWaterWall.Blocks.Add((NoWayBlock.Water, "Water", "", new List<(int x, int y)> { (6, 0) }));
        nwObservedWaterWall.Blocks.Add((NoWayBlock.Wall, "WallStone", "", new List<(int x, int y)> { (7, 0) }));

        // Case 5: mixed Wall (tool-short note) + Unseen.
        var nwMixed = new NoWayFacts { Start = (0, 0), Goal = (10, 0), Closest = (5, 0), GoalOpen = true };
        nwMixed.Blocks.Add((NoWayBlock.Wall, "WallStone", "도구 부족", new List<(int x, int y)> { (6, 0) }));
        nwMixed.Blocks.Add((NoWayBlock.Unseen, "", "", new List<(int x, int y)> { (7, 0) }));

        bool c1 = AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.WalkBlocked, false, nwUnseenBlock, false)
            && AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.WalkBlocked, false, nwUnseenGoal, false);
        bool c2 = AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.WalkBlocked, true, null, false);
        bool c3 = AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.WalkBlocked, false, null, true);
        bool c4 = !AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.WalkBlocked, false, nwObservedWaterWall, false);
        bool c5 = AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.WalkBlocked, false, nwMixed, false);
        bool c6 = !AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.ChestFull, true, nwUnseenBlock, true)
            && !AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.MissingItem, true, nwUnseenBlock, true)
            && !AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.Other, true, nwUnseenBlock, true)
            && !AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.None, true, nwUnseenBlock, true);

        // MapConnects or Failed NoWayFacts must not report unseen.
        var nwConnected = new NoWayFacts { MapConnects = true, GoalOpen = false, GoalBlock = (NoWayBlock.Unseen, "", "") };
        var nwFailed = new NoWayFacts { Failed = true, GoalOpen = false, GoalBlock = (NoWayBlock.Unseen, "", "") };
        bool guardOk = !AIDestApproachRules.HasUnseenNoWay(null)
            && !AIDestApproachRules.HasUnseenNoWay(nwConnected)
            && !AIDestApproachRules.HasUnseenNoWay(nwFailed);

        // RecordUnseenHandback updates ONLY targetKey's clock (not the currently active st.TargetKey) and exhausts at > 3.
        var st = new DestApproachState();
        var pActive = MakeProbe("chest:1,1", 1, 1, direct: false);
        AIDestApproachRules.BeginBuild(st, 7, "craft", in pActive, 20f, out _, out _, out _);

        bool hb1 = AIDestApproachRules.RecordUnseenHandback(st, 7, "chest:9,9", 25f);
        bool hb2 = AIDestApproachRules.RecordUnseenHandback(st, 7, "chest:9,9", 25f);
        bool hb3 = AIDestApproachRules.RecordUnseenHandback(st, 7, "chest:9,9", 25f);
        bool hb4 = AIDestApproachRules.RecordUnseenHandback(st, 7, "chest:9,9", 25f);
        bool keyScopedOk = hb1 && hb2 && hb3 && !hb4
            && st.ExhaustedKeys.Contains("chest:9,9")
            && !st.ExhaustedKeys.Contains("chest:1,1")
            && st.TargetKey == "chest:1,1"
            && st.Active
            && st.KeyClocks["chest:1,1"].NoProgressReentries == 0;

        Check(c1 && c2 && c3 && c4 && c5 && c6 && guardOk && keyScopedOk,
            $"W5a-5. Structured unseen fail 6 cases & key-scoped handback (c1={c1} c2={c2} c3={c3} c4={c4} c5={c5} c6={c6} guard={guardOk} keyScoped={keyScopedOk})");
    }

    // W5a-6: Real 6-area approach probes via ApproachScene (byCode blocking, pre-filters, and 5 domain counterexamples).
    static void W5a_6_SixAreaProbesByCodeAndCounterexamples()
    {
        var w = new ApproachScene.World();
        var p = new ApproachScene.Entity { Index = 1 };
        var obs = new ApproachScene.AIObservation { pos = float3.zero };

        // 1) byCode == true blocks approach entry across Craft/Smelt/Place/Cook probes (Store/Take covered on real AIInventoryMenu in inventory-menu-tests).
        ApproachScene.SceneReset.All();
        ApproachScene.AIMemory.Remembered.Add(new ApproachScene.AIMemory.Station { id = ApproachScene.ObjectID.CopperWorkbench, tile = new int2(20, 0) });
        ApproachScene.AICraft.ManualSet.Add(ApproachScene.ObjectID.CopperWorkbench);
        ApproachScene.AICraft.PrefabRecipeMap[ApproachScene.ObjectID.CopperWorkbench] = new List<ApproachScene.ObjectID> { ApproachScene.ObjectID.Torch };
        ApproachScene.AISmelt.Stations.Add(new ApproachScene.AISmelt.Known { key = "station:Furnace@20,0", id = ApproachScene.ObjectID.Furnace, tile = new int2(20, 0) });
        ApproachScene.AISmelt.Recipes[(ApproachScene.ObjectID.Furnace, ApproachScene.ObjectID.CopperBar)] = new ApproachScene.AISmelt.RecipeInfo { Input = "CopperOre", PerOutput = 1 };
        ApproachScene.AISmelt.BagInputCount = 5;
        ApproachScene.AIBody.Bag[ApproachScene.ObjectID.Torch] = 5;
        ApproachScene.AIPlaceGoal.CurrentTarget = new ApproachScene.AIPlaceGoal.PlaceTarget { Ref = new PlaceRef { Kind = "tile" }, Center = new int2(20, 0), ExactTile = true };
        ApproachScene.AICook.KnownPotList.Add(new ApproachScene.AICook.PotMem { tile = new int2(20, 0) });

        bool byCodeCraft = !ApproachScene.AICraft.EvaluateCraftApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Craft, item = ApproachScene.ObjectID.Torch, count = 1, where = "station:CopperWorkbench@20,0", whereExplicit = true, byCode = true }, "", false, null, null, null).Eligible
            && ApproachScene.AICraft.EvaluateCraftApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Craft, item = ApproachScene.ObjectID.Torch, count = 1, where = "station:CopperWorkbench@20,0", whereExplicit = true, byCode = false }, "", false, null, null, null).Eligible;
        bool byCodeSmelt = !ApproachScene.AISmelt.EvaluateSmeltApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Smelt, mode = "put", item = ApproachScene.ObjectID.CopperBar, count = 1, where = "station:Furnace@20,0", whereExplicit = true, byCode = true }, "", null).Eligible
            && ApproachScene.AISmelt.EvaluateSmeltApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Smelt, mode = "put", item = ApproachScene.ObjectID.CopperBar, count = 1, where = "station:Furnace@20,0", whereExplicit = true, byCode = false }, "", null).Eligible;
        bool byCodePlace = !ApproachScene.AIPlaceGoal.EvaluatePlaceApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Place, item = ApproachScene.ObjectID.Torch, count = 1, where = "tile:20,0", whereExplicit = true, byCode = true }, "", 0, 3).Eligible
            && ApproachScene.AIPlaceGoal.EvaluatePlaceApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Place, item = ApproachScene.ObjectID.Torch, count = 1, where = "tile:20,0", whereExplicit = true, byCode = false }, "", 0, 3).Eligible;
        bool byCodeCook = !ApproachScene.AICook.EvaluateCookApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Cook, mode = "put", where = "pot:CookingPot@20,0", whereExplicit = true, byCode = true }, "", false, null, null).Eligible
            && ApproachScene.AICook.EvaluateCookApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Cook, mode = "put", where = "pot:CookingPot@20,0", whereExplicit = true, byCode = false }, "", false, null, null).Eligible;
        bool byCodeAll4Ok = byCodeCraft && byCodeSmelt && byCodePlace && byCodeCook;

        // 2) Smelt counterexamples:
        //    (a) Confirmed material shortage WITH a known route to Furnace A -> probe Eligible == false AND ResolveOffscreenStation returns null with confirmedShort == true (non-vacuous 0 walk!).
        //    (b) Non-named (whereExplicit=false, !byCode) with A pinned & no route, B reachable -> probe HasAlternative == true AND ResolveOffscreenStation switches k from A to B!
        ApproachScene.SceneReset.All();
        var furA = new ApproachScene.AISmelt.Known { key = "station:Furnace@20,0", id = ApproachScene.ObjectID.Furnace, tile = new int2(20, 0) };
        var furB = new ApproachScene.AISmelt.Known { key = "station:Furnace@30,0", id = ApproachScene.ObjectID.Furnace, tile = new int2(30, 0) };
        ApproachScene.AISmelt.Stations.Add(furA);
        ApproachScene.AISmelt.Stations.Add(furB);
        ApproachScene.AISmelt.Recipes[(ApproachScene.ObjectID.Furnace, ApproachScene.ObjectID.CopperBar)] = new ApproachScene.AISmelt.RecipeInfo { Input = "CopperOre", PerOutput = 2 };
        ApproachScene.AISmelt.BagInputCount = 0;
        ApproachScene.AISmelt.ChestInputCount = 1; // < 2 -> confirmed short
        ApproachScene.AISmelt.UnseenNote = "";
        ApproachScene.AIApproach.Routes[new int2(21, 0)] = new ApproachScene.TunnelPlan(5); // Route EXISTS to A so confirmedShort check is non-vacuous!
        var gSmeltShort = new ApproachScene.AIGoal { kind = GoalKind.Smelt, mode = "put", item = ApproachScene.ObjectID.CopperBar, count = 1, where = "station:Furnace@20,0", whereExplicit = true };
        var pSmeltShort = ApproachScene.AISmelt.EvaluateSmeltApproach(w, p, obs, gSmeltShort, "", null);
        var kShort = furA;
        var walkShort = ApproachScene.AISmelt.TestResolveOffscreen(w, p, gSmeltShort, ApproachScene.AISmelt.Stations, 0, ref kShort, out _, out _, out string shortWhy, out bool confirmedShort);
        bool smeltShortOk = !pSmeltShort.Eligible && walkShort == null && confirmedShort && !string.IsNullOrEmpty(shortWhy);

        // Now give enough materials and route ONLY to B (tile 30,0 -> stand 31,0); goal is non-named with A pinned as g.where.
        ApproachScene.AIApproach.Routes.Clear();
        ApproachScene.AISmelt.BagInputCount = 4;
        ApproachScene.AIApproach.Routes[new int2(31, 0)] = new ApproachScene.TunnelPlan(6);
        var gSmeltAlt = new ApproachScene.AIGoal { kind = GoalKind.Smelt, mode = "put", item = ApproachScene.ObjectID.CopperBar, count = 1, where = "station:Furnace@20,0", whereExplicit = false, byCode = false };
        var pSmeltAlt = ApproachScene.AISmelt.EvaluateSmeltApproach(w, p, obs, gSmeltAlt, "", null);
        var kAlt = furA;
        var walkAlt = ApproachScene.AISmelt.TestResolveOffscreen(w, p, gSmeltAlt, ApproachScene.AISmelt.Stations, 0, ref kAlt, out _, out _, out _, out bool altShort);
        bool smeltAltBOk = pSmeltAlt.Eligible && !pSmeltAlt.DirectNamed && pSmeltAlt.HasAlternative
            && walkAlt != null && !altShort && ReferenceEquals(kAlt, furB);

        // 3) Place counterexample: in-area with 0 candidates (!beyond) and visible physically-blocked exact tile -> Eligible == false (0 fake alternatives);
        //    plan:id with no route -> Eligible == true && WalkOnly == true; plan:id confirmed impossible -> Eligible == false.
        ApproachScene.SceneReset.All();
        ApproachScene.AIBody.Bag[ApproachScene.ObjectID.Torch] = 4;
        ApproachScene.AIPlaceGoal.InAreaFlag = true;
        ApproachScene.AIPlaceGoal.CurrentTarget = new ApproachScene.AIPlaceGoal.PlaceTarget
        {
            Ref = new PlaceRef { Kind = "base" }, Center = new int2(0, 0), AreaR = 4f, ExactTile = false,
        };
        var gPlaceFull = new ApproachScene.AIGoal { kind = GoalKind.Place, item = ApproachScene.ObjectID.Torch, count = 1, where = "base", whereExplicit = false };
        bool placeAreaFullFalse = !ApproachScene.AIPlaceGoal.EvaluatePlaceApproach(w, p, obs, gPlaceFull, "", 0, 3).Eligible;

        ApproachScene.AIPlaceGoal.CurrentTarget = new ApproachScene.AIPlaceGoal.PlaceTarget
        {
            Ref = new PlaceRef { Kind = "tile" }, Center = new int2(2, 0), ExactTile = true,
        };
        ApproachScene.AIPlaceSpot.ForTileOk = false;
        ApproachScene.AIPlaceSpot.ForTileNoStand = false;
        var gPlaceExactBlocked = new ApproachScene.AIGoal { kind = GoalKind.Place, item = ApproachScene.ObjectID.Torch, count = 1, where = "tile:2,0", whereExplicit = true };
        bool placeVisibleBlockedFalse = !ApproachScene.AIPlaceGoal.EvaluatePlaceApproach(w, p, obs, gPlaceExactBlocked, "", 0, 3).Eligible;

        ApproachScene.AIPlaceGoal.PlanPlaceFlag = true;
        ApproachScene.AIPlaceGoal.CurrentTarget = new ApproachScene.AIPlaceGoal.PlaceTarget { Ref = new PlaceRef { Kind = "plan", Item = "p1" }, Center = new int2(15, 0) };
        ApproachScene.AIBasePlanPlace.NextProbe = new ApproachScene.AIBasePlanPlace.PlanSlotProbe { Handled = true, ConfirmedImpossible = true };
        bool planImpossibleFalse = !ApproachScene.AIPlaceGoal.EvaluatePlaceApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Place, item = ApproachScene.ObjectID.Torch, count = 1, where = "plan:p1", whereExplicit = true }, "", 0, 3).Eligible;
        ApproachScene.AIBasePlanPlace.NextProbe = new ApproachScene.AIBasePlanPlace.PlanSlotProbe { Handled = true, HasTarget = true, RouteSteps = -1, X = 15, Y = 0, TargetKey = "plan:15,0" };
        var pPlanWalk = ApproachScene.AIPlaceGoal.EvaluatePlaceApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Place, item = ApproachScene.ObjectID.Torch, count = 1, where = "plan:p1", whereExplicit = true }, "", 0, 3);
        bool placeCounterOk = placeAreaFullFalse && placeVisibleBlockedFalse && planImpossibleFalse
            && pPlanWalk.Eligible && pPlanWalk.WalkOnly && pPlanWalk.DirectNamed && pPlanWalk.RouteSteps < 0;

        // 5) Cook counterexample: remembered pot tile is visible (CanSee == true) but live pot entity is gone -> Eligible == false;
        //    when tile is out of view (CanSee == false) -> Eligible == true.
        ApproachScene.SceneReset.All();
        ApproachScene.AICook.KnownPotList.Add(new ApproachScene.AICook.PotMem { tile = new int2(3, 0) }); // within default CanSee(8)
        var gCookDirect = new ApproachScene.AIGoal { kind = GoalKind.Cook, mode = "put", where = "pot:CookingPot@3,0", whereExplicit = true };
        var gCookNonNamed = new ApproachScene.AIGoal { kind = GoalKind.Cook, mode = "put", where = "", whereExplicit = false };
        bool cookGoneVisibleDirectFalse = !ApproachScene.AICook.EvaluateCookApproach(w, p, obs, gCookDirect, "", false, null, null).Eligible;
        bool cookGoneVisibleNonNamedFalse = !ApproachScene.AICook.EvaluateCookApproach(w, p, obs, gCookNonNamed, "", false, null, null).Eligible;
        ApproachScene.AIVision.CanSeeFn = (_, __) => false;
        bool cookOutOfViewTrue = ApproachScene.AICook.EvaluateCookApproach(w, p, obs, gCookDirect, "", false, null, null).Eligible
            && ApproachScene.AICook.EvaluateCookApproach(w, p, obs, gCookNonNamed, "", false, null, null).Eligible;
        bool cookCounterOk = cookGoneVisibleDirectFalse && cookGoneVisibleNonNamedFalse && cookOutOfViewTrue;

        // 5) Craft pre-filter: confirmed material shortage at remembered station -> Eligible == false;
        //    station:CopperWorkbench without '@' -> DirectNamed == false.
        ApproachScene.SceneReset.All();
        ApproachScene.AIMemory.Remembered.Add(new ApproachScene.AIMemory.Station { id = ApproachScene.ObjectID.CopperWorkbench, tile = new int2(20, 0) });
        ApproachScene.AICraft.ManualSet.Add(ApproachScene.ObjectID.CopperWorkbench);
        ApproachScene.AICraft.PrefabRecipeMap[ApproachScene.ObjectID.CopperWorkbench] = new List<ApproachScene.ObjectID> { ApproachScene.ObjectID.Torch };
        ApproachScene.AICraft.MaterialsMap[ApproachScene.ObjectID.Torch] = new List<(ApproachScene.ObjectID, int, int)> { (ApproachScene.ObjectID.Wood, 4, 1) };
        bool craftShortFalse = !ApproachScene.AICraft.EvaluateCraftApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Craft, item = ApproachScene.ObjectID.Torch, count = 1, where = "station:CopperWorkbench@20,0", whereExplicit = true }, "", false, null, null, null).Eligible;
        ApproachScene.AICraft.MaterialsMap[ApproachScene.ObjectID.Torch] = new List<(ApproachScene.ObjectID, int, int)> { (ApproachScene.ObjectID.Wood, 4, 4) };
        var pCraftKindOnly = ApproachScene.AICraft.EvaluateCraftApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Craft, item = ApproachScene.ObjectID.Torch, count = 1, where = "station:CopperWorkbench", whereExplicit = true }, "", false, null, null, null);
        var pCraftNonNamed = ApproachScene.AICraft.EvaluateCraftApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Craft, item = ApproachScene.ObjectID.Torch, count = 1, where = "", whereExplicit = false }, "", false, null, null, null);
        bool craftCounterOk = craftShortFalse && !pCraftKindOnly.Eligible && pCraftNonNamed.Eligible && !pCraftNonNamed.DirectNamed;

        Check(byCodeAll4Ok && smeltShortOk && smeltAltBOk && placeCounterOk && cookCounterOk && craftCounterOk,
            $"W5a-6. 4-area probes byCode & counterexamples (byCode={byCodeAll4Ok} smeltShort={smeltShortOk} smeltAltB={smeltAltBOk} place={placeCounterOk} cook={cookCounterOk} craft={craftCounterOk})");
    }

    // W5a-8: Pure consumer lifecycles for maintenance and farm + static registration check on AIBrain.DestApproach.cs.
    static void W5a_8_ConsumerLifecyclesMaintenanceAndFarm()
    {
        // 1) Maintenance sequence: ActivateRequest -> Tick -> BeginBuild handback -> NotifyProgress (resets clock) -> re-request -> MarkExhausted -> blocked in ExhaustedKeys.
        var stMaint = new DestApproachState();
        var mReq = MakeProbe("station:SalvageAndRepairStation@25,-10", 25, -10, direct: false, prefix: "정비 시설 접근", stationId: "SalvageAndRepairStation");
        bool mAct1 = AIDestApproachRules.ActivateRequest(stMaint, 1, "maintenance", in mReq, 22f, out bool mEntered1, out bool mReEx1);
        for (float t = 0f; t <= 40f; t += 0.5f) AIDestApproachRules.TickProgress(stMaint, 22f, t);
        var mHb = MakeProbe("station:SalvageAndRepairStation@25,-10", 25, -10, direct: false, routeSteps: 4, prefix: "정비 시설 접근");
        bool mHandedBack = !AIDestApproachRules.BeginBuild(stMaint, 1, "maintenance", in mHb, 22f, out _, out bool hbM, out _) && hbM && !stMaint.Active;
        // Confirmed repair progress resets clock and reentry count.
        AIDestApproachRules.NotifyProgress(stMaint, "station:SalvageAndRepairStation@25,-10");
        bool mAct2 = AIDestApproachRules.ActivateRequest(stMaint, 1, "maintenance", in mReq, 22f, out _, out bool mReEx2);
        bool mResetAfterProgress = mAct2 && !mReEx2 && stMaint.NoCloserElapsed == 0f && stMaint.NoProgressReentries == 0;
        AIDestApproachRules.MarkExhausted(stMaint);
        bool mBlockedAfterExhaust = !AIDestApproachRules.ActivateRequest(stMaint, 1, "maintenance", in mReq, 22f, out _, out _)
            && stMaint.ExhaustedKeys.Contains("station:SalvageAndRepairStation@25,-10");
        bool maintFlowOk = mAct1 && mEntered1 && !mReEx1 && mHandedBack && mResetAfterProgress && mBlockedAfterExhaust;

        // 2) Farm sequence: ActivateRequest(A) -> handback -> re-activate A -> exhaust A -> switch to B -> A re-entry blocked!
        var stFarm = new DestApproachState();
        var fA = MakeProbe("farm:plot@15,5", 15, 5, direct: false, prefix: "농사 자리 접근");
        var fAHb = MakeProbe("farm:plot@15,5", 15, 5, direct: false, canActNow: true, prefix: "농사 자리 접근");
        var fB = MakeProbe("farm:plot@-15,5", -15, 5, direct: false, prefix: "농사 자리 접근");
        bool fOnA1 = AIDestApproachRules.ActivateRequest(stFarm, 2, "farm", in fA, 18f, out _, out _);
        bool fHbA = !AIDestApproachRules.BeginBuild(stFarm, 2, "farm", in fAHb, 18f, out _, out bool hbF, out _) && hbF;
        bool fOnA2 = AIDestApproachRules.ActivateRequest(stFarm, 2, "farm", in fA, 18f, out _, out _);
        AIDestApproachRules.MarkExhausted(stFarm);
        bool fSwitchB = AIDestApproachRules.ActivateRequest(stFarm, 2, "farm", in fB, 20f, out bool fEnteredB, out _)
            && fEnteredB && stFarm.Active && stFarm.TargetKey == "farm:plot@-15,5";
        bool fBlockReenterA = !AIDestApproachRules.ActivateRequest(stFarm, 2, "farm", in fA, 18f, out _, out _)
            && stFarm.ExhaustedKeys.Contains("farm:plot@15,5");
        bool farmFlowOk = fOnA1 && fHbA && fOnA2 && fSwitchB && fBlockReenterA;

        // 3) AST check: AIBrain.DestApproach.cs registers "craft" via EnsureDestApproachAreas -> RegisterCraftDestApproachArea.
        var daTree = RoslynRules.Parse("AIBrain.DestApproach.cs");
        var ensureM = RoslynRules.FindMethod(daTree, "EnsureDestApproachAreas", "AIBrain");
        var regCraftM = RoslynRules.FindMethod(daTree, "RegisterCraftDestApproachArea", "AIBrain");
        bool craftRegAstOk = RoslynRules.HasCall(ensureM, "RegisterCraftDestApproachArea")
            && RoslynRules.HasCall(regCraftM, "RegisterDestApproachArea")
            && RoslynRules.HasStringLiteral(regCraftM, "craft", substring: false);

        Check(maintFlowOk && farmFlowOk && craftRegAstOk,
            $"W5a-8. Consumer lifecycles (maint={maintFlowOk} farm={farmFlowOk} craftRegAst={craftRegAstOk})");
    }

    // W5a-9: CraftScriptState ReleaseFailRest (unseen handoff) + CraftPick/CleanRelatedItems 6-area contract.
    static void W5a_9_CraftScriptBlockPickAndReleaseFailRest()
    {
        var CP = CraftScriptParams.Default;
        var st = new CraftScriptState(1);
        const string chestKey = "inventory:errand_store:20,0:2:0:1:5";
        var row = new CraftRow { Kind = "inventory", Key = chestKey, ExKey = chestKey, Role = CraftRole.Chest };
        st.Decide(new[] { row }, new CraftFacts { Now = 10f, Step = GoalKind.Store, StepKey = "s1", Hp = 100, MaxHp = 100 }, CP);
        st.NoteEnd(chestKey, 1, "길 막힘", false, 12f, CP);
        bool deferredFailRest = st.Excluded(chestKey, 13f);
        bool releasedFailRest = st.ReleaseFailRest(chestKey) && !st.Excluded(chestKey, 13f);

        // HardFail (e.g. non-FailRest) is NOT released by ReleaseFailRest.
        st.Leave("other:hard", 45f, "다른 사유", 13f); // DeferKind.Stale
        bool staleNotReleased = !st.ReleaseFailRest("other:hard") && st.Excluded("other:hard", 14f);

        // RelatedItems cleaning for Craft/Smelt/Cook vs Store/Take.
        var relCraft = AIStepResult.CleanRelatedItems(new List<string> { "CopperWorkbench" });
        var relSmelt = AIStepResult.CleanRelatedItems(new List<string> { "Furnace" });
        var relCook = AIStepResult.CleanRelatedItems(new List<string> { "CookingPot" });
        var relEmpty = AIStepResult.CleanRelatedItems(new List<string>());
        bool relatedOk = relCraft != null && relCraft.Count == 1 && relCraft[0] == "CopperWorkbench"
            && relSmelt != null && relSmelt.Count == 1 && relSmelt[0] == "Furnace"
            && relCook != null && relCook.Count == 1 && relCook[0] == "CookingPot"
            && (relEmpty == null || relEmpty.Count == 0);

        Check(deferredFailRest && releasedFailRest && staleNotReleased && relatedOk,
            $"W5a-9. CraftScript ReleaseFailRest & related items (defer={deferredFailRest} rel={releasedFailRest} staleKept={staleNotReleased} related={relatedOk})");
    }

    // ---- Reusable Roslyn AST predicates for W5a-10 (shared between real source checks and synthetic negative self-tests) ----

    static bool HasNoRetiredIdentifiers(SyntaxNode root, params string[] names)
    {
        foreach (var n in names)
            if (RoslynRules.HasIdentifier(root, n)) return false;
        return true;
    }

    static bool HasNoTravelNoveltyCall(SyntaxNode root)
        => RoslynRules.CountCalls(root, "AITravel.Novelty") == 0;

    static bool CheckMoveScriptPickWiring(SyntaxNode root)
    {
        var m = RoslynRules.FindMethod(root, "MoveScriptPick", "AIBrain");
        var replanAssign = m.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .FirstOrDefault(a => (RoslynRules.Compact(a.Left) == "ReplanPending" || RoslynRules.Compact(a.Left) == "f.ReplanPending")
                && RoslynRules.Compact(a.Right) == "AIPlanner.ReplanPending");
        // the partial observation came from an open list; no build is partial now: no 'if (partial)' replan, the snapshot gets false
        bool partialReplanIf = m.DescendantNodes().OfType<IfStatementSyntax>().Any(ifs => RoslynRules.Compact(ifs.Condition) == "partial");
        var workAssign = m.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .FirstOrDefault(a => RoslynRules.Compact(a.Left) == "f.WorkApproach" && RoslynRules.Compact(a.Right) == "DestApproachOn");
        var walkAssign = m.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .FirstOrDefault(a => RoslynRules.Compact(a.Left) == "f.DestWalkOnly" && RoslynRules.Compact(a.Right) == "DestApproachWalkOnly");
        int decideSpan = RoslynRules.CallSpan(m, "st.Decide");
        var snapCalls = m.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(inv => RoslynRules.Compact(inv.Expression) == "SnapshotDestApproachForRun")
            .ToList();
        bool snapOk = snapCalls.Count == 1
            && snapCalls[0].SpanStart > decideSpan
            && snapCalls[0].ArgumentList.Arguments.Count == 4
            && RoslynRules.Compact(snapCalls[0].ArgumentList.Arguments[2].Expression) == "false"
            && RoslynRules.Compact(snapCalls[0].ArgumentList.Arguments[3].Expression) == "f.ReplanPending";
        return replanAssign != null && !partialReplanIf && workAssign != null && walkAssign != null && decideSpan >= 0
            && replanAssign.SpanStart < decideSpan
            && workAssign.SpanStart < decideSpan && walkAssign.SpanStart < decideSpan
            && snapOk;
    }

    static bool CheckCraftScriptPickReplanWiring(SyntaxNode root)
    {
        var m = RoslynRules.FindMethod(root, "CraftScriptPick", "AIBrain");
        int decideSpan = RoslynRules.CallSpan(m, "st.Decide");
        var replanAssign = m.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .FirstOrDefault(a => (RoslynRules.Compact(a.Left) == "ReplanPending" || RoslynRules.Compact(a.Left) == "f.ReplanPending")
                && RoslynRules.Compact(a.Right) == "AIPlanner.ReplanPending");
        return replanAssign != null && decideSpan >= 0 && replanAssign.SpanStart < decideSpan;
    }

    static bool CheckPrepareCandidateBuildWiring(SyntaxNode root)
    {
        var m = RoslynRules.FindMethod(root, "PrepareCandidateBuild", "AIBrain");
        var calls = m.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(inv => RoslynRules.Compact(inv.Expression) == "UpdateDestApproach")
            .ToList();
        if (calls.Count != 1) return false;
        var args = calls[0].ArgumentList.Arguments;
        return args.Count == 3 && RoslynRules.Compact(args[0].Expression) == "server"
            && RoslynRules.Compact(args[1].Expression) == "player" && RoslynRules.Compact(args[2].Expression) == "o"
            && RoslynRules.OrderOk(m,
                n => RoslynRules.CallSpan(n, "AILife.ObserveContext"),
                n => RoslynRules.CallSpan(n, "UpdateDestApproach"),
                n => RoslynRules.CallSpan(n, "NoProgressBegin"));
    }

    static bool CheckMoveScriptFrameAndAwayWiring(SyntaxNode root)
    {
        var frameM = RoslynRules.FindMethod(root, "MoveScriptFrame", "AIBrain");
        var awayM = RoslynRules.FindMethod(root, "MoveScriptAway", "AIBrain");
        int frameCallSpan = RoslynRules.CallSpan(frameM, "DestApproachFrame");
        var earlyIf = frameM.DescendantNodes().OfType<IfStatementSyntax>()
            .FirstOrDefault(ifs => RoslynRules.Compact(ifs.Condition) == "!MoveScriptInCharge"
                && ifs.Statement.DescendantNodesAndSelf().OfType<ReturnStatementSyntax>().Any());
        bool frameBeforeEarlyReturn = frameCallSpan >= 0 && earlyIf != null && frameCallSpan < earlyIf.SpanStart;
        string paramName = awayM.ParameterList.Parameters.Count > 0 ? awayM.ParameterList.Parameters[0].Identifier.ValueText : "";
        bool awayCallsDestWithParam = !string.IsNullOrEmpty(paramName)
            && awayM.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Any(inv => RoslynRules.Compact(inv.Expression) == "DestApproachAway"
                    && inv.ArgumentList.Arguments.Count == 1
                    && RoslynRules.Compact(inv.ArgumentList.Arguments[0].Expression) == paramName);
        return frameBeforeEarlyReturn && awayCallsDestWithParam;
    }

    static bool CheckDigOutWantedWalkOnlyGuard(SyntaxNode root)
    {
        var prop = root.DescendantNodes().OfType<PropertyDeclarationSyntax>()
            .FirstOrDefault(p => p.Identifier.ValueText == "DigOutWanted");
        if (prop == null) return false;
        // Must contain an explicit short-circuit `if (DestApproachOn && DestApproachWalkOnly) return false;`
        // so deleting the line-34 block fails even if line 35 still mentions `!DestApproachWalkOnly`.
        return prop.DescendantNodes().OfType<IfStatementSyntax>().Any(ifs =>
            RoslynRules.Compact(ifs.Condition) == "DestApproachOn&&DestApproachWalkOnly"
            && ifs.Statement.DescendantNodesAndSelf().OfType<ReturnStatementSyntax>()
                .Any(ret => ret.Expression != null && RoslynRules.Compact(ret.Expression) == "false"));
    }

    static bool CheckBlindDigWalkOnlyGuard(SyntaxNode root)
    {
        var m1 = RoslynRules.FindMethod(root, "ExploreBlindWanted", "AIBrain");
        var m2 = RoslynRules.FindMethod(root, "MoveScriptBlindQueue", "AIBrain");
        bool HasGuardedApproach(SyntaxNode n) => n.DescendantNodes().OfType<BinaryExpressionSyntax>()
            .Any(b => b.IsKind(SyntaxKind.LogicalAndExpression)
                && RoslynRules.Compact(b.Left) == "DestApproachOn"
                && RoslynRules.Compact(b.Right) == "!DestApproachWalkOnly");
        return HasGuardedApproach(m1) && HasGuardedApproach(m2);
    }

    static bool CheckInChargeNotDestApproach(SyntaxNode root, string propName)
    {
        var prop = root.DescendantNodes().OfType<PropertyDeclarationSyntax>()
            .FirstOrDefault(p => p.Identifier.ValueText == propName);
        if (prop == null) return false;
        var notNode = prop.DescendantNodes().OfType<PrefixUnaryExpressionSyntax>()
            .FirstOrDefault(u => u.IsKind(SyntaxKind.LogicalNotExpression) && RoslynRules.Compact(u.Operand) == "DestApproachOn");
        if (notNode == null) return false;
        // `!DestApproachOn` must be conjoined with `&&`, never disjoined with `||`.
        bool hasAndAncestor = notNode.Ancestors().OfType<BinaryExpressionSyntax>().Any(b => b.IsKind(SyntaxKind.LogicalAndExpression));
        bool insideOrAncestor = notNode.Ancestors().TakeWhile(a => a != prop).OfType<BinaryExpressionSyntax>().Any(b => b.IsKind(SyntaxKind.LogicalOrExpression));
        return hasAndAncestor && !insideOrAncestor;
    }

    static bool CheckMoveScriptWalkOnlyPins(SyntaxNode root)
    {
        var destDigs = RoslynRules.FindMethod(root, "MoveScriptDestDigs", "AIBrain");
        bool digsPin = destDigs.DescendantNodes().OfType<BinaryExpressionSyntax>()
            .Any(b => b.IsKind(SyntaxKind.LogicalAndExpression) && RoslynRules.Compact(b.Left) == "!DestApproachWalkOnly");
        var destRow = RoslynRules.FindMethod(root, "MoveDestRow", "AIBrain");
        bool rowPin = destRow.DescendantNodes().OfType<BinaryExpressionSyntax>()
            .Any(b => b.IsKind(SyntaxKind.LogicalOrExpression)
                && RoslynRules.Compact(b.Left) == "c.digWalkOnly"
                && RoslynRules.Compact(b.Right) == "DestApproachWalkOnly");
        var pick = RoslynRules.FindMethod(root, "MoveScriptPick", "AIBrain");
        bool digAssign = pick.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .Any(a => RoslynRules.Compact(a.Left) == "r.WalkOnly" && RoslynRules.Compact(a.Right) == "c.digWalkOnly");
        bool contAssign = pick.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .Any(a => RoslynRules.Compact(a.Left) == "r.WalkOnly" && RoslynRules.Compact(a.Right) == "cur!=null&&cur.IsWalkOnly");
        return digsPin && rowPin && digAssign && contAssign;
    }

    static bool CheckBrainBlockedCallsAway(SyntaxNode root)
    {
        var m = RoslynRules.FindMethod(root, "BrainBlocked", "AIBrain");
        return RoslynRules.HasCall(m, "DestApproachAway");
    }

    static bool CheckDestApproachLazyAreaRegistry(SyntaxNode root)
    {
        bool noStaticCtor = !root.DescendantNodes().OfType<ConstructorDeclarationSyntax>()
            .Any(c => c.Modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword)));
        var areaField = root.DescendantNodes().OfType<VariableDeclaratorSyntax>()
            .FirstOrDefault(v => v.Identifier.ValueText == "_approachAreas");
        bool noFieldInit = areaField != null && areaField.Initializer == null;
        return noStaticCtor && noFieldInit;
    }

    static CompilationUnitSyntax ParseSnippet(string code)
        => CSharpSyntaxTree.ParseText(code).GetCompilationUnitRoot();

    // W5a-10: Roslyn AST permanent structural & 4-site wiring guards + synthetic negative-snippet self-verification.
    static void W5a_10_RoslynAstStructuralWiringGuardsAndSelfVerification()
    {
        var allCs = Directory.GetFiles(ScriptsRoot, "*.cs", SearchOption.AllDirectories);

        // 1, 2, 3) Whole-tree scan: retired chest-approach symbols, retired errand-look symbols, AITravel.Novelty calls.
        var retiredChestHits = new List<string>();
        var retiredLookHits = new List<string>();
        var noveltyHits = new List<string>();
        foreach (string full in allCs)
        {
            var tree = RoslynRules.ParseFullPath(full);
            string rel = Path.GetRelativePath(ScriptsRoot, full).Replace('\\', '/');
            if (!HasNoRetiredIdentifiers(tree, "ChestApproachOn", "ChestApproachState", "AIChestApproachRules"))
                retiredChestHits.Add(rel);
            if (!HasNoRetiredIdentifiers(tree, "AIErrandLook", "ErrandLookTile", "ErrandLooks"))
                retiredLookHits.Add(rel);
            if (!HasNoTravelNoveltyCall(tree))
                noveltyHits.Add(rel);
        }
        bool retiredFilesGone = !File.Exists(Path.Combine(ScriptsRoot, "AIBrain.ChestApproach.cs"))
            && !File.Exists(Path.Combine(ScriptsRoot, "Core", "AIChestApproachRules.cs"))
            && !File.Exists(Path.Combine(ScriptsRoot, "Core", "AIErrandLook.cs"));
        bool wholeTreeClean = retiredChestHits.Count == 0 && retiredLookHits.Count == 0 && noveltyHits.Count == 0 && retiredFilesGone;

        // 4) Candidate build and movement wiring.
        var moveTree = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var loopBuildTree = RoslynRules.Parse("AIBrain.Loop.Build.cs");
        var destTree = RoslynRules.Parse("AIBrain.DestApproach.cs");
        bool pin1 = CheckMoveScriptPickWiring(moveTree);
        bool pin2 = CheckPrepareCandidateBuildWiring(loopBuildTree);
        bool pin3 = CheckMoveScriptFrameAndAwayWiring(moveTree);

        // 5) WalkOnly guards in AIBrain.NoProgress.cs, AIBrain.BlindDig.cs, AIBrain.MoveScript.cs, and AITunnelSkill.cs / AIBrain.DestApproach.cs.
        bool walkOnlyNoProg = CheckDigOutWantedWalkOnlyGuard(RoslynRules.Parse("AIBrain.NoProgress.cs"));
        bool walkOnlyBlind = CheckBlindDigWalkOnlyGuard(RoslynRules.Parse("AIBrain.BlindDig.cs"));
        bool walkOnlyMoveScript = CheckMoveScriptWalkOnlyPins(moveTree);
        var tunnelTree = RoslynRules.Parse("AITunnelSkill.cs");
        string tunnelTick = RoslynRules.Compact(RoslynRules.FindMethod(tunnelTree, "Tick", "TunnelSkill"));
        string tunnelNext = RoslynRules.Compact(RoslynRules.FindMethod(tunnelTree, "NextStep", "TunnelSkill"));
        string tunnelCleanup = RoslynRules.Compact(RoslynRules.FindMethod(tunnelTree, "Cleanup", "TunnelSkill"));
        string stopNonWo = RoslynRules.Compact(RoslynRules.FindMethod(destTree, "StopNonWalkOnlySkillForDestApproach", "AIBrain"));
        var ownsProp = destTree.DescendantNodes().OfType<PropertyDeclarationSyntax>()
            .FirstOrDefault(p => p.Identifier.ValueText == "DestApproachOwnsBody");
        string ownsPropCompact = ownsProp != null ? RoslynRules.Compact(ownsProp) : "";
        var bodyProp = destTree.DescendantNodes().OfType<PropertyDeclarationSyntax>()
            .FirstOrDefault(p => p.Identifier.ValueText == "DestApproachWalkOnlyForBody");
        string bodyPropCompact = bodyProp != null ? RoslynRules.Compact(bodyProp) : "";
        string isHostCmdCompact = RoslynRules.Compact(RoslynRules.FindMethod(destTree, "IsHostUserCommandRunning", "AIBrain"));
        string destFrameCompact = RoslynRules.Compact(RoslynRules.FindMethod(destTree, "DestApproachFrame", "AIBrain"));
        var gatherTree = RoslynRules.Parse("AIGathering.cs");
        var gatherCanDigProp = gatherTree.DescendantNodes().OfType<PropertyDeclarationSyntax>()
            .FirstOrDefault(p => p.Identifier.ValueText == "CanDigOrFill");
        string gatherCanDig = gatherCanDigProp != null ? RoslynRules.Compact(gatherCanDigProp) : "";
        string gatherTick = RoslynRules.Compact(RoslynRules.FindMethod(gatherTree, "Tick", "AIGatherSkill"));
        string gatherBegin = RoslynRules.Compact(RoslynRules.FindMethod(gatherTree, "Begin", "AIGatherRuntime"));
        int woCutIdx = tunnelTick.IndexOf("!WalkOnly&&!UserCommand&&AIBrain.DestApproachWalkOnlyForBody&&!_fillChild", StringComparison.Ordinal);
        int woNoteIdx = woCutIdx >= 0 ? tunnelTick.IndexOf("NoteBrokenMineChild(server,_child,false);", woCutIdx, StringComparison.Ordinal) : -1;
        int woCleanIdx = woCutIdx >= 0 ? tunnelTick.IndexOf("_child.Cleanup(server);", woCutIdx, StringComparison.Ordinal) : -1;
        int woNullIdx = woCutIdx >= 0 ? tunnelTick.IndexOf("_child=null;", woCutIdx, StringComparison.Ordinal) : -1;
        bool woMineDebtOrder = woCutIdx >= 0 && woNoteIdx > woCutIdx && woCleanIdx > woNoteIdx && woNullIdx > woCleanIdx
            && !tunnelTick.Contains("Owe(")
            && tunnelCleanup.Contains("NoteBrokenMineChild(server,_child,false);")
            && tunnelCleanup.Contains("foreach(varcin_fw.EndOwes())Owe(c,whyKind,whyDetail);");
        bool walkOnlyBodyGuard = woMineDebtOrder
            && tunnelTick.Contains("!WalkOnly&&!UserCommand&&AIBrain.DestApproachWalkOnlyForBody")
            && tunnelNext.Contains("!WalkOnly&&!UserCommand&&AIBrain.DestApproachWalkOnlyForBody")
            && stopNonWo.Contains("!DestApproachWalkOnlyForBody")
            && stopNonWo.Contains("cur.CanDigOrFill")
            && stopNonWo.Contains("key.StartsWith(\"follow:\"")
            && ownsPropCompact.Contains("TryGetActiveDestApproach(out_)&&MoveScriptInCharge&&!AIDetonate.Waiting&&!IsHostUserCommandRunning()")
            && bodyPropCompact.Contains("DestApproachOwnsBody&&DestApproachWalkOnly")
            && isHostCmdCompact.Contains("cur.UserCommand")
            && destFrameCompact.Contains("!DestApproachOwnsBody")
            && destFrameCompact.Contains("StopNonWalkOnlySkillForDestApproach")
            && gatherCanDig.Contains("IsDestructiveChild(_child)")
            && gatherCanDig.Contains("IsDestructiveTarget(_targets[i])")
            && gatherTick.Contains("AIBrain.DestApproachWalkOnlyForBody&&IsDestructiveChild(_child)")
            && gatherTick.Contains("AIBrain.DestApproachWalkOnlyForBody&&IsDestructiveTarget(_targets[_index])")
            && gatherBegin.Contains("AIBrain.DestApproachWalkOnlyForBody");

        // 6) !DestApproachOn in CraftScriptInCharge & FarmScriptInCharge (conjoined via &&, never ||) + CraftScriptPick ReplanPending + BrainBlocked -> DestApproachAway.
        var craftTree = RoslynRules.Parse("AIBrain.CraftScript.cs");
        bool craftInCharge = CheckInChargeNotDestApproach(craftTree, "CraftScriptInCharge") && CheckCraftScriptPickReplanWiring(craftTree);
        bool farmInCharge = CheckInChargeNotDestApproach(RoslynRules.Parse("AIBrain.FarmScript.cs"), "FarmScriptInCharge");
        bool brainBlockedAway = CheckBrainBlockedCallsAway(RoslynRules.Parse("AIBrain.cs"));

        // 7) Lazy area registry in AIBrain.DestApproach.cs (no static ctor, no field initializer on _approachAreas).
        bool lazyRegistry = CheckDestApproachLazyAreaRegistry(destTree);

        // 8) File size guards: AIInventory.cs < 2610, AICombat.cs <= 2253.
        int invLines = File.ReadAllLines(Path.Combine(ScriptsRoot, "AIInventory.cs")).Length;
        int combatLines = File.ReadAllLines(Path.Combine(ScriptsRoot, "AICombat.cs")).Length;
        bool sizeOk = invLines < 2610 && combatLines <= 2253;

        // 9) Synthetic negative-snippet non-vacuity self-verification: every guard MUST reject broken code!
        bool negRetiredChest = !HasNoRetiredIdentifiers(ParseSnippet("class X { bool f() => ChestApproachOn; }"), "ChestApproachOn", "ChestApproachState", "AIChestApproachRules");
        bool negRetiredLook = !HasNoRetiredIdentifiers(ParseSnippet("class X { int ErrandLooks; }"), "AIErrandLook", "ErrandLookTile", "ErrandLooks");
        bool negNovelty = !HasNoTravelNoveltyCall(ParseSnippet("class X { void f() { AITravel.Novelty(0, 0); } }"));
        bool negPin1MissingReplanPending = !CheckMoveScriptPickWiring(ParseSnippet("public static partial class AIBrain { static void MoveScriptPick() { var f = new MoveRunFacts { X = 0 }; f.WorkApproach = DestApproachOn; f.DestWalkOnly = DestApproachWalkOnly; st.Decide(r, f, P); SnapshotDestApproachForRun(run, o, false, f.ReplanPending); } }"));
        bool negPin1PartialReplan = !CheckMoveScriptPickWiring(ParseSnippet("public static partial class AIBrain { static void MoveScriptPick() { var f = new MoveRunFacts { ReplanPending = AIPlanner.ReplanPending }; f.WorkApproach = DestApproachOn; f.DestWalkOnly = DestApproachWalkOnly; if (partial) f.ReplanPending = true; st.Decide(r, f, P); SnapshotDestApproachForRun(run, o, false, f.ReplanPending); } }"));
        bool negPin1MissingWork = !CheckMoveScriptPickWiring(ParseSnippet("public static partial class AIBrain { static void MoveScriptPick() { var f = new MoveRunFacts { ReplanPending = AIPlanner.ReplanPending }; f.DestWalkOnly = DestApproachWalkOnly; st.Decide(r, f, P); SnapshotDestApproachForRun(run, o, false, f.ReplanPending); } }"));
        bool negPin1MissingWalkOnly = !CheckMoveScriptPickWiring(ParseSnippet("public static partial class AIBrain { static void MoveScriptPick() { var f = new MoveRunFacts { ReplanPending = AIPlanner.ReplanPending }; f.WorkApproach = DestApproachOn; st.Decide(r, f, P); SnapshotDestApproachForRun(run, o, false, f.ReplanPending); } }"));
        bool negPin1AfterDecide = !CheckMoveScriptPickWiring(ParseSnippet("public static partial class AIBrain { static void MoveScriptPick() { var f = new MoveRunFacts { ReplanPending = AIPlanner.ReplanPending }; st.Decide(r, f, P); f.WorkApproach = DestApproachOn; f.DestWalkOnly = DestApproachWalkOnly; SnapshotDestApproachForRun(run, o, false, f.ReplanPending); } }"));
        bool negPin1MissingSnap = !CheckMoveScriptPickWiring(ParseSnippet("public static partial class AIBrain { static void MoveScriptPick() { var f = new MoveRunFacts { ReplanPending = AIPlanner.ReplanPending }; f.WorkApproach = DestApproachOn; f.DestWalkOnly = DestApproachWalkOnly; st.Decide(r, f, P); } }"));
        bool negPin1BadPartialArg = !CheckMoveScriptPickWiring(ParseSnippet("public static partial class AIBrain { static void MoveScriptPick() { var f = new MoveRunFacts { ReplanPending = AIPlanner.ReplanPending }; f.WorkApproach = DestApproachOn; f.DestWalkOnly = DestApproachWalkOnly; st.Decide(r, f, P); SnapshotDestApproachForRun(run, o, true, f.ReplanPending); } }"));
        bool negPin1BadReplanArg = !CheckMoveScriptPickWiring(ParseSnippet("public static partial class AIBrain { static void MoveScriptPick() { var f = new MoveRunFacts { ReplanPending = AIPlanner.ReplanPending }; f.WorkApproach = DestApproachOn; f.DestWalkOnly = DestApproachWalkOnly; st.Decide(r, f, P); SnapshotDestApproachForRun(run, o, false, false); } }"));
        bool negCraftMissingReplan = !CheckCraftScriptPickReplanWiring(ParseSnippet("public static partial class AIBrain { static void CraftScriptPick() { var f = new CraftFacts { Now = 0 }; st.Decide(r, f, P); } }"));
        bool negPin2BadOrder = !CheckPrepareCandidateBuildWiring(ParseSnippet("public static partial class AIBrain { static void PrepareCandidateBuild() { NoProgressBegin(); UpdateDestApproach(server, player, o); AILife.ObserveContext(); } }"));
        bool negPin2DupCall = !CheckPrepareCandidateBuildWiring(ParseSnippet("public static partial class AIBrain { static void PrepareCandidateBuild() { AILife.ObserveContext(); UpdateDestApproach(server, player, o); UpdateDestApproach(server, player, o); NoProgressBegin(); } }"));
        bool negPin2WrongObservation = !CheckPrepareCandidateBuildWiring(ParseSnippet("public static partial class AIBrain { static void PrepareCandidateBuild() { AILife.ObserveContext(); UpdateDestApproach(server, player, other); NoProgressBegin(); } }"));
        bool negPin3AfterReturn = !CheckMoveScriptFrameAndAwayWiring(ParseSnippet("public static partial class AIBrain { static void MoveScriptFrame() { if (!MoveScriptInCharge) return; DestApproachFrame(); } static void MoveScriptAway(string member) { DestApproachAway(member); } }"));
        bool negPin3NoAway = !CheckMoveScriptFrameAndAwayWiring(ParseSnippet("public static partial class AIBrain { static void MoveScriptFrame() { DestApproachFrame(); if (!MoveScriptInCharge) return; } static void MoveScriptAway(string member) { } }"));
        bool negPin3NullArg = !CheckMoveScriptFrameAndAwayWiring(ParseSnippet("public static partial class AIBrain { static void MoveScriptFrame() { DestApproachFrame(); if (!MoveScriptInCharge) return; } static void MoveScriptAway(string member) { DestApproachAway(null); } }"));
        // Deleting line 34 while keeping line 35 (`!DestApproachWalkOnly`) MUST fail CheckDigOutWantedWalkOnlyGuard!
        bool negWalkOnlyNoProgDeletedLine34 = !CheckDigOutWantedWalkOnlyGuard(ParseSnippet("public static partial class AIBrain { static bool DigOutWanted { get { if (DestApproachOn && !DestApproachWalkOnly) return true; return false; } } }"));
        bool negWalkOnlyBlind = !CheckBlindDigWalkOnlyGuard(ParseSnippet("public static partial class AIBrain { static bool ExploreBlindWanted() => DestApproachOn; static void MoveScriptBlindQueue() { if (DestApproachOn) { } } }"));
        bool negWalkOnlyMoveContMissing = !CheckMoveScriptWalkOnlyPins(ParseSnippet("public static partial class AIBrain { static bool MoveScriptDestDigs() => !DestApproachWalkOnly && ok; static void MoveDestRow() { bool w = c.digWalkOnly || DestApproachWalkOnly; } static void MoveScriptPick() { r.WalkOnly = c.digWalkOnly; } }"));
        bool negInChargeMissing = !CheckInChargeNotDestApproach(ParseSnippet("public static partial class AIBrain { static bool CraftScriptInCharge => CraftScriptGoal; }"), "CraftScriptInCharge");
        bool negInChargeDisjunct = !CheckInChargeNotDestApproach(ParseSnippet("public static partial class AIBrain { static bool CraftScriptInCharge => (!DestApproachOn || CraftScriptGoal) && Ready; }"), "CraftScriptInCharge");
        bool negBrainBlocked = !CheckBrainBlockedCallsAway(ParseSnippet("public static partial class AIBrain { static void BrainBlocked(string k, float now) { AICombatChoices.BrainBlocked(k, now); } }"));
        bool negStaticCtor = !CheckDestApproachLazyAreaRegistry(ParseSnippet("public static partial class AIBrain { private static object _approachAreas; static AIBrain() { } }"));
        bool negFieldInit = !CheckDestApproachLazyAreaRegistry(ParseSnippet("public static partial class AIBrain { private static object _approachAreas = new object(); }"));

        bool selfVerifyOk = negRetiredChest && negRetiredLook && negNovelty
            && negPin1MissingReplanPending && negPin1PartialReplan && negPin1MissingWork && negPin1MissingWalkOnly && negPin1AfterDecide && negPin1MissingSnap && negPin1BadPartialArg && negPin1BadReplanArg && negCraftMissingReplan
            && negPin2BadOrder && negPin2DupCall && negPin2WrongObservation
            && negPin3AfterReturn && negPin3NoAway && negPin3NullArg
            && negWalkOnlyNoProgDeletedLine34 && negWalkOnlyBlind && negWalkOnlyMoveContMissing
            && negInChargeMissing && negInChargeDisjunct && negBrainBlocked
            && negStaticCtor && negFieldInit;

        Check(wholeTreeClean && pin1 && pin2 && pin3 && walkOnlyNoProg && walkOnlyBlind && walkOnlyMoveScript && walkOnlyBodyGuard && craftInCharge && farmInCharge && brainBlockedAway && lazyRegistry && sizeOk && selfVerifyOk,
            $"W5a-10. Roslyn AST guards & self-verify (clean={wholeTreeClean} pin1={pin1} pin2={pin2} pin3={pin3} wo={walkOnlyNoProg && walkOnlyBlind && walkOnlyMoveScript && walkOnlyBodyGuard} inCharge={craftInCharge && farmInCharge && brainBlockedAway} lazy={lazyRegistry} size={invLines}/{combatLines}:{sizeOk} selfVerify={selfVerifyOk})");
    }

    // Delta-1 N2 & C7: Real AIPlaceGoal + AIBasePlanPlace candidate assembly and probe checks (via PlacePlanScene).
    static void W5a_11_Delta1PlaceShapeAndPlanSlotChecks()
    {
        var w = new PlacePlanScene.World();
        var p = new PlacePlanScene.Entity { Index = 1 };
        var obs = new PlacePlanScene.AIObservation { pos = float3.zero };

        // N2: ShapeCursor & Skipped invariant during probe + 2-tile shape where 1 is placed by me and 1 is filled by another member -> CandidatesNow/GoalDone records skip once & completes!
        PlacePlanScene.SceneReset.All();
        PlacePlanScene.AIBody.Bag[PlacePlanScene.ObjectID.Torch] = 5;
        var lineRef = new PlaceRef { Kind = "line", X = 0, Y = 0, X2 = 1, Y2 = 0 };
        var gShape = new PlacePlanScene.AIGoal { kind = GoalKind.Place, item = PlacePlanScene.ObjectID.Torch, count = 2, where = "line:0,0..1,0", whereExplicit = true };
        PlacePlanScene.AIBrain.Goal = gShape;
        PlacePlanScene.AIPlaceGoal.S.Ref = lineRef;
        PlacePlanScene.AIPlaceGoal.S.Start = 10f;
        PlacePlanScene.AIPlaceGoal.S.ShapeCursor = 0;
        PlacePlanScene.AIPlaceGoal.S.Placed.Add((PlacePlanScene.ObjectID.Torch, 12f, new int2(0, 0)));
        PlacePlanScene.AIPlaceSpot.EntitiesOn.Add((PlacePlanScene.ObjectID.Torch, new int2(0, 0)));
        PlacePlanScene.AIPlaceSpot.EntitiesOn.Add((PlacePlanScene.ObjectID.Torch, new int2(1, 0))); // filled by another member
        PlacePlanScene.AIPlaceGoal.CurrentTarget = new PlacePlanScene.AIPlaceGoal.PlaceTarget { Ref = lineRef, Label = "line:0,0..1,0" };

        int cursorBefore = PlacePlanScene.AIPlaceGoal.S.ShapeCursor;
        int skipBefore = PlacePlanScene.AIPlaceGoal.S.Skipped.Count;
        var shapeProbe = PlacePlanScene.AIPlaceGoal.EvaluatePlaceApproach(w, p, obs, gShape, "", 0, 3);
        _ = PlacePlanScene.AIPlaceGoal.ApproachBlockFact(w, p, 1, 0);
        bool n2ProbeImmutable = !shapeProbe.Eligible
            && PlacePlanScene.AIPlaceGoal.S.ShapeCursor == cursorBefore
            && PlacePlanScene.AIPlaceGoal.S.Skipped.Count == skipBefore;

        // Now run real CandidatesNow & GoalDone: (1,0) MUST be recorded into Skipped once and GoalDone MUST return true even with bag Torch=5!
        var shapeCands = PlacePlanScene.AIPlaceGoal.RunCandidatesNow(w, p, obs);
        int skipAfterCands = PlacePlanScene.AIPlaceGoal.S.Skipped.Count;
        bool done1 = PlacePlanScene.AIPlaceGoal.GoalDone(w, p, out string doneMsg1);
        int skipAfterDone1 = PlacePlanScene.AIPlaceGoal.S.Skipped.Count;
        bool done2 = PlacePlanScene.AIPlaceGoal.GoalDone(w, p, out _);
        int skipAfterDone2 = PlacePlanScene.AIPlaceGoal.S.Skipped.Count;
        bool n2MainCompletes = shapeCands.Count == 0 && done1 && done2
            && skipAfterCands == 1 && skipAfterDone1 == 1 && skipAfterDone2 == 1
            && PlacePlanScene.AIPlaceGoal.S.Skipped[0].at.x == 1 && PlacePlanScene.AIPlaceGoal.S.Skipped[0].at.y == 0
            && !string.IsNullOrEmpty(doneMsg1);

        // C7-1: Outside SearchR (tile 10,0 with SearchR=6) whose full footprint is visible and physically blocked by a wall ->
        //       0 walk in CandidatesNow, probe Eligible==false, and both use real ExactTileVisibleRefusal (identical reason!).
        PlacePlanScene.SceneReset.All();
        PlacePlanScene.AIBody.Bag[PlacePlanScene.ObjectID.Torch] = 4;
        var farBlocked = new int2(10, 0); // far=10 > SearchR=6, within default CanSee(16)
        PlacePlanScene.AITileReader.Walls.Add(farBlocked);
        PlacePlanScene.AIBrain.Plans[farBlocked + new int2(1, 0)] = new PlacePlanScene.TunnelPlan(8); // route exists so bypassing ExactTileVisibleRefusal WOULD emit a walk!
        var gExactFar = new PlacePlanScene.AIGoal { kind = GoalKind.Place, item = PlacePlanScene.ObjectID.Torch, count = 1, where = "tile:10,0", whereExplicit = true };
        PlacePlanScene.AIBrain.Goal = gExactFar;
        PlacePlanScene.AIPlaceGoal.CurrentTarget = new PlacePlanScene.AIPlaceGoal.PlaceTarget
        {
            Ref = new PlaceRef { Kind = "tile", X = 10, Y = 0 },
            Label = "(10,0)",
            Center = farBlocked,
            ExactTile = true,
        };
        var pExactFar = PlacePlanScene.AIPlaceGoal.EvaluatePlaceApproach(w, p, obs, gExactFar, "", 0, 3);
        var cExactFar = PlacePlanScene.AIPlaceGoal.RunCandidatesNow(w, p, obs);
        string mainRefusalWhy = PlacePlanScene.AIPlaceGoal.S.LastWhy?.Detail ?? "";
        bool c7ExactFarOk = !pExactFar.Eligible
            && cExactFar.Count == 0
            && mainRefusalWhy.Contains("이미 벽이 있음")
            && mainRefusalWhy.Contains("(10,0)");

        // C7-2: Base-plan 5 slots — slots S1..S4 fail normally (far, no walk-only route), slot S5 has a valid walk-only route ->
        //       In this build, ProbePlanSlot stops at 4 (0 handback, RouteSteps=-1) AND real CandidatesNow/Options returns 0 rows (0 S5 row)!
        PlacePlanScene.SceneReset.All();
        PlacePlanScene.AIBody.Bag[PlacePlanScene.ObjectID.Chest] = 1;
        PlacePlanScene.AIBasePlan.On = true;
        PlacePlanScene.AIBasePlan.Slots = new List<BasePlanSlot>
        {
            new BasePlanSlot { Id = "s1", Item = "Chest", X = 12, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "s2", Item = "Chest", X = 14, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "s3", Item = "Chest", X = 16, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "s4", Item = "Chest", X = 18, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "s5", Item = "Chest", X = 20, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free },
        };
        // Only S5's stand (21,0) has a walk-only route; S1..S4 have no route.
        PlacePlanScene.AIBrain.WalkOnlyPlans[new int2(21, 0)] = new PlacePlanScene.TunnelPlan(9);
        var gPlan5 = new PlacePlanScene.AIGoal { kind = GoalKind.Place, item = PlacePlanScene.ObjectID.Chest, count = 1, where = "base", whereExplicit = false };
        PlacePlanScene.AIBrain.Goal = gPlan5;
        PlacePlanScene.AIPlaceGoal.PlanPlaceFlag = true;
        PlacePlanScene.AIPlaceGoal.CurrentTarget = new PlacePlanScene.AIPlaceGoal.PlaceTarget
        {
            Ref = new PlaceRef { Kind = "base" },
            Label = "기지",
            Center = new int2(0, 0),
        };
        var pPlan5 = PlacePlanScene.AIPlaceGoal.EvaluatePlaceApproach(w, p, obs, gPlan5, "", 0, 3);
        var cPlan5 = PlacePlanScene.AIPlaceGoal.RunCandidatesNow(w, p, obs);
        bool c7Cap4Ok = pPlan5.Eligible && !pPlan5.CanActNow && pPlan5.RouteSteps < 0 && pPlan5.TargetKey != "plan:s5@20,0"
            && cPlan5.Count == 0;

        // C7-3: Base-plan slots — S1..S2 fail normally, S3 (within first 4) has a valid walk-only route ->
        //       Probe hands back (RouteSteps >= 0 on S3) AND real CandidatesNow/Options emits >= 1 walk row for S3!
        PlacePlanScene.SceneReset.All();
        PlacePlanScene.AIBody.Bag[PlacePlanScene.ObjectID.Chest] = 1;
        PlacePlanScene.AIBasePlan.On = true;
        PlacePlanScene.AIBasePlan.Slots = new List<BasePlanSlot>
        {
            new BasePlanSlot { Id = "s1", Item = "Chest", X = 12, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "s2", Item = "Chest", X = 14, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "s3", Item = "Chest", X = 16, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "s4", Item = "Chest", X = 18, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free },
        };
        PlacePlanScene.AIBrain.WalkOnlyPlans[new int2(17, 0)] = new PlacePlanScene.TunnelPlan(7);
        var gPlan3 = new PlacePlanScene.AIGoal { kind = GoalKind.Place, item = PlacePlanScene.ObjectID.Chest, count = 1, where = "base", whereExplicit = false };
        PlacePlanScene.AIBrain.Goal = gPlan3;
        PlacePlanScene.AIPlaceGoal.PlanPlaceFlag = true;
        PlacePlanScene.AIPlaceGoal.CurrentTarget = new PlacePlanScene.AIPlaceGoal.PlaceTarget
        {
            Ref = new PlaceRef { Kind = "base" },
            Label = "기지",
            Center = new int2(0, 0),
        };
        var pPlan3 = PlacePlanScene.AIPlaceGoal.EvaluatePlaceApproach(w, p, obs, gPlan3, "", 0, 3);
        var cPlan3 = PlacePlanScene.AIPlaceGoal.RunCandidatesNow(w, p, obs);
        bool c7Within4Ok = pPlan3.Eligible && pPlan3.RouteSteps == 7 && pPlan3.TargetKey == "plan:s3@16,0"
            && cPlan3.Count >= 1 && cPlan3[0].kind == "dig" && cPlan3[0].tile.x == 17 && cPlan3[0].tile.y == 0;

        Check(n2ProbeImmutable && n2MainCompletes && c7ExactFarOk && c7Cap4Ok && c7Within4Ok,
            $"W5a-11. Delta-1 N2 shape cursor/skip & C7 real place/plan assembly (n2Immut={n2ProbeImmutable} n2Done={n2MainCompletes} c7Far={c7ExactFarOk} c7Cap4={c7Cap4Ok} c7Within4={c7Within4Ok})");
    }

    // Delta-1 C10-2 (DigFillWalk.Plan chosen-route unseenBlocked 1:1 parity) & C3 core replanPending guard on 4th reentry.
    static void W5a_12_Delta1DigFillUnseenAndReplanPendingChecks()
    {
        // C10-2a: Closed fails with closedUnseen=true, open succeeds (openUnseen=false) but rejected for lack of fill blocks/bag room ->
        //         returned plan is null AND unseenBlocked == true (matches chosen closed route, NOT unchosen open route!).
        var fw1 = new DigFillWalk { FillOn = true, Opened = false };
        int asked1 = 0;
        var res1 = fw1.Plan<string>(
            closed: () => { asked1++; return null; },
            asked: () => asked1,
            lowerBound: 5,
            open: () => "open-route",
            tiles: s => 6,
            breaksFill: s => true,
            have: () => false,
            room: s => false,
            log: null,
            out bool unseen1,
            readClosedUnseen: () => true,
            readOpenUnseen: () => false);
        bool c10ClosedTrueOpenFalse = res1 == null && unseen1;

        // C10-2b: Opposite combination — closed fails with closedUnseen=false, open fails with openUnseen=true ->
        //         returned plan is null (closed kept, !v.Dig) AND unseenBlocked == false!
        var fw2 = new DigFillWalk { FillOn = true, Opened = false };
        int asked2 = 0;
        var res2 = fw2.Plan<string>(
            closed: () => { asked2++; return null; },
            asked: () => asked2,
            lowerBound: 5,
            open: () => null,
            tiles: s => 6,
            breaksFill: s => true,
            have: () => true,
            room: s => true,
            log: null,
            out bool unseen2,
            readClosedUnseen: () => false,
            readOpenUnseen: () => true);
        bool c10ClosedFalseOpenTrue = res2 == null && !unseen2;

        // C3 core: 4th reentry with replanPending=true does NOT add to ExhaustedKeys or set reentryExhausted;
        //          once replanPending clears on next build while still blocked, exhausts cleanly once!
        var st = new DestApproachState();
        var pBlock = MakeProbe("chest:10,0", 10, 0, routeSteps: -1);
        var pOpen = MakeProbe("chest:10,0", 10, 0, routeSteps: 4);
        for (int i = 0; i < 4; i++)
        {
            AIDestApproachRules.BeginBuild(st, 1, "craft", in pBlock, 12f, out _, out _, out _, replanPending: false);
            AIDestApproachRules.BeginBuild(st, 1, "craft", in pOpen, 12f, out _, out _, out _, replanPending: false);
        }
        bool holdOnPending = !AIDestApproachRules.BeginBuild(st, 1, "craft", in pBlock, 12f, out _, out _, out bool reExPending, replanPending: true)
            && !reExPending
            && !st.ExhaustedKeys.Contains("chest:10,0");
        bool exhaustAfterClear = !AIDestApproachRules.BeginBuild(st, 1, "craft", in pBlock, 12f, out _, out _, out bool reExClear, replanPending: false)
            && reExClear
            && st.ExhaustedKeys.Contains("chest:10,0");

        // RecordUnseenHandback skips ExhaustedKeys while replanPending=true and exhausts once cleared.
        var stUnseen = new DestApproachState();
        bool unseenFirst3 = true;
        for (int i = 0; i < AIDestApproachRules.MaxNoProgressReentries; i++)
            unseenFirst3 &= AIDestApproachRules.RecordUnseenHandback(stUnseen, 2, "chest:10,0", 12f, replanPending: false);
        bool unseenHold = !AIDestApproachRules.RecordUnseenHandback(stUnseen, 2, "chest:10,0", 12f, replanPending: true)
            && stUnseen.ExhaustedKeys.Count == 0;
        bool unseenExhaustAfterClear = !AIDestApproachRules.RecordUnseenHandback(stUnseen, 2, "chest:10,0", 12f, replanPending: false)
            && stUnseen.ExhaustedKeys.Count == 1
            && stUnseen.ExhaustedKeys.Contains("chest:10,0");

        // CraftScriptState.Decide defers blocking across all activity kinds while ReplanPending=true and blocks once cleared.
        bool craftGuardOk = true;
        foreach (var kind in new[] { GoalKind.Store, GoalKind.Take, GoalKind.Craft, GoalKind.Smelt, GoalKind.Place, GoalKind.Cook })
        {
            var cs = new CraftScriptState(7);
            var fPending = new CraftFacts { Now = 10f, Step = kind, StepKey = $"rp:{kind}", Hp = 100, MaxHp = 100, ReplanPending = true };
            var pPending = cs.Decide(Array.Empty<CraftRow>(), fPending, CraftScriptParams.Default);
            var fClear = new CraftFacts { Now = 12f, Step = kind, StepKey = $"rp:{kind}", Hp = 100, MaxHp = 100, ReplanPending = false };
            var pClear = cs.Decide(Array.Empty<CraftRow>(), fClear, CraftScriptParams.Default);
            craftGuardOk &= !pPending.Blocked && pPending.Index == -1 && pPending.Rule == "C-재계획대기" && pClear.Blocked;
        }

        // Intersection 1: WalkOnlyForBody first-tick tunnel cut records a broken placed-wall cell once before Cleanup/EndOwes -> DigFillDebt.Defer for originWorld.
        var prevEnsure = DigFillDebt.OnEnsureWorldFor;
        DigFillDebt.ClearDeferred();
        bool oweOnceDeferOk;
        try
        {
            DigFillDebt.OnEnsureWorldFor = wId => false; // force Owe -> Defer path
            var fw = new DigFillWalk { FillOn = true, FillMode = true };
            var minedKind = fw.Mined(11, -4, 42, 1, fillCell: true, targetCell: false, placed: true);
            var owes1 = fw.EndOwes();
            var owes2 = fw.EndOwes(); // second Cleanup/EndOwes must be empty (no double-owe)
            int deferredAdded = 0;
            foreach (var c in owes1)
                if (DigFillDebt.Defer("world-orig", "m1", c.X, c.Y, c.Obj, c.Depth, "dig:11,-4", DigFillWhyKind.WalkStopped, "walkOnly cut", c.Placed))
                    deferredAdded++;
            var wrongWorld = DigFillDebt.TakeDeferredFor("world-other");
            var origWorld = DigFillDebt.TakeDeferredFor("world-orig");
            oweOnceDeferOk = minedKind == DigFillRules.Mined.Fill
                && owes1.Count == 1
                && owes2.Count == 0
                && !fw.AnyOpen
                && deferredAdded == 1
                && wrongWorld.Count == 0
                && origWorld.Count == 1
                && origWorld[0].X == 11 && origWorld[0].Y == -4 && origWorld[0].OriginWorld == "world-orig"
                && DigFillDebt.DeferredCount == 0;
        }
        finally
        {
            DigFillDebt.ClearDeferred();
            DigFillDebt.OnEnsureWorldFor = prevEnsure;
        }

        Check(c10ClosedTrueOpenFalse && c10ClosedFalseOpenTrue && holdOnPending && exhaustAfterClear && unseenFirst3 && unseenHold && unseenExhaustAfterClear && craftGuardOk && oweOnceDeferOk,
            $"W5a-12. DigFillWalk unseen parity, ReplanPending guards & WalkOnly cut Owe->Defer once (c10a={c10ClosedTrueOpenFalse} c10b={c10ClosedFalseOpenTrue} c3Hold={holdOnPending} c3Clear={exhaustAfterClear} unseen={unseenFirst3 && unseenHold && unseenExhaustAfterClear} craft={craftGuardOk} oweDeferOnce={oweOnceDeferOk})");
    }

    // Reentry boundary checks (no-handback toggles never exhaust, distNow=-1f after handback counts up to exhaustion)
    // and read-only shape ChestSkip probe parity + full snapshot invariance in PlacePlanScene.
    static void S6_1_ReentryBoundaryAndPlaceShapeChestSkipChecks()
    {
        // 1) Without handback, A->B->A target switching, Eligible=false turns, and area-lost deactivation across 5 rounds
        //    must never exhaust any key or increment NoProgressReentries.
        var stNoHb = new DestApproachState();
        var pA = MakeProbe("chest:10,0", 10, 0, direct: false);
        var pB = MakeProbe("chest:0,20", 0, 20, direct: false);
        var pIneligible = MakeProbe("chest:10,0", 10, 0, eligible: false, direct: false);
        bool noHbOk = true;
        for (int round = 0; round < 5; round++)
        {
            bool onA = AIDestApproachRules.BeginBuild(stNoHb, 1, "craft", in pA, 20f, out _, out _, out bool reA);
            noHbOk &= onA && !reA;
            bool onB = AIDestApproachRules.BeginBuild(stNoHb, 1, "craft", in pB, 25f, out _, out _, out bool reB);
            noHbOk &= onB && !reB;
            bool offInel = !AIDestApproachRules.BeginBuild(stNoHb, 1, "craft", in pIneligible, 20f, out _, out _, out bool reInel);
            noHbOk &= offInel && !reInel;
            bool onA2 = AIDestApproachRules.BeginBuild(stNoHb, 1, "craft", in pA, 20f, out _, out _, out bool reA2);
            noHbOk &= onA2 && !reA2;
            AIDestApproachRules.Deactivate(stNoHb); // area-lost deactivation without handback
        }
        noHbOk &= stNoHb.ExhaustedKeys.Count == 0
            && stNoHb.KeyClocks["chest:10,0"].NoProgressReentries == 0
            && stNoHb.KeyClocks["chest:0,20"].NoProgressReentries == 0;

        // Same no-handback boundary on ActivateRequest (switching A->B->A without Handback).
        var stReqNoHb = new DestApproachState();
        bool reqNoHbOk = true;
        for (int round = 0; round < 5; round++)
        {
            bool rA = AIDestApproachRules.ActivateRequest(stReqNoHb, 2, "farm", in pA, 15f, out _, out bool reA);
            bool rB = AIDestApproachRules.ActivateRequest(stReqNoHb, 2, "farm", in pB, 18f, out _, out bool reB);
            reqNoHbOk &= rA && !reA && rB && !reB;
        }
        reqNoHbOk &= stReqNoHb.ExhaustedKeys.Count == 0
            && stReqNoHb.KeyClocks["chest:10,0"].NoProgressReentries == 0;

        // 2) After handback, reentering with unknown distance (distNow = -1f) must NOT reset progress:
        //    NoProgressReentries increments 1 -> 2 -> 3 and exhausts on the 4th reentry (BeginBuild and ActivateRequest).
        var stNeg = new DestApproachState();
        var pTarget = MakeProbe("chest:30,0", 30, 0, direct: true);
        var pTargetHb = MakeProbe("chest:30,0", 30, 0, direct: true, routeSteps: 4);
        bool negOk = AIDestApproachRules.BeginBuild(stNeg, 3, "craft", in pTarget, 20f, out _, out _, out _);
        for (int i = 1; i <= AIDestApproachRules.MaxNoProgressReentries; i++)
        {
            AIDestApproachRules.BeginBuild(stNeg, 3, "craft", in pTargetHb, 20f, out _, out bool hb, out _);
            bool on = AIDestApproachRules.BeginBuild(stNeg, 3, "craft", in pTarget, -1f, out _, out _, out bool reEx);
            negOk &= hb && on && !reEx && stNeg.NoProgressReentries == i && Math.Abs(stNeg.BestDist - 20f) < 0.001f;
        }
        AIDestApproachRules.BeginBuild(stNeg, 3, "craft", in pTargetHb, 20f, out _, out bool hbFinal, out _);
        bool onFinal = AIDestApproachRules.BeginBuild(stNeg, 3, "craft", in pTarget, -1f, out _, out _, out bool reExFinal);
        negOk &= hbFinal && !onFinal && reExFinal && stNeg.ExhaustedKeys.Contains("chest:30,0");

        // Same distNow = -1f check on ActivateRequest with BestDist initially unknown (-1f).
        var stReqNeg = new DestApproachState();
        bool reqNegOk = AIDestApproachRules.ActivateRequest(stReqNeg, 4, "farm", in pTarget, -1f, out _, out _);
        for (int i = 1; i <= AIDestApproachRules.MaxNoProgressReentries; i++)
        {
            bool hb = AIDestApproachRules.Handback(stReqNeg, 4, "chest:30,0");
            bool on = AIDestApproachRules.ActivateRequest(stReqNeg, 4, "farm", in pTarget, -1f, out _, out bool reEx);
            reqNegOk &= hb && on && !reEx && stReqNeg.NoProgressReentries == i;
        }
        bool reqHbFinal = AIDestApproachRules.Handback(stReqNeg, 4, "chest:30,0");
        bool reqOnFinal = AIDestApproachRules.ActivateRequest(stReqNeg, 4, "farm", in pTarget, -1f, out _, out bool reqReExFinal);
        reqNegOk &= reqHbFinal && !reqOnFinal && reqReExFinal && stReqNeg.ExhaustedKeys.Contains("chest:30,0");

        Check(noHbOk && reqNoHbOk && negOk && reqNegOk,
            $"S6_1-1. Reentry boundary: no-handback 5-round 0-exhaust (build={noHbOk} req={reqNoHbOk}) & distNow=-1f counts to 4th-reentry exhaust (build={negOk} req={reqNegOk})");

        // 3) PlacePlanScene: shape ChestSkip read-only probe parity with CandidatesNow + full state snapshot invariance.
        var w = new PlacePlanScene.World();
        var p = new PlacePlanScene.Entity { Index = 1 };
        var obs = new PlacePlanScene.AIObservation { pos = float3.zero };

        bool CheckShapeChestSkipCase(
            Func<PlacePlanScene.AIGoal, int, int, ChestPlaceDecision> checkFn,
            ChestPlaceDecision preHeld,
            bool placedOne,
            bool canRenew,
            float nowTime,
            bool expectedActionable)
        {
            PlacePlanScene.SceneReset.All();
            PlacePlanScene.AITestSwitches.ChestSortActive = true;
            PlacePlanScene.Time.realtimeSinceStartup = nowTime;
            PlacePlanScene.AIBody.Bag[PlacePlanScene.ObjectID.Chest] = 3;
            var lineRef = new PlaceRef { Kind = "line", X = 1, Y = 0, X2 = 3, Y2 = 0 };
            var g = new PlacePlanScene.AIGoal
            {
                kind = GoalKind.Place,
                item = PlacePlanScene.ObjectID.Chest,
                count = 3,
                where = "line:1,0..3,0",
                whereExplicit = true,
            };
            PlacePlanScene.AIBrain.Goal = g;
            PlacePlanScene.AIPlaceGoal.S.Ref = lineRef;
            PlacePlanScene.AIPlaceGoal.S.Start = 10f;
            PlacePlanScene.AIPlaceGoal.S.ShapeCursor = 0;
            PlacePlanScene.AIPlaceGoal.S.ChestAskAt = 50f;
            if (placedOne)
                PlacePlanScene.AIPlaceGoal.S.Placed.Add((PlacePlanScene.ObjectID.Chest, 12f, new int2(1, 0)));
            if (preHeld != null)
                PlacePlanScene.AIPlaceGoal.S.ChestHold.Put(g, preHeld);
            PlacePlanScene.AIPlaceGoal.CurrentTarget = new PlacePlanScene.AIPlaceGoal.PlaceTarget
            {
                Ref = lineRef,
                Label = "line:1,0..3,0",
                Center = new int2(2, 0),
            };
            PlacePlanScene.AIShare.ChestPlaceCheckFn = checkFn;
            PlacePlanScene.AIShare.CanRenewPlacingFn = _ => canRenew;

            int cursorBefore = PlacePlanScene.AIPlaceGoal.S.ShapeCursor;
            int skippedBefore = PlacePlanScene.AIPlaceGoal.S.Skipped.Count;
            int countBefore = g.count;
            var heldBefore = PlacePlanScene.AIPlaceGoal.S.ChestHold.Held(g);
            float askAtBefore = PlacePlanScene.AIPlaceGoal.S.ChestAskAt;

            var probe = PlacePlanScene.AIPlaceGoal.EvaluatePlaceApproach(w, p, obs, g, "", 0, 3);

            bool immutable = PlacePlanScene.AIPlaceGoal.S.ShapeCursor == cursorBefore
                && PlacePlanScene.AIPlaceGoal.S.Skipped.Count == skippedBefore
                && g.count == countBefore
                && ReferenceEquals(PlacePlanScene.AIPlaceGoal.S.ChestHold.Held(g), heldBefore)
                && Math.Abs(PlacePlanScene.AIPlaceGoal.S.ChestAskAt - askAtBefore) < 0.0001f
                && PlacePlanScene.AIShare.MutatingCheckCalls == 0
                && (preHeld != null || PlacePlanScene.AIShare.ReadOnlyCheckCalls == 1)
                && PlacePlanScene.AIShare.RenewCalls == 0
                && PlacePlanScene.AIShare.TakenCalls == 0
                && PlacePlanScene.AIPlanner.Events.Count == 0
                && PlacePlanScene.AIPlanner.HostEventNotes == 0;

            var cands = PlacePlanScene.AIPlaceGoal.RunCandidatesNow(w, p, obs);
            bool mainHasRow = cands.Count > 0;
            bool probeMatchesMain = (probe.Eligible && probe.CanActNow) == mainHasRow && mainHasRow == expectedActionable;
            return immutable && probeMatchesMain;
        }

        // Case A: fresh ChestPlaceCheck denies placement -> probe ineligible, CandidatesNow 0 rows, zero state mutations.
        bool caseDenied = CheckShapeChestSkipCase(
            (_, __, ___) => new ChestPlaceDecision { Checked = true, Allow = false, Count = 0, Why = "이미 빈 상자 있음" },
            preHeld: null, placedOne: false, canRenew: true, nowTime: 100f, expectedActionable: false);

        // Case B: allowed held decision, 1 chest already placed in shape -> probe ineligible, CandidatesNow 0 rows.
        bool caseOnePlaced = CheckShapeChestSkipCase(
            (_, __, ___) => new ChestPlaceDecision { Checked = true, Allow = true, Count = 1, BaseId = "base:main" },
            preHeld: new ChestPlaceDecision { Checked = true, Allow = true, Count = 1, BaseId = "base:main" },
            placedOne: true, canRenew: true, nowTime: 100f, expectedActionable: false);

        // Case C: allowed held decision, renew window elapsed (>= 2s), another member took placing mark -> probe ineligible, CandidatesNow 0 rows.
        bool casePlacingLost = CheckShapeChestSkipCase(
            (_, __, ___) => new ChestPlaceDecision { Checked = true, Allow = true, Count = 1, BaseId = "base:main" },
            preHeld: new ChestPlaceDecision { Checked = true, Allow = true, Count = 1, BaseId = "base:main" },
            placedOne: false, canRenew: false, nowTime: 100f, expectedActionable: false);

        // Case D (control): allowed decision, none placed yet, renew allowed -> probe Eligible & CanActNow, CandidatesNow 1 row.
        bool caseAllowed = CheckShapeChestSkipCase(
            (_, __, ___) => new ChestPlaceDecision { Checked = true, Allow = true, Count = 1, BaseId = "base:main" },
            preHeld: null, placedOne: false, canRenew: true, nowTime: 100f, expectedActionable: true);

        Check(caseDenied && caseOnePlaced && casePlacingLost && caseAllowed,
            $"S6_1-2. PlacePlanScene shape ChestSkip read-only probe parity & snapshot invariance (denied={caseDenied} onePlaced={caseOnePlaced} lost={casePlacingLost} allowed={caseAllowed})");

        // 4) Real AIShare.ChestSort.cs read-only probe invariance: 2 read-only calls leave role table, _placedG,
        //    SaveRoles, and CHEST-ROLES logs untouched; 1 subsequent mutating call syncs, consumes _placedG, saves, and logs.
        {
            ChestSortProbeScene.AIShare.Reset("w-probe");
            var store = new ChestRoleStore();
            var tbl = new ChestRoleTable { Assigned = true };
            const string existingKey = "chest:InventoryChest@1,0";
            const string newKey = "chest:InventoryChest@5,0";
            tbl.Of(existingKey).R[ChestGroup.Mineral] = 1;
            tbl.Seen.Add(existingKey);
            store.Bases["base"] = tbl;
            ChestSortProbeScene.AIShare.SeedRoles("w-probe", store, dirty: true);
            ChestSortProbeScene.AIShare.SeedPlacedG("base", 5, 0, ChestGroup.Material);

            var existingRow = new SortChest { Key = existingKey, X = 1, Y = 0, Opened = true, Slots = 18, Free = 10 };
            existingRow.Items["CopperOre"] = 50;
            var newRow = new SortChest { Key = newKey, X = 5, Y = 0, Opened = true, Slots = 18, Free = 18 };
            ChestSortProbeScene.AIChestSortBase.RowList = new List<SortChest> { existingRow, newRow };
            ChestSortProbeScene.AIChestSortBase.Live = true;

            var cw = new ChestSortProbeScene.World();
            var cp = new ChestSortProbeScene.Entity { Index = 1 };
            var cg = new ChestSortProbeScene.AIGoal { item = ChestSortProbeScene.ObjectID.InventoryChest, count = 1, source = "llm:Alice#1" };

            var ro1 = ChestSortProbeScene.AIShare.ChestPlaceCheck(cw, cp, cg, 0, 0, readOnly: true);
            var ro2 = ChestSortProbeScene.AIShare.ChestPlaceCheck(cw, cp, cg, 0, 0, readOnly: true);

            bool roUnchanged = ro1.Checked && ro2.Checked
                && ReferenceEquals(store.Get("base"), tbl)
                && !tbl.Seen.Contains(newKey)
                && tbl.Rank(newKey, ChestGroup.Material) == 0
                && ChestSortProbeScene.AIShare.PlacedGCount == 1
                && ChestSortProbeScene.AIShare.HasPlacedG("base", 5, 0)
                && ChestSortProbeScene.AIShare.SaveRolesCalls == 0
                && ChestSortProbeScene.AIShare.CurrentRolesDirty
                && !ChestSortProbeScene.AIPlayerSpikeMod.Logs.Any(l => l.Contains("CHEST-ROLES"));

            var rw = ChestSortProbeScene.AIShare.ChestPlaceCheck(cw, cp, cg, 0, 0, readOnly: false);
            var afterTbl = store.Get("base");
            bool rwApplied = rw.Checked
                && afterTbl != null
                && afterTbl.Seen.Contains(newKey)
                && afterTbl.Rank(newKey, ChestGroup.Material) > 0
                && ChestSortProbeScene.AIShare.PlacedGCount == 0
                && !ChestSortProbeScene.AIShare.HasPlacedG("base", 5, 0)
                && ChestSortProbeScene.AIShare.SaveRolesCalls >= 1
                && ChestSortProbeScene.AIPlayerSpikeMod.Logs.Any(l => l.Contains("CHEST-ROLES"));

            Check(roUnchanged && rwApplied,
                $"S6_4-1. Real AIShare.ChestSort readOnly x2 leaves roles/_placedG/SaveRoles/logs unchanged ({roUnchanged}), then mutating x1 syncs & consumes ({rwApplied})");
        }
    }

    // Unified approach route rule (CanUseApproachRoute), real probe scenes (ApproachScene/PlacePlanScene), and 8-consumer wiring + craft/farm handback guards.
    static void ApproachRouteUnificationAndHandbackChecks()
    {
        // 1) Pure truth table for AIDestApproachRules.CanUseApproachRoute
        bool noPlan = !AIDestApproachRules.CanUseApproachRoute(false, false, false, false, false, false);
        bool fullPlan = AIDestApproachRules.CanUseApproachRoute(true, false, false, false, false, false);
        bool partialEdgeClean = AIDestApproachRules.CanUseApproachRoute(true, true, false, false, true, false);
        bool partialShut = !AIDestApproachRules.CanUseApproachRoute(true, true, true, false, true, false);
        bool partialNoCloser = !AIDestApproachRules.CanUseApproachRoute(true, true, false, true, true, false);
        bool partialNotAtEdge = !AIDestApproachRules.CanUseApproachRoute(true, true, false, false, false, false);
        bool partialNearFront = !AIDestApproachRules.CanUseApproachRoute(true, true, false, false, true, true);
        bool pureOk = noPlan && fullPlan && partialEdgeClean && partialShut && partialNoCloser && partialNotAtEdge && partialNearFront;

        // 2) Real ApproachScene probes (Craft / Smelt / Cook / Place) reject ShutLeg / noCloser / !FrontAtEdge / nearFront, accept full and clean edge partial.
        ApproachScene.TunnelPlan MakePlan(bool partial, bool shutLeg, bool noCloser, bool frontAtEdge, bool nearFront)
            => new ApproachScene.TunnelPlan(6)
            {
                partial = partial,
                ShutLeg = shutLeg,
                noCloser = noCloser,
                FrontAtEdge = frontAtEdge,
                nearFront = nearFront,
                frontWords = "앞길 막힘",
            };

        var w = new ApproachScene.World();
        var p = new ApproachScene.Entity { Index = 1 };
        var obs = new ApproachScene.AIObservation { pos = float3.zero };

        bool CheckFiveProbes(ApproachScene.TunnelPlan plan, bool expectRoutable, bool expectEnclosed)
        {
            // Craft
            ApproachScene.SceneReset.All();
            var ct = new int2(20, 0);
            ApproachScene.AIMemory.Remembered.Add(new ApproachScene.AIMemory.Station { id = ApproachScene.ObjectID.CopperWorkbench, tile = ct });
            ApproachScene.AICraft.ManualSet.Add(ApproachScene.ObjectID.CopperWorkbench);
            ApproachScene.AICraft.PrefabRecipeMap[ApproachScene.ObjectID.CopperWorkbench] = new List<ApproachScene.ObjectID> { ApproachScene.ObjectID.Torch };
            ApproachScene.AICraft.MaterialsMap[ApproachScene.ObjectID.Torch] = new List<(ApproachScene.ObjectID, int, int)> { (ApproachScene.ObjectID.Wood, 2, 2) };
            ApproachScene.AIApproach.Routes[new int2(21, 0)] = plan;
            var pc = ApproachScene.AICraft.EvaluateCraftApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Craft, item = ApproachScene.ObjectID.Torch, count = 1, where = "station:CopperWorkbench@20,0", whereExplicit = true }, "", false, null, null, null);
            bool craftOk = pc.Eligible && (expectRoutable ? pc.RouteSteps == 6 : pc.RouteSteps == -1);

            // Smelt
            ApproachScene.SceneReset.All();
            ApproachScene.AISmelt.Stations.Add(new ApproachScene.AISmelt.Known { id = ApproachScene.ObjectID.Furnace, tile = ct, key = "station:Furnace@20,0" });
            ApproachScene.AISmelt.Recipes[(ApproachScene.ObjectID.Furnace, ApproachScene.ObjectID.CopperBar)] = new ApproachScene.AISmelt.RecipeInfo { Input = "CopperOre", PerOutput = 1 };
            ApproachScene.AISmelt.BagInputCount = 2;
            ApproachScene.AIApproach.Routes[new int2(21, 0)] = plan;
            var ps = ApproachScene.AISmelt.EvaluateSmeltApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Smelt, mode = "put", item = ApproachScene.ObjectID.CopperBar, count = 1, where = "station:Furnace@20,0", whereExplicit = true }, "", null);
            bool smeltOk = ps.Eligible && (expectRoutable ? ps.RouteSteps == 6 : ps.RouteSteps == -1);

            // Cook
            ApproachScene.SceneReset.All();
            ApproachScene.AIVision.CanSeeFn = (_, __) => false;
            ApproachScene.AICook.KnownPotList.Add(new ApproachScene.AICook.PotMem { id = ApproachScene.ObjectID.CookingPot, tile = ct });
            ApproachScene.AIApproach.Routes[new int2(21, 0)] = plan;
            var pk = ApproachScene.AICook.EvaluateCookApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Cook, mode = "put", where = "pot:CookingPot@20,0", whereExplicit = true }, "", false, null, null);
            bool cookOk = pk.Eligible && (expectRoutable ? pk.RouteSteps == 6 : pk.RouteSteps == -1);

            // Place (exact tile via ProbeGoRoute)
            ApproachScene.SceneReset.All();
            ApproachScene.AIBody.Bag[ApproachScene.ObjectID.Torch] = 1;
            var target = new ApproachScene.AIPlaceGoal.PlaceTarget { Ref = new PlaceRef { Kind = "tile", X = 20, Y = 0 }, Label = "지정 칸", Center = ct, ExactTile = true };
            target.Stands.Add(new int2(21, 0));
            ApproachScene.AIPlaceGoal.CurrentTarget = target;
            ApproachScene.AIBrain.Plans[new int2(21, 0)] = plan;
            var pp = ApproachScene.AIPlaceGoal.EvaluatePlaceApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Place, item = ApproachScene.ObjectID.Torch, count = 1, where = "tile:20,0", whereExplicit = true }, "", 0, 3);
            bool placeOk = pp.Eligible && (expectRoutable ? pp.RouteSteps == 6 : pp.RouteSteps == -1);

            // Maintenance (real ProbeDestApproach, 0 mutations)
            ApproachScene.SceneReset.All();
            ApproachScene.AIVision.CanSeeFn = (_, __) => false;
            ApproachScene.AIMaintenance.KnownList.Add(("station:SalvageAndRepairStation@20,0", ApproachScene.ObjectID.SalvageAndRepairStation, ct, ApproachScene.Entity.Null, false, 100L));
            ApproachScene.AIApproach.Routes[new int2(21, 0)] = plan;
            var pm = ApproachScene.AIMaintenance.ProbeDestApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Maintenance, mode = "repair", where = "station:SalvageAndRepairStation@20,0", whereExplicit = true }, "", null);
            bool maintWhyOk = expectRoutable
                ? pm.RouteWhy == ""
                : (!string.IsNullOrEmpty(pm.RouteWhy) && (expectEnclosed ? pm.RouteWhy.Contains(AIWayMemory.EnclosedWords(plan.frontWords)) : pm.RouteWhy.Contains(plan.frontWords)));
            bool maintOk = pm.Eligible && (expectRoutable ? pm.RouteSteps == 6 : pm.RouteSteps == -1) && maintWhyOk && ApproachScene.AIMaintenance.MutationCount == 0;

            return craftOk && smeltOk && cookOk && placeOk && maintOk;
        }

        bool sceneFull = CheckFiveProbes(MakePlan(false, false, false, false, false), true, false);
        bool sceneEdgeClean = CheckFiveProbes(MakePlan(true, false, false, true, false), true, false);
        bool sceneShut = CheckFiveProbes(MakePlan(true, true, false, true, false), false, true);
        bool sceneNoCloser = CheckFiveProbes(MakePlan(true, false, true, true, false), false, true);
        bool sceneNotAtEdge = CheckFiveProbes(MakePlan(true, false, false, false, false), false, false);
        bool sceneNearFront = CheckFiveProbes(MakePlan(true, false, false, true, true), false, false);
        bool approachSceneOk = sceneFull && sceneEdgeClean && sceneShut && sceneNoCloser && sceneNotAtEdge && sceneNearFront;

        // 2b) Consistency: rejected A (nearFront/!FrontAtEdge/noCloser/ShutLeg) + normal B -> B chosen from probe through actual candidate selection (Smelt / Maintenance / Place);
        //     in-view maintenance walkOnly partial -> CanActAtVisibleStation=false / CanActNow=false;
        //     multi-stand skipping: stand 1 rejected + stand 2 usable -> stand 2 picked.
        bool abAndWalkOnlyOk = true;
        var badKinds = new[]
        {
            MakePlan(true, false, false, true, true),  // nearFront
            MakePlan(true, false, false, false, false), // !FrontAtEdge
            MakePlan(true, false, true, true, false),  // noCloser
            MakePlan(true, true, false, true, false),  // ShutLeg
        };
        foreach (var bad in badKinds)
        {
            var good = MakePlan(false, false, false, false, false);

            // Smelt A(rejected) + B(usable)
            ApproachScene.SceneReset.All();
            var sA = new ApproachScene.AISmelt.Known { id = ApproachScene.ObjectID.Furnace, tile = new int2(10, 0), key = "station:Furnace@10,0" };
            var sB = new ApproachScene.AISmelt.Known { id = ApproachScene.ObjectID.Furnace, tile = new int2(25, 0), key = "station:Furnace@25,0" };
            ApproachScene.AISmelt.Stations.Add(sA);
            ApproachScene.AISmelt.Stations.Add(sB);
            ApproachScene.AISmelt.Recipes[(ApproachScene.ObjectID.Furnace, ApproachScene.ObjectID.CopperBar)] = new ApproachScene.AISmelt.RecipeInfo { Input = "CopperOre", PerOutput = 1 };
            ApproachScene.AISmelt.BagInputCount = 2;
            ApproachScene.AIApproach.Routes[new int2(11, 0)] = bad;
            ApproachScene.AIApproach.Routes[new int2(26, 0)] = good;
            var smeltGoal = new ApproachScene.AIGoal { kind = GoalKind.Smelt, mode = "put", item = ApproachScene.ObjectID.CopperBar, count = 1 };
            var smeltProbe = ApproachScene.AISmelt.EvaluateSmeltApproach(w, p, obs, smeltGoal, "", null);
            var smeltPicked = sA;
            var smeltPlan = ApproachScene.AISmelt.TestResolveOffscreen(w, p, smeltGoal, ApproachScene.AISmelt.Stations, 0, ref smeltPicked, out int2 smeltStand, out _, out _, out _);
            if (!smeltProbe.Eligible || !smeltProbe.HasAlternative || smeltPlan == null || smeltPicked.key != sB.key || smeltStand.x != 26)
                abAndWalkOnlyOk = false;

            // Maintenance A(rejected) + B(usable)
            ApproachScene.SceneReset.All();
            ApproachScene.AIVision.CanSeeFn = (_, __) => false;
            var mKnown = new List<(string where, ApproachScene.ObjectID id, int2 tile, ApproachScene.Entity visibleEntity, bool inView, long seenUnix)>
            {
                ("station:SalvageAndRepairStation@10,0", ApproachScene.ObjectID.SalvageAndRepairStation, new int2(10, 0), ApproachScene.Entity.Null, false, 100L),
                ("station:SalvageAndRepairStation@25,0", ApproachScene.ObjectID.SalvageAndRepairStation, new int2(25, 0), ApproachScene.Entity.Null, false, 100L),
            };
            ApproachScene.AIMaintenance.KnownList.AddRange(mKnown);
            ApproachScene.AIApproach.Routes[new int2(11, 0)] = bad;
            ApproachScene.AIApproach.Routes[new int2(26, 0)] = good;
            var maintGoal = new ApproachScene.AIGoal { kind = GoalKind.Maintenance, mode = "repair" };
            var maintProbe = ApproachScene.AIMaintenance.ProbeDestApproach(w, p, obs, maintGoal, "", null);
            var mOpts = new List<MaintStationOption>();
            var mRoutes = new List<(int2 stand, ApproachScene.TunnelPlan route, string routeWhy)>();
            ApproachScene.AIMaintenance.TestBuildStationOptions(w, p, float3.zero, mKnown, null, mOpts, mRoutes);
            int mIdx = AIMaintenanceScript.ChooseMaintenanceStation(mOpts, "", "", out _, out _);
            if (!maintProbe.Eligible || maintProbe.RouteSteps != 6 || maintProbe.X != 25 || mIdx != 1 || mOpts[0].HasCachedRoute || mRoutes[0].route != null || !mOpts[1].HasCachedRoute || mRoutes[1].stand.x != 26)
                abAndWalkOnlyOk = false;

            // Maintenance in-view walkOnly partial -> CanActAtVisibleStation=false & CanActNow=false
            ApproachScene.SceneReset.All();
            ApproachScene.AIVision.CanSeeFn = (_, __) => true;
            var visTile = new int2(6, 0);
            ApproachScene.AIMaintenance.KnownList.Add(("station:SalvageAndRepairStation@6,0", ApproachScene.ObjectID.SalvageAndRepairStation, visTile, new ApproachScene.Entity { Index = 9 }, true, 100L));
            ApproachScene.AIApproach.WalkOnlyRoutes[new int2(7, 0)] = bad;
            bool visBad = ApproachScene.AIMaintenance.CanActAtVisibleStation(w, p, ApproachScene.ObjectID.SalvageAndRepairStation, visTile);
            var visProbeBad = ApproachScene.AIMaintenance.ProbeDestApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Maintenance, mode = "repair" }, "", null);
            ApproachScene.AIApproach.WalkOnlyRoutes[new int2(7, 0)] = good;
            bool visGood = ApproachScene.AIMaintenance.CanActAtVisibleStation(w, p, ApproachScene.ObjectID.SalvageAndRepairStation, visTile);
            if (visBad || visProbeBad.CanActNow || !visGood)
                abAndWalkOnlyOk = false;

            // Place Go: stand A(rejected) + stand B(usable) -> Go picks stand B
            ApproachScene.SceneReset.All();
            ApproachScene.AIBrain.Goal = new ApproachScene.AIGoal { kind = GoalKind.Place, item = ApproachScene.ObjectID.Torch, count = 1, where = "tile:20,0", whereExplicit = true };
            var pt = new ApproachScene.AIPlaceGoal.PlaceTarget { Ref = new PlaceRef { Kind = "tile", X = 20, Y = 0 }, Label = "지정 칸", Center = new int2(20, 0), ExactTile = true };
            pt.Stands.Add(new int2(19, 0));
            pt.Stands.Add(new int2(21, 0));
            ApproachScene.AIBrain.Plans[new int2(19, 0)] = bad;
            ApproachScene.AIBrain.Plans[new int2(21, 0)] = good;
            var placeCands = new List<ApproachScene.AICandidate>();
            ApproachScene.AIPlaceGoal.TestGo(w, p, "", pt, "놓기", placeCands);
            if (placeCands.Count != 1 || placeCands[0].tile.x != 21)
                abAndWalkOnlyOk = false;

            // Multi-stand skipping: stand 1 rejected + stand 2 usable -> Craft skips stand 1 and picks stand 2.
            ApproachScene.SceneReset.All();
            ApproachScene.AIVision.CanSeeFn = (_, __) => false;
            ApproachScene.AICraft.StandTilesForFn = st => new List<int2> { st.tile + new int2(-1, 0), st.tile + new int2(1, 0) };
            ApproachScene.AIMemory.Remembered.Add(new ApproachScene.AIMemory.Station { id = ApproachScene.ObjectID.CopperWorkbench, tile = new int2(20, 0) });
            ApproachScene.AICraft.ManualSet.Add(ApproachScene.ObjectID.CopperWorkbench);
            ApproachScene.AICraft.PrefabRecipeMap[ApproachScene.ObjectID.CopperWorkbench] = new List<ApproachScene.ObjectID> { ApproachScene.ObjectID.Torch };
            ApproachScene.AICraft.MaterialsMap[ApproachScene.ObjectID.Torch] = new List<(ApproachScene.ObjectID, int, int)> { (ApproachScene.ObjectID.Wood, 2, 2) };
            ApproachScene.AIApproach.Routes[new int2(19, 0)] = bad;
            ApproachScene.AIApproach.Routes[new int2(21, 0)] = MakePlan(true, false, false, true, false); // edge-clean
            var pcMulti = ApproachScene.AICraft.EvaluateCraftApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Craft, item = ApproachScene.ObjectID.Torch, count = 1, where = "station:CopperWorkbench@20,0", whereExplicit = true }, "", false, null, null, null);
            if (!pcMulti.Eligible || pcMulti.RouteSteps != 6)
                abAndWalkOnlyOk = false;
        }

        // Visible craft station & cooking pot 4-state alignment + RootStandTilesFor 2nd-pass fallback.
        {
            // Craft visible: in-range -> CanActNow=true; walkOnly blocked + RootStandTilesFor route -> CanActNow=false, RouteSteps=6; no route -> RouteSteps=-1
            ApproachScene.SceneReset.All();
            ApproachScene.AIVision.CanSeeFn = (_, __) => true;
            var vsNear = new ApproachScene.AICraft.VisibleStation { entity = new ApproachScene.Entity { Index = 21 }, id = ApproachScene.ObjectID.CopperWorkbench, pos = new float3(2f, 0f, 0f) };
            vsNear.recipes.Add(ApproachScene.ObjectID.Torch);
            ApproachScene.AICraft.VisibleStations.Add(vsNear);
            var pCraftNear = ApproachScene.AICraft.EvaluateCraftApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Craft, item = ApproachScene.ObjectID.Torch, count = 1, where = "station:CopperWorkbench@2,0", whereExplicit = true }, "", false, null, null, null);

            ApproachScene.SceneReset.All();
            ApproachScene.AIVision.CanSeeFn = (_, __) => true;
            var vsFar = new ApproachScene.AICraft.VisibleStation { entity = new ApproachScene.Entity { Index = 22 }, id = ApproachScene.ObjectID.CopperWorkbench, pos = new float3(6f, 0f, 0f) };
            vsFar.recipes.Add(ApproachScene.ObjectID.Torch);
            ApproachScene.AICraft.VisibleStations.Add(vsFar);
            ApproachScene.AICraft.StandTilesForFn = _ => new List<int2>();
            ApproachScene.AICraft.RootStandTilesForFn = st => new List<int2> { st.tile + new int2(-1, 0) };
            ApproachScene.AIApproach.Routes[new int2(5, 0)] = MakePlan(false, false, false, false, false);
            var pCraftRoot = ApproachScene.AICraft.EvaluateCraftApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Craft, item = ApproachScene.ObjectID.Torch, count = 1, where = "station:CopperWorkbench@6,0", whereExplicit = true }, "", false, null, null, null);
            ApproachScene.AIApproach.Routes.Clear();
            var pCraftNoRoute = ApproachScene.AICraft.EvaluateCraftApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Craft, item = ApproachScene.ObjectID.Torch, count = 1, where = "station:CopperWorkbench@6,0", whereExplicit = true }, "", false, null, null, null);

            // Cook visible: !needWalk -> CanActNow=true; needWalk + RootStandTilesFor route -> CanActNow=false, RouteSteps=6; needWalk + no route -> RouteSteps=-1
            ApproachScene.SceneReset.All();
            ApproachScene.AIVision.CanSeeFn = (_, __) => true;
            ApproachScene.AICook.InViewPots.Add(new ApproachScene.AICook.PotView { id = ApproachScene.ObjectID.CookingPot, tile = new int2(6, 0) });
            ApproachScene.AICook.VisibleNeedsWalk = false;
            var pCookNow = ApproachScene.AICook.EvaluateCookApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Cook, mode = "put", where = "pot:CookingPot@6,0", whereExplicit = true }, "", false, null, null);
            ApproachScene.AICook.VisibleNeedsWalk = true;
            ApproachScene.AICraft.StandTilesForFn = _ => new List<int2>();
            ApproachScene.AICraft.RootStandTilesForFn = st => new List<int2> { st.tile + new int2(-1, 0) };
            ApproachScene.AIApproach.Routes[new int2(5, 0)] = MakePlan(false, false, false, false, false);
            var pCookRoot = ApproachScene.AICook.EvaluateCookApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Cook, mode = "put", where = "pot:CookingPot@6,0", whereExplicit = true }, "", false, null, null);
            ApproachScene.AIApproach.Routes.Clear();
            var pCookNoRoute = ApproachScene.AICook.EvaluateCookApproach(w, p, obs, new ApproachScene.AIGoal { kind = GoalKind.Cook, mode = "put", where = "pot:CookingPot@6,0", whereExplicit = true }, "", false, null, null);

            if (!(pCraftNear.Eligible && pCraftNear.CanActNow
                && pCraftRoot.Eligible && !pCraftRoot.CanActNow && pCraftRoot.RouteSteps == 6
                && pCraftNoRoute.Eligible && !pCraftNoRoute.CanActNow && pCraftNoRoute.RouteSteps == -1
                && pCookNow.Eligible && pCookNow.CanActNow
                && pCookRoot.Eligible && !pCookRoot.CanActNow && pCookRoot.RouteSteps == 6
                && pCookNoRoute.Eligible && !pCookNoRoute.CanActNow && pCookNoRoute.RouteSteps == -1))
                abAndWalkOnlyOk = false;
        }

        // 2c) Real AIFarm.CanWalkReachStandForScript & AIFarm.GoOption via RoslynScene:
        //     walkOnly partial -> false; GoOption rejects bad partial, skips WayPlanSays.Found on valid edge partial, and writes Found on full plan.
        bool farmSceneOk;
        {
            string goOptionSrc = RoslynScene.Method("AIFarm.cs", "AIFarm", "GoOption", 10);
            string canWalkSrc = RoslynScene.Method("AIFarm.cs", "AIFarm", "CanWalkReachStandForScript", 5);
            string farmDriver = @"
using System;
using System.Collections.Generic;
using Unity.Mathematics;
namespace FarmWalkSceneNS
{
    public sealed class World { }
    public struct Entity { }
    public sealed class AICandidate { public string key; public int2 tile; }
    public sealed class TunnelPlan
    {
        public readonly List<int2> path = new List<int2>();
        public readonly List<int2> walls = new List<int2>();
        public bool partial, ShutLeg, noCloser, FrontAtEdge, nearFront;
        public string frontWords = """";
        public float EstimatedSeconds = 2f;
        public string BlockSummary() => walls.Count + ""개"";
        public TunnelPlan(int steps) { for (int i = 0; i < steps; i++) path.Add(new int2(i, 0)); }
    }
    public sealed class AITileReader { public AITileReader(World w) { } }
    public static class AIVision { public static bool CanSee(float3 me, int2 t) => true; }
    public static class AIPlayerSpikeMod { public static void Log(string s) { } }
    public static class AIBody { public static int2 TileOf(float3 p) => new int2((int)math.round(p.x), (int)math.round(p.z)); }
    public static class GroundFixSkill { public static bool TryNearestStand(World w, Entity p, AITileReader tr, float3 me, int2 target, out int2 stand) { stand = AIFarm.NextStand; return true; } }
    public static class AIWayLayer
    {
        public static class Memory
        {
            public static readonly List<WayPlanSays> Recorded = new List<WayPlanSays>();
            public static bool PlanNoneOut(int2 at, bool alsoTrip) => false;
            public static void Planned(int2 at, WayPlanSays says, string why, string key) => Recorded.Add(says);
        }
    }
    public static class AIApproach
    {
        public static TunnelPlan NextPlan;
        public static TunnelPlan FirstCached(World w, Entity p, IList<int2> stands, out int2 stand, out string why)
        {
            stand = stands.Count > 0 ? stands[0] : default;
            why = ""길 없음"";
            return NextPlan;
        }
        public static AICandidate WalkCandidate(int2 st, string what, bool progress) => new AICandidate { key = $""dig:{st.x},{st.y}"", tile = st };
    }
    public static class AIBrain
    {
        public static TunnelPlan NextWalkOnly;
        public static TunnelPlan PlanC(World w, Entity p, int2 tile, out string why, bool walkOnly = false) { why = ""길 없음""; return walkOnly ? NextWalkOnly : null; }
        public static bool CanUseApproachPlan(TunnelPlan plan)
            => plan != null && AIDestApproachRules.CanUseApproachRoute(true, plan.partial, plan.ShutLeg, plan.noCloser, plan.FrontAtEdge, plan.nearFront);
        public static string ApproachRouteRejectWhy(TunnelPlan plan, string fallbackWhy)
            => AIDestApproachRules.FormatRouteRejectWhy(plan != null, plan != null && plan.noCloser, plan != null && plan.ShutLeg, plan?.frontWords, fallbackWhy);
    }
    public static class AIFarm
    {
        public struct Crop { public bool root, ripe; }
        public static readonly Dictionary<int2, Crop> VisibleCrops = new Dictionary<int2, Crop>();
        public static bool LastHit;
        static bool _lastGoBudgetExhausted;
        public static int2 NextStand = new int2(5, 0);
        static void NoteGoFail(string s) { }
        static Dictionary<int2, Crop> CropsInView(World w, float3 me) => VisibleCrops;
        static List<int2> CollectGoStands(World w, Entity p, float3 me, int2 at) => new List<int2> { at + new int2(-1, 0) };
        static bool IsWalkingToGoTarget(string curKey, int2 at, List<int2> stands) => false;
        static bool StandFor(World w, Entity p, AITileReader tr, float3 me, int2 target, out int2 stand, bool hit) { LastHit = hit; stand = NextStand; return true; }
        " + goOptionSrc + @"
        " + canWalkSrc + @"
        public static bool RunChecks()
        {
            var w = new World(); var p = new Entity();
            // 1) CanWalkReachStandForScript rejects bad walkOnly partial, accepts full, and passes hit:true for visible ripe RootPlant
            VisibleCrops.Clear();
            AIBrain.NextWalkOnly = new TunnelPlan(4) { partial = true, noCloser = true, FrontAtEdge = true, frontWords = ""물 막힘"" };
            bool walkNoCloser = CanWalkReachStandForScript(w, p, float3.zero, new int2(6, 0), FarmRole.Hoe);
            AIBrain.NextWalkOnly = new TunnelPlan(4) { partial = true, FrontAtEdge = false, frontWords = ""창 안"" };
            bool walkNotEdge = CanWalkReachStandForScript(w, p, float3.zero, new int2(6, 0), FarmRole.GroundOutWalk);
            AIBrain.NextWalkOnly = new TunnelPlan(4) { partial = false };
            bool walkFull = CanWalkReachStandForScript(w, p, float3.zero, new int2(6, 0), FarmRole.Hoe);
            bool normalHitFalse = !LastHit;
            VisibleCrops[new int2(6, 0)] = new Crop { root = true, ripe = true };
            bool walkRoot = CanWalkReachStandForScript(w, p, float3.zero, new int2(6, 0), FarmRole.Harvest);
            bool rootHitTrue = LastHit;

            // 2) GoOption: bad partial -> false + WayPlanSays.None; edge partial -> true + NO WayPlanSays.Found; full -> true + WayPlanSays.Found
            AIWayLayer.Memory.Recorded.Clear();
            AIApproach.NextPlan = new TunnelPlan(5) { partial = true, nearFront = true, FrontAtEdge = true, frontWords = ""미관측"" };
            bool goBad = GoOption(w, p, float3.zero, new int2(20, 0), ""밭"", ""일구기"", """", out _, out _);
            bool badRecordedNone = AIWayLayer.Memory.Recorded.Count == 1 && AIWayLayer.Memory.Recorded[0] == WayPlanSays.None;

            AIWayLayer.Memory.Recorded.Clear();
            AIApproach.NextPlan = new TunnelPlan(5) { partial = true, FrontAtEdge = true };
            bool goEdge = GoOption(w, p, float3.zero, new int2(20, 0), ""밭"", ""일구기"", """", out var cEdge, out _);
            bool edgeNoFound = AIWayLayer.Memory.Recorded.Count == 0 && cEdge != null;

            AIWayLayer.Memory.Recorded.Clear();
            AIApproach.NextPlan = new TunnelPlan(5) { partial = false };
            bool goFull = GoOption(w, p, float3.zero, new int2(20, 0), ""밭"", ""일구기"", """", out var cFull, out _);
            bool fullFound = AIWayLayer.Memory.Recorded.Count == 1 && AIWayLayer.Memory.Recorded[0] == WayPlanSays.Found && cFull != null;

            return !walkNoCloser && !walkNotEdge && walkFull && normalHitFalse && walkRoot && rootHitTrue && !goBad && badRecordedNone && goEdge && edgeNoFound && goFull && fullFound;
        }
    }
}
";
            var farmAsm = RoslynScene.Compile("FarmWalkScene", farmDriver);
            var farmMi = farmAsm.GetType("FarmWalkSceneNS.AIFarm").GetMethod("RunChecks", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            farmSceneOk = (bool)farmMi.Invoke(null, null);
        }

        // 3) PlacePlanScene ProbePlanSlot rejects unusable partial plan and accepts clean edge partial plan (with walls==0).
        bool planSlotOk;
        {
            var pw = new PlacePlanScene.World();
            var pp = new PlacePlanScene.Entity { Index = 1 };
            PlacePlanScene.SceneReset.All();
            PlacePlanScene.AIBody.Bag[PlacePlanScene.ObjectID.Chest] = 1;
            PlacePlanScene.AIBasePlan.On = true;
            PlacePlanScene.AIBasePlan.Slots = new List<BasePlanSlot> { new BasePlanSlot { Id = "s1", Item = "Chest", X = 16, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free } };
            var badPartial = new PlacePlanScene.TunnelPlan(7) { partial = true, noCloser = true, FrontAtEdge = true, frontWords = "물 막힘" };
            PlacePlanScene.AIBrain.WalkOnlyPlans[new int2(17, 0)] = badPartial;
            var rBad = PlacePlanScene.AIBasePlanPlace.ProbePlanSlot(pw, pp, PlacePlanScene.ObjectID.Chest);
            var goodPartial = new PlacePlanScene.TunnelPlan(7) { partial = true, FrontAtEdge = true };
            PlacePlanScene.AIBrain.WalkOnlyPlans[new int2(17, 0)] = goodPartial;
            var rGood = PlacePlanScene.AIBasePlanPlace.ProbePlanSlot(pw, pp, PlacePlanScene.ObjectID.Chest);

            // Base-place root-cut step: walkOnly missing, plain route to 4-directional side has 0 fills + visible non-protected big root -> routable; protected root or real wall -> rejected.
            PlacePlanScene.AIBrain.WalkOnlyPlans.Clear();
            var rootTile = new int2(15, 0);
            PlacePlanScene.RootSkill.Roots.Add(rootTile);
            var rootPlan = new PlacePlanScene.TunnelPlan(7);
            rootPlan.walls.Add((rootTile, PlacePlanScene.ObjectID.None, 1));
            rootPlan.breaks[rootTile] = (PathBreak.RootTile, PlacePlanScene.Entity.Null);
            PlacePlanScene.AIBrain.Plans[new int2(15, 0)] = rootPlan;
            var rRootCut = PlacePlanScene.AIBasePlanPlace.ProbePlanSlot(pw, pp, PlacePlanScene.ObjectID.Chest);

            PlacePlanScene.AIEdge.ProtectedRoots.Add(rootTile);
            var rProtRoot = PlacePlanScene.AIBasePlanPlace.ProbePlanSlot(pw, pp, PlacePlanScene.ObjectID.Chest);
            PlacePlanScene.AIEdge.ProtectedRoots.Clear();

            var wallPlan = new PlacePlanScene.TunnelPlan(7, wallCount: 1);
            PlacePlanScene.AIBrain.Plans[new int2(15, 0)] = wallPlan;
            var rWall = PlacePlanScene.AIBasePlanPlace.ProbePlanSlot(pw, pp, PlacePlanScene.ObjectID.Chest);

            // Near-slot diagonal trap: all 4 cardinal sides of (3,0) are big roots while diagonal (2,1) has a 0-wall route -> TryBasePlaceRootCut ignores diagonal and emits cardinal root-cut candidate.
            PlacePlanScene.SceneReset.All();
            PlacePlanScene.AIBody.Bag[PlacePlanScene.ObjectID.Chest] = 1;
            PlacePlanScene.AIBasePlan.On = true;
            PlacePlanScene.AIBasePlan.Slots = new List<BasePlanSlot> { new BasePlanSlot { Id = "sNear", Item = "Chest", X = 3, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free } };
            PlacePlanScene.AIPlaceSpot.ForTileNoStandFn = _ => true;
            foreach (var cr in new[] { new int2(2, 0), new int2(4, 0), new int2(3, -1), new int2(3, 1) })
                PlacePlanScene.RootSkill.Roots.Add(cr);
            PlacePlanScene.AIBrain.Plans[new int2(2, 1)] = new PlacePlanScene.TunnelPlan(2); // diagonal 0-wall trap
            var nearRootPlan = new PlacePlanScene.TunnelPlan(2);
            nearRootPlan.walls.Add((new int2(2, 0), PlacePlanScene.ObjectID.None, 1));
            nearRootPlan.breaks[new int2(2, 0)] = (PathBreak.RootTile, PlacePlanScene.Entity.Null);
            PlacePlanScene.AIBrain.Plans[new int2(2, 0)] = nearRootPlan;
            var rNearProbe = PlacePlanScene.AIBasePlanPlace.ProbePlanSlot(pw, pp, PlacePlanScene.ObjectID.Chest);
            var nearOpts = PlacePlanScene.AIBasePlanPlace.Options(pw, pp, PlacePlanScene.ObjectID.Chest, "head", "why", true, false, out _);
            bool nearDiagOk = rNearProbe.Handled && rNearProbe.RouteSteps == 2
                && nearOpts != null && nearOpts.Count == 1 && nearOpts[0].kind == "root" && math.all(nearOpts[0].tile == new int2(2, 0));

            // Boundary gap parity: near root-blocked gap is probed consistently with BoundaryCandidates (both scan gaps[0..2]).
            PlacePlanScene.SceneReset.All();
            PlacePlanScene.AIBody.Bag[PlacePlanScene.ObjectID.Chest] = 1;
            PlacePlanScene.AIPlaceGoal.BoundaryFlag = true;
            PlacePlanScene.AIBasePlan.Boundary = new PlacePlanScene.AIBasePlan.BoundaryStatus { HasPlan = true };
            PlacePlanScene.AIBasePlan.Boundary.Targets.Add(new int2(3, 0));
            foreach (var cr in new[] { new int2(2, 0), new int2(4, 0), new int2(3, -1), new int2(3, 1) })
                PlacePlanScene.RootSkill.Roots.Add(cr);
            PlacePlanScene.AIBrain.Plans[new int2(2, 0)] = nearRootPlan;
            var bTarget = new PlacePlanScene.AIPlaceGoal.PlaceTarget { Ref = new PlaceRef { Kind = "base" }, Label = "본 기지 경계", Center = new int2(3, 0) };
            PlacePlanScene.AIPlaceGoal.CurrentTarget = bTarget;
            var bProbe = PlacePlanScene.AIPlaceGoal.EvaluatePlaceApproach(pw, pp, new PlacePlanScene.AIObservation(),
                new PlacePlanScene.AIGoal { kind = GoalKind.Place, item = PlacePlanScene.ObjectID.Chest, count = 1, where = "base" }, "", 0, 1);
            bool boundaryGapOk = bProbe.Eligible && !bProbe.CanActNow && bProbe.RouteSteps == 2 && bProbe.X == 3 && bProbe.Y == 0;

            planSlotOk = rBad.Handled && rBad.RouteSteps == -1 && rGood.Handled && rGood.RouteSteps == 7
                && rRootCut.Handled && rRootCut.RouteSteps == 7
                && rProtRoot.Handled && rProtRoot.RouteSteps == -1
                && rWall.Handled && rWall.RouteSteps == -1
                && nearDiagOk && boundaryGapOk;
        }

        // 4) Roslyn AST wiring across all 8 consumers + candidate selectors + craft OnHandback + farm RoutePartial guard.
        var invAppTree = RoslynRules.Parse("AIInventoryMenu.Approach.cs");
        var invM = RoslynRules.FindMethod(invAppTree, "ChestApproachRoute", "AIInventoryMenu");
        var craftTree = RoslynRules.Parse("AICraft.cs");
        var craftM = RoslynRules.FindMethod(craftTree, "EvaluateCraftApproach", "AICraft");
        var craftTryM = RoslynRules.FindMethod(craftTree, "TryApproachPlan", "AICraft");
        var craftVisM = RoslynRules.FindMethod(craftTree, "CanReachVisibleStationWalkOnly", "AICraft");
        var smeltTree = RoslynRules.Parse("AISmelt.Approach.cs");
        var smeltM = RoslynRules.FindMethod(smeltTree, "EvaluateSmeltApproach", "AISmelt");
        var smeltResolveM = RoslynRules.FindMethod(smeltTree, "ResolveOffscreenStation", "AISmelt");
        var cookTree = RoslynRules.Parse("AICook.cs");
        var cookM = RoslynRules.FindMethod(cookTree, "EvaluateCookApproach", "AICook");
        var cookVisM = RoslynRules.FindMethod(cookTree, "CanReachVisiblePotWalkOnly", "AICook");
        var placeTree = RoslynRules.Parse("AIPlaces.cs");
        var placeGoM = RoslynRules.FindMethod(placeTree, "ProbeGoRoute", "AIPlaceGoal");
        var placeCoreM = RoslynRules.FindMethod(placeTree, "EvaluatePlaceApproachCore", "AIPlaceGoal");
        var placeRealGoM = RoslynRules.FindMethod(placeTree, "Go", "AIPlaceGoal");
        var planSlotM = RoslynRules.FindMethod(RoslynRules.Parse("AIBasePlanPlace.Probe.cs"), "ProbePlanSlot", "AIBasePlanPlace");
        var farmScriptTree = RoslynRules.Parse("AIBrain.FarmScript.cs");
        var farmProbeM = RoslynRules.FindMethod(farmScriptTree, "FarmDestApproachProbe", "AIBrain");
        var farmHbM = RoslynRules.FindMethod(farmScriptTree, "FarmDestApproachOnHandback", "AIBrain");
        var farmTree = RoslynRules.Parse("AIFarm.cs");
        var farmGoM = RoslynRules.FindMethod(farmTree, "GoOption", "AIFarm", 10);
        var farmCanWalkM = RoslynRules.FindMethod(farmTree, "CanWalkReachStandForScript", "AIFarm");
        var maintTree = RoslynRules.Parse("AIMaintenance.cs");
        var maintBuildM = RoslynRules.FindMethod(maintTree, "BuildStationOptions", "AIMaintenance");
        var maintProbeM = RoslynRules.FindMethod(maintTree, "ProbeDestApproach", "AIMaintenance");
        var maintLoadM = RoslynRules.FindMethod(maintTree, "ScriptLoadCandidates", "AIMaintenance");
        var maintVisM = RoslynRules.FindMethod(maintTree, "CanActAtVisibleStation", "AIMaintenance");
        var basePrepAltM = RoslynRules.FindMethod(RoslynRules.Parse("AIBase.cs"), "HasStorePrepAlternative", "AIBase");
        var daTree = RoslynRules.Parse("AIBrain.DestApproach.cs");
        var daRegM = RoslynRules.FindMethod(daTree, "RegisterCraftDestApproachArea", "AIBrain");
        var daHbM = RoslynRules.FindMethod(daTree, "CraftDestApproachOnHandback", "AIBrain");
        var daRelAltM = RoslynRules.FindMethod(daTree, "ReleaseUnseenErrandFailForAlternative", "AIBrain");

        bool wiringOk = RoslynRules.HasCall(invM, "AIBrain.CanUseApproachPlan")
            && RoslynRules.CountCalls(invAppTree, "ChestApproachRoute") == 4
            && RoslynRules.HasCall(craftTryM, "AIBrain.CanUseApproachPlan")
            && RoslynRules.HasCall(craftVisM, "AIBrain.CanUseApproachPlan")
            && RoslynRules.HasCall(craftVisM, "DirectWalkStandsFor")
            && RoslynRules.HasCall(craftM, "TryApproachPlan")
            && RoslynRules.HasCall(craftM, "CanReachVisibleStationWalkOnly")
            && RoslynRules.HasCall(smeltM, "AIBrain.CanUseApproachPlan")
            && RoslynRules.HasCall(smeltResolveM, "AIBrain.CanUseApproachPlan")
            && RoslynRules.HasCall(cookVisM, "AIBrain.CanUseApproachPlan")
            && RoslynRules.HasCall(cookVisM, "AICraft.DirectWalkStandsFor")
            && RoslynRules.HasCall(maintVisM, "AICraft.DirectWalkStandsFor")
            && RoslynRules.HasCall(cookM, "AICraft.TryApproachPlan")
            && RoslynRules.HasCall(placeGoM, "AIBrain.CanUseApproachPlan")
            && RoslynRules.HasCall(placeCoreM, "AIBrain.CanUseApproachPlan")
            && RoslynRules.HasCall(placeRealGoM, "AIBrain.CanUseApproachPlan")
            && RoslynRules.HasCall(planSlotM, "AIBrain.CanUseApproachPlan")
            && RoslynRules.HasCall(farmProbeM, "CanUseApproachPlan")
            && farmHbM.ToFullString().Contains("!probe.RoutePartial")
            && farmGoM.ToFullString().Contains("!plan.partial")
            && RoslynRules.HasCall(farmCanWalkM, "AIBrain.CanUseApproachPlan")
            && RoslynRules.HasCall(maintBuildM, "AIBrain.CanUseApproachPlan")
            && RoslynRules.HasCall(maintProbeM, "BuildStationOptions")
            && RoslynRules.HasCall(maintLoadM, "BuildStationOptions")
            && RoslynRules.HasCall(maintVisM, "AIBrain.CanUseApproachPlan")
            && RoslynRules.HasCall(basePrepAltM, "AIBrain.CanUseApproachPlan")
            && daRegM.ToFullString().Contains("CraftDestApproachOnHandback")
            && RoslynRules.HasCall(daHbM, "CraftScriptReleaseDefer")
            && RoslynRules.HasCall(daHbM, "AICraft.StandTilesFor")
            && RoslynRules.HasCall(daRelAltM, "AIDestApproachRules.RecordUnseenHandback");

        Check(pureOk && approachSceneOk && abAndWalkOnlyOk && farmSceneOk && planSlotOk && wiringOk,
            $"W5a-approach-route: pure={pureOk}, 5-probe scene={approachSceneOk}, A/B+walkOnly+multiStand={abAndWalkOnlyOk}, farmScene={farmSceneOk}, planSlot={planSlotOk}, AST={wiringOk}");
    }

    // Wiring checks for unified work-skill classification (craft/maint/farm) and mid-build failed work-skill cancellation in StepPreparation.
    static void MidBuildWorkSkillFailAndCraftSafetyNetWiringChecks()
    {
        var daTree = RoslynRules.Parse("AIBrain.DestApproach.cs");
        var daWorkM = RoslynRules.FindMethod(daTree, "IsDestApproachWorkSkill", "AIBrain");
        var daCraftM = RoslynRules.FindMethod(daTree, "IsCraftWorkSkill", "AIBrain");
        var daRunCraftM = RoslynRules.FindMethod(daTree, "IsRunningCraftWorkSkill", "AIBrain");

        var maintTree = RoslynRules.Parse("AIBrain.MaintenanceScript.cs");
        var maintWorkM = RoslynRules.FindMethod(maintTree, "IsMaintWorkSkill", "AIBrain");
        var maintRunM = RoslynRules.FindMethod(maintTree, "IsRunningMaintWorkSkill", "AIBrain");

        var farmTree = RoslynRules.Parse("AIBrain.FarmScript.cs");
        var farmWorkM = RoslynRules.FindMethod(farmTree, "IsFarmWorkSkill", "AIBrain");
        var farmProbeM = RoslynRules.FindMethod(farmTree, "FarmDestApproachProbe", "AIBrain");

        var prepTree = RoslynRules.Parse("AIBrain.Preparation.cs");
        var stepPrepM = RoslynRules.FindMethod(prepTree, "StepPreparation", "AIBrain");

        var csTree = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var csPickM = RoslynRules.FindMethod(csTree, "CraftScriptPick", "AIBrain");

        bool workSkillUnified = RoslynRules.HasCall(daWorkM, "IsCraftWorkSkill")
            && RoslynRules.HasCall(daWorkM, "IsMaintWorkSkill")
            && RoslynRules.HasCall(daWorkM, "IsFarmWorkSkill")
            && RoslynRules.HasCall(daRunCraftM, "IsCraftWorkSkill")
            && RoslynRules.HasCall(maintRunM, "IsMaintWorkSkill")
            && RoslynRules.HasCall(farmProbeM, "IsFarmWorkSkill")
            && daCraftM != null && maintWorkM != null && farmWorkM != null;

        string prepBody = stepPrepM.ToFullString();
        bool stepPrepCancelOk = RoslynRules.HasCall(stepPrepM, "IsDestApproachWorkSkill")
            && prepBody.Contains("job.Running.Status == SkillStatus.Failed")
            && prepBody.Contains("_retryAt = now");

        string csBody = csPickM.ToFullString();
        bool noCraftSafetyNet = !csBody.Contains("UnseenRetryRev");

        Check(workSkillUnified && stepPrepCancelOk && noCraftSafetyNet,
            $"W5a-prep-race-ast: unifiedWorkSkill(craft+maint+farm)={workSkillUnified}, stepPrepCancel={stepPrepCancelOk}, noCraftSafetyNet={noCraftSafetyNet}");
    }
}
