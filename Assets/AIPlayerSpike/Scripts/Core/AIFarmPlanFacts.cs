// AIFarmPlanFacts — 기지 설계 ①단계 B10 (설계 2026-11-15-기지설계-1단계 design.md 4.2 · 5.2 · 5.4 사실 1·1′·4 · 설계 1·2, 9장 B10 줄):
// the farm_plan's facts and its ground fit — the rules only, the game reads the tables and tiles (AIBasePlan.cs FarmRead, the game
// thread). Unity-free: core-tests FARMPLAN.
//   Grows        a seed → the hoeable tilesets it grows on (5.4 사실 1′, HEAD 고침 3 H2): for each hoeable tileset its tilled ground
//                items (dugUpGround · wateredGround of that tileset) — the seed's refuse list (1757427560) has the item → no; the
//                seed's own list (-789473209) has the item → yes; else the item's own list (-789473209) has the seed → yes.
//                seedable tilesets are not looked at (사실 5). A table not known (no hoeable list or no item read): nothing.
//   the zone     the farm zones' tiles as the game read them: '.' untilled hoeable ground, ',' ground the hoe cannot till, 'd' tilled
//                and empty, 'p' a crop; the ground's tileset; next to water or lava (사실 14: a pit there fills with water)
//   Ok · Fix     per seed for the fact line (5.2): tiles of its ground (. d p) / tiles a block could turn to its ground — untilled
//                (. ,), not of its ground, not next to water, as many as the blocks of its ground the members have (bags + the
//                chests remembered); 0 with baseplan-ground.off (the ground fix is off: blocks change nothing)
//   Attach       (바닥 붙이기, 5.2) the accepted crops in the answer's order take their tiles one by one — first the free tiles of
//                their ground, then (ground fix on) a fixable tile for each block left. What is still short stays planned when
//                widening can bring that ground (digging on and the ground is in the region around the farm zones: the dug tiles
//                are the region's ground [추정 5.4]) — S-farm widens then; else the crop is cut to what it took ("바닥 블록이 없어
//                n칸만", F6 waits for blocks: Short and the blocks counted then are kept). A seed with no hoeable ground: cut to 0.
//                A table not known: nothing attached, nothing cut (the lower risk: the plan is not shrunk on a missing read).
//   PlanLines    the farm plan as the base_plan's fact lines (BasePlanInput.FarmLines: the total and the grounds per crop)
//   Report       the farm plan in one line (the upper report's farm.plan, '/ai base 설계')
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>The game's ground tables (5.4 사실 1′ · 4), read once a world on the game thread.</summary>
public sealed class FarmGroundTable
{
    public readonly List<string> Hoeable = new List<string>();                                                       // hoeable tilesets (the game's order)
    public readonly Dictionary<string, List<string>> Items = new Dictionary<string, List<string>>(StringComparer.Ordinal);       // tileset → its dugUpGround · wateredGround items
    public readonly Dictionary<string, List<string>> ItemAllows = new Dictionary<string, List<string>>(StringComparer.Ordinal);  // a ground item → its own -789473209 list
    public readonly Dictionary<string, string> Blocks = new Dictionary<string, string>(StringComparer.Ordinal);                  // tileset → its ground block item (TileType.ground)
    public bool Failed;        // review-b10 확인 3: a list of the table could not be read — the table is not known (not 'no list')
    public bool Known => !Failed && Hoeable.Count > 0 && Items.Count > 0;
}

/// <summary>One farm zone tile as the game read it.</summary>
public struct FarmZoneTile
{
    public int X, Y;
    public char Code;          // '.' untilled hoeable · ',' the hoe cannot till · 'd' tilled, empty · 'p' a crop
    public string Ground;      // the ground's tileset ("" not known)
    public bool NearWater;     // water or lava 4-next to it
    public bool NoDig;         // review-b10 좋음 5 (5.4 사실 7): ground the shovel cannot dig (Obsidian · ExcavationBorder · nonDiggableGroundTilesets)
    public bool NearRail;      // 기지 설계 3판 4.1 C4b: within 2 of rail or laid floor — the hoe would dig them out, the script does not till it (no room)
}

