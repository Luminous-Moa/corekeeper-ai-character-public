using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text.RegularExpressions;

// 기록쓰기분리 (2026-11-13, work/2026-11/2026-11-13-기록쓰기분리/impl-1.md): the record files written by one writer thread
// (Core/AIRecordWriter.cs) — the order on disk, the events.jsonl rotation on the writer, a report held until its goal end
// is written (AIRecordGate), the flush when leaving / shutting down, the synchronous mode of the tests, and an ExpRecorder
// run through the thread giving the same files as one written at once.
public static class RecWriterTests
{
    static string NewDir(string name)
    {
        string root = Path.Combine(Path.GetTempPath(), "rw-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8)); _roots.Add(root);
        string d = Path.Combine(root, name);
        Directory.CreateDirectory(d);
        return d;
    }

    static void SpinUntil(Func<bool> ok) { long t0 = Environment.TickCount; while (!ok() && Environment.TickCount - t0 < 5000) Thread.Sleep(1); }

    static string[] Lines(string path) => File.Exists(path) ? File.ReadAllLines(path).Where(l => l.Length > 0).ToArray() : new string[0];

    static readonly List<string> _roots = new List<string>();

    public static void Run()
    {
        try { RunAll(); }
        finally { foreach (var r in _roots) try { Directory.Delete(r, true); } catch { } _roots.Clear(); }
    }

    static void RunAll()
    {
        // ---------------------------------------------------------------- RW1 sync mode
        {
            string d = NewDir("sync");
            var w = new AIRecordWriter(true) { RetryDelaysMs = new[] { 5 } };
            string ev = Path.Combine(d, "events.jsonl"), st = Path.Combine(d, "exp_state.json"), bak = st + ".bak";
            long s1 = w.Append(ev, "a\n");
            bool at1 = File.ReadAllText(ev) == "a\n";
            w.Replace(st, "one", null, bak);
            w.Replace(st, "two", null, bak);
            Program.Check(at1 && w.Posted == 2 + 1 && w.Done == w.Posted && w.IsDone(s1) && !w.Running,
                "RW1a. sync mode (tests, exp-sim): the write is on disk when the call returns; Posted = Done; no thread");
            Program.Check(File.ReadAllText(st) == "two" && File.ReadAllText(bak) == "one" && !File.Exists(st + ".tmp"),
                "RW1b. replace: tmp -> File.Replace, the previous file kept as .bak, no tmp left");
            Program.Check(w.Fallbacks == 0, $"RW1c. File.Replace worked on this runtime (fallbacks {w.Fallbacks})");
            var notes = new List<string>(); w.OnNote = notes.Add;
            string bad = Path.Combine(d, "events.jsonl", "x.jsonl");   // a folder that is a file: the write fails
            w.Append(bad, "x\n"); w.Append(ev, "b\n");
            Program.Check(w.Failures == 1 && notes.Count(n => n.StartsWith("RECWRITE: writing")) == 1 && Lines(ev).SequenceEqual(new[] { "a", "b" }),
                "RW1d. a failed write is counted and said once, never thrown; the next write goes on: " + string.Join(" | ", notes));
        }

        // ---------------------------------------------------------------- RW2 order on disk (writer thread)
        {
            string d = NewDir("order");
            var w = new AIRecordWriter(false);
            string ev = Path.Combine(d, "events.jsonl"), gl = Path.Combine(d, "goals.jsonl"), st = Path.Combine(d, "exp_state.json");
            var bad = new List<string>();
            int stateWrites = 0;
            w.BeforeWrite = (p, t) =>
            {
                if (p == st)
                {
                    // the state says next = N: events 1..N-1 are on disk and nothing after them
                    stateWrites++;
                    int next = int.Parse(t.Substring(5));
                    int have = Lines(ev).Length;
                    if (have != next - 1) bad.Add($"state next={next} with {have} events on disk");
                }
                else if (p == gl)
                {
                    // a goal line comes after its goal_end event
                    string id = t.Trim().Substring(2);
                    if (!Lines(ev).Contains("e:" + id)) bad.Add($"goal {id} before its event");
                }
                Thread.Sleep(0);
            };
            for (int i = 1; i <= 300; i++)
            {
                w.Append(ev, $"e:{i}\n");
                if (i % 7 == 0) w.Append(gl, $"g:{i}\n");
                w.Replace(st, $"next:{i + 1}", null, st + ".bak");
                if (i % 25 == 0) w.Flush(10000);   // the writer catches up now and then: states are written between events too
            }
            bool ok = w.Flush(20000);
            Program.Check(ok && bad.Count == 0 && stateWrites >= 5, $"RW2a. one FIFO: every state write found exactly the events posted before it, every goal line its event ({stateWrites} state writes; {string.Join("; ", bad.Take(3))})");
            Program.Check(Lines(ev).SequenceEqual(Enumerable.Range(1, 300).Select(i => "e:" + i)) && Lines(gl).SequenceEqual(Enumerable.Range(1, 300).Where(i => i % 7 == 0).Select(i => "g:" + i))
                && File.ReadAllText(st) == "next:301",
                "RW2b. per file the order posted; the last state is the last one posted");
            Program.Check(w.Writes + w.Skipped == w.Posted && w.Skipped == 300 - stateWrites && w.Failures == 0,
                $"RW2c. a state replace overtaken while waiting is not written (written {w.Writes}, overtaken {w.Skipped}, posted {w.Posted})");
            w.Stop(5000);
        }

        // ---------------------------------------------------------------- RW3 overtaken replace keeps its place
        {
            string d = NewDir("overtake");
            var w = new AIRecordWriter(false);
            string ev = Path.Combine(d, "events.jsonl"), st = Path.Combine(d, "memory.json");
            var gate = new ManualResetEventSlim(false);
            var seen = new List<string>();
            w.BeforeWrite = (p, t) => { gate.Wait(5000); lock (seen) seen.Add(Path.GetFileName(p) + "=" + t.Trim()); };
            w.Append(ev, "first\n");             // the writer takes it and waits at the gate
            SpinUntil(() => w.Queued == 0);   // the writer took it and waits at the gate
            w.Replace(st, "a"); w.Append(ev, "x\n"); w.Replace(st, "b");
            Program.Check(!w.IsDone(w.Posted) && w.Queued == 3, $"RW3a. held: nothing more written while the writer waits (queued {w.Queued})");
            gate.Set(); w.Flush(5000);
            Program.Check(string.Join(",", seen) == "events.jsonl=first,events.jsonl=x,memory.json=b" && File.ReadAllText(st) == "b" && w.Skipped == 1,
                "RW3b. 'a' was overtaken by 'b'; 'b' lands after the event posted before it: " + string.Join(",", seen));
            w.Stop(5000);
        }

        // ---------------------------------------------------------------- RW4 report waits for its goal end (condition 2)
        {
            string d = NewDir("report");
            var w = new AIRecordWriter(false);
            string ev = Path.Combine(d, "events.jsonl");
            var gate = new ManualResetEventSlim(false);
            w.BeforeWrite = (p, t) => gate.Wait(5000);
            w.Append(ev, "{\"kind\":\"goal_end\",\"run\":\"s.7\"}\n");
            long need = w.Posted;   // AIPlanner.Report: the number current when the report was built
            var g0 = AIRecordGate.Report(w.Done, need, 0.2f);
            bool onDisk0 = File.Exists(ev) && File.ReadAllText(ev).Contains("goal_end");
            Program.Check(g0 == AIRecordGate.Go.Hold && !onDisk0, "RW4a. the goal end is not on disk yet: the built report is held (not sent)");
            Program.Check(AIRecordGate.Report(w.Done, need, AIRecordGate.CapSecs) == AIRecordGate.Go.SendLate && AIRecordGate.Report(need, need, 0f) == AIRecordGate.Go.Send,
                "RW4b. after 5 s it goes anyway (SendLate, logged); written -> Send");
            gate.Set();
            long t0 = Environment.TickCount;
            while (!w.IsDone(need) && Environment.TickCount - t0 < 5000) Thread.Sleep(1);   // the planner looks once a frame
            var g1 = AIRecordGate.Report(w.Done, need, 0.3f);
            Program.Check(g1 == AIRecordGate.Go.Send && File.ReadAllText(ev).Contains("\"run\":\"s.7\""),
                "RW4c. the writer reached the report's number: sent, and the bridge's read (select-retrieve orderInGraph) finds the goal end");
            w.CountHold(12.5);
            string line = w.WindowLine();
            Program.Check(line.Contains("reports held 1 (max 12.5 ms)") && line.Contains("exp.event 1/max") && line.Contains("exp.state.swap 0/max"),
                "RW4d. the writer's 30 s line counts ops per kind and held reports: " + line);
            w.Stop(5000);
        }

        // ---------------------------------------------------------------- RW5 flush on leaving, stop on shutdown, waits
        {
            string d = NewDir("flush"), other = NewDir("flush-other");
            var w = new AIRecordWriter(false);
            string ev = Path.Combine(d, "events.jsonl");
            w.BeforeWrite = (p, t) => Thread.Sleep(2);
            for (int i = 0; i < 50; i++) w.Append(ev, i + "\n");
            Program.Check(!w.IsDone(w.Posted), "RW5a. 50 slow writes queued");
            bool f = w.Flush(10000);
            Program.Check(f && Lines(ev).Length == 50 && w.Running, "RW5b. Flush (DisposeThinWorld) returns when all 50 are on disk; the thread stays");
            for (int i = 50; i < 80; i++) w.Append(ev, i + "\n");
            bool s = w.Stop(10000);
            Program.Check(s && Lines(ev).Length == 80 && !w.Running, "RW5c. Stop (mod shutdown) writes what is queued, then the thread ends");
            w.Append(ev, "80\n"); w.Flush(5000);
            Program.Check(Lines(ev).Length == 81, "RW5d. a post after Stop starts the thread again");
            var gate = new ManualResetEventSlim(false);
            w.BeforeWrite = (p, t) => gate.Wait(5000);
            // 2026-11-23 (시험흔들림): the two waits that run out below opened the short window, so the last wait was cut
            // to 200 ms and failed when the writer thread was slow to run after the release; RW5e is not about that window
            // (RW13 is), so it is off for this writer
            w.ShortWaitWindowSecs = 0;
            w.Append(Path.Combine(other, "memory.json.part"), "x");
            SpinUntil(() => w.Queued == 0);
            bool before = w.WaitUnder(d, 50), otherBefore = w.WaitUnder(other, 50), pathBefore = w.WaitPath(Path.Combine(other, "memory.json.part"), 50);
            gate.Set();
            bool after = w.WaitUnder(other, 5000);
            Program.Check(before && !otherBefore && !pathBefore && after, "RW5e. WaitUnder / WaitPath (before a load or the first fight tally read) wait only for that folder's / file's writes");
            w.Stop(5000);
        }

        // ---------------------------------------------------------------- RW6 ExpRecorder through the thread = at once
        {
            string a = NewDir("exp-inline"), b = NewDir("exp-thread");
            var wt = new AIRecordWriter(false);
            var logsA = new List<string>(); var logsB = new List<string>();
            var writes = new List<(string file, string text)>();
            var inline = new AIRecordWriter(true) { BeforeWrite = (path, text) => writes.Add((Path.GetFileName(path), text)) };
            var ra = Play(a, inline, logsA, 0);
            var rb = Play(b, wt, logsB, 0);
            bool done = wt.Flush(20000);
            wt.Pump(m => logsB.Add("note " + m));
            string Norm(string dir, string sess) => string.Join("\n", Directory.GetFiles(dir, "events*.jsonl").OrderBy(f => f, StringComparer.Ordinal).Select(f => Path.GetFileName(f).StartsWith("events-") ? "rotated" : "main")
                .Concat(new[] { File.ReadAllText(Path.Combine(dir, "events.jsonl")) }).Concat(Directory.GetFiles(dir, "events-*.jsonl").OrderBy(f => f, StringComparer.Ordinal).Select(File.ReadAllText))
                .Concat(new[] { File.ReadAllText(Path.Combine(dir, "goals.jsonl")), File.ReadAllText(Path.Combine(dir, "exp_state.json")) })).Replace(sess, "SESS");
            string na = Norm(a, ra.Sess), nb = Norm(b, rb.Sess);
            // the rotated file names carry the clock's time: compare the contents, not the names
            Program.Check(done && na == nb, $"RW6a. a 120-goal play through the writer thread leaves the same events / goals / state as one written at once ({na.Length} chars)");
            int filesB = Directory.GetFiles(b, "events-*.jsonl").Length;
            Program.Check(filesB >= 1 && rb.Rotations == filesB && ra.Rotations == filesB && logsB.Count(l => l.StartsWith("EXP: events.jsonl of exp-thread rotated to")) == filesB,
                $"RW6b. events.jsonl rotated on the writer thread ({filesB} files); the count and the log line come back through Pump");
            IEnumerable<string> EventFiles(string dir) => Directory.GetFiles(dir, "events*.jsonl").OrderBy(f => Path.GetFileName(f) == "events.jsonl" ? "~" : Path.GetFileName(f), StringComparer.Ordinal);
            var ids = EventFiles(b)
                .SelectMany(File.ReadAllLines).Where(l => l.Length > 1).Select(l => ExpJson.GetL((Dictionary<string, object>)ExpJson.Parse(l), "id")).ToList();
            Program.Check(ids.SequenceEqual(Enumerable.Range(1, ids.Count).Select(x => (long)x)), $"RW6c. ids 1..{ids.Count} in order across the rotated files");
            // a load right after (a world left and joined again): Load waits for this folder's writes
            var rc = new ExpRecorder(b, "w1", "claude") { Clock = () => 1_800_000_000, Writer = wt };
            for (int i = 0; i < 20; i++) rb.Event("chat", null, null, "host", "{}");
            rc.Load();
            Program.Check(rc.NextId == rb.NextId + 1 && rc.Book.Rows.Count == rb.Book.Rows.Count, $"RW6d. Load after queued events reads them all (next {rc.NextId} = {rb.NextId} + its session_start, runs {rc.Book.Rows.Count})");
            wt.Stop(5000);

            var byFile = writes.ToLookup(w => w.file, w => w.text);
            string goalsPath = Path.Combine(a, "goals.jsonl"), goals = File.ReadAllText(goalsPath);
            bool throughWriter = string.Concat(byFile["events.jsonl"]) == string.Concat(EventFiles(a).Select(File.ReadAllText))
                && string.Concat(byFile["goals.jsonl"]) == goals && byFile["exp_state.json"].LastOrDefault() == File.ReadAllText(Path.Combine(a, "exp_state.json"));
            File.Delete(goalsPath);
            writes.Clear();
            new ExpRecorder(a, "w1", "claude") { Writer = inline, Clock = ra.Clock }.Load();
            Program.Check(throughWriter && writes.Contains(("goals.jsonl", goals)) && File.ReadAllText(goalsPath) == goals,
                "RW7a. ExpRecorder writes nothing itself (Event, End's goals line, SaveState, WriteGoals go to its Writer)");
        }

        // ---------------------------------------------------------------- RW7 the mod's wiring (source text)
        {
            string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
            string Src(string f) => File.ReadAllText(Path.Combine(scripts, f));
            string mem = Src("AIMemory.cs"), known = Src("AIKnowledge.cs"), travel = Src("AITravel.cs"), exp = Src("AIExperience.cs"),
                planner = Src("AIPlanner.cs") + "\n" + Src("AIPlanner.Delivery.cs"), mod = Src("AIPlayerSpikeMod.cs");
            Program.Check(exp.Contains("Writer = AIRecords.Writer, Prof = AIRecords.Prof") && exp.Contains("AIRecords.WaitUnder(r.Dir, \"fight tally\")"),
                "RW7b. the mod's recorders use the shared writer; the first fight tally read waits for the folder's writes");
            Program.Check(!mem.Contains("File.Delete(_path)") && mem.Contains("AIRecords.Writer.Replace(_path, json") && !known.Contains("File.Delete(s.path)") && known.Contains("AIRecords.Writer.Replace(s.path, json")
                && travel.Contains("AIRecords.Writer.Replace(s.Path, WriteTravel(snap, d), Encoding.UTF8, null, MarkTravelDirty(s, savedGen, hadExitDirty), GiveBack(snap));") && travel.Contains("w => AITravelSave.Write(w, snap, JsonUtility.ToJson(rest))") && !travel.Contains("File.WriteAllText(s.Path"),
                "RW7c. memory.json, known.json, travel-memory.json: snapshot on the main thread, travel JSON written on the writer from a snapshot it gives back, file swapped in by the writer (no delete+move gap)");
            Program.Check(mem.IndexOf("_dirty = false;", mem.IndexOf("string json = JsonUtility.ToJson(d);", StringComparison.Ordinal), StringComparison.Ordinal) > 0
                && known.Contains("s.dirty = false;\r\n            s.lastSave") | known.Contains("s.dirty = false;\n            s.lastSave"),
                "RW7d. the dirty flag goes down with the snapshot");
            Program.Check(planner.Contains("long needBarrier = AIRecords.Writer.Barrier();") && planner.Contains("bool held = !AIRecords.Writer.IsDone(needBarrier);") && planner.Contains("if (!d.Held)") && planner.Contains("DispatchDelivery(d, false, false, 0f);")
                && planner.IndexOf("if (S.Delivery != null && S.Delivery.Held)", StringComparison.Ordinal) < planner.IndexOf("if (!S.Delivery.Req.isDone)", StringComparison.Ordinal)
                && planner.Contains("AIRecordGate.Report(AIRecords.Writer.Done, d.NeedBarrier, held)"),
                "RW7e. a built report is held until the writer has its barrier; Tick sends it before it looks for the answer");
            Program.Check(planner.Contains("SentLine = sentLine,") && planner.Contains("SentBody = report,") && planner.Contains("{d.SentLine} heldMs={heldSeconds * 1000f:F1}: {d.SentBody}")
                && planner.Contains("RECWRITE: report #{rid} goes without record writes that failed before it ({f})"),
                "RW7g. 구현 2: the 'report sent' line of a held report is written when it goes (heldMs); failed writes before it are said");
            string blocked = NewDir("exp-blocked-state");
            Directory.CreateDirectory(Path.Combine(blocked, "exp_state.json"));
            var recorder = new ExpRecorder(blocked, "w1", "claude") { Writer = new AIRecordWriter(true) { RetryDelaysMs = Array.Empty<int>() } };
            recorder.Load();
            recorder.Writer.Pump(null);
            Program.Check(mem.Contains("p => { if (st._path == p) st._dirty = true; }") && known.Contains("p => { if (s.path == p) s.dirty = true; }") && travel.Contains("p => { if (s.Path == p && s.ResetGen == savedGen) { s.Dirty = true; if (hadExitDirty) s.ExitDirty = true; } }")
                && exp.Contains("else if (r.StateFailed && s.nextSave - now > 5f) s.nextSave = now + 5f;") && recorder.StateFailed,
                "RW7h. 구현 2: a whole-file write that failed for good marks its owner dirty again (memory, known, travel with ResetGen+ExitDirty guard; exp_state saved again in 5 s)");
            int dispose = mod.IndexOf("internal static void DisposeThinWorld", StringComparison.Ordinal);
            Program.Check(dispose > 0 && mod.IndexOf("AIRecords.Flush(\"leaving (\" + reason + \")\");", dispose, StringComparison.Ordinal) > mod.IndexOf("ResetState(reason);", dispose, StringComparison.Ordinal)
                && mod.IndexOf("AIRecords.Stop(\"mod shutdown\")", StringComparison.Ordinal) > mod.IndexOf("DisposeAll(\"mod shutdown\");", StringComparison.Ordinal)
                && mod.Contains("AIRecords.Pump();"),
                "RW7f. flush after the leaving's saves (ResetState), stop after DisposeAll at shutdown, the notes pumped every frame");
        }

        Impl2();
        Impl3();
        StreamedReplace();
    }

    // 구현 2 (impl-1-review.md 1-4): locked files, the move-aside swap, append retries and failures, the barrier, a dead
    // writer thread, short waits after a wait ran out
    static readonly int[] FastRetry = { 20, 40, 80, 160 };   // 300 ms in all
    // a file held 100 ms by a thread that sleeps: with the CPU busy (core-tests three at once, 2026-11-17) the 300 ms above
    // ran out before that thread woke (RW8c failed 2 of 9; RW8a, RW10a the same form); the tries end as soon as the file is free, so this costs nothing
    static readonly int[] LongRetry = { 20, 40, 80, 160, 320, 640, 1280 };   // 2.5 s in all

    static void Impl2()
    {
        // ---------------------------------------------------------------- RW8 a locked tmp / target: retried, never lost
        {
            string d = NewDir("locked");
            string mem = Path.Combine(d, "memory.json");
            File.WriteAllText(mem, "old");
            var w = new AIRecordWriter(false) { RetryDelaysMs = LongRetry };
            FileStream hold = null; bool locked = false;
            // the tmp held open without share-delete (antivirus, backup) for 100 ms right before the swap
            w.BeforeSwap = tmp => { if (locked) return; locked = true; hold = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read); var h = hold; new Thread(() => { Thread.Sleep(100); h.Dispose(); }).Start(); };
            w.Replace(mem, "new"); w.Flush(5000);
            Program.Check(File.ReadAllText(mem) == "new" && w.Retries > 0 && w.Failures == 0 && w.Fallbacks == 0 && !File.Exists(mem + ".old") && !File.Exists(mem + ".tmp"),
                $"RW8a. a tmp held for 100 ms: File.Replace is tried again ({w.Retries} retries) and goes; no .old / .tmp left");
            // held past every retry: the write fails, the file stays as it was, the path comes back for the dirty flag
            locked = false; var back = new List<string>(); hold = null; w.RetryDelaysMs = FastRetry;
            w.BeforeSwap = tmp => { if (locked) return; locked = true; hold = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read); };
            w.Replace(mem, "newer", null, null, back.Add); w.Flush(5000);
            hold?.Dispose();
            var lines = new List<string>(); w.Pump(lines.Add);
            Program.Check(File.ReadAllText(mem) == "new" && w.Failures == 1 && back.Count == 1 && back[0] == mem && lines.Exists(l => l.StartsWith("RECWRITE: writing") && l.Contains("the file on disk is as it was")),
                "RW8b. held past the retries: the write fails, memory.json keeps its last content (never deleted), the path is handed back (owner dirty again): " + string.Join(" | ", lines));
            // the target held open (read without share-delete) for 100 ms
            w.BeforeSwap = null; w.RetryDelaysMs = LongRetry;
            var tgt = new FileStream(mem, FileMode.Open, FileAccess.Read, FileShare.Read);
            new Thread(() => { Thread.Sleep(100); tgt.Dispose(); }).Start();
            int r0 = w.Retries;
            w.Replace(mem, "newest"); w.Flush(5000);
            Program.Check(File.ReadAllText(mem) == "newest" && w.Retries > r0 && w.Failures == 1, "RW8c. the target held open for 100 ms: retried, then swapped in");
            w.Stop(2000);
        }

