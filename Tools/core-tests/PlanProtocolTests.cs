// S1: AIPlanProtocol.Read against Tools/ai-bridge/test/fixtures/plan/cases.expect.json (refactor plan 2-계획.md S1).
// Each case: the new reader must give exactly `expect`; the old hand reader (a copy of AIPlanner.Field/ObjectAt/ToInt
// at 3c3adbe, LegacyPlanReader below) must give the same values when the case says legacy "same", and must differ when
// it says escape / nested / malformed / unreachable. The differences are printed as a table (for the step report).
// Fixtures are read with System.Text.Json (not ExpJson, which is under test).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

public static class PlanProtocolTests
{
    public static readonly List<string> DiffTable = new List<string>();

    public static void Run()
    {
        string file = Path.Combine(Repo.Root, "Tools", "ai-bridge", "test", "fixtures", "plan", "cases.expect.json");
        Program.Check(File.Exists(file), "fixtures/plan/cases.expect.json exists");
        if (!File.Exists(file)) return;
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        int n = 0; var byCat = new Dictionary<string, int>();
        foreach (var c in doc.RootElement.GetProperty("cases").EnumerateArray())
        {
            n++;
            string name = c.GetProperty("name").GetString(), legacy = c.GetProperty("legacy").GetString();
            int status = c.GetProperty("status").GetInt32();
            string body = c.GetProperty("body").GetString();
            byCat.TryGetValue(legacy, out int k); byCat[legacy] = k + 1;
            var got = Flat(AIPlanProtocol.Read(body));
            var want = FlatExpect(c.GetProperty("expect"));
            var bad = new List<string>();
            foreach (var kv in want) if (!got.TryGetValue(kv.Key, out var g) || g != kv.Value) bad.Add($"{kv.Key}: want {Show(kv.Value)} got {Show(g)}");
            Program.Check(bad.Count == 0, $"{name}: reads as expected{(bad.Count > 0 ? " — " + string.Join("; ", bad) : "")}");

            var old = LegacyPlanReader.Read(body);
            bool applies = status == 200 && (IsNone(got["ErrorRaw"]) || IsNone(old["ErrorRaw"]));
            var diffs = new List<string>();
            foreach (var kv in got)
            {
                if (kv.Key.StartsWith("Answer") && !applies) continue;
                if (kv.Key == "Parsed") continue;   // the old reader had no such flag
                old.TryGetValue(kv.Key, out var o);
                if (o != kv.Value) diffs.Add($"{kv.Key} {Show(o)} -> {Show(kv.Value)}");
            }
            if (legacy == "same") Program.Check(diffs.Count == 0, $"{name}: same as the old reader{(diffs.Count > 0 ? " — " + string.Join("; ", diffs) : "")}");
            else
            {
                Program.Check(diffs.Count > 0, $"{name}: differs from the old reader ({legacy})");
                DiffTable.Add($"| {name} | {legacy} | {string.Join("; ", diffs).Replace("|", "\\|")} |");
            }
        }
        Program.Check(n >= 30, $"{n} cases");
        Console.WriteLine("  cases by legacy class: " + string.Join(", ", ByKey(byCat)));
        Console.WriteLine("  differences from the old reader:");
        Console.WriteLine("  | case | class | field old -> new |");
        foreach (var l in DiffTable) Console.WriteLine("  " + l);
        // 2026-11-08: the valuable-kind field (booleans only; a non-object is absent)
        var v = AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"keep\",\"valuable\":{\"CopperOre\":false,\"TinOre\":true,\"Bad\":\"yes\"}}}").Answer;
        var none = AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"keep\",\"valuable\":[1]}}").Answer;
        Program.Check(v?.Valuable != null && v.Valuable.Count == 2 && v.Valuable["CopperOre"] == false && v.Valuable["TinOre"] && none?.Valuable == null,
            "plan answer reads boolean valuable-kind changes only");
        // the deep thought's angle for exploring: the value, null, none, no "deep"
        int? Angle(string deep) => AIPlanProtocol.Read("{\"ok\":true" + deep + "}").Deep?.Angle;
        var set = AIPlanProtocol.Read("{\"ok\":true,\"deep\":{\"on\":false,\"explore_angle\":{\"v\":90,\"at\":1798178400123}}}").Deep;
        Program.Check(set.Angle == 90 && set.AngleAt == 1798178400123L && Angle(",\"deep\":{\"on\":true,\"explore_angle\":{\"v\":0,\"at\":1}}") == 0 && Angle(",\"deep\":{\"on\":true,\"explore_angle\":{\"v\":null,\"at\":1}}") == null
            && Angle(",\"deep\":{\"on\":true}") == null && Angle(",\"deep\":{\"on\":true,\"explore_angle\":{\"v\":360,\"at\":1}}") == null && Angle(",\"deep\":{\"on\":true,\"explore_angle\":{\"v\":\"90\",\"at\":1}}") == null
            && AIPlanProtocol.Read("{\"ok\":true}").Deep == null, "deep.explore_angle: 0-359, also while the deep thought is not ready; null, none or another value is no angle; without \"deep\" nothing is said");
        // 기억 SQLite B10: memdb_note read (top level only); a key the reader does not know is dropped, the rest read as before
        var mn = AIPlanProtocol.Read("{\"ok\":true,\"error\":null,\"answer\":{\"decision\":\"hold\",\"memdb_note\":\"in the answer\"},\"memdb_future\":{\"x\":[1,2]},\"memdb_note\":\"[기억] Claude: 기억 DB 읽기 돌아옴\",\"recall_summary\":\"about o:3050(1)\"}");
        var mn0 = AIPlanProtocol.Read("{\"ok\":true,\"error\":null,\"answer\":{\"decision\":\"hold\"},\"recall_summary\":\"\"}");
        Program.Check(mn.MemDbNoteRaw == "[기억] Claude: 기억 DB 읽기 돌아옴" && mn.RecallSummaryRaw == "about o:3050(1)" && mn.Answer?.Decision == "hold" && mn.ErrorRaw == "null" && mn0.MemDbNoteRaw == null,
            "B10: memdb_note read from the top level (not the answer's), an unknown key dropped, recall_summary after it read as before; none: null");
        // 문구 BC L20: shape_dropped (the bridge's drops of bad avoid / extra / step parts) read from the top level; none: null; the
        // planner adds it to the next report's last_answer_rejected (AIPlanner.ShapeDroppedNote, before the answer's own notes)
        var sd = AIPlanProtocol.Read("{\"ok\":true,\"error\":null,\"answer\":{\"decision\":\"keep\",\"shape_dropped\":\"in the answer\"},\"shape_dropped\":\"step.count 2.5 뺌(1 이상의 정수여야 함) / extra[0] \\\"Wood\\\" 뺌(객체가 아님)\",\"recall_summary\":\"\"}");
        string plannerSrc = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIPlanner.cs")).Replace("\r\n", "\n");
        Program.Check(sd.ShapeDroppedRaw == "step.count 2.5 뺌(1 이상의 정수여야 함) / extra[0] \"Wood\" 뺌(객체가 아님)" && sd.Answer?.Decision == "keep" && mn0.ShapeDroppedRaw == null && mn.ShapeDroppedRaw == null
            && plannerSrc.Contains("_askedAgain = false; S._fullRejected = null;")
            && plannerSrc.Contains("{ string dropped = AIPlanRules.RejectedStart(null, reply.ShapeDroppedRaw); if (dropped != null) NoteRejected(dropped); }")
            && plannerSrc.Contains("SetFullRejected(AIPlanRules.RejectedStart(why, reply.ShapeDroppedRaw), _reqReport); AskAgainNow(now);"),
            "L20: shape_dropped read from the top level (none: null); the planner notes it for last_answer_rejected when the answer is taken or refused");
        // 검수 사소 5: the text the next report starts with — taken: the drops alone, then the answer's own notes joined as the planner
        // joins them (AppendRejected " / "); refused and asked again: the refusal, then the drops; nothing from the bridge: as before
        string head = AIPlanRules.ShapeDroppedHead;
        string taken = AIPlanRules.RejectedStart(null, sd.ShapeDroppedRaw);
        Program.Check(taken == head + sd.ShapeDroppedRaw
            && AIPlanRules.RejectedStart("낡은 보고에 대한 답", sd.ShapeDroppedRaw) == "낡은 보고에 대한 답 / " + head + sd.ShapeDroppedRaw
            && AIPlanRules.RejectedStart("낡은 보고에 대한 답", null) == "낡은 보고에 대한 답" && AIPlanRules.RejectedStart("낡은 보고에 대한 답", "null") == "낡은 보고에 대한 답"
            && AIPlanRules.RejectedStart(null, null) == null && AIPlanRules.RejectedStart(null, "") == null && AIPlanRules.RejectedStart(null, mn0.ShapeDroppedRaw) == null
            && plannerSrc.Contains("internal static string AppendRejected(string was, string why) => string.IsNullOrEmpty(why) ? was : string.IsNullOrEmpty(was) ? why : was + \" / \" + why;"),
            "L20 사소 5: last_answer_rejected starts with the bridge's drops when the answer is taken (its own notes after, ' / '), after the refusal when it is asked again; none from the bridge: as before");
        // 2026-11-11 기억 연결: "about" — the memory keys the answer is about (AIPlanProtocol.AboutKeys)
        Func<string, List<string>> about = json => AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"keep\",\"say\":\"응\"" + json + "}}").Answer?.About;
        Func<List<string>, string> show = l => l == null ? "(null)" : string.Join("|", l);
        var ab = about(",\"about\":[\" n:CopperOre \",\"o:3050\",\"area:Slime\",\"p:Luminous\"]");
        Program.Check(show(ab) == "n:CopperOre|o:3050|area:Slime|p:Luminous", $"plan answer reads about keys (o: / n: / area: / p:), trimmed ({show(ab)})");
        Program.Check(about("") == null && about(",\"about\":\"n:CopperOre\"") == null && about(",\"about\":{\"n\":1}") == null && about(",\"about\":null") == null && about(",\"about\":[]") == null,
            "plan answer: a missing about, one that is not an array and an empty one are no about");
        var abBad = about(",\"about\":[\"tile:1,2\",\"g:gather:Wood\",\"CopperOre\",\"o:abc\",\"o:\",\"n:\",\"area: \",7,null,true,{\"k\":1},\"n:" + new string('x', 59) + "\"]");
        Program.Check(abBad == null, $"plan answer: about entries outside the four prefixes, without a name, not strings or over 60 characters are dropped ({show(abBad)})");
        var edge = about(",\"about\":[\"n:" + new string('x', 58) + "\",\"n:" + new string('x', 59) + "\",\"p:Mira\"]");
        Program.Check(edge != null && edge.Count == 2 && edge[0].Length == 60 && edge[1] == "p:Mira", $"plan answer: a 60-character about key is kept, a 61-character one dropped, the rest stays ({show(edge)})");
        var many = about(",\"about\":[\"n:A\",\"n:A\",\" n:A\",\"n:B\",\"n:C\",\"n:D\",\"n:E\",\"n:F\",\"n:G\"]");
        Program.Check(show(many) == "n:A|n:B|n:C|n:D|n:E|n:F", $"plan answer: each about key once, the first six ({show(many)})");
        // one form per key, the same on both sides (the bridge's protocol.mjs aboutKey)
        var norm = about(",\"about\":[\"p: Luminous\",\"p:Luminous\",\"o:007\",\"o:7\",\" area:\\u0085Slime\\u0085\",\"n:a\\u0085\"]");
        Program.Check(show(norm) == "p:Luminous|o:7|area:Slime|n:a", $"plan answer: each about key in one form (p: Luminous, o:007, U+0085 around the name), kept once ({show(norm)})");
        var digits = about(",\"about\":[\"o:000\",\"o:0\",\"o: 12\",\"o:1 2\",\"o:-1\",\"o:1.0\",\"n:\\u0085\",\"p:\\u00A0\",\"N:Wood\",\"O:1\"]");
        Program.Check(show(digits) == "o:0|o:12", $"plan answer: o: is digits only (o:000 = o:0); a name of white space only and an upper-case prefix are dropped ({show(digits)})");
        var spaced = about(",\"about\":[\"p:" + new string(' ', 70) + "Mira\",\"n:Copper Ore\"]");
        Program.Check(show(spaced) == "p:Mira|n:Copper Ore", $"plan answer: the 60 characters are counted after the white space is gone; white space inside a name stays ({show(spaced)})");
        var rest = AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"keep\",\"say\":\"응\",\"about\":\"bad\"}}").Answer;
        Program.Check(rest != null && rest.Decision == "keep" && rest.Say == "응" && rest.About == null, "plan answer: a bad about leaves the rest of the answer as it is");

        // plan_pref raw reading (single string tolerance for add/remove; validation delegated to AIBasePlanPrefs)
        var ppFull = AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"keep\",\"order\":\"done\",\"plan_pref\":{\"clear\":true,\"remove\":\"p1\",\"set\":{\"p2\":\"작업실 동쪽\"},\"add\":\"북쪽 밭 넓게\",\"redesign\":\"both\"}}}").Answer?.PlanPref;
        var ppArr = AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"keep\",\"plan_pref\":{\"remove\":[\"p1\",\"bad\",7],\"add\":[\"하나\",\"둘\",null]}}}").Answer?.PlanPref;
        var ppEmpty = AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"keep\",\"plan_pref\":{\"clear\":false,\"add\":[],\"redesign\":\"\"}}}").Answer?.PlanPref;
        var ppBadType = AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"keep\",\"plan_pref\":[\"nope\"]}}").Answer?.PlanPref;
        Program.Check(ppFull != null && ppFull.Clear
            && ppFull.Remove != null && ppFull.Remove.Count == 1 && ppFull.Remove[0] == "p1"
            && ppFull.Set != null && ppFull.Set.Count == 1 && ppFull.Set[0].Id == "p2" && ppFull.Set[0].Text == "작업실 동쪽"
            && ppFull.Add != null && ppFull.Add.Count == 1 && ppFull.Add[0] == "북쪽 밭 넓게"
            && ppFull.Redesign == "both"
            && ppArr != null && ppArr.Remove.Count == 2 && ppArr.Remove[1] == "bad" && ppArr.Add.Count == 2
            && ppEmpty == null && ppBadType == null,
            "plan answer: plan_pref reads raw values with single-string add/remove tolerance and null when empty or non-object");
    }

    static IEnumerable<string> ByKey(Dictionary<string, int> d) { var l = new List<string>(); foreach (var kv in d) l.Add($"{kv.Key} {kv.Value}"); l.Sort(); return l; }
    static bool IsNone(string s) => s == null || s == "<null>" || s == "null";
    static string Show(string s) => s == null ? "(missing)" : s.Replace("\n", "\\n");

    // Every PlanReply field as a string ("<null>" for null) so new, expected and old compare the same way.
    static string S(string s) => s ?? "<null>";
    public static Dictionary<string, string> Flat(PlanReply r)
    {
        var d = new Dictionary<string, string>
        {
            ["Parsed"] = r.Parsed ? "true" : "false", ["ErrorRaw"] = S(r.ErrorRaw), ["DetailRaw"] = S(r.DetailRaw),
            ["RetryAfterRaw"] = S(r.RetryAfterRaw), ["RecallSummaryRaw"] = S(r.RecallSummaryRaw), ["MemDbNoteRaw"] = S(r.MemDbNoteRaw), ["Answer"] = r.Answer == null ? "null" : "object",
        };
        var a = r.Answer ?? new PlanAnswer();
        d["Answer.Decision"] = r.Answer == null ? "-" : S(a.Decision); d["Answer.Say"] = r.Answer == null ? "-" : S(a.Say); d["Answer.Why"] = r.Answer == null ? "-" : S(a.Why);
        d["Answer.For"] = r.Answer == null ? "-" : a.HasFor ? $"{a.ForReport}/{a.ForGoalRev}" : "none";
        d["Answer.Goal"] = r.Answer == null ? "-" : a.HasGoal ? $"{S(a.GoalDo)}|{S(a.GoalItem)}|{a.GoalCount}" : "none";
        return d;
    }

    static Dictionary<string, string> FlatExpect(JsonElement e)
    {
        string Str(JsonElement o, string k) => o.GetProperty(k).ValueKind == JsonValueKind.Null ? null : o.GetProperty(k).GetString();
        var r = new PlanReply
        {
            Parsed = e.GetProperty("Parsed").GetBoolean(), ErrorRaw = Str(e, "ErrorRaw"), DetailRaw = Str(e, "DetailRaw"),
            RetryAfterRaw = Str(e, "RetryAfterRaw"), RecallSummaryRaw = Str(e, "RecallSummaryRaw"),
            MemDbNoteRaw = e.TryGetProperty("MemDbNoteRaw", out var mn) && mn.ValueKind == JsonValueKind.String ? mn.GetString() : null,   // 기억 SQLite B10 (absent in the older cases: none)
        };
        var a = e.GetProperty("Answer");
        if (a.ValueKind != JsonValueKind.Null)
            r.Answer = new PlanAnswer
            {
                Decision = Str(a, "Decision"), Say = Str(a, "Say"), Why = Str(a, "Why"),
                HasFor = a.GetProperty("HasFor").GetBoolean(), ForReport = a.GetProperty("ForReport").GetInt32(), ForGoalRev = a.GetProperty("ForGoalRev").GetInt32(),
                HasGoal = a.GetProperty("HasGoal").GetBoolean(), GoalDo = Str(a, "GoalDo"), GoalItem = Str(a, "GoalItem"), GoalCount = a.GetProperty("GoalCount").GetInt32(),
            };
        return Flat(r);
    }
}

