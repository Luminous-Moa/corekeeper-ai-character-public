// CaptureTests — offline execution checks for AISmelt.Facts, AICook.Facts, and AIReportWorld.Facts.
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

public static class CaptureTests
{
    public static void Run()
    {
        TestSmeltCaptureCanDo();
        TestSmeltCaptureStations();
        TestCookCaptureReport();
        TestWorldGatherCapture();
        TestGearReadAndHeldShortageCapture();
        TestObsPrepAndTeamExclusionCapture();
    }

    static void TestSmeltCaptureCanDo()
    {
        AISmelt.Reset();
        var world = new World();
        var player = world.EntityManager.New();
        var liveEnt = world.EntityManager.New();
        var bar = new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);

        AISmelt.Now = 1000;
        AISmelt.OnStationRecipes = (_, id) => id == ObjectID.Furnace
            ? new[] { ObjectID.CopperBar, ObjectID.Glass, ObjectID.TinBar }
            : new[] { ObjectID.CopperBar };
        AISmelt.OnRecipe = (_, id, item) => item == ObjectID.CopperBar ? bar : null;
        AISmelt.OnUnsupported = (_, id, item) => item == ObjectID.Glass ? new SmeltUnsupported { Kind = SmeltUnsupportedKind.Tag, Tag = "Fuel", Material = "Coal" } : null;
        AISmelt.OnSlotRoom = (_, e, slot, unit) => e == liveEnt && slot == 0 ? 777 : 0;
        var unseenChest = new StockChest { Key = "chest:InventoryChest@2,3", X = 2, Y = 3 };
        AISmelt.OnMaterials = (k, mat) => (bag: 10, chests: 5, unseen: new List<StockChest> { unseenChest });

        var known = new List<AISmelt.Known>();
        // Index 0: live furnace (live != null -> uses SlotRoom)
        known.Add(TestCaptureInputs.SmeltKnown("station:Furnace@1,0", ObjectID.Furnace, 1, 0, liveEnt,
            new SmeltView { Key = "station:Furnace@1,0", Station = "Furnace", InputItem = "CopperOre", InputN = 10, TimerLeft = 3f, Visible = true, SeenUnix = 1000 }));
        // Index 1: remembered furnace (live == null -> uses AISmeltRules.RememberedInputRoom)
        var memView = new SmeltView { Key = "station:SmelterKiln@2,0", Station = "SmelterKiln", InputItem = "CopperOre", InputN = 15, TimerLeft = 4f, Visible = false, SeenUnix = 996 };
        known.Add(TestCaptureInputs.SmeltKnown("station:SmelterKiln@2,0", ObjectID.SmelterKiln, 2, 0, null, memView));
        // Indices 2..6: total 7 stations to verify 6-station cap
        for (int i = 2; i < 7; i++)
            known.Add(TestCaptureInputs.SmeltKnown($"station:SmelterKiln@{i + 1},0", ObjectID.SmelterKiln, i + 1, 0));

        var emptyRes = AISmelt.CaptureCanDo(world, player, null);
        var res = AISmelt.CaptureCanDo(world, player, known);
        int expectedMemRoom = AISmeltRules.RememberedInputRoom(memView, bar);

        Program.Check(emptyRes.Count == 0 && res.Count == 6 && !res.Exists(x => x.Key == "station:SmelterKiln@7,0"),
            "RC1 AISmelt.CaptureCanDo handles null input and truncates station list to top 6");

        var st0 = res[0];
        var supportedRow = st0.Rows.Find(r => r.Output == "CopperBar");
        var unsupportedRow = st0.Rows.Find(r => r.Output == "Glass");
        Program.Check(st0.Rows.Count == 2
            && supportedRow != null && supportedRow.Unsupported == null
            && unsupportedRow != null && unsupportedRow.Unsupported != null && unsupportedRow.Unsupported.Kind == SmeltUnsupportedKind.Tag
            && unsupportedRow.Unsupported.Tag == "Fuel" && unsupportedRow.Unsupported.Material == "Coal"
            && !st0.Rows.Exists(r => r.Output == "TinBar"),
            "RC2 AISmelt.CaptureCanDo emits Unsupported rows (the kind, tag and material) and skips supported-null recipes");