/// <summary>What the fit of the crops' grounds reads (made at the farm_plan read).</summary>
public sealed class FarmFit
{
    public bool Known;                                                                                                  // the ground table read (Grows answered)
    public readonly Dictionary<string, List<string>> SeedGrounds = new Dictionary<string, List<string>>(StringComparer.Ordinal); // seed → tilesets it grows on
    public readonly Dictionary<string, List<string>> SeedItems = new Dictionary<string, List<string>>(StringComparer.Ordinal);   // seed → those tilesets' tilled ground items (the record's ground)
    public readonly List<FarmZoneTile> Zone = new List<FarmZoneTile>();
    public readonly HashSet<string> Region = new HashSet<string>(StringComparer.Ordinal);                               // ground tilesets around the farm zones
    public readonly Dictionary<string, int> Blocks = new Dictionary<string, int>(StringComparer.Ordinal);               // tileset → its ground blocks the members have
    public readonly Dictionary<string, string> BlockItems = new Dictionary<string, string>(StringComparer.Ordinal);     // tileset → its block item (words)
    public bool GroundOn = true, DigOn = true;
    // review-b10 확인 3 · 좋음 9: what could not be read is 'not known', not 'none' — a seed whose lists were not read (its crop as
    // answered, no fact numbers); the zone not read whole (a tile not loaded, no tile read: Known false too, the room '모름')
    public readonly HashSet<string> SeedUnknown = new HashSet<string>(StringComparer.Ordinal);
    public bool ZoneKnown = true;
    public List<string> Grounds(string seed) => seed != null && SeedGrounds.TryGetValue(seed, out var l) ? l : new List<string>();
    public bool Unknown(string seed) => SeedUnknown.Contains(seed ?? "");
}

/// <summary>One crop after the fit: its tiles (cut or not), its ground items, what was cut and the blocks counted then.</summary>
public sealed class FarmFitCrop
{
    public string Seed = "", Why = "";
    public int Tiles, Short, Blocks = -1;
    public readonly List<string> Ground = new List<string>();
    public string Warning = "";
    // B11 (5.4-2 'patches', 6.2 plant): the zone tiles this crop took in the fit (its ground first, then the fixable ones) — the
    // record's patch of the crop; none when the fit is not known
    public readonly List<(int x, int y)> Taken = new List<(int x, int y)>();
}

public static class AIFarmPlanFacts
{
    static string I(int v) => v.ToString(CultureInfo.InvariantCulture);

    /// <summary>The hoeable tilesets seed grows on (5.4 사실 1′: refuse list → the seed's list → the ground item's list).</summary>
    public static List<string> Grows(string seed, IList<string> refuse, IList<string> allow, FarmGroundTable t)
    {
        var l = new List<string>();
        if (string.IsNullOrEmpty(seed) || t == null || !t.Known) return l;
        foreach (var ts in t.Hoeable)
        {
            if (!t.Items.TryGetValue(ts, out var items)) continue;
            foreach (var item in items)
            {
                if (string.IsNullOrEmpty(item) || refuse != null && refuse.Contains(item)) continue;
                bool yes = allow != null && allow.Contains(item) || t.ItemAllows.TryGetValue(item, out var back) && back != null && back.Contains(seed);
                if (yes) { l.Add(ts); break; }
            }
        }
        return l;
    }

    /// <summary>The tilled ground items of these tilesets (the record's crop ground, 2.2).</summary>
    public static List<string> ItemsOf(IList<string> tilesets, FarmGroundTable t)
    {
        var l = new List<string>();
        if (tilesets == null || t == null) return l;
        foreach (var ts in tilesets) if (t.Items.TryGetValue(ts, out var items)) foreach (var i in items) if (!string.IsNullOrEmpty(i) && !l.Contains(i)) l.Add(i);
        return l;
    }

    static bool Usable(char c) => c == '.' || c == 'd' || c == 'p';
    static bool Fixable(char c) => c == '.' || c == ',';

