// AIFarm — the world's shared field: dig plots with a hoe, plant seeds, water them, harvest ripe crops (먹거리 자급
// 조각 2; report work/2026-11/2026-11-04-먹거리-자급/2-농사.md, session 코어키퍼-AI-캐릭터).
//
// Game rules (decompile C:\Dev\_ref\corekeeper-decomp):
// - Aim: with ClientInput.wasAiming the placement spot of a held tool/placeable is the aimed point
//   (PlacementHandler.FindPlaceablePositionFromMouseOrJoystick: mouseOrJoystickWorldPoint clamped to a box of
//   (size + 1.5) around the player, rounded to a tile), else a tile in the facing direction. The mod aims at the tile.
// - Hoe (HoeSlot.UpdateEquipment / Dig, second interact held, cooldown 0.4 s): ground of a hoeable tileset
//   (EquipmentSlotConstantCD.hoeableGroundTilesets) becomes dugUpGround (HOE_GROUND); a ripe plant (PlantCD + GrowingCD
//   at the last stage, or a wild Mushroom) is harvested: destroyed with its drop + PlayerController.OnHarvest
//   (HARVEST_PLANTS); dug-up / watered ground with nothing ripe on it is FLATTENED (undone). So the hoe is only used on
//   ground or a ripe crop, with one short press per target (FarmSkill), never held.
// - Seed: a placeable item (PlaceObjectSlot); where it may be placed comes from the seed prefab's data (dug-up ground;
//   checked in play, test plan F4).
// - Water can (WaterCanSlot.PlaceItem, cooldown 0.35 s): aimed at water (not lava, tileset 3) it refills to the prefab's
//   FullnessCD.maxFullness; aimed at dug-up ground while it holds water, the tile becomes wateredGround and the can loses 5.
// - Growth (PlantsGrowingSystem): a crop's stage timer runs only while its tile is wateredGround (re-checked by a timer
//   entity); each stage takes the prefab's stage time (ObjectPropertiesCD); at the last stage it is ripe
//   (HasFinishedGrowingCD) and the watered layer is removed — water again after replanting.
// The field is the world's: every member tends every plot, whoever dug it (AIFarmPlotBook, one ledger per
// world). The field a member tends is the base it stands in (or the nearest base; no field outside the bases):
// new plots come from that base's farm room (the plan's tiles, the farm zone's tiles, the ground inside the base); when the room runs
// short the base design is asked for it (a first field, a wider zone, a plan made again for the seeds at hand). A crop still growing is
// left to grow, whoever planted it (AIFarmPlotBook.FieldUnripe).
using System;
using System.Collections.Generic;
using System.Text;
using Pug.Properties;
using PlayerEquipment;
using PugTilemap;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

public static partial class AIFarm
{
    public const int WaterPerUse = 5;         // WaterCanSlot.WATER_CONSUMPTION_PER_USE
    public const int MaxTileOptions = 60, MaxRememberedOptions = 12;   // farmrange 6: life-list 'where' options cut to the nearest (API 255)
    public const string Rule = "씨앗은 괭이로 일군 땅(판 땅)에 심고, 물 준 땅에서만 자람(다 자라면 물기가 사라져 다시 심으면 다시 물을 줘야 함). 괭이는 빈 땅을 일구고 다 자란 작물을 거둠(판 땅을 다시 괭이질하면 평평해져서 쓰지 않음). 물뿌리개는 물(용암 아님) 옆에서 채우고 한 번에 5씩 씀(작물 없는 판 땅에 미리 줘도 됨). 괭이가 없으면 다 자란 작물을 쳐서도 거둠. 씨앗 뿌리개는 가방 앞쪽 첫 씨앗을 도구 범위에 한꺼번에 심음";

    // ---- per-character state (multi-AI): AIAgent.Cur's Slots[13]; the field itself is the world's (AIFarmPlotBook)
    private sealed class State
    {
        public readonly Dictionary<int2, long> water = new Dictionary<int2, long>();   // known water tiles (not lava), last seen
        public readonly HashSet<int2> growthLogged = new HashSet<int2>();
        public readonly FarmChecked checkedPlots = new FarmChecked();
        public float lastWaterScan = -999f;
        public int harvested;
    }
    private static State StateOf(AIAgent a) => a.Get<State>(AISlot.Farm);
    private static State S => StateOf(AIAgent.Cur);

    public static bool IsPlot(int2 t) => AIFarmPlotBook.Has(t);   // a tile of the world's field, whoever dug it
    public static List<int2> FieldTiles(float3 me) => AIFarmPlotBook.Field(AIBody.TileOf(me));   // the field a member at me tends (AIFarmScope)
    public static IEnumerable<int2> KnownWaterTiles => S.water.Keys;
    internal static int KnownWaterCount => S.water.Count;

    // ------------------------------------------------------------------ memory (memory.json via AIMemory)

    public static void ClearMemory() { var s = S; s.water.Clear(); s.growthLogged.Clear(); ClearFarmMemory(); }
    // 기억 SQLite B6 W12: what this memory holds now (copies; reads only) for the memory database's attach snapshot
    internal static List<(int2 tile, long seen)> WaterNow() { var l = new List<(int2, long)>(); foreach (var kv in S.water) l.Add((kv.Key, kv.Value)); return l; }

    public static void Import(AIMemory.Data d)
    {
        var s = S;
        for (int i = 0; d.waterXY != null && 2 * i + 1 < d.waterXY.Length; i++)
            s.water[new int2(d.waterXY[2 * i], d.waterXY[2 * i + 1])] = d.waterSeen != null && i < d.waterSeen.Length ? d.waterSeen[i] : 0;
    }

    public static void Export(AIMemory.Data d)
    {
        var s = S;
        var wxy = new List<int>(); var wsn = new List<long>();
        foreach (var kv in s.water) { wxy.Add(kv.Key.x); wxy.Add(kv.Key.y); wsn.Add(kv.Value); }
        d.waterXY = wxy.ToArray(); d.waterSeen = wsn.ToArray();
    }

    // a plot a member dug: into the world's field
    public static void NotePlot(int2 t) => AIFarmPlotBook.Note(t, $"dug by {AIAgent.Cur?.Name}, {math.distance((float2)t, (float2)AIBase.BaseTile):F0} tiles from base");

    public static void NoteHarvest(int n) { S.harvested += n; }

    // Called from AIMemory.Observe (about once per second): a plot whose tile is in view without dug-up / watered
    // ground on two observations in a row is forgotten (flattened or built over). Water tiles in view are remembered
    // (every 5 s), and a remembered one seen without water is forgotten.
    public static void Observe(World server, Entity player, float3 pos, long unix) => Observe(server, player, pos, unix, null);

    internal static void Observe(World server, Entity player, float3 pos, long unix, AIMemoryChanges changes)
    {
        var s = S;
        var tr = new AITileReader(server);
        foreach (var t in new List<int2>(AIFarmPlotBook.Tiles))
            if (AIVision.CanSee(pos, t)) AIFarmPlotBook.ObserveGone(t, IsDug(tr, t));
        float now = Time.realtimeSinceStartup;
        if (now - s.lastWaterScan < 5f) return;
        s.lastWaterScan = now;
        var view = AIVision.ViewRect(pos);
        bool changed = false;
        for (int x = view.X0; x <= view.X1; x++)
            for (int z = view.Y0; z <= view.Y1; z++)
            {
                var t = new int2(x, z);
                bool w = IsWater(tr, t);
                if (w && HasStand(tr, t))
                {
                    if (!s.water.ContainsKey(t)) { changed = true; changes?.Water.Add((t, true)); }
                    s.water[t] = unix;
                    changes?.WaterSeen.Add(t);
                }
                else if (s.water.Remove(t)) { changed = true; changes?.Water.Add((t, false)); }
            }
        AIFarmPlotBook.Adopt(tr, pos, view);
        RefreshPersistentFarmInView();
        if (changed) AIMemory.MarkDirty();
    }

    // ------------------------------------------------------------------ tiles