        // ---------------------------------------------------------------- RW9 a runtime without File.Replace: move aside, put back
        {
            string d = NewDir("noreplace");
            string st = Path.Combine(d, "exp_state.json"), bak = st + ".bak";
            File.WriteAllText(st, "s0");
            var w = new AIRecordWriter(true) { RetryDelaysMs = FastRetry, NoReplaceForTests = true };
            var notes = new List<string>(); w.OnNote = notes.Add;
            w.Replace(st, "s1", null, bak);
            Program.Check(File.ReadAllText(st) == "s1" && File.ReadAllText(bak) == "s0" && !File.Exists(st + ".old") && !File.Exists(st + ".tmp") && w.Fallbacks == 1 && notes.Count == 1 && notes[0].Contains("moved aside"),
                "RW9a. no File.Replace (NotSupportedException only): original -> .old, tmp in, .old -> .bak; said once");
            FileStream hold = null;
            w.BeforeSwap = tmp => { if (hold == null) hold = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read); };
            w.Replace(st, "s2", null, bak);
            hold.Dispose();
            Program.Check(File.ReadAllText(st) == "s1" && w.Failures == 1, "RW9b. the tmp cannot be moved in: the original is put back (exp_state.json still s1), the write counted failed");
        }

        // ---------------------------------------------------------------- RW10 append: retried; a goal_end that fails is said, the report gate knows
        {
            string d = NewDir("append");
            string ev = Path.Combine(d, "events.jsonl");
            var w = new AIRecordWriter(false) { RetryDelaysMs = LongRetry };
            w.Append(ev, "a\n"); w.Flush(5000);
            var lockEv = new FileStream(ev, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            new Thread(() => { Thread.Sleep(100); lockEv.Dispose(); }).Start();
            w.Append(ev, "b\n"); w.Flush(5000);
            Program.Check(Lines(ev).SequenceEqual(new[] { "a", "b" }) && w.Retries > 0 && w.Failures == 0, "RW10a. events.jsonl locked for 100 ms: the append is retried and lands once");
            // held past the retries: through ExpRecorder, the goal_end line fails
            var logs = new List<string>();
            var r = new ExpRecorder(d, "w1", "claude") { Clock = () => 1_800_000_000, Writer = w, Log = logs.Add };
            File.Delete(ev); r.Load(); w.Flush(5000);
            var tok = new object();
            r.GoalStart(tok, null, "gather:Wood", "gather", "Wood", 5, "host", new ExpCond());
            long before = w.Barrier(); w.Flush(5000);
            w.RetryDelaysMs = FastRetry;
            var lockAll = new FileStream(r.EventsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            r.GoalEnd(tok, "goal done", "completed", "", 5, new ExpCond());
            long need = w.Barrier();
            w.Flush(5000);
            lockAll.Dispose();
            w.Pump(logs.Add);
            string failed = w.FailedBetween(before, need);
            Program.Check(w.IsDone(need) && failed != null && failed.Contains("events.jsonl") && !Lines(r.EventsPath).Any(l => l.Contains("goal_end")),
                $"RW10b. the goal_end line failed for good: the gate is not stuck (Done reached), FailedBetween names it for the report's RECWRITE line ({failed})");
            Program.Check(logs.Count(l => l.StartsWith("EXP: the goal_end line of run")) == 1 && File.ReadAllLines(r.GoalsPath).Length == 1,
                "RW10c. its loss is said once (EXP: the goal_end line …); goals.jsonl still has the run");
            w.Stop(2000);
        }

        // ---------------------------------------------------------------- RW11 the barrier: no overtaking across a report
        {
            string d = NewDir("barrier");
            string k = Path.Combine(d, "known.json");
            var w = new AIRecordWriter(false);
            var gate = new ManualResetEventSlim(false); var seen = new List<string>();
            w.BeforeWrite = (p, t) => { gate.Wait(5000); lock (seen) seen.Add(t); };
            w.Append(Path.Combine(d, "events.jsonl"), "x\n");
            SpinUntil(() => w.Queued == 0);
            w.Replace(k, "k1");
            long need = w.Barrier();   // a report built here
            w.Replace(k, "k2");
            w.Replace(k, "k3"); w.Replace(k, "k4");   // after the barrier: k3 is overtaken by k4 (and k2 by k3)
            gate.Set(); w.Flush(5000);
            Program.Check(string.Join(",", seen) == "x\n,k1,k4" && w.Skipped == 2 && File.ReadAllText(k) == "k4",
                "RW11. k1 (before the report's barrier) is written although k2 came; after the barrier k2, k3 are overtaken: " + string.Join(",", seen).Replace("\n", ""));
            w.Stop(2000);
        }

        // ---------------------------------------------------------------- RW12 a dead writer thread
        {
            string d = NewDir("dead");
            string ev = Path.Combine(d, "events.jsonl");
            var w = new AIRecordWriter(false);
            bool thrown = false;
            w.OnDequeue = () => { if (!thrown) { thrown = true; throw new InvalidOperationException("test: the thread dies"); } };
            for (int i = 0; i < 10; i++) w.Append(ev, i + "\n");
            bool ok = w.Flush(5000);
            var notes = new List<string>(); w.Pump(notes.Add);
            Program.Check(ok && Lines(ev).SequenceEqual(Enumerable.Range(0, 10).Select(x => x.ToString())) && w.Restarts == 1 && !w.Degraded && notes.Count(n => n.Contains("writer thread stopped")) == 1,
                "RW12a. the thread dies once: the item it held is written in its place, the thread starts again, said once");
            var w2 = new AIRecordWriter(false) { MaxRestarts = 2 };
            string ev2 = Path.Combine(d, "events2.jsonl");
            w2.OnDequeue = () => throw new InvalidOperationException("test: always");
            for (int i = 0; i < 6; i++) w2.Append(ev2, i + "\n");
            bool ok2 = w2.Flush(5000);
            w2.Append(ev2, "6\n");
            bool now = w2.IsDone(w2.Posted);
            var notes2 = new List<string>(); w2.Pump(notes2.Add);
            Program.Check(ok2 && now && w2.Degraded && Lines(ev2).SequenceEqual(Enumerable.Range(0, 7).Select(x => x.ToString())) && notes2.Count(n => n.Contains("on the posting thread from now on")) == 1,
                "RW12b. it keeps dying: after 2 restarts the writes run on the posting thread, in order, said once");
        }

        // ---------------------------------------------------------------- RW13 waits after a wait ran out are short
        {
            string d = NewDir("short");
            // 2026-11-23 (시험흔들림: failed once while other gates ran): the wait after the release was an ordinary one, so
            // it was cut to ShortWaitMs (100 ms) too and failed when the writer thread did not get the CPU that soon; it is a
            // full wait now (RW13 checks the cut wait before it). The cut wait asks for 20 s and must come back under 5 s
            // (was: 5 s asked, under 1 s): a busy machine stays far below the limit and an uncut wait still fails.
            var w = new AIRecordWriter(false) { ShortWaitMs = 100 };
            var gate = new ManualResetEventSlim(false);
            w.BeforeWrite = (p, t) => gate.Wait(60000);
            w.Append(Path.Combine(d, "events.jsonl"), "x\n");
            long seq = w.Posted;
            bool first = w.Wait(seq, 300);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool second = w.Flush(20000);   // a leaving after a load that ran out
            long ms = sw.ElapsedMilliseconds;
            gate.Set();
            bool after = w.Flush(10000, full: true);
            Program.Check(!first && !second && ms < 5000 && after, $"RW13. a wait ran out: the next one waits {ms} ms (ShortWaitMs 100, not the 20 s asked); four leavings do not add up to seconds");
            w.Stop(2000);
        }
    }

    // 구현 3: the breaker of a file that keeps failing (review R3), the report-build probes (report-stall.md 권고 1–3)
    static void Impl3()
    {
        // ---------------------------------------------------------------- RW14 a file locked for long: no retries for a while
        {
            string d = NewDir("breaker");
            string ev = Path.Combine(d, "events.jsonl");
            // 2026-11-23 (시험흔들림): the breaker window was 0.3 s, so a test thread switched out for that long between the
            // second failure and the third write found it closed again; 2 s now (the wait below after it to match). The time of
            // the third write is only a sanity bound: that it went without retries is the retry count (unchanged) and the skip
            // count; 200 ms was under the retries' own 300 ms and failed on a busy machine.
            var w = new AIRecordWriter(false) { RetryDelaysMs = FastRetry, BreakSecs = 2 };
            w.Append(ev, "a\n"); w.Flush(5000);
            var lockEv = new FileStream(ev, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            w.Append(ev, "b\n"); w.Append(ev, "c\n"); w.Flush(5000);
            int r2 = w.Retries;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            w.Append(ev, "d\n"); w.Flush(5000);
            long dMs = sw.ElapsedMilliseconds;
            var notes = new List<string>(); w.Pump(notes.Add);
            Program.Check(r2 == 2 * FastRetry.Length && w.Retries == r2 && w.BreakerSkips == 1 && w.Failures == 3 && dMs < 2000 && notes.Count(n => n.Contains("failed 2 times in a row")) == 1,
                $"RW14a. two failures in a row (each after {FastRetry.Length} retries): the third write of that file goes without retries ({dMs} ms), said once");
            lockEv.Dispose();
            Thread.Sleep(2100);
            w.Append(ev, "e\n"); w.Flush(5000);
            Program.Check(Lines(ev).SequenceEqual(new[] { "a", "e" }) && w.Failures == 3, "RW14b. after the window the file is written again (with retries), and a success closes the breaker");
            w.Stop(2000);
        }

        // ---------------------------------------------------------------- RW15 the report build's parts and the sent line
        {
            // 2026-11-23 (시험흔들림): the order of the parts is the order of the sleeps between the marks, and once on a busy
            // machine the thread was switched out right between two marks (rp.obs 18.1 ms > rp.exp 12.2 ms); measured again
            // (at most 5 times) until one lap is not switched out, the order and the sums checked as before
            string top = null; bool ok15 = false; int tries15 = 0;
            while (!ok15 && tries15++ < 5)
            {
                var lap = new AIBuildLap(); var sunk = new List<string>();
                lap.Sink = (n, ms) => sunk.Add(n);
                lap.Start(); Thread.Sleep(30); lap.Mark("rp.craft"); lap.Mark("rp.obs"); Thread.Sleep(10); lap.Mark("rp.exp"); Thread.Sleep(25); lap.Mark("rp.craft");
                top = lap.Top(3);
                ok15 = top.StartsWith("rp.craft ") && top.Split(',').Length == 3 && top.Split(',')[1].StartsWith("rp.exp ") && string.Join(",", sunk) == "rp.craft,rp.obs,rp.exp,rp.craft";
            }
            Program.Check(ok15, $"RW15a. the parts are timed one after another, each to the frame profiler; Top sums a part marked twice, largest first: {top} (lap {Math.Min(tries15, 5)} of at most 5)");
            string slow = AIBuildLap.SentExtra(586.2, 12.5, 1, 0, 0, top), fast = AIBuildLap.SentExtra(18.6, -1, 0, 0, 0, top);
            Program.Check(slow.StartsWith(" cpuMs=12.5 gc=1/0/0 top=rp.craft") && fast == " cpuMs=? gc=0/0/0" && slow.IndexOfAny(new[] { ':', '{', '}' }) < 0,
                $"RW15b. the sent line gets cpuMs and gc always, the 3 largest parts from 50 ms; no ':' or braces: '{slow}' / '{fast}'");
            // the line as AIPlanner writes it (held and not), read with the pattern of a log reader
            var re = new Regex(@"@(\w+) PLANNER: report #(\d+) sent trigger=(\w+) rev=(\d+) reportChars=\d+[^:{]*: (\{.*\})\s*$");
            string report = "{\"trigger\":\"back_up\",\"x\":{\"y\":\"a: b\"}}";
            string l1 = $"[AIPlayerSpike] t=438.6 @Gemini PLANNER: report #6 sent trigger=back_up rev=9 reportChars={report.Length} buildMs=586.2{slow}: {report}";
            string l2 = $"[AIPlayerSpike] t=438.6 @Gemini PLANNER: report #7 sent trigger=periodic rev=9 reportChars={report.Length} buildMs=18.6{fast} heldMs=3.1: {report}";
            var m1 = re.Match(l1); var m2 = re.Match(l2);
            Program.Check(m1.Success && m1.Groups[5].Value == report && m1.Groups[1].Value == "Gemini" && m2.Success && m2.Groups[5].Value == report,
                "RW15c. a log reader's pattern reads the member, the number and the whole report from both lines");
            // the HITCH line with the new fields, read with frame-hitch/hitch.mjs's pattern
            var hre = new Regex(@"HITCH frame ([\d.]+)ms: mod ([\d.]+)ms, outside the mod ([\d.]+)ms; GC gen0\+(\d+) gen1\+(\d+) gen2\+(\d+); log (\d+) lines (\d+) chars(?:; (\d+) more)?.*? \| sections: (.*?) \| AIs: (.*?)(?: \| notes: (.*?))?(?: \| unity dt [\d.]+ms)?$");
            string h = "[AIPlayerSpike] t=438.6 HITCH frame 600.1ms: mod 590.0ms, outside the mod 10.1ms; GC gen0+1 gen1+0 gen2+0; log 3 lines 900 chars; 2 more hitch(es) since the last line; main thread cpu 31.2ms; page faults +5120 | sections: ai:Gemini 590.0, planner.report 586.2 | AIs: Gemini: decision none, prep none, planner on the way | notes: x | unity dt 8.3ms";
            var hm = hre.Match(h);
            Program.Check(hm.Success && hm.Groups[9].Value == "2" && hm.Groups[10].Value.StartsWith("ai:Gemini") && hm.Groups[12].Value == "x", "RW15d. hitch.mjs's pattern reads a HITCH line with the CPU and page fault fields (they stand before ' | sections')");
            var pre = new Regex(@"PERF (\d+)s: .*?frame ms avg ([\d.]+) p50 ([\d.]+) p95 ([\d.]+) p99 ([\d.]+) max ([\d.]+);.*?mod per AI \[(.*?)\](?:; hitches >(\d+)ms (\d+) \(mod at least half (\d+), with GC (\d+)\))?");
            string p = "[AIPlayerSpike] t=30.0 PERF 30s: AIs in world 1; frames 3500 (116.7 fps); frame ms avg 8.5 p50 8.33 p95 8.33 p99 16.67 max 116.7; server ticks/s 20.0; mono heap 412 MB, used 300 MB, working set 3120 MB; mod per AI [Gemini 0.50ms avg/110.3ms max]; hitches >50ms 2 (mod at least half 1, with GC 1)";
            var pm = pre.Match(p);
            Program.Check(pm.Success && pm.Groups[7].Value.StartsWith("Gemini") && pm.Groups[9].Value == "2", "RW15e. hitch.mjs's PERF pattern reads past the memory note");
        }

        // ---------------------------------------------------------------- RW16 thread CPU time, page faults, working set (Windows)
        {
            // waitdiag 구현 2: under load a 120 ms wall spin got less than 120 ms of CPU, and GetThreadTimes moves in 15.6 ms
            // steps, so the old "+60 ms" could fail. Now the thread spins until its own cycle-exact CPU (AIWaitProbe) reaches
            // 120 ms (at most 3 s of wall), and GetThreadTimes must agree with it within two steps (each read up to one step
            // off); asleep it may move at most two steps. Without the cycle probe: the old wall spin and bound.
            // 2026-11-23 (시험흔들림): GetThreadTimes charges a whole clock step to the thread that runs at the tick, so on a
            // busy machine it was off by far more than two steps (+78.1 and +156.2 ms for 120 ms of CPU, 11-16) — measured
            // again (at most 5 times, a short pause between) until one measurement is inside the same limits as before
            bool ok16 = false; string what16 = null; int tries16 = 0;
            while (!ok16 && tries16 < 5)
            {
                if (tries16++ > 0) Thread.Sleep(100);
                double cpm = AIWaitProbe.Calibrate();
                var p = AIWaitProbe.Main; var s0 = new AIWaitSnap(); var s1 = new AIWaitSnap();
                double c0 = AISysProbe.ThreadCpuMs(); p.Take(ref s0);
                var sw = System.Diagnostics.Stopwatch.StartNew(); long x = 0;
                bool cyc = cpm > 0 && s0.MainCyc >= 0;
                if (cyc) { do { for (int i = 0; i < 300000; i++) x++; p.Take(ref s1); } while ((s1.MainCyc - s0.MainCyc) / cpm < 120 && sw.ElapsedMilliseconds < 3000); }
                else while (sw.ElapsedMilliseconds < 120) x++;
                double c1 = AISysProbe.ThreadCpuMs();
                if (cyc) p.Take(ref s1);
                double cycMs = cyc ? (s1.MainCyc - s0.MainCyc) / cpm : -1;
                Thread.Sleep(120);
                double c2 = AISysProbe.ThreadCpuMs();
                bool mem = AISysProbe.Memory(out long pf, out long ws);
                bool win = Environment.OSVersion.Platform == PlatformID.Win32NT;
                const double TwoSteps = 2 * 15.625 + 1;
                bool busyOk = cyc ? cycMs >= 100 && Math.Abs((c1 - c0) - cycMs) <= TwoSteps : c1 - c0 >= 60;
                ok16 = !win || (c0 >= 0 && busyOk && c2 - c1 <= TwoSteps && mem && pf > 0 && ws > 1 << 20);
                what16 = $"RW16. busy until {(cyc ? $"{cycMs:F1} ms of cycle-exact CPU" : "120 ms of wall")} ({sw.ElapsedMilliseconds} ms wall) -> GetThreadTimes +{c1 - c0:F1} ms (within {TwoSteps:F1}); asleep 120 ms -> +{c2 - c1:F1} ms (wall >> cpu = waiting); page faults {pf}, working set {ws >> 20} MB";
            }
            Program.Check(ok16, $"{what16} (measurement {tries16} of at most 5)");
        }

        // ---------------------------------------------------------------- RW17 wiring (source text)
        {
            string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
            string rep = File.ReadAllText(Path.Combine(scripts, "AIPlanReport.cs")), rec = File.ReadAllText(Path.Combine(scripts, "AIRecords.cs")), pl = File.ReadAllText(Path.Combine(scripts, "AIPlanner.cs")) + "\n" + File.ReadAllText(Path.Combine(scripts, "AIPlanner.Delivery.cs"));
            string gat = File.ReadAllText(Path.Combine(scripts, "AIReportGather.cs"));
            int renderStart = rep.IndexOf("internal static string Render(", StringComparison.Ordinal);
            string renderBody = renderStart >= 0 ? rep.Substring(renderStart) : rep;
            var startLines = rep.Split('\n').Where(l => l.Contains("Lap.Start(")).ToList();
            var lapLines = renderBody.Split('\n').Where(l => l.Contains("lap?.")).ToList();
            var names = Regex.Matches(renderBody, "lap\\?\\.Mark\\(\"(rp\\.[a-z]+)\"\\)").Cast<Match>().Select(m => m.Groups[1].Value).ToList();
            var gLines = gat.Split('\n').Where(l => l.Contains("Lap.")).ToList();
            var gNames = Regex.Matches(gat, "Lap\\.Mark\\(\"(rg\\.[a-z]+)\"\\)").Cast<Match>().Select(m => m.Groups[1].Value).ToList();
            Program.Check(startLines.Count == 1 && Regex.IsMatch(startLines[0].TrimEnd('\r'), @"^\s*Lap\.Start\(\);(\s*//.*)?$")
                && lapLines.Count(l => Regex.IsMatch(l.TrimEnd('\r'), @"^\s*lap\?\.Mark\(""rp\.[a-z]+""\);(\s*//.*)?$")) == names.Count && lapLines.Count == names.Count
                && names.SequenceEqual(new[] { "rp.obs", "rp.render" })
                && gLines.Count(l => Regex.IsMatch(l.TrimEnd('\r'), @"^\s*Lap\.Mark\(""rg\.[a-z]+""\);(\s*//.*)?$")) == gNames.Count
                && gNames.SequenceEqual(new[] { "rg.obs", "rg.gather", "rg.goal", "rg.text", "rg.plan", "rg.fights", "rg.me", "rg.craft", "rg.cando", "rg.team", "rg.base", "rg.food", "rg.nopath", "rg.exp", "rg.mates", "rg.facts" }),
                "RW17a. ReportJson: Lap.Start, then Gather's 16 rg marks and 4-zone Render's 2 rp marks, each a statement of its own between the report's statements (measuring only)");
            Program.Check(rec.Contains("if (ok && path != null && !System.IO.File.Exists(path) && System.IO.File.Exists(path + \".old\"))"),
                "RW17b. review R2: the .old put-back only after a wait that finished");
            Program.Check(pl.Contains("buildMs={reportMs:F1}{buildExtra}\"") && pl.Contains("AIPlanReport.Lap.Top(3)"), "RW17c. the sent line carries cpuMs, gc and (from 50 ms) the largest parts");
        }
    }

    // a replace whose text is written straight into the file: what it reads is given back once, after its last use, on every way
    static void StreamedReplace()
    {
        var log = new List<string>();
        void Log(string t) { lock (log) log.Add(t); }
        string Said() { lock (log) { string t = string.Join(",", log); log.Clear(); return t; } }
        // writes text; the first `failures` runs fail half way with an IO error
        Func<TextWriter, long> Body(string text, int failures = 0, string name = "write")
        {
            int runs = 0;
            return o => { Log(name); o.Write(text); if (runs++ < failures) { o.Flush(); throw new IOException("test: half way"); } return text.Length; };
        }

        // ---------------------------------------------------------------- RW18 the snapshot is given back once
        {
            string d = NewDir("stream");
            string p = Path.Combine(d, "travel-memory.json"), whole = Path.Combine(d, "whole.json");
            var w = new AIRecordWriter(true) { RetryDelaysMs = new[] { 1, 1 }, BeforeSwap = _ => Log("swap") };
            Action Done(AIRecordWriter by) => () => Log(by.Done < by.Posted ? "done" : "done after the item was");
            w.Replace(p, Body("{\"a\":\"가나\"}"), System.Text.Encoding.UTF8, null, null, Done(w));
            string ok = Said();
            File.WriteAllText(whole, "{\"a\":\"가나\"}", System.Text.Encoding.UTF8);
            Program.Check(ok == "write,swap,done" && File.ReadAllBytes(p).SequenceEqual(File.ReadAllBytes(whole)) && File.ReadAllBytes(p)[0] == 0xEF,
                $"RW18a. sync: written, swapped in, then given back; the bytes (with the byte order mark) are those of a write of the whole text ({ok})");
            w.BeforeSwap = _ => { Log("swap"); throw new IOException("test: no swap"); };
            w.Replace(p, Body("new"), System.Text.Encoding.UTF8, null, _ => Log("failed"), Done(w));
            string noSwap = Said();
            Program.Check(noSwap == "write,swap,swap,swap,failed,done" && File.ReadAllBytes(p).SequenceEqual(File.ReadAllBytes(whole)),
                $"RW18b. sync, the swap fails for good: the text is written once, handed back failed, given back once; the file is as it was ({noSwap})");
        }
        {
            string d = NewDir("stream-thread");
            string p = Path.Combine(d, "travel-memory.json"), other = Path.Combine(d, "other.json");
            int swapFails = 1;
            var gate = new ManualResetEventSlim(false);
            var w = new AIRecordWriter(false) { RetryDelaysMs = new[] { 1, 1 } };
            w.BeforeSwap = t => { if (t != p + ".tmp") return; Log("swap"); if (swapFails-- > 0) throw new IOException("test: once"); };
            w.BeforeWrite = (path, t) => { if (path == other) gate.Wait(5000); };
            Action Done(string name = "done") => () => Log(w.Done < w.Posted ? name : name + " after the item was");
            w.Replace(p, Body("one", 1), null, null, null, Done()); w.Flush(5000);
            string retried = Said();
            Program.Check(retried == "write,write,swap,swap,done" && File.ReadAllText(p) == "one" && w.Retries == 2 && w.Failures == 0,
                $"RW18c. an IO error half way through the text, then one at the swap: written again from the start, given back after the last retry only ({retried})");
            w.Append(other, "x");
            SpinUntil(() => w.Queued == 0);   // the writer took it and waits at the gate
            w.Replace(p, Body("two", 0, "write2"), null, null, null, Done("done2"));
            w.Replace(p, Body("three", 0, "write3"), null, null, null, Done("done3"));
            string held = Said();
            gate.Set(); w.Flush(5000);
            string overtaken = Said();
            Program.Check(held == "" && overtaken == "done2,write3,swap,done3" && w.Skipped == 1 && File.ReadAllText(p) == "three",
                $"RW18d. overtaken in the queue: never written, given back once ({overtaken})");
            w.Replace(p, Body("four", 9), null, null, _ => Log("failed"), Done()); w.Flush(5000);
            w.Pump(null);
            string failed = Said();
            Program.Check(failed == "write,write,write,done,failed" && File.ReadAllText(p) == "three" && w.Failures == 1,
                $"RW18e. fails for good: given back once after the last try, handed back failed at Pump; the file is as it was ({failed})");
            w.Replace(p, (TextWriter o) => { Log("write"); o.Write("{"); throw new FormatException("test: not a text"); }, null, null, _ => Log("failed"), Done()); w.Flush(5000);
            var notes = new List<string>(); w.Pump(notes.Add);
            string thrown = Said();
            Program.Check(thrown == "write,done,failed" && File.ReadAllText(p) == "three" && notes.Exists(n => n.Contains("serializing")),
                $"RW18f. a text that cannot be made is not tried again ({thrown}; {string.Join(" | ", notes)})");
            w.Stop(2000);
        }
        {
            string d = NewDir("stream-dead");
            string p = Path.Combine(d, "travel-memory.json");
            var w = new AIRecordWriter(false) { MaxRestarts = 1, OnDequeue = () => throw new InvalidOperationException("test: the thread dies"), BeforeSwap = _ => Log("swap") };
            w.Replace(p, Body("one"), null, null, null, () => Log("done")); w.Flush(5000);
            string died = Said();
            w.Replace(p, Body("two"), null, null, null, () => Log("done")); w.Flush(5000);
            SpinUntil(() => w.Degraded);
            string diedAgain = Said();
            w.Replace(p, Body("three"), null, null, null, () => Log("done"));
            string posting = Said();
            Program.Check(died == "write,swap,done" && diedAgain == "write,swap,done" && w.Degraded && posting == "write,swap,done" && File.ReadAllText(p) == "three",
                $"RW18g. the writer thread dies with the item in hand, and the writes on the posting thread after it: given back once each ({died} / {diedAgain} / {posting})");
        }
        {
            string p = Path.Combine(NewDir("stream-size"), "travel-memory.json");
            var w = new AIRecordWriter(true) { RetryDelaysMs = new[] { 1 } };
            w.Replace(p, Body(new string('가', 2048), 1), System.Text.Encoding.UTF8);
            string line = w.WindowLine();
            Said();
            Program.Check(line.StartsWith("ops 1 (2 KB,") && new FileInfo(p).Length == 3 + 3 * 2048, "RW18h. the window's size is the characters of the write that went, once (not its bytes, not the failed try): " + line);
        }
    }

    // 120 goals with downs and events; the clock fixed so two runs write the same bytes (but the session id)
    static ExpRecorder Play(string dir, AIRecordWriter w, List<string> logs, int seed)
    {
        var r = new ExpRecorder(dir, "w1", "claude") { Clock = () => 1_800_000_000, Writer = w, Log = logs.Add, RotateBytes = 16 * 1024 };
        r.Load();
        for (int i = 0; i < 120; i++)
        {
            var tok = new object();
            var c = new ExpCond { area = "Slime", cell = "1,2", toolLv = i % 3 };
            r.GoalStart(tok, null, "gather:CopperOre", "gather", "CopperOre", 5, i % 2 == 0 ? "llm:claude#" + i : "host", c, 0);
            r.Play += 30;
            if (i % 5 == 0) r.Down(new List<string> { "Caveling" }, "test", c);
            r.Event("chat", r.Open?.run, null, "host", "{\"text\":\"hi " + i + "\"}");
            r.GoalEnd(tok, i % 3 == 0 ? "goal done" : "더 모을 곳을 찾지 못함", i % 3 == 0 ? "completed" : "unknown", "", i % 5, c);
            if (i % 10 == 0) r.SaveState();
        }
        return r;
    }
}
