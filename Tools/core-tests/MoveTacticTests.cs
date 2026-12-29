// Unit tests for AIMoveTactic pure rules, MoveTacticBook 4-key revalidation, JSON contract,
// MoveScriptState exit-pick rollback, MoveRunState NoteEnd/DeferKind.HazardExit/detour_dry/dig_through/inFlight/preview.
using System;
using System.Collections.Generic;
using Unity.Mathematics;

public static class MoveTacticTests
{
    static void Check(bool ok, string what) => Program.Check(ok, what);

    public static void Run()
    {
        CheckSafetyGate();
        CheckAllowedMaskAndTriggersAndFallback();
        CheckBookFourKeyAndCancel();
        CheckJsonRoundTripAndHoldClamp();
        CheckDefectBRollbackAndConfirm();
        CheckNoteEndHazardExitAndTunnel();
        CheckWalkNewPickHeadProtection();
        CheckDetourDryAndDigThroughAndInFlightAndPreview();
    }

    static void CheckSafetyGate()
    {
        Check(!AIMoveTactic.IsSafeForBreach(65, 100, false, false, false),
            "MT1a. IsSafeForBreach rejects hp=65 (<=65)");
        Check(!AIMoveTactic.IsSafeForBreach(90, 300, false, false, false),
            "MT1b. IsSafeForBreach rejects hp=90/300 (30%)");
        Check(!AIMoveTactic.IsSafeForBreach(250, 300, true, false, false),
            "MT1c. IsSafeForBreach rejects inCombat=true");
        Check(!AIMoveTactic.IsSafeForBreach(250, 300, false, true, false),
            "MT1d. IsSafeForBreach rejects hasThreat=true");
        Check(!AIMoveTactic.IsSafeForBreach(250, 300, false, false, true),
            "MT1e. IsSafeForBreach rejects contPointHazard=true");
        Check(AIMoveTactic.IsSafeForBreach(91, 300, false, false, false),
            "MT1f. IsSafeForBreach accepts hp=91/300 (>65 and >30%, safe)");
    }

    static MoveTacticSnapshot SampleSnap()
    {
        return new MoveTacticSnapshot
        {
            Member = "gemini",
            World = "0123456789abcdef0123456789abcdef",
            AskId = 12,
            GoalRev = 7,
            LimitMs = MoveTacticBook.RequestLimitMs,
            Trigger = MoveTacticTrigger.HazardExitBounce,
            GoalKind = "goto",
            GoalLabel = "tile:280,-32",
            GoalDist = 27.0f,
            GoalWalkOnly = false,
            MeHp = 252,
            MeMaxHp = 300,
            MeHpPct = 84,
            MePotions = 7,
            MeHealFoods = 20,
            MePickDmg = 401,
            MePickDurPct = 100,
            MeCanMine = true,
            FloorPresent = true,
            FloorKind = "acid",
            FloorTiles = 3,
            FloorTickDmg = 12,
            FloorRouteSteps = 31,
            DetourPresent = true,
            DetourSteps = 42,
            DetourExtraSteps = 10,
            DetourFloorTiles = 0,
            DigPresent = true,
            DigSteps = 55,
            DigWalls = 5,
            DigWallCap = 4,
            DigEstHits = 18,
            DigFloorTiles = 0,
            DigExplosive = false,
            OtherDryExits = 0,
            RecentBounces = 2,
            RecentWindowSec = 4.0f,
            PrevBlock = MoveTacticBlock.None,
            PrevFailedWhy = "",
        };
    }

