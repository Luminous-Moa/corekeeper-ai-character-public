// Unit tests for AIMoveTactic pure rules, MoveTacticBook 4-key revalidation, JSON contract,
// MoveScriptState exit-pick rollback, MoveRunState NoteEnd/DeferKind.HazardExit/detour_dry/dig_through/inFlight/preview.
using System;
using System.Collections.Generic;
using System.Text.Json;
using Unity.Mathematics;

public static class MoveTacticTests
{
    static void Check(bool ok, string what) => Program.Check(ok, what);

    public static void Run()
    {
        CheckSafetyGate();
        CheckExpandedBlocks();
        CheckFledWaitGate();
        CheckMoveLocks();
        CheckAllowedMaskAndTriggersAndFallback();
        CheckBookFourKeyAndCancel();
        CheckJsonRoundTripAndHoldClamp();
        CheckDefectBRollbackAndConfirm();
        CheckNoteEndHazardExitAndTunnel();
        CheckWalkNewPickHeadProtection();
        CheckDetourDryAndDigThroughAndInFlightAndPreview();
    }

    static bool HasAllowedBlocks(JsonElement request, params string[] expected)
    {
        var allowed = request.GetProperty("allowed_blocks");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var block in allowed.EnumerateArray()) names.Add(block.GetString());
        return names.Count == allowed.GetArrayLength() && names.SetEquals(expected);
    }

    static void CheckFledWaitGate()
    {
        var way = new AIWayMemory();
        var p = new StepScriptParams();
        var fp = FightSpotParams.Default;
        var spot = way.NoteFlight(12, 0, CombatFleeCause.Health, 1, fp);
        void Compare(int hp, int heal, bool open, int pending = 0, float hotLeft = 0, bool medicine = false, bool recovery = false)
        {
            var food = new CombatFood { Heal = heal, Medicine = medicine, Amount = 1 };
            var row = new StepRow { Kind = "eat", Heal = true, HealHp = heal, Medicine = medicine };
            bool move = way.Gate(new[] { row }, _ => true, hp, 100, pending, hotLeft, p, false, fp, recovery, !medicine);
            bool live = AIWayMemory.EvalLiveGate(new[] { food }, hp, 100, pending, hotLeft, recovery, p, fp);
            Check(move == open && live == move && AIWayMemory.IsSpotActiveAt(spot, live, 10) == !open,
                $"fled_wait agrees with movement at {hp} HP, heal={heal}, pending={pending}, hot={hotLeft}, medicine={medicine}, recovery={recovery}");
        }
        Compare(49, 60, false);
        Compare(50, 60, true);
        Compare(74, 58, true);
        Compare(74, 20, false);
        Compare(74, 20, true, pending: 12);
        Compare(74, 20, true, medicine: true);
        Compare(74, 58, false, recovery: true);
        Compare(80, 20, true);
        Compare(80, 20, false, hotLeft: p.HotWaitSeconds + 1);
        Compare(95, 20, true, hotLeft: p.HotWaitSeconds + 1, recovery: true);
        way.NoteFlight(12, 0, CombatFleeCause.Health, 11, fp);
        Check(AIWayMemory.IsSpotActiveAt(spot, true, 12), "an active deferral still holds after recovery");
    }

    static void CheckExpandedBlocks()
    {
        Check(AIMoveTactic.CanBypassFledBoundary(false, false, true, 30, 55, 4, 4)
            && !AIMoveTactic.CanBypassFledBoundary(false, false, true, 30, 56, 4, 4)
            && !AIMoveTactic.CanBypassFledBoundary(false, false, true, 30, 55, 5, 4)
            && AIMoveTactic.CanBypassFledBoundary(true, false, false, 0, 0, 0, 4)
            && AIMoveTactic.CanBypassFledBoundary(false, true, false, 0, 0, 0, 4)
            && !AIMoveTactic.CanBypassFledBoundary(false, false, false, 0, 0, 0, 4),
            "direct global route, ongoing search and at most 25 extra local steps bypass arbitration");
        bool Safe(int flights = 1, CombatFleeCause cause = CombatFleeCause.Health, bool down = false, float left = 0,
            int hp = 120, int maxHp = 200, int heals = 1, bool combat = false, bool threat = false, bool hazard = false)
            => AIMoveTactic.IsSafeForFledPush(flights, cause, down, left, hp, maxHp, heals, 0, combat, threat, hazard);
        Check(Safe() && !Safe(2) && !Safe(0) && !Safe(down: true) && !Safe(left: 0.1f)
            && !Safe(hp: 65, maxHp: 100) && !Safe(hp: 118) && !Safe(maxHp: 0) && !Safe(heals: 0)
            && !Safe(combat: true) && !Safe(threat: true) && !Safe(hazard: true), "push safety at health, threat and delay boundaries");
        foreach (CombatFleeCause cause in Enum.GetValues(typeof(CombatFleeCause)))
            Check(Safe(cause: cause) == (cause == CombatFleeCause.Health), $"push cause {cause}");

        var s = SampleSnap();
        s.MeHasHoe = s.HoePresent = s.FledPresent = true;
        s.MeHoeSize = 3; s.MeHoeDurPct = 92; s.HoeTiles = 3; s.HoeEstPresses = 1;
        s.FledKind = CombatFleeCause.Health; s.FledFlights = 1; s.FledSpotId = 42;
        s.Trigger = AIMoveTactic.CheckTrigger(in s, 0, 0, false, false, false, fledZoneBlocked: true);
        byte mask = AIMoveTactic.ComputeAllowedMask(in s, false, false, false, false, false, false);
        Check(s.Trigger == MoveTacticTrigger.FledZoneBlocked && AIMoveTactic.HasBlock(mask, MoveTacticBlock.FledPush)
            && AIMoveTactic.HasBlock(mask, MoveTacticBlock.FledWait) && AIMoveTactic.HasBlock(mask, MoveTacticBlock.HoeFloor),
            "fled boundary enables safe options");
        byte failed = AIMoveTactic.ComputeAllowedMask(in s, false, false, false, false, false, false, true, true, true);
        Check((mask ^ failed) == (AIMoveTactic.Bit(MoveTacticBlock.HoeFloor) | AIMoveTactic.Bit(MoveTacticBlock.FledPush)
            | AIMoveTactic.Bit(MoveTacticBlock.FledWait)), "recent failures exclude each new option");
        s.GoalKind = "hunt";
        Check(!AIMoveTactic.HasBlock(AIMoveTactic.ComputeAllowedMask(in s, false, false, false, false, false, false),
            MoveTacticBlock.HoeFloor), "no automatic hoe during hunt");
        s.GoalKind = "home";
        var blocked = s;
        blocked.DetourConfirmed = blocked.DetourPresent = false;
        blocked.OtherDryExits = 2;
        byte skip = AIMoveTactic.Bit(MoveTacticBlock.SkipExit);
        foreach (string goal in new[] { "home", "goto", "grave", "explore" })
        {
            blocked.GoalKind = goal;
            bool canSkip = goal == "explore";
            byte actual = AIMoveTactic.ComputeAllowedMask(in blocked, false, false, false, false, true, false);
            Check(AIMoveTactic.HasBlock(actual, MoveTacticBlock.SkipExit) == canSkip
                && (AIMoveTactic.PickFallbackBlock(in blocked, (byte)(actual | skip)) == MoveTacticBlock.SkipExit) == canSkip
                && AIMoveTactic.PickFallbackBlock(in blocked, skip) == (canSkip ? MoveTacticBlock.SkipExit : MoveTacticBlock.None),
                $"skip_exit requires a reachable exit branch during a fled boundary for {goal}");
        }
        s.DetourExtraSteps = 26;
        Check(AIMoveTactic.PickFallbackBlock(in s, mask) == MoveTacticBlock.HoeFloor, "short hoe before breach and long detour");
        byte fledOnly = (byte)(AIMoveTactic.Bit(MoveTacticBlock.FledWait) | AIMoveTactic.Bit(MoveTacticBlock.ReplanUpper));
        s.FledDeferLeftSec = 20;
        Check(AIMoveTactic.PickFallbackBlock(in s, fledOnly) == MoveTacticBlock.FledWait, "short wait fallback");
        s.FledDeferLeftSec = 21;
        Check(AIMoveTactic.PickFallbackBlock(in s, fledOnly) == MoveTacticBlock.ReplanUpper, "long deferral goes upward");
        s.AllowedMask = byte.MaxValue;
        string[] names = { "detour_dry", "breach_floor", "dig_through", "skip_exit", "replan_upper", "hoe_floor", "fled_push", "fled_wait" };
        using var doc = JsonDocument.Parse(MoveTacticJson.SerializeRequest(in s));
        var root = doc.RootElement;
        var options = root.GetProperty("options");
        var fled = options.GetProperty("fled");
        Check(AIMoveTactic.CountBlocks(s.AllowedMask) == 8 && AIMoveTactic.Bit(AIMoveTactic.LastBlock) == 128
            && root.GetProperty("v").GetInt32() == 1 && root.GetProperty("trigger").GetString() == "fled_zone_blocked"
            && root.GetProperty("me").GetProperty("has_hoe").GetBoolean()
            && options.GetProperty("floor").GetProperty("breach_dmg").GetInt32() == 36
            && options.GetProperty("hoe").GetProperty("hoe_dmg").GetInt32() == 0
            && fled.GetProperty("present").GetBoolean() && fled.GetProperty("cause").GetString() == "health"
            && HasAllowedBlocks(root, names), "v1 extended numeric facts and byte mask");
        var book = new MoveTacticBook();
        for (int i = 0; i < names.Length; ++i)
        {
            var block = (MoveTacticBlock)(i + 1);
            var reply = MoveTacticJson.ParseReply("{\"ok\":true,\"block\":\"" + names[i] + "\"}");
            book.RecordBlockFailed(block, "blocked", 10f);
            s.PrevBlock = book.LastFailedBlock;
            using var previous = JsonDocument.Parse(MoveTacticJson.SerializeRequest(in s));
            Check(AIMoveTactic.FirstBlock(AIMoveTactic.Bit(block)) == block && reply?.Block == block
                && previous.RootElement.GetProperty("recent").GetProperty("prev_block").GetString() == names[i]
                && book.HasRecentBlockFailure(block, 30f) && !book.HasRecentBlockFailure(block, 30.1f), "wire and failure memory " + names[i]);
        }
        Check(book.HasRecentBlockFailure(MoveTacticBlock.DetourDry, 20f), "later failures retain earlier block memory");
    }

    static void CheckMoveLocks()
    {
        var p = new MoveRunParams();
        var wait = new MoveRow { Kind = "wait", Key = "wait", ExKey = "wait" };
        var cont = new MoveRow { Kind = "continue", Key = "movehoe:1,0", Progress = true };
        var st = new MoveRunState(20);
        var f = new MoveRunFacts { Step = GoalKind.Explore, Now = 10, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.HoeFloor };
        var startHoe = st.Decide(new[] { wait }, f, p);
        Check(startHoe.StartMoveHoe && !startHoe.MoveHoeDest.HasValue, "exploration hoe start has no destination exemption");
        var home = new MoveRunFacts { Step = GoalKind.Home, Now = 10, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.HoeFloor, HasDest = true, DestX = 32, DestY = -5 };
        var homeHoe = new MoveRunState(23).Decide(new[] { wait }, home, p);
        Check(homeHoe.StartMoveHoe && homeHoe.MoveHoeDest.HasValue && homeHoe.MoveHoeDest.Value.Equals(new int2(32, -5)),
            "movement hoe carries the final home destination for live avoidance");
        f.Now++; f.RunningKey = cont.Key;
        Check(st.Decide(new[] { cont, wait }, f, p).Rule == "M-이동바닥괭이질계속", "hoe continues");
        f.Now++; f.Hp = 20; f.EnemyDist = f.EnemyDistWay = 3; f.OneHitNear = true;
        var retreat = new MoveRow { Kind = "retreat", Key = "retreat:0,0", ExKey = "retreat:0,0" };
        Check(st.Decide(new[] { cont, retreat, wait }, f, p).Index == 1, "retreat interrupts hoe");
        st = new MoveRunState(21);
        f = new MoveRunFacts { Step = GoalKind.Home, Now = 20, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.FledWait, MoveTacticFledSpotId = 7, HasDest = true, DestX = 40 };
        var waiting = st.Decide(new[] { wait }, f, p);
        Check(waiting.Rule == "M-도주구역대기" && !waiting.Nothing && st.LastDangerWaitTransient && st.LastDangerSpotId == 7
            && MoveTacticBook.FledWaitMaxSeconds == 15f, "transient wait does not report danger");
        f.Hp = 40; f.Now++;
        var food = new MoveRow { Kind = "eat", Key = "eat:fish", ExKey = "eat:fish", Heal = true, HealHp = 30 };
        Check(st.Decide(new[] { food, wait }, f, p).Index == 0, "healing interrupts fled wait");

        var way = new AIWayMemory();
        var spot = way.NoteFlight(12, 0, CombatFleeCause.Health, 1, FightSpotParams.Default);
        f = new MoveRunFacts { Step = GoalKind.Goto, Now = 20, Hp = 70, MaxHp = 100, HotLeft = 5f, Hunger = 100,
            HasDest = true, DestX = 40, Way = way, ActiveMoveTacticBlock = MoveTacticBlock.FledPush, MoveTacticFledSpotId = spot.Id };
        var dest = new MoveRunRow { Kind = "dig", Key = "dig:40,0", ExKey = "dig:40,0", Dest = true,
            Progress = true, X = 40, DestSteps = 40, DestWalls = 0, InHotZone = true, HotZoneSpotId = spot.Id };
        st = new MoveRunState(22);
        var start = st.Decide(new MoveRow[] { dest, wait }, f, p);
        f.RunningKey = dest.Key; f.Now++;
        cont.Key = dest.Key; cont.InHotZone = true; cont.HotZoneSpotId = spot.Id;
        var keep = st.Decide(new[] { cont, wait }, f, p);
        way.NoteFlight(28, 0, CombatFleeCause.Boss, 21, FightSpotParams.Default);
        f.Now++;
        var other = st.Decide(new[] { cont, wait }, f, p);
        Check(start.Index == 0 && keep.Index == 0 && other.Rule == StepScriptState.RuleDangerWait,
            $"push ignores only its own spot through continue: {start.Rule}, {keep.Rule}, {other.Rule}");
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
            FloorTickDmg = 12, FloorBreachDmg = 36,
            FloorRouteSteps = 31,
            DetourPresent = true, DetourConfirmed = true,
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

        var sDry = s; sDry.OtherDryExits = 2; sDry.DetourConfirmed = false;
        byte mDry = AIMoveTactic.ComputeAllowedMask(in sDry, false, false, false, false, true, false);
        var confirmed = sDry; confirmed.DetourConfirmed = true;
        byte full = AIMoveTactic.ComputeAllowedMask(in confirmed, false, false, false, false, true, false);
        Check(AIMoveTactic.HasBlock(mDry, MoveTacticBlock.SkipExit) && !AIMoveTactic.HasBlock(mDry, MoveTacticBlock.DetourDry)
            && !AIMoveTactic.HasBlock(full, MoveTacticBlock.SkipExit) && AIMoveTactic.HasBlock(full, MoveTacticBlock.DetourDry),
            "MT2e. confirmed detour and alternate exit are mutually exclusive");

        var sNoDry = s; sNoDry.OtherDryExits = 0; sNoDry.DetourPresent = false;
        var sUnconfFloor = s; sUnconfFloor.FloorPresent = true; sUnconfFloor.DetourConfirmed = false;
        var sConfFloor = s; sConfFloor.FloorPresent = true; sConfFloor.DetourConfirmed = true;
        Check(AIMoveTactic.CheckTrigger(in s, 0, 0, false, false, false) == MoveTacticTrigger.None
            && AIMoveTactic.CheckTrigger(in s, 1, 0, false, false, false) == MoveTacticTrigger.None
            && AIMoveTactic.CheckTrigger(in sNoDry, 1, 0, false, false, false) == MoveTacticTrigger.HazardExitBounce
            && AIMoveTactic.CheckTrigger(in sNoDry, 0, 1, false, false, false) == MoveTacticTrigger.HazardPathBlocked
            && AIMoveTactic.CheckTrigger(in sUnconfFloor, 0, 1, false, false, false) == MoveTacticTrigger.HazardPathBlocked
            && AIMoveTactic.CheckTrigger(in sConfFloor, 0, 1, false, false, false) == MoveTacticTrigger.None
            && AIMoveTactic.CheckTrigger(in s, 2, 0, false, false, false) == MoveTacticTrigger.HazardExitBounce
            && AIMoveTactic.CheckTrigger(in s, 0, 2, false, false, false) == MoveTacticTrigger.HazardPathBlocked
            && AIMoveTactic.CheckTrigger(in s, 0, 0, true, false, false) == MoveTacticTrigger.WallCapVsDetour
            && AIMoveTactic.CheckTrigger(in s, 0, 0, false, true, false) == MoveTacticTrigger.MoveOscillation
            && AIMoveTactic.CheckTrigger(in s, 0, 0, false, false, true) == MoveTacticTrigger.BlockFailedRetry,
            "MT2f. CheckTrigger classifies all 5 triggers, fires on 1 bounce when no dry alt or unconfirmed floor path exists, and returns None normally");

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
        bool gapBlocks = book.CheckAskGate(9, 50, 50, false, 0f, 114.5f) == MoveTacticAskGate.WaitGap;
        bool sameSpotBlocked = book.CheckAskGate(9, 21, 20, false, 0f, 115.1f) == MoveTacticAskGate.FuseSameSpot;
        bool movedUnblocked = book.CheckAskGate(9, 22, 20, false, 0f, 115.1f) == MoveTacticAskGate.Allowed;
        bool nextGoalUnblocked = book.CheckAskGate(10, 13, 20, false, 0f, 115.1f) == MoveTacticAskGate.Allowed;
        int idMoved = book.BeginRequest(115.1f, 9, "w1", "", 22, 20, MoveTacticTrigger.MoveOscillation, mask);
        book.TakeReply(new MoveTacticReply { Ok = true, AskId = idMoved, GoalRev = 9, Block = MoveTacticBlock.DetourDry, HoldSec = 6 }, 9, "w1", "", mask, 115.5f, out _, out _, out _);
        bool countResetOnMove = book.CallsAtSameSpot == 1 && book.LastCallX == 22 && book.LastCallY == 20 && book.CheckAskGate(9, 22, 20, false, 0f, 118.2f) == MoveTacticAskGate.Allowed;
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

        // CheckAskGate order & 5-call no-progress fuse (dest goalDist gain >=12 resets; explore max(|dx|,|dy|) >=12 resets; mode switch resets)
        book.Reset();
        bool offlineGate = book.CheckAskGate(20, 0, 0, true, 50f, 100f, bridgeUsable: false) == MoveTacticAskGate.BridgeOffline;
        for (int i = 0; i < MoveTacticBook.MaxCallsWithoutProgress; i++)
        {
            float t = 100f + i * 4f;
            int px = (i % 2 == 0) ? 0 : 10; // >8 tiles so CallsAtSameSpot resets each call while goalDist never drops by >=12
            int id = book.BeginRequest(t, 20, "w1", "", px, 0, MoveTacticTrigger.HazardExitBounce, mask, hasDest: true, goalDist: 50f - i * 2f);
            book.TakeReply(new MoveTacticReply { Ok = true, AskId = id, GoalRev = 20, Block = MoveTacticBlock.DetourDry, HoldSec = 6 }, 20, "w1", "", mask, t + 0.5f, out _, out _, out _);
        }
        bool fuseNoProgressDest = book.CallsAtSameSpot == 1 && book.CallsWithoutProgress == MoveTacticBook.MaxCallsWithoutProgress
            && book.CheckAskGate(20, 0, 0, true, 39f, 125f, bridgeUsable: true) == MoveTacticAskGate.FuseNoProgress;
        bool destProgressResets = book.CheckAskGate(20, 0, 0, true, 38f, 125f, bridgeUsable: true) == MoveTacticAskGate.Allowed;
        int idResetDest = book.BeginRequest(125f, 20, "w1", "", 0, 0, MoveTacticTrigger.HazardExitBounce, mask, hasDest: true, goalDist: 38f);
        book.TakeReply(new MoveTacticReply { Ok = true, AskId = idResetDest, GoalRev = 20, Block = MoveTacticBlock.DetourDry, HoldSec = 6 }, 20, "w1", "", mask, 125.5f, out _, out _, out _);
        bool destStreakReset = book.CallsWithoutProgress == 1 && Math.Abs(book.BestGoalDist - 38f) < 0.01f;
        bool waitGapGate = book.CheckAskGate(20, 0, 0, true, 38f, 126f, bridgeUsable: true) == MoveTacticAskGate.WaitGap;

        // Explore mode (!hasDest): oscillating between x=0 and x=10 (max delta 10 < 12) triggers FuseNoProgress on 6th call
        book.Reset();
        for (int i = 0; i < MoveTacticBook.MaxCallsWithoutProgress; i++)
        {
            float t = 200f + i * 4f;
            int px = (i % 2 == 0) ? 0 : 10;
            int id = book.BeginRequest(t, 21, "w1", "", px, 0, MoveTacticTrigger.MoveOscillation, mask, hasDest: false, goalDist: 0f);
            book.TakeReply(new MoveTacticReply { Ok = true, AskId = id, GoalRev = 21, Block = MoveTacticBlock.DetourDry, HoldSec = 6 }, 21, "w1", "", mask, t + 0.5f, out _, out _, out _);
        }
        bool fuseNoProgressExplore = book.CheckAskGate(21, 10, 0, false, 0f, 225f, bridgeUsable: true) == MoveTacticAskGate.FuseNoProgress;
        bool exploreMoveResets = book.CheckAskGate(21, 12, 0, false, 0f, 225f, bridgeUsable: true) == MoveTacticAskGate.Allowed;
        bool modeSwitchResets = book.CheckAskGate(21, 0, 0, true, 40f, 225f, bridgeUsable: true) == MoveTacticAskGate.Allowed;
        bool fuseBypassInitial = book.CanBypassReplanGapForFuse(21);
        book.NoteFuseReplanSent(21);
        bool fuseBypassBlockedSameRev = !book.CanBypassReplanGapForFuse(21);
        bool fuseBypassAllowedNextRev = book.CanBypassReplanGapForFuse(22);
        Check(offlineGate && fuseNoProgressDest && destProgressResets && destStreakReset && waitGapGate
            && fuseNoProgressExplore && exploreMoveResets && modeSwitchResets
            && fuseBypassInitial && fuseBypassBlockedSameRev && fuseBypassAllowedNextRev
            && MoveTacticBook.MaxCallsWithoutProgress == 5 && MoveTacticBook.ProgressGainTiles == 12f && MoveTacticBook.DetourDryExploreMaxSeconds == 25f,
            $"MT3g. CheckAskGate & 5-call no-progress fuse: offline={offlineGate}, fuseDest={fuseNoProgressDest}, destReset={destProgressResets}, streakReset={destStreakReset}, gap={waitGapGate}, fuseExp={fuseNoProgressExplore}, expMove={exploreMoveResets}, modeSwitch={modeSwitchResets}, fuseRev={fuseBypassInitial}/{fuseBypassBlockedSameRev}/{fuseBypassAllowedNextRev}");
    }

    static void CheckJsonRoundTripAndHoldClamp()
    {
        var s = SampleSnap();
        s.AllowedMask = AIMoveTactic.ComputeAllowedMask(in s, false, false, false, false, true, false);
        using var doc = JsonDocument.Parse(MoveTacticJson.SerializeRequest(in s));
        var req = doc.RootElement;
        var me = req.GetProperty("me");
        var options = req.GetProperty("options");
        var dig = options.GetProperty("dig");
        Check(req.GetProperty("v").GetInt32() == 1 && req.GetProperty("goal_rev").GetInt32() == 7
            && req.GetProperty("trigger").GetString() == "hazard_exit_bounce"
            && me.GetProperty("hp").GetInt32() == 252 && me.GetProperty("max_hp").GetInt32() == 300
            && options.GetProperty("floor").GetProperty("tiles").GetInt32() == 3
            && dig.GetProperty("walls").GetInt32() == 5 && dig.GetProperty("wall_cap").GetInt32() == 4
            && req.GetProperty("recent").GetProperty("prev_block").ValueKind == JsonValueKind.Null
            && HasAllowedBlocks(req, "detour_dry", "breach_floor", "dig_through", "replan_upper"),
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
        st.ClearHazardBouncesAndDefer(latestKey);
        Check(!st.TryGetDefer(latestKey, 17, out _) && st.HazardExitBounceCount(17, out _, out _) == 0
            && st.HazardPathBounceCount(17, out _) == 0, "hoe completion clears both bounce histories and exit defer");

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

        // 6) detour_dry priority, running travel retention, natural termination (dry open / no dry exit / wander)
        var stDirect = new MoveRunState(1);
        var dryFarDirect = new MoveRunRow { Kind = "destfarwalk", Key = "destfar:20,0", ExKey = "destfar:20,0", Progress = true, DestFar = true, DestFarFrontier = false, DestSteps = 45, DestDamageFloorTiles = 0, X = 20, Y = 0 };
        var contRow = new MoveRow { Kind = "continue", Key = "dig:20,0", ExKey = "dig:20,0" };
        // Running hazardous dest walk is dropped in favor of dry global direct walk
        var pickDirect = stDirect.Decide(new MoveRow[] { contRow, hazardDest, dryFarDirect }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 10f, X = 0f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            RunningKey = "dig:20,0", RunningRouteHasDamageFloor = true,
            ActiveMoveTacticBlock = MoveTacticBlock.DetourDry,
        }, P);
        bool directPreferred = pickDirect.Index == 2 && pickDirect.Rule == "M-먼목적지로" && pickDirect.DetourDryDirectStarted;

        // Running detour TravelSkill (no start explore rows offered) must keep M-탐험계속 instead of cutting into hazardous M-목적지로
        var stHold = new MoveRunState(1);
        var startPick = stHold.Decide(new MoveRow[] { hazardDest, dryExitRow }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 10f, X = 0f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.DetourDry,
        }, P);
        stHold.ConfirmExitPickApplied();
        var travelCont = new MoveRow { Kind = "continue", Key = "travel:2,0", ExKey = "travel:2,0" };
        var keepPick = stHold.Decide(new MoveRow[] { travelCont, hazardDest }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 15f, X = 1f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            RunningKey = "travel:2,0",
            ActiveMoveTacticBlock = MoveTacticBlock.DetourDry,
        }, P);
        bool travelKept = startPick.Index == 1 && keepPick.Index == 0 && keepPick.Rule == "M-탐험계속" && string.IsNullOrEmpty(keepPick.DetourDryFailedWhy);

        // When a dry route to dest opens mid-detour, immediately switch to M-목적지로 with DetourDrySucceeded=true
        var dryDest = new MoveRunRow { Kind = "dig", Key = "dig:20,0", ExKey = "dig:20,0", Progress = true, Dest = true, DestSteps = 12, DestWalls = 0, DestDamageFloorTiles = 0, X = 20, Y = 0 };
        var openPick = stHold.Decide(new MoveRow[] { travelCont, dryDest }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 17f, X = 3f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            RunningKey = "travel:2,0",
            ActiveMoveTacticBlock = MoveTacticBlock.DetourDry,
        }, P);
        bool dryOpened = openPick.Index == 1 && openPick.Rule == "M-목적지로" && openPick.DetourDrySucceeded;

        // When no dry exit exists (only hazard exit), do NOT pick hazardous M-목적지로 -> return M-마른우회종료 with DetourDryFailedWhy
        var stNoDry = new MoveRunState(1);
        var pickNoDry = stNoDry.Decide(new MoveRow[] { hazardDest, hazardExitRow, waitRow }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 10f, X = 0f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.DetourDry,
        }, P);
        bool noDryEnded = pickNoDry.Rule == "M-마른우회종료" && pickNoDry.DetourDryFailedWhy == "마른 우회 출구 없음" && pickNoDry.Index == 2;

        // WanderWatch remains active during detour_dry (without setting PreferDig) and ends with M-마른우회종료
        var stWander = new MoveRunState(1);
        var exW = new MoveRow { Kind = "explore", Key = "travel:3,0", ExKey = "exit:3,0", ExitMark = AIExploreJudge.ExitNew, Path = 5, X = 3, Y = 0, EntryDamageFloor = false };
        for (int i = 0; i < P.RepeatPicks; i++)
        {
            stWander.Decide(new MoveRow[] { exW, waitRow }, new MoveRunFacts
            {
                Step = GoalKind.Explore, Now = 10f + i, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
                ActiveMoveTacticBlock = MoveTacticBlock.DetourDry,
            }, P);
            stWander.ConfirmExitPickApplied();
            stWander.ClearCommit();
        }
        var pickWander = stWander.Decide(new MoveRow[] { exW, waitRow }, new MoveRunFacts
        {
            Step = GoalKind.Explore, Now = 15f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.DetourDry,
        }, P);
        bool wanderEnded = pickWander.Rule == "M-마른우회종료" && pickWander.DetourDryFailedWhy == "마른 우회 중 맴돌기 감지" && !stWander.PreferDig;

        Check(directPreferred && travelKept && dryOpened && noDryEnded && wanderEnded,
            $"MT8b. detour_dry direct/retain/natural-end: direct={directPreferred}, travelKept={travelKept}, dryOpened={dryOpened}, noDry={noDryEnded}, wander={wanderEnded}");

        // 7) Regression checks for Gate 2 fixes (1, 2, 3, 4, 6, 7)
        // (1) detour_dry blocks hazardous destFarDirect even when !hasFullInWindow
        var stHazDirect = new MoveRunState(1);
        var hazFarDirect = new MoveRunRow { Kind = "destfarwalk", Key = "destfar:20,0", ExKey = "destfar:20,0", Progress = true, DestFar = true, DestFarFrontier = false, DestSteps = 45, DestDamageFloorTiles = 3, X = 20, Y = 0 };
        var pickHazDirect = stHazDirect.Decide(new MoveRow[] { hazFarDirect, dryExitRow }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 10f, X = 0f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.DetourDry,
        }, P);
        bool hazDirectBlocked = pickHazDirect.Index == 1 && pickHazDirect.Rule != "M-먼목적지로";

        // (2) Fuse replan_upper bypasses ReplanGapSeconds once (rollback restores it), then blocks duplicate within gap
        var stFuse = new MoveRunState(1);
        stFuse.LastReplanAt = 100f;
        var fuseDrop = stFuse.Decide(new MoveRow[] { cleanDest }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 110f, X = 0f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.ReplanUpper, MoveTacticFuseReplan = true,
        }, P);
        stFuse.CancelPendingReplan();
        var fuse1 = stFuse.Decide(new MoveRow[] { cleanDest }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 111f, X = 0f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.ReplanUpper, MoveTacticFuseReplan = true,
        }, P);
        stFuse.MarkFollowReported("");
        var fuse2 = stFuse.Decide(new MoveRow[] { cleanDest }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 115f, X = 0f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.ReplanUpper, MoveTacticFuseReplan = true,
        }, P);
        bool fuseBypassOnce = fuseDrop.Replan && fuse1.Replan && fuse1.MoveTacticFuseReplan && !fuse2.Replan;

        // (3) WaitGap / MoveTacticInFlight waits instead of returning hazardous M-목적지로
        var stGapWait = new MoveRunState(1);
        var pickGapWait = stGapWait.Decide(new MoveRow[] { hazardDest, waitRow }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 10f, X = 0f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            MoveTacticInFlight = true,
        }, P);
        bool gapWaitsNotHaz = pickGapWait.Rule == "M-이동경계판정중" && pickGapWait.Index == 1;

        // (4) Pre-detour repeat oscillation history is cleared on new detour_dry activation
        var stPreOsc = new MoveRunState(1);
        var exOsc = new MoveRow { Kind = "explore", Key = "travel:3,0", ExKey = "exit:3,0", ExitMark = AIExploreJudge.ExitNew, Path = 5, X = 3, Y = 0, EntryDamageFloor = false };
        for (int i = 0; i < P.RepeatPicks; i++)
        {
            stPreOsc.Decide(new MoveRow[] { exOsc, waitRow }, new MoveRunFacts
            {
                Step = GoalKind.Explore, Now = 10f + i, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            }, P);
            stPreOsc.ConfirmExitPickApplied();
            stPreOsc.ClearCommit();
        }
        var pickAfterDetourStart = stPreOsc.Decide(new MoveRow[] { exOsc, waitRow }, new MoveRunFacts
        {
            Step = GoalKind.Explore, Now = 15f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.DetourDry, MoveTacticBlockStartedAt = 15f,
        }, P);
        bool preOscCleared = pickAfterDetourStart.Rule != "M-마른우회종료" && pickAfterDetourStart.Index == 0 && string.IsNullOrEmpty(pickAfterDetourStart.DetourDryFailedWhy);

        // (6) During detour_dry in Explore, dry side exit wins over held/directional farwalk
        var stFarDetour = new MoveRunState(1);
        var farRow = new MoveRow { Kind = "farwalk", Key = "far:100,0", ExKey = "far:100,0", Progress = true, X = 100, Y = 0 };
        var farFacts = new FarMoveFacts { Found = FarFound.Ready, Held = true, GoalAngle = true, GoalArrived = false, WalkLeft = 50 };
        var pickFarDetour = stFarDetour.Decide(new MoveRow[] { farRow, dryExitRow }, new MoveRunFacts
        {
            Step = GoalKind.Explore, Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            Far = farFacts,
            ActiveMoveTacticBlock = MoveTacticBlock.DetourDry, MoveTacticBlockStartedAt = 10f,
        }, P);
        bool farSkippedForDry = pickFarDetour.Index == 1 && pickFarDetour.Rule != "M-먼새땅으로";

        // (7) Partial dry route does NOT settle DetourDrySucceeded
        var stPartial = new MoveRunState(1);
        var partialDryDest = new MoveRunRow
        {
            Kind = "dig", Key = "dig:20,0", ExKey = "dig:20,0", Progress = true, Dest = true, DestSteps = 12, DestWalls = 0, DestDamageFloorTiles = 0, X = 20, Y = 0,
            Way = AIWayRules.FromPartial(12, new WayWalls(), 0f, 0, 0f, WayCut.WindowEdge, 15, 10f),
        };
        var pickPartial = stPartial.Decide(new MoveRow[] { partialDryDest }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 10f, X = 0f, Y = 0f, HasDest = true, DestX = 20f, DestY = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            ActiveMoveTacticBlock = MoveTacticBlock.DetourDry, MoveTacticBlockStartedAt = 10f,
        }, P);
        bool partialNotSucceeded = pickPartial.Index == 0 && !pickPartial.DetourDrySucceeded;

        Check(hazDirectBlocked && fuseBypassOnce && gapWaitsNotHaz && preOscCleared && farSkippedForDry && partialNotSucceeded,
            $"MT8c. Gate 2 fixes: hazDirect={hazDirectBlocked}, fuseOnce={fuseBypassOnce}, gapWait={gapWaitsNotHaz}, preOsc={preOscCleared}, farDry={farSkippedForDry}, partial={partialNotSucceeded}");
    }
}
