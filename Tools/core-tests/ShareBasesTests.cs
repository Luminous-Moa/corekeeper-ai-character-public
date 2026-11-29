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
        var t = AIShareBoard.BuildTeam(b, "Claude", mine, bases, 95, 0, new List<TeamSharedRow>(), "", null, 10);
        string all = string.Join(" | ", t.Base);
        Program.Check(string.Join(",", order) == "0,1,2" && string.Join(",", AIShareBases.ReportOrder(bases, -55, 0)) == "0,2,1"
            && t.Base.Count == 5 && t.Base[0].StartsWith("[본 기지] Furnace 1개: station:Furnace@-79,29") && t.Base[1].StartsWith("[본 기지] 공용 상자 1개: chest:-78,31")
            && t.Base[2].StartsWith("[전초기지 tile:100,0] Furnace 1개: station:Furnace@101,1") && t.Base[3].StartsWith("[전초기지 tile:100,0] 공용 상자 1개: chest:104,2") && t.Base[4].StartsWith("[전초기지 tile:-60,0] Furnace 1개: station:Furnace@-61,2")
            && !all.Contains("@40,0") && t.ShownIds.Contains("station:Furnace@101,1") && t.ShownByKind["Furnace"].Count == 3,
            "BASES3. team.base: the main base's rows first, then each outpost's by distance from me (95,0), each line headed by its base; outside every base not shown: " + all);
        var onlyMain = new ShareBoard(); onlyMain.PutStation(Fur(-79, 29, 2)); onlyMain.PutChest(Chest(-78, 31)); onlyMain.PutStation(Fur(40, 0));
        var tm = AIShareBoard.BuildTeam(onlyMain, "Claude", mine, bases, 95, 0, new List<TeamSharedRow>(), "", null, 10);
        var told = AIShareBoard.BuildTeam(onlyMain, "Claude", mine, -80, 30, new List<TeamSharedRow>(), "", null, 10);
        Program.Check(string.Join("|", tm.Base) == string.Join("|", told.Base) && !string.Join("|", tm.Base).Contains("[본 기지]") && tm.BaseChars == told.BaseChars,
            "BASES3. only the main base has rows: the lines are those of the one shared base before, no label (no growth): " + string.Join(" | ", tm.Base));
        // the budget: details go first (as before, from the last row), then whole outposts from the farthest; the main base stays
        var big = new ShareBoard();
        for (int i = 0; i < 4; i++) big.PutStation(Fur(-80 + i, 30, 1));
        big.PutChest(Chest(-78, 31));
        for (int i = 0; i < 6; i++) { big.PutStation(Fur(100 + i, 1, 1)); big.PutStation(Fur(-60 + i, 1, 1)); }
        for (int i = 0; i < 6; i++) { big.PutChest(Chest(100 + i, 5, "CopperOre", 30 + i)); big.PutChest(Chest(-60 + i, 5, "TinOre", 10 + i)); }
        var bigMine = new HashSet<string>(); foreach (var k in big.Stations.Keys) bigMine.Add(k); foreach (var k in big.Chests.Keys) bigMine.Add(k);
        var rows = AIShareBoard.BaseRows(big, bigMine, bases, 95, 0, null, "Claude", 10);
        var tf = AIShareBoard.FitTeam(null, rows, null, "", 900, 700, 600);
        string fl = string.Join(" | ", tf.Base);
        Program.Check(tf.BaseChars <= 700 && tf.Dropped.Exists(x => x.StartsWith("base.outpost:전초기지 tile:-60,0")) && fl.StartsWith("Furnace 4개") && !fl.Contains("[본 기지]") && fl.Contains("station:Furnace@-77,30")
            && tf.Dropped.IndexOf("base.chest_items") >= 0 && tf.Dropped.IndexOf("base.chest_items") < tf.Dropped.FindIndex(x => x.StartsWith("base.outpost:"))
            && !tf.ShownIds.Contains("station:Furnace@-60,1") && tf.ShownByKind["Furnace"].Contains("station:Furnace@-60,1") && tf.ShownByKind["Furnace"].Count == 16,
            $"BASES3. over the base budget ({tf.BaseChars}/700): the chests' contents first, then whole outposts from the farthest (tile:-60,0 from (95,0)); the main base's rows stay; a dropped outpost's stations carry no identifier (places keeps them) but stay in the place check's snapshot (검수 M1): " + string.Join(",", tf.Dropped));
        // 검수 M1: the main base alone over the budget, an outpost with one idle furnace — its row is dropped, yet a place of a furnace
        // at that outpost goes (the furnace was there when the report went; places carried it), and a furnace put there after still stops it
        var crowd = new ShareBoard();
        for (int i = 0; i < 36; i++) crowd.PutStation(Fur(-83 + i % 6, 27 + i / 6, 1));
        crowd.PutStation(Fur(101, 1));
        var crowdMine = new HashSet<string>(crowd.Stations.Keys);
        var tc = AIShareBoard.BuildTeam(crowd, "Claude", crowdMine, bases, 95, 0, new List<TeamSharedRow>(), "", null, 10);
        PlaceDecision PlaceAtOutpost(TeamText team, ShareBoard now)
        {
            int cx = 100, cy = 2;   // AIPlaceGoal: the snapshot and the stations of the base it places in
            var shown = team.ShownByKind.TryGetValue("Furnace", out var sk) ? sk.FindAll(k => !AISmeltRules.TryStationTile(k, out int kx, out int ky) || AIShareBases.SameBase(bases, kx, ky, cx, cy)) : null;
            var nowOfKind = now.StationsOfKind("Furnace").FindAll(s => AIShareBases.SameBase(bases, s.X, s.Y, cx, cy));
            return AIShareBoard.PlaceCheck("Furnace", 1, true, false, AIShareBases.InAny(bases, cx, cy), 7, shown, nowOfKind);
        }
        var go = PlaceAtOutpost(tc, crowd);
        crowd.PutStation(Fur(103, 3));
        var skip = PlaceAtOutpost(tc, crowd);
        Program.Check(tc.Dropped.Exists(x => x.StartsWith("base.outpost:전초기지 tile:100,0")) && !string.Join("|", tc.Base).Contains("@101,1") && !tc.ShownIds.Contains("station:Furnace@101,1")
            && tc.ShownByKind["Furnace"].Contains("station:Furnace@101,1") && go.Go && !go.Text.Contains("건너뜀") && !skip.Go && skip.Text.Contains("건너뜀") && skip.Text.Contains("@103,3"),
            $"BASES3. 검수 M1: the main base's lines over the budget drop the outpost's row; a place of a furnace at that outpost is still Go ({go.Log}), only a furnace put there after the report stops it ({skip.Log})");
        var tfit = AIShareBoard.FitTeam(null, AIShareBoard.BaseRows(big, bigMine, bases, 95, 0, null, "Claude", 10), null, "");
        Program.Check(tfit.BaseChars <= AIShareBoard.BaseBudget && AIShareBoard.BaseBudget == 1000,
            $"BASES3. the base budget is the one before (1000, net zero): many outposts are fitted into it ({tfit.BaseChars})");
        // 검수 L3: a whole outpost goes at a time (its every row, not only as many rows as the budget needs); once no outpost row is
        // left, the main base's lines have no head — the same lines as with the main base alone
        var two = new ShareBoard();
        two.PutStation(Fur(-79, 29)); two.PutStation(Fur(101, 1));
        two.PutStation(Fur(-61, 2)); two.PutStation(new BoardStation { Key = "station:Kiln@-58,3", Kind = "Kiln", X = -58, Y = 3, SeenMs = 1, Process = true, StateKnown = true });
        var twoMine = new HashSet<string>(two.Stations.Keys);
        List<TeamBaseRow> TwoRows() => AIShareBoard.BaseRows(two, twoMine, bases, 95, 0, null, "Claude", 10);
        int full = AIShareBoard.FitTeam(null, TwoRows(), null, "", 900, 100000, 600).BaseChars;
        var near = TwoRows(); near.RemoveAll(r => r.Base == "전초기지 tile:-60,0");
        int nearChars = AIShareBoard.FitTeam(null, near, null, "", 900, 100000, 600).BaseChars;
        var t1 = AIShareBoard.FitTeam(null, TwoRows(), null, "", 900, full - 1, 600);
        var t2 = AIShareBoard.FitTeam(null, TwoRows(), null, "", 900, nearChars - 1, 600);
        var mainOnly = new ShareBoard(); mainOnly.PutStation(Fur(-79, 29));
        var tMain = AIShareBoard.BuildTeam(mainOnly, "Claude", twoMine, bases, 95, 0, new List<TeamSharedRow>(), "", null, 10);
        string l1 = string.Join(" | ", t1.Base), l2 = string.Join(" | ", t2.Base);
        Program.Check(t1.Base.Count == 2 && !l1.Contains("-60,0") && !l1.Contains("Kiln") && !l1.Contains("@-61,2") && l1.StartsWith("[본 기지] Furnace 1개") && l1.Contains("[전초기지 tile:100,0] Furnace 1개")
            && string.Join(",", t1.Dropped) == "base.outpost:전초기지 tile:-60,0" && t1.ShownByKind["Furnace"].Contains("station:Furnace@-61,2") && t1.ShownByKind["Kiln"].Contains("station:Kiln@-58,3"),
            $"BASES3. 검수 L3: over the budget by a little ({full}/{full - 1}), the farthest outpost goes whole (its Furnace and Kiln rows), the nearer one keeps its head: {l1} ({string.Join(",", t1.Dropped)})");
        Program.Check(t2.Base.Count == 1 && l2 == string.Join(" | ", tMain.Base) && !l2.Contains("[본 기지]") && t2.BaseChars == tMain.BaseChars
            && string.Join(",", t2.Dropped) == "base.outpost:전초기지 tile:-60,0,base.outpost:전초기지 tile:100,0",
            $"BASES3. 검수 L3: every outpost dropped — the main base's line without '[본 기지] ', the bytes of the main base alone: {l2}");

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
        Program.Check(deposit.Contains("길을 알며 자리가 있는 {AIShareBases.Word(SharedBases(), dbase)} 상자 없음) — 가방에 둠")
            && tidy.Contains("길을 아는 {AIShareBases.Word(SharedBases(), main)} 상자 없음)") && Src("AIShare.cs").Contains("공용: {AIShareBases.MainWord(SharedBases())} ({bx},{by})")
            && !deposit.Contains("{dbase.Label} 상자") && !tidy.Contains("길을 아는 본 기지 상자"),
            "BASES5. 검수 L2 wiring: the deposit / tidy 'no chest' events and the /ai share line take their base words from AIShareBases.Word / MainWord");

        // ---- B6 (검수 L4): a change of the world's base list drops AIShare's per-frame copy (read again in the same frame)
        string ab = Src("AIBase.cs");
        int cw = ab.IndexOf("internal static string ChangeWorldBase("), unchanged = ab.IndexOf("if (!changed) {", cw), inval = ab.IndexOf("AIShare.BasesChanged();", cw), save = ab.IndexOf("WorldBaseCache.SaveChange(w, set); _basesRetrySeq = 0;", cw);   // mainfile A5: posted to the record writer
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
    }
}
