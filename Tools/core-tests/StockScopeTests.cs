using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

// 보고 사실 층 상자 재료 (F1·F2): one chest stock snapshot, named scopes, one way record, one judge.
// STK-way: the way record (ChestRouteBook through AIChestWay) — its rules run here (BC7 runs the book's size rules); the game
// files that write and read it are pinned as source text.
public static class StockScopeTests
{
    static string Scripts => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
    static string Src(string rel) { string p = Path.Combine(Scripts, rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");
    static int Count(string s, string sub) { int n = 0, i = 0; while ((i = s.IndexOf(sub, i, StringComparison.Ordinal)) >= 0) { n++; i += sub.Length; } return n; }
    static string Body(string src, string head) { int i = src.IndexOf(head, StringComparison.Ordinal); if (i < 0) return ""; int j = src.IndexOf("\n    }\n", i, StringComparison.Ordinal); return j < 0 ? src.Substring(i) : src.Substring(i, j - i); }

    internal static StockChest Chest(int x, int y, string baseId, bool opened, params (string item, int n)[] items)
    {
        var c = new StockChest { Key = $"chest:InventoryChest@{x},{y}", X = x, Y = y, BaseId = baseId, FromTable = baseId != "", Opened = opened, Free = 10, Slots = 18 };
        foreach (var (item, n) in items) c.Items[item] = n;
        return c;
    }
    internal static readonly ChestWay NoWayRec = new ChestWay(true, 1700000000, true, 11, 16, "목표 쪽 도구 부족 벽 22개");

    // STK-1 · STK-2: the scopes over one list of chests
    public static void RunScopes()
    {
        var a = Chest(2, 3, "base", true, ("CopperBar", 3), ("CopperOre", 22));
        var b = Chest(9, 8, "base", true, ("CopperBar", 5)); b.Way = NoWayRec;
        var u = Chest(8, 6, "base", false);
        var o = Chest(-32, -1, "", true, ("Wood", 2));
        var ou = Chest(-40, -1, "", false);
        var all = new List<StockChest> { a, b, u, o, ou };
        var bas = AIStockScope.Part(AIStockScope.BaseKey("base"), AIStockScope.BaseLabel("base", true), all.FindAll(c => c.BaseId == "base"), true);
        var know = AIStockScope.Part(AIStockScope.KnowKey, AIStockScope.KnowLabel, all, true);
        var take = AIStockScope.Part(AIStockScope.TakeKey("base:main"), AIStockScope.TakeLabel("base:main"), new[] { a, b, u }, true);
        var near = AIStockScope.Part(AIStockScope.NearKey("station:Furnace@6,-7"), AIStockScope.NearLabel(AIStockScope.NearKind.Smelt), AIStockScope.Near(all, 6, 7), false);
        Program.Check(bas.Count("CopperBar") == 3 && bas.Summed == 1 && bas.NoWay.Count == 1 && bas.NoWay[0] == b && bas.Unseen.Count == 1 && bas.Unseen[0] == u && bas.Label == "본 기지 상자 합"
                      && know.Count("CopperBar") == 3 && know.Count("Wood") == 2 && know.Summed == 2 && know.Unseen.Count == 2 && know.NoWay.Count == 1
                      && take.Count("CopperBar") == 3 && take.NoWay.Count == 1 && take.Label == "꺼낼 상자(where base:main)",
            "STK-1 a chest with no way leaves base · know · take (listed in NoWay); a chest no one read is in no count (listed in Unseen)");
        var nc = AIStockScope.Count(near, "CopperBar");
        Program.Check(near.Count("CopperBar") == 8 && near.Summed == 2 && near.NoWay.Count == 0 && near.Unseen.Count == 1 && nc.N == 8 && nc.Label == "시설 10칸 안 상자"
                      && AIStockScope.UnseenWords(nc.Unseen) == "안을 모르는 상자 1개((8,6))" && !AIStockScope.UnseenWords(nc.Unseen).Contains(" 0개"),
            "STK-1 near (a recipe button draws without walking) counts the chest with no way; its unseen chest is said by place, no number for it");
        var bc = AIStockScope.Count(bas, "CopperBar");
        Program.Check(bc.N == 3 && bc.NoWay.Count == 1 && AIStockScope.NoWayCount(bc, "CopperBar") == 5 && AIStockScope.NoWayWords(bc.NoWay, "CopperBar") == "가는 길 없는 상자 (9,8)에 5"
                      && AIStockScope.Count(bas, "CopperOre").NoWay.Count == 0,
            "STK-1 one item's count: the no-way chests holding it (and only those) with their count");
        Program.Check(AIStockScope.TakeLabel("chest:31,16") == "꺼낼 상자(where chest:31,16)" && AIStockScope.BaseLabel("tile:40,2", false) == "전초기지 tile:40,2 상자 합"
                      && AIStockScope.NearLabel(AIStockScope.NearKind.Craft) == "제작대 10칸 안 상자" && AIStockScope.NearLabel(AIStockScope.NearKind.Hand) == "내 곁 10칸 안 상자",
            "STK-1 the scope names: a named chest's take stays on that chest; an outpost's sum; the craft / hand near");

        // STK-2: within 10 tiles, the 20 nearest — the constants are the craft button's
        var many = new List<StockChest>();
        for (int i = 0; i < 21; i++) many.Add(Chest(0, i % 2 == 0 ? i / 2 : -(i / 2) - 1, "base", true, ("Wood", 1)));
        many.Add(Chest(10, 1, "base", true, ("Wood", 100)));   // 10.05 tiles off
        var n20 = AIStockScope.Near(many, 0, 0);
        string craft = Src("AICraft.cs");
        Program.Check(n20.Count == 20 && !n20.Contains(many[21]) && !n20.Contains(many[20]) && AIStockScope.Part("near:x", "n", n20, false).Count("Wood") == 20
                      && AIStockScope.NearRange == AISmeltRules.ChestRange && craft.Contains("public const float CraftChestRange = AISmeltRules.ChestRange;") && craft.Contains("public const int CraftChestMax = 20;") && AIStockScope.NearMax == 20,
            "STK-2 near: within 10 tiles, the 20 nearest (the 21st and one at 10.05 tiles left out) — AICraft.CraftChestRange · CraftChestMax");
    }

    // STK-4: the judge table shared with the bridge (Tools/ai-bridge/test/stock.test.mjs)
    public static void RunJudge()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fixtures", "stock-judge-table.json");
        var t = (Dictionary<string, object>)AIMemRules.Js.Parse(File.ReadAllText(path));
        var rows = (List<object>)t["rows"]; var bad = new List<string>();
        foreach (Dictionary<string, object> r in rows)
        {
            var unseen = new List<StockChest>();
            foreach (List<object> at in (List<object>)r["unseen"]) unseen.Add(Chest(Convert.ToInt32(at[0]), Convert.ToInt32(at[1]), "", false));
            var v = AIStockJudge.Judge(Convert.ToInt32(r["need"]), Convert.ToInt32(r["bag"]), new StockCount(Convert.ToInt32(r["n"]), null, unseen, "x"));
            string kind = v.Kind == AIStockJudge.Kind.Met ? "met" : v.Kind == AIStockJudge.Kind.Take ? "take" : "short";
            if (kind != (string)r["verdict"] || v.Lack != Convert.ToInt32(r["lack"]) || v.Words != (string)r["words"]) bad.Add($"{r["need"]}/{r["bag"]}/{r["n"]}: {kind} {v.Lack} '{v.Words}'");
        }
        Program.Check(rows.Count >= 8 && bad.Count == 0, $"STK-4 every row of stock-judge-table.json ({rows.Count}) judged the same by AIStockJudge{(bad.Count > 0 ? ": " + string.Join(" | ", bad) : "")}");
        // the fields that judge a need against the bag and a scope's count ask this one judgement
        string pm = NoComments(Src("Core/AIPlanMaterials.cs")), cs = NoComments(Src("AIBrain.CraftScript.cs")), prep = NoComments(Src("AIBrain.Prep.cs")), gc = NoComments(Src("Core/AIGearCompare.cs")), sm = NoComments(Src("AISmelt.cs"));
        var miss = new List<string>();
        if (!pm.Contains("if (AIStockJudge.Short(need, inBag, byStation))") || !pm.Contains("if (AIStockJudge.Short((long)want * per, inBag, byStation))") || !pm.Contains("if (AIStockJudge.Short(want, 0, got))")) miss.Add("plan check (craft · smelt put · take)");
        if (!cs.Contains("bool lacks = AIStockJudge.Short(x.need, bag, chest);") || cs.Contains("bag + chest < x.need")) miss.Add("craft block");
        if (!prep.Contains("var v = AIStockJudge.Judge(x.need, x.have - nearN, nearN);")) miss.Add("craft_needed");
        if (!gc.Contains("var v = AIStockJudge.Judge(g.RepairScrap, Math.Max(0, have.Bag),") || gc.Contains("g.RepairScrap - have.All")) miss.Add("maintain_options 충분");
        if (Count(sm, "AIStockJudge.Short(r.PerOutput, bag, chests)") != 2 || sm.Contains("bag + chests < r.PerOutput")) miss.Add("smelt put short");
        Program.Check(miss.Count == 0, "STK-4 the plan check, the craft block, craft_needed, the maintenance '충분' and the smelt put shortage ask AIStockJudge (the bridge's fact line asks the same table's judge)" + (miss.Count > 0 ? ": not " + string.Join(", ", miss) : ""));
    }

    // STK-5: one name, one scope — the names are AIStockScope's constants, distinct, each explained once in brief.md's scope list
    public static void RunNames()
    {
        var names = new[] { AIStockScope.BaseMainLabel, AIStockScope.KnowLabel, AIStockScope.NearSmeltLabel, AIStockScope.NearCraftLabel, AIStockScope.NearHandLabel,
            AIStockScope.MineLabel, AIStockScope.MineChestLabel, AIStockScope.OutsideLabel, AIStockScope.NoWayMark, AIStockScope.UnseenMark };
        var set = new HashSet<string>(names);
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")).Replace("\r\n", "\n");
        int at = brief.IndexOf("\n- 상자 수의 범위:", StringComparison.Ordinal);
        int end = at < 0 ? -1 : brief.IndexOf("\n- ", at + 2, StringComparison.Ordinal);
        string list = at < 0 ? "" : brief.Substring(at, (end < 0 ? brief.Length : end) - at);
        var heads = new List<string>();
        foreach (var line in list.Split('\n')) if (line.StartsWith("  - ", StringComparison.Ordinal)) { int c = line.IndexOf(": ", StringComparison.Ordinal); if (c > 0) foreach (var h in line.Substring(4, c - 4).Split(new[] { " / " }, StringSplitOptions.None)) heads.Add(h); }
        var missing = new List<string>();
        foreach (var n in names) { int k = heads.FindAll(h => h.StartsWith(n, StringComparison.Ordinal) && (h.Length == n.Length || h[n.Length] == '(')).Count; if (k != 1) missing.Add($"{n}×{k}"); }
        if (heads.FindAll(h => h.StartsWith(AIStockScope.TakeLabelHead.Trim(), StringComparison.Ordinal)).Count != 1) missing.Add("꺼낼 상자(where …)");
        if (heads.FindAll(h => h.StartsWith(AIStockScope.OutpostLabelHead + "tile:x,y" + AIStockScope.SumTail, StringComparison.Ordinal)).Count != 1) missing.Add("전초기지 tile:x,y 상자 합");
        Program.Check(set.Count == names.Length && Count(brief, "\n- 상자 수의 범위:") == 1 && missing.Count == 0 && list.Contains("'공용'은 모든 상자를 누구나 쓴다는 뜻"),
            $"STK-5 the scope names are distinct constants, each explained once in brief.md's '상자 수의 범위' (and what '공용' means){(missing.Count > 0 ? ": " + string.Join(", ", missing) : "")}");
        string words = NoComments(Src("Core/AIStockWords.cs")) + NoComments(Src("Core/AIStockScope.cs"));
        Program.Check(!Regex.IsMatch(words, "공용 \\{|공용 [0-9]"), "STK-5 no value words of the stock say '공용 n'");
    }

    // STK-shared: team.shared's '내가 쓸 수 있는 수' and the maintenance '상자 몫' are one count (AIShare.Usable over ReachStockOf: the
    // board's stock with the no-way chests left out); the recipe button's draw check counts the stock as it is (UsableNear)
    public static void RunShared()
    {
        const string Bar = "CopperBar", A = "chest:InventoryChest@2,3", B = "chest:InventoryAncientChest@31,16";
        Func<int, int, bool> inBase = (x, y) => true, noWay = (x, y) => x == 31 && y == 16;
        ShareBoard Board(int inA, int inB)
        {
            var b = new ShareBoard();
            var ca = new BoardChest { Key = A, X = 2, Y = 3, Opened = true, Free = 5, Slots = 18 }; if (inA > 0) ca.Items[Bar] = inA; b.Chests[A] = ca;
            var cb = new BoardChest { Key = B, X = 31, Y = 16, Opened = true, Free = 11, Slots = 18 }; if (inB > 0) cb.Items[Bar] = inB; b.Chests[B] = cb;
            return b;
        }
        // the S2 scene: CopperBar 5 only in the chest with no way
        var s2 = Board(0, 5);
        var reach = s2.StockOf(Bar, inBase, noWay); var all = s2.StockOf(Bar, inBase);
        var r0 = new ShareRegistry();
        var c0 = r0.Count("Claude", Bar, reach, 1000);
        Program.Check(reach.ChestNow == 0 && reach.NoWayN == 5 && reach.NoWayIn[B] == 5 && reach.InChest[B] == 0 && reach.Detail == $"{B} 5 · 가는 길 없음"
                      && all.ChestNow == 5 && all.NoWayN == 0 && all.Detail == $"{B} 5" && c0.MineNow == 0 && c0.MineChestNow == 0,
            "STK-shared the walking stock (noWay given) leaves the no-way chest out (InChest 0) and keeps what it holds in NoWayN; its detail part says '가는 길 없음'; null: the stock as before");
        string text = AIShareBoard.SharedText(Bar, c0, reach.Detail, "", 5, reach.NoWayN);
        Program.Check(text == $"CopperBar — 지금 5({B} 5 · 가는 길 없음) | 내가 쓸 수 있는 수 지금 0·다 나오면 0(가는 길 없는 상자 몫 5는 뺌) | 내 몫 5"
                      && AIShareBoard.SharedText(Bar, r0.Count("Claude", Bar, all, 1000), all.Detail, "", 5) == $"CopperBar — 지금 5({B} 5) | 내가 쓸 수 있는 수 지금 5·다 나오면 5 | 내 몫 5",
            "STK-shared team.shared (the S2 scene): '지금' counts every chest, '내가 쓸 수 있는 수' the walking share with the no-way share said; no no-way share: the line as before");
        Program.Check(AIStockWords.SharedNoWay(8) == "(가는 길 없는 상자 몫 8은 뺌)" && AIStockWords.SharedNoWay(5) == "(가는 길 없는 상자 몫 5는 뺌)" && AIStockWords.SharedNoWay(0) == "" && AIStockWords.SharedNoWay(10) == "(가는 길 없는 상자 몫 10은 뺌)",
            "STK-shared the left-out share's words (the particle after the number)");
        // (가) a reachable 5 + another's deposit of 5 in the no-way chest: the deposit goes once (DepositNow reads InChest 0)
        var sa = Board(5, 5); var ra = new ShareRegistry();
        ra.AddOwed("Grok", Bar, 5, "Gemini", B, "Gemini 몫", 1000); ra.StoreConfirmed("Grok", Bar, 5, B, true, 1100);
        var ca2 = ra.Count("Claude", Bar, sa.StockOf(Bar, inBase, noWay), 2000);
        Program.Check(ca2.StockNow == 5 && ca2.MineNow == 5 && ca2.OthersBacked == 0 && ra.Count("Claude", Bar, sa.StockOf(Bar, inBase), 2000).MineNow == 5,
            "STK-shared (가) reachable 5 + another's deposit 5 in the no-way chest → '내가 쓸 수 있는 수 지금 5' (the deposit is left out once, not twice)");
        // (나) my deposit in the no-way chest: no part of my chest share now
        var rb = new ShareRegistry();
        rb.AddOwed("Grok", Bar, 4, "Claude", B, "Claude 몫", 1000); rb.StoreConfirmed("Grok", Bar, 4, B, true, 1100);
        var cb2 = rb.Count("Claude", Bar, Board(0, 4).StockOf(Bar, inBase, noWay), 2000); var cb3 = rb.Count("Claude", Bar, Board(0, 4).StockOf(Bar, inBase), 2000);
        Program.Check(cb2.MyBackedChestNow == 0 && cb2.MineChestNow == 0 && cb3.MyBackedChestNow == 4 && cb3.MineChestNow == 4,
            "STK-shared (나) my deposit in the no-way chest is no part of '상자 몫' now (MyBackedChestNow 0); with a way it is (4)");
        // (다) the no-way chest beside the workbench holds 8, another holds 3, I need 5: the button's check (the stock as it is) presses,
        // the walking share is 0, the report's near scope says 8
        var sc = Board(0, 8); var rc = new ShareRegistry();
        rc.Publish(new SharePublish { Member = "Grok", Index = 0, Source = "g", ProgressSig = "s", Claims = new List<ShareClaim> { new ShareClaim { Item = Bar, Count = 3 } } }, 500);
        var near = rc.Count("Claude", Bar, sc.StockOf(Bar, inBase), 1000); var walk = rc.Count("Claude", Bar, sc.StockOf(Bar, inBase, noWay), 1000);
        var need = new DrawNeed { Item = Bar, Need = 5, Bag = 0, NearChests = 8, NearOutside = 0 };
        var bChest = Chest(31, 16, "base", true, (Bar, 8)); bChest.Way = NoWayRec;
        var nearPart = AIStockScope.Part("near:station:CopperWorkbench@30,15", AIStockScope.NearCraftLabel, AIStockScope.Near(new[] { bChest }, 30, 15), false);
        Program.Check(near.MineChestNow == 5 && AIShareRules.ChestDrawCheck(new List<DrawNeed> { need }, _ => near).Count == 0
                      && walk.MineChestNow == 0 && AIShareRules.ChestDrawCheck(new List<DrawNeed> { need }, _ => walk).Count == 1 && nearPart.Count(Bar) == 8,
            "STK-shared (다) a no-way chest beside the workbench (8, another's 3, need 5): the button's check on the stock as it is presses (5), the walking share is 0, near says 8");
        // (다) in the plan check: the craft beside the workbench draws from the Near pocket (the stock as it is) — 5 of the 8 less Grok's 3,
        // not short; a take walking to that chest spends the Now pocket (the walking stock) — 0
        var budget = rc.Budget("Claude", new[] { Bar }, it => sc.StockOf(it, inBase, noWay), 1000, null, it => sc.StockOf(it, inBase));
        const string Bench = "station:CopperWorkbench@30,15";
        PlanWorld PW()
        {
            var pw = new PlanWorld { Share = budget.Copy(), ShareHeld = it => it == Bar };
            pw.NearStation[Bench + "|" + Bar] = 8;
            pw.Craft = (item, where) => { var cc = new PlanCraftCost { OutPerCall = 1 }; cc.Costs.Add((Bar, 5)); return item == "CopperAnvil" ? cc : null; };
            return pw;
        }
        var craftWalk = AIPlanMaterials.Walk(new List<PlanStep> { new PlanStep("craft", "CopperAnvil", 1, Bench) }, PW());
        var takeWorld = PW(); takeWorld.Chests.Add(new PlanChest { Key = "31,16", X = 31, Y = 16, Items = { [Bar] = 8 } });
        var takeWalk = AIPlanMaterials.Walk(new List<PlanStep> { new PlanStep("take", Bar, 5, null) }, takeWorld);
        Program.Check(budget.Left(Bar, ShareSource.Near) == 5 && budget.Left(Bar, ShareSource.Now) == 0 && !craftWalk.Short && takeWalk.Short && takeWalk.Direct[0].Have == 0,
            "STK-shared (다) the plan check: a craft beside the workbench counts the Near pocket (5: not short, as the button), a take walking to the chest the Now pocket (0)");
        var nb = budget.Copy(); int drew = nb.Take(Bar, 5, ShareSource.Near);
        Program.Check(drew == 5 && nb.Left(Bar, ShareSource.Near) == 0 && nb.Left(Bar, ShareSource.Now) == 0 && new ShareBudget(new Dictionary<string, int> { [Bar] = 4 }, null).Left(Bar, ShareSource.Near) == 4,
            "STK-shared a Near draw spends the Near pocket (the walking ones only past the no-way part); no Near pocket given: the Now pocket");
        string sh = NoComments(Src("AIShare.Shares.cs")), wb = NoComments(Src("AIShare.WorldBoard.cs"));
        Program.Check(sh.Contains("stock = ReachStockOf(item);") && sh.Contains("Registry.Budget(AIAgent.Cur.Name, items, ReachStockOf, NowMs, planSource ?? AIPlanner.Cur.Plan.Source ?? \"\", StockOf);") && NoComments(Src("Core/AIPlanMaterials.cs")).Contains("return o + Avail(it, n - o, ShareSource.Near); }")
                      && sh.Contains("public static ShareCount UsableNear(string item) => Registry.Count(AIAgent.Cur.Name, item, StockOf(item), NowMs);")
                      && sh.Contains("AIShareRules.ChestDrawCheck(needs, UsableNear)") && Body(sh, "public static long PressAvailable(").Contains("var c = UsableNear(input);")
                      && Body(sh, "public static int ChestTakeAllowed(").Contains("Usable(item)") && !Body(sh, "public static int ChestTakeAllowed(").Contains("UsableNear")
                      && wb.Contains("public static ShareStock ReachStockOf(string item) => Board.StockOf(item, BoardBase, ChestNoWay);") && wb.Contains("ChestNoWay = AIChestStock.NoWayAt;"),
            "STK-shared the walking count (Usable · Budget · ChestTakeAllowed) reads ReachStockOf; the button's checks (ChestDrawCheck · PressAvailable) read UsableNear (the stock as it is)");
    }

    // STK-3 (basestock.on): team.base's sum and no-way line and body.stock come of the same StockPart — the same items, summed count and
    // no-way chests; the head counts every chest, the sum the chests summed; the no-way line's time is made from the record and now
    public static void RunTeam()
    {
        const long T = 7_000_000_000;
        var bases = new List<ShareBase> { new ShareBase("base", true, 0, 0) };
        string BaseOf(int x, int y) => AIBaseStock.BaseOf(bases, null, x, y);
        BoardChest BC(int x, int y, int free, params (string item, int n)[] items)
        { var c = new BoardChest { Key = $"chest:InventoryChest@{x},{y}", X = x, Y = y, Free = free, Slots = 18, Opened = true }; foreach (var (it, n) in items) c.Items[it] = n; return c; }
        var b = new ShareBoard(); var st = new BaseStockState();
        AIBaseStock.Apply(b, st, "base", new List<BoardChest> { BC(3, 4, 5, ("Wood", 9), ("CopperOre", 22)), BC(-5, 2, 18), BC(12, 16, 11, ("CopperBar", 5)) }, true, null, BaseOf, T - 1_000);
        // the snapshot's chests (as AIChestStock makes them): (12,16) with a no-way record 2 minutes before T
        var chests = new List<StockChest>();
        foreach (var c in b.Chests.Values)
        {
            var sc = new StockChest { Key = c.Key, X = c.X, Y = c.Y, BaseId = "base", FromTable = true, Opened = c.Opened, Free = c.Free, Slots = c.Slots };
            foreach (var kv in c.Items) sc.Items[kv.Key] = kv.Value;
            if (c.X == 12) sc.Way = new ChestWay(true, T / 1000 - 120, true, 11, 16, "목표 쪽 도구 부족 벽 22개");
            chests.Add(sc);
        }
        var part = AIStockScope.Part(AIStockScope.BaseKey("base"), AIStockScope.BaseLabel("base", true), chests, true);
        var head = st.Get("base"); part.Read = head.Read; part.ReadMs = head.ReadMs; part.Stale = head.Stale;   // as AIChestStock fills it
        var parts = new List<StockPart> { part, AIStockScope.Part(AIStockScope.KnowKey, AIStockScope.KnowLabel, chests, true) };
        var t = AIShareBoard.BuildTeam(b, "Claude", new HashSet<string>(), bases, 0, 0, new List<TeamSharedRow>(), "", ms => AIBaseStock.Ago(T, ms), T, st, null, parts);
        string line = t.Base.Find(l => l.StartsWith("공용 상자", StringComparison.Ordinal)) ?? "", way = t.Base.Find(l => l.StartsWith("가는 길 없는 상자", StringComparison.Ordinal)) ?? "";
        string json = AIStockWords.Json(parts, null, T);
        Program.Check(line == "공용 상자 3개(1초 전 읽음): 본 기지 상자 합(상자 2개) CopperOre 22·Wood 9 · chest:InventoryChest@-5,2 빈 칸 18/18 · chest:InventoryChest@3,4 빈 칸 5/18"
                      && line.Contains(AIStockWords.SumPart(part)) && !line.Contains("CopperBar") && !line.Contains("@12,16"),
            $"STK-3 team.base's chest line: the head counts every chest (3), the sum is the base part's (the no-way chest left out) — '{line}'");
        Program.Check(way == "가는 길 없는 상자 chest:InventoryChest@12,16 빈 칸 11/18: CopperBar 5 — 2분 전 (11,16)에서 길 못 찾음(목표 쪽 도구 부족 벽 22개)"
                      && t.ShownIds.Contains("chest:InventoryChest@12,16") && t.Base.IndexOf(way) == t.Base.IndexOf(line) + 1,
            $"STK-3 the no-way chest's own line after the base's line: its identifier (shown: chests / places leave it), contents, '2분 전' from the record, from where, the walk's words — '{way}'");
        Program.Check(json.Contains("\"base:base\":{\"label\":\"본 기지 상자 합\",\"summed\":2,\"read_ago_s\":1,\"stale\":false,\"items\":{\"CopperOre\":22,\"Wood\":9},\"unseen\":[],\"noway\":[{\"at\":[12,16],\"items\":{\"CopperBar\":5}}]}")
                      && json.Contains("\"know\":{\"label\":\"아는 상자 합(남의 몫 포함)\",\"summed\":2,"),
            "STK-3 body.stock's base:base is the same part: label, summed, items and the no-way chest as team.base says them" + (json.Contains("\"base:base\"") ? "" : ": " + json));
        // a table read without the part (parts null): the part is made of the board's chests (no way record known there)
        var t0 = AIShareBoard.BuildTeam(b, "Claude", new HashSet<string>(), bases, 0, 0, new List<TeamSharedRow>(), "", ms => AIBaseStock.Ago(T, ms), T, st);
        Program.Check((t0.Base.Find(l => l.StartsWith("공용 상자", StringComparison.Ordinal)) ?? "").Contains("본 기지 상자 합(상자 3개) CopperBar 5·CopperOre 22·Wood 9 · ") && !t0.Base.Exists(l => l.StartsWith("가는 길 없는 상자", StringComparison.Ordinal)),
            "STK-3 no parts given: the sum of every table chest of the base, no no-way line");
        // the chests field's tail of a chest with no way (outside the bases): when and from where, no walk words (team.base has them)
        Program.Check(AIStockWords.ChestNoWayTail(new ChestWay(true, 1000, true, 2, 5, "벽"), 1120) == " — 가는 길 없음(2분 전 (2,5)에서)" && AIStockWords.ChestNoWayTail(default(ChestWay), 1120) == ""
                      && AIStockWords.ChestNoWayTail(new ChestWay(true, 1000, false, 0, 0, ""), 1030) == " — 가는 길 없음(30초 전)",
            "STK-3 chests: a chest with no way ends ' — 가는 길 없음(2분 전 (2,5)에서)' (the time made at send)");
    }

    // STK-plan: the plan check's take counts the chests the executor takes from for that where (PlanWorld.TakeIn), named by its scope;
    // the smelt tail says the bag and the 10 tiles beside the station, and the base's sum when more lies past them. STK-time (part):
    // the craft block words carry no relative time
    public static void RunPlan()
    {
        PlanWorld W()
        {
            var w = new PlanWorld();
            w.Chests.Add(new PlanChest { Key = "2,3", X = 2, Y = 3, Items = { ["CopperBar"] = 2 } });     // a main-base chest
            w.Chests.Add(new PlanChest { Key = "200,1", X = 200, Y = 1, Items = { ["CopperBar"] = 6 } }); // an outpost's chest
            w.Chests.Add(new PlanChest { Key = "31,16", X = 31, Y = 16, Items = { ["CopperBar"] = 5 } }); // a main-base chest with no way
            w.ChestRoute = c => c.Key != "31,16";
            return w;
        }
        var steps = new List<PlanStep> { new PlanStep("take", "CopperBar", 8, "base:main") };
        var scoped = W(); scoped.TakeIn = (where, item) => c => c.Key != "200,1"; scoped.TakeLabel = where => AIStockScope.TakeLabel(where);
        var walk = AIPlanMaterials.Walk(steps, scoped); var old = AIPlanMaterials.Walk(steps, W());
        // GC1 (이동 재구축 3c-3): the chest found with no way lately counts too (after the chests with a way, said by place): 2 + 5 of 8
        Program.Check(walk.Short && walk.Direct[0].Have == 7 && walk.Direct[0].HaveText == "꺼낼 상자(where base:main); 가는 길 없는 상자 (31,16)에 CopperBar 5"
                      && old.Direct.Count == 0,
            $"STK-plan · GC1 take base:main counts the chests ChestWhere takes (2 + the no-way chest's 5 after it, not the outpost's 6), named '꺼낼 상자(where base:main)', the no-way chest said by place — '{(walk.Direct.Count > 0 ? walk.Direct[0].HaveText : "")}'; no TakeIn: every known chest as before");
        var text = AIPlanMaterials.ShortText(walk);
        Program.Check(text == "계획 재료 부족 예상: CopperBar 1 모자람(1단계 take CopperBar 8 base:main: 7/8 — 꺼낼 상자(where base:main); 가는 길 없는 상자 (31,16)에 CopperBar 5).",
            "STK-plan the plan check's words (2-6 (6)): " + text);
        // the smelt tail: the bag and the chests within 10 tiles of the station, then the base's sum when more of the ore lies past them
        var sw = W();
        sw.Smelt = (output, where) => output == "CopperBar" ? new PlanSmeltCost { Station = "station:Furnace@6,-7", Input = "CopperOre", Per = 1 } : null;
        sw.StationBaseSum = (station, item) => station == "station:Furnace@6,-7" && item == "CopperOre" ? "본 기지 상자 합 CopperOre 22" : "";
        sw.TakeIn = scoped.TakeIn; sw.TakeLabel = scoped.TakeLabel;
        var st = AIPlanMaterials.ShortText(AIPlanMaterials.Walk(steps, sw));
        Program.Check(st != null && st.Contains("CopperBar 제련 가능 0(가방·시설 10칸 안 상자의 CopperOre 0; 본 기지 상자 합 CopperOre 22)"),
            "STK-plan the smelt tail names the scope and the base's sum past it: " + st);
        string pm = Src("AIPlanner.Materials.cs");
        Program.Check(pm.Contains("var part = AIChestStock.TakeIn(server, player, where, iid);") && pm.Contains("w.TakeLabel = where => string.IsNullOrEmpty(where) || where == \"null\" ? AIStockScope.KnowLabel : AIStockScope.TakeLabel(where);")
                      && Src("AIChestStock.cs").Contains("if (AIInventory.ChestWhere(world, player, where, s.Mems[i], item)) l.Add(s.Chests[i]);"),
            "STK-plan the game side: TakeIn is AIChestStock.TakeIn over AIInventory.ChestWhere (the executor's chests); no where: '아는 상자 합(남의 몫 포함)'");
        var f = new CraftFacts { ShortText = "CopperBar 5/8(가방 5, 제작대 10칸 안 상자 0; 본 기지 상자 합 0, 가는 길 없는 상자 (31,16)에 5)", StationNote = "목표가 정한 제작대: station:CopperWorkbench@-18,37", StationKnown = true };
        string words = CraftScriptState.CraftShortWords(f), dflt = CraftScriptState.CraftShortWords(new CraftFacts());
        Program.Check(words.StartsWith("막힌 때 재료 부족: CopperBar 5/8(가방 5, 제작대 10칸 안 상자 0; 본 기지 상자 합 0, 가는 길 없는 상자 (31,16)에 5)", StringComparison.Ordinal)
                      && dflt == "막힌 때 재료 부족: 가방과 제작대 10칸 안 상자를 합해도 모자람" && !Regex.IsMatch(words + dflt, "[0-9]+(초|분|시간) 전"),
            "STK-time the craft block words (why_ended) say the scope and carry no relative time");
        string facts = Src("AIBrain.CraftScript.cs");
        Program.Check(facts.Contains("var basePart = chestsCounted && !hand ? AIChestStock.BaseOfTile(at.x, at.y) : null;") && facts.Contains("return $\"; {basePart.Label} {c.N}{(noWay != \"\" ? \", \" + noWay : \"\")}\";")
                      && facts.Contains("foreach (var w in c.NoWay) if (near == null || !near.In.Exists(n => n.Key == w.Key)) far.Add(w);"),
            "STK-plan the craft block's base words: the station's base sum and its no-way chests not beside the station already (those the near count holds)");
    }

    // STK-gear (STK-5's '공용 n' for the maintenance fields): what a member has of an item is one form in me.gear, the station's build,
    // maintain_options and the new-gear cost — '가방 n·상자 몫 m·무덤 k' (상자 몫 = AIShare.Usable's chest part)
    public static void RunGear()
    {
        var c = new RepairCtx { ScrapBag = 2, ScrapShared = 11, StationKey = "", Build = { ("Wood", 5, 12, 9), ("CopperBar", 5, 5, 0) } };
        Program.Check(AIRepairFacts.Words(1, c) == "수리: 폐품 조각 1(가방 2·상자 몫 11) · 수리대 짓기 Wood 5(가방 12·상자 몫 9)·CopperBar 5(가방 5·상자 몫 0)"
                      && AIRepairFacts.Have(0, 4026, 0, true) == "가방 0·상자 몫 4026·무덤 0" && AIRepairFacts.Have(1, 0, 3) == "가방 1·상자 몫 0·무덤 3",
            "STK-gear me.gear's repair facts and the station's build say '가방 n·상자 몫 m' (2-6 (7)); maintain_options says the graves too");
        var g = new GearCase { Id = "CopperMiningPick", Place = "슬롯 14", Amount = 60, Max = 400, RepairScrap = 1, RepairByGame = true, RepairAt = "@-17,9" };
        string line = AIGearCompare.Line(g, new ScrapHave { Bag = 0, Shared = 4026, Graves = 0 }, new List<SalvageOption>(), "");
        Program.Check(line.Contains("· 가진 ScrapPart 가방 0·상자 몫 4026·무덤 0 → 충분"), "STK-gear maintain_options: " + line);
        string words = NoComments(Src("Core/AIRepairFacts.cs")) + NoComments(Src("Core/AIGearCompare.cs")) + NoComments(Src("Core/AIReportGear.cs")) + NoComments(Src("AIMaintenance.cs")) + NoComments(Src("AIMaintenance.Facts.cs"));
        Program.Check(!Regex.IsMatch(words, "[+·]공용 |\\+내 무덤|가진 \\{b\\.Have\\}") && Src("Core/AIReportGear.cs").Contains("parts.Add($\"{m.ItemId} {m.Need}({AIRepairFacts.Have(m.Bag, m.Shared, 0)})\");")
                      && Src("Core/AIReportGear.cs").Contains("ctx.Build.Add((m.ItemId, m.Need, m.Bag, m.Shared));") && Src("AIMaintenance.cs").Contains("usable = Math.Max(0, AIShare.Usable(ObjectID.ScrapPart.ToString()).MineChestNow)"),
            "STK-gear no maintenance value word says '공용 n' (one form through AIRepairFacts.Have; the counts stay AIShare.Usable's)");
    }

    // STK-open: the craft rules have no 'open a chest to look' branch — a take with no chest errand row ends blocked at once, and brief.md's
    // take line says so. STK-time: the take block words (why_ended) carry no relative time; they name the scope, its no-way chests and
    // its chests no one read inside (2-6 (9))
    public static void RunOpen()
    {
        string core = NoComments(Src("Core/AICraftScript.cs")), cs = NoComments(Src("AIBrain.CraftScript.cs"));
        var f = new CraftFacts { Step = GoalKind.Take, Now = 0f, StepKey = "t", Hp = 100, MaxHp = 100, Hunger = 80, TakeMoved = 2, TakeCount = 8,
            ChestNote = AIStockWords.TakeBlockNote(AIStockScope.TakeLabel("base:main"), 7, "CopperBar", false, true, new[] { Chest(31, 16, "base", true, ("CopperBar", 5)) }, null, null) };
        var p = new CraftScriptState(1).Decide(new List<CraftRow>(), f, CraftScriptParams.Default);
        Program.Check(p.Blocked && p.BlockedWhy == "꺼낼 상자 없음 — 이번 단계에 2/8개는 꺼내 가방에 있음, 나머지 6개: 꺼낼 상자(where base:main) 7개에 CopperBar 없음(다른 기지에서 찾지 않음); 그 범위의 가는 길 없는 상자 (31,16)에 CopperBar 5",
            "STK-open a take with no chest errand row ends blocked at once with the scope's facts (the S2 words): " + p.BlockedWhy);
        Program.Check(!core.Contains("OpenChest") && !core.Contains("C6-상자열어보기") && !cs.Contains("_csOpen") && !cs.Contains("CraftRole.OpenChest") && !cs.Contains("지금 내용은 모름"),
            "STK-open no open-chest role, rule or loading left in the craft rules");
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")).Replace("\r\n", "\n");
        Program.Check(!brief.Contains("열어 본 적 없는 가장 가까운 기지 상자를 열어 보러 간다")
                      && brief.Contains("직접 지목한 where chest:x,y take는 다른 상자·제련으로 대신 채우지 않고 그 상자의 결과와 다른 상자 사실로 막힘을 보고한다.")
                      && brief.Contains("안을 모르는 상자는 where에 그 상자(chest:x,y)를 준 take로 가서 열면 안다."),
            "STK-open brief.md's take line: direct-named take does not replace with other chests/smelt, unseen chest opened via named take");
        var unseen = new List<StockChest> { Chest(-32, -1, "", false) };
        string withUnseen = AIStockWords.TakeBlockNote(AIStockScope.KnowLabel, 9, "Wood", true, false, null, new List<string> { "상자 (2,3)에 Wood 4 있으나 다른 멤버의 몫이라 꺼낼 몫 없음" }, unseen);
        Program.Check(withUnseen == "아는 상자 합(남의 몫 포함) 9개에 꺼낼 수 있는 Wood 없음; 상자 (2,3)에 Wood 4 있으나 다른 멤버의 몫이라 꺼낼 몫 없음; 안을 모르는 상자 1개((-32,-1))"
                      && !Regex.IsMatch(p.BlockedWhy + withUnseen + CraftScriptState.TakeNoChestWhy(0, 3, ""), "[0-9]+(초|분|시간) 전"),
            "STK-time the take block words carry no relative time; a chest that holds it and gives none says why; an unseen chest is said by place: " + withUnseen);
        Program.Check(cs.Contains("var scope = AIChestStock.TakeIn(server, player, Goal.where, Goal.item);") && cs.Contains("AIChestWay.Check(server, player, mem).NoWay") && !Body(cs, "private static void CraftScriptPick(").Contains("ErrandRoute(server, player, mem"),
            "STK-open the take block's scope is the executor's (AIChestStock.TakeIn) and its ways are asked with AIChestWay.Check (a walk finding none is recorded)");
    }

    // STK-body (S9): the bridge's body carries stock beside report (never in it); the bridge reads the chests from it and no longer reads
    // team.base / chests text for a count
    public static void RunBody()
    {
        string pl = Src("AIPlanner.cs"), rp = Src("AIPlanReport.cs"), stock = Src("Core/AIReportStock.cs");
        string bridge = Path.Combine(Repo.Root, "Tools", "ai-bridge");
        string sr = File.ReadAllText(Path.Combine(bridge, "select-retrieve.mjs")), plan = File.ReadAllText(Path.Combine(bridge, "plan.mjs"));
        Program.Check(pl.Contains("\\\"report\\\":{report},\\\"stock\\\":{AIReportStock.BridgeJson(built.Stock)}}}\";")
                      && rp.Contains("Stock = f.Stock,")
                      && !pl.Contains("S.ReportStock")
                      && stock.Contains("public static string BridgeJson(ReportStockFacts f)"),
            "STK-body the body sent to the bridge: {\"member\",…,\"report\":{…},\"stock\":{…}} — stock beside report, made from local BuiltReport.Stock");
        Program.Check(!sr.Contains("TABLE_ROW") && !sr.Contains("tableChests") && !sr.Contains("든 것 합") && sr.Contains("import { readStock, inKnow, knowText, judge, stationsOf, placedOf } from './stock.mjs';")
                      && plan.Contains("stock: body.stock });") && File.Exists(Path.Combine(bridge, "stock.mjs")),
            "STK-body the bridge reads body.stock (stock.mjs) and no team.base text for a count (no table row regex left)");
    }

    // the code review's small ones: the take block's chest count, a named take's scope name, a sum with no chest counted, the outside lines
    public static void RunReview()
    {
        string cs = NoComments(Src("AIBrain.CraftScript.cs"));
        Program.Check(cs.Contains("reach = scope == null ? 0 : scope.Summed - found;") && cs.Contains("if (st.NoUsableProgress(cands.ConvertAll(c => (c.key ?? \"\", c.progress)), now))")
                      && cs.Contains("if (mem != null && asked++ < 4 && AIChestWay.Check(server, player, mem).NoWay) { noWay.Add(c); found++; continue; }"),
            "STK-review the take block: '꺼낼 상자 n개' = the scope's counted chests less those Check found with no way now (as team.base's count); made only in a build with no usable row");
        var w = new PlanWorld { TakeLabel = AIStockScope.TakeLabel };
        w.Chests.Add(new PlanChest { Key = "31,16", X = 31, Y = 16, Items = { ["Wood"] = 2 } });
        var walk = AIPlanMaterials.Walk(new List<PlanStep> { new PlanStep("take", "Wood", 5, "chest:31,16") }, w);
        Program.Check(walk.Short && walk.Direct[0].HaveText == "꺼낼 상자(where chest:31,16)",
            "STK-review a take naming a chest says its scope's name, not '아는 상자': " + (walk.Direct.Count > 0 ? walk.Direct[0].HaveText : ""));
        var none = AIStockScope.Part("base:base", AIStockScope.BaseMainLabel, new[] { Chest(1, 1, "base", false) }, true);
        Program.Check(AIStockWords.SumPart(none) == "본 기지 상자 합(상자 0개 — 셀 수 있는 상자 없음)" && !AIStockWords.SumPart(none).Contains("비어 있음"),
            "STK-review a base sum with no chest counted says so, not '비어 있음' (모르면 모름)");
        string json = AIStockWords.Json(new List<StockPart>(), new List<(int x, int y, int line, Dictionary<string, int> items)> { (-32, -1, 3, new Dictionary<string, int> { ["Wood"] = 2 }) }, 0);
        Program.Check(json.EndsWith("\"outside_lines\":[{\"at\":[-32,-1],\"line\":3,\"items\":{\"Wood\":2}}]") && Src("AIBase.Facts.cs").Contains("stock.OutsideLines.Add(new StockOutsideLine { X = c.X, Y = c.Y, Line = lineIdx, Items = items });"),
            "STK-review outside_lines carry what each outside chest holds (captured as values in AIBase.Facts.cs without static NoteOutsideLines writes)");
    }

    public static void RunWay()
    {
        // the record's rules (the member's failure memory: a way not found, PlanNone)
        var me = new GatherWayTests.Here(); var mem = new AIWayMemory(); me.M.T = 10f;
        mem.NotePlanNone(me, 31, 16, "목표 쪽 도구 부족 벽 22개", "chest:31,16", (11, 16), false, 1); long at0 = me.Unix;
        me.M.T = 10f + mem.P.PlanNoneSeconds - 0.5f; var w = mem.ChestWayAt(me, 31, 16);
        me.M.T = 10f + mem.P.PlanNoneSeconds; bool gone = !mem.ChestWayAt(me, 31, 16).NoWay;
        Program.Check(w.NoWay && w.AtUnix == at0 && w.HasFrom && w.FromX == 11 && w.FromY == 16 && w.Why == "목표 쪽 도구 부족 벽 22개" && gone,
            "STK-way: a record holds the time (unix), where the member stood and the walk's words, and lets go PlanNoneSeconds after the last write");

        string way = NoComments(Src("AIChestWay.cs")), inv = Src("AIInventory.cs"), bas = Src("AIBase.cs"), share = Src("AIPlanner.Share.cs");
        string errand = Body(inv, "internal static string ErrandRoute(");
        Program.Check(way.Contains("public static bool Reaches(TunnelPlan p) => p != null && !p.partial;")
                      && Count(NoComments(inv), ".partial") == 0 && Count(NoComments(bas), ".partial") == 0 && Count(NoComments(share), ".partial") == 0,
            "STK-way: '.partial' is read in AIChestWay.Reaches alone (AIInventory and AIBase ask Reaches before a Found, AIPlanner.Share asks Check)");
        // every Found of the mod: a chest opened (NoteOpened), in reach (steps 0), or a plan that reaches the chest (Reaches) — never a first leg
        var founds = new List<string>();
        foreach (var f in Directory.GetFiles(Scripts, "*.cs", SearchOption.AllDirectories))
        {
            if (f.EndsWith("AIChestWay.cs", StringComparison.Ordinal)) continue;
            foreach (var line in NoComments(File.ReadAllText(f).Replace("\r\n", "\n")).Split('\n'))
                if (line.Contains("AIChestWay.Found(") && !line.Contains("if (AIChestWay.Reaches(plan)) AIChestWay.Found(") && !line.Contains("steps = 0; AIChestWay.Found(memory.tile);") && line.Trim() != "AIChestWay.Found(t);")
                    founds.Add(Path.GetFileName(f) + ": " + line.Trim());
        }
        Program.Check(founds.Count == 0 && bas.Contains("if (AIChestWay.Reaches(plan)) AIChestWay.Found(m.tile);"),
            "STK-way: every AIChestWay.Found is an opened chest, a chest in reach or a plan that reaches it (the store walk too)" + (founds.Count > 0 ? ": " + string.Join(" | ", founds) : ""));
        Program.Check(errand.Contains("{ steps = 0; AIChestWay.Found(memory.tile); return \"상자가 손 닿는 곳에 있음\"; }")
                      && errand.Contains("if (AIChestWay.Reaches(plan)) AIChestWay.Found(memory.tile);")
                      && errand.IndexOf("WayPlanSays.None) plan = null;", StringComparison.Ordinal) is int pocket && pocket >= 0 && pocket < errand.IndexOf("if (plan == null) { noWayWhy", StringComparison.Ordinal)
                      && errand.IndexOf("if (plan == null) { noWayWhy", StringComparison.Ordinal) < errand.IndexOf("AIChestWay.Reaches(plan)", StringComparison.Ordinal)
                      && !errand.Contains("NotFound") && Count(errand, "AIChestWay.Found(") == 2,
            "STK-way: ErrandRoute writes Found only in reach or with a plan that reaches the chest (a first leg leaves the record; a pocket's first leg is no plan: '아는 길 없음(…)', steps -1), never NotFound");
        Program.Check(Body(bas, "public static ChestMem NoteOpened(").Contains("AIChestWay.Found(t);"),
            "STK-way: opening a chest (AIBase.NoteOpened) writes Found — the chest was reached");
        string check = Body(way, "internal static ChestWay Check(");
        Program.Check(check.Contains("if (known.NoWay) return known;") && check.Contains("AIInventory.ErrandRoute(world, player, chest, out int steps, out string why);")
                      && check.Contains("if (steps >= 0) return Of(chest.tile);") && check.Contains("NotFound(chest.tile, AIBody.TileOf(AIBody.Pos(world, player)), why);") && !way.Contains("아는 길 없음(") && inv.Contains("if (plan == null) { noWayWhy = why ?? \"\"; return $\"아는 길 없음({why})\"; }")
                      && share.Contains("if (mem != null) ok = !AIChestWay.Check(server, player, mem).NoWay;") && !share.Contains("ErrandRoute("),
            "STK-way: Check answers a record, else asks ErrandRoute and writes NotFound only when it found no plan; the plan check's chest route asks Check");
        Program.Check(way.Contains("public static ChestWay Of(int2 tile, [CallerFilePath] string file = \"\", [CallerLineNumber] int line = 0) => AIWayLayer.Memory.ChestWayAt(tile, file, line);") && !way.Contains("FirstCached"),
            "STK-way: Of reads the record only (no path search) — the member's failure memory, with its calling place for a read outside the scope");
        // the chest's way is the member's failure memory: no route book is left in the mod
        var touch = new List<string>();
        foreach (var f in Directory.GetFiles(Scripts, "*.cs", SearchOption.AllDirectories))
            if (Regex.IsMatch(NoComments(File.ReadAllText(f).Replace("\r\n", "\n")), @"\bchestRoutes\b|\bChestRoutes\b|\bChestRouteBook\b")) touch.Add(Path.GetFileName(f));
        Program.Check(touch.Count == 0 && way.Contains("internal static void Found(int2 tile) => AIWayLayer.Memory.ChestFound(tile);") && way.Contains("internal static void NotFound(int2 tile, int2? from, string why) => AIWayLayer.Memory.NoteChestNoWay(tile, from, why);"),
            "STK-way: no route book in the mod; Found and NotFound are the failure memory's (a way found, a way not found)" + (touch.Count > 0 ? ": " + string.Join(", ", touch) : ""));
        Program.Check(!bas.Contains("AIChestWay.NotFound(tile, null, \"\");") && bas.Contains("AIChestWay.NotFound(m.tile, AIBody.TileOf(pos), why);") && bas.Contains("if (AIChestWay.Reaches(plan)) AIChestWay.Found(m.tile);")
                      && bas.Contains("AIChestWay.NotFound(c.tile, AIBody.TileOf(pos), w);") && bas.Contains("r.NoRoute = routeCheck && AIChestWay.Of(new int2(x, y)).NoWay;")
                      && Src("AIFarmSeedFetch.cs").Contains("&& !AIChestWay.Of(c.tile).NoWay;"),
            "STK-way: the deciding writers (the store walk and TakeOrGo with where and why; StoredTakeNoRoute none — the take's walk failure is the way layer's) and the readers (StoredRow, the seed count) go through AIChestWay");
    }
}