    static void CheckAllowedMaskAndTriggersAndFallback()
    {
        var s = SampleSnap();
        byte mFull = AIMoveTactic.ComputeAllowedMask(in s, false, false, false, false, true, false);
        Check(AIMoveTactic.HasBlock(mFull, MoveTacticBlock.DetourDry)
            && AIMoveTactic.HasBlock(mFull, MoveTacticBlock.BreachFloor)
            && AIMoveTactic.HasBlock(mFull, MoveTacticBlock.DigThrough)
            && !AIMoveTactic.HasBlock(mFull, MoveTacticBlock.SkipExit)
            && AIMoveTactic.HasBlock(mFull, MoveTacticBlock.ReplanUpper),
            "MT2a. ComputeAllowedMask excludes skip_exit when other_dry_exits==0 and allows detour/breach/dig/replan");

        var sWalkOnly = s; sWalkOnly.GoalWalkOnly = true;
        byte mWalk = AIMoveTactic.ComputeAllowedMask(in sWalkOnly, false, false, false, false, true, false);
        Check(!AIMoveTactic.HasBlock(mWalk, MoveTacticBlock.DigThrough),
            "MT2b. ComputeAllowedMask excludes dig_through when GoalWalkOnly=true");

        var sExp = s; sExp.DigExplosive = true;
        byte mExp = AIMoveTactic.ComputeAllowedMask(in sExp, false, false, false, false, true, false);
        Check(!AIMoveTactic.HasBlock(mExp, MoveTacticBlock.DigThrough),
            "MT2c. ComputeAllowedMask excludes dig_through when explosive=true");

        var sLowHp = s; sLowHp.MeHp = 60;
        byte mLow = AIMoveTactic.ComputeAllowedMask(in sLowHp, false, false, false, false, true, false);
        Check(!AIMoveTactic.HasBlock(mLow, MoveTacticBlock.BreachFloor),
            "MT2d. ComputeAllowedMask excludes breach_floor when IsSafeForBreach is false");

        var sDry = s; sDry.OtherDryExits = 2;
        byte mDry = AIMoveTactic.ComputeAllowedMask(in sDry, false, false, false, false, true, false);
        Check(AIMoveTactic.HasBlock(mDry, MoveTacticBlock.SkipExit),
            "MT2e. ComputeAllowedMask includes skip_exit when bounced exit and other_dry_exits>0");

        var sNoDry = s; sNoDry.OtherDryExits = 0; sNoDry.DetourPresent = false;
        Check(AIMoveTactic.CheckTrigger(in s, 0, 0, false, false, false) == MoveTacticTrigger.None
            && AIMoveTactic.CheckTrigger(in s, 1, 0, false, false, false) == MoveTacticTrigger.None
            && AIMoveTactic.CheckTrigger(in sNoDry, 1, 0, false, false, false) == MoveTacticTrigger.HazardExitBounce
            && AIMoveTactic.CheckTrigger(in sNoDry, 0, 1, false, false, false) == MoveTacticTrigger.HazardPathBlocked
            && AIMoveTactic.CheckTrigger(in s, 2, 0, false, false, false) == MoveTacticTrigger.HazardExitBounce
            && AIMoveTactic.CheckTrigger(in s, 0, 2, false, false, false) == MoveTacticTrigger.HazardPathBlocked
            && AIMoveTactic.CheckTrigger(in s, 0, 0, true, false, false) == MoveTacticTrigger.WallCapVsDetour
            && AIMoveTactic.CheckTrigger(in s, 0, 0, false, true, false) == MoveTacticTrigger.MoveOscillation
            && AIMoveTactic.CheckTrigger(in s, 0, 0, false, false, true) == MoveTacticTrigger.BlockFailedRetry,
            "MT2f. CheckTrigger classifies all 5 triggers, fires on 1 bounce when no dry alt exists, and returns None normally");

        Check(AIMoveTactic.PickFallbackBlock(in sDry, mDry) == MoveTacticBlock.SkipExit
            && AIMoveTactic.PickFallbackBlock(in s, mFull) == MoveTacticBlock.DetourDry
            && AIMoveTactic.PickFallbackBlock(in s, (byte)(AIMoveTactic.Bit(MoveTacticBlock.BreachFloor) | AIMoveTactic.Bit(MoveTacticBlock.ReplanUpper))) == MoveTacticBlock.BreachFloor
            && AIMoveTactic.PickFallbackBlock(in s, AIMoveTactic.Bit(MoveTacticBlock.ReplanUpper)) == MoveTacticBlock.ReplanUpper,
            "MT2g. PickFallbackBlock respects allowedMask deterministically");
    }

