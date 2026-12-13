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

    public static void Run() { Finds(); NoDamageAndCells(); Exits(); TravelCellsAndStop(); PreChecks(); LiveZone(); Talk(); }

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
          && trav.Contains("if (memSql) AIMemSql.Cell(key.X, key.Y);")
          && trav.Contains("if (memSql) AIMemSql.FlushCells("),
            "MDB-P15 hooks: AIMemory has zero AIMemSql.Cell calls; AITravel guards Cell and FlushCells behind memSql");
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

    private static void PreChecks()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true); var f = new AIMemFeed(w, "claude");
        var a = new AIMemSnapshot { Part = "memory", Utc = 1 }; a.Finds.Add(F("", 0, 1, 1, 1, 1, 1, 1));
        var b = new AIMemSnapshot { Part = "travel", Utc = 1 }; b.Exits.Add(new AIMemSnapshot.ExitSnap { Key = "" });
        f.Snapshot(a); f.Snapshot(b);
        w.Stop(2000);
        var why = Rows(db, "SELECT reason FROM write_batches WHERE status = 'rejected' ORDER BY committed_sequence").Select(r => r[0]).ToList();
        C(why.Count == 2 && why[0].Contains("find without its kind") && why[1].Contains("exit without its key"), $"MDB-P16 pre-checks: a find without kind, an exit without key rejected [{string.Join(" | ", why)}]");
    }
}
