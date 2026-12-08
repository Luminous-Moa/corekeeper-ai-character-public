// Permanent structural invariants for movement and path planning.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class MoveRebuildGuardTests
{
    static string ScriptsDir => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");

    static readonly string[] LegacyHookNames =
    {
        "CloseWallFor",
        "BaseCloseFor",
        "TrappedEdgeFor",
        "WidenSealWalls",
        "OthersFillFor",
    };

    static readonly (string label, Regex pattern)[] RetiredPatterns =
    {
        ("Contains(\"막다른\")", new Regex(@"Contains\s*\(\s*""막다른""", RegexOptions.Compiled)),
        ("VisitsOf", new Regex(@"\bVisitsOf\b", RegexOptions.Compiled)),
        ("AITestSwitches.MoveScript", new Regex(@"AITestSwitches\.MoveScript\b", RegexOptions.Compiled)),
        ("ReleaseBaseStops", new Regex(@"\bReleaseBaseStops\b", RegexOptions.Compiled)),
        ("BaseClosedStop", new Regex(@"\bBaseClosedStop\b", RegexOptions.Compiled)),
        ("AIFarmAvoid", new Regex(@"\bAIFarmAvoid\b", RegexOptions.Compiled)),
        ("FarmRouteBook", new Regex(@"\bFarmRouteBook\b", RegexOptions.Compiled)),
        ("BaseStopEscalation", new Regex(@"\bBaseStopEscalation\b", RegexOptions.Compiled)),
        ("MineBandOut", new Regex(@"\bMineBandOut\b", RegexOptions.Compiled)),
        ("BandRefuseFor", new Regex(@"\bBandRefuseFor\b", RegexOptions.Compiled)),
        ("AnyWalkCloseOn", new Regex(@"\bAnyWalkCloseOn\b", RegexOptions.Compiled)),
        ("WalkStaysIn", new Regex(@"\bWalkStaysIn\b", RegexOptions.Compiled)),
    };

    public static void Run()
    {
        Mrg1_TunnelSkillStaticHooksAndWalkPolicy();
        Mrg2_NoRetiredSymbolsOrTextReread();
        Mrg3_TunnelFilesIndependentOfWayLayer();
    }

    static bool IsPolicyDelegateType(TypeSyntax type)
    {
        while (type is NullableTypeSyntax nt) type = nt.ElementType;
        SimpleNameSyntax leaf = null;
        if (type is SimpleNameSyntax sn) leaf = sn;
        else if (type is QualifiedNameSyntax qn) leaf = qn.Right;
        else if (type is AliasQualifiedNameSyntax aqn) leaf = aqn.Name;
        if (leaf == null) return false;
        string name = leaf.Identifier.ValueText;
        return name == "Func" || name == "Action" || name == "Predicate";
    }

    static bool HasModifier(SyntaxTokenList modifiers, SyntaxKind kind)
    {
        for (int i = 0; i < modifiers.Count; i++)
            if (modifiers[i].IsKind(kind)) return true;
        return false;
    }

    static void Mrg1_TunnelSkillStaticHooksAndWalkPolicy()
    {
        string path = Path.Combine(ScriptsDir, "AITunnelSkill.cs");
        string text = File.ReadAllText(path).Replace("\r\n", "\n");
        var tree = CSharpSyntaxTree.ParseText(text);
        var root = tree.GetRoot();

        var badHooks = new List<string>();
        bool wallsClosedOk = false;

        foreach (var node in root.DescendantNodes())
        {
            if (node is FieldDeclarationSyntax field)
            {
                if (!HasModifier(field.Modifiers, SyntaxKind.StaticKeyword)) continue;
                if (!IsPolicyDelegateType(field.Declaration.Type)) continue;

                bool isReadOnly = HasModifier(field.Modifiers, SyntaxKind.ReadOnlyKeyword);
                var vars = field.Declaration.Variables;
                if (isReadOnly && vars.Count == 1 && vars[0].Identifier.ValueText == "WallsClosed")
                {
                    wallsClosedOk = true;
                    continue;
                }
                int line = field.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                badHooks.Add($"AITunnelSkill.cs:{line} field {field.Declaration.Type} {string.Join(", ", vars.Select(v => v.Identifier.ValueText))}");
            }
            else if (node is PropertyDeclarationSyntax prop)
            {
                if (!HasModifier(prop.Modifiers, SyntaxKind.StaticKeyword)) continue;
                if (!IsPolicyDelegateType(prop.Type)) continue;
                int line = prop.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                badHooks.Add($"AITunnelSkill.cs:{line} property {prop.Type} {prop.Identifier.ValueText}");
            }
            else if (node is EventFieldDeclarationSyntax evField)
            {
                if (!HasModifier(evField.Modifiers, SyntaxKind.StaticKeyword)) continue;
                int line = evField.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                badHooks.Add($"AITunnelSkill.cs:{line} event {evField.Declaration.Type} {string.Join(", ", evField.Declaration.Variables.Select(v => v.Identifier.ValueText))}");
            }
            else if (node is EventDeclarationSyntax evDecl)
            {
                if (!HasModifier(evDecl.Modifiers, SyntaxKind.StaticKeyword)) continue;
                int line = evDecl.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                badHooks.Add($"AITunnelSkill.cs:{line} event {evDecl.Type} {evDecl.Identifier.ValueText}");
            }
        }

        var legacyHits = new List<string>();
        foreach (string name in LegacyHookNames)
            if (text.Contains(name)) legacyHits.Add(name);

        int walkPolicyCalls = 0;
        foreach (var inv in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (!(inv.Expression is MemberAccessExpressionSyntax ma)) continue;
            if (ma.Name.Identifier.ValueText != "WalkPolicy") continue;
            string recv = ma.Expression.ToString();
            if (recv == "AIWayLayer" || recv.EndsWith(".AIWayLayer", StringComparison.Ordinal) || recv.EndsWith("::AIWayLayer", StringComparison.Ordinal))
                walkPolicyCalls++;
        }

        Program.Check(wallsClosedOk && badHooks.Count == 0 && legacyHits.Count == 0 && walkPolicyCalls == 1,
            $"MRG1. AITunnelSkill.cs has no static policy hooks besides readonly WallsClosed (wallsClosed={wallsClosedOk}, badHooks={badHooks.Count}, legacy={legacyHits.Count}) and calls AIWayLayer.WalkPolicy exactly once (calls={walkPolicyCalls})"
            + (badHooks.Count > 0 ? " HOOKS: " + string.Join("; ", badHooks) : "")
            + (legacyHits.Count > 0 ? " LEGACY: " + string.Join(", ", legacyHits) : ""));
    }

    static void Mrg2_NoRetiredSymbolsOrTextReread()
    {
        var files = Directory.GetFiles(ScriptsDir, "*.cs", SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.Ordinal);
        var hits = new List<string>();

        foreach (string file in files)
        {
            string rel = Path.GetRelativePath(ScriptsDir, file).Replace('\\', '/');
            string[] lines = File.ReadAllText(file).Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                for (int p = 0; p < RetiredPatterns.Length; p++)
                {
                    if (RetiredPatterns[p].pattern.IsMatch(line))
                        hits.Add($"{rel}:{i + 1} [{RetiredPatterns[p].label}]");
                }
            }
        }

        Program.Check(hits.Count == 0,
            $"MRG2. Scripts/ has 0 retired symbols or text re-reads across {RetiredPatterns.Length} patterns (hits={hits.Count})"
            + (hits.Count > 0 ? " HITS: " + string.Join(", ", hits.Take(10)) : ""));
    }

    static void Mrg3_TunnelFilesIndependentOfWayLayer()
    {
        string[] tunnelFiles = { "AITunnel.cs", "AITunnel.Batch.cs", "AITunnel.Job.cs" };
        var missing = new List<string>();
        var refs = new List<string>();

        foreach (string f in tunnelFiles)
        {
            string full = Path.Combine(ScriptsDir, f);
            if (!File.Exists(full)) { missing.Add(f); continue; }
            string text = File.ReadAllText(full);
            if (text.Contains("AIWayLayer")) refs.Add(f);
        }

        Program.Check(missing.Count == 0 && refs.Count == 0,
            $"MRG3. AITunnel.cs / AITunnel.Batch.cs / AITunnel.Job.cs all exist and have 0 AIWayLayer references (missing={missing.Count}, refs={refs.Count})"
            + (missing.Count > 0 ? " MISSING: " + string.Join(", ", missing) : "")
            + (refs.Count > 0 ? " REFS: " + string.Join(", ", refs) : ""));
    }
}