    static void CheckBookFourKeyAndCancel()
    {
        var book = new MoveTacticBook();
        byte mask = (byte)(AIMoveTactic.Bit(MoveTacticBlock.DetourDry) | AIMoveTactic.Bit(MoveTacticBlock.BreachFloor) | AIMoveTactic.Bit(MoveTacticBlock.ReplanUpper));
        int id1 = book.BeginRequest(10f, 7, "w1", "craft:chest:1", 0, 0, MoveTacticTrigger.HazardExitBounce, mask);
        var okReply = new MoveTacticReply { Ok = true, AskId = id1, GoalRev = 7, Block = MoveTacticBlock.BreachFloor, HoldSec = 6, Why = "3칸" };

        // World mismatch -> IgnoredStale
        var outWorld = book.TakeReply(okReply, 7, "w2", "craft:chest:1", mask, 10.5f, out _, out _, out _);
        Check(outWorld == MoveTacticBook.ReplyOutcome.IgnoredStale,
            "MT3a. TakeReply rejects mismatched WorldGuid as IgnoredStale");

        // ApproachKey mismatch -> IgnoredStale
        int id2 = book.BeginRequest(20f, 7, "w1", "craft:chest:1", 0, 0, MoveTacticTrigger.HazardExitBounce, mask);
        var outApp = book.TakeReply(new MoveTacticReply { Ok = true, AskId = id2, GoalRev = 7, Block = MoveTacticBlock.DetourDry, HoldSec = 6 }, 7, "w1", "craft:chest:2", mask, 20.5f, out _, out _, out _);
        Check(outApp == MoveTacticBook.ReplyOutcome.IgnoredStale,
            "MT3b. TakeReply rejects mismatched ApproachKey as IgnoredStale");

        // CancelPending -> IgnoredCancelled (NEVER FailedFallback)
        int id3 = book.BeginRequest(30f, 7, "w1", "", 0, 0, MoveTacticTrigger.HazardExitBounce, mask);
        book.CancelPending();
        var outCancel = book.TakeReply(new MoveTacticReply { Ok = false, AskId = id3, GoalRev = 7, Error = "timeout" }, 7, "w1", "", mask, 31f, out _, out _, out _);
        Check(outCancel == MoveTacticBook.ReplyOutcome.IgnoredCancelled,
            "MT3c. Cancelled pending request returns IgnoredCancelled and never triggers fallback");

        // Valid 4-key match -> Accepted
        int id4 = book.BeginRequest(40f, 8, "w1", "a1", 0, 0, MoveTacticTrigger.HazardExitBounce, mask);
        var outAcc = book.TakeReply(new MoveTacticReply { Ok = true, AskId = id4, GoalRev = 8, Block = MoveTacticBlock.DetourDry, HoldSec = 5, Why = "dry" }, 8, "w1", "a1", mask, 40.4f, out var blk, out int hold, out _);
        Check(outAcc == MoveTacticBook.ReplyOutcome.Accepted && blk == MoveTacticBlock.DetourDry && hold == 5,
            "MT3d. Matching 4-key reply is Accepted");

        // Same-spot cap (MaxCallsSameSpot = 4 within SameSpotRadius = 8; 3s gap) and unblock after moving >= 9 tiles
        book.Reset();
        for (int i = 0; i < MoveTacticBook.MaxCallsSameSpot; i++)
        {
            float t = 100f + i * 4f;
            int id = book.BeginRequest(t, 9, "w1", "", 10 + i, 20, MoveTacticTrigger.MoveOscillation, mask);
            book.TakeReply(new MoveTacticReply { Ok = true, AskId = id, GoalRev = 9, Block = MoveTacticBlock.DetourDry, HoldSec = 6 }, 9, "w1", "", mask, t + 0.5f, out _, out _, out _);
        }
        // Last call was at t=112, pos=(13,20) -> 3s gap blocks at t=114.5; at t=115.1 same spot (±8: (21,20)) is blocked,
        // while moving 9 tiles away ((22,20)) or changing goalRev is allowed and resets CallsAtSameSpot.
        bool gapBlocks = !book.CanAskBridge(9, 50, 50, 114.5f);
        bool sameSpotBlocked = !book.CanAskBridge(9, 21, 20, 115.1f);
        bool movedUnblocked = book.CanAskBridge(9, 22, 20, 115.1f);
        bool nextGoalUnblocked = book.CanAskBridge(10, 13, 20, 115.1f);
        int idMoved = book.BeginRequest(115.1f, 9, "w1", "", 22, 20, MoveTacticTrigger.MoveOscillation, mask);
        book.TakeReply(new MoveTacticReply { Ok = true, AskId = idMoved, GoalRev = 9, Block = MoveTacticBlock.DetourDry, HoldSec = 6 }, 9, "w1", "", mask, 115.5f, out _, out _, out _);
        bool countResetOnMove = book.CallsAtSameSpot == 1 && book.LastCallX == 22 && book.LastCallY == 20 && book.CanAskBridge(9, 22, 20, 118.2f);
        Check(gapBlocks && sameSpotBlocked && movedUnblocked && nextGoalUnblocked && countResetOnMove
            && MoveTacticBook.MinCallGapSeconds == 3f && MoveTacticBook.FallbackCooldownSeconds == 3f,
            $"MT3e. same-spot cap (4 within ±8 tiles, 3s gap) and reset on >=9-tile move: gap={gapBlocks}, blocked={sameSpotBlocked}, moved={movedUnblocked}, nextGoal={nextGoalUnblocked}, reset={countResetOnMove}");

        // Per-block failure memory survives ClearLastFailure and clears on ClearAllFailures; 10s request timeout
        book.Reset();
        book.RecordBlockFailed(MoveTacticBlock.DigThrough, "dig fail", 50f);
        book.ClearLastFailure();
        bool perBlockKept = !book.HasRecentFailure(55f) && book.HasRecentBlockFailure(MoveTacticBlock.DigThrough, 55f);
        book.ClearAllFailures();
        bool allCleared = !book.HasRecentBlockFailure(MoveTacticBlock.DigThrough, 55f);
        book.BeginRequest(60f, 11, "w1", "", 0, 0, MoveTacticTrigger.HazardExitBounce, mask);
        bool timeoutAt10s = !book.IsTimedOut(69.5f) && book.IsTimedOut(70f);
        Check(perBlockKept && allCleared && timeoutAt10s && MoveTacticBook.RequestLimitMs == 10000,
            $"MT3f. per-block failure memory & 10s timeout: perBlockKept={perBlockKept}, allCleared={allCleared}, timeoutAt10s={timeoutAt10s}");
    }

