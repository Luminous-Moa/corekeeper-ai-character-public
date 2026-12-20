using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// Tests for Core/AIMapWhy.cs (block reasons, tileset mat encoding, water-over-ground '~', v5 migration) and AITravel/AITunnel wiring.
public static class MapWhyTests
{
    static string S(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run()
    {
        // MW1: Classify order — object, wall (normal vs immune), big root, lava, water, pit, other
        Program.Check(AIMapWhy.Classify(true, false, false, true, 0, false) == AIMapWhy.Object
            && AIMapWhy.Classify(true, true, false, false, 0, false) == AIMapWhy.Object
            && AIMapWhy.Classify(true, true, false, false, 0, false, true) == AIMapWhy.Object
            && AIMapWhy.Classify(false, true, false, true, 0, false) == AIMapWhy.Wall
            && AIMapWhy.Classify(false, true, false, true, 0, false, true) == AIMapWhy.ImmuneWall
            && AIMapWhy.Classify(false, false, true, true, 0, false, true) == AIMapWhy.Root
            && AIMapWhy.Classify(false, false, false, true, 3, false) == AIMapWhy.Lava
            && AIMapWhy.Classify(false, false, false, true, 1, false) == AIMapWhy.Water
            && AIMapWhy.Classify(false, false, false, false, 0, true) == AIMapWhy.Pit
            && AIMapWhy.Classify(false, false, false, false, 0, false) == AIMapWhy.Other
            && AIMapWhy.LavaTileset == AIFillCross.LavaTileset,
            "MW1. Classify order: object, wall/immune-wall, big root, lava, water, pit, other");

        // MW2: Reason letters and tileset 0..90 1:1 ASCII encoding (zero JSON escapes)
        bool round = true, plain = true;
        for (byte k = 0; k <= AIMapWhy.MaxCode; k++)
        {
            char c = AIMapWhy.Letter(k);
            if (AIMapWhy.Code(c) != k) round = false;
            if (c == '"' || c == '\\' || c < ' ' || c > '~') plain = false;
        }
        var tsChars = new HashSet<char>();
        bool tsRound = true, tsPlain = true;
        for (byte ts = 0; ts <= AIMapWhy.MaxEncodedTileset; ts++)
        {
            char c = AIMapWhy.EncodeTileset(ts);
            if (!tsChars.Add(c) || AIMapWhy.DecodeTileset(c) != ts) tsRound = false;
            if (c == '"' || c == '\\' || c == AIMapWhy.UnknownTilesetChar || c < 33 || c > 126) tsPlain = false;
        }
        bool tsBounds = AIMapWhy.EncodeTileset(AIMapWhy.UnknownTileset) == '.'
            && AIMapWhy.EncodeTileset(91) == '.'
            && AIMapWhy.DecodeTileset('.') == AIMapWhy.UnknownTileset
            && AIMapWhy.DecodeTileset('"') == AIMapWhy.UnknownTileset
            && AIMapWhy.DecodeTileset('\\') == AIMapWhy.UnknownTileset
            && AIMapWhy.DecodeTileset(' ') == AIMapWhy.UnknownTileset
            && AIMapWhy.ClampTileset(0) == 0 && AIMapWhy.ClampTileset(90) == 90
            && AIMapWhy.ClampTileset(-1) == AIMapWhy.UnknownTileset && AIMapWhy.ClampTileset(91) == AIMapWhy.UnknownTileset;
        Program.Check(round && plain && tsRound && tsPlain && tsChars.Count == 91 && tsBounds
            && AIMapWhy.Code('Z') == AIMapWhy.Unknown && AIMapWhy.Code('w') == AIMapWhy.Unknown && AIMapWhy.Letter(200) == '?'
            && AIMapWhy.Letter(AIMapWhy.Water) == 'W' && AIMapWhy.Letter(AIMapWhy.Object) == 'O' && AIMapWhy.Letter(AIMapWhy.Unknown) == '?' && AIMapWhy.Letter(AIMapWhy.Walk) == '.',
            "MW2. reason letters and 91-char tileset encoding (0..90 + '.' unknown) roundtrip with 0 JSON escapes");

        // MW3: Deserializing why, water-over-ground '~', and mat (including v5 legacy compatibility)
        var walk = new[] { true, false, false, false, true };
        Program.Check(AIMapWhy.WhyAt(null, walk, 1) == AIMapWhy.Unknown && AIMapWhy.WhyAt("", walk, 2) == AIMapWhy.Unknown,
            "MW3a. old file without why reads every blocked tile as Unknown");
        Program.Check(AIMapWhy.WhyAt(".XW", walk, 1) == AIMapWhy.Unknown && AIMapWhy.WhyAt(".XWOP.", walk, 1) == AIMapWhy.Unknown,
            "MW3b. mismatched why length reads every tile as Unknown");
        Program.Check(AIMapWhy.WhyAt("WXW?W", walk, 0) == AIMapWhy.Unknown && AIMapWhy.WhyAt("WXW?W", walk, 4) == AIMapWhy.Unknown
            && AIMapWhy.WhyAt(".X.Z.", walk, 2) == AIMapWhy.Unknown && AIMapWhy.WhyAt(".X?Z.", walk, 2) == AIMapWhy.Unknown && AIMapWhy.WhyAt(".X?Z.", walk, 3) == AIMapWhy.Unknown,
            "MW3c. walkable tiles have no blocked reason; unknown letters read as Unknown");
        Program.Check(AIMapWhy.WhyAt(".XW?.", walk, 1) == AIMapWhy.Wall && AIMapWhy.WhyAt(".XW?.", walk, 2) == AIMapWhy.Water && AIMapWhy.WhyAt(".XWC.", walk, 3) == AIMapWhy.Critter
            && AIMapWhy.WhyAt(".XW?.", walk, 9) == AIMapWhy.Unknown && AIMapWhy.WhyAt(".XW?.", null, 1) == AIMapWhy.Unknown,
            "MW3d. valid why string decodes each blocked tile's reason");
        string mat5 = "." + AIMapWhy.EncodeTileset(0) + AIMapWhy.EncodeTileset(42) + AIMapWhy.EncodeTileset(90) + ".";
        Program.Check(AIMapWhy.IsWaterOverGroundAt("~XW?.", walk, 0) && !AIMapWhy.IsWaterOverGroundAt("~XW?.", walk, 4)
            && !AIMapWhy.IsWaterOverGroundAt(".~W?.", walk, 1) && !AIMapWhy.IsWaterOverGroundAt("", walk, 0)
            && AIMapWhy.TilesetAt(mat5, walk, AIMapWhy.Wall, 1) == 0
            && AIMapWhy.TilesetAt(mat5, walk, AIMapWhy.Root, 2) == 42
            && AIMapWhy.TilesetAt(mat5, walk, AIMapWhy.Water, 2) == AIMapWhy.UnknownTileset
            && AIMapWhy.TilesetAt(mat5, walk, AIMapWhy.Wall, 0) == AIMapWhy.UnknownTileset
            && AIMapWhy.TilesetAt("", walk, AIMapWhy.Wall, 1) == AIMapWhy.UnknownTileset
            && AIMapWhy.TilesetAt("...", walk, AIMapWhy.Wall, 1) == AIMapWhy.UnknownTileset,
            "MW3e. water-over-ground '~' restores only on walk=true; mat decodes Wall/Root tilesets and treats missing/v5/non-Wall/Root as UnknownTileset(255)");

        // MW4: v6 SaveImpl/Fill roundtrip (why + '~' + mat) and v5 legacy 'C' migration
        var map = new Dictionary<(int, int), bool> { [(0, 0)] = true, [(1, 0)] = false, [(2, 0)] = false, [(3, 0)] = false, [(4, 0)] = true, [(5, 0)] = false, [(6, 0)] = false };
        var why = new Dictionary<(int, int), byte> { [(1, 0)] = AIMapWhy.Water, [(2, 0)] = AIMapWhy.Object, [(5, 0)] = AIMapWhy.Root, [(6, 0)] = AIMapWhy.Wall };
        var tsMap = new Dictionary<(int, int), byte> { [(5, 0)] = 7, [(6, 0)] = 0 };
        var ogSet = new HashSet<(int, int)> { (4, 0) };
        var order = new List<(int, int)>(); var wv = new List<bool>(); var sbWhy = new StringBuilder(); var sbMat = new StringBuilder();
        foreach (var kv in map)
        {
            order.Add(kv.Key); wv.Add(kv.Value);
            bool og = kv.Value && ogSet.Contains(kv.Key);
            byte k = kv.Value || !why.TryGetValue(kv.Key, out byte wk) ? AIMapWhy.Unknown : wk;
            sbWhy.Append(AIMapWhy.WriteChar(kv.Value, k, og));
            byte tk = !kv.Value && AIMapWhy.HasTileset(k) && tsMap.TryGetValue(kv.Key, out byte tv) ? tv : AIMapWhy.UnknownTileset;
            sbMat.Append(AIMapWhy.WriteTilesetChar(kv.Value, k, tk));
        }
        string whyText = sbWhy.ToString(), matText = sbMat.ToString();
        var backWhy = new Dictionary<(int, int), byte>(); var backTs = new Dictionary<(int, int), byte>(); var backOg = new HashSet<(int, int)>();
        var wa = wv.ToArray();
        for (int i = 0; i < wa.Length; i++)
        {
            byte rk = AIMapWhy.WhyAt(whyText, wa, i);
            bool rog = AIMapWhy.IsWaterOverGroundAt(whyText, wa, i);
            if (rog) backOg.Add(order[i]);
            AIMapWhy.Note(backWhy, order[i], wa[i], rk);
            AIMapWhy.NoteTileset(backTs, order[i], wa[i], rk, AIMapWhy.TilesetAt(matText, wa, rk, i));
        }
        bool sameWhy = backWhy.Count == why.Count && why.All(kv => backWhy.TryGetValue(kv.Key, out byte b) && b == kv.Value);
        bool sameTs = backTs.Count == tsMap.Count && tsMap.All(kv => backTs.TryGetValue(kv.Key, out byte b) && b == kv.Value);
        bool sameOg = backOg.SetEquals(ogSet);
        Program.Check(whyText == ".WO?~RX" && matText.Length == wa.Length && matText[0] == '.' && matText[4] == '.'
            && sameWhy && sameTs && sameOg && AIMapWhy.WriteChar(false, AIMapWhy.Walk) == '?' && AIMapWhy.WriteChar(true, AIMapWhy.Water) == '.' && AIMapWhy.WriteChar(true, AIMapWhy.Unknown, true) == '~',
            $"MW4. v6 roundtrip: why='{whyText}', mat='{matText}' preserves blocked reasons, tilesets (0 and 7), and water-over-ground '~'");

        // MW5: Note and NoteTileset update semantics
        var d = new Dictionary<int, byte>();
        bool r1 = AIMapWhy.Note(d, 1, false, AIMapWhy.Water) && d[1] == AIMapWhy.Water;
        bool r2 = !AIMapWhy.Note(d, 1, false, AIMapWhy.Water) && d[1] == AIMapWhy.Water;
        bool r3 = AIMapWhy.Note(d, 1, false, AIMapWhy.Object) && d[1] == AIMapWhy.Object;
        bool r4 = AIMapWhy.Note(d, 1, true, AIMapWhy.Walk) && !d.ContainsKey(1);
        bool r5 = !AIMapWhy.Note(d, 1, true, AIMapWhy.Walk) && !AIMapWhy.Note(d, 2, false, AIMapWhy.Unknown) && d.Count == 0;
        bool r6 = AIMapWhy.Note(d, 3, false, AIMapWhy.Critter) && AIMapWhy.Note(d, 3, false, AIMapWhy.Unknown) && !d.ContainsKey(3);
        var td = new Dictionary<int, byte>();
        bool t1 = AIMapWhy.NoteTileset(td, 1, false, AIMapWhy.Wall, 3) && td[1] == 3;
        bool t2 = !AIMapWhy.NoteTileset(td, 1, false, AIMapWhy.Wall, 3);
        bool t3 = AIMapWhy.NoteTileset(td, 1, false, AIMapWhy.Root, 5) && td[1] == 5;
        bool t4 = AIMapWhy.NoteTileset(td, 1, false, AIMapWhy.Water, 5) && !td.ContainsKey(1);
        bool t5 = AIMapWhy.NoteTileset(td, 2, false, AIMapWhy.Wall, 0) && td[2] == 0 && AIMapWhy.NoteTileset(td, 2, true, AIMapWhy.Walk, 0) && !td.ContainsKey(2);
        bool t6 = !AIMapWhy.NoteTileset(td, 3, false, AIMapWhy.Wall, AIMapWhy.UnknownTileset) && !td.ContainsKey(3);
        Program.Check(r1 && r2 && r3 && r4 && r5 && r6 && t1 && t2 && t3 && t4 && t5 && t6,
            $"MW5. Note and NoteTileset keep Wall/Root tilesets (including 0) and drop them on walkable, non-Wall/Root, or UnknownTileset");

        // MW6: FillKindFromWhy, HasTileset, and AIWFields RULE G registration
        bool fkOk = AIMapWhy.FillKindFromWhy(AIMapWhy.Water) == FillKind.Water
            && AIMapWhy.FillKindFromWhy(AIMapWhy.Pit) == FillKind.Pit
            && AIMapWhy.FillKindFromWhy(AIMapWhy.Lava) == FillKind.Lava
            && AIMapWhy.FillKindFromWhy(AIMapWhy.Wall) == FillKind.None
            && AIMapWhy.FillKindFromWhy(AIMapWhy.Root) == FillKind.None
            && AIMapWhy.FillKindFromWhy(AIMapWhy.Object) == FillKind.None
            && AIMapWhy.FillKindFromWhy(AIMapWhy.Unknown) == FillKind.None
            && AIMapWhy.HasTileset(AIMapWhy.Wall) && AIMapWhy.HasTileset(AIMapWhy.Root)
            && !AIMapWhy.HasTileset(AIMapWhy.Water) && !AIMapWhy.HasTileset(AIMapWhy.Object);
        bool wRegistered = AIWFields.Table.Any(line => line.StartsWith("AITravel.State.Tileset\tM\t", StringComparison.Ordinal))
            && AIWFields.Table.Any(line => line.StartsWith("AITravel.State.OverGround\tM\t", StringComparison.Ordinal))
            && AIWFields.Table.Any(line => line.StartsWith("AITravel.State.Why\tM\t", StringComparison.Ordinal));
        Program.Check(fkOk && wRegistered
            && AIMapWhy.IsBlockedReason(AIMapWhy.ImmuneWall)
            && AIMapWhy.HasTileset(AIMapWhy.ImmuneWall)
            && AIMapWhy.Letter(AIMapWhy.ImmuneWall) == 'I'
            && AIMapWhy.Code('I') == AIMapWhy.ImmuneWall
            && AIMapWhy.WriteChar(false, AIMapWhy.ImmuneWall) == 'I'
            && AIMapWhy.WriteChar(true, AIMapWhy.ImmuneWall) == '.'
            && AIMapWhy.WhyAt(".I", new[] { true, false }, 1) == AIMapWhy.ImmuneWall
            && AIMapWhy.TilesetAt("." + AIMapWhy.EncodeTileset(12), new[] { true, false }, AIMapWhy.ImmuneWall, 1) == 12,
            "MW6. FillKindFromWhy/HasTileset/ImmuneWall pure rules and AIWFields.Table registers AITravel.State.Tileset/OverGround/Why as M");

        // MW6b: WayRing.EndWhy / WhyText / ByThing with ImmuneWall + AIWindowLeg Block.Immune + AIWayMemory.ReleaseImmuneCleared
        var immMe = new WayMemoryTests.Me();
        immMe.Map[(0, 0)] = WayRing.Walk;
        immMe.Map[(1, 0)] = WayRing.Blocked; immMe.Why[(1, 0)] = AIMapWhy.ImmuneWall;
        immMe.Map[(-1, 0)] = WayRing.Blocked; immMe.Why[(-1, 0)] = AIMapWhy.ImmuneWall;
        immMe.Map[(0, 1)] = WayRing.Blocked; immMe.Why[(0, 1)] = AIMapWhy.Wall;
        var immEndWhy = WayRing.EndWhy(immMe, new[] { (0, 0) });
        var winFacts = new AIWindowLeg.Facts { Immune = 2 };
        string winWords = AIWindowLeg.BlockWords(winFacts, toolShortAll: 3, example: "WallStoneBlock", damage: 20);
        string winShape = AIWindowLeg.BlockWordsShape(winFacts, toolShortAll: 3, example: "WallStoneBlock", damage: 20);
        var wm = new AIWayMemory();
        wm.Note(WayPlace.Tile(5, 6), WayReason.Failed, "", new WayEvidence(), 1, AIMapWhy.ImmuneWallReason, 10f, 1000);
        wm.Note(WayPlace.Tile(5, 6), WayReason.ActFailed, "mine:#,#", new WayEvidence(), 2, AIMapWhy.ImmuneWallReason, 10f, 1000);
        wm.NotePlanNone(immMe, 5, 6, AIMapWhy.ImmuneWallReason, "dig:5,6", (0, 0), false, 1);
        wm.Note(WayPlace.Tile(7, 8), WayReason.Failed, "", new WayEvidence(), 3, "other", 10f, 1000);
        bool skipBefore = wm.Ask(WayChooser.Code, WayPlace.Tile(5, 6), immMe).Skip;
        int relN = wm.ReleaseImmuneCleared(5, 6, 11f, 1001);
        bool skipAfter = wm.Ask(WayChooser.Code, WayPlace.Tile(5, 6), immMe).Skip;
        bool otherKept = wm.Ask(WayChooser.Code, WayPlace.Tile(7, 8), immMe).Skip;
        Program.Check(WayRing.WhyText(immEndWhy) == "X1I2" && !WayRing.ByThing(immEndWhy) && !WayRing.SeedByThing(immEndWhy)
            && winFacts.Any && winWords.Contains("목표 쪽 피해 면역(보호) 벽 2개") && !winWords.Contains("도구 부족")
            && winShape.Contains("목표 쪽 피해 면역(보호) 벽 #개") && !winShape.Contains("도구 부족")
            && skipBefore && relN == 3 && !skipAfter && otherKept,
            "MW6b. WayRing.EndWhy aggregates ImmuneWall ('I'), AIWindowLeg keeps Block.Immune separate from ToolShort, and ReleaseImmuneCleared immediately clears tile failure records");

        // MW7: Size bound — 1 ASCII byte per tile for both why and mat
        var big = new bool[46000]; var bs = new StringBuilder(big.Length); var bm = new StringBuilder(big.Length);
        for (int i = 0; i < big.Length; i++)
        {
            big[i] = i % 3 == 0;
            byte k = big[i] ? AIMapWhy.Walk : (byte)(1 + i % 8);
            bs.Append(AIMapWhy.WriteChar(big[i], k, big[i] && i % 9 == 0));
            bm.Append(AIMapWhy.WriteTilesetChar(big[i], k, (byte)(i % 91)));
        }
        string bigWhy = bs.ToString(), bigMat = bm.ToString();
        Program.Check(bigWhy.Length == big.Length && Encoding.UTF8.GetByteCount(bigWhy) == big.Length
            && bigMat.Length == big.Length && Encoding.UTF8.GetByteCount(bigMat) == big.Length
            && !bigWhy.Contains("\"") && !bigWhy.Contains("\\") && !bigMat.Contains("\"") && !bigMat.Contains("\\")
            && AIMapWhy.Usable(bigWhy, big.Length) && AIMapWhy.Usable(bigMat, big.Length),
            "MW7. 46,000-tile why and mat are 1 ASCII byte/tile each with 0 JSON escapes");

        Wiring();
    }

    static void Wiring()
    {
        string tv = S("AITravel.cs"), tn = S("AITunnel.cs") + "\n" + S("AITunnel.Batch.cs") + "\n" + S("AITunnel.Job.cs"), ts = S("AITunnelSkill.cs"), g = S("AIFillCrossGame.cs"), fc = S("Core/AIFillCross.cs"), mw = S("Core/AIMapWhy.cs"), wc = S("Core/AIWayRules.Cell.cs"), ga = S("AIBrain.Candidates.Gather.cs");

        Program.Check(tv.Contains("public int version = 6;") && tv.Contains("public string why = \"\";") && tv.Contains("public string mat = \"\";")
            && tv.Contains("public readonly Dictionary<AITravelRules.Cell, byte> Tileset = new Dictionary<AITravelRules.Cell, byte>();")
            && tv.Contains("s.Map.Clear(); s.OverGround.Clear(); s.Why.Clear(); s.Tileset.Clear();")
            && tv.Contains("if (!walk && why == AIMapWhy.Critter) { walk = true; why = AIMapWhy.Unknown; }")
            && tv.Contains("s.Map[c] = walk; s.Grid.Set(c, walk && !og); s.MapRev++;")
            && tv.Contains("AIMapWhy.NoteTileset(s.Tileset, c, walk, why, AIMapWhy.TilesetAt(d.mat, d.walk, why, i));")
            && tv.Contains("d.mat = count == 0 ? \"\" : new string(matBuf, 0, count);")
            && tv.Contains("internal static bool TryGetObservedTile(int2 p, out ObservedTile tile)")
            && !tv.Contains("internal static byte MapTileset(")
            && !tv.Contains("internal static bool IsWaterOverGround("),
            "MW8a. AITravel v6 schema: Tileset dictionary, mat/water-over-ground persistence, Grid walk && !og, legacy 'C' migration, and unified TryGetObservedTile API");

        int obs = tv.IndexOf("internal static void ObserveView(", StringComparison.Ordinal), obsEnd = tv.IndexOf("private static void Save(State s)", StringComparison.Ordinal);
        string ov = obs >= 0 && obsEnd > obs ? tv.Substring(obs, obsEnd - obs) : "";
        Program.Check(ov.Contains("tr.Read(p, out var cell);") && !ov.Contains("tr.Walkable(p)") && !ov.Contains("OverGroundAt(")
            && ov.Contains("bool blockedObj = objects.Contains(p) && !AIEdge.IsWalkDoorTile(p) && !AIObjects.CritterOnly(player, p);")
            && ov.Contains("bool walk = cell.Walkable && !blockedObj;")
            && ov.Contains("bool og = walk && cell.HasWater && !cell.HasBridge;")
            && ov.Contains("bool ogChanged = og ? s.OverGround.Add(key) : s.OverGround.Remove(key);")
            && ov.Contains("bool whyChanged = AIMapWhy.Note(s.Why, key, walk, why);")
            && ov.Contains("bool tsChanged = AIMapWhy.NoteTileset(s.Tileset, key, walk, why, ts);")
            && ov.Contains("if (mapChanged || ogChanged) { s.Grid.Set(key, walk && !og); s.AnalysisDirty = true;")
            && ov.Contains("if (mapChanged || ogChanged || whyChanged || tsChanged) { s.Dirty = true; s.MapRev++; }"),
            "MW8b. ObserveView records CritterOnly as walk=true, updates Grid with walk && !og, and invalidates MapRev on map/og/why/tileset changes");

        string all = tn + "\n" + ts + "\n" + g + "\n" + fc + "\n" + mw + "\n" + wc + "\n" + ga;
        Program.Check(!all.Contains("StaleOpen") && !all.Contains("StaleBlocked") && !all.Contains("TUNNEL-STALE")
            && !all.Contains("StaleSeen") && !all.Contains("StaleWhy") && !all.Contains("TryStaleOpen")
            && !all.Contains("IsStaleBlockedReason") && !all.Contains("OpensStale") && !all.Contains("StaleCost")
            && !all.Contains("StaleOnly") && !all.Contains("OpenOrStale") && !all.Contains("StaleWalkWords")
            && !all.Contains("WithoutStaleWhy") && !all.Contains("staleOpen"),
            "MW8c. all StaleOpen / TUNNEL-STALE / OpensStale / TryStaleOpen / StaleCost paths removed");
    }
}
