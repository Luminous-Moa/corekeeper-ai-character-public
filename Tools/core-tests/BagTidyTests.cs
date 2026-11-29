using System;
using System.IO;
using System.Linq;

public static partial class BagTidyTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "BAGTIDY " + what);
    internal static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void RunX0()
    {
        var fields = AIWFields.Parse().Values.Where(line => line.Kind == AIWFields.S || line.Kind == AIWFields.M).ToList();
        var conditional = new[] { "AIPlanner.State.BagStash", "AIPlanner.State.HostHeld", "AIPlanner.State.TidyWait", "AIPlanner.State.UnusedAsked" };
        var omitted = fields.Where(line => !AIWFields.Captured(line, false)).Select(line => line.Key).OrderBy(key => key, StringComparer.Ordinal);
        Check(omitted.SequenceEqual(conditional) && fields.All(line => AIWFields.Captured(line, true)),
            "X0 W: chest sorting captures the four planner fields together, and every other scene field is available either way");
        Check(!AIWFields.Captured(new AIWFields.Line { Key = "x", Kind = "S", Why = "켬에서만(nosuch): x" }, true),
            "X0 W: a scene field with an unknown capture condition is omitted");
    }
}
