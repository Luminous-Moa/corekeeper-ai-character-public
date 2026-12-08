// ReportWorldTests — unit and wiring tests for Core/AIReportWorld, AISmeltRules output-block/cap fixes,
// cook pair/pot evaluation, CanDoField, FoodFields, SmeltStationsJson, places/experience/world/farm renderers, and body.world_facts v3.
using System;
using System.Collections.Generic;
using System.IO;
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
                Visible = new List<VisibleFoodSourceFact> { new VisibleFoodSourceFact { How = "땅에 난 Mushroom — 부수면 Mushroom가 떨어짐(배고픔 +10)", X = 4.2f, Z = -7.6f, Dist = 5.4f } },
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
            && sources.Contains("(4,-8) 5칸, 떨어진 GlowTulip x2 3칸(+8). 부숴 본 것 중 음식이 나온 것: HeartBerryPlant → HeartBerry"),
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
        var mixedFact = AIReportWorld.MakeStationFact(mixedOff.Key, "Furnace", 3, 0, mixedOff, tin, null, 1000, true);
        Program.Check(mixedOut == 3 && !mixedText.Contains("추정)") && mixedText.Contains("출력이 막혀 멈춤")
            && mixedFact.OutNow == 3 && mixedFact.OutItem == "CopperBar" && mixedFact.Pending == 4 && mixedFact.PendingItem == "TinBar" && mixedFact.Stalled && !mixedFact.DoneEst && mixedFact.LeftSeconds == -1,
            "RW6-4 output-blocked mixed-item out-of-view station produces zero phantom stock and matches StateText");

        // OutputCap (9999) reached out of view: 9998 + 5 -> out_now=9999, pending=4, stalled=true
        var capOff = new SmeltView { Key = "station:Furnace@4,0", Station = "Furnace", InputItem = "CopperOre", InputN = 25, OutputItem = "CopperBar", OutputN = 9998, TimerLeft = 4f, Visible = false, SeenUnix = 900 };
        int capOut = AISmeltRules.OutputNow(capOff, bar, 1000);
        string capText = AISmeltRules.StateText(capOff, bar, null, 1000);
        var capFact = AIReportWorld.MakeStationFact(capOff.Key, "Furnace", 4, 0, capOff, bar, null, 1000, true);
        Program.Check(capOut == 9999 && capText.Contains("출력 CopperBar 9999개") && capText.Contains("출력 한도 9999")
            && capFact.OutNow == 9999 && capFact.Pending == 4 && capFact.PendingItem == "CopperBar" && capFact.Stalled && !capFact.DoneEst && capFact.LeftSeconds == -1,
            "RW6-5 out-of-view OutputCap clamp (9998 + 5 -> out_now 9999, pending 4, stalled true)");

        // Out-of-view partial completion: no double deduction of Pending
        var partOff = new SmeltView { Key = "station:Furnace@5,0", Station = "Furnace", InputItem = "CopperOre", InputN = 25, OutputItem = "CopperBar", OutputN = 1, TimerLeft = 4f, Visible = false, SeenUnix = 990 };
        var partFact = AIReportWorld.MakeStationFact(partOff.Key, "Furnace", 5, 0, partOff, bar, null, 1000, true);
        Program.Check(partFact.OutNow == 3 && partFact.Pending == 3 && partFact.LeftSeconds == 10 && !partFact.DoneEst && !partFact.Stalled,
            $"RW6-6 out-of-view progress deducts finished pieces once (out={partFact.OutNow}, pending={partFact.Pending}, left={partFact.LeftSeconds})");

        // 0 < left < 0.5 vs left <= 0 vs visible timer hidden vs idle
        var subHalf = new SmeltView { Key = "station:Furnace@6,0", Station = "Furnace", InputItem = "CopperOre", InputN = 5, OutputItem = "", OutputN = 0, TimerLeft = 0.3f, Visible = true, SeenUnix = 1000 };
        var subFact = AIReportWorld.MakeStationFact(subHalf.Key, "Furnace", 6, 0, subHalf, bar, null, 1000, true);
        var doneOff = new SmeltView { Key = "station:Furnace@7,0", Station = "Furnace", InputItem = "CopperOre", InputN = 10, OutputItem = "", OutputN = 0, TimerLeft = 4f, Visible = false, SeenUnix = 900 };
        var doneFact = AIReportWorld.MakeStationFact(doneOff.Key, "Furnace", 7, 0, doneOff, bar, null, 1000, true);
        var hiddenVis = new SmeltView { Key = "station:Furnace@8,0", Station = "Furnace", InputItem = "CopperOre", InputN = 10, OutputItem = "", OutputN = 0, TimerLeft = -1f, Visible = true, SeenUnix = 1000 };
        var hiddenFact = AIReportWorld.MakeStationFact(hiddenVis.Key, "Furnace", 8, 0, hiddenVis, bar, null, 1000, true);
        var idleVis = new SmeltView { Key = "station:Furnace@9,0", Station = "Furnace", InputItem = "", InputN = 0, OutputItem = "CopperBar", OutputN = 2, TimerLeft = -1f, Visible = true, SeenUnix = 1000 };
        var idleFact = AIReportWorld.MakeStationFact(idleVis.Key, "Furnace", 9, 0, idleVis, bar, null, 1000, true);
        Program.Check(!subFact.DoneEst && subFact.LeftSeconds == 0 && !subFact.Stalled
            && doneFact.DoneEst && doneFact.LeftSeconds == 0 && doneFact.Pending == 0 && doneFact.OutNow == 2 && doneFact.OutItem == "CopperBar"
            && hiddenFact.Stalled && !hiddenFact.DoneEst && hiddenFact.LeftSeconds == -1 && hiddenFact.Pending == 2
            && !idleFact.Stalled && !idleFact.DoneEst && idleFact.LeftSeconds == -1 && idleFact.Pending == 0 && idleFact.OutNow == 2,
            "RW6-7 station 5-branch parity: 0<left<0.5, done_est, visible timer hidden, and idle");

        // SmeltStationsJson: local teamShown suppresses full text to SmeltLoadOnly; null teamShown (TeamJson exception) restores full text;
        // 7th+ observed station excluded from report text but included in BridgeJson; FromLoadOnly vice versa.
        var load3 = new SmeltLoad { Key = "station:Furnace@3,0", Output = "CopperBar", Input = "CopperOre", Expected = 4, PutUnix = 950 };
        var stTop = AIReportWorld.MakeStationFact("station:Furnace@3,0", "Furnace", 3, 0, idleVis, bar, load3, 1000, true);
        stTop.View = new SmeltView { Key = "station:Furnace@3,0", Station = "Furnace", InputItem = "CopperOre", InputN = 10, OutputItem = "CopperBar", OutputN = 1, TimerLeft = 3f, Visible = true, SeenUnix = 1000 };
        stTop = AIReportWorld.MakeStationFact("station:Furnace@3,0", "Furnace", 3, 0, stTop.View, bar, load3, 1000, true);
        var st7th = AIReportWorld.MakeStationFact("station:Furnace@70,0", "Furnace", 70, 0,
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
            new CookInViewPotFact { X = 1, Y = 2, OutN = 2, Empty = true, UseKind = PotUseKind.Use, OutputMine = false, Line = "CookingPot (1,2)" },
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
            SmeltEvents = new SmeltEventFacts { AlertText = "alert", OverlapText = "", DeferredText = "def" },
            Smelt = new SmeltStateFacts
            {
                CanDo = new List<SmeltCanDoStationFact>
                {
                    new SmeltCanDoStationFact
                    {
                        Key = "station:Furnace@3,0",
                        Rows = new List<SmeltCanDoRowFact>
                        {
                            new SmeltCanDoRowFact { Output = "CopperBar", Recipe = bar, Bag = 10, Chests = 5, ChestWord = AIStockScope.NearSmeltLabel, InputRoom = 9999, LeftNow = 8f, Unseen = "" },
                        },
                    },
                },
                Stations = new List<SmeltStationFact>
                {
                    AIReportWorld.MakeStationFact("station:Furnace@3,0", "Furnace", 3, 0,
                        new SmeltView { Key = "station:Furnace@3,0", Station = "Furnace", InputItem = "CopperOre", InputN = 25, OutputItem = "CopperBar", OutputN = 1, TimerLeft = 3f, Visible = true, SeenUnix = 1000 },
                        bar, null, 1000, true),
                },
            },
            Cook = new CookFacts { HasOutput = true, CanCook = true, Ingredients = new List<(string, int)> { ("HeartBerry", 4) }, BestText = "HeartBerry+HeartBerry", BestWhy = "좋음" },
            Food = new FoodFacts { Hunger = 68 },
            CanDo = new CanDoCoreFacts
            {
                Gather = new List<string> { "Wood", "HeartBerry" },
                CraftGroups = new List<CanDoCraftGroupFact> { new CanDoCraftGroupFact { Where = "손", Items = new List<string> { "Torch: Wood 1(가방 5)" } } },
                CraftMore = 0,
                Place = new List<CanDoPlaceFact> { new CanDoPlaceFact { Item = "Torch", Count = 2 } },
                PlaceMore = 0,
                StationsInView = new List<string> { "station:Furnace@3,0" },
                CanStore = true,
                CanHome = false,
                CanCook = true,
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
                        Rows = new List<SmeltCanDoRowFact> { new SmeltCanDoRowFact { Output = "Glass", UnsupportedWhy = "태그 레시피" } },
                    },
                },
                Stations = new List<SmeltStationFact>
                {
                    AIReportWorld.MakeStationFact("station:Furnace@3,0", "Furnace", 3, 0, null, null,
                        new SmeltLoad { Key = "station:Furnace@3,0", Output = "CopperBar", Expected = 4 }, 1000, true),
                },
            },
            Cook = new CookFacts
            {
                MemPots = new List<CookMemPotFact> { new CookMemPotFact { X = 2, Y = -3, AgoText = "5분 전", Last = "출력 CookedSoup 1", Avoid = "" } },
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
        Program.Check(unJson == "{\"station:Furnace@3,0\":[\"Glass: smelt 지원 안 함 — 태그 레시피\"]}"
            && unseenJson == "[\"station:Furnace@3,0: 기억한 시설, 칸 상태는 본 적 없음(가서 확인), 내가 넣은 기록 CopperBar 4개분\"]"
            && ckEl.GetProperty("pots").GetString() == "(2,-3) 화면 밖, 5분 전에 봄: 출력 CookedSoup 1"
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
                new PlacePotFact { Id = "CookingPot", X = -8, Y = 0, InMain = true, Avoid = "", SeenUnix = now - 30 },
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
            FindAlert = "호박 애벌레 바위 o:5606 tile:-45,23, 코어에서 북서쪽 51칸 — 처음 봄",
            BaseBoundary = "기지 둘레 벽 4칸 남음",
            HostDistance = 14,
            AvoidZones = new List<AvoidZone>
            {
                new AvoidZone { At = "tile:10,20", X = 10, Y = 20, R = 8, Why = "보스 구역", SetUnix = now - 45 },
                new AvoidZone { At = "tile:30,40", X = 30, Y = 40, R = 5, Why = "미래시각", SetUnix = now + 5 },
            },
            Places = places,
            Memory = new MemoryFacts { Seen = 120, Visited = 45, Ores = 30, Stations = 7, CopperOres = 19, TinOres = 11 },
            VisiblePlayers = new List<VisiblePlayerFact>
            {
                new VisiblePlayerFact { Name = "Host", IsAi = false, Distance = 14, Direction = "동", Health = 100, MaxHealth = 100, Doing = "걷는 중" },
                new VisiblePlayerFact { Name = "ChatGPT", IsAi = true, Distance = 6, Direction = "북", Health = 80, MaxHealth = 100, Doing = "광석 캐기" },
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
            fr.GetProperty("find_alert").GetString() == w.FindAlert
            && fr.GetProperty("base_boundary").GetString() == "기지 둘레 벽 4칸 남음"
            && fr.GetProperty("avoid")[0].GetProperty("set_ago_s").GetInt64() == 45
            && fr.GetProperty("avoid")[1].GetProperty("set_ago_s").GetInt64() == 0
            && fr.GetProperty("memory").GetString() == "본 구역 120칸(4x4), 서 본 구역 45칸, 기억한 광석 30곳, 기억한 제작대 7곳, 기억한 구리 19곳, 주석 11곳"
            && AIReportWorld.MemorySummaryText(120, 45, 30, 7) == "본 구역 120칸(4x4), 서 본 구역 45칸, 기억한 광석 30곳, 기억한 제작대 7곳"
            && fr.GetProperty("host").GetProperty("in_world").GetBoolean()
            && fr.GetProperty("host").GetProperty("distance").GetInt32() == 14
            && fr.GetProperty("visible_players")[0].GetProperty("doing").GetString() == "걷는 중"
            && !fr.GetProperty("visible_players")[1].TryGetProperty("doing", out _)
            && vpNoTeamDoc.RootElement.GetProperty("visible_players")[1].GetProperty("doing").GetString() == "광석 캐기"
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
        string planner = Src("AIPlanner.cs");
        string bas = Src("AIBase.cs");
        string smelt = Src("AISmelt.cs");
        string mem = Src("AIMemory.cs");
        string wfacts = Src("AIReportWorld.Facts.cs");
        string cookFacts = Src("AICook.Facts.cs");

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
            && report.Contains("AIReportWorld.SmeltStationsJson(f.World, teamShown, Esc)")
            && !report.Contains("AIBase.CanStore(") && !report.Contains("AIBase.BaseDist(") && !report.Contains("AICook.ReportFields(") && !report.Contains("AISmelt.StationsJson(")
            && planner.Contains("\\\"world_facts\\\":{AIReportWorld.BridgeJson(built.World, AIPlanReport.EscOf)}"),
            "RW6-17 Render direct calls and C16 removed; SmeltStationsJson receives local teamShown; AIPlanner sends world_facts");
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
            && mem.Contains("AIReportWorld.MemorySummaryText(_seen.Count, _visited.Count, _ores.Count, _stations.Count)")
            && wfacts.Contains("f.KnownPots") && wfacts.Contains("f.MemoryStations") && wfacts.Contains("f.WorldBases") && wfacts.Contains("f.StandingBase")
            && !wfacts.Contains("f.Stations")
            && report.Contains("AIReportWorld.PlacesFields(f.World, teamShown, slim, Esc)")
            && report.Contains("AIReportWorld.VisiblePlayersField(f.World, teamNames, Esc)")
            && report.Contains("teamJson = null; teamShown = null; teamNames = null;"),
            "RW6-22 Places/Experience/Avoid/Memory wiring removes ReportFields/ReportPart/AvoidReportJson, reuses Gather collections without F.Stations, shares MemorySummaryText, and preserves TeamJson exception restore");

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
            && !basePlanFarm.Contains("FarmReportPart(") && basePlanFarm.Contains("public static string FarmReportText(List<string> notes)")
            && gather.Contains("F.FarmPlanText = AIBasePlan.FarmReportText(F.FarmFixNotes);")
            && gather.Contains("F.FarmWaterKnown = AIFarm.KnownWaterCount;")
            && report.Contains("AIReportWorld.FarmField(f.World, Esc)")
            && !report.Contains("AIFarm.ReportFields(") && !report.Contains("AIBasePlan.FarmReportPart("),
            "RW6-27 WorldFactsGather populates all FarmFacts fields from pre-captured ReportFacts without s.seedsChest or game calls, and Render delegates to AIReportWorld.FarmField");
    }
}
