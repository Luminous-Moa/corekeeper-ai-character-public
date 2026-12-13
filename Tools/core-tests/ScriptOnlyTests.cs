using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class ScriptOnlyTests
{
    public static void Run()
    {
        var failures = new List<string>();
        foreach (var file in Directory.EnumerateFiles(RoslynScene.ScriptsRoot, "*.cs", SearchOption.AllDirectories))
            foreach (var hit in Violations(RoslynRules.ParseFullPath(file)))
                failures.Add($"{Path.GetFileName(file)}:{hit.GetLocation().GetLineSpan().StartLinePosition.Line + 1} {hit.Identifier.ValueText}");
        Program.Check(failures.Count == 0, "JD5. Only shared decisions may use the key. Local scripts must not send action requests. "
            + string.Join(", ", failures));

        var sample = SyntaxFactory.ParseCompilationUnit(@"
            using Api = AIDecisionsApi;
            class AIBrain { void Select() { Api.Post(body, key, 1); } }
            class AIYesNo { void Send() { new UnityWebRequest(url, verb); AIDecisionsApi.ApiKey(); } }
            class AIPlanner { void Report() { req.SendWebRequest(); writer.Post(text); } }");
        Program.Check(Violations(sample).Select(id => id.Identifier.ValueText).SequenceEqual(new[] { "Post" }),
            "JD5. Reject an action Post through an alias and accept shared yes/no, planning and recording.");

        foreach (var method in new[] {
            RoslynRules.FindMethod(RoslynRules.Parse("AIGoals.cs"), "HandleGoalCommand", "AIGoals"),
            RoslynRules.FindMethod(RoslynRules.Parse("AIPlanner.JoinStart.cs"), "JoinStartTick", "AIPlanner"),
            RoslynRules.FindMethod(RoslynRules.Parse("Core/AIJoinStart.cs"), "Decide", "AIJoinStart") })
            Program.Check(!RoslynRules.HasIdentifier(method, "KeyMissing") && !RoslynRules.HasIdentifier(method, "keyMissing"),
                $"JD5. {method.Identifier} starts without an action key check.");
    }

    static IEnumerable<IdentifierNameSyntax> Violations(CompilationUnitSyntax root)
    {
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        bool staticApi = false;
        foreach (var use in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
        {
            string type = use.Name.GetLastToken().ValueText;
            if (use.Alias != null) aliases[use.Alias.Name.Identifier.ValueText] = type;
            if (use.StaticKeyword.RawKind != 0 && type == "AIDecisionsApi") staticApi = true;
        }

        foreach (var id in root.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            string name = id.Identifier.ValueText;
            if (aliases.TryGetValue(name, out string type)) name = type;
            if (name != "Post" && name != "ApiKey" && name != "UnityWebRequest" && name != "SendWebRequest"
                && name != "HttpClient" && name != "HttpWebRequest") continue;

            bool Inside(string owner) => id.Ancestors().OfType<ClassDeclarationSyntax>().Any(c => c.Identifier.ValueText == owner);
            if (name == "Post")
            {
                if (id.Parent is MemberAccessExpressionSyntax access && access.Name == id)
                {
                    string target = access.Expression.GetLastToken().ValueText;
                    if (aliases.TryGetValue(target, out string value)) target = value;
                    if (target != "AIDecisionsApi") continue;
                }
                else if (!staticApi && !Inside("AIDecisionsApi")) continue;
            }
            else if (name == "ApiKey")
            {
                if (Inside("AIYesNo") || Inside("AIDecisionsApi")) continue;
            }
            else if (!Inside("AIBrain")) continue;
            yield return id;
        }
    }
}
