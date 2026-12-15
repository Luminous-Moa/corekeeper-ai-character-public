// S0 formal run: the capture bench along the game's own read path (the first bench left it out and said 0.2 ms where
// the formal run measured stateMs p50 0.752 ms). Per field, as AIWState.Frozen does: the owner's State (an AIAgent slot,
// or a static Dictionary<AIAgent, State> of the owner read by reflection), the field read, the last frozen copy per agent
// (Dictionary<AIAgent, Snap>), a plain value compared, a collection's version read, anything else frozen, and the two
// Stopwatch reads of fieldTop. The mix follows the formal run's play file: ~435 S fields over ~25 State classes, most
// plain values, collections of values that mostly do not change, a few objects frozen field by field every time
// (Exits, Pacer, Ledger, Gear …), three lists of choices that change, a 4000-entry dictionary that changes.
// old = FieldInfo.GetValue and an owner lookup per field, a choice as its text (FRaw) on the main thread;
// new = compiled getters (AIWText.GetterOf), one owner lookup per observation, a choice frozen as FChoice.
using System; using System.Collections; using System.Collections.Generic; using System.Diagnostics; using System.Reflection; using Unity.Mathematics;

class PAgent { public object[] Slots = new object[16]; }
class PRec { public int n; public float t; public string name = "exit"; public int2 at; public bool open; public List<int> ids = new List<int> { 1, 2, 3 }; }
class PState0 { public int a0, a1, a2, a3, a4, a5, a6, a7; public float f0, f1, f2, f3, f4, f5; public bool b0, b1, b2, b3; public string s0 = "x", s1 = "y", s2 = ""; public float3 p0, p1; public (int, int) t0; public List<int> l0 = new List<int> { 1, 2 }; public HashSet<string> h0 = new HashSet<string> { "a" }; public Dictionary<int, int> d0 = new Dictionary<int, int> { [1] = 2 }; }
class PBig { public Dictionary<string, (int x, int y)> _offerTiles = new Dictionary<string, (int, int)>(); public List<AICandidate> LastChoices = new List<AICandidate>(), _reqCands = new List<AICandidate>(), _recent = new List<AICandidate>(); public PRec Exits = new PRec(), Pacer = new PRec(), Ledger = new PRec(), Gear = new PRec(), Fights = new PRec(); }

static class PathBench
{
    struct Snap { public object Ref; public int Ver; public object Frozen; public bool Simple; }
    sealed class Acc { public FieldInfo F; public AIWText.Getter G; public int Slot = -1; public FieldInfo States; public AIWText.Getter StG; public bool Simple, ValueOnly; public readonly Dictionary<PAgent, Snap> Last = new Dictionary<PAgent, Snap>(); public long Ticks; }
    public static Dictionary<PAgent, PState0> StatesA = new Dictionary<PAgent, PState0>(), StatesB = new Dictionary<PAgent, PState0>();