    // 칸 읽기 빠른 길 2: a dugUpGround or wateredGround layer (IsDug) / a wateredGround layer (IsWatered) anywhere in the
    // cell's layers, from one pass without a List
    public static bool IsDug(AITileReader tr, int2 t) { tr.Read(t, out var c); return c.HasDug; }
    public static bool IsWatered(AITileReader tr, int2 t) { tr.Read(t, out var c); return c.HasWatered; }
    public static bool IsWater(AITileReader tr, int2 t)
    {
        var top = tr.Top(t);
        return top.tileType == TileType.water && top.tileset != 3;
    }
    private static bool HasStand(AITileReader tr, int2 t)
    {
        for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) if ((x != 0 || y != 0) && tr.Walkable(t + new int2(x, y))) return true;
        return false;
    }

    // A walkable tile next to t (8 neighbours, not t), known to the AI, nearest to `me`; false if none. hit (farmfix A
    // P2): the 4 side neighbours only (Core AIFarmApproach.StandOk: a swing from a diagonal one has the crop 1.0 to its side),
    // a crop on it or not (a crop tile is walkable; InHit keeps the target the nearest to the swing's point).
    public static bool StandFor(World server, Entity player, AITileReader tr, float3 me, int2 t, out int2 stand, bool hit = false)
    {
        stand = t; float best = float.MaxValue; bool found = false;
        // not a tile covered by an object (a pot or chest next to the field: harvest walked at the pot's tile for 40 s,
        // ai2 2026-11-04 F6)
        HashSet<int2> blocked;
        try { blocked = AIObjects.BlockedInView(server, player, out _); } catch { blocked = new HashSet<int2>(); }
        var shut = AIEdge.ShutDoorsNear(server, t, 1);   // 검수 S2: the one stand rule (no shut door either)
        for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
            {
                var n = t + new int2(x, y);
                if (!AIFarmApproach.StandOk(x, y, hit)) continue;
                if (!AIEdge.StandOk(tr, n, blocked, shut) || !(AIVision.CanSee(me, n) || AIMemory.SeenTile(n))) continue;
                if (IsPlot(n) && (x != 0 && y != 0)) continue;   // prefer not to stand on a diagonal plot (crops)
                float d = math.distance(me.xz, (float2)n) + (x != 0 && y != 0 ? 0.3f : 0f);
                if (d < best) { best = d; stand = n; found = true; }
            }
        return found;
    }

    private static readonly List<int> _hoeable = new List<int>();
    private static bool _hoeableRead;
    private static bool Hoeable(World server, Entity player, int tileset)
    {
        if (!_hoeableRead)
        {
            try
            {
                var em = server.EntityManager;
                if (em.HasComponent<EquipmentSlotConstantCD>(player))
                {
                    var c = em.GetComponentData<EquipmentSlotConstantCD>(player);
                    if (c.hoeableGroundTilesets.IsCreated)
                    {
                        ref var arr = ref c.hoeableGroundTilesets.Value;
                        for (int i = 0; i < arr.Length; i++) _hoeable.Add((int)arr[i]);
                        _hoeableRead = true;
                        AIPlayerSpikeMod.Log($"FARM: hoeable ground tilesets (game data) [{string.Join(", ", _hoeable.ConvertAll(x => ((Tileset)x).ToString()))}]");
                    }
                }
            }
            catch (Exception e) { AIPlayerSpikeMod.LogError("farm: hoeable tilesets read failed", e); _hoeableRead = true; }
        }
        return _hoeable.Count == 0 || _hoeable.Contains(tileset);   // unknown list: let the hoe try (a failed tile is noted)
    }
    // 기지 설계 B8b (AIBasePlan.cs, the map's ',' ground the hoe cannot till): the same list, null while it is not known
    internal static bool? HoeableKnown(World server, Entity player, int tileset)
    {
        bool h = Hoeable(server, player, tileset);
        return _hoeable.Count == 0 ? (bool?)null : h;
    }
    // 기지 설계 B10 (AIBasePlan.cs, the farm plan's grounds 5.4 사실 4): the hoeable tilesets (the game's order), empty while not known
    internal static List<int> HoeableTilesets(World server, Entity player)
    {
        Hoeable(server, player, 0);
        return new List<int>(_hoeable);
    }
    // 기지 설계 B10 (the farm_plan's fact line 5.2 '자람 약 n초'): a seed's whole growing time (its stages and what it turns into); 0: not known
    internal static int GrowSeconds(World server, ObjectID seed)
    {
        var d = GrowData(server, seed);
        return (int)math.round(d.secs + LaterSeconds(server, d.next));
    }

    // ------------------------------------------------------------------ crops

    // later: seconds of the objects it turns into after its last stage (a seed becomes a plant: PlantsGrowingSystem,
    // property -1534320058 = the object to grow into; that object starts at stage 0 on the same watered tile), so
    // "ripe in" counts the whole chain (a seed's own 120 s plus the plant's 2 x 240 s, ai2 2026-11-04 F5).
    // root: RootPlantCD (RootPlant, CoralRootPlant, GleamRootPlant) — no hoe target, harvested by hitting it (farmfix B)
    public struct Crop { public Entity e; public ObjectID id; public bool ripe, root; public int stage, stages; public float stageTime, timer, later; public ObjectID harvest, next; public int n; }

    private static readonly Dictionary<ObjectID, (float secs, ObjectID next)> _growData = new Dictionary<ObjectID, (float, ObjectID)>();

    // Whole growing time of an object kind from its prefab (stages x stage time) and what it turns into; cached.
    private static (float secs, ObjectID next) GrowData(World server, ObjectID id)
    {
        if (_growData.TryGetValue(id, out var d)) return d;
        d = (0f, ObjectID.None);
        try
        {
            var em = server.EntityManager;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<PugDatabase.DatabaseBankCD>()))
            {
                if (q.CalculateEntityCount() == 1)
                {
                    var bank = q.GetSingleton<PugDatabase.DatabaseBankCD>().databaseBankBlob;
                    Entity prefab = PugDatabase.GetPrimaryPrefabEntity(id, bank, 0);
                    if (prefab != Entity.Null && em.HasComponent<ObjectPropertiesCD>(prefab))
                    {
                        var pr = em.GetComponentData<ObjectPropertiesCD>(prefab);
                        int st = 0; float t = 0f;
                        try { st = pr.Get<int>(1963487001); } catch { }
                        try { t = pr.Get<float>(-965595447); } catch { }
                        ObjectID nx = ObjectID.None;
                        try { if (!pr.TryGet<ObjectID>(-1534320058, out nx)) nx = ObjectID.None; } catch { nx = ObjectID.None; }
                        d = (math.max(0, st) * math.max(0f, t), nx);
                    }
                }
            }
        }
        catch { }
        _growData[id] = d;
        return d;
    }

    private static float LaterSeconds(World server, ObjectID next)
    {
        float s = 0f;
        for (int i = 0; i < 4 && next != ObjectID.None; i++)
        {
            var d = GrowData(server, next);
            s += d.secs;
            next = d.next;
        }
        return s;
    }

    // Plants (GrowingCD or PlantCD) in view by tile.
    public static Dictionary<int2, Crop> CropsInView(World server, float3 me)
    {
        var res = new Dictionary<int2, Crop>();
        var em = server.EntityManager;
        foreach (var ct in new[] { ComponentType.ReadOnly<GrowingCD>(), ComponentType.ReadOnly<PlantCD>() })
            using (var q = em.CreateEntityQuery(ct, ComponentType.ReadOnly<LocalTransform>(), ComponentType.ReadOnly<ObjectDataCD>()))
            using (var ents = q.ToEntityArray(Allocator.Temp))
                foreach (var e in ents)
                {
                    float3 p = em.GetComponentData<LocalTransform>(e).Position;
                    if (!AIVision.CanSee(me, p.xz)) continue;
                    if (em.HasComponent<EntityDestroyedCD>(e) && em.IsComponentEnabled<EntityDestroyedCD>(e)) continue;
                    if (em.HasComponent<HealthCD>(e) && em.GetComponentData<HealthCD>(e).health <= 0) continue;
                    int2 t = AIBody.TileOf(p);
                    if (res.ContainsKey(t)) continue;
                    res[t] = Read(server, e);
                }
        return res;
    }

    public static Crop Read(World server, Entity e)
    {
        var em = server.EntityManager;
        var c = new Crop { e = e, id = em.GetComponentData<ObjectDataCD>(e).objectID, root = em.HasComponent<RootPlantCD>(e) };
        bool props = em.HasComponent<ObjectPropertiesCD>(e);
        ObjectPropertiesCD pr = props ? em.GetComponentData<ObjectPropertiesCD>(e) : default;
        if (em.HasComponent<GrowingCD>(e))
        {
            var g = em.GetComponentData<GrowingCD>(e);
            c.stage = g.currentStage;
            if (props)
            {
                try { c.stages = pr.Get<int>(1963487001); } catch { }
                try { c.stageTime = pr.Get<float>(-965595447); } catch { }
                try { c.ripe = g.HasFinishedGrowing(pr); } catch { }
                try { if (pr.TryGet<ObjectID>(-1534320058, out var nx)) c.next = nx; } catch { }
            }
        }
        if (c.next != ObjectID.None) c.later = LaterSeconds(server, c.next);   // a seed: add the plant it turns into
        if (em.HasComponent<HasFinishedGrowingCD>(e)) c.ripe = true;
        if (em.HasComponent<PlantCD>(e)) { var pc = em.GetComponentData<PlantCD>(e); c.harvest = pc.objectToDropWhenHarvested; c.n = math.max(1, pc.numberOfPlantsToDrop); }
        if (em.HasComponent<GrowTimerRefCD>(e))
        {
            var r = em.GetComponentData<GrowTimerRefCD>(e);
            if (r.GrowTimerEntity != Entity.Null && em.Exists(r.GrowTimerEntity) && em.HasComponent<GrowTimerCD>(r.GrowTimerEntity))
            {
                var gt = em.GetComponentData<GrowTimerCD>(r.GrowTimerEntity);
                c.timer = gt.Value;
                if (c.stageTime <= 0f) c.stageTime = gt.StageTime;
            }
        }
        return c;
    }

    // Seconds until ripe while watered; -1 = unknown (not watered, no stage data).
    public static float SecondsLeft(Crop c, bool watered)
    {
        if (c.ripe) return 0f;
        if (!watered || c.stages <= 0 || c.stageTime <= 0f) return -1f;
        return math.max(0, c.stages - c.stage - 1) * c.stageTime + math.max(0f, c.stageTime - c.timer) + c.later;
    }

    // ------------------------------------------------------------------ items

    // A seed: a placeable item whose prefab grows (GrowingCD); harvest = the prefab's PlantCD drop (None = not known).
    public static bool IsSeed(World server, ObjectID id, out ObjectID harvest) => SeedConfirmed(server, id, 0, out harvest);
    public static bool IsSeed(World server, ObjectID id) => IsSeed(server, id, out _);

    // A seed worth planting for food: its harvest fills hunger, or its harvest is not in the data (try it).
    public static bool IsFoodSeed(World server, ObjectID id) => IsSeed(server, id, out var h) && (h == ObjectID.None || AIFood.HungerAdd(server, h, 0) > 0);

    // Confirmed seeds in the bag (hotbar included, cursor slot not): one entry per kind, most first.
    public static List<(ObjectID id, int count, ObjectID harvest)> SeedsInBag(World server, Entity player)
    {
        var d = new Dictionary<ObjectID, int>();
        var em = server.EntityManager;
        if (em.HasBuffer<ContainedObjectsBuffer>(player))
        {
            var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
            int end = em.HasComponent<CraftingCD>(player) ? math.min(buf.Length, em.GetComponentData<CraftingCD>(player).outputSlotIndex) : buf.Length;
            if (end <= 0) end = buf.Length;
            for (int i = 0; i < end; i++)
            {
                var id = buf[i].objectID;
                if (id == ObjectID.None || !IsSeed(server, id)) continue;
                d.TryGetValue(id, out int c); d[id] = c + math.max(1, buf[i].amount);
            }
        }
        var res = new List<(ObjectID, int, ObjectID)>();
        foreach (var kv in d) { IsSeed(server, kv.Key, out var h); res.Add((kv.Key, kv.Value, h)); }
        res.Sort((a, b) => b.Item2.CompareTo(a.Item2));
        return res;
    }

    // Confirmed seeds in own chests (contents as of when last opened).
    public static int SeedsInChests(World server)
    {
        int n = 0;
        foreach (var c in AIBase.KnownChests()) if (c.openedUnix != 0) foreach (var kv in c.items) if (kv.Value > 0 && IsSeed(server, kv.Key)) n += kv.Value;   // 기지 자원 동기화 #19
        return n;
    }

    // A working hoe in the bag (ObjectType.Hoe, not broken); None if there is none.
    public static ObjectID Hoe(World server, Entity player)
    {
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return ObjectID.None;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
        for (int i = 0; i < buf.Length; i++)
        {
            if (buf[i].objectID == ObjectID.None) continue;
            ObjectInfo info = PugDatabase.GetObjectInfo(buf[i].objectID, buf[i].variation);
            if (info == null || info.objectType != ObjectType.Hoe) continue;
            if (AIShare.SortCarried(buf, buf[i].objectID)) continue;   // 상자분류정리 K7 review-k7b N2: a sort carry is no tool of mine (off: never)
            if (!PlayerController.ItemIsBroken(buf[i].objectData)) return buf[i].objectID;
        }
        return ObjectID.None;
    }

    // The water can in the bag: id, water in it (ObjectDataCD.amount) and its capacity (prefab FullnessCD).
    public static bool WaterCan(World server, Entity player, out ObjectID id, out int water, out int max, out int slot)
    {
        id = ObjectID.None; water = 0; max = 0; slot = -1;
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return false;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
        for (int i = 0; i < buf.Length; i++)
        {
            if (buf[i].objectID == ObjectID.None) continue;
            ObjectInfo info = PugDatabase.GetObjectInfo(buf[i].objectID, buf[i].variation);
            if (info == null || info.objectType != ObjectType.WaterCan) continue;
            if (AIShare.SortCarried(buf, buf[i].objectID)) continue;   // 상자분류정리 K7 review-k7b N2: a sort carry is no tool of mine (off: never)
            id = buf[i].objectID; water = buf[i].amount; slot = i;
            max = CanCapacity(server, id);
            return true;
        }
        return false;
    }

    private static readonly Dictionary<ObjectID, int> _cap = new Dictionary<ObjectID, int>();
    private static int CanCapacity(World server, ObjectID id)
    {
        if (_cap.TryGetValue(id, out int c)) return c;
        c = 0;
        try
        {
            var em = server.EntityManager;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<PugDatabase.DatabaseBankCD>()))
            {
                var bank = q.GetSingleton<PugDatabase.DatabaseBankCD>().databaseBankBlob;
                Entity prefab = PugDatabase.GetPrimaryPrefabEntity(id, bank, 0);
                if (prefab != Entity.Null && em.HasComponent<FullnessCD>(prefab)) c = em.GetComponentData<FullnessCD>(prefab).maxFullness;
            }
        }
        catch { }
        _cap[id] = c;
        AIPlayerSpikeMod.Log($"FARM: {id} holds {c} water (FullnessCD), {WaterPerUse} per use");
        return c;
    }

    // ------------------------------------------------------------------ snapshot

    public class Snap
    {
        public int plots, inView;
        public List<int2> field = new List<int2>();   // the field this member tends now (AIFarmPlotBook.Field: its base's plots)
        public AIFarmScope.Pick pick;
        public readonly List<int2> empty = new List<int2>(), dry = new List<int2>(), ripe = new List<int2>(), growing = new List<int2>();
        // farmflow C2 (farmfix-14e2-review.md N1): every empty plot in view, whatever planting leaves out for a while
        // (empty: the ones planting may take) — the watering beforehand and Want go by these, the hold is planting's only
        public readonly List<int2> bare = new List<int2>();
        public readonly List<int2> roots = new List<int2>();   // plots in view a big root lies on, no crop (AIFarmRoots): to cut, not watered or planted
        public readonly List<int2> rootCrops = new List<int2>();   // crop plots in view a big root lies on: tended as crop plots, not cut
        public string rootNoHand;   // with roots: why the body cannot hold what cuts a root now (null: it can)
        public Dictionary<int2, Crop> crops;
        // plots in view an act leaves out for a while: not in empty (plant), dry (water) or ripe (harvest)
        public readonly Dictionary<string, List<int2>> held = new Dictionary<string, List<int2>>();
        public int HeldCount { get { int n = 0; foreach (var l in held.Values) n += l.Count; return n; } }
        public bool Held(string act, int2 t, float now)
        {
            if (!IsFarmHeld(act, t)) return false;
            if (!held.TryGetValue(act, out var l)) held[act] = l = new List<int2>();
            l.Add(t); return true;
        }
        public List<(ObjectID id, int count, ObjectID harvest)> seeds;
        public int seedsBag, seedsChest;
        public ObjectID hoe = ObjectID.None, can = ObjectID.None;
        public int water, waterMax;
        public float nextRipe = -1f;          // seconds, of the watered growing crops in view (-1 = none / unknown)
        // 기지 설계 B11 (design 6.2 PlanView, M5 · N4): with the base design's farm plan (switch on, a member in the main base) the counts
        // are the plan's — plots · inView · empty of the farm zones' plan tiles, Want · SeedsAvail by the plan's seeds; null: as before
        public FarmPlanView plan;
        public AIBasePlan.FarmPlanNow planNow;
        public List<int2> emptyAll;           // with a plan: every empty plot in view (an explicit item plants there, Q6 '명시 item이 이김')
        // review-b11 확인 4 (6.2 '설계 있음'): a design with a farm zone and no farm plan — the hoe's tiles inside the zones only; null: as before
        public Func<int, int, bool> zoneOnly;
        public int Want => plan != null ? plan.Want : AIFarmPlotOrder.Want(seedsBag + seedsChest, bare.Count);   // new plots worth digging (N1: every empty plot)
        public bool SeedsAvail => plan != null ? plan.SeedsAvail : seedsBag + seedsChest > 0;
        public float3 me;   // farmflow C3 (review D1): where it was taken (GoalDone's look at the new plots)
    }

    public static Snap Take(World server, Entity player, float3 me)
    {
        var s = new Snap { me = me };
        var tr = new AITileReader(server);
        s.crops = CropsInView(server, me);
        float now = Time.realtimeSinceStartup;
        Func<string, int2, bool> held = (act, t) => s.Held(act, t, now);
        s.field = AIFarmPlotBook.Field(AIBody.TileOf(me), out s.pick);
        foreach (var t in s.field)
        {
            s.plots++;
            if (!AIVision.CanSee(me, t)) continue;
            s.inView++;
            bool watered = IsWatered(tr, t);
            // farmflow C2-1: the lists by Core AIFarmPlotOrder.SortPlot (FF29·FF30 run it), the held tiles noted by Snap.Held
            bool hasCrop = s.crops.TryGetValue(t, out var c);
            if (AIFarmRoots.Read(tr, t, hasCrop, s)) continue;   // a big root over a plot with no crop: to cut (Snap.roots), not watered or planted
            AIFarmPlotOrder.SortPlot(t, hasCrop, hasCrop && c.ripe, watered, held, s.empty, s.bare, s.ripe, s.growing, s.dry);
            if (!hasCrop || c.ripe) continue;
            float left = SecondsLeft(c, watered);
            if (left >= 0f && (s.nextRipe < 0f || left < s.nextRipe)) s.nextRipe = left;
            if (S.growthLogged.Add(t)) AIPlayerSpikeMod.Log($"FARM: crop {c.id} on plot ({t.x},{t.y}): stage {c.stage}/{c.stages}, stage time {c.stageTime:F0}s, timer {c.timer:F0}s, watered {watered}, harvest {c.harvest} x{c.n}{(c.next != ObjectID.None ? $", then {c.next} (+{c.later:F0}s)" : "")}; ripe in {(left < 0 ? "?" : left.ToString("F0") + "s")}");
        }
        if (s.roots.Count > 0) s.rootNoHand = AIFarmRoots.NoHand(server, player);   // the cut options' hand rule, read by the count the end uses
        s.seeds = SeedsInBag(server, player);
        foreach (var x in s.seeds) s.seedsBag += x.count;
        s.seedsChest = SeedsInChests(server);
        s.hoe = Hoe(server, player);
        if (WaterCan(server, player, out var cid, out int w, out int mx, out _)) { s.can = cid; s.water = w; s.waterMax = mx; }
        PlanTake(server, player, me, s, tr);   // 기지 설계 B11: nothing with baseplan.off or no farm plan (the snapshot as before)
        if (s.plan == null) s.zoneOnly = AIBasePlan.FarmZoneOnly(AIBody.TileOf(me));   // review-b11 확인 4: null with baseplan.off or no design
        return s;
    }

    // 기지 설계 B11 (design 6.2 PlanView): the farm plan laid over the snapshot — its tiles read (tilled · a crop in view · mine · the
    // hoe's room by the one rule AIFarmPlotOrder.PlanRoom, H9), the counts made in Core (FarmPlanView). Kept one frame per character.
    static int _planFrame = -1; static AIAgent _planWho; static FarmPlanView _planView; static AIBasePlan.FarmPlanNow _planViewNow;
    static void PlanTake(World server, Entity player, float3 me, Snap s, AITileReader tr)
    {
        var now = AIBasePlan.FarmPlanAt(server, player, AIBody.TileOf(me));
        if (now == null) return;
        FarmPlanView v;
        // the plan seeds I would plant — my bag and the main base's chests the fetch takes from (AIFarmSeedFetch.Counted);
        // keep_seeds and seeds out of the plan not
        var plan = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in now.Farm.Crops) if (c.Tiles > 0 && !string.IsNullOrEmpty(c.Seed)) plan.Add(c.Seed);
        var bag = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var x in s.seeds) { string k = x.id.ToString(); if (plan.Contains(k)) { bag[k] = (bag.TryGetValue(k, out int b) ? b : 0) + x.count; } }
        if (_planFrame == Time.frameCount && _planWho == AIAgent.Cur && _planViewNow == now) v = _planView;
        else
        {
            var input = new FarmPlanViewInput { Farm = now.Farm };
            var chest = AIFarmSeedFetch.CountedSeeds(plan);   // the chests the fetch takes from (AIFarmSeedFetch.Counted)
            AIFarmSeedFetch.Failures(input);   // the fetches and walks that failed in this goal step leave the count
            foreach (var k in plan) { int b = bag.TryGetValue(k, out int bn) ? bn : 0; input.Bag[k] = b; input.Seeds[k] = b + (chest.TryGetValue(k, out int h) ? h : 0); }
            HashSet<int2> blocked;
            try { blocked = new HashSet<int2>(AIObjects.BlockedInView(server, player, out _)); } catch { blocked = new HashSet<int2>(); }
            foreach (var rs in AIMemory.RememberedStations(me)) blocked.Add(rs.tile);
            foreach (var (x, y, seed) in now.Tiles)
            {
                var t = new int2(x, y);
                bool inView = AIVision.CanSee(me, t), mine = IsPlot(t);
                var ft = new FarmPlanTile { X = x, Y = y, Seed = seed, InView = inView, Mine = mine };
                tr.Read(t, out var cell);
                ft.Tilled = cell.HasDug;
                ft.Crop = ft.Tilled && inView && s.crops.ContainsKey(t);
                ft.Root = ft.Tilled && AIFarmRoots.Covered(tr, t, inView, ft.Crop);
                ft.Seen = AIFarmSeedFetch.SeenEmpty(t, inView, ft.Tilled && !ft.Crop && !ft.Root);
                AIFarmGroundFixRun.Mark(server, player, now.Farm, t, tr, ref ft);   // the ground fix: a fix tile not of its target yet (Fix) and whether I can do it now (FixDo)
                if (!ft.Tilled && !mine)
                {
                    var top = tr.Top(t);
                    bool ground = top.tileType == TileType.ground, hoeable = ground && Hoeable(server, player, top.tileset);
                    bool fits = ground && now.Fits(seed, ((Tileset)top.tileset).ToString());
                    ft.Room = AIFarmPlotOrder.PlanRoom(mine, blocked.Contains(t), ground, hoeable, ground && hoeable && fits && HasStand(tr, t), fits);
                }
                input.Tiles.Add(ft);
            }
            foreach (var p in AIFarmPlotBook.Tiles) if (now.InZone(p.x, p.y)) { input.ZonePlots++; if (AIVision.CanSee(me, p)) input.ZoneInView++; }
            v = FarmPlanView.Make(input);
            _planFrame = Time.frameCount; _planWho = AIAgent.Cur; _planView = v; _planViewNow = now;
        }
        s.plan = v; s.planNow = now;
        s.emptyAll = new List<int2>(s.empty);
        s.empty.Clear();
        foreach (var e in v.Empty) s.empty.Add(new int2(e.x, e.y));
        s.plots = v.Plots; s.inView = v.InView;
    }

    // the field is seen: every tile of it in view now or checked in this goal step (S.checkedPlots, Core AIFarmScope.FieldSeen); with the
    // plan, its zones' tiles only (AIFarmScope.Within: an old plot outside the zones does not keep the plan's end open)
    static bool FieldSeen(Snap s) { float now = Time.realtimeSinceStartup; var f = s.plan != null && s.planNow != null ? AIFarmScope.Within(s.field, t => s.planNow.InZone(t.x, t.y)) : s.field; return AIFarmScope.FieldSeen(f, t => AIVision.CanSee(s.me, t), t => S.checkedPlots.Has(AIGoals.GoalRevision, t, now)); }

    // B11: a plant item the goal named (the upper LLM's or the host's) wins over the plan (Q6 '명시 item이 이김')
    static bool ExplicitItem(LifeSelection request) => request != null && request.MatchesGoal && request.Goal is AIGoal g && g.item != ObjectID.None;
    static string SeedName(string itemKey) { if (string.IsNullOrEmpty(itemKey)) return itemKey; int i = itemKey.IndexOf("#v", StringComparison.Ordinal); return i < 0 ? itemKey : itemKey.Substring(0, i); }

    /// <summary>B11 (6.2 H9, for the widen signal S-farm): the plan's farm room by the hoe's rule (-1: no plan for this member).</summary>
    public static int PlanRoom(World server, Entity player) { var s = Take(server, player, AIBody.Pos(server, player)); return s.plan != null ? s.plan.Room : -1; }

    public static string SnapText(Snap s) =>
        $"공용 밭 {s.plots}칸(지금 화면에 {s.inView}칸): 빈 칸 {s.empty.Count} · 자라는 중 {s.growing.Count}(그중 물 안 준 칸 {s.dry.Count}) · 다 자람 {s.ripe.Count}{(s.roots.Count > 0 ? $" · 큰 뿌리 덮인 칸 {s.roots.Count}(캐면 다시 밭 칸)" : "")}" +
        $"{(s.HeldCount > 0 ? $", 최근 실패해 잠시 빼 둔 칸 {s.HeldCount}칸({string.Join(", ", new List<string>(s.held.Keys).ConvertAll(k => $"{AILifeWords.Mode("farm", k)} {s.held[k].Count}칸"))})" : "")}" +
        $"{(s.nextRipe >= 0f ? $", 다음 다 자람 약 {s.nextRipe:F0}초 뒤" : "")}. 씨앗: 가방 {(s.seeds.Count == 0 ? "0개" : string.Join(", ", s.seeds.ConvertAll(x => $"{x.id} {x.count}개")))}, 내 상자에 {s.seedsChest}개. " +
        $"괭이 {(s.hoe == ObjectID.None ? "없음" : s.hoe.ToString())}, 물뿌리개 {(s.can == ObjectID.None ? "없음" : $"{s.can} 물 {s.water}/{s.waterMax}")}, 기억한 물 칸 {S.water.Count}곳. 이번 접속에서 거둔 수 {S.harvested}";

    // ------------------------------------------------------------------ preparation (AIBrain.WantedItems)

    // Tools the farm goal needs that the bag lacks: the preparation path makes them (WoodHoe: wood at a workbench;
    // WaterCan: copper bars at a workbench).
    public static List<(ObjectID id, string why)> ToolTargets(World server, Entity player)
    {
        var res = new List<(ObjectID, string)>();
        if (AIBrain.Goal.kind != GoalKind.Farm) return res;
        var s = Take(server, player, AIBody.Pos(server, player));
        string mode = AIBrain.Goal.mode;
        // ripe crops can also be harvested by hitting them (FarmSkill attack harvest), so only digging needs a hoe
        if (s.hoe == ObjectID.None && (mode == "hoe" || string.IsNullOrEmpty(mode) && s.Want > 0)) res.Add((ObjectID.WoodHoe, "선택한 땅을 일굴 괭이가 없음"));
        if (s.can == ObjectID.None && (mode == "water" || mode == "fill" || string.IsNullOrEmpty(mode) && (s.dry.Count > 0 || s.SeedsAvail))) res.Add((ObjectID.WaterCan, "선택한 밭 작업의 물뿌리개가 없음(물 준 땅에서만 자람)"));
        return res;
    }

    // ------------------------------------------------------------------ goal

    // Farm: done when nothing can be done on the field now (all plots in view; nothing ripe; no empty plot while
    // seeds are at hand; no dry crop; no new plot worth digging) and something is growing or was harvested.
    public static bool GoalDone(World server, Entity player, out string text)
    {
        text = "";
        // review 고칠 것-2 (2026-11-08): a step with a mode is explicit work; it is done when AILife's confirmed work meets the
        // requested count (the field model has no finish_goal; the program completes measured steps)
        // farmdefect 7: a count-less step over a set area ends when the area has nothing left to do (AreaJudge; review M3:
        // its reads in the HITCH section farm.area)
        if (!string.IsNullOrEmpty(AIBrain.Goal.mode))
        {
            if (!AILifeGoalForm.FarmAreaStep(AIBrain.Goal.mode, AIBrain.Goal.where, AIBrain.Goal.count)) return AILife.ExplicitDone(AIBrain.Goal, "농사", out text);
            AIFarmPlotOrder.AreaEnd end; using (AIFrameProf.S("farm.area")) end = AreaJudge(server, player, null, out text);
            return end == AIFarmPlotOrder.AreaEnd.Done || end == AIFarmPlotOrder.AreaEnd.DoneHeld;
        }
        if ((AIBody.Current is FarmSkill || AIBody.Current is GroundFixSkill) && AIBody.Current.Status == SkillStatus.Running) return false;   // a running farm or ground fix skill finishes first
        var s = Take(server, player, AIBody.Pos(server, player));
        // 기지 설계 B11 (6.2 고침 3 N4): no plan tile left for me (nothing to till, no empty plan tile of mine with its seed) and nothing
        // ripe or dry in view, once the field is seen — done, the field's plots 0 too (others tilled the plan; an old empty plot out of the
        // plan). The plan is there only inside the main base (FarmPlanAt); outside it the field's own rule below walks there first
        if (AIFarmPlotBook.PlanEnds(s, FieldSeen(s)))
        {
            string unfit = AIFarmPlotBook.PlanWait(s);
            text = $"밭 일 끝(밭 계획) — 계획 {s.planNow.Farm.Total}칸 중 일군 칸 {s.plan.Tilled}, 내가 할 칸 없음, 자라는 중 {s.growing.Count}칸, 이번 접속 거둔 수 {S.harvested}{AIFarmPlotBook.EndFacts(s)}{(unfit != null ? " — " + unfit : "")}";
            return true;
        }
        if (AIFarmPlotBook.PlanKeeps(s)) return false;   // the plan's own work left for me (the ground fix's tiles): not the field's rule below
        if (s.plots == 0 || !FieldSeen(s)) return false;
        if (AIFarmRoots.ToCut(s).Count > 0) return false;   // a big root over a plot in view: cut it first
        // tiles only held back for a while do not keep the goal open (the words below name them); other work does
        // farmflow C3 (review D1): new plots worth digging keep it open only while a new plot tile in view is not held back
        // for hoeing; when every one is (and nothing else is left) it ends as the other held work does, the words name them
        var hoeHeld = new List<int2>(); int hoeFree = -1;
        if (s.Want > 0 && AIFarmPlotOrder.FieldIdle(s.ripe.Count, s.dry.Count, s.empty.Count, s.SeedsAvail, 0)) hoeFree = NewPlotTiles(server, player, s.me, 1, out hoeHeld).Count;
        if (!AIFarmPlotOrder.FieldIdle(s.ripe.Count, s.dry.Count, s.empty.Count, s.SeedsAvail, s.Want, hoeFree, hoeHeld.Count)) return false;
        if (s.growing.Count == 0 && S.harvested == 0) return false;   // nothing planted and no seeds: not done (stall says why)
        int heldN = s.HeldCount + hoeHeld.Count;
        if (hoeHeld.Count > 0) s.held["hoe"] = hoeHeld;
        text = $"밭 일 끝 — 자라는 중 {s.growing.Count}칸{(s.nextRipe >= 0f ? $"(다음 다 자람 약 {s.nextRipe:F0}초 뒤)" : "")}, 빈 칸 {s.empty.Count}{(s.empty.Count > 0 ? "(씨앗 없음)" : "")}, 이번 접속 거둔 수 {S.harvested}{(heldN > 0 ? $", 최근 실패해 잠시 빼 둔 칸 {heldN}칸({(hoeHeld.Count > 0 ? $"새 밭 후보 {hoeHeld.Count}칸 모두 포함; " : "")}{string.Join("; ", new List<string>(s.held.Keys).ConvertAll(k => $"{AILifeWords.Mode("farm", k)}: {FarmHeldText(k, s.held[k])}"))})" : "")}{AIFarmRoots.LeftFact(s)}";
        return true;
    }

    // farmdefect 7 (base14g fhoe t=2936, work/2026-11/2026-11-14-밭일구기멈춤/base14g-farm-defects.md 결함 7): the end of a
    // count-less step over a set area (rect / region / tile) — Core AIFarmPlotOrder.AreaDone over the area's tiles (hoe:
    // every tile of the area; the other acts: the plots inside it) and the step's own eligible tiles. Tiles only held
    // back for a while end it too and are named.
    // the hoe counts the area's tiles only (Core AIFarmPlotOrder.AreaHoe), no view scan nor order.
    // minute is no end (farmwait waits); an area with no plot in it (hoe: none of its tiles dug) is Empty (no end, told
    // as a block by EmptyFacts); the end's words name the growing crops and the same work outside the area. snapIn: the
    // caller's snapshot (EmptyFacts), else taken here when needed.
    private static AIFarmPlotOrder.AreaEnd AreaJudge(World server, Entity player, Snap snapIn, out string text)
    {
        text = "";
        var g = AIBrain.Goal;
        if (AIBody.Current is FarmSkill && AIBody.Current.Status == SkillStatus.Running) return AIFarmPlotOrder.AreaEnd.No;
        float3 me = AIBody.Pos(server, player);
        bool hoe = g.mode == "hoe";
        var area = hoe ? AreaTiles(g.where) : new List<int2>();
        if (!hoe) foreach (var t in FieldTiles(me)) if (InWhere(t, g.where)) area.Add(t);
        int seen = 0; foreach (var t in area) if (AIVision.CanSee(me, t)) seen++;
        if (seen < area.Count) return AIFarmPlotOrder.AreaEnd.No;   // part of the area out of view: no end (read nothing more)
        var request = AILife.ForGoal(g);
        var held = new List<int2>(); int left, worked = 0, waitSec = 0, growing = 0; float next = -1f; Snap snap = snapIn;
        bool designated = AIWayMemory.HasFarmCoordWhere(g.where);
        if (hoe)
        {
            var tr = new AITileReader(server); var blocked = AIObjects.BlockedInView(server, player, out _);
            AIFarmPlotOrder.AreaHoe(area, t => NewPlotOk(server, player, tr, blocked, me, t), t => { bool a = IsFarmHeld("hoe", t, designated); if (a) held.Add(t); return a; }, out left, out _);
            foreach (var t in area) if (IsPlot(t)) worked++;
        }
        else
        {
            snap = snap ?? Take(server, player, me);
            left = Eligible(server, player, me, request, snap, out held).Count;
            worked = area.Count;
            if (g.mode == "harvest") { next = HarvestNext(server, snap, request, out growing, out _, out _); waitSec = AIFarmPlotOrder.FarmWait(next); }
        }
        var rangeRoots = RangeRoots(server, player, me, g.mode, request.Item, g.where, null, snap, out string rootNoHand);
        var rootToCut = new List<int2>(); var rootLeft = new List<(int2 t, string why)>();
        AIFarmRoots.Sort(rangeRoots, rootNoHand, rootToCut, rootLeft);
        if (rootToCut.Count > 0) return AIFarmPlotOrder.AreaEnd.No;
        var end = AIFarmPlotOrder.AreaDone(false, area.Count, seen, left, held.Count, worked, waitSec, rootLeft.Count);
        if (end != AIFarmPlotOrder.AreaEnd.Done && end != AIFarmPlotOrder.AreaEnd.DoneHeld) return end;
        int outside = 0;
        if (!hoe) { var all = request.Copy(); all.Where = "farm"; foreach (var t in Eligible(server, player, me, all, snap, out _, false)) if (!InWhere(t, g.where)) outside++; }
        string heldText = held.Count > 0 ? $"최근 실패해 잠시 빼 둔 칸 {held.Count}칸({string.Join(" ", held.ConvertAll(t => $"({t.x},{t.y})"))}; {FarmHeldText(g.mode, held)})" : "";
        text = AIFarmPlotOrder.AreaEndText(g.mode, g.where, hoe, area.Count, heldText, growing, next, outside);
        if (rootLeft.Count > 0) text += FarmRootWords.RangeBlocked(rootLeft);
        if (g.mode == "plant") text += AIFarmSeedGround.Note(server, player, request.Item, snap.bare.FindAll(t => area.Contains(t)), snap);
        if (g.mode == "plant") NoteAreaGroundMismatch(server, player, request.Item, snap.bare.FindAll(t => area.Contains(t)));
        AreaAct(server, player, g, request, snap, area, text);   // the interaction record: an area plant end with tiles its ground left out
        AreaVerdictNote(server, player, g, request, snap, area, held, rootLeft.ConvertAll(x => x.t), text);   // the step result: done n of n + not done (AIFarm.StepResult.cs)
        return end;
    }
    // the tiles of a farm where that names them (rect corners in either order, region:x,y;x,y…, tile:x,y); none otherwise
    internal static List<int2> AreaTiles(string where)
    {
        var res = new List<int2>();
        if (Coordinates(where, "tile:", 2, out var xy)) res.Add(new int2(xy[0], xy[1]));
        else if (Coordinates(where, "rect:", 4, out var r))
        {
            for (int x = math.min(r[0], r[2]); x <= math.max(r[0], r[2]); x++)
                for (int y = math.min(r[1], r[3]); y <= math.max(r[1], r[3]); y++) res.Add(new int2(x, y));
        }
        else if (where != null && where.StartsWith("region:", StringComparison.Ordinal))
            foreach (var part in where.Substring(7).Split(';'))
                if (Coordinates("tile:" + part, "tile:", 2, out var t) && !res.Contains(new int2(t[0], t[1]))) res.Add(new int2(t[0], t[1]));
        return res;
    }

    public static string StallNote(World server, Entity player)
    {
        var s = Take(server, player, AIBody.Pos(server, player));
        string why = !s.SeedsAvail && s.growing.Count == 0 && s.ripe.Count == 0 ? "씨앗이 없음(가방·내 상자 모두), 거둘 것·자라는 것도 없음"
            : s.dry.Count > 0 && s.can != ObjectID.None && s.water < WaterPerUse && S.water.Count == 0 ? "물뿌리개에 물이 없고 기억한 물 칸이 없음"
            : "할 수 있는 밭 일이 없음";
        string widen = s.plan != null && s.plan.Room == 0 && s.plan.Left > 0 ? AIBasePlan.FarmWidenLine(AIBody.TileOf(AIBody.Pos(server, player))) : "";   // 기지 설계 B11 (6.2 G9): "기지 넓히기 판단 중"
        return $"{why}{(widen != "" ? " — " + widen : "")} — {SnapText(s)}, 기지 {AIBase.BaseText}, 준비: {AIBrain.PrepNote}";
    }

    // ------------------------------------------------------------------ candidates (added with the base options)

    public sealed class Selection
    {
        public string Mode, Key;
        public string Where, UpperWhere;   // farmrange N1: the request's and the goal's area (Eligible's filters), for counting a press's side changes
        public int SourceSlot, Offered, Requested;
        public ContainedObjectsBuffer Item;
        public readonly List<int> SourceSlots = new List<int>();
        public readonly List<ContainedObjectsBuffer> SourceItems = new List<ContainedObjectsBuffer>();
        public readonly List<int2> Tiles = new List<int2>();
        public readonly List<TileStamp> Before = new List<TileStamp>();
        // 2026-11-08 gaps: harvest by hitting the ripe crop when no hoe is in the bag (the game's attack path also calls
        // PlayerController.OnHarvest, PlayerController.cs:5922); planting with a seeder tool, which plants the first
        // plantable seed of the player's inventory over its area (SeederSlot.PlaceItem), so the seed stacks are only
        // checked, the tool slot is the held source.
        public bool Attack, Seeder;
        public readonly List<int> SeedSlots = new List<int>();
        public readonly List<ContainedObjectsBuffer> SeedItems = new List<ContainedObjectsBuffer>();
    }
    public struct TileStamp
    {
        public int2 Tile;
        public bool Dug, Watered, HasCrop, Ripe;
        public Entity CropEntity;
        public ObjectID CropId, HarvestId;
    }
    private struct SeedSlot { public int slot; public ContainedObjectsBuffer item; }
    private static string ItemKey(ContainedObjectsBuffer x) => x.objectID + (x.variation == 0 ? "" : "#v" + x.variation);
    private static bool ItemFilter(string value, ObjectID id, int variation = 0) => string.IsNullOrEmpty(value) || value == "all" || value == id.ToString() || value == id + "#v" + variation;
    // farmfix C (base14e2 live run fw1 t=842-848: a water goal item=HeartBerryPlant over 6 HeartBerrySeed never watered,
    // 'water 가능한 0칸'): a water / harvest item filter takes a crop of the item's growth chain (a seed and the plant it
    // grows into; the prefab's next object, ObjectPropertiesCD -1534320058, as SeedConfirmed reads it; Core
    // AIFarmPlotOrder.SameChain)
    private static bool CropItem(World w, string item, Crop crop)
    {
        if (ItemFilter(item, crop.id)) return true;
        int hash = item.IndexOf('#');
        if (!Enum.TryParse(hash >= 0 ? item.Substring(0, hash) : item, out ObjectID id) || id == ObjectID.None) return false;
        try
        {
            var em = w.EntityManager;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<PugDatabase.DatabaseBankCD>()))
            {
                if (q.CalculateEntityCount() != 1) return false;
                var bank = q.GetSingleton<PugDatabase.DatabaseBankCD>().databaseBankBlob;
                return AIFarmPlotOrder.SameChain((int)id, (int)crop.id, n =>
                {
                    Entity e = PugDatabase.GetPrimaryPrefabEntity((ObjectID)n, bank, 0);
                    if (e == Entity.Null || !em.HasComponent<ObjectPropertiesCD>(e)) return 0;
                    var pr = em.GetComponentData<ObjectPropertiesCD>(e);
                    return pr.TryGet<ObjectID>(-1534320058, out var next) ? (int)next : 0;
                });
            }
        }
        catch { return false; }
    }
    private static List<SeedSlot> SeedSlots(World w, Entity p)
    {
        var result = new List<SeedSlot>();
        for (int i = AIInventory.MainStart(w, p); i < AIInventory.MainEnd(w, p); i++)
            if (AIInventory.Read(w, p, i, out var x) && x.amount > 0 && SeedConfirmed(w, x.objectID, x.variation, out _)) result.Add(new SeedSlot { slot = i, item = x });
        return result;
    }
    // Require an actual growable placeable and crop/drop chain; food value is not seed classification.
    // What the chosen seed grows into (None when the game data does not say).
    internal static ObjectID SeedHarvest(World w, ContainedObjectsBuffer seed) => SeedConfirmed(w, seed.objectID, seed.variation, out var harvest) ? harvest : ObjectID.None;
    private static bool SeedConfirmed(World w, ObjectID id, int variation, out ObjectID harvest)
    {
        harvest = ObjectID.None;
        var info = PugDatabase.GetObjectInfo(id, variation);
        if (info == null || info.objectType != ObjectType.PlaceablePrefab) return false;
        var em = w.EntityManager;
        try
        {
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<PugDatabase.DatabaseBankCD>()))
            {
                if (q.CalculateEntityCount() != 1) return false;
                var bank = q.GetSingleton<PugDatabase.DatabaseBankCD>().databaseBankBlob;
                Entity current = PugDatabase.GetPrimaryPrefabEntity(id, bank, variation);
                if (current == Entity.Null || !em.HasComponent<GrowingCD>(current)) return false;
                for (int depth = 0; depth < 5 && current != Entity.Null; depth++)
                {
                    if (em.HasComponent<PlantCD>(current)) { harvest = em.GetComponentData<PlantCD>(current).objectToDropWhenHarvested; return harvest != ObjectID.None; }
                    if (!em.HasComponent<ObjectPropertiesCD>(current)) return false;
                    var properties = em.GetComponentData<ObjectPropertiesCD>(current);
                    if (!properties.TryGet<ObjectID>(-1534320058, out var next) || next == ObjectID.None) return false;
                    current = PugDatabase.GetPrimaryPrefabEntity(next, bank, 0);
                }
            }
        }
        catch { }
        return false;
    }
    private static TileStamp ReadTile(World w, int2 tile, Dictionary<int2, Crop> crops)
    {
        var tr = new AITileReader(w); var stamp = new TileStamp { Tile = tile, Dug = IsDug(tr, tile), Watered = IsWatered(tr, tile) };
        if (crops.TryGetValue(tile, out var crop)) { stamp.HasCrop = true; stamp.CropEntity = crop.e; stamp.CropId = crop.id; stamp.HarvestId = crop.harvest; stamp.Ripe = crop.ripe; }
        return stamp;
    }
    private static bool SameTile(TileStamp a, TileStamp b) => a.Dug == b.Dug && a.Watered == b.Watered && a.HasCrop == b.HasCrop && a.CropEntity == b.CropEntity && a.CropId == b.CropId && a.Ripe == b.Ripe;
    private static bool Coordinates(string text, string prefix, int n, out int[] values)
    {
        values = null; if (text == null || !text.StartsWith(prefix, StringComparison.Ordinal)) return false;
        var parts = text.Substring(prefix.Length).Split(','); if (parts.Length != n) return false;
        values = new int[n]; for (int i = 0; i < n; i++) if (!int.TryParse(parts[i], out values[i])) return false;
        return true;
    }
    private static bool InWhere(int2 tile, string where)
    {
        if (string.IsNullOrEmpty(where) || where == "farm" || where == "tiles") return true;
        if (Coordinates(where, "tile:", 2, out var xy)) return tile.x == xy[0] && tile.y == xy[1];
        if (Coordinates(where, "rect:", 4, out var r)) return tile.x >= math.min(r[0], r[2]) && tile.x <= math.max(r[0], r[2]) && tile.y >= math.min(r[1], r[3]) && tile.y <= math.max(r[1], r[3]);
        return where.StartsWith("region:", StringComparison.Ordinal) && (";" + where.Substring(7) + ";").Contains(";" + tile.x + "," + tile.y + ";");
    }
    private static List<int2> Eligible(World w, Entity p, float3 me, LifeSelection request, Snap snap) => Eligible(w, p, me, request, snap, out _);
    // avoided: this act's tiles left out for a while; by the body's position (me), so GoalDone's area end reads the same tiles without an observation
    private static List<int2> Eligible(World w, Entity p, float3 me, LifeSelection request, Snap snap, out List<int2> avoided, bool bound = true)
    {
        var tiles = new List<int2>(); var held = new List<int2>();
        var wet = new AITileReader(w);
        string upperWhere = bound ? GoalWhere(request) : null;
        bool designated = IsDesignatedFarm(request, upperWhere);
        switch (request.Mode)
        {
            case "plant":
                if (snap.plan != null && !ExplicitItem(request)) { string seed = SeedName(request.Item); foreach (var t in snap.empty) if (snap.plan.PlantOn((t.x, t.y), string.IsNullOrEmpty(seed) || seed == "all" ? null : seed)) tiles.Add(t); }
                else tiles.AddRange(snap.emptyAll ?? snap.empty);
                if (designated && snap.held.TryGetValue("plant", out var plantHeld)) foreach (var t in plantHeld) if (!tiles.Contains(t)) tiles.Add(t);
                AIFarmSeedGround.LeaveOut(w, p, AIFarmSeedGround.SeedOf(request.Item), tiles, wet, out _);
                break;
            case "water":
                tiles.AddRange(snap.dry);
                if (designated && snap.held.TryGetValue("water", out var waterHeld)) foreach (var t in waterHeld) if (!tiles.Contains(t)) tiles.Add(t);
                if (string.IsNullOrEmpty(request.Item) || request.Item == "all" || request.Item == "ground") foreach (var t in snap.bare) if (!IsWatered(wet, t)) tiles.Add(t);
                break;
            case "harvest":
                tiles.AddRange(snap.ripe);
                if (designated && snap.held.TryGetValue("harvest", out var harvestHeld)) foreach (var t in harvestHeld) if (!tiles.Contains(t)) tiles.Add(t);
                break;
            case "hoe":
                bool explicitRange = request.MatchesGoal && request.Goal is AIGoal explicitGoal && !string.IsNullOrEmpty(explicitGoal.where);
                int count = request.RequestedCount > 0 || explicitRange || !string.IsNullOrEmpty(request.Where) && request.Where != "farm" ? int.MaxValue : snap.Want;
                tiles.AddRange(NewPlotTiles(w, p, me, count, out var hoeHeld, snap, designated));
                held.AddRange(hoeHeld);
                break;
            case "fill": foreach (var t in S.water.Keys) if (AIVision.CanSee(me, t) && IsWater(wet, t)) tiles.Add(t); break;
        }
        if (!designated && snap.held.TryGetValue(request.Mode ?? "", out var snapHeld)) held.AddRange(snapHeld);
        held.RemoveAll(t => !InWhere(t, request.Where) || !InWhere(t, upperWhere));
        var ground = new AITileReader(w);
        tiles.RemoveAll(t => !InWhere(t, request.Where) || !InWhere(t, upperWhere) || (request.Mode == "plant" || request.Mode == "water" || request.Mode == "harvest") && !IsDug(ground, t)
            || request.Mode == "harvest" && (!snap.crops.TryGetValue(t, out var crop) || !CropItem(w, request.Item, crop))
            || request.Mode == "water" && (snap.crops.TryGetValue(t, out var wetCrop) ? request.Item == "ground" || !CropItem(w, request.Item, wetCrop) : !(string.IsNullOrEmpty(request.Item) || request.Item == "all" || request.Item == "ground")));
        avoided = request.Mode == "hoe" ? new List<int2>() : FilterFarmTiles(tiles, request.Mode, designated);
        foreach (var t in held) if (!avoided.Contains(t)) avoided.Add(t);
        return tiles;
    }
    private static List<List<int2>> Regions(List<int2> tiles)
    {
        var remaining = new HashSet<int2>(tiles); var groups = new List<List<int2>>();
        foreach (var anchor in tiles)
        {
            if (!remaining.Remove(anchor)) continue;
            var group = new List<int2> { anchor };
            for (int i = 0; i < group.Count; i++) foreach (var direction in new[] { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) })
            { var neighbour = group[i] + direction; if (remaining.Remove(neighbour)) group.Add(neighbour); }
            group.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y)); groups.Add(group);
        }
        return groups;
    }
    public static List<AILife.Entry> LifeEntries(World w, Entity p, AIObservation o, string curKey, LifeSelection request)
    {
        var result = new List<AILife.Entry>();
        if (string.IsNullOrEmpty(request.Mode))
        {
            foreach (string mode in new[] { "hoe", "plant", "water", "fill", "harvest" }) result.Add(new AILife.Entry { Op = "mode", Id = mode, Text = mode == "hoe" ? "기지 밭 자리 일구기" + AIFarmGroundFixRun.HoeText() : mode == "plant" ? "씨앗 심기" : mode == "water" ? "작물 물주기" : mode == "fill" ? "물뿌리개 물채우기" : "다 자란 작물 수확" });
            // 기지 설계 B11 (6.2 넓히기 줄 G9 · N3): the plan wants more tiles than the zones have — the open dig jobs or the widen judgement (a
            // fact line; the digging itself is B14's). Nothing without a plan (the list as before)
            var ps = AIBasePlan.On ? Take(w, p, o.pos) : null;
            if (ps?.plan != null && ps.plan.Room == 0 && ps.plan.Left > 0) { string widen = AIBasePlan.FarmWidenLine(AIBody.TileOf(o.pos)); if (widen != "") result.Add(new AILife.Entry { Text = widen }); }
            return result;
        }
        var snap = Take(w, p, o.pos);
        if (request.Mode == "plant" && string.IsNullOrEmpty(request.Item))
        {
            var seen = new HashSet<string>();
            // 기지 설계 B11 (6.2 plant, Q6): with the farm plan only the plan's seeds, the most short crop first — keep_seeds and seeds out
            // of the plan are not planted; a seed the goal named wins
            bool byPlan = snap.plan != null && !ExplicitItem(request);
            var slots = SeedSlots(w, p);
            if (byPlan) slots.Sort((a, b) => snap.plan.Order.IndexOf(a.item.objectID.ToString()).CompareTo(snap.plan.Order.IndexOf(b.item.objectID.ToString())));
            foreach (var seed in slots)
            {
                if (byPlan && !snap.plan.Order.Contains(seed.item.objectID.ToString())) continue;
                string key = ItemKey(seed.item); if (seen.Add(key)) result.Add(new AILife.Entry { Op = "item", Id = key, Text = $"{key} — 확인된 종자, 가방 슬롯 {seed.slot}, {seed.item.amount}개{(byPlan ? $", 밭 계획에 모자란 {(snap.plan.Short.TryGetValue(seed.item.objectID.ToString(), out int sh) ? sh : 0)}칸" : "")}" });
            }
            if (result.Count == 0) result.Add(new AILife.Entry { Text = byPlan ? "밭 계획 작물의 확인된 종자가 가방에 없음. 계획 밖 종자는 심지 않음." : "실제 설치·작물 연결이 확인된 가방 종자 없음. 미확인 종자는 실행하지 않음." });
            return result;
        }
        if (request.Mode == "plant" && string.IsNullOrEmpty(request.Second))
        {
            var seeders = SeederSlots(w, p);
            if (seeders.Count > 0)
            {
                var first = FirstSeederSeed(w, p);
                string firstText = first.slot < 0 ? "가방에 뿌릴 수 있는 확인된 종자 없음" : $"가방 앞쪽 첫 종자 {ItemKey(first.item)}(슬롯 {first.slot})";
                result.Add(new AILife.Entry { Op = "second", Id = "hand", Text = "씨앗을 손에 들고 칸마다 심기" });
                var seenTool = new HashSet<string>();
                foreach (var tool in seeders) if (seenTool.Add(ItemKey(tool.item)))
                    result.Add(new AILife.Entry { Op = "second", Id = "seeder:" + ItemKey(tool.item), Text = $"씨앗 뿌리개 {ItemKey(tool.item)}(슬롯 {tool.slot})로 범위 심기 — 게임 규칙상 {firstText}을 씀(고른 종자와 같을 때만 실행)" });
                return result;
            }
        }
        if ((request.Mode == "water" || request.Mode == "harvest") && string.IsNullOrEmpty(request.Item))
        {
            result.Add(new AILife.Entry { Op = "item", Id = "all", Text = request.Mode == "water" ? "물 안 준 작물과 작물 없는 판 땅 전체" : "작물 종류 전체" }); var seen = new HashSet<string>();
            if (request.Mode == "water") result.Add(new AILife.Entry { Op = "item", Id = "ground", Text = "작물 없는 판 땅만 미리 물주기" });
            foreach (var crop in snap.crops.Values) if (seen.Add(crop.id.ToString())) result.Add(new AILife.Entry { Op = "item", Id = crop.id.ToString(), Text = crop.id.ToString() });
            return result;
        }
        if (string.IsNullOrEmpty(request.Where) || request.Where == "tiles")
        {
            var eligible = Eligible(w, p, o.pos, request, snap, out var avoided);
            string avoidedText = FarmAvoidedText(request.Mode, avoided);
            if (avoidedText != null) result.Add(new AILife.Entry { Text = avoidedText });
            // farmrange 6 (base14e live run, evidence-live14e/seg-k-fw3.log: 803 options over the API's 255, the decision was
            // not sent): the lists that grow with the world are cut to the nearest ones (the rest is told in one line)
            if (request.Where == "tiles")
            {
                var near = Nearest(eligible, o.pos, MaxTileOptions);
                foreach (var tile in near) result.Add(new AILife.Entry { Op = "where", Id = $"tile:{tile.x},{tile.y}", Text = $"특정 칸 ({tile.x},{tile.y}) — {request.Mode}" });
                if (eligible.Count > near.Count) result.Add(new AILife.Entry { Text = $"{request.Mode} 가능한 칸 {eligible.Count}개 중 가까운 {near.Count}개만 보임" });
            }
            else
            {
                // farmdefect 1 (d, base14g L8-1 #1014-#1029: the whole-field entry with 0 fill tiles chosen three times, a dead
                // end each): with nothing to do the whole-field entry is a fact, and no tile list is offered; for fill only
                // the remembered waters below stay choosable
                if (eligible.Count == 0) result.Add(new AILife.Entry { Text = $"관측한 밭 전체 — {request.Mode} 가능한 0칸(고를 것 없음)" });
                else
                {
                    result.Add(new AILife.Entry { Op = "where", Id = "farm", Text = $"관측한 밭 전체 — {request.Mode} 가능한 {eligible.Count}칸" });
                    foreach (var group in Regions(eligible)) result.Add(new AILife.Entry { Op = "where", Id = "region:" + string.Join(";", group.ConvertAll(t => $"{t.x},{t.y}")), Text = $"연결구역 ({group[0].x},{group[0].y}) — {group.Count}칸, {request.Mode} 가능" });
                    result.Add(new AILife.Entry { Op = "where", Id = "tiles", Text = "특정 칸 목록 보기" });
                }
                string bound = GoalWhere(request);   // farmdefect 2: only the remembered plots inside the goal's area
                var farPlots = new List<int2>(); if (request.Mode != "fill" || eligible.Count > 0) foreach (var tile in FieldTiles(o.pos)) if (!AIVision.CanSee(o.pos, tile) && InWhere(tile, bound)) farPlots.Add(tile);
                var nearPlots = Nearest(farPlots, o.pos, MaxRememberedOptions);
                foreach (var tile in nearPlots) result.Add(new AILife.Entry { Op = "where", Id = $"tile:{tile.x},{tile.y}", Text = $"기억한 밭 ({tile.x},{tile.y}), 현재 화면 밖·상태 모름; 가서 확인" });
                if (farPlots.Count > nearPlots.Count) result.Add(new AILife.Entry { Text = $"화면 밖 기억한 밭 {farPlots.Count}칸 중 가까운 {nearPlots.Count}칸만 보임" });
                if (request.Mode == "fill" && AIFarmPlotOrder.CanWantsWater(snap.can != ObjectID.None, snap.water, snap.waterMax))   // the remembered waters with a can to fill, as the walk
                {
                    var farWater = new List<int2>(); foreach (var tile in S.water.Keys) if (!AIVision.CanSee(o.pos, tile)) farWater.Add(tile);
                    var nearWater = Nearest(farWater, o.pos, MaxRememberedOptions);
                    foreach (var tile in nearWater) result.Add(new AILife.Entry { Op = "where", Id = $"tile:{tile.x},{tile.y}", Text = $"기억한 물 ({tile.x},{tile.y}), 마지막 관측 {AIMemory.Ago(S.water[tile])}; 가서 확인" });
                    if (farWater.Count > nearWater.Count) result.Add(new AILife.Entry { Text = $"화면 밖 기억한 물 {farWater.Count}칸 중 가까운 {nearWater.Count}칸만 보임" });
                }
            }
            return result;
        }
        var exact = ExactCandidate(w, p, o, curKey, request);
        if (exact != null) result.Add(new AILife.Entry { Id = exact.key, Text = exact.desc, Candidate = exact });
        else result.Add(new AILife.Entry { Text = $"선택 {request.Mode}/{request.Item}/{request.Where}에 현재 적합한 밭 칸·종자·도구·물이 없음. 다른 대상으로 대체하지 않음." });
        return result;
    }
    public static AICandidate ExactCandidate(World w, Entity p, AIObservation o, string curKey, LifeSelection request) => ExactCandidate(w, p, o, curKey, request, null);
    // read: what this call read (the snapshot, the eligible count and held tiles) for EmptyFacts (review M3)
    private static AICandidate ExactCandidate(World w, Entity p, AIObservation o, string curKey, LifeSelection request, ExactRead read)
    {
        if (AILife.RequestSatisfied(request)) return null;
        if (request == null || string.IsNullOrEmpty(request.Mode) || request.Mode == "plant" && string.IsNullOrEmpty(request.Item)) return null;
        if (Coordinates(request.Where, "tile:", 2, out var xy))
        {
            var tile = new int2(xy[0], xy[1]);
            // farmdefect 2: a remembered plot outside the goal's area is no walk (its work would not count, nor be the step's)
            if (!AIVision.CanSee(o.pos, tile) && (FieldTiles(o.pos).Contains(tile) && InWhere(tile, GoalWhere(request)) || request.Mode == "fill" && S.water.ContainsKey(tile) && AIFarmPlotOrder.CanWantsWater(WaterCan(w, p, out _, out int cw, out int cm, out _), cw, cm)))   // the fill: a can to fill (not full), as FillWalk
            {
                if (GoOption(w, p, o.pos, tile, request.Mode == "fill" ? "기억한 물" : "기억한 밭", "화면 밖·현재 상태 모름, 도착 후 재관측", curKey, out var go, true)) return go;
                return null;
            }
        }
        var snap = Take(w, p, o.pos); var targets = Eligible(w, p, o.pos, request, snap, out var readHeld);
        if (read != null) { read.snap = snap; read.eligible = targets.Count; read.held = readHeld; }
        if (targets.Count == 0)
        {
            if (DesignatedHoeWalk(w, p, o, curKey, request, out var hoeWalk)) return hoeWalk;
            // 기지 설계 B11 (6.2 G8): the plan's tiles left to till are all out of view — walk to the nearest of them
            if (snap.plan != null && request.Mode == "hoe" && snap.plan.Want > 0 && snap.plan.Hoe.Count == 0 && snap.plan.RoomOut.Count > 0)   // review-b11 좋음 11: no walk with no tile worth tilling
            {
                int2 near = default; float nd = float.MaxValue;
                foreach (var t in snap.plan.RoomOut) { float d = math.distance(o.pos.xz, new float2(t.x, t.y)); if (d < nd) { nd = d; near = new int2(t.x, t.y); } }
                if (GoOption(w, p, o.pos, near, "밭 구역", $"밭 계획의 남은 일굴 칸 {snap.plan.RoomOut.Count}칸이 모두 화면 밖, 도착 후 재관측", curKey, out var zoneGo)) return zoneGo;
            }
            if (request.Mode == "hoe" && AIFarmGroundFixRun.Offer(w, p, o, snap.plan, curKey, out var gfc, out var gfTo) && (gfc != null || GoOption(w, p, o.pos, gfTo, "밭 바닥 고르기 칸", "바닥을 고를 칸이 모두 화면 밖, 도착 후 재관측", curKey, out gfc))) return gfc;   // the ground fix after the hoe's tiles and their walk (AIFarmGroundFixRun.Offer)
            // 기지 설계 HEAD 추가 고침 (review-b11 확인 4): a design and no farm plan to go by (judging, resting, total 0) — no tile to till in
            // view: walk to the design's farm zone (the old hoe rule inside it), not stand waiting for the plan
            if (snap.plan == null && snap.zoneOnly != null && request.Mode == "hoe" && snap.Want > 0)
            {
                var me = AIBody.TileOf(o.pos);
                if (FarmPlanView.NearestZoneTile(AIBasePlan.FarmZoneRects(me), me.x, me.y, (x, y) => AIVision.CanSee(o.pos, new int2(x, y)), out var zt)
                    && GoOption(w, p, o.pos, new int2(zt.x, zt.y), "밭 구역", "기지 설계의 밭 구역에 일굴 칸이 화면에 없음(밭 계획 전), 도착 후 재관측", curKey, out var zoneWalk)) return zoneWalk;
            }
            // farmfix C (base14e2 live run fw1 t=793-800): the walk to the field is offered when the plots of the
            // request's area (its where and the goal's) are all out of view — not only when no plot at all is in view
            // (for where farm / none the two are the same)
            // farmdefect 1: the fill step's walk to a remembered water (no water in view); the harvest step's wait beside
            // the field (the next ripe within a minute)
            if (request.Mode == "fill") return FillWalk(w, p, o.pos, snap, curKey, request);
            bool designated = IsDesignatedFarm(request, GoalWhere(request));
            if (snap.plots > 0 && FieldOutOfView(request, o.pos, out int2 field) && GoOption(w, p, o.pos, field, "밭", "화면 밖·현재 상태 모름, 도착 후 재관측", curKey, out var go, designated)) return go;
            if (request.Mode == "hoe" && snap.Want > 0 && AIFarmPlotBook.BaseToWalk(snap, out int2 home) && GoOption(w, p, o.pos, home, "기지 밭 자리", "돌볼 기지 밖에 서 있음 — 기지에 들어가 그 기지의 밭 자리(계획 칸·밭 구역·기지 범위)를 봄", curKey, out var homeGo)) return homeGo;   // outside every base: to the base's farm room
            // re-review 2 R1-1 (b): a harvest whose crop in view is ripe within the wait's minute waits first
            var wait = request.Mode == "harvest" ? HarvestWait(w, o.pos, snap, request) : null;
            // re-review R1 (a): the step's plots out of view not checked lately -> the walk to the nearest; a plot with no
            // way to it is checked as 'no way' (re-review 2 R1-2: the step holds, the route search stops), the next is tried
            UncheckedPlots(w, o.pos, request, snap, out var far);   // also notes the plots in view as checked
            var nextAct = AIFarmPlotOrder.EmptyOrder(wait != null ? wait.waitSeconds : 0, far.Count);
            if (nextAct == AIFarmPlotOrder.EmptyNext.Wait) return wait;
            if (nextAct == AIFarmPlotOrder.EmptyNext.Walk)
                foreach (var t in far)
                {
                    if (GoOption(w, p, o.pos, t, "기억한 밭(이 단계에서 아직 확인 안 함)", "보이는 범위에 할 칸이 없음 — 화면 밖 밭의 지금 상태를 보러 감, 도착 후 재관측", curKey, out var chk, out bool walking, designated)) return chk;
                    if (walking) return null;   // already walking there
                    S.checkedPlots.NoteNoWay(AIGoals.GoalRevision, t, Time.realtimeSinceStartup);
                }
            return null;
        }
        if (request.Mode == "plant" && request.Second != null && request.Second.StartsWith("seeder:", StringComparison.Ordinal)) return SeederCandidate(w, p, o, request, snap, targets);
        int source = -1; ContainedObjectsBuffer selected = default;
        for (int i = AIInventory.MainStart(w, p); i < AIInventory.MainEnd(w, p); i++)
        {
            if (!AIInventory.Read(w, p, i, out var x) || x.objectID == ObjectID.None) continue;
            var info = PugDatabase.GetObjectInfo(x.objectID, x.variation); if (info == null) continue;
            bool usable = request.Mode == "plant" ? ItemFilter(request.Item, x.objectID, x.variation) && x.amount > 0 && SeedConfirmed(w, x.objectID, x.variation, out _) : request.Mode == "hoe" || request.Mode == "harvest" ? info.objectType == ObjectType.Hoe && !PlayerController.ItemIsBroken(x.objectData) : info.objectType == ObjectType.WaterCan && !PlayerController.ItemIsBroken(x.objectData);
            if (usable && (source < 0 || request.Mode == "plant" && x.amount > selected.amount)) { source = i; selected = x; }
        }
        if (source < 0 && request.Mode == "harvest") return AttackHarvestCandidate(w, p, o, request, snap, targets);
        if (source < 0) return null;
        var sources = new List<int>(); var sourceItems = new List<ContainedObjectsBuffer>();
        sources.Add(source); sourceItems.Add(selected);
        int seedCount = selected.amount;
        if (request.Mode == "plant")
            for (int i = AIInventory.MainStart(w, p); i < AIInventory.MainEnd(w, p); i++)
                if (i != source && AIInventory.Read(w, p, i, out var x) && x.objectID == selected.objectID && x.variation == selected.variation && x.amount > 0)
                { sources.Add(i); sourceItems.Add(x); seedCount += x.amount; }
        int available = targets.Count;
        if (request.Mode == "plant") available = math.min(available, seedCount);
        if (request.Mode == "water") available = math.min(available, selected.amount / WaterPerUse);
        if (request.Mode == "fill") available = CanCapacity(w, selected.objectID) > selected.amount ? math.min(1, available) : 0;
        int requested = request.RequestedCount > 0 ? request.RequestedCount : math.min(6, available);
        int offered = math.min(6, math.min(requested, available)); if (offered <= 0) return null;
        var payload = new Selection { Mode = request.Mode, SourceSlot = source, Item = selected, Offered = offered, Requested = requested, Where = request.Where, UpperWhere = GoalWhere(request) };
        payload.SourceSlots.AddRange(sources); payload.SourceItems.AddRange(sourceItems);
        payload.Tiles.AddRange(Nearest(targets, o.pos, offered));
        foreach (var tile in payload.Tiles) payload.Before.Add(ReadTile(w, tile, snap.crops));
        payload.Key = $"farm:{request.Mode}:{selected.objectID}#v{selected.variation}:s{source}:a{selected.auxDataIndex}:v{selected.variationUpdateCount}:n{offered}:" + string.Join(";", payload.Tiles.ConvertAll(t => $"{t.x},{t.y}"));
        for (int i = 0; i < sources.Count; i++) payload.Key += $":src{sources[i]}={sourceItems[i].auxDataIndex},{sourceItems[i].amount},{sourceItems[i].variationUpdateCount}";
        var binding = request.Copy(); binding.OfferedCount = offered;
        // farmfix B: a RootPlant is no hoe target (game rule); the skill hits it instead
        var roots = request.Mode == "harvest" ? payload.Tiles.FindAll(t => snap.crops.TryGetValue(t, out var rc) && rc.root) : new List<int2>();
        string rootNote = roots.Count == 0 ? "" : $" 그중 [{string.Join(" ", roots.ConvertAll(t => $"({t.x},{t.y})"))}]은 RootPlant라 괭이로 못 거둠(게임 규칙): 괭이를 내려놓고 쳐서 거둠.";
        return new AICandidate { kind = "farm", key = payload.Key, actionMode = request.Mode, tiles = new List<int2>(payload.Tiles), tile = payload.Tiles[0], itemId = selected.objectID, itemVariation = selected.variation, itemCount = offered, progress = binding.MatchesGoal, farm = payload, life = binding,
            desc = $"{request.Mode} — {selected.objectID}(변형 {selected.variation}, 선택 슬롯 {source})로 [{string.Join(" ", payload.Tiles.ConvertAll(t => $"({t.x},{t.y})"))}]. 요청 {requested}칸 / 이번 시도 {offered}칸 / 현재 가능 {available}칸 / 잔량 {math.max(0, requested - offered)}칸 / 현재 부족 {math.max(0, requested - available)}칸. 작업 확인과 실제 가방 확보는 따로 관측.{rootNote}" };
    }
    // Walks to a remembered water tile when no water is in view (ordered by Core AIFarmPlotOrder.WaterOrder;
    // falls back to the next two if the first has no route). Only applies to the goal's own fill step with a non-full can.
    public const int FillWalkTries = 3;
    private static AICandidate FillWalk(World w, Entity p, float3 me, Snap snap, string curKey, LifeSelection request)
    {
        if (!(request.MatchesGoal && request.Goal is AIGoal g && g.mode == "fill")) return null;
        if (request.Where != null && request.Where.StartsWith("tile:", StringComparison.Ordinal)) return null;
        if (!AIFarmPlotOrder.CanWantsWater(snap.can != ObjectID.None, snap.water, snap.waterMax) || S.water.Count == 0) return null;
        var far = new List<int2>(); foreach (var t in S.water.Keys) if (!AIVision.CanSee(me, t)) far.Add(t);
        foreach (var t in AIFarmPlotOrder.WaterOrder(far, snap.plots > 0 ? FieldCentre(me) : AIBase.BaseTile, me.xz, FillWalkTries))
        {
            if (GoOption(w, p, me, t, "기억한 물", $"물뿌리개 {snap.can} 물 {snap.water}/{snap.waterMax}, 화면에 물 없음 — 도착해 보이면 채우기 후보가 뜸(마지막 관측 {AIMemory.Ago(S.water[t])})", curKey, out var go, out bool running)) return go;
            if (running) return null;   // already walking there
        }
        return null;
    }
    // farmdefect 1 (b, L8-1 #85-#91): the harvest step with nothing ripe in its area / item: when a watered crop of it is
    // ripe within a minute, wait beside the field (Core AIFarmPlotOrder.FarmWait: up to 5 s) — the goal's own step only.
    // Review M2: a count-less area step waits too (its end, AreaJudge, waits for the same minute)
    private static AICandidate HarvestWait(World w, float3 me, Snap snap, LifeSelection request)
    {
        if (!request.MatchesGoal || !(request.Goal is AIGoal)) return null;
        float next = HarvestNext(w, snap, request, out _, out int2 at, out ObjectID id);
        int sec = AIFarmPlotOrder.FarmWait(next);
        if (sec <= 0) return null;
        return new AICandidate { kind = "farmwait", key = $"farmwait:{at.x},{at.y}", tile = at, waitSeconds = sec, progress = true, life = request.Copy(),
            desc = $"밭 곁에서 {sec}초 기다리기 — 다음 다 자람 약 {next:F0}초 뒤 ({at.x},{at.y}) {id}(거두기 아님). 지금 거둘 다 자란 칸 0; 다 자라면 거두기 후보가 다시 뜸" };
    }
    // the harvest request's growing crops (its where, the goal's bound, its item) and the soonest one ripe (-1: none known —
    // not watered); one rule for the wait, the area end and the empty facts (review L4)
    private static float HarvestNext(World w, Snap snap, LifeSelection request, out int growing, out int2 at, out ObjectID id)
    {
        growing = 0; at = default; id = ObjectID.None; float next = -1f;
        string upper = GoalWhere(request);
        var tr = new AITileReader(w); float now = Time.realtimeSinceStartup;
        foreach (var t in snap.growing)
        {
            if (!snap.crops.TryGetValue(t, out var crop) || !StepCropGrowing(w, request, upper, t, crop, now)) continue;
            growing++;
            float left = SecondsLeft(crop, IsWatered(tr, t));
            if (left >= 0f && (next < 0f || left < next)) { next = left; at = t; id = crop.id; }
        }
        return next;
    }
    // re-review 3 R2-1: the harvest request's growing crop at t by Core AIFarmPlotOrder.HarvestGrowing (its where, the goal's
    // bound, its item, not ripe, not held back) — the one filter of HarvestNext; the check's end reads the same inputs
    private static bool StepCropGrowing(World w, LifeSelection request, string upper, int2 t, Crop crop, float now)
        => AIFarmPlotOrder.HarvestGrowing(InWhere(t, request.Where) && InWhere(t, upper), CropItem(w, request.Item, crop), crop.ripe, IsFarmHeld("harvest", t, IsDesignatedFarm(request, upper)));
    public static string WaitStale(World w, Entity p, AICandidate c)
        => AIBrain.Goal.kind != GoalKind.Farm || AIBrain.Goal.mode != "harvest" ? "농사 수확 단계가 아님" : null;
    // farmdefect re-review R1 (a): for the goal's own step (not hoe: it digs new ground; not fill), with nothing to do
    // in view — the area's plots in view are noted as checked (S.checkedPlots, until the crop on them is ripe or
    // FarmChecked.CheckSeconds: re-review 2 R1-1 (a)), far = those out of view not checked now, nearest first (Core
    // AIFarmPlotOrder.UncheckedWalk); the same set is EmptyFacts' unseen
    private static bool UncheckedPlots(World w, float3 me, LifeSelection request, Snap snap, out List<int2> far)
    {
        far = new List<int2>();
        if (request.Mode == "hoe" || request.Mode == "fill" || !(request.MatchesGoal && request.Goal is AIGoal g && (g.mode == request.Mode || string.IsNullOrEmpty(g.mode) && AIFarmPlotOrder.FieldIdle(snap.ripe.Count, snap.dry.Count, snap.empty.Count, snap.SeedsAvail, 0)))) return false;
        string upper = GoalWhere(request);
        var area = new List<int2>(); foreach (var t in snap.field) if (InWhere(t, request.Where) && InWhere(t, upper)) area.Add(t);
        var tr = new AITileReader(w); float now = Time.realtimeSinceStartup;
        // re-review 3 R2-1: a check ends when the step's own growing crop is ripe (harvest only, Core CheckRipeIn), else after
        // FarmChecked.CheckSeconds — a ripe crop that is not this step's work no longer ends it at once
        bool designated = IsDesignatedFarm(request, upper);
        return AIFarmPlotOrder.UncheckedWalk(area, t => AIVision.CanSee(me, t), S.checkedPlots, AIGoals.GoalRevision, now,
            t => snap.crops.TryGetValue(t, out var c) ? AIFarmPlotOrder.CheckRipeIn(request.Mode, InWhere(t, request.Where) && InWhere(t, upper), CropItem(w, request.Item, c), c.ripe, IsFarmHeld("harvest", t, designated), SecondsLeft(c, IsWatered(tr, t))) : -1f,
            me.xz, out _, out far);
    }
    // what ExactCandidate read (review M3: EmptyFacts uses it instead of reading again); eligible < 0 = not read (a tile walk)
    private sealed class ExactRead { public Snap snap; public int eligible = -1; public List<int2> held; }
    // farmdefect 1 (c): the facts of a farm step with a mode that has nothing to do now and no direct choice — key without the
    // counts that tick (seconds; review L7: held tiles only as 'some'), text for the upper LLM, hold (review M1: Core
    // AIFarmPlotOrder.EmptyHolds — 'nothing to do' and fill's no water / full / no can, no plot of the area out of view);
    // false when nothing is asked (a plant step without an item: EmptyStepAsked) or something else ends or moves it (the
    // count met, an area step's end). An area with no plot in it (AreaJudge Empty) is told as a block ("noplot").
    private static bool EmptyFacts(World w, Entity p, float3 me, LifeSelection request, ExactRead read, out string key, out string text, out bool hold)
    {
        key = text = null; hold = false;
        var g = AIBrain.Goal;
        if (AILife.RequestSatisfied(request)) return false;
        var snap = read?.snap ?? Take(w, p, me);
        List<int2> held; int n;
        if (read != null && read.eligible >= 0) { n = read.eligible; held = read.held ?? new List<int2>(); }
        else n = Eligible(w, p, me, request, snap, out held).Count;
        if (!AIFarmPlotOrder.EmptyStepAsked(request.Mode, request.Item, n)) return false;
        var end = AIFarmPlotOrder.AreaEnd.No;
        if (AILifeGoalForm.FarmAreaStep(g.mode, g.where, g.count)) { end = AreaJudge(w, p, snap, out _); if (end == AIFarmPlotOrder.AreaEnd.Done || end == AIFarmPlotOrder.AreaEnd.DoneHeld) return false; }
        // re-review R1: the area's plots out of view not yet checked in this step (ExactCandidate noted the ones in view)
        int unseen = 0; string upper = GoalWhere(request);
        // re-review 2 R1-3: hoe targets new ground, not the plots — no unseen (as fill); checks end in time (R1-1 a)
        float nowT = Time.realtimeSinceStartup;
        if (request.Mode != "fill" && request.Mode != "hoe") foreach (var t in snap.field) if (InWhere(t, request.Where) && InWhere(t, upper) && !AIVision.CanSee(me, t) && !S.checkedPlots.Has(AIGoals.GoalRevision, t, nowT)) unseen++;
        int2 field = default;
        float next = -1f; int growing = 0;
        if (request.Mode == "harvest") next = HarvestNext(w, snap, request, out growing, out _, out _);
        bool hoeAway = DesignatedHoeEmpty(request, out string hoeAwayWhy);
        var x = new AIFarmPlotOrder.EmptyIn
        {
            Mode = request.Mode, Item = request.Item, Eligible = n, Unseen = unseen, NoPlot = end == AIFarmPlotOrder.AreaEnd.Empty,
            Away = hoeAway || request.Mode != "fill" && snap.plots > 0 && FieldOutOfView(request, me, out field),
            CanNone = snap.can == ObjectID.None, CanFull = snap.can != ObjectID.None && !AIFarmPlotOrder.CanWantsWater(true, snap.water, snap.waterMax), WaterKnown = S.water.Count > 0, NextRipe = next,
        };
        if (!AIFarmPlotOrder.EmptyVerdict(x, out string code, out hold)) return false;
        string why;
        switch (code)
        {
            case "noplot": why = request.Mode == "hoe" ? $"범위 {AILifeWords.Where(g.where)} 안에 일굴 수 있는 칸이 없음(일군 칸 0) — 이 단계는 할 수 없음" : $"범위 {AILifeWords.Where(g.where)} 안 밭 0칸 — 이 단계는 할 수 없음"; break;
            case "nocan": why = "물뿌리개 없음"; break;
            case "full": why = $"물뿌리개가 가득 참({snap.water}/{snap.waterMax})"; break;
            case "nowater": why = "기억한 물 칸 없음"; break;
            case "noway": why = "화면에 물이 없고 기억한 물 칸으로 가는 길을 찾지 못함"; break;
            case "away": why = hoeAway ? $"지정한 일굴 칸이 화면 밖이고 이동할 수 없음 — {hoeAwayWhy}" : $"범위의 밭이 모두 화면 밖이고 ({field.x},{field.y})로 가는 길을 찾지 못함"; break;
            case "tool": why = request.Mode == "fill" ? $"보이는 물 {n}칸이 있으나 채울 수 없음" : $"대상 {n}칸이 있으나 실행할 도구·씨앗·물이 맞지 않음(괭이 {(snap.hoe == ObjectID.None ? "없음" : snap.hoe.ToString())}, 물뿌리개 {(snap.can == ObjectID.None ? "없음" : $"{snap.water}/{snap.waterMax}")}, 씨앗 가방 {snap.seedsBag})"; break;
            case "0:unknown": case "0:late": why = $"범위 안 다 자란 칸 0, 자라는 중 {growing}칸, 다음 다 자람 {(next < 0f ? "모름(물 준 자라는 작물 없음)" : $"약 {next:F0}초 뒤({AIFarmPlotOrder.WaitMaxSeconds:F0}초 넘으면 기다리지 않음)")}"; break;
            default:
                if (request.Mode == "plant")
                    why = $"범위 안 심을 빈 칸 0({AIFarmSeedGround.EmptyWords(w, p, request.Item, snap, t => InWhere(t, request.Where) && InWhere(t, upper))})";
                else why = request.Mode == "water" ? "범위 안 물 안 준 칸 0" : request.Mode == "hoe" ? "범위 안 새로 일굴 칸 0" : "할 칸 0";
                break;
        }
        int checkedN = S.checkedPlots.Count(AIGoals.GoalRevision, nowT), noWay = S.checkedPlots.NoWay(AIGoals.GoalRevision, nowT);
        if (unseen > 0) why += $", 범위의 화면 밖 밭 {unseen}칸 이 단계에서 아직 확인 안 함";
        else if (checkedN > 0 && request.Mode != "fill" && request.Mode != "hoe") why += $", 이 단계에서 확인한 밭 {checkedN}칸 모두 할 칸 없음{(noWay > 0 ? $"(그중 화면 밖 {noWay}칸은 길 없음)" : "")}(익을 시각이나 {FarmChecked.CheckSeconds:F0}초 뒤 다시 봄)";
        if (request.Mode == "hoe" && code != "tool") why += AIFarmPlotBook.RoomFact(snap);   // where the base's farm room is, the request waited on
        if (held.Count > 0) { string heldWhy = FarmHeldText(request.Mode, held); why += $", 최근 실패해 잠시 빼 둔 칸 {held.Count}칸{(heldWhy == "" ? "" : $"({heldWhy})")}"; }
        if (g.count > 0 && IsDesignatedFarm(request, upper)) why += RangeRootBlockedNote(w, p, me, request, upper, snap);
        int remaining = g.count > 0 ? AILife.Remaining(request) : -1;
        key = $"{request.Mode}|{request.Item}|{request.Where}|{remaining}|{code}|{(held.Count > 0 ? "h" : "")}|{(unseen > 0 ? "u" : "")}";
        if (code == "0" && request.Mode == "plant") NoteEmptyGroundMismatch(w, p, request.Item, snap.bare.FindAll(t => InWhere(t, request.Where) && InWhere(t, upper)), key);
        text = $"{AILifeWords.Mode("farm", request.Mode)}{(string.IsNullOrEmpty(request.Item) ? "" : " " + request.Item)} · {(string.IsNullOrEmpty(request.Where) ? "범위 정하지 않음" : AILifeWords.Where(request.Where))}: {why}. {(g.count > 0 ? $"요청 {g.count}칸 중 남은 {remaining}칸" : "정한 칸 수 없음(계속 돌보기)")}. 밭: {SnapText(snap)}";
        NoteEmptyAct(request, snap, me, code, why, key);   // the interaction record: these facts as a range failure when told (AIFarm.Acts.cs)
        return true;
    }
    private static List<SeedSlot> SeederSlots(World w, Entity p)
    {
        var result = new List<SeedSlot>();
        for (int i = AIInventory.MainStart(w, p); i < AIInventory.MainEnd(w, p); i++)
        {
            if (!AIInventory.Read(w, p, i, out var x) || x.objectID == ObjectID.None) continue;
            var info = PugDatabase.GetObjectInfo(x.objectID, x.variation);
            if (AIShare.SortCarried(w, p, x.objectID)) continue;   // 상자분류정리 K7 review-k7b N2: a sort carry is no tool of mine (off: never)
            if (info != null && info.objectType == ObjectType.Seeder && !PlayerController.ItemIsBroken(x.objectData)) result.Add(new SeedSlot { slot = i, item = x });
        }
        return result;
    }
    // The seed a seeder will use: SeederSlot.PlaceItem walks the player's inventory buffer from slot 0 and takes the first
    // seed that can be planted (game rule); the mod reads the main inventory in the same order (추정: equipment slots hold no seeds).
    private static SeedSlot FirstSeederSeed(World w, Entity p)
    {
        foreach (int i in AIInventory.CarriedSlots(w, p))   // main then worn pouches, the buffer order the game walks (review L13)
            if (AIInventory.Read(w, p, i, out var x) && x.amount > 0 && SeedConfirmed(w, x.objectID, x.variation, out _)) return new SeedSlot { slot = i, item = x };
        return new SeedSlot { slot = -1 };
    }
    private static AICandidate SeederCandidate(World w, Entity p, AIObservation o, LifeSelection request, Snap snap, List<int2> targets)
    {
        string toolKey = request.Second.Substring("seeder:".Length);
        var tool = SeederSlots(w, p).Find(x => ItemKey(x.item) == toolKey || x.item.objectID.ToString() == toolKey);
        if (tool.item.objectID == ObjectID.None) return null;
        var seed = FirstSeederSeed(w, p);
        if (seed.slot < 0 || !ItemFilter(request.Item, seed.item.objectID, seed.item.variation)) return null;   // the game would plant another seed
        var payload = new Selection { Mode = "plant", Seeder = true, SourceSlot = tool.slot, Item = tool.item, Where = request.Where, UpperWhere = GoalWhere(request) };
        payload.SourceSlots.Add(tool.slot); payload.SourceItems.Add(tool.item);
        int seedCount = 0;
        foreach (int i in AIInventory.CarriedSlots(w, p))
            if (AIInventory.Read(w, p, i, out var x) && x.objectID == seed.item.objectID && x.variation == seed.item.variation && x.amount > 0) { payload.SeedSlots.Add(i); payload.SeedItems.Add(x); seedCount += x.amount; }
        int available = math.min(targets.Count, seedCount);
        int requested = request.RequestedCount > 0 ? request.RequestedCount : math.min(6, available);
        int offered = math.min(6, math.min(requested, available)); if (offered <= 0) return null;
        payload.Offered = offered; payload.Requested = requested;
        payload.Tiles.AddRange(Nearest(targets, o.pos, offered));
        foreach (var tile in payload.Tiles) payload.Before.Add(ReadTile(w, tile, snap.crops));
        payload.Key = $"farm:plant:seeder:{tool.item.objectID}#v{tool.item.variation}:s{tool.slot}:a{tool.item.auxDataIndex}:v{tool.item.variationUpdateCount}:seed{seed.item.objectID}#v{seed.item.variation}:n{offered}:" + string.Join(";", payload.Tiles.ConvertAll(t => $"{t.x},{t.y}"));
        for (int i = 0; i < payload.SeedSlots.Count; i++) payload.Key += $":seed{payload.SeedSlots[i]}={payload.SeedItems[i].amount}";
        var binding = request.Copy(); binding.OfferedCount = offered;
        return new AICandidate { kind = "farm", key = payload.Key, actionMode = "plant", tiles = new List<int2>(payload.Tiles), tile = payload.Tiles[0], itemId = seed.item.objectID, itemVariation = seed.item.variation, itemCount = offered, progress = binding.MatchesGoal, farm = payload, life = binding,
            desc = $"plant — 씨앗 뿌리개 {tool.item.objectID}(슬롯 {tool.slot})로 [{string.Join(" ", payload.Tiles.ConvertAll(t => $"({t.x},{t.y})"))}]부터 범위 심기. 쓰이는 종자는 게임 규칙상 가방 앞쪽 첫 종자 {ItemKey(seed.item)}(슬롯 {seed.slot}, 전체 {seedCount}개). 요청 {requested}칸 / 이번 대상 {offered}칸 / 현재 가능 {available}칸. 한 번 누름의 실제 범위는 도구 크기를 따르며(추정) 실제로 심긴 대상 칸만 작업으로 셈." };
    }
    private static AICandidate AttackHarvestCandidate(World w, Entity p, AIObservation o, LifeSelection request, Snap snap, List<int2> targets)
    {
        if (!AIBody.CanHitObject(w, p, out _, out _)) return null;   // 검수 1 F2: the hand FarmSkill hits the crop with
        int available = targets.Count;
        int requested = request.RequestedCount > 0 ? request.RequestedCount : math.min(6, available);
        int offered = math.min(6, math.min(requested, available)); if (offered <= 0) return null;
        var payload = new Selection { Mode = "harvest", Attack = true, SourceSlot = -1, Offered = offered, Requested = requested, Where = request.Where, UpperWhere = GoalWhere(request) };
        payload.Tiles.AddRange(Nearest(targets, o.pos, offered));
        foreach (var tile in payload.Tiles) payload.Before.Add(ReadTile(w, tile, snap.crops));
        payload.Key = $"farm:harvest:attack:n{offered}:" + string.Join(";", payload.Tiles.ConvertAll(t => $"{t.x},{t.y}"));
        var binding = request.Copy(); binding.OfferedCount = offered;
        return new AICandidate { kind = "farm", key = payload.Key, actionMode = "harvest", tiles = new List<int2>(payload.Tiles), tile = payload.Tiles[0], itemCount = offered, progress = binding.MatchesGoal, farm = payload, life = binding,
            desc = $"harvest — 괭이 없음: 든 무기/손으로 다 자란 작물을 쳐서 거두기 [{string.Join(" ", payload.Tiles.ConvertAll(t => $"({t.x},{t.y})"))}](게임의 공격 경로도 수확 처리). 요청 {requested}칸 / 이번 시도 {offered}칸 / 현재 가능 {available}칸. 작물이 사라지거나 다 자란 상태가 아니게 된 칸만 작업, 실제 가방 확보는 따로 관측." };
    }
    public static string Stale(World w, Entity p, AICandidate candidate) => SelectionStale(w, p, candidate?.farm);
    public static string SelectionStale(World w, Entity p, Selection selected)
    {
        if (selected == null) return "농사 명시 선택 payload 없음";
        ContainedObjectsBuffer item = default;
        if (!selected.Attack && (!AIInventory.Read(w, p, selected.SourceSlot, out item) || !AIInventory.Stamp(item).Exact(AIInventory.Stamp(selected.Item)))) return "선택한 종자/도구 슬롯 상태가 바뀜";
        for (int i = 0; i < selected.SourceSlots.Count; i++)
            if (!AIInventory.Read(w, p, selected.SourceSlots[i], out var sourceItem) || !AIInventory.Stamp(sourceItem).Exact(AIInventory.Stamp(selected.SourceItems[i]))) return "선택한 종자 묶음의 슬롯 상태가 바뀜";
        for (int i = 0; i < selected.SeedSlots.Count; i++)
            if (!AIInventory.Read(w, p, selected.SeedSlots[i], out var seedItem) || !AIInventory.Stamp(seedItem).Exact(AIInventory.Stamp(selected.SeedItems[i]))) return "씨앗 뿌리개가 쓸 종자 슬롯 상태가 바뀜";
        if (!selected.Attack && (selected.Mode != "plant" || selected.Seeder) && PlayerController.ItemIsBroken(item.objectData)) return "선택한 농사 도구가 부서짐";
        float3 me = AIBody.Pos(w, p); var crops = CropsInView(w, me);
        // farmstale (2026-11-14): one reader and one blocked set for the whole check; a hoe tile is checked by the scan's own
        // rule (NewPlotOk) instead of the whole ordered list per tile (6 tiles x 3 checks per answer x ~1.8 s = the 32 s
        // frames of the base-20261114c live run)
        var tr = new AITileReader(w);
        HashSet<int2> plotBlocked = selected.Mode == "hoe" ? AIObjects.BlockedInView(w, p, out _) : null;
        int changed = 0;   // tiles someone else changed since the choice: the run skips them
        foreach (var before in selected.Before)
        {
            if (!AIVision.CanSee(me, before.Tile)) return $"선택한 칸 ({before.Tile.x},{before.Tile.y})이 현재 안 보임";
            var nowStamp = ReadTile(w, before.Tile, crops);
            if (!SameTile(before, nowStamp))
            {
                // farmhoe 3 (review L5): the check at the start logs the two stamps as TileStale does
                AIPlayerSpikeMod.Log($"FARM: chosen tile ({before.Tile.x},{before.Tile.y}) changed before the start [{selected.Mode} {selected.Before.IndexOf(before) + 1}/{selected.Before.Count}]: at the choice {RuleStamp(before)} / now {RuleStamp(nowStamp)}; the run skips it");
                changed++;
                continue;
            }
            if (selected.Mode == "fill" && !IsWater(tr, before.Tile)) return "선택한 물이 사라짐";
            if (selected.Mode == "hoe" && !NewPlotOk(w, p, tr, plotBlocked, me, before.Tile))
            {
                var top = tr.Top(before.Tile);
                AIPlayerSpikeMod.Log($"FARM: chosen tile ({before.Tile.x},{before.Tile.y}) no longer a new plot tile at the start: in view {(AIVision.CanSee(me, before.Tile) ? 1 : 0)}, plot {(IsPlot(before.Tile) ? 1 : 0)}, blocked {(plotBlocked.Contains(before.Tile) ? 1 : 0)}, top {top.tileType}/{top.tileset}");
                return "선택한 땅 현재 조건이 바뀜";
            }
        }
        if (changed > 0 && changed == selected.Before.Count) return $"선택한 칸 {changed}곳의 작물/땅 상태가 모두 바뀜";
        return null;
    }
    public const string StaleUnseenWhy = "선택한 작업 칸이 화면 밖으로 바뀜";
    public static string TileStale(World w, Entity p, Selection selection, int index) => TileStale(w, p, selection, index, null, out _);
    // farmhoe (2026-11-14) / farmrange 2: with what this run's presses did (RunSets, from each press's whole area), a
    // chosen tile a press of this run changed (dug, watered, harvested, planted; noted as a plot) is this run's work
    // (thisRun, Core/AIFarmHoeRule.Judge), not a changed tile. Any other change ends the run as before, and is logged with
    // the two stamps (diagnosis).
    public sealed class RunSets
    {
        public readonly HashSet<int2> Dug = new HashSet<int2>(), Watered = new HashSet<int2>(), Harvested = new HashSet<int2>(), Planted = new HashSet<int2>();
        public AIFarmHoeRule.ByRun Of(int2 t) => new AIFarmHoeRule.ByRun { Dug = Dug.Contains(t), Watered = Watered.Contains(t), Harvested = Harvested.Contains(t), Planted = Planted.Contains(t) };
    }
    public static string TileStale(World w, Entity p, Selection selection, int index, RunSets run, out bool thisRun)
    {
        thisRun = false;
        if (selection == null || index < 0 || index >= selection.Before.Count) return null;
        var before = selection.Before[index]; var me = AIBody.Pos(w, p);
        if (!AIVision.CanSee(me, before.Tile)) return StaleUnseenWhy;
        var now = ReadTile(w, before.Tile, CropsInView(w, me));
        if (SameTile(before, now)) return null;
        var by = run != null ? run.Of(before.Tile) : default;
        var verdict = AIFarmHoeRule.Judge(RuleStamp(before), RuleStamp(now), by);
        if (verdict == AIFarmHoeRule.Verdict.ThisRun) { thisRun = true; return null; }
        AIPlayerSpikeMod.Log($"FARM: chosen tile ({before.Tile.x},{before.Tile.y}) changed before its turn [{selection.Mode} {index + 1}/{selection.Before.Count}]: "
            + $"at the choice {RuleStamp(before)} / now {RuleStamp(now)}; by a press of this run: dug {(by.Dug ? "yes" : "no")}, watered {(by.Watered ? "yes" : "no")}, harvested {(by.Harvested ? "yes" : "no")}, planted {(by.Planted ? "yes" : "no")}");
        return "선택한 칸의 작물/땅이 작업 전에 바뀜";
    }
    // farmrange N1 (farmhoe-review-2.md): a tile inside the selection's area (the request's where and the goal's where,
    // the filters of Eligible); outside it a side change of a press is noted (plot) but not counted as work
    public static bool InSelectionArea(Selection s, int2 t) => s == null || InWhere(t, s.Where) && InWhere(t, s.UpperWhere);
    // Eligible's upperWhere. farmdefect 2: under a farm goal over a rect / region / tile every farm selection but fill is
    // held inside it, bound to the goal or not (Core AIFarmPlotOrder.UpperWhere); so are FieldOutOfView, the selection's
    // UpperWhere (InSelectionArea: the press's side changes counted, the size's InArea) and the remembered plots offered
    private static string GoalWhere(LifeSelection request)
    {
        if (request == null) return null;
        var g = AIBrain.Goal;
        return AIFarmPlotOrder.UpperWhere(g != null && g.kind == GoalKind.Farm, g?.mode, g?.where, request.Branch, request.Mode, request.MatchesGoal && request.Goal is AIGoal goal ? goal.where : null);
    }
    private static AIFarmHoeRule.Stamp RuleStamp(TileStamp s) => new AIFarmHoeRule.Stamp
    {
        Dug = s.Dug, Watered = s.Watered, HasCrop = s.HasCrop, Ripe = s.Ripe,
        CropIndex = s.CropEntity.Index, CropVersion = s.CropEntity.Version, CropId = (int)s.CropId
    };
    // farmrange 1 (2026-11-14, farmrange-design.md 1.1): the held farm tool's area. max = the item's prefabTileSize.x;
    // resizable = the equipment prefab has ResizableTileSizeCD; var = the player's PlacementSizeByEquipmentTypeBuffer for
    // the tool's slot type (254 = not set yet); k = Core AIToolSize.Size (farmflow C3: moved there). gameStart = PlacementCD.bestPositionToPlaceAt
    // (the start the game took last tick for the aimed point). Any part not read stays at its "unknown" value.
    public struct ToolRange
    {
        public bool Read, GameStartRead;
        public string Slot;
        public int Max, Var, K;
        public bool Resizable;
        public int2 GameStart;
        public bool GameCanPlace;
        public override string ToString() => Read ? $"{Slot} max {Max} resizable {(Resizable ? 1 : 0)} var {Var} k {K}" : "tool range not read";
    }
    private static bool _rangeErrLogged;
    public static ToolRange ReadToolRange(World w, Entity p, ContainedObjectsBuffer held)
    {
        var r = new ToolRange { Max = -1, Var = -1, K = -1 };
        try
        {
            var em = w.EntityManager;
            var info = PugDatabase.GetObjectInfo(held.objectID, held.variation);
            if (info != null)
            {
                EquipmentSlotType slot; string name;
                if (info.objectType == ObjectType.Hoe) { slot = EquipmentSlotType.HoeSlot; name = "hoe"; }
                else if (info.objectType == ObjectType.WaterCan) { slot = EquipmentSlotType.WaterCanSlot; name = "watercan"; }
                else if (info.objectType == ObjectType.Seeder) { slot = EquipmentSlotType.SeederSlot; name = "seeder"; }
                else { slot = EquipmentSlotType.NonUsableSlot; name = null; }
                if (name != null)
                {
                    r.Slot = name; r.Max = math.max(1, info.prefabTileSize.x);
                    using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<PugDatabase.DatabaseBankCD>()))
                        if (q.CalculateEntityCount() == 1)
                        {
                            var prefab = PugDatabase.GetPrimaryPrefabEntity(held.objectID, q.GetSingleton<PugDatabase.DatabaseBankCD>().databaseBankBlob, held.variation);
                            r.Resizable = prefab != Entity.Null && em.HasComponent<ResizableTileSizeCD>(prefab);
                        }
                    if (em.HasBuffer<PlacementSizeByEquipmentTypeBuffer>(p))
                    {
                        var buf = em.GetBuffer<PlacementSizeByEquipmentTypeBuffer>(p, true);
                        // review L1: GetElementForEquipment is ElementAt (no length check in a release build); its slots
                        // are Shovel 0, WaterCan 1, Hoe 2, Roofing 3, Seeder 4 (PlacementSizeByEquipmentTypeBufferExtensions)
                        int index = slot == EquipmentSlotType.WaterCanSlot ? 1 : slot == EquipmentSlotType.HoeSlot ? 2 : 4;
                        if (buf.Length > index) r.Var = buf.GetElementForEquipment(slot).sizeVariationToPlace;
                    }
                    r.K = AIToolSize.Size(r.Max, r.Resizable, r.Var);
                    r.Read = true;
                }
            }
            if (em.HasComponent<PlacementCD>(p))
            {
                var pc = em.GetComponentData<PlacementCD>(p);
                r.GameStart = new int2(pc.bestPositionToPlaceAt.x, pc.bestPositionToPlaceAt.z); r.GameCanPlace = pc.canPlaceObject; r.GameStartRead = true;
            }
        }
        catch (Exception e)
        {
            if (!_rangeErrLogged) { _rangeErrLogged = true; AIPlayerSpikeMod.LogError("farm: tool range read failed (logged once)", e); }
        }
        return r;
    }
    // the cells of an area (AIFarmRange.Tiles order) as the press rules see them. farmflow C4 (farmrange-design-34.md 3.1):
    // Rail (RL) and Immune (IM) from the tile read; extras = the reads that plan or check a press's size also get the ground
    // decorations, the diggable objects, the objects and the unseen tiles (AIFarmCellRead, AITileReader.cs)
    public static AIFarmRange.Cell[] ReadRange(World w, Entity p, int2 s, int k, bool removable, bool extras = false)
    {
        var tiles = AIFarmRange.Tiles(s, k);
        var res = new AIFarmRange.Cell[tiles.Count];
        var tr = new AITileReader(w);
        var me = AIBody.Pos(w, p);
        var crops = CropsInView(w, me);
        Dictionary<int2, int> gone = removable ? RemovableByWater(w, s, k) : null;
        var ex = extras ? AIFarmCellRead.Read(w, p, s, k) : null;
        for (int i = 0; i < tiles.Count; i++)
        {
            var t = tiles[i];
            tr.Read(t, out var c);
            var top = tr.Top(t);
            var cell = new AIFarmRange.Cell { Dug = c.HasDug, Watered = c.HasWatered };
            cell.Ground = top.tileType == TileType.ground && Hoeable(w, p, top.tileset);
            cell.NonGround = top.tileType == TileType.floor || top.tileType == TileType.rug || top.tileType == TileType.rail || top.tileType == TileType.litFloor
                || top.tileType == TileType.looseFlooring || top.tileType == TileType.chrysalis || top.tileType == TileType.groundSlime;
            cell.Slime = top.tileType == TileType.groundSlime;
            // farmflow C4: RL = a rail on top (the same read that makes it NonGround -> DIG_UP). The one place to read rails
            // through AIRail.AnyRail / AIRailRead.At (rail-14f 55f5af5a, a rail under the top too) once that is in the base
            cell.Rail = top.tileType == TileType.rail;
            // IM only on the size's reads (review L-3: on the other reads a 1x1 press on an immune tile with a floor beside
            // stays predicted DigUp and held back before it, as in C3, instead of None and six presses the game ignores)
            if (ex != null) { cell.Immune = c.HasImmune; cell.Decor = ex.Decor.Contains(t); cell.DigObject = ex.DigObject.Contains(t); cell.Object = ex.Object.Contains(t); cell.Unknown = ex.Unseen.Contains(t); }
            cell.Water = top.tileType == TileType.water && top.tileset != 3;
            if (crops.TryGetValue(t, out var crop))
            {
                cell.HasCrop = true; cell.CropIndex = crop.e.Index; cell.CropVersion = crop.e.Version; cell.CropId = (int)crop.id; cell.RootPlant = crop.root;
                // HoeSlot.EntityIsPlantReadyForHarvest: PlantCD and finished growing (a seed with GrowingCD only is not
                // ready: review L6), or a wild mushroom always
                cell.Ripe = crop.ripe && w.EntityManager.HasComponent<PlantCD>(crop.e) || crop.id == ObjectID.Mushroom || crop.id == ObjectID.MossMushroom || crop.id == ObjectID.GlowingMushroom;
            }
            if (gone != null && gone.TryGetValue(t, out int rid)) { cell.Removable = true; cell.RemovableId = rid; }
            res[i] = cell;
        }
        return res;
    }
    // tiles of the area with something water removes (CanBeRemovedByWaterCD; WaterCanSlot.PlaceItem removes it instead of watering)
    private static Dictionary<int2, int> RemovableByWater(World w, int2 s, int k)
    {
        var res = new Dictionary<int2, int>();
        var em = w.EntityManager;
        using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<CanBeRemovedByWaterCD>(), ComponentType.ReadOnly<LocalTransform>()))
        using (var ents = q.ToEntityArray(Allocator.Temp))
            foreach (var e in ents)
            {
                var t = AIBody.TileOf(em.GetComponentData<LocalTransform>(e).Position);
                if (AIFarmRange.Inside(s, k, t) && !res.ContainsKey(t)) res[t] = em.HasComponent<ObjectDataCD>(e) ? (int)em.GetComponentData<ObjectDataCD>(e).objectID : 0;
            }
        return res;
    }
    // farmflow C4 (farmrange-design-34.md 4.3, user 2026-11-15 Q1): where a hoe press may make a new plot, for the square
    // (s, k): inside the field's spots (the base's farm room: AIFarmPlotBook.Spots), FallbackField there (doors and
    // their neighbours, objects: not field)
    public static IFarmField FieldRule(World w, Entity p, int2 s, int k)
    {
        return new AIFarmSpotField(new FallbackField(AIFarmCellRead.Doors(w, s, k), AIFarmCellRead.Objects(w, p, s, k)), AIFarmPlotBook.Spots(w, p, AIBody.TileOf(AIBody.Pos(w, p))));
    }
    public static AISkill Make(AICandidate candidate) => new FarmSkill(candidate.farm) { Key = candidate.key };
    public static List<AICandidate> Candidates(World w, Entity p, AIObservation o, string curKey)
    {
        var result = new List<AICandidate>(); if (AIBrain.Goal.kind != GoalKind.Farm) return result;
        var request = AILife.ForGoal(AIBrain.Goal);
        if (!string.IsNullOrEmpty(request.Mode))
        {
            var read = new ExactRead();
            var c = ExactCandidate(w, p, o, curKey, request, read); if (c != null) result.Add(c);
            RangeRootCandidates(w, p, o, curKey, request, read, result);
            if (result.Count > 0) AILife.NoteFarmEmpty("", "");
            else if (string.IsNullOrEmpty(curKey)) { string key, text; bool hold; using (AIFrameProf.S("farm.empty")) EmptyFacts(w, p, o.pos, request, read, out key, out text, out hold); AILife.NoteFarmEmpty(key, text, hold); }
            return result;
        }
        if (!string.IsNullOrEmpty(request.Item)) return result; // require explicit mode, never infer it from a seed
        var snap = Take(w, p, o.pos);
        // 기지 설계 review-b11 확인 8 (Q6): with the farm plan only the plan's seeds are planted (a tile with no patch too) and fetched
        bool byPlan = snap.plan != null;
        foreach (string mode in new[] { "harvest", "plant", "water", "fill", "hoe" })
        {
            var q = request.Copy(); q.Mode = mode; q.Where = "farm";
            if (mode == "plant") foreach (var seed in SeedSlots(w, p)) { if (byPlan && !snap.plan.IsPlanSeed(seed.item.objectID.ToString())) continue; q.Item = ItemKey(seed.item); var c = ExactCandidate(w, p, o, curKey, q); if (c != null && !result.Exists(x => x.key == c.key)) result.Add(c); }
            else { var c = ExactCandidate(w, p, o, curKey, q); if (c != null && !result.Exists(x => x.key == c.key)) result.Add(c); }
        }
        if (byPlan) AIFarmSeedFetch.Candidates(w, p, o, curKey, snap, result);   // the plan's seeds out of the chests, the walk to a seen empty plan tile (FarmPlanView's one count)
        else if (snap.seedsBag == 0 && snap.seedsChest > 0 && (snap.empty.Count > 0 || snap.Want > 0))
            result.AddRange(AIBase.ItemTakeCandidates(w, p, o, curKey, id => IsSeed(w, id), 10, "밭에 심을 씨앗이 가방에 없음", true));
        AIFarmRoots.Candidates(w, p, o, curKey, snap, result);   // a big root over a plot in view: cut it
        if (!snap.SeedsAvail) WildSeedOptions(w, p, o.pos, curKey, result);
        return result;
    }
    private static void Log(List<AICandidate> res, Snap s) => AIPlayerSpikeMod.Log($"FARM: {SnapText(s)}; options {res.Count}{(res.Count > 0 ? ": " + string.Join(" | ", res.ConvertAll(c => c.key)) : "")}");

    private static AICandidate Opt(string act, List<int2> tiles, ObjectID item, string desc) =>
        new AICandidate { kind = "farm", key = $"farm:{act}:{tiles[0].x},{tiles[0].y}", actionMode = act, tiles = tiles, tile = tiles[0], itemId = item, progress = true, desc = desc };

    private static List<int2> Nearest(List<int2> l, float3 me, int n)
    {
        var c = new List<int2>(l);
        c.Sort((a, b) => math.distance(me.xz, (float2)a).CompareTo(math.distance(me.xz, (float2)b)));
        if (c.Count > n) c.RemoveRange(n, c.Count - n);
        // visit in a short chain: nearest first, then each next nearest to the last
        var res = new List<int2>();
        float2 at = me.xz;
        while (c.Count > 0)
        {
            int bi = 0; float bd = float.MaxValue;
            for (int i = 0; i < c.Count; i++) { float d = math.distance(at, (float2)c[i]); if (d < bd) { bd = d; bi = i; } }
            res.Add(c[bi]); at = (float2)c[bi]; c.RemoveAt(bi);
        }
        return res;
    }

    // farmfix C: the plots inside the request's area (Eligible's filters), none in view -> the one to walk to
    // (Core AIFarmPlotOrder.FieldToWalk)
    private static bool FieldOutOfView(LifeSelection request, float3 me, out int2 field)
    {
        string upper = GoalWhere(request);
        var area = new List<int2>(); var seen = new List<bool>();
        foreach (var t in FieldTiles(me))
            if (InWhere(t, request.Where) && InWhere(t, upper)) { area.Add(t); seen.Add(AIVision.CanSee(me, t)); }
        return AIFarmPlotOrder.FieldToWalk(area, seen, out field);
    }

    private static int2 FieldCentre(float3 me)
    {
        float2 sum = float2.zero; int n = 0; var field = FieldTiles(me);
        foreach (var t in field) { sum += (float2)t; n++; }
        if (n == 0) return AIBase.BaseTile;
        float2 c = sum / n; int2 best = default; float bd = float.MaxValue;
        foreach (var t in field) { float d = math.distance(c, (float2)t); if (d < bd) { bd = d; best = t; } }
        return best;
    }

    internal static bool WalkOption(World w, Entity p, float3 me, int2 at, string what, string why, string curKey, out AICandidate c, out bool running) => GoOption(w, p, me, at, what, why, curKey, out c, out running);
    private static bool GoOption(World server, Entity player, float3 me, int2 at, string what, string why, string curKey, out AICandidate c, bool designated = false) => GoOption(server, player, me, at, what, why, curKey, out c, out _, designated);
    private static bool GoOption(World server, Entity player, float3 me, int2 at, string what, string why, string curKey, out AICandidate c, out bool running, bool designated = false)
    {
        c = null; running = false; NoteGoFail("");
        if (!designated && AIWayLayer.Memory.PlanNoneOut(at, false)) return false;
        var tr = new AITileReader(server);
        var stands = new List<int2>();
        HashSet<int2> blocked;
        try { blocked = new HashSet<int2>(AIObjects.BlockedInView(server, player, out _)); } catch { blocked = new HashSet<int2>(); }
        foreach (var rs in AIMemory.RememberedStations(me)) blocked.Add(rs.tile);
        for (int r = 1; r <= 3 && stands.Count == 0; r++)
            for (int x = -r; x <= r; x++)
                for (int y = -r; y <= r; y++)
                {
                    if (math.max(math.abs(x), math.abs(y)) != r) continue;
                    var t = at + new int2(x, y);
                    if ((AIVision.CanSee(me, t) || AIMemory.SeenTile(t)) && tr.Walkable(t) && !blocked.Contains(t)) stands.Add(t);
                }
        stands.Sort((a, b) => math.distance(me.xz, (float2)a).CompareTo(math.distance(me.xz, (float2)b)));
        int2 st = default; string w = "";
        var plan = stands.Count > 0 ? AIApproach.FirstImmediate(server, player, stands, out st, out w) : null;
        if (plan != null) AIWayLayer.Memory.Planned(at, WayPlanSays.Found, "", $"farm:go:{at.x},{at.y}");
        else if (stands.Count > 0) AIWayLayer.Memory.Planned(at, WayPlanSays.None, w, $"farm:go:{at.x},{at.y}");
        if (plan == null) { NoteGoFail(stands.Count == 0 ? "주변 설 칸을 아직 모름" : string.IsNullOrEmpty(w) ? "갈 길을 찾지 못함" : $"갈 길 없음({w})"); AIPlayerSpikeMod.Log($"FARM: no route to {what} ({at.x},{at.y}): {w}"); return false; }
        string k = $"dig:{st.x},{st.y}";
        if (k == curKey) { running = true; return false; }
        float d = math.distance(me.xz, (float2)at);
        c = AIApproach.WalkCandidate(st, what, true,
            $"{what}로 가기 — ({at.x},{at.y}) 여기서 {d:F0}칸. 까닭: {why}. 아는 길 {plan.path.Count}칸{(plan.walls.Count > 0 ? $", 부술 {plan.BlockSummary()}" : ", 부술 벽 0개")}, 예상 약 {plan.EstimatedSeconds:F0}초. ({st.x},{st.y})에 서면 끝(밭 일은 따로).");
        return true;
    }

    // Ground tiles to dig: in view, 3-9 tiles from base, top tile ground of a hoeable tileset, walkable, no object on it,
    // not a recently failed tile; next to the existing plots first (one compact field), else about 4 tiles from base.
    private static List<int2> NewPlotTiles(World server, Entity player, float3 me, int n) => NewPlotTiles(server, player, me, n, out _);
    internal static List<int2> HoeTiles(World server, Entity player, Snap snap) => NewPlotTiles(server, player, snap.me, int.MaxValue, out _, snap);   // every tile a hoe step would till now
    // farmfix R5 (review: with count = Want the first n tiles were picked and the avoided ones removed after, so 0 tiles
    // could be left while safe tiles were next): the hoe's avoided tiles are left out of the candidates before the pick
    // (base14g merge: the farm plan's candidates too)
    private static List<int2> NewPlotTiles(World server, Entity player, float3 me, int n, out List<int2> avoided, Snap snap = null, bool designated = false)
    {
        if (snap?.plan != null)
        {
            var pc = new List<int2>();
            foreach (var h in snap.plan.Hoe) pc.Add(new int2(h.x, h.y));
            var zonePlots = new List<int2>();
            foreach (var k in snap.field) if (snap.planNow.InZone(k.x, k.y)) zonePlots.Add(k);
            avoided = FilterFarmTiles(pc, "hoe", designated);
            return AIFarmPlotOrder.Order(pc, zonePlots, AIBody.TileOf(me), me.xz, n);
        }
        var tr = new AITileReader(server);
        var blocked = AIObjects.BlockedInView(server, player, out _);
        int2 b = AIBody.TileOf(me);
        var view = AIVision.ViewRect(me);
        var cand = new List<int2>();
        var zoneOnly = snap?.zoneOnly;
        var spots = AIFarmPlotBook.Spots(server, player, b);
        for (int x = view.X0; x <= view.X1; x++)
            for (int y = view.Y0; y <= view.Y1; y++)
            {
                var t = new int2(x, y);
                if (zoneOnly != null && !zoneOnly(t.x, t.y) || !spots(t)) continue;
                if (NewPlotOk(server, player, tr, blocked, me, t)) cand.Add(t);
            }
        avoided = FilterFarmTiles(cand, "hoe", designated);
        return AIFarmPlotOrder.Order(cand, FieldTiles(me), b, me.xz, n);
    }

    // One tile as a new plot tile (NewPlotTiles' scan of the tiles in view, the hoe area's end, SelectionStale): in view, not already a plot, no object on it, top tile
    // ground of a hoeable tileset, a walkable tile next to it. Prior failed presses are observations, not a tile ban.
    // The rule is Core's AIFarmPlotOrder.NewPlot (tested); the game reads stay lazy as before (no tile read for a tile
    // out of view, a plot or blocked; Hoeable only for ground, HasStand last).
    private static bool NewPlotOk(World server, Entity player, AITileReader tr, HashSet<int2> blocked, float3 me, int2 t)
    {
        bool inView = AIVision.CanSee(me, t), isPlot = IsPlot(t), isBlocked = blocked.Contains(t);
        if (!AIFarmPlotOrder.NewPlot(inView, isPlot, isBlocked, true, true, true)) return false;
        var top = tr.Top(t);
        bool ground = top.tileType == TileType.ground, hoeable = ground && Hoeable(server, player, top.tileset);
        if (!AIFarmPlotOrder.NewPlot(inView, isPlot, isBlocked, ground, hoeable, true)) return false;
        return AIFarmPlotOrder.NewPlot(inView, isPlot, isBlocked, ground, hoeable, HasStand(tr, t));
    }

    // With no seed anywhere: break ripe wild plants in view (on natural ground; crops on dug-up ground are harvested by the farm work); they give their fruit
    // and may give seeds (learned drops tell after the first one).
    private static void WildSeedOptions(World server, Entity player, float3 me, string curKey, List<AICandidate> res)
    {
        var em = server.EntityManager;
        var l = new List<(float d, Crop c, float3 p)>();
        foreach (var kv in CropsInView(server, me))
        {
            var c = kv.Value;
            if (!c.ripe || AIFarmPlotBook.FieldCrop(server, c.e)) continue;   // a field crop is harvested by the farm work
            // The model can retry a previously undamaged target.
            float3 p = em.GetComponentData<LocalTransform>(c.e).Position;
            l.Add((math.distance(me.xz, p.xz), c, p));
        }
        l.Sort((a, b) => a.d.CompareTo(b.d));
        for (int i = 0; i < l.Count; i++)
        {
            var x = l[i];
            string k = "break:" + x.c.e.Index;
            if (k == curKey) continue;
            string learned = AIDrops.Known((int)x.c.id) ? AIDrops.Text((int)x.c.id) : "아직 부숴 본 적 없음(씨앗이 나올 수도 있음)";
            res.Add(new AICandidate { kind = "break", key = k, entity = x.c.e, tile = AIBody.TileOf(x.p), targetLabel = x.c.id.ToString(), progress = true,
                desc = $"씨앗 얻으려 부수기 — 들에 난 다 자란 {x.c.id} ({x.p.x:F0},{x.p.z:F0}) {x.d:F1}칸. 부수면 {x.c.harvest} {x.c.n}개쯤; 나온 적 있는 것: {learned}. 까닭: 밭에 심을 씨앗이 가방·내 상자에 없음." });
        }
    }

    // ------------------------------------------------------------------ reports

    // One line for the action-selection input (farm goal only).
    public static string PromptLine(World server, Entity player, AIObservation o)
    {
        if (AIBrain.Goal.kind != GoalKind.Farm) return "";
        return $"밭: {SnapText(Take(server, player, o.pos))}. 기지 {AIBase.BaseText}. 규칙: {Rule}.";
    }

    // Whether a farm goal with no selector makes sense now (the upper LLM's answer check, the report's can_do). The where rule of an
    // answer is AIFarmPlotBook.OutsideFarmRoom, checked by AIPlanner.CheckGoal before any selector passes.
    public static string CanFarm(World server, Entity player) => CanFarm(Take(server, player, AIBody.Pos(server, player)));
    public static string CanFarm(Snap s)
    {
        // 기지 설계 review-b11 꼭 2: with the farm plan, the goal is taken only when GoalDone would not end it at once — the same count
        // (a plan tile for me to till with its seed or to plant, or something ripe or dry in view, or the field out of view and not seen
        // yet: AIFarmPlotBook.PlanEnds)
        if (s.plan != null) return !AIFarmPlotBook.PlanEnds(s, FieldSeen(s)) ? null : $"밭 계획에서 지금 내가 할 칸이 없음(일굴 칸·심을 칸 없음, 계획 {s.planNow.Farm.Total}칸 중 일군 칸 {s.plan.Tilled})(farm 참고){(AIFarmPlotBook.PlanWait(s) is string unfit ? " — " + unfit : "")}";
        if (s.ripe.Count > 0 || s.dry.Count > 0 || s.SeedsAvail) return null;
        if (AIFarmRoots.ToCut(s).Count > 0) return null;   // a big root over a plot in view: the goal cuts it
        if (s.plots > 0 && !FieldSeen(s)) return null;   // part of the field is out of view and not checked: its state is not known
        return "씨앗이 없고(가방·내 상자) 거둘 것·물 줄 것도 없음(farm 참고)";
    }

    // ------------------------------------------------------------------ /ai farm (test)

    public static void Command(World server, Entity player, string[] parts)
    {
        string a = parts.Length >= 3 ? parts[2].ToLowerInvariant() : "";
        float3 me = AIBody.Pos(server, player);
        if (a == "잊기" || a == "forget")
        {
            int n = AIFarmPlotBook.Clear(AIAgent.Cur.Name); S.growthLogged.Clear();
            AIPlayerSpikeMod.Reply($"밭 기억(공용) {n}칸을 지웠습니다");
            return;
        }
        var s = Take(server, player, me);
        var tr = new AITileReader(server);
        var lines = new List<string>();
        foreach (var t in s.field)
        {
            if (!AIVision.CanSee(me, t)) { lines.Add($"({t.x},{t.y}) 화면 밖"); continue; }
            bool wtr = IsWatered(tr, t);
            if (!s.crops.TryGetValue(t, out var c)) { lines.Add($"({t.x},{t.y}) 빈 칸{(wtr ? "(물 줌)" : "")}"); continue; }
            float left = SecondsLeft(c, wtr);
            lines.Add($"({t.x},{t.y}) {c.id} {(c.ripe ? "다 자람" : $"단계 {c.stage}/{c.stages} 단계시간 {c.stageTime:F0}s 타이머 {c.timer:F0}s {(wtr ? "물 줌" : "마름")}{(c.next != ObjectID.None ? $", 다음 {c.next} {c.later:F0}s" : "")}{(left >= 0 ? $" 다 자랄 때까지 약 {left:F0}s 남음" : "")}")}");
        }
        string txt = $"{AIAgent.Cur.Name} {SnapText(s)} · 기억한 물 칸 [{string.Join(" ", new List<int2>(S.water.Keys).ConvertAll(w => $"({w.x},{w.y})"))}] · {string.Join(" / ", lines)}";
        AIPlayerSpikeMod.Log("FARM: " + txt);
        AIPlayerSpikeMod.Reply(txt);
    }
}

