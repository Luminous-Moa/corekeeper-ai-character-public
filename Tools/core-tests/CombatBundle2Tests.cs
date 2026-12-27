// Permanent unit and SrcCut scene tests for safe combat, encirclement reposition, guard-help stop,
// sleep reflex end, through-wall melee tells, and unguarded ranged / non-combat dodge.
using System;
using System.Collections.Generic;
using Unity.Mathematics;

public static class CombatBundle2Tests
{
    static readonly CombatScriptParams P = CombatScriptParams.Default;

    struct TestFireReader : AICombatFire.IFireCellReader
    {
        public Func<int, int, bool> WallAt;
        public FireCell Read(int x, int y) => WallAt != null && WallAt(x, y) ? FireCell.Wall : FireCell.Clear;
    }

    static CombatGround MakeGround(float cx, float cy, Func<int, int, byte> cellAt, Func<int, int, bool> slowAt = null)
    {
        var g = new CombatGround(7);
        g.Build(cx, cy, 0f, cellAt, slowAt);
        return g;
    }

    public static void Run()
    {
        TestExitClosingHpGate();
        TestManyRepositionAndReset();
        TestPlanFlightRequireExit();
        TestDangerReopenAndSafeCombatClock();
        TestSafeCombatBodiesAndStuckCorner();
        TestThroughWallMeleeTell();
        TestGuardHelpStopWorstOfAll();
        TestSleepReflexPreserve();
        TestUnguardedRangedAndNonCombatDodge();
        TestImminentHitAndUnifiedDda();
    }

    // Exit-closing escapes only at <= 2 hits-to-down; >= 3 or unknown stays; overlap-fatal and one-hit-down are unchanged.
    static void TestExitClosingHpGate()
    {
        var f3 = new CombatEscapeFacts { Threats = 3, OthersIn = true, WorstHitsICanTake = 3, TargetHitsToKill = 4, SumHitsToKill = 12, ExitClosing = true };
        var fUnk = new CombatEscapeFacts { Threats = 3, OthersIn = true, WorstHitsICanTake = int.MaxValue, TargetHitsToKill = 4, SumHitsToKill = 12, ExitClosing = true };
        var f2 = new CombatEscapeFacts { Threats = 3, OthersIn = true, WorstHitsICanTake = 2, TargetHitsToKill = 4, SumHitsToKill = 12, ExitClosing = true };
        var fOv = new CombatEscapeFacts { Threats = 3, OthersIn = true, WorstHitsICanTake = 4, TargetHitsToKill = 4, SumHitsToKill = 12, OverlapFatal = true };
        var fOne = new CombatEscapeFacts { Threats = 3, OthersIn = true, WorstHitsICanTake = 1, TargetHitsToKill = 4, SumHitsToKill = 12 };

        var c3 = AICombatDecide.EscapeRule(f3, P);
        var cUnk = AICombatDecide.EscapeRule(fUnk, P);
        var c2 = AICombatDecide.EscapeRule(f2, P);
        var cOv = AICombatDecide.EscapeRule(fOv, P);
        var cOne = AICombatDecide.EscapeRule(fOne, P);

        Program.Check(!c3.Decided && !cUnk.Decided
            && c2.Decided && !c2.Fight && c2.Rule == "exit-closing"
            && cOv.Decided && !cOv.Fight && cOv.Rule == "overlap-fatal"
            && cOne.Decided && !cOne.Fight && cOne.Rule == "one-hit-down",
            $"exit-closing HP gate: h3={c3.Rule} hUnk={cUnk.Rule} h2={c2.Rule} ov={cOv.Rule} one={cOne.Rule}");
    }

    // Encirclement reposition moves along AwayDir without swinging, yields to dodge, clears on cap/noWay, and resets cleanly.
    static void TestManyRepositionAndReset()
    {
        var open = MakeGround(0f, 0f, (x, y) => CombatGround.Open);
        var boxed = MakeGround(0f, 0f, (x, y) => (Math.Abs(x) >= 1 || Math.Abs(y) >= 1) ? CombatGround.Tile : CombatGround.Open);
        var threats = new List<ManyThreat>
        {
            new ManyThreat { Id = 1, Name = "A", Kind = ManyKind.Melee, X = 1.2f, Y = 0f, Dist = 1.2f, Zone = 2f, AreaX = 1.2f, AreaY = 0f, AreaR = 2f, Chase = 3f, TargetsMe = true, MeleeQuiet = true, LineOpen = true },
            new ManyThreat { Id = 2, Name = "B", Kind = ManyKind.Melee, X = 0f, Y = 1.2f, Dist = 1.2f, Zone = 2f, AreaX = 0f, AreaY = 1.2f, AreaR = 2f, Chase = 3f, TargetsMe = true, MeleeQuiet = true, LineOpen = true },
        };
        var mem = new ManyMemory();
        mem.StartReposition(10f, P);
        bool activeAt10 = mem.IsRepositioning(10.5f);
        bool expiredAtCap = !mem.IsRepositioning(10f + P.ManyRepositionMaxSeconds + 0.01f);

        var oRepos = AICombatMany.Frame(new ManyFrameIn
        {
            Now = 10.2f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = threats, G = open,
            InMelee = true, HasMelee = true, Reposition = true,
        }, mem, P);
        bool movesAwayNoSwing = oRepos.Repositioning && !oRepos.MeleeStrikeOk && (oRepos.MoveX < -0.1f || oRepos.MoveY < -0.1f);

        // Dodge takes priority over reposition.
        var threatsHaz = new List<ManyThreat>(threats);
        var t0 = threatsHaz[0]; t0.Hazard = true; t0.HitIn = 0.2f; t0.HitInConfirmed = true; t0.PreferX = -1f; t0.PreferY = 0f; t0.Need = 1.5f; threatsHaz[0] = t0;
        var oDodge = AICombatMany.Frame(new ManyFrameIn
        {
            Now = 10.3f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = threatsHaz, G = open,
            InMelee = true, HasMelee = true, Reposition = true,
        }, mem, P);
        bool dodgeFirst = oDodge.Dodging && oDodge.Mode == ManyMode.Dodge && !oDodge.Repositioning;

        // No open way clears reposition and falls back to melee immediately.
        var oNoWay = AICombatMany.Frame(new ManyFrameIn
        {
            Now = 10.4f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = threats, G = boxed,
            InMelee = true, HasMelee = true, Reposition = true,
        }, mem, P);
        bool clearedNoWay = !oNoWay.Repositioning && !mem.IsRepositioning(10.4f) && oNoWay.Mode == ManyMode.Melee;

        // ManyMemory.Reset clears reposition, SafeCornered, SafeCorneredUntil, and target state for clean re-entry.
        mem.StartReposition(11f, P);
        mem.SafeCornered = true;
        mem.SafeCorneredUntil = 20f;
        mem.TargetId = 1;
        mem.Reset();
        bool resetClean = !mem.IsRepositioning(11f) && !mem.SafeCornered && mem.SafeCorneredUntil < 0f && mem.TargetId == -1 && mem.Foes.Count == 0;

        Program.Check(activeAt10 && expiredAtCap && movesAwayNoSwing && dodgeFirst && clearedNoWay && resetClean,
            $"many reposition: cap={activeAt10}/{expiredAtCap} away={movesAwayNoSwing} dodge={dodgeFirst} noWay={clearedNoWay} reset={resetClean}");
    }

