// ReportWorldTests — unit and wiring tests for Core/AIReportWorld, AISmeltRules output-block/cap fixes,
// cook pair/pot evaluation, CanDoField, FoodFields, SmeltStationsJson, places/experience/world/farm renderers, and body.world_facts v3.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp.Syntax;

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
        MemoryOreCounts();
        ExperienceFactsAndRender();
        FarmFieldRender();
        Wiring();
        PeerBaseLiveBridgeAndWiring();
        Stage9bLifeValues();
        Stage9bA23TeamExclusionT8();
        Stage9bB2BaseFurnaceV4AndN11Prime();
        Stage9bB3BaseFurnaceSingleReadConsistency();
        Stage9bB4SmeltUsableAndShareAlignment();
        CookComboFactsAndOrdering();
        PromptOptCanDoAndEquipChecks();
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
        bool IsValid(string a, string b)
            => (a == "BadA" && b == "BadB")
            || (a == "Tie1" && b == "Tie1")
            || (a == "Tie2" && b == "Tie2")
            || (a == "Berry" && b == "Mushroom")
            || (a == "Mushroom" && b == "Mushroom");

        // Case 1: empty main slots
        AIReportWorld.SelectCookPairs(new List<(string, int)>(), IsValid, out bool m1);
        // Case 2: single item with count 1 cannot pair with itself
        AIReportWorld.SelectCookPairs(new List<(string, int)> { ("Mushroom", 1) }, IsValid, out bool m2);
        // Case 3: same ingredient split across two main slots (1 + 1)
        AIReportWorld.SelectCookPairs(new List<(string, int)> { ("Mushroom", 1), ("Mushroom", 1) }, IsValid, out bool m3);
        // Case 4: valid pair in main slots even if raw hunger is higher
        AIReportWorld.SelectCookPairs(new List<(string, int)> { ("BadA", 1), ("BadB", 1) }, IsValid, out bool m4);
        // Case 5: single slot with count >= 2 forms a pair
        AIReportWorld.SelectCookPairs(new List<(string, int)> { ("Tie1", 2) }, IsValid, out bool m5);

        Program.Check(!m1 && !m2 && m3 && m4 && m5,
            "RW6-9 SelectCookPairs covers all 5 main-slot cases (empty, single count=1, split 1+1, valid non-better pair, single count>=2)");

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
            Cook = new CookFacts { HasOutput = true, CanCook = true, Ingredients = new List<(string, int)> { ("HeartBerry", 4) } },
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
            && smeltRow == "CopperBar: CopperOre 5→1(4초) · 가방 10·" + AIStockScope.NearSmeltLabel + " 5 → 최대 3(한도 9999), 완료 약 20초"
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
            && !ckEl.TryGetProperty("best", out _),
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
        var filteredRec = new List<ExpRecentFact>
        {
            new ExpRecentFact { Index = 0, WireKind = "smelt", Item = "CopperBar", Count = 4, AgoSeconds = 0, Done = true },
        };
        using var filteredDoc = JsonDocument.Parse(AIReportWorld.BridgeJson(w, s => s, filteredRec));
        var filteredArr = filteredDoc.RootElement.GetProperty("experience").GetProperty("recent");
        var st0 = br.GetProperty("smelt").GetProperty("stations")[0];
        var expRec = br.GetProperty("experience").GetProperty("recent");
        string bjNoFarm = AIReportWorld.BridgeJson(new ReportWorldFacts { Farm = null, Experience = null }, s => s);
        using var noFarmDoc = JsonDocument.Parse(bjNoFarm);
        string bjIdleFarm = AIReportWorld.BridgeJson(new ReportWorldFacts { Farm = new FarmFacts { Empty = 0, EmptyAll = 5, Seeds = new List<(string, int)> { ("HeartBerrySeed", 3) } } }, s => s);
        using var idleFarmDoc = JsonDocument.Parse(bjIdleFarm);
        Program.Check(AIReportWorld.SideV == 5 && br.GetProperty("v").GetInt32() == 5
            && filteredArr.GetArrayLength() == 1 && filteredArr[0].GetProperty("i").GetInt32() == 0 && filteredArr[0].GetProperty("item").GetString() == "CopperBar"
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
            && noFarmDoc.RootElement.GetProperty("v").GetInt32() == 5
            && !noFarmDoc.RootElement.GetProperty("farm").GetProperty("has_work").GetBoolean()
            && noFarmDoc.RootElement.GetProperty("experience").GetProperty("recent").GetArrayLength() == 0
            && !idleFarmDoc.RootElement.GetProperty("farm").GetProperty("has_work").GetBoolean()
            && AIReportWorld.BridgeJson(null, s => s) == "{\"v\":0}",
            "RW6-13 BridgeJson v5 serializes smelt/cook/food/farm.has_work/experience.recent (including filtered override) and null -> {\"v\":0}");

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

    static void MemoryOreCounts()
    {
        var capture = RoslynScene.Method("AIMemory.cs", "AIMemory", "CaptureReportCounts");
        var scene = RoslynScene.Compile("MemoryOreScene", @"
using System;
using System.Collections.Generic;
public static class MemoryOreScene
{
    enum ObjectID { None, TinOre, IronOre, CopperOre }
    static class AITravel { public const int ObservedCount = 120; public static byte MapWhy(int p) => p == 99 ? AIMapWhy.ImmuneWall : AIMapWhy.Wall; }
    static void Ensure() { }
    static bool IsOreSharedGone(int p, (ObjectID ore, int tile) o) => false;
    static readonly List<int> _stations = new List<int> { 1 };
    static readonly Dictionary<int, (ObjectID ore, int tile)> _ores = new Dictionary<int, (ObjectID, int)>();
    public static MemoryFacts Run()
    {
        foreach (var id in new[] { ObjectID.TinOre, ObjectID.None, ObjectID.IronOre, ObjectID.CopperOre,
            ObjectID.None, ObjectID.CopperOre, ObjectID.None })
            _ores.Add(_ores.Count, (id, _ores.Count));
        _ores.Add(99, (ObjectID.IronOre, 99));
        return CaptureReportCounts();
    }
" + capture + "}");
        var facts = (MemoryFacts)scene.GetType("MemoryOreScene").GetMethod("Run").Invoke(null, null);
        Program.Check(facts.Ores == facts.OreCounts.Sum(x => x.Count)
            && AIReportWorld.MemoryText(facts) == "본 땅 120칸, 기억한 광석 7곳(CopperOre 2곳, IronOre 1곳, TinOre 1곳, 기타 3곳), 기억한 제작대 1곳",
            "RW6-20 capture orders by count then ordinal ID and retains unknown ore last");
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
            Memory = new MemoryFacts { Seen = 120, Ores = 36, Stations = 7, OreCounts = { ("CopperOre", 19), ("TinOre", 11), ("IronOre", 4), ("SolariteOre", 2) } },
            VisiblePlayers = new List<VisiblePlayerFact>
            {
                new VisiblePlayerFact { Name = "Host", IsAi = false, Distance = 14, Direction = Compass.East, Health = 100, MaxHealth = 100, Doing = new MateDoing { Walking = true, WalkTo = Compass.East } },
                new VisiblePlayerFact { Name = "ChatGPT", IsAi = true, Distance = 6, Direction = Compass.North, Health = 80, MaxHealth = 100, Doing = new MateDoing { Swing = true } },
            },
        };

        var memory = new MemoryFacts { Ores = 8, OreCounts = { ("TinOre", 2), ("IronOre", 2), ("", 4), ("Ignored", 0) } };
        var originalCounts = memory.OreCounts.ToArray();
        Program.Check(AIReportWorld.MemoryText(memory) == "본 땅 0칸, 기억한 광석 8곳(TinOre 2곳, IronOre 2곳, 기타 4곳), 기억한 제작대 0곳"
            && memory.OreCounts.SequenceEqual(originalCounts)
            && AIReportWorld.MemoryText(null) == AIReportWorld.MemorySummaryText(0, 0, 0)
            && AIReportWorld.MemoryText(new MemoryFacts { OreCounts = { ("Ignored", 0) } }) == AIReportWorld.MemorySummaryText(0, 0, 0),
            "RW6-20 memory preserves supplied order, ignores empty counts and labels unknown ores");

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
            && fr.GetProperty("memory").GetString() == "본 땅 120칸, 기억한 광석 36곳(CopperOre 19곳, TinOre 11곳, IronOre 4곳, SolariteOre 2곳), 기억한 제작대 7곳"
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
            root.GetProperty("now").GetString() == "캐는 도구 CopperMiningPick(레벨 2), 무기 WoodSword(레벨 1), 방어구 레벨 1, 최대 체력 120, 지역 Dirt"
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
                && sr.GetProperty("now").GetString() == "캐는 도구 CopperPick(레벨 2), 무기 CopperSword(레벨 2), 방어구 레벨 1, 최대 체력 140, 지역 Clay"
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

        // 5) last_seen is added at the end of the farm object, the rest unchanged
        noPlan.Farm.LastSeen = new FarmLastSeen { Plots = 9, AgoSeconds = 210, Empty = 1, Growing = 5, Dry = 2, Ripe = 1, Due = 2, NextRipeSeconds = 45 };
        Program.Check(AIReportWorld.FarmField(noPlan, s => s) == noPlanJson.Substring(0, noPlanJson.Length - 1)
                + ",\"last_seen\":{\"plots\":9,\"ago_s\":210,\"empty\":1,\"growing\":5,\"dry\":2,\"ripe\":1,\"due\":2,\"next_ripe_s\":45}}",
            "RW6-26b FarmField adds last_seen at the end of the farm object when plots out of view were seen");
    }

    static void Wiring()
    {
        string gather = Src("AIReportGather.cs");
        string report = Src("AIPlanReport.cs");
        string fourZone = Src("Core/AIReportFourZone.cs");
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
        string capture = gather.Split("CaptureNoPathsAt(float3 pos, float nowT)")[1].Split("private static")[0];
        Program.Check(gather.Contains("F.NoPathLive = CaptureNoPaths(F);")
            && capture.Contains("NowFor((tile.x, tile.y), AITravel.LoadedRoom(tile), nowT)")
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
            && fourZone.Contains("AIReportWorld.SmeltStationsJson(input.World, team, esc)")
            && !report.Contains("AIBase.CanStore(") && !report.Contains("AIBase.BaseDist(") && !report.Contains("AICook.ReportFields(") && !report.Contains("AISmelt.StationsJson(")
            && planner.Contains("AIReportWorld.BridgeJson(built.World, AIPlanReport.EscOf, built.Exposure?.FilteredExpRecentFacts)")
            && planner.Contains("\\\"world_facts\\\":{worldFactsJson}"),
            "RW6-17 Render direct calls and C16 removed; SmeltStationsJson receives Core TeamRenderResult in 4-zone render; AIPlanner sends world_facts");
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
            && mem.Contains("AIReportWorld.MemorySummaryText(AITravel.ObservedCount, CountOres(ObjectID.None), _stations.Count)")
            && wfacts.Contains("f.KnownPots") && wfacts.Contains("f.SharedStations") && wfacts.Contains("f.WorldBases") && wfacts.Contains("f.StandingBase")
            && !wfacts.Contains("f.Stations")
            && fourZone.Contains("AIReportStock.RenderTeam(input.Stock, esc, out Exception teamError)")
            && fourZone.Contains("AIReportWorld.PlacesFields(input.World, team, input.Slim, esc, omitEmptyMore: true)")
            && fourZone.Contains("AIReportWorld.VisiblePlayersField(input.World, team, esc)")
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
            && wfgBody.Contains("LastSeen = f.FarmLastSeen")
            && gather.Contains("F.FarmLastSeen = AIFarmPlotBook.LastSeen(F.Farm, F.NowT);")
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
            && gather.Contains("F.FarmPlanText = AIBasePlan.FarmReportText(server);")
            && gather.Contains("F.FarmWaterKnown = AIFarm.KnownWaterCount;")
            && fourZone.Contains("AIReportWorld.FarmField(input.World, esc)")
            && !report.Contains("AIFarm.ReportFields(") && !report.Contains("AIBasePlan.FarmReportPart("),
            "RW6-27 WorldFactsGather populates all FarmFacts fields from pre-captured ReportFacts without s.seedsChest or game calls, and Render delegates to AIReportWorld.FarmField");
    }

    static void PeerBaseLiveBridgeAndWiring()
    {
        // 1) BridgeJson v3 omits peer_base_live when null, empty, or containing only empty peers
        var baseFacts = new ReportWorldFacts { NoPathLive = new List<(int, int, int)>() };
        string baseline = AIReportWorld.BridgeJson(baseFacts, s => s);
        baseFacts.PeerBaseLive = new PeerBaseLivePayload { ActiveBase = 0 };
        string emptyPeersJson = AIReportWorld.BridgeJson(baseFacts, s => s);
        baseFacts.PeerBaseLive.Peers["claude"] = new PeerBaseLive();
        string emptyEntryJson = AIReportWorld.BridgeJson(baseFacts, s => s);
        Program.Check(baseline == emptyPeersJson && baseline == emptyEntryJson && !baseline.Contains("\"peer_base_live\""),
            "RW7-1 BridgeJson omits peer_base_live when null, empty, or all peer entries are empty");

        // 2) Multi-peer serialization: Ordinal key sort, active_base, 4-tuple farm_gm (no groundId), 3-tuple farm_ns, empty sub-arrays omitted, escaping applied
        var payload = new PeerBaseLivePayload { ActiveBase = 1 };
        var gpt = new PeerBaseLive();
        gpt.NoPath.Add((51, 12, -3));
        var claude = new PeerBaseLive();
        claude.NoPath.Add((42, 16, -1));
        claude.FarmGm.Add((15, -6, "HeartBerry\"Seed", 0, 7));
        claude.FarmNs.Add((14, -5, 1));
        payload.Peers["gpt"] = gpt;
        payload.Peers["claude"] = claude;
        baseFacts.PeerBaseLive = payload;
        string fullJson = AIReportWorld.BridgeJson(baseFacts, s => s.Replace("\\", "\\\\").Replace("\"", "\\\""));
        int claudeIdx = fullJson.IndexOf("\"claude\":", StringComparison.Ordinal);
        int gptIdx = fullJson.IndexOf("\"gpt\":", StringComparison.Ordinal);
        using (var doc = JsonDocument.Parse(fullJson))
        {
            var pbl = doc.RootElement.GetProperty("peer_base_live");
            var peers = pbl.GetProperty("peers");
            var jc = peers.GetProperty("claude");
            var jg = peers.GetProperty("gpt");
            var gm0 = jc.GetProperty("farm_gm")[0];
            var ns0 = jc.GetProperty("farm_ns")[0];
            Program.Check(claudeIdx > 0 && gptIdx > claudeIdx
                && pbl.GetProperty("active_base").GetInt32() == 1
                && jc.GetProperty("no_path")[0][0].GetInt32() == 42
                && gm0.GetArrayLength() == 4 && gm0[0].GetInt32() == 15 && gm0[1].GetInt32() == -6
                && gm0[2].GetString() == "HeartBerry\"Seed" && gm0[3].GetInt32() == 0
                && ns0.GetArrayLength() == 3 && ns0[0].GetInt32() == 14 && ns0[1].GetInt32() == -5 && ns0[2].GetInt32() == 1
                && jg.GetProperty("no_path")[0][0].GetInt32() == 51
                && !jg.TryGetProperty("farm_gm", out _) && !jg.TryGetProperty("farm_ns", out _),
                $"RW7-2 BridgeJson serializes peer_base_live in Ordinal order with exact tuple shapes and omitted empty sub-arrays: {fullJson}");
        }

        // 3) Roslyn static wiring & Enter(peer) isolation checks for CapturePeerBaseLive, GroundAtNow, and WorldFactsGather
        var gatherRoot = RoslynRules.Parse("AIReportGather.cs");
        var method = RoslynRules.FindMethod(gatherRoot, "CapturePeerBaseLive", "AIReportGather");
        string gatherSrc = Src("AIReportGather.cs");
        string wfactsSrc = Src("AIReportWorld.Facts.cs");
        string farmMemSrc = Src("AIFarm.Memory.cs");
        var enterUsings = method == null
            ? new List<UsingStatementSyntax>()
            : method.DescendantNodes().OfType<UsingStatementSyntax>()
                .Where(u => u.Expression != null && RoslynRules.HasCall(u.Expression, "AIAgent.Enter"))
                .ToList();
        var enterBody = enterUsings.Count == 1 ? enterUsings[0].Statement : null;
        bool enterIsolated = enterBody != null
            && RoslynRules.HasCall(enterBody, "AITravel.LoadedFor")
            && RoslynRules.HasCall(enterBody, "AIWayMemory.CaptureBaseLive")
            && enterBody.DescendantNodes().OfType<TryStatementSyntax>().Any()
            && !RoslynRules.HasCall(enterBody, "AIPlayerSpikeMod.LogError")
            && !RoslynRules.HasCall(enterBody, "AIFarm.GroundAtNow")
            && !RoslynRules.HasCall(enterBody, "AIVision.HalfExtents")
            && !RoslynRules.HasCall(enterBody, "AIVision.PeekHalfExtents");
        bool methodCallsOk = method != null
            && RoslynRules.HasCall(method, "AIPlayerSpikeMod.IsJoined")
            && RoslynRules.HasCall(method, "AIWayLayer.Memory.LoadedMem")
            && RoslynRules.HasCall(method, "AIShareBases.IndexAt")
            && RoslynRules.HasCall(method, "AIVision.PeekHalfExtents")
            && RoslynRules.HasCall(method, "AIFarm.GroundAtNow")
            && !RoslynRules.HasCall(method, "AIFarmPlotBook.Pick")
            && !RoslynRules.HasCall(method, "AIFarmPlotBook.MakeBaseAt")
            && !RoslynRules.HasCall(method, "AIFarmScope.BaseAtWithFarm")
            && !RoslynRules.HasCall(method, "File.ReadAllText")
            && !RoslynRules.HasCall(method, "AIVision.HalfExtents");
        int loadedMatches = Regex.Matches(gatherSrc, @"\.Loaded\(\w+, out ").Count;
        Program.Check(methodCallsOk && enterIsolated && loadedMatches == 0
            && gatherSrc.Contains("F.PeerBaseLive = CapturePeerBaseLive(F);")
            && wfactsSrc.Contains("PeerBaseLive = f.PeerBaseLive")
            && farmMemSrc.Contains("float2? halfExtents = null")
            && farmMemSrc.Contains("AIVision.CanSee(me, t, halfExtents.Value)"),
            "RW7-3 CapturePeerBaseLive uses AIShareBases.IndexAt & PeekHalfExtents, isolates Enter(peer) from LogError/GroundAtNow/HalfExtents, and keeps .Loaded gate clear");

        PeerBaseLiveScene.Tests.Run();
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
        string cookingBy = AIPotUse.Decide(st, "Me", new[] { other }, 40).Why;
        string coCookBy = AIPotUse.Decide(st, "Me", new[] { mine, other }, 40).Why;
        string cookingNobody = AIPotUse.Decide(st, "Me", new PotRecord[0], 40).Why;
        string puttingEmpty = AIPotUse.Decide(new PotState(), "Me", new[] { puttingOther }, 40).Why;
        string puttingFull = AIPotUse.Decide(new PotState { InA = 3, NA = 1 }, "Me", new[] { puttingOther }, 40).Why;
        string stalledBy = AIPotUse.Decide(new PotState { InA = 1, NA = 1 }, "Me", new[] { other }, 40).Why;
        string stalledNobody = AIPotUse.Decide(new PotState { InA = 9, NA = 1 }, "Me", new PotRecord[0], 40).Why;
        string use = AIPotUse.Decide(new PotState(), "Me", new PotRecord[0], 40).Why;
        string own = AIPotUse.Decide(st, "Me", new[] { mine }, 40).Why;
        Program.Check(cookingBy == "Grok가 요리 중" && coCookBy == "" && cookingNobody == "누가 넣었는지 모르는 요리 중" && puttingEmpty == "Claude가 넣는 중" && puttingFull == "Claude가 넣는 중"
            && stalledBy == "한쪽 입력만 남아 멈춤(Grok가 넣음)" && stalledNobody == "한쪽 입력만 남아 멈춤" && use == "" && own == ""
            && PotUse.AvoidCopy(AIPotUse.Decide(new PotState(), "Me", new PotRecord[0], 40)) == null && PotUse.AvoidCopy(null) == null,
            $"9b-A18 1 pot avoid words come from the judgement's kind and member: {cookingBy}|{coCookBy}|{puttingFull}|{stalledBy}");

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
            && sj == "{\"station:Furnace@1,2\":[\"CopperBar: CopperOre 5→1(4초) · 가방 3·시설 10칸 안 상자 7(안을 모르는 상자 4개((8,-6) (-32,-1) (1,1) 외 1개)) → 최대 2(한도 50)\",\"Glass: smelt 지원 안 함 — 한 번에 6개가 나오는 레시피(레시피 수량 2, 기본 수량 3) — 개당 시간·개수 계산이 맞지 않아 지원하지 않음\"]}",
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
            && !smeltFacts.Contains("ChestWord") && gather.Contains("lines[key] = new CraftRecipeLine {") && !gather.Contains("AICraft.MaterialsText(")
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
        const string mainFurnaceKey = "station:Furnace@-80,30";
        const string mainFurnaceNoLoadKey = "station:Furnace@-79,30";
        const string droppedFurnaceKey = "station:Furnace@-60,1";
        const string mainChestKey = "chest:InventoryChest@-78,31";
        const string potKey = "pot:CookingPot@-77,31";

        mine.Remove(droppedFurnaceKey);
        var members = new List<BoardMember>
        {
            new BoardMember { Name = "Gemini", Index = 1, Goal = "구리 모으기", Now = "1/2 gather CopperOre 10", Where = "기지 3칸" },
            new BoardMember { Name = "Grok", Index = 2, Goal = "구리", Now = new string('현', 450), Where = "기지 5칸" },
        };
        var baseRows = AIShareBoard.BaseRows(board, mine, bases, 95, 0, null, "Claude", 1000);
        var fitted = AIShareBoard.FitTeamFacts(members, baseRows, null, null, 400, 600);

        // Gather-side history recorded once when team exists; absent-team report does not record.
        var history = new ShareReportHistory();
        history.Note(11, fitted.CopyShownByKind());

        var stock = new ReportStockFacts
        {
            AsOfUnix = 1000,
            Team = fitted,
            Chests = new List<StockChestRow>
            {
                new StockChestRow { Key = mainChestKey, Id = "InventoryChest", X = -78, Y = 31, BaseId = "base", Opened = true, OpenedUnix = 990, Free = 10, Slots = 18, ShownInTeam = fitted.HasShownId(mainChestKey), Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperOre"] = 10 } },
                new StockChestRow { Key = "chest:CopperChest@50,50", Id = "CopperChest", X = 50, Y = 50, BaseId = "", Opened = true, OpenedUnix = 980, Free = 12, Slots = 18, InView = true, ShownInTeam = false, Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["Wood"] = 9 } },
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

    static void Stage9bB2BaseFurnaceV4AndN11Prime()
    {
        var bar = new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
        var tin = new SmeltRecipe("TinBar", "TinOre", 5, 4f);

        // 1) MakeBaseStationFact preserves read-time quantities (no elapsed-time advancement), preserves quantities on blocked & timer-hidden (N11'), and distinguishes empty vs unknown.
        var bsRead = new BoardStation { Key = "station:Furnace@1,0", Kind = "Furnace", X = 1, Y = 0, Process = true, StateKnown = true, StateMs = 900_000, InputItem = "CopperOre", InputN = 10, OutputItem = "CopperBar", OutputN = 4, Coming = 2, Left = 7f };
        var bsBlocked = new BoardStation { Key = "station:Furnace@2,0", Kind = "Furnace", X = 2, Y = 0, Process = true, StateKnown = true, StateMs = 900_000, InputItem = "TinOre", InputN = 10, OutputItem = "CopperBar", OutputN = 3, Coming = 2, Left = -1f, Blocked = true, BlockedWhy = "출력 칸의 CopperBar 때문에 TinBar이(가) 나올 자리 없음" };
        var bsTimerHidden = new BoardStation { Key = "station:Furnace@3,0", Kind = "Furnace", X = 3, Y = 0, Process = true, StateKnown = true, StateMs = 900_000, InputItem = "CopperOre", InputN = 15, OutputItem = "CopperBar", OutputN = 1, Coming = 3, Left = -1f, TimerHidden = true };
        var bsEmpty = new BoardStation { Key = "station:Furnace@4,0", Kind = "Furnace", X = 4, Y = 0, Process = true, StateKnown = true, StateMs = 900_000, InputItem = "", InputN = 0, OutputItem = "", OutputN = 0, Coming = 0, Left = -1f };
        var fRead = AIReportWorld.MakeBaseStationFact("station:Furnace@1,0", 1, 0, bsRead, bar, null, 1500, true);
        var fBlocked = AIReportWorld.MakeBaseStationFact("station:Furnace@2,0", 2, 0, bsBlocked, tin, null, 1500, true);
        var fHidden = AIReportWorld.MakeBaseStationFact("station:Furnace@3,0", 3, 0, bsTimerHidden, bar, null, 1500, true);
        var fEmpty = AIReportWorld.MakeBaseStationFact("station:Furnace@4,0", 4, 0, bsEmpty, null, null, 1500, true);
        var fUnk = AIReportWorld.MakeBaseStationFact("station:Furnace@5,0", 5, 0, null, null, null, 1500, false); // 7th/outside top 6 unknown base furnace
        var fUnkDup = AIReportWorld.MakeBaseStationFact("station:Furnace@5,0", 5, 0, null, null, null, 1500, false); // duplicate key must be emitted only once
        var fOutsideUnviewed = AIReportWorld.MakeStationFact("station:Furnace@90,0", 90, 0, null, null, null, 1500, true, inBase: false);
        var fLoadOnly = new SmeltStationFact { Key = "station:Furnace@99,0", FromLoadOnly = true, Load = new SmeltLoad { Key = "station:Furnace@99,0", Output = "CopperBar", Expected = 2 }, NowUnix = 1500 };

        var wf = new ReportWorldFacts
        {
            Unix = 1500,
            Smelt = new SmeltStateFacts
            {
                CanDo = new List<SmeltCanDoStationFact>
                {
                    new SmeltCanDoStationFact
                    {
                        Key = "station:Furnace@5,0",
                        Rows = new List<SmeltCanDoRowFact>
                        {
                            new SmeltCanDoRowFact { Output = "CopperBar", Recipe = bar, Bag = 10, Chests = 5, ChestScope = AIStockScope.NearKind.Smelt, InputRoom = -1, LeftNow = -1f },
                        },
                    },
                },
                Stations = new List<SmeltStationFact> { fRead, fBlocked, fHidden, fEmpty, fUnk, fUnkDup, fOutsideUnviewed, fLoadOnly },
            },
            NoPathLive = new List<(int, int, int)> { (77, 1, 2) },
        };

        string bj = AIReportWorld.BridgeJson(wf, s => s);
        using var doc = JsonDocument.Parse(bj);
        var root = doc.RootElement;
        var stArr = root.GetProperty("smelt").GetProperty("stations");
        int unkCount = 0;
        bool unkTwoKeysOnly = false;
        foreach (var el in stArr.EnumerateArray())
        {
            if (el.TryGetProperty("unknown", out var u) && u.GetBoolean())
            {
                unkCount++;
                var propNames = el.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
                unkTwoKeysOnly = propNames.Length == 2 && propNames[0] == "key" && propNames[1] == "unknown";
            }
        }
        string cdJson = AIReportWorld.SmeltCanDoJson(wf, s => s);
        string stText = AIReportWorld.SmeltStationsJson(wf, null, s => s);

        Program.Check(AIReportWorld.SideV == 5 && root.GetProperty("v").GetInt32() == 5
            && root.GetProperty("smelt").TryGetProperty("usable", out var b2UsableEl) && b2UsableEl.ValueKind == JsonValueKind.Object && b2UsableEl.EnumerateObject().Count() == 0
            && stArr.GetArrayLength() == 5 && unkCount == 1 && unkTwoKeysOnly
            && fRead.OutNow == 4 && fRead.Pending == 2 && fRead.LeftSeconds == 7 && !fRead.Stalled
            && fBlocked.OutNow == 3 && fBlocked.OutItem == "CopperBar" && fBlocked.Pending == 2 && fBlocked.PendingItem == "TinBar" && fBlocked.Stalled && fBlocked.LeftSeconds == -1
            && fHidden.OutNow == 1 && fHidden.Pending == 3 && fHidden.Stalled && fHidden.LeftSeconds == -1
            && fEmpty.HasView && !fEmpty.Unknown && fEmpty.OutNow == 0 && fEmpty.Pending == 0
            && !bj.Contains("station:Furnace@90,0") && !bj.Contains("station:Furnace@99,0")
            && root.GetProperty("no_path_live")[0][0].GetInt32() == 77
            && cdJson.Contains("칸 미확인") && !cdJson.Contains("9999")
            && stText.Contains("station:Furnace@1,0: 입력 CopperOre 10개(CopperBar 2개분), 출력 CopperBar 4개(기지 공용), 남은 약 7초, 마지막 판독 10분 0초 전")
            && !stText.Contains("station:Furnace@5,0") && stText.Contains("station:Furnace@99,0"),
            "9b-B2 T13+N11'. world_facts v5 emits 2-key unknown base row (deduped, pre-budget) and usable object, preserves read/blocked/timer-hidden/empty quantities, omits outside unviewed/FromLoadOnly, keeps no_path_live, and marks can_do unknown");
    }

    static void Stage9bB3BaseFurnaceSingleReadConsistency()
    {
        var bar = new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
        var tin = new SmeltRecipe("TinBar", "TinOre", 5, 4f);
        const long nowUnix = 1500;
        const long nowMs = nowUnix * 1000L;

        // 1) Base fresh read (4+2, 방금 읽음), base unloaded previous read (4+2, 300s ago -> NO elapsed advancement, 마지막 판독 5분 0초 전),
        //    base unknown (칸 미확인), and outside-base out-of-view furnace (STILL advances elapsed time!).
        var bsFresh = new BoardStation { Key = "station:Furnace@1,0", Kind = "Furnace", X = 1, Y = 0, Process = true, StateKnown = true, StateMs = nowMs, InputItem = "CopperOre", InputN = 10, OutputItem = "CopperBar", OutputN = 4, ComingItem = "CopperBar", Coming = 2, Left = 7f };
        var bsUnloaded = new BoardStation { Key = "station:Furnace@2,0", Kind = "Furnace", X = 2, Y = 0, Process = true, StateKnown = true, StateMs = (nowUnix - 300) * 1000L, InputItem = "CopperOre", InputN = 10, OutputItem = "CopperBar", OutputN = 4, ComingItem = "CopperBar", Coming = 2, Left = 7f };
        var bsBlocked = new BoardStation { Key = "station:Furnace@3,0", Kind = "Furnace", X = 3, Y = 0, Process = true, StateKnown = true, StateMs = (nowUnix - 60) * 1000L, InputItem = "TinOre", InputN = 10, OutputItem = "CopperBar", OutputN = 3, ComingItem = "TinBar", Coming = 2, Left = -1f, Blocked = true, BlockedWhy = "출력 칸의 CopperBar 때문에 TinBar이(가) 나올 자리 없음" };
        var outView = new SmeltView { Key = "station:Furnace@80,0", Station = "Furnace", InputItem = "CopperOre", InputN = 10, OutputItem = "CopperBar", OutputN = 4, TimerLeft = 4f, Visible = false, SeenUnix = nowUnix - 300 };

        var fFresh = AIReportWorld.MakeBaseStationFact(bsFresh.Key, 1, 0, bsFresh, bar, null, nowUnix, true, freshRead: true);
        var fUnloaded = AIReportWorld.MakeBaseStationFact(bsUnloaded.Key, 2, 0, bsUnloaded, bar, null, nowUnix, true, freshRead: false);
        var fBlocked = AIReportWorld.MakeBaseStationFact(bsBlocked.Key, 3, 0, bsBlocked, tin, null, nowUnix, true, freshRead: false);
        var fUnknown = AIReportWorld.MakeBaseStationFact("station:Furnace@4,0", 4, 0, null, null, null, nowUnix, true, freshRead: false);
        var fOutside = AIReportWorld.MakeStationFact(outView.Key, 80, 0, outView, bar, null, nowUnix, true, inBase: false);

        var wf = new ReportWorldFacts
        {
            Unix = nowUnix,
            Smelt = new SmeltStateFacts { Stations = new List<SmeltStationFact> { fFresh, fUnloaded, fBlocked, fUnknown, fOutside } },
        };

        // Recovered outside-team smelt_stations (null teamShown = team render failed) uses identical criteria: 방금 읽음 / 마지막 판독 ... 전 / 칸 미확인, while outside-base keeps estimation.
        string recovered = AIReportWorld.SmeltStationsJson(wf, null, s => s);
        string bj = AIReportWorld.BridgeJson(wf, s => s);

        Program.Check(fFresh.FreshRead && fFresh.OutNow == 4 && fFresh.Pending == 2 && fFresh.LeftSeconds == 7
            && !fUnloaded.FreshRead && fUnloaded.OutNow == 4 && fUnloaded.Pending == 2 && fUnloaded.LeftSeconds == 7 && !fUnloaded.DoneEst
            && fBlocked.OutNow == 3 && fBlocked.OutItem == "CopperBar" && fBlocked.Pending == 2 && fBlocked.PendingItem == "TinBar" && fBlocked.Stalled
            && fUnknown.Unknown && !fUnknown.HasView && fUnknown.InBase
            && fOutside.OutNow == 6 && fOutside.Pending == 0 && fOutside.DoneEst
            && recovered.Contains("station:Furnace@1,0: 입력 CopperOre 10개(CopperBar 2개분), 출력 CopperBar 4개(기지 공용), 남은 약 7초, 방금 읽음")
            && recovered.Contains("station:Furnace@2,0: 입력 CopperOre 10개(CopperBar 2개분), 출력 CopperBar 4개(기지 공용), 남은 약 7초, 마지막 판독 5분 0초 전")
            && recovered.Contains("station:Furnace@3,0: 입력 TinOre 10개(TinBar 2개분), 출력 CopperBar 3개(기지 공용), 출력이 막혀 멈춤")
            && recovered.Contains("station:Furnace@4,0: 칸 미확인")
            && recovered.Contains("station:Furnace@80,0: 입력 CopperOre 10개(CopperBar 2개분), 출력 CopperBar 6개(본 때 4개, 그 뒤 나왔을 것으로 추정)")
            && bj.Contains("\"key\":\"station:Furnace@2,0\",\"pending_item\":\"CopperBar\",\"pending\":2,\"out_item\":\"CopperBar\",\"out_now\":4,\"left_s\":7,\"done_est\":false,\"stalled\":false")
            && bj.Contains("{\"key\":\"station:Furnace@4,0\",\"unknown\":true}")
            && bj.Contains("\"key\":\"station:Furnace@80,0\",\"pending_item\":\"\",\"pending\":0,\"out_item\":\"CopperBar\",\"out_now\":6,\"left_s\":0,\"done_est\":true,\"stalled\":false"),
            "9b-B3 T13+T14. Base furnaces keep read-time 4+2 without elapsed advancement and render 방금 읽음 / 마지막 판독 / 칸 미확인 in recovered smelt_stations while outside-base keeps estimation");
    }

    static void Stage9bB4SmeltUsableAndShareAlignment()
    {
        const long nowMs = 2_000_000L;
        const string f1 = "station:Furnace@1,0";
        const string f2 = "station:Furnace@2,0";
        const string fOut = "station:Furnace@90,90";
        var bar = new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
        var tin = new SmeltRecipe("TinBar", "TinOre", 5, 4f);

        static SmeltOrderSignal HoldSig(string member, string station, string output, bool here = false)
        {
            var s = new SmeltOrderSignal { Member = member };
            s.Holds.Add(SmeltOrderBook.KeyOf(station, output));
            s.Keep.Add(output);
            if (here) s.Here = SmeltOrderBook.KeyOf(station, output);
            return s;
        }

        // 1) K-5 core scenarios on one base furnace (4 out + 2 pending):
        //    - Colleague valid share 3 out + 1 pending (Away & Here) -> usable [1,1] + team.shared match
        //    - Colleague turns Public -> usable [4,2] + team.shared match (stale published Backed replaced!)
        //    - All 4+2 colleague valid -> usable [0,0] (0 pair included!)
        //    - Colleague Withdraw (Gone -> Public) and Rejoin (Away again)
        {
            var reg = new ShareRegistry();
            reg.Publish(new SharePublish { Member = "Claude", Index = 0, Source = "llm:claude#1" }, nowMs);
            reg.Publish(new SharePublish
            {
                Member = "Gemini", Index = 1, Source = "llm:gemini#1",
                Backed = new List<ShareBacked> { new ShareBacked { Item = "CopperBar", Where = f1, Count = 4, Now = 3 } },
            }, nowMs);
            var order = new SmeltOrderBook();
            // Put order on 4+2 furnace: Claude put 1 first, Gemini put 4 next -> Gemini holds 3 out + 1 pending, Claude usable [1, 1] (Mine 1 out + Public 1 pending).
            order.NotePut("Claude", f1, "CopperBar", "CopperOre", 1, nowMs - 6000, per: 5);
            order.NotePut("Gemini", f1, "CopperBar", "CopperOre", 4, nowMs - 5000, per: 5);
            order.Signals["Claude"] = HoldSig("Claude", f1, "CopperBar", here: false);
            order.Signals["Gemini"] = HoldSig("Gemini", f1, "CopperBar", here: false);

            var stList = new List<ReportSmeltStation> { new ReportSmeltStation(f1, true, "CopperBar", 4, "CopperBar", 2) };
            Func<SmeltOrderEntry, SmeltLineState> stateOf = e => order.StateOf(e, m => reg.Get(m) != null);

            var uAway = AIShareClaims.ComputeReportSmeltUsable(reg, null, stList, "Claude", nowMs, true, order, stateOf);
            var evAway = AIShareClaims.EvaluateReportItemShare(reg, null, stList, "Claude", "CopperBar", nowMs, true, order, stateOf, includeOutsideBase: false);
            string sharedAway = AIShareBoard.SharedText("CopperBar", evAway.Count, evAway.Stock.Detail,
                string.Join(", ", evAway.OtherStationBacked.ConvertAll(x => $"{x.Member}가 넣은 것 {x.Count}")), 0);

            order.Signals["Gemini"] = HoldSig("Gemini", f1, "CopperBar", here: true);
            var uHere = AIShareClaims.ComputeReportSmeltUsable(reg, null, stList, "Claude", nowMs, true, order, stateOf);

            // Turn Public (signal removed while Registry still holds stale published Backed=4 -> MUST replace stale Backed!)
            order.Signals.Remove("Gemini");
            var uPub = AIShareClaims.ComputeReportSmeltUsable(reg, null, stList, "Claude", nowMs, true, order, stateOf);
            var evPub = AIShareClaims.EvaluateReportItemShare(reg, null, stList, "Claude", "CopperBar", nowMs, true, order, stateOf, includeOutsideBase: false);
            string sharedPub = AIShareBoard.SharedText("CopperBar", evPub.Count, evPub.Stock.Detail,
                string.Join(", ", evPub.OtherStationBacked.ConvertAll(x => $"{x.Member}가 넣은 것 {x.Count}")), 0);

            // All 6 colleague valid -> [0,0]
            var orderAll = new SmeltOrderBook();
            orderAll.NotePut("Gemini", f1, "CopperBar", "CopperOre", 6, nowMs - 2000, per: 5);
            orderAll.Signals["Gemini"] = HoldSig("Gemini", f1, "CopperBar", here: false);
            Func<SmeltOrderEntry, SmeltLineState> stateAll = e => orderAll.StateOf(e, m => reg.Get(m) != null);
            var uAllOther = AIShareClaims.ComputeReportSmeltUsable(reg, null, stList, "Claude", nowMs, true, orderAll, stateAll);

            // Withdraw (Gone -> Public [4,2]) then Rejoin (Away -> [0,0])
            orderAll.Withdraw("Gemini");
            var uWithdrawn = AIShareClaims.ComputeReportSmeltUsable(reg, null, stList, "Claude", nowMs, true, orderAll, stateAll);
            orderAll.Rejoin("Gemini", null, null);
            orderAll.Signals["Gemini"] = HoldSig("Gemini", f1, "CopperBar", here: false);
            var uRejoined = AIShareClaims.ComputeReportSmeltUsable(reg, null, stList, "Claude", nowMs, true, orderAll, stateAll);

            // Unloaded base furnace (FreshRead=false, last read 4+2) yields identical usable [1,1]
            var bsUnl = new BoardStation { Key = f1, Kind = "Furnace", X = 1, Y = 0, Process = true, StateKnown = true, StateMs = nowMs - 180_000, InputItem = "CopperOre", InputN = 10, OutputItem = "CopperBar", OutputN = 4, ComingItem = "CopperBar", Coming = 2, Left = 7f };
            var fUnl = AIReportWorld.MakeBaseStationFact(f1, 1, 0, bsUnl, bar, null, nowMs / 1000, true, freshRead: false);
            var fUnk = AIReportWorld.MakeBaseStationFact(f2, 2, 0, null, null, null, nowMs / 1000, true, freshRead: false);
            order.Signals["Gemini"] = HoldSig("Gemini", f1, "CopperBar", here: false);
            var uUnl = AIShareClaims.ComputeReportSmeltUsable(reg, null, AIShareClaims.StationsFromFacts(new List<SmeltStationFact> { fUnl, fUnk }), "Claude", nowMs, true, order, stateOf);
            string bjK5 = AIReportWorld.BridgeJson(new ReportWorldFacts { Unix = nowMs / 1000, Smelt = new SmeltStateFacts { Stations = new List<SmeltStationFact> { fUnl, fUnk }, Usable = uUnl } }, s => s);

            Program.Check(
                uAway["CopperBar"].Out == 1 && uAway["CopperBar"].Pending == 1
                && uHere["CopperBar"].Out == 1 && uHere["CopperBar"].Pending == 1
                && sharedAway.Contains("남의 몫: Gemini가 넣은 것 4") && sharedAway.Contains("내가 쓸 수 있는 수 지금 1·다 나오면 2")
                && uPub["CopperBar"].Out == 4 && uPub["CopperBar"].Pending == 2
                && !sharedPub.Contains("Gemini가 넣은 것") && sharedPub.Contains("내가 쓸 수 있는 수 지금 4·다 나오면 6")
                && uAllOther["CopperBar"].Out == 0 && uAllOther["CopperBar"].Pending == 0
                && uWithdrawn["CopperBar"].Out == 4 && uWithdrawn["CopperBar"].Pending == 2
                && uRejoined["CopperBar"].Out == 0 && uRejoined["CopperBar"].Pending == 0
                && uUnl["CopperBar"].Out == 1 && uUnl["CopperBar"].Pending == 1
                && bjK5.Contains("\"usable\":{\"CopperBar\":[1,1]}"),
                "9b-B4 T15-1. K-5 scenarios (Away/Here [1,1], Public [4,2], all-other [0,0], Withdraw/Rejoin, unloaded+unknown parity, team.shared alignment)");
        }

        // 2) Multi-furnace pool spent ONCE (zero reuse), different out vs pending items, chest free overlap, my backed share protected from earlier claims, InFlight & Owed surplus excluded
        {
            var reg = new ShareRegistry();
            reg.Publish(new SharePublish
            {
                Member = "Gemini", Index = 0, Source = "llm:gemini#1",
                Claims = new List<ShareClaim> { new ShareClaim { Item = "CopperBar", Count = 6 } },
            }, nowMs - 10_000);
            reg.Publish(new SharePublish { Member = "Claude", Index = 1, Source = "llm:claude#1" }, nowMs);
            var order = new SmeltOrderBook();
            Func<SmeltOrderEntry, SmeltLineState> stateOf = e => order.StateOf(e, m => reg.Get(m) != null);

            // Two furnaces with CopperBar (4+2 each = 8+4 total), earlier claim 6 -> usable total MUST be 6 ([2,4]), zero reuse across furnaces!
            var twoF = new List<ReportSmeltStation>
            {
                new ReportSmeltStation(f1, true, "CopperBar", 4, "CopperBar", 2),
                new ReportSmeltStation(f2, true, "CopperBar", 4, "CopperBar", 2),
            };
            var uTwo = AIShareClaims.ComputeReportSmeltUsable(reg, null, twoF, "Claude", nowMs, true, order, stateOf);

            // Chest overlap: chest holds 4 free CopperBar, furnace holds 4 public output, earlier claim = 2 -> real total usable 6, chest covers 4 so furnace usable MUST be [2,0] (not [4,0]!)
            var regCh = new ShareRegistry();
            regCh.Publish(new SharePublish { Member = "Gemini", Index = 0, Source = "llm:g#1", Claims = new List<ShareClaim> { new ShareClaim { Item = "CopperBar", Count = 2 } } }, nowMs - 5000);
            regCh.Publish(new SharePublish { Member = "Claude", Index = 1, Source = "llm:c#1" }, nowMs);
            var boardCh = new ShareBoard();
            boardCh.PutChest(new BoardChest { Key = "chest:InventoryChest@0,0", X = 0, Y = 0, Opened = true, Items = new Dictionary<string, int> { ["CopperBar"] = 4 } });
            var oneF = new List<ReportSmeltStation> { new ReportSmeltStation(f1, true, "CopperBar", 4, "", 0) };
            var uOverlap = AIShareClaims.ComputeReportSmeltUsable(regCh, it => boardCh.ChestStockOf(it, (x, y) => true), oneF, "Claude", nowMs, true, order, e => order.StateOf(e, m => regCh.Get(m) != null));

            // Different output (CopperBar 3) vs pending (TinBar 2 from 10 TinOre, PerOutput=5): result counts only, separated by item
            var bsDiff = new BoardStation { Key = f1, Kind = "Furnace", X = 1, Y = 0, Process = true, StateKnown = true, StateMs = nowMs, InputItem = "TinOre", InputN = 10, OutputItem = "CopperBar", OutputN = 3, ComingItem = "TinBar", Coming = 2, Left = -1f, Blocked = true };
            var fDiff = AIReportWorld.MakeBaseStationFact(f1, 1, 0, bsDiff, tin, null, nowMs / 1000, true, freshRead: true);
            var uDiff = AIShareClaims.ComputeReportSmeltUsable(null, null, AIShareClaims.StationsFromFacts(new List<SmeltStationFact> { fDiff }), "Claude", nowMs, true, order, stateOf);

            // My backed share (2 out + 1 pending) MUST NOT be reduced by colleague's earlier priority claim (5)
            var orderMine = new SmeltOrderBook();
            orderMine.NotePut("Claude", f1, "CopperBar", "CopperOre", 3, nowMs - 4000, per: 5);
            orderMine.Signals["Claude"] = HoldSig("Claude", f1, "CopperBar");
            var regPrio = new ShareRegistry();
            regPrio.Publish(new SharePublish { Member = "Gemini", Index = 0, Source = "llm:g#1", Claims = new List<ShareClaim> { new ShareClaim { Item = "CopperBar", Count = 5 } } }, nowMs - 8000);
            regPrio.Publish(new SharePublish { Member = "Claude", Index = 1, Source = "llm:c#1" }, nowMs);
            // Also add owed surplus in Gemini's bag (3) -> MUST NOT enter furnace usable!
            regPrio.AddOwed("Gemini", "CopperBar", 3, "", "chest:0,0", "surplus", nowMs);
            var stMine = new List<ReportSmeltStation> { new ReportSmeltStation(f1, true, "CopperBar", 2, "CopperBar", 2) };
            var uMineProt = AIShareClaims.ComputeReportSmeltUsable(regPrio, null, stMine, "Claude", nowMs, true, orderMine, e => orderMine.StateOf(e, m => regPrio.Get(m) != null));

            // InFlight take of 1 from colleague's 3-bar line at 4-bar output -> colleague holds 2 + 1 in-flight = 3, usable out = 1 (no double subtraction!)
            var regFly = new ShareRegistry();
            regFly.Publish(new SharePublish { Member = "Claude", Index = 0, Source = "llm:c#1" }, nowMs);
            regFly.Publish(new SharePublish { Member = "Gemini", Index = 1, Source = "llm:g#1" }, nowMs);
            regFly.NoteSent("Gemini", "CopperBar", f1, 1, nowMs);
            var orderFly = new SmeltOrderBook();
            orderFly.NotePut("Gemini", f1, "CopperBar", "CopperOre", 3, nowMs - 3000, per: 5);
            orderFly.Signals["Gemini"] = HoldSig("Gemini", f1, "CopperBar");
            var uFly = AIShareClaims.ComputeReportSmeltUsable(regFly, null, oneF, "Claude", nowMs, true, orderFly, e => orderFly.StateOf(e, m => regFly.Get(m) != null));

            // P9B2-7 #1: Owed chest-transit surplus MUST NOT inflate furnace public coming share when colleague has priority claim!
            // Chest=0, StationNow=0, StationComing=2 (public), Gemini earlier claim=2, Gemini carrying unattributed surplus=2 -> furnace usable MUST stay [0,0]!
            var regOwed = new ShareRegistry();
            regOwed.Publish(new SharePublish { Member = "Gemini", Index = 0, Source = "llm:g#1", Claims = new List<ShareClaim> { new ShareClaim { Item = "CopperBar", Count = 2 } } }, nowMs - 8000);
            regOwed.Publish(new SharePublish { Member = "Claude", Index = 1, Source = "llm:c#1" }, nowMs);
            regOwed.AddOwed("Gemini", "CopperBar", 2, "", "chest:0,0", "surplus", nowMs);
            var stOwed = new List<ReportSmeltStation> { new ReportSmeltStation(f1, true, "", 0, "CopperBar", 2) };
            var uOwed = AIShareClaims.ComputeReportSmeltUsable(regOwed, null, stOwed, "Claude", nowMs, true, new SmeltOrderBook(), _ => SmeltLineState.Public);

            Program.Check(
                uTwo["CopperBar"].Out == 2 && uTwo["CopperBar"].Pending == 4
                && uOverlap["CopperBar"].Out == 2 && uOverlap["CopperBar"].Pending == 0
                && uDiff["CopperBar"].Out == 3 && uDiff["CopperBar"].Pending == 0
                && uDiff["TinBar"].Out == 0 && uDiff["TinBar"].Pending == 2
                && uMineProt["CopperBar"].Out == 2 && uMineProt["CopperBar"].Pending == 1
                && uFly["CopperBar"].Out == 1 && uFly["CopperBar"].Pending == 0
                && uOwed["CopperBar"].Out == 0 && uOwed["CopperBar"].Pending == 0,
                "9b-B4 T15-2. Multi-furnace pool once ([2,4]), chest free overlap ([2,0]), split out/pending items, my backed protected from earlier claim, owed surplus excluded even under exact priority claim, and InFlight counted once");
        }

        // 3) SmeltOrderOn OFF: NEVER reads turned-off order book; uses BackedAt path only; Taken/Expected without PlanTakes creates NO ownership;
        //    multi-peer attribution sum equals confirmed peer share (no evaporation when Resplit shifts coming -> now)
        {
            var reg = new ShareRegistry();
            reg.Publish(new SharePublish { Member = "Claude", Index = 0, Source = "llm:c#1" }, nowMs);
            reg.Publish(new SharePublish
            {
                Member = "Gemini", Index = 1, Source = "llm:g#1",
                Backed = new List<ShareBacked> { new ShareBacked { Item = "CopperBar", Where = f1, Count = 2, Now = 2 } },
            }, nowMs);
            // Shadow order book says Gemini has ALL 6 — MUST be ignored when smeltOrderOn=false!
            var shadowOrder = new SmeltOrderBook();
            shadowOrder.NotePut("Gemini", f1, "CopperBar", "CopperOre", 6, nowMs - 5000, per: 5);
            shadowOrder.Signals["Gemini"] = HoldSig("Gemini", f1, "CopperBar");
            var stList = new List<ReportSmeltStation> { new ReportSmeltStation(f1, true, "CopperBar", 4, "CopperBar", 2) };

            var uOff = AIShareClaims.ComputeReportSmeltUsable(reg, null, stList, "Claude", nowMs, smeltOrderOn: false, shadowOrder,
                _ => throw new InvalidOperationException("must not read turned-off order book"),
                putBackedOff: (k, it, o, p, ip) => (false, 0, 0));

            // With earlier claim 6 and NO PlanTakes (putBackedOff returns mine=false despite load history): Claude gets [0,0], NOT ownership from load history!
            var regOffClaim = new ShareRegistry();
            regOffClaim.Publish(new SharePublish { Member = "Gemini", Index = 0, Source = "llm:g#1", Claims = new List<ShareClaim> { new ShareClaim { Item = "CopperBar", Count = 6 } } }, nowMs - 5000);
            regOffClaim.Publish(new SharePublish { Member = "Claude", Index = 1, Source = "llm:c#1" }, nowMs);
            var uNoLoadOwn = AIShareClaims.ComputeReportSmeltUsable(regOffClaim, null, stList, "Claude", nowMs, smeltOrderOn: false, null, null,
                putBackedOff: (k, it, o, p, ip) => (false, 4, o));

            // P9B2-7 #2: Multi-peer SmeltOrderOn=false with outN=2, pending=2, Peer A (0,2) + Peer B (0,2) -> Resplit yields othersNow=2, othersComing=2 (total 4);
            // OtherStationBacked sum MUST equal 4 (not 2!), and with inProc=1 (othersNow=1, othersComing=2) sum MUST equal 3!
            var regMulti = new ShareRegistry();
            regMulti.Publish(new SharePublish { Member = "Claude", Index = 0, Source = "llm:c#1" }, nowMs);
            regMulti.Publish(new SharePublish { Member = "Gemini", Index = 1, Source = "llm:g#1", Backed = new List<ShareBacked> { new ShareBacked { Item = "CopperBar", Where = f1, Count = 2, Now = 0 } } }, nowMs);
            regMulti.Publish(new SharePublish { Member = "Grok", Index = 2, Source = "llm:k#1", Backed = new List<ShareBacked> { new ShareBacked { Item = "CopperBar", Where = f1, Count = 2, Now = 0 } } }, nowMs);
            var stMulti = new List<ReportSmeltStation> { new ReportSmeltStation(f1, true, "CopperBar", 2, "CopperBar", 2) };
            var evalMulti = AIShareClaims.EvaluateReportItemShare(regMulti, null, stMulti, "Claude", "CopperBar", nowMs, smeltOrderOn: false, null, null);
            int multiSum = 0; foreach (var (_, cnt) in evalMulti.OtherStationBacked) multiSum += cnt;
            var evalMultiTransit = AIShareClaims.EvaluateReportItemShare(regMulti, null, stMulti, "Claude", "CopperBar", nowMs, smeltOrderOn: false, null, null, peekTransit: (_, __, ___, ____) => 1);
            int multiTransitSum = 0; foreach (var (_, cnt) in evalMultiTransit.OtherStationBacked) multiTransitSum += cnt;

            Program.Check(
                uOff["CopperBar"].Out == 2 && uOff["CopperBar"].Pending == 2
                && uNoLoadOwn["CopperBar"].Out == 0 && uNoLoadOwn["CopperBar"].Pending == 0
                && evalMulti.Valid && evalMulti.UsableOut == 0 && evalMulti.UsablePending == 0 && multiSum == 4 && evalMulti.Count.OthersBacked == 4
                && evalMultiTransit.Valid && evalMultiTransit.UsableOut == 1 && evalMultiTransit.UsablePending == 0 && multiTransitSum == 3 && evalMultiTransit.Count.OthersBacked == 3,
                "9b-B4 T15-3. SmeltOrderOn OFF uses BackedAt only, never owns from load history, and preserves full multi-peer attribution sum with and without inProc");
        }

        // 4) B4-a + P9B2-7 #3: Shared single evaluation across mixed in-base + outside-base stations (evaluatedOut aligns smelt.usable & team.shared)
        //    and error consistency (smelt.usable omits item while evaluatedOut records Valid=false so team.shared prints 확정 못 함 instead of 0)
        {
            var reg = new ShareRegistry();
            reg.Publish(new SharePublish
            {
                Member = "Gemini", Index = 0, Source = "llm:g#1",
                Claims = new List<ShareClaim> { new ShareClaim { Item = "CopperBar", Count = 1 } },
            }, nowMs - 5000);
            reg.Publish(new SharePublish { Member = "Claude", Index = 1, Source = "llm:c#1" }, nowMs);
            var order = new SmeltOrderBook();
            order.NotePut("Gemini", fOut, "CopperBar", "CopperOre", 4, nowMs - 3000, per: 5);
            order.Signals["Gemini"] = HoldSig("Gemini", fOut, "CopperBar");
            Func<SmeltOrderEntry, SmeltLineState> stateOf = e => order.StateOf(e, m => reg.Get(m) != null);

            var outOnly = new List<ReportSmeltStation> { new ReportSmeltStation(fOut, false, "CopperBar", 4, "CopperBar", 2) };
            var uOutK1 = AIShareClaims.ComputeReportSmeltUsable(reg, null, outOnly, "Claude", nowMs, true, order, stateOf);
            // Mixed in-base (2 out public) + eligible outside-base (4 out, 2 pending, Gemini 4 out) with Gemini earlier claim 1:
            // Single shared evaluation yields usable [1,2] and Count.MineNow=1, MineWithComing=3, StockNow=6, Coming=2.
            var mixedInOut = new List<ReportSmeltStation>
            {
                new ReportSmeltStation(f1, true, "CopperBar", 2, "", 0),
                new ReportSmeltStation(fOut, false, "CopperBar", 4, "CopperBar", 2),
            };
            var mixedEvals = new Dictionary<string, ReportItemShare>(StringComparer.Ordinal);
            var uMixed = AIShareClaims.ComputeReportSmeltUsable(reg, null, mixedInOut, "Claude", nowMs, true, order, stateOf, evaluatedOut: mixedEvals);
            // Share calculation error (smeltOrderOn=true, order=null on base furnace): usable omits item AND evaluatedOut marks Valid=false
            var errEvals = new Dictionary<string, ReportItemShare>(StringComparer.Ordinal);
            var uErr = AIShareClaims.ComputeReportSmeltUsable(reg, null, new List<ReportSmeltStation> { new ReportSmeltStation(f1, true, "CopperBar", 2, "", 0) }, "Claude", nowMs, true, null, null, evaluatedOut: errEvals);
            string errSharedLine = AIShareBoard.SharedText("CopperBar", new ShareCount { StockNow = errEvals["CopperBar"].Stock.StationNow }, errEvals["CopperBar"].Stock.Detail, "", 0, 0, shareError: !errEvals["CopperBar"].Valid);
            Program.Check(
                mixedEvals.TryGetValue("CopperBar", out var mEv) && mEv.Valid
                && uMixed["CopperBar"].Out == 1 && uMixed["CopperBar"].Pending == 2
                && mEv.Count.StockNow == 6 && mEv.Count.Coming == 2 && mEv.Count.MineNow == 1 && mEv.Count.MineWithComing == 3
                && !uErr.ContainsKey("CopperBar") && errEvals.TryGetValue("CopperBar", out var eEv) && !eEv.Valid
                && errSharedLine.Contains("확정 못 함(몫 계산 오류)") && !errSharedLine.Contains("지금 0·다 나오면"),
                "9b-B4 T15-3b (P9B2-7). Mixed in-base+outside-base shares one evaluatedOut allocation between smelt.usable and team.shared, and share error yields 확정 못 함");
            // Without order lines for fOut (empty order book) -> excluded from usable ([0,0]) while TotalOut=4, TotalPending=2
            var emptyOrder = new SmeltOrderBook();
            var uOutNoLines = AIShareClaims.ComputeReportSmeltUsable(reg, null, outOnly, "Claude", nowMs, true, emptyOrder, e => emptyOrder.StateOf(e, m => reg.Get(m) != null));
            // With null order book -> excluded from usable ([0,0])
            var uOutNullOrder = AIShareClaims.ComputeReportSmeltUsable(reg, null, outOnly, "Claude", nowMs, true, null, null);
            // With SmeltOrderOn=false -> excluded from usable ([0,0])
            var uOutOrderOff = AIShareClaims.ComputeReportSmeltUsable(reg, null, outOnly, "Claude", nowMs, false, order, stateOf);

            Program.Check(
                uOutK1["CopperBar"].Out == 0 && uOutK1["CopperBar"].Pending == 1
                && uOutNoLines["CopperBar"].Out == 0 && uOutNoLines["CopperBar"].Pending == 0
                && uOutNullOrder["CopperBar"].Out == 0 && uOutNullOrder["CopperBar"].Pending == 0
                && uOutOrderOff["CopperBar"].Out == 0 && uOutOrderOff["CopperBar"].Pending == 0,
                "9b-B4 T15-4 (B4-a). Outside-base furnace applies K1 with order book (subtracting backed + earlier claim once) and excludes from usable when no order book/lines/off");
        }

        // 5) B4-b (HEAD decision): input -> in-process (myInProcess=1) -> output transition NEVER exceeds physical (outN, pending)
        {
            var reg = new ShareRegistry();
            reg.Publish(new SharePublish { Member = "Claude", Index = 0, Source = "llm:c#1" }, nowMs);
            reg.Publish(new SharePublish { Member = "Gemini", Index = 1, Source = "llm:g#1" }, nowMs);
            var order = new SmeltOrderBook();
            order.NotePut("Claude", f1, "CopperBar", "CopperOre", 2, nowMs - 4000, per: 5);
            order.Signals["Claude"] = HoldSig("Claude", f1, "CopperBar");
            Func<SmeltOrderEntry, SmeltLineState> stateOf = e => order.StateOf(e, m => reg.Get(m) != null);

            // Step 1 (입력): out=0, pending=2, myInProcess=0 -> [0, 2]
            var s1 = new List<ReportSmeltStation> { new ReportSmeltStation(f1, true, "", 0, "CopperBar", 2) };
            var u1 = AIShareClaims.ComputeReportSmeltUsable(reg, null, s1, "Claude", nowMs, true, order, stateOf, peekTransit: (k, it, p, o) => 0);
            // Step 2 (가공 중): out=0, pending=1, myInProcess=1 (Allocate assigns MineComing=2 > physical pending=1 -> clamped to [0, 1]!)
            var s2 = new List<ReportSmeltStation> { new ReportSmeltStation(f1, true, "", 0, "CopperBar", 1) };
            var u2 = AIShareClaims.ComputeReportSmeltUsable(reg, null, s2, "Claude", nowMs, true, order, stateOf, peekTransit: (k, it, p, o) => 1);
            // Step 2b (단독 1개 가공 중: out=0, pending=0, myInProcess=1 -> physical 0 -> not > 0!)
            var evZeroPhys = AIShareClaims.EvaluateReportItemShare(reg, null, new List<ReportSmeltStation> { new ReportSmeltStation(f1, true, "", 0, "", 0) }, "Claude", "CopperBar", nowMs, true, order, stateOf, peekTransit: (k, it, p, o) => 1);
            // Step 3 (출력): out=1, pending=1, myInProcess=0 -> [1, 1]
            var s3 = new List<ReportSmeltStation> { new ReportSmeltStation(f1, true, "CopperBar", 1, "CopperBar", 1) };
            var u3 = AIShareClaims.ComputeReportSmeltUsable(reg, null, s3, "Claude", nowMs, true, order, stateOf, peekTransit: (k, it, p, o) => 0);

            // Two-member in-process: Gemini put 1 first, Claude put 2 second; physical out=0, pending=2, myInProcess=1 -> Gemini keeps 1, Claude clamped to 1 ([0, 1])!
            var order2 = new SmeltOrderBook();
            order2.NotePut("Gemini", f1, "CopperBar", "CopperOre", 1, nowMs - 5000, per: 5);
            order2.NotePut("Claude", f1, "CopperBar", "CopperOre", 2, nowMs - 4000, per: 5);
            order2.Signals["Gemini"] = HoldSig("Gemini", f1, "CopperBar");
            order2.Signals["Claude"] = HoldSig("Claude", f1, "CopperBar");
            var s2m = new List<ReportSmeltStation> { new ReportSmeltStation(f1, true, "", 0, "CopperBar", 2) };
            var u2m = AIShareClaims.ComputeReportSmeltUsable(reg, null, s2m, "Claude", nowMs, true, order2, e => order2.StateOf(e, m => reg.Get(m) != null), peekTransit: (k, it, p, o) => 1);

            // Error case: smeltOrderOn=true with null order on base station -> error reported, item omitted (NEVER falls back to total [4,2]!)
            var errors = new List<string>();
            var uErr = AIShareClaims.ComputeReportSmeltUsable(reg, null, new List<ReportSmeltStation> { new ReportSmeltStation(f1, true, "CopperBar", 4, "CopperBar", 2) }, "Claude", nowMs, true, null, null, onError: (it, err) => errors.Add(it + ":" + err));

            Program.Check(
                u1["CopperBar"].Out == 0 && u1["CopperBar"].Pending == 2
                && u2["CopperBar"].Out == 0 && u2["CopperBar"].Pending == 1
                && evZeroPhys.UsableOut == 0 && evZeroPhys.UsablePending == 0
                && u3["CopperBar"].Out == 1 && u3["CopperBar"].Pending == 1
                && u2m["CopperBar"].Out == 0 && u2m["CopperBar"].Pending == 1
                && errors.Count == 1 && !uErr.ContainsKey("CopperBar"),
                "9b-B4 T15-5 (B4-b + error). Input->InProcess->Output never exceeds physical (out, pending) for 1 or 2 members, and share errors omit item without total fallback");
        }
    }

    static void CookComboFactsAndOrdering()
    {
        // 1. SumConfirmedBaseChestItems shared quota deduction across multiple chests
        var entries = new List<BaseChestHealInput>
        {
            new BaseChestHealInput { ItemId = "BombPepper", InChest = 5, Shared = true, BoardN = 5, MineUnseen = 0, SharedBudget = 7 },
            new BaseChestHealInput { ItemId = "BombPepper", InChest = 5, Shared = true, BoardN = 5, MineUnseen = 0, SharedBudget = 7 },
            new BaseChestHealInput { ItemId = "Mushroom", InChest = 4, Shared = true, BoardN = 4, MineUnseen = 0, SharedBudget = 0 },
            new BaseChestHealInput { ItemId = "HeartBerry", InChest = 6, Shared = false },
        };
        var summed = AIReportVitals.SumConfirmedBaseChestItems(entries);
        Program.Check(summed.Count == 2 && summed["BombPepper"] == 7 && summed["HeartBerry"] == 6 && !summed.ContainsKey("Mushroom"),
            "RW-COOK-1 SumConfirmedBaseChestItems deducts shared budget once across chests and drops zero-available items");

        // 2. CookField renders bag-only, chest-only, outpost chest, both, and empty without best
        string CookIng(CookFacts ck)
        {
            using var d = JsonDocument.Parse("{" + AIReportWorld.CookField(new ReportWorldFacts { Cook = ck }, s => s) + "}");
            var c = d.RootElement.GetProperty("cook");
            Program.Check(!c.TryGetProperty("best", out _), "RW-COOK-2a CookField omits best");
            return c.GetProperty("ingredients").GetString();
        }
        string ingNone = CookIng(new CookFacts());
        string ingBag = CookIng(new CookFacts { Ingredients = new List<(string, int)> { ("Mushroom", 4), ("HeartBerry", 2) } });
        string ingChest = CookIng(new CookFacts { BaseChestIngredients = new List<(string, int)> { ("BombPepper", 75), ("Mushroom", 56) }, BaseChestScope = "base" });
        string ingOutpost = CookIng(new CookFacts { BaseChestIngredients = new List<(string, int)> { ("Carrock", 9) }, BaseChestScope = "tile:40,-12" });
        string ingBoth = CookIng(new CookFacts
        {
            Ingredients = new List<(string, int)> { ("Mushroom", 4) },
            BaseChestIngredients = new List<(string, int)> { ("BombPepper", 75), ("Mushroom", 56) },
            BaseChestScope = "base",
        });
        Program.Check(ingNone == "없음"
            && ingBag == "HeartBerry 2, Mushroom 4"
            && ingChest == "상자: BombPepper 75, Mushroom 56"
            && ingOutpost == "전초기지 tile:40,-12 상자: Carrock 9"
            && ingBoth == "가방: Mushroom 4 / 상자: BombPepper 75, Mushroom 56",
            "RW-COOK-2 CookField formats empty, bag, main chest, outpost chest, and combined ingredients without best");

        // 3. BridgeJson serializes cook.bag, cook.chest, and cook.chest_base (sorted, positive-only, empty chest_base="")
        var wCook = new ReportWorldFacts
        {
            Cook = new CookFacts
            {
                HasOutput = true,
                Ingredients = new List<(string, int)> { ("Mushroom", 4), ("ZeroItem", 0), ("HeartBerry", 2) },
                BaseChestIngredients = new List<(string, int)> { ("Mushroom", 56), ("BombPepper", 75) },
                BaseChestScope = "tile:10,20",
            },
        };
        using var wCookDoc = JsonDocument.Parse(AIReportWorld.BridgeJson(wCook, s => s));
        var ckWire = wCookDoc.RootElement.GetProperty("cook");
        using var wEmptyDoc = JsonDocument.Parse(AIReportWorld.BridgeJson(new ReportWorldFacts { Cook = new CookFacts { BaseChestScope = "base" } }, s => s));
        var ckEmpty = wEmptyDoc.RootElement.GetProperty("cook");
        Program.Check(ckWire.GetProperty("has_output").GetBoolean()
            && ckWire.GetProperty("bag").GetRawText() == "[[\"HeartBerry\",2],[\"Mushroom\",4]]"
            && ckWire.GetProperty("chest").GetRawText() == "[[\"BombPepper\",75],[\"Mushroom\",56]]"
            && ckWire.GetProperty("chest_base").GetString() == "tile:10,20"
            && ckEmpty.GetProperty("bag").GetRawText() == "[]"
            && ckEmpty.GetProperty("chest").GetRawText() == "[]"
            && ckEmpty.GetProperty("chest_base").GetString() == "",
            "RW-COOK-3 BridgeJson serializes cook bag/chest/chest_base sorted and positive-only");

        // 4. goal_facts.second optional serialization on now and plan[]
        var plan = new AIPlanQueue();
        plan.Set("llm:test#1", new List<PlanStep>
        {
            new PlanStep("take", "BombPepper", 2),
            new PlanStep("cook", "BombPepper", 2, mode: "put", second: "GlowingTulipFlower"),
            new PlanStep("cook", "Mushroom", 1, mode: "put"),
        });
        var gf = new GoalFacts
        {
            Real = true, Do = "cook", Item = "BombPepper", Second = "GlowingTulipFlower", Mode = "put", Count = 2, Slot = -1,
            Plan = plan, Steps = AIReportGoal.StepsOf(plan),
        };
        var exp = AIReportFourZone.Render(new FourZoneInput { Goal = gf, Esc = s => s }).Exposure;
        using var gDoc = JsonDocument.Parse(AIReportGoal.BridgeJson(gf, s => s, exp));
        var gRoot = gDoc.RootElement;
        var gNow = gRoot.GetProperty("now");
        var gPlanNow = gRoot.GetProperty("plan_now");
        var gPlan = gRoot.GetProperty("plan");
        var planCookNow = new AIPlanQueue();
        planCookNow.Set("llm:test#2", new List<PlanStep>
        {
            new PlanStep("cook", "BombPepper", 2, mode: "put", second: "GlowingTulipFlower"),
            new PlanStep("cook", "Mushroom", 1, mode: "put"),
        });
        var gfDeferred = new GoalFacts { Plan = planCookNow, Steps = AIReportGoal.StepsOf(planCookNow) };
        var expDeferred = AIReportFourZone.Render(new FourZoneInput { Goal = gfDeferred, Esc = s => s }).Exposure;
        using var gDocDef = JsonDocument.Parse(AIReportGoal.BridgeJson(gfDeferred, s => s, expDeferred));
        var gPlanNowCook = gDocDef.RootElement.GetProperty("plan_now");
        Program.Check(gNow.GetProperty("second").GetString() == "GlowingTulipFlower"
            && !gPlanNow.TryGetProperty("second", out _)
            && gPlanNowCook.GetProperty("do").GetString() == "cook"
            && gPlanNowCook.GetProperty("item").GetString() == "BombPepper"
            && gPlanNowCook.GetProperty("second").GetString() == "GlowingTulipFlower"
            && gPlan.GetArrayLength() == 2
            && gPlan[0].GetProperty("second").GetString() == "GlowingTulipFlower"
            && !gPlan[1].TryGetProperty("second", out _),
            "RW-COOK-4 goal_facts BridgeJson serializes optional second on now, plan_now, and plan[] only when non-empty");

        // 5. CookPairBefore strict weak ordering (transitivity, 5-unit bucket, buff/distinct preference)
        var tuples = new (bool better, int gain, int buffs, bool distinct, int hunger, int count)[]
        {
            (true, 12, 0, false, 30, 5), // bucket 2, 0 buffs
            (true, 10, 2, true, 25, 3),  // bucket 2, 2 buffs -> beats (12, 0 buffs)
            (true, 14, 2, false, 35, 5), // bucket 2, 2 buffs, same ingredient -> loses to distinct
            (true, 15, 0, false, 30, 1), // bucket 3 -> beats bucket 2 even with 0 buffs
            (true, 4, 3, true, 20, 5),   // bucket 0
            (true, -1, 5, true, 50, 5),  // negative gain loses to non-negative gain
            (false, 20, 5, true, 60, 5), // better=false always last
        };
        bool Before((bool better, int gain, int buffs, bool distinct, int hunger, int count) x, (bool better, int gain, int buffs, bool distinct, int hunger, int count) y)
            => AIReportWorld.CookPairBefore(x.better, x.gain, x.buffs, x.distinct, x.hunger, x.count, y.better, y.gain, y.buffs, y.distinct, y.hunger, y.count);
        bool swoOk = true;
        for (int i = 0; i < tuples.Length; i++)
        {
            if (Before(tuples[i], tuples[i])) swoOk = false;
            for (int j = 0; j < tuples.Length; j++)
            {
                if (Before(tuples[i], tuples[j]) && Before(tuples[j], tuples[i])) swoOk = false;
                for (int k = 0; k < tuples.Length; k++)
                    if (Before(tuples[i], tuples[j]) && Before(tuples[j], tuples[k]) && !Before(tuples[i], tuples[k])) swoOk = false;
            }
        }
        Program.Check(swoOk
            && Before(tuples[1], tuples[0])   // buff beats +2 hunger within same 5-unit bucket
            && Before(tuples[1], tuples[2])   // distinct beats same-ingredient when buffs tie in same bucket
            && Before(tuples[3], tuples[1])   // higher 5-unit bucket beats lower bucket
            && Before(tuples[4], tuples[5])   // non-negative gain beats negative gain
            && Before(tuples[5], tuples[6]),  // better=true beats better=false
            "RW-COOK-5 CookPairBefore satisfies strict weak ordering and prefers buffs/distinct within 5-unit hunger gain buckets");
    }

    static void PromptOptCanDoAndEquipChecks()
    {
        // 1. IsGatherCandidate excludes gear/creatures/non-obtainables/cooked/smelt-only/crafted-placeables/non-stackable structures
        Program.Check(
            AIReportWorld.IsGatherCandidate(new GatherFilterFacts { ObjectType = AIChestSort.TypeNonUsable, ObjectTypeName = "NonUsable", IsStackable = true })
            && AIReportWorld.IsGatherCandidate(new GatherFilterFacts { ObjectType = AIChestSort.TypeNonUsable, ObjectTypeName = "NonUsable", IsStackable = false, IsPetEgg = true })
            && !AIReportWorld.IsGatherCandidate(new GatherFilterFacts { ObjectType = AIChestSort.TypeNonUsable, ObjectTypeName = "NonUsable", IsStackable = false })
            && !AIReportWorld.IsGatherCandidate(new GatherFilterFacts { ObjectType = AIChestSort.TypeNonUsable, ObjectTypeName = "NonUsable", IsStackable = true, IsSmeltOnly = true })
            && AIReportWorld.IsGatherCandidate(new GatherFilterFacts { ObjectType = AIChestSort.TypeEatable, ObjectTypeName = "Eatable", IsStackable = true })
            && !AIReportWorld.IsGatherCandidate(new GatherFilterFacts { ObjectType = AIChestSort.TypeEatable, ObjectTypeName = "Eatable", IsStackable = true, IsCookedFood = true })
            && AIReportWorld.IsGatherCandidate(new GatherFilterFacts { ObjectType = AIChestSort.TypePlaceable, ObjectTypeName = "PlaceablePrefab", IsSeed = true })
            && AIReportWorld.IsGatherCandidate(new GatherFilterFacts { ObjectType = AIChestSort.TypePlaceable, ObjectTypeName = "PlaceablePrefab", TileType = 1, HasCraftRecipe = false })
            && !AIReportWorld.IsGatherCandidate(new GatherFilterFacts { ObjectType = AIChestSort.TypePlaceable, ObjectTypeName = "PlaceablePrefab", TileType = 1, HasCraftRecipe = true })
            && !AIReportWorld.IsGatherCandidate(new GatherFilterFacts { ObjectType = AIChestSort.TypePlaceable, ObjectTypeName = "PlaceablePrefab", TileType = 0, IsSeed = false })
            && !AIReportWorld.IsGatherCandidate(new GatherFilterFacts { ObjectType = 100, ObjectTypeName = "Helm" })
            && !AIReportWorld.IsGatherCandidate(new GatherFilterFacts { ObjectType = 500, ObjectTypeName = "MiningPick" })
            && !AIReportWorld.IsGatherCandidate(new GatherFilterFacts { ObjectType = 900, ObjectTypeName = "Creature" })
            && !AIReportWorld.IsGatherCandidate(new GatherFilterFacts { ObjectType = 1000, ObjectTypeName = "NonObtainable" })
            && !AIReportWorld.IsGatherCandidate(new GatherFilterFacts { ObjectType = 1500, ObjectTypeName = "Critter" }),
            "PO-1. IsGatherCandidate filters non-gatherable items while keeping raw resources, natural blocks, seeds, and pet eggs");

        // 2. Structured craft / craft_short / craft_scope rendering in CanDoObject4Zone and CanDoField + CraftGroups readiness preference
        var w2 = new ReportWorldFacts
        {
            CanDo = new CanDoCoreFacts
            {
                CraftScope = "기지 안(본 기지): 가방·본 기지 공용 상자 가용 몫",
                CraftGroups = new List<CanDoCraftGroupFact>
                {
                    new CanDoCraftGroupFact
                    {
                        Where = "손",
                        Items = new List<CraftRecipeLine> { new CraftRecipeLine { Item = "Torch", Mats = { ("Wood", 1, 5) } } },
                        ShortItems = new List<string> { "WoodenWorkBench", "WoodBridge" },
                    },
                    new CanDoCraftGroupFact
                    {
                        Where = "IronAnvil",
                        ShortItems = new List<string> { "IronHelm", "IronBreastArmor" },
                    },
                },
            },
        };
        string j4 = AIReportWorld.CanDoObject4Zone(w2, canRecoverGrave: false, s => s);
        string jf = AIReportWorld.CanDoField(w2, canRecoverGrave: false, s => s);
        Program.Check(
            j4.Contains("\"craft\":{\"손\":[\"Torch: Wood 5/1\"]}")
            && !j4.Contains("\"IronAnvil\":[\"재료 부족:")
            && !j4.Contains("재료 부족:")
            && j4.Contains("\"craft_short\":{\"손\":[\"WoodenWorkBench\",\"WoodBridge\"],\"IronAnvil\":[\"IronHelm\",\"IronBreastArmor\"]}")
            && j4.Contains("\"craft_scope\":\"기지 안(본 기지): 가방·본 기지 공용 상자 가용 몫\"")
            && jf.Contains("\"craft\":{\"손\":[\"Torch: Wood 5/1\"]}")
            && jf.Contains("\"craft_short\":{\"손\":[\"WoodenWorkBench\",\"WoodBridge\"],\"IronAnvil\":[\"IronHelm\",\"IronBreastArmor\"]}")
            && jf.Contains("\"craft_scope\":\"기지 안(본 기지): 가방·본 기지 공용 상자 가용 몫\""),
            "PO-2. CanDoObject4Zone and CanDoField separate ready/pinned craft items from structured craft_short and emit craft_scope: " + j4);

        var prefRows = new List<(string, string, int)>
        {
            ("손", "Torch", 0),
            ("WoodenWorkBench", "Torch", 2),
            ("손", "WoodBridge", 1),
            ("WoodenWorkBench", "WoodBridge", 1),
        };
        var prefGroups = AIPlaces.CraftGroups(prefRows, 10, out _);
        Program.Check(
            prefGroups.Count == 2
            && prefGroups[0].where == "손" && prefGroups[0].items.Count == 1 && prefGroups[0].items[0] == "WoodBridge"
            && prefGroups[1].where == "WoodenWorkBench" && prefGroups[1].items.Count == 1 && prefGroups[1].items[0] == "Torch",
            "PO-2b. AIPlaces.CraftGroups prefers the station with higher readiness (2 > 1 > 0) and preserves first order on ties");

        // 3. EquipTypeMismatch message and AIReportGather wiring (AIInventory.CheckGoal runtime cases live in life-inventory-tests)
        string eqMsg = AIInventoryGoalForm.EquipTypeMismatch("CopperMiningPick");
        string gatherSrc = Src("AIReportGather.cs");
        Program.Check(
            eqMsg.Contains("CopperMiningPick") && eqMsg.Contains("hold(손에 들기)")
            && gatherSrc.Contains("F.Gather = FilterGatherItems(")
            && gatherSrc.Contains("group.ShortItems.Add(x)"),
            "PO-3. Equip tool mismatch points to hold and AIReportGather wires gather filter + 2-tier craft");

        // 4. ExploreCanDoRules truth table, invalidation, and CanDoObject4Zone explore/explore_note rendering
        Program.Check(
            ExploreCanDoRules.Evaluate(walkOpen: true, canDig: false, noTargetStillValid: false, out string eNote1) && eNote1 == ""
            && ExploreCanDoRules.Evaluate(walkOpen: false, canDig: true, noTargetStillValid: false, out string eNote2) && eNote2 == ""
            && !ExploreCanDoRules.Evaluate(walkOpen: false, canDig: false, noTargetStillValid: false, out string eNote3) && eNote3 == ExploreCanDoRules.NoteNoWalkNoTool
            && !ExploreCanDoRules.Evaluate(walkOpen: false, canDig: true, noTargetStillValid: true, out string eNote4) && eNote4 == ExploreCanDoRules.NoteRecentNoTarget
            && !ExploreCanDoRules.Evaluate(walkOpen: true, canDig: true, noTargetStillValid: true, out string eNote5) && eNote5 == ExploreCanDoRules.NoteRecentNoTarget,
            "PO-4a. ExploreCanDoRules evaluates walkOpen/canDig/noTargetStillValid combinations accurately");

        Program.Check(
            ExploreCanDoRules.IsRecentNoTargetValid(true, 10, 10, 5, 2, 20, 15, 10, 5, 2, 20)
            && !ExploreCanDoRules.IsRecentNoTargetValid(false, 10, 10, 5, 2, 20, 10, 10, 5, 2, 20)
            && !ExploreCanDoRules.IsRecentNoTargetValid(true, 10, 10, 5, 2, 20, 19, 10, 5, 2, 20)
            && !ExploreCanDoRules.IsRecentNoTargetValid(true, 10, 10, 5, 2, 20, 10, 10, 6, 2, 20)
            && !ExploreCanDoRules.IsRecentNoTargetValid(true, 10, 10, 5, 2, 20, 10, 10, 5, 3, 20)
            && !ExploreCanDoRules.IsRecentNoTargetValid(true, 10, 10, 5, 2, 20, 10, 10, 5, 2, 25)
            && !ExploreCanDoRules.IsRecentNoTargetValid(true, 10, 10, 5, 2, 20, 10, 10, 5, 2, 10),
            "PO-4b. ExploreCanDoRules.IsRecentNoTargetValid invalidates on distance >8, mapRev/edgeVer change, or any mining damage change");

        var wExpFalse = new ReportWorldFacts { CanDo = new CanDoCoreFacts { CanExplore = false, ExploreNote = ExploreCanDoRules.NoteNoWalkNoTool } };
        var wExpTrue = new ReportWorldFacts { CanDo = new CanDoCoreFacts { CanExplore = true, ExploreNote = "ignored when true" } };
        string jExpFalse = AIReportWorld.CanDoObject4Zone(wExpFalse, canRecoverGrave: false, AIReportStock.Esc);
        string jExpTrue = AIReportWorld.CanDoObject4Zone(wExpTrue, canRecoverGrave: false, AIReportStock.Esc);
        Program.Check(
            jExpFalse.Contains("\"explore\":false,\"explore_note\":\"") && jExpFalse.Contains("벽을 팔 수도 없음")
            && jExpTrue.Contains("\"explore\":true,") && !jExpTrue.Contains("\"explore_note\":"),
            "PO-4c. CanDoObject4Zone emits explore:false + explore_note when false and omits explore_note when true");
    }
}
