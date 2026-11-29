// AIFarmPlanView — 기지 설계 ①단계 B11 (설계 2026-11-15-기지설계-1단계 design.md 6.2 '계획 기준 한 곳 PlanView' 고침 2 M5 · 고침 3 N4 H9,
// 9장 B11 줄): the farm goal's counts by the farm plan — one place the hoe count, the end of the goal, the tools and the report read.
// The game reads the tiles (AIFarm.PlanTake, the game thread); here only the rules. Unity-free: core-tests FARMVIEW.
//   tiles        the plan's tiles: each crop's patch (the record's patches, 2.2) inside the farm zones now; with no patch (the fit was not
//                known) every farm zone tile, for any plan crop (Seed ""); review-b11 좋음 9: patches with a plan crop that has none (its
//                ground lists not read) — the zone tiles no patch holds, for those crops only (Seed "?")
//   group        a tile's crops: its patch's seed · every plan crop ("") · the crops with no patch ("?")
//   PlanSeeds    the plan crops' seeds only (my bag + the main base's chests I would fetch from); keep_seeds and seeds out of the plan
//                do not count (M5, review-b11 확인 6)
//   Room         a tile the hoe could till for the plan (AIFarmPlotOrder.PlanRoom: the hoe's rule without the view, and the crop's ground)
//   Want         by group: min(its tiles − its tilled tiles (anyone's), its seeds − my empty tiles of it), at most its Room — summed (no
//                new plot worth asking a hoe for when no tile of the crop can be tilled, or for a crop I have no seed of: the ground fix
//                (B12) is not here yet). Hoe · RoomOut: the Room tiles of the groups with a Want only
//   Plantable    an empty plan tile of mine in view whose group's seed I have (review-b11 꼭 1)
//   SeedsAvail   a plan crop short of its tiles whose seed I have, or Plantable (꼭 1: the tilled empty tiles still to plant)
//   Plots·InView my plots inside the farm zones only (an old plot outside: not counted — N4 '화면 밖 옛 칸')
//   Empty        my empty tilled plan tiles in view (an old empty plot outside the plan: not counted — N4 '계획 밖 옛 빈 칸')
//   NothingLeft  nothing for me to do on a plan tile now: no Want (to till with a seed for it) and nothing Plantable — the farm goal
//                ends (N4 '남이 다 일굼', plots 0 too; keep_seeds only, M5). review-b11 꼭 2: the end and taking the goal (CanFarm)
//                read this one count
//   OthersEmpty  others' empty tilled plan tiles in view whose seed I have (the report: put the seeds in a base chest)
//   Order        the plan seeds I have, the most short first (plant without an item)
using System;
using System.Collections.Generic;

/// <summary>One plan tile as the game read it now.</summary>
public struct FarmPlanTile
{
    public int X, Y;
    public string Seed;      // the patch's seed; "" no patches (any plan crop)
    public bool InView;
    public bool Tilled;      // tilled ground (empty or with a crop)
    public bool Crop;        // a crop on it (in view; out of view: not known, false)
    public bool Mine;        // one of my plots
    public bool Room;        // AIFarmPlotOrder.PlanRoom (untilled, the hoe's rule without the view, the crop's ground)
}

public sealed class FarmPlanViewInput
{
    public BasePlanFarm Farm;
    public readonly List<FarmPlanTile> Tiles = new List<FarmPlanTile>();
    public readonly Dictionary<string, int> Seeds = new Dictionary<string, int>(StringComparer.Ordinal);   // plan seed → my bag + base chests
    public int ZonePlots, ZoneInView;   // my plots inside the farm zones, of them in view
}

