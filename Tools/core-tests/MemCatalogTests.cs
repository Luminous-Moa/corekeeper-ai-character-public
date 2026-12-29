// 기억 통합 SQLite 단계 C (2026-11-15; design work/2026-11/2026-11-15-기억통합설계/design.md 5.1, 8, 9.1, 11.2; report
// impl-c.md): the game-knowledge catalog through the single writer (AIMemCatalogImport), schema 2 and the migration of
// an A·B database, the kind links, tile / drop grants, the chest views reading chests only. Real winsqlite3; every
// database under %TEMP%\memdb-tests-* (MemDbTests.TempRoot). Run inside the MDB group.
// Also the mode for the node test of the member-scoped catalog query (Tools/ai-bridge/test/memdb-catalog.test.mjs):
//   --memdb-catalog <db> <phase> [<package folder>]   phases: first (claude's grants and chests, then the catalog held
//   inside its transaction until <db>.release exists — <db>.holding says it is held), r3 (a restart: another chest
//   instance seen at a known chest's tile), second (another catalog version, held the same way)
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

public static class MemCatalogTests
{
    private const string World = MemDbTests.World;
    private static void C(bool ok, string what) => Program.Check(ok, what);
    private static AISqlite Ro(string path) => AISqlite.Open(path, create: false, readOnly: true);
    private static long N(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.ScalarLong(sql, -1, a); }
    private static string S(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.Scalar(sql, a); }
    private static AIMemWriter W(string path, bool sync = false) => new AIMemWriter(path, World, sync) { RetryDelaysMs = new[] { 20 }, BusyMs = 50 };
    private static string NewDb() => AIMemDb.PathFor(Path.Combine(MemDbTests.TempRoot(), "AIPlayers"), World);
    private static KeyValuePair<string, int> It(string k, int n) => new KeyValuePair<string, int>(k, n);

    // ------------------------------------------------------------------ a small package (the format memcatalog.mjs writes)

    public const string NodesA = "{\"o:100\":{\"id\":100,\"name\":\"Wood\",\"ko\":\"나무\"},\"o:101\":{\"id\":101,\"name\":\"CopperBar\",\"ko\":\"구리 주괴\"},"
        + "\"o:200\":{\"id\":200,\"name\":\"CopperSword\",\"ko\":\"구리 검\",\"role\":[\"weapon\"]},\"o:900\":{\"id\":900,\"name\":\"WorkBench\",\"ko\":\"작업대\",\"type\":\"PlaceablePrefab\",\"role\":[\"placeable\",\"station\"]},"
        + "\"o:1300\":{\"id\":1300,\"name\":\"Slime\",\"ko\":\"슬라임\",\"type\":\"Creature\",\"hp\":180},\"t:5:1\":{\"name\":\"5:1\"},\"o:105\":{\"id\":105,\"name\":\"TinOre\"},\"r:rule1\":{\"text\":\"규칙\",\"pub\":\"규칙\"}}";
    public const string EdgesA = "[[\"ingredient\",\"o:101\",\"o:200\",{\"n\":2}],[\"ingredient\",\"o:100\",\"o:200\",{\"n\":1}],[\"crafted_at\",\"o:200\",\"o:900\",{\"n\":1}],[\"tile_is\",\"t:5:1\",\"o:105\"],[\"rule_about\",\"r:rule1\",\"o:200\"],[\"loot_item\",\"l:9\",\"o:101\",{\"w\":1}]]";

    // writes <dir>/<id>.json and current.txt; returns the record AIMemSql would post
    public static AIMemCatalogImport Package(string dir, string id, string nodes = NodesA, string edges = EdgesA, int? nodeCount = null, int? edgeCount = null, string format = AIMemCatalogImport.Format, string idInside = null)
    {
        Directory.CreateDirectory(dir);
        int nn, ne;
        using (var c = AISqlite.Open(":memory:", create: true))
        {
            nn = (int)c.ScalarLong("SELECT COUNT(*) FROM json_each(?)", -1, nodes);
            ne = (int)c.ScalarLong("SELECT json_array_length(?)", -1, edges);
        }
        string text = "{\"format\":\"" + format + "\",\"catalog_id\":\"" + (idInside ?? id) + "\",\"data_hash\":\"h-" + id + "\",\"game\":{\"steamBuildId\":123,\"appVersion\":\"t\"},"
            + "\"counts\":{\"nodes\":" + (nodeCount ?? nn) + ",\"edges\":" + (edgeCount ?? ne) + "},\"sources\":{\"test\":true},\"unresolved\":[],\"nodes\":" + nodes + ",\"edges\":" + edges + "}";
        var bytes = Encoding.UTF8.GetBytes(text);
        File.WriteAllBytes(Path.Combine(dir, id + ".json"), bytes);
        string sha = AIMemDb.Sha256Hex(bytes);
        File.WriteAllText(Path.Combine(dir, "current.txt"), id + " " + sha + "\n");
        return AIMemCatalogImport.FromFolder(dir, out _);
    }

