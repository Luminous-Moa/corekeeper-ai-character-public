// 기지 자원 동기화 K5b N3 (사용자 결정, 2026-11-16, work/2026-11/2026-11-16-basestock-n3고침.md): the game side of 'an LLM store with no
// where whose item holds another's share goes only into a base chest, else it is held'. The rule is Core (Core/AIOwedStore.cs); the plan
// side is AIPlanner.OwedStore.cs. No new list or file: the owed ledger is the record (the deposit's own path, DepositSteps(true), puts it
// in later), and no new walk or chest pick: the base chest is the deposit's (DepositChestIn).
//   OwedStoreTurn   the step's turn (the base chest found when ToBaseChest; the split of a store naming no item — HEAD 결정 1)
//   OwedStoreRouted a step set into that base chest — its end is watched (OwedStoreEnded: not done → the item rests RestMs; Core OwedStoreBook)
//   OwedStoreHeld   the step's end words (AIOwedStore.HeldText)
//   OwedStoredBase  NoteStored's line: a confirmed store of the item into a base chest ends its rest
//   OwedHostStore   the host's '/ai goal 보관' with no where (HEAD 결정 2): into the base chest, else not started
// The item is read as the executor reads it (AIGoals.TryItemPublic: any case, the aliases — 검수 중-1). A check that fails once another's
// share is known holds (검수 하-4: never the old path, which may be a chest outside the bases).
// Off (craftscript.off: no ledger) or no owed for others in my bag: AsBefore, nothing read beyond the ledger, nothing logged.
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

public static partial class AIShare
{
    private static readonly OwedStoreBook _owedBook = new OwedStoreBook();

