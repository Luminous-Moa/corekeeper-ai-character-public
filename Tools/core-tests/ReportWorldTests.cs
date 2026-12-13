// ReportWorldTests — unit and wiring tests for Core/AIReportWorld, AISmeltRules output-block/cap fixes,
// cook pair/pot evaluation, CanDoField, FoodFields, SmeltStationsJson, places/experience/world/farm renderers, and body.world_facts v3.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

public static class ReportWorldTests
{
    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    public static void Run()
    {
        FoodAndHunger();
        SmeltOutputAndStations();
        CookPairsAndPots();
        CanDoAndBridgeJson();
        PlacesAndWorldFields();
        ExperienceFactsAndRender();
        FarmFieldRender();
        Wiring();
        Stage9bLifeValues();
        Stage9bA23TeamExclusionT8();
    }

    static void FoodAndHunger()
    {
        Program.Check(AIReportWorld.HungerMeaning(-1) == "알 수 없음"
            && AIReportWorld.HungerMeaning(0) == "불이익 구간(최대 체력·공격력 감소 중)"
            && AIReportWorld.HungerMeaning(24) == "불이익 구간(최대 체력·공격력 감소 중)"
            && AIReportWorld.HungerMeaning(25) == "보통(효과 없음)"
            && AIReportWorld.HungerMeaning(74) == "보통(효과 없음)"
            && AIReportWorld.HungerMeaning(75) == "배부름"
            && AIReportWorld.HungerMeaning(100) == "배부름",
            "RW6-1 HungerMeaning covers all 4 intervals (-1, 0..24, 25..74, 75..100)");

        var w = new ReportWorldFacts
        {
            Food = new FoodFacts
            {
                Hunger = 68,
                Bag = new List<BagFoodFact> { new BagFoodFact { Id = "HeartBerry", Count = 3, Hunger = 12 } },
                Visible = new List<VisibleFoodSourceFact> { new VisibleFoodSourceFact { Source = new FoodSourceLook { Kind = FoodSourceKind.Ground, Id = "Mushroom", Harvest = "Mushroom", N = 1, Hunger = 10 }, X = 4.2f, Z = -7.6f, Dist = 5.4f } },
                Dropped = new List<DroppedFoodFact> { new DroppedFoodFact { Id = "GlowTulip", Amount = 2, Dist = 3.1f, Hunger = 8 } },
                Learned = new List<LearnedFoodFact> { new LearnedFoodFact { Source = "HeartBerryPlant", Item = "HeartBerry" } },
            },
        };
        string json = "{" + AIReportWorld.FoodFields(w, s => s) + "}";
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string note = root.GetProperty("hunger_note").GetString();
        string food = root.GetProperty("food").GetString();
        string sources = root.GetProperty("food_sources").GetString();
        Program.Check(note == "보통(효과 없음)." && !note.StartsWith("지금 ", StringComparison.Ordinal)
            && food == "HeartBerry 3(하나에 +12)"
            && sources.Contains("땅에 난 Mushroom — 부수면 Mushroom가 떨어짐(배고픔 +10) (4,-8) 5칸, 떨어진 GlowTulip x2 3칸(+8). 부숴 본 것 중 음식이 나온 것: HeartBerryPlant → HeartBerry"),
            "RW6-2 FoodFields omits leading current-hunger text and renders bag, visible, dropped and learned food sources");

        string emptyJson = "{" + AIReportWorld.FoodFields(new ReportWorldFacts { Food = new FoodFacts { Hunger = 80 } }, s => s) + "}";
        using var emptyDoc = JsonDocument.Parse(emptyJson);
        Program.Check(emptyDoc.RootElement.GetProperty("hunger_note").GetString() == "배부름."
            && emptyDoc.RootElement.GetProperty("food").GetString() == "없음"
            && emptyDoc.RootElement.GetProperty("food_sources").GetString() == "지금 화면: 화면에 없음. 부숴 본 것 중 음식이 나온 것: 없음",
            "RW6-3 FoodFields empty defaults");
    }

    static void SmeltOutputAndStations()
    {
        var bar = new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
        var tin = new SmeltRecipe("TinBar", "TinOre", 5, 4f);

        // Mixed-item output block out of view: no phantom stock advancement
        var mixedOff = new SmeltView { Key = "station:Furnace@3,0", Station = "Furnace", InputItem = "TinOre", InputN = 20, OutputItem = "CopperBar", OutputN = 3, TimerLeft = 2f, Visible = false, SeenUnix = 900 };
        int mixedOut = AISmeltRules.OutputNow(mixedOff, tin, 1000);
        string mixedText = AISmeltRules.StateText(mixedOff, tin, null, 1000);
        var mixedFact = AIReportWorld.MakeStationFact(mixedOff.Key, 3, 0, mixedOff, tin, null, 1000, true);
        Program.Check(mixedOut == 3 && !mixedText.Contains("추정)") && mixedText.Contains("출력이 막혀 멈춤")
            && mixedFact.OutNow == 3 && mixedFact.OutItem == "CopperBar" && mixedFact.Pending == 4 && mixedFact.PendingItem == "TinBar" && mixedFact.Stalled && !mixedFact.DoneEst && mixedFact.LeftSeconds == -1,
            "RW6-4 output-blocked mixed-item out-of-view station produces zero phantom stock and matches StateText");

        // OutputCap (9999) reached out of view: 9998 + 5 -> out_now=9999, pending=4, stalled=true
        var capOff = new SmeltView { Key = "station:Furnace@4,0", Station = "Furnace", InputItem = "CopperOre", InputN = 25, OutputItem = "CopperBar", OutputN = 9998, TimerLeft = 4f, Visible = false, SeenUnix = 900 };
        int capOut = AISmeltRules.OutputNow(capOff, bar, 1000);
        string capText = AISmeltRules.StateText(capOff, bar, null, 1000);
        var capFact = AIReportWorld.MakeStationFact(capOff.Key, 4, 0, capOff, bar, null, 1000, true);
        Program.Check(capOut == 9999 && capText.Contains("출력 CopperBar 9999개") && capText.Contains("출력 한도 9999")
            && capFact.OutNow == 9999 && capFact.Pending == 4 && capFact.PendingItem == "CopperBar" && capFact.Stalled && !capFact.DoneEst && capFact.LeftSeconds == -1,
            "RW6-5 out-of-view OutputCap clamp (9998 + 5 -> out_now 9999, pending 4, stalled true)");

        // Out-of-view partial completion: no double deduction of Pending
        var partOff = new SmeltView { Key = "station:Furnace@5,0", Station = "Furnace", InputItem = "CopperOre", InputN = 25, OutputItem = "CopperBar", OutputN = 1, TimerLeft = 4f, Visible = false, SeenUnix = 990 };
        var partFact = AIReportWorld.MakeStationFact(partOff.Key, 5, 0, partOff, bar, null, 1000, true);
        Program.Check(partFact.OutNow == 3 && partFact.Pending == 3 && partFact.LeftSeconds == 10 && !partFact.DoneEst && !partFact.Stalled,
            $"RW6-6 out-of-view progress deducts finished pieces once (out={partFact.OutNow}, pending={partFact.Pending}, left={partFact.LeftSeconds})");

        // 0 < left < 0.5 vs left <= 0 vs visible timer hidden vs idle
        var subHalf = new SmeltView { Key = "station:Furnace@6,0", Station = "Furnace", InputItem = "CopperOre", InputN = 5, OutputItem = "", OutputN = 0, TimerLeft = 0.3f, Visible = true, SeenUnix = 1000 };
        var subFact = AIReportWorld.MakeStationFact(subHalf.Key, 6, 0, subHalf, bar, null, 1000, true);
        var doneOff = new SmeltView { Key = "station:Furnace@7,0", Station = "Furnace", InputItem = "CopperOre", InputN = 10, OutputItem = "", OutputN = 0, TimerLeft = 4f, Visible = false, SeenUnix = 900 };
        var doneFact = AIReportWorld.MakeStationFact(doneOff.Key, 7, 0, doneOff, bar, null, 1000, true);
        var hiddenVis = new SmeltView { Key = "station:Furnace@8,0", Station = "Furnace", InputItem = "CopperOre", InputN = 10, OutputItem = "", OutputN = 0, TimerLeft = -1f, Visible = true, SeenUnix = 1000 };
        var hiddenFact = AIReportWorld.MakeStationFact(hiddenVis.Key, 8, 0, hiddenVis, bar, null, 1000, true);
        var idleVis = new SmeltView { Key = "station:Furnace@9,0", Station = "Furnace", InputItem = "", InputN = 0, OutputItem = "CopperBar", OutputN = 2, TimerLeft = -1f, Visible = true, SeenUnix = 1000 };
        var idleFact = AIReportWorld.MakeStationFact(idleVis.Key, 9, 0, idleVis, bar, null, 1000, true);
        Program.Check(!subFact.DoneEst && subFact.LeftSeconds == 0 && !subFact.Stalled
            && doneFact.DoneEst && doneFact.LeftSeconds == 0 && doneFact.Pending == 0 && doneFact.OutNow == 2 && doneFact.OutItem == "CopperBar"
            && hiddenFact.Stalled && !hiddenFact.DoneEst && hiddenFact.LeftSeconds == -1 && hiddenFact.Pending == 2
            && !idleFact.Stalled && !idleFact.DoneEst && idleFact.LeftSeconds == -1 && idleFact.Pending == 0 && idleFact.OutNow == 2,
            "RW6-7 station 5-branch parity: 0<left<0.5, done_est, visible timer hidden, and idle");

        // SmeltStationsJson: local teamShown suppresses full text to SmeltLoadOnly; null teamShown (TeamJson exception) restores full text;
        // 7th+ observed station excluded from report text but included in BridgeJson; FromLoadOnly vice versa.
        var load3 = new SmeltLoad { Key = "station:Furnace@3,0", Output = "CopperBar", Input = "CopperOre", Expected = 4, PutUnix = 950 };
        var stTop = AIReportWorld.MakeStationFact("station:Furnace@3,0", 3, 0, idleVis, bar, load3, 1000, true);
        stTop.View = new SmeltView { Key = "station:Furnace@3,0", Station = "Furnace", InputItem = "CopperOre", InputN = 10, OutputItem = "CopperBar", OutputN = 1, TimerLeft = 3f, Visible = true, SeenUnix = 1000 };
        stTop = AIReportWorld.MakeStationFact("station:Furnace@3,0", 3, 0, stTop.View, bar, load3, 1000, true);
        var st7th = AIReportWorld.MakeStationFact("station:Furnace@70,0", 70, 0,
            new SmeltView { Key = "station:Furnace@70,0", Station = "Furnace", InputItem = "CopperOre", InputN = 10, OutputItem = "", OutputN = 0, TimerLeft = 4f, Visible = true, SeenUnix = 1000 },
            bar, null, 1000, false);
        var stLoadOnly = new SmeltStationFact { Key = "station:Furnace@99,0", FromLoadOnly = true, Load = new SmeltLoad { Key = "station:Furnace@99,0", Output = "TinBar", Expected = 3 }, NowUnix = 1000 };
        var wf = new ReportWorldFacts
        {
            Unix = 1000,
            Smelt = new SmeltStateFacts { Stations = new List<SmeltStationFact> { stTop, st7th, stLoadOnly } },
        };
        var teamShown = new HashSet<string> { "station:Furnace@3,0" };
        string withTeam = AIReportWorld.SmeltStationsJson(wf, teamShown, s => s);
        string withoutTeam = AIReportWorld.SmeltStationsJson(wf, null, s => s);
        string bridge = AIReportWorld.BridgeJson(wf, s => s);
        Program.Check(withTeam.Contains(AIShareBoard.SmeltLoadOnly("station:Furnace@3,0", "CopperBar", 4)) && !withTeam.Contains("입력 CopperOre")
            && withoutTeam.Contains("입력 CopperOre 10개") && !withTeam.Contains("70,0") && withTeam.Contains("99,0")
            && bridge.Contains("station:Furnace@3,0") && bridge.Contains("station:Furnace@70,0") && !bridge.Contains("station:Furnace@99,0")
            && !bridge.Contains("shown_in_team"),
            "RW6-8 SmeltStationsJson respects local teamShown / null restore; BridgeJson includes 7th+ observed stations and omits FromLoadOnly");
    }

