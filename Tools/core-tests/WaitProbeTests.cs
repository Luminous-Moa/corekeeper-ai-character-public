using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

// waitdiag (2026-11-14, work/2026-11/2026-11-13-준비계산-나누기/waitdiag-impl-1.md; wait-frames.md 5절): the wait probe
// (Core/AIBuildProbe.cs AIWaitProbe) that the HITCH line reads — cycle-exact main-thread CPU, the process's and the
// machine's CPU and the process's IO over one frame. WP1–WP5 run the real P/Invoke on Windows (skipped elsewhere): sane,
// monotonic, a failure reads -1 and never throws. WP6 the line's text, read with the patterns of the existing tools.
// WP7 the cost per frame. WP8 rec.post (the record writer's lock entry). WP9 the mod's wiring (source).
public static class WaitProbeTests
{
    static bool Win => Environment.OSVersion.Platform == PlatformID.Win32NT;
    const int Attempts = 10;   // WP2–WP4: measurements on a busy machine (see WP2)
    static void Spin(double ms) { var sw = Stopwatch.StartNew(); while (sw.Elapsed.TotalMilliseconds < ms) { } }
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run()
    {
        var p = AIWaitProbe.Main;
        // ---------------------------------------------------------------- WP1 values are read and only go up
        {
            var a = new AIWaitSnap(); var b = new AIWaitSnap();
            p.Take(ref a); Spin(60); p.Take(ref b);
            bool read = a.MainCyc > 0 && a.ProcCyc > 0 && a.ProcTime > 0 && a.SysIdleCyc > 0 && a.SysCpus == AIWaitProbe.Cpus && a.IoR >= 0 && a.IoW >= 0 && a.IoO >= 0 && a.IoBytes >= 0;
            bool up = b.Ts > a.Ts && b.MainCyc > a.MainCyc && b.ProcCyc >= a.ProcCyc && b.ProcTime >= a.ProcTime && b.SysIdleCyc >= a.SysIdleCyc
                && b.IoR >= a.IoR && b.IoW >= a.IoW && b.IoO >= a.IoO && b.IoBytes >= a.IoBytes;
            bool mono = true; var prev = b;
            for (int i = 0; i < 2000; i++) { var c = new AIWaitSnap(); p.Take(ref c); if (c.MainCyc < prev.MainCyc || c.ProcCyc < prev.ProcCyc || c.ProcTime < prev.ProcTime || c.SysIdleCyc < prev.SysIdleCyc || c.IoO < prev.IoO) mono = false; prev = c; }
            Program.Check(!Win || (read && up && mono && b.ProcCyc - a.ProcCyc >= (b.MainCyc - a.MainCyc) * 0.99),
                $"WP1. every value is read (main {a.MainCyc}, proc {a.ProcCyc} cycles, proc times {a.ProcTime}, idle cycles {a.SysIdleCyc} on {a.SysCpus} processors, io {a.IoR}/{a.IoW}/{a.IoO} ops); over 60 ms busy and 2000 more snapshots each only goes up; proc >= main (1 % slack: the two counters are read a moment apart)");
        }

        // 2026-11-23 (시험흔들림): WP2–WP4 time busy loops by the wall clock, so on a busy machine (other gates, other
        // core-tests at once) the thread is switched out inside them and reads less CPU than the loop's wall time. That is
        // the machine, not the probe: each is measured again (a short pause between) up to Attempts times and passes when
        // one measurement is inside the same limits as before. A probe that reads wrong fails every attempt.
        // ---------------------------------------------------------------- WP2 the cycle rate
        double cpm = -1;
        {
            bool ok = false; string what = null; int tries = 0;
            while (!ok && tries < Attempts)
            {
                if (tries++ > 0) Thread.Sleep(100);
                cpm = AIWaitProbe.Calibrate();
                double again = AIWaitProbe.Calibrate();
                // passive cross-check: thread cycles against GetThreadTimes over 600 ms busy (15.6 ms steps: about 3 %)
                var a = new AIWaitSnap(); var b = new AIWaitSnap();
                double t0 = AISysProbe.ThreadCpuMs(); p.Take(ref a); Spin(600); p.Take(ref b); double t1 = AISysProbe.ThreadCpuMs();
                double passive = t1 > t0 ? (b.MainCyc - a.MainCyc) / (t1 - t0) : -1;
                double busyMs = (b.MainCyc - a.MainCyc) / cpm;
                ok = !Win || (cpm > 5e5 && cpm < 1e7 && Math.Abs(again - cpm) / cpm < 0.02 && passive > 0 && Math.Abs(passive - cpm) / cpm < 0.08 && busyMs > 300 && Math.Abs(busyMs - (t1 - t0)) <= Math.Max(20, (t1 - t0) * 0.05));
                what = $"WP2. cycle rate {cpm / 1e6:F3} GHz (again {again / 1e6:F3}); GetThreadTimes over 600 ms busy gives {passive / 1e6:F3} GHz; the 600 ms busy (wall; a busy PC can switch it out) reads {busyMs:F1} ms of main-thread CPU, GetThreadTimes {t1 - t0:F1} ms (within 5 % or 20 ms)";
            }
            Program.Check(ok, $"{what} (measurement {tries} of at most {Attempts})");
        }
        AIWaitProbe.SetCyclesPerMs(cpm);

        // ---------------------------------------------------------------- WP3 asleep vs busy, below the 15.6 ms step
        {
            bool ok = false; string what = null; int tries = 0;
            while (!ok && tries < Attempts)
            {
                if (tries++ > 0) Thread.Sleep(50);
                var a = new AIWaitSnap(); var b = new AIWaitSnap(); var c = new AIWaitSnap();
                p.Take(ref a); Thread.Sleep(200); p.Take(ref b); Spin(7); p.Take(ref c);
                double sleepMs = (b.MainCyc - a.MainCyc) / cpm, busyMs = (c.MainCyc - b.MainCyc) / cpm;
                ok = !Win || (sleepMs < 3 && busyMs > 3 && busyMs < 8);
                what = $"WP3. asleep 200 ms -> main {sleepMs:F3} ms; busy 7 ms -> main {busyMs:F3} ms (GetThreadTimes would say 0 or 15.6)";
            }
            Program.Check(ok, $"{what} (measurement {tries} of at most {Attempts})");
        }

        // ---------------------------------------------------------------- WP4 other threads busy while main sleeps: proc - main, sys
        {
            bool ok = false; string what = null; int tries = 0;
            while (!ok && tries < Attempts)
            {
                if (tries++ > 0) Thread.Sleep(50);
                var a = new AIWaitSnap(); var b = new AIWaitSnap();
                int n = Math.Min(2, Math.Max(1, AIWaitProbe.Cpus - 1));
                var ths = Enumerable.Range(0, n).Select(_ => new Thread(() => Spin(150)) { IsBackground = true }).ToList();
                p.Take(ref a); ths.ForEach(t => t.Start()); ths.ForEach(t => t.Join()); p.Take(ref b);
                double wall = (b.Ts - a.Ts) * 1000.0 / Stopwatch.Frequency;
                double main = (b.MainCyc - a.MainCyc) / cpm, proc = (b.ProcCyc - a.ProcCyc) / cpm, times = (b.ProcTime - a.ProcTime) / 10000.0;
                string fw = AIWaitProbe.Fields(a, b, cpm, null); var bm = Regex.Match(fw, @" sys=([0-9.]+)%"); double busy = bm.Success ? double.Parse(bm.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : -1;
                double minBusy = n * 150.0 * 100 / (wall * AIWaitProbe.Cpus) * 0.6;
                ok = !Win || (main < 3 && proc - main > n * 150 * 0.5 && times > n * 150 * 0.3 && busy >= minBusy);
                what = $"WP4. {n} threads busy 150 ms while main waits ({wall:F0} ms): main {main:F2} ms, proc {proc:F1} ms (others {proc - main:F1}), proc times {times:F1} ms, system busy {busy:F1}% of {AIWaitProbe.Cpus} (>= {minBusy:F1})";
            }
            Program.Check(ok, $"{what} (measurement {tries} of at most {Attempts})");
        }

        // ---------------------------------------------------------------- WP5 failure: -1, no throw, stays -1
        {
            var bad = AIWaitProbe.ForHandles(IntPtr.Zero, IntPtr.Zero);
            var a = new AIWaitSnap(); var b = new AIWaitSnap(); bool threw = false;
            try { bad.Take(ref a); bad.Take(ref b); } catch { threw = true; }
            bool minus = a.MainCyc == -1 && a.ProcCyc == -1 && a.ProcTime == -1 && a.IoR == -1 && a.IoBytes == -1 && b.MainCyc == -1 && b.ProcCyc == -1 && b.IoO == -1;
            string f = AIWaitProbe.Fields(a, b, cpm, "01:02:03.004");
            var none = new AIWaitSnap { MainCyc = -1, ProcCyc = -1, ProcTime = -1, SysIdleCyc = -1, IoR = -1, IoW = -1, IoO = -1, IoBytes = -1 };
            Program.Check(!threw && (!Win || (minus && bad.MainOff && bad.ProcOff && a.SysIdleCyc > 0)) && AIWaitProbe.Fields(none, none, cpm, "x") == ""
                && f.StartsWith("; probe main=? proc=? procTimes=? sys=") && f.Contains(" ioR=? ioW=? ioO=? ioKB=? rate="),
                $"WP5. invalid handles: thread / process values -1 twice, no throw (the idle cycles, not handle-bound, still read); nothing readable -> no field; partly -> '?': '{f}'");
            double cal = AIWaitProbe.Calibrate(1, 0.1);
            Program.Check(!Win || cal > 0, "WP5b. Calibrate answers (a number, or -1 when the counter cannot be read; never throws)");
        }

        // ---------------------------------------------------------------- WP6 the line, read by the existing tools
        string fields;
        {
            long dt = (long)Math.Round(0.0643 * Stopwatch.Frequency);
            var a = new AIWaitSnap { Ts = 1000, MainCyc = 1_000_000_000, ProcCyc = 5_000_000_000, ProcTime = 10_000_000, SysIdleCyc = 900_000_000_000, SysCpus = 16, IoR = 10, IoW = 20, IoO = 30, IoBytes = 1 << 20 };
            var b = new AIWaitSnap { Ts = 1000 + dt, MainCyc = 1_000_000_000 + 15_087_000, ProcCyc = 5_000_000_000 + 212_440_000, ProcTime = 10_000_000 + 469_000, SysIdleCyc = 900_000_000_000 + 4_332_480_000, SysCpus = 16, IoR = 12, IoW = 25, IoO = 70, IoBytes = (1 << 20) + 40 * 1024 };
            fields = AIWaitProbe.Fields(a, b, 4_700_000, "01:09:12.345");
            Program.Check(fields == "; probe main=3.21ms proc=45.2ms procTimes=46.9ms sys=10.4% cpus=16 ioR=2 ioW=5 ioO=40 ioKB=40 rate=4.700GHz at=01:09:12.345",
                "WP6a. the probe fields: " + fields);
            string none = AIWaitProbe.Fields(a, b, -1, null);
            Program.Check(none.StartsWith("; probe main=? proc=? procTimes=46.9ms sys=? cpus=16") && none.EndsWith(" rate=?") && !none.Contains(" at="), "WP6b. before the rate is measured: main / proc '?', the rest as read: " + none);
            // the HITCH line as AIFrameProf.FrameEnd writes it
            string h = "[AIPlayerSpike] t=5390.2 HITCH frame 64.3ms: mod 5.9ms, outside the mod 58.4ms; GC gen0+0 gen1+0 gen2+0; log 0 lines 0 chars; 1 more hitch(es) since the last line; main thread cpu 15.6ms; page faults +6"
                + fields + " | sections: ai:Claude 5.9, brain 5.1, ecs.first 4.0, decision.post.send 0.6 | AIs: Claude: decision none, prep none, planner none | unity dt 9.1ms";
            var hre = new Regex(@"HITCH frame ([\d.]+)ms: mod ([\d.]+)ms, outside the mod ([\d.]+)ms; GC gen0\+(\d+) gen1\+(\d+) gen2\+(\d+); log (\d+) lines (\d+) chars(?:; (\d+) more)?.*? \| sections: (.*?) \| AIs: (.*?)(?: \| notes: (.*?))?(?: \| unity dt [\d.]+ms)?$");
            var m = hre.Match(h);
            Program.Check(m.Success && m.Groups[1].Value == "64.3" && m.Groups[9].Value == "1" && m.Groups[10].Value.StartsWith("ai:Claude 5.9") && m.Groups[11].Value.StartsWith("Claude:"),
                "WP6c. frame-hitch/hitch.mjs's HITCH pattern reads the line with the probe fields (they stand before ' | sections')");
            var r5 = new Regex(@"HITCH frame ([\d.]+)ms: mod ([\d.]+)ms"); var rs = new Regex(@"sections: (.*?) \|"); var rc = new Regex(@"^\[AIPlayerSpike\] t=([\d.]+) HITCH frame ([\d.]+)ms: mod ([\d.]+)ms");
            Program.Check(r5.IsMatch(h) && rs.Match(h).Groups[1].Value == "ai:Claude 5.9, brain 5.1, ecs.first 4.0, decision.post.send 0.6" && rc.Match(h).Groups[1].Value == "5390.2",
                "WP6d. the rec-hitch-*.mjs patterns (frame, mod, the sections) read it");
            var cpuRe = new Regex(@"; main thread cpu ([\d.]+)ms; page faults \+(\d+); probe main=([\d.]+|\?)ms? proc=");
            Program.Check(cpuRe.Match(h).Success && cpuRe.Match(h).Groups[1].Value == "15.6" && cpuRe.Match(h).Groups[3].Value == "3.21",
                "WP6e. the existing fields keep their place and order (main thread cpu, page faults), the probe right after them");
            Program.Check(fields.IndexOf(" | ", StringComparison.Ordinal) < 0 && fields.IndexOf('{') < 0, "WP6f. no ' | ' and no brace in the probe fields");
        }

        // ---------------------------------------------------------------- WP7 cost per frame
        {
            var s = new AIWaitSnap(); for (int i = 0; i < 2000; i++) p.Take(ref s);
            const int N = 100_000; var sw = Stopwatch.StartNew();
            for (int i = 0; i < N; i++) p.Take(ref s);
            double usTake = sw.Elapsed.TotalMilliseconds * 1000 / N;
            var a = s; p.Take(ref s);
            long g0 = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 1000; i++) p.Take(ref s); long alloc = GC.GetAllocatedBytesForCurrentThread() - g0;
            sw.Restart(); for (int i = 0; i < 10_000; i++) AIWaitProbe.Fields(a, s, cpm, DateTime.Now.ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture));
            double usLine = sw.Elapsed.TotalMilliseconds * 1000 / 10_000;
            sw.Restart(); for (int i = 0; i < N; i++) AISysProbe.ThreadCpuMs(); double usOld = sw.Elapsed.TotalMilliseconds * 1000 / N;
            Console.WriteLine($"  [info] WP7 cost: Take {usTake:F2} us per frame ({usTake / 8333 * 100:F3}% of a 8.3 ms frame), {alloc} bytes allocated per 1000 frames; Fields (only on a HITCH line) {usLine:F2} us; for scale GetThreadTimes {usOld:F2} us");
            Program.Check(!Win || (usTake < 50 && alloc == 0), $"WP7. the per-frame snapshot costs {usTake:F2} us and allocates nothing ({alloc} bytes / 1000)");
        }

