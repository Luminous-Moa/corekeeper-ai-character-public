// 막힘 결과 확인 실기(2026-12-03) 고침: the scenes the second live run found, as the rules and the planner's source say them.
using System;
using System.Collections.Generic;

public static partial class StepResultTests
{
    static void LiveFix2()
    {
        SeedKept();
        MarkTaken();
        FirstMet();
        FarmWhereFormBound();
    }

    // SR-M1: a held plant step's seeds are the plan's (L:859 'share walk … bag use []', then L:930 the idle tidy T3 put HeartBerrySeed 9
    // into the base chest while the plan was held at that step)
    static void SeedKept()
    {
        PlanStep S(string d, string item, int n = 0, string where = null, string mode = null) => new PlanStep(d, item, n, where, mode: mode);
        PlanWorld W(int seeds) { var w = new PlanWorld(); w.BagMaterial["HeartBerrySeed"] = seeds; w.BagTotal["HeartBerrySeed"] = seeds; return w; }
        // the idle work's tidy (T3) with chest sorting on, as AIShare.TidyIdleRows reads a bag row: seeds are put away unless the plan keeps them
        int Put(ShareWalk walk, IList<PlanStep> rest, int bag)
        {
            var row = new TidyBagNeeds(rest, walk, null).Row("HeartBerrySeed", ShareKind.Seed, bag, 0, out _); row.On = true;
            var put = AIShareRules.TidyPlan(new List<TidyItem> { row }, new HashSet<string>(), AIShareRules.TidyAt.Idle);
            return put.Count == 0 ? 0 : put[0].Put;
        }
        Check(Put(new ShareWalk(), new List<PlanStep>(), 9) == 9, "SR-M1 no plan use: the idle tidy puts all 9 seeds away (the kind keeps none)");

        var plan = new List<PlanStep> { S("goto", null, 0, "tile:9,-11"), S("farm", "HeartBerrySeed", 0, "rect:11,-10,13,-8", "plant"), S("goto", null, 0, "tile:9,-11") };
        var range = AIPlanMaterials.Walk(plan, W(9)).ShareWalk;
        Check(range.UnknownNeed.Contains("HeartBerrySeed") && Put(range, plan.GetRange(1, 2), 9) == 0,
            "SR-M1 a plant step over a range (no count): its seed is the plan's at an unknown cost — the held plan's tidy puts none of the 9");

        var counted = new List<PlanStep> { S("farm", "HeartBerrySeed", 4, "rect:15,-6,17,-4", "plant") };
        var four = AIPlanMaterials.Walk(counted, W(9));
        Check(four.ShareWalk.LaterBagUse.TryGetValue("HeartBerrySeed", out int u4) && u4 == 4 && !four.ShareWalk.UnknownNeed.Contains("HeartBerrySeed") && !four.Short
            && Put(four.ShareWalk, counted, 9) == 5 && Put(four.ShareWalk, counted, 4) == 0,
            "SR-M1 a plant step with a count: that many seeds are the plan's bag use (as a give's), the rest may be tidied");
        var few = AIPlanMaterials.Walk(counted, W(2));
        Check(few.ShareWalk.LaterBagUse["HeartBerrySeed"] == 2 && !few.Short, "SR-M1 fewer seeds than the count: what the bag holds is kept, no shortage counted by the walk");

        var other = AIPlanMaterials.Walk(new List<PlanStep> { S("farm", "HeartBerrySeed", 0, "rect:15,-6,17,-4", "harvest"), S("farm", null, 0, "farm", "hoe") }, W(9)).ShareWalk;
        Check(other.UnknownNeed.Count == 0 && other.LaterBagUse.Count == 0, "SR-M1 harvest (the item a crop filter) and hoe use no seed");
    }

