// What a store that names no item puts in: every kind but gear, less what the plan needs, others' share, the lock and the refill walls.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BagTidyTests
{
    static PlanStep St(string d, string item, int n = 0, string countIs = null) { var s = new PlanStep(d, item, n); s.CountIs = countIs; return s; }
    static TidyItem On(string item, ShareKind k, int bag, int keep = 0, int need = 0, int owed = 0, bool unknown = false, int debt = 0)
        => new TidyItem { Item = item, Kind = k, Bag = bag, PlanNeed = need, Owed = owed, NeedUnknown = unknown, Lock = keep, DebtKeep = debt };
    static string Txt(List<TidyPut> l) => string.Join(",", l.ConvertAll(x => $"{x.Item}:{x.Put}/keep{x.Keep}"));
    static string Plan(params TidyItem[] items) => Txt(AIShareRules.TidyPlan(items.ToList(), null));

    public static void RunX1()
    {
        Check(AIShareRules.IsSpecial("PlayerGrave", "PlaceablePrefab") && AIShareRules.IsSpecial("Shard", "UniqueCraftingComponent") && AIShareRules.IsSpecial("CaveGuardianKey", "KeyItem")
            && AIShareRules.IsSpecial("PetDog", "Pet") && !AIShareRules.IsSpecial("CopperOre", "NonUsable") && (int)ShareKind.Other == 13 && (int)ShareKind.Special == 14,
            "X1-1 Special: grave item, UniqueCraftingComponent, KeyItem, Pet; the kinds keep their numbers");
        // nothing locked: every kind goes in whole, gear stays
        var kinds = ((ShareKind[])Enum.GetValues(typeof(ShareKind))).ToList();
        var stay = kinds.FindAll(k => AIShareRules.SurplusOf(On("X", k, 8)) == 0);
        Check(stay.SequenceEqual(new[] { ShareKind.Tool, ShareKind.Weapon, ShareKind.Armor, ShareKind.Accessory }) && kinds.All(k => stay.Contains(k) || AIShareRules.SurplusOf(On("X", k, 8)) == 8)
            && Plan(On("CookedSoup", ShareKind.Food, 7), On("HealPotion", ShareKind.Healing, 2), On("Furnace", ShareKind.Station, 1), On("WallDirtBlock", ShareKind.Block, 250), On("CopperSword", ShareKind.Tool, 1))
                == "CookedSoup:7/keep0,Furnace:1/keep0,HealPotion:2/keep0,WallDirtBlock:250/keep0",
            "X1-2 no lock: food, healing items, stations and 250 wall blocks go in whole; gear stays (" + string.Join(",", stay) + ")");
        // the lock: all stays, n stay
        Check(Plan(On("CookedSoup", ShareKind.Food, 7, keep: AIBagLock.All), On("WallDirtBlock", ShareKind.Block, 250, keep: 100), On("Torch", ShareKind.Torch, 5, keep: 10), On("Wood", ShareKind.Material, 30))
                == "WallDirtBlock:150/keep100,Wood:30/keep0"
            && AIShareRules.SurplusOf(On("CopperSword", ShareKind.Tool, 3, keep: 1)) == 0,
            "X1-3 the lock: all of it stays, 100 of 250 stay, a lock above the bag leaves nothing to put; gear is not put by a lock number");
        // the plan's need, others' share and the refill walls stay on top of the lock; an unknown need keeps all
        Check(Plan(On("Wood", ShareKind.Material, 30, keep: 5, need: 12, owed: 3), On("WallDirtBlock", ShareKind.Block, 50, keep: 10, debt: 4), On("ScrapPart", ShareKind.Other, 8, unknown: true),
                On("Torch", ShareKind.Torch, 10, need: 4), On("Slime", ShareKind.Material, 9, keep: 5, need: 4)) == "Torch:6/keep4,WallDirtBlock:36/keep14,Wood:10/keep20",
            "X1-4 the plan's need, others' share, the lock and the refill walls add up; an unknown need keeps all of it");
        var put = AIShareRules.TidyPlan(new List<TidyItem> { On("Wood", ShareKind.Material, 30, keep: 5, need: 2) }, null)[0];
        Check(put.Lock == 5 && put.Keep == 7 && put.KeepFrom(40) == 17 && AIShareRules.TidyPlan(new List<TidyItem> { On("Wood", ShareKind.Material, 30) }, new[] { "Wood" }).Count == 0,
            "X1-5 a put says which part of its keep is the lock; an item whose store failed in this plan is left out");
        string sh = Src("AIShare.Tidy.cs"), steps = Body(sh, "internal static List<PlanStep> TidySteps(");
        Check(steps.Contains("keepCarried: true") && !steps.Contains("ChestSortActive") && steps.Contains("res.AddRange(AIPlanner.UnusedSteps(") && !sh.Contains("ChestTidyItems("),
            "X1-6 a store of the bag leaves carried stations, reads one rule with chest sorting on and off, and adds the marked gear (UnusedSteps: none when off)");
    }
    static int Count(string s, string what) { int n = 0; for (int i = s.IndexOf(what, StringComparison.Ordinal); i >= 0; i = s.IndexOf(what, i + 1, StringComparison.Ordinal)) n++; return n; }
}
