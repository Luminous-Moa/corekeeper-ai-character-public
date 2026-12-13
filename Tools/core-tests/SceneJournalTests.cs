// State, tile and memory journals, observation records, calculation data and gzip file size.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

public static class SceneJournalTests
{
    public static void Run()
    {
        Journal();
        Record();
        Revisions();
        Play();
        Data();
        Size();
    }

    static void Journal()
    {
        var j = new AIJournal();
        j.Apply(1, "a", "1"); j.Apply(1, "b", "x");
        j.Apply(2, "a", "2");
        j.Apply(3, "b", null);
        j.Apply(5, "a", "5");
        Program.Check(j.At("a", 1) == "1" && j.At("a", 2) == "2" && j.At("a", 4) == "2" && j.At("a", 5) == "5" && j.At("b", 2) == "x" && j.At("b", 3) == null
            && j.At("a", 0) == null && j.Current("a") == "5" && !j.Has("b") && j.Rev == 5 && j.KnownAt(3) && !j.KnownAt(0) && !j.KnownAt(6),
            "SCENE-J journal: a key's value at the end of each revision (set, changed, removed), the revisions the journal covers");
        Program.Check(!j.Apply(6, "a", "5") && j.Rev == 6, "SCENE-J journal: setting the same value is no change but moves the revision");
        var e3 = j.EntriesAt(2);
        Program.Check(e3.Count == 2 && e3[0].Key == "a" && e3[0].Value == "2" && e3[1].Value == "x", "SCENE-J journal: the entries at a revision, ordinal key order");
        j.HashAt(6, out ulong hash6);
        j.Reset(7); j.Apply(7, "c", "c");
        Program.Check(j.At("a", 6) == "5" && j.At("a", 7) == null && j.Current("c") == "c" && j.Base == 7 && j.KnownAt(6) && j.KnownAt(1) && !j.KnownAt(0)
            && j.HashAt(6, out ulong again6) && again6 == hash6,
            "SCENE-J journal: a reset removes every key from its revision on; the replay still knows the revisions before it (values and hash)");
        // S0 formal run: an agent turned off and on in a play starts its journals again; its scenes before that must still
        // replay (26 of 386 failed as journal-gap); a hole before the reset stays unknown, and the live side (KeepRevs)
        // does not keep the old stretch
        var g = new AIJournals();
        g.Apply(new AIJournal.Line { Kind = "mem", Agent = "gpt", Rev = 1, Reset = true, Changes = { new KeyValuePair<string, string>("k", "1") } });
        g.Apply(new AIJournal.Line { Kind = "mem", Agent = "gpt", Rev = 2, Changes = { new KeyValuePair<string, string>("k", "2") } });
        g.Apply(new AIJournal.Line { Kind = "mem", Agent = "gpt", Rev = 4, Changes = { new KeyValuePair<string, string>("k", "4") } });   // 3 lost
        g.Apply(new AIJournal.Line { Kind = "mem", Agent = "gpt", Rev = 5, Reset = true, Changes = { new KeyValuePair<string, string>("k", "9") } });
        var gm = g.MemOf("gpt");
        Program.Check(gm.KnownAt(1) && gm.KnownAt(2) && !gm.KnownAt(3) && !gm.KnownAt(4) && gm.KnownAt(5) && gm.At("k", 2) == "2" && gm.At("k", 5) == "9",
            "SCENE-J journal: after a reset the replay knows the stretch before it up to its hole, not the hole");
        var live = new AIJournal { KeepRevs = 256 };
        live.Apply(1, "k", "1"); live.Apply(2, "k", "2"); live.Reset(3); live.Apply(3, "k", "3");
        Program.Check(!live.KnownAt(2) && live.KnownAt(3), "SCENE-J journal: the live journal (KeepRevs) forgets what was before its reset");
        var h1 = AIJournal.Hash(new[] { new KeyValuePair<string, string>("a", "1"), new KeyValuePair<string, string>("b", "2") });
        var h2 = AIJournal.Hash(new[] { new KeyValuePair<string, string>("a", "12") });
        Program.Check(h1.Length == 64 && h1 != h2 && h1 == AIJournal.Hash(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("a", "1"), new KeyValuePair<string, string>("b", "2") }),
            "SCENE-J journal: the completeness hash is over key and value (no join ambiguity) and the same for the same entries");
        var line = new AIJournal.Line { Kind = "mem", Agent = "gpt", Rev = 9, Reset = true };
        line.Changes.Add(new KeyValuePair<string, string>("AIMemory.State._seen|[1,2]", "1"));
        line.Changes.Add(new KeyValuePair<string, string>("AIMemory.State._ores|[3,4]", null));
        line.Changes.Add(new KeyValuePair<string, string>("q|\"\\\n", "{\"x\":[1,2]}"));
        string text = line.ToJson();
        var back = AIJournal.Line.FromJson((Dictionary<string, object>)AISceneJson.Parse(text));
        Program.Check(back.ToJson() == text && back.Reset && back.Agent == "gpt" && back.Changes[1].Value == null && back.Changes[2].Key == "q|\"\\\n",
            "SCENE-J journal line: a revision line reads back and writes the same line (a removal is null, any text survives)");
        var js = new AIJournals();
        js.Apply(back);
        js.Apply(new AIJournal.Line { Kind = "mem", Agent = "gpt", Rev = 10 });
        Program.Check(js.MemOf("gpt").Rev == 10 && js.MemOf("gpt").Current("AIMemory.State._seen|[1,2]") == "1" && js.Lines == 2,
            "SCENE-J journals: lines go to the agent's memory journal; an empty revision still moves its counter");
    }

    static AIWorldRecord Wide()
    {
        var r = new AIWorldRecord { MemRev = 4, StateRev = 3, TileRev = 7, TileRevEnd = 9, X0 = -10, Y0 = -5, X1 = 10, Y1 = 5 };
        // (a state field is in the state journal, not in the scene)
        r.Obs["w.me.pos"] = "[1.5,0,2.25]";
        r.TileOverride["20,0"] = "1.2";
        r.Marks.Add("cache(areas)");
        return r;
    }

    static void Record()
    {
        var r = Wide();
        var sb = new StringBuilder(); r.WriteJson(sb);
        var back = AIWorldRecord.FromJson((Dictionary<string, object>)AISceneJson.Parse(sb.ToString()));
        var sb2 = new StringBuilder(); back.WriteJson(sb2);
        var cp = new StringBuilder(); r.Copy().WriteJson(cp);
        Program.Check(sb.ToString() == sb2.ToString() && sb.ToString() == cp.ToString() && back.TileRevEnd == 9 && back.X0 == -10 && back.Y1 == 5
            && back.Prev.Count == 0 && back.Marks.Contains("cache(areas)") && back.TileOverride["20,0"] == "1.2",
            "SCENE-J W v2: tiles (rect, revisions, overrides), and marks round-trip without previous-scene references; Copy is the same record");
        var narrow = new AIWorldRecord { MemRev = 3 };
        var nb = new StringBuilder(); narrow.WriteJson(nb);
        Program.Check(!nb.ToString().Contains("tiles") && !nb.ToString().Contains("prev") && !nb.ToString().Contains("marks"),
            "SCENE-J W v2: a W without the wide parts writes as before (no empty tiles / prev / marks)");
        Program.Check(AIWorldKeys.Kind("s:AIBrain.State._held") == AIWorldKeyKind.Snapshot && AIWorldKeys.Kind("w.me.hp") == AIWorldKeyKind.Snapshot
            && AIWorldKeys.Kind("mem:AIMemory.State._seen|[1,2]") == AIWorldKeyKind.Mod && AIWorldKeys.Kind("tile:3,-4") == AIWorldKeyKind.Ecs
            && AIWorldKeys.Wide.ParseTile("tile:3,-4", out int x, out int y) && x == 3 && y == -4 && !AIWorldKeys.Wide.ParseTile("tile:x", out _, out _)
            && AIWorldKeys.Wide.TileKey(-7, 12) == "tile:-7,12" && AIWorldKeys.Wide.MemKey("F", "e") == "mem:F|e",
            "SCENE-J keys: s: and w. are snapshot keys, mem: is mod state (memRev), a tile key parses (pinned by the view rule)");
    }

    static void Revisions()
    {
        var js = new AIJournals();
        var t1 = new AIJournal.Line { Kind = "tile", Rev = 7, Reset = true };
        t1.Changes.Add(new KeyValuePair<string, string>("0,0", "1.2,7.2"));
        t1.Changes.Add(new KeyValuePair<string, string>("20,0", "1.3"));
        js.Apply(t1);
        var t2 = new AIJournal.Line { Kind = "tile", Rev = 8 };
        t2.Changes.Add(new KeyValuePair<string, string>("0,0", "1.2"));      // the wall in view was mined after the observation
        t2.Changes.Add(new KeyValuePair<string, string>("15,0", "5.1"));     // a first read outside the view
        js.Apply(t2);
        var t3 = new AIJournal.Line { Kind = "tile", Rev = 9 };
        t3.Changes.Add(new KeyValuePair<string, string>("20,0", "9.9"));     // changed again by another observation
        js.Apply(t3);
        var m1 = new AIJournal.Line { Kind = "mem", Agent = "gemini", Rev = 4, Reset = true };
        m1.Changes.Add(new KeyValuePair<string, string>("AIMemory.State._seen|[1,2]", "1"));
        js.Apply(m1);
        var m2 = new AIJournal.Line { Kind = "mem", Agent = "gemini", Rev = 5 };
        m2.Changes.Add(new KeyValuePair<string, string>("AIMemory.State._seen|[1,3]", "1"));   // during the preparation: not in its view
        js.Apply(m2);
        var sd = new AIJournal.Line { Kind = "sdef" };
        sd.Changes.Add(new KeyValuePair<string, string>("s:AIBrain.State._needCall", "false"));
        js.Apply(sd);
        var s1 = new AIJournal.Line { Kind = "state", Agent = "gemini", Rev = 3, Reset = true };
        s1.Changes.Add(new KeyValuePair<string, string>("s:AIBrain.State._needReason", "\"기술 끝\""));
        js.Apply(s1);
        var s2 = new AIJournal.Line { Kind = "state", Agent = "gemini", Rev = 4 };
        s2.Changes.Add(new KeyValuePair<string, string>("s:AIBrain.State._needReason", null));   // back at its default after this observation
        js.Apply(s2);
        var w = Wide();
        Program.Check(w.InView(0, 0) && !w.InView(15, 0) && js.Tiles.At("0,0", w.TileRev) == "1.2,7.2"
            && js.Tiles.At("0,0", w.TileRevEnd) == "1.2" && js.Tiles.At("15,0", w.TileRev) == null
            && js.Tiles.At("15,0", w.TileRevEnd) == "5.1" && js.Tiles.At("20,0", w.TileRevEnd) == "9.9" && w.TileOverride["20,0"] == "1.2",
            "SCENE-J tiles: the view revision survives mining and later reads outside the view");
        var mem = js.MemOf("gemini");
        Program.Check(mem.KnownAt(w.MemRev) && mem.At("AIMemory.State._seen|[1,2]", w.MemRev) == "1"
            && mem.At("AIMemory.State._seen|[1,3]", w.MemRev) == null && mem.At("AIMemory.State._seen|[1,3]", 5) == "1"
            && !js.Mem.ContainsKey("gpt"),
            "SCENE-J memory: one agent's observation excludes later changes and other agents");
        var state = js.StateOf("gemini");
        Program.Check(js.SDef.Current("s:AIBrain.State._needCall") == "false" && state.At("s:AIBrain.State._needReason", w.StateRev) == "\"기술 끝\""
            && state.KnownAt(4) && state.At("s:AIBrain.State._needReason", 4) == null && state.At("s:AIBrain.State._nope", 4) == null,
            "SCENE-J state: defaults, the observation revision and a removal are preserved separately");
    }

    static void Play()
    {
        // Two observations in writer order with a corrected memory entry and a calculation.
        var lines = new List<string>();
        var sd = new AIJournal.Line { Kind = "sdef" }; sd.Changes.Add(new KeyValuePair<string, string>("s:AIBrain.State._needCall", "false")); lines.Add(sd.ToJson());
        var st1 = new AIJournal.Line { Kind = "state", Agent = "gemini", Rev = 1, Reset = true }; st1.Changes.Add(new KeyValuePair<string, string>("s:X.State.a", "7")); lines.Add(st1.ToJson());
        var m1 = new AIJournal.Line { Kind = "mem", Agent = "gemini", Rev = 1, Reset = true }; m1.Changes.Add(new KeyValuePair<string, string>("F|a", "1")); lines.Add(m1.ToJson());
        var t1 = new AIJournal.Line { Kind = "tile", Rev = 1, Reset = true }; t1.Changes.Add(new KeyValuePair<string, string>("0,0", "1.2")); lines.Add(t1.ToJson());
        var st2 = new AIJournal.Line { Kind = "state", Agent = "gemini", Rev = 2 }; st2.Changes.Add(new KeyValuePair<string, string>("s:X.State.a", "8")); lines.Add(st2.ToJson());
        var m2 = new AIJournal.Line { Kind = "mem", Agent = "gemini", Rev = 2 }; m2.Changes.Add(new KeyValuePair<string, string>("F|a", null)); lines.Add(m2.ToJson());
        lines.Add(AIScene.EventJson("memcheck", "", AIScene.F("field", "F"), AIScene.F("fixed", 1), AIScene.F("rev", 2L)));
        var t2 = new AIJournal.Line { Kind = "tile", Rev = 2 }; t2.Changes.Add(new KeyValuePair<string, string>("0,0", "1.3")); lines.Add(t2.ToJson());
        var calc = new AICalcRecord { Id = "gemini-explore.frontier-1-x", Kind = "explore.frontier", Agent = "gemini", TStart = 10f, MemRev = 1 };
        calc.World.MemRev = 1;
        calc.Args["result"] = "[[1,2,\"동\",3,4]]"; calc.Args["exact"] = "0";
        lines.Add(calc.ToJson());
        // through a real play file (gzip members of 2 lines) and back
        var ms = new MemoryStream();
        using (var wtr = new AISceneFile.Writer(ms, 2)) foreach (var l in lines) wtr.Line(l);
        var read = AISceneFile.ReadLines(new MemoryStream(ms.ToArray()), out bool broken);
        var p = AIScenePlay.Read(read);
        Program.Check(!broken && read.SequenceEqual(lines) && p.Errors.Count == 0 && p.Events.Count == 1 && p.JournalLines == 6
            && p.SdefLines == 1 && p.CalcLines == 1 && p.MemChecks.SequenceEqual(new[] { "F" }),
            $"SCENE-J play: gzip preserves the journal revisions, defaults, calculation and memory check in order (errors {p.Errors.Count})");
        var ev = p.Events.Single();
        Program.Check(ev["id"] as string == "" && AISceneJson.GetI(ev, "fixed") == 1 && AISceneJson.GetL(ev, "rev") == 2,
            "SCENE-J play: a memory correction records its revision and count with an empty id");
        var js = p.Journals;
        var mem = js.MemOf("gemini");
        var state = js.StateOf("gemini");
        Program.Check(js.Tiles.At("0,0", 1) == "1.2" && js.Tiles.At("0,0", 2) == "1.3" && mem.At("F|a", 1) == "1"
            && mem.KnownAt(2) && mem.At("F|a", 2) == null && js.SDef.Current("s:AIBrain.State._needCall") == "false"
            && state.At("s:X.State.a", 1) == "7" && state.At("s:X.State.a", 2) == "8",
            "SCENE-J play: the first observation retains its tile, memory and state values after the second");
        Program.Check(js.Calcs.TryGetValue(calc.Id, out var back) && back.Args["result"] == calc.Args["result"]
            && back.World.MemRev == back.MemRev && mem.At("F|a", back.MemRev) == "1",
            "SCENE-J play: a calculation still refers to the memory it used");
        var jnew = new AIJournal.Line { Kind = "tile", Rev = 1 }.ToJson().Replace("\"v\":1", "\"v\":9");
        var pn = AIScenePlay.Read(new[] { jnew });
        Program.Check(pn.Errors.Count == 1 && pn.Errors[0].StartsWith("line 1: journal: version 9") && pn.JournalLines == 0 && pn.Journals.Tiles.Base == -1,
            "SCENE-J reader: a newer journal version is reported and never applied");
    }

    static void Data()
    {
        var t = new AIDataTable();
        t.Add("Day", typeof(DayOfWeek));
        t.Add("Cmp", typeof(StringComparison));
        string text = t.ToJson();
        var back = AIDataTable.FromJson(text);
        Program.Check(back.ToJson() == text && back.Enums["Day"].Count == 7 && back.Enums["Day"][1].Value == "Monday" && text.IndexOf("\"Cmp\"", StringComparison.Ordinal) < text.IndexOf("\"Day\"", StringComparison.Ordinal),
            "SCENE-J data table: enum names by type in value order, ordinal type order, round-trips");
        var ids = new AIDataTable();
        ids.Enums["ObjectID"] = new List<KeyValuePair<long, string>> { new KeyValuePair<long, string>(0, "None"), new KeyValuePair<long, string>(23, "WoodSword") };
        ids.LoadIds();
        Program.Check(AIIds.Name(23) == "WoodSword" && AIIds.TableHash != "", "SCENE-J data table: the object names load into AIIds");
    }

    // 650 observations of one agent, with timer, inventory, terrain and memory changes.
    static void Size()
    {
        var rnd = new Random(20261109);
        var lines = new List<string>();
        string[] names = { "CopperOre", "WoodSword", "Mushroom", "Slime", "goto", "explore:동", "dig", "기술 끝", "캐기", "걷기" };
        string Shape(int len, int seed)
        {
            var r = new Random(seed); var sb = new StringBuilder("[");
            while (sb.Length < len) { if (sb.Length > 1) sb.Append(','); sb.Append("[\"").Append(names[r.Next(names.Length)]).Append("\",").Append(r.Next(-300, 300)).Append(',').Append(r.Next(0, 9999) / 10.0).Append(']'); }
            return sb.Append(']').ToString();
        }
        string Edit(string s, Random r) { var c = s.ToCharArray(); for (int k = 0; k < 3; k++) { int i = r.Next(c.Length); if (char.IsDigit(c[i])) c[i] = (char)('0' + r.Next(10)); } return new string(c); }
        // the S fields: ~430, ~170 not at their default: 140 short (30 change every observation: times, counts), 25 medium, 5 big
        var fields = new List<(string key, int len, double change)>();
        for (int i = 0; i < 140; i++) fields.Add(("s:Owner" + (i % 20) + ".State.f" + i, 3 + rnd.Next(14), i < 30 ? 1.0 : 0.1));
        for (int i = 0; i < 25; i++) fields.Add(("s:Owner" + (i % 20) + ".State.m" + i, 80 + rnd.Next(250), 0.3));
        for (int i = 0; i < 5; i++) fields.Add(("s:Owner" + i + ".State.big" + i, 900 + rnd.Next(1200), 0.4));
        var cur = fields.Select((f, i) => f.len < 20 ? rnd.Next(100000).ToString() : Shape(f.len, i * 7919)).ToArray();
        var state = new AIJournal();
        var tiles = new Dictionary<string, string>();
        int px = 0, py = 0;
        long tileRev = 0, memRev = 0, stateRev = 0;
        string Layers(int x, int y) => ((x * 31 + y * 17) % 7 == 0) ? "1.2,7.2" : ((x + y) % 5 == 0 ? "2.2" : "1.2");
        var ores = new List<string>();
        for (int k = 0; k < 20; k++) ores.Add("[" + rnd.Next(-200, 200) + "," + rnd.Next(-200, 200) + "]");
        var sd = new AIJournal.Line { Kind = "sdef" }; for (int i = 0; i < 430; i++) sd.Changes.Add(new KeyValuePair<string, string>("s:Owner" + (i % 20) + ".State.d" + i, "0"));
        lines.Add(sd.ToJson());
        for (int n = 0; n < 650; n++)
        {
            px += rnd.Next(-2, 3); py += rnd.Next(-1, 2);
            var t = new AIJournal.Line { Kind = "tile", Rev = ++tileRev, Reset = n == 0 };
            for (int x = px - 15; x <= px + 15; x++)
                for (int y = py - 9; y <= py + 9; y++)
                {
                    string e = x + "," + y, v = Layers(x, y);
                    if (rnd.NextDouble() < 0.002) v = "1.2";   // mined
                    if (!tiles.TryGetValue(e, out var had) || had != v) { tiles[e] = v; t.Changes.Add(new KeyValuePair<string, string>(e, v)); }
                }
            var m = new AIJournal.Line { Kind = "mem", Agent = "gemini", Rev = ++memRev, Reset = n == 0 };
            foreach (var k in ores) m.Changes.Add(new KeyValuePair<string, string>("AIMemory.State._ores|" + k, "{\"ore\":\"CopperOre\",\"seenUnix\":" + (1762700000 + n * 3) + ",\"tileset\":2}"));
            for (int k = 0; k < 2; k++) m.Changes.Add(new KeyValuePair<string, string>("AIMemory.State._seen|[" + (px / 4 + k) + "," + (py / 4) + "]", "1"));
            for (int k = 0; k < 3; k++) m.Changes.Add(new KeyValuePair<string, string>("AITravel.State.Map|{\"X\":" + (px + k) + ",\"Y\":" + py + "}", "true"));
            var sl = new AIJournal.Line { Kind = "state", Agent = "gemini", Rev = ++stateRev, Reset = n == 0 };
            for (int i = 0; i < fields.Count; i++)
            {
                if (n > 0 && rnd.NextDouble() >= fields[i].change) continue;
                cur[i] = fields[i].len < 20 ? rnd.Next(100000).ToString() : Edit(cur[i], rnd);
                if (state.Apply(stateRev, fields[i].key, cur[i])) sl.Changes.Add(new KeyValuePair<string, string>(fields[i].key, cur[i]));
            }
            lines.Add(sl.ToJson());
            lines.Add(m.ToJson());
            lines.Add(t.ToJson());
        }
        var ms = new MemoryStream();
        using (var w = new AISceneFile.Writer(ms, 32)) foreach (var line in lines) w.Line(line);
        double mb = ms.Length / 1048576.0;
        var read = AISceneFile.ReadLines(new MemoryStream(ms.ToArray()), out bool broken);
        var play = AIScenePlay.Read(read);
        Program.Check(!broken && read.SequenceEqual(lines) && play.Errors.Count == 0 && play.JournalLines == 650 * 3
            && play.Journals.StateOf("gemini").ContentHash == state.ContentHash && play.Journals.Tiles.Rev == tileRev
            && play.Journals.MemOf("gemini").Rev == memRev && mb < 5.0,
            $"SCENE-J size: 650 observations retain all three journals and the final state hash in {mb:F2} MB (limit 5 MB)");
    }
}
