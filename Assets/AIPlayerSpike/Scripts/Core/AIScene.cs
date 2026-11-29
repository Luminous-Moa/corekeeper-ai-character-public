// One scene = one sent decision request (scene replay 설계 3판 2.1): the header, the facts it was made from, the
// sentences other code made (prose), the parts not yet rendered by Core (legacy) and the sent body. S0 records the
// whole input and every choice text as legacy (no area is moved yet), so a scene is rebuilt by putting the legacy parts
// through the Core request frame (AIRequestText) and must give the sent body byte for byte (Verify). S0b adds the W
// layer of the read window (AIWorldRecord: the pinned values the moved functions read), the moved functions' calls
// (C.gen: what the game function made, for the shadow and the rebuild, AISceneRebuild), the pre-assembly list hash
// (C.pre) and the installed code's commit (hdr.code). Scene version 2; a version-1 scene reads with W absent (noW).
// Events after the scene (answer, apply, skill end, ...) are separate lines {"ev":..,"id":..} with the scene id (5절).
// Text: one JSON object per line (AISceneJson), keys in a fixed order, numbers as canonical text.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

public sealed class AIScene
{
    // part versions (2.9); 0 = not recorded / legacy text
    public const int SceneVersion = 4, WVersion = AIWorldRecord.Version, CVersion = 2, InputVersion = 0, ChoiceVersion = 0, GenVersion = AIGen.Version;

    // ---- header
    public string Id = "";          // "<agent>-<request number>-<session start>" (unique within the file and across files)
    public string Build = "";       // the mod assembly's module id (changes with every compile of the mod)
    public string Code = "";        // the installed code: "<commit>[+dirty]@<branch>" from the install marker, "" when unknown
    public string DataHash = "";    // AIIds.TableHash (object id names)
    public string SettingsRev = ""; // S0w
    public string Game = "";        // S0 code review F8: the game's version and build ("<Application.version> <buildGUID>")
    public readonly List<string> Wired = new List<string>();   // F8: the areas whose reads went through the window (AIGen.Wired)
    public string World = "";       // the world's id hash (AISceneLog)
    public string Agent = "", Name = "";
    public long Req, Rev;
    public float TObs, TSend;
    public int Frames, Rebuilds;
    public string Trigger = "";
    public bool Prefetch, Emergency;
    public string Provider = "", Model = "";
    public long MemRev = -1;        // S0w (the memory journal); -1 = none
    public int Frame = AIRequestText.Version;   // the request frame version the body was sent with
    // ---- W: the read window's record (null = not recorded: a version-1 scene or a build without a window)
    public AIWorldRecord W;
    // ---- C: the sent choices' identity (the texts are in Legacy for now), the moved functions' calls, the pre-assembly list
    public readonly List<SentChoice> Sent = new List<SentChoice>();
    public readonly List<AIGenCall> Gen = new List<AIGenCall>();
    public int PreN = -1; public string PreHash = "";
    // ---- prose: sentences other code made that reached the input (source id, text), until S4
    public readonly List<KeyValuePair<string, string>> Prose = new List<KeyValuePair<string, string>>();
    // ---- legacy: the parts no Core renderer made yet
    public string LegacyInput = "";
    public readonly List<string> LegacyValues = new List<string>(), LegacyDescs = new List<string>();
    // ---- the sent body
    public string Body = "", BodySha = "";
    public int BodyChars;
    // ---- set by the reader: fields it filled with defaults, and the read versions
    public readonly List<string> Defaulted = new List<string>();
    public int ReadSceneVersion = SceneVersion, ReadWVersion = WVersion, ReadCVersion = CVersion, ReadInputVersion, ReadChoiceVersion, ReadGenVersion = GenVersion;

    public sealed class SentChoice { public string Value = "", Kind = "", Key = ""; }

    /// <summary>The marks of what this scene can rebuild (3.6 coverage): legacy parts and prose count.</summary>
    public List<string> Marks()
    {
        var m = new List<string>();
        if (ReadInputVersion == 0) m.Add("legacy(input)");
        if (ReadChoiceVersion == 0) m.Add("legacy(choices)");
        if (Prose.Count > 0) m.Add("prose(" + Prose.Count.ToString(CultureInfo.InvariantCulture) + ")");
        if (W == null || ReadWVersion == 0) m.Add("noW");
        else if (W.PinOff) m.Add("pinOff");
        if (W != null)
            foreach (var area in AIGen.Areas)
                if (!Wired.Contains(area)) m.Add("pre-wire(" + area + ")");   // F8: its reads were not recorded
        if (W != null && ReadWVersion >= 2)
        {
            // S0w: what the W cannot replay exactly (cache(X), prev-text, big(field), noTiles …) and whether it has the wide parts
            foreach (var x in W.Marks) m.Add(x);
            if (W.MemRev < 0) m.Add("noMem");
        }
        else if (W != null) m.Add("narrowW");
        if (Gen.Count > 0) m.Add("gen(" + Gen.Count.ToString(CultureInfo.InvariantCulture) + ")");
        foreach (var d in Defaulted) m.Add("defaulted(" + d + ")");
        return m;
    }

