using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public static class Program
{
    static int tests, failed;
    static World world = new World();
    static Entity player = new Entity();
    static void Check(bool ok, string name) { tests++; if (!ok) failed++; Console.WriteLine((ok ? "PASS " : "FAIL ") + name); }
    static int2 T(int x, int y) => new int2(x, y);

    static void Reset(string id)
    {
        AIAgent.Cur = new AIAgent(id);
        AIPlayerSpikeMod.WorldId = id;
        AIPlayerSpikeMod.Logs.Clear();
        AIBrain.Observations.Clear();
        AITileReader.Open.Clear();
        AIObjects.Blocked.Clear();
        AIObjects.Bodies = null;
        AIBodyPlans.Reset();
        AIEdge.Reset();
        AIBody.ResetDoorHarness();
        AIBody.Position = new float3(0, 0, 0);
        AIVision.Half = 20;
        Time.realtimeSinceStartup = 0;
    }

    static void SetupDoorCorridor(string id, int2 doorTile, bool hostDoor, int startX = 0, int endX = 5)
    {
        Reset(id);
        for (int x = startX; x <= endX; x++) AITileReader.Open.Add(T(x, 0));
        AIObjects.Blocked.Add(doorTile);
        AIEdge.Doors[doorTile] = new AIEdge.Door { id = ObjectID.None, kind = DoorKind.Manual, variation = 2 };
        if (hostDoor)
        {
            AIEdge.ExtraWalkDoor = p => p.Equals(doorTile);
            AIEdge.ExtraWalkDoorTiles = () => new[] { doorTile };
        }
        else
        {
            AIEdge.WalkDoors.Add(doorTile);
            AIEdge.MyDoorTiles.Add(doorTile);
        }
        AIBody.Position = new float3(startX, 0, 0);
    }

    // Applies one BodyInput frame to the simulated body and reactive door.
    static void ApplyBody(BodyInput bi, int2 doorTile, float dt, bool dropFirstPress, ref bool droppedOnce, List<int> pressIds, ref bool sawNudge, ref bool sawFace, ref bool sawMove, ref bool slotOk, int expectedSlot)
    {
        if (bi.slot != expectedSlot) slotOk = false;
        if (math.lengthsq(bi.face) > 1e-4f) sawFace = true;
        if (math.lengthsq(bi.move) > 1e-4f) sawMove = true;
        if (bi.nudge > 0) sawNudge = true;
        if (bi.usePress > 0 && bi.usePress > AIBody.UseAsked)
        {
            AIBody.UseAsked = bi.usePress;
            pressIds.Add(bi.usePress);
            if (dropFirstPress && !droppedOnce)
            {
                droppedOnce = true;
                AIBody.DroppedUses[bi.usePress] = "body dropped unsent press";
                AIBody.UseDone = bi.usePress;
            }
            else
            {
                AIBody.UseDone = bi.usePress;
                if (AIEdge.Doors.TryGetValue(doorTile, out var door))
                {
                    bool nowOpen = !AIDoorPass.IsOpen(door.variation);
                    door.variation = nowOpen ? 3 : 2;
                    if (nowOpen) AIObjects.Blocked.Remove(doorTile);
                    else AIObjects.Blocked.Add(doorTile);
                }
            }
        }
        if (math.lengthsq(bi.move) > 1e-4f)
        {
            float step = bi.nudge > 0 ? 0.08f : 3.0f * dt;
            float2 dir = math.normalize(bi.move);
            AIBody.Position += new float3(dir.x, 0f, dir.y) * step;
        }
    }

    static void RunObject(string id, float tolerance)
    {
        Reset(id);
        for (int x = 0; x <= 5; x++) AITileReader.Open.Add(T(x, 0));
        AIObjects.Blocked.Add(T(5, 0));
        var nav = new AIWalkStep();
        nav.Start(world, player, T(5, 0), tolerance, 0);
        Check(!AITravel.KnownWalkable(T(5, 0)), id + " target remains nonwalkable in observed memory");
        WalkStatus status = WalkStatus.Moving;
        BodyInput bi = default;
        for (int i = 1; i <= 80 && status == WalkStatus.Moving; i++)
        {
            Time.realtimeSinceStartup = i * .1f;
            status = nav.Step(world, player, Time.realtimeSinceStartup, out bi, holdSlot: -1);
            if (status == WalkStatus.Moving) AIBody.Position += new float3(bi.move.x, 0, bi.move.y) * .1f;
        }
        Check(status == WalkStatus.Arrived && AIBody.Position.x < 4.5f && AIBody.Position.x > 3, id + " actual walk driver reaches open approach without entering target footprint");
    }

    // Assertion 1 + 3: pre-press arriveNow vs post-press HoldsDoor -> Moving -> door closed -> Arrived (and re-approach if pushed out of reach),
    // plus full BodyInput transfer (face, initial/dropped/re-issued usePress, move, nudge, slot).
    static void TestDoorHoldAndInputTransfer()
    {
        // Part 1a: at the same position before first press (presses == 0), arriveNow=true arrives immediately without pressing.
        int2 door = T(2, 0);
        SetupDoorCorridor("door-prepress", door, hostDoor: false, startX: 0, endX: 4);
        var w0 = new AIWalkStep();
        w0.Start(world, player, T(4, 0), 0.45f, 0f);
        // Walk until in front of the door but before pressing (approach / pre-press).
        float t = 0f;
        for (int i = 1; i <= 40; i++)
        {
            t = i * 0.05f; Time.realtimeSinceStartup = t;
            var st = w0.Step(world, player, t, out var bi, arriveNow: false, holdSlot: 3);
            if (w0.InDoorStep && !w0.HoldsDoor) break;
            if (st == WalkStatus.Moving && math.lengthsq(bi.move) > 1e-4f)
                AIBody.Position += new float3(bi.move.x, 0f, bi.move.y) * 0.15f;
        }
        bool prePressInDoor = w0.InDoorStep && !w0.HoldsDoor;
        Time.realtimeSinceStartup = t + 0.05f;
        var stPre = w0.Step(world, player, Time.realtimeSinceStartup, out _, arriveNow: true, holdSlot: 3);
        Check(prePressInDoor && stPre == WalkStatus.Arrived && AIBody.UseAsked == 0,
            "H1/H2-1a: pre-press (presses=0) with arriveNow=true arrives immediately without opening door");

        // Part 1b + 3: let first press happen (and drop first press once to verify re-issue!), then assert arriveNow=true holds until closed.
        SetupDoorCorridor("door-hold-close", door, hostDoor: false, startX: 0, endX: 4);
        var w1 = new AIWalkStep();
        w1.Start(world, player, T(4, 0), 0.45f, 0f);
        var pressIds = new List<int>();
        bool droppedOnce = false, sawHoldMoving = false, sawFace = false, sawMove = false, sawNudge = false, slotOk = true;
        bool arrivedAfterClose = false;
        int holdFrames = 0;
        for (int i = 1; i <= 400; i++)
        {
            t = i * 0.05f; Time.realtimeSinceStartup = t;
            // After the dropped first press is re-issued, simulate entering work reach (arriveNow=true) while door is held.
            bool inWorkReach = (w1.HoldsDoor && pressIds.Count >= 2) || AIBody.Position.x >= 2.5f;
            var st = w1.Step(world, player, t, out var bi, arriveNow: inWorkReach, holdSlot: 3);
            if (st == WalkStatus.Moving && w1.HoldsDoor && inWorkReach) { sawHoldMoving = true; holdFrames++; }
            if (st == WalkStatus.Arrived)
            {
                arrivedAfterClose = !AIDoorPass.IsOpen(AIEdge.Doors[door].variation) && !w1.HoldsDoor && AIBody.Position.x >= 2.5f;
                break;
            }
            if (st == WalkStatus.Failed) break;
            ApplyBody(bi, door, 0.05f, dropFirstPress: true, ref droppedOnce, pressIds, ref sawNudge, ref sawFace, ref sawMove, ref slotOk, expectedSlot: 3);
        }
        bool reissued = pressIds.Count >= 3 && pressIds[0] == 1 && pressIds[1] == 2 && pressIds[2] == 3;
        bool holdLogged = AIPlayerSpikeMod.Logs.Exists(l => l.Contains("nav: door hold arrive"));
        Check(sawHoldMoving && holdFrames > 1 && arrivedAfterClose && holdLogged,
            $"H2-1b: HoldsDoor=true holds arriveNow=true ({holdFrames} frames) until door closes then Arrived");
        Check(reissued && sawFace && sawMove && sawNudge && slotOk,
            $"H1-3: door Moving BodyInput delivers face/move/nudge/slot=3 and press IDs with drop+reissue [{string.Join(",", pressIds)}]");

        // Part 1c: after door Done, if body is outside work reach (arriveNow=false), walk continues to re-approach instead of caching first reach.
        SetupDoorCorridor("door-reapproach", door, hostDoor: false, startX: 0, endX: 4);
        var w2 = new AIWalkStep();
        w2.Start(world, player, T(4, 0), 0.45f, 0f);
        bool passedDoor = false, continuedAfterDoor = false, reachedEnd = false;
        bool drop2 = false, fn2 = false, ff2 = false, fm2 = false, so2 = true;
        var pids2 = new List<int>();
        for (int i = 1; i <= 450; i++)
        {
            t = i * 0.05f; Time.realtimeSinceStartup = t;
            // Pretend reach was true while holding the door, then false after passing until x >= 3.6.
            bool reach = w2.HoldsDoor || AIBody.Position.x >= 3.6f;
            var st = w2.Step(world, player, t, out var bi, arriveNow: reach, holdSlot: -1);
            if (!passedDoor && AIPlayerSpikeMod.Logs.Exists(l => l.Contains("nav: through own door"))) passedDoor = true;
            if (passedDoor && st == WalkStatus.Moving && AIBody.Position.x < 3.6f) continuedAfterDoor = true;
            if (st == WalkStatus.Arrived) { reachedEnd = AIBody.Position.x >= 3.55f; break; }
            if (st == WalkStatus.Failed) break;
            ApplyBody(bi, door, 0.05f, dropFirstPress: false, ref drop2, pids2, ref fn2, ref ff2, ref fm2, ref so2, expectedSlot: -1);
        }
        Check(passedDoor && continuedAfterDoor && reachedEnd,
            "H2-1c: after door closes, reach is re-evaluated at current position (no cached reach; re-approaches target)");
    }

    // Assertion 2: HoldsDoor=true + bypassDoorWait=true -> Arrived immediately + OweHostDoor registered.
    static void TestBypassDoorWaitOwesHostDoor()
    {
        int2 door = T(2, 0);
        SetupDoorCorridor("door-bypass", door, hostDoor: true, startX: 0, endX: 4);
        var w = new AIWalkStep();
        w.Start(world, player, T(4, 0), 0.45f, 0f);
        bool drop = false, fn = false, ff = false, fm = false, so = true;
        var pids = new List<int>();
        float t = 0f;
        for (int i = 1; i <= 200; i++)
        {
            t = i * 0.05f; Time.realtimeSinceStartup = t;
            var st = w.Step(world, player, t, out var bi, arriveNow: false, bypassDoorWait: false, holdSlot: 1);
            ApplyBody(bi, door, 0.05f, dropFirstPress: false, ref drop, pids, ref fn, ref ff, ref fm, ref so, expectedSlot: 1);
            if (w.HoldsDoor && AIDoorPass.IsOpen(AIEdge.Doors[door].variation)) break;
        }
        bool wasHoldingOpen = w.HoldsDoor && AIDoorPass.IsOpen(AIEdge.Doors[door].variation);
        Time.realtimeSinceStartup = t + 0.05f;
        var stBypass = w.Step(world, player, Time.realtimeSinceStartup, out _, arriveNow: true, bypassDoorWait: true, holdSlot: 1);
        bool bypassLogged = AIPlayerSpikeMod.Logs.Exists(l => l.Contains("nav: door bypass arrive"));
        Check(wasHoldingOpen && stBypass == WalkStatus.Arrived && AIEdge.OwedHostDoors.Contains(door) && bypassLogged,
            "H2-2: HoldsDoor=true + bypassDoorWait=true returns Arrived immediately, registers OweHostDoor, and logs bypass arrive");
    }

    // Assertion 4 (N9-3): A actually owns DoorObsStep (HoldsDoor=true) -> B takes over DoorObsStep -> A.Stop() preserves B's obs.
    static void TestStopOwnershipClear()
    {
        int2 door = T(2, 0);
        SetupDoorCorridor("door-owner", door, hostDoor: false, startX: 0, endX: 4);
        var a = new AIWalkStep();
        var b = new AIWalkStep();
        a.Start(world, player, T(4, 0), 0.45f, 0f);
        b.Start(world, player, T(4, 0), 0.45f, 0f);
        float t = 0f;
        bool drop = false, fn = false, ff = false, fm = false, so = true;
        var pids = new List<int>();
        // Advance A until A actively holds the door (HoldsDoor=true) and owns DoorObsStep.
        for (int i = 1; i <= 150; i++)
        {
            t = i * 0.05f; Time.realtimeSinceStartup = t;
            var st = a.Step(world, player, t, out var bi, arriveNow: false, holdSlot: -1);
            if (a.HoldsDoor && AIBody.DoorObsStep != null) break;
            ApplyBody(bi, door, 0.05f, dropFirstPress: false, ref drop, pids, ref fn, ref ff, ref fm, ref so, expectedSlot: -1);
        }
        var aObs = AIBody.DoorObsStep;
        bool aOwned = a.HoldsDoor && aObs != null;
        // Now B enters its own door step and replaces DoorObsStep ownership.
        AIEdge.Doors[door].variation = 2;
        AIObjects.Blocked.Add(door);
        for (int i = 1; i <= 150; i++)
        {
            t += 0.05f; Time.realtimeSinceStartup = t;
            var st = b.Step(world, player, t, out var bi, arriveNow: false, holdSlot: -1);
            if (b.InDoorStep && AIBody.DoorObsStep != null && !ReferenceEquals(AIBody.DoorObsStep, aObs)) break;
            ApplyBody(bi, door, 0.05f, dropFirstPress: false, ref drop, pids, ref fn, ref ff, ref fm, ref so, expectedSlot: -1);
        }
        var bObs = AIBody.DoorObsStep;
        bool bReplaced = b.InDoorStep && bObs != null && !ReferenceEquals(bObs, aObs);
        int clearsBefore = AIBody.DoorObsClearCount;
        // Former owner A calls Stop(): must NOT clear B's active DoorObsStep!
        a.Stop();
        bool bKeptAfterAStop = bObs != null && ReferenceEquals(AIBody.DoorObsStep, bObs) && AIBody.DoorObsClearCount == clearsBefore;
        // Active owner B calls Stop(): clears its own obs exactly once, and second B.Stop() is a no-op.
        b.Stop();
        bool bClearedOwn = AIBody.DoorObsStep == null && AIBody.DoorObsClearCount == clearsBefore + 1;
        b.Stop();
        bool secondStopNoop = AIBody.DoorObsClearCount == clearsBefore + 1;
        Check(aOwned && bReplaced && bKeptAfterAStop && bClearedOwn && secondStopNoop,
            $"H3-4: A owned door ({aOwned}) -> B replaced obs ({bReplaced}) -> A.Stop keeps B obs ({bKeptAfterAStop}); B.Stop clears once ({bClearedOwn}/{secondStopNoop})");
    }

    // N1: Host door first opens -> without calling Step, external Stop() and non-restarting Start() register OweHostDoor once;
    // already-open host door (KeepOpen+LeftOpen) and Auto door register 0 times.
    static void TestExternalStopAndRestartOwesHostDoor()
    {
        int2 door = T(2, 0);
        void DriveToFirstPress(string id, DoorKind kind, int initVar, out AIWalkStep w, out float lastT)
        {
            SetupDoorCorridor(id, door, hostDoor: true, startX: 0, endX: 4);
            AIEdge.Doors[door].kind = kind;
            AIEdge.Doors[door].variation = initVar;
            if (AIDoorPass.IsOpen(initVar)) AIObjects.Blocked.Remove(door);
            w = new AIWalkStep();
            w.Start(world, player, T(4, 0), 0.45f, 0f);
            bool drop = false, fn = false, ff = false, fm = false, so = true;
            var pids = new List<int>();
            lastT = 0f;
            for (int i = 1; i <= 150; i++)
            {
                lastT = i * 0.05f; Time.realtimeSinceStartup = lastT;
                w.Step(world, player, lastT, out var bi, arriveNow: false, holdSlot: -1);
                if (kind == DoorKind.Manual && !AIDoorPass.IsOpen(initVar))
                {
                    if (bi.usePress > 0)
                    {
                        AIBody.UseAsked = bi.usePress;
                        AIBody.UseDone = bi.usePress;
                        break;
                    }
                }
                else if (w.HoldsDoor) break;
                ApplyBody(bi, door, 0.05f, dropFirstPress: false, ref drop, pids, ref fn, ref ff, ref fm, ref so, expectedSlot: -1);
            }
        }

        // 1. Manual closed host door: first opens on the frame external Stop() is called (no Step after open) -> owed exactly once.
        DriveToFirstPress("n1-stop", DoorKind.Manual, 2, out var wStop, out _);
        AIEdge.Doors[door].variation = 3;
        wStop.Stop();
        wStop.Stop();
        bool stopOwedOnce = AIEdge.OwedHostDoors.Count == 1 && AIEdge.OwedHostDoors[0].Equals(door);

        // 2. Manual closed host door: first opens on the frame non-restarting Start() is called (no Step after open) -> owed exactly once.
        DriveToFirstPress("n1-start", DoorKind.Manual, 2, out var wStart, out float tStart);
        AIEdge.Doors[door].variation = 3;
        wStart.Start(world, player, T(0, 0), 0.45f, tStart + 0.05f);
        bool startOwedOnce = AIEdge.OwedHostDoors.Count == 1 && AIEdge.OwedHostDoors[0].Equals(door);

        // 3. Host door already open from the start (KeepOpen && LeftOpen) -> Stop() owes 0 times.
        SetupDoorCorridor("n1-leftopen", door, hostDoor: true, startX: 0, endX: 4);
        AIEdge.Doors[door].variation = 3;
        // Force a path through door via OwnDoorToward/WayDoor (keep blocked in objects until door step enters Pass with open=true).
        AIObjects.Blocked.Add(door);
        var wLeft = new AIWalkStep();
        wLeft.Start(world, player, T(4, 0), 0.45f, 0f);
        float tL = 0f;
        bool dL = false, fnL = false, ffL = false, fmL = false, soL = true;
        var pL = new List<int>();
        for (int i = 1; i <= 150; i++)
        {
            tL = i * 0.05f; Time.realtimeSinceStartup = tL;
            wLeft.Step(world, player, tL, out var bi, arriveNow: false, holdSlot: -1);
            if (wLeft.HoldsDoor) break;
            ApplyBody(bi, door, 0.05f, dropFirstPress: false, ref dL, pL, ref fnL, ref ffL, ref fmL, ref soL, expectedSlot: -1);
        }
        wLeft.Stop();
        bool leftOpenZero = wLeft.Active == false && AIEdge.OwedHostDoors.Count == 0;

        // 4. Auto door -> Stop() owes 0 times.
        SetupDoorCorridor("n1-auto", door, hostDoor: true, startX: 0, endX: 4);
        AIEdge.Doors[door].kind = DoorKind.Auto;
        AIEdge.Doors[door].variation = 3;
        AIObjects.Blocked.Add(door);
        var wAuto = new AIWalkStep();
        wAuto.Start(world, player, T(4, 0), 0.45f, 0f);
        float tA = 0f;
        bool dA = false, fnA = false, ffA = false, fmA = false, soA = true;
        var pA = new List<int>();
        for (int i = 1; i <= 150; i++)
        {
            tA = i * 0.05f; Time.realtimeSinceStartup = tA;
            wAuto.Step(world, player, tA, out var bi, arriveNow: false, holdSlot: -1);
            if (wAuto.HoldsDoor) break;
            ApplyBody(bi, door, 0.05f, dropFirstPress: false, ref dA, pA, ref fnA, ref ffA, ref fmA, ref soA, expectedSlot: -1);
        }
        wAuto.Stop();
        bool autoZero = AIEdge.OwedHostDoors.Count == 0;

        Check(stopOwedOnce && startOwedOnce && leftOpenZero && autoZero,
            $"N1: external Stop/Start checks OweHostDoor once for newly opened host door (stop={stopOwedOnce} start={startOwedOnce}) and 0 for LeftOpen/Auto ({leftOpenZero}/{autoZero})");
    }

    // N5 + N9-1: Within tolerance + arriveNow=false + directOk -> zero stuck / nav-no-progress over 10s, directDir returned when directOk=true,
    // and HardSeconds(60) continues at 60.0s and fails Timeout at 60.1s.
    static void TestDirectStepNoStuckAndSeek60s()
    {
        Reset("n5-direct-wait");
        for (int x = 0; x <= 4; x++) AITileReader.Open.Add(T(x, 0));
        AIBody.Position = new float3(1.5f, 0f, 0f);
        var w = new AIWalkStep();
        w.Start(world, player, T(2, 0), 1.0f, 0f, StallPolicy.HardSeconds(60f));
        float2 directDir = new float2(1f, 0f);
        bool allMoving10s = true, blockedZeroMove = true;
        for (int i = 1; i <= 100; i++)
        {
            float t = i * 0.1f; Time.realtimeSinceStartup = t;
            var st = w.Step(world, player, t, out var bi, arriveNow: false, holdSlot: 0, directOk: () => false, directDir: directDir);
            if (st != WalkStatus.Moving) allMoving10s = false;
            if (math.lengthsq(bi.move) > 1e-4f) blockedZeroMove = false;
        }
        bool noStuck = w.StuckCount == 0 && !AIBrain.Observations.Exists(o => o.Contains("진전이 없었음"));

        Time.realtimeSinceStartup = 10.1f;
        var stDir = w.Step(world, player, 10.1f, out var biDir, arriveNow: false, holdSlot: 0, directOk: () => true, directDir: directDir);
        bool dirMatches = stDir == WalkStatus.Moving && math.distance(biDir.move, directDir) < 1e-4f;

        Time.realtimeSinceStartup = 60.0f;
        var st60 = w.Step(world, player, 60.0f, out var bi60, arriveNow: false, holdSlot: 0, directOk: () => true, directDir: directDir);
        bool okAt60 = st60 == WalkStatus.Moving && math.distance(bi60.move, directDir) < 1e-4f;

        Time.realtimeSinceStartup = 60.1f;
        var st601 = w.Step(world, player, 60.1f, out _, arriveNow: false, holdSlot: 0, directOk: () => true, directDir: directDir);
        bool failsAt601 = st601 == WalkStatus.Failed && w.FailCode == SkillEnd.Timeout;

        Check(allMoving10s && blockedZeroMove && noStuck && dirMatches && okAt60 && failsAt601,
            $"N5/N9-1: direct-step wait 10s has StuckCount={w.StuckCount} obs={AIBrain.Observations.Count} ({noStuck}), directOk->move ({dirMatches}), 60.0s Moving ({okAt60}), 60.1s Timeout ({failsAt601})");
    }

    // Rec 1: When first unsent press is dropped (presses 1->0) and caller is already in reach, arrive immediately without re-pressing.
    static void TestDroppedFirstPressArrivesWithoutReopen()
    {
        int2 door = T(2, 0);
        SetupDoorCorridor("rec1-drop-arrive", door, hostDoor: false, startX: 0, endX: 4);
        var w = new AIWalkStep();
        w.Start(world, player, T(4, 0), 0.45f, 0f);
        float t = 0f;
        bool drop = false, fn = false, ff = false, fm = false, so = true;
        var pids = new List<int>();
        int firstPress = 0;
        for (int i = 1; i <= 150; i++)
        {
            t = i * 0.05f; Time.realtimeSinceStartup = t;
            w.Step(world, player, t, out var bi, arriveNow: false, holdSlot: 2);
            if (bi.usePress > 0)
            {
                firstPress = bi.usePress;
                AIBody.UseAsked = bi.usePress;
                AIBody.DroppedUses[bi.usePress] = "dropped unsent";
                AIBody.UseDone = bi.usePress;
                break;
            }
            ApplyBody(bi, door, 0.05f, dropFirstPress: false, ref drop, pids, ref fn, ref ff, ref fm, ref so, expectedSlot: 2);
        }
        Time.realtimeSinceStartup = t + 0.05f;
        var st = w.Step(world, player, Time.realtimeSinceStartup, out var biAfter, arriveNow: true, holdSlot: 2);
        Check(firstPress == 1 && st == WalkStatus.Arrived && biAfter.usePress == 0 && AIBody.UseAsked == 1,
            $"Rec1: dropped unsent first press with arriveNow=true arrives immediately without re-opening door (st={st} usePress={biAfter.usePress} asked={AIBody.UseAsked})");
    }

    // Assertion 5: Host door first observed open on hard timeout boundary (within DoorPass SafetyNet) -> OweHostDoor runs BEFORE timeout exit,
    // plus boundary check: exact hardSeconds continues Moving, +0.1s expires with SkillEnd.Timeout.
    static void TestHardTimeoutAndHostOweOrder()
    {
        int2 door = T(2, 0);
        SetupDoorCorridor("door-timeout-owe", door, hostDoor: true, startX: 0, endX: 4);
        var w = new AIWalkStep();
        const float hardLimit = 3.0f;
        w.Start(world, player, T(4, 0), 0.45f, 0f, StallPolicy.HardSeconds(hardLimit));
        float t = 0f;
        bool drop = false, fn = false, ff = false, fm = false, so = true;
        var pids = new List<int>();
        // Walk until first press is issued on the host door, WITHOUT opening the door yet!
        bool pressIssued = false;
        for (int i = 1; i <= 150; i++)
        {
            t = i * 0.05f; Time.realtimeSinceStartup = t;
            var st = w.Step(world, player, t, out var bi, arriveNow: false, holdSlot: -1);
            if (bi.usePress > 0)
            {
                AIBody.UseAsked = bi.usePress;
                AIBody.UseDone = bi.usePress;
                pressIssued = true;
                break;
            }
            ApplyBody(bi, door, 0.05f, dropFirstPress: false, ref drop, pids, ref fn, ref ff, ref fm, ref so, expectedSlot: -1);
        }
        // At exact hardLimit with door still closed (inside DoorPass SafetyNet wait): must still be Moving.
        Time.realtimeSinceStartup = hardLimit;
        var stAt = w.Step(world, player, hardLimit, out _, arriveNow: false, holdSlot: -1);
        bool notOwedAtLimit = AIEdge.OwedHostDoors.Count == 0;
        // Now on the expiry frame (+0.1s), the door opens for the very first time!
        AIEdge.Doors[door].variation = 3;
        Time.realtimeSinceStartup = hardLimit + 0.1f;
        var stOver = w.Step(world, player, hardLimit + 0.1f, out _, arriveNow: false, holdSlot: -1);
        AIEdge.Events.Add($"end:{stOver}:{w.FailCode}");
        int oweIdx = AIEdge.Events.FindIndex(e => e == $"owe:{door.x},{door.y}");
        int endIdx = AIEdge.Events.FindIndex(e => e == "end:Failed:Timeout");
        bool doorNote = w.FailReason.Contains("문 통과 보류 중");
        Check(pressIssued && stAt == WalkStatus.Moving && notOwedAtLimit && stOver == WalkStatus.Failed && w.FailCode == SkillEnd.Timeout && oweIdx >= 0 && oweIdx < endIdx && doorNote,
            $"H3/H4-5: {hardLimit:F1}s continues, {hardLimit + 0.1f:F1}s fails Timeout with door note ({w.FailReason}), and OweHostDoor fires BEFORE timeout exit (events=[{string.Join(" -> ", AIEdge.Events)}])");
    }

    // Assertion 6 (K3): SearchNone, NavFail.NoWay (retry exhausted), DoorStep, Timeout evidence/reason/code/key.
    static void TestFailureClassification()
    {
        // 6a: NavFail.NoWay when retry exhausted (start=0, target=6, wall at x=4, no doors).
        Reset("fail-noway");
        for (int x = 0; x <= 6; x++) AITileReader.Open.Add(T(x, 0));
        AITileReader.Open.Remove(T(4, 0));
        var wNoWay = new AIWalkStep();
        wNoWay.Start(world, player, T(6, 0), 0.5f, 0f);
        Time.realtimeSinceStartup = 0.1f;
        var stNoWay = wNoWay.Step(world, player, 0.1f, out _);
        var wNoWayWords = wNoWay.Words("이동 실패: ");
        Check(stNoWay == WalkStatus.Failed && wNoWay.NavFail == NavFail.NoWay && wNoWay.FailCode == SkillEnd.NoPath && wNoWay.NoWay != null && wNoWayWords.NavFail == NavFail.NoWay && !string.IsNullOrEmpty(wNoWay.FailKey),
            $"K3-6a: retry-exhausted no path -> NavFail.NoWay, SkillEnd.NoPath, non-null NoWay ({wNoWay.FailReason})");

        // 6b: DoorStep failure (manual door closes while in Pass phase on near side -> AIDoorPass Fail).
        int2 door = T(2, 0);
        SetupDoorCorridor("fail-doorstep", door, hostDoor: false, startX: 0, endX: 4);
        var wDoor = new AIWalkStep();
        wDoor.Start(world, player, T(4, 0), 0.45f, 0f);
        bool drop = false, fn = false, ff = false, fm = false, so = true;
        var pids = new List<int>();
        float t = 0f;
        WalkStatus stDoor = WalkStatus.Moving;
        for (int i = 1; i <= 200; i++)
        {
            t = i * 0.05f; Time.realtimeSinceStartup = t;
            stDoor = wDoor.Step(world, player, t, out var bi, arriveNow: false, holdSlot: -1);
            if (stDoor == WalkStatus.Failed) break;
            if (AIDoorPass.IsOpen(AIEdge.Doors[door].variation) && AIBody.Position.x < door.x - 0.1f && wDoor.HoldsDoor)
            {
                // Slam door shut before AI crosses center -> triggers DoorPhase.Failed ("지나가기 전에 문이 닫힘").
                AIEdge.Doors[door].variation = 2;
                continue;
            }
            ApplyBody(bi, door, 0.05f, dropFirstPress: false, ref drop, pids, ref fn, ref ff, ref fm, ref so, expectedSlot: -1);
        }
        var wDoorWords = wDoor.Words("이동 실패: ");
        Check(stDoor == WalkStatus.Failed && wDoor.NavFail == NavFail.DoorStep && wDoor.FailCode == SkillEnd.NoPath && wDoor.NoWay == null && wDoorWords.NavFail == NavFail.DoorStep && wDoor.FailReason.Contains("지나가기 실패"),
            $"K3-6b: DoorStep failure -> NavFail.DoorStep, SkillEnd.NoPath, NoWay=null ({wDoor.FailReason})");

        // 6c: Hard timeout failure (open corridor, standing still past 60.0s).
        Reset("fail-timeout");
        for (int x = 0; x <= 6; x++) AITileReader.Open.Add(T(x, 0));
        var wTo = new AIWalkStep();
        wTo.Start(world, player, T(6, 0), 0.45f, 0f, StallPolicy.HardSeconds(60f));
        Time.realtimeSinceStartup = 60.0f;
        var st60 = wTo.Step(world, player, 60.0f, out _);
        Time.realtimeSinceStartup = 60.1f;
        var st601 = wTo.Step(world, player, 60.1f, out _);
        var wToWords = wTo.Words("설 칸까지 못 감: ");
        Check(st60 == WalkStatus.Moving && st601 == WalkStatus.Failed && wTo.NavFail == NavFail.None && wTo.FailCode == SkillEnd.Timeout && wTo.NoWay == null && wToWords.Reason == "설 칸까지 못 감: 60초 안에 못 감",
            $"K3-6c: hard timeout -> 60.0s Moving, 60.1s Failed Timeout, NavFail.None ({wToWords.Reason})");
    }

    // W3B-3: real AIWalkStep through AIFastWalkRunner — arriveNow without/with door hold, withNavTail: false vs true, and allowBlockedTarget false vs true.
    static void TestFastWalkRunnerDoorHoldAndNoNavTail()
    {
        int2 door = T(2, 0);

        // 1. Not holding door: arriveNow=true arrives immediately without touching door.
        SetupDoorCorridor("fw-arrive-immediate", door, hostDoor: false, startX: 0, endX: 4);
        var r0 = new AIFastWalkRunner();
        bool started0 = r0.Start(world, player, T(4, 0), "상자 chest:4,0", 1.6f, allowBlockedTarget: true, now: 0f, out _, out _);
        Time.realtimeSinceStartup = 0.05f;
        var res0 = r0.Step(world, player, 0.05f, arriveNow: true, holdSlot: -1, withNavTail: false);
        Check(started0 && !r0.HoldsDoor && res0.Status == WalkStatus.Arrived && !r0.Active && AIBody.UseAsked == 0,
            "W3B-3a: AIFastWalkRunner via real AIWalkStep with !HoldsDoor and arriveNow=true arrives immediately without pressing door");

        // 2. Holding door (HoldsDoor==true): arriveNow=true keeps Returning Moving (delivering door-closing input) until door closes, then Arrived.
        SetupDoorCorridor("fw-door-hold", door, hostDoor: false, startX: 0, endX: 4);
        var r1 = new AIFastWalkRunner();
        bool started1 = r1.Start(world, player, T(4, 0), "상자 chest:4,0", 1.6f, allowBlockedTarget: true, now: 0f, out _, out _);
        var pids = new List<int>();
        bool drop = false, fn = false, ff = false, fm = false, so = true;
        bool sawHoldMoving = false, arrivedAfterClose = false;
        int holdFrames = 0;
        for (int i = 1; i <= 400; i++)
        {
            float t = i * 0.05f; Time.realtimeSinceStartup = t;
            bool inReach = r1.HoldsDoor || AIBody.Position.x >= 2.5f;
            var res = r1.Step(world, player, t, arriveNow: inReach, holdSlot: -1, withNavTail: false);
            if (res.Status == WalkStatus.Moving && r1.HoldsDoor && inReach) { sawHoldMoving = true; holdFrames++; }
            if (res.Status == WalkStatus.Arrived)
            {
                arrivedAfterClose = !AIDoorPass.IsOpen(AIEdge.Doors[door].variation) && !r1.HoldsDoor && !r1.Active;
                break;
            }
            if (res.Status == WalkStatus.Failed) break;
            ApplyBody(res.Input, door, 0.05f, dropFirstPress: false, ref drop, pids, ref fn, ref ff, ref fm, ref so, expectedSlot: -1);
        }
        Check(started1 && sawHoldMoving && holdFrames > 1 && arrivedAfterClose,
            $"W3B-3b: AIFastWalkRunner via real AIWalkStep delays arriveNow=true ({holdFrames} frames) while HoldsDoor==true until door closes then Arrived");

        // 3. Failure with withNavTail: false vs true on blocked corridor through real AIWalkStep.
        Reset("fw-no-nav-tail");
        for (int x = 0; x <= 5; x++) AITileReader.Open.Add(T(x, 0));
        AITileReader.Open.Remove(T(3, 0)); // wall blocks path
        AIObjects.Blocked.Add(T(5, 0));    // target tile itself is occupied (chest)
        var rReject = new AIFastWalkRunner();
        bool blockedFalse = rReject.Start(world, player, T(5, 0), "목표", 0.45f, allowBlockedTarget: false, now: 0f, out _, out string rejectWhy);
        var rNoTail = new AIFastWalkRunner();
        bool blockedTrue = rNoTail.Start(world, player, T(5, 0), "상자 chest:5,0", 1.6f, allowBlockedTarget: true, now: 0f, out _, out _);
        Time.realtimeSinceStartup = 0.1f;
        var resNoTail = rNoTail.Step(world, player, 0.1f, arriveNow: false, holdSlot: -1, withNavTail: false);
        var carried = WalkFailWords.Carry(resNoTail.FailWords, resNoTail.FailWords?.Reason, "기억한 상자 chest:5,0로 가지 못함: 보이는 상자까지 걷지 못함: ");

        var rWithTail = new AIFastWalkRunner();
        rWithTail.Start(world, player, T(5, 0), "상자 chest:5,0", 1.6f, allowBlockedTarget: true, now: 0f, out _, out _);
        Time.realtimeSinceStartup = 0.2f;
        var resWithTail = rWithTail.Step(world, player, 0.2f, arriveNow: false, holdSlot: -1, withNavTail: true);

        bool noTailOk = resNoTail.Status == WalkStatus.Failed
            && resNoTail.FailEnd == SkillEnd.NoPath
            && resNoTail.FailWords != null
            && !resNoTail.FailWords.Reason.Contains(" (길찾기 ")
            && carried.Reason.StartsWith("기억한 상자 chest:5,0로 가지 못함: 보이는 상자까지 걷지 못함: ", StringComparison.Ordinal)
            && !carried.Reason.Contains(" (길찾기 ")
            && !carried.KeyFor(carried.Reason).Contains(" (길찾기 ")
            && carried.NavFail == NavFail.NoWay
            && carried.NoWay != null;
        bool withTailOk = resWithTail.Status == WalkStatus.Failed
            && resWithTail.FailWords != null
            && resWithTail.FailWords.Reason.Contains(" (길찾기 ");
        Check(!blockedFalse && !string.IsNullOrEmpty(rejectWhy) && blockedTrue && noTailOk && withTailOk,
            $"W3B-3c: AIFastWalkRunner real AIWalkStep allowBlockedTarget(false={blockedFalse}/true={blockedTrue}) and withNavTail(false={noTailOk}/true={withTailOk})");
    }

    // A room of 100 x 100 cut by a wall along y = 50, open only at its far left: from (90,45) to (90,55) is 10 tiles straight, 190 to walk.
    static void Hall(string id)
    {
        Reset(id);
        AIVision.Half = 120;
        for (int x = 0; x < 100; x++) for (int y = 0; y < 100; y++) if (y != 50 || x == 0) AITileReader.Open.Add(T(x, y));
        AIBody.Position = new float3(90, 0, 45);
        AITravel.ObserveView(world, player, true);
    }
    // One frame: the path worker, then the walk and its body.
    static WalkStatus Go(AIWalkStep nav, ref float t, out BodyInput bi, float dt = .05f)
    {
        t += dt; Time.realtimeSinceStartup = t;
        AIBodyPlans.Frame();
        var st = nav.Step(world, player, t, out bi);
        if (st == WalkStatus.Moving && math.lengthsq(bi.move) > 1e-4f) { var m = math.normalize(bi.move) * AIBody.WalkSpeed * dt; AIBody.Position += new float3(m.x, 0, m.y); }
        return st;
    }
    static WalkStatus Until(AIWalkStep nav, ref float t, Func<bool> stop, int frames = 4000)
    {
        var st = WalkStatus.Moving;
        for (int i = 0; i < frames && st == WalkStatus.Moving && !stop(); i++) st = Go(nav, ref t, out _);
        return st;
    }

    static void SearchOverFrames()
    {
        // a far way: the walk stands while it is searched, says so, lets no time pass, then walks it
        Hall("far"); AIBodyPlans.SpotCells = 32; AIBodyPlans.FrameCells = 25;
        var nav = new AIWalkStep(); float t = 0; nav.Start(world, player, T(90, 55), .5f, t);
        int waited = 0; bool still = true; var st = WalkStatus.Moving; BodyInput bi;
        do { st = Go(nav, ref t, out bi); if (nav.Searching) { waited++; still &= math.lengthsq(bi.move) == 0; } } while (st == WalkStatus.Moving && nav.Searching);
        float found = t; bool moving = st == WalkStatus.Moving && nav.PathTiles != null && nav.PathTiles.Count == 190 && nav.StuckCount == 0;
        st = Until(nav, ref t, () => false);
        Check(waited > 100 && still && moving && st == WalkStatus.Arrived && nav.StuckCount == 0, $"a way of 190 tiles searched over {waited} frames ({found:F0} s): the body stands meanwhile, no stall is counted, then it walks there ({st})");

        // no way: said only once every tile the walk can reach was looked at
        Hall("none"); AITileReader.Open.Remove(T(0, 50)); AIBodyPlans.SpotCells = 32; AIBodyPlans.FrameCells = 500;
        AIAgent.Cur = new AIAgent("none2"); AITravel.ObserveView(world, player, true);
        nav = new AIWalkStep(); t = 0; nav.Start(world, player, T(90, 55), .5f, t); int n = 0;
        do { st = Go(nav, ref t, out _); n++; } while (st == WalkStatus.Moving && n < 500);
        Check(st == WalkStatus.Failed && n >= 10 && nav.FailCode == SkillEnd.NoPath && AIBodyPlans.Running == 0, $"no way is said after the whole side was searched ({n} frames): {nav.FailReason}");

        // the target moves on every frame of the search, then stands: the walk still sets out, and ends at the last target with no further word
        Hall("moving"); AIBodyPlans.SpotCells = 32; AIBodyPlans.FrameCells = 100;
        nav = new AIWalkStep(); t = 0; nav.Start(world, player, T(90, 55), .5f, t); int set = -1; n = 0;
        for (; n < 400 && set < 0; n++) { nav.Retarget(world, T(90 - n % 9, 55), t); st = Go(nav, ref t, out bi); if (math.lengthsq(bi.move) > 0) set = n; }
        nav.Retarget(world, T(70, 60), t);
        st = Until(nav, ref t, () => false);
        Check(set > 0 && st == WalkStatus.Arrived && AIBody.TileOf(AIBody.Position).Equals(T(70, 60)), $"a target moving every frame: the walk sets out after {set} frames and arrives at the last one ({AIBody.TileOf(AIBody.Position)})");

        // a new target while walking: on along the old path until the new way is found
        Hall("walking"); nav = new AIWalkStep(); t = 0; nav.Start(world, player, T(20, 45), .5f, t);
        Until(nav, ref t, () => AIBody.Position.x < 80);
        AIBodyPlans.SpotCells = 32; AIBodyPlans.FrameCells = 60; nav.Retarget(world, T(90, 55), t);
        bool stood = false; int on = 0; float x0 = AIBody.Position.x;
        while (AIBodyPlans.Running > 0 || on == 0) { Go(nav, ref t, out bi); on++; stood |= nav.Searching || math.lengthsq(bi.move) == 0; if (on > 400) break; }
        float walked = x0 - AIBody.Position.x; st = Until(nav, ref t, () => false);
        Check(!stood && on > 10 && walked > 2 && st == WalkStatus.Arrived && nav.StuckCount == 0 && AIBody.TileOf(AIBody.Position).Equals(T(90, 55)), $"re-aimed on the way: {walked:F0} tiles further along the old path over the {on} frames of the search, then on the new way to its end");

        // pushed off while the way is searched: the found way is joined from where the body is, not searched again
        Hall("pushed"); AIBodyPlans.SpotCells = 32; AIBodyPlans.FrameCells = 100;
        nav = new AIWalkStep(); t = 0; nav.Start(world, player, T(90, 55), .5f, t);
        for (int i = 0; i < 20; i++) { Go(nav, ref t, out _); AIBody.Position += new float3(.2f, 0, -.3f); }
        bool searching = nav.Searching; st = Until(nav, ref t, () => !nav.Searching); int begun = AIBodyPlans.Begun; bool ok = st == WalkStatus.Moving;
        st = Until(nav, ref t, () => false);
        Check(searching && ok && begun <= 3 && st == WalkStatus.Arrived, $"pushed 7 tiles off during the search: one search and the joining ({begun} begun), then there ({st})");

        // the target keeps moving where no way leads: the walk still ends as no way, though every tick re-aims it (with a door near as well)
        foreach (bool door in new[] { false, true })
        {
            Hall(door ? "beyond-door" : "beyond"); AITileReader.Open.Remove(T(0, 50)); AIAgent.Cur = new AIAgent(door ? "beyond2" : "beyond1"); AITravel.ObserveView(world, player, true);
            if (door) { AIEdge.Doors[T(80, 45)] = new AIEdge.Door { id = ObjectID.None, kind = DoorKind.Manual, variation = 2 }; AIEdge.WalkDoors.Add(T(80, 45)); AIObjects.Blocked.Add(T(80, 45)); }
            nav = new AIWalkStep(); t = 0; nav.Start(world, player, T(85, 45), .5f, t); Until(nav, ref t, () => AIBody.Position.x < 87);   // on the way already
            AIBodyPlans.SpotCells = 32; AIBodyPlans.FrameCells = 60; st = WalkStatus.Moving;
            for (n = 0; n < 4000 && st == WalkStatus.Moving; n++) { nav.Retarget(world, T(60 + n % 30, 60), t); st = Go(nav, ref t, out _); }
            Check(st == WalkStatus.Failed && nav.FailCode == SkillEnd.NoPath && AIBodyPlans.Running == 0, $"a target moving where no way leads{(door ? ", a closed door near" : "")}: no way after {n} frames ({st})");
        }

        // a near door walled in on every side, a far one that leads on: the far one is found over frames and gone through
        Reset("two-doors"); AIVision.Half = 40;
        for (int x = 0; x <= 20; x++) for (int y = 0; y <= 20; y++) if (x != 10 && math.abs(x - 7) + math.abs(y - 3) != 1) AITileReader.Open.Add(T(x, y));
        foreach (var d in new[] { T(7, 3), T(10, 18) }) { AIEdge.Doors[d] = new AIEdge.Door { id = ObjectID.None, kind = DoorKind.Manual, variation = 2 }; AIEdge.WalkDoors.Add(d); AIEdge.MyDoorTiles.Add(d); AIObjects.Blocked.Add(d); AITileReader.Open.Add(d); }
        AIBody.Position = new float3(5, 0, 3); AITravel.ObserveView(world, player, true); AIBodyPlans.SpotCells = 8; AIBodyPlans.FrameCells = 20;
        nav = new AIWalkStep(); t = 0; nav.Start(world, player, T(18, 3), .5f, t); bool near2 = false; st = WalkStatus.Moving;
        for (n = 0; n < 3000 && st == WalkStatus.Moving && !near2; n++) { st = Go(nav, ref t, out _); near2 = math.distance(AIBody.Position.xz, new float2(9, 18)) < 1.6f; }
        Check(near2 && st == WalkStatus.Moving, $"two doors, only the far one leads on: the walk goes to it ({AIBody.TileOf(AIBody.Position)}, {st} {nav.FailReason})");

        // the old path ends before the new way is found: the body waits there with no stall counted and the search is not begun again
        Hall("ended"); nav = new AIWalkStep(); t = 0; nav.Start(world, player, T(86, 45), .5f, t); Until(nav, ref t, () => AIBody.Position.x < 88);
        AIBodyPlans.SpotCells = 32; AIBodyPlans.FrameCells = 20; int before = AIBodyPlans.Begun; nav.Retarget(world, T(90, 55), t); int waits = 0;
        for (n = 0; n < 2000 && (n == 0 || AIBodyPlans.Running > 0); n++) { Go(nav, ref t, out _); if (nav.Searching) waits++; }
        int more = AIBodyPlans.Begun - before; int stucks = nav.StuckCount; st = Until(nav, ref t, () => false);
        Check(waits > 60 && more <= 2 && stucks == 0 && st == WalkStatus.Arrived, $"the old path ended {waits} frames ({waits * .05f:F0} s) before the new way was found: waited there ({more} searches, {stucks} stalls), then there ({st})");

        // the body goes on moving while it is being joined to the found path
        Hall("drifting"); AIBodyPlans.SpotCells = 1; AIBodyPlans.FrameCells = 400;
        nav = new AIWalkStep(); t = 0; nav.Start(world, player, T(90, 55), .5f, t); bool gap = false;
        for (n = 0; n < 200 && (nav.PathTiles == null || n < 5); n++) { Go(nav, ref t, out _); if (n < 60) { AIBody.Position += new float3(-.25f, 0, 0); if (n > 40) AIBodyPlans.FrameCells = 12; } }
        if (nav.PathTiles != null && nav.PathTiles.Count > 0) { var at = AIBody.TileOf(AIBody.Position); var p0 = nav.PathTiles[0]; gap = math.abs(at.x - p0.x) + math.abs(at.y - p0.y) > 2; }
        st = Until(nav, ref t, () => false);
        Check(!gap && st == WalkStatus.Arrived && nav.StuckCount == 0, $"a body drifting while it is joined to the path: the path begins where it is ({st})");

        // stopped or started again during a search: nothing is left running
        Hall("stopped"); AIBodyPlans.SpotCells = 32; AIBodyPlans.FrameCells = 25;
        nav = new AIWalkStep(); t = 0; nav.Start(world, player, T(90, 55), .5f, t); Go(nav, ref t, out _); int r1 = AIBodyPlans.Running; nav.Stop(); int r2 = AIBodyPlans.Running;
        nav.Start(world, player, T(90, 55), .5f, t); Go(nav, ref t, out _); nav.Start(world, player, T(85, 45), .5f, t); int r3 = AIBodyPlans.Running; st = Until(nav, ref t, () => false);
        Check(r1 == 1 && r2 == 0 && r3 == 0 && !nav.Searching && st == WalkStatus.Arrived, $"a search goes with its walk ({r1} → stopped {r2}, started again {r3})");

        // a body on the next tile: round it by the side that leads on, asked over frames; in a lane one tile wide it is waited for, then failed
        foreach (bool lane in new[] { false, true })
        {
            Reset(lane ? "lane" : "body"); for (int x = 0; x <= 12; x++) for (int y = lane ? 0 : -3; y <= (lane ? 0 : 3); y++) AITileReader.Open.Add(T(x, y));
            AIBodyPlans.SpotCells = 1; AIBodyPlans.FrameCells = 3; Unity.Entities.EntityQuery.Physics = true;
            nav = new AIWalkStep(); t = 0; nav.Start(world, player, T(10, 0), .5f, t);
            AIObjects.Bodies = p => p.Equals(T(4, 0)); bool sidestep = false; n = 0; st = WalkStatus.Moving;
            for (; n < 3000 && st == WalkStatus.Moving; n++)
            {
                var was = AIBody.Position; st = Go(nav, ref t, out _);
                if (AIBody.TileOf(AIBody.Position).Equals(T(4, 0))) AIBody.Position = was;   // the body does not let us through
                sidestep |= math.abs(AIBody.Position.z) > .6f;
            }
            Unity.Entities.EntityQuery.Physics = false;
            Check(lane ? st == WalkStatus.Failed && !sidestep : st == WalkStatus.Arrived && sidestep, $"a body in the way, {(lane ? "a lane one tile wide: waited for, then failed" : "open ground: sidestepped")} ({st}: {nav.FailReason})");
        }
    }

    public static void Main()
    {
        SearchOverFrames();
        RunObject("store", 1.6f);
        RunObject("take", 1.6f);
        RunObject("break", 1.2f);
        Reset("wall");
        for (int x = 0; x <= 6; x++) AITileReader.Open.Add(T(x, 0));
        AITileReader.Open.Remove(T(4, 0));
        AIObjects.Blocked.Add(T(6, 0));
        var nav = new AIWalkStep();
        nav.Start(world, player, T(6, 0), 2.5f, 0);
        var status = nav.Step(world, player, .1f, out var bi);
        Check(status == WalkStatus.Failed && bi.move.Equals(float2.zero), "tolerance cannot create approach through intervening wall");

        Reset("already-near-wall");
        AITileReader.Open.UnionWith(new[] { T(0, 0), T(2, 0) });
        AIObjects.Blocked.Add(T(2, 0));
        nav = new AIWalkStep();
        nav.Start(world, player, T(2, 0), 2.5f, 0);
        status = nav.Step(world, player, .1f, out bi);
        Check(status != WalkStatus.Arrived, "already inside numeric tolerance does not claim arrival through wall");

        Reset("corner-wall");
        AITileReader.Open.UnionWith(new[] { T(0, 0), T(1, 0), T(1, 1), T(2, 1), T(2, 2) });
        AIObjects.Blocked.Add(T(2, 2));
        AITravel.ObserveView(world, player, true);
        var diagonal = new WalkPlanSearch(AITravel.WalkTryOf(T(0, 0), T(2, 2), null, 1.6f)); diagonal.Step(int.MaxValue);
        var route = diagonal.Path?.ConvertAll(AITravel.Tile);
        Check(route != null && route[route.Count - 1].Equals(T(2, 1)), "blocked diagonal approach selects real adjacent open face");

        Reset("area-exits");
        AIVision.Half = 10f;
        for (int x = -3; x <= 3; x++) for (int y = -3; y <= 3; y++) AITileReader.Open.Add(T(x, y));
        for (int x = 4; x <= 12; x++) AITileReader.Open.Add(T(x, 0));
        for (int x = -12; x <= -4; x++) AITileReader.Open.Add(T(x, 0));
        AITravel.ObserveView(world, player, true);
        var areaCands = AITravel.Compose(world, player, new AIObservation { pos = AIBody.Position }, new List<AICandidate>());
        Check(areaCands.Count >= 2 && areaCands.TrueForAll(c => c.kind == "explore" && !string.IsNullOrEmpty(c.exploreDirection)
            && c.exploreMouth != null && c.exploreMouth.Length >= 3 && c.exploreMouth.Length % 3 == 0)
            && areaCands.Exists(c => c.tile.x > 0) && areaCands.Exists(c => c.tile.x < 0),
            "Compose keeps the observed exits on both sides and populates each exit's direction and mouth cells");

        TestDoorHoldAndInputTransfer();
        TestBypassDoorWaitOwesHostDoor();
        TestStopOwnershipClear();
        TestExternalStopAndRestartOwesHostDoor();
        TestDirectStepNoStuckAndSeek60s();
        TestDroppedFirstPressArrivesWithoutReopen();
        TestHardTimeoutAndHostOweOrder();
        TestFailureClassification();
        TestFastWalkRunnerDoorHoldAndNoNavTail();
        TestGuardBreachDoorOptions();

        Console.WriteLine($"Navigator production checks: {tests - failed}/{tests}");
        Environment.ExitCode = failed;
    }

    // K14 & KT (C1): Real AIWalkStep door options behavior — _doorsDone lock, _blockedDoors cache+path invalidation,
    // unsent press cancellation on mid-step block, mustPassDoor steering, and SkipClose own-door suppression.
    static void TestGuardBreachDoorOptions()
    {
        // (1) mustPassDoor + _doorsDone lock + SkipClose suppression + Retarget preservation:
        //     Even within tolerance before passing the door, Arrived is locked until DoorPhase.Done adds to _doorsDone.
        {
            int2 door = T(2, 0);
            SetupDoorCorridor("gb-mustpass-skipclose", door, hostDoor: false, startX: 1, endX: 4);
            AIBody.SuppressedOwnDoor = null; AIBody.SuppressedOwnDoorActive = false; AIBody.DoorUseCancelledCount = 0;
            var w = new AIWalkStep();
            w.ConfigureDoorOptions(skipCloseForTile: t => t.Equals(door), failOnUnopenedDoor: true, blockedDoors: null, mustPassDoor: door);
            w.Start(world, player, T(2, 0), 2.5f, 0f); // numeric tolerance covers target, but mustPassDoor locks arrival
            var st0 = w.Step(world, player, 0.05f, out var bi0);
            bool lockedBeforePass = st0 == WalkStatus.Moving;

            bool dropped = false, sawNudge = false, sawFace = false, sawMove = false, slotOk = true;
            var presses = new List<int>();
            bool sawSuppressed = false, retargeted = false, arrivedAfterPass = false;
            for (int i = 2; i <= 160; i++)
            {
                float now = i * 0.05f; Time.realtimeSinceStartup = now;
                var st = w.Step(world, player, now, out var bi, holdSlot: 1);
                if (AIBody.SuppressedOwnDoor.HasValue && AIBody.SuppressedOwnDoor.Value.Equals(door)) sawSuppressed = true;
                if (st == WalkStatus.Arrived) { arrivedAfterPass = true; break; }
                if (st == WalkStatus.Failed) break;
                ApplyBody(bi, door, 0.05f, false, ref dropped, presses, ref sawNudge, ref sawFace, ref sawMove, ref slotOk, 1);
                if (!retargeted && AIBody.Position.x > 2.6f && !w.InDoorStep)
                {
                    retargeted = true;
                    w.Retarget(world, T(4, 0), now);
                }
            }
            bool doorRemainedOpen = AIDoorPass.IsOpen(AIEdge.Doors[door].variation);
            Check(lockedBeforePass && sawSuppressed && doorRemainedOpen && arrivedAfterPass && AIBody.Position.x >= 2.5f && !AIBody.SuppressedOwnDoorActive,
                "K14/KT-C1 (1): mustPassDoor locks arrival before Done, SkipClose leaves non-base door open with suppression, Retarget preserves _doorsDone");
        }

        // (2) Mid-step door block invalidates cached path/shortcuts immediately and cancels unsent usePress.
        {
            int2 door = T(2, 0);
            SetupDoorCorridor("gb-blocked-door-cancel", door, hostDoor: false, startX: 0, endX: 4);
            AIBody.DoorUseCancelledCount = 0;
            var w = new AIWalkStep();
            w.ConfigureDoorOptions(skipCloseForTile: null, failOnUnopenedDoor: true, blockedDoors: null, mustPassDoor: door);
            w.Start(world, player, T(4, 0), 0.5f, 0f);
            bool enteredDoorStep = false;
            float t = 0f;
            for (int i = 1; i <= 60; i++)
            {
                t = i * 0.05f; Time.realtimeSinceStartup = t;
                var st = w.Step(world, player, t, out var bi);
                if (w.InDoorStep) { enteredDoorStep = true; break; }
                if (st != WalkStatus.Moving) break;
                if (math.lengthsq(bi.move) > 1e-4f) AIBody.Position += new float3(math.normalize(bi.move).x, 0f, math.normalize(bi.move).y) * 0.15f;
            }
            // Block the door mid-step: next Step must fail immediately, cancel unsent press, and emit usePress == 0.
            w.ConfigureDoorOptions(skipCloseForTile: null, failOnUnopenedDoor: true, blockedDoors: new[] { door }, mustPassDoor: null);
            var stBlocked = w.Step(world, player, t + 0.05f, out var biBlocked);
            Check(enteredDoorStep && stBlocked == WalkStatus.Failed && w.FailedDoorTile.HasValue && w.FailedDoorTile.Value.Equals(door)
                && biBlocked.usePress == 0 && AIBody.DoorUseCancelledCount >= 1,
                "K14/KT-C1 (2): blocking door mid-step fails immediately, cancels unsent press, and emits usePress=0");
        }

        // (3) Pre-cached walkable corridor then blocking a door on path invalidates _walkCache and replans around it same frame.
        {
            Reset("gb-blocked-replan");
            // Open 2-lane grid: y=0 has door at (2,0); y=1 is open detour (0,1)..(4,1).
            for (int x = 0; x <= 4; x++) { AITileReader.Open.Add(T(x, 0)); AITileReader.Open.Add(T(x, 1)); }
            int2 door = T(2, 0);
            AIEdge.Doors[door] = new AIEdge.Door { id = ObjectID.None, kind = DoorKind.Manual, variation = 3 }; // open initially so _walkCache caches true!
            AIEdge.WalkDoors.Add(door); AIEdge.MyDoorTiles.Add(door);
            AIBody.Position = new float3(0, 0, 0);
            var w = new AIWalkStep();
            w.Start(world, player, T(4, 0), 0.5f, 0f);
            var st1 = w.Step(world, player, 0.05f, out _); // populates _path and _walkCache with (2,0)=true
            w.ConfigureDoorOptions(blockedDoors: new[] { door });
            bool steppedOnBlocked = false, reachedEnd = false;
            for (int i = 2; i <= 120; i++)
            {
                float now = i * 0.05f; Time.realtimeSinceStartup = now;
                var st = w.Step(world, player, now, out var bi);
                if (st == WalkStatus.Arrived) { reachedEnd = true; break; }
                if (st != WalkStatus.Moving) break;
                if (math.lengthsq(bi.move) > 1e-4f) AIBody.Position += new float3(math.normalize(bi.move).x, 0f, math.normalize(bi.move).y) * 0.15f;
                if (AIBody.TileOf(AIBody.Position).Equals(door)) steppedOnBlocked = true;
            }
            Check(st1 == WalkStatus.Moving && reachedEnd && !steppedOnBlocked,
                "K14/KT-C1 (3): blocking a previously cached open door invalidates _walkCache/_path immediately and detours around it");
        }

        // (4) C1 per-member TrackDoor suppression isolation (2-member aiA vs aiB at the exact same door coordinate):
        //     aiA enters SkipClose door step -> aiA has SuppressOwnDoorTrack on door (2,0), while aiB at (2,0) is NOT suppressed.
        {
            int2 door = T(2, 0);
            SetupDoorCorridor("gb-per-member-suppress", door, hostDoor: false, startX: 1, endX: 4);
            AIBody.ResetDoorSuppressAll();
            var prevCur = AIAgent.Cur;
            try
            {
                var aiA = new AIAgent("aiA");
                var aiB = new AIAgent("aiB");

                AIAgent.Cur = aiA;
                var wA = new AIWalkStep();
                wA.ConfigureDoorOptions(skipCloseForTile: t => t.Equals(door), failOnUnopenedDoor: true, blockedDoors: null, mustPassDoor: door);
                wA.Start(world, player, T(4, 0), 0.5f, 0f);
                bool aSuppressed = false;
                float t = 0f;
                for (int i = 1; i <= 80; i++)
                {
                    t = i * 0.05f; Time.realtimeSinceStartup = t;
                    var stA = wA.Step(world, player, t, out var biA);
                    if (AIBody.HasOwnDoorTrackSuppression && AIBody.IsOwnDoorTrackSuppressed(door, door)) { aSuppressed = true; break; }
                    if (stA != WalkStatus.Moving) break;
                    if (math.lengthsq(biA.move) > 1e-4f) AIBody.Position += new float3(math.normalize(biA.move).x, 0f, math.normalize(biA.move).y) * 0.15f;
                }

                // Switch to member B at the SAME door tile (2,0) -> B must NOT inherit A's suppression!
                AIAgent.Cur = aiB;
                bool bNotSuppressed = !AIBody.HasOwnDoorTrackSuppression && !AIBody.IsOwnDoorTrackSuppressed(door, door);
                var wB = new AIWalkStep();
                wB.Start(world, player, T(4, 0), 0.5f, t);
                wB.Step(world, player, t + 0.05f, out _);
                bool bStillNotSuppressed = !AIBody.HasOwnDoorTrackSuppression && !AIBody.IsOwnDoorTrackSuppressed(door, door);

                // Switch back to member A -> A's suppression is still intact until A stops/leaves the door tile.
                AIAgent.Cur = aiA;
                bool aStillSuppressed = AIBody.HasOwnDoorTrackSuppression && AIBody.IsOwnDoorTrackSuppressed(door, door);
                wA.Stop();
                bool aReleasedOffDoor = !AIBody.SuppressedOwnDoorActive && !AIBody.IsOwnDoorTrackSuppressed(T(3, 0), T(3, 0)) && !AIBody.HasOwnDoorTrackSuppression;

                Check(aSuppressed && bNotSuppressed && bStillNotSuppressed && aStillSuppressed && aReleasedOffDoor,
                    $"K14/KT-C1 (4): 2-member TrackDoor suppression isolation (aSup={aSuppressed} bClean={bNotSuppressed}/{bStillNotSuppressed} aKept={aStillSuppressed} aRel={aReleasedOffDoor})");
            }
            finally
            {
                AIAgent.Cur = prevCur;
            }
        }
    }
}
