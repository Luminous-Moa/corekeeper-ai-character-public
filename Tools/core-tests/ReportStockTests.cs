// ReportStockTests (RG4) — verifies Core/AIReportStock value renderers, body.stock v2 JSON,
// held member board text, host chest event flag wiring, places Key/IsChestArea filtering, and plan.short rendering.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

public static class ReportStockTests
{
    static void Check(bool cond, string msg) => Program.Check(cond, msg);
    static string Esc(string s) => TestReportInputs.Esc(s);
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run()
    {
        RenderFields();
        BridgeV2();
        HeldBoard();
        PlanShortRender();
        HostEventWiring();
        TidyAskJsonValidity();
        Stage9bStockValues();
        BasePlanPrefsJson();
        ActiveScopeAndBridgeV2Detail();
    }

    // 9b-A19 (P-095 A-H2): the stock / base / inventory pieces are values rendered in Core. Each render is held to the words the old
    // producer wrote (AIChestAreas.Text, the chest_ids desc, AIGearState.SlotFacts / SlotState, AIInventory.WornText, the places chest
    // line, AIBaseAreaReport.Fields), and a fact made from a source keeps its words when the source changes after.
    static void Stage9bStockValues()
    {
        // 1 a chest area: "상자 묶음 {id} — 타일 (x,y)~(x+s-1,y+s-1)의 상자 n개, 가장 가까운 것 {near:F0}칸[. 고르면 그 안의 상자를 봄]"
        var area = new ChestAreaFact { Id = "area:-32,-32,32", MinX = -32, MinY = -32, Size = 32, Count = 45, Near = 31.6f };
        var fa = new ReportStockFacts { AsOfUnix = 100, ChestAreaLines = new List<StockChestAreaLine> { new StockChestAreaLine { Area = area, OpenedCount = 3, FoodChests = 1, Foods = new List<string> { "Carrot" } } } };
        var al = AIReportStock.ChestLines(fa, Esc);
        Check(AIReportStock.AreaText(area, false) == "상자 묶음 area:-32,-32,32 — 타일 (-32,-32)~(-1,-1)의 상자 45개, 가장 가까운 것 32칸"
              && AIReportStock.AreaText(area, true) == "상자 묶음 area:-32,-32,32 — 타일 (-32,-32)~(-1,-1)의 상자 45개, 가장 가까운 것 32칸. 고르면 그 안의 상자를 봄"
              && al.Count == 1 && al[0] == "\"상자 묶음 area:-32,-32,32 — 타일 (-32,-32)~(-1,-1)의 상자 45개, 가장 가까운 것 32칸 — 열어 본 것 3개, 마지막으로 열었을 때 음식이 든 상자 1개(Carrot); 상자별 내용은 그 구역에 가서 봄\"",
            "9b-A19 1. a chest area value renders the old AIChestAreas.Text words (choice and the chests line): " + string.Join("|", al));

        // 1b the chest a look just opened (StockChestRow.JustLooked): one line more after the area lines; among chest lines only when its
        // own line is not listed (the team table shows the chest); at most one; none without the mark
        StockChestRow Looked(bool shownInTeam)
        {
            var r = new StockChestRow { Key = "chest:118,-42", Id = "Chest", X = 118, Y = -42, BaseId = shownInTeam ? "base" : "", Opened = true, OpenedUnix = 40, Free = 20, Slots = 36, Dist = 12f, ShownInTeam = shownInTeam, JustLooked = true };
            r.Items["CopperOre"] = 12; r.Items["Wood"] = 30;
            return r;
        }
        var near = new StockChestRow { Key = "chest:1,1", Id = "Chest", X = 1, Y = 1, Opened = false, Dist = 3f, InView = true };
        const string lookedText = "Chest (118,-42) 12칸: 1분 전에 열었을 때 빈 칸 20/36, 든 것 CopperOre 12, Wood 30";
        string lookedLine = "\"" + AIChestPointRules.JustLookedHead + lookedText + "\"";
        var areaLooked = AIReportStock.ChestLines(new ReportStockFacts { AsOfUnix = 100, ChestAreaLines = fa.ChestAreaLines, ChestAreaLinesAll = fa.ChestAreaLines, Chests = new List<StockChestRow> { near, Looked(false) } }, Esc);
        var areaLookedAll = AIReportStock.ChestLines(new ReportStockFacts { AsOfUnix = 100, ChestAreaLines = fa.ChestAreaLines, ChestAreaLinesAll = fa.ChestAreaLines, Chests = new List<StockChestRow> { near, Looked(true) } }, Esc, includeTeamShown: true);
        var areaPlain = AIReportStock.ChestLines(new ReportStockFacts { AsOfUnix = 100, ChestAreaLines = fa.ChestAreaLines, Chests = new List<StockChestRow> { near } }, Esc);
        Check(AIChestPointRules.JustLookedHead == "방금 열어 본 상자: " && areaLooked.Count == 2 && areaLooked[0] == al[0] && areaLooked[1] == lookedLine
              && areaLookedAll.Count == 2 && areaLookedAll[1] == lookedLine && areaPlain.Count == 1 && areaPlain[0] == al[0],
            "RG4 just-looked 1. area lines: the chest a look just opened is one line after them ('방금 열어 본 상자: ' + its chest line); none without the mark: " + string.Join("|", areaLooked));
        var chestShown = AIReportStock.ChestLines(new ReportStockFacts { AsOfUnix = 100, Chests = new List<StockChestRow> { Looked(true), near } }, Esc);
        var chestShownAll = AIReportStock.ChestLines(new ReportStockFacts { AsOfUnix = 100, Chests = new List<StockChestRow> { Looked(true), near } }, Esc, includeTeamShown: true);
        var chestOwn = AIReportStock.ChestLines(new ReportStockFacts { AsOfUnix = 100, Chests = new List<StockChestRow> { Looked(false), near } }, Esc);
        var chestTwo = AIReportStock.ChestLines(new ReportStockFacts { AsOfUnix = 100, Chests = new List<StockChestRow> { Looked(true), Looked(true), near } }, Esc);
        Check(chestShown.Count == 2 && chestShown[0].StartsWith("\"Chest (1,1) 3칸: 안을 아직 못 봄", StringComparison.Ordinal) && chestShown[1] == lookedLine
              && chestShownAll.Count == 2 && chestShownAll[0].StartsWith("\"" + lookedText, StringComparison.Ordinal) && !chestShownAll.Exists(l => l.Contains(AIChestPointRules.JustLookedHead))
              && chestOwn.Count == 2 && chestOwn[0].StartsWith("\"" + lookedText, StringComparison.Ordinal) && !chestOwn.Exists(l => l.Contains(AIChestPointRules.JustLookedHead))
              && chestTwo.Count == 2 && chestTwo[1] == lookedLine,
            "RG4 just-looked 2. chest lines: a chest the team table shows keeps its line as the just-looked line (after the others, so the lines before keep their place); a chest listed anyway gets no second line; at most one: " + string.Join("|", chestShown));

        // 2 chest_ids desc: a chest (opened or not), an area, a base pick
        var ids = new List<StockChestIdRow>
        {
            new StockChestIdRow { Id = "chest:2,-2", Kind = StockChestIdKind.Chest, ObjectId = "InventoryChest", Opened = true },
            new StockChestIdRow { Id = "chest:5,5", Kind = StockChestIdKind.Chest, ObjectId = "CopperChest", Opened = false },
            new StockChestIdRow { Id = "area:-32,-32,32", Kind = StockChestIdKind.Area, AreaCount = 45 },
            new StockChestIdRow { Id = "base:main", Kind = StockChestIdKind.Base, Main = true, X = 10, Y = 10, Dist = 34 },
            new StockChestIdRow { Id = "base:tile:-52,23", Kind = StockChestIdKind.Base, Main = false, X = -52, Y = 23, Dist = 5 },
        };
        Check(AIReportStock.ChestIdsJson(ids, Esc) == "[{\"id\":\"chest:2,-2\",\"desc\":\"InventoryChest\"},{\"id\":\"chest:5,5\",\"desc\":\"CopperChest, 안 열어 봄\"},{\"id\":\"area:-32,-32,32\",\"desc\":\"구역 상자 45개\"},{\"id\":\"base:main\",\"desc\":\"본 기지 (10,10) 34칸\"},{\"id\":\"base:tile:-52,23\",\"desc\":\"전초기지 (-52,23) 5칸\"}]",
            "9b-A19 2. chest_ids desc from the row's values: the chest's id and ', 안 열어 봄', '구역 상자 n개', AIBasePick.Desc");

        // 3 bag slot state: durability (StateFacts), fill, none (no state key)
        var inv = new StockInventoryFacts
        {
            BagSlots = new List<StockBagSlotFact>
            {
                new StockBagSlotFact { Slot = 10, Item = "CopperPickaxe", Variation = 0, Amount = 12, MaxDurability = 120, Count = 1 },
                new StockBagSlotFact { Slot = 11, Item = "WateringCan", Variation = 0, Amount = 3, MaxFullness = 10, Count = 1 },
                new StockBagSlotFact { Slot = 12, Item = "Wood", Variation = 0, Amount = 15, Count = 15 },
            },
            // 4 worn slots: the full wear words with the role's meaning (as SlotState), a fill, none; then the tail as said
            Worn = new List<StockWornSlotFact>
            {
                new StockWornSlotFact { Name = "head", Slot = 42, Item = "CopperHelm", Variation = 0, Amount = 0, MaxDurability = 120, Role = GearRole.Armor, Count = 1 },
                new StockWornSlotFact { Name = "offhand", Slot = 48, Item = "WateringCan", Variation = 1, Amount = 3, MaxFullness = 10, Count = 1 },
                new StockWornSlotFact { Name = "lantern", Slot = 50, Item = "Lantern", Variation = 0, Amount = 1, Count = 1 },
            },
            EquipmentTail = ". 착용 프리셋 1/2. 가방 조작 가능",
        };
        string invJson = AIReportStock.InventoryActionsJson(new ReportStockFacts { Inventory = inv }, Esc);
        string worn0 = "head[42]=CopperHelm(변형 0, " + AIGearWear.StateText(0, 120, GearRole.Armor) + ", 개수 1)";
        Check(invJson.StartsWith("{\"bag_slots\":[{\"slot\":10,\"item\":\"CopperPickaxe\",\"variation\":0,\"state\":\"닳음(내구도 12/120, 10%)\",\"count\":1},{\"slot\":11,\"item\":\"WateringCan\",\"variation\":0,\"state\":\"채움 3/10\",\"count\":1},{\"slot\":12,\"item\":\"Wood\",\"variation\":0,\"count\":15}],")
              && AIReportStock.WornText(inv.Worn) == "착용: " + worn0 + ", offhand[48]=WateringCan(변형 1, 채움 3/10, 개수 1), lantern[50]=Lantern(변형 0, 개수 1)"
              && invJson.Contains("\"equipment\":\"착용: " + worn0 + ", offhand[48]=WateringCan(변형 1, 채움 3/10, 개수 1), lantern[50]=Lantern(변형 0, 개수 1). 착용 프리셋 1/2. 가방 조작 가능\"")
              && AIReportStock.WornText(new List<StockWornSlotFact>()) == "착용: 없음" && AIReportStock.WornText(null) == "착용: 없음",
            "9b-A19 3·4. bag slot state (StateFacts / 채움 / none) and the worn slots (StateText with the role / 채움 / none, '착용: 없음') from values, the tail after them: " + invJson);

        // 5 places chest lines: a chest seen 2 minutes before the report, a chest never seen, an area's nearest chest in the main base
        var fp = new ReportStockFacts
        {
            AsOfUnix = 1000,
            PlaceChests = new List<StockPlaceChestRow>
            {
                new StockPlaceChestRow { Key = "chest:InventoryChest@2,-2", Dist = 3.4f, InMain = true, SeenUnix = 880 },
                new StockPlaceChestRow { Key = "chest:CopperChest@9,9", Dist = 12.6f },
                new StockPlaceChestRow { Key = "chest:CopperChest@-32,-1", IsChestArea = true, Dist = 32f, AreaId = "area:-32,-32,32", AreaCount = 45, InMain = true },
            },
        };
        var pl = AIReportStock.PlacesChestLines(fp);
        Check(pl.Count == 3 && pl[0].Text == "chest:InventoryChest@2,-2 공용 상자, 3칸, 기지 안, 2분 전에 봄" && pl[1].Text == "chest:CopperChest@9,9 공용 상자, 13칸"
              && pl[2].Text == "chest:CopperChest@-32,-1 공용 상자, 32칸 — area:-32,-32,32 구역의 상자 45개 중 가장 가까운 것, 기지 안" && pl[2].IsChestArea && pl[0].Key == "chest:InventoryChest@2,-2",
            "9b-A19 5. places chest lines from the row's values and the report's time: " + string.Join("|", pl.ConvertAll(x => x.Text)));

        // 6 the base area fields: the fact read off the record renders Fields' bytes, inside base after the outposts; the record changed
        // after the read leaves the fact's words as they were
        var rec = new AreaRecord { Source = "llm", Member = "claude", Unix = 1000 };
        rec.ZonesChosen.AddRange(new[] { "A", "B" }); rec.SetInside(new[] { (0, 0), (1, 0), (2, 0) });
        rec.Asks.Add(new AreaAsk { No = "①", Place = "북쪽 \"작은\" 공간", More = "밭 옆", Short = "북쪽 밭", State = AIBaseAreaAsk.StOpen, X0 = 6, Y0 = 21, X1 = 12, Y1 = 25, N = 30 });
        string old = AIBaseAreaReport.Fields(rec, 1600, "기지 벽 3칸 열려 있음", Esc, null, ("범위를 다시 봤어.", 42));
        var bf = BaseAreaFact.Of(rec, 1600, "기지 벽 3칸 열려 있음", null, ("범위를 다시 봤어.", 42));
        rec.Member = "gemini"; rec.Asks.Clear(); rec.ZonesChosen.Add("C");
        var fb = new ReportStockFacts { Base = new StockBaseFacts { HasWhere = true, Distance = 3, Area = bf } };
        Check(old == ",\"area\":\"본 기지 범위: 구역 2개 3칸, 10분 전 claude 판단 · 호스트에게 물음: ① 북쪽 밭(답 기다림 — 답은 모드가 번호로 읽음, 네 말로는 범위가 그대로임 — 범위를 다시 보라는 말이면 base area_redo) · 기지 벽 3칸 열려 있음\",\"area_notice\":{\"said\":\"범위를 다시 봤어.\",\"ago_s\":42},\"area_ask\":[{\"no\":\"①\",\"place\":\"북쪽 \\\"작은\\\" 공간\",\"more\":\"밭 옆\",\"box\":\"x6~12 y21~25\"}]"
              && AIBaseAreaReport.FieldsOf(bf, Esc) == old && AIReportStock.BaseJson(fb, Esc).EndsWith(",\"distance\":3" + old + "}")
              && AIBaseAreaReport.FieldsOf(null, Esc) == "" && AIReportStock.BaseJson(new ReportStockFacts(), Esc) == "\"base\":{\"where\":\"\",\"distance\":0}",
            "9b-A19 6. base area fields from the fact read at Gather equal Fields' bytes, sit after outposts, and keep their words when the record changes: " + AIReportStock.BaseJson(fb, Esc));

        // 7 the producers hand values over (no words made in Gather for these pieces)
        string facts = Src("AIBase.Facts.cs"), invSrc = Src("AIInventory.cs"), areas = Src("AIChestAreas.cs");
        Check(facts.Contains("Area = AIChestAreas.Fact(a, c => new int2(c.X, c.Y), pos.xz),") && !facts.Contains("AreaText =") && !facts.Contains("Desc =") && !facts.Contains("Text = $")
              && facts.Contains("AIInventory.GearSlotFacts(server, player, out var worn, out var emptyGear);")
              && facts.Contains("var inv = new StockInventoryFacts { Worn = worn, EmptyGearSlots = emptyGear, EquipmentTail = AIInventory.EquipmentTail(server, player) };")
              && invSrc.Contains("GearSlotFacts(world, player, out var worn, out var empty);")
              && invSrc.Contains("var inv = new StockInventoryFacts { Worn = worn, EmptyGearSlots = empty, EquipmentTail = EquipmentTail(world, player) };")
              && !invSrc.Contains("PromptLine(World world, Entity player)")
              && areas.Contains("=> AIReportStock.AreaText(Fact(a, tile, pos), choice);"),
            "9b-A19 7. AIBase.Facts / AIInventory.ReportJson hand over area, chest_ids, bag slot, worn slot, and empty gear slot values; AIChestAreas.Text renders through the same Core words");

        // 8 EquipmentText appends empty functional gear slots when present and omits them when all slots are filled
        var eqPartial = new StockInventoryFacts
        {
            Worn = { new StockWornSlotFact { Name = "head", Slot = 51, Item = "WoodHelm", Variation = 0, Amount = 45, MaxDurability = 45, Count = 1 } },
            EmptyGearSlots = { "chest", "legs", "ring1", "lantern", "pouch1", "pet" },
            EquipmentTail = ". 가방 조작 가능",
        };
        var eqNone = new StockInventoryFacts
        {
            EmptyGearSlots = { "head", "chest" },
            EquipmentTail = ". 가방 조작 가능",
        };
        var eqFull = new StockInventoryFacts
        {
            Worn = { new StockWornSlotFact { Name = "head", Slot = 51, Item = "WoodHelm", Variation = 0, Amount = 45, MaxDurability = 45, Count = 1 } },
            EquipmentTail = ". 가방 조작 가능",
        };
        Check(AIReportStock.EquipmentText(eqPartial) == "착용: head[51]=WoodHelm(변형 0, 새것(내구도 45/45), 개수 1) · 빈 칸: chest, legs, ring1, lantern, pouch1, pet. 가방 조작 가능"
              && AIReportStock.EquipmentText(eqNone) == "착용: 없음 · 빈 칸: head, chest. 가방 조작 가능"
              && AIReportStock.EquipmentText(eqFull) == "착용: head[51]=WoodHelm(변형 0, 새것(내구도 45/45), 개수 1). 가방 조작 가능"
              && AIReportStock.EmptyGearText(null) == "",
            "9b-A19 8. EquipmentText appends empty functional gear slots and omits the tail when empty");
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
            Role = ChestRoleFact.Group(ChestGroup.Mineral),
            InView = true,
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
            InView = true,
            ShownInTeam = false,
            Way = new ChestWay(true, unix - 60, true, -20, 0, "벽 막힘"),
            Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["Wood"] = 9, ["CarrotSeed"] = 2 },
        };
        var basePart = new StockPart
        {
            Scope = "base:base",
            Label = AIStockScope.BaseMainLabel,
            Summed = 1,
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
            EquipmentTail = ". 가방 조작 가능\tOK",
            BagSlots = new List<StockBagSlotFact> { new StockBagSlotFact { Slot = 0, Item = "Wood", Variation = 0, Count = 15 }, new StockBagSlotFact { Slot = 3, Item = "HealingPotion", Variation = 0, Count = 2, Usable = true } },
            ChestIds = new List<StockChestIdRow>
            {
                new StockChestIdRow { Id = "chest:2,-2", Kind = StockChestIdKind.Chest, ObjectId = "InventoryChest", Opened = true },
                new StockChestIdRow { Id = "chest:-32,-1", Kind = StockChestIdKind.Chest, ObjectId = "CopperChest", Opened = true },
                new StockChestIdRow { Id = "base:main", Kind = StockChestIdKind.Base, Main = true, X = 0, Y = 0, Dist = 3 },
            },
        };
        return new ReportStockFacts
        {
            AsOfUnix = unix,
            Base = new StockBaseFacts
            {
                HasWhere = true,
                MainSet = false,
                MainX = 0,
                MainY = 0,
                MainBy = "",
                Distance = 3,
                Outposts = new List<StockOutpostFact> { new StockOutpostFact { Id = "tile:100,0", By = "호스트", X = 100, Y = 0, Dist = 100f, Standing = false } },
                Area = null,
            },
            Chests = new List<StockChestRow> { baseChest, outChest },
            OutsideLines = new List<StockOutsideLine>
            {
                new StockOutsideLine { X = -32, Y = -1, Line = 0, Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["Wood"] = 9, ["CarrotSeed"] = 2 } },
            },
            Stations = new List<StockStationRow>
            {
                new StockStationRow { Key = "station:Furnace@2,1", Kind = "station", Id = "Furnace", X = 2, Y = 1, InView = true },
                new StockStationRow { Key = "station:CopperWorkbench@-1,2", Kind = "station", Id = "CopperWorkbench", X = -1, Y = 2, InView = false },
                new StockStationRow { Key = "station:SalvageAndRepairStation@3,2", Kind = "station", Id = "SalvageAndRepairStation", X = 3, Y = 2, InView = false },
                new StockStationRow { Key = "pot:CookingPot@-1,3", Kind = "pot", Id = "CookingPot", X = -1, Y = 3, InView = false },
                new StockStationRow { Key = "", Kind = "station", Id = "TinWorkbench", X = 0, Y = 0, InView = true },
            },
            Scopes = new List<StockPart> { basePart, knowPart },
            BagStorable = new List<StockBagStorable> { new StockBagStorable { Item = "Wood", Count = 15 } },
            ChestIds = inv.ChestIds,
            Inventory = inv,
            FarmSeedsInChests = 6,
            PlaceChests = new List<StockPlaceChestRow>
            {
                new StockPlaceChestRow { Key = "chest:InventoryChest@2,-2", IsChestArea = false, Dist = 3f, InMain = true },
                new StockPlaceChestRow { Key = "chest:CopperChest@-32,-1", IsChestArea = true, Dist = 32f, AreaId = "area:-32,-32,32", AreaCount = 45 },
            },
        };
    }

    static void RenderFields()
    {
        var f = Sample();
        string frag = "{" + AIReportStock.BaseAndChestsFields(f, Esc) + ",\"inventory_actions\":" + AIReportStock.InventoryActionsJson(f, Esc) + "}";
        var doc = JsonDocument.Parse(frag).RootElement;
        Check(doc.GetProperty("base").GetProperty("where").GetString() == "코어 구역 귀환 지점 (0,0), 기본값"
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
              && inv.GetProperty("bag_slots").GetArrayLength() == 2,
            "RG4-4 inventory_actions renders chest_ids and escapes control chars via unified Esc");
        string invJson = AIReportStock.InventoryActionsJson(f, Esc);
        var ops = inv.GetProperty("operations").EnumerateArray().Select(x => x.GetString()).ToArray();
        Check(invJson.Contains("{\"slot\":0,\"item\":\"Wood\",\"variation\":0,\"count\":15}")
              && invJson.Contains("{\"slot\":3,\"item\":\"HealingPotion\",\"variation\":0,\"count\":2,\"usable\":true}")
              && ops.SequenceEqual(new[] { "equip", "unequip", "hold", "store", "take", "drop", "give", "use", "look", "sort_chest" }),
            "RG4-4b a bag slot of a usable kind adds usable:true after count (none on the others); operations: the eight bag verbs, then look and sort_chest");
        string gather = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBase.Facts.cs"));
        string invSrc = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIInventory.cs"));
        string reportJson = invSrc.Substring(invSrc.IndexOf("public static string ReportJson("));
        Check(gather.Contains("usable: AIInventory.UseKind(AIInventory.Info(a))") && !reportJson.Contains("Usable") && !reportJson.Contains("usable:"),
            "RG4-4c the usable mark is read from the main bag slot in StockFactsGather (UseKind of its Info); the separate inventory ReportJson does not set it");
        Check(AIReportStock.FarmSeedsCount(f) == 6, "RG4-5 FarmSeedsCount returns int seed total");
        var pls = AIReportStock.PlacesChestLines(f);
        Check(pls.Count == 2 && pls[0].Key == "chest:InventoryChest@2,-2" && !pls[0].IsChestArea && pls[1].IsChestArea
              && pls[0].Text == "chest:InventoryChest@2,-2 공용 상자, 3칸, 기지 안"
              && pls[1].Text == "chest:CopperChest@-32,-1 공용 상자, 32칸 — area:-32,-32,32 구역의 상자 45개 중 가장 가까운 것",
            "RG4-6 PlacesChestLines preserves PlaceLine.Key and IsChestArea flags");

        // When team rendering fails (teamShown == null), includeTeamShown: true restores ShownInTeam chests and all-chest area summaries
        string allFrag = "{" + AIReportStock.BaseAndChestsFields(f, Esc, includeTeamShown: true) + "}";
        var allChests = JsonDocument.Parse(allFrag).RootElement.GetProperty("chests");
        Check(allChests.GetArrayLength() == 2
              && allChests[0].GetString().Contains("InventoryChest (2,-2)")
              && allChests[1].GetString().Contains("CopperChest (-32,-1)"),
            "RG4-6b includeTeamShown restores ShownInTeam base chests when team rendering fails");
        var fArea = Sample();
        fArea.ChestAreaLines = new List<StockChestAreaLine> { new StockChestAreaLine { Area = new ChestAreaFact { Id = "area:outside", MinX = -32, MinY = -32, Size = 32, Count = 1, Near = 32f }, OpenedCount = 1 } };
        fArea.ChestAreaLinesAll = new List<StockChestAreaLine> { new StockChestAreaLine { Area = new ChestAreaFact { Id = "area:all", MinX = -32, MinY = -32, Size = 64, Count = 5, Near = 3f }, OpenedCount = 5 } };
        var normArea = AIReportStock.ChestLines(fArea, Esc, includeTeamShown: false);
        var fullArea = AIReportStock.ChestLines(fArea, Esc, includeTeamShown: true);
        string repSrc = Src("AIPlanReport.cs"), fzSrc = Src("Core/AIReportFourZone.cs");
        Check(normArea.Count == 1 && normArea[0].Contains("area:outside")
              && fullArea.Count == 1 && fullArea[0].Contains("area:all")
              && repSrc.Contains("AIReportFourZone.Render(input)")
              && fzSrc.Contains("AIReportStock.ChestsJson(input.Stock, esc, team.IncludeTeamShownChests)"),
            "RG4-6c area mode switches to ChestAreaLinesAll when includeTeamShown is true, wired from AIPlanReport.Render via Core AIReportFourZone and TeamRenderResult");
    }

    static void BridgeV2()
    {
        var f = Sample();
        string json = AIReportStock.BridgeJson(f);
        var root = JsonDocument.Parse(json).RootElement;
        Check(root.GetProperty("v").GetInt32() == 2, "RG4-7 body.stock v2 sets v=2");
        var baseScope = root.GetProperty("scopes").GetProperty("base:base");
        Check(!baseScope.TryGetProperty("read_ago_s", out _) && baseScope.GetProperty("stale").ValueKind == JsonValueKind.False
              && root.GetProperty("scopes").GetProperty("know").GetProperty("items").GetProperty("CarrotSeed").GetInt32() == 6,
            "RG4-8 body.stock v2 includes scopes with base stale (no read_ago_s: the bridge does not read it) and know items");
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
        var clearF = Sample();
        clearF.Chests[1].Way = default;
        var clearRoot = JsonDocument.Parse(AIReportStock.BridgeJson(clearF)).RootElement;
        Check(empty.GetProperty("v").GetInt32() == 2 && empty.GetProperty("stations").GetArrayLength() == 0 && empty.GetProperty("chests").GetArrayLength() == 0
              && !empty.TryGetProperty("noway_shown", out _) && !clearRoot.TryGetProperty("noway_shown", out _),
            "RG4-12 BridgeJson(null) emits valid empty v2 object and omits noway_shown when no chest has NoWay");

        var fnw = Sample();
        fnw.Chests[0].Way = new ChestWay(true, 1799999950, false, 0, 0, "벽");
        fnw.Chests[1].Way = new ChestWay(true, 1799999950, false, 0, 0, "물");
        var noWayRow = new TeamBaseRow { Kind = "chest", Chest = true, Table = true, NoWay = true, WayChest = new StockChest { Key = "chest:InventoryChest@2,-2", X = 2, Y = -2, Way = fnw.Chests[0].Way } };
        fnw.Team = new TeamFacts(keptBaseRows: new[] { noWayRow });
        var nwRoot = JsonDocument.Parse(AIReportStock.BridgeJson(fnw)).RootElement;
        var nwShown = nwRoot.GetProperty("noway_shown");
        var nwBase = nwShown.GetProperty("base");
        var nwChests = nwShown.GetProperty("chests");
        Check(nwBase.GetArrayLength() == 1 && nwBase[0][0].GetInt32() == 2 && nwBase[0][1].GetInt32() == -2
              && nwChests.GetArrayLength() == 1 && nwChests[0][0].GetInt32() == -32 && nwChests[0][1].GetInt32() == -1 && nwChests[0][2].GetInt32() == 0,
            "RG4-12b BridgeJson emits structured noway_shown.base (kept team.base rows) and noway_shown.chests (non-team chest line indices)");

        fnw.ChestAreaLines = new List<StockChestAreaLine> { new StockChestAreaLine { Area = new ChestAreaFact { Id = "area:outside", MinX = -32, MinY = -32, Size = 32, Count = 1, Near = 32f }, OpenedCount = 1 } };
        var nwAreaRoot = JsonDocument.Parse(AIReportStock.BridgeJson(fnw)).RootElement;
        Check(nwAreaRoot.GetProperty("noway_shown").GetProperty("base").GetArrayLength() == 1
              && nwAreaRoot.GetProperty("noway_shown").GetProperty("chests").GetArrayLength() == 0,
            "RG4-12c BridgeJson omits noway_shown.chests when report.chests is in area-summary mode");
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
        int rfEnd = rf > 0 ? mat.IndexOf("\n    }\n", rf, StringComparison.Ordinal) : -1;
        string rfBody = rf > 0 ? mat.Substring(rf, rfEnd > rf ? rfEnd - rf : mat.Length - rf) : "";
        Check(!rfBody.Contains("AIPlanMaterials.ShortText(") && rfBody.Contains("f.NoRoute.Count > 0"),
            "RG4-20 ReceiveFill omits ShortText from events and keeps only NoRoute");
    }

    static void HostEventWiring()
    {
        string pl = Src("AIPlanner.cs") + "\n" + Src("AIPlanner.Events.cs") + "\n" + Src("AIPlanner.Delivery.cs"), goals = Src("AIGoals.cs"), sr = Src("AIShare.StoreRoute.cs"), places = Src("AIPlaces.cs"), gat = Src("AIReportGather.cs");
        Check(pl.Contains("public bool ChestHostEvent;")
              && pl.Contains("internal static void NoteChestHostEvent() { S.ChestHostEvent = true; S._chestHostGen++; }")
              && pl.Contains("internal static void ClearEvents(bool resetSeq = false)")
              && pl.Contains("S.ChestHostEvent = false;")
              && pl.Contains("S.Failures.Clear(); ClearEvents();"),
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
        foreach (var draft in new[] { null, new BagTidyDraft(), new BagTidyDraft { UnusedGear = new UnusedGearDraft() } })
        {
            string frag = AIReportGear.BagTidyJson(draft, new ReportGearFacts(), Esc);
            string wrapped = "{" + frag.TrimEnd(',') + "}";
            var parsed = ExpJson.Parse(wrapped) as Dictionary<string, object>;
            using var doc = JsonDocument.Parse(wrapped);
            Check(parsed != null && parsed.Count == 0 && !doc.RootElement.EnumerateObject().Any(),
                $"RG4-25 no gear means no question or storage preview: {frag}");
        }
    }

    static void BasePlanPrefsJson()
    {
        var fNone = new ReportStockFacts { Base = new StockBaseFacts { HasWhere = true, MainSet = false, Distance = 5 } };
        var fEmpty = new ReportStockFacts { Base = new StockBaseFacts { HasWhere = true, MainSet = false, Distance = 5, PlanPrefs = new List<BasePlanPrefView>() } };
        var fSome = new ReportStockFacts
        {
            Base = new StockBaseFacts
            {
                HasWhere = true, MainSet = true, MainX = 10, MainY = -4, MainBy = "호스트", Distance = 3,
                PlanPrefs = new List<BasePlanPrefView>
                {
                    new BasePlanPrefView("p1", "북쪽에 밭 \"넓게\""),
                    new BasePlanPrefView("p2", "작업실은 동쪽"),
                },
            },
        };
        string jNone = AIReportStock.BaseJson(fNone, Esc);
        string jEmpty = AIReportStock.BaseJson(fEmpty, Esc);
        string jSome = AIReportStock.BaseJson(fSome, Esc);
        using var doc = JsonDocument.Parse("{" + jSome + "}");
        var prefs = doc.RootElement.GetProperty("base").GetProperty("plan_prefs");
        Check(!jNone.Contains("\"plan_prefs\"") && !jEmpty.Contains("\"plan_prefs\"")
            && prefs.GetArrayLength() == 2
            && prefs[0].GetProperty("id").GetString() == "p1"
            && prefs[0].GetProperty("text").GetString() == "북쪽에 밭 \"넓게\""
            && prefs[1].GetProperty("id").GetString() == "p2"
            && prefs[1].GetProperty("text").GetString() == "작업실은 동쪽",
            "RG4-26 BaseJson omits plan_prefs when null/empty and renders escaped id/text objects when present");
    }

    static void ActiveScopeAndBridgeV2Detail()
    {
        long unix = 1_700_000_500L;

        // 1) Inactive outside chest exclusion across ChestLines, RenderedChestSideIndices, ShouldIncludePlaceChest, FilterChestIdCandidates
        var inactiveOut = new StockChestRow
        {
            Key = "chest:CopperChest@90,90", Id = "CopperChest", X = 90, Y = 90, BaseId = "",
            Opened = true, OpenedUnix = unix - 300, Free = 8, Slots = 18, Dist = 90f,
            Way = new ChestWay(true, unix - 60, false, 0, 0, "벽"),
            Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperOre"] = 40 },
        };
        var targetOut = new StockChestRow
        {
            Key = "chest:CopperChest@70,70", Id = "CopperChest", X = 70, Y = 70, BaseId = "",
            Opened = true, OpenedUnix = unix - 100, Free = 4, Slots = 18, Dist = 70f, GoalTargeted = true,
            Way = new ChestWay(true, unix - 30, false, 0, 0, "물"),
            Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["TinOre"] = 12 },
        };
        var fFilter = new ReportStockFacts
        {
            AsOfUnix = unix,
            Chests = new List<StockChestRow> { inactiveOut, targetOut },
        };
        var linesNormal = AIReportStock.ChestLines(fFilter, Esc, includeTeamShown: false);
        var linesFallback = AIReportStock.ChestLines(fFilter, Esc, includeTeamShown: true);
        AIReportStock.RenderedChestSideIndices(fFilter, includeTeamShown: false, out var sideOut, out var sideNoWay);
        var nwDoc = JsonDocument.Parse(AIReportStock.BridgeJson(fFilter)).RootElement;
        var nwChests = nwDoc.GetProperty("noway_shown").GetProperty("chests");
        Check(!AIReportStock.ShouldIncludeChestLine(inactiveOut, false)
              && !AIReportStock.ShouldIncludeChestLine(inactiveOut, true)
              && AIReportStock.ShouldIncludeChestLine(targetOut, false)
              && !AIReportStock.ShouldIncludePlaceChest(inactiveOut)
              && AIReportStock.ShouldIncludePlaceChest(targetOut)
              && linesNormal.Count == 1 && linesNormal[0].Contains("(70,70)")
              && linesFallback.Count == 1 && linesFallback[0].Contains("(70,70)")
              && sideOut.Count == 1 && sideOut[0].X == 70 && sideOut[0].Line == 0
              && sideNoWay.Count == 1 && sideNoWay[0].x == 70 && sideNoWay[0].line == 0
              && nwChests.GetArrayLength() == 1 && nwChests[0][0].GetInt32() == 70 && nwChests[0][1].GetInt32() == 70 && nwChests[0][2].GetInt32() == 0,
            "CR-D3/D5 inactive outside chest excluded even in includeTeamShown fallback; GoalTargeted outside chest keeps line index 0 parity");

        // 2) 50-chest base + 3 inactive outside + 1 active outside: places has 0 base-chest area leak; chest_ids caps base unseen to UnseenShown(3)
        var base50 = new List<StockChestRow>();
        var baseUnseen = new List<StockChest>();
        for (int i = 0; i < 50; i++)
        {
            bool unseen = i < 5;
            bool noWay = i == 10;
            bool looked = i == 11;
            bool targeted = i == 12;
            var r = new StockChestRow
            {
                Key = $"chest:InventoryChest@{i % 10},{i / 10}", Id = "InventoryChest", X = i % 10, Y = i / 10,
                BaseId = "base", Opened = !unseen, FromTable = true, TableLive = true, Free = 10, Slots = 18,
                ShownInTeam = true, JustLooked = looked, GoalTargeted = targeted,
                Way = noWay ? new ChestWay(true, unix - 10, false, 0, 0, "벽") : default(ChestWay),
            };
            base50.Add(r);
            if (unseen) baseUnseen.Add(new StockChest { Key = r.Key, X = r.X, Y = r.Y, BaseId = "base", Opened = false });
        }
        for (int i = 0; i < 3; i++)
            base50.Add(new StockChestRow { Key = $"chest:CopperChest@{80 + i},0", Id = "CopperChest", X = 80 + i, Y = 0, BaseId = "", Opened = true });
        base50.Add(new StockChestRow { Key = "chest:CopperChest@60,0", Id = "CopperChest", X = 60, Y = 0, BaseId = "", Opened = true, InView = true });
        var baseScope = new StockPart { Scope = AIStockScope.BaseKey("base"), Label = AIStockScope.BaseMainLabel, Summed = 44, Unseen = baseUnseen };
        int placePassed = base50.Count(AIReportStock.ShouldIncludePlaceChest);
        var idCands = AIReportStock.FilterChestIdCandidates(base50, new[] { baseScope });
        var idKeys = new HashSet<string>(idCands.Select(c => c.Key), StringComparer.Ordinal);
        Check(placePassed == 1
              && idCands.Count == 7
              && idKeys.Contains("chest:CopperChest@60,0")
              && idKeys.Contains("chest:InventoryChest@0,0") && idKeys.Contains("chest:InventoryChest@1,0") && idKeys.Contains("chest:InventoryChest@2,0")
              && !idKeys.Contains("chest:InventoryChest@3,0") && !idKeys.Contains("chest:InventoryChest@4,0")
              && idKeys.Contains("chest:InventoryChest@0,1") && idKeys.Contains("chest:InventoryChest@1,1") && idKeys.Contains("chest:InventoryChest@2,1")
              && !idKeys.Contains("chest:CopperChest@80,0"),
            $"CR-D3 50-chest base + outside: places keeps only 1 active outside (placePassed={placePassed}); chest_ids keeps 1 outside + 3 top unseen + NoWay + JustLooked + GoalTargeted (count={idCands.Count})");

        // 3) BridgeJson v2 extended fields: standing, base_lines (with HeadLines offset), base_bounds, targeted, chest detail/role/items
        var teamRows = new List<TeamBaseRow>
        {
            new TeamBaseRow { Kind = "Furnace", Base = "본 기지", BaseId = "base", Items = { new TeamBaseItem { Key = "station:Furnace@1,1", X = 1, Y = 1, Mine = true, State = "빔" } } },
            new TeamBaseRow { Kind = "chest", Chest = true, Table = true, Base = "본 기지", BaseId = "base", ChestHead = "공용 상자 4개(2초 전 읽음)", ChestCount = 4, OpenedCount = 3, TotalFree = 30, SumText = "본 기지 상자 합(상자 3개) CopperOre 10", UnseenTail = " · 안을 모르는 상자 1개((2,0))", Items = { new TeamBaseItem { Key = "chest:InventoryChest@0,0", X = 0, Y = 0, Mine = true } } },
            new TeamBaseRow { Kind = "chest", Chest = true, Table = true, Outpost = true, Base = "전초기지 tile:100,0", BaseId = "tile:100,0", ChestHead = "공용 상자 1개(5초 전 읽음)", ChestCount = 1, OpenedCount = 1, TotalFree = 18, SumText = "전초기지 tile:100,0 상자 합(상자 1개) 비어 있음", Items = { new TeamBaseItem { Key = "chest:InventoryChest@100,1", X = 100, Y = 1, Mine = true } } },
        };
        var headFacts = new[] { new TeamChestHeadFact { Fill = new ChestFill { Chests = 2, Slots = 18, Free = 18, Empty = 1, Unseen = 1 } } };
        var team = AIShareBoard.FitTeamFacts(null, teamRows, null, null, out _, 900, 600, headFacts);
        var renderedBase = AIShareBoard.RenderBaseLines(team);

        var detailFacts = new ReportStockFacts
        {
            AsOfUnix = unix,
            StandingBaseId = "base",
            Team = team,
            BaseBounds = new List<StockBaseBound>
            {
                new StockBaseBound { Id = "base", X = 0, Y = 0, R = 20, Boxes = new List<(int x1, int y1, int x2, int y2)> { (-10, -10, 10, 10) } },
                new StockBaseBound { Id = "tile:100,0", X = 100, Y = 0, R = 20 },
            },
            Targeted = new List<(int x, int y)> { (70, 70), (2, 0) },
            TargetedTakes = new List<(string item, int x, int y)> { ("TinOre", 70, 70) },
            Chests = new List<StockChestRow>
            {
                new StockChestRow { Key = "chest:InventoryChest@0,0", Id = "InventoryChest", X = 0, Y = 0, BaseId = "base", Opened = true, Free = 10, Slots = 18, OpenedUnix = unix - 2, FromTable = true, TableLive = true, Role = ChestRoleFact.Group(ChestGroup.Mineral), RoleTag = "[광물]", ShownInTeam = true, Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperOre"] = 10 } },
                new StockChestRow { Key = "chest:InventoryChest@1,0", Id = "InventoryChest", X = 1, Y = 0, BaseId = "base", Opened = true, Free = 18, Slots = 18, OpenedUnix = unix - 2, FromTable = true, TableLive = true, Role = ChestRoleFact.None, RoleTag = "", ShownInTeam = true },
                new StockChestRow { Key = "chest:InventoryChest@2,0", Id = "InventoryChest", X = 2, Y = 0, BaseId = "base", Opened = false, Free = 0, Slots = 18, OpenedUnix = 0, FromTable = true, TableStale = true, Role = ChestRoleFact.Keep, RoleTag = "[뺌]", ShownInTeam = true },
                new StockChestRow { Key = "chest:InventoryChest@3,0", Id = "InventoryChest", X = 3, Y = 0, BaseId = "base", Opened = true, Free = 2, Slots = 18, OpenedUnix = unix - 2, FromTable = true, TableLive = true, Role = ChestRoleFact.UnusedAt(1), RoleTag = "[안 씀]", ShownInTeam = true },
                new StockChestRow { Key = "chest:InventoryChest@4,0", Id = "InventoryChest", X = 4, Y = 0, BaseId = "base", Opened = true, Free = 5, Slots = 18, OpenedUnix = unix - 2, FromTable = true, TableLive = true, Role = ChestRoleFact.Groups(new[] { ChestGroup.Mineral, ChestGroup.Block }, 1), RoleTag = "[광물·블록]", ShownInTeam = true },
                new StockChestRow { Key = "chest:CopperChest@50,0", Id = "CopperChest", X = 50, Y = 0, BaseId = "", Opened = true, Free = 6, Slots = 12, OpenedUnix = unix - 30, InView = true, Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["Wood"] = 7 } },
                new StockChestRow { Key = "chest:CopperChest@90,0", Id = "CopperChest", X = 90, Y = 0, BaseId = "", Opened = true, Free = 6, Slots = 12, OpenedUnix = unix - 300, InView = false, Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["Wood"] = 9 } },
                new StockChestRow { Key = "chest:CopperChest@70,70", Id = "CopperChest", X = 70, Y = 70, BaseId = "", Opened = true, Free = 4, Slots = 12, OpenedUnix = unix - 40, GoalTargeted = true, Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["TinOre"] = 12 } },
                new StockChestRow { Key = "chest:CopperChest@71,70", Id = "CopperChest", X = 71, Y = 70, BaseId = "", Opened = false, Free = 0, Slots = 12, OpenedUnix = 0, GoalTargeted = true },
            },
        };
        var root = JsonDocument.Parse(AIReportStock.BridgeJson(detailFacts)).RootElement;
        var bl = root.GetProperty("base_lines");
        var bb = root.GetProperty("base_bounds");
        var tg = root.GetProperty("targeted");
        var tt = root.GetProperty("targeted_takes");
        var ch = root.GetProperty("chests");
        bool headLineIdxOk = bl.GetArrayLength() == 2
            && bl[0].GetProperty("base").GetString() == "base"
            && bl[0].GetProperty("line").GetInt32() == 2
            && renderedBase[2].StartsWith(bl[0].GetProperty("head").GetString(), StringComparison.Ordinal)
            && bl[0].GetProperty("tail").GetString() == " · 안을 모르는 상자 1개((2,0))"
            && bl[1].GetProperty("base").GetString() == "tile:100,0"
            && bl[1].GetProperty("line").GetInt32() == 3;
        bool boundsOk = bb.GetArrayLength() == 2
            && bb[0].GetProperty("id").GetString() == "base" && bb[0].GetProperty("r").GetInt32() == 20
            && bb[0].GetProperty("boxes").GetArrayLength() == 1 && bb[0].GetProperty("boxes")[0][0].GetInt32() == -10
            && bb[1].GetProperty("id").GetString() == "tile:100,0" && bb[1].GetProperty("boxes").GetArrayLength() == 0;
        bool chestsDetailOk = ch[0].GetProperty("opened").GetBoolean() && ch[0].GetProperty("free").GetInt32() == 10 && ch[0].GetProperty("slots").GetInt32() == 18
            && ch[0].GetProperty("from_table").GetBoolean() && ch[0].GetProperty("table_live").GetBoolean() && !ch[0].GetProperty("table_stale").GetBoolean()
            && !ch[0].GetProperty("noway").GetBoolean() && ch[0].GetProperty("prompt_visible").GetBoolean()
            && ch[0].GetProperty("role").GetProperty("kind").GetString() == "groups"
            && ch[0].GetProperty("role").GetProperty("groups")[0].GetString() == "mineral"
            && ch[0].GetProperty("role").GetProperty("tag").GetString() == "[광물]"
            && ch[0].GetProperty("items").GetProperty("CopperOre").GetInt32() == 10
            && ch[1].GetProperty("role").GetProperty("kind").GetString() == "none" && ch[1].GetProperty("role").GetProperty("tag").GetString() == ""
            && ch[1].TryGetProperty("items", out var ch1Items) && ch1Items.EnumerateObject().Count() == 0
            && !ch[2].GetProperty("opened").GetBoolean() && ch[2].GetProperty("table_stale").GetBoolean()
            && ch[2].GetProperty("role").GetProperty("kind").GetString() == "keep" && !ch[2].TryGetProperty("items", out _)
            && ch[3].GetProperty("role").GetProperty("kind").GetString() == "unused"
            && ch[4].GetProperty("role").GetProperty("groups").GetArrayLength() == 2
            && ch[5].GetProperty("prompt_visible").GetBoolean() && !ch[5].TryGetProperty("items", out _)
            && !ch[6].GetProperty("prompt_visible").GetBoolean() && !ch[6].TryGetProperty("items", out _)
            && ch[7].GetProperty("prompt_visible").GetBoolean() && ch[7].GetProperty("items").GetProperty("TinOre").GetInt32() == 12
            && ch[8].GetProperty("prompt_visible").GetBoolean() && !ch[8].TryGetProperty("items", out _);
        Check(root.GetProperty("standing").GetString() == "base"
              && headLineIdxOk && boundsOk
              && tg.GetArrayLength() == 2 && tg[0][0].GetInt32() == 70
              && tt.GetArrayLength() == 1 && tt[0].GetProperty("item").GetString() == "TinOre" && tt[0].GetProperty("x").GetInt32() == 70 && tt[0].GetProperty("y").GetInt32() == 70
              && chestsDetailOk,
            "BridgeJson v2 emits standing, base_lines (HeadLines offset), base_bounds, targeted, targeted_takes, chest detail/roles, and items for opened base or GoalTargeted chests");

        // Area-summary mode (>40 chests): opened GoalTargeted outside chest still emits items, unopened omits items, active chests keep prompt_visible=true
        detailFacts.ChestAreaLines = new List<StockChestAreaLine>
        {
            new StockChestAreaLine { Area = new ChestAreaFact { Id = "area:64,64,32", MinX = 64, MinY = 64, Size = 32, Count = 42, Near = 70f }, OpenedCount = 10 },
        };
        var areaRoot = JsonDocument.Parse(AIReportStock.BridgeJson(detailFacts, false)).RootElement;
        var areaCh = areaRoot.GetProperty("chests");
        Check(areaRoot.GetProperty("outside_lines").GetArrayLength() == 0
              && areaCh[5].GetProperty("prompt_visible").GetBoolean()
              && !areaCh[6].GetProperty("prompt_visible").GetBoolean()
              && areaCh[7].GetProperty("prompt_visible").GetBoolean() && areaCh[7].GetProperty("items").GetProperty("TinOre").GetInt32() == 12
              && areaCh[8].GetProperty("prompt_visible").GetBoolean() && !areaCh[8].TryGetProperty("items", out _)
              && !nwDoc.TryGetProperty("targeted_takes", out _),
            "BridgeJson area-summary mode keeps opened GoalTargeted outside items, omits unopened items, preserves PromptVisible contract, and omits empty targeted_takes");

        // 4) TeamChestHeadFact: HostEvent still renders when the chests were not counted
        string hostOnly = AIChestReport.HeadText(new TeamChestHeadFact { HostEvent = true });
        Check(hostOnly == "본 기지 상자: 호스트 요청 변경 있음",
            $"C1 TeamChestHeadFact renders HostEvent even when the chests were not counted: '{hostOnly}'");

        // 5) Boss reward chest text, chest_ids desc, places line, and body.stock v2 boss_reward flag
        var bossUnopened = new StockChestRow
        {
            Key = "chest:ShamanBossChest@-295,10", Id = "ShamanBossChest", X = -295, Y = 10,
            Dist = 1f, Opened = false, OpenedUnix = 0, SeenUnix = unix, InView = true, BossReward = true,
        };
        var bossOpened = new StockChestRow
        {
            Key = "chest:ShamanBossChest@-295,10", Id = "ShamanBossChest", X = -295, Y = 10,
            Dist = 1f, Opened = true, OpenedUnix = unix, SeenUnix = unix, Free = 12, Slots = 20,
            InView = true, BossReward = true,
            Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["SkullPiece"] = 1 },
        };
        var normalChest = new StockChestRow
        {
            Key = "chest:ShamanBossChest@1,2", Id = "ShamanBossChest", X = 1, Y = 2,
            Dist = 2f, Opened = false, OpenedUnix = 0, SeenUnix = unix, InView = true, BossReward = false,
        };
        string bossTextUnopened = AIReportStock.ChestText(bossUnopened, unix);
        string bossTextOpened = AIReportStock.ChestText(bossOpened, unix);
        string normalTextUnopened = AIReportStock.ChestText(normalChest, unix);
        string idBossUnopened = AIReportStock.ChestIdDesc(new StockChestIdRow { Kind = StockChestIdKind.Chest, ObjectId = "ShamanBossChest", Opened = false, BossReward = true });
        string idBossOpened = AIReportStock.ChestIdDesc(new StockChestIdRow { Kind = StockChestIdKind.Chest, ObjectId = "ShamanBossChest", Opened = true, BossReward = true });
        string idNormalUnopened = AIReportStock.ChestIdDesc(new StockChestIdRow { Kind = StockChestIdKind.Chest, ObjectId = "ShamanBossChest", Opened = false, BossReward = false });
        string placeBossUnopened = AIReportStock.PlaceChestText(new StockPlaceChestRow { Key = "chest:ShamanBossChest@-295,10", Dist = 1f, SeenUnix = unix, BossReward = true, Opened = false }, unix);
        string placeBossOpened = AIReportStock.PlaceChestText(new StockPlaceChestRow { Key = "chest:ShamanBossChest@-295,10", Dist = 1f, SeenUnix = unix, BossReward = true, Opened = true }, unix);
        string placeNormal = AIReportStock.PlaceChestText(new StockPlaceChestRow { Key = "chest:ShamanBossChest@1,2", Dist = 2f, SeenUnix = unix, BossReward = false, Opened = false }, unix);
        var bossBridgeRoot = JsonDocument.Parse(AIReportStock.BridgeJson(new ReportStockFacts { AsOfUnix = unix, Chests = { bossUnopened, normalChest } })).RootElement;
        var bossBridgeChests = bossBridgeRoot.GetProperty("chests");
        bool bossBridgeOk = bossBridgeChests[0].TryGetProperty("boss_reward", out var brProp) && brProp.GetBoolean()
            && !bossBridgeChests[1].TryGetProperty("boss_reward", out _);
        Check(bossTextUnopened == "ShamanBossChest (-295,10) 1칸: 처치 보상, 아직 안 열어 봄"
              && bossTextOpened == "ShamanBossChest (-295,10) 1칸: 처치 보상, 0초 전에 열었을 때 빈 칸 12/20, 든 것 SkullPiece 1"
              && normalTextUnopened == "ShamanBossChest (1,2) 2칸: 안을 아직 못 봄"
              && idBossUnopened == "ShamanBossChest, 처치 보상, 안 열어 봄"
              && idBossOpened == "ShamanBossChest, 처치 보상"
              && idNormalUnopened == "ShamanBossChest, 안 열어 봄"
              && placeBossUnopened == "chest:ShamanBossChest@-295,10 처치 보상 상자, 1칸, 아직 안 열어 봄, 0초 전에 봄"
              && placeBossOpened == "chest:ShamanBossChest@-295,10 처치 보상 상자, 1칸, 0초 전에 봄"
              && placeNormal == "chest:ShamanBossChest@1,2 공용 상자, 2칸, 0초 전에 봄"
              && bossBridgeOk,
            $"Boss reward chest text/chest_ids/places/BridgeJson v2: unopened='{bossTextUnopened}', opened='{bossTextOpened}', place='{placeBossUnopened}', bridge={bossBridgeOk}");
    }
}
