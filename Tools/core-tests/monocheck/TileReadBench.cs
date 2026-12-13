// TileReadBench.cs — the real AITileReader source (cut from AITileReader.cs by tileread.sh) on a synthetic sub map
// world (TileReadStubs.cs), Unity-free, on Unity's Mono. Two parts:
//  1. Facts: every reader answer (Layers, Top, Walkable, HasWall with ore, and the ReadFact-shaped read the tunnel
//     planner does) is checked against an oracle that runs the original algorithm on the raw layer arrays, and hashed.
//     The DIGEST and CELL lines must be byte-identical between the old reader (047aaa47) and the new one
//     (tileread.sh --compare). Includes a reader kept across "frames" while systems rewrite bits, reallocate buffers,
//     add / destroy sub maps and drop buffers (with the version bumps the real world makes); a stale buffer read throws.
//  2. Cost: ms per 1000 cells and EntityManager calls per 1000 cells for the search step (a reader per step), the end
//     validation (a reader per 32 cells, as PlanBatch.StepValidation) and the frontier search shape.
//  3. 칸 읽기 빠른 길 2 (tileread2-impl-1.md): the other per-cell callers' read patterns (the observation's cell loop, the
//     scene warm-up's layer list, DoorWall, IsImmune, IsDug, IsWatered, the farm's fill) against the same oracle; in the
//     new build (CALLERS2) also against their old pattern on the same reader, and their copies against the real files
//     (TILEREAD_SRC). --compare 18a92c58 holds the old callers on the old reader and the new ones on the new reader
//     to the same DIGEST lines. Negative checks show the oracle tells wrong readings of the same shape apart.
//  4. 칸 읽기 빠른 길 3 (tileread3-impl.md): the callers left (RootSkill.IsRoot, JudgeDigs' hits, PlacedAt / LayersOn) the
//     same way (CALLERS3: the reader has AITileReadWatch; --compare f1e55448), and in the new build the TEST ONLY watch
//     (silent while the world changes as the cache allows, one TILEREAD STALE line and a fresh read when it does not;
//     off: no call) and the per-world query disposed when another world is read.
// Exit code = failed checks.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using PugTilemap;

static class TileReadBench
{
    static int _fail;
    static void Check(bool ok, string what) { if (!ok) { _fail++; Console.WriteLine("FAIL " + what); } }

    // ---------------------------------------------------------------- synthetic world
    sealed class Sim
    {
        public readonly World W = new World();
        public readonly Dictionary<int2, Entity> Reg = new Dictionary<int2, Entity>();
        public readonly System.Random R;
        int _next = 1;
        public Sim(int seed)
        {
            R = new System.Random(seed);
            W.D.Singletons[typeof(SubMapRegistry)] = new SubMapRegistry { IndexToEntity = new NativeParallelHashMap<int2, Entity> { D = Reg } };
            for (int kx = -4; kx <= 3; kx++)
                for (int ky = -4; ky <= 3; ky++)
                {
                    var key = new int2(kx, ky);
                    int roll = R.Next(100);
                    if (roll < 8) continue;                                   // not in the registry (unloaded)
                    var e = new Entity { Index = _next++, Version = 1 };
                    Reg[key] = e;
                    if (roll < 12) continue;                                  // registered, entity gone
                    W.D.Alive.Add(e);
                    if (roll < 16) { W.D.Buffers[e] = null; continue; }       // alive, no layer buffer
                    W.D.Buffers[e] = MakeStore();
                }
        }
        public BufferStore<SubMapLayerBuffer> MakeStore()
        {
            var s = new BufferStore<SubMapLayerBuffer>();
            int n = R.Next(0, 13);   // 0..12 layers (0: a loaded sub map with nothing set)
            var items = new SubMapLayerBuffer[n];
            for (int i = 0; i < n; i++) items[i] = RandomLayer();
            s.Items = items;
            return s;
        }
        public SubMapLayerBuffer RandomLayer()
        {
            var types = (TileType[])Enum.GetValues(typeof(TileType));
            var l = new SubMapLayer { layer = new TileCD { tileType = types[R.Next(types.Length)], tileset = R.Next(0, 6) } };
            int density = new[] { 2, 10, 50, 90 }[R.Next(4)];
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) if (R.Next(100) < density) l.Set(x, y);
            return new SubMapLayerBuffer { data = l };
        }
        public BufferStore<SubMapLayerBuffer> Store(int2 key) =>
            Reg.TryGetValue(key, out var e) && W.D.Alive.Contains(e) && W.D.Buffers.TryGetValue(e, out var b) ? b as BufferStore<SubMapLayerBuffer> : null;

        // what the world does between frames, with the versions the real one bumps
        public string Mutate()
        {
            var keys = new List<int2>(Reg.Keys);
            var key = keys[R.Next(keys.Count)];
            var st = Store(key);
            int kind = R.Next(6);
            if (kind <= 1 && st != null && st.Items.Length > 0)
            {   // a system rewrites bits in place (tile mined / placed)
                for (int k = 0; k < 200; k++)
                {
                    ref var l = ref st.Items[R.Next(st.Items.Length)].data;
                    int x = R.Next(64), y = R.Next(64);
                    if (R.Next(2) == 0) l.Set(x, y); else l.Unset(x, y);
                }
                W.D.GlobalSystemVersion++;
                return "bits";
            }
            if (kind == 2 && st != null)
            {   // a system adds a layer: the buffer grows past its capacity (new storage)
                var items = new SubMapLayerBuffer[st.Items.Length + 1];
                Array.Copy(st.Items, items, st.Items.Length);
                items[items.Length - 1] = RandomLayer();
                st.Realloc(); st.Items = items;
                W.D.GlobalSystemVersion++;
                return "grow";
            }
            if (kind == 3 && Reg.TryGetValue(key, out var dead) && W.D.Alive.Contains(dead))
            {   // the sub map entity is destroyed (structural) and a new one made for the key
                W.D.Alive.Remove(dead);
                if (W.D.Buffers.TryGetValue(dead, out var b) && b is BufferStore<SubMapLayerBuffer> ds) ds.Dead = true;
                var e = new Entity { Index = _next++, Version = 1 };
                Reg[key] = e; W.D.Alive.Add(e); W.D.Buffers[e] = MakeStore();
                W.D.EntityOrderVersion++; W.D.GlobalSystemVersion++;
                return "recreate";
            }
            if (kind == 4 && st != null)
            {   // the layer buffer component is removed (structural)
                st.Dead = true;
                W.D.Buffers[Reg[key]] = null;
                W.D.EntityOrderVersion++; W.D.GlobalSystemVersion++;
                return "unbuffer";
            }
            // a system ran and touched nothing of the tile map
            W.D.GlobalSystemVersion++;
            return "idle";
        }

