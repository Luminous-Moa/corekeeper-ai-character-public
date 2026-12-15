// CW: the current continue row, delayed choice summary, and C2b structural invariants.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

public static class ContinueWarningTests
{
    static readonly Regex LogKeyRx = new Regex(@"(?:^|[\s(,;])[A-Za-z_][\w-]*=", RegexOptions.Compiled);
    static readonly Regex LogFlagRx = new Regex(@"\b[A-Z][A-Z-]{2,}\b", RegexOptions.Compiled);

    static bool LineIsSafe(string s)
        => s != null
            && !LogKeyRx.IsMatch(s)
            && !LogFlagRx.IsMatch(s)
            && s.IndexOf(']') < 0 && s.IndexOf('[') < 0
            && s.IndexOf('\r') < 0 && s.IndexOf('\n') < 0;

    static int CoordCount(string s, int x, int y)
    {
        string needle = $"({x},{y})";
        int n = 0, at = 0;
        while ((at = s.IndexOf(needle, at, StringComparison.Ordinal)) >= 0) { n++; at += needle.Length; }
        return n;
    }

    public static void Run()
    {
        string cands = Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Candidates.cs"));
        Program.Check(!cands.Contains("— 답이 오기 전에 끝남: 이 '계속하기'를 고르면") && !cands.Contains("AIContinueText."),
            "Candidates.cs: ends-first continue warning is not emitted");
        // the continue row carries its structure only (the running action's key and run): its shown line names that action
        Program.Check(cands.Contains("lCont.Add(new AICandidate { kind = \"continue\", key = key, run = w.I(AIWorldKeys.Common.SkillRun), progress = w.S(AIWorldKeys.Common.RunKey) != key || w.B(AIWorldKeys.Common.RunProgress) });"),
            "Candidates.cs: the continue row is the running action's key, run and progress");
        Program.Check(AIChoiceHead.Summary("continue", "mine:3,4", "", "", "", false, 0, 0) == "계속하기 캐기 칸 (3,4)"
            && AIChoiceHead.Summary("continue", "craft:CopperBar:v0", "", "", "", false, 0, 0) == "계속하기 제작 CopperBar"
            && AIChoiceHead.Summary("continue", "", "", "", "", false, 0, 0) == "계속하기",
            "Summary: a continue is shown as '계속하기' and the action its key names");
        Program.Check(RoslynRules.HasCall(RoslynRules.Parse("AIBrain.StepPick.cs"), "Summary")
            && RoslynRules.HasCall(RoslynRules.Parse("AIBrain.SalvTake.cs"), "Summary")
            && !RoslynRules.HasCall(RoslynRules.Parse("AIBrain.StepPick.cs"), "AIContinueText.ForShow"),
            "Step and salvage picks use the shared short line");
        // a halted run and a run waiting for its exit offer no "continue"
        string asm = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AICandidateAssembler.cs"));
        string win = Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Window.cs"));
        Program.Check(cands.Contains("if (w.B(AIWorldKeys.Common.SkillTravelHalted)) return;")
            && cands.Contains("if (w.B(AIWorldKeys.Common.SkillTravelWaitExit)) return;") && !asm.Contains("StandingHead")
            && win.Contains("RunningSkill() is TravelSkill t && t.WaitingForExit") && win.Contains("RunningSkill() is TravelSkill t && t.Halted"),
            "Candidates: a halted run and a run waiting for its exit offer no continue");

        SummaryTableAndSafety();
        ToolShortAndExpeditionRules();
        InventoryMoveLabelPreserved();
    }

