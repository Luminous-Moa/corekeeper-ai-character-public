// ReportSplitTests — the report's side effects all run in Gather (AIReportGather.Run), in the order rereads.json's gather_order
// lists; Render (AIPlanReport.Render and the AIPlanReport functions it calls) calls none of the effect functions of rereads.json's
// effects and reads no clock (Gather reads the clocks once). Verified via Roslyn AST (comments/signatures decoupled).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class ReportSplitTests
{
    static readonly string[] ClockMembers =
    {
        "Time.realtimeSinceStartup", "DateTime.Now", "DateTime.UtcNow",
        "DateTimeOffset.UtcNow", "DateTimeOffset.Now"
    };

    // Follows calls within AIPlanReport.cs from startMethod (including lambdas & local functions via DescendantNodes).
    static List<MethodDeclarationSyntax> ReachableMethods(CompilationUnitSyntax root, string startMethod)
    {
        var byName = root.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .GroupBy(m => m.Identifier.ValueText, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var todo = new Queue<string>();
        if (byName.ContainsKey(startMethod) && seen.Add(startMethod)) todo.Enqueue(startMethod);
        while (todo.Count > 0)
        {
            foreach (var m in byName[todo.Dequeue()])
            {
                foreach (var inv in m.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    string callee = null;
                    if (inv.Expression is IdentifierNameSyntax id) callee = id.Identifier.ValueText;
                    else if (inv.Expression is MemberAccessExpressionSyntax ma
                        && RoslynRules.Compact(ma.Expression) == "AIPlanReport") callee = ma.Name.Identifier.ValueText;
                    if (callee != null && byName.ContainsKey(callee) && seen.Add(callee)) todo.Enqueue(callee);
                }
            }
        }
        return seen.SelectMany(n => byName[n]).ToList();
    }

    static bool HasUnaryInc(SyntaxNode node, string fn)
    {
        string target = fn.Substring(2);
        foreach (var u in node.DescendantNodes().OfType<PrefixUnaryExpressionSyntax>())
            if (u.IsKind(SyntaxKind.PreIncrementExpression) && RoslynRules.Compact(u.Operand) == target) return true;
        foreach (var u in node.DescendantNodes().OfType<PostfixUnaryExpressionSyntax>())
            if (u.IsKind(SyntaxKind.PostIncrementExpression) && RoslynRules.Compact(u.Operand) == target) return true;
        return false;
    }

    static List<string> FindClockAccess(IEnumerable<MethodDeclarationSyntax> methods)
    {
        var found = new List<string>();
        foreach (var m in methods)
        {
            foreach (var cm in ClockMembers)
                if (RoslynRules.HasMemberAccess(m, cm) && !found.Contains(cm)) found.Add(cm);
            if (RoslynRules.HasCall(m, "UnixNow") && !found.Contains("UnixNow")) found.Add("UnixNow");
        }
        return found;
    }

    public static void Run()
    {
        var root = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repo.Root, "Tools", "prompt-compare", "rereads.json"))).RootElement;
        var repRoot = RoslynRules.Parse("AIPlanReport.cs");
        var gatRoot = RoslynRules.Parse("AIReportGather.cs");

        var effects = root.GetProperty("effects").EnumerateArray().ToList();
        Program.Check(root.GetProperty("v").GetInt32() == 3 && effects.Count == 69 && effects.Count(e => e.GetProperty("how").GetString() != "gone") == 56 && effects.Select(e => e.GetProperty("row").GetInt32()).Distinct().Count() == 33,
            $"RSPLIT-0 rereads.json v3: the report's side effects, 33 rows of 69 places, 56 non-gone ({effects.Count} places)");

        // (가) Render and all reachable AIPlanReport methods call no non-gone effect of rereads.json
        var reachable = ReachableMethods(repRoot, "Render");
        var reachableNames = reachable.Select(m => m.Identifier.ValueText).Distinct(StringComparer.Ordinal).ToList();
        var hits = new List<string>();
        foreach (var e in effects)
        {
            string fn = e.GetProperty("fn").GetString(), how = e.GetProperty("how").GetString();
            if (how == "gone") continue;
            bool hit = false;
            foreach (var m in reachable)
            {
                if (fn.StartsWith("++", StringComparison.Ordinal)) hit = HasUnaryInc(m, fn);
                else if (fn.Contains("._")) hit = RoslynRules.HasMemberAccess(m, fn);
                else hit = RoslynRules.HasCall(m, fn) || (fn.StartsWith("AIPlanReport.", StringComparison.Ordinal) && RoslynRules.HasCall(m, fn.Substring(13)));
                if (hit) break;
            }
            if (hit) hits.Add(e.GetProperty("id").GetString() + " " + fn);
        }
        bool hasRender = reachableNames.Contains("Render");
        bool hasHpNote = reachable.Any(m => RoslynRules.HasCall(m, "AIReportVitals.HpNote"));
        bool hasEsc = reachableNames.Contains("Esc") || reachable.Any(m => RoslynRules.HasMemberAccess(m, "AIReportStock.Esc"));
        Program.Check(hasRender && hasHpNote && hasEsc && hits.Count == 0,
            $"RSPLIT-1 Render and the {reachableNames.Count - 1} AIPlanReport functions it calls ({string.Join(",", reachableNames.Where(n => n != "Render"))}) call no side-effect function of rereads.json{(hits.Count > 0 ? ": " + string.Join(" | ", hits) : "")}");

        // (나) Gather's order: every gather_order step once in AIReportGather.Run in AST SpanStart order; bunch steps adjacent in list;
        // every non-gone effect whose call.file is AIReportGather.cs has its anchor on a statement corresponding to a gather_order step.
        var runMethod = RoslynRules.FindMethod(gatRoot, "Run", "AIReportGather");
        string runCode = runMethod.WithoutTrivia().ToFullString();
        var stmts = runMethod.DescendantNodes().OfType<StatementSyntax>()
            .Where(s => !(s is BlockSyntax))
            .Select(s => (stmt: s, code: s.ToString()))
            .ToList();

        var order = root.GetProperty("gather_order").EnumerateArray().ToList();
        var bad = new List<string>();
        int lastSpan = -1;
        var stepSpans = new List<(string id, string at, int span, StatementSyntax stmt)>();
        foreach (var o in order)
        {
            string id = o.GetProperty("id").GetString(), text = o.GetProperty("at").GetString();
            // Match innermost statements containing `text` (so an outer if/for does not shadow its inner statement)
            var matched = stmts.Where(x => x.code.Contains(text)).ToList();
            var leaf = matched.Where(x => !matched.Any(other => other.stmt != x.stmt && x.stmt.Span.Contains(other.stmt.Span))).ToList();
            if (leaf.Count != 1) bad.Add($"{id} matched {leaf.Count} statements in Run");
            else
            {
                int sp = leaf[0].stmt.SpanStart;
                if (sp <= lastSpan) bad.Add($"{id} before the step above it");
                else lastSpan = sp;
                stepSpans.Add((id, text, sp, leaf[0].stmt));
            }
        }
        var bunches = order.Where(o => o.TryGetProperty("bunch", out _)).GroupBy(o => o.GetProperty("bunch").GetString()).ToList();
        foreach (var g in bunches)
        {
            var idx = g.Select(o => order.FindIndex(x => x.GetProperty("id").GetString() == o.GetProperty("id").GetString())).ToList();
            if (idx.Count < 2 || idx.Zip(idx.Skip(1), (a, b) => b - a).Any(d => d != 1)) bad.Add($"bunch {g.Key} not its steps side by side");
        }
        var orderAts = order.Select(o => o.GetProperty("at").GetString()).ToList();
        foreach (var e in effects)
        {
            if (e.GetProperty("how").GetString() == "gone") continue;
            if (!e.TryGetProperty("call", out var call) || call.GetProperty("file").GetString() != "Assets/AIPlayerSpike/Scripts/AIReportGather.cs") continue;
            foreach (var a in call.GetProperty("anchors").EnumerateArray())
            {
                string anc = a.GetString();
                var ancStmt = stmts.Where(x => x.code.Contains(anc))
                    .OrderBy(x => x.stmt.Span.Length)
                    .FirstOrDefault();
                if (ancStmt.stmt == null || !orderAts.Any(at => ancStmt.code.Contains(at)))
                    bad.Add($"{e.GetProperty("id").GetString()}: its call is on no gather_order step in Run");
            }
        }
        Program.Check(runCode.Length > 0 && order.Count >= 38 && bunches.Count == 1 && bad.Count == 0,
            $"RSPLIT-2 AIReportGather.Run makes the side effects in gather_order's order ({order.Count} steps; bunch adjacent in list), every Gather call of an effect on one of them{(bad.Count > 0 ? ": " + string.Join(" | ", bad) : "")}");

        // (다) no clock in Render-reachable methods; Gather.Run reads realtimeSinceStartup, UtcNow, and DateTime.Now once each
        var clocks = FindClockAccess(reachable);
        bool gatherClocks = RoslynRules.CountMemberAccess(runMethod, "Time.realtimeSinceStartup") == 1
            && RoslynRules.CountMemberAccess(runMethod, "DateTimeOffset.UtcNow") == 1
            && RoslynRules.CountMemberAccess(runMethod, "DateTime.Now") == 0;
        Program.Check(clocks.Count == 0 && gatherClocks,
            $"RSPLIT-3 Render reads no clock of its own (Gather reads them once){(clocks.Count > 0 ? ": " + string.Join(", ", clocks) : "")}");
    }
}