        // ------------------------------------------------ oracle: the original algorithm on the raw arrays
        public List<TileCD> Layers(int2 p)
        {
            var list = new List<TileCD>();
            int2 key = new int2(p.x >> 6, p.y >> 6);
            var st = Store(key);
            if (st != null)
            {
                int lx = p.x - key.x * 64, ly = p.y - key.y * 64;
                foreach (var b in st.Items) { var l = b.data; if (l.GetByRef(lx, ly)) list.Add(l.layer); }
            }
            if (list.Count == 0) list.Add(TileAccessor.DefaultTile);
            return list;
        }
    }

    static string Fmt(List<TileCD> l) { var sb = new StringBuilder(); foreach (var t in l) sb.Append(t.tileType).Append('/').Append(t.tileset).Append(' '); return sb.ToString(); }

    // ---------------------------------------------------------------- the readings
    struct Fact { public bool Wall, Walkable, Root; public int Ts; public TileCD Top; public bool Ore; public int OreTs; }

    // all public answers of the reader for one cell, as text
    static string All(AITileReader tr, int2 p)
    {
        var layers = tr.Layers(p);
        var top = tr.Top(p);
        bool walk = tr.Walkable(p);
        bool wall = tr.HasWall(p, out TileCD w, out bool ore, out int oreTs);
        return $"{p.x},{p.y} [{Fmt(layers)}] top={top} walk={walk} wall={wall}:{w} ore={ore}:{oreTs}";
    }
    static string Oracle(Sim s, int2 p)
    {
        var layers = s.Layers(p);
        TileCD best = default;
        foreach (var t in layers) if (t.tileType.GetSurfacePriority() > best.tileType.GetSurfacePriority()) best = t;
        TileCD w = default; bool wall = false, ore = false; int oreTs = -1;
        foreach (var t in layers) { if (t.tileType == TileType.wall) { w = t; wall = true; } if (t.tileType == TileType.ore) { ore = true; oreTs = t.tileset; } }
        return $"{p.x},{p.y} [{Fmt(layers)}] top={best} walk={best.tileType.IsWalkableTile()} wall={wall}:{w} ore={ore}:{oreTs}";
    }

    // PlanBatch.ReadFact's tile part: the old reads (HasWall, then Walkable, then the first big root in Layers) or the
    // one-pass Read the tunnel planner now does
    static Fact ReadFactTiles(AITileReader tr, int2 t)
    {
        var f = new Fact();
#if NEWREADER
        tr.Read(t, out var cell);
        f.Wall = cell.HasWall;
        if (f.Wall) { f.Ts = cell.Wall.tileset; return f; }
        f.Walkable = cell.Walkable;
        if (!f.Walkable && cell.HasRoot) { f.Root = true; f.Ts = cell.Root.tileset; }
        return f;
#else
        f.Wall = tr.HasWall(t, out TileCD w, out _, out _);
        if (f.Wall) { f.Ts = w.tileset; return f; }
        f.Walkable = tr.Walkable(t);
        if (!f.Walkable)
            foreach (var layer in tr.Layers(t)) { if (layer.tileType != TileType.bigRoot) continue; f.Root = true; f.Ts = layer.tileset; break; }
        return f;
#endif
    }
    static Fact OracleFact(Sim s, int2 t)
    {
        var f = new Fact();
        var layers = s.Layers(t);
        foreach (var l in layers) if (l.tileType == TileType.wall) { f.Wall = true; f.Ts = l.tileset; }
        if (f.Wall) return f;
        TileCD best = default;
        foreach (var l in layers) if (l.tileType.GetSurfacePriority() > best.tileType.GetSurfacePriority()) best = l;
        f.Walkable = best.tileType.IsWalkableTile();
        if (!f.Walkable) foreach (var l in layers) if (l.tileType == TileType.bigRoot) { f.Root = true; f.Ts = l.tileset; break; }
        return f;
    }
    static string FmtFact(Fact f) => $"wall={f.Wall} walk={f.Walkable} root={f.Root} ts={f.Ts}";

    // FrontierJob.Cost's tile part
    static int FrontierTiles(AITileReader tr, int2 t)
    {
#if NEWREADER
        tr.Read(t, out var cell);
        if (cell.HasWall) return 100 + cell.Wall.tileset;
        return cell.Walkable ? 1 : -1;
#else
        if (tr.HasWall(t, out TileCD w, out _, out _)) return 100 + w.tileset;
        return tr.Walkable(t) ? 1 : -1;
#endif
    }

    // ---------------------------------------------------------------- 칸 읽기 빠른 길 2: the other per-cell callers
    // Old*: the read pattern of each caller as in base-20261114 18a92c58 (Layers / HasWall / Walkable / Top, a reader per
    // water tile). New* (CALLERS2: the reader has Read(p, out Cell, List)): the pattern as the callers read now. Both are
    // copies of the callers' lines; the source check (TILEREAD_SRC) holds the New lines to the real files.
    sealed class Obs   // AIObservation's tile part
    {
        public readonly List<(int2, int)> rootTiles = new List<(int2, int)>();
        public List<(int2, int, int)> grid; public List<(int, int)> gridLayers;
        public readonly List<(int2 p, int tileset, bool ore, int oreTileset)> wallTiles = new List<(int2, int, bool, int)>();
        public int walls, ores, walkable;
        public Obs(bool withGrid) { if (withGrid) { grid = new List<(int2, int, int)>(); gridLayers = new List<(int, int)>(); } }
        public void Clear() { rootTiles.Clear(); grid?.Clear(); gridLayers?.Clear(); wallTiles.Clear(); walls = ores = walkable = 0; }
        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append("walls=").Append(walls).Append(" ores=").Append(ores).Append(" walkable=").Append(walkable).Append(" roots=");
            foreach (var r in rootTiles) sb.Append(r.Item1.x).Append(',').Append(r.Item1.y).Append(':').Append(r.Item2).Append(' ');
            sb.Append(" wallTiles=");
            foreach (var w in wallTiles) sb.Append(w.p.x).Append(',').Append(w.p.y).Append(':').Append(w.tileset).Append(w.ore ? "o" : "-").Append(w.oreTileset).Append(' ');
            if (grid != null)
            {
                sb.Append(" grid=");
                foreach (var g in grid) sb.Append(g.Item1.x).Append(',').Append(g.Item1.y).Append('@').Append(g.Item2).Append('+').Append(g.Item3).Append(' ');
                sb.Append(" layers=");
                foreach (var l in gridLayers) sb.Append(l.Item1).Append('/').Append(l.Item2).Append(' ');
            }
            return sb.ToString();
        }
    }
    // AIObservation.TakeImpl, the body of the cell loop (18a92c58 AIObservation.cs:93-105)
    static void OldObserveCell(AITileReader tr, int2 p, Obs o)
    {
        int gs = o.gridLayers?.Count ?? 0;
        foreach (var layer in tr.Layers(p))
        {
            if (layer.tileType == TileType.bigRoot) o.rootTiles.Add((p, layer.tileset));
            o.gridLayers?.Add(((int)layer.tileType, layer.tileset));
        }
        o.grid?.Add((p, gs, o.gridLayers.Count - gs));
        if (tr.HasWall(p, out TileCD wall, out bool ore, out int oreTs))
        {
            o.walls++;
            if (ore) o.ores++;
            o.wallTiles.Add((p, wall.tileset, ore, oreTs));
        }
        else if (tr.Walkable(p)) o.walkable++;
    }
    // AIWState.WarmTiles, one cell (18a92c58 AIWState.cs:406-407)
    static void OldWarmCell(AITileReader tr, int2 p, List<(int type, int set)> layers)
    {
        layers.Clear();
        foreach (var l in tr.Layers(p)) layers.Add(((int)l.tileType, l.tileset));
    }
    static bool OldDoorWall(AITileReader tr, int2 u) => tr.HasWall(u, out _, out _, out _) || tr.Layers(u).Exists(l => l.tileType == TileType.fence);   // AIEdge.Guard.cs:445
    static bool OldIsImmune(AITileReader tr, int2 t)   // AIPlace.cs AIPlaceSpot.IsImmune
    {
        foreach (var l in tr.Layers(t)) if (l.tileType == TileType.immune) return true;
        return false;
    }
    static bool OldIsDug(AITileReader tr, int2 t)   // AIFarm.IsDug
    {
        foreach (var l in tr.Layers(t)) if (l.tileType == TileType.dugUpGround || l.tileType == TileType.wateredGround) return true;
        return false;
    }
    static bool OldIsWatered(AITileReader tr, int2 t)   // AIFarm.IsWatered
    {
        foreach (var l in tr.Layers(t)) if (l.tileType == TileType.wateredGround) return true;
        return false;
    }
    // unchanged helpers both use (AIFarm.IsWater, AIPlaceSpot.IsLava)
    static bool IsWater(AITileReader tr, int2 t) { var top = tr.Top(t); return top.tileType == TileType.water && top.tileset != 3; }
    static bool IsLava(AITileReader tr, int2 t) { var top = tr.Top(t); return top.tileType == TileType.water && top.tileset == 3; }
    // AIFarm.Eligible "fill": a new reader per water tile
    static void OldFill(World w, List<int2> water, List<int2> tiles) { foreach (var t in water) if (IsWater(new AITileReader(w), t)) tiles.Add(t); }
#if CALLERS2
    static void NewObserveCell(AITileReader tr, int2 p, Obs o, List<TileCD> cellLayers)
    {
        int gs = o.gridLayers?.Count ?? 0;
        cellLayers.Clear();
        tr.Read(p, out var cell, cellLayers);
        foreach (var layer in cellLayers)
        {
            if (layer.tileType == TileType.bigRoot) o.rootTiles.Add((p, layer.tileset));
            o.gridLayers?.Add(((int)layer.tileType, layer.tileset));
        }
        o.grid?.Add((p, gs, o.gridLayers.Count - gs));
        if (cell.HasWall)
        {
            o.walls++;
            if (cell.HasOre) o.ores++;
            o.wallTiles.Add((p, cell.Wall.tileset, cell.HasOre, cell.OreTileset));
        }
        else if (cell.Walkable) o.walkable++;
    }
    static void NewWarmCell(AITileReader tr, int2 p, List<(int type, int set)> layers, List<TileCD> _warmTiles)
    {
        layers.Clear();
        var tiles = _warmTiles; tiles.Clear();
        tr.Read(p, out _, tiles);
        foreach (var l in tiles) layers.Add(((int)l.tileType, l.tileset));
    }
    static bool NewDoorWall(AITileReader tr, int2 u) { tr.Read(u, out var c); return c.HasWall || c.HasFence; }
    static bool NewIsImmune(AITileReader tr, int2 t) { tr.Read(t, out var c); return c.HasImmune; }
    static bool NewIsDug(AITileReader tr, int2 t) { tr.Read(t, out var c); return c.HasDug; }
    static bool NewIsWatered(AITileReader tr, int2 t) { tr.Read(t, out var c); return c.HasWatered; }
    static void NewFill(World w, List<int2> water, List<int2> tiles) { var wet = new AITileReader(w); foreach (var t in water) if (IsWater(wet, t)) tiles.Add(t); }
    // the lines the real callers must hold (file, text); a caller edited away from its copy here fails the check
    static readonly (string file, string text)[] CallerLines =
    {
        ("AIObservation.cs", "var cellLayers = new List<TileCD>(8);"),
        ("AIObservation.cs", "                    cellLayers.Clear();\n                    tr.Read(p, out var cell, cellLayers);\n                    foreach (var layer in cellLayers)\n                    {\n                        if (layer.tileType == TileType.bigRoot) o.rootTiles.Add((p, layer.tileset));\n                        o.gridLayers?.Add(((int)layer.tileType, layer.tileset));\n                    }\n                    o.grid?.Add((p, gs, o.gridLayers.Count - gs));\n                    if (cell.HasWall)\n                    {\n                        o.walls++;\n                        if (cell.HasOre) o.ores++;\n                        o.wallTiles.Add((p, cell.Wall.tileset, cell.HasOre, cell.OreTileset));\n                    }\n                    else if (cell.Walkable) o.walkable++;"),
        ("AIWState.cs", "                layers.Clear();\n                var tiles = _warmTiles; tiles.Clear();\n                w.TR.Read(p, out _, tiles);"),
        ("AIWState.cs", "                foreach (var l in tiles) layers.Add(((int)l.tileType, l.tileset));\n                AIWTiles.SetLayers(x, z, layers, 0, layers.Count);"),
        ("AIEdge.Guard.cs", "internal static bool DoorWall(AITileReader tr, int2 u) { tr.Read(u, out var c); return c.HasWall || c.HasFence; }"),
        ("AIPlace.cs", "public static bool IsImmune(AITileReader tr, int2 t) { tr.Read(t, out var c); return c.HasImmune; }"),
        ("AIFarm.cs", "public static bool IsDug(AITileReader tr, int2 t) { tr.Read(t, out var c); return c.HasDug; }"),
        ("AIFarm.cs", "public static bool IsWatered(AITileReader tr, int2 t) { tr.Read(t, out var c); return c.HasWatered; }"),
        ("AIFarm.cs", "var wet = new AITileReader(w);"),
        ("AIFarm.cs", "case \"fill\": foreach (var t in S.water.Keys) if (AIVision.CanSee(me, t) && IsWater(wet, t)) tiles.Add(t); break;"),   // farmdefect 7: Eligible takes the body position (me)
        ("AIFarm.cs", "    public static bool IsWater(AITileReader tr, int2 t)\n    {\n        var top = tr.Top(t);\n        return top.tileType == TileType.water && top.tileset != 3;\n    }"),
        ("AIPlace.cs", "public static bool IsLava(AITileReader tr, int2 t) { var top = tr.Top(t); return top.tileType == TileType.water && top.tileset == 3; }"),
    };
