// Verbatim AIBody hand-choice methods extracted from AIBody.cs (ExtractBase.ps1) as BodyHands; supporting calls are the adapter's.
using System;
using Unity.Entities;
using Unity.Mathematics;
public static class BodyHands {
private static bool TryReadMiningCandidate(World server, DynamicBuffer<ContainedObjectsBuffer> buf, int slot, bool isHeld, bool isBag, bool wall, out MiningToolCandidate cand)
    {
        cand = default;
        if (slot < 0 || slot >= buf.Length) return false;
        var item = buf[slot];
        if (item.objectID == ObjectID.None || PlayerController.ItemIsBroken(item.objectData)) return false;
        if (AIShare.SortCarried(buf, item.objectID)) return false;
        ObjectInfo info = PugDatabase.GetObjectInfo(item.objectID, item.variation);
        if (info == null || !AIHandCapabilities.MinesTarget(info.objectType.ToString(), item.objectID.ToString(), wall)) return false;
        int bonus = 0;
        float cd = AIHandCapabilities.DefaultPickCooldownSec;
        if (AIMiningData.ItemMiningData(server, item.objectID, item.variation, out int db, out float dcd, out _))
        {
            bonus = db;
            cd = dcd;
        }
        if (bonus <= 0 && AITunnel.ToolBonus.TryGetValue(item.objectID, out int tb) && tb > 0)
            bonus = tb;
        cand = new MiningToolCandidate
        {
            Slot = slot,
            MiningBonus = bonus,
            CooldownSec = cd,
            IsHeld = isHeld,
            IsBag = isBag,
        };
        return true;
    }
internal static int ChooseSlot(World server, Entity player, bool forMining, out string what, bool wall = true, int wallReduction = -1)
    {
        if (AIInventory.TryChosenHand(server, player, forMining, out int chosen, out what, out _, wall)) return chosen;
        what = "맨손";
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return -1;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
        int held = HeldHotbarSlot(em, player);
        if (!forMining && held >= 0 && held < 10 && held < buf.Length && buf[held].objectID != ObjectID.None && !PlayerController.ItemIsBroken(buf[held].objectData) && !AIShare.SortCarried(buf, buf[held].objectID))
        {
            ObjectInfo hi = PugDatabase.GetObjectInfo(buf[held].objectID, buf[held].variation);
            if (hi != null && AIHandCapabilities.IsWeapon(hi.objectType.ToString())) { what = buf[held].objectID.ToString(); return held; }
        }
        bool hasBest = false;
        MiningToolCandidate bestCand = default;
        int empty = -1, brokenPick = -1, brokenWeapon = -1;
        for (int i = 0; i < 10 && i < buf.Length; i++)
        {
            var id = buf[i].objectID;
            if (id == ObjectID.None) { if (empty < 0) empty = i; continue; }
            ObjectInfo info = PugDatabase.GetObjectInfo(id, buf[i].variation);
            if (info == null) continue;
            if (AIShare.SortCarried(buf, id)) continue;
            if (forMining)
            {
                bool mines = AIHandCapabilities.MinesTarget(info.objectType.ToString(), id.ToString(), wall);
                if (!mines) continue;
                if (PlayerController.ItemIsBroken(buf[i].objectData)) { if (brokenPick < 0) brokenPick = i; continue; }
                if (TryReadMiningCandidate(server, buf, i, i == held, false, wall, out var cand)
                    && (!hasBest || AIHandCapabilities.IsBetterMining(AIMiningData.Bare, cand, bestCand, wallReduction)))
                {
                    bestCand = cand;
                    hasBest = true;
                }
            }
            else
            {
                if (AIHandCapabilities.IsWeapon(info.objectType.ToString()) && PlayerController.ItemIsBroken(buf[i].objectData)) { if (brokenWeapon < 0) brokenWeapon = i; continue; }
                if (AIHandCapabilities.IsWeapon(info.objectType.ToString())) { what = id.ToString(); return i; }
            }
        }
        if (forMining)
        {
            if (hasBest) { what = buf[bestCand.Slot].objectID.ToString(); return bestCand.Slot; }
            if (brokenPick >= 0) { what = buf[brokenPick].objectID + "(부서짐, 내구도 0)"; return brokenPick; }
            return empty;
        }
        if (brokenWeapon >= 0) { what = buf[brokenWeapon].objectID.ToString(); return brokenWeapon; }
        return empty;
    }
internal static int MainEnd(EntityManager em, Entity player, int bufLen)
    {
        try
        {
            if (em.HasBuffer<InventoryBuffer>(player))
            {
                var ib = em.GetBuffer<InventoryBuffer>(player, true);
                if (ib.Length > 0 && ib[0].size > 10) return math.min(bufLen, ib[0].startIndex + ib[0].size);
            }
        }
        catch { }
        return math.min(bufLen, 40);
    }
private static bool IsTool(ContainedObjectsBuffer item) { var info = PugDatabase.GetObjectInfo(item.objectID, item.variation); return info != null && AIHandCapabilities.IsHandTool(info.objectType.ToString(), item.objectID.ToString()); }
private static bool IsGear(ContainedObjectsBuffer item) { var info = PugDatabase.GetObjectInfo(item.objectID, item.variation); return info != null && AIHandCapabilities.IsGearKind(info.objectType.ToString()); }
internal static int HeldHotbarSlot(EntityManager em, Entity player) => em.Exists(player) && em.HasComponent<EquippedObjectCD>(player) ? em.GetComponentData<EquippedObjectCD>(player).equippedSlotIndex : -1;
private static bool SwapTarget(EntityManager em, Entity player, DynamicBuffer<ContainedObjectsBuffer> buf, int i, int keep = -1)
        => AIHandCapabilities.SwapTargetOk(buf[i].objectID != ObjectID.None, i == HeldHotbarSlot(em, player), buf[i].objectID != ObjectID.None && (IsTool(buf[i]) || IsGear(buf[i])), i == keep);
private static int HotbarRoom(EntityManager em, Entity player, DynamicBuffer<ContainedObjectsBuffer> buf, int keep = -1)
    {
        for (int i = 0; i < 10 && i < buf.Length; i++) if (buf[i].objectID == ObjectID.None) return i;
        for (int i = math.min(9, buf.Length - 1); i >= 0; i--) if (SwapTarget(em, player, buf, i, keep)) return i;
        return -1;
    }
private static string GearOnlyHotbar(EntityManager em, Entity player, DynamicBuffer<ContainedObjectsBuffer> buf, string tool, int keep = -1)
    {
        for (int i = 0; i < 10 && i < buf.Length; i++) if (buf[i].objectID == ObjectID.None || SwapTarget(em, player, buf, i, keep)) return null;
        bool gearOrHand = false, tools = false; for (int i = 0; i < 10 && i < buf.Length; i++) { if (!IsTool(buf[i])) gearOrHand = true; else if (i != HeldHotbarSlot(em, player)) tools = true; }
        return gearOrHand ? $"가방의 {tool}을(를) 가져올 핫바 칸이 없음 — 남은 핫바 칸이 손에 든 물품{(tools ? ", 장비(투구·갑옷·반지·방패 등), 다른 무기·도구" : "과 장비(투구·갑옷·반지·방패 등)")}뿐이라 맞바꾸지 않음(핫바 칸 하나를 비우면 됨)" : null;
    }
private static int BagEmpty(DynamicBuffer<ContainedObjectsBuffer> buf, int end)
    {
        for (int i = 10; i < end; i++) if (buf[i].objectID == ObjectID.None) return i;
        return -1;
    }
private static bool TryBestBagMining(World server, DynamicBuffer<ContainedObjectsBuffer> buf, int end, bool wall, int wallReduction, out MiningToolCandidate best)
    {
        best = default;
        bool found = false;
        for (int i = 10; i < end; i++)
        {
            if (TryReadMiningCandidate(server, buf, i, false, true, wall, out var cand)
                && (!found || AIHandCapabilities.IsBetterMining(AIMiningData.Bare, cand, best, wallReduction)))
            {
                best = cand;
                found = true;
            }
        }
        return found;
    }
private static int BagTool(DynamicBuffer<ContainedObjectsBuffer> buf, int end, ObjectType type, bool wall = true)
    {
        for (int i = 10; i < end; i++)
        {
            if (buf[i].objectID == ObjectID.None) continue;
            if (AIShare.SortCarried(buf, buf[i].objectID)) continue;   // 상자분류정리 K7 review-k7 F2: a sort carry is no tool / weapon to fetch (off: never)
            ObjectInfo info = PugDatabase.GetObjectInfo(buf[i].objectID, buf[i].variation);
            if (info != null && (type == ObjectType.MeleeWeapon ? AIHandCapabilities.IsWeapon(info.objectType.ToString()) : type == ObjectType.MiningPick ? AIHandCapabilities.MinesTarget(info.objectType.ToString(), buf[i].objectID.ToString(), wall) : info.objectType == type) && !PlayerController.ItemIsBroken(buf[i].objectData)) return i;
        }
        return -1;
    }
internal static bool CanHold(World server, Entity player, bool forMining, out string what, out string why, bool wall = true, int wallReduction = -1, int keep = -1)
        => CanHoldAt(server, player, forMining, out what, out why, out _, wall, wallReduction, keep);
internal static bool CanHoldAt(World server, Entity player, bool forMining, out string what, out string why, out int slot, bool wall = true, int wallReduction = -1, int keep = -1)
    {
        if (AIInventory.TryChosenHand(server, player, forMining, out int chosen, out what, out why, wall)) { slot = chosen; return chosen >= 0; }
        why = "";
        int s = ChooseSlot(server, player, forMining, out what, wall, wallReduction);
        slot = s;
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return s >= 0;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
        int end = MainEnd(em, player, buf.Length);
        bool working = s >= 0 && buf[s].objectID != ObjectID.None && !PlayerController.ItemIsBroken(buf[s].objectData);
        if (working)
        {
            if (forMining
                && TryBestBagMining(server, buf, end, wall, wallReduction, out var bagCand)
                && HotbarRoom(em, player, buf, keep) >= 0
                && (!TryReadMiningCandidate(server, buf, s, s == HeldHotbarSlot(em, player), false, wall, out var hotCand)
                    || AIHandCapabilities.IsBetterMining(AIMiningData.Bare, bagCand, hotCand, wallReduction)))
            { what = buf[bagCand.Slot].objectID.ToString(); slot = bagCand.Slot; }
            return true;
        }
        int bt = forMining
            ? (TryBestBagMining(server, buf, end, wall, wallReduction, out var bagOnly) ? bagOnly.Slot : -1)
            : BagTool(buf, end, ObjectType.MeleeWeapon, wall);
        if (bt >= 0 && (s >= 0 || HotbarRoom(em, player, buf, keep) >= 0)) { what = buf[bt].objectID.ToString(); slot = bt; return true; }
        if (s >= 0) return true;   // a broken tool in the hotbar, or an empty hand slot (bare hands)
        slot = -1;
        if (BagEmpty(buf, end) >= 0 && HotbarRoom(em, player, buf, keep) >= 0) { what = "맨손"; return true; }
        what = "";
        if (bt >= 0) { string gearOnly = GearOnlyHotbar(em, player, buf, buf[bt].objectID.ToString(), keep); if (gearOnly != null) { why = gearOnly; return false; } }
        why = $"{(forMining ? "캐는 도구" : "무기")}가 없고 손 칸 10칸이 모두 차 있으며 가방에도 빈 칸이 없어 {(forMining ? "맨손으로도 캘" : "맨손으로도 칠")} 수 없음(가방이나 손 칸을 비우면 됨)";
        return false;
    }
internal static bool PlannedMiningTool(World server, Entity player, bool wall, out string tool, out ObjectID id, out int variation, out bool held, out bool broken, out int lasting)
    {
        id = ObjectID.None; variation = 0; held = false; broken = false;
        lasting = AIBasePlan.LastingMining(server, player);
        bool can = CanHoldAt(server, player, true, out tool, out _, out int slot, wall);
        var em = server.EntityManager;
        if (!can || slot < 0 || !em.HasBuffer<ContainedObjectsBuffer>(player)) return can;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
        if (slot >= buf.Length || buf[slot].objectID == ObjectID.None) return true;
        id = buf[slot].objectID; variation = buf[slot].variation;
        broken = PlayerController.ItemIsBroken(buf[slot].objectData);
        held = slot == HeldHotbarSlot(em, player);
        return true;
    }
internal static int HandSlot(World server, Entity player, bool forMining, out string what, out string swap, bool bareBeforeBroken = false, bool wall = true, int wallReduction = -1, int keep = -1)
    {
        swap = "";
        if (AIInventory.TryChosenHand(server, player, forMining, out int chosen, out what, out string chosenWhy, wall)) { swap = chosenWhy; return chosen; }
        string beamNote = !wall && chosenWhy == AIHandCapabilities.BeamNotForTarget(what) ? chosenWhy : "";
        int slot = DefaultHandSlot(server, player, forMining, out what, out swap, bareBeforeBroken, wall, wallReduction, keep);
        if (beamNote != "") swap = swap == "" ? beamNote : beamNote + "; " + swap;
        return slot;
    }
private static int DefaultHandSlot(World server, Entity player, bool forMining, out string what, out string swap, bool bareBeforeBroken, bool wall, int wallReduction = -1, int keep = -1)
    {
        swap = "";
        if (forMining && bareBeforeBroken) return PickupHandSlot(server, player, out what, out swap);
        if (!forMining) return WeaponSlotForAttack(server, player, out what, out swap, keep);
        int s = ChooseSlot(server, player, true, out what, wall, wallReduction);
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return s;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player);
        int end = MainEnd(em, player, buf.Length);
        bool hotPick = s >= 0 && buf[s].objectID != ObjectID.None;
        bool hotWorking = hotPick && !PlayerController.ItemIsBroken(buf[s].objectData);
        bool hasBag = TryBestBagMining(server, buf, end, wall, wallReduction, out var bagCand);
        if (hotWorking)
        {
            bool bagBeats = hasBag
                && (!TryReadMiningCandidate(server, buf, s, s == HeldHotbarSlot(em, player), false, wall, out var hotCand)
                    || AIHandCapabilities.IsBetterMining(AIMiningData.Bare, bagCand, hotCand, wallReduction));
            if (!bagBeats) return s;
        }
        if (hasBag)
        {
            int bag = bagCand.Slot;
            int hot = !hotWorking && hotPick ? s : HotbarRoom(em, player, buf, keep);
            if (hot >= 0)
            {
                var a = buf[hot]; var b = buf[bag];
                AIQuickStack.SwapSlots(em, player, buf, hot, bag);
                AIMaintenance.NoteSwap(hot, a, bag, b);
                what = b.objectID.ToString();
                swap = $"swapped {b.objectID} from bag slot {bag} into hotbar slot {hot} (moved {(a.objectID == ObjectID.None ? "nothing" : a.objectID.ToString())} to slot {bag})";
                AIPlayerSpikeMod.Log($"BODY: pick for mining: {swap}");
                return hot;
            }
            if (hotWorking) return s;
        }
        if (s >= 0) return s;
        return FreeHand(em, player, buf, end, out what, out swap, keep);
    }
