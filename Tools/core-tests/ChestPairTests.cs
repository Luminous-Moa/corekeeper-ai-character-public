using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

// The chest pick's work (Core/AIChestPairCore.cs, AIChestPair.cs) —
//   CHP1  ChestPairBook: 40 chests asked many times in a frame = one world scan, the same entity as a fresh search
//   CHP2  a broken pair (chest gone, kind changed on the tile, entity moved, a destroyed entity left beside a new chest) is
//         looked up again, at most one scan a frame; two on one kind and tile: the nearer
//   CHP3  another world clears the book
//   CHP4  ChestPickCache: one list per pick (nested picks share it), the first view by kind and tile (owned or any) = the list's
//         Find, a foreign inner pick is not served, nothing served after the pick
//   CHP5  the MenuGoal ask over 44 chests, some out of sight, some not owned, two on one tile (old: every memory → a fresh visible
//         list; new: AIChestMatch.First, the rule MenuChestMemory runs, over the pick's list): the same memory for every move,
//         the lists made and the time before / after
//   CHP6  the wiring (AIInventory / AIBase / AIChestPair)
public static class ChestPairTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "CHESTPAIR " + what);

    public static void Run()
    {
        Book();
        Broken();
        Worlds();
        Pick();
        MenuGoalCost();
        Wiring();
    }

    sealed class FakeChest { public int Id, Kind, X, Y; public bool Alive = true; public bool Visible = true; public bool Owned = true; public float Dist; }
    sealed class FakeWorld
    {
        public readonly List<FakeChest> Chests = new List<FakeChest>();
        public int Scans;
        public FakeChest ById(int id) => Chests.Find(c => c.Id == id);
    }
    static FakeWorld World40(int n = 40)
    {
        var w = new FakeWorld();
        for (int i = 0; i < n; i++) w.Chests.Add(new FakeChest { Id = i + 1, Kind = 100 + i % 3, X = i % 8 * 2, Y = i / 8 * 2, Dist = i * 0.7f });
        return w;
    }
    static ChestPairBook<int>.Valid ValidIn(FakeWorld w) => (e, k, x, y) => { var c = w.ById(e); return c != null && c.Alive && c.Kind == k && c.X == x && c.Y == y; };
    // the query hands out every entity, a destroyed one left in the world too (the book keeps only valid ones)
    static ChestPairBook<int>.Scan ScanIn(FakeWorld w) => put => { w.Scans++; foreach (var c in w.Chests) put(c.Kind, c.X, c.Y, c.Id, c.Dist); };
    static int Fresh(FakeWorld w, int k, int x, int y) { FakeChest best = null; foreach (var z in w.Chests) if (z.Alive && z.Kind == k && z.X == x && z.Y == y && (best == null || z.Dist < best.Dist)) best = z; return best?.Id ?? 0; }

    static void Book()
    {
        var w = World40(); var book = new ChestPairBook<int>(); var valid = ValidIn(w); var scan = ScanIn(w);
        bool same = true;
        for (int round = 0; round < 50; round++)
            foreach (var c in w.Chests)
            {
                bool found = book.Find(w, 1, c.Kind, c.X, c.Y, valid, scan, out int e);
                same &= found && e == Fresh(w, c.Kind, c.X, c.Y);
            }
        Check(same, "CHP1 every one of 40 chests found as a fresh search finds it (50 rounds)");
        Check(w.Scans == 1 && book.Scans == 1, $"CHP1 one world scan for 2000 asks in a frame (scans {w.Scans})");
        foreach (var c in w.Chests) book.Find(w, 2, c.Kind, c.X, c.Y, valid, scan, out _);
        Check(w.Scans == 1, $"CHP1 the next frame asks no scan while every pair holds (scans {w.Scans})");
        Check(!book.Find(w, 2, 999, 0, 0, valid, scan, out _) && w.Scans == 2, "CHP1 an unknown chest scans once");
        Check(!book.Find(w, 2, 999, 0, 0, valid, scan, out _) && w.Scans == 2, "CHP1 …and not again in that frame");
        Check(!book.Find(w, 3, 999, 0, 0, valid, scan, out _) && w.Scans == 3, "CHP1 …once again in the next frame");
    }

    static void Broken()
    {
        var w = World40(); var book = new ChestPairBook<int>(); var valid = ValidIn(w); var scan = ScanIn(w);
        foreach (var c in w.Chests) book.Find(w, 1, c.Kind, c.X, c.Y, valid, scan, out _);
        var a = w.Chests[5]; a.Alive = false;
        Check(!book.Find(w, 2, a.Kind, a.X, a.Y, valid, scan, out _) && w.Scans == 2, "CHP2 a gone chest: no entity, one scan");
        var b = w.Chests[6];
        Check(book.Find(w, 2, b.Kind, b.X, b.Y, valid, scan, out int eb) && eb == b.Id && w.Scans == 2, "CHP2 the others still paired after that scan");
        // the tile gets another kind of chest (a new entity), the old memory's kind asks
        var c7 = w.Chests[7]; int oldKind = c7.Kind; c7.Alive = false; w.Chests.Add(new FakeChest { Id = 500, Kind = 777, X = c7.X, Y = c7.Y });
        Check(!book.Find(w, 3, oldKind, c7.X, c7.Y, valid, scan, out _), "CHP2 a tile with another kind now: the old kind finds none");
        Check(book.Find(w, 3, 777, c7.X, c7.Y, valid, scan, out int e7) && e7 == 500, "CHP2 …the new kind finds the new entity (from that frame's scan)");
        // the paired entity now stands elsewhere (moved / index reused): the pair is dropped
        var c8 = w.Chests[8]; book.Find(w, 3, c8.Kind, c8.X, c8.Y, valid, scan, out _); c8.X += 40;
        Check(!book.Find(w, 4, c8.Kind, c8.X - 40, c8.Y, valid, scan, out _), "CHP2 an entity off its tile is no longer that memory's chest");
        Check(book.Find(w, 5, c8.Kind, c8.X, c8.Y, valid, scan, out int e8) && e8 == c8.Id, "CHP2 …and is found at its new tile");
        // a chest broken and the same kind put back on its tile: the destroyed entity is still in the query, before the new one
        var c9 = w.Chests[9]; book.Find(w, 5, c9.Kind, c9.X, c9.Y, valid, scan, out _);
        c9.Alive = false; int at = w.Chests.IndexOf(c9);
        w.Chests.Insert(at + 1, new FakeChest { Id = 600, Kind = c9.Kind, X = c9.X, Y = c9.Y, Dist = c9.Dist });
        Check(book.Find(w, 6, c9.Kind, c9.X, c9.Y, valid, scan, out int e9) && e9 == 600, "CHP2 a destroyed entity left beside a new chest of its kind and tile: the new chest");
        Check(book.Find(w, 6, c9.Kind, c9.X, c9.Y, valid, scan, out int e9b) && e9b == 600 && w.Scans == book.Scans, "CHP2 …and it stays paired in that frame");
        // two chests of one kind on one tile: the nearer (the query gives the farther first)
        var w2 = World40(); var book2 = new ChestPairBook<int>();
        var c0 = w2.Chests[0]; c0.Dist = 9f;
        w2.Chests.Add(new FakeChest { Id = 700, Kind = c0.Kind, X = c0.X, Y = c0.Y, Dist = 2f });
        Check(book2.Find(w2, 1, c0.Kind, c0.X, c0.Y, ValidIn(w2), ScanIn(w2), out int e0) && e0 == 700 && e0 == Fresh(w2, c0.Kind, c0.X, c0.Y), "CHP2 two of one kind on one tile: the nearer, as the nearest-first list");
    }

    static void Worlds()
    {
        var w1 = World40(); var w2 = World40(); w2.Chests[0].Id = 900;
        var book = new ChestPairBook<int>();
        var c = w1.Chests[0];
        book.Find(w1, 1, c.Kind, c.X, c.Y, ValidIn(w1), ScanIn(w1), out int e1);
        book.Find(w2, 1, c.Kind, c.X, c.Y, ValidIn(w2), ScanIn(w2), out int e2);
        Check(e1 == 1 && e2 == 900 && w2.Scans == 1, "CHP3 another world: its own scan and entity");
    }

    sealed class V { public int Kind, X, Y; public bool Own, Seen = true; public float Dist; public int Entity; }
    static void Pick()
    {
        var cache = new ChestPickCache<V>(); object world = new object(); object other = new object();
        int builds = 0;
        var all = new List<V>();
        var r = new Random(7);
        for (int i = 0; i < 60; i++) all.Add(new V { Kind = 100 + r.Next(3), X = r.Next(6), Y = r.Next(6), Own = r.Next(4) != 0, Seen = r.Next(5) != 0, Dist = (float)r.NextDouble() * 20, Entity = i + 1 });
        all.Add(new V { Kind = 200, X = 10, Y = 10, Own = true, Seen = false, Dist = 1f, Entity = 801 });   // alone on its key, out of sight
        all.Add(new V { Kind = 201, X = 10, Y = 11, Own = false, Seen = true, Dist = 1.5f, Entity = 802 });   // alone on its key, not owned
        all.Sort((a, b) => a.Dist.CompareTo(b.Dist));
        var views = all.FindAll(v => v.Seen);   // the visible list (ChestsInView): chests out of sight are not in it
        Func<List<V>> build = () => { builds++; return new List<V>(views); };
        ChestPickCache<V>.KeyOf keyOf = v => (v.Kind, v.X, v.Y);
        ChestPickCache<V>.Owned owned = v => v.Own;
        Check(cache.List(world, 1, build) == null && !cache.TryVisible(world, 1, build, keyOf, owned, 100, 0, 0, true, out _), "CHP4 no pick: nothing served");
        bool f0 = cache.Enter(world, 1);
        bool same = true;
        for (int k = 100; k < 103; k++) for (int x = 0; x < 6; x++) for (int y = 0; y < 6; y++)
            foreach (bool own in new[] { true, false })
            {
                cache.TryVisible(world, 1, build, keyOf, owned, k, x, y, own, out var got);
                var want = views.Find(v => v.Kind == k && v.X == x && v.Y == y && (!own || v.Own));
                same &= ReferenceEquals(got, want);
            }
        Check(same, "CHP4 the first view by kind and tile (owned / any) = the list's Find, every key (60 chests, some out of sight, some not owned)");
        var hidden = all.Find(h => h.Entity == 801);
        var notMine = views.Find(h => h.Entity == 802);
        V gotHidden = null, gotNotMine = null, gotNotMineAny = null;
        if (hidden != null) cache.TryVisible(world, 1, build, keyOf, owned, hidden.Kind, hidden.X, hidden.Y, false, out gotHidden);
        if (notMine != null) { cache.TryVisible(world, 1, build, keyOf, owned, notMine.Kind, notMine.X, notMine.Y, true, out gotNotMine); cache.TryVisible(world, 1, build, keyOf, owned, notMine.Kind, notMine.X, notMine.Y, false, out gotNotMineAny); }
        Check(hidden != null && gotHidden == null, "CHP4 a chest out of sight: none");
        Check(notMine != null && gotNotMine == null && ReferenceEquals(gotNotMineAny, notMine), "CHP4 a chest not owned: none when owned is asked, itself when any is");
        bool f1 = cache.Enter(world, 1);
        cache.List(world, 1, build);
        bool f2 = cache.Enter(other, 1);
        Check(f2 && cache.List(other, 1, build) == null && cache.List(world, 1, build) == null, "CHP4 a foreign inner pick (another world) is not served, nor the outer one while it is open");
        cache.Exit(f2);
        Check(cache.List(world, 1, build) != null && cache.List(world, 2, build) == null, "CHP4 after it the outer pick is served again, another member is not");
        cache.Exit(f1); cache.Exit(f0);
        Check(builds == 1, $"CHP4 one list for the nested pick (builds {builds})");
        Check(cache.List(world, 1, build) == null, "CHP4 nothing served after the pick");
        bool f3 = cache.Enter(world, 1); cache.List(world, 1, build); cache.Exit(f3);
        Check(builds == 2, "CHP4 a new pick makes its own list");
    }

    // the pick of one store errand step: MenuMoves over a chest's slots, each candidate's MenuGoal twice (Add, MenuMaximum)
    sealed class M { public int Kind, X, Y; }
    static void MenuGoalCost()
    {
        var w = World40(44); int lists = 0;
        // some chests out of sight, some not owned, and a second chest of one kind on another's tile (farther)
        foreach (int i in new[] { 3, 17, 30 }) w.Chests[i].Visible = false;
        foreach (int i in new[] { 5, 21, 38 }) w.Chests[i].Owned = false;
        var twin = w.Chests[12]; w.Chests.Add(new FakeChest { Id = 900, Kind = twin.Kind, X = twin.X, Y = twin.Y, Dist = twin.Dist + 3f });
        // the memories: one per tile and kind, in table order
        var memories = new List<M>();
        foreach (var c in w.Chests) if (!memories.Exists(m => m.Kind == c.Kind && m.X == c.X && m.Y == c.Y)) memories.Add(new M { Kind = c.Kind, X = c.X, Y = c.Y });
        List<V> VisibleNow() { lists++; var l = new List<V>(); foreach (var c in w.Chests) if (c.Alive && c.Visible) l.Add(new V { Kind = c.Kind, X = c.X, Y = c.Y, Own = c.Owned, Dist = c.Dist, Entity = c.Id }); l.Sort((a, b) => a.Dist.CompareTo(b.Dist)); return l; }
        M OldMemory(int chest)
        {
            foreach (var m in memories)
            {
                var v = VisibleNow().Find(z => z.Kind == m.Kind && z.X == m.X && z.Y == m.Y && z.Own);
                if ((v?.Entity ?? 0) == chest) return m;
            }
            return null;
        }
        var cache = new ChestPickCache<V>(); object world = w;
        Func<List<V>> build = VisibleNow;
        int VisibleEntity(M m) { cache.TryVisible(world, 1, build, v => (v.Kind, v.X, v.Y), v => v.Own, m.Kind, m.X, m.Y, true, out var v); return v?.Entity ?? 0; }
        M NewMemory(int chest)
        {
            var c = w.ById(chest); if (c == null) return null;
            return AIChestMatch.First(memories, false, m => m.Kind == c.Kind && m.X == c.X && m.Y == c.Y, m => VisibleEntity(m) == chest);
        }
        const int moves = 36;
        int[] targets = { 44, 7, 23, 4, 18, 6, 22, 900, 13 };   // the last in table, early, middle, out of sight (4, 18), not owned (6, 22), the farther twin, the nearer twin
        bool same = true; var sw = Stopwatch.StartNew();
        var oldAnswers = new List<M>();
        foreach (int t in targets) for (int k = 0; k < moves * 2; k++) oldAnswers.Add(OldMemory(t));
        double oldMs = sw.Elapsed.TotalMilliseconds; int oldLists = lists; lists = 0; sw.Restart();
        var newAnswers = new List<M>();
        foreach (int t in targets) { bool f = cache.Enter(world, 1); for (int k = 0; k < moves * 2; k++) newAnswers.Add(NewMemory(t)); cache.Exit(f); }
        double newMs = sw.Elapsed.TotalMilliseconds; int newLists = lists;
        for (int i = 0; i < oldAnswers.Count; i++) same &= ReferenceEquals(oldAnswers[i], newAnswers[i]);
        int found = oldAnswers.FindAll(a => a != null).Count, none = oldAnswers.Count - found;
        Check(same && found > 0 && none > 0, $"CHP5 AIChestMatch.First over the pick = the old search for every move ({found} found, {none} none: out of sight, not owned, the farther twin)");
        Check(OldMemory(900) == null && OldMemory(13) != null && OldMemory(4) == null && OldMemory(6) == null, "CHP5 the old search itself: none for the farther twin, out of sight and not owned; the nearer twin found");
        Check(newLists == targets.Length, $"CHP5 one visible list per pick: before {oldLists} lists ({oldMs:F1} ms), after {newLists} ({newMs:F2} ms)");
        Console.WriteLine($"  CHESTPAIR CHP5 measure: {targets.Length} picks × {moves * 2} MenuGoal asks over 45 chests — lists {oldLists} → {newLists}, {oldMs:F1} ms → {newMs:F2} ms");
    }

    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal); if (i < 0) return "";
        int j = src.IndexOf("\n    }\n", i, StringComparison.Ordinal); return j < 0 ? src.Substring(i) : src.Substring(i, j - i);
    }
    static void Wiring()
    {
        string inv = Src("AIInventory.cs"), bas = Src("AIBase.cs"), pair = Src("AIChestPair.cs");
        Check(!inv.Contains("KnownChests().Find(x => MenuVisibleChest(world, player, x) == move.chest)"), "CHP6 MenuGoal no longer asks every known chest's visible list");
        Check(Body(inv, "private static AIBase.ChestMem MenuChestMemory(").Contains("AIChestMatch.First(AIBase.KnownChests(), any, x => x.id == id && math.all(x.tile == tile), x => MenuVisibleChest(world, player, x) == chest)"), "CHP6 MenuChestMemory runs AIChestMatch.First (the rule of CHP5) over the chest's kind and tile");
        Check(Body(inv, "internal static List<AIInventoryMove> MenuMoves(").Contains("AIChestPair.Pick(world, player)"), "CHP6 MenuMoves is one pick");
        Check(Body(inv, "private AIInventoryMove ErrandNextMove(").Contains("AIChestPair.Pick(world, player)"), "CHP6 the errand's next move is one pick");
        Check(Body(inv, "public static List<AILife.Entry> LifeEntries(").Contains("AIChestPair.Pick(world, player)") && Body(inv, "public static List<AICandidate> CandidatesFor(").Contains("AIChestPair.Pick(world, player)"), "CHP6 the life rows and the chest candidates are one pick each");
        foreach (var head in new[] { "private static List<AICandidate> CandidatesForNow(", "private static List<AILife.Entry> LifeEntriesNow(", "private static List<AIInventoryMove> MenuMovesNow(", "private AIInventoryMove ErrandNextMoveNow(" })
        {
            string body = Body(inv, head);
            Check(body.Length > 0 && !body.Contains("NoteOpened(") && !body.Contains("Forget(") && !body.Contains("Observe("), $"CHP6 a pick only reads the chest memory: {head.Substring(head.LastIndexOf(' ') + 1)} has no NoteOpened / Forget / Observe");
        }
        Check(!inv.Contains("VisibleKnownChest(AIBase.ChestsInView(") && !inv.Contains("ChestsInView(world, player).Find(c => c.id == memory.id"), "CHP6 no visible-list search per remembered chest left in AIInventory");
        Check(Body(bas, "public static List<ChestView> ChestsInView(").Contains("AIChestPair.PickList(server, player)"), "CHP6 ChestsInView hands out the pick's list");
        Check(Body(pair, "static void ScanWorld(").Contains("EntityDestroyedCD") && Body(pair, "static void ScanWorld(").Contains("math.distance(_me.xz, p.xz)"), "CHP6 the pair scan leaves out destroyed chests and gives each one's distance");
        Check(inv.Contains("\"inv.menugoal\"") && inv.Contains("\"inv.menumoves\"") && inv.Contains("\"inv.errandpick\"") && bas.Contains("\"chest.inview\"") && pair.Contains("\"chest.pairscan\""), "CHP6 the timed sections (inv.menugoal, inv.menumoves, inv.errandpick, chest.inview, chest.pairscan)");
    }
}