    static void CheckJsonRoundTripAndHoldClamp()
    {
        var s = SampleSnap();
        s.AllowedMask = AIMoveTactic.ComputeAllowedMask(in s, false, false, false, false, true, false);
        string req = MoveTacticJson.SerializeRequest(in s);
        Check(req.Contains("\"v\":1") && req.Contains("\"goal_rev\":7") && req.Contains("\"trigger\":\"hazard_exit_bounce\"")
            && req.Contains("\"hp\":252") && req.Contains("\"max_hp\":300") && req.Contains("\"tiles\":3")
            && req.Contains("\"walls\":5") && req.Contains("\"wall_cap\":4") && req.Contains("\"prev_block\":null")
            && req.Contains("\"allowed_blocks\":[\"detour_dry\",\"breach_floor\",\"dig_through\",\"replan_upper\"]"),
            "MT4a. SerializeRequest emits v:1 pure numeric JSON matching wire schema");

        var rLow = MoveTacticJson.ParseReply("{\"ok\":true,\"ask_id\":12,\"goal_rev\":7,\"block\":\"breach_floor\",\"hold_sec\":2,\"why\":\"low\"}");
        var rHigh = MoveTacticJson.ParseReply("{\"ok\":true,\"ask_id\":12,\"goal_rev\":7,\"block\":\"dig_through\",\"hold_sec\":15,\"why\":\"high\"}");
        var rMiss = MoveTacticJson.ParseReply("{\"ok\":true,\"ask_id\":12,\"goal_rev\":7,\"block\":\"detour_dry\",\"why\":\"miss\"}");
        Check(rLow != null && rLow.Ok && rLow.Block == MoveTacticBlock.BreachFloor && rLow.HoldSec == 4
            && rHigh != null && rHigh.Ok && rHigh.Block == MoveTacticBlock.DigThrough && rHigh.HoldSec == 8
            && rMiss != null && rMiss.Ok && rMiss.Block == MoveTacticBlock.DetourDry && rMiss.HoldSec == 6,
            "MT4b. ParseReply clamps hold_sec 2->4, 15->8, missing->6");
    }

