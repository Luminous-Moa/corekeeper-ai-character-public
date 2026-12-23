// 기억 SQLite 단계 B6 (2026-11-23; design work/2026-11/2026-11-16-기억조회이전/design-v3.md 2.1 W12, J7, 7 U3; design-v2.md 3.2
// W12, 8 Q1 and its cost table): the attach snapshot — what the game held of a member when it was attached, put in by the
// writer only where the database's current state lacks it (everything on the member's first attach in this database, the
// differences after; additions only). Real winsqlite3. The game side (AIMemSql.AttachSnapshot / TrySnapshot behind
// AIMemSql.On, reading the memories as they are loaded) is held by compile-check and the 묶음④ result (U3).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

public static class MemSnapshotTests
{
    private static void C(bool ok, string what) => Program.Check(ok, what);
    private static AISqlite Ro(string path) => AISqlite.Open(path, create: false, readOnly: true);
    private static long N(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.ScalarLong(sql, -1, a); }
    private static string S(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.Scalar(sql, a); }
    private static List<string[]> Rows(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.Rows(sql, a); }
    private static string Join(IEnumerable<string[]> rows) => string.Join(" | ", rows.Select(r => string.Join(",", r.Select(x => x ?? "∅"))));

    public static void Run() { FirstAndAgain(); Differences(); LaterLook(); PreChecks(); Cost(); Replay(); HeardTable(); ImmuneOresClearedOnSnapshot(); SnapThingAndFindFastPath(); }

    private static AIMemSnapshot.Tile T(string mark, int x, int y, long seen, string what = null, int whatId = 0, int ts = -1) => new AIMemSnapshot.Tile { Mark = mark, X = x, Y = y, Seen = seen, What = what, WhatId = whatId, Tileset = ts };
    private static AIMemSnapshot Memory(long utc)
    {
        var s = new AIMemSnapshot { Part = "memory", Utc = utc };
        s.Tiles.Add(T("ore", 10, 20, 900, "CopperOre", 33, 0)); s.Tiles.Add(T("ore", 11, 20, 901));   // a remembered ore wall whose kind was not read
        s.Tiles.Add(T("water", 1, 1, 800)); s.Tiles.Add(T("water", 1, 2, 801)); s.Tiles.Add(T("farm", 5, 5, 700));
        s.Things.Add(new AIMemSnapshot.Thing { Object = "station", KindName = "Workbench", KindId = 1001, X = 3, Y = 3, Seen = 950, Placed = true });
        s.Things.Add(new AIMemSnapshot.Thing { Object = "station", KindName = "CookingPot", KindId = 1002, X = 4, Y = 3, Seen = 951 });
        var c = new AIMemSnapshot.Thing { Object = "chest", KindName = "WoodenChest", KindId = 1100, X = 6, Y = 6, Seen = 960, Opened = 955, Slots = 18, Free = 16 };
        c.Items.Add(new KeyValuePair<string, int>("CopperBar", 12)); c.ItemIds.Add(100); c.Items.Add(new KeyValuePair<string, int>("Wood", 5)); c.ItemIds.Add(101);
        s.Things.Add(c);
        s.Things.Add(new AIMemSnapshot.Thing { Object = "chest", KindName = "WoodenChest", KindId = 1100, X = 8, Y = 6, Seen = 961, Placed = true });
        return s;
    }
    private static AIMemSnapshot Avoid(long utc, int r = 6)
    {
        var s = new AIMemSnapshot { Part = "avoid", Utc = utc };
        s.Zones.Add(new AIMemSnapshot.Zone { At = "tile:40,-20", X = 40, Y = -20, HasTile = true, R = r, Why = "슬라임 보스", Set = 500 });
        s.Zones.Add(new AIMemSnapshot.Zone { At = "core", R = 3, Why = "", Set = 501 });
        return s;
    }
    private static string Payload(string db, string part, int nth) => S(db, "SELECT payload_json FROM events WHERE kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = ? ORDER BY event_id LIMIT 1 OFFSET ?", part, nth);

