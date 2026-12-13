using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Unity.Mathematics;

public static class MoveCloseC2Tests
{
    static void Check(bool ok, string what) => Program.Check(ok, "MVC2 " + what);
    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "");

    public static void Run()
    {
        SeedFetchRouteReleaseAndWords();
        FarmGroundGateAttemptSemantics();
        FarmTileFailsReadOnlyAndSixReasons();
        FarmTileFailsSevenTileAndOverflow();
        FarmTileFailsWhereAndBaseScope();
        FarmTileFailsZeroBytesAndCrossPin();
        DeadCodeCleanup();
    }

    static void SeedFetchRouteReleaseAndWords()
    {
        var book = new FarmFetchBook();
        book.NoFetch(5, "HeartBerrySeed", "HeartBerrySeed 6개는 상자 (12,-4)에 있으나 가는 길 없음(벽 막힘), 꺼낼 수 있는 상자 0개", true, 10, 20);
        book.NoFetch(5, "BombPepperSeed", "가방에 넣을 자리 없음");

        var i1 = new FarmPlanViewInput();
        book.Fill(5, i1, 10, 20);
        bool bothHeld = i1.NoFetch.Contains("HeartBerrySeed") && i1.NoFetch.Contains("BombPepperSeed");
        string wordsBefore = book.Words(5);
        bool wordsCarryAll = wordsBefore.Contains("HeartBerrySeed 6개는 상자 (12,-4)에 있으나 가는 길 없음(벽 막힘), 꺼낼 수 있는 상자 0개")
            && wordsBefore.Contains("BombPepperSeed(가방에 넣을 자리 없음)");

        // Same GoalRevision: mapRev increases -> route NoFetch released, non-route kept
        var i2 = new FarmPlanViewInput();
        book.Fill(5, i2, 11, 20);
        bool releasedOnMap = !i2.NoFetch.Contains("HeartBerrySeed") && i2.NoFetch.Contains("BombPepperSeed");

        // Re-add route NoFetch, then ChestWay.Ver increases -> released too
        book.NoFetch(5, "HeartBerrySeed", "HeartBerrySeed 6개는 상자 (12,-4)에 있으나 가는 길 없음(벽 막힘), 꺼낼 수 있는 상자 0개", true, 11, 20);
        var i3 = new FarmPlanViewInput();
        book.Fill(5, i3, 11, 21);
        bool releasedOnChestVer = !i3.NoFetch.Contains("HeartBerrySeed") && i3.NoFetch.Contains("BombPepperSeed");

        string w0 = FarmFetchBook.RouteBlockedWords("HeartBerrySeed", 0, 0, 0, 0, "벽 막힘");
        string w1 = FarmFetchBook.RouteBlockedWords("HeartBerrySeed", 6, 1, 12, -4, "벽 막힘");
        string w3 = FarmFetchBook.RouteBlockedWords("HeartBerrySeed", 10, 3, 12, -4, "벽 막힘");
        bool multiWordsOk = w0 == "HeartBerrySeed 꺼낼 수 있는 상자 0개(가는 길 없음: 벽 막힘)"
            && w1 == "HeartBerrySeed 6개는 상자 (12,-4)에 있으나 가는 길 없음(벽 막힘), 꺼낼 수 있는 상자 0개"
            && w3 == "HeartBerrySeed 10개는 상자 (12,-4) 외 2곳에 있으나 가는 길 없음(벽 막힘), 꺼낼 수 있는 상자 0개";

        string fetch = Src("AIFarmSeedFetch.cs");
        string farmFetch = Src("AIFarmFetch.cs");
        string fix = Src("AIFarmGroundFixRun.cs");
        string bas = Src("AIBase.cs");
        bool wired = fetch.Contains("public static bool Counted(AIBase.ChestMem c) => c != null && c.openedUnix != 0 && AIBasePlanPlace.InMain(c.tile);")
            && fetch.Contains("public static bool CountedReachable(AIBase.ChestMem c) => Counted(c) && !AIChestWay.Of(c.tile).NoWay;")
            && farmFetch.Contains("FarmFetchBook.RouteBlockedWords(ch.Seed, ch.Count, 1, cx, cy, noRouteWhy)")
            && fix.Contains("AIFarmSeedFetch.CountedReachable(c)")
            && farmFetch.Contains("c => c != null && c.tile.x == cx && c.tile.y == cy && AIFarmSeedFetch.CountedReachable(c),")
            && bas.Contains("bool na = AIChestWay.Of(a.c.tile).NoWay, nb = AIChestWay.Of(b.c.tile).NoWay;")
            && bas.Contains("var cw = AIChestWay.Of(b.c.tile);")
            && bas.Contains("if (cw.NoWay)")
            && bas.Contains("out bool anyRunning, out bool budgetExhausted, out string noRouteWhy")
            && farmFetch.Contains("else if (!run && !bud)");

        Check(bothHeld && wordsCarryAll && releasedOnMap && releasedOnChestVer && multiWordsOk && wired,
            $"1-3 FarmFetchBook route release & multi-chest words (held={bothHeld}, words={wordsCarryAll}, mapRel={releasedOnMap}, chestVerRel={releasedOnChestVer}, multi={multiWordsOk}, wired={wired})");
    }

    static void FarmGroundGateAttemptSemantics()
    {
        var gate = new FarmGroundGate();
        var mem = new AIWayMemory();
        var me = new WayMemoryTests.Me { B = (0, 0), T = 10f };

        // 10 AreaJudge ticks within same (rev, attempt=0) -> Count == 1
        for (int tick = 0; tick < 10; tick++)
        {
            me.T = 10f + tick * 0.5f;
            if (gate.TryMark(7, 0, "HeartBerrySeed:3,4"))
                mem.NoteFarmGroundMismatch(me, 3, 4, "HeartBerrySeed", 8001, 13, "Crystal", "Dirt");
        }
        int afterTenTicks = mem.Live.Count == 1 ? mem.Live[0].Count : -1;

        // Newly visible tile in same attempt -> Count == 1 on that tile
        if (gate.TryMark(7, 0, "HeartBerrySeed:4,4"))
            mem.NoteFarmGroundMismatch(me, 4, 4, "HeartBerrySeed", 8001, 13, "Crystal", "Dirt");
        bool newTileRecorded = mem.Live.Count == 2 && mem.Live[1].Count == 1;

        // Real 2nd attempt in SAME GoalRevision (attempt=1) -> Count == 2 on (3,4)
        if (gate.TryMark(7, 1, "HeartBerrySeed:3,4"))
            mem.NoteFarmGroundMismatch(me, 3, 4, "HeartBerrySeed", 8001, 13, "Crystal", "Dirt");
        int afterSecondAttempt = mem.Live[0].Count;

        string farmMem = Src("AIFarm.Memory.cs");
        string farmSkills = Src("AIFarm.Skills.cs");
        string coreFarm = Src("Core/AIWayMemory.Farm.cs");
        bool noLegacyGate = !farmMem.Contains("EmptyGround =") && !coreFarm.Contains("FarmRevKeyGate")
            && farmMem.Contains("internal static void BumpFarmAttempt()")
            && farmSkills.Contains("AIFarm.BumpFarmAttempt();");

        Check(afterTenTicks == 1 && newTileRecorded && afterSecondAttempt == 2 && noLegacyGate,
            $"P1 FarmGroundGate: 10 ticks={afterTenTicks}, newTile={newTileRecorded}, 2ndAttempt={afterSecondAttempt}, noLegacy={noLegacyGate}");
    }

    static void FarmTileFailsReadOnlyAndSixReasons()
    {
        var me = new WayMemoryTests.Me { B = (0, 0), T = 100f };
        var mem = new AIWayMemory();
        long u = 1700000120;
        long nowUnix = 1700000240; // 2 minutes later

        mem.NoteFarmGroundMismatch(me, 1, 1, "HeartBerrySeed", 8001, 13, "Crystal", "Dirt");
        mem.Live[0].LastUnix = u;
        var r2 = mem.NoteFarmTile(me, 2, 1, WayReason.NoStand, "plant", 255, "조립된 글 무시", "조립된 글 무시");
        r2.LastUnix = u;
        var r3 = mem.NoteFarmTile(me, 3, 1, WayReason.FarmNoChange, "hoe", 1, "조립된 글 무시", "조립된 글 무시");
        r3.LastUnix = u;
        var r4 = mem.NoteFarmTile(me, 4, 1, WayReason.FarmHarm, "hoe", 1, "조립된 글 무시", "조립된 글 무시");
        r4.LastUnix = u;
        var r5 = mem.NoteFarmTile(me, 5, 1, WayReason.FarmSize, "water", 1, "조립된 글 무시", "조립된 글 무시");
        r5.LastUnix = u;
        var r6 = mem.NoteFarmTile(me, 6, 1, WayReason.FarmHold, "hoe", 1, "조립된 글 무시", "조립된 글 무시");
        r6.LastUnix = u;

        int asks0 = mem.Asks, checks0 = mem.Checks, ver0 = mem.Ver;
        bool dirty0 = mem.Dirty;
        float checked0 = mem.Live[0].CheckedAt;

        var facts = mem.CollectFarmTileFails(105f, (x, y) => true, GoalKind.None, "", null, gid => gid == 13 ? "Crystal" : "");
        bool readOnly = mem.Asks == asks0 && mem.Checks == checks0 && mem.Ver == ver0 && mem.Dirty == dirty0 && mem.Live[0].CheckedAt == checked0;

        // Verify all 6 reasons render with actual AILifeWords.Mode and WayNotes.Say (no Ev.Blocks prose)
        var byX = new Dictionary<int, string>();
        foreach (var f in facts) byX[f.X] = AIReportWorld.FormatFarmTileFail(f, nowUnix);

        bool r1Ok = byX[1] == "(1,1) 씨앗 심기 HeartBerrySeed — 땅이 씨앗과 안 맞음(Crystal 땅, 1회, 2분 전)";
        bool r2Ok = byX[2] == "(2,1) 씨앗 심기 — 옆에 설 칸 없음(1회, 2분 전)";
        bool r3Ok = byX[3] == "(3,1) 일구기 — 눌러도 칸 상태가 바뀌지 않음(1회, 2분 전)";
        bool r4Ok = byX[4] == "(4,1) 일구기 — 누름이 밭·작물을 상하게 함(1회, 2분 전)";
        bool r5Ok = byX[5] == "(5,1) 물 주기 — 도구 범위 누름이 막힘(1회, 2분 전)";
        bool r6Ok = byX[6] == "(6,1) 일구기 — 밭 작업을 잠시 보류함(1회, 2분 전)";

        // Empty GroundName and empty Act fallbacks
        string emptyGround = AIReportWorld.FormatFarmTileFail(new FarmTileFailFact { X = 1, Y = 1, Reason = WayReason.GroundMismatch, Act = "plant", SeedId = "HeartBerrySeed", GroundName = "", Count = 1, LastUnix = u }, nowUnix);
        string emptyAct = AIReportWorld.FormatFarmTileFail(new FarmTileFailFact { X = 2, Y = 1, Reason = WayReason.NoStand, Act = "", Count = 2, LastUnix = u }, nowUnix);
        bool fallbacksOk = emptyGround == "(1,1) 씨앗 심기 HeartBerrySeed — 땅이 씨앗과 안 맞음(1회, 2분 전)"
            && emptyAct == "(2,1) — 옆에 설 칸 없음(2회, 2분 전)";

        string wayLayer = Src("AIWayLayer.Memory.cs");
        string gather = Src("AIReportGather.cs");
        bool loadedReused = wayLayer.Contains("internal static AIWayMemory LoadedMem(string member) => Loaded(member)?.Mem;")
            && gather.Contains("AIWayLayer.Memory.LoadedMem(AIAgent.Cur?.Id)")
            && !wayLayer.Contains("PeekLoaded");

        Check(readOnly && r1Ok && r2Ok && r3Ok && r4Ok && r5Ok && r6Ok && fallbacksOk && loadedReused,
            $"P2 read-only ({readOnly}) + 6 reasons ({r1Ok}/{r2Ok}/{r3Ok}/{r4Ok}/{r5Ok}/{r6Ok}) + fallbacks ({fallbacksOk}) + Loaded reused ({loadedReused})");
    }

    static void FarmTileFailsSevenTileAndOverflow()
    {
        long u = 1700000100, nowUnix = 1700000220;
        // 7 tiles with very long seed names: ALL 7 must appear with full coordinates, reason, and count
        var seven = new List<FarmTileFailFact>();
        string longSeed = "SuperLongSpecialHeartBerrySeedNameForOverflowGuaranteeTest";
        for (int i = 0; i < 7; i++)
            seven.Add(new FarmTileFailFact { X = 10 + i, Y = -5, Reason = WayReason.GroundMismatch, Act = "plant", SeedId = longSeed, GroundName = "Crystal", Count = i + 1, LastUnix = u + i });
        string text7 = AIReportWorld.FormatFarmTileFails(seven, nowUnix);
        bool all7Exposed = true;
        for (int i = 0; i < 7; i++)
            all7Exposed &= text7.Contains($"({10 + i},-5)") && text7.Contains($"{i + 1}회");
        bool noOverflow7 = !text7.Contains("외 ");

        // 28 rows with 2 oldest marked InCurrentWhere=true -> 24 shown with both InCurrentWhere first + "외 4건(...)"
        var many = new List<FarmTileFailFact>();
        for (int i = 0; i < 28; i++)
            many.Add(new FarmTileFailFact
            {
                X = i, Y = 0, Reason = WayReason.GroundMismatch, Act = "plant", SeedId = "HeartBerrySeed", GroundName = "Crystal",
                Count = 1, LastUnix = u + i, InCurrentWhere = i == 0 || i == 1,
            });
        string text28 = AIReportWorld.FormatFarmTileFails(many, nowUnix);
        bool prioritized = text28.StartsWith("(1,0) ") && text28.Contains("(0,0) ")
            && text28.Contains("; 외 4건(씨앗 심기 HeartBerrySeed 땅이 씨앗과 안 맞음(Crystal 땅) 4건)")
            && !text28.Contains("(2,0) ") && !text28.Contains("(5,0) ") && text28.Contains("(6,0) ") && text28.Contains("(27,0) ");

        Check(all7Exposed && noOverflow7 && prioritized,
            $"P2 7-tile guarantee ({all7Exposed}/{noOverflow7}) and 24-row overflow priority ({prioritized})");
    }

    static void FarmTileFailsWhereAndBaseScope()
    {
        bool emptyWhereFalse = !AIWayMemory.TileInCoordWhere(0, 0, "") && !AIWayMemory.TileInCoordWhere(0, 0, "farm") && !AIWayMemory.TileInCoordWhere(0, 0, "tiles");
        bool coordMatch = AIWayMemory.TileInCoordWhere(3, -4, "tile:3,-4")
            && !AIWayMemory.TileInCoordWhere(3, -5, "tile:3,-4")
            && AIWayMemory.TileInCoordWhere(5, 6, "rect:4,5,6,7")
            && !AIWayMemory.TileInCoordWhere(3, 6, "rect:4,5,6,7")
            && AIWayMemory.TileInCoordWhere(8, 9, "region:1,2;8,9;10,11")
            && !AIWayMemory.TileInCoordWhere(8, 10, "region:1,2;8,9;10,11");

        var me = new WayMemoryTests.Me { B = (0, 0), T = 10f };
        var mem = new AIWayMemory();
        mem.NoteFarmGroundMismatch(me, 5, 5, "HeartBerrySeed", 8001, 13, "Crystal", "Dirt");       // main base
        mem.NoteFarmGroundMismatch(me, 205, 0, "HeartBerrySeed", 8001, 13, "Crystal", "Dirt");     // outpost
        mem.NoteFarmGroundMismatch(me, 300, 300, "HeartBerrySeed", 8001, 13, "Crystal", "Dirt");   // upcoming plan step where

        var bases = new List<int2> { new int2(0, 0), new int2(200, 0) };
        Func<int2, int> baseAt = t => math.distance((float2)t, new float2(0, 0)) <= 20f ? 0
            : math.distance((float2)t, new float2(200, 0)) <= 20f ? 1 : -1;
        var planSteps = new[] { (GoalKind.Farm, "tile:300,300") };

        // Near outpost (outside both bases, 30 tiles from outpost, 170 from main): AIFarmScope.Choose selects outpost (index 1)
        var nearOutpostPick = AIFarmScope.Choose(new int2(170, 0), bases, baseAt);
        var gotOutpost = mem.CollectFarmTileFails(12f, (x, y) => baseAt(new int2(x, y)) == nearOutpostPick.Index, GoalKind.Farm, "farm", planSteps, gid => gid == 13 ? "Crystal" : "");
        bool outpostScopeOk = nearOutpostPick.Index == 1
            && gotOutpost.Count == 2
            && gotOutpost.Exists(f => f.X == 205 && f.Y == 0 && !f.InCurrentWhere)
            && gotOutpost.Exists(f => f.X == 300 && f.Y == 300 && f.InCurrentWhere)
            && !gotOutpost.Exists(f => f.X == 5 && f.Y == 5);

        // Standing in main base: AIFarmScope.Choose selects main (index 0)
        var mainPick = AIFarmScope.Choose(new int2(2, 2), bases, baseAt);
        var gotMain = mem.CollectFarmTileFails(12f, (x, y) => baseAt(new int2(x, y)) == mainPick.Index, GoalKind.Farm, "farm", planSteps, gid => gid == 13 ? "Crystal" : "");
        bool mainScopeOk = mainPick.Index == 0
            && gotMain.Count == 2
            && gotMain.Exists(f => f.X == 5 && f.Y == 5 && !f.InCurrentWhere)
            && gotMain.Exists(f => f.X == 300 && f.Y == 300 && f.InCurrentWhere)
            && !gotMain.Exists(f => f.X == 205 && f.Y == 0);

        string gather = Src("AIReportGather.cs");
        bool gatherWired = gather.Contains("var pick = AIFarmPlotBook.Pick(AIBody.TileOf(F.O.pos), out var baseAt);")
            && gather.Contains("bool InBase(int x, int y) => baseAt(new int2(x, y)) == pick.Index;");

        Check(emptyWhereFalse && coordMatch && outpostScopeOk && mainScopeOk && gatherWired,
            $"P2 Core scope & AIFarmPlotBook.Pick wiring: emptyFalse={emptyWhereFalse}, coordMatch={coordMatch}, outpost={outpostScopeOk}, main={mainScopeOk}, wired={gatherWired}");
    }

    static void FarmTileFailsZeroBytesAndCrossPin()
    {
        var w0 = new ReportWorldFacts { Unix = 1700000240, Farm = new FarmFacts { Plots = 4, InView = 4, Empty = 2 } };
        string f0 = AIReportWorld.FarmField(w0, Esc);
        bool zeroNoKey = !f0.Contains("\"tile_fails\"") && f0.EndsWith("\"water_known\":0}");

        // Cross-pin fixture shared with Tools/ai-bridge/test/fail-recheck.test.mjs
        var w1 = new ReportWorldFacts
        {
            Unix = 1700000240,
            Farm = new FarmFacts
            {
                Plots = 4, InView = 4, Empty = 2,
                TileFails = new List<FarmTileFailFact>
                {
                    new FarmTileFailFact { X = 12, Y = -8, Reason = WayReason.GroundMismatch, Act = "plant", SeedId = "HeartBerrySeed", GroundName = "Crystal", Count = 1, LastUnix = 1700000120, InCurrentWhere = true },
                    new FarmTileFailFact { X = 13, Y = -8, Reason = WayReason.NoStand, Act = "plant", Count = 1, LastUnix = 1700000120, InCurrentWhere = false },
                },
            },
        };
        string f1 = AIReportWorld.FarmField(w1, Esc);
        string nodeTest = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "test", "fail-recheck.test.mjs")).Replace("\r\n", "\n");
        string expectedNodeLine = $"const csharpFarmField = '{f1}';";
        bool crossPinExact = nodeTest.Contains(expectedNodeLine);

        Check(zeroNoKey && crossPinExact,
            $"P2 zero-fail byte identical ({zeroNoKey}) and C#->Node fail-recheck.test.mjs direct cross-pin exact ({crossPinExact})");
    }

    static void DeadCodeCleanup()
    {
        string digFill = Src("Core/AIDigFill.cs");
        string stepRes = Src("Core/AIStepResult.cs");
        string farm = Src("AIFarm.cs");
        bool ok = !digFill.Contains("AddFromOutside(")
            && !stepRes.Contains("StepBasisNow")
            && !Regex.IsMatch(farm, @"\bvoid FillOption\(")
            && !farm.Contains("snap.empty.Count > 0 || true");
        Check(ok, "Dead-code 4 removed (AddFromOutside, StepBasisNow, FillOption, || true)");
    }
}
