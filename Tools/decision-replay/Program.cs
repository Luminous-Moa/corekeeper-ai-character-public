// decision-replay (scene replay 설계 3판 6, S0t): the recorded scenes rebuilt with this code.
//   index   <scenes folder or files…> [--list]          files, scenes, events, marks, versions, installed code, branches,
//                                                         the journals (tile / mem / state revisions, defaults, calculation records),
//                                                         bytes by line kind, memcheck events (S0w)
//   verify  <…> [--max-fail N]                           the code of the recording rebuilds every scene's body byte for byte
//                                                         (exit code = failed scenes; a scene recorded with other code says so)
//   rebuild <…> --variant a,b [--set key=value]… [--show N] [--out file.jsonl]
//                                                         rebuild with a render variant / overridden window values; reports
//                                                         changed bodies, choices that appeared / disappeared, the first N diffs
//   selftest                                             writes game-like scenes into a temp folder and runs the commands on them
// S0w: a file is read in order with its journals (AIScenePlay); every scene replays with the values of its own
// revisions; the object names come from scenes/ref/data-<dataHash>.json when it is there.
// S0 code review: verify and rebuild check every scene's revisions against the play's journals (journal-gap: lines were
// lost; wjournal: the journal built from the file is not the one the game had, W.hash) and the calculation records it
// used; verify fails such a scene; rebuild leaves out (excluded, with the reason) a scene a variant cannot be applied to
// exactly — a sent choice of a moved function under other words (uncovered), a key the record has no value for
// (missing), a journal mark — instead of counting it unchanged.
// Not yet (S0t later steps): pick, send (Celeris), packet, score, export (11-09 JS tools until then).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length == 0) { Usage(); return 2; }
        try
        {
            var rest = args.Skip(1).ToList();
            switch (args[0])
            {
                case "index": return Index(rest, Console.Out);
                case "verify": return Verify(rest, Console.Out);
                case "rebuild": return Rebuild(rest, Console.Out);
                case "selftest": return SelfTest();
                default: Usage(); return 2;
            }
        }
        catch (ArgumentException e) { Console.Error.WriteLine("decision-replay: " + e.Message); return 2; }
    }

    static void Usage()
    {
        Console.WriteLine("decision-replay index|verify|rebuild|selftest <scenes folder or *.jsonl(.gz) files> [options]");
        Console.WriteLine("  rebuild --variant " + string.Join(",", AIRenderOptions.Variants) + " [--set key=value] [--show N] [--out file.jsonl]");
    }

    // ---- reading

    sealed class Loaded
    {
        public string File;
        public AIScenePlay Play;
        public List<AIScene> Scenes => Play.Scenes;
        public List<Dictionary<string, object>> Events => Play.Events;
        public int Broken;
        public bool TailBroken;
    }

    static List<string> Files(IEnumerable<string> paths)
    {
        var l = new List<string>();
        foreach (var p in paths)
        {
            if (p.StartsWith("--", StringComparison.Ordinal)) continue;
            if (Directory.Exists(p))
                l.AddRange(Directory.GetFiles(p, "*.jsonl*", SearchOption.AllDirectories).Where(f => f.EndsWith(".jsonl", StringComparison.Ordinal) || f.EndsWith(".jsonl.gz", StringComparison.Ordinal)));
            else if (File.Exists(p)) l.Add(p);
            else throw new ArgumentException("no such file or folder: " + p);
        }
        l.Sort(StringComparer.Ordinal);
        return l;
    }

    static List<string> OptionValues(List<string> args, string name)
    {
        var v = new List<string>();
        for (int i = 0; i < args.Count - 1; i++) if (args[i] == name) v.Add(args[i + 1]);
        return v;
    }
    static List<string> Positional(List<string> args)
    {
        var p = new List<string>();
        for (int i = 0; i < args.Count; i++)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal)) { if (args[i] != "--list") i++; continue; }
            p.Add(args[i]);
        }
        return p;
    }

    static IEnumerable<Loaded> Load(List<string> args)
    {
        foreach (var f in Files(Positional(args)))
        {
            var ld = new Loaded { File = f };
            List<string> lines;
            using (var s = File.OpenRead(f))
            {
                if (f.EndsWith(".gz", StringComparison.Ordinal)) lines = AISceneFile.ReadLines(s, out ld.TailBroken);
                else using (var r = new StreamReader(s, Encoding.UTF8)) lines = r.ReadToEnd().Split('\n').Where(x => x.Length > 0).ToList();
            }
            ld.Play = AIScenePlay.Read(lines);
            ld.Broken = ld.Play.Errors.Count;
            LoadData(f, ld.Play);
            yield return ld;
        }
    }

    // the object names of the recording's data table (scenes/ref/data-<dataHash>.json next to the world folders), once per hash
    static readonly HashSet<string> _dataLoaded = new HashSet<string>(StringComparer.Ordinal);
    static void LoadData(string file, AIScenePlay play)
    {
        string hash = play.Scenes.Select(s => s.DataHash).FirstOrDefault(h => !string.IsNullOrEmpty(h));
        if (hash == null || _dataLoaded.Contains(hash)) return;
        for (var d = Path.GetDirectoryName(Path.GetFullPath(file)); d != null; d = Path.GetDirectoryName(d))
        {
            string p = Path.Combine(d, "ref", "data-" + hash + ".json");
            if (!File.Exists(p)) continue;
            AIDataTable.FromJson(File.ReadAllText(p)).LoadIds();
            _dataLoaded.Add(hash);
            return;
        }
    }

    // ---- index

    static int Index(List<string> args, TextWriter o)
    {
        bool list = args.Contains("--list");
        int files = 0, scenes = 0, events = 0, broken = 0;
        var marks = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var codes = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var versions = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var evKinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var fns = new SortedDictionary<string, int>(StringComparer.Ordinal);
        void Add(SortedDictionary<string, int> d, string k) { d.TryGetValue(k, out int n); d[k] = n + 1; }
        foreach (var ld in Load(args))
        {
            files++; scenes += ld.Scenes.Count; events += ld.Events.Count; broken += ld.Broken;
            var pl = ld.Play;
            int wide = ld.Scenes.Count(s => s.W != null && s.W.StateRev >= 0), tiled = ld.Scenes.Count(s => s.W != null && s.W.TileRev >= 0);
            o.WriteLine($"{ld.File}: scenes {ld.Scenes.Count} (wide W {wide}, with tiles {tiled}), events {ld.Events.Count}{(ld.Broken > 0 ? $", unreadable lines {ld.Broken}" : "")}{(ld.TailBroken ? ", tail cut (game killed?)" : "")}");
            o.WriteLine($"  journals: revision lines {pl.JournalLines}, defaults {pl.SdefLines}, calculation records {pl.CalcLines}; tiles {pl.Journals.Tiles.Count}, memory {string.Join(" ", pl.Journals.Mem.Select(kv => kv.Key + "=" + kv.Value.Count))}, state {string.Join(" ", pl.Journals.State.Select(kv => kv.Key + "=" + kv.Value.Count))}; memcheck events {pl.MemChecks.Count}");
            o.WriteLine($"  characters by line kind: scenes {pl.SceneChars}, journals {pl.JournalChars}, calc {pl.CalcChars}, events {pl.EventChars}");
            if (list) foreach (var e in pl.Errors.Take(5)) o.WriteLine("  unreadable: " + e);
            foreach (var s in ld.Scenes)
            {
                foreach (var m in s.Marks()) Add(marks, m.StartsWith("prose(", StringComparison.Ordinal) ? "prose" : m.StartsWith("gen(", StringComparison.Ordinal) ? "gen" : m);
                Add(codes, s.Code == "" ? "(none)" : s.Code);
                Add(versions, $"scene {s.ReadSceneVersion} W {s.ReadWVersion} C {s.ReadCVersion} gen {s.ReadGenVersion} frame {s.Frame}");
                foreach (var c in s.Gen) Add(fns, c.Fn);
                if (list) o.WriteLine($"  {s.Id} {(s.Prefetch ? "prefetch " : "")}choices {s.Sent.Count} gen {s.Gen.Count} marks [{string.Join(" ", s.Marks())}]");
            }
            foreach (var e in ld.Events) Add(evKinds, AISceneJson.GetS(e, "ev"));
            o.WriteLine("  " + Compare(ld));
        }
        o.WriteLine($"files {files}, scenes {scenes}, events {events}{(broken > 0 ? $", unreadable lines {broken}" : "")}");
        o.WriteLine("installed code: " + string.Join(", ", codes.Select(kv => kv.Key + " " + kv.Value)));
        o.WriteLine("versions: " + string.Join("; ", versions.Select(kv => kv.Key + " ×" + kv.Value)));
        o.WriteLine("marks: " + string.Join(" ", marks.Select(kv => kv.Key + "=" + kv.Value)));
        o.WriteLine("moved function calls: " + string.Join(" ", fns.Select(kv => kv.Key + "=" + kv.Value)));
        o.WriteLine("events: " + string.Join(" ", evKinds.Select(kv => kv.Key + "=" + kv.Value)));
        return 0;
    }

    /// <summary>
    /// re-check S-f: the numbers the field run's pin.off comparison (S0-실기.md 4) reads, per 100 decisions of one play
    /// file: continue answers dropped as stale (apply Discard / StaleContinue of kind continue), restarts, the sent
    /// choices outside the moved functions (sent − covered, mean per scene), the continue share of the sent choices;
    /// pinOff = the play was recorded with the value pinning off.
    /// </summary>
    static string Compare(Loaded ld)
    {
        int n = ld.Scenes.Count;
        if (n == 0) return "compare: no scenes";
        int stale = 0, restarts = 0, sent = 0, cont = 0, outside = 0, pinOff = 0;
        foreach (var e in ld.Events)
        {
            string ev = AISceneJson.GetS(e, "ev");
            if (ev == "restart") restarts++;
            else if (ev == "apply")
            {
                string oc = AISceneJson.GetS(e, "outcome");
                if ((oc == "Discard" || oc == "StaleContinue") && AISceneJson.GetS(e, "kind") == "continue") stale++;
            }
        }
        foreach (var s in ld.Scenes)
        {
            sent += s.Sent.Count;
            cont += s.Sent.Count(c => c.Kind == "continue");
            if (s.W != null && s.W.PinOff) pinOff++;
            var r = ld.Play.Rebuild(s);
            outside += Math.Max(0, s.Sent.Count - r.Covered);
        }
        string P(double x) => x.ToString("0.0", CultureInfo.InvariantCulture);
        return $"compare (per 100 decisions, {n} scenes, pinOff {pinOff}): stale continue {P(100.0 * stale / n)}, restarts {P(100.0 * restarts / n)}, "
            + $"choices outside the moved functions {P((double)outside / n)} per scene, continue share {P(sent > 0 ? 100.0 * cont / sent : 0)}% of sent";
    }

    // ---- verify

    static int Verify(List<string> args, TextWriter o)
    {
        int max = OptionValues(args, "--max-fail").Select(int.Parse).DefaultIfEmpty(5).First();
        int n = 0, ok = 0, fail = 0, calls = 0, callsSame = 0, covered = 0, leak = 0, uncovered = 0, journalBad = 0;
        var branches = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
        var marks = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var cut = new List<string>();   // S0 final review S4: files whose end was cut (the game killed while writing)
        foreach (var ld in Load(args))
        {
            if (ld.TailBroken || ld.Broken > 0) cut.Add(Path.GetFileName(ld.File) + (ld.TailBroken ? " (tail cut)" : "") + (ld.Broken > 0 ? $" (unreadable lines {ld.Broken})" : ""));
            foreach (var s in ld.Scenes)
            {
                n++;
                var r = ld.Play.Rebuild(s);
                calls += r.Calls; callsSame += r.CallsSame; covered += r.Covered; leak += r.Missing.Count; uncovered += r.Uncovered.Count;
                foreach (var kv in r.Branches) { if (!branches.TryGetValue(kv.Key, out var c)) branches[kv.Key] = c = new int[2]; c[0] += kv.Value[0]; c[1] += kv.Value[1]; }
                foreach (var m in r.Marks) { string k = m.StartsWith("calc-missing(", StringComparison.Ordinal) ? "calc-missing" : m; marks.TryGetValue(k, out int x); marks[k] = x + 1; }
                // the scene's journals must be the game's (lost lines, a different journal): that is a failed recording
                string jbad = r.Marks.FirstOrDefault(m => m.StartsWith("journal-gap", StringComparison.Ordinal) || m.StartsWith("wjournal", StringComparison.Ordinal));
                if (jbad != null) journalBad++;
                if (r.Ok && jbad == null) { ok++; continue; }
                fail++;
                if (fail <= max)
                    o.WriteLine($"FAIL {s.Id} ({Path.GetFileName(ld.File)}, code {(s.Code == "" ? "?" : s.Code)}): {(r.Ok ? jbad : r.Why)}{(r.Missing.Count > 0 ? " missing=" + string.Join(",", r.Missing) : "")} {AIScene.DiffText(r.Body, s.Body, 60)}");
            }
        }
        o.WriteLine($"verify: scenes {n}, rebuilt byte for byte {ok}, failed {fail}; moved calls {calls} (same {callsSame}), sent choices covered {covered}, uncovered {uncovered}, missing keys {leak}, journal marks {journalBad}");
        if (cut.Count > 0) o.WriteLine("  files cut short (scenes after the cut are not in the count): " + string.Join(", ", cut));
        if (marks.Count > 0) o.WriteLine("  replay marks: " + string.Join(" ", marks.Select(kv => kv.Key + "=" + kv.Value)));
        foreach (var kv in branches) o.WriteLine($"  {kv.Key}: {kv.Value[0]} compared, {kv.Value[1]} different");
        return fail;
    }

    // ---- rebuild

    static int Rebuild(List<string> args, TextWriter o)
    {
        var unknown = new List<string>();
        var opt = AIRenderOptions.Parse(string.Join(",", OptionValues(args, "--variant")), unknown);
        if (unknown.Count > 0) throw new ArgumentException("unknown variant(s): " + string.Join(", ", unknown) + " (known: " + string.Join(", ", AIRenderOptions.Variants) + ")");
        var set = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in OptionValues(args, "--set"))
        {
            int eq = kv.IndexOf('=');
            if (eq <= 0) throw new ArgumentException("--set key=value: " + kv);
            set[kv.Substring(0, eq)] = kv.Substring(eq + 1);
        }
        int show = OptionValues(args, "--show").Select(int.Parse).DefaultIfEmpty(3).First();
        string outPath = OptionValues(args, "--out").FirstOrDefault();
        var outLines = new StringBuilder();
        int n = 0, changed = 0, shown = 0, appeared = 0, disappeared = 0, unknownFn = 0, withCovered = 0, shownEx = 0;
        var excluded = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var ld in Load(args))
            foreach (var s in ld.Scenes)
            {
                n++;
                var r = ld.Play.Rebuild(s, opt, set.Count > 0 ? set : null);
                if (r.UnknownFns.Count > 0) unknownFn++;
                string ex = r.Exclude;
                if (ex != "")
                {
                    // F2: not a result of the variant — the scene cannot take it exactly; it is left out, never "unchanged"
                    excluded.TryGetValue(ex, out int k); excluded[ex] = k + 1;
                    if (shownEx++ < show) o.WriteLine($"{s.Id}: excluded ({ex}){(r.Uncovered.Count > 0 ? " uncovered=[" + string.Join("; ", r.Uncovered) + "]" : "")}{(r.Missing.Count > 0 ? " missing=" + string.Join(",", r.Missing) : "")} marks=[{string.Join(" ", r.Marks)}]");
                    if (outPath != null) { outLines.Append("{\"id\":"); AISceneJson.Str(outLines, s.Id); outLines.Append(",\"excluded\":"); AISceneJson.Str(outLines, ex); outLines.Append("}\n"); }
                    continue;
                }
                if (r.Covered > 0) withCovered++;
                appeared += r.Appeared.Count; disappeared += r.Disappeared.Count;
                bool diff = r.Body != s.Body;
                if (diff) changed++;
                if (diff && shown < show) { shown++; o.WriteLine($"{s.Id}: {AIScene.DiffText(s.Body, r.Body, 70)}{(r.Appeared.Count > 0 ? " appeared=[" + string.Join("; ", r.Appeared) + "]" : "")}{(r.Disappeared.Count > 0 ? " disappeared=[" + string.Join("; ", r.Disappeared) + "]" : "")}"); }
                if (outPath != null)
                {
                    outLines.Append("{\"id\":"); AISceneJson.Str(outLines, s.Id);
                    outLines.Append(",\"changed\":").Append(diff ? "true" : "false");
                    outLines.Append(",\"sha256\":"); AISceneJson.Str(outLines, AIScene.Sha256(r.Body));
                    outLines.Append(",\"body\":"); AISceneJson.Str(outLines, r.Body);
                    outLines.Append("}\n");
                }
            }
        if (outPath != null) File.WriteAllText(outPath, outLines.ToString(), new UTF8Encoding(false));
        int exN = excluded.Values.Sum();
        o.WriteLine($"rebuild [{string.Join(",", OptionValues(args, "--variant"))}{(set.Count > 0 ? " set " + string.Join(" ", set.Select(kv => kv.Key + "=" + kv.Value)) : "")}]: scenes {n}, used {n - exN} (with a covered moved choice {withCovered}), bodies changed {changed}, choices appeared {appeared} (unplaced), disappeared {disappeared}, excluded {exN}{(exN > 0 ? " [" + string.Join(" ", excluded.Select(kv => kv.Key + "=" + kv.Value)) + "]" : "")}{(unknownFn > 0 ? $", scenes with functions this code does not know {unknownFn}" : "")}{(outPath != null ? ", written " + outPath : "")}");
        return 0;
    }

    // ---- selftest: scenes as the game writes them (the common controls' recorded calls made by the old functions' words)

    static int SelfTest()
    {
        string dir = Path.Combine(Path.GetTempPath(), "decision-replay-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(dir);
        int fails = 0;
        void Check(bool ok, string what) { Console.WriteLine($"  [{(ok ? "OK" : "FAIL")}] {what}"); if (!ok) fails++; }
        try
        {
            string file = Path.Combine(dir, "scenes-20261109-200000-test.jsonl.gz");
            using (var fs = File.Create(file))
            using (var w = new AISceneFile.Writer(fs, 32))
            {
                // S0w: the play file as the game writes it — defaults, then per decision the tile / memory / state revisions before the scene
                var sd = new AIJournal.Line { Kind = "sdef" }; sd.Changes.Add(new KeyValuePair<string, string>("s:AIBrain.State._onlyWait", "0")); w.Line(sd.ToJson());
                WritePlay(w, 40, -1, -1);
            }
            // S0 code review F3 / F9: a play file that lost a memory line (scene 2 on) and one whose state hash is not the file's (scene 0)
            string badDir = Path.Combine(dir, "bad");
            Directory.CreateDirectory(badDir);
            using (var fs = File.Create(Path.Combine(badDir, "scenes-20261109-210000-test.jsonl.gz")))
            using (var w = new AISceneFile.Writer(fs, 32))
                WritePlay(w, 5, 2, 0);
            var sw = new StringWriter();
            Index(new List<string> { file }, sw);
            string idx = sw.ToString();
            Check(idx.Contains("files 1, scenes 40, events 40") && idx.Contains("common.continue=") && idx.Contains("installed code: abc123@scene-s0 40"), "SELFTEST index: files, scenes, events, moved calls, installed code");
            Check(idx.Contains("(wide W 40, with tiles 40)") && idx.Contains("revision lines 120, defaults 1") && idx.Contains("tiles 40, memory ai2=40, state ai2=1"),
                "SELFTEST index: the journals (tile / memory / state revisions, defaults) and the scenes with the wide W");
            Check(idx.Contains("compare (per 100 decisions, 40 scenes, pinOff 0): stale continue ") && idx.Contains("% of sent"),
                "SELFTEST index (re-check S-f): the pin.off comparison numbers per play file: " + idx.Split('\n').FirstOrDefault(l => l.Contains("compare ("))?.Trim());
            var play = Load(new List<string> { file }).First().Play;
            var w5 = new AIReplayWorld(play.Scenes[5].W, play.Journals, "ai2");
            Check(w5.Get("s:AIBrain.State._needReason") == "\"n5\"" && w5.Get("mem:AIMemory.State._seen|[9,0]") == "" && w5.Get("mem:AIMemory.State._seen|[5,0]") == "1" && w5.Get("tile:5,0") == "1.2" && w5.Get("s:AIBrain.State._onlyWait") == "0",
                "SELFTEST replay: a scene answers its own revisions of the play's journals (state, memory, tiles, defaults)");
            sw = new StringWriter();
            int vf = Verify(new List<string> { file }, sw);
            Check(vf == 0 && sw.ToString().Contains("rebuilt byte for byte 40, failed 0") && sw.ToString().Contains("journal marks 0") && !sw.ToString().Contains("cut short"),
                "SELFTEST verify: every scene's body is rebuilt byte for byte by this code, and its journals' hashes are the game's");
            // S0 final review S4: a play file cut in the middle (the game killed while writing) is said by verify too
            string cutDir = Path.Combine(dir, "cut");
            Directory.CreateDirectory(cutDir);
            var whole = File.ReadAllBytes(file);
            File.WriteAllBytes(Path.Combine(cutDir, Path.GetFileName(file)), whole.Take(whole.Length * 2 / 3).ToArray());
            sw = new StringWriter();
            Verify(new List<string> { cutDir }, sw);
            Check(sw.ToString().Contains("files cut short") && sw.ToString().Contains("(tail cut)"),
                "SELFTEST verify (S4): a play file cut short is named: " + sw.ToString().Split('\n').FirstOrDefault(l => l.Contains("cut short"))?.Trim());
            sw = new StringWriter();
            int vb = Verify(new List<string> { badDir }, sw);
            string vbt = sw.ToString();
            Check(vb == 4 && vbt.Contains("journal-gap(mem)=3") && vbt.Contains("wjournal(state)=1"),
                "SELFTEST verify (F3, F9): a lost journal line and a journal that is not the game's fail their scenes: " + vbt.Split('\n').FirstOrDefault(l => l.Contains("replay marks"))?.Trim());
            sw = new StringWriter();
            string outFile = Path.Combine(dir, "rebuilt.jsonl");
            Rebuild(new List<string> { file, "--variant", "no-continue-cost", "--out", outFile }, sw);
            string rb = sw.ToString();
            int running = Enumerable.Range(0, 40).Count(i => i % 4 != 3);
            Check(rb.Contains($"bodies changed {running - 1}") && rb.Contains("excluded 1 [uncovered=1]") && rb.Contains($"with a covered moved choice 39") && File.ReadAllLines(outFile).Length == 40,
                $"SELFTEST rebuild: the variant changes the {running - 1} scenes whose continue it covers; the one sent under the close-fight words is left out (uncovered), not counted unchanged");
            sw = new StringWriter();
            Rebuild(new List<string> { file, "--set", "skill.on=0" }, sw);
            Check(sw.ToString().Contains($"disappeared {(running - 1) * 2}"), "SELFTEST rebuild: a window value overridden (nothing running) drops continue and the running stop");
            string refused = "";
            try { Rebuild(new List<string> { file, "--variant", "nope" }, new StringWriter()); }
            catch (ArgumentException e) { refused = e.Message; }
            Check(refused.Contains("unknown variant(s): nope"), "SELFTEST rebuild: an unknown variant is refused");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
        Console.WriteLine(fails == 0 ? "SELFTEST OK" : $"SELFTEST FAILED {fails}");
        return fails;
    }

    /// <summary>
    /// n decisions as the game writes them: the tile / memory / state revisions, then the scene with the game's journal
    /// hashes (W.hash), then its answer. loseMem: that decision's memory line is not written (a full queue, F3);
    /// badHash: that scene's state hash is not the journal's (F9). Scene 6 sends its continue under the close-fight words (F2).
    /// </summary>
    static void WritePlay(AISceneFile.Writer w, int n, int loseMem, int badHash)
    {
        var gt = new AIJournal(); var gm = new AIJournal(); var gs = new AIJournal();   // the game's own journals
        for (int i = 0; i < n; i++)
        {
            var t = new AIJournal.Line { Kind = "tile", Rev = i + 1, Reset = i == 0 }; t.Changes.Add(new KeyValuePair<string, string>(i + ",0", "1.2"));
            var m = new AIJournal.Line { Kind = "mem", Agent = "ai2", Rev = i + 1, Reset = i == 0 }; m.Changes.Add(new KeyValuePair<string, string>("AIMemory.State._seen|[" + i + ",0]", "1"));
            var st = new AIJournal.Line { Kind = "state", Agent = "ai2", Rev = i + 1, Reset = i == 0 }; st.Changes.Add(new KeyValuePair<string, string>("s:AIBrain.State._needReason", "\"n" + i + "\""));
            t.ApplyTo(gt); m.ApplyTo(gm); st.ApplyTo(gs);
            w.Line(t.ToJson());
            if (i != loseMem) w.Line(m.ToJson());
            w.Line(st.ToJson());
            var s = GameScene(i);
            if (i == 6)
            {
                // AICandidateAssembler's close fight: the goal side's continue under other words
                s.LegacyDescs[0] = "싸움을 끊고 목표 계속하기 — " + s.LegacyDescs[0];
                s.Body = AIRequestText.Body(s.Model, s.Name, s.LegacyInput, s.LegacyValues, s.LegacyDescs); s.Seal();
            }
            s.W.MemRev = s.W.StateRev = s.W.TileRev = s.W.TileRevEnd = i + 1; s.W.X0 = i - 2; s.W.X1 = i + 2; s.W.Y0 = -2; s.W.Y1 = 2;
            s.W.Hashes["mem"] = AIJournal.HashText(gm.ContentHash);
            s.W.Hashes["state"] = i == badHash ? "00000000000000ff" : AIJournal.HashText(gs.ContentHash);
            s.W.Hashes["tile"] = s.W.Hashes["tileEnd"] = AIJournal.HashText(gt.ContentHash);
            w.Line(s.ToJson());
            w.Line(AIScene.EventJson("answer", s.Id, AIScene.F("ok", true), AIScene.F("choice", "c1")));
        }
    }

    static AIScene GameScene(int i)
    {
        var w = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AIWorldKeys.Common.Prefetch] = "0", [AIWorldKeys.Common.TimeObs] = AIW.Text(100f + i), [AIWorldKeys.Common.SkillOn] = AIW.Text(i % 4 != 3),
            [AIWorldKeys.Common.SkillRun] = AIW.Text(10 + i), [AIWorldKeys.Common.SkillKey] = "mine:" + i + ",2", [AIWorldKeys.Common.SkillName] = "캐기",
            [AIWorldKeys.Common.SkillTag] = i % 2 == 0 ? "explore:북" : "", [AIWorldKeys.Common.SkillStart] = AIW.Text(100f + i - 0.3f * i),
            [AIWorldKeys.Common.SkillProgress] = i % 3 == 0 ? "2/5" : "", [AIWorldKeys.Common.SkillTravelWaitExit] = "0", [AIWorldKeys.Common.SkillTravelHalted] = "0",
            [AIWorldKeys.Common.SkillStep] = "0", [AIWorldKeys.Common.SkillStill] = "0", [AIWorldKeys.Common.MotionAtBoundary] = AIW.Text(i % 2 == 1),
            [AIWorldKeys.Common.MotionMid] = "휘두르기", [AIWorldKeys.Common.DoorStepNote] = "", [AIWorldKeys.Common.RunKey] = "x", [AIWorldKeys.Common.RunProgress] = "1",
            [AIWorldKeys.Common.GoalReal] = AIW.Text(i % 5 != 0), [AIWorldKeys.Common.ReplanPending] = "0", [AIWorldKeys.Common.BuildFails] = "0",
            [AIWorldKeys.Common.BuildFailWhy] = "", [AIWorldKeys.Common.WaitSeconds] = AIW.Text(2f),
        };
        var rec = new AIWorldRecord();
        foreach (var kv in w) rec.Obs[kv.Key] = kv.Value;
        var world = new AIReplayWorld(rec);
        var s = new AIScene { Id = "ai2-" + i + "-t", Build = "b", Code = "abc123@scene-s0", World = "w", Agent = "ai2", Name = "ai2", Req = i, Model = "celeris-1", Provider = "celeris", LegacyInput = "목표: 구리 " + i, W = rec };
        AIGenCall Call(string fn, Dictionary<string, string> args)
        {
            var c = new AIGenCall { Fn = fn };
            foreach (var kv in args) c.Args[kv.Key] = kv.Value;
            c.Out.AddRange(AIGen.Outputs(fn, world, args, AIRenderOptions.Default, out _));
            s.Gen.Add(c);
            return c;
        }
        var cont = Call(AIGen.CommonContinue, new Dictionary<string, string>());
        var ctl = Call(AIGen.CommonControls, new Dictionary<string, string> { ["listHasStop"] = "0" });
        var sent = new List<(string kind, string key, string desc)>();
        foreach (var x in cont.Out) sent.Add((x.Kind, x.Key, x.Desc + (i % 2 == 0 ? " 남은 시간: 약 " + i + "초." : "")));
        sent.Add(("mine", "mine:9,9", "캐기 — 돌 벽(9,9)"));
        foreach (var x in ctl.Out) sent.Add((x.Kind, x.Key, x.Desc));
        for (int k = 0; k < sent.Count; k++)
        {
            s.Sent.Add(new AIScene.SentChoice { Value = AIRequestText.Value(k), Kind = sent[k].kind, Key = sent[k].key });
            s.LegacyValues.Add(AIRequestText.Value(k)); s.LegacyDescs.Add(sent[k].desc);
        }
        s.Body = AIRequestText.Body(s.Model, s.Name, s.LegacyInput, s.LegacyValues, s.LegacyDescs);
        s.Seal();
        return s;
    }
}