        var st1 = res[1];
        var memRow = st1.Rows[0];
        var unkRow = res[2].Rows[0];
        int expectedLiveRoom = AISmeltRules.RememberedInputRoom(known[0].view, bar);
        string unkText = AIReportWorld.SmeltCanDoJson(new ReportWorldFacts { Smelt = new SmeltStateFacts { CanDo = new List<SmeltCanDoStationFact> { res[2] } } }, s => s);
        Program.Check(AISmelt.SlotRoomCalls == 0
            && supportedRow.InputRoom == expectedLiveRoom
            && memRow.InputRoom == expectedMemRoom
            && supportedRow.ChestScope == AIStockScope.NearKind.Smelt
            && supportedRow.Bag == 10 && supportedRow.Chests == 5
            && supportedRow.Unseen.Count == 1 && supportedRow.Unseen[0].X == 2 && supportedRow.Unseen[0].Y == 3
            && AIStockScope.UnseenWords(supportedRow.Unseen) == "안을 모르는 상자 1개((2,3))"
            && supportedRow.LeftNow > 0f && supportedRow.InputRoom >= 0 && memRow.InputRoom >= 0
            && unkRow.InputRoom == -1 && unkRow.LeftNow < 0f
            && unkText.Contains("시설 칸 미확인 — 입력 여유·최대 수·남은 시간 미확인") && !unkText.Contains("9999"),
            "RC3 AISmelt.CaptureCanDo derives InputRoom from single-read snapshot without SlotRoom re-reads, keeps near-smelt scope/unseen chests, and marks unknown stations with InputRoom=-1 (N11')");
    }

    static void TestSmeltCaptureStations()
    {
        AISmelt.Reset();
        var world = new World();
        var bar = new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
        AISmelt.OnInputRecipe = (_, id, v) => v.InputItem == "CopperOre" ? bar : null;

        // One load matching a known station (not duplicated as FromLoadOnly) and one load-only station
        AISmelt.S.loads["station:Furnace@1,0"] = new SmeltLoad { Key = "station:Furnace@1,0", Output = "CopperBar", Input = "CopperOre", PerOutput = 5, Seconds = 4f, Expected = 2 };
        AISmelt.S.loads["station:Furnace@99,0"] = new SmeltLoad { Key = "station:Furnace@99,0", Output = "TinBar", Input = "TinOre", PerOutput = 5, Seconds = 4f, Expected = 3 };
        // Known station whose InputRecipe returns null so it falls back to SmeltLoad
        AISmelt.S.loads["station:Furnace@2,0"] = new SmeltLoad { Key = "station:Furnace@2,0", Output = "TinBar", Input = "TinOre", PerOutput = 5, Seconds = 4f, Expected = 2 };

        var known = new List<AISmelt.Known>();
        for (int i = 0; i < 7; i++)
        {
            string key = $"station:Furnace@{i + 1},0";
            string input = i == 1 ? "TinOre" : "CopperOre";
            known.Add(new AISmelt.Known
            {
                key = key,
                id = ObjectID.Furnace,
                tile = new int2(i + 1, 0),
                view = new SmeltView { Key = key, Station = "Furnace", InputItem = input, InputN = 10, OutputItem = "", OutputN = 0, TimerLeft = 2f, Visible = true, SeenUnix = 1000 },
            });
        }

        var stations = AISmelt.CaptureStations(world, known, 1000);
        int top6Count = 0;
        for (int i = 0; i < 6; i++) if (stations[i].InTop6 && !stations[i].FromLoadOnly) top6Count++;
        var seventh = stations[6];
        var loadOnly = stations.FindAll(s => s.FromLoadOnly);

        Program.Check(stations.Count == 8
            && top6Count == 6
            && seventh.Key == "station:Furnace@7,0" && !seventh.InTop6 && !seventh.FromLoadOnly && seventh.HasView
            && stations[1].PendingItem == "TinBar" && stations[1].Pending == 2
            && loadOnly.Count == 1 && loadOnly[0].Key == "station:Furnace@99,0" && loadOnly[0].Load?.Expected == 3,
            "RC4 AISmelt.CaptureStations marks top 6 InTop6=true, 7th InTop6=false, falls back to load recipe, and appends S.loads-only entries as FromLoadOnly=true");

        var wf = new ReportWorldFacts { Unix = 1000, Smelt = new SmeltStateFacts { Stations = stations } };
        string reportJson = AIReportWorld.SmeltStationsJson(wf, null, s => s);
        string bridgeJson = AIReportWorld.BridgeJson(wf, s => s);
        Program.Check(!reportJson.Contains("station:Furnace@7,0") && reportJson.Contains("station:Furnace@99,0")
            && bridgeJson.Contains("station:Furnace@7,0") && !bridgeJson.Contains("station:Furnace@99,0"),
            "RC5 CaptureStations output routes 7th observed station to BridgeJson and FromLoadOnly station to report text");

        // B2 T13 + N11': base unknown station (including 7th), teammate base read (blocked/timer-hidden quantities preserved), valid empty base station, and outside-base unviewed station
        var baseKnown = new List<AISmelt.Known>();
        // 0: base unknown (board-only, never read)
        baseKnown.Add(TestCaptureInputs.SmeltKnown("station:Furnace@11,0", ObjectID.Furnace, 11, 0, null, null, inBase: true, baseState: null));
        // 1: base read by teammate (output-blocked with TinOre -> TinBar pending + CopperBar output preserved!)
        var tin = new SmeltRecipe("TinBar", "TinOre", 5, 4f);
        AISmelt.OnInputRecipe = (_, id, v) => v.InputItem == "CopperOre" ? bar : v.InputItem == "TinOre" ? tin : null;
        baseKnown.Add(TestCaptureInputs.SmeltKnown("station:Furnace@12,0", ObjectID.Furnace, 12, 0, null, null, inBase: true,
            baseState: new BoardStation { Key = "station:Furnace@12,0", Kind = "Furnace", X = 12, Y = 0, Process = true, StateKnown = true, StateMs = 995_000, InputItem = "TinOre", InputN = 10, OutputItem = "CopperBar", OutputN = 3, Coming = 2, Left = -1f, Blocked = true, BlockedWhy = "출력 칸의 CopperBar 때문에 TinBar이(가) 나올 자리 없음" }));
        // 2: base valid empty read (InputN=0, OutputN=0 -> NOT unknown)
        baseKnown.Add(TestCaptureInputs.SmeltKnown("station:Furnace@13,0", ObjectID.Furnace, 13, 0, null, null, inBase: true,
            baseState: new BoardStation { Key = "station:Furnace@13,0", Kind = "Furnace", X = 13, Y = 0, Process = true, StateKnown = true, StateMs = 996_000, InputItem = "", InputN = 0, OutputItem = "", OutputN = 0, Coming = 0, Left = -1f }));
        // 3: base timer-hidden read (quantities preserved!)
        baseKnown.Add(TestCaptureInputs.SmeltKnown("station:Furnace@14,0", ObjectID.Furnace, 14, 0, null, null, inBase: true,
            baseState: new BoardStation { Key = "station:Furnace@14,0", Kind = "Furnace", X = 14, Y = 0, Process = true, StateKnown = true, StateMs = 997_000, InputItem = "CopperOre", InputN = 15, OutputItem = "CopperBar", OutputN = 2, Coming = 3, Left = -1f, TimerHidden = true }));
        // 4: outside-base unviewed station (must NOT appear in world_facts v4)
        baseKnown.Add(TestCaptureInputs.SmeltKnown("station:Furnace@50,50", ObjectID.Furnace, 50, 50, null, null, inBase: false, baseState: null));
        // 5, 6: two more base unknown stations so index 6 is the 7th station (outside top 6, still emitted in v4!)
        baseKnown.Add(TestCaptureInputs.SmeltKnown("station:Furnace@15,0", ObjectID.Furnace, 15, 0, null, null, inBase: true, baseState: null));
        baseKnown.Add(TestCaptureInputs.SmeltKnown("station:Furnace@16,0", ObjectID.Furnace, 16, 0, null, null, inBase: true, baseState: null));

        var b2Stations = AISmelt.CaptureStations(world, baseKnown, 1000);
        var b2Wf = new ReportWorldFacts { Unix = 1000, Smelt = new SmeltStateFacts { Stations = b2Stations } };
        string b2Bridge = AIReportWorld.BridgeJson(b2Wf, s => s);
        string b2Report = AIReportWorld.SmeltStationsJson(b2Wf, new HashSet<string> { "station:Furnace@11,0", "station:Furnace@12,0" }, s => s);
        Program.Check(b2Bridge.StartsWith("{\"v\":5,", StringComparison.Ordinal)
            && b2Bridge.Contains("{\"key\":\"station:Furnace@11,0\",\"unknown\":true}")
            && b2Bridge.Contains("{\"key\":\"station:Furnace@16,0\",\"unknown\":true}")
            && b2Bridge.Contains("\"key\":\"station:Furnace@12,0\",\"pending_item\":\"TinBar\",\"pending\":2,\"out_item\":\"CopperBar\",\"out_now\":3,\"left_s\":-1,\"done_est\":false,\"stalled\":true")
            && b2Bridge.Contains("\"key\":\"station:Furnace@13,0\",\"pending_item\":\"\",\"pending\":0,\"out_item\":\"\",\"out_now\":0,\"left_s\":-1,\"done_est\":false,\"stalled\":false")
            && b2Bridge.Contains("\"key\":\"station:Furnace@14,0\",\"pending_item\":\"CopperBar\",\"pending\":3,\"out_item\":\"CopperBar\",\"out_now\":2,\"left_s\":-1,\"done_est\":false,\"stalled\":true")
            && !b2Bridge.Contains("station:Furnace@50,50")
            && !b2Report.Contains("station:Furnace@16,0")
            && !b2Report.Contains("station:Furnace@11,0"),
            "RC5b B2 CaptureStations emits v5 unknown base rows (including 7th & team-shown), preserves blocked/timer-hidden/empty base reads, and keeps outside-base unviewed omitted");

        // B3 T13+T14: single-read consistency across CaptureBaseFurnaceStates (team.base + team.shared), CaptureStations (recovered smelt_stations + world_facts), and CaptureCanDo.
        const long b3Unix = 1500;
        const long b3Ms = b3Unix * 1000L;
        var b3Known = new List<AISmelt.Known>
        {
            TestCaptureInputs.SmeltKnown("station:Furnace@21,0", ObjectID.Furnace, 21, 0, null, null, inBase: true,
                baseState: new BoardStation { Key = "station:Furnace@21,0", Kind = "Furnace", X = 21, Y = 0, Process = true, StateKnown = true, StateMs = b3Ms, InputItem = "CopperOre", InputN = 10, OutputItem = "CopperBar", OutputN = 4, ComingItem = "CopperBar", Coming = 2, Left = 7f },
                freshRead: true),
            TestCaptureInputs.SmeltKnown("station:Furnace@22,0", ObjectID.Furnace, 22, 0, null, null, inBase: true,
                baseState: new BoardStation { Key = "station:Furnace@22,0", Kind = "Furnace", X = 22, Y = 0, Process = true, StateKnown = true, StateMs = (b3Unix - 180) * 1000L, InputItem = "CopperOre", InputN = 10, OutputItem = "CopperBar", OutputN = 4, ComingItem = "CopperBar", Coming = 2, Left = 7f },
                freshRead: false),
            TestCaptureInputs.SmeltKnown("station:Furnace@23,0", ObjectID.Furnace, 23, 0, null, null, inBase: true, baseState: null, freshRead: false),
        };
        var b3FurnaceMap = AISmelt.CaptureBaseFurnaceStates(b3Known);
        var b3St = AISmelt.CaptureStations(world, b3Known, b3Unix);
        var b3Wf = new ReportWorldFacts { Unix = b3Unix, Smelt = new SmeltStateFacts { Stations = b3St } };
        var b3Board = new ShareBoard();
        foreach (var k in b3Known)
            b3Board.PutBaseStationPresence(new BoardStation { Key = k.key, Kind = "Furnace", X = k.tile.x, Y = k.tile.y, SeenMs = b3Ms, Process = true });
        var b3Bases = new List<ShareBase> { new ShareBase("base", true, 20, 0) };
        var b3Team = AIShareBoard.BuildTeam(b3Board, "Claude", new HashSet<string>(b3FurnaceMap.Keys), b3Bases, 20, 0, new List<TeamSharedRow>(), null, ms => AIBaseStock.Ago(b3Ms, ms), b3Ms, null, null, null, b3FurnaceMap);
        string b3TeamLine = string.Join(" | ", AIShareBoard.RenderBaseLines(b3Team));
        string b3Recovered = AIReportWorld.SmeltStationsJson(b3Wf, null, s => s);
        string b3V4 = AIReportWorld.BridgeJson(b3Wf, s => s);
        var b3RepStations = b3Board.ReportBaseFurnaceStations((x, y) => AIShareBases.InAny(b3Bases, x, y), b3FurnaceMap);
        var b3Eval = AIShareClaims.EvaluateReportItemShare(null, b3Board.ChestStockOf("CopperBar", (x, y) => AIShareBases.InAny(b3Bases, x, y)), b3RepStations, "Claude", "CopperBar", b3Ms, smeltOrderOn: false, null, null, includeOutsideBase: false);
        Program.Check(b3TeamLine.Contains("station:Furnace@21,0 가공 중(CopperOre 10→CopperBar, 약 7초, 출력 4), 방금 읽음")
            && b3TeamLine.Contains("station:Furnace@22,0 가공 중(CopperOre 10→CopperBar, 약 7초, 출력 4), 마지막 판독 3분 전")
            && b3TeamLine.Contains("station:Furnace@23,0 칸 미확인")
            && b3Recovered.Contains("station:Furnace@21,0: 입력 CopperOre 10개(CopperBar 2개분), 출력 CopperBar 4개(기지 공용), 남은 약 7초, 방금 읽음")
            && b3Recovered.Contains("station:Furnace@22,0: 입력 CopperOre 10개(CopperBar 2개분), 출력 CopperBar 4개(기지 공용), 남은 약 7초, 마지막 판독 3분 0초 전")
            && b3Recovered.Contains("station:Furnace@23,0: 칸 미확인")
            && b3V4.Contains("\"key\":\"station:Furnace@22,0\",\"pending_item\":\"CopperBar\",\"pending\":2,\"out_item\":\"CopperBar\",\"out_now\":4,\"left_s\":7,\"done_est\":false,\"stalled\":false")
            && b3V4.Contains("{\"key\":\"station:Furnace@23,0\",\"unknown\":true}")
            && b3Eval.Valid && b3Eval.Stock.StationNow == 8 && b3Eval.Stock.StationComing == 4 && b3Eval.Count.StockNow == 8 && b3Eval.Count.Coming == 4,
            "RC5c B3 CaptureBaseFurnaceStates aligns team.base, team.shared (ReportBaseFurnaceStations+EvaluateReportItemShare), recovered smelt_stations, and world_facts on one read snapshot");

        // B4 T15: ComputeReportSmeltUsable on captured stations (fresh + unloaded + unknown) flows through BridgeJson v4 smelt.usable.
        var b4Reg = new ShareRegistry();
        b4Reg.Publish(new SharePublish { Member = "Claude", Index = 0, Source = "llm:c#1" }, b3Ms);
        b4Reg.Publish(new SharePublish { Member = "Gemini", Index = 1, Source = "llm:g#1" }, b3Ms);
        var b4Order = new SmeltOrderBook();
        // Furnace@21,0 (4 out + 2 pending): Claude put 1 first, Gemini put 4 next -> Gemini holds 3 out + 1 pending, Claude usable [1, 1].
        b4Order.NotePut("Claude", "station:Furnace@21,0", "CopperBar", "CopperOre", 1, b3Ms - 6000, per: 5);
        b4Order.NotePut("Gemini", "station:Furnace@21,0", "CopperBar", "CopperOre", 4, b3Ms - 5000, per: 5);
        // Furnace@22,0 (unloaded 4 out + 2 pending): Gemini holds all 6 -> Claude usable [0, 0].
        b4Order.NotePut("Gemini", "station:Furnace@22,0", "CopperBar", "CopperOre", 6, b3Ms - 4000, per: 5);
        var cSig = new SmeltOrderSignal { Member = "Claude" };
        cSig.Holds.Add(SmeltOrderBook.KeyOf("station:Furnace@21,0", "CopperBar"));
        b4Order.Signals["Claude"] = cSig;
        var b4Sig = new SmeltOrderSignal { Member = "Gemini" };
        b4Sig.Holds.Add(SmeltOrderBook.KeyOf("station:Furnace@21,0", "CopperBar"));
        b4Sig.Holds.Add(SmeltOrderBook.KeyOf("station:Furnace@22,0", "CopperBar"));
        b4Order.Signals["Gemini"] = b4Sig;
        var b4Usable = AIShareClaims.ComputeReportSmeltUsable(
            b4Reg, null, AIShareClaims.StationsFromFacts(b3St), "Claude", b3Ms, true, b4Order,
            e => b4Order.StateOf(e, m => b4Reg.Get(m) != null));
        var b4Wf = new ReportWorldFacts { Unix = b3Unix, Smelt = new SmeltStateFacts { Stations = b3St, Usable = b4Usable } };
        string b4V4 = AIReportWorld.BridgeJson(b4Wf, s => s);
        Program.Check(b4Usable["CopperBar"].Out == 1 && b4Usable["CopperBar"].Pending == 1
            && b4V4.Contains("\"usable\":{\"CopperBar\":[1,1]}"),
            "RC5d B4 captured fresh+unloaded+unknown base stations compute smelt.usable [1,1] and emit v4 JSON");
    }

    static void TestCookCaptureReport()
    {
        AICook.Reset();
        var world = new World();
        var player = world.EntityManager.New();

        AICook.Ingredients.Add(ObjectID.HeartBerry);
        AICook.Ingredients.Add(ObjectID.Mushroom);
        AICook.OnPredict = (a, b) =>
        {
            if (a == ObjectID.HeartBerry && b == ObjectID.Mushroom)
                return new AICook.Pair { better = true, cookedHunger = 40, rawA = 10, rawB = 10, label = "HeartBerry+Mushroom", why = "배고픔 이득" };
            if (a == ObjectID.Mushroom && b == ObjectID.Mushroom)
                return new AICook.Pair { better = true, cookedHunger = 25, rawA = 8, rawB = 8, label = "Mushroom+Mushroom", why = "괜찮음" };
            return null;
        };

        // Case A: HungerCD absent x bagFoodCount (1 vs 0) with another member's output in an in-view pot
        AICook.InViewPotsList = new List<AICook.PotView>
        {
            new AICook.PotView { tile = new int2(1, 2), outN = 2, Empty = true, Look = new PotLook { Id = "CookingPot", X = 1, Y = 2, OutId = "CookedSoup", OutN = 2 }, outputMine = false },
        };
        AIInventory.MainBag = new List<ContainedObjectsBuffer>();
        var invEmpty = new Dictionary<ObjectID, int>();

        var noCdWithBag = AICook.CaptureReport(world, player, invEmpty, bagFoodCount: 1, hungerFromObs: 10, nowUnix: 10000);
        var noCdEmptyBag = AICook.CaptureReport(world, player, invEmpty, bagFoodCount: 0, hungerFromObs: 10, nowUnix: 10000);

        // Case B: HungerCD present at boundary 74 (hungry) vs 75 (not hungry when bagFoodCount > 0)
        world.EntityManager.AddComponent<HungerCD>(player);
        var cdHungry = AICook.CaptureReport(world, player, invEmpty, bagFoodCount: 1, hungerFromObs: 74, nowUnix: 10000);
        var cdFull = AICook.CaptureReport(world, player, invEmpty, bagFoodCount: 1, hungerFromObs: 75, nowUnix: 10000);

        Program.Check(!noCdWithBag.CanCook && noCdWithBag.HasOutput
            && noCdEmptyBag.CanCook && noCdEmptyBag.HasOutput
            && cdHungry.CanCook && !cdFull.CanCook,
            "RC6 AICook.CaptureReport evaluates HungerCD presence x empty-bag rule and EatBelow boundary");

        // Case C: SelectCookPairs full-bag-only vs split main slots + MemPots Avoid/AgoText formatting
        AICook.InViewPotsList = new List<AICook.PotView>
        {
            new AICook.PotView { tile = new int2(4, 4), outN = 0, Empty = true, Look = new PotLook { Id = "CookingPot", X = 4, Y = 4 }, outputMine = false },
        };
        var minLook = new PotLook { Id = "CookingPot", X = 2, Y = 2, Dist = 2.8f, InA = "HeartBerry", NA = 1 };
        AICook.S.pots["pot:sec"] = new AICook.PotMem { tile = new int2(1, 1), seenUnix = 9955, lastLook = new PotLook { Id = "CookingPot", X = 1, Y = 1, Dist = 1.4f } };
        AICook.S.pots["pot:min"] = new AICook.PotMem { tile = new int2(2, 2), seenUnix = 9700, lastLook = minLook, avoidUse = new PotUse { Kind = PotUseKind.Avoid, Stalled = true, By = "Grok" }, outN = 0, busy = true };
        AICook.S.pots["pot:hr"] = new AICook.PotMem { tile = new int2(3, 3), seenUnix = 2800, busy = false };

        var fullBagInv = new Dictionary<ObjectID, int>
        {
            [ObjectID.HeartBerry] = 2,
            [ObjectID.Mushroom] = 2,
            [ObjectID.Wood] = 10, // non-ingredient must be filtered out
        };
        // Full bag has pair, main slots empty -> BestText populated, CanCook stays false
        AIInventory.MainBag = new List<ContainedObjectsBuffer>();
        var bagOnlyRes = AICook.CaptureReport(world, player, fullBagInv, bagFoodCount: 1, hungerFromObs: 80, nowUnix: 10000);

        // Split same ingredient across two main slots (1 + 1) -> hasValidMainPair true -> CanCook true
        AIInventory.MainBag = new List<ContainedObjectsBuffer>
        {
            new ContainedObjectsBuffer { objectID = ObjectID.Mushroom, amount = 1 },
            new ContainedObjectsBuffer { objectID = ObjectID.Mushroom, amount = 1 },
        };
        var mainSplitRes = AICook.CaptureReport(world, player, new Dictionary<ObjectID, int> { [ObjectID.Mushroom] = 2 }, bagFoodCount: 1, hungerFromObs: 80, nowUnix: 10000);

        var memSec = bagOnlyRes.MemPots.Find(m => m.X == 1 && m.Y == 1);
        var memMin = bagOnlyRes.MemPots.Find(m => m.X == 2 && m.Y == 2);
        var memHr = bagOnlyRes.MemPots.Find(m => m.X == 3 && m.Y == 3);
        string cookJson = AIReportWorld.CookField(new ReportWorldFacts { Unix = 10000, Cook = new CookFacts { MemPots = bagOnlyRes.MemPots } }, s => s);

        Program.Check(bagOnlyRes.Ingredients.Count == 2
            && bagOnlyRes.BestText == "HeartBerry+Mushroom x2" && bagOnlyRes.BestWhy == "배고픔 이득"
            && !bagOnlyRes.CanCook
            && mainSplitRes.BestText == "Mushroom+Mushroom x1" && mainSplitRes.CanCook
            && memSec != null && memSec.SeenUnix == 9955 && memSec.Avoid == null
            && memMin != null && memMin.SeenUnix == 9700 && memMin.Avoid != null && memMin.Avoid.Stalled && memMin.Avoid.By == "Grok"
            && memMin.Last != null && !ReferenceEquals(memMin.Last, minLook) && memMin.Last.InA == "HeartBerry"
            && memHr != null && memHr.SeenUnix == 2800 && memHr.Last == null
            && cookJson.Contains("(1,1) 화면 밖, 45초 전에 봄: CookingPot (1,1) 1.4칸: 입력 [빈 칸, 빈 칸], 출력 빈 칸;")
            && cookJson.Contains("(2,2) 화면 밖, 5분 전에 봄: CookingPot (2,2) 2.8칸: 입력 [HeartBerry 1, 빈 칸], 출력 빈 칸 — 한쪽 입력만 남아 멈춤(Grok가 넣음);")
            && cookJson.Contains("(3,3) 화면 밖, 2시간 전에 봄: 상태 모름"),
            "RC7 AICook.CaptureReport distinguishes full-bag vs main-slot cook pairs, filters non-ingredients, and captures MemPots SeenUnix/Avoid for CookField");
    }

    static void TestWorldGatherCapture()
    {
        var world = new World();
        var player = world.EntityManager.New();

        // 1. CaptureNearStationKeys
        var nearKeys = AIReportWorldGather.CaptureNearStationKeys(new List<AICraft.Station>
        {
            new AICraft.Station { id = ObjectID.Furnace, pos = new float3(3.7f, 0f, -2.2f) },
            new AICraft.Station { id = ObjectID.WoodenWorkBench, pos = new float3(0.1f, 0f, 5.9f) },
        });
        Program.Check(AIReportWorldGather.CaptureNearStationKeys(null).Count == 0
            && nearKeys.Count == 2
            && nearKeys[0] == "station:Furnace@4,-2"
            && nearKeys[1] == "station:WoodenWorkBench@0,6",
            "RC8 AIReportWorldGather.CaptureNearStationKeys maps station positions through AIBody.TileOf (math.round) into station keys");

        // 2. CaptureFoodSources (visible + learned drops + dropped items -> gather dedup)
        AIMemory.LoadCalls = 0;
        AIFood.HungerMap = new Dictionary<ObjectID, int>
        {
            [ObjectID.Mushroom] = 10,
            [ObjectID.HeartBerry] = 12,
            [ObjectID.GlowTulip] = 8,
            [ObjectID.Wood] = 0,
        };
        AIFoodSource.Entries = new List<AIFoodSource.Entry>
        {
            new AIFoodSource.Entry { info = new AIFoodSource.Info { food = ObjectID.Mushroom, look = new FoodSourceLook { Kind = FoodSourceKind.Ground, Id = "Mushroom", Harvest = "Mushroom", N = 1, Hunger = 10 } }, pos = new float3(4f, 0f, -7f), dist = 5.4f },
        };
        AIDrops.Entries = new List<AIDrops.Entry>
        {
            new AIDrops.Entry { source = AIDrops.RootSource, item = ObjectID.HeartBerry },
            new AIDrops.Entry { source = (int)ObjectID.HeartBerryPlant, item = ObjectID.Mushroom }, // duplicate food id for gather dedup
            new AIDrops.Entry { source = (int)ObjectID.HeartBerryPlant, item = ObjectID.Wood }, // HungerAdd <= 0 skipped
        };
        var obs = new AIObservation
        {
            pos = new float3(0f, 0f, 0f),
            hunger = 65,
            items = new List<AIObservation.DropItem>
            {
                new AIObservation.DropItem { id = ObjectID.GlowTulip, amount = 2, dist = 3.1f },
                new AIObservation.DropItem { id = ObjectID.Wood, amount = 5, dist = 2.0f },
            },
        };
        var gather = new List<string>();
        AIReportWorldGather.CaptureFoodSources(world, player, obs, gather, out var vis, out var drp, out var lrn, out bool visFail, out bool lrnFail);
        Program.Check(AIMemory.LoadCalls == 1
            && !visFail && !lrnFail
            && vis.Count == 1 && vis[0].Source != null && vis[0].Source.Kind == FoodSourceKind.Ground && vis[0].Source.Id == "Mushroom"
            && vis[0].Source.Text == "땅에 난 Mushroom — 부수면 Mushroom가 떨어짐(배고픔 +10)"
            && lrn.Count == 2 && lrn[0].Source == "bigRoot" && lrn[0].Item == "HeartBerry" && lrn[1].Source == "HeartBerryPlant"
            && drp.Count == 1 && drp[0].Id == "GlowTulip" && drp[0].Hunger == 8
            && gather.Count == 3 && gather.Contains("Mushroom") && gather.Contains("HeartBerry") && gather.Contains("GlowTulip"),
            "RC9 AIReportWorldGather.CaptureFoodSources gathers visible, learned (including bigRoot), and dropped foods and deduplicates gather IDs");

        // Isolated failure flags: visible exception leaves learned intact, learned exception leaves visible intact
        var gatherVisErr = new List<string>();
        AIFoodSource.OnVisible = () => throw new InvalidOperationException("vis boom");
        AIReportWorldGather.CaptureFoodSources(world, player, obs, gatherVisErr, out var visE, out _, out var lrnE, out bool vfE, out bool lfE);
        AIFoodSource.OnVisible = null;
        var gatherLrnErr = new List<string>();
        AIDrops.OnSeen = () => throw new InvalidOperationException("lrn boom");
        AIReportWorldGather.CaptureFoodSources(world, player, obs, gatherLrnErr, out var visL, out _, out var lrnL, out bool vfL, out bool lfL);
        AIDrops.OnSeen = null;
        Program.Check(vfE && !lfE && visE.Count == 0 && lrnE.Count == 2
            && !vfL && lfL && visL.Count == 1 && lrnL.Count == 0,
            "RC9b CaptureFoodSources isolates visible vs learned failures independently");
        AIPlayerSpikeMod.Errors.Clear();

        // 3. CapturePlaces (pot-tile station dedup, craft vs maintenance vs non-station, main vs outpost InMain, ores, water, farm)
        AIPlaceGoal.CraftStations = new HashSet<ObjectID> { ObjectID.WoodenWorkBench };
        AIBasePlanPlace.OnInMain = t => t.x <= 10;
        AIEdge.PlanActive = true;
        AIFarm.FieldTilesList = new List<int2> { new int2(3, 4), new int2(10, 0) };
        AIMemory.Ores = new List<(int2, AIMemory.Ore)>
        {
            (new int2(12, -3), new AIMemory.Ore { ore = ObjectID.CopperOre, seenUnix = 950 }),
        };
        AIFarm.KnownWaterTiles = new List<int2> { new int2(0, 6), new int2(0, 8) };

        var rfPlaces = new ReportFacts
        {
            O = new AIObservation { pos = new float3(0f, 0f, 0f) },
            BaseText = "(-5,0)",
            BaseTile = new int2(-5, 0),
            StandingBase = ("base:2", false, 20, 0),
            WorldBases = new List<(string id, bool main, int x, int y, long unix, string by)>
            {
                ("base", true, -5, 0, 100, ""),
                ("base:2", false, 20, 0, 200, "Claude"),
            },
            KnownPots = new List<AICook.PotMem>
            {
                new AICook.PotMem { id = ObjectID.CookingPot, tile = new int2(2, 0), seenUnix = 980, avoidUse = new PotUse { Kind = PotUseKind.Avoid, Putting = true, By = "Grok" } },
            },
            MemoryStations = new List<AIMemory.Station>
            {
                new AIMemory.Station { id = ObjectID.WoodenWorkBench, tile = new int2(2, 0), seenUnix = 980 }, // same tile as pot -> excluded
                new AIMemory.Station { id = ObjectID.Torch, tile = new int2(3, 0), seenUnix = 980 }, // not craft/maintenance -> excluded
                new AIMemory.Station { id = ObjectID.WoodenWorkBench, tile = new int2(4, 0), seenUnix = 970 }, // main base craft station
                new AIMemory.Station { id = ObjectID.SalvageAndRepairStation, tile = new int2(22, 0), seenUnix = 960 }, // outpost maintenance facility
            },
        };
        var placesSnap = AIReportWorldGather.CapturePlaces(world, rfPlaces);
        Program.Check(placesSnap.EdgePlanActive
            && placesSnap.Outposts.Count == 1 && placesSnap.Outposts[0].Id == "base:2" && placesSnap.Outposts[0].By == "Claude"
            && placesSnap.FarmCount == 2 && Math.Abs(placesSnap.FarmMinDist - 5f) < 0.01f
            && placesSnap.Pots.Count == 1 && placesSnap.Pots[0].InMain && placesSnap.Pots[0].Avoid != null && placesSnap.Pots[0].Avoid.Why == "Grok가 넣는 중"
            && placesSnap.Stations.Count == 2
            && placesSnap.Stations[0].Id == "WoodenWorkBench" && placesSnap.Stations[0].X == 4 && placesSnap.Stations[0].InMain
            && placesSnap.Stations[1].Id == "SalvageAndRepairStation" && placesSnap.Stations[1].X == 22 && !placesSnap.Stations[1].InMain
            && placesSnap.Ores.Count == 1 && placesSnap.Ores[0].Ore == "CopperOre"
            && placesSnap.Waters.Count == 2,
            "RC10 AIReportWorldGather.CapturePlaces excludes pot-tile and non-facility stations, separates main vs outpost InMain, and captures ores/water/farm");
        // the base board's stations (PlanStations: my memory plus the stations only another member saw) go to places as well
        rfPlaces.PlanStations = new List<AIMemory.Station>(rfPlaces.MemoryStations)
        {
            new AIMemory.Station { id = ObjectID.WoodenWorkBench, tile = new int2(-9, 0), seenUnix = 990 }, // on the board only
        };
        var boardSnap = AIReportWorldGather.CapturePlaces(world, rfPlaces);
        Program.Check(boardSnap.Stations.Count == 3 && boardSnap.Stations.Exists(st => st.Id == "WoodenWorkBench" && st.X == -9 && st.InMain),
            "RC10b CapturePlaces renders PlanStations (the base board's stations) when present, so the bridge opens what the mod counts as known");
        rfPlaces.PlanStations = null;

        // 4. WorldFactsGather (FarmFacts EmptyAll with/without plan, SeedsInChests = AIReportStock.FarmSeedsCount, CanHome/CanStore/CanCook)
        var pf = new BasePlanFarm { Total = 2 };
        pf.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 2 });
        var pvInput = new FarmPlanViewInput { Farm = pf };
        pvInput.Seeds["HeartBerrySeed"] = 2;
        pvInput.Tiles.Add(new FarmPlanTile { X = 0, Y = 0, Seed = "HeartBerrySeed", InView = true, Tilled = true, Mine = false });
        var planView = FarmPlanView.Make(pvInput);

        var stockWithData = new ReportStockFacts
        {
            FarmSeedsInChests = 19,
            BagStorable = new List<StockBagStorable> { new StockBagStorable { Item = "CopperOre", Count = 4 } },
            PlaceChests = new List<StockPlaceChestRow>
            {
                new StockPlaceChestRow { Key = "chest:InventoryChest@2,0", Dist = 2f },
            },
        };
        var rfWithPlan = new ReportFacts
        {
            Unix = 5000,
            O = new AIObservation { pos = new float3(20f, 0f, 0f), hunger = 60 },
            BaseTile = new int2(0, 0), // dist 20 > StandArrive -> CanHome = true
            Host = new float3(26f, 0f, 8f), // dist 10
            PlacesSnap = new PlacesFacts(),
            Stock = stockWithData,
            CookSnap = new CookFacts { CanCook = true, HasOutput = true },
            FarmWaterKnown = 42,
            FarmPlanText = "밭 계획",
            Farm = new AIFarm.Snap
            {
                plots = 10,
                inView = 8,
                empty = new List<int2> { new int2(0, 0) },
                emptyAll = new List<int2> { new int2(0, 0), new int2(1, 0), new int2(2, 0) },
                growing = new List<int2> { new int2(3, 0) },
                dry = new List<int2>(),
                ripe = new List<int2> { new int2(4, 0) },
                nextRipe = 12.6f,
                seeds = new List<(ObjectID, int)> { (ObjectID.HeartBerrySeed, 5) },
                hoe = ObjectID.WoodHoe,
                can = ObjectID.WaterCan,
                water = 40,
                waterMax = 100,
                plan = planView,
            },
        };
        var peerLive = new PeerBaseLive();
        peerLive.NoPath.Add((42, 16, -1));
        peerLive.FarmGm.Add((15, -6, "HeartBerrySeed", 0, 7));
        rfWithPlan.PeerBaseLive = new PeerBaseLivePayload { ActiveBase = 0 };
        rfWithPlan.PeerBaseLive.Peers["claude"] = peerLive;
        var wfWithPlan = AIReportWorldGather.WorldFactsGather(rfWithPlan);
        string wfBridgeJson = AIReportWorld.BridgeJson(wfWithPlan, AIReportStock.Esc);

        var rfNoPlan = new ReportFacts
        {
            Unix = 5000,
            O = new AIObservation { pos = new float3(0.5f, 0f, 0f), hunger = 70 },
            BaseTile = new int2(0, 0), // dist 0.5 <= StandArrive (0.7) -> CanHome = false
            Host = new float3(1f, 0f, 0f),
            Stock = new ReportStockFacts { FarmSeedsInChests = 11 }, // empty BagStorable -> CanStore = false
            CookSnap = new CookFacts { CanCook = false },
            CanFarmWhy = "할 일 없음",
            Farm = new AIFarm.Snap
            {
                plots = 4,
                inView = 4,
                empty = new List<int2> { new int2(0, 0) },
                emptyAll = new List<int2> { new int2(0, 0), new int2(1, 0) },
                plan = null,
            },
        };
        var wfNoPlan = AIReportWorldGather.WorldFactsGather(rfNoPlan);

        var rfNullFarm = new ReportFacts
        {
            Unix = 5000,
            O = new AIObservation { pos = new float3(0f, 0f, 0f), hunger = 70 },
            BaseTile = new int2(0, 0),
            Stock = new ReportStockFacts { FarmSeedsInChests = 7 },
            Farm = null,
            CanFarmWhy = "밭 없음",
            CookSnap = null,
        };
        var wfNullFarm = AIReportWorldGather.WorldFactsGather(rfNullFarm);

        Program.Check(wfWithPlan.Farm.EmptyAll == 3
            && wfWithPlan.Farm.CanFarm
            && wfWithPlan.Farm.SeedsInChests == AIReportStock.FarmSeedsCount(stockWithData)
            && wfWithPlan.Farm.NextRipeSeconds == 13
            && wfWithPlan.Host.InWorld && wfWithPlan.Host.Distance == 10
            && wfWithPlan.Places.ChestLines.Count == 1
            && wfWithPlan.CanDo.CanHome && wfWithPlan.CanDo.CanStore && wfWithPlan.CanDo.CanCook
            && wfNoPlan.Farm.EmptyAll == -1 && !wfNoPlan.Farm.CanFarm
            && wfNoPlan.Farm.SeedsInChests == 11
            && !wfNoPlan.CanDo.CanHome && !wfNoPlan.CanDo.CanStore && !wfNoPlan.CanDo.CanCook
            && wfNullFarm.Farm.SeedsInChests == 7 && !wfNullFarm.Farm.CanFarm && !wfNullFarm.CanDo.CanCook
            && wfWithPlan.PeerBaseLive != null && wfWithPlan.PeerBaseLive.Peers.ContainsKey("claude")
            && wfBridgeJson.Contains("\"peer_base_live\":{\"active_base\":0,\"peers\":{\"claude\":{\"no_path\":[[42,16,-1]],\"farm_gm\":[[15,-6,\"HeartBerrySeed\",0]]}}}")
            && wfNoPlan.PeerBaseLive == null
            && AIPlayerSpikeMod.Errors.Count == 0,
            "RC11 AIReportWorldGather.WorldFactsGather sets FarmFacts CanFarm and EmptyAll, SeedsInChests from AIReportStock.FarmSeedsCount, CanHome/CanStore/CanCook, and forwards PeerBaseLive");

        // can_do.sleep: the report's one CanSleep read goes into the facts; the render reads those facts only
        var rfBed = new ReportFacts { Unix = 5000, O = new AIObservation { pos = new float3(0f, 0f, 0f), hunger = 70 }, BaseTile = new int2(0, 0), Stock = new ReportStockFacts(), CanSleep = true };
        var wfBed = AIReportWorldGather.WorldFactsGather(rfBed);
        string cdBed = AIReportWorld.CanDoField(wfBed, false, x => x);
        rfBed.CanSleep = false;
        string cdBedAgain = AIReportWorld.CanDoField(wfBed, false, x => x);
        string cdNoBed = AIReportWorld.CanDoField(wfNoPlan, false, x => x);
        Program.Check(wfBed.CanDo.CanSleep && !wfNoPlan.CanDo.CanSleep && cdBed == cdBedAgain
            && cdBed.EndsWith("\"recover_grave\":false,\"sleep\":true},") && cdNoBed.EndsWith("\"sleep\":false},"),
            "RC11b WorldFactsGather carries ReportFacts.CanSleep to CanDo.CanSleep; can_do.sleep renders from those facts only (a later change of the gathered value does not reach it)");

        // Per-station exception isolation in AISmelt.CaptureCanDo & CaptureStations
        AISmelt.Reset();
        var sList = new List<AISmelt.Known>();
        for (int i = 0; i < 8; i++)
            sList.Add(new AISmelt.Known { key = $"station:Furnace@{i},0", id = ObjectID.Furnace, tile = new int2(i, 0), view = new SmeltView { InputItem = "CopperOre", InputN = 5 } });
        AISmelt.OnStationRecipes = (sw, sid) => new[] { ObjectID.CopperBar };
        AISmelt.OnRecipe = (sw, sid, sit) => new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
        AISmelt.OnMaterials = (sk, smat) => sk.key == "station:Furnace@2,0" ? throw new InvalidOperationException("bad smelt") : (10, 0, new List<StockChest>());
        AISmelt.OnInputRecipe = (sw, sid, sv) => new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
        var cdIso = AISmelt.CaptureCanDo(world, player, sList);
        AISmelt.OnInputRecipe = (sw, sid, sv) => sv == sList[6].view ? throw new InvalidOperationException("7th fail") : new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
        var stIso = AISmelt.CaptureStations(world, sList, 1000);
        Program.Check(cdIso.Count == 5 && !cdIso.Exists(x => x.Key == "station:Furnace@2,0")
            && stIso.Count == 7 && stIso.FindAll(x => x.InTop6).Count == 6 && !stIso.Exists(x => x.Key == "station:Furnace@6,0"),
            "RC12 AISmelt.CaptureCanDo and CaptureStations isolate per-station exceptions without dropping healthy stations");
        AIPlayerSpikeMod.Errors.Clear();
    }

    static void TestGearReadAndHeldShortageCapture()
    {
        AIInventory.Reset();
        PugDatabase.Reset();
        AIMaintenance.Reset();
        PugDatabase.InfoMap[ObjectID.CopperMiningPick] = new ObjectInfo { isStackable = false, objectType = ObjectType.MiningPick };
        PugDatabase.InfoMap[ObjectID.CopperHelm] = new ObjectInfo { isStackable = false, objectType = ObjectType.Helm };
        PugDatabase.InfoMap[ObjectID.Wood] = new ObjectInfo { isStackable = true, objectType = ObjectType.NonUsable };
        PugDatabase.DurabilityMap[ObjectID.CopperMiningPick] = 90;
        PugDatabase.DurabilityMap[ObjectID.CopperHelm] = 100;

        // 1. Missing ContainedObjectsBuffer -> TryRead false, Inventory == null, BridgeJson has_damaged_gear: null
        var world = new World();
        var playerNoBuf = world.EntityManager.New();
        bool readNoBuf = AIGearState.TryRead(world, playerNoBuf, out var itemsNoBuf);
        var rfNoBuf = TestCaptureInputs.GearReportFacts(itemsNoBuf);
        var gearNoBuf = AIMaintenance.GearFactsGather(world, playerNoBuf, rfNoBuf);
        string jsonNoBuf = AIReportGear.BridgeJson(gearNoBuf, s => s);
        Program.Check(!readNoBuf && itemsNoBuf == null && gearNoBuf.Inventory == null && jsonNoBuf.Contains("\"has_damaged_gear\":null"),
            "RC13 missing ContainedObjectsBuffer yields TryRead=false, Inventory=null, and has_damaged_gear:null");

        // Even if a non-null empty item list is passed while ContainedObjectsBuffer is absent, ReadInventorySnapshot returns null
        var gearMissingBufDirect = AIMaintenance.GearFactsGather(world, playerNoBuf, TestCaptureInputs.GearReportFacts(new List<GearItem>()));
        Program.Check(gearMissingBufDirect.Inventory == null,
            "RC13b ReadInventorySnapshot returns null when ContainedObjectsBuffer is absent");

        // 2. Completely readable healthy bag -> Inventory != null, has_damaged_gear: false
        var player = world.EntityManager.New();
        var buf = new DynamicBuffer<ContainedObjectsBuffer>();
        buf.Add(new ContainedObjectsBuffer { objectID = ObjectID.CopperMiningPick, amount = 90 });
        buf.Add(new ContainedObjectsBuffer { objectID = ObjectID.Wood, amount = 10 });
        buf.Add(new ContainedObjectsBuffer { objectID = ObjectID.CopperHelm, amount = 100 });
        world.EntityManager.PutBuffer(player, buf);
        AIInventory.GearSlotsList = new List<(string, int, ObjectType)> { ("head", 2, ObjectType.Helm) };

        bool readHealthy = AIGearState.TryRead(world, player, out var itemsHealthy);
        var gearHealthy = AIMaintenance.GearFactsGather(world, player, TestCaptureInputs.GearReportFacts(itemsHealthy));
        string jsonHealthy = AIReportGear.BridgeJson(gearHealthy, s => s);
        Program.Check(readHealthy && gearHealthy.Inventory != null && !gearHealthy.Inventory.HasDamagedGear && jsonHealthy.Contains("\"has_damaged_gear\":false"),
            "RC14 completely readable healthy bag yields has_damaged_gear:false");

        // 3. Valid slot read failure in main bag or gear slots -> Inventory == null, has_damaged_gear: null
        AIInventory.OnReadFailSlot = slot => slot == 1;
        var gearMainFail = AIMaintenance.GearFactsGather(world, player, TestCaptureInputs.GearReportFacts(itemsHealthy));
        AIInventory.OnReadFailSlot = slot => slot == 2;
        var gearWornFail = AIMaintenance.GearFactsGather(world, player, TestCaptureInputs.GearReportFacts(itemsHealthy));
        AIInventory.OnReadFailSlot = null;
        AIInventory.OnGearSlots = (_, __) => throw new InvalidOperationException("gear slots read error");
        var gearSlotsEx = AIMaintenance.GearFactsGather(world, player, TestCaptureInputs.GearReportFacts(itemsHealthy));
        AIInventory.OnGearSlots = null;
        Program.Check(gearMainFail.Inventory == null && AIReportGear.BridgeJson(gearMainFail, s => s).Contains("\"has_damaged_gear\":null")
            && gearWornFail.Inventory == null && AIReportGear.BridgeJson(gearWornFail, s => s).Contains("\"has_damaged_gear\":null")
            && gearSlotsEx.Inventory == null && AIReportGear.BridgeJson(gearSlotsEx, s => s).Contains("\"has_damaged_gear\":null"),
            "RC15 main-slot read failure, gear-slot read failure, and GearSlots exception all yield Inventory=null and has_damaged_gear:null");

        // 4. Bag with damaged item -> Inventory != null, has_damaged_gear: true
        buf[0] = new ContainedObjectsBuffer { objectID = ObjectID.CopperMiningPick, amount = 10 };
        bool readDamaged = AIGearState.TryRead(world, player, out var itemsDamaged);
        var gearDamaged = AIMaintenance.GearFactsGather(world, player, TestCaptureInputs.GearReportFacts(itemsDamaged));
        string jsonDamaged = AIReportGear.BridgeJson(gearDamaged, s => s);
        Program.Check(readDamaged && gearDamaged.Inventory != null && gearDamaged.Inventory.HasDamagedGear && jsonDamaged.Contains("\"has_damaged_gear\":true"),
            "RC16 bag with worn item yields has_damaged_gear:true");

        // 5. Production ReadMaintenanceState carries shortage for matching held maintenance step under LastHide without leaking LastResult text
        var owner = AIAgent.Cur = new AIAgent { Name = "cap-tester" };
        var shortMatch = new MaintenanceShortageFact
        {
            GoalRev = 3,
            Mode = "repair",
            TargetItemId = "CopperMiningPick",
            TargetSlot = 14,
            Items = new List<ShortageItemFact> { new ShortageItemFact { ItemId = "ScrapPart", Need = 1, Have = 0, Lack = 1 } },
        };
        AIMaintenance.States[owner] = new AIMaintenance.State
        {
            LastResultFact = new MaintenanceResultFact { Kind = MaintenanceResultKind.Shortage, Text = "수리 재료 부족 문장", GoalRev = 3 },
            LastResultRev = 3,
            LastShortage = shortMatch,
        };
        var heldGoal = new GoalFacts
        {
            Steps = new List<SideStep>
            {
                new SideStep { At = "held", Do = "maintain", Mode = "repair", Item = "CopperMiningPick", Slot = 14 },
                new SideStep { At = "left", Do = "home", Slot = -1 },
            },
        };
        var rfHeldMatch = TestCaptureInputs.GearReportFacts(itemsDamaged, 1000, AIMaintenanceRules.LastHide, heldGoal);
        var gearHeldMatch = AIMaintenance.GearFactsGather(world, player, rfHeldMatch);

        var shortWrongSlot = shortMatch.Clone(); shortWrongSlot.TargetSlot = 5;
        AIMaintenance.States[owner].LastShortage = shortWrongSlot;
        var gearHeldWrongSlot = AIMaintenance.GearFactsGather(world, player, rfHeldMatch);

        var shortWrongMode = shortMatch.Clone(); shortWrongMode.Mode = "upgrade";
        AIMaintenance.States[owner].LastShortage = shortWrongMode;
        var gearHeldWrongMode = AIMaintenance.GearFactsGather(world, player, rfHeldMatch);

        Program.Check(gearHeldMatch.Maintenance.Result == null
            && gearHeldMatch.Shortage != null && gearHeldMatch.Shortage.TargetSlot == 14 && gearHeldMatch.Shortage.Mode == "repair" && gearHeldMatch.Shortage.Items.Count == 1
            && gearHeldWrongSlot.Shortage == null
            && gearHeldWrongMode.Shortage == null,
            "RC17 production ReadMaintenanceState carries shortage for matching held maintenance step under LastHide, keeps Result hidden, and rejects wrong slot/mode");

        AIInventory.Reset();
        PugDatabase.Reset();
        AIMaintenance.Reset();
    }

    static void TestObsPrepAndTeamExclusionCapture()
    {
        var world = new World();
        var player = world.EntityManager.New();
        AIBrain.ResetObsStub();

        // Production AIReportObsGather.ObsFactsGather captures structured CraftPrepEntry, StepRefFact GoalRef/ActiveGoalRef, and DigExploreFact.
        var plainShort = CraftPrepEntry.CraftShortage("CopperPick", "목표 품목", true, "", 0f, 0f, 0f, true, AIStockScope.NearKind.Hand,
            new[] { new CraftPrepShortageItem("CopperBar", 2) }, "", isPlainCurrentCraftShortage: true);
        var stationNote = CraftPrepEntry.StationNeedsSpot("CopperPick", "목표 품목", "CopperWorkbench");
        AIBrain.PrepFactsResult = new CraftPrepFacts(true, 6, 6, new[] { plainShort, stationNote }, false, null);
        AIBrain.DigExploreResult = new DigExploreFact(true, 12, 18);
        var prevGoal = StepRefFact.Of(new GoalRefFact(GoalKind.Gather, "CopperOre", true, "구리", 5, -1, -1, -1, -1, null, false, "", "", "", false));
        AIBrain.ExecutionObsResult = new ExecutionObsFact("벽 파기 끝", "파들어가기", "k1", false, 5, prevGoal, 3, 100, 6, -1, StepRefFact.None, 0, "", null);
        var rf = new ReportFacts
        {
            Goal = new GoalFacts { Real = true, Item = "CopperPick" },
            PlanShortActiveOwnsGoal = true,
            PlanShortCurrentMissing = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperBar"] = 2 },
        };
        var obs = AIReportObsGather.ObsFactsGather(world, player, rf);
        string craftField = AIReportObs.CraftNeededField(obs.Prep, AIReportStock.Esc);
        string obsSide = AIReportObs.BridgeJson(obs, AIReportStock.Esc);
        string execField = AIReportObs.ExecutionField(obs.Execution, obs.Life, AIReportStock.Esc);
        Program.Check(craftField == "\"craft_needed\":\"CopperPick(목표 품목): 가방에 CopperWorkbench 있으나 기지 설계가 없어 놓지 않음 — place로 자리를 정해야 함\","
            && obsSide == "{\"v\":1,\"suppressed_craft_items\":[\"CopperBar\"]}"
            && execField == "\"execution_observation\":\"앞 목표 '구리(CopperOre) 5개 모으기' 실행 결과: 벽 파기 끝 / 채굴 탐험 누적: 판 벽 12개 · 시작점에서 18칸\",",
            "RC18 production AIReportObsGather captures structured CraftPrepEntry, StepRefFact GoalRef, and DigExploreFact with suppression parity");

        // Core AIReportStock.RenderTeam drives mutual exclusion on success and recovers outside-team paths on failure.
        var teamFacts = new TeamFacts(
            members: new[] { new BoardMember { Name = "Gemini", Index = 1, Now = "1/1 gather Wood", Where = "기지 2칸" } },
            shownIds: new[] { "station:Furnace@1,0", "chest:InventoryChest@2,0" });
        var stockFacts = new ReportStockFacts
        {
            AsOfUnix = 1000,
            Team = teamFacts,
            Chests = new List<StockChestRow>
            {
                new StockChestRow { Key = "chest:InventoryChest@2,0", Id = "InventoryChest", X = 2, Y = 0, BaseId = "base", Opened = true, OpenedUnix = 995, Free = 5, Slots = 18, ShownInTeam = true },
            },
            OutsideLines = new List<StockOutsideLine>
            {
                new StockOutsideLine { X = 30, Y = 30, Line = 0, Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["Wood"] = 4 } },
            },
        };
        var okTeam = AIReportStock.RenderTeam(stockFacts, AIReportStock.Esc, out Exception okErr);
        var failTeam = AIReportStock.RenderTeam(stockFacts, _ => throw new InvalidOperationException("boom"), out Exception failErr);
        string okChests = AIReportStock.BaseAndChestsFields(stockFacts, AIReportStock.Esc, okTeam);
        string failChests = AIReportStock.BaseAndChestsFields(stockFacts, AIReportStock.Esc, failTeam);
        string bridgeAfter = AIReportStock.BridgeJson(stockFacts);
        Program.Check(okErr == null && okTeam.Succeeded && !okChests.Contains("InventoryChest (2,0)")
            && failErr != null && !failTeam.Succeeded && failChests.Contains("InventoryChest (2,0)")
            && bridgeAfter.Contains("\"outside_lines\":[{\"at\":[30,30],\"line\":0,\"items\":{\"Wood\":4}}]"),
            "RC19 Core AIReportStock.RenderTeam mutual exclusion and failure recovery preserve outside_lines");

        AIBrain.ResetObsStub();
    }
}
