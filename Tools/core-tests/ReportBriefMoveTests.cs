// The rule words are in the brief (Tools/ai-bridge/brief.md), the report fields carry the facts of now. Each check reads the
// brief line of the field and the code that makes the field: the Core
// functions are called, the Unity files are read as text (they are not compiled here).
using System;
using System.IO;
using System.Text.RegularExpressions;

public static class ReportBriefMoveTests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static string BriefText() => File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")).Replace("\r\n", "\n");
    // the brief line that starts with head ("" when there is none)
    static string Line(string brief, string head)
    {
        foreach (var l in brief.Split('\n')) if (l.StartsWith(head, StringComparison.Ordinal)) return l;
        return "";
    }
    // a const string's text in a source file (null when it is not there in one plain literal)
    static string Const(string src, string name)
    {
        var m = Regex.Match(src, "const string " + Regex.Escape(name) + " = \"((?:[^\"\\\\])*)\";");
        return m.Success ? m.Groups[1].Value : null;
    }
    // a member from its head to its closing brace at four spaces ("" when the head is not there)
    static string Body(string src, string head)
    {
        int at = src.IndexOf(head, StringComparison.Ordinal);
        if (at < 0) return "";
        int end = src.IndexOf("\n    }\n", at, StringComparison.Ordinal);
        return end < 0 ? src.Substring(at) : src.Substring(at, end - at);
    }

    public static void Run()
    {
        string brief = BriefText();
        Hunger(brief);
        Expedition(brief);
        BagSlots(brief);
        Cook(brief);
        Maintenance(brief);
        BaseDesc(brief);
        CannotYet(brief);
        GoalObservation(brief);
        HpNote(brief);
        AreaAskHow(brief);
    }

    // The report gives the hunger range. The brief owns the rules and the combat paragraph.
    static void Hunger(string brief)
    {
        string bas = Src("AIBase.cs"), rule = Const(bas, "Rule");
        string line = Line(brief, "- state.body.hunger_note:");
        Program.Check(rule != null && rule.StartsWith("배고픔은 0~100", StringComparison.Ordinal) && line.Contains("게임 규칙: " + rule + ". "),
            "RB1. the brief's hunger_note line carries AIFood.Rule as it is: " + rule);
        // The hunger guidance describes the script rules (including follow/unequip, excluding sleep/use) before no-goal standing behavior.
        int rules = line.IndexOf("일반 규칙 단계(sleep·use 제외)에서는 배고픔≤25 시 가방 음식을 먹어 30까지 채움(무버프 배고픔 적게 차는 순→약한 버프·회복 순(회복 1=버프 10초), 체력 감소 음식·물약 제외, 상자 자동 꺼내기 없음 — 상자 음식은 take).", StringComparison.Ordinal);
        int idle = line.IndexOf(" 무목표 평시 미섭취(무목표 사건 시에만 검토)", StringComparison.Ordinal);
        Program.Check(rules > 0 && idle > rules && !line.Contains("행동 판단기") && line.Split(new[] { "체력 감소 음식·물약 제외" }, StringSplitOptions.None).Length == 2 && line.Split(new[] { "상자 자동 꺼내기 없음" }, StringSplitOptions.None).Length == 2,
            "RB2. the brief retains food priority, harm and potion restrictions, sleep/use exclusion, and no-goal standing behavior");
        Program.Check(line.StartsWith("- state.body.hunger_note: 지금 배고픔(state.body.me.hunger)이 뜻하는 구간(배부름·보통·불이익 구간). 게임 규칙: ", StringComparison.Ordinal) && rule != null && rule.Contains("25 미만이면 최대 체력·공격력이 줄고") && rule.Contains("75 이상이면 배부름"),
            "RB2b. the meaning of 25 and 75 is said once, in the game rule");
        string cand = Body(bas, "public static List<AICandidate> Candidates(World server, Entity player, AIObservation o, string curKey, List<AICandidate> combat)");
        Program.Check(cand.Contains("var food = InBag(server, player);") && cand.Contains("res.Add(new AICandidate { kind = \"eat\"") && !cand.Contains("Hurts"),
            "RB2c. AIFood.Candidates supplies the bag food rows before harm filtering");
        string fightLine = Line(brief, "전투(");
        Program.Check(fightLine.Contains("전투 규칙이 맡는다")
            && fightLine.Contains("방어·버프 물약(use)")
            && fightLine.Contains("전략 철수(home·안전지대 goto")
            && !brief.Contains("전투 규칙이 넘긴 싸움")
            && fightLine.Contains("전투 중에는 배고픔으로 먹지 않고 잃은 체력에 맞는 회복 음식·물약만 먹는다") && !line.Contains("전투 중에는"),
            "RB3. the fight sentence states combat script vs upper decision boundary and is in the opening fight paragraph (always carried), not again in the hunger_note line");
        string world = Src(Path.Combine("Core", "AIReportWorld.cs"));
        string rep = Body(world, "public static string FoodFields(ReportWorldFacts w, Func<string, string> esc)");
        Program.Check(rep.Contains("\\\"hunger_note\\\":\\\"{E(esc, $\"{HungerMeaning(food.Hunger)}.\")}\\\",") && !rep.Contains("지금 {") && !rep.Contains("{Rule}") && !rep.Contains("배고프면 먹기"),
            "RB4. the report's hunger_note is the hunger meaning only without leading current-hunger duplication");
        Program.Check(cand.Contains("itemId = f.id, itemVariation = f.variation, healOverTime = AIItems.HealOverTime(server, f.id, f.variation)") && !cand.Contains("FoodTakeCandidates") && !bas.Contains("FoodTakeCandidates("), "RB5. the food row carries item/variation/healOverTime structure and AIFood.Candidates does not call FoodTakeCandidates");
    }

    // The upper report contains expedition facts. The brief gives the planning rules.
    static void Expedition(string brief)
    {
        var observed = new ExpeditionObsFact("10,-4", 1000, null, null);
        Program.Check(AIReportObs.ExpeditionField(observed, false, s => s)
                == "\"expedition_observation\":{\"at\":\"10,-4\",\"near\":[]},"
            && Src("Core/AIReportFourZone.cs").Contains("AIReportObs.RenderExpeditionObject(input.Obs?.Expedition, input.Slim, esc, omitWhenEmpty: true)"),
            "RB7. the upper report carries the observed place and nearby opportunities without planning guidance");
        string role = Line(brief, "너의 일은 "), trip = Line(brief, "외출은 "), field = Line(brief, "- state.work.expedition(있을 때):");
        Program.Check(role.Contains("위험할 때 물러나기와 가방 음식 먹기도 규칙이 한다") && role.Contains("keep/set/step.count/step.stop/extra를 정한다")
            && trip.Contains("gather는 count 도달 뒤에도 대상이 보이고 멈출 까닭") && trip.Contains("max_count·명시 상한 시 미실행)이 없으면 이어 캔 뒤 완료")
            && trip.Contains("보조 목표(extra)는 gather 단계에서 가는 길 옆 광석과 수량 충족 뒤 이어 캐기에서만 챙긴다")
            && trip.Contains("외출은 목적·급함·") && trip.Contains("원래 부탁·지연·가방·위험·재방문 비용을 보고 정한다") && trip.Contains("귀환·보관·부탁 완료는 계획과 order로 따로 정한다")
            && field.Contains("도착≠보관/제작/부탁 완료"),
            "RB8. the brief says what the closing sentences say: going on after count and its stop, the rules' retreat · eating · ores on the way, the return · side work · more · stop as yours, what to weigh, arrival apart from storing · crafting · the order");
    }

    // The report gives slot state and numbers. The brief explains broken and worn equipment.
    static void BagSlots(string brief)
    {
        string line = Line(brief, "- state.body.inventory_actions:"), head = AIGearWear.StateFacts(0, 100) + " — ";
        bool all = true; string missing = "";
        foreach (var r in new[] { GearRole.Pick, GearRole.Melee, GearRole.MiningWeapon, GearRole.None })
        {
            string full = AIGearWear.StateText(0, 100, r), meaning = full.StartsWith(head, StringComparison.Ordinal) ? full.Substring(head.Length) : full;
            string said = (r == GearRole.None ? "그 밖의 것은 " : AIGearWear.RoleName(r) + "는 ") + meaning;
            if (!line.Contains(said)) { all = false; missing += " [" + said + "]"; }
        }
        Program.Check(all && line.Contains("state의 부서짐(내구도 0)은 그 물건의 효과가 없다는 뜻이다"), "RB9. the brief's inventory_actions line says what 부서짐 means for every role, in StateText's words:" + missing);
        Program.Check(AIGearWear.StateText(10, 100, GearRole.Pick) == AIGearWear.StateFacts(10, 100) + " — 곧 부서짐" && line.Contains($"닳음(<{AIGearWear.WornPercent}%)은 곧 파손"),
            "RB10. 닳음: below WornPercent, soon broken — StateText's words and the brief's number");
        bool same = true;
        foreach (var (a, m) in new[] { (0, 120), (12, 120), (70, 120), (120, 120), (150, 120), (1, 0) })
            foreach (var r in new[] { GearRole.Pick, GearRole.Melee, GearRole.MiningWeapon, GearRole.Armor, GearRole.None })
            {
                string facts = AIGearWear.StateFacts(a, m), full = AIGearWear.StateText(a, m, r);
                var lv = AIGearWear.Level(a, m);
                same &= facts == null ? full == null : lv == WearLevel.Broken || lv == WearLevel.Worn ? full.StartsWith(facts + " — ", StringComparison.Ordinal) && !facts.Contains(" — ") : full == facts;
            }
        Program.Check(same && AIGearWear.StateFacts(0, 120) == "부서짐(내구도 0/최대 120)" && AIGearWear.StateFacts(12, 120) == "닳음(내구도 12/120, 10%)" && AIGearWear.StateText(0, 120, GearRole.Pick) == "부서짐(내구도 0/최대 120) — 들고 쳐도 도구 효과 없음(캐기는 맨손 수준)",
            "RB11. StateFacts is StateText without the meaning (StateText's words unchanged)");
        string inv = Src("AIInventory.cs"), st = Src("AIGearState.cs");
        string report = Body(inv, "public static string ReportJson(World world, Entity player)");
        string baseFacts = Src("AIBase.Facts.cs");
        string stockCore = Src("Core/AIReportStock.cs");
        Program.Check(report.Contains("inv.BagSlots.Add(AIGearState.BagSlot(i, a, Quantity(a)));") && !report.Contains("SlotState(") && baseFacts.Contains("inv.BagSlots.Add(AIGearState.BagSlot(i, a, AIInventory.Quantity(a), usable: AIInventory.UseKind(AIInventory.Info(a))));") && !baseFacts.Contains("SlotState(") && inv.Contains("string st = AIGearState.SlotState(x); return $\"{x.objectID}(변형 {x.variation}, ")
            && stockCore.Contains("if (s.MaxDurability > 0) return AIGearWear.StateFacts(s.Amount, s.MaxDurability);") && stockCore.Contains("if (s.MaxDurability > 0) return AIGearWear.StateText(s.Amount, s.MaxDurability, s.Role);")
            && st.Contains("return max > 0 ? AIGearWear.StateText(x.amount, max, RoleOf(x)) : Fill(x);"),
            "RB12. bag_slots carries the state values and renders StateFacts (AIReportStock.SlotState); worn slots and AIInventory.Text keep the full slot state");
    }

    // The cooking field provides pots and ingredients. The brief explains the cooking rule.
    static void Cook(string brief)
    {
        string cook = Src("AICook.cs"), rule = Const(cook, "Rule");
        string rep = Body(Src(Path.Combine("Core", "AIReportWorld.cs")), "public static string CookField(ReportWorldFacts w, Func<string, string> esc)");
        Program.Check(rule != null && rule.StartsWith("요리 솥 입력 칸 둘에", StringComparison.Ordinal) && Line(brief, "- state.world.cook:").EndsWith("0종이면 \"없음\"). 게임 규칙: " + rule, StringComparison.Ordinal),
            "RB13. the brief's cook line ends with AICook.Rule as it is: " + rule);
        Program.Check(rep.Contains("\\\"cook\\\":{{\\\"pots\\\":\\\"{E(esc, pots)}\\\",\\\"ingredients\\\":\\\"{E(esc, ingredients)}\\\"}}") && !rep.Contains("best") && !rep.Contains("note") && !rep.Contains("Rule"),
            "RB14. the report's cook field has pots and ingredients, no best or note");
        Program.Check(cook.Contains("가장 나은 짝 {(best == null ? \"없음\" : best.Text + \" — \" + best.why)}. 규칙: {Rule}.\";"), "RB15. the cooking summary includes AICook.Rule");
    }

    // The upper maintenance observation contains facts only. Support limits belong to the brief.
    static void Maintenance(string brief)
    {
        string idle = AIMaintenanceRules.ReportText(null, null, null, ""), last = AIMaintenanceRules.ReportText(null, null, "분해 run5 …", "수리 끝.");
        Program.Check(idle == "장비 정비: 자기 pending 없음" && last == "장비 정비: 자기 pending 없음. 분해 run5 … 수리 끝" && !idle.Contains("지원") && !last.Contains("지원"),
            "RB16. the report's maintenance line is the facts only: " + idle + " | " + last);
        string rep = Src("AIPlanReport.cs") + Src("AIReportGather.cs");
        string fz = Src("Core/AIReportFourZone.cs");
        Program.Check(rep.Contains("F.MaintUse = AIMaintenance.ReportGather(server, player);")
            && fz.Contains("AIReportGear.MaintenanceResultText(input.Gear)")
            && fz.Contains("AIReportGear.MaintenanceOngoingText(input.Gear)")
            && !rep.Contains("ReportTail"),
            "RB18. the 4-zone report renders the captured maintenance facts");
        string line = Line(brief, "  - goal_status / maintenance / execution"), maintLine = Line(brief, "  - maintain:");
        Program.Check(line.Contains("재입장하면 pending은 미복원, 업그레이드 칸에 남은 장비만 실리며 어디서든 recover로 꺼냄") && maintLine.Contains("mode는 repair(수리)/reinforce(강화: 내구도를 최대의 2배로 올림, 최대를 넘는 동안 무기 피해·장비 효과 +15%)/upgrade(업그레이드: 레벨 +1)/recover(내 업그레이드 칸에 든 장비를 가방으로 꺼냄)/salvage(분해:") && !line.Contains("지원 범위 문구"),
            "RB19. the brief's maintenance line says what maintenance supports");
    }

    // inventory_actions.chest_ids: a base's desc is the base, its tile and its distance; what a base where does is in the brief
    static void BaseDesc(string brief)
    {
        string line = Line(brief, "- state.body.inventory_actions:");
        Program.Check(AIBasePick.Desc(true, -89, 59, 114) == "본 기지 (-89,59) 114칸" && AIBasePick.Desc(false, 3, -4, 7) == "전초기지 (3,-4) 7칸",
            "RB20. the chest_ids desc of a base is its name, tile and distance");
        Program.Check(line.Contains("chest_ids([{\"id\",\"desc\"}])의 id(chest:x,y·area·base:main·base:tile:x,y; 기지 desc는 기지 이름·좌표·거리)나 recall로 찾은 chest:x,y를 store/take where에 사용")
            && line.Contains("기지 where는 그 기지 상자만 쓰고 부족 시 막힘")
            && line.Contains("base는 본 기지이며 자리 없으면 상자 배치·제작 가능"),
            "RB21. the brief's inventory_actions line says what chest_ids desc is and what a base where does (the base where rules)");
    }

    // cannot_yet: no report field; the work outside goal.do is said in the brief's goal.do line (always carried)
    static void CannotYet(string brief)
    {
        string rep = Src("AIPlanReport.cs"), sections = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief-sections.json"));
        Program.Check(!rep.Contains("cannot_yet") && Line(brief, "- cannot_yet:") == "" && !sections.Contains("cannot_yet") && !sections.Contains("b.f.cannot"),
            "RB22. no cannot_yet field in the report, no field line or section for it in the brief");
        Program.Check(Line(brief, "- goal.do:").EndsWith(" 목록 밖(건축 계획·일반 몹 선공 사냥)은 선택 불가. 목표는 goal.do·state.world.can_do에서 고른다.", StringComparison.Ordinal),
            "RB23. the brief's goal.do line says what is outside the list (building, normal monster pre-strike hunt) and where goals come from");
    }

    // Empty observation slots add no separators to upper JSON.
    static void GoalObservation(string brief)
    {
        var observed = new GoalObsFact(GoalCompletionFact.Domain("요청 수량 확보 (8/8)"), GoalBlockedFact.Empty,
            new PlaceNoChoiceFact(false, PlaceNoChoiceKind.NoSpot, "설치 위치 없음"));
        Program.Check(AIReportObs.GoalField(GoalObsFact.Empty, s => s) == ""
            && AIReportObs.GoalField(observed, s => s)
                == "\"goal_observation\":\"요청 수량 확보 (8/8) / 놓기 선택지 지금 없음 — 설치 위치 없음\",",
            "RB24. empty goal slots disappear and populated slots keep their order");
        string rep = Src("AIPlanReport.cs"), fz = Src("Core/AIReportFourZone.cs");
        Program.Check(fz.Contains("AIReportObs.RenderGoalCompletion(goalObs.Completion)")
            && fz.Contains("AIReportObs.RenderGoalBlocked(goalObs.Blocked)")
            && fz.Contains("AIReportObs.GoalStatusText(input.Obs?.Goal)")
            && !rep.Contains("{Esc(AIGoals.Observation)}"),
            "RB25. the 4-zone report carries goal_observation and goal_status via AIReportObs");
        Program.Check(Line(brief, "  - goal_observation / life_observation / maintenance_result / execution_observation:").Contains("이번 구간 목표 완료·막힘, 생활·정비·실행 관측(ago_s, text; (x,y)는 타일 좌표)")
            && Line(brief, "  - goal_status / maintenance / execution").Contains("goal_status는 place·goto 후보 없음 관측"),
            "RB26. the brief documents timeline observation kinds and in-progress goal_status/execution state");
    }

    // The brief explains recovery thresholds from StepScriptParams and CombatScriptParams.Default.
    static void HpNote(string brief)
    {
        var sp = new StepScriptParams(); var cp = CombatScriptParams.Default; var ap = ApproachParams.Default;
        string rules = $"자동 식사 규칙: ① 일반 규칙 단계(sleep·use·전투 제외)에서 {sp.DangerTiles:F0}칸 내 나를 노리는 적·{ap.PreStrikeTiles:F0}칸 내 적이 없을 때, 잃은 체력(예정 회복량 차감)≥음식 회복량 {sp.EatFitShare * 100:F0}% 또는 체력≤{sp.EatHpStart * 100:F0}%(둘 다 {sp.HealEatGapSeconds:F0}초 쿨, 지속 회복 중 지속 음식 제외)이면 가방 음식만 자동 섭취(물약·회복 음료·체력 감소 음식 제외; sleep·use 중 비전투 자동 식사 안 함) ② 전투 규칙은 잃은 체력≥회복량이면 음식 섭취, 체력이 물약 기준선(마신 뒤 ≤{cp.PotionAfterHpShare * 100:F0}%: 30% 물약은 ≤{(cp.PotionAfterHpShare - 0.30f) * 100:F0}%, 40%는 ≤{(cp.PotionAfterHpShare - 0.40f) * 100:F0}%) 이하이면 물약·회복 음료 즉시 사용 ③ decision hold(목표 없음) 평시에는 자동 식사 안 함(피격·새 적 등 무목표 사건 시에만 검토)";
        string line = Line(brief, "  - hp_note:");
        Program.Check(line.StartsWith("  - hp_note: 자연 회복 여부", StringComparison.Ordinal)
            && line.Contains(" 체력 회복 경로: 음식·물약 섭취(가방·상자 take·요리·지정 1회 use)와 침대 sleep. " + rules + ".")
            && !line.Contains("행동 판단기")
            && line.Contains("8칸 내 나를 노리는 적·4칸 내 적이 없을 때")
            && line.Contains("85%") && line.Contains("8초 쿨") && line.Contains("체력≤35%") && line.Contains("마신 뒤 ≤80%") && line.Contains("30% 물약은 ≤50%, 40%는 ≤40%"),
            "RB27. the brief's hp_note line has how hp fills (including sleep/use) and who eats when, with the numbers of the rules' params (PreStrikeTiles 4, DangerTiles 8, 85 %, 8 s, 35 %, potions 80 % · 50 % · 40 %)");
        Program.Check(Line(brief, "  - me:").Contains("쓸 수 있는 캐는 도구 없음=맨손 수준).") && !Line(brief, "  - me:").Contains("자연 회복")
            && Line(brief, "- 체력이 낮고").EndsWith(" 체력 회복·식사 규칙은 state.body.hp_note 참고.", StringComparison.Ordinal)
            && !Line(brief, "- 체력이 낮고").Contains("체력 회복 경로:"),
            "RB28. the hp_note field has its own line, not in the me line; the low-hp rule points to that brief line, the way hp is filled said once");
        string note = AIReportVitals.HpNote(new ReportVitalsFacts
        {
            Hp = new HpFact { Hp = 47, MaxHp = 124, HasHpSample = true, StillSeconds = 125f },
        });
        string vit = Body(Src("Core/AIReportVitals.cs"), "public static string HpNote(ReportVitalsFacts f)");
        Program.Check(!note.StartsWith("지금 ", StringComparison.Ordinal) && note.StartsWith("체력은 ", StringComparison.Ordinal) && note.Contains("지금 체력은 2분째 47에서 그대로.")
            && !vit.Contains("누가 언제 먹나") && !vit.Contains("차는 길") && !vit.Contains("StepScriptParams")
            && vit.Contains("(장비·근처 아군의 효과 등, 음식·물약의 지속 회복은 빼고)"),
            "RB29. the report's hp_note omits leading current hp duplication and keeps regeneration, bag healing food and stillness facts");
    }

    // base.area_ask: the open questions (no · place · more · box) in the report; how to use them in an ask-back in the brief's
    // base.area_ask line (a field line, not fixed: carried at the front of the turn only when the report has area_ask)
    static void AreaAskHow(string brief)
    {
        var rec = new AreaRecord { Source = "llm", Member = "claude", Unix = 1000 };
        rec.ZonesChosen.Add("A"); rec.SetInside(new[] { (0, 0), (1, 0) });
        rec.Asks.Add(new AreaAsk { No = "①", Place = "코어에서 북쪽", More = "큰 밭 옆", Short = "북쪽", State = AIBaseAreaAsk.StOpen, X0 = 6, Y0 = 21, X1 = 12, Y1 = 25, N = 30 });
        string f = AIBaseAreaReport.Fields(rec, 1600, null, t => t);
        Program.Check(f.EndsWith(",\"area_ask\":[{\"no\":\"①\",\"place\":\"코어에서 북쪽\",\"more\":\"큰 밭 옆\",\"box\":\"x6~12 y21~25\"}]", StringComparison.Ordinal) && !f.Contains("area_ask_how") && !f.Contains("되물으면"),
            "RB30. the report's base.area_ask is the open questions only, no area_ask_how: " + f);
        string line = Line(brief, "- state.world.base.area_ask(있을 때):");
        string sections = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief-sections.json"));
        Program.Check(line.Contains("(no, place 말 설명, more 보충, box 좌표). 되물으면 place·more로 답하고 좌표는 요청 시에만 box 사용.")
            && sections.Contains("{ \"id\": \"b.f.area_ask\", \"kind\": \"field\", \"group\": \"fields\", \"follows\": [\"state.world.base.area_ask\"], \"start\": \"- state.world.base.area_ask(있을 때):\", \"lines\": 1 }"),
            "RB31. the brief's base.area_ask line (a field line that follows base.area_ask) says the four parts and how to answer an ask-back");
    }
}
