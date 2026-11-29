// 기억 SQLite 단계 B0b (2026-11-23; design work/2026-11/2026-11-16-기억조회이전/design.md 12.1, design-v3.md 4.1): the
// writer's end on the game side — Core/AIMemLife.cs (the exit handler once, the stop's status line said directly) and
// AIMemWriter.OnClosedDirect (each closing said, a thread that ends on a fault too) — on real writers and databases under
// %TEMP%\memdb-tests-*. AIMemSql (Unity) runs this same code: Life.Started at the writer's making, StopWriter for a world
// change / the exit, Stop = StopWriter + Unhook for the mod's shutdown; MDB-L5 reads that wiring from its source.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

public static class MemLifeTests
{
    private const string World = MemDbTests.World;
    private static void C(bool ok, string what) => Program.Check(ok, what);
    private static AISqlite Ro(string path) => AISqlite.Open(path, create: false, readOnly: true);
    private static long N(string path, string sql) { using (var c = Ro(path)) return c.ScalarLong(sql, -1); }
    private static bool Until(Func<bool> f, int ms = 5000) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < ms) { if (f()) return true; Thread.Sleep(5); } return f(); }
    private static AIMemWriter W(string path, string world = World, bool sync = false) => new AIMemWriter(path, world, sync) { RetryDelaysMs = new[] { 20 }, BusyMs = 50 };
    private static bool NoSide(string db) => !File.Exists(db + "-wal") && !File.Exists(db + "-shm");

    public static void Run() { QuitOnce(); FaultCloses(); StopCloses(); Wiring(); StopStaysStopped(); ExitWaitBounded(); SlowStop(); }

    // AIMemSql's life as the mod runs it, on a fake Application.quitting: four worlds joined one after another (three world
    // changes), then the exit, raised twice
    private static Action _quitting;
    private static AIMemWriter _cur; private static string _curWorld;
    private static AIMemLife _life;
    private static readonly List<string> _direct = new List<string>(), _log = new List<string>();

    private static void StopWriter(string why)
    {
        var w = _cur; if (w == null) return;
        _life.Stop(w, why, _log.Add, null);
        _cur = null; _curWorld = null;
    }

    private static AIMemWriter Attach(string root, string world)
    {
        if (_cur != null && _curWorld != world) StopWriter("world change");
        if (_cur == null) { _cur = W(AIMemDb.PathFor(root, world), world); _curWorld = world; _life.Started(_cur); }
        return _cur;
    }

    private static void QuitOnce()
    {
        string root = Path.Combine(MemDbTests.TempRoot(), "AIPlayers");
        _quitting = null; _cur = null; _direct.Clear(); _log.Clear();
        int quitCalls = 0;
        _life = new AIMemLife(h => _quitting += h, h => _quitting -= h, () => { quitCalls++; StopWriter("quit"); }, _direct.Add);
        var dbs = new List<string>();
        for (int i = 1; i <= 4; i++)
        {
            string world = "w-life-000" + i;
            var w = Attach(root, world);
            new AIMemFeed(w, "claude").ExpEvent(1, "s" + i, 100 + i, 0, "tick", null, null, "game", "{}");
            dbs.Add(w.Path);
        }
        int handlers = _quitting?.GetInvocationList().Length ?? 0;
        C(_life.Hooks == 1 && handlers == 1, $"MDB-L1 four writers (three world changes): the exit handler registered once ({_life.Hooks} registration(s), {handlers} handler(s) on the event)");
        bool threeStopped = dbs.Take(3).All(d => NoSide(d) && N(d, "SELECT COUNT(*) FROM events") == 1);   // the side files first: a reader opens them
        C(threeStopped && _direct.Count(l => l.StartsWith("MEMSQL: writer stopped (world change): ")) == 3 && _direct.Count(l => l.StartsWith("MEMSQL: connection closed (stop): w-life-")) == 3,
            "MDB-L1 each world change: its event committed, closed (no -wal / -shm), one closed line and one stop line written directly");
        var before = _direct.Count;
        _quitting?.Invoke();
        string last = dbs[3];
        var quitLines = _direct.Skip(before).ToList();
        C(quitCalls == 1 && _cur == null && NoSide(last) && N(last, "SELECT COUNT(*) FROM events") == 1
          && quitLines.Count == 2 && quitLines[0] == "MEMSQL: connection closed (stop): w-life-0004" + Path.DirectorySeparatorChar + "memory.sqlite" && quitLines[1].StartsWith("MEMSQL: writer stopped (quit): epoch "),
            $"MDB-L2 the exit: the handler runs once, the last writer stopped (its event in, checkpointed and closed: no -wal / -shm), the closed line then the stop line [{string.Join(" | ", quitLines)}]");
        before = _direct.Count;
        _quitting?.Invoke();
        C(quitCalls == 2 && _direct.Count == before && _cur == null, "MDB-L2 the exit handler called a second time: nothing (no writer), no line, no throw");
        _life.Unhook(); _life.Unhook();
        C((_quitting?.GetInvocationList().Length ?? 0) == 0 && !_life.Hooked, "MDB-L3 the mod's shutdown takes the handler off (twice: safe)");
        var w5 = Attach(root, "w-life-0005");
        C(_life.Hooks == 2 && (_quitting?.GetInvocationList().Length ?? 0) == 1, "MDB-L3 a writer made after that hooks it again, once");
        StopWriter("test end"); _life.Unhook();
    }

    // design v1 12.1 (나): the writer thread ends on a fault of its loop (a thread abort at the game's exit is one) with no
    // Stop: the connection is still checkpointed and closed (no -wal / -shm) and the closing is said once, directly
    private static void FaultCloses()
    {
        string root = Path.Combine(MemDbTests.TempRoot(), "AIPlayers");
        string db = AIMemDb.PathFor(root, World);
        var lines = new List<string>();
        var life = new AIMemLife(null, null, () => { }, lines.Add);
        var w = W(db); life.Started(w);
        var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");
        C(w.Flush(5000) && w.Committed == 1 && File.Exists(db + "-wal"), "MDB-L4 a writer with its first event committed (WAL open)");
        w.AfterCommit = b => throw new ThreadInterruptedException("test: the thread stopped from outside");
        f.ExpEvent(2, "s", 2, 0, "tick", null, null, "game", "{}");
        bool closed = Until(() => w.Dead && !w.Running && lines.Count >= 1);
        Thread.Sleep(50);
        C(closed && lines.Count == 1 && lines[0] == "MEMSQL: connection closed (dead: ThreadInterruptedException: test: the thread stopped from outside): " + World + Path.DirectorySeparatorChar + "memory.sqlite",
            $"MDB-L4 the loop ends on the fault, no Stop: one closed line, at once, with the reason [{string.Join(" | ", lines)}]");
        C(NoSide(db) && N(db, "SELECT COUNT(*) FROM events") == 2, "MDB-L4 … the WAL checkpointed into the file and closed (no -wal / -shm; both events there: 2 committed before the fault)");
        var note = new List<string>(); w.Pump(note.Add);
        C(note.Exists(l => l.Contains("the writer stopped for this play (ThreadInterruptedException")), "MDB-L4 the writer's own note says it too (for the Pump of a later frame)");
        bool ok = life.Stop(w, "after the fault", null, null, 1000);
        C(lines.Count == 2 && lines[1].StartsWith("MEMSQL: writer stopped (after the fault): ") && lines[1].Contains("DEAD"), $"MDB-L4 a Stop after it: no second closed line, the stop line says DEAD ({(lines.Count > 1 ? lines[1] : "none")})");
        // the test kill (AIMemWriterKilled after the COMMIT: a process dying there) is said too, without the checkpoint
        string db2 = AIMemDb.PathFor(Path.Combine(MemDbTests.TempRoot(), "AIPlayers"), World);
        var lines2 = new List<string>(); var w2 = W(db2); w2.OnClosedDirect = lines2.Add;
        w2.AfterCommit = b => throw new AIMemWriterKilled();
        new AIMemFeed(w2, "claude").ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");
        C(Until(() => lines2.Count == 1 && !w2.Running) && lines2[0] == "killed (test)" && N(db2, "SELECT COUNT(*) FROM events") == 1, $"MDB-L4 the test kill: said once (killed (test)), the commit kept [{string.Join(" | ", lines2)}]");
        w2.Stop(500);
        C(lines2.Count == 1, "MDB-L4 … and its Stop says no second closing");
    }

    // Stop closes once: an async writer (the thread closes it), a sync writer (Stop closes it), a writer that never opened
    // (nothing to close: no line), a callback that throws (ignored)
    private static void StopCloses()
    {
        string db = AIMemDb.PathFor(Path.Combine(MemDbTests.TempRoot(), "AIPlayers"), World);
        var a = new List<string>(); var w = W(db); w.OnClosedDirect = a.Add;
        new AIMemFeed(w, "claude").ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");
        w.Stop(3000); w.Stop(3000);
        C(a.Count == 1 && a[0] == "stop" && NoSide(db), $"MDB-L5 Stop (twice) of a running writer: one closing (stop), no -wal / -shm [{string.Join(" | ", a)}]");
        string db2 = AIMemDb.PathFor(Path.Combine(MemDbTests.TempRoot(), "AIPlayers"), World);
        var b = new List<string>(); var s = W(db2, sync: true); s.OnClosedDirect = b.Add;
        new AIMemFeed(s, "claude").ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");
        s.Stop(1000);
        C(b.Count == 1 && b[0] == "stop" && NoSide(db2) && N(db2, "SELECT COUNT(*) FROM events") == 1, "MDB-L5 a sync writer (no thread): Stop closes it, one line");
        var c = new List<string>(); var never = W(Path.Combine(MemDbTests.TempRoot(), "none", "memory.sqlite")); never.OnClosedDirect = c.Add;
        never.Stop(500);
        var t = W(AIMemDb.PathFor(Path.Combine(MemDbTests.TempRoot(), "AIPlayers"), World)); t.OnClosedDirect = _ => throw new IOException("test: log gone");
        new AIMemFeed(t, "claude").ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");
        bool stopped = t.Stop(3000);
        C(c.Count == 0 && stopped && !t.Running, "MDB-L5 a writer that never opened: no closing line; a closing callback that throws: ignored, the stop finishes");
    }

    // the mod's wiring of the same code (AIMemSql.cs, AIRecords.cs, AIExperience.cs, AIPlayerSpikeMod.cs), read from the sources.
    // Review S5: compared as code (SrcCode: comments out, every whitespace out), so line ends, indents and comments do not count
    private static void Wiring()
    {
        string sql = SrcCode.Read("AIMemSql.cs"), rec = SrcCode.Read("AIRecords.cs"), exp = SrcCode.Read("AIExperience.cs"), mod = SrcCode.Read("AIPlayerSpikeMod.cs");
        int make = SrcCode.At(sql, "_writer = new AIMemWriter("), started = SrcCode.At(sql, "Life.Started(_writer);");
        C(make > 0 && started > make && started - make < 300 && SrcCode.Has(sql, "if (_writer != null && _world != world) StopWriter(\"world change\");") && !SrcCode.Has(sql, "Stop(\"world change\")")
          && SrcCode.Has(sql, "Application.quitting += h, h => Application.quitting -= h, QuitStop, Direct")
          && SrcCode.Has(sql, "private static void QuitStop() { try { StopWriter(\"quit\", QuitFlushMs, QuitJoinMs); } catch { } }") && SrcCode.Has(sql, "QuitFlushMs = 300, QuitJoinMs = 300;")
          && SrcCode.Has(sql, "public static void Stop(string why) { StopWriter(why); _life?.Unhook(); }") && SrcCode.Has(sql, "Life.Stop(w, why, l => AIPlayerSpikeMod.Log(l), AckSay, timeoutMs, joinMs);")   /* chatinc: a stop posts no next talk chunk (AckSay) */,
            "MDB-L6 AIMemSql: Life.Started right after the writer is made; a world change stops the writer and keeps the handler; the exit handler stops it with short waits (300 / 300 ms); the mod's Stop (shutdown) stops it and takes the handler off");
        int recWriter = SrcCode.At(exp, "Writer = AIRecords.Writer"), attach = SrcCode.At(exp, "AIMemSql.Attach(");
        C(SrcCode.Has(rec, "Application.quitting += () => Flush(\"quit\", 3000);") && SrcCode.Has(rec, "AIMemSql.Stop(why);") && recWriter > 0 && attach > recWriter,
            "MDB-L6 AIRecords' exit flush is registered first (its Writer is read before the attach), so at the exit the queue is flushed, then the writer stopped");
        C(SrcCode.Has(mod, "internal static void LogDirect(float t, string msg)") && SrcCode.Has(mod, "if (!_quitting) LogQ.Flush(200); LogQ.WriteDirect(AILogQueue.KLog, $\"[AIPlayerSpike] t={t:F1} {msg}\")"),
            "MDB-L6 the direct lines go past the log queue (LogQ.WriteDirect) with the usual prefix; no extra wait once quitting");
        C(SrcCode.Has("a  =\r\n b; // x \"//\"\n c", "a = b; c") && !SrcCode.Has("a = b; // c", "a = b; c") && SrcCode.Has("s = \"x // y\";", "s = \"x // y\";"),
            "MDB-L6 SrcCode: line ends, spaces and comments do not count; text in quotes stays");
    }

    // Review S2: a stopped writer stays stopped — a second Stop or a Flush after it does not start the thread again, writes
    // nothing of what was lost and says no second closing
    private static void StopStaysStopped()
    {
        string db = AIMemDb.PathFor(Path.Combine(MemDbTests.TempRoot(), "AIPlayers"), World);
        var closed = new List<string>(); var notes = new List<string>();
        var w = W(db); w.OnClosedDirect = closed.Add;
        var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}"); w.Flush(5000);
        bool fail = true; w.BeforeCommit = b => { if (System.Threading.Volatile.Read(ref fail)) throw new IOException("test: disk gone"); };
        f.ExpEvent(2, "s", 2, 0, "tick", null, null, "game", "{}");
        Until(() => w.FailedAttempts >= 2);
        bool ok1 = w.Stop(300); w.Pump(notes.Add);
        C(!ok1 && !w.Running && w.Queued == 0 && w.Dropped == 1 && closed.Count == 1 && notes.Exists(l => l.Contains("they are lost")),
            $"MDB-L7 Stop with a failing head: not flushed, the thread ended, the lost batch dropped (counted), one closing ({w.StatusLine()})");
        System.Threading.Volatile.Write(ref fail, false);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        bool fl = w.Flush(5000); bool ok2 = w.Stop(3000);
        C(fl && ok2 && sw.ElapsedMilliseconds < 500 && !w.Running && w.Committed == 1 && closed.Count == 1 && w.Post(new AIMemBatch("claude", "x")) == 0,
            $"MDB-L7 then (the failure gone) a Flush and a second Stop: return at once, no thread again, nothing committed (1), no second closing ({sw.ElapsedMilliseconds} ms)");
        C(NoSide(db) && N(db, "SELECT COUNT(*) FROM events") == 1, "MDB-L7 … the database stays at the first event, closed (no -wal / -shm)");
        string db2 = AIMemDb.PathFor(Path.Combine(MemDbTests.TempRoot(), "AIPlayers"), World);
        var s = new AIMemWriter(db2, World, true); var c2 = new List<string>(); s.OnClosedDirect = c2.Add;
        new AIMemFeed(s, "claude").ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}");
        s.Stop(1000); s.Stop(1000); bool sf = s.Flush(100);
        C(sf && c2.Count == 1 && N(db2, "SELECT COUNT(*) FROM events") == 1, "MDB-L7 a sync writer: Stop twice and a Flush after it: one closing, nothing more");
    }

    // Review S1: the game's exit with a head that keeps failing — AIRecords' quit flush (3 s) then QuitStop's short stop
    // (300 / 300 ms): the stop adds well under a second, not another 3 s + 1 s
    private static void ExitWaitBounded()
    {
        string db = AIMemDb.PathFor(Path.Combine(MemDbTests.TempRoot(), "AIPlayers"), World);
        var lines = new List<string>();
        var life = new AIMemLife(null, null, () => { }, lines.Add);
        var w = W(db); life.Started(w);
        var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}"); w.Flush(5000);
        w.BeforeCommit = b => throw new IOException("test: disk gone");
        f.ExpEvent(2, "s", 2, 0, "tick", null, null, "game", "{}");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        bool flushed = w.Flush(3000);   // AIRecords: Application.quitting += () => Flush("quit", 3000) → AIMemSql.Flush
        long flushMs = sw.ElapsedMilliseconds;
        life.Stop(w, "quit", null, null, 300, 300);   // AIMemSql.QuitStop
        long stopMs = sw.ElapsedMilliseconds - flushMs;
        C(!flushed && flushMs >= 2900 && stopMs < 800 && !w.Running && lines.Count == 2 && lines[1].StartsWith("MEMSQL: writer stopped (quit): ") && !lines[1].Contains("still writing"),
            $"MDB-L8 the exit with a failing head: the quit flush {flushMs} ms, then the stop {stopMs} ms (under 0.8 s), closed and said [{string.Join(" | ", lines)}]");
    }

    // Review S3: a stop whose thread outlives the join (an apply slower than it): the stop line says the thread is still
    // writing, and the closed line follows when it ends (the order of the two lines is then the other way round)
    private static void SlowStop()
    {
        string db = AIMemDb.PathFor(Path.Combine(MemDbTests.TempRoot(), "AIPlayers"), World);
        var lines = new List<string>();
        var life = new AIMemLife(null, null, () => { }, l => { lock (lines) lines.Add(l); });
        var w = W(db); life.Started(w);
        var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1, 0, "tick", null, null, "game", "{}"); w.Flush(5000);
        w.BeforeCommit = b => System.Threading.Thread.Sleep(1200);
        f.ExpEvent(2, "s", 2, 0, "tick", null, null, "game", "{}");
        Until(() => w.Queued == 1 && w.Committed == 1, 500);
        life.Stop(w, "world change", null, null, 100, 200);
        string first; lock (lines) first = lines.Count > 0 ? lines[0] : "";
        bool after = Until(() => { lock (lines) return lines.Count == 2; }, 5000);
        string second; lock (lines) second = lines.Count > 1 ? lines[1] : "";
        C(first.StartsWith("MEMSQL: writer stopped (world change): ") && first.Contains("still writing") && after && second.StartsWith("MEMSQL: connection closed (stop): ") && !w.Running && NoSide(db) && N(db, "SELECT COUNT(*) FROM events") == 2,
            $"MDB-L9 a stop whose thread outlives the join: the stop line says it is still writing; the closed line follows when the slow batch is in [{first} | {second}]");
    }
}