    // PlanFlight(RequireExit=true) rejects dead-end pockets and accepts real exits; CannotFleeCount resets only on BeginFight.
    static void TestPlanFlightRequireExit()
    {
        var foes = new List<KeepAwayFoe> { new KeepAwayFoe(2f, 0f, 2.2f) };
        Func<int, int, bool> deadPocket = (x, y) => y == 0 && x >= -2 && x <= 0;
        var fiDead = new CombatFlightIn
        {
            Start = (0, 0), MeX = 0f, MeY = 0f, Foes = foes, Open = deadPocket,
            ChaserDist = 2f, ChaserZone = 2.2f, RequireExit = true,
        };
        var planDead = AICombatFlee.PlanFlight(fiDead, P);

        var fiLoose = fiDead; fiLoose.RequireExit = false;
        var planLoose = AICombatFlee.PlanFlight(fiLoose, P);

        Func<int, int, bool> openHall = (x, y) => y == 0 && x >= -10 && x <= 0;
        var fiOpen = new CombatFlightIn
        {
            Start = (0, 0), MeX = 0f, MeY = 0f, Foes = foes, Open = openHall,
            ChaserDist = 2f, ChaserZone = 2.2f, RequireExit = true,
        };
        var planOpen = AICombatFlee.PlanFlight(fiOpen, P);

        var st = new CombatScriptState(1);
        st.BeginFight(1, 0f);
        st.CannotFleeCount = 2;
        st.EscapeEnd(5f, "escaped");
        bool keptAfterEscape = st.CannotFleeCount == 2;
        st.BeginFight(2, 10f);
        bool resetOnNewFight = st.CannotFleeCount == 0;

        Program.Check(!planDead.Ok && planLoose.Ok && planOpen.Ok && keptAfterEscape && resetOnNewFight,
            $"RequireExit: dead={planDead.Ok} loose={planLoose.Ok} open={planOpen.Ok} kept={keptAfterEscape} reset={resetOnNewFight}");
    }

    // DangerReopened leaves before 10s, one-swing-left keeps fighting, Stuck excludes SafeCombat,
    // and restarting the progress clock on SafeCombat release prevents immediate Stuck after a 15s latch.
    static void TestDangerReopenAndSafeCombatClock()
    {
        var st = new CombatScriptState(7);
        st.BeginFight(1, 0f);
        st.TakeOver(0f);
        st.HitsICanTakeNow = 2;
        st.LatchCannotFlee("no way", 10f, P, 0f, 0f);

        bool safeOn = st.IsSafeCombat(10.5f, P);
        st.WasSafeCombat = true;
        st.CannotFleeUntil = 40f;
        bool notStuckAt30 = st.IsSafeCombat(30f, P) && !st.Stuck(30f, P);

        // When SafeCombat ends at t=40.1 (after 15s+ without progress), restarting the progress clock ahead of Stuck prevents false stuck.
        st.ClearCannotFlee();
        bool safeNowOff = !st.IsSafeCombat(40.1f, P);
        if (st.WasSafeCombat && safeNowOff) st.RestartProgressClock(40.1f);
        st.WasSafeCombat = false;
        bool noImmediateStuckAfterSafeEnd = !st.Stuck(40.1f, P);
        bool stuckAfterFreshWindow = st.Stuck(40.1f + P.StuckReleaseSeconds + 0.1f, P);

        // Danger reopen cadence: 1s -> 2s -> 4s; 2-tile move resets tries with 1s gap.
        st.LatchCannotFlee("no way", 10f, P, 0f, 0f);
        bool p0 = !st.CanProbeDangerFleeReopen(0f, 0f, 10.5f, P);
        bool p1 = st.CanProbeDangerFleeReopen(0f, 0f, 11.05f, P);
        st.NoteDangerFleeProbe(0f, 0f, 11.05f, P);
        st.CannotFleeRetryTries++;
        bool p2Wait = !st.CanProbeDangerFleeReopen(0f, 0f, 12.2f, P);
        bool p2Go = st.CanProbeDangerFleeReopen(0f, 0f, 13.1f, P);
        st.NoteDangerFleeProbe(0f, 0f, 13.1f, P);
        st.CannotFleeRetryTries++;
        bool pMoveReset = st.CanProbeDangerFleeReopen(2.5f, 0f, 14.2f, P);
        st.NoteDangerFleeProbe(2.5f, 0f, 14.2f, P);
        bool triesReset = st.CannotFleeRetryTries == 0;

        var escReopen = AICombatDecide.EscapeRule(new CombatEscapeFacts
        {
            Threats = 1, TargetHitsToKill = 4, SumHitsToKill = 4, WorstHitsICanTake = 2,
            HasEngageClock = true, EngageElapsed = 2f, DangerReopened = true,
        }, P);
        var escNormal = AICombatDecide.EscapeRule(new CombatEscapeFacts
        {
            Threats = 1, TargetHitsToKill = 4, SumHitsToKill = 4, WorstHitsICanTake = 2,
            HasEngageClock = true, EngageElapsed = 2f, DangerReopened = false,
        }, P);
        var escFinish = AICombatDecide.EscapeRule(new CombatEscapeFacts
        {
            Threats = 1, TargetHitsToKill = 1, SumHitsToKill = 1, WorstHitsICanTake = 2,
            HasEngageClock = true, EngageElapsed = 2f, DangerReopened = true,
        }, P);

        Program.Check(safeOn && notStuckAt30 && safeNowOff && noImmediateStuckAfterSafeEnd && stuckAfterFreshWindow
            && p0 && p1 && p2Wait && p2Go && pMoveReset && triesReset
            && escReopen.Decided && !escReopen.Fight && escReopen.Rule == "cannot-flee-reopened"
            && !escNormal.Decided
            && escFinish.Decided && escFinish.Fight && escFinish.Rule == "one-swing-left",
            $"reopen/stuck: safe={safeOn}/{notStuckAt30}/{noImmediateStuckAfterSafeEnd}/{stuckAfterFreshWindow} probe={p0}/{p1}/{p2Wait}/{p2Go}/{pMoveReset}/{triesReset} esc={escReopen.Rule}/{escNormal.Rule}/{escFinish.Rule}");
    }

