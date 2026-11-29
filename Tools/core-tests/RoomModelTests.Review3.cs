// ROOM 13~19 (이동탐험 커밋 3 검수 3 반영) and the two measuring tools.
//  - the holes the review found by changing the code on purpose: the surviving rooms' indexes after a join (M7), the
//    clearance search going over island cells (M9), the order of the pairs (M4b: not the first pair found; M12: equal sums);
//  - the same map read from another cell gives the same rooms (a room cut by the window edge, the gap cell of a doorway).
//  --room-check <dir>: the windows of room-windows.mjs — the analysis now beside the first room model (PreFixRoomAnalyze,
//                      = the JS port) and without the room model; the time of one analysis.
//  --room-track <dir>: the recorded walks of room-track.mjs replayed through the analysis the way AITravel.Areas runs it —
//                      room changes, the ones that come from the analysis alone, room ids, exit keys kept.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

public static partial class RoomModelTests
{
    // null when the analysis holds together, else what does not
    static string Unsound(AIAreaRules.Map m)
    {
        int A = m.Areas.Count, K = m.Connectors.Count;
        for (int i = 0; i < A; i++) { if (m.Areas[i].Index != i) return $"the area at {i} has index {m.Areas[i].Index}"; if (m.Areas[i].Owner != m) return $"area {i} has another owner"; }
        for (int i = 0; i < K; i++) if (m.Connectors[i].Index != i) return $"the connector at {i} has index {m.Connectors[i].Index}";
        if (m.AreaGrid == null) return A == 0 && K == 0 ? null : "areas without a cell grid";
        var n = new int[A];
        for (int i = 0; i < m.AreaGrid.Length; i++)
        {
            int a = m.AreaGrid[i], k = m.ConnectorGrid[i];
            if (a < -1 || a >= A) return $"a cell of area {a} (areas {A})"; if (k < -1 || k >= K) return $"a cell of connector {k} (connectors {K})";
            if (a >= 0 && k >= 0) return "a cell in an area and a connector"; if (m.CoreGrid[i] && a < 0) return "a core cell outside every area";
            if (a >= 0) n[a]++;
        }
        foreach (var a in m.Areas)
        {
            if (n[a.Index] == 0 || n[a.Index] != a.Count) return $"area {a.Index} counts {a.Count}, the grid has {n[a.Index]}";
            if (m.AreaIndex(a.Centre) != a.Index) return $"the centre of area {a.Index} is not in it";
            foreach (var e in a.Exits)
            {
                if (e.ToArea < -1 || e.ToArea >= A || e.ToArea == a.Index) return $"an exit of area {a.Index} leads to {e.ToArea}";
                if (e.Kind == AIAreaRules.ExitKind.Contact && (e.ToArea < 0 || m.AreaIndex(e.Gate) != e.ToArea)) return $"a contact exit of area {a.Index} to {e.ToArea}: its gate is in {m.AreaIndex(e.Gate)}";
                if (e.Kind == AIAreaRules.ExitKind.Frontier && m.AreaIndex(e.Gate) != a.Index) return $"a frontier exit of area {a.Index}: its gate is in {m.AreaIndex(e.Gate)}";
                if (e.Kind == AIAreaRules.ExitKind.Connector)
                {
                    if (e.Connector < 0 || e.Connector >= K || m.ConnectorIndex(e.Gate) != e.Connector) return $"a connector exit of area {a.Index}: connector {e.Connector}, its gate in {m.ConnectorIndex(e.Gate)}";
                    if (!m.Connectors[e.Connector].Areas.Contains(a.Index) || e.ToArea >= 0 && !m.Connectors[e.Connector].Areas.Contains(e.ToArea)) return $"connector {e.Connector} does not know area {a.Index} or {e.ToArea}";
                }
            }
        }
        foreach (var c in m.Connectors)
        {
            var seen = new HashSet<int>();
            foreach (var o in c.Openings)
            {
                if (o.Area != m.AreaIndex(o.Outside)) return $"an opening of connector {c.Index} says area {o.Area}, the cell is in {m.AreaIndex(o.Outside)}";
                if (m.ConnectorIndex(o.Inside) != c.Index) return $"an opening of connector {c.Index} starts outside it";
                seen.Add(o.Area);
            }
            if (!seen.SetEquals(c.Areas)) return $"connector {c.Index}: areas {string.Join(",", c.Areas)}, openings into {string.Join(",", seen)}";
        }
        return null;
    }

