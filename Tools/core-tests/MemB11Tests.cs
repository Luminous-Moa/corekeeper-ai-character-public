// 기억 SQLite B11 (2026-11-24; design work/2026-11/2026-11-24-B묶음6-LINKS-DB/design.md 2.2, 3.2; HEAD decisions 2 and the
// H2 / H3 one): the attach snapshot's new parts — the rare finds (two presence looks: the game's First and Seen), finds_kept,
// the no-damage records, the seen / visited cells, the exit records (part travel, whole) — and the exit takes (exit_taken)
// with every exit result (an aborted one of 0 steps too) the reader folds by travel-memory's own rules. Real winsqlite3.
using System;
using System.Collections.Generic;
using System.Linq;

public static class MemB11Tests
{
    private static void C(bool ok, string what) => Program.Check(ok, what);
    private static AISqlite Ro(string path) => AISqlite.Open(path, create: false, readOnly: true);
    private static long N(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.ScalarLong(sql, -1, a); }
    private static string S(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.Scalar(sql, a); }
    private static List<string[]> Rows(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.Rows(sql, a); }
    private static string Join(IEnumerable<string[]> rows) => string.Join(" | ", rows.Select(r => string.Join(",", r.Select(x => x ?? "∅"))));
    private static string FindsNow(string db, string m) => Join(Rows(db, MemProducerTests.FindsNowSql, m));

    public static void Run() { Finds(); NoDamageAndCells(); Exits(); TravelCellsAndStop(); CellsSyncChunked(); ExpBackfillRecovery(); PreChecks(); LiveZone(); Talk(); }

