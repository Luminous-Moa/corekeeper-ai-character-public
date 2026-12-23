// 기억 SQLite 단계 B1 (2026-11-23; design work/2026-11/2026-11-16-기억조회이전/design.md 4.1 and D3, design-v3.md 4.1 and
// 7 U2): Load's session_start replayed to the database after the attach (ExpRecorder.ReplayLoadStart → IExpSink.LoadStart →
// AIMemFeed), on real recorders, writers and databases under %TEMP%\memdb-tests-*.
// The bridge's completeness checks of design v1 4.4 (pre_b1, gap, stale) are not written yet (B8); Check below writes their
// rules down so these tests can say what the database of each case would give them:
//   pre_b1: the member's first exp event (commit order) is a session_start
//   gap:    each exp event's id is the one before + 1; allowed: a new session's first event (its session_start) at + 2 (the
//           LoadClose the database did not take: IfRunOpen); never back
//   stale:  the database's last id D below the file's last id F → stale:<F-D>
// U2 (design-v3 7): does the session_end of a leave reach the database before the writer stops? MDB-S5 makes both orders
// and MDB-S6 reads the mod's order from the sources.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class MemSessionTests
{
    private const string World = MemDbTests.World;
    private static void C(bool ok, string what) => Program.Check(ok, what);
    private static AISqlite Ro(string path) => AISqlite.Open(path, create: false, readOnly: true);
    private static long N(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.ScalarLong(sql, -1, a); }
    private static AIMemWriter W(string path) => new AIMemWriter(path, World) { RetryDelaysMs = new[] { 20 }, BusyMs = 50 };

    public static void Run() { Replayed(); OffSameFiles(); Rejoins(); AfterLoadClose(); SessionEndOrder(); Unparsed(); ModOrder(); }

    private static long _clock = 5000;
    private static ExpRecorder Rec(string dir) { var r = new ExpRecorder(dir, World, "claude") { Clock = () => _clock++, ClockText = () => "2026-11-23T12:00:00+09:00" }; r.Load(); return r; }

    // AIExperience.Rec's order: Load, the attach (AIMemSql.Attach → feed.Session), ReplayLoadClose, ReplayLoadStart
    private static ExpRecorder Join(string dir, AIMemWriter w)
    {
        var r = Rec(dir);
        if (w != null)
        {
            var f = new AIMemFeed(w, "claude"); r.MemSink = f;
            f.Session(r.Sess, _clock, r.Play);
            r.ReplayLoadClose(); r.ReplayLoadStart();
        }
        return r;
    }

    private static List<Dictionary<string, object>> Lines(string dir)
        => File.ReadAllLines(Path.Combine(dir, "events.jsonl")).Where(l => l.Length > 2).Select(l => ExpJson.Parse(l) as Dictionary<string, object>).ToList();

    private static List<string[]> Rows(string db)
    {
        using (var c = Ro(db))
            return c.Rows("SELECT source_event_id, kind, session_id, occurred_utc, play, payload_json, src, run_id FROM events WHERE member_id = 'claude' AND source = 'exp' ORDER BY committed_sequence, event_id");
    }

    // design v1 4.4 as the bridge will check it (see the header); fileLast: the file's last event id (F)
    public static string Check(string db, long fileLast)
    {
        var rows = Rows(db);
        if (rows.Count == 0) return "no_member";
        if (rows[0][1] != "session_start") return "incomplete:pre_b1";
        for (int i = 1; i < rows.Count; i++)
        {
            long prev = long.Parse(rows[i - 1][0]), id = long.Parse(rows[i][0]);
            if (id == prev + 1) continue;
            if (id == prev + 2 && rows[i][1] == "session_start" && rows[i][2] != rows[i - 1][2]) continue;   // the LoadClose not taken
            return "incomplete:gap@" + id;
        }
        long d = long.Parse(rows[rows.Count - 1][0]);
        return d < fileLast ? "stale:" + (fileLast - d) : "ok";
    }

    private static long LastId(string dir) => Lines(dir).Max(e => ExpJson.GetL(e, "id"));

    private static void Script(ExpRecorder r)
    {
        var tok = new object();
        r.GoalStart(tok, null, "gather:Wood", "gather", "Wood", 5, "host", new ExpCond { cell = "0,0", area = "Dirt" });
        r.Event("chat", null, new List<string> { "player:호스트" }, "host", "{\"text\":\"나무\"}");
        r.GoalEnd(tok, "나무 5개", "completed", "", 5, new ExpCond());
    }

    // after the attach: one session_start row with the line's id, session, t and play, d {"play":…} only; first in the database
    private static void Replayed()
    {
        string root = MemDbTests.TempRoot(), dir = Path.Combine(root, "c"), db = AIMemDb.PathFor(Path.Combine(root, "AIPlayers"), World);
        var w = W(db);
        var r = Join(dir, w); Script(r);
        C(w.Flush(5000), "MDB-S1 flushed");
        var line = Lines(dir).Single(e => ExpJson.GetS(e, "kind") == "session_start");
        var rows = Rows(db); var st = rows.Where(x => x[1] == "session_start").ToList();
        var d = ExpJson.GetO(line, "d");
        C(st.Count == 1 && st[0][0] == ExpJson.GetL(line, "id").ToString() && st[0][2] == ExpJson.GetS(line, "sess") && st[0][3] == ExpJson.GetL(line, "t").ToString()
          && Math.Abs(double.Parse(st[0][4], System.Globalization.CultureInfo.InvariantCulture) - ExpJson.GetD(line, "play")) < 1e-9 && st[0][6] == "game" && st[0][7] == null,
            $"MDB-S1 one session_start row after the attach, with the line's id, sess, t, play (src game, no run) [{string.Join(",", st.FirstOrDefault() ?? new string[0])}]");
        C(st.Count == 1 && st[0][5] == "{\"play\":" + ExpJson.N(ExpJson.GetD(d, "play")) + "}" && d.ContainsKey("goal_runs") && d.ContainsKey("repaired"),
            $"MDB-S1 D3: d is {{\"play\":…}} only (the line's goal_runs and repaired left out) ({(st.Count > 0 ? st[0][5] : "none")})");
        C(N(db, "SELECT COUNT(*) FROM event_entities ee JOIN events e ON e.event_id = ee.event_id WHERE e.kind = 'session_start'") == 0 && r.LoadStarted == null,
            "MDB-S1 no ents (the line has none); given once (LoadStarted taken)");
        C(Check(db, LastId(dir)) == "ok" && rows[0][1] == "session_start" && rows.Count == Lines(dir).Count, $"MDB-S1 the database starts with it and mirrors the file: pre_b1, gap, stale all pass ({Check(db, LastId(dir))})");
        w.Stop(2000);
    }

    // the switch off (no sink): ReplayLoadStart does nothing, the files are the bytes they were; with the sink the files
    // are the same bytes too
    private static void OffSameFiles()
    {
        string root = MemDbTests.TempRoot();
        string a = Path.Combine(root, "a"), b = Path.Combine(root, "b"), c = Path.Combine(root, "c");
        long t0 = _clock;
        _clock = t0; var ra = Rec(a); Script(ra);                                   // as before B1: no replay call
        _clock = t0; var rb = Rec(b); rb.ReplayLoadClose(); rb.ReplayLoadStart(); Script(rb);   // B1, switch off
        string db = AIMemDb.PathFor(Path.Combine(root, "AIPlayers"), World); var w = W(db);
        _clock = t0; var rc = Rec(c); var f = new AIMemFeed(w, "claude"); rc.MemSink = f; f.Session(rc.Sess, 1, rc.Play); rc.ReplayLoadClose(); rc.ReplayLoadStart(); Script(rc);   // B1, switch on
        w.Flush(5000);
        string Read(string dir, ExpRecorder r, string n) => File.ReadAllText(Path.Combine(dir, n)).Replace(r.Sess, "S");
        bool same = new[] { "events.jsonl", "goals.jsonl", "exp_state.json" }.All(n => Read(a, ra, n) == Read(b, rb, n) && Read(a, ra, n) == Read(c, rc, n));
        C(same && rb.MemSink == null && rb.LoadStarted == null, "MDB-S2 events.jsonl, goals.jsonl, exp_state.json: the same bytes without the replay, with it and the switch off, and with the switch on");
        C(Directory.GetFiles(root, "*.sqlite", SearchOption.AllDirectories).Length == 1 && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'session_start'") == 1, "MDB-S2 only the switch-on run made a database (one session_start in it)");
        w.Stop(2000);
    }

    // a join again (a new Load of the same folder) gives one more; the leave's session_end between (the mod's order: before
    // the writer stops); a restarted writer (a new epoch) too
    private static void Rejoins()
    {
        string root = MemDbTests.TempRoot(), dir = Path.Combine(root, "c"), db = AIMemDb.PathFor(Path.Combine(root, "AIPlayers"), World);
        var w = W(db);
        for (int i = 0; i < 3; i++)
        {
            var r = Join(dir, w); Script(r);
            r.Event("session_end", null, null, "game", "{\"reason\":\"left\"}");
            w.Flush(5000);
            if (i == 1) { w.Stop(2000); w = W(db); }   // the game closed and started again: a new writer, the same database
        }
        var starts = Lines(dir).Where(e => ExpJson.GetS(e, "kind") == "session_start").Select(e => ExpJson.GetL(e, "id").ToString()).ToList();
        var rows = Rows(db).Where(x => x[1] == "session_start").Select(x => x[0]).ToList();
        C(starts.Count == 3 && rows.SequenceEqual(starts) && N(db, "SELECT COUNT(DISTINCT session_id) FROM events WHERE kind = 'session_start'") == 3,
            $"MDB-S3 three joins (one with a restarted writer): three session_start rows, the lines' ids ({string.Join(",", rows)}), three sessions");
        C(Check(db, LastId(dir)) == "ok" && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'session_end'") == 3,
            $"MDB-S3 each leave's session_end in, then the next session_start at + 1: no gap, not stale ({Check(db, LastId(dir))})");
        w.Stop(2000);
    }

    // a run left open by a crash: Load ends it (goal_end, id k) and then writes session_start (k + 1). The database takes the
    // end only when it has the run open (IfRunOpen); either way the order is the file's and the check passes
    private static void AfterLoadClose()
    {
        string root = MemDbTests.TempRoot(), dir = Path.Combine(root, "c"), db = AIMemDb.PathFor(Path.Combine(root, "AIPlayers"), World);
        var w = W(db);
        var r1 = Join(dir, w);
        r1.GoalStart(new object(), null, "gather:Wood", "gather", "Wood", 5, "host", new ExpCond());   // the crash: no end, no session_end
        w.Flush(5000);
        var r2 = Join(dir, w); w.Flush(5000);
        var tail = Rows(db).Skip(2).Select(x => x[1] + ":" + x[0]).ToList();
        var lines = Lines(dir).Skip(2).Select(e => ExpJson.GetS(e, "kind") + ":" + ExpJson.GetL(e, "id")).ToList();
        C(tail.SequenceEqual(lines) && tail.Count == 2 && tail[0].StartsWith("goal_end:") && tail[1].StartsWith("session_start:") && Check(db, LastId(dir)) == "ok",
            $"MDB-S4 a run the database has open: Load's unknown end and then session_start, in the file's order ({string.Join(" ", tail)}); the check passes");
        w.Stop(2000);
        // the run started while the database was not attached (an older play without the switch): the end stays out, the
        // database's first event is the session_start
        string root2 = MemDbTests.TempRoot(), dir2 = Path.Combine(root2, "c"), db2 = AIMemDb.PathFor(Path.Combine(root2, "AIPlayers"), World);
        var old = Join(dir2, null); old.GoalStart(new object(), null, "gather:Wood", "gather", "Wood", 5, "host", new ExpCond());
        var w2 = W(db2); Join(dir2, w2); w2.Flush(5000);
        var rows2 = Rows(db2);
        C(rows2.Count == 1 && rows2[0][1] == "session_start" && Check(db2, LastId(dir2)) == "ok", $"MDB-S4 a run the database never saw: its end stays out, session_start is the first event (pre_b1 passes; {Check(db2, LastId(dir2))})");
        w2.Stop(2000);
    }

    // U2: the leave's session_end and the writer's stop, both orders
    private static void SessionEndOrder()
    {
        // (a) the mod's order (MDB-S6): session_end posted, the records flushed, the writer stopped later (world change / exit)
        string root = MemDbTests.TempRoot(), dir = Path.Combine(root, "c"), db = AIMemDb.PathFor(Path.Combine(root, "AIPlayers"), World);
        var w = W(db);
        var r = Join(dir, w); Script(r);
        r.Event("session_end", null, null, "game", "{\"reason\":\"left the hosted game\"}");
        w.Flush(5000); w.Stop(2000);
        string a1 = Check(db, LastId(dir));
        var w2 = W(db); Join(dir, w2); w2.Flush(5000);
        string a2 = Check(db, LastId(dir));
        C(a1 == "ok" && a2 == "ok" && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'session_end'") == 1,
            $"MDB-S5 (a) session_end before the stop: in the database; gap 0 and not stale before the next join ({a1}) and after it ({a2})");
        w2.Stop(2000);

        // (b) the other order: the writer stopped first, session_end posted after → dropped (not in the database)
        string rootB = MemDbTests.TempRoot(), dirB = Path.Combine(rootB, "c"), dbB = AIMemDb.PathFor(Path.Combine(rootB, "AIPlayers"), World);
        var wb = W(dbB);
        var rb = Join(dirB, wb); Script(rb);
        wb.Flush(5000); wb.Stop(2000);
        rb.Event("session_end", null, null, "game", "{\"reason\":\"quit\"}");
        string b1 = Check(dbB, LastId(dirB));
        C(wb.Dropped == 1 && N(dbB, "SELECT COUNT(*) FROM events WHERE kind = 'session_end'") == 0 && b1 == "stale:1",
            $"MDB-S5 (b) session_end after the stop: dropped (counted), the file has it; before the next join gap 0 but stale:1 ({b1}) — that decision is answered from the file");
        var wb2 = W(dbB); Join(dirB, wb2); wb2.Flush(5000);
        string b2 = Check(dbB, LastId(dirB));
        var ids = Rows(dbB).Select(x => long.Parse(x[0])).ToList();
        C(b2 == "ok" && ids[ids.Count - 1] == ids[ids.Count - 2] + 2 && N(dbB, "SELECT COUNT(*) FROM events WHERE kind = 'session_end'") == 0,
            $"MDB-S5 (b) after the next join: its session_start at + 2 passes as 'the LoadClose not taken' (gap 0, not stale: {b2}); the one session_end stays missing from the database for good");
        wb2.Stop(2000);
        // (b') with one more line missing before it (+ 3) the check does see a gap
        string rootC = MemDbTests.TempRoot(), dirC = Path.Combine(rootC, "c"), dbC = AIMemDb.PathFor(Path.Combine(rootC, "AIPlayers"), World);
        var wc = W(dbC); var rc = Join(dirC, wc); wc.Flush(5000); wc.Stop(2000);
        rc.Event("chat", null, null, "host", "{\"text\":\"늦은 말\"}"); rc.Event("session_end", null, null, "game", "{\"reason\":\"quit\"}");
        var wc2 = W(dbC); Join(dirC, wc2); wc2.Flush(5000);
        string c2 = Check(dbC, LastId(dirC));
        C(c2.StartsWith("incomplete:gap@"), $"MDB-S5 (b') two lines lost after the stop: the next join's session_start at + 3 is a gap ({c2})");
        wc2.Stop(2000);
    }

    // a session_start whose d is not JSON (a NaN play) is kept as unparsed/1 and blocks nothing (the reader leaves such rows
    // out, design v1 4.1, and the bridge's file reading drops the line too)
    private static void Unparsed()
    {
        string root = MemDbTests.TempRoot(), db = AIMemDb.PathFor(Path.Combine(root, "AIPlayers"), World);
        var w = W(db); var f = new AIMemFeed(w, "claude");
        f.Session("s", 1, 0);
        f.LoadStart(1, "s", 1, 0, "{\"play\":" + ExpJson.N(double.NaN) + "}");
        f.ExpEvent(2, "s", 2, 0, "tick", null, null, "game", "{}");
        C(w.Flush(5000) && w.FailedBatch == null && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'tick'") == 1, "MDB-S7 a session_start with a NaN play in d: committed, the next event too");
        using (var c = Ro(db))
            C(c.Scalar("SELECT payload_schema FROM events WHERE kind = 'session_start'") == "unparsed/1" && c.Scalar("SELECT json_extract(payload_json, '$.unparsed') FROM events WHERE kind = 'session_start'") == "{\"play\":NaN}",
                "MDB-S7 … kept as unparsed/1 with the text as it came");
        w.Stop(2000);
    }

    // U2 in the mod: where session_end is written and where the writer stops, read from the sources
    private static void ModOrder()
    {
        // review S5: read as code (SrcCode in MemLifeTests.cs: comments and whitespace do not count)
        string exp = SrcCode.Read("AIExperience.cs"), mod = SrcCode.Read("AIPlayerSpikeMod.cs"), plan = SrcCode.Read("AIPlanner.cs"), rec = SrcCode.Read("AIRecords.cs"), sql = SrcCode.Read("AIMemSql.cs");
        int attach = SrcCode.At(exp, "r.MemSink = AIMemSql.Attach("), close = SrcCode.At(exp, "r.ReplayLoadClose();"), start = SrcCode.At(exp, "r.ReplayLoadStart();");
        C(attach > 0 && close > attach && start == close + SrcCode.Squash("r.ReplayLoadClose();").Length, "MDB-S6 AIExperience.Rec: the attach, ReplayLoadClose, then (the next statement) ReplayLoadStart");
        // the leave: DisposeThinWorld → ResetState → AIPlanner.Reset → AIExperience.OnReset (session_end through the sink) → the records' flush
        int dtw = SrcCode.At(mod, "static void DisposeThinWorld(string reason)");
        int reset = dtw < 0 ? -1 : SrcCode.At(mod, "ResetState(reason);", dtw), flush = reset < 0 ? -1 : SrcCode.At(mod, "else AIRecords.Flush(\"leaving (\" + reason + \")\");", reset);
        int rs = SrcCode.At(mod, "private static void ResetState(");
        C(dtw > 0 && reset > dtw && flush > reset && rs > 0 && SrcCode.At(mod, "AIPlanner.Reset(why);", rs) > rs && SrcCode.Has(plan, "AIExperience.OnReset(why, _reportId, closedIds, joined);")
          && SrcCode.Has(exp, "held.Event(\"session_end\", null, null, \"game\", AIJoinEnd.SessionEndD("),
            "MDB-S6 a leave writes session_end (OnReset, through the recorder and its sink) before the leave's records flush");
        // the writer stops only: at the next world's attach (StopWriter world change), the exit (QuitStop), the mod's
        // shutdown (AIRecords.Stop, after DisposeAll: every member's leave and session_end first) — never in a leave.
        // The calls of StopWriter (not its definition): those three
        int sd = SrcCode.At(mod, "public void Shutdown()");
        int stopCalls = SrcCode.Count(sql, "StopWriter(") - SrcCode.Count(sql, "static void StopWriter(");
        C(sd > 0 && SrcCode.At(mod, "DisposeAll(\"mod shutdown\");", sd) < SrcCode.At(mod, "AIRecords.Stop(\"mod shutdown\");", sd)
          && SrcCode.Count(mod, "AIRecords.Stop(") == 1 && SrcCode.Count(rec, "AIMemSql.Stop(") == 1 && stopCalls == 4
          && SrcCode.Has(sql, "if (_writer != null) StopWriter(\"memsql.off\");")
          && SrcCode.Has(sql, "if (_writer != null && _world != world) StopWriter(\"world change\");") && SrcCode.Has(sql, "StopWriter(\"quit\", QuitFlushMs, QuitJoinMs);") && SrcCode.Has(sql, "{ StopWriter(why); _life?.Unhook(); }")
          && !SrcCode.Has(mod, "AIMemSql.Stop(") && !SrcCode.Has(exp, "AIMemSql.Stop("),
            $"MDB-S6 the writer stops only at the next world's attach, memsql.off attach, the exit and the mod's shutdown (after DisposeAll); a leave only flushes it ({stopCalls} calls)");
    }
}
