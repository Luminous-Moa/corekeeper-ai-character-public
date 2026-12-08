using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

// FINAL2 (선택지 문구 재전송 2026-11-09, work/2026-11/2026-11-09-선택지-재전송/report.md 7절): the wording rules the replay
// of 200 judged decisions adopted (dev 73→94, two hold-outs 50→61 and 139→155 of the judged score, no option a judge rated
// best/fitting removed). Each rule states a fact the code already has, where the model reads the option:
//  D_eatEffects  the hunger eat option says what the food does first (healing, then hunger), no "(배고픔)" header
//  F_eatHp       an eat option that heals ends with the current health
//  F_eatRisk     an eat option ends with the nearest enemy when it is within 8 tiles
//  F_threat      eat / retreat / keep-away end with the enemies that noticed this AI (the attack options' set), or that
//                the visible enemies do not strike first
//  F_hpFight     attack-type options and the continue of one end with the current health
//  D_stopPlain   the stop option says what it changes (nothing, when nothing runs)
//  F_listPeek    the gather/move list's "open" and its gather branch say what the list holds (kinds and counts, goal item)
//  T_cut         the decision input leaves out lines that bore on no choice in the replay (Cut)
//  R_stallCont   a short step that has not moved for StallDropSeconds offers no "continue" (a no-effect option, 11-08 rule)
// The running food effect (사실 수정 2026-11-09) stays the eat option's last sentence: effects → health → enemies → effect.
public static class AIChoiceTails
{
    public const float NearEnemyMax = 8f;
    public const int ThreatShown = 2;
    public const float StallDropSeconds = 1f;

    // D_eatEffects: a healing food leads with its healing; a food without healing keeps the hunger header
    public static string EatHead(string food, int hunger, string heal, int count)
        => string.IsNullOrEmpty(heal)
            ? $"먹기(배고픔) — {food} 하나에 배고픔 +{hunger}, 가방에 {count}개."
            : $"먹기 — {food} 하나: {heal}, 배고픔 +{hunger}, 가방에 {count}개.";

    // F_eatHp / F_hpFight
    public static string Health(int hp, int max) => $" 지금 체력 {hp}/{max}.";
    public static bool Heals(string desc) => desc != null && desc.Contains("체력 회복");

    // F_eatRisk: the nearest enemy (the input's 전투 상황 line names the same one), within NearEnemyMax as written (F1)
    public static string NearEnemy(string id, float dist)
        => Math.Round(dist, 1) <= NearEnemyMax ? $" 가장 가까운 적 {id} {dist:F1}칸." : "";

    // F_threat: aware = enemies an attack option was offered for because they noticed this AI (not the ones offered only
    // because they target the host / a teammate); held = some visible enemy was held back by the first-strike rule
    public static string Threat(List<(string id, float dist)> aware, bool held)
    {
        if (aware != null && aware.Count > 0)
        {
            var s = new List<(string id, float dist)>(aware);
            s.Sort((a, b) => a.dist.CompareTo(b.dist));
            var parts = new List<string>();
            for (int i = 0; i < s.Count && i < ThreatShown; i++) parts.Add($"{s[i].id} {s[i].dist:F1}칸");
            return $" 나를 인식한 적: {string.Join(", ", parts)}.";
        }
        return held ? " 나를 인식한 적 없음(보이는 적은 선제공격 안 함)." : "";
    }
    public static bool ThreatKind(string kind) => kind == "eat" || kind == "retreat" || kind == "away" || kind == "move";   // move: 전투 선택지정비

    // F_hpFight: attack, hit, approach, combo, fight (전투 선택지정비 hit-and-move), and the continue of one of them
    public static bool FightKind(string kind, string key)
    {
        if (kind == "attack" || kind == "hit" || kind == "approach" || kind == "combo" || kind == "fight") return true;
        if (kind != "continue" || key == null) return false;
        return key.StartsWith("attack", StringComparison.Ordinal) || key.StartsWith("hit", StringComparison.Ordinal)
            || key.StartsWith("combo", StringComparison.Ordinal) || key.StartsWith("approach", StringComparison.Ordinal) || key.StartsWith("fight:", StringComparison.Ordinal);
    }

    // D_stopPlain
    public static string Stop(bool running)
        => running
            ? "지금 동작 중단 — 지금 하는 몸 동작만 멈춤(멈춘 뒤 서서 다시 판단). 원래 부탁과 목표는 유지."
            : "지금 동작 중단 — 지금 하는 일 없음: 고르면 변화 없이 다시 판단.";