// A copy of the hand reader AIPlanner used until S1 (3c3adbe AIPlanner.cs: Tick :360-366, Apply :390-410,
// ToInt :492, Field :496-505, ObjectAt :508-521), giving the same flat fields. Test only.
public static class LegacyPlanReader
{
    public static Dictionary<string, string> Read(string text)
    {
        var r = new PlanReply { ErrorRaw = Field(text, "error"), DetailRaw = Field(text, "detail"), RetryAfterRaw = Field(text, "retry_after_s"), RecallSummaryRaw = Field(text, "recall_summary") };
        int ai = text.IndexOf("\"answer\":", StringComparison.Ordinal);
        try
        {
            string inner = ai >= 0 ? ObjectAt(text, text.IndexOf('{', ai)) : null;
            if (inner != null)
            {
                var a = new PlanAnswer { Decision = Field(inner, "decision"), Say = Field(inner, "say"), Why = Field(inner, "why") };
                int fi = inner.IndexOf("\"for\":", StringComparison.Ordinal);
                string fo = fi >= 0 ? ObjectAt(inner, inner.IndexOf('{', fi)) : null;
                if (fo != null) { a.HasFor = true; a.ForReport = ToInt(Field(fo, "report")); a.ForGoalRev = ToInt(Field(fo, "goal_rev")); }
                int gi = inner.IndexOf("\"goal\":", StringComparison.Ordinal);
                string go = gi >= 0 ? ObjectAt(inner, inner.IndexOf('{', gi)) : null;
                if (go != null) { a.HasGoal = true; a.GoalDo = Field(go, "do"); a.GoalItem = Field(go, "item"); a.GoalCount = ToInt(Field(go, "count")); }
                r.Answer = a;
            }
        }
        catch { r.Answer = null; }
        return PlanProtocolTests.Flat(r);
    }