    public static string Sha256(string text)
    {
        using (var sha = SHA256.Create())
        {
            var b = sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? ""));
            var sb = new StringBuilder(64);
            foreach (byte x in b) sb.Append(x.ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }
    }

    /// <summary>Fills BodySha / BodyChars from Body (the background writer calls it).</summary>
    public void Seal() { BodySha = Sha256(Body); BodyChars = Body?.Length ?? 0; }

    public string ToJson()
    {
        var sb = new StringBuilder(Body.Length * 2 + 512);
        sb.Append("{\"v\":{\"scene\":").Append(SceneVersion).Append(",\"W\":").Append(W != null ? WVersion : 0).Append(",\"C\":").Append(CVersion)
          .Append(",\"input\":").Append(InputVersion).Append(",\"choice\":").Append(ChoiceVersion).Append(",\"gen\":").Append(GenVersion)
          .Append(",\"frame\":").Append(Frame.ToString(CultureInfo.InvariantCulture)).Append('}');
        sb.Append(",\"id\":"); AISceneJson.Str(sb, Id);
        sb.Append(",\"hdr\":{\"build\":"); AISceneJson.Str(sb, Build);
        sb.Append(",\"code\":"); AISceneJson.Str(sb, Code);
        sb.Append(",\"dataHash\":"); AISceneJson.Str(sb, DataHash);
        sb.Append(",\"settingsRev\":"); AISceneJson.Str(sb, SettingsRev);
        sb.Append(",\"game\":"); AISceneJson.Str(sb, Game);
        sb.Append(",\"wired\":[");
        for (int i = 0; i < Wired.Count; i++) { if (i > 0) sb.Append(','); AISceneJson.Str(sb, Wired[i]); }
        sb.Append(']');
        sb.Append(",\"world\":"); AISceneJson.Str(sb, World);
        sb.Append(",\"agent\":"); AISceneJson.Str(sb, Agent);
        sb.Append(",\"name\":"); AISceneJson.Str(sb, Name);
        sb.Append(",\"req\":"); AISceneJson.Num(sb, Req);
        sb.Append(",\"rev\":"); AISceneJson.Num(sb, Rev);
        sb.Append(",\"tObs\":"); AISceneJson.Num(sb, TObs);
        sb.Append(",\"tSend\":"); AISceneJson.Num(sb, TSend);
        sb.Append(",\"frames\":"); AISceneJson.Num(sb, Frames);
        sb.Append(",\"rebuilds\":"); AISceneJson.Num(sb, Rebuilds);
        sb.Append(",\"trigger\":"); AISceneJson.Str(sb, Trigger);
        sb.Append(",\"prefetch\":").Append(Prefetch ? "true" : "false");
        sb.Append(",\"emergency\":").Append(Emergency ? "true" : "false");
        sb.Append(",\"provider\":"); AISceneJson.Str(sb, Provider);
        sb.Append(",\"model\":"); AISceneJson.Str(sb, Model);
        sb.Append(",\"memRev\":"); AISceneJson.Num(sb, MemRev);
        sb.Append('}');
        if (W != null) { sb.Append(",\"W\":"); W.WriteJson(sb); }
        sb.Append(",\"C\":{\"sent\":[");
        for (int i = 0; i < Sent.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append("{\"value\":"); AISceneJson.Str(sb, Sent[i].Value);
            sb.Append(",\"kind\":"); AISceneJson.Str(sb, Sent[i].Kind);
            sb.Append(",\"key\":"); AISceneJson.Str(sb, Sent[i].Key);
            sb.Append('}');
        }
        sb.Append(']');
        if (PreN >= 0) { sb.Append(",\"pre\":{\"n\":"); AISceneJson.Num(sb, PreN); sb.Append(",\"hash\":"); AISceneJson.Str(sb, PreHash); sb.Append('}'); }
        if (Gen.Count > 0)
        {
            sb.Append(",\"gen\":[");
            for (int i = 0; i < Gen.Count; i++) { if (i > 0) sb.Append(','); Gen[i].WriteJson(sb); }
            sb.Append(']');
        }
        sb.Append("},\"prose\":[");
        for (int i = 0; i < Prose.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append("{\"src\":"); AISceneJson.Str(sb, Prose[i].Key);
            sb.Append(",\"text\":"); AISceneJson.Str(sb, Prose[i].Value);
            sb.Append('}');
        }
        sb.Append("],\"legacy\":{\"input\":"); AISceneJson.Str(sb, LegacyInput);
        sb.Append(",\"choices\":[");
        for (int i = 0; i < LegacyValues.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append("{\"value\":"); AISceneJson.Str(sb, LegacyValues[i]);
            sb.Append(",\"desc\":"); AISceneJson.Str(sb, LegacyDescs[i]);
            sb.Append('}');
        }
        sb.Append("]},\"req\":{\"sha256\":"); AISceneJson.Str(sb, BodySha);
        sb.Append(",\"chars\":"); AISceneJson.Num(sb, BodyChars);
        sb.Append(",\"body\":"); AISceneJson.Str(sb, Body);
        sb.Append("}}");
        return sb.ToString();
    }

    /// <summary>An event line after a scene (5절): {"ev":kind,"id":sceneId, ...fields in the given order}.</summary>
    public static string EventJson(string kind, string sceneId, params KeyValuePair<string, object>[] fields)
    {
        var sb = new StringBuilder();
        sb.Append("{\"ev\":"); AISceneJson.Str(sb, kind);
        sb.Append(",\"id\":"); AISceneJson.Str(sb, sceneId);
        foreach (var f in fields)
        {
            sb.Append(','); AISceneJson.Str(sb, f.Key); sb.Append(':');
            switch (f.Value)
            {
                case null: sb.Append("null"); break;
                case string s: AISceneJson.Str(sb, s); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case int n: AISceneJson.Num(sb, n); break;
                case long n: AISceneJson.Num(sb, n); break;
                case float x: AISceneJson.Num(sb, x); break;
                case double x: AISceneJson.Num(sb, x); break;
                default: AISceneJson.Str(sb, Convert.ToString(f.Value, CultureInfo.InvariantCulture)); break;
            }
        }
        return sb.Append('}').ToString();
    }
    public static KeyValuePair<string, object> F(string k, object v) => new KeyValuePair<string, object>(k, v);

    // ---- verify (3.1, 6 verify): the body rebuilt from the scene's parts with this code's Core frame

    public sealed class VerifyResult
    {
        public bool Ok;
        public string Why = "";        // "" when Ok; else body-hash / frame-version / differs@<index>
        public string Rebuilt = "";
    }

    /// <summary>The body rebuilt with this code (AISceneRebuild: moved functions from W, the rest from legacy) == the sent body.</summary>
    public VerifyResult Verify(AIJournals journals = null)
    {
        var rb = AISceneRebuild.Run(this, null, null, journals);
        return new VerifyResult { Ok = rb.Ok, Why = rb.Why, Rebuilt = rb.Body };
    }

    public static int FirstDiff(string a, string b)
    {
        int n = Math.Min(a.Length, b.Length);
        for (int i = 0; i < n; i++) if (a[i] != b[i]) return i;
        return a.Length == b.Length ? -1 : n;
    }

    /// <summary>"…around…" of both texts at the first difference (200 characters each side at most).</summary>
    public static string DiffText(string a, string b, int around = 100)
    {
        int at = FirstDiff(a, b);
        if (at < 0) return "";
        string Cut(string s) { int s0 = Math.Max(0, at - around); return s.Substring(s0, Math.Min(s.Length, at + around) - s0); }
        return "@" + at.ToString(CultureInfo.InvariantCulture) + " a=[" + Cut(a) + "] b=[" + Cut(b) + "]";
    }
}