public sealed class FarmPlanView
{
    public const string Any = "", NoPatch = "?";   // a tile's group: every plan crop (no patches) · the crops with no patch (좋음 9)
    public int PlanSeeds, Want, Plots, InView, Room, RoomInView, Tilled, OthersEmpty;
    public int Left;   // plan total − tilled plan tiles (the plan's tiles still to till, whether the zones have room for them or not)
    public bool SeedsAvail, NothingLeft, Plantable;
    public readonly List<(int x, int y)> Empty = new List<(int x, int y)>();             // my empty plan tiles in view
    public readonly List<(int x, int y)> Hoe = new List<(int x, int y)>();               // Room tiles in view of a group with a Want (the hoe's candidates)
    public readonly List<(int x, int y)> RoomOut = new List<(int x, int y)>();           // Room tiles out of view of a group with a Want (the walk, G8)
    public readonly Dictionary<(int x, int y), string> SeedOf = new Dictionary<(int x, int y), string>();
    public readonly Dictionary<string, int> Short = new Dictionary<string, int>(StringComparer.Ordinal); // plan seed → its tiles − its tilled plan tiles
    public readonly List<string> Order = new List<string>();
    readonly HashSet<string> _plan = new HashSet<string>(StringComparer.Ordinal), _noPatch = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Whether seed is planted on tile t by the plan: its group's crop (seed null: any of the group, as before). review-b11 확인 8: a
    /// tile with no patch takes the plan's crops only — keep_seeds and seeds out of the plan not.</summary>
    public bool PlantOn((int x, int y) t, string seed) => SeedOf.TryGetValue(t, out var g) && (seed == null || InGroup(g, seed));
    bool InGroup(string group, string seed) => group == Any ? _plan.Contains(seed) : group == NoPatch ? _noPatch.Contains(seed) : group == seed && _plan.Contains(seed);
    /// <summary>review-b11 꼭 2: the farm goal with the plan ends (GoalDone) — nothing for me on a plan tile and nothing ripe or dry in
    /// view; CanFarm takes the goal only when it would not end at once (the same count, !Ends).</summary>
    public bool Ends(int ripe, int dry) => NothingLeft && ripe == 0 && dry == 0;
    /// <summary>A plan crop's seed (one with tiles).</summary>
    public bool IsPlanSeed(string seed) => seed != null && _plan.Contains(seed);

