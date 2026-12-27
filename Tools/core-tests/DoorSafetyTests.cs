using System;
using System.Collections.Generic;

public static class DoorSafetyTests
{
    public static void Run()
    {
        PassageAxisAndOpen();
        ImmediateFailures();
        AutoTriggerPassAndTimeout();
        PassStallProgressAndCloseLeftOpen();
        CraftScriptDirectWatchStallAndClock();
        TailCloseSafetyNetAndFact();
        CraftScriptGiveMovingTrack();
        KeyLockedAndCircuitVisionRules();
    }

    static void PassageAxisAndOpen()
    {
        bool autoAxis = !AIDoorPass.PassageEastWest(DoorKind.Auto, 0)
            && AIDoorPass.PassageEastWest(DoorKind.Auto, 1);
        bool manualAxis = !AIDoorPass.PassageEastWest(DoorKind.Manual, 0)
            && !AIDoorPass.PassageEastWest(DoorKind.Manual, 1)
            && AIDoorPass.PassageEastWest(DoorKind.Manual, 2)
            && AIDoorPass.PassageEastWest(DoorKind.Manual, 3);
        bool lockedAxis = !AIDoorPass.PassageEastWest(DoorKind.KeyLocked, 0)
            && AIDoorPass.PassageEastWest(DoorKind.KeyLocked, 2);
        bool openByKind = !AIDoorPass.IsOpen(DoorKind.Auto, 1, false)
            && AIDoorPass.IsOpen(DoorKind.Auto, 0, true)
            && AIDoorPass.IsOpen(DoorKind.Manual, 1, false)
            && !AIDoorPass.IsOpen(DoorKind.Manual, 0, true)
            && !AIDoorPass.IsOpen(DoorKind.KeyLocked, 0, false)
            && AIDoorPass.IsOpen(DoorKind.KeyLocked, 0, true);
        Program.Check(autoAxis && manualAxis && lockedAxis && openByKind,
            $"DS1. passage axis & open truth by DoorKind (autoAxis={autoAxis} manualAxis={manualAxis} lockedAxis={lockedAxis} openByKind={openByKind})");
    }

    static void ImmediateFailures()
    {
        var sAuto = new DoorPassState { SafetyNet = true };
        AIDoorPass.Step(sAuto, DoorKind.Auto, 0f, 0f, 1f, 0f, -1.2f, 0f, open: false, pressDone: true, now: 0f);
        Program.Check(sAuto.phase == DoorPhase.Failed && sAuto.failKind == DoorFailKind.UnpoweredAuto,
            $"DS2a. unpowered closed auto door fails immediately at 0s ({sAuto.phase}, {sAuto.failKind}, '{sAuto.fail}')");

        var sLock = new DoorPassState { SafetyNet = true };
        AIDoorPass.Step(sLock, DoorKind.KeyLocked, 0f, 0f, 1f, 0f, -1.2f, 0f, open: false, pressDone: true, now: 0f);
        Program.Check(sLock.phase == DoorPhase.Failed && sLock.failKind == DoorFailKind.KeyLocked,
            $"DS2b. closed key-locked door fails immediately at 0s ({sLock.phase}, {sLock.failKind}, '{sLock.fail}')");

        var sLockOpen = new DoorPassState { SafetyNet = true };
        float mx = -1.2f, t = 0f;
        int presses = 0;
        for (int i = 0; i < 200 && sLockOpen.phase != DoorPhase.Done && sLockOpen.phase != DoorPhase.Failed; i++, t += 0.05f)
        {
            var o = AIDoorPass.Step(sLockOpen, DoorKind.KeyLocked, 0f, 0f, 1f, 0f, mx, 0f, open: true, pressDone: true, now: t);
            mx += o.mx * 0.2f;
            if (o.press) presses++;
        }
        Program.Check(sLockOpen.phase == DoorPhase.Done && presses == 0,
            $"DS2c. already-open key-locked door passes cleanly without presses ({sLockOpen.phase}, presses={presses})");
    }

