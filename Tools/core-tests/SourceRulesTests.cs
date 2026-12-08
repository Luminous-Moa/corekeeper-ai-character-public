// Scene replay source rules (설계 3판 3.4): A–G and I. 사용자 결정 2026-11-09 ("제작이 우선"): they WARN, they never fail
// the gates — no branch is blocked by them; the core-tests summary line counts the warnings ("scene rule warnings N") and
// each [WARN] line names what it found. The code as it is now is in machine-made allow lists
// (Tools/core-tests/allow/<rule>.txt). S0 code review F7: a list names each occurrence by the fingerprint of its line
// ("<path>\t<fingerprint>\t<excerpt>", the fingerprint a hash of the line with its spaces collapsed), not by a count per
// file, so removing one occurrence and adding another in the same file is reported, and so is editing an allowed line.
// Growth against the merge base (SCENE_RULES_BASE, default ai-character) is reported the same way.
// H (generation level, per area) starts when an area's Gen exists; J (a golden per function) is checked where a function
// moves (SceneWorldTests for the common controls).
//   dotnet run -c Release --project Tools/core-tests -- --write-allow    (rewrites the allow lists and allow/inventory.md)
// The rules (patterns are plain text matches on the source with comments removed):
//   A  new AICandidate only in AIChoiceFactory.cs (new choices: ChoiceFacts + Render), and a choice's kind changed
//      after it was made (x.kind = …: a copy of another helper's choice under another kind)        all game files
//   B  the Append lines of AIBrain.BuildInput (an input line added or changed inside an Append)  AIBrain.Loop.cs
//   C  direct ECS reads in the generation / input path (EntityManager, GetComponent…, SystemAPI, GetBuffer, HasComponent,
//      TryGetComponent, HasBuffer, Exists, GetSingleton, …Lookup, ToComponentDataArray, any em. call) and calls of the
//      ECS helpers from it (AIItems, AIVitals, AIBody, AIExperience, AIGoals, AITeammates, AIVision, AIObjects)
//   D  .desc = / .desc += and decisions that read the words (desc.Contains / StartsWith / IndexOf …, Regex on desc)
//   E  a choice's words copied into state or passed on (= x.desc, x.desc / x.targetLabel as an argument — Trim, Add,
//      Heals …, not a log — and in an interpolated text outside a log)                           all
//   F  number formats outside AIFmt ({x:F1}, {x:0.0}, {x:N1}, ToString("F…"/"N…"/"0.0"/"#.0")) all game files. Not
//      seen: a float interpolated without a format ($"{x}") — the type is unknown to a text match (S1/S3 move the
//      number texts into Core renderers, where rule I and AIFmt hold)
//   G  a new field of any per-character state (each owner's State) or the build (CandBuild) is in the W check list:
//      since S0w the Core table AIWFields with its kind (S / M / C1–C3 / X) and why (WFieldsTests)
//   I  Core determinism in Gen / Render / World files: no culture text compare, no Sort() without a comparer,
//      no transcendental functions (strict, no allow list); other Core files: allow-listed counts
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public static class SourceRulesTests
{
    static string Scripts => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
    static string AllowDir => Path.Combine(Repo.Root, "Tools", "core-tests", "allow");

    // the generation / input path files (8.2 owners K, A–E): rule C
    static readonly string[] GenPath =
    {
        "AIBrain.Candidates*.cs", "AIBrain.Loop*.cs", "AIBrain.Prep.cs", "AIBrain.Preparation.cs", "AIBrain.cs", "AITunnel.cs", "AITunnel.Batch.cs", "AITunnel.Job.cs", "AIObjects.cs",
        "AIApproach.cs", "AIActions.cs", "AICombatOptions.cs", "AICombat.cs", "AIGathering.cs", "AITravel.cs", "AIExpedition.cs", "AIPlaces.cs",
        "AILife.cs", "AIInventoryMenu.cs", "AIInventory.cs", "AISmelt.cs", "AICraft.cs", "AICook.cs", "AIFarm.cs", "AIBase.cs",
        "AIBed.cs", "AIGrave.cs", "AIPlace.cs", "AIMaintenance.cs", "AIEdge*.cs",
    };

    sealed class Rule
    {
        public string Name, What;
        public Func<string, bool> Applies;                 // relative path → rule applies
        public Func<string, string, List<string>> Hits;    // (relative path, code without comments) → each occurrence's line
        public int Count(string rel, string code) => Hits(rel, code).Count;
    }

    static readonly Regex NewCand = new Regex(@"new\s+AICandidate\b(?!Assembler)");
    static readonly Regex KindWrite = new Regex(@"\.kind\s*=(?!=)");
    static readonly Regex EcsRead = new Regex(@"\bEntityManager\b|\bGetComponent(Data|Object)?\s*<|\bSystemAPI\.|\bGetBuffer\s*<|\bHasComponent\s*<|\bGetComponentLookup\s*<|\bTryGetComponent\b|\bHasBuffer\s*<|\bExists\s*\(|\bGetSingleton\w*\s*<|\b\w*Lookup\s*<|\bToComponentDataArray\b|\bem\s*\.\s*\w+");   // re-check N6c: "em .X()" too
    static readonly Regex HelperCall = new Regex(@"\b(AIItems|AIVitals|AIBody|AIExperience|AIGoals|AITeammates|AIVision|AIObjects)\.\w+\s*\(");
    static readonly Regex DescWrite = new Regex(@"\.desc\s*(\+=|=(?!=))");
    static readonly Regex DescRead = new Regex(@"\bdesc\s*(\?\.|\.)\s*(Contains|StartsWith|EndsWith|IndexOf|LastIndexOf|Equals)\s*\(|\bdesc\s*==\s*""|\bRegex\.\w+\s*\([^;]*\.desc\b");
    static readonly Regex DescCopy = new Regex(@"(?<![=!<>])=\s*[\w\.\?\[\]]*\.(desc|targetLabel)\b(?!\s*=)");
    static readonly Regex DescArg = new Regex(@"\b(\w+)\s*\(\s*[^;()]*?\b\w+\??\.(desc|targetLabel)\b");
    static readonly Regex DescInterp = new Regex(@"\$@?""[^""\n]*\{[^}\n]*\b\w+\??\.(desc|targetLabel)\b");
    static readonly HashSet<string> NotACopy = new HashSet<string>(StringComparer.Ordinal) { "Log", "LogError", "LogWarning", "Append", "AppendLine", "Str", "WriteLine", "Trace" };
    static readonly Regex FloatFmt = new Regex(@"\{[^{}""]*:(F|N|P|E)\d*\}|\{[^{}""]*:[0#][0#.,]*\}|ToString\(\s*""(F|N|P|E)\d*""|ToString\(\s*""[0#][0#.,]*""");

    /// <summary>The line of each match (spaces collapsed): what an allow list entry fingerprints.</summary>
    static List<string> Lines(string code, IEnumerable<Match> ms)
    {
        var l = new List<string>();
        foreach (var m in ms)
        {
            int a = code.LastIndexOf('\n', Math.Max(0, m.Index - 1)) + 1, b = code.IndexOf('\n', m.Index);
            if (b < 0) b = code.Length;
            l.Add(Regex.Replace(code.Substring(a, b - a).Trim(), @"\s+", " "));
        }
        return l;
    }
    static List<string> Lines(string code, Regex re) => Lines(code, re.Matches(code).Cast<Match>());
    static List<string> Lines(string code, params Regex[] res) { var l = new List<string>(); foreach (var re in res) l.AddRange(Lines(code, re)); return l; }

    static string Fingerprint(string line)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
            return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(line)).Take(8).Select(b => b.ToString("x2")));
    }

    static List<string> DescPassed(string code)
    {
        var ms = new List<Match>();
        foreach (Match m in DescArg.Matches(code)) if (!NotACopy.Contains(m.Groups[1].Value)) ms.Add(m);
        foreach (Match m in DescInterp.Matches(code))
        {
            int a = code.LastIndexOf('\n', Math.Max(0, m.Index - 1)) + 1, b = code.IndexOf('\n', m.Index); if (b < 0) b = code.Length;
            string line = code.Substring(a, b - a);
            if (!Regex.IsMatch(line, @"\bLog(Error|Warning)?\s*\(")) ms.Add(m);
        }
        var l = Lines(code, ms);
        l.AddRange(Lines(code, DescCopy));
        return l;
    }
    static readonly Regex CultureCmp = new Regex(@"string\.Compare\s*\((?![^;]*Ordinal)|\.CompareTo\s*\(\s*\w+\s*\)\s*(?=[;)])(?<=\.\w+\.CompareTo\(\w+\))|StringComparison\.(CurrentCulture|InvariantCulture)|\.(StartsWith|EndsWith|IndexOf)\s*\(\s*""[^""]*""\s*\)|\.Sort\s*\(\s*\)|OrderBy\s*\(|\b(Math|math)\.(Sin|Cos|Tan|Asin|Acos|Atan|Atan2|Exp|Log|Log10|Pow|sin|cos|tan|asin|acos|atan|atan2|exp|log|log10|pow)\s*\(");

    static List<Rule> Rules()
    {
        bool Game(string rel) => true;
        // re-check N6b: a game file that was not there when the lists were written (allow/files.txt) is in the
        // generation path until it is listed: a new helper file's ECS reads are seen
        var known = KnownFiles();
        bool InGenPath(string rel) => !rel.Contains("/") && (GenPath.Any(p => Wild(p, Path.GetFileName(rel))) || known != null && !known.Contains(rel));
        bool CoreNonGen(string rel) => rel.StartsWith("Core/", StringComparison.Ordinal) && !IsGenCore(rel);
        return new List<Rule>
        {
            new Rule { Name = "A", What = "new AICandidate outside AIChoiceFactory, a choice's kind changed after it was made", Applies = rel => rel != "AIChoiceFactory.cs", Hits = (rel, code) => Lines(code, NewCand, KindWrite) },
            new Rule { Name = "B", What = "the Append lines of AIBrain.BuildInput", Applies = rel => rel == "AIBrain.Loop.Input.cs", Hits = (rel, code) => { string m = Method(code, "private static string BuildInput("); return Lines(m, new Regex(@"\.Append(Line)?\s*\(")); } },
            new Rule { Name = "C", What = "direct ECS reads and ECS helper calls in the generation / input path", Applies = InGenPath, Hits = (rel, code) => Lines(code, EcsRead, HelperCall) },
            new Rule { Name = "D", What = ".desc writes and decisions on the words", Applies = Game, Hits = (rel, code) => Lines(code, DescWrite, DescRead) },
            new Rule { Name = "E", What = "a choice's words copied into state or passed on", Applies = Game, Hits = (rel, code) => DescPassed(code) },
            new Rule { Name = "F", What = "number formats outside AIFmt", Applies = rel => rel != "Core/AIFmt.cs" && rel != "Core/AIFmtProbe.cs", Hits = (rel, code) => Lines(code, FloatFmt) },
            new Rule { Name = "I", What = "Core determinism (culture compare, Sort(), OrderBy, transcendental)", Applies = CoreNonGen, Hits = (rel, code) => Lines(code, CultureCmp) },
        };
    }

    /// <summary>The game files (outside Core) when the lists were last written (allow/files.txt); null before it exists.</summary>
    static HashSet<string> KnownFiles()
    {
        string p = Path.Combine(AllowDir, "files.txt");
        if (!File.Exists(p)) return null;
        return new HashSet<string>(File.ReadAllLines(p).Where(l => l.Length > 0 && l[0] != '#'), StringComparer.Ordinal);
    }

    static bool IsGenCore(string rel)
    {
        string n = Path.GetFileName(rel);
        return rel.StartsWith("Core/", StringComparison.Ordinal) && (n.StartsWith("AIGen", StringComparison.Ordinal) || n.StartsWith("AIRender", StringComparison.Ordinal) || n.StartsWith("AIWorld", StringComparison.Ordinal));
    }

    static bool Wild(string pattern, string name)
    {
        if (!pattern.Contains("*")) return pattern == name;
        string[] p = pattern.Split('*');
        return name.StartsWith(p[0], StringComparison.Ordinal) && name.EndsWith(p[1], StringComparison.Ordinal);
    }

    static string Method(string code, string head)
    {
        int a = code.IndexOf(head, StringComparison.Ordinal);
        if (a < 0) return "";
        int open = code.IndexOf('{', a), depth = 0, i = open;
        for (; i < code.Length; i++) { if (code[i] == '{') depth++; else if (code[i] == '}' && --depth == 0) break; }
        return code.Substring(a, i - a + 1);
    }

    /// <summary>The source with // and /* */ comments removed (strings kept; a // inside a string literal is rare here and only over-counts).</summary>
    static string NoComments(string s)
    {
        var sb = new StringBuilder(s.Length);
        bool str = false, verb = false, chr = false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (str)
            {
                sb.Append(c);
                if (verb) { if (c == '"' && i + 1 < s.Length && s[i + 1] == '"') { sb.Append('"'); i++; } else if (c == '"') str = false; }
                else if (c == '\\' && i + 1 < s.Length) { sb.Append(s[++i]); }
                else if (c == '"') str = false;
                continue;
            }
            if (chr) { sb.Append(c); if (c == '\\' && i + 1 < s.Length) sb.Append(s[++i]); else if (c == '\'') chr = false; continue; }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; sb.Append('\n'); continue; }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '*') { i += 2; while (i + 1 < s.Length && !(s[i] == '*' && s[i + 1] == '/')) i++; i++; continue; }
            if (c == '"') { str = true; verb = i > 0 && (s[i - 1] == '@' || (s[i - 1] == '$' && i > 1 && s[i - 2] == '@')); }
            else if (c == '\'') chr = true;
            sb.Append(c);
        }
        return sb.ToString();
    }

    static SortedDictionary<string, string> Sources()
    {
        var d = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var f in Directory.GetFiles(Scripts, "*.cs", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(Scripts, f).Replace('\\', '/');
            d[rel] = NoComments(File.ReadAllText(f).Replace("\r\n", "\n"));
        }
        return d;
    }

    /// <summary>An allow list: "path\tfingerprint" → how many occurrences of that line are allowed.</summary>
    static Dictionary<string, int> ParseAllow(IEnumerable<string> lines)
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var t = line.Split('\t');
            if (t.Length < 2) continue;
            string k = t[0] + "\t" + t[1];
            d.TryGetValue(k, out int n); d[k] = n + 1;
        }
        return d;
    }
    static Dictionary<string, int> ReadAllow(string rule)
    {
        string p = Path.Combine(AllowDir, rule + ".txt");
        return File.Exists(p) ? ParseAllow(File.ReadAllLines(p)) : new Dictionary<string, int>(StringComparer.Ordinal);
    }

    public static int WriteAllow()
    {
        Directory.CreateDirectory(AllowDir);
        var src = Sources();
        // N6b: the game files now (a later new file falls under rule C until the lists are written again)
        File.WriteAllText(Path.Combine(AllowDir, "files.txt"), "# game files (outside Core) when the allow lists were written; a file not here is under rule C\n"
            + string.Join("\n", src.Keys.Where(k => !k.Contains("/"))) + "\n");
        foreach (var r in Rules())
        {
            var sb = new StringBuilder($"# rule {r.Name}: {r.What} — machine-made by core-tests --write-allow (scene replay 3.4, S0 code review F7): one line per allowed occurrence, path TAB fingerprint of its line TAB the line; the list may only shrink against the merge base\n");
            foreach (var kv in src)
            {
                if (!r.Applies(kv.Key)) continue;
                var hits = r.Hits(kv.Key, kv.Value);
                hits.Sort(StringComparer.Ordinal);
                foreach (var h in hits) sb.Append(kv.Key).Append('\t').Append(Fingerprint(h)).Append('\t').Append(h.Length > 100 ? h.Substring(0, 100) : h).Append('\n');
            }
            File.WriteAllText(Path.Combine(AllowDir, r.Name + ".txt"), sb.ToString());
        }
        // G (S0w): the W check list is the Core table AIWFields (WFieldsTests); its lines are written by hand, not here
        File.WriteAllText(Path.Combine(AllowDir, "inventory.md"), Inventory(src));
        Console.WriteLine("allow lists written: " + AllowDir);
        return 0;
    }

    public static void Run()
    {
        var src = Sources();
        foreach (var r in Rules())
        {
            var allow = ReadAllow(r.Name);
            var left = new Dictionary<string, int>(allow, StringComparer.Ordinal);
            var over = new List<string>(); int total = 0;
            foreach (var kv in src)
            {
                if (!r.Applies(kv.Key)) continue;
                foreach (var h in r.Hits(kv.Key, kv.Value))
                {
                    total++;
                    string k = kv.Key + "\t" + Fingerprint(h);
                    if (left.TryGetValue(k, out int n) && n > 0) left[k] = n - 1;
                    else over.Add(kv.Key + ": " + (h.Length > 80 ? h.Substring(0, 80) : h));
                }
            }
            int unused = left.Values.Sum();
            // 사용자 결정 2026-11-09: a warning, not a failure (the rules do not block other branches); re-check N6a: allowed
            // lines no longer there are named too (a stale entry would let the same line back in)
            Program.Warn(over.Count == 0 && unused == 0, $"RULE {r.Name} ({r.What}): no new or changed occurrence (now {total}; new or changed {over.Count}; allowed lines no longer there {unused}){(over.Count > 0 ? " NEW: " + string.Join(" | ", over.Take(4)) : "")}{(unused > 0 ? " (run --write-allow to drop them)" : "")}");
        }
        Growth();
        // I strict: the Core files of generation, rendering and the window (a warning like the rules above)
        var strict = src.Where(kv => IsGenCore(kv.Key)).Select(kv => (kv.Key, n: CultureCmp.Matches(kv.Value).Count)).Where(x => x.n > 0).ToList();
        Program.Warn(src.Keys.Count(IsGenCore) >= 5 && strict.Count == 0,
            $"RULE I (strict): Core Gen / Render / World files use ordinal text, comparers and no transcendental functions{(strict.Count > 0 ? ": " + string.Join(", ", strict) : "")}");
        // G: every field of the per-character state and the build is in the Core W check list (AIWFields; S0w): WFieldsTests
        // the rules see what they should (a broken pattern would allow everything)
        Program.Check(NewCand.IsMatch("x = new AICandidate { kind = \"a\" }") && !NewCand.IsMatch("new AICandidateAssembler()")
            && DescWrite.IsMatch("c.desc += x;") && DescWrite.IsMatch("c.desc = y;") && !DescWrite.IsMatch("c.desc == y")
            && DescRead.IsMatch("if (c.desc.Contains(\"x\"))") && DescCopy.IsMatch("S._held = c.desc;") && !DescCopy.IsMatch("c.desc = y;")
            && FloatFmt.IsMatch("$\"{ran:F1}초\"") && FloatFmt.IsMatch("x.ToString(\"F2\")") && !FloatFmt.IsMatch("AIFmt.F(x, 1)")
            && EcsRead.IsMatch("server.EntityManager.GetComponentData<X>(e)") && CultureCmp.IsMatch("keys.Sort();") && CultureCmp.IsMatch("math.sin(a)")
            // F7: the ways the first patterns missed
            && EcsRead.IsMatch("em.TryGetComponent<X>(e, out var x)") && EcsRead.IsMatch("em.HasBuffer<B>(e)") && EcsRead.IsMatch("if (em.Exists(e))") && EcsRead.IsMatch("q.GetSingleton<T>()")
            && EcsRead.IsMatch("GetBufferLookup<B>()") && EcsRead.IsMatch("em .CompleteAllTrackedJobs()") && HelperCall.IsMatch("AIVitals.HpChange(1.5f, now)") && KindWrite.IsMatch("c2.kind = \"x\";") && !KindWrite.IsMatch("c.kind == \"x\"")
            && DescPassed("string who = Trim(c.desc, 24);").Count == 1 && DescPassed("S._list.Add(c.desc);").Count == 1 && DescPassed("S._x = $\"{c.desc}\";").Count == 1
            && DescPassed("AIPlayerSpikeMod.Log($\"chose {c.desc}\");").Count == 0 && DescRead.IsMatch("Regex.IsMatch(c.desc, \"a\")") && DescPassed("AIChoiceTails.Heals(c.desc)").Count == 1
            && FloatFmt.IsMatch("$\"{hp:0.0}\"") && FloatFmt.IsMatch("x.ToString(\"N1\")") && FloatFmt.IsMatch("$\"{d:N1}\"")
            && CultureCmp.IsMatch("s.StartsWith(\"a\")") && !CultureCmp.IsMatch("s.StartsWith(\"a\", StringComparison.Ordinal)") && !CultureCmp.IsMatch("l.Sort(StringComparer.Ordinal);"),
            "RULE patterns: each rule's pattern finds its case and leaves the allowed form");
        Program.Check(File.Exists(Path.Combine(AllowDir, "inventory.md")), "RULE inventory: the machine list (allow/inventory.md) is there");
        // F7: one occurrence removed and another added in the same file is new (a count per file passed it)
        var a = ParseAllow(new[] { "x.cs\t" + Fingerprint("c.desc = \"a\";") });
        Program.Check(a.ContainsKey("x.cs\t" + Fingerprint("c.desc = \"a\";")) && !a.ContainsKey("x.cs\t" + Fingerprint("c.desc = \"b\";")),
            "RULE fingerprints: an allowed line is known by its text; another line in its place is new");
        var before = ParseAllow(new[] { "x.cs\taaaaaaaaaaaaaaaa\tl1", "x.cs\tbbbbbbbbbbbbbbbb\tl2" });
        Program.Check(Grown(before, ParseAllow(new[] { "x.cs\taaaaaaaaaaaaaaaa\tl1" })).Count == 0
            && Grown(before, ParseAllow(new[] { "x.cs\taaaaaaaaaaaaaaaa\tl1", "x.cs\tcccccccccccccccc\tl3" })).Count == 1
            && Grown(before, ParseAllow(new[] { "x.cs\taaaaaaaaaaaaaaaa\tl1", "x.cs\taaaaaaaaaaaaaaaa\tl1" })).Count == 1,
            "RULE growth: a list that only shrank passes; a new line or one more of an allowed line is growth (--write-allow cannot raise the base silently)");
    }

    // F7: the allow lists may only shrink against the merge base
    static void Growth()
    {
        string baseRef = Environment.GetEnvironmentVariable("SCENE_RULES_BASE");
        if (string.IsNullOrEmpty(baseRef)) baseRef = "ai-character";
        string mb = Git("merge-base HEAD " + baseRef).Trim();
        if (mb == "") { Program.Warn(false, $"RULE growth: no merge base with {baseRef} here (not checked)"); return; }   // re-check N6d: said, not passed silently
        var grown = new List<string>(); int compared = 0;
        foreach (var r in Rules())
        {
            string old = Git($"show {mb}:Tools/core-tests/allow/{r.Name}.txt");
            if (old == "" || !old.Contains("\t")) continue;
            var oldAllow = ParseAllow(old.Replace("\r\n", "\n").Split('\n'));
            if (oldAllow.Keys.Any(k => k.Split('\t')[1].Length != 16)) continue;   // a list from before fingerprints: compared from the next base on
            compared++;
            foreach (var g in Grown(oldAllow, ReadAllow(r.Name))) grown.Add(r.Name + " " + g);
        }
        // a warning (사용자 결정 2026-11-09); re-check N6d: a base with no list to compare says so
        Program.Warn(grown.Count == 0 && compared > 0,
            $"RULE growth: the allow lists did not grow against {baseRef} ({mb.Substring(0, Math.Min(8, mb.Length))}; lists compared {compared}{(compared == 0 ? ", none at the base: not checked" : "")}){(grown.Count > 0 ? " — GREW: " + string.Join(", ", grown.Take(5)) : "")}");
    }

    /// <summary>The entries of now an older list did not allow (as many times).</summary>
    static List<string> Grown(Dictionary<string, int> old, Dictionary<string, int> now)
    {
        var l = new List<string>();
        foreach (var kv in now) { old.TryGetValue(kv.Key, out int n); if (kv.Value > n) l.Add(kv.Key.Replace('\t', ' ')); }
        return l;
    }

    static string Git(string args)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("git", args) { WorkingDirectory = Repo.Root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = Encoding.UTF8 };
            using (var pr = System.Diagnostics.Process.Start(psi))
            {
                string o = pr.StandardOutput.ReadToEnd();
                pr.WaitForExit(20000);
                return pr.ExitCode == 0 ? o : "";
            }
        }
        catch { return ""; }
    }

    // ---- 8.3-10: the machine list (숫자·시간 형식, 생성 지점, Finish(, 계기, ECS 직접 읽기, 정적 상태, 캐시 후보)
    static string Inventory(SortedDictionary<string, string> src)
    {
        var sb = new StringBuilder();
        sb.Append("# 기계 목록 (scene replay 설계 3판 8.3-10)\n\n");
        sb.Append("core-tests --write-allow가 만든다. 주석을 뺀 소스의 글자 일치로 센다(대략치, 줄 번호는 주석 포함 원문 기준).\n\n");
        void Count(string title, Regex re, Func<string, bool> files, bool lines)
        {
            int total = 0; var rows = new List<string>();
            foreach (var kv in src)
            {
                if (!files(kv.Key)) continue;
                string raw = File.ReadAllText(Path.Combine(Scripts, kv.Key)).Replace("\r\n", "\n");
                int n = re.Matches(kv.Value).Count;
                if (n == 0) continue;
                total += n;
                string at = "";
                if (lines)
                {
                    var ls = new List<int>(); var rl = raw.Split('\n');
                    for (int i = 0; i < rl.Length; i++) { string t = rl[i].TrimStart(); if (!t.StartsWith("//", StringComparison.Ordinal) && re.IsMatch(rl[i])) ls.Add(i + 1); }
                    at = " — " + string.Join(", ", ls);
                }
                rows.Add($"| `{kv.Key}` | {n}{at} |");
            }
            sb.Append($"## {title} (합계 {total})\n\n| 파일 | 수{(lines ? " — 줄" : "")} |\n|---|---|\n");
            foreach (var r in rows) sb.Append(r).Append('\n');
            sb.Append('\n');
        }
        bool All(string rel) => true;
        Count("생성 지점: new AICandidate", NewCand, All, true);
        Count("숫자 형식: {x:F…}, ToString(\"F…\")", FloatFmt, All, false);
        Count("시간 문구: 초 전·초째·초 뒤·초 남·초 동안", new Regex(@"초 (전|뒤|남|동안)|초째"), All, false);
        Count("기술 결과 문장: Finish(", new Regex(@"\bFinish\s*\("), All, true);
        Count("계기: _needReason = (판단을 부르는 이유 문장)", new Regex(@"_needReason\s*=(?!=)"), All, true);
        Count("ECS 직접 읽기 (생성·입력 경로 밖 포함)", EcsRead, All, false);
        Count("선택지 문구 쓰기·문구로 판단: .desc =, desc.Contains…", new Regex(DescWrite + "|" + DescRead), All, false);
        Count("정적 상태(바뀌는 static 필드)", new Regex(@"^\s*(?:(?:public|private|internal)\s+)?static\s+(?!readonly|class|void|bool\s+\w+\s*\(|string\s+\w+\s*\(|int\s+\w+\s*\(|float\s+\w+\s*\(|IEnumerable|List<\w+>\s+\w+\s*\(|partial|extern|implicit|explicit|\w+\s+operator)[\w<>\[\],\. \?]+\s+\w+\s*(=[^>]|;)", RegexOptions.Multiline), rel => !rel.StartsWith("Core/", StringComparison.Ordinal), false);
        Count("캐시 후보(시각·캐시·기억 이름의 필드)", new Regex(@"\b_\w*(Cache|cache|Plans|plans|frontier|Frontier|LastAt|At|Until|Seen|seen|refused|stuck)\w*\s*(=|;)"), rel => !rel.StartsWith("Core/", StringComparison.Ordinal), false);
        return sb.ToString();
    }
}
