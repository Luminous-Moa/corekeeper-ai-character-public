public static partial class AIWayRules
{
    public const byte MapUnknown = 0;
    public const byte MapWalk = 1;
    public const byte MapBlocked = 2;

    // Callers pass seenTile with short-circuiting so AIMemory.SeenTile runs only when !seen && mapped == MapUnknown.
    public static bool IsCellKnown(bool seen, byte mapped, bool seenTile)
        => seen || mapped != MapUnknown || seenTile;

    // Out-of-view walk precheck before reading live tile layers (caller already verified IsCellKnown).
    public static bool OutOfViewWalkAllowed(byte mapped, bool passDoor, bool ownDoor)
        => (passDoor && !ownDoor) || mapped == MapWalk;

    // Delegates to AITunnelSearch.DoorTileCost without duplicating door cost rules.
    public static int DoorCost(bool seen, bool blockedNow, bool doorThere)
        => AITunnelSearch.DoorTileCost(seen, blockedNow, doorThere);

    // Walkable surface cost (rails are walkable ground => cost 1; destruction ban is separate).
    public static int WalkSurfaceCost(bool seen, bool passDoor, bool blockedNow, bool doorThere)
        => passDoor ? DoorCost(seen, blockedNow, doorThere) : (blockedNow ? -1 : 1);

    // Delegates to AIMapWhy.OpensStale, FillCaps.InBase, and AIFillCross.StaleCost.
    public static bool TryStaleOpen(byte staleWhy, FillCaps caps, int x, int y, out int cost)
    {
        if (caps != null && caps.StaleWhy && AIMapWhy.OpensStale(staleWhy) && !(caps.InBase != null && caps.InBase(x, y)))
        {
            cost = AIFillCross.StaleCost;
            return true;
        }
        cost = -1;
        return false;
    }

    // Delegates to AIPathBreak.ObjectTileCost, TileDamage, and Cost.
    public static int BreakCost(PathBreak kind, bool known, int hp, int red, int span, int damage, int planDamage, int rootDamage, int breakDamage)
    {
        if (kind == PathBreak.Object)
            return AIPathBreak.ObjectTileCost(known, hp, red, breakDamage, span);
        int d = AIPathBreak.TileDamage(kind, damage, planDamage, rootDamage, breakDamage);
        return AIPathBreak.Cost(known, hp, red, d);
    }
}