private static int PickupHandSlot(World server, Entity player, out string what, out string swap)
    {
        swap = "";
        int s = ChooseSlot(server, player, true, out what, false);   // 실기결함 1: an object is hit with a pick, not a beam
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return s;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
        int end = MainEnd(em, player, buf.Length);
        bool working = s >= 0 && buf[s].objectID != ObjectID.None && !PlayerController.ItemIsBroken(buf[s].objectData);
        bool brokenHot = s >= 0 && buf[s].objectID != ObjectID.None && !working;
        if (!working && BagTool(buf, end, ObjectType.MiningPick, false) >= 0) return DefaultHandSlot(server, player, true, out what, out swap, false, false);   // a working pick from the bag (HandSlot says the beam note once)
        int empty = -1; for (int i = 0; i < 10 && i < buf.Length; i++) if (buf[i].objectID == ObjectID.None) { empty = i; break; }
        bool canFree = BagEmpty(buf, end) >= 0;
        string brokenName = brokenHot ? what : "";
        switch (AIBaseGuard.PickupHoldChoice(working, empty >= 0, canFree, brokenHot))
        {
            case AIBaseGuard.PickupHold.WorkingPick: return s;
            case AIBaseGuard.PickupHold.EmptyHand: what = "맨손"; return empty;
            case AIBaseGuard.PickupHold.FreeHand:
            {
                int h = FreeHand(em, player, em.GetBuffer<ContainedObjectsBuffer>(player), end, out what, out swap);
                if (h >= 0 || !brokenHot) return h;
                what = brokenName; return s;
            }
            case AIBaseGuard.PickupHold.BrokenPick: return s;
        }
        return -1;
    }
