// 사실 수정 2026-11-09: the code-side fact contradictions the independent judges found in the re-run replay
// (work/2026-11/2026-11-09-선택지-사실수정.md). Unity-free parts only; the runtime wiring is checked as source text.
using System;
using System.IO;

public static class FactFixTests
{
    static string Src(string f) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f));

    public static void Run()
    {
        // resume: live target & way value replace stale suspended description; a walk whose stand tile is reached is over
        var rt = new ResumeTarget { Kind = "dig", Key = "dig:39,-13", Label = "이동", HasTile = true, X = 39, Y = -13 };
        string d = ExpeditionResumeText.Desc(rt, AIWayRules.FromKnown(38, new WayWalls(0), 0f, 0, 0f, 140f), 140f);
        Program.Check(d.StartsWith("원작업 재개 — 이동 @(39,-13) (2분 20초 전 보류, 지금 기준 아는 길 38칸", StringComparison.Ordinal), $"F-resume: the resume text uses live target and way value ('{d}')");
        Program.Check(ExpeditionResumeText.WalkArrived("dig", false, 40, -12, 40.3f, -11.2f) && !ExpeditionResumeText.WalkArrived("dig", true, 40, -12, 40f, -12f)
            && !ExpeditionResumeText.WalkArrived("dig", false, 40, -12, 37f, -15f) && !ExpeditionResumeText.WalkArrived("mine", false, 40, -12, 40f, -12f),
            "F-resume: only a plain walk (dig without a wall) whose stand tile is within 1.5 tiles counts as reached");
        // break: an ore boulder (reduction 99999999) is never a break choice
        Program.Check(AIPathBreak.Unbreakable(99999999) && !AIPathBreak.Unbreakable(1) && !AIPathBreak.Unbreakable(895), "F-boulder: the game's 'no hit damages it' reduction marks an object unbreakable, a wall's 895 does not");
        // exits under a follow goal: where the host is and whether the gate is nearer it
        string h = AIFollowFar.ExitHostNote(30, -8, 27, -8, 0, 0, "서", true);
        Program.Check(h == " 호스트는 내 위치에서 서쪽 28칸, 이 출구에서는 31칸(3칸 멀어짐).", $"F-exit-host: '{h}'");
        string h2 = AIFollowFar.ExitHostNote(20, -8, 27, -8, 0, 0, "서", false);
        Program.Check(h2.Contains("호스트(마지막으로 본 자리)") && h2.Contains("(7칸 가까워짐)"), $"F-exit-host: last seen and nearer ('{h2}')");
        // food effects: the running one on the eat option and the 내 상태 line
        Program.Check(AIFoodEffectText.Name("HealOverTime", 21) == "체력 회복(값 21)" && AIFoodEffectText.Name("HealthAddition", -8) == "체력 -8", "F-food: effect names");
        string t = AIFoodEffectText.OptionTail("Mushroom", "체력 회복(값 21)", 14.4f, 5.6f);
        Program.Check(t == " 방금(6초 전) Mushroom 먹음 — 그 효과 체력 회복(값 21) 진행 중(남은 약 14초).", $"F-food: option tail '{t}'");
        Program.Check(AIFoodEffectText.OptionTail("Mushroom", "체력 회복(값 21)", 9f, -1f).StartsWith(" Mushroom가 주는 효과"), "F-food: not seen eating it: the effect only");
        string s = AIFoodEffectText.StateLine(new[] { ("Mushroom", "체력 회복(값 21)", 14.4f) });
        Program.Check(s == " 먹은 효과 진행 중: Mushroom의 체력 회복(값 21) 남은 약 14초." && AIFoodEffectText.StateLine(new (string, string, float)[0]) == "", $"F-food: state line '{s}'");

        // list open: the step's item, its materials and the secondary goals apart (no "목표 품목 Wood" under a CopperOre goal)
        var fg = new FieldGoal { kind = GoalKind.Gather, item = "CopperOre" }; fg.wanted.Add("CopperOre"); fg.wanted.Add("Wood");
        string ht = AIFieldChoices.HiddenGoalText(new System.Collections.Generic.List<string> { "CopperOre", "Wood" }, fg);
        Program.Check(ht == " · 목표 품목 CopperOre, 목표 재료 Wood 보이는 대상 포함(펼쳐서 고름).", $"F-list: '{ht}'");
        Program.Check(AIFieldChoices.HiddenGoalText(new System.Collections.Generic.List<string> { "Wood" }, fg) == " · 목표 재료 Wood 보이는 대상 포함(펼쳐서 고름).", "F-list: a material only is not called the goal item");

        // runtime wiring (source text)
        string menu = Src("AIInventoryMenu.cs");
        Program.Check(Src("AIBrain.Loop.cs").Contains("if (b.Rebuilt) { complete(candidates); yield break; }") && Src("AIBrain.Candidates.cs").Contains("_rebuildingForTool = true; Rebuilt = true;"),
            "F-rebuild: the tool-short rebuild's finished choices are not composed and refined again (no doubled list open / tags)");
        Program.Check(menu.Contains("AIInventoryText.DestinationLabel(move.label, next.step == \"quantity\")"), "F-store: the destination step does not say the placeholder '1개'");
        Program.Check(Src("AIBase.cs").Contains("아는 상자 {bc.Count}개(모두 공용, 기지 밖 것 포함, 각 상자의 거리는 여기서)") && Src("AIBase.cs").Contains("var bc = NearestFirst(KnownChests(), o.pos);") && !Src("AIBase.cs").Contains("PlacedChests()"),
            "F-chests: known chests are not all called base chests, and the line does not tell whose chest it is (every chest is shared)");
        string cand = Src("AIBrain.Candidates.cs"), loop = Src("AIBrain.Loop.cs"), bas = Src("AIBase.cs"), smelt = Src("AISmelt.cs"), craft = Src("AICraft.cs"),
            prep = Src("AIBrain.Preparation.cs"), obs = Src("AIObservation.cs"), trav = Src("AITravel.cs"), exp = Src("AIExpedition.cs"), goals = Src("AIGoals.cs");
        Program.Check(smelt.Contains("if (_x.Mode == \"put\" && units > 0) AIBase.NoteButtonChests(w, p, _x.Station);") && craft.Contains("AIBase.NoteButtonChests(server, player, _station);")
            && bas.Contains("public static void NoteButtonChests(World server, Entity player, Entity station)"), "F-chest: a recipe button use reads the remembered nearby chests again");
        Program.Check(exp.Contains("ExpeditionResumeText.WalkArrived(s.Suspended.kind") && exp.Contains("ExpeditionResumeText.Desc(target, way, now - s.SuspendedAt)") && !exp.Contains("s.Suspended.desc"), "F-resume: wired");
        Program.Check(cand.Contains("AIPathBreak.Unbreakable(em0.GetComponentData<DamageReductionCD>(e).reduction)) continue;") && cand.Contains(": woody ? \"아직 부숴 본 적 없음(나무 물체·뿌리로 보여 나무가 나올 수 있음)\" : \"아직 부숴 본 적 없음\""),
            "F-boulder: unbreakable objects are not break choices; the wood guess only for wooden objects");
        Program.Check(cand.Contains("이번 타격 예상 피해: {DmgAt(bDelay + sl + 0.07f)}"), "F-brute: the one hit's damage is the one at its landing time");
        Program.Check(obs.Contains("o.maxHealth = AIExperience.MaxHp(em, player, h);"), "F-maxhp: the max health with condition effects (no 103/100)");
        Program.Check(prep.Contains("if (running != null && !ReferenceEquals(running, job.Running))"), "F-prep: another action started while preparing restarts the build");
        Program.Check(loop.Contains("if (!obj.breakable) continue;") && obs.Contains("bool breakable = em.HasComponent<HealthCD>(e)"), "F-sighting: an object no choice can break is no resource sighting");
        Program.Check(trav.Contains("(방향은 공간 기준, 내 위치에서는 {AIAreaRules.SectorNames[rel]}쪽)") && trav.Contains("AIFollowFar.ExitHostNote("), "F-exit: direction frame and the follow host on exit texts");
        Program.Check(goals.Contains("프로그램이 이 단계를 완료함(싸우는 중이면 싸움이 끝난 뒤 완료하며, 그때까지 더 모을 필요 없음)"), "F-done: the completion waiting for a fight says so");
        Program.Check(bas.Contains("AIItems.RunningTail(server, player, f.id, f.variation, running)") && cand.Contains("AIItems.RunningTail(server, player, hi.id, hi.variation, runningFx)")
            && loop.Contains("{RunningStateSafe(server, player)}") && loop.Contains("try { return AIItems.RunningStateLine(server, player); }"), "F-food: the running effect on both eat options and the 내 상태 line");
    }
}
