// PLACEDWALLS: 기지 설계 ①단계 B2 (design.md 2026-11-15-기지설계-1단계 2.1 '놓은 벽 장부', 6A.2 증거 3, 9장 B2 줄; 검수 M8):
// Core/AIPlacedWalls.cs — the ledger round trip, 128 tiles of a world base, a tile placed again, a tile seen again with no wall
// dropped (not loaded kept), a lenient read, the store; AIBatchWriter (the 5 s batch); the wiring: one line in PlaceSkill's
// confirm, wall tile items only, nothing else changes (AIPlacedWallBook.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class PlacedWallsTests
{
    public static void Run() { RoundTrip(); NearBase(); Forget(); ReadLeniently(); Store(); Batch(); Wiring(); }

    static readonly (int x, int y)[] Bases = { (0, 0), (300, 40) };   // the main base (the core) and an outpost

    static void RoundTrip()
    {
        var b = new AIPlacedWalls();
        b.Note(5, 3, "WallDirtBlock", "Gemini", 1794700000, Bases);
        b.Note(-2, 3, "WallStoneBlock", "Claude", 1794700001, Bases);
        b.Note(1, -7, "WallWoodBlock", "", 1794700002, Bases);
        string t = b.Write();
        var res = AIPlacedWalls.TryRead(t, out var back);
        Program.Check(res == AIBasePlanSet.ReadResult.Ok && back.Write() == t && back.Count == 3 && back.At(5, 3).By == "Gemini" && back.At(-2, 3).Item == "WallStoneBlock" && back.Contains(1, -7),
            "PLACEDWALLS round trip: [x,y,item,member,unix] rows read back and written again byte for byte");
        Program.Check(t.StartsWith("{\"v\":1,\"walls\":[\n[1,-7,\"WallWoodBlock\",\"\",1794700002],\n[-2,3,") && t.Contains("[5,3,\"WallDirtBlock\",\"Gemini\",1794700000]"),
            "PLACEDWALLS round trip: the shape of design 2.1, rows sorted by y then x (a steady file)");
        var empty = new AIPlacedWalls().Write();
        Program.Check(empty == "{\"v\":1,\"walls\":[]}\n" && AIPlacedWalls.TryRead(empty, out var e0) == AIBasePlanSet.ReadResult.Ok && e0.Count == 0, "PLACEDWALLS round trip: an empty ledger");
    }

    static void NearBase()
    {
        var b = new AIPlacedWalls();
        bool a1 = b.Note(128, 0, "WallDirtBlock", "G", 1, Bases), a2 = b.Note(129, 0, "WallDirtBlock", "G", 1, Bases), a3 = b.Note(90, 90, "WallDirtBlock", "G", 1, Bases);
        bool a4 = b.Note(300, 160, "WallDirtBlock", "G", 1, Bases), a5 = b.Note(1000, 1000, "WallDirtBlock", "G", 1, Bases), a6 = b.Note(1, 1, "WallDirtBlock", "G", 1, null);
        Program.Check(a1 && !a2 && a3 && a4 && !a5 && !a6 && b.Count == 3,
            "PLACEDWALLS 128 tiles: kept within 128 tiles of the main base or an outpost (128 yes, 129 no, (90,90) yes), far off no, no bases no");
        b.Note(1, 1, "WallDirtBlock", "Gemini", 10, Bases);
        b.Note(1, 1, "WallStoneBlock", "Claude", 20, Bases);
        Program.Check(b.At(1, 1).Item == "WallStoneBlock" && b.At(1, 1).By == "Claude" && b.At(1, 1).Unix == 20, "PLACEDWALLS a tile placed again: the newer row replaces the old");
    }

    static void Forget()
    {
        var b = new AIPlacedWalls();
        b.Note(1, 1, "WallDirtBlock", "G", 1, Bases); b.Note(2, 1, "WallDirtBlock", "G", 1, Bases); b.Note(3, 1, "WallDirtBlock", "G", 1, Bases);
        var gone = b.Forget((x, y) => x == 1 ? true : x == 2 ? false : (bool?)null);
        Program.Check(gone.Count == 1 && gone[0] == (2, 1) && b.Contains(1, 1) && !b.Contains(2, 1) && b.Contains(3, 1),
            "PLACEDWALLS seen again: a tile with no wall is dropped; a wall still there and a tile not seen (null) are kept");
        Program.Check(b.Forget(null).Count == 0 && b.Count == 2, "PLACEDWALLS seen again: no reader → nothing dropped");
        var older = new AIPlacedWalls(); older.Note(1, 1, "WallWoodBlock", "X", 0, Bases); older.Note(9, 9, "WallWoodBlock", "X", 5, Bases);
        b.Merge(older);
        Program.Check(b.At(1, 1).Item == "WallDirtBlock" && b.At(9, 9) != null && b.Count == 3, "PLACEDWALLS merge (notes made before the file was read): the later row of a tile wins, new tiles are added");
    }

    static void ReadLeniently()
    {
        string t = "{\"v\":1,\"walls\":[[1,2,\"WallDirtBlock\",\"G\",5],[1.5,2,\"W\",\"G\",5],[3,4,\"W\"],\"x\",[7,8,\"WallStoneBlock\",\"C\",6]],\"note\":\"이후 판 칸\"}";
        var w = new List<string>();
        var res = AIPlacedWalls.TryRead(t, out var b, w);
        Program.Check(res == AIBasePlanSet.ReadResult.Ok && b.Count == 2 && b.Contains(1, 2) && b.Contains(7, 8) && w.Count == 3 && b.Write().Contains("\"note\":\"이후 판 칸\""),
            "PLACEDWALLS lenient read: a row out of shape is dropped alone (a warning each); an unknown field is kept");
        Program.Check(AIPlacedWalls.TryRead("{\"v\":2,\"walls\":[]}", out var f) == AIBasePlanSet.ReadResult.Future && f == null
                      && AIPlacedWalls.TryRead("{\"walls\":[]}", out _) == AIBasePlanSet.ReadResult.Unreadable && AIPlacedWalls.TryRead("[1", out _) == AIBasePlanSet.ReadResult.Unreadable,
            "PLACEDWALLS lenient read: a newer v is Future; no v or not JSON is unreadable");
    }

    static void Store()
    {
        var files = new Dictionary<string, string>(); var log = new List<string>(); bool fail = false;
        var io = BasePlanTests.Io(files, log, () => fail);
        const string P = "placed-walls.json";
        var r0 = AIPlacedWalls.TryLoad(P, io, out var b0);
        b0.Note(1, 2, "WallDirtBlock", "G", 5, Bases);
        bool saved = AIBasePlanStore.SaveText(P, b0.Write(), io);
        var r1 = AIPlacedWalls.TryLoad(P, io, out var b1);
        files[P] = "{\"v\":1,\"walls\":["; var r2 = AIPlacedWalls.TryLoad(P, io, out var b2);
        fail = true; files[P] = b0.Write(); var r3 = AIPlacedWalls.TryLoad(P, io, out var b3); fail = false;
        Program.Check(r0 == AIBasePlanStore.Load.None && b0 != null && saved && r1 == AIBasePlanStore.Load.Read && b1.Contains(1, 2) && r2 == AIBasePlanStore.Load.Bad && b2.Count == 0
                      && files.ContainsKey(P + ".bad") && r3 == AIBasePlanStore.Load.Unreadable && b3 == null && log.Exists(l => l.StartsWith("PLACEDWALLS:")),
            "PLACEDWALLS store: no file → empty; saved through path.tmp and read back; a cut file kept as .bad; an IO failure reads nothing (logged PLACEDWALLS)");
        Program.Check(AIPlacedWalls.RelPath("w1") == Path.Combine("AIPlayers", "w1", "placed-walls.json"), "PLACEDWALLS store: AIPlayers/<world>/placed-walls.json");
        // 재검수 G10: a broken ledger is Bad (not None): the book keeps noting but gives the dig rules no ledger, and says so
        string book = NoComments(Src("AIPlacedWallBook.cs"));
        Program.Check(book.Contains("load == AIBasePlanStore.Load.Bad") && book.Contains("_broken = load == AIBasePlanStore.Load.Bad;") && book.Contains("return _read && !_broken ? b : null;")
                      && book.Contains("_read = false; _broken = false;") && book.Contains("if (string.IsNullOrEmpty(world)) return null;") && book.Contains("State => _broken ? \"broken file kept as .bad"),
            "PLACEDWALLS book (재검수 G10): a ledger file kept as .bad — new walls still noted and saved, Ledger() null (no digging) and State says it until the world is read again; no world → null");
    }

    static void Batch()
    {
        var queued = new List<Action>(); var writes = new List<(string p, string t)>(); var slept = new List<int>(); bool failWrite = false;
        var bw = new AIBatchWriter(5000, (p, t) => { if (failWrite) throw new IOException("locked"); writes.Add((p, t)); }) { Queue = queued.Add, Sleep = slept.Add };
        bw.Post("a.json", "1"); bw.Post("a.json", "2"); bw.Post("a.json", "3");
        bool pending = bw.Pending;
        Program.Check(queued.Count == 1 && writes.Count == 0 && pending, "PLACEDWALLS batch: three posts in a quiet spell queue one worker and write nothing yet");
        queued[0](); queued.Clear();
        Program.Check(writes.Count == 1 && writes[0].t == "3" && slept.Count == 1 && slept[0] == 5000 && !bw.Pending && bw.Writes == 1, "PLACEDWALLS batch: the worker waits 5 s and writes the newest text once");
        failWrite = true; bw.Post("a.json", "4"); queued[0](); queued.Clear(); failWrite = false;
        Exception seen = null;
        bw.Post("a.json", "5", e => seen = e);
        Program.Check(seen is IOException && queued.Count == 1, "PLACEDWALLS batch: a failed write is told on the next post (the caller's thread) and the next post schedules again");
        queued[0]();
        Program.Check(writes.Count == 2 && writes[1].t == "5", "PLACEDWALLS batch: … and that write lands");
        // 검수 G6: leaving the world writes the waiting batch at once; the worker queued before writes nothing more
        bw.Post("a.json", "6"); bw.Post("a.json", "7");
        bw.Flush();
        int afterFlush = writes.Count;
        queued[0](); queued.Clear();
        Program.Check(afterFlush == 3 && writes[2] == ("a.json", "7") && writes.Count == 3, "PLACEDWALLS batch (검수 G6): Flush writes the newest waiting text now; the queued worker then finds nothing");
        var bw2 = new AIBatchWriter(5000, (p, t) => throw new IOException("ro")) { Queue = a => { }, Sleep = ms => { } };
        Exception fe = null; bw2.Post("b.json", "1"); bw2.Flush(e => fe = e);
        Program.Check(fe is IOException, "PLACEDWALLS batch (검수 G6): a failed Flush is told to its caller");
        string book = NoComments(Src("AIPlacedWallBook.cs"));
        Program.Check(book.Contains("static readonly Dictionary<string, AIBatchWriter> Writers") && book.Contains("WriterFor(PathOf(w)).Post(") && book.Contains("left.Flush(")
                      && book.IndexOf("left.Flush(", StringComparison.Ordinal) < book.IndexOf("if (_world != w) { _world = w;", StringComparison.Ordinal),
            "PLACEDWALLS book (검수 G6): one batch writer per world's file; the world left has its batch written before the new world is taken");
    }

    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");

    static void Wiring()
    {
        string place = Src("AIPlace.cs"), book = Src("AIPlacedWallBook.cs");
        var lines = place.Split('\n');
        int at = Array.FindLastIndex(lines, l => l.Contains("AIPlacedWallBook."));
        int firstAt = Array.FindIndex(lines, l => l.Contains("AIPlacedWallBook.Note("));
        int fallbackAt = Array.FindIndex(lines, l => l.Contains("AIPlacedWallBook.NoteFallback("));
        bool three = Regex.Matches(NoComments(place), @"\bAIPlacedWallBook\b").Count == 3 && firstAt > 2 && fallbackAt > firstAt && at > fallbackAt;
        bool fallbackOk = three && lines[firstAt - 1].Trim() == "try { AIEdge.NotePlaced(server, _item, _target.Value); } catch (Exception e) { AIPlayerSpikeMod.LogError(\"edge: note placed failed\", e); }"
                          && NoComments(lines[firstAt]).Trim() == "AIPlacedWallBook.Note(server, _item, _target.Value);"
                          && NoComments(lines[fallbackAt]).Trim() == "AIPlacedWallBook.NoteFallback(server, actualWall, _target.Value);";
        bool where = fallbackOk && lines[at - 1].Trim() == "try { AIEdge.NotePlaced(server, _item, _spot.anchor); } catch (Exception e) { AIPlayerSpikeMod.LogError(\"edge: note placed failed\", e); }"
                     && lines[at - 2].Trim() == "{" && lines[at - 3].Contains("AIPlaceSpot.PlacedAt(server, _item, _spot.anchor, _spot.size, _sameBefore, _layersBefore, out string what)")
                     && NoComments(lines[at]).Trim() == "AIPlacedWallBook.Note(server, _item, _spot.anchor);"
                     && lines[at + 1].Trim() == "return Placed(server, $\"{_item} 놓음: {what}{SpotText()}\");";
        Program.Check(where, "PLACEDWALLS wiring: PlaceSkill calls Note on confirm and Note/NoteFallback on DebtFill watch-cut fallback before Placed return");
        // no other file names the book; the Core ledger only through the book
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var users = new List<string>();
        foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(f), s = NoComments(File.ReadAllText(f));
            if (name == "AIPlacedWallBook.cs" || name == "AIPlacedWalls.cs" || name == "AIPlacedObjectBook.cs" || name == "AIFarmPlotBook.cs" || name == "AIDigFillDebtBook.cs") continue;   // ②단계 N0: the object book shares the batch writer and the disk files (PLACEDOBJ checks it); the farm ledger (AIFarmPlotBook) and dig-fill debt book (AIDigFillDebtBook) too
            // 기지 설계 B8b: the base design reads the ledger (its dig facts) at its map read and writes the waiting batch on leaving the
            // world — AIBasePlan.cs names the book only for Ledger · State · ForgetGone · FlushNow, each once
            if (BasePlanSources.IsFile(dir, f, "AIBasePlan.cs", "AIBasePlan.Judge.cs"))
            {
                var calls = Regex.Matches(s, @"\bAIPlacedWallBook\.\w+").Cast<Match>().Select(m => m.Value).OrderBy(v => v, StringComparer.Ordinal).ToList();
                bool ok = string.Join(",", calls) == (name == "AIBasePlan.cs" ? "AIPlacedWallBook.FlushNow" : "AIPlacedWallBook.ForgetGone,AIPlacedWallBook.Ledger,AIPlacedWallBook.State");
                if (!ok) users.Add(name + ":book(" + string.Join(",", calls) + ")");
            }
            // review-b8b 좋음 8: S4's frame tells the book whether a world is hosted (the batch written at once on leaving, both
            // switches off too) — HostedFrame only, once
            else if (name == "AIBaseArea.cs")
            {
                var calls = Regex.Matches(s, @"\bAIPlacedWallBook\.\w+").Cast<Match>().Select(m => m.Value).ToList();
                if (string.Join(",", calls) != "AIPlacedWallBook.HostedFrame") users.Add(name + ":book(" + string.Join(",", calls) + ")");
            }
            // 가상 벽 검수 중요 1 (HEAD 결정): the base area read takes the ledger's walls as a gap's person's end — Ledger only
            else if (name == "AIBaseAreaRead.cs")
            {
                var calls = Regex.Matches(s, @"\bAIPlacedWallBook\.\w+").Cast<Match>().Select(m => m.Value).ToList();
                if (string.Join(",", calls) != "AIPlacedWallBook.Ledger") users.Add(name + ":book(" + string.Join(",", calls) + ")");
            }
            else if (name == "AIWayLayer.Policy.cs")
            {
                var calls = Regex.Matches(s, @"\bAIPlacedWallBook\.\w+").Cast<Match>().Select(m => m.Value).ToList();
                if (string.Join(",", calls) != "AIPlacedWallBook.ContainsWall") users.Add(name + ":book(" + string.Join(",", calls) + ")");
            }
            else if (name == "AITunnelSkill.cs")
            {
                var calls = Regex.Matches(s, @"\bAIPlacedWallBook\.\w+").Cast<Match>().Select(m => m.Value).OrderBy(v => v, StringComparer.Ordinal).ToList();
                if (string.Join(",", calls) != "AIPlacedWallBook.Note,AIPlacedWallBook.NoteFallback") users.Add(name + ":book(" + string.Join(",", calls) + ")");
            }
            else if (Regex.IsMatch(s, @"\bAIPlacedWallBook\b") && name != "AIPlace.cs") users.Add(name + ":book");
            // 합본 ⑦ (digfill 8759273e): DigFillRules.PlacedWall is the dig-fill rule's method (Core/AIDigFill.cs, no ledger), not the ledger's type
            if (Regex.IsMatch(s, @"\b(AIPlacedWalls|(?<!DigFillRules\.)PlacedWall|AIBatchWriter)\b") && !f.Contains(Path.DirectorySeparatorChar + "Core" + Path.DirectorySeparatorChar)) users.Add(name + ":ledger");
        }
        Program.Check(users.Count == 0, "PLACEDWALLS wiring: the book is reached from PlaceSkill alone; no other game file names the ledger — " + string.Join(", ", users));
        // wall tile items only, before anything else; never an exception out; no game state touched
        string nb = NoComments(book);
        int note = nb.IndexOf("public static void Note(World server, ObjectID item, int2 tile)", StringComparison.Ordinal);
        int tryAt = nb.IndexOf("try", note, StringComparison.Ordinal), guard = nb.IndexOf("if (info == null || info.tileType != TileType.wall) return;", note, StringComparison.Ordinal);
        int firstEffect = nb.IndexOf("AIPlayerSpikeMod.WorldId", note, StringComparison.Ordinal);
        Program.Check(note > 0 && tryAt > note && tryAt - note < 120 && guard > tryAt && guard < firstEffect && nb.Contains("catch (Exception e) { AIPlayerSpikeMod.LogError(\"PLACEDWALLS: note failed\", e); }"),
            "PLACEDWALLS wiring: Note keeps wall tile items only (ObjectInfo.tileType == wall) before reading anything else, all inside one try (logged, never thrown)");
        Program.Check(!Regex.IsMatch(nb, @"EntityManager|\.Set\w*Data|AIMemory\.|AIEdge\.|AIBody\.|StartSkill|Finish\(|BodyInput|AIGoals\.") && Regex.Matches(nb, @"new AITileReader\(server\)").Count == 1
                      && Regex.IsMatch(nb, @"tr\.HasWall\(") && !Regex.IsMatch(nb, @"\.Loaded\("),
            "PLACEDWALLS same behaviour: the book touches no game state (no entity writes, no memory, no edge plan, no body input); it reads walls only (HasWall), the file is its one effect");
    }
}
