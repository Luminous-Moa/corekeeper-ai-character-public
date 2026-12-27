// 기억 SQLite 단계 B4 (2026-11-23; design work/2026-11/2026-11-16-기억조회이전/design-v3.md 2.1 W4-W6, D5; design-v2.md 2.3
// tile_marks, 3.2 W4-W6): the ore / water / plot marks and the station looks the observation tick hands the writer, the rows
// they make (the tile_marks projection, the station observations and views), and how long one observation batch takes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

public static partial class MemProducerTests
{
    static partial void RunB4Impl() { MarkRows(); RunOfLooks(); StationRows(); B4PreChecks(); ObserveBatchTime(); }

    private static AIMemMarks.Item It(int x, int y, string state, string what = null, int whatId = 0, int ts = -1)
        => new AIMemMarks.Item { X = x, Y = y, State = state, What = what, WhatId = whatId, Tileset = ts };
    private static string Mark(string db, string mark, int x, int y) => Join(Rows(db, @"SELECT m.state, COALESCE(e.source_id, '-'), COALESCE(m.tileset, -1), m.first_utc, m.change_utc, COALESCE(m.last_seen_utc, -1),
  m.first_event = m.change_event FROM tile_marks m LEFT JOIN entities e ON e.entity_id = m.what_entity WHERE m.mark = ? AND m.x = ? AND m.y = ?", mark, x, y));

    // MDB-P8 (design v2 2.3, 3.2 W4 W5): tile_marks as the ticks say — a new ore present (its kind, tileset, first = change =
    // last seen); seen again: last_seen only; its kind changed: change too; gone: state gone, the kind and last_seen kept; seen
    // after gone: present again (first kept). A tile the database never had: seen makes it present, gone makes it gone. One
    // event per mark and tick: tiles_changed with the changes, tiles_seen with the count only.
    private static void MarkRows()
    {
        string db = NewDb(); var w = W(db, sync: true); var f = new AIMemFeed(w, "claude");
        f.Marks("ore", new[] { It(1, 2, "present", "TinOre", 2001, 5), It(3, 3, "seen", "CopperOre", 2000, 4) }, 100);
        f.Marks("ore", new[] { It(1, 2, "seen", "TinOre", 2001, 5) }, 130);
        string afterSeen = Mark(db, "ore", 1, 2);
        f.Marks("ore", new[] { It(1, 2, "present", "CopperOre", 2000, 5) }, 140);
        string afterKind = Mark(db, "ore", 1, 2);
        f.Marks("ore", new[] { It(1, 2, "gone", "CopperOre", 2000), It(9, 9, "gone", "IronOre", 2002) }, 150);
        string afterGone = Mark(db, "ore", 1, 2);
        f.Marks("ore", new[] { It(1, 2, "seen", null, 0, 5) }, 160);   // seen again with its ore object not read (ObjectID.None: no kind)
        f.Marks("water", new[] { It(4, 4, "present"), It(5, 4, "seen") }, 170);
        f.Marks("farm", new[] { It(6, 6, "present") }, 180);
        f.Marks("farm", new[] { It(6, 6, "gone") }, 190);
        f.Marks("water", new AIMemMarks.Item[0], 200);   // nothing: no event
        w.Stop(2000);
        C(Join(Rows(db, "SELECT kind, payload_json FROM events WHERE kind LIKE 'tiles_%' ORDER BY event_id LIMIT 3")) ==
            "tiles_changed,{\"mark\":\"ore\",\"changes\":[[1,2,\"present\",\"TinOre\"]],\"seen\":1} | tiles_seen,{\"mark\":\"ore\",\"seen\":1} | tiles_changed,{\"mark\":\"ore\",\"changes\":[[1,2,\"present\",\"CopperOre\"]],\"seen\":0}"
          && N(db, "SELECT COUNT(*) FROM events WHERE kind LIKE 'tiles_%'") == 8,
            $"MDB-P8 one event per mark and tick (none for no item): tiles_changed lists the changes, tiles_seen the count only [{Join(Rows(db, "SELECT kind, payload_json FROM events WHERE kind LIKE 'tiles_%' ORDER BY event_id LIMIT 3"))}]");
        C(afterSeen == "present,TinOre,5,100,100,130,1" && afterKind == "present,CopperOre,5,100,140,140,0" && afterGone == "gone,CopperOre,5,100,150,140,0"
          && Mark(db, "ore", 1, 2) == "present,-,5,100,160,160,0",
            $"MDB-P8 an ore tile: seen again = last_seen only [{afterSeen}]; its kind changed = change and what [{afterKind}]; gone = state, change (kind, last_seen kept) [{afterGone}]; seen again without a kind = present, change, no kind, tileset kept [{Mark(db, "ore", 1, 2)}]");
        C(Mark(db, "ore", 3, 3) == "present,CopperOre,4,100,100,100,1" && Mark(db, "ore", 9, 9) == "gone,IronOre,-1,150,150,-1,1"
          && Mark(db, "water", 4, 4) == "present,-,-1,170,170,170,1" && Mark(db, "water", 5, 4) == "present,-,-1,170,170,170,1" && Mark(db, "farm", 6, 6) == "gone,-,-1,180,190,180,0",
            $"MDB-P8 a tile the database did not have: seen = present [{Mark(db, "ore", 3, 3)}], gone = gone [{Mark(db, "ore", 9, 9)}]; water; a plot dug then forgotten [{Mark(db, "farm", 6, 6)}]");
        C(N(db, "SELECT COUNT(*) FROM tile_marks") == 6 && N(db, "SELECT COUNT(*) FROM tile_marks m JOIN events e ON e.event_id = m.change_event WHERE e.kind LIKE 'tiles_%' AND e.member_id = m.member_id") == 6,
            "MDB-P8 one row per (member, mark, tile); each change names its tiles event");
    }

    // MDB-P8b: a chest opened, read again, placed or gone and an ore new or gone carry the goal run open then; a chest and ores only in
    // view do not. An ore whose wall cannot be damaged, and one a teammate saw go, are events of their own, of no run, that say why; their
    // marks end as any gone one's
    private static void RunOfLooks()
    {
        string db = NewDb(); var w = W(db, sync: true); var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 90, 1, "goal_start", "s.1", null, "game", "{}");
        f.GoalRun("start", "s.1", "gather:CopperOre", "gather", "CopperOre", null, "llm", "llm", 4);
        var none = new KeyValuePair<string, int>[0];
        f.Chest("e.1:7:1", "Chest", 1100, 10, 20, "presence", "in_view", true, 100, run: "");
        f.Chest("e.1:7:1", "Chest", 1100, 10, 20, "contents", "opened", true, 101, 18, 18, none, new int[0], "s.1");
        f.Chest(null, "Chest", 1100, 10, 20, "absence", "in_view", true, 102, run: "s.1");
        f.Marks("ore", new[] { It(1, 2, "present", "CopperOre", 2000, 5), It(2, 2, "present", "CopperOre", 2000, 5), It(3, 2, "present", "CopperOre", 2000, 5) }, 103, "s.1");
        f.Marks("ore", new[] { It(1, 2, "seen", "CopperOre", 2000, 5) }, 104, "s.1");
        f.Marks("ore", new[] { It(1, 2, "gone", "CopperOre", 2000) }, 105, "s.1");
        f.Marks("ore", new[] { It(2, 2, "gone", "CopperOre", 2000) }, 105, why: "immune");
        f.Marks("ore", new[] { It(3, 2, "gone", "CopperOre", 2000) }, 105, why: "shared");
        w.Stop(2000);
        string looks = Join(Rows(db, "SELECT kind, COALESCE(run_id, '-') FROM events WHERE source = 'mem' ORDER BY event_id"));
        C(w.Rejected == 0 && looks == "chest_seen,- | chest_opened,s.1 | chest_gone,s.1 | tiles_changed,s.1 | tiles_seen,- | tiles_changed,s.1 | tiles_changed,- | tiles_changed,-",
            $"MDB-P8b the looks and changes of a goal run name it, the ones in passing, an ore in a wall that cannot be damaged and one a teammate saw go do not [{looks}]");
        C(Join(Rows(db, "SELECT payload_json FROM events WHERE kind = 'tiles_changed' AND run_id IS NULL ORDER BY event_id")) == "{\"mark\":\"ore\",\"why\":\"immune\",\"changes\":[[2,2,\"gone\",\"CopperOre\"]],\"seen\":0} | {\"mark\":\"ore\",\"why\":\"shared\",\"changes\":[[3,2,\"gone\",\"CopperOre\"]],\"seen\":0}"
          && Mark(db, "ore", 1, 2) == "gone,CopperOre,5,103,105,104,0" && Mark(db, "ore", 2, 2) == "gone,CopperOre,5,103,105,103,0" && Mark(db, "ore", 3, 2) == "gone,CopperOre,5,103,105,103,0",
            $"MDB-P8b their events say why, their marks end as a dug one's does [{Mark(db, "ore", 1, 2)}] [{Mark(db, "ore", 2, 2)}] [{Mark(db, "ore", 3, 2)}]");
    }

    private static string StationRows(string db) => Join(Rows(db, "SELECT o.aspect, o.via, o.identity, o.x, o.y, e.source_id FROM observations o JOIN entities e ON e.entity_id = o.entity_id WHERE e.kind = 'station' ORDER BY o.observation_id"));

    // MDB-P9 (design v2 3.2 W6, R3): station looks — presence of an instance (first, then session); the absence of a kind at a
    // tile names the instance of that kind last seen there (none: no observation — never an entity-less absence, which
    // v_chest_obs would read as a chest tile's); a new instance after it is after_absence; another instance at the tile while
    // one stands there is unconfirmed (linked). v_station_current follows; the chest views see none of it.
    private static void StationRows()
    {
        string db = NewDb(); var w = W(db, sync: true); var f = new AIMemFeed(w, "claude");
        f.Station("e.1:10:1", "Workbench", 1001, 2, 2, "presence", "in_view", 100);
        f.Station("e.1:10:1", "Workbench", 1001, 2, 2, "presence", "in_view", 130);
        f.Station(null, "CookingPot", 1002, 2, 2, "absence", "in_view", 140);   // no pot was seen there: nothing
        f.Station(null, "Furnace", 1003, 7, 7, "absence", "in_view", 140);      // nothing ever seen there: nothing
        string before = Join(Rows(db, "SELECT x, y FROM v_station_current"));
        f.Station(null, "Workbench", 1001, 2, 2, "absence", "in_view", 150);
        string afterGone = Join(Rows(db, "SELECT x, y FROM v_station_current"));
        f.Station("e.1:11:1", "Workbench", 1001, 2, 2, "presence", "in_view", 160);
        f.Station("e.2:12:1", "Anvil", 1004, 2, 2, "presence", "in_view", 170);       // 묶음④ (bundle-3 review 사소-2): another kind — first, no link
        f.Station("e.3:13:1", "Workbench", 1001, 5, 5, "presence", "in_view", 180);
        f.Station("e.4:14:1", "Workbench", 1001, 5, 5, "presence", "in_view", 190);   // the same kind under a new key — unconfirmed, linked
        w.Stop(2000);
        C(StationRows(db) == "presence,in_view,first,2,2,e.1:10:1 | presence,in_view,session,2,2,e.1:10:1 | absence,in_view,session,2,2,e.1:10:1 | presence,in_view,after_absence,2,2,e.1:11:1 | presence,in_view,first,2,2,e.2:12:1 | presence,in_view,first,5,5,e.3:13:1 | presence,in_view,unconfirmed,5,5,e.4:14:1",
            $"MDB-P9 presence first then session; the absence of the kind names the instance seen there; a new one after it after_absence; another KIND on the tile is first (not the same object); another instance of the same kind while one stands unconfirmed; an absence of a kind not seen there writes nothing [{StationRows(db)}]");
        C(before == "2,2" && afterGone == "" && Join(Rows(db, "SELECT x, y, entity_id IS NOT NULL FROM v_station_current ORDER BY x")) == "2,2,1 | 5,5,1"
          && N(db, "SELECT COUNT(*) FROM v_chest_obs") == 0 && N(db, "SELECT COUNT(*) FROM v_chest_current") == 0
          && Join(Rows(db, "SELECT f.source_id, t.source_id FROM entity_links l JOIN entities f ON f.entity_id = l.from_entity JOIN entities t ON t.entity_id = l.to_entity WHERE l.relation = 'same_occupancy_unconfirmed'")) == "e.4:14:1,e.3:13:1"
          && N(db, "SELECT COUNT(*) FROM events WHERE kind IN ('station_seen','station_gone')") == 9,
            $"MDB-P9 v_station_current: there, gone after the absence, the newest after; no chest view row; one unconfirmed link, of the same kind only; every look an event (9) [{before}] [{afterGone}]");
    }

    // MDB-P10 (design v2 3.1a-3): tile marks that could only fail when applied are rejected before anything is written
    private static void B4PreChecks()
    {
        string db = NewDb(); var w = W(db); var f = new AIMemFeed(w, "claude");
        AIMemEvent E() => new AIMemEvent { Member = "claude", Source = "mem", Kind = "test", PayloadJson = "{}" };
        AIMemBatch B(params AIMemRec[] rs) { var b = new AIMemBatch("claude", "test"); foreach (var r in rs) b.Add(r); return b; }
        var badState = new AIMemMarks { Member = "claude", Mark = "ore", EventIndex = 0 }; badState.Items.Add(It(1, 1, "glimpsed"));
        var cases = new List<(string what, AIMemBatch b, string why)>
        {
            ("a mark outside ore / water / farm", B(E(), new AIMemMarks { Member = "claude", Mark = "gem", EventIndex = 0 }), "tile mark gem"),
            ("a mark state outside present / gone / seen", B(E(), badState), "tile mark state glimpsed"),
            ("marks without member", B(E(), new AIMemMarks { Mark = "ore", EventIndex = 0 }), "without member"),
            ("marks whose event index is after them", B(new AIMemMarks { Member = "claude", Mark = "ore", EventIndex = 1 }, E()), "no evidence event before it"),
        };
        int n = 0; var bad = new List<string>();
        foreach (var (what, b, why) in cases)
        {
            int r0 = w.Rejected, f0 = w.Failures; long c0 = w.Committed;
            w.Post(b);
            f.ExpEvent(100 + n, "s", 100 + n, 0, "tick", null, null, "game", "{}");
            n++;
            if (!(w.Flush(5000) && w.Rejected == r0 + 1 && w.Failures == f0 && (w.LastRejected ?? "").Contains(why) && w.Committed == c0 + 2 && w.FailedBatch == null)) bad.Add($"{what}: {w.StatusLine()}");
        }
        C(bad.Count == 0 && N(db, "SELECT COUNT(*) FROM tile_marks") == 0,
            $"MDB-P10 {cases.Count} tile-mark records that could only fail when applied: each rejected at the first try, the batch after it committed{(bad.Count > 0 ? " BAD " + string.Join(" | ", bad) : "")}");
        w.Stop(2000);
    }

    // MDB-P11 (design-v3 4.1 B4 끝 근거: 관측 batch 시간): one observation tick's batch as a big real memory makes it — 27 ore
    // tiles, 741 water tiles (the largest member of the 11-16 memory.json), 15 stations, 40 cells — the main thread's part
    // (records made and posted: AIMemFeed in a Begin / End) and the writer's (apply + commit), the first tick (every row new)
    // and a refresh tick (every row there). Numbers only (a bound loose enough for a busy machine).
    private static void ObserveBatchTime()
    {
        string db = NewDb(); var w = W(db, sync: true); var f = new AIMemFeed(w, "claude");
        var ores = Enumerable.Range(0, 27).Select(i => It(i, 100, "present", "TinOre", 2001, 5)).ToList();
        var water = Enumerable.Range(0, 741).Select(i => It(i % 40, i / 40, "present")).ToList();
        var cells = Enumerable.Range(0, 80).ToList();
        var main = new List<double>(); var all = new List<double>(); long rows0 = 0;
        for (int round = 0; round < 6; round++)
        {
            long unix = 1000 + round * 300;
            if (round == 1) { foreach (var o in ores) o.State = "seen"; foreach (var x in water) x.State = "seen"; }
            var sw = Stopwatch.StartNew();
            // the main thread's part, as AIMemSql.Changes / EndObserve make it (the writer is sync here: Post applies at once,
            // so the batch is timed whole and the main part by a feed whose writer only queues — below)
            f.Begin("observe");
            f.Marks("ore", ores, unix); f.Marks("water", water, unix);
            for (int s = 0; s < 15; s++) f.Station("e.1:" + (20 + s) + ":1", "Workbench", 1001, s, 200, "presence", "in_view", unix);
            f.Cells("seen", cells, unix);
            f.End();
            all.Add(sw.Elapsed.TotalMilliseconds);
            if (round == 0) rows0 = N(db, "SELECT COUNT(*) FROM tile_marks");
        }
        w.Stop(2000);
        // the main thread alone: a feed on a writer that is not started (no apply), the same records
        string db2 = NewDb(); var q = new AIMemWriter(db2, World) { RetryDelaysMs = new[] { 20 }, BusyMs = 50 }; var g = new AIMemFeed(q, "claude");
        for (int round = 0; round < 6; round++)
        {
            var sw = Stopwatch.StartNew();
            g.Begin("observe");
            g.Marks("ore", ores, 1000); g.Marks("water", water, 1000);
            for (int s = 0; s < 15; s++) g.Station("e.1:" + (20 + s) + ":1", "Workbench", 1001, s, 200, "presence", "in_view", 1000);
            g.Cells("seen", cells, 1000);
            g.End();
            main.Add(sw.Elapsed.TotalMilliseconds);
        }
        q.Stop(5000);
        // the largest real memory (scratchpad copy of AIPlayers, 2026-11-23: 1922 water tiles, 205 ores of one member) as one batch,
        // every row new — more than one screen holds (about 31 x 18 tiles), so an upper bound for a tick
        string db3 = NewDb(); var w3 = W(db3, sync: true); var f3 = new AIMemFeed(w3, "claude");
        var bigW = Enumerable.Range(0, 1922).Select(i => It(i % 60, i / 60, "present")).ToList(); var bigO = Enumerable.Range(0, 205).Select(i => It(i % 60, 500 + i / 60, "present", "TinOre", 2001, 5)).ToList();
        f3.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");   // warm (the connection, the entities)
        var swBig = Stopwatch.StartNew();
        f3.Begin("observe"); f3.Marks("ore", bigO, 5000); f3.Marks("water", bigW, 5000); f3.End();
        double big = swBig.Elapsed.TotalMilliseconds;
        foreach (var x in bigW) x.State = "seen"; foreach (var o in bigO) o.State = "seen";
        swBig.Restart(); f3.Begin("observe"); f3.Marks("ore", bigO, 5300); f3.Marks("water", bigW, 5300); f3.End();
        double bigSeen = swBig.Elapsed.TotalMilliseconds;
        w3.Stop(2000);
        double Med(IEnumerable<double> xs) { var l = xs.OrderBy(x => x).ToList(); return l[l.Count / 2]; }
        string Ms(double v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        Console.WriteLine($"MEMDB OBSERVE BATCH: 27 ore + 741 water + 15 stations + 40 cells (803 marks + 15 looks): first tick (all new) {Ms(all[0])} ms, refresh ticks median {Ms(Med(all.Skip(1)))} ms (max {Ms(all.Skip(1).Max())}) writer apply+commit+feed; main thread part median {Ms(Med(main.Skip(1)))} ms (first {Ms(main[0])}); the largest real memory as one batch (205 ore + 1922 water): all new {Ms(big)} ms, all seen {Ms(bigSeen)} ms");
        C(rows0 == 768 && all.Max() < 2000 && Med(main.Skip(1)) < 50,
            $"MDB-P11 an observation batch of 803 marks and 15 station looks: first {Ms(all[0])} ms, refresh median {Ms(Med(all.Skip(1)))} ms (whole: feed + apply + commit, the writer's thread in the game); the main thread's part median {Ms(Med(main.Skip(1)))} ms ({rows0} tile rows)");
    }
}
