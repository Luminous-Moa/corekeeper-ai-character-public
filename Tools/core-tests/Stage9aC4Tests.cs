// Stage9aC4Tests — parity, immutability, and cleanup tests for FitTeamFacts/TeamBudgetMetrics,
// CookMemPotFact.SeenUnix, FarmFacts.FixNotes, BagTidyDraft, GoalFacts.PlanShort,
// ExpeditionObsFact.LimitOwnerError, StockBaseFacts, MakeStationFact, Esc/Ago, and removed dead code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class Stage9aC4Tests
{
    static string Esc(string s) => TestReportInputs.Esc(s);
    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    public static void Run()
    {
        FitTeamFactsBudgetImmutabilityAndPutStation();
        CookMemPotSeenUnixAndAgo();
        FarmFactsFixNotesAndNullPath();
        SmallValueDtos();
        MakeStationFactBranches();
        RemovedFieldsDeadCodeEscAndLineGuards();
    }

    static void FitTeamFactsBudgetImmutabilityAndPutStation()
    {
        // TeamFacts keeps budget char counts out in TeamBudgetMetrics; FitTeam wrapper and TeamText are gone.
        Program.Check(typeof(TeamFacts).GetField("BaseChars") == null && typeof(TeamFacts).GetProperty("BaseChars") == null
            && typeof(TeamFacts).GetField("MembersChars") == null && typeof(TeamFacts).GetProperty("MembersChars") == null
            && typeof(TeamFacts).GetField("SharedChars") == null && typeof(TeamFacts).GetProperty("SharedChars") == null
            && typeof(AIShareBoard).GetMethod("FitTeam") == null
            && typeof(AIShareBoard).GetMethod("ReadUsable") == null,
            "C4-1 TeamFacts separates TeamBudgetMetrics and removes FitTeam/ReadUsable");

        // Prepare inputs with main base + two outposts + button station + waiting + no-way chest + tags
        var bases = new List<ShareBase>
        {
            new ShareBase("base", true, -80, 30),
            new ShareBase("tile:100,0", false, 100, 0),
            new ShareBase("tile:-60,0", false, -60, 0),
        };
        var b = new ShareBoard();
        var fMain = new BoardStation { Key = "station:Furnace@-79,29", Kind = "Furnace", X = -79, Y = 29, Process = true, StateKnown = true, SeenMs = 1, StateMs = 1, Visible = true };
        var fNear = new BoardStation { Key = "station:Furnace@101,1", Kind = "Furnace", X = 101, Y = 1, Process = true, StateKnown = true, SeenMs = 1, StateMs = 1, Visible = true };
        var fFar = new BoardStation { Key = "station:Furnace@-61,2", Kind = "Furnace", X = -61, Y = 2, Process = true, StateKnown = true, SeenMs = 1, StateMs = 1, Visible = true };
        var kFar = new BoardStation { Key = "station:Kiln@-58,3", Kind = "Kiln", X = -58, Y = 3, Process = true, StateKnown = true, SeenMs = 1, StateMs = 1, Visible = true };
        b.PutStation(fMain); b.PutStation(fNear); b.PutStation(fFar); b.PutStation(kFar);
        var mine = new HashSet<string>(b.Stations.Keys, StringComparer.Ordinal);
        var rows = AIShareBoard.BaseRows(b, mine, bases, 95, 0, null, "Claude", 10);

        // Add button row + waiting names + tag on copies to verify input immutability across repeated tight-budget calls
        var btnRow = new TeamBaseRow
        {
            Kind = "WoodenWorkBench",
            Button = true,
            Base = "본 기지",
            Items = new List<TeamBaseItem>
            {
                new TeamBaseItem { Key = "station:WoodenWorkBench@-78,29", X = -78, Y = 29, Mine = true, Tag = "[제작]", Waiting = new List<string> { "Gemini" } },
            },
        };
        rows.Insert(1, btnRow);
        rows[0].Items[0].Waiting = new List<string> { "Grok" };
        rows[0].Items[0].Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperOre"] = 5 };

        var members = new List<BoardMember>
        {
            new BoardMember { Name = "Gemini", Index = 1, Goal = "구리 캐기", Now = "1/2 gather CopperOre 10", Builds = new List<string> { "Furnace 놓기", "Kiln 놓기" }, Waiting = "CopperBar 2", Claims = "CopperBar 4", Where = "기지 3칸" },
        };
        var shared = new List<TeamSharedRow>
        {
            new TeamSharedRow { Item = "Wood", Related = false, Text = "Wood — 지금 20 | 내가 쓸 수 있는 수 지금 20·다 나오면 20" },
            new TeamSharedRow { Item = "CopperBar", Related = true, Text = "CopperBar — 지금 5 | 내가 쓸 수 있는 수 지금 5·다 나오면 5" },
        };

        var owed = new List<TeamOwedFact> { new TeamOwedFact { Item = "Wood", Count = 2, ForMember = "Gemini" } };
        // Measure full length first, then test exact baseBudget = full - 1 boundary twice on same input objects
        var fullFacts = AIShareBoard.FitTeamFacts(members, rows, shared, owed, out var fullM, 900, 100000, 600);
        int fullBase = fullM.BaseChars;
        var cut1 = AIShareBoard.FitTeamFacts(members, rows, shared, owed, out var cutM1, 100, fullBase - 1, 40);
        var cut2 = AIShareBoard.FitTeamFacts(members, rows, shared, owed, out var cutM2, 100, fullBase - 1, 40);
        string json1 = AIShareBoard.RenderTeamJson(cut1, Esc);
        string json2 = AIShareBoard.RenderTeamJson(cut2, Esc);

        const string expectedCutJson = "\"team\":{\"members\":[{\"name\":\"Gemini\",\"where\":\"기지 3칸\",\"omitted\":\"goal,now,builds,waiting,claims\"}],\"base\":[\"[본 기지] Furnace 1개: station:Furnace@-79,29 빔 기다리는 계획 1(Grok)\",\"[본 기지] WoodenWorkBench 1개 바로 씀(좌표는 places)\",\"[전초기지 tile:100,0] Furnace 1개: station:Furnace@101,1 빔\",\"[전초기지 tile:-60,0] Furnace 1개: station:Furnace@-61,2 빔\",\"[전초기지 tile:-60,0] Kiln 1개: station:Kiln@-58,3 빔\"],\"shared\":[],\"mine_owed\":\"가방에 남의 몫 Wood 2(Gemini) — 기지 공용 상자에 맡길 것\"}";
        const string expectedCutDropped = "shared:Wood,shared:CopperBar,members.claims:Gemini,members.builds:Gemini,members.waiting:Gemini,members.now:Gemini,members.goal:Gemini,base.coords:WoodenWorkBench";

        Program.Check(json1 == expectedCutJson
            && json1 == json2
            && string.Join(",", cut1.Dropped) == expectedCutDropped
            && cutM1.BaseChars == cutM2.BaseChars && cutM1.MembersChars == cutM2.MembersChars && cutM1.SharedChars == cutM2.SharedChars
            && cut1.Dropped.SequenceEqual(cut2.Dropped)
            && !btnRow.NoCoords && btnRow.Base == "본 기지" && btnRow.Items[0].Tag == "[제작]" && btnRow.Items[0].Waiting.SequenceEqual(new[] { "Gemini" })
            && rows.Count == 5 && rows[0].Base == "본 기지" && rows[0].Items[0].Waiting.SequenceEqual(new[] { "Grok" }) && rows[0].Items[0].Items["CopperOre"] == 5
            && members[0].Claims == "CopperBar 4" && members[0].Builds.Count == 2 && members[0].Omitted.Count == 0
            && shared.Count == 2,
            $"C4-2 FitTeamFacts matches fixed mixed-budget JSON/drop order and leaves inputs unmutated across repeated calls: {json1}");

        // Exact baseBudget = full - 1 boundary on two outposts: drops farthest outpost whole, keeps ShownByKind vs ShownIds distinct
        var outRows = AIShareBoard.BaseRows(b, mine, bases, 95, 0, null, "Claude", 10);
        AIShareBoard.FitTeamFacts(null, outRows, null, null, out var outFullM, 900, 100000, 600);
        var dropFar = AIShareBoard.FitTeamFacts(null, outRows, null, null, out var dropFarM, 900, outFullM.BaseChars - 1, 600);
        string dropFarJson = AIShareBoard.RenderTeamJson(dropFar, Esc);
        const string expectedDropFarJson = "\"team\":{\"members\":[],\"base\":[\"[본 기지] Furnace 1개: station:Furnace@-79,29 빔\",\"[전초기지 tile:100,0] Furnace 1개: station:Furnace@101,1 빔\"],\"shared\":[]}";
        Program.Check(dropFarJson == expectedDropFarJson
            && string.Join(",", dropFar.Dropped) == "base.outpost:전초기지 tile:-60,0"
            && dropFar.HasShownId("station:Furnace@-79,29") && dropFar.HasShownId("station:Furnace@101,1")
            && !dropFar.HasShownId("station:Furnace@-61,2") && !dropFar.HasShownId("station:Kiln@-58,3")
            && dropFar.ShownByKind["Furnace"].Contains("station:Furnace@-61,2")
            && dropFar.ShownByKind["Kiln"].Contains("station:Kiln@-58,3"),
            $"C4-3 FitTeamFacts baseBudget=full-1 drops farthest outpost whole, matches fixed literal JSON, and keeps ShownByKind distinct from ShownIds: {dropFarJson}");

        // Drop all outposts -> main base drops "[본 기지] " prefix; HeadLines .Length+3 deducted before rows
        var dropAll = AIShareBoard.FitTeamFacts(null, outRows, null, null, out _, 900, dropFarM.BaseChars - 1, 600);
        const string expectedDropAllJson = "\"team\":{\"members\":[],\"base\":[\"Furnace 1개: station:Furnace@-79,29 빔\"],\"shared\":[]}";
        Program.Check(AIShareBoard.RenderTeamJson(dropAll, Esc) == expectedDropAllJson
            && string.Join(",", dropAll.Dropped) == "base.outpost:전초기지 tile:-60,0,base.outpost:전초기지 tile:100,0",
            "C4-4 dropping final outpost removes main-base prefix byte-identically");

        string headLine = "본 기지 상자: 빈 상자 8";
        var withHead = AIShareBoard.FitTeamFacts(null, outRows, null, null, out var headM, 900, outFullM.BaseChars + headLine.Length + 2, 600, new[] { new TeamChestHeadFact { Counted = true, Empty = 8 } });
        var withHeadBase = AIShareBoard.RenderBaseLines(withHead);
        Program.Check(withHeadBase[0] == headLine && withHead.Dropped.Contains("base.outpost:전초기지 tile:-60,0")
            && headM.BaseChars == AIShareBoard.MeasureTeam(withHead).BaseChars,
            "C4-5 HeadLines (.Length+3) deducted from baseBudget before fitting rows and reflected in TeamBudgetMetrics");

        // ShareBoard.PutStation contract: old.StateKnown && (!s.StateKnown || old.StateMs > s.StateMs)
        var pb = new ShareBoard();
        pb.PutStation(new BoardStation { Key = "station:Furnace@1,1", Kind = "Furnace", X = 1, Y = 1, Process = true, StateKnown = true, StateMs = 5000, SeenMs = 5000, SeenBy = "Claude", OutputItem = "CopperBar", OutputN = 4 });
        pb.PutStation(new BoardStation { Key = "station:Furnace@1,1", Kind = "Furnace", X = 1, Y = 1, Process = true, StateKnown = false, SeenMs = 6000, SeenBy = "Gemini" });
        pb.PutStation(new BoardStation { Key = "station:Furnace@1,1", Kind = "Furnace", X = 1, Y = 1, Process = true, StateKnown = true, StateMs = 4000, SeenMs = 7000, SeenBy = "Grok", OutputItem = "CopperBar", OutputN = 1 });
        var keptSt = pb.Stations["station:Furnace@1,1"];
        Program.Check(keptSt.StateKnown && keptSt.StateMs == 5000 && keptSt.OutputN == 4 && keptSt.SeenMs == 7000 && keptSt.SeenBy == "Grok",
            "C4-6 ShareBoard.PutStation preserves newer StateKnown/StateMs while advancing SeenMs/SeenBy");
    }

    static void CookMemPotSeenUnixAndAgo()
    {
        Program.Check(typeof(CookMemPotFact).GetField("AgoText") == null && typeof(CookMemPotFact).GetProperty("AgoText") == null,
            "C4-7 CookMemPotFact.AgoText removed");

        var w = new ReportWorldFacts
        {
            Unix = 10000,
            Cook = new CookFacts
            {
                MemPots = new List<CookMemPotFact>
                {
                    new CookMemPotFact { X = 1, Y = 2, SeenUnix = 9955, Last = new PotLook { Id = "CookingPot", X = 1, Y = 2, Dist = 3f, OutId = "CookedSoup", OutN = 1 } },
                    new CookMemPotFact { X = 3, Y = -4, SeenUnix = 9700, Avoid = new PotUse { Kind = PotUseKind.Avoid, Cooking = true, By = "Grok" } },
                    new CookMemPotFact { X = 5, Y = 6, SeenUnix = 2800, Last = new PotLook { Id = "CookingPot", X = 5, Y = 6, Dist = 12.5f, InA = "HeartBerry", NA = 1, InB = "Mushroom", NB = 1, TimeLeft = 7f } },
                    new CookMemPotFact { X = 7, Y = 8, SeenUnix = 10015, Last = new PotLook { Id = "CookingPot", X = 7, Y = 8, Dist = 1f } },
                },
            },
        };
        string cook = AIReportWorld.CookField(w, Esc);
        const string expectedCook = "\"cook\":{\"pots\":\"(1,2) 화면 밖, 45초 전에 봄: CookingPot (1,2) 3.0칸: 입력 [빈 칸, 빈 칸], 출력 CookedSoup 1; (3,-4) 화면 밖, 5분 전에 봄: 상태 모름 — Grok가 요리 중; (5,6) 화면 밖, 2시간 전에 봄: CookingPot (5,6) 12.5칸: 입력 [HeartBerry 1, Mushroom 1], 출력 빈 칸, 요리 중(이번 접시 7초 남음); (7,8) 화면 밖, -15초 전에 봄: CookingPot (7,8) 1.0칸: 입력 [빈 칸, 빈 칸], 출력 빈 칸\",\"ingredients\":\"없음\",\"best\":\"없음\"}";
        Program.Check(cook == expectedCook, $"C4-8 CookField renders SeenUnix past/future seconds byte-identically: {cook}");
    }

    static void FarmFactsFixNotesAndNullPath()
    {
        var wBoth = new ReportWorldFacts
        {
            Unix = 1000,
            Farm = new FarmFacts
            {
                Plots = 9,
                InView = 9,
                Empty = 3,
                PlanText = "밭 계획 9칸: HeartBerrySeed 6칸",
                FixNotes = new[] { "바닥 고르기 칸 (1,2)에 물이 차 메우지 않음", "밭 구덩이를 메울 땅 블록이 가방에도 기지 상자에도 없음" },
            },
        };
        string farmBoth = AIReportWorld.FarmField(wBoth, Esc);
        const string expectedPlan = "\"plan\":\"밭 계획 9칸: HeartBerrySeed 6칸 · 바닥 고르기 칸 (1,2)에 물이 차 메우지 않음 · 밭 구덩이를 메울 땅 블록이 가방에도 기지 상자에도 없음\"";
        Program.Check(farmBoth.Contains(expectedPlan) && farmBoth.IndexOf("물이 차 메우지 않음", StringComparison.Ordinal) == farmBoth.LastIndexOf("물이 차 메우지 않음", StringComparison.Ordinal),
            $"C4-9 FarmFacts.FixNotes renders once without duplication: {farmBoth}");

        var wNotesOnly = new ReportWorldFacts { Unix = 1000, Farm = new FarmFacts { PlanText = "", FixNotes = new[] { "메모 단독" } } };
        var wNoNotes = new ReportWorldFacts { Unix = 1000, Farm = new FarmFacts { PlanText = "밭 계획 6칸", FixNotes = Array.Empty<string>() } };
        Program.Check(AIReportWorld.FarmField(wNotesOnly, Esc).Contains("\"plan\":\"메모 단독\"")
            && AIReportWorld.FarmField(wNoNotes, Esc).Contains("\"plan\":\"밭 계획 6칸\"}"),
            "C4-10 FarmField handles FixNotes-only and empty-FixNotes cleanly");

        // Farm == null production capture helper copies FixNotes once, isolates mutation, and renders note exactly once.
        var nullScanNotes = new List<string> { "바닥 고르기 칸 (1,2)에 물이 차 메우지 않음" };
        var nullScanFarm = FarmFacts.FromNullScan(2, 1, true, "밭 계획 6칸", nullScanNotes, null);
        nullScanNotes.Clear();
        string nullScanField = AIReportWorld.FarmField(new ReportWorldFacts { Unix = 1000, Farm = nullScanFarm }, Esc);
        const string expectedNullScanField = "\"farm\":{\"plots\":0,\"in_view\":0,\"empty\":0,\"growing\":0,\"dry\":0,\"ripe\":0,\"next_ripe_s\":-1,\"seeds\":\"없음\",\"seeds_in_chests\":2,\"hoe\":\"None\",\"water_can\":\"None\",\"water_known\":1,\"plan\":\"밭 계획 6칸 · 바닥 고르기 칸 (1,2)에 물이 차 메우지 않음\"}";

        string bpFarm = Src("AIBasePlan.Farm.cs");
        string worldFactsSrc = Src("AIReportWorld.Facts.cs");
        Program.Check(nullScanField == expectedNullScanField
            && nullScanField.IndexOf("물이 차 메우지 않음", StringComparison.Ordinal) == nullScanField.LastIndexOf("물이 차 메우지 않음", StringComparison.Ordinal)
            && bpFarm.Contains("public static string FarmReportText()")
            && bpFarm.Contains("AIFarmGroundFixRun.ReportPart(rec, null)")
            && worldFactsSrc.Contains("FarmFacts.CopyFixNotes(f.FarmFixNotes)")
            && worldFactsSrc.Contains("FarmFacts.FromNullScan("),
            $"C4-11 FarmFacts.FromNullScan renders note exactly once and strips notes on both Farm!=null and Farm==null paths: {nullScanField}");
    }

    static void SmallValueDtos()
    {
        // 1. BagTidyDraft.{BagRows, SoonRows}
        Program.Check(typeof(BagTidyDraft).GetField("BagLine") == null && typeof(BagTidyDraft).GetField("SoonLine") == null,
            "C4-12 BagTidyDraft removes BagLine/SoonLine string fields");
        var srcBag = new List<AIBagTidy.Row> { new AIBagTidy.Row { Item = "Mushroom", N = 4, To = "[음식] -2,1", Word = "음식" } };
        var srcSoon = new List<AIBagTidy.Row> { new AIBagTidy.Row { Item = "Torch", N = 5, To = "[설치물] -1,2", Word = "횃불" } };
        var draft = new BagTidyDraft
        {
            HasTidyAsk = true,
            ShowBag = true,
            BagRows = BagTidyDraft.CopyRows(srcBag),
            ShowSoon = true,
            SoonRows = BagTidyDraft.CopyRows(srcSoon),
        };
        srcBag[0].N = 999; srcBag.Clear();
        srcSoon[0].Item = "Mutated"; srcSoon.Clear();
        string tidyJson = AIReportGear.BagTidyJson(draft, null, Esc);
        const string expectedTidy = "\"tidy_ask\":{\"bag\":\"Mushroom 4→[음식] -2,1 (음식)\",\"soon\":\"Torch 5→[설치물] -1,2 (횃불)\"},";
        Program.Check(tidyJson == expectedTidy, $"C4-13 BagTidyDraft deep-copies structured rows and renders exact tidy_ask JSON: {tidyJson}");

        // 2. GoalFacts.PlanShort (PlanShortFacts)
        var pw = new PlanWorld
        {
            Craft = (item, where) => item == "Torch" ? new PlanCraftCost { OutPerCall = 1, Costs = new List<(string, int)> { ("Wood", 5) } } : null,
        };
        var walk = AIPlanMaterials.Walk(new List<PlanStep> { new PlanStep("craft", "Torch", 2) }, pw, 0);
        var shortFacts = PlanShortFacts.FromWalk(walk);
        walk.Direct.Clear();
        walk.DirectByItem.Clear();
        const string expectedShort = "계획 재료 부족 예상: Wood 10 모자람(1단계 craft Torch 2: 0/10 — 가방 0, 제작대 10칸 안 상자 0).";
        var q = new AIPlanQueue();
        q.Set("llm:a#1", new List<PlanStep> { new PlanStep("craft", "Torch", 2) });
        var gf = new GoalFacts { Plan = q, Orders = new AIHostOrders(), PlanShort = shortFacts };
        var gfSnap = GoalFacts.CloneSnapshot(gf);
        string fourZoneJson = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Goal = gfSnap, Esc = Esc }).ReportJson;
        Program.Check(shortFacts != null && shortFacts.DirectByItem.Count == 1 && shortFacts.DirectByItem[0] == ("Wood", 10)
            && AIPlanMaterials.FormatShort(shortFacts) == expectedShort
            && fourZoneJson.Contains($"\"short\":\"{Esc(expectedShort)}\""),
            $"C4-14 GoalFacts.PlanShort stores immutable PlanShortFacts and renders exact plan.short: {fourZoneJson}");

        // 3. ExpeditionObsFact.LimitOwnerError (enum + orderId)
        var expNone = new ExpeditionObsFact("1,2", 100, null, null, LimitOwnerErrorKind.None, 0);
        var expAmb = new ExpeditionObsFact("1,2", 100, null, null, LimitOwnerErrorKind.AmbiguousOrder, -1);
        var expChg = new ExpeditionObsFact("1,2", 100, null, null, LimitOwnerErrorKind.CannotChangeExplicit, 7);
        Program.Check(!AIReportObs.ExpeditionField(expNone, true, Esc).Contains("limit_error")
            && AIReportObs.ExpeditionField(expAmb, true, Esc).Contains("\"limit_error\":\"명시 상한의 원래 부탁을 확정하지 못함. max_order와 따르는 원부탁을 상위가 다시 지정해야 함\"")
            && AIReportObs.ExpeditionField(expChg, true, Esc).Contains("\"limit_error\":\"같은 원부탁의 사용자 명시 상한을 새 계획만으로 변경할 수 없음\"")
            && expChg.LimitOwnerOrderId == 7,
            "C4-15 ExpeditionObsFact stores LimitOwnerErrorKind + orderId and renders exact limit_error");

        // 4. StockBaseFacts.{HasWhere, MainSet, MainX, MainY, MainBy}
        Program.Check(typeof(StockBaseFacts).GetField("Where") == null && typeof(StockBaseFacts).GetProperty("Where") == null,
            "C4-16 StockBaseFacts.Where removed");
        string baseNull = AIReportStock.BaseJson(null, Esc);
        string baseEmpty = AIReportStock.BaseJson(new ReportStockFacts(), Esc);
        string baseDefault = AIReportStock.BaseJson(new ReportStockFacts { Base = new StockBaseFacts { HasWhere = true, MainSet = false, MainX = 0, MainY = 0, MainBy = "", Distance = 4 } }, Esc);
        string baseHost = AIReportStock.BaseJson(new ReportStockFacts { Base = new StockBaseFacts { HasWhere = true, MainSet = true, MainX = -5, MainY = 10, MainBy = "", Distance = 2 } }, Esc);
        string baseNamed = AIReportStock.BaseJson(new ReportStockFacts { Base = new StockBaseFacts { HasWhere = true, MainSet = true, MainX = 12, MainY = -3, MainBy = "Alice", Distance = 8 } }, Esc);
        Program.Check(baseNull == "\"base\":{\"where\":\"\",\"distance\":0}"
            && baseEmpty == "\"base\":{\"where\":\"\",\"distance\":0}"
            && baseDefault == "\"base\":{\"where\":\"코어 구역 귀환 지점 (0,0), 기본값\",\"distance\":4}"
            && baseHost == "\"base\":{\"where\":\"(-5,10), 호스트가 정함\",\"distance\":2}"
            && baseNamed == "\"base\":{\"where\":\"(12,-3), Alice가 정함\",\"distance\":8}",
            $"C4-17 StockBaseFacts preserves empty where for null/empty facts and renders captured main base: {baseNull} | {baseDefault} | {baseHost} | {baseNamed}");
    }

    static void MakeStationFactBranches()
    {
        var bar = new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
        var tin = new SmeltRecipe("TinBar", "TinOre", 5, 4f);

        // Out-of-view completed
        var doneV = new SmeltView { Key = "station:Furnace@1,0", Station = "Furnace", InputItem = "CopperOre", InputN = 10, OutputItem = "", OutputN = 0, TimerLeft = 4f, Visible = false, SeenUnix = 900 };
        var doneF = AIReportWorld.MakeStationFact(doneV.Key, 1, 0, doneV, bar, null, 1000, true);

        // Output blocked
        var blkV = new SmeltView { Key = "station:Furnace@2,0", Station = "Furnace", InputItem = "TinOre", InputN = 15, OutputItem = "CopperBar", OutputN = 2, TimerLeft = 2f, Visible = false, SeenUnix = 900 };
        var blkF = AIReportWorld.MakeStationFact(blkV.Key, 2, 0, blkV, tin, null, 1000, true);

        // Visible timer hidden (stalled)
        var hidV = new SmeltView { Key = "station:Furnace@3,0", Station = "Furnace", InputItem = "CopperOre", InputN = 10, OutputItem = "", OutputN = 0, TimerLeft = -1f, Visible = true, SeenUnix = 1000 };
        var hidF = AIReportWorld.MakeStationFact(hidV.Key, 3, 0, hidV, bar, null, 1000, true);

        // MidpointRounding.AwayFromZero (2.5 -> 3) and sub-half (0.3 -> 0, DoneEst=false)
        var halfV = new SmeltView { Key = "station:Furnace@4,0", Station = "Furnace", InputItem = "CopperOre", InputN = 5, OutputItem = "", OutputN = 0, TimerLeft = 2.5f, Visible = true, SeenUnix = 1000 };
        var halfF = AIReportWorld.MakeStationFact(halfV.Key, 4, 0, halfV, bar, null, 1000, true);
        var subV = new SmeltView { Key = "station:Furnace@5,0", Station = "Furnace", InputItem = "CopperOre", InputN = 5, OutputItem = "", OutputN = 0, TimerLeft = 0.3f, Visible = true, SeenUnix = 1000 };
        var subF = AIReportWorld.MakeStationFact(subV.Key, 5, 0, subV, bar, null, 1000, true);

        Program.Check(doneF.DoneEst && doneF.LeftSeconds == 0 && doneF.OutNow == 2 && doneF.OutItem == "CopperBar" && doneF.Pending == 0 && !doneF.Stalled
            && blkF.Stalled && !blkF.DoneEst && blkF.LeftSeconds == -1 && blkF.OutNow == 2 && blkF.Pending == 3
            && hidF.Stalled && !hidF.DoneEst && hidF.LeftSeconds == -1 && hidF.Pending == 2
            && !halfF.DoneEst && !halfF.Stalled && halfF.LeftSeconds == 3
            && !subF.DoneEst && !subF.Stalled && subF.LeftSeconds == 0,
            "C4-18 MakeStationFact preserves out-of-view completion, output-blocked, timer-hidden stall, and AwayFromZero rounding");
    }

    static void RemovedFieldsDeadCodeEscAndLineGuards()
    {
        Program.Check(typeof(FirstRepairSnapshot).GetField("Why") == null
            && typeof(ReportStockFacts).GetField("PlanShort") == null
            && typeof(StockStationRow).GetField("HasTile") == null
            && typeof(ReportVitalsFacts).GetField("Slim") == null
            && typeof(SmeltStationFact).GetField("StationId") == null
            && typeof(AIBagTidy).GetField("MoveHint") == null,
            "C4-19 A-D1 five removed fields and F1-33 MoveHint are absent");

        Program.Check(!Src("AIShare.BagTidy.cs").Contains("AskKindsSig")
            && !Src("AIShare.Shares.cs").Contains("UsableReadOnly")
            && !Src("AICook.Facts.cs").Contains("초 전")
            && Src("AIPlanReport.cs").Contains("private static string Esc(string s) => AIReportStock.Esc(s);"),
            "C4-20 dead helpers AskKindsSig/UsableReadOnly and duplicate Cook Ago removed; AIPlanReport.Esc delegates to AIReportStock.Esc");

        Program.Check(AIReportStock.Esc("a\tb\rc\nd\u0001e") == "a b c d e"
            && AIReportStock.Esc("x\\\"y") == "x\\\\\\\"y"
            && AIReportStock.Ago(1000, 1045) == "45초 전"
            && AIReportStock.Ago(1000, 985) == "-15초 전"
            && AIReportStock.Ago(1000, 1300) == "5분 전"
            && AIReportStock.Ago(1000, 8200) == "2시간 전",
            "C4-21 AIReportStock.Esc replaces control chars including tab with space and AIReportStock.Ago preserves negative future seconds");

        int combatLf = Src("AICombat.cs").Count(c => c == '\n');
        int smeltLf = Src("AISmelt.cs").Count(c => c == '\n');
        Program.Check(combatLf <= 2250 && smeltLf <= 1968,
            $"C4-22 line guards hold (AICombat.cs={combatLf}<=2250, AISmelt.cs={smeltLf}<=1968)");
    }
}