    static void AutoTriggerPassAndTimeout()
    {
        var sTrig = new DoorPassState
        {
            SafetyNet = true,
            HasAutoTrigger = true,
            TriggerX = -1.0f,
            TriggerY = 0f,
            TriggerRadius = 0.55f,
        };
        float mx = -2.2f, my = 0f, t = 0f;
        bool open = false;
        int presses = 0;
        for (int i = 0; i < 300 && sTrig.phase != DoorPhase.Done && sTrig.phase != DoorPhase.Failed; i++, t += 0.05f)
        {
            if (Math.Abs(mx - (-1.0f)) <= 0.55f) open = true;
            var o = AIDoorPass.Step(sTrig, DoorKind.Auto, 0f, 0f, 1f, 0f, mx, my, open, pressDone: true, now: t);
            mx += o.mx * 0.2f;
            my += o.my * 0.2f;
            if (o.press) presses++;
        }
        Program.Check(sTrig.phase == DoorPhase.Done && presses == 0 && mx >= AIDoorPass.PastDoor,
            $"DS3a. proximity auto door approaches trigger, opens, and passes without pressing ({sTrig.phase}, mx={mx:F2}, presses={presses})");

        var sTrigFail = new DoorPassState
        {
            SafetyNet = true,
            HasAutoTrigger = true,
            TriggerX = -1.0f,
            TriggerY = 0f,
            TriggerRadius = 0.55f,
        };
        float failAt = -1f;
        for (int i = 0; i < 120 && sTrigFail.phase != DoorPhase.Done && sTrigFail.phase != DoorPhase.Failed; i++)
        {
            float now = i * 0.05f;
            AIDoorPass.Step(sTrigFail, DoorKind.Auto, 0f, 0f, 1f, 0f, -1.0f, 0f, open: false, pressDone: true, now: now);
            if (sTrigFail.phase == DoorPhase.Failed) failAt = now;
        }
        Program.Check(sTrigFail.phase == DoorPhase.Failed && sTrigFail.failKind == DoorFailKind.UnpoweredAuto && failAt >= 2.45f && failAt <= 2.65f,
            $"DS3b. proximity auto door fails with UnpoweredAuto after 2.5s without opening ({sTrigFail.phase}, {sTrigFail.failKind}, t={failAt:F2}s)");
    }

    static void PassStallProgressAndCloseLeftOpen()
    {
        var sStall = new DoorPassState { SafetyNet = true, phase = DoorPhase.Pass, startAt = 0f, stepAt = 0f };
        float stallAt = -1f;
        for (int i = 0; i < 60 && sStall.phase != DoorPhase.Done && sStall.phase != DoorPhase.Failed; i++)
        {
            float now = i * 0.1f;
            AIDoorPass.Step(sStall, DoorKind.Manual, 0f, 0f, 1f, 0f, -0.3f, 0f, open: true, pressDone: true, now: now);
            if (sStall.phase == DoorPhase.Failed) stallAt = now;
        }
        Program.Check(sStall.phase == DoorPhase.Failed && sStall.failKind == DoorFailKind.PassStalled && stallAt >= 2.95f && stallAt <= 3.25f,
            $"DS4a. Pass phase fails with PassStalled after 3s of no forward progress ({sStall.phase}, {sStall.failKind}, t={stallAt:F2}s)");

        var sSlow = new DoorPassState { SafetyNet = true, SkipClose = true, phase = DoorPhase.Pass, startAt = 0f, stepAt = 0f };
        float slowX = -0.5f;
        for (int i = 0; i < 80 && sSlow.phase != DoorPhase.Done && sSlow.phase != DoorPhase.Failed; i++)
        {
            float now = i * 0.1f;
            AIDoorPass.Step(sSlow, DoorKind.Manual, 0f, 0f, 1f, 0f, slowX, 0f, open: true, pressDone: true, now: now);
            slowX += 0.02f;
        }
        Program.Check(sSlow.phase == DoorPhase.Done && sSlow.failKind == DoorFailKind.None,
            $"DS4b. Pass phase with steady slow forward progress (>0.15 tiles/3s) completes cleanly ({sSlow.phase}, {sSlow.failKind})");

        var sCloseStall = new DoorPassState { SafetyNet = true, phase = DoorPhase.Close, startAt = 0f, stepAt = 0f };
        for (int i = 0; i < 60 && sCloseStall.phase != DoorPhase.Done && sCloseStall.phase != DoorPhase.Failed; i++)
            AIDoorPass.Step(sCloseStall, DoorKind.Manual, 0f, 0f, 1f, 0f, 0.2f, 0f, open: true, pressDone: true, now: i * 0.1f);
        Program.Check(sCloseStall.phase == DoorPhase.Done && sCloseStall.LeftOpen && sCloseStall.failKind == DoorFailKind.None,
            $"DS4c. Close window stall finishes Done with LeftOpen=true instead of Failing ({sCloseStall.phase}, LeftOpen={sCloseStall.LeftOpen}, '{sCloseStall.facts}')");

        var sClosePress = new DoorPassState { SafetyNet = true, phase = DoorPhase.Close, startAt = 0f, stepAt = 0f };
        bool pressDone = true;
        int closePresses = 0;
        for (int i = 0; i < 160 && sClosePress.phase != DoorPhase.Done && sClosePress.phase != DoorPhase.Failed; i++)
        {
            var o = AIDoorPass.Step(sClosePress, DoorKind.Manual, 0f, 0f, 1f, 0f, 0.63f, 0f, open: true, pressDone: pressDone, now: i * 0.05f);
            if (o.press) { closePresses++; pressDone = false; } else pressDone = true;
        }
        Program.Check(sClosePress.phase == DoorPhase.Done && sClosePress.LeftOpen && closePresses == AIDoorPass.MaxPresses && sClosePress.failKind == DoorFailKind.None,
            $"DS4d. Close after 2 unanswered presses finishes Done with LeftOpen=true ({sClosePress.phase}, LeftOpen={sClosePress.LeftOpen}, presses={closePresses})");
    }

