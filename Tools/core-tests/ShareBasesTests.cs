// BASES — 공용생활 §11 여러 기지 (2026-11-13 사용자: "기지는 무조건 공용", "파밍 재료는 본 기지에서"; HEAD: 맡기기는 그 시설이 있는
// 기지 상자): the shared bases are the world's bases (AIBase.WorldBases — the main base first, then the outposts). A shared place is
// inside any base; the tidy (T1 · T2) only at the main base with its chests; a deposit of what came out of a station goes to a
// chest of that station's base; team.base by base (main first, then outposts by distance), fitted to the same budget.
// Core/AIShareRules.cs (AIShareBases), Core/AIShareBoard.cs (BaseRows by base, FitTeam), the wiring in AIShare / AIPlanner.Share.
using System;
using System.Collections.Generic;
using System.IO;

public static class ShareBasesTests
{
    static BoardStation Fur(int x, int y, int coming = 0) => new BoardStation { Key = $"station:Furnace@{x},{y}", Kind = "Furnace", X = x, Y = y, SeenMs = 1, Process = true, StateKnown = true, InputItem = coming > 0 ? "CopperOre" : "", InputN = coming * 5, Coming = coming };
    static BoardChest Chest(int x, int y, string item = "Wood", int n = 5) => new BoardChest { Key = $"chest:{x},{y}", X = x, Y = y, Opened = true, Free = 3, Slots = 18, Items = new Dictionary<string, int> { [item] = n }, SeenBy = "Claude", SeenMs = 5, OpenedMs = 5 };

    // BASES3 no-way words: four main-base chests with no way, each with a walk's words over 300 chars, and an outpost — over the base
    // budget the words go from the last line (whole, never cut), before any outpost; the outpost that stayed with words of 80 stays;
    // within the budget the words are said whole
    static void NoWayWords()
    {
        const long now = 10000;
        string Why(int i) => $"기억한 상자 chest:InventoryChest@-7{i},31로 가지 못함: 길 없음(막는 것: 벽·물) — 도구 부족 벽 7개(WallExcavationBorderBlock) (3,{i}) (3,5) (3,6) 외 4칸 · 벽 WallDirtBlock 8칸 (2,-10) (2,-11) (2,-13) 외 5칸 · 물 3칸 (4,4) (4,5) (4,6) · "
            + "내가 보거나 지나간 칸으로는 (1,-3)까지 갈 수 있고, 거기서 목적지 (2,-12)까지 직선 9칸. 목적지 쪽을 막는 것: 벽 WallDirtBlock 8칸 (2,-10) (2,-11) (2,-13) 외 5칸; 물 3칸 (4,4) (4,5) (4,6); 찾기를 400칸에서 멈춤(그 너머는 보지 않음) · 지난 문 닫기 끊김";
        List<TeamBaseRow> Rows(Func<string, string> why, int n)
        {
            var l = new List<TeamBaseRow>();
            for (int i = 0; i < n; i++)
            {
                var c = new StockChest { Key = $"chest:InventoryChest@-7{i},31", X = -70 - i, Y = 31, BaseId = "base", FromTable = true, Opened = true, Free = 11, Slots = 18, Items = { ["CopperBar"] = 5 },
                    Way = new ChestWay(true, now - 120, true, 1, -3, why(Why(i))) };
                l.Add(new TeamBaseRow { Kind = "chest", Chest = true, Table = true, NoWay = true, WayChest = c, NowUnix = now, Base = "본 기지", Items = { new TeamBaseItem { Key = c.Key, X = c.X, Y = c.Y, Mine = true, SeenBy = "", State = "빈 칸 11/18" } } });
            }
            l.Add(new TeamBaseRow { Kind = "Furnace", Base = "전초기지 tile:100,0", Outpost = true, Items = { new TeamBaseItem { Key = "station:Furnace@101,1", X = 101, Y = 1, Mine = true, SeenBy = "", State = "쉼" } } });
            return l;
        }
        var t = AIShareBoard.FitTeamFacts(null, Rows(w => w, 4), null, null, out var tmNoway);
        var old = AIShareBoard.FitTeamFacts(null, Rows(w => w.Substring(0, 80), 4), null, null, out var oldM);
        var tBase = AIShareBoard.RenderBaseLines(t);
        var tDropped = new List<string>(t.Dropped);
        var oldDropped = new List<string>(old.Dropped);
        string all = string.Join(" | ", tBase);
        var dropped = tDropped.FindAll(x => x.StartsWith("base.noway_words:", StringComparison.Ordinal));
        bool firstWhole = tBase[0].EndsWith("길 못 찾음(" + Why(0) + ")"), restBare = tBase.FindAll(l => l.Contains("가는 길 없는 상자") && l.EndsWith("(1,-3)에서 길 못 찾음")).Count == dropped.Count;
        Program.Check(Why(0).Length >= 300 && !oldDropped.Exists(x => x.StartsWith("base.outpost:")) && tmNoway.BaseChars <= AIShareBoard.BaseBudget && all.Contains("[전초기지 tile:100,0] Furnace 1개: station:Furnace@101,1")
              && !tDropped.Exists(x => x.StartsWith("base.outpost:")) && dropped.Count > 0 && dropped.Count < 4 && dropped[0] == "base.noway_words:chest:InventoryChest@-73,31"
              && firstWhole && restBare && !all.Contains("…") && t.HasShownId("chest:InventoryChest@-73,31"),
            $"BASES3 no-way words: four no-way chests with {Why(0).Length}-char words and an outpost over the budget ({tmNoway.BaseChars}/{AIShareBoard.BaseBudget}) — the words go from the last line, whole ({string.Join(",", dropped)}), the first keeps its whole; the outpost stays as it did with 80-char words ({oldM.BaseChars}); the identifiers stay: {all}");
        var one = AIShareBoard.FitTeamFacts(null, Rows(w => w, 1), null, null, out var oneM);
        var oneBase = AIShareBoard.RenderBaseLines(one);
        Program.Check(one.Dropped.Count == 0 && oneBase[0].EndsWith("길 못 찾음(" + Why(0) + ")") && oneBase.Count == 2,
            $"BASES3 no-way words: within the budget the walk's words are said whole ({oneM.BaseChars}): {oneBase[0]}");
    }

