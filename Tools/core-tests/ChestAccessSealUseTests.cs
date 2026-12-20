using System;
using System.Collections.Generic;
using System.IO;
using global::Unity.Mathematics;

// Unit and wiring checks for chest access way-memory separation, auto-tidy failed chest skip,
// tool-short chest seal lifecycle/sharing/rendering, invalid use refusal pullback, and base chest healing food reporting.
public static class ChestAccessSealUseTests
{
    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static void Check(bool ok, string what) => Program.Check(ok, what);

    sealed class SealTestNow : IWayNow, IWayBodyKnown
    {
        public float T;
        public long U = 1700000000L;
        public (int x, int y) B;
        public int R;
        public int ToolV = 90;
        public bool BodyKnownFlag = true;
        public readonly Dictionary<(int, int), byte> Map = new Dictionary<(int, int), byte>();
        public readonly Dictionary<(int, int), byte> Why = new Dictionary<(int, int), byte>();

        public bool BodyKnown => BodyKnownFlag;
        public float Now => T;
        public long Unix => U + (long)T;
        public (int x, int y) Body => B;
        public int Room => R;
        public bool InRange(int x, int y) => Math.Max(Math.Abs(x - B.x), Math.Abs(y - B.y)) <= 40;
        public byte MapCell(int x, int y) => Map.TryGetValue((x, y), out byte v) ? v : WayRing.Unseen;
        public byte MapWhy(int x, int y) => Why.TryGetValue((x, y), out byte v) ? v : AIMapWhy.Unknown;
        public int Tool => ToolV;
        public long Layer(int x, int y) => 0;
        public int GroundAt(int x, int y) => -1;
        public byte TileState(int x, int y) => 255;
    }

    public static void Run()
    {
        WayMemoryPlanFoundAndSealLifecycle();
        WayMemorySealSerializationAndToolThreshold();
        WayMemoryCaptureChestToolSealsReadOnly();
        StockSealRenderingAndAreaSummary();
        TidyGateSortAndStoreRouteExclusions();
        PickByWayMaxRankAndSkipCallback();
        InvalidUsePullBackAndHpNoteBaseFoods();
        RecoveryChestSupply();
        WiringChecks();
    }

    static void WayMemoryPlanFoundAndSealLifecycle()
    {
        var mem = new AIWayMemory();
        var me = new SealTestNow { T = 10f, B = (0, 0), ToolV = 90 };

        // Failed + PlanNone on same chest tile: Planned(Found) clears PlanNone only and preserves Failed; ChestFound clears both.
        mem.Note(WayPlace.Tile(5, 6, 0f, false, "chest:5,6"), WayReason.Failed, "walk", new WayEvidence(), 0, "걷기 막힘", me.Now, me.Unix);
        mem.NotePlanNone(me, 5, 6, "벽 막힘", "chest:5,6", null, true, 1);
        Check(WayChestOrder.Rank(mem.ChestRec(me, 5, 6)) == 2, "CASU-1a: PlanNone ranks chest at 2");

        mem.Planned(me, 5, 6, WayPlanSays.Found, "", "chest:5,6", 1);
        Check(mem.ChestRec(me, 5, 6) == WayReason.Failed && WayChestOrder.Rank(mem.ChestRec(me, 5, 6)) == 1,
            "CASU-1b: Planned(Found) releases PlanNone only while keeping Failed (rank 1)");

        int released = mem.ChestFound(me, 5, 6);
        Check(released == 1 && mem.ChestRec(me, 5, 6) == WayReason.None && WayChestOrder.Rank(mem.ChestRec(me, 5, 6)) == 0,
            "CASU-1c: ChestFound releases remaining Failed record (rank 0)");

        // General NoPath (NeedDamage == 0) is NOT a chest seal and does not increment ChestVer or appear in BestChestRec.
        int chestVerBefore = mem.ChestVer;
        mem.Note(WayPlace.Tile(8, 8, 0f, false, "chest:8,8"), WayReason.NoPath, "", new WayEvidence { InRange = true }, 0, "일반 길없음", me.Now, me.Unix);
        Check(mem.ChestVer == chestVerBefore && mem.ChestRec(me, 8, 8) == WayReason.None && !mem.ChestWayAt(me, 8, 8).NoWay,
            "CASU-1d: general NoPath without NeedDamage is ignored by ChestVer and BestChestRec");

        // Confirmed ChestToolSeal (NeedDamage > 0) increments ChestVer, ranks at 2, and populates ChestWayAt.
        me.Map[(20, 30)] = WayRing.Blocked;
        me.Why[(20, 30)] = AIMapWhy.Wall;
        int ver0 = mem.ChestVer;
        mem.NoteChestToolSeal(me, 20, 31, 125, 90, new[] { (20, 30) }, "벽 막힘");
        var cw = mem.ChestWayAt(me, 20, 31);
        Check(mem.ChestVer > ver0 && mem.ChestRec(me, 20, 31) == WayReason.NoPath && WayChestOrder.Rank(WayReason.NoPath) == 2
            && cw.NoWay && cw.ToolSeal && cw.NeedDamage == 125 && cw.TestedDamage == 90,
            "CASU-1e: NoteChestToolSeal increments ChestVer, ranks 2, and exposes ToolSeal/NeedDamage/TestedDamage");

        // Wall tile change in MapRing releases ChestToolSeal.
        me.Map[(20, 30)] = WayRing.Walk;
        me.Why.Remove((20, 30));
        me.T = 20f;
        Check(mem.ChestRec(me, 20, 31) == WayReason.None && !mem.ChestWayAt(me, 20, 31).NoWay,
            "CASU-1f: wall MapRing change releases ChestToolSeal");

        // Explicit release (e.g. opened) releases ChestToolSeal and increments ChestVer.
        me.Map[(25, 30)] = WayRing.Blocked;
        me.Why[(25, 30)] = AIMapWhy.Wall;
        mem.NoteChestToolSeal(me, 25, 31, 160, 90, new[] { (25, 30) }, "벽 막힘");
        int verBeforeRel = mem.ChestVer;
        int relSeal = mem.ReleaseChestToolSeal(25, 31, "opened", me.Now, me.Unix);
        Check(relSeal == 1 && mem.ChestVer > verBeforeRel && mem.ChestRec(me, 25, 31) == WayReason.None,
            "CASU-1g: ReleaseChestToolSeal releases seal on open and increments ChestVer");

        // ChestFound (mere reach check) preserves ChestToolSeal; only confirmed open (ReleaseChestToolSeal) releases it.
        mem.NoteChestToolSeal(me, 25, 31, 160, 90, new[] { (25, 30) }, "벽 막힘");
        int relFound = mem.ChestFound(me, 25, 31);
        Check(relFound == 0 && mem.ChestRec(me, 25, 31) == WayReason.NoPath && mem.ChestWayAt(me, 25, 31).ToolSeal,
            "CASU-1h: ChestFound preserves ChestToolSeal (released only by confirmed NoteOpened)");
    }

