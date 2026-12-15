// S0 live run (중단판 분석): the wide capture freezes the S and M fields on the main thread and the scene writer makes
// their text later (AIWText.Freeze / Of). This check runs on the game's runtime (Unity Mono 6.13, monocheck.sh) with the
// real AIWText and stand-ins for the game types it names: for many values Of(Freeze(v)) must be Of(v) at the freeze —
// lists, sets, dictionaries of plain values (the array fast path) and of objects, nested objects and structs, cycles,
// values deeper than MaxDepth, handles, choices, floats (-0, NaN), and a frozen copy must not follow later changes.
// It also checks the entry count of a HashSet (ICollection<T>, not ICollection: the old count said 1).
using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Unity.Entities
{
    public struct Entity : IEquatable<Entity>
    {
        public int Index, Version;
        public bool Equals(Entity o) => Index == o.Index && Version == o.Version;
        public override bool Equals(object o) => o is Entity e && Equals(e);
        public override int GetHashCode() => Index * 31 + Version;
        public static bool operator ==(Entity a, Entity b) => a.Equals(b);
        public static bool operator !=(Entity a, Entity b) => !a.Equals(b);
    }
    public class World { }
    public struct EntityManager { }
}
namespace UnityEngine { public class Object { } }

public enum SkillStatus { Running, Done }
public class AISkill { public string Name = "공격", Key = "attack:1", Tag = "t"; public int Run = 2; public float StartTime = 1.5f; public SkillStatus Status = SkillStatus.Running; }
public class AICandidate
{
    public string kind = "continue", key = "mine:3,4", value = "c1", targetLabel = "", HeadMode = "", HeadItem = "";
    public bool hasTile;
    public int2 tile;
}
public class AIGoal
{
    public int[] hostOrders;
    [NonSerialized] internal int[] ordersBeforeTransfer;
}
public class AITileReader { }

class Node { public int id; public Node next; public List<Node> kids = new List<Node>(); public string name = "n"; }
struct Pair { public int a; public float b; public string s; }
static class GetterStatic { public static string Shared; }
struct Mixed { public int a; public List<int> refs; }
class Bag
{
    public Dictionary<string, (int x, int y)> offers = new Dictionary<string, (int, int)>();
    public List<(float t, float3 p)> trail = new List<(float, float3)>();
    public HashSet<int2> seen = new HashSet<int2>();
    public Dictionary<int, List<float>> intervals = new Dictionary<int, List<float>>();
    public SortedDictionary<string, int> sorted = new SortedDictionary<string, int>(StringComparer.Ordinal);
    public Queue<int> q = new Queue<int>();
    public List<string> words = new List<string>();
    public int[] arr = { 3, 1, 2 };
    public Pair pair; public Mixed mixed;
    public float f = -0f; public double nan = double.NaN; public float inf = float.PositiveInfinity;
    public SkillStatus st = SkillStatus.Done;
    public AICandidate cand = new AICandidate();
    public AISkill skill = new AISkill();
    public Unity.Entities.World world = new Unity.Entities.World();
    public Unity.Entities.Entity ent = new Unity.Entities.Entity { Index = 7, Version = 2 };
    public Func<int> fn = () => 1;
    public object boxed = 5;
    public Node chain;
    public Dictionary<(Unity.Entities.Entity, int), long> byPlayer = new Dictionary<(Unity.Entities.Entity, int), long>();
    public HashSet<string> dupText = new HashSet<string>();
    public Dictionary<float, int> floatKeys = new Dictionary<float, int>();
}

