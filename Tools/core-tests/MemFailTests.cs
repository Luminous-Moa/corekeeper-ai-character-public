// 기억 SQLite 단계 B2 (2026-11-23; design work/2026-11/2026-11-16-기억조회이전/design-v2.md 3.1b, design-v3.md 2.2): the
// writer's failure classes — a data failure rejected after one more try, an unknown one after its tries and a test write
// (or the writer off when the next batch fails the same way), the environment's give-up as before, busy for ever — and the
// queue cap. Real winsqlite3; every database under %TEMP%\memdb-tests-*.
// 3a8e0803 (the give-up, 2026-11-16) changed on purpose: a data / unknown failure used to be retried until the give-up
// turned the writer off; its tests (MDB-F2..F6, MDB-A4, MDB-A7, MDB-L*) inject IOException / IOERR / BUSY only — the
// environment and busy classes — so their expectations stand as they were.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

public static class MemFailTests
{
    private const string World = MemDbTests.World;
    private static void C(bool ok, string what) => Program.Check(ok, what);
    private static AISqlite Ro(string path) => AISqlite.Open(path, create: false, readOnly: true);
    private static long N(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.ScalarLong(sql, -1, a); }
    private static string S(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.Scalar(sql, a); }
    private static AIMemWriter W(string path) => new AIMemWriter(path, World) { RetryDelaysMs = new[] { 20 }, BusyMs = 50, UnknownDelaysMs = new[] { 20 } };
    private static string NewDb() => AIMemDb.PathFor(Path.Combine(MemDbTests.TempRoot(), "AIPlayers"), World);
    private static bool Until(Func<bool> f, int ms = 5000) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < ms) { if (f()) return true; Thread.Sleep(5); } return f(); }
    private static void Tick(AIMemFeed f, int i) => f.ExpEvent(i, "s", i, 0, "tick", null, null, "game", "{}");

    public static void Run() { Classes(); DataRejected(); InvalidRejected(); UnknownOnce(); UnknownEverywhere(); UnknownNoTestWrite(); Environment(); QueueCap(); QueueCapRecords(); QueueCapWhileApplying(); RejectWriteFails(); }

    // MDB-S4-12: the classes by the base result code (787 SQLITE_CONSTRAINT_FOREIGNKEY is a constraint)
    private static void Classes()
    {
        AIMemWriter.FailClass K(int code) => AIMemWriter.Classify(new AISqliteException(code, "t"));
        bool ok = K(19) == AIMemWriter.FailClass.Data && K(787) == AIMemWriter.FailClass.Data && K(275) == AIMemWriter.FailClass.Data && K(1299) == AIMemWriter.FailClass.Data
          && K(20) == AIMemWriter.FailClass.Data && K(25) == AIMemWriter.FailClass.Data && K(18) == AIMemWriter.FailClass.Data
          && K(5) == AIMemWriter.FailClass.Busy && K(517) == AIMemWriter.FailClass.Busy && K(6) == AIMemWriter.FailClass.Busy && K(262) == AIMemWriter.FailClass.Busy
          && K(10) == AIMemWriter.FailClass.Environment && K(778) == AIMemWriter.FailClass.Environment && K(13) == AIMemWriter.FailClass.Environment && K(14) == AIMemWriter.FailClass.Environment
          && K(8) == AIMemWriter.FailClass.Environment && K(3) == AIMemWriter.FailClass.Environment
          && K(1) == AIMemWriter.FailClass.Unknown && K(11) == AIMemWriter.FailClass.Unknown && K(7) == AIMemWriter.FailClass.Unknown
          && AIMemWriter.Classify(new IOException("x")) == AIMemWriter.FailClass.Environment && AIMemWriter.Classify(new UnauthorizedAccessException("x")) == AIMemWriter.FailClass.Environment
          && AIMemWriter.Classify(new AIMemInvalid("x")) == AIMemWriter.FailClass.Data && AIMemWriter.Classify(new InvalidOperationException("x")) == AIMemWriter.FailClass.Unknown;
        C(ok, "MDB-S4-12 the classes by Code & 0xff: CONSTRAINT (19, 275 CHECK, 787 FOREIGNKEY, 1299 NOTNULL) / MISMATCH / RANGE / TOOBIG and AIMemInvalid data; BUSY / LOCKED (517, 262) busy; IOERR (778) / FULL / CANTOPEN / READONLY / PERM and IO exceptions environment; ERROR / CORRUPT / NOMEM and others unknown");
    }

    // MDB-S4-13 (3.1b '적용 중 결정적 실패'): a CHECK / foreign key failure in the apply: tried once more, then rejected (reason
    // apply:19:…), the next batch committed — not the writer turned off after the give-up (3a8e0803 did that)
    private static void DataRejected()
    {
        string db = NewDb(); var w = W(db); var f = new AIMemFeed(w, "claude");
        Tick(f, 1); w.Flush(5000);
        int tries = 0;
        w.BeforeCommit = b => { if (b.SourceSeq == 2) { Interlocked.Increment(ref tries); throw new AISqliteException(Volatile.Read(ref tries) == 1 ? 275 : 787, "test: constraint failed"); } };
        Tick(f, 2); Tick(f, 3);
        var notes = new List<string>();
        C(w.Flush(5000) && Volatile.Read(ref tries) == 2 && w.Failures == 2 && w.Rejected == 1 && w.Committed == 3 && !w.Off && w.FailedBatch == null,
            $"MDB-S4-13 a constraint failure (CHECK, then FOREIGNKEY: the same base code 19): tried once more, then rejected; the next batch committed, the writer on ({w.StatusLine()})");
        C(S(db, "SELECT status || ' ' || reason FROM write_batches WHERE source_seq = 2") == "rejected apply:19:sqlite 787: test: constraint failed" && N(db, "SELECT COUNT(*) FROM events WHERE source_event_id = 2") == 0
          && N(db, "SELECT COUNT(*) FROM events WHERE source_event_id = 3") == 1 && N(db, "SELECT committed_sequence FROM database_meta") == 3,
            $"MDB-S4-13 … its write_batches row: rejected, reason apply:<code>:<message>; no row of it; its number used ({S(db, "SELECT reason FROM write_batches WHERE source_seq = 2")})");
        var acks = new List<AIMemAck>(); w.Pump(notes.Add, acks.Add);
        C(notes.Exists(l => l.Contains("given up after 2 failed attempt(s): resolved as rejected")) && acks.Exists(a => a.SourceSeq == 2 && a.Rejected != null && a.Committed == 2) && w.ContiguousOk == 1 && w.Resolved == 3,
            "MDB-S4-13 … said (given up, resolved as rejected), its ACK Rejected (the mod's 'NOT stored'), ContiguousOk stops below it, Resolved goes on");
        w.Stop(2000);
    }

    // MDB-S4-14: the writer's own rule failure (AIMemInvalid: a record type the apply does not know) is a data failure too
    private static void InvalidRejected()
    {
        string db = NewDb(); var w = W(db); var f = new AIMemFeed(w, "claude");
        var b = new AIMemBatch("claude", "test"); b.Add(new Strange());
        w.Post(b); Tick(f, 1);
        C(w.Flush(5000) && w.Failures == 2 && w.Rejected == 1 && (w.LastRejected ?? "").StartsWith("apply:AIMemInvalid:unknown record Strange") && w.Committed == 2 && !w.Off,
            $"MDB-S4-14 an AIMemInvalid (unknown record): tried once more, rejected, the next batch committed ({w.LastRejected})");
        w.Stop(2000);
    }
    private sealed class Strange : AIMemRec { public override string Tag => "zz"; public override void Canon(System.Text.StringBuilder sb) => sb.Append("zz"); }

    // MDB-S4-15 (3.1b '모르는 실패'): an unknown failure of one batch: UnknownTries tries, a test write, rejected; the next
    // batch committed
    private static void UnknownOnce()
    {
        string db = NewDb(); var w = W(db); var f = new AIMemFeed(w, "claude");
        Tick(f, 1); w.Flush(5000);
        int tries = 0;
        w.BeforeCommit = b => { if (b.SourceSeq == 2) { Interlocked.Increment(ref tries); throw new InvalidOperationException("test: something unknown"); } };
        Tick(f, 2); Tick(f, 3);
        C(w.Flush(5000) && Volatile.Read(ref tries) == w.UnknownTries && w.Rejected == 1 && w.Committed == 3 && !w.Off
          && (w.LastRejected ?? "").StartsWith("apply:InvalidOperationException:test: something unknown") && w.LastRejected.Contains("a test write went through"),
            $"MDB-S4-15 an unknown failure of one batch: {w.UnknownTries} tries ({Volatile.Read(ref tries)}), the test write goes through, rejected; the next batch committed ({w.LastRejected})");
        // after a commit the next unknown failure is again one batch's (rejected, not the writer off)
        Volatile.Write(ref tries, 0);
        w.BeforeCommit = b => { if (b.SourceSeq == 4) { Interlocked.Increment(ref tries); throw new InvalidOperationException("test: something unknown"); } };
        Tick(f, 4); Tick(f, 5);
        C(w.Flush(5000) && w.Rejected == 2 && w.Committed == 5 && !w.Off, $"MDB-S4-15 the same failure later, after a commit between: rejected again (one batch's), the writer on ({w.StatusLine()})");
        w.Stop(2000);
    }

    // MDB-S4-16: the same unknown failure on every batch: the first rejected, the second turns the writer off (one rejection)
    private static void UnknownEverywhere()
    {
        string db = NewDb(); var w = W(db); var f = new AIMemFeed(w, "claude");
        Tick(f, 1); w.Flush(5000);
        int tries = 0;
        w.BeforeCommit = b => { Interlocked.Increment(ref tries); throw new InvalidOperationException("test: the writer is broken"); };
        Tick(f, 2); Tick(f, 3); Tick(f, 4);
        bool off = Until(() => w.Off);
        var notes = new List<string>(); w.Pump(notes.Add);
        C(off && w.Rejected == 1 && Volatile.Read(ref tries) == w.UnknownTries + 1 && w.Committed == 2 && w.Dropped == 2 && (w.Refused ?? "").Contains("same unknown failure on the next batch")
          && notes.Exists(l => l.Contains("GAVE UP") && l.Contains("not of one batch")),
            $"MDB-S4-16 every batch fails the same unknown way: the first rejected after its tries, the second's first failure turns the writer off (1 rejection, the rest dropped) ({w.Refused})");
        w.Stop(2000);
    }

    // MDB-S4-17: an unknown failure while the database takes no test write (TestWriteFault stands for one that failed): not
    // rejected — an environment failure, tried again; once the test write goes through (the failure stays) it is rejected
    private static void UnknownNoTestWrite()
    {
        string db = NewDb(); var w = W(db); var f = new AIMemFeed(w, "claude");
        Tick(f, 1); w.Flush(5000);
        w.BeforeCommit = b => { if (b.SourceSeq == 2) throw new InvalidOperationException("test: unknown, no test write"); };
        int probes = 0;
        w.TestWriteFault = () => Interlocked.Increment(ref probes) <= 2 ? "test: the database takes no write" : null;
        Tick(f, 2); Tick(f, 3);
        C(w.Flush(5000) && Volatile.Read(ref probes) == 3 && w.Rejected == 1 && w.Committed == 3 && !w.Off && w.FailedAttempts == 0,
            $"MDB-S4-17 the test write fails twice: not rejected, tried again; the third goes through: rejected, the next batch committed ({w.StatusLine()})");
        var notes = new List<string>(); w.Pump(notes.Add);
        C(notes.FindAll(l => l.Contains("takes no test write")).Count == 2 && w.Failures == w.UnknownTries + 2, $"MDB-S4-17 … each failed test write said ({w.Failures} failures)");
        w.Stop(2000);
    }

    // MDB-S4-18 (3.1b '환경 실패'): READONLY / IOERR are the environment's: retried until GiveUpAttempts AND GiveUpMs, then off
    // (the 3a8e0803 give-up, kept), never rejected
    private static void Environment()
    {
        foreach (int code in new[] { 8, 10, 13 })
        {
            string db = NewDb(); var w = W(db); w.GiveUpAttempts = 6; w.GiveUpMs = 300; var f = new AIMemFeed(w, "claude");
            Tick(f, 1); w.Flush(5000);
            w.BeforeCommit = b => throw new AISqliteException(code, "test: environment");
            Tick(f, 2); Tick(f, 3);
            C(Until(() => w.Off) && w.Rejected == 0 && (w.Refused ?? "").Contains("gave up") && w.Committed == 1 && w.Failures >= 6 && w.Dropped == 2,
                $"MDB-S4-18 SQLite {code}: retried past {w.GiveUpAttempts} tries and {w.GiveUpMs} ms, then the writer off; nothing rejected ({w.Refused})");
            w.Stop(1000);
        }
    }

    // MDB-S4-19 (3.1b '큐 넘침'): the queue past QueueCap batches (the head held by another connection's lock): the writer off
    // for this play, QUEUE FULL said once, everything waiting dropped and counted, later posts dropped (the hooks' Off)
    private static void QueueCap()
    {
        string db = NewDb(); var w = W(db); w.QueueCap = 5; var f = new AIMemFeed(w, "claude");
        Tick(f, 1); w.Flush(5000);
        using (var locker = AISqlite.Open(db, false, busyMs: 0))
        {
            locker.Exec("BEGIN IMMEDIATE");
            for (int i = 2; i <= 6; i++) Tick(f, i);
            C(w.Queued == 5 && !w.Off, $"MDB-S4-19 five batches wait behind the lock (the cap 5 reached, not passed) ({w.StatusLine()})");
            Tick(f, 7);
            // the head may be inside its (busy) try right now: counted when that try ends (Step), so waited for
            C(w.Off && w.Queued == 0 && Until(() => w.Dropped == 6) && (w.Refused ?? "").StartsWith("queue full") && w.Post(new AIMemBatch("claude", "x")) == 0 && w.Dropped == 7,
                $"MDB-S4-19 the sixth: the writer off, the five waiting and it dropped (6), a later post dropped too ({w.Refused})");
            locker.Exec("ROLLBACK");
        }
        var notes = new List<string>(); w.Pump(notes.Add);
        C(notes.FindAll(l => l.Contains("QUEUE FULL")).Count == 1 && w.Flush(2000) && N(db, "SELECT committed_sequence FROM database_meta") == 1,
            $"MDB-S4-19 one QUEUE FULL line; Flush returns at once; the database stays at its last commit ({notes.Find(l => l.Contains("QUEUE FULL"))})");
        w.Stop(2000);
    }

    // MDB-S4-20: the size estimate — QueueCapRecords records waiting
    private static void QueueCapRecords()
    {
        string db = NewDb(); var w = W(db); w.QueueCapRecords = 7; var f = new AIMemFeed(w, "claude");
        Tick(f, 1); w.Flush(5000);
        using (var locker = AISqlite.Open(db, false, busyMs: 0))
        {
            locker.Exec("BEGIN IMMEDIATE");
            f.Cells("seen", new[] { 1, 1 }, 10); f.Cells("seen", new[] { 2, 2 }, 11); f.Cells("seen", new[] { 3, 3 }, 12);   // 2 records each: 6
            bool before = !w.Off && w.Queued == 3;
            f.Cells("seen", new[] { 4, 4 }, 13);   // 8 > 7
            C(before && w.Off && (w.Refused ?? "").Contains("6 records waiting") && Until(() => w.Dropped == 4), $"MDB-S4-20 records past QueueCapRecords: off the same way ({w.Refused})");
            locker.Exec("ROLLBACK");
        }
        w.Stop(2000);
    }

    // MDB-S4-21: the cap passed while the writer is applying the head: that apply ends (its commit kept and acknowledged),
    // the writer is off, nothing after it is written, no fault of the loop
    private static void QueueCapWhileApplying()
    {
        string db = NewDb(); var w = W(db); w.QueueCap = 2; var f = new AIMemFeed(w, "claude");
        var inside = new ManualResetEventSlim(); var go = new ManualResetEventSlim();
        w.BeforeCommit = b => { if (b.SourceSeq == 1) { inside.Set(); go.Wait(5000); } };
        Tick(f, 1);
        inside.Wait(5000);
        Tick(f, 2); Tick(f, 3);   // 1 (applying) + 2 = 3 > 2
        bool off = w.Off;
        go.Set();
        var acks = new List<AIMemAck>();
        C(off && Until(() => { w.Pump(null, acks.Add); return acks.Count == 1; }) && acks[0].SourceSeq == 1 && !w.Dead && N(db, "SELECT committed_sequence FROM database_meta") == 1 && w.Queued == 0 && w.Dropped == 2,
            $"MDB-S4-21 the cap passed during an apply: that batch commits and is acknowledged (not counted as dropped), the two others dropped, the loop not broken ({w.StatusLine()})");
        w.Stop(2000);
    }

    // MDB-S4-22 (review S2): the rejection cannot be written (an I/O error just then): not the writer off at once — the head
    // stays and is tried again (its apply fails, rejected again at once); a write that keeps failing is given up by the same
    // rule as a failed apply (GiveUpAttempts AND GiveUpMs)
    private static void RejectWriteFails()
    {
        string db = NewDb(); var w = W(db); var f = new AIMemFeed(w, "claude");
        Tick(f, 1); w.Flush(5000);
        int applies = 0, rejects = 0;
        w.BeforeCommit = b => { if (b.SourceSeq == 2) { Interlocked.Increment(ref applies); throw new AISqliteException(275, "test: constraint"); } };
        w.BeforeReject = b => { if (Interlocked.Increment(ref rejects) <= 2) throw new IOException("test: the rejection write fails"); };
        Tick(f, 2); Tick(f, 3);
        var notes = new List<string>();
        C(w.Flush(5000) && !w.Off && w.Rejected == 1 && w.Committed == 3 && Volatile.Read(ref rejects) == 3 && Volatile.Read(ref applies) == 4,
            $"MDB-S4-22 the rejection write fails twice: the writer stays on, the head tried again (applies 2 + 1 + 1: each later failure rejected at once), the third write rejects it; the next batch committed ({w.StatusLine()})");
        w.Pump(notes.Add);
        C(notes.FindAll(l => l.Contains("could not be resolved as rejected") && l.Contains("tried again")).Count == 2, "MDB-S4-22 … each failed rejection write said");
        w.Stop(2000);
        string db2 = NewDb(); var w2 = W(db2); w2.GiveUpAttempts = 6; w2.GiveUpMs = 300; var f2 = new AIMemFeed(w2, "claude");
        Tick(f2, 1); w2.Flush(5000);
        w2.BeforeCommit = b => { if (b.SourceSeq == 2) throw new AISqliteException(275, "test: constraint"); };
        w2.BeforeReject = b => throw new IOException("test: the rejection write always fails");
        Tick(f2, 2); Tick(f2, 3);
        C(Until(() => w2.Off) && w2.Rejected == 0 && (w2.Refused ?? "").Contains("gave up") && w2.Committed == 1 && w2.Dropped == 2,
            $"MDB-S4-22 a rejection write that always fails: given up by GiveUpAttempts and GiveUpMs like a failed apply, then off ({w2.Refused})");
        w2.Stop(1000);
    }
}
