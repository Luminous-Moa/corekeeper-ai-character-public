using System;
using System.Collections.Generic;
using Pug.Properties;
using PugTilemap;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

public static partial class AIBasePlan
{
    // ------------------------------------------------------------------ B10 the farm plan (4.2 · 5.2 · 5.4 사실 1′ · 4)

    const int FarmZoneMax = 4096, RegionPad = 12, RegionMax = 128;   // the zone tiles read at most; the region around the zones (3.2's widen band +12)
    const int PropAllow = -789473209, PropRefuse = 1757427560;      // 5.4 사실 1′: '이 위에 놓을 수 있음' / the refuse list
    static FarmGroundTable _groundTable;                              // the game's ground tables (read once, kept when known)
    // review-b10-fix 좋음 2: a read that failed (a list unreadable, a throw) is kept and read again 1 · 5 · 15 min later — not every
    // 10 s look with an error line each time
    static FarmGroundTable _groundFailed; static long _groundRetryAt; static int _groundFails;
    static readonly Dictionary<ObjectID, List<string>> _seedGround = new Dictionary<ObjectID, List<string>>();   // seed → the tilesets it grows on
    static readonly Dictionary<ObjectID, bool> _isSeed = new Dictionary<ObjectID, bool>();

    /// <summary>
    /// The farm_plan's read (JudgeAct.Read, the game thread, one frame): the facts (5.2: every seed kind the members have in their bags
    /// and the chests they remember, its crop, growing time, raw effects, its grounds and the zone's tiles of them, the tiles planted)
    /// and the ground fit (AIFarmPlanFacts) — handed to the runner as the map. No design of the base point now: not judged.
    /// </summary>
    static void FarmRead(World server, JudgeFlow flow, JudgeJob job, long now)
    {
        AIAgent who = null;
        foreach (var a in AIAgent.All) if (AIPlayerSpikeMod.IsJoined(a)) { who = a; break; }
        if (who == null) { flow.Unread(job, now, "no member in the world to read with", JudgeFlow.UnreadLongMs); return; }
        var rec = _set?.Find(job.BaseId);
        if (rec == null || !rec.AtPoint(job.X, job.Y)) { flow.MapRead(job, new JudgeMap { CanJudge = false, Why = "이 기지 지점의 설계 없음" }, now); return; }
        if (!AIBasePlanFlow.HasFarmZone(rec)) { flow.MapRead(job, new JudgeMap { CanJudge = false, Why = "밭 구역 없음" }, now); return; }
        if (AIBasePlanFlow.FirstFarmReady(rec, () => FirstFarmSoil(server, AIPlayerSpikeMod.ServerPlayerOf(who), rec)) != true)
        { flow.MapRead(job, new JudgeMap { CanJudge = false, Why = "첫 밭에서 일굴 수 있는 흙을 아직 확인하지 못함" }, now); return; }
        _readBy = who.Id;
        FarmPlanInput facts; FarmFit fit;
        using (AIFrameProf.S("baseplan.farm")) facts = FarmFacts(server, AIPlayerSpikeMod.ServerPlayerOf(who), rec, out fit);
        var jm = AIBasePlanFlow.MapOf(facts, fit);
        if (jm.Payload != null && !string.IsNullOrEmpty(jm.Text)) { if (_text.Count > 8) _text.Clear(); _text[jm.Payload] = jm.Text; _lastText = jm.Text; }
        Log($"farm facts {job.BaseId}: seeds {facts.Seeds.Count} kind(s), farm room {facts.FarmRoom}, grounds {(fit.Known ? "known" : "not known")}, zone {fit.Zone.Count} tile(s), region [{string.Join(",", fit.Region)}]{(jm.CanJudge ? "" : " — not judged: " + jm.Why)}");
        flow.MapRead(job, jm, now);
    }

