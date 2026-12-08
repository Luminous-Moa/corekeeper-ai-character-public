// IT/MS: stage-3 non-combat optimizations (2026-11-08, work/2026-11/2026-11-08-목표계층-선택지정리/stage3-noncombat.md):
// input trimming (Core/AIInputTrim) and repair materials only while blocks are short (AIBaseGuard.MaterialsShort).
using System.IO;

public static class NonCombatTrimTests
{
    public static void Run()
    {
        // MS: 030035#103 — 28 blocks, nothing broken, a door missing: no materials; short bag: materials
        Program.Check(!AIBaseGuard.MaterialsShort(28, 0) && !AIBaseGuard.MaterialsShort(3, 3) && AIBaseGuard.MaterialsShort(2, 3) && AIBaseGuard.MaterialsShort(0, 1) && !AIBaseGuard.MaterialsShort(0, 0),
            "MS: materials only while wall blocks are fewer than the open repair+gap tiles");
        string guard = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIEdge.Guard.cs"));
        Program.Check(guard.Contains("bool short_ = AIBaseGuard.MaterialsShort(have, repairLeft + gapLeft);") && guard.Contains("if (short_ && spots.Count == 0 && scan.list.Count > 0)"),
            "MS: AIEdge.Guard offers edgemat only when short, and the no-materials note only then");

        // IT: expedition line empty fields
        string exp = "원정: 원래 부탁 X; 현재 작업 Y; 마지막 결과 ; 귀환 맥락 ; 다음 작업 craft A; 명시 수량 조건 ; 실행 경계 ; 조건 소유 확인 ; 마지막 현장 관측(1,2) 버섯";
        Program.Check(AIInputTrim.ExpeditionLine(exp) == "원정: 원래 부탁 X; 현재 작업 Y; 다음 작업 craft A; 마지막 현장 관측(1,2) 버섯",
            "IT: empty expedition fields go, filled ones stay");
        Program.Check(AIInputTrim.ExpeditionLine("원정: 마지막 결과 묶음 채집 끝; 귀환 맥락 기지") == "원정: 마지막 결과 묶음 채집 끝; 귀환 맥락 기지", "IT: filled fields are kept");
        // IT: work observation — empty slots and the repeat of the execution observation go
        string exec = "[현재 목표 CopperOre(CopperOre) 8개 모으기, 목표 세대 1, 실행 0] 통로 탐색: 막힘에서 대기 중.";
        Program.Check(AIInputTrim.WorkObservation(" /  / ", exec) == "", "IT: an all-empty work observation becomes empty");
        Program.Check(AIInputTrim.WorkObservation("요청 수량 확보 (8/8) /  / 통로 탐색: 막힘에서 대기 중", exec) == "요청 수량 확보 (8/8)", "IT: the repeat of the execution observation goes, other parts stay");
        // IT: reason that repeats the execution observation
        Program.Check(AIInputTrim.Reason(exec.TrimEnd('.'), exec) == "위 최근 실행 관측" && AIInputTrim.Reason("새 목표", exec) == "새 목표", "IT: a repeated reason points to the observation, others stay");
        // IT: menu and maintenance lines
        Program.Check(AIInputTrim.MenuFree(GoalKind.Gather) && AIInputTrim.MenuFree(GoalKind.None) && !AIInputTrim.MenuFree(GoalKind.Give) && !AIInputTrim.MenuFree(GoalKind.Farm), "IT: menu-free goal kinds");
        // 실기 결함 후보 4 (2026-11-26): the idle line has one full stop now ("자기 pending 없음. 일반 수리…"), it is still the line left out
        // the action model's line is ReportText + ReportTail (AIBrain.BuildInput)
        string idleLine = AIMaintenanceRules.ReportText(null, null, null, "") + AIMaintenanceRules.ReportTail;
        Program.Check(idleLine == AIMaintenanceRules.IdleReport && !idleLine.Contains(". .") && AIInputTrim.DropMaintenanceLine(idleLine, GoalKind.Gather)
            && !AIInputTrim.DropMaintenanceLine(idleLine, GoalKind.Maintenance)
            && !AIInputTrim.DropMaintenanceLine(AIMaintenanceRules.ReportText(null, null, null, "수리 끝.") + AIMaintenanceRules.ReportTail, GoalKind.Gather)
            && !AIInputTrim.DropMaintenanceLine(AIMaintenanceRules.ReportText(null, null, "분해 run5 …", "") + AIMaintenanceRules.ReportTail, GoalKind.Gather), "IT: idle maintenance line goes except for a maintenance goal or with a last result / a record: " + idleLine);
        string loop = Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Loop.Input.cs"));
        Program.Check(loop.Contains("if (AILife.Cursor.Open || !AIInputTrim.MenuFree(Goal.kind)) sb.Append(AILife.Report())")
            && loop.Contains("AIInputTrim.ExpeditionLine(AIExpedition.PromptReport())") && loop.Contains("AIInputTrim.WorkObservation(AIGoals.Observation, ExecutionObservation)")
            && loop.Contains("if (AIInventoryMenu.Active || !AIInputTrim.MenuFree(Goal.kind)) sb.Append(AIInventoryMenu.PromptLine())")
            && loop.Contains("AIInputTrim.DropMaintenanceLine(maint, Goal.kind)") && loop.Contains("AIInputTrim.Reason(TravelSightingText.Note(trigger, (x, y) => AIVision.CanSee(o.pos, new float2(x, y))), ExecutionObservation)"),   // 선택지 사실 결함 ④
            "IT: the field prompt builder uses the trims");
        // 검수 1 B1 (2026-11-10): the self-defence line is its own if (not the else of "if (!cmTrim) { … }" after the chest-mode line went)
        Program.Check(loop.Replace("\r\n", "\n").Contains("}\n        if (Goal.kind == GoalKind.None) sb.Append($\"자기 방어 중: 목표는 없지만") && !loop.Contains("else if (Goal.kind == GoalKind.None) sb.Append($\"자기 방어 중"),
            "IT: the no-goal self-defence line is said in every build (trimmed or not)");
    }
}