static class FreezeCheck
{
    public static int Run()
    {
        int fail = 0;
        void Check(bool ok, string w) { Console.WriteLine((ok ? "  [OK] " : "  [FAIL] ") + w); if (!ok) fail++; }
        var goal = new AIGoal { hostOrders = new[] { 7 }, ordersBeforeTransfer = new[] { 8 } };
        string direct = AIWText.Of(goal);
        var captured = AIWText.Freeze(goal);
        goal.hostOrders[0] = 9;
        Check(direct == "{\"hostOrders\":[7]}" && AIWText.Of(captured) == direct,
            "B6 the direct and frozen goal preserve hostOrders and exclude ordersBeforeTransfer");
        var rnd = new System.Random(20261109);
        var b = new Bag();
        for (int i = 0; i < 300; i++) b.offers["candidate:" + rnd.Next(100000) + ":" + i] = (rnd.Next(-500, 500), rnd.Next(-500, 500));
        for (int i = 0; i < 40; i++) b.trail.Add(((float)rnd.NextDouble() * 100f, new float3((float)rnd.NextDouble(), -0f, 1e-7f * i)));
        for (int i = 0; i < 200; i++) b.seen.Add(new int2(rnd.Next(-50, 50), rnd.Next(-50, 50)));
        for (int i = 0; i < 5; i++) b.intervals[i] = new List<float> { 0.1f * i, 1f / 3f, -0f };
        foreach (var w in new[] { "b", "a", "가", "Z" }) b.sorted[w] = w.Length;
        b.q.Enqueue(4); b.q.Enqueue(-2);
        b.words.AddRange(new[] { "x\ny", "\"q\"", "\u0001", "한국어" });
        b.pair = new Pair { a = 1, b = 0.1f, s = "p" };
        b.mixed = new Mixed { a = 2, refs = new List<int> { 9, 8 } };
        var n1 = new Node { id = 1 }; var n2 = new Node { id = 2, next = n1 }; n1.next = n2; n1.kids.Add(n2); n2.kids.Add(n1);
        var deep = new Node { id = 10 }; var cur = deep;
        for (int i = 0; i < 9; i++) { cur.next = new Node { id = 11 + i }; cur = cur.next; }
        n1.kids.Add(deep);
        b.chain = n1;
        b.byPlayer[(new Unity.Entities.Entity { Index = 7, Version = 2 }, 3)] = 99; b.byPlayer[(new Unity.Entities.Entity { Index = 8, Version = 1 }, 4)] = 1;
        b.dupText.Add("same"); b.dupText.Add("other");
        b.floatKeys[0f] = 1; b.floatKeys[-0f] = 2; b.floatKeys[float.NaN] = 3;

        object[] values =
        {
            b, b.offers, b.trail, b.seen, b.intervals, b.sorted, b.q, b.words, b.arr, b.pair, b.mixed, b.f, b.nan, b.st,
            b.cand, b.skill, b.world, b.ent, b.fn, b.boxed, b.chain, deep, b.byPlayer, b.dupText, b.floatKeys,
            new List<Node> { n1, n1, n2 }, new Dictionary<string, Node> { ["a"] = n1, ["b"] = n1 }, (object)null, "text", 3.25f,
            new List<object> { 1, "s", null, new int2(1, 2), new List<int> { 1 } }, new Dictionary<int2, bool> { [new int2(1, 1)] = true },
            new AICandidate { kind = "mine", key = "mine:3,4", HeadItem = "CopperOre", hasTile = true, tile = new int2(3, 4) },
            new AICandidate { kind = "craft", key = "craft:Torch:v0", HeadItem = "Torch", targetLabel = "제작대" },
        };
        int same = 0;
        foreach (var v in values)
        {
            AIWText.Marks.Clear();
            string now = AIWText.Of(v);
            var m1 = new List<string>(AIWText.Marks);
            AIWText.Marks.Clear();
            var fz = AIWText.Freeze(v);
            var m2 = new List<string>(AIWText.Marks);
            string later = AIWText.Of(fz);
            bool ok = now == later && string.Join(",", m1) == string.Join(",", m2);
            if (ok) same++;
            else Check(false, "Of(Freeze(v)) == Of(v) for " + (v?.GetType().Name ?? "null") + ": " + Diff(now, later) + " marks " + string.Join(",", m1) + " / " + string.Join(",", m2));
        }
        Check(same == values.Length, "Of(Freeze(v)) == Of(v) for " + same + "/" + values.Length + " values (lists, sets, dictionaries, objects, cycles, deep, handles, choices, floats)");

        // the memory journal's entries: Entries(FreezeEntries(v)) == Entries(v) (each key and value written on its own, depth 0)
        var deepVals = new Dictionary<int, Node> { [1] = deep, [2] = n1, [3] = n1 };
        var setOfNodes = new HashSet<Node> { n1, deep };
        object[] mvals = { b.offers, b.seen, b.intervals, b.sorted, b.byPlayer, b.floatKeys, b.dupText, deepVals, setOfNodes, b.words, b.chain, 5, "s", null,
            new SortedDictionary<string, object>(StringComparer.Ordinal) { ["\"k\""] = deep, ["a"] = new List<int> { 1 } } };
        int msame = 0;
        foreach (var v in mvals)
        {
            var e1 = new List<KeyValuePair<string, string>>(); AIWText.Entries(v, e1);
            var e2 = new List<KeyValuePair<string, string>>(); AIWText.Entries(AIWText.FreezeEntries(v), e2);
            bool ok = e1.Count == e2.Count;
            for (int i = 0; ok && i < e1.Count; i++) ok = e1[i].Key == e2[i].Key && e1[i].Value == e2[i].Value;
            if (ok) msame++; else Check(false, "Entries(FreezeEntries(v)) == Entries(v) for " + (v?.GetType().Name ?? "null") + " (" + e1.Count + " / " + e2.Count + " entries)");
        }
        Check(msame == mvals.Length, "Entries(FreezeEntries(v)) == Entries(v) for " + msame + "/" + mvals.Length + " values (memory journal entries, deep values, cycles)");

        // a frozen copy does not follow later changes; Of on another thread gives the same text
        string before = AIWText.Of(b);
        var frozen = AIWText.Freeze(b);
        b.offers["late"] = (1, 1); b.trail.Clear(); b.seen.Add(new int2(999, 999)); b.intervals[0].Add(5f); b.words[0] = "changed";
        b.pair.a = 77; b.chain.name = "renamed"; b.mixed.refs.Add(1); b.sorted["new"] = 1; b.arr[0] = 42;
        Check(AIWText.Of(frozen) == before, "a frozen copy keeps the text of the freeze after the value changes");
        string other = null;
        var th = new System.Threading.Thread(() => other = AIWText.Of(frozen));
        th.Start(); th.Join();
        Check(other == before, "Of(frozen) on another thread gives the same text");

        // concurrent Of on two threads (the writer and the live window) over many frozen copies
        var copies = new List<object>(); var texts = new List<string>();
        for (int i = 0; i < 50; i++) { b.offers["k" + i] = (i, -i); b.words.Add("w" + i); texts.Add(AIWText.Of(b)); copies.Add(AIWText.Freeze(b)); }
        int bad = 0;
        var t2 = new System.Threading.Thread(() => { for (int r = 0; r < 3; r++) for (int i = 0; i < copies.Count; i++) if (AIWText.Of(copies[i]) != texts[i]) System.Threading.Interlocked.Increment(ref bad); });
        t2.Start();
        for (int r = 0; r < 3; r++) for (int i = 0; i < copies.Count; i++) if (AIWText.Of(copies[i]) != texts[i]) System.Threading.Interlocked.Increment(ref bad);
        t2.Join();
        Check(bad == 0, "Of on two threads at once over 50 frozen copies: " + bad + " different texts");

        // 2차 수정: an S field for the state journal, whole or split into entries (StateParts): its text is Of(v) for
        // every value, never cut at 32 KB (the live run cut _offerTiles in 121 of 169 scenes); a split value composes
        // from its entries to the same text; only a value over the hard cap is cut, and says so
        var bigOffers = new Dictionary<string, (int x, int y)>();
        for (int i = 0; i < 3000; i++) bigOffers["tile:" + rnd.Next(1000000) + ":" + i] = (rnd.Next(-500, 500), rnd.Next(-500, 500));
        var manyWords = new List<string>(); for (int i = 0; i < 60; i++) manyWords.Add("word " + i + " \"q\"");
        var fewLong = new List<string>(); for (int i = 0; i < 5; i++) fewLong.Add(new string((char)('가' + i), 10000));
        var bigBag = new Bag(); foreach (var kv in bigOffers) bigBag.offers[kv.Key] = kv.Value; bigBag.chain = n1; bigBag.dupText.Add("x");
        string longText = new string('x', 40000), hugeText = new string('y', AIWStateParts.HardCap + 10);
        var bigSet = new HashSet<int2>(); for (int i = 0; i < 500; i++) bigSet.Add(new int2(i, -i));
        object[] svals = { bigOffers, manyWords, fewLong, bigBag, bigSet, longText, b, b.offers, b.seen, b.words, b.dupText, b.floatKeys, b.chain, 5, "s", null };
        int ssame = 0, split = 0; bool bigWhole = false, cutSaid = false, longWhole = false;
        foreach (var v in svals)
        {
            string want = AIWText.Of(v);
            var entries = new List<KeyValuePair<string, string>>();
            string text = AIWText.StateParts(AIWText.Freeze(v), entries, out string marker, out bool cut);
            bool ok = text == want && !cut && (marker == null || AIWStateParts.Compose(marker, entries) == want);
            if (marker != null) split++;
            if (ReferenceEquals(v, bigOffers)) bigWhole = ok && marker == AIWStateParts.Dict && want.Length > AIWStateParts.BigText;
            if (ReferenceEquals(v, longText)) longWhole = ok && marker == null;
            if (ok) ssame++; else Check(false, "StateParts == Of(v) for " + (v?.GetType().Name ?? "null") + " (" + marker + ", cut " + cut + "): " + Diff(want, text ?? ""));
        }
        Check(ssame == svals.Length && split >= 4, "StateParts(Freeze(v)) == Of(v) for " + ssame + "/" + svals.Length + " values (" + split + " split: dictionary, set, list of long items, object; a list of 60 short items stays whole)");
        Check(bigWhole, "a 3000-entry dictionary (" + AIWText.Of(bigOffers).Length + " chars) is split by its entries and its whole text kept — never cut at 32 KB");
        Check(longWhole, "a 40000-character string stays one whole text (not cut, not split)");
        {
            var e = new List<KeyValuePair<string, string>>();
            string t = AIWText.StateParts(AIWText.Freeze(hugeText), e, out string mk, out bool cut);
            cutSaid = cut && mk == null && t.Length == AIWStateParts.HardCap;
        }
        Check(cutSaid, "a value over the hard cap is cut there and says so (truncated)");

        // the entry count of a HashSet (the old count read ICollection only and said 1)
        var hs = new HashSet<int2> { new int2(1, 1), new int2(2, 2), new int2(3, 3) };
        Check(AIWText.CountOf(hs) == 3 && AIWText.CountOf(new Dictionary<int, int> { [1] = 1, [2] = 2 }) == 2 && AIWText.CountOf(5) == 1,
            "CountOf: a HashSet of 3 is 3 (ICollection<T>), a dictionary of 2 is 2, a plain value 1");

        // S0 formal run: the compiled getters read what FieldInfo.GetValue reads, on the game's Mono (class and struct
        // fields, a private field of the runtime's List — its version —, a static field), and they are used after the check
        var gb = new Bag(); gb.words.Add("a"); gb.words.Add("b"); gb.pair = new Pair(); gb.mixed = new Mixed { a = 4, refs = new List<int> { 1 } };
        int gsame = 0, gfast = 0, gn = 0;
        foreach (var fi in typeof(Bag).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public))
        {
            gn++;
            var g = AIWText.GetterOf(fi);
            object a1 = g.Get(gb), a2 = g.Get(gb), want = fi.GetValue(gb);
            bool gok = fi.FieldType.IsValueType ? Equals(a1, want) && Equals(a2, want) : ReferenceEquals(a1, want) && ReferenceEquals(a2, want);
            if (gok) gsame++; else Check(false, "getter of Bag." + fi.Name + " reads " + a2 + ", GetValue " + want);
            if (g.Fast) gfast++;
        }
        var vf = typeof(List<string>).GetField("_version", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        int v0 = (int)AIWText.GetterOf(vf).Get(gb.words); gb.words.Add("c"); int v1 = (int)AIWText.GetterOf(vf).Get(gb.words);
        var sf = typeof(GetterStatic).GetField("Shared");
        GetterStatic.Shared = "s1"; object s1 = AIWText.GetterOf(sf).Get(null); GetterStatic.Shared = "s2"; object s2 = AIWText.GetterOf(sf).Get(null);
        var mf = typeof(Mixed).GetField("a"); object boxedMixed = gb.mixed;
        object ma = AIWText.GetterOf(mf).Get(boxedMixed), mb = AIWText.GetterOf(mf).Get(boxedMixed);
        Check(gsame == gn && gfast == gn && v0 == (int)vf.GetValue(gb.words) - 1 && v1 == (int)vf.GetValue(gb.words) && AIWText.GetterOf(vf).Fast
            && (string)s1 == "s1" && (string)s2 == "s2" && AIWText.GetterOf(sf).Fast && (int)ma == 4 && (int)mb == 4 && AIWText.GetterOf(mf).Fast,
            "compiled getters read what GetValue reads (" + gsame + "/" + gn + " Bag fields, " + gfast + " compiled; List._version; a static; a boxed struct's field)");
        bool threw = false; try { AIWText.GetterOf(typeof(Bag).GetField("f")).Get(new Node()); } catch { threw = true; }
        Check(threw, "a getter given an object of another type throws, as GetValue does (the caller leaves the field out)");
        return fail;
    }

    static string Diff(string a, string b)
    {
        int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
        string Cut(string s) => s.Length <= i ? "<end>" : s.Substring(i, Math.Min(60, s.Length - i));
        return "at " + i + ": [" + Cut(a) + "] vs [" + Cut(b) + "]";
    }
}