// Reads scene lines of any version this code knows (2.9): each step's upgrade brings an older record one version up;
// a field a version did not have is filled with its stated default and named in Defaulted.
public static class AISceneReader
{
    /// <summary>A scene line → scene; an event line → null with ev set; a broken line → exception.</summary>
    public static AIScene Read(string line, out Dictionary<string, object> ev)
    {
        ev = null;
        var o = AISceneJson.Parse(line) as Dictionary<string, object>;
        if (o == null) throw new FormatException("scene: not an object");
        if (o.ContainsKey("ev")) { ev = o; return null; }
        var v = AISceneJson.GetO(o, "v");
        int sv = AISceneJson.GetI(v, "scene", 0);
        if (sv < 1) throw new FormatException("scene: no scene version");
        if (sv > AIScene.SceneVersion) throw new FormatException("scene: version " + sv + " is newer than this code (" + AIScene.SceneVersion + ")");
        var s = new AIScene();
        // upgrade 1 -> 2 (S0b): version 1 had no W, C.gen, C.pre, hdr.code; they read as absent (noW) / none / ""
        if (sv < 2) s.Defaulted.Add("code");
        // upgrade 2 -> 3 (S0w): W version 2 (tiles, prev, marks) and the journals in the play file; a version-2 scene reads with W v1 (narrowW)
        // upgrade 3 -> 4 (S0 code review F8): hdr.game and hdr.wired; an older scene with W had the common controls wired (S0b)
        s.ReadSceneVersion = sv;
        s.ReadWVersion = AISceneJson.GetI(v, "W", 0);
        s.ReadGenVersion = AISceneJson.GetI(v, "gen", 0);
        if (s.ReadWVersion > AIScene.WVersion) throw new FormatException("scene: W version " + s.ReadWVersion + " is newer than this code (" + AIScene.WVersion + ")");
        if (s.ReadGenVersion > AIScene.GenVersion) throw new FormatException("scene: gen version " + s.ReadGenVersion + " is newer than this code (" + AIScene.GenVersion + ")");
        s.ReadCVersion = AISceneJson.GetI(v, "C", 0);
        s.ReadInputVersion = AISceneJson.GetI(v, "input", 0);
        s.ReadChoiceVersion = AISceneJson.GetI(v, "choice", 0);
        if (v != null && v.ContainsKey("frame")) s.Frame = AISceneJson.GetI(v, "frame"); else { s.Frame = 1; s.Defaulted.Add("frame"); }
        s.Id = AISceneJson.GetS(o, "id");
        var h = AISceneJson.GetO(o, "hdr");
        s.Build = AISceneJson.GetS(h, "build"); s.Code = AISceneJson.GetS(h, "code"); s.DataHash = AISceneJson.GetS(h, "dataHash"); s.SettingsRev = AISceneJson.GetS(h, "settingsRev");
        s.Game = AISceneJson.GetS(h, "game");
        var wired = AISceneJson.GetA(h, "wired");
        if (wired != null) foreach (var x in wired) { if (x is string a) s.Wired.Add(a); }
        else if (sv < 4) { s.Wired.Add("common"); s.Defaulted.Add("wired"); }
        s.World = AISceneJson.GetS(h, "world"); s.Agent = AISceneJson.GetS(h, "agent"); s.Name = AISceneJson.GetS(h, "name");
        s.Req = AISceneJson.GetL(h, "req"); s.Rev = AISceneJson.GetL(h, "rev");
        s.TObs = AISceneJson.GetF(h, "tObs"); s.TSend = AISceneJson.GetF(h, "tSend");
        s.Frames = AISceneJson.GetI(h, "frames"); s.Rebuilds = AISceneJson.GetI(h, "rebuilds");
        s.Trigger = AISceneJson.GetS(h, "trigger"); s.Prefetch = AISceneJson.GetB(h, "prefetch"); s.Emergency = AISceneJson.GetB(h, "emergency");
        s.Provider = AISceneJson.GetS(h, "provider"); s.Model = AISceneJson.GetS(h, "model"); s.MemRev = AISceneJson.GetL(h, "memRev", -1);
        if (s.ReadWVersion > 0) s.W = AIWorldRecord.FromJson(AISceneJson.GetO(o, "W"));
        var cpart = AISceneJson.GetO(o, "C");
        var pre = AISceneJson.GetO(cpart, "pre");
        if (pre != null) { s.PreN = AISceneJson.GetI(pre, "n", -1); s.PreHash = AISceneJson.GetS(pre, "hash"); }
        var gen = AISceneJson.GetA(cpart, "gen");
        if (gen != null) foreach (var x in gen) s.Gen.Add(AIGenCall.FromJson(x as Dictionary<string, object>));
        var sent = AISceneJson.GetA(cpart, "sent");
        if (sent != null)
            foreach (var x in sent)
            {
                var d = x as Dictionary<string, object>;
                s.Sent.Add(new AIScene.SentChoice { Value = AISceneJson.GetS(d, "value"), Kind = AISceneJson.GetS(d, "kind"), Key = AISceneJson.GetS(d, "key") });
            }
        var prose = AISceneJson.GetA(o, "prose");
        if (prose != null)
            foreach (var x in prose)
            {
                var d = x as Dictionary<string, object>;
                s.Prose.Add(new KeyValuePair<string, string>(AISceneJson.GetS(d, "src"), AISceneJson.GetS(d, "text")));
            }
        var legacy = AISceneJson.GetO(o, "legacy");
        s.LegacyInput = AISceneJson.GetS(legacy, "input");
        var lc = AISceneJson.GetA(legacy, "choices");
        if (lc != null)
            foreach (var x in lc)
            {
                var d = x as Dictionary<string, object>;
                s.LegacyValues.Add(AISceneJson.GetS(d, "value")); s.LegacyDescs.Add(AISceneJson.GetS(d, "desc"));
            }
        var req = AISceneJson.GetO(o, "req");
        s.Body = AISceneJson.GetS(req, "body"); s.BodySha = AISceneJson.GetS(req, "sha256"); s.BodyChars = AISceneJson.GetI(req, "chars");
        return s;
    }
}