#endif
    // what the caller reads now: New* when the reader has the list Read, else Old* (the --compare old side)
    static readonly List<TileCD> _scratch = new List<TileCD>(8);
    static void ObserveCell(AITileReader tr, int2 p, Obs o)
    {
#if CALLERS2
        NewObserveCell(tr, p, o, _scratch);
#else
        OldObserveCell(tr, p, o);
#endif
    }
    static void WarmCell(AITileReader tr, int2 p, List<(int type, int set)> layers)
    {
#if CALLERS2
        NewWarmCell(tr, p, layers, _scratch);
#else
        OldWarmCell(tr, p, layers);
#endif
    }
#if CALLERS2
    static bool DoorWall(AITileReader tr, int2 u) => NewDoorWall(tr, u);
    static bool IsImmune(AITileReader tr, int2 t) => NewIsImmune(tr, t);
    static bool IsDug(AITileReader tr, int2 t) => NewIsDug(tr, t);
    static bool IsWatered(AITileReader tr, int2 t) => NewIsWatered(tr, t);
    static void Fill(World w, List<int2> water, List<int2> tiles) => NewFill(w, water, tiles);
#else
    static bool DoorWall(AITileReader tr, int2 u) => OldDoorWall(tr, u);
    static bool IsImmune(AITileReader tr, int2 t) => OldIsImmune(tr, t);
    static bool IsDug(AITileReader tr, int2 t) => OldIsDug(tr, t);
    static bool IsWatered(AITileReader tr, int2 t) => OldIsWatered(tr, t);
    static void Fill(World w, List<int2> water, List<int2> tiles) => OldFill(w, water, tiles);