    static void SummaryTableAndSafety()
    {
        var cases = new (string kind, string key, string mode, string item, string label, bool hasTile, int tx, int ty, string expect)[]
        {
            ("mine", "mine:3,4", "", "CopperOre", "", true, 3, 4, "캐기 칸 CopperOre (3,4)"),
            ("break", "break:7", "", "Wood", "큰 뿌리", true, 5, 6, "부수기 큰 뿌리 (5,6)"),
            ("root", "root:2,9", "", "Wood", "", true, 2, 9, "뿌리 캐기 Wood (2,9)"),
            ("pickup", "pickup:1,2", "", "TinOre", "", true, 1, 2, "줍기 TinOre (1,2)"),
            ("gather_group", "gather:mine:1,1|mine:1,2", "", "CopperOre", "", true, 1, 1, "묶음 채집 CopperOre (1,1)"),
            ("dig", "dig:10,-3", "", "", "기억한 광석 CopperOre", true, 10, -3, "파기 칸 기억한 광석 CopperOre (10,-3)"),
            ("explore", "travel:area:1:5,0", "", "", "", true, 5, 0, "탐험 출구 (5,0)"),
            ("craft", "craft:Torch:v0", "", "Torch", "", false, 0, 0, "제작 Torch"),
            ("smelt", "smelt:put:CopperBar", "put", "CopperBar", "", false, 0, 0, "가공 넣기 CopperBar"),
            ("cook", "cook:take:Soup", "take", "Soup", "", false, 0, 0, "요리 꺼내기 Soup"),
            ("farm", "farm:plant:1,2", "plant", "HeartBerrySeed", "", true, 1, 2, "심기 HeartBerrySeed (1,2)"),
            ("maintain", "maintain:repair:1", "repair", "CopperPick", "", false, 0, 0, "수리 CopperPick"),
            ("inventory", "inventory:errand_take:3,4:5:0:1:2", "errand_take", "Wood", "", false, 0, 0, "상자 꺼내기 Wood (3,4)"),
            ("eat", "eat:Berry", "", "Berry", "", false, 0, 0, "먹기 Berry"),
            ("attack", "attack:9", "", "", "Slime", true, 4, 5, "공격 Slime"),
            ("retreat", "retreat:0,0", "", "", "", true, 0, 0, "물러나기"),
            ("away", "away:near:2,3", "near", "", "", true, 2, 3, "거리 벌리기"),
            ("follow", "follow:1", "", "", "Host", true, 7, 8, "따라가기 Host"),
            ("doorclose", "doorclose:2,3", "", "", "", true, 2, 3, "문 닫기 (2,3)"),
            ("sleep", "sleep:1", "", "", "", true, 1, 1, "잠자기 (1,1)"),
            ("wait", "wait", "", "", "", false, 0, 0, "기다리기"),
            ("stop_action", "control:stop:1", "", "", "", false, 0, 0, "멈추기"),
            ("continue", "mine:3,4", "", "", "", false, 0, 0, "계속하기 캐기 칸 (3,4)"),
            ("continue", "", "", "", "", false, 0, 0, "계속하기"),
            ("unknown_kind", "unknown_kind:foo", "", "", "", false, 0, 0, "대상"),
            ("unknown_kind", "unknown_kind:Foo", "", "", "", true, 1, 2, "대상 Foo (1,2)"),
            ("", "", "", "", "", false, 0, 0, "대상"),
        };

        bool tableOk = true, safeOk = true, noDupOk = true;
        string firstFail = "";
        foreach (var c in cases)
        {
            string got = AIChoiceHead.Summary(c.kind, c.key, c.mode, c.item, c.label, c.hasTile, c.tx, c.ty);
            if (got != c.expect) { tableOk = false; if (firstFail == "") firstFail = $"{c.kind}/{c.key}: got '{got}' want '{c.expect}'"; }
            if (!LineIsSafe(got)) { safeOk = false; if (firstFail == "") firstFail = $"unsafe '{got}'"; }
            if (c.hasTile && CoordCount(got, c.tx, c.ty) > 1) { noDupOk = false; if (firstFail == "") firstFail = $"dup coord '{got}'"; }
        }
        // Label already containing (tx,ty) must not duplicate the coordinate.
        string withCoord = AIChoiceHead.Summary("dig", "dig:3,4", "", "", "보이는 채집 대상 CopperOre (3,4)", true, 3, 4);
        if (CoordCount(withCoord, 3, 4) != 1) { noDupOk = false; if (firstFail == "") firstFail = $"dup label coord '{withCoord}'"; }

        // Adversarial inputs: key=value, ALL-CAPS flag words, brackets, line breaks.
        string[] dirty =
        {
            AIChoiceHead.Summary("dig", "dig:1,2", "", "", "BLOCKED key=val [tag]\nAPPLY\rTOOL-SHORT", true, 1, 2),
            AIChoiceHead.Summary("continue", "mine:3,4", "", "", "", false, 0, 0),
            AIChoiceHead.Summary("custom", "custom:FOO-BAR=123]x\ny", "", "", "", false, 0, 0),
            AIChoiceHead.Summary("attack", "attack:1", "", "", "BOSS-HP=999 [RED] DONE", false, 0, 0),
        };
        foreach (string s in dirty)
            if (!LineIsSafe(s)) { safeOk = false; if (firstFail == "") firstFail = $"dirty unsafe '{s}'"; }

        Program.Check(tableOk, "Summary table: verb, item, coordinate, unnamed kind, and continue match (" + (tableOk ? cases.Length + " kinds" : firstFail) + ")");
        Program.Check(safeOk, "Summary safety: no key=, no uppercase flag word, no brackets, no line break" + (safeOk ? "" : " (" + firstFail + ")"));
        Program.Check(noDupOk, "Summary coords: tile coordinate is never appended twice" + (noDupOk ? "" : " (" + firstFail + ")"));
    }