    static void WayMemorySealSerializationAndToolThreshold()
    {
        var mem = new AIWayMemory();
        var me = new SealTestNow { T = 10f, B = (0, 0), ToolV = 90 };
        me.Map[(10, 10)] = WayRing.Blocked;
        me.Why[(10, 10)] = AIMapWhy.Wall;
        mem.NoteChestToolSeal(me, 10, 11, 125, 90, new[] { (10, 10) }, "벽 막힘");

        // ToRows / FromRows round-trip preserves NeedDamage and ChestToolSeal.
        var rows = mem.ToRows();
        var reloaded = new AIWayMemory();
        int loaded = reloaded.FromRows(rows, 50f);
        var cwReloaded = reloaded.ChestWayAt(me, 10, 11);
        Check(loaded == 1 && cwReloaded.NoWay && cwReloaded.ToolSeal && cwReloaded.NeedDamage == 125 && cwReloaded.TestedDamage == 90,
            "CASU-2a: ToRows/FromRows preserves ChestToolSeal NeedDamage across reload");

        // Legacy rows without needDamage array default NeedDamage to 0.
        rows.needDamage = null;
        var legacy = new AIWayMemory();
        legacy.FromRows(rows, 50f);
        Check(!legacy.ChestWayAt(me, 10, 11).ToolSeal && legacy.ChestRec(me, 10, 11) == WayReason.None,
            "CASU-2b: legacy WayMemoryRows without needDamage defaults NeedDamage to 0");

        // ToolRoseCore uses current me.Tool > NeedDamage, NOT historical ToolHigh and NOT Tested < me.Tool <= NeedDamage.
        var meTool = new SealTestNow { T = 60f, B = (0, 0), ToolV = 200 };
        meTool.Map[(10, 10)] = WayRing.Blocked;
        meTool.Why[(10, 10)] = AIMapWhy.Wall;
        // Raise historical ToolHigh to 200 on another record, then drop current tool back to 100 (still <= 125).
        reloaded.NotePlanNone(meTool, 99, 99, "다른 벽", "chest:99,99", null, true, 1);
        meTool.ToolV = 100;
        Check(reloaded.ChestRec(meTool, 10, 11) == WayReason.NoPath && reloaded.ChestWayAt(meTool, 10, 11).ToolSeal,
            "CASU-2c: past ToolHigh (200) does not release ChestToolSeal when current Tool (100) <= NeedDamage (125)");

        meTool.ToolV = 125;
        Check(reloaded.ChestRec(meTool, 10, 11) == WayReason.NoPath && reloaded.ChestWayAt(meTool, 10, 11).ToolSeal,
            "CASU-2d: Tested (90) < current Tool (125) == NeedDamage (125) does not release ChestToolSeal");

        meTool.ToolV = 126;
        Check(reloaded.ChestRec(meTool, 10, 11) == WayReason.None && !reloaded.ChestWayAt(meTool, 10, 11).NoWay,
            "CASU-2e: current Tool (126) > NeedDamage (125) releases ChestToolSeal");
    }

    static void WayMemoryCaptureChestToolSealsReadOnly()
    {
        var peerMem = new AIWayMemory();
        var peerNow = new SealTestNow { T = 100f, B = (0, 0), ToolV = 90 };
        peerNow.Map[(40, 40)] = WayRing.Blocked;
        peerNow.Why[(40, 40)] = AIMapWhy.Wall;
        peerNow.Map[(2, 2)] = WayRing.Blocked;
        peerNow.Why[(2, 2)] = AIMapWhy.Wall;
        peerNow.Map[(50, 50)] = WayRing.Blocked;
        peerNow.Why[(50, 50)] = AIMapWhy.Wall;

        peerMem.NoteChestToolSeal(peerNow, 40, 41, 125, 90, new[] { (40, 40) }, "밖 상자1");
        peerMem.NoteChestToolSeal(peerNow, 2, 3, 125, 90, new[] { (2, 2) }, "기지 안 상자");
        peerMem.NoteChestToolSeal(peerNow, 50, 51, 80, 70, new[] { (50, 50) }, "밖 상자2");

        int ver0 = peerMem.Ver;
        int chestVer0 = peerMem.ChestVer;
        int live0 = peerMem.Live.Count;
        int rel0 = peerMem.Tombs.Count;

        // Reporter has planned damage 90 -> sees (40,41) need 125, skips in-base (2,3), skips (50,51) need 80 (< 90).
        var (seals, errs) = AIWayMemory.CaptureChestToolSeals(peerMem, peerNow, myPlannedDamage: 90, isInBase: (x, y) => Math.Abs(x) <= 10 && Math.Abs(y) <= 10);
        Check((errs == null || errs.Count == 0)
            && seals.Count == 1 && seals[0].x == 40 && seals[0].y == 41 && seals[0].needDamage == 125
            && peerMem.Ver == ver0 && peerMem.ChestVer == chestVer0 && peerMem.Live.Count == live0 && peerMem.Tombs.Count == rel0,
            "CASU-3: CaptureChestToolSeals is strictly read-only, filters in-base chests, and filters seals below myPlannedDamage");
    }