    public static void Run()
    {
        var bases = new List<ShareBase> { new ShareBase("base", true, -80, 30), new ShareBase("tile:100,0", false, 100, 0), new ShareBase("tile:-60,0", false, -60, 0) };
        // ---- B1: membership — any base is shared; the nearest base wins; the main base on a tie
        Program.Check(AIShareBases.InAny(bases, -75, 32) && AIShareBases.InAny(bases, 110, 5) && AIShareBases.InAny(bases, -60, 15) && !AIShareBases.InAny(bases, 40, 0) && !AIShareBases.InAny(bases, 0, 0),
            "BASES1. a shared place is inside any base (main (-80,30), outposts (100,0) · (-60,0)); between them, and the core when the host moved the main base, are not");
        Program.Check(AIShareBases.IndexAt(bases, -68, 14) == 2 && AIShareBases.IndexAt(bases, -71, 15) == 0 && AIShareBases.IndexAt(bases, 105, 0) == 1 && AIShareBases.IndexAt(bases, 40, 0) == -1,
            "BASES1. a place in two bases' radii is its nearest base's ((-68,14): the outpost (-60,0); (-71,15): the main base)");
        var tie = new List<ShareBase> { new ShareBase("tile:10,0", false, 10, 0), new ShareBase("base", true, -10, 0) };
        Program.Check(AIShareBases.IndexAt(tie, 0, 0) == 1 && AIShareBases.Main(tie).Id == "base" && AIShareBases.Main(new List<ShareBase>()).X == 0 && AIShareBases.Main(null).Main,
            "BASES1. equally near: the main base; no main base listed: the core (0,0)");
        Program.Check(AIShareBases.InMain(bases, -80, 49) && !AIShareBases.InMain(bases, 100, 0) && !AIShareBases.InMain(bases, -60, 0) && AIShareBases.InMain(bases, -68, 14),
            "BASES1. the tidy's place is the main base's radius only (an outpost is not; an overlap that is nearer an outpost still is the main base's)");
        Program.Check(AIShareBases.SameBase(bases, 100, 0, 110, 10) && !AIShareBases.SameBase(bases, 100, 0, -80, 30) && !AIShareBases.SameBase(bases, 40, 0, 40, 1),
            "BASES1. two places in one base (the place check, the smelt ranking): the same outpost yes, main vs outpost no, outside every base no");
        Program.Check(AIShareBases.Standing(bases, 101, 3).Id == "tile:100,0" && AIShareBases.Standing(bases, 40, 0).Id == "base" && new ShareBase("tile:100,0", false, 100, 0).Label == "전초기지 tile:100,0" && bases[0].Label == "본 기지",
            "BASES1. the base a member works in: the one it stands in, else the main base (AIWorldBaseSet.StandingBase's rule); labels 본 기지 / 전초기지 tile:x,y");

        // ---- B2: the deposit goes to the station's base
        Program.Check(AIShareBases.DepositBase(bases, true, 102, 1, -78, 30, out var d1) && d1.Id == "tile:100,0"
            && AIShareBases.DepositBase(bases, true, 40, 0, 101, 0, out var d2) && d2.Id == "tile:100,0"
            && AIShareBases.DepositBase(bases, false, 0, 0, -79, 31, out var d3) && d3.Main
            && !AIShareBases.DepositBase(bases, false, 0, 0, 40, 0, out _) && !AIShareBases.DepositBase(bases, true, 40, 0, 41, 0, out _),
            "BASES2. the deposit's base: the station's base (an outpost furnace: that outpost, wherever I stand); a station outside every base: the base I am in; none: no deposit now (the owed waits)");
        var spots = new List<ShareChestSpot>
        {
            new ShareChestSpot { Key = "chest:-78,31", X = -78, Y = 31, Known = true, Route = true, Opened = true, Free = 5, HasItem = 3 },
            new ShareChestSpot { Key = "chest:104,2", X = 104, Y = 2, Known = true, Route = true, Opened = true, Free = 5 },
            new ShareChestSpot { Key = "chest:-62,4", X = -62, Y = 4, Known = true, Route = true, Opened = true, Free = 5, HasItem = 9 },
        };
        AIShareBases.DepositBase(bases, true, 101, 1, 99, 0, out var ob);
        var pick = AIShareClaims.DepositChest(spots, ShareTests.Around(ob.X, ob.Y, AIShareBases.R), 99, 0);
        var mainPick = AIShareClaims.DepositChest(spots, ShareTests.Around(AIShareBases.Main(bases).X, AIShareBases.Main(bases).Y, AIShareBases.R), 99, 0);
        Program.Check(pick?.Key == "chest:104,2" && mainPick?.Key == "chest:-78,31",
            "BASES2. an outpost furnace's surplus goes into that outpost's chest (not the main base's chest that already holds the item, not another outpost's); the tidy chest is the main base's");

        // ---- B3: team.base by base, the main base first, then the outposts by distance from me; labels only with an outpost row
        var b = new ShareBoard();
        b.PutStation(Fur(-79, 29, 2)); b.PutChest(Chest(-78, 31));
        b.PutStation(Fur(101, 1)); b.PutChest(Chest(104, 2, "CopperOre", 30));
        b.PutStation(Fur(-61, 2));
        b.PutStation(Fur(40, 0));   // outside every base
        var mine = new HashSet<string> { "station:Furnace@-79,29", "station:Furnace@101,1", "station:Furnace@-61,2", "chest:-78,31", "chest:104,2" };
        var order = AIShareBases.ReportOrder(bases, 95, 0);
        var t = AIShareBoard.BuildTeam(b, "Claude", mine, bases, 95, 0, new List<TeamSharedRow>(), null, null, 10);
        var tBase = AIShareBoard.RenderBaseLines(t);
        string all = string.Join(" | ", tBase);
        Program.Check(string.Join(",", order) == "0,1,2" && string.Join(",", AIShareBases.ReportOrder(bases, -55, 0)) == "0,2,1"
            && tBase.Count == 5 && tBase[0].StartsWith("[본 기지] Furnace 1개: station:Furnace@-79,29") && tBase[1].StartsWith("[본 기지] 공용 상자 1개(") && tBase[1].Contains("chest:-78,31")
            && tBase[2].StartsWith("[전초기지 tile:100,0] Furnace 1개: station:Furnace@101,1") && tBase[3].StartsWith("[전초기지 tile:100,0] 공용 상자 1개(") && tBase[3].Contains("chest:104,2") && tBase[4].StartsWith("[전초기지 tile:-60,0] Furnace 1개: station:Furnace@-61,2")
            && !all.Contains("@40,0") && t.HasShownId("station:Furnace@101,1") && t.ShownByKind["Furnace"].Count == 3,
            "BASES3. team.base: the main base's rows first, then each outpost's by distance from me (95,0), each line headed by its base; outside every base not shown: " + all);
        var onlyMain = new ShareBoard(); onlyMain.PutStation(Fur(-79, 29, 2)); onlyMain.PutChest(Chest(-78, 31)); onlyMain.PutStation(Fur(40, 0));
        var tm = AIShareBoard.BuildTeam(onlyMain, "Claude", mine, bases, 95, 0, new List<TeamSharedRow>(), null, null, out var tmM, 10);
        var told = AIShareBoard.BuildTeam(onlyMain, "Claude", mine, -80, 30, new List<TeamSharedRow>(), null, null, 10);
        var tmBase = AIShareBoard.RenderBaseLines(tm); var toldBase = AIShareBoard.RenderBaseLines(told);
        Program.Check(string.Join("|", tmBase) == string.Join("|", toldBase) && !string.Join("|", tmBase).Contains("[본 기지]") && tmM.BaseChars == AIShareBoard.MeasureTeam(told).BaseChars,
            "BASES3. only the main base has rows: the lines are those of the one shared base before, no label (no growth): " + string.Join(" | ", tmBase));
        // the budget: details go first (as before, from the last row), then whole outposts from the farthest; the main base stays
        var big = new ShareBoard();
        for (int i = 0; i < 4; i++) big.PutStation(Fur(-80 + i, 30, 1));
        big.PutChest(Chest(-78, 31));
        for (int i = 0; i < 6; i++) { big.PutStation(Fur(100 + i, 1, 1)); big.PutStation(Fur(-60 + i, 1, 1)); }
        for (int i = 0; i < 6; i++) { big.PutChest(Chest(100 + i, 5, "CopperOre", 30 + i)); big.PutChest(Chest(-60 + i, 5, "TinOre", 10 + i)); }
        var bigMine = new HashSet<string>(); foreach (var k in big.Stations.Keys) bigMine.Add(k); foreach (var k in big.Chests.Keys) bigMine.Add(k);
        var rows = AIShareBoard.BaseRows(big, bigMine, bases, 95, 0, null, "Claude", 10);
        var tf = AIShareBoard.FitTeamFacts(null, rows, null, null, out var tfM, 900, 700, 600);
        var tfDropped = new List<string>(tf.Dropped);
        string fl = string.Join(" | ", AIShareBoard.RenderBaseLines(tf));
        Program.Check(tfM.BaseChars <= 700 && tfDropped.Exists(x => x.StartsWith("base.outpost:전초기지 tile:-60,0")) && fl.StartsWith("Furnace 4개") && !fl.Contains("[본 기지]") && fl.Contains("station:Furnace@-77,30")
            && !tfDropped.Contains("base.chest_items")
            && !tf.HasShownId("station:Furnace@-60,1") && new List<string>(tf.ShownByKind["Furnace"]).Contains("station:Furnace@-60,1") && tf.ShownByKind["Furnace"].Count == 16,
            $"BASES3. over the base budget ({tfM.BaseChars}/700): whole outposts drop from the farthest (tile:-60,0 from (95,0)); the main base's rows stay; a dropped outpost's stations carry no identifier (places keeps them) but stay in the place check's snapshot: " + string.Join(",", tfDropped));
        // 9b-A19 N3: the head row and mine_owed are values; the answer's station filter snapshot (ShownByKind, noted once per report and
        // read back by source) and the report's dedup ids (ShownIds) stay apart — the budget-dropped outpost Furnace@-60,1 is in the
        // first only. The head row's rendered length is taken off the base budget as the old line was (same drop order, same ids).
        var n3Head = new List<TeamChestHeadFact> { new TeamChestHeadFact { Counted = true, Empty = 8, Unseen = 1, HostEvent = true } };
        var n3Owed = new List<TeamOwedFact> { new TeamOwedFact { Item = "CopperBar", Count = 3, ForMember = "Gemini" } };
        string n3HeadText = AIChestReport.HeadText(n3Head[0]);
        var n3 = AIShareBoard.FitTeamFacts(null, rows, null, n3Owed, out var n3M, 900, 700 + n3HeadText.Length + 3, 600, n3Head);
        var n3Base = AIShareBoard.RenderBaseLines(n3);
        var n3Hist = new ShareReportHistory(); n3Hist.Note(7, n3.CopyShownByKind()); n3Hist.Bind("llm:Claude#7");
        var n3Shown = n3Hist.ShownFor("llm:Claude#7", "Furnace");
        n3Head[0].Empty = 99; n3Owed[0].Count = 99;
        string n3Json = AIShareBoard.RenderTeamJson(n3, s => s);
        Program.Check(n3HeadText == "본 기지 상자: 빈 상자 8 / 못 본 상자 1 · 호스트 요청 변경 있음" && n3Base[0] == n3HeadText
            && string.Join(",", n3.Dropped) == string.Join(",", tf.Dropped) && string.Join("|", n3Base.GetRange(1, n3Base.Count - 1)) == string.Join("|", AIShareBoard.RenderBaseLines(tf))
            && n3M.BaseChars == AIShareBoard.MeasureTeam(n3).BaseChars && n3M.BaseChars == tfM.BaseChars + n3HeadText.Length + 3
            && n3.ShownIds.Count == tf.ShownIds.Count && !n3.HasShownId("station:Furnace@-60,1") && new List<string>(n3.ShownByKind["Furnace"]).Contains("station:Furnace@-60,1")
            && n3Shown != null && new List<string>(n3Shown).Contains("station:Furnace@-60,1") && n3Shown.Count == n3.ShownByKind["Furnace"].Count
            && n3Json.Contains("\"base\":[\"본 기지 상자: 빈 상자 8 / 못 본 상자 1 · 호스트 요청 변경 있음\",") && n3Json.EndsWith(",\"mine_owed\":\"가방에 남의 몫 CopperBar 3(Gemini) — 기지 공용 상자에 맡길 것\"}"),
            "9b-A19 N3. head row and mine_owed as values: the head's rendered length comes off the base budget (drops and ids as without it), ShownByKind (noted, read by source) keeps the dropped outpost station, ShownIds does not; the team keeps copies: " + n3Json);
        var crowd = new ShareBoard();
        for (int i = 0; i < 36; i++) crowd.PutStation(Fur(-83 + i % 6, 27 + i / 6, 1));
        crowd.PutStation(Fur(101, 1));
        var crowdMine = new HashSet<string>(crowd.Stations.Keys);
        var tc = AIShareBoard.BuildTeam(crowd, "Claude", crowdMine, bases, 95, 0, new List<TeamSharedRow>(), null, null, 10);
        PlaceDecision PlaceAtOutpost(TeamFacts team, ShareBoard now)
        {
            int cx = 100, cy = 2;
            var shown = team.ShownByKind.TryGetValue("Furnace", out var sk) ? new List<string>(sk).FindAll(k => !AISmeltRules.TryStationTile(k, out int kx, out int ky) || AIShareBases.SameBase(bases, kx, ky, cx, cy)) : null;
            var nowOfKind = now.StationsOfKind("Furnace").FindAll(s => AIShareBases.SameBase(bases, s.X, s.Y, cx, cy));
            return AIShareBoard.PlaceCheck("Furnace", 1, true, false, AIShareBases.InAny(bases, cx, cy), 7, shown, nowOfKind);
        }
        var go = PlaceAtOutpost(tc, crowd);
        crowd.PutStation(Fur(103, 3));
        var skip = PlaceAtOutpost(tc, crowd);
        var tcDropped = new List<string>(tc.Dropped);
        Program.Check(tcDropped.Exists(x => x.StartsWith("base.outpost:전초기지 tile:100,0")) && !string.Join("|", AIShareBoard.RenderBaseLines(tc)).Contains("@101,1") && !tc.HasShownId("station:Furnace@101,1")
            && new List<string>(tc.ShownByKind["Furnace"]).Contains("station:Furnace@101,1") && go.Go && !go.Text.Contains("건너뜀") && !skip.Go && skip.Text.Contains("건너뜀") && skip.Text.Contains("@103,3"),
            $"BASES3. 검수 M1: the main base's lines over the budget drop the outpost's row; a place of a furnace at that outpost is still Go ({go.Log}), only a furnace put there after the report stops it ({skip.Log})");
        AIShareBoard.FitTeamFacts(null, AIShareBoard.BaseRows(big, bigMine, bases, 95, 0, null, "Claude", 10), null, null, out var tfitM);
        Program.Check(tfitM.BaseChars <= AIShareBoard.BaseBudget && AIShareBoard.BaseBudget == 1000,
            $"BASES3. the base budget is the one before (1000, net zero): many outposts are fitted into it ({tfitM.BaseChars})");
        var two = new ShareBoard();
        two.PutStation(Fur(-79, 29)); two.PutStation(Fur(101, 1));
        two.PutStation(Fur(-61, 2)); two.PutStation(new BoardStation { Key = "station:Kiln@-58,3", Kind = "Kiln", X = -58, Y = 3, SeenMs = 1, Process = true, StateKnown = true });
        var twoMine = new HashSet<string>(two.Stations.Keys);
        List<TeamBaseRow> TwoRows() => AIShareBoard.BaseRows(two, twoMine, bases, 95, 0, null, "Claude", 10);
        AIShareBoard.FitTeamFacts(null, TwoRows(), null, null, out var fullM, 900, 100000, 600);
        int full = fullM.BaseChars;
        var near = TwoRows(); near.RemoveAll(r => r.Base == "전초기지 tile:-60,0");
        AIShareBoard.FitTeamFacts(null, near, null, null, out var nearM, 900, 100000, 600);
        int nearChars = nearM.BaseChars;
        var t1 = AIShareBoard.FitTeamFacts(null, TwoRows(), null, null, 900, full - 1, 600);
        var t2 = AIShareBoard.FitTeamFacts(null, TwoRows(), null, null, out var t2M, 900, nearChars - 1, 600);
        var mainOnly = new ShareBoard(); mainOnly.PutStation(Fur(-79, 29));
        var tMain = AIShareBoard.BuildTeam(mainOnly, "Claude", twoMine, bases, 95, 0, new List<TeamSharedRow>(), null, null, out var tMainM, 10);
        var t1Base = AIShareBoard.RenderBaseLines(t1); var t2Base = AIShareBoard.RenderBaseLines(t2); var tMainBase = AIShareBoard.RenderBaseLines(tMain);
        string l1 = string.Join(" | ", t1Base), l2 = string.Join(" | ", t2Base);
        Program.Check(t1Base.Count == 2 && !l1.Contains("-60,0") && !l1.Contains("Kiln") && !l1.Contains("@-61,2") && l1.StartsWith("[본 기지] Furnace 1개") && l1.Contains("[전초기지 tile:100,0] Furnace 1개")
            && string.Join(",", t1.Dropped) == "base.outpost:전초기지 tile:-60,0" && new List<string>(t1.ShownByKind["Furnace"]).Contains("station:Furnace@-61,2") && new List<string>(t1.ShownByKind["Kiln"]).Contains("station:Kiln@-58,3"),
            $"BASES3. 검수 L3: over the budget by a little ({full}/{full - 1}), the farthest outpost goes whole (its Furnace and Kiln rows), the nearer one keeps its head: {l1} ({string.Join(",", t1.Dropped)})");
        Program.Check(t2Base.Count == 1 && l2 == string.Join(" | ", tMainBase) && !l2.Contains("[본 기지]") && t2M.BaseChars == tMainM.BaseChars
            && string.Join(",", t2.Dropped) == "base.outpost:전초기지 tile:-60,0,base.outpost:전초기지 tile:100,0",
            $"BASES3. 검수 L3: every outpost dropped — the main base's line without '[본 기지] ', the bytes of the main base alone: {l2}");
        NoWayWords();

        // ---- B4: the wiring
        string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
        string sh = Src("AIShare.WorldBoard.cs"), deposit = Src("AIShare.Deposits.cs"), tidy = Src("AIShare.Tidy.cs"), ps = Src("AIPlanner.Share.cs"), sm = Src("AISmelt.cs"), pl = Src("AIPlaces.cs"), cs = Src("AIBrain.CraftScript.cs"), rules = Src("Core/AIShareRules.cs");
        Program.Check(sh.Contains("public static (int x, int y, bool host) SharedBase() { var m = AIBase.WorldBase(); return m.set ? (m.x, m.y, true) : (0, 0, false); }")
            && sh.Contains("foreach (var b in AIBase.WorldBases()) l.Add(new ShareBase(b.id, b.main, b.x, b.y));") && !sh.Contains("BaseFact") && !rules.Contains("SharedBase(IEnumerable")
            && sh.Contains("public static bool InSharedBase(int x, int y) => AIShareBases.InAny(SharedBases(), x, y);") && sh.Contains("public static List<ShareBase> Outposts()"),
            "BASES4. AIShare.SharedBase is the world's main base (AIBase.WorldBase, the core when not set); SharedBases the world's list; no member's BaseFact is read; InSharedBase is any base");
        Program.Check(ps.Contains("if (AIPlanShare.T1(true, S.Plan.HasNext, AtMainBase(server, player), kind))") && ps.Contains("var put = AIPlanShare.Before(leavesHere, leavesMain, shortLeave);") && ps.Contains("var tidy = put.tidy ? AIShare.TidySteps(rest, \"T2\") : null;") && AIPlanShare.Before(true, false, false).tidy == false && AIPlanShare.Before(false, true, false).tidy
            && ps.Contains("bool leavesMain = AIShare.InMainBase(me.x, me.z) && AIPlanShare.LeavesBase(st, mx, my, AIShareRules.TidyRadius);")
            && tidy.Contains("var spot = DepositChestIn(w, p, id, m.X, m.Y, main);") && tidy.Contains("var main = AIShareBases.Main(SharedBases());") && !ps.Contains("AtSharedBase("),
            "BASES4. the tidy (T1 at the plan's end, T2 before leaving) only inside the main base, into the main base's chests — none at an outpost (the surplus is carried home)");
        Program.Check(ps.Contains("bool atBase = AtAnyBase(server, player);") && ps.Contains("if (AIPlanRules.IsHostTrigger(S.PlanTrigger) || !AtAnyBase(server, player)) return;")
            && ps.Contains("try { return AtAnyBase(server, player) ? AIShare.DepositSteps(true, true)")
            && deposit.Contains("if (!AIShareBases.DepositBase(SharedBases(), hasStation, stx, sty, m.X, m.Y, out var dbase)) return res;") && deposit.Contains("var spot = DepositChestIn(m.Server, m.Player, id, m.X, m.Y, dbase);")
            && sm.Contains("spot = AIShare.DepositChestForStation(w, p, Id(output), pos.x, pos.z, k.tile.x, k.tile.y);") && sm.Contains("AIShare.MarkStepOwed(so.owedItems, k?.key);"),
            "BASES4. the deposits: after a step into the chests of its station's base (the smelt split and the step's owed alike); at a plan's front / the idle work into the base I am in; none outside every base");
        Program.Check(pl.Contains("var nowOfKind = AIShare.StationsOfKind(kind).FindAll(b => AIShare.SameBase(b.X, b.Y, t.Center.x, t.Center.y));") && pl.Contains("AIShare.InSharedBase(t.Center.x, t.Center.y)")
            && cs.Contains("var s = AIPlanShare.TeamStationToSee(ofKind, AIShare.MyKeys(), sb.X, sb.Y, AIShareRules.BaseChestRadius, o.pos.x, o.pos.z);")
            && ps.Contains("AIShare.SameBase(b.X, b.Y, nx, ny)) cands.Add(b);") && sh.Contains("AIShareBoard.BuildTeam(Board, a.Name, MyKeys(), SharedBases(), fx, fy,"),
            "BASES4. the place check inside any base against the stations of the base it places in; the team station to see and the smelt ranking within one base; team.base by base");

        // ---- B5 (검수 L2): with no outpost the words are those before the outposts, byte for byte; 본 기지 / 전초기지 only with an outpost
        var lone = new List<ShareBase> { new ShareBase("base", true, -80, 30) };
        string Nochest(IList<ShareBase> l, ShareBase b) => $"(내 기억에 있고 길을 알며 자리가 있는 {AIShareBases.Word(l, b)} 상자 없음)";
        Program.Check(!AIShareBases.HasOutposts(lone) && !AIShareBases.HasOutposts(null) && AIShareBases.HasOutposts(bases)
            && Nochest(lone, lone[0]) == "(내 기억에 있고 길을 알며 자리가 있는 기지 상자 없음)" && AIShareBases.MainWord(lone) == "공용 기지"
            && AIShareBases.Word(bases, bases[1]) == "전초기지 tile:100,0" && AIShareBases.Word(bases, bases[0]) == "본 기지" && AIShareBases.MainWord(bases) == "본 기지",
            "BASES5. 검수 L2: no outpost — '기지 상자 없음' and '/ai share' '공용 기지' as before; with an outpost the deposit names its base (본 기지 / 전초기지 tile:x,y)");
        Program.Check(deposit.Contains("EventRecord.StorageDepositNoChest(") && deposit.Contains("AIShareBases.WordOf(SharedBases(), dbase)")
            && tidy.Contains("EventRecord.StorageTidyNoChest(") && tidy.Contains("AIShareBases.WordOf(SharedBases(), main)") && Src("AIShare.cs").Contains("공용: {AIShareBases.MainWord(SharedBases())} ({bx},{by})")
            && !deposit.Contains("{dbase.Label} 상자") && !tidy.Contains("길을 아는 본 기지 상자"),
            "BASES5. 검수 L2 wiring: the deposit / tidy 'no chest' events and the /ai share line take their base words from AIShareBases.Word / MainWord");

        // ---- B6 (검수 L4): a change of the world's base list drops AIShare's per-frame copy (read again in the same frame)
        string ab = Src("AIBase.cs");
        int cw = ab.IndexOf("internal static BaseChange ChangeWorldBase("), unchanged = ab.IndexOf("if (!c.Changed) {", cw), inval = ab.IndexOf("AIShare.BasesChanged();", cw), save = ab.IndexOf("WorldBaseCache.SaveChange(w, set); _basesRetrySeq = 0;", cw);   // mainfile A5: posted to the record writer
        Program.Check(sh.Contains("internal static void BasesChanged() { _bases = null; _basesFrame = -1; }") && sh.Contains("if (_bases != null && f == _basesFrame) return _bases;")
            && cw > 0 && unchanged > cw && inval > unchanged && inval < save && ab.Split(new[] { "AIShare.BasesChanged()" }, StringSplitOptions.None).Length == 2,
            "BASES6. 검수 L4: AIBase.ChangeWorldBase, once the list changed (before the save), calls AIShare.BasesChanged — the frame cache is dropped; an unchanged list keeps it");

        // ---- B7 (검수 L1, HEAD 결정: 맡기기는 꺼낸 시설의 기지): the deferred deposit (a plan's front, before leaving, the idle work) takes an
        // owed entry only into a chest of the base of the station it came out of, and only when the member is in that base; an
        // entry of no known base keeps the standing base's rule
        var reg = new ShareRegistry();
        reg.AddOwed("Grok", "CopperBar", 4, "Claude", "chest:104,2", "station:Furnace@101,1에서 내 몫 밖으로 꺼냄", 1, from: "station:Furnace@101,1");   // outpost tile:100,0
        reg.AddOwed("Grok", "CopperBar", 2, "Claude", "chest:-78,31", "station:Furnace@-79,29에서 내 몫 밖으로 꺼냄", 2, from: "station:Furnace@-79,29");   // main base
        reg.AddOwed("Grok", "CopperBar", 1, "", "", "station:Furnace@-79,29에서 내 몫 밖으로 꺼냄", 3, from: "station:Furnace@-79,29");                 // main base, surplus
        reg.AddOwed("Grok", "TinBar", 3, "Claude", "", "시험용 표시(/ai share owe)", 4, test: true);                                                    // no station, no chest
        reg.AddOwed("Grok", "IronBar", 2, "", "chest:104,2", "", 5);                                                                                 // no station; its chest is the outpost's
        reg.AddOwed("Grok", "Wood", 5, "", "", "station:Furnace@40,0에서 내 몫 밖으로 꺼냄", 6, from: "station:Furnace@40,0");                      // a station outside every base
        var owedG = reg.Owed("Grok");
        ShareOwed E(string item, string from) => owedG.Find(o => o.Item == item && o.From == from && (item != "CopperBar" || o.ForMember == "Claude"));
        var eOut = E("CopperBar", "station:Furnace@101,1"); var eMain = E("CopperBar", "station:Furnace@-79,29");
        var eTest = E("TinBar", ""); var eChest = E("IronBar", ""); var eWild = E("Wood", "station:Furnace@40,0");
        string Here(int here) => string.Join(",", owedG.FindAll(o => AIShareBases.DepositsHere(bases, o, here)).ConvertAll(o => $"{o.Item}{o.Count}"));
        Program.Check(owedG.Count == 6 && AIShareBases.OwedBaseIndex(bases, eOut) == 1 && AIShareBases.OwedBaseIndex(bases, eMain) == 0 && AIShareBases.OwedBaseIndex(bases, eChest) == 1
            && AIShareBases.OwedBaseIndex(bases, eTest) == -1 && AIShareBases.OwedBaseIndex(bases, eWild) == -1
            && Here(0) == "CopperBar2,CopperBar1,TinBar3,Wood5" && Here(1) == "CopperBar4,TinBar3,IronBar2,Wood5" && Here(2) == "TinBar3,Wood5" && Here(-1) == "",
            $"BASES7. 검수 L1: at the main base only what came out of the main base's furnace (and what has no known base) is deposited; the outpost furnace's 4 and the IronBar meant for the outpost's chest wait for the outpost; at the other outpost only the no-base ones; outside every base nothing (main [{Here(0)}] · outpost [{Here(1)}] · other [{Here(2)}])");
        var gone = new List<ShareBase> { bases[0], bases[2] };   // the outpost tile:100,0 was removed
        Program.Check(AIShareBases.OwedBaseIndex(gone, eOut) == -1 && AIShareBases.DepositsHere(gone, eOut, 0) && AIShareBases.DepositsHere(gone, eChest, 0),
            "BASES7. 검수 L1: the base an entry came from is gone — no known base, the standing base's rule (it is deposited where the member is)");
        Program.Check(AIShareBoard.OwedText(reg.OwedSummed("Grok")) == "CopperBar 6(Claude), CopperBar 1(남는 것), TinBar 3(Claude), IronBar 2(남는 것), Wood 5(남는 것)" && reg.OwedCount("Grok", "CopperBar") == 7 && reg.OwedForOthers("Grok", "CopperBar") == 6,
            "BASES7. 검수 L1: the entries are kept per station, the words sum them per item and owner as before: " + AIShareBoard.OwedText(reg.OwedSummed("Grok")));
        var regOld = new ShareRegistry();
        regOld.AddOwed("Grok", "CopperBar", 4, "Claude", "chest:104,2", "", 1, from: "station:Furnace@101,1"); regOld.AddOwed("Grok", "CopperBar", 2, "Claude", "chest:-78,31", "", 2, from: "station:Furnace@-79,29");
        var regNew = new ShareRegistry();
        regNew.AddOwed("Grok", "CopperBar", 4, "Claude", "chest:104,2", "", 1, from: "station:Furnace@101,1"); regNew.AddOwed("Grok", "CopperBar", 2, "Claude", "chest:-78,31", "", 2, from: "station:Furnace@-79,29");
        int mainChest = AIShareBases.IndexAt(bases, -78, 31);
        int dNew = regNew.StoreConfirmed("Grok", "CopperBar", 2, "chest:-78,31", true, 10, o => AIShareBases.StoreRank(bases, o, mainChest));
        int dOld = regOld.StoreConfirmed("Grok", "CopperBar", 2, "chest:-78,31", true, 10);
        var leftNew = regNew.Owed("Grok"); var leftOld = regOld.Owed("Grok");
        Program.Check(dNew == 2 && leftNew.Count == 1 && leftNew[0].From == "station:Furnace@101,1" && leftNew[0].Count == 4 && regNew.DepositFor("Claude").Exists(d => d.Chest == "chest:-78,31" && d.Count == 2)
            && dOld == 2 && leftOld.Exists(o => o.From == "station:Furnace@101,1" && o.Count == 2),
            "BASES7. 검수 L1: a store of 2 into the main base's chest empties the main furnace's entry (the outpost's 4 still go to the outpost) — without the rank the larger outpost entry would have been cut");
        string ps2 = Src("AIPlanner.Share.cs");
        Program.Check(deposit.Contains("if (atBaseOnly)\n        {\n            var bases = SharedBases(); int here = AIShareBases.IndexAt(bases, m.X, m.Y);\n            int all = owed.Count; owed = owed.FindAll(o => AIShareBases.DepositsHere(bases, o, here));")
            && deposit.IndexOf("owed = owed.FindAll(o => AIShareBases.DepositsHere(bases, o, here));") < deposit.IndexOf("foreach (var o in owed) sum[o.Item] =")
            && deposit.Contains("ms, from: where);") && deposit.Contains("Registry.StoreConfirmed(me, item.ToString(), n, key, inBase, NowMs, o => AIShareBases.StoreRank(bases, o, cb));")
            && !deposit.Contains("foreach (var o in Registry.Owed(member)) parts.Add") && !deposit.Contains("foreach (var o in Registry.Owed(me)) parts.Add") && sh.Contains("foreach (var o in Registry.OwedSummed(e.Member)) if (o.Item == it && e.Member != me)")
            && ps2.Contains("try { return AtAnyBase(server, player) ? AIShare.DepositSteps(true, true)") && ps2.Contains("var dep = AIShare.DepositSteps(true);"),
            "BASES7. 검수 L1 wiring: DepositSteps(true) — the idle work, a plan's front, before leaving, deposit first — keeps only the entries of the base I stand in (or of none) before it sums; NoteOwed records the station; NoteStored ranks; the words are summed");

        // ---- B8 (9b-B3): team.base and team.shared use the same per-report baseFurnaces snapshot (방금 읽음 / 마지막 판독 / 칸 미확인) while execution Board.StockOf stays unchanged
        const long b3Now = 10_000_000;
        var b3Board = new ShareBoard();
        b3Board.PutBaseStationPresence(new BoardStation { Key = "station:Furnace@-79,29", Kind = "Furnace", X = -79, Y = 29, SeenMs = b3Now, Process = true });
        b3Board.PutBaseStationPresence(new BoardStation { Key = "station:Furnace@-78,29", Kind = "Furnace", X = -78, Y = 29, SeenMs = b3Now, Process = true });
        // Put stale execution state on the 3rd furnace to prove unknown report state does NOT leak execution state!
        b3Board.PutStation(new BoardStation { Key = "station:Furnace@-77,29", Kind = "Furnace", X = -77, Y = 29, SeenBy = "Gemini", SeenMs = b3Now - 5000, Process = true, StateKnown = true, StateMs = b3Now - 5000, OutputItem = "CopperBar", OutputN = 9 });
        var b3Furnaces = new Dictionary<string, BaseFurnaceReportState>(StringComparer.Ordinal)
        {
            ["station:Furnace@-79,29"] = new BaseFurnaceReportState(new BoardStation
            {
                Key = "station:Furnace@-79,29", Kind = "Furnace", X = -79, Y = 29, Process = true, StateKnown = true, StateMs = b3Now,
                InputItem = "CopperOre", InputN = 10, OutputItem = "CopperBar", OutputN = 4, ComingItem = "CopperBar", Coming = 2, Left = 7f,
            }, freshRead: true),
            ["station:Furnace@-78,29"] = new BaseFurnaceReportState(new BoardStation
            {
                Key = "station:Furnace@-78,29", Kind = "Furnace", X = -78, Y = 29, Process = true, StateKnown = true, StateMs = b3Now - 120_000,
                InputItem = "TinOre", InputN = 10, OutputItem = "CopperBar", OutputN = 3, ComingItem = "TinBar", Coming = 2, Left = -1f, Blocked = true,
                BlockedWhy = "출력 칸의 CopperBar 때문에 TinBar이(가) 나올 자리 없음",
            }, freshRead: false),
            ["station:Furnace@-77,29"] = new BaseFurnaceReportState(null, freshRead: false),
        };
        var b3Mine = new HashSet<string>(b3Furnaces.Keys, StringComparer.Ordinal);
        var b3Team = AIShareBoard.BuildTeam(b3Board, "Claude", b3Mine, bases, -80, 30, new List<TeamSharedRow>(), null, ms => AIBaseStock.Ago(b3Now, ms), b3Now, null, null, null, b3Furnaces);
        string b3BaseLine = string.Join(" | ", AIShareBoard.RenderBaseLines(b3Team));
        // Actual team.shared path: ReportBaseFurnaceStations + AIShareClaims.EvaluateReportItemShare
        var b3Stations = b3Board.ReportBaseFurnaceStations((x, y) => AIShareBases.InAny(bases, x, y), b3Furnaces);
        var repCopper = AIShareClaims.EvaluateReportItemShare(null, b3Board.ChestStockOf("CopperBar", (x, y) => AIShareBases.InAny(bases, x, y)), b3Stations, "Claude", "CopperBar", b3Now, smeltOrderOn: false, null, null, includeOutsideBase: false);
        var repTin = AIShareClaims.EvaluateReportItemShare(null, b3Board.ChestStockOf("TinBar", (x, y) => AIShareBases.InAny(bases, x, y)), b3Stations, "Claude", "TinBar", b3Now, smeltOrderOn: false, null, null, includeOutsideBase: false);
        var execCopper = b3Board.StockOf("CopperBar", (x, y) => AIShareBases.InAny(bases, x, y));
        // P9B2-8: Compare team.base (adopted) vs recovered smelt_stations (dropped from team) for the same output-blocked furnace
        var blkState = b3Furnaces["station:Furnace@-78,29"].State;
        var tinRec = new SmeltRecipe("TinBar", "TinOre", 5, 4f);
        var blkFact = AIReportWorld.MakeBaseStationFact("station:Furnace@-78,29", -78, 29, blkState, tinRec, null, b3Now / 1000L, true, freshRead: false);
        string recoveredBlk = AIReportWorld.SmeltStationsJson(new ReportWorldFacts { Unix = b3Now / 1000L, Smelt = new SmeltStateFacts { Stations = new List<SmeltStationFact> { blkFact } } }, null, s => s);
        Program.Check(b3BaseLine.Contains("station:Furnace@-79,29 가공 중(CopperOre 10→CopperBar, 약 7초, 출력 4), 방금 읽음")
            && b3BaseLine.Contains("station:Furnace@-78,29 출력이 막혀 멈춤 — 출력을 꺼내면 이어짐(출력 칸의 CopperBar 때문에 TinBar이(가) 나올 자리 없음)(입력 TinOre 10→TinBar 2, 출력 CopperBar 3), 마지막 판독 2분 전")
            && recoveredBlk.Contains("station:Furnace@-78,29: 입력 TinOre 10개(TinBar 2개분), 출력 CopperBar 3개(기지 공용), 출력이 막혀 멈춤")
            && b3BaseLine.Contains("station:Furnace@-77,29 칸 미확인")
            && !b3BaseLine.Contains("관측 기준 추정")
            && repCopper.Valid && repCopper.Stock.StationNow == 7 && repCopper.Stock.StationComing == 2 && repCopper.Count.StockNow == 7 && repCopper.Count.Coming == 2
            && repTin.Valid && repTin.Stock.StationNow == 0 && repTin.Stock.StationComing == 2 && repTin.Count.StockNow == 0 && repTin.Count.Coming == 2
            && execCopper.StationNow == 9 && execCopper.StationComing == 0,
            $"BASES8 (9b-B3/P9B2-8,10). team.base blocked line keeps input/output quantities matching recovered smelt_stations, and ReportBaseFurnaceStations+EvaluateReportItemShare isolates execution StockOf: {b3BaseLine}");
    }
}
