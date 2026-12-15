// Main-thread cost of the W state capture, old (text at the observation) against new (freeze at the observation),
// with the field mix of the interrupted live run (scenes-20261109-211610: _offerTiles ~4000 entries changing at most
// observations, OpportunityDescriptions ~18 KB, LastChoices / _reqCands lists of choices, trail, _hist, ~420 small fields).
using System; using System.Collections; using System.Collections.Generic; using System.Diagnostics; using System.Reflection; using Unity.Mathematics;
struct Sample { public float t; public int hp, maxHp, hunger; public float3 pos; public string enemies; }
class St
{
    public Dictionary<string, (int x, int y)> _offerTiles = new Dictionary<string, (int, int)>();
    public List<string> OpportunityDescriptions = new List<string>();
    public List<AICandidate> LastChoices = new List<AICandidate>(), _reqCands = new List<AICandidate>();
    public List<(float t, float3 p)> trail = new List<(float, float3)>();
    public List<Sample> _hist = new List<Sample>();
    public HashSet<string> CatalogIds = new HashSet<string>();
    public List<(float t, string from, string to, float ran, string how, string toKind, string fromKind)> _switches = new List<(float, string, string, float, string, string, string)>();
}
class Small { public int a; public float b; public bool c; public string d = "x"; public int2 e; public List<int> l = new List<int> { 1, 2 }; public Dictionary<int, int> m = new Dictionary<int, int> { [1] = 2 }; }
static class B
{
    static int Main()
    {
        var rnd = new System.Random(1);
        var st = new St();
        var smalls = new Small[60]; for (int i = 0; i < smalls.Length; i++) smalls[i] = new Small();
        var bigF = typeof(St).GetFields();
        var smallF = typeof(Small).GetFields();   // 7 fields × 60 = 420 small fields
        for (int i = 0; i < 4000; i++) st._offerTiles["gather:" + rnd.Next(1000000) + ":ore" + i] = (rnd.Next(-300, 300), rnd.Next(-300, 300));
        for (int i = 0; i < 60; i++) st.CatalogIds.Add("Item" + i);
        var cacheRef = new Dictionary<string, object>(); var cacheVer = new Dictionary<string, int>(); var cacheText = new Dictionary<string, string>(); var cacheFz = new Dictionary<string, object>();
        var oldMs = new List<double>(); var newMs = new List<double>(); var bgMs = new List<double>(); var partsMs = new List<double>();
        // 2차 수정: the state journal's bytes per observation for the big fields — whole texts cut at 32 KB (f092aacd)
        // against StateParts (a split field writes only its changed entries)
        var jOld = new Dictionary<string, string>(); var jNew = new Dictionary<string, string>(); var fieldBytesOld = new Dictionary<string, long>(); var fieldBytesNew = new Dictionary<string, long>();
        long bytesOld = 0, bytesNew = 0;
        for (int obs = 0; obs < 400; obs++)
        {
            // what changes between observations in the live run
            if (st._offerTiles.Count > 4000) st._offerTiles.Clear();
            for (int i = 0; i < 30; i++) st._offerTiles["gather:" + rnd.Next(1000000) + ":new" + obs + "_" + i] = (i, obs);
            st.OpportunityDescriptions.Clear(); for (int i = 0; i < 60; i++) st.OpportunityDescriptions.Add("광석 IronOre 12개, 거리 " + rnd.Next(100) + "칸, 위험 낮음, 기지에서 " + i + "칸 " + obs);
            st.LastChoices = new List<AICandidate>(); for (int i = 0; i < 25; i++) st.LastChoices.Add(new AICandidate { kind = "mine", key = "mine:" + i + "," + obs, hasTile = true, tile = new int2(i, obs), targetLabel = "선택지 " + i });
            st._reqCands.Clear(); for (int i = 0; i < 20; i++) st._reqCands.Add(new AICandidate { kind = "dig", key = "dig:" + i + ",0", hasTile = true, tile = new int2(i, 0), targetLabel = "요청 " + i });
            st.trail.Add(((float)obs, new float3(obs, 0, 1))); if (st.trail.Count > 40) st.trail.RemoveAt(0);
            st._hist.Add(new Sample { t = obs, hp = 100, maxHp = 100, hunger = 50, pos = new float3(obs, 0, 0), enemies = "Slime×2" }); if (st._hist.Count > 60) st._hist.RemoveAt(0);
            if (obs % 7 == 0) st._switches.Add((obs, "a", "b", 1f, "how", "k1", "k2"));
            for (int i = 0; i < smalls.Length; i += 9) smalls[i].a = obs;

            foreach (int pass in new[] { 0, 1 })
            {
                var sw = Stopwatch.StartNew();
                var frozen = new List<object>();
                void One(string key, object v, Type ft)
                {
                    bool simple = ft.IsPrimitive || ft == typeof(string) || ft.IsEnum;
                    if (simple) { if (pass == 0) { if (!(cacheRef.TryGetValue(key, out var o) && Equals(o, v))) { cacheText[key] = AIWText.Of(v); cacheRef[key] = v; } } else frozen.Add(v); return; }
                    int? ver = AIWText.ValueOnly(ft) ? AIWText.VersionOf(v) : null;
                    if (ver.HasValue && cacheRef.TryGetValue(key, out var r) && ReferenceEquals(r, v) && cacheVer[key] == ver.Value) { if (pass == 1) frozen.Add(cacheFz[key]); return; }
                    if (pass == 0) { cacheText[key] = AIWText.Of(v); }
                    else { var fz = AIWText.Freeze(v); cacheFz[key] = fz; frozen.Add(fz); }
                    if (ver.HasValue) { cacheRef[key] = v; cacheVer[key] = ver.Value; }
                }
                foreach (var f in bigF) { var t0=Stopwatch.GetTimestamp(); One("big." + f.Name + pass, f.GetValue(st), f.FieldType); if(pass==1&&obs>=20) Brk.Add(f.Name,(Stopwatch.GetTimestamp()-t0)*1000.0/Stopwatch.Frequency); }
                var ts0=Stopwatch.GetTimestamp();
                for (int i = 0; i < smalls.Length; i++) foreach (var f in smallF) One("s" + i + "." + f.Name + pass, f.GetValue(smalls[i]), f.FieldType);
                if(pass==1&&obs>=20) Brk.Add("smalls(420)",(Stopwatch.GetTimestamp()-ts0)*1000.0/Stopwatch.Frequency);
                sw.Stop();
                if (obs >= 20) (pass == 0 ? oldMs : newMs).Add(sw.Elapsed.TotalMilliseconds);
                if (pass == 1 && obs >= 20)
                {
                    var bw = Stopwatch.StartNew(); foreach (var fz in frozen) AIWText.Of(fz); bw.Stop(); bgMs.Add(bw.Elapsed.TotalMilliseconds);
                    var pw = Stopwatch.StartNew(); var ents = new List<KeyValuePair<string, string>>();
                    for (int k = 0; k < bigF.Length; k++)
                    {
                        string key = "s:" + bigF[k].Name;
                        string text = AIWText.StateParts(frozen[k], ents, out string marker, out _);
                        // old: the whole text, cut at 32 KB, when it changed
                        string cutText = text.Length > AIWStateParts.BigText ? text.Substring(0, AIWStateParts.BigText) : text;
                        if (!jOld.TryGetValue(key, out var was) || was != cutText) { jOld[key] = cutText; long n = key.Length + cutText.Length + 6; bytesOld += n; fieldBytesOld.TryGetValue(bigF[k].Name, out long fo); fieldBytesOld[bigF[k].Name] = fo + n; }
                        // new: the marker and the changed / gone entries (or the whole text)
                        var now = new Dictionary<string, string>();
                        if (marker == null) now[key] = text; else { now[key] = marker; foreach (var e in ents) now[key + "|" + e.Key] = e.Value; }
                        long nb = 0;
                        foreach (var kv in now) if (!jNew.TryGetValue(kv.Key, out var w) || w != kv.Value) { jNew[kv.Key] = kv.Value; nb += kv.Key.Length + kv.Value.Length + 6; }
                        var gone = new List<string>(); foreach (var jk in jNew.Keys) if ((jk == key || jk.StartsWith(key + "|", StringComparison.Ordinal)) && !now.ContainsKey(jk)) gone.Add(jk);
                        foreach (var g in gone) { jNew.Remove(g); nb += g.Length + 8; }
                        bytesNew += nb; fieldBytesNew.TryGetValue(bigF[k].Name, out long fn); fieldBytesNew[bigF[k].Name] = fn + nb;
                    }
                    pw.Stop(); partsMs.Add(pw.Elapsed.TotalMilliseconds);
                }
            }
        }
        string P(List<double> l, double p) { var c = new List<double>(l); c.Sort(); return c[(int)Math.Floor(p * (c.Count - 1) + 0.5)].ToString("F3"); }
        Console.WriteLine("fields per observation: " + (bigF.Length + smalls.Length * smallF.Length) + ", observations measured: " + oldMs.Count);
        Console.WriteLine("old (text on the main thread)  p50/p95/max ms: " + P(oldMs, 0.5) + " / " + P(oldMs, 0.95) + " / " + P(oldMs, 1));
        Console.WriteLine("new (freeze on the main thread) p50/p95/max ms: " + P(newMs, 0.5) + " / " + P(newMs, 0.95) + " / " + P(newMs, 1));
        Console.WriteLine("new: the writer's text of all frozen fields (worst case, no per-copy text cache) p50/p95 ms: " + P(bgMs, 0.5) + " / " + P(bgMs, 0.95));
        foreach(var kv in Brk.T) Console.WriteLine("  "+kv.Key+": "+(kv.Value/oldMs.Count).ToString("F4")+" ms/obs");
        Console.WriteLine("2차 수정: the writer's StateParts + journal diff of the big fields (scene writer thread) p50/p95 ms: " + P(partsMs, 0.5) + " / " + P(partsMs, 0.95));
        Console.WriteLine("2차 수정: state journal bytes per observation (big fields, before gzip): old whole-cut " + (bytesOld / oldMs.Count) + ", new split " + (bytesNew / oldMs.Count));
        foreach (var kv in fieldBytesOld) Console.WriteLine("  " + kv.Key + ": old " + (kv.Value / oldMs.Count) + " B/obs, new " + (fieldBytesNew.TryGetValue(kv.Key, out long nv) ? nv / oldMs.Count : 0) + " B/obs");
        PathBench.Run();   // S0 formal run: along the game's read path
        return 0;
    }
}

static class Brk {
  public static System.Collections.Generic.Dictionary<string,double> T = new System.Collections.Generic.Dictionary<string,double>();
  public static void Add(string k, double ms){ T.TryGetValue(k, out var v); T[k]=v+ms; }
}
