// BRT — the retreat point on the main base's range (Core/AIBaseRetreat.cs; the game side S/AIBaseInside.cs): outside → the
// reached inside tile with the fewest steps (none reached → the inside tile nearest the base point); inside → toward the base
// point when it is reached or out of the window, else in the part the member stands in; the last point kept while it was
// picked in the same mode and holds; no range → the ring
// round the base point; the far origin the same wherever the member stands; the callers on AIBaseInside (source).
using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;

public static class BaseRetreatTests
{
    // '#' closed, '.' open, 'D' a door, letters (not D) = open with a marker; y grows upward (the last row is y = 0)
    static GuardGrid Grid(string[] rows, out Dictionary<char, (int x, int y)> marks)
    {
        int h = rows.Length, w = 0; foreach (var r in rows) w = Math.Max(w, r.Length);
        var g = GuardGrid.Make(0, 0, Math.Max(h, w), GuardCell.Closed);
        marks = new Dictionary<char, (int, int)>();
        for (int r = 0; r < h; r++)
            for (int x = 0; x < rows[r].Length; x++)
            {
                int y = h - 1 - r; char c = rows[r][x];
                g.cell[g.Idx(x, y)] = c == '#' ? GuardCell.Closed : c == 'D' ? GuardCell.OwnDoor : GuardCell.Open;
                if (c != '#' && c != 'D' && c != '.') marks[c] = (x, y);
            }
        return g;
    }

    static BaseShape Shape(params (int x0, int y0, int x1, int y1)[] boxes)
    {
        var s = new BaseShape();
        foreach (var b in boxes) for (int x = b.x0; x <= b.x1; x++) for (int y = b.y0; y <= b.y1; y++) s.inside.Add(EdgeGrid.Key(x, y));
        return s;
    }

    static RetreatInput In(BaseShape s, (int x, int y) bp, GuardGrid g, (int x, int y) me, (int x, int y)? last = null, Func<(int x, int y), bool> extra = null, RetreatMode lastMode = RetreatMode.Outside)
    {
        bool Pad((int x, int y) t) => Math.Abs(t.x - bp.x) <= 1 && Math.Abs(t.y - bp.y) <= 1;
        return new RetreatInput
        {
            Shape = s, BasePoint = bp, Me = me, Last = last, LastMode = lastMode,
            M = g != null ? AIBaseGuard.Reach(g, me) : null,
            BySeed = s != null ? (Func<List<(int x, int y)>>)(() => AIBaseRetreat.BySeed(s, bp)) : null,
            Stand = t => g != null && g.At(t.x, t.y) == GuardCell.Open && !Pad(t) && (extra == null || extra(t)),
            RingStand = t => extra == null || extra(t),
        };
    }

    static (int x, int y) P(RetreatInput i, out EnemyReach how, out string label) => AIBaseRetreat.Pick(i, out how, out label, out _);

    static string Slice(string src, string start, string end)
    {
        int a = src.IndexOf(start, StringComparison.Ordinal); if (a < 0) return null;
        int b = src.IndexOf(end, a + start.Length, StringComparison.Ordinal);
        return b < 0 ? src.Substring(a) : src.Substring(a, b - a);
    }

