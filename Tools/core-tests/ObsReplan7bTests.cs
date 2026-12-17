// Upper observation boundaries, structured replans and execution-failure payloads.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class ObsReplan7bTests
{
    static void Check(bool ok, string what, string detail = "")
        => Program.Check(ok, detail == "" ? what : what + " — " + detail);

    static string Src(string relPath)
        => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", relPath)).Replace("\r\n", "\n");

    static string Esc(string s) => TestReportInputs.Esc(s);

    static string Render(EventRecord ev) => AIReportEvents.RenderEvent(ev, 0, 0);

    public static void Run()
    {
        TestUpperObsBoundaryAndWiring();
        TestReplanPayloadsAndImmutability();
        TestMoveScriptAndChestApproach4Combos();
        TestExecFailPayloadsAndK1Outcome();
        TestLifeResultFact();
        TestGoalObsFactAndAIStallText();
        TestUpperBlockedObservations();
    }

    static void TestUpperObsBoundaryAndWiring()
    {
        // Structural S3 suppression: IsLifeResult + same Run + same GoalRev suppresses part1 without string comparison
        var lifeRes = new LifeResultFact("farm", "hoe", true, 4, 4, 4, 0, 0, "changed_tiles", LifeResultOutcome.Success);
        var life = new LifeObsFact(lifeRes, 77, 1000, 12);
        var lifeExecDiffText = new ExecutionObsFact("다른 텍스트 B", "농사", "", true, 12, "밭 가꾸기", 77, 1000, 12, -1, "", 0, "", null);
        var nonLifeSameText = new ExecutionObsFact("농사 결과 텍스트 A", "채집", "", false, 12, "밭 가꾸기", 77, 1000, 12, -1, "", 0, "", null);
        var emptyLife = new LifeObsFact(null, 77, 1000, 12);
        Check(life.HasResult && !emptyLife.HasResult
            && AIReportObs.ExecutionField(lifeExecDiffText, life, Esc) == "\"execution_observation\":\"없음\","
            && AIReportObs.ExecutionField(nonLifeSameText, life, Esc) == "\"execution_observation\":\"농사 결과 텍스트 A\","
            && AIReportObs.ExecutionField(lifeExecDiffText, emptyLife, Esc) == "\"execution_observation\":\"다른 텍스트 B\",",
            "OR7B-E2-1. structural life suppression checks IsLifeResult/Run/GoalRev/HasResult without string Equals");

        // Structural key dedup: same (GoalRev, Run, SkillName, Key) omits part1; different GoalRev/Run/Skill preserves both
        var activeDup = new[]
        {
            new ActiveObsEntry("explicit-max-0:상한", "상한 도달"),
            new ActiveObsEntry("explicit-max-0:상한", "상한 도달 (중복 키)"),
            new ActiveObsEntry("", "비정규 메모"),
            new ActiveObsEntry("", "비정규 메모"),
        };
        var sameRunAndKey = new ExecutionObsFact("묶음 채집: 상한 도달", "묶음 채집", "explicit-max-0:상한", false, 9, "구리 모으기", 5, 200, 9, 9, "구리 모으기", 5, "묶음 채집", activeDup);
        var diffRunSameKey = new ExecutionObsFact("묶음 채집: 상한 도달", "묶음 채집", "explicit-max-0:상한", false, 9, "구리 모으기", 4, 199, 9, 9, "구리 모으기", 5, "묶음 채집", new[] { new ActiveObsEntry("explicit-max-0:상한", "상한 도달") });
        var diffGoalSameKey = new ExecutionObsFact("묶음 채집: 상한 도달", "묶음 채집", "explicit-max-0:상한", false, 8, "구리 모으기", 5, 199, 9, 9, "구리 모으기", 5, "묶음 채집", new[] { new ActiveObsEntry("explicit-max-0:상한", "상한 도달") });
        var diffSkillSameKey = new ExecutionObsFact("채집: 상한 도달", "채집", "explicit-max-0:상한", false, 9, "구리 모으기", 5, 200, 9, 9, "구리 모으기", 5, "묶음 채집", new[] { new ActiveObsEntry("explicit-max-0:상한", "상한 도달") });
        Check(AIReportObs.ExecutionField(sameRunAndKey, LifeObsFact.Empty, Esc) == "\"execution_observation\":\"실행 중 관측: 상한 도달 / 비정규 메모\","
            && AIReportObs.ExecutionField(diffRunSameKey, LifeObsFact.Empty, Esc) == "\"execution_observation\":\"묶음 채집: 상한 도달 / 실행 중 관측: 상한 도달\","
            && AIReportObs.ExecutionField(diffGoalSameKey, LifeObsFact.Empty, Esc) == "\"execution_observation\":\"앞 목표 '구리 모으기' 실행 결과: 묶음 채집: 상한 도달 / 실행 중 관측: 상한 도달\","
            && AIReportObs.ExecutionField(diffSkillSameKey, LifeObsFact.Empty, Esc) == "\"execution_observation\":\"채집: 상한 도달 / 실행 중 관측: 상한 도달\",",
            "OR7B-E2-2. structural key dedup omits part1 only on matching (GoalRev, Run, SkillName, Key) and preserves distinct runs/goals");

        // Zero render-layer string stripping and source-level wiring checks
        string obsSrc = Src("Core/AIReportObs.cs");
        string skillSrc = Src("AISkill.cs");
        string loopSrc = Src("AIBrain.Loop.cs");
        string combatSrc = Src("AIBrain.CombatScript.cs");
        string craftSrc = Src("AICraft.cs");
        string expSrc = Src("AIExpedition.cs");
        string gatherSrc = Src("AIGathering.cs");
        string travelSrc = Src("AITravel.cs");
        string lifeSrc = Src("AILife.cs");
        string invSrc = Src("AIInventory.cs");

        int idxTickUpdate = skillSrc.IndexOf("_lastObsLowerOnly = lowerOnly;", StringComparison.Ordinal);
        int idxEarlyReturn = skillSrc.IndexOf("if (!_observations.Add(obsKey)) return;", StringComparison.Ordinal);
        Check(!obsSrc.Contains("StripLowerGuidance")
            && skillSrc.Contains("public readonly struct SkillObsMeta")
            && skillSrc.Contains("protected internal void RemoveExecutionObservationAt(int idx)")
            && idxTickUpdate > 0 && idxEarlyReturn > idxTickUpdate
            && skillSrc.Contains("lowerOnly: _lastObsLowerOnly, obsKey: _lastObsKey")
            && craftSrc.Contains("RemoveExecutionObservationAt(idx);")
            && loopSrc.Contains("S.UpperExecutionGoalRev = S.ExecutionGoalRevision;")
            && loopSrc.Contains("S.UpperExecutionGoalRef = S.ExecutionGoalRef;")
            && loopSrc.Contains("S.UpperExecutionRun = S.ExecutionRun;")
            && loopSrc.Contains("S.UpperExecutionUnix = S.ExecutionUnix;")
            && loopSrc.Contains("ClearUpperExecutionMirror();")
            && combatSrc.Contains("ClearUpperExecutionMirror();"),
            "OR7B-E2-3. zero render-layer stripping; AISkill tick-state update before dedup return; mirror attribution & 3-site lifetime; AICraft atomic removal");

        Check(expSrc.Contains("string fact = \"명시 확보 조건으로 추가 몸 입력 보류: \" + why;")
            && expSrc.Contains("AIBrain.ObserveExecution(fact, notifyUpper: true);")
            && gatherSrc.Contains("ObserveOnce(\"explicit-max-\" + _index + \":\" + limited, limited);")
            && Regex.Matches(gatherSrc, @"DiscoveryTail,\s*lowerOnly:\s*true").Count == 2
            && Regex.Matches(travelSrc, @"ObserveOnce\([^\n]+lowerOnly:\s*true").Count == 4
            && lifeSrc.Contains("AIBrain.ObserveExecution(AIReportObs.RenderLifeResult(result), skill, isLifeResult: true);"),
            "OR7B-E2-4. explicit caps are reported once as facts, six movement/discovery signals stay local and life results carry their flag");

        VerifyInventoryObservations(invSrc);

        // All new state fields registered in Core/AIWFields.cs
        var registered = new HashSet<string>(AIWFields.Table.Select(l => l.Split('\t')[0]), StringComparer.Ordinal);
        var expectedFields = new[]
        {
            "AIBrain.State.UpperExecutionReason",
            "AIBrain.State.UpperExecutionSkillName",
            "AIBrain.State.UpperExecutionKey",
            "AIBrain.State.UpperExecutionIsLife",
            "AIBrain.State.UpperExecutionGoalRev",
            "AIBrain.State.UpperExecutionGoalRef",
            "AIBrain.State.UpperExecutionRun",
            "AIBrain.State.UpperExecutionUnix",
            "AIExpedition.State.LimitOwnerErrorKind",
        };
        var missing = expectedFields.Where(k => !registered.Contains(k)).ToList();
        Check(missing.Count == 0, "OR7B-E2-5. all 9 new state fields registered in AIWFields.Table", string.Join(", ", missing));
    }

    static void VerifyInventoryObservations(string invSrc)
    {
        var expected = new (string key, string text)[]
        {
            ("inventory-hand-pending", "핫바 이동 후 실제 손 장비를 아직 확인하지 못함"),
            ("inventory-swap-pending", "교환 요청 후 양 슬롯 변화를 아직 확인하지 못함"),
            ("inventory-use-pending", "사용 입력 후 수량 감소를 아직 확인하지 못함"),
            ("inventory-bulk-pending", "정리 요청 후 칸 변화를 아직 확인하지 못함"),
            ("inventory-transfer-pending", "이동 요청 후 출발 감소와 목적 증가를 같은 수량으로 아직 확인하지 못함"),
            ("inventory-recipient-approach", "수령자 접근 30초 경과, 아직 내려놓지 않음"),
        };
        var tree = CSharpSyntaxTree.ParseText(invSrc).GetRoot();
        var calls = tree.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(inv => inv.Expression is IdentifierNameSyntax id && id.Identifier.ValueText == "ObserveOnce")
            .Select(inv => inv.ArgumentList.Arguments).ToList();
        foreach (var e in expected)
        {
            var matches = calls.Where(args => args.Count > 0 && args[0].Expression is LiteralExpressionSyntax lit
                && lit.Token.ValueText == e.key).ToList();
            Check(matches.Count == 1 && matches[0].Count == 2
                && matches[0][1].Expression is LiteralExpressionSyntax reason && reason.Token.ValueText == e.text,
                $"OR7B-E2-4b. {e.key} reports its exact fact directly");
        }
        var dropCalls = calls.Where(args => args.Count > 0 && args[0].Expression is InterpolatedStringExpressionSyntax key
            && key.ToString().Contains("inventory-drop-pending:")).ToList();
        var assignments = tree.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .Where(a => a.Left.ToString() == "_deliveryObservation").Select(a => a.Right.ToString()).ToList();
        Check(dropCalls.Count == 1 && dropCalls[0].Count == 2
            && dropCalls[0][0].Expression.ToString() == "$\"inventory-drop-pending:{removed}:{floorRemoved}:{gained}:{recipientNow}\""
            && dropCalls[0][1].Expression.ToString() == "_deliveryObservation"
            && assignments.Any(a => a.Contains("수령 귀속 미확인, 재전송 없음"))
            && assignments.All(a => !a.Contains("재판단") && !a.Contains("다시 판단") && !a.Contains("다음 행동")),
            "OR7B-E2-4c. drop observation keeps the dynamic key and the unconfirmed delivery fact without guidance");
    }

    static void TestReplanPayloadsAndImmutability()
    {
        // 2. GatherScriptStall
        var gatherBlocked = new List<string> { "광맥 (3,4)", "광맥 (5,6)" };
        var ev2 = EventRecord.ReplanGatherScriptStall("채집 정체", gatherBlocked, "남은 광맥 없음");
        string r2Before = Render(ev2);
        gatherBlocked.Add("변조됨");
        string r2After = Render(ev2);
        Check(r2Before == "채집 정체 갈 수 없는 대상: 광맥 (3,4) / 광맥 (5,6) 살펴본 것: 남은 광맥 없음" && r2Before == r2After,
            "OR7B-E3-2. GatherScriptStall parity and defensive copy");

        // 4. MoveScriptStall
        var moveBlocked = new List<string> { "출구 (9,9)" };
        var ev4 = EventRecord.ReplanMoveScriptStall("탐험: 새로 본 칸 없음.", moveBlocked);
        string r4Before = Render(ev4);
        moveBlocked[0] = "변조됨";
        Check(r4Before == "탐험: 새로 본 칸 없음. 갈 수 없는 곳: 출구 (9,9)" && Render(ev4) == r4Before,
            "OR7B-E3-4. MoveScriptStall parity and defensive copy");

        // 8. LimitOwnerError (both enum branches)
        var ev8a = EventRecord.ReplanLimitOwnerError(LimitOwnerErrorKind.AmbiguousOrder);
        var ev8b = EventRecord.ReplanLimitOwnerError(LimitOwnerErrorKind.CannotChangeExplicit);
        Check(Render(ev8a) == "명시 상한의 원래 부탁을 확정하지 못함. max_order와 따르는 원부탁을 상위가 다시 지정해야 함"
            && Render(ev8b) == "같은 원부탁의 사용자 명시 상한을 새 계획만으로 변경할 수 없음",
            "OR7B-E3-8. LimitOwnerError both enum branches match baseline byte-for-byte");

        // 9. RareOpportunity (trailing guidance removed; items/reasons/at preserved; defensive copy)
        var fresh = new List<string> { "TinOre@10,20" };
        var reasons = new List<string> { "TinOre=계획 품목" };
        var ev9 = EventRecord.ReplanRareOpportunity(fresh, reasons, "5,6");
        string r9Before = Render(ev9);
        fresh.Add("CopperOre@1,1");
        reasons.Clear();
        Check(r9Before == "현장 이탈 선택 전에 미검토 자원 기회: TinOre@10,20; 관련 근거 TinOre=계획 품목; 위치 5,6. 재방문 이동이 필요해짐."
            && !r9Before.Contains("유효한 현장 행동은 계속 판단.")
            && Render(ev9) == r9Before,
            "OR7B-E3-9. RareOpportunity drops trailing guidance only and defensively copies lists");

        // 10. PremiseLost (4-slot " / " including exact fa7321f0c spacing preserved)
        var obs10 = new GoalObsFact(GoalCompletionFact.Empty, new GoalBlockedFact(GoalBlockedKind.Inventory), PlaceNoChoiceFact.Empty);
        var ev10 = EventRecord.ReplanPremiseLost("구리 모으기", "10,-4", obs10);
        const string expected10 = "현재 채집 전제 상실과 맡은 범위의 실행 대안 부재:  / 목표 진척 후보 없음.    /  / ";
        Check(Render(ev10) == expected10 && AIReportObs.JoinGoalSources4(obs10) == " / 목표 진척 후보 없음.    /  / ",
            "OR7B-E3-10. PremiseLost preserves exact fa7321f0c 4-slot ' / ' layout including empty-slot spaces");

        // 11. MaintenanceLost
        var item11 = new MaintenanceItemFact("CopperMiningPick", 0, 0, 90, 1, GearRole.Pick, 0, 0);
        var lost11 = new MaintenanceLostFact(true, "upgrade", 4, item11, "station:UpgradeForge@3,4", "자기 업그레이드 칸이 비어 있음", 5, true, false);
        var ev11 = EventRecord.ReplanMaintenanceLost(lost11);
        const string expected11 = "정비 장비를 잃음 — 회수 불가로 기록을 자동 포기함: 자기 pending 장비 CopperMiningPick(변형 0, 부서짐(내구도 0/최대 90) — 들고 쳐도 도구 효과 없음(캐기는 맨손 수준), 개수 1)(원래 슬롯 4, 투입 확인, 레벨 변화 미확인)를 station:UpgradeForge@3,4에서 돌려받을 수 없음: 자기 업그레이드 칸이 비어 있음(직접 보고 확인). 자기 업그레이드 칸은 이 캐릭터의 칸이라 다른 플레이어가 꺼낼 수 없음; 어디로 갔는지는 확인 못 함";
        Check(Render(ev11) == expected11,
            "OR7B-E3-11. MaintenanceLost structured payload render parity");

        // 12. SmeltTakeStall
        var stall12 = new SmeltStallFact("station:Furnace@2,2", "CopperOre", 25, "CopperBar", 5, 60, 4f, -1f);
        var ev12 = EventRecord.ReplanSmeltTakeStall(stall12);
        Check(Render(ev12) == "자동 가공 꺼내기 정체(기다리기는 진척으로 세지 않음): station:Furnace@2,2이(가) 멈췄을 수 있음 — 전기·자동화 조건 확인(입력 CopperOre 25개(CopperBar 5개분)가 60초째 그대로, 1개 약 4초; 가공 타이머가 보이지 않음). 곁에서 기다려도 나오지 않을 수 있음 — 다른 단계로 바꾸거나 시설 상태를 확인",
            "OR7B-E3-12. SmeltTakeStall parity");

        // 13. OrderCompletionConflict (", 목표 세대 N" removed; GoalRevision kept in key/scope; defensive copy)
        var orderIds = new List<int> { 3, 7 };
        var ev13 = EventRecord.ReplanOrderCompletionConflict(orderIds, "llm:a#5", "미완료 단계 남음", "새 계획 거절됨");
        string r13Before = Render(ev13);
        orderIds.Add(99);
        string expected13 = "원래 부탁 #3,#7 완료 선언을 보류함. 운반 계획 llm:a#5. 미완료 단계 남음. 새 계획은 실행되지 않았음 (새 계획 거절됨). 현재 관측으로 부탁의 완료·계속·미룸·포기를 다시 판단해야 함.";
        Check(r13Before == expected13 && !r13Before.Contains("목표 세대") && Render(ev13) == r13Before,
            "OR7B-E3-13. OrderCompletionConflict drops only GoalRevision text and defensively copies OrderIds");

        // 14. SalvageStationGone
        var item14 = new MaintenanceItemFact("CopperMiningPick", 0, 10, 90, 1, GearRole.Pick, 0, 0);
        const string gone14 = "분해대 station:SalvageAndRepairStation@3,4가 자리에서 사라져 넣어 둔 CopperMiningPick(변형 0, 닳음(내구도 10/90, 11%) — 곧 부서짐, 개수 1)을(를) 확인하지 못해 회수 기록을 마침";
        var ev14 = EventRecord.ReplanSalvageStationGone("station:SalvageAndRepairStation@3,4", item14);
        Check(ev14.SubKind == (int)ReplanKind.SalvageStationGone
            && ev14.Subject.Flag == false
            && Render(ev14) == "분해대 소실 — " + gone14,
            "OR7B-E3-14. SalvageStationGone structured payload and render parity");

        var kinds = new[]
        {
            (ev2, ReplanKind.GatherScriptStall, 11), (ev4, ReplanKind.MoveScriptStall, 13),
            (ev8a, ReplanKind.LimitOwnerError, 17), (ev9, ReplanKind.RareOpportunity, 18),
            (ev10, ReplanKind.PremiseLost, 19), (ev11, ReplanKind.MaintenanceLost, 20),
            (ev12, ReplanKind.SmeltTakeStall, 21), (ev13, ReplanKind.OrderCompletionConflict, 22),
            (ev14, ReplanKind.SalvageStationGone, 23),
        };
        foreach (var (ev, kind, number) in kinds)
        {
            var copy = ev.WithReplanContext("llm:a#3", ev.Subject.Flag).WithTiming(123, 9).WithSeq(5).Copy();
            Check((int)kind == number && ev.Kind == EventKind.ReplanRequest && ev.SubKind == number
                && copy.Kind == ev.Kind && copy.SubKind == number && copy.CauseId == "llm:a#3"
                && copy.GoalRev == 9 && copy.Unix == 123 && copy.Seq == 5 && Render(copy) == Render(ev),
                $"OR7B-E3-kind. {kind} keeps code {number} and its rendered payload across replan and delivery");
        }
        Check(new[] { 10, 12, 14, 15, 16 }.All(n => !Enum.IsDefined(typeof(ReplanKind), n)),
            "OR7B-E3-retired. retired replan codes remain unused");

        string plannerSrc = Src("AIPlanner.cs");
        string expSrc = Src("AIExpedition.cs");
        Check(plannerSrc.Contains("completionConflictKey = $\"{S.Plan.Source}|{AIGoals.GoalRevision}|")
            && plannerSrc.Contains("string scope = $\"{S.Plan.Source}|{AIGoals.GoalRevision}\";")
            && !expSrc.Contains("\"leave:\" + fact")
            && expSrc.Contains("\"limit-owner:\"+s.Goal.source"),
            "OR7B-E3-keys. completion conflicts and explicit limits retain separate dedup keys; leaving-opportunity replan removed");
    }

    static void TestMoveScriptAndChestApproach4Combos()
    {
        var P = MoveRunParams.Default;
        MoveRunFacts MakeFacts(int hunger)
            => new MoveRunFacts
            {
                Now = 10f,
                Step = GoalKind.Goto,
                HasDest = true,
                DestX = 12f,
                DestY = -8f,
                DestLabel = "지목 상자 (12,-8)",
                DestJudged = true,
                X = 0f,
                Y = 0f,
                Hp = 85,
                MaxHp = 100,
                Hunger = hunger,
                SeenCells = 50,
            };

        var waitOnly = new List<MoveRow> { new MoveRow { Kind = "wait", Key = "wait", ExKey = "wait" } };

        // 1) Hunger observed (>= 0)
        var stObserved = new MoveRunState(1);
        var pObserved = stObserved.Decide(waitOnly, MakeFacts(64), P);
        string moveObserved = Render(EventRecord.ReplanMoveScriptStall(pObserved.ReplanReason, new[] { "문 (5,-3)" }));
        string chestObserved = AIDestApproachRules.FormatBlockReason("지목 상자 접근", pObserved.ReplanReason, "지목 상자 (12,-8)", 12, -8);

        // 2) Hunger unobserved (< 0)
        var stUnobserved = new MoveRunState(1);
        var pUnobserved = stUnobserved.Decide(waitOnly, MakeFacts(-1), P);
        string moveUnobserved = Render(EventRecord.ReplanMoveScriptStall(pUnobserved.ReplanReason, new[] { "문 (5,-3)" }));
        string chestUnobserved = AIDestApproachRules.FormatBlockReason("지목 상자 접근", pUnobserved.ReplanReason, "지목 상자 (12,-8)", 12, -8);

        Check(pObserved.Replan && pUnobserved.Replan
            && !pObserved.ReplanReason.Contains("체력 ") && !pObserved.ReplanReason.Contains("배고픔 ")
            && !pUnobserved.ReplanReason.Contains("체력 ") && !pUnobserved.ReplanReason.Contains("배고픔 ")
            && pObserved.ReplanReason == pUnobserved.ReplanReason
            && moveObserved.StartsWith("가기:", StringComparison.Ordinal)
            && moveObserved.Contains("지목 상자 (12,-8)")
            && moveObserved.Contains("갈 수 없는 곳: 문 (5,-3)")
            && moveObserved.Contains("스크립트는 답을 기다리는 동안 'M-기다림'(으)로 움직임.")
            && chestObserved.StartsWith("지목 상자 접근:", StringComparison.Ordinal)
            && !chestObserved.Contains("가기:")
            && !chestObserved.Contains("체력 ") && !chestObserved.Contains("배고픔 ")
            && !chestObserved.Contains("스크립트는 답을 기다리는 동안")
            && chestObserved.Contains("지목 상자 (12,-8)")
            && chestObserved == chestUnobserved
            && moveObserved == moveUnobserved,
            "OR7B-E3-15. AIMoveRun <-> AIDestApproachRules x (hunger observed / unobserved) 4 combinations omit HP/Hunger while preserving coordinates, prefix rewrite, and waiting tail",
            $"move='{moveObserved}' | chest='{chestObserved}'");
    }

    static void TestExecFailPayloadsAndK1Outcome()
    {
        // #3 DigFillNoBlock: all 4 causes distinct and RowDesc/NoBlockEvent share exact DigFillDebt.FormatWhy
        var causes = new (DigFillWhyKind kind, string detail, string expectedWhy)[]
        {
            (DigFillWhyKind.OpenIsEnough, "", "길을 여는 걸음이라 지나간 뒤 메움"),
            (DigFillWhyKind.DoneOnTile, "", "걸음이 끝날 때 열린 채(몸이 그 칸에 있거나 목표 칸)"),
            (DigFillWhyKind.WalkStopped, "전투 끼어듦", "걸음이 끊김: 전투 끼어듦"),
            (DigFillWhyKind.PlaceFailed, "자리 막힘", "놓기 실패: 자리 막힘"),
            (DigFillWhyKind.Other, "기타 사유", "기타 사유"),
        };
        bool digWhyOk = true;
        var seenWhy = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in causes)
        {
            string formatted = DigFillDebt.FormatWhy(c.kind, c.detail);
            string rowDesc = DigFillDebt.RowDesc(4, -2, "WallDirtBlock", c.kind, c.detail, true);
            string noBlock = Render(EventRecord.BaseWorldDigFillNoBlock(4, -2, c.kind, c.detail));
            if (formatted != c.expectedWhy
                || !seenWhy.Add(formatted)
                || rowDesc != DigFillDebt.RowDesc(4, -2, "WallDirtBlock", formatted, true)
                || noBlock != DigFillDebt.NoBlockEvent(4, -2, formatted))
            {
                digWhyOk = false;
                break;
            }
        }
        Check(digWhyOk, "OR7B-E7-1. DigFillWhyKind distinguishes all 4 causes + Other and matches RowDesc and NoBlockEvent");

        // #4 + #76 DigFillDropped: all 4 DigFillDropKind values in single unified payload
        Check(Render(EventRecord.BaseWorldDigFillDropped(1, 2, DigFillDropKind.Expired, seconds: 900)) == DigFillDebt.DropEvent(1, 2, "900초 안에 메우지 못함")
            && Render(EventRecord.BaseWorldDigFillDropped(1, 2, DigFillDropKind.StaleTries, tries: 3, detail: "대상 변경")) == DigFillDebt.DropEvent(1, 2, "3번 놓지 못함(대상 변경)")
            && Render(EventRecord.BaseWorldDigFillDropped(1, 2, DigFillDropKind.PlaceFailed, detail: "물 위")) == DigFillDebt.DropEvent(1, 2, "놓을 수 없음(물 위)")
            && Render(EventRecord.BaseWorldDigFillDropped(1, 2, DigFillDropKind.TriesFailed, tries: 3, detail: "길 없음")) == DigFillDebt.DropEvent(1, 2, "3번 놓지 못함(길 없음)"),
            "OR7B-E7-2. DigFillDropKind unified payload matches all 4 drop causes byte-for-byte");

        // #6 DepositWaitFailed & #62 TidyFailed & #9 HostDoorLeftOpen cleanup
        string depLine = Render(EventRecord.StorageDepositWaitFailed("상자 길 없음"));
        string tidyRoute = Render(EventRecord.StorageTidyFailed("Wood", TidyFailKind.NoChestRoute));
        string tidySkill = Render(EventRecord.StorageTidyFailed("Wood", TidyFailKind.SkillFailed, "상자 가득"));
        Check(depLine == "대기 중 맡기기 못 함 — 상자 길 없음(가방의 남의 몫은 그대로, 다음 기회에 맡김)"
            && tidyRoute == "tidy: Wood 넣기 못 함 — 넣을 상자 줄을 만들지 못함(길·자리)(이번 대기에서는 다시 넣지 않음)"
            && tidySkill == "tidy: Wood 넣기 못 함 — 상자 가득(이번 대기에서는 다시 넣지 않음)"
            && Enum.GetValues(typeof(HostDoorOpenWhyKind)).Length == 4
            && !Src("AIEdge.Guard.cs").Contains("CloseFailed")
            && !Src("Core/AIReportEvents.World.cs").Contains("CloseFailed")
            && !Src("Core/AIReportEvents.World.cs").Contains("FailReason"),
            "OR7B-E7-3. DepositWaitFailed, TidyFailed (NoChestRoute/SkillFailed), and #9 CloseFailed dead branch cleanup verified");

        // #21 CraftK1PutBack end-to-end: MoveToCurrent -> MoveBack(FormatFullWhy) -> K1Json.Outcome + FormatEventLine
        var q = new AIPlanQueue();
        var take = new PlanStep("smelt", "CopperBar", 10, "station:Furnace@1,2") { Mode = "take" };
        var gather = new PlanStep("gather", "Wood", 10);
        q.Set("llm:a#1", new List<PlanStep> { take, gather });

        // Case A: BudgetExceeded decimal rounding boundaries (94.6 -> 95, 29.5 -> 30; 94.4 -> 94, 29.4 -> 29)
        // Compared directly against fixed baseline outcome JSON byte literals (never self-computed via K1Json.Outcome)
        var budUp = new CraftK1PutBackPayload(StepRefFact.Of(gather), K1PutBackKind.BudgetExceeded, elapsedSec: 94.6d, leftAtStartSec: 29.5d);
        var budDown = new CraftK1PutBackPayload(StepRefFact.Of(gather), K1PutBackKind.BudgetExceeded, elapsedSec: 94.4d, leftAtStartSec: 29.4d);
        q.MoveToCurrent(gather, "take:1", "ask:1", 10f, 29.5f, "station:Furnace@1,2", "CopperBar");
        q.MoveBack("budget", budUp.FormatFullWhy());
        var endedBudgetUp = q.TakeEnded();
        string k1JsonBudgetUp = K1Json.Outcome(endedBudgetUp.Step.Text, endedBudgetUp.End, 94.6f, endedBudgetUp.Why, "돌아와서", 5f);
        q.MoveToCurrent(gather, "take:1b", "ask:1b", 10f, 29.4f, "station:Furnace@1,2", "CopperBar");
        q.MoveBack("budget", budDown.FormatFullWhy());
        var endedBudgetDown = q.TakeEnded();
        string k1JsonBudgetDown = K1Json.Outcome(endedBudgetDown.Step.Text, endedBudgetDown.End, 94.4f, endedBudgetDown.Why, "돌아와서", 5f);
        const string expectedJsonBudgetUp = "{\"고른것\":\"예\",\"끼운단계\":\"gather Wood 10\",\"끝\":\"budget\",\"끼운초\":94.6,\"가공끝\":\"돌아와서\",\"돌아와남은초\":5,\"까닭\":\"95초째 진행 중(시작 때 남은 가공 30초)\"}";
        const string expectedJsonBudgetDown = "{\"고른것\":\"예\",\"끼운단계\":\"gather Wood 10\",\"끝\":\"budget\",\"끼운초\":94.4,\"가공끝\":\"돌아와서\",\"돌아와남은초\":5,\"까닭\":\"94초째 진행 중(시작 때 남은 가공 29초)\"}";
        Check(budUp.FormatFullWhy() == "95초째 진행 중(시작 때 남은 가공 30초)"
            && budDown.FormatFullWhy() == "94초째 진행 중(시작 때 남은 가공 29초)"
            && k1JsonBudgetUp == expectedJsonBudgetUp
            && k1JsonBudgetDown == expectedJsonBudgetDown
            && Render(EventRecord.CraftK1PutBack(budUp, "llm:a#1"))
                == "먼저 하던 뒤 단계 'gather Wood 10'가 오래 걸려(95초째 진행 중(시작 때 남은 가공 30초)) 원래 차례로 되돌리고 꺼내기로 돌아옴",
            "OR7B-E7-4. K1PutBack BudgetExceeded matches fixed baseline outcome JSON literals and :F0 rounding across MoveBack");

        // Case B: Orphaned long reason (>60 chars + surrogate pair) + Normal StepEnded (trigger: What) + CannotStart
        string longDetail = new string('가', 55) + "긴사유끝\uD83D\uDD25이후문자";
        var stepOrphan = new CraftK1PutBackPayload(StepRefFact.Of(gather), K1PutBackKind.StepEnded, trigger: "goal_blocked", detail: longDetail, orphaned: true);
        var stepNormal = new CraftK1PutBackPayload(StepRefFact.Of(gather), K1PutBackKind.StepEnded, trigger: "goal_blocked", detail: "길 없음", orphaned: false);
        var stepCannotStart = new CraftK1PutBackPayload(StepRefFact.Of(gather), K1PutBackKind.CannotStart, detail: "재료 부족");
        q.MoveToCurrent(gather, "take:2", "ask:2", 20f, 40f, "station:Furnace@1,2", "CopperBar");
        q.MoveBack("blocked", stepOrphan.FormatFullWhy());
        var endedOrphan = q.TakeEnded();
        string k1JsonOrphan = K1Json.Outcome(endedOrphan.Step.Text, endedOrphan.End, 12.3f, endedOrphan.Why, "돌아와서", 25f);
        q.MoveToCurrent(gather, "take:3", "ask:3", 20f, 40f, "station:Furnace@1,2", "CopperBar");
        q.MoveBack("blocked", stepNormal.FormatFullWhy());
        var endedNormal = q.TakeEnded();
        string k1JsonNormal = K1Json.Outcome(endedNormal.Step.Text, endedNormal.End, 8.5f, endedNormal.Why, "돌아와서", 20f);
        q.MoveToCurrent(gather, "take:4", "ask:4", 20f, 40f, "station:Furnace@1,2", "CopperBar");
        q.MoveBack("blocked", stepCannotStart.FormatFullWhy());
        var endedCannotStart = q.TakeEnded();
        string k1JsonCannotStart = K1Json.Outcome(endedCannotStart.Step.Text, endedCannotStart.End, 0f, endedCannotStart.Why, "돌아와서", 20f);
        string expectedJsonOrphan = "{\"고른것\":\"예\",\"끼운단계\":\"gather Wood 10\",\"끝\":\"blocked\",\"끼운초\":12.3,\"가공끝\":\"돌아와서\",\"돌아와남은초\":25,\"까닭\":\"" + longDetail + "\"}";
        const string expectedJsonNormal = "{\"고른것\":\"예\",\"끼운단계\":\"gather Wood 10\",\"끝\":\"blocked\",\"끼운초\":8.5,\"가공끝\":\"돌아와서\",\"돌아와남은초\":20,\"까닭\":\"goal_blocked: 길 없음\"}";
        const string expectedJsonCannotStart = "{\"고른것\":\"예\",\"끼운단계\":\"gather Wood 10\",\"끝\":\"blocked\",\"끼운초\":0,\"가공끝\":\"돌아와서\",\"돌아와남은초\":20,\"까닭\":\"시작할 수 없음 — 재료 부족\"}";
        string evLineOrphan = Render(EventRecord.CraftK1PutBack(stepOrphan, "llm:a#1"));
        Check(stepOrphan.FormatFullWhy() == longDetail
            && k1JsonOrphan == expectedJsonOrphan
            && k1JsonNormal == expectedJsonNormal
            && k1JsonCannotStart == expectedJsonCannotStart
            && evLineOrphan == $"먼저 하던 뒤 단계 'gather Wood 10'가 막혀({new string('가', 55)}긴사유끝…) 원래 차례로 되돌리고 꺼내기로 돌아옴"
            && stepNormal.FormatFullWhy() == "goal_blocked: 길 없음"
            && stepCannotStart.FormatFullWhy() == "시작할 수 없음 — 재료 부족",
            "OR7B-E7-5. K1PutBack Orphaned/Normal/CannotStart match fixed baseline outcome JSON literals while truncating event line at 60 surrogate-safe chars");

        // Failure memory FailKey independence (WalkFailWords unchanged)
        var wf = WalkFailWords.Of("이동 실패: ", "길 없음(벽 막힘)", "길 없음[벽]", "길 없음", ". 다음 수단", NavFail.NoWay, null);
        Check(wf.KeyFor(wf.Reason) == "이동 실패: 길 없음[벽]. 다음 수단"
            && wf.HeadFor(wf.Reason) == "이동 실패: 길 없음. 다음 수단",
            "OR7B-E7-6. WalkFailWords FailKey/FailHead stay independent of event payload rendering");
    }

    static void TestLifeResultFact()
    {
        // LifeResultFact 3 outcomes via production AIReportObs.ClassifyLifeOutcome + RenderLifeResult vs fixed baseline literals
        var okOutcome = AIReportObs.ClassifyLifeOutcome(failed: false, work: 4, tried: 4, partlyFailed: false, reason: "");
        var okFact = new LifeResultFact("farm", "hoe", true, 4, 4, 4, 0, 0, "changed_tiles", okOutcome);
        const string expectedOk = "농사 · 일구기 결과(칸 상태가 바뀐 것으로 셈): 목표 요청 4칸 / 이번 실행이 시도한 4칸 / 일이 된 것으로 확인한 4칸 / 가방에 받은 것 0개 / 목표에 남은 0칸";

        // Progress-after-failure: Status == Failed MUST yield AllFailed (" · 실패 이유: ") even when work > 0 and partlyFailed == true
        var failOutcome = AIReportObs.ClassifyLifeOutcome(failed: true, work: 2, tried: 4, partlyFailed: true, reason: "도구 내구도 0");
        var failAfterProgress = new LifeResultFact("farm", "water", true, 4, 4, 2, 0, 2, "changed_tiles", failOutcome, "도구 내구도 0");
        const string expectedFailAfterProgress = "농사 · 물 주기 결과(칸 상태가 바뀐 것으로 셈): 목표 요청 4칸 / 이번 실행이 시도한 4칸 / 일이 된 것으로 확인한 2칸 / 가방에 받은 것 0개 / 목표에 남은 2칸 · 실패 이유: 도구 내구도 0";

        var partialOutcomeFlag = AIReportObs.ClassifyLifeOutcome(failed: false, work: 2, tried: 4, partlyFailed: true, reason: "막는 것 벽");
        var partialOutcomeText = AIReportObs.ClassifyLifeOutcome(failed: false, work: 2, tried: 4, partlyFailed: false, reason: "접근 실패");
        var nonPartialOutcome = AIReportObs.ClassifyLifeOutcome(failed: false, work: 2, tried: 4, partlyFailed: false, reason: "안 된 칸 2곳");
        var partialFact = new LifeResultFact("farm", "water", true, 4, 4, 2, 0, 2, "changed_tiles", partialOutcomeFlag, "막는 것 벽");
        const string expectedPartial = "농사 · 물 주기 결과(칸 상태가 바뀐 것으로 셈): 목표 요청 4칸 / 이번 실행이 시도한 4칸 / 일이 된 것으로 확인한 2칸 / 가방에 받은 것 0개 / 목표에 남은 2칸 · 일부 미완료 사유: 막는 것 벽";

        Check(okOutcome == LifeResultOutcome.Success
            && failOutcome == LifeResultOutcome.AllFailed
            && partialOutcomeFlag == LifeResultOutcome.PartialFailed
            && partialOutcomeText == LifeResultOutcome.PartialFailed
            && nonPartialOutcome == LifeResultOutcome.Success
            && AIReportObs.RenderLifeResult(okFact) == expectedOk
            && AIReportObs.RenderLifeResult(failAfterProgress) == expectedFailAfterProgress
            && AIReportObs.RenderLifeResult(partialFact) == expectedPartial,
            "OR7B-C3-1. ClassifyLifeOutcome + RenderLifeResult match fixed baseline literals across Success/AllFailed/PartialFailed");

        Check(AIReportObs.LifeField(LifeObsFact.Empty, Esc) == "",
            "OR7B-C3-2a. menu alone emits no life observation");

        var fail0Fact = new LifeResultFact("farm", "hoe", true, 4, 4, 0, 0, 4, "changed_tiles", LifeResultOutcome.AllFailed, "길 없음");
        string fail0Rendered = AIReportObs.RenderLifeResult(fail0Fact);
        string upperResultWithNotice = AIReportObs.LifeField(new LifeObsFact(fail0Fact, 11, 500, 3), Esc);
        Check(upperResultWithNotice == $"\"life_observation\":\"{Esc(fail0Rendered)}\","
            && !upperResultWithNotice.Contains("프로그램이 생활 목록을 닫음")
            && !upperResultWithNotice.Contains("생활 목록 열림:"),
            "OR7B-C3-2b. the upper field carries the failed result without local notices");

        string upperProgressFail = AIReportObs.LifeField(new LifeObsFact(failAfterProgress, 12, 501, 3), Esc);
        Check(upperProgressFail == $"\"life_observation\":\"{Esc(expectedFailAfterProgress)}\","
            && !upperProgressFail.Contains("생활 목록 열림:"),
            "OR7B-C3-2c. scene 3 (progress after failure): Status==Failed wins and upper JSON omits menu state");

        // AILife.cs source checks: ResultFact reset in Sync(), ClassifyLifeOutcome wiring, AppendLifeReason deleted
        string lifeSrc = Src("AILife.cs");
        Check(lifeSrc.Contains("public LifeResultFact ResultFact;")
            && lifeSrc.Contains("s.ResultFact = null;")
            && lifeSrc.Contains("string failReason = facts?.FailDetail ?? skill.Reason ?? \"\";")
            && lifeSrc.Contains("bool failed = skill.Status == SkillStatus.Failed;")
            && lifeSrc.Contains("AIReportObs.ClassifyLifeOutcome(")
            && lifeSrc.Contains("s.ResultFact = result;")
            && lifeSrc.Contains("if (s == null || s.ResultFact == null) return LifeObsFact.Empty;")
            && !Src("Core/AIFailureReport.cs").Contains("AppendLifeReason"),
            "OR7B-C3-3. AILife delegates outcome classification to AIReportObs.ClassifyLifeOutcome and AppendLifeReason is deleted");
    }

    static void TestGoalObsFactAndAIStallText()
    {
        // GoalCompletionFact: non-domain 4 kinds + DomainDone
        var cFollow = GoalCompletionFact.FollowTimeout();
        var cInvPlain = GoalCompletionFact.InventoryCountMet("요청 수량 확보", 5, 5);
        var cInvMore = GoalCompletionFact.InventoryCountMet("요청 수량 확보", 6, 5, "요청 수량 확보 5개에 닿아 이어 캐는 중");
        var cMaxSec = GoalCompletionFact.MaxSecondsReached(45, 3, 10);
        var cHandEnd = GoalCompletionFact.HandEnd("보이는 광맥 소진", 4, 10);
        var cDomain = GoalCompletionFact.Domain("기지 도착 확인");
        var cMaintBatch = GoalCompletionFact.Maintenance(new MaintenanceGoalDoneFact(
            MaintenanceDoneKind.BatchRepairDone,
            new[] { (51, "CopperSword") },
            new[] { (4, "IronPick") },
            "장비 정비: 자기 pending 없음"));
        var cMaintSingle = GoalCompletionFact.Maintenance(new MaintenanceGoalDoneFact(
            MaintenanceDoneKind.SingleRepairDone,
            null,
            new[] { (4, "IronPick") },
            "장비 정비: 자기 pending 없음"));
        var cMaintExplicit = GoalCompletionFact.Maintenance(new MaintenanceGoalDoneFact(
            MaintenanceDoneKind.ExplicitRequestDone,
            reportNote: "장비 정비: 자기 pending 없음"));
        var cMaintSalvage = GoalCompletionFact.Maintenance(new MaintenanceGoalDoneFact(
            MaintenanceDoneKind.SalvageObservedAfterSkill,
            reportNote: "장비 정비: 자기 pending 없음"));
        var cFarmExplicit = GoalCompletionFact.Farm(FarmGoalDoneFact.ExplicitCount("plant", 4));
        var cFarmAreaHeld = GoalCompletionFact.Farm(FarmGoalDoneFact.Area(
            doneHeld: true,
            mode: "hoe",
            where: "rect:1,2,2,3",
            hoe: true,
            areaCount: 4,
            growingCount: 0,
            nextRipe: -1f,
            outsideCount: 0,
            heldTiles: new[] { new Unity.Mathematics.int2(1, 2) },
            heldDetail: "길 없음 1칸",
            rootLeft: new[] { (new Unity.Mathematics.int2(2, 3), "캐기 못 함(곡괭이 없음)") },
            seedGroundNote: ""));
        var cFarmPlan = GoalCompletionFact.Farm(FarmGoalDoneFact.PlanEnded(
            planTotal: 8,
            planTilled: 8,
            growingCount: 5,
            harvestedCount: 2,
            rootLeft: null,
            rootCrops: null,
            noSeedFact: "",
            planWaitNote: "남은 씨앗 안내"));
        var cFarmGen = GoalCompletionFact.Farm(FarmGoalDoneFact.GeneralEnded(
            growingCount: 3,
            nextRipe: 45f,
            emptyCount: 1,
            harvestedCount: 2,
            heldTotal: 1,
            hoeHeldCount: 1,
            heldByMode: new[] { ("hoe", "길 없음 1칸") },
            rootLeft: null,
            rootCrops: null));
        Check(AIReportObs.RenderGoalCompletion(cFollow) == "따르기를 3분 이상 이어 감. 계속 따를지는 위쪽 LLM이 정함"
            && AIReportObs.RenderGoalCompletion(cInvPlain) == "요청 수량 확보 (5/5). 프로그램이 이 단계를 완료함(싸우는 중이면 싸움이 끝난 뒤 완료하며, 그때까지 더 모을 필요 없음)"
            && AIReportObs.RenderGoalCompletion(cInvMore) == "요청 수량 확보 5개에 닿아 이어 캐는 중"
            && AIReportObs.RenderGoalCompletion(cMaxSec) == AIGatherHand.MaxSecondsText(45, 3, 10)
            && AIReportObs.RenderGoalCompletion(cHandEnd) == "보이는 광맥 소진(확보 4/10, 모자람 6)"
            && AIReportObs.RenderGoalCompletion(cDomain) == "기지 도착 확인"
            && AIReportObs.RenderGoalCompletion(cMaintBatch) == "1개 수리 완료(슬롯 51 CopperSword), 이미 최대 내구도 건너뜀(슬롯 4 IronPick). 장비 정비: 자기 pending 없음"
            && AIReportObs.RenderGoalCompletion(cMaintSingle) == "정확 장비 정비 작업1의 실제 결과 확인, 이미 최대 내구도 건너뜀(슬롯 4 IronPick). 장비 정비: 자기 pending 없음"
            && AIReportObs.RenderGoalCompletion(cMaintExplicit) == "정확 장비 정비 작업1의 실제 결과 확인. 장비 정비: 자기 pending 없음"
            && AIReportObs.RenderGoalCompletion(cMaintSalvage) == "분해 요청 뒤 실제 결과 확인(스킬이 끝난 뒤 관측). 장비 정비: 자기 pending 없음"
            && AIReportObs.RenderGoalCompletion(cFarmExplicit) == "명시 요청량의 확인된 농사 작업 충족(mode plant, 요청 4)"
            && AIReportObs.RenderGoalCompletion(cFarmAreaHeld) == "범위 다 봄 — mode hoe, rect:1,2,2,3 지금 할 칸 0(범위 4칸 모두 보임), 최근 실패해 잠시 빼 둔 칸 1칸((1,2); 길 없음 1칸), 큰 뿌리 못 캔 칸 (2,3) 캐기 못 함(곡괭이 없음)"
            && AIReportObs.RenderGoalCompletion(cFarmPlan) == "밭 일 끝(밭 계획) — 계획 8칸 중 일군 칸 8, 내가 할 칸 없음, 자라는 중 5칸, 이번 접속 거둔 수 2 — 남은 씨앗 안내"
            && AIReportObs.RenderGoalCompletion(cFarmGen) == "밭 일 끝 — 자라는 중 3칸(다음 다 자람 약 45초 뒤), 빈 칸 1(씨앗 없음), 이번 접속 거둔 수 2, 최근 실패해 잠시 빼 둔 칸 1칸(새 밭 후보 1칸 모두 포함; 일구기: 길 없음 1칸)"
            && GoalCompletionFact.ValueEquals(cFarmAreaHeld, GoalCompletionFact.Farm(FarmGoalDoneFact.Area(true, "hoe", "rect:1,2,2,3", true, 4, 0, -1f, 0, new[] { new Unity.Mathematics.int2(1, 2) }, "길 없음 1칸", new[] { (new Unity.Mathematics.int2(2, 3), "캐기 못 함(곡괭이 없음)") }, "")))
            && !GoalCompletionFact.ValueEquals(cFarmAreaHeld, GoalCompletionFact.Farm(FarmGoalDoneFact.Area(false, "hoe", "rect:1,2,2,3", true, 4, 0, -1f, 0, new[] { new Unity.Mathematics.int2(1, 2) }, "길 없음 1칸", new[] { (new Unity.Mathematics.int2(2, 3), "캐기 못 함(곡괭이 없음)") }, ""))),
            "OR7B-C3-4. GoalCompletionFact renders non-domain, DomainDone, MaintenanceDone, and FarmDone identically to baseline");

        // Structured blockage comparison keeps targets and skipped candidates independent of their source lists.
        var srcBlocks = new List<string> { "광석 (1,2)", "광석 (3,4)" };
        var srcSkips = new List<string> { "파기 (5,6): 길 없음; 벽 2칸" };
        var b1 = new GoalBlockedFact(GoalBlockedKind.Inventory, gatherFacts: "광맥 0", prepNote: "준비 없음", blockedTargets: srcBlocks, skippedCandidates: srcSkips);
        var b2 = new GoalBlockedFact(GoalBlockedKind.Inventory, gatherFacts: "광맥 0", prepNote: "준비 없음", blockedTargets: new[] { "광석 (1,2)", "광석 (3,4)" }, skippedCandidates: new[] { "파기 (5,6): 길 없음; 벽 2칸" });
        srcBlocks.Add("변조됨");
        srcSkips.Clear();
        var bDiffTarget = new GoalBlockedFact(GoalBlockedKind.Inventory, gatherFacts: "광맥 0", prepNote: "준비 없음", blockedTargets: new[] { "광석 (9,9)" }, skippedCandidates: new[] { "파기 (5,6): 길 없음; 벽 2칸" });
        var bFeatureNoWay = new GoalBlockedFact(GoalBlockedKind.FeatureNoWay, skippedCandidates: new[] { "후보 A" });
        var bExplore = new GoalBlockedFact(GoalBlockedKind.Explore, exploreFrontier: "끝 0곳", blockedTargets: new[] { "벽 (7,8)" });
        Check(GoalBlockedFact.ValueEquals(b1, b2)
            && !GoalBlockedFact.ValueEquals(b1, bDiffTarget)
            && b1.BlockedTargets.Count == 2 && b1.SkippedCandidates.Count == 1
            && AIReportObs.RenderGoalBlocked(bFeatureNoWay) == "진행 후보 없음. 지난 실패로 뺀 후보: 후보 A"
            && AIReportObs.RenderGoalBlocked(bExplore) == "새 탐색 후보 없음. 끝 0곳 벽 (7,8)",
            "OR7B-C3-5. GoalBlockedFact compares values and snapshots target and failure lists");

        // PlaceNoChoiceFact: IsGoto, WithIsGoto, coordinate/label/item preservation, and AIPlaces null sentinel wiring
        var ncPlace = new PlaceNoChoiceFact(false, PlaceNoChoiceKind.NoSpot, "(12,-4)에 CopperWorkbench 놓을 수 없음");
        var ncGoto = ncPlace.WithIsGoto(true);
        var ncDefault = new PlaceNoChoiceFact(true, PlaceNoChoiceKind.NoCandidate, "");
        string placesSrc = Src("AIPlaces.cs");
        Check(AIReportObs.RenderPlaceNoChoice(ncPlace) == "놓기 선택지 지금 없음 — (12,-4)에 CopperWorkbench 놓을 수 없음"
            && AIReportObs.RenderPlaceNoChoice(ncGoto) == "가기 선택지 지금 없음 — (12,-4)에 CopperWorkbench 놓을 수 없음"
            && AIReportObs.RenderPlaceNoChoice(ncDefault) == "가기 선택지 지금 없음 — 진행할 후보 없음"
            && placesSrc.Contains("PlaceNoChoiceFact why0 = s.LastWhy; s.LastWhy = null;")
            && placesSrc.Contains("if (s.LastWhy == null) s.LastWhy = why0;")
            && placesSrc.Contains("PlaceNoChoiceFact prevWhy = st.LastWhy; st.LastWhy = null;")
            && placesSrc.Contains("st.LastWhy = st.NoWalkWhy; st.LastWhyNoWay = st.NoWalkNoWay; return false;")
            && placesSrc.Contains("else { st.LastWhy = prevWhy; st.LastWhyNoWay = prevNoWay; st.NoWalkAsk = \"\"; st.NoWalkNoWay = false; }"),
            "OR7B-C3-6. PlaceNoChoiceFact renders verbatim and AIPlaces preserves null-sentinel, NoWalkNoWay cache, and restore semantics");

        // AIStallText.cs / AIListBrowse.cs zero re-parsing + dead Review/Guidance removal + AIWFields registration
        string browseSrc = Src("Core/AIListBrowse.cs") + "\n" + Src("Core/AIStallText.cs");
        string goalsSrc = Src("AIGoals.cs");
        string prepSrc = Src("AIBrain.Preparation.cs");
        string cycleSrc = Src("AIBrain.Loop.Cycle.cs");
        string featSrc = Src("AIGoalFeatures.cs");
        string loopSrc = Src("AIBrain.Loop.cs");
        var registered = new HashSet<string>(AIWFields.Table.Select(l => l.Split('\t')[0]), StringComparer.Ordinal);
        Check(!browseSrc.Contains("BlockMark") && !browseSrc.Contains("SkipMark") && !browseSrc.Contains("SkipHead")
            && !goalsSrc.Contains("FinishChosen") && !goalsSrc.Contains("RefreshGuidance") && !goalsSrc.Contains("CompletionReview") && !goalsSrc.Contains("CompletionGuidance")
            && !prepSrc.Contains("RefreshGuidance")
            && !cycleSrc.Contains("AIGoals.FinishChosen")
            && !featSrc.Contains("CompletionGuidance")
            && !loopSrc.Contains("ObserveIncompleteCompletion")
            && registered.Contains("AILife.State.ResultFact")
            && registered.Contains("AIGoals.State.CompletionFact")
            && registered.Contains("AIGoals.State.BlockedFact")
            && registered.Contains("AIBrain.State._blockedTargets")
            && registered.Contains("AIBrain.State._skippedCandidates")
            && !registered.Contains("AIGoals.State.CompletionReview")
            && !registered.Contains("AIGoals.State.CompletionGuidance"),
            "OR7B-C3-7. AIStallText re-parsing removed, Review/Guidance dead paths deleted, and AIWFields updated");
    }

    static void TestUpperBlockedObservations()
    {
        static GoalObsFact Obs(GoalBlockedFact blocked)
            => new GoalObsFact(GoalCompletionFact.Empty, blocked, PlaceNoChoiceFact.Empty);
        var cases = new (string field, GoalBlockedFact fact, GoalBlockedFact changed, string expected)[]
        {
            ("DomainNote", new GoalBlockedFact(GoalBlockedKind.FeatureStall, domainNote: "작업대 없음"),
                new GoalBlockedFact(GoalBlockedKind.FeatureStall, domainNote: "재료 없음"), "작업대 없음"),
            ("GatherFacts", new GoalBlockedFact(GoalBlockedKind.Inventory, gatherFacts: "남은 광맥 1"),
                new GoalBlockedFact(GoalBlockedKind.Inventory, gatherFacts: "남은 광맥 0"), "목표 진척 후보 없음. 남은 광맥 1"),
            ("PrepNote", new GoalBlockedFact(GoalBlockedKind.Inventory, prepNote: "곡괭이 없음"),
                new GoalBlockedFact(GoalBlockedKind.Inventory, prepNote: "곡괭이 파손"), "목표 진척 후보 없음.  곡괭이 없음"),
            ("ExploreFrontier", new GoalBlockedFact(GoalBlockedKind.Explore, exploreFrontier: "끝 0곳"),
                new GoalBlockedFact(GoalBlockedKind.Explore, exploreFrontier: "끝 1곳"), "새 탐색 후보 없음. 끝 0곳"),
        };
        foreach (var (field, fact, changed, expected) in cases)
        {
            var duplicate = new GoalBlockedFact(fact.Kind, fact.DomainNote, fact.GatherFacts, fact.PrepNote, fact.ExploreFrontier);
            string json = AIReportObs.GoalField(Obs(fact), Esc);
            Check(GoalBlockedFact.ValueEquals(fact, duplicate) && !GoalBlockedFact.ValueEquals(fact, changed)
                && json == $"\"goal_observation\":\"{expected}\"," && json != AIReportObs.GoalField(Obs(changed), Esc),
                $"OR7B-C3-8. {field} participates in upper JSON and duplicate suppression");
        }

        // P-124 T5 preservation: all 4 blocked-observation fields stay intact on GoalBlockedFact and participate in ValueEquals & rendering.
        var gbfType = typeof(GoalBlockedFact);
        Check(gbfType.GetField("DomainNote") != null
            && gbfType.GetField("GatherFacts") != null
            && gbfType.GetField("PrepNote") != null
            && gbfType.GetField("ExploreFrontier") != null,
            "OR7B-C3-8b. P-124 preserves DomainNote, GatherFacts, PrepNote, and ExploreFrontier on GoalBlockedFact");

        // Existing type 19 records retain the four-slot rendering, including interior and trailing spaces.
        var invCases = new (string label, string gather, string prep, string[] blocks, string[] skips, string expectedBlocked, string expectedUpper)[]
        {
            ("front-blank", "", "준비A", new[] { "벽 (1,2)" }, null,
                "목표 진척 후보 없음.  준비A 벽 (1,2)",
                "목표 진척 후보 없음.  준비A 벽 (1,2)"),
            ("middle-blank", "관측한 광맥 고갈", "", new[] { "알려진 경로 없음" }, null,
                "목표 진척 후보 없음. 관측한 광맥 고갈  알려진 경로 없음",
                "목표 진척 후보 없음. 관측한 광맥 고갈  알려진 경로 없음"),
            ("end-blank", "관측한 광맥 고갈", "준비A", null, null,
                "목표 진척 후보 없음. 관측한 광맥 고갈 준비A ",
                "목표 진척 후보 없음. 관측한 광맥 고갈 준비A"),
            ("end-blank+skip", "관측한 광맥 고갈", "준비A", null, new[] { "후보C" },
                "목표 진척 후보 없음. 관측한 광맥 고갈 준비A  지난 실패로 뺀 후보: 후보C",
                "목표 진척 후보 없음. 관측한 광맥 고갈 준비A  지난 실패로 뺀 후보: 후보C"),
            ("all-blank", "", "", null, null,
                "목표 진척 후보 없음.   ",
                "목표 진척 후보 없음."),
            ("all-blank+skip", "", "", null, new[] { "후보C" },
                "목표 진척 후보 없음.    지난 실패로 뺀 후보: 후보C",
                "목표 진척 후보 없음.    지난 실패로 뺀 후보: 후보C"),
        };
        foreach (var tc in invCases)
        {
            var obs = new GoalObsFact(GoalCompletionFact.Empty, new GoalBlockedFact(GoalBlockedKind.Inventory, gatherFacts: tc.gather, prepNote: tc.prep, blockedTargets: tc.blocks, skippedCandidates: tc.skips), PlaceNoChoiceFact.Empty);
            string rendered = AIReportObs.RenderGoalBlocked(obs.Blocked);
            string premiseBody = Render(EventRecord.ReplanPremiseLost("CopperOre 10개 모으기", "10,-4", obs));
            Check(rendered == tc.expectedBlocked
                && AIReportObs.GoalField(obs, Esc) == $"\"goal_observation\":\"{tc.expectedUpper}\","
                && premiseBody == $"현재 채집 전제 상실과 맡은 범위의 실행 대안 부재:  / {tc.expectedBlocked} /  / ",
                $"OR7B-C3-9. inventory spacing ({tc.label}) in upper JSON and legacy type 19 rendering",
                $"got='{rendered}'");
        }

        var exploreCases = new (string label, string frontier, string[] blocks, string[] skips, string expectedBlocked)[]
        {
            ("front-blank", "", new[] { "벽 (1,2)" }, null, "새 탐색 후보 없음.  벽 (1,2)"),
            ("end-blank", "끝 0곳", null, null, "새 탐색 후보 없음. 끝 0곳"),
            ("all-blank", "", null, null, "새 탐색 후보 없음."),
            ("all-blank+skip", "", null, new[] { "후보C" }, "새 탐색 후보 없음. 지난 실패로 뺀 후보: 후보C"),
            ("both+skip", "끝 0곳", new[] { "벽 (7,8)" }, new[] { "후보C" }, "새 탐색 후보 없음. 끝 0곳 벽 (7,8) 지난 실패로 뺀 후보: 후보C"),
        };
        foreach (var tc in exploreCases)
        {
            var obs = new GoalObsFact(GoalCompletionFact.Empty, new GoalBlockedFact(GoalBlockedKind.Explore, exploreFrontier: tc.frontier, blockedTargets: tc.blocks, skippedCandidates: tc.skips), PlaceNoChoiceFact.Empty);
            string rendered = AIReportObs.RenderGoalBlocked(obs.Blocked);
            Check(rendered == tc.expectedBlocked
                && AIReportObs.GoalField(obs, Esc) == $"\"goal_observation\":\"{tc.expectedBlocked}\",",
                $"OR7B-C3-10. exploration frontier and skipped candidates ({tc.label}) retain their upper wording",
                $"got='{rendered}'");
        }

        Check(AIReportObs.RenderGoalBlocked(new GoalBlockedFact(GoalBlockedKind.FeatureStall, domainNote: "밭 칸 없음.  ", skippedCandidates: new[] { "칸 (1,2)" })) == "밭 칸 없음. 지난 실패로 뺀 후보: 칸 (1,2)"
            && AIReportObs.RenderGoalBlocked(new GoalBlockedFact(GoalBlockedKind.FeatureStall, domainNote: "밭 칸 없음. 지난 실패로 뺀 후보: 기존", skippedCandidates: new[] { "중복" })) == "밭 칸 없음. 지난 실패로 뺀 후보: 기존"
            && AIReportObs.RenderGoalBlocked(new GoalBlockedFact(GoalBlockedKind.FeatureNoWay, skippedCandidates: new[] { "후보A" })) == "진행 후보 없음. 지난 실패로 뺀 후보: 후보A",
            "OR7B-C3-11. feature blockage appends skipped candidates once");
    }
}
