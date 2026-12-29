// CP: look / sort_chest — the goal kinds, the strict reading of their fields, the step form, the where's four forms and the goal's
// stored where, which known chest a where names (Core/AIChestPoint.cs), how an errand's end is read (DirectStepRules), the ① rules'
// direct step for them, and the wiring the brain, the goals and the inventory skill keep (read from the source).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

public static class ChestPointTests
{
    static void Check(bool cond, string msg) => Program.Check(cond, msg);
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static PlanAnswer Goal(string goalJson) => AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"set\",\"goal\":" + goalJson + "}}").Answer;
    // the answer's one goal as the step the planner makes of it (AIPlanner.Apply)
    static PlanStep GoalStep(string goalJson)
    {
        var a = Goal(goalJson);
        return new PlanStep(a.GoalDo, a.GoalItem, a.GoalCount, a.GoalWhere, a.GoalKeep, a.GoalSlot, a.GoalMode, a.GoalSecond, a.GoalMaxCount, a.GoalMaxOrder)
        { CountIs = a.GoalCountIs, Slots = a.GoalSlots, All = a.GoalAll, SlotsInvalid = a.GoalSlotsInvalid, AllInvalid = a.GoalAllInvalid, AllGiven = a.GoalAllGiven, CountGiven = a.GoalCountGiven, OtherField = a.GoalOtherField };
    }
    static PlanStep Step(string stepJson) => AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"set\",\"plan\":[{\"do\":\"home\"}," + stepJson + "]}}").Answer.Plan[1];
    static ChestPointRow Row(int x, int y, float dist, long opened = 0, int used = 0, bool confirmed = false, bool inMain = false)
        => new ChestPointRow { X = x, Y = y, Dist = dist, OpenedUnix = opened, Used = used, Confirmed = confirmed, InMainBase = inMain };
    static string At(ChestPointPick p) => p.Found ? $"{p.X},{p.Y}" : "none";

    public static void Run()
    {
        Kinds();
        StrictFields();
        WhereForms();
        Scope();
        PickLook();
        PickSort();
        Classify();
        DecideDirect();
        Wiring();
        LookReportScene.Tests.Run();   // look → AIBase.NoteLooked → the report facts' chest rows → the chests lines (the product's code, srccut)
    }

    static void Kinds()
    {
        var look = AIGoalKinds.Of(GoalKind.Look); var sort = AIGoalKinds.Of(GoalKind.SortChest);
        Check((int)GoalKind.Use == 22 && (int)GoalKind.Look == 23 && (int)GoalKind.SortChest == 24
            && look.WireName == "look" && sort.WireName == "sort_chest"
            && look.ItemMode == GoalItemMode.None && sort.ItemMode == GoalItemMode.None && look.PlannerMaxCount == 0 && sort.PlannerMaxCount == 0
            && look.Completion == GoalCompletion.Feature && look.Feature == GoalFeature.None && sort.Feature == GoalFeature.None
            && look.ExperienceItem == GoalExperienceItem.None && sort.ExperienceItem == GoalExperienceItem.None && look.HostWords.Count == 0 && sort.HostWords.Count == 0
            && !AIGoalKinds.IsInventory(GoalKind.Look) && !AIGoalKinds.IsInventory(GoalKind.SortChest)
            && AIGoalKinds.TryWire("look", out var kl) && kl == GoalKind.Look && AIGoalKinds.TryWire("sort_chest", out var ks) && ks == GoalKind.SortChest
            && AIGoalKinds.ExperienceKey(GoalKind.Look, "None", false) == "look" && AIGoalKinds.ExperienceKey(GoalKind.SortChest, "Wood", true) == "sort_chest"
            && AIInventoryGoalForm.CountFor(GoalKind.Look, -1) == -1 && AIInventoryGoalForm.CountFor(GoalKind.SortChest, -1) == -1,
            "CP1 look / sort_chest rows: after Use (23, 24), no item, no host words, no bag goal, the bare experience key");
        Check(StepAreaWiringTests.OwnerOf(GoalKind.Look) == "craft" && StepAreaWiringTests.OwnerOf(GoalKind.SortChest) == "craft"
            && CraftStepRules.It.Owns(GoalKind.Look) && CraftStepRules.It.Owns(GoalKind.SortChest) && !MoveStepRules.It.Owns(GoalKind.Look) && !MoveStepRules.It.Owns(GoalKind.SortChest),
            "CP1 owners: the craft area alone owns look and sort_chest");
        Check(AIFacilityAct.Act(GoalKind.Look, "") == "" && AIFacilityAct.Act(GoalKind.SortChest, "") == ""
            && !DirectStepRules.SkipsEat(GoalKind.Look) && !DirectStepRules.SkipsEat(GoalKind.SortChest) && DirectStepRules.SkipsEat(GoalKind.Sleep) && DirectStepRules.SkipsEat(GoalKind.Use),
            "CP1 look / sort_chest are no facility act (no facility failure record), and do not skip meals as sleep / use do");
        Check(AIGoalText.Format(new GoalRefFact(GoalKind.Look, "None", false, "", 0, -1, -1, -1, -1, null, false, "chest:118,-42", "", "", false)) == "상자 chest:118,-42 열어 보기"
            && AIGoalText.Format(new GoalRefFact(GoalKind.SortChest, "None", false, "", 0, -1, -1, -1, -1, null, false, "area:0,0,32", "", "", false)) == "상자 area:0,0,32 정렬"
            && AIChestPointRules.PickedNote(3, 5) == "고른 상자 chest:3,5",
            "CP1 goal words: '상자 <where> 열어 보기' / '상자 <where> 정렬'; an area goal's picked chest is its note");
    }

    static void StrictFields()
    {
        var ok = Goal("{\"do\":\"look\",\"where\":\"chest:118,-42\"}");
        var nulls = Goal("{\"do\":\"sort_chest\",\"where\":\"area:0,0,32\",\"item\":null,\"count\":null,\"slot\":null,\"keep\":null}");
        var bad = Goal("{\"do\":\"look\",\"where\":7,\"item\":5,\"slot\":\"abc\",\"count\":\"2\",\"keep\":1.5}");
        var empty = Goal("{\"do\":\"sort_chest\",\"where\":\"\",\"item\":\"null\",\"slot\":-1,\"count\":0}");
        Check(ok.GoalWhere == "chest:118,-42" && ok.GoalItem == null && ok.GoalCount == -1 && ok.GoalSlot == -1 && ok.GoalKeep == -1
            && nulls.GoalWhere == "area:0,0,32" && nulls.GoalItem == null && nulls.GoalCount == -1 && nulls.GoalSlot == -1 && nulls.GoalKeep == -1
            && bad.GoalWhere == AILifeGoalForm.InvalidSelector && bad.GoalItem == AILifeGoalForm.InvalidSelector && bad.GoalSlot == -2 && bad.GoalCount == -2 && bad.GoalKeep == -2
            && empty.GoalWhere == AILifeGoalForm.InvalidSelector && empty.GoalItem == AILifeGoalForm.InvalidSelector && empty.GoalSlot == -2 && empty.GoalCount == -2,
            "CP2 look / sort_chest fields are read strictly: a wrong type or value (slot \"abc\", count \"2\", where 7, where \"\") stays apart from a field left out");

        var good = new[]
        {
            "{\"do\":\"look\",\"where\":\"chest:118,-42\"}", "{\"do\":\"look\",\"where\":\"chest:Chest@3,5\"}", "{\"do\":\"look\",\"where\":\"area:96,-64,32\"}",
            "{\"do\":\"look\",\"where\":\"base:area:0,0,16\"}", "{\"do\":\"sort_chest\",\"where\":\"chest:0,0\",\"item\":null,\"count\":null,\"slot\":null,\"keep\":null,\"slots\":null,\"all\":null,\"mode\":null,\"second\":null}",
        };
        var wrong = new[]
        {
            "{\"do\":\"look\"}", "{\"do\":\"look\",\"where\":null}", "{\"do\":\"look\",\"where\":\"\"}", "{\"do\":\"look\",\"where\":7}", "{\"do\":\"look\",\"where\":\"base\"}",
            "{\"do\":\"look\",\"where\":\"base:main\"}", "{\"do\":\"look\",\"where\":\"chest:3\"}", "{\"do\":\"look\",\"where\":\"area:1,2\"}", "{\"do\":\"look\",\"where\":\"area:1,2,0\"}",
            "{\"do\":\"look\",\"where\":\"chest:3,5\",\"item\":\"Wood\"}", "{\"do\":\"look\",\"where\":\"chest:3,5\",\"count\":1}", "{\"do\":\"look\",\"where\":\"chest:3,5\",\"slot\":0}",
            "{\"do\":\"look\",\"where\":\"chest:3,5\",\"slot\":\"abc\"}", "{\"do\":\"look\",\"where\":\"chest:3,5\",\"keep\":0}", "{\"do\":\"look\",\"where\":\"chest:3,5\",\"slots\":[1]}",
            "{\"do\":\"look\",\"where\":\"chest:3,5\",\"all\":false}", "{\"do\":\"look\",\"where\":\"chest:3,5\",\"all\":\"yes\"}", "{\"do\":\"look\",\"where\":\"chest:3,5\",\"mode\":\"fast\"}",
        };
        var badLook = wrong.Where(j => AIChestPointRules.Form(Step(j)) != AIChestPointRules.LookFormError).ToList();
        var badSort = wrong.Select(j => j.Replace("\"do\":\"look\"", "\"do\":\"sort_chest\"")).Where(j => AIChestPointRules.Form(Step(j)) != AIChestPointRules.SortFormError).ToList();
        var notOk = good.Where(j => AIChestPointRules.Form(Step(j)) != null).ToList();
        Check(notOk.Count == 0 && badLook.Count == 0 && badSort.Count == 0,
            $"CP2 step form: a where of one of the four forms and no other field ({good.Length} taken, {wrong.Length} refused for each verb): taken-but-refused [{string.Join(" | ", notOk)}] look-not-refused [{string.Join(" | ", badLook)}] sort-not-refused [{string.Join(" | ", badSort)}]");

        // the keys the two verbs may carry: the table the bridge reads too (protocol.test.mjs reads the same file) — a key outside
        // it is a field given unless its value is a JSON null, as the one goal and as a plan step
        using (var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "test", "fixtures", "chest-point-shape.json"))))
        {
            var off = new List<string>(); int cases = 0, taken = 0;
            foreach (var c in doc.RootElement.GetProperty("cases").EnumerateArray())
            {
                string json = c.GetProperty("goal").GetRawText(); bool want = c.GetProperty("taken").GetBoolean();
                bool one = AIChestPointRules.Form(GoalStep(json)) == null, step = AIChestPointRules.Form(Step(json)) == null;
                cases++; if (want) taken++;
                if (one != want || step != want) off.Add($"{c.GetProperty("name").GetString()}: goal {(one ? "taken" : "refused")}, step {(step ? "taken" : "refused")}");
            }
            var keys = doc.RootElement.GetProperty("allowedKeys").EnumerateArray().Select(x => x.GetString()).ToArray();
            string reader = Src("Core/AIPlanProtocol.cs");
            Check(off.Count == 0 && taken > 0 && taken < cases && reader.Contains("if (kv.Value != null && " + string.Join(" && ", keys.Select(k => $"kv.Key != \"{k}\"")) + ") return true;"),
                $"CP2 shared key table (chest-point-shape.json, {cases} cases, goal and plan step): only {string.Join(" · ", keys)}; another key is refused unless a JSON null: {string.Join(" | ", off)}");
        }
        var modeNull = Goal("{\"do\":\"look\",\"where\":\"chest:3,5\",\"mode\":\"null\"}");
        var unknown = Step("{\"do\":\"sort_chest\",\"where\":\"chest:3,5\",\"note\":\"x\"}");
        var countIs = Goal("{\"do\":\"look\",\"where\":\"chest:3,5\",\"count_is\":\"total\"}");
        var other = Goal("{\"do\":\"take\",\"item\":\"Wood\",\"count\":1,\"where\":\"chest:3,5\",\"note\":\"x\"}");
        Check(modeNull.GoalOtherField && modeNull.GoalMode == null && AIChestPointRules.Form(GoalStep("{\"do\":\"look\",\"where\":\"chest:3,5\",\"mode\":\"null\"}")) == AIChestPointRules.LookFormError
            && unknown.OtherField && AIChestPointRules.Form(unknown) == AIChestPointRules.SortFormError && PlanStep.CopyOf(unknown).OtherField
            && !countIs.GoalOtherField && countIs.GoalCountIs == null && !other.GoalOtherField,
            "CP2 a mode of the text \"null\" and an unknown key are fields given (refused with the verb's form words; the mark goes with a copy of the step); count_is is not one and is left out; another verb's goal is not marked");

        string planner = Src("AIPlanner.cs");
        Check(planner.Contains("CountGiven = a.goal.countGiven, OtherField = an != null && an.GoalOtherField }") && planner.Contains("CountGiven = countGiven, OtherField = st.OtherField };"),
            "CP2 planner: the answer's one goal and the step CheckGoal builds for the form carry the mark of another field");
        string form = planner.Substring(planner.IndexOf("private static string StepForm", StringComparison.Ordinal));
        form = form.Substring(0, form.IndexOf("// One goal against the world now", StringComparison.Ordinal));
        string check = planner.Substring(planner.IndexOf("private static string CheckGoal(", StringComparison.Ordinal));
        int direct = check.IndexOf("if (d == AIGoalKinds.Of(GoalKind.Sleep).WireName) return StepForm(formStep);", StringComparison.Ordinal);
        int useCheck = check.IndexOf("if (d == AIGoalKinds.Of(GoalKind.Use).WireName) return StepForm(formStep) ?? SlotPinWhy(server, player, st);", StringComparison.Ordinal);
        int chest = check.IndexOf("if (AIChestPointRules.IsVerbWire(d)) return StepForm(formStep) ?? AIStepRefusal.WhereWords(AIInventory.ChestPointKnownWhy(server, player, where));", StringComparison.Ordinal);
        int inventory = check.IndexOf("if (AIGoalKinds.TryWire(d, out var ik) && (AIGoalKinds.IsInventory(ik)", StringComparison.Ordinal);
        Check(form.Contains("if (AIChestPointRules.IsVerbWire(d)) return AIChestPointRules.Form(s);") && direct > 0 && useCheck > direct && chest > useCheck && inventory > chest,
            "CP2 planner: StepForm sends look / sort_chest to the Core form; CheckGoal checks the form with the whole step, then only that the where names a known chest (beside sleep / use, before the bag goals)");
    }

    static void WhereForms()
    {
        var forms = new (string where, ChestPointKind kind, int x, int y, int size)[]
        {
            ("chest:118,-42", ChestPointKind.Chest, 118, -42, 0), ("chest:Chest@3,5", ChestPointKind.Chest, 3, 5, 0), ("chest:Copper_Chest2@-3,0", ChestPointKind.Chest, -3, 0, 0),
            ("area:96,-64,32", ChestPointKind.Area, 96, -64, 32), ("base:area:-32,0,16", ChestPointKind.BaseArea, -32, 0, 16),
            ("chest:3", ChestPointKind.None, 0, 0, 0), ("chest:+3,5", ChestPointKind.None, 0, 0, 0), ("chest:03,5", ChestPointKind.None, 0, 0, 0), ("chest:-0,5", ChestPointKind.None, 0, 0, 0),
            ("chest:3,5 ", ChestPointKind.None, 0, 0, 0), ("chest:@3,5", ChestPointKind.None, 0, 0, 0), ("chest:9c@3,5", ChestPointKind.None, 0, 0, 0), ("chest:1234567890,5", ChestPointKind.None, 0, 0, 0),
            ("area:1,2", ChestPointKind.None, 0, 0, 0), ("area:1,2,0", ChestPointKind.None, 0, 0, 0), ("area:1,2,-4", ChestPointKind.None, 0, 0, 0), ("base:area:1,2", ChestPointKind.None, 0, 0, 0),
            ("base", ChestPointKind.None, 0, 0, 0), ("base:main", ChestPointKind.None, 0, 0, 0), ("base:chest:3,5", ChestPointKind.None, 0, 0, 0), ("station:Furnace@1,2", ChestPointKind.None, 0, 0, 0),
            ("", ChestPointKind.None, 0, 0, 0), (null, ChestPointKind.None, 0, 0, 0),
        };
        var off = new List<string>();
        foreach (var f in forms)
        {
            var kind = AIChestPointRules.Parse(f.where, out int x, out int y, out int size);
            bool same = kind == f.kind && (kind == ChestPointKind.None || x == f.x && y == f.y && size == f.size);
            if (!same) off.Add($"{f.where ?? "null"} -> {kind} {x},{y},{size}");
        }
        Check(off.Count == 0, $"CP3 where forms: chest:x,y · chest:<ID>@x,y · area:x,y,size · base:area:x,y,size, written numbers only ({forms.Length} cases): {string.Join(" | ", off)}");
        Check(AIChestPointRules.GoalWhere("chest:Chest@3,5") == "chest:3,5" && AIChestPointRules.GoalWhere("chest:3,5") == "chest:3,5"
            && AIChestPointRules.GoalWhere("chest:Chest@7,7") != AIChestPointRules.GoalWhere("chest:Chest@3,5")
            && AIChestPointRules.GoalWhere("area:96,-64,32") == "area:96,-64,32" && AIChestPointRules.GoalWhere("base:area:0,0,32") == "base:area:0,0,32"
            && AIChestPointRules.GoalWhere(null) == "" && AIChestPointRules.GoalWhere("null") == "",
            "CP3 the goal's where: a chest in the one form chest:x,y (chest:<ID>@x,y is the same goal), an area as written");
    }

    static void Scope()
    {
        var known = new List<ChestPointRow>
        {
            Row(0, 0, 5, inMain: true), Row(31, 31, 9, inMain: true), Row(32, 0, 4, inMain: true), Row(10, 10, 3, inMain: false), Row(-1, 0, 2, inMain: true), Row(118, -42, 80),
        };
        string In(string where) => string.Join(" ", AIChestPointRules.Scope(where, known).Select(r => $"{r.X},{r.Y}"));
        Check(In("chest:118,-42") == "118,-42" && In("chest:Chest@10,10") == "10,10" && In("chest:7,7") == ""
            && In("area:0,0,32") == "0,0 31,31 10,10" && In("base:area:0,0,32") == "0,0 31,31" && In("area:-32,-32,32") == "" && In("area:-32,0,32") == "-1,0",
            $"CP4 scope: the chest at the tile; an area's square (least corner in, far edge out); base:area only the chests also inside the main base (area='{In("area:0,0,32")}', base:area='{In("base:area:0,0,32")}')");
        Check(In("area:0,0") == "" && In("base:area:x,0,32") == "" && In("base") == "" && In("") == "" && In(null) == "" && AIChestPointRules.Scope("area:0,0,32", null).Count == 0
            && !AIChestPointRules.PickLook("area:0,0", known).Found && !AIChestPointRules.PickSort("base:area:0,0,z", known).Found,
            "CP4 a where that does not parse names no chest (never every known chest)");
        Check(AIChestPointRules.NoChestWhy("chest:7,7") == "상자 chest:7,7를 기억하지 못함" && AIChestPointRules.NoChestWhy("area:-32,-32,32") == "구역 area:-32,-32,32에 아는 상자가 없음"
            && AIChestPointRules.NoChestWhy("base:area:0,0,32") == "구역 base:area:0,0,32에 본 기지 안의 아는 상자가 없음"
            && AIChestPointRules.PickLook("chest:7,7", known).Why == "상자 chest:7,7를 기억하지 못함",
            "CP4 no known chest under the where: said with the where");
    }

    static void PickLook()
    {
        var mixed = new List<ChestPointRow> { Row(1, 1, 3, opened: 500), Row(2, 2, 9), Row(3, 3, 6), Row(4, 4, 1, opened: 900) };
        var allOpened = new List<ChestPointRow> { Row(1, 1, 3, opened: 500), Row(2, 2, 9, opened: 200), Row(3, 3, 6, opened: 200), Row(4, 4, 1, opened: 900) };
        Check(At(AIChestPointRules.PickLook("area:0,0,32", mixed)) == "3,3" && At(AIChestPointRules.PickLook("area:0,0,32", allOpened)) == "3,3"
            && At(AIChestPointRules.PickLook("chest:4,4", mixed)) == "4,4" && At(AIChestPointRules.PickLook("chest:Chest@1,1", allOpened)) == "1,1"
            && At(AIChestPointRules.Pick(GoalKind.Look, "area:0,0,32", mixed)) == "3,3",
            $"CP5 look pick: of an area the nearest chest never opened, else the one opened longest ago (the nearer of equals); a named chest itself (unopened={At(AIChestPointRules.PickLook("area:0,0,32", mixed))}, oldest={At(AIChestPointRules.PickLook("area:0,0,32", allOpened))})");
    }

    static void PickSort()
    {
        // a named chest: confirmed under two used slots — none (no walk); an older memory under two — it is opened to see
        var seenOne = new List<ChestPointRow> { Row(3, 5, 12, opened: 100, used: 1, confirmed: true) };
        var memOne = new List<ChestPointRow> { Row(3, 5, 12, opened: 100, used: 1) };
        var unopened = new List<ChestPointRow> { Row(3, 5, 12) };
        var seenTwo = new List<ChestPointRow> { Row(3, 5, 12, opened: 100, used: 2, confirmed: true) };
        var none = AIChestPointRules.PickSort("chest:3,5", seenOne);
        Check(!none.Found && none.Why == "정렬할 것이 없음 — 상자 chest:3,5에 물건이 든 칸 1칸(2칸 미만으로 확인됨)"
            && At(AIChestPointRules.PickSort("chest:3,5", memOne)) == "3,5" && At(AIChestPointRules.PickSort("chest:3,5", unopened)) == "3,5" && At(AIChestPointRules.PickSort("chest:Chest@3,5", seenTwo)) == "3,5"
            && AIChestPointRules.SortMinUsed == 2,
            $"CP6 sort pick, a named chest: confirmed under two used slots — no chest, with the count; a count that is only an older memory, or none — the chest (why='{none.Why}')");

        // an area: known two or more (nearest) → never opened (nearest) → an older memory under two (nearest) → none
        var area = new List<ChestPointRow>
        {
            Row(1, 1, 2, opened: 100, used: 1, confirmed: true), Row(2, 2, 4), Row(3, 3, 8, opened: 100, used: 5), Row(4, 4, 6, used: 3, confirmed: true), Row(5, 5, 3, opened: 100, used: 0),
        };
        var noFull = area.Where(r => r.Used < 2).ToList();
        var noUnopened = noFull.Where(r => r.Confirmed || r.OpenedUnix != 0).ToList();
        var allConfirmed = new List<ChestPointRow> { Row(1, 1, 2, opened: 100, used: 1, confirmed: true), Row(6, 6, 5, used: 0, confirmed: true) };
        var allNone = AIChestPointRules.PickSort("area:0,0,32", allConfirmed);
        Check(At(AIChestPointRules.PickSort("area:0,0,32", area)) == "4,4" && At(AIChestPointRules.PickSort("area:0,0,32", noFull)) == "2,2"
            && At(AIChestPointRules.PickSort("area:0,0,32", noUnopened)) == "5,5"
            && !allNone.Found && allNone.Why == "정렬할 것이 없음 — 구역 area:0,0,32의 아는 상자 2개 모두 물건이 든 칸 2칸 미만으로 확인됨"
            && At(AIChestPointRules.Pick(GoalKind.SortChest, "area:0,0,32", area)) == "4,4",
            $"CP6 sort pick, an area: the nearest chest known to hold two or more used slots, else the nearest never opened, else the nearest whose count is an older memory, else none (full={At(AIChestPointRules.PickSort("area:0,0,32", area))}, unopened={At(AIChestPointRules.PickSort("area:0,0,32", noFull))}, memory={At(AIChestPointRules.PickSort("area:0,0,32", noUnopened))})");

        // an older memory of two or more used slots is not the chest now: a nearer one never stands before a confirmed chest, nor
        // before a chest never opened — it is opened to see only when nothing else is left
        var staleNear = new List<ChestPointRow> { Row(1, 1, 2, opened: 100, used: 5), Row(9, 9, 20, used: 2, confirmed: true) };
        var staleOrNew = new List<ChestPointRow> { Row(1, 1, 2, opened: 100, used: 5), Row(7, 7, 15) };
        var staleOnly = new List<ChestPointRow> { Row(1, 1, 2, opened: 100, used: 5), Row(6, 6, 1, used: 0, confirmed: true) };
        Check(At(AIChestPointRules.PickSort("area:0,0,32", staleNear)) == "9,9" && At(AIChestPointRules.PickSort("area:0,0,32", staleOrNew)) == "7,7"
            && At(AIChestPointRules.PickSort("area:0,0,32", staleOnly)) == "1,1",
            $"CP6 sort pick, an area with an older memory of five used slots two tiles away: the confirmed chest twenty tiles away first, a chest never opened second, the older memory last (confirmed={At(AIChestPointRules.PickSort("area:0,0,32", staleNear))}, unopened={At(AIChestPointRules.PickSort("area:0,0,32", staleOrNew))}, memory={At(AIChestPointRules.PickSort("area:0,0,32", staleOnly))})");
    }

    static void Classify()
    {
        const DirectEndKind Ok = DirectEndKind.Succeeded, Blk = DirectEndKind.Blocked, Unk = DirectEndKind.Unconfirmed, Not = DirectEndKind.None;
        int max = AIChestPointRules.MaxInterrupts;
        // done, failed, cancelled, unseenWalk, approachTakes, upperStop, interrupts
        bool look = DirectStepRules.ClassifyLook(true, false, false, false, false, false, 0) == Ok
            && DirectStepRules.ClassifyLook(false, true, false, false, false, false, 0) == Blk
            && DirectStepRules.ClassifyLook(false, true, false, true, false, false, 0) == Blk
            && DirectStepRules.ClassifyLook(false, true, false, true, true, false, 0) == Not
            && DirectStepRules.ClassifyLook(false, false, true, false, false, true, 0) == Blk
            && DirectStepRules.ClassifyLook(false, false, true, false, false, false, 1) == Not
            && DirectStepRules.ClassifyLook(false, false, true, false, false, false, max - 1) == Not
            && DirectStepRules.ClassifyLook(false, false, true, false, false, false, max) == Blk
            && DirectStepRules.ClassifyLook(false, false, false, false, false, false, 0) == Blk;
        // … , sortRequested, sortTimedOut
        bool sort = DirectStepRules.ClassifySort(true, false, false, false, false, false, 0, true, false) == Ok
            && DirectStepRules.ClassifySort(false, true, false, false, false, false, 0, true, true) == Unk
            && DirectStepRules.ClassifySort(false, true, false, false, false, false, 0, false, false) == Blk
            && DirectStepRules.ClassifySort(false, true, false, true, false, false, 0, false, false) == Blk
            && DirectStepRules.ClassifySort(false, true, false, true, true, false, 0, false, false) == Not
            && DirectStepRules.ClassifySort(false, false, true, false, false, true, 0, false, false) == Blk
            && DirectStepRules.ClassifySort(false, false, true, false, false, true, 0, true, false) == Unk
            && DirectStepRules.ClassifySort(false, false, true, false, false, false, 1, true, false) == Unk
            && DirectStepRules.ClassifySort(false, false, true, false, false, false, 1, false, false) == Not
            && DirectStepRules.ClassifySort(false, false, true, false, false, false, max, false, false) == Blk;
        Check(look && sort && max == 5 && AIChestPointRules.InterruptedWhy == "전투·위험으로 5번 끊김",
            $"CP7 end kinds: done; a failure blocked unless the unseen walk goes to the approach; the sort's time limit and a cancel after its request result unknown; an upper stop blocked; a cut walk no end until the fifth (look={look}, sort={sort})");
        Check(DirectStepRules.ClassifySleep(true, false) == Ok
            && DirectStepRules.ClassifyUse(true, false, false, 1, 1, 1, false, false) == UseEndOutcome.Succeeded
            && DirectStepRules.ClassifyUse(false, false, true, 0, 0, 1, true, false) == UseEndOutcome.Unconfirmed,
            "CP7 sleep / use end kinds as before");
        Check(AIChestPointRules.JustLookedLive(1000, 1000) && AIChestPointRules.JustLookedLive(1000, 1600) && !AIChestPointRules.JustLookedLive(1000, 1601) && !AIChestPointRules.JustLookedLive(0, 10)
            && AIChestPointRules.JustLookedSeconds == 600,
            "CP7 the just-looked chest stays ten minutes");
    }

    static void DecideDirect()
    {
        var P = CraftScriptParams.Default;
        CraftRow Eat() => new CraftRow { Kind = "eat", Key = "eat:Berry", ExKey = "eat:Berry", Heal = true, HealHp = 50, HungerAdd = 20 };
        CraftRow Errand(string mode) => new CraftRow { Kind = "inventory", Key = $"inventory:{mode}:3,5:0:-1:-1:1", ExKey = $"inventory:{mode}:3,5:0:-1:-1:1", Role = CraftRole.Direct };
        CraftFacts Low(GoalKind step) => new CraftFacts { Step = step, Now = 10f, Hp = 20, MaxHp = 100, Hunger = 5, StepKey = "1:" + step };
        CraftFacts Fine(GoalKind step) => new CraftFacts { Step = step, Now = 10f, Hp = 100, MaxHp = 100, Hunger = 80, StepKey = "1:" + step };
        var lookEats = new CraftScriptState(1).Decide(new List<CraftRow> { Eat(), Errand("errand_look") }, Low(GoalKind.Look), P);
        var sortEats = new CraftScriptState(1).Decide(new List<CraftRow> { Eat(), Errand("errand_sort") }, Low(GoalKind.SortChest), P);
        var sleepNot = new CraftScriptState(1).Decide(new List<CraftRow> { Eat(), new CraftRow { Kind = "sleep", Key = "sleep:2:1", ExKey = "sleep:2:1", Role = CraftRole.Direct } }, Low(GoalKind.Sleep), P);
        Check(lookEats.Index == 0 && lookEats.Rule.StartsWith("R3", StringComparison.Ordinal) && sortEats.Index == 0 && sortEats.Rule.StartsWith("R3", StringComparison.Ordinal)
            && sleepNot.Index == 1 && sleepNot.Rule == "C8-잠자기",
            $"CP8 a hurt, hungry look / sort_chest step eats first (the meal rules run for them); sleep does not (look={lookEats.Rule}, sort={sortEats.Rule}, sleep={sleepNot.Rule})");

        var lookRow = new CraftScriptState(1).Decide(new List<CraftRow> { Eat(), Errand("errand_look") }, Fine(GoalKind.Look), P);
        var sortRow = new CraftScriptState(1).Decide(new List<CraftRow> { Errand("errand_sort") }, Fine(GoalKind.SortChest), P);
        var noRow = new CraftScriptState(1).Decide(new List<CraftRow>(), new CraftFacts { Step = GoalKind.SortChest, Now = 1f, Hp = 100, MaxHp = 100, Hunger = 80, StepKey = "2:sort", DirectSupplyWhy = "정렬할 것이 없음 — 상자 chest:3,5에 물건이 든 칸 1칸(2칸 미만으로 확인됨)" }, P);
        var noWords = new CraftScriptState(1).Decide(new List<CraftRow>(), new CraftFacts { Step = GoalKind.Look, Now = 1f, Hp = 100, MaxHp = 100, Hunger = 80, StepKey = "2:look" }, P);
        var other = new CraftScriptState(1).Decide(new List<CraftRow>(), new CraftFacts { Step = GoalKind.Look, Now = 1f, Hp = 100, MaxHp = 100, Hunger = 80, StepKey = "2:look", OtherSkillRunning = true, DirectSupplyWhy = "x" }, P);
        var ended = new CraftScriptState(1).Decide(new List<CraftRow> { Errand("errand_look") }, new CraftFacts { Step = GoalKind.Look, Now = 1f, Hp = 100, MaxHp = 100, Hunger = 80, StepKey = "2:look", DirectEnded = true }, P);
        var running = new CraftScriptState(1).Decide(new List<CraftRow> { new CraftRow { Kind = "continue", Key = "inventory:errand_sort:3,5:0:-1:-1:1", ExKey = "inventory:errand_sort:3,5:0:-1:-1:1" } },
            new CraftFacts { Step = GoalKind.SortChest, Now = 1f, Hp = 100, MaxHp = 100, Hunger = 80, StepKey = "2:sort", RunningKey = "inventory:errand_sort:3,5:0:-1:-1:1", DirectRunning = true }, P);
        Check(lookRow.Index == 1 && lookRow.Rule == "C8-상자보기" && sortRow.Index == 0 && sortRow.Rule == "C8-상자정렬"
            && noRow.Blocked && noRow.BlockedKind == StepWhy.None && noRow.BlockedWhy.StartsWith("정렬할 것이 없음", StringComparison.Ordinal)
            && noWords.Blocked && noWords.BlockedWhy == "상자 열어 보기 후보 없음"
            && !other.Blocked && other.Index == -1 && !ended.Blocked && ended.Index == -1 && running.Rule == "C-하던일계속" && running.Index == 0,
            $"CP8 the direct step for look / sort_chest: its one row, the supply's words when there is none, waiting while another skill runs / the run has its end, going on while it runs (look={lookRow.Rule}, sort={sortRow.Rule}, none='{noRow.BlockedWhy}', running={running.Rule})");
    }

    // the brain, the goals, the planner and the inventory skill as written
    static void Wiring()
    {
        string goals = Src("AIGoals.cs"), cs = Src("AIBrain.CraftScript.cs"), da = Src("AIBrain.DestApproach.cs"), brain = Src("AIBrain.cs"),
            inv = Src("AIInventory.cs"), core = Src("Core/AICraftScript.cs"), planner = Src("AIPlanner.cs"), menu = Src("AIInventoryMenu.Approach.cs"), kinds = Src("Core/AIGoalKinds.cs");
        int setHead = goals.IndexOf("public static void SetGoal(World server, Entity player, GoalKind kind, ObjectID item, string itemName, int count, string source, string where, int keep, int slot", StringComparison.Ordinal);
        int whereAt = goals.IndexOf("if (AIChestPointRules.IsVerb(kind)) g.where = AIChestPointRules.GoalWhere(where);", setHead, StringComparison.Ordinal);
        int prevAt = goals.IndexOf("var prevGoal = Goal;", setHead, StringComparison.Ordinal);
        Check(setHead > 0 && whereAt > setHead && prevAt > whereAt
            && goals.Contains("=> a.kind == b.kind && a.item == b.item && a.count == b.count && a.where == b.where && a.mode == b.mode && a.second == b.second")
            && goals.Contains("if (DirectStepRules.SkipsEat(g.kind))\n            AIBrain.CancelNonCombatEatForDirectGoal(server, player, now);")
            && goals.Contains("if (AIBrain.IsDirectGoal(Goal.kind))\n        {\n            _lastGoalCheck = now;\n            return AIBrain.CraftScriptCheckDirectDone(server, player, now);")
            && goals.Contains("if (sameDirectAim) AIBrain.CarryDirectChestRun(prevGoalRev, S.GoalRevision, g);"),
            "CP9 goals: the look / sort_chest where is kept before the goal before is compared (SameAim as it was, by the where); only sleep / use stop a meal; every direct goal settles at CraftScriptCheckDirectDone; the same goal between its errands keeps its chest");

        string matches = cs.Substring(cs.IndexOf("private static bool DirectSkillMatches(", StringComparison.Ordinal));
        matches = matches.Substring(0, matches.IndexOf(";", StringComparison.Ordinal));
        Check(cs.Contains("internal static bool IsDirectGoal(GoalKind k) => k == GoalKind.Sleep || k == GoalKind.Use || k == GoalKind.Look || k == GoalKind.SortChest;")
            && matches.Contains("s.ObservationGoalRevision == goalRev")
            && matches.Contains("kind == GoalKind.Look ? s is InventorySkill l && l.ErrandMode == \"errand_look\" && l.MoveGoalKind == GoalKind.Look")
            && matches.Contains("kind == GoalKind.SortChest && s is InventorySkill e && e.ErrandMode == \"errand_sort\" && e.MoveGoalKind == GoalKind.SortChest")
            && !matches.Contains("ReferenceEquals") && !matches.Contains(".goal"),
            "CP9 craft rules: look / sort_chest are direct goals; their skill is matched by goal revision, errand mode and the bound goal's kind (the goal object is not compared)");

        string handoff = cs.Substring(cs.IndexOf("internal static void ApplyDirectHandoff(", StringComparison.Ordinal));
        handoff = handoff.Substring(0, handoff.IndexOf("internal static void CancelReplacedDirectRun(", StringComparison.Ordinal));
        string load = cs.Substring(cs.IndexOf("private static void CraftScriptLoadDirect(", StringComparison.Ordinal));
        load = load.Substring(0, load.IndexOf("private static void CraftScriptLoad(", StringComparison.Ordinal));
        string approachEnd = cs.Substring(cs.IndexOf("internal static void CraftScriptBlockFromApproach(", StringComparison.Ordinal));
        Check(handoff.IndexOf("CarryDirectChestRun(prevGoalRev, newGoalRev, newGoal);", StringComparison.Ordinal) > 0
            && handoff.IndexOf("CarryDirectChestRun(prevGoalRev, newGoalRev, newGoal);", StringComparison.Ordinal) < handoff.IndexOf("CsState(run, now);", StringComparison.Ordinal)
            && handoff.Contains("errand.RebindErrandGoal(newGoal);")
            && load.Contains("if (AIBase.ErrandFailedFor(Goal)) why = AIBase.ErrandFailWords;")
            && load.Contains("DirectChestPin(server, player, AIGoals.GoalRevision, out int2 pin, out why)") && load.Contains("AIInventory.ScriptChestPointRow(server, player, Goal, pin, out why)")
            && approachEnd.IndexOf("run.DirectEnd = DirectEndKind.Blocked; run.DirectEndReason = block.Why ?? \"\";", StringComparison.Ordinal) > 0
            && approachEnd.IndexOf("run.DirectEnd = DirectEndKind.Blocked; run.DirectEndReason = block.Why ?? \"\";", StringComparison.Ordinal) < approachEnd.IndexOf("StepWhy kind = Goal.kind == GoalKind.Take", StringComparison.Ordinal)
            && cs.Contains("? DirectStepRules.ClassifySort(done, failed, cancelled, unseenWalk, approachTakes, upperStop, run.DirectInterrupts, s.SortRequested, s.SortTimedOut)")
            && cs.Contains(": DirectStepRules.ClassifyLook(done, failed, cancelled, unseenWalk, approachTakes, upperStop, run.DirectInterrupts);"),
            "CP9 craft rules: a handoff carries the chest and the cut count before the state is made anew and rebinds the errand's goal; the row comes from the kept chest (an untaken walk failure blocks instead); the approach's end is the run's Blocked end kind");

        Check(da.Contains("case GoalKind.Look: case GoalKind.SortChest:\n                return DirectChestApproachProbe(server, player);")
            && da.Contains("if (!DirectChestPin(server, player, rev, out int2 tile, out _)) return default;")
            && da.Contains("return AIInventoryMenu.ProbeChestPointApproach(server, player, tile, AllowChestForApproach);")
            && da.Contains("private static bool ChestErrandGoal(GoalKind kind) => kind == GoalKind.Store || kind == GoalKind.Take || kind == GoalKind.Look || kind == GoalKind.SortChest;")
            && da.Split(new[] { "ChestErrandGoal(Goal.kind)" }, StringSplitOptions.None).Length - 1 == 3
            && menu.Contains("internal static DestApproachProbe ProbeChestPointApproach(World world, Entity player, int2 tile, Func<int2, bool> allowChest)")
            && menu.Contains("string routeNote = ChestApproachRoute(world, player, memory, out int steps);"),
            "CP9 approach: the look / sort_chest probe reads the same kept chest as the errand row, with no item or bag check; the unseen walk handoff (enter, ready, handback) takes the two goals as store / take");

        Check(brain.Contains("bool resultUnknown = s is InventorySkill unknownSort && unknownSort.DirectUnconfirmed;")
            && brain.Contains("if (!resultUnknown) AIWayLayer.Ended(s, now,")
            && brain.Contains("bool ignoredSkill = resultUnknown || s is LookSkill || s is InvSkill || s.SuppressFailureReport;")
            && inv.Contains("public bool DirectUnconfirmed => SortTimedOut && MoveGoalKind == GoalKind.SortChest;")
            && inv.Contains("record: !(status == SkillStatus.Failed && DirectUnconfirmed));")
            && inv.Contains("if (_move == null || !_move.silentFailure)")
            && inv.Contains("if (record && status == SkillStatus.Failed && _move != null) AIBase.ErrandEnded(")
            && inv.Contains("if (now - _sentAt > SortTimeoutSeconds) { BulkTimedOut = true; return Finish(SkillStatus.Failed, FailureReasonFact.Fixed(\"정리 요청 후 8초 동안 정리 결과를 확인하지 못함"),
            "CP9 result unknown: a sort_chest goal's sort that ended at its time limit is kept out of the chest's failed errand, the way memory's end and the failure list — by the skill's own value; the limit itself is one for every sort");

        int tick = inv.IndexOf("if (_errandPhase == \"bulk\")", StringComparison.Ordinal);
        string bulk = tick < 0 ? "" : inv.Substring(tick, inv.IndexOf("if (_errandPhase == \"move\")", tick, StringComparison.Ordinal) - tick);
        Check(bulk.IndexOf("var input = _errandSub.Tick(world, player, now);", StringComparison.Ordinal) > 0
            && bulk.IndexOf("if (_move.mode == \"errand_sort\") { SortRequested = SortRequested || _errandSub.BulkSent; SortTimedOut = _errandSub.BulkTimedOut; }", StringComparison.Ordinal)
                > bulk.IndexOf("var input = _errandSub.Tick(world, player, now);", StringComparison.Ordinal)
            && bulk.IndexOf("if (_move.mode == \"errand_sort\") { SortRequested = SortRequested || _errandSub.BulkSent; SortTimedOut = _errandSub.BulkTimedOut; }", StringComparison.Ordinal)
                < bulk.IndexOf("var sub = _errandSub; _errandSub = null;", StringComparison.Ordinal),
            "CP9 inventory skill: the sort's request and time limit are copied from the sub skill right after its tick, before the sub skill is let go");

        Check(core.Contains("skipEat: DirectStepRules.SkipsEat(f.Step)") && core.Contains("public static bool SkipsEat(GoalKind kind) => kind == GoalKind.Sleep || kind == GoalKind.Use;")
            && core.Contains("case GoalKind.Sleep: case GoalKind.Use: case GoalKind.Look: case GoalKind.SortChest:")
            && planner.Contains("if (!directRunning) AIBrain.ReleaseDirectChestApproach(server, player, now);")
            && inv.Contains("public static bool OwnsGoal(AIGoal g) => g != null && (g.kind == GoalKind.Equip || g.kind == GoalKind.Unequip || g.kind == GoalKind.Hold || g.kind == GoalKind.Take || g.kind == GoalKind.Drop || g.kind == GoalKind.Give || g.kind == GoalKind.Use || g.kind == GoalKind.Store &&")
            && kinds.Contains("|| kind == GoalKind.Take || kind == GoalKind.Drop || kind == GoalKind.Give || kind == GoalKind.Use;")
            && AIGoalKinds.All.Where(k => k.Kind == GoalKind.Look || k.Kind == GoalKind.SortChest).All(k => k.HostWords.Count == 0),
            "CP9 the meal rules skip only sleep / use; an upper stop lets a look / sort_chest approach go first; the bag goals (OwnsGoal, IsInventory) do not take the two verbs and they have no host command word");
    }
}
