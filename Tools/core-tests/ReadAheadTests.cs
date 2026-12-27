using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

// travelload (2026-11-16, work/2026-11/2026-11-15-플레이끊김/prep368.md A1, travelload-impl.md): travel-memory.json read and
// parsed off the main thread at the join (Core/AIReadAhead.cs), taken by AITravel.Ensure. What the read ahead gives is what
// the old synchronous read (AIRecords.WaitPath, File.Exists, File.ReadAllText UTF-8) gives at the first use; a finished read
// is taken with no file access on the main thread; a running one is waited for; a post for the file since the start, a
// writer wait that ran out, a .old alone or a read error send the main thread the old way.
public static class ReadAheadTests
{
    static readonly List<string> _roots = new List<string>();
    static string NewDir(string name)
    {
        string root = Path.Combine(Path.GetTempPath(), "ra-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8)); _roots.Add(root);
        string d = Path.Combine(root, name);
        Directory.CreateDirectory(d);
        return d;
    }

    sealed class Parsed { public string Text; public int Cells; public int ThreadId; }
    static Parsed Parse(string text)
    {
        if (text.Contains("BAD")) throw new FormatException("bad json");
        return new Parsed { Text = text, Cells = text.Count(c => c == ','), ThreadId = Thread.CurrentThread.ManagedThreadId };
    }
    // the old AITravel.Ensure's read (dde56ad2 AITravel.cs:59-63): the writer's wait, then the file if it is there
    static string OldRead(AIRecordWriter w, string path)
    {
        w.WaitPath(path, 5000);
        return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
    }
    // a travel-memory.json of the size of Claude's (285 KB): JsonUtility.ToJson of MemoryData (v4)
    static string BigJson(int cells, int seed)
    {
        var sb = new StringBuilder("{\"version\":4,\"xy\":[");
        for (int i = 0; i < cells; i++) sb.Append(i == 0 ? "" : ",").Append((i * 7 + seed) % 400 - 200).Append(',').Append((i * 13) % 300 - 150);
        sb.Append("],\"walk\":[");
        for (int i = 0; i < cells; i++) sb.Append(i == 0 ? "" : ",").Append((i + seed) % 3 == 0 ? "false" : "true");
        sb.Append("],\"exitKeys\":[\"g:1,2:E\"],\"exitVisits\":[1],\"exitSteps\":[4],\"exitSeq\":[1],\"exitOutcomes\":[\"막다른 곳\"],\"areaIds\":[1],\"areaAnchors\":[0,0],\"areaVisits\":[2],\"areaSeq\":[1]}");
        return sb.ToString();
    }

    public static void Run()
    {
        try { RunAll(); }
        finally { foreach (var r in _roots) try { Directory.Delete(r, true); } catch { } _roots.Clear(); }
    }

    static void RunAll()
    {
        int main = Thread.CurrentThread.ManagedThreadId;
        var utf8 = new UTF8Encoding(false);
        // ---------------------------------------------------------------- RA1 the reader = File.ReadAllText(path, UTF-8)
        {
            string d = NewDir("reader");
            string big = BigJson(23000, 1);
            var cases = new List<(string name, byte[] bytes)>
            {
                ("empty", new byte[0]),
                ("ascii", utf8.GetBytes("{\"version\":4}")),
                ("korean", utf8.GetBytes("{\"exitOutcomes\":[\"막다른 곳\"]}")),
                ("bom", new UTF8Encoding(true).GetPreamble().Concat(utf8.GetBytes("{\"a\":1}")).ToArray()),
                ("utf-16 bom", Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("{\"a\":2}")).ToArray()),
                ("bad bytes", utf8.GetBytes("{\"a\":\"").Concat(new byte[] { 0xFF, 0xFE, 0xC3 }).Concat(utf8.GetBytes("\"}")).ToArray()),
                ("crlf", utf8.GetBytes("{\r\n\"a\":1\r\n}\r\n")),
                ("285 KB", utf8.GetBytes(big)),
            };
            var bad = new List<string>();
            foreach (var c in cases)
            {
                string p = Path.Combine(d, c.name.Replace(' ', '_') + ".json");
                File.WriteAllBytes(p, c.bytes);
                string got = AIReadAheadFiles.Disk(p, out long bytes);
                if (got != File.ReadAllText(p, Encoding.UTF8) || bytes != c.bytes.Length) bad.Add(c.name);
            }
            Program.Check(bad.Count == 0 && big.Length > 280000, $"RA1. the read ahead's reader gives File.ReadAllText(path, UTF-8)'s text and the file's length ({cases.Count} files: empty, BOM, UTF-16 BOM, bad bytes, {big.Length / 1024} KB){(bad.Count > 0 ? " — differ: " + string.Join(", ", bad) : "")}");
        }

        // ---------------------------------------------------------------- RA2 = the old read; a pending write is waited for
        {
            string d = NewDir("same");
            string p = Path.Combine(d, "travel-memory.json");
            var bad = new List<string>();
            // (a) the file as it is, (b) no file, (c) a replace still queued at the start (held writer), (d) a write done before
            foreach (var kind in new[] { "file", "none", "queued", "written" })
            {
                var w = new AIRecordWriter(false);
                if (File.Exists(p)) File.Delete(p);
                string before = BigJson(15000, 2), after = BigJson(15100, 3);
                var gate = new ManualResetEventSlim(kind != "queued");
                w.BeforeWrite = (_, __) => gate.Wait(5000);
                if (kind == "file") File.WriteAllText(p, before, utf8);
                if (kind == "queued") { File.WriteAllText(p, before, utf8); w.Replace(p, after, utf8); }
                if (kind == "written") { w.Replace(p, after, utf8); w.Flush(5000); }
                var a = AIReadAhead<Parsed>.Start(w, "world", p, Parse);
                if (kind == "queued") { Thread.Sleep(80); if (a.Done) bad.Add("queued: done before the writer"); gate.Set(); }
                bool took = a.TryTake(w, 10000, out double waited, out string why);
                string old = OldRead(w, p);
                string got = a.Present ? a.Value?.Text : null;
                if (!took || got != old || (kind == "none") == a.Present) bad.Add($"{kind}: took {took} ({why}), same {got == old}, present {a.Present}");
                if (a.Present && (a.Value.ThreadId == main || a.ThreadId == main || a.Bytes != new FileInfo(p).Length)) bad.Add(kind + ": parsed on the main thread or wrong bytes");
                if (kind == "queued" && (got != after || a.WriterMs < 40)) bad.Add($"queued: not the queued content or no wait ({a.WriterMs:F0} ms)");
                w.Stop(2000);
            }
            Program.Check(bad.Count == 0, "RA2. the read ahead's text = the old synchronous read's at the first use (a file, none, a replace queued at the start — waited for off the main thread —, a write done before), parsed on the pool thread" + (bad.Count > 0 ? " — " + string.Join("; ", bad) : ""));
        }

        // ---------------------------------------------------------------- RA3 a finished read: no file access on the main thread
        {
            string d = NewDir("noio");
            string p = Path.Combine(d, "travel-memory.json");
            File.WriteAllText(p, BigJson(18000, 4), utf8);
            var w = new AIRecordWriter(false);
            var calls = new List<(string what, int thread)>();
            Func<string, bool> exists = q => { lock (calls) calls.Add(("exists " + Path.GetFileName(q), Thread.CurrentThread.ManagedThreadId)); return File.Exists(q); };
            AIReadAheadFiles.ReadText read = (string q, out long b) => { lock (calls) calls.Add(("read " + Path.GetFileName(q), Thread.CurrentThread.ManagedThreadId)); return AIReadAheadFiles.Disk(q, out b); };
            var a = AIReadAhead<Parsed>.Start(w, "world", p, Parse, 5000, exists, read);
            bool ended = a.WaitDone(10000);
            int n0; lock (calls) n0 = calls.Count;
            var sw = Stopwatch.StartNew();
            bool took = a.TryTake(w, 10000, out double waited, out string why);
            double takeMs = sw.Elapsed.TotalMilliseconds;
            int onMain; lock (calls) onMain = calls.Count(c => c.thread == main);
            Program.Check(ended && took && waited == 0 && onMain == 0 && n0 == 2 && calls.Count == 2 && a.Value.Text == File.ReadAllText(p, Encoding.UTF8),
                $"RA3. a finished read ahead is taken with no file call on the main thread (file calls {calls.Count}, all on the pool thread: {string.Join(", ", calls.Select(c => c.what))}; main-thread calls {onMain}; take {takeMs:F3} ms, waited {waited})");
            w.Stop(2000);
        }

        // ---------------------------------------------------------------- RA4 a running read is waited for (and a cap)
        {
            string d = NewDir("wait");
            string p = Path.Combine(d, "travel-memory.json");
            string text = BigJson(9000, 5);
            File.WriteAllText(p, text, utf8);
            var w = new AIRecordWriter(false);
            var hold = new ManualResetEventSlim(false);
            AIReadAheadFiles.ReadText slow = (string q, out long b) => { hold.Wait(10000); return AIReadAheadFiles.Disk(q, out b); };
            var a = AIReadAhead<Parsed>.Start(w, "world", p, Parse, 5000, null, slow);
            var release = new Thread(() => { Thread.Sleep(150); hold.Set(); }) { IsBackground = true }; release.Start();
            bool notYet = !a.Done;
            bool took = a.TryTake(w, 10000, out double waited, out string why);
            bool okA = notYet && took && waited >= 120 && waited < 5000 && a.Value.Text == text;
            // the cap: a read that does not end in time sends the main thread the old way (said)
            var hold2 = new ManualResetEventSlim(false);
            AIReadAheadFiles.ReadText stuck = (string q, out long b) => { hold2.Wait(10000); return AIReadAheadFiles.Disk(q, out b); };
            var a2 = AIReadAhead<Parsed>.Start(w, "world", p, Parse, 5000, null, stuck);
            bool took2 = a2.TryTake(w, 100, out double waited2, out string why2);
            hold2.Set(); a2.WaitDone(5000);
            Program.Check(okA && !took2 && waited2 >= 90 && why2 != null && why2.Contains("did not end"),
                $"RA4. the first use waits for a read ahead still running ({waited:F0} ms for a read held 150 ms, the file's text) and goes the old way past its cap ({waited2:F0} ms: '{why2}')");
            w.Stop(2000);
        }

        // ---------------------------------------------------------------- RA5 writes racing the read ahead
        {
            string d = NewDir("race");
            string p = Path.Combine(d, "travel-memory.json");
            var bad = new List<string>();
            // (a) a post for the file after the read ahead ended, before the first use: the old way, which reads the new content
            {
                var w = new AIRecordWriter(false);
                File.WriteAllText(p, BigJson(8000, 6), utf8);
                var a = AIReadAhead<Parsed>.Start(w, "world", p, Parse);
                a.WaitDone(10000);
                string newer = BigJson(8100, 7);
                w.Replace(p, newer, utf8);
                bool took = a.TryTake(w, 10000, out _, out string why);
                if (took || why == null || !why.Contains("written since") || OldRead(w, p) != newer) bad.Add($"after: took {took} ({why})");
                w.Stop(2000);
            }
            // (b) a post while the read ahead reads (its read held): the old way
            {
                var w = new AIRecordWriter(false);
                File.WriteAllText(p, BigJson(8000, 8), utf8);
                var hold = new ManualResetEventSlim(false);
                AIReadAheadFiles.ReadText slow = (string q, out long b) => { hold.Wait(10000); return AIReadAheadFiles.Disk(q, out b); };
                var a = AIReadAhead<Parsed>.Start(w, "world", p, Parse, 5000, null, slow);
                Thread.Sleep(30);
                string newer = BigJson(8200, 9);
                w.Replace(p, newer, utf8);
                hold.Set();
                bool took = a.TryTake(w, 10000, out _, out string why);
                if (took || OldRead(w, p) != newer) bad.Add($"during: took {took} ({why})");
                a.WaitDone(5000); w.Stop(2000);
            }
            // (c) another file's post (another member, memory.json) does not spoil it
            {
                var w = new AIRecordWriter(false);
                string text = BigJson(8000, 10);
                File.WriteAllText(p, text, utf8);
                var a = AIReadAhead<Parsed>.Start(w, "world", p, Parse);
                w.Replace(Path.Combine(d, "memory.json"), "{}", utf8);
                w.Replace(Path.Combine(d, "..", "other", "travel-memory.json"), "{}", utf8);
                bool took = a.TryTake(w, 10000, out _, out string why);
                if (!took || a.Value.Text != text) bad.Add($"other file: took {took} ({why})");
                w.Stop(2000);
            }
            // (d) the writer's wait runs out on the pool thread: the old way; the main thread's waits are neither shortened nor counted
            {
                var w = new AIRecordWriter(false) { ShortWaitMs = 50 };
                var gate = new ManualResetEventSlim(false);
                w.BeforeWrite = (_, __) => gate.Wait(10000);
                w.Replace(p, BigJson(8000, 11), utf8);
                w.WindowLine();
                var a = AIReadAhead<Parsed>.Start(w, "world", p, Parse, 100);
                a.WaitDone(5000);
                bool took = a.TryTake(w, 10000, out _, out string why);
                string line = w.WindowLine();
                var release = new Thread(() => { Thread.Sleep(300); gate.Set(); }) { IsBackground = true }; release.Start();
                var sw = Stopwatch.StartNew();
                bool mainOk = w.WaitPath(p, 5000);   // the main thread's own wait after it: its full time (not ShortWaitMs)
                long ms = sw.ElapsedMilliseconds;
                if (took || why == null || !why.Contains("ran out") || !line.Contains("main-thread waits 0 ") || !mainOk || ms < 200)
                    bad.Add($"writer timeout: took {took} ({why}), window '{line.Substring(line.IndexOf("main-thread"))}', main wait {mainOk} {ms} ms");
                w.Stop(2000);
            }
            Program.Check(bad.Count == 0, "RA5. writes racing the read ahead: a post for the file after it or during it sends the first use the old way (new content); other files' posts do not; a writer wait that ran out off the main thread goes the old way without shortening or counting the main thread's waits" + (bad.Count > 0 ? " — " + string.Join("; ", bad) : ""));
        }

        // ---------------------------------------------------------------- RA6 a .old alone, a read error, a parse error, no writer post
        {
            string d = NewDir("odd");
            string p = Path.Combine(d, "travel-memory.json");
            var w = new AIRecordWriter(false);
            File.WriteAllText(p + ".old", "{}", utf8);
            var a1 = AIReadAhead<Parsed>.Start(w, "world", p, Parse);
            bool t1 = a1.TryTake(w, 10000, out _, out string why1);
            File.Delete(p + ".old");
            File.WriteAllText(p, "{}", utf8);
            AIReadAheadFiles.ReadText fails = (string q, out long b) => throw new IOException("sharing violation");
            var a2 = AIReadAhead<Parsed>.Start(w, "world", p, Parse, 5000, null, fails);
            bool t2 = a2.TryTake(w, 10000, out _, out string why2);
            File.WriteAllText(p, "{BAD", utf8);
            var a3 = AIReadAhead<Parsed>.Start(w, "world", p, Parse);
            bool t3 = a3.TryTake(w, 10000, out _, out _);
            Program.Check(t1 && why1 == null && a1.Present && a1.Value.Text == "{}" && a1.Source == p + ".old" && !t2 && why2.Contains("read failed") && t3 && a3.Present && a3.Value == null && a3.Error is FormatException && a3.Seq == 0,
                $"RA6. only a .old: read from it; a read error: not taken ('{why2}'); a parse error is kept for the first use (the old read logged it the same way)");
            w.Stop(2000);
        }

        // ---------------------------------------------------------------- RA7 the wiring (AITravel, AIPlayerSpikeMod)
        {
            string root = Repo.Root;
            string scripts = Path.Combine(root, "Assets", "AIPlayerSpike", "Scripts");
            string tr = File.ReadAllText(Path.Combine(scripts, "AITravel.cs"));
            string mod = File.ReadAllText(Path.Combine(scripts, "AIPlayerSpikeMod.cs"));
            int prepare = mod.IndexOf("if (!AICharacterStore.Prepare(AiName, AiCharacterGuid, worldId))", StringComparison.Ordinal);
            int ahead = mod.IndexOf("AITravel.ReadAhead();", StringComparison.Ordinal);
            int withdraw = mod.IndexOf("AIShare.Withdraw(AIAgent.Cur.Name);", StringComparison.Ordinal);
            int drop = mod.IndexOf("DropJoinReads();", Math.Max(0, withdraw), StringComparison.Ordinal);
            bool ok = prepare > 0 && ahead > prepare && ahead < mod.IndexOf("private static World CreateNamedThinClientWorld", StringComparison.Ordinal)
                && drop > withdraw && drop < mod.IndexOf("ThinIf = default;", StringComparison.Ordinal)
                && tr.Contains("if (s.Path != null) using (AIFrameProf.S(\"travel.load\")) Load(s, ahead);")
                && tr.Contains("ahead.Key != s.World || !string.Equals(ahead.Path, s.Path, StringComparison.Ordinal)")
                && tr.Contains("ahead.TryTake(AIRecords.Writer, TakeWaitMs, out waited, out why)")
                && mod.Contains("if (s == Stage.Stopped) DropJoinReads();")
                && mod.Contains("private static void DropJoinReads() { AITravel.DropReadAhead(); AIExperience.DropReadAhead(); }")
                && mod.IndexOf("AIExperience.ReadAhead();", StringComparison.Ordinal) > ahead
                && tr.Contains("TakeFilled(s, ahead.Value)") && tr.Contains("Fill(s, d);")
                && tr.Contains("private static State ParseFilled(string text) { var f = new State(); Fill(f, Parse(text)); return f; }")
                && tr.Contains("AIRecords.WaitPath(s.Path, \"travel-memory.json load\");") && tr.Contains("var d = JsonUtility.FromJson<MemoryData>(text);")
                && tr.Contains("private static MemoryData Parse(string text) => JsonUtility.FromJson<MemoryData>(text);")
                && tr.Contains("(AIAgent.Cur.Slots[AISlot.Travel] as State)?.World == world")
                && tr.Contains("TRAVEL loaded for world {s.World}: cells {s.Map.Count}, exits {s.Exits.Count}, areas {s.Areas.Areas.Count}")
                && tr.Contains("AIFrameProf.Add(\"travel.load.wait\", waited)");
            // the fill: the old Ensure's lines, one place
            bool oneFill = tr.Split(new[] { "s.Map[c] = walk; s.Grid.Set(c, walk && !og); s.MapRev++;" }, StringSplitOptions.None).Length == 2
                && tr.Split(new[] { "File.ReadAllText(" }, StringSplitOptions.None).Length == 2;
            Program.Check(ok && oneFill, "RA7. wiring: the join starts the read ahead after the character file (Step1), the leaving and a join that stopped drop it; Ensure takes it only for its world and path (travel.load, travel.load.wait, the TRAVEL loaded line), else the old way (WaitPath, File.ReadAllText, the same JsonUtility parse); one fill for both");
        }

        // ---------------------------------------------------------------- RA8 hitchport 검수 L1: no timeout, no main-thread reread
        // AITravel.TakeWaitMs is -1: a first Ensure that comes before the join settled the read waits for a running read ahead
        // until it ends and takes it — "did not end" never sends it the old way (a second whole read on the main thread).
        // The value is AITravel.cs's own (read from the source), run through the same TryTake with a read held past
        // WaitDone's 1 s slice.
        {
            string tr = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AITravel.cs"));
            var m = System.Text.RegularExpressions.Regex.Match(tr, @"public const int TakeWaitMs = (-?\d+);");
            int takeWait = m.Success ? int.Parse(m.Groups[1].Value) : int.MinValue;
            string d = NewDir("nolimit");
            string p = Path.Combine(d, "travel-memory.json");
            string text = BigJson(9000, 8);
            File.WriteAllText(p, text, utf8);
            var w = new AIRecordWriter(false);
            var hold = new ManualResetEventSlim(false);
            AIReadAheadFiles.ReadText slow = (string q, out long b) => { hold.Wait(20000); return AIReadAheadFiles.Disk(q, out b); };
            var a = AIReadAhead<Parsed>.Start(w, "world", p, Parse, 5000, null, slow);
            var release = new Thread(() => { Thread.Sleep(1200); hold.Set(); }) { IsBackground = true }; release.Start();
            double waited = 0; string why = "not run";
            bool took = m.Success && takeWait < 0 && a.TryTake(w, takeWait, out waited, out why);
            hold.Set(); a.WaitDone(5000);
            // the old way after a wait is left only for the read ahead's own reasons (no "did not end" branch in Load)
            bool noCapLine = !tr.Contains("TakeWaitMs = 10000") && tr.Contains("ahead.TryTake(AIRecords.Writer, TakeWaitMs, out waited, out why)");
            Program.Check(takeWait == -1 && took && why == null && waited >= 1100 && a.Value != null && a.Value.Text == text && noCapLine,
                $"RA8. 검수 L1: AITravel.TakeWaitMs = {(m.Success ? takeWait.ToString() : "not found")} (-1): the first Ensure waits for a read ahead held 1.2 s until it ends ({waited:F0} ms) and takes it (took {took}, why '{why}') — no timeout, no second read on the main thread");
            w.Stop(2000);
        }

        // ---------------------------------------------------------------- RA11 a join's reads: read again in the background, never waited for
        {
            string d = NewDir("settle"), p = Path.Combine(d, "travel-memory.json");
            File.WriteAllText(p, "{\"a\":1}", utf8);
            var w = new AIRecordWriter(false);
            double worst = 0; int asked = 0; var said = new List<string>(); var askMs = new List<double>();
            bool Settle(ref AIReadAhead<Parsed> a) { long t = Stopwatch.GetTimestamp(); bool ok = AIReadAhead<Parsed>.Settle(ref a, w, out string why); askMs.Add((Stopwatch.GetTimestamp() - t) * 1000.0 / Stopwatch.Frequency); worst = Math.Max(worst, askMs[askMs.Count - 1]); asked++; if (why != null) said.Add(why); return ok; }
            void Until(ref AIReadAhead<Parsed> a) { for (int i = 0; i < 4000 && !Settle(ref a); i++) Thread.Sleep(2); }
            // a disk that holds the read: not settled, the main thread goes on
            var hold = new ManualResetEventSlim(false);
            AIReadAheadFiles.ReadText slow = (string q, out long b) => { hold.Wait(20000); return AIReadAheadFiles.Disk(q, out b); };
            var a1 = AIReadAhead<Parsed>.Start(w, "world", p, Parse, 5000, null, slow);
            bool early = false; for (int i = 0; i < 50; i++) { early |= Settle(ref a1); Thread.Sleep(2); }
            // a wait would be in every ask of a held read; one slow ask is the machine's (the median of the held asks tells them apart)
            askMs.Sort(); double heldMedian = askMs[askMs.Count / 2];
            hold.Set(); Until(ref a1);
            bool slowOk = !early && a1.TryTake(w, 0, out double waited, out _) && waited == 0 && a1.Value.Text == "{\"a\":1}";
            // a post after the start: read again, the new content
            var a2 = AIReadAhead<Parsed>.Start(w, "world", p, Parse); a2.WaitDone(5000);
            w.Replace(p, "{\"a\":2}"); Until(ref a2);
            bool postOk = a2.TryTake(w, 0, out _, out _) && a2.Value.Text == "{\"a\":2}" && said.Count == 1 && said[0] == "written since the read ahead";
            // the writer still busy past the read's wait: again until it is done
            said.Clear(); var gate = new ManualResetEventSlim(false); w.BeforeWrite = (q, t) => gate.Wait(20000); w.Replace(p, "{\"a\":3}");
            var a3 = AIReadAhead<Parsed>.Start(w, "world", p, Parse, 30);
            for (int i = 0; i < 80; i++) { early |= Settle(ref a3); Thread.Sleep(2); }
            gate.Set(); Until(ref a3);
            bool busyOk = !early && a3.TryTake(w, 0, out _, out _) && a3.Value.Text == "{\"a\":3}" && said.Count > 0 && said[0].Contains("ran out");
            // a read that fails: once more; then it is given up, with its error, and not read a third time
            int reads = 0; int main4 = Thread.CurrentThread.ManagedThreadId, onMain4 = 0;
            AIReadAheadFiles.ReadText fails = (string q, out long b) => { Interlocked.Increment(ref reads); if (Thread.CurrentThread.ManagedThreadId == main4) onMain4++; throw new IOException("sharing violation"); };
            var a4 = AIReadAhead<Parsed>.Start(w, "world", p, Parse, 5000, null, fails); Until(ref a4);
            bool failOk = a4.GaveUp && a4.Error is IOException && reads == 2 && onMain4 == 0 && !a4.TryTake(w, 0, out _, out _);
            AIReadAheadFiles.ReadText once = (string q, out long b) => { if (Interlocked.Increment(ref reads) == 3) throw new IOException("sharing violation"); return AIReadAheadFiles.Disk(q, out b); };
            var a5 = AIReadAhead<Parsed>.Start(w, "world", p, Parse, 5000, null, once); Until(ref a5);
            bool onceOk = !a5.GaveUp && a5.TryTake(w, 0, out _, out _) && a5.Value.Text == "{\"a\":3}";
            AIReadAhead<Parsed> none = null;
            Program.Check(slowOk && postOk && busyOk && failOk && onceOk && Settle(ref none) && heldMedian < 1,
                $"RA11. a join's read is asked for, never waited for (50 asks of a held read, median {heldMedian:F3} ms; {asked} asks in all, the longest {worst:F2} ms): read again after a post and after a busy writer; a failed one once more, then given up ({slowOk} {postOk} {busyOk} {failOk} {onceOk})");
            string mod = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIPlayerSpikeMod.cs"));
            Program.Check(mod.Contains("if (now - _stageSince >= 5f && JoinReadsReady(now))") && new[] { "AITravel.ReadAheadSettled(", "AIExperience.ReadAheadSettled(", "AIBase.BasesSettled(", "AIPlanner.ReadAheadSettled(" }.All(mod.Contains),
                "RA12. wiring: every member acts only once all it reads at its join is settled");
            w.Stop(2000);
        }

        // ---------------------------------------------------------------- RA9 one work over several files
        {
            string d = NewDir("several");
            string e = Path.Combine(d, "events.jsonl"), g = Path.Combine(d, "goals.jsonl");
            var w = new AIRecordWriter(false);
            var gate = new ManualResetEventSlim(false);
            w.BeforeWrite = (q, t) => gate.Wait(20000);
            w.Append(e, "e1\n"); w.Append(g, "g1\n");
            var a = AIReadAhead<string>.StartWork(w, "world", e, () => File.ReadAllText(g), more: new[] { e, g });
            Thread.Sleep(100);
            bool early = a.Done;
            gate.Set();
            bool took = a.TryTake(w, 10000, out _, out string why);
            var b = AIReadAhead<string>.StartWork(w, "world", e, () => File.ReadAllText(g), more: new[] { e, g });
            b.WaitDone(10000);
            w.Append(g, "g2\n");
            bool stale = b.TryTake(w, 10000, out _, out string whyB);
            Program.Check(!early && took && why == null && a.Value == "g1\n" && !stale && whyB == "written since the read ahead",
                "RA9. a work over several files starts after the queued writes of each, and a post for any of them refuses it");
            w.Stop(2000);
        }

        // ---------------------------------------------------------------- RA10 the experience files read on a pool thread
        {
            const long T = 1_800_000_000;
            string Run(string run, string key, long ev0, long ev1) => new ExpRun { run = run, sess = "old", key = key, kind = key.Split(':')[0], item = key.Split(':')[1], outcome = "completed", ev0 = ev0, ev1 = ev1, t0 = T, t1 = T }.ToJson();
            string Ev(long id, string kind, string run, string data) => $"{{\"id\":{id},\"sess\":\"old\",\"t\":{T},\"play\":{id},\"world\":\"w1\",\"char\":\"claude\",\"kind\":\"{kind}\",\"run\":\"{run}\",\"ents\":[],\"src\":\"game\",\"d\":{data}}}";
            string first = Run("r1", "gather:Wood", 1, 2), second = Run("r2", "gather:Stone", 3, 4);
            string State(string open) => $"{{\"v\":1,\"next\":6,\"play\":5,\"open\":{open},\"items\":[\"Wood\"],\"bosses\":[\"SlimeBoss\"],\"areas\":[\"Slime\"]}}";
            ExpRecorder Load(string name, string goals, string state, string bak, bool cut, bool ahead, out string dir, out List<string> writes)
            {
                dir = NewDir(name);
                File.WriteAllText(Path.Combine(dir, "events.jsonl"), Ev(2, "goal_end", "r1", first) + "\n" + Ev(4, "goal_end", "r2", second) + (cut ? "\n{\"id\":5,\"se" : "\n"), utf8);
                File.WriteAllText(Path.Combine(dir, "goals.jsonl"), goals, utf8);
                if (state != null) File.WriteAllText(Path.Combine(dir, "exp_state.json"), state, utf8);
                if (bak != null) File.WriteAllText(Path.Combine(dir, "exp_state.json.bak"), bak, utf8);
                var seen = new List<string>(); writes = seen;
                var w = new AIRecordWriter(true) { BeforeWrite = (q, t) => seen.Add(Path.GetFileName(q)) };
                var r = new ExpRecorder(dir, "w1", "claude") { Clock = () => T, Writer = w };
                if (!ahead) { r.Load(); return r; }
                var files = new ExpRecorder(dir, "w1", "claude");
                var a = AIReadAhead<ExpLoadRead>.StartWork(w, "w1", files.EventsPath, files.ReadFiles, more: files.ReadPaths);
                bool took = a.TryTake(w, 10000, out _, out string why);
                if (!took) throw new Exception("not taken: " + why);
                if (a.ThreadId == main || seen.Count != 0 || files.Loaded) throw new Exception("ReadFiles ran on the main thread, wrote or loaded");
                r.Load(a.Value, null);
                return r;
            }
            string All(string dir, ExpRecorder r) => string.Join("|", new[] { "events.jsonl", "goals.jsonl", "exp_state.json" }.Select(f => File.ReadAllText(Path.Combine(dir, f)))).Replace(r.Sess, "SESS")
                + "|" + string.Join(",", r.Book.ByKey.Keys) + "|" + string.Join(",", r.Book.Rows.Select(x => x.run)) + "|" + r.NextId + "|" + r.Play + "|" + r.LoadNote + "|" + string.Join(",", r.Items) + "/" + string.Join(",", r.Bosses) + "/" + string.Join(",", r.Areas) + "|" + r.LoadClosed?.Run;
            string left = State(Run("r3", "gather:Clay", 5, 0));
            var cases = new (string name, string goals, string state, string bak, bool cut)[] {
                ("whole", first + "\n" + second + "\n", State("null"), null, false),
                ("badline", first.Substring(0, 20) + "\n" + second + "\n", State("null"), null, false),
                ("missing-run", second + "\n", State("null"), null, false),
                ("open", first + "\n" + second + "\n", left, null, false),
                ("bak", first + "\n" + second + "\n", "{\"v\":1,\"ne", left, false),
                ("nostate-cut", first + "\n" + second + "\n", null, null, true) };
            var bad = new List<string>(); var keys = new Dictionary<string, string>(); var goalsWritten = new Dictionary<string, bool>(); var closed = new Dictionary<string, string>();
            foreach (var c in cases)
            {
                var r1 = Load(c.name + "-main", c.goals, c.state, c.bak, c.cut, false, out string d1, out var w1);
                var r2 = Load(c.name + "-ahead", c.goals, c.state, c.bak, c.cut, true, out string d2, out var w2);
                if (All(d1, r1) != All(d2, r2) || !w1.SequenceEqual(w2)) bad.Add(c.name);
                keys[c.name] = string.Join(",", r2.Book.ByKey.Keys); goalsWritten[c.name] = w2.Contains("goals.jsonl");
                closed[c.name] = File.ReadAllLines(Path.Combine(d2, "events.jsonl")).Count(l => l.Contains("\"kind\":\"goal_end\"") && l.Contains("\"run\":\"r3\"") && l.Contains("\"outcome\":\"unknown\"")) + "/" + r2.Book.Has("r3") + "/" + (r2.Open == null);
            }
            Program.Check(bad.Count == 0, $"RA10a. the experience files read on a pool thread and taken = read by Load: the same values, files and order of writes ({(bad.Count == 0 ? "6 cases" : string.Join(", ", bad))})");
            Program.Check(keys["badline"] == "gather:Wood,gather:Stone" && keys["missing-run"] == "gather:Wood,gather:Stone", $"RA10b. a repaired run's key stands in end order ({keys["badline"]} / {keys["missing-run"]})");
            Program.Check(!goalsWritten["whole"] && goalsWritten["badline"] && goalsWritten["missing-run"] && !goalsWritten["nostate-cut"], "RA10c. goals.jsonl is written again only when a run was repaired (not for a rebuilt state)");
            Program.Check(closed["open"] == "1/True/True" && closed["bak"] == "1/True/True" && closed["whole"] == "0/False/True", $"RA10e. a run a session left open is closed once as unknown, from exp_state.json or its .bak ({closed["open"]} / {closed["bak"]})");
            string exp = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIExperience.cs"));
            Program.Check(exp.Contains("ahead.TryTake(AIRecords.Writer, -1, out waited, out why)") && exp.Contains("r.Load(ahead.Value, stale);") && exp.Contains("else { r.Load(stale);") && exp.Contains("if (s.rec != null && s.world == w) return;   // held") && exp.Contains("else if (ahead != null && ahead.GaveUp) throw new System.IO.IOException(why, ahead.Error);"),
                "RA10d. wiring: Rec takes the read ahead of its world, else Load reads the files; none is started while the record is held");
        }
    }
}