    /// <summary>The plan crops (tiles &gt; 0) that have no patch while others do — their tiles are the zone's tiles no patch holds (좋음 9).</summary>
    public static List<string> NoPatchCrops(BasePlanFarm f)
    {
        var l = new List<string>();
        if (f == null || f.Patches.Count == 0) return l;
        var patched = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in f.Patches) if (!string.IsNullOrEmpty(p.Seed)) patched.Add(p.Seed);
        foreach (var c in f.Crops) if (c.Tiles > 0 && !string.IsNullOrEmpty(c.Seed) && !patched.Contains(c.Seed) && !l.Contains(c.Seed)) l.Add(c.Seed);
        return l;
    }

    /// <summary>review-b11 꼭 3 (B10's Settle for the farm goal): every plan crop's ground list read empty (none null) — the lists taken as
    /// not read: all null (the tile fits). Returns whether it did.</summary>
    public static bool SettleGrounds(IDictionary<string, List<string>> grounds)
    {
        if (grounds == null || grounds.Count == 0) return false;
        foreach (var g in grounds.Values) if (g == null || g.Count > 0) return false;
        foreach (var k in new List<string>(grounds.Keys)) grounds[k] = null;
        return true;
    }

    public static FarmPlanView Make(FarmPlanViewInput i)
    {
        var v = new FarmPlanView();
        if (i?.Farm == null) return v;
        var tiles = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var c in i.Farm.Crops) if (c.Tiles > 0 && !string.IsNullOrEmpty(c.Seed)) tiles[c.Seed] = (tiles.TryGetValue(c.Seed, out int n) ? n : 0) + c.Tiles;
        foreach (var k in tiles.Keys) v._plan.Add(k);
        foreach (var s in NoPatchCrops(i.Farm)) v._noPatch.Add(s);
        int Have(string seed) => seed != null && i.Seeds.TryGetValue(seed, out int n) ? Math.Max(0, n) : 0;
        foreach (var kv in tiles) v.PlanSeeds += Have(kv.Key);
        int noPatchSeeds = 0; foreach (var s in v._noPatch) noPatchSeeds += Have(s);
        int HaveFor(string group) => group == Any ? v.PlanSeeds : group == NoPatch ? noPatchSeeds : tiles.ContainsKey(group) ? Have(group) : 0;
        string GroupOf(string seed) => seed ?? Any;
        var tilledOf = new Dictionary<string, int>(StringComparer.Ordinal);
        var emptyOf = new Dictionary<string, int>(StringComparer.Ordinal);
        var roomOf = new Dictionary<string, int>(StringComparer.Ordinal);
        var room = new List<(FarmPlanTile t, (int x, int y) key, string g)>();
        int tilledAny = 0, tilledNoPatch = 0;
        foreach (var t in i.Tiles)
        {
            var key = (t.X, t.Y);
            if (v.SeedOf.ContainsKey(key)) continue;
            string g = GroupOf(t.Seed);
            v.SeedOf[key] = g;
            if (t.Tilled)
            {
                v.Tilled++;
                if (g == Any) tilledAny++; else if (g == NoPatch) tilledNoPatch++; else tilledOf[g] = (tilledOf.TryGetValue(g, out int n) ? n : 0) + 1;
                if (t.InView && !t.Crop)
                {
                    if (t.Mine) { v.Empty.Add(key); emptyOf[g] = (emptyOf.TryGetValue(g, out int e) ? e : 0) + 1; }
                    else if (HaveFor(g) > 0) v.OthersEmpty++;
                }
                continue;
            }
            if (!t.Room) continue;
            if (g != Any && g != NoPatch && !tiles.ContainsKey(g)) continue;   // a patch of a crop cut to 0: nothing to till
            if (g == NoPatch && v._noPatch.Count == 0) continue;
            v.Room++;
            if (t.InView) v.RoomInView++;
            roomOf[g] = (roomOf.TryGetValue(g, out int rn) ? rn : 0) + 1;
            room.Add((t, key, g));
        }
        foreach (var kv in tiles) v.Short[kv.Key] = Math.Max(0, kv.Value - (tilledOf.TryGetValue(kv.Key, out int n) ? n : 0));
        void Give(int left, Func<string, bool> to)   // tiles with no patch: the tilled ones go to their crops in the plan's order
        {
            foreach (var c in i.Farm.Crops)
            {
                if (left <= 0 || !to(c.Seed ?? "") || !v.Short.TryGetValue(c.Seed ?? "", out int s) || s <= 0) continue;
                int take = Math.Min(s, left); v.Short[c.Seed] = s - take; left -= take;
            }
        }
        if (tilledAny > 0) Give(tilledAny, s => true);
        if (tilledNoPatch > 0) Give(tilledNoPatch, s => v._noPatch.Contains(s));
        int total = Math.Max(0, i.Farm.Total);
        v.Left = Math.Max(0, total - v.Tilled);
        // Want by group (review-b11 꼭 2 · 확인 6): a crop's tiles are tilled only for its seeds I would plant there
        var want = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var g in roomOf.Keys)
        {
            int shortG, haveG = HaveFor(g);
            if (g == Any) shortG = Math.Max(0, total - v.Tilled);
            else if (g == NoPatch) { shortG = 0; foreach (var s in v._noPatch) shortG += v.Short.TryGetValue(s, out int x) ? x : 0; }
            else shortG = v.Short.TryGetValue(g, out int x) ? x : 0;
            int w = Math.Min(shortG, haveG - (emptyOf.TryGetValue(g, out int e) ? e : 0));
            want[g] = Math.Max(0, Math.Min(w, roomOf[g]));
            v.Want += want[g];
        }
        foreach (var (t, key, g) in room)   // the hoe's and the walk's tiles, in the input's order, of the groups with a Want
        {
            if (want[g] <= 0) continue;
            if (t.InView) v.Hoe.Add(key); else v.RoomOut.Add(key);
        }
        foreach (var e in v.Empty) if (HaveFor(v.SeedOf[e]) > 0) { v.Plantable = true; break; }
        foreach (var kv in v.Short) if (kv.Value > 0 && Have(kv.Key) > 0) { v.SeedsAvail = true; break; }
        if (v.Plantable) v.SeedsAvail = true;   // 꼭 1: my tilled empty plan tiles with their seed still to plant
        v.NothingLeft = v.Want == 0 && !v.Plantable;
        v.Plots = Math.Max(0, i.ZonePlots);
        v.InView = Math.Max(0, Math.Min(i.ZoneInView, v.Plots));
        var order = new List<string>();
        foreach (var c in i.Farm.Crops) if (c.Tiles > 0 && Have(c.Seed) > 0 && !order.Contains(c.Seed)) order.Add(c.Seed);
        order.Sort((a, b) =>
        {
            int sa = v.Short.TryGetValue(a, out int x) ? x : 0, sb = v.Short.TryGetValue(b, out int y) ? y : 0;
            return sa != sb ? sb.CompareTo(sa) : i.Farm.Crops.FindIndex(c => c.Seed == a).CompareTo(i.Farm.Crops.FindIndex(c => c.Seed == b));
        });
        v.Order.AddRange(order);
        return v;
    }

    /// <summary>The plan's tiles inside the zones: each patch's runs (tile → seed), or every zone tile (seed "") when there is no patch;
    /// with patches and a plan crop that has none (좋음 9), the zone tiles no patch holds (seed "?", those crops only).</summary>
    public static List<(int x, int y, string seed)> PlanTiles(BasePlanFarm f, Func<int, int, bool> inZone, IEnumerable<(int x, int y)> zoneTiles, int max)
    {
        var res = new List<(int x, int y, string seed)>();
        if (f == null) return res;
        var seen = new HashSet<(int, int)>();
        bool any = false;
        foreach (var p in f.Patches)
        {
            if (string.IsNullOrEmpty(p.Seed)) continue;
            any = true;
            foreach (var r in p.Runs)
                for (int x = r.x0; x <= r.x1 && res.Count < max; x++)
                    if ((inZone == null || inZone(x, r.y)) && seen.Add((x, r.y))) res.Add((x, r.y, p.Seed));
        }
        if (zoneTiles == null || any && NoPatchCrops(f).Count == 0) return res;
        foreach (var t in zoneTiles) { if (res.Count >= max) break; if (seen.Add((t.x, t.y))) res.Add((t.x, t.y, any ? NoPatch : Any)); }
        return res;
    }

    /// <summary>
    /// HEAD 추가 고침 (확인 4 벗어난 점 2): with a design and no farm plan to go by, the farm zone tile nearest to (mx, my) that skip
    /// leaves (the game: not in view) — the walk to the zone, so the member does not stand waiting for the plan. false: none.
    /// </summary>
    public static bool NearestZoneTile(IEnumerable<(int x1, int y1, int x2, int y2)> rects, int mx, int my, Func<int, int, bool> skip, out (int x, int y) at)
    {
        at = default; long best = long.MaxValue; int n = 0;
        if (rects == null) return false;
        foreach (var r in rects)
            for (int y = Math.Min(r.y1, r.y2); y <= Math.Max(r.y1, r.y2) && n < 1 << 14; y++)
                for (int x = Math.Min(r.x1, r.x2); x <= Math.Max(r.x1, r.x2) && n < 1 << 14; x++)
                {
                    n++;
                    if (skip != null && skip(x, y)) continue;
                    long dx = x - mx, dy = y - my, d = dx * dx + dy * dy;
                    if (d < best) { best = d; at = (x, y); }
                }
        return best != long.MaxValue;
    }

    /// <summary>review-b11 확인 5: the farm zones' tiles of two records differ (a same point design moved them) — the patches are stale.</summary>
    public static bool ZonesDiffer(BasePlanRecord a, BasePlanRecord b)
    {
        HashSet<(int, int)> Tiles(BasePlanRecord r)
        {
            var s = new HashSet<(int, int)>();
            if (r == null) return s;
            foreach (var z in r.Zones) if (z.Kind == "farm") foreach (var q in z.Rects) for (int x = q.x1; x <= q.x2 && s.Count < 1 << 16; x++) for (int y = q.y1; y <= q.y2; y++) s.Add((x, y));
            return s;
        }
        return !Tiles(a).SetEquals(Tiles(b));
    }

    /// <summary>The report line for others' empty plan tiles (6.2: ① has no seed moving) — "" with none.</summary>
    public string OthersLine() => OthersEmpty > 0 ? $"남의 빈 칸 {OthersEmpty} — 씨앗을 기지 상자에 넣으면 그 멤버가 심을 수 있음" : "";
}
