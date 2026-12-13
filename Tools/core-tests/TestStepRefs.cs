// TestStepRefs — the step references the event tests give (StepRefFact): a plan step read from its words, a goal from its values.
using System;
using System.Collections.Generic;

public static class TestStepRefs
{
    // the plan step whose words are these: "do [item [count]] [where] [mode=…] [second=…]"; words of another form are one do word.
    // The step's Text is the words exactly (checked).
    public static PlanStep Step(string words)
    {
        var t = (words ?? "").Split(' ');
        PlanStep s = null;
        if (t.Length >= 1 && t[0] != "")
        {
            string item = t.Length > 1 && !t[1].Contains("=") ? t[1] : null;
            int at = item == null ? 1 : 2, count = 0;
            if (item != null && t.Length > 2 && int.TryParse(t[2], out int n) && n > 0) { count = n; at = 3; }
            string where = null, mode = null, second = null; bool ok = true;
            for (int i = at; i < t.Length; i++)
            {
                if (t[i].StartsWith("mode=", StringComparison.Ordinal)) mode = t[i].Substring(5);
                else if (t[i].StartsWith("second=", StringComparison.Ordinal)) second = t[i].Substring(7);
                else if (where == null && mode == null && second == null) where = t[i];
                else ok = false;
            }
            if (ok) s = new PlanStep(t[0], item, count, where, mode: mode, second: second);
        }
        if (s == null || s.Text != (words ?? "")) s = new PlanStep(words ?? "", null, 0);
        if (s.Text != (words ?? "")) throw new InvalidOperationException($"TestStepRefs.Step: '{words}' is not a step's words");
        return s;
    }
    public static StepRefFact Ref(string words) => StepRefFact.Of(Step(words));
    public static List<StepRefFact> Refs(params string[] words)
    {
        var l = new List<StepRefFact>();
        foreach (var w in words) l.Add(Ref(w));
        return l;
    }
    public static GoalRefFact Goal(GoalKind kind, string item = null, int count = 0, string itemName = "", string mode = "", string where = "", int slot = -1, int[] slots = null, bool all = false)
        => new GoalRefFact(kind, item ?? "None", item != null, itemName, count, -1, -1, -1, slot, slots, all, where, mode, "", false);
    public static StepRefFact GoalRef(GoalKind kind, string item = null, int count = 0, string itemName = "", string mode = "", string where = "")
        => StepRefFact.Of(Goal(kind, item, count, itemName, mode, where));
}
