using System;
using System.Collections.Generic;

// 기지범위LLM S4 C1 (design-s4.md 4장, 검수 M3, 2026-11-15): the pure rules of Core/AILoadArea.cs (taken byte for byte from the
// basestock commit 5c303038) as the base area's load wait uses them — TileIn, TilesOutside, RectIn, RectInOne, DiskIn, LoadHold.
// Not basestock's LoadAreaTests.cs (it needs AIBaseStock, which this branch has not): a file and a group of their own names, so the
// two branches meet with no conflict.
public static class BaseAreaLoadTests
{
    public static void Run() { Circles(); Rects(); Windows(); Disk(); Hold(); }

    // the radii the members carry (keep 300, start 250, immediate 200: W\2026-11-14-기지자원동기화\live-k5-plan.md:134)
    static LoadCircle At(int x, int y) => new LoadCircle(x, y, 300f, 250f, 200f);

    static void Circles()
    {
        var c = new List<LoadCircle> { new LoadCircle(0, 0, 30f, 20f, 10f) };
        Program.Check(AILoadArea.TileIn(c, 10, 0, LoadRing.Immediate) && AILoadArea.TileIn(c, 6, 8, LoadRing.Immediate) && !AILoadArea.TileIn(c, 7, 8, LoadRing.Immediate)
                      && AILoadArea.TileIn(c, 20, 0) && !AILoadArea.TileIn(c, 21, 0) && AILoadArea.TileIn(c, 21, 0, LoadRing.Keep) && !AILoadArea.TileIn(c, 31, 0, LoadRing.Keep),
            "BASEAREALOAD circles: distance² ≤ r², the edge in ((10,0), (6,8) in Immediate 10; (7,8) out); Start (default) and Keep rings are their own radii");
        Program.Check(!AILoadArea.TileIn(null, 0, 0) && !AILoadArea.TileIn(new List<LoadCircle>(), 0, 0, LoadRing.Immediate)
                      && !AILoadArea.Contains(new LoadCircle(0, 0, -1f, -1f, -1f), LoadRing.Immediate, 0, 0)
                      && AILoadArea.Radius(c[0], LoadRing.Keep) == 30f && AILoadArea.Radius(c[0], LoadRing.Start) == 20f && AILoadArea.Radius(c[0], LoadRing.Immediate) == 10f,
            "BASEAREALOAD circles: no circle (null, empty) holds nothing; a negative radius holds not even its own tile; Radius picks the ring");
    }

    static void Rects()
    {
        // two immediate circles of 4 side by side: a strip in their union, in neither alone
        var two = new List<LoadCircle> { new LoadCircle(0, 0, 30f, 10f, 4f), new LoadCircle(6, 0, 30f, 10f, 4f) };
        Program.Check(AILoadArea.RectIn(two, -2, -1, 8, 1, LoadRing.Immediate) && !AILoadArea.RectInOne(two, -2, -1, 8, 1, LoadRing.Immediate)
                      && AILoadArea.RectInOne(two, -2, -2, 2, 2, LoadRing.Immediate) && AILoadArea.TilesOutside(two, -2, -1, 8, 1, LoadRing.Immediate) == 0,
            "BASEAREALOAD rects: a strip in the union of two circles (each tile in one) is in (RectIn) though no one circle holds it (RectInOne)");
        int o = AILoadArea.TilesOutside(two, -2, -1, 12, 1, LoadRing.Immediate);
        Program.Check(o == 8 && AILoadArea.TilesOutside(two, 12, 1, -2, -1, LoadRing.Immediate) == 8 && !AILoadArea.RectIn(two, -2, -1, 12, 1, LoadRing.Immediate)
                      && AILoadArea.TilesOutside(null, 0, 0, 2, 1) == 6 && !AILoadArea.RectInOne(null, 0, 0, 0, 0),
            $"BASEAREALOAD rects: the tiles outside counted (x 10 at y ±1, x 11 and 12 all: {o} = 8), the rectangle upside down the same; no circle: all out");
    }

    // the base area's windows (4장): r=64 / 96 / 128 round the base, Immediate ring; the corners of r=96 are ~136 from the base,
    // of r=128 ~181 (inside 200: someone near the base holds the window)
    static void Windows()
    {
        bool In(IList<LoadCircle> cs, int bx, int by, int r) => AILoadArea.RectInOne(cs, bx - r, by - r, bx + r, by + r, LoadRing.Immediate) || AILoadArea.RectIn(cs, bx - r, by - r, bx + r, by + r, LoadRing.Immediate);
        var atBase = new List<LoadCircle> { At(-80, 33) };
        Program.Check(In(atBase, -80, 33, 64) && In(atBase, -80, 33, 96) && In(atBase, -80, 33, 128),
            "BASEAREALOAD windows: someone on the base tile holds the r=64, 96 and 128 windows in the Immediate circle (corners ~91, ~136, ~181 < 200)");
        var near = new List<LoadCircle> { At(-80 + 100, 33) };
        Program.Check(In(near, -80, 33, 64) && !In(near, -80, 33, 96) && !In(near, -80, 33, 128),
            "BASEAREALOAD windows: 100 tiles off the base: r=64 held, r=96 and 128 not (their far corners past 200)");
        var away = new List<LoadCircle> { At(-80 + 300, 33) };
        var both = new List<LoadCircle> { At(-80 + 300, 33), At(-80 - 40, 33) };
        Program.Check(!In(away, -80, 33, 64) && In(both, -80, 33, 96) && !In(new List<LoadCircle>(), -80, 33, 64),
            "BASEAREALOAD windows: 300 tiles off: not held; a member near the base holds it though the host is away (L7′); no circle: not held");
        // the union: two members either side of a base, neither alone holding r=128, together they do
        var pair = new List<LoadCircle> { At(-80 - 70, 33), At(-80 + 70, 33) };
        Program.Check(!AILoadArea.RectInOne(pair, -208, -95, 48, 161, LoadRing.Immediate) && AILoadArea.RectIn(pair, -208, -95, 48, 161, LoadRing.Immediate),
            "BASEAREALOAD windows: two members 70 tiles either side hold the r=128 window together (RectIn) and neither alone (RectInOne) — the cheap test first, the union when it fails");
    }