private static int FreeHand(EntityManager em, Entity player, DynamicBuffer<ContainedObjectsBuffer> buf, int end, out string what, out string swap, int keep = -1)
    {
        what = "맨손"; swap = "";
        int j = BagEmpty(buf, end);
        int h = j < 0 ? -1 : AIHandCapabilities.LastSwapTarget(buf.Length, i => SwapTarget(em, player, buf, i, keep));   // V6 6: not the held item, not gear; farmfix R3: not the kept slot
        if (j < 0 || h < 0) return -1;
        var a = buf[h];
        AIQuickStack.SwapSlots(em, player, buf, h, j);
        swap = $"moved {a.objectID} x{a.amount} from hotbar slot {h} into bag slot {j} for an empty hand";
        AIPlayerSpikeMod.Log($"BODY: {swap}");
        return h;
    }
internal static int WeaponSlotForAttack(World server, Entity player, out string what, out string swap, int keep = -1)
    {
        swap = "";
        if (AIInventory.TryChosenHand(server, player, false, out int chosen, out what, out string chosenWhy)) { swap = chosenWhy; return chosen; }
        int s = ChooseSlot(server, player, false, out what);
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return s;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player);
        bool hotWeapon = s >= 0 && s < buf.Length && buf[s].objectID != ObjectID.None;
        bool hotBroken = hotWeapon && PlayerController.ItemIsBroken(buf[s].objectData);
        if (hotWeapon && !hotBroken) return s; // a working weapon in the hotbar
        int bag = -1;
        for (int i = 10; i < buf.Length; i++)
        {
            if (buf[i].objectID == ObjectID.None) continue;
            ObjectInfo info = PugDatabase.GetObjectInfo(buf[i].objectID, buf[i].variation);
            if (info == null || !AIHandCapabilities.IsWeapon(info.objectType.ToString())) continue;
            if (AIShare.SortCarried(buf, buf[i].objectID)) continue;   // 상자분류정리 K7 (검수 B10): a sort carry is not mine to fight with (off: never)
            bool br = PlayerController.ItemIsBroken(buf[i].objectData);
            if (!br) { bag = i; break; }
            if (bag < 0 && !hotWeapon) bag = i;   // a broken one only when the hotbar has no weapon at all
        }
        if (bag < 0) return s >= 0 ? s : FreeHand(em, player, buf, MainEnd(em, player, buf.Length), out what, out swap, keep);   // no weapon, no empty hand slot: bare hands after moving a hotbar item into the bag
        int hot = hotBroken ? s : -1;   // a working weapon from the bag takes the broken one's hotbar slot
        if (hot < 0) for (int i = 0; i < 10 && i < buf.Length; i++) if (buf[i].objectID == ObjectID.None) { hot = i; break; }
        if (hot < 0) hot = AIHandCapabilities.LastSwapTarget(buf.Length, i => SwapTarget(em, player, buf, i, keep));   // V6 6: not the held item, not gear; farmfix R3: not the kept slot
        if (hot < 0) { swap = GearOnlyHotbar(em, player, buf, buf[bag].objectID.ToString()) ?? ""; return s; }
        var a = buf[hot]; var b = buf[bag];
        AIQuickStack.SwapSlots(em, player, buf, hot, bag);
        AIMaintenance.NoteSwap(hot, a, bag, b);
        what = b.objectID.ToString();
        swap = $"swapped {b.objectID} from bag slot {bag} into hotbar slot {hot} (moved {(a.objectID == ObjectID.None ? "nothing" : a.objectID.ToString())} to slot {bag})";
        AIPlayerSpikeMod.Log($"SKILL 공격: {swap}");
        return hot;
    }