    static void CheckDefectBRollbackAndConfirm()
    {
        var st = new MoveRunState(1);
        var P = new MoveRunParams();
        var row = new MoveRow { Kind = "explore", Key = "travel:5,0", ExKey = "exit:5,0", ExitMark = AIExploreJudge.ExitNew, Path = 4, X = 5, Y = 0 };
        for (int i = 0; i < 5; i++)
        {
            st.Decide(new[] { row }, new MoveRunFacts { Step = GoalKind.Explore, Now = 10f + i, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100 }, P);
            st.RollbackUnappliedExitPick();
            st.ClearCommit();
        }
        bool rolledBackClean = st.RepeatPickCount == 0 && st.LoopPickCount == 0 && !st.HasUnappliedExitPick;

        st.Decide(new[] { row }, new MoveRunFacts { Step = GoalKind.Explore, Now = 20f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100 }, P);
        // Mismatched expectedExKey must NOT roll back a newer pick
        st.RollbackUnappliedExitPick("exit:99,99");
        bool mismatchIgnored = st.HasUnappliedExitPick && st.RepeatPickCount == 1;
        st.ConfirmExitPickApplied("exit:5,0");
        st.ClearCommit();
        st.Decide(new[] { row }, new MoveRunFacts { Step = GoalKind.Explore, Now = 21f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100 }, P);
        st.ConfirmExitPickApplied("exit:5,0");
        bool confirmedAccum = st.RepeatPickCount == 2 && st.LoopPickCount == 2 && !st.HasUnappliedExitPick;

        Check(rolledBackClean && mismatchIgnored && confirmedAccum,
            $"MT5. Defect B rollback/confirm: rolledBackClean={rolledBackClean}, mismatchIgnored={mismatchIgnored}, confirmedAccum={confirmedAccum}");
    }

    static void CheckNoteEndHazardExitAndTunnel()
    {
        var st = new MoveRunState(1);
        var P = new MoveRunParams();
        // Commit is cleared before NoteEnd (simulating StepScriptDropPicks / ClearCommit)
        st.ClearCommit();
        var travelEnd = new WalkEnd { RunKey = "travel:10,20", ChoiceKey = "exit:10,20", Place = new WalkPlace { Kind = WalkPlaceKind.Exit, X = 10, Y = 20 } };
        st.NoteEnd(travelEnd, 2, 10f, P, hazardCancelled: true, isTravel: true, isTunnel: false, inBase: false);
        bool deferredAfterClearCommit = st.TryGetDefer("exit:10,20", 11f, out var defEntry) && defEntry.Kind == DeferKind.HazardExit;
        st.NoteEnd(travelEnd, 2, 12f, P, hazardCancelled: true, isTravel: true, isTunnel: false, inBase: false);
        int travelBounces = st.HazardExitBounceCount(13f, out _, out string latestKey);

        // InBase exempts BOTH deferral and bounce history
        var baseEnd = new WalkEnd { RunKey = "travel:1,2", ChoiceKey = "exit:1,2", Place = new WalkPlace { Kind = WalkPlaceKind.Exit, X = 1, Y = 2 } };
        st.NoteEnd(baseEnd, 2, 14f, P, hazardCancelled: true, isTravel: true, isTunnel: false, inBase: true);
        bool baseExempt = !st.Excluded("exit:1,2", 14.5f) && st.LatestBouncedExitKey(14.5f) == "exit:10,20";

        // TunnelSkill NEVER deferred, only counts path bounces
        var tunEnd = new WalkEnd { RunKey = "dig:30,40", ChoiceKey = "dig:30,40", Place = new WalkPlace { Kind = WalkPlaceKind.Tile, X = 30, Y = 40 } };
        st.NoteEnd(tunEnd, 2, 15f, P, hazardCancelled: true, isTravel: false, isTunnel: true, inBase: false);
        st.NoteEnd(tunEnd, 2, 16f, P, hazardCancelled: true, isTravel: false, isTunnel: true, inBase: false);
        int pathBounces = st.HazardPathBounceCount(17f, out _);
        bool tunnelNoDefer = !st.Excluded("dig:30,40", 17f) && pathBounces == 2;

        Check(deferredAfterClearCommit && travelBounces == 2 && latestKey == "exit:10,20" && baseExempt && tunnelNoDefer,
            $"MT6. NoteEnd pre-L933 hazard handling: defer={deferredAfterClearCommit}, bounces={travelBounces}, baseExempt={baseExempt}, tunnelNoDefer={tunnelNoDefer}");
    }