        // ---------------------------------------------------------------- WP8 rec.post: the lock entry of each post
        {
            string d = Path.Combine(Path.GetTempPath(), "wp-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(d);
            try
            {
                foreach (bool sync in new[] { false, true })
                {
                    var w = new AIRecordWriter(sync); var got = new List<double>();
                    w.OnPostLock = ms => got.Add(ms);
                    for (int i = 0; i < 20; i++) w.Append(Path.Combine(d, "a.jsonl"), i + "\n");
                    w.Replace(Path.Combine(d, "b.json"), "x");
                    bool ok = w.Flush(5000);
                    var w2 = new AIRecordWriter(sync) { OnPostLock = _ => throw new InvalidOperationException("sink") };
                    bool threw = false; try { w2.Append(Path.Combine(d, (sync ? "cs" : "ca") + ".jsonl"), "1\n"); w2.Flush(5000); } catch { threw = true; }
                    Program.Check(ok && got.Count == 21 && got.All(x => x >= 0 && x < 1000) && !threw && File.ReadAllLines(Path.Combine(d, (sync ? "cs" : "ca") + ".jsonl")).Length == 1,
                        $"WP8{(sync ? "b" : "a")}. {(sync ? "sync" : "thread")} mode: one lock-entry time per post ({got.Count}, max {(got.Count > 0 ? got.Max() : -1):F3} ms); a throwing sink changes nothing");
                    w.Stop(2000); w2.Stop(2000);
                }
            }
            finally { try { Directory.Delete(d, true); } catch { } }
        }

        // ---------------------------------------------------------------- WP9 the mod's wiring (source text)
        {
            string fp = Src("AIFrameProf.cs"), dec = Src("AIDecisionsApi.cs"), tile = Src("AITileReader.cs"), body = Src("AIBody.cs"), mod = Src("AIPlayerSpikeMod.cs"), rec = Src("AIRecords.cs");
            int take = fp.IndexOf("AIWaitProbe.Main.Take(ref _waitNow);", StringComparison.Ordinal), dt = fp.IndexOf("float dtMs =", StringComparison.Ordinal);
            int pf = fp.IndexOf("$\"; page faults +{dPf}\"", StringComparison.Ordinal), fl = fp.IndexOf("AIWaitProbe.Fields(in _waitPrev, in _waitNow", StringComparison.Ordinal), sec = fp.IndexOf("$\" | sections:", StringComparison.Ordinal);
            Program.Check(take > 0 && take < dt && pf > 0 && pf < fl && fl < sec && fp.Contains("_waitPrev = _waitNow; _waitInit = true;") && fp.Contains("if (!_waitInit) AIWaitProbe.StartCalibration();"),
                "WP9a. FrameEnd: one snapshot per frame end (into fields), the fields built only into a HITCH line, after page faults and before ' | sections'");
            Program.Check(Regex.Matches(dec, "using \\(AIFrameProf\\.S\\(\"decision\\.(post\\.new|post\\.send|read\\.text|read\\.dispose)\"\\)\\)").Count == 4
                && dec.Contains("using (AIFrameProf.S(\"decision.post.send\")) req.SendWebRequest();") && dec.Contains("using (AIFrameProf.S(\"decision.read.dispose\")) req.Dispose();"),
                "WP9b. AIDecisionsApi: decision.post.new / decision.post.send, decision.read.text / decision.read.dispose");
            Program.Check(tile.Contains("if (s.Has) using (new AIFrameProf.Scope(ProfGetBuf)) s.Layers = _em.GetBuffer<SubMapLayerBuffer>(sub, true).AsNativeArray();")
                && tile.Contains("using (new AIFrameProf.Scope(ProfRegistry))") && tile.Contains("AIFrameProf.Id(\"tile.getbuf\")") && tile.Contains("AIFrameProf.Id(\"tile.registry\")"),
                "WP9c. AITileReader: tile.getbuf around a sub map's GetBuffer, tile.registry around the registry singleton (ids made once)");
            Program.Check(body.Contains("if (AIFrameProf.EcsFirstPending) using (AIFrameProf.EcsFirst()) return server.EntityManager.GetComponentData<LocalTransform>(player).Position;")
                && mod.Contains("AIFrameProf.EcsFirstOpen(true);") && mod.Contains("AIFrameProf.EcsFirstOpen(false);")
                && mod.IndexOf("AIFrameProf.EcsFirstOpen(true);", StringComparison.Ordinal) < mod.IndexOf("Tick(hosted, server);", StringComparison.Ordinal)
                && mod.IndexOf("AIFrameProf.EcsFirstOpen(false);", StringComparison.Ordinal) > mod.IndexOf("Tick(hosted, server);", StringComparison.Ordinal),
                "WP9d. ecs.first: opened before each AI's tick, closed after it; the first AIBody.Pos of the tick is timed");
            Program.Check(rec.Contains("w.OnPostLock = ms => { if (System.Threading.Thread.CurrentThread.ManagedThreadId == main) AIFrameProf.Add(RecPostId, ms); };") && rec.Contains("AIFrameProf.Id(\"rec.post\")"),
                "WP9e. AIRecords: rec.post = the writer's lock entry, main thread only");
        }

        // ---------------------------------------------------------------- WP10 the machine's hard faults (goals.check 대기 5.2)
        {
            if (Win)
            {
                // the layout: AvailablePages / CommitLimit against GlobalMemoryStatusEx, read right after each other
                var ms = new MemStatus { Length = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(MemStatus)) };
                bool okPerf = AIWaitProbe.SysPerf(out long avail, out long commit, out long pagesIn, out long reads);
                bool okMs = GlobalMemoryStatusEx(ref ms);
                double availMb = avail * 4096.0 / (1 << 20), msAvailMb = ms.AvailPhys / (double)(1 << 20), commitMb = commit * 4096.0 / (1 << 20), msCommitMb = ms.TotalPageFile / (double)(1 << 20);
                bool near = okPerf && okMs && Math.Abs(availMb - msAvailMb) <= Math.Max(256, msAvailMb * 0.05) && Math.Abs(commitMb - msCommitMb) <= Math.Max(64, msCommitMb * 0.01);
                Program.Check(near && pagesIn >= reads && reads >= 0,
                    $"WP10a. SYSTEM_PERFORMANCE_INFORMATION: AvailablePages {availMb:F0} MB vs GlobalMemoryStatusEx {msAvailMb:F0} MB, CommitLimit {commitMb:F0} MB vs {msCommitMb:F0} MB (the offsets hold); page reads {reads}, pages in {pagesIn}");
                var a = new AIWaitSnap(); var b = new AIWaitSnap();
                p.Take(ref a); Spin(30); p.Take(ref b);
                string pf = AIWaitProbe.PagingFields(a, b);
                Program.Check(a.SysPageReads >= 0 && b.SysPageReads >= a.SysPageReads && b.SysPagesIn >= a.SysPagesIn && Regex.IsMatch(pf, @"^; sys hard-fault reads \+\d+ pages \+\d+$"),
                    "WP10b. the snapshot reads the counters and they only go up: " + pf);
            }
            var x = new AIWaitSnap { SysPageReads = 4294967290, SysPagesIn = 100 }; var y = new AIWaitSnap { SysPageReads = 5, SysPagesIn = 460 };
            var u = new AIWaitSnap { SysPageReads = -1, SysPagesIn = -1 };
            Program.Check(AIWaitProbe.PagingFields(x, y) == "; sys hard-fault reads +11 pages +360" && AIWaitProbe.PagingFields(u, y) == "" && AIWaitProbe.PagingFields(x, u) == "",
                "WP10c. the field: a 32-bit wrap is a small difference; not read: no field");
            string probe = "; probe main=3.21ms proc=45.2ms procTimes=46.9ms sys=10.4% cpus=16 ioR=2 ioW=5 ioO=40 ioKB=40 rate=4.700GHz at=01:09:12.345";
            string h = "[AIPlayerSpike] t=5390.2 HITCH frame 64.3ms: mod 5.9ms, outside the mod 58.4ms; GC gen0+0 gen1+0 gen2+0; log 0 lines 0 chars; main thread cpu 15.6ms; page faults +6"
                + probe + "; sys hard-fault reads +11 pages +360 | sections: ai:Claude 5.9, goals.check 5.1, goals.refresh 5.0, goals.done.smelt 4.9, smelt.view 4.8 | AIs: Claude: decision none, prep none, planner none | unity dt 9.1ms";
            var probeRe = new Regex(@"; probe main=(\S+) proc=(\S+) procTimes=(\S+) sys=(\S+) cpus=(\d+) ioR=(\S+) ioW=(\S+) ioO=(\S+) ioKB=(\S+) rate=(\S+?)(?: at=(\d\d:\d\d:\d\d(?:\.\d+)?))?(?= \| |;|$)");   // waitclass.mjs probeOf
            var hre = new Regex(@"HITCH frame ([\d.]+)ms: mod ([\d.]+)ms, outside the mod ([\d.]+)ms; GC gen0\+(\d+) gen1\+(\d+) gen2\+(\d+); log (\d+) lines (\d+) chars(?:; (\d+) more)?.*? \| sections: (.*?) \| AIs: (.*?)(?: \| notes: (.*?))?(?: \| unity dt [\d.]+ms)?$");
            var pm = probeRe.Match(h); var hm = hre.Match(h);
            Program.Check(pm.Success && pm.Groups[10].Value == "4.700GHz" && pm.Groups[11].Value == "01:09:12.345" && hm.Success && hm.Groups[10].Value.EndsWith("smelt.view 4.8")
                && Regex.Match(h, @"; page faults \+(\d+)").Groups[1].Value == "6",
                "WP10d. with the hard-fault field after the probe: waitclass.mjs probeOf, hitch.mjs's HITCH pattern and the page faults field read the line as before");
            string fp = Src("AIFrameProf.cs");
            int fl = fp.IndexOf("AIWaitProbe.Fields(in _waitPrev, in _waitNow", StringComparison.Ordinal), pg = fp.IndexOf("AIWaitProbe.PagingFields(in _waitPrev, in _waitNow)", StringComparison.Ordinal), sec = fp.IndexOf("$\" | sections:", StringComparison.Ordinal);
            Program.Check(fl > 0 && pg > fl && sec > pg, "WP10e. FrameEnd: the hard-fault field right after the probe fields, before ' | sections'");
        }

