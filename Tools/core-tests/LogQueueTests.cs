using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// logbg (2026-11-14, work/2026-11/2026-11-13-준비계산-나누기/logbg-impl-1.md): the mod's Player.log lines go to one writer
// thread (Core/AILogQueue.cs) and the switch files are looked at by a poll thread whose snapshot the main thread reads
// (Core/AIFileWatch.cs). LQ: order, several posting threads, flush / stop, backpressure, a dying thread, the same bytes as
// the synchronous path, a slow sink (the C: stall) against the main thread's post time. FW: the snapshot against
// File.Exists, Set, a slow disk against the main thread's read time. LS: the mod's wiring (source).
public static class LogQueueTests
{
    static readonly List<string> _roots = new List<string>();
    static string NewDir(string name)
    {
        string d = Path.Combine(Path.GetTempPath(), "lq-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8), name);
        _roots.Add(Path.GetDirectoryName(d));
        Directory.CreateDirectory(d);
        return d;
    }
    static void SpinUntil(Func<bool> ok, int ms = 5000) { var sw = Stopwatch.StartNew(); while (!ok() && sw.ElapsedMilliseconds < ms) Thread.Sleep(1); }
    static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run()
    {
        try { Queue(); Watch(); Wiring(); }
        finally { foreach (var r in _roots) try { Directory.Delete(r, true); } catch { } _roots.Clear(); }
    }

    // a sink that collects (kind, line) in the order it is called
    sealed class Collect
    {
        public readonly List<(int kind, string line)> Got = new List<(int, string)>();
        public int CallerThread = -1;
        public void Sink(int k, string l) { lock (Got) { Got.Add((k, l)); CallerThread = Thread.CurrentThread.ManagedThreadId; } }
        public int Count { get { lock (Got) return Got.Count; } }
        public List<string> Lines { get { lock (Got) return Got.Select(x => x.line).ToList(); } }
    }

    static void Queue()
    {
        // ---------------------------------------------------------------- LQ1 order (one posting thread)
        {
            var c = new Collect();
            var q = new AILogQueue(c.Sink) { Capacity = 1000000 };   // order, not the cap (LQ4)
            var want = new List<string>();
            for (int i = 0; i < 10000; i++) { string l = $"[AIPlayerSpike] t={i / 10.0:F1} @Claude line {i}"; want.Add(l); q.Post(i % 97 == 0 ? AILogQueue.KError : AILogQueue.KLog, l); }
            bool flushed = q.Flush(10000);
            var got = c.Lines;
            Program.Check(flushed && got.SequenceEqual(want) && c.Got.Where((x, i) => x.kind != (i % 97 == 0 ? AILogQueue.KError : AILogQueue.KLog)).Count() == 0,
                $"LQ1a. 10000 lines posted from one thread reach the sink in the posted order with their kind (Log / Error) (got {got.Count})");
            Program.Check(c.CallerThread != Thread.CurrentThread.ManagedThreadId && q.Running && q.Written == 10000 && q.Dropped == 0,
                "LQ1b. the sink runs on the writer thread, not the posting thread; written 10000, dropped 0");
            q.Stop(2000);
            Program.Check(!q.Running, "LQ1c. Stop lets the writer thread end");
            q.Post(AILogQueue.KLog, "after stop");
            Program.Check(q.Flush(2000) && c.Lines.Last() == "after stop", "LQ1d. a post after Stop starts the thread again and is written");
            q.Stop(1000);
        }

        // ---------------------------------------------------------------- LQ2 several posting threads
        {
            var c = new Collect();
            var q = new AILogQueue(c.Sink) { Capacity = 1000000 };   // 12,000 lines from 4 threads can pass the 10,000 cap: order, not the cap (LQ4)
            const int T = 4, N = 3000;
            var threads = Enumerable.Range(0, T).Select(t => new Thread(() => { for (int i = 0; i < N; i++) q.Post(AILogQueue.KLog, $"T{t} {i}"); })).ToList();
            threads.ForEach(x => x.Start()); threads.ForEach(x => x.Join());
            q.Flush(10000);
            var got = c.Lines;
            bool each = Enumerable.Range(0, T).All(t => got.Where(l => l.StartsWith($"T{t} ")).Select(l => int.Parse(l.Split(' ')[1])).SequenceEqual(Enumerable.Range(0, N)));
            Program.Check(got.Count == T * N && got.Distinct().Count() == T * N && each,
                $"LQ2. {T} threads posting {N} lines each: none lost or doubled, every thread's lines in its own order (got {got.Count})");
            q.Stop(1000);
        }

        // ---------------------------------------------------------------- LQ3 flush on stop with a slow sink; bounded waits
        {
            int n = 0;
            var q = new AILogQueue((k, l) => { Thread.Sleep(2); Interlocked.Increment(ref n); });
            for (int i = 0; i < 100; i++) q.Post(AILogQueue.KLog, "x" + i);
            bool ok = q.Stop(5000);
            Program.Check(ok && n == 100 && !q.Running, $"LQ3a. Stop writes everything queued before it returns (slow sink 2 ms a line; written {n}/100)");

            var hold = new ManualResetEventSlim(false);
            var q2 = new AILogQueue((k, l) => hold.Wait(10000));
            q2.Post(AILogQueue.KLog, "held");
            var sw = Stopwatch.StartNew();
            bool f = q2.Flush(150);
            long el = sw.ElapsedMilliseconds;
            bool s = q2.Stop(100);
            Program.Check(!f && el >= 100 && el < 2000 && !s, $"LQ3b. a stuck sink: Flush(150) and Stop(100) give up after their time (flush {el} ms) and say so (false)");
            hold.Set();
            SpinUntil(() => q2.Written == 1);
            Program.Check(q2.Written == 1, "LQ3c. the line held by the stuck sink is still written once the sink returns");
            q2.Stop(1000);
        }

        // ---------------------------------------------------------------- LQ4 backpressure: a full queue drops and counts
        {
            var entered = new ManualResetEventSlim(false); var hold = new ManualResetEventSlim(false);
            var c = new Collect();
            var q = new AILogQueue((k, l) => { if (l == "first") { entered.Set(); hold.Wait(10000); } c.Sink(k, l); }) { Capacity = 100, BacklogWarn = 1000000 };
            q.Post(AILogQueue.KLog, "first");
            entered.Wait(5000);   // the writer holds "first": the queue is empty
            var notices = new List<string>();
            for (int i = 0; i < 150; i++) { string nt = q.Post(AILogQueue.KLog, "l" + i); if (nt != null) notices.Add(nt); }
            Program.Check(q.Queued == 100 && q.Dropped == 50 && notices.Count == 0,
                $"LQ4a. capacity 100 with the writer stuck: 100 lines wait, 50 are dropped and counted, no notice while full (queued {q.Queued}, dropped {q.Dropped})");
            hold.Set();
            q.Flush(5000);
            string after = q.Post(AILogQueue.KLog, "next");
            q.Flush(5000);
            var got = c.Lines;
            Program.Check(after != null && after.StartsWith("LOGQ: 50 line(s) were dropped") && got.Take(101).SequenceEqual(new[] { "first" }.Concat(Enumerable.Range(0, 100).Select(i => "l" + i))) && got.Last() == "next",
                $"LQ4b. the next post that fits returns the dropped-lines notice ('{after}'); the kept lines are in order");
            Program.Check(q.Post(AILogQueue.KLog, "again") == null, "LQ4c. the notice is given once");
            string win = q.WindowLine();
            Program.Check(win.Contains("dropped 50") && win.Contains("lines ") && win.Contains("longest ") && win.Contains("main-thread post max"),
                "LQ4d. the 30 s window line counts the dropped lines: " + win);
            Program.Check(q.WindowLine().Contains("dropped 0"), "LQ4e. the window starts again after each line");
            q.Stop(1000);
        }

        // ---------------------------------------------------------------- LQ5 a backed-up queue gives one notice per window
        {
            var entered = new ManualResetEventSlim(false); var hold = new ManualResetEventSlim(false);
            var q = new AILogQueue((k, l) => { if (l == "first") { entered.Set(); hold.Wait(10000); } }) { BacklogWarn = 10, BacklogEverySecs = 30 };
            q.Post(AILogQueue.KLog, "first"); entered.Wait(5000);
            var notices = new List<(int i, string n)>();
            for (int i = 0; i < 40; i++) { string nt = q.Post(AILogQueue.KLog, "l" + i); if (nt != null) notices.Add((i, nt)); }
            Program.Check(notices.Count == 1 && notices[0].i == 10 && notices[0].n.StartsWith("LOGQ: queue backed up: 11 lines waiting"),
                $"LQ5. BacklogWarn 10: the post that makes 11 waiting returns one notice, none after it within 30 s ({string.Join(" | ", notices.Select(x => x.i + ":" + x.n))})");
            hold.Set(); q.Stop(2000);
        }

        // ---------------------------------------------------------------- LQ6 a sink that throws; a writer thread that dies
        {
            var c = new Collect();
            var q = new AILogQueue((k, l) => { if (l == "bad") throw new IOException("disk"); c.Sink(k, l); });
            q.Post(AILogQueue.KLog, "a"); q.Post(AILogQueue.KLog, "bad"); q.Post(AILogQueue.KLog, "b");
            q.Flush(5000);
            Program.Check(c.Lines.SequenceEqual(new[] { "a", "b" }) && q.SinkFailures == 1 && q.Running,
                "LQ6a. a sink that throws is counted, never thrown back; the next lines go on");

            var c2 = new Collect();
            int dies = 1;
            var q2 = new AILogQueue(c2.Sink) { MaxRestarts = 3 };
            q2.OnDequeue = () => { if (Interlocked.Decrement(ref dies) == 0) throw new InvalidOperationException("boom"); };
            for (int i = 0; i < 5; i++) q2.Post(AILogQueue.KLog, "d" + i);
            q2.Flush(5000);
            string nt = null; for (int i = 5; i < 8 && nt == null; i++) nt = q2.Post(AILogQueue.KLog, "d" + i);
            q2.Flush(5000);
            Program.Check(c2.Lines.SequenceEqual(Enumerable.Range(0, c2.Lines.Count).Select(i => "d" + i)) && c2.Count >= 6 && q2.Restarts == 1 && !q2.Degraded && nt != null && nt.Contains("stopped (InvalidOperationException: boom); started again"),
                $"LQ6b. the writer thread dies outside a line: the line it held is still written in its place, the thread is started again and a later post returns the notice once ({q2.Restarts} restart, '{nt}')");

            var c3 = new Collect();
            var q3 = new AILogQueue(c3.Sink) { MaxRestarts = 1 };
            q3.OnDequeue = () => throw new InvalidOperationException("always");
            var notes = new List<string>();
            for (int i = 0; i < 6; i++) { string n3 = q3.Post(AILogQueue.KLog, "e" + i); if (n3 != null) notes.Add(n3); q3.Flush(2000); }
            Program.Check(q3.Degraded && c3.Lines.SequenceEqual(Enumerable.Range(0, 6).Select(i => "e" + i)) && notes.Any(x => x.Contains("written on the posting thread from now on")),
                $"LQ6c. a thread that keeps dying: after MaxRestarts the lines are written on the posting thread, still all and in order, said once ({string.Join(" | ", notes)})");
        }

        // ---------------------------------------------------------------- LQ7 the same bytes as the synchronous path
        {
            // the lines Log / LogError make (AIPlayerSpikeMod.cs; unchanged text): with a member, without, Korean, an
            // exception's lines after an ERROR, empty text, a long line
            string ex = new InvalidOperationException("나쁨").ToString();
            var lines = new[]
            {
                "[AIPlayerSpike] t=12.3 @Claude DECISION #4 SEND rev=1 trigger='전투 중 계속 다시 판단' goal='없음' candidates=20 | options=20",
                "[AIPlayerSpike] t=0.0 EarlyInit: mod loaded.",
                "[AIPlayerSpike] t=99.9 @Gemini ERROR records: window line failed\n" + ex,
                "[AIPlayerSpike] t=1.0 ",
                "[AIPlayerSpike] t=5.5 @Grok " + new string('가', 5000),
                "[AIPlayerSpike] t=7.0 tab\tand \"quotes\" {json:1} \\ back",
            };
            byte[] Bytes(bool viaQueue)
            {
                var ms = new MemoryStream();
                var w = new StreamWriter(ms, new UTF8Encoding(false)) { NewLine = "\r\n" };
                Action<int, string> playerLog = (k, l) => { w.WriteLine(l); };   // what Unity does with the string: one line per call
                if (!viaQueue) foreach (var l in lines) playerLog(AILogQueue.KLog, l);
                else { var q = new AILogQueue(playerLog); foreach (var l in lines) q.Post(AILogQueue.KLog, l); q.Stop(5000); }
                w.Flush(); return ms.ToArray();
            }
            byte[] a = Bytes(false), b = Bytes(true);
            Program.Check(a.Length > 0 && a.SequenceEqual(b), $"LQ7a. the same lines written straight (the old path) and through the queue give the same bytes ({a.Length} B)");
            var seen = new List<string>();
            var q7 = new AILogQueue((k, l) => seen.Add(l));
            foreach (var l in lines) q7.Post(AILogQueue.KLog, l);
            q7.Stop(5000);
            Program.Check(seen.Count == lines.Length && seen.Zip(lines, (x, y) => ReferenceEquals(x, y)).All(z => z),
                "LQ7b. the sink gets the very string the caller made (no copy, no added prefix or time)");
            // the notice and window lines the mod logs have the mod line's shape (logshape.mjs message(), hitch.mjs t=)
            var re = new Regex(@"\[AIPlayerSpike\] t=-?[\d.]+ (?:@\S+ )?(.*)$");
            var m = re.Match("[AIPlayerSpike] t=301.4 LOGQ 30s: " + new AILogQueue((k, l) => { }).WindowLine() + "; switch poll 20 files, longest round 0.3 ms");
            Program.Check(m.Success && m.Groups[1].Value.StartsWith("LOGQ 30s: lines 0 (0 KB), writer 0.0 ms, longest 0.0 ms, slow (>=30 ms) 0, queue max 0, now 0, dropped 0; main-thread post max 0.000 ms"),
                "LQ7c. the LOGQ window line reads as a mod line (the logshape / hitch regexes): " + m.Groups[1].Value);
        }

        // ---------------------------------------------------------------- LQ8 the C: stall: a slow sink against the post time
        {
            // every 25th line the sink stalls 60 ms (log-stall.md: 30–100 ms on the grid); the poster keeps posting
            int k = 0;
            Action<int, string> stally = (kind, l) => { if (Interlocked.Increment(ref k) % 25 == 0) Thread.Sleep(60); };
            var q = new AILogQueue(stally);
            var posts = new List<double>();
            for (int i = 0; i < 1000; i++)
            {
                long t0 = Stopwatch.GetTimestamp();
                q.Post(AILogQueue.KLog, $"[AIPlayerSpike] t={i / 30.0:F1} @Claude line {i}");
                posts.Add(Ms(Stopwatch.GetTimestamp() - t0));
                if (i % 10 == 0) Thread.Sleep(1);
            }
            int slow = posts.Count(p => p >= 30);   // posts that took a stall's time (30 ms+); a post that waits the sink makes 40
            posts.Sort();
            double p50 = posts[posts.Count / 2], p99 = posts[(int)(posts.Count * 0.99)], max = posts[posts.Count - 1];
            bool flushed = q.Flush(30000);
            string win = q.WindowLine();
            var sync = new AILogQueue(stally, true);
            double syncMax = 0;
            for (int i = 0; i < 50; i++) { long t0 = Stopwatch.GetTimestamp(); sync.Post(AILogQueue.KLog, "s" + i); syncMax = Math.Max(syncMax, Ms(Stopwatch.GetTimestamp() - t0)); }
            Console.WriteLine($"  [bench] 1000 posts with a sink stalling 60 ms every 25th line: post p50 {p50 * 1000:F1} us, p99 {p99 * 1000:F1} us, max {max * 1000:F1} us; the writer: {win}; the old synchronous path's longest call {syncMax:F1} ms");
            // 2026-11-17 (fw4.md): not max < 20 — with the CPU busy (core-tests three at once, as inside the gates) one post was
            // put off by the scheduler for 180 ms. A post that waits the sink waits every 25th line: 40 slow posts and p99 ~60 ms;
            // a post put off by the scheduler is one or two. So: p99 short and at most 3 slow posts.
            Program.Check(flushed && p99 < 1.0 && slow <= 3 && syncMax >= 50,
                $"LQ8. with the sink stalling 60 ms, the posting thread's post stays short (p99 {p99 * 1000:F1} us < 1 ms, posts of 30 ms+ {slow} <= 3, max {max:F2} ms) while the synchronous path waits the stall ({syncMax:F0} ms)");
            q.Stop(1000);
        }

        // ---------------------------------------------------------------- LQ9 sync mode
        {
            var c = new Collect();
            var q = new AILogQueue(c.Sink, true);
            q.Post(AILogQueue.KLog, "now");
            Program.Check(c.Count == 1 && c.CallerThread == Thread.CurrentThread.ManagedThreadId && !q.Running && q.WindowLine().Contains(", sync"),
                "LQ9. sync mode: the sink runs at once on the calling thread, no thread");
        }

        // ---------------------------------------------------------------- LQ10 구현 2: a hung writer is given up
        {
            var entered = new ManualResetEventSlim(false); var hold = new ManualResetEventSlim(false);
            var c = new Collect();
            var q = new AILogQueue((k, l) => { if (l == "stuck") { entered.Set(); hold.Wait(20000); } c.Sink(k, l); }) { StallSecs = 0.3 };
            q.Post(AILogQueue.KLog, "stuck"); entered.Wait(5000);
            string n1 = q.Post(AILogQueue.KLog, "w1"), n2 = q.Post(AILogQueue.KLog, "w2");
            Thread.Sleep(400);
            string n3 = q.Post(AILogQueue.KLog, "w3");
            var afterGiveUp = c.Lines;
            string n4 = q.Post(AILogQueue.KLog, "w4");
            int mainOnly = c.Got.Count(x => x.line.StartsWith("w"));
            Program.Check(n1 == null && n2 == null && n3 != null && n3.StartsWith("LOGQ: the log writer thread wrote nothing for") && n3.Contains("2 line(s) waiting") && q.Degraded && n4 == null
                && afterGiveUp.SequenceEqual(new[] { "w1", "w2", "w3" }) && c.Lines.Last() == "w4" && c.CallerThread == Thread.CurrentThread.ManagedThreadId && mainOnly == 4,
                $"LQ10a. the writer stuck in one line for longer than StallSecs (0.3 s): the next post says so once ('{n3}') and the waiting lines and every later one are written on the posting thread in order");
            Program.Check(q.WindowLine().Contains("ON THE POSTING THREAD"), "LQ10b. the window line says the lines go on the posting thread");
            hold.Set();
            SpinUntil(() => !q.Degraded);
            string n5 = q.Post(AILogQueue.KLog, "w5");
            q.Flush(2000);
            var lines10 = c.Lines;
            Program.Check(lines10.SequenceEqual(new[] { "w1", "w2", "w3", "w4", "stuck", "w5" }) && c.CallerThread != Thread.CurrentThread.ManagedThreadId && q.Running && !q.Degraded && q.Recoveries == 1 && q.Stalls == 1
                && n5 != null && n5.Contains("writes again after") && n5.Contains("recovery #1"),
                $"LQ10c. 구현 3 (review B): the line the stuck thread held is written when its call returns (after the lines written meanwhile), and that thread takes the queue back: the next line goes to it again ('{n5}')");
            // a slow writer (C: stall, shorter than StallSecs) is not given up
            var q2 = new AILogQueue((k, l) => Thread.Sleep(40)) { StallSecs = 0.3 };
            for (int i = 0; i < 30; i++) { q2.Post(AILogQueue.KLog, "s" + i); Thread.Sleep(5); }
            q2.Flush(10000);
            Program.Check(!q2.Degraded && q2.Written == 30, "LQ10d. a writer that is slow (40 ms a line) but writes is not given up");
            q2.Stop(1000);
        }

        // ---------------------------------------------------------------- LQ11 구현 2: a normal Flush never writes on the caller
        {
            int main = Thread.CurrentThread.ManagedThreadId, onMain = 0, n = 0;
            var q = new AILogQueue((k, l) => { if (Thread.CurrentThread.ManagedThreadId == main) Interlocked.Increment(ref onMain); Interlocked.Increment(ref n); if (n % 50 == 0) Thread.Sleep(1); });
            var poster = new Thread(() => { for (int i = 0; i < 3000; i++) q.Post(AILogQueue.KLog, "p" + i); });
            poster.Start();
            while (poster.IsAlive) q.Flush(2000);
            q.Flush(5000);
            Program.Check(onMain == 0 && n == 3000, $"LQ11. Flush while another thread posts: every line is written by the writer thread, none by the flushing thread ({onMain} on it; review 3)");
            q.Stop(1000);
        }

        // ---------------------------------------------------------------- LQ12 구현 2: demotion writes the queue at once
        {
            var go = new ManualResetEventSlim(false);
            var c = new Collect();
            var q = new AILogQueue(c.Sink) { MaxRestarts = 0 };
            q.OnDequeue = () => { go.Wait(5000); throw new InvalidOperationException("dies"); };
            for (int i = 0; i < 5; i++) q.Post(AILogQueue.KLog, "x" + i);
            go.Set();
            SpinUntil(() => c.Count == 5, 3000);
            Program.Check(c.Lines.SequenceEqual(Enumerable.Range(0, 5).Select(i => "x" + i)) && q.Degraded,
                "LQ12. the writer dies with no restarts left: the lines still queued are written at once, in order, without waiting for another post (review 4)");
        }

        // ---------------------------------------------------------------- LQ13 구현 2: Inline (logsync.on) and WriteDirect
        {
            var c = new Collect();
            var q = new AILogQueue(c.Sink);
            q.Post(AILogQueue.KLog, "a"); q.Flush(2000);
            q.Inline = true;
            q.Post(AILogQueue.KLog, "b");
            bool atOnce = c.Lines.Last() == "b" && c.CallerThread == Thread.CurrentThread.ManagedThreadId;
            string win = q.WindowLine();
            q.Inline = false;
            q.Post(AILogQueue.KLog, "c"); q.Flush(2000);
            bool back = c.Lines.Last() == "c" && c.CallerThread != Thread.CurrentThread.ManagedThreadId;
            q.WriteDirect(AILogQueue.KError, "direct");
            Program.Check(atOnce && back && win.Contains("INLINE (logsync.on)") && c.Got.Last().kind == AILogQueue.KError && c.Lines.Last() == "direct" && c.CallerThread == Thread.CurrentThread.ManagedThreadId,
                "LQ13. Inline: each post is written on the posting thread at once, and after it the writer thread again; WriteDirect writes on the calling thread now");
            q.Stop(1000);
            Program.Check(new AILogQueue((k, l) => { }).Capacity == 10000, "LQ13b. the queue holds at most 10,000 lines (~13 MB at the measured 639 chars a line; review 9)");
        }

        // ---------------------------------------------------------------- LQ14 구현 3 (review A): Inline with a live writer thread
        {
            int main = Thread.CurrentThread.ManagedThreadId, offMain = 0;
            var order = new List<int>(); object o = new object();
            var q = new AILogQueue((k, l) => { int v = int.Parse(l); if (v >= 0 && Thread.CurrentThread.ManagedThreadId != main) Interlocked.Increment(ref offMain); lock (o) order.Add(v); });
            for (int i = -500; i < 0; i++) q.Post(AILogQueue.KLog, i.ToString());   // async lines; the writer is alive and busy
            q.Inline = true;
            for (int i = 0; i < 20000; i++) { q.Post(AILogQueue.KLog, i.ToString()); if (i % 100 == 0) Thread.Sleep(1); }
            q.Flush(5000); Thread.Sleep(100);
            int inv = 0; lock (o) for (int i = 1; i < order.Count; i++) if (order[i] < order[i - 1]) inv++;
            bool ended = !q.Running, noDeath = q.Restarts == 0;
            Program.Check(order.Count == 20500 && offMain == 0 && inv == 0 && ended && noDeath,
                $"LQ14a. Inline turned on while the writer thread runs (500 queued), then 20,000 posts: none of them written by the writer thread ({offMain}), order inversions {inv}, the writer thread ended without counting as a death (restarts {q.Restarts})");
            q.Inline = false;
            q.Post(AILogQueue.KLog, "20000"); q.Flush(2000);
            Program.Check(q.Running && order.Last() == 20000 && offMain == 1, "LQ14b. Inline off: the next post starts the writer thread again and it writes the line");
            q.Stop(1000);
        }
    }

    static void Watch()
    {
        // ---------------------------------------------------------------- FW1 the first answer is File.Exists' own
        string d = NewDir("switches");
        string on = Path.Combine(d, "a.on"), off = Path.Combine(d, "b.off"), sub = Path.Combine(d, "folder.on");
        File.WriteAllText(on, ""); Directory.CreateDirectory(sub);
        var w = new AIFileWatch { PollMs = 20 };
        try
        {
            var cases = new[] { on, off, sub, Path.Combine(d, "no", "where.on"), "", null, "bad\0path" };
            bool same = cases.All(p => w.Exists(p) == File.Exists(p));
            Program.Check(same, "FW1. the first look of each path answers as File.Exists (a file, a missing file, a folder, a missing folder, empty, null, an invalid path)");
            var st = w.Get(on);
            Program.Check(st.Exists && st.Length == 0 && st.WriteUtc == new FileInfo(on).LastWriteTimeUtc, "FW1b. Get gives the length and the last write time of FileInfo");

            // ---------------------------------------------------------------- FW2 a file put in / taken away is seen within a round
            File.WriteAllText(off, "x"); File.Delete(on);
            bool r1 = w.WaitRound();
            Program.Check(r1 && w.Exists(off) && !w.Exists(on) && w.Get(off).Length == 1, "FW2a. after one poll round the snapshot has the file put in and the file taken away");
            var sw = Stopwatch.StartNew(); File.WriteAllText(on, "yy"); SpinUntil(() => w.Exists(on), 3000); long seen = sw.ElapsedMilliseconds;
            Program.Check(w.Exists(on) && seen < 1000, $"FW2b. without waiting for a round on purpose: seen {seen} ms after it was made (poll 20 ms)");

            // ---------------------------------------------------------------- FW3 random changes: snapshot = File.Exists
            var names = new[] { "chestsort.off", "goalcount-chests.on", "share.empty.on", "dodge.off", "detonate.on", "detonate.off", "testcmds.on" };
            var paths = names.Select(n => Path.Combine(d, n)).ToArray();
            foreach (var p in paths) w.Exists(p);
            var rnd = new Random(7); int bad = 0;
            for (int step = 0; step < 25; step++)
            {
                foreach (var p in paths) if (rnd.Next(3) == 0) { if (File.Exists(p)) File.Delete(p); else File.WriteAllText(p, ""); }
                w.WaitRound();
                bad += paths.Count(p => w.Exists(p) != File.Exists(p));
            }
            Program.Check(bad == 0, $"FW3. the {names.Length} switch files of AITestSwitches / AITestControl, 25 rounds of random put-in / take-away: after a poll round the snapshot equals File.Exists for every file every time (mismatches {bad})");
        }
        finally { w.Stop(); }

        // ---------------------------------------------------------------- FW4 Set wins over a round that looked before it
        {
            string f = Path.Combine(d, "testgive.testgive"); File.WriteAllText(f, "Wood 1");
            var entered = new ManualResetEventSlim(false); var release = new ManualResetEventSlim(false);
            var w4 = new AIFileWatch { PollMs = 10 };
            w4.Exists(f);
            w4.Probe = p => { if (p == f && !release.IsSet) { entered.Set(); release.Wait(5000); } return AIFileWatch.Look(p); };
            entered.Wait(5000);              // a round looked at f (it exists) and waits
            // no round of its own after the held one (WaitRound below wakes it): with 10 ms the next round, which took the
            // version after the Set, re-read f still on disk and rightly said True before this thread read (flaky under load, 2026-11-17 fw4.md)
            w4.PollMs = 60000;
            long rounds = w4.Rounds;
            w4.Set(f, false);                // the mod deleted it (here it is still on disk: the round must not publish over the Set)
            release.Set();
            SpinUntil(() => w4.Rounds > rounds);
            bool afterStale = w4.Exists(f);
            w4.WaitRound();
            Program.Check(entered.IsSet && !afterStale && w4.Exists(f), $"FW4. Set(false) is the answer at once; the round that looked before it does not publish over it (after it: {afterStale}); the next round sees the disk again");
            w4.Stop();
        }

        // ---------------------------------------------------------------- FW5 a slow disk does not reach the reader
        {
            var w5 = new AIFileWatch { PollMs = 1 };
            string f = Path.Combine(d, "slow.on"); File.WriteAllText(f, "");
            w5.Exists(f);
            w5.Probe = p => { Thread.Sleep(80); return AIFileWatch.Look(p); };   // every look stalls 80 ms
            double max = 0;
            for (int i = 0; i < 300; i++) { long t0 = Stopwatch.GetTimestamp(); w5.Exists(f); max = Math.Max(max, Ms(Stopwatch.GetTimestamp() - t0)); if (i % 30 == 0) Thread.Sleep(5); }
            double round = w5.TakeMaxRoundMs();
            Console.WriteLine($"  [bench] switch reads while every look stalls 80 ms: read max {max * 1000:F1} us, poll round max {round:F0} ms");
            Program.Check(max < 5 && round >= 70, $"FW5. every look stalls 80 ms on the poll thread (round max {round:F0} ms); the reader's longest read {max * 1000:F0} us");
            w5.Stop();
        }

        // ---------------------------------------------------------------- FW6 sync mode = File.Exists every time
        {
            var w6 = new AIFileWatch(true);
            string f = Path.Combine(d, "sync.on");
            bool a = w6.Exists(f); File.WriteAllText(f, ""); bool b = w6.Exists(f);
            Program.Check(!a && b && !w6.Running, "FW6. sync mode looks at the file on every call (no thread)");
        }

        // ---------------------------------------------------------------- FW7 구현 2: a dead poll thread
        {
            string f = Path.Combine(d, "dies.on"); File.WriteAllText(f, "");
            int kills = 1;
            var w7 = new AIFileWatch { PollMs = 10, MaxRestarts = 2 };
            w7.OnRound = () => { if (Interlocked.Decrement(ref kills) >= 0) throw new InvalidOperationException("poll died"); };
            bool first = w7.Exists(f);   // registers, starts the thread, which dies at once
            SpinUntil(() => !w7.Running, 2000);
            string n1 = w7.TakeNotice();
            File.Delete(f);
            w7.Exists(f);               // started again here
            bool seenGone = false; var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 3000 && !(seenGone = !w7.Exists(f))) Thread.Sleep(5);
            Program.Check(first && n1 != null && n1.Contains("stopped (InvalidOperationException: poll died); started again") && w7.Restarts == 1 && w7.Running && seenGone && w7.TakeNotice() == null,
                $"FW7a. the poll thread dies: the next look starts it again (said once: '{n1}'), and it sees the file taken away");
            w7.OnRound = () => throw new InvalidOperationException("always");
            for (int i = 0; i < 20 && !w7.Direct; i++) { SpinUntil(() => !w7.Running, 1000); w7.Exists(f); }
            string n2 = w7.TakeNotice();
            File.WriteAllText(f, "");
            Program.Check(w7.Direct && n2 != null && n2.Contains("stopped 3 times") && n2.Contains("looked at on the main thread again") && w7.Exists(f),
                $"FW7b. after MaxRestarts the looks are direct again (each Get = File.Exists at once; said once: '{n2}')");
            w7.Stop();

            var w8 = new AIFileWatch { NoThreadForTests = true };
            string g = Path.Combine(d, "nothread.on");
            bool a = w8.Exists(g); File.WriteAllText(g, ""); bool b = w8.Exists(g);
            string n3 = w8.TakeNotice();
            Program.Check(!a && b && w8.Direct && n3 != null && n3.Contains("could not start"), "FW7c. no thread can start: every look is direct (File.Exists' answer at once), said once");
        }
    }

