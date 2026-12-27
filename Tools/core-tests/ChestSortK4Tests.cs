// 기지 공용 상자 분류 정리 K4 (2026-11-15, work/2026-11/2026-11-15-상자분류정리/design.md 2-1 ~ 2-4 · 3-1 · 8-1 SORT 4~8 · 11 · 13 · 17 · 42):
// the roles kept (Core/AIChestRoles.cs) — the store file, the sync from the table's rows (first roles once on a Live table, a new row with
// the placed g, a gone row, contents alone change nothing), the host's 뺌 · 정함 · 다시, the place
// check on the roles (review-k12 C9: AssignGroup), and the wiring read from the sources (all behind ChestSortActive, the main base only).
using System;
using System.Collections.Generic;
using System.IO;

public static class ChestSortK4Tests
{
    static void Check(bool ok, string what) => Program.Check(ok, "SORT K4 " + what);
    static readonly Func<string, int> G = ChestSortTests.GroupOf, St = ChestSortTests.StackOf;
    static string K(int x, int y) => ChestSortTests.K(x, y);
    static ChestRoleSyncResult Sync(ChestRoleTable t, List<SortChest> rows, bool fresh = true, Func<int, int, int> placed = null, long unix = 100) =>
        AIChestRoles.Sync(t, rows, fresh, placed ?? ((x, y) => -1), G, St, unix);
    static string KeyOfRank(ChestRoleTable t, int g, int rank) { foreach (var kv in t.Map) if (!kv.Value.Keep && kv.Value.R[g] == rank) return kv.Key; return null; }

