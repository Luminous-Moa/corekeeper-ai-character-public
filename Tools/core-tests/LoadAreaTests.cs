using System;
using System.Collections.Generic;

// share-review-k2 고칠 것 1 (2026-11-14): the load test of the base stock table — the players' KeepAreaLoadedCD circles (Core/AILoadArea,
// shared with 채집 기지범위 dev-18) — and the table's safety (Apply: loaded but not one chest found → rows kept). The scene of the review:
// every member left the base, the server keeps its sub maps (AITileReader.Loaded says loaded), the chests' entities are gone; two reads
// must keep every row and say "N분 전 읽은 값".
public static class LoadAreaTests
{
    public static void Run()
    {
        // (a) TileIn: PugGeometry.Circle.Contains — distance² ≤ r², the edge in (probed on the game's DLL: (10,0) and (6,8) in r 10)
        var one = new List<LoadCircle> { new LoadCircle(0, 0, 300f, 10f, 5f) };
        Program.Check(AILoadArea.TileIn(one, 10, 0) && AILoadArea.TileIn(one, 6, 8) && !AILoadArea.TileIn(one, 7, 8) && !AILoadArea.TileIn(one, 11, 0)
            && AILoadArea.TileIn(one, 11, 0, LoadRing.Keep) && AILoadArea.TileIn(one, 3, 4, LoadRing.Immediate) && !AILoadArea.TileIn(one, 4, 4, LoadRing.Immediate)
            && !AILoadArea.TileIn(null, 0, 0) && !AILoadArea.TileIn(new List<LoadCircle>(), 0, 0),
            "LOADAREA-a. TileIn: inside a circle of the ring, the edge in ((10,0), (6,8) in Start 10; (7,8) out); Keep / Immediate rings; no circle: out");
        // (b) a rectangle: the union of the circles (the game loads chunk by chunk by any circle) / one circle
        var two = new List<LoadCircle> { new LoadCircle(0, 0, 30f, 10f, 4f), new LoadCircle(18, 0, 30f, 10f, 4f) };
        int outside = AILoadArea.TilesOutside(two, -2, -2, 20, 2);
        Program.Check(AILoadArea.RectIn(two, -2, -2, 20, 2) && outside == 0 && !AILoadArea.RectInOne(two, -2, -2, 20, 2) && AILoadArea.RectInOne(two, -2, -2, 2, 2)
            && AILoadArea.TilesOutside(two, -2, -2, 30, 2) == 14 && AILoadArea.TilesOutside(two, 30, 2, -2, -2) == 14 && !AILoadArea.RectIn(two, -2, -2, 30, 2)
            && AILoadArea.TilesOutside(null, 0, 0, 2, 1) == 6,
            $"LOADAREA-b. a rectangle in the union of two circles (each tile in one of them) though in no single one; RectInOne for one circle; the tiles outside counted (x 28 at y ±1 ±2, x 29..30 all: 14), upside down the same, no circle: all out");
        // DiskIn: a base of radius 20 is loaded when one start circle holds its whole disk
        var p = new List<LoadCircle> { new LoadCircle(0, 0, 300f, 250f, 64f) };
        Program.Check(AILoadArea.DiskIn(p, 230, 0, 20f) && !AILoadArea.DiskIn(p, 231, 0, 20f) && AILoadArea.DiskIn(new List<LoadCircle> { new LoadCircle(0, 0, 30f, 10f, 4f) }, 10, 0, 20f) && !AILoadArea.DiskIn(null, 0, 0, 20f),
            "LOADAREA-disk. the base at 230 of a start circle of 250 is loaded (230 + 20 ≤ 250), at 231 not; a start circle smaller than the base: the base tile inside it");

        // the scene: the base read with 3 rows; then every player is 400 tiles away (the sub maps stay: a sub-map test would say loaded)
        var bases = new List<ShareBase> { new ShareBase("base", true, 0, 0) };
        string BaseOf(int x, int y) => AIBaseStock.BaseOf(bases, null, x, y);
        const long T0 = 9_000_000;
        var b = new ShareBoard(); var st = new BaseStockState();
        BoardChest C(int x, int y, int n) { var c = new BoardChest { Key = $"chest:Chest@{x},{y}", X = x, Y = y, Opened = true, Free = 5, Slots = 18 }; c.Items["Wood"] = n; return c; }
        var here = new List<LoadCircle> { new LoadCircle(2, 2, 300f, 250f, 64f) };
        AIBaseStock.Apply(b, st, "base", new List<BoardChest> { C(3, 4, 5), C(-5, 5, 2), C(8, -3, 9) }, AILoadArea.DiskIn(here, 0, 0, 20f), (x, y) => AILoadArea.TileIn(here, x, y), BaseOf, T0);
        var away = new List<LoadCircle> { new LoadCircle(400, 0, 300f, 250f, 64f) };
        bool loadedAway = AILoadArea.DiskIn(away, 0, 0, 20f);
        var r1 = AIBaseStock.Apply(b, st, "base", new List<BoardChest>(), loadedAway, (x, y) => AILoadArea.TileIn(away, x, y), BaseOf, T0 + 2000);
        var r2 = AIBaseStock.Apply(b, st, "base", new List<BoardChest>(), loadedAway, (x, y) => AILoadArea.TileIn(away, x, y), BaseOf, T0 + 4000);
        Program.Check(!loadedAway && r1.Unloaded && r2.Unloaded && b.Chests.Count == 3 && st.Of("base").Stale && st.Of("base").ReadMs == T0 && r2.Removed.Count == 0,
            $"LOADAREA-left. everyone 400 tiles off: the base is not loaded by the circles; two reads keep the 3 rows, Stale ({r2.Log})");
        // the sub map trap: a load test that says loaded (the sub maps never go) while the query finds no chest — the safety keeps them
        var b2 = new ShareBoard(); var st2 = new BaseStockState();
        AIBaseStock.Apply(b2, st2, "base", new List<BoardChest> { C(3, 4, 5), C(-5, 5, 2), C(8, -3, 9) }, true, null, BaseOf, T0);
        var t1 = AIBaseStock.Apply(b2, st2, "base", new List<BoardChest>(), true, null, BaseOf, T0 + 25 * 60_000);
        var t2 = AIBaseStock.Apply(b2, st2, "base", new List<BoardChest>(), true, null, BaseOf, T0 + 25 * 60_000 + 2000);
        string head = AIBaseStock.Head(st2.Of("base").Rows, st2.Of("base"), T0 + 25 * 60_000 + 3000);
        Program.Check(t1.NoneFound && t2.NoneFound && t2.Unloaded && b2.Chests.Count == 3 && st2.Of("base").Stale && st2.Of("base").ReadMs == T0 && t2.Missed.Count == 0 && t2.Removed.Count == 0
            && head == "공용 상자 3개(25분 전 읽은 값 — 방금 읽었지만 상자를 하나도 못 찾아 다시 봄)" && t2.Log == "BASESTOCK base base: loaded but no chest of it found, last read 25m ago, 3 rows kept",
            $"LOADAREA-trap. judged loaded, no chest in the query, twice: every row kept, Stale, '{head}'");
        // ... but a chest a member saw gone (NoteGone → GoneReread) still goes, by two misses
        AIBaseStock.GoneReread(st2, "chest:Chest@3,4", BaseOf, out _);
        var g1 = AIBaseStock.Apply(b2, st2, "base", new List<BoardChest>(), true, null, BaseOf, T0 + 26 * 60_000);
        var g2 = AIBaseStock.Apply(b2, st2, "base", new List<BoardChest>(), true, null, BaseOf, T0 + 26 * 60_000 + 2000);
        Program.Check(g1.Missed.Count == 1 && g2.Removed.Count == 1 && g2.Removed[0] == "chest:Chest@3,4" && b2.Chests.Count == 2 && g2.RevUp,
            $"LOADAREA-gone. in that state a chest a member saw gone is missed, then gone (2 reads); the other two kept ({g2.Log})");
        // the band: a row between the start circle (250) and the keep circle (300) is loaded only if it was — not counted
        var band = new List<LoadCircle> { new LoadCircle(-270, 0, 300f, 250f, 64f) };   // the base disk is not in it; (3,4) at 273: in Keep, not Start
        var b3 = new ShareBoard(); var st3 = new BaseStockState();
        AIBaseStock.Apply(b3, st3, "base", new List<BoardChest> { C(3, 4, 5), C(-15, 0, 2) }, true, null, BaseOf, T0);
        var k1 = AIBaseStock.Apply(b3, st3, "base", new List<BoardChest> { C(-15, 0, 2) }, true, (x, y) => AILoadArea.TileIn(band, x, y), BaseOf, T0 + 2000);
        var k2 = AIBaseStock.Apply(b3, st3, "base", new List<BoardChest> { C(-15, 0, 2) }, true, (x, y) => AILoadArea.TileIn(band, x, y), BaseOf, T0 + 4000);
        Program.Check(AILoadArea.TileIn(band, 3, 4, LoadRing.Keep) && !AILoadArea.TileIn(band, 3, 4) && k1.KeptUnloadedTiles == 1 && k2.KeptUnloadedTiles == 1 && b3.Chests.ContainsKey("chest:Chest@3,4") && st3.Row("chest:Chest@3,4").Missed == 0,
            "LOADAREA-band. a row in the keep circle but outside every start circle (the 250~300 band) is not counted missed (kept over two reads)");

        // ---- LoadHold ('몇 초 이어진 뒤', shared with 기지범위): inside without a break for HoldMs; a look GapMs after the one before starts again
        {
            var h = new LoadHold();
            bool a0 = h.Note("k", true, 1000), a1 = h.Note("k", true, 2000), a2 = h.Note("k", true, 3999), a3 = h.Note("k", true, 4000);
            bool held = h.Held("k", 4500), stale = h.Held("k", 4000 + LoadHold.GapMs + 1);
            h.Note("k", true, 9000);   // 5 s after the last look: continuity not known → again from 9000
            bool again = h.Note("k", true, 10000) || h.Held("k", 11000);
            h.Note("k", false, 12000);
            Program.Check(!a0 && !a1 && !a2 && a3 && held && !stale && !again && !h.Held("k", 12000) && h.Since("k") == -1 && !h.Note("", true, 0),
                "LOADAREA-hold. LoadHold: held after HoldMs inside (3 s), not when the last look is older than GapMs, again from the start after a gap, gone when outside");
        }
        // the three scenes of share-review-k2 (N1 and the loading delay), as the reader runs them: tile misses only in an immediate circle held
        // HoldMs; the base settled the same way; looks once a second (Watch) and at every read
        {
            var hb = new ShareBoard(); var hs = new BaseStockState(); var hold = new LoadHold();
            var three = new List<BoardChest> { C(3, 4, 5), C(-5, 5, 2), C(8, -3, 9) };
            // the table read the base before; then everyone left (kept) and a player comes back at t = A
            AIBaseStock.Apply(hb, hs, "base", three, true, null, BaseOf, T0);
            const long A = T0 + 600_000; long lastNote = A - 1000;   // the reader looks once a second (Watch) between reads
            var at = new List<LoadCircle> { new LoadCircle(1, 1, 300f, 250f, 200f) };
            BaseStockResult Read(long now, List<BoardChest> found)
            {
                for (long w = Math.Max(A, lastNote + 1000); w <= now; w += 1000) { lastNote = w; hold.Note("base:base", AILoadArea.DiskIn(at, 0, 0, 20f, LoadRing.Immediate), w); foreach (var c in hb.Chests.Values) hold.Note($"tile:{c.X},{c.Y}", AILoadArea.TileIn(at, c.X, c.Y, LoadRing.Immediate), w); }
                return AIBaseStock.Apply(hb, hs, "base", found, AILoadArea.DiskIn(at, 0, 0, 20f), (x, y) => AILoadArea.TileIn(at, x, y, LoadRing.Immediate) && hold.Held($"tile:{x},{y}", now), BaseOf, now, hold.Held("base:base", now));
            }
            // arrival: the first two reads find only some of the chests (the chunks still loading) — no miss counted, every row kept
            var p1 = Read(A + 500, new List<BoardChest> { C(3, 4, 5) });
            var p2 = Read(A + 2500, new List<BoardChest> { C(3, 4, 5), C(-5, 5, 2) });
            var p3 = Read(A + 4500, three);
            Program.Check(p1.Missed.Count == 0 && p2.Missed.Count == 0 && p1.Removed.Count == 0 && p2.Removed.Count == 0 && hb.Chests.Count == 3 && p3.Missed.Count == 0 && hs.Row("chest:Chest@8,-3").Missed == 0,
                $"LOADAREA-arrive. right after arriving two reads find 1 then 2 of the 3 chests: nothing counted missed (not held 3 s in the immediate circle), all kept; then all found ({p2.Log})");
            // the last chest gone (the host broke them all; no member remembered them): settled, no chest found — kept twice (the head says
            // so, not 'far'), at the third such read the normal rule counts, the fourth removes
            var z1 = Read(A + 10_000, new List<BoardChest>()); string h1 = AIBaseStock.Head(hs.Of("base").Rows, hs.Of("base"), A + 10_500);
            var z2 = Read(A + 12_000, new List<BoardChest>());
            var z3 = Read(A + 14_000, new List<BoardChest>());
            var z4 = Read(A + 16_000, new List<BoardChest>());
            Program.Check(z1.NoneFound && z2.NoneFound && !z3.NoneFound && z3.Missed.Count == 3 && z4.Removed.Count == 3 && hb.Chests.Count == 0 && h1.EndsWith("읽은 값 — 방금 읽었지만 상자를 하나도 못 찾아 다시 봄)", StringComparison.Ordinal) && !h1.Contains("기지가 멀어"),
                $"LOADAREA-empty (N1). settled and no chest found: kept 2 reads ('{h1}'), the 3rd counts them missed, the 4th removes the 3 rows ({z4.Log})");
            // K4N-1 · review-indep 3: 'no chest found' before the base is settled does not count — five such reads, then settled: the first
            // settled read still keeps the rows (the count starts there), the third settled one counts them missed
            {
                var eb = new ShareBoard(); var es = new BaseStockState();
                AIBaseStock.Apply(eb, es, "base", three, true, null, BaseOf, T0);
                BaseStockResult r = null;
                for (int i = 0; i < 5; i++) r = AIBaseStock.Apply(eb, es, "base", new List<BoardChest>(), true, (x, y) => false, BaseOf, T0 + 2000 * (i + 1), false);
                bool before = r.NoneFound && es.Of("base").ZeroReads == 0 && eb.Chests.Count == 3;
                var s1 = AIBaseStock.Apply(eb, es, "base", new List<BoardChest>(), true, (x, y) => true, BaseOf, T0 + 12_000, true);
                var s2 = AIBaseStock.Apply(eb, es, "base", new List<BoardChest>(), true, (x, y) => true, BaseOf, T0 + 14_000, true);
                var s3 = AIBaseStock.Apply(eb, es, "base", new List<BoardChest>(), true, (x, y) => true, BaseOf, T0 + 16_000, true);
                Program.Check(before && s1.NoneFound && s1.Missed.Count == 0 && s2.NoneFound && !s3.NoneFound && s3.Missed.Count == 3 && eb.Chests.Count == 3,
                    $"LOADAREA-empty-early (K4N-1). 5 reads of no chest before settled count nothing; settled: read 1 and 2 keep the rows, read 3 counts them missed ({s3.Log})");
            }
            // a base 180~250 tiles from the nearest player: in the start circle (read), not in the immediate one — a chest late to load is not counted
            var fb = new ShareBoard(); var fs2 = new BaseStockState(); var fh = new LoadHold();
            var far = new List<LoadCircle> { new LoadCircle(-220, 0, 300f, 250f, 200f) };
            AIBaseStock.Apply(fb, fs2, "base", three, true, null, BaseOf, T0);
            BaseStockResult FarRead(long now) { fh.Note("base:base", AILoadArea.DiskIn(far, 0, 0, 20f, LoadRing.Immediate), now); foreach (var c in fb.Chests.Values) fh.Note($"tile:{c.X},{c.Y}", AILoadArea.TileIn(far, c.X, c.Y, LoadRing.Immediate), now); return AIBaseStock.Apply(fb, fs2, "base", new List<BoardChest> { C(-5, 5, 2) }, AILoadArea.DiskIn(far, 0, 0, 20f), (x, y) => AILoadArea.TileIn(far, x, y, LoadRing.Immediate) && fh.Held($"tile:{x},{y}", now), BaseOf, now, fh.Held("base:base", now)); }
            BaseStockResult last = null; for (int i = 0; i < 6; i++) last = FarRead(T0 + 10_000 + 2000 * i);
            Program.Check(AILoadArea.DiskIn(far, 0, 0, 20f) && !AILoadArea.TileIn(far, 3, 4, LoadRing.Immediate) && fb.Chests.Count == 3 && last.Missed.Count == 0 && last.Removed.Count == 0 && last.KeptUnloadedTiles == 2,
                $"LOADAREA-far. a base 220 tiles off: read (start circle), the two chests not found yet are outside every immediate circle — kept over 6 reads ({last.Log})");
        }

        // ---- K5 결함 2 (live-k5/cause.md 2-5, 2026-11-15): the game disables a chest 109 tiles from every PlayerGhost.cameraPosition
        // (DisableEntitiesSystem); 2B counts a miss — and the none-found safety — only inside an enable circle (EnableRadius 100) held 3 s
        {
            var cam = new List<(float X, float Y)> { (0f, 0f) };
            Program.Check(AILoadArea.EnableRadius == 100f && AILoadArea.EnableIn(cam, 100, 0) && AILoadArea.EnableIn(cam, 60, 80) && !AILoadArea.EnableIn(cam, 61, 80) && !AILoadArea.EnableIn(cam, 101, 0)
                && AILoadArea.EnableIn(new List<(float X, float Y)> { (-82f, 32f), (0.5f, 0.5f) }, 70.5f, 70.5f) && !AILoadArea.EnableIn(null, 0, 0) && !AILoadArea.EnableIn(new List<(float X, float Y)>(), 0, 0)
                && AILoadArea.EnableDiskIn(cam, 80, 0, 20f) && !AILoadArea.EnableDiskIn(cam, 81, 0, 20f) && !AILoadArea.EnableDiskIn(null, 0, 0, 20f),
                "LOADAREA-enable. EnableIn: within 100 of some camera position, the edge in ((100,0), (60,80); (61,80) out), float centres; EnableDiskIn: the base of 20 at 80 in, at 81 not");
            // the reader's composition (AIBaseStockReader.Read / NoteHold): a tile counts when inside an immediate circle and an enable circle,
            // both held HoldMs; the base settled when its disk is in both
            BaseStockResult Scene(ShareBoard sb, BaseStockState ss, LoadHold hh, List<LoadCircle> circles, List<(float X, float Y)> cams, long now, List<BoardChest> found, int disabled = 0)
            {
                hh.Note("base:base", AILoadArea.DiskIn(circles, 0, 0, 20f, LoadRing.Immediate) && AILoadArea.EnableDiskIn(cams, 0, 0, 20f), now);
                foreach (var c in sb.Chests.Values) hh.Note($"tile:{c.X},{c.Y}", AILoadArea.TileIn(circles, c.X, c.Y, LoadRing.Immediate) && AILoadArea.EnableIn(cams, c.X, c.Y), now);
                return AIBaseStock.Apply(sb, ss, "base", found, AILoadArea.DiskIn(circles, 0, 0, 20f),
                    (x, y) => AILoadArea.TileIn(circles, x, y, LoadRing.Immediate) && AILoadArea.EnableIn(cams, x, y) && hh.Held($"tile:{x},{y}", now), BaseOf, now, hh.Held("base:base", now), disabled);
            }
            // S4: everyone 150 tiles off (in the start and immediate circles, out of every enable circle) and the query found nothing (2A failed):
            // twelve reads 2 s apart keep the row — no miss, the none-found safety never lets go (not settled); before 2B it went at the 6th
            {
                var eb = new ShareBoard(); var es = new BaseStockState(); var eh = new LoadHold();
                var circles = new List<LoadCircle> { new LoadCircle(150, 0, 300f, 250f, 200f) }; var cams = new List<(float X, float Y)> { (150f, 0f), (152f, 1f) };
                AIBaseStock.Apply(eb, es, "base", new List<BoardChest> { C(3, 4, 5) }, true, null, BaseOf, T0);
                BaseStockResult r = null; int missed = 0;
                for (int i = 0; i < 12; i++) { r = Scene(eb, es, eh, circles, cams, T0 + 10_000 + 2000 * i, new List<BoardChest>()); missed += r.Missed.Count + r.Removed.Count; }
                // the same scene without the enable condition (the K4 reader) loses it
                var ob = new ShareBoard(); var os = new BaseStockState(); var oh = new LoadHold(); bool lost = false;
                AIBaseStock.Apply(ob, os, "base", new List<BoardChest> { C(3, 4, 5) }, true, null, BaseOf, T0);
                for (int i = 0; i < 12 && !lost; i++)
                {
                    long now = T0 + 10_000 + 2000 * i;
                    oh.Note("base:base", AILoadArea.DiskIn(circles, 0, 0, 20f, LoadRing.Immediate), now); oh.Note("tile:3,4", AILoadArea.TileIn(circles, 3, 4, LoadRing.Immediate), now);
                    lost = AIBaseStock.Apply(ob, os, "base", new List<BoardChest>(), true, (x, y) => AILoadArea.TileIn(circles, x, y, LoadRing.Immediate) && oh.Held($"tile:{x},{y}", now), BaseOf, now, oh.Held("base:base", now)).Removed.Count > 0;
                }
                Program.Check(missed == 0 && eb.Chests.ContainsKey("chest:Chest@3,4") && r.NoneFound && es.Of("base").ZeroReads == 0 && lost && ob.Chests.Count == 0,
                    $"LOADAREA-enable-far (K5 S4). everyone 150 tiles off, the query finds nothing: 12 reads, Missed 0, the row kept, ZeroReads 0 ({r.Log}); without the enable condition it went");
                // 2A: the chest read though Disabled — the read line says so; with none disabled the line is as before
                var dr = Scene(eb, es, eh, circles, cams, T0 + 40_000, new List<BoardChest> { C(3, 4, 6) }, 1);
                var b0 = new ShareBoard(); var s0 = new BaseStockState();
                var d0 = AIBaseStock.Apply(b0, s0, "base", new List<BoardChest> { C(3, 4, 5) }, true, null, BaseOf, T0);
                Program.Check(dr.ReadN == 1 && dr.Log.StartsWith("BASESTOCK base base: read 1 chests (1 disabled), 1 rows, rev ", StringComparison.Ordinal) && dr.Log.Contains("Wood 5→6")
                    && d0.Log.StartsWith("BASESTOCK base base: read 1 chests, 1 rows, rev ", StringComparison.Ordinal) && !d0.Log.Contains("disabled"),
                    $"LOADAREA-disabled (2A). a Disabled chest read: '{dr.Log}'; none disabled: '{d0.Log}'");
            }
            // a chest inside the enable circle really gone: not counted the first 3 s, then gone in two reads (the other chest still read)
            {
                var gb = new ShareBoard(); var gs = new BaseStockState(); var gh = new LoadHold();
                var circles = new List<LoadCircle> { new LoadCircle(5, 0, 300f, 250f, 200f) }; var cams = new List<(float X, float Y)> { (5f, 0f) };
                AIBaseStock.Apply(gb, gs, "base", new List<BoardChest> { C(3, 4, 5), C(-5, 5, 2) }, true, null, BaseOf, T0);
                var left = new List<BoardChest> { C(-5, 5, 2) };
                var a1 = Scene(gb, gs, gh, circles, cams, T0 + 10_000, left); var a2 = Scene(gb, gs, gh, circles, cams, T0 + 12_000, left);
                var a3 = Scene(gb, gs, gh, circles, cams, T0 + 14_000, left); var a4 = Scene(gb, gs, gh, circles, cams, T0 + 16_000, left);
                Program.Check(a1.Missed.Count == 0 && a2.Missed.Count == 0 && a3.Missed.Count == 1 && a4.Removed.Count == 1 && a4.Removed[0] == "chest:Chest@3,4" && gb.Chests.Count == 1,
                    $"LOADAREA-enable-gone. a player 5 tiles off, a chest gone: the reads at 0 s and 2 s count nothing (not held 3 s), at 4 s missed once, at 6 s gone ({a4.Log})");
                // the last chest gone too, the player near: settled (immediate and enable), the none-found safety lets go after 3 reads
                var z = new List<BaseStockResult>();
                for (int i = 0; i < 4; i++) z.Add(Scene(gb, gs, gh, circles, cams, T0 + 18_000 + 2000 * i, new List<BoardChest>()));
                Program.Check(z[0].NoneFound && z[1].NoneFound && !z[2].NoneFound && z[2].Missed.Count == 1 && z[3].Removed.Count == 1 && gb.Chests.Count == 0,
                    $"LOADAREA-enable-empty. the player near, the last chest gone: kept 2 reads, the 3rd counts it, the 4th removes it ({z[3].Log})");
            }
        }
    }
}