    static void CraftScriptDirectWatchStallAndClock()
    {
        var P = CraftScriptParams.Default;

        // 5a. Look goal: WatchStalled escapes C-하던일계속 after 1 recovery and blocks with StepWhy.Stalled on repeat stall.
        var stLook = new CraftScriptState(1);
        string lookKey = "inventory:errand_look:3,5:0:-1:-1:1";
        var lookRow = new CraftRow { Kind = "inventory", Key = lookKey, ExKey = lookKey, Role = CraftRole.Direct };
        var lookCont = new CraftRow { Kind = "continue", Key = lookKey, ExKey = lookKey };

        var p0 = stLook.Decide(new List<CraftRow> { lookRow }, new CraftFacts
        {
            Step = GoalKind.Look, StepKey = "1:look", Now = 0f, Hp = 100, MaxHp = 100, Hunger = 80, TargetDist = 10f
        }, P);
        var p1 = stLook.Decide(new List<CraftRow> { lookCont }, new CraftFacts
        {
            Step = GoalKind.Look, StepKey = "1:look", Now = 5f, Hp = 100, MaxHp = 100, Hunger = 80,
            RunningKey = lookKey, DirectRunning = true, TargetDist = 10f, WatchStalled = true
        }, P);
        var p2 = stLook.Decide(new List<CraftRow> { lookCont }, new CraftFacts
        {
            Step = GoalKind.Look, StepKey = "1:look", Now = 16f, Hp = 100, MaxHp = 100, Hunger = 80,
            RunningKey = lookKey, DirectRunning = true, TargetDist = 10f, WatchStalled = true
        }, P);
        Program.Check(p0.Rule == "C8-상자보기" && !p1.Blocked && stLook.StallSteps == 2 && p2.Blocked && p2.BlockedKind == StepWhy.Stalled && p2.MoveBlocked,
            $"DS5a. Look with WatchStalled recovers once then blocks with StepWhy.Stalled and MoveBlocked=true (p0={p0.Rule}, p1={p1.Rule}, p2={p2.Rule}/{p2.BlockedKind}/move={p2.MoveBlocked})");

        // 5b. SortChest goal: progress clock escapes infinite C-하던일계속 even when WatchStalled is false.
        var stSort = new CraftScriptState(2);
        string sortKey = "inventory:errand_sort:3,5:0:-1:-1:1";
        var sortRow = new CraftRow { Kind = "inventory", Key = sortKey, ExKey = sortKey, Role = CraftRole.Direct };
        var sortCont = new CraftRow { Kind = "continue", Key = sortKey, ExKey = sortKey };
        stSort.Decide(new List<CraftRow> { sortRow }, new CraftFacts
        {
            Step = GoalKind.SortChest, StepKey = "2:sort", Now = 0f, Hp = 100, MaxHp = 100, Hunger = 80, TargetDist = 12f
        }, P);
        CraftPick sortEnd = null;
        float sortBlockedAt = -1f;
        for (float t = 5f; t <= 80f; t += 5f)
        {
            sortEnd = stSort.Decide(new List<CraftRow> { sortCont }, new CraftFacts
            {
                Step = GoalKind.SortChest, StepKey = "2:sort", Now = t, Hp = 100, MaxHp = 100, Hunger = 80,
                RunningKey = sortKey, DirectRunning = true, TargetDist = 12f, WatchStalled = false
            }, P);
            if (sortEnd.Blocked) { sortBlockedAt = t; break; }
        }
        Program.Check(sortEnd != null && sortEnd.Blocked && sortEnd.BlockedKind == StepWhy.Stalled && sortBlockedAt >= 55f && sortBlockedAt <= 65f,
            $"DS5b. SortChest without progress escapes C-하던일계속 via progress clock (blocked={sortEnd?.Blocked}, kind={sortEnd?.BlockedKind}, t={sortBlockedAt:F0}s)");

        // 5c. Look walking nearer never stalls across 80s.
        var stMove = new CraftScriptState(3);
        stMove.Decide(new List<CraftRow> { lookRow }, new CraftFacts
        {
            Step = GoalKind.Look, StepKey = "3:look", Now = 0f, Hp = 100, MaxHp = 100, Hunger = 80, TargetDist = 25f
        }, P);
        bool moveBlocked = false;
        for (float t = 5f; t <= 80f; t += 5f)
        {
            var pm = stMove.Decide(new List<CraftRow> { lookCont }, new CraftFacts
            {
                Step = GoalKind.Look, StepKey = "3:look", Now = t, Hp = 100, MaxHp = 100, Hunger = 80,
                RunningKey = lookKey, DirectRunning = true, TargetDist = 25f - t * 0.25f, WatchStalled = false
            }, P);
            if (pm.Blocked) { moveBlocked = true; break; }
        }
        Program.Check(!moveBlocked && stMove.StallSteps == 0,
            $"DS5c. Look making steady distance progress never stalls (blocked={moveBlocked}, stallSteps={stMove.StallSteps})");

        // 5d. Sleep (intentional wait) is excluded from movement clock / WatchStalled interruption.
        var stSleep = new CraftScriptState(4);
        string sleepKey = "sleep:2:1";
        var sleepRow = new CraftRow { Kind = "sleep", Key = sleepKey, ExKey = sleepKey, Role = CraftRole.Direct };
        var sleepCont = new CraftRow { Kind = "continue", Key = sleepKey, ExKey = sleepKey };
        stSleep.Decide(new List<CraftRow> { sleepRow }, new CraftFacts
        {
            Step = GoalKind.Sleep, StepKey = "4:sleep", Now = 0f, Hp = 100, MaxHp = 100, Hunger = 80
        }, P);
        bool sleepBlocked = false;
        for (float t = 5f; t <= 90f; t += 5f)
        {
            var ps = stSleep.Decide(new List<CraftRow> { sleepCont }, new CraftFacts
            {
                Step = GoalKind.Sleep, StepKey = "4:sleep", Now = t, Hp = 100, MaxHp = 100, Hunger = 80,
                RunningKey = sleepKey, DirectRunning = true, WatchStalled = true
            }, P);
            if (ps.Blocked) { sleepBlocked = true; break; }
        }
        Program.Check(!sleepBlocked && stSleep.StallSteps == 0,
            $"DS5d. Sleep is exempt from movement clock and WatchStalled escalation (blocked={sleepBlocked}, stallSteps={stSleep.StallSteps})");
    }

