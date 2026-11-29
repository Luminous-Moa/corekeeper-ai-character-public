// AIInputTrim — non-combat input trimming for the field (decision) model (2026-11-08 stage 3, work note
// work/2026-11/2026-11-08-목표계층-선택지정리/stage3-noncombat.md, session 코어키퍼-AI-캐릭터). Unity-free (core-tests IT).
// Offline Celeris replay (variant T): graded choices unchanged, input tokens −4~12% on the 2026-11-08 logs.
//  - empty fields of the field model's expedition line ("; 귀환 맥락 ;") go;
//  - the work observation drops its empty " / " slots and the part that repeats the latest execution observation;
//  - "지금 다시 판단하는 이유" that repeats the latest execution observation word for word points to it instead;
//  - the closed life-list line and the closed bag-menu line go for goals that never use those menus (MenuFree), and
//    the maintenance line goes while nothing is pending and there is no last result.
using System;

// 반복오류 2026-11-11 (F, 실기 07:19 t366~: the goal went from "ore:CopperOre@11,-13(으)로 가기" to "탐험" while the corridor
// run chosen under the old goal kept running — the body is not stopped by a new goal — and every observation of that run
// went to the action model and into the upper report under the head "[이전 목표 ore:…(으)로 가기, 목표 세대 N, 실행 24]": the
// old goal read as the goal). The head names the goal that holds now; that the run was started under an earlier goal is
// said as a fact of the run. Same goal: the words are as before.
public static class AIExecLabel
{
    // the head of an execution observation ("[…] reason"; AIInputTrim reads the text after "] ")
    public static string Head(int execGoalRev, string execGoalText, int run, int goalRevNow, string goalTextNow)
        => execGoalRev == goalRevNow ? $"[현재 목표 {execGoalText}, 목표 세대 {execGoalRev}, 실행 {run}]"
            : $"[현재 목표 {goalTextNow}, 목표 세대 {goalRevNow} — 실행 {run}은(는) 앞 목표 '{execGoalText}'(목표 세대 {execGoalRev}) 때 시작해 이어지는 중]";
    // the running action's observation list ("… 에서 관측한 조건: a / b" in the input, "…: a / b" in the report)
    public static string RunLine(string runGoalText, int runGoalRev, int run, int goalRevNow, string goalTextNow)
        => runGoalRev == goalRevNow ? $"현재 실행의 원래 목표 '{runGoalText}'(목표 세대 {runGoalRev}, 실행 {run})"
            : $"현재 실행(실행 {run})은 앞 목표 '{runGoalText}'(목표 세대 {runGoalRev}) 때 시작해 지금 목표 '{goalTextNow}'(목표 세대 {goalRevNow}) 아래 이어지는 중 — 그 실행";
}

public static class AIInputTrim
{
    static readonly string[] EmptyFields = { "마지막 결과", "귀환 맥락", "작업 장소", "명시 수량 조건", "실행 경계", "조건 소유 확인" };

    // Goals whose step never goes through the life list or the bag menu (the same set AIFieldChoices uses).
    public static bool MenuFree(GoalKind k) => k == GoalKind.None || k == GoalKind.Gather || k == GoalKind.Explore || k == GoalKind.Follow || k == GoalKind.Goto || k == GoalKind.Home || k == GoalKind.Grave;   // 실기 D9: recover_grave never uses those menus

    // The maintenance report with nothing pending and no last result says nothing for a goal other than maintenance.
    // 실기 결함 후보 4 (2026-11-26): the idle line is AIMaintenanceRules.IdleReport (was the head "…없음. . " of the line with two stops)
    public const string IdleMaintenanceHead = AIMaintenanceRules.IdleReport;
    public static bool DropMaintenanceLine(string report, GoalKind k) => k != GoalKind.Maintenance && (report ?? "").StartsWith(IdleMaintenanceHead, StringComparison.Ordinal);

    // 검수 작은 것 8: a per-build log line is written only when what it says changes. The numbers aside (distances and
    // tiles that move with every step: AICandidateAssembler.FailShape), so the same blocked enemy walking about is one
    // line; "" (nothing to say) resets it, so the same note coming back is written again. Returns whether to write.
    public static bool LogChanged(ref string last, string now)
    {
        string shape = string.IsNullOrEmpty(now) ? "" : AICandidateAssembler.FailShape(now);
        if (shape == last) return false;
        last = shape;
        return shape != "";
    }

    public static string ExpeditionLine(string line)
    {
        if (string.IsNullOrEmpty(line)) return line;
        foreach (var f in EmptyFields)
        {
            string empty = "; " + f + " ;";
            while (line.Contains(empty)) line = line.Replace(empty, ";");
        }
        return line;
    }

    // obs: AIGoals.Observation ("a / b / c", parts may be empty); execObs: the latest execution observation text.
    public static string WorkObservation(string obs, string execObs)
    {
        var parts = (obs ?? "").Split(new[] { " / " }, StringSplitOptions.None);
        var kept = new System.Collections.Generic.List<string>();
        string core = Core(execObs);
        foreach (var p0 in parts)
        {
            string p = p0.Trim();
            if (p == "") continue;
            if (core != "" && p.TrimEnd('.') == core) continue;
            kept.Add(p);
        }
        return string.Join(" / ", kept);
    }

    public static string Reason(string trigger, string execObs)
    {
        string t = (trigger ?? "").TrimEnd('.');
        return execObs != null && t != "" && t == (execObs ?? "").TrimEnd('.') ? "위 최근 실행 관측" : trigger;
    }

    // "[현재 목표 X, 목표 세대 1, 실행 0] text" -> "text"
    static string Core(string execObs)
    {
        string s = (execObs ?? "").Trim();
        if (s.StartsWith("[")) { int i = s.IndexOf("] ", StringComparison.Ordinal); if (i > 0) s = s.Substring(i + 2); }
        return s.TrimEnd('.');
    }
}