    static void CookPairsAndPots()
    {
        CookPairEval Pred(string a, string b, int n)
        {
            if (a == "BadA" && b == "BadB") return new CookPairEval { Better = false, CookedHunger = 5, RawA = 10, RawB = 10, Text = "bad", Why = "날로 먹는 편이 나음" };
            if (a == "Tie1" && b == "Tie1") return new CookPairEval { Better = true, CookedHunger = 30, RawA = 10, RawB = 10, Text = $"Tie1+Tie1 x{n}", Why = "같음1" };
            if (a == "Tie2" && b == "Tie2") return new CookPairEval { Better = true, CookedHunger = 30, RawA = 10, RawB = 10, Text = $"Tie2+Tie2 x{n}", Why = "같음2" };
            if (a == "Berry" && b == "Mushroom") return new CookPairEval { Better = true, CookedHunger = 40, RawA = 10, RawB = 10, Text = $"Berry+Mushroom x{n}", Why = "좋음" };
            if (a == "Mushroom" && b == "Mushroom") return new CookPairEval { Better = true, CookedHunger = 25, RawA = 8, RawB = 8, Text = $"Mushroom+Mushroom x{n}", Why = "좋음" };
            return null;
        }

        // Case 1: empty bag
        AIReportWorld.SelectCookPairs(new List<(string, int)>(), new List<(string, int)>(), Pred, 5, out bool m1, out var b1);
        // Case 2: valid pair only outside main slots
        AIReportWorld.SelectCookPairs(new List<(string, int)> { ("Berry", 2), ("Mushroom", 2) }, new List<(string, int)>(), Pred, 5, out bool m2, out var b2);
        // Case 3: same ingredient split across two main slots (1 + 1)
        AIReportWorld.SelectCookPairs(new List<(string, int)> { ("Mushroom", 2) }, new List<(string, int)> { ("Mushroom", 1), ("Mushroom", 1) }, Pred, 5, out bool m3, out var b3);
        // Case 4: better=false pair in main slots -> hasValidMainPair true, best null
        AIReportWorld.SelectCookPairs(new List<(string, int)> { ("BadA", 1), ("BadB", 1) }, new List<(string, int)> { ("BadA", 1), ("BadB", 1) }, Pred, 5, out bool m4, out var b4);
        // Case 5: tied gain & cookedHunger -> keeps first pair
        AIReportWorld.SelectCookPairs(new List<(string, int)> { ("Tie1", 4), ("Tie2", 4) }, new List<(string, int)> { ("Tie1", 4), ("Tie2", 4) }, Pred, 5, out bool m5, out var b5);

        Program.Check(!m1 && b1 == null
            && !m2 && b2 != null && b2.Text == "Berry+Mushroom x2"
            && m3 && b3 != null && b3.Text == "Mushroom+Mushroom x1"
            && m4 && b4 == null
            && m5 && b5 != null && b5.Text == "Tie1+Tie1 x2",
            "RW6-9 SelectCookPairs covers all 5 cases (empty, outside-main, split 1+1 main, better=false main, tie keeps first)");

        // HungerCD absent (-1) x bagFoodCount (1 vs 0) and threshold boundaries via AIReportWorld.IsHungryForCook
        var otherUsePot = new List<CookInViewPotFact>
        {
            new CookInViewPotFact { X = 1, Y = 2, OutN = 2, Empty = true, UseKind = PotUseKind.Use, OutputMine = false },
        };
        bool hungryWithBag = AIReportWorld.IsHungryForCook(-1, 75, 1);
        bool hungryEmptyBag = AIReportWorld.IsHungryForCook(-1, 75, 0);
        bool hungryBelow = AIReportWorld.IsHungryForCook(74, 75, 1);
        bool hungryAtLimit = AIReportWorld.IsHungryForCook(75, 75, 1);
        bool hungryZero = AIReportWorld.IsHungryForCook(0, 75, 1);
        bool hungryFullEmptyBag = AIReportWorld.IsHungryForCook(75, 75, 0);
        AIReportWorld.EvaluateCookPots(otherUsePot, new List<CookMemPotFact>(), hungryWithBag, false, out bool canWithBag, out bool outWithBag);
        AIReportWorld.EvaluateCookPots(otherUsePot, new List<CookMemPotFact>(), hungryEmptyBag, false, out bool canEmptyBag, out bool outEmptyBag);

        // Out-of-view pot output vs in-view override on same tile
        var inViewEmpty = new List<CookInViewPotFact> { new CookInViewPotFact { X = 5, Y = 5, OutN = 0, Empty = true, UseKind = PotUseKind.Use } };
        var memStaleSame = new List<CookMemPotFact> { new CookMemPotFact { X = 5, Y = 5, OutN = 2, Busy = false } };
        var memOtherOut = new List<CookMemPotFact> { new CookMemPotFact { X = 9, Y = 9, OutN = 1, Busy = false } };
        AIReportWorld.EvaluateCookPots(inViewEmpty, memStaleSame, false, false, out _, out bool outSame);
        AIReportWorld.EvaluateCookPots(inViewEmpty, memOtherOut, false, false, out bool canMemOut, out bool outOther);

        Program.Check(!hungryWithBag && hungryEmptyBag && hungryBelow && !hungryAtLimit && hungryZero && hungryFullEmptyBag
            && !canWithBag && outWithBag && canEmptyBag && outEmptyBag && !outSame && canMemOut && outOther,
            "RW6-10 IsHungryForCook + EvaluateCookPots enforce HungerCD-absent x empty-bag, threshold boundaries (74/75/0), and in-view vs out-of-view HasOutput separation");
    }

    static void CanDoAndBridgeJson()
    {
        var placeItems = new List<(string id, int n)> { ("WoodenWorkBench", 1), ("InventoryChest", 2), ("Torch", 10) };
        var capped = AIPlaces.CapChars(placeItems, e => $"{e.id}:{e.n}", 22, out int dropped);
        Program.Check(capped.Count == 1 && capped[0].id == "WoodenWorkBench" && dropped == 2,
            "RW6-11 Core AIPlaces.CapChars<T> reuses single budget algorithm");

        var bar = new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
        var w = new ReportWorldFacts
        {
            Unix = 1000,
            SmeltEvents = new SmeltEventFacts
            {
                Alerts = new[] { new SmeltAlertEvent { StationKey = "station:Furnace@3,0", Output = "CopperBar", Expected = 2, PutUnix = 980, AlertedAtUnix = 1000 } },
            },
            Smelt = new SmeltStateFacts
            {
                Deferred = new[] { new SmeltDeferredRowFact { StationKey = "station:Furnace@3,0", Output = "CopperBar", MineCount = 2 } },
                CanDo = new List<SmeltCanDoStationFact>
                {
                    new SmeltCanDoStationFact
                    {
                        Key = "station:Furnace@3,0",
                        Rows = new List<SmeltCanDoRowFact>
                        {
                            new SmeltCanDoRowFact { Output = "CopperBar", Recipe = bar, Bag = 10, Chests = 5, ChestScope = AIStockScope.NearKind.Smelt, InputRoom = 9999, LeftNow = 8f, Unseen = new List<StockChest>() },
                        },
                    },
                },
                Stations = new List<SmeltStationFact>
                {
                    AIReportWorld.MakeStationFact("station:Furnace@3,0", 3, 0,
                        new SmeltView { Key = "station:Furnace@3,0", Station = "Furnace", InputItem = "CopperOre", InputN = 25, OutputItem = "CopperBar", OutputN = 1, TimerLeft = 3f, Visible = true, SeenUnix = 1000 },
                        bar, null, 1000, true),
                },
            },
            Cook = new CookFacts { HasOutput = true, CanCook = true, Ingredients = new List<(string, int)> { ("HeartBerry", 4) }, BestText = "HeartBerry+HeartBerry", BestWhy = "좋음" },
            Food = new FoodFacts { Hunger = 68 },
            CanDo = new CanDoCoreFacts
            {
                Gather = new List<string> { "Wood", "HeartBerry" },
                CraftGroups = new List<CanDoCraftGroupFact> { new CanDoCraftGroupFact { Where = "손", Items = new List<CraftRecipeLine> { new CraftRecipeLine { Item = "Torch", Mats = { ("Wood", 1, 5) } } } } },
                CraftMore = 0,
                Place = new List<CanDoPlaceFact> { new CanDoPlaceFact { Item = "Torch", Count = 2 } },
                PlaceMore = 0,
                StationsInView = new List<string> { "station:Furnace@3,0" },
                CanStore = true,
                CanHome = false,
                CanCook = true,
                CanSleep = true,
            },
        };

        w.Farm = new FarmFacts { CanFarm = true };
        string canDoJson = "{" + AIReportWorld.CanDoField(w, canRecoverGrave: false, s => s).TrimEnd(',') + "}";
        using var cdDoc = JsonDocument.Parse(canDoJson);
        var cd = cdDoc.RootElement.GetProperty("can_do");
        string smeltRow = cd.GetProperty("smelt").GetProperty("station:Furnace@3,0")[0].GetString();
        Program.Check(cd.GetProperty("store").GetBoolean() && !cd.GetProperty("home").GetBoolean()
            && cd.GetProperty("farm").GetBoolean() && cd.GetProperty("cook").GetBoolean() && !cd.GetProperty("recover_grave").GetBoolean()
            && smeltRow == "CopperBar: CopperOre 5개당 1개, 1개 약 4초, 지금 가방 10개·" + AIStockScope.NearSmeltLabel + " 5개로 최대 3개(입력 칸 한도 9999개), 최대로 넣으면 다 나오기까지 약 20초(지금 그 시설 남은 시간 포함)"
            && cd.GetProperty("place")[0].GetString() == "Torch:2",
            "RW6-12 CanDoField renders exact store/home/farm/cook/recover_grave/place/smelt-tail JSON");
        w.CanDo.CanSleep = false;
        using var noBedDoc = JsonDocument.Parse("{" + AIReportWorld.CanDoField(w, canRecoverGrave: false, s => s).TrimEnd(',') + "}");
        var cdNoBed = noBedDoc.RootElement.GetProperty("can_do");
        Program.Check(cd.GetProperty("sleep").ValueKind == JsonValueKind.True && cdNoBed.GetProperty("sleep").ValueKind == JsonValueKind.False
            && cd.EnumerateObject().Last().Name == "sleep",
            "RW6-12b can_do.sleep is the boolean CanDoCoreFacts.CanSleep (last field), nothing else about beds");
        string gatherSrc = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIReportGather.cs"));
        string worldFactsSrc = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIReportWorld.Facts.cs"));
        string planReportSrc = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIPlanReport.cs"));
        Program.Check(gatherSrc.Contains("F.CanSleep = AIBed.SleepBed(server, player, out _) != null;")
            && gatherSrc.Contains("if (F.CanSleep) expKeys.Add(AIGoalKinds.Of(GoalKind.Sleep).WireName);")
            && worldFactsSrc.Contains("CanSleep = f.CanSleep,") && !worldFactsSrc.Contains("AIBed.") && !planReportSrc.Contains("AIBed."),
            "RW6-12c one report reads CanSleep once with the bed choice (AIBed.SleepBed), adds g:sleep to the experience keys then; the facts and the render read it, not the world");

        // Exact golden string parity for unsupported smelt recipe, unseen station, CookField (in-view & out-of-view)
        var wGold = new ReportWorldFacts
        {
            Unix = 1000,
            Smelt = new SmeltStateFacts
            {
                CanDo = new List<SmeltCanDoStationFact>
                {
                    new SmeltCanDoStationFact
                    {
                        Key = "station:Furnace@3,0",
                        Rows = new List<SmeltCanDoRowFact> { new SmeltCanDoRowFact { Output = "Glass", Unsupported = new SmeltUnsupported { Kind = SmeltUnsupportedKind.Tag, Tag = "Fuel", Material = "Coal" } } },
                    },
                },
                Stations = new List<SmeltStationFact>
                {
                    AIReportWorld.MakeStationFact("station:Furnace@3,0", 3, 0, null, null,
                        new SmeltLoad { Key = "station:Furnace@3,0", Output = "CopperBar", Expected = 4 }, 1000, true),
                },
            },
            Cook = new CookFacts
            {
                MemPots = new List<CookMemPotFact> { new CookMemPotFact { X = 2, Y = -3, SeenUnix = 700, Last = new PotLook { Id = "CookingPot", X = 2, Y = -3, Dist = 4f, OutId = "CookedSoup", OutN = 1 } } },
                Ingredients = new List<(string, int)> { ("HeartBerry", 4) },
                BestText = "HeartBerry+HeartBerry → CookedSoup",
                BestWhy = "날로 둘 먹는 것보다 배고픔이 같거나 많음",
            },
        };
        string unJson = AIReportWorld.SmeltCanDoJson(wGold, s => s);
        string unseenJson = AIReportWorld.SmeltStationsJson(wGold, null, s => s);
        string cookJson = "{" + AIReportWorld.CookField(wGold, s => s) + "}";
        using var cookDoc = JsonDocument.Parse(cookJson);
        var ckEl = cookDoc.RootElement.GetProperty("cook");
        Program.Check(unJson == "{\"station:Furnace@3,0\":[\"Glass: smelt 지원 안 함 — 태그 레시피(재료 태그 Fuel) — 게임 표시·레시피 버튼은 Coal을(를) 쓰지만 자동 가공은 그 태그의 물건 1개×레시피 수량을 소비하므로 재료·양을 맞게 말할 수 없어 지원하지 않음\"]}"
            && unseenJson == "[\"station:Furnace@3,0: 기억한 시설, 칸 상태는 본 적 없음(가서 확인), 내가 넣은 기록 CopperBar 4개분\"]"
            && ckEl.GetProperty("pots").GetString() == "(2,-3) 화면 밖, 5분 전에 봄: CookingPot (2,-3) 4.0칸: 입력 [빈 칸, 빈 칸], 출력 CookedSoup 1"
            && ckEl.GetProperty("ingredients").GetString() == "HeartBerry 4"
            && ckEl.GetProperty("best").GetString() == "HeartBerry+HeartBerry → CookedSoup — 날로 둘 먹는 것보다 배고픔이 같거나 많음",
            "RW6-12b exact golden string parity for unsupported smelt row, unseen remembered station, and CookField");

        // Attach experience facts covering: index 0 itemless follow (excluded), index 1 blocked maintain:CopperMiningPick,
        // index 2 completed smelt:CopperBar (future clock clamped to 0), and an old row with empty kind (excluded).
        w.Farm = new FarmFacts { Ripe = 2, CanFarm = true };
        w.Experience = new ExpReportFacts
        {
            RecentFacts = new List<ExpRecentFact>
            {
                new ExpRecentFact { Index = 0, WireKind = "follow", Item = "", Count = 0, AgoSeconds = 40, Done = false },
                new ExpRecentFact { Index = 1, WireKind = "maintain", Item = "CopperMiningPick", Count = 1, AgoSeconds = 50, Done = false },
                new ExpRecentFact { Index = 2, WireKind = "smelt", Item = "CopperBar", Count = 4, AgoSeconds = 0, Done = true },
                new ExpRecentFact { Index = 3, WireKind = "", Item = "Wood", Count = 5, AgoSeconds = 10, Done = true },
            },
        };
        string bj = AIReportWorld.BridgeJson(w, s => s);
        using var bDoc = JsonDocument.Parse(bj);
        var br = bDoc.RootElement;
        var st0 = br.GetProperty("smelt").GetProperty("stations")[0];
        var expRec = br.GetProperty("experience").GetProperty("recent");
        string bjNoFarm = AIReportWorld.BridgeJson(new ReportWorldFacts { Farm = null, Experience = null }, s => s);
        using var noFarmDoc = JsonDocument.Parse(bjNoFarm);
        string bjIdleFarm = AIReportWorld.BridgeJson(new ReportWorldFacts { Farm = new FarmFacts { Empty = 0, EmptyAll = 5, Seeds = new List<(string, int)> { ("HeartBerrySeed", 3) } } }, s => s);
        using var idleFarmDoc = JsonDocument.Parse(bjIdleFarm);
        Program.Check(br.GetProperty("v").GetInt32() == 3
            && br.GetProperty("smelt").GetProperty("has_alert").GetBoolean()
            && !br.GetProperty("smelt").GetProperty("has_overlap").GetBoolean()
            && br.GetProperty("smelt").GetProperty("has_deferred").GetBoolean()
            && st0.GetProperty("key").GetString() == "station:Furnace@3,0"
            && st0.GetProperty("pending_item").GetString() == "CopperBar"
            && st0.GetProperty("pending").GetInt32() == 5
            && st0.GetProperty("out_item").GetString() == "CopperBar"
            && st0.GetProperty("out_now").GetInt32() == 1
            && st0.GetProperty("left_s").GetInt32() == 19
            && !st0.GetProperty("done_est").GetBoolean()
            && !st0.GetProperty("stalled").GetBoolean()
            && br.GetProperty("cook").GetProperty("has_output").GetBoolean()
            && br.GetProperty("food").GetProperty("hunger").GetInt32() == 68
            && br.GetProperty("farm").GetProperty("has_work").GetBoolean()
            && expRec.GetArrayLength() == 2
            && expRec[0].GetProperty("i").GetInt32() == 1 && expRec[0].GetProperty("kind").GetString() == "maintain" && expRec[0].GetProperty("item").GetString() == "CopperMiningPick" && expRec[0].GetProperty("count").GetInt32() == 1 && expRec[0].GetProperty("ago_s").GetInt32() == 50 && !expRec[0].GetProperty("done").GetBoolean()
            && expRec[1].GetProperty("i").GetInt32() == 2 && expRec[1].GetProperty("kind").GetString() == "smelt" && expRec[1].GetProperty("item").GetString() == "CopperBar" && expRec[1].GetProperty("count").GetInt32() == 4 && expRec[1].GetProperty("ago_s").GetInt32() == 0 && expRec[1].GetProperty("done").GetBoolean()
            && noFarmDoc.RootElement.GetProperty("v").GetInt32() == 3
            && !noFarmDoc.RootElement.GetProperty("farm").GetProperty("has_work").GetBoolean()
            && noFarmDoc.RootElement.GetProperty("experience").GetProperty("recent").GetArrayLength() == 0
            && !idleFarmDoc.RootElement.GetProperty("farm").GetProperty("has_work").GetBoolean()
            && AIReportWorld.BridgeJson(null, s => s) == "{\"v\":0}",
            "RW6-13 BridgeJson v3 serializes smelt/cook/food/farm.has_work/experience.recent (skipping empty kind/item, preserving indices) and null -> {\"v\":0}");

        Program.Check(
            !AIReportWorld.FarmHasWork(null)
            && !AIReportWorld.FarmHasWork(new FarmFacts())
            && AIReportWorld.FarmHasWork(new FarmFacts { CanFarm = true })
            && !AIReportWorld.FarmHasWork(new FarmFacts { Ripe = 1, CanFarm = false })
            && AIReportWorld.FarmHasWork(new FarmFacts { Ripe = 0, Dry = 0, Empty = 0, SeedsInChests = 4, CanFarm = true }),
            "RW6-28 FarmHasWork reads FarmFacts.CanFarm as single source matching can_do.farm");

        // FoodFields failure flags emit "읽지 못함" instead of "화면에 없음"/"없음"
        var wVisFail = new ReportWorldFacts { Food = new FoodFacts { Hunger = 50, VisibleFailed = true } };
        var wLrnFail = new ReportWorldFacts { Food = new FoodFacts { Hunger = 50, LearnedFailed = true } };
        string ffVis = AIReportWorld.FoodFields(wVisFail, s => s);
        string ffLrn = AIReportWorld.FoodFields(wLrnFail, s => s);
        Program.Check(ffVis.Contains("지금 화면: 읽지 못함. 부숴 본 것 중 음식이 나온 것: 없음")
            && ffLrn.Contains("지금 화면: 화면에 없음. 부숴 본 것 중 음식이 나온 것: 읽지 못함"),
            "RW6-29 FoodFields outputs 읽지 못함 on VisibleFailed/LearnedFailed");
    }