    /// <summary>
    /// review-b10 좋음 5 (5.4-2 · 사실 7): the zone tiles a block may turn — untilled ('.', ','), not next to water, not ground the
    /// shovel cannot dig, and not one of the 8 around a tilled tile ('d', 'p': the user's tilled farm and its edge are left alone).
    /// </summary>
    public static bool[] FixOk(FarmFit fit)
    {
        var ok = new bool[fit?.Zone.Count ?? 0];
        if (fit == null) return ok;
        var tilled = new HashSet<(int, int)>();
        foreach (var t in fit.Zone) if (t.Code == 'd' || t.Code == 'p') tilled.Add((t.X, t.Y));
        for (int i = 0; i < fit.Zone.Count; i++)
        {
            var t = fit.Zone[i];
            if (!Fixable(t.Code) || t.NearWater || t.NoDig) continue;
            bool near = false;
            for (int dy = -1; dy <= 1 && !near; dy++) for (int dx = -1; dx <= 1; dx++) if ((dx != 0 || dy != 0) && tilled.Contains((t.X + dx, t.Y + dy))) { near = true; break; }
            ok[i] = !near;
        }
        return ok;
    }

    /// <summary>
    /// review-b10 확인 3: every seed's ground came back empty — the lists were misread, not 'nothing grows': all are 'not known' (their
    /// crops as answered). Returns true when it marked them.
    /// </summary>
    public static bool Settle(FarmFit fit)
    {
        if (fit == null || !fit.Known || fit.SeedGrounds.Count == 0) return false;
        foreach (var kv in fit.SeedGrounds) if (kv.Value != null && kv.Value.Count > 0) return false;
        foreach (var s in fit.SeedGrounds.Keys) fit.SeedUnknown.Add(s);
        return true;
    }

    /// <summary>The farm zones' room for the fact line: tiles a crop can go on now ('.', 'd', 'p'). -1: no farm zone; -2: the zone not read (모름, 좋음 9).</summary>
    public static int Room(FarmFit fit, bool hasZone)
    {
        if (!hasZone || fit == null) return -1;
        if (!fit.ZoneKnown) return -2;
        int n = 0;
        foreach (var t in fit.Zone) if (Usable(t.Code) && !t.NearRail) n++;   // 3판 C4b: a tile the script does not till is no room
        return n;
    }

    /// <summary>The zone tiles of seed's ground ('.', 'd', 'p'). -1: not known.</summary>
    public static int Ok(FarmFit fit, string seed)
    {
        if (fit == null || !fit.Known || !fit.ZoneKnown || fit.Unknown(seed)) return -1;
        var g = fit.Grounds(seed);
        int n = 0;
        foreach (var t in fit.Zone) if (Usable(t.Code) && g.Contains(t.Ground)) n++;
        return n;
    }

    /// <summary>The zone tiles a block of seed's ground could turn (FixOk and not of its ground), at most the blocks. -1: not known.</summary>
    public static int Fix(FarmFit fit, string seed)
    {
        if (fit == null || !fit.Known || !fit.ZoneKnown || fit.Unknown(seed)) return -1;
        if (!fit.GroundOn) return 0;
        var g = fit.Grounds(seed);
        int blocks = 0;
        foreach (var ts in g) blocks += fit.Blocks.TryGetValue(ts, out int b) ? b : 0;
        var ok = FixOk(fit);
        int n = 0;
        for (int i = 0; i < fit.Zone.Count; i++) if (ok[i] && !g.Contains(fit.Zone[i].Ground)) n++;
        return Math.Min(n, blocks);
    }

    /// <summary>"일군 Dirt·일군 Turf" (5.2's ground part) — "" with none.</summary>
    public static string GroundsText(IList<string> tilesets) => tilesets == null || tilesets.Count == 0 ? "" : string.Join("·", ConvertAll(tilesets, ts => "일군 " + ts));

    static List<string> ConvertAll(IList<string> l, Func<string, string> f) { var r = new List<string>(); foreach (var s in l) r.Add(f(s)); return r; }

    /// <summary>The seed's fact-line ground parts filled from the fit (Grounds · GroundOk · GroundFix); nothing when not known.</summary>
    public static void Fill(FarmSeedFact s, FarmFit fit)
    {
        if (s == null || fit == null || !fit.Known || fit.Unknown(s.Seed)) return;
        var g = fit.Grounds(s.Seed);
        s.Grounds = g.Count > 0 ? GroundsText(g) : "괭이로 일굴 수 있는 바닥 없음";
        s.GroundOk = Ok(fit, s.Seed);
        s.GroundFix = Fix(fit, s.Seed);
    }

