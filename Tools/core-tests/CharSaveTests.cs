using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// charsave (2026-11-14, work/2026-11/2026-11-13-준비계산-나누기/charsave-impl-1.md): the AI character file
// (AIPlayers/<world>/<name>.json) written by the record writer (Core/AICharSave.cs over Core/AIRecordWriter.cs) instead of
// AICharacterStore.Write's ToJson + WriteAllText + Delete + Move on the main thread. The same bytes, the original kept when
// the tmp or the target is held, a failure marks the character dirty, a read after a save waits and sees it, the quit
// flush writes it; the mod's side pinned by its source text (no file call left on the periodic save path).
public static class CharSaveTests
{
    static readonly List<string> _roots = new List<string>();
    static readonly int[] FastRetry = { 20, 40, 80 };
    static readonly int[] LongRetry = { 20, 40, 80, 160, 320, 640, 1280 };   // 2.5 s in all

    static string NewDir(string name)
    {
        string root = Path.Combine(Path.GetTempPath(), "cs-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8)); _roots.Add(root);
        string d = Path.Combine(root, name);
        Directory.CreateDirectory(d);
        return d;
    }

    // AICharacterStore.Write as it was at base-20261114b (bd711a65), the JSON given (JsonUtility.ToJson(cd, true) there and
    // here alike); beforeMove: a test holds the tmp between the delete and the move
    static void OldWrite(string path, string json, Action<string> beforeMove = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, json, new UTF8Encoding(false));
        if (File.Exists(path)) File.Delete(path);
        beforeMove?.Invoke(tmp);
        File.Move(tmp, path);
    }

    // a character file as JsonUtility.ToJson(cd, true) makes it (pretty, 4 spaces), with a non-ASCII name
    static string Json(string name, int coins) =>
        "{\n    \"version\": 9,\n    \"characterGuid\": \"0f3c\",\n    \"inventory\": [\n        {\n            \"objectID\": 110,\n            \"amount\": 25,\n            \"variation\": 0\n        }\n    ],\n"
        + $"    \"customization\": {{\n        \"name\": \"{name}\"\n    }},\n    \"coinAmount\": {coins}\n}}";

    public static void Run()
    {
        try { RunAll(); }
        finally { foreach (var r in _roots) try { Directory.Delete(r, true); } catch { } _roots.Clear(); }
    }

