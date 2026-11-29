using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

internal static class BasePlanSources
{
    static string Scripts => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
    static string WithoutComments(string source) => Regex.Replace(source.Replace("\r\n", "\n"), @"//[^\n]*", "");
    static readonly ConcurrentDictionary<string, string> Owners = new ConcurrentDictionary<string, string>();
    static string Owner(string file) => Owners.GetOrAdd(file, name => WithoutComments(File.ReadAllText(Path.Combine(Scripts, name))));
    internal static string World => Owner("AIBasePlan.cs");
    internal static string Judge => Owner("AIBasePlan.Judge.cs");
    internal static string Farm => Owner("AIBasePlan.Farm.cs");
    internal static string Moves => Owner("AIBasePlan.Moves.cs");
    internal static string Placement => Owner("AIBasePlan.Placement.cs");
    internal static string Widen => Owner("AIBasePlan.Widen.cs");
    internal static string Commands => Owner("AIBasePlan.Commands.cs");

    // Type-wide absence/count checks must also see any future partial. Local wiring checks
    // read the specific owner instead.
    static readonly Lazy<string> Code = new Lazy<string>(() =>
    {
        var sources = Directory.GetFiles(Scripts, "*.cs", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.Ordinal).Select(File.ReadAllText)
            .Where(source => Regex.IsMatch(source, @"^\s*public\s+static\s+partial\s+class\s+AIBasePlan\b", RegexOptions.Multiline));
        return WithoutComments(string.Join("\n", sources));
    });
    internal static string AllCode => Code.Value;

    internal static bool OnlyFiles(string scripts, List<string> files, params string[] names) =>
        files.Count == names.Length && names.All(name => files.Any(path => IsFile(scripts, path, name)));

    internal static bool IsFile(string scripts, string path, params string[] names) =>
        names.Any(name => string.Equals(Path.GetFullPath(path), Path.GetFullPath(Path.Combine(scripts, name)), StringComparison.OrdinalIgnoreCase));
}