    /// <summary>
    /// 바닥 붙이기 (5.2): the accepted crops in the answer's order, each with its ground and its tiles — cut to what the zone and the
    /// blocks give when widening cannot bring its ground. A fit not known: the crops as answered, no ground.
    /// </summary>
    public static List<FarmFitCrop> Attach(FarmPlanVerdict v, FarmFit fit)
    {
        var res = new List<FarmFitCrop>();
        if (v == null) return res;
        if (fit == null || !fit.Known || !fit.ZoneKnown)
        {
            foreach (var c in v.Crops) res.Add(new FarmFitCrop { Seed = c.seed, Tiles = c.tiles, Why = c.why ?? "" });
            return res;
        }
        var taken = new bool[fit.Zone.Count];
        var fixOk = FixOk(fit);
        var blocksLeft = new Dictionary<string, int>(fit.Blocks, StringComparer.Ordinal);
        foreach (var c in v.Crops)
        {
            if (fit.Unknown(c.seed)) { res.Add(new FarmFitCrop { Seed = c.seed, Tiles = c.tiles, Why = c.why ?? "" }); continue; }   // 확인 3: its grounds not read — as answered
            var g = fit.Grounds(c.seed);
            var fc = new FarmFitCrop { Seed = c.seed, Why = c.why ?? "" };
            if (fit.SeedItems.TryGetValue(c.seed, out var items)) fc.Ground.AddRange(items);
            int got = 0;
            for (int i = 0; i < fit.Zone.Count && got < c.tiles; i++)
                if (!taken[i] && Usable(fit.Zone[i].Code) && g.Contains(fit.Zone[i].Ground)) { taken[i] = true; got++; fc.Taken.Add((fit.Zone[i].X, fit.Zone[i].Y)); }
            int blocksThen = 0;   // F6: the blocks of its ground the members have (all of them, as BlocksFor counts later)
            foreach (var ts in g) blocksThen += fit.Blocks.TryGetValue(ts, out int b) ? b : 0;
            bool outOfBlocks = false;   // 꼭 1: it stopped on a fixable tile with no block left — more blocks would turn more tiles
            if (fit.GroundOn)
                for (int i = 0; i < fit.Zone.Count && got < c.tiles; i++)
                {
                    var z = fit.Zone[i];
                    if (taken[i] || !fixOk[i] || g.Contains(z.Ground)) continue;
                    string ts = null;
                    foreach (var t in g) if (blocksLeft.TryGetValue(t, out int b) && b > 0) { ts = t; break; }
                    if (ts == null) { outOfBlocks = true; break; }
                    blocksLeft[ts]--; taken[i] = true; got++; fc.Taken.Add((z.X, z.Y));
                }
            int shortBy = c.tiles - got;
            bool widen = false;
            if (shortBy > 0 && fit.DigOn) foreach (var t in g) if (fit.Region.Contains(t)) { widen = true; break; }
            if (shortBy > 0 && !widen)
            {
                fc.Tiles = got; fc.Short = shortBy;
                string where = $"{I(got)}칸만({I(c.tiles)}칸 중, 심는 바닥 {string.Join("·", g)})";
                if (g.Count == 0) fc.Warning = $"{c.seed}: 괭이로 일굴 수 있는 바닥 없음 — 0칸";
                else if (outOfBlocks)
                {
                    fc.Blocks = blocksThen;   // F6 waits for blocks only here (꼭 1)
                    string blocks = BlocksText(fit, g);
                    fc.Warning = $"{c.seed}: 바닥 블록{(blocks != "" ? " " + blocks : "")}이 없어 {where}";
                }
                else if (!fit.GroundOn) fc.Warning = $"{c.seed}: 바닥 고르기가 꺼져 있어(baseplan-ground.off) {where}";
                else fc.Warning = $"{c.seed}: 밭 구역에 그 바닥도 바꿀 칸도 모자라 {where}";
            }
            else fc.Tiles = c.tiles;
            res.Add(fc);
        }
        return res;
    }