        // ---------------------------------------------------------------- WP11 this process's hard faults, 1 s samples (검수 M2)
        {
            // 재검수 R-M1: the window covering a frame (the HITCHPF line) from the ring, filled by hand (before the timer runs)
            {
                AIHardFaults.ResetForTests();
                long F = 10_000_000;   // a Stopwatch frequency of 10 MHz for the arithmetic
                bool none0 = !AIHardFaults.Covering(5 * F, 5 * F + F / 2, out _, out _, out _);
                AIHardFaults.PushForTests(4 * F, 100); AIHardFaults.PushForTests(5 * F - F / 10, 110);
                bool notYet = !AIHardFaults.Covering(5 * F, 5 * F + F / 2, out _, out _, out _) && AIHardFaults.LastT == 5 * F - F / 10;   // no sample after its end yet
                AIHardFaults.PushForTests(6 * F - F / 10, 260);
                bool cov = AIHardFaults.Covering(5 * F, 5 * F + F / 2, out long n, out long tb, out long ta);
                string line = AIHardFaults.CoverLine("01:09:06.000", 500.0f, n, 5 * F, 5 * F + F / 2, tb, ta, F);
                for (int i = 0; i < 20; i++) AIHardFaults.PushForTests(7 * F + i * F, 300 + i);   // the ring (16) forgets the oldest
                bool gone = !AIHardFaults.Covering(5 * F, 5 * F + F / 2, out _, out _, out _);
                AIHardFaults.ResetForTests();
                Program.Check(none0 && notYet && cov && n == 150 && tb == 5 * F - F / 10 && ta == 6 * F - F / 10 && gone
                    && line == "HITCHPF at=01:09:06.000 frame 500.0ms: proc hard faults +150 over 1.0s covering it (0.1s before its start, 0.4s after its end)",
                    "WP11e. 재검수 R-M1: the covering window = the last sample before the frame's start to the first after its end (none before that sample; none once the ring forgot the one before): " + line);
                string fp11 = Src("AIFrameProf.cs"), ag = Src("AIAgents.cs");
                Program.Check(fp11.Contains("if (_waitInit) PfKeep(prevEnd, ts, dtMs, atNow);") && fp11.Contains("if (_pfN == 0) return null;") && fp11.Contains("AIWaitProbe.Fields(in _waitPrev, in _waitNow, AIWaitProbe.CyclesPerMs, atNow)")
                    && ag.Contains("string hitchPf = AIFrameProf.TakeHitchFaults();") && ag.IndexOf("string hitchPf = AIFrameProf.TakeHitchFaults();") > ag.IndexOf("string hitch = AIFrameProf.FrameEnd(now, dtMs);"),
                    "WP11f. the wiring: a HITCH line keeps its frame (start, end, its at=); once a frame the caller asks for the HITCHPF line (one compare while nothing waits)");
            }
            if (Win && IntPtr.Size == 8)
            {
                // 재검수 R-L4: the layout — this process's entry by its id (0x50), its thread count (0x04) and high watermark (0x14 >=
                // 0x04), its cycle time (0x18) between two QueryProcessCycleTime reads: so the ULONG at 0x10 is HardFaultCount
                var before = new AIWaitSnap(); var after = new AIWaitSnap();
                p.Take(ref before);
                var sw = Stopwatch.StartNew();
                bool got = AIHardFaults.Sample(out AIHardFaults.Entry e);
                double sampleMs = sw.Elapsed.TotalMilliseconds;
                p.Take(ref after);
                int realThreads = Process.GetCurrentProcess().Threads.Count;
                AISysProbe.Memory(out long allFaults, out _);
                bool cycOk = before.ProcCyc > 0 && e.CycleTime >= before.ProcCyc * 0.95 && e.CycleTime <= after.ProcCyc * 1.05;   // the kernel may add a running slice late: 5% either way (the fields beside it are bytes or FILETIMEs, far off)
                Program.Check(got && e.HardFaults >= 0 && e.HardFaults <= allFaults && e.Threads > 0 && Math.Abs(e.Threads - realThreads) <= Math.Max(4, realThreads / 4)
                    && e.ThreadsHigh >= e.Threads && e.ThreadsHigh < 100_000 && cycOk,
                    $"WP11a. SystemProcessInformation: this process's entry by its id (0x50); threads {e.Threads} (Process says {realThreads}: 0x04), high watermark {e.ThreadsHigh} (0x14), cycle time {e.CycleTime} between {before.ProcCyc} and {after.ProcCyc} (0x18); so hard faults {e.HardFaults} (0x10) <= all faults {allFaults}; one sample {sampleMs:F1} ms on the calling thread");
                AIHardFaults.Start();
                string field = ""; var wait = Stopwatch.StartNew();
                while (wait.ElapsedMilliseconds < 4000 && (field = AIHardFaults.Field()) == "") Thread.Sleep(50);
                var fre = new Regex(@"^; proc hard faults \+\d+ in [\d.]+s, [\d.]+s old$");
                // 재검수 R-L4: what the main thread does a frame while a HITCH waits (LastT) allocates nothing; Field (a HITCH line only) is timed
                long g0 = GC.GetAllocatedBytesForCurrentThread(); long sumT = 0;
                for (int i = 0; i < 1000; i++) sumT += AIHardFaults.LastT;
                long allocLast = GC.GetAllocatedBytesForCurrentThread() - g0;
                var sw2 = Stopwatch.StartNew();
                for (int i = 0; i < 1000; i++) AIHardFaults.Field();
                double usField = sw2.Elapsed.TotalMilliseconds;   // ms per 1000 = us per call
                Program.Check(fre.IsMatch(field) && !AIHardFaults.Off && wait.ElapsedMilliseconds < 4000 && allocLast == 0 && sumT != 0,
                    $"WP11b. the timer (thread pool) has two samples within {wait.ElapsedMilliseconds} ms: '{field}'; the per-frame look while a HITCH waits allocates {allocLast} bytes / 1000; Field on a HITCH line {usField:F2} us");
            }
            Program.Check(AIHardFaults.FieldOf(1000, 4294967295, 1000 + 10_000_000, 9, 1000 + 14_000_000, 10_000_000) == "; proc hard faults +10 in 1.0s, 0.4s old"
                && AIHardFaults.FieldOf(-1, -1, 5, 5, 6, 10) == "" && AIHardFaults.FieldOf(5, 1, 5, 2, 6, 10) == "",
                "WP11c. the field: the window and its age, a 32-bit wrap; no field before two samples");
            string h = "[AIPlayerSpike] t=5390.2 HITCH frame 64.3ms: mod 5.9ms, outside the mod 58.4ms; GC gen0+0 gen1+0 gen2+0; log 0 lines 0 chars; main thread cpu 15.6ms; page faults +6"
                + "; probe main=3.21ms proc=45.2ms procTimes=46.9ms sys=10.4% cpus=16 ioR=2 ioW=5 ioO=40 ioKB=40 rate=4.700GHz at=01:09:12.345; sys hard-fault reads +11 pages +360; proc hard faults +7 in 1.0s, 0.4s old | sections: ai:Claude 5.9 | AIs: Claude: decision none, prep none, planner none | unity dt 9.1ms";
            var probeRe = new Regex(@"; probe main=(\S+) proc=(\S+) procTimes=(\S+) sys=(\S+) cpus=(\d+) ioR=(\S+) ioW=(\S+) ioO=(\S+) ioKB=(\S+) rate=(\S+?)(?: at=(\d\d:\d\d:\d\d(?:\.\d+)?))?(?= \| |;|$)");
            var hre = new Regex(@"HITCH frame ([\d.]+)ms: mod ([\d.]+)ms, outside the mod ([\d.]+)ms; GC gen0\+(\d+) gen1\+(\d+) gen2\+(\d+); log (\d+) lines (\d+) chars(?:; (\d+) more)?.*? \| sections: (.*?) \| AIs: (.*?)(?: \| notes: (.*?))?(?: \| unity dt [\d.]+ms)?$");
            string fp = Src("AIFrameProf.cs");
            int pg = fp.IndexOf("AIWaitProbe.PagingFields(in _waitPrev, in _waitNow) : \"\") + AIHardFaults.Field()", StringComparison.Ordinal), sec = fp.IndexOf("$\" | sections:", StringComparison.Ordinal);
            Program.Check(probeRe.Match(h).Groups[11].Value == "01:09:12.345" && hre.Match(h).Groups[10].Value == "ai:Claude 5.9" && pg > 0 && sec > pg && fp.Contains("if (!_waitInit) AIHardFaults.Start();"),
                "WP11d. the process field after the machine's: the probe, the HITCH pattern read the line as before; FrameEnd starts the sampler once and adds the field before ' | sections'");
        }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct MemStatus { public uint Length, MemoryLoad; public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual; }
    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] static extern bool GlobalMemoryStatusEx(ref MemStatus s);
}
