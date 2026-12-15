// Reads mining item stats (MiningIncrease, CooldownCD, ConsumesManaCD) and known craftable mining tiers from game data.
using System;
using System.Collections.Generic;
using Unity.Entities;

public static class AIMiningData
{
    private static World _miningDataWorld;
    private static readonly Dictionary<(ObjectID id, int variation), (int bonus, float cooldown, bool consumesMana)> _miningDataCache
        = new Dictionary<(ObjectID, int), (int, float, bool)>();

    private static void ResetMiningCacheIfWorldChanged(World server)
    {
        if (ReferenceEquals(_miningDataWorld, server)) return;
        _miningDataWorld = server;
        _miningDataCache.Clear();
    }

    // Reads game data for (id, variation). Returns true only when the prefab was actually resolved and read;
    // transient missing prefabs or exceptions are never cached.
    public static bool ItemMiningData(World server, ObjectID id, int variation, out int bonus, out float cooldown, out bool consumesMana)
    {
        bonus = 0;
        cooldown = AIHandCapabilities.DefaultPickCooldownSec;
        consumesMana = false;
        if (server == null || !server.IsCreated || id == ObjectID.None) return false;
        ResetMiningCacheIfWorldChanged(server);
        var key = (id, variation);
        if (_miningDataCache.TryGetValue(key, out var cached))
        {
            bonus = cached.bonus;
            cooldown = cached.cooldown;
            consumesMana = cached.consumesMana;
            return true;
        }
        try
        {
            var em = server.EntityManager;
            var prefab = AIInventory.Prefab(server, new ContainedObjectsBuffer { objectData = new ObjectDataCD { objectID = id, variation = variation, amount = 1 } });
            if (prefab == Entity.Null || !em.Exists(prefab)) return false;
            var lv = AIGameData.LevelEntity(em, prefab, variation, out _);
            bool hasLv = lv != Entity.Null && em.Exists(lv);

            bool hasCd = false;
            if (hasLv && em.HasComponent<CooldownCD>(lv))
            {
                float cd = em.GetComponentData<CooldownCD>(lv).cooldown;
                if (!float.IsNaN(cd) && !float.IsInfinity(cd) && cd > 0.05f) { cooldown = cd; hasCd = true; }
            }
            if (!hasCd && em.HasComponent<CooldownCD>(prefab))
            {
                float cd = em.GetComponentData<CooldownCD>(prefab).cooldown;
                if (!float.IsNaN(cd) && !float.IsInfinity(cd) && cd > 0.05f) cooldown = cd;
            }

            if ((hasLv && em.HasComponent<ConsumesManaCD>(lv) && em.GetComponentData<ConsumesManaCD>(lv).manaCost > 0)
                || (em.HasComponent<ConsumesManaCD>(prefab) && em.GetComponentData<ConsumesManaCD>(prefab).manaCost > 0))
                consumesMana = true;

            if (hasLv && em.HasBuffer<GivesConditionsWhenEquippedBuffer>(lv))
                bonus = SumMiningIncrease(em.GetBuffer<GivesConditionsWhenEquippedBuffer>(lv, true));
            if (bonus <= 0 && em.HasBuffer<GivesConditionsWhenEquippedBuffer>(prefab))
                bonus = SumMiningIncrease(em.GetBuffer<GivesConditionsWhenEquippedBuffer>(prefab, true));

            _miningDataCache[key] = (bonus, cooldown, consumesMana);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static int SumMiningIncrease(DynamicBuffer<GivesConditionsWhenEquippedBuffer> b)
    {
        int sum = 0;
        for (int i = 0; i < b.Length; i++)
            if (b[i].equipmentCondition.id == ConditionID.MiningIncrease) sum += b[i].equipmentCondition.value;
        return sum;
    }

    public static bool? TryCheckMiningWeapon(string objectId)
    {
        if (string.IsNullOrEmpty(objectId)) return false;
        World world = null;
        try { world = Manager.ecs != null ? Manager.ecs.ServerWorld : null; } catch { }
        if (world == null || !world.IsCreated) world = _miningDataWorld != null && _miningDataWorld.IsCreated ? _miningDataWorld : null;
        if (world == null || !world.IsCreated) return null;
        if (!Enum.TryParse(objectId, out ObjectID id) || id == ObjectID.None) return null;
        ObjectInfo info = null;
        try { info = PugDatabase.GetObjectInfo(id, 0); } catch { return null; }
        if (info == null) return null;
        string type = info.objectType.ToString();
        if (type != "BeamWeapon") return false;
        if (!ItemMiningData(world, id, 0, out int bonus, out _, out bool consumesMana)) return null;
        return AIHandCapabilities.IsMiningWeaponData(type, bonus, consumesMana);
    }

    public static int? DataMiningBonus(World server, ObjectID id, int variation)
    {
        if (server == null || !server.IsCreated || id == ObjectID.None) return null;
        ObjectInfo info = null;
        try { info = PugDatabase.GetObjectInfo(id, variation); } catch { return null; }
        if (info == null || !AIHandCapabilities.Mines(info.objectType.ToString(), id.ToString())) return null;
        return ItemMiningData(server, id, variation, out int bonus, out _, out _) && bonus > 0 ? bonus : (int?)null;
    }

    // Collects craftable mining tools reachable by this character via hand recipes, visible/remembered/base manual stations,
    // bag stations, and stations buildable from hand or WoodenWorkBench.
    public static List<PickTierCandidate> CraftableMiningTiers(World server, Entity player)
    {
        var result = new List<PickTierCandidate>();
        if (server == null || !server.IsCreated) return result;
        var seenItems = new HashSet<ObjectID>();
        var seenStations = new HashSet<ObjectID>();
        var remembered = AITunnel.ToolBonus;

        void ConsiderItem(ObjectID itemId)
        {
            if (itemId == ObjectID.None || !seenItems.Add(itemId)) return;
            ObjectInfo info = null;
            try { info = PugDatabase.GetObjectInfo(itemId, 0); } catch { return; }
            if (info == null || !AIHandCapabilities.IsMiningTool(info.objectType.ToString())) return;
            int dataBonus = ItemMiningData(server, itemId, 0, out int db, out _, out _) && db > 0 ? db : 0;
            bool hasRem = remembered.TryGetValue(itemId, out int remBonus);
            result.Add(new PickTierCandidate
            {
                Id = itemId.ToString(),
                DataBonus = dataBonus,
                RememberedBonus = hasRem ? remBonus : 0,
                HasRemembered = hasRem,
            });
        }

        void ConsiderStation(ObjectID stationId)
        {
            if (stationId == ObjectID.None || !seenStations.Add(stationId)) return;
            if (!AICraft.PrefabManual(server, stationId)) return;
            foreach (var r in AICraft.PrefabRecipes(server, stationId)) ConsiderItem(r);
        }

        try
        {
            var hand = AICraft.HandRecipes(server, player);
            foreach (var r in hand)
            {
                ConsiderItem(r);
                ConsiderStation(r);
            }
            foreach (var st in AICraft.StationsInView(server, player))
            {
                if (!AICraft.PrefabManual(server, st.id)) continue;
                seenStations.Add(st.id);
                foreach (var r in st.recipes) ConsiderItem(r);
            }
            foreach (var st in AICraft.KnownMemoryAndBaseStations(AIBody.Pos(server, player)))
                ConsiderStation(st.id);
            foreach (var r in AICraft.PrefabRecipes(server, ObjectID.WoodenWorkBench))
                ConsiderStation(r);
            foreach (var kv in AIBody.InventoryCounts(server, player))
                if (kv.Value > 0) ConsiderStation(kv.Key);
        }
        catch { }

        return result;
    }
}
