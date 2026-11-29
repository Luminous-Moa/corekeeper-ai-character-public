using System;
using System.Collections.Generic;

// 기지 자원 동기화 K1 (2026-11-14, work/2026-11/2026-11-14-기지자원동기화/design.md 7장 K1, share-review.md R5 · R6 · R8, 10-1):
// the Core rules of the base stock table (Core/AIBaseStock.cs) — a read list into the board's chest rows, two misses, an
// unloaded base kept, Rev, the line head, KnownChests' merge, Seed, Prune and which base a tile is of.
public static class BaseStockTests
{
    const string Main = "base", Out = "tile:100,0";
    static readonly List<ShareBase> Bases = new List<ShareBase> { new ShareBase(Main, true, 0, 0), new ShareBase(Out, false, 100, 0) };
    static string BaseOfR(int x, int y) => AIBaseStock.BaseOf(Bases, null, x, y);

    static BoardChest C(string kind, int x, int y, int free, int slots, params (string item, int n)[] items)
    {
        var c = new BoardChest { Key = $"chest:{kind}@{x},{y}", X = x, Y = y, Free = free, Slots = slots };
        foreach (var (item, n) in items) c.Items[item] = n;
        return c;
    }
    static BoardChest Mem(BoardChest c, string by, long seenMs, long openedMs)
    {
        c.SeenBy = by; c.SeenMs = seenMs; c.OpenedMs = openedMs; c.Opened = openedMs > 0;
        return c;
    }
    static int N(ShareBoard b, string key, string item) => b.Chests.TryGetValue(key, out var c) && c.Items.TryGetValue(item, out int n) ? n : -1;

    sealed class M { public int x, y; public string key; public bool placed; public long seen; }

    public static void Run()
    {
        const long T0 = 1_000_000;
        string k1 = "chest:Chest@-8,7", k2 = "chest:Chest@5,5", kOut = "chest:Chest@60,0", kOp = "chest:Chest@102,3";

        // BSTK-merge: new rows, a changed row and its diff, nothing changed → no Rev; a chest of no base / another base ignored
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            var r = AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", -8, 7, 4, 18, ("CopperBar", 3), ("Mushroom", 6), ("Wood", 0)), C("Chest", 5, 5, 18, 18), C("Chest", 60, 0, 1, 18, ("Wood", 9)), C("Chest", 102, 3, 2, 18) }, true, null, BaseOfR, T0);
            var row = b.Chests.TryGetValue(k1, out var x) ? x : null;
            Program.Check(r.Added.Count == 2 && r.Ignored == 2 && r.ReadN == 2 && b.Chests.Count == 2 && row != null && row.Opened && row.SeenBy == "" && row.SeenMs == T0 && row.OpenedMs == T0
                && row.Items.Count == 2 && !row.Items.ContainsKey("Wood") && st.IsLive(k1) && st.Row(k1).ReadMs == T0 && st.Row(k1).Base == Main && st.Of(Main).ReadMs == T0 && st.Of(Main).Rows == 2,
                $"BSTK-merge 1. a read makes opened rows read now by no member (SeenMs = OpenedMs = ReadMs), 0-count items left out; the chests of no base / another base ignored ({r.Log})");
            var r2 = AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", -8, 7, 5, 18, ("Mushroom", 6)), C("Chest", 5, 5, 18, 18) }, true, null, BaseOfR, T0 + 2000);
            Program.Check(r2.Changed.Count == 1 && r2.Changed[0] == k1 && r2.Added.Count == 0 && r2.Diffs.Count == 1 && r2.Diffs[0] == "CopperBar 3→0, 빈 칸 4→5 " + k1 && N(b, k1, "CopperBar") == -1 && N(b, k1, "Mushroom") == 6
                && r2.Log.Contains("CopperBar 3→0, 빈 칸 4→5 " + k1) && st.Row(k2).ReadMs == T0 + 2000,
                $"BSTK-merge 2. a changed chest takes the read's contents; the diff 'CopperBar 3→0, 빈 칸 4→5 chest:…' is logged ({r2.Log})");
            int rev = st.Of(Main).Rev;
            var r3 = AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", 5, 5, 18, 18), C("Chest", -8, 7, 5, 18, ("Mushroom", 6), ("Bone", 0)) }, true, null, BaseOfR, T0 + 4000);
            Program.Check(!r3.RevUp && st.Of(Main).Rev == rev && r3.Changed.Count == 0 && b.Chests[k1].SeenMs == T0 + 4000 && r3.Log == $"BASESTOCK base {Main}: read 2 chests, 2 rows, rev {rev}",
                $"BSTK-merge 3. the same contents (order, 0 counts aside) change nothing but the read time ({r3.Log})");
            // a chest read at a tile another key's row holds: that row goes at once (the read is the chest there now)
            var r4 = AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", 5, 5, 18, 18), C("CopperChest", -8, 7, 30, 30) }, true, null, BaseOfR, T0 + 6000);
            Program.Check(r4.Removed.Count == 1 && r4.Removed[0] == k1 && r4.Added.Count == 1 && !b.Chests.ContainsKey(k1) && b.Chests.ContainsKey("chest:CopperChest@-8,7") && st.Row(k1) == null,
                $"BSTK-merge 4. another chest at a row's tile replaces the row at once, no two-miss wait ({r4.Log})");
            // a member saw it gone (MarkGone) — the next read of it puts it back (the read is newer, review G2)
            b.MarkGone(k2, T0 + 7000);
            var r5 = AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", 5, 5, 18, 18), C("CopperChest", -8, 7, 30, 30) }, true, null, BaseOfR, T0 + 8000);
            Program.Check(b.Chests.ContainsKey(k2) && !b.Gone.ContainsKey(k2) && r5.Added.Contains(k2) && st.IsLive(k2),
                $"BSTK-merge 5. a row a member marked gone comes back with the next read that finds it ({r5.Log})");
        }

