using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class BasePlanSessionTests
{
    // Game API doubles provide the clock, transport, file writer and adjacent systems.
    // The lifecycle methods and the fields they manipulate are compiled from the mod.
    internal static void Run()
    {
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var parts = Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories)
            .Select(File.ReadAllText).Where(s => s.Contains("AIBasePlan"))
            .SelectMany(s => CSharpSyntaxTree.ParseText(s).GetCompilationUnitRoot().Members.OfType<ClassDeclarationSyntax>())
            .Where(c => c.Identifier.ValueText == "AIBasePlan" && c.Modifiers.Any(SyntaxKind.PartialKeyword))
            .SelectMany(c => c.Members).ToList();
        string fixture = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "baseplan-session.cs.txt"));
        var scene = CSharpSyntaxTree.ParseText(fixture).GetCompilationUnitRoot().Members.OfType<ClassDeclarationSyntax>().Single();
        var boundary = scene.Members.OfType<MethodDeclarationSyntax>().Select(m => m.Identifier.ValueText).ToHashSet();
        var methods = parts.OfType<MethodDeclarationSyntax>().ToList();
        var selected = new HashSet<MethodDeclarationSyntax>();
        void Include(MethodDeclarationSyntax m)
        {
            if (!selected.Add(m)) return;
            foreach (var call in m.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (!(call.Expression is IdentifierNameSyntax name) || boundary.Contains(name.Identifier.ValueText)) continue;
                foreach (var child in methods.Where(x => x.Identifier.ValueText == name.Identifier.ValueText
                    && x.ParameterList.Parameters.Count == call.ArgumentList.Arguments.Count)) Include(child);
            }
        }
        foreach (string signature in new[] { "Enter(string,JudgeFlow)", "Left(string)", "Off()", "Pump(JudgeFlow,long)", "Frame(World,JudgeFlow)",
            "DigHostCommand(World,Entity,string[])", "BaseMoved(int,int)" })
            Include(methods.Single(m => m.Identifier.ValueText + "(" + string.Join(",", m.ParameterList.Parameters.Select(p => p.Type.ToString())) + ")" == signature));

        var names = selected.Cast<SyntaxNode>().Append(scene).SelectMany(n => n.DescendantNodes().OfType<IdentifierNameSyntax>())
            .Select(i => i.Identifier.ValueText).Where(n => n.StartsWith("_", StringComparison.Ordinal)).ToHashSet();
        var fields = parts.OfType<FieldDeclarationSyntax>().Where(f => f.Declaration.Variables.Any(v => names.Contains(v.Identifier.ValueText)));
        var members = fields.Cast<MemberDeclarationSyntax>().Concat(selected)
            .Append(parts.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == "CurrentWorldLoaded"));
        var program = scene.SyntaxTree.GetRoot().ReplaceNode(scene, scene.AddMembers(members.ToArray()));
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator)
            .Append(typeof(BasePlanRecord).Assembly.Location).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => MetadataReference.CreateFromFile(path));
        var assembly = CSharpCompilation.Create("BasePlanSessionReplay", new[] { program.SyntaxTree }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream();
        var result = assembly.Emit(bytes);
        if (!result.Success) throw new InvalidOperationException(string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        var run = Assembly.Load(bytes.ToArray()).GetType("SessionReplay").GetMethod("Run");
        var world = new BasePlanFlowTests.W("llm");
        world.B.Look(null, world.Look, world.Now);
        var send = BasePlanFlowTests.ReadSend(world) ?? throw new InvalidOperationException("base plan request was not sent");
        run.CreateDelegate<Action<Action<bool, string>, JudgeFlow, JudgeSend>>()(Program.Check, world.F, send);
    }
}
