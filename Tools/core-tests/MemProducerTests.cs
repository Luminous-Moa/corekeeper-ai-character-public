// 기억 SQLite 단계 B3 (2026-11-23; design work/2026-11/2026-11-16-기억조회이전/design-v3.md 2.1 W2 W7 W8, D6, D10, J1, J5;
// design-v2.md 2.2, 3.1a, 3.2 W2 W7 W8): what the producers' hooks hand the writer at a run's end (the people near), at an
// exit's result and at a placing, and the rows the writer makes of them. Real winsqlite3; every database under
// %TEMP%\memdb-tests-*. The game side (the hooks behind AIMemSql.On) is held by the replay in the B3·B4 result's folder
// (memsql off: the same bytes) and by compile-check.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static partial class MemProducerTests
{
    private const string World = MemDbTests.World;
    private static void C(bool ok, string what) => Program.Check(ok, what);
    private static AISqlite Ro(string path) => AISqlite.Open(path, create: false, readOnly: true);
    private static long N(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.ScalarLong(sql, -1, a); }
    private static string S(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.Scalar(sql, a); }
    private static List<string[]> Rows(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.Rows(sql, a); }
    private static string Join(IEnumerable<string[]> rows) => string.Join(" | ", rows.Select(r => string.Join(",", r.Select(x => x ?? "∅"))));
    internal static AIMemWriter W(string path, bool sync = false) => new AIMemWriter(path, World, sync) { RetryDelaysMs = new[] { 20 }, BusyMs = 50 };
    internal static string NewDb() => AIMemDb.PathFor(Path.Combine(MemDbTests.TempRoot(), "AIPlayers"), World);

    public static void Run()
    {
        Nearby(); NearbyOnce(); EventPeople(); ItemSources(); ExitRows(); ExitClasses(); PlacedRows(); B3PreChecks();
        RunB4();
        RunFinds();   // 희귀 자연 채집물 (MemProducerTests.Finds.cs)
    }

    // a goal run's start and its end (the end's goal_end event and the run's end in one batch, as ExpRecorder.End)
    internal static void Goal(AIMemFeed f, long id, string run, string outcome)
    {
        f.ExpEvent(id, "s", 1000 + id, id, "goal_start", run, null, "game", "{}");
        f.GoalRun("start", run, "gather:Wood", "gather", "Wood", null, "llm", "llm", 4);
        f.Begin("goal");
        f.ExpEvent(id + 1, "s", 1001 + id, id + 1, "goal_end", run, new[] { "item:Wood", "player:Luminous" }, "game", "{\"tile\":[3,4]}");
        f.GoalRun("end", run, "gather:Wood", "gather", "Wood", null, "llm", "llm", 4, outcome, "", "", 4, -1, -1, "{}");
        f.End();
    }
    private static List<string[]> NearRows(string db, string run) => Rows(db, @"SELECT ee.ord, en.kind, en.scope, en.source_id, ee.role FROM goal_runs g JOIN event_entities ee ON ee.event_id = g.end_event AND ee.role LIKE 'nearby%'
JOIN entities en ON en.entity_id = ee.entity_id WHERE g.run_id = ? ORDER BY ee.ord", run);
    private static long Known(string db, string run) => N(db, "SELECT nearby_known FROM goal_runs WHERE run_id = ?", run);

    // MDB-P1 (design-v3 2.1 W2): the supplier is asked at an end of a known outcome only; its names (nearest first) are the
    // end event's nearby roles after its own rows — the player_name of the name without (AI) / (호스트), the very entity of the
    // events' player:<name>; nearby_known 1 even for none. Unknown outcome, a null answer, a throw, no supplier: 0, no row.
    private static void Nearby()
    {
        string db = NewDb(); var w = W(db, sync: true);
        int asked = 0; IList<string> answer = new[] { "Luminous(호스트)", "Gemini(AI)" }; bool fail = false;
        var f = new AIMemFeed(w, "claude") { NearbyNow = () => { asked++; if (fail) throw new InvalidOperationException("t"); return answer; } };
        Goal(f, 10, "s.1", "success");
        int askedEnd = asked;
        answer = new string[0]; Goal(f, 20, "s.2", "failed");
        answer = null; Goal(f, 30, "s.3", "success");
        answer = new[] { "x(AI)" }; Goal(f, 40, "s.4", "unknown");
        fail = true; Goal(f, 50, "s.5", "success");
        fail = false; f.NearbyNow = null; Goal(f, 60, "s.6", "success");
        w.Stop(2000);
        C(askedEnd == 1 && asked == 4, $"MDB-P1 the supplier asked once per end of a known outcome (start / continue never, unknown never): {askedEnd} at the first end, {asked} in all (want 1, 4)");
        var r1 = NearRows(db, "s.1");
        long ordEnd = N(db, "SELECT MAX(ord) FROM event_entities ee JOIN goal_runs g ON g.end_event = ee.event_id WHERE g.run_id = 's.1' AND ee.role NOT LIKE 'nearby%'");
        C(Known(db, "s.1") == 1 && Join(r1) == $"{ordEnd + 1},player_name,world,Luminous,nearby_host | {ordEnd + 2},player_name,world,Gemini,nearby"
          && N(db, "SELECT COUNT(DISTINCT entity_id) FROM entities WHERE kind = 'player_name' AND source_id = 'Luminous'") == 1,
            $"MDB-P1 an end with people near: nearby_known 1, the end event's roles after its rows, nearest first, the plain names (Luminous is the goal_end's player:Luminous entity); the host of that moment ((호스트)) nearby_host, the AI nearby (묶음④, bundle-3 review 중요-1) [{Join(r1)}]");
        C(Known(db, "s.2") == 1 && NearRows(db, "s.2").Count == 0, "MDB-P1 none near (an empty answer): nearby_known 1, no row (looked, nobody)");
        C(Known(db, "s.3") == 0 && Known(db, "s.4") == 0 && Known(db, "s.5") == 0 && Known(db, "s.6") == 0
          && NearRows(db, "s.3").Count + NearRows(db, "s.4").Count + NearRows(db, "s.5").Count + NearRows(db, "s.6").Count == 0
          && N(db, "SELECT COUNT(*) FROM goal_runs WHERE outcome IS NOT NULL") == 6,
            "MDB-P1 not recorded (nearby_known 0, no row) for a null answer (another member acting), an unknown outcome (a reset / leave), a supplier that throws, no supplier — the runs still end");
        C(N(db, "SELECT COUNT(*) FROM event_entities WHERE role LIKE 'nearby%'") == 2 && N(db, "SELECT COUNT(*) FROM event_entities WHERE role = 'nearby_host'") == 1, "MDB-P1 two nearby rows in all, one of them the host's");
    }

    // MDB-P2 (design v2 3.1a-4 ①③ for nearby): the same end resent (its event already there, the run already ended) adds no
    // second row; a LoadClose-like end of a run the database never started (IfRunOpen) with people near writes nothing; the
    // queue goes on
    private static void NearbyOnce()
    {
        string db = NewDb(); var w = W(db);
        var f = new AIMemFeed(w, "claude") { NearbyNow = () => new[] { "Luminous(호스트)" } };
        Goal(f, 10, "s.1", "success");
        f.Begin("goal");   // the same end line again (a resend after a lost ACK of another batch)
        f.ExpEvent(11, "s", 1011, 11, "goal_end", "s.1", new[] { "item:Wood", "player:Luminous" }, "game", "{\"tile\":[3,4]}");
        f.GoalRun("end", "s.1", "gather:Wood", "gather", "Wood", null, "llm", "llm", 4, "success", "", "", 4, -1, -1, "{}");
        f.End();
        var b = new AIMemBatch("claude", "goal");
        int ev = b.Add(new AIMemEvent { Member = "claude", Session = "s", SourceEventId = 99, Kind = "goal_end", Run = "s.never", IfRunOpen = true, OccurredUtc = 1, KnownUtc = 1 });
        var g = new AIMemGoalRun { Member = "claude", RunId = "s.never", Phase = "end", Outcome = "success", EventIndex = ev, IfRunOpen = true, NearbyKnown = true };
        g.Nearby.Add("Gemini(AI)"); b.Add(g);
        w.Post(b);
        f.ExpEvent(100, "s", 2000, 100, "tick", null, null, "game", "{}");
        C(w.Flush(5000) && w.Rejected == 0 && w.FailedBatch == null, $"MDB-P2 every batch resolved, none failing or rejected ({w.StatusLine()})");
        C(N(db, "SELECT COUNT(*) FROM event_entities WHERE role LIKE 'nearby%'") == 1 && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'goal_end'") == 1
          && N(db, "SELECT COUNT(*) FROM goal_runs WHERE run_id = 's.never'") == 0 && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'tick'") == 1,
            $"MDB-P2 the resent end: one goal_end, one nearby row; the end of a run never started: no run, no row; the batch after committed ({N(db, "SELECT COUNT(*) FROM event_entities WHERE role LIKE 'nearby%'")} nearby rows)");
        w.Stop(2000);
    }

    // MDB-P3: the people an experience event says were there (d.with) are its nearby / nearby_host roles after its other rows, in the
    // order written, on the player_name every record shares; a name without its tail, an empty list and a goal_end's summary give
    // none; the same event sent twice has one set; a boss's mark is a mention
    private static void EventPeople()
    {
        string db = NewDb(); var w = W(db);
        var f = new AIMemFeed(w, "claude");
        void Seen(AIMemFeed to) => to.ExpEvent(10, "s", 1000, 10, "boss_seen", null, new[] { "enemy:SlimeBoss", "boss:ab12cd34.1:77:2", "cell:0,0", "area:Slime" }, "game", "{\"boss\":\"SlimeBoss\",\"tile\":[3,4],\"with\":[\"Gemini(AI)\",\"Luminous(호스트)\"]}");
        Seen(f); Seen(f);
        Seen(new AIMemFeed(w, "gemini"));
        f.ExpEvent(11, "s", 1001, 11, "goal_start", "s.11", null, "game", "{\"with\":[]}");
        f.ExpEvent(12, "s", 1002, 12, "area_enter", null, null, "game", "{\"with\":[\"Gemini\"]}");
        bool flushed = w.Flush(5000);
        var rows = Rows(db, @"SELECT ee.ord, en.kind, en.source_id, ee.role FROM events e JOIN event_entities ee ON ee.event_id = e.event_id JOIN entities en ON en.entity_id = ee.entity_id
WHERE e.member_id = 'claude' AND e.kind = 'boss_seen' AND (ee.role LIKE 'nearby%' OR ee.role = 'mention') ORDER BY ee.ord");
        C(flushed && w.Rejected == 0 && Join(rows) == "1,boss,ab12cd34.1:77:2,mention | 4,player_name,Gemini,nearby | 5,player_name,Luminous,nearby_host",
            $"MDB-P3 the people of an event are its nearby roles, one set for an event sent twice [{Join(rows)}]");
        C(N(db, "SELECT COUNT(*) FROM event_entities WHERE role LIKE 'nearby%'") == 4 && N(db, "SELECT COUNT(*) FROM entities WHERE kind = 'player_name'") == 2 && N(db, "SELECT COUNT(*) FROM entities WHERE kind = 'boss'") == 1,
            "MDB-P3 the other member's event has its own rows on the same names and the same boss mark; an empty list and a name without its tail give none");
        w.Stop(2000);
    }

    // MDB-P3b: where an item came from (item_from): the source is a kind of thing beside the item, a boss's kill a mention too; made by
    // hand names nothing but the item
    private static void ItemSources()
    {
        string db = NewDb(); var w = W(db); var f = new AIMemFeed(w, "claude");
        var made = new AIItemSource { K = AIItemSource.Make, Name = AIItemSource.Hand, Tile = new[] { 3, 4 } };
        var boss = new AIItemSource { K = AIItemSource.Boss, Name = "SlimeBoss", Via = AIItemSource.Chest, Foe = "ab12cd34.1:77:2", Tile = new[] { 5, 6 } };
        f.ExpEvent(1, "s", 1000, 1, "item_from", null, made.Ents("Torch"), "game", $"{{\"item\":\"Torch\",\"count\":4,\"src\":{made.Json()},\"tile\":[3,4]}}");
        f.ExpEvent(2, "s", 1001, 2, "item_from", null, boss.Ents("SlimeSword"), "game", $"{{\"item\":\"SlimeSword\",\"count\":1,\"src\":{boss.Json()},\"tile\":[5,6],\"foe\":\"{boss.Foe}\"}}");
        bool flushed = w.Flush(5000);
        string rows = Join(Rows(db, "SELECT e.source_event_id, ee.role, en.source_id FROM events e JOIN event_entities ee ON ee.event_id = e.event_id JOIN entities en ON en.entity_id = ee.entity_id ORDER BY e.event_id, ee.ord"));
        C(flushed && w.Rejected == 0 && rows == "1,object,Torch | 2,object,SlimeSword | 2,enemy,SlimeBoss | 2,mention,ab12cd34.1:77:2" && N(db, "SELECT COUNT(*) FROM entities WHERE source_id = 'hand'") == 0,
            $"MDB-P3b an item's source is a thing of its event, made by hand none [{rows}]");
        w.Stop(2000);
    }

    // MDB-P4 (design-v3 2.1 W8, v2 2.2 exit): every exit result is an exit_result event (source mem, the open run's, payload
    // mem.exit/1, location = the gate's 16-tile cell) with its exit node (role exit, travel-memory's key) and its place (the
    // gate tile, d.tile; the cell from the tile). B11 (HEAD: H3 removed): an aborted one of 0 steps is written too (the reader
    // applies travel-memory's rule); aborted after steps: kept.
    private static void ExitRows()
    {
        string db = NewDb(); var w = W(db, sync: true); var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1000, 1, "goal_start", "s.7", null, "game", "{}");
        f.GoalRun("start", "s.7", "explore", "explore", "", null, "llm", "llm", 1);
        f.Exit("g:-17,40:E", -17, 40, "E", AITravelRules.DeadEndHalt, AIMemRules.ExitClass(ExitOutcome.DeadEnd), 6, false, "s.7", 1100);
        f.Exit("g:3,4:N", 3, 4, "N", "고른 출구가 사라짐", "blocked", 0, true, "s.7", 1101);   // aborted, 0 steps: written (B11)
        f.Exit("g:3,4:N", 3, 4, "N", "공간 3로 이어짐", "passed", 2, true, null, 1102);   // aborted after 2 steps, no run open
        w.Stop(2000);
        var ev = Rows(db, "SELECT event_id, source, kind, run_id, payload_schema, payload_json, occurred_utc FROM events WHERE kind = 'exit_result' ORDER BY event_id");
        C(ev.Count == 3 && ev[0][1] == "mem" && ev[0][3] == "s.7" && ev[0][4] == "mem.exit/1"
          && ev[0][5] == "{\"key\":\"g:-17,40:E\",\"tile\":[-17,40],\"dir\":\"E\",\"outcome\":\"막다른 길(통로 끝 또는 막힘)\",\"class\":\"dead_end\",\"steps\":6,\"aborted\":false}"
          && ev[1][5].Contains("\"steps\":0,\"aborted\":true")
          && ev[2][3] == null && ev[2][5].Contains("\"class\":\"passed\"") && ev[2][5].Contains("\"aborted\":true"),
            $"MDB-P4 three exit_result events (B11: the aborted one of 0 steps too), source mem, the open run's, payload mem.exit/1 [{Join(ev)}]");
        string e0 = ev[0][0];
        var roles = Rows(db, "SELECT ee.ord, ee.role, en.kind, en.source_id FROM event_entities ee JOIN entities en ON en.entity_id = ee.entity_id WHERE ee.event_id = ? ORDER BY ee.ord", e0);
        var place = Rows(db, "SELECT x, y, tile_how, cx, cy, cell_how FROM event_places WHERE event_id = ?", e0);
        C(Join(roles) == "0,goal_run,goal_run,s.7 | 1,location,cell16,-2,2 | 2,exit,exit,g:-17,40:E" && Join(place) == "-17,40,d.tile,-2,2,tile",
            $"MDB-P4 roles goal_run, location (the cell of -17,40 is -2,2: floor), exit (the key); place the gate tile [{Join(roles)}] [{Join(place)}]");
        C(N(db, "SELECT COUNT(*) FROM entities WHERE kind = 'exit'") == 2 && N(db, "SELECT COUNT(*) FROM event_places") == 3, "MDB-P4 one exit node per key, one place per result");
    }

    // MDB-P5 (design-v3 2.1 W8, D10, J1): the exit class table Tools/core-tests/fixtures/exit-class-table.json — the mod's
    // class (AIMemRules.ExitClass) of every outcome word; the bridge's BLOCKED_RE / DEAD_RE read the same table
    // (Tools/ai-bridge/test/exitclass.test.mjs). Every word the mod writes is in it.
    private static void ExitClasses()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fixtures", "exit-class-table.json");
        var t = (Dictionary<string, object>)AIMemRules.Js.Parse(File.ReadAllText(path));
        var cases = ((List<object>)t["cases"]).Cast<Dictionary<string, object>>().Select(c => ((string)c["outcome"], (string)c["class"], (ExitOutcome)Enum.Parse(typeof(ExitOutcome), (string)c["kind"]))).ToList();
        var bad = cases.Where(c => AIMemRules.ExitClass(c.Item3) != c.Item2).Select(c => $"{c.Item1} {c.Item3}: {AIMemRules.ExitClass(c.Item3)} (table {c.Item2})").ToList();
        // 묶음④ (bundle-3 review 사소-4): + the aborted words AITravel closes a branch with (CloseBranch("…", ExitOutcome.Aborted, true): an exit_result
        // when it took a step), read from its source so a new one is not missed
        var aborted = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AITravel.cs")), "CloseBranch\\(\"([^\"]+)\", ExitOutcome\\.Aborted, true\\)")
            .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).Distinct().ToList();
        C(aborted.Count >= 2 && aborted.Contains("결과 전에 다른 출구를 고름") && aborted.Contains("결과 전에 다른 행동으로 바꿈"), $"MDB-P5 AITravel's aborted words found in its source ({string.Join(" | ", aborted)})");
        var words = ExpBlocked.Outcomes.Concat(new[] { AITravelRules.DeadEndHalt, AITravelRules.LoopHalt, AITravelRules.RelostHalt, AITravelRules.DarkHalt, AITravelRules.LostHalt, AITravelRules.ForkHalt }).Concat(AIMemRules.OldBlocked).Concat(aborted);
        var missing = words.Where(x => !cases.Any(c => c.Item1 == x)).ToList();
        C(bad.Count == 0 && missing.Count == 0 && cases.Count >= 14,
            $"MDB-P5 the exit class table ({cases.Count} rows): the mod's class of each row's kind = the table{(bad.Count > 0 ? " BAD " + string.Join(" | ", bad) : "")}; every word the mod writes and the old ones are in it{(missing.Count > 0 ? " MISSING " + string.Join(" | ", missing) : "")}");
        C(AIMemRules.ExitClass(ExitOutcome.DeadEnd) == "dead_end" && ExitOutcomes.Blocked(ExitOutcome.DeadEnd) && AIMemRules.ExitClass(ExitOutcome.Loop) == "blocked"
          && AIMemRules.ExitClass(ExitOutcome.Relost) == "stopped" && AIMemRules.ExitClass(ExitOutcome.Unknown) == "stopped",
            "MDB-P5 a dead end is dead_end though it is a blocked kind (J1); the loop is blocked (the small fix); the map changing (Relost) is not");
    }

    private static List<string[]> StationObs(string db) => Rows(db, "SELECT o.aspect, o.via, o.identity, o.x, o.y, e.kind, e.source_id FROM observations o JOIN entities e ON e.entity_id = o.entity_id WHERE e.kind = 'station' ORDER BY o.observation_id");

    // MDB-P6 (design-v3 2.1 W7, D6, J5): a placing is one object_placed event (source mem, the open run's) with the placed
    // role to the object's node (this play's instance, instance_of its kind); a station also its presence via placed (identity
    // first), a chest's first contents read via placed after it is still its first look. Moved here (MovedOrigin): nothing at
    // all. The same object confirmed twice in one second: once.
    private static void PlacedRows()
    {
        string db = NewDb(); var w = W(db, sync: true); var f = new AIMemFeed(w, "claude");
        int posted = f.Posted;
        f.Placed("station", "e1.1:40:1", "Workbench", 1001, 5, 6, false, "s.3", 1000);
        f.Placed("station", "e1.1:40:1", "Workbench", 1001, 5, 6, false, "s.3", 1000);   // a second confirm in the same second
        f.Placed("station", "e1.1:41:1", "CookingPot", 1002, 7, 6, true, "s.3", 1001);   // moved here (D6)
        f.Placed("chest", "e1.1:42:1", "WoodenChest", 1003, 8, 8, true, "s.3", 1001);    // moved here (D6)
        int afterMoved = f.Posted;
        f.Placed("chest", "e1.1:43:1", "WoodenChest", 1003, 9, 9, false, null, 1002);
        f.Chest("e1.1:43:1", "WoodenChest", 1003, 9, 9, "contents", "placed", true, 1002, 10, 10);   // AIBase.NoteOpened(placed) a moment after
        w.Stop(2000);
        C(afterMoved - posted == 1, $"MDB-P6 one batch for the station (the same-second repeat and the two moved objects post nothing: {afterMoved - posted})");
        var ev = Rows(db, "SELECT e.kind, e.source, e.run_id, e.payload_json, en.kind, en.source_id FROM events e JOIN event_entities ee ON ee.event_id = e.event_id AND ee.role = 'placed' JOIN entities en ON en.entity_id = ee.entity_id ORDER BY e.event_id");
        C(Join(ev) == "object_placed,mem,s.3,{\"object\":\"station\",\"kind\":\"Workbench\",\"tile\":[5,6]},station,e1.1:40:1 | object_placed,mem,∅,{\"object\":\"chest\",\"kind\":\"WoodenChest\",\"tile\":[9,9]},chest,e1.1:43:1"
          && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'object_placed'") == 2,
            $"MDB-P6 two object_placed events, each with its placed role to the node (the station's run s.3) [{Join(ev)}]");
        C(Join(StationObs(db)) == "presence,placed,first,5,6,station,e1.1:40:1"
          && N(db, "SELECT COUNT(*) FROM entity_links l JOIN entities a ON a.entity_id = l.from_entity JOIN entities k ON k.entity_id = l.to_entity WHERE l.relation = 'instance_of' AND a.source_id IN ('e1.1:40:1','e1.1:43:1') AND k.source_id IN ('Workbench','WoodenChest')") == 2
          && Join(Rows(db, "SELECT x, y, via FROM v_station_current WHERE member_id = 'claude'")) == "5,6,placed",
            $"MDB-P6 the station's presence via placed (first look), its instance_of; v_station_current has it [{Join(StationObs(db))}]");
        C(S(db, "SELECT o.identity FROM observations o JOIN entities e ON e.entity_id = o.entity_id WHERE e.source_id = 'e1.1:43:1'") == "first"
          && N(db, "SELECT COUNT(*) FROM entities WHERE source_id IN ('e1.1:41:1','e1.1:42:1')") == 0 && N(db, "SELECT COUNT(*) FROM events WHERE payload_json LIKE '%CookingPot%' OR payload_json LIKE '%[8,8]%'") == 0,
            "MDB-P6 the placed chest's first contents read is its first look (identity first, not session); the moved pot / chest: no event, no node, no observation (D6)");
    }

    // MDB-P7 (design v2 3.1a-3): the new records that could only fail when applied are rejected before anything is written
    private static void B3PreChecks()
    {
        string db = NewDb(); var w = W(db); var f = new AIMemFeed(w, "claude");
        AIMemEvent E() => new AIMemEvent { Member = "claude", Source = "mem", Kind = "test", PayloadJson = "{}" };
        AIMemBatch B(params AIMemRec[] rs) { var b = new AIMemBatch("claude", "test"); foreach (var r in rs) b.Add(r); return b; }
        var near = new AIMemGoalRun { Member = "claude", RunId = "s.1", Phase = "start", NearbyKnown = true };
        var empty = new AIMemGoalRun { Member = "claude", RunId = "s.1", Phase = "end", NearbyKnown = true }; empty.Nearby.Add("");
        var cases = new List<(string what, AIMemBatch b, string why)>
        {
            ("people near at a start", B(near), "only an end has them"),
            ("an empty name among the people near", B(empty), "an empty name"),
            ("an exit result without its key", B(E(), new AIMemExit { Member = "claude", EventIndex = 0 }), "without member / exit key"),
            ("an exit whose event index is after it", B(new AIMemExit { Member = "claude", Key = "g:1,1:E", EventIndex = 1 }, E()), "no evidence event before it"),
            ("a placed object that is neither chest nor station", B(E(), new AIMemPlaced { Member = "claude", Object = "door", InstanceKey = "k", EventIndex = 0 }), "placed object door"),
            ("a placing without its instance key", B(E(), new AIMemPlaced { Member = "claude", Object = "chest", EventIndex = 0 }), "without member / instance key"),
            ("a station seen without its instance key", B(E(), new AIMemStation { Member = "claude", Aspect = "presence", EventIndex = 0 }), "without its instance key"),
            ("a station absence without its kind", B(E(), new AIMemStation { Member = "claude", Aspect = "absence", EventIndex = 0 }), "without its kind"),
            ("a station aspect outside presence / absence", B(E(), new AIMemStation { Member = "claude", InstanceKey = "k", Aspect = "contents", EventIndex = 0 }), "station aspect contents"),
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
        C(bad.Count == 0 && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'tick'") == cases.Count && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'test'") == 0,
            $"MDB-P7 {cases.Count} new records that could only fail when applied: each rejected at the first try, its reason said, the batch after it committed{(bad.Count > 0 ? " BAD " + string.Join(" | ", bad) : "")}");
        w.Stop(2000);
    }

    static partial void RunB4Impl();
    private static void RunB4() => RunB4Impl();
}