// The counters of one play (3.6 SCENE-STATS). Written by the background writer; the main-thread costs are added under
// the lock. Line() is the one-line summary (also written into the scene file as {"ev":"stats"}).
/// <summary>
/// Recording off (AIPlayers/scenes.off, the one switch): what still runs per sent decision on the main thread — the
/// read window (its observation snapshot and its reads: the replay structure stays on the normal path) — and that the
/// recording itself does not (captures frozen, items queued for the writer, both 0 while off). One SCENE-STATS line
/// "scenes off" at a play end, when recording goes on again and every LineEvery decisions (AISceneLog).
/// </summary>
public sealed class AISceneOffStats
{
    public const int LineEvery = 300;
    readonly List<double> _win = new List<double>(), _snap = new List<double>(), _read = new List<double>(), _live = new List<double>();
    public long Decisions, Freezes, Queued;
    /// <summary>One sent decision while off: the window's snapshot and reads, and (F1, not in windowMs) the providers' own
    /// time at first reads — the game's calculation the reads stand for.</summary>
    public void Add(double snapMs, double readMs, double liveCalcMs = 0)
    {
        if (_win.Count < 100000) { _win.Add(snapMs + readMs); _snap.Add(snapMs); _read.Add(readMs); _live.Add(liveCalcMs); }
        Decisions++;
    }
    public string Line(string why)
    {
        string I(long x) => x.ToString(CultureInfo.InvariantCulture);
        string P(List<double> l) => AISceneStats.Pct(l, 0.5) + "/" + AISceneStats.Pct(l, 0.95) + "/" + AISceneStats.Pct(l, 1);
        return "SCENE-STATS scenes off (" + (why ?? "") + ") decisions=" + I(Decisions) + " recording(freezes/queued)=" + I(Freezes) + "/" + I(Queued)
            + " windowMs(p50/p95/max)=" + P(_win) + " snapMs(p50/p95/max)=" + P(_snap) + " readMs(p50/p95/max)=" + P(_read)
            + " liveCalcMs(p50/p95/max)=" + P(_live);
    }
    public void Clear() { _win.Clear(); _snap.Clear(); _read.Clear(); _live.Clear(); Decisions = Freezes = Queued = 0; }
}
public sealed class AISceneStats
{
    private readonly object _lock = new object();
    public long Scenes, Events, Bytes, ShadowCompared, ShadowMismatch, RoundTrips, RoundTripMismatch, Leak, Dropped, Errors;
    public int QueueMax;
    public readonly Dictionary<string, int> MarkCounts = new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly List<double> _mainMs = new List<double>(), _writeMs = new List<double>();

