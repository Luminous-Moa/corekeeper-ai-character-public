// NC — the words that reach the upper LLM (and the decision model) are never cut inside: the scripts' left-out tables, the named
// chest's blocked words, the life reports and the failure groups say a long reason whole (NC1); a walk's no-way words over their
// size leave the farthest blocks out whole and count them (NC2); over a budget team.members and the expedition's last result leave
// whole words out and say so (NC3); the decision model's held switch line names the choice by its value in the request (NC4); the
// rest that reaches the upper LLM leaves whole items out and counts them (NC5); the stall sentence's targets and left-out
// candidates are items of their own in the re-plan facts (NC6); the ways that lost their cut have budgets that leave whole items out (NC7).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class NoCutTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "NC " + what);

    static bool HasCallWithFirstArg(SyntaxNode root, string target, string firstArg)
        => root.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>()
            .Any(inv => RoslynRules.MatchesCall(inv, target)
                && inv.ArgumentList.Arguments.Count > 0
                && RoslynRules.Compact(inv.ArgumentList.Arguments[0].Expression) == firstArg);

    public static void Run()
    {
        ScriptsWhole(); ReportsWhole(); Wiring(); NoWayKinds(); MembersBudget(); ResultBudget(); ChoiceHeads(); RestWhole(); StallWhole(); Budgets();
    }

    // NC6: compare the complete facts shown to the planner and the values used for deduplication.
    static void StallWhole()
    {
        var targetList = Enumerable.Range(0, 16).Select(i => $"기억한 광석 ({i},{i}): 도구 부족 벽 {i + 40}개 — 그 둘레를 파거나 더 센 곡괭이를 쥐면 다시 고름").ToArray();
        var skipList = Enumerable.Range(0, 4).Select(i => $"출구 ({i},-{i}): 길 없음(막는 것: 벽) — 물 3칸; 도구 부족 벽 {i + 2}개 — 그 둘레가 바뀌거나 더 센 곡괭이를 쥐면 다시 고름").ToArray();
        string gather = "살펴본 것: 보이는 CopperOre 0곳, 기억한 CopperOre 12곳(모두 갈 수 없음), 탐험할 새 구역 없음(걷기·파기·기억한 탐색 끝 모두)";
        GoalBlockedFact Inventory(string fact, string prep) => new GoalBlockedFact(GoalBlockedKind.Inventory,
            gatherFacts: fact, prepNote: prep, blockedTargets: targetList, skippedCandidates: skipList);
        var inventory = Inventory(gather, "준비: 없음");
        string full = AIReportObs.RenderGoalBlocked(inventory);
        Check(full == AIStallText.NoProgressHead + " " + gather + " 준비: 없음 " + string.Join(" / ", targetList)
              + AIStallText.SkippedLabel + string.Join("; ", skipList)
              && GoalBlockedFact.ValueEquals(inventory, Inventory(gather, "준비: 없음"))
              && !GoalBlockedFact.ValueEquals(inventory, Inventory(gather + " 변경", "준비: 없음"))
              && !GoalBlockedFact.ValueEquals(inventory, Inventory(gather, "준비: 곡괭이")),
            "NC6 gather and preparation: complete target and skip lists, every change visible");
        var domain = new GoalBlockedFact(GoalBlockedKind.FeatureStall, domainNote: Long);
        var frontier = new GoalBlockedFact(GoalBlockedKind.Explore, exploreFrontier: Long);
        Check(AIReportObs.RenderGoalBlocked(domain) == Long && AIReportObs.RenderGoalBlocked(frontier) == "새 탐색 후보 없음. " + Long
              && !GoalBlockedFact.ValueEquals(domain, new GoalBlockedFact(GoalBlockedKind.FeatureStall, domainNote: Long + "2"))
              && !GoalBlockedFact.ValueEquals(frontier, new GoalBlockedFact(GoalBlockedKind.Explore, exploreFrontier: Long + "2")),
            "NC6 domain and frontier: long reasons render whole and changed observations remain distinct");
        var goals = RoslynRules.Parse("AIGoals.cs");
        var obsCore = RoslynRules.Parse("Core/AIReportObs.cs");
        Check(RoslynRules.HasMemberAccess(obsCore, "AIStallText.NoProgressHead")
              && RoslynRules.HasMemberAccess(obsCore, "AIStallText.SkippedLabel")
              && RoslynRules.HasMemberAccess(goals, "facts.GatherFacts")
              && RoslynRules.HasMemberAccess(goals, "facts.SkippedCandidates"),
            "NC6 AST wiring: GoalBlockedFact rendering uses AIStallText constants and AIGoals passes GatherFacts/SkippedCandidates");
    }

    // NC5: retain whole failure groups and drop complete plot entries when the farm report exceeds its budget.
    static void RestWhole()
    {
        var tf = new TileFailures("일굴 칸");
        for (int i = 0; i < 4; i++) tf.Add(i, 0, "가지 못함: 길 없음", Long + " " + i, null, null, "k" + i, "벽");
        string tt = tf.Text();
        Check(tt.Length <= TileFailures.MaxChars && !tt.Contains("…") && tt.Contains(": " + TileFailures.DetailOut) && !tt.Contains(Long.Substring(0, 40)),
            "NC5 farm tiles' words: a detail over the size goes whole, said as '(세부 생략)', nothing cut: " + tt);
        var b = new FailureReportBuffer();
        for (int i = 0; i < 5; i++) b.AddStructured("skill" + i, "key#", Long + " #", Long + " " + i, new[] { "key" + i }, "", i);
        var failures = b.PeekAll();
        Check(failures.Count == 5 && failures.All(f => f.Reason.StartsWith(Long) && !f.Reason.Contains("…")),
            "NC5 all five failure groups keep their complete reasons");
        var plots = new System.Collections.Generic.List<(Unity.Mathematics.int2, string)>();
        for (int i = 0; i < 6; i++) plots.Add((new Unity.Mathematics.int2(10 + i, -5), $"캐기 실패(곡괭이 없음, {i + 1}번째 시도에서 뿌리 체력이 줄지 않음)"));
        string left = FarmRootWords.Left(plots), one = FarmRootWords.Left(plots.GetRange(0, 1));
        Check(!left.Contains("…") && System.Text.RegularExpressions.Regex.IsMatch(left, @"^, 큰 뿌리 덮인 밭 칸 \(10,-5\) 캐기 실패\(곡괭이 없음, 1번째 시도에서 뿌리 체력이 줄지 않음\).* 외 \d칸 — 이 단계 셈에서 뺌$")
              && one == ", 큰 뿌리 덮인 밭 칸 (10,-5) 캐기 실패(곡괭이 없음, 1번째 시도에서 뿌리 체력이 줄지 않음) — 이 단계 셈에서 뺌",
            "NC5 covered plots: over the size the last plots go whole, counted: " + left);
    }

    static void ChoiceHeads()
    {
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
            ("inventory", "inventory:equip:10:40", "equip", "equip", "CopperSword", "", false, 0, 0, "장착 CopperSword"),
            ("inventory", "inventory:sort_bag:0.0:0", "sort_bag", "sort_bag", "", "", false, 0, 0, "가방 정렬"),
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
            if (leftHead != p.want) mismatches.Add($"{p.kind}: left='{leftHead}' want='{p.want}'");
        }
        var candsRoot = RoslynRules.Parse("AIBrain.Candidates.cs");
        var brainRoot = RoslynRules.Parse("AIBrain.cs");
        Check(mismatches.Count == 0 && RoslynRules.FindMethod(brainRoot, "HeadFields", "AIBrain", 3) != null
              && RoslynRules.HasCall(candsRoot, "HeadFields")
              && RoslynRules.HasCall(RoslynRules.Parse("AIWayLayer.Choices.cs"), "AIChoiceHead.Short"),
            $"NC4 failure memory names each retained target from its structural fields ({string.Join("; ", mismatches)})");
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
        var t = AIShareBoard.FitTeamFacts(Ms(4), null, null, null, out var tm);
        string json = AIShareBoard.RenderTeamJson(t, x => x);
        var tDropped = new List<string>(t.Dropped);
        bool whole = true, said = true, marked = true;
        var fields = new[] { "waiting", "now", "goal" };
        for (int i = 0; i < t.Members.Count; i++)
        {
            var m = t.Members[i];
            whole &= (m.Goal == "" || m.Goal == goal) && (m.Now == "" || m.Now == now) && (m.Waiting == "" || m.Waiting == wait) && m.Where == "기지 3칸" && m.Name == "M" + i;
            said &= (m.Goal != "") != tDropped.Contains("members.goal:" + m.Name) && (m.Now != "") != tDropped.Contains("members.now:" + m.Name) && (m.Waiting != "") != tDropped.Contains("members.waiting:" + m.Name);
            string om = string.Join(",", new[] { m.Goal == "" ? "goal" : null, m.Now == "" ? "now" : null, m.Waiting == "" ? "waiting" : null }.Where(x => x != null));
            var own = System.Text.RegularExpressions.Regex.Match(json, "[{]\"name\":\"" + m.Name + "\"[^}]*[}]").Value;
            marked &= om == "" ? !own.Contains("omitted") : own.EndsWith(",\"where\":\"기지 3칸\",\"omitted\":\"" + om + "\"}");
        }
        // field by field: a later field only after every member lost the earlier one; within a field from the last member
        bool order = true; int last = -1, lastIdx = 99;
        var tMembers = new List<BoardMember>(t.Members);
        foreach (var d in tDropped)
        {
            int f = Array.IndexOf(fields, d.Substring(8, d.IndexOf(':') - 8)), idx = int.Parse(d.Substring(d.IndexOf(":M") + 2));
            if (f < last || f == last && idx >= lastIdx) order = false;
            if (f > last && last >= 0) order &= tMembers.TrueForAll(x => x.Omitted.Contains(fields[last]));
            last = f; lastIdx = idx;
        }
        Check(t.Members.Count == 4 && tm.MembersChars <= AIShareBoard.MembersBudget && t.Dropped.Count > 4
              && string.Join(",", t.Dropped.Take(5)) == "members.waiting:M3,members.waiting:M2,members.waiting:M1,members.waiting:M0,members.now:M3"
              && whole && said && order && marked && t.Members[0].Goal == goal && !json.Contains("…") && json.Contains("{\"name\":\"M3\",\"goal\":\"" + goal + "\",\"where\":\"기지 3칸\",\"omitted\":\"now,waiting\"}"),
            $"NC3 team.members over {AIShareBoard.MembersBudget}: every member's waiting first, then now from the last member ({string.Join(",", t.Dropped)}), each member saying what it left out, names and where stay, nothing cut ({tm.MembersChars} chars): {json}");
        var two = AIShareBoard.FitTeamFacts(Ms(2), null, null, null, out var twoM);
        Check(two.Dropped.Count == 0 && new List<BoardMember>(two.Members).TrueForAll(m => m.Goal == goal && m.Now == now && m.Waiting == wait) && !AIShareBoard.RenderTeamJson(two, x => x).Contains("omitted"),
            $"NC3 team.members within the budget ({twoM.MembersChars}): every member's words whole, no 'omitted'");
        var wb = RoslynRules.Parse("AIShare.WorldBoard.cs");
        Check(RoslynRules.HasMemberAccess(wb, "m.Omitted") && RoslynRules.HasStringLiteral(wb, "now"),
            "NC3 AST wiring: a member whose now was left out keeps its doing in visible_players");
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
        Check(!RoslynRules.HasIdentifier(RoslynRules.Parse("Core/AIExpeditionRules.cs"), "AITextCut")
              && !RoslynRules.HasStringLiteral(RoslynRules.Parse("Core/AIShareBoard.cs"), "…")
              && !File.Exists(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AITextCut.cs")),
            "NC3 AST wiring: no character cut in expedition rules or team.members, and AITextCut is removed");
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
        var facts = new CraftFacts { Step = GoalKind.Store, StepKey = "store", Hp = 100, MaxHp = 100, Hunger = 80,
            ErrandFailed = true, ChestNoWay = true, ChestFailure = ChestBlock.FromErrand(ErrandFailKind.WalkBlocked,
                AIStockWords.TriedChestWords(-73, 31, "Wood", true, Long, ErrandFailKind.WalkBlocked)) };
        var named = new CraftScriptState(1).Decide(new List<CraftRow>(), facts, CraftScriptParams.Default);
        Check(named.Blocked && named.BlockedWhy.Contains(Long), "NC1 scripts: the named chest's blocked words keep the last errand's failure whole");
    }

    // NC1 reports: life_observation's reason, recent_failures' group reason and the life list's repeated-failure words whole
    static void ReportsWhole()
    {
        string life = AIReportObs.RenderLifeResult(new LifeResultFact("farm", "hoe", true, 1, 1, 0, 0, 1, "changed_tiles", AIReportObs.ClassifyLifeOutcome(true, 0, 1, false, Long), Long));
        string part = AIReportObs.RenderLifeResult(new LifeResultFact("farm", "hoe", true, 2, 2, 0, 0, 2, "changed_tiles", AIReportObs.ClassifyLifeOutcome(false, 0, 2, true, "일부 실패: " + Long), "일부 실패: " + Long));
        var b = new FailureReportBuffer(); b.AddStructured("상자 열기", "chest:#,#", Long, Long, new[] { "(-73,31)" }, "goal", 1f);
        var groups = b.Take(out _, out _);
        string summary = FailureReasonFact.Fixed(Long).Head;
        Check(life.EndsWith(" · 실패 이유: " + Long, StringComparison.Ordinal) && part.EndsWith(" · 일부 미완료 사유: 일부 실패: " + Long, StringComparison.Ordinal) && groups.Count == 1 && groups[0].Reason == Long && summary == Long,
            $"NC1 reports: life_observation, recent_failures and the failure summary say a {Long.Length}-char reason whole");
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
                f.Blocks.Add((kinds[i], i == 0 ? "WallDirtBlock" : "", $"보이는 것 {i}번, 체력 135, 지금 맨손으로 약 {i + 3}번 쳐야 부서짐", new System.Collections.Generic.List<(int x, int y)> { (13, i), (13, i + 10), (14, i) }));
            return f;
        }
        var many = F(9);
        string text = many.Text(), reason = many.Reason("길 없음"), shortText = many.ShortText(), tight = many.Text(80);
        string all = text + reason + shortText + tight;
        bool counted = System.Text.RegularExpressions.Regex.IsMatch(text, @" 외 \d+종$") && System.Text.RegularExpressions.Regex.IsMatch(shortText, @" 외 \d+종, 찾기 400칸에서 멈춤$");
        Check(!all.Contains("…") && counted && text.Length <= 360 && shortText.Length <= 200 && text.Contains("찾기를 400칸에서 멈춤") && text.Contains("벽 WallDirtBlock(보이는 것 0번, 체력 135, 지금 맨손으로 약 3번 쳐야 부서짐)")
              && reason.StartsWith("길 없음(막는 것: 벽·물·아직 못 본 땅 등) — 내가 보거나") && tight.Contains("벽 WallDirtBlock(보이는 것 0번") && tight.EndsWith(" 외 8종"),
            $"NC2 no-way words: nine blocks over the size — the nearest whole, the rest counted, nothing cut ({text.Length}/360, {shortText.Length}/200; one block at least when even that is over: {tight.Length}): {text} | {shortText}");
        var few = F(2);
        Check(few.Text().Contains("벽 WallDirtBlock 3칸 (13,0) (13,10) (14,0)(보이는 것 0번") && !few.Text().Contains(" 외 ") && !few.ShortText().Contains(" 외 "),
            "NC2 no-way words: within the size every block with its tiles: " + few.Text());
        Check(!RoslynRules.HasIdentifier(RoslynRules.Parse("Core/AINoWay.cs"), "AITextCut"), "NC2 AST wiring: the no-way words use no AITextCut");
    }

    // NC1 AST wiring: NoteEnd receives s.FailHead; upward asks and leave-outs pass whole reasons without Cut/Trim
    static void Wiring()
    {
        var gs = RoslynRules.Parse("AIBrain.GatherScript.cs");
        var cs = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var ms = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var sp = RoslynRules.Parse("AIBrain.StepPick.cs");
        var life = RoslynRules.Parse("AILife.cs");
        var farm = RoslynRules.Parse("AIFarm.Skills.cs");
        var gather = RoslynRules.Parse("Core/AIGatherScript.cs");
        var craft = RoslynRules.Parse("Core/AICraftScript.cs");
        var report = RoslynRules.Parse("Core/AIFailureReport.cs");

        var replanEv = RoslynRules.Parse("Core/AIReportEvents.Replan.cs");
        bool gsNoteEnd = gs.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Any(inv => RoslynRules.MatchesCall(inv, "run.St.NoteEnd") && RoslynRules.HasMemberAccess(inv.ArgumentList, "s.FailHead"));
        bool csNoteEnd = cs.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Any(inv => RoslynRules.MatchesCall(inv, "NoteEnd") && RoslynRules.HasMemberAccess(inv.ArgumentList, "s.FailHead"));
        Check(gsNoteEnd && csNoteEnd
              && RoslynRules.HasCall(gs, "AIStallText.SplitTargets") && RoslynRules.HasCall(ms, "AIStallText.Targets") && RoslynRules.HasCall(replanEv, "AIStallText.Targets")
              && RoslynRules.HasAssignmentTo(ms, "f.BlindNote")
              && RoslynRules.HasStringLiteral(sp, "고른 뒤 다시 보니 못 함: ")
              && !HasCallWithFirstArg(gather, "Cut", "reason") && !HasCallWithFirstArg(craft, "Cut", "reason")
              && !RoslynRules.HasIdentifier(craft, "NamedNoteChars") && !RoslynRules.HasStringLiteral(craft, "을(를) 잠시 뺌")
              && RoslynRules.HasCall(life, "AIFailureText.CleanReason") && RoslynRules.HasCall(farm, "AIFailureText.CleanReason")
              && !RoslynRules.HasIdentifier(report, "ReasonChars") && !HasCallWithFirstArg(report, "TrimReason", "_head"),
            "NC1 AST wiring: NoteEnd gets s.FailHead; AIStallText.Targets / BlindNote / CleanReason wired; no reason cut in gather/craft/life/farm/failure report");
        bool noTrimInEvents = !cs.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(inv => RoslynRules.MatchesCall(inv, "AIPlanner.UnusedTakeEnded")
                || RoslynRules.MatchesCall(inv, "EventRecord.StorageDepositWaitFailed"))
            .Any(inv => RoslynRules.HasCall(inv.ArgumentList, "Trim"));
        Check(RoslynRules.HasCall(cs, "EventRecord.StorageDepositWaitFailed")
              && RoslynRules.HasCall(cs, "AIPlanner.UnusedTakeEnded")
              && !RoslynRules.HasMemberAccess(cs, "AISmeltRules.TakeEmptyHead")
              && noTrimInEvents && !HasCallWithFirstArg(cs, "Trim", "emptyText"),
            "NC1 AST wiring: idle deposit / unused take ends and empty take blocked words pass reasons whole without Trim or TakeEmptyHead");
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
        for (int i = 0; i < 12; i++) b.AddStructured("skill" + i, "key#", Long + " #", Long + " " + i, new[] { "key" + i }, "", 100 + i);
        var groups = b.Take(out int mg, out int mc);
        string json = FailureReportBuffer.ToReportJson(groups, mg, mc, 200, x => x);
        int kept = System.Text.RegularExpressions.Regex.Matches(json, "\"reason\":").Count;
        bool newest = json.Contains(Long + " 11\""), oldestGone = !json.Contains(Long + " 0\"");
        var small = new FailureReportBuffer(); for (int i = 0; i < 12; i++) small.AddStructured("skill" + i, "key#", "길 없음 #", "길 없음 " + i, new[] { "key" + i }, "", 100 + i);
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
