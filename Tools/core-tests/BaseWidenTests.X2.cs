// BASEWIDENSEAL · BASEWIDENDOORCORE (X2): 기지 넓히기 1차 X2 나머지 (plan-6 3.3 · 3.4 · 3.5 · 3.7 · 3.9; Core/AIBaseWidenSeal.cs) with the X0
// branches (x0-result.md, HEAD 2026-11-19): the tiles to close (3.3 table ①~⑧ on exact tiles, the original way in left, water a wall tile,
// a natural object broken first — Q5, floor · lava pulled, the 170 cap, the count again the same, an old job's put_back tile), the fail count
// (every failure, not a mob / blocks short; three → a pull, at a pull tile → left open), the gaps and batches, the exits lost (fell · side ·
// inside · shared · a dead end · judged once with doors_judged), ExitSpotOk (the inside and outside meet only through the spot), the door
// sources ①~⑦, the cheap check's sources, the door to make, the craft materials (the bench chests used as they stand — X0-9ⓑ; the host's
// share held → into the bag first), the chest spot, what T1 keeps.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BaseWidenTests
{
    public static void RunX2Seal() { X2SealTable(); X2SealKinds(); X2SealPulls(); X2SealFails(); X2SealCap(); X2SealOrder(); X2WallAccess(); }
    public static void RunX2Door() { X2Lost(); X2LostShared(); X2Judge(); X2Sources(); X2WaitSources(); X2Craft(); X2ChestSpot(); X2Keep(); }

    // a live map: chars → cells ('#' wall · '.' ground · '=' floor · '~' water · '^' lava · 'D' door · 't' tilled · 'm' a mushroom · 'c' a chest · 'i' items · '?' not read)
    sealed class LiveMap
    {
        public readonly Dictionary<(int, int), char> M = new Dictionary<(int, int), char>();
        public char Def = '#';
        public void Set(int x, int y, char c) => M[(x, y)] = c;
        public void Fill(IEnumerable<(int x, int y)> ts, char c) { foreach (var t in ts) M[t] = c; }
        public SealCell Cell(int x, int y)
        {
            char c = M.TryGetValue((x, y), out var v) ? v : Def;
            switch (c)
            {
                case 't': return SealCell.Of('.', tilled: true);
                case 'm': return SealCell.Of('O', "natural");
                case 'c': return SealCell.Of('O', "person");
                case 'i': return SealCell.Of('.', items: true);
                case '?': return SealCell.Of('?');
                default: return SealCell.Of(c);
            }
        }
        public bool Open(int x, int y) => AIBaseAreaMap.IsOpen(Cell(x, y).Code);
    }

    // the base room B0 x -3..2, y -2..2 and its job made on a map where T is walls (area · base0 · rim0 · exits0 · parts0)
    static BasePlanDig MadeJob(IEnumerable<(int x, int y)> t, Action<AreaInput> before, out HashSet<(int x, int y)> b0)
    {
        var a = AreaInput.Blank("w", 0, 0, 14);
        foreach (var p in Rect(-3, -2, 2, 2)) a.Set(p.x, p.y, '.');
        before?.Invoke(a);
        var d = Job(t);
        b0 = new HashSet<(int x, int y)>(); foreach (var p in Rect(-3, -2, 2, 2)) b0.Add(p);
        foreach (var o in a.objects) if (o.kind == "door") { }
        AIBaseWiden.Snapshot(d, a, b0);
        d.Dug.AddRange(d.Todo); d.Todo.Clear(); d.Phase = AIBaseWiden.PhSeal; d.State = BasePlanDig.Paused;
        return d;
    }
    static LiveMap Room() { var m = new LiveMap(); m.Fill(Rect(-3, -2, 2, 2), '.'); return m; }

    static void X2WallAccess()
    {
        var widened = Rect(3, -1, 4, 1).ToList();
        var job = MadeJob(widened, a => a.Set(5, 0, '.'), out var baseRoom);
        var inside = new HashSet<(int, int)>(baseRoom);
        inside.UnionWith(widened);
        var live = Room();
        live.Fill(widened, '.');
        live.Set(4, 0, 'c'); live.Set(5, 0, '.');
        var layout = new BasePlanRecord();
        layout.Slots.Add(new BasePlanSlot { X = 4, Y = 0, State = BasePlanSlot.Placed });
        var slotSides = new HashSet<(int, int)> { (3, 0), (4, -1), (4, 1) };
        var access = new BaseWallAccess(layout, (x, y) => inside.Contains((x, y)),
            (x, y) => live.Cell(x, y).Code == '.', (_, __) => true, (_, __) => false);
        var outsideOnly = new BaseWallAccess(layout, (x, y) => inside.Contains((x, y)),
            (x, y) => live.Cell(x, y).Code == '.' && !slotSides.Contains((x, y)), (_, __) => true, (_, __) => false);
        SealCell Cell(BaseWallAccess check, int x, int y)
        {
            var cell = live.Cell(x, y);
            cell.KeepOpen = check.Blocks(x, y);
            return cell;
        }
        var held = AIBaseWiden.SealTiles(job, inside, null, (x, y) => Cell(outsideOnly, x, y));
        AIBaseWiden.SealNote(job, held);
        Program.Check(held.R.Contains((5, 0)) && held.LeftOpen.Contains(((5, 0), AIBaseWiden.KeepOpenWhy)) && !held.Targets().Contains((5, 0)),
            "BASEWIDENSEAL the opening stays open when it is the only live slot approach");
        var seal = AIBaseWiden.SealTiles(job, inside, null, (x, y) => Cell(access, x, y));
        AIBaseWiden.SealNote(job, seal);
        Program.Check(seal.Targets().Contains((5, 0)) && !job.LeftOpen.Exists(t => t.X == 5 && t.Y == 0) && access.Blocks(4, 0),
            "BASEWIDENSEAL a live reachable inside stand releases the outside rim for sealing; the slot footprint remains reserved");
        live.Set(5, 0, '#');
        var done = AIBaseWiden.SealTiles(job, inside, null, (x, y) => Cell(access, x, y));
        Program.Check(done.Done && done.LeftOpen.Count == 0 && Reach(live, (3, 0), (0, 0)),
            "BASEWIDENSEAL the outside wall finishes the seal with access from the base still open");

        var corridor = new HashSet<(int, int)>(Rect(0, 0, 4, 0));
        BaseWallAccess Corridor() => new BaseWallAccess(new BasePlanRecord(), (x, y) => corridor.Contains((x, y)),
            (x, y) => corridor.Contains((x, y)), (_, __) => true, (_, __) => false);
        var narrow = Corridor();
        Program.Check(narrow.Blocks(2, 0) && !narrow.Blocks(4, 0), "BASEWIDENSEAL unmarked interior corridor protected, its dead end can be filled");
        corridor.UnionWith(Rect(1, 1, 3, 1));
        var bypass = Corridor();
        Program.Check(!bypass.Blocks(2, 0) && bypass.Blocks(2, 0, 1, 2),
            "BASEWIDENSEAL a live route around a blocking tile permits it but a wider blocking footprint cannot close both paths");
    }

    static bool Reach(LiveMap m, (int x, int y) from, (int x, int y) to, HashSet<(int x, int y)> notThrough = null)
    {
        var seen = new HashSet<(int x, int y)> { from }; var q = new Queue<(int x, int y)>(); q.Enqueue(from);
        while (q.Count > 0)
        {
            var c = q.Dequeue(); if (c == to) return true;
            foreach (var n in new[] { (c.x + 1, c.y), (c.x - 1, c.y), (c.x, c.y + 1), (c.x, c.y - 1) })
                if (Math.Abs(n.Item1) < 20 && Math.Abs(n.Item2) < 20 && (m.Open(n.Item1, n.Item2) || m.Cell(n.Item1, n.Item2).Code == 'D') && (notThrough == null || !notThrough.Contains(n)) && seen.Add(n)) q.Enqueue(n);
        }
        return false;
    }

    static void X2SealTable()
    {
        // T x 3..5, y -1..1 east of the room; when made: the corridor (3,2) out of the room (the way in ⑥), an open tile (5,2) beside T only (⑤),
        // a seen cave x 6..7, y -1..1 (①); dug: all but (4,-1) (③); after: (6,0) a mushroom, (6,1) water, (5,-2) floor (⑧), (4,-2) open behind (4,-1)
        var T = Rect(3, -1, 5, 1).ToList();
        var d = MadeJob(T, a => { a.Set(3, 2, '.'); a.Set(5, 2, '.'); foreach (var p in Rect(6, -1, 7, 1)) a.Set(p.x, p.y, '.'); a.Set(5, -2, '='); a.Set(4, -2, '.'); }, out var b0);
        var m = Room(); m.Fill(T, '.'); m.Set(4, -1, '#'); m.Set(3, 2, '.'); m.Set(5, 2, '.'); m.Fill(Rect(6, -1, 7, 1), '.'); m.Set(6, 0, 'm'); m.Set(6, 1, '~'); m.Set(5, -2, '='); m.Set(4, -2, '.');
        var p = AIBaseWiden.SealTiles(d, b0, null, m.Cell);
        Program.Check(p.R.SequenceEqual(new[] { (5, -2), (6, -1), (6, 0), (6, 1), (5, 2) }) && p.Walls.SequenceEqual(new[] { (6, -1), (6, 0), (6, 1), (5, 2) }) && p.Breaks.SequenceEqual(new[] { (6, 0) })
                      && p.Pulls.SequenceEqual(new[] { (5, -1, 5, -2) }) && p.LeftOpen.Count == 0 && !p.U.Contains((4, -1)) && p.U.Count == 8,
            $"BASEWIDENSEAL 3.3 table: ① the seen cave beside T walled, ⑤ an open tile beside T only walled, ⑥ the corridor out of the room (rim0, beside an open B0 tile) left, ③ a T tile not dug no edge (the open (4,-2) behind it not closed), ⑧ floor beside T → a wall one tile in at (5,-1), water (6,1) a wall tile (X0-4ⓙ, HEAD), a mushroom (6,0) broken and walled (Q5) — R {string.Join(" ", p.R)}");
        var again = AIBaseWiden.SealTiles(d, b0, null, m.Cell);
        Program.Check(again.R.SequenceEqual(p.R) && again.Walls.SequenceEqual(p.Walls) && again.Pulls.SequenceEqual(p.Pulls), "BASEWIDENSEAL counted again from the saved fields and the live tiles (no cache): the same tiles");
        // ② a cave opened while digging (not seen when made) is closed along J's line the same; then walled → nothing left, no 4-way way from the cave to the room
        foreach (var t in p.Targets()) m.Set(t.x, t.y, '#');
        var after = AIBaseWiden.SealTiles(d, b0, null, m.Cell);
        Program.Check(after.Done && !Reach(m, (7, 0), (0, 0)) && Reach(m, (3, 2), (0, 0)), "BASEWIDENSEAL walled → nothing left to close; the cave has no 4-way way into the room (the way in ⑥ still open)");
        // an old job (no snapshot): area = dug ∪ todo ∪ skip ∪ put_back — a put_back tile left open beside the cave is U, its outside closed
        var old = Job(new (int, int)[0]); old.Dug.AddRange(AIBasePlanRules.ToRuns(T)); old.PutBack.Add(new BasePlanPutBack { X = 6, Y = 0 }); old.Phase = AIBaseWiden.PhSeal;
        var m2 = Room(); m2.Fill(T, '.'); m2.Fill(Rect(6, -1, 7, 1), '.');
        var po = AIBaseWiden.SealTiles(old, b0, null, m2.Cell);
        Program.Check(po.U.Contains((6, 0)) && po.Walls.Contains((7, 0)) && po.Walls.Contains((6, 1)) && !po.Walls.Contains((6, 0)),
            "BASEWIDENSEAL an old job (no rim0): the put_back tile (6,0) still open is in U, its outside (7,0) closed; a tile beside an open B0 tile is the way in");
        // ④ a T tile opened by someone else is the base's: its outside closed the same (U is what is open of T)
        var m3 = Room(); m3.Fill(T, '.'); m3.Set(6, 1, '.');
        var p3 = AIBaseWiden.SealTiles(d, b0, null, m3.Cell);
        Program.Check(p3.Walls.SequenceEqual(new[] { (6, 1) }) && p3.U.Count == 9, "BASEWIDENSEAL ④ a T tile open (whoever opened it) is in U: its outside closed");
    }

    static void X2SealKinds()
    {
        var k = new[] { SealCell.Of('.'), SealCell.Of('.', items: true), SealCell.Of('~'), SealCell.Of('O', "natural"), SealCell.Of('='), SealCell.Of('.', tilled: true), SealCell.Of('O', "person"), SealCell.Of('O', "fixed"), SealCell.Of('^'), SealCell.Of('N'), SealCell.Of('?'), SealCell.Of('\0'), SealCell.Of('O') }
            .Select(AIBaseWiden.SealKind).ToArray();
        var want = new[] { SealKindOf.Wall, SealKindOf.Wall, SealKindOf.Wall, SealKindOf.Break, SealKindOf.Pull, SealKindOf.Pull, SealKindOf.Pull, SealKindOf.Pull, SealKindOf.Pull, SealKindOf.Pull, SealKindOf.Unknown, SealKindOf.Unknown, SealKindOf.Pull };
        Program.Check(k.SequenceEqual(want), $"BASEWIDENSEAL SealKind (X0 갈래): bare ground · items on it · water → a wall (X0-4ⓕ ⓙ, HEAD: water an ordinary tile); a natural object → broken first (X0-4ⓘ the mod refuses a wall over it, Q5); floor · tilled · a person's object · the core / statue · lava / pit · a spawn pad → a pull; not read → waits ({string.Join(",", k)})");
        // lava beside T: pulled; a tile not read: waits (not closed, not left open)
        var T = Rect(3, 0, 3, 0).ToList();
        var d = MadeJob(T, null, out var b0);
        var m = Room(); m.Set(3, 0, '.'); m.Set(4, 0, '^'); m.Set(3, 1, '?');
        var p = AIBaseWiden.SealTiles(d, b0, null, m.Cell);
        Program.Check(p.Pulls.SequenceEqual(new[] { (3, 0, 4, 0) }) && p.Unknown.SequenceEqual(new[] { (3, 1) }) && !p.Done && p.Walls.Count == 0, "BASEWIDENSEAL lava beside T → a wall one tile in; a tile not read waits (the seal is not done)");
    }

    static void X2SealPulls()
    {
        // an exit door e (0,3) north of the room fell: e is in U; floor beside e → a pull would wall e → left open (e never gets a wall)
        var T = Rect(1, 3, 1, 3).ToList();
        var d = MadeJob(T, a => { a.Set(0, 3, 'D'); var o = new AreaObject { id = "WoodDoor", kind = "door" }; o.tiles.Add((0, 3)); a.objects.Add(o); a.Set(0, 4, '.'); a.Set(0, 5, '.'); }, out var b0);
        Program.Check(d.Exits0.Count == 1 && d.Exits0[0].OY == 4, "BASEWIDENSEAL scene: the north exit (0,3) → (0,4) in exits0");
        var m = Room(); m.Set(0, 3, '.'); m.Set(1, 3, '.'); m.Set(0, 4, '.'); m.Set(0, 5, '.'); m.Set(-1, 3, '=');
        var p = AIBaseWiden.SealTiles(d, b0, null, m.Cell);
        Program.Check(p.LeftOpen.Exists(l => l.n == (-1, 3)) && !p.Pulls.Exists(x => (x.ux, x.uy) == (0, 3)) && !p.Walls.Contains((0, 3)) && p.U.Contains((0, 3)),
            "BASEWIDENSEAL a pull whose inside tile is an exit tile (u ∈ E) → left open (the exit tile never walled)");
        // the job's door spot: on floor beside a torch — never in R, pulls or left_open (꼭1); its inside tile a can take no pull
        d.LostDoors.Add(new WidenLostDoor { EX = 0, EY = 3, Kind = WidenLostDoor.Fell, HasSpot = true, SX = 0, SY = 4, AX = 0, AY = 3, OX = 0, OY = 5 });
        m.Set(0, 4, '=');
        var p2 = AIBaseWiden.SealTiles(d, b0, null, m.Cell);
        Program.Check(!p2.R.Contains((0, 4)) && !p2.Pulls.Exists(x => (x.nx, x.ny) == (0, 4)) && !p2.LeftOpen.Exists(l => l.n == (0, 4)),
            "BASEWIDENSEAL 꼭1: the job's door spot on a floor tile is not in R, no pull and no left_open for it (the door step deals with it)");
        // a pull for a tile whose inside is the spot's inside tile a → left open; the record's door_wait spot left out of R
        var T2 = Rect(3, -1, 3, 1).ToList();
        var d2 = MadeJob(T2, null, out var b2);
        var m2 = Room(); m2.Fill(T2, '.'); m2.Set(4, 0, 'c'); m2.Set(4, 1, '.');
        d2.LostDoors.Add(new WidenLostDoor { EX = 9, EY = 9, HasSpot = true, SX = 3, SY = 2, AX = 3, AY = 1, OX = 3, OY = 3, State = WidenLostDoor.Open });
        var p4 = AIBaseWiden.SealTiles(d2, b2, new[] { (4, 1) }, m2.Cell);
        Program.Check(p4.Pulls.SequenceEqual(new[] { (3, 0, 4, 0) }) && !p4.R.Contains((4, 1)) && !p4.R.Contains((3, 2)),
            "BASEWIDENSEAL a chest beside T → a wall at (3,0) for it; the record's door_wait spot (4,1) and the job's spot (3,2) left out of R");
        m2.Set(4, 1, 'c');
        var p5 = AIBaseWiden.SealTiles(d2, b2, null, m2.Cell);
        Program.Check(p5.LeftOpen.Exists(l => l.n == (4, 1)) && p5.Pulls.Exists(x => (x.ux, x.uy) == (3, 0)), "BASEWIDENSEAL a pull whose inside tile is a door spot's inside tile (3,1) → left open");
        // SealNote: a new left_open written once (told once), the same count again says nothing
        var said1 = AIBaseWiden.SealNote(d2, p5); var said2 = AIBaseWiden.SealNote(d2, p5);
        Program.Check(said1.Count == 1 && said2.Count == 0 && d2.LeftOpen.Count == 1 && d2.LeftOpen[0].Why == "놓은 물건" && AIBaseWiden.SealTiles(d2, b2, null, m2.Cell).R.TrueForAll(t => t != (4, 1)),
            "BASEWIDENSEAL SealNote: a tile left open written once with why (told once) and out of R after");
    }

    static void X2SealFails()
    {
        var T = Rect(3, 0, 3, 0).ToList();
        var d = MadeJob(T, null, out var b0);
        var m = Room(); m.Set(3, 0, '.'); m.Set(4, 0, '.');
        int mob = AIBaseWiden.SealFailed(d, (4, 0), SealMiss.Mob), blk = AIBaseWiden.SealFailed(d, (4, 0), SealMiss.NoBlocks), dng = AIBaseWiden.SealFailed(d, (4, 0), SealMiss.Danger);
        int a = AIBaseWiden.SealFailed(d, (4, 0), SealMiss.ModRefused), b = AIBaseWiden.SealFailed(d, (4, 0), SealMiss.GameRefused);
        bool still = AIBaseWiden.SealTiles(d, b0, null, m.Cell).Walls.Contains((4, 0));
        int c = AIBaseWiden.SealFailed(d, (4, 0), SealMiss.NoStand);
        var p = AIBaseWiden.SealTiles(d, b0, null, m.Cell);
        Program.Check(mob == 0 && blk == 0 && dng == 0 && a == 1 && b == 2 && still && c == 3 && !p.Walls.Contains((4, 0)) && p.Pulls.SequenceEqual(new[] { (3, 0, 4, 0) }),
            "BASEWIDENSEAL 꼭2 fail count: a mob in the way, blocks short, danger not counted; the mod refused, the game did not take it, no stand each count; three → the tile is a pull (the wall one tile in)");
        AIBaseWiden.SealFailed(d, (3, 0), SealMiss.PickFailed); AIBaseWiden.SealFailed(d, (3, 0), SealMiss.GameRefused); AIBaseWiden.SealFailed(d, (3, 0), SealMiss.ModRefused);
        var p2 = AIBaseWiden.SealTiles(d, b0, null, m.Cell);
        Program.Check(p2.LeftOpen.Exists(l => l.n == (4, 0) && l.why == "세 번 막지 못함") && p2.Pulls.Count == 0, "BASEWIDENSEAL three failures at the pull tile u (a pickup failed counts too) → its reason tile left open: the seal always ends");
    }

    static void X2SealCap()
    {
        // a long dug row with open ground on both sides: more than 170 walls → the cap, the rest at the next count
        var T = Rect(3, 0, 200, 0).ToList();
        var d = Job(new (int, int)[0]); d.Dug.AddRange(AIBasePlanRules.ToRuns(T)); d.Phase = AIBaseWiden.PhSeal;
        var m = Room(); m.Fill(T, '.'); m.Fill(Rect(3, 1, 200, 1), '.'); m.Fill(Rect(3, -1, 200, -1), '.');
        var b0 = new HashSet<(int x, int y)>(Rect(-3, -2, 2, 2));
        var p = AIBaseWiden.SealTiles(d, b0, null, m.Cell);
        Program.Check(p.Over && p.Walls.Count == AIBaseWiden.MaxSealTiles && p.R.Count > AIBaseWiden.MaxSealTiles, $"BASEWIDENSEAL the 170 cap: {p.R.Count} tiles to close → 170 now (the rest next), never cut from the job (Q3)");
    }

    static void X2SealOrder()
    {
        var tiles = Rect(10, 0, 18, 0).Concat(Rect(-6, 5, -6, 6)).ToList();
        var o = AIBaseWiden.SealOrder(tiles, 0, 0);
        Program.Check(o.Count == 3 && o[0].SequenceEqual(new[] { (-6, 5), (-6, 6) }) && o[1].Count == 7 && o[2].Count == 2 && o[1][0] == (10, 0),
            "BASEWIDENSEAL gaps (8-next) and batches of 7: the nearest gap first, a 9-tile gap in 7 + 2");
    }

    // the north exit (0,3) between the room and a corridor (0,4) · (0,5) · (0,6), walls beside it
    static BasePlanDig ExitJob(IEnumerable<(int x, int y)> t, out HashSet<(int x, int y)> b0, Action<AreaInput> more = null)
        => MadeJob(t, a => { a.Set(0, 3, 'D'); var o = new AreaObject { id = "WoodDoor", kind = "door" }; o.tiles.Add((0, 3)); a.objects.Add(o); foreach (var y in new[] { 4, 5, 6 }) a.Set(0, y, '.'); more?.Invoke(a); }, out b0);
    static LiveMap ExitMap(bool door) { var m = Room(); m.Set(0, 3, door ? 'D' : '.'); foreach (var y in new[] { 4, 5, 6 }) m.Set(0, y, '.'); return m; }

    static void X2Lost()
    {
        // fell: the support (1,3) dug, the door gone → the spot is o (0,4), inside e, outside (0,5); e no wall; the inside and outside meet only through the spot
        var d = ExitJob(new[] { (1, 3) }, out var b0);
        var m = ExitMap(false); m.Set(1, 3, '.');
        var r0 = AIBaseWiden.SealTiles(d, b0, null, m.Cell, raw: true);
        var l = AIBaseWiden.LostDoors(d, r0, b0, m.Cell);
        var f = l.SingleOrDefault();
        Program.Check(f != null && f.Kind == WidenLostDoor.Fell && f.HasSpot && (f.SX, f.SY) == (0, 4) && !f.SpotEW && (f.AX, f.AY) == (0, 3) && (f.OX, f.OY) == (0, 5) && f.State == WidenLostDoor.Pending && (f.SX, f.SY) != (f.EX, f.EY),
            "BASEWIDENDOORCORE fell (X0-1: one support dug → the door falls): the spot is o (0,4) on the old passage, never e; inside e (0,3), outside (0,5)");
        d.LostDoors.AddRange(l);
        var p = AIBaseWiden.SealTiles(d, b0, null, m.Cell);
        foreach (var t in p.Targets()) m.Set(t.x, t.y, '#');
        Program.Check(!p.Walls.Contains((0, 3)) && !p.R.Contains((0, 4)) && !Reach(m, (0, 6), (0, 0), new HashSet<(int x, int y)> { (0, 4) }) && Reach(m, (0, 6), (0, 0)),
            "BASEWIDENDOORCORE fell: no wall on e, the spot left out of R; walled, the inside and the outside meet only through the spot");
        // side: the wall (1,4) beside o dug, the door stands → o kept, the wall at (1,4) one tile in; the door stays the exit (kept)
        var d2 = ExitJob(new[] { (1, 4) }, out var b2);
        var m2 = ExitMap(true); m2.Set(1, 4, '.');
        var r2 = AIBaseWiden.SealTiles(d2, b2, null, m2.Cell, raw: true);
        var s = AIBaseWiden.LostDoors(d2, r2, b2, m2.Cell).SingleOrDefault();
        Program.Check(s != null && s.Kind == WidenLostDoor.Side && s.HasKeep && (s.KX, s.KY) == (0, 4) && !s.HasSpot, "BASEWIDENDOORCORE side: the door stands, o (0,4) beside a dug tile and out of J → o kept (no wall on it)");
        d2.LostDoors.Add(s);
        var ps = AIBaseWiden.SealTiles(d2, b2, null, m2.Cell);
        AIBaseWiden.SealNote(d2, ps); string st1 = s.State;
        m2.Set(1, 4, '#'); AIBaseWiden.SealNote(d2, AIBaseWiden.SealTiles(d2, b2, null, m2.Cell));
        Program.Check(ps.Pulls.SequenceEqual(new[] { (1, 4, 0, 4) }) && !ps.R.Contains((0, 4)) && st1 == WidenLostDoor.Pending && s.State == WidenLostDoor.Kept,
            "BASEWIDENDOORCORE side: the wall goes one tile in at (1,4); once it stands the item is kept — the old door is the exit");
        // inside: o (0,4) and its sides in T → the spot is p (0,5) out past o; e stays an inside door
        var d3 = ExitJob(new[] { (-1, 4), (0, 4), (1, 4) }, out var b3);
        var m3 = ExitMap(true); m3.Fill(new[] { (-1, 4), (1, 4) }, '.');
        var r3 = AIBaseWiden.SealTiles(d3, b3, null, m3.Cell, raw: true);
        var i = AIBaseWiden.LostDoors(d3, r3, b3, m3.Cell).SingleOrDefault();
        Program.Check(i != null && i.Kind == WidenLostDoor.Inside && (i.SX, i.SY) == (0, 5) && (i.AX, i.AY) == (0, 4) && (i.OX, i.OY) == (0, 6), "BASEWIDENDOORCORE inside: o in J → the spot p (0,5) past o (inside (0,4), outside (0,6)); e left as an inside door");
        // as it was: the door stands and o is not touched → nothing; a dead end (o not in rim0) → nothing
        var d4 = ExitJob(new[] { (3, 0) }, out var b4); var m4 = ExitMap(true); m4.Set(3, 0, '.');
        var none = AIBaseWiden.LostDoors(d4, AIBaseWiden.SealTiles(d4, b4, null, m4.Cell, raw: true), b4, m4.Cell);
        d.Rim0.Clear();
        var dead = AIBaseWiden.LostDoors(d, r0, b0, m.Cell);
        Program.Check(none.Count == 0 && dead.Count == 0, "BASEWIDENDOORCORE an exit the dig did not touch → nothing; o not open when made (a dead end in rim0) → nothing");
        // no spot anywhere: the line tile written as the spot left open
        var m5 = ExitMap(false); m5.Set(1, 3, '.'); m5.Set(0, 5, '#');
        var d5 = ExitJob(new[] { (1, 3) }, out var b5);
        var o5 = AIBaseWiden.LostDoors(d5, AIBaseWiden.SealTiles(d5, b5, null, m5.Cell, raw: true), b5, m5.Cell).SingleOrDefault();
        Program.Check(o5 != null && o5.State == WidenLostDoor.Open && o5.HasSpot && (o5.SX, o5.SY) == (0, 4), "BASEWIDENDOORCORE no tile meets ExitSpotOk (the outside closed) → the line tile kept as the spot, open (door_wait later)");
        // ExitSpotOk: one wall side only (X0-2ⓑ) or open ground beside (ⓒ) is no spot; a floor spot is (ⓓ)
        var r0s = new HashSet<(int x, int y)> { (0, 4) }; var us = new HashSet<(int x, int y)> { (0, 3) }; var ins = new HashSet<(int x, int y)>(Rect(-3, -2, 2, 3));
        var mm = ExitMap(false); bool ok1 = AIBaseWiden.ExitSpotOk((0, 4), false, r0s, us, ins, mm.Cell, out _, out _);
        mm.Set(1, 4, '.'); bool ok2 = AIBaseWiden.ExitSpotOk((0, 4), false, r0s, us, ins, mm.Cell, out _, out _);
        mm.Set(1, 4, '#'); mm.Set(0, 4, '='); bool ok3 = AIBaseWiden.ExitSpotOk((0, 4), false, r0s, us, ins, mm.Cell, out _, out _);
        Program.Check(ok1 && !ok2 && ok3, "BASEWIDENDOORCORE ExitSpotOk (X0-2): both sides walls → a spot; one side open → none (the game refuses); a floor tile between walls → a spot (X0-2ⓓ)");
    }

    static void X2LostShared()
    {
        // two exits side by side (0,3) · (1,3) both fell; (1,4) has no outside → both take the spot (0,4): the second shares it
        var m = Room(); m.Fill(new[] { (0, 3), (1, 3), (-1, 3), (2, 3) }, '.'); m.Fill(new[] { (0, 4), (1, 4), (0, 5) }, '.');
        var d = MadeJob(new[] { (-1, 3), (2, 3) }, a =>
        {
            foreach (var x in new[] { 0, 1 }) { a.Set(x, 3, 'D'); var o = new AreaObject { id = "WoodDoor", kind = "door" }; o.tiles.Add((x, 3)); a.objects.Add(o); a.Set(x, 4, '.'); }
            a.Set(0, 5, '.');
        }, out var b0);
        var r0 = AIBaseWiden.SealTiles(d, b0, null, m.Cell, raw: true);
        var l = AIBaseWiden.LostDoors(d, r0, b0, m.Cell);
        Program.Check(l.Count == 2 && l.All(x => x.Kind == WidenLostDoor.Fell && (x.SX, x.SY) == (0, 4)) && l[0].State == WidenLostDoor.Pending && l[1].State == WidenLostDoor.Shared,
            $"BASEWIDENDOORCORE two exits on one gap picking one spot: one door for both, the second shared ({string.Join(" / ", l.Select(x => $"{x.EX},{x.EY}→{x.SX},{x.SY} {x.State}"))})");
    }

    static void X2Judge()
    {
        var d = ExitJob(new[] { (1, 3) }, out var b0);
        d.Parts0.Add(new WidenDoor { X = -3, Y = 3, Item = "WoodDoor" });
        var m = ExitMap(false); m.Set(1, 3, '.');
        var r0 = AIBaseWiden.SealTiles(d, b0, null, m.Cell, raw: true);
        bool j1 = AIBaseWiden.JudgeDoors(d, r0, b0, m.Cell);
        m.Set(0, 3, 'D'); m.Set(-3, 3, 'D');
        bool j2 = AIBaseWiden.JudgeDoors(d, r0, b0, m.Cell);
        var e = Job(new (int, int)[0]); e.Phase = AIBaseWiden.PhSeal;
        bool j3 = AIBaseWiden.JudgeDoors(e, new SealPlan(), b0, m.Cell); bool j4 = AIBaseWiden.JudgeDoors(e, new SealPlan(), b0, m.Cell);
        var rt = Read(Text(Rec(e))).Find("base").Dig("d1");
        Program.Check(j1 && !j2 && d.LostDoors.Count == 1 && d.PartDoors.Count == 1 && d.DoorsJudged && j3 && !j4 && e.LostDoors.Count == 0 && rt.DoorsJudged && Text(Rec(e)).Contains("\"doors_judged\":true"),
            "BASEWIDENDOORCORE lost_doors · part_doors judged once at the seal's start (HEAD: doors_judged — saved, so an empty result counts as judged too); a door hung after does not judge again");
    }

    static void X2Sources()
    {
        var d = Job(new (int, int)[0]); d.Phase = AIBaseWiden.PhDoor;
        var e = new WidenLostDoor { EX = 0, EY = 3, Kind = WidenLostDoor.Fell, Src = AIBaseWiden.SrcFellPick, Holder = "Claude" };
        var f = new DoorFacts { Worker = "Claude", FromX = 0, FromY = 0 };
        f.Bags.Add(("Gemini", 1)); f.KnownChests.Add((5, 5, 2)); f.BaseChests.AddRange(new[] { (5, 5), (2, 0), (9, 9) }); f.CanCraft = true;
        var s1 = AIBaseWiden.DoorSource(d, e, f);
        e.Src = ""; e.Holder = ""; d.PartDoors.Add(new WidenPartDoor { X = 5, Y = 0, State = WidenPartDoor.Picked, Holder = "Gemini" });
        var s2 = AIBaseWiden.DoorSource(d, e, f);
        d.PartDoors[0].State = WidenPartDoor.Used;
        var s3 = AIBaseWiden.DoorSource(d, e, f);
        f.Bags.Clear(); var s4 = AIBaseWiden.DoorSource(d, e, f);
        d.DoorTried.Add((5, 5)); var s5 = AIBaseWiden.DoorSource(d, e, f);
        d.DoorTried.Add((2, 0)); d.DoorTried.Add((9, 9)); var s6 = AIBaseWiden.DoorSource(d, e, f);
        f.CanCraft = false; var s7 = AIBaseWiden.DoorSource(d, e, f);
        Program.Check(s1.src == AIBaseWiden.SrcFellPick && s1.member == "Claude" && s2.src == AIBaseWiden.SrcPart && s2.member == "Gemini" && s2.part == 0 && s3.src == AIBaseWiden.SrcBag && s3.member == "Gemini"
                      && s4.src == AIBaseWiden.SrcChest && s4.chest == (5, 5) && s5.src == AIBaseWiden.SrcLook && s5.chest == (2, 0) && s6.src == AIBaseWiden.SrcCraft && s7.src == "",
            "BASEWIDENDOORCORE door sources (Q7): ① the fallen door picked > ② a picked partition door (Q6) > ③ a bag — another member with a door takes the work > ④ a known base chest > ⑤ a base chest not tried (door_tried: whatever came of it) > ⑥ a craft > ⑦ none");
    }

    static void X2WaitSources()
    {
        var w = Spot();
        var f = new DoorFacts(); f.Bags.Add(("Gemini", 1)); f.KnownChests.Add((3, 4, 1)); f.CanCraft = true;
        var a = AIBaseWiden.DoorWaitSources(w, f);
        AIBaseWiden.DoorWaitSkip(w, AIBaseWiden.SourceChest(3, 4)); f.CanCraft = false;
        var b = AIBaseWiden.DoorWaitSources(w, f);
        f.Bags.Clear(); AIBaseWiden.DoorWaitSkip(w, AIBaseWiden.SourceBag("Gemini"));
        var c = AIBaseWiden.DoorWaitSources(w, f);
        Program.Check(a.SequenceEqual(new[] { "bag:Gemini", "chest:3,4", "craft" }) && b.SequenceEqual(new[] { "bag:Gemini" }) && c.Count == 0,
            "BASEWIDENDOORCORE cheap check sources (꼭2): ③ ④ ⑥ through the same filter as the turn (a chest the share holds, no bench → not given by the caller); a source in skip not again — nothing left, no short turn");
    }

    static void X2Craft()
    {
        Program.Check(AIBaseWiden.DoorItem("WoodDoor", new[] { ("IronDoor", 6), ("WoodDoor", 6) }) == "WoodDoor" && AIBaseWiden.DoorItem("ScarletDoor", new[] { ("IronDoor", 8), ("WoodDoor", 6) }) == "WoodDoor" && AIBaseWiden.DoorItem("WoodDoor", new (string, int)[0]) == "",
            "BASEWIDENDOORCORE DoorItem: the lost door's item when a station here makes it, else the fewest materials; no recipe → none");
        var per = new Dictionary<string, int> { ["Wood"] = 4, ["CopperBar"] = 2 };
        var bag = new Dictionary<string, int> { ["Wood"] = 1 };
        var bench = new List<(int x, int y, Dictionary<string, int> items)> { (32, -17, new Dictionary<string, int> { ["Wood"] = 3, ["CopperBar"] = 2 }) };
        var p1 = AIBaseWiden.CraftNeed(per, 1, bag, bench, null, false);
        var others = new List<(int x, int y, Dictionary<string, int> items)> { (32, -17, new Dictionary<string, int> { ["Wood"] = 3, ["CopperBar"] = 2 }) };
        var p2 = AIBaseWiden.CraftNeed(per, 1, bag, bench, others, true);
        var p3 = AIBaseWiden.CraftNeed(per, 2, bag, bench, null, false);
        Program.Check(p1.Ok && p1.Takes.Count == 0 && p2.Ok && p2.Takes.SequenceEqual(new[] { (32, -17, "Wood", 3), (32, -17, "CopperBar", 2) }) && !p3.Ok && p3.Short.SequenceEqual(new[] { ("Wood", 4), ("CopperBar", 2) }) && p3.Takes.Count == 0,
            "BASEWIDENDOORCORE craft materials: the bag then the bench chests as they stand (X0-9ⓑ: taken by the game, nothing out first); a bench chest with the host's share held → all into the bag first (하3); short → not made, what is short told");
    }

    static void X2ChestSpot()
    {
        var cands = Rect(0, 0, 6, 0).ToList();
        var r = new ChestSpotRules { Ok = t => t.x != 1 };
        r.Avoid.Add((4, 1));
        var a = AIBaseWiden.ChestSpot((2, 0), cands, r);
        r.PathOk = t => t != (2, 0);
        var b = AIBaseWiden.ChestSpot((2, 0), cands, r);
        r.PathChecks = 1; r.PathOk = t => false;
        var c = AIBaseWiden.ChestSpot((2, 0), cands, r);
        Program.Check(a == (2, 0) && b == (3, 0) && c == null, "BASEWIDENDOORCORE ChestSpot: the nearest to the block chest that the rules keep (not beside a door spot: (4,0) next to (4,1)); the path rule seen again on the nearest only — failing → the next; none → null");
    }

    static void X2Keep()
    {
        var T = Rect(3, -1, 5, 1).ToList();
        var d = MadeJob(T, a => { a.Set(5, 2, '.'); a.Set(6, 0, '.'); }, out _);
        d.Phase = AIBaseWiden.PhDig; d.State = BasePlanDig.Doing; d.Todo.AddRange(d.Dug); d.Dug.Clear(); d.Opened.Add((0, 6, 6));
        var r = Rec(d); var s = new WidenState(); AIBaseWiden.Claim(d, s, "Claude", U);
        int off = 0; Flag(false, () => off = AIBaseWiden.KeepFor(r, s, "Claude", x => 5));
        int k = AIBaseWiden.StartK(d);
        int dig = 0, seal = 0, store = 0, other = 0;
        Flag(true, () =>
        {
            dig = AIBaseWiden.KeepFor(r, s, "Claude", x => 5);
            other = AIBaseWiden.KeepFor(r, s, "Gemini", x => 5);
            d.Phase = AIBaseWiden.PhSeal; seal = AIBaseWiden.KeepFor(r, s, "Claude", x => 5);
            d.Phase = AIBaseWiden.PhStore; store = AIBaseWiden.KeepFor(r, s, "Claude", x => 5);
        });
        Program.Check(off == 0 && k == 2 && dig == k + 1 + 8 && seal == 5 + 8 && store == 0 && other == 0,
            $"BASEWIDENDOORCORE KeepFor (결정 22, behind SealFlow): off → 0; dig k + |opened| + 8 ({dig}); seal / door the tiles left + 8; store 0; a member not on the job 0");
    }
}