    static int ToInt(string s) => int.TryParse(s, out int v) ? v : -1;

    static string Field(string t, string key)
    {
        int i = t.IndexOf($"\"{key}\":", StringComparison.Ordinal);
        if (i < 0) return null;
        int s = i + key.Length + 3;
        if (s >= t.Length) return null;
        if (t[s] == '"') { int e = t.IndexOf('"', s + 1); return e > s ? t.Substring(s + 1, e - s - 1) : null; }
        int e2 = s; while (e2 < t.Length && t[e2] != ',' && t[e2] != '}') e2++;
        return t.Substring(s, e2 - s).Trim();
    }

    static string ObjectAt(string t, int i)
    {
        if (i < 0) return null;
        int depth = 0; bool inStr = false, esc = false;
        for (int k = i; k < t.Length; k++)
        {
            char c = t[k];
            if (inStr) { if (esc) esc = false; else if (c == '\\') esc = true; else if (c == '"') inStr = false; continue; }
            if (c == '"') inStr = true;
            else if (c == '{') depth++;
            else if (c == '}' && --depth == 0) return t.Substring(i, k - i + 1);
        }
        return null;
    }
}

// The repository root (the folder that has Tools/ai-bridge), found upward from the working folder or the binary.
public static class Repo
{
    static string _root;
    public static string Root => _root ?? (_root = Find());
    static string Find()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "Tools", "ai-bridge"))) return d.FullName;
        return Directory.GetCurrentDirectory();
    }

    // A source file's text for the source-reading checks. The candidate generator AIBrain.Candidates.cs was split into
    // partial files by area (scene-replay S0, 설계 3판 8.2): reading it gives the main file with the area files put
    // where their code stood (the life entry first, the build's area steps before AssembleSteps); ExploreTargets moved
    // from AIBrain.Loop.cs into AIBrain.Candidates.Explore.cs, so reading AIBrain.Loop.cs appends that file.
    public static string Read(string path)
    {
        string dir = Path.GetDirectoryName(path), name = Path.GetFileName(path);
        string F(string n) => File.ReadAllText(Path.Combine(dir, n));
        if (name == "AIBrain.Loop.cs")
        {
            var parts = new[] { "AIBrain.Loop.cs", "AIBrain.Loop.Motion.cs", "AIBrain.Loop.Cycle.cs", "AIBrain.Loop.Build.cs", "AIBrain.Candidates.Explore.cs" };
            var sb = new System.Text.StringBuilder();
            foreach (var p in parts) sb.Append(F(p)).Append('\n');
            return sb.ToString();
        }
        if (name != "AIBrain.Candidates.cs") return File.ReadAllText(path);
        string main = F(name);
        int at = main.IndexOf("        public IEnumerable<int> AssembleSteps(", StringComparison.Ordinal);
        if (at < 0) throw new InvalidOperationException("AssembleSteps not found in " + path);
        var areas = new[] { "Combat", "Food", "Gather", "Follow", "Explore" };
        return main.Substring(0, at)
            + string.Join("\n", Array.ConvertAll(areas, a => F("AIBrain.Candidates." + a + ".cs"))) + "\n" + main.Substring(at);
    }
}
