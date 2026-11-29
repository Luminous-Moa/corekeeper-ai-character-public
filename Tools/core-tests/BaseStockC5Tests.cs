using System;
using System.Collections.Generic;
using System.IO;

// 기지 자원 동기화 K3 (2026-11-14, design.md 개정 1 4-1 '표' · 7장 K3, share-review.md R2 · G8): the readers on the base stock table.
// The scenes are run on the Core the game uses, with the chests a member sees as AIBase.KnownChests makes them (Known: the table's
// base chests first, by key, then the memory outside the bases; a table copy's contents are the row's) — KnownLike below — and the
// readers' source text is pinned (BSTC-wiring): every changed place calls KnownChests, which is OwnChests while basestock.on is off.
public static class BaseStockC5Tests
{
    sealed class Mem { public int x, y; public string kind = "Chest"; public bool opened = true, placed; public long seen; public Dictionary<string, int> items = new Dictionary<string, int>(StringComparer.Ordinal); public string Key => $"chest:{kind}@{x},{y}"; }
    // one chest as a member plans with it (AIBase.ChestMem's fields the readers use)
    sealed class Seen { public int x, y; public bool opened, placed, fromTable; public long seen; public Dictionary<string, int> items; public string Where => $"chest:{x},{y}"; }

    static List<Seen> KnownLike(IEnumerable<Mem> memory, ShareBoard b, Func<int, int, string> baseOf)
    {
        var rows = new List<BoardChest>(b.Chests.Values);
        var merged = AIBaseStock.Known(memory, m => m.x, m => m.y, m => m.Key, rows, (x, y) => baseOf(x, y) != null);
        var table = new List<Seen>(); var outside = new List<Seen>();
        foreach (var e in merged)
        {
            if (!e.FromTable) { outside.Add(new Seen { x = e.Mem.x, y = e.Mem.y, opened = e.Mem.opened, placed = e.Mem.placed, seen = e.Mem.seen, items = e.Mem.items }); continue; }
            table.Add(new Seen { x = e.Row.X, y = e.Row.Y, opened = e.Row.Opened, placed = e.HasMem && e.Mem.placed, seen = e.HasMem ? e.Mem.seen : e.Row.SeenMs / 1000, items = e.Row.Items, fromTable = true });
        }
        table.AddRange(outside);
        return table;
    }
    // AIBase.KnownChests while basestock.on is off: the memory itself
    static List<Seen> Own(IEnumerable<Mem> memory) { var l = new List<Seen>(); foreach (var m in memory) l.Add(new Seen { x = m.x, y = m.y, opened = m.opened, placed = m.placed, seen = m.seen, items = m.items }); return l; }
    static int N(Seen s, string item) => s.opened && s.items != null && s.items.TryGetValue(item, out int n) ? n : 0;
    static BoardChest Read(int x, int y, int free, params (string item, int n)[] items)
    {
        var c = new BoardChest { Key = $"chest:Chest@{x},{y}", X = x, Y = y, Free = free, Slots = 18, Opened = true };
        foreach (var (it, n) in items) c.Items[it] = n;
        return c;
    }
    static string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }
    static int Count(string s, string sub) { int n = 0, i = 0; while ((i = s.IndexOf(sub, i, StringComparison.Ordinal)) >= 0) { n++; i += sub.Length; } return n; }

    public static void Run()
    {
        // the base of the C5 scene: the main base round the workbench at (-84,36)
        var bases = new List<ShareBase> { new ShareBase("base", true, -84, 36) };
        string BaseOf(int x, int y) => AIBaseStock.BaseOf(bases, null, x, y);
        const long T = 1_800_002_337_000;
        var P = CraftScriptParams.Default;
        const string Bench = "station:CopperWorkbench@-84,36";

        // BSTC-1: C5M-1's scene with the table, no NewestChestCount — Claude stored CopperBar 3 in chest:-80,37 (R3a read it at once);
        // Gemini's own memory of that chest is its look of t=2273 (Mushroom 6). Gemini's ① rules out of view count the chests beside the
        // workbench from its KnownChests: the table's copy holds the 3 → not short (1 + 3 ≥ 2), the same as C5's fix gave
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            AIBaseStock.Apply(b, st, "base", new List<BoardChest> { Read(-80, 37, 12, ("Mushroom", 6)) }, true, null, BaseOf, T - 64_000);
            var one = AIBaseStock.ApplyOne(b, st, Read(-80, 37, 9, ("Mushroom", 19), ("CopperBar", 3), ("EarPlate", 1), ("Fiber", 2), ("ScrapPart", 4)), BaseOf, T - 31_700);   // Claude's store (NoteOpened)
            var gemini = new List<Mem> { new Mem { x = -80, y = 37, seen = (T - 64_000) / 1000, items = { ["Mushroom"] = 6 } } };
            int Beside(List<Seen> chests) { int n = 0; foreach (var c in chests) if (Math.Sqrt((c.x + 84) * (c.x + 84) + (c.y - 36) * (c.y - 36)) <= AICraft_CraftChestRange) n += N(c, "CopperBar"); return n; }
            int before = Beside(Own(gemini)), after = Beside(KnownLike(gemini, b, BaseOf));
            CraftPick Decide(int chest)
            {
                var f = new CraftFacts { Step = GoalKind.Craft, Now = 0, StepKey = "s1", Hp = 127, MaxHp = 127, Hunger = 80 };
                int bag = 1, need = 2;
                if (bag + chest < need) { f.MaterialShort = true; f.ShortItem = "CopperBar"; f.ShortText = $"CopperBar {bag + chest}/{need}(가방 {bag}, 제작대 곁 상자 {chest})"; }
                var rows = new List<CraftRow> { new CraftRow { Kind = "walk", Key = "walk:" + Bench, ExKey = "walk:" + Bench, Role = CraftRole.StationWalk } };
                return new CraftScriptState(1).Decide(rows, f, P);
            }
            var pb = Decide(before); var pa = Decide(after);
            Program.Check(one.Diffs.Count == 1 && before == 0 && after == 3 && pb.Blocked && pb.BlockedWhy == "재료 부족: CopperBar 1/2(가방 1, 제작대 곁 상자 0)" && !pa.Blocked && pa.Rule == "C3-제작대로",
                $"BSTC-1. C5M-1 on the table: beside the workbench before {before} (Gemini's memory) → blocked; with KnownChests {after} (the table, Claude's store read by R3a) → {pa.Rule}, no NewestChestCount");
        }

        // BSTC-unseen: a base chest only Claude opened (Wood 8) — in Gemini's KnownChests, so its P1 walk puts in a take from it; with
        // its memory alone (off) the craft stays short
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            AIBaseStock.Apply(b, st, "base", new List<BoardChest> { Read(-70, 30, 10, ("Wood", 8)) }, true, null, BaseOf, T);
            var gemini = new List<Mem> { new Mem { x = 40, y = 40, items = { ["Stone"] = 5 } } };   // a ruin chest outside the base
            PlanFillResult Walk(List<Seen> chests)
            {
                var craft = new PlanStep("craft", "WoodenWorkBench", 1, Bench);
                var w = new PlanWorld { ChestRange = 10f };
                w.BagMaterial["Wood"] = 2; w.BagTotal["Wood"] = 2;
                w.Craft = (item, where) => item == "WoodenWorkBench" ? new PlanCraftCost { Costs = new List<(string, int)> { ("Wood", 6) } } : null;
                w.Smelt = (o, where) => null;
                w.NearStation[Bench + "|Wood"] = 0;
                foreach (var c in chests)   // AIPlanner.PlanWorldNow's w.Chests (#5)
                {
                    if (!c.opened || c.items == null) continue;
                    var pc = new PlanChest { Key = $"{c.x},{c.y}", X = c.x, Y = c.y };
                    foreach (var kv in c.items) if (kv.Value > 0) pc.Items[kv.Key] = kv.Value;
                    if (pc.Items.Count > 0) w.Chests.Add(pc);
                }
                return AIPlanMaterials.Fill(new List<PlanStep> { craft }, w);
            }
            var off = Walk(Own(gemini)); var on = Walk(KnownLike(gemini, b, BaseOf));
            bool take = on.Inserts.Count == 1 && on.Inserts[0].steps.Count == 1 && on.Inserts[0].steps[0].Do == "take" && on.Inserts[0].steps[0].Where == "chest:-70,30" && on.Inserts[0].steps[0].Count == 4;
            Program.Check(off.Inserts.Count == 0 && off.Before.Short && take,
                $"BSTC-unseen. a base chest only Claude opened: with Gemini's memory alone no take (short Wood 4); with KnownChests P1 puts in take Wood 4 chest:-70,30 ({AIPlanMaterials.LogLine(on)})");
        }

        // BSTC-where (K5 결함 1d, live-k5/cause.md 1-5): S2's 'take Wood 4 chest:InventoryChest@-76,38' (the team.base / places form) names
        // the chest -76,38 as 'chest:-76,38' does — P1 walks both the same (not short; seg-k-s2 'short (taken, told): Wood need 4 have 0'
        // before); a where of a tile with no chest is still short
        {
            PlanWalkResult TakeWalk(string where)
            {
                var w = new PlanWorld();
                w.Craft = (item, at) => null; w.Smelt = (o, at) => null;
                foreach (var (x, y) in new[] { (-76, 38), (-70, 30) }) { var pc = new PlanChest { Key = $"{x},{y}", X = x, Y = y }; pc.Items["Wood"] = 8; w.Chests.Add(pc); }
                return AIPlanMaterials.Walk(new List<PlanStep> { new PlanStep("take", "Wood", 4, where) }, w);
            }
            var full = TakeWalk("chest:InventoryChest@-76,38"); var tile = TakeWalk("chest:-76,38"); var none = TakeWalk("chest:InventoryChest@-60,20");
            Program.Check(!full.Short && !tile.Short && AIPlanMaterials.ShortText(full) == AIPlanMaterials.ShortText(tile) && none.Short && none.Direct.Count == 1 && none.Direct[0].Have == 0,
                $"BSTC-where (K5 1d). take Wood 4 at chest:InventoryChest@-76,38 and at chest:-76,38: both not short; at a tile with no chest: short 0/4 ({AIPlanMaterials.ShortText(none)})");
        }

        // BSTC-deposit (R2 · G8): the deposit chest comes from the table — a base chest nobody remembers is a candidate; the store goal at
        // it is a known identifier (KnownChestWhere: CheckGoal does not block it), the confirmed store empties the owed, so the next
        // deposit steps have nothing to repeat. With the memory alone (off) there is no candidate (the owed waits in the bag, no store)
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            AIBaseStock.Apply(b, st, "base", new List<BoardChest> { Read(-78, 34, 6, ("CopperBar", 2)), Read(-90, 40, 18) }, true, null, BaseOf, T);
            var grok = new List<Mem> { new Mem { x = 40, y = 40, items = { ["Stone"] = 5 } } };
            List<ShareChestSpot> Spots(List<Seen> chests, string item)   // AIShare.DepositChestIn (#14, #36)
            {
                var l = new List<ShareChestSpot>();
                foreach (var c in chests) l.Add(new ShareChestSpot { Key = c.Where, X = c.x, Y = c.y, Known = true, Route = true, Opened = c.opened, Free = 6, Slots = 18, HasItem = N(c, item), Remembered = !c.fromTable });
                return l;
            }
            var main = bases[0];
            ShareChestSpot Pick(List<Seen> chests) => AIShareClaims.DepositChest(Spots(chests, "CopperBar"), (x, y) => AIShareBases.InBase(main, x, y), -84, 36, 20);
            var onPick = Pick(KnownLike(grok, b, BaseOf)); var offPick = Pick(Own(grok));
            // KnownChestWhere (AIInventory, #21): where is a chest:x,y of a known chest
            bool Known(List<Seen> chests, string where) => chests.Exists(c => c.Where == where);
            var reg = new ShareRegistry();
            reg.AddOwed("Grok", "CopperBar", 4, "Claude", "", "Claude 몫", T);
            bool storeOk = onPick != null && Known(KnownLike(grok, b, BaseOf), onPick.Key);
            int stored = storeOk ? reg.StoreConfirmed("Grok", "CopperBar", 4, "chest:Chest@-78,34", true, T + 1000) : 0;
            Program.Check(onPick != null && onPick.Key == "chest:-78,34" && offPick == null && storeOk && !Known(Own(grok), "chest:-78,34") && stored == 4 && reg.OwedCount("Grok", "CopperBar") == 0
                && reg.DepositFor("Claude").Count == 1 && reg.DepositFor("Claude")[0].Chest == "chest:Chest@-78,34",
                $"BSTC-deposit. the deposit chest {onPick?.Key} (holds CopperBar, nobody remembers it) is picked from the table and is a known identifier (no '알고 있는 상자 식별자가 아님'); the store empties Grok's owed (0 left: no deposit again); off: no candidate");
            // the tidy (T1 · T2) goes through the same DepositChestIn(main): the same pick for a surplus item
            var tidy = AIShareClaims.DepositChest(Spots(KnownLike(grok, b, BaseOf), "Torch"), (x, y) => AIShareBases.InMain(bases, x, y), -84, 36, 20);
            Program.Check(tidy != null && Known(KnownLike(grok, b, BaseOf), tidy.Key), $"BSTC-tidy. the tidy's store picks a table chest ({tidy?.Key}) and its identifier is known");
        }

        // BSTC-rank (#36, G8): on a tie of rank a chest of my memory goes first (its route record fits); different ranks as before; all
        // remembered (off) the nearer as before
        {
            var near = new ShareChestSpot { Key = "chest:1,0", X = 1, Y = 0, Known = true, Route = true, Opened = true, Free = 5, Slots = 18, Remembered = false };
            var far = new ShareChestSpot { Key = "chest:8,0", X = 8, Y = 0, Known = true, Route = true, Opened = true, Free = 5, Slots = 18, Remembered = true };
            var holds = new ShareChestSpot { Key = "chest:12,0", X = 12, Y = 0, Known = true, Route = true, Opened = true, Free = 5, Slots = 18, HasItem = 3, Remembered = false };
            var a = AIShareClaims.DepositChest(new List<ShareChestSpot> { near, far }, ShareTests.Around(0, 0, 20), 0, 0);
            var left = new ShareChestSpot { Key = "chest:-5,0", X = -5, Y = 0, Known = true, Route = true, Opened = true, Free = 5, Slots = 18, Remembered = false };
            var right = new ShareChestSpot { Key = "chest:5,0", X = 5, Y = 0, Known = true, Route = true, Opened = true, Free = 5, Slots = 18, Remembered = true };
            var e = AIShareClaims.DepositChest(new List<ShareChestSpot> { left, right }, ShareTests.Around(0, 0, 20), 0, 0);
            var c = AIShareClaims.DepositChest(new List<ShareChestSpot> { near, far, holds }, ShareTests.Around(0, 0, 20), 0, 0);
            var near2 = new ShareChestSpot { Key = "chest:1,0", X = 1, Y = 0, Known = true, Route = true, Opened = true, Free = 5, Slots = 18 };
            var far2 = new ShareChestSpot { Key = "chest:8,0", X = 8, Y = 0, Known = true, Route = true, Opened = true, Free = 5, Slots = 18 };
            var d = AIShareClaims.DepositChest(new List<ShareChestSpot> { far2, near2 }, ShareTests.Around(0, 0, 20), 0, 0);
            Program.Check(a?.Key == "chest:1,0" && e?.Key == "chest:5,0" && c?.Key == "chest:12,0" && d?.Key == "chest:1,0" && new ShareChestSpot().Remembered,
                "BSTC-rank (share-review-k2 K3 3). same rank: the nearer first (1,0 over my memory's 8,0); at an equal distance my memory's chest (5,0 over -5,0, which the key order would pick); a chest holding the item still first (12,0); all remembered (off): the nearer");
        }

        // BSTC-known: placed / seen time from my memory of the same chest; a table chest I never saw has the row's; a base chest of my
        // memory the table does not have is out; the order is the table's by key, then outside
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            AIBaseStock.Apply(b, st, "base", new List<BoardChest> { Read(-80, 37, 9, ("CopperBar", 3)), Read(-79, 30, 18) }, true, null, BaseOf, T);
            var mem = new List<Mem>
            {
                new Mem { x = 40, y = 40, seen = 11, items = { ["Stone"] = 5 } },
                new Mem { x = -80, y = 37, placed = true, seen = 22, items = { ["Mushroom"] = 6 } },
                new Mem { x = -84, y = 30, seen = 33, items = { ["Wood"] = 1 } },   // broken since: the table has none there
            };
            var k = KnownLike(mem, b, BaseOf);
            string order = string.Join(" ", k.ConvertAll(s => s.Where));
            var t1 = k.Find(s => s.x == -80);
            Program.Check(order == "chest:-79,30 chest:-80,37 chest:40,40" && t1.placed && t1.seen == 22 && N(t1, "CopperBar") == 3 && N(t1, "Mushroom") == 0 && k.Find(s => s.x == -79).seen == T / 1000 && !k.Exists(s => s.x == -84),
                $"BSTC-known. KnownChests: {order} — the table by key first, then outside; placed · seen from my memory, contents from the table; my base chest the table lacks is out");
        }

        // BSTC-rejoin (G-6a-1): a member leaves and comes back — its new state's memory stamp is new, so the cache entry of its old state is
        // not hit even with the same table version; Forget (leaving) drops it too; stamps never repeat
        {
            var cache = new StampCache<List<string>>();
            int oldVer = AIStamp.Next(), tver = 7;
            cache.Put("Gemini", oldVer, tver, new List<string> { "old" });
            bool hitOld = cache.TryGet("Gemini", oldVer, tver, out var o1) && o1[0] == "old";
            int newVer = AIStamp.Next();   // the rejoined member's state (AIBase.State.chestVer's initializer)
            bool missNew = !cache.TryGet("Gemini", newVer, tver, out _);
            cache.Forget("Gemini");
            bool gone = !cache.TryGet("Gemini", oldVer, tver, out _) && cache.Count == 0;
            var seen = new HashSet<int>(); bool unique = true; for (int i = 0; i < 1000; i++) unique &= seen.Add(AIStamp.Next());
            string bas = Src("AIBase.cs"), sh = Src("AIShare.cs");
            Program.Check(hitOld && missNew && gone && unique && newVer != oldVer
                && bas.Contains("public int chestVer = AIStamp.Next();") && !bas.Contains("chestVer++") && bas.Contains("if (_known.TryGet(who, ver, tver, out var hit))")
                && sh.Contains("_mine.Remove(member); AIBase.ForgetKnown(member);"),
                "BSTC-rejoin. leave and come back: the new state's memory stamp misses the old cache entry; leaving forgets it; stamps never repeat; the wiring");
        }

        // BSTC-words: ContentsWhen of a table copy; the chest key's kind
        Program.Check(AIBaseStock.ContentsWords("12초 전", true, false) == "12초 전에 기지 상자 표로 읽었을 때"
            && AIBaseStock.ContentsWords("25분 전", true, true) == "25분 전에 기지 상자 표로 읽었을 때(기지가 멀어 그 뒤로 못 읽음)"
            && AIBaseStock.ContentsWords("3분 전", false, false) == "3분 전에 멤버가 열었을 때(기지 상자 표의 기억 값 — 아직 못 읽음)"
            && AIBaseStock.KindOf("chest:CopperChest@-80,37", out string kind) && kind == "CopperChest" && !AIBaseStock.KindOf("station:Furnace@2,1", out _) && !AIBaseStock.KindOf("chest:-2,1", out _),
            "BSTC-words. ContentsWhen for a table copy (read / read, base far since / a member's memory before the first read); KindOf of a chest key");

        // BSTC-wiring: the readers of design.md 개정 1 4-1 '표' call KnownChests (17 places, 19 lines) and, K5 결함 1a (live-k5/cause.md
        // 1-4 · 1-7), the bag menu's five errand places (24 lines), and, 기지 자원 원칙 1b · 1c (live-k5/principle-gap.md 1-2), the bag menu's
        // lists and words (6 more lines), the life list's signature and ChestCandidates (32 lines; BaseStockPrincipleTests BSTP-1b · 1c),
        // Stale's take-base move (33, BSTP-base), the emptied named chest of an onward take (34, BSTP-onward), the bag menu entry's
        // base chests' sum (35, BSTP-sum), the report's chest_ids with basestock.on (36, K5b N1: K5B-N1);
        // KnownChests is OwnChests while basestock.on is off; the rest keep OwnChests (15 · 16 the
        // report (K4), the upload and MyKeys (K4))
        {
            string inv = Src("AIInventory.cs"), bas = Src("AIBase.cs"), craft = Src("AICraft.cs");
            var want = new Dictionary<string, int> { ["AIBrain.CraftScript.cs"] = 4, ["AIPlanner.Materials.cs"] = 2, ["AIPlanner.Share.cs"] = 1, ["AISmelt.cs"] = 1, ["AICraft.cs"] = 1, ["AIInventory.cs"] = 14, ["AIShare.Deposits.cs"] = 1, ["AIPlaces.cs"] = 1, ["AIFarm.cs"] = 1, ["AIInventoryMenu.cs"] = 13, ["AILife.cs"] = 1 };   // 기지 선택 (2026-11-26): +1 AIInventoryMenu.PickedBaseErrand (#37); 검수 사소 4: +1 AIBrain.CraftScript's picked-base store note (#38); 보관base-통합: +1 the life tree's base-words store list (#39: every main-base chest it knows); bu02 결함 1b: +1 AIBrain.CraftScript's named chest store note (#40)
            var bad = new List<string>(); int total = 0;
            foreach (var kv in want) { int n = Count(Src(kv.Key), "AIBase.KnownChests()"); total += n; if (n != kv.Value) bad.Add($"{kv.Key} {n}≠{kv.Value}"); }
            string known = bas.Substring(Math.Max(0, bas.IndexOf("public static List<ChestMem> KnownChests()", StringComparison.Ordinal)));
            int newest = craft.IndexOf("internal static int NewestChestCount(", StringComparison.Ordinal);
            string nc = newest < 0 ? "" : craft.Substring(newest, Math.Max(0, craft.IndexOf("\n    }\n", newest, StringComparison.Ordinal) - newest));
            Program.Check(bad.Count == 0 && total == 40 && known.IndexOf("if (!AITestSwitches.BaseStock) return OwnChests();", StringComparison.Ordinal) > 0
                && known.IndexOf("if (!AITestSwitches.BaseStock) return OwnChests();", StringComparison.Ordinal) < known.IndexOf("AIShare.BaseChestRows()", StringComparison.Ordinal)
                && nc.IndexOf("if (AITestSwitches.BaseStock) { known = c.openedUnix > 0; return known ? mine : 0; }", StringComparison.Ordinal) > 0
                && nc.IndexOf("if (AITestSwitches.BaseStock)", StringComparison.Ordinal) < nc.IndexOf("AIShare.Board", StringComparison.Ordinal)
                && bas.Contains("internal static string ContentsWhen(ChestMem c) => c.fromTable ? AIBaseStock.ContentsWords(") && Count(bas, "fromTable = true") == 1
                && inv.Contains("var inRange = AIBase.KnownChests().FindAll(memory => BaseWhereChest(world, player, storeMode, memory.tile));")
                && Src("AIShare.Deposits.cs").Contains("Remembered = !c.fromTable || AIBase.Remembers(c) };"),
                $"BSTC-wiring. 40 reader lines call KnownChests (= OwnChests while basestock.on is off){(bad.Count > 0 ? " — " + string.Join(", ", bad) : "")}; NewestChestCount counts the chest itself with the switch on; ContentsWhen's table words only for a table copy; #11 the base list reads the known chests too (a take: the ones in reach at the core; a store: the known main-base chests); #36 Remembered; #37 the picked base errand; #38 its store note; #40 the named chest store note");
        }
        // BSTC-menu (K5 결함 1a): the bag menu's places that make or block an errand row of the ① rules (take · store · the idle deposit)
        // find the chest in KnownChests — S2 'take Wood 4 chest:-76,38' of a chest only the table had got no row; 기지 자원 원칙 1b: the
        // menu's lists and words (:114 :283 :499 :502 :602 :696 :879) read KnownChests too — no OwnChests left (BSTP-1b)
        {
            string menu = Src("AIInventoryMenu.cs");
            string Body(string head) { int i = menu.IndexOf(head, StringComparison.Ordinal); if (i < 0) return ""; int j = menu.IndexOf("\n    }\n", i, StringComparison.Ordinal); return j < 0 ? menu.Substring(i) : menu.Substring(i, j - i); }
            string noWay = Body("private static string GoalChestNoWay("),
                goalErr = Body("private static AICandidate GoalChestErrand("), script = Body("internal static AICandidate ScriptChestErrand("), idle = Body("internal static AICandidate IdleStoreRow(");
            int i0 = menu.IndexOf("private static AIBase.ChestMem Memory(AIInventoryMenuFrame frame)", StringComparison.Ordinal);
            string memoLine = i0 < 0 ? "" : menu.Substring(i0, Math.Max(0, menu.IndexOf("\n    private static bool Readable(", i0, StringComparison.Ordinal) - i0));
            Program.Check(memoLine.Contains("AIBase.KnownChests().Find(c => c.id == frame.chestId && math.all(c.tile == frame.chestTile))") && !memoLine.Contains("OwnChests")
                && noWay.Contains("var memory = AIBase.KnownChests().Find(m => math.all(m.tile == tile)); if (memory == null) return null;") && !noWay.Contains("OwnChests")
                && goalErr.Contains("var memory = AIBase.KnownChests().Find(m => math.all(m.tile == tile)); if (memory == null) return null;") && !goalErr.Contains("OwnChests")
                && script.Contains("var here = observation.pos.xz; var chests = AIBase.KnownChests();") && !script.Contains("OwnChests")
                && idle.Contains("var memory = AIBase.KnownChests().Find(m => m.tile.x == cx && m.tile.y == cy); if (memory == null) return null;") && !idle.Contains("OwnChests")
                && Count(menu, "AIBase.OwnChests()") == 0 && Count(menu, "AIBase.KnownChests()") == 13 && Body("internal static AICandidate PickedBaseErrand(").Contains("var chests = AIBase.KnownChests().FindAll(m => AIBase.InPickedBase(g.where, m.tile) && (g.kind != GoalKind.Store || AIShare.PrepStoreOk(world, m.tile.x, m.tile.y)));") && !menu.Contains("memory: AIBase.OwnChests)"),
                $"BSTC-menu (K5 1a · 원칙 1b). the bag menu's errand places (Memory(frame), GoalChestNoWay, GoalChestErrand, ScriptChestErrand, IdleStoreRow) find the chest in KnownChests; so do the 6 list / word lines and the entry's sum (OwnChests {Count(menu, "AIBase.OwnChests()")}, KnownChests {Count(menu, "AIBase.KnownChests()")})");
        }
    }
    const float AICraft_CraftChestRange = 10f;   // AICraft.CraftChestRange (the button's 10 tiles; a game file, not linked here)
}
