// 기지 공용 상자 분류 정리 K1 · K2 (2026-11-15, work/2026-11/2026-11-15-상자분류정리/design.md 8-1 SORT): the Core rules of
// Core/AIChestSort.cs on made-up rows and the 18-chest base of the 2026-11-15 play (cause.md 2장 · (c)), the kgdump split when a
// dump is on this machine, and (K2) the wiring read from the sources: nothing the game runs calls the facts reader.
using System;
using System.Collections.Generic;
using System.IO;

public static class ChestSortTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "SORT " + what);

    // ---- the items of the scenes (name → group), stackable unless listed
    static readonly Dictionary<string, int> G = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["CopperOre"] = 1, ["TinOre"] = 1, ["IronOre"] = 1, ["CopperBar"] = 1, ["TinBar"] = 1, ["GoldOre"] = 1,
        ["WallDirt"] = 2, ["WallSand"] = 2, ["WallTurf"] = 2, ["WallMeadow"] = 2, ["WallStone"] = 2, ["WallClay"] = 2, ["Wood"] = 2, ["Plank"] = 2, ["WoodFence"] = 2,
        ["Fiber"] = 3, ["Slime"] = 3, ["ScrapPart"] = 3, ["AmberLarva"] = 3, ["OrangeJelly"] = 3,
        ["Mushroom"] = 4, ["HeartBerrySeed"] = 4, ["CarrockSeed"] = 4, ["GlowTulipSeed"] = 4, ["CookedMushroom"] = 4, ["HealingPotion"] = 4,
        ["CopperPickaxe"] = 5, ["TinSword"] = 5, ["WoodenHoe"] = 5, ["CopperHelm"] = 5, ["TinPickaxe"] = 5, ["CopperSword"] = 5,
        ["Torch"] = 6, ["WoodTable"] = 6, ["Bomb"] = 6, ["Trophy"] = 6, ["TallGrass"] = 6,
    };
    static readonly HashSet<string> Single = new HashSet<string>(StringComparer.Ordinal) { "CopperPickaxe", "TinSword", "WoodenHoe", "CopperHelm", "TinPickaxe", "CopperSword" };
    internal static int GroupOf(string item) => G.TryGetValue(item, out int g) ? g : 0;
    internal static int StackOf(string item) => Single.Contains(item) ? 1 : 9999;

    internal static SortChest C(string key, int x, int y, params (string item, int n)[] items)
    {
        var c = new SortChest { Key = key, X = x, Y = y, Slots = 18 };
        int used = 0;
        foreach (var (item, n) in items) { c.Items[item] = c.Has(item) + n; }
        foreach (var kv in c.Items) used += AIChestSort.Slots(kv.Value, StackOf(kv.Key));
        c.Free = 18 - used;
        return c;
    }
    internal static SortChest At(List<SortChest> l, int x, int y) => l.Find(c => c.X == x && c.Y == y);
    internal static string K(int x, int y) => $"chest:InventoryChest@{x},{y}";

    // 8-2: the end of the 2026-11-15 play — five chests by group (the LLM's / host's sorting), -2,0 mixed, second chests, 8 empty
    internal static List<SortChest> Base18()
    {
        var l = new List<SortChest>
        {
            C(K(-4, 1), -4, 1, ("WallDirt", 550), ("WallSand", 129), ("WallTurf", 71), ("WallMeadow", 8)),
            C(K(-5, -1), -5, -1, ("CopperPickaxe", 1), ("TinSword", 1), ("WoodenHoe", 1), ("CopperHelm", 1)),
            C(K(-3, 0), -3, 0, ("HeartBerrySeed", 6), ("CarrockSeed", 3), ("GlowTulipSeed", 2), ("ScrapPart", 4), ("Wood", 12)),
            C(K(2, -2), 2, -2, ("CopperOre", 40), ("TinOre", 12), ("CopperBar", 9), ("IronOre", 3)),
            C(K(-2, 0), -2, 0, ("Mushroom", 19), ("CookedMushroom", 2), ("Fiber", 2), ("Slime", 5), ("CopperOre", 3), ("Wood", 8)),
            C(K(4, 1), 4, 1, ("Slime", 30), ("AmberLarva", 2), ("OrangeJelly", 4)),
            C(K(3, 1), 3, 1, ("Torch", 20), ("WoodTable", 1), ("Bomb", 3)),
            C(K(5, 0), 5, 0, ("WallStone", 40), ("WallClay", 12), ("Fiber", 3)),
            C(K(4, 0), 4, 0, ("TinPickaxe", 1), ("CopperSword", 1), ("Trophy", 1)),
            C(K(5, 3), 5, 3, ("TinBar", 4), ("GoldOre", 6)),
        };
        foreach (var (x, y) in new[] { (-1, -3), (-4, 0), (-5, -2), (-5, -3), (-5, 1), (2, -3), (3, -1), (5, 1) }) l.Add(C(K(x, y), x, y));
        l.Find(c => c.X == 2 && c.Y == -2).NearStation = true;   // the furnace beside 2,-2
        return l;
    }

    public static void Run()
    {
        Groups();
        DumpSplit();
        Roles();
        Scope();
        Place();
        Ranks();
        ExpandAndText();
        SortPlan();
        RuleAndAudit();
    }

    // ---- 8-1 1: one of each kind
    static ItemFacts F(int type, string name = "", int tt = 0, bool seed = false, bool smeltIn = false, bool smeltOut = false, ulong tags = 0) =>
        new ItemFacts { Known = true, ObjectType = type, Name = name, TileType = tt, IsSeed = seed, SmeltIn = smeltIn, SmeltOut = smeltOut, Tags = tags, TagsKnown = tags != 0 };
    static void Groups()
    {
        var cases = new (ItemFacts f, int g, string what)[]
        {
            (F(101, "CopperBreastArmor"), 5, "armour 101"), (F(500, "TinSword"), 5, "melee weapon 500"), (F(603, "CopperMiningPick"), 5, "mining pick 603"),
            (F(1200, "WaterCan"), 5, "water can 1200"), (F(1250, "Seeder"), 5, "seeder 1250"), (F(1600, "Flute"), 5, "instrument 1600"), (F(605, "WoodFishingRod"), 5, "fishing rod 605 (gear first)"),
            (F(1100, "Mushroom"), 4, "Eatable"), (F(1100, "HealingPotion"), 4, "potion (Eatable)"), (F(800, "HeartBerrySeed", seed: true), 4, "seed (IsSeed, a placeable)"),
            (F(0, "Rock", tags: 1UL << ChestTags.Ore), 1, "tag Ore"),
            (F(0, "CopperOre"), 1, "name *Ore (no smelt / tag facts)"), (F(0, "TinBar"), 1, "name *Bar"),
            (F(800, "WallDirt", tt: 35), 2, "placeable tileType wall"), (F(800, "WoodFence", tt: 66), 2, "fence 66"), (F(800, "WoodBridge", tt: 65), 2, "bridge 65"),
            (F(0, "Wood"), 2, "name Wood"), (F(0, "CoralWoodPlank"), 2, "name *Plank"), (F(0, "X", tags: 1UL << ChestTags.Stone), 2, "NonUsable tag Stone"), (F(0, "X", tags: 1UL << ChestTags.Sand), 2, "NonUsable tag Sand"),
            (F(0, "Fiber"), 3, "NonUsable"), (F(1300, "AncientCoin"), 3, "Valuable"), (F(1400, "BossPart"), 3, "unique 1400"),
            (F(800, "Furnace"), 6, "station"), (F(800, "InventoryChest"), 6, "chest"), (F(800, "Torch"), 6, "torch"), (F(800, "Bomb"), 6, "bomb"),
            (F(1500, "Key"), 6, "KeyItem"), (F(800, "Trophy"), 6, "trophy"), (F(802, "PetDog"), 6, "pet 802"), (F(801, "Critter"), 6, "critter"),
        };
        int bad = 0; var miss = new List<string>();
        foreach (var (f, g, what) in cases) { int got = AIChestSort.Group(f); if (got != g) { bad++; miss.Add($"{what}: {got} (want {g})"); } }
        Check(bad == 0, $"1 groups: {cases.Length} kinds of items each in its group{(bad == 0 ? "" : " — " + string.Join("; ", miss))}");
        Check(AIChestSort.Group(new ItemFacts { Known = false, ObjectType = 0, Name = "CopperOre" }) == ChestGroup.None, "1 groups: facts not read → no group (0)");
        Check(ChestTags.Has(1UL << 11, ChestTags.Ore) && !ChestTags.Has(1UL << 11, ChestTags.Wood), "1 tags: the bit of ObjectCategoryTag (1 << tag)");
        GameSmelt();
    }

    // 검수 review-k12 A1: the game's own ProcessResources stations (kgdump 2026-11-10 canCraft + req + tt; Player.log SMELT catalog) —
    // Furnace (ores tt 129 → bars), TableSaw (Wood · CoralWood · GleamWood tt 131 → planks), EggIncubator (eggs NonUsable tt 0 →
    // cracked eggs CastingItem), GlassSmelter (Glass Piece, no input)
    static List<AIChestSort.ProcessRecipe> St(params (string output, string input, int tt)[] rs)
    {
        var l = new List<AIChestSort.ProcessRecipe>();
        foreach (var (o, i, tt) in rs) { var r = new AIChestSort.ProcessRecipe { Output = o }; if (i != null) r.Inputs.Add((i, tt)); l.Add(r); }
        return l;
    }
    static void GameSmelt()
    {
        var furnace = St(("CopperBar", "CopperOre", 129), ("TinBar", "TinOre", 129), ("IronBar", "IronOre", 129));
        var saw = St(("Plank", "Wood", 131), ("CoralWoodPlank", "CoralWood", 131), ("GleamWoodPlank", "GleamWood", 131));
        var eggs = St(("PetDogEggCracked", "PetDogEgg", 0), ("PetCatEggCracked", "PetCatEgg", 0));
        var glass = St(("GlassPiece", null, 0));
        var ins = new HashSet<string>(); var outs = new HashSet<string>();
        AIChestSort.SmeltSets(new List<IList<AIChestSort.ProcessRecipe>> { furnace, saw, eggs, glass }, ins, outs);
        Check(ins.SetEquals(new[] { "CopperOre", "TinOre", "IronOre" }) && outs.SetEquals(new[] { "CopperBar", "TinBar", "IronBar" }),
            $"1 A1 smelt facts: only the stations taking ore (tile 129) — in [{string.Join(",", ins)}], out [{string.Join(",", outs)}]; TableSaw, EggIncubator, GlassSmelter left out");
        // the facts the game side gives (AIChestSortFacts.Read with those sets): type, tile type, smelt facts; tags not known (no dump with tags yet)
        ItemFacts Game(string name, int type, int tt) => new ItemFacts { Known = true, Name = name, ObjectType = type, TileType = tt, SmeltIn = ins.Contains(name), SmeltOut = outs.Contains(name) };
        var real = new (ItemFacts f, int g)[]
        {
            (Game("CopperOre", 0, 129), 1), (Game("CopperBar", 0, 0), 1), (Game("Wood", 0, 131), 2), (Game("CoralWood", 0, 131), 2),
            (Game("Plank", 0, 0), 2), (Game("GleamWoodPlank", 0, 0), 2), (Game("PetDogEgg", 0, 0), 3), (Game("PetDogEggCracked", 602, 0), 5), (Game("GlassPiece", 0, 0), 3),
        };
        var bad = new List<string>(); foreach (var (f, g) in real) if (AIChestSort.Group(f) != g) bad.Add($"{f.Name} {AIChestSort.Group(f)} (want {g})");
        Check(bad.Count == 0, $"1 A1 the game's facts: ores / bars 광물, Wood · planks 블록, eggs 재료, cracked eggs 장비 (CastingItem), Glass 재료{(bad.Count == 0 ? "" : " — " + string.Join("; ", bad))}");
        // the Core order holds even with the wide facts (every ProcessResources station): wood and planks stay blocks, a tagged egg material
        var wood = Game("Wood", 0, 131); wood.SmeltIn = true; var plank = Game("Plank", 0, 0); plank.SmeltOut = true;
        var egg = Game("PetDogEgg", 0, 0); egg.SmeltIn = true; egg.Tags = 1UL << ChestTags.PetEgg; egg.TagsKnown = true;
        var woodTag = Game("X", 0, 131); woodTag.SmeltIn = true; woodTag.Tags = 1UL << ChestTags.Wood; woodTag.TagsKnown = true;
        Check(AIChestSort.Group(wood) == 2 && AIChestSort.Group(plank) == 2 && AIChestSort.Group(egg) == 3 && AIChestSort.Group(woodTag) == 2,
            "1 A1 the order: wood / plank (name or tag Wood) and a PetEgg-tagged egg before the smelt facts — never a mineral");
    }

    // ---- 8-1 2: every row of a kgdump (if one is on this machine) in a group, the six counts
    static readonly Dictionary<string, int> Types = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["NonUsable"] = 0, ["NonObtainable"] = 1, ["Helm"] = 100, ["BreastArmor"] = 101, ["PantsArmor"] = 102, ["Necklace"] = 103, ["Ring"] = 104, ["Offhand"] = 105, ["Bag"] = 106,
        ["Lantern"] = 107, ["Pouch"] = 108, ["MeleeWeapon"] = 500, ["RangeWeapon"] = 501, ["SummoningWeapon"] = 502, ["ThrowingWeapon"] = 503, ["Shovel"] = 600, ["Hoe"] = 601,
        ["CastingItem"] = 602, ["MiningPick"] = 603, ["PaintTool"] = 604, ["FishingRod"] = 605, ["BugNet"] = 606, ["Sledge"] = 607, ["RoofingTool"] = 608, ["DrillTool"] = 609,
        ["BeamWeapon"] = 610, ["PlaceablePrefab"] = 800, ["Critter"] = 801, ["Pet"] = 802, ["Creature"] = 900, ["Eatable"] = 1100, ["WaterCan"] = 1200, ["Bucket"] = 1201,
        ["Seeder"] = 1250, ["Valuable"] = 1300, ["UniqueCraftingComponent"] = 1400, ["KeyItem"] = 1500, ["Instrument"] = 1600, ["TrainingDummy"] = 1700, ["PlayerType"] = 6000,
    };
    public static string DumpPath()
    {
        string env = Environment.GetEnvironmentVariable("CHESTSORT_DUMP");
        if (!string.IsNullOrEmpty(env)) return env;
        string home = Environment.GetEnvironmentVariable("USERPROFILE") ?? "";
        return Path.Combine(home, "AppData", "LocalLow", "Pugstorm", "Core Keeper", "AIPlayers", "knowledge-dump.json");
    }
    // a dump row as the game side reads it: the type, the tile type, tags (dumps from K2 on), the English name without spaces for the
    // ObjectID name aid; a seed is tag Seed or (no tags in the dump) a placeable named '… Seed'. The dump has no CraftingType, so no smelt facts.
    static string DumpName(Dictionary<string, object> o) => (ExpJson.GetS(o, "en") ?? "").Replace(" ", "").Replace("'", "");
    // review-k12 A1 · C8: the smelt facts from the dump itself — every row with canCraft is a station, its recipes the outputs' req with
    // the inputs' tile type; SmeltSets keeps the stations taking ore (on the 2026-11-10 dump: Furnace, Smelter Kiln, Fury Forge only)
    static void DumpSmelt(List<object> objs, HashSet<string> ins, HashSet<string> outs)
    {
        var by = new Dictionary<int, Dictionary<string, object>>();
        foreach (var x in objs) if (x is Dictionary<string, object> o && (int)ExpJson.GetD(o, "var", 0) == 0) by[(int)ExpJson.GetD(o, "id", 0)] = o;
        var stations = new List<IList<AIChestSort.ProcessRecipe>>();
        foreach (var o in by.Values)
        {
            if (!o.TryGetValue("canCraft", out var cc) || !(cc is List<object> list)) continue;
            var st = new List<AIChestSort.ProcessRecipe>();
            foreach (var e in list)
            {
                if (!(e is List<object> row) || row.Count == 0 || !(row[0] is double oid) || !by.TryGetValue((int)oid, out var outRow)) continue;
                var r = new AIChestSort.ProcessRecipe { Output = DumpName(outRow) };
                if (outRow.TryGetValue("req", out var rq) && rq is List<object> reqs)
                    foreach (var q in reqs) if (q is List<object> qr && qr.Count > 0 && qr[0] is double iid && by.TryGetValue((int)iid, out var inRow)) r.Inputs.Add((DumpName(inRow), (int)ExpJson.GetD(inRow, "tt", 0)));
                st.Add(r);
            }
            stations.Add(st);
        }
        AIChestSort.SmeltSets(stations, ins, outs);
    }
    public static ItemFacts FromDump(Dictionary<string, object> o, out bool counted, HashSet<string> smeltIn = null, HashSet<string> smeltOut = null)
    {
        string type = ExpJson.GetS(o, "type"); string en = ExpJson.GetS(o, "en") ?? "";
        int t = type != null && Types.TryGetValue(type, out int v) ? v : -1;
        var f = new ItemFacts { Known = t >= 0, ObjectType = t, Name = en.Replace(" ", "").Replace("'", ""), TileType = (int)ExpJson.GetD(o, "tt", 0) };
        if (o.TryGetValue("tags", out var tl) && tl is List<object> tags) { f.TagsKnown = true; foreach (var x in tags) if (x is double d && d >= 0 && d < 64) f.Tags |= 1UL << (int)d; }
        f.IsSeed = f.TagsKnown ? ChestTags.Has(f.Tags, ChestTags.Seed) : t == 800 && en.EndsWith(" Seed", StringComparison.Ordinal);
        counted = (int)ExpJson.GetD(o, "var", 0) == 0 && en != "" && t != 900 && t != 1 && t != 6000;
        if (f.Name != "") { f.SmeltIn = smeltIn?.Contains(f.Name) == true; f.SmeltOut = smeltOut?.Contains(f.Name) == true; }
        return f;
    }
    static void DumpSplit()
    {
        string path = DumpPath();
        if (!File.Exists(path)) { Console.WriteLine($"  [SKIP] SORT 2 dump split: no kgdump at {path} (CHESTSORT_DUMP)"); return; }
        var d = ExpJson.Parse(File.ReadAllText(path)) as Dictionary<string, object>;
        var objs = d != null && d.TryGetValue("objects", out var ol) ? ol as List<object> : null;
        if (objs == null) { Check(false, $"2 dump split: {path} has no objects"); return; }
        var all = new int[ChestGroup.Count + 1]; var named = new int[ChestGroup.Count + 1]; bool tags = false; var none = new List<string>();
        var sIn = new HashSet<string>(); var sOut = new HashSet<string>(); DumpSmelt(objs, sIn, sOut);
        Console.WriteLine($"  [INFO] SORT 2 smelt facts from the dump's stations (ore input only): in {sIn.Count}, out {sOut.Count}");
        Check(sIn.Contains("CopperOre") && sOut.Contains("CopperBar") && !sIn.Contains("Wood") && !sOut.Contains("Plank") && !sIn.Contains("LoyalEgg"),
            "2 A1 the dump's own smelt facts: ore → bar stations only (no Wood, Plank, egg)");
        foreach (var x in objs)
        {
            if (!(x is Dictionary<string, object> o)) { all[0]++; continue; }
            var f = FromDump(o, out bool counted, sIn, sOut); tags |= f.TagsKnown;
            int g = AIChestSort.Group(f); all[g]++; if (counted) named[g]++;
            if (g == 0 && none.Count < 5) none.Add(ExpJson.GetS(o, "type") ?? "?");
        }
        string Line(int[] a) { var p = new List<string>(); for (int g = 1; g <= ChestGroup.Count; g++) p.Add($"{ChestGroup.Short(g)} {a[g]}"); return string.Join(" · ", p) + $" · 분류 안 됨 {a[0]}"; }
        Console.WriteLine($"  [INFO] SORT 2 dump {path} ({objs.Count} rows, tags {(tags ? "in it" : "not in it (a dump from before K2)")})");
        Console.WriteLine($"  [INFO] SORT 2 all rows: {Line(all)}");
        Console.WriteLine($"  [INFO] SORT 2 var 0, named, no creature / player / not obtainable: {Line(named)}");
        Check(all[0] == 0, $"2 dump split: every one of the {objs.Count} rows has a group (분류 안 됨 {all[0]}{(none.Count == 0 ? "" : ": " + string.Join(",", none))})");
        Check(named[1] > 0 && named[2] > 0 && named[3] > 0 && named[4] > 0 && named[5] > 0 && named[6] > 0, "2 dump split: each of the six groups has items");
    }

    // ---- 8-1 3..8: the roles
    static void Roles()
    {
        // 3 the bundle table
        Check(AIChestSort.Bundles(1) == null && AIChestSort.Bundles(0) == null, "3 bundles: k=1 → no sort");
        string B(int k) => string.Join(" ", Array.ConvertAll(AIChestSort.Bundles(k), b => "{" + string.Join("", b) + "}"));
        Check(B(2) == "{123} {456}" && B(3) == "{123} {4} {56}" && B(4) == "{13} {2} {4} {56}" && B(5) == "{1} {2} {36} {4} {5}" && B(6) == "{1} {2} {3} {4} {5} {6}",
            $"3 bundles: k=2 {B(2)} · 3 {B(3)} · 4 {B(4)} · 5 {B(5)} · 6 {B(6)}");
        var one = AIChestSort.Assign(new List<SortChest> { C("a", 0, 0, ("CopperOre", 3)) }, true, null, GroupOf, StackOf);
        Check(one != null && one.Assigned && !one.Roled, "3 k=1: assigned, no roles (nothing sorted)");

        // 4 k < 6: content majority, the empty chest, ties near the station → more slots → key
        var rows4 = new List<SortChest> { C("c1", 0, 0, ("Mushroom", 5), ("TinSword", 1), ("CopperHelm", 1)), C("c2", 1, 0, ("CopperOre", 4), ("Wood", 3)), C("c3", 2, 0) };
        var t4 = AIChestSort.Assign(rows4, true, null, GroupOf, StackOf);
        Check(t4.Label("c2") == "[광물·블록·재료]" && t4.Label("c1") == "[장비·설치물]" && t4.Label("c3") == "[음식]",
            $"4 k=3: ore+wood → {{광물·블록·재료}} {t4.Label("c2")}, sword + helm → {{장비·설치물}} {t4.Label("c1")} (2 gear slots beat 1 food slot), the empty chest → {t4.Label("c3")}");
        var tie = new List<SortChest> { C("b", 0, 0), C("a", 1, 0) };
        var tt = AIChestSort.Assign(tie, true, null, GroupOf, StackOf);
        Check(tt.Label("a") == "[광물·블록·재료]" && tt.Label("b") == "[음식·장비·설치물]", $"4 ties (both empty): key order a {tt.Label("a")}, b {tt.Label("b")}");
        var tieN = new List<SortChest> { C("a", 0, 0), C("b", 1, 0) }; tieN[1].NearStation = true;
        var tn = AIChestSort.Assign(tieN, true, null, GroupOf, StackOf);
        Check(tn.Label("b") == "[광물·블록·재료]", $"4 ties: the chest within 10 tiles of a station first for 광물·블록·재료 ({tn.Label("b")})");
        var tieS = new List<SortChest> { C("a", 0, 0), C("b", 1, 0) }; tieS[1].Slots = 36; tieS[1].Free = 36;
        var ts = AIChestSort.Assign(tieS, true, null, GroupOf, StackOf);
        Check(ts.Label("b") == "[광물·블록·재료]", $"4 ties: then the chest with more slots ({ts.Label("b")})");
        var again = AIChestSort.Assign(rows4, true, null, GroupOf, StackOf);
        bool same = true; foreach (var c in rows4) same &= again.Label(c.Key) == t4.Label(c.Key);
        Check(same, "4 deterministic: the same rows give the same roles");
        var seed = new List<SortChest> { C("c1", 0, 0, ("Mushroom", 5)), C("c2", 1, 0) }; seed[1].Live = false;
        Check(AIChestSort.Assign(seed, true, null, GroupOf, StackOf) == null && AIChestSort.Assign(rows4, false, null, GroupOf, StackOf) == null,
            "4 검수 B5: a Seed row (not Live) or a stale table → no roles made");

        // 5 k ≥ 6: the 18 chests
        var b18 = Base18(); var t18 = AIChestSort.Assign(b18, true, null, GroupOf, StackOf);
        string L(int x, int y) => t18.Label(At(b18, x, y).Key);
        Check(L(-4, 1) == "[블록]" && L(-5, -1) == "[장비]" && L(-3, 0) == "[음식]" && L(2, -2) == "[광물]" && L(4, 1) == "[재료]" && L(3, 1) == "[설치물]",
            $"5 k=18: the chests by group keep their group — -4,1 {L(-4, 1)} · -5,-1 {L(-5, -1)} · -3,0 {L(-3, 0)} · 2,-2 {L(2, -2)} · 4,1 {L(4, 1)} · 3,1 {L(3, 1)}");
        Check(L(5, 0) == "[블록2]" && L(4, 0) == "[장비2]" && L(5, 3) == "[광물2]", $"5 k=18: second chests by majority — 5,0 {L(5, 0)} · 4,0 {L(4, 0)} · 5,3 {L(5, 3)}");
        int spares = 0; foreach (var c in b18) if (t18.Spare(c.Key)) spares++;
        Check(L(-2, 0) == "여분" && spares == 9, $"5 k=18: the mixed -2,0 {L(-2, 0)} and the 8 empty chests are spares ({spares})");
        var b18s = Base18(); foreach (var c in b18s) c.Live = false;
        Check(AIChestSort.Assign(b18s, true, null, GroupOf, StackOf) == null, "5 k=18: Seed rows only → no roles");
        var prior = new ChestRoleTable(); prior.Of(K(2, -2)).Keep = true;
        var tk = AIChestSort.Assign(Base18(), true, prior, GroupOf, StackOf);
        Check(tk.Keep(K(2, -2)) && tk.Label(K(5, 3)) == "[광물]", $"5 keep: a kept chest stays kept and is not counted; the next mineral chest is first ({tk.Label(K(5, 3))})");

        // 6 a chest appears
        var ta = AIChestSort.Assign(Base18(), true, null, GroupOf, StackOf);
        var rowsA = Base18(); rowsA.Add(C("new", 6, 6));
        AIChestSort.OnAdded(ta, rowsA, "new", ChestGroup.Mineral, GroupOf, StackOf);
        Check(ta.Label("new") == "[광물3]" && ta.Label(K(2, -2)) == "[광물]", $"6 appears with the placing member's g → that group's next chest ({ta.Label("new")}), others as they were");
        AIChestSort.OnAdded(ta, rowsA, "new2", -1, GroupOf, StackOf);
        Check(ta.Spare("new2"), "6 k ≥ 6, no placing g → spare");
        var t3 = AIChestSort.Assign(rows4, true, null, GroupOf, StackOf);
        var rows3 = new List<SortChest>(rows4) { C("c4", 3, 0) };
        AIChestSort.OnAdded(t3, rows3, "c4", -1, GroupOf, StackOf);
        Check(t3.Label("c4") == "[재료]" && t3.Label("c2") == "[광물·블록]" && t3.Label("c1") == "[장비·설치물]",
            $"6 k < 6: the group taking the fewest slots in a bundle chest moves to the new one — c4 {t3.Label("c4")}, c2 {t3.Label("c2")}, c1 as it was");
        var t1 = AIChestSort.Assign(new List<SortChest> { C("a", 0, 0, ("CopperOre", 3)) }, true, null, GroupOf, StackOf);
        t1 = AIChestSort.OnAdded(t1, new List<SortChest> { C("a", 0, 0, ("CopperOre", 3)), C("b", 1, 0) }, "b", -1, GroupOf, StackOf);
        Check(t1.Label("a") == "[광물·블록·재료]" && t1.Label("b") == "[음식·장비·설치물]", "6 k 1 → 2: the roles are made then (k=2 bundles)");

        // 7 a chest goes
        var tr = AIChestSort.Assign(Base18(), true, null, GroupOf, StackOf);
        var left = Base18(); left.RemoveAll(c => c.Key == K(2, -2));
        AIChestSort.OnRemoved(tr, left, K(2, -2));
        Check(tr.Label(K(5, 3)) == "[광물]", $"7 goes: the second mineral chest becomes the first ({tr.Label(K(5, 3))})");
        left.RemoveAll(c => c.Key == K(5, 3)); AIChestSort.OnRemoved(tr, left, K(5, 3));
        Check(tr.Rank(K(-4, 1), ChestGroup.Mineral) == 1, $"7 goes, no mineral chest left: the pair 블록 first chest takes it ({tr.Label(K(-4, 1))})");
        var small = new List<SortChest> { C("m", 0, 0, ("CopperOre", 1)), C("s", 1, 0, ("Torch", 1)), C("f", 2, 0, ("Mushroom", 1)), C("g", 3, 0, ("TinSword", 1)), C("w", 4, 0, ("Fiber", 1)), C("x", 5, 0, ("Wood", 1)) };
        var tsm = AIChestSort.Assign(small, true, null, GroupOf, StackOf);
        var sl = new List<SortChest>(small); sl.RemoveAll(c => c.Key == "m" || c.Key == "x");
        tsm.Map.Remove("x"); sl.Add(C("e", 6, 0));
        AIChestSort.OnRemoved(tsm, sl, "m");
        Check(tsm.Label("e") == "[광물]", $"7 goes, no pair chest: a spare takes it (e {tsm.Label("e")})");
        var sm2 = new List<SortChest> { C("m", 0, 0, ("CopperOre", 1)), C("s", 1, 0, ("Torch", 1)), C("f", 2, 0, ("Mushroom", 1)), C("g", 3, 0, ("TinSword", 1)), C("w", 4, 0, ("Fiber", 1)), C("x", 5, 0, ("Wood", 1)) };
        var t2 = AIChestSort.Assign(sm2, true, null, GroupOf, StackOf);
        var l2 = new List<SortChest>(sm2); l2.RemoveAll(c => c.Key == "m" || c.Key == "x"); t2.Map.Remove("x");
        AIChestSort.OnRemoved(t2, l2, "m");
        Check(t2.Rank("s", ChestGroup.Mineral) == 1, $"7 goes, no pair, no spare: the 설치물 chest takes it ({t2.Label("s")})");

        // 8 steady: contents change, roles do not
        var st = AIChestSort.Assign(Base18(), true, null, GroupOf, StackOf);
        var before = new Dictionary<string, string>(); foreach (var c in Base18()) before[c.Key] = st.Label(c.Key);
        var moved = Base18();
        for (int i = 0; i < 5; i++) { At(moved, -2, 0).Items["CopperOre"] = 50 + i; At(moved, 2, -2).Items.Clear(); At(moved, -4, 1).Items["Mushroom"] = 30; }
        bool steady = true; foreach (var c in moved) steady &= st.Label(c.Key) == before[c.Key];
        Check(steady, "8 steady: putting in and taking out does not change any role (only Assign / OnAdded / OnRemoved / TakeSpare do)");
        bool took = AIChestSort.TakeSpare(st, K(-5, -2), ChestGroup.Mineral);
        Check(took && st.Label(K(-5, -2)) == "[광물3]" && !AIChestSort.TakeSpare(st, K(-4, 1), ChestGroup.Food), $"8 an empty spare given g is a change (→ {st.Label(K(-5, -2))}); a chest with a role is not a spare");
    }

    // ---- 8-1 9
    static void Scope()
    {
        Check(AIChestSort.ScopeOf(true, true, false) == ChestSortScope.Full && AIChestSort.ScopeOf(true, false, true) == ChestSortScope.CapOnly && AIChestSort.ScopeOf(true, false, false) == ChestSortScope.None,
            "9 scope: main base Full, outpost CapOnly, outside None");
        Check(AIChestSort.ScopeOf(false, true, false) == ChestSortScope.None && AIChestSort.ScopeOf(false, false, true) == ChestSortScope.None, "9 scope: not active → None everywhere");
    }

    // ---- 8-1 10..19 one more chest
    static ChestPlaceFacts PF(List<SortChest> chests, ChestRoleTable t, params ChestWant[] want) =>
        new ChestPlaceFacts { IsChest = true, InBase = true, TableLive = true, BaseId = "main", Count = 2, Chests = chests, Roles = t, Want = new List<ChestWant>(want) };
    internal static ChestWant W(string item, int n) => new ChestWant { Item = item, N = n, Group = GroupOf(item), Stack = StackOf(item) };
    // every chest seen full: no free slot and its stacks filled up
    static void FillStacks(SortChest c) { foreach (var k in new List<string>(c.Items.Keys)) { int s = StackOf(k); c.Items[k] = AIChestSort.Slots(c.Items[k], s) * s; } }
    internal static List<SortChest> Full(List<SortChest> l) { foreach (var c in l) { if (c.Empty) c.Items["Trophy"] = 1; c.Free = 0; FillStacks(c); } return l; }
    static void Place()
    {
        // 17a (design 3-1 HEAD 결정): the table not Live → pass, the count as asked, the CHEST-PASS words
        var seedRows = new List<SortChest> { C("s", 0, 0) }; seedRows[0].Live = false;
        var p1 = AIChestSort.PlaceAllowed(PF(seedRows, null, W("CopperOre", 3)));
        var fs = PF(Base18(), null, W("CopperOre", 3)); fs.TableLive = false; var p2 = AIChestSort.PlaceAllowed(fs);
        var fn = PF(null, null, W("CopperOre", 3)); var p3 = AIChestSort.PlaceAllowed(fn);
        var fc0 = PF(seedRows, null, W("CopperOre", 3)); fc0.Craft = true; var p4 = AIChestSort.PlaceAllowed(fc0);
        Check(p1.Allow && p1.Pass && !p1.Checked && p1.Count == 2 && p2.Allow && p2.Pass && p2.Count == 2 && p3.Allow && p3.Pass && p4.Allow && p4.Pass && AIChestSort.LaterPlaces(p1, 2) == null
              && p1.Log == "CHEST-PASS main: 상자 표를 아직 못 읽음 — 검사 없이 지나감",
            $"17a review-k12 A2: a Seed row only / the table stale / no rows (place and craft) → allowed unchecked, count 2 kept: '{p1.Log}'");
        // 검수 review-k12 A3: a want with no stack size given — a full chest holding the sword is no room (stack 1), so one chest may go
        var sw = new List<SortChest> { C("a", 0, 0, ("TinSword", 1)) }; sw[0].Free = 0;
        var pa = AIChestSort.PlaceAllowed(PF(sw, null, new ChestWant { Item = "TinSword", N = 1, Group = ChestGroup.Gear }));
        var pb = AIChestSort.PlaceAllowed(PF(sw, null, new ChestWant { Item = "TinSword", N = 1, Group = ChestGroup.Gear, Stack = 1 }));
        Check(pa.Allow && pa.Count == 1 && pb.Allow, $"review-k12 A3: Stack not given = 1 — a full chest with TinSword 1 is no room → one chest (not 'room 9998'): '{pa.Why}'");
        var wood0 = new List<SortChest> { C("w", 0, 0, ("Wood", 5)) }; wood0[0].Free = 0;
        var tw = new ChestRoleTable { Assigned = true }; tw.Of("w").R[ChestGroup.Block] = 1;
        var ew = AIChestSort.Expand(new StoreAsk { Item = "Wood", Named = "base" }, new List<StoreItem> { new StoreItem { Item = "Wood", N = 30, Group = 2 } }, wood0, tw, true, 0, 0);
        Check(ew.Status == ExpandStatus.NoRoom && ew.Steps.Count == 0, "review-k12 A3: Expand with no stack size given never counts room on a stack (Wood into a full chest holding Wood → NoRoom)");
        // 10 passing
        var notChest = AIChestSort.PlaceAllowed(new ChestPlaceFacts { IsChest = false, InBase = true, Count = 3 });
        var outside = AIChestSort.PlaceAllowed(new ChestPlaceFacts { IsChest = true, InBase = false, Count = 3 });
        Check(notChest.Allow && notChest.Count == 3 && !notChest.Checked && outside.Allow && outside.Count == 3 && !outside.Checked && AIChestSort.LaterPlaces(outside, 2) == null,
            "10 not a chest / outside every base: allowed, the count as asked, nothing judged");

        // 11 unclassified empty spares block; roled empty chests never block
        var b = Base18(); var t = AIChestSort.Assign(b, true, null, GroupOf, StackOf);
        var d = AIChestSort.PlaceAllowed(PF(b, t, W("CopperOre", 10)));
        Check(!d.Allow && d.Count == 0 && d.Empty == 8 && d.Assign == null && d.Group == -1 && d.Fact.SkipKind == ChestSkipKind.UnclassifiedRoom && d.Fact.FillPercent == 0
              && d.Why.StartsWith("place InventoryChest 건너뜀 — 여분(분류 없는) 상자 ", StringComparison.Ordinal),
            $"11 empty spares 8 → skipped (UnclassifiedRoom 0%): '{d.Why}'");
        var tAll = AIChestSort.Assign(b, true, null, GroupOf, StackOf); foreach (var c in b) if (tAll.Spare(c.Key)) AIChestSort.TakeSpare(tAll, c.Key, ChestGroup.Placeable);
        var d2 = AIChestSort.PlaceAllowed(PF(b, tAll, W("CopperOre", 10)));
        Check(d2.Allow && d2.Count == 1 && d2.Empty == 0, $"11 every chest has a role (even empty ones) → allowed (roled chests never block): '{d2.Why}'");
        var bk = new List<SortChest> { C("a", 0, 0, ("CopperOre", 9999)), C("e", 1, 0) }; foreach (var c in bk) c.Free = c.Empty ? 18 : 0;
        bk[0].Free = 0; var tkp = new ChestRoleTable { Assigned = true }; tkp.Of("a").R[1] = 1; tkp.Of("e").Keep = true;
        var dk = AIChestSort.PlaceAllowed(PF(bk, tkp, W("CopperOre", 10)));
        Check(dk.Allow && dk.Empty == 0, $"11 검수 B6: a kept empty chest is not an empty chest ({dk.Why})");

        // 12 a chest not seen
        var bu = Full(Base18()); var tu = AIChestSort.Assign(Base18(), true, null, GroupOf, StackOf); At(bu, 3, -1).Opened = false; At(bu, 3, -1).Items.Clear();
        var du = AIChestSort.PlaceAllowed(PF(bu, tu, W("CopperOre", 10)));
        Check(!du.Allow && du.Unknown == 1 && du.Why.Contains("못 본 상자 1개"), $"12 a chest not seen → skipped: '{du.Why}'");

        // 13 roled base 70% unclassified threshold: spares >= 70% (13/18) allow, < 70% (12/18) block; roled chests with room never block; kept ignored
        var bf = Full(Base18()); var tf = AIChestSort.Assign(Base18(), true, null, GroupOf, StackOf);
        var df = AIChestSort.PlaceAllowed(PF(bf, tf, W("CopperOre", 10)));
        Check(df.Allow && df.Count == 1 && df.Group == -1 && df.Why == "InventoryChest 1개 놓음 — 여유 있는 여분(분류 없는) 상자 없음(기준 70%)",
            $"13 all spares full → allowed, count 2 → {df.Count}, group -1: '{df.Why}'");
        At(bf, 5, 0).Free = 10;   // [블록2] is roled → never blocks
        var dr = AIChestSort.PlaceAllowed(PF(bf, tf, W("CopperOre", 10)));
        Check(dr.Allow && dr.Count == 1, $"13 roled chest ([블록2]) with room still allows: '{dr.Why}'");
        At(bf, -1, -3).Free = 6;  // 여분 12/18 = 66% < 70% → blocks
        var dBelow = AIChestSort.PlaceAllowed(PF(bf, tf));
        At(bf, -1, -3).Free = 5;  // 여분 13/18 = 72% >= 70% → allows
        var dAbove = AIChestSort.PlaceAllowed(PF(bf, tf));
        Check(!dBelow.Allow && dBelow.Fact.SkipKind == ChestSkipKind.UnclassifiedRoom && dBelow.Fact.FillPercent == 66
              && dAbove.Allow && dAbove.Count == 1,
            $"13 spare fill threshold 70%: 12/18 (66%) blocks, 13/18 (72%) allows ('{dBelow.Why}')");
        At(bf, -1, -3).Free = 10; tf.Of(K(-1, -3)).Keep = true;
        var dkr = AIChestSort.PlaceAllowed(PF(bf, tf));
        Check(dkr.Allow, "13 검수 B6: a kept spare's room is ignored");
        tf.Of(K(-1, -3)).Keep = false; At(bf, -1, -3).Free = 0;

        // 14 bag independence: WantOf utility stays intact; PlaceAllowed allows even with empty want
        var later = new List<ChestWant> { W("TinSword", 1) }; var bag = new List<ChestWant> { W("CopperOre", 5), W("CopperSword", 1) };
        var w1 = AIChestSort.WantOf(later, bag); var w2 = AIChestSort.WantOf(null, bag); var w3 = AIChestSort.WantOf(null, new List<ChestWant> { W("CopperSword", 1) });
        Check(w1.Count == 1 && w1[0].Item == "TinSword" && w2.Count == 1 && w2[0].Item == "CopperOre" && w3.Count == 0,
            "14 want: the later store steps first (gear too); else the bag without gear (검수 B7)");
        var dn = AIChestSort.PlaceAllowed(PF(Full(Base18()), tf, w3.ToArray()));
        Check(dn.Allow && dn.Count == 1, $"14 bag-independent: empty want with no spare < 70% still allows 1 chest: '{dn.Why}'");

        // 15 host and test command the same
        var fh = PF(Base18(), t, W("CopperOre", 10)); fh.Host = true; var dh = AIChestSort.PlaceAllowed(fh);
        var ft = PF(Base18(), t, W("CopperOre", 10)); ft.Test = true; var dt = AIChestSort.PlaceAllowed(ft);
        Check(!dh.Allow && dh.Why.StartsWith("호스트 요청 — place") && !dt.Allow && dt.Log.Contains("(test)"), $"15 host / test command: skipped the same; '{dh.Why}'");

        // 16 a base with no roles (outpost / k=1): 70% threshold across all non-keep chests, independent of bag/stack
        var nr = new List<SortChest> { C("a", 0, 0, ("CopperOre", 3)), C("b", 1, 0, ("Wood", 3)) };
        var dn1 = AIChestSort.PlaceAllowed(PF(nr, null, W("CopperOre", 3)));
        Check(!dn1.Allow && dn1.Why.Contains("이 기지 상자"), $"16 no roles, chests < 70% → skipped: '{dn1.Why}'");
        nr[0].Free = 6; nr[1].Free = 0;   // 12/18 = 66% < 70% → skipped
        var dn2 = AIChestSort.PlaceAllowed(PF(nr, null));
        nr[0].Free = 5;                   // 13/18 = 72% >= 70% → allowed (even with stack room and empty want)
        var dn3 = AIChestSort.PlaceAllowed(PF(nr, null));
        Check(!dn2.Allow && dn2.Fact.FillPercent == 66 && dn3.Allow && dn3.Count == 1 && dn3.Group == -1,
            $"16 no roles 70% threshold: 12/18 blocks, 13/18 allows independent of bag/stack ('{dn3.Why}')");
        var ne = new List<SortChest> { C("a", 0, 0, ("CopperOre", 3)), C("b", 1, 0) };
        Check(!AIChestSort.PlaceAllowed(PF(ne, null, W("CopperOre", 3))).Allow, "16 no roles, an empty chest → skipped");

        // 17 another member placing
        var board = new ChestPlacingBoard();
        Check(board.Begin("main", "Claude", 1, 0) && !board.Begin("main", "Gemini", 2, 1000), "17 one placing per base: the second member cannot begin");
        var fp = PF(Full(Base18()), tf, W("CopperOre", 10)); fp.Placing = board.Others("main", "Gemini", 1000);
        var dp = AIChestSort.PlaceAllowed(fp);
        Check(!dp.Allow && dp.Empty == 1 && dp.Fact.SkipKind == ChestSkipKind.OtherPlacing && dp.Why.Contains("다른 멤버가 이 기지에 상자 1개를 놓는 중"),
            $"17 검수 B8: the other's placing blocks placing in the same base → skipped: '{dp.Why}'");
        Check(board.Others("main", "Gemini", AIChestSort.PlacingMs + 1) == 0 && board.Begin("main", "Gemini", 2, AIChestSort.PlacingMs + 1), "17 after 60 s it is free");
        Check(board.Placed("main", "Gemini", AIChestSort.PlacingMs + 2) == 2 && board.Placed("main", "Gemini", AIChestSort.PlacingMs + 3) == -1, "17 the placed chest gets the placing g once");

        // 18 the craft ask
        var fc = PF(Full(Base18()), tf, W("CopperOre", 10)); fc.Craft = true; var dc = AIChestSort.PlaceAllowed(fc);
        Check(dc.Allow == df.Allow && dc.Count == df.Count && dc.Group == df.Group && dc.Log.StartsWith("CHEST-CRAFT-GO"), "18 craft: the same facts give the same answer");
        var fc2 = PF(Base18(), t, W("CopperOre", 10)); fc2.Craft = true; var dc2 = AIChestSort.PlaceAllowed(fc2);
        var lp = AIChestSort.LaterPlaces(dc2, 2); var lp2 = AIChestSort.LaterPlaces(dc, 2);
        Check(!dc2.Allow && dc2.Why.StartsWith("craft InventoryChest 건너뜀") && dc2.Why.EndsWith("뒤의 place InventoryChest도 건너뜀") && lp[0] == 0 && lp[1] == 0,
            $"18 craft skipped: share_craft, every later chest place passed over ({lp[0]},{lp[1]}); '{dc2.Why}'");
        Check(lp2[0] == 1 && lp2[1] == 0, "18 · 21 검수 B2: allowed → the first later place 1, the second passed over");

        // 19 the decision held
        var hold = new ChestPlaceHold(); object goal = new object(); int asked = 0;
        var h1 = hold.Ask(goal, () => { asked++; return df; });
        var h2 = hold.Ask(goal, () => { asked++; return dr; });
        Check(asked == 1 && ReferenceEquals(h1, h2) && hold.CountBack(goal, 2) == 1 && hold.CountBack(new object(), 2) == 2,
            "19 검수 B3: the same goal keeps its decision; the count put back is 1 (not the first 2); another goal gets its own");
    }

    // ---- 8-1 24 ranks
    static void Ranks()
    {
        var b = Base18(); var t = AIChestSort.Assign(b, true, null, GroupOf, StackOf);
        var o = AIChestSort.RoleOrder(b, t, ChestGroup.Mineral, "CopperOre", 9999, 0, 0);
        Check(o.Count > 0 && o[0].c.Key == K(2, -2) && o[0].rank == 0 && o[1].c.Key == K(5, 3) && o[1].rank == 1, $"24 rank 0 the mineral chest holding it, rank 1 the second mineral chest ({o[1].c.Key})");
        int r3 = o.FindIndex(x => x.rank == 3);
        Check(r3 == 2 && t.Spare(o[r3].c.Key) && o[r3].c.Empty, $"24 rank 3: the empty spare first ({o[r3].c.Key})");
        At(b, 2, -2).Free = 0; At(b, 2, -2).Items["CopperOre"] = 9999 * 4; At(b, 5, 3).Free = 0;
        foreach (var c in b) if (t.Spare(c.Key)) c.Free = 0;
        foreach (var c in b) FillStacks(c);
        foreach (var c in b) if (t.Spare(c.Key) && c.Empty) c.Items["Trophy"] = 1;
        var o2 = AIChestSort.RoleOrder(b, t, ChestGroup.Mineral, "CopperOre", 9999, 0, 0);
        Check(o2.Count > 0 && o2[0].rank == 4 && t.Rank(o2[0].c.Key, ChestGroup.Block) == 1, $"24 g and spares full → the pair (블록) chest, its first one ({o2[0].c.Key})");
        foreach (var c in b) if (t.Rank(c.Key, ChestGroup.Block) > 0) c.Free = 0;
        var o3 = AIChestSort.RoleOrder(b, t, ChestGroup.Mineral, "CopperOre", 9999, 0, 0);
        Check(o3.Count > 0 && o3[0].rank == 5 && t.Rank(o3[0].c.Key, ChestGroup.Placeable) == 1, $"24 then the rest, the 설치물 chest first ({o3[0].c.Key})");
        foreach (var c in b) c.Free = 0;
        Check(AIChestSort.RoleOrder(b, t, ChestGroup.Mineral, "CopperOre", 9999, 0, 0).Count == 0, "24 every chest full → none (stays in the bag)");
        var b2 = Base18(); var t2 = AIChestSort.Assign(b2, true, null, GroupOf, StackOf); t2.Of(K(2, -2)).Keep = true;
        Check(!AIChestSort.RoleOrder(b2, t2, ChestGroup.Mineral, "CopperOre", 9999, 0, 0).Exists(x => x.c.Key == K(2, -2)), "24 a kept chest is never picked");
        var o5 = AIChestSort.RoleOrder(Base18(), t2, ChestGroup.None, "Unknown", 9999, 0, 0);
        Check(o5.Count > 0 && o5.TrueForAll(x => x.rank == 5), "24 an item of no group: rank 5 only (the rest, 설치물 first)");
        var spare = Base18(); var ts = AIChestSort.Assign(spare, true, null, GroupOf, StackOf);
        var first = AIChestSort.RoleOrder(spare, ts, ChestGroup.Mineral, "CopperOre", 9999, 0, 0).Find(x => x.rank == 3);
        AIChestSort.TakeSpare(ts, first.c.Key, ChestGroup.Mineral);
        Check(ts.Label(first.c.Key) == "[광물3]", "24 a spare taken for an overflow becomes the group's next chest");
    }

    // ---- 8-1 26 · 30
    static List<StoreItem> Bag(Dictionary<string, int> bag)
    {
        var l = new List<StoreItem>(); int slot = 0;
        foreach (var kv in bag) l.Add(new StoreItem { Item = kv.Key, N = kv.Value, Stack = StackOf(kv.Key), Group = GroupOf(kv.Key), Slot = slot++ });
        return l;
    }
    static ExpandResult E(StoreAsk ask, Dictionary<string, int> bag, List<SortChest> chests, ChestRoleTable t) => AIChestSort.Expand(ask, Bag(bag), chests, t, true, 0, 0);
    static void ExpandAndText()
    {
        var b = Base18(); var t = AIChestSort.Assign(b, true, null, GroupOf, StackOf);
        var bag = new Dictionary<string, int> { ["CopperOre"] = 12, ["Wood"] = 30, ["Fiber"] = 5 };
        // named item, a chest named that is not its role chest
        var e1 = E(new StoreAsk { Item = "CopperOre", Count = 12, Named = "chest:-4,1", NamedKey = K(-4, 1) }, bag, b, t);
        Check(e1.Status == ExpandStatus.Ok && e1.Steps.Count == 1 && e1.Steps[0].Chest == K(2, -2) && e1.Steps[0].Count == 12 && !e1.Unchanged, "26 named item → its role chest");
        string tx = AIChestSort.RouteText(new List<ExpandResult> { e1 }, false);
        Check(tx == "store: 지목 chest:-4,1([블록]) 대신 용도 상자에 넣음 — CopperOre 12→[광물] 2,-2", $"30 RouteText: '{tx}'");
        string th = AIChestSort.RouteText(new List<ExpandResult> { e1 }, true);
        Check(th.StartsWith("store: 호스트 요청 — 지목 chest:-4,1"), $"30 host request marked: '{th}'");
        // the chest named is the role chest: not expanded, no event
        var e2 = E(new StoreAsk { Item = "CopperOre", Count = 12, Named = "chest:2,-2", NamedKey = K(2, -2) }, bag, b, t);
        Check(e2.Unchanged && AIChestSort.RouteText(new List<ExpandResult> { e2 }, false) == "", "26 one chest, one share, the chest named → not expanded, no event");
        // no item: every storable, each to its role chest; base and all into role chests → no event
        var e3 = E(new StoreAsk { Named = "base" }, bag, b, t);
        Check(e3.Steps.Count == 3 && e3.Steps[0].Chest == K(2, -2) && e3.Steps[1].Chest == K(-4, 1) && e3.Steps[2].Chest == K(4, 1),
            $"26 no item: one step per storable ({string.Join(", ", e3.Steps.ConvertAll(s => s.Item + "→" + s.Label))})");
        Check(e3.Steps.TrueForAll(s => s.Rank <= 2) && AIChestSort.RouteText(new List<ExpandResult> { e3 }, false) == "", "30 base, every item into a role chest → no event");
        // a slot named: that slot's item only, the slot on the step (검수 review2 B'2)
        var es = E(new StoreAsk { Slot = 1, Named = "base" }, bag, b, t);
        Check(es.Steps.Count == 1 && es.Steps[0].Item == "Wood" && es.Steps[0].Slot == 1, "26 slot named → that slot's item, the slot carried");
        // count split over two chests, keep on the last share
        var bs = Base18(); var tsp = AIChestSort.Assign(bs, true, null, GroupOf, StackOf);
        At(bs, 2, -2).Free = 0; At(bs, 2, -2).Items["CopperOre"] = 9999 * 4 + 9990;   // 9 more on its stack
        var e4 = E(new StoreAsk { Item = "CopperOre", Count = 12 }, bag, bs, tsp);
        int sum = 0; foreach (var s in e4.Steps) sum += s.Count;
        Check(e4.Steps.Count == 2 && e4.Steps[0].Count == 9 && e4.Steps[0].Chest == K(2, -2) && sum == 12, $"26 count=12 over two chests: shares {string.Join("+", e4.Steps.ConvertAll(s => s.Count))} = {sum}");
        var e5 = E(new StoreAsk { Item = "CopperOre", Keep = 2 }, bag, bs, tsp);
        Check(e5.Steps.Count == 2 && e5.Steps[0].Keep == -1 && e5.Steps[0].Count == 9 && e5.Steps[1].Keep == 2 && e5.Steps[1].Count == 0, "26 검수 B9: keep=2 only on the last share (the first count=9)");

        // 검수 review2 새1 ①: one spare and two groups overflowing — the spare is taken once (by the first), the second goes elsewhere
        var b1 = Base18(); var t1 = AIChestSort.Assign(b1, true, null, GroupOf, StackOf);
        foreach (var c in b1) if (c.Empty) c.Items["Trophy"] = 1;   // no empty chest …
        foreach (var c in b1) if (!(c.X == 5 && c.Y == 1)) c.Free = 0;   // … and every chest full but the spare 5,1
        At(b1, 5, 1).Items.Clear(); At(b1, 5, 1).Free = 18;
        foreach (var c in b1) if (c.Key != K(5, 1)) foreach (var it in new[] { "CopperBar", "Wood" }) c.Items.Remove(it);
        At(b1, 2, -2).Items["CopperOre"] = 9999 * 4; At(b1, -4, 1).Items["WallDirt"] = 9999 * 4;
        var r1 = E(new StoreAsk { Named = "base" }, new Dictionary<string, int> { ["CopperBar"] = 12, ["Wood"] = 30 }, b1, t1);
        var bar = r1.Steps.Find(s => s.Item == "CopperBar"); var wood = r1.Steps.Find(s => s.Item == "Wood");
        Check(bar != null && bar.Chest == K(5, 1) && bar.Rank == 3 && r1.RoleChanges.Count == 1 && r1.RoleChanges[0].key == K(5, 1) && r1.RoleChanges[0].g == ChestGroup.Mineral
              && wood != null && wood.Chest == K(5, 1) && wood.Rank == 4 && AIChestSort.RouteText(new List<ExpandResult> { r1 }, false).Contains("Wood 30→[광물3] 5,1(넘침)") && t1.Spare(K(5, 1)),
            $"26 검수 review2 새1: one spare, two overflowing groups → CopperBar takes 5,1 ({bar?.Label}), Wood then by the pair overflow (rank 4) into it, never as a spare ({(wood == null ? "left in the bag" : wood.Label + " rank " + wood.Rank)}); the caller's roles unchanged");
        // ①: one free slot, two items of the group → only one of them gets it
        var b2 = Base18(); var t2 = AIChestSort.Assign(b2, true, null, GroupOf, StackOf);
        foreach (var c in b2) { if (c.Empty) c.Items["Trophy"] = 1; c.Free = 0; }
        At(b2, -4, 1).Free = 1;
        var r2 = E(new StoreAsk { Named = "base" }, new Dictionary<string, int> { ["Plank"] = 5, ["WoodFence"] = 5 }, b2, t2);
        int into = r2.Steps.FindAll(s => s.Chest == K(-4, 1)).Count;
        Check(into == 1 && r2.Left.Count == 1, $"26 검수 review2 새1: one free slot in [블록] -4,1, two block items → one step into it ({into}), the other left in the bag ({string.Join(",", r2.Left.Keys)})");
        // ② count and keep both: bag 50, count 10, keep 5, [블록] room 6 then more → shares 6 + 4, the last with keep 5
        var b3 = Base18(); var t3 = AIChestSort.Assign(b3, true, null, GroupOf, StackOf);
        At(b3, -4, 1).Free = 0; At(b3, -4, 1).Items["Wood"] = 9999 - 6;
        var r3 = E(new StoreAsk { Item = "Wood", Count = 10, Keep = 5 }, new Dictionary<string, int> { ["Wood"] = 50 }, b3, t3);
        int sum3 = 0; foreach (var s in r3.Steps) sum3 += s.Count;
        Check(r3.Steps.Count == 2 && r3.Steps[0].Count == 6 && r3.Steps[1].Count == 4 && r3.Steps[1].Keep == 5 && sum3 == 10,
            $"26 검수 review2 새2: count=10 keep=5 (bag 50) → {string.Join(" + ", r3.Steps.ConvertAll(s => s.Count + (s.Keep >= 0 ? " keep " + s.Keep : "")))} (never more than 10)");
        var r3b = E(new StoreAsk { Item = "Wood", Count = 10, Keep = 45 }, new Dictionary<string, int> { ["Wood"] = 50 }, b3, t3);
        Check(r3b.Steps.Count == 1 && r3b.Steps[0].Count == 5 && r3b.Steps[0].Keep == 45, "26 검수 review2 새2: count=10 keep=45 (bag 50) → min(10, 50 − 45) = 5");
        // ③ nothing fits / no table / nothing to put → a stop, no step that could go into any chest (keep chests too)
        var b4 = Base18(); var t4 = AIChestSort.Assign(b4, true, null, GroupOf, StackOf); t4.Of(K(-2, 0)).Keep = true;
        foreach (var c in b4) if (c.Key != K(-2, 0)) { if (c.Empty) c.Items["Trophy"] = 1; c.Free = 0; }
        foreach (var c in b4) c.Items.Remove("CopperOre");
        At(b4, -2, 0).Free = 12;   // only the kept chest has room
        var r4 = E(new StoreAsk { Item = "CopperOre", Count = 12, Named = "chest:2,-2", NamedKey = K(2, -2) }, new Dictionary<string, int> { ["CopperOre"] = 12 }, b4, t4);
        Check(r4.Next == ExpandNext.Blocked && r4.Status == ExpandStatus.NoRoom && r4.Steps.Count == 0 && r4.Why.StartsWith("넣을 상자 없음"), $"26 검수 review2 새3: all full but the kept chest → blocked '{r4.Why}', no step");
        var r5 = AIChestSort.Expand(new StoreAsk { Named = "base" }, Bag(bag), b, t, false, 0, 0);
        var r5b = AIChestSort.Expand(new StoreAsk { Named = "base" }, Bag(bag), b, null, true, 0, 0);
        Check(r5.Next == ExpandNext.OldPath && r5.Status == ExpandStatus.NoTable && r5.Steps.Count == 0 && r5b.Status == ExpandStatus.NoTable && r5b.Next == ExpandNext.OldPath,
            $"26 review-k12 B2: the table stale / missing → the old path (not blocked) '{r5.Why}', no step");
        // review-k12 B1: a table whose roles are not made yet, a base with one chest (k=1, no roles) → no role made by Expand, the old path
        var one = new List<SortChest> { C("a", 0, 0) }; var t1c = AIChestSort.Assign(one, true, null, GroupOf, StackOf);
        var r7 = AIChestSort.Expand(new StoreAsk { Item = "CopperOre", Named = "base" }, Bag(bag), one, t1c, true, 0, 0);
        var two = new List<SortChest> { C("a", 0, 0), C("b", 1, 0) }; var r8 = AIChestSort.Expand(new StoreAsk { Named = "base" }, Bag(bag), two, new ChestRoleTable(), true, 0, 0);
        Check(r7.Status == ExpandStatus.NoRoles && r7.Next == ExpandNext.OldPath && r7.RoleChanges.Count == 0 && r8.Status == ExpandStatus.NoRoles && r8.RoleChanges.Count == 0 && r8.Steps.Count == 0,
            "26 review-k12 B1: one chest (k=1) / roles not made yet → NoRoles, the old path, no RoleChanges (the first roles are Assign's, once)");
        Check(e1.Next == ExpandNext.Run && e2.Next == ExpandNext.OldPath, "26 review-k12 B2: steps → run; one share into the chest named → the step as it was");
        var r6 = E(new StoreAsk { Item = "TinBar", Named = "base" }, bag, b, t);
        var r6b = E(new StoreAsk { Item = "Wood", Keep = 30, Named = "base" }, bag, b, t);
        Check(r6.Next == ExpandNext.Done && r6.Status == ExpandStatus.NothingToStore && r6b.Next == ExpandNext.Done, "26 검수 review2 새3: none of it in the bag / keep ≥ bag → done '넣을 것 없음'");

        // the 8-step cap
        var many = new Dictionary<string, int>();
        foreach (var n in new[] { "CopperOre", "TinOre", "IronOre", "Wood", "Plank", "Fiber", "Slime", "Mushroom", "Torch", "Bomb" }) many[n] = 3;
        var e6 = E(new StoreAsk { Named = "base" }, many, Base18(), t);
        Check(e6.Steps.Count == 8 && e6.Over.Count == 2, $"26 8 steps at most; {e6.Over.Count} items over");
        string t6 = AIChestSort.RouteText(new List<ExpandResult> { e6 }, false);
        Check(t6.Contains("외 2종은 이번에 넣지 않음") && t6.Length <= AIChestSort.RouteTextMax, $"30 over the cap in the line, ≤ 100: '{t6}'");
        // more than three told items → 외 n종; several stores of one plan → one line
        var ea = E(new StoreAsk { Item = "CopperOre", Count = 3, Named = "chest:-4,1", NamedKey = K(-4, 1) }, many, Base18(), t);
        var eb = E(new StoreAsk { Item = "Fiber", Count = 3, Named = "chest:-4,1", NamedKey = K(-4, 1) }, many, Base18(), t);
        var ec = E(new StoreAsk { Item = "Mushroom", Count = 3, Named = "chest:-4,1", NamedKey = K(-4, 1) }, many, Base18(), t);
        var ed = E(new StoreAsk { Item = "Torch", Count = 3, Named = "chest:-4,1", NamedKey = K(-4, 1) }, many, Base18(), t);
        string tm = AIChestSort.RouteText(new List<ExpandResult> { ea, eb, ec, ed }, false);
        Check(tm.Contains(" 외 ") && tm.Contains("CopperOre 3→[광물] 2,-2") && tm.Length <= AIChestSort.RouteTextMax && tm.Split(new[] { "store:" }, StringSplitOptions.None).Length == 2, $"30 four stores of one plan → one line, the items that fit and 외 n종: '{tm}'");
        // no group
        var eu = E(new StoreAsk { Item = "Xxx", Count = 3, Named = "base" }, new Dictionary<string, int> { ["Xxx"] = 3 }, Base18(), t);
        string tu = AIChestSort.RouteText(new List<ExpandResult> { eu }, false);
        Check(eu.Steps.Count == 1 && eu.Steps[0].Rank == 5 && t.Rank(eu.Steps[0].Chest, ChestGroup.Placeable) == 1 && tu.StartsWith("store: 분류 못 한 물건 — Xxx 3→[설치물]"), $"26 · 30 an item of no group → the 설치물 chest: '{tu}'");
        // a part fits, the rest stays
        var part = Base18(); foreach (var c in part) { if (c.Empty) c.Items["Trophy"] = 1; c.Free = 0; }
        foreach (var c in part) c.Items.Remove("Wood"); At(part, -4, 1).Items["Wood"] = 9999 - 10;
        var en = E(new StoreAsk { Item = "Wood", Count = 30, Named = "base" }, bag, part, t);
        string tl = AIChestSort.RouteText(new List<ExpandResult> { en }, false);
        Check(en.Status == ExpandStatus.Ok && en.Steps.Count == 1 && en.Steps[0].Count == 10 && en.Left["Wood"] == 20 && tl.Contains("넣을 곳 없어 가방에 둠 Wood 20"), $"26 · 30 a part fits → the rest stays in the bag: '{tl}'");
    }

    // ---- 8-1 31..35
    static void SortPlan()
    {
        var b = Base18(); var t = AIChestSort.Assign(b, true, null, GroupOf, StackOf);
        SortPlanFacts PF2(int bagFree) => new SortPlanFacts { Chests = b, Roles = t, GroupOf = GroupOf, StackOf = StackOf, BagFree = bagFree, Memo = new SortMemo() };
        var m = AIChestSort.Plan(PF2(20));
        Check(m.From == K(-2, 0) && m.Takes.Count == 6, $"31 the chest with the most misplaced slots first (-2,0, a spare: all 6 misplaced) → {m.From}, {m.Takes.Count} stacks");
        var to = new Dictionary<string, string>(); foreach (var x in m.Takes) to[x.Item] = x.To;
        Check(to["CopperOre"] == K(2, -2) && to["Mushroom"] == K(-3, 0) && to["Fiber"] == K(4, 1) && to["Wood"] == K(-4, 1), $"31 each to its role chest (CopperOre→{to["CopperOre"]})");
        var m2 = AIChestSort.Plan(PF2(6));
        Check(m2.Takes.Count == 4, $"31 bag free 6 − 2 → 4 stacks ({m2.Takes.Count})");
        Check(AIChestSort.Plan(PF2(2)).Takes.Count == 0 && AIChestSort.Plan(PF2(30)).Takes.Count <= AIChestSort.TripSlots, "31 bag free < 3 → nothing; 6 stacks at most");
        // the target has no room → not moved
        var bf = Base18(); var tf = AIChestSort.Assign(bf, true, null, GroupOf, StackOf);
        foreach (var c in bf) if (tf.Rank(c.Key, ChestGroup.Food) > 0) c.Free = 0;
        var mf = AIChestSort.Plan(new SortPlanFacts { Chests = bf, Roles = tf, GroupOf = GroupOf, StackOf = StackOf, BagFree = 20 });
        Check(!mf.Takes.Exists(x => x.Item == "CookedMushroom"), "31 no room in the food chests → CookedMushroom (no stack there) not taken");
        // 32 left out
        var f32 = PF2(20); f32.SkipChests.Add(K(-2, 0));
        var m32 = AIChestSort.Plan(f32);
        Check(m32.From != K(-2, 0) && m32.From != "", $"32 a chest another plan uses / with a take in flight / a host change → passed over (next {m32.From})");
        var f32b = PF2(20); f32b.SkipPairs.Add(K(-2, 0) + "|CopperOre");
        Check(!AIChestSort.Plan(f32b).Takes.Exists(x => x.Item == "CopperOre"), "32 an item with a deposit-for / backed share in that chest stays");
        var bk = Base18(); var tk = AIChestSort.Assign(bk, true, null, GroupOf, StackOf); tk.Of(K(-2, 0)).Keep = true;
        var mk = AIChestSort.Plan(new SortPlanFacts { Chests = bk, Roles = tk, GroupOf = GroupOf, StackOf = StackOf, BagFree = 20 });
        Check(mk.From != K(-2, 0) && !mk.Takes.Exists(x => x.To == K(-2, 0)), "32 a kept chest: nothing out of it, nothing into it");
        // 33 ping-pong
        var memo = new SortMemo(); memo.Note("CopperOre", K(-2, 0), 1000);
        var f33 = PF2(20); f33.Memo = memo; f33.NowMs = 1000 + 60_000;
        Check(!AIChestSort.Plan(f33).Takes.Exists(x => x.Item == "CopperOre"), "33 the same (item, chest) not taken again within 10 min");
        f33.NowMs = 1000 + AIChestSort.PingPongMs; Check(AIChestSort.Plan(f33).Takes.Exists(x => x.Item == "CopperOre"), "33 after 10 min it may be");
        // 34 the sorting of the LLM / host is not undone: no item of a chest's own group is ever picked
        bool undo = false; var bb = Base18(); var tb = AIChestSort.Assign(bb, true, null, GroupOf, StackOf);
        for (int i = 0; i < 10; i++)
        {
            var mv = AIChestSort.Plan(new SortPlanFacts { Chests = bb, Roles = tb, GroupOf = GroupOf, StackOf = StackOf, BagFree = 20 });
            if (mv.Takes.Count == 0) break;
            var src = bb.Find(c => c.Key == mv.From);
            foreach (var x in mv.Takes)
            {
                if (tb.Rank(mv.From, x.Group) > 0) undo = true;
                src.Items.Remove(x.Item); var dst = bb.Find(c => c.Key == x.To); dst.Items[x.Item] = dst.Has(x.Item) + x.N;
            }
        }
        var audit = AIChestSort.Audit(bb, tb, GroupOf, StackOf);
        Check(!undo && audit.Misplaced == 0, $"34 the 18 chests: sorting never takes a chest's own group; after the trips misplaced {audit.Misplaced}");
        // 35 the lease
        var lease = new SortLease();
        Check(lease.Try("main", "Claude", 0) && !lease.Try("main", "Gemini", 1000) && lease.Try("main", "Claude", 2000) && lease.Holder("main", 3000) == "Claude", "35 one sorter per base; the holder renews");
        Check(lease.Try("main", "Gemini", 2000 + AIChestSort.LeaseMs) && lease.Holder("main", 2000 + AIChestSort.LeaseMs) == "Gemini", "35 after 60 s another may take it");
    }

    // ---- 8-1 38 · 39
    static void RuleAndAudit()
    {
        var b = Base18(); var t = AIChestSort.Assign(b, true, null, GroupOf, StackOf);
        var a = AIChestSort.Audit(b, t, GroupOf, StackOf);
        // by hand: -3,0 ScrapPart + Wood = 2; -2,0 (spare) all 6; 5,0 Fiber 1; 4,0 Trophy 1 → 10
        Check(a.Chests == 18 && a.Empty == 8 && a.Misplaced == 10, $"38 audit: chests {a.Chests}, empty {a.Empty}, misplaced {a.Misplaced} (by hand 2 + 6 + 1 + 1 = 10)");
        // by hand per group: 광물 4+1+2=7, 블록 4+1+1+2=8, 재료 1+2+3+1=7, 음식 3+2=5, 장비 4+2=6, 설치물 3+1=4
        Check(a.ByRole[1] == 7 && a.ByRole[2] == 8 && a.ByRole[3] == 7 && a.ByRole[4] == 5 && a.ByRole[5] == 6 && a.ByRole[6] == 4,
            $"38 audit: slots by group {string.Join(",", a.ByRole)} (by hand 0,7,8,7,5,6,4)");
        string line = AIChestSort.AuditLine("main", a);
        Check(line == "SORT-AUDIT base=main chests=18 empty=8 unknown=0 misplaced=10 by_role=광물:7,블록:8,재료:7,음식:5,장비:6,설치:4", $"38 the line: {line}");
        var vHead = new ChestTeamView { Counted = true, Empty = 8, HostEvent = false };
        var vHost = new ChestTeamView { Counted = true, Empty = 8, HostEvent = true };
        Check(AIChestReport.Head(null) == "" && AIChestReport.Head(vHead) == "본 기지 상자: 빈 상자 8" && AIChestReport.Head(vHost) == "본 기지 상자: 빈 상자 8 · 호스트 요청 변경 있음",
            $"39 team.base head emits counts and host change signal only: '{AIChestReport.Head(vHost)}'");
    }

    // ---- K2: the facts reader read from the sources (nothing the game runs calls it; kgdump writes tags)
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    public static void RunWiring()
    {
        string facts = Src("AIChestSortFacts.cs"), kg = Src("AIKnowledge.cs"), chat = Src("AIPlayerSpikeMod.Chat.cs"), body = Src("AIBody.cs");
        int callers = 0; var who = new List<string>();
        foreach (var path in Directory.GetFiles(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(path); if (name == "AIChestSortFacts.cs" || name == "AIWFields.cs") continue;   // AIWFields: the W list names its static fields (text, not a call)
            string s = File.ReadAllText(path);
            if (s.Contains("AIChestSortFacts.")) { callers++; who.Add(name); }
        }
        // K3 (2026-11-15): the chest place check reads the facts too (AIShare.ChestSort.cs, behind ChestSortActive: SORT-K3 checks that file)
        // K5 (2026-11-16): the deposits and stores by the roles read them too (AIShare.StoreRoute.cs, behind ChestSortActive: SORT-K5 checks it)
        who.Sort(StringComparer.Ordinal);
        Check(callers == 3 && who[0] == "AIPlayerSpikeMod.Chat.cs" && who[1] == "AIShare.ChestSort.cs" && who[2] == "AIShare.StoreRoute.cs" && chat.Contains("case \"sort\":") && chat.Contains("AIChestSortFacts.Command(server, _serverPlayer, parts)"),
            $"K2 wiring: the facts reader is called only by the test command /ai sort, (K3) the chest check and (K5) the roled deposits and stores ({string.Join(", ", who)})");
        Check(body.Contains("\"sort\",") && body.IndexOf("\"sort\",", StringComparison.Ordinal) < body.IndexOf("internal static Entity HostEntity", StringComparison.Ordinal),
            "K2 wiring: sort is a test-only command (AIBody.TestCommands, behind testcmds.on)");
        Check(facts.Contains("ObjectCategoryTagsCD") && facts.Contains("AIChestSort.Group(") && facts.Contains("(int)ObjectCategoryTag.Ore != ChestTags.Ore"),
            "K2 facts: tags from the prefab, the group from Core, the tag numbers checked against the game's enum");
        Check(kg.Contains("o.Append(\",\\\"tags\\\":[\")") && kg.Contains("ObjectCategoryTagsCD"), "K2 kgdump: the prefab's tags as a list of tag numbers");
    }
}
