// 희귀 자연 채집물 위치 기억 (2026-11-23; design work/2026-11/2026-11-23-희귀채집물/design.md 3.0-3.2, 3.5-1): the Core
// rules of Assets/AIPlayerSpike/Scripts/Core/AIRareFinds.cs — the target kinds from their names, the base tile, a find
// remembered / seen again / forgotten after two misses in view, memory.json's arrays (order, an old file, the tail a file
// without finds never gets), the natural rule, and the cost of the id filter the scan runs on every object.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Unity.Mathematics;

public static class RareFindsTests
{
    static void C(bool ok, string what) => Program.Check(ok, what);

    // the game's numbers of the 13 names (graph.json build 26332184)
    static readonly Dictionary<string, int> GameIds = new Dictionary<string, int>
    {
        ["GiantMushroom"] = 5501, ["AncientFeather"] = 5616, ["SeaShell"] = 5837, ["ScarabWingcover"] = 5878, ["AmberBoulder"] = 5606, ["CrystalMeteorBoulder"] = 5879,
        ["GoldOreBoulder"] = 2203, ["ScarletOreBoulder"] = 2204, ["OctarineOreBoulder"] = 2205, ["GalaxiteOreBoulder"] = 2206, ["SolariteOreBoulder"] = 2207,
        ["PandoriumOreBoulder"] = 2209, ["ReluciteOreBoulder"] = 2218,
    };

    public static void Run()
    {
        Kinds(); Tiles(); Book(); Arrays(); Natural(); FilterCost();
        DataOrder();
        FindScene.ScanTests.Run();   // 검수 중요-1: AIMemory.ScanFinds as it is (srccut) at the edge of the view
    }

    static void Kinds()
    {
        var ids = AIRareFinds.Ids(n => GameIds.TryGetValue(n, out int v) ? v : (int?)null);
        C(AIRareFinds.Names.Length == 13 && AIRareFinds.Names.Distinct().Count() == 13 && ids.SetEquals(GameIds.Values),
            $"RF1 the 13 target kinds (4 rarity-2 objects, amber and crystal meteor boulders, 7 ore boulders) by name [{string.Join(",", ids.OrderBy(x => x))}]");
        var some = AIRareFinds.Ids(n => n == "GiantMushroom" ? 5501 : n == "SeaShell" ? 0 : (int?)null);
        C(some.SetEquals(new[] { 5501 }), "RF1 a name the game does not have (or None) is left out");
    }

    static void Tiles()
    {
        C(AIRareFinds.BaseTile(new int2(45, -35), new int2(2, 2), int2.zero, false).Equals(new int2(45, -35))
          && AIRareFinds.BaseTile(new int2(10, 10), new int2(1, 1), new int2(-1, 0), false).Equals(new int2(9, 10))
          && AIRareFinds.BaseTile(new int2(10, 10), new int2(3, 3), new int2(5, 5), true).Equals(new int2(9, 9))
          && AIRareFinds.BaseTile(new int2(10, 10), new int2(2, 2), int2.zero, true).Equals(new int2(9, 9)),
            "RF2 base tile: the entity tile + the prefab corner (the giant mushroom: its own tile), or minus half the size when centred on the entity");
        C(AIRareFinds.Size(0, -1).Equals(new int2(1, 1)) && AIRareFinds.Centre(new int2(45, -35), new int2(2, 2)).Equals(new float2(45.5f, -34.5f)) && AIRareFinds.Centre(new int2(3, 4), new int2(1, 1)).Equals(new float2(3, 4)),
            "RF2 a size is at least 1x1; the footprint centre (the view test of a miss)");
    }