    static void PlacesAndWorldFields()
    {
        // Golden strings derived from baseline 2909d7960 AIPlaces.cs:1132-1198, AIPlanReport.cs:113-148, AIMemory.cs:610-614, AIAvoidZones.cs:64-74.
        long now = 10000;
        var places = new PlacesFacts
        {
            MeX = 0f,
            MeZ = 0f,
            BaseText = "(-10,0), 호스트가 정함",
            BaseX = -10,
            BaseY = 0,
            EdgePlanActive = true,
            StandMain = false,
            StandX = 20,
            StandY = 0,
            Outposts = new List<PlaceOutpostFact>
            {
                new PlaceOutpostFact { Id = "base:2", By = "", X = 20, Y = 0 },
                new PlaceOutpostFact { Id = "base:3", By = "Claude", X = 40, Y = 0 },
            },
            FarmCount = 12,
            FarmMinDist = 7.4f,
            Pots = new List<PlacePotFact>
            {
                new PlacePotFact { Id = "CookingPot", X = -8, Y = 0, InMain = true, SeenUnix = now - 30 },
            },
            ChestLines = new List<PlaceLine>
            {
                new PlaceLine { Group = "other", Sub = "chest", Key = "chest:InventoryChest@-9,0", Dist = 9f, Text = "chest:InventoryChest@-9,0 공용 상자, 9칸, 기지 안, 10초 전에 봄" },
                new PlaceLine { Group = "other", Sub = "chest", Key = "chest:InventoryChest@21,0", IsChestArea = true, Dist = 21f, Text = "chest:InventoryChest@21,0 공용 상자, 21칸 — area:1 구역의 상자 8개 중 가장 가까운 것" },
            },
            Stations = new List<PlaceStationFact>
            {
                // Same tile as CookingPot (-8,0): must be excluded
                new PlaceStationFact { Id = "WoodenWorkBench", X = -8, Y = 0, InMain = true, SeenUnix = now - 30 },
                // Two stations at identical distance 5 (order preserved): WoodenWorkBench then SalvageAndRepairStation
                new PlaceStationFact { Id = "WoodenWorkBench", X = 3, Y = 4, InMain = true, SeenUnix = now - 120 },
                new PlaceStationFact { Id = "SalvageAndRepairStation", X = -3, Y = 4, InMain = true, SeenUnix = now - 60 },
                // Outpost station (far / out-of-view): InMain=false must NOT get ", 기지 안"
                new PlaceStationFact { Id = "CopperWorkbench", X = 22, Y = 0, InMain = false, SeenUnix = now - 3600 },
            },
            Ores = new List<PlaceOreFact>(),
            Waters = new List<PlaceWaterFact>(),
        };
        for (int i = 1; i <= 8; i++)
            places.Ores.Add(new PlaceOreFact { Ore = "CopperOre", X = i * 5, Y = 0, SeenUnix = now - 10 });
        for (int i = 1; i <= 5; i++)
            places.Waters.Add(new PlaceWaterFact { X = 0, Y = i * 4 });

        var w = new ReportWorldFacts
        {
            Unix = now,
            Finds = new FindEventFacts(new[]
            {
                new FindAlertBundle(new[] { FindAlertEvent.CreateSeen(5606, "AmberBoulder", -45, 23, 1, 1, false, 0, 0) }),
            }),
            BaseBoundary = new BaseBoundaryFacts(
                targets: new[] { (1, 0), (2, 0), (3, 0), (4, 0) },
                hasPlan: true,
                unseen: 2),
            Host = new HostFacts { InWorld = true, Distance = 14 },
            AvoidZones = new List<AvoidZone>
            {
                new AvoidZone { At = "tile:10,20", X = 10, Y = 20, R = 8, Why = "보스 구역", SetUnix = now - 45 },
                new AvoidZone { At = "tile:30,40", X = 30, Y = 40, R = 5, Why = "미래시각", SetUnix = now + 5 },
            },
            Places = places,
            Memory = new MemoryFacts { Seen = 120, Ores = 30, Stations = 7, CopperOres = 19, TinOres = 11 },
            VisiblePlayers = new List<VisiblePlayerFact>
            {
                new VisiblePlayerFact { Name = "Host", IsAi = false, Distance = 14, Direction = Compass.East, Health = 100, MaxHealth = 100, Doing = new MateDoing { Walking = true, WalkTo = Compass.East } },
                new VisiblePlayerFact { Name = "ChatGPT", IsAi = true, Distance = 6, Direction = Compass.North, Health = 80, MaxHealth = 100, Doing = new MateDoing { Swing = true } },
            },
        };

        var teamShown = new HashSet<string> { "station:WoodenWorkBench@3,4", "chest:InventoryChest@-9,0", "chest:InventoryChest@21,0", "pot:CookingPot@-8,0" };
        string pWithTeam = "{" + AIReportWorld.PlacesFields(w, teamShown, slim: false, s => s) + "}";
        string pNoTeam = "{" + AIReportWorld.PlacesFields(w, null, slim: false, s => s) + "}";
        string pSlim = "{" + AIReportWorld.PlacesFields(w, teamShown, slim: true, s => s) + "}";

        using var docTeam = JsonDocument.Parse(pWithTeam);
        var arrTeam = new List<string>();
        foreach (var el in docTeam.RootElement.GetProperty("places").EnumerateArray()) arrTeam.Add(el.GetString());
        using var docNoTeam = JsonDocument.Parse(pNoTeam);
        var arrNoTeam = new List<string>();
        foreach (var el in docNoTeam.RootElement.GetProperty("places").EnumerateArray()) arrNoTeam.Add(el.GetString());
        using var docSlim = JsonDocument.Parse(pSlim);
        var slimMore = docSlim.RootElement.GetProperty("places_more");

        int idxWb = arrNoTeam.IndexOf("station:WoodenWorkBench@3,4 제작대, 5칸, 기지 안, 2분 전에 봄");
        int idxRep = arrNoTeam.IndexOf("station:SalvageAndRepairStation@-3,4 제작대, 5칸, 기지 안, 1분 전에 봄");
        string outpostStation = "station:CopperWorkbench@22,0 제작대, 22칸, 1시간 전에 봄";
        Program.Check(
            arrTeam[0] == "base 본 기지 (-10,0), 호스트가 정함, 10칸, 둘레 있음 — 지금 전초기지 (20,0) 안이라 base·where 없는 place는 그 전초기지에 놓음"
            && arrTeam[1] == "base:2 전초기지(호스트가 정함), 20칸, 지금 이 안"
            && arrTeam[2] == "base:3 전초기지(Claude가 정함), 40칸"
            && arrTeam[3] == "core 코어 구역 귀환 지점 (0,0), 0칸"
            && arrTeam[4] == "farm 공용 밭 12칸, 7칸"
            // Same-tile station at (-8,0) excluded; pot stays even if teamShown had a pot key; chest area stays; individual chest & station excluded when teamShown has them
            && !arrNoTeam.Exists(s => s.Contains("station:WoodenWorkBench@-8,0"))
            && arrTeam.Contains("pot:CookingPot@-8,0 요리 솥, 8칸, 기지 안, 30초 전에 봄")
            && !arrTeam.Contains("station:WoodenWorkBench@3,4 제작대, 5칸, 기지 안, 2분 전에 봄")
            && !arrTeam.Contains("chest:InventoryChest@-9,0 공용 상자, 9칸, 기지 안, 10초 전에 봄")
            && arrTeam.Contains("chest:InventoryChest@21,0 공용 상자, 21칸 — area:1 구역의 상자 8개 중 가장 가까운 것")
            // Equal-distance order preserved, maintenance facility included, outpost station has no ", 기지 안", null teamShown restores both station and chest
            && idxWb >= 0 && idxRep == idxWb + 1
            && arrNoTeam.Contains("chest:InventoryChest@-9,0 공용 상자, 9칸, 기지 안, 10초 전에 봄")
            && arrTeam.Contains(outpostStation) && !outpostStation.Contains("기지 안")
            // Slim truncation populates places_more for ore (8-6=2) and water (5-3=2)
            && slimMore.GetProperty("ore").GetInt32() == 2 && slimMore.GetProperty("water").GetInt32() == 2,
            "RW6-19 PlacesFields preserves baseline order, equal-distance tie order, maintenance facility, pot-tile dedup, outpost InMain, teamShown filtering, null restore, and slim places_more");

        string fieldsJson = "{"
            + AIReportWorld.FindAlertField(w, s => s)
            + AIReportWorld.BaseBoundaryField(w, s => s)
            + AIReportWorld.AvoidField(w, s => s)
            + AIReportWorld.MemoryField(w, s => s)
            + AIReportWorld.HostField(w)
            + AIReportWorld.VisiblePlayersField(w, new HashSet<string> { "ChatGPT" }, s => s).TrimEnd(',')
            + "}";
        using var fDoc = JsonDocument.Parse(fieldsJson);
        var fr = fDoc.RootElement;
        var vpNoTeamJson = "{" + AIReportWorld.VisiblePlayersField(w, null, s => s).TrimEnd(',') + "}";
        using var vpNoTeamDoc = JsonDocument.Parse(vpNoTeamJson);
        Program.Check(
            fr.GetProperty("find_alert").GetString() == "호박 애벌레 바위 o:5606 tile:-45,23, 코어에서 북서쪽 51칸 — 처음 봄"
            && fr.GetProperty("base_boundary").GetString() == "둘레 막을 틈 4칸 ((1,0) (2,0) (3,0) (4,0)), 확인 전 2칸"
            && fr.GetProperty("avoid")[0].GetProperty("set_ago_s").GetInt64() == 45
            && fr.GetProperty("avoid")[1].GetProperty("set_ago_s").GetInt64() == 0
            && fr.GetProperty("memory").GetString() == "본 땅 120칸, 기억한 광석 30곳, 기억한 제작대 7곳, 기억한 구리 19곳, 주석 11곳"
            && AIReportWorld.MemorySummaryText(120, 30, 7) == "본 땅 120칸, 기억한 광석 30곳, 기억한 제작대 7곳"
            && fr.GetProperty("host").GetProperty("in_world").GetBoolean()
            && fr.GetProperty("host").GetProperty("distance").GetInt32() == 14
            && fr.GetProperty("visible_players")[0].GetProperty("doing").GetString() == "동쪽으로 걷는 중"
            && !fr.GetProperty("visible_players")[1].TryGetProperty("doing", out _)
            && vpNoTeamDoc.RootElement.GetProperty("visible_players")[1].GetProperty("doing").GetString() == "무기·도구를 휘두르는 중"
            && AIReportWorld.FindAlertField(new ReportWorldFacts(), s => s) == ""
            && AIReportWorld.BaseBoundaryField(new ReportWorldFacts(), s => s) == "",
            "RW6-20 FindAlertField, BaseBoundaryField, AvoidField (shared unix clock), MemoryField (shared summary template), HostField, and VisiblePlayersField (teamNames / null restore)");
    }