    static void StockSealRenderingAndAreaSummary()
    {
        const long nowUnix = 1700000100L;

        // ChestNoWayTail: normal NoWay vs own seal vs peer seal.
        var normal = new ChestWay(true, nowUnix - 10, true, 1, 2, "벽 막힘");
        string normalTail = AIStockWords.ChestNoWayTail(normal, nowUnix);
        Check(normalTail.StartsWith(" — 가는 길 없음(", StringComparison.Ordinal) && !normalTail.Contains("도구 부족"),
            "CASU-4a: non-seal ChestNoWayTail keeps existing wording (" + normalTail + ")");

        var ownSeal = new ChestWay(true, nowUnix - 10, true, 1, 2, "벽 막힘", toolSeal: true, needDamage: 125, testedDamage: 90);
        string ownTail = AIStockWords.ChestNoWayTail(ownSeal, nowUnix);
        Check(ownTail == " — 도구 부족 벽(필요 채굴력 >125, 현재 90)",
            "CASU-4b: own ChestToolSeal ChestNoWayTail wording (" + ownTail + ")");

        var peerFact = new ChestPeerSealFact { X = -24, Y = 41, NeedDamage = 125, TestedDamage = 80, Unix = nowUnix - 20, By = "Grok" };
        var foundPeer = AIReportStock.FindPeerSeal(new List<ChestPeerSealFact> { peerFact }, -24, 41);
        var merged = AIReportStock.MergeChestWay(default(ChestWay), foundPeer, myPlannedDamage: 90);
        string peerTail = AIStockWords.ChestNoWayTail(merged, nowUnix);
        Check(peerTail == " — 도구 부족 벽(필요 채굴력 >125, 현재 90, Grok 확인)",
            "CASU-4c: peer ChestToolSeal merges with reporter damage and peer attribution (" + peerTail + ")");

        string tag = AIReportStock.SealTagOf(merged);
        Check(tag == "도구 부족 벽(필요 >125)", "CASU-4d: SealTagOf formats concise tag (" + tag + ")");

        // chest_ids and places chest row include SealTag when set, unchanged when empty.
        var idRow = new StockChestIdRow { Kind = StockChestIdKind.Chest, Id = "chest:-24,41", ObjectId = "InventoryChest", Opened = false, SealTag = tag };
        string idDesc = AIReportStock.ChestIdDesc(idRow);
        Check(idDesc == "InventoryChest, 안 열어 봄, 도구 부족 벽(필요 >125)",
            "CASU-4e: ChestIdDesc appends SealTag (" + idDesc + ")");

        var placeRow = new StockPlaceChestRow { Key = "chest:-24,41", Dist = 18f, InMain = false, SeenUnix = 0, SealTag = tag };
        string placeText = AIReportStock.PlaceChestText(placeRow, nowUnix);
        Check(placeText == "chest:-24,41 공용 상자, 18칸, 도구 부족 벽(필요 >125)",
            "CASU-4f: PlaceChestText appends SealTag (" + placeText + ")");

        // 41+ chest area summary renders SealedCount & up to 3 SealedCoords with "등", unchanged when SealedCount == 0.
        var area = new ChestAreaFact { Id = "area:0,0", MinX = 0, MinY = 0, Size = 32, Count = 45, Near = 10f };
        var f4 = new ReportStockFacts
        {
            AsOfUnix = nowUnix,
            ChestAreaLines = new List<StockChestAreaLine>
            {
                new StockChestAreaLine { Area = area, OpenedCount = 12, SealedCount = 4, SealedCoords = new List<string> { "(-24,41)", "(10,20)", "(30,40)" } },
            },
        };
        var lines4 = AIReportStock.ChestLines(f4, s => s);
        Check(lines4.Count == 1 && lines4[0].Contains(", 도구 부족 막힘 4개((-24,41), (10,20), (30,40) 등)"),
            "CASU-4g: 41+ area summary includes SealedCount and capped SealedCoords with 등 (" + lines4[0] + ")");

        var f0 = new ReportStockFacts
        {
            AsOfUnix = nowUnix,
            ChestAreaLines = new List<StockChestAreaLine> { new StockChestAreaLine { Area = area, OpenedCount = 12, SealedCount = 0 } },
        };
        var lines0 = AIReportStock.ChestLines(f0, s => s);
        Check(lines0.Count == 1 && !lines0[0].Contains("도구 부족"),
            "CASU-4h: 41+ area summary stays unchanged when SealedCount == 0");
    }

    static void TidyGateSortAndStoreRouteExclusions()
    {
        // ShareTidyGate: WalkBlocked retries up to MaxWalkRetries (2), excludes on 3rd; ChestFull/Other excludes on 1st.
        var gate = new ShareTidyGate();
        bool w1 = gate.Failed("plan#1", "Wood", ErrandFailKind.WalkBlocked);
        bool w2 = gate.Failed("plan#1", "Wood", ErrandFailKind.WalkBlocked);
        bool w3 = gate.Failed("plan#1", "Wood", ErrandFailKind.WalkBlocked);
        bool full1 = gate.Failed("plan#1", "CopperOre", ErrandFailKind.ChestFull);
        bool other1 = gate.Failed("plan#1", "TinOre", ErrandFailKind.Other);
        Check(!w1 && !w2 && w3 && gate.WalkRetriesOf("plan#1", "Wood") == 3
            && full1 && other1,
            "CASU-5a: ShareTidyGate allows 2 WalkBlocked retries before exclusion, while ChestFull/Other excludes immediately");

        // AIChestSort.Expand with wayRank: sorts healthy ahead of failed WITHIN same role rank,
        // without demoting a failed role chest below a lower-priority spare chest.
        var cFailedRole = new SortChest { Key = "chest:1,0", X = 1, Y = 0, Opened = true, Live = true, Slots = 18, Free = 10 };
        var cHealthyRole = new SortChest { Key = "chest:5,0", X = 5, Y = 0, Opened = true, Live = true, Slots = 18, Free = 10 };
        var cSpare = new SortChest { Key = "chest:2,0", X = 2, Y = 0, Opened = true, Live = true, Slots = 18, Free = 10 };
        var rowsSame = new List<SortChest> { cFailedRole, cHealthyRole, cSpare };
        var tSame = new ChestRoleTable { Assigned = true };
        tSame.Of(cFailedRole.Key).R[ChestGroup.Mineral] = 1;
        tSame.Of(cHealthyRole.Key).R[ChestGroup.Mineral] = 1;
        var bag = new List<StoreItem> { new StoreItem { Item = "CopperOre", N = 10, Stack = 999, Group = ChestGroup.Mineral, Slot = 0 } };
        var ask = new StoreAsk { Item = "CopperOre", Named = "base" };
        Func<int, int, int> rankFn = (x, y) => x == 1 && y == 0 ? 1 : 0;

        var expSame = AIChestSort.Expand(ask, bag, rowsSame, tSame, true, 0f, 0f, wayRank: rankFn);
        Check(expSame.Next == ExpandNext.Run && expSame.Steps.Count == 1 && expSame.Steps[0].Chest == "chest:5,0",
            "CASU-5b: Expand picks healthy role chest (5,0) ahead of nearer failed same-rank role chest (1,0)");

        // Only failed role chest (rank 1) + healthy spare (rank 3): role chest STILL stays ahead of spare.
        var rowsCross = new List<SortChest> { cFailedRole, cSpare };
        var tCross = new ChestRoleTable { Assigned = true };
        tCross.Of(cFailedRole.Key).R[ChestGroup.Mineral] = 1;
        var expCross = AIChestSort.Expand(ask, bag, rowsCross, tCross, true, 0f, 0f, wayRank: rankFn);
        Check(expCross.Next == ExpandNext.Run && expCross.Steps.Count == 1 && expCross.Steps[0].Chest == "chest:1,0",
            "CASU-5c: Expand never demotes a failed role chest below a healthy spare chest");

        // AIStoreRoute cumulative AvoidedChests filtering and IsNamedChestWhere.
        var avoided = new HashSet<string>(StringComparer.Ordinal);
        if (AIStoreRoute.TryTileKey("chest:1,0", out string k1)) avoided.Add(k1);
        if (AIStoreRoute.TryTileKey("chest:5,0", out string k2)) avoided.Add(k2);
        var filtered = AIStoreRoute.FilterAvoided(rowsSame, null, avoided);
        Check(filtered.Count == 1 && filtered[0].Key == "chest:2,0"
            && AIStoreRoute.IsNamedChestWhere("chest:1,0") && !AIStoreRoute.IsNamedChestWhere("base") && !AIStoreRoute.IsNamedChestWhere(""),
            "CASU-5d: FilterAvoided cumulatively filters failed chests and IsNamedChestWhere distinguishes named chests");
    }

