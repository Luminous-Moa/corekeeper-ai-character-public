using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

// travel-memory.json written from a snapshot's arrays (Core/AITravelSave.cs): the same bytes as JsonUtility's text of the
// whole data, one spare snapshot between the main and the writer thread, and nothing allocated per cell from the second save on.
public static class TravelSaveTests
{
    // Small saves in the form the game's files have (one line, whole numbers, true / false, Korean words as they are).
    const string SomeCells = "{\"version\":6,\"xy\":[-14,-12,0,0,7,-3,-2147483648,2147483647,100,-905],\"walk\":[true,false,true,false,false],\"why\":\".X~W?\",\"mat\":\".#...\","
        + "\"exitKeys\":[\"g:-14,-12:W\",\"g:7,-3:E\"],\"exitVisits\":[2,1],\"exitSteps\":[5,0],\"exitSeq\":[3,4],\"exitOutcomes\":[\"막다른 길\",\"공간 12로 이어짐\"],\"exitKinds\":[3,1],"
        + "\"areaIds\":[1],\"areaAnchors\":[-10,-9],\"areaVisits\":[1],\"areaSeq\":[2]}";
    const string NoCells = "{\"version\":6,\"xy\":[],\"walk\":[],\"why\":\"\",\"mat\":\"\","
        + "\"exitKeys\":[\"g:1,0:E\"],\"exitVisits\":[1],\"exitSteps\":[0],\"exitSeq\":[1],\"exitOutcomes\":[\"고른 출구가 막힘\"],\"exitKinds\":[2],\"areaIds\":[],\"areaAnchors\":[],\"areaVisits\":[],\"areaSeq\":[]}";
    const string Nothing = "{\"version\":6,\"xy\":[],\"walk\":[],\"why\":\"\",\"mat\":\"\",\"exitKeys\":[],\"exitVisits\":[],\"exitSteps\":[],\"exitSeq\":[],\"exitOutcomes\":[],\"exitKinds\":[],\"areaIds\":[],\"areaAnchors\":[],\"areaVisits\":[],\"areaSeq\":[]}";

    // JsonUtility's text of the same save without its cells
    static string Rest(string saved) => "{\"version\":6,\"xy\":[],\"walk\":[],\"why\":\"\",\"mat\":\"\"," + saved.Substring(saved.IndexOf("\"exitKeys\"", StringComparison.Ordinal));

    // a file's text read back into a snapshot, as the mod fills one from its map
    static AITravelSave Read(string saved)
    {
        var d = (Dictionary<string, object>)ExpJson.Parse(saved);
        var xy = (List<object>)d["xy"]; var walk = (List<object>)d["walk"]; string why = (string)d["why"], mat = (string)d["mat"];
        var s = AITravelSave.Take(walk.Count);
        for (int i = 0; i < walk.Count; i++)
        {
            s.Xy[i * 2] = (int)(double)xy[i * 2]; s.Xy[i * 2 + 1] = (int)(double)xy[i * 2 + 1];
            s.Walk[i] = (bool)walk[i]; s.Why[i] = why[i]; s.Mat[i] = mat[i];
        }
        return s;
    }

    static string Text(AITravelSave s, string rest, out long chars)
    {
        var w = new StringWriter();
        chars = AITravelSave.Write(w, s, rest);
        return w.ToString();
    }

    // the text of the whole data, made at once
    static string Whole(AITravelSave s, string rest)
        => "{\"version\":6,\"xy\":[" + string.Join(",", s.Xy.Take(s.Count * 2).Select(v => v.ToString(CultureInfo.InvariantCulture))) + "],\"walk\":[" + string.Join(",", s.Walk.Take(s.Count).Select(v => v ? "true" : "false"))
            + "],\"why\":\"" + new string(s.Why, 0, s.Count) + "\",\"mat\":\"" + new string(s.Mat, 0, s.Count) + "\"," + rest.Substring(AITravelSave.Head.Length);

    // leaves a spare full of other values, larger than the saves under test
    static void DirtySpare()
    {
        AITravelSave.ClearSpare();
        var s = AITravelSave.Take(5000);
        for (int i = 0; i < 5000; i++) { s.Xy[i * 2] = s.Xy[i * 2 + 1] = -77777; s.Walk[i] = true; s.Why[i] = 'Q'; s.Mat[i] = 'Q'; }
        AITravelSave.Return(s);
    }