    static void ExperienceFactsAndRender()
    {
        var book = new ExpBook();
        long now = 20000;
        // 3 runs in chronological end order (ev1): recent renders newest first (index 0 = follow, index 1 = blocked maintain, index 2 = completed copper with future clock)
        book.Add(new ExpRun { run = "r1", key = "smelt:CopperBar", kind = "smelt", item = "CopperBar", count = 4, source = "llm", outcome = "completed", secs = 30, t1 = now + 2, play1 = 980, ev1 = 1 });
        book.Add(new ExpRun { run = "r2", key = "maintain:CopperMiningPick", kind = "maintenance", item = "CopperMiningPick", count = 1, source = "llm", outcome = "blocked", cls = "no_item", secs = 12, t1 = 0, play1 = 950, ev1 = 2 });
        book.Add(new ExpRun { run = "r3", key = "follow", kind = "follow", item = "", count = 0, source = "host", outcome = "cancelled", by = EndBy.Host, secs = 20, t1 = now - 40, play1 = 995, ev1 = 3 });

        var cond = new ExpCond { tool = "CopperMiningPick", toolLv = 2, weapon = "WoodSword", weaponLv = 1, armorLv = 1, hpMax = 120, area = "Dirt" };
        var open = new ExpRun { run = "r4", key = "gather:Wood", kind = "gather", item = "Wood", count = 10, source = "llm", play0 = 970 };
        var facts = ExpReport.BuildFacts(book, cond, 1000, "follow", new[] { "smelt:CopperBar", "maintain:CopperMiningPick" }, open: open, unixNow: now);
        string rendered = ExpReport.RenderJson(facts);
        using var doc = JsonDocument.Parse(rendered);
        var root = doc.RootElement;

        Program.Check(
            root.GetProperty("now").GetString() == "곡괭이 CopperMiningPick(레벨 2), 무기 WoodSword(레벨 1), 방어구 레벨 1, 최대 체력 120, 지역 Dirt"
            && root.GetProperty("goal_runs").GetInt32() == 3
            && root.GetProperty("running").GetString() == "gather:Wood×10(LLM) 30초째"
            && root.GetProperty("recent")[0].GetString() == "방금 follow(호스트) → 호스트가 취소, 20초"
            && root.GetProperty("recent")[1].GetString() == "방금 maintain:CopperMiningPick×1(LLM) → 막힘(가방에 없음), 12초"
            && root.GetProperty("recent")[2].GetString() == "방금 smelt:CopperBar×4(LLM) → 완료, 30초"
            && facts.RecentFacts.Count == 3
            && facts.RecentFacts[0].Index == 0 && facts.RecentFacts[0].WireKind == "follow" && facts.RecentFacts[0].Item == "" && facts.RecentFacts[0].AgoSeconds == 40 && !facts.RecentFacts[0].Done
            && facts.RecentFacts[1].Index == 1 && facts.RecentFacts[1].WireKind == "maintain" && facts.RecentFacts[1].Item == "CopperMiningPick" && facts.RecentFacts[1].Count == 1 && facts.RecentFacts[1].AgoSeconds == 50 && !facts.RecentFacts[1].Done
            && facts.RecentFacts[2].Index == 2 && facts.RecentFacts[2].WireKind == "smelt" && facts.RecentFacts[2].Item == "CopperBar" && facts.RecentFacts[2].Count == 4 && facts.RecentFacts[2].AgoSeconds == 0 && facts.RecentFacts[2].Done
            && AIReportWorld.ExperienceField(new ReportWorldFacts { Experience = null }) == "\"experience\":null,",
            "RW6-21 ExpReport.BuildFacts/RenderJson produce exact golden JSON, preserve report indices, use wire kind 'maintain', clamp future clock to 0, and fall back to play clock when t1==0");

        // 9b-A21: value snapshot immutability, live oreNow/craftNow capture, slim indices/More, and downs/verdicts parity
        {
            var bk = new ExpBook();
            long uNow = 50000;
            // Ore block (no_source) -> Changed via oreNow(CopperOre) captured at Gather
            var oreRun = new ExpRun
            {
                run = "e1", key = "gather:CopperOre", kind = "gather", item = "CopperOre", count = 8, source = "llm",
                outcome = "blocked", cls = "no_source", secs = 45, t1 = uNow - 120, play1 = 1900, ev1 = 1, area = "Clay",
                downs = 2, downBy = new List<string> { "Slime", "Larva", "Slime" },
                c1 = new ExpCond { tool = "WoodPick", toolLv = 1, weaponLv = 1, armorLv = 1, hpMax = 100, ore = 2, seen = 100, seenUnit = 1 },
                cDown = new ExpCond { weaponLv = 1, armorLv = 1, hpMax = 100 },
            };
            // Craft block (cannot_craft) -> Standing, then Changed if craftNow drops missing
            var craftDone = new ExpRun
            {
                run = "e2", key = "craft:CopperHelm", kind = "craft", item = "CopperHelm", count = 1, source = "host",
                outcome = "completed", secs = 20, t1 = uNow - 600, play1 = 1500, ev1 = 2, area = "Dirt",
            };
            var craftBlock = new ExpRun
            {
                run = "e3", key = "craft:CopperHelm", kind = "craft", item = "CopperHelm", count = 1, source = "llm",
                outcome = "blocked", cls = "cannot_craft", secs = 15, t1 = uNow - 30, play1 = 1970, ev1 = 3,
                craftMissing = 4, craftStation = 1,
                c1 = new ExpCond { toolLv = 2, hpMax = 120, seen = 120, seenUnit = 1 },
            };
            var placeRun = new ExpRun
            {
                run = "e4", key = "farm:HeartBerrySeed", kind = "farm", item = "HeartBerrySeed", count = 4, source = "llm",
                outcome = "blocked", cls = "ground_mismatch", doneN = 1, doneM = 4, secs = 18, t1 = 0, play1 = 1940, ev1 = 4,
            };
            bk.Add(oreRun); bk.Add(craftDone); bk.Add(craftBlock); bk.Add(placeRun);

            var liveCond = new ExpCond { tool = "CopperPick", toolLv = 2, weapon = "CopperSword", weaponLv = 2, armorLv = 1, hpMax = 140, area = "Clay", seen = 130, seenUnit = 1 };
            var liveOpen = new ExpRun { run = "e5", key = "gather:TinOre", kind = "gather", item = "TinOre", count = 6, source = "llm", play0 = 1910, downs = 1, downBy = new List<string> { "Caveling", "Caveling" } };
            int liveOre = 5;
            (int miss, int st) liveCraft = (2, 1);

            var snap = ExpReport.BuildFacts(bk, liveCond, 2000, "farm:HeartBerrySeed",
                new[] { "gather:CopperOre", "craft:CopperHelm", "farm:HeartBerrySeed" },
                oreNow: it => it == "CopperOre" ? liveOre : 0,
                open: liveOpen,
                craftNow: it => it == "CopperHelm" ? liveCraft : (-1, -1),
                slim: null,
                unixNow: uNow);
            string jsonBefore = ExpReport.RenderJson(snap);

            // Mutate live mutable sources (Now, Open, live ore/craft callbacks, and appending to Book) after BuildFacts: snapshot render must remain byte-identical
            liveCond.tool = "ScarletPick"; liveCond.toolLv = 9; liveCond.area = "Desert";
            liveOpen.downs = 9; liveOpen.downBy.Add("Boss"); liveOpen.play0 = 0;
            liveOre = 0; liveCraft = (99, 0);
            bk.Add(new ExpRun { run = "e6", key = "home", kind = "home", outcome = "completed", secs = 5, t1 = uNow, play1 = 2000, ev1 = 6 });

            string jsonAfter = ExpReport.RenderJson(snap);
            string jsonAgain = ExpReport.RenderJson(snap);
            using var sDoc = JsonDocument.Parse(jsonBefore);
            var sr = sDoc.RootElement;
            var byGoalArr = sr.GetProperty("by_goal");
            string oreNote = "", craftNote = "", farmNote = "";
            foreach (var bg in byGoalArr.EnumerateArray())
            {
                string k = bg.GetProperty("key").GetString();
                if (k == "gather:CopperOre") oreNote = bg.GetProperty("note").GetString();
                else if (k == "craft:CopperHelm") craftNote = bg.GetProperty("note").GetString();
                else if (k == "farm:HeartBerrySeed") farmNote = bg.GetProperty("note").GetString();
            }

            Program.Check(
                jsonBefore == jsonAfter && jsonAfter == jsonAgain
                && sr.GetProperty("now").GetString() == "곡괭이 CopperPick(레벨 2), 무기 CopperSword(레벨 2), 방어구 레벨 1, 최대 체력 140, 지역 Clay"
                && sr.GetProperty("running").GetString() == "gather:TinOre×6(LLM) 2분째, 그동안 쓰러짐 1(Caveling)"
                && sr.GetProperty("recent").GetArrayLength() == 4
                && sr.GetProperty("recent")[0].GetString() == "방금 farm:HeartBerrySeed×4(LLM) → 막힘(땅이 씨앗과 안 맞음) 1/4, 18초"
                && sr.GetProperty("recent")[3].GetString() == "2분 전 gather:CopperOre×8(LLM) → 막힘(모을 곳 못 찾음), 45초, Clay에서, 쓰러짐 2(Slime·Larva)"
                && oreNote.Contains("CopperOre을(를) 3곳 더 기억함") && oreNote.Contains("쓰러짐 2번(Slime 2, Larva, Clay; 마지막 쓰러짐 때와 달라짐: 무기 레벨 1→2, 최대 체력 100→140)")
                && craftNote.Contains("모자란 재료 4→2개") && craftNote.Contains("완료 때 보통 20초")
                && farmNote.Contains("자리에 묶인 막힘 1번(땅이 씨앗과 안 맞음)"),
                "9b-A21 exp 1. ExpReportFacts copies ExpCond/ExpRun/Open and oreNow/craftNow values at Gather; RenderJson is immutable across live mutations and renders exact words");

            // Slim mode: RecentFacts.Index matches recent[] indices before the trailing More line, and ByGoalMore renders the trailing count line
            var slimBk = new ExpBook();
            for (int i = 1; i <= 15; i++)
                slimBk.Add(new ExpRun { run = "s" + i, key = "gather:Item" + i, kind = "gather", item = "Item" + i, count = i, source = "llm", outcome = "completed", secs = 10, t1 = uNow - (16 - i) * 300, play1 = 100 + i * 10, ev1 = i });
            var slimFacts = ExpReport.BuildFacts(slimBk, new ExpCond(), 5000, "gather:Item15", new[] { "gather:Item15" }, slim: new ExpSlim { PinKeys = new[] { "gather:Item1" } }, unixNow: uNow);
            string slimJson = ExpReport.RenderJson(slimFacts);
            using var slimDoc = JsonDocument.Parse(slimJson);
            var slimRecent = slimDoc.RootElement.GetProperty("recent");
            var slimByGoal = slimDoc.RootElement.GetProperty("by_goal");
            bool idxMatch = slimFacts.RecentFacts.Count == slimFacts.Recent.Count && slimRecent.GetArrayLength() == slimFacts.Recent.Count + 1;
            for (int i = 0; i < slimFacts.RecentFacts.Count; i++)
                idxMatch &= slimFacts.RecentFacts[i].Index == i && slimRecent[i].GetString().Contains(slimFacts.Recent[i].key);
            Program.Check(idxMatch
                && slimFacts.RecentMore == 3
                && slimRecent[slimRecent.GetArrayLength() - 1].GetString() == ExpSlim.More(3, "끝난 목표")
                && slimFacts.ByGoal.Count == 2 && slimFacts.ByGoalMore == 13
                && slimByGoal[slimByGoal.GetArrayLength() - 1].GetString() == ExpSlim.More(13, "목표 키"),
                "9b-A21 exp 2. Slim ExpReportFacts preserves Recent[i] <-> RecentFacts[i].Index <-> recent[i] alignment and trailing More lines");

            // Disk format preservation: ExpRun.ToJson() -> ExpRun.From() round-trip is unchanged
            string disk = oreRun.ToJson();
            var round = ExpRun.From(ExpJson.Parse(disk) as Dictionary<string, object>);
            Program.Check(round != null && round.ToJson() == disk,
                "9b-A21 exp 3. ExpRun disk JSON serialization is unchanged");
        }
    }