private static bool TryMeleeObjectSlot(World server, Entity player, bool execute, out int slot, out string what, out string meleeSwap, int keep = -1)
    {
        slot = -1; what = ""; meleeSwap = "";
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return false;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player, !execute);
        int end = MainEnd(em, player, buf.Length);
        int hotEnd = math.min(10, end);
        for (int i = 0; i < hotEnd; i++)
        {
            var id = buf[i].objectID;
            if (id == ObjectID.None || AIShare.SortCarried(buf, id) || PlayerController.ItemIsBroken(buf[i].objectData)) continue;
            ObjectInfo info = PugDatabase.GetObjectInfo(id, buf[i].variation);
            if (info != null && info.objectType == ObjectType.MeleeWeapon)
            {
                slot = i; what = id.ToString();
                return true;
            }
        }
        int bag = -1;
        for (int i = 10; i < end; i++)
        {
            var id = buf[i].objectID;
            if (id == ObjectID.None || AIShare.SortCarried(buf, id) || PlayerController.ItemIsBroken(buf[i].objectData)) continue;
            ObjectInfo info = PugDatabase.GetObjectInfo(id, buf[i].variation);
            if (info != null && info.objectType == ObjectType.MeleeWeapon) { bag = i; break; }
        }
        if (bag < 0) return false;
        int hot = HotbarRoom(em, player, buf, keep);
        if (hot < 0) return false;
        if (!execute)
        {
            slot = bag; what = buf[bag].objectID.ToString();
            return true;
        }
        var a = buf[hot]; var b = buf[bag];
        AIQuickStack.SwapSlots(em, player, buf, hot, bag);
        AIMaintenance.NoteSwap(hot, a, bag, b);
        what = b.objectID.ToString();
        meleeSwap = $"swapped {b.objectID} from bag slot {bag} into hotbar slot {hot} (moved {(a.objectID == ObjectID.None ? "nothing" : a.objectID.ToString())} to slot {bag})";
        AIPlayerSpikeMod.Log($"BODY: melee for object hit: {meleeSwap}");
        slot = hot;
        return true;
    }
