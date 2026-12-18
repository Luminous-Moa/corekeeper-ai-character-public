// The W check list (scene replay 설계 3판 2.3 W 점검표, rule G of 3.4; S0w): every field of every per-character state
// class (the State class of each owner: AIBrain, AIMemory, AIVitals, …) and of the choice build (AIBrain.CandBuild) is
// in the Core table AIWFields with its kind — S (in the observation snapshot), M (in the memory journal), C1/C2/C3 (a
// cache between decisions: computed again / a calculation record / marked cache(X), 2.5) or X (not recorded, with
// the reason). A new field that is not in the table is reported here as a warning (사용자 결정 2026-11-09: it never
// fails the gates), so new state the scene does not keep is seen; a table line whose field is gone is reported too.
// The fields are found by parsing the sources (the game assembly cannot be loaded here): fields declared directly in a
// class named State or CandBuild, named "<outer class>.<class>.<field>".
//   dotnet run -c Release --project Tools/core-tests -- --list-fields     (prints the parsed fields with their type)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public static class WFieldsTests
{
    static string Scripts => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");

    public sealed class Field { public string Key, Type, File, What = "field"; }   // What: field / static / property

    /// <summary>Every field of the state classes (State, CandBuild) in the game sources (Core excluded).</summary>
    public static List<Field> Fields()
    {
        var all = new List<Field>();
        foreach (var f in Directory.GetFiles(Scripts, "*.cs", SearchOption.TopDirectoryOnly).OrderBy(x => x, StringComparer.Ordinal))
        {
            string code = File.ReadAllText(f).Replace("\r\n", "\n");
            all.AddRange(Parse(code, Path.GetFileName(f)));
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return all.Where(x => seen.Add(x.Key)).OrderBy(x => x.Key, StringComparer.Ordinal).ToList();
    }

    static readonly string[] StateClasses = { "State", "CandBuild" };

    /// <summary>The fields declared directly in a State / CandBuild class of one source file.</summary>
    public static List<Field> Parse(string code, string file)
    {
        var res = new List<Field>();
        var stack = new List<string>();   // class name, or "" for any other block
        var head = new StringBuilder();
        int i = 0, n = code.Length;
        while (i < n)
        {
            char c = code[i];
            // comments
            if (c == '/' && i + 1 < n && code[i + 1] == '/') { while (i < n && code[i] != '\n') i++; continue; }
            if (c == '/' && i + 1 < n && code[i + 1] == '*') { i += 2; while (i + 1 < n && !(code[i] == '*' && code[i + 1] == '/')) i++; i += 2; continue; }
            // string and char literals (their braces are not blocks)
            if (c == '"' || (c == '$' || c == '@') && i + 1 < n && (code[i + 1] == '"' || (code[i + 1] == '$' || code[i + 1] == '@') && i + 2 < n && code[i + 2] == '"'))
            {
                bool verb = false, interp = false;
                while (code[i] != '"') { if (code[i] == '@') verb = true; if (code[i] == '$') interp = true; i++; }
                i++;
                int depth = 0;
                while (i < n)
                {
                    char d = code[i];
                    if (interp && d == '{' && i + 1 < n && code[i + 1] == '{' && depth == 0) { i += 2; continue; }   // {{ is a brace character
                    if (interp && d == '}' && i + 1 < n && code[i + 1] == '}' && depth == 0) { i += 2; continue; }
                    if (verb) { if (d == '"' && i + 1 < n && code[i + 1] == '"') { i += 2; continue; } if (d == '"' && depth == 0) { i++; break; } }
                    else { if (d == '\\') { i += 2; continue; } if (d == '"' && depth == 0) { i++; break; } }
                    if (interp) { if (d == '{') depth++; else if (d == '}' && depth > 0) depth--; }
                    i++;
                }
                head.Append("\"\"");
                continue;
            }
            if (c == '\'') { i++; while (i < n && code[i] != '\'') { if (code[i] == '\\') i++; i++; } i++; head.Append("' '"); continue; }
            if (c == '{')
            {
                // S0 code review F7: an auto-property of a state class, or a static auto-property of any class ("{ get; set; }")
                if (stack.Count >= 1 && stack[stack.Count - 1] != "")
                {
                    var pm = Prop.Match(Regex.Replace(head.ToString(), @"\s+", " ").Trim());
                    int j = i + 1; while (j < n && char.IsWhiteSpace(code[j])) j++;
                    bool accessor = AutoAccessor.IsMatch(code.Substring(j, Math.Min(40, n - j)));   // an auto-property (get; set;), not a forwarder (get => S.x)
                    if (pm.Success && accessor)
                    {
                        bool isStatic = pm.Groups[1].Value.Contains("static");
                        string cls = stack[stack.Count - 1];
                        if (StateClasses.Contains(cls) && !isStatic)
                        {
                            string outer = "";
                            for (int k = stack.Count - 2; k >= 0; k--) if (stack[k] != "") { outer = stack[k]; break; }
                            res.Add(new Field { Key = outer + "." + cls + "." + pm.Groups[3].Value, Type = pm.Groups[2].Value, File = file, What = "property" });
                        }
                        else if (isStatic && !pm.Groups[1].Value.Contains("const")) res.Add(new Field { Key = cls + "." + pm.Groups[3].Value, Type = pm.Groups[2].Value, File = file, What = "static" });
                    }
                }
                var m = Regex.Match(head.ToString(), @"\b(?:class|struct)\s+(\w+)");
                bool isType = m.Success && !head.ToString().Contains("(") || m.Success && Regex.IsMatch(head.ToString(), @"\bclass\s+\w+\s*(:[^(]*)?$");
                stack.Add(isType ? m.Groups[1].Value : "");
                head.Clear(); i++; continue;
            }
            if (c == '}') { if (stack.Count > 0) stack.RemoveAt(stack.Count - 1); head.Clear(); i++; continue; }
            if (c == ';')
            {
                if (stack.Count >= 2 && StateClasses.Contains(stack[stack.Count - 1]))
                {
                    string outer = "";
                    for (int k = stack.Count - 2; k >= 0; k--) if (stack[k] != "") { outer = stack[k]; break; }
                    foreach (var fd in Declare(head.ToString()))
                        res.Add(new Field { Key = outer + "." + stack[stack.Count - 1] + "." + fd.name, Type = fd.type, File = file });
                }
                else if (stack.Count >= 1 && stack[stack.Count - 1] != "")
                {
                    // F7: a static field of any class that is neither readonly nor const (rule G covers the static state too)
                    foreach (var fd in Declare(head.ToString(), true))
                        res.Add(new Field { Key = stack[stack.Count - 1] + "." + fd.name, Type = fd.type, File = file, What = "static" });
                }
                head.Clear(); i++; continue;
            }
            head.Append(c);
            i++;
        }
        return res;
    }

    // "public readonly Dictionary<int2, X> a = new …(), b" → (type, a), (type, b); methods, properties, events: none
    static readonly Regex AutoAccessor = new Regex(@"^(?:(?:public|private|protected|internal)\s+)?(?:get|set|init)\s*;");
    static readonly Regex Prop = new Regex(@"^(?:\[[^\]]*\]\s*)*((?:(?:public|private|internal|protected|static|virtual|override|sealed|new|readonly|const)\s+)*)([\w<>\[\],\.\? ]+?)\s+(\w+)$");

    static IEnumerable<(string type, string name)> Declare(string decl, bool statics = false)
    {
        decl = Regex.Replace(decl, @"\s+", " ").Trim();
        if (decl.Length == 0 || decl.Contains("=>") || decl.StartsWith("using ", StringComparison.Ordinal)) yield break;
        decl = Regex.Replace(decl, @"\[[^\]]*\]\s*", m => m.Index == 0 ? "" : m.Value);   // a leading attribute
        // split at top-level commas and cut each initializer
        var parts = new List<string>(); int depth = 0; var cur = new StringBuilder();
        foreach (char c in decl)
        {
            if (c == '<' || c == '(' || c == '[' || c == '{') depth++;
            else if (c == '>' || c == ')' || c == ']' || c == '}') depth--;
            if (c == ',' && depth == 0) { parts.Add(cur.ToString()); cur.Clear(); continue; }
            cur.Append(c);
        }
        parts.Add(cur.ToString());
        string Lhs(string p)
        {
            int d = 0;
            for (int k = 0; k < p.Length; k++)
            {
                char c = p[k];
                if (c == '<' || c == '(' || c == '[') d++; else if (c == '>' || c == ')' || c == ']') d--;
                else if (c == '=' && d == 0 && (k + 1 >= p.Length || p[k + 1] != '=') && (k == 0 || p[k - 1] != '!' && p[k - 1] != '<' && p[k - 1] != '>')) return p.Substring(0, k).Trim();
            }
            return p.Trim();
        }
        string first = Lhs(parts[0]);
        string bare = first;
        for (string prev = null; prev != bare;) { prev = bare; bare = Regex.Replace(bare, @"<[^<>]*>", ""); }   // generic arguments (tuples inside) out
        for (string prev = null; prev != bare;) { prev = bare; bare = Regex.Replace(bare, @"^((?:(?:public|private|internal|protected|readonly|volatile|new)\s+)*)\((?:[^()]|\([^()]*\))*\)", "$1T"); }   // a tuple field type (including nested tuples)
        if (bare.Contains("(")) yield break;   // a method
        if (statics)
        {
            if (!Regex.IsMatch(first, @"\bstatic\b") || Regex.IsMatch(first, @"\b(const|readonly|event|delegate|extern|operator|implicit|explicit|using)\b")) yield break;
            first = Regex.Replace(first, @"\bstatic\s+", "");
        }
        else if (Regex.IsMatch(first, @"\b(const|static|event|delegate)\b")) yield break;   // not a per-instance field
        var mm = Regex.Match(first, @"^(?:(?:public|private|internal|protected|readonly|volatile|new)\s+)*(.+?)\s+(\w+)$");
        if (!mm.Success) yield break;
        string type = mm.Groups[1].Value.Trim();
        yield return (type, mm.Groups[2].Value);
        for (int k = 1; k < parts.Count; k++)
        {
            string nm = Lhs(parts[k]).Trim();
            if (Regex.IsMatch(nm, @"^\w+$")) yield return (type, nm);
        }
    }

    static bool StaticExists(string key)
    {
        var p = key.Split('.');
        if (p.Length != 2) return false;
        foreach (var f in Directory.GetFiles(Scripts, "*.cs", SearchOption.TopDirectoryOnly))
        {
            string code = File.ReadAllText(f);
            if (!Regex.IsMatch(code, @"\bclass\s+" + p[0] + @"\b")) continue;
            if (Regex.IsMatch(code, @"\bstatic\b[^;{}]*\b" + Regex.Escape(p[1]) + @"\s*(=|;|,|\{)")) return true;
        }
        return false;
    }

    public static int List()
    {
        foreach (var f in Fields()) Console.WriteLine(f.Key + "\t" + f.Type);
        return 0;
    }

    public static void Run()
    {
        var fields = Fields();
        var table = AIWFields.Parse();
        var keys = new HashSet<string>(fields.Select(f => f.Key), StringComparer.Ordinal);
        var missing = fields.Where(f => !table.ContainsKey(f.Key)).Select(f => f.Key).ToList();
        // a state field line must name a parsed field; a static line (2.5 caches, "owner.field") a static field of its owner's file
        var stale = table.Keys.Where(k => k.Split('.').Length == 3 ? !keys.Contains(k) : !StaticExists(k)).ToList();
        // 사용자 결정 2026-11-09: the W check list warns, it never fails the gates (no branch is blocked)
        Program.Warn(fields.Count > 300 && missing.Count == 0,
            $"RULE G: every per-character state / build field ({fields.Count}) is in the W check list (Core AIWFields){(missing.Count > 0 ? "; new: " + string.Join(", ", missing.Take(8)) : "")}");
        Program.Warn(stale.Count == 0, $"RULE G: the W check list names no field that is gone{(stale.Count > 0 ? ": " + string.Join(", ", stale.Take(8)) : "")}");
        var bad = table.Where(kv => kv.Value.Why.Trim().Length < 4).Select(kv => kv.Key).ToList();
        Program.Warn(bad.Count == 0, $"RULE G: every line says its W group or why it is not recorded{(bad.Count > 0 ? ": " + string.Join(", ", bad.Take(5)) : "")}");
        // F7: an X reason is one of the fixed words (a free text of four letters passed before)
        var badX = table.Values.Where(v => v.Kind == AIWFields.X && !AIWFields.XReasons.Any(w => v.Why.Contains(w))).Select(v => v.Key).ToList();
        Program.Warn(badX.Count == 0, $"RULE G: every X line gives its reason with a word of AIWFields.XReasons{(badX.Count > 0 ? ": " + string.Join(", ", badX.Take(5)) : "")}");
        // 안 쓰는 물건 정리 X0 (design 7-1-1 5): a 켬에서만(x) line names a known switch (one not known is never captured)
        var badOn = table.Values.Where(v => AIWFields.OnlyOnOf(v) != null && AIWFields.OnlyOnOf(v) != AIWFields.ChestSortCondition).Select(v => v.Key).ToList();
        Program.Warn(badOn.Count == 0, $"RULE G: every 켬에서만(x) line names a known switch ({AIWFields.ChestSortCondition}){(badOn.Count > 0 ? ": " + string.Join(", ", badOn.Take(5)) : "")}");
        int statics = fields.Count(f => f.What == "static"), props = fields.Count(f => f.What == "property");
        Program.Check(statics > 100, $"RULE G (F7): the static state of every game class is in the list too ({statics} static fields and auto-properties, {props} state auto-properties)");
        var counts = table.Values.GroupBy(v => v.Kind).OrderBy(g => g.Key).Select(g => g.Key + "=" + g.Count());
        Program.Check(table.Values.Any(v => v.Kind == "S") && table.Values.Any(v => v.Kind == "M") && table.Values.Any(v => v.Kind == "C2"),
            "RULE G: the list has snapshot (S), journal (M) and calculation-record (C2) fields: " + string.Join(" ", counts));
        // the parser sees what it should
        var t = Parse("class A { private sealed class State { public int a, b = 2; public readonly List<(int x, int y)> l = new List<(int, int)>(); public (string s, (int x, int y) g) nested; public string s = \"{\" ; int P => 1; public void M() { int z = 0; } public float q { get; set; } } static int n; static readonly int r = 1; const int c = 2; static int F => S.x; static int H { get => S.x; set => S.x = value; } static string L { get; private set; } static int G() { return 1; } }", "t.cs");
        Program.Check(string.Join(",", t.Select(x => x.Key)) == "A.State.a,A.State.b,A.State.l,A.State.nested,A.State.s,A.State.q,A.n,A.L",
            "RULE G: the field parser finds fields (several names, tuple types, nested tuples, a brace in a string), state auto-properties and mutable statics, and leaves methods, forwarding properties, readonly and const: " + string.Join(",", t.Select(x => x.Key)));

        // World-shared M fields: AIBase.WorldBaseCache and AIFarmPlotBook._book replace stale entries and unwrap cleanly
        Program.Check(table.TryGetValue("AIBase.WorldBaseCache", out var baseRow) && baseRow.Kind == AIWFields.M
            && table.TryGetValue("AIFarmPlotBook._book", out var plotRow) && plotRow.Kind == AIWFields.M
            && !table.ContainsKey("AIBase._bases") && !table.ContainsKey("AIBase._basesWorld") && !table.ContainsKey("AIBase._basesRetryAt")
            && !table.ContainsKey("AIFarm.State.plots")
            && !table.ContainsKey("AIPlanner.State.K3") && !table.ContainsKey("AIPlanner.State.HeldK3Source"),
            "SCENES W fields: AIBase.WorldBaseCache and AIFarmPlotBook._book are M fields and stale base/farm/K3 entries are removed");

        var baseSet = new AIWorldBaseSet();
        baseSet.SetMain(12, -4, 100L, "호스트");
        var baseCache = new AIWorldBaseCache((w, s) => baseSet, (w, set) => true, () => 1f, _ => { });
        bool beforeLoadNull = baseCache.LoadedSet == null;
        baseCache.Ensure("w1");
        bool afterLoadSame = ReferenceEquals(baseCache.LoadedSet, baseSet);
        var plots = new AIFarmPlots();
        plots.Note(new Unity.Mathematics.int2(3, 5), 200L);
        Program.Check(beforeLoadNull && afterLoadSame
            && plots.RawEntries != null && plots.RawEntries.Count == 1
            && plots.RawEntries.TryGetValue(new Unity.Mathematics.int2(3, 5), out var plot) && plot.Since == 200L,
            "SCENES unwrap data: AIWorldBaseCache.LoadedSet exposes only the loaded set and AIFarmPlots.RawEntries exposes plot entries");

        string wstate = File.ReadAllText(Path.Combine(Scripts, "AIWState.cs")).Replace("\r\n", "\n");
        int iFrozenUnwrap = wstate.IndexOf("if (UnwrapWorldField(d, out var unwrapped))", StringComparison.Ordinal);
        int iFrozenDict = wstate.IndexOf("if (d is IDictionary dict)", StringComparison.Ordinal);
        int iFresh = wstate.IndexOf("static object FreshStatic(Acc a, Entity player, object d)", StringComparison.Ordinal);
        int iFreshUnwrap = iFresh >= 0 ? wstate.IndexOf("if (UnwrapWorldField(d, out var unwrapped)) return Fz(a, unwrapped);", iFresh, StringComparison.Ordinal) : -1;
        int iFreshDict = iFresh >= 0 ? wstate.IndexOf("if (!(d is IDictionary dict)) return Fz(a, d);", iFresh, StringComparison.Ordinal) : -1;
        Program.Check(iFrozenUnwrap > 0 && iFrozenDict > iFrozenUnwrap
            && iFreshUnwrap > iFresh && iFreshDict > iFreshUnwrap
            && wstate.Contains("if (v is AIWorldBaseCache bc) { unwrapped = bc.LoadedSet; return true; }")
            && wstate.Contains("if (v is AIFarmPlots fp) { unwrapped = fp.RawEntries; return true; }")
            && wstate.Contains("if (t == typeof(AIWorldBaseCache)) return typeof(AIWorldBaseSet);"),
            "SCENES wiring: AIWState unwraps AIWorldBaseCache and AIFarmPlots before per-player IDictionary filtering in both Frozen and FreshStatic, and prewarms AIWorldBaseSet");
    }
}
