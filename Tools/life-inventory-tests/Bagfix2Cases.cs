// 가방상자 실기결함 (2026-11-10, work/2026-11/2026-11-10-가방상자-실기/analysis.md): defects the live run showed.
// The player slots are the game's layout (RealLayout).
using Unity.Entities;
static partial class Program
{
    static void Bagfix2Cases()
    {
        // 1: the held LaserDrillTool (goal hold, t=594.6) was recorded as the chosen pick, and the root cut at (-35,23) swung it
        // for 80 s with no damage. A beam weapon mines walls only: a root / object takes the pick, the record stays for walls.
        var (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
        b[2] = Item(ObjectID.MiningPick); b[6] = Item(ObjectID.LaserDrillTool); Held(w, p, 6, b[6]); HoldDone(w, p, 6);
        bool rootHand = AIInventory.TryChosenHand(w, p, true, out int rootSlot, out _, out string rootWhy, wall: false);
        Check(!rootHand && rootSlot < 0 && rootWhy.Contains("광선"), "실기결함 1: a chosen LaserDrillTool is no hand for a root or an object (the default rule picks the pick) (" + rootHand + " " + rootSlot + " '" + rootWhy + "')");
        Check(AIInventory.TryChosenHand(w, p, true, out int wallSlot, out _, out _) && wallSlot == 6, "실기결함 1: the same record still mines walls (the root question does not forget it)");
        Check(AIHandCapabilities.MinesTarget("BeamWeapon", "LaserDrillTool", true) && !AIHandCapabilities.MinesTarget("BeamWeapon", "LaserDrillTool", false) && AIHandCapabilities.MinesTarget("MiningPick", "MiningPick", false), "실기결함 1: a beam weapon mines a wall, not a root; a pick both");
        // a chosen pick serves both
        (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
        b[3] = Item(ObjectID.MiningPick); Held(w, p, 3, b[3]); HoldDone(w, p, 3);
        Check(AIInventory.TryChosenHand(w, p, true, out int pickSlot, out _, out _, wall: false) && pickSlot == 3, "실기결함 1: a chosen pick is the hand for a root too");
    }
}