    // S0b: the moved functions' shadow (3.2) per function/branch {compared, mismatched}, the sent choices they cover,
    // the value pinning (2.4: reads, 1-in-8 samples of the live value, differences per key and the largest), restarts,
    // and the read window's main-thread cost (7.2: snapshot at the observation, reads, the worldprobe tile reads by
    // tile-count band ≤2k / 2k-8k / >8k)
    public long GenCalls, GenMismatch, Covered, Tails, Appeared, Disappeared, Restarts, PinReads, PinSamples, PinDiffs;
    public readonly SortedDictionary<string, int[]> GenBranch = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
    public readonly SortedDictionary<string, int> PinDiffKey = new SortedDictionary<string, int>(StringComparer.Ordinal);
    public readonly SortedDictionary<string, double> PinDiffMax = new SortedDictionary<string, double>(StringComparer.Ordinal);
    private readonly List<double> _snapMs = new List<double>(), _readMs = new List<double>(), _windowMs = new List<double>();
    private readonly List<double>[] _probeMs = { new List<double>(), new List<double>(), new List<double>() };
    private readonly int[] _probeTilesMax = new int[3];

    public void Main(double ms) { lock (_lock) { if (_mainMs.Count < 100000) _mainMs.Add(ms); } }

    // S0 code review M2 (the live-run numbers of 7.1 / 8.3): the whole main-thread cost of a decision's recording
    // (window snapshot + wide capture + reads + the observation's memory hooks + the send's capture: prepTotalMs), the
    // hooks alone per observation, the writer thread's busy time over the play's length (an upper bound of its CPU share),
    // the managed memory at the play's start and end, the live journals' entries and kept history, events lost, scenes
    // whose journals were not the game's (wjournal / journal-gap), sent choices of a moved call under other words (uncovered).
    private readonly List<double> _prepTotalMs = new List<double>(), _hookMs = new List<double>();
    private readonly System.Diagnostics.Stopwatch _since = System.Diagnostics.Stopwatch.StartNew();
    private double _busyMs;
    public long GcStart = -1, GcEnd = -1, EventsLost, WJournal, Uncovered, JournalEntries, JournalHistory, TileEntries, TileHistory;
    public void PrepTotal(double ms) { lock (_lock) { if (_prepTotalMs.Count < 100000) _prepTotalMs.Add(ms); } }