    static void Disk()
    {
        var p = new List<LoadCircle> { new LoadCircle(0, 0, 300f, 250f, 200f) };
        Program.Check(AILoadArea.DiskIn(p, 230, 0, 20f) && !AILoadArea.DiskIn(p, 231, 0, 20f) && AILoadArea.DiskIn(p, 180, 0, 20f, LoadRing.Immediate) && !AILoadArea.DiskIn(p, 181, 0, 20f, LoadRing.Immediate)
                      && AILoadArea.DiskIn(new List<LoadCircle> { new LoadCircle(0, 0, 30f, 10f, 4f) }, 10, 0, 20f) && !AILoadArea.DiskIn(null, 0, 0, 20f),
            "BASEAREALOAD disk: a base of radius 20 at 230 of a start circle of 250 is in (230 + 20 ≤ 250), at 231 not; Immediate the same at 180 / 181; a circle smaller than the base: the base tile in it");
    }

    static void Hold()
    {
        var h = new LoadHold();
        const long T = 5_000_000;
        bool a = h.Note("k", true, T), b = h.Note("k", true, T + 1000), c = h.Note("k", true, T + 2999), d = h.Note("k", true, T + 3000);
        Program.Check(!a && !b && !c && d && h.Held("k", T + 3000) && h.Held("k", T + 6000) && !h.Held("k", T + 6001) && h.Since("k") == T,
            "BASEAREALOAD hold: held after 3 s inside without a break (2.999 s not); Held stays while the last look is within 3 s (GapMs), not after");
        h.Note("k", false, T + 4000);
        bool out1 = h.Held("k", T + 4000), back = h.Note("k", true, T + 5000);
        Program.Check(!out1 && !back && h.Since("k") == T + 5000 && !h.Note("k", true, T + 7999) && h.Note("k", true, T + 8000),
            "BASEAREALOAD hold: one look outside starts it again (the next 3 s counted from the first look inside)");
        var g = new LoadHold();
        g.Note("w", true, T); g.Note("w", true, T + 2000);
        bool gap = g.Note("w", true, T + 5001);
        Program.Check(!gap && g.Since("w") == T + 5001 && g.Note("w", true, T + 8001),
            "BASEAREALOAD hold: looks further apart than 3 s start it again (continuity not known in between)");
        var bk = new LoadHold();
        bk.Note("w", true, T); bk.Note("w", true, T + 3000);
        bool back2 = bk.Note("w", true, T + 1000);
        Program.Check(!back2 && bk.Since("w") == T + 1000 && !bk.Held("w", T + 500),
            "BASEAREALOAD hold: a clock going back starts it again; Held at a time before the last look is false");
        var n = new LoadHold();
        n.Note("a", true, T); n.Note("b", true, T);
        n.Note("a", true, T + 3000);
        Program.Check(!n.Note(null, true, T) && !n.Note("", true, T) && !n.Held(null, T) && n.Since("none") == -1 && n.Held("a", T + 3000) && !n.Held("b", T + 3000 + 3001),
            "BASEAREALOAD hold: no key holds nothing; keys are apart (a held, b not looked at for over 3 s)");
        n.Clear();
        Program.Check(!n.Held("a", T + 3000) && n.Since("a") == -1, "BASEAREALOAD hold: Clear forgets every key");
        var big = new LoadHold();
        for (int i = 0; i < 4096; i++) big.Note("x" + i, true, T);
        big.Note("keep", true, T);
        bool kept = big.Note("keep", true, T + 3000);
        Program.Check(kept && big.Since("x0") == -1 && big.Since("keep") == T,
            "BASEAREALOAD hold: past 4096 keys the table is emptied but the key looked at now (so the base area keeps its own LoadHold, 4장)");
        // the key holds the base's x · y and r (검수 M2): a moved base, or the wider window, is another key
        string k64 = AIBaseAreaFlow.LoadKey("basearea", "base", -80, 33, 64);
        Program.Check(k64 == "basearea:base:-80,33:r64" && AIBaseAreaFlow.LoadKey("basearea", "base", -80, 33, 96) != k64 && AIBaseAreaFlow.LoadKey("basearea", "base", 10, 33, 64) != k64,
            $"BASEAREALOAD key: {k64}; r=96 and a moved base are other keys (a hold does not carry over)");
    }
}
