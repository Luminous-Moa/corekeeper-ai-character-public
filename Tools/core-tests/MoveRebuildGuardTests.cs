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
        // 4x4 map retirement (keep live AITravel.TestOnlyNothingNew and AITravel.SeenCellsNow)
        ("SeenTile", new Regex(@"\bSeenTile\b", RegexOptions.Compiled)),
        ("SeenCount", new Regex(@"\bSeenCount\b", RegexOptions.Compiled)),
        ("VisitedCount", new Regex(@"\bVisitedCount\b", RegexOptions.Compiled)),
        ("SnapshotSeen", new Regex(@"\bSnapshotSeen\b", RegexOptions.Compiled)),
        ("AIMemory.TestOnlyNothingNew", new Regex(@"\bAIMemory\.TestOnlyNothingNew\b", RegexOptions.Compiled)),
        ("CellsNow", new Regex(@"\bCellsNow\b", RegexOptions.Compiled)),
        // Legacy explore retirement
        ("ExploreTargets", new Regex(@"\bExploreTargets\b", RegexOptions.Compiled)),
        ("lExplore", new Regex(@"\blExplore\b", RegexOptions.Compiled)),
        // Legacy view novelty retirement (keep DeepForwardNovelty / NoveltyRect / ForwardAndTotalNovelty)
        ("AITravel.Novelty", new Regex(@"\bAITravel\.Novelty\b", RegexOptions.Compiled)),
        ("Novelty(", new Regex(@"\bNovelty\s*\(", RegexOptions.Compiled)),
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

    static List<string> ScanRetiredPatterns(string rel, string text)
    {
        var hits = new List<string>();
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            for (int p = 0; p < RetiredPatterns.Length; p++)
            {
                if (RetiredPatterns[p].pattern.IsMatch(line))
                    hits.Add($"{rel}:{i + 1} [{RetiredPatterns[p].label}]");
            }
        }
        return hits;
    }

    static bool HasAIMemoryTestOnlyNothingNewDecl(string text)
    {
        var root = CSharpSyntaxTree.ParseText(text).GetRoot();
        foreach (var cls in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
        {
            if (cls.Identifier.ValueText != "AIMemory") continue;
            foreach (var f in cls.Members.OfType<FieldDeclarationSyntax>())
                if (f.Declaration.Variables.Any(v => v.Identifier.ValueText == "TestOnlyNothingNew")) return true;
            foreach (var p in cls.Members.OfType<PropertyDeclarationSyntax>())
                if (p.Identifier.ValueText == "TestOnlyNothingNew") return true;
        }
        return false;
    }

    static void Mrg2_NoRetiredSymbolsOrTextReread()
    {
        var files = Directory.GetFiles(ScriptsDir, "*.cs", SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.Ordinal);
        var hits = new List<string>();

        foreach (string file in files)
        {
            string rel = Path.GetRelativePath(ScriptsDir, file).Replace('\\', '/');
            string text = File.ReadAllText(file);
            hits.AddRange(ScanRetiredPatterns(rel, text));
            if (HasAIMemoryTestOnlyNothingNewDecl(text))
                hits.Add($"{rel} [AIMemory.TestOnlyNothingNew decl]");
        }

        // Synthetic negative self-verification: each newly added retired pattern MUST fire when present.
        var negCases = new (string label, string snippet, bool checkDecl)[]
        {
            ("SeenTile", "class X { void F() { AIMemory.SeenTile(0, 0); } }", false),
            ("SeenCount", "class X { int F() => AIMemory.SeenCount(); }", false),
            ("VisitedCount", "class X { int F() => AIMemory.VisitedCount(); }", false),
            ("SnapshotSeen", "class X { void F() { AIMemory.SnapshotSeen(); } }", false),
            ("AIMemory.TestOnlyNothingNew", "class X { bool F() => AIMemory.TestOnlyNothingNew; }", false),
            ("AIMemory.TestOnlyNothingNew decl", "public static partial class AIMemory { public static bool TestOnlyNothingNew; }", true),
            ("CellsNow", "class X { void F() { var x = AIMemory.CellsNow(); } }", false),
            ("ExploreTargets", "class X { void F() { ExploreTargets(); } }", false),
            ("lExplore", "class X { public List<int> lExplore; }", false),
            ("AITravel.Novelty", "class X { int F() => AITravel.Novelty(default); }", false),
            ("Novelty( def", "class AITravel { internal static int Novelty(int2 t) => 0; }", false),
            ("Novelty( call", "class X { int F() => Novelty(p); }", false),
        };
        var negMissed = new List<string>();
        foreach (var nc in negCases)
        {
            bool caught = nc.checkDecl
                ? HasAIMemoryTestOnlyNothingNewDecl(nc.snippet)
                : ScanRetiredPatterns("neg.cs", nc.snippet).Count > 0;
            if (!caught) negMissed.Add(nc.label);
        }

        // Synthetic positive self-verification: live symbols that share substrings MUST NOT fire.
        var posCases = new (string label, string snippet)[]
        {
            ("AITravel.TestOnlyNothingNew", "public static partial class AITravel { internal static bool TestOnlyNothingNew; static bool F() => AITravel.TestOnlyNothingNew; }"),
            ("AITravel.SeenCellsNow", "class X { void F() { foreach (var c in AITravel.SeenCellsNow()) {} } }"),
            ("DeepForwardNovelty+NoveltyRect", "class X { int F() { var r = AIViewRect.NoveltyRect(a, b); return AITravel.DeepForwardNovelty(c, d) + g.ForwardAndTotalNovelty(0,0,1,0,0,0,1,1); } }"),
        };
        var posFalseHits = new List<string>();
        foreach (var pc in posCases)
        {
            if (ScanRetiredPatterns("pos.cs", pc.snippet).Count > 0 || HasAIMemoryTestOnlyNothingNewDecl(pc.snippet))
                posFalseHits.Add(pc.label);
        }

        Program.Check(hits.Count == 0 && negMissed.Count == 0 && posFalseHits.Count == 0,
            $"MRG2. Scripts/ has 0 retired symbols or text re-reads across {RetiredPatterns.Length} patterns (hits={hits.Count}, negMissed={negMissed.Count}, posFalse={posFalseHits.Count})"
            + (hits.Count > 0 ? " HITS: " + string.Join(", ", hits.Take(10)) : "")
            + (negMissed.Count > 0 ? " NEG_MISSED: " + string.Join(", ", negMissed) : "")
            + (posFalseHits.Count > 0 ? " POS_FALSE: " + string.Join(", ", posFalseHits) : ""));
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
