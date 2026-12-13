// Core type and formatting boundaries, observation stats and gzip journal recovery.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Unity.Mathematics;

public static class SceneTests
{
    public static void Run()
    {
        TypeBoundary();
        Fmt();
        Stats();
        Files();
    }

    static void TypeBoundary()
    {
        // the game's Unity.Mathematics.dll on .NET 10: the same arithmetic code Core may use (2.6)
        Program.Check(math.distance(new float3(0, 0, 0), new float3(3, 4, 0)) == 5f && math.all(new int2(2, 3) + new int2(1, 1) == new int2(3, 4)),
            "SCENE type: Unity.Mathematics (the game's DLL) runs in core-tests on .NET 10");
        var r = new EntRef(1234, 7);
        Program.Check(r.ToString() == "1234:7" && EntRef.Parse("1234:7") == r && EntRef.Null.IsNull && EntRef.Parse("") == EntRef.Null && EntRef.Null.ToString() == "",
            "SCENE type: EntRef keeps (index, version) as \"i:v\"; the null entity is \"\"");
        AIIds.Set(new[] { new KeyValuePair<int, string>(2, "Wood"), new KeyValuePair<int, string>(1, "Dirt") });
        string h1 = AIIds.TableHash;
        AIIds.Set(new[] { new KeyValuePair<int, string>(1, "Dirt"), new KeyValuePair<int, string>(2, "Wood") });
        Program.Check(h1 == AIIds.TableHash && h1.Length == 16 && AIIds.Name(2) == "Wood" && AIIds.Name(99) == "99" && AIIds.TryId("Dirt", out int d) && d == 1,
            "SCENE type: AIIds names ids, its hash does not depend on the input order, an unknown id is its number");
        var f = new ChoiceFacts { Kind = "attack", Key = "enemy:5", Ent = new EntRef(5, 2), TileX = -3, TileY = 9 }
            .Set("hp", 0.1f).Set("n", 3).Set("open", true).Set("label", "버섯 \"야수\"\n");
        var sb = new StringBuilder(); f.WriteJson(sb);
        var back = ChoiceFacts.FromJson((Dictionary<string, object>)AISceneJson.Parse(sb.ToString()));
        var sb2 = new StringBuilder(); back.WriteJson(sb2);
        Program.Check(sb.ToString() == sb2.ToString() && back.Float("hp") == 0.1f && back.Int("n") == 3 && back.Bool("open") && back.Str("label") == "버섯 \"야수\"\n" && back.Ent == f.Ent,
            "SCENE type: ChoiceFacts round-trips through scene JSON (canonical text, the same float bits)");
    }

    static void Fmt()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fixtures", "fmt-mono.txt.gz");
        int n = 0, bad = 0, dotnetDiffers = 0; string first = null;
        using (var gz = new GZipStream(File.OpenRead(path), CompressionMode.Decompress))
        using (var rd = new StreamReader(gz, Encoding.UTF8))
        {
            string line;
            while ((line = rd.ReadLine()) != null)
            {
                n++;
                if (!AIFmtProbe.Check(line, out string mine)) { bad++; first = first ?? ("mono " + line + " aifmt " + mine); }
                uint bits = uint.Parse(line.Substring(0, 8), System.Globalization.NumberStyles.HexNumber);
                if (AIFmtProbe.Runtime(BitConverter.UInt32BitsToSingle(bits)) != line) dotnetDiffers++;
            }
        }
        Program.Check(n > 5000 && bad == 0, $"SCENE fmt: AIFmt writes Unity Mono's float/double text for all {n} fixture values (G, F0..F4, double G/F1/F2){(first != null ? " — first: " + first : "")}");
        Program.Check(dotnetDiffers > 1000, $"SCENE fmt: .NET 10's own ToString differs on {dotnetDiffers} of them (why text that must be rebuilt goes through AIFmt)");
        int rawBad = 0;
        foreach (float v in AIFmtProbe.Values())
        {
            float b = AIFmt.ParseRaw(AIFmt.Raw(v));
            if (!(float.IsNaN(v) ? float.IsNaN(b) : BitConverter.SingleToInt32Bits(b) == BitConverter.SingleToInt32Bits(v))) rawBad++;
        }
        double[] ds = { 0.1, -0.0, 1e300, 5e-324, Math.PI, 123456789.123456789 };
        foreach (double v in ds) if (BitConverter.DoubleToInt64Bits(AIFmt.ParseRawD(AIFmt.Raw(v))) != BitConverter.DoubleToInt64Bits(v)) rawBad++;
        Program.Check(rawBad == 0, "SCENE fmt: Raw text reads back to the same float / double bits (-0, NaN, subnormals included)");
    }

    static void Stats()
    {
        var st = new AISceneStats { Events = 2, Bytes = 812 };
        st.Observation(0.02); st.Observation(0.04); st.Write(1.5);
        string line = st.Line();
        var ev = (Dictionary<string, object>)AISceneJson.Parse(AIScene.EventJson("stats", "", AIScene.F("why", "close"), AIScene.F("line", line)));
        Program.Check(AISceneJson.GetS(ev, "ev") == "stats" && ev["id"] as string == "" && AISceneJson.GetS(ev, "line") == line
            && line.StartsWith("SCENE-STATS events=2 bytes=812 ") && line.Contains("obsRecMs(n p50/p95/max)=2 ") && line.Contains("writeMs(p50/p95/max)=1.500/1.500/1.500"),
            "SCENE stats: a closing event preserves observation and write timings and has an empty id");
    }

    static void Files()
    {
        var ms = new MemoryStream();
        var lines = new List<string>();
        using (var w = new AISceneFile.Writer(ms, 4))
            for (int i = 0; i < 10; i++)
            {
                var line = new AIJournal.Line { Kind = "state", Agent = "ai1", Rev = i + 1, Reset = i == 0 };
                line.Changes.Add(new KeyValuePair<string, string>("s:X.State.a", AIW.Text(i)));
                lines.Add(line.ToJson());
                w.Line(lines[i]);
            }
        var all = AISceneFile.ReadLines(new MemoryStream(ms.ToArray()), out bool broken);
        Program.Check(!broken && all.SequenceEqual(lines), "SCENE file: lines written in gzip members (every 4) read back whole");
        // a killed game: the open member is cut off; the finished members (8 lines) stay readable
        var ms2 = new MemoryStream();
        var w2 = new AISceneFile.Writer(ms2, 4);
        for (int i = 0; i < 10; i++) w2.Line(lines[i]);
        long finished = ms2.Length;   // members 1-2 are complete, the third is still open
        var cut = ms2.ToArray().Take((int)finished).Concat(new byte[] { 0x1f, 0x8b, 8, 0, 0, 0, 0, 0, 0, 0, 1, 2, 3 }).ToArray();
        var part = AISceneFile.ReadLines(new MemoryStream(cut), out bool broken2);
        Program.Check(broken2 && part.Count == 8 && part.SequenceEqual(lines.Take(8)), $"SCENE file: a cut-off last member loses only that member ({part.Count} of 10 lines kept, tail marked broken)");
    }
}
