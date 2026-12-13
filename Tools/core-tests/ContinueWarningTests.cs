// CW: the current continue row and the display of older records.
using System;
using System.IO;

public static class ContinueWarningTests
{
    public static void Run()
    {
        string cands = Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Candidates.cs"));
        Program.Check(!cands.Contains("— 답이 오기 전에 끝남: 이 '계속하기'를 고르면") && !cands.Contains("AIContinueText.EndsFirstHead("),
            "Candidates.cs: ends-first continue warning is not emitted");
        Program.Check(cands.Contains("desc = $\"계속하기 — {since} '{w.S(AIWorldKeys.Common.SkillName)}'({key}){cExplore} 이어 하기{(string.IsNullOrEmpty(prog) ? \"\" : \" (\" + prog + \")\")}.{motion} 바꾸는 비용: 다른 행동을 고르면 지금 동작이 끝나는 대로 이 일은 멈추고, 지금까지의 진행은 이어지지 않으며 새 행동은 처음부터(다가가기·무기 들기·길 찾기부터) 시작함.\" });")
            && cands.Contains("cExplore = tag.StartsWith(\"explore:\") ? $\"({tag.Substring(8)}쪽 탐험 걷기)\" : \"\";")
            && cands.Contains("string since = ran < 1f ? $\"방금({ran:F1}초 전) 시작한\" : $\"{ran:F0}초째 하고 있는\";"),
            "Candidates.cs: the ordinary continue head (since, name, key, explore, '이어 하기', progress, motion, switching cost) is the old text");
        const string warning = "답이 오기 전에 끝남: 약 0.05초 뒤 끝남. '지금 하는 행동이 여전히 알맞으면 이어 간다'는 이 선택지에 해당하지 않음.";
        const string action = "방금 시작한 걷기";
        string full = "계속하기 — " + warning + " " + action;
        Program.Check(AIContinueText.ForShow(full) == "계속하기 — " + action + " " + warning,
            "ForShow: an old ends-first record still shows the action before the warning");
        string ordinary = "계속하기 — 방금 시작한 걷기 이어 하기.";
        Program.Check(AIContinueText.ForShow(ordinary) == ordinary && AIContinueText.ForShow("공격 — 적 MushroomBrute") == "공격 — 적 MushroomBrute" && AIContinueText.ForShow(null) == null,
            "ForShow: any other text (ordinary continue, other options, null) is returned unchanged");
        Program.Check(RoslynRules.HasCall(RoslynRules.Parse("AIBrain.StepPick.cs"), "AIContinueText.ForShow")
            && RoslynRules.HasCall(RoslynRules.Parse("AIBrain.SalvTake.cs"), "AIContinueText.ForShow"),
            "Step and salvage picks use the shared display text");
        // 2026-11-08 목표 계층 2단계: a halted run and a run waiting for its exit offer no "continue" (both only kept the body
        // standing); the fight set no longer has a standing text to leave unwrapped
        string cands2 = Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Candidates.cs"));
        string asm = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AICandidateAssembler.cs"));
        // (scene replay S0b: through the window; the live readers are AIBrain.Window.cs)
        string win = Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Window.cs"));
        Program.Check(cands2.Contains("if (w.B(AIWorldKeys.Common.SkillTravelHalted)) return;") && !cands2.Contains("AIContinueText.Standing(")
            && cands2.Contains("if (w.B(AIWorldKeys.Common.SkillTravelWaitExit)) return;") && !asm.Contains("StandingHead")
            && win.Contains("RunningSkill() is TravelSkill t && t.WaitingForExit") && win.Contains("RunningSkill() is TravelSkill t && t.Halted"),
            "Candidates: a halted run and a run waiting for its exit offer no continue");
    }

}
