// Verbatim AIBody hand-choice methods extracted from AIBody.cs (ExtractBase.ps1) as BodyHands; supporting calls are the adapter's.
using System;
using Unity.Entities;
using Unity.Mathematics;
public static class BodyHands {
internal static int ChooseSlot(World server, Entity player, bool forMining, out string what, bool wall = true)
    {
        if (AIInventory.TryChosenHand(server, player, forMining, out int chosen, out what, out _, wall)) return chosen;
        what = "맨손";
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return -1;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
        // V6 3 (2026-11-10): what is in the hand already serves when it fits (a mining weapon mines and fights: no swap)
        int held = HeldHotbarSlot(em, player);
        if (held >= 0 && held < 10 && held < buf.Length && buf[held].objectID != ObjectID.None && !PlayerController.ItemIsBroken(buf[held].objectData) && !AIShare.SortCarried(buf, buf[held].objectID))   // K7: not a sort carry
        {
            ObjectInfo hi = PugDatabase.GetObjectInfo(buf[held].objectID, buf[held].variation);
            if (hi != null && (forMining ? AIHandCapabilities.MinesTarget(hi.objectType.ToString(), buf[held].objectID.ToString(), wall) : AIHandCapabilities.IsWeapon(hi.objectType.ToString()))) { what = buf[held].objectID.ToString(); return held; }
        }
        int empty = -1, brokenPick = -1, brokenWeapon = -1;
        for (int i = 0; i < 10 && i < buf.Length; i++)
        {
            var id = buf[i].objectID;
            if (id == ObjectID.None)
            {
                if (empty < 0) empty = i;
                continue;
            }
            ObjectInfo info = PugDatabase.GetObjectInfo(id, buf[i].variation);
            if (info == null) continue;
            if (AIShare.SortCarried(buf, id)) continue;   // 상자분류정리 K7 (검수 B10): a sort carry is not mine to use (off: never)
            // a broken pick (PlayerController.ItemIsBroken: durability item at 0; the hotbar shows it broken)
            bool mines = AIHandCapabilities.MinesTarget(info.objectType.ToString(), id.ToString(), wall);
            if (forMining && mines && PlayerController.ItemIsBroken(buf[i].objectData)) { if (brokenPick < 0) brokenPick = i; continue; }
            if (forMining && mines) { what = id.ToString(); return i; }
            if (!forMining && AIHandCapabilities.IsWeapon(info.objectType.ToString()) && PlayerController.ItemIsBroken(buf[i].objectData)) { if (brokenWeapon < 0) brokenWeapon = i; continue; }
            if (!forMining && AIHandCapabilities.IsWeapon(info.objectType.ToString())) { what = id.ToString(); return i; }
        }
        if (brokenPick >= 0) { what = buf[brokenPick].objectID + "(부서짐, 내구도 0)"; return brokenPick; }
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
private static int HotbarRoom(EntityManager em, Entity player, DynamicBuffer<ContainedObjectsBuffer> buf)
    {
        for (int i = 0; i < 10 && i < buf.Length; i++) if (buf[i].objectID == ObjectID.None) return i;
        for (int i = math.min(9, buf.Length - 1); i >= 0; i--) if (SwapTarget(em, player, buf, i)) return i;
        return -1;
    }
private static string GearOnlyHotbar(EntityManager em, Entity player, DynamicBuffer<ContainedObjectsBuffer> buf, string tool)
    {
        for (int i = 0; i < 10 && i < buf.Length; i++) if (buf[i].objectID == ObjectID.None || SwapTarget(em, player, buf, i)) return null;
        bool gearOrHand = false, tools = false; for (int i = 0; i < 10 && i < buf.Length; i++) { if (!IsTool(buf[i])) gearOrHand = true; else if (i != HeldHotbarSlot(em, player)) tools = true; }
        // 가방상자 검수 2 s2: tools (other weapons, picks) are skipped too — said when some are there
        return gearOrHand ? $"가방의 {tool}을(를) 가져올 핫바 칸이 없음 — 남은 핫바 칸이 손에 든 물품{(tools ? ", 장비(투구·갑옷·반지·방패 등), 다른 무기·도구" : "과 장비(투구·갑옷·반지·방패 등)")}뿐이라 맞바꾸지 않음(핫바 칸 하나를 비우면 됨)" : null;
    }
private static int BagEmpty(DynamicBuffer<ContainedObjectsBuffer> buf, int end)
    {
        for (int i = 10; i < end; i++) if (buf[i].objectID == ObjectID.None) return i;
        return -1;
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
internal static bool CanHold(World server, Entity player, bool forMining, out string what, out string why, bool wall = true)
    {
        if (AIInventory.TryChosenHand(server, player, forMining, out int chosen, out what, out why, wall)) return chosen >= 0;
        why = "";
        int s = ChooseSlot(server, player, forMining, out what, wall);
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return s >= 0;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
        int end = MainEnd(em, player, buf.Length);
        bool working = s >= 0 && buf[s].objectID != ObjectID.None && !PlayerController.ItemIsBroken(buf[s].objectData);
        if (working) return true;
        int bt = BagTool(buf, end, forMining ? ObjectType.MiningPick : ObjectType.MeleeWeapon, wall);
        if (bt >= 0 && (s >= 0 || HotbarRoom(em, player, buf) >= 0)) { what = buf[bt].objectID.ToString(); return true; }
        if (s >= 0) return true;   // a broken tool in the hotbar, or an empty hand slot (bare hands)
        if (BagEmpty(buf, end) >= 0 && HotbarRoom(em, player, buf) >= 0) { what = "맨손"; return true; }
        what = "";
        if (bt >= 0) { string gearOnly = GearOnlyHotbar(em, player, buf, buf[bt].objectID.ToString()); if (gearOnly != null) { why = gearOnly; return false; } }
        why = $"{(forMining ? "곡괭이" : "무기")}가 없고 손 칸 10칸이 모두 차 있으며 가방에도 빈 칸이 없어 {(forMining ? "맨손으로도 캘" : "맨손으로도 칠")} 수 없음(가방이나 손 칸을 비우면 됨)";
        return false;
    }
internal static int HandSlot(World server, Entity player, bool forMining, out string what, out string swap, bool bareBeforeBroken = false, bool wall = true)
    {
        swap = "";
        if (AIInventory.TryChosenHand(server, player, forMining, out int chosen, out what, out string chosenWhy, wall)) { swap = chosenWhy; return chosen; }
        // 검수 1 s1: the chosen beam weapon left for a root / object is said with the hand taken instead (the fact went nowhere)
        string beamNote = !wall && chosenWhy == AIHandCapabilities.BeamNotForTarget(what) ? chosenWhy : "";
        int slot = DefaultHandSlot(server, player, forMining, out what, out swap, bareBeforeBroken, wall);
        if (beamNote != "") swap = swap == "" ? beamNote : beamNote + "; " + swap;
        return slot;
    }
private static int DefaultHandSlot(World server, Entity player, bool forMining, out string what, out string swap, bool bareBeforeBroken, bool wall)
    {
        swap = "";
        if (forMining && bareBeforeBroken) return PickupHandSlot(server, player, out what, out swap);
        if (!forMining) return WeaponSlotForAttack(server, player, out what, out swap);
        int s = ChooseSlot(server, player, true, out what, wall);
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return s;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player);
        int end = MainEnd(em, player, buf.Length);
        bool hotPick = s >= 0 && buf[s].objectID != ObjectID.None;
        if (hotPick && !PlayerController.ItemIsBroken(buf[s].objectData)) return s;
        int bag = BagTool(buf, end, ObjectType.MiningPick, wall);
        if (bag >= 0)
        {
            int hot = hotPick ? s : HotbarRoom(em, player, buf);
            if (hot >= 0)
            {
                var a = buf[hot]; var b = buf[bag];
                buf[hot] = b; buf[bag] = a;
                AIMaintenance.NoteSwap(hot, a, bag, b);
                what = b.objectID.ToString();
                swap = $"swapped {b.objectID} from bag slot {bag} into hotbar slot {hot} (moved {(a.objectID == ObjectID.None ? "nothing" : a.objectID.ToString())} to slot {bag})";
                AIPlayerSpikeMod.Log($"BODY: pick for mining: {swap}");
                return hot;
            }
        }
        if (s >= 0) return s;
        return FreeHand(em, player, buf, end, out what, out swap);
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
        var a = buf[h]; var b = buf[j];
        buf[h] = b; buf[j] = a;
        swap = $"moved {a.objectID} x{a.amount} from hotbar slot {h} into bag slot {j} for an empty hand";
        AIPlayerSpikeMod.Log($"BODY: {swap}");
        return h;
    }
internal static bool HasWorkingPick(World server, Entity player, out bool brokenOnly, bool wall = true)
    {
        brokenOnly = false;
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return false;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
        for (int i = 0; i < buf.Length; i++)
        {
            if (buf[i].objectID == ObjectID.None) continue;
            ObjectInfo info = PugDatabase.GetObjectInfo(buf[i].objectID, buf[i].variation);
            if (info == null || !AIHandCapabilities.MinesTarget(info.objectType.ToString(), buf[i].objectID.ToString(), wall)) continue;   // V6 3: a mining weapon mines too (walls only: 실기결함 1)
            if (!PlayerController.ItemIsBroken(buf[i].objectData)) return true;
            brokenOnly = true;
        }
        return false;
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
        buf[hot] = b; buf[bag] = a;
        AIMaintenance.NoteSwap(hot, a, bag, b);
        what = b.objectID.ToString();
        swap = $"swapped {b.objectID} from bag slot {bag} into hotbar slot {hot} (moved {(a.objectID == ObjectID.None ? "nothing" : a.objectID.ToString())} to slot {bag})";
        AIPlayerSpikeMod.Log($"SKILL 공격: {swap}");
        return hot;
    }
internal static int ObjectHitSlot(World server, Entity player, out string what, out string swap, out string beamFact, int keep = -1)
    {
        beamFact = "";
        int s; string beam;
        // 검수 2 n2: a beam weapon the swap would take (from the bag too) is not moved into the hotbar only to be put aside
        if (CanHold(server, player, false, out string would, out _) && Enum.TryParse(would, out ObjectID wouldId) && IsBeamWeapon(wouldId)) { beam = would; swap = ""; }
        else
        {
            s = WeaponSlotForAttack(server, player, out what, out swap, keep);
            if (s < 0 || !IsBeamWeapon(SlotItem(server, player, s, out _))) return s;
            beam = what;
        }
        s = HandSlot(server, player, true, out what, out string pickSwap, wall: false);
        if (!string.IsNullOrEmpty(pickSwap)) swap = string.IsNullOrEmpty(swap) ? pickSwap : swap + "; " + pickSwap;
        beamFact = AIHandCapabilities.BeamObjectText(beam, s >= 0 ? what : "");
        return s;
    }
internal static bool CanHitObject(World server, Entity player, out string what, out string why)
    {
        if (!CanHold(server, player, false, out what, out why)) return false;
        if (!Enum.TryParse(what, out ObjectID weapon) || !IsBeamWeapon(weapon)) return true;
        return CanHold(server, player, true, out what, out why, wall: false);
    }
internal static bool IsBeamWeapon(ObjectID id) { if (id == ObjectID.None) return false; var info = PugDatabase.GetObjectInfo(id, 0); return info != null && info.objectType == ObjectType.BeamWeapon; }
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

