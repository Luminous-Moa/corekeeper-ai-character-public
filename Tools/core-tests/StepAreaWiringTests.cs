// STEPAREA: the step script areas as the brain wires them — the _stepAreas table of AIBrain.StepScript.cs read as it is
// written (its order and what puts each area in charge), and the goal kinds the five areas with rules own
// (*StepRules.It.Owns): every real goal kind has exactly one owner.
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class StepAreaWiringTests
{
    // the areas that own goal kinds, in the order _stepAreas asks them ("none" owns no goal kind)
    static readonly (string Area, Func<GoalKind, bool> Owns)[] Owners =
    {
        ("gather", GatherStepRules.It.Owns), ("craft", CraftStepRules.It.Owns), ("move", MoveStepRules.It.Owns),
        ("farm", FarmStepRules.It.Owns), ("maintenance", MaintenanceStepRules.It.Owns),
    };

    // the area that owns a goal kind: "" none, "a+b" more than one
    internal static string OwnerOf(GoalKind kind) => string.Join("+", Owners.Where(o => o.Owns(kind)).Select(o => o.Area));

    // _stepAreas as written: each entry's Name and the body of its InCharge
    internal static List<(string Name, string InCharge)> Areas()
    {
        var root = RoslynRules.Parse("AIBrain.StepScript.cs");
        var field = root.DescendantNodes().OfType<FieldDeclarationSyntax>()
            .Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == "_stepAreas"));
        var table = (InitializerExpressionSyntax)field.Declaration.Variables.Single().Initializer.Value;
        var areas = new List<(string, string)>();
        foreach (var entry in table.Expressions.OfType<ObjectCreationExpressionSyntax>())
        {
            string name = "", inCharge = "";
            foreach (var set in entry.Initializer.Expressions.OfType<AssignmentExpressionSyntax>())
            {
                string member = RoslynRules.Compact(set.Left);
                if (member == "Name" && set.Right is LiteralExpressionSyntax lit) name = lit.Token.ValueText;
                if (member == "InCharge" && set.Right is LambdaExpressionSyntax lambda) inCharge = RoslynRules.Compact(lambda.Body);
            }
            areas.Add((name, inCharge));
        }
        return areas;
    }

    // the areas' names in the order they are asked
    internal static List<string> AreaNames() => Areas().ConvertAll(a => a.Name);

    public static void Run()
    {
        var want = new[]
        {
            ("gather", "GatherScriptInCharge"),
            ("craft", "CraftScriptInCharge||IdleInCharge||TidyWaitInCharge"),
            ("move", "MoveScriptInCharge"),
            ("farm", "FarmScriptInCharge"),
            ("maintenance", "MaintenanceScriptInCharge"),
            ("none", "NoneIssueInCharge"),
        };
        var areas = Areas();
        Program.Check(areas.Count == want.Length && areas.Select(a => a.Name).SequenceEqual(want.Select(w => w.Item1)),
            "STEPAREA order: _stepAreas asks six areas in the order gather, craft, move, farm, maintenance, none: " + string.Join(", ", areas.Select(a => a.Name)));
        for (int i = 0; i < want.Length; i++)
        {
            string got = i < areas.Count ? areas[i].InCharge : "(no entry)";
            Program.Check(got == want[i].Item2, $"STEPAREA in charge: '{want[i].Item1}' is in charge by {want[i].Item2} (written: {got})");
        }

        var real = Enum.GetValues(typeof(GoalKind)).Cast<GoalKind>().Where(k => k != GoalKind.None && k != GoalKind.Free).ToList();
        var unowned = real.Where(k => OwnerOf(k) == "").ToList();
        var shared = real.Where(k => OwnerOf(k).Contains("+")).ToList();
        Program.Check(unowned.Count == 0, "STEPAREA owners: every real goal kind has an owning area (none: " + string.Join(", ", unowned) + ")");
        Program.Check(shared.Count == 0, "STEPAREA owners: no real goal kind has two owning areas (" + string.Join(", ", shared.Select(k => k + "=" + OwnerOf(k))) + ")");
        Program.Check(OwnerOf(GoalKind.None) == "", "STEPAREA owners: no goal (GoalKind.None) belongs to no area with rules: " + OwnerOf(GoalKind.None));
        Program.Check(Owners.Select(o => o.Area).SequenceEqual(areas.Take(Owners.Length).Select(a => a.Name)) && Owners.All(o => real.Any(o.Owns)),
            "STEPAREA owners: the five areas with rules are the first five of _stepAreas, and each owns a goal kind");

        // the gather area's goal test is written as a direct comparison: it names the same kinds as GatherStepRules.Owns
        var gatherGoal = RoslynRules.Parse("AIBrain.GatherScript.cs").DescendantNodes().OfType<PropertyDeclarationSyntax>()
            .Single(p => p.Identifier.ValueText == "GatherScriptGoal");
        var gatherOwned = real.Where(GatherStepRules.It.Owns).ToList();
        Program.Check(gatherGoal.ExpressionBody != null && RoslynRules.Compact(gatherGoal.ExpressionBody.Expression) == "Goal.kind==GoalKind.Gather"
            && gatherOwned.Count == 1 && gatherOwned[0] == GoalKind.Gather,
            "STEPAREA owners: GatherScriptGoal (Goal.kind == GoalKind.Gather) and GatherStepRules.Owns name the same goal kinds: " + string.Join(", ", gatherOwned));
    }
}