    static FarmPlanInput FarmFacts(World server, Entity player, BasePlanRecord rec, out FarmFit fit)
    {
        var input = new FarmPlanInput();
        foreach (var m in AIAgent.All) if (AIPlayerSpikeMod.IsJoined(m)) input.Members++;
        var table = GroundTable(server, player);
        fit = new FarmFit { Known = table.Known, GroundOn = GroundOn, DigOn = DigOn };
        var seeds = SeedsNow(server, table, out var blockItems);
        foreach (var kv in table.Blocks) { fit.BlockItems[kv.Key] = kv.Value; fit.Blocks[kv.Key] = blockItems.TryGetValue(kv.Value, out int n) ? n : 0; }
        foreach (var s in seeds.Keys)
        {
            var g = SeedGround(s, table);
            fit.SeedGrounds[s.ToString()] = g;
            fit.SeedItems[s.ToString()] = AIFarmPlanFacts.ItemsOf(g, table);
            if (_seedUnread.Contains(s)) fit.SeedUnknown.Add(s.ToString());   // review-b10 확인 3: its lists were not read — not known
        }
        if (AIFarmPlanFacts.Settle(fit)) Log("farm facts: every seed's ground came back empty — the lists taken as not read (the crops as answered)");
        var crops = FarmZoneRead(server, player, rec, fit);
        foreach (var kv in seeds)
        {
            AIFarm.IsSeed(server, kv.Key, out ObjectID harvest);
            var f = new FarmSeedFact
            {
                Seed = kv.Key.ToString(), Crop = harvest == ObjectID.None ? "" : harvest.ToString(), Bag = kv.Value.bag, Chest = kv.Value.chest,
                GrowSec = AIFarm.GrowSeconds(server, kv.Key), Raw = RawText(server, harvest),
            };
            foreach (var c in crops.Values) if (c.id == kv.Key || harvest != ObjectID.None && c.harvest == harvest) f.Planted++;
            AIFarmPlanFacts.Fill(f, fit);
            input.Seeds.Add(f);
        }
        input.Seeds.Sort((a, b) => a.Count != b.Count ? b.Count.CompareTo(a.Count) : string.CompareOrdinal(a.Seed, b.Seed));
        input.FarmRoom = AIFarmPlanFacts.Room(fit, AIBasePlanFlow.HasFarmZone(rec));
        if (rec.Farm != null) foreach (var c in rec.Farm.Crops) input.Previous.Add((c.Seed, c.Tiles));
        return input;
    }

