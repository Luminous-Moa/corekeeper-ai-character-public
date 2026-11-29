// GR: opening this member's own grave (실기 D9 (가)(나), 2026-11-09 user decision; Core/AIGraveRules, the recover_grave
// goal kind, and the field choice "내 무덤 열기" through the goal refinement and the tree-only rule).
using System;
using System.Collections.Generic;

public static class GraveRecoveryTests
{
    public static void Run()
    {
        // the goal kind: wire name, measured completion (the program completes it), experience key, menu-free
        Program.Check(AIGoalKinds.TryWire("recover_grave", out var k) && k == GoalKind.Grave && AIGoalKinds.Of(k).Completion == GoalCompletion.Feature
            && AIGoalKinds.Of(k).Feature == GoalFeature.Grave && AIGoalKinds.Of(k).NeedsProgress && AIGoalKinds.Of(k).ItemMode == GoalItemMode.None,
            "kind: recover_grave is a measured feature goal without an item");
        Program.Check(AIGoalKinds.ExperienceKey(GoalKind.Grave, "None", false) == "recover_grave" && AIGoalKinds.IsHostWord(GoalKind.Grave, "무덤")
            && AIInputTrim.MenuFree(GoalKind.Grave), "kind: experience key 'recover_grave', host word 무덤, no life / bag menu lines");
        Program.Check((int)GoalKind.Smelt == 19 && (int)GoalKind.Grave == 20, "kind: appended after Smelt (stored numbers of the earlier kinds unchanged)");
        var a = AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"set\",\"plan\":[{\"do\":\"recover_grave\",\"where\":\"tile:36,-12\"},{\"do\":\"recover_grave\"}]}}").Answer;
        Program.Check(a.Plan.Count == 2 && a.Plan[0].Do == "recover_grave" && a.Plan[0].Where == "tile:36,-12" && a.Plan[0].Count == -1 && a.Plan[1].Where == null,
            "parse: recover_grave steps with and without where");

        // where form
        Program.Check(AIGraveRules.WhereForm(null) == null && AIGraveRules.WhereForm("null") == null && AIGraveRules.WhereForm("tile:36,-12") == null,
            "where: left out or a tile");
        Program.Check(AIGraveRules.WhereForm("base") != null && AIGraveRules.WhereForm("rect:1,1,2,2") != null && AIGraveRules.WhereForm("tile:a,b") != null,
            "where: base, a shape and a bad form are refused");

        // which grave: with where the nearest still there within 3 tiles; without, the latest down's still there
        var known = new List<AIGraveRules.Known>
        {
            new AIGraveRules.Known { X = 36, Y = -12, At = 100f },
            new AIGraveRules.Known { X = 55, Y = 5, At = 300f, Gone = true },
            new AIGraveRules.Known { X = 54, Y = 6, At = 200f },
        };
        Program.Check(AIGraveRules.Pick(known, true, 37, -11) == 0 && AIGraveRules.Pick(known, true, 55, 5) == 2 && AIGraveRules.Pick(known, true, 10, 10) == -1,
            "pick: the nearest grave still there within 3 tiles of where (a gone one is skipped)");
        Program.Check(AIGraveRules.Pick(known, false, 0, 0) == 2 && AIGraveRules.Pick(new List<AIGraveRules.Known> { new AIGraveRules.Known { Gone = true } }, false, 0, 0) == -1,
            "pick: no where -> the latest down's grave still there; none when all are gone");
        Program.Check(AIGraveRules.GoneAt(known, 55, 6) == 1 && AIGraveRules.GoneAt(known, 36, -12) == -1, "gone-at: a known gone grave at the where");

        // completion: found, gone and the bag gained
        var before = new Dictionary<string, int> { ["CopperOre"] = 2, ["Wood"] = 5 };
        var after = new Dictionary<string, int> { ["CopperOre"] = 18, ["Wood"] = 5, ["Slime"] = 2 };
        Program.Check(AIGraveRules.Done(true, true, before, after, out string note) && note == "내 무덤 회수 — 무덤이 사라지고 가방이 늘어남(CopperOre +16, Slime +2)",
            "done: grave gone and the bag gained: " + note);
        Program.Check(!AIGraveRules.Done(true, false, before, after, out _) && !AIGraveRules.Done(false, true, before, after, out _)
            && !AIGraveRules.Done(true, true, before, new Dictionary<string, int>(before), out _), "done: not while the grave is there, not found, or the bag did not gain");
        var graveOnly = new Dictionary<string, int>(before); graveOnly[AIGraveRules.GraveItem] = 1;   // 가방상자-결함수정 (2026-11-10 live: 4 of 19)
        Program.Check(!AIGraveRules.Done(true, true, before, graveOnly, out _) && AIGraveRules.Gained(before, graveOnly) == "", "done: a picked-up PlayerGrave item alone is no recovery");