// Farm work on a list of tiles, one kind per action (FarmSkill): hoe new plots, plant a seed, water, fill the can (one
// water tile), harvest ripe crops. For each tile: walk next to it when not within reach, hold the tool / seed in a
// hotbar slot, aim at the tile (ClientInput.wasAiming + mouseOrJoystickWorldPoint) and press the secondary use briefly
// (one game action per press: hoe cooldown 0.4 s, can 0.35 s), then watch the tile / bag for the result (up to 4
// presses). A held hoe would flatten the plot it just dug, so it is never held.
public partial class FarmSkill : AISkill, ILifeResult, IFarmGame, IFailureFacts
{
    private readonly string _act;
    private readonly List<int2> _tiles;
    private readonly ObjectID _item;
    private readonly AINavigator _nav = new AINavigator();
    // farmflow C1 (2026-11-15, farmrange-design-34.md 7절 C1): the order of Tick is Core AIFarmFlow (walk / re-aim per
    // tile by its AIFarmApproach, the press and its wait, the next tile); this class answers it through IFarmGame. The
    // old names below read the flow's state, so the lines that use them stay as they were.
    private readonly AIFarmFlow _flow;
    private int _i => _flow.Index;
    private int _presses => _flow.Presses;
    private int _slot => _flow.Slot;
    private float _tileAt => _flow.TileAt;
    private bool _navOn => _flow.NavOn;
    private bool _tileHit => _flow.TileHit;
    private readonly AIFarm.Selection _selection;
    private int _boundSlot = -1;
    private readonly List<int> _sourceSlots = new List<int>();
    private int _sourceIndex, _sourceUsed;
    private Dictionary<string, int> _mainBefore;
    public int ConfirmedWork => _done;
    public int RequestedWork => _selection?.Offered ?? _tiles.Count;
    public int ConfirmedReceived { get; private set; }
    public string ResultStage => _act == "harvest" ? "harvested_tiles_and_main_inventory" : "changed_tiles";
    private int _done, _attackSlot = -1;
    // farmfix B: a RootPlant target of a hoe harvest is hit instead (_tileHit, decided once per tile by the flow)
    private Entity _hitCrop = Entity.Null;   // farmfix A P1: the hit crop and its health at the press (a hit that only hurt it is a change)
    private int _hitHp = -1;
    private bool Attacking => _selection != null && _selection.Attack || _tileHit;
    private bool Seeding => _selection != null && _selection.Seeder;
    private Dictionary<ObjectID, int> _invBefore;
    private readonly TileFailures _fails;   // the tiles this run could not do, by cause (the summary, the failure report and the repeat key read it)
    private string _detail, _stopWhy = "";   // the summary's reason without its count head, and the run's stop words (Summary)