    static void PickByWayMaxRankAndSkipCallback()
    {
        TakeScene.AIBase.Known.Clear();
        TakeScene.AIWayLayer.Memory.Rank.Clear();
        TakeScene.AIInventory.RouteNone.Clear();
        TakeScene.AIInventory.Routes = 0;

        var mFailed = new TakeScene.AIBase.ChestMem { tile = new int2(1, 0), openedUnix = 100, free = 5, slots = 10 };
        var mFull = new TakeScene.AIBase.ChestMem { tile = new int2(2, 0), openedUnix = 100, free = 0, slots = 10 };
        var mHealthy = new TakeScene.AIBase.ChestMem { tile = new int2(4, 0), openedUnix = 100, free = 5, slots = 10 };
        TakeScene.AIWayLayer.Memory.Rank[mFailed.tile] = 1;

        var spotsOnlyFailed = new List<ShareChestSpot>
        {
            new ShareChestSpot { Key = "chest:1,0", X = 1, Y = 0, Known = true, Route = true, Opened = true, Free = 5, Slots = 10 },
            new ShareChestSpot { Key = "chest:2,0", X = 2, Y = 0, Known = true, Route = true, Opened = true, Free = 0, Slots = 10 },
        };
        var memMap = new Dictionary<ShareChestSpot, TakeScene.AIBase.ChestMem>
        {
            [spotsOnlyFailed[0]] = mFailed,
            [spotsOnlyFailed[1]] = mFull,
        };
        Func<List<ShareChestSpot>, ShareChestSpot> pick = l => AIShareClaims.DepositChest(l, (x, y) => true, 0f, 0f);

        bool skippedWhenOnlyFailed = false;
        var resOnlyFailed = TakeScene.AIShare.PickByWay(new TakeScene.World(), new TakeScene.Entity(), spotsOnlyFailed, memMap, pick, maxRank: 0, onRankSkipped: s => skippedWhenOnlyFailed = s);
        Check(resOnlyFailed == null && skippedWhenOnlyFailed,
            "CASU-6a: PickByWay(maxRank:0) returns null with skippedByRank=true when only walk-failed chests have room");

        var spotsAllFull = new List<ShareChestSpot>
        {
            new ShareChestSpot { Key = "chest:2,0", X = 2, Y = 0, Known = true, Route = true, Opened = true, Free = 0, Slots = 10 },
        };
        var memFull = new Dictionary<ShareChestSpot, TakeScene.AIBase.ChestMem> { [spotsAllFull[0]] = mFull };
        bool skippedWhenAllFull = true;
        var resAllFull = TakeScene.AIShare.PickByWay(new TakeScene.World(), new TakeScene.Entity(), spotsAllFull, memFull, pick, maxRank: 0, onRankSkipped: s => skippedWhenAllFull = s);
        Check(resAllFull == null && !skippedWhenAllFull,
            "CASU-6b: PickByWay(maxRank:0) returns null with skippedByRank=false when all chests are genuinely full");

        var sHealthy = new ShareChestSpot { Key = "chest:4,0", X = 4, Y = 0, Known = true, Route = true, Opened = true, Free = 5, Slots = 10 };
        spotsOnlyFailed.Add(sHealthy);
        memMap[sHealthy] = mHealthy;
        foreach (var s in spotsOnlyFailed) s.Route = true;
        bool skippedWhenHealthy = false;
        var resHealthy = TakeScene.AIShare.PickByWay(new TakeScene.World(), new TakeScene.Entity(), spotsOnlyFailed, memMap, pick, maxRank: 0, onRankSkipped: s => skippedWhenHealthy = s);
        Check(resHealthy != null && resHealthy.Key == "chest:4,0" && !skippedWhenHealthy,
            "CASU-6c: PickByWay(maxRank:0) picks healthy chest (4,0) and skips failed chest (1,0)");
    }