    static void TailCloseSafetyNetAndFact()
    {
        var oweUnanswered = new DoorOwe { door = (-4, -6) };
        AIBaseGuard.StartTail(oweUnanswered, false, -4f, -5.3f);
        bool safetyOn = oweUnanswered.st != null && oweUnanswered.st.SafetyNet;
        bool doneUnanswered = false;
        for (int i = 0; i < 200 && !doneUnanswered; i++)
            AIBaseGuard.TailStep(oweUnanswered, open: true, pressDone: true, -4f, -5.3f, i * 0.05f, out doneUnanswered);
        Program.Check(safetyOn && doneUnanswered && !oweUnanswered.door.HasValue && oweUnanswered.st.phase == DoorPhase.Done && oweUnanswered.st.LeftOpen
            && oweUnanswered.fact.Contains("열린 채 종료") && !oweUnanswered.fact.Contains("닫음")
            && oweUnanswered.factShape.Contains("열린 채 종료") && !oweUnanswered.factShape.Contains("닫음"),
            $"DS6a. StartTail enables SafetyNet and finishes unanswered close finitely as LeftOpen without false closed fact ('{oweUnanswered.fact}')");

        var oweStall = new DoorOwe { door = (-4, -6) };
        AIBaseGuard.StartTail(oweStall, false, -4f, -5.8f);
        bool doneStall = false;
        for (int i = 0; i < 160 && !doneStall; i++)
            AIBaseGuard.TailStep(oweStall, open: true, pressDone: true, -4f, -5.8f, i * 0.05f, out doneStall);
        Program.Check(doneStall && !oweStall.door.HasValue && oweStall.st.phase == DoorPhase.Done && oweStall.st.LeftOpen
            && oweStall.fact.Contains("열린 채 종료") && !oweStall.fact.Contains("닫음"),
            $"DS6b. StartTail window-stall finishes finitely as LeftOpen with factual open-ended note ('{oweStall.fact}')");

        var oweClosed = new DoorOwe { door = (-4, -6) };
        AIBaseGuard.StartTail(oweClosed, false, -4f, -5.3f);
        AIBaseGuard.TailStep(oweClosed, open: true, pressDone: true, -4f, -5.3f, 0f, out bool doneClosed);
        AIBaseGuard.TailStep(oweClosed, open: false, pressDone: true, -4f, -5.3f, 0.05f, out doneClosed);
        Program.Check(doneClosed && !oweClosed.door.HasValue && !oweClosed.st.LeftOpen && oweClosed.fact.StartsWith("지난 문 (-4,-6) 닫음"),
            $"DS6c. StartTail normal close records closed fact ('{oweClosed.fact}')");
    }