    public FarmSkill(string act, List<int2> tiles, ObjectID item)
    {
        _act = act; _tiles = tiles == null ? new List<int2>() : new List<int2>(tiles); _item = item;
        _flow = new AIFarmFlow(_tiles.Count);
        _fails = new TileFailures(act == "hoe" ? "일굴 칸" : act == "plant" ? "심을 칸" : act == "water" ? "물 줄 칸" : act == "fill" ? "물 뜰 칸" : act == "harvest" ? "거둘 칸" : "밭 칸");
        ActWire();   // the interaction record: the failed tiles' ground and their act facts (AIFarm.Acts.cs)
        Name = act == "hoe" ? "밭 일구기" : act == "plant" ? "씨앗 심기" : act == "water" ? "물 주기" : act == "fill" ? "물 채우기" : act == "harvest" ? "거두기" : "밭 일";
        Key = _tiles.Count > 0 ? $"farm:{act}:{_tiles[0].x},{_tiles[0].y}" : $"farm:{act}";
    }

    public FarmSkill(AIFarm.Selection selection) : this(selection?.Mode ?? "", selection?.Tiles, selection == null ? ObjectID.None : selection.Item.objectID)
    {
        _selection = selection; _boundSlot = selection?.SourceSlot ?? -1; Key = selection?.Key ?? Key;
        if (selection != null) _sourceSlots.AddRange(selection.SourceSlots);
    }
    private static Dictionary<string, int> MainCounts(World w, Entity p)
    {
        var counts = new Dictionary<string, int>();
        for (int i = AIInventory.MainStart(w, p); i < AIInventory.MainEnd(w, p); i++)
            if (AIInventory.Read(w, p, i, out var item) && item.objectID != ObjectID.None)
            { string key = item.objectID + "#v" + item.variation; counts.TryGetValue(key, out int n); counts[key] = n + AIInventory.Quantity(item); }
        return counts;
    }
    private void Received(World w, Entity p)
    {
        if (_act != "harvest" || _mainBefore == null) return;
        int n = 0;
        foreach (var pair in MainCounts(w, p))
        {
            bool produce = _selection == null;
            if (_selection != null) foreach (var tile in _selection.Before) if (tile.HarvestId != ObjectID.None && pair.Key.StartsWith(tile.HarvestId + "#v", StringComparison.Ordinal)) { produce = true; break; }
            if (!produce) continue;
            _mainBefore.TryGetValue(pair.Key, out int before); n += math.max(0, pair.Value - before);
        }
        ConfirmedReceived = n;
    }
    public override bool Start(World server, Entity player, float now)
    {
        if (_tiles.Count == 0) { Status = SkillStatus.Failed; Reason = "대상 칸이 없음"; return false; }
        if (_act == "harvest") foreach (var tile in _tiles)
        {
            string limit = AIGathering.HarvestLimit(server, player, tile, "FarmSkill.Start harvest");
            if (limit != null) { ObserveOnce("explicit-max", limit); Status = SkillStatus.Failed; Reason = limit; return false; }
        }
        if (_selection != null)
        {
            string stale = AIFarm.SelectionStale(server, player, _selection);
            if (stale != null) { Status = SkillStatus.Failed; Reason = stale; return false; }
        }
        _mainBefore = MainCounts(server, player);
        string with;
        if (Attacking)
        {
            // 검수 1 F2: a crop is an object — hit with the attack weapon, but never a beam weapon (its ray passes over it)
            _attackSlot = AIBody.ObjectHitSlot(server, player, out with, out string swap, out string beamFact);
            if (!string.IsNullOrEmpty(swap)) Facts.Add(swap);
            if (beamFact != "") Facts.Add(beamFact);
            if (_attackSlot < 0) { Status = SkillStatus.Failed; Reason = AIBody.CanHitObject(server, player, out _, out string noHold) ? "손에 들 빈 칸이나 무기가 없음" : noHold; return false; }
        }
        else
        {
            ObjectID hold = HeldItem(server, player);
            if (hold == ObjectID.None) { Status = SkillStatus.Failed; Reason = _act == "plant" && !Seeding ? $"가방에 {_item}이(가) 없음" : _act == "hoe" || _act == "harvest" ? "괭이가 없음" : Seeding ? "씨앗 뿌리개가 없음" : "물뿌리개가 없음"; return false; }
            with = hold.ToString();
        }
        _invBefore = AIBody.InventoryCounts(server, player);
        Facts.Add($"{_act} tiles [{string.Join(" ", _tiles.ConvertAll(t => $"({t.x},{t.y})"))}] with {with}{(Attacking ? " (hit to harvest)" : Seeding ? " (seeder)" : "")}");
        _flow.Start(now);
        AIFarm.BumpFarmAttempt();
        return true;
    }

