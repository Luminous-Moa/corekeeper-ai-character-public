// Inventory observations as values. The adapter reads the game; these rules never create inventory state.
using System;

public readonly struct InventoryStamp
{
    public readonly int Id, Variation, Aux, State, Version;
    public readonly bool Stackable;
    public InventoryStamp(int id, int variation, int aux, int state, int version, bool stackable)
    { Id = id; Variation = variation; Aux = aux; State = state; Version = version; Stackable = stackable; }
    public int Count => Id == 0 ? 0 : Stackable ? Math.Max(0, State) : 1;
    public bool SameObject(InventoryStamp other) => Id == other.Id && Variation == other.Variation && Aux == other.Aux;
    public bool Exact(InventoryStamp other) => SameObject(other) && State == other.State && Version == other.Version;
}

public sealed class InventorySwapProgress
{
    public readonly InventoryStamp BeforeFrom, BeforeTo;
    public bool Requested { get; private set; }
    public bool Observed { get; private set; }
    public InventorySwapProgress(InventoryStamp from, InventoryStamp to) { BeforeFrom = from; BeforeTo = to; }
    public bool MayRequest(InventoryStamp currentFrom, InventoryStamp currentTo) => !Requested && currentFrom.Exact(BeforeFrom) && currentTo.Exact(BeforeTo);
    public void RequestedOnce() { Requested = true; }
    public bool Observe(InventoryStamp from, InventoryStamp to)
    {
        Observed = Requested && from.Exact(BeforeTo) && to.Exact(BeforeFrom);
        return Observed;
    }
}

public static class AIInventoryRules
{
    // 전투 선택지정비 검수 고칠 것 4(b) / 재확인 R1: the hotbar slot a wielded bag weapon swaps into when the hotbar is full of
    // weapons and picks — the last slot that is not the chosen weapon, not the chosen pick, not the only working pick (-1 none)
    public static int WieldSwapSlot(int start, int hotbarEnd, int chosenWeapon, int chosenPick, int onlyPick)
    {
        for (int i = hotbarEnd - 1; i >= start; i--)
            if (i != chosenWeapon && i != chosenPick && i != onlyPick) return i;
        return -1;
    }
    // V6 6 (2026-11-10): the same last-slot rule with what must stay (the chosen weapon / pick, the only working pick, the
    // held item, gear): -1 when nothing may be swapped (the caller then does not swap and says so)
    public static int WieldSwapSlot(int start, int hotbarEnd, Func<int, bool> keep)
    {
        for (int i = hotbarEnd - 1; i >= start; i--)
            if (keep == null || !keep(i)) return i;
        return -1;
    }

    // requestedRemaining <= 0 means all available beyond reserve. A stack is a single chosen body operation.
    // 가방상자 실기3 결함 5 (S8c 8b, 2026-11-11): the upper LLM's places name a chest "chest:<ID>@x,y" (brief.md places), the
    // chest ids of the bag report "chest:x,y"; a store / take where is kept in the one form "chest:x,y" (the tile is the chest's
    // identity in the chest memory). Anything else is returned unchanged.
    public static string ChestWhere(string where)
    {
        if (where == null || !where.StartsWith("chest:", StringComparison.Ordinal)) return where;
        int at = where.IndexOf('@');
        if (at < 0) return where;
        var p = where.Substring(at + 1).Split(',');
        return p.Length == 2 && int.TryParse(p[0], System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out int x)
            && int.TryParse(p[1], System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out int y) ? $"chest:{x},{y}" : where;
    }
    public static int MoveCount(int available, int sourceCount, int requestedRemaining, int keep)
    {
        int movable = Math.Max(0, available - Math.Max(0, keep));
        if (requestedRemaining > 0) movable = Math.Min(movable, requestedRemaining);
        return Math.Min(Math.Max(0, sourceCount), movable);
    }

    // A processed MoveAmount is not a receipt. Both actual sides must agree on the same positive amount.
    public static int ObservedTransfer(InventoryStamp beforeSource, InventoryStamp afterSource, int beforeDestinationCount, int afterDestinationCount, int requested)
    {
        if (requested <= 0 || beforeSource.Id == 0) return 0;
        int remaining = afterSource.Id == 0 ? 0 : beforeSource.SameObject(afterSource) ? afterSource.Count : -1;
        if (remaining < 0) return 0;
        if (!beforeSource.Stackable && afterSource.Id != 0) return 0;
        int removed = beforeSource.Count - remaining;
        int added = afterDestinationCount - beforeDestinationCount;
        return removed > 0 && removed <= requested && removed == added ? removed : 0;
    }

    // HasBeenPickedUp means the move was queued, not consumed. The bound floor's actual decrease must agree with
    // the receiver's actual gain; disappearance/overflow cannot promote an unrelated or differently-sized gain.
    public static int ObservedDelivery(int sourceRemoved, int requested, bool uniqueFloorBound, bool pickupRequestedForRecipient, int floorRemoved, int receiverGain)
    {
        if (requested <= 0 || sourceRemoved != requested || !uniqueFloorBound || !pickupRequestedForRecipient || floorRemoved <= 0 || floorRemoved > requested || receiverGain != floorRemoved) return 0;
        return receiverGain;
    }

    // Allows opening a chest on an errand only when within reach and no dug placed-wall fill is pending.
    public static bool ErrandOpenNow(float dist, float reach, bool fillPending) => !fillPending && dist <= reach;
}

// 검수 고칠 것-3 (2026-11-09): the store / give destination step lists moves with a placeholder count 1. When the next step
// asks the amount the label says so instead of "1개"; when it goes straight to confirm (one item, a swap) "1개" is true.
public static class AIInventoryText
{
    public static string DestinationLabel(string label, bool quantityNext)
        => quantityNext && label != null ? label.Replace(") 1개, ", "), 수량은 다음 단계에서 고름, ") : label;
}