    static void CraftScriptGiveMovingTrack()
    {
        var P = CraftScriptParams.Default;
        var st = new CraftScriptState(7);
        string trackKey = "follow:host";
        var appRow = new CraftRow { Kind = "goto", Key = trackKey, ExKey = trackKey, Role = CraftRole.GiveApproach };
        var contRow = new CraftRow { Kind = "continue", Key = trackKey, ExKey = trackKey };

        var p0 = st.Decide(new List<CraftRow> { appRow }, new CraftFacts
        {
            Step = GoalKind.Give, StepKey = "7:give", Now = 0f, Hp = 100, MaxHp = 100, Hunger = 80,
            InBag = true, RecipientVisible = false, RecipientTrackable = true, TargetDist = 15f
        }, P);

        bool earlyBlocked = false;
        for (float t = 5f; t <= 40f; t += 5f)
        {
            var pt = st.Decide(new List<CraftRow> { contRow, appRow }, new CraftFacts
            {
                Step = GoalKind.Give, StepKey = "7:give", Now = t, Hp = 100, MaxHp = 100, Hunger = 80,
                InBag = true, RecipientVisible = false, RecipientTrackable = true, RunningKey = trackKey,
                TargetDist = 15f, WatchStalled = false
            }, P);
            if (pt.Blocked || st.StallSteps > 0) { earlyBlocked = true; break; }
        }

        var p46 = st.Decide(new List<CraftRow> { contRow, appRow }, new CraftFacts
        {
            Step = GoalKind.Give, StepKey = "7:give", Now = 46f, Hp = 100, MaxHp = 100, Hunger = 80,
            InBag = true, RecipientVisible = false, RecipientTrackable = true, RunningKey = trackKey,
            TargetDist = 15f, WatchStalled = false
        }, P);

        Program.Check(p0.Rule == "C7-수령자추적" && !earlyBlocked && st.StallSteps == 0
            && p46.Blocked && p46.BlockedKind == StepWhy.NoRecipient && p46.BlockedWhy.Contains("45초"),
            $"DS7. Give tracking a moving recipient is not cut early at 30s and ends at the 45s tracking limit (p0={p0.Rule}, early={earlyBlocked}, p46={p46.Rule}/{p46.BlockedKind}/'{p46.BlockedWhy}')");
    }