#endif

    // the oracle for the callers: the same facts from the raw arrays (Sim.Layers = the original Layers algorithm)
    static void OracleObserveCell(Sim s, int2 p, Obs o)
    {
        var layers = s.Layers(p);
        int gs = o.gridLayers?.Count ?? 0;
        foreach (var l in layers) { if (l.tileType == TileType.bigRoot) o.rootTiles.Add((p, l.tileset)); o.gridLayers?.Add(((int)l.tileType, l.tileset)); }
        o.grid?.Add((p, gs, (o.gridLayers?.Count ?? 0) - gs));
        TileCD w = default; bool wall = false, ore = false; int oreTs = -1;
        foreach (var t in layers) { if (t.tileType == TileType.wall) { w = t; wall = true; } if (t.tileType == TileType.ore) { ore = true; oreTs = t.tileset; } }
        if (wall) { o.walls++; if (ore) o.ores++; o.wallTiles.Add((p, w.tileset, ore, oreTs)); }
        else if (TopWalk(layers)) o.walkable++;
    }
    static bool OracleAny(Sim s, int2 p, TileType a, TileType b) { foreach (var l in s.Layers(p)) if (l.tileType == a || l.tileType == b) return true; return false; }
    static TileCD OracleTop(Sim s, int2 p) { TileCD best = default; foreach (var t in s.Layers(p)) if (t.tileType.GetSurfacePriority() > best.tileType.GetSurfacePriority()) best = t; return best; }
    static bool OracleWall(Sim s, int2 p) => OracleAny(s, p, TileType.wall, TileType.wall);
    // the one-cell predicates of the edge grid / place grid / farm, as text
    static string Preds(AITileReader tr, int2 p) =>
        $"door={DoorWall(tr, p)} immune={IsImmune(tr, p)} dug={IsDug(tr, p)} watered={IsWatered(tr, p)} water={IsWater(tr, p)} lava={IsLava(tr, p)}";
    static string OldPreds(AITileReader tr, int2 p) =>
        $"door={OldDoorWall(tr, p)} immune={OldIsImmune(tr, p)} dug={OldIsDug(tr, p)} watered={OldIsWatered(tr, p)} water={IsWater(tr, p)} lava={IsLava(tr, p)}";
    static string OraclePreds(Sim s, int2 p)
    {
        var top = OracleTop(s, p);
        return $"door={OracleWall(s, p) || OracleAny(s, p, TileType.fence, TileType.fence)} immune={OracleAny(s, p, TileType.immune, TileType.immune)} " +
            $"dug={OracleAny(s, p, TileType.dugUpGround, TileType.wateredGround)} watered={OracleAny(s, p, TileType.wateredGround, TileType.wateredGround)} " +
            $"water={top.tileType == TileType.water && top.tileset != 3} lava={top.tileType == TileType.water && top.tileset == 3}";
    }
    static string FmtWarm(List<(int type, int set)> l) { var sb = new StringBuilder(); foreach (var t in l) sb.Append(t.type).Append('/').Append(t.set).Append(' '); return sb.ToString(); }
    static string OracleWarm(Sim s, int2 p) { var l = new List<(int, int)>(); foreach (var t in s.Layers(p)) l.Add(((int)t.tileType, t.tileset)); return FmtWarm(l); }

    // the observation's window: every cell of a 31x17 rectangle (AIVision's fallback view) in the caller's x-then-z order
    static string ObserveWindow(AITileReader tr, int2 c, bool grid, int which, Sim s)
    {
        var o = new Obs(grid);
        for (int x = c.x - 15; x <= c.x + 15; x++)
            for (int z = c.y - 8; z <= c.y + 8; z++)
            {
                var p = new int2(x, z);
                if (which == 0) ObserveCell(tr, p, o);
                else if (which == 1) OldObserveCell(tr, p, o);
                else OracleObserveCell(s, p, o);
            }
        return o.ToString();
    }

    // 1e. the callers' read patterns against the oracle (and, in the new build, against the old pattern on the same reader)
    static void Callers()
    {
        // ---- observation windows: one reader per observation, with and without the scene grid; windows across sub map edges
        {
            var s = new Sim(61); var r = new System.Random(13);
            var h = new Hash(); int bad = 0, cross = 0;
            for (int i = 0; i < 120; i++)
            {
                var c = RandomCell(r); bool grid = i % 2 == 0;
                string a = ObserveWindow(new AITileReader(s.W), c, grid, 0, s);
                string o = ObserveWindow(null, c, grid, 2, s);
                if (a != o) { if (bad++ < 2) Console.WriteLine($"  observe mismatch at {c.x},{c.y}: {a.Substring(0, Math.Min(160, a.Length))} | oracle {o.Substring(0, Math.Min(160, o.Length))}"); }
#if CALLERS2
                if (a != ObserveWindow(new AITileReader(s.W), c, grid, 1, s)) cross++;
#endif
                h.Add(a);
                if (i < 2) Console.WriteLine($"CELL observe {c.x},{c.y} grid={grid} {a.Substring(0, Math.Min(220, a.Length))}");
            }
            Check(bad == 0, $"callers: the observation's tile part equals the oracle ({bad} windows differ)");
            Check(cross == 0, $"callers: the observation's new read equals its old read on the same reader ({cross} windows differ)");
            Console.WriteLine($"DIGEST observe 120x527 {h}");
        }
        // ---- one-cell predicates (DoorWall, IsImmune, IsDug, IsWatered; IsWater / IsLava unchanged) and the warm-up's layer list
        {
            var s = new Sim(67); var tr = new AITileReader(s.W); var r = new System.Random(17);
            var h = new Hash(); int bad = 0, cross = 0; var warm = new List<(int type, int set)>(); var seen = new int[6];
            for (int i = 0; i < 20000; i++)
            {
                var p = RandomCell(r);
                WarmCell(tr, p, warm);
                string a = Preds(tr, p) + " warm=" + FmtWarm(warm);
                string o = OraclePreds(s, p) + " warm=" + OracleWarm(s, p);
                if (a != o) { if (bad++ < 3) Console.WriteLine("  preds mismatch " + p.x + "," + p.y + " " + a + " | oracle " + o); }
#if CALLERS2
                var ow = new List<(int type, int set)>(); OldWarmCell(tr, p, ow);
                if (a != OldPreds(tr, p) + " warm=" + FmtWarm(ow)) cross++;
#endif
                if (a.Contains("door=True")) seen[0]++; if (a.Contains("immune=True")) seen[1]++; if (a.Contains("dug=True")) seen[2]++; if (a.Contains("watered=True")) seen[3]++; if (a.Contains("water=True")) seen[4]++; if (a.Contains("lava=True")) seen[5]++;
                h.Add(a);
                if (i < 6) Console.WriteLine($"CELL preds {p.x},{p.y} {a}");
            }
            Check(bad == 0, $"callers: DoorWall / IsImmune / IsDug / IsWatered / warm-up layers equal the oracle ({bad} differ)");
            Check(cross == 0, $"callers: the new predicates equal the old ones on the same reader ({cross} differ)");
            Check(seen[0] > 0 && seen[1] > 0 && seen[2] > 0 && seen[3] > 0 && seen[4] > 0 && seen[5] > 0 && seen[0] < 20000 && seen[3] < seen[2], $"callers: both answers of every predicate occur (door {seen[0]}, immune {seen[1]}, dug {seen[2]}, watered {seen[3]}, water {seen[4]}, lava {seen[5]} of 20000)");
            Console.WriteLine($"DIGEST preds 20000 {h}");
        }
        // ---- a reader kept across frames (the warm-up's w.TR, a reader a skill keeps) while the world changes between frames
        {
            var s = new Sim(71); var tr = new AITileReader(s.W); var r = new System.Random(19);
            var h = new Hash(); int bad = 0; var warm = new List<(int type, int set)>();
            var hot = new List<int2>(); for (int i = 0; i < 300; i++) hot.Add(RandomCell(r));
            for (int frame = 0; frame < 200; frame++)
            {
                for (int i = 0; i < 200; i++)
                {
                    var p = i % 2 == 0 ? hot[r.Next(hot.Count)] : RandomCell(r);
                    WarmCell(tr, p, warm);
                    var o1 = new Obs(true); ObserveCell(tr, p, o1);
                    var o2 = new Obs(true); OracleObserveCell(s, p, o2);
                    string a = Preds(tr, p) + " warm=" + FmtWarm(warm) + " obs=" + o1;
                    string o = OraclePreds(s, p) + " warm=" + OracleWarm(s, p) + " obs=" + o2;
                    if (a != o) { if (bad++ < 3) Console.WriteLine("  frames mismatch f" + frame + " " + a + " | oracle " + o); }
                    h.Add(a);
                }
                int n = 1 + r.Next(3);
                for (int k = 0; k < n; k++) s.Mutate();
            }
            Check(bad == 0, $"callers: a reader kept across frames follows every world change ({bad} differ)");
            Console.WriteLine($"DIGEST callers-frames 40000 {h}");
        }
        // ---- AIFarm fill: a reader per water tile (old) or the call's reader (new); the same tiles in the same order
        {
            var s = new Sim(73); var r = new System.Random(23);
            var h = new Hash(); int bad = 0, kept = 0;
            for (int call = 0; call < 300; call++)
            {
                var water = new List<int2>(); for (int i = 0; i < 40; i++) water.Add(RandomCell(r));
                var tiles = new List<int2>(); Fill(s.W, water, tiles);
                var want = new List<int2>(); foreach (var t in water) { var top = OracleTop(s, t); if (top.tileType == TileType.water && top.tileset != 3) want.Add(t); }
                var sb = new StringBuilder(); foreach (var t in tiles) sb.Append(t.x).Append(',').Append(t.y).Append(' ');
                var sw = new StringBuilder(); foreach (var t in want) sw.Append(t.x).Append(',').Append(t.y).Append(' ');
                if (sb.ToString() != sw.ToString()) bad++;
                kept += tiles.Count;
                h.Add(sb.ToString());
                if (call % 3 == 2) s.Mutate();   // the world changes between calls, not inside one
            }
            Check(bad == 0 && kept > 0, $"callers: fill picks the oracle's water tiles ({bad} calls differ, {kept} tiles kept)");
            Console.WriteLine($"DIGEST fill 300x40 {h}");
        }
        // ---- negative checks: wrong readings of the same shape must fail against the same oracle (the checks can see a mistake)
        {
            var s = new Sim(61); var tr = new AITileReader(s.W); var r = new System.Random(29);
            int dugOnlyDug = 0, wallOnly = 0, noDefault = 0, lastRoot = 0, topCell = 0;
            for (int i = 0; i < 20000; i++)
            {
                var p = RandomCell(r);
                var layers = s.Layers(p);
                bool onlyDug = false; foreach (var l in layers) if (l.tileType == TileType.dugUpGround) onlyDug = true;
                if (onlyDug != OracleAny(s, p, TileType.dugUpGround, TileType.wateredGround)) dugOnlyDug++;        // IsDug without wateredGround
                if (OracleWall(s, p) != (OracleWall(s, p) || OracleAny(s, p, TileType.fence, TileType.fence))) wallOnly++;   // DoorWall without the fence
                var raw = new List<(int, int)>(); int2 key = new int2(p.x >> 6, p.y >> 6); var st = s.Store(key);
                if (st != null) foreach (var b in st.Items) { var l = b.data; if (l.GetByRef(p.x - key.x * 64, p.y - key.y * 64)) raw.Add(((int)l.layer.tileType, l.layer.tileset)); }
                if (FmtWarm(raw) != OracleWarm(s, p)) noDefault++;                                                     // a layer list without the default tile
                var o1 = new Obs(false); OracleObserveCell(s, p, o1);
                var o2 = new Obs(false); int2 q = p; foreach (var l in layers) if (l.tileType == TileType.bigRoot) { o2.rootTiles.Clear(); o2.rootTiles.Add((q, l.tileset)); }
                if (o1.rootTiles.Count != o2.rootTiles.Count) lastRoot++;                                              // the observation keeping one root per cell
                var top = OracleTop(s, p); TileCD first = layers[0];
                if (!top.Equals(first)) topCell++;                                                                     // Top as the first layer
            }
            Check(dugOnlyDug > 0 && wallOnly > 0 && noDefault > 0 && lastRoot > 0 && topCell > 0,
                $"callers negative: the oracle tells wrong readings apart (IsDug without watered {dugOnlyDug}, DoorWall without fence {wallOnly}, list without the default {noDefault}, one root per cell {lastRoot}, Top as first {topCell})");
            Console.WriteLine($"NEGATIVE callers: dug-without-watered {dugOnlyDug}, door-without-fence {wallOnly}, no-default {noDefault}, one-root {lastRoot}, top-first {topCell}");
        }
#if CALLERS2
        // ---- the copies above are the callers' own lines
        string src = Environment.GetEnvironmentVariable("TILEREAD_SRC");
        if (string.IsNullOrEmpty(src)) Console.WriteLine("SOURCE caller lines: not checked (no TILEREAD_SRC; a --rev build)");
        else
        {
            int missing = 0;
            foreach (var (file, text) in CallerLines)
            {
                string body = System.IO.File.ReadAllText(System.IO.Path.Combine(src, file)).Replace("\r\n", "\n");
                if (!body.Contains(text)) { missing++; Console.WriteLine($"  missing in {file}: {text.Split('\n')[0].Trim()}"); }
            }
            Check(missing == 0, $"callers: the bench's New* copies are the callers' lines ({missing} of {CallerLines.Length} missing)");
            Console.WriteLine($"SOURCE caller lines: {CallerLines.Length - missing}/{CallerLines.Length} found");
        }
#endif
    }

    // ---------------------------------------------------------------- 칸 읽기 빠른 길 3: the callers left (tileread3-impl.md)
    // Old3*: the read pattern as in base-20261114f f1e55448. New3* (CALLERS3: the reader has AITileReadWatch): as the callers
    // read now. RootSkill.IsRoot (AIBreakSkills.cs, every visible cell of the gather candidates' roots), JudgeDigs' hits
    // (AIBrain.Candidates.Explore.cs; the game data lookups stand as fixed functions of the tileset), AIPlaceSpot.PlacedAt's
    // tile part and LayersOn (AIPlace.cs). The source check holds the New3 lines to the real files.
    static int WallHits(int tileset) => 10 + tileset;   // stands for AIPathBreak.Hits(AIWallData.TryGet(...)) per wall tileset
    static int RootHits(int tileset) => 1 + tileset;    // stands for AIPathBreak.Hits(AIWallData.TryGetTile(bigRoot ...)) per root tileset
    static bool Old3IsRoot(AITileReader tr, int2 t) => tr.Layers(t).Exists(l => l.tileType == TileType.bigRoot);
    static int Old3Hits(AITileReader tr, int2 t, int rootDmg, Dictionary<int, int> byTileset, Dictionary<int, int> byRoot)
    {
        if (!tr.HasWall(t, out TileCD w, out _, out _))
        {
            if (rootDmg <= 0) return 0;
            foreach (var layer in tr.Layers(t))
            {
                if (layer.tileType != TileType.bigRoot) continue;
                if (!byRoot.TryGetValue(layer.tileset, out int rh))
                { rh = RootHits(layer.tileset); byRoot[layer.tileset] = rh; }
                return -rh;
            }
            return 0;
        }
        if (!byTileset.TryGetValue(w.tileset, out int h)) { h = WallHits(w.tileset); byTileset[w.tileset] = h; }
        return h;
    }
    static string Old3PlacedAt(AITileReader tr, TileType want, int2 anchor, int2 size, HashSet<(int2, TileType, int)> layersBefore)
    {
        for (int fx = 0; fx < size.x; fx++)
            for (int fy = 0; fy < size.y; fy++)
            {
                int2 f = anchor + new int2(fx, fy);
                foreach (var l in tr.Layers(f))
                    if (l.tileType == want && (layersBefore == null || !layersBefore.Contains((f, l.tileType, l.tileset))))
                        return $"{l.tileType}/{l.tileset} ({f.x},{f.y})";
            }
        return "-";
    }
    static HashSet<(int2, TileType, int)> Old3LayersOn(AITileReader tr, int2 anchor, int2 size)
    {
        var res = new HashSet<(int2, TileType, int)>();
        for (int fx = 0; fx < size.x; fx++)
            for (int fy = 0; fy < size.y; fy++)
            {
                int2 f = anchor + new int2(fx, fy);
                foreach (var l in tr.Layers(f)) res.Add((f, l.tileType, l.tileset));
            }
        return res;
    }