    /// <summary>B11: tiles as the record's runs (y, x0, x1) — rows by y (high first, the zone's order), x runs joined.</summary>
    public static List<(int y, int x0, int x1)> Runs(IEnumerable<(int x, int y)> tiles)
    {
        var l = new List<(int x, int y)>();
        if (tiles != null) l.AddRange(tiles);
        l.Sort((a, b) => a.y != b.y ? b.y.CompareTo(a.y) : a.x.CompareTo(b.x));
        var res = new List<(int y, int x0, int x1)>();
        foreach (var t in l)
        {
            if (res.Count > 0 && res[res.Count - 1].y == t.y && t.x <= res[res.Count - 1].x1) continue;   // the same tile twice
            if (res.Count > 0 && res[res.Count - 1].y == t.y && res[res.Count - 1].x1 + 1 == t.x) { var r = res[res.Count - 1]; res[res.Count - 1] = (r.y, r.x0, t.x); continue; }
            res.Add((t.y, t.x, t.x));
        }
        return res;
    }

    static string BlocksText(FarmFit fit, List<string> g)
    {
        var l = new List<string>();
        foreach (var ts in g) if (fit.BlockItems.TryGetValue(ts, out var b) && !string.IsNullOrEmpty(b) && !l.Contains(b)) l.Add(b);
        return string.Join("·", l);
    }

    /// <summary>The farm plan as the base_plan's fact lines (FarmLines): the total and each crop's tiles and ground.</summary>
    public static List<string> PlanLines(BasePlanFarm f)
    {
        var l = new List<string>();
        if (f == null || f.Crops.Count == 0) return l;
        var parts = new List<string>();
        foreach (var c in f.Crops)
        {
            if (c.Tiles <= 0) continue;
            parts.Add($"{c.Seed} {I(c.Tiles)}칸" + (c.Ground.Count > 0 ? $"(심는 바닥 {string.Join("·", c.Ground)})" : ""));
        }
        l.Add($"밭 계획 합계 {I(f.Total)}칸: " + (parts.Count > 0 ? string.Join(", ", parts) : "없음"));
        return l;
    }

    /// <summary>The farm plan in one line (the report, the host summary) — "" with none.</summary>
    public static string Report(BasePlanFarm f)
    {
        if (f == null) return "";
        var sb = new StringBuilder();
        sb.Append("밭 계획 ").Append(I(f.Total)).Append("칸: ");
        var parts = new List<string>();
        foreach (var c in f.Crops)
            parts.Add(c.Short <= 0 ? $"{c.Seed} {I(c.Tiles)}칸"
                : $"{c.Seed} {I(c.Tiles)}칸({(c.Blocks >= 0 ? "바닥 블록이 없어" : c.Ground.Count == 0 ? "일굴 바닥이 없어" : "심을 칸이 모자라")} {I(c.Short)}칸 줄임)");   // 꼭 1: the words by why it was cut
        sb.Append(parts.Count > 0 ? string.Join(", ", parts) : "없음");
        if (f.KeepSeeds.Count > 0) sb.Append(" · 상자에 남길 씨앗 ").Append(string.Join(", ", f.KeepSeeds));
        return sb.ToString();
    }

    /// <summary>
    /// 4.2 F2: the seed kinds the members have now that the plan does not know — not in crops, keep_seeds, nor the kinds the plan's
    /// judge saw (Seen: an answer that leaves a seed out of both lists does not call again for it).
    /// </summary>
    public static List<string> NewSeeds(BasePlanFarm f, IEnumerable<string> seeds)
    {
        var l = new List<string>();
        if (f == null || seeds == null) return l;
        foreach (var s in seeds)
        {
            if (string.IsNullOrEmpty(s) || l.Contains(s) || f.KeepSeeds.Contains(s) || f.Seen.Contains(s)) continue;
            if (f.Crops.Exists(c => c.Seed == s)) continue;
            l.Add(s);
        }
        return l;
    }

    /// <summary>4.2 F6: the crops cut for blocks whose blocks the members have now are more than when it was judged.</summary>
    public static List<string> MoreBlocks(BasePlanFarm f, Func<string, int> blocksNow)
    {
        var l = new List<string>();
        if (f == null || blocksNow == null) return l;
        foreach (var c in f.Crops)
        {
            if (c.Short <= 0 || c.Blocks < 0) continue;
            int now = blocksNow(c.Seed);
            if (now > c.Blocks) l.Add($"{c.Seed} {I(c.Blocks)}→{I(now)}");
        }
        return l;
    }
}