    public static void Run()
    {
        // ---- 2-2 · 검수 B5 · 17a: the first roles only on a fresh table of Live rows
        var rows = ChestSortTests.Base18();
        var r0 = Sync(null, rows, false);
        var seed = ChestSortTests.Base18(); seed[0].Live = false;
        var r1 = Sync(null, seed);
        Check(r0.Skipped && r0.Table == null && !r0.Changed && r1.Skipped && r1.Table == null, "2-2 · B5 the table stale / a Seed row: no roles made, nothing to save");
        var r2 = Sync(null, rows);
        var t = r2.Table;
        Check(r2.Changed && t != null && t.Assigned && t.Seen.Count == 18 && t.Label(K(2, -2)) == "[광물]" && t.Label(K(-4, 1)) == "[블록]" && r2.Log[0].StartsWith("first k=18", StringComparison.Ordinal),
            $"5 first roles once on the Live table (k=18), every chest seen: {r2.Log[0]}");

        // ---- 8 steady: contents alone change no role
        var before = AIChestRoles.Text(t, rows);
        ChestSortTests.At(rows, -4, 1).Items["CopperOre"] = 30; ChestSortTests.At(rows, 2, -2).Items.Clear();
        var r3 = Sync(t, rows);
        Check(!r3.Changed && ReferenceEquals(r3.Table, t) && AIChestRoles.Text(t, rows) == before, "8 steady: put in / taken out → the same roles, nothing saved");

        // ---- 6 · 2-3 · 검수 B8: a new row — the placed g (the check's '놓는 중' g) → g's next chest; none (k ≥ 6) → spare
        int maxMin = t.MaxRank(ChestGroup.Mineral);
        var rowsA = ChestSortTests.Base18(); rowsA.Add(ChestSortTests.C(K(6, 6), 6, 6)); rowsA.Add(ChestSortTests.C(K(7, 7), 7, 7));
        var r4 = Sync(t, rowsA, true, (x, y) => x == 6 && y == 6 ? ChestGroup.Mineral : -1);
        t = r4.Table;
        Check(r4.Changed && t.Rank(K(6, 6), ChestGroup.Mineral) == maxMin + 1 && t.Get(K(6, 6)).By == "놓기" && t.Label(K(7, 7)) == "여분" && t.Seen.Contains(K(7, 7)) && t.Seen.Count == 20,
            $"6 a chest placed through the check → [광물{maxMin + 1}]; one placed by the host (no g) → 여분; both seen ({string.Join("; ", r4.Log)})");

        // ---- 7: a row gone — the second chest of the group becomes the first
        string second = KeyOfRank(t, ChestGroup.Mineral, 2);
        var rowsG = rowsA.FindAll(c => c.Key != K(2, -2));
        var r5 = Sync(t, rowsG);
        t = r5.Table;
        Check(second != null && r5.Changed && t.Rank(second, ChestGroup.Mineral) == 1 && t.Get(K(2, -2)) == null && !t.Seen.Contains(K(2, -2)),
            $"7 gone: [광물] 2,-2 → its second {second} is the first now ({string.Join("; ", r5.Log)})");

        // ---- U2: 뺌 (keep) — its roles move as when it goes; 풀기 → spare
        var rk = ChestSortTests.Base18(); var tk = Sync(null, rk).Table;
        string gear = KeyOfRank(tk, ChestGroup.Gear, 1);
        tk = AIChestRoles.SetKeep(tk, rk, gear, true, 200);
        string gear1 = KeyOfRank(tk, ChestGroup.Gear, 1);
        Check(gear != null && tk.Keep(gear) && tk.Label(gear) == "[뺌]" && gear1 != null && gear1 != gear, $"U2 뺌: {gear} left out ([뺌]), [장비] moved to {gear1}");
        tk = AIChestRoles.SetKeep(tk, rk, gear, false, 300);
        Check(!tk.Keep(gear) && tk.Label(gear) == "여분" && tk.Get(gear).By == "호스트", "U2 뺌 풀기: back in as a spare");

        // ---- 정함: the host's role — that chest first, the others of the group one down, ranks packed
        var rh = ChestSortTests.Base18(); var th = Sync(null, rh).Table;
        th = AIChestRoles.HostSet(th, K(-1, -3), ChestGroup.Mineral, 400);
        var ranks = new List<int>(); foreach (var kv in th.Map) if (kv.Value.R[ChestGroup.Mineral] > 0) ranks.Add(kv.Value.R[ChestGroup.Mineral]);
        ranks.Sort();
        bool packed = true; for (int i = 0; i < ranks.Count; i++) if (ranks[i] != i + 1) packed = false;
        Check(th.Rank(K(-1, -3), ChestGroup.Mineral) == 1 && th.Rank(K(2, -2), ChestGroup.Mineral) == 2 && th.Get(K(-1, -3)).By == "호스트" && packed,
            $"정함: -1,-3 → [광물], the old first 2,-2 → [광물2], ranks {string.Join(",", ranks)}");

        // ---- 다시: the first roles again from the contents now, keep marks kept; not fresh → nothing
        var ta = AIChestRoles.SetKeep(Sync(null, ChestSortTests.Base18()).Table, ChestSortTests.Base18(), K(3, 1), true, 500);
        var again = AIChestRoles.Again(ta, ChestSortTests.Base18(), true, G, St, 600);
        Check(again != null && again.Keep(K(3, 1)) && again.Seen.Count == 18 && AIChestRoles.Again(ta, ChestSortTests.Base18(), false, G, St, 600) == null,
            "다시: assigned again with the keep chest kept; a stale table → not done");

        // ---- 2-1: the file — written and read back the same (bundles, keep, seen; a spare is the absence of roles)
        var small = new List<SortChest> { ChestSortTests.C(K(0, 0), 0, 0, ("CopperOre", 3)), ChestSortTests.C(K(1, 0), 1, 0, ("Mushroom", 4)), ChestSortTests.C(K(2, 0), 2, 0, ("TinSword", 1)) };
        var tb = Sync(null, small).Table;
        var store = new ChestRoleStore(); store.Bases["base"] = tb; store.Bases["main2"] = ta;
        string text = store.Write();
        var back = ChestRoleStore.Parse(text);
        bool same = back != null && back.Bases.Count == 2;
        if (same) foreach (var id in new[] { "base", "main2" })
            {
                var a = store.Get(id); var b = back.Get(id);
                if (b == null || a.Assigned != b.Assigned || a.Seen.Count != b.Seen.Count) { same = false; break; }
                foreach (var k in a.Seen) if (a.Label(k) != b.Label(k) || a.Keep(k) != b.Keep(k)) same = false;
            }
        Check(same && tb.Label(K(0, 0)).Contains("·") && back.Get("base").Label(K(0, 0)) == tb.Label(K(0, 0)) && back.Write() == text,
            $"2-1 chest-roles.json: written and read back the same (a bundle {tb.Label(K(0, 0))}, keep, seen) and written again byte for byte");
        Check(ChestRoleStore.Parse("") != null && ChestRoleStore.Parse("").Bases.Count == 0 && ChestRoleStore.Parse("{\"v\":2}") == null && ChestRoleStore.Parse("not json") == null
              && ChestRoleStore.Parse("{\"v\":1,\"bases\":{\"base\":3}}") == null,
            "2-1 no file → an empty store; another form → null (not used, never saved over)");

        // ---- 13 · 6 a chest placed with no group of its own: a spare in a base of k >= 6; one placed for a group (the widen store's): that group's next chest
        ChestRoleTable Placed(int group)
        {
            var marks = new ChestPlacingBoard(); marks.Begin("base", "Claude", group, 0); int left = marks.Placed("base", "Claude", 1000);
            var after = new List<SortChest>(ChestSortTests.Base18()) { ChestSortTests.C(K(8, 8), 8, 8) };
            return Sync(Sync(null, ChestSortTests.Base18()).Table, after, true, (px, py) => px == 8 && py == 8 ? left : -1).Table;
        }
        var asSpare = Placed(-1); var asBlock = Placed(ChestGroup.Block);
        Check(asSpare.Spare(K(8, 8)) && asBlock.Rank(K(8, 8), ChestGroup.Block) >= 1, $"13 · 6 the placed chest: 여분 with no group ({asSpare.Label(K(8, 8))}), [블록] when placed for the blocks ({asBlock.Label(K(8, 8))})");
        var tf = Sync(null, ChestSortTests.Base18()).Table;
        Check(AIChestSort.TakeSpare(tf, K(-1, -3), ChestGroup.Mineral, 700) && tf.Rank(K(-1, -3), ChestGroup.Mineral) >= 1, "11 · C9 TakeSpare makes a spare the group's next chest");

        Ledger();
        Review34();
        Wiring();
    }