    private ObjectID HeldItem(World server, Entity player)
    {
        if (_selection != null)
        {
            if (_act == "plant" && _sourceSlots.Count > 0 && !_selection.Seeder)
            {
                while (_sourceIndex < _sourceSlots.Count)
                {
                    var before = _selection.SourceItems[_sourceIndex];
                    _boundSlot = _sourceSlots[_sourceIndex];
                    if (!AIInventory.Read(server, player, _boundSlot, out var seed)) return ObjectID.None;
                    int remaining = before.amount - _sourceUsed;
                    if (remaining == 0)
                    {
                        if (seed.objectID != ObjectID.None && (!AIInventory.Identity(seed, before) || seed.amount != 0)) return ObjectID.None;
                        _sourceIndex++; _sourceUsed = 0; continue;
                    }
                    return AIInventory.Identity(seed, before) && seed.amount == remaining ? seed.objectID : ObjectID.None;
                }
                return ObjectID.None;
            }
            if (!AIInventory.Read(server, player, _boundSlot, out var item) || !AIInventory.Identity(item, _selection.Item)) return ObjectID.None;
            if (_act == "plant") return item.amount > 0 ? item.objectID : ObjectID.None;
            return !PlayerController.ItemIsBroken(item.objectData) ? item.objectID : ObjectID.None;
        }
        if (_act == "plant") { AIBody.InventoryCounts(server, player).TryGetValue(_item, out int c); return c > 0 ? _item : ObjectID.None; }
        if (_act == "hoe" || _act == "harvest") return AIFarm.Hoe(server, player);
        return AIFarm.WaterCan(server, player, out var id, out _, out _, out _) ? id : ObjectID.None;
    }