    static void FarmFieldRender()
    {
        // 1) Existing-key byte parity against recorded prompt dumps:
        //    - 2026-12-07T00_28_52.148Z-gpt-r1-host_said (wood hoe, water can 0/100, multi-seed list, plan)
        //    - 2026-12-07T00_28_43.554Z-claude-r1-host_said (hoe None, water_can None, single seed, plan)
        const string planLine = "밭 계획 14칸: HeartBerrySeed 10칸, RootSeed 4칸 · 상자에 남길 씨앗 GlowingTulipSeed, BombPepperSeed";
        var gptRec = new ReportWorldFacts
        {
            Farm = new FarmFacts
            {
                Plots = 14, InView = 14, Empty = 10, EmptyAll = -1, Growing = 0, Dry = 0, Ripe = 4, NextRipeSeconds = -1,
                Seeds = new List<(string, int)> { ("HeartBerrySeed", 12), ("BombPepperSeed", 2), ("RootSeed", 1) },
                SeedsInChests = 27, Hoe = "WoodHoe", WaterCanName = "WaterCan", Water = 0, WaterMax = 100, WaterKnown = 479,
                PlanText = planLine,
            },
        };
        const string gptExpected = "\"farm\":{\"plots\":14,\"in_view\":14,\"empty\":10,\"growing\":0,\"dry\":0,\"ripe\":4,\"next_ripe_s\":-1,\"seeds\":\"HeartBerrySeed 12, BombPepperSeed 2, RootSeed 1\",\"seeds_in_chests\":27,\"hoe\":\"WoodHoe\",\"water_can\":\"WaterCan 0/100\",\"water_known\":479,\"plan\":\"밭 계획 14칸: HeartBerrySeed 10칸, RootSeed 4칸 · 상자에 남길 씨앗 GlowingTulipSeed, BombPepperSeed\"}";

        var claudeRec = new ReportWorldFacts
        {
            Farm = new FarmFacts
            {
                Plots = 14, InView = 14, Empty = 7, EmptyAll = -1, Growing = 0, Dry = 0, Ripe = 7, NextRipeSeconds = -1,
                Seeds = new List<(string, int)> { ("HeartBerrySeed", 4) },
                SeedsInChests = 27, Hoe = "None", WaterCanName = "None", Water = 0, WaterMax = 0, WaterKnown = 551,
                PlanText = planLine,
            },
        };
        const string claudeExpected = "\"farm\":{\"plots\":14,\"in_view\":14,\"empty\":7,\"growing\":0,\"dry\":0,\"ripe\":7,\"next_ripe_s\":-1,\"seeds\":\"HeartBerrySeed 4\",\"seeds_in_chests\":27,\"hoe\":\"None\",\"water_can\":\"None\",\"water_known\":551,\"plan\":\"밭 계획 14칸: HeartBerrySeed 10칸, RootSeed 4칸 · 상자에 남길 씨앗 GlowingTulipSeed, BombPepperSeed\"}";

        Program.Check(AIReportWorld.FarmField(gptRec, s => s) == gptExpected
            && AIReportWorld.FarmField(claudeRec, s => s) == claudeExpected,
            "RW6-23 FarmField matches recorded gpt-r1 and claude-r1 farm JSON byte-for-byte on existing keys");

        // 2) ground-fix text taken directly from Core AIFarmGroundFix.ReportLine (plan_note removed)
        string gfLine = AIFarmGroundFix.ReportLine(4, new[] { "Stone" }, null, null);
        var withPlanAndFix = new ReportWorldFacts
        {
            Farm = new FarmFacts
            {
                Plots = 14, InView = 10, Empty = 0, EmptyAll = 6, Growing = 4, Dry = 1, Ripe = 0, NextRipeSeconds = 95,
                Seeds = new List<(string, int)> { ("CarrockSeed", 3) },
                SeedsInChests = 12, Hoe = "CopperHoe", WaterCanName = "WaterCan", Water = 35, WaterMax = 100, WaterKnown = 12,
                PlanText = planLine + " · " + gfLine,
            },
        };
        string fixJson = AIReportWorld.FarmField(withPlanAndFix, s => s);
        Program.Check(gfLine == "바닥 고르기 남은 4칸(Stone)"
            && fixJson == "\"farm\":{\"plots\":14,\"in_view\":10,\"empty\":0,\"empty_all\":6,\"growing\":4,\"dry\":1,\"ripe\":0,\"next_ripe_s\":95,\"seeds\":\"CarrockSeed 3\",\"seeds_in_chests\":12,\"hoe\":\"CopperHoe\",\"water_can\":\"WaterCan 35/100\",\"water_known\":12,\"plan\":\"밭 계획 14칸: HeartBerrySeed 10칸, RootSeed 4칸 · 상자에 남길 씨앗 GlowingTulipSeed, BombPepperSeed · 바닥 고르기 남은 4칸(Stone)\"}"
            && !fixJson.Contains("\"plan_note\"")
            && !fixJson.Contains("1칸 삽이 있는 멤버만 함"),
            "RW6-24 FarmField renders AIFarmGroundFix.ReportLine without shovel rule tail or plan_note, Water/WaterMax order, and empty_all right after empty");

        // 3) Specification synthetic goldens: no active plan (empty_all omitted) and active plan with empty == empty_all (empty_all still emitted)
        var noPlan = new ReportWorldFacts
        {
            Farm = new FarmFacts
            {
                Plots = 6, InView = 6, Empty = 2, EmptyAll = -1, Growing = 3, Dry = 1, Ripe = 1, NextRipeSeconds = -1,
                Seeds = new List<(string, int)>(), SeedsInChests = 0, Hoe = "None", WaterCanName = "None", WaterKnown = 0,
            },
        };
        var equalEmpty = new ReportWorldFacts
        {
            Farm = new FarmFacts
            {
                Plots = 14, InView = 14, Empty = 7, EmptyAll = 7, Growing = 0, Dry = 0, Ripe = 7, NextRipeSeconds = -1,
                Seeds = new List<(string, int)> { ("HeartBerrySeed", 4) }, SeedsInChests = 27, Hoe = "None", WaterCanName = "None", WaterKnown = 551,
            },
        };
        string noPlanJson = AIReportWorld.FarmField(noPlan, s => s);
        string eqJson = AIReportWorld.FarmField(equalEmpty, s => s);
        Program.Check(noPlanJson == "\"farm\":{\"plots\":6,\"in_view\":6,\"empty\":2,\"growing\":3,\"dry\":1,\"ripe\":1,\"next_ripe_s\":-1,\"seeds\":\"없음\",\"seeds_in_chests\":0,\"hoe\":\"None\",\"water_can\":\"None\",\"water_known\":0}"
            && !noPlanJson.Contains("\"empty_all\"") && !noPlanJson.Contains("\"plan_note\"") && !noPlanJson.Contains("\"plan\"")
            && eqJson.Contains("\"empty\":7,\"empty_all\":7,"),
            "RW6-25 FarmField synthetic spec: omits empty_all when EmptyAll < 0 and emits empty_all even when empty == empty_all");

        // 4) Defensive null handling (new safe behavior, kept separate from baseline parity checks)
        const string nullDefault = "\"farm\":{\"plots\":0,\"in_view\":0,\"empty\":0,\"growing\":0,\"dry\":0,\"ripe\":0,\"next_ripe_s\":-1,\"seeds\":\"없음\",\"seeds_in_chests\":0,\"hoe\":\"None\",\"water_can\":\"None\",\"water_known\":0}";
        Program.Check(AIReportWorld.FarmField(new ReportWorldFacts { Farm = null }, s => s) == nullDefault
            && AIReportWorld.FarmField(null, s => s) == nullDefault,
            "RW6-26 FarmField safely emits default zeroed farm JSON when ReportWorldFacts or Farm is null");
    }