    // the facility ledger (stands · kept): a chest the host moves keeps its roles, no other chest's roles change (a base with a bundle chest)
    static void Ledger()
    {
        List<SortChest> Rows(params (int x, int y, string item)[] at) { var l = new List<SortChest>(); foreach (var c in at) l.Add(c.item == null ? ChestSortTests.C(K(c.x, c.y), c.x, c.y) : ChestSortTests.C(K(c.x, c.y), c.x, c.y, (c.item, 3))); return l; }
        ChestRoleTable Synced(ChestRoleTable t, List<SortChest> now, HashSet<string> standing, HashSet<string> lines, out bool changed)
        {
            var r = AIChestRoles.Sync(t, now, true, (x, y) => -1, G, St, 900, k => standing.Contains(k), k => standing.Contains(k) || lines.Contains(k));
            changed = r.Changed; return r.Table;
        }
        string Labels(ChestRoleTable t, params string[] keys) => string.Join(" ", Array.ConvertAll(keys, k => t.Label(k)));
        string a = K(0, 0), b = K(1, 0), c0 = K(2, 0), n = K(5, 5);
        var stand = new HashSet<string> { a, b, c0 }; var line = new HashSet<string>();
        var t0 = Synced(null, Rows((0, 0, "CopperOre"), (1, 0, "Mushroom"), (2, 0, "TinSword")), stand, line, out _);
        string was = Labels(t0, a, b, c0);
        bool bundle = t0.Label(a).Contains("·") || t0.Label(b).Contains("·") || t0.Label(c0).Contains("·");
        // the host takes c0 off and puts it down at n: the table shows it before the ledger does
        var t1 = Synced(t0, Rows((0, 0, "CopperOre"), (1, 0, "Mushroom"), (5, 5, null)), stand, line, out bool ch1);
        bool held = !ch1 && Labels(t1, a, b, c0) == was && !t1.Seen.Contains(n) && t1.Seen.Contains(c0) && t1.Spare(n);
        stand.Remove(c0); line.Add(c0);
        var t2 = Synced(t1, Rows((0, 0, "CopperOre"), (1, 0, "Mushroom")), stand, line, out bool ch2);
        bool lineHeld = !ch2 && Labels(t2, a, b, c0) == was;
        line.Clear(); stand.Add(n);
        bool renamed = AIChestRoles.Rename(t2, c0, n) && !AIChestRoles.Rename(t2, c0, n) && !AIChestRoles.Rename(t2, b, n);
        var t3 = Synced(t2, Rows((0, 0, "CopperOre"), (1, 0, "Mushroom"), (5, 5, null)), stand, line, out bool ch3);
        Check(bundle && held && lineHeld && renamed && !ch3 && Labels(t3, a, b, n) == was && t3.Get(c0) == null && !t3.Seen.Contains(c0),
            $"T12 ledger: a moved chest keeps its roles on its new tile, the others' unchanged ({was} → {Labels(t3, a, b, n)})");
        // a chest the ledger has not taken in: none of the bundle's roles; once it stands: as a new chest
        var t4 = Synced(t3, Rows((0, 0, "CopperOre"), (1, 0, "Mushroom"), (5, 5, null), (7, 7, null)), stand, line, out bool ch4);
        bool waits = !ch4 && Labels(t4, a, b, n) == was && !t4.Seen.Contains(K(7, 7));
        stand.Add(K(7, 7));
        var t5 = Synced(t4, Rows((0, 0, "CopperOre"), (1, 0, "Mushroom"), (5, 5, null), (7, 7, null)), stand, line, out bool ch5);
        Check(waits && ch5 && t5.Seen.Contains(K(7, 7)), $"2-7 a new chest gets a role only once the ledger has it standing ({t5.Label(K(7, 7))})");
        // gone from the ledger too: its roles go on as before; the ranks go round the chests still held
        var big = ChestSortTests.Base18(); var tb = Sync(null, big).Table;
        string first = K(2, -2), second = KeyOfRank(tb, ChestGroup.Mineral, 2);
        AIChestSort.TakeSpare(tb, K(-1, -3), ChestGroup.Mineral, 700); string third = KeyOfRank(tb, ChestGroup.Mineral, 3);
        var all = new HashSet<string>(); foreach (var c in big) all.Add(c.Key); all.Remove(first);
        var t6 = Synced(tb, big.FindAll(c => c.Key != first && c.Key != second), all, line, out bool ch6);
        Check(ch6 && t6.Get(first) == null && t6.Rank(second, ChestGroup.Mineral) == 1 && t6.Rank(third, ChestGroup.Mineral) == 2 && t6.Seen.Contains(second),
            $"2-7 the first chest settled as gone, the second held for the ledger: ranked before the third (ranks {t6.Rank(second, ChestGroup.Mineral)}, {t6.Rank(third, ChestGroup.Mineral)})");
        // an overflow chest broken by an enemy and placed again: its role stays while the ledger holds it; standing again with nothing in it, a spare —
        // not with something in it, nor right after it got its role
        string Again(long at, bool filled)
        {
            var bs = ChestSortTests.Base18(); var tt = Sync(null, bs).Table; string o = K(-1, -3); AIChestSort.TakeSpare(tt, o, ChestGroup.Mineral, 700);
            var stood = new HashSet<string>(); foreach (var c in bs) stood.Add(c.Key); stood.Remove(o); var gap = new HashSet<string> { o };
            tt = AIChestRoles.Sync(tt, bs.FindAll(c => c.Key != o), true, (x, y) => -1, G, St, at, k => stood.Contains(k), k => stood.Contains(k) || gap.Contains(k)).Table;
            string gone = tt.Label(o); stood.Add(o);
            var back = bs.Find(c => c.Key == o); back.Items.Clear(); back.Free = back.Slots; if (filled) { back.Items["CopperOre"] = 5; back.Free--; }
            tt = AIChestRoles.Sync(tt, bs, true, (x, y) => -1, G, St, at, k => stood.Contains(k), k => stood.Contains(k)).Table;
            return gone + " " + tt.Label(o);
        }
        string emptied = Again(2000, false), full = Again(2000, true), soon = Again(900, false);
        Check(emptied == "[광물3] 여분" && full == "[광물3] [광물3]" && soon == "[광물3] [광물3]", $"an overflow chest broken and placed again empty is a spare ({emptied}); with something in it ({full}) or within 5 min of its role ({soon}) as it was");
    }

