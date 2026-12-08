// NC — the words that reach the upper LLM (and the decision model) are never cut inside: the scripts' left-out tables, the named
// chest's blocked words, the life reports and the failure groups say a long reason whole (NC1); a walk's no-way words over their
// size leave the farthest blocks out whole and count them (NC2); over a budget team.members and the expedition's last result leave
// whole words out and say so (NC3); the decision model's held switch line names the choice by its value in the request (NC4); the
// rest that reaches the upper LLM leaves whole items out and counts them (NC5); the stall sentence's targets and left-out
// candidates are items of their own in the re-plan facts (NC6); the ways that lost their cut have budgets that leave whole items out (NC7).
using System;
using System.IO;
using System.Linq;

public static class NoCutTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "NC " + what);
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");

    public static void Run()
    {
        ScriptsWhole(); ReportsWhole(); Wiring(); NoWayKinds(); MembersBudget(); ResultBudget(); HeldLine(); RestWhole(); StallWhole(); Budgets();
    }

    // NC6 the stall sentence (AIGoals.CheckAfterBuild) in the re-plan facts: its blocked targets (" / ") and left-out candidates ("; ")
    // are items, not observation parts — over the size they go from the last and are counted ("뺀 후보 n개 생략", "대상 n곳 생략"),
    // the head stays even when the sentence alone is over the size; the last look's leaving out is said; within the size the
    // sentence is as it was; a blocked target is said once
    static void StallWhole()
    {
        string targets = string.Join(" / ", Enumerable.Range(0, 16).Select(i => $"기억한 광석 ({i},{i}): 도구 부족 벽 {i + 40}개 — 그 둘레를 파거나 더 센 곡괭이를 쥐면 다시 고름"));
        string skipped = string.Join("; ", Enumerable.Range(0, 4).Select(i => $"출구 ({i},-{i}): 길 없음(막는 것: 벽) — 물 3칸; 도구 부족 벽 {i + 2}개 — 그 둘레가 바뀌거나 더 센 곡괭이를 쥐면 다시 고름"));
        string gather = "살펴본 것: 보이는 CopperOre 0곳, 기억한 CopperOre 12곳(모두 갈 수 없음), 탐험할 새 구역 없음(걷기·파기·기억한 탐색 끝 모두)";
        string Stall(string b, string k) => $"{AIStallText.NoProgressHead} {gather} 준비: 없음 {b}{(k == "" ? "" : AIStallText.SkippedLabel + k)}";
        string Obs(string stall) => string.Join(" / ", new[] { "완료 조건 미충족: CopperOre 3/10", stall, "", "" });
        string look = "3초 전 통로·목적지 갈래 — 고른 것 없이 닫음", head = "행동 판단기가 재계획 요청: ";
        string big = AIStallText.Replan(Obs(Stall(targets, skipped)), AIStallText.NoGoalItems, targets, look);
        Check(Stall(targets, skipped).Length > AIStallText.MaxChars && big.Length <= head.Length + AIStallText.MaxChars && !big.Contains("…")
              && big.StartsWith(head + "완료 조건 미충족: CopperOre 3/10 / " + AIStallText.NoProgressHead + " " + gather)
              && System.Text.RegularExpressions.Regex.IsMatch(big, @"기억한 광석 \(0,0\): 도구 부족 벽 40개 — 그 둘레를 파거나 더 센 곡괭이를 쥐면 다시 고름 / .* / 대상 \d+곳 생략 지난 실패로 뺀 후보 4개 생략; ")
              && !big.Contains("관측 ") && !big.Contains("갈 수 없는 대상:") && big.EndsWith("최근 채집·이동 목록 살펴보기 생략"),
            $"NC6 re-plan facts: a stall sentence over {AIStallText.MaxChars} keeps its head, its targets go from the last and are counted, the left-out candidates (each with '; ' inside) go whole and are counted, no observation counted: {big}");
        // the sentence's own words over the size: they go, the head stays, and the targets and left-out candidates come back from the
        // first into the room they left — all of them when they fit, the first ones (the rest counted) when not
        string huge = new string('가', 1100), few = string.Join(" / ", targets.Split(new[] { " / " }, StringSplitOptions.None).Take(4));
        string alone = AIStallText.Replan(Obs($"{AIStallText.NoProgressHead} {huge} {few}{AIStallText.SkippedLabel}{skipped}"), AIStallText.NoGoalItems, few, "");
        Check(alone == head + "완료 조건 미충족: CopperOre 3/10 / " + AIStallText.NoProgressHead + " (세부 생략) " + few + AIStallText.SkippedLabel + skipped + "; " + AIStallText.NoGoalItems,
            "NC6 re-plan facts: a stall sentence's own words over the size go, its head stays and its targets and left-out candidates come back whole: " + alone);
        string full = AIStallText.Replan(Obs($"{AIStallText.NoProgressHead} {huge} {targets}{AIStallText.SkippedLabel}{skipped}"), AIStallText.NoGoalItems, targets, "");
        Check(full.Length <= head.Length + AIStallText.MaxChars && !full.Contains(huge.Substring(0, 10)) && !full.Contains("…")
              && System.Text.RegularExpressions.Regex.IsMatch(full, "^" + System.Text.RegularExpressions.Regex.Escape(head + "완료 조건 미충족: CopperOre 3/10 / " + AIStallText.NoProgressHead + " (세부 생략) 기억한 광석 (0,0): 도구 부족 벽 40개")
                  + @".* / 대상 \d+곳 생략 지난 실패로 뺀 후보 4개 생략; " + System.Text.RegularExpressions.Regex.Escape(AIStallText.NoGoalItems) + "$"),
            "NC6 re-plan facts: the room the words left takes the first targets back, the rest counted: " + full);
        const string two = "기억한 광석 (1,1): 도구 부족 벽 41개 / 기억한 광석 (2,2): 도구 부족 벽 42개";
        string small = Stall(two, "출구 (3,4): 막다른 길 — 그 통로 둘레가 바뀌면(파거나 새로 보면) 다시 고름; 캐기 칸 (5,6): 길 없음(막는 것: 벽) — 물 3칸; 벽 2칸 — 그 둘레가 바뀌면 다시 고름");
        string within = AIStallText.Replan(Obs(small), AIStallText.NoGoalItems, two, look);
        Check(within == head + "완료 조건 미충족: CopperOre 3/10 / " + small + "; " + AIStallText.NoGoalItems + "; 최근 채집·이동 목록 살펴보기: " + look,
            "NC6 re-plan facts: within the size the stall sentence as it was, its targets once: " + within);
        string goals = Src("AIGoals.cs");
        Check(goals.Contains("$\"" + AIStallText.NoProgressHead + " {facts.GatherFacts} {facts.PrepNote} {facts.BlockNote}{(string.IsNullOrEmpty(facts.SkippedNote) ? \"\" : $\"" + AIStallText.SkippedLabel + "{facts.SkippedNote}\")}\""),
            "NC6 wiring: the stall sentence is made with AIStallText's head and left-out label");
    }

    // NC5 the rest that reaches the upper LLM: the farm tiles' words (260) leave a detail out whole ("(세부 생략)"); the no-progress
    // summary says the reasons whole and counts the groups after three; the re-plan / list stall facts (1000) leave the last look out (said),
    // then the blocked targets from the last ("대상 n곳 생략"), then the observation's parts out whole; the covered plots (160) the last
    // plots ("외 n칸") — never cut inside
    static void RestWhole()
    {
        var tf = new TileFailures("일굴 칸");
        for (int i = 0; i < 4; i++) tf.Add(i, 0, "가지 못함: 길 없음", Long + " " + i, null, null, "k" + i, "벽");
        string tt = tf.Text();
        Check(tt.Length <= TileFailures.MaxChars && !tt.Contains("…") && tt.Contains(": " + TileFailures.DetailOut) && !tt.Contains(Long.Substring(0, 40)),
            "NC5 farm tiles' words: a detail over the size goes whole, said as '(세부 생략)', nothing cut: " + tt);
        var b = new FailureReportBuffer();
        for (int i = 0; i < 5; i++) b.Add("skill" + i, "key" + i, Long + " " + i, "", i);
        string sum = FailureReportBuffer.SummaryText(b.PeekAll(), 3);
        Check(sum.Contains(Long + " 4") && sum.EndsWith("; 그 밖의 실패 묶음 2개") && !sum.Contains("…"),
            $"NC5 no-progress summary: three groups' reasons whole ({Long.Length} chars), the other two counted");
        string blocks = string.Join(" / ", System.Linq.Enumerable.Range(0, 12).Select(i => $"기억한 광석 ({i},{i}): 도구 부족 벽 {i + 40}개 — 그 둘레를 파거나 더 센 곡괭이를 쥐면 다시 고름"));
        string obs = "완료 조건 미충족 / " + Long;
        string r = AIStallText.Replan(obs, AIStallText.NoGoalItems, blocks, "3초 전 통로·목적지 갈래 — 고른 것 없이 닫음");
        string all = AIStallText.Replan(obs, AIStallText.NoGoalItems, "기억한 광석 (1,1): 도구 부족 벽 41개", "3초 전 통로·목적지 갈래 — 고른 것 없이 닫음");
        string huge = AIStallText.Replan("완료 조건 미충족 / " + new string('가', 1200), AIStallText.NoGoalItems, "", "");
        Check((obs + blocks).Length > AIStallText.MaxChars && !r.Contains("…") && r.Length <= "행동 판단기가 재계획 요청: ".Length + AIStallText.MaxChars && r.Contains("완료 조건 미충족 / " + Long)
              && System.Text.RegularExpressions.Regex.IsMatch(r, @"갈 수 없는 대상: 기억한 광석 \(0,0\): 도구 부족 벽 40개 — 그 둘레를 파거나 더 센 곡괭이를 쥐면 다시 고름 / .* / 대상 \d+곳 생략; 최근 채집·이동 목록 살펴보기 생략$")
              && all.EndsWith("갈 수 없는 대상: 기억한 광석 (1,1): 도구 부족 벽 41개; 최근 채집·이동 목록 살펴보기: 3초 전 통로·목적지 갈래 — 고른 것 없이 닫음")
              && huge == "행동 판단기가 재계획 요청: 완료 조건 미충족 / 관측 1건 생략; " + AIStallText.NoGoalItems,
            $"NC5 re-plan facts: over {AIStallText.MaxChars} the last look, then the last blocked targets go whole (counted), then the observation's parts; within it all: {r.Length} chars, {huge}");
        var plots = new System.Collections.Generic.List<(Unity.Mathematics.int2, string)>();
        for (int i = 0; i < 6; i++) plots.Add((new Unity.Mathematics.int2(10 + i, -5), $"캐기 실패(곡괭이 없음, {i + 1}번째 시도에서 뿌리 체력이 줄지 않음)"));
        string left = FarmRootWords.Left(plots), one = FarmRootWords.Left(plots.GetRange(0, 1));
        Check(!left.Contains("…") && System.Text.RegularExpressions.Regex.IsMatch(left, @"^, 큰 뿌리 덮인 밭 칸 \(10,-5\) 캐기 실패\(곡괭이 없음, 1번째 시도에서 뿌리 체력이 줄지 않음\).* 외 \d칸 — 이 단계 셈에서 뺌$")
              && one == ", 큰 뿌리 덮인 밭 칸 (10,-5) 캐기 실패(곡괭이 없음, 1번째 시도에서 뿌리 체력이 줄지 않음) — 이 단계 셈에서 뺌",
            "NC5 covered plots: over the size the last plots go whole, counted: " + left);
    }

    // NC4 the held switch: offered in this request → named by its value (and the structural short head of a key with no cell; the whole words are
    // in the choices); not offered → its words whole; no cut either way; shares AIChoiceHead with WayNotes.LeftOut
    static void HeldLine()
    {
        string desc = "만들기 — CopperBar, 작업대 (6,-7). 가방의 CopperOre 8개로 CopperBar 4개를 만들고 남는 것은 그대로 둠. 작업대까지 아는 길 5칸, 예상 약 3초. 끝나면 투구를 만들 재료가 다 모임";
        var offered = new System.Collections.Generic.List<(string, string, string, string)> { ("c1", "continue", "continue", ""), ("c2", "craft", "craft:CopperBar:v0", ""), ("c3", "dig", "dig:3,4", ""), ("c4", "smelt", "smelt:Furnace@2,1", "take") };
        string named = AIHeldLine.Text("craft", "craft:CopperBar:v0", "", desc, "CopperBar", "hand", false, 0, 0, offered);
        string cell = AIHeldLine.Text("dig", "dig:3,4", "", "기억한 제작대로 가기 — " + desc, "", "", true, 3, 4, offered);
        string mode = AIHeldLine.Text("smelt", "smelt:Furnace@2,1", "put", desc, "CopperOre", "", true, 2, 1, offered);
        string gone = AIHeldLine.Text("craft", "craft:TinBar:v0", "", desc, "TinBar", "hand", false, 0, 0, offered);
        Check(desc.Length > 50 && named == "바꾸기 대기 중: 앞 판단이 선택지 c2(제작 CopperBar)을(를) 골라 지금 동작이 끝나기를 기다리는 중. 같은 것(c2)을 고르면 그대로 바꾸고, 계속하기를 고르면 바꾸지 않는다."
              && cell.StartsWith("바꾸기 대기 중: 앞 판단이 선택지 c3을(를) 골라") && !cell.Contains(desc)
              && mode.Contains("'" + desc + "'") && mode.Contains("(이번 선택지에는 없음)") && gone.Contains("'" + desc + "'") && !(named + cell + mode + gone).Contains("…"),
            $"NC4 held line: by the choice value when offered ({named}); whole when not ({gone.Length} chars)");

        // Parity: LeftOut and AIHeldLine.Text emit the exact same short name for the same structural fields.
        var rec = new WayFail { Reason = WayReason.ActFailed, Words = "실패" };
        var parityCases = new (string kind, string key, string actionMode, string headMode, string item, string label, bool hasTile, int tx, int ty, string want)[]
        {
            ("craft", "craft:CopperBar:v0", "", "", "CopperBar", "hand", false, 0, 0, "제작 CopperBar"),
            ("place", "place:DirtWall@3,4", "", "", "DirtWall", "basefill", true, 3, 4, "놓기 DirtWall (3,4)"),
            ("break", "break:88", "", "", "", "Pot", true, 12, -3, "부수기 Pot (12,-3)"),
            ("smelt", "smelt:put:7:1:0:4", "put", "put", "CopperOre", "", true, 6, -7, "가공 넣기 CopperOre (6,-7)"),
            ("cook", "cook:fill:3:1:10:0:0:11:0:1:20:0:1:4", "fill", "fill", "Mushroom", "", true, 2, 3, "요리 넣기 Mushroom (2,3)"),
            ("farm", "farm:plant:seeder:s0:n2:8,9;8,10", "plant", "plant", "HeartBerrySeed", "", true, 8, 9, "심기 HeartBerrySeed (8,9)"),
            ("farm", "farm:hoe:WoodHoe#v0:s0:a0:v0:n2:8,9;8,10:src0=0,1,0", "hoe", "hoe", "WoodHoe", "", true, 8, 9, "밭 갈기 (8,9)"),
            ("maintain", "maintain:repair:1.1:s12:WoodSword:2.1:i0:max100:one", "", "repair", "WoodSword", "", true, -81, 33, "수리 WoodSword (-81,33)"),
            ("maintain", "maintain:abandon:1.1:p3", "", "abandon", "WoodSword", "", false, 0, 0, "정비 포기 WoodSword"),
            ("inventory", "inventory:equip:10:40", "equip", "equip", "CopperSword", "", false, 0, 0, "장착 CopperSword"),
            ("inventory", "inventory:sort_bag:0.0:0", "sort_bag", "sort_bag", "", "", false, 0, 0, "가방 정렬"),
            ("attack", "attack:55:secondary", "secondary", "secondary", "", "Caveling", false, 0, 0, "보조 공격 Caveling"),
            ("edgefill", "edgefill:0:5,6:out", "", "", "", "", false, 0, 0, "둘레 메우기 (5,6) 바깥"),
            ("edgerepair", "edgerepair:5,6:out", "", "", "", "", false, 0, 0, "둘레 수리 (5,6) 바깥"),
            ("placetiles", "placetiles:DirtWall@3,4", "", "", "DirtWall", "", false, 0, 0, "여러 칸 놓기 DirtWall (3,4)"),
        };
        var mismatches = new System.Collections.Generic.List<string>();
        foreach (var p in parityCases)
        {
            string at = WayNotes.ChoiceSayKey(p.kind, p.key, p.hasTile, p.tx, p.ty);
            string leftOut = WayNotes.LeftOut(at, rec, 45f, AIChoiceHead.HasCellKey(at) ? null : AIChoiceHead.Short(p.kind, at, string.IsNullOrEmpty(p.headMode) ? p.actionMode : p.headMode, p.item, p.label, p.hasTile, p.tx, p.ty));
            string leftHead = leftOut.Substring(0, leftOut.IndexOf(": ", System.StringComparison.Ordinal));
            var off = new System.Collections.Generic.List<(string, string, string, string)> { ("c2", p.kind, p.key, p.actionMode) };
            string held = AIHeldLine.Text(p.kind, p.key, p.actionMode, "ignored desc — X", p.item, p.label, p.hasTile, p.tx, p.ty, off, p.headMode);
            string expectedToken = $"선택지 c2({p.want})을(를)";
            if (leftHead != p.want || !held.Contains(expectedToken)) mismatches.Add($"{p.kind}:left='{leftHead}' want='{p.want}' held='{held}'");
        }
        string heldSrc = Src("Core/AIHeldLine.cs"), candsSrc = Src("AIBrain.Candidates.cs"), brainSrc = Src("AIBrain.cs");
        bool singleHeadProj = brainSrc.Contains("internal static void HeadFields(AICandidate c, out string mode, out string item)")
            && candsSrc.Contains("HeadFields(c, out string hMode, out string hItem);")
            && Src("AIBrain.Loop.Input.cs").Contains("HeadFields(_held, out string hMode, out string hItem);");
        bool heldIndependent = !heldSrc.Contains("WayNotes") && !heldSrc.Contains("IndexOf(") && !heldSrc.Contains("Substring(") && heldSrc.Contains("AIChoiceHead.HasCellKey") && heldSrc.Contains("AIChoiceHead.Short");
        Check(mismatches.Count == 0 && heldIndependent && singleHeadProj,
            $"NC4 parity & independence: mismatches={mismatches.Count} ({string.Join("; ", mismatches)}), heldIndependent={heldIndependent}, singleHeadProj={singleHeadProj}");

        string loopInput = Src("AIBrain.Loop.Input.cs"), loopCycle = Src("AIBrain.Loop.Cycle.cs");
        Check(loopInput.Contains("sb.Append(AIHeldLine.Text(_held.kind, _held.key, _held.actionMode, _held.desc, hItem, _held.targetLabel, _held.hasTile, _held.tile.x, _held.tile.y, cands.ConvertAll(c => (c.value, c.kind, c.key, c.actionMode)), hMode)).Append('\\n');")
              && loopCycle.Contains("+ BuildInput(server, player, o, trigger, cands));") && loopInput.Contains("private static string BuildInput(World server, Entity player, AIObservation o, string trigger, List<AICandidate> cands)")
              && !loopInput.Contains("Trim(_held.desc, 50)"),
            "NC4 wiring: the decision input's held line is AIHeldLine's on the request's own choices (no 50-char cut)");
    }

    // NC3 team.members over its budget (claims and builds none): the words go whole a field at a time — every member's waiting (from
    // the last member), then every member's now, then every member's goal — each said in Dropped and in the member's "omitted"; its
    // name and where stay; what is left is whole; within the budget every word whole and no "omitted"
    static void MembersBudget()
    {
        const string goal = "구리 투구 만들기 — CopperBar 6개를 Furnace@2,1에서 꺼내 WoodenWorkBench@-3,0에서 투구를 만들고 기지 상자 chest:-2,1에 넣기까지";
        const string now = "2/4 smelt take CopperBar 6 station:Furnace@2,1 — 출력 칸에 CopperBar 2가 있고 넣은 CopperOre 8이 약 53초 뒤 다 나옴, 그동안 곁에서 기다림";
        const string wait = "CopperBar 6 — Furnace@2,1 약 40초, 그다음 TinBar 4 — Furnace@5,1 약 90초";
        System.Collections.Generic.List<BoardMember> Ms(int n)
        {
            var l = new System.Collections.Generic.List<BoardMember>();
            for (int i = 0; i < n; i++) l.Add(new BoardMember { Name = "M" + i, Index = i, Goal = goal, Now = now, Waiting = wait, Where = "기지 3칸" });
            return l;
        }
        var t = AIShareBoard.FitTeam(Ms(4), null, null, "");
        string json = AIShareBoard.TeamJson(t, x => x);
        bool whole = true, said = true, marked = true;
        var fields = new[] { "waiting", "now", "goal" };
        for (int i = 0; i < t.Members.Count; i++)
        {
            var m = t.Members[i];
            whole &= (m.Goal == "" || m.Goal == goal) && (m.Now == "" || m.Now == now) && (m.Waiting == "" || m.Waiting == wait) && m.Where == "기지 3칸" && m.Name == "M" + i;
            said &= (m.Goal != "") != t.Dropped.Contains("members.goal:" + m.Name) && (m.Now != "") != t.Dropped.Contains("members.now:" + m.Name) && (m.Waiting != "") != t.Dropped.Contains("members.waiting:" + m.Name);
            string om = string.Join(",", new[] { m.Goal == "" ? "goal" : null, m.Now == "" ? "now" : null, m.Waiting == "" ? "waiting" : null }.Where(x => x != null));
            var own = System.Text.RegularExpressions.Regex.Match(json, "[{]\"name\":\"" + m.Name + "\"[^}]*[}]").Value;
            marked &= om == "" ? !own.Contains("omitted") : own.EndsWith(",\"where\":\"기지 3칸\",\"omitted\":\"" + om + "\"}");
        }
        // field by field: a later field only after every member lost the earlier one; within a field from the last member
        bool order = true; int last = -1, lastIdx = 99;
        foreach (var d in t.Dropped)
        {
            int f = Array.IndexOf(fields, d.Substring(8, d.IndexOf(':') - 8)), idx = int.Parse(d.Substring(d.IndexOf(":M") + 2));
            if (f < last || f == last && idx >= lastIdx) order = false;
            if (f > last && last >= 0) order &= t.Members.TrueForAll(x => x.Omitted.Contains(fields[last]));
            last = f; lastIdx = idx;
        }
        Check(t.Members.Count == 4 && t.MembersChars <= AIShareBoard.MembersBudget && t.Dropped.Count > 4
              && string.Join(",", t.Dropped.Take(5)) == "members.waiting:M3,members.waiting:M2,members.waiting:M1,members.waiting:M0,members.now:M3"
              && whole && said && order && marked && t.Members[0].Goal == goal && !json.Contains("…") && json.Contains("{\"name\":\"M3\",\"goal\":\"" + goal + "\",\"where\":\"기지 3칸\",\"omitted\":\"now,waiting\"}"),
            $"NC3 team.members over {AIShareBoard.MembersBudget}: every member's waiting first, then now from the last member ({string.Join(",", t.Dropped)}), each member saying what it left out, names and where stay, nothing cut ({t.MembersChars} chars): {json}");
        var two = AIShareBoard.FitTeam(Ms(2), null, null, "");
        Check(two.Dropped.Count == 0 && two.Members.TrueForAll(m => m.Goal == goal && m.Now == now && m.Waiting == wait) && !AIShareBoard.TeamJson(two, x => x).Contains("omitted"),
            $"NC3 team.members within the budget ({two.MembersChars}): every member's words whole, no 'omitted'");
        Check(Src("AIShare.WorldBoard.cs").Contains("foreach (var m in t.Members) if (!m.Omitted.Contains(\"now\")) members.Add(m.Name);"),
            "NC3 wiring: a member whose now was left out keeps its doing in visible_players");
    }

    // NC3 the expedition's last result (expedition_observation, the decision model's expedition line) over ResultChars: the oldest
    // observations go whole first, counted in '앞선 관측 n건 생략'; the reason whole; a reason over the size by itself stays alone
    static void ResultBudget()
    {
        string reason = "선택 묶음 1번째 채집 실패: " + Long;
        var obs = new System.Collections.Generic.List<string>();
        for (int i = 0; i < 5; i++) obs.Add($"막힘 ({i},{i})에서 2초 — 둘레를 다시 보고 다른 쪽으로 돌아감(관측 {i}번)");
        string With(int from) => "채집: " + reason + "; 앞선 관측 " + from + "건 생략" + (from < obs.Count ? "; " + string.Join(" / ", obs.GetRange(from, obs.Count - from)) : "");
        int k = 2; while (k < obs.Count && With(k).Length > AIFieldText.ResultChars) k++;
        string r = AIFieldText.Result("채집", reason, obs);
        Check(With(2).Length > AIFieldText.ResultChars && k > 2 && k < obs.Count && r == With(k) && r.Length <= AIFieldText.ResultChars && !r.Contains("…"),
            $"NC3 last result over {AIFieldText.ResultChars}: the reason whole ({reason.Length} chars), {k - 2} more old observation(s) left out whole and counted: {r}");
        string huge = reason + " · " + Long, alone = AIFieldText.Result("채집", huge, obs), small = AIFieldText.Result("채집", "Done", obs.GetRange(3, 2));
        Check(alone == "채집: " + huge + "; 앞선 관측 5건 생략" && small == "채집: Done; " + obs[3] + " / " + obs[4],
            $"NC3 last result: a reason over the size by itself stays whole with every observation counted ({alone.Length} chars); within the size all as it was");
        Check(!Src("Core/AIExpeditionRules.cs").Contains("AITextCut") && !Src("Core/AIShareBoard.cs").Contains("Substring(0, n) + \"…\"") && !System.IO.File.Exists(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AITextCut.cs")),
            "NC3 wiring: no character cut in the expedition result or team.members, and AITextCut is removed");
    }

    // a reason longer than every old cut (40 · 60 · 80 · 120 · 160 · 300)
    static readonly string Long = "기억한 상자 chest:InventoryChest@-73,31로 가지 못함: 길 없음(막는 것: 벽·물) — 내가 보거나 지나간 칸으로는 (1,-3)까지 갈 수 있고, 거기서 목적지 (2,-12)까지 직선 9칸. "
        + "목적지 쪽을 막는 것: 벽 WallDirtBlock 8칸 (2,-10) (2,-11) (2,-13) 외 5칸; 물 3칸 (4,4) (4,5) (4,6); 도구 부족 벽 7개(WallExcavationBorderBlock) (3,1) (3,5) (3,6) 외 4칸; 찾기를 400칸에서 멈춤(그 너머는 보지 않음) · 문 2개를 지난 뒤에도 같은 자리에서 멈춤";

    // NC1 scripts: the gather and craft left-out tables take the failure's short words (FailHead) when given, else the reason, whole;
    // the smelt take's left-out station walk is said by its cell (no inner key); the named chest's blocked words keep the failure whole
    static void ScriptsWhole()
    {
        const string head = "기억한 상자 chest:InventoryChest@-73,31로 가지 못함: 길 없음(막는 것: 벽·물) — 도구 부족 벽 7개(WallExcavationBorderBlock), 벽 WallDirtBlock 8칸";
        var g = new GatherScriptState(1) { CommitKey = "mine:3,4", CommitRunKey = "run" };
        g.NoteEnd("run", 1, Long, 1f, new GatherScriptParams { FailExcludeSeconds = 10 });
        var gh = new GatherScriptState(1) { CommitKey = "mine:3,4", CommitRunKey = "run" };
        gh.NoteEnd("run", 1, Long, 1f, new GatherScriptParams { FailExcludeSeconds = 10 }, head);
        var c = new CraftScriptState(1) { CommitKey = "craft:CopperBar", CommitRunKey = "run" };
        c.NoteEnd("run", 1, Long, false, 1f, new CraftScriptParams { FailExcludeSeconds = 10 });
        var ch = new CraftScriptState(1) { CommitKey = "craft:CopperBar", CommitRunKey = "run" };
        ch.NoteEnd("run", 1, Long, false, 1f, new CraftScriptParams { FailExcludeSeconds = 10 }, head);
        string gt = g.ExcludedText(2), ght = gh.ExcludedText(2), ct = c.ExcludedText(2), cht = ch.ExcludedText(2);
        Check(Long.Length > 300 && head.Length > 80 && gt.Contains("실패: " + Long + " — ") && ght.Contains("실패: " + head + " — ") && !ght.Contains("(1,-3)까지")
              && ct.Contains("실패: " + Long + " — ") && cht.Contains("실패: " + head + " — ") && !(gt + ght + ct + cht).Contains("…"),
            $"NC1 scripts: the gather / craft left-out tables say the failure whole ({Long.Length} chars), its short words ({head.Length} chars) when given: {ght}");
        string named = CraftScriptState.NamedStoreNote("chest:-73,31", true, Long, "");
        Check(named == Long + " — 다른 상자로 넘기지 않음", "NC1 scripts: the named chest's blocked words keep the last errand's failure whole: " + named.Substring(named.Length - 40));
    }

    // NC1 reports: life_observation's reason, recent_failures' group reason and the life list's repeated-failure words whole
    static void ReportsWhole()
    {
        string life = AIFailureText.AppendLifeReason("결과", true, 0, 1, Long, false), part = AIFailureText.AppendLifeReason("결과", false, 0, 2, "일부 실패: " + Long, true);
        var b = new FailureReportBuffer(); b.Add("상자 열기", "chest:-73,31", Long, "goal", 1f);
        var groups = b.Take(out _, out _);
        string summary = TextFailureFacts.Of("chest:-73,31", Long, Long, Long).FailSummary;
        string repeat = MenuRepeatHold.FailText("'상자 꺼내기'", 2, summary);
        Check(life == "결과 · 실패 이유: " + Long && part == "결과 · 일부 미완료 사유: 일부 실패: " + Long && groups.Count == 1 && groups[0].Reason == Long && summary == Long && repeat.Contains("(" + Long + ")"),
            $"NC1 reports: life_observation, recent_failures and the repeated-failure words say a {Long.Length}-char reason whole");
    }

    // NC2 no-way words: nine blocks with long notes — Text (360), Reason (400) and ShortText (200) keep the nearest blocks whole and
    // count the rest ("외 n종"), never cut inside; the reach, the goal and the search's limit stay; few blocks: every one with its tiles
    static void NoWayKinds()
    {
        NoWayFacts F(int n)
        {
            var f = new NoWayFacts { Start = (0, 0), Goal = (30, 0), Closest = (12, 0), CloseDist = 18, StartDist = 30, Reached = 400, Capped = true };
            var kinds = new[] { NoWayBlock.Wall, NoWayBlock.Water, NoWayBlock.Unseen, NoWayBlock.Root, NoWayBlock.Lava, NoWayBlock.Object, NoWayBlock.Pit, NoWayBlock.Door, NoWayBlock.Other };
            for (int i = 0; i < n; i++)
                f.Blocks.Add((kinds[i], i == 0 ? "WallDirtBlock" : "", $"보이는 것 {i}번, 체력 135, 지금 곡괭이로 약 {i + 3}번 쳐야 부서짐", new System.Collections.Generic.List<(int x, int y)> { (13, i), (13, i + 10), (14, i) }));
            return f;
        }
        var many = F(9);
        string text = many.Text(), reason = many.Reason("길 없음"), shortText = many.ShortText(), tight = many.Text(80);
        string all = text + reason + shortText + tight;
        bool counted = System.Text.RegularExpressions.Regex.IsMatch(text, @" 외 \d+종$") && System.Text.RegularExpressions.Regex.IsMatch(shortText, @" 외 \d+종, 찾기 400칸에서 멈춤$");
        Check(!all.Contains("…") && counted && text.Length <= 360 && shortText.Length <= 200 && text.Contains("찾기를 400칸에서 멈춤") && text.Contains("벽 WallDirtBlock(보이는 것 0번, 체력 135, 지금 곡괭이로 약 3번 쳐야 부서짐)")
              && reason.StartsWith("길 없음(막는 것: 벽·물·아직 못 본 땅 등) — 내가 보거나") && tight.Contains("벽 WallDirtBlock(보이는 것 0번") && tight.EndsWith(" 외 8종"),
            $"NC2 no-way words: nine blocks over the size — the nearest whole, the rest counted, nothing cut ({text.Length}/360, {shortText.Length}/200; one block at least when even that is over: {tight.Length}): {text} | {shortText}");
        var few = F(2);
        Check(few.Text().Contains("벽 WallDirtBlock 3칸 (13,0) (13,10) (14,0)(보이는 것 0번") && !few.Text().Contains(" 외 ") && !few.ShortText().Contains(" 외 "),
            "NC2 no-way words: within the size every block with its tiles: " + few.Text());
        Check(!Src("Core/AINoWay.cs").Contains("AITextCut"), "NC2 wiring: the no-way words use no character cut");
    }

    // NC1 wiring: the brain hands the failure's short words to the scripts; the upward asks and the brief leave-outs whole
    static void Wiring()
    {
        string gs = Src("AIBrain.GatherScript.cs"), cs = Src("AIBrain.CraftScript.cs"), ms = Src("AIBrain.MoveScript.cs"), sp = Src("AIBrain.StepPick.cs"), life = Src("AILife.cs"), farm = Src("AIFarm.cs");
        string gather = Src("Core/AIGatherScript.cs"), craft = Src("Core/AICraftScript.cs"), report = Src("Core/AIFailureReport.cs");
        Check(gs.Contains("run.St.NoteEnd(s.Key, endStatus, s.Reason, now, GatherScriptParams.For(AIAgent.Cur.Id), s.FailHead);")
              && cs.Contains("s is PlaceSkill ps && ps.TileFault, now, CraftScriptParams.For(AIAgent.Cur.Id), s.FailHead);")
              && gs.Contains("\" 갈 수 없는 대상: \" + AIStallText.Targets(run.Blocked))") && ms.Contains("\" 갈 수 없는 곳: \" + AIStallText.Targets(_blockNote))") && ms.Contains("f.BlindNote = S._blindNote ?? \"\";")
              && sp.Contains("\"고른 뒤 다시 보니 못 함: \" + stale, now);")
              && !gather.Contains("Cut(reason") && !craft.Contains("Cut(reason") && !craft.Contains("NamedNoteChars") && !craft.Contains("{r.Key}을(를) 잠시 뺌")
              && life.Contains("facts?.FailSummary ?? AIFailureText.CleanReason(skill.FailHead);") && farm.Contains("AIFailureText.CleanReason(_stopWhy != \"\" ? _stopWhy : Reason);")
              && !report.Contains("ReasonChars") && !report.Contains("TrimReason(_head"),
            "NC1 wiring: NoteEnd gets s.FailHead; 갈 수 없는 대상 / 갈 수 없는 곳 by whole targets / 못 본 곳 파기 / 다시 보니 못 함 whole; no reason cut in the gather / craft scripts, the life and farm words or the failure report");
        Check(cs.Contains("share_deposit: 대기 중 맡기기 못 함 — {AIFailureText.CleanReason(s.Reason)}(") && cs.Contains("AIShare.TidyErrandEnded(wait, s.Status == SkillStatus.Done, AIFailureText.CleanReason(s.Reason));")
              && cs.Contains("AIShare.SortEnded(s.Status == SkillStatus.Done, s.Reason, now);") && cs.Contains("why += \" · \" + AISmeltRules.TakeEmptyHead + \" \" + emptyText;")
              && !cs.Contains("Trim(s.Reason, 80)") && !cs.Contains("Trim(emptyText"),
            "NC1 wiring: the idle deposit / tidy / sort ends and the empty take's blocked words say the reason whole");
    }

    // NC7 budgets on the ways that lost their cut: a step script's re-plan targets (300) — whole targets from the first, the rest
    // counted ("외 n곳"), the first always; recent_failures (12 × 300 of reasons) — the oldest groups go whole, counted in more_groups /
    // more_count, the newest stays; the unknown chests of a take — three places, the rest counted ("외 n개"); within each all of it
    static void Budgets()
    {
        string T(int i) => $"기억한 광석 ({i},{i}): 도구 부족 벽 {i + 40}개 — 그 둘레를 파거나 더 센 곡괭이를 쥐면 다시 고름";
        string many = string.Join(" / ", Enumerable.Range(0, 9).Select(T)), few = T(0) + " / " + T(1);
        string tm = AIStallText.Targets(many), tf = AIStallText.Targets(few), one = AIStallText.Targets(new string('가', 400));
        Check(many.Length > AIStallText.TargetsChars && tm.Length <= AIStallText.TargetsChars && tm.StartsWith(T(0) + " / " + T(1)) && System.Text.RegularExpressions.Regex.IsMatch(tm, @"다시 고름 외 \d곳$") && !tm.Contains("…")
              && tf == few && one == new string('가', 400) && AIStallText.Targets("") == "",
            $"NC7 re-plan targets over {AIStallText.TargetsChars}: whole targets, the rest counted ({tm.Length} chars); within it all; a first one over it whole: {tm}");
        var b = new FailureReportBuffer();
        for (int i = 0; i < 12; i++) b.Add("skill" + i, "key" + i, Long + " " + i, "", 100 + i);
        var groups = b.Take(out int mg, out int mc);
        string json = FailureReportBuffer.ToReportJson(groups, mg, mc, 200, x => x);
        int kept = System.Text.RegularExpressions.Regex.Matches(json, "\"reason\":").Count;
        bool newest = json.Contains(Long + " 11\""), oldestGone = !json.Contains(Long + " 0\"");
        var small = new FailureReportBuffer(); for (int i = 0; i < 12; i++) small.Add("skill" + i, "key" + i, "길 없음 " + i, "", 100 + i);
        string sj = FailureReportBuffer.ToReportJson(small.Take(out int smg, out int smc), smg, smc, 200, x => x);
        Check(Long.Length * 12 > FailureReportBuffer.ReportReasonsBudget && kept * (Long.Length + 3) <= FailureReportBuffer.ReportReasonsBudget && kept < 12 && newest && oldestGone
              && json.EndsWith("{\"more_groups\":" + (12 - kept) + ",\"more_count\":" + (12 - kept) + "}]") && !json.Contains("…")
              && System.Text.RegularExpressions.Regex.Matches(sj, "\"reason\":").Count == 12 && !sj.Contains("more_groups"),
            $"NC7 recent_failures over {FailureReportBuffer.ReportReasonsBudget} chars of reasons: {12 - kept} oldest groups go whole and are counted, the reasons left whole; within it all twelve");
        var unknown = Enumerable.Range(0, 5).Select(i => (i, -i)).ToList();
        string uw = AIStockWords.UnknownChestsWords(unknown), u3 = AIStockWords.UnknownChestsWords(unknown.GetRange(0, 3));
        Check(uw == "안을 모르는 상자 5개((0,0) · (1,-1) · (2,-2) 외 2개) — where로 그 상자를 집으면 가서 열어 봄"
              && u3 == "안을 모르는 상자 3개((0,0) · (1,-1) · (2,-2)) — where로 그 상자를 집으면 가서 열어 봄",
            $"NC7 unknown chests: {AIStockScope.UnseenShown} places, the rest counted; the errand's condition said: {uw}");
    }
}