    static void KeyLockedAndCircuitVisionRules()
    {
        bool reinst0 = AIDoorPass.IsContainingObjectDoorOpen(0, 0, true);
        bool reinst2 = AIDoorPass.IsContainingObjectDoorOpen(2, 2, true);
        bool openLocked = AIDoorPass.IsOpen(DoorKind.KeyLocked, 0, reinst0);
        var s4805 = new DoorPassState { SafetyNet = true };
        AIDoorPass.Step(s4805, DoorKind.KeyLocked, 0f, 0f, 1f, 0f, -1.2f, 0f, open: openLocked, pressDone: true, now: 0f);
        Program.Check(!reinst0 && !reinst2 && !openLocked && s4805.phase == DoorPhase.Failed && s4805.failKind == DoorFailKind.KeyLocked,
            $"DS-W41a. reinstantiating key-locked door stays closed regardless of matching variation and fails immediately ({reinst0}/{reinst2}/{s4805.phase}/{s4805.failKind})");

        bool inplaceOpen = AIDoorPass.IsContainingObjectDoorOpen(1, 1, false);
        bool inplaceClosed = AIDoorPass.IsContainingObjectDoorOpen(0, 1, false);
        Program.Check(inplaceOpen && !inplaceClosed,
            $"DS-W41b. in-place containing-object door uses variation match ({inplaceOpen}/{inplaceClosed})");

        bool inViewBlocked = AIDoorPass.CanWalkTriggerReachTile(true, true, true, true);
        bool inViewClear = AIDoorPass.CanWalkTriggerReachTile(true, true, false, false);
        bool outViewKnown = AIDoorPass.CanWalkTriggerReachTile(false, false, false, true);
        bool outViewUnseen = AIDoorPass.CanWalkTriggerReachTile(false, true, false, false);
        Program.Check(!inViewBlocked && inViewClear && outViewKnown && !outViewUnseen,
            $"DS-W42b. trigger reach respects in-view object blocks and out-of-view observed walkability ({inViewBlocked}/{inViewClear}/{outViewKnown}/{outViewUnseen})");

        string edgeNote = AIDoorPass.FormatAutoCircuitNote(false, false, false, 0, 0, false, 0, 0, false, false, 0, 0, false, false, 0, 0, circuitStoppedAtViewEdge: true);
        string noPowerNote = AIDoorPass.FormatAutoCircuitNote(false, false, false, 0, 0, false, 0, 0, false, false, 0, 0, false, false, 0, 0, circuitStoppedAtViewEdge: false);
        string uncertainTrig = AIDoorPass.FormatAutoCircuitNote(false, false, false, 0, 0, true, 5, 6, unreachUncertain: true, false, 0, 0, false, false, 0, 0, false);
        string otherSideTrig = AIDoorPass.FormatAutoCircuitNote(false, false, false, 0, 0, true, 5, 6, unreachUncertain: false, false, 0, 0, false, false, 0, 0, false);
        Program.Check(edgeNote.Contains("시야 안에서 확인된 전원 없음(회로 탐색이 시야 경계에서 중단됨)")
            && noPowerNote.Contains("연결된 전원 없음")
            && uncertainTrig.Contains("근접 감지기 (5,6) 접근 불가(막힘 또는 미관측)")
            && otherSideTrig.Contains("근접 감지기 (5,6) 현재 쪽에서 도달 불가") && !otherSideTrig.Contains("반대쪽"),
            $"DS-W42c. circuit note distinguishes view-edge stop and blocked/unobserved trigger ({edgeNote} | {noPowerNote} | {uncertainTrig} | {otherSideTrig})");
    }
}
