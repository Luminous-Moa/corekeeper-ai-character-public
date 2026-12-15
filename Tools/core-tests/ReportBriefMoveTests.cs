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
        int rules = line.IndexOf("배고프면 먹기: 채집·제작·이동·농사·정비 규칙이 맡는 단계(gather·craft·explore·goto·follow·unequip·farm·maintain 등; sleep·use 중에는 위험 바닥 비킴 중에도 비전투 자동 식사를 하지 않으며, 지정한 한 회는 use로 한다)에서는 규칙이 배고픔 25 이하에서 가방의 음식을 먹고 30에서 멈춘다. 이 단계에서 규칙은 배고픔 외 효과가 없는 음식(배고픔이 적게 차는 것부터) → 효과가 작은 음식(버프 지속 시간과 체력 회복을 함께 셈: 회복 1을 버프 10초로 — 흔한 날 작물이 좋은 요리보다 먼저) 차례로 고르고, 먹으면 체력이 깎이는 음식과 물약은 먹지 않으며, 가방에 음식이 없으면 먹지 못한다(상자에서 꺼내 오거나 식물을 부숴 얻지 않는다 — 상자 음식은 take 단계로 꺼내야 한다).", StringComparison.Ordinal);
        int idle = line.IndexOf(" 목표 없이 서 있는 평시에는 스스로 먹지 않으며, 무목표 사건이 생겼을 때만 같은 가방 음식 규칙을 검토한다", StringComparison.Ordinal);
        Program.Check(rules > 0 && idle > rules && !line.Contains("행동 판단기") && line.Split(new[] { "먹으면 체력이 깎이는" }, StringSplitOptions.None).Length == 2 && line.Split(new[] { "가방에 음식이 없으면 먹지 못한다" }, StringSplitOptions.None).Length == 2,
            "RB2. the brief retains food priority, harm and potion restrictions, sleep/use exclusion, and no-goal standing behavior");
        Program.Check(line.StartsWith("- state.body.hunger_note: 지금 배고픔(state.body.me.hunger)이 뜻하는 구간(배부름·보통·불이익 구간). 게임 규칙: ", StringComparison.Ordinal) && rule != null && rule.Contains("25 미만이면 최대 체력·공격력이 줄고") && rule.Contains("75 이상이면 배부름"),
            "RB2b. the meaning of 25 and 75 is said once, in the game rule");
        string cand = Body(bas, "public static List<AICandidate> Candidates(World server, Entity player, AIObservation o, string curKey, List<AICandidate> combat)");
        Program.Check(cand.Contains("var food = InBag(server, player);") && cand.Contains("res.Add(new AICandidate { kind = \"eat\"") && !cand.Contains("Hurts"),
            "RB2c. AIFood.Candidates supplies the bag food rows before harm filtering");
        Program.Check(Line(brief, "지금 싸움(").Contains("전투 규칙이 전담한다") && !brief.Contains("전투 규칙이 넘긴 싸움")
            && Line(brief, "지금 싸움(").Contains("전투 규칙이 맡은 싸움 중에는 배고픔으로는 먹지 않고, 잃은 체력에 맞는 회복 음식·물약만 먹는다") && !line.Contains("전투 규칙이 맡은 싸움 중에는"),
            "RB3. the fight sentence states combat script sole ownership and is in the opening fight paragraph (always carried), not again in the hunger_note line");
        string world = Src(Path.Combine("Core", "AIReportWorld.cs"));
        string rep = Body(world, "public static string FoodFields(ReportWorldFacts w, Func<string, string> esc)");
        Program.Check(rep.Contains("\\\"hunger_note\\\":\\\"{E(esc, $\"{HungerMeaning(food.Hunger)}.\")}\\\",") && !rep.Contains("지금 {") && !rep.Contains("{Rule}") && !rep.Contains("배고프면 먹기"),
            "RB4. the report's hunger_note is the hunger meaning only without leading current-hunger duplication");
        Program.Check(cand.Contains("itemId = f.id, itemVariation = f.variation, healOverTime = AIItems.HealOverTime(server, f.id, f.variation)") && bas.Contains("AIBase.FoodTakeCandidates(server, player, o, curKey, $\"현재 배고픔 {h}/100({Meaning(h)})"), "RB5. the food row carries item/variation/healOverTime structure and the food-take note carries current hunger");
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
        Program.Check(role.Contains("위험할 때 물러나기와 가방 음식 먹기도 규칙이 한다") && role.Contains("파밍을 더 할지(step.count)·멈출지(step.stop), 보조 목표(extra)를 고칠지 정한다")
            && trip.Contains("gather 단계는 count에 닿은 뒤에도 이어 캘 수 있다") && trip.Contains("max_count나 원래 부탁의 명시 상한이 걸린 단계는 이어 캐지 않고 count에서 완료한다")
            && trip.Contains("외출은 목적·급한 정도·") && trip.Contains("원래 부탁·지연·가방·위험·재방문 비용을 함께 판단") && trip.Contains("단계가 완료된 뒤의 귀환과 원래 부탁의 완료는 계획과 order로 네가 따로 정한다")
            && field.Contains("도착은 보관·제작·부탁의 완료와 별개다.") && field.Contains("가는 길 가까이의 다른 광석 챙기기도 프로그램 규칙이 한다."),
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
        Program.Check(AIGearWear.StateText(10, 100, GearRole.Pick) == AIGearWear.StateFacts(10, 100) + " — 곧 부서짐" && line.Contains($"닳음({AIGearWear.WornPercent}% 아래)은 곧 부서진다는 뜻이다"),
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

    // The cooking field provides pots, ingredients and the best pair. The brief explains the cooking rule.
    static void Cook(string brief)
    {
        string cook = Src("AICook.cs"), rule = Const(cook, "Rule");
        string rep = Body(Src(Path.Combine("Core", "AIReportWorld.cs")), "public static string CookField(ReportWorldFacts w, Func<string, string> esc)");
        Program.Check(rule != null && rule.StartsWith("요리 솥 입력 칸 둘에", StringComparison.Ordinal) && Line(brief, "- state.world.cook:").EndsWith("만들 수 있는 요리가 0개면 \"없음\". 게임 규칙: " + rule, StringComparison.Ordinal),
            "RB13. the brief's cook line ends with AICook.Rule as it is: " + rule);
        Program.Check(rep.Contains("\\\"cook\\\":{{\\\"pots\\\":\\\"{E(esc, pots)}\\\",\\\"ingredients\\\":\\\"{E(esc, ingredients)}\\\",\\\"best\\\":\\\"{E(esc, best)}\\\"}}") && !rep.Contains("note") && !rep.Contains("Rule"),
            "RB14. the report's cook field has pots, ingredients and best, no note");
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
        string line = Line(brief, "  - goal_status / maintenance / execution");
        Program.Check(line.Contains("정비는 일반 수리·단일 레벨 업그레이드·물건 하나 분해(salvage)만 지원하고 임시 pending은 월드 재입장 뒤 복원되지 않는다") && !line.Contains("지원 범위 문구"),
            "RB19. the brief's maintenance line says what maintenance supports");
    }

    // inventory_actions.chest_ids: a base's desc is the base, its tile and its distance; what a base where does is in the brief
    static void BaseDesc(string brief)
    {
        string line = Line(brief, "- state.body.inventory_actions:");
        Program.Check(AIBasePick.Desc(true, -89, 59, 114) == "본 기지 (-89,59) 114칸" && AIBasePick.Desc(false, 3, -4, 7) == "전초기지 (3,-4) 7칸",
            "RB20. the chest_ids desc of a base is its name, tile and distance");
        Program.Check(line.Contains("기지의 desc는 기지 이름·좌표와 떨어진 칸 수다.") && line.Contains("기지 where면 그 기지의 상자만 쓴다(본 기지 보관은 상자 정리 중이면 용도 상자)")
            && line.Contains("그 기지에 넣을 자리나 꺼낼 물건이 없으면 다른 기지로 넘기지 않고 막힘으로 끝나며 그 까닭이 나온다"),
            "RB21. the brief's inventory_actions line says what the desc is and what a base where does (the base where rules)");
    }

    // cannot_yet: no report field; the work outside goal.do is said in the brief's goal.do line (always carried)
    static void CannotYet(string brief)
    {
        string rep = Src("AIPlanReport.cs"), sections = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief-sections.json"));
        Program.Check(!rep.Contains("cannot_yet") && Line(brief, "- cannot_yet:") == "" && !sections.Contains("cannot_yet") && !sections.Contains("b.f.cannot"),
            "RB22. no cannot_yet field in the report, no field line or section for it in the brief");
        Program.Check(Line(brief, "- goal.do:").EndsWith(" 목록 밖의 일: 건축(건축 계획 등. 물건 하나하나 놓기는 place로 한다)과 일반 몬스터 선공 사냥은 goal.do에 없어 목표로 고를 수 없다. 목표는 goal.do와 state.world.can_do에서 고른다.", StringComparison.Ordinal),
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
        Program.Check(Line(brief, "  - goal_observation / life_observation / maintenance_result / execution_observation:").Contains("이번 구간에 방금 끝난 목표 완료·막힘 관측, 생활 실행 결과(요청·확인된 양·남은 양·실패 이유), 정비 실행 결과, 실행 관측(ago_s, text). 글 속 (x,y)는 타일 좌표다")
            && Line(brief, "  - goal_status / maintenance / execution").Contains("goal_status는 진행 중 place·goto의 후보 없음 상태 관측"),
            "RB26. the brief documents timeline observation kinds and in-progress goal_status/execution state");
    }

    // The brief explains recovery thresholds from StepScriptParams and CombatScriptParams.Default.
    static void HpNote(string brief)
    {
        var sp = new StepScriptParams(); var cp = CombatScriptParams.Default; var ap = ApproachParams.Default;
        string rules = $"누가 언제 먹나: ① gather·craft·smelt·cook·place·store·take·give·drop·equip·unequip·hold(손에 들기)·explore·goto·home·follow·recover_grave·farm·maintain 단계는 채집·제작·이동·농사·정비 규칙이 올 수 있는 공격 적 가운데 {sp.DangerTiles:F0}칸 안에서 나를 노리는 적이나 {ap.PreStrikeTiles:F0}칸 안의 적이 없을 때({ap.PreStrikeTiles:F0}칸 초과 {sp.DangerTiles:F0}칸 이하에서 나를 노리지 않는 적은 먹는 것을 막지 않음) 잃은 체력이 가방 회복 음식 하나의 회복량의 {sp.EatFitShare * 100:F0}% 이상이면 그 음식을 먹고(맞는 것 가운데 덜 낭비되는 것, 회복 음식은 {sp.HealEatGapSeconds:F0}초에 하나, 지속 회복이 도는 동안 오는 회복은 빼고 세며 지속 회복 음식은 지속 회복이 끝날 때까지 먹지 않음 — 즉시 회복 음식은 먹을 수 있음), 체력이 {sp.EatHpStart * 100:F0}% 이하면 낭비와 상관없이 먹음(이때도 지속 회복이 도는 동안 지속 회복 음식은 먹지 않음). 규칙 단계는 음식만 먹고 물약(배고픔이 안 차는 회복 음료 포함)은 쓰지 않으며, 먹으면 체력이 깎이는 음식은 먹지 않음(sleep·use 중에는 위험 바닥 비킴 중에도 비전투 자동 식사를 하지 않으며, 지정한 한 회 use나 전투 식사와 구별한다). ② 싸우는 중에는 전투 규칙이 잃은 체력이 회복량 이상일 때(낭비 없음) 먹음. 물약은 아껴 두었다가 체력이 그 물약의 마실 선(마신 뒤 체력이 최대의 {cp.PotionAfterHpShare * 100:F0}% 이하가 되는 체력: 최대 체력 30% 물약은 체력 {(cp.PotionAfterHpShare - 0.30f) * 100:F0}% 이하, 40% 물약은 {(cp.PotionAfterHpShare - 0.40f) * 100:F0}% 이하) 아래로 내려가면 음식과 상관없이 바로 마시고, 그 위에서는 물약 없이 맞는 음식만 먹음(배고픔이 안 차는 회복 음료도 물약으로 셈) ③ 답 decision hold(손에 들기 goal.do hold와 다름)로 목표 없이 서 있는 평시에는 스스로 먹지 않으며, 맞아서 체력이 줄거나 새 적이 보이는 등 무목표 사건이 생기면 무목표 규칙이 가방 회복 음식 먹기를 검토한다";
        string line = Line(brief, "  - hp_note:");
        Program.Check(line.StartsWith("  - hp_note: 체력이 저절로 차는지", StringComparison.Ordinal)
            && line.Contains(" 저절로 차는 것 말고 체력을 채우는 길은 회복 효과가 있는 음식·물약을 먹는 것(가방의 것, 기지 상자에서 꺼낸 것, 요리; 지정한 음식·물약 한 회는 use)과 보이는 내 침대·빈 침대에서 자는 것(sleep)이다. " + rules + ".")
            && !line.Contains("행동 판단기")
            && line.Contains("8칸 안에서 나를 노리는 적이나 4칸 안의 적이 없을 때(4칸 초과 8칸 이하에서 나를 노리지 않는 적은 먹는 것을 막지 않음)")
            && line.Contains("85% 이상") && line.Contains("8초에 하나") && line.Contains("35% 이하면") && line.Contains("최대의 80% 이하") && line.Contains("30% 물약은 체력 50% 이하, 40% 물약은 40% 이하"),
            "RB27. the brief's hp_note line has how hp fills (including sleep/use) and who eats when, with the numbers of the rules' params (PreStrikeTiles 4, DangerTiles 8, 85 %, 8 s, 35 %, potions 80 % · 50 % · 40 %)");
        Program.Check(Line(brief, "  - me:").Contains("캐기는 맨손 수준이다).") && !Line(brief, "  - me:").Contains("저절로 차는")
            && Line(brief, "- 체력이 낮고").EndsWith(" 체력을 채우는 길과 누가 언제 먹는지는 이 안내문의 state.body.hp_note 칸 설명에 있다.", StringComparison.Ordinal)
            && !Line(brief, "- 체력이 낮고").Contains("길은 회복"),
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
        Program.Check(line.Contains("(no 번호, place 좌표 없이 말로 한 곳, more 되물을 때 덧붙일 것(이어진 곳·작물·문 등), box 좌표 범위). 호스트가 어디냐고 되물으면 place·more로 설명하고, 좌표는 호스트가 물을 때만 box로 말한다.")
            && sections.Contains("{ \"id\": \"b.f.area_ask\", \"kind\": \"field\", \"group\": \"fields\", \"follows\": [\"state.world.base.area_ask\"], \"start\": \"- state.world.base.area_ask(있을 때):\", \"lines\": 1 }"),
            "RB31. the brief's base.area_ask line (a field line that follows base.area_ask) says the four parts and how to answer an ask-back");
    }
}
