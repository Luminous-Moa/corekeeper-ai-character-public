// Explicit tidy defaults, stash overrides and protected items.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BagTidyTests
{
    static PlanStep St(string d, string item, int n = 0, string countIs = null) { var s = new PlanStep(d, item, n); s.CountIs = countIs; return s; }
    static TidyItem On(string item, ShareKind k, int bag, int stash = AIBagStash.NoStash, int need = 0, int owed = 0, bool unknown = false)
        => new TidyItem { Item = item, Kind = k, Bag = bag, PlanNeed = need, Owed = owed, NeedUnknown = unknown, On = true, Stash = stash };
    static TidyItem Off(string item, ShareKind k, int bag, int need = 0, int owed = 0) => new TidyItem { Item = item, Kind = k, Bag = bag, PlanNeed = need, Owed = owed };
    static string Txt(List<TidyPut> l) => string.Join(",", l.ConvertAll(x => $"{x.Item}:{x.Put}/keep{x.Keep}"));
    static string Plan(params TidyItem[] items) => Txt(AIShareRules.TidyPlan(items.ToList(), null));

    public static void RunX1()
    {
        // 1. no 'always keep': the grave item, unique parts, key items and pets are Special (default 0: put when the LLM named none); a
        //    stash n keeps n; what the plan took out / still needs stays. Off: KeepAlways as before (Other: stays)
        Check(AIShareRules.IsSpecial("PlayerGrave", "PlaceablePrefab") && AIShareRules.IsSpecial("Shard", "UniqueCraftingComponent") && AIShareRules.IsSpecial("CaveGuardianKey", "KeyItem")
            && AIShareRules.IsSpecial("PetDog", "Pet") && !AIShareRules.IsSpecial("CopperOre", "NonUsable") && AIShareRules.KeepOn(ShareKind.Special) == 0,
            "X1-1 Special: grave item, UniqueCraftingComponent, KeyItem, Pet; default 0 (put)");
        Check(Plan(On("PlayerGrave", ShareKind.Special, 1), On("CaveGuardianKey", ShareKind.Special, 1, stash: 1), On("PetDog", ShareKind.Special, 2, need: 1)) == "PetDog:1/keep1,PlayerGrave:1/keep0"
            && Txt(AIShareRules.TidyPlan(new List<TidyItem> { Off("PlayerGrave", ShareKind.Other, 1) }, null)) == "",
            "X1-1 Special on: put unless named (stash 1 keeps the key) or the plan needs it; off: the grave item as Other stays (KeepAlways)");
        // 2. the on defaults: material, block 0; torch 0 (all in); seed, chest, bomb, Other 0 (가방 남김 기본값 2026-11-24: all in); food -1 (all stay, a cooked dish too); healing, station -1. Off: food 5, torch 10
        var bag = new[] { ("Wood", ShareKind.Material, 30), ("WallDirtBlock", ShareKind.Block, 12), ("Torch", ShareKind.Torch, 10), ("Mushroom", ShareKind.Food, 8), ("CookedSoup", ShareKind.Food, 4),
            ("BombPepperSeed", ShareKind.Seed, 14), ("Furnace", ShareKind.Station, 1), ("SmallBomb", ShareKind.Explosive, 3), ("WoodenChest", ShareKind.Chest, 2), ("StoneskinPotion", ShareKind.Other, 6), ("HealPotion", ShareKind.Healing, 2) };
        string on2 = Plan(bag.Select(b => On(b.Item1, b.Item2, b.Item3)).ToArray());
        string off2 = Txt(AIShareRules.TidyPlan(bag.Select(b => Off(b.Item1, b.Item2, b.Item3)).ToList(), null));
        Check(on2 == "BombPepperSeed:14/keep0,SmallBomb:3/keep0,StoneskinPotion:6/keep0,Torch:10/keep0,WallDirtBlock:12/keep0,Wood:30/keep0,WoodenChest:2/keep0" && off2 == "Mushroom:3/keep5,WallDirtBlock:12/keep0,Wood:30/keep0",
            $"X1-2 on: materials, blocks, torches, seeds, bombs, chests, effect potions (Other) in; food, healing, stations stay ({on2}); off: food over 5, torch ≤ 10 stays ({off2})");
        // 3. the stash wins over the defaults: true → 0, n → n kept, false → none put (also for a default-0 kind: torch, material, Special, 검수 M7)
        Check(Plan(On("BombPepperSeed", ShareKind.Seed, 14, stash: 0), On("StoneskinPotion", ShareKind.Other, 6, stash: 1), On("Torch", ShareKind.Torch, 10, stash: AIBagStash.AllStay),
                On("Wood", ShareKind.Material, 30, stash: 5), On("PlayerGrave", ShareKind.Special, 1, stash: AIBagStash.AllStay), On("CopperOre", ShareKind.Material, 4, stash: AIBagStash.AllStay))
            == "BombPepperSeed:14/keep0,StoneskinPotion:5/keep1,Wood:25/keep5",
            "X1-3 stash: true puts all, 1 keeps one, false keeps all (torch, material, grave item), n of a material keeps n");
        Check(AIBagStash.ValueOf(true, out int t3) && t3 == 0 && AIBagStash.ValueOf(false, out int f3) && f3 == AIBagStash.AllStay && AIBagStash.ValueOf(3.0, out int n3) && n3 == 3
            && !AIBagStash.ValueOf(-1.0, out _) && !AIBagStash.ValueOf(1.5, out _) && !AIBagStash.ValueOf(10000.0, out _) && !AIBagStash.ValueOf("3", out _)
            && AIBagStash.NameOk("BombPepperSeed") && !AIBagStash.NameOk("3Bomb") && !AIBagStash.NameOk("Bomb Seed") && !AIBagStash.NameOk(""),
            "X1-3 the answer's value: true / false / 0 … 9999 whole; a name of the ObjectID form");
        // 4. the stash never passes the guards: the plan's need (take out D-K5b, gather total, the walk's later use), owed, unknown cost
        Check(Plan(On("Furnace", ShareKind.Station, 1, stash: 0, need: 1), On("CopperBar", ShareKind.Material, 10, stash: 0, owed: 3), On("ScrapPart", ShareKind.Other, 8, stash: 0, unknown: true),
                On("Wood", ShareKind.Material, 30, stash: 0, need: 12)) == "CopperBar:7/keep3,Wood:18/keep12",
            "X1-4 stash true never passes the plan's need (Furnace for a later place, Wood 12), what is owed (deposited apart) or an unknown-cost use");
        // A plan's named keeps stay bound until the plan ends and are then carried for 60 minutes.
        var led = new AIBagStash();
        led.Set("llm:a#7", new Dictionary<string, int> { ["Torch"] = 5, ["BombPepperSeed"] = 0 }, "plan #7", 100f);
        bool early = led.KeepFor("Torch", "llm:a#7", 101f) == 5, middle = led.KeepFor("Torch", "llm:a#7", 900f) == 5, late = led.KeepFor("Torch", "llm:a#7", 3000f) == 5;
        bool otherPlan = led.KeepFor("Torch", "llm:a#9", 101f) == AIBagStash.NoStash;
        led.Add("llm:a#7", new Dictionary<string, int> { ["Torch"] = 2, ["Mushroom"] = 4 }, "ask #8", 200f);
        bool added = led.KeepFor("Torch", "llm:a#7", 201f) == 2 && led.KeepFor("Mushroom", "llm:a#7", 201f) == 4 && led.KeepFor("BombPepperSeed", "llm:a#7", 201f) == 0;
        led.PlanEnded("llm:a#7", 250f);   // 가방 남김 D5: carried (unbound from 250 for 60 min), not cleared
        bool ended = led.Count == 3 && led.KeepFor("Torch", "", 251f) == 2 && led.KeepFor("Torch", "llm:a#9", 251f) == 2 && led.KeepFor("Torch", "", 250f + AIBagStash.UnboundSeconds + 1f) == AIBagStash.NoStash;
        led.Add("", new Dictionary<string, int> { ["Furnace"] = 0 }, "hold #10", 300f);
        bool unbound = led.KeepFor("Furnace", "", 301f) == 0 && led.KeepFor("Furnace", "llm:a#11", 301f) == 0 && led.KeepFor("Furnace", "", 300f + AIBagStash.UnboundSeconds + 1f) == AIBagStash.NoStash;
        led.Add("", new Dictionary<string, int> { ["Old"] = 1 }, "hold", 0f);   // (재검수 5 사소-2: a hold's Add carries what runs — so before plan #12 is set)
        led.Set("llm:a#12", new Dictionary<string, int> { ["Wood"] = 3 }, "plan #12", 400f);
        bool replaced = led.KeepFor("Furnace", "", 401f) == 0 && led.KeepFor("Torch", "llm:a#12", 401f) == 2 && led.KeepFor("Wood", "llm:a#12", 401f) == 3;   // D5: a set without them keeps the carried names
        led.Expire(AIBagStash.UnboundSeconds + 10f);
        bool expired = !led.Named("Old", "", AIBagStash.UnboundSeconds + 10f) && led.Named("Wood", "llm:a#12", AIBagStash.UnboundSeconds + 10f);
        var many = new Dictionary<string, int>(); for (int i = 0; i < 40; i++) many["Item" + i.ToString("D2")] = 0;
        var over = led.Add("llm:a#12", many, "plan", 500f);
        Check(early && middle && late && otherPlan && added && ended && unbound && replaced && expired && led.Count == AIBagStash.MaxItems && over.Count == 11,
            $"X1-5 ledger: one plan's names for its duration ({early}/{middle}/{late}), not another plan's, keep adds, the plan's end carries its names (unbound 60 min, D5), a hold's names unbound 60 min — a set without them keeps them, {AIBagStash.MaxItems} at most: the oldest carried go first (over {over.Count})");
        // 6. food and Special of any variation are counted (검수 B8 · L4); the other kinds as before (variation 0) — the bag reader
        string sh = Src("AIShare.Tidy.cs");
        string bt = Src("AIShare.BagTidy.cs"); int tb = bt.IndexOf("private static Dictionary<ObjectID, int> TidyBag(World w, Entity p, bool on)", StringComparison.Ordinal);
        Check(tb > 0 && bt.IndexOf("if (x.variation != 0) { if (!on) continue; var k = KindOn(w, x.objectID, x.variation); if (k != ShareKind.Food && k != ShareKind.Special) continue; }", tb, StringComparison.Ordinal) > tb,
            "X1-6 wiring: the tidy's bag (TidySteps, TidyItems) counts food and Special of every variation with chest sorting active, variation 0 only off");
        Check(Plan(On("Torch", ShareKind.Torch, 10, need: 4)) == "Torch:6/keep4" &&
            Plan(On("Torch", ShareKind.Torch, 10, stash: 5)) == "Torch:5/keep5",
            "X1-6b explicit storage keeps torches needed later and respects a stash override");
        var explicitRows = Body(sh, "internal static List<PlanStep> TidySteps(");
        Check(explicitRows.Contains("keepCarried: true") && explicitRows.Contains("StashOn(") && !sh.Contains("ChestTidyItems("),
            "X1-7 explicit storage protects carried stations and applies stash settings without a separate forecast");
        Check(Plan(On("Furnace", ShareKind.Station, 2, stash: 0)) == "Furnace:2/keep0" && Plan(On("Furnace", ShareKind.Station, 2)) == "",
            "X1-7 a station the LLM names is a surplus (a chest place's want), not named it stays");
        // 8. off = the old table: an item without On reads Keep (food 5, torch 10) whatever the place; TidyPlan(bag, failed) is the old call
        var oldBag = new List<TidyItem> { Off("Wood", ShareKind.Material, 30, need: 4), Off("Carrot", ShareKind.Food, 8), Off("Torch", ShareKind.Torch, 12), Off("CopperBar", ShareKind.Material, 10, owed: 3) };
        string old = Txt(AIShareRules.TidyPlan(oldBag, null));
        Check(old == "Carrot:3/keep5,CopperBar:7/keep3,Torch:2/keep10,Wood:26/keep4"
            && (int)ShareKind.Other == 13 && (int)ShareKind.Special == 14,
            "X1-8 off: the old table at every place (" + old + "); the kinds before keep their numbers");
        Check(sh.Contains("on ? KindOn(w, kv.Key) : KindOf(w, kv.Key)") && sh.Contains("bool on = AITestSwitches.ChestSortActive;") && sh.Contains("if (on) StashOn(items, source);")
            && sh.Contains("if (AIShareRules.KeepAlways(n, PugDatabase.GetObjectInfo(id, 0)?.objectType.ToString())) return ShareKind.Other;   // 실기 1판 D5"),
            "X1-8 wiring: KindOf (KeepAlways) as before off, KindOn and the stash only with ChestSortActive");
    }
    static int Count(string s, string what) { int n = 0; for (int i = s.IndexOf(what, StringComparison.Ordinal); i >= 0; i = s.IndexOf(what, i + 1, StringComparison.Ordinal)) n++; return n; }
}