    // 검수 review-k34 B4 (probe P4)
    static void Review34()
    {
        // B4: "bases" missing or not an object → another form (null): left unread, never saved over
        Check(ChestRoleStore.Parse("{\"v\":1,\"bases\":[1,2]}") == null && ChestRoleStore.Parse("{\"v\":1,\"other\":{\"x\":1}}") == null && ChestRoleStore.Parse("{\"v\":1}") == null
              && ChestRoleStore.Parse("{\"v\":1,\"bases\":{}}") != null && ChestRoleStore.Parse("   ") != null,
            "review-k34 B4 (probe P4): bases not an object / missing → another form (null); bases {} and an empty file → an empty store");
    }

    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal); if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int j = b; j >= 0 && j < src.Length; j++) { if (src[j] == '{') depth++; else if (src[j] == '}' && --depth == 0) return src.Substring(i, j - i + 1); }
        return "";
    }
    static void Wiring()
    {
        string share = Src("AIShare.ChestSort.cs"), chat = Src("AIPlayerSpikeMod.Chat.cs");
        string judge = Body(share, "private static ChestPlaceDecision Judge("), rolesFor = Body(share, "private static ChestRoleTable RolesFor("), placed = Body(share, "public static void ChestPlaced("),
            clear = Body(share, "public static void ChestSortClear("), cmd = Body(share, "private static void RolesCommand(");
        string taken = Body(share, "public static void ChestTaken("), step = Body(Src("AIPlanner.ChestSort.cs"), "private static bool ChestStepBlocked("),
            roles = Body(share, "private static ChestRoleStore Roles("), save = Body(share, "private static void SaveRoles(");
        Check(judge.Contains("ChestSortActive") && !judge.Contains("RolesFor(") && !judge.Contains("Rows(") && !judge.Contains("TakeSpare"),
            "3-1 the check reads no chest contents and no roles, and gives no spare a group");
        Check(step.Contains("AIShare.ChestTaken(d);") && taken.Contains("PlacingBegin(d.BaseId, -1);")
              && Src("AIPlaces.cs").Contains("AIShare.ChestTaken(cd);") && Src("AIGoals.cs").Contains("AIShare.ChestTaken(d);") && Src("AIBody.Commands.cs").Contains("AIShare.ChestTaken(d);"),
            "review-k34 B1 wiring: the base's placing mark begins only when the decision is taken (a place goal, a craft step starting, the host / test command) — never when a plan comes");
        Check(rolesFor.Contains("if (ScopeOfBase(b) != ChestSortScope.Full) return null;") && cmd.Contains("if (ScopeOfBase(b) != ChestSortScope.Full)")
              && judge.Contains("ScopeOfBase(b) == ChestSortScope.None) return none;") && Body(share, "public static ChestSortScope SortScope(").Contains("return ScopeOfBase(b);")
              && share.Contains("public static ChestSortScope ScopeOfBase(ShareBase b) => !AITestSwitches.ChestSortActive ? ChestSortScope.None : AIChestSort.ScopeOf(true, b.Main, !b.Main);")
              && !rolesFor.Contains("b.Main") && !cmd.Contains("b.Main") && !judge.Contains("b.Main"),
            "review-k34 B2: the three scope questions (the check, the roles, the roles command) all ask SortScope / ScopeOfBase — one line for N6");
        Check(rolesFor.Contains("AIFacilityBook.ChestRules(server, out var stands, out var kept);") && rolesFor.Contains("Unix, stands, kept);"), "2-7 wiring: the roles follow the facility ledger");
        Check(rolesFor.Contains("AIChestRoles.Sync(t, rows, live,") && rolesFor.Contains("if (r.Table != null && !ReferenceEquals(r.Table, t)) st.Bases[b.Id] = r.Table;"),
            "2-2 · 2-3 synced from the table's rows; C9 the table Sync gives is the one kept");
        Check(placed.Contains("int g = ChestPlacingBoard.Shared.Placed(b.Id, me, NowMs, more);") && placed.Contains("_placedG[PlacedKey(b.Id, x, y)] = (g, NowMs);"),
            "2-3 the placed chest's g goes with its tile until its row comes");
        Check(clear.Contains("_roles = null;") && clear.Contains("_rolesMemoryOnly = false;") && clear.Contains("_placedG.Clear();"),
            "the world's roles / marks go with the world");
        Check(share.Contains("\"AIPlayers\", worldId, ChestRoleStore.FileName") && roles.Contains("if (s == null) { _roles = new ChestRoleStore(); _rolesMemoryOnly = true;") && roles.Contains("never saved over")
              && save.Contains("if (_rolesMemoryOnly) { _rolesDirty = false; return; }") && save.IndexOf("_rolesMemoryOnly", StringComparison.Ordinal) < save.IndexOf("AIRecords.Writer.Replace", StringComparison.Ordinal),
            "2-1 · review-k34 B4: AIPlayers/<world>/chest-roles.json; a file of another form is left unread, never saved over, the roles kept in memory only");
        Check(cmd.Contains("AIChestRoles.SetKeep(") && cmd.Contains("AIChestRoles.HostSet(") && cmd.Contains("AIChestRoles.Again(")
              && chat.Contains("if (order > 0 && parts.Length > 3 && parts[2] == \"용도\") break;") && chat.IndexOf("goto default;", StringComparison.Ordinal) < chat.IndexOf("parts[2] == \"용도\"", StringComparison.Ordinal),
            "/ai 상자 용도 [뺌 · 정함 · 다시]: the main base only, once per world; off: the default branch (no new words)");
        bool thin = true;
        foreach (var s in new[] { share, Src("Core/AIChestRoles.cs") })
            if (s.Contains("BaseChestRows(") || s.Contains("AIBaseStockReader") || s.Contains("KnownChests(") || s.Contains("BaseStockRow")) thin = false;
        Check(thin, "the roles read the base stock table only through AIChestSortBase");
    }
}