    static void InvalidUsePullBackAndHpNoteBaseFoods()
    {
        // IsTakeFollowedBySameItemUse: positive and negative cases.
        var sTakeUse = new List<PlanStep> { new PlanStep("take", "WallDirtBlock", 1), new PlanStep("use", "WallDirtBlock", 1) };
        var sStoreTakeUse = new List<PlanStep> { new PlanStep("store", "Wood", 5), new PlanStep("take", "WallDirtBlock", 1), new PlanStep("use", "WallDirtBlock", 1) };
        var sNonAdj = new List<PlanStep> { new PlanStep("take", "WallDirtBlock", 1), new PlanStep("goto", "", 0, "base"), new PlanStep("use", "WallDirtBlock", 1) };
        var sDiffItem = new List<PlanStep> { new PlanStep("take", "Wood", 1), new PlanStep("use", "WallDirtBlock", 1) };
        var sTakeOnly = new List<PlanStep> { new PlanStep("take", "WallDirtBlock", 1) };
        Check(AIPlanRules.IsTakeFollowedBySameItemUse(sTakeUse, 0)
            && !AIPlanRules.IsTakeFollowedBySameItemUse(sTakeUse, 1)
            && AIPlanRules.IsTakeFollowedBySameItemUse(sStoreTakeUse, 1)
            && !AIPlanRules.IsTakeFollowedBySameItemUse(sNonAdj, 0)
            && !AIPlanRules.IsTakeFollowedBySameItemUse(sDiffItem, 0)
            && !AIPlanRules.IsTakeFollowedBySameItemUse(sTakeOnly, 0),
            "CASU-7a: IsTakeFollowedBySameItemUse matches only adjacent take X -> use X");

        // NonUsableKindLabel, InvalidUseReason, TakeForInvalidUseReason (reusing AIHandCapabilities, zero raw enum leaks).
        Check(AIInventoryRules.NonUsableKindLabel("Helm") == "착용 장비(equip 대상)"
            && AIInventoryRules.NonUsableKindLabel("MeleeWeapon") == "도구·무기(손에 드는 hold 대상)"
            && AIInventoryRules.NonUsableKindLabel("Shovel") == "도구·무기(손에 드는 hold 대상)"
            && AIInventoryRules.NonUsableKindLabel("NonUsable") == "일반 재료·교환품"
            && AIInventoryRules.NonUsableKindLabel("Valuable") == "가치품(판매·수집용)"
            && AIInventoryRules.NonUsableKindLabel("PlaceablePrefab") == "바닥·공간에 놓는 물건(place 대상)"
            && AIInventoryRules.NonUsableKindLabel("UniqueCraftingComponent") == "제작 재료"
            && AIInventoryRules.NonUsableKindLabel("SomeUnknownType") == "비사용 품목",
            "CASU-7b: NonUsableKindLabel reuses AIHandCapabilities for gear/tools and never leaks raw ObjectType names");

        string whyNonUsable = AIInventoryRules.InvalidUseReason("CookiesAndMilk", "NonUsable");
        string whyGear = AIInventoryRules.InvalidUseReason("CopperHelm", "Helm");
        string whyPlace = AIInventoryRules.InvalidUseReason("Torch", "PlaceablePrefab");
        string whyTake = AIInventoryRules.TakeForInvalidUseReason("CookiesAndMilk", whyNonUsable);
        Check(whyNonUsable.Contains(AIInventoryRules.InvalidUseCorePhrase)
            && whyNonUsable.Contains("자동 식사로도 먹지 않음")
            && whyNonUsable.Contains("배고픔 안내에서 확인")
            && !whyNonUsable.Contains("NonUsable")
            && whyGear.Contains(AIInventoryRules.InvalidUseCorePhrase) && !whyGear.Contains("배고픔 안내에서 확인")
            && whyPlace.Contains(AIInventoryRules.InvalidUseCorePhrase) && !whyPlace.Contains("배고픔 안내에서 확인")
            && whyTake.Contains(AIInventoryRules.InvalidUseCorePhrase) && whyTake.Contains("꺼내지 않고 막힘"),
            "CASU-7c: InvalidUseReason & TakeForInvalidUseReason state mod use + no auto-eat and point only non-gear/non-placeable items to hunger guidance");

        // Unified repeat hold policy: dedicated invalid-use 30s report delay removed; AIPlanHoldRules throttles keep from 3rd block.
        Check(AIPlanHoldRules.ResumeAt(2, 10f, 12f) == 12f
            && AIPlanHoldRules.ResumeAt(AIPlanHoldRules.RepeatWaitFrom, 10f, 12f) == 10f + AIPlanHoldRules.RepeatWaitSeconds,
            "CASU-7d: invalid-use repeats follow unified AIPlanHoldRules (no 2nd-block report delay, 3rd-block keep waits 30s)");

        // HungerNoteText: 7 branches (full, safe bag, empty bag + safe base chest, unsafe-only bag + empty confirmed chest, unconfirmed/cooked chest omits '없음', negative hunger, legacy FoodFields unchanged).
        var hFull = new ReportWorldFacts { Food = new FoodFacts { Hunger = 75, HasSafeBagEdible = false, BaseChestEdibleChecked = true } };
        var hSafeBag = new ReportWorldFacts { Food = new FoodFacts { Hunger = 40, HasSafeBagEdible = true, Bag = new List<BagFoodFact> { new BagFoodFact { Id = "Mushroom", Count = 2, Hunger = 15 } }, BaseChestEdibleChecked = true } };
        var hEmptyWithChest = new ReportWorldFacts
        {
            Food = new FoodFacts
            {
                Hunger = 40, HasSafeBagEdible = false, BaseChestEdibleChecked = true,
                BaseChestEdibleFoods = new List<BaseChestHealFood> { new BaseChestHealFood { ItemId = "Mushroom", Count = 5 }, new BaseChestHealFood { ItemId = "HeartBerry", Count = 3 } },
            },
        };
        var hUnsafeBagEmptyChest = new ReportWorldFacts
        {
            Food = new FoodFacts
            {
                Hunger = 30, HasSafeBagEdible = false, BaseChestEdibleChecked = true,
                Bag = new List<BagFoodFact> { new BagFoodFact { Id = "BombPepper", Count = 2, Hunger = 10 } },
            },
        };
        var hUncheckedChest = new ReportWorldFacts { Food = new FoodFacts { Hunger = 30, HasSafeBagEdible = false, BaseChestEdibleChecked = false } };
        var hNeg = new ReportWorldFacts { Food = new FoodFacts { Hunger = -1, HasSafeBagEdible = false, BaseChestEdibleChecked = true } };
        string tFull = AIReportWorld.HungerNoteText(hFull);
        string tSafeBag = AIReportWorld.HungerNoteText(hSafeBag);
        string tChest = AIReportWorld.HungerNoteText(hEmptyWithChest);
        string tUnsafe = AIReportWorld.HungerNoteText(hUnsafeBagEmptyChest);
        string tUnchecked = AIReportWorld.HungerNoteText(hUncheckedChest);
        string tNeg = AIReportWorld.HungerNoteText(hNeg);
        string legacyFoodFields = AIReportWorld.FoodFields(hEmptyWithChest, s => s ?? "");
        Check(!tFull.Contains("가방의") && !tFull.Contains("기지 상자의")
            && !tSafeBag.Contains("가방의") && !tSafeBag.Contains("기지 상자의")
            && tChest.Contains(" 가방의 먹을 음식: 없음. 기지 상자의 먹을 음식: Mushroom 5, HeartBerry 3.")
            && tUnsafe.Contains(" 가방의 안전한 먹을 음식: 없음. 기지 상자의 먹을 음식: 없음.")
            && tUnchecked.Contains(" 가방의 먹을 음식: 없음.") && !tUnchecked.Contains("기지 상자의")
            && !tNeg.Contains("가방의") && !tNeg.Contains("기지 상자의")
            && !legacyFoodFields.Contains("기지 상자의 먹을 음식"),
            $"CASU-7e: HungerNoteText covers all 7 branches without mutating legacy FoodFields (chest='{tChest}', unsafe='{tUnsafe}', unchecked='{tUnchecked}')");

        // AIReportVitals.HpNote base chest healing foods clause.
        var hurtNoBag = new ReportVitalsFacts
        {
            Hp = new HpFact
            {
                Hp = 40, MaxHp = 100, HasRegenCd = true, RegenDelaySec = 5f, RegenPctPer5Sec = 0.05f,
                BaseChestHealingFoods = new List<BaseChestHealFood>
                {
                    new BaseChestHealFood { ItemId = "HeartBerry", Count = 12 },
                    new BaseChestHealFood { ItemId = "Mushroom", Count = 8 },
                },
            },
        };
        string noteWithBase = AIReportVitals.HpNote(hurtNoBag);
        Check(noteWithBase.Contains(" 기지 상자 회복 음식: HeartBerry 12, Mushroom 8."),
            "CASU-8a: HpNote appends base chest healing foods when Hp < MaxHp and BagHeals is empty (" + noteWithBase + ")");

        var fullHp = new ReportVitalsFacts
        {
            Hp = new HpFact
            {
                Hp = 100, MaxHp = 100, HasRegenCd = true, RegenDelaySec = 5f, RegenPctPer5Sec = 0.05f,
                BaseChestHealingFoods = hurtNoBag.Hp.BaseChestHealingFoods,
            },
        };
        Check(!AIReportVitals.HpNote(fullHp).Contains("기지 상자 회복 음식"),
            "CASU-8b: HpNote omits base chest healing foods at full HP");

        var hurtWithBag = new ReportVitalsFacts
        {
            Hp = new HpFact
            {
                Hp = 40, MaxHp = 100, HasRegenCd = true, RegenDelaySec = 5f, RegenPctPer5Sec = 0.05f,
                BagHeals = new List<BagHealFood> { new BagHealFood { ItemId = "HealingPotion", Count = 2, HealInfo = "체력 +50" } },
                BaseChestHealingFoods = hurtNoBag.Hp.BaseChestHealingFoods,
            },
        };
        Check(!AIReportVitals.HpNote(hurtWithBag).Contains("기지 상자 회복 음식"),
            "CASU-8c: HpNote omits base chest healing foods when bag already has healing food");

        var hurtNoBase = new ReportVitalsFacts
        {
            Hp = new HpFact { Hp = 40, MaxHp = 100, HasRegenCd = true, RegenDelaySec = 5f, RegenPctPer5Sec = 0.05f },
        };
        Check(!AIReportVitals.HpNote(hurtNoBase).Contains("기지 상자 회복 음식"),
            "CASU-8d: HpNote stays unchanged when BaseChestHealingFoods is empty");

        // StepFeedRule.Effects predicate matches CaptureBaseChestHealingFoods contract (positive heal && !hurts).
        StepFeedRule.Effects(new[] { ("HealthAddition", 25, 0f) }, out _, out _, out bool healsPos, out bool hurtsPos);
        StepFeedRule.Effects(new[] { ("HealthAddition", 25, 0f), ("HealthReduction", 10, 5f) }, out _, out _, out bool healsMix, out bool hurtsMix);
        StepFeedRule.Effects(new[] { ("MaxHealthAddition", 25, 60f) }, out _, out _, out bool healsMaxOnly, out bool hurtsMaxOnly);
        Check(healsPos && !hurtsPos && healsMix && hurtsMix && !healsMaxOnly && !hurtsMaxOnly,
            "CASU-8e: StepFeedRule.Effects separates positive healing foods from harmful or non-healing foods");

        // Multi-chest shared budget deduction: A(5) + B(5), others hold 7 -> SharedBudget=3 => total 3 (never 6).
        var multiEntries = new List<BaseChestHealInput>
        {
            new BaseChestHealInput { ItemId = "HeartBerry", InChest = 5, Shared = true, BoardN = 5, MineUnseen = 0, SharedBudget = 3 },
            new BaseChestHealInput { ItemId = "HeartBerry", InChest = 5, Shared = true, BoardN = 5, MineUnseen = 0, SharedBudget = 3 },
            new BaseChestHealInput { ItemId = "GlowTulip", InChest = 4, Shared = true, BoardN = 2, MineUnseen = 0, SharedBudget = 1 }, // outside=2 + min(2,1)=1 => 3
            new BaseChestHealInput { ItemId = "Carrock", InChest = 2, Shared = false },
        };
        var summed = AIReportVitals.SumBaseChestHealingFoods(multiEntries, maxItems: 6);
        Check(summed != null && summed.Count == 3
            && summed[0].ItemId == "GlowTulip" && summed[0].Count == 3
            && summed[1].ItemId == "HeartBerry" && summed[1].Count == 3
            && summed[2].ItemId == "Carrock" && summed[2].Count == 2,
            $"CASU-8f: SumBaseChestHealingFoods deducts shared budget once across chests (5+5-7=3), preserves outside excess, and sorts deterministically ({(summed != null ? string.Join(",", summed.ConvertAll(x => $"{x.ItemId}:{x.Count}")) : "null")})");

        // Own stale seal invalidated when current planned damage exceeds NeedDamage or chest enters a base.
        var ownSeal = new ChestWay(true, 100, false, 0, 0, "", true, 125, 90, "");
        var ownClearedByTool = AIReportStock.MergeChestWay(ownSeal, null, myPlannedDamage: 150, inBase: false);
        var ownClearedByBase = AIReportStock.MergeChestWay(ownSeal, null, myPlannedDamage: 90, inBase: true);
        var ownKept = AIReportStock.MergeChestWay(ownSeal, null, myPlannedDamage: 120, inBase: false);
        Check(!ownClearedByTool.NoWay && !ownClearedByTool.ToolSeal
            && !ownClearedByBase.NoWay && !ownClearedByBase.ToolSeal
            && ownKept.ToolSeal && ownKept.NeedDamage == 125 && ownKept.TestedDamage == 120,
            "CASU-8g: MergeChestWay invalidates stale own ChestToolSeal when tool damage exceeds NeedDamage or chest enters base");

        // StoreAsk.ForceUnused preserves [안 씀]-only routing even after avoided chest strips NamedKey.
        bool prevUnused = ChestRoleTable.UnusedOn;
        ChestRoleTable.UnusedOn = true;
        try
        {
            var uRoles = new ChestRoleTable { Assigned = true };
            var u1r = uRoles.Of("u1"); u1r.Keep = true; u1r.Unused = true;
            var u2r = uRoles.Of("u2"); u2r.Keep = true; u2r.Unused = true;
            uRoles.Of("g1").R[ChestGroup.Gear] = 1;
            var uRows = new List<SortChest>
            {
                new SortChest { Key = "u1", X = 1, Y = 0, Opened = true, Live = true, Slots = 10, Free = 5 },
                new SortChest { Key = "u2", X = 2, Y = 0, Opened = true, Live = true, Slots = 10, Free = 5 },
                new SortChest { Key = "g1", X = 0, Y = 0, Opened = true, Live = true, Slots = 10, Free = 5 },
            };
            var uFiltered = AIStoreRoute.FilterAvoided(uRows, "chest:1,0", new[] { "1,0" });
            var uItems = new List<StoreItem> { new StoreItem { Item = "CopperSword", N = 1, Stack = 1, Group = ChestGroup.Gear, Slot = 3 } };
            var uExp = AIChestSort.Expand(new StoreAsk { Item = "CopperSword", Slot = 3, Count = 1, NamedKey = null, ForceUnused = true }, uItems, uFiltered, uRoles, true, 0, 0);
            var uFilteredAll = AIStoreRoute.FilterAvoided(uRows, "chest:2,0", new[] { "1,0", "2,0" });
            var uExpNone = AIChestSort.Expand(new StoreAsk { Item = "CopperSword", Slot = 3, Count = 1, NamedKey = null, ForceUnused = true }, uItems, uFilteredAll, uRoles, true, 0, 0);
            Check(uExp.Next == ExpandNext.Run && uExp.Steps.Count == 1 && uExp.Steps[0].Chest == "u2"
                && uExpNone.Next == ExpandNext.Blocked && uExpNone.UnusedFull,
                $"CASU-8h: StoreAsk.ForceUnused routes avoided [안 씀] gear only to another [안 씀] chest or UnusedFull NoRoom, never to regular gear chest (next={uExp.Next}/{uExpNone.Next}, unusedFull={uExpNone.UnusedFull})");

            // UnusedRoom orders [안 씀] chests by way-rank, then distance, then key without pre-excluding ranked chests.
            var urPref = new UnusedRoom(uRows, uRoles, 0, 0, (cx, cy) => cx == 1 ? 1 : 0);
            var urFirst = urPref.Next();
            var urOnlyRanked = new UnusedRoom(uRows, uRoles, 0, 0, (cx, cy) => cx == 1 ? 2 : 1);
            var urFallback = urOnlyRanked.Next();
            Check(urFirst != null && urFirst.Key == "u2"
                && urFallback != null && urFallback.Key == "u2",
                $"CASU-8j: UnusedRoom prefers rank 0 and falls back to lowest ranked [안 씀] chest (first={urFirst?.Key}, fallback={urFallback?.Key})");

            string tidySrc = Src("AIShare.Tidy.cs");
            string unusedMoveSrc = Src("AIPlanner.UnusedMove.cs");
            string storeRouteSrc = Src("AIShare.StoreRoute.cs");
            Check(tidySrc.Contains("maxRank: 2")
                && unusedMoveSrc.Contains("maxRank: 2")
                && storeRouteSrc.Contains("if (tidyOnly)")
                && storeRouteSrc.Contains("b = AIShareBases.Main(SharedBases());")
                && storeRouteSrc.Contains("if (wayBlocked && !tidyOnly) skipNoAlt = true;"),
                "CASU-8k: explicit tidy uses maxRank=2, pins CodeStoreRepick to main base, and does not pre-skip ranked chests before trying");
        }
        finally { ChestRoleTable.UnusedOn = prevUnused; }
    }

