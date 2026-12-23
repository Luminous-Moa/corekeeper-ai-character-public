// 기억 통합 SQLite 단계 A·B (2026-11-15; design work/2026-11/2026-11-15-기억통합설계/design.md, report impl-ab.md):
// the real winsqlite3 P/Invoke path — Core/AISqlite.cs, AIMemDb.cs, AIMemWriter.cs, AIMemFeed.cs — and ExpRecorder's
// MemSink. Every database is made under %TEMP%\memdb-tests-*; nothing reads or writes the game's AIPlayers.
// Also two modes for the bridge reader's node test (Tools/ai-bridge/test/memdb.test.mjs):
//   --memdb-e2e <root> <phase 1|2|orders|recovered-acts>  an ExpRecorder with the feed attached
//   --memdb-stream <db> <world> <n> <ms>   n batches, one every ms, then stop (the node reader polls meanwhile)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

public static class MemDbTests
{
    public const string World = "w-test-0001";
    private static readonly List<string> _made = new List<string>();

    public static string TempRoot()
    {
        string d = Path.Combine(Path.GetTempPath(), "memdb-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        _made.Add(d);
        Directory.CreateDirectory(d);
        return d;
    }

    // ------------------------------------------------------------------ e2e mode (one real flow, the producer's values)

    public static int E2E(string root, string phase)
    {
        string charDir = Path.Combine(root, "AIPlayers", World, "claude");
        string dbPath = AIMemDb.PathFor(Path.Combine(root, "AIPlayers"), World);
        var w = new AIMemWriter(dbPath, World);
        var feed = new AIMemFeed(w, "claude");
        var rec = new ExpRecorder(charDir, World, "claude");
        long clock = phase == "1" ? 1763200000 : 1763290000;
        rec.Clock = () => clock++;
        rec.Load();
        rec.MemSink = feed;   // after Load, as AIExperience attaches it
        feed.Session(rec.Sess, rec.Clock(), rec.Play);
        rec.ReplayLoadClose(); rec.ReplayLoadStart();   // as AIExperience.Rec does next (B1: Load's session_start, d {"play"} only)
        bool reopen = phase == "orders" || phase == "recovered-acts";
        if (reopen)
        {
            if (phase == "orders") OrderRuns(rec);
            else ActLogTests.SaveDamagedCounts(rec);
            var reopened = new ExpRecorder(charDir, World, "claude") { Clock = () => clock++ };
            reopened.Load();
            reopened.MemSink = feed;
            feed.Session(reopened.Sess, reopened.Clock(), reopened.Play);
            reopened.ReplayLoadClose(); reopened.ReplayLoadStart();
        }
        else if (phase == "1")
        {
            var tok = new object();
            rec.GoalStart(tok, null, "gather:CopperOre", "gather", "CopperOre", 12, "host", new ExpCond { cell = "1,2", area = "Dirt" });
            rec.Event("chat", null, new[] { "player:호스트" }, "host", "{\"text\":\"구리 12개 모아줘\"}");
            feed.Begin("observe");
            feed.Cells("seen", new[] { 0, 0, 1, 0, 1, 1 }, clock);
            feed.Cells("visited", new[] { 0, 0 }, clock, 4);
            feed.Chest("p1:7:1", "Chest", 1100, 10, 20, "contents", "opened", true, clock, 18, 16, new[] { new KeyValuePair<string, int>("CopperBar", 12), new KeyValuePair<string, int>("Wood", 5) }, new[] { 100, 101 });
            feed.Known("seen", new[] { "CopperOre", "Chest" }, new[] { 33, 1100 }, clock);
            feed.Known("held", new[] { "WoodMiningPick" }, new[] { 20 }, clock);
            feed.End();
            rec.GoalEnd(tok, "구리 광석 12개를 모았다", "completed", "", 12, new ExpCond { cell = "1,2", area = "Dirt" });
        }
        else
        {
            // restart: a new epoch, same database; the same chest tile seen again as a new instance (sameness not confirmed)
            feed.Chest("p2:3:1", "Chest", 1100, 10, 20, "contents", "opened", true, clock, 18, 17, new[] { new KeyValuePair<string, int>("CopperBar", 12) }, new[] { 100 });
            rec.Event("chat", null, new[] { "player:호스트" }, "host", "{\"text\":\"다시 왔어\"}");
        }
        bool ok = w.Flush(10000);
        w.Pump(m => Console.WriteLine("  note: " + m), a => Console.WriteLine("  " + a));
        Console.WriteLine($"E2E phase {phase}: flushed={ok} {w.StatusLine()} generation={w.Generation}");
        w.Stop(3000);
        w.Pump(m => Console.WriteLine("  note: " + m));
        return ok && (!reopen || w.ContiguousOk == w.Accepted && !w.Off) ? 0 : 1;
    }

    // Synthetic gameplay inputs, production order changes, step text, recorder, reload and writer.
    private static void OrderRuns(ExpRecorder rec)
    {
        var orders = new AIHostOrders();
        var request = new HostOrder { Id = 7, Text = "@Claude 밭에서 원기베리 15칸을 거두고 보관해 줘.", State = "받음" };
        var host = new[] { "player:Luminous" };
        var cond = new ExpCond { area = "Slime", cell = "0,-1" };
        var farm = new PlanStep("farm", null, 15, "farm", mode: "harvest");
        var store = new PlanStep("store", "HeartBerry", 0, "base");
        const string src3 = "llm:claude#3", src5 = "llm:claude#5";
        int[] Ids(string source) => orders.Carried(source).ConvertAll(o => o.Id).ToArray();
        void Changed(HostOrder o, string was, string why, string wasSource) =>
            rec.Event("order", rec.Open?.run, host, "llm", AIJoinEnd.OrderD(o.Text, was, o.State, why, o.State == "따름" ? 3 : 5,
                o.State == "따름" ? "host_said" : "periodic", "Luminous", "", AIJoinEnd.OrderIdExtra(o.Id), ""));
        void Plan(int report, string trigger, PlanStep step) =>
            rec.Event("plan_result", rec.Open.run, null, "llm", "{\"result\":\"accepted\",\"report\":" + report
                + ",\"trigger\":" + ExpJson.S(trigger) + ",\"decision\":\"set\",\"goal\":" + ExpJson.S(step.Text) + ",\"why\":\"\",\"say\":\"\",\"reason\":\"\",\"secs\":1}");

        rec.Play = 1;
        rec.Event("chat", null, host, "host", "{\"role\":\"host\",\"from\":\"Luminous\",\"text\":" + ExpJson.S(request.Text) + ",\"to\":[\"Claude\"],\"all\":false}");
        orders.Add(request, Changed);
        orders.ApplyAnswer("follow", null, "host_said", 7, false, OrderNoteValue.Of(""), "", Changed, null);
        request.Source = src3;
        var a = new object();
        rec.GoalStart(a, null, "farm", "farm", "", farm.Count, src3, cond, 0, mode: farm.Mode, where: farm.Where);
        int[] atSet = Ids(src3);
        Plan(3, "host_said", farm);
        foreach (var (x, y) in new[] { (14,-5), (14,-4), (15,-4), (15,-5), (15,-6), (15,-7), (16,-6), (16,-5), (16,-4), (17,-4), (17,-5), (17,-6) })
            rec.ActOk("farm.harvest", "", "farm", x, y, "Dirt");

        rec.Play = 10;
        var carry = orders.ApplyAnswer("follow", null, "periodic", 7, false, OrderNoteValue.Of(""), "", Changed, null);
        var before = Ids(src3);
        foreach (var o in carry) o.Source = src5;
        var replacement = new ExpEndExtra { tile = new[] { -1, -3 } };
        replacement.SelectOrders(true, atSet, null, before, Ids(src3));
        var b = new object();
        rec.GoalStart(b, a, "store:HeartBerry", "store", store.Item, store.Count, src5, cond, 0, prevEnd: replacement);
        Plan(5, "periodic", store);
        var atStore = Ids(src5);
        rec.Play = 12;
        var stop = Ids(src5);
        orders.CloseAll("멈춤", "/ai stop", "/ai stop", Changed);
        var stopped = new ExpEndExtra { by = EndBy.Host };
        stopped.SelectOrders(true, atStore, stop, null, Ids(src5));
        rec.GoalEnd(b, "/ai stop", "cancelled", "", -1, cond, extra: stopped);

        var c = new object(); var d = new object();
        rec.GoalStart(c, null, "gather:Wood", "gather", "Wood", 4, "llm:claude#6", cond, 3);
        rec.GoalStart(d, c, "gather:Wood", "gather", "Wood", 5, "llm:claude#7", cond, 4);
        var none = new ExpEndExtra { got = 1 };
        none.SelectOrders(true, Ids("llm:claude#7"), null, null, Ids("llm:claude#7"));
        rec.GoalEnd(d, "남은 나무 없음", "blocked", "no_source", none.got, cond, extra: none);
        var unstarted = new object();
        rec.GoalStart(unstarted, null, "craft:CopperBar", "craft", "CopperBar", 1, "llm:claude#8", cond, -1);
        rec.GoalEnd(unstarted, "재료 부족", "blocked", "cannot_craft", -1, cond, extra: new ExpEndExtra());
        rec.GoalStart(new object(), null, "gather:CopperOre", "gather", "CopperOre", 3, "llm:claude#9", cond, 0);
    }

    // ------------------------------------------------------------------ stream mode (the node WAL test)

    public static int Stream(string dbPath, string world, int n, int ms)
    {
        var w = new AIMemWriter(dbPath, world);
        var feed = new AIMemFeed(w, "claude");
        long t = 1763300000;
        for (int i = 0; i < n; i++)
        {
            feed.Begin("stream");
            feed.ExpEvent(0, null, t, i, "tick", null, new[] { "item:CopperOre" }, "game", "{\"i\":" + i + ",\"text\":\"기억 " + i + "\"}");
            feed.Cells("seen", new[] { i, 0 }, t);
            feed.End();
            t++;
            Thread.Sleep(ms);
        }
        bool ok = w.Flush(10000);
        Console.WriteLine($"STREAM DONE {w.StatusLine()} generation={w.Generation}");
        w.Stop(3000);
        return ok ? 0 : 1;
    }

    // ------------------------------------------------------------------ helpers

    private static void C(bool ok, string what) => Program.Check(ok, what);

    // a reader's own connection, read only (the bridge's side)
    private static AISqlite Ro(string path) => AISqlite.Open(path, create: false, readOnly: true);
    private static long N(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.ScalarLong(sql, -1, a); }
    private static string S(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.Scalar(sql, a); }

    private static AIMemWriter W(string path, bool sync = false, string expect = null)
        => new AIMemWriter(path, World, sync, expect) { RetryDelaysMs = new[] { 20 }, BusyMs = 50 };

    private static string NewDb(out string root) { root = TempRoot(); return AIMemDb.PathFor(Path.Combine(root, "AIPlayers"), World); }

    private static KeyValuePair<string, int> It(string k, int n) => new KeyValuePair<string, int>(k, n);

    private static bool Until(Func<bool> f, int ms = 5000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms) { if (f()) return true; Thread.Sleep(5); }
        return f();
    }