private static bool TryAttackNonMelee(World server, Entity player, out string nonMelee, out ObjectID nonMeleeId)
    {
        nonMelee = ""; nonMeleeId = ObjectID.None;
        if (AIInventory.TryChosenHand(server, player, false, out int chosen, out string cw, out _))
        {
            if (chosen < 0) return false;
            var cid = SlotItem(server, player, chosen, out _);
            if (!IsNonMeleeWeapon(cid)) return false;
            nonMelee = cw; nonMeleeId = cid;
            return true;
        }
        int s = ChooseSlot(server, player, false, out string sw);
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return false;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
        int end = MainEnd(em, player, buf.Length);
        bool hotWeapon = s >= 0 && s < buf.Length && buf[s].objectID != ObjectID.None;
        bool hotBroken = hotWeapon && PlayerController.ItemIsBroken(buf[s].objectData);
        if (hotWeapon && !hotBroken)
        {
            var id = buf[s].objectID;
            if (!IsNonMeleeWeapon(id)) return false;
            nonMelee = sw; nonMeleeId = id;
            return true;
        }
        int bag = -1;
        for (int i = 10; i < end; i++)
        {
            if (buf[i].objectID == ObjectID.None) continue;
            ObjectInfo info = PugDatabase.GetObjectInfo(buf[i].objectID, buf[i].variation);
            if (info == null || !AIHandCapabilities.IsWeapon(info.objectType.ToString())) continue;
            if (AIShare.SortCarried(buf, buf[i].objectID)) continue;
            bool br = PlayerController.ItemIsBroken(buf[i].objectData);
            if (!br) { bag = i; break; }
            if (bag < 0 && !hotWeapon) bag = i;
        }
        if (bag >= 0)
        {
            var id = buf[bag].objectID;
            if (!IsNonMeleeWeapon(id)) return false;
            nonMelee = id.ToString(); nonMeleeId = id;
            return true;
        }
        if (hotWeapon)
        {
            var id = buf[s].objectID;
            if (!IsNonMeleeWeapon(id)) return false;
            nonMelee = sw; nonMeleeId = id;
            return true;
        }
        return false;
    }