    static void RunAll()
    {
        // ---------------------------------------------------------------- CS1 the same bytes as before
        {
            string d = NewDir("bytes");
            string json = Json("클로드 Claude", 12);
            string oldP = Path.Combine(d, "old", "Claude.json"), syncP = Path.Combine(d, "sync", "Claude.json"), thrP = Path.Combine(d, "thread", "Claude.json");
            OldWrite(oldP, json);
            OldWrite(oldP, json);   // the second write of the old code (delete + move) gives the same file
            new AICharSave().Post(new AIRecordWriter(true), syncP, json);
            var wt = new AIRecordWriter(false); var s = new AICharSave();
            s.Post(wt, thrP, Json("x", 1)); wt.Flush(5000); s.Post(wt, thrP, json);   // a replace of an existing file, as every periodic save
            wt.Flush(5000); wt.Stop(1000);
            byte[] a = File.ReadAllBytes(oldP), b = File.ReadAllBytes(syncP), c = File.ReadAllBytes(thrP);
            Program.Check(a.SequenceEqual(b) && a.SequenceEqual(c) && a.Length > 3 && !(a[0] == 0xEF && a[1] == 0xBB && a[2] == 0xBF) && a.SequenceEqual(new UTF8Encoding(false).GetBytes(json)),
                $"CS1a. the character file's bytes are the old ones (UTF-8 without BOM, the same text; {a.Length} bytes): old Write = writer sync = writer thread, the folder made by the writer");
            Program.Check(!File.Exists(syncP + ".tmp") && !File.Exists(thrP + ".tmp") && !File.Exists(thrP + ".old"), "CS1b. no .tmp / .old left after a save");
        }

        // ---------------------------------------------------------------- CS2 a held tmp or target: the original stays
        {
            string d = NewDir("locked");
            string p = Path.Combine(d, "Claude.json");
            string v1 = Json("Claude", 1), v2 = Json("Claude", 2);
            // the old code: the tmp held (antivirus) between its delete and its move -> no character file at all
            OldWrite(p, v1);
            FileStream h0 = null; bool oldLost = false;
            try { OldWrite(p, v2, tmp => h0 = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read)); }
            catch (IOException) { oldLost = !File.Exists(p); }
            catch (UnauthorizedAccessException) { oldLost = !File.Exists(p); }
            h0?.Dispose();
            Program.Check(oldLost, "CS2a. (the problem) the old Delete-then-Move with the tmp held: the move fails and Claude.json is gone");

            File.Delete(p); if (File.Exists(p + ".tmp")) File.Delete(p + ".tmp");
            File.WriteAllText(p, v1, new UTF8Encoding(false));
            var w = new AIRecordWriter(false) { RetryDelaysMs = FastRetry, BreakAfter = 99 };
            var s = new AICharSave();
            FileStream hold = null;
            w.BeforeSwap = tmp => { if (hold == null) hold = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read); };
            s.Post(w, p, v2); w.Flush(5000);
            hold?.Dispose(); hold = null; w.BeforeSwap = null;
            Program.Check(File.Exists(p) && File.ReadAllText(p) == v1 && w.Failures == 1 && w.Retries >= FastRetry.Length,
                $"CS2b. the tmp held past every retry ({w.Retries}): the write fails, Claude.json keeps the last saved character");
            // the target held open (a reader without share-delete) past every retry
            var tgt = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read);
            s.Post(w, p, v2); w.Flush(5000);
            tgt.Dispose();
            Program.Check(File.Exists(p) && File.ReadAllText(p) == v1 && w.Failures == 2,
                "CS2c. the target held past every retry: the write fails, Claude.json is still the original (not deleted, not half written)");
            // held for a moment only: retried, then in. 2026-11-23 (시험흔들림): the retries of 140 ms in all (FastRetry) were
            // shorter than a busy machine can keep the thread that lets go after 50 ms waiting; 2.5 s of retries here, as RW8c
            w.RetryDelaysMs = LongRetry;
            tgt = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read);
            var tg = tgt; new Thread(() => { Thread.Sleep(50); tg.Dispose(); }).Start();
            s.Post(w, p, v2); w.Flush(5000);
            Program.Check(File.ReadAllText(p) == v2 && w.Failures == 2 && !File.Exists(p + ".old") && !File.Exists(p + ".tmp"),
                "CS2d. the target held for 50 ms: retried and swapped in, no .old / .tmp left");
            w.Stop(1000);
        }

        // ---------------------------------------------------------------- CS3 a failed write marks the character dirty
        {
            string d = NewDir("dirty");
            string p = Path.Combine(d, "Claude.json");
            File.WriteAllText(p, "v0");
            var w = new AIRecordWriter(false) { RetryDelaysMs = FastRetry, BreakAfter = 99 };
            var s = new AICharSave { AgainSecs = 0 }; var said = new List<string>(); s.OnDirty = said.Add;
            FileStream hold = null;
            w.BeforeSwap = tmp => { if (hold == null) hold = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read); };
            s.Post(w, p, "v1"); w.Flush(5000);
            hold?.Dispose(); hold = null; w.BeforeSwap = null;
            bool before = s.Dirty;
            w.Pump(_ => { });
            Program.Check(!before && s.Dirty && said.Count == 1 && said[0] == p && File.ReadAllText(p) == "v0",
                "CS3a. the write failed for good: the path comes back at Pump (main thread) and the character is dirty, said once");
            Program.Check(s.AgainDue() && !new AICharSave().AgainDue(), "CS3b. dirty: the periodic save is due again (AgainSecs 0 here, 10 s in the mod); a clean one is not");
            s.Post(w, p, "v2"); w.Flush(5000); w.Pump(_ => { });
            Program.Check(!s.Dirty && File.ReadAllText(p) == "v2", "CS3c. the save again goes: dirty is down, the file has the new data");
            // Check: the result at once after a wait (before the next Pump)
            hold = null; w.BeforeSwap = tmp => { if (hold == null) hold = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read); };
            s.Post(w, p, "v3"); w.WaitPath(p, 5000);
            hold?.Dispose(); hold = null; w.BeforeSwap = null;
            s.Check(w);
            Program.Check(s.Dirty && said.Count == 2, "CS3d. Check after the wait (a load): the newest save's failure is known at once, not at the next Pump");
            w.Pump(_ => { });
            Program.Check(said.Count == 2, "CS3e. the callback of the same failure later says nothing again");
            // an older post that fails while a newer one is queued: not dirty (the newer one carries the newer data)
            var s2 = new AICharSave(); var g = new ManualResetEventSlim(false);
            hold = null; int n = 0;
            w.BeforeWrite = (pp, t) => { if (t == "o1") g.Wait(5000); if (t == "o2") { hold?.Dispose(); hold = null; } };   // the tmp is let go once o1 failed
            w.BeforeSwap = tmp => { if (n++ == 0) hold = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read); };
            string p2 = Path.Combine(d, "Other.json");
            w.Barrier();   // the older one is not overtaken (a report's barrier): it is written and fails
            s2.Post(w, p2, "o1"); w.Barrier(); s2.Post(w, p2, "o2"); g.Set();
            SpinUntil(() => w.Queued == 0 && w.Done >= w.Posted); hold?.Dispose(); hold = null;
            w.BeforeWrite = null; w.BeforeSwap = null; w.Pump(_ => { });
            w.Flush(5000); w.Pump(_ => { });
            Program.Check(!s2.Dirty, $"CS3f. an older save failing after a newer one was posted does not mark dirty (the newer one: {(File.Exists(p2) ? File.ReadAllText(p2) : "none")})");
            w.Stop(1000);
        }

        // ---------------------------------------------------------------- CS4 a read after a save waits and sees it
        {
            string d = NewDir("read");
            string p = Path.Combine(d, "Claude.json");
            File.WriteAllText(p, "old");
            var w = new AIRecordWriter(false);
            var gate = new ManualResetEventSlim(false);
            w.BeforeWrite = (pp, t) => gate.Wait(5000);   // a disk stall of the writer
            var s = new AICharSave();
            s.Post(w, p, "new");
            SpinUntil(() => w.Queued == 0);
            string during = File.ReadAllText(p);
            new Thread(() => { Thread.Sleep(80); gate.Set(); }).Start();
            bool ok = w.WaitPath(p, 5000);
            string after = File.ReadAllText(p);
            Program.Check(during == "old" && ok && after == "new", "CS4a. a read right after the save would see the old file; after WaitPath (AICharacterStore.Prepare's wait) it sees the new one");
            // a wait that runs out says so (Prepare then joins with the data in memory or does not make a new character)
            gate.Reset(); s.Post(w, p, "newer"); SpinUntil(() => w.Queued == 0);
            bool late = w.WaitPath(p, 50);
            // 2026-11-23 (시험흔들림: "Claude.json is being used by another process" once while other gates ran): this
            // flush came right after the wait that ran out, so it was cut to ShortWaitMs (200 ms) and could return while
            // the writer was still in File.Replace of Claude.json; the read below then hit the file held by the writer
            // (or read the old text). A full flush waits for the write itself.
            gate.Set(); bool done = w.Flush(5000, full: true);
            Program.Check(!late && done && File.ReadAllText(p) == "newer", "CS4b. a wait that runs out returns false (the writer finishes the file afterwards)");
            w.Stop(1000);
        }

        // ---------------------------------------------------------------- CS5 the quit flush writes it
        {
            string d = NewDir("quit");
            string p = Path.Combine(d, "w1", "Claude.json");
            var w = new AIRecordWriter(false);
            var gate = new ManualResetEventSlim(false);
            w.BeforeWrite = (pp, t) => gate.Wait(5000);
            var s = new AICharSave();
            s.Post(w, p, Json("Claude", 7));
            bool notYet = !File.Exists(p);
            new Thread(() => { Thread.Sleep(30); gate.Set(); }).Start();
            bool ok = w.Flush(3000);   // AIRecords: Application.quitting += () => Flush("quit", 3000)
            Program.Check(notYet && ok && File.ReadAllText(p) == Json("Claude", 7), "CS5a. a save still queued at quit: the quit flush (3 s at most) writes it");
            s.Post(w, p, Json("Claude", 8));
            bool stopped = w.Stop(3000);
            Program.Check(stopped && File.ReadAllText(p) == Json("Claude", 8) && !w.Running, "CS5b. the mod's shutdown (AIRecords.Stop after DisposeAll) writes the leaving's save, then the thread ends");
        }

        Decisions();
        FullWaits();
        Wiring();
    }

    // ---------------------------------------------------------------- CS9 구현 2 (F1/F2/F6) + 구현 3 (G1): Prepare's way, as a table
    static void Decisions()
    {
        const AICharLoad.Way M = AICharLoad.Way.Memory, F = AICharLoad.Way.ReadFile, O = AICharLoad.Way.ReadOld, T = AICharLoad.Way.ReadTmp, N = AICharLoad.Way.CreateNew, G = AICharLoad.Way.GiveUp;
        // waited, dirty, memory, file, old, tmp, tmp whole -> way
        var rows = new (bool waited, bool dirty, bool memory, bool file, bool old, bool tmp, bool whole, AICharLoad.Way way, string what)[]
        {
            (true,  false, false, true,  false, false, false, F, "a join: the file"),
            (true,  false, true,  true,  false, false, false, F, "a rejoin, the last save written: the file (as before)"),
            (true,  false, false, false, false, false, false, N, "a first join: a new character"),
            (true,  true,  true,  true,  false, false, false, M, "the last save failed: the data in memory (written again), not the older file"),
            (false, true,  true,  true,  false, false, false, M, "failed and the writer busy: the data in memory"),
            (false, false, true,  true,  false, false, false, M, "F1: the writer still on it, the data in memory: that, the file not read"),
            (false, false, false, true,  false, false, false, G, "F1: the writer still on it, nothing in memory (another world joined between): not joining, the older file not read"),
            (false, false, false, false, false, false, false, G, "the writer still on it and no file seen: not joining"),
            (false, false, false, false, true,  true,  true,  G, "the writer still on it: neither .old nor .tmp is read"),
            (true,  false, false, false, true,  false, false, O, "F2: only .old left: read from .old (and written back)"),
            (true,  false, false, false, true,  true,  false, O, "F2 / G1: .old and a cut .tmp left: read from .old"),
            (true,  false, false, false, true,  true,  true,  T, "G1: .old and a whole .tmp left: the .tmp (the newer save)"),
            (true,  false, false, false, false, true,  false, G, "F2: only .tmp left: not joining, no new character"),
            (true,  false, false, false, false, true,  true,  G, "F2: only a whole .tmp left (no .old): still not joining"),
            (true,  false, true,  false, true,  true,  true,  M, "the file gone but its last snapshot in memory: that (newer than .old / .tmp), written again"),
            (true,  false, false, true,  true,  true,  true,  F, "the file there (an .old / .tmp left beside it): the file"),
        };
        var bad = rows.Where(r => AICharLoad.Decide(r.waited, r.dirty, r.memory, r.file, r.old, r.tmp, r.whole) != r.way).Select(r => r.what).ToList();
        Program.Check(bad.Count == 0, $"CS9a. Decide on the table ({rows.Length} rows: F1 timeout, F2 .old / .tmp, G1 whole .tmp over .old, rejoin, dirty, first join){(bad.Count > 0 ? ": wrong for " + string.Join(" | ", bad) : "")}");
        // every combination: the rules that must always hold
        int n = 0; var broken = new List<string>();
        for (int b = 0; b < 128; b++)
        {
            bool waited = (b & 1) != 0, dirty = (b & 2) != 0, memory = (b & 4) != 0, file = (b & 8) != 0, old = (b & 16) != 0, tmp = (b & 32) != 0, whole = (b & 64) != 0;
            if (whole && !tmp) continue;   // a whole .tmp is a .tmp
            var way = AICharLoad.Decide(waited, dirty, memory, file, old, tmp, whole); n++;
            string k = $"w{(waited ? 1 : 0)} d{(dirty ? 1 : 0)} m{(memory ? 1 : 0)} f{(file ? 1 : 0)} o{(old ? 1 : 0)} t{(tmp ? 1 : 0)}{(whole ? "W" : "")} -> {way}";
            if (way == N && !(waited && !memory && !file && !old && !tmp)) broken.Add("new " + k);
            if (!waited && way != M && way != G) broken.Add("read after a timeout " + k);
            if (way == M && !memory) broken.Add("memory without data " + k);
            if (way == F && !file || way == O && !old || way == T && !(tmp && whole)) broken.Add("read of a missing file " + k);
            if (way == O && tmp && whole) broken.Add(".old over a whole .tmp " + k);
            if (memory && dirty && way != M) broken.Add("older file over failed data " + k);
        }
        Program.Check(n == 96 && broken.Count == 0, "CS9b. every combination (96): a new character only when the wait finished and no file, .old, .tmp or data in memory is there; after a timeout never a read; failed data in memory always wins; never .old over a whole .tmp" + (broken.Count > 0 ? ": " + string.Join(" | ", broken.Take(5)) : ""));
        string j = Json("Claude \\\"x\\\" {y}", 3);
        int inner = j.IndexOf("        }", StringComparison.Ordinal) + 9;   // cut right after the inventory item's closing brace
        Program.Check(AICharLoad.LooksWhole(j) && !AICharLoad.LooksWhole("") && !AICharLoad.LooksWhole("   ") && !AICharLoad.LooksWhole(null) && !AICharLoad.LooksWhole("{}")
            && !AICharLoad.LooksWhole(j.Substring(0, 60)) && !AICharLoad.LooksWhole(j.Substring(0, inner)) && !AICharLoad.LooksWhole(j.Substring(0, inner) + "}") && !AICharLoad.LooksWhole("{\"a\": 1} {\"b\": 2}"),
            "CS9c. a .old / .tmp is used only when it is one whole JSON object (empty, cut — also cut after an inner object — or two objects: not used; braces in strings skipped)");
        Program.Check(AICharLoad.PutBackFrom(true, true, j) == ".tmp" && AICharLoad.PutBackFrom(true, true, j.Substring(0, 60)) == ".old" && AICharLoad.PutBackFrom(true, false, null) == ".old"
            && AICharLoad.PutBackFrom(false, true, j) == null && AICharLoad.PutBackFrom(false, false, null) == null,
            "CS9d. (G1) AIRecords.WaitPath's put-back: a whole .tmp beside the .old goes in (newer), else the .old; nothing without an .old (unchanged)");
    }

    // ---------------------------------------------------------------- CS10 구현 2 (F3): full waits keep their time after a timeout
    static void FullWaits()
    {
        string d = NewDir("full");
        string p = Path.Combine(d, "Claude.json");
        // 2026-11-23 (시험흔들림): limits a busy machine cannot reach — the cut wait asks for 20 s and must come back under
        // 5 s (was 2 s asked, under 1 s; ShortWaitMs is 100 ms), the full waits may take 10 s (was 3 s) for a release
        // after 400 ms, and the clock of the full wait starts before the releasing thread (it started after it, so a test
        // thread switched out between the two saw the release sooner than 250 ms)
        var w = new AIRecordWriter(false) { ShortWaitMs = 100 };
        var gate = new ManualResetEventSlim(false);
        w.BeforeWrite = (pp, t) => gate.Wait(60000);
        w.Replace(p, "a"); SpinUntil(() => w.Queued == 0);
        bool first = w.WaitPath(p, 30);   // runs out: the short window starts
        var sw = System.Diagnostics.Stopwatch.StartNew();
        bool shortOne = w.WaitPath(p, 20000);
        long shortMs = sw.ElapsedMilliseconds;
        sw.Restart();
        new Thread(() => { Thread.Sleep(400); gate.Set(); }).Start();
        bool fullOne = w.WaitPath(p, 10000, full: true);
        long fullMs = sw.ElapsedMilliseconds;
        Program.Check(!first && !shortOne && shortMs < 5000 && fullOne && fullMs >= 250 && File.ReadAllText(p) == "a",
            $"CS10a. after a timeout an ordinary wait is cut short ({shortMs} ms of 20000, unchanged); a full one (the join) waits its own time and sees the write ({fullMs} ms)");
        gate.Reset(); w.Replace(p, "b"); SpinUntil(() => w.Queued == 0);
        w.WaitPath(p, 30);
        new Thread(() => { Thread.Sleep(400); gate.Set(); }).Start();
        bool flushed = w.Flush(10000, full: true);
        Program.Check(flushed && File.ReadAllText(p) == "b", "CS10b. a full flush (leave, quit, shutdown) right after a timeout still waits for the leaving's save");
        w.Stop(1000);
    }

    static void SpinUntil(Func<bool> ok) { long t0 = Environment.TickCount; while (!ok() && Environment.TickCount - t0 < 5000) Thread.Sleep(1); }

    // the method each "File." / "Directory." call of the store sits in
    static string MethodAt(string src, int at)
    {
        var ms = Regex.Matches(src.Substring(0, at), @"\n    (?:public|private|internal) static [^\n(=]*?(\w+)\s*\(");
        return ms.Count == 0 ? "?" : ms[ms.Count - 1].Groups[1].Value;
    }

    static string Body(string src, string sig)
    {
        int i = src.IndexOf(sig, StringComparison.Ordinal);
        if (i < 0) return "";
        int open = src.IndexOf('{', i), depth = 0;
        for (int k = open; k < src.Length; k++)
        {
            if (src[k] == '{') depth++;
            else if (src[k] == '}' && --depth == 0) return src.Substring(i, k - i + 1);
        }
        return "";
    }

    static void Wiring()
    {
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string Src(string f) => File.ReadAllText(Path.Combine(scripts, f)).Replace("\r\n", "\n");
        string store = Src("AICharacterStore.cs"), mod = Src("AIPlayerSpikeMod.cs"), rec = Src("AIRecords.cs");
        string code = Regex.Replace(store, @"//[^\n]*", "");   // the code, not its comments

        string save = Body(code, "public static void SaveFromServer("), write = Body(code, "private static void Write(");
        var io = new Regex(@"\b(File|Directory|FileInfo|DirectoryInfo|FileStream|StreamWriter|StreamReader)\b\s*[\.(]|\bnew\s+(FileInfo|FileStream|StreamWriter)\b");
        Program.Check(save.Length > 0 && write.Length > 0 && !io.IsMatch(save) && !io.IsMatch(write),
            "CS6a. the periodic save path (SaveFromServer -> Write) has no File / Directory / stream call on the main thread");
        Program.Check(write.Contains("st._save.Post(AIRecords.Writer, path, JsonUtility.ToJson(cd, true));") && save.Contains("Write(S, _path, cd);"),
            "CS6b. Write makes the JSON as before (JsonUtility.ToJson(cd, true)) and posts it to the record writer; SaveFromServer goes through it");
        Program.Check(!code.Contains("File.Delete(path)") && !code.Contains("File.Move(tmp, path)") && !code.Contains("new UTF8Encoding(false)"),
            "CS6c. the delete-then-move of the character file is gone from the store");
        var where = new SortedSet<string>();
        foreach (Match m in Regex.Matches(code, @"\b(File|Directory)\.\w+\(")) where.Add(MethodAt(code, m.Index));
        Program.Check(where.SetEquals(new[] { "Prepare", "EnsureWeaponOnce", "TestOnlyGiveFromFile" }),
            "CS6d. file calls left in the store are only the one-off ones: Prepare (join: the legacy note, the read), EnsureWeaponOnce (the one-time weapon marker), TestOnlyGiveFromFile (test only): " + string.Join(", ", where));

        // the reads wait: Prepare waits for the file (and the previous world's) before File.Exists / ReadAllText of it
        string prep = Body(code, "public static bool Prepare(");
        int wPath = prep.IndexOf("bool waited = AIRecords.WaitPath(path, \"character file load\", full: true);", StringComparison.Ordinal);
        int wPrev = prep.IndexOf("AIRecords.WaitPath(st._path, \"character file (previous world)\", full: true);", StringComparison.Ordinal);
        int check = prep.IndexOf("st._save.Check(w);", StringComparison.Ordinal);
        int probe = prep.IndexOf("if (waited)\n", StringComparison.Ordinal), decide = prep.IndexOf("var way = AICharLoad.Decide(waited, dirty, mem != null, file, old, tmp, AICharLoad.LooksWhole(tmpText));", StringComparison.Ordinal);
        string probeBlock = probe < 0 ? "" : Body(prep.Substring(probe), "if (waited)");
        int caseFile = prep.IndexOf("case AICharLoad.Way.ReadFile:", StringComparison.Ordinal), caseOld = prep.IndexOf("case AICharLoad.Way.ReadOld:", StringComparison.Ordinal),
            caseNew = prep.IndexOf("case AICharLoad.Way.CreateNew:", StringComparison.Ordinal);
        int read = prep.IndexOf("File.ReadAllText(path, Encoding.UTF8)", StringComparison.Ordinal), readOld = prep.IndexOf("File.ReadAllText(path + \".old\", Encoding.UTF8)", StringComparison.Ordinal);
        int make = prep.IndexOf("CreateNewCharacter(aiName, aiGuid)", StringComparison.Ordinal);
        Program.Check(wPath > 0 && wPrev > 0 && wPrev < wPath && check > wPath && probe > check && decide > probe,
            "CS7a. Prepare (every join: world join, rejoin, /ai on restart) waits (full time) for the queued writes of the file before it looks at it, then knows the last save's result");
        Program.Check(Regex.Matches(prep, @"File\.Exists\(path").Count == 3 && Regex.Matches(probeBlock, @"File\.Exists\(path").Count == 3
            && Regex.Matches(prep, @"File\.ReadAllText\(path").Count == 3 && Regex.Matches(probeBlock, @"File\.ReadAllText\(path \+ "".tmp""").Count == 1
            && probeBlock.Contains("if (!file && mem == null && old && tmp)") && prep.IndexOf("case AICharLoad.Way.ReadTmp:", StringComparison.Ordinal) > caseOld && read > caseFile && read < caseOld && readOld > caseOld && readOld < caseNew
            && Regex.Matches(prep, @"CreateNewCharacter\(").Count == 1 && make > caseNew,
            "CS7b. Prepare (구현 2, F1/F2/F6; 구현 3, G1): the file, .old and .tmp are looked at only after a wait that finished (the .tmp read only with .old beside it and nothing in memory); the file is read only on Decide's ReadFile, .old only on ReadOld, a new character only on CreateNew");
        Program.Check(prep.Contains("if (!AICharLoad.LooksWhole(text))") && prep.Contains("Write(st, path, _current);") && Regex.Matches(prep, @"GiveUp\(aiName, path, ").Count == 3
            && code.Contains("JoinNotice(aiName, whyKo);") && code.Contains("AIPlayerSpikeMod.Reply($\"AI {aiName}: {whyKo} 들어오지 않았습니다.") && code.Contains("JoinNotice(aiName, \"캐릭터 파일을 읽지 못해\");"),
            "CS7e. .old read only when whole and written back; every give-up (busy, only .tmp, a broken .old, an error) is said in the chat too (F5)");
        Program.Check(prep.Contains("st._prev.Post(w, st._path, st._prevJson);") && prep.Contains("st._prev.Post(w, p0, st._prevJson);") && prep.Contains("st._prev.Check(w);"),
            "CS7f. (F4) a previous world's file written again from memory is tracked: its failure is said and it is written once more at the next join");
        var others = Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories).Where(f => !f.EndsWith("AICharacterStore.cs", StringComparison.Ordinal))
            .Where(f => { string t = File.ReadAllText(f); return t.Contains("AICharacterStore.FilePath(") || t.Contains("AiName + \".json\"") || t.Contains("aiName + \".json\""); })
            .Select(Path.GetFileName).ToList();
        Program.Check(others.Count == 0 && code.Contains("return Decode(JsonUtility.ToJson(_current));"),
            "CS7c. no other mod file builds or reads <name>.json; the server copy comes from memory (CreateServerCopy)" + (others.Count > 0 ? ": " + string.Join(", ", others) : ""));
        Program.Check(rec.Contains("public static bool WaitPath(string path, string what, int timeoutMs = 5000, bool full = false)") && rec.Contains("bool ok = Writer.WaitPath(path, timeoutMs, full);") && rec.Contains("return ok;")
            && rec.Contains("bool ok = Writer.Flush(timeoutMs, full: true);"),
            "CS7d. AIRecords.WaitPath says whether the wait finished; full for the character file's join; AIRecords.Flush (leave, quit, shutdown only) always full (F3)");
        var flushers = Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories).Where(f => Regex.IsMatch(File.ReadAllText(f), @"AIRecords\.Flush\(")).Select(Path.GetFileName).ToList();
        int fullUses = Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories).Sum(f => Regex.Matches(File.ReadAllText(f), @"full: true\)").Count);
        Program.Check(flushers.Count == 1 && flushers[0] == "AIPlayerSpikeMod.cs" && Regex.Matches(mod, @"AIRecords\.Flush\(").Count == 2 && fullUses == 3,
            $"CS7g. (F3, narrow) AIRecords.Flush is called only by the leave flushes (one member; a group, G2) plus the quit hook and Stop inside AIRecords; 'full: true' only there and in Prepare's two waits ({fullUses})");

        // leave / quit: the leave save is posted before the leave flush; the quit flush is hooked by the shared writer's first use
        int dispose = mod.IndexOf("internal static void DisposeThinWorld", StringComparison.Ordinal);
        int leaveSave = mod.IndexOf("AICharacterStore.SaveFromServer(server, _serverPlayer, \"leaving (\" + reason + \")\");", dispose, StringComparison.Ordinal);
        int leaveFlush = mod.IndexOf("AIRecords.Flush(\"leaving (\" + reason + \")\");", dispose, StringComparison.Ordinal);
        Program.Check(dispose > 0 && leaveSave > dispose && leaveFlush > leaveSave && mod.IndexOf("internal static void", dispose + 10, StringComparison.Ordinal) > leaveFlush,
            "CS8a. DisposeThinWorld (world leave, /ai off, restart, DisposeAll at shutdown / world unload) posts the character save before its own record flush");
        // 구현 3 (G2): members leaving together post every leave save, then one flush
        string all = Body(mod, "internal static void DisposeAll("), end = Body(mod, "private static void LeaveGroupEnd(");
        int upd = mod.IndexOf("if (!hosted) LeaveGroupBegin();", StringComparison.Ordinal), loop = mod.IndexOf("foreach (var a in AIAgent.All)", upd < 0 ? 0 : upd, StringComparison.Ordinal),
            updEnd = mod.IndexOf("} finally { if (!hosted) LeaveGroupEnd(\"left the hosted game\"); }", StringComparison.Ordinal);
        int iBegin = all.IndexOf("LeaveGroupBegin();", StringComparison.Ordinal), iDis = all.IndexOf("DisposeThinWorld(reason);", StringComparison.Ordinal);
        Program.Check(iBegin > 0 && iBegin < iDis && all.IndexOf("finally { LeaveGroupEnd(reason); }", StringComparison.Ordinal) > iDis
            && upd > 0 && loop > upd && loop - upd < 80 && updEnd > loop && mod.Substring(loop, updEnd - loop).Contains("Tick(hosted, server);")
            && mod.Contains("if (_leaveGroup > 0) _leaveGroupPosted = true;") && mod.Contains("else AIRecords.Flush(\"leaving (\" + reason + \")\");")
            && end.Contains("if (--_leaveGroup > 0) return;") && end.Contains("if (!_leaveGroupPosted) return;") && end.Contains("AIRecords.Flush(\"leaving (\" + reason + \", every member)\");"),
            "CS8d. (G2) DisposeAll and the host out of the hosted game: every member's leave save is posted, then one full flush after the last (not 5 s per member); one member leaving alone flushes itself");
        Program.Check(rec.Contains("Application.quitting += () => Flush(\"quit\", 3000);") && mod.IndexOf("AIRecords.Stop(\"mod shutdown\")", StringComparison.Ordinal) > mod.IndexOf("DisposeAll(\"mod shutdown\");", StringComparison.Ordinal),
            "CS8b. quit: the shared writer's quit flush; mod shutdown: Stop after DisposeAll's saves");
        Program.Check(mod.Contains("if (now - _lastAiSave >= SaveIntervalSeconds || AICharacterStore.SaveAgainDue())")
            && mod.Contains("using (AIFrameProf.S(\"save\")) AICharacterStore.SaveFromServer(server, _serverPlayer, \"periodic\");"),
            "CS8c. Step3_Drive: the periodic save (section 'save') also comes when the last write failed for good");
    }
}