    // S0 re-check N4/N5: the recording's main-thread cost of every observation (also those of preparations cancelled or
    // restarted before a send: obsRecMs), a sent decision's whole recording cost with those observations (prepAllMs),
    // all memory hooks of the play wherever they ran (the body's per-second Observe and the travel map too: hooksAllMs,
    // set at the close), and the S fields that cost the most over the play (fieldTop, set at the close). The play's
    // length (writerBusy, hooks per second) starts again when its file opens (StartPlay).
    private readonly List<double> _obsMs = new List<double>(), _prepAllMs = new List<double>();
    public double HooksAllMs = -1;
    public string FieldTop = "";
    // S0 user play: observations whose recording took over 5 ms (the hitch criterion; SCENE-SLOW lines stop at 20)
    public long ObsOver5;
    public void Observation(double ms) { lock (_lock) { if (_obsMs.Count < 100000) _obsMs.Add(ms); if (ms > 5) ObsOver5++; } }
    public void PrepAll(double ms) { lock (_lock) { if (_prepAllMs.Count < 100000) _prepAllMs.Add(ms); } }
    public void StartPlay() { lock (_lock) { _since.Restart(); _busyMs = 0; } }
    public long CacheChecks, CacheMismatch;
    public void CacheCounters(long checks, long mismatch) { lock (_lock) { CacheChecks = checks; CacheMismatch = mismatch; } }
    // 2차 수정: state field captures written split into entries, and fields cut at the hard cap (truncated(field))
    public long StateSplit, StateTruncated;
    public void SplitCounters(long split, long truncated) { lock (_lock) { StateSplit = split; StateTruncated = truncated; } }
    public void Hook(double ms) { lock (_lock) { if (_hookMs.Count < 100000) _hookMs.Add(ms); } }
    public void Busy(double ms) { lock (_lock) _busyMs += ms; }
    public void JournalSizes(long entries, long history, long tileEntries, long tileHistory)
    {
        lock (_lock) { JournalEntries = entries; JournalHistory = history; TileEntries = tileEntries; TileHistory = tileHistory; }
    }
    string M2Text()
    {
        string I(long x) => x.ToString(CultureInfo.InvariantCulture);
        double wall = _since.Elapsed.TotalMilliseconds;
        return " prepTotalMs(p50/p95/max)=" + Pct(_prepTotalMs, 0.5) + "/" + Pct(_prepTotalMs, 0.95) + "/" + Pct(_prepTotalMs, 1)
            + " hookMs(p50/p95/max)=" + Pct(_hookMs, 0.5) + "/" + Pct(_hookMs, 0.95) + "/" + Pct(_hookMs, 1)
            + " writerBusy=" + AIFmt.F(wall > 0 ? 100.0 * _busyMs / wall : 0, 2) + "% (" + AIFmt.F(_busyMs, 0) + " ms of " + AIFmt.F(wall / 1000.0, 0) + " s)"
            + " gcMB(start/end)=" + (GcStart < 0 ? "-" : AIFmt.F(GcStart / 1048576.0, 1)) + "/" + (GcEnd < 0 ? "-" : AIFmt.F(GcEnd / 1048576.0, 1))
            + " journalLive(entries/history)=" + I(JournalEntries) + "/" + I(JournalHistory) + " tileLive(entries/history)=" + I(TileEntries) + "/" + I(TileHistory)
            + " eventsLost=" + I(Interlocked.Read(ref EventsLost)) + " wjournal=" + I(WJournal) + " uncovered=" + I(Uncovered)
            + " prepAllMs(p50/p95/max)=" + Pct(_prepAllMs, 0.5) + "/" + Pct(_prepAllMs, 0.95) + "/" + Pct(_prepAllMs, 1)
            + " obsRecMs(n p50/p95/max)=" + I(_obsMs.Count) + " " + Pct(_obsMs, 0.5) + "/" + Pct(_obsMs, 0.95) + "/" + Pct(_obsMs, 1)
            + " obsOver5ms=" + I(ObsOver5)
            + " liveCalcMs(p50/p95/max)=" + Pct(_liveCalcMs, 0.5) + "/" + Pct(_liveCalcMs, 0.95) + "/" + Pct(_liveCalcMs, 1)
            + " warmMs(n p50/p95/max)=" + I(_warmMs.Count) + " " + Pct(_warmMs, 0.5) + "/" + Pct(_warmMs, 0.95) + "/" + Pct(_warmMs, 1)
            + " warmOver5ms=" + I(WarmOver5) + " warmDone=" + I(WarmDone)
            + " hooksAllMs=" + (HooksAllMs < 0 ? "-" : AIFmt.F(HooksAllMs, 1) + " (" + AIFmt.F(wall > 0 ? HooksAllMs * 1000.0 / wall : 0, 3) + " ms/s)")
            + " fieldTop=[" + FieldTop + "]"
            + " cacheCheck(checks/mismatch)=" + I(CacheChecks) + "/" + I(CacheMismatch)
            + " stateSplit=" + I(StateSplit) + " truncated=" + I(StateTruncated);
    }
    public void Write(double ms) { lock (_lock) { if (_writeMs.Count < 100000) _writeMs.Add(ms); } }

    /// <summary>One preparation's read-window cost (main thread): snapshot capture, reads, both together; and apart from
    /// them (S0 final review F1) the providers' own time at first reads (liveCalcMs: the game's calculation, not the recording).</summary>
    public void Window(double snapMs, double readMs, double liveCalcMs = 0)
    {
        lock (_lock) { if (_snapMs.Count < 100000) { _snapMs.Add(snapMs); _readMs.Add(readMs); _windowMs.Add(snapMs + readMs); _liveCalcMs.Add(liveCalcMs); } }
    }
    private readonly List<double> _liveCalcMs = new List<double>();

    // S0 final review F2: the recording's warm-up before an agent's first capture (its state, memory and view tiles read
    // over frames ahead, AIWState.Warm): per frame slice, its count over 5 ms, and the scenes made while it ran
    private readonly List<double> _warmMs = new List<double>();
    public long WarmOver5, WarmDone;
    public void WarmSlice(double ms) { lock (_lock) { if (_warmMs.Count < 100000) _warmMs.Add(ms); if (ms > 5) WarmOver5++; } }
    public void WarmFinished() { lock (_lock) WarmDone++; }