    static void CheckWalkNewPickHeadProtection()
    {
        var st = new MoveRunState(1);
        var P = new MoveRunParams();
        // Establish a held head at (20, 0)
        var acidExit = new MoveRow { Kind = "explore", Key = "travel:5,0", ExKey = "exit:5,0", ExitMark = AIExploreJudge.ExitNew, Path = 15, X = 5, Y = 0, HasFrontier = true, FX = 20, FY = 0, GateSteps = 5, ToHeadOut = 10 };
        var detourExit = new MoveRow { Kind = "explore", Key = "travel:0,5", ExKey = "exit:0,5", ExitMark = AIExploreJudge.ExitNew, Path = 30, X = 0, Y = 5, HasFrontier = true, FX = 20, FY = 0, GateSteps = 5, ToHeadOut = 25 };
        st.Decide(new[] { acidExit, detourExit }, new MoveRunFacts { Step = GoalKind.Explore, Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100, HeadWalk = 15 }, P);
        st.ConfirmExitPickApplied();
        bool headSet = st.HeadOn;

        // Hazard bounce defers acidExit with DeferKind.HazardExit
        st.NoteEnd(new WalkEnd { RunKey = "travel:5,0", ChoiceKey = "exit:5,0", Place = new WalkPlace { Kind = WalkPlaceKind.Exit, X = 5, Y = 0 } }, 2, 11f, P, hazardCancelled: true, isTravel: true, isTunnel: false, inBase: false);

        // Next look: detourExit exceeds HeadDetourTiles (5 + 25 > 15 + 6), so OnWay is false.
        // Because acidExit on the same branch is deferred with HazardExit, DropHead(giveUp:true) must be suppressed.
        st.Decide(new[] { acidExit, detourExit }, new MoveRunFacts { Step = GoalKind.Explore, Now = 12f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100, HeadWalk = 15 }, P);
        bool headProtected = headSet && st.HeadOn;

        Check(headProtected, $"MT7. WalkNewPick suppresses DropHead(giveUp:true) when branch exit is HazardExit-deferred (headSet={headSet}, stillOn={st.HeadOn})");
    }

