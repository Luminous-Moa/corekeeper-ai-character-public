// 기지 공용 상자 분류 정리 K4 (2026-11-15, work/2026-11/2026-11-15-상자분류정리/design.md 2-1 ~ 2-4 · 3-1 · 8-1 SORT 4~8 · 11 · 13 · 17 · 42):
// the roles kept (Core/AIChestRoles.cs) — the store file, the sync from the table's rows (first roles once on a Live table, a new row with
// the placed g, a gone row, contents alone change nothing), the host's 뺌 · 정함 · 다시, ChangedMs without a basestock field, the place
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

        // ---- 5-4: ChangedMs from the read times (no basestock field)
        var mark = new ChestChangeMark(); var mc = ChestSortTests.C(K(9, 9), 9, 9, ("Wood", 5));
        long m1 = mark.Note(mc, 1000), m2 = mark.Note(mc, 3000);
        mc.Items["Wood"] = 7; long m3 = mark.Note(mc, 5000), m4 = mark.Note(mc, 9000);
        mc.Free = 3; long m5 = mark.Note(mc, 11000);
        Check(m1 == 0 && m2 == 0 && m3 == 5000 && m4 == 5000 && m5 == 11000, $"5-4 ChangedMs: first seen 0, the same 0, changed → that read's time, then kept ({m1},{m2},{m3},{m4},{m5})");

        // ---- 3-1 on the roles: 11 an empty spare gets the wanted group (review-k12 C9: the first want of a group, AssignGroup), 13 all full → [g]
        var rp = ChestSortTests.Base18(); var tp = Sync(null, rp).Table;
        foreach (var c in rp) if (tp.Rank(c.Key, ChestGroup.Mineral) > 0) ChestSortTests.Full(new List<SortChest> { c });   // review-k34 B1: only while no 광물 chest has room
        var fp = new ChestPlaceFacts { IsChest = true, InBase = true, TableLive = true, BaseId = "base", Count = 2, Chests = rp, Roles = tp,
            Want = new List<ChestWant> { new ChestWant { Item = "Mystery", N = 3, Group = 0 }, ChestSortTests.W("CopperOre", 10) } };
        var dp = AIChestSort.PlaceAllowed(fp);
        Check(!dp.Allow && dp.Assign != null && dp.AssignGroup == ChestGroup.Mineral && dp.Group == -1 && AIChestSort.TakeSpare(tp, dp.Assign, dp.AssignGroup, 700) && tp.Rank(dp.Assign, ChestGroup.Mineral) >= 1,
            $"11 · C9 skipped (empty chests): the first empty spare {dp.Assign} gets 광물 (the first want of a group, not want[0]); Group stays -1");
        var rf = ChestSortTests.Full(ChestSortTests.Base18()); var tf = Sync(null, ChestSortTests.Base18()).Table;
        var df = AIChestSort.PlaceAllowed(new ChestPlaceFacts { IsChest = true, InBase = true, TableLive = true, BaseId = "base", Count = 2, Chests = rf, Roles = tf, Want = new List<ChestWant> { ChestSortTests.W("CopperOre", 10) } });
        // the chest goes down: the '놓는 중' g at the base, then the row → g's next chest
        var board = new ChestPlacingBoard(); board.Begin("base", "Claude", df.Group, 0); int pg = board.Placed("base", "Claude", 1000);
        var rf2 = new List<SortChest>(rf); rf2.Add(ChestSortTests.C(K(8, 8), 8, 8));
        int mx = tf.MaxRank(ChestGroup.Mineral);
        var tf2 = Sync(tf, rf2, true, (x, y) => x == 8 && y == 8 ? pg : -1).Table;
        Check(df.Allow && df.Count == 1 && df.Group == ChestGroup.Mineral && pg == ChestGroup.Mineral && tf2.Rank(K(8, 8), ChestGroup.Mineral) == mx + 1,
            $"13 · 6 all full → one chest for [광물]; placed, the new row is [광물{mx + 1}] ('{df.Why}')");

        Review34();
        Wiring();
    }

    // 검수 review-k34 B1 (probe P2) · B4 (probe P4)
    static void Review34()
    {
        // B1: a [광물] chest with 10 free slots and three empty spares; the LLM asks for a chest for ore again and again
        List<SortChest> Rows(bool full)
        {
            var l = new List<SortChest> { ChestSortTests.C("chest:M@1,0", 1, 0, ("CopperOre", 30)), ChestSortTests.C("chest:S1@2,0", 2, 0), ChestSortTests.C("chest:S2@3,0", 3, 0), ChestSortTests.C("chest:S3@4,0", 4, 0) };
            l[0].Free = 10; if (full) ChestSortTests.Full(new List<SortChest> { l[0] });
            return l;
        }
        ChestRoleTable Roles() { var t = new ChestRoleTable { Assigned = true }; t.Of("chest:M@1,0").R[ChestGroup.Mineral] = 1; foreach (var k in new[] { "chest:M@1,0", "chest:S1@2,0", "chest:S2@3,0", "chest:S3@4,0" }) t.Seen.Add(k); return t; }
        ChestPlaceDecision Ask(List<SortChest> rows, ChestRoleTable t) => AIChestSort.PlaceAllowed(new ChestPlaceFacts { IsChest = true, InBase = true, TableLive = true, BaseId = "base", Count = 1, Chests = rows, Roles = t, Want = new List<ChestWant> { ChestSortTests.W("CopperOre", 12) } });
        var roomRows = Rows(false); var roomT = Roles(); int given = 0;
        for (int i = 0; i < 3; i++) { var d = Ask(roomRows, roomT); if (!d.Allow && d.Assign != null && AIChestSort.TakeSpare(roomT, d.Assign, d.AssignGroup, 0)) given++; }
        var fullRows = Rows(true); var fullT = Roles(); var takes = new List<string>();
        for (int i = 0; i < 3; i++) { var d = Ask(fullRows, fullT); if (!d.Allow && d.Assign != null && AIChestSort.TakeSpare(fullT, d.Assign, d.AssignGroup, 0)) takes.Add(d.Assign); }
        Check(given == 0 && AIChestRoles.Text(roomT, roomRows).EndsWith("여분 3", StringComparison.Ordinal) && takes.Count == 1 && takes[0] == "chest:S1@2,0" && fullT.Label("chest:S1@2,0") == "[광물2]" && fullT.Spare("chest:S3@4,0"),
            $"review-k34 B1 (probe P2): [광물] with room → no spare given in 3 tries; [광물] full → one spare once (S1 → [광물2], an empty 광물 chest now), the others stay 여분 ({AIChestRoles.Text(fullT, fullRows)})");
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
        string share = Src("AIShare.ChestSort.cs"), helper = Src("AIChestSortBase.cs"), chat = Src("AIPlayerSpikeMod.Chat.cs");
        string judge = Body(share, "private static ChestPlaceDecision Judge("), rolesFor = Body(share, "private static ChestRoleTable RolesFor("), placed = Body(share, "public static void ChestPlaced("),
            clear = Body(share, "public static void ChestSortClear("), cmd = Body(share, "private static void RolesCommand(");
        string taken = Body(share, "public static void ChestTaken("), mark = Body(Src("AIPlanner.ChestSort.cs"), "private static ChestPlaceDecision ChestMarkPlan("),
            markTaken = Body(Src("AIPlanner.ChestSort.cs"), "private static void ChestMarkTaken("), roles = Body(share, "private static ChestRoleStore Roles("), save = Body(share, "private static void SaveRoles(");
        Check(judge.Contains("RolesFor(server, b, rows, live)") && judge.Contains("Roles = roles,") && !judge.Contains("TakeSpare")
              && judge.IndexOf("ChestSortActive", StringComparison.Ordinal) < judge.IndexOf("RolesFor(", StringComparison.Ordinal),
            "3-1 the check on the roles (behind ChestSortActive); the check itself gives no spare a group (review-k34 B1)");
        Check(taken.Contains("if (t != null && AIChestSort.TakeSpare(t, d.Assign, d.AssignGroup, Unix))") && !mark.Contains("ChestTaken(") && markTaken.Contains("AIShare.ChestTaken(d);")
              && Src("AIPlaces.cs").Contains("if (!cd.Allow) { if (fresh) { AIPlanner.AddEventRecord(EventRecord.StorageChestPlace(cd.Fact, host ? \"host\" : g.source), force: true); if (host) AIPlanner.NoteChestHostEvent(); AIShare.ChestTaken(cd); } }")
              && Src("AIGoals.cs").Contains("AIShare.ChestTaken(d);   // review-k34 B1: a skip taken") && Src("AIBody.Commands.cs").Contains("AIShare.ChestTaken(d);   // the test command taken"),
            "review-k34 B1 wiring: a spare takes the group only when the decision is taken (a place goal, a plan set, the host / test command) — never when a plan is only judged or an answer dropped");
        Check(rolesFor.Contains("if (ScopeOfBase(b) != ChestSortScope.Full) return null;") && cmd.Contains("if (ScopeOfBase(b) != ChestSortScope.Full)")
              && judge.Contains("ScopeOfBase(b) == ChestSortScope.None) return none;") && Body(share, "public static ChestSortScope SortScope(").Contains("return ScopeOfBase(b);")
              && share.Contains("public static ChestSortScope ScopeOfBase(ShareBase b) => !AITestSwitches.ChestSortActive ? ChestSortScope.None : AIChestSort.ScopeOf(true, b.Main, !b.Main);")
              && !rolesFor.Contains("b.Main") && !cmd.Contains("b.Main") && !judge.Contains("b.Main"),
            "review-k34 B2: the three scope questions (the check, the roles, the roles command) all ask SortScope / ScopeOfBase — one line for N6");
        Check(rolesFor.Contains("AIChestRoles.Sync(t, rows, live,") && rolesFor.Contains("if (r.Table != null && !ReferenceEquals(r.Table, t)) st.Bases[b.Id] = r.Table;"),
            "2-2 · 2-3 synced from the table's rows; C9 the table Sync gives is the one kept");
        Check(placed.Contains("int g = ChestPlacingBoard.Shared.Placed(b.Id, me, NowMs);") && placed.Contains("_placedG[PlacedKey(b.Id, x, y)] = (g, NowMs);"),
            "2-3 the placed chest's g goes with its tile until its row comes");
        Check(clear.Contains("_roles = null;") && clear.Contains("_rolesMemoryOnly = false;") && clear.Contains("_placedG.Clear();") && clear.Contains("AIChestSortBase.Clear();") && helper.Contains("if (v.Live) c.ChangedMs = _changes.Note(c, v.ReadMs);"),
            "5-4 ChangedMs in the basestock helper from the read times; the world's roles / marks go with the world");
        Check(share.Contains("\"AIPlayers\", worldId, ChestRoleStore.FileName") && roles.Contains("if (s == null) { _roles = new ChestRoleStore(); _rolesMemoryOnly = true;") && roles.Contains("never saved over")
              && save.Contains("if (_rolesMemoryOnly) { _rolesDirty = false; return; }") && save.IndexOf("_rolesMemoryOnly", StringComparison.Ordinal) < save.IndexOf("WriteAllText", StringComparison.Ordinal),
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