    public static void Run()
    {
        var rnd = new System.Random(2);
        var agent = new PAgent();
        var accs = new List<Acc>();
        var smallF = typeof(PState0).GetFields();
        // 16 slot States + 2 dictionary-held States of PState0 (29 fields each → ~520 reads; the formal run had ~435 S + ~60 M)
        var states = new List<PState0>();
        for (int s = 0; s < 14; s++) { var st = new PState0(); agent.Slots[s] = st; states.Add(st); foreach (var f in smallF) accs.Add(Make(f, s, null)); }
        var sa = new PState0(); StatesA[agent] = sa; states.Add(sa); foreach (var f in smallF) accs.Add(Make(f, -1, typeof(PathBench).GetField("StatesA")));
        var big = new PBig(); agent.Slots[15] = big;
        foreach (var f in typeof(PBig).GetFields()) accs.Add(Make(f, 15, null));
        for (int i = 0; i < 4000; i++) big._offerTiles["gather:" + rnd.Next(1000000) + ":ore" + i] = (rnd.Next(-300, 300), rnd.Next(-300, 300));
        var oldMs = new List<double>(); var newMs = new List<double>();
        for (int obs = 0; obs < 420; obs++)
        {
            // what changes between observations (formal run): some plain values, the offers, the choice lists, the records
            foreach (var st in states) { st.a0 = obs; st.f0 = obs * 0.5f; if (obs % 5 == 0) st.p0 = new float3(obs, 0, 1); }
            if (big._offerTiles.Count > 4000) big._offerTiles.Clear();
            for (int i = 0; i < 30; i++) big._offerTiles["gather:" + rnd.Next(1000000) + ":new" + obs + "_" + i] = (i, obs);
            big.LastChoices = new List<AICandidate>(); for (int i = 0; i < 25; i++) big.LastChoices.Add(new AICandidate { kind = "mine", key = "mine:" + i + "," + obs, hasTile = true, tile = new int2(i, obs), targetLabel = "선택지 " + i });
            big._reqCands.Clear(); for (int i = 0; i < 20; i++) big._reqCands.Add(new AICandidate { kind = "dig", key = "dig:" + i + ",0", hasTile = true, tile = new int2(i, 0), targetLabel = "요청 " + i });
            big._recent.Add(new AICandidate { kind = "pickup", key = "pickup:" + obs, HeadItem = "Wood" }); if (big._recent.Count > 12) big._recent.RemoveAt(0);
            big.Exits.n = obs; big.Pacer.t = obs; big.Ledger.n = obs; big.Gear.open = obs % 2 == 0; big.Fights.n = obs / 3;
            foreach (bool nw in new[] { false, true })
            {
                long t0 = Stopwatch.GetTimestamp();
                var owners = new Dictionary<FieldInfo, object>();
                foreach (var a in accs)
                {
                    long ft = Stopwatch.GetTimestamp();
                    object st;
                    if (a.Slot >= 0) st = agent.Slots[a.Slot];
                    else if (nw && owners.TryGetValue(a.States, out st)) { }
                    else { var d = (nw ? a.StG.Get(null) : a.States.GetValue(null)) as IDictionary; st = d != null && d.Contains(agent) ? d[agent] : null; if (nw) owners[a.States] = st; }
                    object v = nw ? a.G.Get(st) : a.F.GetValue(st);
                    if (a.Simple)
                    {
                        if (!(a.Last.TryGetValue(agent, out var last) && Equals(last.Ref, v))) a.Last[agent] = new Snap { Ref = v, Frozen = v, Simple = true };
                    }
                    else
                    {
                        int? ver = a.ValueOnly ? (nw ? AIWText.VersionOf(v) : OldVersion(v)) : null;
                        if (!(ver.HasValue && a.Last.TryGetValue(agent, out var sn) && ReferenceEquals(sn.Ref, v) && sn.Ver == ver.Value))
                        {
                            object fz = nw ? AIWText.Freeze(v) : OldFreeze(v);
                            if (ver.HasValue) a.Last[agent] = new Snap { Ref = v, Ver = ver.Value, Frozen = fz };
                        }
                    }
                    a.Ticks += Stopwatch.GetTimestamp() - ft;
                }
                double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                if (obs >= 20) (nw ? newMs : oldMs).Add(ms);
            }
        }
        string P(List<double> l, double p) { var c = new List<double>(l); c.Sort(); return c[(int)Math.Floor(p * (c.Count - 1) + 0.5)].ToString("F3"); }
        Console.WriteLine("game path: fields per observation " + accs.Count + " (" + states.Count + " small States + one with the big fields), observations " + oldMs.Count);
        Console.WriteLine("game path old (GetValue, owner per field, choice text) p50/p95/max ms: " + P(oldMs, 0.5) + " / " + P(oldMs, 0.95) + " / " + P(oldMs, 1));
        Console.WriteLine("game path new (compiled getters, owner once, FChoice)  p50/p95/max ms: " + P(newMs, 0.5) + " / " + P(newMs, 0.95) + " / " + P(newMs, 1));
    }

    static Acc Make(FieldInfo f, int slot, FieldInfo states)
    {
        var t = f.FieldType;
        return new Acc { F = f, G = AIWText.GetterOf(f), Slot = slot, States = states, StG = states != null ? AIWText.GetterOf(states) : null, Simple = t.IsPrimitive || t == typeof(string) || t.IsEnum, ValueOnly = AIWText.ValueOnly(t) };
    }

    static readonly Dictionary<Type, FieldInfo> _ver = new Dictionary<Type, FieldInfo>();
    static int? OldVersion(object c)
    {
        if (c == null) return null;
        var t = c.GetType();
        if (!_ver.TryGetValue(t, out var f)) _ver[t] = f = t.GetField("_version", BindingFlags.Instance | BindingFlags.NonPublic);
        return f == null ? (int?)null : (int)f.GetValue(c);
    }

    // the old freeze of a list of choices: each choice's text on the main thread (as FRaw); other values as now
    static object OldFreeze(object v)
    {
        if (v is List<AICandidate> l) { var a = new string[l.Count]; for (int i = 0; i < l.Count; i++) a[i] = AIWText.Of(l[i]); return a; }
        if (v is PRec r) { var o = new object[6]; foreach (var f in typeof(PRec).GetFields()) f.GetValue(r); o[0] = AIWText.Freeze(r.ids); return o; }
        return AIWText.Freeze(v);
    }
}