    // The target needs nothing (already dug / planted / watered / harvested / can full).
    private bool Satisfied(World server, Entity player, int2 t)
    {
        var tr = new AITileReader(server);
        switch (_act)
        {
            case "hoe": return AIFarm.IsDug(tr, t);
            case "plant": return AIFarm.CropsInView(server, AIBody.Pos(server, player)).ContainsKey(t);
            case "water": return AIFarm.IsWatered(tr, t);
            case "fill":
                if (_selection != null) return AIInventory.Read(server, player, _boundSlot, out var selected) && AIInventory.Identity(selected, _selection.Item) && selected.amount > _selection.Item.amount;
                return AIFarm.WaterCan(server, player, out _, out int w, out int mx, out _) && mx > 0 && w >= mx;
            case "harvest":
                var cr = AIFarm.CropsInView(server, AIBody.Pos(server, player));
                return !cr.TryGetValue(t, out var c) || !c.ripe;
        }
        return true;
    }

    // Result of the last press on this target (for the summary and memory).
    // Review L5: a seeder plants the first seed of the player's buffer, and moving the tool into the hand can change that
    // order. A crop of another kind on a target is not this choice's work: it is told, not counted.
    private bool WrongSeed(World server, Entity player, int2 t)
    {
        if (!Seeding || _selection.SeedItems.Count == 0) return false;
        var want = AIFarm.SeedHarvest(server, _selection.SeedItems[0]); if (want == ObjectID.None) return false;
        if (!AIFarm.CropsInView(server, AIBody.Pos(server, player)).TryGetValue(t, out var crop) || crop.harvest == ObjectID.None || crop.harvest == want) return false;
        ObserveOnce("seeder-other-seed:" + t, $"({t.x},{t.y})에 고른 종자({_selection.SeedItems[0].objectID})가 아닌 다른 작물({crop.id})이 심김 — 씨앗 뿌리개는 가방 앞쪽 첫 종자를 씀; 이 칸은 작업으로 세지 않음");
        return true;
    }
    private void Note(World server, Entity player, int2 t)
    {
        if (_act == "plant" && WrongSeed(server, player, t)) return;
        if (_act == "hoe") AIFarm.NotePlot(t);
        if (!_counted.Add(t)) return;   // farmhoe 3 M1 / farmrange 2: a tile counts once (a press's side change was counted at its press)
        if (_act == "harvest") AIFarm.NoteHarvest(1);
        if (_act == "plant" && _selection != null && !_selection.Seeder) _sourceUsed++;
        _done++;
        ActOk(t);   // the interaction record: an ok tile of the goal run
    }