        // texts: the field choice, the not-there facts
        string choice = AIGraveRules.ChoiceText(36, -12, 4.3f, AIGraveRules.LostText(new Dictionary<string, int> { ["Slime"] = 2, ["CopperOre"] = 16 }), true);
        Program.Check(choice.StartsWith("내 무덤 열기(잃은 물건: CopperOre 16, Slime 2) — (36,-12) 4.3칸.") && choice.Contains("가방 10번 칸부터") && choice.EndsWith("지금 단계 recover_grave의 무덤."),
            "choice text: lost items, place, the game rule, the step mark: " + choice);
        Program.Check(AIGraveRules.LostText(null) == "모름" && !AIGraveRules.ChoiceText(1, 1, 1f, "모름", false).Contains("recover_grave"), "choice text: unknown loss; no step mark outside the step");
        Program.Check(AIGraveRules.LostText(new Dictionary<string, int>()) == AIGraveRules.NothingLost && AIGraveRules.NothingLost.StartsWith("없음"), "choice: a down that lost nothing says 없음, apart from 모름 (선택지 사실 결함 ①, trim (49,-2))");
        Program.Check(AIGraveRules.NotThere(36, -12, true, 1, false).Contains("내 것이 아님") && AIGraveRules.NotThere(36, -12, true, 0, false).Contains("무덤이 보이지 않음")
            && AIGraveRules.NotThere(36, -12, false, 0, true).Contains("이미 없어짐") && AIGraveRules.NotThere(36, -12, false, 0, false) == "",
            "not there: someone else's grave, no grave in view, known gone; out of view and unknown says nothing (go and look)");

        // (나) the field choice is never left out by the goal refinement (not gathering), and makes "wait" go
        var g = new FieldGoal { kind = GoalKind.Gather, item = "CopperOre" }; g.wanted.Add("CopperOre");
        var list = new List<FieldChoice>
        {
            new FieldChoice { kind = "grave", key = "grave:12", desc = "내 무덤 열기(잃은 물건: CopperOre 16)" },
            new FieldChoice { kind = "wait", key = "wait" },
        };
        AIFieldChoices.Refine(list, g);
        Program.Check(!list[0].removed && list[1].removed, "refine: '내 무덤 열기' stays under a gather step (not gathering); wait goes as other body work exists");
        var g2 = new FieldGoal { kind = GoalKind.Grave };
        var list2 = new List<FieldChoice> { new FieldChoice { kind = "grave", key = "grave:12", progress = true }, new FieldChoice { kind = "life_nav", key = "life_nav:root" } };
        AIFieldChoices.Refine(list2, g2);
        Program.Check(!list2[0].removed && list2[1].removed, "refine: under recover_grave the grave stays and the life list goes (menu-free)");

        // tree open: the existing rule (tree entries only) leaves it out, also in combat; closed, it stays
        var rows = new List<(string kind, string key, string tree)> { ("grave", "grave:12", ""), ("expedition_nav", "expedition_nav:1:close:", "exp"), ("attack", "attack:5", "") };
        AIFieldChoices.TreeOnly(rows, true, false, false, true, 80, out bool[] keep);
        Program.Check(!keep[0] && keep[1] && keep[2], "tree open: the grave choice goes (tree entries and combat options only)");
        AIFieldChoices.TreeOnly(rows, false, false, false, true, 80, out keep);
        Program.Check(keep[0], "tree closed: the grave choice stays");
        NoGoal();
    }

    // 검수 작은 것 6: with no goal the own grave in view is offered too (the brief: "목표와 상관없이"); in combat the
    // existing combat assembly decides, an open tree the TreeOnly rule (above)
    static void NoGoal()
    {
        AsmInput Input(GoalKind goal, bool combat, bool curCombat, out AsmCand grave, out AsmCand attack)
        {
            grave = new AsmCand { id = 1, kind = "grave", key = "grave:12", desc = "내 무덤 열기(잃은 물건: CopperOre 16)" };
            attack = new AsmCand { id = 2, kind = "attack", key = "attack:5", desc = "공격" };
            return new AsmInput
            {
                goal = goal, combat = combat, closeFight = combat && goal != GoalKind.None, curCombat = curCombat, near6 = combat ? 1 : 0, enemy0 = combat ? "Slime" : "", enemy0Dist = combat ? "2.0" : "",
                lCont = new List<AsmCand>(), lFollow = new List<AsmCand>(), lEnemy = combat ? new List<AsmCand> { attack } : new List<AsmCand>(), lCombat = new List<AsmCand>(),
                lCraft = new List<AsmCand> { grave }, lLife = new List<AsmCand>(), lMine = new List<AsmCand>(), lDig = new List<AsmCand>(), lRemember = new List<AsmCand>(),
                lItem = new List<AsmCand>(), lExplore = new List<AsmCand>(), lDigExplore = new List<AsmCand>(), lOther = new List<AsmCand>(), foodPicks = new HashSet<AsmCand>(),
            };
        }
        var l = AICandidateAssembler.Select(Input(GoalKind.None, false, false, out var gr, out _), c => true, c => true, out _, out _, out _);
        Program.Check(l.Contains(gr), "no goal (검수 작은 것 6): the own grave in view is offered: " + string.Join(",", l.ConvertAll(c => c.key)));
        l = AICandidateAssembler.Select(Input(GoalKind.None, true, true, out gr, out var at), c => true, c => true, out _, out _, out _);
        Program.Check(l.Contains(at) && l.IndexOf(at) < (l.Contains(gr) ? l.IndexOf(gr) : int.MaxValue), "no goal, in combat: the combat options come first: " + string.Join(",", l.ConvertAll(c => c.key)));
        l = AICandidateAssembler.Select(Input(GoalKind.Gather, false, false, out gr, out _), c => true, c => true, out _, out _, out _);
        Program.Check(l.Contains(gr), "a goal: the own grave in view is offered");
    }
}