    private static string FileHash(string p)
    {
        var b = File.ReadAllBytes(p); ulong h = 14695981039346656037UL;
        foreach (var x in b) { h ^= x; h *= 1099511628211UL; }
        return h.ToString("x16") + ":" + b.Length;
    }

    private static long Stock(string db, string member, string kind) => N(db, "SELECT COALESCE((SELECT amount FROM v_stock_current WHERE member_id = ? AND kind_name = ?), 0)", member, kind);

    // ------------------------------------------------------------------ the checks

    public static void Run()
    {
        try
        {
            C(AISqliteNative.Version().StartsWith("3."), $"MDB0 winsqlite3 loads by P/Invoke ({AISqliteNative.Version()}, {IntPtr.Size * 8}-bit, threadsafe {AISqliteNative.sqlite3_threadsafe()})");
            TeammateScene.SightTests.Run();
            Create(); Reopen(); JournalSizeLimit(); Refusals(); R1Boundary(); R1RealLock(); AckLost(); RestartAfterFailure();
            FilesUnchanged(); GoalAtomic(); OrderPersistence(); Chests(); R3(); Ids(); CellsGrants(); Exposure(); FreshStart(); Unparsed(); SwitchWiring();
            MemCatalogTests.Run();   // 단계 C: the catalog, schema 2, the chest-only views
            MemDbReviewTests.Run();   // the review of 2026-11-15: open failures, rejected counting, the load's end of a known run, receipts
            MemSessionTests.Run();   // 기억 SQLite B1: Load's session_start replayed after the attach (d {"play"} only), rejoins, the leave's session_end and the stop (U2)
            MemLifeTests.Run();   // 기억 SQLite B0b: the writer's end (the exit handler once, the stop / closed lines said directly, a fault closes too)
            MemRulesTests.Run();   // 기억 SQLite B2: schema 4, the event rules shared with the bridge (place, about, plan steps, zone), the 3 -> 4 migration
            MemFailTests.Run();   // 기억 SQLite B2: the failure classes (data / unknown rejected, environment given up, busy for ever) and the queue cap
            MemProducerTests.Run();   // 기억 SQLite B3·B4: the producers' records — the people near at an end, exit results, placings, ore / water / plot marks, stations
            MemTalkTests.Run();   // 기억 SQLite B5: the world's talk — one utterance per chat file line, its audience (attached, running members), the file's bytes the same
            MemB11Tests.Run();   // 기억 SQLite B11: the snapshot finds / no-damage / cells / exit records, exit takes
            MemTalkIncTests.Run();   // chatinc: the talk part read on from each member's cursor, in chunks = the whole read of before (MDB-T1..T7)
            MemKnownTickTests.Run();   // B13 live fix G2: the tick's kinds by the live hook path (KnownTick) = known.json's seen / held (a held kind is seen too)
            MemSnapshotTests.Run();   // 기억 SQLite B6: the attach snapshot — everything on the first attach, the differences after, additions only, its cost
        }
        finally
        {
            // the folders of TempRoot: kept with KEEP or MEMDB_KEEP set (each named on stderr), else removed
            bool keep = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KEEP")) || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MEMDB_KEEP"));
            foreach (var d in _made)
            {
                if (!Directory.Exists(d)) continue;
                if (keep) { Console.Error.WriteLine("[temp kept] " + d); continue; }
                try { Directory.Delete(d, true); } catch (Exception e) { Console.Error.WriteLine($"[temp not removed] {d}: {e.Message}"); }
            }
        }
    }

    // A1: a new file is a finished database (meta, WAL, foreign keys), made under a temporary name and moved in
    private static void Create()
    {
        string db = NewDb(out string root);
        var w = W(db);
        var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s1", 100, 0, "tick", null, null, "game", "{}");
        C(w.Flush(5000), "MDB-A1 the first batch is committed (the file is made on the writer thread)");
        C(File.Exists(db) && Directory.GetFiles(Path.GetDirectoryName(db), "*.creating-*").Length == 0, "MDB-A1 memory.sqlite is in place under AIPlayers/<world-id>/ and no temporary file is left");
        C(S(db, "SELECT world_id FROM database_meta") == World && N(db, "SELECT schema_version FROM database_meta") == AIMemDb.SchemaVersion && S(db, "SELECT generation_id FROM database_meta")?.Length == 32 && N(db, "SELECT ready FROM database_meta") == 1,
            $"MDB-A1 database_meta: world id, a 32-hex generation id, schema {AIMemDb.SchemaVersion}, ready");
        C(N(db, "SELECT committed_sequence FROM database_meta") == 1 && N(db, "SELECT COUNT(*) FROM write_batches") == 1, "MDB-A1 committed_sequence 1 = the one write_batches row");
        C(S(db, "PRAGMA journal_mode") == "wal", "MDB-A1 WAL mode");
        C(w.Generation == S(db, "SELECT generation_id FROM database_meta") && w.Committed == 1 && w.Accepted == 1 && w.ContiguousOk == 1, "MDB-A1 the writer's generation and numbers match the database");
        w.Stop(2000);
        C(!File.Exists(db + "-wal") || new FileInfo(db + "-wal").Length == 0, "MDB-A1 Stop checkpoints (TRUNCATE) and closes: no WAL left behind");
    }

    // A2: reopen = same generation, committed goes on (never reused), a new epoch numbers from 1 again
    private static void Reopen()
    {
        string db = NewDb(out _);
        var w1 = W(db); var f1 = new AIMemFeed(w1, "claude");
        for (int i = 1; i <= 3; i++) f1.ExpEvent(i, "s1", 100 + i, 0, "tick", null, null, "game", "{}");
        w1.Flush(5000); string gen = w1.Generation, ep1 = w1.Epoch; w1.Stop(2000);
        var w2 = W(db, expect: gen); var f2 = new AIMemFeed(w2, "claude");
        f2.ExpEvent(1, "s2", 200, 0, "tick", null, null, "game", "{}");
        f2.ExpEvent(2, "s2", 201, 0, "tick", null, null, "game", "{}");
        C(w2.Flush(5000), "MDB-A2 the reopened database takes new batches");
        C(w2.Generation == gen && w2.Epoch != ep1, "MDB-A2 same generation after the reopen, a new producer epoch");
        var rows = new List<string[]>(); using (var c = Ro(db)) rows = c.Rows("SELECT producer_epoch, source_seq, committed_sequence FROM write_batches ORDER BY committed_sequence");
        C(rows.Count == 5 && rows[3][1] == "1" && rows[4][1] == "2" && rows[3][2] == "4" && rows[4][2] == "5" && rows[3][0] == w2.Epoch && rows[0][0] == ep1,
            "MDB-A2 the new epoch's numbers start at 1 again while the committed sequence goes on 4, 5 (no number reused)");
        w2.Stop(2000);
    }

    // Journal size limit: default Open sets 50 MiB; under a smaller limit, writes during a held read transaction
    // exceed the limit without failing or losing data, and subsequent writes shrink the WAL via autocheckpoint.
    private static void JournalSizeLimit()
    {
        string db1 = NewDb(out _);
        using (var d = AIMemDb.Open(db1, World))
        {
            long lim = d.Connection.ScalarLong("PRAGMA journal_size_limit", -1);
            C(AIMemDb.DefaultJournalSizeLimit == 52428800L && lim == AIMemDb.DefaultJournalSizeLimit,
                $"MDB-WAL1 default AIMemDb.Open sets PRAGMA journal_size_limit={AIMemDb.DefaultJournalSizeLimit} (got {lim})");
        }

        const long smallLimit = 256L * 1024;
        string db2 = NewDb(out _);
        string walPath = db2 + "-wal";
        string payload = "{\"p\":\"" + new string('a', 32 * 1024) + "\"}";
        int seq = 0;
        bool WriteOne(AIMemDb target)
        {
            seq++;
            var b = new AIMemBatch("claude", "exp") { Epoch = "wal-test", SourceSeq = seq };
            b.Add(new AIMemEvent { Member = "claude", Session = "s1", SourceEventId = seq, Kind = "tick", OccurredUtc = 1000 + seq, KnownUtc = 1000 + seq, PayloadJson = payload });
            var res = target.Apply(b, 1000 + seq);
            return res.Rejected == null && !res.Duplicate && !res.Conflict && res.Committed == seq;
        }

        using (var d = AIMemDb.Open(db2, World, journalSizeLimit: smallLimit))
        {
            long lim = d.Connection.ScalarLong("PRAGMA journal_size_limit", -1);
            C(lim == smallLimit, $"MDB-WAL2 custom journal_size_limit={smallLimit} applied (got {lim})");

            bool allOk = WriteOne(d);
            long walPeak = 0;
            using (var reader = Ro(db2))
            {
                reader.Exec("BEGIN");
                long seenBefore = reader.ScalarLong("SELECT COUNT(*) FROM events", -1);
                for (int i = 0; i < 30; i++) allOk &= WriteOne(d);
                walPeak = File.Exists(walPath) ? new FileInfo(walPath).Length : 0;
                C(allOk && seenBefore == 1 && walPeak > smallLimit,
                    $"MDB-WAL2 writes succeed past journal_size_limit while reader holds snapshot (committed {d.Committed}, walPeak {walPeak} > {smallLimit})");
                reader.Exec("COMMIT");
            }

            long walAfter = walPeak;
            for (int i = 0; i < 200; i++)
            {
                allOk &= WriteOne(d);
                walAfter = File.Exists(walPath) ? new FileInfo(walPath).Length : 0;
                if (walAfter <= smallLimit) break;
            }
            long totalEvents = d.Connection.ScalarLong("SELECT COUNT(*) FROM events", -1);
            C(allOk && totalEvents == seq && d.Committed == seq && walAfter <= smallLimit && walAfter < walPeak,
                $"MDB-WAL2 after reader release, automatic checkpoint shrinks WAL without data loss (events {totalEvents}/{seq}, wal {walPeak} -> {walAfter} <= {smallLimit})");
        }
    }

    // A3: a file that is not this world's finished database is refused and never overwritten
    private static void Refusals()
    {
        string db = NewDb(out _);
        Directory.CreateDirectory(Path.GetDirectoryName(db));
        File.WriteAllText(db, "this is not a database: an old test file");
        string h0 = FileHash(db);
        var w = W(db); var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");
        Until(() => w.Refused != null);
        C(w.Refused != null && FileHash(db) == h0, $"MDB-A3 a file that is not a database is refused and left byte for byte ({w.Refused})");
        C(new AIMemFeed(w, "claude").Writer.Post(new AIMemBatch("claude", "x")) == 0 && w.Dropped >= 2, "MDB-A3 a refused writer drops what it is given (counted), it never writes");

        string db2 = NewDb(out _);
        var a = W(db2); new AIMemFeed(a, "claude").ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}"); a.Flush(5000); string gen = a.Generation; a.Stop(2000);
        string h1 = FileHash(db2);
        var other = new AIMemWriter(db2, "another-world") { RetryDelaysMs = new[] { 20 } };
        other.Post(new AIMemBatch("claude", "x")); Until(() => other.Refused != null);
        C(other.Refused != null && other.Refused.Contains("another-world") && FileHash(db2) == h1, "MDB-A3 another world's id: refused, file unchanged");
        var wrongGen = W(db2, expect: "0123456789abcdef0123456789abcdef");
        wrongGen.Post(new AIMemBatch("claude", "x")); Until(() => wrongGen.Refused != null);
        C(wrongGen.Refused != null && wrongGen.Refused.Contains("generation") && FileHash(db2) == h1, "MDB-A3 a generation other than the one this writer saw: refused (a restarted memory is not written by an old producer)");
        using (var c = AISqlite.Open(db2, false)) { c.Exec("PRAGMA journal_mode=WAL"); c.Run("UPDATE database_meta SET schema_version = 99"); c.Exec("PRAGMA wal_checkpoint(TRUNCATE)"); }
        string h2 = FileHash(db2);
        var newer = W(db2); newer.Post(new AIMemBatch("claude", "x")); Until(() => newer.Refused != null);
        C(newer.Refused != null && newer.Refused.Contains("newer") && FileHash(db2) == h2, "MDB-A3 a newer schema: refused, file unchanged");
        using (var c = AISqlite.Open(db2, false)) { c.Run("UPDATE database_meta SET schema_version = 1, ready = 0"); c.Exec("PRAGMA wal_checkpoint(TRUNCATE)"); }
        var unready = W(db2); unready.Post(new AIMemBatch("claude", "x")); Until(() => unready.Refused != null);
        C(unready.Refused != null && unready.Refused.Contains("ready"), "MDB-A3 an unfinished database (ready=0): refused");
        C(gen.Length == 32, "MDB-A3 (the refusals never made a second database: generation of the first stays)");
        string db3 = NewDb(out _);
        Directory.CreateDirectory(Path.GetDirectoryName(db3));
        using (var c = AISqlite.Open(db3, true)) { c.Exec("CREATE TABLE notes(t TEXT); INSERT INTO notes VALUES('someone else''s sqlite file')"); }
        string h3 = FileHash(db3);
        var foreign = W(db3); foreign.Post(new AIMemBatch("claude", "x")); Until(() => foreign.Refused != null);
        string jm; using (var c = Ro(db3)) jm = c.Scalar("PRAGMA journal_mode");
        C(foreign.Refused != null && foreign.Refused.Contains("database_meta") && FileHash(db3) == h3 && jm == "delete" && !File.Exists(db3 + "-wal"),
            "MDB-A3 a SQLite file that is not a memory database: refused before anything is set (not switched to WAL, bytes unchanged)");
    }

    // A4 (design 9.3, 13: source 41 fails, 42 accepted, DB at 40, 41 retried, then 41, 42 in order)
    private static void R1Boundary()
    {
        string db = NewDb(out _);
        var w = W(db); var f = new AIMemFeed(w, "claude");
        bool release = false; int fails = 0;
        w.BeforeCommit = b => { if (b.SourceSeq == 41 && !Volatile.Read(ref release)) { Interlocked.Increment(ref fails); throw new IOException("test: disk error on batch 41"); } };
        var acks = new List<AIMemAck>();
        f.Chest("k1", "Chest", 1, 5, 5, "contents", "opened", true, 1000, 10, 9, new[] { It("CopperBar", 12) });   // #1
        for (int i = 2; i <= 40; i++) f.ExpEvent(i, "s1", 1000 + i, i, "tick", null, null, "game", "{\"i\":" + i + "}");
        C(w.Flush(10000) && w.Committed == 40, "MDB-A4 40 batches committed");
        f.Chest("k1", "Chest", 1, 5, 5, "contents", "opened", true, 1041, 10, 10, new List<KeyValuePair<string, int>>());   // #41: the chest emptied
        f.Begin("goal"); f.ExpEvent(42, "s1", 1042, 42, "goal_start", "s1.42", new[] { "item:CopperBar" }, "host", "{\"key\":\"gather:CopperBar\"}");
        f.GoalRun("start", "s1.42", "gather:CopperBar", "gather", "CopperBar", "", "host", "host", 5); f.End();   // #42
        C(Until(() => Volatile.Read(ref fails) >= 3), "MDB-A4 batch 41 fails and is tried again (3 attempts seen)");
        C(w.Accepted == 42 && w.ContiguousOk == 40 && w.Committed == 40 && w.Completed >= 41 && w.Queued == 2 && w.FailedBatch != null,
            $"MDB-A4 accepted 42, completed 41, contiguous 40, committed 40, 2 queued, the failed batch named ({w.StatusLine()})");
        C(N(db, "SELECT committed_sequence FROM database_meta") == 40 && N(db, "SELECT MAX(committed_sequence) FROM write_batches") == 40 && N(db, "SELECT MAX(committed_sequence) FROM events") == 40,
            "MDB-A4 a reader sees boundary 40: write_batches, events and the watermark all stop at 40");
        C(N(db, "SELECT COUNT(*) FROM goal_runs") == 0 && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'goal_start'") == 0, "MDB-A4 batch 42 (accepted) is not committed ahead of 41: no goal run, no goal_start");
        C(Stock(db, "claude", "CopperBar") == 12, "MDB-A4 the current projection keeps boundary 40 too (the chest still 12, not 41's 0)");
        w.Pump(null, a => acks.Add(a));
        C(acks.Count == 0 || acks.TrueForAll(a => a.SourceSeq <= 40), "MDB-A4 no ACK for 41 or 42 before their commit");
        string id41 = w.FailedBatch;
        Volatile.Write(ref release, true);
        C(w.Flush(5000) && w.Committed == 42 && w.ContiguousOk == 42 && w.FailedBatch == null, "MDB-A4 released: 41 then 42 committed, contiguous 42");
        acks.Clear(); w.Pump(null, a => acks.Add(a));
        C(acks.Count >= 2 && acks[acks.Count - 2].SourceSeq == 41 && acks[acks.Count - 2].Committed == 41 && acks[acks.Count - 1].SourceSeq == 42 && acks[acks.Count - 1].Committed == 42 && acks[acks.Count - 2].BatchId == id41,
            "MDB-A4 the ACKs come after the commits, 41 before 42, each with its batch id and committed sequence; 41 kept its id over the retries");
        C(Stock(db, "claude", "CopperBar") == 0 && N(db, "SELECT COUNT(*) FROM goal_runs WHERE start_sequence = 42") == 1, "MDB-A4 then the projection moves to 41 (empty chest) and 42 (the goal run)");
        w.Stop(2000);
    }

    // A5: a real SQLite failure — another connection holds the write lock (SQLITE_BUSY) — follows the same rule
    private static void R1RealLock()
    {
        string db = NewDb(out _);
        var w = W(db); var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}"); w.Flush(5000);
        using (var locker = AISqlite.Open(db, false, busyMs: 0))
        {
            locker.Exec("BEGIN IMMEDIATE");
            f.ExpEvent(2, "s", 2, 0, "tick", null, null, "game", "{}");
            f.ExpEvent(3, "s", 3, 0, "tick", null, null, "game", "{}");
            C(Until(() => w.FailedAttempts >= 2), $"MDB-A5 the writer gets SQLITE_BUSY from a held lock and retries ({w.FailedError})");
            C(w.Committed == 1 && N(db, "SELECT committed_sequence FROM database_meta") == 1, "MDB-A5 boundary stays 1 while 2 is blocked (3 waits)");
            locker.Exec("ROLLBACK");
        }
        C(w.Flush(5000) && w.Committed == 3 && N(db, "SELECT COUNT(*) FROM events") == 3, "MDB-A5 lock gone: 2 and 3 committed in order");
        w.Stop(2000);
    }

    // A6 (design 9.3, 13): committed, then the writer dies before the ACK; the surviving producer hands the batch again
    private static void AckLost()
    {
        string db = NewDb(out _);
        var w1 = W(db); var f1 = new AIMemFeed(w1, "claude");
        f1.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");
        w1.Flush(5000);
        var x = new AIMemBatch("claude", "exp");
        x.Add(new AIMemEvent { Member = "claude", Session = "s", SourceEventId = 2, Kind = "chat", OccurredUtc = 2, KnownUtc = 2, PayloadJson = "{\"text\":\"안녕\"}" });
        w1.AfterCommit = b => { if (b.Id == x.Id) throw new AIMemWriterKilled(); };
        var acks1 = new List<AIMemAck>();
        w1.Post(x);
        C(Until(() => w1.Dead), "MDB-A6 the writer died right after the COMMIT of the batch");
        w1.Pump(null, a => acks1.Add(a));
        C(!acks1.Exists(a => a.BatchId == x.Id) && N(db, "SELECT committed_sequence FROM write_batches WHERE batch_uuid = ?", x.Id) == 2, "MDB-A6 the batch is in the database (sequence 2) but no ACK came out");
        var w2 = W(db); var acks2 = new List<AIMemAck>(); w2.OnAck = a => acks2.Add(a);
        long seq = w2.Post(x);   // the same batch object: its id, epoch and number
        C(w2.Flush(5000), "MDB-A6 the new writer takes the resubmission");
        w2.Pump(null);
        C(seq == x.SourceSeq && acks2.Count == 1 && acks2[0].Duplicate && acks2[0].Committed == 2 && acks2[0].Epoch == w1.Epoch, "MDB-A6 the original ACK comes back (Duplicate, committed 2, the first epoch)");
        C(N(db, "SELECT COUNT(*) FROM events WHERE kind = 'chat'") == 1 && N(db, "SELECT committed_sequence FROM database_meta") == 2, "MDB-A6 nothing applied twice, the boundary did not move");
        var y = new AIMemBatch("claude", "exp", x.Id);
        y.Add(new AIMemEvent { Member = "claude", Session = "s", SourceEventId = 3, Kind = "chat", PayloadJson = "{}" });
        w2.Post(y); w2.Flush(5000); w2.Pump(null);
        C(acks2.Count == 2 && acks2[1].Conflict && !acks2[1].Duplicate && N(db, "SELECT COUNT(*) FROM events") == 2, "MDB-A6 the same id with other records: Conflict, nothing applied");
        w2.Stop(2000);
    }

    // A7: a failing head at stop is lost (the uncommitted tail); after the restart the boundary is the last success and
    // the next commit takes the next number (the failed attempts used none)
    private static void RestartAfterFailure()
    {
        string db = NewDb(out _);
        var w = W(db); var f = new AIMemFeed(w, "claude");
        for (int i = 1; i <= 40; i++) f.ExpEvent(i, "s", i, 0, "tick", null, null, "game", "{}");
        w.Flush(5000);
        w.BeforeCommit = b => throw new IOException("test: disk gone");
        f.ExpEvent(41, "s", 41, 0, "tick", null, null, "game", "{}");
        f.ExpEvent(42, "s", 42, 0, "tick", null, null, "game", "{}");
        Until(() => w.FailedAttempts >= 2);
        bool flushed = w.Stop(200);
        C(!flushed && N(db, "SELECT committed_sequence FROM database_meta") == 40, "MDB-A7 stop with 41 still failing: not flushed, the database at 40");
        var w2 = W(db); var f2 = new AIMemFeed(w2, "claude");
        f2.ExpEvent(1, "s2", 50, 0, "tick", null, null, "game", "{}");
        C(w2.Flush(5000) && w2.Committed == 41 && N(db, "SELECT COUNT(*) FROM events") == 41, "MDB-A7 restart: boundary 40 restored, the next commit is 41 (no number used by the failed attempts)");
        w2.Stop(2000);
    }

    // B1: ExpRecorder with and without the feed writes the same file bytes; without it no database exists
    private static void Script(ExpRecorder r)
    {
        var tok = new object(); var tok2 = new object();
        r.GoalStart(tok, null, "gather:CopperOre", "gather", "CopperOre", 10, "host", new ExpCond { cell = "0,0", area = "Dirt" });
        r.Event("chat", null, new List<string> { "player:호스트" }, "host", "{\"text\":\"구리\"}");
        r.Down(new List<string> { "Slime" }, "hp 0", new ExpCond { cell = "0,0" });
        r.GoalStart(tok, tok, "gather:CopperOre", "gather", "CopperOre", 12, "host", new ExpCond());   // continue
        r.GoalStart(tok2, tok, "craft:CopperBar", "craft", "CopperBar", 2, "llm:plan", new ExpCond());   // replaces
        r.GoalEnd(tok2, "취소됨", "cancelled", "", -1, new ExpCond());
    }

    private static string Files(string dir)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var p in Directory.GetFiles(dir).OrderBy(x => x, StringComparer.Ordinal)) sb.Append(Path.GetFileName(p)).Append('=').Append(FileHash(p)).Append(';');
        return sb.ToString();
    }

    private static ExpRecorder Rec(string dir)
    {
        long t = 1000; var r = new ExpRecorder(dir, World, "claude") { Clock = () => t++ };
        r.Load(); return r;
    }

    private static void FilesUnchanged()
    {
        string root = TempRoot();
        string offDir = Path.Combine(root, "off"), onDir = Path.Combine(root, "on");
        var off = Rec(offDir); Script(off);
        string db = AIMemDb.PathFor(Path.Combine(root, "AIPlayers"), World);
        var w = W(db); var on = Rec(onDir); on.MemSink = new AIMemFeed(w, "claude"); Script(on);
        w.Flush(5000);
        // the session id is random per Load: compare with it taken out
        string a = File.ReadAllText(Path.Combine(offDir, "events.jsonl")).Replace(off.Sess, "S"), b = File.ReadAllText(Path.Combine(onDir, "events.jsonl")).Replace(on.Sess, "S");
        string ga = File.ReadAllText(Path.Combine(offDir, "goals.jsonl")).Replace(off.Sess, "S"), gb = File.ReadAllText(Path.Combine(onDir, "goals.jsonl")).Replace(on.Sess, "S");
        string sa = File.ReadAllText(Path.Combine(offDir, "exp_state.json")), sb = File.ReadAllText(Path.Combine(onDir, "exp_state.json"));
        C(a == b && ga == gb && sa == sb, "MDB-B1 events.jsonl, goals.jsonl and exp_state.json are the same with and without the feed");
        C(off.MemSink == null && !Directory.Exists(Path.Combine(root, "AIPlayers", "nothing")) && Directory.GetFiles(offDir).All(p => !p.EndsWith(".sqlite")), "MDB-B1 without the feed (the default) no database file is made");
        // every line after the attach is one event row with the same id, kind, time, play and d
        var lines = File.ReadAllLines(Path.Combine(onDir, "events.jsonl")).Where(l => l.Length > 2).Select(l => ExpJson.Parse(l) as Dictionary<string, object>).ToList();
        var after = lines.Where(e => ExpJson.GetS(e, "kind") != "session_start").ToList();
        bool same = true;
        using (var c = Ro(db))
            foreach (var e in after)
            {
                var r = c.Rows("SELECT kind, occurred_utc, play, run_id, src FROM events WHERE source = 'exp' AND source_event_id = ?", ExpJson.GetL(e, "id"));
                if (r.Count != 1 || r[0][0] != ExpJson.GetS(e, "kind") || r[0][1] != ExpJson.GetL(e, "t").ToString() || r[0][4] != ExpJson.GetS(e, "src")) same = false;
            }
        C(after.Count == 7 && same && N(db, "SELECT COUNT(*) FROM events WHERE source = 'exp'") == after.Count, $"MDB-B1 each event line after the attach is one event row with its id, kind, t and src ({after.Count} lines)");
        C(N(db, "SELECT COUNT(*) FROM events WHERE kind = 'session_start'") == 0, "MDB-B1 Load itself posts nothing of its session_start (written before the attach; ReplayLoadStart gives it: MemSessionTests)");
        w.Stop(2000);
    }

    // B2: the goal end's event and its run in one commit; replaced / cancelled / unknown kept; -1 stays -1
    private static void GoalAtomic()
    {
        string root = TempRoot(); string db = AIMemDb.PathFor(Path.Combine(root, "AIPlayers"), World);
        var w = W(db); var r = Rec(Path.Combine(root, "c")); r.MemSink = new AIMemFeed(w, "claude");
        Script(r); w.Flush(5000);
        var runs = new List<string[]>();
        using (var c = Ro(db)) runs = c.Rows("SELECT g.run_id, g.outcome, g.got, g.continues, g.end_sequence, (SELECT committed_sequence FROM events WHERE event_id = g.end_event), g.start_sequence, (SELECT committed_sequence FROM events WHERE event_id = g.start_event), g.goal_key FROM goal_runs g ORDER BY g.start_sequence");
        C(runs.Count == 2, "MDB-B2 two goal runs");
        C(runs.Count == 2 && runs[0][1] == "replaced" && runs[1][1] == "cancelled", "MDB-B2 outcomes replaced and cancelled kept as they are (not a failure)");
        C(runs.Count == 2 && runs[0][4] == runs[0][5] && runs[1][4] == runs[1][5] && runs[0][6] == runs[0][7], "MDB-B2 each run's end (and start) is in the same commit as its event");
        C(runs.Count == 2 && runs[0][4] == runs[1][6], "MDB-B2 the replaced run's end and the new run's start are one batch");
        C(runs.Count == 2 && runs[0][3] == "1" && runs[1][2] == "-1", "MDB-B2 the continue counted (1); got -1 (not known) stays -1, never 0");
        C(N(db, "SELECT COUNT(*) FROM events e JOIN event_entities ee ON ee.event_id = e.event_id JOIN entities x ON x.entity_id = ee.entity_id WHERE e.kind = 'goal_end' AND ee.role = 'goal_run'") == 2, "MDB-B2 the goal_end events link their run entity");
        var g2 = new AIMemFeed(w, "claude");
        g2.Begin("goal"); g2.ExpEvent(99, r.Sess, 5000, 0, "goal_end", runs[1][0], null, "game", "{}"); g2.GoalRun("end", runs[1][0], "x", "x", "", "", "host", "host", 1, "completed"); g2.End();
        w.Flush(5000);
        C(S(db, "SELECT outcome FROM goal_runs WHERE run_id = ?", runs[1][0]) == "cancelled", "MDB-B2 an ended run is not ended again (the first end stays)");
        w.Stop(2000);
    }

    private static void OrderPersistence()
    {
        string db = NewDb(out var root), dir = Path.Combine(root, "c");
        var writer = W(db, sync: true);
        try
        {
            var rec = Rec(dir);
            rec.MemSink = new AIMemFeed(writer, "claude");
            rec.ReplayLoadStart();
            int saves = 0;
            rec.Prof = (what, ms) => { if (what == "exp.state") saves++; };
            AIMemBatch replacement = null;
            writer.BeforeCommit = batch =>
            {
                if (!batch.Records.OfType<AIMemGoalRun>().Any(g => g.Outcome == "replaced")) return;
                replacement = batch;
                throw new IOException("test: roll back the replacement");
            };
            OrderRuns(rec);
            C(replacement != null && writer.FailedBatch == replacement.Id && N(db, "SELECT COUNT(*) FROM goal_runs") == 1
                && N(db, "SELECT COUNT(*) FROM goal_runs WHERE outcome IS NOT NULL OR summary_json IS NOT NULL") == 0
                && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'goal_end'") == 0 && File.ReadAllLines(rec.GoalsPath).Length == 4,
                "MDB-Orders a failed replacement commits neither the farm end nor the store start, files continue independently");
            C(saves == 10 && !File.ReadAllText(rec.StatePath).Contains("\"orders_") && !File.ReadAllText(rec.StateBak).Contains("\"orders_")
                && !File.ReadLines(rec.EventsPath).Any(l => (l.Contains("\"kind\":\"goal_start\"") || l.Contains("\"kind\":\"goal_continue\"")) && l.Contains("\"orders_")),
                "MDB-Orders only the five starts, one continue and four ends save state. Open runs never persist order snapshots");
            writer.BeforeCommit = null;
            C(writer.Flush(5000) && writer.ContiguousOk == writer.Accepted, "MDB-Orders retry commits the whole queue in order");
            long committed = writer.Committed;
            if (replacement != null) writer.Post(replacement);
            C(writer.Duplicates == 1 && writer.Committed == committed && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'goal_end'") == 4
                && N(db, "SELECT COUNT(*) FROM events WHERE source_event_id IN (6,7) AND committed_sequence = (SELECT end_sequence FROM goal_runs WHERE goal_key = 'farm')") == 2,
                "MDB-Orders replaying a committed replacement preserves one farm end and its store start in the same commit");

            var reopened = Rec(dir);
            reopened.MemSink = rec.MemSink;
            reopened.ReplayLoadClose(); reopened.ReplayLoadClose();
            string[] summaries = File.ReadAllLines(rec.GoalsPath);
            var endEvents = File.ReadLines(rec.EventsPath).Where(l => l.Contains("\"kind\":\"goal_end\"")).ToArray();
            using (var reader = Ro(db))
            {
                var rows = reader.Rows("SELECT e.payload_json,g.summary_json FROM goal_runs g JOIN events e ON e.event_id = g.end_event ORDER BY g.start_sequence");
                C(rows.Count == 5 && summaries.SequenceEqual(rows.Select(r => r[1])) && summaries.SequenceEqual(rows.Select(r => r[0]))
                    && endEvents.Length == 5 && endEvents.Select((line, i) => line.EndsWith("\"d\":" + summaries[i] + "}", StringComparison.Ordinal)).All(ok => ok),
                    "MDB-Orders every goal_end body equals its file and DB summary including the single recovery");
            }
            C(N(db, "SELECT COUNT(*) FROM events WHERE kind = 'order' AND json_extract(payload_json,'$.id') = 7 AND source_event_id IN (3,9)") == 2
                && summaries[0].Contains("\"orders_set\":[7],\"orders_end\":[7]") && summaries[1].Contains("\"orders_set\":[7],\"orders_end\":[7]")
                && summaries[2].Contains("\"orders_set\":[],\"orders_end\":[]") && !summaries[3].Contains("\"orders_") && !summaries[4].Contains("\"orders_"),
                "MDB-Orders event and instruction ids differ. Replacement and stop retain #7, continued run has [], unstarted and recovered runs omit ids");
        }
        finally { writer.Stop(2000); }
    }

    // B3 (design 13): a chest's contents per member, seen again from afar, emptied, removed and replaced
    private static void Chests()
    {
        string db = NewDb(out _);
        var w = W(db); var cl = new AIMemFeed(w, "claude"); var gp = new AIMemFeed(w, "gpt");
        cl.Chest("k1", "Chest", 1, 3, 4, "contents", "opened", true, 100, 10, 9, new[] { It("CopperBar", 12) });
        gp.Chest("g1", "Chest", 1, 3, 4, "contents", "opened", true, 110, 10, 10, new List<KeyValuePair<string, int>>());   // gpt used it
        w.Flush(5000);
        C(Stock(db, "claude", "CopperBar") == 12 && Stock(db, "gpt", "CopperBar") == 0, "MDB-B3 claude's last look says 12; gpt took them: claude does not know it (per member)");
        cl.Chest("k1", "Chest", 1, 3, 4, "presence", "in_view", true, 200);
        w.Flush(5000);
        C(N(db, "SELECT o.observed_utc FROM v_chest_current c JOIN observations o ON o.observation_id = c.contents_oid WHERE c.member_id = 'claude'") == 100 && N(db, "SELECT MAX(observed_utc) FROM observations WHERE member_id = 'claude' AND aspect = 'presence'") == 200,
            "MDB-B3 seen again from afar: the presence time moves (200), the contents time stays (100)");
        cl.Chest("k1", "Chest", 1, 3, 4, "contents", "opened", true, 300, 10, 10, new List<KeyValuePair<string, int>>());
        w.Flush(5000);
        C(Stock(db, "claude", "CopperBar") == 0 && N(db, "SELECT COUNT(*) FROM observations WHERE member_id = 'claude' AND aspect = 'contents'") == 2, "MDB-B3 opened again, empty: the new look is current (0), the 12 stays as history");
        C(N(db, "SELECT COUNT(*) FROM observations WHERE member_id = 'claude' AND aspect = 'absence'") == 0, "MDB-B3 out of view is no absence (none made without a look at the tile)");
        cl.Chest("k1", "Chest", 1, 3, 4, "contents", "opened", true, 310, 10, 9, new[] { It("Wood", 7) });
        cl.Chest(null, "Chest", 1, 3, 4, "absence", "in_view", true, 400);
        cl.Chest("k9", "Chest", 1, 3, 4, "presence", "in_view", true, 410);
        w.Flush(5000);
        C(S(db, "SELECT identity FROM observations WHERE member_id = 'claude' ORDER BY observation_id DESC LIMIT 1") == "after_absence"
          && N(db, "SELECT COUNT(*) FROM v_chest_current WHERE member_id = 'claude' AND contents_oid IS NULL") == 1 && Stock(db, "claude", "Wood") == 0
          && N(db, "SELECT COUNT(*) FROM v_chest_alternatives WHERE member_id = 'claude'") == 0,
            "MDB-B3 removed and a new chest placed on the same tile: a new instance, the old contents are not inherited (unknown, no alternative)");
        w.Stop(2000);
    }

    // B4 (R3, design 13): seen 12 -> rejoin -> a chest of unconfirmed sameness at the same tile 12: 12, not 24
    private static void R3()
    {
        string db = NewDb(out _);
        var w = W(db); var f = new AIMemFeed(w, "claude");
        f.Chest("p1:7:1", "Chest", 1, 10, 20, "contents", "opened", true, 100, 10, 9, new[] { It("CopperBar", 12) });
        f.Chest("p2:3:1", "Chest", 1, 10, 20, "presence", "in_view", true, 200);   // after the rejoin: another ECS entity there
        w.Flush(5000);
        C(Stock(db, "claude", "CopperBar") == 0 && N(db, "SELECT COUNT(*) FROM v_chest_current WHERE member_id = 'claude' AND contents_oid IS NULL") == 1
          && N(db, "SELECT COUNT(*) FROM v_chest_alternatives WHERE member_id = 'claude' AND alt_contents_oid IS NOT NULL") == 1,
            "MDB-B4 a chest seen (not opened) where the old one was: contents not known, the old 12 only an alternative (not counted)");
        f.Chest("p2:3:1", "Chest", 1, 10, 20, "contents", "opened", true, 210, 10, 9, new[] { It("CopperBar", 12) });
        w.Flush(5000);
        C(Stock(db, "claude", "CopperBar") == 12, "MDB-B4 opened: 12 (the newest instance's contents), not 24");
        C(N(db, "SELECT COUNT(*) FROM observations WHERE member_id = 'claude' AND aspect = 'contents'") == 2 && S(db, "SELECT identity FROM observations WHERE member_id = 'claude' AND entity_id = (SELECT entity_id FROM entities WHERE source_id = 'p2:3:1') ORDER BY observation_id LIMIT 1") == "unconfirmed"
          && N(db, "SELECT COUNT(*) FROM entity_links WHERE relation = 'same_occupancy_unconfirmed'") == 1,
            "MDB-B4 both looks are kept; the new instance is marked unconfirmed and linked to the old as an alternative (no forced merge)");
        C(N(db, "SELECT COUNT(*) FROM observations WHERE aspect = 'absence'") == 0, "MDB-B4 no destruction made up for the old instance");
        f.Chest("q:1:1", "Chest", 1, 30, 20, "contents", "opened", true, 220, 10, 9, new[] { It("CopperBar", 12) });
        w.Flush(5000);
        C(Stock(db, "claude", "CopperBar") == 24 && N(db, "SELECT places FROM v_stock_current WHERE member_id = 'claude' AND kind_name = 'CopperBar'") == 2,
            "MDB-B4 a second chest at another tile is independent: 12 + 12 = 24 over 2 places");
        w.Stop(2000);
    }

    // B5 (design 13): e:1 of two members and r: of a run vs a rule do not meet
    private static void Ids()
    {
        string db = NewDb(out _);
        var w = W(db);
        new AIMemFeed(w, "claude").ExpEvent(1, "abcd1234", 10, 0, "chat", "abcd1234.1", null, "host", "{}");
        new AIMemFeed(w, "gpt").ExpEvent(1, "abcd1234", 10, 0, "chat", "abcd1234.1", null, "host", "{}");
        w.Flush(5000);
        C(N(db, "SELECT COUNT(*) FROM events WHERE source_event_id = 1") == 2 && N(db, "SELECT COUNT(*) FROM entities WHERE kind = 'goal_run' AND source_id = 'abcd1234.1'") == 2,
            "MDB-B5 the same source id / session / run text of two members: two events, two run entities (member scopes)");
        using (var c = AISqlite.Open(db, false))
        {
            c.Run("INSERT INTO entities(kind, scope, catalog_id, source_id, created_sequence) VALUES('rule', 'game', 'cat-1', 'abcd1234.1', 0)");
            C(c.ScalarLong("SELECT COUNT(DISTINCT entity_id) FROM entities WHERE source_id = 'abcd1234.1'", 0) == 3, "MDB-B5 a game rule with the same text is a third entity (kind / scope / catalog in the key)");
        }
        new AIMemFeed(w, "claude").ExpEvent(1, "abcd1234", 10, 0, "chat", "abcd1234.1", null, "host", "{}");
        w.Flush(5000);
        C(N(db, "SELECT COUNT(*) FROM events WHERE member_id = 'claude'") == 1, "MDB-B5 the same source event sent again in another batch stays one row");
        w.Stop(2000);
    }

    // B6: cells upsert (first kept, last moves); a grant keeps its first evidence; seen and held apart
    private static void CellsGrants()
    {
        string db = NewDb(out _);
        var w = W(db); var f = new AIMemFeed(w, "claude");
        f.Begin("observe"); f.Cells("seen", new[] { 1, 1, 2, 1 }, 100); f.Cells("visited", new[] { 1, 1 }, 100); f.Known("seen", new[] { "Slime" }, new[] { 9 }, 100); f.End();
        f.Begin("observe"); f.Cells("seen", new[] { 1, 1 }, 200); f.Known("seen", new[] { "Slime" }, new[] { 9 }, 200); f.Known("held", new[] { "Slime" }, new[] { 9 }, 200); f.End();
        w.Flush(5000);
        C(N(db, "SELECT COUNT(*) FROM spatial_cells WHERE state = 'seen'") == 2 && N(db, "SELECT COUNT(*) FROM spatial_cells WHERE state = 'visited'") == 1, "MDB-B6 seen and visited cells kept apart");
        C(N(db, "SELECT first_sequence FROM spatial_cells WHERE cx = 1 AND cy = 1 AND state = 'seen'") == 1 && N(db, "SELECT last_sequence FROM spatial_cells WHERE cx = 1 AND cy = 1 AND state = 'seen'") == 2 && N(db, "SELECT cell_size FROM spatial_cells LIMIT 1") == 1,
            "MDB-B6 a cell seen again: first sequence kept, last moved; the default cell size (1) is named");
        C(N(db, "SELECT COUNT(*) FROM knowledge_grants WHERE grant_type = 'seen'") == 1 && N(db, "SELECT known_sequence FROM knowledge_grants WHERE grant_type = 'seen'") == 1 && N(db, "SELECT known_sequence FROM knowledge_grants WHERE grant_type = 'held'") == 2,
            "MDB-B6 the seen grant keeps its first evidence; held is its own grant");
        C(N(db, "SELECT COUNT(*) FROM knowledge_grants g JOIN events e ON e.event_id = g.evidence_event WHERE e.kind LIKE 'known_%' AND e.committed_sequence = g.known_sequence") == 2, "MDB-B6 each grant names its evidence event of the same commit");
        C(N(db, "SELECT COUNT(*) FROM entities WHERE kind = 'object_kind' AND source_id = 'Slime' AND json_extract(static_json, '$.object_id') = 9") == 1, "MDB-B6 one object_kind entity per game kind (the common id the catalog will bind: object_id kept)");
        w.Stop(2000);
    }

    // B7 (R2, design 9.1, 13): candidate / prepared are not knowledge; delivered once; a lost ACK resent changes nothing
    private static void Exposure()
    {
        string db = NewDb(out _);
        var w = W(db); var sh = new AIMemFeed(w, null); var f = new AIMemFeed(w, "claude");
        sh.Utterance("u1", "world", "호스트", "gpt", "host", "어제 상자에 구리 12개 넣었어", 1000);
        f.Exposure("x1", "u1", "prepared", "req-1", 5000);
        w.Flush(5000);
        C(N(db, "SELECT COUNT(*) FROM utterance_exposure WHERE member_id = 'claude' AND state = 'delivered'") == 0 && N(db, "SELECT COUNT(*) FROM events WHERE member_id = 'claude'") == 0,
            "MDB-B7 prepared only: no personal knowledge, no personal event");
        var d = new AIMemBatch("claude", "exposure");
        d.Add(new AIMemExposure { Member = "claude", ExposureId = "x1", UtteranceId = "u1", State = "delivered", RequestId = "req-1", AtUtc = 5003, Evidence = "http 200" });
        w.Post(d); w.Flush(5000);
        C(N(db, "SELECT COUNT(*) FROM utterance_exposure WHERE member_id = 'claude' AND state = 'delivered'") == 1 && N(db, "SELECT COUNT(*) FROM events WHERE member_id = 'claude' AND kind = 'utterance_exposed'") == 1,
            "MDB-B7 delivered: one exposure, one personal event");
        C(N(db, "SELECT occurred_utc FROM events WHERE kind = 'utterance_exposed'") == 1000 && N(db, "SELECT known_utc FROM events WHERE kind = 'utterance_exposed'") == 5003 && N(db, "SELECT exposed_utc FROM utterance_exposure") == 5003,
            "MDB-B7 said at 1000, known at 5003 (the time it was given), apart from the commit sequence");
        var again = new AIMemBatch("claude", "exposure", d.Id); again.Add(d.Records[0]); again.Epoch = d.Epoch; again.SourceSeq = d.SourceSeq;
        w.Post(again);
        f.Exposure("x1", "u1", "delivered", "req-1", 5003, "http 200");   // a new receipt for the same exposure
        f.Exposure("x1", "u1", "failed", "req-1", 5010);                   // a late failure after the delivery
        f.Exposure("x2", "u1", "uncertain", "req-2", 6000);                // a timeout: not known
        w.Flush(5000);
        C(N(db, "SELECT COUNT(*) FROM events WHERE kind = 'utterance_exposed'") == 1 && S(db, "SELECT state FROM utterance_exposure WHERE exposure_id = 'x1'") == "delivered", "MDB-B7 resent (same batch, or a new receipt) and a late failure: still one event, still delivered");
        C(S(db, "SELECT state FROM utterance_exposure WHERE exposure_id = 'x2'") == "uncertain" && N(db, "SELECT COUNT(*) FROM utterance_exposure WHERE member_id = 'claude' AND state = 'delivered'") == 1, "MDB-B7 uncertain stays uncertain (not counted as known)");
        var acks = new List<AIMemAck>();
        f.Exposure("x3", "no-such", "delivered", "req-3", 7000);
        f.ExpEvent(7, "s", 7001, 0, "tick", null, null, "game", "{}");
        C(w.Flush(5000), "MDB-B7 a receipt for an unknown utterance does not block the queue");
        w.Pump(null, a => acks.Add(a));
        C(acks.Exists(a => a.Rejected != null && a.Rejected.Contains("no-such")) && N(db, "SELECT COUNT(*) FROM utterance_exposure WHERE exposure_id = 'x3'") == 0 && N(db, "SELECT COUNT(*) FROM write_batches WHERE status = 'rejected'") == 1 && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'tick'") == 1,
            "MDB-B7 … it is resolved as rejected (no rows, said in its ACK) and the next batch is committed");
        w.Stop(2000);
    }

    // B8 (design 11): old files with an open run and old events: nothing of them reaches the new database
    private static void FreshStart()
    {
        string root = TempRoot(); string dir = Path.Combine(root, "AIPlayers", World, "claude");
        var old = Rec(dir);
        old.GoalStart(new object(), null, "gather:Wood", "gather", "Wood", 3, "host", new ExpCond());
        old.Event("chat", null, null, "host", "{\"text\":\"옛 기록\"}");
        // the process "crashed" with the run open: no End
        File.WriteAllText(Path.Combine(dir, "memory.json"), "{\"version\":1,\"seen\":[1,1]}");
        File.WriteAllText(Path.Combine(dir, "known.json"), "{\"version\":1,\"seenId\":[33]}");
        string mem0 = FileHash(Path.Combine(dir, "memory.json")), known0 = FileHash(Path.Combine(dir, "known.json"));
        string db = AIMemDb.PathFor(Path.Combine(root, "AIPlayers"), World);
        var w = W(db);
        var r = Rec(dir);   // Load closes the old open run as unknown (its repair)
        r.MemSink = new AIMemFeed(w, "claude");
        r.MemSink.Session(r.Sess, 2000, r.Play);
        r.ReplayLoadClose();   // as AIExperience does: the old run was never in this database, so nothing
        r.Event("chat", null, null, "host", "{\"text\":\"새 기록\"}");
        w.Flush(5000);
        C(N(db, "SELECT COUNT(*) FROM events") == 1 && S(db, "SELECT json_extract(payload_json, '$.text') FROM events") == "새 기록", "MDB-B8 only the event after the attach is in the new database (no old event, no recovered goal_end)");
        C(N(db, "SELECT COUNT(*) FROM goal_runs") == 0 && N(db, "SELECT COUNT(*) FROM spatial_cells") == 0 && N(db, "SELECT COUNT(*) FROM knowledge_grants") == 0, "MDB-B8 no old run, no memory.json cells, no known.json prefill");
        C(N(db, "SELECT COUNT(*) FROM play_sessions WHERE session_id = ?", r.Sess) == 1, "MDB-B8 the new play session is there");
        C(FileHash(Path.Combine(dir, "memory.json")) == mem0 && FileHash(Path.Combine(dir, "known.json")) == known0 && File.ReadAllText(Path.Combine(dir, "events.jsonl")).Contains("옛 기록"), "MDB-B8 the old files are left (not deleted, not changed by the database)");
        w.Stop(2000);
    }

    // B10: a producer's text that is not JSON is kept as {"unparsed": …} and never stops the database (R1 retries a
    // failing batch for ever: a CHECK failure would be one)
    private static void Unparsed()
    {
        string db = NewDb(out _);
        var w = W(db); var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{\"play\":NaN");
        f.Begin("goal"); f.ExpEvent(2, "s", 2, 0, "goal_end", "s.1", null, "game", "{}"); f.GoalRun("end", "s.1", "k", "k", "", "", "host", "host", 1, "completed", summaryJson: "{bad"); f.End();
        f.ExpEvent(3, "s", 3, 0, "tick", null, null, "game", "{}");
        C(w.Flush(5000) && w.Committed == 3 && w.FailedBatch == null, "MDB-B10 batches with text that is not JSON are committed (nothing blocked behind them)");
        C(S(db, "SELECT json_extract(payload_json, '$.unparsed') FROM events WHERE source_event_id = 1") == "{\"play\":NaN" && S(db, "SELECT payload_schema FROM events WHERE source_event_id = 1") == "unparsed/1"
          && S(db, "SELECT json_extract(summary_json, '$.unparsed') FROM goal_runs") == "{bad", "MDB-B10 … the text is kept as it came, marked unparsed");
        w.Stop(2000);
    }

    // B9: the switch off = nothing runs. The game-side hooks read from the sources: every AIMemSql call is behind the
    // guard (AIMemSql.On or the memSql local made from it), except Attach (reads the switch file itself) and the
    // writer's life in AIRecords (returns at once while no writer exists)
    private static void SwitchWiring()
    {
        string scripts = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts"));
        var hooked = new[] { "AIBase.cs", "AIMemory.cs", "AITravel.cs", "AIKnowledge.cs", "AIExperience.cs", "AIRecords.cs" };
        int calls = 0; var bad = new List<string>();
        foreach (var f in hooked)
        {
            string p = Path.Combine(scripts, f);
            if (!File.Exists(p)) { bad.Add(f + " missing"); continue; }
            foreach (var line in File.ReadAllLines(p))
            {
                int i = line.IndexOf("AIMemSql.", StringComparison.Ordinal);
                if (i < 0 || line.TrimStart().StartsWith("//")) continue;
                calls++;
                string code = line.Substring(0, line.IndexOf("//", StringComparison.Ordinal) is int k && k >= 0 ? k : line.Length);
                bool guarded = code.Contains("if (AIMemSql.On)") || code.Contains("if (AIMemSql.WorldOn)") || code.Contains("if (memSql") || code.Contains("bool memSql = AIMemSql.On;")
                    || code.Contains("AIMemSql.Attach(") || (f == "AIRecords.cs" && (code.Contains("AIMemSql.Pump()") || code.Contains("AIMemSql.Flush(") || code.Contains("AIMemSql.Stop(")));
                if (!guarded) bad.Add(f + ": " + line.Trim());
            }
        }
        C(calls >= 12 && bad.Count == 0, $"MDB-B9 the game-side hooks ({calls} lines) are all behind the switch guard{(bad.Count > 0 ? ": " + string.Join(" | ", bad) : "")}");
        string sql = File.ReadAllText(Path.Combine(scripts, "AIMemSql.cs"));
        // memsql 기본 켬 (2026-11-25): on unless AIPlayers/memsql.off — with it no writer is made (On / Pump / Flush / Stop nothing)
        C(sql.Contains("public const string OffFile = \"memsql.off\";") && sql.Contains("bool on = true;") && sql.Contains("try { on = !AIFileFlags.Exists(Path.Combine(Root, OffFile)); }")
          && sql.Contains("catch (Exception e) { if (!_offFileSaid) { _offFileSaid = true; AIPlayerSpikeMod.Log($\"MEMSQL: {OffFile} could not be checked")   // review-chatinc-2 사소-3: a failed check is on, said once
          && sql.Contains("if (_writer != null) StopWriter(\"memsql.off\");") && sql.Contains("if (string.IsNullOrEmpty(world) || string.IsNullOrEmpty(member)) return null;") && !sql.Contains("\"memsql.on\"")
          && sql.Contains("if (_writer == null || _off) return false;") && sql.Contains("var w = _writer; if (w == null) return;"),
            "MDB-B9 AIMemSql: on by default — the writer is made at attach unless AIPlayers/memsql.off exists (memsql.on no longer read); with it On / Pump / Flush / Stop do nothing");
        C(new ExpRecorder(TempRoot(), World, "claude").MemSink == null, "MDB-B9 ExpRecorder.MemSink is null by default");
        // B5 W9: the chat file hands each line to AIMemSql.Utter, which returns at once unless the world feed is on (WorldOn:
        // a writer — not made with memsql.off —, not off, this world)
        string mod = File.ReadAllText(Path.Combine(scripts, "AIPlayerSpikeMod.cs")), hooks = File.ReadAllText(Path.Combine(scripts, "AIMemSql.Hooks.cs"));
        C(mod.Contains("chatFile.Wrote = AIMemSql.Utter;") && sql.Contains("public static bool WorldOn => _writer != null && !_off")
          && System.Text.RegularExpressions.Regex.IsMatch(hooks, @"public static void Utter\([^)]*\)\s*\{\s*if \(!WorldOn\) return;"),
            "MDB-B9 the world talk: AIChatFile.Wrote = AIMemSql.Utter, its first line returns unless WorldOn (no writer with memsql.off)");
    }
}
