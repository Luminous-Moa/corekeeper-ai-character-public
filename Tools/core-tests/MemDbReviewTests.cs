// The independent review of 2026-11-15 (work/2026-11/2026-11-15-기억통합설계/review-impl.md; fixes in impl-c.md 10):
// R-1 a failure to open / create the database takes the retry path (counted, named, same thread, no temp file left);
//     stray -wal / -shm without the database: refused
// R-2 a rejected batch is resolved, not a success (ContiguousOk stops, Resolved goes on, said in the status line); an
//     exposure receipt is its own batch, so a rejected one takes no record of an open batch with it; receipts are checked
//     for member and space; failed is final
// R-3 the unknown end ExpRecorder.Load gives a run the database has open is recorded (only that)
// R-x an object kind gets its ObjectID number when a later record knows it; a catalog that linked it under another
//     number is unlinked; a game version mismatch warns on import and activation; "" binds as text
// Real winsqlite3; every database under %TEMP%\memdb-tests-*.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

public static class MemDbReviewTests
{
    private const string World = MemDbTests.World;
    private static void C(bool ok, string what) => Program.Check(ok, what);
    private static AISqlite Ro(string path) => AISqlite.Open(path, create: false, readOnly: true);
    private static long N(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.ScalarLong(sql, -1, a); }
    private static string S(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.Scalar(sql, a); }
    private static AIMemWriter W(string path, string expect = null) => new AIMemWriter(path, World, false, expect) { RetryDelaysMs = new[] { 20 }, BusyMs = 50 };
    private static string NewDb() => AIMemDb.PathFor(Path.Combine(MemDbTests.TempRoot(), "AIPlayers"), World);
    private static ExpRecorder Rec(string dir) { long t = 1000; var r = new ExpRecorder(dir, World, "claude") { Clock = () => t++ }; r.Load(); return r; }
    private static bool Until(Func<bool> f, int ms = 5000) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < ms) { if (f()) return true; Thread.Sleep(5); } return f(); }

    public static void Run()
    {
        OpenFailure(); StrayWal(); RejectedCounting(); ReceiptChecks(); LoadCloseKnownRun(); KindNumberLater(); KindNumberSameBatch(); Schema2Upgrade(); OtherGameVersion(); EmptyText();
        CatalogUnreadable(); GiveUp(); BusyNotGivenUp();
        GiveUpAtOpen(); GiveUpNeedsAttemptsToo(); GiveUpDuringFlush();   // B0b: the test gaps of 3a8e0803 (review-fix-retry.md 하-3)
        StationPurgeGuards();
    }

    // fix 2026-11-16 (review-v2 '기록 단계 판 확인' 1): a catalog package that cannot be read ends as a rejection, not a head
    // retried for ever: no access at once; a locked file after AIMemDb.CatalogReadTries tries (released before: imported)
    private static void CatalogUnreadable()
    {
        string db = NewDb(), root = Path.GetDirectoryName(Path.GetDirectoryName(db));
        var w = W(db); var f = new AIMemFeed(w, "claude");
        var notes = new List<string>();
        string asDir = Path.Combine(root, "pd", "kg-123-jjjj.json"); Directory.CreateDirectory(asDir);   // ReadAllBytes: UnauthorizedAccessException
        AIMemFeed.PostCatalog(w, new AIMemCatalogImport { CatalogId = "kg-123-jjjj", PackagePath = asDir, Sha256 = new string('0', 64), GameVersion = "t" });
        f.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");
        C(w.Flush(5000) && w.Rejected == 1 && (w.LastRejected ?? "").Contains("access denied") && w.FailedBatch == null && w.Failures == 0 && !w.Off && N(db, "SELECT COUNT(*) FROM events") == 1
          && S(db, "SELECT status FROM write_batches WHERE kind = 'catalog'") == "rejected",
            $"MDB-F1 a catalog package that cannot be read (UnauthorizedAccessException: a folder by its name): rejected at the first try, the writer goes on, the event after it committed ({w.LastRejected})");
        var locked = MemCatalogTests.Package(Path.Combine(root, "pl"), "kg-123-kkkk"); locked.GameVersion = "t";
        using (new FileStream(locked.PackagePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            AIMemFeed.PostCatalog(w, locked);
            f.ExpEvent(2, "s", 2, 0, "tick", null, null, "game", "{}");
            C(w.Flush(5000) && w.Rejected == 2 && (w.LastRejected ?? "").Contains(AIMemDb.CatalogReadTries + " tries") && w.FailedBatch == null && !w.Off && N(db, "SELECT COUNT(*) FROM events") == 2,
                $"MDB-F1 a package held by another program (sharing violation) is tried again, then rejected after {AIMemDb.CatalogReadTries} tries; the event after it committed ({w.LastRejected})");
        }
        w.Pump(notes.Add);
        C(notes.Exists(l => l.Contains("failed at apply") && l.Contains("retried")) && notes.Exists(l => l.Contains("rejected (catalog package could not be read")), "MDB-F1 the retries and the rejection are said");
        var later = MemCatalogTests.Package(Path.Combine(root, "pm"), "kg-123-llll"); later.GameVersion = "t";
        var hold = new FileStream(later.PackagePath, FileMode.Open, FileAccess.Read, FileShare.None);
        // B0b (review-fix-retry.md 하-3): the retries spaced (200 ms: the 10 tries take about 2 s) so the lock is let go well
        // before the limit even on a loaded machine, and the wait for the second try is itself checked
        w.RetryDelaysMs = new[] { 200 };
        AIMemFeed.PostCatalog(w, later);
        bool tried = Until(() => w.FailedAttempts >= 2); int triesHeld = w.FailedAttempts; hold.Dispose();
        C(tried && triesHeld < AIMemDb.CatalogReadTries && w.Flush(5000) && w.Rejected == 2 && S(db, "SELECT active_catalog FROM database_meta") == "kg-123-llll",
            $"MDB-F1 a lock let go before the limit ({triesHeld} tries while held): read on a later try, imported and active");
        w.Stop(2000);
    }

    // fix 2026-11-16 (2): the same head failing with an error that is not busy, GiveUpAttempts times AND for GiveUpMs, turns
    // the writer off for this play: one GAVE UP line with the reason and the status, the queue dropped, Flush not waiting
    private static void GiveUp()
    {
        string db = NewDb();
        var w = W(db); w.GiveUpAttempts = 5; w.GiveUpMs = 1500; var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}"); w.Flush(5000);
        w.BeforeCommit = b => { throw new IOException("test: disk full"); };
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 2; i <= 6; i++) f.ExpEvent(i, "s", i, 0, "tick", null, null, "game", "{}");
        C(Until(() => w.FailedAttempts >= 6) && !w.Off && w.Queued == 5, $"MDB-F2 more tries than GiveUpAttempts but under GiveUpMs: still retried ({w.StatusLine()})");
        C(Until(() => w.Off) && sw.ElapsedMilliseconds >= 1500, $"MDB-F2 then the writer turns itself off ({sw.ElapsedMilliseconds} ms)");
        var notes = new List<string>(); w.Pump(notes.Add);
        var gave = notes.FindAll(l => l.Contains("GAVE UP"));
        C(gave.Count == 1 && gave[0].Contains("IOException: test: disk full") && gave[0].Contains("5 queued batch(es) dropped") && gave[0].Contains("committed 1"),
            $"MDB-F2 one line says why (the error) and the status ({(gave.Count > 0 ? gave[0] : "none")})");
        C(w.Queued == 0 && w.Dropped == 5 && w.Refused != null && w.Refused.Contains("gave up") && w.FailedBatch == null && w.Committed == 1 && N(db, "SELECT committed_sequence FROM database_meta") == 1,
            $"MDB-F2 the queue dropped and counted, the reason kept, the DB at its last commit ({w.StatusLine()})");
        var fl = System.Diagnostics.Stopwatch.StartNew();
        C(w.Flush(5000) && fl.ElapsedMilliseconds < 500 && w.Post(new AIMemBatch("claude", "x")) == 0 && w.Queued == 0, "MDB-F2 Flush returns at once; a later post is dropped (no growth)");
        w.Stop(2000);
    }

    // B0b (review-fix-retry.md 하-3): a failure to OPEN the database (a folder where the file goes, as MDB-R1) takes the same
    // give-up as a failed apply: off for this play, one GAVE UP line naming the open, the queue dropped
    private static void GiveUpAtOpen()
    {
        string db = NewDb();
        Directory.CreateDirectory(db);
        var w = W(db); w.GiveUpAttempts = 4; w.GiveUpMs = 300; var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");
        f.ExpEvent(2, "s", 2, 0, "tick", null, null, "game", "{}");
        bool off = Until(() => w.Off);
        var notes = new List<string>(); w.Pump(notes.Add);
        var gave = notes.FindAll(l => l.Contains("GAVE UP"));
        C(off && gave.Count == 1 && gave[0].Contains("last at open") && w.Dropped == 2 && w.Queued == 0 && (w.Refused ?? "").Contains("at open") && w.Committed == 0 && !File.Exists(db + "-wal"),
            $"MDB-F4 the open failing past GiveUpAttempts and GiveUpMs: given up like an apply (GAVE UP at open, 2 dropped) ({(gave.Count > 0 ? gave[0] : w.StatusLine())})");
        C(w.Flush(2000) && w.Post(new AIMemBatch("claude", "x")) == 0, "MDB-F4 … Flush returns, a later post is dropped");
        w.Stop(2000);
        Directory.Delete(db);
    }

    // B0b (하-3): the AND of the give-up — GiveUpMs passed but fewer than GiveUpAttempts tries: still retried (F2 fixes the
    // other side: the tries counted but not the time). Turned off once the tries are there
    private static void GiveUpNeedsAttemptsToo()
    {
        string db = NewDb();
        var w = W(db); w.GiveUpAttempts = 1000; w.GiveUpMs = 200; var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}"); w.Flush(5000);
        w.BeforeCommit = b => { throw new IOException("test: disk full"); };
        var sw = System.Diagnostics.Stopwatch.StartNew();
        f.ExpEvent(2, "s", 2, 0, "tick", null, null, "game", "{}");
        bool waited = Until(() => sw.ElapsedMilliseconds >= 600 && w.FailedAttempts >= 5);
        C(waited && !w.Off && w.Queued == 1 && w.FailedAttempts < w.GiveUpAttempts,
            $"MDB-F5 GiveUpMs passed three times over but fewer than GiveUpAttempts tries ({w.FailedAttempts}): still retried, the writer on ({w.StatusLine()})");
        w.GiveUpAttempts = w.FailedAttempts + 2;
        C(Until(() => w.Off) && w.Dropped == 1 && (w.Refused ?? "").Contains("gave up"), $"MDB-F5 … and given up once the tries reach it ({w.Refused})");
        w.Stop(2000);
    }

    // B0b (하-3): the give-up while the main thread already waits in a long Flush (leaving): the wait ends at the give-up (the
    // writer's PulseAll), not at its own limit; it says the queue is empty (dropped, not committed: the GAVE UP line says so)
    private static void GiveUpDuringFlush()
    {
        string db = NewDb();
        var w = W(db); w.GiveUpAttempts = 3; w.GiveUpMs = 500; var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}"); w.Flush(5000);
        w.BeforeCommit = b => { throw new IOException("test: disk full"); };
        f.ExpEvent(2, "s", 2, 0, "tick", null, null, "game", "{}");
        f.ExpEvent(3, "s", 3, 0, "tick", null, null, "game", "{}");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        bool flushed = w.Flush(20000);
        long ms = sw.ElapsedMilliseconds;
        C(flushed && w.Off && ms >= 400 && ms < 5000 && w.Dropped == 2 && w.Committed == 1,
            $"MDB-F6 a Flush(20 s) waiting when the writer gives up returns then ({ms} ms; the queue dropped, committed {w.Committed})");
        w.Stop(2000);
    }

    // fix 2026-11-16 (2): SQLITE_BUSY is never counted — a lock held far past the limits is waited out and committed
    private static void BusyNotGivenUp()
    {
        string db = NewDb();
        var w = W(db); w.GiveUpAttempts = 3; w.GiveUpMs = 0; var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}"); w.Flush(5000);
        using (var locker = AISqlite.Open(db, false, busyMs: 0))
        {
            locker.Exec("BEGIN IMMEDIATE");
            f.ExpEvent(2, "s", 2, 0, "tick", null, null, "game", "{}");
            f.ExpEvent(3, "s", 3, 0, "tick", null, null, "game", "{}");
            C(Until(() => w.FailedAttempts >= 10) && !w.Off && w.Refused == null && w.Queued == 2 && (w.FailedError ?? "").Contains("locked"),
                $"MDB-F3 a held write lock (SQLITE_BUSY) past the give-up limits: still retried, the writer on ({w.StatusLine()})");
            locker.Exec("ROLLBACK");
        }
        C(w.Flush(5000) && w.Committed == 3 && !w.Off && N(db, "SELECT COUNT(*) FROM events") == 3, "MDB-F3 lock gone: 2 and 3 committed in order");
        // extended result codes (AISqlite passes sqlite3_extended_errcode): BUSY_SNAPSHOT 517 and LOCKED_SHAREDCACHE 262 are
        // busy / locked (Code & 0xff = 5 / 6): never counted; IOERR_WRITE 778 (& 0xff = 10) is not: given up
        int code = 517; bool release = false;
        w.BeforeCommit = b => { if (!Volatile.Read(ref release)) throw new AISqliteException(Volatile.Read(ref code), "test: extended code"); };
        f.ExpEvent(4, "s", 4, 0, "tick", null, null, "game", "{}");
        C(Until(() => w.FailedAttempts >= 8) && !w.Off, $"MDB-F3 SQLITE_BUSY_SNAPSHOT (517) is busy: retried past the limits, the writer on ({w.StatusLine()})");
        Volatile.Write(ref code, 262);
        int at = w.FailedAttempts;
        C(Until(() => w.FailedAttempts >= at + 8) && !w.Off, "MDB-F3 SQLITE_LOCKED_SHAREDCACHE (262) is locked: retried past the limits, the writer on");
        Volatile.Write(ref release, true);
        C(w.Flush(5000) && w.Committed == 4 && !w.Off, "MDB-F3 released: the batch commits after its extended-code failures");
        Volatile.Write(ref release, false); Volatile.Write(ref code, 778);
        f.ExpEvent(5, "s", 5, 0, "tick", null, null, "game", "{}");
        C(Until(() => w.Off) && (w.Refused ?? "").Contains("gave up") && w.Committed == 4 && w.Queued == 0, $"MDB-F3 SQLITE_IOERR_WRITE (778) is not busy: given up after the limit ({w.Refused})");
        w.Stop(2000);
    }

    // R-1: the database cannot be made for a while (a folder stands where the file goes): retried, said, then made
    private static void OpenFailure()
    {
        string db = NewDb();
        Directory.CreateDirectory(db);   // File.Move onto a folder fails: Create throws (not a refusal)
        var w = W(db); var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");
        f.ExpEvent(2, "s", 2, 0, "tick", null, null, "game", "{}");
        C(Until(() => w.FailedAttempts >= 3), "MDB-R1 the open fails again and again: tried again on the writer's own thread (attempts counted)");
        string line = w.StatusLine();
        C(w.Running && !w.Dead && w.Refused == null && w.Failures >= 3 && w.FailedBatch != null && (w.FailedError ?? "").StartsWith("open:") && line.Contains("FAILING") && line.Contains("failures") && w.Committed == 0 && w.Queued == 2,
            $"MDB-R1 the failure is in the status line (the head batch named, open: …), the thread alive, nothing committed, both batches waiting ({line})");
        C(Directory.GetFiles(Path.GetDirectoryName(db), "*.creating-*").Length == 0, "MDB-R1 no .creating-* temporary file is left by the failed creations");
        Directory.Delete(db);
        C(w.Flush(5000) && w.Committed == 2 && w.FailedBatch == null && N(db, "SELECT COUNT(*) FROM events") == 2, "MDB-R1 once it can be made: created, both batches committed in order (R1), the failure cleared");
        w.Stop(2000);
    }

    // R-1: -wal / -shm left without their database: not made over them
    private static void StrayWal()
    {
        string db = NewDb();
        Directory.CreateDirectory(Path.GetDirectoryName(db));
        File.WriteAllBytes(db + "-wal", new byte[] { 1, 2, 3 });
        var w = W(db);
        new AIMemFeed(w, "claude").ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");
        Until(() => w.Refused != null);
        C(w.Refused != null && w.Refused.Contains("-wal") && !File.Exists(db) && File.ReadAllBytes(db + "-wal").Length == 3 && w.Off,
            $"MDB-R1 a -wal without its database: refused, no database made, the file left; the writer off for this play ({w.Refused})");
    }

    // R-2: rejected = resolved, not stored; a receipt is its own batch
    private static void RejectedCounting()
    {
        string db = NewDb();
        var w = W(db); var f = new AIMemFeed(w, "claude");
        var acks = new List<AIMemAck>();
        f.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");
        f.Begin("observe");
        f.Cells("seen", new[] { 5, 5 }, 10);
        f.Exposure("x9", "no-such-utterance", "delivered", "req", 11);   // inside an open observation batch
        f.Known("seen", new[] { "Wood" }, new[] { 100 }, 10);
        f.End();
        f.ExpEvent(3, "s", 3, 0, "tick", null, null, "game", "{}");
        C(w.Flush(5000), "MDB-R2 (flushed)");
        w.Pump(null, a => acks.Add(a));
        C(N(db, "SELECT COUNT(*) FROM spatial_cells") == 1 && N(db, "SELECT COUNT(*) FROM knowledge_grants") == 1 && N(db, "SELECT COUNT(*) FROM utterance_exposure") == 0,
            "MDB-R2 the receipt for an unknown utterance went in a batch of its own: rejected alone; the observation batch it was posted in is stored (cell, grant)");
        // epoch numbers: 1 tick, 2 the receipt (posted at once, inside the open batch), 3 the observation batch, 4 tick
        C(w.Accepted == 4 && w.Rejected == 1 && w.FirstRejected == 2 && w.ContiguousOk == 1 && w.Resolved == 4 && w.Commits == 3 && w.Committed == 4,
            $"MDB-R2 rejected #2 is resolved but not a success: contiguous ok stops at 1, resolved 4, commits 3 (applied only), the database boundary 4 ({w.StatusLine()})");
        C(w.StatusLine().Contains("REJECTED 1") && w.StatusLine().Contains("no-such-utterance") && acks.Exists(a => a.Rejected != null && a.Kind == "exposure"),
            "MDB-R2 the status line says it (count, first number, reason); the ACK carries it (the game side logs such ACKs: AIMemSql.Ack)");
        // the same rejected batch handed again: its original answer, still rejected
        var rej = new AIMemBatch("claude", "exposure");
        rej.Add(new AIMemExposure { Member = "claude", ExposureId = "x8", UtteranceId = "none", State = "delivered", AtUtc = 1 });
        w.Post(rej); w.Flush(5000); w.Pump(null);
        var again = new AIMemBatch("claude", "exposure", rej.Id); again.Add(rej.Records[0]); again.Epoch = rej.Epoch; again.SourceSeq = rej.SourceSeq;
        acks.Clear(); w.Post(again); w.Flush(5000); w.Pump(null, a => acks.Add(a));
        C(acks.Count == 1 && acks[0].Duplicate && acks[0].Rejected != null && w.ContiguousOk == 1, "MDB-R2 a rejected batch handed again: the original answer (duplicate, still rejected), not a success");
        w.Stop(2000);
    }

    // R-2 / recommendation 1: a receipt names this batch's member and an utterance in that member's reach; failed is final
    private static void ReceiptChecks()
    {
        string db = NewDb();
        var w = W(db); var sh = new AIMemFeed(w, null); var cl = new AIMemFeed(w, "claude"); var gp = new AIMemFeed(w, "gpt");
        sh.Utterance("u-world", "world", "호스트", null, "host", "다들 모여", 100);
        sh.Utterance("u-gpt", "member:gpt", "호스트", "gpt", "host", "gpt에게만", 101);
        cl.Exposure("e1", "u-gpt", "delivered", "r1", 200);   // gpt's own utterance to claude: out of reach
        gp.Exposure("e2", "u-gpt", "delivered", "r2", 201);
        cl.Exposure("e3", "u-world", "delivered", "r3", 202);
        var other = new AIMemBatch("claude", "exposure");
        other.Add(new AIMemExposure { Member = "gpt", ExposureId = "e4", UtteranceId = "u-world", State = "delivered", AtUtc = 203 });
        w.Post(other);
        cl.Exposure("e5", "u-world", "failed", "r5", 204);
        cl.Exposure("e5", "u-world", "delivered", "r5", 205);   // after a sure failure
        C(w.Flush(5000), "MDB-R2 (flushed)");
        C(N(db, "SELECT COUNT(*) FROM utterance_exposure WHERE exposure_id = 'e1'") == 0 && N(db, "SELECT COUNT(*) FROM utterance_exposure WHERE exposure_id = 'e2' AND state = 'delivered'") == 1
          && N(db, "SELECT COUNT(*) FROM utterance_exposure WHERE exposure_id = 'e3' AND state = 'delivered'") == 1,
            "MDB-R2 an utterance of gpt's own space given to claude: rejected; to gpt and a world utterance to claude: stored");
        C(N(db, "SELECT COUNT(*) FROM utterance_exposure WHERE exposure_id = 'e4'") == 0 && S(db, "SELECT reason FROM write_batches WHERE reason LIKE '%in a batch of claude%'") != null,
            "MDB-R2 a receipt for gpt inside claude's batch: rejected (the member of the receipt is the batch's)");
        C(S(db, "SELECT state FROM utterance_exposure WHERE exposure_id = 'e5'") == "failed" && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'utterance_exposed' AND payload_json LIKE '%e5%'") == 0,
            "MDB-R2 failed is final: a later delivered receipt for it changes nothing (no exposure event)");
        w.Stop(2000);
    }

    // R-3: the run the database has open, ended as unknown by the next Load: that end reaches the database (once)
    private static void LoadCloseKnownRun()
    {
        string root = MemDbTests.TempRoot(); string dir = Path.Combine(root, "AIPlayers", World, "claude");
        string db = AIMemDb.PathFor(Path.Combine(root, "AIPlayers"), World);
        var w1 = W(db);
        var r1 = Rec(dir); r1.MemSink = new AIMemFeed(w1, "claude"); r1.MemSink.Session(r1.Sess, 1000, r1.Play);
        r1.GoalStart(new object(), null, "gather:Wood", "gather", "Wood", 3, "host", new ExpCond());
        w1.Flush(5000); string gen = w1.Generation; w1.Stop(2000);   // the play ends with the run open (no End: a crash, a quit)
        string run = S(db, "SELECT run_id FROM goal_runs");
        C(run != null && S(db, "SELECT outcome FROM goal_runs") == null, "MDB-R3 (the database has the run open)");
        var w2 = W(db, gen);
        var r2 = Rec(dir);   // Load ends it as unknown in the files
        r2.MemSink = new AIMemFeed(w2, "claude"); r2.MemSink.Session(r2.Sess, 2000, r2.Play);
        r2.ReplayLoadClose();
        r2.ReplayLoadClose();   // once only
        w2.Flush(5000);
        C(S(db, "SELECT outcome FROM goal_runs WHERE run_id = ?", run) == "unknown" && S(db, "SELECT cause FROM goal_runs WHERE run_id = ?", run) == "세션이 끝나 목표의 끝을 보지 못함"
          && N(db, "SELECT got FROM goal_runs WHERE run_id = ?", run) == -1,
            "MDB-R3 the run ends in the database as Load ended it: unknown (not failed), its cause, got -1 kept");
        C(S(db, "SELECT e.session_id FROM goal_runs g JOIN events e ON e.event_id = g.end_event WHERE g.run_id = ?", run) == r2.Sess && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'goal_end'") == 1
          && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'session_start'") == 0,
            "MDB-R3 its goal_end event is this session's (one); nothing else of Load (no session_start, no repair) reaches the database");
        r2.MemSink.LoadClose(99, r2.Sess, 3000, 0, run, null, "{}", "gather:Wood", "gather", "Wood", null, "host", "host", 3, "unknown", "", "x", -1, -1, -1, "{}");
        w2.Flush(5000);
        C(N(db, "SELECT COUNT(*) FROM events WHERE kind = 'goal_end'") == 1 && S(db, "SELECT cause FROM goal_runs WHERE run_id = ?", run) != "x", "MDB-R3 an ended run is not ended again (the end is applied only to a run the database has open)");
        w2.Stop(2000);
    }

    // recommendation 2: the number comes later; a catalog that linked the kind under another number is unlinked
    private static void KindNumberLater()
    {
        string db = NewDb(), pkgDir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(db)), AIMemCatalogImport.Folder);
        var w = W(db); var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1, 0, "pickup", null, new[] { "item:CopperBar" }, "game", "{}");   // the name only
        w.Flush(5000);
        C(S(db, "SELECT static_json FROM entities WHERE kind = 'object_kind' AND source_id = 'CopperBar'") == null, "MDB-R4 (an event made CopperBar without its number)");
        f.Known("held", new[] { "CopperBar" }, new[] { 101 }, 10); w.Flush(5000);
        C(N(db, "SELECT json_extract(static_json, '$.object_id') FROM entities WHERE kind = 'object_kind' AND source_id = 'CopperBar'") == 101, "MDB-R4 a later record with the number fills it in (one entity)");
        AIMemFeed.PostCatalog(w, MemCatalogTests.Package(pkgDir, "kg-123-rrrr")); w.Flush(5000);
        long linked = N(db, "SELECT kinds_linked FROM catalog_versions");
        C(N(db, "SELECT COUNT(*) FROM catalog_nodes WHERE node_key = 'o:101' AND kind_entity IS NOT NULL") == 1, "MDB-R4 (the catalog's 101 linked)");
        f.Known("seen", new[] { "Wood" }, new[] { 777 }, 20);   // Wood: the catalog says 100, the game now 777
        w.Flush(5000);
        C(N(db, "SELECT COUNT(*) FROM catalog_nodes WHERE node_key = 'o:100' AND kind_entity IS NULL") == 1 && N(db, "SELECT kinds_linked FROM catalog_versions") == linked - 1
          && S(db, "SELECT json_extract(kind_conflicts_json, '$[0].kind') FROM catalog_versions") == "Wood" && N(db, "SELECT json_extract(kind_conflicts_json, '$[0].recorded_object_id') FROM catalog_versions") == 777,
            "MDB-R4 the game reports Wood as 777 where the catalog linked 100: unlinked there, the conflict named (a grant of it opens nothing of that catalog)");
        w.Stop(2000);
    }

    // review 2 (a): the number arrives in the same batch as the record that made the kind without it (the transaction's
    // entity cache path): filled in, and the catalog conflict checked there too
    private static void KindNumberSameBatch()
    {
        string db = NewDb(), pkgDir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(db)), AIMemCatalogImport.Folder);
        var w = W(db); var f = new AIMemFeed(w, "claude");
        f.Chest("k1", "BigChest", 1150, 1, 2, "presence", "in_view", true, 10);   // one batch: its event's item:BigChest first (no number), then the chest record (1150)
        w.Flush(5000);
        C(N(db, "SELECT json_extract(static_json, '$.object_id') FROM entities WHERE kind = 'object_kind' AND source_id = 'BigChest'") == 1150 && N(db, "SELECT COUNT(*) FROM entities WHERE kind = 'object_kind' AND source_id = 'BigChest'") == 1,
            "MDB-R4b a chest observation: its kind (made by the event's item: without a number) gets the chest record's number in the same transaction");
        AIMemFeed.PostCatalog(w, MemCatalogTests.Package(pkgDir, "kg-123-ssss")); w.Flush(5000);
        long linked = N(db, "SELECT kinds_linked FROM catalog_versions");
        f.Begin("observe");
        f.ExpEvent(0, null, 20, 0, "pickup", null, new[] { "item:Wood" }, "game", "{}");   // Wood first by name only (cached in the transaction)
        f.Known("seen", new[] { "Wood" }, new[] { 777 }, 20);                              // then the game's number, another than the catalog's 100
        f.End();
        w.Flush(5000);
        C(N(db, "SELECT COUNT(*) FROM catalog_nodes WHERE node_key = 'o:100' AND kind_entity IS NULL") == 1 && N(db, "SELECT kinds_linked FROM catalog_versions") == linked - 1
          && S(db, "SELECT json_extract(kind_conflicts_json, '$[0].kind') FROM catalog_versions") == "Wood",
            "MDB-R4b … and the conflict with the catalog is found inside one batch too (Wood: the game 777, the catalog 100: unlinked, named)");
        w.Stop(2000);
    }

    // review 2 (b): a schema-2 database (stage C before the game_version column) opens as schema 3 and activates a catalog
    private static void Schema2Upgrade()
    {
        string db = NewDb(), pkgDir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(db)), AIMemCatalogImport.Folder);
        var w = W(db); new AIMemFeed(w, "claude").ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");
        w.Flush(5000); string gen = w.Generation; w.Stop(2000);
        MemRulesTests.AsSchema3(db);   // B2: the schema-4 objects first (a schema-2 database never had them)
        using (var c = AISqlite.Open(db, false))
        {
            c.Exec("ALTER TABLE catalog_activations DROP COLUMN game_version");
            c.Run("UPDATE database_meta SET schema_version = 2");
            c.Exec("PRAGMA wal_checkpoint(TRUNCATE)");
        }
        C(N(db, "SELECT COUNT(*) FROM pragma_table_info('catalog_activations') WHERE name = 'game_version'") == 0 && N(db, "SELECT schema_version FROM database_meta") == 2, "MDB-R7 (a schema-2 database without catalog_activations.game_version)");
        var w2 = W(db, gen);
        var pkg = MemCatalogTests.Package(pkgDir, "kg-123-uuuu"); pkg.GameVersion = "t";
        AIMemFeed.PostCatalog(w2, pkg);
        C(w2.Flush(5000) && w2.FailedBatch == null && w2.Rejected == 0, "MDB-R7 the writer opens it and the catalog batch commits (no 'no such column' retried for ever)");
        C(N(db, "SELECT schema_version FROM database_meta") == AIMemDb.SchemaVersion && S(db, "SELECT game_version FROM catalog_activations") == "t" && S(db, "SELECT active_catalog FROM database_meta") == "kg-123-uuuu"
          && N(db, "SELECT COUNT(*) FROM events WHERE source_event_id = 1") == 1 && S(db, "SELECT generation_id FROM database_meta") == gen,
            "MDB-R7 upgraded 2 -> 3 (-> 4, B2): the column added, the catalog active with the game version, the old rows and the generation kept");
        w2.Stop(2000);
    }

    private static void OtherGameVersion()
    {
        string db = NewDb(), pkgDir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(db)), AIMemCatalogImport.Folder);
        const string id = "kg-123-vvvv";
        var w = W(db);
        void Post(string version, bool expectWarning)
        {
            var pkg = MemCatalogTests.Package(pkgDir, id);
            pkg.GameVersion = version;
            AIMemFeed.PostCatalog(w, pkg);
            var logs = new List<string>();
            bool flushed = w.Flush(5000);
            w.Pump(logs.Add, _ => { });
            C(flushed && w.Rejected == 0 && N(db, "SELECT COUNT(*) FROM catalog_versions") == 1
              && S(db, "SELECT active_catalog FROM database_meta") == id
              && S(db, "SELECT game_version FROM catalog_activations ORDER BY committed_sequence DESC LIMIT 1") == version,
                $"MDB-R5 one imported catalog, active on game {version}");
            C(expectWarning
                ? logs.Exists(l => l.Contains(id) && l.Contains("version mismatch warning") && l.Contains("package t, game " + version))
                : !logs.Exists(l => l.Contains("version mismatch")),
                $"MDB-R5 package t on game {version}, mismatch warning expected = {expectWarning}");
        }
        try
        {
            Post("1.3.0.8-9999", true);
            Post("t", false);
            Post("2.0", true);
            C(N(db, "SELECT COUNT(*) FROM catalog_activations") == 3, "MDB-R5 three game versions activated");
            w.Stop(2000);
            w = W(db);
            Post("2.0", true);
            C(N(db, "SELECT COUNT(*) FROM catalog_activations") == 3
              && S(db, "SELECT previous FROM catalog_activations ORDER BY committed_sequence DESC LIMIT 1") == id,
                "MDB-R5 reopening on the same game version preserves the three activations and previous catalog");
        }
        finally { w.Stop(2000); }
    }

    // recommendation 6 (the Monos check it too: MemDbCheck): "" is the empty text, not NULL
    private static void EmptyText()
    {
        using (var c = AISqlite.Open(":memory:", create: true))
            C(c.Scalar("SELECT typeof(?)", "") == "text" && c.ScalarLong("SELECT length(?)", -1, "") == 0 && c.Scalar("SELECT ? = ''", "") == "1", "MDB-R6 \"\" binds as the empty text (not NULL)");
    }

    // Cattle station purge guards: via='purge' only removes a tile whose newest observation is that cattle kind
    // (preserving a real station placed on the same tile), and attach-snapshot PurgedStationKinds reconciles legacy SQLite rows.
    private static void StationPurgeGuards()
    {
        string db = NewDb();
        var w = W(db);
        try
        {
            var f = new AIMemFeed(w, "claude");
            f.Station("s:cow55", "Cow", 1300, 5, 5, "presence", "in_view", 100);
            f.Station("s:fur55", "Furnace", 2001, 5, 5, "presence", "in_view", 200);
            f.Station("s:cow66", "Cow", 1300, 6, 6, "presence", "in_view", 100);
            f.Station("s:cow77", "Cow", 1300, 7, 7, "presence", "in_view", 100);
            f.Station("s:cow88", "Cow", 1300, 8, 8, "presence", "in_view", 100);
            f.Station("s:wb88", "WoodenWorkBench", 2002, 8, 8, "presence", "in_view", 200);
            C(w.Flush(5000), "MDB-PO1 setup station observations flushed");

            // Purge absence on tile (5,5) must NOT hide Furnace on top; on tile (6,6) it removes Cow with via='purge'
            f.Station(null, "Cow", 1300, 5, 5, "absence", "purge", 300);
            f.Station(null, "Cow", 1300, 6, 6, "absence", "purge", 300);
            C(w.Flush(5000), "MDB-PO1 live purge flushed");

            C(S(db, "SELECT e.name FROM v_station_current v JOIN entities e ON e.entity_id = v.entity_id WHERE v.member_id = 'claude' AND v.occupancy_key = 'tile:5,5'") == "Furnace"
              && N(db, "SELECT COUNT(*) FROM observations WHERE member_id = 'claude' AND occupancy_key = 'tile:5,5' AND via = 'purge'") == 0
              && N(db, "SELECT COUNT(*) FROM v_station_current WHERE member_id = 'claude' AND occupancy_key = 'tile:6,6'") == 0
              && S(db, "SELECT via FROM observations WHERE member_id = 'claude' AND occupancy_key = 'tile:6,6' ORDER BY observation_id DESC LIMIT 1") == "purge",
                "MDB-PO1 via='purge' skips tiles topped by a real station and clears standalone cattle tiles with via='purge'");

            // Attach snapshot with PurgedStationKinds reconciles remaining legacy cattle row (7,7) while preserving WoodenWorkBench at (8,8)
            var snap = new AIMemSnapshot { Member = "claude", Part = "memory", Utc = 400 };
            snap.PurgedStationKinds.Add("Cow");
            f.Snapshot(snap);
            C(w.Flush(5000), "MDB-PO1 snapshot cattle reconciliation flushed");

            C(N(db, "SELECT COUNT(*) FROM v_station_current WHERE member_id = 'claude' AND occupancy_key = 'tile:7,7'") == 0
              && S(db, "SELECT via FROM observations WHERE member_id = 'claude' AND occupancy_key = 'tile:7,7' ORDER BY observation_id DESC LIMIT 1") == "purge"
              && S(db, "SELECT e.name FROM v_station_current v JOIN entities e ON e.entity_id = v.entity_id WHERE v.member_id = 'claude' AND v.occupancy_key = 'tile:8,8'") == "WoodenWorkBench"
              && N(db, "SELECT COUNT(*) FROM observations WHERE member_id = 'claude' AND occupancy_key = 'tile:8,8' AND via = 'purge'") == 0,
                "MDB-PO1 attach snapshot PurgedStationKinds removes legacy cattle rows without touching tiles topped by real stations");
        }
        finally { w.Stop(2000); }
    }
}