    // MDB-P18 (B11 review 중요-1, HEAD 2026-11-24): the attach snapshot's talk part — the chat file's lines the database lacks go
    // in with line_json and this member's audience by its time line; a line written live keeps its audience; another member's
    // talk part adds only its own audience to the lines a talk part put in; again: nothing twice; the chat file is only read
    private static void Talk()
    {
        string root = MemDbTests.TempRoot(), wd = System.IO.Path.Combine(root, "w-talk"), cd = System.IO.Path.Combine(wd, "claude"), gd = System.IO.Path.Combine(wd, "gpt");
        System.IO.Directory.CreateDirectory(cd); System.IO.Directory.CreateDirectory(gd);
        System.IO.File.WriteAllText(System.IO.Path.Combine(cd, "events.jsonl"), "{\"id\":1,\"sess\":\"s\",\"t\":100,\"play\":0,\"kind\":\"session_start\",\"d\":{}}\n{\"id\":2,\"sess\":\"s\",\"t\":200,\"play\":100,\"kind\":\"tick\",\"d\":{}}\n");
        System.IO.File.WriteAllText(System.IO.Path.Combine(gd, "events.jsonl"), "{\"id\":1,\"sess\":\"g\",\"t\":100,\"play\":50,\"kind\":\"session_start\",\"d\":{}}\n{\"id\":2,\"sess\":\"g\",\"t\":200,\"play\":150,\"kind\":\"tick\",\"d\":{}}\n");
        string L(string id, long t, string plays, string text) => "{\"v\":2,\"id\":\"" + id + "\",\"sess\":\"c\",\"seq\":0,\"t\":" + t + ",\"clock\":\"\",\"play\":-1,\"play_of\":\"\",\"plays\":{" + plays + "},\"world\":\"w\",\"from_id\":\"host\",\"from\":\"L\",\"role\":\"host\",\"in_talk\":false,\"mention\":false,\"to\":[],\"to_names\":[],\"to_all\":false,\"text\":\"" + text + "\",\"tile\":null}";
        string chat = System.IO.Path.Combine(wd, AIChatFile.FileName);
        var lines = new[] { L("c.n1", 150, "\"claude\":50,\"gpt\":100", "before"), L("c.n2", 160, "\"claude\":999", "away"), L("c.n3", 190, "\"claude\":90,\"gpt\":140", "live") };
        System.IO.File.WriteAllText(chat, string.Join("\n", lines) + "\n");
        string sha() { using (var h = System.Security.Cryptography.SHA256.Create()) return BitConverter.ToString(h.ComputeHash(System.IO.File.ReadAllBytes(chat))); }
        string before = sha();
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true);
        var live = new AIMemUtterance { UtteranceId = "c.n3", Role = "host", From = "L", Text = "live", AtUtc = 190, LineJson = lines[2] };
        live.Audience.Add(new AIMemUtterance.Hearer { Member = "gpt", Relation = "present", Play = 140 });   // written live: gpt only (claude was not running then)
        new AIMemFeed(w, null).Utter(live);
        new AIMemFeed(w, "claude").TalkSnapshot(chat, cd, 300, new System.IO.FileInfo(chat).Length);
        string aud() => Join(Rows(db, "SELECT u.utterance_id, a.member_id, a.play FROM utterances u LEFT JOIN utterance_audience a ON a.utterance_id = u.utterance_id ORDER BY u.utterance_id, a.member_id"));
        string a1 = aud();
        C(a1 == "c.n1,claude,50.0 | c.n2,∅,∅ | c.n3,gpt,140.0" && S(db, "SELECT line_json FROM utterances WHERE utterance_id = 'c.n1'") == lines[0],
            $"MDB-P18 claude's talk part: the lines the database lacks with line_json; claude's audience by its time line (c.n2's play does not agree: away); the live line as it was [{a1}]");
        new AIMemFeed(w, "gpt").TalkSnapshot(chat, gd, 310, new System.IO.FileInfo(chat).Length);
        new AIMemFeed(w, "claude").TalkSnapshot(chat, cd, 320, new System.IO.FileInfo(chat).Length);
        w.Stop(2000);
        string a2 = aud();
        C(a2 == "c.n1,claude,50.0 | c.n1,gpt,100.0 | c.n2,∅,∅ | c.n3,gpt,140.0" && N(db, "SELECT COUNT(*) FROM utterances") == 3
          && Join(Rows(db, "SELECT member_id, json_extract(payload_json, '$.written') FROM events WHERE kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'talk' ORDER BY event_id")) == "claude,{\"lines\":3,\"new\":2,\"heard\":1} | gpt,{\"lines\":3,\"new\":0,\"heard\":1}",   // chatinc: claude again has nothing new past its cursor — no talk event
            $"MDB-P18 gpt's talk part adds its own audience to a talk part's line only (never to the live one); claude's again changes nothing (nothing new: no talk event); no line twice [{a2}]");
        C(sha() == before, "MDB-P18 the chat file only read (its bytes the same)");
        C(Join(Rows(db, "SELECT utterance_id, file_line FROM utterances ORDER BY utterance_id")) == "c.n1,0 | c.n2,1 | c.n3,2",
            "MDB-P18 (schema 6) every line up to the attach's size has its place in the file (file_line), the live one too");
        // review-2 사소-3: the talk part reads up to the file's size at the attach — a line appended after it (W9's) is not put in
        string db2 = MemProducerTests.NewDb(); var w2 = MemProducerTests.W(db2, sync: true);
        long size = new System.IO.FileInfo(chat).Length;
        System.IO.File.AppendAllText(chat, L("c.n4", 195, "\"claude\":95", "after the attach") + "\n");
        new AIMemFeed(w2, "claude").TalkSnapshot(chat, cd, 300, size);
        w2.Stop(2000);
        C(Join(Rows(db2, "SELECT utterance_id FROM utterances ORDER BY utterance_id")) == "c.n1 | c.n2 | c.n3",
            "MDB-P18 a line appended after the attach's size is not the talk part's (the live path takes it)");
        // the reader of the first bytes: whole lines only, their numbers, a line cut by the limit left out
        var cut = AIChatReplay.SharedLinesUpTo(chat, size - 5).ToList();
        C(cut.Count == 2 && cut[1].n == 1 && cut[0].line == lines[0], $"MDB-P18 SharedLinesUpTo: the whole lines inside the limit with their numbers ({cut.Count})");
    }

    // MDB-P17 (B11 R5, HEAD 2026-11-24): a zone set during the play at a named place (the exp avoid_set's d has no tile) gets
    // its tile in the database at once (AIMemSql.AvoidChanged -> AIMemFeed.AvoidLive, in the same batch after the exp event),
    // before any next attach: the zone's newest zone event is a mem avoid_set with xy (live); a later attach with the same zone
    // writes nothing more; the planner's hook is behind AIMemSql.On
    private static void LiveZone()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true); var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1000, 1, "session_start", null, null, "game", "{\"play\":1}");
        f.Begin("answer");
        f.ExpEvent(2, "s", 1010, 11, "avoid_set", null, null, "llm", "{\"at\":\"core\",\"r\":3,\"why\":\"코어\",\"set\":1010,\"zones\":1,\"report\":7,\"clock\":\"c\"}");
        var s = new AIMemSnapshot { Part = "avoid", Utc = 1010 };
        s.Zones.Add(new AIMemSnapshot.Zone { At = "core", X = 0, Y = 0, R = 3, Why = "코어", Set = 1010 });
        f.AvoidLive(s);
        f.End();
        string newest() => S(db, @"SELECT e.source || ',' || e.kind || ',' || COALESCE(json_extract(e.payload_json, '$.xy'), '-') || ',' || COALESCE(json_extract(e.payload_json, '$.live'), '-')
FROM event_entities ee JOIN events e ON e.event_id = ee.event_id JOIN entities z ON z.entity_id = ee.entity_id WHERE ee.role = 'zone' AND z.source_id = 'core' AND e.member_id = 'claude' ORDER BY e.event_id DESC LIMIT 1");
        string n1 = newest();
        C(n1 == "mem,avoid_set,[0,0],1" && N(db, "SELECT COUNT(*) FROM events WHERE source = 'exp' AND kind = 'avoid_set'") == 1 && S(db, "SELECT json_extract(payload_json, '$.live') FROM events WHERE kind = 'state_snapshot'") == "1",
            $"MDB-P17 a named-place zone set in the play: its newest zone event is a mem avoid_set with its tile (xy, live) after the exp one — in the database before the next attach [{n1}]");
        var a = new AIMemSnapshot { Part = "avoid", Utc = 2000 };
        a.Zones.Add(new AIMemSnapshot.Zone { At = "core", X = 0, Y = 0, R = 3, Why = "코어", Set = 1010 });
        f.Snapshot(a);
        w.Stop(2000);
        C(newest() == n1 && S(db, "SELECT json_extract(payload_json, '$.first') || ',' || json_extract(payload_json, '$.written.zones') FROM events WHERE kind = 'state_snapshot' ORDER BY event_id DESC LIMIT 1") == "1,0",
            "MDB-P17 the next attach (the same zone): nothing written again; it is still that member's first attach snapshot of avoid (the live one is not an attach's)");
        string plan = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIPlanner.cs"));
        C(plan.Contains("AIExperience.AvoidChanged(changes, list.Count, _reqReport, now);   // never throws\n            if (AIMemSql.On) AIMemSql.AvoidChanged(changes);") || plan.Contains("AIExperience.AvoidChanged(changes, list.Count, _reqReport, now);   // never throws\r\n            if (AIMemSql.On) AIMemSql.AvoidChanged(changes);"),
            "MDB-P17 the planner's hook comes right after the experience events and behind AIMemSql.On (nothing while memsql is off)");
    }

    private static AIMemSnapshot Mem(long utc, bool kept, params AIMemSnapshot.FindSnap[] f)
    {
        var s = new AIMemSnapshot { Part = "memory", Utc = utc, FindsKept = kept };
        s.Finds.AddRange(f);
        return s;
    }
    private static AIMemSnapshot.FindSnap F(string kind, int id, int x, int y, int w, int h, long first, long seen) => new AIMemSnapshot.FindSnap { KindName = kind, KindId = id, X = x, Y = y, W = w, H = h, First = first, Seen = seen };

    // MDB-P14 (design 2.2-a): a find the game holds comes out of the reader's "now" (FindsNowSql) with the game's First / Seen
    // and size; one the database knows as present, or looked at after the game's Seen, is not put in again; after an absence
    // the snapshot puts it back with the snapshot's First. finds_kept on the payload
    private static void Finds()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true); var f = new AIMemFeed(w, "claude");
        f.Snapshot(Mem(1000, true, F("GiantMushroom", 5501, 45, -35, 2, 2, 100, 900), F("GoldOreBoulder", 2203, 51, -28, 1, 1, 300, 300)));
        string now = FindsNow(db, "claude");
        C(now == "2203,GoldOreBoulder,51,-28,1,1,300,300 | 5501,GiantMushroom,45,-35,2,2,100,900"
          && N(db, "SELECT COUNT(*) FROM observations WHERE via = 'attach_snapshot' AND entity_id IN (SELECT entity_id FROM entities WHERE kind = 'find')") == 3
          && S(db, "SELECT json_extract(payload_json, '$.finds_kept') FROM events WHERE kind = 'state_snapshot'") == "1",
            $"MDB-P14 the snapshot's finds as the game holds them (first, seen, size: two looks, one when first = seen), finds_kept true [{now}]");
        f.Snapshot(Mem(2000, true, F("GiantMushroom", 5501, 45, -35, 2, 2, 100, 950)));   // the database knows it present: nothing
        long obs = N(db, "SELECT COUNT(*) FROM observations");
        f.Find("GoldOreBoulder", 2203, 51, -28, 0, 0, "absence", 1500);
        f.Snapshot(Mem(2100, true, F("GoldOreBoulder", 2203, 51, -28, 1, 1, 300, 1400)));   // older than the database's absence: nothing
        f.Snapshot(Mem(2200, true, F("GoldOreBoulder", 2203, 51, -28, 1, 1, 1600, 1700)));  // seen again by the game after it: back, first 1600
        now = FindsNow(db, "claude");
        C(obs == 3 && now == "2203,GoldOreBoulder,51,-28,1,1,1600,1700 | 5501,GiantMushroom,45,-35,2,2,100,900",
            $"MDB-P14 a find known present is not put again; one older than the database's absence not; one seen again after it is back with the snapshot's first [{now}]");
        var g = new AIMemFeed(w, "gpt"); g.Snapshot(Mem(1000, false));
        C(S(db, "SELECT json_extract(payload_json, '$.finds_kept') FROM events WHERE kind = 'state_snapshot' AND member_id = 'gpt'") == "0", "MDB-P14 finds_kept false for a memory without the finds' arrays");
        w.Stop(2000);
    }

    // MDB-P15: no-damage records in part memory; observed tile cells (cell_size = 1, state = 'seen') in part travel;
    // game hooks behind AIMemSql.On and zero legacy 4x4 cell writes from AIMemory.
    private static void NoDamageAndCells()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true); var f = new AIMemFeed(w, "claude");
        var s = new AIMemSnapshot { Part = "memory", Utc = 1000 };
        s.NoDamage.Add(new AIMemSnapshot.NoDamageSnap { KindName = "GiantMushroom", KindId = 5501, X = 46, Y = -35, Seen = 800 });
        f.Snapshot(s);
        var s2 = new AIMemSnapshot { Part = "memory", Utc = 2000 };
        s2.NoDamage.Add(new AIMemSnapshot.NoDamageSnap { KindName = "GiantMushroom", KindId = 5501, X = 46, Y = -35, Seen = 800 });
        s2.NoDamage.Add(new AIMemSnapshot.NoDamageSnap { KindName = "GiantMushroom", KindId = 5501, X = 46, Y = -35, Seen = 1900 });
        f.Snapshot(s2);
        f.NoDamage("Wood", 10, 1, 1, 3000);
        f.Cells("seen", new List<int> { 3, 4 }, 500, 1);   // the database saw this tile before
        var tr1 = new AIMemSnapshot { Part = "travel", Utc = 1000, CellSize = 1 };
        tr1.Seen.AddRange(new[] { 1, 2, 3, 4 });
        f.Snapshot(tr1);
        var tr2 = new AIMemSnapshot { Part = "travel", Utc = 2000, CellSize = 1 };
        tr2.Seen.AddRange(new[] { 1, 2, 3, 4 });
        f.Snapshot(tr2);
        w.Stop(2000);
        string nd = Join(Rows(db, "SELECT source, payload_schema, payload_json, occurred_utc FROM events WHERE kind = 'no_damage' ORDER BY event_id"));
        C(nd == "mem,mem.nodamage/1,{\"object\":\"GiantMushroom\",\"id\":5501,\"tile\":[46,-35],\"seen\":800,\"snapshot\":true},800 | mem,mem.nodamage/1,{\"object\":\"GiantMushroom\",\"id\":5501,\"tile\":[46,-35],\"seen\":1900,\"snapshot\":true},1900 | mem,mem.nodamage/1,{\"object\":\"Wood\",\"id\":10,\"tile\":[1,1],\"seen\":3000},3000",
            $"MDB-P15 no_damage events: one per record, the same record again none, a newer one more; the live hook's without snapshot [{nd}]");
        string cells = Join(Rows(db, "SELECT cell_size, state, cx, cy, first_utc FROM spatial_cells ORDER BY cell_size, state, cx"));
        string trWritten = Join(Rows(db, "SELECT json_extract(payload_json, '$.held.seen'), json_extract(payload_json, '$.written.cells') FROM events WHERE kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'travel' ORDER BY event_id"));
        C(cells == "1,seen,1,2,1000 | 1,seen,3,4,500" && trWritten == "2,1 | 2,0",
            $"MDB-P15 part travel seen tiles (cell_size=1, no visited): existing tile kept, re-attach writes 0 [{cells}] [{trWritten}]");
        string mem = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIMemory.cs")), trav = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AITravel.cs"));
        C(mem.Contains("if (AIMemSql.On) AIMemSql.NoDamage(") && !mem.Contains("AIMemSql.Cell(")
          && trav.Contains("if (AIMemSql.On) AIMemSql.ExitTaken(gate.X, gate.Y, dir, key);")
          && trav.Contains("if (memSql && !hadKey) AIMemSql.Cell(key.X, key.Y);")
          && trav.Contains("if (memSql) AIMemSql.FlushCells("),
            "MDB-P15 hooks: AIMemory has zero AIMemSql.Cell calls; AITravel guards Cell (tiles new to the map) and FlushCells behind memSql");
    }

    // MDB-P16: part travel carries exits and seen tile cells; takes and results are events
    private static void Exits()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true); var f = new AIMemFeed(w, "claude");
        var s = new AIMemSnapshot { Part = "travel", Utc = 1000, ExitSeq = 7, CellSize = 1 };
        s.Exits.Add(new AIMemSnapshot.ExitSnap { Key = "g:1,2:E", Outcome = "공간 3로 이어짐", Steps = 4, Visits = 2, Seq = 7 });
        s.Exits.Add(new AIMemSnapshot.ExitSnap { Key = "g:5,5:N", Outcome = "결과 확인 전에 기록이 끊김", Steps = 0, Visits = 1, Seq = 3 });
        f.Snapshot(s);
        f.ExitTaken("g:9,9:W", 9, 9, "W", null, 1100);
        f.Exit("g:9,9:W", 9, 9, "W", "고른 출구가 사라짐", "blocked", 0, true, null, 1101);
        w.Stop(2000);
        string p = S(db, "SELECT payload_json FROM events WHERE kind = 'state_snapshot'");
        C(p == "{\"part\":\"travel\",\"first\":true,\"held\":{\"ore\":0,\"water\":0,\"farm\":0,\"station\":0,\"chest\":0,\"zone\":0,\"exit\":2,\"seen\":0},\"exits\":[[\"g:1,2:E\",\"공간 3로 이어짐\",4,2,7],[\"g:5,5:N\",\"결과 확인 전에 기록이 끊김\",0,1,3]],\"exit_seq\":7,\"written\":{\"tiles\":0,\"objects\":0,\"zones\":0,\"cells\":0}}",
            $"MDB-P16 part travel: exits, seen count, exit_seq and written.cells [{p}]");
        string ev = Join(Rows(db, "SELECT e.kind, e.payload_json, (SELECT en.source_id FROM event_entities ee JOIN entities en ON en.entity_id = ee.entity_id WHERE ee.event_id = e.event_id AND ee.role = 'exit') FROM events e WHERE e.kind IN ('exit_taken','exit_result') ORDER BY e.event_id"));
        C(ev == "exit_taken,{\"key\":\"g:9,9:W\",\"tile\":[9,9],\"dir\":\"W\",\"taken\":true},g:9,9:W | exit_result,{\"key\":\"g:9,9:W\",\"tile\":[9,9],\"dir\":\"W\",\"outcome\":\"고른 출구가 사라짐\",\"class\":\"blocked\",\"steps\":0,\"aborted\":true},g:9,9:W",
            $"MDB-P16 a take is an exit_taken event with its exit node; an aborted result of 0 steps is written [{ev}]");
    }

    // MDB-P17: two-member cell flush + open-batch close before Flush/StopWriter, 30k-tile SnapCells cost, and wiring checks
    private static void TravelCellsAndStop()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: false);
        var fc = new AIMemFeed(w, "claude"); var fg = new AIMemFeed(w, "gpt");
        fc.Begin("cells"); fc.Cells("seen", new[] { 10, 20, 11, 20 }, 1000, 1); fc.End();
        fg.Begin("observe"); fg.Cells("seen", new[] { -5, 7 }, 1005, 1);
        fg.End();
        C(w.Flush(5000), "MDB-P17 two-member batches flushed");
        w.Stop(2000);
        string rows = Join(Rows(db, "SELECT member_id, cell_size, state, cx, cy, first_utc FROM spatial_cells ORDER BY member_id, cx, cy"));
        C(rows == "claude,1,seen,10,20,1000 | claude,1,seen,11,20,1000 | gpt,1,seen,-5,7,1005",
            $"MDB-P17 two-member cells (standalone + open batch closed on stop) attributed to each member [{rows}]");

        string db30 = MemProducerTests.NewDb(); var w30 = MemProducerTests.W(db30, sync: true); var f30 = new AIMemFeed(w30, "claude");
        var snap = new AIMemSnapshot { Part = "travel", Utc = 5000, CellSize = 1 };
        for (int i = 0; i < 30000; i++) { snap.Seen.Add(i % 200 - 100); snap.Seen.Add(i / 200 - 75); }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        f30.Snapshot(snap);
        double snapMs = sw.Elapsed.TotalMilliseconds;
        var snap2 = new AIMemSnapshot { Part = "travel", Utc = 6000, CellSize = 1 };
        snap2.Seen.AddRange(snap.Seen);
        f30.Snapshot(snap2);
        w30.Stop(2000);
        string cnt30 = Join(Rows(db30, "SELECT json_extract(payload_json, '$.held.seen'), json_extract(payload_json, '$.written.cells') FROM events WHERE kind = 'state_snapshot' ORDER BY event_id"));
        long dbCount = long.Parse(S(db30, "SELECT COUNT(*) FROM spatial_cells WHERE cell_size = 1 AND state = 'seen'"));
        long visCount = long.Parse(S(db30, "SELECT COUNT(*) FROM spatial_cells WHERE state = 'visited'"));
        C(dbCount == 30000 && visCount == 0 && cnt30 == "30000,30000 | 30000,0" && snapMs < 200.0,
            $"MDB-P17 30k-tile SnapCells: {dbCount} rows, visited {visCount}, payloads [{cnt30}], {snapMs:F1} ms (< 200 ms)");

        string sqlSrc = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIMemSql.cs"));
        string hooksSrc = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIMemSql.Hooks.cs"));
        int flushCount = sqlSrc.Split(new[] { "FlushCells(m, nowUnix); if (m.observing) { m.observing = false; m.feed.End(); }" }, StringSplitOptions.None).Length - 1;
        C(flushCount == 2 && !sqlSrc.Contains("cellsVisited") && !sqlSrc.Contains("newVisited")
          && !hooksSrc.Contains("AIMemory.CellSize") && !hooksSrc.Contains("AIMemory.CellsNow") && hooksSrc.Contains("AITravel.SeenCellsNow()")
          && hooksSrc.Contains("ReferenceEquals(m, Cur)"),
            $"MDB-P17 AIMemSql Flush & StopWriter both flush cells and close open batches ({flushCount}); Hooks uses AITravel.SeenCellsNow without legacy visited/CellSize");
    }

    // MDB-P19: chunked attach cells sync skips committed rows, chunks large missing sets, interleaves live exp, and resumes after Stop
    private static void CellsSyncChunked()
    {
        string db = MemProducerTests.NewDb();
        var w = new AIMemWriter(db, "w-cells", sync: false) { RetryDelaysMs = new[] { 20 }, CellsChunkSize = 50 };
        var f = new AIMemFeed(w, "claude");
        var cells = new int[130 * 2];
        for (int i = 0; i < 130; i++) { cells[i * 2] = i % 20; cells[i * 2 + 1] = i / 20; }
        int chunks = 0;
        f.CellsSnapshot(cells, 1000, 1);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        bool expPosted = false;
        while (sw.ElapsedMilliseconds < 15000)
        {
            bool more = false;
            w.Flush(5000);
            w.Pump(null, a =>
            {
                if (a.Kind == "cells_sync")
                {
                    chunks++;
                    if (!expPosted) { expPosted = true; f.ExpEvent(1, "s1", 1001, 1, "session_start", null, null, "game", "{\"play\":1}"); }
                    if (a.More) { if (f.CellsAgain(a)) more = true; }
                    else f.CellsDone(a);
                }
            });
            if (!more && w.Queued == 0) break;
        }
        w.Flush(5000);
        long c1 = N(db, "SELECT COUNT(*) FROM spatial_cells WHERE member_id = 'claude' AND state = 'seen'");
        long ev1 = N(db, "SELECT COUNT(*) FROM events WHERE member_id = 'claude' AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'travel_cells'");
        var chunkSeqs = Rows(db, "SELECT committed_sequence FROM events WHERE member_id = 'claude' AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'travel_cells' ORDER BY event_id").Select(r => long.Parse(r[0])).ToList();
        long expSeq = N(db, "SELECT COALESCE((SELECT committed_sequence FROM events WHERE member_id = 'claude' AND source = 'exp' AND source_event_id = 1), -1)");
        // Re-attach with the exact same 130 cells: 0 inserts, 0 travel_cells snapshot events, 1 batch total
        int reChunks = 0;
        f.CellsSnapshot(cells, 2000, 1);
        w.Flush(5000);
        w.Pump(null, a => { if (a.Kind == "cells_sync") { reChunks++; if (a.More) f.CellsAgain(a); else f.CellsDone(a); } });
        long ev2 = N(db, "SELECT COUNT(*) FROM events WHERE member_id = 'claude' AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'travel_cells'");
        // Partial missing (130 existing + 5 new): only 5 inserted; travel snapshot HeldSeenCells records held.seen even without inline Seen list
        var trSnap = new AIMemSnapshot { Part = "travel", Utc = 2500, CellSize = 1, HeldSeenCells = 135 };
        f.Snapshot(trSnap);
        var cells2 = new int[135 * 2];
        Array.Copy(cells, cells2, cells.Length);
        for (int i = 130; i < 135; i++) { cells2[i * 2] = 100 + i; cells2[i * 2 + 1] = 200; }
        f.CellsSnapshot(cells2, 3000, 1);
        w.Flush(5000);
        w.Pump(null, a => { if (a.Kind == "cells_sync") { if (a.More) f.CellsAgain(a); else f.CellsDone(a); } });
        long c2 = N(db, "SELECT COUNT(*) FROM spatial_cells WHERE member_id = 'claude' AND state = 'seen'");
        long wLast = N(db, "SELECT json_extract(payload_json, '$.written.cells') FROM events WHERE member_id = 'claude' AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'travel_cells' ORDER BY event_id DESC LIMIT 1");
        long heldSeen = N(db, "SELECT json_extract(payload_json, '$.held.seen') FROM events WHERE member_id = 'claude' AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'travel' ORDER BY event_id DESC LIMIT 1");
        w.Stop(2000);
        C(c1 == 130 && chunks == 3 && ev1 == 3 && chunkSeqs.Count == 3 && expSeq > chunkSeqs[0] && expSeq < chunkSeqs[1]
          && reChunks == 1 && ev2 == 3 && c2 == 135 && wLast == 5 && heldSeen == 135 && w.Rejected == 0,
            $"MDB-P19 CellsSync: first 130 cells in 3 chunks ({chunks}/{ev1}), interleaved exp seq {expSeq} between ({chunkSeqs[0]}, {chunkSeqs[1]}), re-attach wrote 0 ({reChunks}/{ev2}), partial +5 ({c2}/{wLast}), held.seen={heldSeen}");

        // Mid-sync Stop leaves travel_cells done=0; re-attach with 0 missing closes done=1, and re-attach with remaining cells resumes cleanly
        string db2 = MemProducerTests.NewDb();
        var w2 = new AIMemWriter(db2, "w-cells2", sync: true) { CellsChunkSize = 50 };
        var f2 = new AIMemFeed(w2, "claude");
        bool sawMore = false;
        w2.OnAck = a => { if (a.Kind == "cells_sync" && a.More) sawMore = true; };   // stop after first chunk (do not call CellsAgain)
        f2.CellsSnapshot(cells, 1000, 1);
        w2.Stop(2000);
        long midCount = N(db2, "SELECT COUNT(*) FROM spatial_cells WHERE member_id = 'claude'");
        long midDone = N(db2, "SELECT json_extract(payload_json, '$.done') FROM events WHERE member_id = 'claude' AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'travel_cells' ORDER BY event_id DESC LIMIT 1");
        // Re-attach with only the already-committed 50 cells: 0 new inserts, but closes pending done=0 -> done=1
        var first50 = new int[50 * 2]; Array.Copy(cells, first50, first50.Length);
        var w2b = new AIMemWriter(db2, "w-cells2", sync: true) { CellsChunkSize = 50 };
        var f2b = new AIMemFeed(w2b, "claude");
        f2b.CellsSnapshot(first50, 1500, 1);
        w2b.Stop(2000);
        long closedDone = N(db2, "SELECT json_extract(payload_json, '$.done') FROM events WHERE member_id = 'claude' AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'travel_cells' ORDER BY event_id DESC LIMIT 1");
        var w3 = new AIMemWriter(db2, "w-cells2", sync: false) { RetryDelaysMs = new[] { 20 }, CellsChunkSize = 50 };
        var f3 = new AIMemFeed(w3, "claude");
        f3.CellsSnapshot(cells, 2000, 1);
        sw.Restart();
        while (sw.ElapsedMilliseconds < 15000)
        {
            bool more = false;
            w3.Flush(5000);
            w3.Pump(null, a => { if (a.Kind == "cells_sync") { if (a.More) { if (f3.CellsAgain(a)) more = true; } else f3.CellsDone(a); } });
            if (!more && w3.Queued == 0) break;
        }
        w3.Stop(2000);
        long endCount = N(db2, "SELECT COUNT(*) FROM spatial_cells WHERE member_id = 'claude'");
        long endDone = N(db2, "SELECT json_extract(payload_json, '$.done') FROM events WHERE member_id = 'claude' AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'travel_cells' ORDER BY event_id DESC LIMIT 1");
        C(sawMore && midCount == 50 && midDone == 0 && closedDone == 1 && endCount == 130 && endDone == 1 && w3.Rejected == 0,
            $"MDB-P19 mid-sync Stop + zero-missing close + resume: {midCount}(done={midDone}) -> closed(done={closedDone}) -> {endCount}(done={endDone})");
    }

    // MDB-P20: attach-time ExpBackfill repairs interior missing exp IDs from events*.jsonl (preserving pre-DB window and newer avoid zones)
    private static void ExpBackfillRecovery()
    {
        // JSON field extractor & goal_kind normalization edge cases (MS-C2, MS-C3)
        C(AIMemApply.TryExtractEventId("{\"t\":1,\"id\":42,\"d\":{\"id\":999}}", out long qid) && qid == 42
          && !AIMemApply.TryExtractEventId("{\"id\":2.,\"sess\":\"s1\"}", out _)
          && !AIMemApply.TryExtractEventId("{\"id\":2.5,\"sess\":\"s1\"}", out _)
          && !AIMemApply.TryExtractEventId("{\"id\":1e2,\"sess\":\"s1\"}", out _)
          && !AIMemApply.TryExtractEventId("{\"id\":\"42\",\"sess\":\"s1\"}", out _)
          && !AIMemApply.TryExtractEventId("{\"id\":42 garbage}", out _)
          && AIMemApply.ExtractRawField("{\"id\":42,\"d\":{\"say\":\"a\\\"b}\",\"nested\":{\"x\":1}},\"src\":\"game\"}", "d") == "{\"say\":\"a\\\"b}\",\"nested\":{\"x\":1}}",
            "MDB-P20 TryExtractEventId rejects malformed/non-integer ids and ExtractRawField handles nested braces and escaped quotes");
        bool allKindsMatch = true;
        foreach (var info in AIGoalKinds.All)
            if (info.WireName != null && AIMemApply.NormalizeGoalKind(info.WireName) != info.Kind.ToString().ToLowerInvariant()) allKindsMatch = false;
        C(allKindsMatch, "MDB-P20 NormalizeGoalKind matches every AIGoalKinds.All WireName -> GoalKind lowercase name");

        string root = MemDbTests.TempRoot(), md = System.IO.Path.Combine(root, "claude");
        System.IO.Directory.CreateDirectory(md);
        // File has ids 1..10: 1..2 pre-DB, 3 in DB (minId), corrupt lines for id 4 skipped, 4..7 missing (4 chat, 5 avoid_clear, 6 goal_start sort_chest, 7 goal_end), 8..10 in DB (9 newer avoid_set)
        var lines = new[]
        {
            "{\"id\":1,\"sess\":\"s0\",\"t\":50,\"play\":0,\"kind\":\"session_start\",\"run\":null,\"ents\":[],\"src\":\"game\",\"d\":{\"play\":0}}",
            "{\"id\":2,\"sess\":\"s0\",\"t\":60,\"play\":10,\"kind\":\"chat\",\"run\":null,\"ents\":[],\"src\":\"host\",\"d\":{\"text\":\"pre-db\"}}",
            "{\"id\":3,\"sess\":\"s1\",\"t\":100,\"play\":20,\"kind\":\"session_start\",\"run\":null,\"ents\":[],\"src\":\"game\",\"d\":{\"play\":20}}",
            "{\"id\":4.,\"sess\":\"s1\",\"t\":109,\"play\":29,\"kind\":\"chat\",\"run\":null,\"ents\":[],\"src\":\"host\",\"d\":{\"text\":\"corrupt-dot\"}}",
            "{\"id\":4,\"sess\":\"\",\"t\":109,\"play\":29,\"kind\":\"chat\",\"run\":null,\"ents\":[],\"src\":\"host\",\"d\":{\"text\":\"empty-sess\"}}",
            "{\"id\":4,\"sess\":\"s1\",\"t\":110,\"play\":30,\"kind\":\"chat\",\"run\":null,\"ents\":[\"player:Host\"],\"src\":\"host\",\"d\":{\"text\":\"hello gap\",\"say\":\"hi\"}}",
            "{\"id\":5,\"sess\":\"s1\",\"t\":120,\"play\":40,\"kind\":\"avoid_clear\",\"run\":null,\"ents\":[\"cell:2,-2\"],\"src\":\"llm\",\"d\":{\"at\":\"tile:40,-20\"}}",
            "{\"id\":6,\"sess\":\"s1\",\"t\":130,\"play\":50,\"kind\":\"goal_start\",\"run\":\"s1.6\",\"ents\":[\"item:Wood\"],\"src\":\"llm\",\"d\":{\"key\":\"sort_chest\",\"count\":10,\"start\":0,\"source\":\"llm\",\"c\":{}}}",
            "{\"id\":7,\"sess\":\"s1\",\"t\":140,\"play\":60,\"kind\":\"goal_end\",\"run\":\"s1.6\",\"ents\":[\"item:Wood\"],\"src\":\"game\",\"d\":{\"run\":\"s1.6\",\"sess\":\"s1\",\"key\":\"sort_chest\",\"kind\":\"sortchest\",\"item\":\"Wood\",\"count\":10,\"outcome\":\"done\",\"cls\":\"\",\"cause\":\"\",\"got\":10,\"took\":-1,\"moved\":-1,\"source\":\"llm\",\"source_raw\":\"llm\"}}",
            "{\"id\":8,\"sess\":\"s2\",\"t\":200,\"play\":60,\"kind\":\"session_start\",\"run\":null,\"ents\":[],\"src\":\"game\",\"d\":{\"play\":60}}",
            "{\"id\":9,\"sess\":\"s2\",\"t\":210,\"play\":70,\"kind\":\"avoid_set\",\"run\":null,\"ents\":[\"cell:2,-2\"],\"src\":\"llm\",\"d\":{\"at\":\"tile:40,-20\",\"tile\":[40,-20],\"r\":6,\"why\":\"boss\",\"set\":210}}",
            "{\"id\":10,\"sess\":\"s2\",\"t\":220,\"play\":80,\"kind\":\"session_end\",\"run\":null,\"ents\":[],\"src\":\"game\",\"d\":{\"reason\":\"leave\"}}",
        };
        System.IO.File.WriteAllText(System.IO.Path.Combine(md, "events.jsonl"), string.Join("\n", lines) + "\n");

        string db = MemProducerTests.NewDb();
        var w = new AIMemWriter(db, "w-bf", sync: false) { RetryDelaysMs = new[] { 20 }, BackfillChunkLines = 2 };
        var f = new AIMemFeed(w, "claude");
        // Seed DB with ids 3, 8, 9, 10 (leaving pre-DB 1..2 out and interior gap 4..7)
        f.ExpEvent(3, "s1", 100, 20, "session_start", null, null, "game", "{\"play\":20}");
        f.ExpEvent(8, "s2", 200, 60, "session_start", null, null, "game", "{\"play\":60}");
        f.ExpEvent(9, "s2", 210, 70, "avoid_set", null, new[] { "cell:2,-2" }, "llm", "{\"at\":\"tile:40,-20\",\"tile\":[40,-20],\"r\":6,\"why\":\"boss\",\"set\":210}");
        f.ExpEvent(10, "s2", 220, 80, "session_end", null, null, "game", "{\"reason\":\"leave\"}");
        w.Flush(5000);

        int bfChunks = 0;
        f.ExpBackfill(md, 300);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 15000)
        {
            bool more = false;
            w.Flush(5000);
            w.Pump(null, a => { if (a.Kind == "exp_backfill") { bfChunks++; if (f.BackfillAgain(a)) more = true; } });
            if (!more && w.Queued == 0) break;
        }
        // Running ExpBackfill again when no gaps remain writes 0 new markers
        f.ExpBackfill(md, 400);
        w.Flush(5000);
        w.Pump(null, a => { if (a.Kind == "exp_backfill") f.BackfillAgain(a); });

        // SnapZone with same avoid zone (r=6, why='boss') must recognize id=9 (t=210) as newest over backfilled id=5 avoid_clear (t=120)
        var az = new AIMemSnapshot { Part = "avoid", Utc = 450 };
        az.Zones.Add(new AIMemSnapshot.Zone { At = "tile:40,-20", X = 40, Y = -20, HasTile = true, R = 6, Why = "boss", Set = 210 });
        f.Snapshot(az);
        w.Flush(5000);
        w.Stop(2000);

        string gotIds = Join(Rows(db, "SELECT source_event_id FROM events WHERE member_id = 'claude' AND source = 'exp' ORDER BY source_event_id"));
        long markers = N(db, "SELECT COUNT(*) FROM events WHERE member_id = 'claude' AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'exp_backfill'");
        string runRow = Join(Rows(db, "SELECT run_id, goal_key, goal_kind, outcome, got FROM goal_runs WHERE member_id = 'claude' AND run_id = 's1.6'"));
        long avoidSnapWritten = N(db, "SELECT json_extract(payload_json, '$.written.zones') FROM events WHERE member_id = 'claude' AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'avoid' ORDER BY event_id DESC LIMIT 1");
        C(gotIds == "3 | 4 | 5 | 6 | 7 | 8 | 9 | 10" && bfChunks == 2 && markers == 2 && runRow == "s1.6,sort_chest,sortchest,done,10" && avoidSnapWritten == 0 && w.Rejected == 0,
            $"MDB-P20 ExpBackfill: ids [{gotIds}] (corrupt lines skipped, pre-DB 1..2 untouched), 2 chunks ({bfChunks}/{markers}), goal_runs [{runRow}], newer avoid_set preserved (snap written {avoidSnapWritten})");

        // MS-C1: closed-run goal_continue backfill (ReplayLoadClose ran before ExpBackfill) & out-of-order earlier continue must not clobber newer continue
        string md2 = System.IO.Path.Combine(root, "gpt");
        System.IO.Directory.CreateDirectory(md2);
        var gcLines = new[]
        {
            "{\"id\":1,\"sess\":\"s1\",\"t\":100,\"play\":10,\"kind\":\"session_start\",\"run\":null,\"ents\":[],\"src\":\"game\",\"d\":{\"play\":10}}",
            "{\"id\":2,\"sess\":\"s1\",\"t\":110,\"play\":15,\"kind\":\"goal_start\",\"run\":\"s1.2\",\"ents\":[\"item:Wood\"],\"src\":\"llm\",\"d\":{\"key\":\"gather:Wood\",\"count\":10,\"start\":0,\"source\":\"llm\",\"c\":{}}}",
            "{\"id\":3,\"sess\":\"s1\",\"t\":120,\"play\":20,\"kind\":\"goal_continue\",\"run\":\"s1.2\",\"ents\":[\"item:Wood\"],\"src\":\"host\",\"d\":{\"key\":\"gather:Wood\",\"count\":25,\"source\":\"host:cmd\"}}",
            "{\"id\":4,\"sess\":\"s2\",\"t\":200,\"play\":20,\"kind\":\"goal_end\",\"run\":\"s1.2\",\"ents\":[\"item:Wood\"],\"src\":\"game\",\"d\":{\"run\":\"s1.2\",\"sess\":\"s2\",\"key\":\"gather:Wood\",\"kind\":\"gather\",\"item\":\"Wood\",\"count\":25,\"outcome\":\"unknown\",\"cls\":\"\",\"cause\":\"load\",\"got\":-1,\"took\":-1,\"moved\":-1,\"source\":\"host\",\"source_raw\":\"host:cmd\"}}",
            "{\"id\":5,\"sess\":\"s2\",\"t\":200,\"play\":20,\"kind\":\"session_start\",\"run\":null,\"ents\":[],\"src\":\"game\",\"d\":{\"play\":20}}",
            "{\"id\":6,\"sess\":\"s2\",\"t\":210,\"play\":30,\"kind\":\"goal_start\",\"run\":\"s2.6\",\"ents\":[\"item:Wood\"],\"src\":\"llm\",\"d\":{\"key\":\"gather:Wood\",\"count\":5,\"start\":0,\"source\":\"llm\",\"c\":{}}}",
            "{\"id\":7,\"sess\":\"s2\",\"t\":220,\"play\":35,\"kind\":\"goal_continue\",\"run\":\"s2.6\",\"ents\":[\"item:Wood\"],\"src\":\"llm\",\"d\":{\"key\":\"gather:Wood\",\"count\":15,\"source\":\"llm:early\"}}",
            "{\"id\":8,\"sess\":\"s2\",\"t\":230,\"play\":40,\"kind\":\"goal_continue\",\"run\":\"s2.6\",\"ents\":[\"item:Wood\"],\"src\":\"host\",\"d\":{\"key\":\"gather:Wood\",\"count\":30,\"source\":\"host:late\"}}",
        };
        System.IO.File.WriteAllText(System.IO.Path.Combine(md2, "events.jsonl"), string.Join("\n", gcLines) + "\n");
        string dbGc = MemProducerTests.NewDb();
        var wGc = new AIMemWriter(dbGc, "w-bf-gc", sync: true);
        var fGc = new AIMemFeed(wGc, "gpt");
        // Closed run s1.2: start(2) + LoadClose end(4) committed, continue(3) missing; open run s2.6: start(6) + later continue(8) committed, earlier continue(7) missing
        fGc.ExpEvent(1, "s1", 100, 10, "session_start", null, null, "game", "{\"play\":10}");
        fGc.Begin("goal");
        fGc.ExpEvent(2, "s1", 110, 15, "goal_start", "s1.2", new[] { "item:Wood" }, "llm", "{\"key\":\"gather:Wood\",\"count\":10,\"start\":0,\"source\":\"llm\",\"c\":{}}");
        fGc.GoalRun("start", "s1.2", "gather:Wood", "gather", "Wood", "", "llm", "llm", 10);
        fGc.End();
        fGc.Begin("goal");
        fGc.ExpEvent(4, "s2", 200, 20, "goal_end", "s1.2", new[] { "item:Wood" }, "game", "{\"run\":\"s1.2\",\"sess\":\"s2\",\"key\":\"gather:Wood\",\"kind\":\"gather\",\"item\":\"Wood\",\"count\":10,\"outcome\":\"unknown\",\"cls\":\"\",\"cause\":\"load\",\"got\":-1,\"took\":-1,\"moved\":-1,\"source\":\"llm\",\"source_raw\":\"llm\"}");
        fGc.GoalRun("end", "s1.2", "gather:Wood", "gather", "Wood", "", "llm", "llm", 10, "unknown", "", "load");
        fGc.End();
        fGc.ExpEvent(5, "s2", 200, 20, "session_start", null, null, "game", "{\"play\":20}");
        fGc.Begin("goal");
        fGc.ExpEvent(6, "s2", 210, 30, "goal_start", "s2.6", new[] { "item:Wood" }, "llm", "{\"key\":\"gather:Wood\",\"count\":5,\"start\":0,\"source\":\"llm\",\"c\":{}}");
        fGc.GoalRun("start", "s2.6", "gather:Wood", "gather", "Wood", "", "llm", "llm", 5);
        fGc.End();
        fGc.Begin("goal");
        fGc.ExpEvent(8, "s2", 230, 40, "goal_continue", "s2.6", new[] { "item:Wood" }, "host", "{\"key\":\"gather:Wood\",\"count\":30,\"source\":\"host:late\"}");
        fGc.GoalRun("continue", "s2.6", "gather:Wood", "gather", "Wood", "", "host", "host:late", 30);
        fGc.End();
        fGc.ExpBackfill(md2, 300);
        // MS-C4: same-second mem snapshot avoid_set(t=400) followed by exp avoid_clear(t=400) must treat zone as cleared (re-snap writes 1)
        var snSame = new AIMemSnapshot { Part = "avoid", Utc = 400 };
        snSame.Zones.Add(new AIMemSnapshot.Zone { At = "tile:10,10", X = 10, Y = 10, HasTile = true, R = 4, Why = "expiring", Set = 100 });
        fGc.Snapshot(snSame);
        fGc.ExpEvent(9, "s2", 400, 50, "avoid_clear", null, new[] { "cell:0,0" }, "llm", "{\"at\":\"tile:10,10\"}");
        var snAgain = new AIMemSnapshot { Part = "avoid", Utc = 401 };
        snAgain.Zones.Add(new AIMemSnapshot.Zone { At = "tile:10,10", X = 10, Y = 10, HasTile = true, R = 4, Why = "expiring", Set = 100 });
        fGc.Snapshot(snAgain);
        wGc.Stop(2000);
        string closedRun = Join(Rows(dbGc, "SELECT continues, count, source, source_raw, outcome FROM goal_runs WHERE member_id = 'gpt' AND run_id = 's1.2'"));
        string openRun = Join(Rows(dbGc, "SELECT continues, count, source, source_raw FROM goal_runs WHERE member_id = 'gpt' AND run_id = 's2.6'"));
        long sameSecResnap = N(dbGc, "SELECT json_extract(payload_json, '$.written.zones') FROM events WHERE member_id = 'gpt' AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'avoid' ORDER BY event_id DESC LIMIT 1");
        C(closedRun == "1,25,host,host:cmd,unknown" && openRun == "2,30,host,host:late" && sameSecResnap == 1 && wGc.Rejected == 0,
            $"MDB-P20 MS-C1/C4: closed run continue [{closedRun}], out-of-order open run [{openRun}], same-sec snapshot->exp clear resnap={sameSecResnap}");

        // MS-C7 source guard: memsql.off stops lingering writer and AttachSnapshot requires live MemSink
        string sqlSrc = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIMemSql.cs"));
        string expSrc = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIExperience.cs"));
        C(sqlSrc.Contains("StopWriter(\"memsql.off\")") && expSrc.Contains("if (AIMemSql.On) { if (r.MemSink != null) AIMemSql.AttachSnapshot(); }"),
            "MDB-P20 MS-C7: memsql.off stops lingering writer on world switch and AttachSnapshot requires r.MemSink != null");

        // Unrecoverable gap (id missing from event files too): 0 markers written, gap remains visible
        string dbMiss = MemProducerTests.NewDb();
        var wm = new AIMemWriter(dbMiss, "w-bf-miss", sync: true);
        var fm = new AIMemFeed(wm, "claude");
        fm.ExpEvent(100, "s9", 500, 10, "session_start", null, null, "game", "{\"play\":10}");
        fm.ExpEvent(102, "s9", 510, 20, "session_end", null, null, "game", "{\"reason\":\"leave\"}");
        fm.ExpBackfill(md, 600);
        wm.Stop(2000);
        long missMarkers = N(dbMiss, "SELECT COUNT(*) FROM events WHERE kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'exp_backfill'");
        C(missMarkers == 0 && N(dbMiss, "SELECT COUNT(*) FROM events WHERE source = 'exp'") == 2,
            $"MDB-P20 unrecoverable gap (id 101 absent from files): 0 markers written ({missMarkers})");
    }

    private static void PreChecks()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true); var f = new AIMemFeed(w, "claude");
        var a = new AIMemSnapshot { Part = "memory", Utc = 1 }; a.Finds.Add(F("", 0, 1, 1, 1, 1, 1, 1));
        var b = new AIMemSnapshot { Part = "travel", Utc = 1 }; b.Exits.Add(new AIMemSnapshot.ExitSnap { Key = "" });
        var csBad = new AIMemBatch("claude", "cells_sync"); csBad.Add(new AIMemCellsSync { Member = "claude", State = "bad", CellSize = 1 });
        var bfBad = new AIMemBatch("claude", "exp_backfill"); bfBad.Add(new AIMemExpBackfill { Member = "claude", MemberDir = "" });
        f.Snapshot(a); f.Snapshot(b); w.Post(csBad); w.Post(bfBad);
        w.Stop(2000);
        var why = Rows(db, "SELECT reason FROM write_batches WHERE status = 'rejected' ORDER BY committed_sequence").Select(r => r[0]).ToList();
        C(why.Count == 4 && why[0].Contains("find without its kind") && why[1].Contains("exit without its key")
          && why[2].Contains("cells sync state") && why[3].Contains("exp backfill without"),
            $"MDB-P16 pre-checks: find/exit/cells_sync/exp_backfill invalid batches rejected [{string.Join(" | ", why)}]");
    }
}
