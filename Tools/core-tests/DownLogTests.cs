using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

// goals.check 대기 5.1 (2026-11-15, work/2026-11/2026-11-15-플레이끊김/goalscheck-wait.md): deaths.log held in memory
// (Core/AIDownLog). The lines are those File.ReadAllLines gave, RecentDowns / DownsNear give the same results from them
// with no file access, the append's bytes are those of the old File.AppendAllText, and a writer thread held on the file
// does not hold the report.
public static class DownLogTests
{
    static readonly List<string> _roots = new List<string>();
    static string NewDir(string name)
    {
        string root = Path.Combine(Path.GetTempPath(), "dl-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8)); _roots.Add(root);
        string d = Path.Combine(root, name);
        Directory.CreateDirectory(d);
        return d;
    }

    // the old AIVitals.RecentDowns (06c5bd30 AICombat.cs:267~283) on a file
    static List<string> OldRecent(string p, int n)
    {
        var res = new List<string>();
        if (!File.Exists(p)) return res;
        var lines = File.ReadAllLines(p, Encoding.UTF8);
        for (int i = Math.Max(0, lines.Length - n); i < lines.Length; i++)
        {
            string l = AIDownCause.ReportLine(lines[i]);
            if (l != null) res.Add(l);
        }
        return res;
    }
    // the old AIVitals.DownsNear's count per enemy name (names, before Enum.TryParse) on a file
    static Dictionary<string, int> OldCounts(string p)
    {
        var c = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!File.Exists(p) || new FileInfo(p).Length == 0) return c;
        foreach (var line in File.ReadAllLines(p, Encoding.UTF8))
            foreach (string name in AIDownCause.LineEnemies(line)) { c.TryGetValue(name, out int k); c[name] = k + 1; }
        return c;
    }
    static bool SameCounts(Dictionary<string, int> a, Dictionary<string, int> b)
        => a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out int v) && v == kv.Value) && a.Keys.SequenceEqual(b.Keys);

    const string L1 = "2026-11-05 10:00:00 DOWN #1 at (1.0,2.0) hunger 5; health [3s ago 40]; cause: 적 근처(마지막으로 본 적: AggressiveSlimeBlob 10.2 hp150, MushroomEnemy 10.7 hp105); running skill: 없음; goal: 없음; last choices: []";
    const string L2 = "2026-11-11 23:24:04 DOWN #2 at (5.8,48.0) hunger 40; health [5s ago 120, 1s ago 30]; by: [enemy:Caveling 30x3, enemy:CavelingBrute 40x1]; cause: Caveling에게 맞음(30x3); 보이는 적: Caveling; running skill: Attack x; goal: 구리 광석 모으기; last choices: [a | b]";
    const string L3 = "2026-11-12 08:00:00 DOWN #3 at (-3.5,7.25) hunger 0; health []; by: [explosion:WallNaturalExplosiveBlock 91x1]; cause: 폭발; running skill: 없음; goal: 없음; last choices: []";
    const string L4 = "2026-11-13 09:10:11 DOWN #4 at (2.0,2.0) hunger 9; health []; by: [unknown:원인_모름 40x1]; near: Caveling; cause: 원인 모름; running skill: 없음; goal: 없음; last choices: []";

    public static void Run()
    {
        try { RunAll(); }
        finally { foreach (var r in _roots) try { Directory.Delete(r, true); } catch { } _roots.Clear(); }
    }

    static void RunAll()
    {
        var utf8 = new UTF8Encoding(false);
        // ---------------------------------------------------------------- DL1 the lines of a file = File.ReadAllLines
        {
            string d = NewDir("load");
            var cases = new List<(string name, byte[] bytes)>
            {
                ("empty", new byte[0]),
                ("one", utf8.GetBytes(L1 + "\n")),
                ("four", utf8.GetBytes(L1 + "\n" + L2 + "\n" + L3 + "\n" + L4 + "\n")),
                ("no end", utf8.GetBytes(L1 + "\n" + L2)),
                ("crlf", utf8.GetBytes(L1 + "\r\n" + L2 + "\r\n")),
                ("cr", utf8.GetBytes(L1 + "\r" + L2 + "\r")),
                ("blank lines", utf8.GetBytes("\n\n" + L3 + "\n\n")),
                ("bom", new UTF8Encoding(true).GetPreamble().Concat(utf8.GetBytes(L2 + "\n" + L4 + "\n")).ToArray()),
                ("goal with a line end", utf8.GetBytes(L1.Replace("goal: 없음", "goal: 두 줄\n목표") + "\n" + L2 + "\n")),
                ("bad bytes", utf8.GetBytes(L1 + "\n").Concat(new byte[] { 0xFF, 0xFE, 0x41, 0x0A }).Concat(utf8.GetBytes(L3 + "\n")).ToArray()),
                ("long", utf8.GetBytes(string.Concat(Enumerable.Range(0, 300).Select(i => (i % 4 == 0 ? L1 : i % 4 == 1 ? L2 : i % 4 == 2 ? L3 : L4).Replace("DOWN #", "DOWN #" + i) + "\n")))),
            };
            var bad = new List<string>();
            foreach (var (name, bytes) in cases)
            {
                string p = Path.Combine(d, name.Replace(' ', '_') + ".log");
                File.WriteAllBytes(p, bytes);
                var log = AIDownLog.Load(p, AIDownLog.ReadFile);
                if (!log.Lines.SequenceEqual(File.ReadAllLines(p, Encoding.UTF8))) bad.Add(name + ": lines");
                foreach (int n in new[] { 0, 1, 3, 5, 1000 })
                    if (!log.Recent(n).SequenceEqual(OldRecent(p, n))) bad.Add($"{name}: Recent({n})");
                if (!SameCounts(log.Counts(), OldCounts(p))) bad.Add(name + ": counts");
                if (log.Bytes != new FileInfo(p).Length) bad.Add(name + ": bytes");
            }
            string none = Path.Combine(d, "none.log");
            var nl = AIDownLog.Load(none, AIDownLog.ReadFile);
            Program.Check(bad.Count == 0 && nl.Count == 0 && nl.Bytes == 0 && nl.Recent(5).Count == 0 && OldRecent(none, 5).Count == 0 && nl.Counts().Count == 0,
                $"DL1. {cases.Count} files + no file: the lines = File.ReadAllLines, Recent(n) = the old RecentDowns, the enemy counts = the old DownsNear's, Bytes = the length{(bad.Count > 0 ? ": " + string.Join(", ", bad) : "")}");
            var four = AIDownLog.Load(Path.Combine(d, "four.log"), AIDownLog.ReadFile);
            Program.Check(four.EnemiesCount("Caveling") == 2 && four.EnemiesCount("CavelingBrute") == 1 && four.EnemiesCount("AggressiveSlimeBlob") == 1 && four.EnemiesCount("WallNaturalExplosiveBlock") == 0 && four.EnemiesCount(null) == 0
                && four.Recent(2).SequenceEqual(new[] { AIDownCause.ReportLine(L3), AIDownCause.ReportLine(L4) }),
                "DL1b. EnemiesCount: by-causes and near count, an explosion counts for none, an old line for the first enemy seen; Recent(2) = the last two report lines");
        }

        // ---------------------------------------------------------------- DL2 adding = the file after the old append
        {
            string d = NewDir("add");
            var w = new AIRecordWriter(true) { RetryDelaysMs = new[] { 5 } };
            var bad = new List<string>();
            string[] starts = { "", L1 + "\n", L1, L1 + "\r", L1 + "\r\n" + L2 + "\r\n" };
            string[] adds = { "2026-11-15 17:36:08 " + L2.Substring(20) + "\n", "2026-11-15 17:40:00 " + L3.Substring(20) + "\n", "2026-11-15 17:41:00 goal: 두\n줄 " + L4.Substring(20) + "\n", "x \ud800 y 한글\n" };
            int k = 0;
            foreach (string start in starts)
            {
                k++;
                string pNew = Path.Combine(d, $"new{k}.log"), pOld = Path.Combine(d, $"old{k}.log");
                if (start != "") { File.WriteAllText(pNew, start, utf8); File.WriteAllText(pOld, start, utf8); }
                var log = AIDownLog.Load(pNew, AIDownLog.ReadFile);
                foreach (string a in adds)
                {
                    log.Add(a, w);
                    File.AppendAllText(pOld, a, new UTF8Encoding(false));   // the old AIVitals.Down
                    if (!File.ReadAllBytes(pNew).SequenceEqual(File.ReadAllBytes(pOld))) bad.Add($"start {k}: bytes after '{a.Substring(0, 10)}'");
                    if (!log.Lines.SequenceEqual(File.ReadAllLines(pOld, Encoding.UTF8))) bad.Add($"start {k}: lines after '{a.Substring(0, 10)}'");
                    if (!log.Recent(5).SequenceEqual(OldRecent(pOld, 5))) bad.Add($"start {k}: Recent");
                    if (!SameCounts(log.Counts(), OldCounts(pOld))) bad.Add($"start {k}: counts");
                    if (log.Bytes != new FileInfo(pOld).Length) bad.Add($"start {k}: Bytes");
                }
            }
            Program.Check(bad.Count == 0, $"DL2. adds after {starts.Length} file ends (none, \\n, no end, \\r, \\r\\n; a line end inside a goal, a lone surrogate): the bytes on disk = the old File.AppendAllText's, the lines / Recent / counts / Bytes = the file read again{(bad.Count > 0 ? ": " + string.Join(", ", bad.Take(6)) : "")}");
        }

        // ---------------------------------------------------------------- DL3 no file access after the load
        {
            string d = NewDir("probe");
            string p = Path.Combine(d, AIDownLog.FileName);
            File.WriteAllText(p, L1 + "\n" + L2 + "\n", utf8);
            int reads = 0;
            var log = AIDownLog.Load(p, path => { reads++; return AIDownLog.ReadFile(path); });
            var before = log.Recent(5);
            File.Delete(p);   // gone: anything read from the disk now would differ
            int writes = 0;
            var w = new AIRecordWriter(true) { BeforeWrite = (path, t) => writes++ };
            log.Add("2026-11-15 18:00:00 " + L3.Substring(20) + "\n", w);
            var after = log.Recent(5); int cav = log.EnemiesCount("Caveling"); var counts = log.Counts();
            for (int i = 0; i < 100; i++) { log.Recent(3); log.EnemiesCount("Caveling"); }
            Program.Check(reads == 1 && writes == 1 && before.Count == 2 && after.Count == 3 && after[2] == AIDownCause.ReportLine(L3.Replace("2026-11-12 08:00:00", "2026-11-15 18:00:00")) && cav == 1 && counts.Count == 3,
                $"DL3. file access: one read at the load (probe {reads}), one append through the writer ({writes}); Recent / Counts / EnemiesCount after the file was deleted read the lines in memory");
        }

        // ---------------------------------------------------------------- DL4 the writer thread held on deaths.log
        {
            string d = NewDir("held");
            string p = Path.Combine(d, AIDownLog.FileName);
            File.WriteAllText(p, L1 + "\n", utf8);
            var log = AIDownLog.Load(p, AIDownLog.ReadFile);
            var w = new AIRecordWriter(false);
            var hold = new ManualResetEventSlim(false); var inWrite = new ManualResetEventSlim(false);
            w.BeforeWrite = (path, t) => { if (path == p) { inWrite.Set(); hold.Wait(10000); } };
            string add = "2026-11-15 18:01:00 " + L2.Substring(20) + "\n";
            var sw = Stopwatch.StartNew();
            log.Add(add, w);
            double addMs = sw.Elapsed.TotalMilliseconds;
            bool held = inWrite.Wait(5000);
            sw.Restart();
            var r = log.Recent(5); int cav = log.EnemiesCount("Caveling");
            double readMs = sw.Elapsed.TotalMilliseconds;
            bool notYet = File.ReadAllText(p, Encoding.UTF8) == L1 + "\n";
            hold.Set();
            bool flushed = w.Flush(5000);
            bool same = log.Lines.SequenceEqual(File.ReadAllLines(p, Encoding.UTF8));
            w.Stop(1000);
            Program.Check(held && notYet && r.Count == 2 && r[1] == AIDownCause.ReportLine(add.TrimEnd('\n')) && cav == 1 && addMs < 100 && readMs < 100 && flushed && same,
                $"DL4. the writer held inside the deaths.log append (held {held}, file not written yet {notYet}): Add {addMs:F2} ms and Recent / EnemiesCount {readMs:F2} ms did not wait, the new down already in them; released: the file = the lines");
        }

        // ---------------------------------------------------------------- DL5 a failed append
        {
            string d = NewDir("fail");
            string p = Path.Combine(d, "file", AIDownLog.FileName);
            File.WriteAllText(Path.Combine(d, "file"), "a file where the folder should be");
            var w = new AIRecordWriter(true) { RetryDelaysMs = new[] { 1 } };
            var said = new List<string>();
            var log = new AIDownLog(p);
            log.Add("2026-11-15 18:02:00 " + L4.Substring(20) + "\n", w, said.Add);
            Program.Check(said.Count == 2 && said[0].Contains("posted once more") && said[1].Contains("not in the file") && w.Failures == 2 && log.Count == 1 && log.Recent(5).Count == 1,
                "DL5. an append that fails for good is posted once more and both failures are said; the down stays in memory (recent_downs this join): " + string.Join(" | ", said));
        }

        // ---------------------------------------------------------------- DL7 a failed first read, read again (review M1)
        {
            string d = NewDir("reload");
            string p = Path.Combine(d, AIDownLog.FileName);
            File.WriteAllText(p, L1 + "\n" + L2 + "\n", utf8);
            int calls = 0;
            Func<string, byte[]> flaky = path => { calls++; if (calls == 1) throw new IOException("sharing violation (test)"); return AIDownLog.ReadFile(path); };
            var log = AIDownLog.LoadOrEmpty(p, flaky, out Exception err0);
            bool failedFirst = err0 is IOException && !log.Loaded && log.Count == 0 && log.Recent(5).Count == 0 && log.EnemiesCount("Caveling") == 0;
            // a down while not loaded: in memory at once, its append held on the writer thread
            var w = new AIRecordWriter(false);
            var hold = new ManualResetEventSlim(false); var inWrite = new ManualResetEventSlim(false);
            w.BeforeWrite = (path, t) => { if (path == p) { inWrite.Set(); hold.Wait(10000); } };
            string add1 = "2026-11-15 18:10:00 " + L4.Substring(20) + "\n";
            log.Add(add1, w);
            inWrite.Wait(5000);
            bool notLoadedHasIt = log.Recent(5).Count == 1 && log.EnemiesCount("Caveling") == 1;
            bool waitedWriter = !log.TryReload(flaky, out Exception errHeld) && errHeld == null && calls == 1 && !log.Loaded;   // the append is not done: no read
            hold.Set(); w.Flush(5000);
            // a second down whose append failed for good (not posted here): the file does not have it
            string add2 = "2026-11-15 18:11:00 " + L3.Substring(20) + "\n";
            log.Add(add2, null);   // not posted: as if its append had failed — the file does not have it
            bool ok = log.TryReload(flaky, out Exception err1);
            var expect = File.ReadAllLines(p, Encoding.UTF8).ToList(); expect.Add(add2.TrimEnd('\n'));
            bool same = ok && err1 == null && log.Loaded && calls == 2 && log.Lines.SequenceEqual(expect)
                && log.Recent(10).SequenceEqual(expect.Select(AIDownCause.ReportLine).Where(x => x != null)) && log.EnemiesCount("Caveling") == 2 && log.EnemiesCount("AggressiveSlimeBlob") == 1;
            // once loaded, a later down is not kept apart and TryReload does nothing more
            log.Add("2026-11-15 18:12:00 " + L2.Substring(20) + "\n", null);
            bool after = log.TryReload(flaky, out _) && calls == 2 && log.Count == expect.Count + 1;
            w.Stop(1000);
            Program.Check(failedFirst && notLoadedHasIt && waitedWriter && same && after,
                $"DL7. review M1: a first read that throws leaves an empty log, not Loaded ({failedFirst}); this join's down is in it at once ({notLoadedHasIt}); no read again while its append is with the writer ({waitedWriter}); read again: the file's lines (the written down once) + the down the file misses, Recent / counts from them ({same}); then nothing more ({after})");
            // review L4: a log without a path posts nothing (the writer's count stays right) and keeps the down in memory
            var w4 = new AIRecordWriter(true);
            var nul = new AIDownLog(null);
            long seq = nul.Add("2026-11-15 18:13:00 " + L1.Substring(20) + "\n", w4);
            Program.Check(seq == 0 && w4.Posted == 0 && w4.Done == 0 && nul.Count == 1 && !nul.TryReload(AIDownLog.ReadFile, out _),
                "DL7b. review L4: no path — nothing posted (Posted 0, Done 0), the down in memory; no read again without a path");
        }

        // ---------------------------------------------------------------- DL6 the game-side wiring (not compiled here)
        {
            string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
            string combat = Src("AICombat.cs"), mem = Src("AIMemory.cs"), edge = Src("AIEdge.cs"), exped = Src("AIExpedition.cs"), plan = Src("AIPlanner.cs");
            int a = combat.IndexOf("public static List<string> RecentDowns(int n)"), b = combat.IndexOf("public static void NoteChoice(");
            int c = combat.IndexOf("public static int DownsNear(ObjectID enemy)"), e = combat.IndexOf("public static bool TakenStats(");
            string recent = a >= 0 && b > a ? combat.Substring(a, b - a) : "", near = c >= 0 && e > c ? combat.Substring(c, e - c) : "";
            int dn = combat.IndexOf("private static void Down(World server"); string down = dn >= 0 ? combat.Substring(dn) : "";
            bool noIo(string s) => s != "" && !s.Contains("File.") && !s.Contains("AIFileFlags") && !s.Contains("Directory.") && !s.Contains("CharDir");
            Program.Check(noIo(recent.Substring(0, Math.Max(0, recent.IndexOf("public static void LoadDowns(")))) && recent.Contains("if (log != null) return log.Recent(n);")
                && noIo(near) && near.Contains("foreach (var kv in log.Counts())") && near.Contains("S._downsNear[id] = c + kv.Value;")
                && down.Contains("DownLogFor(w)?.Add(built.Entry, built.DiskLine, AIRecords.Writer, out downId, m => AIPlayerSpikeMod.Log(m), timelineSeq: downSeq, goalText: downGoal);") && !down.Contains("File.AppendAllText"),
                "DL6a. RecentDowns and DownsNear read the lines in memory (no File / Directory / AIFileFlags / CharDir); a down's line goes through AIDownLog.Add to the record writer");
            Program.Check(recent.Contains("AIRecords.WaitPath(p, \"deaths.log load\");") && recent.Contains("log = AIDownLog.LoadOrEmpty(p, AIDownLog.ReadFile, out err);")
                && mem.Contains("AIVitals.LoadDowns(w);") && mem.IndexOf("AIVitals.LoadDowns(w);") > mem.IndexOf("MigrateLegacy(w);")
                && recent.Contains("if (log.TryReload(AIDownLog.ReadFile, out Exception err))") && combat.Contains("RetryDowns(now);   // review M1")
                && combat.IndexOf("RetryDowns(now);   // review M1") > combat.IndexOf("public static void Tick(World server, Entity player, float now)"),
                "DL6b. the file is read once at the world's memory load (AIMemory.Ensure, after the legacy copy), after a wait for the record writer; a failed read is read again from AIVitals.Tick (review M1), not from a report or a decision build");
            Program.Check(mem.Contains("if (!make && _charDirs.TryGetValue((worldId ?? \"\", member), out string known)) return known;") && mem.Contains("_path = Path.Combine(CharDir(w, true), \"memory.json\");")
                && edge.Contains("AIMemory.CharDir(AIPlayerSpikeMod.WorldId, true), \"basemap.json\")")
                && exped.Contains("AIRecords.Writer.Replace(path, ValuableStore.Write(s.Valuable), AIRecordWriter.Utf8);")   // mainfile B3: the writer makes the folder (WithDir)
                && plan.Contains("AIRecords.Writer.Replace(path, AvoidStore.Write(list.Zones), AIRecordWriter.Utf8);"),   // mainfile B2: the writer makes the folder (WithDir)
                "DL6c. CharDir makes the folder once per (world, member); the memory load and the main thread's own write (basemap) makes it again; the valuable kinds and avoid zones go to the record writer, which makes the folder (mainfile)");
        }
    }
}