    static void RecoveryChestSupply()
    {
        Check(AIBaseStockTake.ConfirmedTable(true, true, 100)
            && !AIBaseStockTake.ConfirmedTable(false, true, 100)
            && !AIBaseStockTake.ConfirmedTable(true, false, 100)
            && !AIBaseStockTake.ConfirmedTable(true, true, 0),
            "CASU-9a: only fresh, opened board counts qualify for recovery supply");

        var entries = new List<BaseChestHealInput>();
        for (int i = 0; i < 6; i++)
            entries.Add(new BaseChestHealInput { ItemId = "Food" + i, InChest = 5, OpenedUnix = 100, Food = true });
        entries.Add(new BaseChestHealInput { ItemId = "HealingPotion", InChest = 2, OpenedUnix = 200, Shared = true, BoardN = 2, SharedBudget = 1 });
        entries.Add(new BaseChestHealInput { ItemId = "HealingPotion", InChest = 1, OpenedUnix = 150, Shared = true, BoardN = 1, SharedBudget = 1 });
        entries.Add(new BaseChestHealInput { ItemId = "HeartBerry", InChest = 4, OpenedUnix = 130, Food = true, Shared = true, BoardN = 4 });
        var supply = AIReportVitals.ChestSupply(entries);
        var potion = supply.Find(x => x.ItemId == "HealingPotion");
        var berry = supply.Find(x => x.ItemId == "HeartBerry");
        Check(supply.Count == 8 && potion != null && potion.Total == 3 && potion.Available == 1
            && potion.OpenedUnix == 150 && !potion.Food && berry != null && berry.Total == 4 && berry.Available == 0 && berry.Food
            && !AIReportVitals.SumBaseChestHealingFoods(entries).Exists(x => x.ItemId == "HealingPotion"),
            "CASU-9b: supply keeps the seventh heal and fully reserved food, applying the quota once at the earliest read");
    }

