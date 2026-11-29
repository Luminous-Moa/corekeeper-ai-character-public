// Scene replay S0a (설계 3판 8.3): the Core type boundary (Unity.Mathematics on .NET 10, EntRef, AIIds, ChoiceFacts),
// AIFmt against Unity's Mono output, the Core request frame against the game's builder, and scene records (write,
// gzip members, read, verify, versions).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Unity.Mathematics;

public static class SceneTests
{
    static string Scripts => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");

    public static void Run()
    {
        TypeBoundary();
        Fmt();
        RequestFrame();
        Records();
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

    // a copy of the game's AIBrain.Q (the builder's escaping), to compare with AIRequestText.Q on every character
    static string OldQ(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char ch in s)
        {
            switch (ch)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (ch < 0x20) sb.Append($"\\u{(int)ch:x4}"); else sb.Append(ch);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }

    static void RequestFrame()
    {
        string loop = File.ReadAllText(Path.Combine(Scripts, "AIBrain.Loop.cs")).Replace("\r\n", "\n");
        int b = loop.IndexOf("    private static IEnumerable<int> BuildJsonSteps(", StringComparison.Ordinal);
        int e = loop.IndexOf("    private static string Q(string s)", b, StringComparison.Ordinal);
        string builder = b >= 0 && e > b ? loop.Substring(b, e - b) : "";
        var m = Regex.Match(builder, "sb\\.Append\\(Q\\(\\$\"(.*?)\\{AIAgent\\.Cur\\.Name\\}(.*?)\"\\)\\);");
        Program.Check(m.Success && m.Groups[1].Value == AIRequestText.InstructionsBefore && m.Groups[2].Value == AIRequestText.InstructionsAfter,
            "SCENE frame: the Core instructions are the game builder's text around the character name (AIBrain.BuildJsonSteps)");
        string[] pieces = { "sb.Append(\"{\\\"model\\\":\").Append(Q(Settings().model));", "sb.Append(\",\\\"input\\\":\").Append(Q(input));",
            "sb.Append(\",\\\"questions\\\":[{\\\"type\\\":\\\"choice\\\",\\\"name\\\":\\\"action\\\",\\\"instructions\\\":\");", "sb.Append(\",\\\"choices\\\":[\");",
            "if (i > 0) sb.Append(',');", "sb.Append(\"{\\\"value\\\":\").Append(Q(cands[i].value)).Append(\",\\\"description\\\":\").Append(Q(cands[i].desc)).Append('}');",
            "sb.Append(\"]}]}\");" };
        Program.Check(pieces.All(p => builder.Contains(p)), "SCENE frame: the game builder's frame pieces are the ones AIRequestText.Body writes (model, input, questions, choices, closing)");
        bool qSame = true;
        for (int c = 0; c <= 0xFFFF && qSame; c++) { string s = "a" + (char)c + "b"; qSame = OldQ(s) == AIRequestText.Q(s); }
        Program.Check(qSame, "SCENE frame: AIRequestText.Q escapes every UTF-16 unit as the builder's Q");
        string body = AIRequestText.Body("m1", "ai2", "줄1\n\"줄2\"", new[] { "c1", "c2" }, new[] { "가\t나", "다\\라" });
        string want = "{\"model\":\"m1\",\"input\":\"줄1\\n\\\"줄2\\\"\",\"questions\":[{\"type\":\"choice\",\"name\":\"action\",\"instructions\":\""
            + AIRequestText.InstructionsBefore + "ai2" + AIRequestText.InstructionsAfter + "\",\"choices\":[{\"value\":\"c1\",\"description\":\"가\\t나\"},{\"value\":\"c2\",\"description\":\"다\\\\라\"}]}]}";
        Program.Check(body == want, "SCENE frame: Body writes the request JSON in the builder's order");
        int numbering = Regex.Matches(loop, "\\.value = AIRequestText\\.Value\\(i\\);").Count;
        Program.Check(AIRequestText.Value(0) == "c1" && AIRequestText.Value(254) == "c255" && numbering == 3 && !loop.Contains(".value = \"c\" + (i + 1)"),
            $"SCENE frame: the three numbering places use AIRequestText.Value (c1..; found {numbering}; the chest open mode surface is gone, 상자 트리 재설계 2026-11-10)");
    }

    static AIScene Sample()
    {
        var s = new AIScene
        {
            Id = "gemini-12-20261109-170000", Build = "abc", World = "w1", Agent = "gemini", Name = "ai2", Req = 12, Rev = 40,
            TObs = 101.25f, TSend = 101.5f, Frames = 6, Trigger = "기술 끝: \"캐기\"", Prefetch = false, Emergency = true, Provider = "celeris", Model = "celeris-1",
            LegacyInput = "목표: 나무 10개 — 지금 3/10\n내 상태: 체력 40/50" + (char)0x2028 + "끝\u0001",
        };
        string[] descs = { "계속하기 — \"나무\" 캐기", "멈추기\\대기", "🍄 버섯 먹기\t(체력 +5)" };
        for (int i = 0; i < descs.Length; i++)
        {
            s.LegacyValues.Add(AIRequestText.Value(i)); s.LegacyDescs.Add(descs[i]);
            s.Sent.Add(new AIScene.SentChoice { Value = AIRequestText.Value(i), Kind = i == 0 ? "continue" : "x", Key = "k" + i });
        }
        s.Prose.Add(new KeyValuePair<string, string>("trigger", s.Trigger));
        s.Body = AIRequestText.Body(s.Model, s.Name, s.LegacyInput, s.LegacyValues, s.LegacyDescs);
        s.Seal();
        return s;
    }

    static void Records()
    {
        var s = Sample();
        string line = s.ToJson();
        var back = AISceneReader.Read(line, out var ev);
        Program.Check(ev == null && back != null && back.ToJson() == line, "SCENE record: a scene line reads back and writes the same line (canonical)");
        var v = back.Verify();
        Program.Check(v.Ok && back.Body == s.Body && back.BodySha == AIScene.Sha256(s.Body) && back.BodyChars == s.Body.Length,
            "SCENE record: Verify rebuilds the sent body from the scene's legacy parts with the Core frame, byte for byte");
        Program.Check(back.TObs == 101.25f && back.Emergency && back.Trigger == s.Trigger && back.Sent.Count == 3 && back.Sent[0].Kind == "continue" && back.Prose.Count == 1 && back.MemRev == -1,
            "SCENE record: header, C (sent choices), prose read back");
        Program.Check(back.Marks().SequenceEqual(new[] { "legacy(input)", "legacy(choices)", "prose(1)", "noW" }),
            "SCENE record: S0 scenes are marked legacy input / choices, prose, no W yet");
        var t1 = AISceneReader.Read(line, out _); t1.LegacyDescs[1] = "멈추기";
        var t2 = AISceneReader.Read(line, out _); t2.Body = t2.Body.Replace("ai2", "ai3");
        var t3 = AISceneReader.Read(line, out _); t3.Frame = 99;
        Program.Check(!t1.Verify().Ok && t1.Verify().Why.StartsWith("differs@") && t2.Verify().Why == "body-hash" && t3.Verify().Why == "frame-version(99)",
            "SCENE record: Verify names a changed choice text (differs@), a changed body (body-hash), an unknown frame version");
        string newer = line.Replace("{\"v\":{\"scene\":" + AIScene.SceneVersion + ",", "{\"v\":{\"scene\":" + (AIScene.SceneVersion + 1) + ",");
        bool refused = false; try { AISceneReader.Read(newer, out _); } catch (FormatException) { refused = true; }
        string noFrame = line.Replace(",\"frame\":1}", "}");
        var nf = AISceneReader.Read(noFrame, out _);
        Program.Check(refused && nf.Frame == 1 && nf.Defaulted.Contains("frame") && nf.Marks().Contains("defaulted(frame)"),
            "SCENE record: a newer scene version is refused; a missing field gets its stated default and is marked defaulted(X)");
        string evLine = AIScene.EventJson("answer", s.Id, AIScene.F("ok", true), AIScene.F("choice", "c2"), AIScene.F("latency", 0.75f), AIScene.F("tokens", 812));
        var none = AISceneReader.Read(evLine, out var evo);
        Program.Check(none == null && AISceneJson.GetS(evo, "ev") == "answer" && AISceneJson.GetS(evo, "id") == s.Id && AISceneJson.GetF(evo, "latency") == 0.75f && AISceneJson.GetI(evo, "tokens") == 812,
            "SCENE record: event lines carry the scene id and read back");
        var st = new AISceneStats { Scenes = 3, ShadowCompared = 3 };
        st.Main(0.02); st.Main(0.04); st.Write(1.5); st.Mark(back.Marks());
        string sl = st.Line();
        Program.Check(sl.StartsWith("SCENE-STATS scenes=3 ") && sl.Contains("shadowMismatch=0") && sl.Contains("mainMs(p50/p95/max)=") && sl.Contains("prose=1") && sl.Contains("legacy(input)=1"),
            "SCENE stats: the SCENE-STATS line has counts, main-thread and write times, marks");
    }

    static void Files()
    {
        var ms = new MemoryStream();
        var lines = new List<string>();
        using (var w = new AISceneFile.Writer(ms, 4))
            for (int i = 0; i < 10; i++) { string l = Sample().ToJson().Replace("\"req\":12", "\"req\":" + i); lines.Add(l); w.Line(l); }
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
