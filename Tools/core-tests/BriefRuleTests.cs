// BriefRuleTests — verifies that brief.md behavior rules match the production Core rules and game wiring.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class BriefRuleTests
{
    static void Check(bool cond, string msg) => Program.Check(cond, msg);
    static string Read(params string[] parts)
    {
        var all = new string[parts.Length + 1];
        all[0] = Repo.Root;
        Array.Copy(parts, 0, all, 1, parts.Length);
        return File.ReadAllText(Path.Combine(all)).Replace("\r\n", "\n");
    }

    public static void Run()
    {
        string brief = Read("Tools", "ai-bridge", "brief.md");
        string maint = Read("Assets", "AIPlayerSpike", "Scripts", "AIMaintenance.cs");

        // BR-1: every request spends the bag and the chests round its facility; repair and reinforce fetch what still lacks from farther shared chests, upgrade does not
        string maintLine = "";
        foreach (var line in brief.Split('\n'))
            if (line.StartsWith("  - maintain:", StringComparison.Ordinal)) { maintLine = line; break; }
        Check(maintLine.Contains("비용 재료는 가방과 그 시설 10칸 안 상자에서 바로 쓴다. 수리(repair)는 폐품 조각(ScrapPart), 강화(reinforce)는 그 장비의 제작 재료 한 가지(제작법이 없으면 안 듦)와 닳은 만큼의 폐품 조각이 들고, 둘은 모자라면 더 먼 공용 상자에서 먼저 꺼내 온다. 업그레이드(upgrade)는 먼 상자에서 꺼내 오지 않는다."),
            "BR-1 brief.md maintain line states where the cost is spent from, the far-chest fetch of repair and reinforce, and none for upgrade");

        var chests = new List<AIRepairFacts.ScrapChest>
        {
            new AIRepairFacts.ScrapChest { Key = "chest:-10,5", X = -10, Y = 5, Seen = 8, May = 8 },
            new AIRepairFacts.ScrapChest { Key = "chest:-20,5", X = -20, Y = 5, Seen = 5, May = 0 },
        };
        var plan = AIRepairFacts.PlanScrap(chests, 4, -9, 5, -5, 5);
        Check(plan.TakeKey == "chest:-10,5" && plan.Take == 4 && plan.Still == 0
              && AIRepairFacts.KeepFor(true, "repair", true, 4) == 4
              && AIRepairFacts.KeepFor(true, "reinforce", true, 4) == 4
              && AIRepairFacts.KeepFor(true, "upgrade", true, 4) == 0,
            "BR-1 Core AIRepairFacts.PlanScrap fetches from usable shared chest and KeepFor applies to repair and reinforce (upgrade 0)");
        Check(maint.Contains("if (why != null && AIMaintenanceRules.InPlace(chosen.Mode))")
              && maint.Contains("var fetch = MaterialFetch(world, player, observation, currentKey, request, chosen, tile, out string words, out scrapBlock);"),
            "BR-1 AIMaintenance.cs fetches materials for the in-place modes only");

        // BR-2: salvage requires item+slot for single, or slots / from:"unused" for batch
        Check(maintLine.Contains("분해는 영구적이므로 단건은 item과 slot을 둘 다 준다")
              && maintLine.Contains("가방 복수 분해는 slots([slot1, slot2, ...]")
              && maintLine.Contains("from:\"unused\""),
            "BR-2 brief.md maintain line states salvage single item+slot, bag slots, and from:\"unused\" batch forms");
        Check(AIMaintenanceRules.SalvageForm("", 4) != null
              && AIMaintenanceRules.SalvageForm("CopperMiningPick", -1) != null
              && AIMaintenanceRules.SalvageForm("CopperMiningPick", 4) == null,
            "BR-2 Core AIMaintenanceRules.SalvageForm requires both item and slot >= 0");

        string Line(string head)
        {
            foreach (var l in brief.Split('\n'))
                if (l.StartsWith(head, StringComparison.Ordinal)) return l;
            return "";
        }

        // BR-3: team.base chest sorting rules (including [안 씀], how full the base's chests are, host change say) & held member board
        string teamLine = Line("- state.world.team:");
        Check(teamLine.Contains("chest 앞 [ ]는 용도")
              && teamLine.Contains("상자 줄 괄호는 읽은 때·남은 칸, 뒤 합은 기지 상자 합")
              && teamLine.Contains("진행 중엔 1줄 접기, 평소엔 용도별 요약·접힌 [안 씀]·[블록]·[설치물]·[장비] 상세는 recall find/about/near 조회")
              && teamLine.Contains("[안 씀]=안 쓰는 장비 모음, 누구나 꺼내 씀")
              && teamLine.Contains("본 기지에서 상자·구역을 지목하지 않은 store는 코드가 용도 상자를 고르고, 용도 상자가 가득 차면 [안 씀]을 뺀 다른 상자의 빈칸에 넣는다.")
              && teamLine.Contains("chest:x,y를 지목하면 그 상자에, area:x,y,크기·base:area:x,y,크기를 지목하면 그 구역 안 상자에만 넣는다(자리가 없으면 막힘). 품목 없이 상자·구역만 지목한 store는 잠그지 않은 재료·블록류만 넣고, 남은 계획 사용분은 따로 남기지 않는다.")
              && teamLine.Contains("섞인 상자는 take·store로 용도에 맞게 옮겨 두면 나중에 찾기 쉽다.")
              && teamLine.Contains("정리·정비는 흩어진 물건을 용도 상자로 모으는 일이다. team.base 머리의 '본 기지 상자' 줄은 기지 상자 전체가 찬 정도이고, 상자 하나는 18칸이다.")
              && !teamLine.Contains("빈 상자 N") && !teamLine.Contains("상자 더 놓기")
              && teamLine.Contains("호스트 요청 변경 있음") && teamLine.Contains("say로 까닭을 말한다")
              && teamLine.Contains("붙잡힘(n/m단계)"),
            "BR-3 brief.md team line carries 1-line chest folding/recall, chest sorting rules ([안 씀], how full the chests are, host say), and held member board format");
        string chestSort = Read("Assets", "AIPlayerSpike", "Scripts", "Core", "AIChestSort.cs");
        string chestReport = Read("Assets", "AIPlayerSpike", "Scripts", "Core", "AIChestReport.cs");
        string storeRoute = Read("Assets", "AIPlayerSpike", "Scripts", "Core", "AIStoreRoute.cs");
        Check(!chestSort.Contains("RuleBase") && !chestSort.Contains("RuleUnused") && !chestSort.Contains("RuleHost") && !chestSort.Contains("RuleLine(")
              && !chestReport.Contains("상자 규칙:") && !storeRoute.Contains("team.base 규칙 줄의 빈 상자 수를 봄"),
            "BR-3 report code emits no chest sorting rule prose (Head outputs how full the chests are and the host change signal only)");

        // BR-4: bag_storable / tidy_ask / lock / gear rules in brief.md; no rule prose or OpenGraves in report code
        string bagLine = Line("- state.world.bag_storable:");
        Check(bagLine.Contains("store는 잠근 품목·남은 계획 사용분·이 계획 꺼냄분·장비를 뺀 나머지를 보관한다. state.body.lock은 지금 잠근 품목.")
              && bagLine.Contains("가방에 든 남의 몫과 진행 중인 작업(시설 옮기기·기지 넓히기·벽 되메우기·장비 수리)에 쓸 만큼도 남는다.")
              && bagLine.Contains("tidy_ask.gear") && !bagLine.Contains("tidy_put") && !brief.Contains("stash")
              && bagLine.Contains("\"gear\":{\"u1\":\"keep\"|\"share\"|\"unused\"}")
              && bagLine.Contains("keep=그대로 둠(가방 조각은 내가 가짐)")
              && bagLine.Contains("상자 조각: keep=그대로 둠(누구나 꺼내 씀), unused=[안 씀]으로 옮김(share는 keep과 같음)")
              && bagLine.Contains("분해 및 수리 작업대에서 폐품 조각으로 수리하면 효과·세트 효과가 돌아옴")
              && !bagLine.Contains("이 칸이 bag_storable 설명보다 앞섬"),
            "BR-4 brief.md bag_storable line carries what a store leaves in the bag, the lock field and the gear rules without conflicting override note");
        string bagTidy = Read("Assets", "AIPlayerSpike", "Scripts", "Core", "AIBagTidy.cs");
        string bagTidyGame = Read("Assets", "AIPlayerSpike", "Scripts", "AIPlanner.BagTidy.cs");
        string reportGear = Read("Assets", "AIPlayerSpike", "Scripts", "Core", "AIReportGear.cs");
        Check(!bagTidy.Contains("HowBag") && !bagTidy.Contains("HowGear") && !bagTidy.Contains("StashHint") && !bagTidy.Contains("OpenGraves")
              && !bagTidy.Contains("MoveHint")
              && !bagTidyGame.Contains("stash_hint") && !bagTidyGame.Contains("OpenGraves")
              && !reportGear.Contains("\\\"how\\\":"),
            "BR-4 bag tidy report code drops stash_hint/tidy_ask.how/OpenGraves/MoveHint");

        // BR-5: farm game rule moved from farm.note to brief.md; AIFarm.Rule and PromptLine kept intact
        string farmLine = Line("- state.world.farm:");
        string chestsLine = Line("- state.world.chests:");
        string farmSrc = Read("Assets", "AIPlayerSpike", "Scripts", "AIFarm.cs");
        var mRule = System.Text.RegularExpressions.Regex.Match(farmSrc, @"public const string Rule = ""([^""]+)"";");
        Check(mRule.Success
              && farmLine.Contains("게임 규칙: " + mRule.Groups[1].Value)
              && farmLine.Contains("tile_fails(있을 때)")
              && farmLine.Contains("seeds_in_chests 아는 상자(모두 공용)에 마지막으로 열거나 읽었을 때 든 씨앗(기지 상자+시야 안·방금 본 기지 밖)")
              && chestsLine.Contains("시야 안·방금 열어 본·지목한 기지 밖 공용 상자") && chestsLine.Contains("멀어진 옛 상자는 recall 조회")
              && !farmLine.Contains(", note 규칙")
              && farmSrc.Contains("return $\"밭: {SnapText(Take(server, player, o.pos))}. 기지 {AIBase.BaseText}. 규칙: {Rule}.\";")
              && !farmSrc.Contains("\\\"note\\\":\\\"{esc(Rule)}\\\""),
            "BR-5 brief.md farm and chests lines carry AIFarm.Rule and active chest scope; farm.note removed while AIFarm.Rule and PromptLine stay intact");

        // BR-6: plan.short documented in brief.md
        string planLine = Line("  - plan(있을 때):");
        Check(planLine.Contains("short는 현재 기준 계획 재료 부족 예상"),
            "BR-6 brief.md plan line documents plan.short");

        // BR-7: lost_on_down ground pickup rule moved from pick_up_with to brief.md (lost_on_down and recover_grave lines)
        string downLossSrc = Read("Assets", "AIPlayerSpike", "Scripts", "Core", "AIDownLoss.cs");
        string lostLine = Line("- state.body.lost_on_down(있을 때):");
        string graveLine = Line("  - recover_grave(");
        Check(!downLossSrc.Contains("pick_up_with") && !downLossSrc.Contains("PickUpWithText")
              && !brief.Contains("pick_up_with")
              && lostLine.Contains("missing_on_ground_near가 있으면 무덤이 없어도 recover_grave(where 그 칸)로 바닥에 남은 물건을 주울 수 있음(가방 자리 필요, 코드는 스스로 다시 가지 않음)")
              && graveLine.Contains("(lost_on_down의 missing_on_ground_near; 무덤이 없어도 그 칸에 가서 서서 자동 줍기로 주움, 가방 자리 필요, 코드는 스스로 다시 가지 않음)"),
            "BR-7 pick_up_with removed from Core/AIDownLoss.cs and brief.md; ground pickup rule carried on lost_on_down and recover_grave lines");

        // BR-8: smelt_alert and smelt_overlap judgement rules live in brief.md rather than report code
        string smeltRulesSrc = Read("Assets", "AIPlayerSpike", "Scripts", "Core", "AISmeltRules.cs");
        string smeltOvSrc = Read("Assets", "AIPlayerSpike", "Scripts", "Core", "AISmeltOverlap.cs");
        string smeltAlertLine = Line("- timeline(smelt_alert):");
        string smeltOvLine = Line("- timeline(smelt_overlap):");
        Check(!smeltRulesSrc.Contains("꺼내러 갈지(smelt take), 하던 일을 마친 뒤 갈지 정함")
              && !smeltOvSrc.Contains("public const string Judge")
              && !smeltOvSrc.Contains("sb.Append(Judge)")
              && smeltAlertLine.Contains("판단: 지금 꺼내러 갈지(set·plan에 smelt take), 하던 단계를 마친 뒤 갈지(keep; 계획에 이미 take가 있으면 그대로) 정한다")
              && smeltOvLine.Contains("판단: (가) 기다리는 동안 할 단계를 넣기와 꺼내기 사이에 넣은 계획(set), (나) 순서 바꾸기·다른 시설·새 시설·꺼내기 빼기처럼 고친 계획(set), (다) 그대로(keep) 가운데 고른다. set에는 이미 끝낸 단계를 다시 적지 않고 지금 단계부터 적는다(이 계획이 이미 넣은 수는 게임 쪽이 그 put에서 뺀다). 그대로 두면, 꺼내기 때 결과물을 쓰는 뒤 단계가 없을 경우 코드가 서서 기다리지 않고 꺼내기를 미룬다(미룬 것은 다음 보고 state.world.smelt_deferred에 알림)."),
            "BR-8 smelt_ready tail and SmeltOverlap.Judge removed from report code; judgement rules carried in brief.md smelt_alert and smelt_overlap lines");

        // BR-9: hunger_note omits leading current-hunger text and brief.md hunger_note prefix reflects range meaning
        string hungerLine = Line("- state.body.hunger_note:");
        string foodSample = "{" + AIReportWorld.FoodFields(new ReportWorldFacts { Food = new FoodFacts { Hunger = 68 } }, s => s) + "}";
        Check(!foodSample.Contains("\"hunger_note\":\"지금 ")
              && hungerLine.StartsWith("- state.body.hunger_note: 지금 배고픔(state.body.me.hunger)이 뜻하는 구간(배부름·보통·불이익 구간).", StringComparison.Ordinal),
            "BR-9 hunger_note carries range meaning without leading current-hunger duplication and matches brief.md prefix");

        // BR-10: find_alert SeenFact keeps first-seen event marker without keep-for-host rule tail; rule lives in brief.md
        string findLine = Line("- timeline(find_alert):");
        string seenSample = AIRareFinds.SeenFact("AmberBoulder", 5606, new Unity.Mathematics.int2(-45, 23), new Unity.Mathematics.int2(1, 1), false, Unity.Mathematics.int2.zero);
        Check(seenSample.EndsWith(" — 처음 봄", StringComparison.Ordinal)
              && !seenSample.Contains("호스트가 직접 캐도록")
              && !seenSample.Contains("스스로 부수지 않음")
              && findLine.Contains("호스트가 직접 캐도록 남겨 두는 희귀 채집물(스스로 부수지 않는 종류)을 처음 본 자리"),
            "BR-10 find_alert SeenFact omits keep-for-host rule tail while preserving first-seen status and brief.md carries the rule");

        // Farm ground-fix shovel rule lives in brief.md rather than ReportLine, plan_note removed, and empty / empty_all / plan documented accurately
        string gfReport = AIFarmGroundFix.ReportLine(4, new[] { "Stone" }, null, null);
        string gfMissing = AIFarmGroundFix.ReportLine(11, new[] { "Sea" }, null, null, AIFarmGroundFix.ShovelFact(default, null, ""));
        Check(gfReport == "바닥 고르기 남은 4칸(Stone)"
              && gfMissing == "바닥 고르기 남은 11칸(Sea · 가방·기지 상자·동료 모두 삽 없음)"
              && !gfReport.Contains("삽이 있는 멤버만 함")
              && AIFarmGroundFix.MemberWhy(true, true, false, null) == "삽 없음"
              && AIFarmGroundFix.MemberWhy(true, true, true, null) == ""
              && farmSrc.Contains("if (snap.plan != null && !ExplicitItem(request))")
              && farmSrc.Contains("else tiles.AddRange(snap.emptyAll ?? snap.empty);")
              && farmLine.Contains("empty 빈 칸(empty_all이 함께 오면 밭 계획 칸 가운데 보이는 빈 칸, 없으면 보이는 빈 밭 칸)")
              && farmLine.Contains("empty_all(밭 계획을 따르는 자리에 있을 때)")
              && farmLine.Contains("plant에 item을 지정하면 이 칸들에도 심음")
              && !farmLine.Contains("plan_note")
              && farmLine.Contains("plan(있을 때)")
              && farmLine.Contains("바닥 고르기는 삽이 있는 멤버만 함")
              && !farmLine.Contains("내 계획"),
            "BR-11 ground-fix shovel rule moved from ReportLine to brief.md and matches MemberWhy; empty, empty_all, explicit-item planting, no plan_note, and plan documented accurately");

        // Rules/field explanations stay synchronized with report fields
        string stepEndLine = Line("  - step_end:");
        string downLine = Line("- timeline(down) · recent.downs:");
        string hostOrderLine = Line("  - host_orders(있을 때):");
        string maintObsLine = Line("  - goal_status / maintenance / execution");
        string firstRepairLine = Line("- state.body.first_repair_station(있을 때) / repair_station_note(있을 때):");
        string meLine = Line("  - me:");
        string hostLine = Line("- state.world.host:");
        string decisionLine = Line("- decision:");
        string modeLine = Line("  - mode/second");
        string gearAlertLine = Line("- timeline(gear_alert):");
        Check(downLine.Contains("이번 구간 쓰러짐에는 그때 하던 목표 goal과 파생 effects가 함께 실릴 수 있음")
              && stepEndLine.Contains("건너뜀·빈손 넘김·제자리로 되돌림·다른 상자로 다시")
              && stepEndLine.Contains("사유 전문은 여기 한 번 실리고 state.work.plan.stopped.why는 '붙잡힘' 표지만 둔다")
              && hostOrderLine.Contains("answer_report 마지막으로 상태를 바꾼 답의 보고 번호")
              && hostOrderLine.Contains("note 이번 timeline에 그 상태 전이 전문이 없을 때만 한 번 싣는 사유")
              && !maintObsLine.Contains("run 번호") && maintObsLine.Contains("요청 대기 여부")
              && firstRepairLine.Contains("first_repair_station이 실리면 다른 일보다 먼저")
              && !firstRepairLine.Contains("호스트 지시가 없으면")
              && meLine.Contains("me.bag_defer·me.stored_special은 미룬 보관·보관한 귀중품 요약") && !brief.Contains("bag_sort") && !meLine.Contains("me.bag_tidy")
              && hostLine.Contains("in_world, 월드에 있으면 distance(칸)")
              && decisionLine.Contains("'버림(…) —'인 계획은 keep으로 다시 시작되지 않는다.")
              && modeLine.Contains("결과는 timeline step_end의 outcome·handling·what·where·basis에 실림")
              && gearAlertLine.Contains("감지 뒤 보고 전까지 그 칸 장비가 멀쩡해졌으면")
              && gearAlertLine.Contains("'수리됨'") && gearAlertLine.Contains("'교체됨'")
              && gearAlertLine.Contains("'지금은 이 칸 내구도가 … 상태로 바뀜'"),
            "BR-12 brief.md reflects updated 4-zone report fields, handling words, gear_alert cleared forms, and first_repair rule");

        // BR-13: my_decision.report field in brief.md matches Core/AIReportFourZone.cs and Core/AIReportGoal.cs
        string myDecisionLine = Line("  - my_decision:");
        string reportGoalSrc = Read("Assets", "AIPlayerSpike", "Scripts", "Core", "AIReportGoal.cs");
        string fourZoneSrc = Read("Assets", "AIPlayerSpike", "Scripts", "Core", "AIReportFourZone.cs");
        Check(myDecisionLine.Contains("report 보고 번호")
              && fourZoneSrc.Contains("sb.Append(\"{\\\"kind\\\":\\\"my_decision\\\",\\\"report\\\":\").Append(ld.Report)")
              && reportGoalSrc.Contains("sb.Append($\"{{\\\"report\\\":{N(ld.Report)},\\\"head\\\":{S(ld.Head)},\\\"why\\\":{S(ld.Why)}}}\");"),
            "BR-13 brief.md my_decision line documents report number and 4-zone/goal_facts emit report");

        // BR-14: script ownership, sleep/use goals, batch repair (slots/all 60%), strict upgrade item+slot, and base facility sync
        string briefSelect = Read("Tools", "ai-bridge", "brief-select.md");
        string roleLine = Line("너의 일은");
        string goalDoLine = Line("- goal.do:");
        Check(roleLine.Contains("채집·제작·이동·농사·정비·전투 규칙")
              && roleLine.Contains("따라가기는 이동 규칙, 해제·잠자기·물품 사용은 제작 규칙이 맡는다.")
              && roleLine.Contains("들고 다니는 칸이 모두 차면 프로그램이 안전할 때 한 번 가방을 정렬한다.")
              && !brief.Contains("행동 판단기")
              && goalDoLine.Contains("sleep(인자 없음)")
              && goalDoLine.Contains("use(item 필수, count 양의 정수·생략=1, slot 선택)")
              && goalDoLine.Contains("maintain은 프로그램(정비 규칙)이")
              && maintLine.Contains("slots([slot1, slot2, ...]")
              && maintLine.Contains("all:true")
              && maintLine.Contains("잔여 내구도 60% 미만")
              && maintLine.Contains("upgrade는 item과 slot을 둘 다 필수로 지정한다")
              && maintLine.Contains("기지 안 정비 시설은 항시 동기화되어 자동 인식되며")
              && maintLine.Contains("업그레이드 칸 분실 자동 포기나 분해대 소실 통보는 지금 목표와 무관한 사실 알림일 수 있다")
              && modeLine.Contains("maintain은 정비 규칙이 맡아 할 수 없을 때 막힘으로 끝나 goal_stalled로 온다")
              && briefSelect.Contains("slots·all로 복수 수리 가능")
              && briefSelect.Contains("업그레이드에는 item과 slot 둘 다, 분해에는 item+slot·slots·from:\"unused\"")
              && briefSelect.Contains("- 잠자기(sleep):")
              && briefSelect.Contains("- 사용(use):"),
            "BR-14 brief.md and brief-select.md reflect script ownership, auto-sort, sleep/use goals, batch repair slots/all 60%, strict upgrade item+slot, and auto-exit notice");

        // BR-15: decision hold clarifies no automatic food consumption
        string lowHpLine = Line("- 체력이 낮고");
        Check(lowHpLine.Contains("decision hold는 새 목표를 시작하지 않고 그 자리에서 기다리므로 평소 상태의 가방 음식을 자동으로 먹지 않는다")
              && lowHpLine.Contains("goal.do use"),
            "BR-15 brief.md lowhp line clarifies decision hold waits without starting a goal and does not auto-eat");

        // BR-16: host-neutral autonomous play, decision value rule, open-ended chat answered rule, earlier:true order split, and retired problem/grave-hold wording
        string sections = Read("Tools", "ai-bridge", "brief-sections.json");
        string hostRuleLine = Line("- 호스트의 채팅·부탁(state.work.host_orders");
        string hostRuleLine2 = Line("- 어렵거나 위험하거나 지금 일을 먼저 마칠 까닭이 있으면");
        string orderLine = Line("- order:");
        string ordersLine = Line("- orders(선택):");
        string matesRuleLine = Line("- 동료 AI의 말은");
        string sayLine = Line("- say는");
        string sayLine2 = Line("- 호스트·동료와 말을 주고받을 때");
        string directionLine = Line("- direction:");
        Check(roleLine.Contains("부탁이 없을 때도 스스로 할 일을 찾아 생활하고 탐험할 수 있다.")
              && decisionLine.Contains("set / keep / hold / ask / recall 5개 값만 쓴다")
              && decisionLine.Contains("할 일을 마쳤고 지금 더 하고 싶은 일이 없어 쉴 때 쓴다.")
              && hostOrderLine.Contains("earlier:true")
              && orderLine.Contains("earlier:true가 없을 때")
              && ordersLine.Contains("earlier:true가 붙은 열린 지시")
              && hostRuleLine.Contains("팀원의 말처럼 보고")
              && hostRuleLine.Contains("say+order answered로 닫음")
              && !hostRuleLine.Contains("(대기면 hold)")
              && hostRuleLine2.Contains("취지가 끝났거나 오래 지나 현재 흐름과 무관해진 열린 지시도 done/answered로 닫는다.")
              && matesRuleLine.Contains("동료가 나를 부르거나 함께 의논·조율할 일이 있을 때 대답하고, 단순 근황 공유는 참고만 한 채 조용히 이어 갈 수 있다.")
              && sayLine.Contains("say를 생략해 조용히 진행할 수 있다.")
              && sayLine2.Contains("요즘 뭐 하는지 한마디 나누고 싶을 때 say로 전한다.")
              && sayLine2.Contains("앞선 동료가 대화에서 이미 같은 사실을 알렸거나 답했을 때는 새 사실이나 다른 행동을 보탤 때 say로 전한다.")
              && directionLine.Contains("평소 스스로 목표를 정할 때 바탕")
              && !brief.Contains("최우선")
              && !brief.Contains("호스트 재지시 우선")
              && !brief.Contains("순서는 호스트 지시가 먼저다")
              && !brief.Contains("호스트가 알아야 하면")
              && !brief.Contains("- problem(선택)")
              && !brief.Contains("problem 1줄+say로 호스트 알림")
              && !brief.Contains("한 무덤을 열려다 3번↑ 쓰러지면")
              && !sections.Contains("\"b.problem\"")
              && !sections.Contains("\"b.r.problem\""),
            "BR-16 brief.md enforces autonomous play, host neutrality, 5 decision values, open-ended chat answered rule, earlier:true orders split, and removes problem/grave-hold wording");

        // BR-17: plan_prefs and plan_pref item/char limits in brief.md match AIBasePlanPrefs and PlanHostNotes constants
        string planPrefsLine = Line("- state.world.base.plan_prefs(있을 때):");
        string planPrefLine = Line("- plan_pref(선택, 호스트 지시일 때만):");
        Check(planPrefsLine.Contains($"최대 {AIBasePlanPrefs.MaxItems}건·각 {AIBasePlanPrefs.MaxTextLen}자")
              && planPrefLine.Contains($"각 {AIBasePlanPrefs.MaxTextLen}자·최대 {AIBasePlanPrefs.MaxItems}건")
              && PlanHostNotes.MaxCount == AIBasePlanPrefs.MaxItems
              && PlanHostNotes.MaxChars >= AIBasePlanPrefs.MaxItems * AIBasePlanPrefs.MaxTextLen,
            "BR-17 brief.md plan_prefs and plan_pref limits match AIBasePlanPrefs.MaxItems/MaxTextLen and PlanHostNotes lossless capacity");

        // BR-18: brief.md farm plan documents root-spreading keep_seeds 1-time confirmation and host-request/base-outpost opt-in
        Check(farmLine.Contains("큰 뿌리 번식 씨앗")
              && farmLine.Contains("본 기지 계획에 없는 큰 뿌리 번식 씨앗 직접 심기는")
              && !farmLine.Contains("호스트 명시 요청을 제외한")
              && farmLine.Contains("실행 전 1회 상세 이유와 함께 재확인")
              && farmLine.Contains("호스트 요청이나 기지·전초기지 농사 범위 안의 별도 구역 심기 등으로 다시 답하면 허용"),
            "BR-18 brief.md farm plan documents root-spreading seed 1-time confirmation and host-request/base-outpost opt-in allowance");

        // BR-19: explicit main-base tidy store rules, the lock, gear move timing, and code labels match brief.md / brief-select.md
        string storeLine = Line("  - store/take:");
        string shareRuleLine = Line("- 공용 기지 규칙:");
        string invRuleLine = Line("- 가방·장비 목표는");
        int Put(ShareKind k, int keep = 0) => AIShareRules.SurplusOf(new TidyItem { Item = "X", Kind = k, Bag = 5, Lock = keep });
        Check(new[] { ShareKind.Food, ShareKind.Healing, ShareKind.Block }.All(k => Put(k) == 5 && Put(k, 2) == 3 && Put(k, AIBagLock.All) == 0) && Put(ShareKind.Tool) == 0
              && AIPlanProtocol.LockValueOf(true, out int all) && all == AIBagLock.All && AIPlanProtocol.LockValueOf(false, out int off) && off == 0 && AIPlanProtocol.LockValueOf(3d, out int three) && three == 3
              && storeLine.Contains("가방에 계속 두고 싶은 품목이 있으면 답에 \"lock\":{\"품목\":남길 수|true(전부)|false(풀기)}를 함께 적어 잠글 수 있다.")
              && storeLine.Contains("잠금은 풀 때까지 유지되고 같은 답의 store에도 적용된다. 잠그지 않은 음식·회복약·벽 블록은 store 때 상자로 들어간다.")
              && bagLine.Contains("가방 장비의 share·unused 표시는 단독 이동 없이 본 기지 일괄 store 단계에서 옮겨지며, 상자 조각의 unused는 대기 중 옮겨짐")
              && AIInventoryGoalForm.IsTidy(new PlanStep("store", null, -1, null))
              && AIInventoryGoalForm.IsTidy(new PlanStep("store", null, -1, AIWorldBaseSet.MainId))
              && AIInventoryGoalForm.IsTidy(new PlanStep("store", null, -1, AIBasePick.Main))
              && storeLine.Contains("{\"do\":\"store\"} 또는 {\"do\":\"store\",\"where\":\"base\"}·{\"do\":\"store\",\"where\":\"base:main\"}만 쓰면 본 기지 일괄 정리(본 기지(또는 본 기지 경계 15칸 이내, 전초기지 제외)에서 실행 — 그보다 먼 밖·전초기지에서는 막히므로 먼저 귀환한 뒤 실행, 대상이 없으면 완료)")
              && invRuleLine.Contains("where에 base·base:main만 주면 본 기지 일괄 정리")
              && briefSelect.Contains("where에 base·base:main만 지정")
              && shareRuleLine.Contains($"(코드: {AIPlanCode.Label(AIPlanCode.Deposit)})")
              && shareRuleLine.Contains($"(코드: {AIPlanCode.Label(AIPlanCode.Tidy)})"),
            "BR-19 brief.md and brief-select.md match the store and lock rules, IsTidy (base/base:main), bag gear move timing, and AIPlanCode.Label");

        // Multi-count hunger food early completion on full hunger documented in brief.md and brief-select.md
        Check(invRuleLine.Contains("배고픔 음식 count>1은 1개 이상 먹은 뒤 배고픔 100에 도달하고 즉시 체력·마나 회복 여지도 없으면 남은 횟수를 먹지 않고 정상 완료")
              && briefSelect.Contains("배고픔 음식 count>1은 배고픔 100 도달·즉시 회복 여지 없음 시 조기 정상 완료"),
            "BR-20 brief.md and brief-select.md document full-hunger early completion for multi-count use");
    }
}