#if CALLERS3
    static bool New3IsRoot(AITileReader tr, int2 t) { tr.Read(t, out var c); return c.HasRoot; }
    static int New3Hits(AITileReader tr, int2 t, int rootDmg, Dictionary<int, int> byTileset, Dictionary<int, int> byRoot)
    {
        tr.Read(t, out var cell);
        TileCD w = cell.Wall;
        if (!cell.HasWall)
        {
            if (cell.HasRoot)
            {
                if (rootDmg <= 0) return 0;
                var layer = cell.Root;
                if (!byRoot.TryGetValue(layer.tileset, out int rh))
                { rh = RootHits(layer.tileset); byRoot[layer.tileset] = rh; }
                return -rh;
            }
            return 0;
        }
        if (!byTileset.TryGetValue(w.tileset, out int h)) { h = WallHits(w.tileset); byTileset[w.tileset] = h; }
        return h;
    }
    static string New3PlacedAt(AITileReader tr, TileType want, int2 anchor, int2 size, HashSet<(int2, TileType, int)> layersBefore)
    {
        var layers = new List<TileCD>(8);
        for (int fx = 0; fx < size.x; fx++)
            for (int fy = 0; fy < size.y; fy++)
            {
                int2 f = anchor + new int2(fx, fy);
                layers.Clear();
                tr.Read(f, out _, layers);
                foreach (var l in layers)
                    if (l.tileType == want && (layersBefore == null || !layersBefore.Contains((f, l.tileType, l.tileset))))
                        return $"{l.tileType}/{l.tileset} ({f.x},{f.y})";
            }
        return "-";
    }
    static HashSet<(int2, TileType, int)> New3LayersOn(AITileReader tr, int2 anchor, int2 size)
    {
        var res = new HashSet<(int2, TileType, int)>();
        var layers = new List<TileCD>(8);
        for (int fx = 0; fx < size.x; fx++)
            for (int fy = 0; fy < size.y; fy++)
            {
                int2 f = anchor + new int2(fx, fy);
                layers.Clear();
                tr.Read(f, out _, layers);
                foreach (var l in layers) res.Add((f, l.tileType, l.tileset));
            }
        return res;
    }
    static bool IsRoot3(AITileReader tr, int2 t) => New3IsRoot(tr, t);
    static int Hits3(AITileReader tr, int2 t, int rootDmg, Dictionary<int, int> a, Dictionary<int, int> b) => New3Hits(tr, t, rootDmg, a, b);
    static string PlacedAt3(AITileReader tr, TileType want, int2 anchor, int2 size, HashSet<(int2, TileType, int)> before) => New3PlacedAt(tr, want, anchor, size, before);
    static HashSet<(int2, TileType, int)> LayersOn3(AITileReader tr, int2 anchor, int2 size) => New3LayersOn(tr, anchor, size);
    // the lines the real callers must hold (file, text)
    static readonly (string file, string text)[] CallerLines3 =
    {
        ("AIBreakSkills.cs", "public static bool IsRoot(AITileReader tr, int2 t) { tr.Read(t, out var c); return c.HasRoot; }"),
        ("AIBrain.Candidates.Gather.cs", "if (!AIVision.CanSee(o.pos, (float2)t) || !RootSkill.IsRoot(trr, t)) continue;"),
        ("AIBrain.Candidates.Explore.cs", "                tr.Read(t, out var cell);\n                TileCD w = cell.Wall;\n                if (!cell.HasWall)\n                {\n                    if (cell.HasRoot)\n                    {\n                        if (rootDmg <= 0) return default;\n                        var layer = cell.Root;\n                        if (!byRoot.TryGetValue(layer.tileset, out int rh))"),
        ("AIBrain.Candidates.Explore.cs", "                        return rh > 0 ? new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.Root, rh) : default;\n                    }\n                    if (!cell.Walkable && fillCaps != null)\n                    {\n                        var fk = AIPlaceSpot.FillKindOf(cell);\n                        if (AIFillCross.Fillable(fillCaps, fk, t.x, t.y))\n                            return new AIExploreJudge.DigStep(fk == FillKind.Water ? AIExploreJudge.DigStepKind.FillWater : fk == FillKind.Pit ? AIExploreJudge.DigStepKind.FillPit : AIExploreJudge.DigStepKind.FillLava);\n                    }\n                    return default;\n                }\n                if (edgeRule && AIEdge.AnyPlanActive && AIEdge.OpensEdge(t)) return default;"),
        // base14g 합본 (2026-11-16): move-goto put its moveOthers line (이동탐험 커밋 5, off by default, not in the bench) between
        // the edge line and the wall hits; the block is split around it, the bench copy stays the same
        ("AIBrain.Candidates.Explore.cs", "\n                if (!byTileset.TryGetValue(w.tileset, out int h))\n"),
        ("AIPlace.cs", "                    int2 f = anchor + new int2(fx, fy);\n                    layers.Clear();\n                    tr.Read(f, out _, layers);\n                    foreach (var l in layers)\n                        if (l.tileType == info.tileType && (layersBefore == null || !layersBefore.Contains((f, l.tileType, l.tileset))))"),
        ("AIPlace.cs", "                int2 f = anchor + new int2(fx, fy);\n                layers.Clear();\n                tr.Read(f, out _, layers);\n                foreach (var l in layers) res.Add((f, l.tileType, l.tileset));"),
    };
#else
    static bool IsRoot3(AITileReader tr, int2 t) => Old3IsRoot(tr, t);
    static int Hits3(AITileReader tr, int2 t, int rootDmg, Dictionary<int, int> a, Dictionary<int, int> b) => Old3Hits(tr, t, rootDmg, a, b);
    static string PlacedAt3(AITileReader tr, TileType want, int2 anchor, int2 size, HashSet<(int2, TileType, int)> before) => Old3PlacedAt(tr, want, anchor, size, before);
    static HashSet<(int2, TileType, int)> LayersOn3(AITileReader tr, int2 anchor, int2 size) => Old3LayersOn(tr, anchor, size);
#endif
    // the oracle for these: the same facts from the raw arrays
    static int OracleHits(Sim s, int2 t, int rootDmg)
    {
        var layers = s.Layers(t);
        bool wall = false; TileCD w = default;
        foreach (var l in layers) if (l.tileType == TileType.wall) { wall = true; w = l; }   // the last wall
        if (wall) return WallHits(w.tileset);
        if (rootDmg <= 0) return 0;
        foreach (var l in layers) if (l.tileType == TileType.bigRoot) return -RootHits(l.tileset);   // the first big root
        return 0;
    }
    static string OraclePlacedAt(Sim s, TileType want, int2 anchor, int2 size, HashSet<(int2, TileType, int)> before)
    {
        for (int fx = 0; fx < size.x; fx++)
            for (int fy = 0; fy < size.y; fy++)
            {
                int2 f = anchor + new int2(fx, fy);
                foreach (var l in s.Layers(f)) if (l.tileType == want && (before == null || !before.Contains((f, l.tileType, l.tileset)))) return $"{l.tileType}/{l.tileset} ({f.x},{f.y})";
            }
        return "-";
    }
    static HashSet<(int2, TileType, int)> OracleLayersOn(Sim s, int2 anchor, int2 size)
    {
        var res = new HashSet<(int2, TileType, int)>();
        for (int fx = 0; fx < size.x; fx++) for (int fy = 0; fy < size.y; fy++) { int2 f = anchor + new int2(fx, fy); foreach (var l in s.Layers(f)) res.Add((f, l.tileType, l.tileset)); }
        return res;
    }
    static string FmtSet(HashSet<(int2, TileType, int)> set)
    {
        var l = new List<string>(); foreach (var (p, t, ts) in set) l.Add($"{p.x},{p.y}:{t}/{ts}"); l.Sort(StringComparer.Ordinal); return string.Join(" ", l);
    }
    // one cell's answers of these callers (a JudgeDigs with and without root damage, each with its own caches as a judgement has)
    static string Preds3(AITileReader tr, int2 p, Dictionary<int, int>[] caches) =>
        $"root={IsRoot3(tr, p)} hits={Hits3(tr, p, 7, caches[0], caches[1])} hits0={Hits3(tr, p, 0, caches[2], caches[3])}";
    static string OraclePreds3(Sim s, int2 p) => $"root={OracleAny(s, p, TileType.bigRoot, TileType.bigRoot)} hits={OracleHits(s, p, 7)} hits0={OracleHits(s, p, 0)}";
    static Dictionary<int, int>[] NewCaches() => new[] { new Dictionary<int, int>(), new Dictionary<int, int>(), new Dictionary<int, int>(), new Dictionary<int, int>() };
    static TileType RandomType(System.Random r) { var types = (TileType[])Enum.GetValues(typeof(TileType)); return types[r.Next(types.Length)]; }

    // 1f. the callers left, against the oracle (in the new build also against their old pattern on the same reader)
    static void Callers3()
    {
        // ---- one-cell answers over random cells, one reader (a candidate pass's trr; a judgement's tr)
        {
            var s = new Sim(89); var tr = new AITileReader(s.W); var r = new System.Random(31);
            var h = new Hash(); int bad = 0, cross = 0, roots = 0, rootHits = 0, wallHits = 0; var caches = NewCaches();
#if CALLERS3
            var oldCaches = NewCaches();
#endif
            for (int i = 0; i < 20000; i++)
            {
                var p = RandomCell(r);
                string a = Preds3(tr, p, caches), o = OraclePreds3(s, p);
                if (a != o) { if (bad++ < 3) Console.WriteLine($"  preds3 mismatch {p.x},{p.y} {a} | oracle {o}"); }
#if CALLERS3
                if (a != $"root={Old3IsRoot(tr, p)} hits={Old3Hits(tr, p, 7, oldCaches[0], oldCaches[1])} hits0={Old3Hits(tr, p, 0, oldCaches[2], oldCaches[3])}") cross++;
#endif
                if (a.StartsWith("root=True")) roots++;
                if (a.Contains("hits=-")) rootHits++; else if (!a.Contains("hits=0")) wallHits++;
                h.Add(a);
                if (i < 6) Console.WriteLine($"CELL preds3 {p.x},{p.y} {a}");
            }
            Check(bad == 0, $"callers3: IsRoot / JudgeDigs' hits equal the oracle ({bad} differ)");
            Check(cross == 0, $"callers3: the new reads equal the old ones on the same reader ({cross} differ)");
            Check(roots > 0 && roots < 20000 && rootHits > 0 && wallHits > 0, $"callers3: both answers occur (root {roots}, a root crossed {rootHits}, a wall crossed {wallHits} of 20000)");
            Console.WriteLine($"DIGEST preds3 20000 {h}");
        }
        // ---- placing: LayersOn at the pick, then the world changes, then PlacedAt over the footprint (AIPlaceSkill's order)
        {
            var s = new Sim(97); var r = new System.Random(37);
            var h = new Hash(); int bad = 0, cross = 0, found = 0;
            for (int call = 0; call < 3000; call++)
            {
                var anchor = RandomCell(r); var size = new int2(1 + r.Next(3), 1 + r.Next(3)); var want = RandomType(r);
                var before = LayersOn3(new AITileReader(s.W), anchor, size);
                var obefore = OracleLayersOn(s, anchor, size);
                if (FmtSet(before) != FmtSet(obefore)) bad++;
                int n = r.Next(3); for (int k = 0; k < n; k++) s.Mutate();
                var use = call % 4 == 0 ? null : before;   // no layers taken (a spot without the pick's list)
                var tr = new AITileReader(s.W);
                string a = PlacedAt3(tr, want, anchor, size, use);
                string o = OraclePlacedAt(s, want, anchor, size, use);
                if (a != o) { if (bad++ < 3) Console.WriteLine($"  placed mismatch {anchor.x},{anchor.y} {size.x}x{size.y} {want}: {a} | oracle {o}"); }
#if CALLERS3
                if (a != Old3PlacedAt(tr, want, anchor, size, use) || FmtSet(LayersOn3(tr, anchor, size)) != FmtSet(Old3LayersOn(tr, anchor, size))) cross++;
#endif
                if (a != "-") found++;
                string line = a + " | " + FmtSet(before);
                h.Add(line);
                if (call < 3) Console.WriteLine($"CELL placed {anchor.x},{anchor.y} {size.x}x{size.y} {want} {line.Substring(0, Math.Min(200, line.Length))}");
            }
            Check(bad == 0, $"callers3: LayersOn / PlacedAt equal the oracle ({bad} differ)");
            Check(cross == 0, $"callers3: the new placing reads equal the old ones on the same reader ({cross} differ)");
            Check(found > 0 && found < 3000, $"callers3: PlacedAt says both (found {found} of 3000)");
            Console.WriteLine($"DIGEST placed 3000 {h}");
        }
        // ---- one reader kept across frames while the world changes (a candidate pass's reader through frames)
        {
            var s = new Sim(101); var tr = new AITileReader(s.W); var r = new System.Random(41);
            var h = new Hash(); int bad = 0;
            var hot = new List<int2>(); for (int i = 0; i < 300; i++) hot.Add(RandomCell(r));
            for (int frame = 0; frame < 200; frame++)
            {
                var caches = NewCaches();   // a judgement's caches live for one judgement (one frame here)
                for (int i = 0; i < 200; i++)
                {
                    var p = i % 2 == 0 ? hot[r.Next(hot.Count)] : RandomCell(r);
                    string a = Preds3(tr, p, caches) + " on=" + FmtSet(LayersOn3(tr, p, new int2(2, 1)));
                    string o = OraclePreds3(s, p) + " on=" + FmtSet(OracleLayersOn(s, p, new int2(2, 1)));
                    if (a != o) { if (bad++ < 3) Console.WriteLine($"  frames3 mismatch f{frame} {a} | oracle {o}"); }
                    h.Add(a);
                }
                int n = 1 + r.Next(3);
                for (int k = 0; k < n; k++) s.Mutate();
            }
            Check(bad == 0, $"callers3: a reader kept across frames follows every world change ({bad} differ)");
            Console.WriteLine($"DIGEST callers3-frames 40000 {h}");
        }
#if CALLERS3
        string src = Environment.GetEnvironmentVariable("TILEREAD_SRC");
        if (string.IsNullOrEmpty(src)) Console.WriteLine("SOURCE caller3 lines: not checked (no TILEREAD_SRC)");
        else
        {
            int missing = 0;
            foreach (var (file, text) in CallerLines3)
            {
                string body = System.IO.File.ReadAllText(System.IO.Path.Combine(src, file)).Replace("\r\n", "\n");
                if (!body.Contains(text)) { missing++; Console.WriteLine($"  missing in {file}: {text.Split('\n')[0].Trim()}"); }
            }
            Check(missing == 0, $"callers3: the bench's New3 copies are the callers' lines ({missing} of {CallerLines3.Length} missing)");
            Console.WriteLine($"SOURCE caller3 lines: {CallerLines3.Length - missing}/{CallerLines3.Length} found");
        }
#endif
    }

