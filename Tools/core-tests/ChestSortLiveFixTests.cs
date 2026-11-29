// 상자분류정리 K1~K7 TPC 실기(853f8baf) 결함 후보 고침 (2026-11-16, work/2026-11/2026-11-15-상자분류정리/impl-livefix.md): C4 — a chest whose
// content's bundle another chest took gets its own content's group first (Assign, k < 6); C3 — no role left and chests back in: the first
// roles again (AIChestRoles.Revive); C2 — /ai 상자 놓기's head leaves the keep chests out of its counts. C1 needed no code (the events of an
// upper-off time are dropped by design). The scenes are the live ones (CS10: -83,38 blocks · -85,38 ores · -79,38 food).
using System;
using System.Collections.Generic;
using System.IO;

public static class ChestSortLiveFixTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "SORT LF " + what);
    static readonly Func<string, int> G = ChestSortTests.GroupOf, St = ChestSortTests.StackOf;
    static string K(int x, int y) => ChestSortTests.K(x, y);
    static SortChest C(int x, int y, params (string item, int n)[] items) { var c = ChestSortTests.C(K(x, y), x, y, items); c.Live = true; c.Opened = true; return c; }
    // CS10 at t=2783.8: blocks 5 slots, ores 2 slots, food 2 slots
    static List<SortChest> Cs10() => new List<SortChest>
    {
        C(-83, 38, ("Wood", 71), ("WallDirt", 50), ("WallSand", 31), ("WallTurf", 9), ("Plank", 1)),
        C(-85, 38, ("CopperOre", 30), ("TinOre", 10)),
        C(-79, 38, ("Mushroom", 30), ("HeartBerrySeed", 6)),
    };

    public static void Run()
    {
        C4();
        C3();
        C2();
    }

    static void C4()
    {
        var rows = Cs10();
        var t = AIChestSort.Assign(rows, true, null, G, St, 1);
        string a = AIChestRoles.Text(t, rows);
        var au = AIChestSort.Audit(rows, t, G, St);
        Check(t.Rank(K(-85, 38), ChestGroup.Mineral) == 1 && t.Rank(K(-83, 38), ChestGroup.Mineral) == 0 && t.Rank(K(-83, 38), ChestGroup.Block) == 1 && t.Rank(K(-79, 38), ChestGroup.Food) == 1,
            $"C4 (CS10 '다시'): the ores' chest -85,38 gets [광물] (was [장비·설치물]), -83,38 keeps [블록·재료] — {a}");
        Check(au.Misplaced == 0, $"C4: nothing misplaced after the roles are made again ({au.Misplaced}; was 2: CopperOre · TinOre in an 장비·설치물 chest)");
        bool all = true; for (int g = 1; g <= ChestGroup.Count; g++) { bool has = false; foreach (var c in rows) if (t.Rank(c.Key, g) == 1) has = true; if (!has) all = false; }
        Check(all, "C4: every group still has its first chest (a group moves, none is lost)");
        // no move when the holder holds more of the group, or when it would be left with no role
        var more = new List<SortChest> { C(1, 0, ("CopperOre", 1), ("TinOre", 1), ("IronOre", 1), ("Wood", 1)), C(2, 0, ("CopperBar", 1)), C(3, 0, ("Mushroom", 1)) };
        var t2 = AIChestSort.Assign(more, true, null, G, St, 1);
        Check(t2.Rank(K(1, 0), ChestGroup.Mineral) == 1 && t2.Rank(K(2, 0), ChestGroup.Mineral) == 0, $"C4: the holder with more of the group keeps it ({AIChestRoles.Text(t2, more)})");
        var two = new List<SortChest> { C(1, 0, ("Wood", 1), ("WallDirt", 1), ("WallSand", 1)), C(2, 0, ("Plank", 1)) };   // k=2: {광물·블록·재료} {음식·장비·설치물}
        var t3 = AIChestSort.Assign(two, true, null, G, St, 1);
        Check(t3.Rank(K(1, 0), ChestGroup.Block) == 1 && t3.Rank(K(2, 0), ChestGroup.Block) == 0, $"C4: the holder that holds more keeps the group (k=2) — {AIChestRoles.Text(t3, two)}");
        Check(Src("Core/AIChestSort.cs").Contains("        if (others == 0) return;") && Src("Core/AIChestSort.cs").Contains("ContentFirst(t, p.c, chests, groupOf, stackOf, unix);   // 실기 live-result C4"), "C4: the move never leaves the holder with no role; only the k < 6 leftover step calls it");
        // review-livefix R2: ContentFirst runs only in the leftover step — a chest that won a bundle by its content keeps that bundle as it is,
        // even when its biggest group lies in another chest's bundle (here -2,0: ores 3 slots, food 2; the blocks' chest won [광물·블록·재료])
        var won = new List<SortChest> { C(-1, 0, ("Wood", 1), ("WallDirt", 1), ("WallSand", 1), ("WallTurf", 1), ("Plank", 1)), C(-2, 0, ("CopperOre", 1), ("TinOre", 1), ("IronOre", 1), ("Mushroom", 1), ("HeartBerrySeed", 1)), C(-3, 0) };
        var tw = AIChestSort.Assign(won, true, null, G, St, 1);
        Check(tw.Rank(K(-1, 0), ChestGroup.Mineral) == 1 && tw.Rank(K(-2, 0), ChestGroup.Mineral) == 0 && tw.Rank(K(-2, 0), ChestGroup.Food) == 1 && tw.Rank(K(-3, 0), ChestGroup.Gear) == 1,
            $"R2: a chest paired by its content (-2,0 [음식]) does not take [광물] from the first chest — ContentFirst only in the leftover step ({AIChestRoles.Text(tw, won)})");
        // k ≥ 6 (the 18 chests) as before
        var b = ChestSortTests.Base18(); var tb = AIChestSort.Assign(b, true, null, G, St);
        var m6 = AIChestSort.Plan(new SortPlanFacts { Chests = b, Roles = tb, GroupOf = G, StackOf = St, BagFree = 20, Memo = new SortMemo() });
        Check(m6.From == K(-2, 0) && m6.Takes.Count == 6, "C4: k ≥ 6 untouched (the 18 chests' first trip as before)");
    }

    static void C3()
    {
        // CS10: [광물·…·설치물] -81,33 gone while the three others were left out → no role; then the three back in
        var rows = Cs10();
        var t = new ChestRoleTable { Assigned = true };
        foreach (var c in rows) { var r = t.Of(c.Key); r.Keep = true; }
        Check(!t.Roled && ReferenceEquals(AIChestRoles.Revive(t, rows, true, G, St, 1), t), "C3: all left out → nothing to make (the table as it is)");
        t = AIChestRoles.SetKeep(t, rows, K(-85, 38), false, 1);
        Check(ReferenceEquals(AIChestRoles.Revive(t, rows, true, G, St, 1), t), "C3: one chest back (k=1: 정리 안 함) → no roles, as 2-2");
        t = AIChestRoles.SetKeep(t, rows, K(-83, 38), false, 1);
        var r2 = AIChestRoles.Revive(t, rows, true, G, St, 1);
        Check(!ReferenceEquals(r2, t) && r2.Roled && r2.Keep(K(-79, 38)) && !r2.Keep(K(-83, 38)), $"C3: two back → the first roles again on them, the keep mark kept — {AIChestRoles.Text(r2, rows)}");
        var all = AIChestRoles.SetKeep(r2, rows, K(-79, 38), false, 1);
        Check(ReferenceEquals(AIChestRoles.Revive(all, rows, true, G, St, 1), all), "C3: a table with roles is never made again by it (2-1: contents do not change roles)");
        var stale = new ChestRoleTable { Assigned = true }; foreach (var c in rows) stale.Of(c.Key);
        Check(ReferenceEquals(AIChestRoles.Revive(stale, rows, false, G, St, 1), stale), "C3: the table not fresh → nothing");
        string sc = Src("AIShare.ChestSort.cs"), rc = Body(sc, "private static void RolesCommand(");
        Check(rc.Contains("if (back) { var rv = AIChestRoles.Revive(t, rows, live,") && rc.Contains("done += \" · 남은 용도가 없어 지금 내용으로 다시 정함\";") && Count(sc, "AIChestRoles.Revive(") == 1,
            "C3: only '/ai 상자 용도 뺌 x,y 풀기' makes them again (one caller), and says so");
    }

    static void C2()
    {
        string sc = Src("AIShare.ChestSort.cs"), cc = Body(sc, "public static void ChestCommand(");
        Check(cc.Contains("int empty = rows.FindAll(c => c.Empty && !Kept(c)).Count, unknown = rows.FindAll(c => !c.Opened && !Kept(c)).Count, kept = rows.FindAll(Kept).Count;")
              && cc.Contains("(빈 {empty}·못 본 {unknown}{(kept > 0 ? $\"·뺌 {kept}\" : \"\")})") && cc.Contains("bool Kept(SortChest c) => roles != null && roles.Keep(c.Key);"),
            "C2: /ai 상자 놓기's head counts no keep chest as empty / not seen (as the judgement), the keep ones said apart; none left out → the words as before");
        string ps = Src("Core/AIChestSort.cs");
        Check(ps.Contains("foreach (var c in f.Chests) if (c != null && !(f.Roles?.Keep(c.Key) ?? false)) chests.Add(c);"), "C2: the judgement (PlaceAllowed) leaves the keep chests out — the head now says the same");
    }

    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal); if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int j = b; j >= 0 && j < src.Length; j++) { if (src[j] == '{') depth++; else if (src[j] == '}' && --depth == 0) return src.Substring(i, j - i + 1); }
        return "";
    }
    static int Count(string s, string w) { int n = 0, i = 0; while ((i = s.IndexOf(w, i, StringComparison.Ordinal)) >= 0) { n++; i += w.Length; } return n; }
}
