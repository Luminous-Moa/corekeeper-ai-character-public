// 기억 SQLite 단계 B2 (2026-11-23; design work/2026-11/2026-11-16-기억조회이전/design-v2.md 2.3, 3.1a, 3.2 W1; design-v3.md
// 2.1 W1, 2.2): schema 4 and what the writer reads out of an experience event (Core/AIMemRules.cs) — the rule table shared
// with the bridge's JS, the rows the writer makes, the 3 -> 4 migration and its fill, a failed migration refused.
// Real winsqlite3; every database under %TEMP%\memdb-tests-*.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

public static class MemRulesTests
{
    private const string World = MemDbTests.World;
    private static void C(bool ok, string what) => Program.Check(ok, what);
    private static AISqlite Ro(string path) => AISqlite.Open(path, create: false, readOnly: true);
    private static long N(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.ScalarLong(sql, -1, a); }
    private static string S(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.Scalar(sql, a); }
    private static List<string[]> Rows(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.Rows(sql, a); }
    private static AIMemWriter W(string path, bool sync = false, string expect = null) => new AIMemWriter(path, World, sync, expect) { RetryDelaysMs = new[] { 20 }, BusyMs = 50 };
    private static string NewDb() => AIMemDb.PathFor(Path.Combine(MemDbTests.TempRoot(), "AIPlayers"), World);
    private static bool Until(Func<bool> f, int ms = 5000) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < ms) { if (f()) return true; Thread.Sleep(5); } return f(); }

    public static void Run()
    {
        Table(); Biomes(); NotJson(); NewSchema(); Written(); NumberLater(); NumberFromCatalog(); OnceOnly(); PreChecks(); Migration(); MigrationFails(); MigrationBusy();
    }

    // ------------------------------------------------------------------ the rule table (Tools/core-tests/fixtures/memrules-table.json)

    // JSON text of a value read by AIMemRules.Js.Parse (the case's d back to a line's d)
    private static string J(object v)
    {
        switch (v)
        {
            case null: return "null";
            case bool b: return b ? "true" : "false";
            case double d: return d.ToString("R", CultureInfo.InvariantCulture);
            case string s: return AIMemJson.S(s);
            case List<object> l: return "[" + string.Join(",", l.Select(J)) + "]";
            case Dictionary<string, object> o: return "{" + string.Join(",", o.Select(kv => AIMemJson.S(kv.Key) + ":" + J(kv.Value))) + "}";
            default: throw new InvalidOperationException("json " + v);
        }
    }

    // a writer entity as the bridge's key (objKey with the case's ObjectID names)
    private static string Key(AIMemRules.Ref r, Dictionary<string, object> names)
    {
        switch (r.Kind)
        {
            case "object_kind": return names.TryGetValue(r.Source, out var id) ? "o:" + J(id) : "n:" + r.Source;
            case "player_name": return "p:" + r.Source;
            case "biome": return "area:" + r.Source;
            case "mention": return r.Source;
            default: return "?" + r.Kind + ":" + r.Source;
        }
    }

    private static string Pair(double? a, double? b) => "[" + (a.HasValue ? J(a.Value) : "null") + "," + (b.HasValue ? J(b.Value) : "null") + "]";
    private static string Pair(object v) => v is List<object> l ? "[" + J(l[0]) + "," + J(l[1]) + "]" : "null";
    private static string Strs(IEnumerable<string> xs) => "[" + string.Join(",", xs.Select(AIMemJson.S)) + "]";
    private static string Strs(object v) => Strs(((List<object>)v).Cast<string>());

    // MDB-S4-1: every case of the table — the mod's rules give what MemIndex.add gives (keys, about, tile, cell, plan keys, zone)
    private static void Table()
    {
        string path = Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "memrules-table.json");
        var t = (Dictionary<string, object>)AIMemRules.Js.Parse(File.ReadAllText(path));
        var games = (Dictionary<string, object>)t["games"];
        int ok = 0; var bad = new List<string>();
        foreach (Dictionary<string, object> c in (List<object>)t["cases"])
        {
            var names = (Dictionary<string, object>)games[c.TryGetValue("game", out var g) ? (string)g : "kg"];
            var byNumber = names.ToDictionary(kv => (long)(double)kv.Value, kv => kv.Key);
            var ents = ((List<object>)c["ents"]).Cast<string>().ToList();
            var r = AIMemRules.Derive((string)c["kind"], ents, J(c["d"]), n => byNumber.TryGetValue(n, out var nm) ? nm : null);
            var js = (Dictionary<string, object>)c["js"]; var how = (Dictionary<string, object>)c["how"];
            var diffs = new List<string>();
            void Eq(string what, string mine, string theirs) { if (mine != theirs) diffs.Add($"{what}: {mine} / js {theirs}"); }
            Eq("keys", Strs(r.Keys.Select(k => Key(k, names))), Strs(js["keys"]));
            Eq("about", Strs(r.About.Select(k => Key(k, names))), Strs(js["about"]));
            Eq("tile", r.Place?.TileHow != null ? Pair(r.Place.X, r.Place.Y) : "null", Pair(js["tile"]));
            Eq("cell", r.Place?.CellHow != null ? Pair(r.Place.Cx, r.Place.Cy) : "null", Pair(js["cell"]));
            Eq("plan", Strs(r.PlanSteps), Strs(js["planKeys"]));
            Eq("zone", r.Zone ?? "", js["at"] as string ?? "");
            Eq("tile_how", r.Place?.TileHow ?? "null", how["tile"] as string ?? "null");
            Eq("cell_how", r.Place?.CellHow ?? "null", how["cell"] as string ?? "null");
            if (diffs.Count == 0) ok++; else bad.Add(c["name"] + " — " + string.Join("; ", diffs));
        }
        C(bad.Count == 0 && ok >= 30, $"MDB-S4-1 the rule table: the writer's rules = MemIndex.add on all {ok} cases (c1 not valid + d.tile, a talk event's biome, o:<n> without the catalog, …){(bad.Count > 0 ? " DIFF " + string.Join(" | ", bad) : "")}");
    }

    // MDB-S4-2: the writer's BIOME_KO is the shared file the bridge imports (keys, names, order)
    private static void Biomes()
    {
        var f = (Dictionary<string, object>)AIMemRules.Js.Parse(File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "biome-ko.json")));
        var keys = new List<string>(); foreach (var kv in f) keys.Add(kv.Key);   // Dictionary keeps the insertion order while nothing is removed
        bool same = keys.Count == AIMemRules.BiomeKo.Length;
        for (int i = 0; same && i < keys.Count; i++) same = keys[i] == AIMemRules.BiomeKo[i].Key && (string)f[keys[i]] == AIMemRules.BiomeKo[i].Value;
        string src = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "memderive.mjs"));
        C(same && src.Contains("from './biome-ko.json'") && src.Contains("export const BIOME_KO = BIOME_KO_FILE;"),
            $"MDB-S4-2 AIMemRules.BiomeKo = Tools/ai-bridge/biome-ko.json ({keys.Count} biomes, same order), the file memderive.mjs exports as BIOME_KO");
        C(AIMemRules.Biome("슬라임 지대") == "Slime" && AIMemRules.Biome("sea") == "Sea" && AIMemRules.Biome("야생(자연 지대)") == "Nature" && AIMemRules.Biome("숲") == null,
            "MDB-S4-2 an about area: by a part of the Korean name, by any case of the id, by the whole Korean name; an unknown one none");
    }

    // MDB-S4-3: a d that is not JSON gives nothing (the bridge cannot read such a line)
    private static void NotJson()
    {
        C(AIMemRules.Derive("down", new[] { "cell:1,1" }, "{\"cause\":\"x (1,2)\"", null) == null && AIMemRules.Derive("chat", null, "NaN", null) == null && AIMemRules.Derive("tick", null, null, null) != null,
            "MDB-S4-3 a d that is not JSON: no rows at all (null); none given: read as {}");
    }

    // ------------------------------------------------------------------ the writer

    // MDB-S4-4: a new database is made at schema 4 (the new tables, columns, views and the batches index)
    private static void NewSchema()
    {
        string db = NewDb(); var w = W(db, sync: true);
        new AIMemFeed(w, "claude").ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");
        w.Stop(2000);
        var objs = Rows(db, "SELECT name FROM sqlite_master WHERE name IN ('event_places','tile_marks','utterance_audience','v_station_obs','v_station_current','ix_batches_member_status','ix_places_cell','ix_places_tile','ix_marks_what','ix_audience_member') ORDER BY name").Select(r => r[0]).ToList();
        long cols = N(db, "SELECT (SELECT COUNT(*) FROM pragma_table_info('utterances') WHERE name IN ('x','y','notice_kind')) + (SELECT COUNT(*) FROM pragma_table_info('goal_runs') WHERE name = 'nearby_known')");
        C(N(db, "SELECT schema_version FROM database_meta") == AIMemDb.SchemaVersion && AIMemDb.SchemaVersion == 6 && objs.Count == 10 && cols == 4,
            $"MDB-S4-4 a new database: schema {AIMemDb.SchemaVersion} (B11: 5) with event_places, tile_marks, utterance_audience, the station views, their indexes and write_batches(member_id, status) [{string.Join(",", objs)}], utterances x / y / notice_kind, goal_runs.nearby_known ({cols}/4)");
        C(S(db, "EXPLAIN QUERY PLAN SELECT COUNT(*) FROM write_batches WHERE member_id = 'claude' AND status = 'rejected'") != null
          && Rows(db, "EXPLAIN QUERY PLAN SELECT COUNT(*) FROM write_batches WHERE member_id = 'claude' AND status = 'rejected'").Any(r => r.Any(x => (x ?? "").Contains("ix_batches_member_status"))),
            "MDB-S4-4 the reader's rejected count uses ix_batches_member_status");
    }

    private static List<string> Derived(string db, long eventId)
    {
        var l = new List<string>();
        foreach (var r in Rows(db, "SELECT x, y, tile_how, cx, cy, cell_how, committed_sequence FROM event_places WHERE event_id = ?", eventId)) l.Add("place " + string.Join(",", r.Select(x => x ?? "∅")));
        foreach (var r in Rows(db, "SELECT ee.ord, ee.role, en.kind, en.scope, en.source_id FROM event_entities ee JOIN entities en ON en.entity_id = ee.entity_id WHERE ee.event_id = ? AND ee.role IN ('about','plan_step','zone') ORDER BY ee.ord", eventId))
            l.Add(string.Join(" ", r));
        return l;
    }
    private static long Ev(string db, long sourceId) => N(db, "SELECT event_id FROM events WHERE source = 'exp' AND source_event_id = ?", sourceId);

    // MDB-S4-5: the writer writes them beside the event: place, about, plan steps, zone — exp events only
    private static void Written()
    {
        string db = NewDb(); var w = W(db, sync: true); var f = new AIMemFeed(w, "claude");
        f.Chest("k1", "Chest", 1100, 5, 5, "contents", "opened", true, 900, 10, 9, new[] { new KeyValuePair<string, int>("CopperBar", 2) }, new[] { 101 });   // CopperBar is ObjectID 101 from here
        f.ExpEvent(1, "s", 1000, 10, "chat", null, new[] { "area:Slime", "player:Luminous", "cell:0,-1" }, "game",
            "{\"from\":\"Luminous\",\"role\":\"host\",\"text\":\"구리\",\"about\":[\"o:101\",\"n:CopperBar\",\"area:슬라임 지대\",\"p:Luminous\",\"n:구리 주괴\",\"o:999\",\"p:Gemini\"]}");
        f.ExpEvent(2, "s", 1001, 11, "plan_result", null, null, "game", "{\"result\":\"ok\",\"goal\":\"gather Wood 4 → craft WoodMiningPick 1 → goto tile:1,2\"}");
        f.ExpEvent(3, "s", 1002, 12, "avoid_set", null, new[] { "area:Slime" }, "game", "{\"at\":\"tile:3,4\",\"r\":5,\"tile\":[3,4]}");
        f.ExpEvent(4, "s", 1003, 13, "down", null, new[] { "enemy:SlimeBlob" }, "game", "{\"cause\":\"SlimeBlob (12.5,-3.5)\"}");
        f.ExpEvent(5, "s", 1004, 14, "goal_end", "s.9", null, "game", "{\"c1\":{\"tlv\":-1,\"hp\":0,\"cell\":\"9,9\"},\"c0\":{\"cell\":\"3,4\"},\"tile\":[50,70]}");
        f.ExpEvent(6, "s", 1005, 15, "tick", null, null, "game", "{}");
        w.Stop(2000);
        long seq1 = N(db, "SELECT committed_sequence FROM events WHERE event_id = ?", Ev(db, 1));
        C(Derived(db, Ev(db, 1)).SequenceEqual(new[] { $"place ∅,∅,∅,0,-1,ents.cell,{seq1}", "3 about object_kind game CopperBar", "4 about biome game Slime", "5 about mention world n:구리 주괴", "6 about mention world o:999", "7 about player_name world Gemini" }),
            $"MDB-S4-5 a host chat: its place (the ents' cell, its own sequence), about after its 3 entity rows — o:101 the object kind the chest told the number of, n:CopperBar the same (once), the Korean area its biome (a talk event's own biome is no key), p:Luminous not again (an ent), n:<Korean> and an unknown o:999 as mentions [{string.Join(" | ", Derived(db, Ev(db, 1)))}]");
        C(Derived(db, Ev(db, 2)).SequenceEqual(new[] { "0 plan_step goal_key game gather:Wood", "1 plan_step goal_key game craft:WoodMiningPick", "2 plan_step goal_key game goto" }),
            $"MDB-S4-5 a decision's plan steps as goal keys [{string.Join(" | ", Derived(db, Ev(db, 2)))}]");
        long seq3 = N(db, "SELECT committed_sequence FROM events WHERE event_id = ?", Ev(db, 3));
        C(Derived(db, Ev(db, 3)).SequenceEqual(new[] { $"place 3,4,d.tile,0,0,tile,{seq3}", "1 zone avoid_zone member:claude tile:3,4" }),
            $"MDB-S4-5 an avoid_set: its tile and cell, the member's zone [{string.Join(" | ", Derived(db, Ev(db, 3)))}]");
        C(Derived(db, Ev(db, 4))[0].StartsWith("place 12,-4,cause,0,-1,tile,") && Derived(db, Ev(db, 5))[0].StartsWith("place 50,70,d.tile,3,4,c.cell,") && Derived(db, Ev(db, 6)).Count == 0,
            $"MDB-S4-5 a down's cause rounded to even; a goal_end whose c1 is not valid takes c0's cell and d.tile; a tick has nothing [{string.Join(" | ", Derived(db, Ev(db, 4)).Concat(Derived(db, Ev(db, 5))))}]");
        C(N(db, "SELECT COUNT(*) FROM event_places p JOIN events e ON e.event_id = p.event_id WHERE e.source <> 'exp'") == 0 && N(db, "SELECT COUNT(*) FROM event_entities WHERE role IN ('about','plan_step','zone')") == 9,
            "MDB-S4-5 a mem event (the chest's, its payload has a tile too) gets no place: W1 is the experience events'");
    }

    // MDB-S4-6: o:<n> before any record told the number: a mention (that key); after: the object kind
    private static void NumberLater()
    {
        string db = NewDb(); var w = W(db, sync: true); var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1, 0, "chat", null, null, "game", "{\"about\":[\"o:101\"]}");
        f.Known("seen", new[] { "CopperBar" }, new[] { 101 }, 2);
        f.ExpEvent(2, "s", 3, 0, "chat", null, null, "game", "{\"about\":[\"o:101\"]}");
        w.Stop(2000);
        C(Derived(db, Ev(db, 1)).SequenceEqual(new[] { "0 about mention world o:101" }) && Derived(db, Ev(db, 2)).SequenceEqual(new[] { "0 about object_kind game CopperBar" }),
            "MDB-S4-6 o:101 before the number is known: the mention o:101; after a grant told it: the object kind CopperBar (the bridge reads both as o:101)");
    }

    // MDB-S4-6b (review S1): an object kind made by an event's item:X before the catalog was imported has no number of its
    // own (the import links it by catalog_nodes.kind_entity); o:<n> is resolved by the active catalog then — the same kind
    // as the ents' item:X (not written again as about), no mention
    private static void NumberFromCatalog()
    {
        string db = NewDb(), pkgDir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(db)), AIMemCatalogImport.Folder);
        var w = W(db, sync: true); var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1, 0, "item_first", null, new[] { "item:CopperBar" }, "game", "{\"item\":\"CopperBar\"}");   // object_kind CopperBar, no number
        var pkg = MemCatalogTests.Package(pkgDir, "kg-123-s1s1"); pkg.GameVersion = "t";
        AIMemFeed.PostCatalog(w, pkg);
        f.ExpEvent(2, "s", 2, 0, "chat", null, new[] { "item:CopperBar" }, "game", "{\"about\":[\"o:101\",\"o:100\",\"o:999\"]}");
        w.Stop(2000);
        C(S(db, "SELECT static_json FROM entities WHERE kind = 'object_kind' AND source_id = 'CopperBar'") == null && N(db, "SELECT COUNT(*) FROM catalog_nodes WHERE node_key = 'o:101' AND kind_entity IS NOT NULL") == 1,
            "MDB-S4-6b (CopperBar was made before the catalog: no number on the entity, linked by the catalog node)");
        C(Derived(db, Ev(db, 2)).SequenceEqual(new[] { "1 about object_kind game Wood", "2 about mention world o:999" }),
            $"MDB-S4-6b o:101 by the active catalog = the ents' CopperBar (not written again); o:100 the catalog's Wood; o:999 (no node) a mention [{string.Join(" | ", Derived(db, Ev(db, 2)))}]");
    }

    // MDB-S4-7 (design v2 3.1a-4 ①③): the same source event sent twice (another batch) and a LoadClose of a run the database
    // never started (IfRunOpen: skipped) — no second place / about / plan row, nothing for the skipped one, the queue goes on
    private static void OnceOnly()
    {
        string db = NewDb(); var w = W(db); var f = new AIMemFeed(w, "claude");
        string d = "{\"about\":[\"n:Wood\",\"area:Nature\"],\"goal\":\"gather Wood 2\",\"tile\":[1,2]}";
        f.ExpEvent(1, "s", 1, 0, "plan_result", null, new[] { "cell:0,0" }, "game", d);
        f.ExpEvent(1, "s", 1, 0, "plan_result", null, new[] { "cell:0,0" }, "game", d);   // the same line again (a resend)
        f.LoadClose(2, "s", 2, 0, "s0.1", new[] { "cell:5,5" }, "{\"c0\":{\"cell\":\"5,5\"},\"tile\":[80,80],\"about\":[\"n:Wood\"]}", "gather:Wood", "gather", "Wood", "", "host", "host", 1, "unknown", null, null, -1, -1, -1, "{}");
        f.ExpEvent(3, "s", 3, 0, "tick", null, null, "game", "{}");
        C(w.Flush(5000) && w.Committed == 4 && w.Rejected == 0 && w.FailedBatch == null, $"MDB-S4-7 four batches resolved in order, none failing or rejected ({w.StatusLine()})");
        C(N(db, "SELECT COUNT(*) FROM events WHERE source_event_id = 1") == 1 && N(db, "SELECT COUNT(*) FROM event_places") == 1 && N(db, "SELECT COUNT(*) FROM event_entities WHERE role IN ('about','plan_step')") == 3
          && N(db, "SELECT COUNT(*) FROM events WHERE source_event_id = 2") == 0 && N(db, "SELECT COUNT(*) FROM events WHERE source_event_id = 3") == 1,
            $"MDB-S4-7 the resent event: one row, one place, its about / plan rows once; the skipped LoadClose: no event, no place ({N(db, "SELECT COUNT(*) FROM event_places")} places)");
        w.Stop(2000);
    }

    // MDB-S4-11 (design v2 3.1a-3): a record that could only fail when applied is rejected before anything is written — at
    // the first try (no failure counted), its reason said, the batch after it committed
    private static void PreChecks()
    {
        string db = NewDb(); var w = W(db); var f = new AIMemFeed(w, "claude");
        var cases = new List<(string what, Func<AIMemBatch> make, string why)>
        {
            ("an event without a kind", () => B(new AIMemEvent { Member = "claude", Kind = null }), "without a kind"),
            ("a chest aspect outside contents / presence / absence", () => B(Ev(), new AIMemChest { Member = "claude", InstanceKey = "k", Aspect = "glimpse", EventIndex = 0 }), "chest aspect glimpse"),
            ("a chest seen without its instance key", () => B(Ev(), new AIMemChest { Member = "claude", Aspect = "presence", EventIndex = 0 }), "without its instance key"),
            ("a chest look of no member", () => B(Ev(), new AIMemChest { Member = null, InstanceKey = "k", Aspect = "presence", EventIndex = 0 }), "without member"),
            ("cells of an unknown state", () => B(Ev(), new AIMemCells { Member = "claude", State = "glanced", EventIndex = 0 }), "cells state glanced"),
            ("a grant without its target", () => B(Ev(), new AIMemGrant { Member = "claude", GrantType = "seen", EventIndex = 0 }), "without member / target"),
            ("a goal run without its run id", () => B(new AIMemGoalRun { Member = "claude", Phase = "start" }), "without member / run id"),
            ("a goal run of an unknown phase", () => B(new AIMemGoalRun { Member = "claude", RunId = "s.1", Phase = "pause" }), "goal run phase pause"),
            ("a goal run whose event index is after it", () => B(new AIMemGoalRun { Member = "claude", RunId = "s.1", Phase = "start", EventIndex = 1 }, Ev()), "names no event before it"),
            ("an utterance without its id", () => B(new AIMemUtterance { Role = "host", Text = "x" }), "without its id"),
        };
        int n = 0; var bad = new List<string>();
        foreach (var (what, make, why) in cases)
        {
            int r0 = w.Rejected, f0 = w.Failures; long c0 = w.Committed;
            w.Post(make());
            f.ExpEvent(100 + n, "s", 100 + n, 0, "tick", null, null, "game", "{}");
            n++;
            bool ok = w.Flush(5000) && w.Rejected == r0 + 1 && w.Failures == f0 && (w.LastRejected ?? "").Contains(why) && w.Committed == c0 + 2 && w.FailedBatch == null;
            if (!ok) bad.Add($"{what}: {w.StatusLine()}");
        }
        C(bad.Count == 0 && N(db, "SELECT COUNT(*) FROM write_batches WHERE status = 'rejected'") == cases.Count && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'tick'") == cases.Count
          && N(db, "SELECT COUNT(*) FROM observations") == 0 && N(db, "SELECT COUNT(*) FROM goal_runs") == 0,
            $"MDB-S4-11 {cases.Count} records that could only fail when applied: each rejected at the first try (no failure, no row), its reason said, the batch after it committed{(bad.Count > 0 ? " BAD " + string.Join(" | ", bad) : "")}");
        w.Stop(2000);
    }
    private static AIMemEvent Ev() => new AIMemEvent { Member = "claude", Source = "mem", Kind = "test", PayloadJson = "{}" };
    private static AIMemBatch B(params AIMemRec[] rs) { var b = new AIMemBatch("claude", "test"); foreach (var r in rs) b.Add(r); return b; }

    // ------------------------------------------------------------------ the migration

    // a schema-4 database made as schema 3 again: the schema-4 objects gone, the derived roles deleted (the entities stay)
    internal static void AsSchema3(string db)
    {
        using (var c = AISqlite.Open(db, false))
        {
            c.Exec(@"DROP VIEW v_station_current; DROP VIEW v_station_obs; DROP TABLE event_places; DROP TABLE tile_marks; DROP TABLE utterance_audience; DROP INDEX ix_batches_member_status;
ALTER TABLE utterances DROP COLUMN file_line; ALTER TABLE utterances DROP COLUMN line_json; ALTER TABLE utterances DROP COLUMN x; ALTER TABLE utterances DROP COLUMN y; ALTER TABLE utterances DROP COLUMN notice_kind; ALTER TABLE goal_runs DROP COLUMN nearby_known;
DELETE FROM event_entities WHERE role IN ('about','plan_step','zone'); UPDATE database_meta SET schema_version = 3; PRAGMA wal_checkpoint(TRUNCATE);");
        }
    }

    private static string AllDerived(string db)
    {
        var sb = new StringBuilder();
        foreach (var r in Rows(db, "SELECT event_id, x, y, tile_how, cx, cy, cell_how, committed_sequence, (SELECT committed_sequence FROM events e WHERE e.event_id = p.event_id) FROM event_places p ORDER BY event_id")) sb.Append(string.Join(",", r.Select(x => x ?? "∅"))).Append('\n');
        foreach (var r in Rows(db, "SELECT ee.event_id, ee.ord, ee.role, en.kind, en.scope, en.source_id FROM event_entities ee JOIN entities en ON en.entity_id = ee.entity_id WHERE ee.role IN ('about','plan_step','zone') ORDER BY ee.event_id, ee.ord")) sb.Append(string.Join(",", r)).Append('\n');
        return sb.ToString();
    }

    // MDB-S4-8 (design v2 2.3 이전): a schema-3 database opened by this writer is made schema 4 in one transaction, its exp
    // events filled with the same rows the live writer makes (each with its event's sequence), nothing else changed
    private static void Migration()
    {
        string db = NewDb(); var w = W(db, sync: true); var f = new AIMemFeed(w, "claude"); var g = new AIMemFeed(w, "gpt");
        f.Known("seen", new[] { "CopperBar" }, new[] { 101 }, 1);
        string table = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "memrules-table.json"));
        int id = 1;
        foreach (Dictionary<string, object> c in (List<object>)((Dictionary<string, object>)AIMemRules.Js.Parse(table))["cases"])
            (id % 2 == 0 ? g : f).ExpEvent(id++, "s", 1000 + id, id, (string)c["kind"], null, ((List<object>)c["ents"]).Cast<string>().ToList(), "game", J(c["d"]));
        f.ExpEvent(id++, "s", 2000, 99, "chat", null, null, "game", "not json {");   // kept as unparsed: no rows (live or filled)
        w.Stop(2000);
        string live = AllDerived(db), gen = S(db, "SELECT generation_id FROM database_meta");
        long events = N(db, "SELECT COUNT(*) FROM events"), committed = N(db, "SELECT committed_sequence FROM database_meta"), ents = N(db, "SELECT COUNT(*) FROM event_entities");
        AsSchema3(db);
        C(N(db, "SELECT schema_version FROM database_meta") == 3 && S(db, "SELECT name FROM sqlite_master WHERE name = 'event_places'") == null && N(db, "SELECT COUNT(*) FROM event_entities WHERE role = 'about'") == 0,
            "MDB-S4-8 (the same database as schema 3: no event_places, no about rows)");
        var w2 = W(db, sync: true, expect: gen);
        new AIMemFeed(w2, "claude").ExpEvent(500, "s2", 3000, 100, "tick", null, null, "game", "{}");
        var notes = new List<string>(); w2.OnNote = notes.Add;
        C(w2.Committed == committed + 1 && w2.Refused == null && N(db, "SELECT schema_version FROM database_meta") == AIMemDb.SchemaVersion && S(db, "SELECT generation_id FROM database_meta") == gen,
            $"MDB-S4-8 the writer opens it: migrated to {AIMemDb.SchemaVersion} (4, then B11's 5), the same generation, the next batch committed after the old ones ({w2.StatusLine()})");
        string filled = AllDerived(db);
        C(filled == live && live.Split('\n').Length > 40, $"MDB-S4-8 the fill made the same places and about / plan / zone rows as the live writer, each with its event's committed_sequence ({live.Split('\n').Length - 1} rows){(filled == live ? "" : "\n--- live\n" + live + "--- filled\n" + filled)}");
        C(N(db, "SELECT COUNT(*) FROM events") == events + 1 && N(db, "SELECT COUNT(*) FROM event_entities") == ents + 0 && N(db, "SELECT COUNT(*) FROM event_places WHERE committed_sequence <> (SELECT committed_sequence FROM events e WHERE e.event_id = event_places.event_id)") == 0,
            "MDB-S4-8 no event added or lost by the migration; every filled row carries its event's sequence");
        w2.Stop(2000);
    }

    // MDB-S4-9 (design v2 3.1b '이전·채움 실패'): a migration that fails — its fill, or its DDL — is rolled back and the database
    // refused for this play (the writer off at once, not retried as a failed open); the file is still schema 3
    private static void MigrationFails()
    {
        string db = NewDb(); var w = W(db, sync: true);
        new AIMemFeed(w, "claude").ExpEvent(1, "s", 1, 0, "chat", null, null, "game", "{\"about\":[\"n:Wood\"]}");
        w.Stop(2000); AsSchema3(db);
        AIMemRules.FillFault = c => throw new InvalidOperationException("test: the fill fails");
        try
        {
            var w2 = W(db);
            new AIMemFeed(w2, "claude").ExpEvent(2, "s", 2, 0, "tick", null, null, "game", "{}");
            bool off = Until(() => w2.Off);
            C(off && (w2.Refused ?? "").Contains($"migration from schema 3 to {AIMemDb.SchemaVersion} failed") && (w2.Refused ?? "").Contains("test: the fill fails") && w2.Failures == 0 && w2.Dropped == 1,
                $"MDB-S4-9 the fill throws: refused at once (no retry: failures {w2.Failures}), the batch dropped ({w2.Refused})");
            C(N(db, "SELECT schema_version FROM database_meta") == 3 && S(db, "SELECT name FROM sqlite_master WHERE name = 'event_places'") == null && N(db, "SELECT COUNT(*) FROM events") == 1,
                "MDB-S4-9 … rolled back: still schema 3, no schema-4 table, the old rows as they were");
            w2.Stop(1000);
        }
        finally { AIMemRules.FillFault = null; }
        using (var c = AISqlite.Open(db, false)) c.Exec("CREATE TABLE event_places(x INTEGER); PRAGMA wal_checkpoint(TRUNCATE);");
        var w3 = W(db);
        new AIMemFeed(w3, "claude").ExpEvent(3, "s", 3, 0, "tick", null, null, "game", "{}");
        C(Until(() => w3.Off) && (w3.Refused ?? "").Contains("already exists") && w3.Failures == 0 && N(db, "SELECT schema_version FROM database_meta") == 3,
            $"MDB-S4-9 the DDL fails (a table of that name there): refused the same way, schema 3 kept ({w3.Refused})");
        w3.Stop(1000);
    }

    // MDB-S4-10: a database held by another connection's write lock at the migration: busy, tried again (not refused),
    // migrated once the lock is gone
    private static void MigrationBusy()
    {
        string db = NewDb(); var w = W(db, sync: true);
        new AIMemFeed(w, "claude").ExpEvent(1, "s", 1, 0, "plan_result", null, null, "game", "{\"goal\":\"gather Wood 1\"}");
        w.Stop(2000); AsSchema3(db);
        var w2 = W(db);
        using (var locker = AISqlite.Open(db, false, busyMs: 0))
        {
            locker.Exec("PRAGMA journal_mode=WAL"); locker.Exec("BEGIN IMMEDIATE");
            new AIMemFeed(w2, "claude").ExpEvent(2, "s", 2, 0, "tick", null, null, "game", "{}");
            C(Until(() => w2.FailedAttempts >= 3) && !w2.Off && w2.Refused == null && N(db, "SELECT schema_version FROM database_meta") == 3,
                $"MDB-S4-10 the migration meets a held write lock: busy, tried again, not refused ({w2.StatusLine()})");
            locker.Exec("ROLLBACK");
        }
        C(w2.Flush(5000) && w2.Committed == 2 && N(db, "SELECT schema_version FROM database_meta") == AIMemDb.SchemaVersion && N(db, "SELECT COUNT(*) FROM event_entities WHERE role = 'plan_step'") == 1,
            "MDB-S4-10 lock gone: migrated (the old plan_result filled), the waiting batch committed");
        w2.Stop(2000);
    }

    // ------------------------------------------------------------------ the 3 -> 4 migration of a real database (core-tests --memdb-migrate)

    // Tools/ai-bridge/test/memrules-migrate.mjs: a COPY of a real schema-3 database opened by this writer's AIMemDb (migrated
    // and filled), then closed; prints one line. Never given the original.
    public static int Migrate(string db, string world)
    {
        long before = -1;
        using (var c = AISqlite.Open(db, false)) before = c.ScalarLong("SELECT schema_version FROM database_meta", -1);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        using (var m = AIMemDb.Open(db, world))
            Console.WriteLine($"MIGRATED schema {before} -> {m.Connection.ScalarLong("SELECT schema_version FROM database_meta", -1)} in {sw.ElapsedMilliseconds} ms, committed {m.Committed}, generation {m.GenerationId}");
        return 0;
    }
}