    public static void Run()
    {
        string dir = Path.Combine(Path.GetTempPath(), "travel-save-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(dir);
        try { SameBytes(dir); Spare(dir); Allocations(dir); }
        finally { AITravelSave.ClearSpare(); try { Directory.Delete(dir, true); } catch { } }
    }

    static void SameBytes(string dir)
    {
        // ---- TS1 a saved file read and written again: the same bytes, with the byte order mark
        string p = Path.Combine(dir, "travel-memory.json"), old = Path.Combine(dir, "old.json");
        var w = new AIRecordWriter(true) { RetryDelaysMs = Array.Empty<int>() };
        var bad = new List<string>();
        var culture = CultureInfo.CurrentCulture;
        try
        {
            // a culture that writes a minus sign and groups of its own
            var own = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            own.NumberFormat.NegativeSign = "~"; own.NumberFormat.NumberGroupSeparator = " ";
            foreach (var c in new[] { culture, own })
                foreach (var saved in new[] { SomeCells, NoCells, Nothing })
                {
                    CultureInfo.CurrentCulture = c;
                    DirtySpare();
                    var s = Read(saved);
                    long chars = -1;
                    w.Replace(p, o => chars = AITravelSave.Write(o, s, Rest(saved)), Encoding.UTF8, null, _ => bad.Add("failed"), () => AITravelSave.Return(s));
                    File.WriteAllText(old, saved, Encoding.UTF8);
                    byte[] got = File.ReadAllBytes(p);
                    if (!got.SequenceEqual(File.ReadAllBytes(old)) || got[0] != 0xEF || got[1] != 0xBB || got[2] != 0xBF) bad.Add("bytes differ: " + File.ReadAllText(p));
                    if (chars != saved.Length) bad.Add($"{chars} characters said, {saved.Length} written");
                }
        }
        finally { CultureInfo.CurrentCulture = culture; }
        Program.Check(bad.Count == 0, "TS1. saved files (cells with negative and extreme places, no cells with exits, nothing) read and written again are the same bytes in any culture; the length is the characters' " + string.Join(" | ", bad.Take(3)));

        // ---- TS2 random cells: the whole text made at once
        var rnd = new Random(20261227); int wrong = 0; string first = "";
        for (int round = 0; round < 200; round++)
        {
            int n = round < 5 ? round : rnd.Next(5, 3000);   // past the 4,096 character buffer
            var s = AITravelSave.Take(n);
            for (int i = 0; i < n; i++)
            {
                s.Xy[i * 2] = rnd.Next(4) == 0 ? rnd.Next(int.MinValue, int.MaxValue) : rnd.Next(-1200, 1200); s.Xy[i * 2 + 1] = rnd.Next(-20, 20);
                bool walk = s.Walk[i] = rnd.Next(2) == 0;
                byte why = (byte)rnd.Next(AIMapWhy.MaxCode + 1);
                s.Why[i] = AIMapWhy.WriteChar(walk, why, walk && rnd.Next(5) == 0);
                s.Mat[i] = AIMapWhy.WriteTilesetChar(walk, why, (byte)rnd.Next(AIMapWhy.MaxEncodedTileset + 2));
            }
            string rest = Rest(round % 2 == 0 ? SomeCells : Nothing), want = Whole(s, rest), got = Text(s, rest, out long chars);
            if (got != want || chars != want.Length || Text(s, rest, out _) != want) { wrong++; if (first == "") first = $"round {round}, {n} cells"; }
            AITravelSave.Return(s);
        }
        Program.Check(wrong == 0, $"TS2. 200 random saves on a used snapshot: the whole text, its length, and the same text when written again {first}");

        bool plain = true;
        for (int why = 0; why <= AIMapWhy.MaxCode; why++)
            for (int ts = 0; ts <= 255; ts++)
                foreach (bool walk in new[] { true, false })
                    foreach (char c in new[] { AIMapWhy.WriteChar(walk, (byte)why, walk && ts % 2 == 0), AIMapWhy.WriteTilesetChar(walk, (byte)why, (byte)ts) })
                        if (c <= ' ' || c > '~' || c == '"' || c == '\\') plain = false;
        Program.Check(plain, "TS3. no reason or tileset character is one JSON escapes");

        // ---- TS4 another head: nothing is written over the file
        byte[] before = File.ReadAllBytes(p); int failed = 0, done = 0;
        var snap = Read(SomeCells);
        w.Replace(p, o => AITravelSave.Write(o, snap, Rest(SomeCells).Replace("\"version\":6", "\"version\":7")), Encoding.UTF8, null, _ => failed++, () => done++);
        Program.Check(AITravelSave.Head == Rest(Nothing).Substring(0, AITravelSave.Head.Length) && failed == 1 && done == 1 && File.ReadAllBytes(p).SequenceEqual(before),
            "TS4. JsonUtility's text starting another way fails the save (the owner is told, the snapshot given back) and leaves the file as it was");
    }

    static void Spare(string dir)
    {
        // ---- TS5 one spare
        AITravelSave.ClearSpare();
        var a = AITravelSave.Take(1000); var b = AITravelSave.Take(1000);
        AITravelSave.Return(a); AITravelSave.Return(b);
        var c = AITravelSave.Take(1000); var e = AITravelSave.Take(1000);
        bool one = !ReferenceEquals(a, b) && ReferenceEquals(c, a) && !ReferenceEquals(e, a) && !ReferenceEquals(e, b);
        AITravelSave.ClearSpare();   // both are out: the leaving does not touch them
        bool kept = c.Count == 1000 && c.Walk.Length >= 1000;
        var arrays = c.Xy; AITravelSave.Return(c);
        var grown = AITravelSave.Take(1100);
        bool roomy = ReferenceEquals(grown, c) && ReferenceEquals(grown.Xy, arrays) && grown.Count == 1100;
        AITravelSave.Return(grown); AITravelSave.ClearSpare();
        bool cleared = !ReferenceEquals(AITravelSave.Take(10), grown);
        Program.Check(one && kept && roomy && cleared, $"TS5. one snapshot is kept, a second one given back is dropped, a map a little larger fits, the leaving drops the spare only ({one}, {kept}, {roomy}, {cleared})");

        // ---- TS6 a save while the last one is still being written
        AITravelSave.ClearSpare();
        string p = Path.Combine(dir, "a.json"), q = Path.Combine(dir, "b.json");
        var w = new AIRecordWriter(false);
        using (var entered = new ManualResetEventSlim(false))
        using (var release = new ManualResetEventSlim(false))
        {
            var s1 = Read(SomeCells);
            w.Replace(p, o => { entered.Set(); release.Wait(5000); return AITravelSave.Write(o, s1, Rest(SomeCells)); }, Encoding.UTF8, null, null, () => AITravelSave.Return(s1));
            bool writing = entered.Wait(5000);
            AITravelSave.ClearSpare();
            var s2 = AITravelSave.Take(3);
            bool own = !ReferenceEquals(s1, s2) && !ReferenceEquals(s1.Xy, s2.Xy);
            for (int i = 0; i < 3; i++) { s2.Xy[i * 2] = s2.Xy[i * 2 + 1] = 9; s2.Walk[i] = true; s2.Why[i] = '.'; s2.Mat[i] = '.'; }
            string want2 = Whole(s2, Rest(Nothing));
            w.Replace(q, o => AITravelSave.Write(o, s2, Rest(Nothing)), Encoding.UTF8, null, null, () => AITravelSave.Return(s2));
            release.Set();
            bool flushed = w.Flush(10000);
            bool texts = File.ReadAllText(p) == SomeCells && File.ReadAllText(q) == want2;
            bool back = ReferenceEquals(AITravelSave.Take(1), s1);
            Program.Check(writing && own && flushed && texts && back, $"TS6. a save taken while the writer reads the last one has arrays of its own; both files are whole and the first is the spare again ({writing}, {own}, {flushed}, {texts}, {back})");
        }
        w.Stop(2000);

        string mod = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIPlayerSpikeMod.cs"));
        int all = mod.IndexOf("internal static void DisposeAll(", StringComparison.Ordinal), end = all < 0 ? -1 : mod.IndexOf("LeaveGroupEnd(reason);", all, StringComparison.Ordinal);
        Program.Check(end > 0 && mod.IndexOf("AITravelSave.ClearSpare();", end, StringComparison.Ordinal) > end, "TS7. the members' leaving drops the spare after its saves are flushed");
    }

    static void Allocations(string dir)
    {
        // ---- TS8 from the second save on, filling and writing allocate the same for any number of cells (the writer's code on this thread)
        string p = Path.Combine(dir, "alloc.json"), rest = Rest(SomeCells);
        var w = new AIRecordWriter(true);
        AITravelSave.ClearSpare();
        long Save(int n)
        {
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            var s = AITravelSave.Take(n);
            for (int i = 0; i < n; i++) { s.Xy[i * 2] = i - n / 2; s.Xy[i * 2 + 1] = -i; s.Walk[i] = i % 3 == 0; s.Why[i] = 'X'; s.Mat[i] = '#'; }
            w.Replace(p, o => AITravelSave.Write(o, s, rest), Encoding.UTF8, null, null, () => AITravelSave.Return(s));
            return GC.GetAllocatedBytesForCurrentThread() - b0;
        }
        long firstSave = Save(200000);
        long big = Enumerable.Range(0, 3).Select(_ => Save(200000)).Min(), small = Enumerable.Range(0, 3).Select(_ => Save(1000)).Min();
        Program.Check(firstSave > 2000000 && big < 100 * 1024 && big - small < 16 * 1024, $"TS8. a second save of 200,000 cells allocates {big} bytes, one of 1,000 cells {small} (the first {firstSave})");
    }
}