    static void Book()
    {
        var all = new Dictionary<(int id, int2 tile), AIRareFindBook.Find>();
        var b = new AIRareFindBook(all);
        var mush = new int2(45, -35); var sz = new int2(2, 2);
        b.BeginTick(); bool d1 = b.Saw(5501, mush, sz, 1000, out bool n1);
        b.BeginTick(); bool d2 = b.Saw(5501, mush, sz, 1010, out bool n2);
        b.BeginTick(); bool d3 = b.Saw(5501, mush, sz, 1040, out bool n3);
        C(d1 && n1 && !d2 && !n2 && d3 && !n3 && b.Ever && all.Count == 1 && all[(5501, mush)].First == 1000 && all[(5501, mush)].Seen == 1040,
            "RF3 new: remembered, saved at once; seen again: last seen, saved only after 30 s (the ores' rule); first seen kept; the dictionary given is the store");
        b.BeginTick(); bool d4 = b.Saw(5501, mush, new int2(1, 1), 1041, out _);
        C(d4 && all[(5501, mush)].Size.Equals(new int2(1, 1)), "RF3 a size changed: saved");
        // misses: the footprint centre in view and the find not seen this scan
        bool see = true; Func<float2, bool> view = _ => see;
        b.BeginTick(); var g1 = b.Missed(view);
        int afterOne = all[(5501, mush)].GoneSeen;
        b.BeginTick(); b.Saw(5501, mush, sz, 1042, out _); var g0 = b.Missed(view);
        int afterSeen = all[(5501, mush)].GoneSeen;
        b.BeginTick(); var g2 = b.Missed(view);
        see = false; b.BeginTick(); var g3 = b.Missed(view);   // out of view: no miss counted
        int outOfView = all[(5501, mush)].GoneSeen;
        see = true; b.BeginTick(); var g4 = b.Missed(view);
        C(g1.Count == 0 && afterOne == 1 && g0.Count == 0 && afterSeen == 0 && g2.Count == 0 && g3.Count == 0 && outOfView == 1 && g4.Count == 1 && g4[0].Id == 5501 && all.Count == 0,
            $"RF4 one miss in view keeps it (1), seen again resets (0), out of view counts nothing, two misses in a row forget it [{afterOne} {afterSeen} {outOfView} {g4.Count}]");
        C(b.Ever, "RF4 the arrays stay once a find was ever remembered (all forgotten: empty arrays, not none)");
        // another find in view while one is missed: each is its own (id, tile)
        b.BeginTick(); b.Saw(2203, new int2(5, 5), new int2(1, 1), 2000, out _); b.Saw(2203, new int2(6, 5), new int2(1, 1), 2000, out _);
        b.BeginTick(); b.Saw(2203, new int2(5, 5), new int2(1, 1), 2002, out _); b.Missed(view);
        b.BeginTick(); b.Saw(2203, new int2(5, 5), new int2(1, 1), 2004, out _); var g5 = b.Missed(view);
        C(g5.Count == 1 && g5[0].Tile.Equals(new int2(6, 5)) && all.ContainsKey((2203, new int2(5, 5))), "RF4 two of a kind side by side: the one not seen is forgotten, the other stays");
    }

    static void Arrays()
    {
        var b = new AIRareFindBook();
        b.BeginTick();
        b.Saw(5837, new int2(3, -1), new int2(1, 1), 30, out _); b.Saw(2203, new int2(9, 9), new int2(2, 2), 20, out _); b.Saw(2203, new int2(-4, 2), new int2(2, 2), 10, out _);
        b.Export(out var id, out var xy, out var wh, out var first, out var seen);
        C(string.Join(",", id) == "2203,2203,5837" && string.Join(",", xy) == "-4,2,9,9,3,-1" && string.Join(",", wh) == "2,2,2,2,1,1" && string.Join(",", first) == "10,20,30" && string.Join(",", seen) == "10,20,30",
            "RF5 memory.json arrays ordered by (id, x, y), not by when seen");
        var r = new AIRareFindBook(); r.Import(id, xy, wh, first, seen, true);
        r.Export(out var id2, out var xy2, out var wh2, out var f2, out var s2);
        C(id2.SequenceEqual(id) && xy2.SequenceEqual(xy) && wh2.SequenceEqual(wh) && f2.SequenceEqual(first) && s2.SequenceEqual(seen) && r.Ever, "RF5 round trip");
        var old = new AIRareFindBook(); old.Import(new int[0], new int[0], new int[0], new long[0], new long[0], false);
        var noWh = new AIRareFindBook(); noWh.Import(new[] { 5501, 5616 }, new[] { 1, 2, 3 }, null, new long[] { 5, 6 }, new long[] { 7, 8 }, true);
        C(old.Count == 0 && !old.Ever && noWh.Count == 1 && noWh.TryGet(5501, new int2(1, 2), out var f) && f.Size.Equals(new int2(1, 1)),
            "RF5 an old file (no arrays): empty, and no arrays written back; an entry short of an array is left out, a missing size is 1x1");
        string before = "{\"version\":1,\"edgeSeen\":[]}";
        string withTail = "{\"version\":1,\"edgeSeen\":[],\"findId\":[],\"findXY\":[],\"findWH\":[],\"findFirst\":[],\"findSeen\":[]}";
        string full = "{\"version\":1,\"edgeSeen\":[],\"findId\":[5501],\"findXY\":[45,-35],\"findWH\":[2,2],\"findFirst\":[1],\"findSeen\":[2]}";
        C(AIRareFinds.StripEmptyTail(withTail) == before && AIRareFinds.StripEmptyTail(full) == full && AIRareFinds.StripEmptyTail(before) == before
          && !AIRareFinds.HasArrays(before) && AIRareFinds.HasArrays(withTail) && AIRareFinds.HasArrays(full),
            "RF6 a file that never had a find is written byte for byte as before (the empty tail JsonUtility writes is taken off); a file with finds keeps them; the load tells a file with the arrays");
    }