    static void WiringChecks()
    {
        string inv = Src("AIInventory.cs");
        string invGiveSpot = Src("AIInventory.GiveSpot.cs");
        string bas = Src("AIBase.cs");
        string planner = Src("AIPlanner.cs");
        string plannerMats = Src("AIPlanner.Materials.cs");
        string plannerShare = Src("AIPlanner.Share.cs");
        string plannerStoreRoute = Src("AIPlanner.StoreRoute.cs");
        string gather = Src("AIReportGather.cs");
        string shares = Src("AIShare.Shares.cs");
        var gatherTree = RoslynRules.Parse("AIReportGather.cs");
        var baseTree = RoslynRules.Parse("AIBase.cs");
        string runBody = RoslynRules.Compact(RoslynRules.FindMethod(gatherTree, "Run", "AIReportGather"));
        string baseFoodsBody = RoslynRules.Compact(RoslynRules.FindMethod(baseTree, "CaptureConfirmedBaseChestFoods", "AIBase"));
        string safeCondBody = RoslynRules.Compact(RoslynRules.FindMethod(baseTree, "CheckEdibleEffects", "AIBase"));
        int confirmedIdx = baseFoodsBody.IndexOf("anyConfirmedChest=true;", StringComparison.Ordinal);
        int emptySkipIdx = baseFoodsBody.IndexOf("m.items.Count==0", StringComparison.Ordinal);
        int uncheckedIdx = baseFoodsBody.IndexOf("hasUncheckedEdible=true;", StringComparison.Ordinal);
        int checkedAssignIdx = baseFoodsBody.IndexOf("baseChestEdibleChecked=wantEdible&&anyConfirmedChest&&!hasUncheckedEdible;", StringComparison.Ordinal);

        Check(inv.Contains("AIChestWay.PlanFound(memory.tile)") && bas.Contains("AIChestWay.PlanFound(m.tile)"),
            "CASU-W1: route-plan success calls AIChestWay.PlanFound in AIInventory.cs and AIBase.cs");
        Check(bas.Contains("AIWayLayer.Memory.ReleaseChestToolSealAll(t)") && bas.Contains("if (reachDist > AIBase.ChestReach)"),
            "CASU-W2: AIBase NoteOpened releases ChestToolSeal across members and TakeSkill re-verifies ChestReach before NoteOpened");
        Check(!planner.Contains("UseRefused(") && !planner.Contains("PullBackCutForInvalidUse(")
            && planner.Contains("TakeForInvalidUseWhy(") && plannerMats.Contains("TakeForInvalidUseWhy(")
            && plannerShare.Contains("if (IsInvalidUseStep(S.Plan.Current)) return;")
            && plannerStoreRoute.Contains("|| IsInvalidUseStep(st)) return st;")
            && invGiveSpot.Contains("internal static string InvalidUseWhy(") && inv.Contains("InvalidUseWhy("),
            "CASU-W3: plan-intake UseRefused removed; immediate block uses AIInventory.InvalidUseWhy, TakeForInvalidUseWhy, and skips auto-store before invalid use");
        Check(runBody.Contains("F.ChestPeerSeals=CaptureChestPeerSeals(") && runBody.Contains("CaptureBaseChestFoods(server,player,F);")
            && baseFoodsBody.Contains("AIShare.ChestShareInfoReadOnly(") && !baseFoodsBody.Contains("AIShare.ChestTakeAllowed(")
            && confirmedIdx > 0 && emptySkipIdx > confirmedIdx
            && uncheckedIdx > 0 && checkedAssignIdx > uncheckedIdx
            && baseFoodsBody.Contains("AICook.IsCookedFood(")
            && safeCondBody.Contains(".isNegative") && baseFoodsBody.Contains("ConditionsTable.GetTable()")
            && shares.Contains("Registry.UnseenChestTakeReadOnly(") && !gather.Contains("AICombatArms"),
            "CASU-W4: AIReportGather.Run captures confirmed base foods via single read-only AIBase.CaptureConfirmedBaseChestFoods (anyConfirmedChest before empty skip, hasUncheckedEdible before baseChestEdibleChecked)");
        string capture = RoslynRules.Compact(RoslynRules.FindMethod(gatherTree, "CaptureBaseChestFoods", "AIReportGather"));
        string bagSupply = RoslynRules.Compact(RoslynRules.FindMethod(baseTree, "InspectBagSupply", "AIBase"));
        var cookTree = RoslynRules.Parse("AICook.cs");
        string dishVariant = RoslynRules.Compact(RoslynRules.FindMethod(cookTree, "MatchesDishVariant", "AICook"));
        Check(capture.Contains("BaseId=f.StandingBaseId")
            && baseFoodsBody.Contains("chest.Way.NoWay")
            && baseFoodsBody.Contains("AIBaseStockTake.ConfirmedTable(")
            && baseFoodsBody.Contains("AIReportVitals.ChestSupply(")
            && baseFoodsBody.Contains("CheckEdibleEffects(")
            && !baseFoodsBody.Contains("AIFood.HungerAdd("),
            "CASU-W5: standing-base recovery chest capture excludes NoWay/unconfirmed stock and reads hunger without AIFood cache");
        Check(bagSupply.Contains("AICook.IsCookedFood(")
            && bagSupply.Contains("AICook.MatchesDishVariant(")
            && dishVariant.Contains(".rareVersion") && dishVariant.Contains(".epicVersion")
            && bagSupply.Contains("CheckEdibleEffects(")
            && !bagSupply.Contains("AIFood.HungerAdd(")
            && safeCondBody.Contains("AICook.Effects(") && safeCondBody.Contains("StepFeedRule.Effects("),
            "CASU-W6: bag recovery supply supports Rare/Epic cooked variants and reads healing/hunger without AIFood cache");
    }
}
