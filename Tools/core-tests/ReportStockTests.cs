// ReportStockTests (RG4) — verifies Core/AIReportStock value renderers, body.stock v2 JSON,
// held member board text, host chest event flag wiring, places Key/IsChestArea filtering, and plan.short rendering.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

public static class ReportStockTests
{
    static void Check(bool cond, string msg) => Program.Check(cond, msg);
    static string Esc(string s)
    {
        var t = (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ");
        var c = t.ToCharArray();
        for (int i = 0; i < c.Length; i++) if (c[i] < ' ') c[i] = ' ';
        return new string(c);
    }
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run()
    {
        RenderFields();
        BridgeV2();
        HeldBoard();
        PlanShortRender();
        HostEventWiring();
        TidyAskJsonValidity();
    }

    static ReportStockFacts Sample()
    {
        long unix = 1_700_000_200L;
        var baseChest = new StockChestRow
        {
            Key = "chest:InventoryChest@2,-2",
            Id = "InventoryChest",
            X = 2, Y = -2,
            BaseId = "base",
            Opened = true, FromTable = true, TableLive = true, TableStale = false,
            Free = 10, Slots = 18,
            OpenedUnix = unix - 5, SeenUnix = unix - 5,
            Dist = 3f,
            RoleTag = "[광물]",
            ShownInTeam = true,
            Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperOre"] = 25, ["CarrotSeed"] = 4 },
        };
        var outChest = new StockChestRow
        {
            Key = "chest:CopperChest@-32,-1",
            Id = "CopperChest",
            X = -32, Y = -1,
            BaseId = "",
            Opened = true, FromTable = false,
            Free = 6, Slots = 12,
            OpenedUnix = unix - 120, SeenUnix = unix - 120,
            Dist = 32f,
            ShownInTeam = false,
            Way = new ChestWay(true, unix - 60, true, -20, 0, "벽 막힘"),
            Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["Wood"] = 9, ["CarrotSeed"] = 2 },
        };
        var basePart = new StockPart
        {
            Scope = "base:base",
            Label = AIStockScope.BaseMainLabel,
            Summed = 1,
            Read = true,
            ReadMs = (unix - 2) * 1000L,
            Stale = false,
            Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperOre"] = 25, ["CarrotSeed"] = 4 },
        };
        var knowPart = new StockPart
        {
            Scope = AIStockScope.KnowKey,
            Label = AIStockScope.KnowLabel,
            Summed = 2,
            Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperOre"] = 25, ["Wood"] = 9, ["CarrotSeed"] = 6 },
        };
        var inv = new StockInventoryFacts
        {
            Equipment = "착용: 없음. 가방 조작 가능\tOK",
            BagSlots = new List<StockBagSlotFact> { new StockBagSlotFact { Slot = 0, Item = "Wood", Variation = 0, Count = 15 } },
            ChestIds = new List<StockChestIdRow>
            {
                new StockChestIdRow { Id = "chest:2,-2", Desc = "InventoryChest" },
                new StockChestIdRow { Id = "chest:-32,-1", Desc = "CopperChest" },
                new StockChestIdRow { Id = "base:main", Desc = "본 기지 (0,0), 3칸" },
            },
        };
        return new ReportStockFacts
        {
            AsOfUnix = unix,
            AsOfUnixMs = unix * 1000L,
            Base = new StockBaseFacts
            {
                Where = "코어 (0,0)",
                Distance = 3,
                Outposts = new List<StockOutpostFact> { new StockOutpostFact { Id = "tile:100,0", By = "호스트", X = 100, Y = 0, Dist = 100f, Standing = false } },
                AreaPart = "",
            },
            Chests = new List<StockChestRow> { baseChest, outChest },
            OutsideLines = new List<StockOutsideLine>
            {
                new StockOutsideLine { X = -32, Y = -1, Line = 0, Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["Wood"] = 9, ["CarrotSeed"] = 2 } },
            },
            Stations = new List<StockStationRow>
            {
                new StockStationRow { Key = "station:Furnace@2,1", Kind = "station", Id = "Furnace", X = 2, Y = 1, HasTile = true, InView = true },
                new StockStationRow { Key = "station:CopperWorkbench@-1,2", Kind = "station", Id = "CopperWorkbench", X = -1, Y = 2, HasTile = true, InView = false },
                new StockStationRow { Key = "station:SalvageAndRepairStation@3,2", Kind = "station", Id = "SalvageAndRepairStation", X = 3, Y = 2, HasTile = true, InView = false },
                new StockStationRow { Key = "pot:CookingPot@-1,3", Kind = "pot", Id = "CookingPot", X = -1, Y = 3, HasTile = true, InView = false },
                new StockStationRow { Key = "", Kind = "station", Id = "TinWorkbench", X = 0, Y = 0, HasTile = false, InView = true },
            },
            Scopes = new List<StockPart> { basePart, knowPart },
            BagStorable = new List<StockBagStorable> { new StockBagStorable { Item = "Wood", Count = 15 } },
            ChestIds = inv.ChestIds,
            Inventory = inv,
            FarmSeedsInChests = 6,
            PlaceChests = new List<StockPlaceChestRow>
            {
                new StockPlaceChestRow { Key = "chest:InventoryChest@2,-2", IsChestArea = false, Dist = 3f, Text = "chest:InventoryChest@2,-2 공용 상자, 3칸, 기지 안" },
                new StockPlaceChestRow { Key = "chest:CopperChest@-32,-1", IsChestArea = true, Dist = 32f, Text = "chest:CopperChest@-32,-1 공용 상자, 32칸 — area:-32,-32,32 구역의 상자 45개 중 가장 가까운 것" },
            },
        };
    }

    static void RenderFields()
    {
        var f = Sample();
        string frag = "{" + AIReportStock.BaseAndChestsFields(f, Esc) + ",\"inventory_actions\":" + AIReportStock.InventoryActionsJson(f, Esc) + "}";
        var doc = JsonDocument.Parse(frag).RootElement;
        Check(doc.GetProperty("base").GetProperty("where").GetString() == "코어 (0,0)"
              && doc.GetProperty("base").GetProperty("distance").GetInt32() == 3
              && doc.GetProperty("base").GetProperty("outposts").GetArrayLength() == 1,
            "RG4-1 base renders where, distance and outposts from ReportStockFacts");
        var chests = doc.GetProperty("chests");
        Check(chests.GetArrayLength() == 1
              && chests[0].GetString().Contains("CopperChest (-32,-1)")
              && chests[0].GetString().Contains("가는 길 없음"),
            "RG4-2 chests excludes ShownInTeam chests and appends no-way tail on outside chests");
        Check(doc.GetProperty("bag_storable").GetString() == "Wood 15", "RG4-3 bag_storable renders from structured list");
        var inv = doc.GetProperty("inventory_actions");
        Check(inv.GetProperty("equipment").GetString() == "착용: 없음. 가방 조작 가능 OK"
              && inv.GetProperty("chest_ids").GetArrayLength() == 3
              && inv.GetProperty("bag_slots").GetArrayLength() == 1,
            "RG4-4 inventory_actions renders chest_ids and escapes control chars via unified Esc");
        Check(AIReportStock.FarmSeedsCount(f) == 6, "RG4-5 FarmSeedsCount returns int seed total");
        var pls = AIReportStock.PlacesChestLines(f);
        Check(pls.Count == 2 && pls[0].Key == "chest:InventoryChest@2,-2" && !pls[0].IsChestArea && pls[1].IsChestArea,
            "RG4-6 PlacesChestLines preserves PlaceLine.Key and IsChestArea flags");

        // When team rendering fails (teamShown == null), includeTeamShown: true restores ShownInTeam chests and all-chest area summaries
        string allFrag = "{" + AIReportStock.BaseAndChestsFields(f, Esc, includeTeamShown: true) + "}";
        var allChests = JsonDocument.Parse(allFrag).RootElement.GetProperty("chests");
        Check(allChests.GetArrayLength() == 2
              && allChests[0].GetString().Contains("InventoryChest (2,-2)")
              && allChests[1].GetString().Contains("CopperChest (-32,-1)"),
            "RG4-6b includeTeamShown restores ShownInTeam base chests when team rendering fails");
        var fArea = Sample();
        fArea.ChestAreaLines = new List<StockChestAreaLine> { new StockChestAreaLine { AreaText = "area:outside", OpenedCount = 1 } };
        fArea.ChestAreaLinesAll = new List<StockChestAreaLine> { new StockChestAreaLine { AreaText = "area:all", OpenedCount = 5 } };
        var normArea = AIReportStock.ChestLines(fArea, Esc, includeTeamShown: false);
        var fullArea = AIReportStock.ChestLines(fArea, Esc, includeTeamShown: true);
        string repSrc = Src("AIPlanReport.cs");
        Check(normArea.Count == 1 && normArea[0].Contains("area:outside")
              && fullArea.Count == 1 && fullArea[0].Contains("area:all")
              && repSrc.Contains("AIReportStock.BaseAndChestsFields(f.Stock, Esc, includeTeamShown: teamShown == null)"),
            "RG4-6c area mode switches to ChestAreaLinesAll when includeTeamShown is true, wired from AIPlanReport.Render");
    }

    static void BridgeV2()
    {
        var f = Sample();
        string json = AIReportStock.BridgeJson(f);
        var root = JsonDocument.Parse(json).RootElement;
        Check(root.GetProperty("v").GetInt32() == 2, "RG4-7 body.stock v2 sets v=2");
        Check(root.GetProperty("scopes").GetProperty("base:base").GetProperty("read_ago_s").GetInt32() == 2
              && root.GetProperty("scopes").GetProperty("know").GetProperty("items").GetProperty("CarrotSeed").GetInt32() == 6,
            "RG4-8 body.stock v2 includes scopes with base read_ago_s/stale and know items");
        var ol = root.GetProperty("outside_lines");
        Check(ol.GetArrayLength() == 1 && ol[0].GetProperty("line").GetInt32() == 0 && ol[0].GetProperty("items").GetProperty("Wood").GetInt32() == 9,
            "RG4-9 body.stock v2 serializes outside_lines from ReportStockFacts");
        var st = root.GetProperty("stations");
        Check(st.GetArrayLength() == 5
              && st[0].GetProperty("id").GetString() == "Furnace" && st[0].GetProperty("in_view").GetBoolean()
              && st[1].GetProperty("id").GetString() == "CopperWorkbench" && !st[1].GetProperty("in_view").GetBoolean()
              && st[2].GetProperty("id").GetString() == "SalvageAndRepairStation"
              && st[3].GetProperty("kind").GetString() == "pot" && st[3].GetProperty("id").GetString() == "CookingPot"
              && st[4].GetProperty("key").GetString() == "" && st[4].GetProperty("id").GetString() == "TinWorkbench" && st[4].GetProperty("in_view").GetBoolean(),
            "RG4-10 body.stock v2 includes all 4 station sources (furnace, workbench, repair facility, pot, in-view only)");
        var ch = root.GetProperty("chests");
        Check(ch.GetArrayLength() == 2
              && ch[0].GetProperty("key").GetString() == "chest:InventoryChest@2,-2" && ch[0].GetProperty("base").GetString() == "base"
              && ch[1].GetProperty("key").GetString() == "chest:CopperChest@-32,-1" && ch[1].GetProperty("base").GetString() == "",
            "RG4-11 body.stock v2 chests carries base tag for base vs outside distinction");
        var empty = JsonDocument.Parse(AIReportStock.BridgeJson(null)).RootElement;
        Check(empty.GetProperty("v").GetInt32() == 2 && empty.GetProperty("stations").GetArrayLength() == 0 && empty.GetProperty("chests").GetArrayLength() == 0,
            "RG4-12 BridgeJson(null) emits valid empty v2 object");
    }

    static void HeldBoard()
    {
        Check(AIShareBoard.HeldNowText(1, 3, "기지 안 기다림") == "붙잡힘(2/3단계) · 대기 작업: 기지 안 기다림",
            "RG4-13 HeldNowText with idle work");
        Check(AIShareBoard.HeldNowText(0, 2, "") == "붙잡힘(1/2단계)",
            "RG4-14 HeldNowText without idle work");
        Check(AIShareBoard.HeldNowText(0, 0, "") == "붙잡힘",
            "RG4-15 HeldNowText with empty step count");
        string wb = Src("AIShare.WorldBoard.cs");
        Check(wb.Contains("st.IsHeld && st.Held.Steps != null && st.Held.Steps.Count > 0")
              && wb.Contains("AIShareBoard.HeldNowText(st.Held.Index, st.Held.Steps?.Count ?? 0, idle)"),
            "RG4-16 AIShare.WorldBoard.MemberRow restores Goal and Now for held plans");
    }

    static void PlanShortRender()
    {
        var q = new AIPlanQueue();
        q.Set("llm:a#1", new List<PlanStep> { new PlanStep("smelt", "CopperBar", 5, mode: "put"), new PlanStep("craft", "CopperMiningPick", 1) });
        string activeJson = q.ReportJson(Esc, null, 0, "CopperOre 10개 부족");
        var ao = JsonDocument.Parse(activeJson).RootElement;
        Check(ao.GetProperty("step").GetInt32() == 1 && ao.GetProperty("short").GetString() == "CopperOre 10개 부족",
            "RG4-17 active plan ReportJson emits plan.short");

        var heldResult = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "smelt CopperBar 5 mode=put", Source = "llm:a#1", GoalDo = "smelt", Detail = "재료 부족", DoneN = -1, GroundCut = -1, HeldCut = -1 });
        q.Hold(heldResult, 100f);
        string heldJson = q.ReportJson(Esc, "붙잡힘 — 재료 부족", 0, "CopperOre 10개 부족");
        var ho = JsonDocument.Parse(heldJson).RootElement;
        Check(ho.GetProperty("stopped").GetProperty("at").GetString().Contains("CopperBar")
              && ho.GetProperty("short").GetString() == "CopperOre 10개 부족",
            "RG4-18 held plan ReportJson emits plan.short beside stopped");

        Check(AIReportGoal.HeldStepsOf(q).Count == 2 && AIReportGoal.ActiveStepsOf(q).Count == 0,
            "RG4-19 AIReportGoal.HeldStepsOf returns held plan steps");

        string mat = Src("AIPlanner.Materials.cs");
        int rf = mat.IndexOf("private static void ReceiveFill(", StringComparison.Ordinal);
        string rfBody = rf > 0 ? mat.Substring(rf, Math.Min(1200, mat.Length - rf)) : "";
        Check(!rfBody.Contains("AIPlanMaterials.ShortText(") && rfBody.Contains("f.NoRoute.Count > 0"),
            "RG4-20 ReceiveFill omits ShortText from events and keeps only NoRoute");
    }

    static void HostEventWiring()
    {
        string pl = Src("AIPlanner.cs"), goals = Src("AIGoals.cs"), sr = Src("AIShare.StoreRoute.cs"), places = Src("AIPlaces.cs"), gat = Src("AIReportGather.cs");
        Check(pl.Contains("public bool ChestHostEvent;")
              && pl.Contains("internal static void NoteChestHostEvent() { S.ChestHostEvent = true; S._chestHostGen++; }")
              && pl.Contains("internal static void ClearEvents() { _events.Clear(); S.ChestHostEvent = false; }")
              && pl.Contains("S.Failures.Clear(); _events.Clear(); S.ChestHostEvent = false;"),
            "RG4-21 AIPlanner stores, versions and clears ChestHostEvent flag");
        Check(goals.Contains("AIPlanner.NoteChestHostEvent();")
              && sr.Contains("AIPlanner.NoteChestHostEvent();")
              && places.Contains("if (host) AIPlanner.NoteChestHostEvent();")
              && gat.Contains("AIShare.ChestSortTeamPrep(server, S.ChestHostEvent);"),
            "RG4-22 host chest/store event paths set ChestHostEvent and Gather passes bool to ChestSortTeamPrep");
        Check(!Src("Core/AIChestReport.cs").Contains("HostHeads") && !Src("Core/AIShareBoard.cs").Contains("KeepPlace(")
              && !Src("AIChestStock.cs").Contains("NoteOutsideLines"),
            "RG4-23 removed legacy string parsers HostEvent/KeepPlace and static NoteOutsideLines");
    }

    static void TidyAskJsonValidity()
    {
        var putRows = new List<AIBagTidy.Row> { new AIBagTidy.Row { Item = "HeartBerrySeed", N = 4, To = "[음식] -8,3", Word = "씨앗" } };
        string putPart = AIBagTidy.PutPart(putRows, Esc);
        Check(!putPart.StartsWith(",", StringComparison.Ordinal) && putPart.StartsWith("\"put\":", StringComparison.Ordinal),
            "RG4-24 PutPart emits no leading comma");

        var cases = new[]
        {
            new BagTidyDraft { HasTidyAsk = true, ShowBag = true, BagLine = "Mushroom 4→[음식] -2,1 (음식)" },
            new BagTidyDraft { HasTidyAsk = true, ShowSoon = true, SoonLine = "Torch 5→[설치물] -1,2 (횃불)" },
            new BagTidyDraft { HasTidyAsk = true, PutPartJson = putPart },
            new BagTidyDraft { HasTidyAsk = true, ShowBag = true, BagLine = "Mushroom 4→[음식] -2,1", ShowSoon = true, SoonLine = "Torch 5→[설치물] -1,2", PutPartJson = putPart, KeptJson = AIBagTidy.KeptJson("Wood 전부(50분)", Esc) },
        };
        for (int i = 0; i < cases.Length; i++)
        {
            string frag = AIReportGear.BagTidyJson(cases[i], null, Esc);
            string wrapped = "{" + frag.TrimEnd(',') + "}";
            var parsed = ExpJson.Parse(wrapped) as Dictionary<string, object>;
            var doc = JsonDocument.Parse(wrapped).RootElement;
            Check(parsed != null && doc.TryGetProperty("tidy_ask", out var ta) && !ta.TryGetProperty("how", out _),
                $"RG4-25 tidy_ask case {i} produces valid JSON without leading comma or how key: {frag}");
        }
    }
}
