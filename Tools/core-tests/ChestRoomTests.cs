// CHESTROOM: how many of the bag's slots of one item a chest takes (Core/AIChestRoom.cs) and the chest picks that count with it
// (AIShareClaims.Room, AIChestSort.Expand, AIStoreRoute.RoomFor · RoomOf, the base stock rows).
using System;
using System.Collections.Generic;

public static class ChestRoomTests
{
    const int Soup = 100;
    static void Check(bool ok, string what) => Program.Check(ok, "CHESTROOM " + what);
    static StackKey K(int variation, int aux = 0) => new StackKey(Soup, variation, aux);
    static List<StackPart> Parts(params (int variation, int n)[] slots)
    {
        var l = new List<StackPart>();
        foreach (var (variation, n) in slots) l.Add(new StackPart { Key = K(variation), N = n });
        return l;
    }
    static Dictionary<StackKey, int> On(params (int variation, int room)[] stacks)
    {
        var d = new Dictionary<StackKey, int>();
        foreach (var (variation, room) in stacks) d[K(variation)] = room;
        return d;
    }
    static int Fits(int free, Dictionary<StackKey, int> stacks, List<StackPart> parts, int stack = 9999) => AIChestRoom.Fits(free, stacks, parts, K(0), stack);

    public static void Run()
    {
        Counting();
        Putting();
        Rooms();
        Expanding();
    }

    static void Counting()
    {
        Check(Fits(0, On((2, 500)), Parts((1, 7))) == 0, "no empty slot and only another variation there → 0");
        Check(Fits(0, On((1, 3)), Parts((1, 7))) == 3, "the same variation there → what its stack still takes");
        Check(Fits(0, new Dictionary<StackKey, int> { [K(1, 9)] = 500 }, Parts((1, 7))) == 0, "another aux of the same variation does not stack");
        Check(Fits(1, On(), Parts((1, 7), (2, 4))) == 7, "one empty slot and two variations → the first one's");
        Check(Fits(0, On((2, 500)), Parts((1, 7), (2, 4))) == 0, "the first bag slot does not go in → 0, though the second would");
        Check(Fits(1, On((1, 2)), Parts((1, 7), (1, 3), (2, 4))) == 10, "two slots of one variation: the stack, then the rest of the slot the first one opened");
        Check(Fits(2, On(), Parts((0, 1), (0, 1), (0, 1)), stack: 1) == 2, "an item that does not stack takes a slot each");
        Check(Fits(0, On((0, 40)), Parts((0, 7))) == 40 && Fits(1, On(), new List<StackPart>()) == 9999, "all of the bag goes in → what is left of the plain stack is counted too");
        Check(Fits(3, On(), Parts((0, 9999), (0, 9999))) == AIShareClaims.RoomUnknown, "RoomUnknown at most");
    }

    static void Putting()
    {
        int free = 2; var stacks = On((1, 3));
        int used = AIChestRoom.Put(ref free, stacks, Parts((1, 7), (2, 4)), K(0), 9, 9999);
        Check(used == 2 && free == 0 && stacks[K(1)] == 9995 && stacks[K(2)] == 9997, "9 put: 3 on the stack and 4 in a new slot, then 2 of the next variation in another");
        free = 1; stacks = On((0, 5));
        used = AIChestRoom.Put(ref free, stacks, new List<StackPart>(), K(0), 6, 9999);
        Check(used == 1 && free == 0 && stacks[K(0)] == 9998, "beyond the parts: the plain stack");
        var rest = AIChestRoom.Skip(Parts((1, 7), (2, 4)), 9);
        Check(rest.Count == 1 && rest[0].Key.Equals(K(2)) && rest[0].N == 2 && AIChestRoom.Skip(Parts((1, 7)), 7).Count == 0, "Skip leaves what comes after the first n");
    }

