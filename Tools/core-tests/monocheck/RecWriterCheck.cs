// 기록쓰기분리 (2026-11-13): the record writer on the game's runtime (Unity Mono, unityjit corlib) — the open question of
// bg-writer.md "Mono File.Replace 성공 여부": the one-step replace (with and without .bak) works here, and a thread write +
// Flush works.
using System;
using System.IO;

public static class RecWriterCheck
{
    public static int Run()
    {
        int fail = 0; void Check(bool ok, string w) { Console.WriteLine((ok ? "  [OK] " : "  [FAIL] ") + w); if (!ok) fail++; }
        string d = Path.Combine(Path.GetTempPath(), "rw-mono-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(d);
        try
        {
            var w = new AIRecordWriter(false);
            string st = Path.Combine(d, "exp_state.json"), mem = Path.Combine(d, "memory.json"), ev = Path.Combine(d, "events.jsonl");
            w.Replace(st, "one", null, st + ".bak"); w.Flush(5000);
            w.Replace(st, "two", null, st + ".bak"); w.Replace(mem, "m1"); w.Flush(5000); w.Replace(mem, "m2");
            for (int i = 0; i < 20; i++) w.Append(ev, i + "\n");
            bool ok = w.Flush(5000);
            Check(ok && File.ReadAllText(st) == "two" && File.ReadAllText(st + ".bak") == "one" && File.ReadAllText(mem) == "m2" && File.ReadAllLines(ev).Length == 20,
                "the writer thread writes, appends and swaps in on Mono");
            Check(w.Fallbacks == 0, "File.Replace (with and without .bak) works on the game's runtime: fallbacks " + w.Fallbacks);
            w.Stop(5000);
            Check(!w.Running, "Stop ends the thread");
            // 구현 2: a tmp held without share-delete: retried on Mono too; held past the retries: the original stays
            var w2 = new AIRecordWriter(true) { RetryDelaysMs = new[] { 20, 40, 80, 160 } };
            FileStream hold = null;
            w2.BeforeSwap = tmp => { if (hold != null) return; hold = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read); var h = hold; new System.Threading.Thread(() => { System.Threading.Thread.Sleep(100); h.Dispose(); }).Start(); };
            w2.Replace(mem, "m3");
            Check(File.ReadAllText(mem) == "m3" && w2.Retries > 0 && w2.Failures == 0 && !File.Exists(mem + ".old"), "a tmp held 100 ms: retried, swapped in (retries " + w2.Retries + ")");
            FileStream hold2 = null;
            w2.BeforeSwap = tmp => { if (hold2 == null) hold2 = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read); };
            w2.Replace(mem, "m4");
            hold2.Dispose();
            Check(File.ReadAllText(mem) == "m3" && w2.Failures == 1, "held past the retries: memory.json keeps m3 (not deleted), the write counted failed");
            // 구현 3: the probes' P/Invoke (GetThreadTimes, GetProcessMemoryInfo) on the game's runtime
            double c0 = AISysProbe.ThreadCpuMs();
            var sw = System.Diagnostics.Stopwatch.StartNew(); long x = 0; while (sw.ElapsedMilliseconds < 100) x++;
            double c1 = AISysProbe.ThreadCpuMs();
            bool pm = AISysProbe.Memory(out long pf, out long ws);
            Check(c0 >= 0 && c1 - c0 >= 40 && pm && pf > 0 && ws > 0, $"thread CPU +{c1 - c0:F1} ms over 100 ms busy; page faults {pf}, working set {ws >> 20} MB (AISysProbe on Mono)");
        }
        finally { try { Directory.Delete(d, true); } catch { } }
        fail += WaitProbe();
        return fail;
    }

    // waitdiag (2026-11-14): the wait probe's P/Invoke (QueryThreadCycleTime, QueryProcessCycleTime, GetProcessTimes,
    // QueryIdleProcessorCycleTime, GetProcessIoCounters) on the game's runtime, and its cost per frame there
    static int WaitProbe()
    {
        int fail = 0; void Check(bool ok, string w) { Console.WriteLine((ok ? "  [OK] " : "  [FAIL] ") + w); if (!ok) fail++; }
        try
        {
            double cpm = AIWaitProbe.Calibrate();
            var p = AIWaitProbe.Main; var a = new AIWaitSnap(); var b = new AIWaitSnap(); var c = new AIWaitSnap();
            p.Take(ref a);
            var sw = System.Diagnostics.Stopwatch.StartNew(); while (sw.Elapsed.TotalMilliseconds < 30) { }
            p.Take(ref b);
            System.Threading.Thread.Sleep(50);
            p.Take(ref c);
            double busy = (b.MainCyc - a.MainCyc) / cpm, asleep = (c.MainCyc - b.MainCyc) / cpm;
            string f = AIWaitProbe.Fields(a, c, cpm, "00:00:00.000");
            Check(cpm > 5e5 && cpm < 1e7 && a.MainCyc > 0 && a.ProcCyc > 0 && a.ProcTime > 0 && a.SysIdleCyc > 0 && a.SysCpus > 0 && a.IoO >= 0 && busy > 15 && busy < 32 && asleep < 3 && c.ProcCyc >= b.ProcCyc && c.SysIdleCyc > b.SysIdleCyc,
                $"wait probe on Mono: rate {cpm / 1e6:F3} GHz; busy 30 ms -> main {busy:F2} ms, asleep 50 ms -> {asleep:F3} ms; {f}");
            var bad = AIWaitProbe.ForHandles(IntPtr.Zero, IntPtr.Zero); var x = new AIWaitSnap(); bool threw = false;
            try { bad.Take(ref x); bad.Take(ref x); } catch { threw = true; }
            Check(!threw && x.MainCyc == -1 && x.ProcCyc == -1 && x.ProcTime == -1 && x.IoR == -1, "wait probe on Mono: invalid handles read -1, no throw");
            var s = new AIWaitSnap(); for (int i = 0; i < 2000; i++) p.Take(ref s);
            const int N = 50000; sw.Restart(); for (int i = 0; i < N; i++) p.Take(ref s);
            double us = sw.Elapsed.TotalMilliseconds * 1000 / N;
            sw.Restart(); for (int i = 0; i < 5000; i++) AIWaitProbe.Fields(a, c, cpm, DateTime.Now.ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture));
            double usLine = sw.Elapsed.TotalMilliseconds * 1000 / 5000;
            Check(us < 50, $"wait probe on Mono: {us:F2} us per frame snapshot; {usLine:F2} us per HITCH line's fields");
        }
        catch (Exception e) { Check(false, "wait probe on Mono threw: " + e.Message); }
        return fail;
    }
}