    // 검수 사소 4: StripEmptyTail takes the five arrays off the END of the JSON — they must stay the last fields of AIMemory.Data
    static void DataOrder()
    {
        string src = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIMemory.cs"));
        src = src.Replace("\r\n", "\n");
        int a = src.IndexOf("public class Data", StringComparison.Ordinal), b = a < 0 ? -1 : src.IndexOf("\n    }\n", a, StringComparison.Ordinal);
        var names = a < 0 || b < 0 ? new List<string>() : System.Text.RegularExpressions.Regex.Matches(src.Substring(a, b - a), @"^\s*public\s+[\w\[\]]+\s+(\w+)\s*[=;]", System.Text.RegularExpressions.RegexOptions.Multiline).Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).ToList();
        string last = string.Join(",", names.Skip(Math.Max(0, names.Count - 5)));
        C(last == "findId,findXY,findWH,findFirst,findSeen" && names.Count > 40, $"RF10 the find arrays are the last five fields of AIMemory.Data (the empty tail StripEmptyTail takes off) [{last}; {names.Count} fields]");
    }

    static void Natural()
    {
        C(AIRareFinds.Natural(false) && !AIRareFinds.Natural(true), "RF7 an object people placed (container, recipe list, door, crop on tilled ground) is not a natural find");
        C(AIRareFinds.NaturalPlant(1, false) && !AIRareFinds.NaturalPlant(1, true) && !AIRareFinds.NaturalPlant(0, false) && !AIRareFinds.NaturalPlant(2, false),
            "RF7 (for a later plant kind) wild = variation 1 and not on tilled ground; planted (0), rare seed (2) or on a field: not natural");
    }

    // design 3.4 (d): the scan's own work besides the ECS copy — one set lookup per object in the loaded world. Numbers only.
    static void FilterCost()
    {
        var ids = AIRareFinds.Ids(n => GameIds.TryGetValue(n, out int v) ? v : (int?)null);
        var rnd = new System.Random(7);
        var objs = Enumerable.Range(0, 5000).Select(_ => rnd.Next(1, 9000)).ToArray();
        int hits = 0;
        for (int w = 0; w < 50; w++) foreach (var o in objs) if (ids.Contains(o)) hits++;
        var times = new List<double>();
        for (int round = 0; round < 200; round++)
        {
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < objs.Length; i++) if (ids.Contains(objs[i])) hits++;
            times.Add(sw.Elapsed.TotalMilliseconds);
        }
        times.Sort();
        double med = times[times.Count / 2], p99 = times[(int)(times.Count * 0.99)];
        Console.WriteLine($"  RF8 id filter over 5000 objects: median {med:F4} ms, p99 {p99:F4} ms (hits {hits})");
        C(med < 5, $"RF8 the id filter of a scan over 5000 objects is far under a frame (median {med:F4} ms)");
    }
}