    /// <summary>One preparation's worldprobe (TEST ONLY worldprobe.on): the same tile reads once more through the window
    /// (S0w: through its tile structures; known = answered by the view or the tile journal).</summary>
    public void Probe(int tiles, double ms, int known = 0)
    {
        int b = tiles <= 2000 ? 0 : tiles <= 8000 ? 1 : 2;
        lock (_lock) { if (_probeMs[b].Count < 100000) _probeMs[b].Add(ms); if (tiles > _probeTilesMax[b]) _probeTilesMax[b] = tiles; ProbeTiles += tiles; ProbeKnown += known; }
    }

    // S0w: the wide snapshot's main-thread cost per preparation (all, state fields, memory journal, view tiles), the view
    // size, the first tile reads outside it; the journals' lines and bytes; the memory journal's counters (since the mod
    // started: changes, completeness checks, mismatches found by them, resyncs after a load; tile changes)
    public long TileLines, MemLines, StateLines, CalcLines, JournalBytes, JournalDropped, ProbeTiles, ProbeKnown, ViewTiles, TileFirstReads;
    public long MemChanges, MemChecks, MemCheckMismatch, MemResyncs, TileChanges;
    private readonly List<double> _wideMs = new List<double>(), _stateMs = new List<double>(), _memMs = new List<double>(), _tileMs = new List<double>();
    public void Wide(double all, double state, double mem, double tiles, int viewTiles, int firstReads)
    {
        lock (_lock)
        {
            if (_wideMs.Count < 100000) { _wideMs.Add(all); _stateMs.Add(state); _memMs.Add(mem); _tileMs.Add(tiles); }
            ViewTiles += viewTiles; TileFirstReads += firstReads;
        }
    }
    // S0 live run: the scene writer's time per observation (the S and M fields' texts and the journals' revisions)
    private readonly List<double> _capBgMs = new List<double>();
    public void CapBg(double ms) { lock (_lock) { if (_capBgMs.Count < 100000) _capBgMs.Add(ms); } }
    public void MemCounters(long changes, long checks, long mismatch, long resyncs, long tileChanges)
    {
        lock (_lock) { MemChanges = changes; MemChecks = checks; MemCheckMismatch = mismatch; MemResyncs = resyncs; TileChanges = tileChanges; }
    }
    string WideText()
    {
        string I(long x) => x.ToString(CultureInfo.InvariantCulture);
        return " wideMs(p50/p95/max)=" + Pct(_wideMs, 0.5) + "/" + Pct(_wideMs, 0.95) + "/" + Pct(_wideMs, 1)
            + " stateMs(p50/p95)=" + Pct(_stateMs, 0.5) + "/" + Pct(_stateMs, 0.95) + " memMs(p50/p95/max)=" + Pct(_memMs, 0.5) + "/" + Pct(_memMs, 0.95) + "/" + Pct(_memMs, 1)
            + " tileMs(p50/p95)=" + Pct(_tileMs, 0.5) + "/" + Pct(_tileMs, 0.95)
            + " journal(tile/mem/calc lines, bytes, dropped)=" + I(TileLines) + "/" + I(MemLines) + "/" + I(CalcLines) + " " + I(JournalBytes) + " " + I(JournalDropped)
            + " viewTiles=" + I(ViewTiles) + " tileFirstReads=" + I(TileFirstReads)
            + " memjournal(changes/checks/mismatch/resyncs)=" + I(MemChanges) + "/" + I(MemChecks) + "/" + I(MemCheckMismatch) + "/" + I(MemResyncs) + " tileChanges=" + I(TileChanges)
            + " probe(tiles/known)=" + I(ProbeTiles) + "/" + I(ProbeKnown)
            + " capBgMs(n p50/p95/max)=" + I(_capBgMs.Count) + " " + Pct(_capBgMs, 0.5) + "/" + Pct(_capBgMs, 0.95) + "/" + Pct(_capBgMs, 1) + " stateLines=" + I(StateLines);
    }

    public void Pin(int reads, int samples, IEnumerable<KeyValuePair<string, double>> diffs)
    {
        lock (_lock)
        {
            PinReads += reads; PinSamples += samples;
            foreach (var d in diffs)
            {
                PinDiffs++;
                PinDiffKey.TryGetValue(d.Key, out int n); PinDiffKey[d.Key] = n + 1;
                PinDiffMax.TryGetValue(d.Key, out double m); if (d.Value > m) PinDiffMax[d.Key] = d.Value;
            }
        }
    }