    // the farm zones' tiles (5.4 사실 4: '.' hoeable ground, ',' not, 'd' tilled, 'p' a crop; next to water) and the region's ground
    // tilesets (the zones' box + RegionPad); the crops on the zone tiles back (tile → its object and harvest)
    static Dictionary<(int x, int y), (ObjectID id, ObjectID harvest)> FarmZoneRead(World server, Entity player, BasePlanRecord rec, FarmFit fit)
    {
        var crops = new Dictionary<(int x, int y), (ObjectID id, ObjectID harvest)>();
        var tr = new AITileReader(server);
        if (!tr.Ok) { fit.Known = false; fit.ZoneKnown = false; return crops; }   // no tile read: the fit is not known (nothing cut, the room '모름': review-b10 좋음 9)
        var zone = new HashSet<(int x, int y)>();
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
        foreach (var r in FarmRects(rec))
        {
            for (int y = r.y1; y <= r.y2 && zone.Count < FarmZoneMax; y++)
                for (int x = r.x1; x <= r.x2 && zone.Count < FarmZoneMax; x++)
                    if (zone.Add((x, y))) { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
        }
        if (zone.Count == 0) return crops;
        var all = AllCrops(server);
        var noDig = NoDigTilesets(server, player);
        // 3판 4.1 C4b: the rail and laid floor round the zone (2 tiles) — a zone tile near one is not tilled by the script (no room)
        var hard = new HashSet<(int x, int y)>();
        for (int y = y0 - AIBasePlanRules.FarmClear; y <= y1 + AIBasePlanRules.FarmClear; y++)
            for (int x = x0 - AIBasePlanRules.FarmClear; x <= x1 + AIBasePlanRules.FarmClear; x++)
            {
                var tt = tr.Top(new Unity.Mathematics.int2(x, y)).tileType;
                if (tt == TileType.rail || tt == TileType.floor || tt == TileType.rug || tt == TileType.litFloor) hard.Add((x, y));
            }
        bool NearHard((int x, int y) q)
        {
            for (int dx = -AIBasePlanRules.FarmClear; dx <= AIBasePlanRules.FarmClear; dx++)
                for (int dy = -AIBasePlanRules.FarmClear; dy <= AIBasePlanRules.FarmClear; dy++) if (hard.Contains((q.x + dx, q.y + dy))) return true;
            return false;
        }
        foreach (var p in zone)
        {
            var c = CellOf(server, player, tr, p.x, p.y);   // the overlay's one cell read (loaded, top ground / tilled, its tileset, hoeable)
            if (!c.Loaded) { fit.Known = false; fit.ZoneKnown = false; continue; }   // review-b10 확인 3: a zone tile not read is not 'no tile' — the fit not known
            char code;
            if (c.TopDug) { if (all.TryGetValue(p, out var crop)) { code = 'p'; crops[p] = crop; } else code = 'd'; }
            else if (c.TopGround) code = c.Hoeable == false ? ',' : '.';
            else continue;   // a wall, a floor, water …: no farm tile
            bool water = false;
            foreach (var d in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) if (tr.Top(new Unity.Mathematics.int2(p.x + d.Item1, p.y + d.Item2)).tileType == TileType.water) { water = true; break; }
            fit.Zone.Add(new FarmZoneTile { X = p.x, Y = p.y, Code = code, Ground = c.TopTileset ?? "", NearWater = water, NoDig = noDig.Contains(c.TopTileset ?? ""), NearRail = hard.Count > 0 && NearHard(p) });
        }
        fit.Zone.Sort((a, b) => a.Y != b.Y ? b.Y.CompareTo(a.Y) : a.X.CompareTo(b.X));   // the same order every read (the fit takes tiles in it)
        int rx0 = x0 - RegionPad, ry0 = y0 - RegionPad, rx1 = Math.Min(x1 + RegionPad, rx0 + RegionMax - 1), ry1 = Math.Min(y1 + RegionPad, ry0 + RegionMax - 1);
        for (int y = ry0; y <= ry1; y++)
            for (int x = rx0; x <= rx1; x++)
            {
                var c = CellOf(server, player, tr, x, y);
                if (c.Loaded && (c.TopGround || c.TopDug) && !string.IsNullOrEmpty(c.TopTileset)) fit.Region.Add(c.TopTileset);
            }
        return crops;
    }

    // every crop entity (GrowingCD or PlantCD) by tile: its object and harvest
    static Dictionary<(int x, int y), (ObjectID id, ObjectID harvest)> AllCrops(World server)
    {
        var res = new Dictionary<(int x, int y), (ObjectID id, ObjectID harvest)>();
        var em = server.EntityManager;
        foreach (var ct in new[] { ComponentType.ReadOnly<GrowingCD>(), ComponentType.ReadOnly<PlantCD>() })
            using (var q = em.CreateEntityQuery(ct, ComponentType.ReadOnly<Unity.Transforms.LocalTransform>(), ComponentType.ReadOnly<ObjectDataCD>()))
            using (var ents = q.ToEntityArray(Allocator.Temp))
                foreach (var e in ents)
                {
                    if (em.HasComponent<EntityDestroyedCD>(e) && em.IsComponentEnabled<EntityDestroyedCD>(e)) continue;
                    var t = AIBody.TileOf(em.GetComponentData<Unity.Transforms.LocalTransform>(e).Position);
                    if (res.ContainsKey((t.x, t.y))) continue;
                    var c = AIFarm.Read(server, e);
                    res[(t.x, t.y)] = (c.id, c.harvest);
                }
        return res;
    }

    // the game's ground tables (5.4 사실 1′ · 4): the hoeable tilesets, each one's tilled ground items and their own lists, its ground
    // block — kept once known (the hoeable list comes from a member's EquipmentSlotConstantCD)
    static FarmGroundTable GroundTable(World server, Entity player)
    {
        if (_groundTable != null && _groundTable.Known) return _groundTable;
        long tick = NowMs;
        if (_groundFailed != null && tick < _groundRetryAt) return _groundFailed;
        var t = new FarmGroundTable();
        bool threw = false;
        try
        {
            var hoe = AIFarm.HoeableTilesets(server, player);
            var lq = AIReadQuery<TileWithTilesetToObjectDataMapCD>.Of(server);
            if (hoe.Count > 0 && lq.CalculateEntityCount() == 1)
            {
                var lookup = lq.GetSingleton<TileWithTilesetToObjectDataMapCD>().lookup;
                foreach (int ts in hoe)
                {
                    string name = ((Tileset)ts).ToString();
                    t.Hoeable.Add(name);
                    var items = new List<string>();
                    foreach (var tt in new[] { TileType.dugUpGround, TileType.wateredGround })
                    {
                        if (!lookup.TryGetValue((tt, (Tileset)ts), out ObjectDataCD od) || od.objectID == ObjectID.None) continue;
                        string item = od.objectID.ToString();
                        if (!items.Contains(item)) items.Add(item);
                        if (!t.ItemAllows.ContainsKey(item)) { t.ItemAllows[item] = PropList(od.objectID, PropAllow, out bool bad); if (bad) t.Failed = true; }   // review-b10 확인 3: a list not read → the table not known
                    }
                    if (items.Count > 0) t.Items[name] = items;
                    if (lookup.TryGetValue((TileType.ground, (Tileset)ts), out ObjectDataCD gd) && gd.objectID != ObjectID.None) t.Blocks[name] = gd.objectID.ToString();
                }
            }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("baseplan: ground tables read failed (grounds not known)", e); t = new FarmGroundTable(); threw = true; }
        if (t.Failed || threw)
        {
            _groundFails++;
            long wait = _groundFails == 1 ? 60_000L : _groundFails == 2 ? 5 * 60_000L : 15 * 60_000L;
            _groundFailed = t; _groundRetryAt = tick + wait;
            Log($"ground tables not known (read failed {_groundFails} time(s)) — read again in {wait / 60_000} min");
        }
        if (t.Known)
        {
            _groundFailed = null; _groundFails = 0;
            _groundTable = t; _seedGround.Clear();
            Log($"ground tables: hoeable [{string.Join(", ", t.Hoeable)}], tilled items {t.Items.Count}, blocks [{string.Join(", ", t.Blocks.Values)}]");
        }
        return t;
    }

    // an item's ObjectID list of a property (5.4 사실 1′: -789473209 '이 위에 놓을 수 있음', 1757427560 the refuse list); none: empty.
    // review-b10 확인 3: failed — the list could not be read (an exception), which is not 'no list'
    static List<string> PropList(ObjectID id, int prop, out bool failed)
    {
        var l = new List<string>();
        failed = false;
        try
        {
            var pr = PugDatabase.GetComponent<ObjectPropertiesCD>(id, 0);
            if (pr.IsValid && pr.TryGetList(prop, out NativeArray<ObjectID> arr, (AllocatorManager.AllocatorHandle)Allocator.Temp))
            {
                try { foreach (var o in arr) l.Add(o.ToString()); }
                finally { arr.Dispose(); }
            }
        }
        catch (Exception e) { failed = true; AIPlayerSpikeMod.LogError($"baseplan: {id} property list {prop} unreadable (not known)", e); }
        return l;
    }

    static readonly HashSet<ObjectID> _seedUnread = new HashSet<ObjectID>();   // review-b10 확인 3: seeds whose lists were not read (not known)

    static List<string> SeedGround(ObjectID seed, FarmGroundTable table)
    {
        if (!table.Known) return new List<string>();
        if (_seedGround.TryGetValue(seed, out var g)) return g;
        var refuse = PropList(seed, PropRefuse, out bool bad1); var allow = PropList(seed, PropAllow, out bool bad2);
        g = AIFarmPlanFacts.Grows(seed.ToString(), refuse, allow, table);
        if (bad1 || bad2) { _seedUnread.Add(seed); Log($"ground of {seed}: its lists not read — not known"); return g; }   // not kept: read again next time
        _seedUnread.Remove(seed);
        _seedGround[seed] = g;
        Log($"ground of {seed}: [{string.Join(", ", g)}]");
        return g;
    }

    // review-b10 좋음 5 (5.4 사실 7): the ground tilesets the shovel cannot dig — Obsidian (2) and ExcavationBorder (72) the shovel itself
    // refuses (ShovelSlot), and the game's nonDiggableGroundTilesets (a member's EquipmentSlotConstantCD); kept once read
    static HashSet<string> _noDigSets;
    static HashSet<string> NoDigTilesets(World server, Entity player)
    {
        if (_noDigSets != null) return _noDigSets;
        var s = new HashSet<string>(StringComparer.Ordinal) { ((Tileset)2).ToString(), ((Tileset)72).ToString() };
        try
        {
            var em = server.EntityManager;
            if (player != Entity.Null && em.HasComponent<PlayerEquipment.EquipmentSlotConstantCD>(player))
            {
                var c = em.GetComponentData<PlayerEquipment.EquipmentSlotConstantCD>(player);
                if (c.nonDiggableGroundTilesets.IsCreated)
                {
                    ref var arr = ref c.nonDiggableGroundTilesets.Value;
                    for (int i = 0; i < arr.Length; i++) s.Add(arr[i].ToString());
                    _noDigSets = s;
                    Log($"ground the shovel cannot dig: [{string.Join(", ", s)}]");
                }
            }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("baseplan: nonDiggableGroundTilesets read failed (Obsidian · ExcavationBorder only)", e); }
        return s;
    }

    static bool IsSeedKind(World server, ObjectID id)
    {
        if (id == ObjectID.None) return false;
        if (!_isSeed.TryGetValue(id, out bool v)) _isSeed[id] = v = AIFarm.IsSeed(server, id);
        return v;
    }

    // every seed kind the members in the world have (bags: AIFarm.SeedsInBag; the main base's chests they remember opened, each chest
    // once — the latest opening) and the ground blocks (the table's block items) the same way. review-b10 확인 4 (5.4-4): bags and the
    // main base's chests only — a chest seen in a dungeon or an outpost is not fetched from (B12), so it does not count
    static Dictionary<ObjectID, (int bag, int chest)> SeedsNow(World server, FarmGroundTable table, out Dictionary<string, int> blocks)
    {
        var seeds = new Dictionary<ObjectID, (int bag, int chest)>();
        blocks = new Dictionary<string, int>(StringComparer.Ordinal);
        var blockSet = new HashSet<string>(table.Blocks.Values, StringComparer.Ordinal);
        var chests = new Dictionary<(int x, int y, ObjectID id), AIBase.ChestMem>();
        foreach (var m in AIAgent.All)
        {
            if (!AIPlayerSpikeMod.IsJoined(m)) continue;
            var p = AIPlayerSpikeMod.ServerPlayerOf(m);
            if (p == Entity.Null) continue;
            foreach (var s in AIFarm.SeedsInBag(server, p)) { seeds.TryGetValue(s.id, out var c); seeds[s.id] = (c.bag + s.count, c.chest); }
            if (blockSet.Count > 0)
            {
                var em = server.EntityManager;
                if (em.HasBuffer<ContainedObjectsBuffer>(p))
                {
                    var buf = em.GetBuffer<ContainedObjectsBuffer>(p, true);
                    for (int i = 0; i < buf.Length; i++)
                    {
                        string n = buf[i].objectID.ToString();
                        if (buf[i].objectID != ObjectID.None && blockSet.Contains(n)) blocks[n] = (blocks.TryGetValue(n, out int b) ? b : 0) + Math.Max(1, buf[i].amount);
                    }
                }
            }
            using (AIAgent.Enter(m))
                foreach (var c in AIBase.BaseChests())
                {
                    if (c.openedUnix == 0 || !AIBasePlanPlace.InMain(new Unity.Mathematics.int2(c.tile.x, c.tile.y))) continue;
                    var key = (c.tile.x, c.tile.y, c.id);
                    if (!chests.TryGetValue(key, out var had) || had.openedUnix < c.openedUnix) chests[key] = c;
                }
        }
        foreach (var c in chests.Values)
            foreach (var kv in c.items)
            {
                if (kv.Value <= 0) continue;
                if (IsSeedKind(server, kv.Key)) { seeds.TryGetValue(kv.Key, out var s); seeds[kv.Key] = (s.bag, s.chest + kv.Value); }
                else { string n = kv.Key.ToString(); if (blockSet.Contains(n)) blocks[n] = (blocks.TryGetValue(n, out int b) ? b : 0) + kv.Value; }
            }
        return seeds;
    }

    // 5.2 '날로: 배고픔 +8, 체력 +20' — the harvest eaten raw (hunger and the raw conditions, English condition names); "" not known
    static string RawText(World server, ObjectID harvest)
    {
        if (harvest == ObjectID.None) return "";
        var parts = new List<string>();
        try
        {
            int hunger = AIFood.HungerAdd(server, harvest, 0);
            if (hunger > 0) parts.Add($"배고픔 +{hunger}");
            var eff = AICook.Effects(server, harvest, 0, false);
            var keys = new List<ConditionID>(eff.Keys);
            keys.Sort((a, b) => string.CompareOrdinal(a.ToString(), b.ToString()));
            foreach (var k in keys)
            {
                string n = k.ToString();
                if (n.IndexOf("Hunger", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                parts.Add($"{n} {(eff[k] >= 0 ? "+" : "")}{eff[k]}");
            }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError($"baseplan: raw effects of {harvest} unreadable", e); }
        return string.Join(", ", parts);
    }

    // B10 (4.2): what the farm triggers read every 10 s — the seed kinds now, and a seed's ground blocks (null while the grounds are not known)
    static FarmSeen FarmSeenNow(World server)
    {
        var seen = new FarmSeen { GroundOn = GroundOn };   // review-b10 꼭 1: F6 only with the ground fix on
        if (server == null || !server.IsCreated) return seen;
        AIAgent who = null;
        foreach (var a in AIAgent.All)
        {
            if (!AIPlayerSpikeMod.IsJoined(a)) continue;
            if (who == null) who = a;
            using (AIAgent.Enter(a))
            {
                var goal = AIGoals.Goal;
                if (goal?.kind == GoalKind.Farm && (string.IsNullOrEmpty(goal.mode) || goal.mode == "hoe" || goal.mode == "plant")
                    && (string.IsNullOrEmpty(goal.where) || goal.where == "farm" || goal.where == "base")) seen.WantsField = true;
            }
        }
        if (who == null) return seen;
        var table = GroundTable(server, AIPlayerSpikeMod.ServerPlayerOf(who));
        var seeds = SeedsNow(server, table, out var blocks);
        foreach (var s in seeds.Keys) seen.Seeds.Add(s.ToString());
        seen.Seeds.Sort(StringComparer.Ordinal);
        if (table.Known)
            seen.BlocksFor = seed =>
            {
                if (!Enum.TryParse(seed ?? "", out ObjectID id) || id == ObjectID.None) return 0;
                int n = 0;
                foreach (var ts in SeedGround(id, table)) if (table.Blocks.TryGetValue(ts, out var b) && blocks.TryGetValue(b, out int c)) n += c;
                return n;
            };
        return seen;
    }

    // Only a field being established needs this check. A canceled dig can leave a field rectangle over solid wall.
    static bool? FirstFarmSoil(World server, Entity player, BasePlanRecord rec)
    {
        var tr = new AITileReader(server);
        if (!tr.Ok || player == Entity.Null) return null;
        bool unread = false;
        foreach (var r in FarmRects(rec))
            for (int y = r.y1; y <= r.y2; y++)
                for (int x = r.x1; x <= r.x2; x++)
                {
                    var c = CellOf(server, player, tr, x, y);
                    if (!c.Loaded) unread = true;
                    else if (c.TopDug || c.TopGround && c.Hoeable != false) return true;
                }
        return unread ? (bool?)null : false;
    }

    static bool? FirstFarmSoil(World server, BasePlanRecord rec)
    {
        foreach (var a in AIAgent.All)
        {
            if (!AIPlayerSpikeMod.IsJoined(a)) continue;
            var player = AIPlayerSpikeMod.ServerPlayerOf(a);
            if (player != Entity.Null) return FirstFarmSoil(server, player, rec);
        }
        return null;
    }

    /// <summary>B10 (AIFarm.ReportFields, inside "farm":{…}): ",\"plan\":…" — "" with baseplan.off or no farm plan of the base point (the report as before).</summary>
    public static string FarmReportPart(Func<string, string> esc)
    {
        if (!On || _world == null || !CurrentWorldLoaded) return "";
        var l = LookNow(); var rec = _set.Find(l.BaseId);
        if (rec?.Farm == null || !rec.AtPoint(l.X, l.Y)) return "";
        return $",\"plan\":\"{esc(AIFarmPlanFacts.Report(rec.Farm))}\"";
    }

    // ------------------------------------------------------------------ B11 the farm plan for the farm goal (6.2 PlanView)

    /// <summary>B11: what AIFarm.Take lays over its snapshot — the plan, its tiles in the farm zones and each plan seed's ground tilesets
    /// (null: not known, the tile fits). review-b11 확인 6: the seeds a member would fetch are counted by AIFarm (its own chests).</summary>
    public sealed class FarmPlanNow
    {
        public BasePlanFarm Farm;
        public readonly List<(int x, int y, string seed)> Tiles = new List<(int x, int y, string seed)>();
        public readonly Dictionary<string, List<string>> Grounds = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        public readonly List<(int x1, int y1, int x2, int y2)> Zones = new List<(int x1, int y1, int x2, int y2)>();
        public readonly List<string> NoPatch = new List<string>();   // 좋음 9: the plan crops with no patch (their tiles: seed "?")
        public bool InZone(int x, int y) { foreach (var r in Zones) if (x >= r.x1 && x <= r.x2 && y >= r.y1 && y <= r.y2) return true; return false; }
        public bool Fits(string seed, string tileset)
        {
            if (string.IsNullOrEmpty(seed) || seed == FarmPlanView.NoPatch)
            {
                foreach (var c in Farm.Crops) if (c.Tiles > 0 && (seed != FarmPlanView.NoPatch || NoPatch.Contains(c.Seed)) && Fits(c.Seed, tileset)) return true;
                return false;
            }
            return !Grounds.TryGetValue(seed, out var g) || g == null || g.Contains(tileset ?? "");
        }
    }
    const int PlanTileMax = 1024;          // the plan tiles read for a farm goal at most (no patch: the zone tiles)
    static FarmPlanNow _planNow; static string _planNowKey = ""; static float _planNowAt;

    // the design of the base point now, for a member in the main base or standing in a farm zone (review-b11 확인 7:
    // a farm zone past the 20 tiles of InMainBase is the base's too) — null otherwise
    static BasePlanRecord FarmRecAt(Unity.Mathematics.int2 meTile, out BasePlanLook l)
    {
        l = default;
        if (!On || _world == null || !CurrentWorldLoaded) return null;
        l = LookNow(); var rec = _set.Find(l.BaseId);
        if (rec == null || !rec.AtPoint(l.X, l.Y)) return null;
        if (AIBasePlanPlace.InMain(meTile)) return rec;
        foreach (var z in rec.Zones) if (z.Kind == "farm" && z.ContainsUsable(meTile.x, meTile.y)) return rec;
        return null;
    }

    static IEnumerable<(int x1, int y1, int x2, int y2)> FarmRects(BasePlanRecord rec)
    {
        foreach (var z in rec.Zones)
        {
            if (z.Kind != "farm") continue;
            if (z.Inside == null) { foreach (var r in z.Rects) yield return r; }
            else { foreach (var r in z.Inside) yield return (r.x0, r.y, r.x1, r.y); }
        }
    }

    /// <summary>
    /// review-b11 확인 4 · 좋음 10 (6.2 조건 '설계 있음'): a design of the base point with a farm zone and no farm plan to go by (none yet,
    /// its judgement on its way or resting, every crop cut) — the hoe stays inside the farm zones (the tile → whether it may be tilled).
    /// An empty set holds off hoeing at a designed base until it has a field. Null keeps the usual hoeing outside the designed base.
    /// </summary>
    public static Func<int, int, bool> FarmZoneOnly(Unity.Mathematics.int2 meTile)
    {
        var rects = FarmZoneRects(meTile);
        if (rects == null) return null;
        return (x, y) => { foreach (var r in rects) if (x >= r.x1 && x <= r.x2 && y >= r.y1 && y <= r.y2) return true; return false; };
    }

    /// <summary>The farm zones' rects FarmZoneOnly goes by (a design, no farm plan to go by) — null otherwise. HEAD 추가 고침: the walk to
    /// the zone when no tile to till is in view (AIFarm.ExactCandidate).</summary>
    public static List<(int x1, int y1, int x2, int y2)> FarmZoneRects(Unity.Mathematics.int2 meTile)
    {
        var rec = FarmRecAt(meTile, out _);
        if (rec == null) return null;
        if (AIBasePlanFlow.FirstFarmReady(rec, null) != true) return new List<(int x1, int y1, int x2, int y2)>();
        if (rec.Farm != null && rec.Farm.Total > 0) return null;
        return new List<(int x1, int y1, int x2, int y2)>(FarmRects(rec));
    }

    /// <summary>
    /// B11 (6.2 조건: 스위치 켬, 설계 있음, InMainBase M7): the farm plan of the main base for a member at meTile — null with
    /// baseplan.off, no design or farm plan of the base point now, or the member outside the main base and its farm zones (AIFarm as
    /// before). Kept 2 s. review-b11 확인 5: a plan whose zones moved gets its ground fit made again here (one read).
    /// </summary>
    public static FarmPlanNow FarmPlanAt(World server, Entity player, Unity.Mathematics.int2 meTile)
    {
        var rec = FarmRecAt(meTile, out var l);
        if (rec?.Farm == null || rec.Farm.Total <= 0 || AIBasePlanFlow.FirstFarmReady(rec, null) != true) return null;
        if (rec.Farm.Refit)
        {
            FarmFit fit;
            using (AIFrameProf.S("baseplan.farm")) FarmFacts(server, player, rec, out fit);
            var warn = AIBasePlanFlow.RefitFarm(rec.Farm, fit);
            Log($"farm plan {l.BaseId}: the zones moved — the ground fit made again{(fit.Known && fit.ZoneKnown ? "" : " (not known: the zone for every crop)")}: {AIFarmPlanFacts.Report(rec.Farm)}{(warn.Count > 0 ? " — " + string.Join(" | ", warn) : "")}");
            Save(null);
            if (rec.Farm.Total <= 0) return null;
        }
        string key = $"{l.BaseId}|{rec.Unix}|{rec.Farm.Unix}|{rec.Farm.Total}|{rec.Farm.Patches.Count}";
        float t = Time.realtimeSinceStartup;
        if (_planNow != null && _planNowKey == key && t - _planNowAt < 2f) return _planNow;
        var n = new FarmPlanNow { Farm = rec.Farm };
        n.Zones.AddRange(FarmRects(rec));
        n.NoPatch.AddRange(FarmPlanView.NoPatchCrops(rec.Farm));
        var zoneTiles = new List<(int x, int y)>();
        if (rec.Farm.Patches.Count == 0 || n.NoPatch.Count > 0)
            foreach (var r in n.Zones)
                for (int y = r.y2; y >= r.y1 && zoneTiles.Count < PlanTileMax; y--)
                    for (int x = r.x1; x <= r.x2 && zoneTiles.Count < PlanTileMax; x++) zoneTiles.Add((x, y));
        n.Tiles.AddRange(FarmPlanView.PlanTiles(rec.Farm, n.InZone, zoneTiles, PlanTileMax));
        var table = GroundTable(server, player);
        foreach (var c in rec.Farm.Crops)
        {
            if (string.IsNullOrEmpty(c.Seed) || n.Grounds.ContainsKey(c.Seed)) continue;
            List<string> g = null;
            if (table.Known && Enum.TryParse(c.Seed, out ObjectID id) && id != ObjectID.None)
            {
                g = SeedGround(id, table);
                if (_seedUnread.Contains(id)) g = null;   // its lists not read: not known (review-b10 확인 3)
            }
            n.Grounds[c.Seed] = g;
        }
        bool settled = FarmPlanView.SettleGrounds(n.Grounds);   // review-b11 꼭 3: every list read empty — not known, as B10's Settle
        bool sameKey = _planNowKey == key && _planNow != null;
        if (!sameKey) Log($"farm plan for the farm goal {l.BaseId}: {n.Tiles.Count} plan tile(s){(rec.Farm.Patches.Count == 0 ? " (no patch: the zone)" : $" in {rec.Farm.Patches.Count} patch(es)")}{(n.NoPatch.Count > 0 ? $", the zone's other tiles for {string.Join(", ", n.NoPatch)} (no patch)" : "")}, grounds {(!table.Known ? "not known" : settled ? "not known (every list read empty)" : "known")}");
        _planNow = n; _planNowKey = key; _planNowAt = t;
        return n;
    }

    /// <summary>B11 (6.2 넓히기 줄 G9 · N3): the farm goal's line when the zones have no tile left to till and the plan wants more — the
    /// open dig jobs (planned · doing · paused), else the widen judgement on its way; "" with neither.</summary>
    public static string FarmWidenLine(Unity.Mathematics.int2 me)
    {
        if (!On || !CurrentWorldLoaded) return "";
        var l = LookNow(); var rec = _set.Find(l.BaseId);
        if (rec == null || !rec.AtPoint(l.X, l.Y)) return "";
        if (AIAgent.Cur != null) _farmWaiter[AIAgent.Cur.Name] = Time.realtimeSinceStartup;   // 기지 넓히기 W2 (H1): a farm worker waiting on the widening (the farm key's waiting member)
        int n = 0; (int x, int y) near = default; float best = float.MaxValue;
        foreach (var d in rec.Digs)
        {
            if (d.State != BasePlanDig.Planned && d.State != BasePlanDig.Doing && d.State != BasePlanDig.Paused) continue;
            foreach (var r in d.Todo)
                for (int x = r.x0; x <= r.x1; x++)
                {
                    n++;
                    float dist = Unity.Mathematics.math.distance(new Unity.Mathematics.float2(x, r.y), (Unity.Mathematics.float2)me);
                    if (dist < best) { best = dist; near = (x, r.y); }
                }
        }
        // review-b11 좋음 11 · 기지 넓히기 W4: the words as they are — the job is dug now (its progress n/m); with baseplan-dig.off it waits, open
        if (n > 0) { var wj = AIBaseWiden.Job(rec); return $"{(wj != null ? AIBaseWiden.Line(wj) : "기지 넓히기 캐는 중")}, 가까운 칸 ({near.x},{near.y}) — 밭 구역에 더 일굴 칸이 없음{(DigOn ? "" : "(캐기 꺼짐 — 일감은 열어 둠)")}"; }
        if (_brain.Pending(AIBasePlanFlow.BasePlan, l.BaseId)) return "기다림: 기지 넓히기 판단 기다림 — 밭 구역에 더 일굴 칸이 없음";
        return "";
    }

    public const string FarmHelp = "/ai base 밭 · /ai base 밭 다시";

    /// <summary>B10 F5 (4.2): '/ai base 밭 [다시]' (AIBase.Command, only with the switch on — off: the list, as before).</summary>
    public static void FarmHostCommand(World server, Entity player, string[] parts)
    {
        string sub = parts.Length >= 4 ? parts[3].ToLowerInvariant() : "";
        if (!CurrentWorldLoaded) { AIPlayerSpikeMod.Reply("밭 계획: 아직 읽지 못함(조금 뒤 다시)"); return; }
        var l = LookNow(); var rec = _set.Find(l.BaseId);
        bool here = rec != null && rec.AtPoint(l.X, l.Y);
        if (sub == "" || sub == "보기") { AIPlayerSpikeMod.Reply((here && rec.Farm != null ? AIFarmPlanFacts.Report(rec.Farm) : "밭 계획 없음") + " · " + FarmHelp); return; }
        if (sub != "다시") { AIPlayerSpikeMod.Reply("밭 계획: " + FarmHelp); return; }
        if (!here) { AIPlayerSpikeMod.Reply("밭 계획: 기지 설계가 먼저 있어야 함 — /ai base 설계"); return; }
        var ready = AIBasePlanFlow.FirstFarmReady(rec, () => FirstFarmSoil(server, rec));
        if (ready == null) { AIPlayerSpikeMod.Reply("밭 계획: 첫 밭이 준비되면 씨앗을 확인해 정할게"); return; }
        long now = NowMs;
        if (ready == false)
        {
            var first = _brain.FirstFarmHost(rec, l, now, UnixSec);
            Log($"F5 first farm: {first}");
            AIPlayerSpikeMod.Reply(first == JudgeTrig.Limited ? $"밭 계획: 이번 한 시간 기지 설계 판단 {AIBasePlanFlow.HourJudges}번을 다 써서 지금은 못 함"
                : first == JudgeTrig.Refused || first == null ? "밭 계획: 첫 밭 자리 판단을 시작하지 못함"
                : first == JudgeTrig.Merged ? "밭 계획: 진행 중인 기지 설계를 마치고 첫 밭을 확인할게"
                : "밭 계획: 먼저 기지에 첫 밭 자리를 정할게");
            return;
        }
        // review-b10 좋음 8: no seed in the bags or the main base's chests — said so, no judgement started (its read would rest up to 60 min)
        if (FarmSeenNow(server).Seeds.Count == 0) { AIPlayerSpikeMod.Reply("밭 계획: 씨앗이 없어 밭을 정할 수 없음(가방이나 기지 상자에 씨앗이 있어야 함)"); return; }
        var tr = _brain.Farm(l, JudgeWhy.HostAgain, now, "F5 host");
        Log($"F5 host again: {tr}");
        long left = Math.Max(1, (_brain.Flow.NextAllowed(AIBasePlanFlow.FarmPlan, l.BaseId, JudgeWhy.HostAgain, now) - now + 999) / 1000);
        AIPlayerSpikeMod.Reply(tr == JudgeTrig.Later ? $"밭 계획: 방금 판단했음 — {left}초 뒤 다시 정할게" : tr == JudgeTrig.Merged ? "밭 계획: 이미 정하는 중"
            : tr == JudgeTrig.Limited ? $"밭 계획: 이번 한 시간 판단 {AIBasePlanFlow.HourJudges}번을 다 써서 지금은 못 함" : tr == JudgeTrig.Refused || tr == null ? "밭 계획: 판단을 받지 못함" : "밭 계획: 다시 정할게");
    }
}