        // BSTK-miss2: a row of a loaded tile not in the read twice in a row goes; found between → the count starts again;
        // R5: a tile not loaded for this query is not a miss (a base half loaded at the keep radius' edge)
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            var both = new List<BoardChest> { C("Chest", -8, 7, 4, 18, ("CopperBar", 3)), C("Chest", 5, 5, 18, 18) };
            AIBaseStock.Apply(b, st, Main, both, true, null, BaseOfR, T0);
            var only2 = new List<BoardChest> { C("Chest", 5, 5, 18, 18) };
            var a = AIBaseStock.Apply(b, st, Main, only2, true, null, BaseOfR, T0 + 2000);
            bool once = a.Missed.Count == 1 && a.Missed[0] == k1 && a.Removed.Count == 0 && b.Chests.ContainsKey(k1) && st.Row(k1).Missed == 1 && !a.RevUp && N(b, k1, "CopperBar") == 3;
            var back = AIBaseStock.Apply(b, st, Main, both, true, null, BaseOfR, T0 + 4000);
            bool reset = st.Row(k1).Missed == 0 && back.Missed.Count == 0;
            AIBaseStock.Apply(b, st, Main, only2, true, null, BaseOfR, T0 + 6000);
            bool stillThere = b.Chests.ContainsKey(k1);
            var gone = AIBaseStock.Apply(b, st, Main, only2, true, null, BaseOfR, T0 + 8000);
            Program.Check(once && reset && stillThere && gone.Removed.Count == 1 && gone.Removed[0] == k1 && !b.Chests.ContainsKey(k1) && st.Row(k1) == null && gone.RevUp && st.Of(Main).Rows == 1
                && gone.Log.Contains("gone " + k1),
                $"BSTK-miss2 1. missed once: kept with its contents (no Rev); found again: count back to 0; missed twice in a row: gone (Rev +1) ({gone.Log})");
            // R5 partial load: the tile of k1 is not loaded for these reads — kept, never counted, however many reads
            var b2 = new ShareBoard(); var st2 = new BaseStockState();
            AIBaseStock.Apply(b2, st2, Main, both, true, null, BaseOfR, T0);
            Func<int, int, bool> edge = (x, y) => !(x == -8 && y == 7);
            BaseStockResult p = null;
            for (int i = 1; i <= 4; i++) p = AIBaseStock.Apply(b2, st2, Main, only2, true, edge, BaseOfR, T0 + 2000 * i);
            Program.Check(b2.Chests.ContainsKey(k1) && st2.Row(k1).Missed == 0 && p.KeptUnloadedTiles == 1 && p.Missed.Count == 0 && p.Removed.Count == 0 && N(b2, k1, "CopperBar") == 3 && p.Log.Contains("1 kept, tile not loaded"),
                $"BSTK-miss2 2. R5: a row whose tile this query did not have loaded is kept and not counted, 4 reads on ({p.Log})");
            // a miss before an unloaded spell and one after it are two reads in a row with the tile loaded (the unloaded spell reads nothing)
            var b3 = new ShareBoard(); var st3 = new BaseStockState();
            AIBaseStock.Apply(b3, st3, Main, both, true, null, BaseOfR, T0);
            AIBaseStock.Apply(b3, st3, Main, only2, true, null, BaseOfR, T0 + 2000);
            AIBaseStock.Apply(b3, st3, Main, null, false, null, BaseOfR, T0 + 4000);
            bool kept = b3.Chests.ContainsKey(k1) && st3.Row(k1).Missed == 1;
            AIBaseStock.Apply(b3, st3, Main, only2, true, null, BaseOfR, T0 + 6000);
            Program.Check(kept && !b3.Chests.ContainsKey(k1), "BSTK-miss2 3. an unloaded read neither counts nor clears a miss; the next loaded miss is the second");
        }

        // BSTK-unloaded-keep: a base not loaded keeps its rows, last read time and Rev; the line head and the log say so
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", -8, 7, 4, 18, ("CopperBar", 3)), C("Chest", 5, 5, 18, 18), C("Chest", 3, 3, 1, 18, ("Wood", 4)) }, true, null, BaseOfR, T0);
            int rev = st.Of(Main).Rev;
            long later = T0 + 25 * 60 * 1000 + 5000;
            var u = AIBaseStock.Apply(b, st, Main, new List<BoardChest>(), false, null, BaseOfR, later);
            var s = st.Of(Main);
            Program.Check(u.Unloaded && b.Chests.Count == 3 && s.ReadMs == T0 && s.Stale && !s.Loaded && s.Rev == rev && st.Row(k1).Missed == 0 && N(b, k1, "CopperBar") == 3
                && u.Log == $"BASESTOCK base {Main}: unloaded, last read 25m ago, 3 rows kept",
                $"BSTK-unloaded-keep 1. not loaded: 0 found is no miss, every row and the read time kept, Stale ({u.Log})");
            string headStale = AIBaseStock.Head(3, s, later);
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", -8, 7, 4, 18, ("CopperBar", 3)), C("Chest", 5, 5, 18, 18), C("Chest", 3, 3, 1, 18, ("Wood", 4)) }, true, null, BaseOfR, later + 1000);
            string headNow = AIBaseStock.Head(3, s, later + 13000);
            var other = st.Of(Out);
            Program.Check(headStale == "공용 상자 3개(25분 전 읽은 값 — 기지가 멀어 지금 못 읽음)" && headNow == "공용 상자 3개(12초 전 읽음)" && !s.Stale && s.Loaded
                && AIBaseStock.Head(0, other, later) == "공용 상자 0개(기억 값 — 아직 못 읽음)" && AIBaseStock.Head(2, null, later) == "공용 상자 2개(기억 값 — 아직 못 읽음)"
                && AIBaseStock.Head(1, new BaseStockBase { ReadMs = T0, Stale = true }, T0 + 3 * 3600 * 1000) == "공용 상자 1개(3시간 전 읽은 값 — 기지가 멀어 지금 못 읽음)",
                $"BSTK-unloaded-keep 2. the line head: '{headStale}' / back loaded '{headNow}' / never read '(기억 값 — 아직 못 읽음)'");
            var never = AIBaseStock.Apply(b, st, Out, null, false, null, BaseOfR, later);
            Program.Check(never.Log == $"BASESTOCK base {Out}: unloaded, never read, 0 rows kept" && b.Chests.Count == 3, $"BSTK-unloaded-keep 3. a base never read and not loaded ({never.Log})");
        }

        // BSTK-rev: Rev +1 per read that changed rows (new / changed / gone), per base; a miss that keeps the row or the same
        // contents are no step; ApplyOne steps its base; the state's Rev counts every base's steps
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", -8, 7, 4, 18, ("CopperBar", 3)), C("Chest", 5, 5, 18, 18) }, true, null, BaseOfR, T0);
            int r1 = st.Of(Main).Rev;
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", -8, 7, 4, 18, ("CopperBar", 3)), C("Chest", 5, 5, 18, 18) }, true, null, BaseOfR, T0 + 2000);
            int r2 = st.Of(Main).Rev;
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", 5, 5, 18, 18) }, true, null, BaseOfR, T0 + 4000);
            int r3 = st.Of(Main).Rev;
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", 5, 5, 17, 18, ("Wood", 1)) }, true, null, BaseOfR, T0 + 6000);   // k2 changed + k1's second miss: one step
            int r4 = st.Of(Main).Rev;
            AIBaseStock.Apply(b, st, Out, new List<BoardChest> { C("Chest", 102, 3, 2, 18) }, true, null, BaseOfR, T0 + 6000);
            var one = AIBaseStock.ApplyOne(b, st, C("Chest", 5, 5, 16, 18, ("Wood", 2)), BaseOfR, T0 + 7000);
            var same = AIBaseStock.ApplyOne(b, st, C("Chest", 5, 5, 16, 18, ("Wood", 2)), BaseOfR, T0 + 7500);
            Program.Check(r1 == 1 && r2 == 1 && r3 == 1 && r4 == 2 && st.Of(Out).Rev == 1 && one.RevUp && one.Rev == 3 && st.Of(Main).Rev == 3 && !same.RevUp && same.Log == "" && st.Rev == 4
                && one.Log == $"BASESTOCK one {k2}: Wood 1→2, 빈 칸 17→16 {k2}, rev 3",
                $"BSTK-rev 1. Rev main 1,1,1,2 then 3 by one chest read; outpost 1 on its own; the state's Rev 4 ({one.Log})");
        }

        // BSTK-one: ApplyOne reads one chest — the other rows' miss counts and the base's read time stay; a chest of no base is ignored
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", -8, 7, 4, 18, ("CopperBar", 3)), C("Chest", 5, 5, 18, 18) }, true, null, BaseOfR, T0);
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", -8, 7, 4, 18, ("CopperBar", 3)) }, true, null, BaseOfR, T0 + 2000);   // k2 missed once
            var o = AIBaseStock.ApplyOne(b, st, C("Chest", -8, 7, 5, 18, ("CopperBar", 1)), BaseOfR, T0 + 3000);
            var no = AIBaseStock.ApplyOne(b, st, C("Chest", 60, 0, 1, 18), BaseOfR, T0 + 3000);
            Program.Check(N(b, k1, "CopperBar") == 1 && st.Row(k1).ReadMs == T0 + 3000 && st.Of(Main).ReadMs == T0 + 2000 && st.Row(k2).Missed == 1 && o.Diffs.Count == 1 && o.Diffs[0] == "CopperBar 3→1, 빈 칸 4→5 " + k1
                && no.Ignored == 1 && !b.Chests.ContainsKey(kOut),
                $"BSTK-one. one chest read again: its row only (CopperBar 3→1), the base's read time and k2's miss kept; outside every base ignored ({o.Log})");
        }

        // BSTK-adopt (R6): rows from before the switch (member memory, not Live) inside the base are the table's at the first read —
        // the same key adopted, another chest at its tile replaces it, nothing at its tile: missed twice and gone. Rows outside the
        // bases are not touched by a read.
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            b.PutChest(Mem(C("Chest", -8, 7, 4, 18, ("CopperBar", 3)), "Gemini", T0 - 60000, T0 - 60000));    // adopted
            b.PutChest(Mem(C("Chest", 5, 5, 18, 18, ("Wood", 7)), "Claude", T0 - 50000, T0 - 50000));           // the tile has a CopperChest now
            b.PutChest(Mem(C("Chest", 3, 3, 9, 18, ("Stone", 20)), "Claude", T0 - 40000, T0 - 40000));          // broken since
            b.PutChest(Mem(C("Chest", 60, 0, 1, 18, ("Wood", 9)), "Gemini", T0 - 30000, T0 - 30000));           // outside the bases
            var read = new List<BoardChest> { C("Chest", -8, 7, 6, 18, ("CopperBar", 1)), C("CopperChest", 5, 5, 30, 30) };
            var a = AIBaseStock.Apply(b, st, Main, read, true, null, BaseOfR, T0);
            bool first = st.IsLive(k1) && b.Chests[k1].SeenBy == "" && N(b, k1, "CopperBar") == 1 && a.Changed.Contains(k1) && !b.Chests.ContainsKey(k2) && a.Removed.Contains(k2)
                && b.Chests.ContainsKey("chest:Chest@3,3") && a.Missed.Contains("chest:Chest@3,3") && b.Chests.ContainsKey(kOut) && !st.IsLive("chest:Chest@3,3") && st.Row("chest:Chest@3,3").Missed == 1;
            var a2 = AIBaseStock.Apply(b, st, Main, read, true, null, BaseOfR, T0 + 2000);
            Program.Check(first && !b.Chests.ContainsKey("chest:Chest@3,3") && a2.Removed.Contains("chest:Chest@3,3") && b.Chests.ContainsKey(kOut) && N(b, kOut, "Wood") == 9 && st.Row(kOut) == null,
                $"BSTK-adopt. memory rows from before: adopted ({k1}), replaced at once ({k2}), missed twice and gone (3,3); the row outside the bases untouched ({a.Log} | {a2.Log})");
        }

        // BSTK-base-moved (R6): after the bases changed, Prune drops the table rows no base has now and moves the others' base
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", -8, 7, 4, 18), C("Chest", 5, 5, 18, 18), C("Chest", 15, 0, 2, 18) }, true, null, BaseOfR, T0);
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", 5, 5, 18, 18), C("Chest", 15, 0, 2, 18) }, true, null, BaseOfR, T0 + 2000);   // k1 missed once
            b.PutChest(Mem(C("Chest", 60, 0, 1, 18, ("Wood", 9)), "Gemini", T0, T0));   // a memory row outside: not the table's, Prune leaves it
            int rev = st.Of(Main).Rev;
            // the main base moved to (20, 10): (-8,7) is in no base, (5,5) still main, (15,0) now the new outpost at (15,-10)'s
            var moved = new List<ShareBase> { new ShareBase(Main, true, 20, 10), new ShareBase("tile:15,-10", false, 15, -10) };
            Func<int, int, string> of2 = (x, y) => AIBaseStock.BaseOf(moved, null, x, y);
            var gone = AIBaseStock.Prune(b, st, of2);
            Program.Check(gone.Count == 1 && gone[0] == k1 && !b.Chests.ContainsKey(k1) && st.Row(k1) == null && st.Row("chest:Chest@15,0").Base == "tile:15,-10" && st.Row("chest:Chest@15,0").Missed == 0
                && st.Row(k2).Base == Main && b.Chests.ContainsKey(kOut) && st.Of(Main).Rev == rev + 1 && st.Of(Main).Rows == 1 && st.Of("tile:15,-10").Rows == 1
                && st.Of(Main).Forced && AIBaseStock.Due(st, Main, T0 + 2100) && st.Of("tile:15,-10").Forced,
                $"BSTK-base-moved. Prune: the row now of no base goes ({string.Join(",", gone)}), (15,0) moves to the new outpost, the memory row outside stays; every base Forced (read at the next R1 / R2)");
        }

        // BSTK-reload (R5): a base unloaded for a while and loaded again is read as usual — the rules hold no entity, a chest is
        // its key (kind and tile), so the chests' new entities after a reload change nothing; the read line comes back
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", -8, 7, 4, 18, ("CopperBar", 3)), C("Chest", 5, 5, 18, 18) }, true, null, BaseOfR, T0);
            for (int i = 1; i <= 3; i++) AIBaseStock.Apply(b, st, Main, new List<BoardChest>(), false, null, BaseOfR, T0 + 60000 * i);
            bool keptAll = b.Chests.Count == 2 && st.Of(Main).Stale && st.Of(Main).ReadMs == T0;
            var again = AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", -8, 7, 4, 18, ("CopperBar", 1)), C("Chest", 5, 5, 18, 18) }, true, null, BaseOfR, T0 + 240000);
            Program.Check(keptAll && !again.Unloaded && again.Log.StartsWith($"BASESTOCK base {Main}: read 2 chests", StringComparison.Ordinal) && N(b, k1, "CopperBar") == 1 && !st.Of(Main).Stale && st.Of(Main).ReadMs == T0 + 240000
                && st.Row(k1).Missed == 0 && st.Row(k2).Missed == 0 && AIBaseStock.Head(2, st.Of(Main), T0 + 241000) == "공용 상자 2개(1초 전 읽음)",
                $"BSTK-reload. unloaded 3 times (rows kept, Stale), loaded again: read as usual ({again.Log})");
        }

        // BSTK-due (design 2-1, R6): read when never asked, Forced, or the last Apply (loaded or not) is 2 s old; an unloaded base
        // is asked at the same pace, not every frame
        {
            var st = new BaseStockState(); var b = new ShareBoard();
            bool never = AIBaseStock.Due(st, Main, T0);
            AIBaseStock.Apply(b, st, Main, new List<BoardChest>(), true, null, BaseOfR, T0);
            bool fresh = !AIBaseStock.Due(st, Main, T0 + 1999) && AIBaseStock.Due(st, Main, T0 + 2000);
            AIBaseStock.Apply(b, st, Main, null, false, null, BaseOfR, T0 + 2000);
            bool unloaded = !AIBaseStock.Due(st, Main, T0 + 3000) && AIBaseStock.Due(st, Main, T0 + 4000);
            AIBaseStock.Prune(b, st, BaseOfR);
            bool forced = AIBaseStock.Due(st, Main, T0 + 2001);
            AIBaseStock.Apply(b, st, Main, null, false, null, BaseOfR, T0 + 2002);
            Program.Check(never && fresh && unloaded && forced && !AIBaseStock.Due(st, Main, T0 + 2003) && AIBaseStock.Due(null, Main, T0),
                "BSTK-due. never asked → read; within 2 s of the last Apply → not; unloaded: asked again after 2 s, not every frame; after Prune (bases changed) → read at once, once");
        }

        // BSTK-seed (R8): a base never read is filled from the members' memories (latest opening wins), said '기억 값 — 아직 못
        // 읽음'; a Live row is never overwritten; once read, Seed does nothing; the first read takes the seeded rows over
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            var mems = new List<BoardChest>
            {
                Mem(C("Chest", -8, 7, 4, 18, ("Mushroom", 6)), "Gemini", T0 - 90000, T0 - 90000),
                Mem(C("Chest", -8, 7, 3, 18, ("Mushroom", 6), ("CopperBar", 3)), "Claude", T0 - 80000, T0 - 80000),   // the later opening
                Mem(C("Chest", 5, 5, 18, 18), "Claude", T0 - 70000, 0),                                                // seen, never opened
                Mem(C("Chest", 102, 3, 2, 18, ("Wood", 1)), "Claude", T0 - 70000, T0 - 70000),                          // the outpost's
            };
            var s1 = AIBaseStock.Seed(b, st, Main, mems, BaseOfR);
            bool seeded = s1.Seeded == 2 && s1.Added.Count == 2 && N(b, k1, "CopperBar") == 3 && b.Chests[k1].SeenBy == "Claude" && !b.Chests.ContainsKey(kOp) && st.Row(k1).Seeded && !st.IsLive(k1)
                && !st.Of(Main).Read && st.Of(Main).Rows == 2 && AIBaseStock.Head(st.Of(Main).Rows, st.Of(Main), T0) == "공용 상자 2개(기억 값 — 아직 못 읽음)";
            // a member's chest use read one chest live before the first full read: Seed leaves it
            AIBaseStock.ApplyOne(b, st, C("Chest", 5, 5, 17, 18, ("Wood", 1)), BaseOfR, T0 + 500);
            var s2 = AIBaseStock.Seed(b, st, Main, new List<BoardChest> { Mem(C("Chest", 5, 5, 18, 18, ("Stone", 3)), "Gemini", T0 + 900, T0 + 900) }, BaseOfR);
            bool liveKept = s2.Seeded == 0 && N(b, k2, "Wood") == 1 && N(b, k2, "Stone") == -1;
            var read = AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", -8, 7, 5, 18, ("Mushroom", 6)), C("Chest", 5, 5, 17, 18, ("Wood", 1)) }, true, null, BaseOfR, T0 + 2000);
            var s3 = AIBaseStock.Seed(b, st, Main, mems, BaseOfR);
            Program.Check(seeded && liveKept && st.IsLive(k1) && !st.Row(k1).Seeded && N(b, k1, "CopperBar") == -1 && read.Diffs.Count == 1 && s3.Seeded == 0 && N(b, k1, "CopperBar") == -1 && st.Of(Main).Read,
                $"BSTK-seed. never read: rows from memory (latest opening: Claude's CopperBar 3), a Live row kept; the first read takes over ({read.Log}); read once: Seed nothing ({s1.Log})");
            var b2 = new ShareBoard(); var st2 = new BaseStockState();
            b2.MarkGone(k1, T0 - 85000);
            var s4 = AIBaseStock.Seed(b2, st2, Main, new List<BoardChest> { mems[0] }, BaseOfR);
            Program.Check(s4.Seeded == 0 && !b2.Chests.ContainsKey(k1), "BSTK-seed 2. a memory row older than a gone mark is not seeded (PutChest's rule)");
        }

        // DropTable (switch on → off, design.md 6): the table's rows leave, a member-memory row outside stays
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", -8, 7, 4, 18), C("Chest", 5, 5, 18, 18) }, true, null, BaseOfR, T0);
            b.PutChest(Mem(C("Chest", 60, 0, 1, 18, ("Wood", 9)), "Gemini", T0, T0));
            var d = AIBaseStock.DropTable(b, st);
            Program.Check(d.Count == 2 && d[0] == k1 && b.Chests.Count == 1 && b.Chests.ContainsKey(kOut) && st.Rows.Count == 0 && st.Bases.Count == 0,
                "BSTK-drop. switch off: the Live rows leave the board, the memory row outside stays, the state is empty");
        }

        // BSTK-known-merge: a base tile is the table's, outside is memory; the memory chest of a table tile lends placed / seen time
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C("Chest", -8, 7, 4, 18, ("CopperBar", 3)), C("Chest", 5, 5, 18, 18), C("Chest", 7, 7, 1, 18, ("Wood", 4)) }, true, null, BaseOfR, T0);
            b.PutChest(Mem(C("Chest", 60, 0, 1, 18, ("Wood", 9)), "Gemini", T0, T0));        // another member's memory outside the base: not listed
            b.Chests["chest:OldChest@7,7"] = Mem(C("OldChest", 7, 7, 0, 9), "Gemini", T0 - 5000, T0 - 5000);   // an old row at a table tile: the latest seen wins
            var mem = new List<M>
            {
                new M { x = 50, y = 50, key = "chest:Chest@50,50", placed = true, seen = 11 },   // outside: memory
                new M { x = -8, y = 7, key = k1, placed = true, seen = 22 },                  // base tile with a row: rides on it
                new M { x = 3, y = 3, key = "chest:Chest@3,3", seen = 33 },                     // base tile, no row: dropped
                new M { x = 5, y = 5, key = "chest:CopperChest@5,5", placed = true, seen = 44 }, // base tile, another chest's row: not its facts
            };
            var k = AIBaseStock.Known(mem, m => m.x, m => m.y, m => m.key, b.Chests.Values, (x, y) => BaseOfR(x, y) != null);
            var keys = k.ConvertAll(e => e.FromTable ? e.Row.Key : "mem:" + e.Mem.key);
            var e1 = k.Find(e => e.FromTable && e.Row.Key == k1);
            var e2 = k.Find(e => e.FromTable && e.Row.Key == k2);
            Program.Check(string.Join(" ", keys) == $"mem:chest:Chest@50,50 {k1} {k2} chest:Chest@7,7" && e1 != null && e1.HasMem && e1.Mem.placed && e1.Mem.seen == 22 && e1.Row.Items["CopperBar"] == 3
                && e2 != null && !e2.HasMem && e2.Mem == null && k.TrueForAll(e => e.X != 3 || e.Y != 3) && k.TrueForAll(e => e.X != 60),
                $"BSTK-known-merge 1. outside the base: memory; base tiles: the table's rows (one per tile, the latest), placed / seen time from the memory chest of the same tile and key; a base memory chest the table has not: out ({string.Join(" ", keys)})");
            var noKey = AIBaseStock.Known(mem, m => m.x, m => m.y, null, b.Chests.Values, (x, y) => BaseOfR(x, y) != null);
            var outOnly = AIBaseStock.Known(mem, m => m.x, m => m.y, m => m.key, b.Chests.Values, (x, y) => false);
            Program.Check(noKey.Find(e => e.FromTable && e.Row.Key == k2).HasMem && outOnly.Count == 4 && outOnly.TrueForAll(e => !e.FromTable),
                "BSTK-known-merge 2. with no key rule a tile match lends the facts; no table tile at all: the memory as it is (= OwnChests)");
        }

        // BSTK-baseof (R7, 10-1): one base per tile — the radius rule = AIShareBases.IndexAt; a base with an area by its area
        // (inside zone or edge tiles; a tile outside the area within 20 is not it), the others by the radius; overlap: the nearest
        {
            bool same = true; int n = 0;
            for (int x = -30; x <= 130; x += 3) for (int y = -30; y <= 30; y += 3)
            {
                int i = AIShareBases.IndexAt(Bases, x, y);
                string want = i < 0 ? null : Bases[i].Id;
                if (AIBaseStock.BaseOf(Bases, null, x, y) != want) same = false;
                n++;
            }
            // the main base has an area: a strip x in [-40, 10], y in [-5, 5] (its inside and edge tiles); the outpost has none
            Func<ShareBase, int, int, bool?> area = (b, x, y) => b.Main ? (bool?)(x >= -40 && x <= 10 && y >= -5 && y <= 5) : null;
            var tie = new List<ShareBase> { new ShareBase("tile:20,0", false, 20, 0), new ShareBase(Main, true, 0, 0) };
            Program.Check(same && AIBaseStock.BaseOf(Bases, area, -35, 0) == Main && AIBaseStock.BaseOf(Bases, area, 0, 10) == null && AIBaseStock.BaseOf(Bases, area, 10, 5) == Main
                && AIBaseStock.BaseOf(Bases, area, 95, 0) == Out && AIBaseStock.BaseOf(Bases, area, 85, 0) == Out && AIBaseStock.BaseOf(Bases, area, 115, 0) == Out && AIBaseStock.BaseOf(Bases, area, 121, 0) == null
                && AIBaseStock.BaseOf(tie, null, 10, 0) == Main && AIBaseStock.BaseOf(tie, null, 12, 0) == "tile:20,0" && AIBaseStock.BaseOf(null, null, 0, 0) == null,
                $"BSTK-baseof. no area: = IndexAt on {n} tiles; the main base's area: (-35,0) in beyond 20, (0,10) out within 20, (10,5) edge in; the outpost by its radius 20; a tie: the main base");
        }

        // design 3: the words of the other helpers
        Program.Check(AIBaseStock.Ago(T0 + 59999, T0) == "59초 전" && AIBaseStock.Ago(T0 + 60000, T0) == "1분 전" && AIBaseStock.Ago(T0, T0 + 5000) == "0초 전" && AIBaseStock.AgoShort(T0 + 3600000, T0) == "1h"
            && AIBaseStock.Diff(C("Chest", 0, 0, 1, 18, ("A", 2), ("B", 1)), C("Chest", 0, 0, 1, 18, ("B", 1), ("C", 4))) == "A 2→0, C 0→4",
            "BSTK-words. Ago in AIMemory.Ago's words, the log's short ago, Diff by ordinal item names");
    }
}