internal static int ObjectHitSlot(World server, Entity player, out string what, out string swap, out string beamFact, int keep = -1)
    {
        beamFact = "";
        swap = "";
        if (!TryAttackNonMelee(server, player, out string nonMelee, out ObjectID nonMeleeId))
            return WeaponSlotForAttack(server, player, out what, out swap, keep);
        if (TryMeleeObjectSlot(server, player, true, out int meleeSlot, out string meleeWhat, out string meleeSwap, keep))
        {
            what = meleeWhat;
            swap = meleeSwap;
            beamFact = IsBeamWeapon(nonMeleeId) ? AIHandCapabilities.BeamObjectText(nonMelee, what) : AIHandCapabilities.NonMeleeObjectText(nonMelee, what);
            return meleeSlot;
        }
        int s = HandSlot(server, player, true, out what, out string pickSwap, wall: false, keep: keep);
        swap = pickSwap;
        beamFact = IsBeamWeapon(nonMeleeId) ? AIHandCapabilities.BeamObjectText(nonMelee, s >= 0 ? what : "") : AIHandCapabilities.NonMeleeObjectText(nonMelee, s >= 0 ? what : "");
        return s;
    }
internal static bool CanHitObject(World server, Entity player, out string what, out string why)
    {
        if (!TryAttackNonMelee(server, player, out _, out _))
            return CanHold(server, player, false, out what, out why);
        if (TryMeleeObjectSlot(server, player, false, out _, out what, out _)) { why = ""; return true; }
        return CanHold(server, player, true, out what, out why, wall: false);
    }
internal static bool IsBeamWeapon(ObjectID id) { if (id == ObjectID.None) return false; var info = PugDatabase.GetObjectInfo(id, 0); return info != null && info.objectType == ObjectType.BeamWeapon; }
internal static bool IsNonMeleeWeapon(ObjectID id)
    {
        if (id == ObjectID.None) return false;
        var info = PugDatabase.GetObjectInfo(id, 0);
        return info != null && AIHandCapabilities.IsDistanceWeapon(info.objectType.ToString());
    }
internal static ObjectID SlotItem(World server, Entity player, int slot, out bool broken)
    {
        broken = false;
        var em = server.EntityManager;
        if (slot < 0 || !em.HasBuffer<ContainedObjectsBuffer>(player)) return ObjectID.None;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
        if (slot >= buf.Length) return ObjectID.None;
        broken = buf[slot].objectID != ObjectID.None && PlayerController.ItemIsBroken(buf[slot].objectData);
        return buf[slot].objectID;
    }
}