    // MDB-SN1 (W12, Q1): the first attach puts in everything (state_snapshot first true, written = held); the same state at the
    // next attach puts in nothing (first false, written 0) — never stacked per session
    private static void FirstAndAgain()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true); var f = new AIMemFeed(w, "claude");
        f.Snapshot(Memory(1000)); f.Snapshot(Avoid(1000));
        string marks = Join(Rows(db, "SELECT t.mark, t.x, t.y, k.source_id, t.tileset, t.state, e.kind, t.first_utc, t.change_utc, t.last_seen_utc FROM tile_marks t JOIN events e ON e.event_id = t.first_event LEFT JOIN entities k ON k.entity_id = t.what_entity ORDER BY t.mark, t.x, t.y"));
        C(marks == "farm,5,5,∅,∅,present,state_snapshot,700,700,700 | ore,10,20,CopperOre,0,present,state_snapshot,900,900,900 | ore,11,20,∅,∅,present,state_snapshot,901,901,901 | water,1,1,∅,∅,present,state_snapshot,800,800,800 | water,1,2,∅,∅,present,state_snapshot,801,801,801",
            $"MDB-SN1 tile marks of the snapshot: present, their evidence the state_snapshot, first / change / last seen = the game's own time (memory.json's seen / since) [{marks}]");
        string obs = Join(Rows(db, "SELECT e.kind, e.source_id, o.aspect, o.via, o.identity, o.x, o.y, o.observed_utc, o.slots, o.free, (SELECT COUNT(*) FROM observation_items i WHERE i.observation_id = o.observation_id) FROM observations o JOIN entities e ON e.entity_id = o.entity_id ORDER BY o.observation_id"));
        C(obs == "station,snap:Workbench@3,3,presence,attach_snapshot,first,3,3,950,∅,∅,0 | station,snap:CookingPot@4,3,presence,attach_snapshot,first,4,3,951,∅,∅,0 | chest,snap:WoodenChest@6,6,contents,attach_snapshot,first,6,6,955,18,16,2 | chest,snap:WoodenChest@6,6,presence,attach_snapshot,session,6,6,960,18,16,0 | chest,snap:WoodenChest@8,6,presence,attach_snapshot,first,8,6,961,∅,∅,0",
            $"MDB-SN1 stations and chests: snap:<kind>@x,y instances via attach_snapshot — a chest opened before: its last contents at that time (B11: then a presence at its last seen when that is another time), else presence [{obs}]");
        C(Join(Rows(db, "SELECT x, y FROM v_station_current ORDER BY x")) == "3,3 | 4,3" && N(db, "SELECT amount FROM v_stock_current WHERE kind_name = 'CopperBar'") == 12
          && Join(Rows(db, "SELECT en.source_id FROM event_entities ee JOIN events e ON e.event_id = ee.event_id JOIN entities en ON en.entity_id = ee.entity_id WHERE ee.role = 'placed' AND e.kind = 'state_snapshot' ORDER BY en.source_id")) == "snap:WoodenChest@8,6 | snap:Workbench@3,3",
            "MDB-SN1 the views see them (v_station_current, v_stock_current 12 copper bars); memory.json's placed as the placed role on the state_snapshot event");
        string zones = Join(Rows(db, @"SELECT e.source, e.kind, json_extract(e.payload_json, '$.r'), json_extract(e.payload_json, '$.snapshot'), en.source_id, p.x, p.y, p.cx, p.cy FROM events e
JOIN event_entities ee ON ee.event_id = e.event_id AND ee.role = 'zone' JOIN entities en ON en.entity_id = ee.entity_id LEFT JOIN event_places p ON p.event_id = e.event_id WHERE e.kind = 'avoid_set' ORDER BY e.event_id"));
        C(zones == "mem,avoid_set,6,1,tile:40,-20,40,-20,2,-2 | mem,avoid_set,3,1,core,∅,∅,∅,∅" && N(db, "SELECT COUNT(*) FROM events WHERE source = 'exp'") == 0,
            $"MDB-SN1 avoid zones: avoid_set events of source mem (snapshot:true; never read as experience rows), the zone role and place as an exp avoid_set gets [{zones}]");
        C(Payload(db, "memory", 0) == "{\"part\":\"memory\",\"first\":true,\"held\":{\"ore\":2,\"water\":2,\"farm\":1,\"station\":2,\"chest\":2,\"zone\":0,\"find\":0,\"nodamage\":0},\"finds_kept\":false,\"written\":{\"tiles\":5,\"objects\":4,\"zones\":0,\"finds\":0,\"nodamage\":0}}"
          && Payload(db, "avoid", 0) == "{\"part\":\"avoid\",\"first\":true,\"held\":{\"ore\":0,\"water\":0,\"farm\":0,\"station\":0,\"chest\":0,\"zone\":2},\"written\":{\"tiles\":0,\"objects\":0,\"zones\":2}}",
            $"MDB-SN1 the state_snapshot payloads: first, what was held, what was written [{Payload(db, "memory", 0)}] [{Payload(db, "avoid", 0)}]");
        long rows0 = Count(db);
        f.Snapshot(Memory(2000)); f.Snapshot(Avoid(2000));
        w.Stop(2000);
        C(Count(db) == rows0 + 2 && Payload(db, "memory", 1).Contains("\"first\":false") && Payload(db, "memory", 1).EndsWith("\"written\":{\"tiles\":0,\"objects\":0,\"zones\":0,\"finds\":0,\"nodamage\":0}}")
          && Payload(db, "avoid", 1).EndsWith("\"written\":{\"tiles\":0,\"objects\":0,\"zones\":0}}") && N(db, "SELECT COUNT(*) FROM observations") == 5,
            $"MDB-SN1 the same state at the next attach: two state_snapshot events and nothing else (first false, written 0) [{Payload(db, "memory", 1)}]");
    }
    private static long Count(string db) => N(db, "SELECT (SELECT COUNT(*) FROM events) + (SELECT COUNT(*) FROM observations) + (SELECT COUNT(*) FROM tile_marks) + (SELECT COUNT(*) FROM event_entities) + (SELECT COUNT(*) FROM observation_items)");

    // MDB-SN2 (W12 "그 뒤 attach에서는 DB의 현재 상태와 다른 것만", "차이는 더하기만"): a later attach writes only what differs —
    // a tile the database lacks, an ore of another kind; a tile the database saw gone after the game's time stays gone; a
    // tile the game forgot stays in the database; a station kind current on its tile (an ECS key of a live look) is not added
    // again; a zone whose radius changed is set again, the same one not
    private static void Differences()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true); var f = new AIMemFeed(w, "claude");
        f.Snapshot(Memory(1000)); f.Snapshot(Avoid(1000));
        var gone = new AIMemMarks.Item { X = 1, Y = 2, State = "gone" };
        f.Marks("water", new List<AIMemMarks.Item> { gone }, 1500);                            // the database saw this water gone at 1500
        f.Station("e.1:7:1", "Furnace", 1003, 9, 9, "presence", "in_view", 1600);                 // a live look at a furnace
        f.Chest(null, "WoodenChest", 1100, 8, 6, "absence", "in_view", true, 1500);              // the database saw the placed chest's tile empty at 1500
        var s = new AIMemSnapshot { Part = "memory", Utc = 2000 };
        s.Tiles.Add(T("ore", 10, 20, 1900, "TinOre", 34, 0));   // the kind changed since (the game saw it at 1900)
        s.Tiles.Add(T("ore", 12, 20, 1901, "CopperOre", 33, 0));   // new
        s.Tiles.Add(T("water", 1, 2, 801));                        // the game's memory older than the gone the database saw
        s.Things.Add(new AIMemSnapshot.Thing { Object = "station", KindName = "Furnace", KindId = 1003, X = 9, Y = 9, Seen = 1600 });   // current already (live)
        s.Things.Add(new AIMemSnapshot.Thing { Object = "station", KindName = "Anvil", KindId = 1004, X = 3, Y = 3, Seen = 1700 });     // another kind on the workbench's tile
        s.Things.Add(new AIMemSnapshot.Thing { Object = "station", KindName = "Anvil", KindId = 1004, X = 9, Y = 9, Seen = 1000 });     // older than the live furnace look there
        s.Things.Add(new AIMemSnapshot.Thing { Object = "chest", KindName = "WoodenChest", KindId = 1100, X = 8, Y = 6, Seen = 961, Placed = true });   // older than the absence
        f.Snapshot(s); f.Snapshot(Avoid(2000, r: 8));
        w.Stop(2000);
        string marks = Join(Rows(db, "SELECT t.mark, t.x, t.y, k.source_id, t.state, e.kind, t.change_utc FROM tile_marks t JOIN events e ON e.event_id = t.change_event LEFT JOIN entities k ON k.entity_id = t.what_entity ORDER BY t.mark, t.x, t.y"));
        C(marks == "farm,5,5,∅,present,state_snapshot,700 | ore,10,20,TinOre,present,state_snapshot,1900 | ore,11,20,∅,present,state_snapshot,901 | ore,12,20,CopperOre,present,state_snapshot,1901 | water,1,1,∅,present,state_snapshot,800 | water,1,2,∅,gone,tiles_changed,1500",
            $"MDB-SN2 tiles: the other ore kind and the new tile written (change = the second snapshot); the water the database saw gone after the game's time stays gone; the tiles the game no longer holds stay [{marks}]");
        C(Payload(db, "memory", 1).EndsWith("\"written\":{\"tiles\":2,\"objects\":1,\"zones\":0,\"finds\":0,\"nodamage\":0}}") && Join(Rows(db, "SELECT e.source_id, o.identity FROM observations o JOIN entities e ON e.entity_id = o.entity_id WHERE o.x = 3 AND o.y = 3 ORDER BY o.observation_id")) == "snap:Workbench@3,3,first | snap:Anvil@3,3,first"
          && N(db, "SELECT COUNT(*) FROM observations o JOIN entities e ON e.entity_id = o.entity_id WHERE e.source_id LIKE 'snap:Furnace%' OR e.source_id = 'snap:Anvil@9,9'") == 0
          && Join(Rows(db, "SELECT o.aspect, o.observed_utc FROM observations o WHERE o.x = 8 AND o.y = 6 ORDER BY o.observation_id")) == "presence,961 | absence,1500",
            $"MDB-SN2 objects: the furnace current by its live look not added; the anvil on the workbench's tile added (another kind: first, not linked); 묶음④ review 사소-1: an anvil older than the furnace look on its tile and the chest older than the absence the database saw are not put back [{Payload(db, "memory", 1)}]");
        C(Join(Rows(db, "SELECT json_extract(payload_json, '$.at'), json_extract(payload_json, '$.r') FROM events WHERE kind = 'avoid_set' ORDER BY event_id")) == "tile:40,-20,6 | core,3 | tile:40,-20,8",
            "MDB-SN2 avoid zones: the zone whose radius changed set again (r 8), the same one (core r 3) not");
    }

    // MDB-SN3 (W12 키, R3): a live look (ECS key) at a chest the snapshot put in is the same occupancy, sameness not confirmed —
    // unconfirmed and linked; the stock is that look's, never added to the snapshot's
    private static void LaterLook()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true); var f = new AIMemFeed(w, "claude");
        f.Snapshot(Memory(1000));
        f.Chest("e.1:9:1", "WoodenChest", 1100, 6, 6, "contents", "opened", true, 1100, 18, 15, new[] { new KeyValuePair<string, int>("CopperBar", 12), new KeyValuePair<string, int>("Wood", 6) }, new[] { 100, 101 });
        w.Stop(2000);
        C(Join(Rows(db, "SELECT e.source_id, o.identity FROM observations o JOIN entities e ON e.entity_id = o.entity_id WHERE o.x = 6 AND o.y = 6 ORDER BY o.observation_id")) == "snap:WoodenChest@6,6,first | snap:WoodenChest@6,6,session | e.1:9:1,unconfirmed"
          && N(db, "SELECT COUNT(*) FROM entity_links WHERE relation = 'same_occupancy_unconfirmed'") == 1
          && N(db, "SELECT amount FROM v_stock_current WHERE kind_name = 'CopperBar'") == 12 && N(db, "SELECT amount FROM v_stock_current WHERE kind_name = 'Wood'") == 6,
            "MDB-SN3 the live look at the snapshot's chest: unconfirmed, linked; the stock is the live look's (12 copper, 6 wood), never doubled");
    }

    // MDB-SN4 (design v2 3.1a-3): snapshots that could only fail when applied are rejected before anything is written
    private static void PreChecks()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db);
        AIMemBatch B(AIMemSnapshot s) { var b = new AIMemBatch("claude", "snapshot"); b.Add(s); return b; }
        var noMember = Memory(1); var badPart = Memory(1); badPart.Member = "claude"; badPart.Part = "bag";
        var badMark = new AIMemSnapshot { Member = "claude", Part = "memory" }; badMark.Tiles.Add(T("gem", 1, 1, 1));
        var badObj = new AIMemSnapshot { Member = "claude", Part = "memory" }; badObj.Things.Add(new AIMemSnapshot.Thing { Object = "door", KindName = "Door" });
        var noKind = new AIMemSnapshot { Member = "claude", Part = "memory" }; noKind.Things.Add(new AIMemSnapshot.Thing { Object = "chest" });
        var badZone = new AIMemSnapshot { Member = "claude", Part = "avoid" }; badZone.Zones.Add(new AIMemSnapshot.Zone { At = "core", R = 0 });
        var cases = new List<(string what, AIMemBatch b, string why)>
        {
            ("no member", B(noMember), "without member"), ("a part outside memory / avoid", B(badPart), "part bag"), ("a tile mark outside ore / water / farm", B(badMark), "tile mark gem"),
            ("an object outside chest / station", B(badObj), "object door"), ("an object without its kind", B(noKind), "without its kind"), ("a zone of radius 0", B(badZone), "without place / radius"),
        };
        foreach (var c in cases) w.Post(c.b);
        new AIMemFeed(w, "claude").Snapshot(Avoid(5));
        C(w.Flush(5000), $"MDB-SN4 flushed ({w.StatusLine()})");
        var why = Rows(db, "SELECT reason FROM write_batches WHERE status = 'rejected' ORDER BY committed_sequence").Select(r => r[0]).ToList();
        C(why.Count == cases.Count && cases.Select((c, i) => why[i].Contains(c.why)).All(x => x) && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'state_snapshot'") == 1,
            $"MDB-SN4 rejected before writing: {string.Join(", ", cases.Select(c => c.what))}; the good snapshot after committed [{string.Join(" | ", why)}]");
        w.Stop(2000);
    }

    // MDB-SN5 (design v2 8 Q1 cost table; the 묶음④ ask "주 스레드 비용을 잰다"): a snapshot of the largest real memory (one
    // member of the 11-23 copy: 205 ores, 1922 water — its sizes; 17 stations, 5 chests with items, 3 zones): the main
    // thread's share (the records made and posted, as TrySnapshot does after its copies) and the writer's (first: all new;
    // again: nothing differs)
    private static void Cost()
    {
        var main = new List<double>(); var first = new List<double>(); var again = new List<double>();
        for (int run = 0; run < 3; run++)
        {
            string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db);
            var sw = Stopwatch.StartNew();
            var s = Big(1000); new AIMemFeed(w, "claude").Snapshot(s);
            main.Add(sw.Elapsed.TotalMilliseconds);
            sw.Restart(); w.Flush(20000); first.Add(sw.Elapsed.TotalMilliseconds);
            sw.Restart(); new AIMemFeed(w, "claude").Snapshot(Big(2000)); w.Flush(20000); again.Add(sw.Elapsed.TotalMilliseconds);
            C(w.Rejected == 0 && N(db, "SELECT COUNT(*) FROM tile_marks") == 2127 && Payload(db, "memory", 1).EndsWith("\"written\":{\"tiles\":0,\"objects\":0,\"zones\":0,\"finds\":0,\"nodamage\":0}}"),
                $"MDB-SN5 run {run + 1}: the large snapshot written whole the first time (2127 tiles), nothing the second");
            w.Stop(3000);
        }
        Console.WriteLine($"  MEMDB SNAPSHOT COST (205 ores + 1922 water + 17 stations + 5 chests): main thread (records + post) {string.Join(" / ", main.Select(x => x.ToString("F2")))} ms; writer first (all new) {string.Join(" / ", first.Select(x => x.ToString("F1")))} ms; writer again (nothing differs) {string.Join(" / ", again.Select(x => x.ToString("F1")))} ms");
    }
    // MDB-SN6 (design-v3 4.1 B6 "replay: 폴더 → DB → 행 수·순서"): Tools/core-tests/MemDbReplay on a small made-up world folder —
    // events in the file's order, the snapshot of memory.json / avoid-zones.json, known.json's grants, chat.jsonl's lines and
    // audience — every count and order as the files have them (the real copies: the 묶음④ result)
    private static void Replay()
    {
        string root = MemDbTests.TempRoot(), wd = System.IO.Path.Combine(root, "w-replay"), md = System.IO.Path.Combine(wd, "claude");
        System.IO.Directory.CreateDirectory(md);
        System.IO.File.WriteAllText(System.IO.Path.Combine(md, "events.jsonl"),
            "{\"id\":1,\"sess\":\"s1\",\"t\":100,\"play\":0,\"kind\":\"session_start\",\"run\":null,\"ents\":[],\"src\":\"game\",\"d\":{\"play\":0}}\n"
          + "{\"id\":2,\"sess\":\"s1\",\"t\":101,\"play\":1,\"kind\":\"avoid_set\",\"run\":null,\"ents\":[\"cell:2,-2\"],\"src\":\"llm\",\"d\":{\"at\":\"tile:40,-20\",\"tile\":[40,-20],\"r\":6,\"why\":\"boss\",\"set\":101}}\n"
          + "{\"id\":1,\"sess\":\"s2\",\"t\":200,\"play\":2,\"kind\":\"session_start\",\"run\":null,\"ents\":[],\"src\":\"game\",\"d\":{\"play\":2}}\n");
        System.IO.File.WriteAllText(System.IO.Path.Combine(md, "memory.json"), "{\"version\":1,\"oreXY\":[1,1,2,2],\"oreId\":[33,0],\"oreTs\":[0,0],\"oreSeen\":[90,91],\"waterXY\":[5,5,5,6,5,5],\"waterSeen\":[80,81,82],"
          + "\"stationId\":[1001],\"stationXY\":[3,3],\"stationSeen\":[95],\"stationPlaced\":[1],\"chestId\":[1100,1100],\"chestXY\":[6,6,8,6],\"chestSeen\":[96,97],\"chestPlaced\":[0,1],\"chestOpened\":[94,0],\"chestSlots\":[18,16,0,0],\"chestItems\":[0,100,12,0,101,5],"
          + "\"farmXY\":[9,9],\"farmSince\":[70],\"potId\":[1002],\"potXY\":[4,3],\"potSeen\":[93]}");
        System.IO.File.WriteAllText(System.IO.Path.Combine(md, AvoidStore.FileName), "{\"version\":1,\"zones\":[{\"at\":\"tile:40,-20\",\"x\":40,\"y\":-20,\"r\":6,\"why\":\"boss\",\"set\":101},{\"at\":\"core\",\"x\":0,\"y\":0,\"r\":3,\"why\":\"\",\"set\":150}]}");
        System.IO.File.WriteAllText(System.IO.Path.Combine(md, "known.json"), "{\"version\":1,\"seenId\":[33,1001],\"seenAt\":[90,95],\"heldId\":[100],\"heldAt\":[94],\"tiles\":[\"1:2\"],\"tilesAt\":[90],\"dropSrc\":[-1],\"dropItem\":[100],\"updated\":99}");
        System.IO.File.WriteAllText(System.IO.Path.Combine(wd, AIChatFile.FileName),
            "{\"v\":2,\"id\":\"ab.1\",\"sess\":\"ab\",\"seq\":1,\"t\":110,\"play\":3,\"play_of\":\"claude\",\"plays\":{\"claude\":3,\"gpt\":7},\"from_id\":\"host\",\"from\":\"L\",\"role\":\"host\",\"in_talk\":true,\"mention\":true,\"to\":[\"claude\"],\"to_names\":[\"Claude\"],\"to_all\":false,\"text\":\"@Claude hi\",\"tile\":[1,2]}\n"
          + "{\"v\":2,\"id\":\"ab.n1\",\"sess\":\"ab\",\"seq\":0,\"t\":111,\"play\":-1,\"play_of\":\"\",\"plays\":{},\"from_id\":\"game\",\"from\":\"게임\",\"role\":\"notice\",\"in_talk\":false,\"notice_kind\":\"game\",\"source\":\"x\",\"to\":[],\"to_names\":[],\"to_all\":false,\"text\":\"ItemPickedUp\",\"tile\":null}\n"
          + "{\"v\":2,\"id\":\"ab.n2\",\"sess\":\"ab\",\"seq\":0,\"t\":190,\"play\":3,\"play_of\":\"claude\",\"plays\":{\"claude\":3},\"from_id\":\"host\",\"from\":\"L\",\"role\":\"host\",\"in_talk\":false,\"mention\":false,\"to\":[],\"to_names\":[],\"to_all\":false,\"text\":\"while claude was off\",\"tile\":null}\n");
        string db = System.IO.Path.Combine(root, "replay.sqlite");
        var o = Console.Out; var sw = new System.IO.StringWriter(); Console.SetOut(sw);
        int rc; try { rc = MemDbReplay.Run(wd, db, null); } finally { Console.SetOut(o); }
        string text = sw.ToString();
        C(rc == 0 && text.Contains("claude: exp events 3/3 in the file's order=True") && text.Contains("ore 2/2, water 2/2, farm 1/1, stations 2/2, chests 2/2, zones in force 2/2 (the snapshot set 1)")
          && text.Contains("grants 5/5; finds 0/0, no-damage 0/0, exits 0/0, seen 0/0 (visited1=0) OK") && text.Contains("utterances 3/3 lines in the file's order=True; audience rows 1/1"),
            $"MDB-SN6 the replay tool on a made-up world: events in order (two sessions), the snapshot (a repeated water tile once, a pot beside the workbench, the opened chest's contents), the zone already set by events.jsonl not set again, grants, chat lines and audience (a line said while claude's play had stopped: away, no row — the time line rule) [{text.Replace("\r", "").Replace("\n", " / ")}]");
        C(N(db, "SELECT COUNT(*) FROM observation_items") == 2 && N(db, "SELECT COUNT(*) FROM utterance_audience WHERE member_id = 'gpt'") == 0,
            "MDB-SN6 the opened chest's two kinds; gpt (in plays, not in the folder: not attached) has no audience row");
    }

    // MDB-SN7 (묶음④ review 중요-1): the time line rule of the replay (MemDbReplay.HeardPresent, the bridge's heardRow in C#) on
    // the shared table Tools/core-tests/fixtures/heard-present-table.json — Tools/ai-bridge/test/replay-heard.test.mjs holds
    // memderive.mjs heardRow to the same answers
    private static void HeardTable()
    {
        var t = (Dictionary<string, object>)AIMemRules.Js.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "fixtures", "heard-present-table.json")));
        var tls = new Dictionary<string, List<(double, double)>>();
        foreach (var kv in (Dictionary<string, object>)t["timelines"]) tls[kv.Key] = ((List<object>)kv.Value).Cast<List<object>>().Select(r => ((double)r[0], (double)r[1])).ToList();
        var bad = new List<string>(); int n = 0;
        foreach (Dictionary<string, object> c in (List<object>)t["cases"])
        {
            n++;
            bool got = MemDbReplay.HeardPresent(tls[(string)c["tl"]], (double)c["t"], c["pm"] is double pm ? pm : (double?)null);
            if (got != (bool)c["present"]) bad.Add($"{c["tl"]} t {c["t"]} pm {c["pm"] ?? "null"}: {got} ({c["why"]})");
        }
        C(bad.Count == 0 && n >= 13, $"MDB-SN7 the replay's time line rule = the shared table ({n} cases){(bad.Count > 0 ? " BAD " + string.Join(" | ", bad) : "")}");
    }

    private static AIMemSnapshot Big(long utc)
    {
        var s = new AIMemSnapshot { Part = "memory", Utc = utc };
        for (int i = 0; i < 205; i++) s.Tiles.Add(T("ore", i, 100, 900 + i, i % 3 == 0 ? "TinOre" : "CopperOre", i % 3 == 0 ? 34 : 33, 0));
        for (int i = 0; i < 1922; i++) s.Tiles.Add(T("water", i % 60, -(i / 60), 800 + i));
        for (int i = 0; i < 17; i++) s.Things.Add(new AIMemSnapshot.Thing { Object = "station", KindName = i % 2 == 0 ? "Workbench" : "Furnace", KindId = 1001, X = 200 + i, Y = 3, Seen = 950 + i, Placed = i % 4 == 0 });
        for (int i = 0; i < 5; i++)
        {
            var c = new AIMemSnapshot.Thing { Object = "chest", KindName = "WoodenChest", KindId = 1100, X = 300 + i, Y = 6, Seen = 960, Opened = i < 3 ? 955 : 0, Slots = 18, Free = 10 };
            if (i < 3) for (int k = 0; k < 9; k++) { c.Items.Add(new KeyValuePair<string, int>("Item" + k, k + 1)); c.ItemIds.Add(500 + k); }
            s.Things.Add(c);
        }
        return s;
    }

    private static void ImmuneOresClearedOnSnapshot()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true); var f = new AIMemFeed(w, "claude");
        f.Snapshot(Memory(1000));
        var trSnap = new AIMemSnapshot { Part = "travel", Utc = 1100, CellSize = 1 };
        trSnap.ImmuneOresGone.Add(10); trSnap.ImmuneOresGone.Add(20);
        trSnap.ImmuneOresGone.Add(99); trSnap.ImmuneOresGone.Add(99);
        f.Snapshot(trSnap);
        string afterClear = Join(Rows(db, "SELECT x, y, state FROM tile_marks WHERE mark = 'ore' ORDER BY x, y"));
        f.Marks("ore", new List<AIMemMarks.Item> { new AIMemMarks.Item { X = 10, Y = 20, State = "present", What = "CopperOre", WhatId = 33, Tileset = 0 } }, 1200);
        string afterRestore = Join(Rows(db, "SELECT x, y, state FROM tile_marks WHERE mark = 'ore' ORDER BY x, y"));
        w.Stop(2000);
        C(afterClear == "10,20,gone | 11,20,present" && afterRestore == "10,20,present | 11,20,present",
            $"MDB-SN8 ImmuneOresGone clears legacy SQLite present ore rows without inserting non-ore rows, and re-observation restores present [clear={afterClear} restore={afterRestore}]");
    }

    // MDB-SN9: SnapThing direct v_*_obs lookup matches v_*_current semantics (cross-type isolation on the same tile,
    // absence + newer/older snapshot restore, many accumulated instances without N*M view scan) and SnapFind uses indexed lookup.
    private static void SnapThingAndFindFastPath()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true); var f = new AIMemFeed(w, "claude");
        // Tile (10,10): station present at 1000, then chest present at 1050 and chest gone at 1100 (non-null entity_id e.1:2:1)
        f.Station("e.1:1:1", "Workbench", 1001, 10, 10, "presence", "in_view", 1000);
        f.Chest("e.1:2:1", "InventoryChest", 1100, 10, 10, "presence", "in_view", true, 1050);
        f.Chest(null, "InventoryChest", 1100, 10, 10, "absence", "in_view", true, 1100);
        // Tile (11,10): station present then gone at 1100; newer snapshot (1200) must restore as after_absence
        f.Station("e.1:3:1", "Furnace", 1003, 11, 10, "presence", "in_view", 1000);
        f.Station(null, "Furnace", 1003, 11, 10, "absence", "in_view", 1100);
        // Tile (12,10): find present then gone at 1100
        f.Find("AncientGemstone", 2001, 12, 10, 1, 1, "presence", 1000);
        f.Find("AncientGemstone", 2001, 12, 10, 0, 0, "absence", 1100);
        // Tile (13,10): chest absence with entity_id IS NULL (never seen before)
        f.Chest(null, "InventoryChest", 1100, 13, 10, "absence", "in_view", true, 1100);
        // Accumulate 60 distinct RolyPoly instances (10 observations each = 600 obs) to guard against N*M view scan regressions
        for (int inst = 0; inst < 60; inst++)
        {
            int x = 100 + inst, y = 200;
            f.Begin("observe");
            for (int k = 0; k < 10; k++)
                f.Station($"e.rp:{inst}:1", "RolyPoly", 1303, x, y, "presence", "in_view", 500 + k);
            f.End();
        }
        var snap = new AIMemSnapshot { Part = "memory", Utc = 1300 };
        snap.Things.Add(new AIMemSnapshot.Thing { Object = "station", KindName = "Workbench", KindId = 1001, X = 10, Y = 10, Seen = 1200 });     // still current -> skip
        snap.Things.Add(new AIMemSnapshot.Thing { Object = "chest", KindName = "InventoryChest", KindId = 1100, X = 10, Y = 10, Seen = 1080 });    // older than chest absence 1100 -> skip
        snap.Things.Add(new AIMemSnapshot.Thing { Object = "chest", KindName = "InventoryChest", KindId = 1100, X = 10, Y = 10, Seen = 1250 });    // newer than absence 1100 -> restore
        snap.Things.Add(new AIMemSnapshot.Thing { Object = "station", KindName = "Furnace", KindId = 1003, X = 11, Y = 10, Seen = 1200 });         // newer than station absence 1100 -> restore
        snap.Things.Add(new AIMemSnapshot.Thing { Object = "chest", KindName = "InventoryChest", KindId = 1100, X = 13, Y = 10, Seen = 1050 });    // older than null-entity absence 1100 -> skip
        snap.Things.Add(new AIMemSnapshot.Thing { Object = "chest", KindName = "InventoryChest", KindId = 1100, X = 13, Y = 10, Seen = 1200 });    // newer than null-entity absence 1100 -> restore
        for (int inst = 0; inst < 50; inst++)
            snap.Things.Add(new AIMemSnapshot.Thing { Object = "station", KindName = "RolyPoly", KindId = 1303, X = 100 + inst, Y = 200, Seen = 1200 }); // all current -> skip
        snap.Finds.Add(new AIMemSnapshot.FindSnap { KindName = "AncientGemstone", KindId = 2001, X = 12, Y = 10, W = 1, H = 1, First = 900, Seen = 1050 }); // older than absence 1100 -> skip
        snap.Finds.Add(new AIMemSnapshot.FindSnap { KindName = "AncientGemstone", KindId = 2001, X = 12, Y = 10, W = 1, H = 1, First = 1150, Seen = 1200 }); // newer -> restore
        var sw = Stopwatch.StartNew();
        f.Snapshot(snap);
        sw.Stop();
        w.Stop(2000);
        string snapPayload = Payload(db, "memory", 0);
        C(snapPayload.EndsWith("\"written\":{\"tiles\":0,\"objects\":3,\"zones\":0,\"finds\":1,\"nodamage\":0}}"),
            $"MDB-SN9 SnapThing & SnapFind restore only missing/newer items across cross-type tiles and absences [{snapPayload}]");
        C(N(db, "SELECT COUNT(*) FROM observations WHERE occupancy_key = 'tile:10,10' AND aspect = 'absence' AND entity_id IS NOT NULL") == 1
          && N(db, "SELECT COUNT(*) FROM observations WHERE occupancy_key = 'tile:13,10' AND aspect = 'absence' AND entity_id IS NULL") == 1,
            "MDB-SN9 tile:10,10 has non-null chest absence and tile:13,10 has NULL-entity chest absence");
        string restored = Join(Rows(db, "SELECT occupancy_key, observed_utc, identity FROM observations WHERE via = 'attach_snapshot' ORDER BY occupancy_key, observation_id"));
        C(restored == "find:2001:12,10,1150,after_absence | find:2001:12,10,1200,stable | tile:10,10,1250,after_absence | tile:11,10,1200,after_absence | tile:13,10,1200,after_absence",
            $"MDB-SN9 only newer post-absence snapshots are restored with exact timestamps and identities (older ones skipped) [{restored}]");
        C(N(db, "SELECT COUNT(*) FROM v_station_current WHERE occupancy_key = 'tile:10,10'") == 1
          && N(db, "SELECT COUNT(*) FROM v_chest_current WHERE occupancy_key = 'tile:10,10'") == 1
          && N(db, "SELECT COUNT(*) FROM v_station_current WHERE occupancy_key = 'tile:11,10'") == 1
          && N(db, "SELECT COUNT(*) FROM v_chest_current WHERE occupancy_key = 'tile:13,10'") == 1
          && N(db, "SELECT COUNT(*) FROM observations o JOIN entities e ON e.entity_id = o.entity_id WHERE e.source_id = 'snap:Workbench@10,10'") == 0
          && N(db, "SELECT COUNT(*) FROM observations o JOIN entities e ON e.entity_id = o.entity_id WHERE e.source_id = 'snap:RolyPoly@100,200'") == 0
          && N(db, "SELECT COUNT(*) FROM entity_links l JOIN entities e ON e.entity_id = l.from_entity WHERE l.relation = 'instance_of' AND e.source_id IN ('e.1:1:1','e.1:3:1')") == 2,
            "MDB-SN9 station/chest on the same tile stay isolated, current tiles are not duplicated, and distinct entity keys do not collide");
        C(sw.ElapsedMilliseconds < 1000, $"MDB-SN9 SnapThing with 60 accumulated instances / 600 obs completes fast ({sw.ElapsedMilliseconds} ms < 1000 ms)");
    }
}