    static void ToolShortAndExpeditionRules()
    {
        // StructLabel and LeftOutToolShort structure + text parity.
        string shortLbl = ExpeditionQuery.StructLabel("CopperOre", 3, 4, true);
        string plainLbl = ExpeditionQuery.StructLabel("CopperOre", 3, 4, false);
        Program.Check(shortLbl == "CopperOre (3,4) 도구 부족" && AIOutcomes.ToolShortText(shortLbl)
            && plainLbl == "CopperOre (3,4)" && !AIOutcomes.ToolShortText(plainLbl),
            "ExpeditionQuery.StructLabel: empty-label gather target carries item, tile, and tool-short wording when short");

        var qShort = new ExpeditionQuery("ai", "w", 1);
        qShort.Add("mine:3,4", "gather", "CopperOre", 3, 4, shortLbl, null, "wall", null, toolShort: true);
        qShort.LeftOut = new List<(ExpeditionTarget, string)> { (qShort.Find("mine:3,4"), shortLbl) };
        var qPlain = new ExpeditionQuery("ai", "w", 1);
        qPlain.Add("mine:3,4", "gather", "CopperOre", 3, 4, plainLbl, null, "wall", null, toolShort: false);
        qPlain.LeftOut = new List<(ExpeditionTarget, string)> { (qPlain.Find("mine:3,4"), plainLbl) };
        Program.Check(qShort.LeftOutToolShort && !qPlain.LeftOutToolShort,
            "ExpeditionQuery.LeftOutToolShort: true only when a left-out goal target carries toolShort");

        // GoalWays prefix preservation for visible gather targets and remembered ores (branch="travel" reads LabelItem).
        var qPref = new ExpeditionQuery("ai", "w", 1);
        qPref.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목", ["IronOre"] = "목표 품목" });
        qPref.Add("dig:1,2", "travel", "dig", 1, 2, "보이는 채집 대상 CopperOre (1,2)");
        qPref.Add("dig:5,6", "travel", "dig", 5, 6, "기억한 광석 IronOre (5,6)");
        qPref.Add("dig:9,9", "travel", "dig", 9, 9, "보이는 벽 CopperOre (9,9)");
        var ways = qPref.GoalWays("travel");
        Program.Check(ExpeditionQuery.LabelItem("보이는 채집 대상 CopperOre (1,2)") == "CopperOre"
            && ExpeditionQuery.LabelItem("기억한 광석 IronOre (5,6)") == "IronOre"
            && ExpeditionQuery.LabelItem("보이는 벽 CopperOre (9,9)") == null
            && ways.TryGetValue("CopperOre", out int cuWays) && cuWays == 1
            && ways.TryGetValue("IronOre", out int feWays) && feWays == 1,
            "ExpeditionQuery.GoalWays: visible gather and remembered ore label prefixes resolve their items identically");

        string cands = Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Candidates.cs"));
        string build = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Loop.Build.cs"));
        Program.Check(cands.Contains("AIExpedition.TargetLabelOf(candidate)")
            && cands.Contains("candidate.toolShort);")
            && cands.Contains("bool toolRebuild = BlocksWantToolRebuild(query, blocks);") && cands.Contains("if (toolRebuild)")
            && build.Contains("SetBlockNote(blocks, query.LeftOutToolShort || blocks.Exists(AIOutcomes.ToolShortText));")
            && build.Contains("return Goal.kind == GoalKind.Gather && ToolShortRule(_blockNote, S._blockToolShort, \"rebuild\") && !ToolShortRule(prevBlock, prevToolShort, \"rebuild-prev\") && !S._rebuildingForTool;"),
            "Candidates.cs / Loop.Build.cs: tool-short flag flows into query.Add, the one place that sets the block note, and its single pick-prep rebuild gate");
    }

    static void InventoryMoveLabelPreserved()
    {
        string inv = Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIInventory.cs"));
        string win = Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Window.cs"));
        Program.Check(!inv.Contains("desc = m.label")
            && inv.Contains("Facts.Add(_move.label);")
            && inv.Contains("string whole = $\"{_move.mode} 칸 전체 교환 관측: {_move.label}\";")
            && inv.Contains("string done = $\"양 슬롯 교환 관측: {_move.label}\";")
            && inv.Contains(": _move?.label ?? \"선택 없음\";")
            && inv.Contains("label = label + $\", 이전 {Text(b)} → 출발 칸\"")
            && win.Contains("cur.Progress(c.Server, c.Player)"),
            "AIInventoryMove.label: Start facts, swap completion, Progress, and Window readers remain intact while Candidate omits desc");
    }
}