#if CALLERS3
    // 1g. TEST ONLY watch (testcmds.on) and the per-world query (tileread-review.md 지적 1, 4)
    // a frames run over every reading of the bench; the hash of the answers and the cells that differ from the oracle
    static (string hash, int bad) WatchFrames(int seed)
    {
        var s = new Sim(seed); var tr = new AITileReader(s.W); var r = new System.Random(seed + 1);
        var h = new Hash(); int bad = 0;
        for (int frame = 0; frame < 150; frame++)
        {
            var caches = NewCaches();
            for (int i = 0; i < 300; i++)
            {
                var p = RandomCell(r);
                var o1 = new Obs(true); ObserveCell(tr, p, o1); var o2 = new Obs(true); OracleObserveCell(s, p, o2);
                string a = All(tr, p) + " " + FmtFact(ReadFactTiles(tr, p)) + " " + Preds(tr, p) + " " + Preds3(tr, p, caches) + " obs=" + o1;
                var of = OracleFact(s, p);
                string o = Oracle(s, p) + " " + FmtFact(of) + " " + OraclePreds(s, p) + " " + OraclePreds3(s, p) + " obs=" + o2;
                if (a != o) bad++;
                h.Add(a);
            }
            int n = 1 + r.Next(3);
            for (int k = 0; k < n; k++) s.Mutate();
        }
        return (h.ToString(), bad);
    }
    // a change the cache's premise does not allow: the world rewrites a sub map's buffer while neither version moves
    static void BadChange(Sim s, int2 key, int kind)
    {
        var st = s.Store(key); var e = s.Reg[key];
        if (kind == 0) { var items = new SubMapLayerBuffer[st.Items.Length + 1]; Array.Copy(st.Items, items, st.Items.Length); items[items.Length - 1] = s.RandomLayer(); st.Realloc(); st.Items = items; }   // grown past its capacity
        else if (kind == 1) { st.Dead = true; s.W.D.Buffers[e] = null; }                                                    // the buffer component removed
        else if (kind == 2) { st.Dead = true; s.W.D.Alive.Remove(e); }                                                      // the entity destroyed
        else { foreach (ref var b in st.Items.AsSpan()) for (int k = 0; k < 64; k++) b.data.Set(k, k); }                   // bits rewritten in place (no move: not stale)
    }
    static void Watch()
    {
        long checks0 = AITileReadWatch.Checks, stale0 = AITileReadWatch.Stale; int every0 = AITileReadWatch.Every;
        // ---- off (the default): nothing of it runs — no check, the same EntityManager calls as with the watch on and never due
        var (hOff, badOff) = WatchFrames(103);
        Check(badOff == 0 && AITileReadWatch.Checks == checks0, $"watch off: answers equal the oracle ({badOff} differ), no check made ({AITileReadWatch.Checks - checks0})");
        StubCounts.Reset(); WatchFrames(103); long offCalls = StubCounts.Exists + StubCounts.HasBuffer + StubCounts.GetBuffer + StubCounts.MapGets;
        AITestSwitches.Test = true; AITileReadWatch.Every = int.MaxValue;
        StubCounts.Reset(); WatchFrames(103); long neverCalls = StubCounts.Exists + StubCounts.HasBuffer + StubCounts.GetBuffer + StubCounts.MapGets;
        Check(offCalls == neverCalls, $"watch: on but never due makes no EntityManager call more ({offCalls} vs {neverCalls})");
        // ---- on, a check at every reuse, while the world changes only as the premise allows: no stale line, the same answers
        AITileReadWatch.Every = 1; long c1 = AITileReadWatch.Checks, s1 = AITileReadWatch.Stale;
        var (hOn, badOn) = WatchFrames(103);
        Check(hOn == hOff && badOn == 0 && AITileReadWatch.Stale == s1 && AITileReadWatch.Checks > c1,
            $"watch on (every reuse): the same answers as off ({(hOn == hOff ? "same" : "different")} digest, {badOn} differ), stale {AITileReadWatch.Stale - s1}, checks {AITileReadWatch.Checks - c1}");
        Console.WriteLine($"WATCH premise kept: checks {AITileReadWatch.Checks - c1}, stale {AITileReadWatch.Stale - s1}, digest {(hOn == hOff ? "same as off" : "DIFFERENT")}");
        // ---- on, a change behind the versions: a stale line, and the read is the live buffer's (the oracle's)
        string[] kinds = { "grown", "unbuffered", "destroyed", "bits in place" };
        for (int kind = 0; kind < 4; kind++)
            for (int path = 0; path < 3; path++)   // path 0: the last sub map reused; 1: another sub map read between (the dictionary); 2: stale caught on the last sub map, another read, then back by the dictionary (tileread3-review R3-1)
            {
                var s = new Sim(107 + kind); int2 key = default, other = default; bool got = false;
                foreach (var kv in s.Reg) { var st = s.Store(kv.Key); if (st != null && st.Items.Length > 0) { if (!got) { key = kv.Key; got = true; } else { other = kv.Key; break; } } }
                var cells = new List<int2>(); for (int x = 0; x < 64; x += 7) for (int y = 0; y < 64; y += 9) cells.Add(key * 64 + new int2(x, y));
                foreach (bool on in new[] { false, true })
                {
                    AITestSwitches.Test = on; AITileReadWatch.Every = 1;
                    var s2 = new Sim(107 + kind);   // the same world again for each switch state
                    var tr = new AITileReader(s2.W);
                    foreach (var c in cells) tr.Read(c, out _);
                    BadChange(s2, key, kind);
                    if (path == 1) tr.Read(other * 64, out _);
                    long st0 = AITileReadWatch.Stale; int lines0 = AIPlayerSpikeMod.Lines.Count; int bad = 0; string threw = null;
                    try
                    {
                        // path 2: the watch catches the change on the last sub map, no watch after it, another sub map is read, and
                        // the cells read again come by the dictionary: they are the new buffer's only if the catch rewrote it there too
                        if (path == 2) { foreach (var c in cells) All(tr, c); AITileReadWatch.Every = int.MaxValue; tr.Read(other * 64, out _); }
                        foreach (var c in cells) if (All(tr, c) != Oracle(s2, c)) bad++;
                    }
                    catch (InvalidOperationException ex) { threw = ex.Message; }
                    long stale = AITileReadWatch.Stale - st0;
                    bool line = AIPlayerSpikeMod.Lines.Count > lines0 && AIPlayerSpikeMod.Lines[lines0].StartsWith("TILEREAD STALE");
                    if (kind == 3) Check(threw == null && bad == 0 && stale == 0, $"watch {(on ? "on" : "off")} path {path}: {kinds[kind]} is no stale buffer (stale {stale}, {bad} differ{(threw != null ? ", threw" : "")})");
                    else if (on) Check(threw == null && bad == 0 && stale == 1 && line, $"watch on path {path}: {kinds[kind]} behind the versions is one TILEREAD STALE line and the live buffer's answers (stale {stale}, {bad} differ, line {line}{(threw != null ? ", threw: " + threw : "")})");
                    else Check(threw != null || bad > 0, $"watch off path {path}: {kinds[kind]} behind the versions is read stale (the hazard the watch tells; {(threw != null ? "threw" : bad + " differ")})");
                    if (on && kind == 0 && path == 0 && line) Console.WriteLine("WATCH line: " + AIPlayerSpikeMod.Lines[lines0]);
                }
            }
        AITestSwitches.Test = false; AITileReadWatch.Every = every0;
        Console.WriteLine($"WATCH changes behind the versions: grown / unbuffered / destroyed told and read again; bits in place not stale (stale lines {AITileReadWatch.Stale - stale0} in all)");

        // ---- AIReadQuery: two worlds read in turn keep one query between them; a disposed world's query is not disposed again
        {
            var a = new Sim(109); var b = new Sim(113);
            new AITileReader(a.W);   // the query is a's before the count (the one before it, of another bench world, is disposed here)
            StubCounts.Reset();
            for (int i = 0; i < 50; i++) { new AITileReader(a.W); new AITileReader(b.W); }
            int la = a.W.D.LiveQueries.Count, lb = b.W.D.LiveQueries.Count;
            Check(la == 0 && lb == 1 && StubCounts.Queries == 99 && StubCounts.QueryDisposes == 99, $"queries: two worlds in turn x50 leave one live query (a {la}, b {lb}; made {StubCounts.Queries}, disposed {StubCounts.QueryDisposes})");
            StubCounts.Reset();
            for (int i = 0; i < 20; i++) new AITileReader(b.W);
            Check(StubCounts.Queries == 0 && StubCounts.QueryDisposes == 0, $"queries: the same world again makes none and disposes none (made {StubCounts.Queries}, disposed {StubCounts.QueryDisposes})");
            b.W.IsCreated = false; StubCounts.Reset();
            var ra = new AITileReader(a.W);
            Check(StubCounts.Queries == 1 && StubCounts.QueryDisposes == 0 && ra.Ok, $"queries: leaving a disposed world makes one and disposes nothing (made {StubCounts.Queries}, disposed {StubCounts.QueryDisposes})");
            Console.WriteLine($"QUERIES two worlds in turn x50: live a {la}, b {lb}");
        }
    }