    static void Wiring()
    {
        string gather = Src("AIReportGather.cs");
        string report = Src("AIPlanReport.cs");
        string planner = Src("AIPlanner.cs") + "\n" + Src("AIPlanner.Delivery.cs");
        string bas = Src("AIBase.cs");
        string smelt = Src("AISmelt.cs");
        string mem = Src("AIMemory.cs");
        string wfacts = Src("AIReportWorld.Facts.cs");
        string cookFacts = Src("AICook.Facts.cs");

        var paths = new ReportWorldFacts();
        string original = AIReportWorld.BridgeJson(paths, s => s);
        paths.NoPathLive = new List<(int, int, int)>();
        string prefix = original.Substring(0, original.Length - 1) + ",\"no_path_live\":";
        Program.Check(AIReportWorld.BridgeJson(paths, s => s) == prefix + "[]}", "loaded empty path memory leaves v3 intact");
        paths.NoPathLive.Add((42, 3, -7));
        Program.Check(AIReportWorld.BridgeJson(paths, s => s) == prefix + "[[42,3,-7]]}"
            && wfacts.Contains("NoPathLive = f.NoPathLive"), "live path identity only on bridge side");
        string capture = gather.Split("CaptureNoPaths(ReportFacts f)")[1].Split("private static")[0];
        Program.Check(gather.Contains("F.NoPathLive = CaptureNoPaths(F);")
            && capture.Contains("NowFor((tile.x, tile.y), AITravel.LoadedRoom(tile), f.NowT)")
            && capture.Contains("AIWayMemory.CaptureNoPaths(mem, now)") && !capture.Contains("InRange") && !capture.Contains("AIVision"),
            "report uses the loaded body room and adds no visibility or range filter");
        int wfgAt = wfacts.IndexOf("internal static ReportWorldFacts WorldFactsGather(ReportFacts f)", StringComparison.Ordinal);
        string wfgBody = wfgAt >= 0 ? wfacts.Substring(wfgAt) : "";
        Program.Check(wfgAt > 0 && !wfgBody.Contains("f.Server") && !wfgBody.Contains("f.Player"),
            "RW6-14 WorldFactsGather takes ReportFacts only and never touches f.Server or f.Player");
        Program.Check(wfacts.Contains("AIMemory.Load();") && mem.Contains("private static bool Ensure()"),
            "RW6-15 food capture calls public AIMemory.Load() without changing private AIMemory.Ensure()");
        Program.Check(bas.Contains("public static string Meaning(int h) => AIReportWorld.HungerMeaning(h);") && !bas.Contains("public static string ReportFields(")
            && smelt.Contains("public static partial class AISmelt"),
            "RW6-16 AIFood.Meaning delegates to AIReportWorld.HungerMeaning, AIFood.ReportFields removed, AISmelt is partial");
        Program.Check(!gather.Contains("Enum.TryParse") && !gather.Contains("Split(':')[0]") && gather.Contains("F.World = AIReportWorldGather.WorldFactsGather(F);")
            && report.Contains("AIReportWorld.SmeltStationsJson(f.World, team, Esc)")
            && !report.Contains("AIBase.CanStore(") && !report.Contains("AIBase.BaseDist(") && !report.Contains("AICook.ReportFields(") && !report.Contains("AISmelt.StationsJson(")
            && planner.Contains("\\\"world_facts\\\":{AIReportWorld.BridgeJson(built.World, AIPlanReport.EscOf)}"),
            "RW6-17 Render direct calls and C16 removed; SmeltStationsJson receives Core TeamRenderResult; AIPlanner sends world_facts");
        Program.Check(cookFacts.Contains("AIReportWorld.SelectCookPairs(")
            && cookFacts.Contains("AIReportWorld.IsHungryForCook(cookHunger, AIFood.EatBelow, bagFoodCount)")
            && cookFacts.Contains("AIReportWorld.EvaluateCookPots("),
            "RW6-18 AICook.CaptureReport shares SelectCookPairs, IsHungryForCook, and EvaluateCookPots with ReportWorldTests");

        string places = Src("AIPlaces.cs");
        string exp = Src("AIExperience.cs");
        string farmSrc = Src("AIFarm.cs");
        string basePlanFarm = Src("AIBasePlan.Farm.cs");
        Program.Check(
            !places.Contains("public static string ReportFields(")
            && !exp.Contains("public static string ReportPart(")
            && !planner.Contains("public static string AvoidReportJson(")
            && mem.Contains("AIReportWorld.MemorySummaryText(AITravel.ObservedCount, _ores.Count, _stations.Count)")
            && wfacts.Contains("f.KnownPots") && wfacts.Contains("f.MemoryStations") && wfacts.Contains("f.WorldBases") && wfacts.Contains("f.StandingBase")
            && !wfacts.Contains("f.Stations")
            && report.Contains("AIReportStock.RenderTeam(f.Stock, Esc, out Exception teamError)")
            && report.Contains("AIReportWorld.PlacesFields(f.World, team, slim, Esc)")
            && report.Contains("AIReportWorld.VisiblePlayersField(f.World, team, Esc)")
            && !report.Contains("f.TeamShown") && !report.Contains("f.TeamNames"),
            "RW6-22 Places/Experience/Avoid/Memory wiring removes ReportFields/ReportPart/AvoidReportJson, reuses Gather collections without F.Stations, shares MemorySummaryText, and delegates team exclusion/recovery to Core AIReportStock.RenderTeam");

        // Farm field filling expressions and gather/render wiring pinned against source
        Program.Check(
            wfgBody.Contains("Plots = s.plots")
            && wfgBody.Contains("InView = s.inView")
            && wfgBody.Contains("Empty = s.empty.Count")
            && wfgBody.Contains("EmptyAll = s.plan != null && s.emptyAll != null ? s.emptyAll.Count : -1")
            && wfgBody.Contains("Growing = s.growing.Count")
            && wfgBody.Contains("Dry = s.dry.Count")
            && wfgBody.Contains("Ripe = s.ripe.Count")
            && wfgBody.Contains("NextRipeSeconds = s.nextRipe < 0f ? -1 : (int)math.round(s.nextRipe)")
            && wfgBody.Contains("seeds.Add((x.id.ToString(), x.count))")
            && wfgBody.Contains("Seeds = seeds")
            && wfgBody.Contains("SeedsInChests = AIReportStock.FarmSeedsCount(f.Stock)")
            && !wfgBody.Contains("s.seedsChest")
            && wfgBody.Contains("Hoe = s.hoe.ToString()")
            && wfgBody.Contains("WaterCanName = s.can.ToString()")
            && wfgBody.Contains("Water = s.water")
            && wfgBody.Contains("WaterMax = s.waterMax")
            && wfgBody.Contains("WaterKnown = f.FarmWaterKnown")
            && wfgBody.Contains("CanFarm = f.CanFarmWhy == null")
            && !wfgBody.Contains("OthersLine")
            && wfgBody.Contains("PlanText = f.FarmPlanText ?? \"\"")
            && !wfgBody.Contains("AIFarm.") && !wfgBody.Contains("AIBasePlan.")
            && !farmSrc.Contains("ReportFields(") && farmSrc.Contains("internal static int KnownWaterCount => S.water.Count;")
            && !basePlanFarm.Contains("FarmReportPart(") && basePlanFarm.Contains("public static string FarmReportText()")
            && gather.Contains("F.FarmPlanText = AIBasePlan.FarmReportText();")
            && gather.Contains("F.FarmWaterKnown = AIFarm.KnownWaterCount;")
            && report.Contains("AIReportWorld.FarmField(f.World, Esc)")
            && !report.Contains("AIFarm.ReportFields(") && !report.Contains("AIBasePlan.FarmReportPart("),
            "RW6-27 WorldFactsGather populates all FarmFacts fields from pre-captured ReportFacts without s.seedsChest or game calls, and Render delegates to AIReportWorld.FarmField");
    }