    // a block of n x n rooms of 5..9 by 5..9 cells with one-cell walls between them and a gap in most of those walls
    static Canvas RoomGrid(Random rng, int n, out List<AITravelRules.Cell> inside)
    {
        var w = new int[n]; var h = new int[n]; var X = new int[n]; var Y = new int[n];
        for (int i = 0; i < n; i++) { w[i] = 5 + rng.Next(5); h[i] = 5 + rng.Next(5); X[i] = i == 0 ? 0 : X[i - 1] + w[i - 1] + 1; Y[i] = i == 0 ? 0 : Y[i - 1] + h[i - 1] + 1; }
        var cv = new Canvas(); inside = new List<AITravelRules.Cell>();
        for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) { cv.Room(X[i], Y[j], w[i], h[j]); inside.Add(C(X[i] + w[i] / 2, Y[j] + h[j] / 2)); }
        for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
        {
            if (i + 1 < n && rng.Next(10) < 7) cv.Carve(X[i] + w[i], Y[j] + rng.Next(h[j]));
            if (j + 1 < n && rng.Next(10) < 7) cv.Carve(X[i] + rng.Next(w[i]), Y[j] + h[j]);
        }
        return cv;
    }
    // which core cells are in one room together: the same in two analyses of one map? (core cells do not depend on the
    // cell the analysis starts from; the cells of a doorway do)
    static bool SameRooms(AIAreaRules.Map p, AIAreaRules.Map q, Canvas map, int x0, int y0, int x1, int y1)
    {
        var pq = new Dictionary<int, int>(); var qp = new Dictionary<int, int>();
        for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++)
        {
            var c = C(x, y); int a = p.AreaIndex(c), b = q.AreaIndex(c);
            if (!p.CoreAt(c) && !q.CoreAt(c)) continue;
            if (p.CoreAt(c) != q.CoreAt(c) || a < 0 || b < 0) return false;
            if (pq.TryGetValue(a, out int b0) && b0 != b || qp.TryGetValue(b, out int a0) && a0 != a) return false;
            pq[a] = b; qp[b] = a;
        }
        return true;
    }

    static void Review3()
    {
        // 13 (M7). many joins in one map: the rooms that stay get new indexes — every analysis sound, the tracker's ids too
        var rng = new Random(311); int grids = 0, soundN = 0, joinedN = 0, moved = 0, stable = 0, twoCells = 0, stableBefore = 0, unjoinedMoves = 0; string first = null, firstMoved = null;
        for (int k = 0; k < 40; k++)
        {
            var cv = RoomGrid(rng, 4, out var inside); var at = inside[0]; grids++;
            var on = AIAreaRules.Analyze(at, cv.At); var off = AIAreaRules.Analyze(at, cv.At, roomModel: false);
            string bad = Unsound(on);
            if (bad == null) { var ids = new AreaTracker().Assign(on); if (ids.Count != on.Areas.Count) bad = $"the tracker gave {ids.Count} ids for {on.Areas.Count} areas"; }
            if (bad == null) soundN++; else if (first == null) first = $"grid {k}: {bad}";
            if (on.Areas.Count < off.Areas.Count) joinedN++;
            // a room that stays and is not the lowest of a joined group moved down: its index is not the one it had
            bool gap = false; foreach (var c in inside) { int a = on.AreaIndex(c), b = off.AreaIndex(c); if (a >= 0 && b >= 0 && a < b) gap = true; }
            if (gap) moved++;
            // 19. the same map from other rooms of it: the same rooms. Only where the analysis before the join reads the
            // same from both cells (in narrow rooms with a gap at a corner the claim itself follows the character's cell:
            // as it was before the room model, not the join's doing)
            foreach (var other in inside)
            {
                if (other.Equals(at) || on.AreaIndex(other) < 0 && on.ConnectorIndex(other) < 0) continue;
                if (!SameRooms(AIAreaRules.AnalyzeWith(at, cv.At, Isl, 0), AIAreaRules.AnalyzeWith(other, cv.At, Isl, 0), cv, -1, -1, 45, 45)) { unjoinedMoves++; continue; }
                twoCells++;
                if (SameRooms(on, AIAreaRules.Analyze(other, cv.At), cv, -1, -1, 45, 45)) stable++; else if (firstMoved == null) firstMoved = $"grid {k} from {other.X},{other.Y}";
                if (SameRooms(PreFixRoomAnalyze.AnalyzeWith(at, cv.At, Isl, Join), PreFixRoomAnalyze.AnalyzeWith(other, cv.At, Isl, Join), cv, -1, -1, 45, 45)) stableBefore++;
            }
        }
        Program.Check(soundN == grids && joinedN >= 30 && moved >= 20,
            $"ROOM 13: blocks of 16 small rooms, many joined in one analysis — every analysis holds together, the rooms that stay carry their new indexes ({soundN} of {grids} sound; rooms joined in {joinedN}, a room moved down in {moved}{(first == null ? "" : "; first: " + first)})");

        // 14 (M9). the clearance search goes over island cells: a bar of 5 cells one cell off the wall — the cell behind it is
        // 2 from the wall through the bar (5 around it); the bar's own cells are 1
        var m14 = new Canvas().Room(0, 0, 12, 10).Block(3, 1, 5, 1);
        var on14 = AIAreaRules.Analyze(C(1, 5), m14.At); var off14 = AIAreaRules.Analyze(C(1, 5), m14.At, roomModel: false);
        Program.Check(on14.ClearanceAt(C(5, 2)) == 2 && on14.ClearanceAt(C(5, 1)) == 1 && on14.ClearanceAt(C(5, 0)) == 0 && off14.ClearanceAt(C(5, 2)) == 0 && on14.AreaIndex(C(5, 1)) == -1,
            $"ROOM 14: the clearance is measured through an island — the cell behind a 5-cell bar one cell off the wall has clearance {on14.ClearanceAt(C(5, 2))} (2 through the bar, 5 around it; {off14.ClearanceAt(C(5, 2))} without the room model), the bar cell {on14.ClearanceAt(C(5, 1))}");

        // 15 (M4b). 90 - 200 - 40 in a row: the first pair by index is 290, the smallest is 240 — 200 + 40 is the room
        var m15 = new Canvas().Room(0, 0, 9, 10).Room(10, 0, 20, 10).Room(31, 0, 5, 8).Carve(9, 2).Carve(30, 2);
        var on15 = AIAreaRules.Analyze(C(1, 1), m15.At);
        Program.Check(Rooms(on15) == 2 && on15.AreaAt(C(11, 1)) == on15.AreaAt(C(33, 3)) && on15.AreaAt(C(1, 1)) != on15.AreaAt(C(11, 1)),
            $"ROOM 15: 90 - 200 - 40: the smallest pair is joined (200 + 40), not the first one by index (90 + 200) — {Shape(on15)}");

        // 16 (M12). 80 - 150 - 80: both pairs are 230 and all three are over the limit — the pair with the lower indexes
        // (the first two rooms) is the room, read from either end
        var m16 = new Canvas().Room(0, 0, 8, 10).Room(9, 0, 15, 10).Room(25, 0, 8, 10).Carve(8, 2).Carve(24, 2);
        var on16 = AIAreaRules.Analyze(C(1, 1), m16.At); var on16b = AIAreaRules.Analyze(C(30, 8), m16.At);
        bool P16(AIAreaRules.Map m) => Rooms(m) == 2 && m.AreaAt(C(1, 1)) == m.AreaAt(C(10, 1)) && m.AreaAt(C(26, 1)) != m.AreaAt(C(10, 1));
        Program.Check(P16(on16) && P16(on16b), $"ROOM 16: 80 - 150 - 80, two pairs with the same sum: the pair with the lower indexes is joined, from either end — {Shape(on16)} / {Shape(on16b)}");

        // 16b. the same tie where the area indexes follow the character's cell: two rooms of 80 on top of a low room of 150,
        // each through a gap in its floor. The room that owns its gap cell starts a row lower and so comes first by index —
        // the nearer one. By the first core cells it is the left room from both
        var m16c = new Canvas().Room(0, 0, 30, 5).Room(0, 6, 8, 10).Room(20, 6, 8, 10).Carve(3, 5).Carve(23, 5);
        var a16c = AIAreaRules.Analyze(C(1, 8), m16c.At); var b16c = AIAreaRules.Analyze(C(25, 8), m16c.At);
        bool P16c(AIAreaRules.Map m) => Rooms(m) == 2 && m.AreaAt(C(2, 9)) == m.AreaAt(C(10, 2)) && m.AreaAt(C(22, 9)) != m.AreaAt(C(10, 2));
        Program.Check(P16c(a16c) && P16c(b16c), $"ROOM 16b: 80 and 80 on top of 150, the same sum: the left room is joined to the low one from either room — {Shape(a16c)} / {Shape(b16c)}");

        // 17. a room cut by the window edge is not joined: an 8x8 room beside a cave 5 high that runs out of the window.
        // The first room model joined them from (1,1) (the window showed 205 cells of the cave) and not from nine cells on
        var m17 = new Canvas().Room(0, 0, 8, 8).Room(9, 0, 120, 5).Carve(8, 2);
        var a17 = AIAreaRules.Analyze(C(1, 1), m17.At); var b17 = AIAreaRules.Analyze(C(10, 1), m17.At);
        var pa17 = PreFixRoomAnalyze.AnalyzeWith(C(1, 1), m17.At, Isl, Join); var pb17 = PreFixRoomAnalyze.AnalyzeWith(C(10, 1), m17.At, Isl, Join);
        Program.Check(Rooms(a17) == 2 && Rooms(b17) == 2 && a17.AreaAt(C(1, 1)) != a17.AreaAt(C(12, 2)) && b17.AreaAt(C(1, 1)) != b17.AreaAt(C(12, 2)) && Unsound(a17) == null && Unsound(b17) == null,
            $"ROOM 17: a room beside a cave that runs out of the window stays its own room wherever the character stands — from (1,1) {Shape(a17)}, from (10,1) {Shape(b17)}; the first room model: {Shape(pa17)} / {Shape(pb17)}");
        Program.Check(Rooms(pa17) != Rooms(pb17), "ROOM 17b: (the case is one the first room model read differently from the two cells)");
        // a room wholly inside the window is still joined when the character stands far from it (the window edge is the test, not the distance)
        var m17c = new Canvas().Room(0, 0, 8, 8).Room(9, 0, 30, 5).Carve(8, 2);
        Program.Check(Rooms(AIAreaRules.Analyze(C(1, 1), m17c.At)) == 1 && Rooms(AIAreaRules.Analyze(C(35, 2), m17c.At)) == 1, "ROOM 17c: the same with the cave ending inside the window (150 cells): one room from both ends");

        // 18. the gap cell of a doorway belongs to the room whose claim reaches it first, which follows the character's
        // cell; it is not counted. Three rooms of 110 in a row: A + B from both ends (the first room model: A | B + C from one
        // end — 111 + 110 against 110 + 111 by the gap cells). Three of 100: one room (300 counted) from both ends
        var m18 = new Canvas().Room(0, 0, 11, 10).Room(12, 0, 11, 10).Room(24, 0, 11, 10).Carve(11, 2).Carve(23, 2);
        var a18 = AIAreaRules.Analyze(C(1, 1), m18.At); var b18 = AIAreaRules.Analyze(C(33, 8), m18.At);
        var pa18 = PreFixRoomAnalyze.AnalyzeWith(C(1, 1), m18.At, Isl, Join); var pb18 = PreFixRoomAnalyze.AnalyzeWith(C(33, 8), m18.At, Isl, Join);
        bool P18(AIAreaRules.Map m) => Rooms(m) == 2 && m.AreaAt(C(1, 1)) == m.AreaAt(C(13, 1)) && m.AreaAt(C(25, 1)) != m.AreaAt(C(13, 1));
        Program.Check(P18(a18) && P18(b18), $"ROOM 18: three rooms of 110 in a row are A + B | C from both ends — {Shape(a18)} / {Shape(b18)}; the first room model: {Shape(pa18)} / {Shape(pb18)}");
        var m18b = new Canvas().Room(0, 0, 10, 10).Room(11, 0, 10, 10).Room(22, 0, 10, 10).Carve(10, 2).Carve(21, 2);
        Program.Check(Rooms(AIAreaRules.Analyze(C(1, 1), m18b.At)) == 1 && Rooms(AIAreaRules.Analyze(C(30, 8), m18b.At)) == 1,
            $"ROOM 18b: three rooms of 100 in a row (the review's case: A | B + C from one end, A + B | C from the other) are one room from both ends — {Shape(AIAreaRules.Analyze(C(1, 1), m18b.At))} / {Shape(AIAreaRules.Analyze(C(30, 8), m18b.At))}");
        Program.Check(stable == twoCells && twoCells >= 100 && stableBefore < twoCells,
            $"ROOM 19: the blocks of 16 rooms read from another room of the block give the same rooms ({stable} of {twoCells} pairs of cells{(firstMoved == null ? "" : "; first: " + firstMoved)}); the first room model did in {stableBefore}. Left out: {unjoinedMoves} pairs where the analysis before the join already differs");
    }

    // ---- --room-check
    public static int Check(string dir)
    {
        var js = new Dictionary<string, string[]>();
        string jsPath = Path.Combine(dir, "js.tsv");
        if (File.Exists(jsPath)) foreach (var line in File.ReadAllLines(jsPath)) { var f = line.Split('\t'); if (f.Length >= 8) js[f[0] + "\t" + f[1]] = f; }
        var files = new List<string>(Directory.GetFiles(dir, "*.win")); files.Sort(StringComparer.Ordinal);
        var sb = new StringBuilder(); var agg = new Dictionary<string, double[]>();
        void Add(string key, AIAreaRules.Map m) { if (!agg.TryGetValue(key, out var a)) agg[key] = a = new double[4]; int big = 0; foreach (var x in m.Areas) big = Math.Max(big, x.Count); a[0]++; a[1] += Rooms(m); a[2] += Junctions(m); a[3] += 100.0 * big / Math.Max(1, m.Cells); }
        string Cs(AIAreaRules.Map m) => $"{Rooms(m)} ({Sizes(m)}) + {Junctions(m)}, {m.Connectors.Count}";
        sb.Append("### windows — rooms (sizes) + junction rooms, connectors\n\n| window | without the room model | the first room model (aa03fef9) | = JS B9+F300n | now | now = first |\n|---|---|---|---|---|---|\n");
        var wins = new List<(string name, AITravelRules.Cell at, ObservedGrid grid)>(); int sameJs = 0, sameFirst = 0, unsound = 0;
        foreach (var file in files)
        {
            string name = Path.GetFileNameWithoutExtension(file); var w = ReadWindow(file); wins.Add((name, w.at, w.grid));
            string group = name.StartsWith("grid-") ? "grid" : name.StartsWith("home-") ? "home" : name;
            var off = AIAreaRules.Analyze(w.at, w.state, roomModel: false); var before = PreFixRoomAnalyze.AnalyzeWith(w.at, w.state, Isl, Join); var now = AIAreaRules.Analyze(w.at, w.state);
            if (Unsound(now) != null) unsound++;
            js.TryGetValue(name + "\tB9+F300n", out var f);
            bool eqJs = f != null && Cs(before) == $"{f[2]} ({f[5]}) + {f[3]}, {f[4]}"; if (eqJs) sameJs++;
            bool eq = Cs(before) == Cs(now); if (eq) sameFirst++;
            Add(group + "\toff", off); Add(group + "\tfirst", before); Add(group + "\tnow", now);
            if (group != "grid" || !eq) sb.Append($"| {name} | {Cs(off)} | {Cs(before)} | {(f == null ? "-" : eqJs ? "yes" : "**no**")} | {Cs(now)} | {(eq ? "yes" : "**no**")} |\n");
        }
        sb.Append($"\n(a grid window is listed only where now differs from the first room model)\n\nthe first room model = JS in {sameJs} of {files.Count} windows; now = the first room model in {sameFirst} of {files.Count}; analyses that do not hold together: {unsound}\n");
        sb.Append("\n### averages\n\n| windows | analysis | n | rooms | junction rooms | largest room % |\n|---|---|---|---|---|---|\n");
        string F1(double v) => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        foreach (string group in new[] { "grid", "home" }) foreach (string c in new[] { "off", "first", "now" })
            if (agg.TryGetValue(group + "\t" + c, out var a)) sb.Append($"| {group} | {(c == "off" ? "without the room model" : c == "first" ? "the first room model" : "now")} | {a[0]:0} | {F1(a[1] / a[0])} | {F1(a[2] / a[0])} | {F1(a[3] / a[0])} |\n");
        sb.Append("\n### time of one analysis (ms; 97x97 window, the block grid entry; mean of 200, best of 3 rounds)\n\n| window | walkable cells | off | on | on - off |\n|---|---|---|---|---|\n");
        const int Reps = 200; double sumOff = 0, sumOn = 0, maxOff = 0, maxOn = 0;
        foreach (var w in wins) { AIAreaRules.Analyze(w.at, w.grid, AIAreaRules.WindowRadius, false); AIAreaRules.Analyze(w.at, w.grid); }
        foreach (var w in wins)
        {
            double off = double.MaxValue, on = double.MaxValue; int cellsN = 0;
            for (int round = 0; round < 3; round++)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < Reps; i++) cellsN = AIAreaRules.Analyze(w.at, w.grid, AIAreaRules.WindowRadius, false).Cells; sw.Stop(); off = Math.Min(off, sw.Elapsed.TotalMilliseconds / Reps);
                sw.Restart(); for (int i = 0; i < Reps; i++) AIAreaRules.Analyze(w.at, w.grid); sw.Stop(); on = Math.Min(on, sw.Elapsed.TotalMilliseconds / Reps);
            }
            sumOff += off; sumOn += on; maxOff = Math.Max(maxOff, off); maxOn = Math.Max(maxOn, on);
            if (!w.name.StartsWith("grid-")) sb.Append(FormattableString.Invariant($"| {w.name} | {cellsN} | {off:0.000} | {on:0.000} | {on - off:+0.000;-0.000} |\n"));
        }
        if (wins.Count > 0) sb.Append(FormattableString.Invariant($"| **mean of {wins.Count}** | | {sumOff / wins.Count:0.000} | {sumOn / wins.Count:0.000} | {(sumOn - sumOff) / wins.Count:+0.000;-0.000} |\n| **largest** | | {maxOff:0.000} | {maxOn:0.000} | |\n"));
        Console.WriteLine(sb.ToString());
        Console.WriteLine($"ROOM-CHECK first = JS {sameJs} of {files.Count}; now = first {sameFirst} of {files.Count}; unsound {unsound}");
        return 0;
    }

    // ---- --room-track: a walk file of room-track.mjs — line 1 "label", then "m x y v" (a map cell seen: 1 walkable, 0 blocked,
    // - forgotten; every line is one map revision) and "p t x y" (the body's cell at a request). The analysis is run again as
    // AITravel.Areas does: when the map changed or the body is more than 8 cells from the last analysis centre.
    sealed class Walk
    {
        public string Name; public Func<AITravelRules.Cell, Dictionary<AITravelRules.Cell, bool>, AIAreaRules.Map> Run;
        public AreaTracker Tracker = new AreaTracker(); public AIAreaRules.Map Map, PrevMap; public Dictionary<int, int> Ids; public AITravelRules.Cell Centre, PrevCell; public int Rev = -1;
        public int Analyses, Samples, InRoom, Enters, Fake, FakeSameMap, PrevRev, Back, KeyKept, KeyPrev, LastRoom = -1, LastKeysRoom = -1, LastKeysAn = -1; public long SizeSum;
        public HashSet<int> Seen = new HashSet<int>(); public List<int> Hist = new List<int>(); public HashSet<string> LastKeys;
    }
    public static int Track(string dir)
    {
        var files = new List<string>(Directory.GetFiles(dir, "*.trk")); files.Sort(StringComparer.Ordinal);
        var sb = new StringBuilder();
        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file);
            var walks = new List<Walk>
            {
                new Walk { Name = "without the room model", Run = (at, map) => AIAreaRules.Analyze(at, c => map.TryGetValue(c, out bool v) ? v : (bool?)null, roomModel: false) },
                new Walk { Name = "the first room model (aa03fef9)", Run = (at, map) => PreFixRoomAnalyze.AnalyzeWith(at, c => map.TryGetValue(c, out bool v) ? v : (bool?)null, Isl, Join) },
                new Walk { Name = "now", Run = (at, map) => AIAreaRules.Analyze(at, c => map.TryGetValue(c, out bool v) ? v : (bool?)null) },
            };
            var cells = new Dictionary<AITravelRules.Cell, bool>(); int rev = 0, samples = 0, walked = 0; bool have = false; AITravelRules.Cell last = default;
            for (int li = 1; li < lines.Length; li++)
            {
                var f = lines[li].Split(' '); if (f.Length < 4) continue;
                if (f[0] == "m") { var c = C(int.Parse(f[1]), int.Parse(f[2])); rev++; if (f[3] == "-") cells.Remove(c); else cells[c] = f[3] == "1"; continue; }
                if (f[0] != "p") continue;
                var at = C(int.Parse(f[2]), int.Parse(f[3])); if (!cells.TryGetValue(at, out bool walkable) || !walkable) continue;
                samples++; if (have) walked += Math.Abs(at.X - last.X) + Math.Abs(at.Y - last.Y); last = at; have = true;
                foreach (var w in walks)
                {
                    bool far = w.Map == null || Math.Abs(at.X - w.Centre.X) + Math.Abs(at.Y - w.Centre.Y) > 8;
                    if (far || w.Rev != rev) { w.Map = w.Run(at, cells); w.Ids = w.Tracker.Assign(w.Map); w.Centre = at; w.Rev = rev; w.Analyses++; }
                    w.Samples++; var area = w.Map.AreaAt(at); if (area == null) continue;
                    int rid = w.Ids[area.Index]; w.InRoom++; w.Seen.Add(rid); w.SizeSum += area.Count;
                    if (w.LastRoom >= 0 && w.LastRoom != rid)
                    {
                        w.Enters++; w.Hist.Add(rid); if (w.Hist.Count >= 3 && w.Hist[w.Hist.Count - 1] == w.Hist[w.Hist.Count - 3]) w.Back++;
                        // the analysis the body stood in at the last sample read both cells as one room: the change is the analysis's
                        if (w.PrevMap != null) { int p0 = w.PrevMap.AreaIndex(w.PrevCell), p1 = w.PrevMap.AreaIndex(at); if (p0 >= 0 && p0 == p1) { w.Fake++; if (w.PrevRev == w.Rev) w.FakeSameMap++; } }
                    }
                    if (w.LastRoom < 0) w.Hist.Add(rid);
                    w.LastRoom = rid; w.PrevMap = w.Map; w.PrevCell = at; w.PrevRev = w.Rev;
                    var keys = new HashSet<string>();
                    foreach (var e in area.Exits) if (!(e.Kind == AIAreaRules.ExitKind.Connector && (e.Loop || e.DeadEnd))) keys.Add($"{e.Gate.X},{e.Gate.Y}:{e.GateOut}");
                    if (w.LastKeys != null && w.LastKeysRoom == rid && w.LastKeysAn != w.Analyses) foreach (var k in w.LastKeys) { w.KeyPrev++; if (keys.Contains(k)) w.KeyKept++; }
                    w.LastKeys = keys; w.LastKeysRoom = rid; w.LastKeysAn = w.Analyses;
                }
            }
            sb.Append($"\n### {lines[0]} — requests {samples}, cells walked {walked}\n\n| analysis | analyses | room changes | of those: the analysis's (the last analysis had both cells in one room) | of those: with the map unchanged (only the window moved) | straight back | room ids the body was in | ids given | mean cells of the body's room | exit keys kept in the same room |\n|---|---|---|---|---|---|---|---|---|---|\n");
            foreach (var w in walks)
                sb.Append(FormattableString.Invariant($"| {w.Name} | {w.Analyses} | {w.Enters} | {w.Fake} | {w.FakeSameMap} | {w.Back} | {w.Seen.Count} | {w.Tracker.NextId - 1} | {(double)w.SizeSum / Math.Max(1, w.InRoom):0.0} | {(w.KeyPrev == 0 ? "-" : FormattableString.Invariant($"{100.0 * w.KeyKept / w.KeyPrev:0.0}% ({w.KeyPrev})"))} |\n"));
        }
        Console.WriteLine(sb.ToString());
        Console.WriteLine($"ROOM-TRACK {files.Count} walks");
        return 0;
    }
}
