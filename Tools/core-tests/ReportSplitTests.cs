// ReportSplitTests — the report's side effects all run in Gather (AIReportGather.Run), in the order rereads.json's gather_order
// lists; Render (AIPlanReport.Render and the AIPlanReport functions it calls) calls none of the effect functions of rereads.json's
// effects and reads no clock (Gather reads the clocks once). Render needs Unity, so these read the source text.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

public static class ReportSplitTests
{
    static string Scripts => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
    static string Src(string f) => File.ReadAllText(Path.Combine(Scripts, f)).Replace("\r\n", "\n");

    // the methods of a file by name (overloads joined): from the header line to the closing "\n    }\n" (or the line of an => body)
    static Dictionary<string, string> Methods(string src)
    {
        var res = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(src, @"(?m)^    (?:(?:internal|private|public|static|readonly)\s+)+[^\n=;(]*?\b(\w+)\("))
        {
            int end = src.IndexOf('\n', m.Index), close = src.IndexOf("\n    }\n", m.Index, StringComparison.Ordinal);
            string line = src.Substring(m.Index, end - m.Index);
            string body = line.Contains("=>") || line.TrimEnd().EndsWith(";") || close < 0 ? line : src.Substring(m.Index, close - m.Index);
            res[m.Groups[1].Value] = res.TryGetValue(m.Groups[1].Value, out var b) ? b + "\n" + body : body;
        }
        return res;
    }

    public static void Run()
    {
        var root = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repo.Root, "Tools", "prompt-compare", "rereads.json"))).RootElement;
        string rep = Src("AIPlanReport.cs"), gat = Src("AIReportGather.cs");
        var effects = root.GetProperty("effects").EnumerateArray().ToList();
        Program.Check(root.GetProperty("v").GetInt32() == 3 && effects.Count == 65 && effects.Select(e => e.GetProperty("row").GetInt32()).Distinct().Count() == 33,
            $"RSPLIT-0 rereads.json v3: the report's side effects, 33 rows of 65 places ({effects.Count} places)");

        // (가) Render's text: Render and the AIPlanReport functions it calls, followed by name inside the file
        var methods = Methods(rep);
        var seen = new HashSet<string>(StringComparer.Ordinal) { "Render" };
        var todo = new Queue<string>(seen);
        while (todo.Count > 0)
        {
            string body = methods.TryGetValue(todo.Dequeue(), out var b) ? b : "";
            foreach (Match c in Regex.Matches(body, @"(?<![\w.])(\w+)\("))
                if (methods.ContainsKey(c.Groups[1].Value) && seen.Add(c.Groups[1].Value)) todo.Enqueue(c.Groups[1].Value);
        }
        string render = string.Join("\n", seen.Select(n => methods.TryGetValue(n, out var b) ? b : ""));
        var hits = new List<string>();
        foreach (var e in effects)
        {
            string fn = e.GetProperty("fn").GetString(), how = e.GetProperty("how").GetString();
            if (how == "gone") continue;
            bool hit = fn.StartsWith("++", StringComparison.Ordinal) || fn.Contains("._") ? render.Contains(fn)
                : Regex.IsMatch(render, @"(?<![\w])" + Regex.Escape(fn) + @"\(") || fn.StartsWith("AIPlanReport.", StringComparison.Ordinal) && Regex.IsMatch(render, @"(?<![\w.])" + Regex.Escape(fn.Substring(13)) + @"\(");
            if (hit) hits.Add(e.GetProperty("id").GetString() + " " + fn);
        }
        Program.Check(render.Contains("internal static string Render(ReportFacts f, AIBuildLap lap, out string teamJson, out string baseFields)") && render.Contains("AIReportVitals.HpNote(f.Vitals)") && seen.Count >= 4 && hits.Count == 0,
            $"RSPLIT-1 Render and the {seen.Count - 1} AIPlanReport functions it calls ({string.Join(",", seen.Where(n => n != "Render"))}) call no side-effect function of rereads.json{(hits.Count > 0 ? ": " + string.Join(" | ", hits) : "")}");

        // (나) Gather's order: the steps of gather_order in Run's text, one after another; every effect called from Gather is on a step's line
        int at = gat.IndexOf("internal static ReportFacts Run(", StringComparison.Ordinal), close = at < 0 ? -1 : gat.IndexOf("\n    }\n", at, StringComparison.Ordinal);
        string run = at < 0 || close < 0 ? "" : gat.Substring(at, close - at);
        var order = root.GetProperty("gather_order").EnumerateArray().ToList();
        var bad = new List<string>(); int last = -1;
        foreach (var o in order)
        {
            string id = o.GetProperty("id").GetString(), text = o.GetProperty("at").GetString();
            int i = run.IndexOf(text, StringComparison.Ordinal);
            if (i < 0 || run.IndexOf(text, i + 1, StringComparison.Ordinal) >= 0) bad.Add($"{id} not once in Run");
            else if (i <= last) bad.Add($"{id} before the step above it");
            else last = i;
        }
        var bunches = order.Where(o => o.TryGetProperty("bunch", out _)).GroupBy(o => o.GetProperty("bunch").GetString()).ToList();
        foreach (var g in bunches)
        {
            var idx = g.Select(o => order.FindIndex(x => x.GetProperty("id").GetString() == o.GetProperty("id").GetString())).ToList();
            if (idx.Count < 2 || idx.Zip(idx.Skip(1), (a, b) => b - a).Any(d => d != 1)) bad.Add($"bunch {g.Key} not its steps side by side");
        }
        var runLines = run.Split('\n');
        var orderAts = order.Select(o => o.GetProperty("at").GetString()).ToList();
        foreach (var e in effects)
        {
            if (e.GetProperty("how").GetString() == "gone") continue;
            if (!e.TryGetProperty("call", out var call) || call.GetProperty("file").GetString() != "Assets/AIPlayerSpike/Scripts/AIReportGather.cs") continue;
            foreach (var a in call.GetProperty("anchors").EnumerateArray())
            {
                var line = runLines.FirstOrDefault(l => l.Contains(a.GetString()));
                if (line == null || !orderAts.Any(line.Contains)) bad.Add($"{e.GetProperty("id").GetString()}: its call is on no gather_order step in Run");
            }
        }
        Program.Check(run != "" && order.Count >= 38 && bunches.Count == 1 && bad.Count == 0,
            $"RSPLIT-2 AIReportGather.Run makes the side effects in gather_order's order ({order.Count} steps; the steps of :185 side by side), every Gather call of an effect on one of them{(bad.Count > 0 ? ": " + string.Join(" | ", bad) : "")}");

        // (다) no clock in Render's text: Gather reads Time.realtimeSinceStartup, DateTime.Now and the Unix seconds once (NowT, Now, Unix)
        var clocks = new[] { "Time.realtimeSinceStartup", "DateTime.Now", "DateTime.UtcNow", "DateTimeOffset.UtcNow", "DateTimeOffset.Now", "UnixNow" }.Where(render.Contains).ToList();
        Program.Check(clocks.Count == 0 && run.Contains("NowT = Time.realtimeSinceStartup, Unix = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), Now = DateTime.Now"),
            $"RSPLIT-3 Render reads no clock of its own (Gather reads them once){(clocks.Count > 0 ? ": " + string.Join(", ", clocks) : "")}");
    }
}