    // All combat bodies honor SafeRetreat and corner fallback; physical movement failure holds SafeCornered against 1-frame release.
    static void TestSafeCombatBodiesAndStuckCorner()
    {
        var open = MakeGround(0f, 0f, (x, y) => CombatGround.Open);
        var boxed = MakeGround(0f, 0f, (x, y) => (Math.Abs(x) >= 1 || Math.Abs(y) >= 1) ? CombatGround.Tile : CombatGround.Open);

        // 1) Many melee: SafeRetreat suppresses MeleeRelaxed, retreats when open, latches SafeCornered when boxed without flicker.
        var mMem = new ManyMemory();
        var mThreats = new List<ManyThreat>
        {
            new ManyThreat { Id = 1, Name = "A", Kind = ManyKind.Melee, X = 1.8f, Y = 0f, Dist = 1.8f, Zone = 2f, AreaX = 1.8f, AreaY = 0f, AreaR = 2f, Chase = 3f, TargetsMe = true, MeleeQuiet = false, LineOpen = true },
            new ManyThreat { Id = 2, Name = "B", Kind = ManyKind.Melee, X = 0f, Y = 1.8f, Dist = 1.8f, Zone = 2f, AreaX = 0f, AreaY = 1.8f, AreaR = 2f, Chase = 3f, TargetsMe = true, MeleeQuiet = true, LineOpen = true },
        };
        var moOpen = AICombatMany.Frame(new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = mThreats, G = open, InMelee = true, HasMelee = true, SafeRetreat = true }, mMem, P);
        bool manyRetreats = moOpen.Repositioning && !moOpen.MeleeRelaxed && !moOpen.MeleeStrikeOk;
        var moBox1 = AICombatMany.Frame(new ManyFrameIn { Now = 2f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = mThreats, G = boxed, InMelee = true, HasMelee = true, SafeRetreat = true }, mMem, P);
        bool boxedLatched = mMem.SafeCornered && !moBox1.Repositioning;
        var narrow = MakeGround(0f, 0f, (x, y) => (x < -1 || x > 0 || y != 0) ? CombatGround.Tile : CombatGround.Open);
        var moBox2 = AICombatMany.Frame(new ManyFrameIn { Now = 2.1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = mThreats, G = narrow, InMelee = true, HasMelee = true, SafeRetreat = true }, mMem, P);
        bool noFlicker = mMem.SafeCornered && !moBox2.Repositioning;
        var moReopen = AICombatMany.Frame(new ManyFrameIn { Now = 2.2f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = mThreats, G = open, InMelee = true, HasMelee = true, SafeRetreat = true }, mMem, P);
        bool reopened = !mMem.SafeCornered && moReopen.Repositioning;

        // Physical m.Stuck on open map enters SafeCornered and does NOT release on the next frame at the same spot.
        var stuckMem = new ManyMemory { LastMoved = true, WalkSince = 1.0f, WalkFromX = 0f, WalkFromY = 0f };
        var moStuckEnter = AICombatMany.Frame(new ManyFrameIn { Now = 1.0f + P.ManyStuckSeconds + 0.05f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = mThreats, G = open, InMelee = true, HasMelee = true, SafeRetreat = true }, stuckMem, P);
        bool stuckLatched = stuckMem.SafeCornered && !moStuckEnter.Repositioning;
        var moStuckNext = AICombatMany.Frame(new ManyFrameIn { Now = 1.0f + P.ManyStuckSeconds + 0.15f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = mThreats, G = open, InMelee = true, HasMelee = true, SafeRetreat = true }, stuckMem, P);
        bool stuckHeldNextFrame = stuckMem.SafeCornered && !moStuckNext.Repositioning;
        var moStuckAfterWait = AICombatMany.Frame(new ManyFrameIn { Now = 1.0f + 3f * P.ManyStuckSeconds + 0.2f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = mThreats, G = open, InMelee = true, HasMelee = true, SafeRetreat = true }, stuckMem, P);
        bool stuckReleasedAfterWait = !stuckMem.SafeCornered && moStuckAfterWait.Repositioning;

        // Moving >= ManyStuckTiles also releases stuck SafeCornered early.
        var stuckMem2 = new ManyMemory { LastMoved = true, WalkSince = 1.0f, WalkFromX = 0f, WalkFromY = 0f };
        AICombatMany.Frame(new ManyFrameIn { Now = 1.0f + P.ManyStuckSeconds + 0.05f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = mThreats, G = open, InMelee = true, HasMelee = true, SafeRetreat = true }, stuckMem2, P);
        var moStuckMoved = AICombatMany.Frame(new ManyFrameIn { Now = 1.0f + P.ManyStuckSeconds + 0.15f, MeX = 0.5f, MeY = 0f, WalkEff = P.Walk, T = mThreats, G = open, InMelee = true, HasMelee = true, SafeRetreat = true }, stuckMem2, P);
        bool stuckReleasedOnMove = !stuckMem2.SafeCornered && moStuckMoved.Repositioning;