    // the step's turn. A named item (or the item of a named slot): Pick (spot: the base chest when ToBaseChest). No item and no slot (the
    // bag's storables, HEAD 결정 1): Split (split: the steps in its place, its held items) or Held (every owed item held, nothing else to store)
    internal static OwedStorePick OwedStoreTurn(World server, Entity player, PlanStep st, string kind, out ShareChestSpot spot, out bool rested, out OwedSplit split)
    {
        spot = null; rested = false; split = null;
        if (!AITestSwitches.CraftScript || st == null || server == null || st.Do != "store" || kind != null || !AIOwedStore.NoWhere(st.Where)) return OwedStorePick.AsBefore;
        bool owedKnown = false;
        try
        {
            string me = AIAgent.Cur.Name;
            if (!Registry.Owed(me).Exists(o => o.ForMember != "")) return OwedStorePick.AsBefore;   // no another's share in my bag: as before (nothing more read)
            owedKnown = true;
            bool noItem = string.IsNullOrEmpty(st.Item) || st.Item == "null" || st.Item == "none";
            ObjectID id = ObjectID.None;
            if (!noItem) { if (!AIGoals.TryItemPublic(st.Item, out id, out _)) return OwedStorePick.AsBefore; }   // 검수 중-1: as the executor reads it
            else if (st.Slot >= 0) { if (AIInventory.Read(server, player, st.Slot, out var sx)) id = sx.objectID; }   // a slot named: its item
            float3 p = AIBody.Pos(server, player); var b = AIShareBases.Standing(SharedBases(), p.x, p.z);   // the base I stand in, else the main base
            long now = NowMs;
            if (noItem && st.Slot < 0)
            {
                var bag = new List<OwedBagItem>(); var at = new Dictionary<ObjectID, OwedBagItem>();
                foreach (var s in AIBase.Storable(server, player, ObjectID.None))
                {
                    if (!at.TryGetValue(s.id, out var row)) { at[s.id] = row = new OwedBagItem { Item = s.id.ToString() }; bag.Add(row); }
                    row.Bag += s.amount;
                }
                foreach (var row in bag)
                {
                    row.OwedOthers = Registry.OwedForOthers(me, row.Item);
                    if (row.OwedOthers <= 0) continue;
                    row.OwedAll = Registry.OwedCount(me, row.Item); row.Rested = _owedBook.Rested(me, row.Item, now);
                    if (!row.Rested && Enum.TryParse(row.Item, out ObjectID rid)) row.BaseChest = DepositChestIn(server, player, rid, p.x, p.z, b)?.Key;
                }
                split = AIOwedStore.Split(true, st.Do, false, st.Where, st.Item, st.Slot, bag);
                return split == null ? OwedStorePick.AsBefore : split.Steps.Count == 0 ? OwedStorePick.Held : OwedStorePick.Split;
            }
            if (id == ObjectID.None) return OwedStorePick.AsBefore;
            string it = id.ToString();
            int others = Registry.OwedForOthers(me, it);
            if (others <= 0) return OwedStorePick.AsBefore;   // a store of my own only: as before
            int bagN = AIInventory.Available(server, player, id);
            rested = _owedBook.Rested(me, it, now);
            if (!rested && bagN > 0) spot = DepositChestIn(server, player, id, p.x, p.z, b);
            return AIOwedStore.Pick(new OwedStoreFacts { On = true, Do = st.Do, CodeStep = false, Where = st.Where, Item = it, Bag = bagN, OwedOthers = others, BaseChest = spot != null, Rested = rested });
        }
        catch (Exception e)
        {
            split = null; spot = null;
            if (!owedKnown) { AIPlayerSpikeMod.LogError("share: owed store check failed (as before)", e); return OwedStorePick.AsBefore; }
            AIPlayerSpikeMod.LogError($"OWED-STORE {AIAgent.Cur.Name}: the check of '{st.Text}' failed with another's share in the bag — held (never a chest outside the bases)", e);
            return OwedStorePick.Held;
        }
    }
    internal static void OwedStoreRouted(PlanStep st, string item) => _owedBook.Routed(AIAgent.Cur.Name, st, item);
    // merge-bs: a step N3 sent to a base chest (still watched)
    internal static bool OwedStoreIsRouted(PlanStep st) => _owedBook.IsRouted(AIAgent.Cur.Name, st);
    // merge-bs (HEAD 결정, 합칠 때 할 일 8 host): the host store N3 sent to a base chest that K5 finds no room for — held as N3 holds (the item
    // rests 10 min, the owed stays); the words for the host
    internal static string OwedHostBlocked(World server, Entity player, ObjectID item, int count, int keep, int slot)
    {
        string me = AIAgent.Cur.Name;
        _owedBook.Rest(me, item.ToString(), NowMs);
        string why = OwedStoreHeld(server, player, new PlanStep("store", item.ToString(), count, null, keep, slot), true, null);
        AIPlayerSpikeMod.Log($"OWED-STORE {me}: host store {item} — its base chest has no room by the table (K5: 넣을 상자 없음) — held, not started: {why}");
        return why;
    }
    // OnGoalEnded: a routed step ended — not done: its item rests (no walk to a base chest for it again within RestMs)
    internal static void OwedStoreEnded(PlanStep cur, bool done)
    {
        string me = AIAgent.Cur.Name;
        string item = _owedBook.Ended(me, cur, done, NowMs);
        if (item != null) AIPlayerSpikeMod.Log($"OWED-STORE {me}: the store of {item} into a base chest ended not done — no walk for it again for {AIOwedStore.RestMs / 60000} min (held; a store of it into a base chest ends the rest)");
    }
    // the held words: a named item (or slot) — its count and my part; a split — its held items; none known (a failed check) — the plain words
    internal static string OwedStoreHeld(World server, Entity player, PlanStep st, bool rested, OwedSplit split)
    {
        try
        {
            if (split != null) return AIOwedStore.HeldText(split.Held);
            ObjectID id = ObjectID.None;
            if (!string.IsNullOrEmpty(st.Item) && st.Item != "null" && st.Item != "none") { if (!AIGoals.TryItemPublic(st.Item, out id, out _)) id = ObjectID.None; }   // 검수 중-1
            else if (st.Slot >= 0 && AIInventory.Read(server, player, st.Slot, out var sx)) id = sx.objectID;
            if (id == ObjectID.None) return AIOwedStore.FailedText;
            string me = AIAgent.Cur.Name, it = id.ToString();
            int bag = AIInventory.Available(server, player, id), held = AIOwedStore.HeldCount(Registry.OwedCount(me, it), bag);
            return AIOwedStore.HeldText(it, held, AIOwedStore.OwnLeft(st.Count, st.Keep, bag, held), rested);
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("share: owed held words failed (the plain words)", e); return AIOwedStore.FailedText; }
    }
    // NoteStored (a confirmed store into a chest of a shared base): the item's rest ends
    private static void OwedStoredBase(string item) => _owedBook.Stored(AIAgent.Cur.Name, item);

    // HEAD 결정 2: the host's '/ai goal 보관 [item]' with no where — the same rule. Not this case: true, where untouched. ToBaseChest: true,
    // where = that base chest. Held, or a store naming no item with another's share among the bag (a goal cannot be split): false, why =
    // the words for the host (the owed stays)
    internal static bool OwedHostStore(World server, Entity player, ObjectID item, int count, int keep, int slot, ref string where, out string why)
    {
        why = null;
        if (!AIOwedStore.NoWhere(where)) return true;
        var st = new PlanStep("store", item == ObjectID.None ? null : item.ToString(), count, null, keep, slot);
        var pick = OwedStoreTurn(server, player, st, null, out var spot, out bool rested, out var split);   // never throws: a failed check after the owed is known is Held
        if (pick == OwedStorePick.AsBefore) return true;
        if (pick == OwedStorePick.ToBaseChest) { where = spot.Key; AIPlayerSpikeMod.Log($"OWED-STORE {AIAgent.Cur.Name}: host store '{st.Text}' — another's share: into the base chest {spot.Key}"); return true; }
        why = pick == OwedStorePick.Split ? AIOwedStore.HostSplitText(split) : OwedStoreHeld(server, player, st, rested, split);
        AIPlayerSpikeMod.Log($"OWED-STORE {AIAgent.Cur.Name}: host store '{st.Text}' not started — {why}");
        return false;
    }
}
