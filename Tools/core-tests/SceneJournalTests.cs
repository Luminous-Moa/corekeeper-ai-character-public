// Scene replay S0w (설계 3판 2.3 W층, 2.4, 2.5, 2.10, 3.5): the journals (revisions, values at a revision, reset, hash,
// line round trip), the W record version 2 (tiles, previous-scene references, marks), the replay window over the
// journals (a tile in view at the observation, outside at its first read, an override; a memory key at memRev; a state
// field left out at its default), a play file read in order (AIScenePlay) whose scenes verify with the play's journals,
// the data table, the wide key kinds, an older scene version, and the size estimate of a synthetic play.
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
        Replay();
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
        r.Prev["skill"] = "gemini-11-x|goto:5,2";
        r.Marks.Add("prev-text"); r.Marks.Add("cache(areas)");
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
            && back.Prev["skill"] == "gemini-11-x|goto:5,2" && back.Marks.Contains("cache(areas)") && back.TileOverride["20,0"] == "1.2",
            "SCENE-J W v2: tiles (rect, revisions, overrides), previous-scene references and marks round-trip; Copy is the same record");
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

    static AIJournals Journals()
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
        t3.Changes.Add(new KeyValuePair<string, string>("20,0", "9.9"));     // changed again by another observation before the send
        js.Apply(t3);
        var m1 = new AIJournal.Line { Kind = "mem", Agent = "gemini", Rev = 4, Reset = true };
        m1.Changes.Add(new KeyValuePair<string, string>("AIMemory.State._seen|[1,2]", "1"));
        js.Apply(m1);
        var m2 = new AIJournal.Line { Kind = "mem", Agent = "gemini", Rev = 5 };
        m2.Changes.Add(new KeyValuePair<string, string>("AIMemory.State._seen|[1,3]", "1"));   // during the preparation: not in its view
        js.Apply(m2);
        var sd = new AIJournal.Line { Kind = "sdef" };
        sd.Changes.Add(new KeyValuePair<string, string>("s:AIBrain.State._onlyWait", "0"));
        js.Apply(sd);
        var s1 = new AIJournal.Line { Kind = "state", Agent = "gemini", Rev = 3, Reset = true };
        s1.Changes.Add(new KeyValuePair<string, string>("s:AIBrain.State._needReason", "\"기술 끝\""));
        js.Apply(s1);
        var s2 = new AIJournal.Line { Kind = "state", Agent = "gemini", Rev = 4 };
        s2.Changes.Add(new KeyValuePair<string, string>("s:AIBrain.State._needReason", null));   // back at its default after this scene
        js.Apply(s2);
        return js;
    }

    static void Replay()
    {
        var w = new AIReplayWorld(Wide(), Journals(), "gemini");
        Program.Check(w.Get("tile:0,0") == "1.2,7.2" && w.Get("tile:15,0") == "5.1" && w.Get("tile:20,0") == "1.2",
            "SCENE-J replay: a tile in view answers the observation's revision, one outside it its first read (the journal at the send), an override wins");
        Program.Check(w.Get("mem:AIMemory.State._seen|[1,2]") == "1" && w.Get("mem:AIMemory.State._seen|[1,3]") == "" && w.Get("mem:AIMemory.State._seen|[9,9]") == "",
            "SCENE-J replay: a memory key answers the journal at memRev (a change during the preparation is not seen; absent = \"\")");
        Program.Check(w.Get("s:AIBrain.State._onlyWait") == "0" && w.Get("s:AIBrain.State._needReason") == "\"기술 끝\"" && w.Missing.Count == 0
            && new AIReplayWorld(new AIWorldRecord { MemRev = 4, StateRev = 4 }, Journals(), "gemini").Get("s:AIBrain.State._needReason") == null,
            "SCENE-J replay: a state field answers the state journal at the observation's revision; one not there its default (or missing when it has none)");
        Program.Check(w.Get("tile:99,99") == null && w.Get("s:AIBrain.State._nope") == null && w.Missing.Contains("tile:99,99") && w.Missing.Contains("s:AIBrain.State._nope"),
            "SCENE-J replay: a tile never seen or read and an unknown state field are missing (leak / unrecorded-read)");
        var alone = new AIReplayWorld(Wide());
        Program.Check(alone.Get("tile:0,0") == null && alone.Get("mem:AIMemory.State._seen|[1,2]") == null && alone.Get("w.me.pos") == "[1.5,0,2.25]",
            "SCENE-J replay: a scene read without its play's journals answers only what it holds itself");
        var other = new AIReplayWorld(Wide(), Journals(), "gpt");
        Program.Check(other.Get("mem:AIMemory.State._seen|[1,2]") == null, "SCENE-J replay: another agent's memory journal is not this scene's");
    }

    static AIScene SceneAt(string id, long memRev, long tileRev, long tileEnd, string input)
    {
        var s = new AIScene { Id = id, Agent = "gemini", Name = "ai2", Model = "celeris-1", LegacyInput = input, Req = 1 };
        for (int i = 0; i < 3; i++) { s.LegacyValues.Add(AIRequestText.Value(i)); s.LegacyDescs.Add("선택 " + i); s.Sent.Add(new AIScene.SentChoice { Value = AIRequestText.Value(i), Kind = "k", Key = "k" + i }); }
        s.Body = AIRequestText.Body(s.Model, s.Name, s.LegacyInput, s.LegacyValues, s.LegacyDescs);
        s.Seal();
        s.W = new AIWorldRecord { MemRev = memRev, StateRev = memRev, TileRev = tileRev, TileRevEnd = tileEnd, X0 = -2, Y0 = -2, X1 = 2, Y1 = 2 };
        s.W.Obs["w.me.pos"] = "[0,0,0]";
        s.MemRev = memRev;
        return s;
    }

    static void Play()
    {
        // a play file in the writer's order: defaults, journal revisions, scenes after the revisions they name, events, a calculation
        var lines = new List<string>();
        var sd = new AIJournal.Line { Kind = "sdef" }; sd.Changes.Add(new KeyValuePair<string, string>("s:AIBrain.State._onlyWait", "0")); lines.Add(sd.ToJson());
        var t1 = new AIJournal.Line { Kind = "tile", Rev = 1, Reset = true }; t1.Changes.Add(new KeyValuePair<string, string>("0,0", "1.2")); lines.Add(t1.ToJson());
        var m1 = new AIJournal.Line { Kind = "mem", Agent = "gemini", Rev = 1, Reset = true }; m1.Changes.Add(new KeyValuePair<string, string>("F|a", "1")); lines.Add(m1.ToJson());
        var st1 = new AIJournal.Line { Kind = "state", Agent = "gemini", Rev = 1, Reset = true }; st1.Changes.Add(new KeyValuePair<string, string>("s:X.State.a", "7")); lines.Add(st1.ToJson());
        var s1 = SceneAt("gemini-1-x", 1, 1, 1, "입력 하나");
        lines.Add(s1.ToJson());
        lines.Add(AIScene.EventJson("answer", s1.Id, AIScene.F("value", "c1")));
        var t2 = new AIJournal.Line { Kind = "tile", Rev = 2 }; t2.Changes.Add(new KeyValuePair<string, string>("0,0", "1.3")); lines.Add(t2.ToJson());
        var m2 = new AIJournal.Line { Kind = "mem", Agent = "gemini", Rev = 2 }; m2.Changes.Add(new KeyValuePair<string, string>("F|a", null)); lines.Add(m2.ToJson());
        var st2 = new AIJournal.Line { Kind = "state", Agent = "gemini", Rev = 2 }; st2.Changes.Add(new KeyValuePair<string, string>("s:X.State.a", "8")); lines.Add(st2.ToJson());
        var calc = new AICalcRecord { Id = "gemini-explore.frontier-1-x", Kind = "explore.frontier", Agent = "gemini", TStart = 10f, MemRev = 1 };
        calc.Args["result"] = "[[1,2,\"동\",3,4]]"; calc.Args["exact"] = "0";
        lines.Add(calc.ToJson());
        lines.Add(AIScene.EventJson("memcheck", s1.Id, AIScene.F("field", "F"), AIScene.F("fixed", 1)));
        var s2 = SceneAt("gemini-2-x", 2, 2, 2, "입력 둘");
        s2.W.Calc.Add(new AICalcRef { Id = calc.Id, Age = 1.5f, Moved = 1f });
        lines.Add(s2.ToJson());
        // through a real play file (gzip members of 2 lines) and back
        var ms = new MemoryStream();
        using (var wtr = new AISceneFile.Writer(ms, 2)) foreach (var l in lines) wtr.Line(l);
        var read = AISceneFile.ReadLines(new MemoryStream(ms.ToArray()), out bool broken);
        var p = AIScenePlay.Read(read);
        Program.Check(!broken && p.Errors.Count == 0 && p.Scenes.Count == 2 && p.Events.Count == 2 && p.JournalLines == 6 && p.SdefLines == 1 && p.CalcLines == 1 && p.MemChecks.Count == 1,
            $"SCENE-J play: a play file reads in order — scenes, events, journal revisions, defaults, a calculation record, a memcheck event (errors {p.Errors.Count})");
        bool ok1 = p.Rebuild(p.Scenes[0]).Ok, ok2 = p.Rebuild(p.Scenes[1]).Ok;
        Program.Check(ok1 && ok2 && p.Scenes[0].Verify(p.Journals).Ok, "SCENE-J play: every scene of the play verifies with the play's journals (the sent body again)");
        var w1 = new AIReplayWorld(p.Scenes[0].W, p.Journals, "gemini");
        var w2 = new AIReplayWorld(p.Scenes[1].W, p.Journals, "gemini");
        Program.Check(w1.Get("tile:0,0") == "1.2" && w2.Get("tile:0,0") == "1.3" && w1.Get("mem:F|a") == "1" && w2.Get("mem:F|a") == "" && w1.Get("s:AIBrain.State._onlyWait") == "0" && w1.Get("s:X.State.a") == "7" && w2.Get("s:X.State.a") == "8",
            "SCENE-J play: after the whole file is read, each scene still answers its own revisions (the tile, the memory entry and the state field changed between them)");
        Program.Check(p.Journals.Calcs.TryGetValue(calc.Id, out var back) && back.Args["result"] == calc.Args["result"] && p.Scenes[1].W.Calc[0].Id == calc.Id,
            "SCENE-J play: the calculation record is found by the id the scene names (2.5 (나))");
        Program.Check(p.Scenes[1].Marks().Contains("noTiles") == false && !p.Scenes[1].Marks().Contains("narrowW") && !p.Scenes[1].Marks().Contains("noMem"),
            "SCENE-J marks: a scene with the wide W has no narrowW / noMem mark");
        // an S0b (version 2) scene line still reads: W version 1 without the wide parts, marked narrowW
        string v2 = s1.ToJson().Replace("{\"v\":{\"scene\":" + AIScene.SceneVersion + ",\"W\":" + AIScene.WVersion + ",", "{\"v\":{\"scene\":2,\"W\":1,");
        var old = AISceneReader.Read(v2, out _);
        Program.Check(old != null && old.ReadSceneVersion == 2 && old.Marks().Contains("narrowW") && old.Verify().Ok,
            "SCENE-J reader: a version-2 scene (S0b) reads with its W as version 1 (narrowW) and verifies");
        string newer = s1.ToJson().Replace("{\"v\":{\"scene\":" + AIScene.SceneVersion + ",", "{\"v\":{\"scene\":9,");
        bool refused = false; try { AISceneReader.Read(newer, out _); } catch (FormatException) { refused = true; }
        var jnew = new AIJournal.Line { Kind = "tile", Rev = 1 }.ToJson().Replace("\"v\":1", "\"v\":9");
        var pn = AIScenePlay.Read(new[] { jnew });
        Program.Check(refused && pn.Errors.Count == 1, "SCENE-J reader: a scene or a journal line newer than this code is refused, not misread");
    }

    static void Data()
    {
        var t = new AIDataTable();
        t.Add("Day", typeof(DayOfWeek));
        t.Add("Cmp", typeof(StringComparison));
        string text = t.ToJson();
        var back = AIDataTable.FromJson(text);
        Program.Check(back.ToJson() == text && back.Enums["Day"].Count == 7 && back.Enums["Day"][1].Value == "Monday" && text.IndexOf("\"Cmp\"", StringComparison.Ordinal) < text.IndexOf("\"Day\"", StringComparison.Ordinal),
            "SCENE-J data table: enum names by type in value order, ordinal type order, round-trips (the scene header's dataHash names it)");
        var ids = new AIDataTable();
        ids.Enums["ObjectID"] = new List<KeyValuePair<long, string>> { new KeyValuePair<long, string>(0, "None"), new KeyValuePair<long, string>(23, "WoodSword") };
        ids.LoadIds();
        Program.Check(AIIds.Name(23) == "WoodSword" && AIIds.TableHash != "", "SCENE-J data table: the object names load into AIIds for the replay");
    }

    // ---- 2.11 size: a synthetic play of 650 decisions (one AI), written as the game writes it (gzip members of 32 lines).
    // The texts are shaped like the game's (JSON of names and numbers); a change edits a few numbers, as a timer or a
    // count does (the live play's SCENE-STATS bytes is the measurement; this only checks the design is in budget).
    static void Size()
    {
        var rnd = new Random(20261109);
        var lines = new List<(string kind, string line)>();
        string[] names = { "CopperOre", "WoodSword", "Mushroom", "Slime", "goto", "explore:동", "dig", "기술 끝", "캐기", "걷기" };
        string Shape(int len, int seed)
        {
            var r = new Random(seed); var sb = new StringBuilder("[");
            while (sb.Length < len) { if (sb.Length > 1) sb.Append(','); sb.Append("[\"").Append(names[r.Next(names.Length)]).Append("\",").Append(r.Next(-300, 300)).Append(',').Append(r.Next(0, 9999) / 10.0).Append(']'); }
            return sb.Append(']').ToString();
        }
        string Edit(string s, Random r) { var c = s.ToCharArray(); for (int k = 0; k < 3; k++) { int i = r.Next(c.Length); if (char.IsDigit(c[i])) c[i] = (char)('0' + r.Next(10)); } return new string(c); }
        // the S fields: ~430, ~170 not at their default: 140 short (30 change every decision: times, counts), 25 medium, 5 big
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
        string input = Shape(2400, 1), bag = Shape(700, 2), objects = Shape(600, 3);
        var sd = new AIJournal.Line { Kind = "sdef" }; for (int i = 0; i < 430; i++) sd.Changes.Add(new KeyValuePair<string, string>("s:Owner" + (i % 20) + ".State.d" + i, "0"));
        lines.Add(("j", sd.ToJson()));
        var descs = Enumerable.Range(0, 25).Select(i => "탐험 — " + Shape(90 + (i * 13) % 80, i)).ToList();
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
            lines.Add(("j", t.ToJson()));
            var m = new AIJournal.Line { Kind = "mem", Agent = "gemini", Rev = ++memRev, Reset = n == 0 };
            foreach (var k in ores) m.Changes.Add(new KeyValuePair<string, string>("AIMemory.State._ores|" + k, "{\"ore\":\"CopperOre\",\"seenUnix\":" + (1762700000 + n * 3) + ",\"tileset\":2}"));
            for (int k = 0; k < 2; k++) m.Changes.Add(new KeyValuePair<string, string>("AIMemory.State._seen|[" + (px / 4 + k) + "," + (py / 4) + "]", "1"));
            for (int k = 0; k < 3; k++) m.Changes.Add(new KeyValuePair<string, string>("AITravel.State.Map|{\"X\":" + (px + k) + ",\"Y\":" + py + "}", "true"));
            lines.Add(("j", m.ToJson()));
            var sl = new AIJournal.Line { Kind = "state", Agent = "gemini", Rev = ++stateRev, Reset = n == 0 };
            for (int i = 0; i < fields.Count; i++)
            {
                if (n > 0 && rnd.NextDouble() >= fields[i].change) continue;
                cur[i] = fields[i].len < 20 ? rnd.Next(100000).ToString() : Edit(cur[i], rnd);
                if (state.Apply(stateRev, fields[i].key, cur[i])) sl.Changes.Add(new KeyValuePair<string, string>(fields[i].key, cur[i]));
            }
            lines.Add(("j", sl.ToJson()));
            // the scene: the legacy input (a few numbers change), 25 choices (some change), the body, the W (common keys, w.* facts)
            input = Edit(input, rnd);
            if (n % 2 == 0) descs[rnd.Next(25)] = "탐험 — " + Shape(120, n);
            var s = new AIScene { Id = "gemini-" + n + "-20261109-170000", Agent = "gemini", Name = "ai2", Model = "celeris-1", LegacyInput = input, Req = n, Build = "b", World = "w", Code = "c84feb4f0000@scene" };
            for (int i = 0; i < 25; i++) { s.LegacyValues.Add(AIRequestText.Value(i)); s.LegacyDescs.Add(descs[i]); s.Sent.Add(new AIScene.SentChoice { Value = AIRequestText.Value(i), Kind = "explore", Key = "goto:" + i + "," + n % 7 }); }
            s.Body = AIRequestText.Body(s.Model, s.Name, s.LegacyInput, s.LegacyValues, s.LegacyDescs);
            s.Seal();
            s.W = new AIWorldRecord { MemRev = memRev, StateRev = stateRev, TileRev = tileRev, TileRevEnd = tileRev, X0 = px - 15, X1 = px + 15, Y0 = py - 9, Y1 = py + 9 };
            for (int i = 0; i < 23; i++) s.W.Obs["c" + i] = (i * n % 97).ToString();
            if (n % 10 == 0) bag = Edit(bag, rnd);
            if (n % 3 == 0) objects = Shape(600, n);
            s.W.Obs["w.me.pos"] = "[" + px + ".25,0," + py + ".5]"; s.W.Obs["w.me.hp"] = (80 + n % 20).ToString(); s.W.Obs["w.bag"] = bag;
            s.W.Obs["w.ent.enemies"] = Shape(180, n); s.W.Obs["w.ent.objects"] = objects; s.W.Obs["w.ent.items"] = Shape(120, n / 5);
            s.W.Obs["w.time.wallMs"] = (1762700000000L + n * 3100).ToString(); s.W.Obs["w.me.conds"] = "[[\"HealthRegen\",2,12.5]]";
            lines.Add(("s", s.ToJson()));
            lines.Add(("e", AIScene.EventJson("answer", s.Id, AIScene.F("value", "c3"), AIScene.F("ms", 812))));
            lines.Add(("e", AIScene.EventJson("next", s.Id, AIScene.F("next", "x"), AIScene.F("trigger", "기술 끝"))));
        }
        long Gz(IEnumerable<string> ls) { var ms = new MemoryStream(); using (var w = new AISceneFile.Writer(ms, 32)) foreach (var l in ls) w.Line(l); return ms.Length; }
        long all = Gz(lines.Select(x => x.line));
        // the S0a part alone (scene without W, events): the measured real figure was 3.1 KB per decision (S0a 보고)
        long s0a = Gz(lines.Where(x => x.kind != "j").Select(x => x.kind == "s" ? StripW(x.line) : x.line));
        long jOnly = Gz(lines.Where(x => x.kind == "j").Select(x => x.line));
        double perAll = all / 650.0 / 1024, perS0a = s0a / 650.0 / 1024, perJ = jOnly / 650.0 / 1024;
        double wPart = perAll - perS0a;
        double estimate = (3.1 + wPart) * 650 / 1024;   // the real S0a figure plus the synthetic W and journal part
        string F(double v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        Console.WriteLine($"    size (synthetic, 650 decisions): all {F(all / 1048576.0)} MB = {F(perAll)} KB/decision; S0a part {F(perS0a)} KB, journals alone {F(perJ)} KB, W+journals {F(wPart)} KB/decision → with the real S0a 3.1 KB: ~{F(estimate)} MB per play");
        Program.Check(estimate < 5.0, $"SCENE-J size: a synthetic 650-decision play with the wide W and the journals is about {F(estimate)} MB (S0a real 3.1 KB + W/journals {F(wPart)} KB per decision; target ≤ 5 MB; the live play measures it)");
    }

    // the scene line without its W (the S0a part)
    static string StripW(string line)
    {
        var s = AISceneReader.Read(line, out _);
        s.W = null;
        return s.ToJson();
    }
}