    // SR-M2: the refusal marks are read once and cleared by their reader — a mark a check left with no reader after it (a host goto,
    // a plan's later check) never reaches the next step's 'cannot start'
    static void MarkTaken()
    {
        AIStepRefusal.Clear();
        AIStepRefusal.MetWords("이미 기지에 있음"); AIStepRefusal.WhereWords("밭 구역 밖");
        var m = AIStepRefusal.Take();
        Check(m.Met && m.WhereBound && !AIStepRefusal.Met && !AIStepRefusal.WhereBound, "SR-M2 Take gives the marks as they were and clears them");
        var again = AIStepRefusal.Take();
        Check(!again.Met && !again.WhereBound, "SR-M2 a second read sees no mark");

        string pl = Src("AIPlanner.cs");
        string scs = Between(pl, "private static void StepCannotStart(", "\n    }\n");
        Check(scs.Contains("var mark = AIStepRefusal.Take();") && scs.IndexOf("AIStepRefusal.Take()", StringComparison.Ordinal) < scs.IndexOf("mark.Met", StringComparison.Ordinal)
            && scs.IndexOf("AIStepRefusal.Take()", StringComparison.Ordinal) < scs.IndexOf("DecideNow(", StringComparison.Ordinal),
            "SR-M2 StepCannotStart takes the marks once, before it reads them (met, where-bound)");
        var readers = new List<string>();
        foreach (var f in System.IO.Directory.GetFiles(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", System.IO.SearchOption.AllDirectories))
        {
            string t = System.IO.File.ReadAllText(f);
            if (System.Text.RegularExpressions.Regex.IsMatch(t, @"AIStepRefusal\.(Met|WhereBound)\b")) readers.Add(System.IO.Path.GetFileName(f));
        }
        Check(readers.Count == 0, "SR-M2 no mod file reads the marks but through Take: " + string.Join(", ", readers));
    }

    // SR-M3: a received set whose step 1 is already met (L:4539 'step 1/2 'home' not taken: 이미 기지에 있음; the goal stays as it is',
    // then asked again) is taken: step 1's goal ends done at its first check, as a later met step is passed over (SR-L1)
    static void FirstMet()
    {
        Check(AIPlanRules.PlanCut(new List<string> { null, null }) == -1 && AIPlanRules.PlanCut(new List<string> { "이미 기지에 있음", null }) == 0,
            "SR-M3 a step 1 error cuts the whole set (cut 0: refused); none: all taken");
        string pl = Src("AIPlanner.cs");
        string cr = Between(pl, "private static string CheckReason(", "\n    }\n");
        int clear = cr.IndexOf("AIStepRefusal.Clear();", StringComparison.Ordinal), check = cr.IndexOf("CheckGoal(server, player, steps[0].Do", StringComparison.Ordinal);
        int take = cr.IndexOf("if (AIStepRefusal.Take().Met && errs[0] != null)", StringComparison.Ordinal), cut = cr.IndexOf("cut = AIPlanRules.PlanCut(errs);", StringComparison.Ordinal);
        Check(clear >= 0 && clear < check && check < take && take < cut && Between(cr, "if (AIStepRefusal.Take().Met && errs[0] != null)", "\n").Contains("errs[0] = null;"),
            "SR-M3 step 1's check starts with no mark; a met step 1 is not an error (not cut), read before the cut");
        // the goal set for it ends at its first check: home's met is the base distance within HomeArrive, the home goal is done there
        string bs = Src("AIBase.cs");
        Check(pl.Contains("return AIBase.BaseDist(AIBody.Pos(server, player)) > AIBase.HomeArrive ? null : AIStepRefusal.MetWords(\"이미 기지에 있음\");")
            && Between(bs, "if (g.kind == GoalKind.Home)", "return true;").Contains("if (!ArrivedAtBase(server, player, out float d)) return false;")
            && Between(bs, "public static bool ArrivedAtBase(World server, Entity player, out float dist)", "\n    }\n").Contains("dist = BaseDist(me);")
            && Between(bs, "public static bool ArrivedAtBase(World server, Entity player, out float dist)", "\n    }\n").Contains("return AIPlaces.ArrivedAt(dist, HomeArrive, standDist);")
            && AIPlaces.ArrivedAt(AIBase_HomeArrive(bs), AIBase_HomeArrive(bs), float.MaxValue) && AIPlaces.ArrivedAt(0.2f, AIBase_HomeArrive(bs), float.MaxValue),
            "SR-M3 home: met (base distance ≤ HomeArrive) is arrived for the home goal's check — done at once");
        string places = Src("AIPlaces.cs");
        Check(places.Contains("if (Arrived(server, player, t, out float d)) return AIStepRefusal.MetWords(")
            && Between(places, "public static bool GoalDone(World server, Entity player, out string text)", "text = $\"{t.Label} 도착({d:F1}칸)\";").Contains("if (!Arrived(server, player, t, out float d)) return false;"),
            "SR-M3 goto: met and the goto goal's done are the same Arrived — done at once");
    }
    // AIBase.HomeArrive is AIPlaces.StandArrive (AIBase.cs is not in this project)
    static float AIBase_HomeArrive(string bs) => bs.Contains("public const float HomeArrive = AIPlaces.StandArrive;") ? AIPlaces.StandArrive : -1f;

    // SR-M4: a farm where of a wrong form is the where's (as goto / place's WhereForm, SR-L4): wrong_where, place-bound — the seed's
    // planting elsewhere is not '풀리지 않음' for it. Its words name the forms; the step's text carries the where given
    static void FarmWhereFormBound()
    {
        PlanStep F(string where, string mode = "plant", string item = "HeartBerrySeed", int n = -1) => new PlanStep("farm", item, n, where, mode: mode);
        Check(AILifeGoalForm.Check(F("rect:11,-10,13")) == AILifeGoalForm.FarmWhereForm && AILifeGoalForm.Check(F("chest:2,-12")) == AILifeGoalForm.FarmWhereForm
            && AILifeGoalForm.FarmWhereForm == "농사 where는 farm, tile:x,y 또는 rect:x1,y1,x2,y2",
            "SR-M4 a farm where of a wrong form: the one where error (its words as before)");
        Check(AILifeGoalForm.Check(F("rect:11,-10,13,-8")) == null && AILifeGoalForm.Check(F("farm")) == null && AILifeGoalForm.Check(F("rect:1,2,3", "dig")) == "알 수 없는 농사 mode"
            && AILifeGoalForm.Check(F("rect:1,2,3", "hoe")) == "hoe/fill은 item을 받지 않음",
            "SR-M4 good wheres pass; a mode / item error with a bad where is said first (not the where's)");

        string pl = Src("AIPlanner.cs");
        string cg = Between(pl, "private static string CheckGoal(", "\n    }\n");
        Check(cg.Contains("if (lifeForm != null) return lifeForm == AILifeGoalForm.FarmWhereForm ? AIStepRefusal.WhereWords(lifeForm) : lifeForm;")
            && cg.IndexOf("AILifeGoalForm.Check(new PlanStep(d, item, count, where, keep, slot, mode, second))", StringComparison.Ordinal) < cg.IndexOf("if (d == \"farm\" || d == \"cook\")", StringComparison.Ordinal),
            "SR-M4 CheckGoal marks the farm where form error place-bound (before the farm branch, whose StepForm sees the same step)");

        var x = In(StepPath.CannotStart, "farm HeartBerrySeed rect:11,-10,13 mode=plant", "farm"); x.Why = StepWhy.WrongWhere; x.Detail = AILifeGoalForm.FarmWhereForm;
        var r = AIStepResult.Decide(x);
        Check(r.Cls == "wrong_where" && r.PlaceBound && r.Step.Contains("rect:11,-10,13") && r.What == AILifeGoalForm.FarmWhereForm,
            "SR-M4 its result: wrong_where, place-bound; the step's text (with the where given) and the forms are what the upper LLM reads");
        var book = new ExpBook();
        var bad = Run("s3.1", "farm:HeartBerrySeed", "blocked", "wrong_where", 1000); bad.secs = 0; book.Add(bad);
        Check(ExpReport.BlocksSinceDone(book.ByKey["farm:HeartBerrySeed"]).Count == 0, "SR-M4 by_goal: no block of the seed's planting from it");
    }
}