        // 2) Many ranged: StandFast retreats when open; boxed transitions to Cornered/ToMelee.
        var mrMem = new ManyMemory();
        var mrThreats = new List<ManyThreat>
        {
            new ManyThreat { Id = 1, Name = "Fast", Kind = ManyKind.Melee, X = 1.1f, Y = 0f, Dist = 1.1f, Zone = 2f, Band = 4f, AreaX = 1.1f, AreaY = 0f, AreaR = 2f, Chase = 8f, TargetsMe = true, LineOpen = true, ShotGateOk = true },
            new ManyThreat { Id = 2, Name = "F2", Kind = ManyKind.Melee, X = 0f, Y = 1.1f, Dist = 1.1f, Zone = 2f, Band = 4f, AreaX = 0f, AreaY = 1.1f, AreaR = 2f, Chase = 8f, TargetsMe = true, LineOpen = true, ShotGateOk = true },
        };
        var mroOpen = AICombatMany.Frame(new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = mrThreats, G = open, InMelee = false, HasMelee = true, SafeRetreat = true }, mrMem, P);
        bool manyRangedRetreats = mroOpen.Mode == ManyMode.StandFast && (mroOpen.MoveX * mroOpen.MoveX + mroOpen.MoveY * mroOpen.MoveY > 0.1f);
        AICombatMany.Frame(new ManyFrameIn { Now = 2f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = mrThreats, G = boxed, InMelee = false, HasMelee = true, SafeRetreat = true }, mrMem, P);
        var mroBox2 = AICombatMany.Frame(new ManyFrameIn { Now = 2f + P.ManyCornerSeconds + 0.1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = mrThreats, G = boxed, InMelee = false, HasMelee = true, SafeRetreat = true }, mrMem, P);
        bool manyRangedCornerToMelee = mroBox2.Mode == ManyMode.Cornered && mroBox2.ToMelee;

        // 3) 1v1 Melee: SafeRetreat suppresses Approach when open, falls back to Approach when boxed.
        var bMem = new CombatBodyMemory();
        var foeRead = new CombatFoeRead { SinceTellEnd = -1f, CooldownLeft = 2f, Anticipation = 0.5f, CooldownMin = 1f, Range = 1.5f, Dist = 2.0f, HitMeAgo = -1f };
        var boOpen = AICombatBody.Step(new CombatBodyIn { Now = 1f, MeX = 0f, MeY = 0f, HasTarget = true, FoeX = 2f, FoeY = 0f, Foe = foeRead, Zone = 2.2f, TargetsMe = true, SwingLen = 0.4f, HandReady = true, Ground = open, SafeRetreat = true }, bMem, P);
        bool bodyRetreats = boOpen.State == CombatBodyState.Bait && !boOpen.Primary && boOpen.MoveX < -0.5f;
        var boBox = AICombatBody.Step(new CombatBodyIn { Now = 1.1f, MeX = 0f, MeY = 0f, HasTarget = true, FoeX = 2f, FoeY = 0f, Foe = foeRead, Zone = 2.2f, TargetsMe = true, SwingLen = 0.4f, HandReady = true, Ground = boxed, SafeRetreat = true }, bMem, P);
        bool bodyBoxFallback = boBox.State == CombatBodyState.Approach && boBox.MoveX > 0.5f;

        // 4) 1v1 Commit: SafeRetreat suppresses KeepMax walk-in and Close approach in window.
        var cMem = new CommitBodyMemory();
        var cp = CommitProfile.Brute;
        var cvReadyFar = new ChargeView { phase = ChargePhase.Ready, cooldownLeft = 2f };
        var coFar = AICombatCommit.Step(new CommitBodyIn { Now = 1f, Me = new V2(0f, 0f), HasTarget = true, Foe = new V2(6f, 0f), View = cvReadyFar, Ground = open, HandReady = true, Mode = CommitMode.Rest, SafeRetreat = true }, cMem, cp);
        bool commitNoKeepWalkIn = coFar.MoveX <= 1e-4f && coFar.MoveY <= 1e-4f;
        var cvVuln = new ChargeView { phase = ChargePhase.Vulnerable, vulnLeft = 3f, capOff = true };
        var coWinOut = AICombatCommit.Step(new CommitBodyIn { Now = 1.1f, Me = new V2(0f, 0f), HasTarget = true, Foe = new V2(2.5f, 0f), View = cvVuln, CapOff = true, Ground = open, HandReady = true, Mode = CommitMode.Rest, SafeRetreat = true }, cMem, cp);
        bool commitNoClose = coWinOut.State != CommitBodyState.Close && coWinOut.MoveX <= 1e-4f;

        // 5) 1v1 Jump: SafeRetreat suppresses Approach and keeps away when open.
        var jMem = new CombatJumpMemory();
        var jp = JumpProfile.Red;
        var joOpen = AICombatJump.Step(new CombatJumpIn { Now = 1f, Me = new V2(0f, 0f), Foe = new V2(2.5f, 0f), HasTarget = true, Phase = CombatJumpPhase.Ready, Walk = P.Walk, Ground = open, HandReady = true, SafeRetreat = true }, jMem, jp);
        bool jumpKeepAway = joOpen.State == CombatJumpState.KeepAway && joOpen.MoveX < -0.5f && !joOpen.Primary;

        Program.Check(manyRetreats && boxedLatched && noFlicker && reopened
            && stuckLatched && stuckHeldNextFrame && stuckReleasedAfterWait && stuckReleasedOnMove
            && manyRangedRetreats && manyRangedCornerToMelee
            && bodyRetreats && bodyBoxFallback
            && commitNoKeepWalkIn && commitNoClose
            && jumpKeepAway,
            $"safe combat bodies: manyM={manyRetreats}/{boxedLatched}/{noFlicker}/{reopened} stuck={stuckLatched}/{stuckHeldNextFrame}/{stuckReleasedAfterWait}/{stuckReleasedOnMove} manyR={manyRangedRetreats}/{manyRangedCornerToMelee} body={bodyRetreats}/{bodyBoxFallback} commit={commitNoKeepWalkIn}/{commitNoClose} jump={jumpKeepAway}");
    }

    // Through-wall melee Phase 1/2 triggers non-combat sidestep with blocked=true; Phase 0 does not.
    static void TestThroughWallMeleeTell()
    {
        GuardApproachScene.AIBrain.ResetAll();
        var w = new GuardApproachScene.Unity.Entities.World();
        var me = new GuardApproachScene.Unity.Entities.Entity { Index = 1, Version = 1 };
        var s = GuardApproachScene.AICombatSense.Cur;
        s.Me = float3.zero;
        s.Ground.Build(0f, 0f, 1f, (x, y) => CombatGround.Open);

        var fMelee2 = new GuardApproachScene.AICombatSense.Foe
        {
            E = new GuardApproachScene.Unity.Entities.Entity { Index = 21, Version = 1 },
            Name = "Brute", Pos = new float3(1.2f, 0f, 0f), Dist = 1.2f, Zone = 2.6f, Hp = 100,
            Blocked = true, Phase = 2,
        };
        s.Foes.Add(fMelee2);
        bool stepP2 = GuardApproachScene.AIBrain.RealTellSidestep(w, me, s, 1f, out float2 mv2, out int id2, out _, out bool blk2);

        s.Foes.Clear();
        fMelee2.Phase = 0;
        s.Foes.Add(fMelee2);
        bool stepP0 = GuardApproachScene.AIBrain.RealTellSidestep(w, me, s, 1f, out _, out _, out _, out _);

        Program.Check(stepP2 && blk2 && id2 == 21 && mv2.x < -0.5f && !stepP0,
            $"through-wall melee tell: p2={stepP2}(blk={blk2},dx={mv2.x:F2}) p0={stepP0}");
    }

    // GuardOnlyStep evaluates worst hits-to-down across all active help foes including burn damage.
    static void TestGuardHelpStopWorstOfAll()
    {
        GuardApproachScene.AIBrain.ResetAll();
        var w = new GuardApproachScene.Unity.Entities.World();
        var me = new GuardApproachScene.Unity.Entities.Entity { Index = 1, Version = 1 };
        var st = new CombatScriptState(1);
        st.BeginFight(1, 0f);
        st.TakeOver(0f);
        st.MeleeSlot = 0;
        var eWeak = new GuardApproachScene.Unity.Entities.Entity { Index = 10, Version = 1 };
        var eStrong = new GuardApproachScene.Unity.Entities.Entity { Index = 11, Version = 1 };
        GuardApproachScene.AIBrain.JoinGuard(st, GuardApproachScene.AIBrain.EntityKey(eWeak));
        st.GuardFoes.Add(GuardApproachScene.AIBrain.EntityKey(eStrong));
        st.EngageStartedAt = 0f;

        var s = GuardApproachScene.AICombatSense.Cur;
        s.Hp = 100;
        var fWeak = new GuardApproachScene.AICombatSense.Foe { E = eWeak, Name = "WeakMob", Pos = new float3(2f, 0f, 0f), Dist = 2f, Hp = 50 };
        var fStrong = new GuardApproachScene.AICombatSense.Foe { E = eStrong, Name = "StrongMob", Pos = new float3(3f, 0f, 0f), Dist = 3f, Hp = 200 };
        s.Foes.Add(fWeak); s.By[eWeak] = fWeak;
        s.Foes.Add(fStrong); s.By[eStrong] = fStrong;

        // Weak mob hits for 20 (5 hits to down); strong mob hits for 80 + 30 burn = 110 (1 hit to down).
        GuardApproachScene.AICombatRules.FactsFn = e => e.Index == 10
            ? new GuardApproachScene.CombatFactsStub { Ok = true, HitsICanTake = 5, Taken = new GuardApproachScene.CombatTakenStub { OneHit = 20, Dot = 0 } }
            : new GuardApproachScene.CombatFactsStub { Ok = true, HitsICanTake = 1, Taken = new GuardApproachScene.CombatTakenStub { OneHit = 110, Dot = 30 } };

        var sk = new GuardApproachScene.CombatScriptSkill(st);
        var target = fWeak;
        bool stopped = sk.RunGuardOnlyStep(w, me, s, ref target, 2f, out _);
        bool logOk = GuardApproachScene.AIPlayerSpikeMod.Logs.Exists(l => l.Contains("COMBAT-SCRIPT guard-stop") && l.Contains("worst=e11") && l.Contains("hitsICanTake=1") && l.Contains("help=2"));

        Program.Check(stopped && !st.GuardOnly && GuardApproachScene.AIBrain.CombatScriptRecoveryWait && logOk,
            $"worst guard-help stop: stopped={stopped} guardOnly={st.GuardOnly} recWait={GuardApproachScene.AIBrain.CombatScriptRecoveryWait} logOk={logOk}");
    }

    // DirectStepRules.ShouldPreserveOnReflexYield drops sleep preservation once SawSleep is true.
    static void TestSleepReflexPreserve()
    {
        bool keepBeforeSleep = DirectStepRules.ShouldPreserveOnReflexYield(GoalKind.Sleep, reflexYield: true, useInputSent: false, sawSleep: false);
        bool dropAfterSleep = !DirectStepRules.ShouldPreserveOnReflexYield(GoalKind.Sleep, reflexYield: true, useInputSent: false, sawSleep: true);
        bool dropAfterUse = !DirectStepRules.ShouldPreserveOnReflexYield(GoalKind.Use, reflexYield: true, useInputSent: true, sawSleep: false);
        bool dropNonReflex = !DirectStepRules.ShouldPreserveOnReflexYield(GoalKind.Sleep, reflexYield: false, useInputSent: false, sawSleep: false);
        bool sleepSucceeded = DirectStepRules.ClassifySleep(sawSleep: true, failed: false) == DirectEndKind.Succeeded;

        Program.Check(keepBeforeSleep && dropAfterSleep && dropAfterUse && dropNonReflex && sleepSucceeded,
            $"SawSleep reflex yield: keep={keepBeforeSleep} dropSleep={dropAfterSleep} dropUse={dropAfterUse} nonRef={dropNonReflex} succ={sleepSucceeded}");
    }

    // Unguarded ranged hazard, direction-by-direction projectile+tell damage comparison, 2-shooter cover,
    // follow priority, eating + damage-floor / projectile / boss pass-by priority, and ranged-clear cap / replan cadence.
    static void TestUnguardedRangedAndNonCombatDodge()
    {
        // 1) IsUnguardedRangedHazard and GuardRule.
        bool healthyNotHaz = !AIHazardStep.IsUnguardedRangedHazard(true, true, false, false, false, true, false, canGuardHelp: true, 10f, false, 15f, P);
        bool unguardedHaz = AIHazardStep.IsUnguardedRangedHazard(true, true, false, false, false, true, false, canGuardHelp: false, 10f, false, 15f, P);
        bool blockedNotHaz = !AIHazardStep.IsUnguardedRangedHazard(true, true, false, false, false, true, false, canGuardHelp: false, 10f, true, 15f, P);
        var recBlocked = AICombatDecide.GuardRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 3, MaxHpHitsICanTake = 5, HpRatio = 0.6f, OnlyOthers = true, RecoveryWait = true }, P);
        bool recDeny = !recBlocked.Fight;

        // 2) PickNonCombatDodge: simultaneous clear picks moving direction that exits tell while keeping clear of shot.
        var open = MakeGround(0f, 0f, (x, y) => CombatGround.Open);
        var projs = new List<LiveProjectile>
        {
            new LiveProjectile { Id = 1, OwnerId = 50, X = 6f, Y = 1.35f, DirX = -1f, DirY = 0f, Speed = 10f, SpeedRead = true, Radius = 0.5f },
        };
        int side = 0;
        bool hasProj = AICombatRange.EvaluateLiveProjectiles(new V2(0f, 0f), 0.3f, P.Walk, 0f, open, projs, ref side, out var liveHold);
        var tells = new List<AIHazardStep.NonCombatTellThreat>
        {
            new AIHazardStep.NonCombatTellThreat { EntityId = 60, X = 1.0f, Y = 0f, Radius = 2.2f, Pad = 0.5f, Left = 0.4f, Hit = 80 },
        };
        var bothOut = AIHazardStep.PickNonCombatDodge(0f, 0f, 0.3f, P.Walk, open, projs, liveHold, hasProj, _ => 40, tells, P);
        bool simultaneousCleared = hasProj && liveHold.Hold && !bothOut.Hold && (bothOut.MoveX * bothOut.MoveX + bothOut.MoveY * bothOut.MoveY > 0.1f)
            && AICombatRange.LiveKeepsClear(new V2(0f, 0f), new V2(bothOut.MoveX, bothOut.MoveY), P.Walk, 0.3f, projs);

        // Direction-by-direction damage sum when no simultaneous clear exists (only north is open; north exits south tell but crosses y=1.35 shot; stand holds clear of shot).
        var northOnly = MakeGround(0f, 0f, (x, y) => (x == 0 && y >= 0 && y <= 4) ? CombatGround.Open : CombatGround.Tile);
        var southTellBig = new List<AIHazardStep.NonCombatTellThreat>
        {
            new AIHazardStep.NonCombatTellThreat { EntityId = 60, X = 0f, Y = -1.0f, Radius = 2.2f, Pad = 0.5f, Left = 0.4f, Hit = 120 },
        };
        var southTellSmall = new List<AIHazardStep.NonCombatTellThreat>
        {
            new AIHazardStep.NonCombatTellThreat { EntityId = 60, X = 0f, Y = -1.0f, Radius = 2.2f, Pad = 0.5f, Left = 0.4f, Hit = 30 },
        };
        var dmgTellWins = AIHazardStep.PickNonCombatDodge(0f, 0f, 0.3f, P.Walk, northOnly, projs, liveHold, true, _ => 30, southTellBig, P);
        var dmgShotWins = AIHazardStep.PickNonCombatDodge(0f, 0f, 0.3f, P.Walk, northOnly, projs, liveHold, true, _ => 120, southTellSmall, P);
        var dmgUnknownShotWins = AIHazardStep.PickNonCombatDodge(0f, 0f, 0.3f, P.Walk, northOnly, projs, liveHold, true, _ => 0, southTellBig, P);

        // Two projectiles on north (50 + 50 = 100) outweigh an 80-damage tell.
        var twoProjs = new List<LiveProjectile>
        {
            new LiveProjectile { Id = 1, OwnerId = 50, X = 6f, Y = 1.35f, DirX = -1f, DirY = 0f, Speed = 10f, SpeedRead = true, Radius = 0.5f },
            new LiveProjectile { Id = 2, OwnerId = 51, X = 7f, Y = 1.35f, DirX = -1f, DirY = 0f, Speed = 10f, SpeedRead = true, Radius = 0.5f },
        };
        int side2 = 0;
        AICombatRange.EvaluateLiveProjectiles(new V2(0f, 0f), 0.3f, P.Walk, 0f, northOnly, twoProjs, ref side2, out var liveHold2);
        var twoShotOut = AIHazardStep.PickNonCombatDodge(0f, 0f, 0.3f, P.Walk, northOnly, twoProjs, liveHold2, true, _ => 50,
            new List<AIHazardStep.NonCombatTellThreat> { new AIHazardStep.NonCombatTellThreat { EntityId = 60, X = 0f, Y = -1.0f, Radius = 2.2f, Pad = 0.5f, Left = 0.4f, Hit = 80 } }, P);

        // Short remaining tell time (0.02s): moving north cannot exit tell in time, so standing avoids taking both tell + shot.
        var shortTellOut = AIHazardStep.PickNonCombatDodge(0f, 0f, 0.3f, P.Walk, northOnly, projs, liveHold, true, _ => 30,
            new List<AIHazardStep.NonCombatTellThreat> { new AIHazardStep.NonCombatTellThreat { EntityId = 60, X = 0f, Y = -1.0f, Radius = 2.2f, Pad = 0.5f, Left = 0.02f, Hit = 120 } }, P);

        bool dmgCompareOk = dmgTellWins.Kind == AIHazardStep.NonCombatDodgeKind.Tell && !dmgTellWins.Hold && dmgTellWins.MoveY > 0.9f
            && dmgShotWins.Kind == AIHazardStep.NonCombatDodgeKind.Projectile && dmgShotWins.Hold
            && dmgUnknownShotWins.Kind == AIHazardStep.NonCombatDodgeKind.Projectile && dmgUnknownShotWins.Hold
            && twoShotOut.Kind == AIHazardStep.NonCombatDodgeKind.Projectile && twoShotOut.Hold
            && shortTellOut.Kind == AIHazardStep.NonCombatDodgeKind.Projectile && shortTellOut.Hold;

        // 3) PickRangedCoverStep: single shooter picks unique cover (0,1); two shooters (second blocked at origin) avoids stepping into second line.
        var coverGround = MakeGround(0f, 0f, (x, y) => (x == 1 && y == 1) ? CombatGround.Tile : CombatGround.Open);
        var fireReader = new TestFireReader { WallAt = (x, y) => x == 1 && y == 1 };
        var scratch = new AIHazardStep.RangedCoverScratch();
        var foes = new List<AIHazardStep.UnguardedRangedFoe>
        {
            new AIHazardStep.UnguardedRangedFoe { EntityId = 70, Name = "Shaman", X = 6f, Y = 1f, Dist = 6.1f, RangeMax = 15f, Zone = 1.5f },
        };
        bool foundCover = AIHazardStep.PickRangedCoverStep(0, 0, coverGround, foes, ref fireReader, scratch, P, out int cx, out int cy);
        bool coverTileRight = foundCover && cx == 0 && cy == 1;

        Func<int, int, bool> twoWall = (x, y) => (x == 1 && y == 1) || (x == 1 && y == -1) || (x == -1 && y == 0);
        var twoCoverGround = MakeGround(0f, 0f, (x, y) => twoWall(x, y) ? CombatGround.Tile : CombatGround.Open);
        var twoReader = new TestFireReader { WallAt = twoWall };
        var twoFoes = new List<AIHazardStep.UnguardedRangedFoe>
        {
            new AIHazardStep.UnguardedRangedFoe { EntityId = 70, Name = "EastShaman", X = 6f, Y = 0f, Dist = 6f, RangeMax = 15f, Zone = 1.5f },
            new AIHazardStep.UnguardedRangedFoe { EntityId = 71, Name = "WestShaman", X = -6f, Y = 1f, Dist = 6.1f, RangeMax = 15f, Zone = 1.5f },
        };
        bool foundTwoCover = AIHazardStep.PickRangedCoverStep(0, 0, twoCoverGround, twoFoes, ref twoReader, scratch, P, out int cx2, out int cy2);
        bool twoCoverAvoidsPingPong = foundTwoCover && cx2 == 0 && cy2 == -1;

        // 4) AIMoveRun: FollowTargetRangedHazard precedes FollowSafetyRules.CheckTargetDanger.
        var hotMem = new AIWayMemory();
        hotMem.NoteDown(10f, 10f, 10f, FightSpotParams.Default);
        var mState = new MoveRunState(999) { Way = hotMem };
        var mf = new MoveRunFacts
        {
            Step = GoalKind.Follow, Now = 11f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100,
            Way = hotMem,
            HostKnown = true, HostAlive = true, HostVisible = true, HostX = 10f, HostY = 10f,
            FollowTargetRangedHazard = true, FollowTargetRangedWhy = "돕지 않는 원거리 적 Shaman 사선 안",
        };
        var mRows = new List<MoveRow>
        {
            new MoveRunRow { Key = "wait", ExKey = "wait", Kind = "wait" },
            new MoveRunRow { Key = "follow:host", ExKey = "follow:host", Kind = "follow", FollowHost = true },
        };
        var mPick = mState.Decide(mRows, mf, MoveRunParams.Default);
        bool moveWaitOk = mPick.Rule == "M-따라가기위험대기" && !mPick.FollowDangerWait && !mPick.Replan;

        // 5) CombatGuardScene NonCombatHazardTick: EatSkill blocks ranged-clear, allows damage-floor step-off and projectile dodge;
        // running projectile dodge yields to boss pass-by.
        CombatGuardScene.AIBrain.Reset();
        var gw = new CombatGuardScene.World();
        var gp = new CombatGuardScene.Entity { Index = 1, Version = 1 };
        CombatGuardScene.AIBody.Current = new CombatGuardScene.EatSkill { Status = CombatGuardScene.SkillStatus.Running };
        CombatGuardScene.AIBrain.NextRangedHazards.Add(new AIHazardStep.UnguardedRangedFoe { EntityId = 70, Name = "Shaman", Dist = 8f, RangeMax = 15f });
        bool eatBlocksRangedClear = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f)
            && CombatGuardScene.AIBody.Current is CombatGuardScene.EatSkill;

        // Damage-floor step-off still interrupts EatSkill when hurt on a damage floor.
        CombatGuardScene.AIBrain.NextRangedHazards.Clear();
        CombatGuardScene.AIVitals.LastHurtAt = 10.05f;
        CombatGuardScene.AITileReader.LayersFn = (x, y) => new[] { new CombatGuardScene.TileCD { tileType = CombatGuardScene.TileType.groundSlime, tileset = 6 } };
        bool eatAllowsDamageFloor = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10.05f)
            && CombatGuardScene.AIBody.Current is CombatGuardScene.HazardStepSkill hsFloor
            && !hsFloor.IsRangedClearMode && !hsFloor.IsProjDodgeMode && !hsFloor.IsPassByMode;
        CombatGuardScene.AITileReader.LayersFn = null;
        CombatGuardScene.AIVitals.LastHurtAt = -999f;

        CombatGuardScene.AIBody.Current = new CombatGuardScene.EatSkill { Status = CombatGuardScene.SkillStatus.Running };
        CombatGuardScene.AIBrain.ImmediateDodgeFn = () => new AIHazardStep.NonCombatDodgeOut { Kind = AIHazardStep.NonCombatDodgeKind.Projectile, MoveX = 0f, MoveY = 1f, ProjCount = 1 };
        bool projInterruptsEat = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10.1f)
            && CombatGuardScene.AIBody.Current is CombatGuardScene.HazardStepSkill hsProj && hsProj.IsProjDodgeMode;

        // Running projectile dodge yields when a non-target boss passes by.
        CombatGuardScene.AICombatBossRead.NextPassByDodge = true;
        CombatGuardScene.AICombatBossRead.NextPassByName = "Ghorm";
        bool projYieldsToBossPass = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10.2f)
            && CombatGuardScene.AIBody.Current is CombatGuardScene.HazardStepSkill hsPass && hsPass.IsPassByMode;
        CombatGuardScene.AICombatBossRead.NextPassByDodge = false;

        // 6) HazardSkillScene: blocked timeout (0.8s), 6s cap enforced during continuous immediate dodge, alts=1 on immediate dodge,
        // and no per-frame BFS/AITileReader replan when cover is not found.
        HazardSkillScene.Scene.Reset();
        var hw = new HazardSkillScene.World();
        var hp = new HazardSkillScene.Entity { Index = 1 };
        HazardSkillScene.AICombatSense.Next.Me = float3.zero;
        HazardSkillScene.AIBrain.NextRangedHazards.Add(new AIHazardStep.UnguardedRangedFoe { EntityId = 70, Name = "Shaman", X = 6f, Y = 0f, Dist = 6f, RangeMax = 15f, Zone = 1.5f });
        var rcSkill = HazardSkillScene.HazardStepSkill.ForRangedClear("Shaman");
        rcSkill.Start(hw, hp, 20f);
        rcSkill.Tick(hw, hp, 20.0f);
        rcSkill.Tick(hw, hp, 20.05f);
        rcSkill.Tick(hw, hp, 20.10f);
        rcSkill.Tick(hw, hp, 20.15f);
        bool noPerFrameReplan = HazardSkillScene.AITileReader.NewCalls == 1;
        rcSkill.Tick(hw, hp, 20.55f);
        bool replanAfterInterval = HazardSkillScene.AITileReader.NewCalls == 2;
        bool stillRunningAt055 = rcSkill.Status == HazardSkillScene.SkillStatus.Running;
        rcSkill.Tick(hw, hp, 20.85f);
        bool blockedAt085 = rcSkill.Status == HazardSkillScene.SkillStatus.Done
            && Math.Abs(HazardSkillScene.AIBrain.LastRangedClearRetryAt - (20.85f + AIHazardStep.RangedClearBoxedRetrySeconds)) < 1e-3f
            && HazardSkillScene.AIPlayerSpikeMod.Logs.Exists(l => l.Contains("HAZARD-STEP ranged-clear done why=blocked"));

        // Continuous immediate dodge during ranged-clear uses alts=1 and still finishes at RangedClearMaxSeconds.
        HazardSkillScene.Scene.Reset();
        HazardSkillScene.AICombatSense.Next.Me = float3.zero;
        HazardSkillScene.AIBrain.NextRangedHazards.Add(new AIHazardStep.UnguardedRangedFoe { EntityId = 70, Name = "Shaman", X = 6f, Y = 0f, Dist = 6f, RangeMax = 15f, Zone = 1.5f });
        HazardSkillScene.AIBrain.ImmediateDodgeFn = () => new AIHazardStep.NonCombatDodgeOut { Kind = AIHazardStep.NonCombatDodgeKind.Projectile, MoveX = 0f, MoveY = 1f, ProjCount = 1 };
        var rcCapSkill = HazardSkillScene.HazardStepSkill.ForRangedClear("Shaman");
        rcCapSkill.Start(hw, hp, 30f);
        rcCapSkill.Tick(hw, hp, 35.5f);
        bool immDodgeAltsOne = HazardSkillScene.CombatScriptSkill.LastAlts == 1 && rcCapSkill.Status == HazardSkillScene.SkillStatus.Running;
        rcCapSkill.Tick(hw, hp, 30f + AIHazardStep.RangedClearMaxSeconds + 0.05f);
        bool capDuringImmDodge = rcCapSkill.Status == HazardSkillScene.SkillStatus.Done
            && HazardSkillScene.AIPlayerSpikeMod.Logs.Exists(l => l.Contains("HAZARD-STEP ranged-clear done why=cap"));

        bool contRuleOk = !AIHazardStep.PickSafeStep((0, 0), (x, y) => true, (x, y) => true, out _, requireSafe: true)
            && AIHazardStep.PickSafeStep((0, 0), (x, y) => true, (x, y) => x == 0 && y == 0, out _, requireSafe: true);

        Program.Check(healthyNotHaz && unguardedHaz && blockedNotHaz && recDeny
            && simultaneousCleared && dmgCompareOk && coverTileRight && twoCoverAvoidsPingPong && moveWaitOk
            && eatBlocksRangedClear && eatAllowsDamageFloor && projInterruptsEat && projYieldsToBossPass
            && noPerFrameReplan && replanAfterInterval && stillRunningAt055 && blockedAt085
            && immDodgeAltsOne && capDuringImmDodge && contRuleOk,
            $"unguarded ranged & dodge: haz={healthyNotHaz}/{unguardedHaz}/{blockedNotHaz}/{recDeny} sim={simultaneousCleared} dmg={dmgCompareOk} cover={coverTileRight}/{twoCoverAvoidsPingPong} move={moveWaitOk} guard={eatBlocksRangedClear}/{eatAllowsDamageFloor}/{projInterruptsEat}/{projYieldsToBossPass} rc={noPerFrameReplan}/{replanAfterInterval}/{stillRunningAt055}/{blockedAt085}/{immDodgeAltsOne}/{capDuringImmDodge} cont={contRuleOk}");
    }

    // ImminentHit suppresses one-swing-left finish override; unified DDA handles corners, shallow lines, and endpoint exclusion.
    static void TestImminentHitAndUnifiedDda()
    {
        var tell = AICombatScript.TimeToHit(new CombatFoeRead { Phase = 1, PhaseLeft = 0.2f, SinceTellEnd = -1f, Anticipation = 0.5f, CooldownMin = 1f, Range = 1.5f, Dist = 1.2f, HitMeAgo = -1f }, P);
        var striking = AICombatScript.TimeToHit(new CombatFoeRead { Phase = 2, PhaseLeft = 0.2f, SinceTellEnd = 0.05f, Anticipation = 0.5f, CooldownMin = 1f, Range = 1.5f, Dist = 1.2f, HitMeAgo = -1f }, P);
        var done = AICombatScript.TimeToHit(new CombatFoeRead { Phase = 2, PhaseLeft = 0.2f, SinceTellEnd = 0.4f, HitDone = true, Anticipation = 0.5f, CooldownMin = 1f, Range = 1.5f, Dist = 1.2f, HitMeAgo = -1f }, P);

        var engSafeFinish = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsToKill = 1, HitsICanTake = 1, MaxHpHitsICanTake = 3, ImminentHit = false }, P);
        var engImmLeave = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsToKill = 1, HitsICanTake = 1, MaxHpHitsICanTake = 3, ImminentHit = true }, P);
        var escSafeFinish = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 1, SumHitsToKill = 1, WorstHitsICanTake = 1, ImminentHit = false }, P);
        var escImmLeave = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 1, SumHitsToKill = 1, WorstHitsICanTake = 1, ImminentHit = true }, P);

        var cornerA = new TestFireReader { WallAt = (x, y) => x == 1 && y == 0 };
        var cornerB = new TestFireReader { WallAt = (x, y) => x == 0 && y == 1 };
        var endOnly = new TestFireReader { WallAt = (x, y) => (x == 0 && y == 0) || (x == 3 && y == 0) };
        var shallow = new TestFireReader { WallAt = (x, y) => x == 2 && y == 1 };
        bool ddaCornerA = AICombatFire.LineShut(0f, 0f, 2f, 2f, 0, 0, 2, 2, ref cornerA, out int hxA, out int hyA, out _) && hxA == 1 && hyA == 0;
        bool ddaCornerB = AICombatFire.LineShut(0f, 0f, 2f, 2f, 0, 0, 2, 2, ref cornerB, out int hxB, out int hyB, out _) && hxB == 0 && hyB == 1;
        bool ddaSkipEnds = !AICombatFire.LineShut(0f, 0f, 3f, 0f, 0, 0, 3, 0, ref endOnly, out _, out _, out _);
        bool ddaShallow = AICombatFire.LineShut(0f, 0f, 4f, 1.2f, 0, 0, 4, 1, ref shallow, out int hxS, out int hyS, out _) && hxS == 2 && hyS == 1;

        Program.Check(tell.Case == CombatHitCase.Tell && striking.Case == CombatHitCase.Striking && done.Case == CombatHitCase.StrikeDone
            && engSafeFinish.Decided && engSafeFinish.Fight && engImmLeave.Decided && !engImmLeave.Fight
            && escSafeFinish.Decided && escSafeFinish.Fight && escImmLeave.Decided && !escImmLeave.Fight
            && ddaCornerA && ddaCornerB && ddaSkipEnds && ddaShallow,
            $"imminent/dda: cases={tell.Case}/{striking.Case}/{done.Case} eng={engSafeFinish.Fight}/{engImmLeave.Fight} esc={escSafeFinish.Fight}/{escImmLeave.Fight} dda={ddaCornerA}/{ddaCornerB}/{ddaSkipEnds}/{ddaShallow}");
    }
}