    public static void Run()
    {
        // 1. outside: through the door, the reached inside tile with the fewest steps; the door tile itself (inside) never
        string[] rows1 =
        {
            "###########",
            "#.......#..",
            "#.......D.A",
            "#.......#..",
            "###########",
        };
        var g1 = Grid(rows1, out var m1);
        var s1 = Shape((1, 1, 7, 3), (8, 2, 8, 2));
        var p1 = P(In(s1, (4, 2), g1, m1['A']), out var h1, out var l1);
        Program.Check(p1 == (7, 2) && h1.kind == ReachKind.Door && h1.door == (8, 2) && l1 == AIBaseRetreat.LabelInside,
            $"BRT1. outside: the inside tile reached through the door with the fewest steps, never the door tile ({p1} {h1.kind} {h1.door} '{l1}')");

        // 2. outside, no inside tile reached (the door walled up): the standable inside tile nearest the base point (not the pad)
        string[] rows2 = (string[])rows1.Clone(); rows2[2] = "#.......#.A";
        var g2 = Grid(rows2, out var m2);
        var p2 = P(In(s1, (4, 2), g2, m2['A']), out _, out var l2);
        Program.Check(p2 == (2, 2) && l2 == AIBaseRetreat.LabelInside, $"BRT2. outside, none reached: the inside tile nearest the base point, off its pad ({p2} '{l2}')");

        // 3. inside, the base point reached: the reached inside tile nearest the base point
        var p3 = P(In(s1, (4, 2), g1, (7, 1)), out _, out var l3);
        Program.Check(p3 == (2, 2) && l3 == AIBaseRetreat.LabelBasePoint, $"BRT3. inside, base point reached: toward the base point ({p3} '{l3}')");

        // 4. two parts of the range not joined (A with the base point, C apart): a member in C stays in C
        string[] rows4 =
        {
            "#############",
            "#...#####...#",
            "#...#####.c.#",
            "#...#####...#",
            "#############",
        };
        var g4 = Grid(rows4, out var m4);
        var s4 = Shape((1, 1, 3, 3), (9, 1, 11, 3));
        var p4 = P(In(s4, (2, 2), g4, m4['c']), out var h4, out var l4);
        Program.Check(p4.x >= 9 && p4.x <= 11 && l4 == AIBaseRetreat.LabelInside && h4.kind == ReachKind.Open,
            $"BRT4. two parts: a member in the part apart from the base point keeps to its own part ({p4} '{l4}' {h4.kind})");

        // 5. the base point out of the range: a reached tile of the member's part
        var s5 = Shape((9, 1, 11, 3));
        var p5 = P(In(s5, (2, 2), g4, m4['c']), out _, out var l5);
        Program.Check(p5.x >= 9 && p5.x <= 11 && l5 == AIBaseRetreat.LabelInside, $"BRT5. base point out of the range: a tile of the part the member is in ({p5} '{l5}')");

        // 6. the last point kept while it holds; a new one once it is no stand, out of the range or not reached
        var open = new string[10]; for (int i = 0; i < 10; i++) open[i] = "..........";
        var g6 = Grid(open, out _);
        var s6 = Shape((1, 1, 5, 5));
        var a6 = P(In(s6, (3, 3), g6, (8, 5)), out _, out _);
        bool kept = true; var at = a6;
        foreach (var me in new[] { (8, 4), (8, 3), (8, 2) }) { at = P(In(s6, (3, 3), g6, me, at), out _, out _); kept &= at == a6; }
        var fresh = P(In(s6, (3, 3), g6, (8, 2)), out _, out _);
        var blocked = P(In(s6, (3, 3), g6, (8, 2), a6, t => t != a6), out _, out _);
        var outOf = P(In(s6, (3, 3), g6, (8, 2), (7, 7)), out _, out _);
        string[] wall6 = (string[])open.Clone(); for (int r = 0; r < 10; r++) wall6[r] = ".....#....";   // x = 5 walled: (5,y) no stand, the rest cut off
        var g6w = Grid(wall6, out _);
        var cut = P(In(s6, (3, 3), g6w, (8, 2), (1, 1)), out _, out _);
        Program.Check(a6 == (5, 5) && kept && fresh == (5, 2) && blocked != a6 && outOf == fresh && cut != (1, 1),
            $"BRT6. stable: the last point while it holds ({a6} kept {kept}); fresh {fresh}; no stand → {blocked}; out of the range → {outOf}; not reached → {cut}");

        // 7. no range: base point + (0,-2); blocked → the ring tile nearest the member; another base point → its own ring
        var p7 = P(In(null, (0, 0), null, (5, 5)), out _, out var l7);
        var p7b = P(In(null, (0, 0), null, (5, 5), null, t => t != (0, -2)), out _, out _);
        var p7c = P(In(null, (30, 10), null, (0, 0)), out _, out var l7c);
        Program.Check(p7 == (0, -2) && l7 == AIBaseRetreat.LabelCore && p7b == (2, 2) && p7c == (30, 8) && l7c == AIBaseRetreat.LabelRing,
            $"BRT7. no range: the ring round the base point ({p7} '{l7}', blocked → {p7b}, base (30,10) → {p7c} '{l7c}')");

        // 8. the far origin: the same wherever the member stands — with a range the standable tile nearest the base point
        Func<(int x, int y), bool> st = t => g1.At(t.x, t.y) == GuardCell.Open && !(Math.Abs(t.x - 4) <= 1 && Math.Abs(t.y - 2) <= 1);
        var f8 = AIBaseRetreat.Far(s1, (4, 2), () => AIBaseRetreat.BySeed(s1, (4, 2)), st, t => true);
        var f8b = AIBaseRetreat.Far(null, (30, 10), null, st, t => t != (30, 8));
        Program.Check(f8 == (2, 2) && f8b == (28, 8), $"BRT8. far origin: nearest standable tile to the base point ({f8}); no range → the ring in a fixed order ({f8b})");

        // 10. the last point is kept only in the mode it was picked in: inside → outside gives the nearest inside tile, outside →
        //     inside gives the tile toward the base point (with its words)
        var in10 = AIBaseRetreat.Pick(In(s6, (3, 3), g6, (1, 5)), out _, out var li10, out var mi10);
        var out10 = AIBaseRetreat.Pick(In(s6, (3, 3), g6, (8, 1), in10, null, mi10), out _, out var lo10, out var mo10);
        var o10 = AIBaseRetreat.Pick(In(s6, (3, 3), g6, (8, 5)), out _, out _, out var mo10b);
        var back10 = AIBaseRetreat.Pick(In(s6, (3, 3), g6, (5, 5), o10, null, mo10b), out _, out var lb10, out var mb10);
        Program.Check(in10 == (1, 3) && mi10 == RetreatMode.InsideToBase && li10 == AIBaseRetreat.LabelBasePoint
            && out10 == (5, 1) && mo10 == RetreatMode.Outside && lo10 == AIBaseRetreat.LabelInside
            && o10 == (5, 5) && mo10b == RetreatMode.Outside && back10 == (1, 3) && mb10 == RetreatMode.InsideToBase && lb10 == AIBaseRetreat.LabelBasePoint,
            $"BRT10. mode switch: inside {in10} {mi10} → outside {out10} {mo10} '{lo10}'; outside {o10} → inside {back10} {mb10} '{lb10}'");

        // 11. inside a wide range, the base point out of the reach window: toward it (the reached tile of the window nearest it)
        var s11 = Shape((0, 0, 40, 9));
        var p11 = AIBaseRetreat.Pick(In(s11, (35, 5), g6, (5, 5)), out _, out var l11, out var m11);
        Program.Check(p11 == (9, 5) && m11 == RetreatMode.InsideToBase && l11 == AIBaseRetreat.LabelBasePoint,
            $"BRT11. base point out of the window: toward it ({p11} {m11} '{l11}')");

        // 12. a last point reached (within ArriveSteps) is picked again: in a wide range with the base point far off, the member that
        //     came to the window's edge tile goes on toward the base point (the window moves with it)
        GuardGrid Win((int x, int y) c, int r) => GuardGrid.Make(c.x - r, c.y - r, 2 * r + 1, GuardCell.Open);
        var s12 = Shape((0, 0, 80, 9));
        var a12 = AIBaseRetreat.Pick(In(s12, (70, 5), Win((5, 5), 5), (5, 5)), out _, out _, out var m12);
        var b12 = AIBaseRetreat.Pick(In(s12, (70, 5), Win(a12, 5), a12, a12, null, m12), out _, out var l12, out _);
        Program.Check(a12 == (10, 5) && m12 == RetreatMode.InsideToBase && b12 == (15, 5) && l12 == AIBaseRetreat.LabelBasePoint,
            $"BRT12. reached → picked again: {a12} then on to {b12} '{l12}'");

        // 13. outside, the kept point gives way only to a reached inside tile more than SwitchSteps nearer: one step on keeps the
        //     north point, a walk south to the other side gives the south inside tile
        var open25 = new string[25]; for (int i = 0; i < 25; i++) open25[i] = new string('.', 25);
        var g13 = Grid(open25, out _);
        var s13 = Shape((5, 0, 9, 20));
        var n13 = AIBaseRetreat.Pick(In(s13, (7, 10), g13, (12, 18)), out _, out _, out var m13);
        var k13 = AIBaseRetreat.Pick(In(s13, (7, 10), g13, (12, 17), n13, null, m13), out _, out _, out _);
        var w13 = AIBaseRetreat.Pick(In(s13, (7, 10), g13, (12, 2), n13, null, m13), out _, out _, out _);
        Program.Check(n13 == (9, 18) && m13 == RetreatMode.Outside && k13 == n13 && w13 == (9, 2),
            $"BRT13. outside hysteresis: north {n13}, one step on → {k13}, south side → {w13}");

        // Same shape as the live failure: a long open leg with the actual goal past the end of known ground.
        var firstLeg = new List<int2>();
        for (int y = 1; y <= 63; y++) firstLeg.Add(new int2(0, y));
        int2 start = new int2(0, 0), unseenGoal = new int2(0, 83);
        bool Known(int2 p) => p.x == 0 && p.y >= 0 && p.y <= 63;
        bool first = AIRetreatWaypoint.TryPick(start, start, (float2)start, firstLeg, Known, Known, out int2 wp);
        int2 advanced = new int2(0, 10);
        bool shortened = AIRetreatWaypoint.TryPick(start, advanced, (float2)advanced, firstLeg,
            p => Known(p) && p.y != 25, Known, out int2 wp2);
        int2 movedAway = new int2(1, 0);
        bool stale = AIRetreatWaypoint.TryPick(start, movedAway, (float2)movedAway, firstLeg, Known, Known, out _);
        bool wrongOrigin = AIRetreatWaypoint.TryPick(new int2(8, 0), new int2(8, 0), new float2(8, 0), firstLeg, Known, Known, out _);
        bool blockedStart = AIRetreatWaypoint.TryPick(start, start, (float2)start, firstLeg, _ => false, Known, out _);
        bool shortLeg = AIRetreatWaypoint.TryPick(start, start, (float2)start, new[] { firstLeg[0] }, Known, Known, out int2 oneStep);
        Program.Check(!Known(unseenGoal) && first && math.all(wp == new int2(0, 30))
            && shortened && math.all(wp2 == new int2(0, 24)) && !stale && !blockedStart && !wrongOrigin
            && shortLeg && math.all(oneStep == new int2(0, 1)),
            "BRT14. the unknown final target keeps a known first leg; a newly closed route stops before the obstacle, a stale or shut start is rejected, and a one-tile leg can move");

        // 9. the callers on AIBaseInside (source): no retreat point or 'inside' of an AI's own edge plan left in them
        string S(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
        string combat = S("AIBrain.Candidates.Combat.cs"), arena = S("AICombat.cs"), places = S("AIPlaces.cs"), flee = S("AICombatScriptSkill.Flee.cs"), home = S("AIHomePath.cs");
        string ahead = Slice(combat, "public IEnumerable<int> CombatRetreatAhead()", "public void RetreatOptions()");
        string opts = Slice(combat, "public void RetreatOptions()", "\n        public ");
        string retreat = Slice(arena, "public class RetreatSkill", "\npublic ");
        string arrived = Slice(places, "public static bool Arrived(", "\n    public static ");
        string counts = Slice(places, "private static bool CountsIn(", "\n    }\n");
        bool none(string b) => b != null && !b.Contains("AIEdge.IsInside") && !b.Contains("AIEdge.PlanActive");
        Program.Check(opts.Contains("bool doorWay = !openWay && !needsWaypoint && baseIn && !meIn && rhow.kind == ReachKind.Door;")
            && retreat.Contains("&& !needsWaypoint && _inside && !AIBaseInside.InShapeNow(server, player)"),
            "BRT15. door fallback is separate from an offered leg and reaches a visible or already known destination");
        Program.Check(none(ahead) && none(opts) && none(retreat) && none(arrived) && none(counts)
            && ahead.Contains("AIBaseInside.RetreatPoint(") && opts.Contains("AIBaseInside.RetreatPoint(") && retreat.Contains("AIBaseInside.InShape(")
            && !flee.Contains("AIEdge.RetreatPoint") && !home.Contains("AIEdge.RetreatPoint") && !home.Contains("AIEdge.FarRetreatPoint")
            && flee.Contains("AIBaseInside.RetreatPoint(") && home.Contains("AIBaseInside.FarRetreatPoint("),
            "BRT9. wiring: the retreat options, the retreat skill, the flight and the home map read AIBaseInside; Arrived / CountsIn have no edge plan branch");
    }
}
