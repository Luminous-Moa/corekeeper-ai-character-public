// BossHuntTests — unit tests for boss place identifiers, boss memory persistence/sanitization rules,
// and GoalKind.Hunt movement/way-memory integration.
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class BossHuntTests
{
    public static void Run()
    {
        TestBossPlaceIdentifiers();
        TestBossMemoryRules();
        TestHuntGoalAndMovementRules();
        TestGhormSupportAndScannerContract();
        TestHuntBlockClassificationAndSharedApiWiring();
    }

    private static void TestBossPlaceIdentifiers()
    {
        Program.Check(
            AIPlaces.Parse("boss:SlimeBoss@10,-20", out var r, out string err)
            && err == null
            && r != null
            && r.Kind == "boss"
            && r.Item == "SlimeBoss"
            && r.X == 10
            && r.Y == -20
            && r.HasTile
            && !r.IsObject
            && AIPlaces.Format(r) == "boss:SlimeBoss@10,-20",
            $"BH1. boss:<ID>@x,y parses and formats round-trip ({err ?? r?.ToString()})");

        foreach (var bad in new[]
        {
            "boss:SlimeBoss@@1,2",
            "boss:Slime Boss@1,2",
            "boss:SlimeBoss @1,2",
            "boss:3SlimeBoss@1,2",
            "boss:@1,2",
            "station:Furnace@@1,2",
            "ore:Copper Ore@1,2",
        })
        {
            Program.Check(
                !AIPlaces.Parse(bad, out _, out _),
                $"BH2. malformed object place identifier rejected: '{bad}'");
        }

        string placeErr = AIPlaces.WhereForm("place", "boss:SlimeBoss@10,-20");
        Program.Check(
            placeErr != null && placeErr.Contains("boss:"),
            $"BH3. place rejects boss: identifier ({placeErr})");

        string gotoErr = AIPlaces.WhereForm("goto", "boss:SlimeBoss@10,-20");
        Program.Check(
            gotoErr == null,
            $"BH4. goto accepts boss: identifier ({gotoErr ?? "ok"})");
    }

    private static void TestBossMemoryRules()
    {
        var names = new Dictionary<int, string>
        {
            [AICombatBoss.SlimeBossId] = "SlimeBoss",
            [AICombatBoss.KingSlimeId] = "KingSlime",
            [AICombatBoss.LarvaHiveBossId] = "LarvaHiveBoss",
            [AICombatBoss.ShamanBossId] = "ShamanBoss",
            [3099] = "OctopusBoss",
            [101] = "WallDirtBlock",
            [202] = "CopperOre",
        };
        Func<int, bool> validBoss = id =>
            id != 0 && (AICombatBoss.IsSupported(id) || (names.TryGetValue(id, out string nm) && AICombatHandoff.IsBossName(nm)));

        // Non-boss IDs, zero ID, and unknown IDs are filtered out on load; supported and named bosses stay.
        var loaded = AIBossMemRules.SanitizeLoaded(
            new[] { 0, 101, 202, 999999, AICombatBoss.SlimeBossId, AICombatBoss.KingSlimeId, 3099 },
            new[] { 0, 0, 10, 10, 20, 20, 30, 30, 100, 100, 200, 200, 300, 300 },
            new long[] { 10, 20, 30, 40, 50, 60, 70 },
            validBoss);
        Program.Check(
            loaded.Count == 3
            && loaded[0].Id == AICombatBoss.SlimeBossId
            && loaded[1].Id == AICombatBoss.KingSlimeId
            && loaded[2].Id == 3099,
            $"BH5. SanitizeLoaded drops non-boss/unknown IDs and retains supported + named bosses (count={loaded.Count})");

        // Duplicates of the same boss ID within 30 tiles merge, keeping the newer timestamp/position;
        // distant sightings (> 30 tiles) or different boss IDs stay separate.
        var merged = AIBossMemRules.SanitizeLoaded(
            new[] { AICombatBoss.SlimeBossId, AICombatBoss.SlimeBossId, AICombatBoss.SlimeBossId, AICombatBoss.SlimeBossId, AICombatBoss.LarvaHiveBossId },
            new[] { 100, 100, 120, 100, 110, 100, 200, 100, 115, 100 },
            new long[] { 100, 250, 180, 120, 140 },
            validBoss);
        Program.Check(
            merged.Count == 3
            && merged[0].Id == AICombatBoss.SlimeBossId && merged[0].X == 120 && merged[0].Y == 100 && merged[0].SeenUnix == 250
            && merged[1].Id == AICombatBoss.SlimeBossId && merged[1].X == 200 && merged[1].Y == 100
            && merged[2].Id == AICombatBoss.LarvaHiveBossId && merged[2].X == 115 && merged[2].Y == 100,
            $"BH6. SanitizeLoaded merges same-id within 30 tiles preferring newest and keeps distant/other bosses (count={merged.Count})");

        // Cap at MaxRemembered (32), retaining the 32 newest entries.
        int total = 40;
        var capIds = new int[total];
        var capXy = new int[total * 2];
        var capSeen = new long[total];
        for (int i = 0; i < total; i++)
        {
            capIds[i] = AICombatBoss.SlimeBossId;
            capXy[2 * i] = i * 50;
            capXy[2 * i + 1] = 0;
            capSeen[i] = 1000 + i;
        }
        var capped = AIBossMemRules.SanitizeLoaded(capIds, capXy, capSeen, validBoss);
        long minSeen = long.MaxValue;
        long maxSeen = long.MinValue;
        foreach (var b in capped)
        {
            if (b.SeenUnix < minSeen) minSeen = b.SeenUnix;
            if (b.SeenUnix > maxSeen) maxSeen = b.SeenUnix;
        }
        Program.Check(
            capped.Count == AIBossMemRules.MaxRemembered && minSeen == 1008 && maxSeen == 1039,
            $"BH7. SanitizeLoaded enforces cap={AIBossMemRules.MaxRemembered} keeping newest (count={capped.Count}, range={minSeen}..{maxSeen})");

        // Upsert respects cap when adding a 33rd distant boss, evicting the oldest.
        bool upsertChanged = AIBossMemRules.Upsert(capped, AICombatBoss.ShamanBossId, 5000, 0, 2000, out bool added);
        Program.Check(
            upsertChanged && added && capped.Count == AIBossMemRules.MaxRemembered && capped.Exists(b => b.Id == AICombatBoss.ShamanBossId && b.SeenUnix == 2000),
            $"BH8. Upsert enforces MaxRemembered cap on runtime insert (count={capped.Count})");

        // Narrow absent-forget (radius 12) deletes target at (100,100) while preserving another boss 32 tiles away.
        var nearList = new List<BossMemRecord>
        {
            new BossMemRecord { Id = AICombatBoss.SlimeBossId, X = 100, Y = 100, SeenUnix = 500 },
            new BossMemRecord { Id = AICombatBoss.LarvaHiveBossId, X = 132, Y = 100, SeenUnix = 600 },
        };
        int removedAny = AIBossMemRules.ForgetNear(nearList, 0, 100, 100, AIBossMemRules.AbsentForgetRadius);
        Program.Check(
            removedAny == 1
            && nearList.Count == 1
            && nearList[0].Id == AICombatBoss.LarvaHiveBossId
            && nearList[0].X == 132,
            $"BH9. AbsentForgetRadius={AIBossMemRules.AbsentForgetRadius} removes target while preserving another boss 32 tiles away (removed={removedAny}, left={nearList.Count})");

        // Named boss forget (radius 35) removes only the matching boss ID and preserves a different boss 20 tiles away.
        var typedList = new List<BossMemRecord>
        {
            new BossMemRecord { Id = AICombatBoss.SlimeBossId, X = 100, Y = 100, SeenUnix = 500 },
            new BossMemRecord { Id = AICombatBoss.LarvaHiveBossId, X = 120, Y = 100, SeenUnix = 600 },
        };
        int removedNamed = AIBossMemRules.ForgetNear(typedList, AICombatBoss.SlimeBossId, 100, 100, 35);
        Program.Check(
            removedNamed == 1
            && typedList.Count == 1
            && typedList[0].Id == AICombatBoss.LarvaHiveBossId,
            $"BH10. Typed ForgetNear only removes matching boss ID (removed={removedNamed}, left={typedList.Count})");
    }

    private static void TestHuntGoalAndMovementRules()
    {
        Program.Check(
            AIGoalKinds.TryWire("hunt", out var hk)
            && hk == GoalKind.Hunt
            && AIGoalKinds.Of(GoalKind.Hunt).WireName == "hunt",
            "BH11. GoalKind.Hunt registered in AIGoalKinds under wire name 'hunt'");

        Program.Check(
            MoveRunState.IsDest(GoalKind.Hunt) && MoveStepRules.It.Owns(GoalKind.Hunt),
            "BH12. MoveRunState.IsDest and MoveStepRules.Owns include GoalKind.Hunt");

        Program.Check(
            AIWayMemory.HasDesignatedWhere("boss:SlimeBoss@1,2")
            && AIWayMemory.HasDesignatedWhere("tile:1,2")
            && !AIWayMemory.HasDesignatedWhere("base"),
            "BH13. AIWayMemory.HasDesignatedWhere recognizes boss:<ID>@x,y and tile:x,y");

        Program.Check(
            AIWayMemory.IsGoalDesignated(GoalKind.Hunt, "boss:SlimeBoss@1,2", "dig", "dig:1,2", true, false, 0, false, WalkTargetKind.None)
            && !AIWayMemory.IsGoalDesignated(GoalKind.Hunt, "boss:SlimeBoss@1,2", "dig", "dig:1,2", false, false, 0, false, WalkTargetKind.None),
            "BH14. AIWayMemory.IsGoalDesignated marks progressing dig candidates for GoalKind.Hunt");

        var parsed = AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"set\",\"for\":{\"report\":1,\"goal_rev\":1},\"goal\":{\"do\":\"hunt\",\"item\":\"SlimeBoss\",\"where\":\"boss:SlimeBoss@120,-45\"}}}");
        Program.Check(
            parsed.Parsed
            && parsed.Answer != null
            && parsed.Answer.GoalDo == "hunt"
            && parsed.Answer.GoalItem == "SlimeBoss"
            && parsed.Answer.GoalWhere == "boss:SlimeBoss@120,-45"
            && parsed.Answer.GoalCount == -1,
            "BH15. AIPlanProtocol reads hunt goal item and where without count");
    }

    private static void TestGhormSupportAndScannerContract()
    {
        Program.Check(
            AIPlaces.Parse("boss:BossLarva@200,-45", out var r, out string err)
            && err == null
            && r != null
            && r.Kind == "boss"
            && r.Item == "BossLarva"
            && r.X == 200
            && r.Y == -45
            && AIPlaces.Format(r) == "boss:BossLarva@200,-45"
            && AIPlaces.WhereForm("goto", "boss:BossLarva@200,-45") == null
            && AIPlaces.WhereForm("place", "boss:BossLarva@200,-45") != null
            && AIWayMemory.HasDesignatedWhere("boss:BossLarva@200,-45"),
            "BH16. boss:BossLarva@x,y identifier parses, formats, and passes goto/designated-where rules");

        var ghormWhere = AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"set\",\"for\":{\"report\":2,\"goal_rev\":1},\"goal\":{\"do\":\"hunt\",\"item\":\"BossLarva\",\"where\":\"boss:BossLarva@200,-45\"}}}");
        var ghormItemOnly = AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"set\",\"for\":{\"report\":3,\"goal_rev\":1},\"goal\":{\"do\":\"hunt\",\"item\":\"BossLarva\"}}}");
        Program.Check(
            ghormWhere.Parsed && ghormWhere.Answer != null
            && ghormWhere.Answer.GoalDo == "hunt"
            && ghormWhere.Answer.GoalItem == "BossLarva"
            && ghormWhere.Answer.GoalWhere == "boss:BossLarva@200,-45"
            && ghormItemOnly.Parsed && ghormItemOnly.Answer != null
            && ghormItemOnly.Answer.GoalDo == "hunt"
            && ghormItemOnly.Answer.GoalItem == "BossLarva"
            && string.IsNullOrEmpty(ghormItemOnly.Answer.GoalWhere),
            "BH16b. AIPlanProtocol reads BossLarva hunt goals with and without explicit where");

        var expectedEight = new[]
        {
            (AICombatBoss.SlimeBossId, "SlimeBoss"),
            (AICombatBoss.PoisonSlimeBossId, "PoisonSlimeBoss"),
            (AICombatBoss.SlipperySlimeBossId, "SlipperySlimeBoss"),
            (AICombatBoss.KingSlimeId, "KingSlime"),
            (AICombatBoss.LavaSlimeBossId, "LavaSlimeBoss"),
            (AICombatBoss.LarvaHiveBossId, "LarvaHiveBoss"),
            (AICombatBoss.ShamanBossId, "ShamanBoss"),
            (AICombatBoss.BossLarvaId, "BossLarva"),
        };
        bool hasGhormSpec = AICombatBoss.TryGetSpec(AICombatBoss.BossLarvaId, out var ghormSpec);
        bool allEightOk = AICombatBoss.BossLarvaId == 3003
            && hasGhormSpec
            && Math.Abs(ghormSpec.AmbushWaitSeconds - 260f) < 1e-4f
            && ghormSpec.PatrolPassLimit == 2;
        for (int i = 0; i < expectedEight.Length; i++)
        {
            if (!AICombatBoss.IsSupported(expectedEight[i].Item1)
                || !AICombatBoss.IsSupportedName(expectedEight[i].Item2))
                allEightOk = false;
        }
        Program.Check(
            allEightOk
            && AICombatBoss.SupportedCount == 8
            && AICombatBoss.SupportedNamesJoined("·") == "SlimeBoss·PoisonSlimeBoss·SlipperySlimeBoss·KingSlime·LavaSlimeBoss·LarvaHiveBoss·ShamanBoss·BossLarva"
            && AICombatBoss.IsMobileSingle(AICombatBoss.BossLarvaId)
            && !AICombatBoss.IsMobileSingle(AICombatBoss.SlimeBossId)
            && !AICombatBoss.IsMobileSingle(AICombatBoss.ShamanBossId)
            && AIBossMemRules.IsMobileSingleBoss(AICombatBoss.BossLarvaId)
            && !AIBossMemRules.IsMobileSingleBoss(AICombatBoss.LarvaHiveBossId)
            && Math.Abs(AICombatBoss.MaxBossScanRange - 44f) < 1e-4f,
            $"BH17. All {AICombatBoss.SupportedCount} early bosses including BossLarva ({AICombatBoss.BossLarvaId}) expose unified count/names/mobile-single/scan-range APIs");

        // BH18: AIFieldChoices.Refine protects progress waits under GoalKind.Hunt alongside explore/dig while dropping non-progress waits.
        var huntGoal = new FieldGoal { kind = GoalKind.Hunt, item = "BossLarva" };
        var huntChoices = new List<FieldChoice>
        {
            new FieldChoice { kind = "explore", key = "travel:area:1:210,0" },
            new FieldChoice { kind = "dig", key = "dig:205,0", progress = true },
            new FieldChoice { kind = "wait", key = "hunt:ambush", progress = true },
            new FieldChoice { kind = "wait", key = "hunt:intercept", progress = true },
            new FieldChoice { kind = "wait", key = "hunt:engage", progress = true },
            new FieldChoice { kind = "wait", key = "wait", progress = false },
        };
        AIFieldChoices.Refine(huntChoices, huntGoal);
        var gotoChoices = new List<FieldChoice>
        {
            new FieldChoice { kind = "explore", key = "travel:area:1:10,0" },
            new FieldChoice { kind = "wait", key = "wait", progress = false },
        };
        AIFieldChoices.Refine(gotoChoices, new FieldGoal { kind = GoalKind.Goto });
        Program.Check(
            !huntChoices[2].removed
            && !huntChoices[3].removed
            && !huntChoices[4].removed
            && huntChoices[5].removed
            && gotoChoices[1].removed,
            "BH18. AIFieldChoices.Refine keeps GoalKind.Hunt progress waits alongside explore/dig and drops non-progress waits");

        // BH19: MoveRunState keeps intentional hunt waits alive across 30s / 150s / 259.9s without stall exclusion or replan,
        // while still stalling a stuck non-wait hunt walk after 30s.
        var P = MoveRunParams.Default;
        var stWait = new MoveRunState(17);
        MoveRow ExploreExit() => new MoveRow
        {
            Kind = "explore", Key = "travel:area:1:210,0", ExKey = "exit:210,0",
            Dist = 10f, X = 210f, Y = 0f, FX = 225f, FY = 0f, HasFrontier = true,
            GateSteps = 10, Path = 20, ExitMark = AIExploreJudge.ExitNew,
        };
        MoveRunRow AmbushWait() => new MoveRunRow
        {
            Kind = "wait", Key = "hunt:ambush", ExKey = "hunt:ambush",
            Progress = true, X = 200f, Y = 0f,
        };
        MoveRow ContRow(string key) => new MoveRow { Kind = "continue", Key = key, ExKey = key, Progress = true };
        MoveRunFacts HuntWaitFacts(float now, string running, bool watchStalled) => new MoveRunFacts
        {
            Step = GoalKind.Hunt, Now = now, X = 200f, Y = 0f,
            Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f,
            RunningKey = running, SeenCells = 100,
            HasDest = true, DestX = 200f, DestY = 0f, DestLabel = "보스 BossLarva (200,0)",
            WatchStalled = watchStalled,
        };
        bool waitChainOk = true;
        var sampleTimes = new List<float> { 0f, 1f };
        for (int sec = 5; sec <= 255; sec += 5) sampleTimes.Add(sec);
        sampleTimes.Add(259.9f);
        string runningKey = "";
        for (int i = 0; i < sampleTimes.Count; i++)
        {
            float t = sampleTimes[i];
            bool restartingWait = i == 0 || i % 3 == 0;
            if (restartingWait && !string.IsNullOrEmpty(runningKey))
            {
                stWait.NoteEnd(new WalkEnd { RunKey = runningKey, Reason = "기다림 완료" }, 0, t, P);
                runningKey = "";
            }
            var rows = string.IsNullOrEmpty(runningKey)
                ? new List<MoveRow> { AmbushWait(), ExploreExit() }
                : new List<MoveRow> { ContRow(runningKey), ExploreExit() };
            var pick = stWait.Decide(rows, HuntWaitFacts(t, runningKey, watchStalled: t >= 30f), P);
            if (pick.Replan || stWait.StallSteps != 0 || stWait.Excluded("hunt:ambush", t) || stWait.WayLeftOut("hunt:ambush", t) || pick.Index != 0)
            {
                waitChainOk = false;
                break;
            }
            if (pick.Rule != "M-목적지도착동작" && pick.Rule != "M-최소유지" && pick.Rule != "M-가던길계속")
            {
                waitChainOk = false;
                break;
            }
            runningKey = "hunt:ambush";
        }
        var stStuckWalk = new MoveRunState(19);
        MoveRunRow DestDig(int x, int y) => new MoveRunRow
        {
            Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}",
            Progress = true, Dest = true, X = x, Y = y, Dist = 20f, DestSteps = 12, DestWalls = 0,
        };
        stStuckWalk.Decide(new List<MoveRow> { DestDig(200, 0), ExploreExit() }, new MoveRunFacts
        {
            Step = GoalKind.Hunt, Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f,
            HasDest = true, DestX = 200f, DestY = 0f, SeenCells = 100,
        }, P);
        foreach (float t in new[] { 10f, 20f, 30f, 35f })
        {
            stStuckWalk.Decide(new List<MoveRow> { ContRow("dig:200,0"), ExploreExit() }, new MoveRunFacts
            {
                Step = GoalKind.Hunt, Now = t, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f,
                RunningKey = "dig:200,0", HasDest = true, DestX = 200f, DestY = 0f, SeenCells = 100,
            }, P);
        }
        Program.Check(
            waitChainOk
            && stStuckWalk.StallSteps >= 1
            && stStuckWalk.Excluded("dig:200,0", 35f),
            "BH19. MoveRunState preserves GoalKind.Hunt ambush wait through 30s/150s/259.9s without stall or replan while still stalling stuck walks");

        // BH20: MoveRunState switches an active GoalKind.Hunt CatDest walk immediately when target shifts >= 8 tiles,
        // keeps continue when shift < 8 tiles, and wakes from hunt:intercept wait when a new CatDest walk is offered.
        var stSwitch = new MoveRunState(23);
        var pInit = stSwitch.Decide(new List<MoveRow> { DestDig(100, 0) }, new MoveRunFacts
        {
            Step = GoalKind.Hunt, Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f,
            HasDest = true, DestX = 100f, DestY = 0f,
        }, P);
        var smallRows = new List<MoveRow> { ContRow("dig:100,0"), DestDig(105, 0) };
        var pSmall = stSwitch.Decide(smallRows, new MoveRunFacts
        {
            Step = GoalKind.Hunt, Now = 5f, X = 5f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f,
            RunningKey = "dig:100,0", HasDest = true, DestX = 105f, DestY = 0f,
        }, P);
        var exact8Rows = new List<MoveRow> { ContRow("dig:100,0"), DestDig(108, 0) };
        var pExact8 = stSwitch.Decide(exact8Rows, new MoveRunFacts
        {
            Step = GoalKind.Hunt, Now = 6f, X = 6f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f,
            RunningKey = "dig:100,0", HasDest = true, DestX = 108f, DestY = 0f,
        }, P);
        var largeRows = new List<MoveRow> { ContRow("dig:108,0"), DestDig(128, 0) };
        var pLarge = stSwitch.Decide(largeRows, new MoveRunFacts
        {
            Step = GoalKind.Hunt, Now = 7f, X = 7f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f,
            RunningKey = "dig:108,0", HasDest = true, DestX = 128f, DestY = 0f,
        }, P);
        var stWake = new MoveRunState(29);
        stWake.Decide(new List<MoveRow> { new MoveRunRow { Kind = "wait", Key = "hunt:intercept", ExKey = "hunt:intercept", Progress = true, X = 100f, Y = 0f } }, new MoveRunFacts
        {
            Step = GoalKind.Hunt, Now = 0f, X = 100f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f,
            HasDest = true, DestX = 100f, DestY = 0f,
        }, P);
        var wakeRows = new List<MoveRow> { ContRow("hunt:intercept"), DestDig(130, 0) };
        var pWake = stWake.Decide(wakeRows, new MoveRunFacts
        {
            Step = GoalKind.Hunt, Now = 1f, X = 100f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f,
            RunningKey = "hunt:intercept", HasDest = true, DestX = 130f, DestY = 0f,
        }, P);
        Program.Check(
            pInit.Rule == "M-목적지로"
            && pSmall.Index == 0 && pSmall.Rule == "M-가던길계속"
            && pExact8.Index == 1 && pExact8.Rule == "M-목적지로" && exact8Rows[pExact8.Index].Key == "dig:108,0"
            && pLarge.Index == 1 && pLarge.Rule == "M-목적지로" && largeRows[pLarge.Index].Key == "dig:128,0"
            && pWake.Index == 1 && pWake.Rule == "M-목적지로" && wakeRows[pWake.Index].Key == "dig:130,0",
            "BH20. MoveRunState replaces GoalKind.Hunt CatDest when target shifts >= 8 tiles, keeps < 8 tiles, and wakes from intercept wait");

        // BH21: AIBossMemRules collapses distant BossLarva (400 tiles apart) to newest single entry while preserving distant SlimeBoss entries,
        // protects BossLarva from wildcard ForgetNear(0, ...), and clears it via ForgetById.
        Func<int, bool> validBoss = id => id != 0 && AICombatBoss.IsSupported(id);
        var loadedMix = AIBossMemRules.SanitizeLoaded(
            new[] { AICombatBoss.BossLarvaId, AICombatBoss.BossLarvaId, AICombatBoss.SlimeBossId, AICombatBoss.SlimeBossId },
            new[] { 200, 0, -200, 0, 200, 0, -200, 0 },
            new long[] { 500, 900, 400, 700 },
            validBoss);
        var loadedRev = AIBossMemRules.SanitizeLoaded(
            new[] { AICombatBoss.BossLarvaId, AICombatBoss.BossLarvaId },
            new[] { -200, 0, 200, 0 },
            new long[] { 900, 500 },
            validBoss);
        var ghormEntries = loadedMix.FindAll(b => b.Id == AICombatBoss.BossLarvaId);
        var slimeEntries = loadedMix.FindAll(b => b.Id == AICombatBoss.SlimeBossId);
        bool upsertFarGhorm = AIBossMemRules.Upsert(loadedMix, AICombatBoss.BossLarvaId, 0, 250, 1000, out bool ghormAdded);
        int wildcardRemoved = AIBossMemRules.ForgetNear(loadedMix, 0, 0, 250, AIBossMemRules.AbsentForgetRadius);
        int byIdRemoved = AIBossMemRules.ForgetById(loadedMix, AICombatBoss.BossLarvaId);
        Program.Check(
            ghormEntries.Count == 1 && ghormEntries[0].X == -200 && ghormEntries[0].Y == 0 && ghormEntries[0].SeenUnix == 900
            && loadedRev.Count == 1 && loadedRev[0].X == -200 && loadedRev[0].SeenUnix == 900
            && slimeEntries.Count == 2
            && upsertFarGhorm && !ghormAdded
            && loadedMix.FindAll(b => b.Id == AICombatBoss.BossLarvaId).Count == 0
            && wildcardRemoved == 0
            && byIdRemoved == 1
            && loadedMix.FindAll(b => b.Id == AICombatBoss.SlimeBossId).Count == 2,
            "BH21. AIBossMemRules collapses distant BossLarva to newest single entry, keeps distant SlimeBoss entries, and guards wildcard ForgetNear");

        // BH22: AIBossMemRules.MergeActiveAndRemembered overrides BossLarva by ID alone while preserving distant stationary boss sightings/markers.
        var activeMarkers = new List<BossMemRecord>
        {
            new BossMemRecord { Id = AICombatBoss.BossLarvaId, X = 150, Y = 40, SeenUnix = 0 },
            new BossMemRecord { Id = AICombatBoss.SlimeBossId, X = 100, Y = 100, SeenUnix = 0 },
        };
        var rememberedBosses = new List<BossMemRecord>
        {
            new BossMemRecord { Id = AICombatBoss.BossLarvaId, X = -200, Y = -100, SeenUnix = 700 },
            new BossMemRecord { Id = AICombatBoss.SlimeBossId, X = 115, Y = 100, SeenUnix = 600 },
            new BossMemRecord { Id = AICombatBoss.SlimeBossId, X = 300, Y = 100, SeenUnix = 500 },
            new BossMemRecord { Id = AICombatBoss.LarvaHiveBossId, X = 50, Y = -80, SeenUnix = 400 },
        };
        var mergedPlaces = AIBossMemRules.MergeActiveAndRemembered(activeMarkers, rememberedBosses);
        var dualSlimeMarkers = AIBossMemRules.MergeActiveAndRemembered(
            new List<BossMemRecord>
            {
                new BossMemRecord { Id = AICombatBoss.SlimeBossId, X = 100, Y = 100, SeenUnix = 0 },
                new BossMemRecord { Id = AICombatBoss.SlimeBossId, X = 300, Y = 100, SeenUnix = 0 },
            },
            null);
        Program.Check(
            mergedPlaces.Count == 4
            && mergedPlaces.FindAll(b => b.Id == AICombatBoss.BossLarvaId).Count == 1
            && mergedPlaces.Exists(b => b.Id == AICombatBoss.BossLarvaId && b.X == 150 && b.Y == 40 && b.SeenUnix == 0)
            && mergedPlaces.Exists(b => b.Id == AICombatBoss.SlimeBossId && b.X == 100 && b.Y == 100 && b.SeenUnix == 0)
            && mergedPlaces.Exists(b => b.Id == AICombatBoss.SlimeBossId && b.X == 300 && b.Y == 100 && b.SeenUnix == 500)
            && !mergedPlaces.Exists(b => b.Id == AICombatBoss.SlimeBossId && b.X == 115 && b.Y == 100)
            && mergedPlaces.Exists(b => b.Id == AICombatBoss.LarvaHiveBossId && b.X == 50 && b.Y == -80 && b.SeenUnix == 400)
            && dualSlimeMarkers.Count == 2,
            "BH22. AIBossMemRules.MergeActiveAndRemembered overrides BossLarva by ID and preserves distant stationary boss locations");
    }

    private static void TestHuntBlockClassificationAndSharedApiWiring()
    {
        Program.Check(
            AICombatBoss.StepWhyForBossHuntBlock(BossHuntBlockReason.PatrolPassLimit) == StepWhy.BossFirepower
            && AICombatBoss.StepWhyForBossHuntBlock(BossHuntBlockReason.ConsecutiveDowns) == StepWhy.BossDefeat
            && AICombatBoss.StepWhyForBossHuntBlock(BossHuntBlockReason.RecoveryExhausted) == StepWhy.BossDefeat
            && AICombatBoss.StepWhyForBossHuntBlock(BossHuntBlockReason.Retreat) == StepWhy.BossDefeat
            && AICombatBoss.StepWhyForBossHuntBlock(BossHuntBlockReason.BossAbsent) == StepWhy.BossMissing
            && AICombatBoss.StepWhyForBossHuntBlock(BossHuntBlockReason.AmbushTimeout) == StepWhy.BossMissing
            && AICombatBoss.StepWhyForBossHuntBlock(BossHuntBlockReason.LocationUnknown) == StepWhy.BossMissing
            && AICombatBoss.StepWhyForBossHuntBlock(BossHuntBlockReason.UnsupportedBoss) == StepWhy.BossUnsupported
            && AICombatBoss.NormalizeBossHuntEndOutcome("completed") == "completed"
            && AICombatBoss.NormalizeBossHuntEndOutcome("blocked") == "blocked"
            && AICombatBoss.NormalizeBossHuntEndOutcome("cancelled") == "cancelled"
            && AICombatBoss.NormalizeBossHuntEndOutcome("replaced") == "cancelled"
            && AICombatBoss.NormalizeBossHuntEndOutcome("") == "",
            "BH23. BossHunt block reason -> StepWhy 4-class mapping and end outcome normalization");

        string ReadScript(string name) => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
        string huntSrc = ReadScript("AIBossHunt.cs");
        string goalsSrc = ReadScript("AIGoals.cs");
        string bossReadSrc = ReadScript("AICombatBossRead.cs");
        string bossSkillSrc = ReadScript("AICombatScriptSkill.Boss.cs");
        string combatScriptSrc = ReadScript("AIBrain.CombatScript.cs");
        string combatSkillSrc = ReadScript("AICombatScriptSkill.cs");
        string plannerSrc = ReadScript("AIPlanner.cs");

        var goalsTree = RoslynRules.Parse("AIGoals.cs");
        var clearMethod = RoslynRules.FindMethod(goalsTree, "ClearGoal");
        bool setGoalNotifiesHunt = goalsTree.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Any(m => m.Identifier.ValueText == "SetGoal" && RoslynRules.HasCall(m, "AIBossHunt.NoteGoalEnded"));
        var checkDoneMethod = RoslynRules.FindMethod(goalsTree, "CheckDone");

        var bossReadTree = RoslynRules.Parse("AICombatBossRead.cs");
        var noteDownMethod = RoslynRules.FindMethod(bossReadTree, "NoteAttemptDown");
        var gaveUpCoreMethod = RoslynRules.FindMethod(bossReadTree, "IsAttemptGaveUpCore");
        var huntStartMethod = RoslynRules.FindMethod(bossReadTree, "OnHuntGoalStarted");
        var isBossAllowed4 = bossReadTree.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.ValueText == "IsBossAllowed" && m.ParameterList.Parameters.Count == 4);
        var isBossAllowed7 = bossReadTree.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.ValueText == "IsBossAllowed" && m.ParameterList.Parameters.Count == 7);

        var huntTree = RoslynRules.Parse("AIBossHunt.cs");
        var notifyKilledMethod = RoslynRules.FindMethod(huntTree, "NotifyBossKilled");
        var matchesTargetMethod = RoslynRules.FindMethod(huntTree, "MatchesTarget");
        var markKilledMethod = RoslynRules.FindMethod(huntTree, "MarkBossKilledForCurrent");
        var tryReadAgentMethod = huntTree.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.ValueText == "TryReadMemberHunt"
                && m.ParameterList.Parameters.Count == 2
                && m.ParameterList.Parameters[0].Type.ToString() == "AIAgent");

        Program.Check(
            huntSrc.Contains("public struct BossHuntMemberStatus")
            && huntSrc.Contains("public static bool TryReadMemberHunt(string memberNameOrId, out BossHuntMemberStatus status)")
            && huntSrc.Contains("public static bool TryReadMemberHunt(AIAgent agent, out BossHuntMemberStatus status)")
            && huntSrc.Contains("public static bool TryEndStalled(World server, Entity player, float now, out string why, out StepWhy kind)")
            && huntSrc.Contains("public static string CheckGoal(World server, Entity player, string item, string where, out StepWhy failKind)")
            && RoslynRules.HasCall(clearMethod, "AIBossHunt.NoteGoalEnded")
            && setGoalNotifiesHunt
            && RoslynRules.HasCall(checkDoneMethod, "AIBossHunt.TryEndStalled")
            && goalsSrc.Contains("EndBlocked(server, player, now, huntStall, kind: huntKind);")
            && goalsSrc.Contains("hasExplicitBossId: true")
            && bossReadSrc.Contains("80%")
            && bossReadSrc.Contains("(화력·준비 부족)")
            && !bossReadSrc.Contains("(원거리 무기·화력 부족)")
            && bossReadSrc.Contains("EvaluateAllyHunting")
            && bossSkillSrc.Contains("CombatScriptSuppressAssistEndFleeForBoss(boss.E.Index, now)"),
            "BH24. Shared BossHuntMemberStatus read API, AIGoals lifecycle/StepWhy/explicit-bossId wiring, Ghorm 80% wording, and BossSkill one-shot assist-end suppression");

        // BH25. Review-fix wiring invariants (grace preservation, upgrade unlock, kill propagation, disallowed-boss guard, StepWhy)
        string gaveUpCoreBody = gaveUpCoreMethod != null ? gaveUpCoreMethod.ToString() : "";
        int iUpgradeCheck = gaveUpCoreBody.IndexOf("TryReleaseAttemptOnUpgrade", StringComparison.Ordinal);
        int iDownsCheck = gaveUpCoreBody.IndexOf("rec.Downs >= AICombatBoss.GiveUpDowns", StringComparison.Ordinal);
        string isAllowedBody = isBossAllowed7 != null ? isBossAllowed7.ToString() : "";
        int assistIdx = combatScriptSrc.IndexOf("if (assistEndedAlly || suppressedBySt || suppressedByRun)", StringComparison.Ordinal);
        int assistElse = assistIdx >= 0 ? combatScriptSrc.IndexOf("else", assistIdx, StringComparison.Ordinal) : -1;
        string assistBranch = assistIdx >= 0 && assistElse > assistIdx ? combatScriptSrc.Substring(assistIdx, assistElse - assistIdx) : "";

        Program.Check(
            RoslynRules.HasCall(noteDownMethod, "AIBossHunt.NotifyBossRetreat")
            && RoslynRules.HasCall(tryReadAgentMethod, "AICombatBossRead.IsAttemptGaveUpForAgent")
            && iUpgradeCheck > 0 && iDownsCheck > iUpgradeCheck
            && RoslynRules.HasCall(huntStartMethod, "TryReleaseAttemptOnUpgrade")
            && isBossAllowed4 != null && isBossAllowed7 != null
            && isAllowedBody.Contains("_allowGraceUntil.TryGetValue(key, out float existingUntil)")
            && isAllowedBody.Contains("hostGraceUntil = existingUntil")
            && RoslynRules.HasCall(notifyKilledMethod, "AIAgent.Enter")
            && RoslynRules.HasCall(notifyKilledMethod, "MarkBossKilledForCurrent")
            && combatScriptSrc.Contains("if ((wasBossAllowed && !st.BossAllowed) || o.BossAssistEnded)")
            && combatSkillSrc.Contains("AICombatScript.DisallowedBossAction(")
            && assistIdx >= 0 && assistElse > assistIdx
            && !assistBranch.Contains("run.BossReportAt")
            && plannerSrc.Contains("AIStepRefusal.WhyWords(huntErr, goalFailKind)")
            && plannerSrc.Contains("mark.Kind != StepWhy.None ? mark.Kind"),
            "BH25. Leader 2nd-down immediate retreat/inactive read, upgrade unlock before Downs>=2, host grace preservation, kill propagation, disallowed-boss guard, no BossReportAt pollution, and hunt CannotStart StepWhy");

        // BH26. Coordinate-only hunt kill match & stall guard + BossSkill 0-frame no-grace check & boss-switch reset + CombatScript flight-cancel & multi-boss pick
        bool coordMatchSame = AICombatBoss.MatchesHuntTarget(0, AICombatBoss.SlimeBossId, true, 100f, 100f, AICombatBoss.SlimeBossId, 110f, 100f, 45f);
        bool coordMatchOtherRejected = !AICombatBoss.MatchesHuntTarget(0, AICombatBoss.SlimeBossId, true, 100f, 100f, AICombatBoss.LarvaHiveBossId, 110f, 100f, 45f);
        bool coordUnconfirmedAllowed = AICombatBoss.MatchesHuntTarget(0, 0, true, 100f, 100f, AICombatBoss.LarvaHiveBossId, 110f, 100f, 45f);
        bool propagateStalledBlocked = !AICombatBoss.CanPropagateHuntKill(false, false, "보스 없음")
            && !AICombatBoss.CanPropagateHuntKill(true, false, "")
            && !AICombatBoss.CanPropagateHuntKill(false, true, "")
            && AICombatBoss.CanPropagateHuntKill(false, false, "");

        var bossSkillTree = RoslynRules.Parse("AICombatScriptSkill.Boss.cs");
        var resolveBossMethod = RoslynRules.FindMethod(bossSkillTree, "ResolveBossFoe");
        var handleGoneMethod = RoslynRules.FindMethod(bossSkillTree, "HandleBossGone");
        var bossFightMethod = RoslynRules.FindMethod(bossSkillTree, "BossFight");
        string bossFightBody = bossFightMethod != null ? bossFightMethod.ToString() : "";
        string resolveBossBody = resolveBossMethod != null ? resolveBossMethod.ToString() : "";

        Program.Check(
            coordMatchSame && coordMatchOtherRejected && coordUnconfirmedAllowed && propagateStalledBlocked
            && RoslynRules.HasCall(matchesTargetMethod, "AICombatBoss.MatchesHuntTarget")
            && RoslynRules.HasCall(markKilledMethod, "AICombatBoss.CanPropagateHuntKill")
            && RoslynRules.HasCall(notifyKilledMethod, "AICombatBoss.CanPropagateHuntKill")
            && resolveBossBody.Contains("_st.BossAllowedId")
            && RoslynRules.HasCall(resolveBossMethod, "ResetBossTargetState")
            && RoslynRules.HasCall(resolveBossMethod, "CommitBossSwitchTarget")
            && RoslynRules.HasCall(handleGoneMethod, "ResetBossTargetState")
            && bossFightBody.Contains("bool checkAllowNow = resolvedAllowChecked")
            && bossFightBody.Contains("out resolvedUsesGrace, out resolvedHostGraceUntil")
            && !bossFightBody.Contains("now + 5f")
            && combatScriptSrc.Contains("if (o.CancelBossFleeToAssist)")
            && combatScriptSrc.Contains("ResetFlightStateForAssist()")
            && combatScriptSrc.Contains("AICombatBoss.FirstDisallowedBossIndex(run.Mine)"),
            "BH26. Coordinate hunt confirmed BossId & StalledWhy kill-propagation guard, 0-frame no-grace single allow check, boss-switch target commit/reset, flight cancel reset, and multi-boss disallowed pick");

        // BH27. AllyHunt-only assist-end suppression across BossSkill & CombatScript + Follow-goal teammate hunt proximity check
        var evalAllyMethod = RoslynRules.FindMethod(bossReadTree, "EvaluateAllyHunting");
        string evalAllyBody = evalAllyMethod != null ? evalAllyMethod.ToString() : "";
        Program.Check(
            bossFightBody.Contains("droppedSource == BossAllowSource.AllyHunt")
            && combatScriptSrc.Contains("bool assistEndedAlly = o.BossAssistEnded && WasLastAllowAllyHunt(run, bossKey);")
            && evalAllyBody.Contains("GoalKind.Follow")
            && evalAllyBody.Contains("AICombatBoss.BossSenseRange"),
            "BH27. Assist-end boss-flee report suppression restricted to AllyHunt source, and EvaluateAllyHunting extends to Follow peers within BossSenseRange");
    }
}
