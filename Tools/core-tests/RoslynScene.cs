// RoslynScene — extracts exact C# members from Assets/AIPlayerSpike/Scripts via Roslyn AST and compiles them in-memory
// against lightweight per-test doubles so tests execute real mod logic instead of matching source text.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class RoslynScene
{
    static readonly Dictionary<string, CompilationUnitSyntax> _cache = new Dictionary<string, CompilationUnitSyntax>(StringComparer.OrdinalIgnoreCase);
    static readonly CSharpParseOptions _parseOpts = new CSharpParseOptions(LanguageVersion.CSharp8);
    static List<MetadataReference> _refs;

    internal static string ScriptsRoot => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");

    internal static CompilationUnitSyntax Parse(string relPath)
        => ParseFullPath(Path.Combine(ScriptsRoot, relPath));

    internal static CompilationUnitSyntax ParseFullPath(string fullPath)
    {
        string key = Path.GetFullPath(fullPath);
        if (_cache.TryGetValue(key, out var cached)) return cached;
        string text = File.ReadAllText(key).Replace("\r\n", "\n").TrimStart('\uFEFF');
        var root = CSharpSyntaxTree.ParseText(text, _parseOpts, key).GetCompilationUnitRoot();
        _cache[key] = root;
        return root;
    }

    static bool MatchesClass(MemberDeclarationSyntax member, string className)
    {
        if (string.IsNullOrEmpty(className)) return true;
        var cls = member.Parent as TypeDeclarationSyntax;
        return cls != null && cls.Identifier.ValueText == className;
    }

    internal static string Method(string relPath, string className, string methodName, int paramCount = -1, string[] paramTypes = null)
    {
        var root = Parse(relPath);
        var hits = root.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(m => m.Identifier.ValueText == methodName && MatchesClass(m, className))
            .Where(m => paramCount < 0 || m.ParameterList.Parameters.Count == paramCount)
            .Where(m => paramTypes == null || (m.ParameterList.Parameters.Count == paramTypes.Length
                && m.ParameterList.Parameters.Select(p => p.Type?.ToString() ?? "").SequenceEqual(paramTypes)))
            .ToList();
        if (hits.Count != 1)
            throw new InvalidOperationException($"RoslynScene.Method({relPath}, {className ?? "*"}.{methodName}, params={paramCount}): expected 1 match, got {hits.Count}");
        return hits[0].ToFullString();
    }

    internal static string Field(string relPath, string className, string fieldName)
    {
        var root = Parse(relPath);
        var hits = root.DescendantNodes().OfType<FieldDeclarationSyntax>()
            .Where(f => MatchesClass(f, className) && f.Declaration.Variables.Any(v => v.Identifier.ValueText == fieldName))
            .ToList();
        if (hits.Count != 1)
            throw new InvalidOperationException($"RoslynScene.Field({relPath}, {className ?? "*"}.{fieldName}): expected 1 match, got {hits.Count}");
        return hits[0].ToFullString();
    }

    internal static string Property(string relPath, string className, string propName)
    {
        var root = Parse(relPath);
        var hits = root.DescendantNodes().OfType<PropertyDeclarationSyntax>()
            .Where(p => p.Identifier.ValueText == propName && MatchesClass(p, className))
            .ToList();
        if (hits.Count != 1)
            throw new InvalidOperationException($"RoslynScene.Property({relPath}, {className ?? "*"}.{propName}): expected 1 match, got {hits.Count}");
        return hits[0].ToFullString();
    }

    static List<MetadataReference> References()
    {
        if (_refs != null) return _refs;
        var paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
            .Split(Path.PathSeparator)
            .Append(typeof(Program).Assembly.Location)
            .Append(typeof(Unity.Mathematics.int2).Assembly.Location)
            .Where(p => !string.IsNullOrEmpty(p) && File.Exists(p))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        _refs = paths.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
        return _refs;
    }

    internal static Assembly Compile(string assemblyName, params string[] sources)
    {
        var trees = sources.Select((s, i) => CSharpSyntaxTree.ParseText(s, _parseOpts, $"{assemblyName}_{i}.cs")).ToArray();
        var compilation = CSharpCompilation.Create(
            assemblyName,
            trees,
            References(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var ms = new MemoryStream();
        var emit = compilation.Emit(ms);
        if (!emit.Success)
        {
            var errors = emit.Diagnostics
                .Where(d => d.Severity == DiagnosticSeverity.Error)
                .Select(d =>
                {
                    var span = d.Location.GetLineSpan();
                    return $"{span.Path}({span.StartLinePosition.Line + 1},{span.StartLinePosition.Character + 1}): {d.Id} {d.GetMessage()}";
                });
            throw new InvalidOperationException($"RoslynScene.Compile({assemblyName}) failed:\n" + string.Join("\n", errors));
        }
        return Assembly.Load(ms.ToArray());
    }
}