    // 9b A18: the life and nearby pieces of the world facts are source values (pot looks and avoid judgements, food sources,
    // unsupported smelt recipes and the chests no one read inside, seen players' side and doing, craft recipes) drawn by the
    // renderer. The expected words are the ones the producers wrote before the values.
    static void Stage9bLifeValues()
    {
        var st = new PotState { InA = 1, NA = 1, InB = 2, NB = 1 };
        var mine = new PotRecord { Member = "Me", InA = 1, InB = 2, AtMs = 10 };
        var other = new PotRecord { Member = "Grok", InA = 1, InB = 2, AtMs = 20 };
        var puttingOther = new PotRecord { Member = "Claude", InA = 3, InB = 4, AtMs = 30, Putting = true };
        string cookingBy = AIPotUse.Decide(st, "Me", new[] { mine, other }, 40).Why;
        string cookingNobody = AIPotUse.Decide(st, "Me", new PotRecord[0], 40).Why;
        string puttingEmpty = AIPotUse.Decide(new PotState(), "Me", new[] { puttingOther }, 40).Why;
        string puttingFull = AIPotUse.Decide(new PotState { InA = 3, NA = 1 }, "Me", new[] { puttingOther }, 40).Why;
        string stalledBy = AIPotUse.Decide(new PotState { InA = 1, NA = 1 }, "Me", new[] { other }, 40).Why;
        string stalledNobody = AIPotUse.Decide(new PotState { InA = 9, NA = 1 }, "Me", new PotRecord[0], 40).Why;
        string use = AIPotUse.Decide(new PotState(), "Me", new PotRecord[0], 40).Why;
        string own = AIPotUse.Decide(st, "Me", new[] { mine }, 40).Why;
        Program.Check(cookingBy == "Grok가 요리 중" && cookingNobody == "누가 넣었는지 모르는 요리 중" && puttingEmpty == "Claude가 넣는 중" && puttingFull == "Claude가 넣는 중"
            && stalledBy == "한쪽 입력만 남아 멈춤(Grok가 넣음)" && stalledNobody == "한쪽 입력만 남아 멈춤" && use == "" && own == ""
            && PotUse.AvoidCopy(AIPotUse.Decide(new PotState(), "Me", new PotRecord[0], 40)) == null && PotUse.AvoidCopy(null) == null,
            $"9b-A18 1 pot avoid words come from the judgement's kind and member: {cookingBy}|{puttingFull}|{stalledBy}");

        var look = new PotLook { Id = "CookingPot", X = 3, Y = -4, Dist = 2.26f, InA = "HeartBerry", NA = 2, InB = "Mushroom", NB = 1, OutId = "CookedSoup", OutN = 3, TimeLeft = 4.6f };
        var lookHidden = new PotLook { Id = "CookingPot", X = 3, Y = -4, Dist = 2.26f, InA = "HeartBerry", NA = 2, InB = "Mushroom", NB = 1 };
        var lookOne = new PotLook { Id = "CookingPot", X = 0, Y = 0, Dist = 0f, InA = "None", InB = "Mushroom", NB = 4, OutId = "None" };
        Program.Check(look.Text == "CookingPot (3,-4) 2.3칸: 입력 [HeartBerry 2, Mushroom 1], 출력 CookedSoup 3, 요리 중(이번 접시 5초 남음)"
            && lookHidden.Text == "CookingPot (3,-4) 2.3칸: 입력 [HeartBerry 2, Mushroom 1], 출력 빈 칸, 요리 중"
            && lookOne.Text == "CookingPot (0,0) 0.0칸: 입력 [빈 칸, Mushroom 4], 출력 빈 칸",
            $"9b-A18 2 a pot look draws the old pot words (inputs, output, cooking, time left): {look.Text}");

        var avoid = new PotUse { Kind = PotUseKind.Avoid, Cooking = true, By = "Grok" };
        var w = new ReportWorldFacts
        {
            Unix = 1000,
            Cook = new CookFacts
            {
                InViewPots = new List<CookInViewPotFact>
                {
                    new CookInViewPotFact { X = 3, Y = -4, UseKind = PotUseKind.Avoid, Look = look.Copy(), Avoid = PotUse.AvoidCopy(avoid) },
                    new CookInViewPotFact { X = 0, Y = 0, UseKind = PotUseKind.Use, Look = lookOne.Copy() },
                },
            },
        };
        string before = AIReportWorld.CookField(w, s => s);
        look.OutN = 0; look.Id = "Changed"; avoid.By = "Other"; avoid.Cooking = false; avoid.Stalled = true;
        string after = AIReportWorld.CookField(w, s => s);
        Program.Check(before == after
            && before.Contains("\"pots\":\"CookingPot (3,-4) 2.3칸: 입력 [HeartBerry 2, Mushroom 1], 출력 CookedSoup 3, 요리 중(이번 접시 5초 남음) — 피함: Grok가 요리 중; CookingPot (0,0) 0.0칸: 입력 [빈 칸, Mushroom 4], 출력 빈 칸\""),
            $"9b-A18 3 in-view pots render the look and ' — 피함: ' words; changing the source after the copy changes nothing: {before}");

        var places = new PlacesFacts { Pots = new List<PlacePotFact> { new PlacePotFact { Id = "CookingPot", X = 2, Y = 0, InMain = true, Avoid = new PotUse { Kind = PotUseKind.Avoid, Stalled = true }, SeenUnix = 990 } } };
        string pf = AIReportWorld.PlacesFields(new ReportWorldFacts { Unix = 1000, Places = places }, null, slim: false, s => s);
        Program.Check(pf.Contains("pot:CookingPot@2,0 요리 솥, 2칸, 기지 안, 한쪽 입력만 남아 멈춤, 10초 전에 봄"),
            $"9b-A18 4 a remembered pot's place line keeps the avoid words: {pf}");

        Program.Check(new FoodSourceLook { Kind = FoodSourceKind.Unripe, Id = "HeartBerryPlant", Harvest = "HeartBerry" }.Text == "덜 자란 HeartBerryPlant(아직 열매 없음)"
            && new FoodSourceLook { Kind = FoodSourceKind.RipeNoFood, Id = "WoodPlant", Harvest = "None" }.Text == "다 자란 WoodPlant(부수면 None)"
            && new FoodSourceLook { Kind = FoodSourceKind.RipeFood, Id = "HeartBerryPlant", Harvest = "HeartBerry", N = 2, Hunger = 12 }.Text == "다 자란 HeartBerryPlant(열매가 보임) — 부수면 HeartBerry 2개(하나에 배고픔 +12)"
            && new FoodSourceLook { Kind = FoodSourceKind.Ground, Id = "Mushroom", Harvest = "Mushroom", N = 1, Hunger = 10 }.Text == "땅에 난 Mushroom — 부수면 Mushroom가 떨어짐(배고픔 +10)"
            && new FoodSourceLook().Text == null,
            "9b-A18 5 a food source's kind, id, harvest, count and hunger draw the old how words");

        var tag = new SmeltUnsupported { Kind = SmeltUnsupportedKind.Tag, Tag = "Food", Material = "Coal" };
        var yield = new SmeltUnsupported { Kind = SmeltUnsupportedKind.Yield, Amount = 2, InitialAmount = 3 };
        var yieldZero = new SmeltUnsupported { Kind = SmeltUnsupportedKind.Yield, Amount = 1, InitialAmount = 0 };
        Program.Check(tag.Text == "태그 레시피(재료 태그 Food) — 게임 표시·레시피 버튼은 Coal을(를) 쓰지만 자동 가공은 그 태그의 물건 1개×레시피 수량을 소비하므로 재료·양을 맞게 말할 수 없어 지원하지 않음"
            && yield.Text == "한 번에 6개가 나오는 레시피(레시피 수량 2, 기본 수량 3) — 개당 시간·개수 계산이 맞지 않아 지원하지 않음"
            && yieldZero.Text == "한 번에 1개가 나오는 레시피(레시피 수량 1, 기본 수량 0) — 개당 시간·개수 계산이 맞지 않아 지원하지 않음",
            "9b-A18 6 an unsupported smelt recipe's kind and numbers draw the old reason words");

        var unseen = new List<StockChest> { new StockChest { X = 8, Y = -6 }, new StockChest { X = -32, Y = -1 }, new StockChest { X = 1, Y = 1 }, new StockChest { X = 2, Y = 2 } };
        var row = new SmeltCanDoRowFact { Output = "CopperBar", Recipe = new SmeltRecipe("CopperBar", "CopperOre", 5, 4f), Bag = 3, Chests = 7, InputRoom = 50, LeftNow = -1f, Unseen = AIStockScope.PlacesOf(unseen) };
        var wSmelt = new ReportWorldFacts { Smelt = new SmeltStateFacts { CanDo = new List<SmeltCanDoStationFact> { new SmeltCanDoStationFact { Key = "station:Furnace@1,2", Rows = new List<SmeltCanDoRowFact> { row, new SmeltCanDoRowFact { Output = "Glass", Unsupported = yield.Copy() } } } } } };
        string sj = AIReportWorld.SmeltCanDoJson(wSmelt, s => s);
        unseen[0].X = 99; unseen.Clear(); yield.Amount = 9;
        string sj2 = AIReportWorld.SmeltCanDoJson(wSmelt, s => s);
        Program.Check(sj == sj2
            && sj == "{\"station:Furnace@1,2\":[\"CopperBar: CopperOre 5개당 1개, 1개 약 4초, 지금 가방 3개·시설 10칸 안 상자 7개(안을 모르는 상자 4개((8,-6) (-32,-1) (1,1) 외 1개))로 최대 2개(입력 칸 한도 50개)\",\"Glass: smelt 지원 안 함 — 한 번에 6개가 나오는 레시피(레시피 수량 2, 기본 수량 3) — 개당 시간·개수 계산이 맞지 않아 지원하지 않음\"]}",
            $"9b-A18 7 can_do.smelt draws the scope label and the unseen chests from the row's copies: {sj}");

        Program.Check(new MateDoing().Text == "서 있음"
            && new MateDoing { Down = true }.Text == "쓰러져 있음"
            && new MateDoing { Down = true, Enemy = "Slime", EnemyDist = 1.26f }.Text == "쓰러져 있음, 적 Slime이(가) 1.3칸 옆에 있음"
            && new MateDoing { Swing = true }.Text == "무기·도구를 휘두르는 중"
            && new MateDoing { Swing = true, Walking = true, WalkTo = Compass.South }.Text == "남쪽으로 걷는 중, 휘두르는 중"
            && new MateDoing { Walking = true, WalkTo = Compass.West, Enemy = "Larva", EnemyDist = 3f }.Text == "서쪽으로 걷는 중, 적 Larva이(가) 3.0칸 옆에 있음"
            && CompassWords.Of(1f, 1f) == Compass.East && CompassWords.Of(-2f, 2f) == Compass.West && CompassWords.Of(0f, 0f) == Compass.West
            && CompassWords.Of(0.5f, 1f) == Compass.North && CompassWords.Of(0f, -1f) == Compass.South
            && CompassWords.Word(Compass.East) == "동" && CompassWords.Word(Compass.West) == "서" && CompassWords.Word(Compass.North) == "북" && CompassWords.Word(Compass.South) == "남",
            "9b-A18 8 a seen player's doing and side draw the old words (down, swing, walk side, the enemy next to it; ties east-west, zero west)");

        var mate = new MateDoing { Walking = true, WalkTo = Compass.North };
        var wv = new ReportWorldFacts { VisiblePlayers = new List<VisiblePlayerFact> { new VisiblePlayerFact { Name = "Grok", IsAi = true, Distance = 3, Direction = Compass.South, Health = 5, MaxHealth = 10, Doing = MateDoing.CopyOf(mate) }, new VisiblePlayerFact { Name = "Host", Direction = Compass.East } } };
        string vp = AIReportWorld.VisiblePlayersField(wv, null, s => s);
        mate.WalkTo = Compass.East; mate.Swing = true;
        Program.Check(vp == AIReportWorld.VisiblePlayersField(wv, null, s => s)
            && vp == "\"visible_players\":[{\"name\":\"Grok\",\"role\":\"ai_teammate\",\"distance\":3,\"direction\":\"남\",\"hp\":\"5/10\",\"doing\":\"북쪽으로 걷는 중\"},{\"name\":\"Host\",\"role\":\"host\",\"distance\":0,\"direction\":\"동\",\"hp\":\"0/0\",\"doing\":\"\"}],",
            $"9b-A18 9 visible_players draws the side word and the doing copy (null doing as empty): {vp}");

        var torch = new CraftRecipeLine { Item = "Torch", Mats = { ("Wood", 1, 5), ("Resin", 2, 0) } };
        var wc = new ReportWorldFacts { CanDo = new CanDoCoreFacts { CraftGroups = new List<CanDoCraftGroupFact> { new CanDoCraftGroupFact { Where = "손", Items = new List<CraftRecipeLine> { torch, new CraftRecipeLine { Item = "Odd" } } } } } };
        string cd = AIReportWorld.CanDoField(wc, canRecoverGrave: false, s => s);
        Program.Check(torch.Text == "Torch: Wood 5/1, Resin 0/2" && cd.Contains("\"craft\":{\"손\":[\"Torch: Wood 5/1, Resin 0/2\",\"Odd: 재료 정보 없음\"]}"),
            $"9b-A18 10 can_do.craft draws each recipe's materials as before (have/need, none → 재료 정보 없음): {cd}");

        string cookFacts = Src("AICook.Facts.cs"), worldFacts = Src("AIReportWorld.Facts.cs"), smeltFacts = Src("AISmelt.Facts.cs"), gather = Src("AIReportGather.cs"), agents = Src("AIAgents.cs"), cook = Src("AICook.cs"), food = Src("AIBase.cs");
        Program.Check(cookFacts.Contains("Look = v.Look,") && cookFacts.Contains("Avoid = PotUse.AvoidCopy(u),") && cookFacts.Contains("Last = m.lastLook?.Copy(),")
            && !cookFacts.Contains("AvoidText(") && !cookFacts.Contains("m.last ") && !cookFacts.Contains("m.avoid ")
            && cook.Contains("m.lastLook = v.Look;") && cook.Contains("m.avoidUse = PotUse.AvoidCopy(UseOf(v));")
            && worldFacts.Contains("Source = s.info.look?.Copy()") && worldFacts.Contains("Avoid = PotUse.AvoidCopy(p.avoidUse),")
            && worldFacts.Contains("Direction = p.heading,") && worldFacts.Contains("Doing = MateDoing.CopyOf(p.seenDoing),")
            && smeltFacts.Contains("var un = Unsupported(server, k.id, item);") && smeltFacts.Contains("MaterialsSeen(server, player, k, mat, out int bag, out int chests, out var unseen);")
            && !smeltFacts.Contains("ChestWord") && gather.Contains("lines[name] = new CraftRecipeLine {") && !gather.Contains("AICraft.MaterialsText(")
            && agents.Contains("sp.heading = CompassWords.Of(v.x, v.y);") && agents.Contains("sp.seenDoing = doing;") && !agents.Contains("쪽으로 걷는 중")
            && food.Contains("public FoodSourceLook look; public string how => look?.Text;") && !food.Contains("r.how ="),
            "9b-A18 11 producers hand on values (pot look and avoid copies, food source look, side and doing, unsupported reason, unseen chests, recipe lines)");
    }

    static void Stage9bA23TeamExclusionT8()
    {
        // T8 / F1-32 / A19·23 three boundaries:
        // 1) Team budget drop (outpost Furnace@-60,1 dropped from ShownIds, kept in ShownByKind) + member now omission
        // 2) Core RenderTeam success excludes only ShownIds / non-omitted MemberNames (pot & chest-area never excluded; shown furnace keeps SmeltLoadOnly only when Load != null)
        // 3) Core RenderTeam failure recovers all outside-team paths while preserving Gather's ShareReportHistory (ShownByKind) and stock.outside_lines unchanged
        // 4) Gather-absent team creates no history entry; same answer runs AIStationIntent.Filter identically after success or render failure
        var bases = new List<ShareBase>
        {
            new ShareBase("base", true, -80, 30),
            new ShareBase("tile:100,0", false, 100, 0),
            new ShareBase("tile:-60,0", false, -60, 0),
        };
        var board = new ShareBoard();
        BoardStation Fur(int x, int y) => new BoardStation
        {
            Key = AIShareBoard.StationKey("Furnace", x, y),
            Kind = "Furnace",
            X = x,
            Y = y,
            Process = true,
            StateKnown = true,
            OutputItem = "CopperBar",
            OutputN = 2,
            SeenBy = "Claude",
            SeenMs = 1000,
            Visible = true,
        };
        BoardChest Ch(int x, int y, string item, int n) => new BoardChest
        {
            Key = AIShareBoard.ChestKey("InventoryChest", x, y),
            X = x,
            Y = y,
            Opened = true,
            Free = 10,
            Slots = 18,
            Items = new Dictionary<string, int>(StringComparer.Ordinal) { [item] = n },
            SeenBy = "Claude",
            SeenMs = 1000,
            OpenedMs = 1000,
        };
        for (int i = 0; i < 4; i++) board.PutStation(Fur(-80 + i, 30));
        board.PutChest(Ch(-78, 31, "CopperOre", 10));
        for (int i = 0; i < 6; i++)
        {
            board.PutStation(Fur(100 + i, 1));
            board.PutStation(Fur(-60 + i, 1));
            board.PutChest(Ch(100 + i, 5, "CopperOre", 30 + i));
            board.PutChest(Ch(-60 + i, 5, "TinOre", 10 + i));
        }
        var mine = new HashSet<string>(StringComparer.Ordinal);
        foreach (var k in board.Stations.Keys) mine.Add(k);
        foreach (var k in board.Chests.Keys) mine.Add(k);
        var members = new List<BoardMember>
        {
            new BoardMember { Name = "Gemini", Index = 1, Goal = "구리 모으기", Now = "1/2 gather CopperOre 10", Where = "기지 3칸" },
            new BoardMember { Name = "Grok", Index = 2, Goal = "구리", Now = new string('현', 450), Where = "기지 5칸" },
        };
        var baseRows = AIShareBoard.BaseRows(board, mine, bases, 95, 0, null, "Claude", 1000);
        var fitted = AIShareBoard.FitTeamFacts(members, baseRows, null, null, 400, 700, 600);

        // Gather-side history recorded once when team exists; absent-team report does not record.
        var history = new ShareReportHistory();
        history.Note(11, fitted.CopyShownByKind());

        const string mainFurnaceKey = "station:Furnace@-80,30";
        const string mainFurnaceNoLoadKey = "station:Furnace@-79,30";
        const string droppedFurnaceKey = "station:Furnace@-60,1";
        const string mainChestKey = "chest:InventoryChest@-78,31";
        const string potKey = "pot:CookingPot@-77,31";

        var stock = new ReportStockFacts
        {
            AsOfUnix = 1000,
            Team = fitted,
            Chests = new List<StockChestRow>
            {
                new StockChestRow { Key = mainChestKey, Id = "InventoryChest", X = -78, Y = 31, BaseId = "base", Opened = true, OpenedUnix = 990, Free = 10, Slots = 18, ShownInTeam = fitted.HasShownId(mainChestKey), Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperOre"] = 10 } },
                new StockChestRow { Key = "chest:CopperChest@50,50", Id = "CopperChest", X = 50, Y = 50, BaseId = "", Opened = true, OpenedUnix = 980, Free = 12, Slots = 18, ShownInTeam = false, Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["Wood"] = 9 } },
            },
            OutsideLines = new List<StockOutsideLine>
            {
                new StockOutsideLine { X = 50, Y = 50, Line = 0, Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["Wood"] = 9 } },
            },
            ChestAreaLines = new List<StockChestAreaLine>
            {
                new StockChestAreaLine { Area = new ChestAreaFact { Id = "area:outside", MinX = 32, MinY = 32, Size = 32, Count = 1, Near = 50f }, OpenedCount = 1 },
            },
            ChestAreaLinesAll = new List<StockChestAreaLine>
            {
                new StockChestAreaLine { Area = new ChestAreaFact { Id = "area:all", MinX = -96, MinY = 0, Size = 64, Count = 13, Near = 2f }, OpenedCount = 13 },
            },
        };
        string stockBridgeBefore = AIReportStock.BridgeJson(stock);

