// PreFixRoomAnalyze — the area analysis with the room model as it was first committed (이동탐험 커밋 3, aa03fef9 / e8b0b676:
// AIAreaRules.Analyze of Core/AITravelRules.cs copied line for line; only the class around it and the entry are new). The
// same as the JS port the room model was measured with (room-measure/lib.js, 112 of 112 windows). Kept for the measuring
// tools only (--room-check, --room-track): what 검수 3 반영 changed (rooms cut by the window edge are not joined, the cells
// counted for the limit leave out the boundary cells) is read as the difference to this copy. Not to be edited.
using System;
using System.Collections.Generic;
using static AIAreaRules;

public static class PreFixRoomAnalyze
{
    public static Map AnalyzeWith(AITravelRules.Cell centre, Func<AITravelRules.Cell, bool?> state, int islandMax, int joinCells, int radius = WindowRadius)
    {
        int W = radius * 2 + 1, ox = centre.X - radius, oy = centre.Y - radius;
        var st = new sbyte[W * W];
        for (int iy = 0; iy < W; iy++) for (int ix = 0; ix < W; ix++) { bool? v = state(new AITravelRules.Cell(ox + ix, oy + iy)); st[iy * W + ix] = v == true ? (sbyte)1 : v == false ? (sbyte)0 : (sbyte)-1; }
        return Analyze(centre, st, radius, islandMax, joinCells);
    }
    private static Map Analyze(AITravelRules.Cell centre, sbyte[] st, int radius, int islandMax, int joinCells)
    {
        var map = new Map();
        int W = radius * 2 + 1, N = W * W, ox = centre.X - radius, oy = centre.Y - radius;
        map.Ox = ox; map.Oy = oy; map.W = W;
        int C0 = radius * W + radius;
        if (st[C0] != 1) return map;
        AITravelRules.Cell CellOf(int i) => new AITravelRules.Cell(ox + i % W, oy + i / W);
        var nb = new int[4];
        int Nb(int i) { int x = i % W, y = i / W, n = 0; if (x + 1 < W) nb[n++] = i + 1; if (x > 0) nb[n++] = i - 1; if (y + 1 < W) nb[n++] = i + W; if (y > 0) nb[n++] = i - W; return n; }
        bool UnknownNear(int i) { int x = i % W, y = i / W; if (x == 0 || y == 0 || x == W - 1 || y == W - 1) return true; return st[i + 1] == -1 || st[i - 1] == -1 || st[i + W] == -1 || st[i - W] == -1; }
        // 1. the walkable region connected to the character
        var walk = new bool[N]; var queue = new int[N]; int head = 0, tail = 0; var cells = new List<int>();
        walk[C0] = true; queue[tail++] = C0;
        while (head < tail) { int c = queue[head++]; cells.Add(c); int n = Nb(c); for (int k = 0; k < n; k++) { int m = nb[k]; if (!walk[m] && st[m] == 1) { walk[m] = true; queue[tail++] = m; } } }
        map.Cells = cells.Count;
        // 방 모델 B 섬 무시 (설계 1-4): blocked cells grouped over 8 directions; a group that touches no unknown cell (8 directions)
        // and no window edge and has at most islandMax cells is an island (a placed object, a pillar). Islands are free space
        // for the clearance below and nowhere else: they stay blocked for walking, the room's cells, its centre and its exits.
        bool[] island = null;
        if (islandMax > 0)
        {
            var seen = new bool[N]; var group = new List<int>();
            for (int s = 0; s < N; s++)
            {
                if (st[s] != 0 || seen[s]) continue;
                group.Clear(); group.Add(s); seen[s] = true; bool open = false;
                for (int h = 0; h < group.Count; h++)
                {
                    int i = group[h], x = i % W, y = i / W;
                    if (x == 0 || y == 0 || x == W - 1 || y == W - 1) open = true;
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0 || x + dx < 0 || y + dy < 0 || x + dx >= W || y + dy >= W) continue;
                        int m = i + dy * W + dx;
                        if (st[m] == -1) open = true; else if (st[m] == 0 && !seen[m]) { seen[m] = true; group.Add(m); }
                    }
                }
                if (open || group.Count > islandMax) continue;
                if (island == null) island = new bool[N];
                foreach (int i in group) island[i] = true;
            }
        }
        // 2. clearance: steps to the nearest blocked cell, minus one (unknown is not blocked)
        var clear = new int[N]; for (int i = 0; i < N; i++) clear[i] = int.MaxValue / 4;
        head = tail = 0;
        if (island == null)
        {
            foreach (int c in cells) { int n = Nb(c); for (int k = 0; k < n; k++) if (st[nb[k]] == 0) { clear[c] = 0; queue[tail++] = c; break; } }
            while (head < tail) { int c = queue[head++]; int n = Nb(c); for (int k = 0; k < n; k++) { int m = nb[k]; if (walk[m] && clear[m] > clear[c] + 1) { clear[m] = clear[c] + 1; queue[tail++] = m; } } }
        }
        else
        {
            // with islands: an island cell is no blocked cell beside a walkable one, and the search goes over island cells
            // (every cell is entered once at most — the distances only grow along the queue — so the queue of N cells holds)
            foreach (int c in cells) { int n = Nb(c); for (int k = 0; k < n; k++) if (st[nb[k]] == 0 && !island[nb[k]]) { clear[c] = 0; queue[tail++] = c; break; } }
            while (head < tail) { int c = queue[head++]; int n = Nb(c); for (int k = 0; k < n; k++) { int m = nb[k]; if ((walk[m] || island[m]) && clear[m] > clear[c] + 1) { clear[m] = clear[c] + 1; queue[tail++] = m; } } }
        }
        // 3. cores
        var core = new int[N]; for (int i = 0; i < N; i++) core[i] = -1; int cores = 0;
        foreach (int s in cells)
        {
            if (clear[s] < CoreClearance || core[s] >= 0) continue;
            head = tail = 0; core[s] = cores; queue[tail++] = s;
            while (head < tail) { int c = queue[head++]; int n = Nb(c); for (int k = 0; k < n; k++) { int m = nb[k]; if (walk[m] && core[m] < 0 && clear[m] >= CoreClearance) { core[m] = cores; queue[tail++] = m; } } }
            cores++;
        }
        // 4. each core claims the free space around it (budget = its clearance), largest budget first (bucket queue):
        // wall bumps and corners become the area's shape, not exits
        var label = new int[N]; var budget = new int[N]; for (int i = 0; i < N; i++) { label[i] = -1; budget[i] = -1; }
        int maxB = 0; foreach (int c in cells) if (core[c] >= 0) maxB = Math.Max(maxB, Math.Min(clear[c], W));
        var buckets = new List<int>[maxB + 1]; for (int b = 0; b <= maxB; b++) buckets[b] = new List<int>();
        foreach (int c in cells) if (core[c] >= 0) { int b = Math.Min(clear[c], W); label[c] = core[c]; budget[c] = b; buckets[b].Add(c); }
        for (int b = maxB; b > 0; b--)
            for (int j = 0; j < buckets[b].Count; j++)
            {
                int c = buckets[b][j]; if (budget[c] != b) continue;
                int n = Nb(c);
                for (int k = 0; k < n; k++) { int m = nb[k]; if (!walk[m] || budget[m] >= b - 1) continue; budget[m] = b - 1; label[m] = label[c]; buckets[b - 1].Add(m); }
            }
        // 5. cores joined by a wide opening are one area
        var parent = new int[cores]; for (int i = 0; i < cores; i++) parent[i] = i;
        int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        var contact = new Dictionary<long, int>();
        foreach (int c in cells)
        {
            if (label[c] < 0) continue; int n = Nb(c);
            for (int k = 0; k < n; k++) { int m = nb[k]; if (label[m] < 0 || label[m] == label[c]) continue; int a = Math.Min(label[c], label[m]), b2 = Math.Max(label[c], label[m]); long key = ((long)a << 32) | (uint)b2; contact.TryGetValue(key, out int cnt); contact[key] = cnt + 1; break; }
        }
        foreach (var kv in contact) if (kv.Value >= MergeContact * 2) parent[Find((int)(kv.Key >> 32))] = Find((int)(kv.Key & 0xffffffff));
        // 6. areas (index order by first cell in row-major order), small ones dissolved
        var areaOf = new int[N]; for (int i = 0; i < N; i++) areaOf[i] = -1;
        var size = new Dictionary<int, int>(); var first = new Dictionary<int, int>();
        foreach (int c in cells) if (label[c] >= 0) { int r = Find(label[c]); size.TryGetValue(r, out int z); size[r] = z + 1; if (!first.ContainsKey(r) || c < first[r]) first[r] = c; }
        var roots = new List<int>(size.Keys); roots.Sort((x, y) => first[x].CompareTo(first[y]));
        var rootArea = new Dictionary<int, int>();
        foreach (int r in roots) if (size[r] >= MinAreaCells) { rootArea[r] = map.Areas.Count; map.Areas.Add(new Area { Index = map.Areas.Count }); }
        foreach (int c in cells) if (label[c] >= 0 && rootArea.TryGetValue(Find(label[c]), out int a)) areaOf[c] = a;
        // 7. the rest: an area's own shape, corridor junctions (small areas) and connectors (flat arrays: no per-cell hashing)
        var connOf = new int[N]; var compOf = new int[N]; var openA = new int[N]; var pieceA = new int[N]; var clusterA = new int[N]; var uStamp = new int[N];
        for (int i = 0; i < N; i++) { connOf[i] = -1; compOf[i] = -1; pieceA[i] = -1; clusterA[i] = -1; uStamp[i] = -1; }
        var sortedCells = new List<int>(cells); sortedCells.Sort();
        int compCount = 0;
        var comp = new List<int>(); var touch = new Dictionary<int, int>();
        var pieceSize = new List<int>(); var pieceWay = new List<bool>(); var pieceCluster = new List<int>(); var pieceMulti = new List<bool>();
        var clusterStart = new List<int>(); var clusterCells = new List<int>();
        var areasNear = new List<int>(); var piecesNear = new List<int>();
        foreach (int s in sortedCells)
        {
            if (areaOf[s] >= 0 || compOf[s] >= 0) continue;
            int ci = compCount++; comp.Clear(); touch.Clear(); bool unknown = false;
            head = tail = 0; compOf[s] = ci; queue[tail++] = s;
            while (head < tail)
            {
                int c = queue[head++]; comp.Add(c); unknown |= UnknownNear(c); bool counted = false;
                int n = Nb(c);
                for (int k = 0; k < n; k++)
                {
                    int m = nb[k];
                    if (areaOf[m] >= 0) { if (!counted) { touch.TryGetValue(areaOf[m], out int t); touch[areaOf[m]] = t + 1; counted = true; } }
                    else if (walk[m] && compOf[m] < 0) { compOf[m] = ci; queue[tail++] = m; }
                }
            }
            // part of one area's shape: a small dead pocket, or a wide continuation (opening at least MergeContact)
            if (touch.Count == 1)
            {
                int only = -1, len = 0; foreach (var kv in touch) { only = kv.Key; len = kv.Value; }
                if ((!unknown && comp.Count <= PocketCells) || len >= MergeContact) { foreach (int c in comp) areaOf[c] = only; continue; }
            }
            comp.Sort();
            foreach (int c in comp) { int o = 0, n = Nb(c); for (int k = 0; k < n; k++) { int m = nb[k]; if (compOf[m] == ci || areaOf[m] >= 0) o++; } openA[c] = o; }
            // corridor pieces (cells with fewer than three ways) and branching clusters (three or more)
            pieceSize.Clear(); pieceWay.Clear(); pieceCluster.Clear(); pieceMulti.Clear();
            foreach (int c0 in comp)
            {
                if (openA[c0] >= 3 || pieceA[c0] >= 0) continue;
                int p = pieceSize.Count; int sz = 0; bool way = false;
                head = tail = 0; pieceA[c0] = p; queue[tail++] = c0;
                while (head < tail)
                {
                    int c = queue[head++]; sz++; way |= UnknownNear(c); int n = Nb(c);
                    for (int k = 0; k < n; k++) { int m = nb[k]; if (areaOf[m] >= 0) way = true; else if (compOf[m] == ci && openA[m] < 3 && pieceA[m] < 0) { pieceA[m] = p; queue[tail++] = m; } }
                }
                pieceSize.Add(sz); pieceWay.Add(way); pieceCluster.Add(-1); pieceMulti.Add(false);
            }
            clusterStart.Clear(); clusterCells.Clear();
            foreach (int c0 in comp)
            {
                if (openA[c0] < 3 || clusterA[c0] >= 0) continue;
                int q = clusterStart.Count; clusterStart.Add(clusterCells.Count);
                head = tail = 0; clusterA[c0] = q; queue[tail++] = c0;
                while (head < tail)
                {
                    int c = queue[head++]; clusterCells.Add(c); int n = Nb(c);
                    for (int k = 0; k < n; k++)
                    {
                        int m = nb[k];
                        if (compOf[m] == ci && openA[m] >= 3 && clusterA[m] < 0) { clusterA[m] = q; queue[tail++] = m; }
                        else if (compOf[m] == ci && pieceA[m] >= 0) { int pp = pieceA[m]; if (pieceCluster[pp] < 0) pieceCluster[pp] = q; else if (pieceCluster[pp] != q) pieceMulti[pp] = true; }
                    }
                }
            }
            bool Niche(int p) => !pieceWay[p] && pieceSize[p] <= NicheCells && !pieceMulti[p];
            for (int q = 0; q < clusterStart.Count; q++)
            {
                int from = clusterStart[q], to = q + 1 < clusterStart.Count ? clusterStart[q + 1] : clusterCells.Count;
                // ways out of this branching spot: neighbouring areas, corridor arms (not niches), separate unknown edges
                areasNear.Clear(); piecesNear.Clear(); int unknownGroups = 0;
                for (int j = from; j < to; j++)
                {
                    int c = clusterCells[j], n = Nb(c);
                    for (int k = 0; k < n; k++)
                    {
                        int m = nb[k];
                        if (areaOf[m] >= 0) { if (!areasNear.Contains(areaOf[m])) areasNear.Add(areaOf[m]); }
                        else if (compOf[m] == ci && pieceA[m] >= 0 && !piecesNear.Contains(pieceA[m])) piecesNear.Add(pieceA[m]);
                    }
                    if (!UnknownNear(c) || uStamp[c] == q) continue;
                    unknownGroups++; head = tail = 0; uStamp[c] = q; queue[tail++] = c;
                    while (head < tail) { int x = queue[head++]; int nn = Nb(x); for (int k = 0; k < nn; k++) { int m = nb[k]; if (compOf[m] == ci && clusterA[m] == q && uStamp[m] != q && UnknownNear(m)) { uStamp[m] = q; queue[tail++] = m; } } }
                }
                int leads = areasNear.Count + unknownGroups;
                foreach (int pp in piecesNear) if (!Niche(pp)) leads++;
                if (leads < 3) continue;
                var area = new Area { Index = map.Areas.Count, Junction = true }; map.Areas.Add(area);
                for (int j = from; j < to; j++) areaOf[clusterCells[j]] = area.Index;
                foreach (int pp in piecesNear) if (Niche(pp)) foreach (int c in comp) if (pieceA[c] == pp) areaOf[c] = area.Index;
            }
            // connectors: the comp cells not taken by a junction, as connected pieces
            foreach (int s2 in comp)
            {
                if (areaOf[s2] >= 0 || connOf[s2] >= 0) continue;
                var conn = new Connector { Index = map.Connectors.Count }; map.Connectors.Add(conn);
                head = tail = 0; connOf[s2] = conn.Index; queue[tail++] = s2;
                while (head < tail)
                {
                    int c = queue[head++]; var cc = CellOf(c); conn.Cells.Add(cc); if (UnknownNear(c)) conn.Edge.Add(cc);
                    int n = Nb(c);
                    for (int k = 0; k < n; k++)
                    {
                        int m = nb[k];
                        if (areaOf[m] >= 0) { conn.Areas.Add(areaOf[m]); conn.Openings.Add(new Opening { Inside = cc, Outside = CellOf(m), Area = areaOf[m] }); }
                        else if (compOf[m] == ci && connOf[m] < 0) { connOf[m] = conn.Index; queue[tail++] = m; }
                    }
                }
            }
        }
        // 방 모델 F 크기 상한 묶기 (설계 1-4): rooms (not corridor junctions: FollowOn leans on those) that touch — a walkable
        // cell with a 4-neighbour in the other room, one cell wide is enough — are joined, the pair with the fewest cells
        // together first (ties: the smaller lower index, then the smaller higher one), while that sum is at most joinCells.
        // A joined room keeps the lowest index of its members; the indexes are then made gapless again and written to
        // areaOf, map.Areas and the connectors' Areas / Openings. The core cells stay the cores they were.
        if (joinCells > 0 && map.Areas.Count > 1)
        {
            int A0 = map.Areas.Count; var cnt = new int[A0];
            foreach (int c in cells) if (areaOf[c] >= 0) cnt[areaOf[c]]++;
            var pairs = new List<long>(); var pairSet = new HashSet<long>();
            foreach (int c in sortedCells)
            {
                int a = areaOf[c]; if (a < 0 || map.Areas[a].Junction) continue; int n = Nb(c);
                for (int k = 0; k < n; k++) { int b = areaOf[nb[k]]; if (b <= a || map.Areas[b].Junction) continue; long key = ((long)a << 32) | (uint)b; if (pairSet.Add(key)) pairs.Add(key); }
            }
            if (pairs.Count > 0)
            {
                var gp = new int[A0]; for (int i = 0; i < A0; i++) gp[i] = i;
                int Gf(int i) { while (gp[i] != i) i = gp[i] = gp[gp[i]]; return i; }
                bool joined = false;
                for (; ; )
                {
                    int bx = -1, by = -1, bs = int.MaxValue;
                    foreach (long key in pairs)
                    {
                        int x = Gf((int)(key >> 32)), y = Gf((int)(key & 0xffffffff)); if (x == y) continue;
                        if (x > y) { int t = x; x = y; y = t; }
                        int sum = cnt[x] + cnt[y];
                        if (sum < bs || sum == bs && (x < bx || x == bx && y < by)) { bs = sum; bx = x; by = y; }
                    }
                    if (bx < 0 || bs > joinCells) break;   // the smallest pair is over the limit: so is every other
                    gp[by] = bx; cnt[bx] = bs; joined = true;
                }
                if (joined)
                {
                    var renum = new int[A0]; var kept = new List<Area>();
                    for (int a = 0; a < A0; a++) if (Gf(a) == a) { renum[a] = kept.Count; map.Areas[a].Index = kept.Count; kept.Add(map.Areas[a]); }
                    for (int a = 0; a < A0; a++) renum[a] = renum[Gf(a)];
                    map.Areas.Clear(); map.Areas.AddRange(kept);
                    foreach (int c in cells) if (areaOf[c] >= 0) areaOf[c] = renum[areaOf[c]];
                    var old = new List<int>();
                    foreach (var conn in map.Connectors)
                    {
                        old.Clear(); old.AddRange(conn.Areas); conn.Areas.Clear(); foreach (int a in old) conn.Areas.Add(renum[a]);
                        for (int i = 0; i < conn.Openings.Count; i++) { var o = conn.Openings[i]; o.Area = renum[o.Area]; conn.Openings[i] = o; }
                    }
                }
            }
        }
        // materialise areas (counts, core flags and the centre: the core cell nearest the centroid, row-major on ties)
        var coreGrid = new bool[N]; int AN = map.Areas.Count; var sumX = new long[AN]; var sumY = new long[AN]; var cellsOf = new int[AN];
        foreach (int c in sortedCells)
        {
            int a = areaOf[c]; if (a < 0) continue;
            cellsOf[a]++; sumX[a] += c % W; sumY[a] += c / W;
            if (core[c] >= 0 || map.Areas[a].Junction) coreGrid[c] = true;
        }
        map.AreaGrid = areaOf; map.ConnectorGrid = connOf; map.CoreGrid = coreGrid;
        var bestD = new int[AN]; var bestI = new int[AN]; var bestCore = new bool[AN];
        for (int a = 0; a < AN; a++) { bestD[a] = int.MaxValue; bestI[a] = -1; map.Areas[a].Owner = map; map.Areas[a].Count = cellsOf[a]; }
        foreach (int c in sortedCells)
        {
            int a = areaOf[c]; if (a < 0) continue;
            int d = (int)(Math.Abs(c % W - Math.Round((double)sumX[a] / cellsOf[a])) + Math.Abs(c / W - Math.Round((double)sumY[a] / cellsOf[a])));
            if (coreGrid[c] && !bestCore[a] || coreGrid[c] == bestCore[a] && d < bestD[a]) { bestD[a] = d; bestI[a] = c; bestCore[a] = coreGrid[c]; }
        }
        for (int a = 0; a < AN; a++) map.Areas[a].Centre = CellOf(bestI[a]);
        // 8. exits of each area: one per connector mouth, per neighbouring area and per frontier sector (user decision 5)
        foreach (int c in sortedCells)
        {
            int a = areaOf[c]; if (a < 0) continue; var area = map.Areas[a]; var cc = CellOf(c); int n = Nb(c);
            for (int k = 0; k < n; k++)
            {
                int m = nb[k]; int dir = m == c + 1 ? 0 : m == c - 1 ? 1 : m == c + W ? 2 : 3;
                if (connOf[m] >= 0) KeepExit(area, ExitKind.Connector, connOf[m], CellOf(m), dir);
                else if (areaOf[m] >= 0 && areaOf[m] != a) KeepExit(area, ExitKind.Contact, areaOf[m], CellOf(m), dir);
                else if (st[m] == -1) KeepExit(area, ExitKind.Frontier, SectorOf(area.Centre, cc), cc, dir);
            }
            if (n < 4)   // the window edge
            {
                int x = c % W, y = c / W;
                KeepExit(area, ExitKind.Frontier, SectorOf(area.Centre, cc), cc, x == W - 1 ? 0 : x == 0 ? 1 : y == W - 1 ? 2 : 3);
            }
        }
        foreach (var area in map.Areas)
        {
            foreach (var e in area.Exits)
            {
                if (e.Kind != ExitKind.Frontier) e.Sector = SectorOf(area.Centre, e.Gate);
                if (e.Kind == ExitKind.Connector)
                {
                    var conn = map.Connectors[e.Connector]; foreach (int o in conn.Areas) if (o != area.Index) { e.ToArea = o; break; }
                    e.Loop = area.ExitIndex[Key(ExitKind.Connector, e.Connector)].Count > 1;
                    e.Unexplored = conn.Unknown; e.DeadEnd = e.ToArea < 0 && !conn.Unknown && !e.Loop;
                }
            }
            area.Exits.Sort((x, y) => x.Sector != y.Sector ? x.Sector.CompareTo(y.Sector) : x.Kind != y.Kind ? x.Kind.CompareTo(y.Kind) : Order(x.Gate, y.Gate));
        }
        return map;
    }
    private static int Order(AITravelRules.Cell a, AITravelRules.Cell b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X);
    // The gate of an exit is its cell nearest the area centre; every candidate cell is kept in Mouth.
    private static long Key(ExitKind kind, int key) => ((long)kind << 40) | (uint)key;
    private static void KeepExit(Area area, ExitKind kind, int key, AITravelRules.Cell gate, int dir)
    {
        long k = Key(kind, key);
        if (!area.ExitIndex.TryGetValue(k, out var list)) area.ExitIndex[k] = list = new List<AreaExit>();
        foreach (var e in list)
        {
            // one connector meeting this area at two separate mouths (a corridor looping back) is two exits
            if (kind == ExitKind.Connector && !e.Near(gate, 2)) continue;
            if (!e.MouthSet.Add(gate)) return;
            e.Mouth.Add(gate); e.MouthOut.Add(dir);
            int d = Dist(gate, area.Centre), old = Dist(e.Gate, area.Centre);
            if (d < old || d == old && Order(gate, e.Gate) < 0) { e.Gate = gate; e.GateOut = dir; }
            return;
        }
        var exit = new AreaExit { Kind = kind, Gate = gate, GateOut = dir, Connector = kind == ExitKind.Connector ? key : -1, ToArea = kind == ExitKind.Contact ? key : -1, Sector = kind == ExitKind.Frontier ? key : 0, Unexplored = kind == ExitKind.Frontier };
        exit.Mouth.Add(gate); exit.MouthOut.Add(dir); exit.MouthSet.Add(gate); area.Exits.Add(exit); list.Add(exit);
    }
}
