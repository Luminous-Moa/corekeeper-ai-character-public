// 상자-후보-기지밖 (2026-11-25, work/2026-11/2026-11-25-기지밖상자-정체.md A · E, 사용자 결정): with chest sorting on, a store naming no chest
// offers no chest outside every world base (in view or remembered: AIChestSort.StoreChestOffered); a store naming a chest or an area is as
// asked; and the store goal's take / place lines and ChestTarget count 'a base chest with room' by the roles when they decide
// (AIChestSort.BaseRoomForStore over AIShare.StoreRoledChests' picks, the chest items left out). Off: as before (nothing new read).
using System;

public static partial class BagTidyTests
{
    public static void RunChestOutside()
    {
        // 1. the offer rule: on + no place named + outside every base → not offered; inside a base (main or outpost) → offered; a place named → as asked; off → always
        Check(!AIChestSort.StoreChestOffered(true, false, false), "CO-1 on, a store naming no chest, a chest outside every base → not offered (no store row, no walk)");
        Check(AIChestSort.StoreChestOffered(true, false, true), "CO-1 on, a chest inside a world base (the main base or an outpost) → offered as before");
        Check(AIChestSort.StoreChestOffered(true, true, false) && AIChestSort.StoreChestOffered(true, true, true), "CO-1 on, the store names a chest / an area → every chest as before (as asked)");
        Check(AIChestSort.StoreChestOffered(false, false, false) && AIChestSort.StoreChestOffered(false, false, true) && AIChestSort.StoreChestOffered(false, true, false),
            "CO-1 off: every chest offered as before");
        // 2. a named place: chest:x,y and area:x,y,s name one; none / "null" / base / base:area do not
        Check(AIChestSort.StoreNamesPlace("chest:-109,76", false) && AIChestSort.StoreNamesPlace("area:-120,60,20", false),
            "CO-2 chest:x,y and area:… name a place (the chest outside a base the host named is not filtered)");
        Check(!AIChestSort.StoreNamesPlace(null, false) && !AIChestSort.StoreNamesPlace("", false) && !AIChestSort.StoreNamesPlace("null", false)
              && !AIChestSort.StoreNamesPlace("base", true) && !AIChestSort.StoreNamesPlace("base:area:-90,20,30", true),
            "CO-2 none / null / base / base:area name no chest (the filter applies)");
        // 3. the room rule: on + roles deciding → a role pick for a storable item; else the old count; off → the old count
        Check(!AIChestSort.BaseRoomForStore(true, true, 0, true),
            "CO-3 on, roles deciding, no role chest takes any storable item (e.g. only a chest no role pick takes them) → no room, though the old count saw free slots → the take / place / make lines may come");
        Check(AIChestSort.BaseRoomForStore(true, true, 2, false), "CO-3 on, roles deciding, a role chest takes one → room (no take / place / make)");
        Check(AIChestSort.BaseRoomForStore(true, false, 0, true) && !AIChestSort.BaseRoomForStore(true, false, 0, false), "CO-3 on, the roles not deciding (not sorted / table not Live) → the old count");
        Check(AIChestSort.BaseRoomForStore(false, true, 0, true) && !AIChestSort.BaseRoomForStore(false, true, 5, false), "CO-3 off → the old count, whatever the roles say");

        // 4. wiring (AIBase.cs): both loops of the store goal filter behind sortOn; the two lines and ChestTarget read BaseRoomForStore; off reads nothing new
        string b = Src("AIBase.cs").Replace("\r\n", "\n");
        int store = b.IndexOf("        if (g.kind == GoalKind.Store)\n", StringComparison.Ordinal);
        int end = b.IndexOf("// take crafting materials the preparation path is missing", store < 0 ? 0 : store, StringComparison.Ordinal);
        string sb = store >= 0 && end > store ? b.Substring(store, end - store) : "";
        // 기지 선택 검수 중요 1: the per-chest filter is AIBase.StoreChestFor (the picked base, then this rule, then PrepStoreOk; ErrandScene BP-8 runs it)
        const string filter = "if (!StoreChestFor(server, g, m, sortOn, namedWhere)) continue;";
        Check(sb != "" && Count(sb, filter) == 2
              && b.Contains("        if (sortOn && !AIChestSort.StoreChestOffered(true, namedWhere, InWorldBase(m.tile))) return false;\n")
              && sb.Contains("bool sortOn = AITestSwitches.ChestSortActive;")
              && sb.Contains("bool namedWhere = sortOn && AIChestSort.StoreNamesPlace(g.where, AIInventory.IsBaseWhere(g.where));"),
            "CO-4 the store goal's in-view loop and remembered-walk loop both skip a chest outside every base (on only; the place read only when on)");
        int walk = sb.IndexOf("foreach (var m in NearestFirst(KnownChests(), pos))", StringComparison.Ordinal);
        Check(walk > 0 && sb.IndexOf(filter, walk, StringComparison.Ordinal) > walk && sb.IndexOf(filter, walk, StringComparison.Ordinal) < sb.IndexOf("MayStoreKnownChest(server, player, m, bag, inView)) continue;", walk, StringComparison.Ordinal),
            "CO-4 the walk loop filters before the room check and the route search (no route is searched for an outside chest)");
        Check(Count(sb, "!BaseRoom()") == 2 && !sb.Contains("!BaseChests().Exists(m2 =>")
              && sb.Contains("bool BaseRoom() => baseRoom ??= BaseRoomForStore(server, player, bag, g.where, () => StoreRoomChests(g.where).Exists(m2 => !S.chestRoutes.Recent(m2.tile.x, m2.tile.y, Time.realtimeSinceStartup) && MayStoreKnownChest(server, player, m2, bag, inView)));"),
            "CO-4 the place line and the take line read one BaseRoom (the old count as its fallback, word for word)");
        string ct = Body(b, "public static ObjectID ChestTarget(World server, Entity player)");
        Check(ct.Contains("if (BaseRoomForStore(server, player, storable, AIBrain.Goal.where, () => StoreRoomChests(AIBrain.Goal.where).Exists(c => S.chestRoutes.MayHaveRoom(c.tile.x, c.tile.y, c.openedUnix, c.free, nowR)))) return ObjectID.None;"),
            "CO-4 ChestTarget's room is BaseRoomForStore (its old MayHaveRoom count as the fallback)");
        string br = Body(b, "static bool BaseRoomForStore(World server, Entity player, List<(int slot, ObjectID id, int amount)> bag, string where, Func<bool> old)");
        Check(br.Contains("if (!AITestSwitches.ChestSortActive || AIChestSort.StoreNamesPlace(where, AIInventory.IsBaseWhere(where))) return old();") && br.Contains("!IsChestItem(server, x.id)") && br.Contains("if (items.Count == 0) return old();")
              // base 통일: the base words read the main base's roles, not deciding there → the old count (ErrandScene BU-5)
              && br.Contains("bool decides = baseWord ? AIShare.StoreRoledChestsMain(server, player, items, out var picks) : AIShare.StoreRoledChests(server, player, items, out picks);")
              && br.Contains("if (decides) return AIChestSort.BaseRoomForStore(true, true, picks.Count, false);\n        if (baseWord) return old();")
              // ⑥: the base I stand in not deciding — the old count first (검수 중요 1), then a main-base role chest that takes something is room
              && br.Contains("if (old()) return true;\n        return AIShare.StoreRoledChestsMain(server, player, items, out var mainPicks) && mainPicks.Count > 0;"),
            "CO-4 BaseRoomForStore: off → the old count first (nothing else read); the chest items left out; the roles' picks when they decide");
        Check(b.Contains("static bool InWorldBase(int2 tile) => Bases().InAnyBase(tile.x, tile.y, StandRadius);")
              && b.Contains("public static List<ChestMem> BaseChests() => Bases().InBases("),
            "CO-4 'inside a base' is BaseChests' rule (the world's bases: main + outposts, StandRadius)");
        // the memory and the take paths untouched: Observe still remembers every chest; the material take loop has no base filter
        string mat = b.Substring(end < 0 ? 0 : end, Math.Min(1500, Math.Max(0, b.Length - Math.Max(0, end))));
        Check(!mat.Contains("StoreChestOffered") && !mat.Contains("InWorldBase"), "CO-4 the material take from remembered chests is as before (outside chests still taken from)");
    }
}