// Review S5 (2026-11-23): source text compared as code — line ends, spaces and // comments do not count (text in quotes
// stays as it is), so a re-indent or a comment does not break a wiring check
internal static class SrcCode
{
    public static string Scripts => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts"));
    public static string Read(string file) { try { return Squash(File.ReadAllText(Path.Combine(Scripts, file))); } catch { return ""; } }

    public static string Squash(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        bool str = false, chr = false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (str || chr)
            {
                sb.Append(c);
                if (c == '\\' && i + 1 < s.Length) { sb.Append(s[++i]); continue; }
                if (str && c == '"') str = false; else if (chr && c == '\'') chr = false;
                continue;
            }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; continue; }
            if (c == '"') str = true; else if (c == '\'') chr = true;
            if (!char.IsWhiteSpace(c)) sb.Append(c);
        }
        return sb.ToString();
    }

    // code (already squashed by Read, or raw) contains the needle, both squashed
    public static bool Has(string code, string needle) => Squash(code).Contains(Squash(needle));
    public static int At(string code, string needle, int from = 0) => Squash(code).IndexOf(Squash(needle), from, StringComparison.Ordinal);
    public static int Count(string code, string needle) { string c = Squash(code), n = Squash(needle); int k = 0, i = 0; while ((i = c.IndexOf(n, i, StringComparison.Ordinal)) >= 0) { k++; i += n.Length; } return k; }
}