#endif

    sealed class Hash
    {
        ulong _h = 14695981039346656037UL;
        public void Add(string s) { foreach (char c in s) { _h ^= c; _h *= 1099511628211UL; } _h ^= '\n'; _h *= 1099511628211UL; }
        public override string ToString() => _h.ToString("x16");
    }

    static int2 RandomCell(System.Random r) => new int2(r.Next(-256, 256), r.Next(-256, 256));

    static int Main(string[] args)
    {
        bool timing = Array.IndexOf(args, "--no-timing") < 0;
#if NEWREADER
        Console.WriteLine("reader: new (Read / Cell)");
#else
        Console.WriteLine("reader: old");
#endif
        // ---- 1a. one reader, every public answer, random cells over 64 sub maps
        {
            var s = new Sim(11);
            var tr = new AITileReader(s.W);
            var r = new System.Random(5);
            var h = new Hash(); int bad = 0;
            for (int i = 0; i < 20000; i++)
            {
                var p = RandomCell(r);
                string a = All(tr, p);
                if (a != Oracle(s, p)) { if (bad++ < 3) Console.WriteLine("  mismatch " + a + " | oracle " + Oracle(s, p)); }
                h.Add(a);
                if (i < 12) Console.WriteLine("CELL " + a);
            }
            Check(bad == 0, $"static: all answers equal the oracle ({bad} differ)");
            Console.WriteLine($"DIGEST static 20000 {h}");
        }
        // ---- 1b. ReadFact-shaped reads, a new reader per step of 500 (BeginReadStep), then a reader per 32 (validation)
        {
            var s = new Sim(23);
            var r = new System.Random(7);
            var cells = new List<int2>(); for (int i = 0; i < 12000; i++) cells.Add(RandomCell(r));
            var h = new Hash(); int bad = 0;
            AITileReader tr = null;
            for (int i = 0; i < cells.Count; i++)
            {
                if (i % 500 == 0) tr = new AITileReader(s.W);
                string a = FmtFact(ReadFactTiles(tr, cells[i]));
                if (a != FmtFact(OracleFact(s, cells[i]))) bad++;
                h.Add(a);
            }
            Console.WriteLine($"DIGEST readfact 12000 {h}");
            var hv = new Hash();
            for (int i = 0; i < cells.Count; i++)
            {
                if (i % 32 == 0) tr = new AITileReader(s.W);
                string a = FmtFact(ReadFactTiles(tr, cells[i]));
                if (a != FmtFact(OracleFact(s, cells[i]))) bad++;
                hv.Add(a);
            }
            Check(bad == 0, $"readfact: the planner's tile facts equal the oracle ({bad} differ)");
            Console.WriteLine($"DIGEST validate 12000 {hv}");
        }
        // ---- 1c. one reader kept across 300 frames (FrontierJob, AIBrain.Candidates); the world changes between frames
        {
            var s = new Sim(31);
            var tr = new AITileReader(s.W);
            var r = new System.Random(9);
            var h = new Hash(); int bad = 0; var kinds = new Dictionary<string, int>();
            var hot = new List<int2>(); for (int i = 0; i < 400; i++) hot.Add(RandomCell(r));
            for (int frame = 0; frame < 300; frame++)
            {
                for (int i = 0; i < 300; i++)
                {
                    var p = i % 2 == 0 ? hot[r.Next(hot.Count)] : RandomCell(r);
                    string a = All(tr, p) + " " + FmtFact(ReadFactTiles(tr, p)) + " fr=" + FrontierTiles(tr, p);
                    var of = OracleFact(s, p);
                    string o = Oracle(s, p) + " " + FmtFact(of) + " fr=" + (of.Wall ? 100 + of.Ts : s.Layers(p) is var ls && TopWalk(ls) ? 1 : -1);
                    if (a != o) { if (bad++ < 3) Console.WriteLine("  mismatch f" + frame + " " + a + " | oracle " + o); }
                    h.Add(a);
                }
                int n = 1 + r.Next(3);
                for (int k = 0; k < n; k++) { string kind = s.Mutate(); kinds.TryGetValue(kind, out int c); kinds[kind] = c + 1; }
            }
            Check(bad == 0, $"long-lived reader: answers follow every world change ({bad} differ)");
            var ks = new List<string>(); foreach (var kv in kinds) ks.Add(kv.Key + "=" + kv.Value); ks.Sort();
            Console.WriteLine($"DIGEST frames 90000 {h} (changes: {string.Join(" ", ks)})");
        }
        // ---- 1d. the registry query: one per reader made (old) or one per world kept (new); a destroyed world's query is not used
        {
            var s = new Sim(41);
            StubCounts.Reset();
            for (int i = 0; i < 100; i++) new AITileReader(s.W).HasWall(new int2(i, i), out _, out _, out _);
            Console.WriteLine($"QUERIES 100 readers: made {StubCounts.Queries}, disposed {StubCounts.QueryDisposes}, live after {s.W.D.LiveQueries.Count}");
            var s2 = new Sim(41);   // another world (a new save): the same answers
            var a1 = All(new AITileReader(s.W), new int2(3, 5)); var a2 = All(new AITileReader(s2.W), new int2(3, 5));
            Check(a1 == a2 && a1 == Oracle(s2, new int2(3, 5)), "second world: the reader reads that world");
            s.W.D.LiveQueries.Clear();   // the first world's queries disposed with it
            Check(All(new AITileReader(s.W), new int2(7, 9)) == Oracle(s, new int2(7, 9)), "a disposed query is made again");
        }
        // ---- 1e. 칸 읽기 빠른 길 2: the other per-cell callers
        Callers();
#if LOADED
        // ---- 1h. 기지범위LLM S2: Loaded(p, out bare) — the sub map in the registry, alive, with its layer buffer; bare = no layer
        // set on the tile (Read gives the default tile there); a reader kept across frames follows the world's changes
        {
            var s = new Sim(53);
            var tr = new AITileReader(s.W);
            var r = new System.Random(13);
            int bad = 0, unl = 0, bare = 0, set = 0;
            for (int frame = 0; frame < 100; frame++)
            {
                for (int i = 0; i < 300; i++)
                {
                    var p = RandomCell(r);
                    bool got = tr.Loaded(p, out bool gotBare);
                    int2 key = new int2(p.x >> 6, p.y >> 6);
                    var st = s.Store(key);
                    bool want = st != null, wantBare = false;
                    if (want) { wantBare = true; int lx = p.x - key.x * 64, ly = p.y - key.y * 64; foreach (var b in st.Items) { var l = b.data; if (l.GetByRef(lx, ly)) { wantBare = false; break; } } }
                    if (got != want || gotBare != wantBare) { if (bad++ < 3) Console.WriteLine($"  loaded mismatch {p.x},{p.y}: {got}/{gotBare} | oracle {want}/{wantBare}"); }
                    if (!want) unl++; else if (wantBare) bare++; else set++;
                    // the same reader's Read agrees: not loaded or bare is the default tile alone
                    if (!want || wantBare) { var ls = tr.Layers(p); if (ls.Count != 1 || !ls[0].Equals(TileAccessor.DefaultTile)) bad++; }
                }
                s.Mutate();
            }
            Console.WriteLine($"LOADED 30000: unloaded {unl}, bare {bare}, set {set}, differ {bad}");
            Check(bad == 0 && unl > 0 && bare > 0 && set > 0, $"loaded: Loaded / bare equal the oracle across world changes ({bad} differ; unloaded {unl}, bare {bare}, set {set} of 30000)");
        }
#endif
        // ---- 1f. 칸 읽기 빠른 길 3: the callers left; 1g. the TEST ONLY watch and the per-world query (new build)
        Callers3();
#if CALLERS3
        Watch();
#endif
        if (timing) Cost();
        Console.WriteLine(_fail == 0 ? "TILEREAD CHECKS OK" : $"TILEREAD FAILED {_fail}");
        return _fail;
    }
    static bool TopWalk(List<TileCD> ls) { TileCD best = default; foreach (var t in ls) if (t.tileType.GetSurfacePriority() > best.tileType.GetSurfacePriority()) best = t; return best.tileType.IsWalkableTile(); }

    // ---------------------------------------------------------------- 2. cost
    static void Cost()
    {
        var s = new Sim(53);
        // a search's read order: a flood from the start, spatially coherent like FindJob's pops (cells across ~9 sub maps)
        var order = new List<int2>(); var seen = new HashSet<int2>(); var q = new Queue<int2>();
        q.Enqueue(new int2(10, 10)); seen.Add(new int2(10, 10));
        while (order.Count < 20000)
        {
            var c = q.Dequeue(); order.Add(c);
            foreach (var d in new[] { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) })
                if (seen.Add(c + d)) q.Enqueue(c + d);
        }
        Console.WriteLine($"COST cells per run {order.Count}; sub map layers {AvgLayers(s):F1} on average; Mono {(Type.GetType("Mono.Runtime") != null ? "yes" : "no")}");
        Run("search step (reader per 1000 cells, ReadFact tiles)", order, 1000, (tr, p) => ReadFactTiles(tr, p).Wall ? 1 : 0, s);
        Run("validation (reader per 32 cells, ReadFact tiles)", order, 32, (tr, p) => ReadFactTiles(tr, p).Wall ? 1 : 0, s);
        Run("frontier (one reader, HasWall + Walkable)", order, int.MaxValue, (tr, p) => FrontierTiles(tr, p), s);
        Run("single HasWall (one reader)", order, int.MaxValue, (tr, p) => tr.HasWall(p, out _, out _, out _) ? 1 : 0, s);
        // 칸 읽기 빠른 길 2: the callers' patterns (what this build's callers read; in the new build also the old pattern on
        // the new reader, "old pattern"). A view's cells in observation order; the grids' cells in their order.
        var view = new List<int2>(); for (int x = -15; x <= 15; x++) for (int z = -8; z <= 8; z++) view.Add(new int2(10 + x, 10 + z));
        var views = new List<int2>(); while (views.Count < 20000) views.AddRange(view);
        var obs = new Obs(false); var obsGrid = new Obs(true); var warm = new List<(int type, int set)>();
        Func<AITileReader, int2, int> observe = (tr, p) => { if (obs.wallTiles.Count > 4096) obs.Clear(); ObserveCell(tr, p, obs); return obs.walls; };
        Func<AITileReader, int2, int> observeGrid = (tr, p) => { if (obsGrid.gridLayers.Count > 8192) obsGrid.Clear(); ObserveCell(tr, p, obsGrid); return obsGrid.walls; };
        Func<AITileReader, int2, int> edge = (tr, p) => { bool water = IsWater(tr, p); bool gw = water && !IsLava(tr, p); bool pass = !water && tr.Walkable(p); bool np = IsImmune(tr, p); bool wall = !pass && !gw && DoorWall(tr, p); return (pass ? 1 : 0) + (np ? 2 : 0) + (wall ? 4 : 0); };
        Func<AITileReader, int2, int> place = (tr, p) => { bool pass = tr.Walkable(p) && !IsWater(tr, p); bool np = IsImmune(tr, p); bool dug = IsDug(tr, p); bool water = IsWater(tr, p) && !IsLava(tr, p); return (pass ? 1 : 0) + (np ? 2 : 0) + (dug ? 4 : 0) + (water ? 8 : 0); };
        Func<AITileReader, int2, int> warmF = (tr, p) => { WarmCell(tr, p, warm); return warm.Count; };
        Run("observation cell (reader per 527-cell view, grid off)", views, view.Count, observe, s);
        Run("observation cell (reader per 527-cell view, scene grid on)", views, view.Count, observeGrid, s);
        Run("edge grid cell (IsWater, IsLava, Walkable, IsImmune, DoorWall; reader per 3721)", order, 3721, edge, s);
        Run("place grid cell (Walkable, IsWater x2, IsImmune, IsDug, IsLava; reader per 441)", order, 441, place, s);
        Run("scene warm-up cell (one reader, layer list)", views, int.MaxValue, warmF, s);