        var world = new ReportWorldFacts
        {
            Unix = 1000,
            Smelt = new SmeltStateFacts
            {
                Stations = new List<SmeltStationFact>
                {
                    new SmeltStationFact { Key = mainFurnaceKey, InTop6 = true, HasView = false, Load = new SmeltLoad { Key = mainFurnaceKey, Output = "CopperBar", Expected = 3 } },
                    new SmeltStationFact { Key = mainFurnaceNoLoadKey, InTop6 = true, HasView = false, Load = null },
                    new SmeltStationFact { Key = droppedFurnaceKey, InTop6 = true, HasView = false, Load = null },
                },
            },
            Places = new PlacesFacts
            {
                MeX = -80f, MeZ = 30f, BaseX = -80, BaseY = 30, BaseText = "(-80,30)", StandMain = true,
                Pots = new List<PlacePotFact> { new PlacePotFact { Id = "CookingPot", X = -77, Y = 31, InMain = true, SeenUnix = 990 } },
                Stations = new List<PlaceStationFact>
                {
                    new PlaceStationFact { Id = "Furnace", X = -80, Y = 30, InMain = true, SeenUnix = 990 },
                    new PlaceStationFact { Id = "Furnace", X = -60, Y = 1, InMain = false, SeenUnix = 990 },
                },
                ChestLines = new List<PlaceLine>
                {
                    new PlaceLine { Group = "other", Sub = "chest", Key = mainChestKey, IsChestArea = false, Dist = 2f, Text = mainChestKey + " 공용 상자, 2칸, 기지 안" },
                    new PlaceLine { Group = "other", Sub = "chest", Key = mainChestKey, IsChestArea = true, Dist = 2f, Text = mainChestKey + " 구역 대표" },
                },
            },
            VisiblePlayers = new List<VisiblePlayerFact>
            {
                new VisiblePlayerFact { Name = "Gemini", IsAi = true, Distance = 3, Direction = Compass.East, Health = 10, MaxHealth = 10, Doing = new MateDoing { Walking = true, WalkTo = Compass.North } },
                new VisiblePlayerFact { Name = "Grok", IsAi = true, Distance = 5, Direction = Compass.West, Health = 10, MaxHealth = 10, Doing = new MateDoing { Swing = true } },
            },
        };

        // Render succeeds: Core drives mutual exclusion across smelt_stations, base/chests, places, visible_players.
        var okTeam = AIReportStock.RenderTeam(stock, AIReportStock.Esc, out Exception okErr);
        string smeltOk = AIReportWorld.SmeltStationsJson(world, okTeam, AIReportStock.Esc);
        string chestsOk = AIReportStock.BaseAndChestsFields(stock, AIReportStock.Esc, okTeam);
        string placesOk = AIReportWorld.PlacesFields(world, okTeam, slim: false, AIReportStock.Esc);
        string vpOk = AIReportWorld.VisiblePlayersField(world, okTeam, AIReportStock.Esc);
        // Even if ShownIds explicitly carried a pot key, PlacesFields never excludes Sub="pot".
        var teamWithPotKey = new TeamRenderResult(okTeam.Json, new HashSet<string>(okTeam.ShownIds) { potKey }, okTeam.MemberNames, succeeded: true);
        string placesWithPotKey = AIReportWorld.PlacesFields(world, teamWithPotKey, slim: false, AIReportStock.Esc);

        Program.Check(okErr == null && okTeam.Succeeded && !string.IsNullOrEmpty(okTeam.Json) && !okTeam.IncludeTeamShownChests
            && okTeam.ShownIds.Contains(mainFurnaceKey) && !okTeam.ShownIds.Contains(droppedFurnaceKey)
            && okTeam.MemberNames.Contains("Gemini") && !okTeam.MemberNames.Contains("Grok")
            && smeltOk.Contains(AIShareBoard.SmeltLoadOnly(mainFurnaceKey, "CopperBar", 3))
            && !smeltOk.Contains(mainFurnaceNoLoadKey)
            && smeltOk.Contains(droppedFurnaceKey + ": 기억한 시설")
            && chestsOk.Contains("area:outside") && !chestsOk.Contains("area:all")
            && !placesOk.Contains(mainFurnaceKey) && placesOk.Contains(droppedFurnaceKey)
            && !placesOk.Contains(mainChestKey + " 공용 상자") && placesOk.Contains(mainChestKey + " 구역 대표")
            && placesOk.Contains(potKey) && placesWithPotKey.Contains(potKey)
            && vpOk.Contains("\"name\":\"Gemini\"") && !vpOk.Contains("북쪽으로 걷는 중")
            && vpOk.Contains("\"name\":\"Grok\"") && vpOk.Contains("무기·도구를 휘두르는 중"),
            "9b-A23 T8-1. Core RenderTeam success excludes only ShownIds and non-omitted MemberNames; dropped outpost stays outside; pot & chest-area never excluded; shown furnace keeps SmeltLoadOnly only with Load");

        // Render failure: throwing esc causes Core RenderTeam to return TeamRenderResult.None -> all 4 downstream sections recover outside-team paths,
        // while Gather's ShareReportHistory (ShownByKind) and stock.outside_lines stay completely unchanged.
        var failTeam = AIReportStock.RenderTeam(stock, _ => throw new InvalidOperationException("simulated render error"), out Exception failErr);
        string smeltFail = AIReportWorld.SmeltStationsJson(world, failTeam, AIReportStock.Esc);
        string chestsFail = AIReportStock.BaseAndChestsFields(stock, AIReportStock.Esc, failTeam);
        string placesFail = AIReportWorld.PlacesFields(world, failTeam, slim: false, AIReportStock.Esc);
        string vpFail = AIReportWorld.VisiblePlayersField(world, failTeam, AIReportStock.Esc);
        string stockBridgeAfterFail = AIReportStock.BridgeJson(stock);

        var stockNoArea = new ReportStockFacts { AsOfUnix = 1000, Team = fitted, Chests = stock.Chests, OutsideLines = stock.OutsideLines };
        string nonAreaOk = AIReportStock.BaseAndChestsFields(stockNoArea, AIReportStock.Esc, okTeam);
        string nonAreaFail = AIReportStock.BaseAndChestsFields(stockNoArea, AIReportStock.Esc, failTeam);

        Program.Check(failErr != null && !failTeam.Succeeded && failTeam.Json == null && failTeam.ShownIds == null && failTeam.MemberNames == null && failTeam.IncludeTeamShownChests
            && smeltFail.Contains(mainFurnaceKey + ": 기억한 시설") && smeltFail.Contains(mainFurnaceNoLoadKey + ": 기억한 시설") && smeltFail.Contains(droppedFurnaceKey + ": 기억한 시설")
            && chestsFail.Contains("area:all") && !chestsFail.Contains("area:outside")
            && !nonAreaOk.Contains("InventoryChest (-78,31)") && nonAreaFail.Contains("InventoryChest (-78,31)")
            && placesFail.Contains(mainFurnaceKey) && placesFail.Contains(mainChestKey + " 공용 상자")
            && vpFail.Contains("북쪽으로 걷는 중") && vpFail.Contains("무기·도구를 휘두르는 중")
            && stockBridgeAfterFail == stockBridgeBefore,
            "9b-A23 T8-2. Core RenderTeam failure recovers smelt_stations, chests (list & area), places, and visible_players while keeping stock.outside_lines immutable");

        // Gather-absent team: Team == null returns TeamRenderResult.None with no error and no ShareReportHistory entry.
        var noTeamStock = new ReportStockFacts { AsOfUnix = 1000, Team = null };
        var noTeam = AIReportStock.RenderTeam(noTeamStock, AIReportStock.Esc, out Exception noTeamErr);
        Program.Check(noTeamErr == null && !noTeam.Succeeded && noTeam.Json == null && history.ShownFor("llm:Claude#12", "Furnace") == null,
            "9b-A23 T8-3. Absent team returns TeamRenderResult.None without error and creates no ShareReportHistory entry");

        // Answer station-intent filter: same answer uses Gather's ShownByKind (which retains budget-dropped Furnace@-60,1) identically after success and after render failure.
        // Adding one brand-new Furnace at (-53,1) in the outpost removes 1 of 2 placed Furnaces; existing budget-dropped Furnace@-60,1 is NOT double-counted as new!
        board.PutStation(Fur(-53, 1));
        SiInput MakeSiInput() => new SiInput
        {
            Me = "Claude",
            Source = "llm:Claude#11",
            NowMs = 2000,
            StationKind = item => item == "Furnace" ? "Furnace" : null,
            PlaceBase = st => st != null && st.Where == "tile:-60,0" ? new SiBase { Id = "tile:-60,0", Label = "전초기지 tile:-60,0" } : new SiBase { Id = "base", Label = "" },
            Main = new SiBase { Id = "base", Label = "" },
            Shown = kind => history.ShownFor("llm:Claude#11", kind),
            NowOfKind = kind => board.StationsOfKind(kind),
            BaseIdAt = (x, y) => { int idx = AIShareBases.IndexAt(bases, x, y); return idx >= 0 ? bases[idx].Id : null; },
            Board = new StationPlanBoard(),
            Held = _ => false,
        };
        var ans1 = new List<PlanStep> { new PlanStep("place", "Furnace", 2, "tile:-60,0"), new PlanStep("place", "Furnace", 1, "base") };
        var ans2 = new List<PlanStep> { new PlanStep("place", "Furnace", 2, "tile:-60,0"), new PlanStep("place", "Furnace", 1, "base") };
        var resAfterOk = StationIntentRules.Filter(ans1, MakeSiInput());
        var resAfterFail = StationIntentRules.Filter(ans2, MakeSiInput());
        Program.Check(ans1.Count == 2 && ans1[0].Count == 1 && ans1[1].Count == 1
            && resAfterOk.Hits.Count == 1 && resAfterOk.Hits[0].N == 1
            && ans2.Count == ans1.Count
            && ans2[0].Count == ans1[0].Count
            && ans2[1].Count == ans1[1].Count
            && resAfterFail.Hits.Count == resAfterOk.Hits.Count && resAfterFail.Hits[0].N == resAfterOk.Hits[0].N,
            "9b-A23 T8-4. Same answer StationIntentRules.Filter uses preserved ShownByKind identically after team render success or failure (budget-dropped outpost Furnace@-60,1 kept in ShownByKind, only newly added Furnace@-53,1 reduces count 2->1)");
    }
}