    // F_listPeek: the list's open / gather branch entries
    public static bool ListPeekTarget(string kind, string desc)
        => kind == "expedition_nav" && desc != null
           && (desc.StartsWith("채집·이동 목록 펼치기", StringComparison.Ordinal) || desc.StartsWith("채집 대상 찾아보기", StringComparison.Ordinal));
    // inside: the resources the list holds outside the choices (ExpeditionFieldText.Inside), by kind; goalItem "" when the
    // goal names no item. "" when the list holds nothing outside the choices.
    // 3차 실기 (A, #338 c5 "목표 품목 CopperOre 보이는 대상 포함" beside "(목표 CopperOre 없음)"): travelWays are the
    // offerable walks / digs to the goal item in the travel branch (known dead ends left out), so the goal part counts
    // every branch and states one fact
    public static string ListPeek(List<(string item, int count)> inside, string goalItem, int travelWays = 0)
    {
        bool goalNamed = !string.IsNullOrEmpty(goalItem);
        if ((inside == null || inside.Count == 0) && (!goalNamed || travelWays <= 0)) return "";
        var parts = new List<string>(); int here = 0;
        if (inside != null) foreach (var x in inside) { parts.Add($"{x.item} {x.count}곳"); if (x.item == goalItem) here = x.count; }
        string goal = "";
        if (goalNamed)
            goal = here == 0 && travelWays <= 0 ? $" (목표 {goalItem} 없음)"
                : travelWays <= 0 ? $" (목표 {goalItem} 있음)"
                : $" (목표 {goalItem}: 채집 갈래 {here}곳, 통로 갈래에서 캐며 가는 길 {travelWays}곳)";
        string what = parts.Count == 0 ? "채집 대상 없음" : string.Join(", ", parts);
        return $" 목록 안(마지막 현장 관측): {what}{goal}.";
    }
    // the item a goal text starts with ("CopperOre(…) …"), as the replay read it from the goal line
    public static string GoalItem(string goalText)
    {
        var m = Regex.Match(goalText ?? "", "^([A-Za-z0-9_]+)\\(");
        return m.Success ? m.Groups[1].Value : "";
    }

    // 검수 작은 것 9: only a gather goal's item is looked for in the list (a craft / smelt goal's product is not there; its
    // materials are said by the list-open label already), so other goals get no "(목표 X 없음)"
    public static string ListGoalItem(string goalText, bool gatherGoal) => gatherGoal ? GoalItem(goalText) : "";

    // R_stallCont
    public static bool DropStalledContinue(float stillSeconds) => stillSeconds >= StallDropSeconds;

    // T_cut: the decision input without the observation-time line, the closed life root line, the closed bag menu line,
    // "no other players", the exploration memory line, the older-results count of the recent results, and — unless the
    // goal is about the base, storing, chests or taking out — the known chests' contents of the base line
    static readonly Regex BaseChests = new Regex(" 아는 상자 \\d+개\\(.*$");
    static readonly Regex BaseGoal = new Regex("보관|기지|상자|꺼내기");
    const string LifeClosedHead = "생활 목록 닫힘.";   // AILife.Report's line while the list is closed
    // 가방상자 실기4 결함 7 (#179: the notice went with the closed root line): the program's own close of the life list (a
    // failed execution, MaxNavsWithoutLeaf navigations — AILife's Notice) stays as one line; the rest of the closed line goes
    public const string LifeClosedByProgram = "프로그램이 생활 목록을 닫음";
    public static string LifeCloseNotice(string closedLine)
    {
        if (closedLine == null) return null;
        int at = closedLine.IndexOf(LifeClosedByProgram, StringComparison.Ordinal); if (at < 0) return null;
        int start = closedLine.LastIndexOf(". ", at, StringComparison.Ordinal); start = start < 0 ? 0 : start + 2;
        // the notice ends with what it keeps ("목표 유지" / "목표/몸 동작 유지"); the life result after it goes with the line
        int end = closedLine.IndexOf(" 유지", at, StringComparison.Ordinal); end = end < 0 ? closedLine.Length : end + " 유지".Length;
        return "생활 목록: " + closedLine.Substring(start, end - start).Trim();
    }
    // 3차 실기 #313 ("최근 결과: (그 앞 167건: … 기다리기(호스트 곁) …) /" left whole): the older-results part ends at its matching
    // parenthesis (the counted kinds have their own parentheses)
    public static string DropOlderResults(string line)
    {
        const string head = "최근 결과: ";
        if (line == null || !line.StartsWith(head + "(그 앞", StringComparison.Ordinal)) return line;
        int depth = 0, end = -1;
        for (int i = head.Length; i < line.Length; i++)
        {
            if (line[i] == '(') depth++;
            else if (line[i] == ')' && --depth == 0) { end = i; break; }
        }
        if (end < 0) return line;
        string rest = line.Substring(end + 1);
        if (rest.StartsWith(" / ", StringComparison.Ordinal)) rest = rest.Substring(3);
        else rest = rest.TrimStart();
        return head + rest;
    }
    public static string Cut(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        var lines = input.Split('\n');
        string goal = "";
        foreach (var l in lines) if (l.StartsWith("목표: ", StringComparison.Ordinal)) { goal = l.Substring(4); break; }
        bool baseGoal = BaseGoal.IsMatch(goal);
        var keep = new List<string>(lines.Length);
        foreach (var l in lines)
        {
            if (l.StartsWith(LifeClosedHead, StringComparison.Ordinal)) { string notice = LifeCloseNotice(l); if (notice != null) keep.Add(notice); continue; }
            if (l.StartsWith("관측 시점:", StringComparison.Ordinal)
                || l.StartsWith("가방 선택 메뉴: 닫힘", StringComparison.Ordinal)
                || l.StartsWith("화면에 보이는 다른 플레이어: 없음", StringComparison.Ordinal)
                || l.StartsWith("탐색 기억(이 월드)", StringComparison.Ordinal)) continue;
            string x = l;
            if (x.StartsWith("최근 결과: (그 앞", StringComparison.Ordinal)) x = DropOlderResults(x);
            if (x.StartsWith("기지:", StringComparison.Ordinal) && !baseGoal) x = BaseChests.Replace(x, "");
            keep.Add(x);
        }
        return string.Join("\n", keep);
    }
}
