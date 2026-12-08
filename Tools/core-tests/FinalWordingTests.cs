// FINAL2: the wording rules adopted from the judged replay (work/2026-11/2026-11-09-선택지-재전송/report.md 7절,
// final-choice-v2.json) — AIChoiceTails texts as the replay sent them, and the places in the brain that use them.
using System;
using System.Collections.Generic;
using System.IO;

public static class FinalWordingTests
{
    public static void Run()
    {
        // D_eatEffects
        Program.Check(AIChoiceTails.EatHead("Mushroom", 9, "20초 동안 체력 회복(값 21)", 31) == "먹기 — Mushroom 하나: 20초 동안 체력 회복(값 21), 배고픔 +9, 가방에 31개."
            && AIChoiceTails.EatHead("BombPepper", 6, "", 2) == "먹기(배고픔) — BombPepper 하나에 배고픔 +6, 가방에 2개.",
            "D_eatEffects: a healing food leads with the healing; a food without healing keeps the hunger header");
        // F_eatHp / F_hpFight
        Program.Check(AIChoiceTails.Health(23, 100) == " 지금 체력 23/100." && AIChoiceTails.Heals("먹기 — Mushroom 하나: 20초 동안 체력 회복(값 21)") && !AIChoiceTails.Heals("먹기(배고픔) — BombPepper") && !AIChoiceTails.Heals(null),
            "F_eatHp: the health sentence; only a healing eat option gets it");
        // F_eatRisk
        Program.Check(AIChoiceTails.NearEnemy("SlimeBlob", 3.24f) == " 가장 가까운 적 SlimeBlob 3.2칸." && AIChoiceTails.NearEnemy("SlimeBlob", 8.04f) == " 가장 가까운 적 SlimeBlob 8.0칸."
            && AIChoiceTails.NearEnemy("SlimeBlob", 8.2f) == "",
            "F_eatRisk: the nearest enemy within 8 tiles as written (F1), nothing beyond");
        // F_threat
        var aware = new List<(string, float)> { ("MushroomEnemy", 5.04f), ("AggressiveSlimeBlob", 2.31f), ("SlimeBlob", 7f) };
        Program.Check(AIChoiceTails.Threat(aware, true) == " 나를 인식한 적: AggressiveSlimeBlob 2.3칸, MushroomEnemy 5.0칸."
            && AIChoiceTails.Threat(new List<(string, float)>(), true) == " 나를 인식한 적 없음(보이는 적은 선제공격 안 함)."
            && AIChoiceTails.Threat(new List<(string, float)>(), false) == "" && AIChoiceTails.Threat(null, false) == "",
            "F_threat: the two nearest that noticed this AI; none but held enemies; nothing when no enemy");
        Program.Check(AIChoiceTails.ThreatKind("eat") && AIChoiceTails.ThreatKind("retreat") && AIChoiceTails.ThreatKind("away") && !AIChoiceTails.ThreatKind("step") && !AIChoiceTails.ThreatKind("attack"),
            "F_threat: on eat, retreat and keep-away");
        Program.Check(AIChoiceTails.FightKind("attack", "attack:5") && AIChoiceTails.FightKind("hit", "hit:5") && AIChoiceTails.FightKind("approach", "approach:5") && AIChoiceTails.FightKind("combo", "combo:hit-x")
            && AIChoiceTails.FightKind("continue", "attack:5") && AIChoiceTails.FightKind("continue", "hitagain:5") && !AIChoiceTails.FightKind("continue", "step:away:1")
            && !AIChoiceTails.FightKind("attacknow", "attacknow:5") && !AIChoiceTails.FightKind("eat", "eat:Mushroom") && !AIChoiceTails.FightKind("continue", null),
            "F_hpFight: attack-type options and the continue of one");
        // D_stopPlain
        Program.Check(AIChoiceTails.Stop(true) == "지금 동작 중단 — 지금 하는 몸 동작만 멈춤(멈춘 뒤 서서 다시 판단). 원래 부탁과 목표는 유지."
            && AIChoiceTails.Stop(false) == "지금 동작 중단 — 지금 하는 일 없음: 고르면 변화 없이 다시 판단.",
            "D_stopPlain: what stopping changes, and nothing when nothing runs");
        // F_listPeek
        var inside = new List<(string, int)> { ("CopperOre", 3), ("WallDirtBlock", 12) };
        Program.Check(AIChoiceTails.ListPeek(inside, "CopperOre") == " 목록 안(마지막 현장 관측): CopperOre 3곳, WallDirtBlock 12곳 (목표 CopperOre 있음)."
            && AIChoiceTails.ListPeek(inside, "TinOre") == " 목록 안(마지막 현장 관측): CopperOre 3곳, WallDirtBlock 12곳 (목표 TinOre 없음)."
            && AIChoiceTails.ListPeek(inside, "") == " 목록 안(마지막 현장 관측): CopperOre 3곳, WallDirtBlock 12곳."
            && AIChoiceTails.ListPeek(new List<(string, int)>(), "CopperOre") == "",
            "F_listPeek: kinds and counts, the goal item there or not; nothing when the list holds nothing outside the choices");
        Program.Check(AIChoiceTails.ListPeekTarget("expedition_nav", "채집·이동 목록 펼치기 — 대상 종류와 장소를 찾아보기.") && AIChoiceTails.ListPeekTarget("expedition_nav", "채집 대상 찾아보기")
            && !AIChoiceTails.ListPeekTarget("expedition_nav", "통로·알고 있는 목적지 찾아보기") && !AIChoiceTails.ListPeekTarget("life_nav", "채집 대상 찾아보기"),
            "F_listPeek: the list's open and its gather branch only");
        Program.Check(AIChoiceTails.GoalItem("CopperOre(구리 광석) 8개 모으기") == "CopperOre" && AIChoiceTails.GoalItem("호스트 따라가기") == "" && AIChoiceTails.GoalItem(null) == "",
            "GoalItem: the item a goal text starts with");
        // the list's contents outside the choices, counted like the compact report (every place, also the ones past 8)
        var opp = new List<string>(); var cat = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < 10; i++) { opp.Add($"CopperOre@{i},1"); cat.Add($"CopperOre@{i},1"); }
        opp.Add("WallDirtBlock@5,5"); cat.Add("WallDirtBlock@5,5"); opp.Add("Wood@9,9");   // Wood: not in the list (elsewhere)
        var inCh = new HashSet<string>(StringComparer.Ordinal) { "CopperOre@0,1" };
        var ins = ExpeditionFieldText.Inside(inCh, opp, cat);
        string compact = ExpeditionFieldText.Compact(inCh, opp, cat);
        Program.Check(ins.Count == 2 && ins[0] == ("CopperOre", 9) && ins[1] == ("WallDirtBlock", 1) && compact.Contains("선택지 밖(채집·이동 목록 안): CopperOre @1,1") && compact.Contains("외 1곳"),
            "Inside: the compact report's in-list part as kinds and counts (9 = 8 listed + '외 1곳'), the sent one and the elsewhere one apart");
        // R_stallCont
        Program.Check(!AIChoiceTails.DropStalledContinue(0.9f) && AIChoiceTails.DropStalledContinue(1.0f) && AIChoiceTails.DropStalledContinue(3f),
            "R_stallCont: from 1 s standing still the short step's continue is not offered");
        // T_cut
        string input = string.Join("\n", new[] {
            "관측 시점: 게임 시간 12.00초, 경로·후보는 이 관측 위치 기준(준비 경과 0.20초). 실행 시 실제 대상·경로를 다시 확인한다.",
            "너는 Core Keeper(2D 탑뷰 채굴·생존 게임) 속 캐릭터 'Gemini'의 다음 행동 하나를 고른다.",
            "목표: CopperOre(구리 광석) 4개 모으기 — 지금 0/4.",
            "생활 목록 닫힘.",
            "가방 선택 메뉴: 닫힘. 인벤토리 진입에서 실제 보유 물품의 분류부터 선택. ",
            "최근 결과: (그 앞 5건: 걷기 실패 3, 통로 탐색 완료 2) / 결과 6 / 결과 7.",
            "화면에 보이는 다른 플레이어: 없음. 다른 플레이어는 같은 편이라 공격 대상이 아니다.",
            "탐색 기억(이 월드): 광석 12곳. 기억은 마지막으로 본 때의 정보다.",
            "기지: (0,0), 여기서 30칸(기지 좌표는 귀환 기준점). 아는 상자 2개(모두 공용, 기지 밖 것 포함, 각 상자의 거리는 여기서)(상자 A; 상자 B).",
            "지금 다시 판단하는 이유: 기술 끝." });
        string cut = AIChoiceTails.Cut(input);
        Program.Check(!cut.Contains("관측 시점") && !cut.Contains("생활 목록 닫힘") && !cut.Contains("가방 선택 메뉴: 닫힘") && !cut.Contains("다른 플레이어: 없음") && !cut.Contains("탐색 기억(이 월드)")
            && cut.Contains("\n최근 결과: 결과 6 / 결과 7.") && cut.Contains("\n기지: (0,0), 여기서 30칸(기지 좌표는 귀환 기준점).\n") && !cut.Contains("아는 상자")
            && cut.StartsWith("너는 Core Keeper") && cut.EndsWith("지금 다시 판단하는 이유: 기술 끝.") && cut.Contains("\n목표: CopperOre(구리 광석) 4개 모으기 — 지금 0/4.\n"),
            "T_cut: the six kinds of lines / parts the replay left out are out; the rest unchanged");
        string kept = AIChoiceTails.Cut("목표: CopperBar 기지 상자에 보관.\n생활 목록 열림: 보관/꺼내기 > 상자에 넣기, 1쪽(목록을 둘러보는 것만으로는 몸 행동과 목표가 바뀌지 않음).\n화면에 보이는 다른 플레이어: Host(host) 서쪽 3.0칸.\n기지: (0,0), 여기서 3칸(기지 좌표는 귀환 기준점). 아는 상자 1개(모두 공용, 기지 밖 것 포함, 각 상자의 거리는 여기서)(상자 A). 가방에서 넣을 것: CopperBar 4.");
        Program.Check(kept.Contains("아는 상자 1개") && kept.Contains("가방에서 넣을 것") && kept.Contains("생활 목록 열림: 보관/꺼내기 > 상자에 넣기") && kept.Contains("Host(host)"),
            "T_cut: a storing goal keeps the chests; an open life list line and other players in view stay");
        // the brain uses them (source checks)
        string root = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string food = Repo.Read(Path.Combine(root, "AIBase.cs")), cands = Repo.Read(Path.Combine(root, "AIBrain.Candidates.cs")), loop = Repo.Read(Path.Combine(root, "AIBrain.Loop.cs"));
        Program.Check(food.Contains("AIChoiceTails.EatHead(f.id.ToString(), f.hunger, f.heal, f.count)") && food.Contains("dup.factTail = tail;") && !food.Contains("$\"먹기(배고픔) — {f.id}"),
            "AIBase.cs: the hunger eat option uses EatHead; its running effect is the factTail");
        Program.Check(cands.Contains("factTail = AIItems.RunningTail(server, player, hi.id, hi.variation, runningFx)") && cands.Contains("desc = AIChoiceTails.Stop(true)") && cands.Contains("desc = AIChoiceTails.Stop(running)")
            && cands.Contains("if (w.B(AIWorldKeys.Common.SkillStep) && AIChoiceTails.DropStalledContinue(w.F(AIWorldKeys.Common.SkillStill))) return;") && cands.Contains("if (!cannot && forMe) Aware.Add((e.id.ToString(), e.dist));")
            && !cands.Contains("현재 행동 중단 —"),
            "Candidates.cs: the combat eat's running effect is the factTail, the stop texts, the stalled step continue, the noticing enemies");
        Program.Check(loop.Contains("ChoiceTails(o, candidates, b.Aware, b.HeldAny);") && loop.Contains("string input = AIChoiceTails.Cut($\"관측 시점:")
            && loop.IndexOf("AIExpedition.ChoicesSent(candidates);", StringComparison.Ordinal) < loop.IndexOf("ChoiceTails(o, candidates, b.Aware, b.HeldAny);", StringComparison.Ordinal)
            && loop.Contains("if (!string.IsNullOrEmpty(c.factTail)) { c.desc += c.factTail; c.factTail = \"\"; }"),
            "Loop.cs: the tails after ChoicesSent (factTail last, used once) and the cut input");
        Review();
    }

    // 검수 반영 (2026-11-09-선택지-규칙검수.md): 고칠 것 1~3 and the small ones taken
    static void Review()
    {
        // 고칠 것-1: the resume target keeps the original choice time and formats live way values
        var r1Target = new ResumeTarget { Kind = "dig", Key = "dig:38,0", Label = "이동", HasTile = true, X = 38, Y = 0 };
        Program.Check(ExpeditionResumeText.Desc(r1Target, AIWayRules.FromKnown(38, new WayWalls(0), 0f, 0, 0f, 40f), 40f).StartsWith("원작업 재개 — 이동 @(38,0) (40초 전 보류, 지금 기준 아는 길 38칸", StringComparison.Ordinal),
            "R1: the resume text keeps original age and live way value");
        string root = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string exp = File.ReadAllText(Path.Combine(root, "AIExpedition.cs"));
        Program.Check(exp.Contains("float chosenAt = s.Suspended != null && ReferenceEquals(c, s.Suspended) ? s.SuspendedAt : Time.realtimeSinceStartup;")
            && exp.Contains("s.Suspended = s.Current; s.SuspendedAt = s.CurrentAt; }") && exp.Contains("s.Current = c; s.CurrentAt = chosenAt;")
            && exp.Contains("ExpeditionResumeText.Desc(target, way, now - s.SuspendedAt)") && !exp.Contains("s.Suspended.desc"),
            "R1: the choice time is recorded at the start, carried into the suspension and kept on a resume");
        // 고칠 것-2: the 'health went down after eating it' record
        Program.Check(AIFoodEffectText.HarmKept(40, 32, false, false) && !AIFoodEffectText.HarmKept(40, 32, true, false) && AIFoodEffectText.HarmKept(28, 20, true, true)
            && !AIFoodEffectText.HarmKept(30, 30, false, false) && !AIFoodEffectText.HarmKept(30, 35, false, true),
            "R2: kept only when health went down with no enemy near, or the food's own data lowers health");
        Program.Check(AIFoodEffectText.HarmText("BombPepper", 28, 20, 30f) == " 지난번(30초 전) BombPepper를 먹은 1초 뒤 체력 28→20(줄었음)."
            && AIFoodEffectText.HarmText("BombPepper", 28, 20, 121f) == "" && AIFoodEffectText.HarmText("BombPepper", 28, 28, 5f) == "",
            "R2: said for HarmMaxAgeSeconds (120 s) only, with its age");
        string combat = File.ReadAllText(Path.Combine(root, "AICombat.cs"));
        Program.Check(combat.Contains("AIVitals.NoteAteHealth(_id, _hpBefore, hp, near, FoodHurts(server, _id, _variation), now);") && combat.Contains("_enemyNear = EnemyNear(server, player);")
            && combat.Contains("if (AIFoodEffectText.HarmKept(before, after, enemyNear, foodHurts)) _ateHp[id] = (before, after, now); else _ateHp.Remove(id);"),
            "R2: the eat skill checks for an enemy near at the start and at the record, and the food data");
        // 고칠 것-3: '수량은 다음 단계에서 고름' only before a quantity step
        string label = "CopperPickaxe(개수 1) 1개, 상자 Chest 칸 3";
        Program.Check(AIInventoryText.DestinationLabel(label, false) == label && AIInventoryText.DestinationLabel("CopperOre(개수 7) 1개, 상자 Chest 칸 3", true) == "CopperOre(개수 7), 수량은 다음 단계에서 고름, 상자 Chest 칸 3",
            "R3: a single item / swap (straight to confirm) keeps '1개'; a stack before the quantity step says the amount comes next");
        // 작은 것 12: the host on this AI's tile has no direction
        string same = AIFollowFar.ExitHostNote(30, -8, 27, -8, 27, -8, "동", true);
        Program.Check(same == " 호스트는 내 위치 바로 곁, 이 출구에서는 3칸(3칸 멀어짐)." && !same.Contains("0칸"), $"S12: '{same}'");
        // 작은 것 9: a craft goal's product is not looked for in the gather/move list
        Program.Check(AIChoiceTails.ListGoalItem("CopperOre(구리 광석) 8개 모으기", true) == "CopperOre" && AIChoiceTails.ListGoalItem("CopperBar(CopperBar) 3개 만들기", false) == "",
            "S9: only a gather goal names its item in the list peek");
        string loop = Repo.Read(Path.Combine(root, "AIBrain.Loop.cs")), bas = Repo.Read(Path.Combine(root, "AIBase.cs")), xp = Repo.Read(Path.Combine(root, "AIExperience.cs"));
        Program.Check(loop.Contains("AIChoiceTails.ListGoalItem(Goal.Text, Goal.kind == GoalKind.Gather)") && loop.Contains("{RunningStateSafe(server, player)}") && !loop.Contains("{AIItems.RunningStateLine(server, player)}")
            && loop.Contains("try { return AIItems.RunningStateLine(server, player); }"),
            "S9/S7: the list peek's goal item; the running effect part of the input is guarded");
        Program.Check(xp.Contains("GetBuffer<SummarizedConditionEffectsBuffer>(player, true)"), "S5: the max health reads the condition buffer read-only");
        Program.Check(bas.Contains("ToUnixTimeSeconds(); m.reread = true;") && bas.Contains("ToUnixTimeSeconds(); m.reread = false;") && bas.Contains("({ContentsWhen(c)} {has}개)")
            && bas.Contains("\"열지 않고 다시 읽었을 때(근처 레시피 버튼 사용 뒤)\""),
            "S10: a chest read again after a recipe button is not said as opened");
    }
}
