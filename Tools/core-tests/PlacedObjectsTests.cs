// PLACEDOBJ: 기지 설계 ②단계 N0 (design.md 2026-11-16-기지설계-2단계 3.2 '장부', 4.5, 6장 N0): Core/AIPlacedObjects.cs — the
// placed-object ledger round trip, 128 tiles of a world base, origin ai / unknown, moved, a tile placed again, the rows inside a read
// with no object of their item dropped (outside kept), a lenient read, the store; the wiring: one line beside each of PlaceSkill's
// three confirms (chest, pot, station), the forget at the base design's read, the flush with the wall ledger's; no game state touched.
// The lines of the facilities gone (gone · next · looked) and the rows only seen: FACILITYLEDGER.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class PlacedObjectsTests
{
    public static void Run() { RoundTrip(); Spills(); NearBase(); Forget(); ReadLeniently(); Store(); Wiring(); }

    static readonly (int x, int y)[] Bases = { (0, 0), (300, 40) };

    static void RoundTrip()
    {
        var b = new AIPlacedObjects();
        b.Note(5, 3, "Furnace", "Gemini", AIPlacedObjects.Ai, 1794700000, 0, Bases);
        b.Note(-2, 3, "InventoryChest", "Claude", AIPlacedObjects.Unknown, 1794700001, 1794700001, Bases);
        b.Note(1, -7, "CookingPot", "", "weird", 1794700002, -5, Bases);
        string t = b.Write();
        var res = AIPlacedObjects.TryRead(t, out var back);
        Program.Check(res == AIBasePlanSet.ReadResult.Ok && back.Write() == t && back.Count == 3 && back.At(5, 3).By == "Gemini" && back.At(5, 3).Origin == "ai" && back.At(5, 3).Moved == 0
                      && back.At(-2, 3).Origin == "unknown" && back.At(-2, 3).Moved == 1794700001 && back.At(1, -7).Origin == "ai" && back.At(1, -7).Moved == 0,
            "PLACEDOBJ round trip: [x,y,item,member,origin,unix,moved] rows read back and written again byte for byte; an origin not ai/unknown is ai, a moved below 0 is 0");
        Program.Check(t.StartsWith("{\"v\":1,\"objects\":[\n[1,-7,\"CookingPot\",\"\",\"ai\",1794700002,0],\n[-2,3,") && t.Contains("[5,3,\"Furnace\",\"Gemini\",\"ai\",1794700000,0]")
                      && AIPlacedObjects.RelPath("w1") == Path.Combine("AIPlayers", "w1", "placed-objects.json"),
            "PLACEDOBJ round trip: the shape of design 3.2, rows sorted by y then x; AIPlayers/<world>/placed-objects.json");
        var empty = new AIPlacedObjects().Write();
        Program.Check(empty == "{\"v\":1,\"objects\":[]}\n" && AIPlacedObjects.TryRead(empty, out var e0) == AIBasePlanSet.ReadResult.Ok && e0.Count == 0, "PLACEDOBJ round trip: an empty ledger");
    }

    static void Spills()
    {
        var b = new AIPlacedObjects();
        b.Note(4, 5, "InventoryChest", "Alice", AIPlacedObjects.Ai, 1766700000, 0, Bases);
        int id1 = b.NextId();
        var s = new FacilitySpill
        {
            N = id1,
            X = 4,
            Y = 5,
            Item = "InventoryChest",
            At = 1766700010,
            Items = new Dictionary<string, int> { { "CopperOre", 3 }, { "Torch", 2 } },
            ClaimBy = "Alice",
            ClaimSrc = "llm:Alice#9",
            LastWhy = FacilityGone.Ended,
            LastBy = "Bob",
            Extra = new Dictionary<string, object> { { "custom", "keep" } },
        };
        b.Spills.Add(s);
        b.Looked["main"] = new FacilityLooked { X = 0, Y = 0, Unix = 1766700000 };
        string json = b.Write();
        var res = AIPlacedObjects.TryRead(json, out var back);
        Program.Check(id1 == 1 && res == AIBasePlanSet.ReadResult.Ok && back.Write() == json
            && back.Spills.Count == 1 && back.Spills[0].N == 1 && back.Spills[0].X == 4 && back.Spills[0].Y == 5
            && back.Spills[0].Item == "InventoryChest" && back.Spills[0].Items["CopperOre"] == 3 && back.Spills[0].Items["Torch"] == 2
            && back.Spills[0].ClaimBy == "Alice" && back.Spills[0].ClaimSrc == "llm:Alice#9"
            && back.Spills[0].LastWhy == "ended" && back.Spills[0].LastBy == "Bob" && back.Next == 2
            && back.Looked.TryGetValue("main", out var lk) && lk.X == 0 && lk.Y == 0,
            "PLACEDOBJ spills round trip: NextId starts at 1, spills serialize/deserialize with claim/last/Extra and looked object preserved");

        // Legacy save without spills key loads with empty Spills; duplicate N across gone/spills dropped and Next adjusted
        var legacyRes = AIPlacedObjects.TryRead("{\"v\":1,\"objects\":[],\"next\":5,\"looked\":{\"main\":{\"x\":0,\"y\":0,\"unix\":1}}}", out var legacy);
        Program.Check(legacyRes == AIBasePlanSet.ReadResult.Ok && legacy.Spills.Count == 0 && legacy.Next == 5,
            "PLACEDOBJ spills legacy save without spills key loads cleanly");

        var warn = new List<string>();
        string dup = "{\"v\":1,\"objects\":[],\"gone\":[{\"n\":7,\"x\":1,\"y\":1,\"item\":\"Furnace\",\"st\":\"wait\"}],\"spills\":[" +
            "{\"n\":7,\"x\":2,\"y\":2,\"item\":\"InventoryChest\",\"at\":1,\"items\":{\"Wood\":1}}," +
            "{\"n\":0,\"x\":2,\"y\":2,\"item\":\"InventoryChest\",\"at\":1,\"items\":{\"Wood\":1}}," +
            "{\"n\":8,\"x\":2,\"y\":2,\"item\":\"InventoryChest\",\"at\":1,\"items\":{}}," +
            "{\"n\":9,\"x\":3,\"y\":4,\"item\":\"InventoryChest\",\"at\":10,\"items\":{\"Wood\":2}}," +
            "{\"n\":9,\"x\":5,\"y\":6,\"item\":\"InventoryChest\",\"at\":10,\"items\":{\"Wood\":2}}],\"next\":3}";
        var dupRes = AIPlacedObjects.TryRead(dup, out var clean, warn);
        Program.Check(dupRes == AIBasePlanSet.ReadResult.Ok && clean.Gone.Count == 1 && clean.Spills.Count == 1
            && clean.Spills[0].N == 9 && clean.Next == 10 && warn.Count == 4,
            $"PLACEDOBJ spills validation: duplicate N across gone/spills and malformed spills dropped ({warn.Count} warnings)");
    }

    static void NearBase()
    {
        var b = new AIPlacedObjects();
        bool a1 = b.Note(128, 0, "Furnace", "G", "ai", 1, 0, Bases), a2 = b.Note(129, 0, "Furnace", "G", "ai", 1, 0, Bases), a3 = b.Note(300, 160, "Furnace", "G", "ai", 1, 0, Bases);
        bool a4 = b.Note(1, 1, "Furnace", "G", "ai", 1, 0, null), a5 = b.Note(1, 1, "", "G", "ai", 1, 0, Bases), a6 = b.Note(1, 1, null, "G", "ai", 1, 0, Bases);
        Program.Check(a1 && !a2 && a3 && !a4 && !a5 && !a6 && b.Count == 2, "PLACEDOBJ 128 tiles: kept within 128 tiles of the main base or an outpost; no bases or no item → not kept");
        b.Note(2, 2, "Furnace", "Gemini", "ai", 10, 0, Bases);
        b.Note(2, 2, "WoodenWorkBench", "Claude", "ai", 20, 0, Bases);
        Program.Check(b.At(2, 2).Item == "WoodenWorkBench" && b.At(2, 2).By == "Claude" && b.At(2, 2).Unix == 20, "PLACEDOBJ a tile placed again: the newer row replaces the old");
        var older = new AIPlacedObjects(); older.Note(2, 2, "Furnace", "X", "ai", 5, 0, Bases); older.Note(9, 9, "Furnace", "X", "ai", 5, 0, Bases);
        b.Merge(older);
        Program.Check(b.At(2, 2).Item == "WoodenWorkBench" && b.At(9, 9) != null, "PLACEDOBJ merge (notes made before the file was read): the later row of a tile wins, new tiles are added");
    }

    static void Forget()
    {
        var b = new AIPlacedObjects();
        b.Note(1, 1, "Furnace", "G", "ai", 1, 0, Bases); b.Note(3, 1, "Furnace", "G", "ai", 1, 0, Bases); b.Note(5, 1, "CookingPot", "G", "ai", 1, 0, Bases); b.Note(60, 60, "Furnace", "G", "ai", 1, 0, Bases);
        // the read: a 21×21 window round (0,0); (1,1) still the furnace, (3,1) now a chest (a person put another object there), (5,1) empty
        var a = AreaInput.Blank("t", 0, 0, 10);
        BasePlanMapTests.Obj(a, "Furnace", "station", 1, 1); BasePlanMapTests.Obj(a, "InventoryChest", "chest", 3, 1);
        var gone = b.ForgetRead(a);
        Program.Check(gone.Count == 2 && gone[0] == (3, 1) && gone[1] == (5, 1) && b.At(1, 1) != null && b.At(60, 60) != null && b.Count == 2,
            "PLACEDOBJ seen again (a base read): a row whose tile holds no object of its item now is dropped (another item there, or none); its item still there kept; outside the read kept (not seen)");
        Program.Check(b.ForgetRead(null).Count == 0 && b.Forget(null, null).Count == 0 && b.Count == 2, "PLACEDOBJ seen again: no read → nothing dropped");
    }

    static void ReadLeniently()
    {
        string t = "{\"v\":1,\"objects\":[[1,2,\"Furnace\",\"G\",\"ai\",5,0],[1.5,2,\"Furnace\",\"G\",\"ai\",5,0],[3,4,\"Furnace\",\"G\",\"person\",5,0],[3,5,\"Furnace\",\"G\",\"ai\",5,-1],[3,6,\"\",\"G\",\"ai\",5,0],[3,7,\"W\"],\"x\",[7,8,\"CookingPot\",\"C\",\"unknown\",6,9]],\"note\":\"이후 판 칸\"}";
        var w = new List<string>();
        var res = AIPlacedObjects.TryRead(t, out var b, w);
        Program.Check(res == AIBasePlanSet.ReadResult.Ok && b.Count == 2 && b.At(1, 2) != null && b.At(7, 8).Origin == "unknown" && b.At(7, 8).Moved == 9 && w.Count == 6 && b.Write().Contains("\"note\":\"이후 판 칸\""),
            "PLACEDOBJ lenient read: a row out of shape (not whole, an origin not ai/unknown, moved below 0, no item, short, not a row) is dropped alone (a warning each); an unknown field is kept");
        Program.Check(AIPlacedObjects.TryRead("{\"v\":2,\"objects\":[]}", out var f) == AIBasePlanSet.ReadResult.Future && f == null
                      && AIPlacedObjects.TryRead("{\"objects\":[]}", out _) == AIBasePlanSet.ReadResult.Unreadable && AIPlacedObjects.TryRead("{\"v\":1,\"walls\":[]}", out _) == AIBasePlanSet.ReadResult.Unreadable,
            "PLACEDOBJ lenient read: a newer v is Future; no v or no objects list is unreadable");
    }

    static void Store()
    {
        var files = new Dictionary<string, string>(); var log = new List<string>(); bool fail = false;
        var io = BasePlanTests.Io(files, log, () => fail);
        const string P = "placed-objects.json";
        var r0 = AIPlacedObjects.TryLoad(P, io, out var b0);
        b0.Note(1, 2, "Furnace", "G", "ai", 5, 0, Bases);
        bool saved = AIBasePlanStore.SaveText(P, b0.Write(), io);
        var r1 = AIPlacedObjects.TryLoad(P, io, out var b1);
        files[P] = "{\"v\":1,\"objects\":["; var r2 = AIPlacedObjects.TryLoad(P, io, out var b2);
        fail = true; files[P] = b0.Write(); var r3 = AIPlacedObjects.TryLoad(P, io, out var b3); fail = false;
        Program.Check(r0 == AIBasePlanStore.Load.None && b0 != null && saved && r1 == AIBasePlanStore.Load.Read && b1.At(1, 2) != null && r2 == AIBasePlanStore.Load.Bad && b2.Count == 0
                      && files.ContainsKey(P + ".bad") && r3 == AIBasePlanStore.Load.Unreadable && b3 == null && log.Exists(l => l.StartsWith("PLACEDOBJ:")),
            "PLACEDOBJ store: no file → empty; saved through path.tmp and read back; a cut file kept as .bad; an IO failure reads nothing (logged PLACEDOBJ)");
        string book = NoComments(Src("AIPlacedObjectBook.cs"));
        Program.Check(book.Contains("_broken = load == AIBasePlanStore.Load.Bad;") && book.Contains("return _read && !_broken ? b : null;") && book.Contains("_read = false; _broken = false;")
                      && book.Contains("static readonly Dictionary<string, AIBatchWriter> Writers") && book.IndexOf("left.Flush(", StringComparison.Ordinal) < book.IndexOf("if (_world != w) { _world = w;", StringComparison.Ordinal),
            "PLACEDOBJ book: a broken file kept as .bad gives no ledger; one 5 s batch per world's file, the world left has its batch written before the new world is taken");
    }

    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");

    static void Wiring()
    {
        string place = NoComments(Src("AIPlace.cs"));
        // one line beside each of PlaceSkill's three confirms, with the entity position of the object just placed, before the Placed return
        // ②단계 N8 (4.5): a person's object moved here (MovedOrigin) — not this member's chest / pot / station memory, the ledger row a person's
        bool chest = place.Contains("if (ch != null) { bool mo = AIBasePlan.MovedOrigin(AIBody.TileOf(ch.pos), _item); AIBase.NoteOpened(server, ch.entity, !mo); AIPlacedObjectBook.Note(_item, ch.pos, mo); return Placed(");
        bool PlacementWired(string observed, string ownWrites)
        {
            string origin = $"AIBasePlan.MovedOrigin(AIBody.TileOf({observed}.pos), _item)";
            string ledger = $"AIPlacedObjectBook.Note(_item, {observed}.pos, mo)";
            return Regex.IsMatch(place, Regex.Escape(origin) + @";\s*if\s*\(!mo\)\s*" + ownWrites + @"\s*" + Regex.Escape(ledger));
        }
        bool pot = PlacementWired("pv", @"\{\s*AICook\.NotePlaced\(server, pv\.entity\);\s*AIMemory\.NotePlaced\(pv\.id, pv\.pos[^;]*\);\s*\}");
        bool station = PlacementWired("st", @"AIMemory\.NotePlaced\(st\.id, st\.pos[^;]*\);");
        Program.Check(chest && pot && station && Regex.Matches(place, @"\bAIPlacedObjectBook\.").Count == 3,
            "PLACEDOBJ wiring: one note beside each of PlaceSkill's confirms of a chest, a pot and a station (the entity's position), three in all");
        string plan = BasePlanSources.Judge;
        int readDone = plan.IndexOf("static void ReadDone(JudgeFlow flow, JudgeJob job, AreaInput a)", StringComparison.Ordinal);
        int nul = plan.IndexOf("if (a == null) { flow.Unread(job, NowMs, \"the read stopped\"); return; }", readDone, StringComparison.Ordinal);
        int fg = plan.IndexOf("AIPlacedObjectBook.ForgetRead(a);", readDone, StringComparison.Ordinal);
        int look = plan.IndexOf("var look = LookNow();", readDone, StringComparison.Ordinal);
        string wall = NoComments(Src("AIPlacedWallBook.cs"));
        int flushAt = wall.IndexOf("public static void FlushNow()", StringComparison.Ordinal);
        Program.Check(readDone > 0 && nul > readDone && fg > nul && look > fg && string.Join(",", Regex.Matches(BasePlanSources.AllCode, @"\bAIPlacedObjectBook\.\w+").Cast<Match>().Select(m => m.Value).OrderBy(x => x, StringComparer.Ordinal)) == "AIPlacedObjectBook.ForgetRead,AIPlacedObjectBook.Ledger,AIPlacedObjectBook.Ledger,AIPlacedObjectBook.Ledger,AIPlacedObjectBook.Ledger"
                      && plan.Contains("input.Ledger ?? AIPlacedObjectBook.Ledger(_world)")
                      && plan.Contains("static AIPlacedObjects PlacedLedger() => AIPlacedObjectBook.Ledger(_world);") && BasePlanSources.World.Contains("Ledger = PlacedLedger(),")   // 기지범위 구현 3: LookNow's P4 ledger, read in Judge
                      && wall.IndexOf("AIPlacedObjectBook.FlushNow();", flushAt, StringComparison.Ordinal) > flushAt && Regex.Matches(wall, @"\bAIPlacedObjectBook\.").Count == 1,
            "PLACEDOBJ wiring: the base read drops vanished entries before using the ledger, reuses the ledger for temporary facilities, and flushes it with the wall ledger");
        // no other game file names the book (until N5 reads its ledger)
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var users = new List<string>();
        foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(f), s = NoComments(File.ReadAllText(f));
            if (name == "AIPlacedObjectBook.cs" || name == "AIPlacedObjects.cs" || name == "AIPlace.cs" || BasePlanSources.IsFile(dir, f, "AIBasePlan.Judge.cs") || name == "AIPlacedWallBook.cs") continue;
            if (BasePlanSources.IsFile(dir, f, "AIBasePlan.Commands.cs"))
            {
                var calls = Regex.Matches(s, @"\bAIPlacedObjectBook\.\w+").Cast<Match>().Select(m => m.Value);
                if (!calls.SequenceEqual(new[] { "AIPlacedObjectBook.Ledger" })) users.Add(name);
                continue;
            }
            if (name == "AIBaseTidyRun.cs") { if (Regex.Matches(s, @"\bAIPlacedObjectBook\.\w+").Cast<Match>().Any(x => x.Value != "AIPlacedObjectBook.Moved")) users.Add(name); continue; }   // TPC R1: a base move drops the old tile's row (Moved) only
            if (name == "AIFacilityBook.cs") { if (Regex.Matches(s, @"\bAIPlacedObjectBook\.\w+").Cast<Match>().Any(x => x.Value != "AIPlacedObjectBook.Ledger" && x.Value != "AIPlacedObjectBook.Changed")) users.Add(name); continue; }   // the facility looks: the ledger read, and written by the book
            if (name == "AIBaseAreaRead.cs") { if (Regex.Matches(s, @"\bAIPlacedObjectBook\.\w+").Cast<Match>().Any(x => x.Value != "AIPlacedObjectBook.Ledger")) users.Add(name); continue; }   // the base range read marks the AI members' stations (Ledger read only)
            if (name == "AIFirstRepair.cs") { if (Regex.Matches(s, @"\bAIPlacedObjectBook\.\w+").Cast<Match>().Any(x => x.Value != "AIPlacedObjectBook.EverPlaced" && x.Value != "AIPlacedObjectBook.NoteFirst")) users.Add(name); continue; }   // 수리대 챙기기 (설계 2.4): the firsts only (EverPlaced · NoteFirst; FIRSTREPAIR)
            if (Regex.IsMatch(s, @"\bAIPlacedObjectBook\b")) users.Add(name);
        }
        Program.Check(users.Count == 0, "PLACEDOBJ wiring: no other game file names the book — " + string.Join(", ", users));
        string nb = NoComments(Src("AIPlacedObjectBook.cs"));
        Program.Check(!Regex.IsMatch(nb, @"EntityManager|\.Set\w*Data|AIMemory\.|AIEdge\.|StartSkill|Finish\(|BodyInput|AIGoals\.|AICook\.|AIShare\.") && nb.Contains("catch (Exception e) { AIPlayerSpikeMod.LogError(\"PLACEDOBJ: note failed\", e); }")
                      && nb.Contains("catch (Exception e) { AIPlayerSpikeMod.LogError(\"PLACEDOBJ: forget failed\", e); }"),
            "PLACEDOBJ same behaviour: the book touches no game state (no entity writes, no memory, no edge plan, no body input), each entry inside one try (logged, never thrown)");
    }
}
