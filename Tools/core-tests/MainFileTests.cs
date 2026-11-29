using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// mainfile (2026-11-16, work/2026-11/2026-11-16-주스레드-파일작업/sweep.md, impl.md): the file system calls left on the main
// thread on per-second and per-judgement paths go to the frameworks already there — the switch snapshot (AIFileFlags,
// Core/AIFileWatch.cs), the record writer thread (Core/AIRecordWriter.cs) and the background read (Core/AIReadAhead.cs).
// Each part: the wiring in the Unity sources (source text) and a fake slow disk in the LQ8 / FW5 style (every file
// operation stalls 60–80 ms off the main thread; the main thread's calls stay short).
public static class MainFileTests
{
    static readonly List<string> _roots = new List<string>();
    static string NewDir(string name)
    {
        string root = Path.Combine(Path.GetTempPath(), "mf-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8)); _roots.Add(root);
        string d = Path.Combine(root, name);
        Directory.CreateDirectory(d);
        return d;
    }
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static string Code(string src) => Regex.Replace(src, @"//[^\n]*", "");   // the code, not its comments
    static string Body(string src, string sig)
    {
        int a = src.IndexOf(sig, StringComparison.Ordinal); if (a < 0) return "";
        int b = src.IndexOf('{', a), d = 1, e = b + 1;
        for (; e < src.Length && d > 0; e++) { if (src[e] == '{') d++; else if (src[e] == '}') d--; }
        return src.Substring(a, e - a);
    }
    static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
    static int Count(string s, string what) => s.Split(new[] { what }, StringSplitOptions.None).Length - 1;

    public static void Run()
    {
        try { Switches(); SavedPlan(); SmallSaves(); WorldBases(); FightTally(); }
        finally { foreach (var r in _roots) try { Directory.Delete(r, true); } catch { } _roots.Clear(); }
    }

    // ---------------------------------------------------------------- A1 AICombatSwitch, A2 MoveForkRefresh
    static void Switches()
    {
        string sw = Src("AICombatSwitch.cs"), refresh = Code(Body(Src("AIBrain.MoveFork.cs"), "private static void MoveForkRefresh("));
        string swCode = Code(Body(sw, "public static void Refresh(string dir, bool test)"));
        // MF1: the switch files through the snapshot; the measure file read only when its length / time changed
        // hitchport (2026-11-23): official made the switch combatscript.off (기본 켬) and added combatcommit.off, combatrange.off,
        // combatranged.off beside it — every one of them through the snapshot too
        bool a1 = swCode.Contains("on = !AIFileFlags.Exists(Path.Combine(dir, \"combatscript.off\"));")
            && swCode.Contains("commit = !AIFileFlags.Exists(Path.Combine(dir, \"combatcommit.off\"));")
            && swCode.Contains("range = !AIFileFlags.Exists(Path.Combine(dir, \"combatrange.off\"));")
            && swCode.Contains("ranged = !AIFileFlags.Exists(Path.Combine(dir, \"combatranged.off\"));")
            && swCode.Contains("watch = AIFileFlags.Exists(Path.Combine(dir, \"combatwatch.on\"));")
            && swCode.Contains("var st = AIFileFlags.Get(p);")
            && swCode.Contains("else if (_rawStat.Exists && st.Length == _rawStat.Length && st.WriteUtc == _rawStat.WriteUtc) raw = _raw;")
            && swCode.Contains("else { raw = File.ReadAllText(p); if (raw.Length > 200) raw = raw.Substring(0, 200); _rawStat = st; }")
            && Count(swCode, "File.ReadAllText(") == 1 && !Regex.IsMatch(swCode, @"(?<!AIFileFlags\.)\bFile\.(?!ReadAllText\()")
            && swCode.Contains("catch { raw = null; _rawStat = default; }") && swCode.Contains("else _rawStat = default;");
        Program.Check(a1, "MF1. AICombatSwitch.Refresh: combatscript.off / combatcommit.off / combatrange.off / combatranged.off / combatwatch.on / combatmeasure.on are read from the switch snapshot (no File.Exists); the measure file's text is read only when its length or write time changed (or after it was gone / not honoured / a failed read)");
        bool a2 = refresh.Contains("mfOn = AIFileFlags.Exists(Path.Combine(Application.persistentDataPath, \"AIPlayers\", \"movefork.on\"));")
            && !Regex.IsMatch(refresh, @"(?<!AIFileFlags\.)\bFile\.");
        Program.Check(a2, "MF2. AIBrain.MoveForkRefresh: movefork.on is read from the switch snapshot (no File call in the refresh)");

        // MF3 (fake slow disk, FW5 / LQ8 style): every look stalls 80 ms on the poll thread; the reads Refresh makes each
        // second (the combat files and movefork.on) stay short, and the measure file's (length, time) — what Refresh
        // compares — is the same while untouched (no read) and changes when it is written again (read once)
        string d = NewDir("ai");
        string script = Path.Combine(d, "combatscript.off"), commit = Path.Combine(d, "combatcommit.off"), range = Path.Combine(d, "combatrange.off"), ranged = Path.Combine(d, "combatranged.off"), watch = Path.Combine(d, "combatwatch.on"), measure = Path.Combine(d, "combatmeasure.on"), fork = Path.Combine(d, "movefork.on");
        File.WriteAllText(measure, "stand");   // no combatscript.off: the switch is on (기본 켬)
        var w = new AIFileWatch { PollMs = 5 };
        var first = w.Get(measure); w.Exists(script); w.Exists(commit); w.Exists(range); w.Exists(ranged); w.Exists(watch); w.Exists(fork);   // first looks: on the calling thread (as File.Exists)
        w.Probe = p => { Thread.Sleep(80); return AIFileWatch.Look(p); };
        double max = 0; int reads = 0; var last = first;
        for (int i = 0; i < 60; i++)
        {
            long t0 = Stopwatch.GetTimestamp();
            bool on = !w.Exists(script), wa = on && w.Exists(watch), co = !w.Exists(commit), rg = !w.Exists(range), rd = !w.Exists(ranged); var st = w.Get(measure); bool mf = w.Exists(fork);
            max = Math.Max(max, Ms(Stopwatch.GetTimestamp() - t0));
            if (st.Exists && !(st.Length == last.Length && st.WriteUtc == last.WriteUtc)) { reads++; last = st; }   // Refresh's rule
            if (i == 20) File.WriteAllText(measure, "back 2");
            Thread.Sleep(10);
        }
        w.WaitRound(5000);
        var end = w.Get(measure); if (!(end.Length == last.Length && end.WriteUtc == last.WriteUtc)) reads++;
        double slow; { long t0 = Stopwatch.GetTimestamp(); w.Probe(script); slow = Ms(Stopwatch.GetTimestamp() - t0); }
        Console.WriteLine($"  [bench] switch reads of AICombatSwitch / MoveForkRefresh while every look stalls 80 ms: read max {max * 1000:F1} us; a direct look {slow:F0} ms; measure file read {reads} time(s) after the first");
        Program.Check(max < 5 && slow >= 70 && reads == 1 && first.Exists,
            $"MF3. with every look stalling 80 ms, the per-second switch reads stay short (max {max:F2} ms, a direct look {slow:F0} ms); the measure file is read again only once, after it was written ({reads})");
        w.Stop();
    }

    // ---------------------------------------------------------------- B1 AIEdge.SavedPlan
    sealed class Mem { public string Text; public int ThreadId; }
    static void SavedPlan()
    {
        string bp = Src("AIEdge.BasePlan.cs");
        string code = Code(Body(bp, "private static BasePlanMap SavedPlan(AIAgent a, string w, float now)"));
        int done = code.IndexOf("if (!p.Ahead.Done) return p.Map;", StringComparison.Ordinal), take = code.IndexOf("ra.TryTake(AIRecords.Writer, 0, out _, out string why)", StringComparison.Ordinal);
        bool wired = done > 0 && take > done && Count(code, "TryTake(") == 1
            && code.Contains("var st = AIFileFlags.Get(path);") && code.Contains("long mt = st.WriteUtc.Ticks;")
            && code.Contains("p.Ahead = AIReadAhead<AIMemory.Data>.Start(AIRecords.Writer, w, path, ParseMemory); p.AheadMt = mt;")
            && code.Contains("p.Map = m; p.Clock.ReadOk(p.AheadMt);") && code.Contains("throw new IOException(why);")
            && !Regex.IsMatch(code, @"(?<!AIFileFlags\.)\bFile\.") && !code.Contains("Directory.") && !code.Contains("JsonUtility")
            && bp.Contains("private static AIMemory.Data ParseMemory(string text) => JsonUtility.FromJson<AIMemory.Data>(text);")
            && Code(Body(bp, "internal static List<BasePlanMap> BasePlans()")).Contains("AIPlayerSpikeMod.LogError($\"edge: base plan of {a.Id} not read (left out)\", e);");
        Program.Check(wired, "MF4. AIEdge.SavedPlan: the file's presence and time from the switch snapshot; a changed file read and parsed on the read ahead (after the writer's posts of it); taken by a later call once it ended (never waited for: Done first, TryTake 0 ms); no File / JsonUtility call on the main thread; a failed read is the old 'edge: base plan … not read (left out)' line and is tried again at the next look");

        // MF5 (fake slow disk): the look and the read both stall 80 ms; the main thread's calls of SavedPlan's order (Get,
        // Start, Done each call, TryTake 0) stay short, the plan arrives some calls later with the file's text, and a
        // post for the file meanwhile sends it back (read again)
        string d = NewDir("plan");
        string path = Path.Combine(d, "memory.json");
        var utf8 = new UTF8Encoding(false);
        File.WriteAllText(path, "{\"edgeSet\":1}", utf8);
        var fw = new AIFileWatch { PollMs = 5 };
        fw.Get(path);   // the first look (on the calling thread, once per path)
        fw.Probe = p => { Thread.Sleep(80); return AIFileWatch.Look(p); };
        AIReadAheadFiles.ReadText slowRead = (string q, out long b) => { Thread.Sleep(80); return AIReadAheadFiles.Disk(q, out b); };
        var writer = new AIRecordWriter(false);
        int main = Thread.CurrentThread.ManagedThreadId;
        Func<string, Mem> parse = t => new Mem { Text = t, ThreadId = Thread.CurrentThread.ManagedThreadId };
        double max = 0; int calls = 0; Mem got = null; AIReadAhead<Mem> ra = null;
        var sw = Stopwatch.StartNew();
        while (got == null && sw.ElapsedMilliseconds < 5000)
        {
            long t0 = Stopwatch.GetTimestamp();
            if (ra == null) { var st = fw.Get(path); if (st.Exists) ra = AIReadAhead<Mem>.Start(writer, "w", path, parse, 5000, null, slowRead); }
            else if (ra.Done && ra.TryTake(writer, 0, out double waited, out string why) && waited == 0) got = ra.Value;
            max = Math.Max(max, Ms(Stopwatch.GetTimestamp() - t0)); calls++;
            Thread.Sleep(5);
        }
        // a post for the file between the start and the take: not taken (the next look reads again)
        var rb = AIReadAhead<Mem>.Start(writer, "w", path, parse, 5000, null, slowRead);
        writer.Replace(path, "{\"edgeSet\":2}", utf8);
        rb.WaitDone(5000);
        bool back = !rb.TryTake(writer, 0, out _, out string whyB) && whyB == "written since the read ahead";
        Console.WriteLine($"  [bench] SavedPlan's main-thread calls while the look and the read stall 80 ms: max {max * 1000:F1} us over {calls} calls; the plan taken after {calls} calls");
        Program.Check(got != null && got.Text == "{\"edgeSet\":1}" && got.ThreadId != main && max < 5 && calls > 3 && back,
            $"MF5. with the look and the read stalling 80 ms, SavedPlan's main-thread calls stay short (max {max:F2} ms); the file's text arrives {calls} calls later, parsed off the main thread; a post for the file since the start is not taken ('{whyB}')");
        writer.Stop(2000); fw.Stop();
    }

    // ---------------------------------------------------------------- B2 AIPlanner.SaveAvoid, B3 AIExpedition.SaveValuable
    static void SmallSaves()
    {
        string pl = Src("AIPlanner.cs"), ex = Src("AIExpedition.cs");
        string sa = Code(Body(pl, "private static void SaveAvoid(AIAvoidList list)")), sv = Code(Body(ex, "private static void SaveValuable(State s)"));
        string la = Code(Body(pl, "private static AIAvoidList AvoidSync()")), lv = Code(Body(ex, "private static void LoadValuable(State s)"));
        bool saves = sa.Contains("AIRecords.Writer.Replace(path, AvoidStore.Write(list.Zones), AIRecordWriter.Utf8);")
            && sv.Contains("AIRecords.Writer.Replace(path, ValuableStore.Write(s.Valuable), AIRecordWriter.Utf8);")
            && !sa.Contains("System.IO.") && !sv.Contains("System.IO.")
            && sa.Contains("AIPlayerSpikeMod.Log(\"PLANNER: avoid-zone file not saved (\" + e.GetType().Name + \")\");")
            && sv.Contains("AIPlayerSpikeMod.Log(\"EXPEDITION: valuable-kind file not saved (\" + e.GetType().Name + \")\");");
        int wa = la.IndexOf("AIRecords.Writer.WaitPath(path, 5000);", StringComparison.Ordinal), ra = la.IndexOf("System.IO.File.Exists(path)", StringComparison.Ordinal);
        int wv = lv.IndexOf("AIRecords.Writer.WaitPath(path, 5000);", StringComparison.Ordinal), rv = lv.IndexOf("System.IO.File.Exists(path)", StringComparison.Ordinal);
        Program.Check(saves && wa > 0 && ra > wa && wv > 0 && rv > wv,
            "MF6. SaveAvoid / SaveValuable post the whole file to the record writer (no tmp write / Delete / Move on the main thread; an IO failure is the writer's RECWRITE line); their loads after a world change wait for a save of that file still queued first");

        // MF7 (fake slow disk): every write stalls 80 ms on the writer; the post stays short, the file's bytes are those of
        // the old File.WriteAllText(tmp) + Move (UTF-8, no byte order mark), a newer save overtakes one still waiting, and
        // no .tmp is left
        string d = NewDir("saves");
        string avoid = Path.Combine(d, "claude", "avoid-zones.json"), val = Path.Combine(d, "claude", "valuable-kinds.json"), old = Path.Combine(d, "old.json");
        var w = new AIRecordWriter(false) { BeforeWrite = (p, t) => Thread.Sleep(80) };
        string t1 = "{\"version\":1,\"zones\":[{\"x\":3,\"y\":-4,\"r\":5,\"why\":\"용암 근처\"}]}", t2 = "{\"version\":1,\"zones\":[]}", tv = "{\"version\":1,\"kinds\":{\"CopperOre\":true}}";
        double max = 0; var posts = new List<double>();
        w.Replace(Path.Combine(d, "first.json"), "{}", AIRecordWriter.Utf8);   // the writer takes this one and stalls: the saves below wait in the queue
        foreach (var (p, t) in new[] { (avoid, t1), (val, tv), (avoid, t2) })
        {
            long t0 = Stopwatch.GetTimestamp(); w.Replace(p, t, AIRecordWriter.Utf8); double ms = Ms(Stopwatch.GetTimestamp() - t0); posts.Add(ms); max = Math.Max(max, ms);
        }
        bool flushed = w.Flush(10000);
        File.WriteAllText(old + ".tmp", t2); File.Move(old + ".tmp", old);   // the old SaveAvoid's way
        bool same = File.Exists(avoid) && File.ReadAllBytes(avoid).SequenceEqual(File.ReadAllBytes(old)) && File.ReadAllText(val, Encoding.UTF8) == tv;
        bool noTmp = !File.Exists(avoid + ".tmp") && !File.Exists(val + ".tmp");
        Console.WriteLine($"  [bench] 3 saves while every write stalls 80 ms on the writer: post max {max * 1000:F1} us; written {w.Writes}, overtaken {w.Skipped}");
        Program.Check(flushed && max < 5 && same && noTmp && w.Skipped >= 1 && w.Failures == 0,
            $"MF7. with every write stalling 80 ms, the save's post stays short (max {max:F2} ms); the files hold the old way's bytes (UTF-8, no BOM, the folder made), the newer avoid list overtook the older one ({w.Skipped} skipped), no .tmp left");
        w.Stop(2000);
    }

    // ---------------------------------------------------------------- A5 AIBase.Bases (bases.json read / save)
    sealed class Loaded { public AIWorldBaseSet Set, Save; public List<string> Lines = new List<string>(); public int ThreadId; }
    static AIWorldBaseFiles DiskIo(string root, Loaded r, int stallMs, Func<string, bool> fail = null) => new AIWorldBaseFiles
    {
        Exists = f => { if (stallMs > 0) Thread.Sleep(stallMs); return File.Exists(f); },
        Read = f => { if (stallMs > 0) Thread.Sleep(stallMs); if (fail != null && fail(f)) throw new IOException("locked: " + Path.GetFileName(f)); return File.ReadAllText(f, Encoding.UTF8); },
        Move = (from, to) => { if (File.Exists(to)) File.Delete(to); File.Move(from, to); },
        Members = () =>
        {
            var l = new List<(string, string)>();
            foreach (var dir in Directory.GetDirectories(root))
            {
                string t = AIWorldBaseLoad.MemberMemory(dir, File.Exists, f => { if (stallMs > 0) Thread.Sleep(stallMs); if (fail != null && fail(f)) throw new IOException("locked: " + Path.GetFileName(f)); return File.ReadAllText(f, Encoding.UTF8); }, true, r.Lines.Add);
                if (t != null) l.Add((Path.GetFileName(dir), t));
            }
            return l;
        },
        Save = s => r.Save = s,
        Log = r.Lines.Add,
    };
    static void WorldBases()
    {
        string ab = Src("AIBase.cs"), mod = Src("AIPlayerSpikeMod.cs");
        // hitchport (2026-11-23): on the official branch Bases() is AIWorldBaseCache.Ensure (Core/AIWorldBaseCache.cs); the read
        // ahead is the cache's load (TakeBasesRead), the posts its save, a failed post SaveFailed
        string bases = Code(Body(ab, "private static AIWorldBaseSet Bases()")), take = Code(Body(ab, "private static AIWorldBaseSet TakeBasesRead(string w, bool strict)")), start = Code(Body(ab, "private static AIReadAhead<BasesRead> StartBasesRead(string w, bool strict)"));
        string change = Code(Body(ab, "internal static string ChangeWorldBase(")), cache = Src("Core/AIWorldBaseCache.cs");
        int retryNoWait = take.IndexOf("if (fails > 0 && !ra.Done) return AIWorldBaseCache.Pending;", StringComparison.Ordinal), takeAt = take.IndexOf("ra.TryTake(AIRecords.Writer, fails > 0 ? 0 : BasesTakeWaitMs, out double waited, out string why)", StringComparison.Ordinal);
        bool wired = !bases.Contains("System.IO") && !bases.Contains("File.") && !bases.Contains("BaseFiles(") && bases.Contains("var set = WorldBaseCache.Ensure(w);")
            && !take.Contains("System.IO") && !take.Contains("File.") && !take.Contains("BaseFiles(") && retryNoWait > 0 && takeAt > retryNoWait
            && take.Contains("int fails = WorldBaseCache.ReadFailures(w);")
            && take.Contains("if (got != null) foreach (var line in got.Lines) AIPlayerSpikeMod.Log(line);")
            && take.Contains("if (got?.Set != null && got.Save != null) _basesLastPost = SaveBases(w, got.Save);")
            && ab.Contains("private static readonly AIWorldBaseCache WorldBaseCache = new AIWorldBaseCache(\n        TakeBasesRead,\n        (world, set) => { _basesLastPost = SaveBases(world, set); return true; }")
            && ab.Contains("world => { _basesRetrySeq = _basesLastPost; _basesRetryWorld = world; });")
            && bases.Contains("if (_basesRetrySeq > 0 && AIRecords.Writer.IsDone(_basesRetrySeq))") && bases.Contains("AIPlayerSpikeMod.Log($\"BASE: world bases saved on a retry: {set.Text()}\");")
            && start.Contains("return AIReadAhead<BasesRead>.StartWork(AIRecords.Writer, w, path, () =>") && start.Contains("r.Set = AIWorldBaseLoad.Load(path, BaseFiles(root, strict, r));")
            && ab.Contains("private static long SaveBases(string w, AIWorldBaseSet s) => AIRecords.Writer.Replace(BasesPath(w), s.Write(), AIRecordWriter.Utf8, null, BasesNotSaved);")
            && Code(Body(ab, "private static void BasesNotSaved(string path)")).Contains("WorldBaseCache.SaveFailed(w, retry);")
            && Code(Body(ab, "private static void BasesNotSaved(string path)")).Contains("bool retry = _basesRetrySeq > 0 && _basesRetryWorld == w;")   // hitchport 검수 L4: only this world's retry is quiet
            && cache.Contains("if (ReferenceEquals(set, Pending)) return Fallback;") && cache.Contains("if (_retried != null) _retried(world);")
            && change.Contains("WorldBaseCache.SaveChange(w, set); _basesRetrySeq = 0;") && !change.Contains("System.IO")
            && Count(ab, "System.IO.File.WriteAllText(") == 0 && Count(ab, "System.IO.File.Replace(") == 0
            && mod.IndexOf("AIBase.ReadAhead();", StringComparison.Ordinal) > mod.IndexOf("AITravel.ReadAhead();", StringComparison.Ordinal) && mod.IndexOf("AITravel.ReadAhead();", StringComparison.Ordinal) > 0;
        Program.Check(wired, "MF8. AIBase.Bases: the read (AIWorldBaseLoad.Load with System.IO: bases.json, .tmp, the members' first fill) runs on the read ahead, started at the join after the travel one; the first use takes it (waits while it runs), its lines logged in their order and its save posted; a retry after a failure is taken only once it ended (no wait, no file on the main thread); bases.json saves go to the record writer, a failed one comes back as changed-but-not-saved and is posted again");

        // MF8b (hitchport): the cache's two additions on its own — a Pending load (a retry's read still running) is the core with
        // no failure counted and is asked again at the next query; posted saves: no "saved on a retry" line at the post
        // (retried(world) instead), a failed post is dirty again (its line once; quiet for a failed retry) and retried 5 s later
        {
            float now = 0; var log = new List<string>(); var loads = new List<bool>(); var posts = new List<string>(); var retried = new List<string>();
            AIWorldBaseSet give = null; bool pending = false;
            var cc = new AIWorldBaseCache((world, strict) => { loads.Add(strict); return pending ? AIWorldBaseCache.Pending : give; },
                (world, set) => { posts.Add(world); return true; }, () => now, log.Add, world => retried.Add(world));
            var fb = cc.Ensure("A");   // first read failed (null): one failure
            bool f1 = !cc.IsLoaded("A") && cc.ReadFailures("A") == 1 && cc.ReadWaiting("A") && cc.ReadFailures("B") == 0;
            now = 5; pending = true;
            bool p1 = ReferenceEquals(cc.Ensure("A"), fb) && ReferenceEquals(cc.Ensure("A"), fb) && loads.Count == 3 && cc.ReadFailures("A") == 1 && !cc.ReadWaiting("A");
            pending = false; give = new AIWorldBaseSet();
            var gotA = cc.Ensure("A");
            bool took = ReferenceEquals(gotA, give) && cc.IsLoaded("A") && loads.Count == 4 && cc.ReadFailures("A") == 0;
            cc.SaveChange("A", gotA);   // posted: not dirty
            now = 20; cc.Ensure("A");
            bool noRetry = posts.Count == 1 && log.Count == 0;
            cc.SaveFailed("B", false);   // another world's: nothing
            cc.SaveFailed("A", false);   // the post failed: dirty, its line once
            now = 24.9f; cc.Ensure("A"); bool waits = posts.Count == 1;
            now = 25; cc.Ensure("A");   // the retry: posted, no line here, retried(A)
            bool retryPosted = posts.Count == 2 && retried.SequenceEqual(new[] { "A" }) && log.Count == 1;
            cc.SaveFailed("A", true);   // the retry failed: quiet
            now = 30; cc.Ensure("A");
            bool again = posts.Count == 3 && retried.Count == 2 && log.SequenceEqual(new[] { "BASE: world bases changed in memory but not saved — saved again in 5 s" });
            Program.Check(f1 && p1 && took && noRetry && waits && retryPosted && again,
                $"MF8b. AIWorldBaseCache: a Pending load is the core without a failure counted and is asked again at the next query (f1 {f1}, p1 {p1}, took {took}); a posted save is not dirty, a failed post is dirty again with its line once and retried 5 s later as a post whose line is the caller's (retried), a failed retry quiet (noRetry {noRetry}, waits {waits}, retryPosted {retryPosted}, again {again})");
        }

        // MF9 StartWork: the writer's posts of the path first, the work on a pool thread, its throw = the old way's failure
        string d = NewDir("bases");
        string world = Path.Combine(d, "W"); Directory.CreateDirectory(Path.Combine(world, "claude"));
        string path = Path.Combine(world, "bases.json");
        int main = Thread.CurrentThread.ManagedThreadId;
        var w = new AIRecordWriter(false);
        var hold = new ManualResetEventSlim(false);
        w.BeforeWrite = (p, t) => hold.Wait(5000);
        var set0 = new AIWorldBaseSet();
        w.Replace(path, set0.Write(), AIRecordWriter.Utf8);   // held on the writer
        bool sawFile = false;
        var a1 = AIReadAhead<Loaded>.StartWork(w, "W", path, () => { sawFile = File.Exists(path); return new Loaded { ThreadId = Thread.CurrentThread.ManagedThreadId }; });
        Thread.Sleep(50); bool notYet = !a1.Done;
        hold.Set();
        bool t1 = a1.TryTake(w, 5000, out _, out _);
        var a2 = AIReadAhead<Loaded>.StartWork(w, "W", path, () => throw new IOException("locked"));
        bool t2 = a2.TryTake(w, 5000, out _, out string why2);
        Program.Check(notYet && t1 && sawFile && a1.Present && a1.Value.ThreadId != main && !t2 && why2 == "the read failed (IOException)" && a2.Error is IOException,
            $"MF9. StartWork: the work waits for the writer's post of bases.json, runs on a pool thread and is taken; a work that throws is the old way's failure ('{why2}', Error kept)");
        w.Stop(2000);

        // MF10 (fake slow disk): every look and read stalls 60 ms. The read ahead gives the lines and the save a synchronous
        // Load gives (same text, same order) — a first fill from two members, then bases.json once it is there; the main
        // thread's Start / Done / TryTake stay short. A locked member file (strict) is Load's failure (null, its line) with
        // nothing saved; the retry's read is taken only when it ended.
        File.WriteAllText(Path.Combine(world, "claude", "memory.json"), "{\"baseSet\":1,\"baseXY\":[-81,4],\"baseBy\":\"host\",\"baseSeen\":100}", new UTF8Encoding(false));
        Directory.CreateDirectory(Path.Combine(world, "gpt")); File.WriteAllText(Path.Combine(world, "gpt", "memory.json"), "{\"baseSet\":0}", new UTF8Encoding(false));
        if (File.Exists(path)) File.Delete(path);
        var sync = new Loaded(); sync.Set = AIWorldBaseLoad.Load(path, DiskIo(world, sync, 0));
        double max = 0; long t0 = Stopwatch.GetTimestamp();
        var a3 = AIReadAhead<Loaded>.StartWork(null, "W", path, () => { var r = new Loaded(); r.Set = AIWorldBaseLoad.Load(path, DiskIo(world, r, 60)); return r; });
        max = Math.Max(max, Ms(Stopwatch.GetTimestamp() - t0));
        int polls = 0;
        while (true) { long p0 = Stopwatch.GetTimestamp(); bool dn = a3.Done; max = Math.Max(max, Ms(Stopwatch.GetTimestamp() - p0)); if (dn) break; polls++; Thread.Sleep(5); }
        long k0 = Stopwatch.GetTimestamp(); bool t3 = a3.TryTake(null, 0, out double w3, out _); max = Math.Max(max, Ms(Stopwatch.GetTimestamp() - k0));
        var got = a3.Value;
        bool sameFill = t3 && w3 == 0 && got.Set != null && sync.Set != null && got.Set.Write() == sync.Set.Write() && got.Lines.SequenceEqual(sync.Lines)
            && got.Save != null && got.Save.Write() == sync.Save.Write() && !File.Exists(path);   // nothing written by the read: the save is the main thread's post
        File.WriteAllText(path, got.Save.Write(), new UTF8Encoding(false));
        var syncB = new Loaded(); syncB.Set = AIWorldBaseLoad.Load(path, DiskIo(world, syncB, 0));
        var a4 = AIReadAhead<Loaded>.StartWork(null, "W", path, () => { var r = new Loaded(); r.Set = AIWorldBaseLoad.Load(path, DiskIo(world, r, 60)); return r; });
        bool t4 = a4.TryTake(null, 5000, out double w4, out _);
        bool sameRead = t4 && a4.Value.Lines.SequenceEqual(syncB.Lines) && a4.Value.Lines.Count == 1 && a4.Value.Lines[0].StartsWith("BASE: world bases read from ", StringComparison.Ordinal) && a4.Value.Save == null;
        File.Delete(path);
        var a5 = AIReadAhead<Loaded>.StartWork(null, "W", path, () => { var r = new Loaded(); r.Set = AIWorldBaseLoad.Load(path, DiskIo(world, r, 60, f => f.Contains("claude"))); return r; });
        bool retryNotDone = !a5.Done;   // a retry returns the core while this holds (Bases: fails > 0 && !ra.Done)
        a5.WaitDone(5000);
        bool t5 = a5.TryTake(null, 0, out _, out _);
        bool failed = t5 && a5.Value.Set == null && a5.Value.Save == null && a5.Value.Lines.Count == 1 && a5.Value.Lines[0].Contains("not read (IOException: locked: memory.json); the core for now, nothing kept or saved, read again later") && !File.Exists(path);
        Console.WriteLine($"  [bench] the bases read while every look / read stalls 60 ms: main-thread Start / Done / TryTake max {max * 1000:F1} us over {polls} polls; the first use of a running read waited {w4:F0} ms");
        Program.Check(sameFill && sameRead && failed && retryNotDone && max < 5,
            $"MF10. with every look and read stalling 60 ms, the main thread's calls stay short (max {max:F2} ms); the read ahead gives a synchronous Load's lines and save in the same order (first fill, then bases.json) and writes nothing itself; a locked member file is Load's failure (its 'not read' line, nothing saved), its retry taken once it ended");
    }

    // ---------------------------------------------------------------- C13 AIExperience.FightsOf (the fight tally's first read)
    // the old loop (2bd0ed5f AIExperience.cs:340-356), as it was: kind -> (fights, downs), and the number counted
    static (Dictionary<string, (int, int)> tally, int n, Exception err) OldTally(string dir)
    {
        var t = new Dictionary<string, (int, int)>(); int n = 0; Exception err = null;
        try
        {
            if (Directory.Exists(dir))
                foreach (var file in Directory.GetFiles(dir, "events*.jsonl"))
                    using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var rd = new StreamReader(fs, Encoding.UTF8))
                    {
                        string line;
                        while ((line = rd.ReadLine()) != null)
                        {
                            if (line.IndexOf("\"kind\":\"fight\"", StringComparison.Ordinal) < 0) continue;
                            var ev = ExpJson.Parse(line) as Dictionary<string, object>;
                            var d = ExpJson.GetO(ev, "d");
                            var enemies = ExpJson.GetO(d, "enemies");
                            if (enemies == null) continue;
                            bool down = d.TryGetValue("downs", out var dv) && dv is double dd && dd > 0;
                            foreach (var k in enemies.Keys.Distinct()) { t.TryGetValue(k, out var c); t[k] = (c.Item1 + 1, c.Item2 + (down ? 1 : 0)); }
                            n++;
                        }
                    }
        }
        catch (Exception e) { err = e; }
        return (t, n, err);
    }
    static string TallyText(AIFightLog log, IEnumerable<string> kinds) => string.Join(",", kinds.OrderBy(k => k, StringComparer.Ordinal).Select(k => { var t = log.Tally(k); return $"{k}:{t.fights}/{t.downs}"; }));
    static string TallyText(Dictionary<string, (int, int)> t) => string.Join(",", t.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(k => $"{k}:{t[k].Item1}/{t[k].Item2}"));
    static string FightLine(int id, string enemies, int downs) => $"{{\"id\":{id},\"kind\":\"fight\",\"src\":\"game\",\"d\":{{\"secs\":4.2,\"enemies\":{{{enemies}}},\"downs\":{downs},\"boss\":\"\"}}}}";
    static void FightTally()
    {
        string ex = Src("AIExperience.cs");
        string of = Code(Body(ex, "private static AIFightLog FightsOf(ExpRecorder r, State s)")), ra = Code(Body(ex, "private static void FightsReadAhead(ExpRecorder r, State s)")), rec = Code(Body(ex, "private static ExpRecorder Rec(World server, Entity player)"));
        int take = of.IndexOf("ahead.TryTake(null, FightTakeWaitMs, out waited, out why)", StringComparison.Ordinal), wait = of.IndexOf("AIRecords.WaitUnder(r.Dir, \"fight tally\");", StringComparison.Ordinal);
        bool wired = take > 0 && wait > take && of.Contains("n = AIFightTally.Read(r.Dir, (kinds, down) => s.Fights.Count(kinds, down), out Exception err);")
            && of.Contains("foreach (var f in ahead.Value.Fights) { s.Fights.Count(f.kinds, f.down); n++; }")
            && Count(of, "AIPlayerSpikeMod.LogError(\"exp: fight tally read failed\"") == 2 && of.Contains("AIPlayerSpikeMod.Log($\"EXP: fight tally read from {n} saved fights\");")
            && !of.Contains("FileStream") && !of.Contains("Directory.") && !Regex.IsMatch(of, @"\bFile\.")
            && ra.Contains("s.fightsAhead = AIReadAhead<FightTallyRead>.StartWork(AIRecords.Writer, r.World, r.EventsPath, () => AIFightTally.ReadOff(dir));")
            && ra.Contains("if (s.fightsWorld == r.World && s.Fights.TallyLoaded) return;")
            && rec.IndexOf("FightsReadAhead(r, s);", StringComparison.Ordinal) > rec.IndexOf("EXP: loaded for world", StringComparison.Ordinal) && rec.IndexOf("EXP: loaded for world", StringComparison.Ordinal) > 0;
        string exCode = Code(ex);
        int fightAt = exCode.IndexOf("var log = FightsOf(r, s);", StringComparison.Ordinal), eventAt = exCode.IndexOf("r.Event(\"fight\",", StringComparison.Ordinal);
        Program.Check(wired && fightAt > 0 && eventAt > fightAt && Count(exCode, "r.Event(\"fight\"") == 1,
            "MF11. FightsOf: the tally's first read starts at the recorder's load (after its EXP: loaded line) on the read ahead; the first fight end / report takes it (waits while it runs), else the old way (WaitUnder, the same loop); the same lines; the only fight event is written after FightsOf (so posts since the start change no fight line)");

        // MF12 the Core loop = the old loop (counts, number, a cut line skipped as ExpJson.Parse gives null), a rename
        // of events.jsonl while it is open does not fail (the writer's rotation), a rotation during ReadOff reads again
        string d = NewDir("claude");
        var utf8 = new UTF8Encoding(false);
        File.WriteAllText(Path.Combine(d, "events-20261110000000-1.jsonl"), FightLine(1, "\"Slime\":2,\"Larva\":1", 0) + "\n{\"id\":2,\"kind\":\"goal_start\",\"d\":{}}\n" + FightLine(3, "\"Slime\":1", 1) + "\n", utf8);
        File.WriteAllText(Path.Combine(d, "events.jsonl"), FightLine(4, "\"Larva\":3", 2) + "\n" + FightLine(5, "", 0) + "\n{\"id\":6,\"kind\":\"fight\",\"d\":{\"secs\":1}}\n", utf8);
        var old = OldTally(d);
        var log = new AIFightLog(); int n = AIFightTally.Read(d, (k, dn) => log.Count(k, dn), out Exception e1);
        bool same = e1 == null && old.err == null && n == old.n && TallyText(log, old.tally.Keys) == TallyText(old.tally) && n == 4;
        string bad = NewDir("bad");
        File.WriteAllText(Path.Combine(bad, "events.jsonl"), FightLine(1, "\"Slime\":1", 0) + "\n{\"kind\":\"fight\", broken\n" + FightLine(3, "\"Slime\":1", 0) + "\n", utf8);
        var oldBad = OldTally(bad); var logBad = new AIFightLog(); int nBad = AIFightTally.Read(bad, (k, dn) => logBad.Count(k, dn), out Exception eBad);
        var offBad = AIFightTally.ReadOff(bad);
        bool badSame = eBad == null && oldBad.err == null && nBad == oldBad.n && nBad == 2 && offBad.Error == null && offBad.Fights.Count == 2;   // ExpJson.Parse gives null for a cut line: skipped by both
        // the writer's rotation while the file is open for the tally (ReadWrite | Delete sharing)
        string rot = NewDir("rot");
        File.WriteAllText(Path.Combine(rot, "events.jsonl"), FightLine(1, "\"Slime\":1", 0) + "\n" + FightLine(2, "\"Slime\":1", 0) + "\n", utf8);
        bool moved = false; int nRot = AIFightTally.Read(rot, (k, dn) => { if (!moved) { File.Move(Path.Combine(rot, "events.jsonl"), Path.Combine(rot, "events-20261116000000-9.jsonl")); moved = true; } }, out Exception eRot);
        int rounds = 0;
        var offRot = AIFightTally.ReadOff(rot, 3, () => { if (rounds++ == 0) File.Move(Path.Combine(rot, "events-20261116000000-9.jsonl"), Path.Combine(rot, "events-20261116000001-9.jsonl")); });
        Program.Check(same && badSame && moved && eRot == null && nRot == 2 && rounds == 2 && offRot.Fights.Count == 2 && offRot.Error == null,
            $"MF12. the Core loop gives the old loop's tally ({TallyText(log, old.tally.Keys)}, {n} fights); a cut line is skipped by both ({nBad}); the writer can rename events.jsonl while the tally has it open; a rotation during the read ahead reads again ({rounds} rounds)");

        // MF13 (fake slow disk): the read ahead's read stalls 80 ms per file over ~1.5 MB of events; the main thread's Start /
        // Done stay short; the writer's earlier append of a fight is waited for (counted); a post to events.jsonl after the
        // start does not send it back (TryTake without the writer); the counts are the old loop's
        string big = NewDir("big");
        var sb = new StringBuilder();
        for (int i = 0; i < 6000; i++) sb.Append(i % 50 == 0 ? FightLine(i, "\"Slime\":" + (1 + i % 3), i % 150 == 0 ? 1 : 0) : $"{{\"id\":{i},\"kind\":\"goal_start\",\"d\":{{\"text\":\"{new string('x', 200)}\"}}}}").Append('\n');
        File.WriteAllText(Path.Combine(big, "events-20261101000000-1.jsonl"), sb.ToString(), utf8);
        File.WriteAllText(Path.Combine(big, "events.jsonl"), sb.ToString(), utf8);
        long bytes = new DirectoryInfo(big).GetFiles().Sum(f => f.Length);
        var w = new AIRecordWriter(false);
        var hold = new ManualResetEventSlim(false);
        w.BeforeWrite = (p, t) => hold.Wait(5000);
        string ev = Path.Combine(big, "events.jsonl");
        w.Append(ev, FightLine(99999, "\"Boss\":1", 1) + "\n", AIRecordWriter.Utf8);   // this session's last post before the start: held on the writer
        int main = Thread.CurrentThread.ManagedThreadId; int workThread = 0;
        double max = 0; long t0 = Stopwatch.GetTimestamp();
        var a = AIReadAhead<FightTallyRead>.StartWork(w, "W", ev, () => { workThread = Thread.CurrentThread.ManagedThreadId; Thread.Sleep(160); return AIFightTally.ReadOff(big); });
        max = Math.Max(max, Ms(Stopwatch.GetTimestamp() - t0));
        Thread.Sleep(30); bool waitsWriter = !a.Done; hold.Set();
        w.Append(ev, "{\"id\":100000,\"kind\":\"goal_end\",\"d\":{}}\n", AIRecordWriter.Utf8);   // a post after the start (not a fight)
        while (true) { long p0 = Stopwatch.GetTimestamp(); bool dn = a.Done; max = Math.Max(max, Ms(Stopwatch.GetTimestamp() - p0)); if (dn) break; Thread.Sleep(2); }
        bool took = a.TryTake(null, 0, out _, out string why);
        w.Flush(5000);
        var oldBig = OldTally(big);
        var logBig = new AIFightLog(); if (took) foreach (var f in a.Value.Fights) logBig.Count(f.kinds, f.down);
        bool bigSame = took && a.Value.Fights.Count == oldBig.n && TallyText(logBig, oldBig.tally.Keys) == TallyText(oldBig.tally) && logBig.Tally("Boss").fights == 1;
        Console.WriteLine($"  [bench] fight tally read ahead over {bytes / 1024} KB with the read stalling: main-thread Start / Done max {max * 1000:F1} us; {(took ? a.Value.Fights.Count : -1)} fights (old loop {oldBig.n}), read {a.ReadMs:F0} ms on the pool thread");
        Program.Check(bigSame && waitsWriter && workThread != main && max < 5 && bytes > 1400000,
            $"MF13. over {bytes / 1024} KB of events with the read stalling, the main thread's calls stay short (max {max:F2} ms); the writer's earlier fight post is waited for and counted; a later post does not send the read back; the old loop's tally ({(took ? a.Value.Fights.Count : -1)} fights){(took ? "" : " — not taken: " + why)}");
        w.Stop(2000);
    }
}
