// BASEWIDENDOORCORE: 기지 넓히기 1차 X2a (plan-6 3.5 ⑤ · 3.6 · 3.7 · 3.14; Core/AIBaseWiden.cs, Core/AIBaseEdge.cs BatchesDoors) — the pure
// door rules the X0 probes do not change: the partition doors still to pick (PartDoors), the chests to open in a round (DoorLookOrder · Next:
// tried whatever came of it, a chest not remembered too, nearest first), a door spot left open (DoorWaitOk: blocked · a door there · widened ·
// cut · not read), its full looks (1 · 3 · 10 · 30 · 60 min, a look over at 30 min), the cheap check's sources against skip, and the edge
// batches with any number of door tiles (one door: the same batches as before).
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BaseWidenTests
{
    public static void RunX2a() { X2aPartDoors(); X2aLookOrder(); X2aWaitOk(); X2aWaitNext(); X2aBatches(); RunX2Door(); }

    static void X2aPartDoors()
    {
        var d = Job(Rect(5, 1, 5, 2));
        d.Parts0.Add(new WidenDoor { X = 5, Y = 0, Item = "WoodDoor" }); d.Parts0.Add(new WidenDoor { X = 5, Y = 3, Item = "IronDoor" });
        var l = AIBaseWiden.PartDoors(d, (x, y) => x == 5 && y == 3);
        Program.Check(l.Count == 1 && l[0].X == 5 && l[0].Y == 0 && l[0].Item == "WoodDoor" && l[0].State == WidenPartDoor.Pending && AIBaseWiden.PartDoors(d, (x, y) => true).Count == 0,
            "BASEWIDENDOORCORE part_doors (plan-6 3.6): the parts0 doors with no door standing now are pending items (their item kept); a door still there is none");
    }

    static void X2aLookOrder()
    {
        var chests = new List<(int x, int y)> { (8, 0), (2, 0), (-2, 0), (0, 5), (3, 3), (9, 9), (-9, -9), (1, 1) };
        var tried = new List<(int x, int y)> { (1, 1) };
        var o = AIBaseWiden.DoorLookOrder(chests, tried, 0, 0);
        Program.Check(o.Count == 6 && !o.Contains((1, 1)) && o[0] == (-2, 0) && o[1] == (2, 0) && o[2] == (3, 3) && o[3] == (0, 5) && o[4] == (8, 0) && tried.Count == 1,
            "BASEWIDENDOORCORE DoorLookOrder (plan-6 3.5 ⑤): the chests not tried this round, nearest first (a tie by x then y), at most 6 a turn; ordering alone tries nothing");
        // DoorLookNext puts each pick into tried at once — a chest whose walk failed (nothing opened) is never picked again; then none
        var t2 = new List<(int x, int y)>(); var picks = new List<(int x, int y)?>();
        for (int i = 0; i < 4; i++) picks.Add(AIBaseWiden.DoorLookNext(new[] { (4, 0), (1, 0), (2, 0) }, t2, 0, 0));
        Program.Check(picks[0] == (1, 0) && picks[1] == (2, 0) && picks[2] == (4, 0) && picks[3] == null && t2.Count == 3,
            "BASEWIDENDOORCORE DoorLookNext (꼭1): a chest picked goes into tried as it is picked, whatever comes of it (a walk failed before it was opened too) — never picked again this round; none left → null");
    }

    static WidenDoorWait Spot() => new WidenDoorWait { X = 0, Y = 9, EW = false, AX = 0, AY = 8, OX = 0, OY = 10, Item = "WoodDoor", Dig = "d1", NextUnix = U + 60 };

    static void X2aWaitOk()
    {
        // the north exit spot (0,9): inside (0,8) base, outside (0,10), across (-1,9) · (1,9) walls
        var tiles = new Dictionary<(int, int), char> { [(0, 9)] = '.', [(0, 8)] = '.', [(0, 10)] = '.', [(-1, 9)] = '#', [(1, 9)] = 'B' };
        Func<int, int, char> Code(params ((int, int) t, char c)[] ch) { var m = new Dictionary<(int, int), char>(tiles); foreach (var (t, c) in ch) m[t] = c; return (x, y) => m.TryGetValue((x, y), out var c) ? c : '\0'; }
        Func<(int x, int y), bool> inBase = t => t.y <= 8;
        var w = Spot();
        Program.Check(AIBaseWiden.DoorWaitOk(w, Code(), inBase) == AIBaseWiden.WaitSpot.Ok && AIBaseWiden.DoorWaitOk(w, Code(((1, 9), 'D')), inBase) == AIBaseWiden.WaitSpot.Ok,
            "BASEWIDENDOORCORE DoorWaitOk (plan-6 3.7 하4): inside an open base tile, outside an open tile out of the base, across walls (a door across too) — still one door's place");
        Program.Check(AIBaseWiden.DoorWaitOk(w, Code(((0, 9), '#')), inBase) == AIBaseWiden.WaitSpot.Blocked && AIBaseWiden.DoorWaitOk(w, Code(((0, 9), 'O')), inBase) == AIBaseWiden.WaitSpot.Blocked,
            "BASEWIDENDOORCORE DoorWaitOk: a wall or an object on the spot → Blocked (the host closed it: dropped, a log only)");
        Program.Check(AIBaseWiden.DoorWaitOk(w, Code(((0, 9), 'D')), inBase) == AIBaseWiden.WaitSpot.DoorThere, "BASEWIDENDOORCORE DoorWaitOk: a door on the spot → DoorThere (someone hung one: dropped, a log only)");
        Program.Check(AIBaseWiden.DoorWaitOk(w, Code(((1, 9), '.')), inBase) == AIBaseWiden.WaitSpot.Widened, "BASEWIDENDOORCORE DoorWaitOk: a tile across the axis opened → Widened (the hole grew: told once '직접 막아 줘')");
        Program.Check(AIBaseWiden.DoorWaitOk(w, Code(((0, 10), '#')), inBase) == AIBaseWiden.WaitSpot.Cut && AIBaseWiden.DoorWaitOk(w, Code(((0, 8), '#')), inBase) == AIBaseWiden.WaitSpot.Cut
                      && AIBaseWiden.DoorWaitOk(w, Code(), t => true) == AIBaseWiden.WaitSpot.Cut,
            "BASEWIDENDOORCORE DoorWaitOk: the outside or the inside closed, or the outside now inside the base → Cut (no exit any more: a log only)");
        Program.Check(AIBaseWiden.DoorWaitOk(w, Code(((0, 10), '?')), inBase) == AIBaseWiden.WaitSpot.Unknown && AIBaseWiden.DoorWaitOk(w, (x, y) => '\0', inBase) == AIBaseWiden.WaitSpot.Unknown,
            "BASEWIDENDOORCORE DoorWaitOk: a tile not read (not loaded, out of the window) → Unknown (kept, looked at again)");
    }

    static void X2aWaitNext()
    {
        var w = Spot();
        bool due0 = AIBaseWiden.DoorWaitDue(w, U + 59), due1 = AIBaseWiden.DoorWaitDue(w, U + 60);
        var gaps = new List<long>(); long now = U + 60;
        for (int i = 0; i < 6; i++) { AIBaseWiden.DoorWaitLook(w, now); long nx = AIBaseWiden.DoorWaitNext(w, now); gaps.Add(nx - now); now = nx; }
        Program.Check(!due0 && due1 && gaps.SequenceEqual(new long[] { 180, 600, 1800, 3600, 3600, 3600 }) && w.Step == 6 && w.LookStart == 0,
            "BASEWIDENDOORCORE DoorWaitNext (plan-6 3.7): the first full look 1 min after it was left open, then after each look that hung no door 3 · 10 · 30 · 60 min and every 60 min after");
        var v = Spot(); AIBaseWiden.DoorWaitLook(v, U);
        Program.Check(!AIBaseWiden.DoorWaitLookOver(v, U + 1799) && AIBaseWiden.DoorWaitLookOver(v, U + 1800) && !AIBaseWiden.DoorWaitLookOver(Spot(), U + 99999),
            "BASEWIDENDOORCORE a full look running 30 min is over (it ends as a look that hung no door); none running → not");
        // the cheap check: the sources not in skip only; a short turn that hung nothing puts its source in skip until the next full look
        var c = Spot();
        var src = new[] { AIBaseWiden.SourceBag("Gemini"), AIBaseWiden.SourceChest(3, 4), AIBaseWiden.SourceCraft };
        var f0 = AIBaseWiden.DoorWaitFresh(c, src);
        AIBaseWiden.DoorWaitSkip(c, AIBaseWiden.SourceChest(3, 4)); AIBaseWiden.DoorWaitSkip(c, AIBaseWiden.SourceCraft);
        var f1 = AIBaseWiden.DoorWaitFresh(c, src);
        AIBaseWiden.DoorWaitSkip(c, AIBaseWiden.SourceBag("Gemini"));
        var f2 = AIBaseWiden.DoorWaitFresh(c, src); var f3 = AIBaseWiden.DoorWaitFresh(c, src.Concat(new[] { AIBaseWiden.SourceChest(7, 7) }));
        AIBaseWiden.DoorWaitLook(c, U + 600); var f4 = AIBaseWiden.DoorWaitFresh(c, src);
        Program.Check(f0.Count == 3 && f1.SequenceEqual(new[] { "bag:Gemini" }) && f2.Count == 0 && f3.SequenceEqual(new[] { "chest:7,7" }) && f4.Count == 3 && c.Tried.Count == 0 && c.LookStart == U + 600,
            "BASEWIDENDOORCORE cheap check (review-plan6 꼭2): only sources not in skip start a short turn; a turn that hung nothing (a share-held chest, a walk failed, a craft refused) puts its source in skip — the same source not again before the next full look, a new one (a chest first seen) is; the full look empties skip and tried");
    }

    static string Show(List<EdgeBatch> bs) => string.Join(" | ", bs.Select(b => $"g{b.gap}:{string.Join(",", b.tiles)} st{string.Join(",", b.stands)} c{(b.closesGap ? 1 : 0)}{(b.closesToDoor ? 1 : 0)} {b.closeTile} s{string.Join(",", b.doorSides)}"));

    static void X2aBatches()
    {
        var rows4 = new[] { "###########", "#.........#", "#....S....#", "#.........#", "#.........#", "?.........?", "???????????" };
        var g = EdgeTests.Grid(rows4);
        var wide = EdgeTests.Opts(g).Find(o => o.MaxGap() >= 8);
        if (wide == null) { Program.Check(false, "BASEWIDENDOORCORE batches: the wide gap scene"); return; }
        var door = AIBaseEdgeCore.DoorTileOf(g, wide.gaps[0]);
        string one = Show(AIBaseEdgeCore.Batches(g, wide, door)), oneMany = Show(AIBaseEdgeCore.BatchesDoors(g, wide, new[] { door }));
        string none = Show(AIBaseEdgeCore.Batches(g, wide, null)), noneMany = Show(AIBaseEdgeCore.BatchesDoors(g, wide, new (int, int)[0]));
        Program.Check(one == oneMany && none == noneMany && one != none, $"BASEWIDENDOORCORE batches (plan-6 3.14): one door tile through the many-door form gives the same batches as before; none the same as none ({one})");
        var gap = wide.gaps[0].tiles;
        var second = gap.First(t => Math.Abs(t.x - door.x) + Math.Abs(t.y - door.y) >= 3);
        var two = AIBaseEdgeCore.BatchesDoors(g, wide, new[] { door, second });
        Program.Check(!two.Exists(b => b.tiles.Contains(door) || b.tiles.Contains(second)) && !two.Exists(b => b.gap == 0 && b.closesGap) && two.Sum(b => b.tiles.Count(t => gap.Contains(t))) == gap.Count - 2,
            $"BASEWIDENDOORCORE batches with two door tiles on one gap: both left open, every other gap tile in a batch, no batch closes that gap ({Show(two)})");
    }
}