#if CALLERS2
        Run("fill (the call's reader, 40 water tiles a call)", order, 40, (tr, p) => IsWater(tr, p) ? 1 : 0, s);
        Run("old pattern: observation cell (grid off)", views, view.Count, (tr, p) => { if (obs.wallTiles.Count > 4096) obs.Clear(); OldObserveCell(tr, p, obs); return obs.walls; }, s);
        Run("old pattern: observation cell (scene grid on)", views, view.Count, (tr, p) => { if (obsGrid.gridLayers.Count > 8192) obsGrid.Clear(); OldObserveCell(tr, p, obsGrid); return obsGrid.walls; }, s);
        Run("old pattern: edge grid cell", order, 3721, (tr, p) => { bool water = IsWater(tr, p); bool gw = water && !IsLava(tr, p); bool pass = !water && tr.Walkable(p); bool np = OldIsImmune(tr, p); bool wall = !pass && !gw && OldDoorWall(tr, p); return (pass ? 1 : 0) + (np ? 2 : 0) + (wall ? 4 : 0); }, s);
        Run("old pattern: place grid cell", order, 441, (tr, p) => { bool pass = tr.Walkable(p) && !IsWater(tr, p); bool np = OldIsImmune(tr, p); bool dug = OldIsDug(tr, p); bool water = IsWater(tr, p) && !IsLava(tr, p); return (pass ? 1 : 0) + (np ? 2 : 0) + (dug ? 4 : 0) + (water ? 8 : 0); }, s);
        Run("old pattern: scene warm-up cell", views, int.MaxValue, (tr, p) => { OldWarmCell(tr, p, warm); return warm.Count; }, s);
        Run("old pattern: fill (a reader per water tile)", order, 1, (tr, p) => IsWater(tr, p) ? 1 : 0, s);
#else
        Run("fill (a reader per water tile)", order, 1, (tr, p) => IsWater(tr, p) ? 1 : 0, s);
#endif
        // 칸 읽기 빠른 길 3: the callers left (this build's pattern; in the new build also the old pattern on the new reader)
        var hc = NewCaches();
        Run("gather roots cell (IsRoot; reader per 527-cell view)", views, view.Count, (tr, p) => IsRoot3(tr, p) ? 1 : 0, s);
        Run("judge hits cell (JudgeDigs' hits, root damage on; one reader)", order, int.MaxValue, (tr, p) => Hits3(tr, p, 7, hc[0], hc[1]), s);
        Run("footprint cell (LayersOn, 1x1; reader per 4 cells)", order, 4, (tr, p) => LayersOn3(tr, p, new int2(1, 1)).Count, s);
#if CALLERS3
        Run("old pattern: gather roots cell", views, view.Count, (tr, p) => Old3IsRoot(tr, p) ? 1 : 0, s);
        Run("old pattern: judge hits cell", order, int.MaxValue, (tr, p) => Old3Hits(tr, p, 7, hc[2], hc[3]), s);
        Run("old pattern: footprint cell", order, 4, (tr, p) => Old3LayersOn(tr, p, new int2(1, 1)).Count, s);
#endif
    }
    static double AvgLayers(Sim s) { int n = 0, l = 0; foreach (var k in s.Reg.Keys) { var st = s.Store(k); if (st == null) continue; n++; l += st.Items.Length; } return n == 0 ? 0 : l / (double)n; }

    static void Run(string name, List<int2> cells, int perReader, Func<AITileReader, int2, int> read, Sim s)
    {
        long sink = 0;
        for (int w = 0; w < 3; w++) sink += Pass(cells, perReader, read, s);   // JIT warm-up
        var ms = new List<double>();
        StubCounts.Reset(); long gc0 = GC.CollectionCount(0);
        long bytes0 = GC.GetTotalMemory(false);
        for (int rep = 0; rep < 15; rep++)
        {
            var sw = Stopwatch.StartNew();
            sink += Pass(cells, perReader, read, s);
            sw.Stop();
            ms.Add(sw.Elapsed.TotalMilliseconds * 1000.0 / cells.Count);
        }
        long gcs = GC.CollectionCount(0) - gc0;
        ms.Sort();
        double per = 15.0 * cells.Count / 1000.0;
        Console.WriteLine($"COST {name}: p50 {ms[ms.Count / 2]:F3} ms / 1000 cells (min {ms[0]:F3}, max {ms[ms.Count - 1]:F3}); per 1000 cells: " +
            $"map {StubCounts.MapGets / per:F0}, Exists {StubCounts.Exists / per:F0}, HasBuffer {StubCounts.HasBuffer / per:F0}, GetBuffer {StubCounts.GetBuffer / per:F0}, " +
            $"queries made {StubCounts.Queries / per:F1}, version reads {StubCounts.Versions / per:F0}; gen0 GCs {gcs} (sink {sink % 7})");
    }
    static long Pass(List<int2> cells, int perReader, Func<AITileReader, int2, int> read, Sim s)
    {
        long sum = 0; AITileReader tr = null;
        for (int i = 0; i < cells.Count; i++)
        {
            if (tr == null || (perReader != int.MaxValue && i % perReader == 0)) tr = new AITileReader(s.W);
            sum += read(tr, cells[i]);
        }
        return sum;
    }
}