    static void Wiring()
    {
        string mod = Src("AIPlayerSpikeMod.cs"), dec = Src("AIDecisions.cs");
        // LS1: the line text of Log / LogError is the base commit's (base-20261114 6c61bc9a), only the call changed
        const string oldLog = "Debug.Log($\"[AIPlayerSpike] t={Time.realtimeSinceStartup:F1} {Who}{msg}\")";
        const string oldErr = "Debug.LogError($\"[AIPlayerSpike] t={Time.realtimeSinceStartup:F1} {Who}ERROR {msg}\" + (e != null ? \"\\n\" + e : \"\"))";
        Program.Check(!mod.Contains(oldLog) && !mod.Contains(oldErr)
            && mod.Contains("using (AIFrameProf.S(\"log\")) Emit(AILogQueue.KLog, $\"[AIPlayerSpike] t={Time.realtimeSinceStartup:F1} {Who}{msg}\");")
            && mod.Contains("using (AIFrameProf.S(\"log\")) Emit(AILogQueue.KError, $\"[AIPlayerSpike] t={Time.realtimeSinceStartup:F1} {Who}ERROR {msg}\" + (e != null ? \"\\n\" + e : \"\"));")
            && mod.Contains("internal static readonly AILogQueue LogQ = new AILogQueue((kind, line) => { if (kind == AILogQueue.KError) Debug.LogError(line); else Debug.Log(line); });"),
            "LS1. Log / LogError make the same line text as the base commit (inside the frame profiler's \"log\" section) and post it; the writer thread hands it to Debug.Log / Debug.LogError as it is");
        Program.Check(mod.Contains("AIFrameProf.Logged(msg.Length);") && Regex.Matches(mod, @"AIFrameProf\.Logged\(msg\.Length\);").Count == 2,
            "LS2. the HITCH 'log N lines M chars' counts are kept (Logged in Log and LogError)");
        // LS3: no other Debug.Log in the mod (every line goes through the queue)
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var direct = new List<string>();
        foreach (var f in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
        {
            int n = 0;
            foreach (var raw in File.ReadAllLines(f)) { string l = raw.TrimStart(); if (l.StartsWith("//")) continue; n += Regex.Matches(l, @"\bDebug\.Log(Error|Warning|Exception)?\(").Count; }
            if (n > 0) direct.Add($"{Path.GetFileName(f)}:{n}");
        }
        Program.Check(direct.Count == 1 && direct[0] == "AIPlayerSpikeMod.cs:2", "LS3. the only Debug.Log / Debug.LogError calls of the mod are the queue's sink: " + string.Join(", ", direct));
        int stop = mod.IndexOf("LogQ.Stop(1000);"), font = mod.IndexOf("AICompactFont.Shutdown();"), scenes = mod.IndexOf("AISceneLog.Close(\"mod shutdown\", 1000);");
        Program.Check(stop > font && font > scenes && mod.Contains("FlushLog(\"leaving\", 500);") && mod.Contains("Application.quitting += OnQuitLog;"),
            "LS4. the queue is flushed with a time limit at world leave (0.5 s), at quit (OnQuitLog, 1 s) and last in Shutdown (1 s + join; a mod reload / unload only)");
        // 구현 2 (review 1): the game calls IMod.Shutdown only from its loader's Reset (reload / unload), never at quit; the
        // log's quit handler is the first one, so every line after it (later quit handlers) is flushed right after its post
        int onq = mod.IndexOf("private static void OnQuitLog()");
        string onqBody = onq < 0 ? "" : mod.Substring(onq, mod.IndexOf("\n    }\n", onq) - onq);
        Program.Check(onqBody.Contains("_quitting = true;") && onqBody.Contains("FlushLog(\"quit\", 1000)")
            && mod.Contains("if (_quitting && !_quitFlushGaveUp && !FlushLog(\"quit\", 1000)) _quitFlushGaveUp = true;"),
            "LS4b. at quit: the queue is flushed, and every later line (RECWRITE flush (quit), SCENE-STATS of the later quit handlers) is flushed after its post until one flush runs out");
        Program.Check(mod.Contains("LogQ.WriteDirect(AILogQueue.KLog, $\"[AIPlayerSpike] t={Time.realtimeSinceStartup:F1} LOGQ: flush ({why}) NOT finished in {timeoutMs} ms")
            && mod.Contains("try { string fw = AIFileFlags.Watch.TakeNotice(); if (fw != null) Log(fw); } catch { }")
            && dec.Contains("try { logSync = File.Exists(Path.Combine(Dir, \"logsync.on\")); } catch { }") && dec.Contains("AIPlayerSpikeMod.SetLogSync(logSync);") && mod.Contains("LogQ.Inline = on;"),
            "LS4c. a flush that ran out says so past the queue (WriteDirect); the switch poll's notice is logged from Update; logsync.on (AITestSwitches) turns the queue's Inline on / off");
        int earlyInit = mod.IndexOf("public void EarlyInit()"), earlyEnd = earlyInit < 0 ? -1 : mod.IndexOf("\n    }\n", earlyInit);
        string earlyBody = earlyInit < 0 || earlyEnd < 0 ? "" : mod.Substring(earlyInit, earlyEnd - earlyInit);
        int logFn = mod.IndexOf("public static void Log(string msg)"), logEnd = logFn < 0 ? -1 : mod.IndexOf("\n    }\n", logFn);
        string logBody = logFn < 0 || logEnd < 0 ? "" : mod.Substring(logFn, logEnd - logFn);
        int infoFn = mod.IndexOf("public static void LogInfo(string msg)"), infoEnd = infoFn < 0 ? -1 : mod.IndexOf("\n    }\n", infoFn);
        string infoBody = infoFn < 0 || infoEnd < 0 ? "" : mod.Substring(infoFn, infoEnd - infoFn);
        int errFn = mod.IndexOf("public static void LogError("), errEnd = errFn < 0 ? -1 : mod.IndexOf("\n    }\n", errFn);
        string errBody = errFn < 0 || errEnd < 0 ? "" : mod.Substring(errFn, errEnd - errFn);
        string planner = Src("AIPlanner.cs"), delivery = Src("AIPlanner.Delivery.cs"), wfields = Src("Core/AIWFields.cs"), charStore = Src("AICharacterStore.cs");
        Program.Check(mod.Contains("private static volatile bool _verboseLog;")
            && mod.Contains("public static bool VerboseLog => _verboseLog;")
            && mod.Contains("internal static void SetVerboseLog(bool on) => _verboseLog = on;")
            && earlyBody.Length > 0 && earlyBody.Contains("Path.Combine(Application.persistentDataPath, \"AIPlayers\", \"log.on\")")
            && earlyBody.IndexOf("log.on", StringComparison.Ordinal) < earlyBody.IndexOf("LogInfo(", StringComparison.Ordinal)
            && logBody.Length > 0 && logBody.Contains("if (!_verboseLog) return;") && logBody.Contains("LogInfo(msg);")
            && infoBody.Length > 0 && !infoBody.Contains("_verboseLog") && infoBody.Contains("Emit(AILogQueue.KLog,")
            && errBody.Length > 0 && errBody.Contains("Emit(AILogQueue.KError,") && !errBody.Contains("_verboseLog")
            && dec.Contains("try { logVerbose = File.Exists(Path.Combine(Dir, \"log.on\")); } catch { }")
            && dec.Contains("AIPlayerSpikeMod.SetVerboseLog(logVerbose);")
            && dec.Contains("AIPlayerSpikeMod.LogInfo($\"SWITCH-FILE verbose log:")
            && wfields.Contains("\"AIPlayerSpikeMod._verboseLog\\tX\\t")
            && mod.Contains("LogInfo($\"STEP 1 OK: SECOND PLAYER SPAWNED on server:")
            && mod.Contains("LogInfo($\"disposing thin world ({reason})\");")
            && planner.Contains("AIPlayerSpikeMod.LogInfo($\"PLANNER: bridge url {_bridgeUrl} ({src})\");")
            && planner.Contains("AIPlayerSpikeMod.LogInfo($\"PLANNER: upper LLM answers again (was: {S._down})\");")
            && delivery.Contains("AIPlayerSpikeMod.LogInfo($\"PLANNER: upper LLM unavailable ({why});")
            && delivery.Contains("AIPlayerSpikeMod.LogInfo($\"PLANNER: the bridge does not reply;")
            && charStore.Contains("st._save.OnDirty = p => AIPlayerSpikeMod.LogError("),
            "LS4d. release log separation (AIPlayers/log.on): Log gates on _verboseLog (default off), EarlyInit reads log.on once, AITestSwitches watches log.on, LogInfo/LogError always emit, and core lifecycle/bridge/save-failure lines use LogInfo/LogError");
        Program.Check(Src("AIAgents.cs").Contains("AIPlayerSpikeMod.Log($\"LOGQ {secs:F0}s: {AIPlayerSpikeMod.LogQ.WindowLine()}"), "LS5. the 30 s LOGQ line follows EXPWRITER");

        // LS6: the switch reads go through the snapshot
        int cls = dec.IndexOf("public static class AITestSwitches"), end = dec.IndexOf("\n}\n", cls);
        string sw = Regex.Replace(dec.Substring(cls, end - cls), @"//[^\n]*", "");   // the code, not its comments
        Program.Check(sw.Contains("private static class File\n    {\n        public static bool Exists(string path) => AIFileFlags.Exists(path);\n    }")
            && !sw.Contains("System.IO.File") && !sw.Contains("StreamWriter") && !sw.Contains("new FileInfo") && Regex.Matches(sw, @"\bFile\.(?!Exists\()").Count == 0
            && Regex.Matches(sw, @"File\.Exists\(").Count >= 18,
            $"LS6. AITestSwitches: its {Regex.Matches(sw, @"File\.Exists\(").Count} File.Exists reads are the nested snapshot class (no other File member, no StreamWriter, no FileInfo)");
        string cmds = Src("AIBody.Commands.cs"), ctl = Src("AITestControl.cs"), trace = Src("AIMoveTrace.cs"), store = Src("AICharacterStore.cs"), chat = Src("AIChatWindow.cs"), yes = Src("AIYesNo.cs"), combat = Src("AICombat.cs"), scn = Src("AISceneLog.cs");
        Program.Check(cmds.Contains("public static bool TestCommandsOn { get { try { return AIFileFlags.Exists(TestSwitchPath); } catch { return false; } } }")
            && ctl.Contains("fileOff = on && AIFileFlags.Exists(System.IO.Path.Combine(Dir, \"upper.off\"));")
            && trace.Contains("want = AIFileFlags.Exists(System.IO.Path.Combine(Dir, \"movetrace.on\"));")
            && store.Contains("if (!AIFileFlags.Exists(give)) return;") && store.Contains("File.Delete(give); AIFileFlags.Gone(give);")
            && chat.Contains("var st = AIFileFlags.Get(p);") && chat.Contains("t = st.WriteUtc;") && !chat.Contains("t = File.GetLastWriteTimeUtc(p);")
            && yes.Contains("private static bool Has(string file) => AIFileFlags.Exists(Path.Combine(Dir, file));") && !yes.Contains("new FileInfo(")
            // goals.check 대기 5.1 (2026-11-15): the deaths.log length is the in-memory log's (Core/AIDownLog, DownLogTests), not even a snapshot look
            && combat.Contains("long len = log != null ? log.Bytes : 0;") && !combat.Contains("File.Exists(p) ? new FileInfo(p).Length")
            && scn.Contains("AIFileFlags.Exists(Path.Combine(_root, \"scenes.on\"))")
            && scn.Contains("AIFileFlags.Exists(Path.Combine(_root, \"scenes.off\"))") && scn.Contains("var mst = AIFileFlags.Get(mp);"),
            "LS8. the other periodic looks read the snapshot: testcmds.on, upper.off, movetrace.on, <name>.testgive, the chat settings time, yesno.off / yesno-record.on/off / persona / settings, deaths.log length, scenes.on/off / the world settings time");
    }
}