    static void Rooms()
    {
        ShareChestSpot Spot(bool opened, Dictionary<StackKey, int> stacks) => new ShareChestSpot { Opened = opened, Free = 0, Slots = 18, HasItem = 9000, Stacks = stacks, Parts = Parts((1, 7)), Tail = K(0) };
        Check(AIShareClaims.Room(Spot(false, null), 9999) == AIShareClaims.RoomUnknown, "a chest not opened: RoomUnknown");
        Check(AIShareClaims.Room(Spot(true, On((2, 999))), 9999) == 0 && AIShareClaims.Room(Spot(true, null), 9999) == 999, "stacks known: by variation; not known: by the item's count");
        var rows = new List<SortChest> { new SortChest { Key = "a", X = 1, Y = 1, Free = 0, Stacks = On((1, 2)) }, new SortChest { Key = "b", X = 2, Y = 2, Opened = false } };
        rows[0].Items["Soup"] = 9997;
        Check(AIStoreRoute.RoomOf(rows, "chest:1,1", "Soup", 9999, Parts((1, 7)), K(0)) == 2 && AIStoreRoute.RoomOf(rows, "chest:9,9", "Soup", 9999) == 0
              && AIStoreRoute.RoomOf(rows, "chest:2,2", "Soup", 9999) == AIShareClaims.RoomUnknown
              && AIStoreRoute.RoomFor(rows, "chest:1,1", "Soup", 9999, 2, Parts((1, 7)), K(0)) && !AIStoreRoute.RoomFor(rows, "chest:1,1", "Soup", 9999, 3, Parts((1, 7)), K(0))
              && AIStoreRoute.RoomFor(rows, "chest:2,2", "Soup", 9999, 20000),
            "RoomOf: what the chest takes, 0 when it is not in the table, RoomUnknown when not seen; RoomFor asks it for a number");
        var read = new BoardChest { Key = "chest:Chest@1,1", X = 1, Y = 1, Opened = true, Stacks = On((1, 2)) };
        Check(ReferenceEquals(AIBaseStock.RowOf(read, 5).Stacks, read.Stacks), "the base stock row keeps what the read saw of the stacks");
    }

    static void Expanding()
    {
        // [음식] a full of another variation, then an empty [음식] chest
        SortChest Chest(string key, int x, int free, Dictionary<StackKey, int> stacks, int has)
        {
            var c = new SortChest { Key = key, X = x, Free = free, Stacks = stacks };
            if (has > 0) c.Items["Soup"] = has;
            return c;
        }
        var t = new ChestRoleTable { Assigned = true };
        t.Of("a").R[ChestGroup.Food] = 1; t.Of("b").R[ChestGroup.Food] = 2;
        StoreItem Slot(int slot, int variation, int n) => new StoreItem { Item = "Soup", N = n, Stack = 9999, Group = ChestGroup.Food, Slot = slot, Parts = Parts((variation, n)) };
        string Steps(ExpandResult r) => string.Join(" ", r.Steps.ConvertAll(s => s.Chest + ":" + s.Count));

        var full = new List<SortChest> { Chest("a", 1, 0, On((2, 500)), 9499), Chest("b", 2, 18, On(), 0) };
        var r1 = AIChestSort.Expand(new StoreAsk { Item = "Soup" }, new List<StoreItem> { Slot(3, 1, 7) }, full, t, true, 0, 0);
        Check(Steps(r1) == "b:7", "Expand passes over a chest full of another variation: " + Steps(r1));

        var part = new List<SortChest> { Chest("a", 1, 0, On((1, 2)), 9997), Chest("b", 2, 1, On(), 0) };
        var bag = new List<StoreItem> { Slot(3, 1, 7), Slot(4, 2, 4) };
        var r2 = AIChestSort.Expand(new StoreAsk { Item = "Soup" }, bag, part, t, true, 0, 0);
        Check(Steps(r2) == "a:2 b:5" && r2.Left.TryGetValue("Soup", out int left) && left == 4,
            "Expand goes on slot by slot: 2 onto a's stack, the slot's rest into b's one empty slot, the other variation left: " + Steps(r2));
        Check(part[1].Free == 1 && part[0].Stacks[K(1)] == 2 && bag[0].Parts.Count == 1 && bag[0].Parts[0].N == 7, "Expand changes neither the caller's rows nor its bag");

        var one = new List<SortChest> { Chest("b", 2, 1, On(), 0) };
        var sword = new StoreItem { Item = "TinSword", N = 1, Stack = 1, Group = ChestGroup.Food, Slot = 5, Parts = new List<StackPart> { new StackPart { Key = new StackKey(7), N = 1 } } };
        var r3 = AIChestSort.Expand(new StoreAsk(), new List<StoreItem> { Slot(3, 1, 7), sword }, one, t, true, 0, 0);
        Check(Steps(r3) == "b:7" && r3.Left.ContainsKey("TinSword"), "an earlier item's share takes the room of a later one in the same store");
    }
}