    public void Gen(AIRebuildResult r)
    {
        lock (_lock)
        {
            GenCalls += r.Calls; GenMismatch += r.Calls - r.CallsSame; Covered += r.Covered; Tails += r.Tails; Uncovered += r.Uncovered.Count;
            Appeared += r.Appeared.Count; Disappeared += r.Disappeared.Count; Leak += r.Missing.Count;
            foreach (var kv in r.Branches)
            {
                if (!GenBranch.TryGetValue(kv.Key, out var c)) GenBranch[kv.Key] = c = new int[2];
                c[0] += kv.Value[0]; c[1] += kv.Value[1];
            }
        }
    }
    public void Mark(IEnumerable<string> marks)
    {
        lock (_lock)
            foreach (var m in marks)
            {
                // prose(n) counts as prose, calc-missing(<id>) as calc-missing (re-check S-h: one count, not one per
                // calculation id); the other marks as they are
                string k = m.StartsWith("prose(", StringComparison.Ordinal) ? "prose"
                    : m.StartsWith("calc-missing(", StringComparison.Ordinal) ? "calc-missing" : m;
                MarkCounts.TryGetValue(k, out int n); MarkCounts[k] = n + 1;
            }
    }

    string Branches()
    {
        var sb = new StringBuilder();
        foreach (var kv in GenBranch)
            sb.Append(sb.Length > 0 ? " " : "").Append(kv.Key).Append('=').Append(kv.Value[0].ToString(CultureInfo.InvariantCulture))
              .Append('/').Append(kv.Value[1].ToString(CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    string PinDiffText()
    {
        var sb = new StringBuilder();
        foreach (var kv in PinDiffKey)
            sb.Append(sb.Length > 0 ? " " : "").Append(kv.Key).Append('=').Append(kv.Value.ToString(CultureInfo.InvariantCulture))
              .Append("(max ").Append(AIFmt.F(PinDiffMax.TryGetValue(kv.Key, out var m) ? m : 0, 3)).Append(')');
        return sb.ToString();
    }

    string ProbeText()
    {
        var sb = new StringBuilder();
        for (int b = 0; b < 3; b++)
            sb.Append(b > 0 ? "|" : "").Append(_probeMs[b].Count.ToString(CultureInfo.InvariantCulture)).Append(' ')
              .Append(Pct(_probeMs[b], 0.5)).Append('/').Append(Pct(_probeMs[b], 0.95)).Append('/').Append(Pct(_probeMs[b], 1))
              .Append(' ').Append(_probeTilesMax[b].ToString(CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    internal static string Pct(List<double> l, double p)
    {
        if (l.Count == 0) return "-";
        var c = new List<double>(l); c.Sort();
        return AIFmt.F(c[Math.Min(c.Count - 1, (int)Math.Floor(p * (c.Count - 1) + 0.5))], 3);
    }

    public string Line()
    {
        lock (_lock)
        {
            var marks = new List<string>(MarkCounts.Keys); marks.Sort(StringComparer.Ordinal);
            var ms = new StringBuilder();
            foreach (var k in marks) ms.Append(ms.Length > 0 ? " " : "").Append(k).Append('=').Append(MarkCounts[k].ToString(CultureInfo.InvariantCulture));
            string I(long x) => x.ToString(CultureInfo.InvariantCulture);
            return "SCENE-STATS scenes=" + I(Scenes) + " events=" + I(Events) + " bytes=" + I(Bytes)
                + " shadow=" + I(ShadowCompared) + " shadowMismatch=" + I(ShadowMismatch)
                + " roundTrip=" + I(RoundTrips) + " roundTripMismatch=" + I(RoundTripMismatch) + " leak=" + I(Leak)
                + " dropped=" + I(Dropped) + " errors=" + I(Errors) + " queueMax=" + I(QueueMax)
                + " mainMs(p50/p95/max)=" + Pct(_mainMs, 0.5) + "/" + Pct(_mainMs, 0.95) + "/" + Pct(_mainMs, 1)
                + " writeMs(p50/p95/max)=" + Pct(_writeMs, 0.5) + "/" + Pct(_writeMs, 0.95) + "/" + Pct(_writeMs, 1)
                + " marks=[" + ms + "]"
                + " gen=" + I(GenCalls) + " genMismatch=" + I(GenMismatch) + " covered=" + I(Covered) + " tails=" + I(Tails)
                + " appeared=" + I(Appeared) + " disappeared=" + I(Disappeared) + " branches=[" + Branches() + "]"
                + " pin(reads/samples/diffs)=" + I(PinReads) + "/" + I(PinSamples) + "/" + I(PinDiffs) + " pinDiff=[" + PinDiffText() + "]"
                + " restarts=" + I(Restarts)
                + " windowMs(p50/p95/max)=" + Pct(_windowMs, 0.5) + "/" + Pct(_windowMs, 0.95) + "/" + Pct(_windowMs, 1)
                + " snapMs(p50/p95)=" + Pct(_snapMs, 0.5) + "/" + Pct(_snapMs, 0.95) + " readMs(p50/p95)=" + Pct(_readMs, 0.5) + "/" + Pct(_readMs, 0.95)
                + " probeMs[≤2k|2k-8k|>8k](n p50/p95/max tilesMax)=" + ProbeText() + WideText() + M2Text();
        }
    }
}