    // farmflow C1: the order is AIFarmFlow.Step; the reads and effects it asks for are below (IFarmGame), each the old
    // Tick's statements for that step, word for word, with the old Tick's locals (server, player, now, t, me, hit)
    public override BodyInput Tick(World server, Entity player, float now)
    {
        float3 me = AIBody.Pos(server, player);
        Received(server, player);
        _w = server; _p = player; _now = now; _me = me;
        return Act(server, player, _flow.Step(this, now));
    }
    private World _w;
    private Entity _p;
    private float _now;
    private float3 _me;   // the body's position this tick (read again after a walk: IFarmGame.Off)
    private int2 T => _tiles[_i];

    // the flow's act as the body's input; a finish words its reason as the old Tick did (farmflow C2, review T1·S1: the
    // conversion is Core AIFarmFlow.Out, tested in core-tests FF23; here only the copy into BodyInput and the Summary,
    // which read game types / the world). An act Out does not know ends the run as failed, logged.
    private BodyInput Act(World server, Entity player, FarmAct a)
    {
        if (_flow.PressAt >= 0f) _lastPressAt = _flow.PressAt;   // farmflow C4: the last use press (a turn waits out its cooldown)
        var o = AIFarmFlow.Out(a, _slot, _me.xz, _i < _tiles.Count ? T : default, Attacking, _selection != null ? _selection.Requested : 0, _badStop);
        if (!o.Finish)
            return new BodyInput { move = o.Input.move, face = o.Input.face, primary = o.Input.primary, secondary = o.Input.secondary, slot = o.Input.slot, aim = o.Input.aim, hasPoint = o.Input.hasPoint, point = o.Input.point,
                rotatePress = o.Input.rotatePress, rotateTool = o.Input.rotateTool };   // farmflow C3: the size stage's rotate (none yet: Size is Ready)
        if (o.Unknown) AIPlayerSpikeMod.Log($"SKILL {Name}: farm flow gave {a} — run failed ({o.Why})");
        return Finish(o.Done ? SkillStatus.Done : SkillStatus.Failed, o.Summarize ? Summary(server, player, o.Why) : o.Why);
    }

    bool IFarmGame.Attacking => Attacking;
    bool IFarmGame.HasSelection => _selection != null;
    int IFarmGame.Requested => _selection != null ? _selection.Requested : 0;
    int IFarmGame.Done => _done;
    string IFarmGame.BadStop => _badStop;
    bool IFarmGame.Satisfied() => Satisfied(_w, _p, T);
    string IFarmGame.HarvestLimit()
    {
        if (_act != "harvest") return null;
        World server = _w; Entity player = _p; int2 t = T;
        string limit = AIGathering.HarvestLimit(server, player, t, "FarmSkill.Tick harvest 입력 전");
        if (limit != null) ObserveOnce("explicit-max", limit);
        return limit;
    }
    void IFarmGame.SettledDone()
    {
        World server = _w; Entity player = _p; float now = _now; int2 t = T;
        SettleRange(server, player, now, true);
        SettleHit(server, player, t);
        Note(server, player, t);
        AIPlayerSpikeMod.Log($"SKILL {Name}: ({t.x},{t.y}) done after {_presses} press(es), {now - _tileAt:F1}s");
    }
    bool IFarmGame.SettleWait()
    {
        World server = _w; Entity player = _p; float now = _now; int2 t = T;
        bool changed = SettleRange(server, player, now, false) | HitChanged(server, player, t);
        SettleHit(server, player, t);
        return changed;
    }
    void IFarmGame.GaveUp()
    {
        int2 t = T;
        string why = $"{_presses}번 눌러도 변화 없음(연달아 {AIFarmApproach.NoChangeCap}번)";
        AIPlayerSpikeMod.Log($"SKILL {Name}: ({t.x},{t.y}) given up after {_presses} press(es): {AIFarmApproach.NoChangeCap} in a row changed nothing{(Attacking ? " (hit)" : "")}");
        _fails.Add(t.x, t.y, "눌러도 칸 상태가 바뀌지 않음", $"{_presses}번 누름(연달아 {AIFarmApproach.NoChangeCap}번 변화 없음)");
        AIFarm.NoteFarmFail(_act, t, WayReason.FarmNoChange, why, "눌러도 칸 상태가 바뀌지 않음");
        ObserveOnce("farm-no-change:" + t, $"({t.x},{t.y}) {_presses}번 눌렀으나 상태 변화 확인 안 됨 — 연달아 {AIFarmApproach.NoChangeCap}번이라 그 칸을 {AIFarm.FarmFailSeconds(_act, t):F0}초 빼고 다음 칸으로");
    }
    // a seeder press plants its whole area: a target planted by an earlier press of this run is this run's work,
    // not a changed tile
    bool IFarmGame.SeederPlanted() { World server = _w; Entity player = _p; int2 t = T; return Seeding && _i < _selection.Before.Count && !_selection.Before[_i].HasCrop && Satisfied(server, player, t); }
    void IFarmGame.CountSeeded()
    {
        World server = _w; Entity player = _p; int2 t = T;
        { if (!WrongSeed(server, player, t) && _counted.Add(t)) { _done++; ActOk(t); } AIPlayerSpikeMod.Log($"SKILL {Name}: ({t.x},{t.y}) planted by the seeder's area"); }
    }
    // farmhoe (2026-11-14) / farmrange 2: a press works on its whole area; a chosen tile a press of this run changed
    // (dug, watered, harvested, planted) is this run's work (Core/AIFarmHoeRule.Judge), the same as the seeder's area above
    string IFarmGame.TileStale(out bool byThisRun) { World server = _w; Entity player = _p; var r = AIFarm.TileStale(server, player, _selection, _i, _run, out byThisRun); _staleUnseen = r == AIFarm.StaleUnseenWhy; return r; }
    private bool _staleUnseen;
    bool IFarmGame.StaleUnseen => _staleUnseen;
    void IFarmGame.SkipStale(string why, bool doneByOther) { int2 t = T; AIPlayerSpikeMod.Log(doneByOther ? $"SKILL {Name}: ({t.x},{t.y}) {AIFarmFlow.OtherDid} — skipped" : $"SKILL {Name}: ({t.x},{t.y}) changed without harm ({why}) — skipped"); }
    bool IFarmGame.ByRunSet() { int2 t = T; return _act == "hoe" && _run.Dug.Contains(t) || _act == "water" && _run.Watered.Contains(t) || _act == "harvest" && _run.Harvested.Contains(t); }
    void IFarmGame.DoneByArea() { World server = _w; Entity player = _p; int2 t = T; Note(server, player, t); AIPlayerSpikeMod.Log($"SKILL {Name}: ({t.x},{t.y}) done by the tool's area (an earlier press of this run)"); }
    void IFarmGame.NeedsNothing() { int2 t = T; AIPlayerSpikeMod.Log($"SKILL {Name}: ({t.x},{t.y}) needs nothing (already)"); }
    // farmfix B (base14e2 live run L8): a RootPlant is no hoe target (PlacementHandlerDigging 151: the hoe takes the dug
    // ground under it, so a press there dug up the unripe plants beside it, the next flattened the field); a hoe
    // harvest hits it instead (Core AIFarmRange.ByHit; its health, PlayerController.OnHarvest), decided once per tile
    FarmTileMode IFarmGame.TileMode()
    {
        World server = _w; Entity player = _p; int2 t = T;
        if (_act == "harvest" && _selection != null && !_selection.Attack)
        {
            var cell = AIFarm.ReadRange(server, player, t, 1, false);
            if (cell.Length == 1 && AIFarmRange.ByHit(cell[0]))
            {
                // farmfix R3 (review): the hand is found per RootPlant tile (the hoe may since sit in the slot an earlier
                // one emptied) and never by moving the hoe's hotbar slot into the bag (keep)
                _attackSlot = AIBody.ObjectHitSlot(server, player, out string with, out string hitSwap, out string beamFact, _boundSlot >= 0 && _boundSlot < 10 ? _boundSlot : -1);
                if (!string.IsNullOrEmpty(hitSwap)) Facts.Add(hitSwap);
                if (beamFact != "") Facts.Add(beamFact);
                if (_attackSlot >= 0 && _attackSlot == _boundSlot) _attackSlot = -1;   // the hoe's own slot is no hand to hit with
                if (_attackSlot < 0)
                {
                    string why = "RootPlant은 괭이로 못 거두는데(게임 규칙) 쳐서 거둘 손 칸이 없음";
                    _fails.Add(t.x, t.y, why); AIFarm.NoteFarmFail(_act, t, WayReason.FarmHold, why);
                    return FarmTileMode.Skip;
                }
                Facts.Add($"({t.x},{t.y}) {(ObjectID)cell[0].CropId}: 괭이 대상이 아님(게임 규칙) — 손 칸 {_attackSlot}{(with != "" ? " " + with : "")}(으)로 쳐서 거둠");
                AIPlayerSpikeMod.Log($"SKILL {Name}: ({t.x},{t.y}) {(ObjectID)cell[0].CropId} is no hoe target: hit to harvest with slot {_attackSlot}");
                return FarmTileMode.Hit;
            }
        }
        return FarmTileMode.Tool;
    }
    float2 IFarmGame.Off(bool reread)
    {
        World server = _w; Entity player = _p; int2 t = T;
        if (reread) _me = AIBody.Pos(server, player);
        return math.abs((float2)t - _me.xz);
    }
    bool IFarmGame.StartWalk()
    {
        World server = _w; Entity player = _p; float now = _now; int2 t = T; float3 me = _me; bool hit = Attacking;
        if (!AIFarm.StandFor(server, player, new AITileReader(server), me, t, out int2 stand, hit)) return false;
        _nav.Start(server, player, stand, hit ? AIFarmApproach.HitTolerance : 0.45f, now);
        return true;
    }
    FarmNav IFarmGame.WalkTick(out float2 move)
    {
        World server = _w; Entity player = _p; float now = _now;
        var st = _nav.Tick(server, player, now, out move);
        return st == NavStatus.Failed ? FarmNav.Failed : st == NavStatus.Moving ? FarmNav.Moving : FarmNav.Arrived;
    }
    void IFarmGame.StopWalk() { World server = _w; _nav.Dispose(server); }
    void IFarmGame.WalkFail(FarmWalkFail kind)
    {
        int2 t = T; bool hit = Attacking;
        if (kind == FarmWalkFail.NoStand) WalkFail(t, $"옆에 설 칸 없음{(hit ? "(칠 때는 상하좌우 옆 칸만)" : "")}", noStand8: !hit);
        else if (kind == FarmWalkFail.NavFailed && _nav.NoWay != null)
        {
            var nw = _nav.NoWay; bool facts = !nw.Failed && !nw.MapConnects;
            WalkFail(t, "가지 못함: 길 없음", nw.ShortText(), facts ? (nw.Reached > 1 ? nw.Closest : nw.Start) : ((int, int)?)null, facts ? nw.BlockTiles : null, "가지 못함: 길 없음[" + nw.KeyKind + "]", facts ? nw.KindWords : "");
        }
        else if (kind == FarmWalkFail.NavFailed) WalkFail(t, "가지 못함", _nav.FailReason);
        else WalkFail(t, $"옆에 닿지 못함{(hit ? " (휘두름이 닿는 자리 아님)" : "")}");
    }
    // tool / seed in a hotbar slot (re-checked per tile: a swap may have moved it)
    int IFarmGame.Hand(out FarmAct fail)
    {
        World server = _w; Entity player = _p;
        fail = default;
        string swap = "";
        int slot;
        if (Attacking) slot = _attackSlot;
        else
        {
            ObjectID hold = HeldItem(server, player);
            if (hold == ObjectID.None) { fail = FarmAct.Finish(_done > 0 ? FarmEnd.Done : FarmEnd.Failed, FarmStop.Hand, _act == "plant" && !Seeding ? "씨앗이 떨어짐" : "도구가 없어짐"); return -1; }
            slot = _selection == null ? AICraft.HotbarSlotFor(server, player, hold, out swap) : SelectedHotbar(server, player, out swap);
            if (slot < 0) { fail = FarmAct.Finish(FarmEnd.Failed, FarmStop.Hand, $"{hold}을(를) 손 칸에 놓을 수 없음", false); return -1; }
        }
        if (!string.IsNullOrEmpty(swap)) AIPlayerSpikeMod.Log($"SKILL {Name}: {swap}");
        if (slot < 0) { fail = FarmAct.Finish(FarmEnd.Failed, FarmStop.Hand, "손에 들 칸이 없음", false); return -1; }
        return slot;
    }
    bool IFarmGame.HoldBack()
    {
        World server = _w; Entity player = _p; float now = _now; int2 t = T;
        if (RangeAct) BeginRange(server, player, t, now);
        // farmfix B: a hoe press whose predicted action would harm its area (DIG_UP over unripe plants or floor, FLATTEN;
        // Core AIFarmRange.HoeHarm) is not pressed: the tile is skipped and left out of the options for a while (there is
        // no size change yet; the hoe's harvest and hoeing stay as they are)
        string harm = HoeHold(out string harmAt);
        if (harm != null)
        {
            AIPlayerSpikeMod.Log($"FARM HOLD: {_act} at ({t.x},{t.y}) [{_i + 1}/{_tiles.Count}] R ({_rangeStart.x},{_rangeStart.y}) k{_rangeK} predicted {_rangePredict}: would harm {harm} [{harmAt}] — not pressed, tile skipped");
            _rangeBefore = null;
            string why = $"괭이 {_rangeK}x{_rangeK} 범위 누름이 {harm}({harmAt}) — 누르지 않고 건너뜀";
            _fails.Add(t.x, t.y, $"괭이 {_rangeK}x{_rangeK} 범위 누름이 {harm}(누르지 않고 건너뜀)", "해칠 칸 " + harmAt);
            AIFarm.NoteFarmFail(_act, t, WayReason.FarmHold, why);
            return true;
        }
        return false;
    }
    void IFarmGame.Pressed() { World server = _w; Entity player = _p; int2 t = T; NoteHit(server, player, t); }
    void IFarmGame.NewTile()
    {
        _hitCrop = Entity.Null; _hitHp = -1; _hitAround = null;   // farmfix A·B: per tile
        // farmflow C4: a turn asked for the last tile and not sent yet is dropped (else it turns the tool later); the plan is per tile
        if (_sizer != null && _sizer.Turning) AIFarmTurn.Drop("다음 칸으로 감", _now);
        _sizer?.NewTile();
    }
    // farmflow C4 (2026-11-15, farmrange-design-34.md 2.6 / 3.5 / 7절 C4): the size of each press — Core AIFarmSizer plans
    // the largest size whose area the judge takes (AIFarmRange.Judge on the area's cells with the extras), turns the tool
    // to it (AIToolSize.Turner on the body's rotate reads, AIFarmTurn) and checks the area right before the press
    // (Recheck). A tool whose size does not turn (1x1) is pressed as before (Ready, Press; the hold-back stays).
    private AIFarmSizer _sizer;
    private AIFarmSizer Sizer => _sizer ?? (_sizer = new AIFarmSizer(AIFarmRange.PurposeOf(_act, Seeding)));
    private float _lastPressAt = -1f;
    private AIFarmRange.Cell[] _preRead;   // the recheck's read of the area, used by the press's BeginRange of the same frame
    private float _preReadAt = -1f;
    private int2 _preS; private int _preK;
    private bool PressRemovable => _act == "water" || _act == "fill";
    // the area with the extras for the plan and the recheck; a failed read is null (the judge refuses it: not read)
    private AIFarmRange.Cell[] PressRead(World server, Entity player, int2 s, int k)
    {
        try { return AIFarm.ReadRange(server, player, s, k, PressRemovable, true); }
        catch (Exception e) { if (!_rangeErr) { _rangeErr = true; AIPlayerSpikeMod.LogError($"SKILL {Name}: range read for the size failed (logged once per run)", e); } return null; }
    }
    // the held tool's size and the game's start (ReadToolRange of the hand's slot)
    private AIFarmSizer.Tool PressTool(World server, Entity player, out ObjectID id, out AIFarm.ToolRange r)
    {
        id = ObjectID.None; r = default;
        if (_slot >= 0 && AIInventory.Read(server, player, _slot, out var held) && held.objectID != ObjectID.None) { id = held.objectID; r = AIFarm.ReadToolRange(server, player, held); }
        return new AIFarmSizer.Tool { Read = r.Read, Max = r.Max, Resizable = r.Resizable, Var = r.Var, K = r.K };
    }
    // the judge's context: the request's tiles left (hoe, seeder), the water, the selection's area and the field (hoe)
    private AIFarmRange.JudgeCtx PressCtx(World server, Entity player, int2 t, int max)
    {
        bool limit = _selection != null && _selection.Requested > 0 && (_act == "hoe" || Seeding);
        bool water = PressRemovable && AIFarm.WaterCan(server, player, out _, out int wl, out _, out _) && wl > 0;
        var sel = _selection;
        IFarmField field = null;
        if (_act == "hoe") { AIFarmSizer.Box(t, max, out var s0, out int side); field = AIFarm.FieldRule(server, player, s0 - 1, side + 2); }
        // farmdefect 2: the area holds the water's size too (a can of size 2+ waters every dry dug tile of its square)
        return new AIFarmRange.JudgeCtx { Left = limit ? math.max(0, _selection.Requested - _done) : -1, HasWater = water, InArea = _act == "hoe" || _act == "water" ? (Func<int2, bool>)(n => AIFarm.InSelectionArea(sel, n)) : null, Field = field };
    }
    FarmSize IFarmGame.Size(float now, out int rotateId, out int tool)
    {
        rotateId = 0; tool = 0;
        if (!RangeAct) return FarmSize.Ready;   // a hit, planting by hand: no area
        World server = _w; Entity player = _p; int2 t = T;
        var ht = PressTool(server, player, out var id, out _);
        var sz = Sizer;
        if (!sz.Active(ht)) return FarmSize.Ready;
        // review M-1: the plan's reads (the area with the extras, the field's doors and objects) in the HITCH section farm.size
        var st = sz.Size(t, ht, (s, k) => { using (AIFrameProf.S("farm.size")) return PressRead(server, player, s, k); }, () => { using (AIFrameProf.S("farm.size")) return PressCtx(server, player, t, ht.Max); }, () => AIFarmTurn.Obs(server, sz.Asked, now, _lastPressAt));
        if (!string.IsNullOrEmpty(st.Log)) AIPlayerSpikeMod.Log(st.Log);
        if (st.Drop) AIFarmTurn.Drop("크기가 이미 맞음", now);
        if (st.Size == FarmSize.Turn) { rotateId = st.RotateId; tool = (int)id; }
        if (st.Size == FarmSize.Skip)
        {
            AIPlayerSpikeMod.Log($"FARM HOLD: {_act} at ({t.x},{t.y}) [{_i + 1}/{_tiles.Count}] {id} max {ht.Max} k {ht.K}: {(st.NoPlan ? $"size plan none ({st.Why})" : st.Why)} — not pressed, tile skipped");
            string why = st.NoPlan ? $"{id} 크기 1~{ht.Max} 모두 막힘({st.Why}) — 누르지 않고 건너뜀" : st.Why;
            if (st.NoPlan) _fails.Add(t.x, t.y, $"{id} 크기 1~{ht.Max} 모두 막힘(누르지 않고 건너뜀)", st.Why); else _fails.Add(t.x, t.y, why);
            AIFarm.NoteFarmFail(_act, t, WayReason.FarmSize, why);
        }
        return st.Size;
    }
    FarmCheck IFarmGame.Recheck(float now)
    {
        _preRead = null;
        if (!RangeAct || _sizer == null || !_sizer.HasPlan) return FarmCheck.Press;
        World server = _w; Entity player = _p; int2 t = T;
        var ht = PressTool(server, player, out _, out var r);
        var plan = _sizer.Current;
        AIFarmRange.Cell[] cells = null;
        // review M-1: the recheck's reads in the HITCH section farm.recheck (only once the size and the game's start are right)
        Func<AIFarmRange.Cell[]> read = () => { using (AIFrameProf.S("farm.recheck")) return cells = PressRead(server, player, plan.S, plan.K); };
        var c = _sizer.Recheck(now, ht, read, () => { using (AIFrameProf.S("farm.recheck")) return PressCtx(server, player, t, ht.Max); }, r.GameStartRead, r.GameStart, r.GameCanPlace, out string why);
        if (c == FarmCheck.Press) { _preRead = cells; _preReadAt = now; _preS = plan.S; _preK = plan.K; return c; }
        if (c == FarmCheck.Wait) return c;
        AIPlayerSpikeMod.Log($"FARM PRESS #{_presses + 1} {_act} at ({t.x},{t.y}) [{_i + 1}/{_tiles.Count}] R ({plan.S.x},{plan.S.y}) k{plan.K} hold (recheck: {why}) — not pressed{(c == FarmCheck.Skip ? $", tile skipped after {AIFarmSizer.HoldMax} holds" : ", size planned again")}");
        if (c == FarmCheck.Skip)
        {
            string w = $"누르기 직전 확인에서 {AIFarmSizer.HoldMax}번 멈춤(마지막: {why}) — 건너뜀";
            _fails.Add(t.x, t.y, $"누르기 직전 확인에서 {AIFarmSizer.HoldMax}번 멈춰 건너뜀", "마지막: " + why);
            AIFarm.NoteFarmFail(_act, t, WayReason.FarmSize, w);
        }
        return c;
    }