    // ------------------------------------------------------------------ the node test's writer

    public static int Mode(string db, string phase, string pkgDir)
    {
        var w = new AIMemWriter(db, World);
        bool hold = phase == "first" || phase == "second";
        if (hold)
            w.BeforeCommit = b =>
            {
                if (b.Kind != "catalog") return;
                File.WriteAllText(db + ".holding", "");
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (!File.Exists(db + ".release") && sw.ElapsedMilliseconds < 60000) Thread.Sleep(10);
                File.Delete(db + ".holding");
            };
        var cl = new AIMemFeed(w, "claude"); var gp = new AIMemFeed(w, "gpt");
        long t = phase == "first" ? 1763400000 : phase == "r3" ? 1763500000 : 1763600000;
        if (phase == "first")
        {
            cl.Begin("observe");
            cl.Known("seen", new[] { "WorkBench", "Chest" }, new[] { 900, 1100 }, t);
            cl.Known("held", new[] { "Wood" }, new[] { 100 }, t);
            cl.Known("tile", new[] { "5:1" }, null, t, "tile_kind");
            cl.Chest("p1:1:1", "Chest", 1100, 10, 20, "contents", "opened", true, t, 18, 16, new[] { It("CopperBar", 1), It("Wood", 3) }, new[] { 101, 100 });
            cl.Chest("p1:2:1", "Chest", 1100, 30, 20, "contents", "opened", true, t, 18, 17, new[] { It("CopperBar", 1) }, new[] { 101 });
            cl.End();
            gp.Chest("g1:1:1", "Chest", 1100, 50, 50, "contents", "opened", true, t, 18, 17, new[] { It("CopperBar", 50) }, new[] { 101 });   // gpt's: never claude's
            gp.Known("seen", new[] { "Slime" }, new[] { 1300 }, t);   // gpt has seen and fought the monster (claude knows only its name)
            gp.Known("fought", new[] { "Slime" }, new[] { 1300 }, t);
        }
        else if (phase == "real")
        {
            // the real offline flow (impl-c.md 7): the knowledge graph's own ObjectIDs (CopperAnvil 4011, Wood 1610, CopperBar 1001, Slime 1630)
            cl.Begin("observe");
            cl.Known("seen", new[] { "CopperAnvil" }, new[] { 4011 }, t);
            cl.Known("held", new[] { "Wood" }, new[] { 1610 }, t);
            cl.Chest("r1:1:1", "Chest", 0, 10, 20, "contents", "opened", true, t, 18, 16, new[] { It("CopperBar", 3), It("Wood", 9) }, new[] { 1001, 1610 });
            cl.Chest("r1:2:1", "Chest", 0, 30, 20, "contents", "opened", true, t, 18, 17, new[] { It("CopperBar", 2) }, new[] { 1001 });
            cl.End();
            gp.Known("seen", new[] { "SlimeBlob" }, new[] { 3000 }, t);   // the orange slime (a Creature with facts.behaviour.maxHealth 105)
            gp.Known("fought", new[] { "SlimeBlob" }, new[] { 3000 }, t);
            var pkg = AIMemCatalogImport.FromFolder(pkgDir, out string why);
            if (pkg == null) { Console.WriteLine("no package: " + why); return 2; }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            AIMemFeed.PostCatalog(w, pkg);
            bool done = w.Flush(120000);
            Console.WriteLine($"REAL import of {pkg.CatalogId}: {sw.ElapsedMilliseconds} ms (flushed={done})");
        }
        else if (phase == "r3")
            cl.Chest("p2:9:1", "Chest", 1100, 30, 20, "presence", "in_view", true, t);   // a rejoin: another instance at (30,20), not opened
        if (hold)
        {
            var pkg = AIMemCatalogImport.FromFolder(pkgDir, out string why);
            if (pkg == null) { Console.WriteLine("no package: " + why); return 2; }
            AIMemFeed.PostCatalog(w, pkg);
        }
        bool ok = w.Flush(70000);
        w.Pump(m => Console.WriteLine("  note: " + m), a => Console.WriteLine("  " + a));
        Console.WriteLine($"CATALOG MODE {phase}: flushed={ok} {w.StatusLine()} generation={w.Generation}");
        w.Stop(3000);
        return ok && w.FailedBatch == null && w.Rejected == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------ the checks

    public static void Run()
    {
        Import(); Atomic(); Rejects(); Migration(); KindConflict(); TileDropGrants(); OtherKindOnChestTile(); Wiring();
    }

    // C1: imported through the writer as one batch; the object kinds are the common object_kind entities
    private static void Import()
    {
        string db = NewDb(), pkgDir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(db)), AIMemCatalogImport.Folder);
        var w = W(db); var f = new AIMemFeed(w, "claude");
        f.Chest("k1", "Chest", 1100, 1, 2, "contents", "opened", true, 100, 10, 9, new[] { It("CopperBar", 12) }, new[] { 101 });
        w.Flush(5000);
        long bar = N(db, "SELECT entity_id FROM entities WHERE kind = 'object_kind' AND source_id = 'CopperBar'");
        C(N(db, "SELECT COUNT(*) FROM catalog_versions") == 0 && S(db, "SELECT active_catalog FROM database_meta") == null, "MDB-C1 before an import: no catalog, none active (not ready)");
        var pkg = Package(pkgDir, "kg-123-aaaa");
        C(pkg != null && pkg.CatalogId == "kg-123-aaaa" && pkg.Sha256.Length == 64 && pkg.PackagePath.EndsWith("kg-123-aaaa.json"), "MDB-C1 current.txt names the package and its SHA-256 (only that small file is read on the posting side)");
        long n = AIMemFeed.PostCatalog(w, pkg);
        C(n > 0 && w.Flush(5000) && w.Rejected == 0 && w.FailedBatch == null, "MDB-C1 the catalog batch is accepted and committed by the one writer");
        C(N(db, "SELECT complete FROM catalog_versions WHERE catalog_id = 'kg-123-aaaa'") == 1 && N(db, "SELECT nodes FROM catalog_versions") == 8 && N(db, "SELECT relations FROM catalog_versions") == 6
          && S(db, "SELECT game_build FROM catalog_versions") == "123" && S(db, "SELECT json_extract(sources_json, '$.test') FROM catalog_versions") == "1" && N(db, "SELECT dangling FROM catalog_versions") == 1,
            "MDB-C1 the version: complete, 8 nodes, 6 relations as the package has them, its build and sources kept, the 1 edge to a node the package lacks counted (dangling)");
        C(N(db, "SELECT COUNT(*) FROM catalog_relations WHERE rel = 'ingredient' AND to_key = 'o:200'") == 2 && N(db, "SELECT json_extract(attrs_json, '$.n') FROM catalog_relations WHERE from_key = 'o:101' AND to_key = 'o:200'") == 2
          && S(db, "SELECT json_extract(node_json, '$.hp') FROM catalog_nodes WHERE node_key = 'o:1300'") == "180",
            "MDB-C1 a recipe's two materials stay two ingredient edges into one result (amounts kept); a node's whole data is kept (HP: what a member may read is the reader's rule)");
        C(N(db, "SELECT kind_entity FROM catalog_nodes WHERE node_key = 'o:101'") == bar && N(db, "SELECT COUNT(*) FROM entities WHERE kind = 'object_kind' AND source_id = 'CopperBar'") == 1,
            "MDB-C1 CopperBar of the catalog is linked to the object_kind entity the chest observation made before (one entity, the common id)");
        C(N(db, "SELECT object_kinds FROM catalog_versions") == 6 && N(db, "SELECT kinds_linked FROM catalog_versions") == 6 && N(db, "SELECT COUNT(*) FROM catalog_nodes WHERE node_type = 'o' AND kind_entity IS NULL") == 0
          && N(db, "SELECT COUNT(*) FROM catalog_nodes WHERE node_type <> 'o' AND kind_entity IS NOT NULL") == 0,
            "MDB-C1 every object kind of the catalog has its object_kind entity (made for the kinds not seen yet); tiles and rules are not object kinds");
        C(S(db, "SELECT active_catalog FROM database_meta") == "kg-123-aaaa" && N(db, "SELECT COUNT(*) FROM catalog_activations") == 1 && S(db, "SELECT previous FROM catalog_activations") == null
          && N(db, "SELECT committed_sequence FROM catalog_activations") == N(db, "SELECT imported_sequence FROM catalog_versions"),
            "MDB-C1 made active in the same commit (catalog_activations: from that sequence; no previous)");
        C(S(db, "SELECT kind FROM write_batches WHERE committed_sequence = (SELECT imported_sequence FROM catalog_versions)") == "catalog" && N(db, "SELECT COUNT(*) FROM write_batches WHERE committed_sequence = (SELECT imported_sequence FROM catalog_versions) AND member_id IS NULL") == 1
          && S(db, "SELECT e.scope || ':' || e.kind FROM catalog_versions v JOIN events e ON e.event_id = v.import_event") == "shared:catalog_imported",
            "MDB-C1 a shared batch (no member) of kind catalog; the import has its shared event (evidence of the version)");
        f.Chest("k1", "Chest", 1100, 1, 2, "contents", "opened", true, 200, 10, 9, new[] { It("CopperSword", 1) }, new[] { 200 });
        w.Flush(5000);
        C(N(db, "SELECT i.kind_entity FROM observation_items i JOIN observations o ON o.observation_id = i.observation_id WHERE o.observed_utc = 200") == N(db, "SELECT kind_entity FROM catalog_nodes WHERE node_key = 'o:200'"),
            "MDB-C1 a kind first seen after the import is the catalog's entity (no second one)");
        // the same package again (each play posts it): nothing new; another version, then the first again: activations
        long before = N(db, "SELECT committed_sequence FROM database_meta");
        AIMemFeed.PostCatalog(w, AIMemCatalogImport.FromFolder(pkgDir, out _)); w.Flush(5000);
        C(N(db, "SELECT COUNT(*) FROM catalog_nodes") == 8 && N(db, "SELECT COUNT(*) FROM catalog_activations") == 1 && N(db, "SELECT committed_sequence FROM database_meta") == before + 1 && w.Rejected == 0,
            "MDB-C1 the same version posted again (every play does): one batch number, no rows, no activation");
        var b = Package(pkgDir, "kg-123-bbbb", edges: EdgesA.Replace("{\"n\":2}", "{\"n\":3}"));
        AIMemFeed.PostCatalog(w, b); w.Flush(5000);
        C(S(db, "SELECT active_catalog FROM database_meta") == "kg-123-bbbb" && N(db, "SELECT COUNT(*) FROM catalog_versions") == 2 && N(db, "SELECT json_extract(attrs_json, '$.n') FROM catalog_relations WHERE catalog_id = 'kg-123-aaaa' AND from_key = 'o:101' AND to_key = 'o:200'") == 2
          && N(db, "SELECT kind_entity FROM catalog_nodes WHERE catalog_id = 'kg-123-bbbb' AND node_key = 'o:101'") == bar,
            "MDB-C1 a second version: active now, the first kept unchanged (2 bars there, 3 here), both linked to the same kind entity");
        AIMemFeed.PostCatalog(w, new AIMemCatalogImport { CatalogId = pkg.CatalogId, PackagePath = pkg.PackagePath, Sha256 = pkg.Sha256 }); w.Flush(5000);
        C(S(db, "SELECT active_catalog FROM database_meta") == "kg-123-aaaa" && S(db, "SELECT previous FROM catalog_activations ORDER BY committed_sequence DESC LIMIT 1") == "kg-123-bbbb" && N(db, "SELECT COUNT(*) FROM catalog_activations") == 3,
            "MDB-C1 the first version posted again is made active again without a new import (activation history: a -> b -> a)");
        w.Stop(2000);
    }

    // C2 (design 8.3, 11.2, 13): during the import a reader sees no part of it; a failed import leaves nothing and is retried
    private static void Atomic()
    {
        string db = NewDb(), pkgDir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(db)), AIMemCatalogImport.Folder);
        var w = W(db);
        new AIMemFeed(w, "claude").ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");
        w.Flush(5000);
        string seenActive = "?"; long seenVersions = -1, seenNodes = -1; int fails = 0;
        w.BeforeCommit = bt =>
        {
            if (bt.Kind != "catalog") return;
            using (var ro = Ro(db)) { seenActive = ro.Scalar("SELECT active_catalog FROM database_meta"); seenVersions = ro.ScalarLong("SELECT COUNT(*) FROM catalog_versions", -1); seenNodes = ro.ScalarLong("SELECT COUNT(*) FROM catalog_nodes", -1); }
            if (fails++ == 0) throw new IOException("test: the import fails once just before its COMMIT");
        };
        AIMemFeed.PostCatalog(w, Package(pkgDir, "kg-123-cccc"));
        new AIMemFeed(w, "claude").ExpEvent(2, "s", 2, 0, "tick", null, null, "game", "{}");
        C(w.Flush(5000) && fails == 2, "MDB-C2 the import failed once (rolled back, R1: the batch after it waited) and committed on the retry");
        C(seenActive == null && seenVersions == 0 && seenNodes == 0, "MDB-C2 a reader inside the import's transaction sees no version, no node, nothing active (not ready, not a part)");
        C(N(db, "SELECT COUNT(*) FROM catalog_versions") == 1 && N(db, "SELECT COUNT(*) FROM catalog_nodes") == 8 && N(db, "SELECT COUNT(*) FROM catalog_relations") == 6 && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'catalog_imported'") == 1,
            "MDB-C2 after the retry: one version, its nodes and relations once, one import event (the failed attempt left nothing)");
        C(N(db, "SELECT committed_sequence FROM events WHERE source_event_id = 2") == N(db, "SELECT imported_sequence FROM catalog_versions") + 1, "MDB-C2 the batch after it is committed after it (order kept)");
        w.Stop(2000);
    }

    // C3: a package that can never be imported is rejected (no rows) and does not block the database
    private static void Rejects()
    {
        string db = NewDb(), root = Path.GetDirectoryName(Path.GetDirectoryName(db));
        var w = W(db); var f = new AIMemFeed(w, "claude");
        var good = Package(Path.Combine(root, "p0"), "kg-123-dddd");
        var cases = new List<(string what, AIMemCatalogImport rec)>
        {
            ("a missing package file", new AIMemCatalogImport { CatalogId = "kg-x", PackagePath = Path.Combine(root, "none", "kg-x.json"), Sha256 = new string('0', 64) }),
            ("bytes other than current.txt names", new AIMemCatalogImport { CatalogId = good.CatalogId, PackagePath = good.PackagePath, Sha256 = new string('a', 64) }),
            ("a file under another id", Package(Path.Combine(root, "p1"), "kg-123-eeee", idInside: "kg-123-other")),
            ("counts that do not add up", Package(Path.Combine(root, "p2"), "kg-123-ffff", nodeCount: 99)),
            ("a malformed edge", Package(Path.Combine(root, "p3"), "kg-123-gggg", edges: "[[\"ingredient\",\"o:101\"]]")),
            ("another format", Package(Path.Combine(root, "p4"), "kg-123-hhhh", format: "graph/9")),
        };
        foreach (var (what, rec) in cases)
        {
            int rej = w.Rejected;
            AIMemFeed.PostCatalog(w, rec);
            f.ExpEvent(0, null, 1, 0, "tick", null, null, "game", "{}");
            C(w.Flush(5000) && w.Rejected == rej + 1 && w.FailedBatch == null && N(db, "SELECT COUNT(*) FROM catalog_versions") == 0 && N(db, "SELECT COUNT(*) FROM catalog_nodes") == 0
              && S(db, "SELECT status FROM write_batches WHERE kind = 'catalog' ORDER BY committed_sequence DESC LIMIT 1") == "rejected",
                $"MDB-C3 {what}: rejected with its reason (no rows, nothing active), the batch after it committed");
        }
        AIMemFeed.PostCatalog(w, good); w.Flush(5000);
        File.AppendAllText(good.PackagePath, " ");
        var changed = AIMemCatalogImport.FromFolder(Path.Combine(root, "p0"), out _);
        changed.Sha256 = AIMemDb.Sha256Hex(File.ReadAllBytes(good.PackagePath));
        int r0 = w.Rejected;
        AIMemFeed.PostCatalog(w, changed); w.Flush(5000);
        C(w.Rejected == r0 + 1 && N(db, "SELECT COUNT(*) FROM catalog_versions") == 1 && S(db, "SELECT file_sha256 FROM catalog_versions") == good.Sha256,
            "MDB-C3 the same catalog id from other bytes: rejected (an imported version is never changed)");
        var two = new AIMemBatch(null, "catalog"); two.Add(good); two.Add(Package(Path.Combine(root, "p5"), "kg-123-iiii"));
        int r1 = w.Rejected; w.Post(two); w.Flush(5000);
        C(w.Rejected == r1 + 1 && N(db, "SELECT COUNT(*) FROM catalog_versions") == 1, "MDB-C3 two activations in one batch: rejected");
        w.Stop(2000);
    }

    // C4: an A·B database (schema 1) opens as schema 2 with its rows as they were; same generation
    private static void Migration()
    {
        string db = NewDb();
        var w = W(db); var f = new AIMemFeed(w, "claude");
        f.Chest("k1", "Chest", 1100, 1, 2, "contents", "opened", true, 100, 10, 9, new[] { It("CopperBar", 12) }, new[] { 101 });
        f.Known("seen", new[] { "WorkBench" }, new[] { 900 }, 100);
        w.Flush(5000); string gen = w.Generation; w.Stop(2000);
        MemRulesTests.AsSchema3(db);   // B2: the schema-4 objects first (a schema-1 database never had them)
        // made into what stage A·B left: its views, no catalog tables, schema_version 1
        string s1 = AIMemDb.Schema1, views1 = s1.Substring(s1.IndexOf("CREATE VIEW v_chest_current", StringComparison.Ordinal));
        using (var c = AISqlite.Open(db, false))
        {
            c.Exec("DROP VIEW v_stock_current; DROP VIEW v_chest_alternatives; DROP VIEW v_chest_current; DROP VIEW v_chest_obs; DROP TABLE catalog_activations; DROP TABLE catalog_relations; DROP TABLE catalog_nodes; DROP TABLE catalog_versions;");
            c.Exec(views1);
            c.Run("UPDATE database_meta SET schema_version = 1");
            c.Exec("PRAGMA wal_checkpoint(TRUNCATE)");
        }
        C(N(db, "SELECT schema_version FROM database_meta") == 1 && S(db, "SELECT name FROM sqlite_master WHERE name = 'catalog_versions'") == null && S(db, "SELECT name FROM sqlite_master WHERE name = 'v_chest_obs'") == null,
            "MDB-C4 (an A·B database: schema 1, no catalog tables)");
        long ev = N(db, "SELECT COUNT(*) FROM events"), obs = N(db, "SELECT COUNT(*) FROM observations"), gr = N(db, "SELECT COUNT(*) FROM knowledge_grants");
        var w2 = new AIMemWriter(db, World, expectGeneration: gen) { RetryDelaysMs = new[] { 20 } };
        new AIMemFeed(w2, "claude").ExpEvent(5, "s", 5, 0, "tick", null, null, "game", "{}");
        C(w2.Flush(5000) && w2.Refused == null, "MDB-C4 the new writer opens it (not refused) and writes");
        C(N(db, "SELECT schema_version FROM database_meta") == AIMemDb.SchemaVersion && N(db, "SELECT COUNT(*) FROM pragma_table_info('catalog_activations') WHERE name = 'game_version'") == 1 && S(db, "SELECT name FROM sqlite_master WHERE name = 'catalog_versions'") != null && S(db, "SELECT name FROM sqlite_master WHERE name = 'v_chest_obs'") != null
          && S(db, "SELECT generation_id FROM database_meta") == gen && S(db, "SELECT active_catalog FROM database_meta") == null,
            $"MDB-C4 migrated 1 -> 2 -> 3 -> 4: the catalog tables (with game_version) and the chest-only views; same generation; no catalog active (not ready until one is imported) [schema {N(db, "SELECT schema_version FROM database_meta")}, active {S(db, "SELECT active_catalog FROM database_meta") ?? "none"}]");
        C(N(db, "SELECT COUNT(*) FROM events") == ev + 1 && N(db, "SELECT COUNT(*) FROM observations") == obs && N(db, "SELECT COUNT(*) FROM knowledge_grants") == gr && N(db, "SELECT amount FROM v_stock_current WHERE kind_name = 'CopperBar'") == 12,
            "MDB-C4 the A·B rows are as they were (events + the new one, observations, grants; the stock view still 12)");
        w2.Stop(2000);
    }

    // C5 (design 3.1, 5.1): the same name with another ObjectID number is not linked (said), the rest is
    private static void KindConflict()
    {
        string db = NewDb(), pkgDir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(db)), AIMemCatalogImport.Folder);
        var w = W(db); var f = new AIMemFeed(w, "claude");
        f.Known("held", new[] { "CopperBar" }, new[] { 999 }, 100);   // the game said CopperBar is 999 (another build)
        w.Flush(5000);
        AIMemFeed.PostCatalog(w, Package(pkgDir, "kg-123-jjjj")); w.Flush(5000);
        C(N(db, "SELECT COUNT(*) FROM catalog_nodes WHERE node_key = 'o:101' AND kind_entity IS NULL") == 1 && N(db, "SELECT kinds_linked FROM catalog_versions") == 5
          && S(db, "SELECT json_extract(kind_conflicts_json, '$[0].kind') FROM catalog_versions") == "CopperBar" && N(db, "SELECT json_extract(kind_conflicts_json, '$[0].recorded_object_id') FROM catalog_versions") == 999,
            "MDB-C5 CopperBar recorded as 999, the catalog says 101: not linked (a grant of it does not open the catalog's CopperBar), named in kind_conflicts_json; the other kinds linked");
        C(N(db, "SELECT COUNT(*) FROM entities WHERE kind = 'object_kind' AND source_id = 'CopperBar'") == 1 && S(db, "SELECT active_catalog FROM database_meta") == "kg-123-jjjj",
            "MDB-C5 no second CopperBar entity made; the version is still imported and active (the conflict is per kind)");
        w.Stop(2000);
    }

    // C6: tile and drop grants (AIKnowledge tiles / drops: the graph's tile_is and drop rules)
    private static void TileDropGrants()
    {
        string db = NewDb();
        var w = W(db); var f = new AIMemFeed(w, "claude");
        f.Begin("observe");
        f.Known("tile", new[] { "5:1", "7:3" }, null, 100, "tile_kind");
        f.Known("drop", new[] { "1300:101", "-1:100" }, null, 100, "drop_pair");
        f.End();
        w.Flush(5000);
        C(N(db, "SELECT COUNT(*) FROM knowledge_grants g JOIN entities e ON e.entity_id = g.target_entity WHERE g.grant_type = 'tile' AND e.kind = 'tile_kind' AND e.scope = 'game'") == 2
          && N(db, "SELECT COUNT(*) FROM knowledge_grants g JOIN entities e ON e.entity_id = g.target_entity WHERE g.grant_type = 'drop' AND e.kind = 'drop_pair' AND e.source_id IN ('1300:101', '-1:100')") == 2
          && N(db, "SELECT COUNT(DISTINCT evidence_event) FROM knowledge_grants") == 2,
            "MDB-C6 tile kinds and drop pairs are grants of their own entity kinds, each with its evidence event (one per type in the tick's batch)");
        w.Stop(2000);
    }

    // HEAD decision 2026-11-15: an observation of another kind of object on a chest's tile changes none of the chest views
    // and is never the chest's "same occupancy" alternative (occupancy_key is the physical tile for every kind)
    private static void OtherKindOnChestTile()
    {
        string db = NewDb();
        var w = W(db); var f = new AIMemFeed(w, "claude");
        f.Chest("k1", "Chest", 1100, 3, 4, "contents", "opened", true, 100, 10, 9, new[] { It("CopperBar", 12) }, new[] { 101 });
        w.Flush(5000); w.Stop(2000);
        string Snap() { using (var c = Ro(db)) return string.Join("|", c.Rows("SELECT occupancy_key, entity_id, contents_oid FROM v_chest_current ORDER BY occupancy_key").ConvertAll(r => string.Join(",", r)))
            + "/" + string.Join("|", c.Rows("SELECT * FROM v_chest_alternatives").ConvertAll(r => string.Join(",", r))) + "/" + string.Join("|", c.Rows("SELECT kind_name, amount, places FROM v_stock_current").ConvertAll(r => string.Join(",", r)))
            + "/" + c.ScalarLong("SELECT COUNT(*) FROM v_chest_current WHERE contents_oid IS NULL", -1); }
        string before = Snap();
        // what a later station producer would write (no producer here): a station instance seen and read on the same tile
        using (var c = AISqlite.Open(db, false))
        {
            c.Exec("BEGIN");
            c.Run("INSERT INTO events(scope, member_id, source, kind, src, committed_sequence, payload_schema, payload_json) VALUES('member', 'claude', 'mem', 'station_seen', 'test', 99, 'test/1', '{}')");
            long ev = c.LastInsertRowId;
            c.Run("INSERT INTO entities(kind, scope, catalog_id, source_id, name, created_sequence) VALUES('station', 'world', '', 'st1', 'WorkBench', 99)");
            long st = c.LastInsertRowId;
            c.Run("INSERT INTO observations(member_id, entity_id, aspect, evidence_event, observed_utc, complete, coord_sys, x, y, occupancy_key, identity, committed_sequence) VALUES('claude', ?, 'presence', ?, 150, 1, 'world', 3, 4, 'tile:3,4', 'first', 99)", st, ev);
            c.Run("INSERT INTO observations(member_id, entity_id, aspect, evidence_event, observed_utc, complete, coord_sys, x, y, occupancy_key, identity, committed_sequence) VALUES('claude', ?, 'contents', ?, 151, 1, 'world', 3, 4, 'tile:3,4', 'first', 99)", st, ev);
            c.Exec("COMMIT"); c.Exec("PRAGMA wal_checkpoint(TRUNCATE)");
        }
        C(Snap() == before && before.Contains("CopperBar,12,1"), $"MDB-C7 a station seen and read on the chest's tile: currentChests, alternatives, stock and unknown contents are as before ({before})");
        var w2 = W(db); var f2 = new AIMemFeed(w2, "claude");
        f2.Chest("k2", "Chest", 1100, 3, 4, "presence", "in_view", true, 200);   // a new chest instance at that tile
        w2.Flush(5000);
        C(S(db, "SELECT identity FROM observations WHERE observed_utc = 200") == "unconfirmed"
          && N(db, "SELECT COUNT(*) FROM entity_links l JOIN entities e ON e.entity_id = l.to_entity WHERE l.relation = 'same_occupancy_unconfirmed' AND e.kind = 'chest' AND e.source_id = 'k1'") == 1
          && N(db, "SELECT COUNT(*) FROM entity_links l JOIN entities e ON e.entity_id = l.to_entity WHERE l.relation = 'same_occupancy_unconfirmed' AND e.kind <> 'chest'") == 0
          && N(db, "SELECT COUNT(*) FROM v_chest_alternatives a JOIN entities e ON e.entity_id = a.alt_entity WHERE e.kind <> 'chest'") == 0,
            "MDB-C7 a new chest instance there is the old CHEST's unconfirmed alternative (R3), never the station's");
        w2.Stop(2000);
    }

    // the game side: the new hooks behind the switch, the catalog posted only where the writer is made
    private static void Wiring()
    {
        string scripts = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts"));
        string sql = File.ReadAllText(Path.Combine(scripts, "AIMemSql.cs")), kn = File.ReadAllText(Path.Combine(scripts, "AIKnowledge.cs"));
        int make = sql.IndexOf("_writer = new AIMemWriter(", StringComparison.Ordinal), post = sql.IndexOf("PostCatalog();", StringComparison.Ordinal);
        C(make > 0 && post > make && post - make < 800 && sql.Split(new[] { "PostCatalog();" }, StringSplitOptions.None).Length == 2 && sql.IndexOf("if (!on || string.IsNullOrEmpty(world)", StringComparison.Ordinal) < make,
            "MDB-C8 AIMemSql posts the catalog once, right where the writer is made (after the switch check): switch off = no catalog read");
        C(kn.Contains("bool memSql = AIMemSql.On;") && kn.Contains("if (memSql) AIMemSql.Tile(wk);") && kn.Contains("if (memSql) AIMemSql.Tile(ok);") && kn.Contains("if (memSql) AIMemSql.Drop(src, item);") && kn.Contains("if (memSql) AIMemSql.Known(o, bag, unix);")
          && !kn.Contains("if (AIMemSql.On) AIMemSql.Known"),
            "MDB-C8 AIKnowledge: tiles, drops and kinds go to the database only behind the switch (one guard read per note)");
    }
}
