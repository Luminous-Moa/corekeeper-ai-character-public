// EG: the upper LLM's secondary goals and step adjustments (Core/AIExtraGoals, AIPlanProtocol "step"/"extra"),
// 2026-11-08 work/2026-11/2026-11-08-목표계층-선택지정리/design.md. No caps on list length or counts.
using System;
using System.Collections.Generic;

public static class ExtraGoalTests
{
    public static void Run()
    {
        // parser: step count / stop, extra list (bad entries kept as Count -2 for the planner to name)
        var a = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"keep\",\"step\":{\"count\":20},\"extra\":[{\"item\":\"Wood\",\"count\":30,\"why\":\"횃불\"},{\"item\":\"TinOre\",\"count\":12},{\"item\":\"Bad\",\"count\":0},7]}}").Answer;
        Program.Check(a.HasStep && a.StepCount == 20 && !a.StepStop, "parse: step.count 20");
        Program.Check(a.Extra != null && a.Extra.Count == 4 && a.Extra[0].Item == "Wood" && a.Extra[0].Count == 30 && a.Extra[0].Why == "횃불"
            && a.Extra[1].Why == "" && a.Extra[2].Count == -2 && a.Extra[3].Item == null && a.Extra[3].Count == -2, "parse: extra entries (bad count -2, non-object kept empty)");
        var b = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"keep\",\"step\":{\"stop\":true}}}").Answer;
        Program.Check(b.HasStep && b.StepStop && b.StepCount == -1 && b.Extra == null, "parse: step.stop, no extra field = null (unchanged)");
        var c = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"keep\",\"extra\":[]}}").Answer;
        Program.Check(!c.HasStep && c.Extra != null && c.Extra.Count == 0, "parse: extra [] = clear, no step");
        var d = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"keep\",\"step\":{\"count\":2.5}}}").Answer;
        Program.Check(d.HasStep && d.StepCount == -2, "parse: non-integer step.count reads -2");

        // Valid: unknown items, non-positive counts and duplicates are named; no cap on the number kept
        var many = new List<ExtraGoal>();
        for (int i = 0; i < 12; i++) many.Add(new ExtraGoal { Item = "Item" + i, Count = 1000 + i });
        many.Add(new ExtraGoal { Item = "Nope", Count = 3 }); many.Add(new ExtraGoal { Item = "Item0", Count = 5 }); many.Add(new ExtraGoal { Item = "Item1", Count = -2 });
        // review 작은 것 1: aliases are stored as the canonical ObjectID name; duplicates are judged after mapping
        var aliases = AIExtraGoalList.Valid(new List<ExtraGoal> { new ExtraGoal { Item = "copperore", Count = 8 }, new ExtraGoal { Item = "구리", Count = 3 }, new ExtraGoal { Item = "wood", Count = 5 } },
            it => it == "copperore" || it == "구리" ? "CopperOre" : it == "wood" ? "Wood" : null, out var aliasDropped);
        Program.Check(aliases.Count == 2 && aliases[0].Item == "CopperOre" && aliases[1].Item == "Wood" && AIExtraGoalList.DropText(aliasDropped).Contains("중복"),
            "EG 작은 것 1: alias items are stored as ObjectID names (copperore -> CopperOre), an alias duplicate is dropped");
        var ok = AIExtraGoalList.Valid(many, it => it != "Nope", out var dropped);
        Program.Check(ok.Count == 12 && AIExtraGoalList.DropText(dropped) == "Nope, Item0(중복), Item1", "Valid: 12 kept (no cap), unknown / duplicate / bad count named");
        Program.Check(dropped.Count == 3 && dropped[0].Kind == ExtraDropKind.UnknownItem && dropped[0].Raw == "Nope" && dropped[0].Count == 3
            && dropped[1].Kind == ExtraDropKind.Duplicate && dropped[1].Raw == "Item0" && dropped[2].Kind == ExtraDropKind.BadCount && dropped[2].Count == -2,
            "Valid: the entries left out are values in the answer's order (item as written, why, count)");
        AIExtraGoalList.Valid(new List<ExtraGoal> { null, new ExtraGoal { Item = "", Count = 2 }, new ExtraGoal { Item = null, Count = 1 } }, it => true, out var noItem);
        Program.Check(noItem.Count == 3 && noItem.TrueForAll(x => x.Kind == ExtraDropKind.NoItem) && AIExtraGoalList.DropText(noItem) == "?, , ?",
            "Valid: a null entry and a missing item read '?', an empty item stays empty (the words as before)");

        // Replace / View: filled is sticky; same item+count keeps filled; changed count starts unfilled; [] clears
        var list = new AIExtraGoalList();
        string ch = list.Replace(new List<ExtraGoal> { new ExtraGoal { Item = "Wood", Count = 10, Why = "횃불" }, new ExtraGoal { Item = "TinOre", Count = 5 } });
        Program.Check(ch == "없음 -> Wood 10, TinOre 5" && list.Count == 2, "Replace: change note");
        var bag = new Dictionary<string, int> { ["Wood"] = 12, ["TinOre"] = 1 };
        var v = list.View(it => bag.TryGetValue(it, out int n) ? n : 0);
        Program.Check(v[0].Filled && v[0].Have == 12 && !v[1].Filled && v[1].Have == 1, "View: Wood 12/10 filled, TinOre 1/5 not");
        bag["Wood"] = 3;
        v = list.View(it => bag.TryGetValue(it, out int n) ? n : 0);
        Program.Check(v[0].Filled && v[0].Have == 3, "View: filled stays after the bag drops (until the list changes)");
        list.Replace(new List<ExtraGoal> { new ExtraGoal { Item = "Wood", Count = 10 }, new ExtraGoal { Item = "TinOre", Count = 5 } });
        Program.Check(list.Items[0].Filled, "Replace: the same item and count keeps filled");
        list.Replace(new List<ExtraGoal> { new ExtraGoal { Item = "Wood", Count = 20 } });
        Program.Check(!list.Items[0].Filled && list.Count == 1, "Replace: a changed count starts unfilled, missing entries go");
        Program.Check(list.Replace(new List<ExtraGoal> { new ExtraGoal { Item = "Wood", Count = 20 } }) == "", "Replace: no change, empty note");
        string json = list.ReportJson(it => 7, s => s);
        Program.Check(json == "[{\"item\":\"Wood\",\"count\":20,\"have\":7,\"filled\":false,\"why\":\"\"}]", "ReportJson shape");
        list.Replace(new List<ExtraGoal>());
        Program.Check(list.Count == 0 && list.ReportJson(it => 0, s => s) == "[]", "Replace []: clears");

        // step.count rules
        Program.Check(AIStepRules.CountCheck(true, true, 5, 20, -1) == null, "count: raise 8 -> 20 with 5 acquired");
        Program.Check(AIStepRules.CountCheck(true, true, 5, 5, -1) == null, "count: equal to acquired is taken (the program completes the step)");
        // 목표 수 규칙 개정 3 S6: a count below what is acquired is taken too (the program completes the step), not refused
        Program.Check(AIStepRules.CountCheck(true, true, 5, 4, -1) == null, "count: below acquired is taken (S6: the step completes, no refusal)");
        Program.Check(AIStepRules.CountCheck(true, true, 0, 1000000, -1) == null, "count: no quantity cap");
        Program.Check(AIStepRules.CountCheck(true, true, 0, 12, 10)?.Contains("max_count") == true, "count: the host's explicit max_count still holds");
        Program.Check(AIStepRules.CountCheck(true, false, 0, 12, -1) != null && AIStepRules.CountCheck(false, true, 0, 12, -1) != null, "count: refused for a non-countable step and with no step");
        Program.Check(AIStepRules.Close(7, 8) && AIStepRules.Close(16, 20) && !AIStepRules.Close(10, 20) && !AIStepRules.Close(8, 8), "close: 2 or fewer left, or a fifth or less; not when done");
    }
}