    // farmfix B: the harm a hoe press over the range just read would do (only with the exact range: the old 3x3 window is
    // not the press's area); harmAt = its tiles
    private string HoeHold(out string harmAt)
    {
        harmAt = "";
        if (_act != "hoe" && _act != "harvest" || Attacking) return null;
        if (_rangeBefore == null || !_rangeExact)
        {
            // farmfix R8 (review): not fixed — said once per run when the press goes without the check
            if (!_holdUnchecked) { _holdUnchecked = true; AIPlayerSpikeMod.Log($"FARM HOLD: {_act} check skipped ({(_rangeBefore == null ? "range read failed" : "tool range not read, old 3x3 window")}) — pressed as before (logged once per run)"); }
            return null;
        }
        var at = new List<int>();
        string harm = AIFarmRange.HoeHarm(_rangeBefore, at);
        if (harm == null) return null;
        var tiles = AIFarmRange.Tiles(_rangeStart, _rangeK);
        harmAt = string.Join(" ", at.ConvertAll(i => i < tiles.Count ? $"({tiles[i].x},{tiles[i].y})" : "?"));
        return harm;
    }
    private bool _holdUnchecked;
    // farmfix R4 (review): a tile the walk could not stand by is left out for a while too (the same tile was chosen again)
    // key: what makes two tiles the same cause (TileFailures); kinds: what was met, shown with the cause (also in the held tiles' words)
    private void WalkFail(int2 t, string cause, string detail = "", (int x, int y)? reached = null, IEnumerable<(int x, int y)> blocking = null, string key = null, string kinds = "", bool noStand8 = false)
    {
        _fails.Add(t.x, t.y, cause, detail, reached, blocking, key, kinds);
        string shown = string.IsNullOrEmpty(kinds) ? cause : $"{cause}(막는 것: {kinds})";
        AIFarm.NoteFarmFail(_act, t, noStand8 ? WayReason.NoStand : WayReason.FarmHold, detail == "" ? shown : shown + ": " + detail, shown);
    }
    // farmfix A P1: a hit's change — the crop gone or replaced, or its health lower than at the press.
    // farmfix R2 (review): the 3x3 around the hit crop read at the press too (SettleHit compares it)
    private void NoteHit(World server, Entity player, int2 t)
    {
        _hitCrop = Entity.Null; _hitHp = -1; _hitAround = null;
        if (!Attacking) return;
        try { _hitAround = AIFarm.ReadRange(server, player, t - 1, 3, false); } catch { _hitAround = null; }
        if (!AIFarm.CropsInView(server, AIBody.Pos(server, player)).TryGetValue(t, out var c)) return;
        _hitCrop = c.e; _hitHp = Hp(server, c.e);
    }
    private AIFarmRange.Cell[] _hitAround;
    // farmfix R2 (review: a hit that took another crop left no warning): an unripe plant around the hit crop gone after the
    // swing stops the run with a warning and leaves the tile out, as a harmful tool press does
    private void SettleHit(World server, Entity player, int2 t)
    {
        if (_hitAround == null) return;
        var before = _hitAround; _hitAround = null;
        AIFarmRange.Cell[] after;
        try { after = AIFarm.ReadRange(server, player, t - 1, 3, false); } catch { return; }
        var r = AIFarmRange.Diff(before, after);
        var tiles = AIFarmRange.Tiles(t - 1, 3);
        if (AIFarmRange.HitHarm(r, tiles, t).Count == 0) return;   // farmflow C2 (N3): the target's own crop gone is its harvest
        _badStop = "쳐서 거두기가 이웃을 상하게 함(덜 자란 작물 사라짐) — 멈춤";
        Facts.Add($"쳐서 거두기 ({t.x},{t.y}) 둘레 3x3: {AIFarmRange.Text(r, tiles)}");
        AIPlayerSpikeMod.Log($"FARM WARNING: hit #{_presses} at ({t.x},{t.y}) (hit harvest): {AIFarmRange.Text(r, tiles)} — run stopped");
        AIFarm.NoteFarmFail(_act, t, WayReason.FarmHarm, "쳐서 거두기가 덜 자란 작물 사라짐 — 멈춘 칸");
    }
    private bool HitChanged(World server, Entity player, int2 t)
    {
        if (!Attacking || _hitCrop == Entity.Null) return false;
        if (!AIFarm.CropsInView(server, AIBody.Pos(server, player)).TryGetValue(t, out var c) || c.e != _hitCrop) return true;
        return _hitHp >= 0 && Hp(server, c.e) < _hitHp;
    }
    private static int Hp(World w, Entity e) => w.EntityManager.HasComponent<HealthCD>(e) ? w.EntityManager.GetComponentData<HealthCD>(e).health : -1;

    // farmrange 1-2 (2026-11-14, farmrange-design.md 1-2단계; replaces farmhoe's 3x3 window): a press of a farm tool works
    // on its whole area R (k x k from the formula's start for the aimed tile, Core AIFarmRange.Start; farmrange 5 H1). At
    // the press: the held tool's size (AIFarm.ReadToolRange: prefab max, resizable, the player's size buffer), the game's
    // start (PlacementCD.bestPositionToPlaceAt, last tick's: compared only, DIFFERS), R read cell by cell, the action predicted
    // (logged only: stage 1 does not hold a press back). At the press's result (the target done, or the wait over before
    // the next press): R read again, Core AIFarmRange.Diff. When the press did its work (dug or harvested for the hoe,
    // watered for a can, planted for a seeder; the game does the whole area in one call) every change of that kind in R is
    // this run's: kept for the per-tile check (_run), dug tiles noted as plots, harvests noted (any owner: user 2026-11-14,
    // the hoe's harvest counts), and counted as work once (_counted) when the change is the run's act and inside the
    // selection's area (N1). A harm in R (a floor tile dug up, dug ground flattened, an unripe plant gone, something
    // removed by water) stops the run with a warning. When the range is not read, the old window stands: the 3x3 around
    // the target, taken only when the target itself changed. One line per press, at most PressLogs per run.
    private bool RangeAct => !Attacking && (_act == "hoe" || _act == "harvest" || _act == "water" || _act == "fill" || _act == "plant" && Seeding);
    private AIFarmRange.Cell[] _rangeBefore;
    private int2 _rangeStart, _rangeTarget;
    private int _rangeK;
    private bool _rangeExact, _rangeRemovable;
    private float _rangeAt;
    private string _rangeNote = "", _rangePredict = "";
    private string _badStop;
    private int _pressLogs;
    private const int PressLogs = 24;
    private readonly AIFarm.RunSets _run = new AIFarm.RunSets();
    private readonly HashSet<int2> _counted = new HashSet<int2>();
    private void BeginRange(World server, Entity player, int2 t, float now)
    {
        _rangeBefore = null;
        try
        {
            AIFarm.ToolRange r = default;
            if (_slot >= 0 && AIInventory.Read(server, player, _slot, out var held) && held.objectID != ObjectID.None) r = AIFarm.ReadToolRange(server, player, held);
            int2 formula = r.Read && r.K >= 1 ? AIFarmRange.Start((float2)t, r.K) : t;
            if (r.Read && r.K >= 1)
            {
                // review H1: R is the formula's start for this press's aim (the tile); the game's PlacementCD is last
                // tick's and is only compared (DIFFERS) — if the formula proves wrong in play, decide again
                _rangeK = r.K; _rangeExact = true;
                _rangeStart = formula;
                _rangeNote = $"{r} | start formula ({formula.x},{formula.y}) game {(r.GameStartRead ? $"({r.GameStart.x},{r.GameStart.y}) can {(r.GameCanPlace ? 1 : 0)}" : "?")}{(r.GameStartRead && !r.GameStart.Equals(formula) ? " DIFFERS" : "")}"
                    + (AIFarmRange.Inside(_rangeStart, _rangeK, t) ? "" : " TARGET OUTSIDE");
            }
            else
            {
                _rangeK = 3; _rangeExact = false; _rangeStart = t - 1;   // the old window
                _rangeNote = $"{r} | old 3x3 window";
            }
            _rangeTarget = t; _rangeAt = now;
            _rangeRemovable = _act == "water" || _act == "fill";
            // farmflow C4: the size's plan on the press line; the recheck's read of this frame is the area before
            if (_sizer != null && _sizer.HasPlan && _rangeExact) _rangeNote += $" | {_sizer.Current.Note}";
            bool pre = _preRead != null && _preReadAt == now && _preS.Equals(_rangeStart) && _preK == _rangeK;
            _rangeBefore = pre ? _preRead : AIFarm.ReadRange(server, player, _rangeStart, _rangeK, _rangeRemovable);
            if (_act == "hoe" || _act == "harvest") _rangePredict = AIFarmRange.PredictHoe(_rangeBefore).ToString();
            else if (_act == "water" || _act == "fill") _rangePredict = AIFarmRange.PredictCan(_rangeBefore, AIFarm.WaterCan(server, player, out _, out int wl, out _, out _) && wl > 0).ToString();
            else _rangePredict = $"Seed {AIFarmRange.PredictSeed(_rangeBefore)}";
        }
        catch (Exception e) { _rangeBefore = null; if (!_rangeErr) { _rangeErr = true; AIPlayerSpikeMod.LogError($"SKILL {Name}: range read at the press failed (logged once per run)", e); } }
    }
    private bool _rangeErr;   // review L4: a range read failure is logged once per run
    // returns whether anything in the press's area changed (farmfix A P1)
    private bool SettleRange(World server, Entity player, float now, bool targetDone)
    {
        if (_rangeBefore == null) return false;
        var before = _rangeBefore; _rangeBefore = null;
        AIFarmRange.Cell[] after;
        try { after = AIFarm.ReadRange(server, player, _rangeStart, _rangeK, _rangeRemovable); }
        catch (Exception e) { if (!_rangeErr) { _rangeErr = true; AIPlayerSpikeMod.LogError($"SKILL {Name}: range read at the result failed (logged once per run)", e); } return false; }
        var tiles = AIFarmRange.Tiles(_rangeStart, _rangeK);
        var r = AIFarmRange.Diff(before, after);
        int ti = tiles.IndexOf(_rangeTarget);
        bool work = _rangeExact ? AIFarmRange.DidWork(r, _act, Seeding)
            : ti >= 0 && (r.Dug.Contains(ti) || r.Harvested.Contains(ti) || r.Watered.Contains(ti) || r.Planted.Contains(ti));
        // review L2: only the changes of this press's kind (a hoe press harvests or digs; a can waters; a seeder plants)
        var take = work ? AIFarmRange.Taken(r, _act, Seeding) : new AIFarmRange.Result();
        int noted = 0, counted = 0, harvested = 0;
        foreach (int i in take.Dug)
        {
            var n = tiles[i]; if (n.Equals(_rangeTarget)) continue;
            _run.Dug.Add(n);
            if (!AIFarm.IsPlot(n)) { AIFarm.NotePlot(n); noted++; }
            if (_act == "hoe" && AIFarm.InSelectionArea(_selection, n) && _counted.Add(n)) { _done++; counted++; ActOk(n); }
        }
        foreach (int i in take.Harvested)
        {
            var n = tiles[i]; if (n.Equals(_rangeTarget) && _act == "harvest") continue;   // the target's harvest is noted by Note
            _run.Harvested.Add(n); AIFarm.NoteHarvest(1); harvested++;   // the hoe's harvest counts, any owner (user 2026-11-14)
            if (_act == "harvest" && AIFarm.InSelectionArea(_selection, n) && _counted.Add(n)) { _done++; counted++; ActOk(n); }
        }
        foreach (int i in take.Watered)
        {
            var n = tiles[i]; if (n.Equals(_rangeTarget)) continue;
            _run.Watered.Add(n);
            if (_act == "water" && AIFarm.InSelectionArea(_selection, n) && _counted.Add(n)) { _done++; counted++; ActOk(n); }
        }
        foreach (int i in take.Planted)
        {
            var n = tiles[i]; if (n.Equals(_rangeTarget)) continue;
            _run.Planted.Add(n);
            if (Seeding && AIFarm.InSelectionArea(_selection, n) && !WrongSeed(server, player, n) && _counted.Add(n)) { _done++; counted++; ActOk(n); }
        }
        if (r.Bad && _rangeExact)   // in the old 3x3 window a change may be no press's (logged on the press line only)
        {
            // review L5: the same reason for the same kind of harm (no tiles: the repeat check compares reasons); the tiles go to the facts
            _badStop = $"범위 누름이 밭·바닥을 상하게 함({r.BadKinds()}) — 멈춤";
            Facts.Add($"상한 범위 R ({_rangeStart.x},{_rangeStart.y}) {_rangeK}x{_rangeK}: {AIFarmRange.Text(r, tiles)}");
            AIPlayerSpikeMod.Log($"FARM WARNING: press #{_presses} at ({_rangeTarget.x},{_rangeTarget.y}) R ({_rangeStart.x},{_rangeStart.y}) k{_rangeK} predicted {_rangePredict}: {AIFarmRange.Text(r, tiles)} — run stopped");
            // farmfix B (base14e2 live run L8: the same tile chosen again at once, its press flattened the field)
            AIFarm.NoteFarmFail(_act, _rangeTarget, WayReason.FarmHarm, $"범위 누름이 {r.BadKinds()} — 멈춘 칸");
        }
        if (r.Warn && _rangeExact)   // HEAD (review L3·L7): warn only, watched in play
            AIPlayerSpikeMod.Log($"FARM WARNING: press #{_presses} at ({_rangeTarget.x},{_rangeTarget.y}) R ({_rangeStart.x},{_rangeStart.y}) k{_rangeK}: "
                + $"{(r.WaterRemoved.Count > 0 ? "removed by water [" + string.Join(" ", r.WaterRemovedIds.ConvertAll(id => ((ObjectID)id).ToString())) + "] " : "")}{(r.SlimeGone.Count > 0 ? $"ground slime gone {r.SlimeGone.Count} " : "")}— not stopped");
        if (_pressLogs < PressLogs)
            AIPlayerSpikeMod.Log($"FARM PRESS #{_presses} {_act} at ({_rangeTarget.x},{_rangeTarget.y}) [{_i + 1}/{_tiles.Count}] after {now - _rangeAt:F2}s: {_rangeNote} | R ({_rangeStart.x},{_rangeStart.y}) k{_rangeK} | predicted {_rangePredict} | "
                + $"result {AIFarmRange.Text(r, tiles)} | target {(targetDone ? "done" : "not done")}, {(work ? $"taken: noted plots {noted}, harvests {harvested}, counted {counted}" : r.Any ? "not taken (the press did not do its work)" : "no change")}");
        else if (_pressLogs == PressLogs) AIPlayerSpikeMod.Log($"SKILL {Name}: further press lines of this run left out ({PressLogs} written)");
        _pressLogs++;
        return r.Any;
    }

    // Same hotbar preparation as AICraft, bound to the observed source instead of another item of the same id.
    private int SelectedHotbar(World w, Entity p, out string swap)
    {
        swap = "";
        if (_boundSlot >= 0 && _boundSlot < 10) return _boundSlot;
        var buffer = w.EntityManager.GetBuffer<ContainedObjectsBuffer>(p);
        int hot = -1;
        for (int i = 0; i < 10 && i < buffer.Length; i++) if (buffer[i].objectID == ObjectID.None) { hot = i; break; }
        if (hot < 0) for (int i = math.min(9, buffer.Length - 1); i >= 0; i--)
        {
            var info = PugDatabase.GetObjectInfo(buffer[i].objectID, buffer[i].variation);
            if (info == null || info.objectType != ObjectType.MiningPick && info.objectType != ObjectType.MeleeWeapon) { hot = i; break; }
        }
        if (hot < 0) return -1;
        var held = buffer[hot]; buffer[hot] = buffer[_boundSlot]; buffer[_boundSlot] = held;
        AIMaintenance.NoteSwap(hot, held, _boundSlot, buffer[hot]);
        for (int i = 0; i < _sourceSlots.Count; i++)
            if (i != _sourceIndex && _sourceSlots[i] == hot) _sourceSlots[i] = _boundSlot;
        if (_sourceIndex < _sourceSlots.Count) _sourceSlots[_sourceIndex] = hot;
        swap = $"선택한 종자/도구 슬롯 {_boundSlot} → 손 슬롯 {hot}"; _boundSlot = hot;
        return hot;
    }
    // A hit harvest swings the primary use at the crop (BreakSkill-style aim); every other farm act uses the held tool /
    // seed on the aimed tile with the secondary use (farmflow C2: AIFarmFlow.Out's Aim).

    private string Summary(World server, Entity player, string why = "")
    {
        string w = "";
        if (AIFarm.WaterCan(server, player, out var cid, out int water, out int mx, out _)) w = $", 물뿌리개 {water}/{mx}";
        Received(server, player);
        int req = _selection?.Requested ?? _tiles.Count;
        _stopWhy = why ?? "";
        var parts = new List<string>();
        if (_stopWhy != "") parts.Add(_stopWhy);
        if (_fails.Count > 0) parts.Add(_fails.Text());
        parts.Add($"가방 {AIBody.InventoryDiff(_invBefore ?? new Dictionary<ObjectID, int>(), AIBody.InventoryCounts(server, player))}{w}");
        _detail = string.Join(" · ", parts);
        string doneWord = _act == "hoe" ? "일군 칸" : _act == "plant" ? "심은 칸" : _act == "water" ? "물 준 칸" : _act == "fill" ? "물을 뜬 칸" : _act == "harvest" ? "거둔 칸" : "일한 칸";
        return $"이번 실행: 고를 때 남은 요청 {req}칸 중 {_tiles.Count}칸을 골라 시도, {doneWord} {_done}, 가방에 받은 것 {ConfirmedReceived}개 · {_detail}";
    }
    // IFailureFacts: the run's failure as structure (before a summary — a failed start — the reason text as it is)
    public string FailShape => _detail == null ? AIFailureText.NormalizeReason(Reason) : AIFailureText.NumberShape(Name + " " + _stopWhy) + "|" + _fails.Shape;
    public IReadOnlyList<string> FailTargets => _detail == null ? null : _fails.Tiles;
    public string FailDetail => _detail ?? Reason;
    public string FailSummary => _detail != null && _fails.Count > 0 ? _fails.Summary() : AIFailureText.CleanReason(_stopWhy != "" ? _stopWhy : Reason);
    public bool PartlyFailed => _detail != null && _fails.Count > 0;

    public override string Progress(World server, Entity player) => $"{_i}/{_tiles.Count}칸{(_navOn ? ", 다음 칸으로 가는 중" : "")}";
    public override float EtaSeconds(World server, Entity player) => (_tiles.Count - _i) * 1.2f;
    public override void Cleanup(World server) { _nav.Dispose(server); }
}