    static void CheckDetourDryAndDigThroughAndInFlightAndPreview()
    {
        // 1) detour_dry relaxes OnWay (ToHeadOut >= 0) even when detour > HeadWalk + HeadDetourTiles
        var stDetour = new MoveRunState(1);
        var P = new MoveRunParams();
        var ex1 = new MoveRow { Kind = "explore", Key = "travel:5,0", ExKey = "exit:5,0", ExitMark = AIExploreJudge.ExitNew, Path = 15, X = 5, Y = 0, HasFrontier = true, FX = 20, FY = 0, GateSteps = 5, ToHeadOut = 10 };
        var exLong = new MoveRow { Kind = "explore", Key = "travel:0,5", ExKey = "exit:0,5", ExitMark = AIExploreJudge.ExitNew, Path = 30, X = 0, Y = 5, HasFrontier = true, FX = 20, FY = 0, GateSteps = 5, ToHeadOut = 25 };
        stDetour.Decide(new[] { ex1, exLong }, new MoveRunFacts { Step = GoalKind.Explore, Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100, HeadWalk = 15 }, P);
        stDetour.ConfirmExitPickApplied();
        stDetour.NoteEnd(new WalkEnd { RunKey = "travel:5,0", ChoiceKey = "exit:5,0" }, 2, 11f, P, hazardCancelled: true, isTravel: true, isTunnel: false, inBase: false);
        var pickDetour = stDetour.Decide(new[] { ex1, exLong }, new MoveRunFacts
        {
            Step = GoalKind.Explore, Now = 12f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100, HeadWalk = 15,
            ActiveMoveTacticBlock = MoveTacticBlock.DetourDry,
        }, P);
        bool detourWorked = pickDetour.Index == 1 && pickDetour.Rule == "M-갈래유지";

        // 2) dig_through uses local maxWalls=12 without mutating P.BreakMaxWalls (4); DestWalkOnly still respects BreakMaxWalls=4
        // WallCapStalled stays false during normal open dry exploration and triggers only when exits are hazard-blocked or stalled/bounced
        var stDig = new MoveRunState(1);
        var destRow = new MoveRunRow { Kind = "dig", Key = "dig:20,0", ExKey = "dig:20,0", Progress = true, Dest = true, DestSteps = 20, DestWalls = 6, X = 20, Y = 0 };
        var dryExitRow = new MoveRow { Kind = "explore", Key = "travel:2,0", ExKey = "exit:2,0", ExitMark = AIExploreJudge.ExitNew, Path = 12, X = 2, Y = 0, EntryDamageFloor = false };
        var hazardExitRow = new MoveRow { Kind = "explore", Key = "travel:2,0", ExKey = "exit:2,0", ExitMark = AIExploreJudge.ExitNew, Path = 12, X = 2, Y = 0, EntryDamageFloor = true };
        int decBefore = stDig.Decisions;
        var previewDry = stDig.Decide(new MoveRow[] { destRow, dryExitRow }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 10f, X = 0f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
        }, P, mutate: false);
        var previewStalled = stDig.Decide(new MoveRow[] { destRow, hazardExitRow }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 10f, X = 0f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
        }, P, mutate: false);
        bool previewOk = !previewDry.WallCapStalled && previewStalled.WallCapStalled && stDig.Decisions == decBefore;

        var pickDig = stDig.Decide(new MoveRow[] { destRow, dryExitRow }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 10f, X = 0f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.DigThrough,
        }, P);
        bool digWorked = pickDig.Index == 0 && pickDig.Rule == "M-목적지로" && P.BreakMaxWalls == 4;

        var stDigWalkOnly = new MoveRunState(1);
        var pickWalkOnly = stDigWalkOnly.Decide(new MoveRow[] { destRow, dryExitRow }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 10f, X = 0f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            DestWalkOnly = true,
            ActiveMoveTacticBlock = MoveTacticBlock.DigThrough,
        }, P);
        bool walkOnlyBlockedDig = pickWalkOnly.Index != 0;

        // 3) breach_floor releases HazardExit deferral on bounced exit; skip_exit does not re-extend 20s deadline; detour_dry prefers dry exit over hazard dest
        var stBreach = new MoveRunState(1);
        stBreach.NoteEnd(new WalkEnd { RunKey = "travel:5,0", ChoiceKey = "exit:5,0" }, 2, 10f, P, hazardCancelled: true, isTravel: true, isTunnel: false, inBase: false);
        var bouncedExit = new MoveRow { Kind = "explore", Key = "travel:5,0", ExKey = "exit:5,0", ExitMark = AIExploreJudge.ExitNew, Path = 4, X = 5, Y = 0 };
        var pickBreach = stBreach.Decide(new[] { bouncedExit }, new MoveRunFacts
        {
            Step = GoalKind.Explore, Now = 12f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.BreachFloor, MoveTacticBouncedKey = "exit:5,0",
        }, P);
        bool breachReentered = pickBreach.Index == 0 && !stBreach.Excluded("exit:5,0", 12f);

        var stSkip = new MoveRunState(1);
        stSkip.Decide(new[] { bouncedExit }, new MoveRunFacts
        {
            Step = GoalKind.Explore, Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.SkipExit, MoveTacticBlockStartedAt = 10f, MoveTacticBouncedKey = "exit:5,0",
        }, P);
        stSkip.TryGetDefer("exit:5,0", 10f, out var skipDef1);
        stSkip.Decide(new[] { bouncedExit }, new MoveRunFacts
        {
            Step = GoalKind.Explore, Now = 15f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.SkipExit, MoveTacticBlockStartedAt = 10f, MoveTacticBouncedKey = "exit:5,0",
        }, P);
        stSkip.TryGetDefer("exit:5,0", 15f, out var skipDef2);
        bool skipNotExtended = Math.Abs(skipDef1.Until - 30f) < 0.01f && Math.Abs(skipDef2.Until - 30f) < 0.01f;

        var stDetourDest = new MoveRunState(1);
        var hazardDest = new MoveRunRow { Kind = "dig", Key = "dig:20,0", ExKey = "dig:20,0", Progress = true, Dest = true, DestSteps = 10, DestWalls = 0, DestDamageFloorTiles = 3, X = 20, Y = 0 };
        var pickDetourDest = stDetourDest.Decide(new MoveRow[] { hazardDest, dryExitRow }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 10f, X = 0f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.DetourDry,
        }, P);
        bool detourOverHazardDest = pickDetourDest.Index == 1;

        // 4) replan_upper preserves real DestState facts, respects MayAskUpward cooldown, and sets MoveTacticReplan without fake Nothing
        var stReplan = new MoveRunState(1);
        var cleanDest = new MoveRunRow { Kind = "dig", Key = "dig:20,0", ExKey = "dig:20,0", Progress = true, Dest = true, DestSteps = 10, DestWalls = 1, X = 20, Y = 0 };
        var pickRep1 = stReplan.Decide(new MoveRow[] { cleanDest }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 100f, X = 0f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.ReplanUpper,
        }, P);
        var pickRep2 = stReplan.Decide(new MoveRow[] { cleanDest }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 105f, X = 0f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.ReplanUpper,
        }, P);
        bool replanFactual = pickRep1.Replan && pickRep1.MoveTacticReplan && !pickRep1.Nothing
            && pickRep1.DestState != null && pickRep1.DestState.Kind == DestStateKind.Known
            && !pickRep2.Replan && pickRep2.Index == 0;

        // 5) MoveTacticInFlight waits via FarGo stop/wait pattern while R1 retreat still interrupts
        var stWait = new MoveRunState(1);
        var waitRow = new MoveRow { Kind = "wait", Key = "wait", ExKey = "wait" };
        var retreatRow = new MoveRow { Kind = "retreat", Key = "retreat:0,0", ExKey = "retreat:0,0" };
        var pickWait = stWait.Decide(new[] { waitRow, retreatRow }, new MoveRunFacts
        {
            Step = GoalKind.Explore, Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            MoveTacticInFlight = true,
        }, P);
        bool waitWorked = pickWait.Index == 0 && pickWait.Rule == "M-이동경계판정중" && !pickWait.Nothing;

        var pickRetreat = stWait.Decide(new[] { waitRow, retreatRow }, new MoveRunFacts
        {
            Step = GoalKind.Explore, Now = 11f, X = 0f, Y = 0f, Hp = 20, MaxHp = 100, Hunger = 100,
            EnemyDist = 3f, EnemyDistWay = 3f, OneHitNear = true,
            MoveTacticInFlight = true,
        }, P);
        bool r1StillInterrupts = pickRetreat.Index == 1 && pickRetreat.Rule != "M-이동경계판정중";

        Check(detourWorked && previewOk && digWorked && walkOnlyBlockedDig && breachReentered && skipNotExtended && detourOverHazardDest && replanFactual && waitWorked && r1StillInterrupts,
            $"MT8. MoveRun blocks/preview: detour={detourWorked}, preview={previewOk}, dig={digWorked}, walkOnly={walkOnlyBlockedDig}, breach={breachReentered}, skip={skipNotExtended}, detourDest={detourOverHazardDest}, replan={replanFactual}, wait={waitWorked}, r1={r1StillInterrupts}");
    }
}
