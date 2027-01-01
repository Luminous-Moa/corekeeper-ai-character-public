using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

// One fixture is read here and by the JS bridge. Parsing is not world validation.
public static class GoalContractTests
{
    public static void Run()
    {
        var kinds = AIGoalKinds.All;
        Program.Check(kinds.Count == Enum.GetValues(typeof(GoalKind)).Length
            && kinds.Select(x => x.Kind).Distinct().Count() == kinds.Count
            && kinds.All(x => Enum.IsDefined(typeof(GoalKind), x.Kind)), "every internal goal kind is registered once");
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "test", "fixtures", "goal-contract.json")));
        var root = doc.RootElement;
        var wire = root.GetProperty("wireNames").EnumerateArray().Select(x => x.GetString()).ToArray();
        Program.Check(kinds.Where(x => x.WireName != null).Select(x => x.WireName).SequenceEqual(wire), "C# external goal vocabulary matches the shared contract");
        Program.Check(AIGoalKinds.Of(GoalKind.None).WireName == null && AIGoalKinds.Of(GoalKind.Free).WireName == null
            && !AIGoalKinds.TryWire("free", out _) && !AIGoalKinds.TryWire("Gather", out _), "internal kinds and case changes are not wire goals");
        foreach (var row in root.GetProperty("hostWords").EnumerateObject())
        {
            var kind = (GoalKind)Enum.Parse(typeof(GoalKind), row.Name);
            var words = row.Value.EnumerateArray().Select(x => x.GetString()).ToArray();
            Program.Check(AIGoalKinds.Of(kind).HostWords.SequenceEqual(words)
                && words.All(w => AIGoalKinds.IsHostWord(kind, w)), "host aliases stay compatible: " + kind);
        }
        Program.Check(!AIGoalKinds.IsHostWord(GoalKind.Gather, "gather")
            && !AIGoalKinds.IsHostWord(GoalKind.None, "none"), "gather item fallback and no-goal commands stay separate");
        foreach (var c in root.GetProperty("cases").EnumerateArray())
        {
            if (c.GetProperty("bridgeError").ValueKind != JsonValueKind.Null) continue;
            var goal = c.GetProperty("goal");
            var answer = AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"set\",\"goal\":" + goal.GetRawText() + "}}").Answer;
            string d = goal.GetProperty("do").GetString();
            bool known = AIGoalKinds.TryWire(d, out var kind);
            int count = goal.TryGetProperty("count", out var countJ) && countJ.ValueKind != JsonValueKind.Null ? countJ.GetInt32() : -1;
            string item = goal.TryGetProperty("item", out var itemJ) ? itemJ.ToString() : null;
            string where = goal.TryGetProperty("where", out var whereJ) ? whereJ.ToString() : null;
            Program.Check(known && answer != null && answer.HasGoal && answer.GoalDo == d
                && answer.GoalCount == count && answer.GoalItem == item && answer.GoalWhere == where,
                c.GetProperty("name").GetString() + ": the mod reader retains the bridge goal without range normalization");
            if (c.TryGetProperty("max", out var max))
                Program.Check(AIGoalKinds.Of(kind).PlannerMaxCount == max.GetInt32(), c.GetProperty("name").GetString() + ": planner bound comes from the contract");
        }
        foreach (var c in root.GetProperty("experience").EnumerateArray())
        {
            var kind = (GoalKind)c.GetProperty("kind").GetInt32();
            Program.Check(AIGoalKinds.ExperienceKey(kind, c.GetProperty("item").GetString(), c.GetProperty("hasItem").GetBoolean())
                == c.GetProperty("key").GetString(), "experience key compatibility: " + c.GetProperty("key").GetString());
        }
        SleepUse(planner: File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIPlanner.cs")));
        // look / sort_chest / hunt / pickup / clear_floor: wire names (23..27), read strictly, shared other-field check
        var lookGoal = Goal("{\"do\":\"look\",\"where\":\"chest:3,5\",\"slot\":\"abc\"}");
        var pickupOk = Goal("{\"do\":\"pickup\",\"where\":\"tile:4,5\"}");
        var pickupOther = Goal("{\"do\":\"pickup\",\"where\":\"tile:4,5\",\"item\":\"Wood\"}");
        var pickupCountIs = Goal("{\"do\":\"pickup\",\"where\":\"tile:4,5\",\"count_is\":\"total\"}");
        var clearOk = Goal("{\"do\":\"clear_floor\",\"where\":\"rect:0,0,2,2\"}");
        var clearItemCountIs = Goal("{\"do\":\"clear_floor\",\"where\":\"rect:0,0,2,2\",\"item\":\"GroundSlime\",\"count_is\":\"total\",\"count\":null}");
        var clearBadItem = Goal("{\"do\":\"clear_floor\",\"where\":\"rect:0,0,2,2\",\"item\":123}");
        var clearOther = Goal("{\"do\":\"clear_floor\",\"where\":\"rect:0,0,2,2\",\"count\":3}");
        var clearAngle = Goal("{\"do\":\"clear_floor\",\"where\":\"rect:0,0,2,2\",\"angle\":90}");
        Program.Check((int)GoalKind.Look == 23 && (int)GoalKind.SortChest == 24 && (int)GoalKind.Hunt == 25 && (int)GoalKind.Pickup == 26 && (int)GoalKind.ClearFloor == 27
            && AIGoalKinds.TryWire("pickup", out var kPickup) && kPickup == GoalKind.Pickup && AIGoalKinds.Of(GoalKind.Pickup).HostWords.Count == 0
            && AIGoalKinds.TryWire("clear_floor", out var kClear) && kClear == GoalKind.ClearFloor && AIGoalKinds.Of(GoalKind.ClearFloor).HostWords.Count == 0
            && wire.Length >= 5 && wire[wire.Length - 5] == "look" && wire[wire.Length - 4] == "sort_chest" && wire[wire.Length - 3] == "hunt" && wire[wire.Length - 2] == "pickup" && wire[wire.Length - 1] == "clear_floor"
            && lookGoal.GoalWhere == "chest:3,5" && lookGoal.GoalSlot == -2 && lookGoal.GoalItem == null && lookGoal.GoalCount == -1
            && pickupOk.GoalWhere == "tile:4,5" && !pickupOk.GoalOtherField && pickupOther.GoalOtherField && !pickupCountIs.GoalOtherField
            && clearOk.GoalWhere == "rect:0,0,2,2" && clearOk.GoalItem == null && !clearOk.GoalOtherField && clearOk.GoalCount == -1
            && clearItemCountIs.GoalItem == "GroundSlime" && !clearItemCountIs.GoalOtherField && clearItemCountIs.GoalCount == -1
            && clearBadItem.GoalItem == AILifeGoalForm.InvalidSelector && clearOther.GoalOtherField && clearAngle.GoalOtherField
            && AIChestPointRules.Form(Step("{\"do\":\"sort_chest\",\"where\":\"area:0,0,32\"}")) == null
            && AIChestPointRules.Form(Step("{\"do\":\"sort_chest\",\"where\":\"area:0,0,32\",\"count\":2}")) == AIChestPointRules.SortFormError
            && AIChestPointRules.Form(Step("{\"do\":\"look\",\"where\":\"chest:3,5\",\"slot\":\"abc\"}")) == AIChestPointRules.LookFormError,
            "look / sort_chest / hunt / pickup / clear_floor: wire names (23..27), strict field reading, and shared WhereOnlyOtherField");
        // Preserve distinct boundary semantics in the production callers, not a new test-only validator.
        string planner = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIPlanner.cs"));
        string form = planner.Substring(planner.IndexOf("private static string StepForm"));
        form = form.Substring(0, form.IndexOf("// One goal against the world now"));
        string place = form.Substring(form.IndexOf("if (d == AIGoalKinds.Of(GoalKind.Place).WireName)"));
        Program.Check(place.Contains("s.Count > AIGoalKinds.Of(GoalKind.Place).PlannerMaxCount") && !place.Contains("s.Count <"),
            "later place step keeps the upper bound only; world-start validation stays separate");
        Program.Check(form.Contains("s.Count < 1 || s.Count > hi") && planner.Contains("AIPlaceGoal.CheckPlace(server, player, item, count, where)"),
            "inventory step lower bound and actual place-start validation are preserved");
    }

    static PlanAnswer Goal(string goalJson) => AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"set\",\"goal\":" + goalJson + "}}").Answer;
    static PlanStep Step(string stepJson) => AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"set\",\"plan\":[{\"do\":\"home\"}," + stepJson + "]}}").Answer.Plan[1];

    // sleep / use: the table rows, the strict field reading and the use form; the sleep form and the item lookup are the planner's
    // StepForm (run against the real StepForm in the execution tests)
    static void SleepUse(string planner)
    {
        var sleep = AIGoalKinds.Of(GoalKind.Sleep); var use = AIGoalKinds.Of(GoalKind.Use);
        Program.Check((int)GoalKind.Sleep == 21 && (int)GoalKind.Use == 22 && (int)GoalKind.Grave == 20
            && sleep.ItemMode == GoalItemMode.None && sleep.PlannerMaxCount == 0 && sleep.Completion == GoalCompletion.Feature && sleep.Feature == GoalFeature.None && sleep.NeedsProgress && sleep.ExperienceItem == GoalExperienceItem.None && sleep.HostWords.Count == 0
            && use.ItemMode == GoalItemMode.Required && use.PlannerMaxCount == int.MaxValue && use.Completion == GoalCompletion.Feature && use.Feature == GoalFeature.Inventory && use.NeedsProgress && use.ExperienceItem == GoalExperienceItem.Always && use.HostWords.Count == 0
            && AIGoalKinds.IsInventory(GoalKind.Use) && !AIGoalKinds.IsInventory(GoalKind.Sleep)
            && AIGoalKinds.TryWire("sleep", out var ks) && ks == GoalKind.Sleep && AIGoalKinds.TryWire("use", out var ku) && ku == GoalKind.Use,
            "sleep / use rows: after Grave (numbers kept), no host words, use is an inventory kind and sleep is not");
        Program.Check(AIInventoryGoalForm.CountFor(GoalKind.Use, -1) == 1 && AIInventoryGoalForm.CountFor(GoalKind.Use, 1) == 1 && AIInventoryGoalForm.CountFor(GoalKind.Sleep, -1) == -1,
            "use counts one when left out; sleep keeps no count");

        var g = Goal("{\"do\":\"use\",\"item\":\"HealingPotion\",\"slot\":3}");
        var g0 = Goal("{\"do\":\"use\",\"item\":\"HealingPotion\",\"slot\":null,\"count\":null,\"where\":null}");
        var gBad = Goal("{\"do\":\"use\",\"item\":5,\"slot\":-1,\"count\":0,\"where\":3,\"keep\":1.5}");
        var gSleep = Goal("{\"do\":\"sleep\",\"item\":\"Bed\",\"count\":1,\"slot\":\"2\"}");
        var gSleepEmpty = Goal("{\"do\":\"sleep\",\"item\":\"\",\"where\":\"null\"}");
        var gSleepNull = Goal("{\"do\":\"sleep\",\"item\":null,\"where\":null}");
        var gUseEmpty = Goal("{\"do\":\"use\",\"item\":\"\",\"where\":\"\"}");
        var gUseNullStr = Goal("{\"do\":\"use\",\"item\":\"null\",\"where\":\"null\"}");
        Program.Check(g.GoalItem == "HealingPotion" && g.GoalSlot == 3 && g.GoalCount == -1 && g.GoalWhere == null && g.GoalKeep == -1
            && g0.GoalSlot == -1 && g0.GoalCount == -1 && g0.GoalWhere == null
            && gBad.GoalItem == AILifeGoalForm.InvalidSelector && gBad.GoalSlot == -2 && gBad.GoalCount == -2 && gBad.GoalWhere == AILifeGoalForm.InvalidSelector && gBad.GoalKeep == -2
            && gSleep.GoalItem == "Bed" && gSleep.GoalCount == 1 && gSleep.GoalSlot == -2
            && gSleepEmpty.GoalItem == AILifeGoalForm.InvalidSelector && gSleepEmpty.GoalWhere == AILifeGoalForm.InvalidSelector
            && gSleepNull.GoalItem == null && gSleepNull.GoalWhere == null
            && gUseEmpty.GoalItem == AILifeGoalForm.InvalidSelector && gUseEmpty.GoalWhere == AILifeGoalForm.InvalidSelector
            && gUseNullStr.GoalItem == AILifeGoalForm.InvalidSelector && gUseNullStr.GoalWhere == AILifeGoalForm.InvalidSelector,
            "sleep / use goal fields: item/where reject empty/\"null\" as InvalidSelector while allowing JSON null omission; slot/keep/count strict");

        var ok = new[] { "{\"do\":\"use\",\"item\":\"HealingPotion\"}", "{\"do\":\"use\",\"item\":\"HealingPotion\",\"slot\":0,\"count\":1}", "{\"do\":\"use\",\"item\":\"HealingPotion\",\"count\":2}", "{\"do\":\"use\",\"item\":\"HealingPotion\",\"slot\":3,\"count\":5}", "{\"do\":\"use\",\"item\":\"HealingPotion\",\"slot\":null,\"where\":null,\"all\":null,\"slots\":null}" };
        var bad = new[] { "{\"do\":\"use\"}", "{\"do\":\"use\",\"item\":7}", "{\"do\":\"use\",\"item\":\"\"}", "{\"do\":\"use\",\"item\":\"null\"}",
            "{\"do\":\"use\",\"item\":\"HealingPotion\",\"where\":\"\"}", "{\"do\":\"use\",\"item\":\"HealingPotion\",\"where\":\"null\"}",
            "{\"do\":\"use\",\"item\":\"HealingPotion\",\"slot\":-1}", "{\"do\":\"use\",\"item\":\"HealingPotion\",\"slot\":1.5}", "{\"do\":\"use\",\"item\":\"HealingPotion\",\"where\":\"chest:1,2\"}",
            "{\"do\":\"use\",\"item\":\"HealingPotion\",\"keep\":0}", "{\"do\":\"use\",\"item\":\"HealingPotion\",\"slots\":[3]}", "{\"do\":\"use\",\"item\":\"HealingPotion\",\"slots\":\"3\"}",
            "{\"do\":\"use\",\"item\":\"HealingPotion\",\"all\":false}", "{\"do\":\"use\",\"item\":\"HealingPotion\",\"all\":\"yes\"}" };
        var badCount = new[] { "{\"do\":\"use\",\"item\":\"HealingPotion\",\"count\":0}", "{\"do\":\"use\",\"item\":\"HealingPotion\",\"count\":-1}" };
        var pFirstBad = AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"set\",\"plan\":[{\"do\":\"use\",\"item\":\"HealingPotion\",\"where\":\"\"},{\"do\":\"sleep\",\"item\":\"null\"}]}}").Answer.Plan;
        Program.Check(ok.All(j => AIInventoryGoalForm.Check(Step(j)) == null) && bad.All(j => AIInventoryGoalForm.Check(Step(j)) == AIInventoryGoalForm.UseFormError)
            && badCount.All(j => AIInventoryGoalForm.Check(Step(j)) == AIInventoryGoalForm.UseCountError)
            && AIInventoryGoalForm.Check(pFirstBad[0]) == AIInventoryGoalForm.UseFormError
            && pFirstBad[1].Item == AILifeGoalForm.InvalidSelector,
            $"use/sleep plan step form: positive integer count accepted, non-positive count rejected, empty/\"null\" forbidden fields rejected on standalone goal, first plan step, and later plan steps");

        string form = planner.Substring(planner.IndexOf("private static string StepForm"));
        string check = planner.Substring(planner.IndexOf("private static string CheckGoal("));
        int directSleep = check.IndexOf("if (d == AIGoalKinds.Of(GoalKind.Sleep).WireName) return StepForm(formStep);");
        int directUse = check.IndexOf("if (d == AIGoalKinds.Of(GoalKind.Use).WireName) return StepForm(formStep) ?? SlotPinWhy(server, player, st);");
        int inventory = check.IndexOf("if (AIGoalKinds.TryWire(d, out var ik) && (AIGoalKinds.IsInventory(ik)");
        Program.Check(directSleep > 0 && directUse > directSleep && inventory > directUse && form.IndexOf("GoalKind.Use).WireName") < form.IndexOf("AIGoalKinds.IsInventory(ik)")
            && form.Contains("\"잠자기는 인자를 받지 않음\"") && form.Contains("AIInventoryGoalForm.Check(s) ?? (AIBrain.TryDeclaredItemPublic(s.Item ?? \"\", out _, out _) ? null : $\"모르는 품목 '{s.Item}'\")"),
            "CheckGoal sends sleep and use to StepForm before the inventory check; StepForm checks sleep form, use form, then strict declared ObjectID item");

        Program.Check(AIBedChoice.First(new List<(bool, bool)>(), out string w0) == -1 && w0 == AIBedChoice.NoneInView
            && AIBedChoice.First(new List<(bool, bool)> { (true, false), (true, false) }, out string w1) == -1 && w1 == AIBedChoice.AllTaken
            && AIBedChoice.First(new List<(bool, bool)> { (true, false), (false, false), (true, true) }, out string w2) == 1 && w2 == null
            && AIBedChoice.First(new List<(bool, bool)> { (true, false), (true, true), (false, false) }, out _) == 1,
            "bed choice: the first (nearest) bed that is mine or free; no bed in view and all claimed by others are told apart");
    }
}
