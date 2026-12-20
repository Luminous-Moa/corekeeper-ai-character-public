// AIOutcomes — skill-end and reject-kind checks plus value-based GoalEnd and AIStepResult recording checks.
using System;
using System.IO;

public static class OutcomeTests
{
    public static void Run()
    {
        // ---- skill ends (AIDecisions.cs:453/:466/:473 rules; producers AIBodySkills.cs nav :1561/:1589/:1661/:1714 via
        // GotoSkill :1982, AIBody.Tick :114, AttackSkill :2281, TunnelSkill AIExplore.cs :1053 + Summary :1066-1071)
        var nav = new (string reason, SkillEnd code)[]
        {
            ("시간 초과 (길찾기 game-bfs)", SkillEnd.Timeout),
            ("막힘(-61,52에서 세 번 못 움직임) (길찾기 game-bfs)", SkillEnd.Stuck),
            ("길 없음(게임 길찾기: 타일·물체 고려) (길찾기 game)", SkillEnd.NoPath),
            ("길 없음(막힌 칸 2개를 피하면) (길찾기 tile)", SkillEnd.NoPath),
            ("길 없음 (길찾기 tile)", SkillEnd.NoPath),
        };
        foreach (var n in nav)
            Program.Check(AIOutcomes.NoPath(n.code), $"nav failure '{n.reason}': no-path rule by value");
        foreach (var other in new[] { "목표 칸이 걸을 수 없는 곳(wall)", "오류: NullReferenceException", "새 기술 공격(으)로 바뀜", "도착 (3,4), 길찾기 game", "AI가 쓰러짐(체력 0)" })
            Program.Check(!AIOutcomes.NoPath(SkillEnd.None), $"other walk end '{other}': no no-path rule");
        Program.Check(AIOutcomes.DownText("AI가 쓰러짐(체력 0)") && AIOutcomes.DownText("AI가 쓰러짐 · 벽 2개 뚫음 · 가방 +Wood 3"), "down sentences (AIBody.Tick, TunnelSkill summary)");
        Program.Check(!AIOutcomes.DownText("다가가기 실패: 길 없음") && !AIOutcomes.DownText("대상이 안 보임 (체력 50→20)"), "other failures are not downs");

        // ---- emergencies (AIDecisions.cs:694 EmergencyNow, :826 health drop) and other triggers
        foreach (var t in new[] { "긴급: 체력 감소(100→80)", "긴급: 새 적 MushroomEnemy이(가) 바로 옆(1.2칸)", "체력 감소(100→85)" })
            Program.Check(AIOutcomes.EmergencyText(t), $"emergency trigger '{t}'");
        foreach (var t in new[] { "새 적 보임(Slime 6.0칸)", "전투 중 계속 다시 판단", "기술 끝(공격 완료)", "재시도(HTTP 500 )", "곧 끝남: 지금 하는 '걷기'(goto:3,4)이 약 0.3초 뒤 끝남. 끝난 뒤 이어서 할 행동을 고른다", "자기 방어: 체력이 줄어듦(-5)" })
            Program.Check(!AIOutcomes.EmergencyText(t), $"not an emergency '{t}'");

        // ---- rejected upper-LLM answers (AIPlanner.Check)
        foreach (var r in new[] { "오래된 답: 목표 수정 번호가 바뀜(2→3)", "오래된 답: 기다리는 동안 쓰러짐", "오래된 답: 190초" })
            Program.Check(AIOutcomes.StaleRejectText(r), $"stale reject '{r}'");
        foreach (var r in new[] { "답 JSON이 없음", "답의 for가 보낸 보고와 다름(report -1/7, goal_rev -1/3)", "모르는 decision 'go'", "보고의 can_do.gather에 없는 품목 'IronOre'", "개수 범위 밖(40)" })
            Program.Check(!AIOutcomes.StaleRejectText(r), $"not stale '{r}'");

        // ---- tool-short block note: the note is the pieces joined with " / " (AIDecisions.cs:2634)
        var pieces = new[] { "보이는 목표 품목 벽 WallStoneBlock+TinOre (3,4): 도구 부족(추정 피해 20 ≤ 감소 30, 손에 든 것)", "코어로 물러나기: 열린 길 없음(벽 3개)" };
        Program.Check(AIOutcomes.ToolShortText(string.Join(" / ", pieces)) == Array.Exists(pieces, AIOutcomes.ToolShortText), "tool-short: the joined note and the pieces agree");
        var none = new[] { "떨어진 물건 줍기: 가방(손 칸 포함)에 빈 칸이 없고", "코어로 물러나기: 열린 길 없음(벽 3개)" };
        Program.Check(!AIOutcomes.ToolShortText(string.Join(" / ", none)) && !Array.Exists(none, AIOutcomes.ToolShortText), "no tool-short piece: neither");

        // ---- goal ends: ExpRecorder.GoalEnd records explicit outcome/cls directly without re-reading sentences
        string root = Path.Combine(Path.GetTempPath(), "core-tests-outcome-" + Environment.ProcessId + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);
        try
        {
            var rec = new ExpRecorder(root, "w1", "claude") { Clock = () => 1_800_000_000 };
            rec.Load();
            ExpRun Record(string why, string outcome, string cls, ExpEndExtra extra = null)
            {
                var tok = new object();
                rec.GoalStart(tok, null, "gather:Wood", "gather", "Wood", 5, "llm:claude#1", new ExpCond { area = "Slime", cell = "0,0" });
                rec.Play += 10;
                rec.GoalEnd(tok, why, outcome, cls, 0, new ExpCond { area = "Slime", cell = "0,0" }, null, extra);
                return rec.Book.Rows[rec.Book.Rows.Count - 1];
            }
            var rDone = Record("goal done", "completed", "");
            Program.Check(rDone.outcome == "completed" && rDone.cls == "" && rDone.cause == "", "goal end completed: empty cls and cause");
            var token = new object();
            var drop = new InventoryDropProgress(token, 5);
            drop.Sent(5, 7, 0f);
            drop.Observe(2, 1f, true, "Friend", false);
            rec.GoalStart(token, null, "drop:Wood", "drop", "Wood", 5, "llm:claude#2", new ExpCond());
            rec.GoalEnd(token, drop.Summary(), "completed", "", -1, new ExpCond(), extra: new ExpEndExtra { moved = drop.Confirmed }, keepCauseOnComplete: true);
            var saved = rec.Book.Rows[rec.Book.Rows.Count - 1];
            Program.Check(saved.cause == drop.Summary() && saved.moved == 5 && saved.ToJson().Contains("Friend 습득 시도 관측"),
                "drop goal_end preserves observations and confirmed amount on completion when keepCauseOnComplete is true");
            var tokenNoKeep = new object();
            rec.GoalStart(tokenNoKeep, null, "drop:Wood", "drop", "Wood", 5, "llm:claude#2b", new ExpCond());
            rec.GoalEnd(tokenNoKeep, drop.Summary(), "completed", "", -1, new ExpCond());
            var savedNoKeep = rec.Book.Rows[rec.Book.Rows.Count - 1];
            Program.Check(savedNoKeep.cause == "",
                "completed goal_end clears cause by default without relying on Korean prefix matching");
            var rExh = Record("nothing left to explore", "exhausted", "");
            Program.Check(rExh.outcome == "exhausted" && rExh.cls == "" && rExh.cause == "", "goal end exhausted: empty cls and cause");
            var rBlock = Record("만들 방법이 없음 — 되풀이 실패로 뺀 행동: x(할 수 있는 행동이 기다리기뿐)", "blocked", "cannot_craft");
            Program.Check(rBlock.outcome == "blocked" && rBlock.cls == "cannot_craft" && rBlock.cause.Contains("만들 방법이 없음"),
                "goal end blocked: explicit cannot_craft is kept even when cause mentions '기다리기뿐'");
            var rCancelHost = Record("/ai stop", "cancelled", "", new ExpEndExtra { by = EndBy.Host });
            var rCancelDefault = Record("내부 재시작", "cancelled", "");
            Program.Check(rCancelHost.outcome == "cancelled" && rCancelHost.by == EndBy.Host && rCancelHost.cause == "/ai stop"
                && rCancelDefault.outcome == "cancelled" && rCancelDefault.by == EndBy.Code && rCancelDefault.cause == "내부 재시작",
                "goal end cancelled: explicit EndBy preserved, EndBy.None defaults to EndBy.Code");
            var rSys = Record("3 consecutive failures: HTTP 500 ", "system", "");
            var rUnk = Record("free time over", null, null);
            Program.Check(rSys.outcome == "system" && rSys.cls == "" && rSys.cause == "3 consecutive failures: HTTP 500 "
                && rUnk.outcome == "unknown" && rUnk.cls == "" && rUnk.cause == "free time over",
                "goal end system/unknown: cause preserved and null outcome falls back to unknown");

            // AIStepResult.Decide -> ToGoalEnd supplies explicit values for every step end path
            var geNoChest = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Why = StepWhy.NoChestRoom }).ToGoalEnd();
            var geMat = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Why = StepWhy.MaterialShort }).ToGoalEnd();
            var geWait = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Why = StepWhy.NothingToDo }).ToGoalEnd();
            var geSrc = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Why = StepWhy.NotInChest }).ToGoalEnd();
            var geUnk = AIStepResult.Decide(new StepEndIn { Path = StepPath.Unconfirmed, Detail = "확인 안 됨" }).ToGoalEnd();
            Program.Check(geNoChest.Outcome == "blocked" && geNoChest.Cls == "no_place"
                && geMat.Outcome == "blocked" && geMat.Cls == "cannot_craft"
                && geWait.Outcome == "blocked" && geWait.Cls == "only_wait"
                && geSrc.Outcome == "blocked" && geSrc.Cls == "no_source"
                && geUnk.Outcome == "unknown" && geUnk.Cls == "",
                "AIStepResult.Decide -> ToGoalEnd maps step reasons directly to explicit Outcome and Cls");
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}
