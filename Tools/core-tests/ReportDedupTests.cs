// 보고 중복 통합 1단계 (2026-11-29): the failed tiles as structure (TileFailures), the life words (AILifeWords), the no-way facts
// (AINoWay), the reports a list keeps until sent together (PendingReports), and the blocked craft words.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class TileFailureTests
{
    const string Cause = "가지 못함: 길 없음", Key = "가지 못함: 길 없음[막힘]";
    public static void Run()
    {
        var a = new TileFailures("일굴 칸");
        string detail = "사이를 막는 것 벽 WallDirtBlock(보이는 벽, 체력 135, 지금 곡괭이로 약 3번 쳐야 부서짐: 한 번에 약 84 피해 중 벽이 39를 막음)";
        var blockA = new[] { (23, 7), (23, 8) }; var blockB = new[] { (23, 8), (23, 9) };
        int k = 0;
        foreach (var t in new[] { (21, 9), (20, 9), (20, 8), (19, 8), (19, 7), (19, 9) }) a.Add(t.Item1, t.Item2, Cause, detail, k % 2 == 0 ? (24, 8) : (24, 9), k++ % 2 == 0 ? blockA : blockB, Key, "벽");
        a.Add(21, 9, Cause, detail, (30, 30), new[] { (40, 40) }, Key, "물");   // the same tile again: nothing added
        string text = a.Text();
        Program.Check(a.Count == 6 && string.Join(" ", a.Tiles) == "(21,9) (20,9) (20,8) (19,8) (19,7) (19,9)"
            && text == "안 된 칸 6곳(일굴 칸 좌표) · 가지 못함: 길 없음(막는 것: 벽) — (21,9) (20,9) (20,8) (19,8) (19,7) (19,9): " + detail + "; 일굴 칸 옆 설 자리 쪽으로 가장 가까이 닿은 칸 (24,8) (24,9), 사이를 막는 칸 3곳: (23,7) (23,8) (23,9)"
            && text.Length <= TileFailures.MaxChars,
            "TF1 / I5. one cause once with what was met, every tile after it in order, a tile once, the detail once, and where it stood once (example tiles, not a box): " + text);
        var b = new TileFailures("일굴 칸");
        b.Add(1, 1, Cause, "다른 세부", (9, 9), new[] { (8, 8) }, Key, "작은 생물"); b.Add(-2, -2, Cause, "또 다른 세부", null, null, Key, "아직 못 본 땅");
        Program.Check(a.Shape == b.Shape && a.Shape == Key && b.Summary() == "가지 못함: 길 없음(막는 것: 작은 생물·아직 못 본 땅)",
            "TF2 / N1·I6. the key is the structure's (a critter or unseen ground does not part it), the words say what was met: " + a.Shape + " | " + b.Summary());
        var c = new TileFailures(); c.Add(1, 1, Cause, "x", null, null, "가지 못함: 길 없음[물]", "물");
        var d = new TileFailures(); d.Add(1, 1, "옆에 설 칸 없음");
        Program.Check(c.Shape != a.Shape && d.Shape != a.Shape, "TF3. water beside the reach, or another cause, is another reason");
        var e = new TileFailures("일굴 칸");
        e.Add(3, 4, "옆에 설 칸 없음"); e.Add(5, 6, "눌러도 칸 상태가 바뀌지 않음", "3번 누름(연달아 3번 변화 없음); 다음"); e.Add(5, 7, "눌러도 칸 상태가 바뀌지 않음", "3번 누름(연달아 3번 변화 없음); 다음");
        Program.Check(e.Text() == "안 된 칸 3곳(일굴 칸 좌표) · 옆에 설 칸 없음 — (3,4) · 눌러도 칸 상태가 바뀌지 않음 — (5,6) (5,7): 3번 누름(연달아 3번 변화 없음); 다음"
            && e.Summary() == "옆에 설 칸 없음 / 눌러도 칸 상태가 바뀌지 않음", "TF4. two causes, each once with its tiles; a '; ' inside a detail is only words (nothing splits them again): " + e.Text());
        var many = new TileFailures("일굴 칸");
        for (int i = 0; i < 40; i++) many.Add(100 + i, -100 - i, Cause, "세부 " + (i % 2), (90, -90), new[] { (95, -95 - i) }, Key, "벽");
        many.Add(0, 0, "옆에 설 칸 없음");
        string mt = many.Text();
        Program.Check(mt.Length <= TileFailures.MaxChars && Regex.IsMatch(mt, @"외 \d+곳") && mt.Contains("옆에 설 칸 없음") && mt.Contains("가장 가까이 닿은 칸 (90,-90)") && mt.Contains("사이를 막는 칸 40곳: (95,-95) (95,-96) (95,-97) 외 37칸") && !Regex.IsMatch(mt, @"\(\d+,-?\d*…"),
            "TF5. over the limit: every cause and its place still said, the rest counted as '외 n곳', a tile never cut: " + mt);
        Program.Check(a.Summary() == "가지 못함: 길 없음(막는 것: 벽)", "TF6. the causes in short for the repeated-failure event, with what was met");
        // the report buffer with the structure (#16: runs 36 and 37 of the same hoe step, six other tiles each)
        var r36 = new Facts(a); var second = new TileFailures("일굴 칸");
        foreach (var t in new[] { (22, 7), (22, 8), (22, 9), (21, 7), (21, 8), (20, 7) }) second.Add(t.Item1, t.Item2, Cause, "다른 세부", null, null, Key, "아직 못 본 땅");
        var r37 = new Facts(second);
        var buf = new FailureReportBuffer();
        buf.AddStructured("밭 일구기", "farm:hoe:#,#", r36.FailShape, "이번 실행: … · " + a.Text(), r36.FailTargets, "g", 1);
        buf.AddStructured("밭 일구기", "farm:hoe:#,#", r37.FailShape, "이번 실행: … · " + second.Text(), r37.FailTargets, "g", 2);
        var g = buf.Take(out _, out _);
        Program.Check(g.Count == 1 && g[0].Count == 2 && g[0].Targets.Count == AIFailureText.MaxTargets && g[0].ExtraTargets == 9,
            $"TF7. two runs failing on other tiles behind other kinds of land are one group (count 2), every tile a target (3 shown + {(g.Count > 0 ? g[0].ExtraTargets : -1)} more)");
        // I1: structured target priority — the work key's tile, else the reason's own target (never a walk's reached/blocking tile), else the raw key
        var plain = new FailureReportBuffer();
        var wk1 = FailureWorkKeyFact.AtTile("goto:#,#", 22, 9);
        var rf1 = WalkFailWords.Of("", "길 없음(막는 것: 벽) — 내가 보거나 지나간 칸으로는 (24,7)까지 갈 수 있고", "길 없음[막힘]", "길 없음(막는 것: 벽)").ToFailureFact("길 없음(막는 것: 벽) — 내가 보거나 지나간 칸으로는 (24,7)까지 갈 수 있고");
        var wk2 = FailureWorkKeyFact.Plain("chest");
        var rf2 = WalkFailWords.Of("상자로 가지 못함: ", "길 없음(막는 것: 벽) — (5,6)까지", "길 없음[막힘]", "길 없음(막는 것: 벽)").ToFailureFact("상자로 가지 못함: 길 없음(막는 것: 벽) — (5,6)까지");
        var wk3 = FailureWorkKeyFact.Plain("x");
        var rf3 = FailureReasonFact.Fixed("(3,4)에서 멈춤: 길 없음", "(#,#)에서 멈춤: 길 없음", "(3,4)");
        plain.AddStructured("걷기", wk1.NormalizedKey, rf1.Shape, rf1.Text, new[] { wk1.ResolveTarget(rf1.ReasonTarget) }, "", 1);
        plain.AddStructured("상자 열기", wk2.NormalizedKey, rf2.Shape, rf2.Text, new[] { wk2.ResolveTarget(rf2.ReasonTarget) }, "", 2);
        plain.AddStructured("걷기 2", wk3.NormalizedKey, rf3.Shape, rf3.Text, new[] { wk3.ResolveTarget(rf3.ReasonTarget) }, "", 3);
        var pg = plain.Take(out _, out _);
        string T(string skill) => pg.Find(q => q.Skill == skill)?.Targets.FirstOrDefault() ?? "none";
        Program.Check(T("걷기") == "(22,9)" && T("상자 열기") == "chest" && T("걷기 2") == "(3,4)",
            $"TF8 / I1. the target is the key's tile ({T("걷기")}), never a tile of the walk's facts ({T("상자 열기")}); a reason's own tile still counts ({T("걷기 2")})");
    }
    sealed class Facts : IFailureFacts
    {
        readonly TileFailures _f;
        public Facts(TileFailures f) { _f = f; }
        public string FailShape => "밭 일구기|" + _f.Shape;
        public IReadOnlyList<string> FailTargets => _f.Tiles;
        public string FailDetail => _f.Text();
        public string FailSummary => _f.Summary();
        public bool PartlyFailed => _f.Count > 0;
    }
}

public static class ReportDedupTests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static readonly Regex Latin = new Regex("[A-Za-z]");
    public static void Run()
    {
        Words();
        NoWay();
        WalkKeys();
        ErrandKeys();
        RingScene();
        Trims();
        Pending();
        Craft();
        Wiring();
    }

    static void Words()
    {
        var bad = AILifeWords.Modes.Where(m => Latin.IsMatch(AILifeWords.Mode(m.branch, m.mode))).Select(m => m.branch + "/" + m.mode).ToList();
        bad.AddRange(new[] { "farm", "cook", "craft", "inventory", "maintenance", "rest" }.Where(b => Latin.IsMatch(AILifeWords.Branch(b))));
        bad.AddRange(AILifeWords.Stages.Where(s => Latin.IsMatch(AILifeWords.Stage(s.code))).Select(s => s.code));
        Program.Check(bad.Count == 0, "LW1. every known branch, mode and result stage is said in the game's words (no English key): " + string.Join(", ", bad));
        Program.Check(AILifeWords.Mode("farm", "dance") == "dance" && AILifeWords.Branch("x") == "x" && AILifeWords.Stage("제작 요청 접수; 결과 미확인") == "제작 요청 접수; 결과 미확인" && AILifeWords.Stage("new_code") == "new_code",
            "LW2. a value the table does not know is said as it is (never blank); a stage already in Korean passes");
        Program.Check(AILifeWords.Where("rect:22,9,19,7") == "(19,7)~(22,9) 범위" && AILifeWords.Where("tile:-3,4") == "(-3,4) 칸" && AILifeWords.Where("farm") == "내 밭" && AILifeWords.Where("chest:1,2") == "chest:1,2" && AILifeWords.Where("station:CopperWorkbench@4,-7") == "station:CopperWorkbench@4,-7",
            "LW3. the place selectors in words; identifiers (chest, station) as they are");
        Program.Check(AILifeWords.Path("", "", "", "", "", -1) == "맨 위(갈래 고르기 전)" && AILifeWords.Path("farm", "hoe", "", "", "rect:19,7,22,9", -1) == "농사 > 일구기 > (19,7)~(22,9) 범위"
            && AILifeWords.Run("밭 일구기", "farm", "hoe", "", "rect:19,7,22,9") == "'밭 일구기'(농사 · 일구기 · (19,7)~(22,9) 범위)", "LW4. the life list's place and a chosen execution in words");
        string r = AILifeWords.Result("farm", "hoe", true, 12, 6, 0, 0, 12, "changed_tiles");
        Program.Check(r == "농사 · 일구기 결과(칸 상태가 바뀐 것으로 셈): 목표 요청 12칸 / 이번 실행이 시도한 6칸 / 일이 된 것으로 확인한 0칸 / 가방에 받은 것 0개 / 목표에 남은 12칸"
            && AILifeWords.Result("farm", "water", false, 0, 2, 1, 0, 0, "changed_tiles").Contains("목표 밖의 따로 한 실행(목표 진척에 셈하지 않음)") && !AILifeWords.Result("farm", "water", false, 0, 2, 1, 0, 0, "").Contains("목표에 남은")
            && AILifeWords.Result("maintenance", "repair", true, 0, 1, 1, 0, 0, "미실행").Contains("목표에 정한 수 없음"), "LW5. the life result: the goal's request and remainder only for the goal's own run: " + r);
    }

    static NoWayFacts Diag((int x, int y) from, (int x, int y) goal, float tol, Func<(int x, int y), bool> open, Func<(int x, int y), (NoWayBlock, string, string)> what, int max = AINoWay.MaxCells)
        => AINoWay.Facts(AINoWay.Explore(from, goal, 0, open, 0f, max), goal, tol, open, t => what(t));

    static void NoWay()
    {
        // a pocket x 0..2, y -1..1; a wall column at x = 3, unseen ground past it; the goal (5,0)
        Func<(int x, int y), bool> open = t => t.x >= 0 && t.x <= 2 && Math.Abs(t.y) <= 1 || t == (5, 0);   // the goal tile itself walkable
        const string seenWall = "보이는 벽, 체력 135, 지금 곡괭이로 약 3번 쳐야 부서짐: 한 번에 약 84 피해 중 벽이 39를 막음";
        Func<(int x, int y), (NoWayBlock, string, string)> what = t => t.x == 3 ? (NoWayBlock.Wall, "WallDirtBlock", seenWall) : t.x < 0 ? (NoWayBlock.Water, "", "기억") : (NoWayBlock.Unseen, "", "");
        var f = Diag((0, 0), (5, 0), 0.45f, open, what);
        string text = f.Text(), reason = f.Reason("길 없음");
        Program.Check(!f.MapConnects && f.Closest == (2, 0) && f.Blocks.Count > 0 && f.Blocks[0].kind == NoWayBlock.Wall && f.Blocks[0].tiles[0] == (3, 0) && f.KindWords == "벽·아직 못 본 땅"
            && text.StartsWith("내가 보거나 지나간 칸으로는 (2,0)까지 갈 수 있고, 거기서 목적지 (5,0)까지 직선 3칸. 목적지 쪽을 막는 것: 벽 WallDirtBlock 3칸 (3,0)")
            && reason.StartsWith("길 없음(막는 것: 벽·아직 못 본 땅) — 내가 보거나") && f.KeyWords == "길 없음[막힘]",
            "NW1 / N1. the words name what was met (nearest first; the water behind the start is not on the goal's side); the key is apart: " + reason);
        Program.Check(reason.StartsWith("길 없음") && !AIOutcomes.ToolShortText(reason) && !reason.Contains("추정 피해") && !reason.Contains("벽 감소") && !reason.Contains(")))"),
            "NW2. the words keep the '길 없음' head the bridge's PATH_RE reads, never say '도구 부족', no inner words, no three brackets");
        var all = Diag((0, 0), (5, 0), 0.45f, t => Math.Abs(t.y) <= 1 && t.x >= -2 && t.x <= 8, what);
        all.Reason("길 없음");
        Program.Check(all.MapConnects && all.VisibleHead == "길 없음(내 지도로는 이어지지만 걸음은 막힘)" && !all.Text().Contains("칸 길찾기") && !all.Text().Contains("찾지 못함") && all.KeyWords == "길 없음[막힘]",
            "NW3 / 사소 8·S5. the map connects: said as it is (the head alone reads whole, the words do not repeat it), no try named that may not have run; its key the same as land's");
        var cap = Diag((0, 0), (500, 0), 0f, t => Math.Abs(t.y) <= 50, what, 100);
        Program.Check(cap.Capped && cap.Reached == 100 && cap.Text(90).Contains("찾기를 100칸에서 멈춤"), "NW4. the search's limit is said, and kept when the words are cut: " + cap.Text(90));
        var shut = Diag((0, 0), (3, 0), 0.45f, t => open(t) && t != (5, 0), what);
        Program.Check(!shut.GoalOpen && shut.Text().Contains("목적지 칸 (3,0) 자체가 벽"), "NW5. the goal tile itself blocked is said");
        var memory = Diag((0, 0), (5, 0), 0.45f, open, t => (NoWayBlock.Wall, "", "기억, 종류 모름"));
        var memory2 = Diag((0, 0), (6, 0), 0.45f, t => open(t) || t == (6, 0), t => (NoWayBlock.Wall, "", "기억, 종류 모름"));
        Program.Check(memory.ShortText() == "사이를 막는 것 벽(기억, 종류 모름)" && memory2.ShortText() == memory.ShortText(),
            "Q3 / NW6. a wall out of view: the fact only ('기억, 종류 모름'); the farm words leave the tiles to the cause's place: " + memory.ShortText());
        var un = AINoWay.Unread((1, 2), (3, 4));
        Program.Check(un.Text() == "걷기 지도로 까닭을 읽지 못함(진단 중 오류)" && un.Reason("길 없음").StartsWith("길 없음(걷기 지도로 까닭을 읽지 못함)") && un.Blocks.Count == 0, "NW7. a diagnosis that failed says so, no reach or block made up");
        // N1-a·c: the key's water kind only for water right beside the closest reached tile; a far water tile changes neither the key nor
        // makes the words list what is not there
        Func<(int x, int y), (NoWayBlock, string, string)> farWater = t => t == (3, 1) ? (NoWayBlock.Water, "", "기억") : t.x == 3 ? (NoWayBlock.Wall, "", "기억, 종류 모름") : (NoWayBlock.Unseen, "", "");
        var fw = Diag((0, 0), (5, 0), 0.45f, open, farWater); fw.Reason("길 없음");
        Func<(int x, int y), (NoWayBlock, string, string)> nearWater = t => t == (3, 0) ? (NoWayBlock.Water, "", "기억") : t.x == 3 ? (NoWayBlock.Wall, "", "기억, 종류 모름") : (NoWayBlock.Unseen, "", "");
        var nw = Diag((0, 0), (5, 0), 0.45f, open, nearWater); nw.Reason("길 없음");
        Program.Check(fw.KeyKind == "막힘" && fw.VisibleHead == "길 없음(막는 것: 벽·물·아직 못 본 땅)" && !fw.VisibleHead.Contains("용암") && nw.KeyKind == "물",
            $"NW8 / N1. a water tile off the closest reached tile: key '{fw.KeyKind}', words '{fw.VisibleHead}' (no lava, no pit); right beside it: key '{nw.KeyKind}'");
        // I4: one reach from the same tile for the failures right after (a farm run's tiles), what holds a tile read once; another rule,
        // or a first goal whose own tile let the reach through, searches again
        int classified = 0;
        var reach = AINoWay.Explore((0, 0), (5, 0), 0, open, 10f);
        AINoWay.Facts(reach, (5, 0), 0.45f, open, t => { classified++; return what(t); });
        int afterFirst = classified;
        var f2 = AINoWay.Facts(reach, (5, 1), 0.45f, open, t => { classified++; return what(t); });
        var through = AINoWay.Explore((0, 0), (3, 0), 0, t => open(t) || t == (3, 0), 10f);
        Program.Check(AINoWay.Reusable(reach, (0, 0), (5, 1), 0, 10.5f) && !AINoWay.Reusable(reach, (0, 0), (5, 1), 0, 11.5f) && !AINoWay.Reusable(reach, (1, 0), (5, 1), 0, 10.5f)
            && !AINoWay.Reusable(reach, (0, 0), (5, 1), 1, 10.5f) && AINoWay.Reusable(through, (0, 0), (3, 0), 0, 10.5f) && !AINoWay.Reusable(through, (0, 0), (5, 0), 0, 10.5f)
            && classified - afterFirst < afterFirst && f2.Blocks.Count > 0,
            $"NW9 / I4·사소 1. the reach is used again from the same tile under the same rule within {AINoWay.ReuseSeconds:F0} s, not when the first goal's tile opened it; the second goal reads only new tiles ({classified - afterFirst} new of {afterFirst})");
    }

    // B1 / N1 / 확인 검수: the keys come from the walk's facts, kept as structure with the reason they belong to (WalkFailWords, made
    // where the reason is made — AINavigator.FailWords, a step's carried up by AISkill.Carry); no text is searched
    static void WalkKeys()
    {
        Func<(int x, int y), bool> open = t => t.x >= 0 && t.x <= 2 && Math.Abs(t.y) <= 1 || t == (5, 0);
        var seen = Diag((0, 0), (5, 0), 0.45f, open, t => t.x == 3 ? (NoWayBlock.Wall, "WallDirtBlock", "보이는 벽, 체력 135, 지금 곡괭이로 약 3번 쳐야 부서짐: 한 번에 약 84 피해 중 벽이 39를 막음") : (NoWayBlock.Unseen, "", ""));
        var remembered = Diag((-1, 0), (-5, -3), 0.45f, t => t.x <= -1 && t.x >= -2 && Math.Abs(t.y) <= 1 || t == (-5, -3), t => (NoWayBlock.Wall, "", "기억, 종류 모름"));
        var stuck = Diag((0, 0), (5, 0), 0.45f, t => t == (5, 0), t => (NoWayBlock.Critter, "Firefly", "보이는 것"));
        WalkFailWords Walk(NoWayFacts f, string lead, string tail = "") { string words = f.Reason("길 없음"); return WalkFailWords.Of(lead, words, f.KeyWords, f.VisibleHead, tail); }
        var w = new[] { Walk(seen, "상자로 가지 못함: ", " (길찾기 mod-astar)"), Walk(remembered, "상자로 가지 못함: ", " (길찾기 mod-astar)"), Walk(stuck, "상자로 가지 못함: ", " (길찾기 mod-astar)") };
        var keys = w.Select(x => x.ToFailureFact(x.Reason).Shape).Distinct().ToList();
        Program.Check(keys.Count == 1 && keys[0] == "상자로 가지 못함: 길 없음[막힘] (길찾기 mod-astar)" && w[2].HeadFor(w[2].Reason) == "상자로 가지 못함: 길 없음(막는 것: 작은 생물) (길찾기 mod-astar)",
            "WK1 / B1·N1. the life repeat key: a seen wall, the same wall remembered at other (negative) tiles, stuck behind a critter — one reason; the critter is shown as a critter: " + string.Join(" | ", keys));
        var buf = new FailureReportBuffer();
        for (int i = 0; i < 3; i++)
        {
            var ff = w[i].ToFailureFact(w[i].Reason);
            buf.AddStructured("상자 열기", "chest:#,#", ff.Shape, ff.Text, new[] { "(-3,4)" }, "", i + 1);
        }
        var g = buf.Take(out _, out _);
        Program.Check(g.Count == 1 && g[0].Count == 3 && g[0].Targets.SequenceEqual(new[] { "(-3,4)" }) && g[0].Reason == AIFailureText.CleanReason(w[2].Reason),
            "WK2 / B1·I1. recent_failures: one group of three, its target the chest the key names, its reason the last words as they were");
        // M1: the failure memory compares the keys (the entrance's sub key: the failure key's shape), the choices show the heads — no
        // "[막힘]" reaches the model
        var me = new WayMemoryTests.Me(); var mem = new AIWayMemory();
        WayFail Fail(float t, WalkFailWords x)
        {
            string key = x.KeyFor(x.Reason), shown = x.HeadFor(x.Reason);
            return mem.Note(WayPlace.Tile(5, 0, 0f, false, "goto:5,0"), WayReason.Failed, WayNotes.Shape(key.Length > 80 ? key.Substring(0, 80) : key), new WayEvidence { Blocks = shown.Length > 80 ? shown.Substring(0, 80) : shown }, 1, "실패: " + x.Reason, t, me.Unix);
        }
        Fail(1f, w[0]); var twice = Fail(2f, w[1]);
        me.T = 3f;
        string note = mem.ChoiceNote(twice, WayChooser.Code, me.Unix);
        bool leaveOut = mem.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "goto", Key = "goto:5,0", HasTile = true, X = 5, Y = 0 }, me).Skip;
        Program.Check(leaveOut && twice.Count == 2 && !note.Contains("[") && note.Contains("길 없음(막는 것: 벽)"),
            "WK3 / B1·M1. the failure memory: the same walk failing twice (other signs, seen then remembered) counts twice by its key; the choices show what was met, never the key: " + note);
        // a step's walk failure carried up into its parent's reason (AISkill.Carry): the parent's key and head are the step's
        var child = Walk(remembered, "다가가기 실패: ");
        var parent = WalkFailWords.Carry(child, child.Reason, "2단계 캐기 실패: ");
        var parent2 = WalkFailWords.Carry(Walk(seen, "다가가기 실패: "), Walk(seen, "다가가기 실패: ").Reason, "2단계 캐기 실패: ");
        var plain = WalkFailWords.Carry(null, "도구가 없어짐", "2단계 캐기 실패: ");
        Program.Check(parent.KeyFor(parent.Reason) == "2단계 캐기 실패: 다가가기 실패: 길 없음[막힘]" && parent.KeyFor(parent.Reason) == parent2.KeyFor(parent2.Reason) && parent.HeadFor(parent.Reason) == "2단계 캐기 실패: 다가가기 실패: 길 없음(막는 것: 벽)"
            && plain.KeyFor(plain.Reason) == "2단계 캐기 실패: 도구가 없어짐" && parent.KeyFor("새 기술 X(으)로 바뀜") == "새 기술 X(으)로 바뀜" && parent.KeyFor(parent.Reason + " · 지난 문 닫기 끊김") == parent.Key,
            "WK4. a step's key goes up with its parent's reason; a step with no walk facts reads as itself; a reason set since reads as itself, a tail the body adds keeps the key");
        // M2: the base widening's records (no skill end) give the walk's key too — the same wall behind tiles is one group
        var wb = new FailureReportBuffer();
        foreach (var (f, t) in new[] { (seen, (5, 6)), (remembered, (5, 7)), (stuck, (6, 6)) })
        {
            string why = "설 칸까지 못 감: " + f.Reason("길 없음"), text = $"({t.Item1},{t.Item2}) {why}";
            wb.AddStructured("기지 넓히기", "basedig:#,#", $"(#,#) 설 칸까지 못 감: {f.KeyWords}", text, new[] { $"({t.Item1},{t.Item2})" }, "", 1f);
        }
        var wg = wb.Take(out _, out _);
        Program.Check(wg.Count == 1 && wg[0].Count == 3 && wg[0].Targets.Count == 3, "WK5 / M2. the base widening's walk failures behind the same land block are one group, every tile a target");
        var water = Diag((0, 0), (-5, 0), 0.45f, t => t.x >= 0 && t.x <= 2 && Math.Abs(t.y) <= 1 || t == (-5, 0), t => t == (-1, 0) ? (NoWayBlock.Water, "", "기억") : (NoWayBlock.Unseen, "", ""));
        var ww = Walk(water, "상자로 가지 못함: ", " (길찾기 mod-astar)");
        Program.Check(ww.ToFailureFact(ww.Reason).Shape != keys[0] && WalkFailWords.Of("x: ", "막혀 멈춤", null, null).KeyFor("x: 막혀 멈춤") == "x: 막혀 멈춤",
            "WK6. water beside the reach is another reason; a walk end with no no-way facts reads as itself");
        // every walk failure reason a skill makes goes through AINavigator.FailWords, every step's end inside a parent through Carry
        var scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var bad = new List<string>();
        foreach (var file in Directory.GetFiles(scripts, "*.cs"))
        {
            string name = Path.GetFileName(file); if (name == "AIWalkStep.cs") continue;
            foreach (var line in File.ReadAllLines(file))
                if (Regex.IsMatch(line, @"(?<![A-Za-z])(Finish|ErrandEnd|Fail|End)\([^;]*_walk\.FailReason")) bad.Add(name + ": " + line.Trim());
                // a step's failed reason moved into a parent's failed reason goes through Carry (its walk facts with it)
                else if (Regex.IsMatch(line, @"(Finish|ErrandEnd|ErrandWalkFailed|Summary)\([^;]*\b(_child|walk|c|s|sub|_move|_store|_errandSub|_errandWalk|kid|ended|_mine|r)\.Reason") && (line.Contains("SkillStatus.Failed") || line.Contains("ErrandWalkFailed(")) && !line.Contains("Carry(") && !line.Contains("NoteWalk(")) bad.Add(name + ": " + line.Trim());
        }
        string src = string.Join("\n", Directory.GetFiles(scripts, "*.cs").Select(File.ReadAllText));
        int words = Regex.Matches(src, @"(?:FinishWalkFail\((?:_walk|_segWalk\.Walk),|NoteWalk\(_walk\.Words\()").Count;
        Program.Check(bad.Count == 0 && words >= 18 && !src.Contains("AIWalkFail.")
            && Src("AITunnelSkill.cs").Contains("Carry(c, lead, tail, leadShape, tailShape, leadTarget)")
            && Src("AITunnelSkill.cs").Contains("NoteWalk(WalkFailWords.Carry(res.FailWords, reason, lead, tail,")
            && Src("AIAgents.cs").Contains("Carry(c, \"걷기 실패: \")") && Src("AICombat.cs").Contains("Carry(ended, \"걷기 실패: \")")
            && Src("AIInventory.cs").Contains("WalkFailWords.Carry(walk.Walk, walk.Reason,")
            && Src("AIBaseWidenRun.cs").Contains("\"캐기 실패: \" + mf.Shape") && !Src("Core/AINoWay.cs").Contains("ConditionalWeakTable")
            && Src("AIGathering.cs").Contains("Carry(ended, $\"선택 묶음") && Src("AIBaseWidenSteps.cs").Contains("s.ResolveFailure().Shape") && Src("AIBaseWidenRun.cs").Contains("_walk.FailReasonShape"),
            $"WK7. wiring: every walk failure reason goes through FinishWalkFail/Words ({words} places), steps through Carry, the base widening by structured Shape; no text search is left: " + string.Join(" | ", bad));
    }

    // 구조 검수 I1: the out-of-view chest errand — InventorySkill → TunnelSkill → GotoSkill. The walk's words go up two steps (the tunnel's
    // step end with its counts after them, then the errand with the looks' words put inside); the three keys stay one when the second
    // try met another number of blocking tiles
    static void ErrandKeys()
    {
        Func<(int x, int y), bool> open = t => t.x >= 0 && t.x <= 2 && Math.Abs(t.y) <= 1 || t == (5, 0);
        var one = Diag((0, 0), (5, 0), 0.45f, open, t => t == (3, 0) ? (NoWayBlock.Wall, "WallDirtBlock", "기억, 종류 모름") : (NoWayBlock.Unseen, "", ""));
        var many = Diag((0, 0), (5, 0), 0.45f, open, t => t.x == 3 ? (NoWayBlock.Wall, "", "기억, 종류 모름") : (NoWayBlock.Object, "Chest", "보이는 것"));
        WalkFailWords Errand(NoWayFacts f, int walls)
        {
            var go = WalkFailWords.Of("", f.Reason("길 없음"), f.KeyWords, f.VisibleHead, " (길찾기 mod-astar)");
            string lead = "(3,4)에 서서 (9,9) 쪽으로 가다가 같은 곳에서 실행 실패: ";
            string leadShape = "(#,#)에 서서 (#,#) 쪽으로 가다가 같은 곳에서 실행 실패: ";
            string tail = $" · 벽 {walls}개 뚫음 · 가방 변화 없음";
            string tailShape = " · 벽 #개 뚫음";
            var tunnel = WalkFailWords.Carry(go, go.Reason, lead, tail, leadShape, tailShape, "(3,4)");
            return WalkFailWords.Carry(tunnel, tunnel.Reason, "기억한 상자 chest:9,9로 가지 못함: ", "", "기억한 상자 chest:#,#로 가지 못함: ", "");
        }
        var a = Errand(one, 0); var b = Errand(many, 2);
        var fa = a.ToFailureFact(a.Reason); var fb = b.ToFailureFact(b.Reason);
        string ka = fa.Shape, kb = fb.Shape;
        var buf = new FailureReportBuffer();
        buf.AddStructured("가방 조작", "inventory:errand_take:#,#", fa.Shape, fa.Text, new[] { "(9,9)" }, "", 1);
        buf.AddStructured("가방 조작", "inventory:errand_take:#,#", fb.Shape, fb.Text, new[] { "(9,9)" }, "", 2);
        var g = buf.Take(out _, out _);
        var mem = new AIWayMemory(); WayFail e = null;
        foreach (var (w, t) in new[] { (a, 1f), (b, 2f) })
        {
            string key = w.KeyFor(w.Reason), shown = w.HeadFor(w.Reason); key = key.Length > 80 ? key.Substring(0, 80) : key;
            e = mem.Note(WayPlace.Tile(9, 9, 0f, false, "inventory:errand_take:9,9"), WayReason.Failed, WayNotes.Shape(key), new WayEvidence { Blocks = shown }, 1, "실패: " + w.Reason, t, 1000000);
        }
        Program.Check(ka == kb && a.Reason != b.Reason && ka.Contains("길 없음[막힘]") && !ka.Contains("WallDirtBlock") && g.Count == 1 && g[0].Count == 2 && e.Count == 2 && b.HeadFor(b.Reason).Contains("길 없음(막는 것: 벽·물체)"),
            "WK8 / 구조 I1. the out-of-view chest errand: the repeat key, the report group and the failure memory stay one across another count of blocking tiles; the head says what was met: " + ka);
        // the body's tail after the reason: out of the key, kept in the head (S2)
        var tail = WalkFailWords.Of("상자로 가지 못함: ", "길 없음(막는 것: 벽) — …", "길 없음[막힘]", "길 없음(막는 것: 벽)");
        string withTail = tail.Reason + " · 지난 문 닫기 끊김 — 문이 열린 채일 수 있음";
        Program.Check(tail.KeyFor(withTail) == "상자로 가지 못함: 길 없음[막힘]" && tail.HeadFor(withTail) == "상자로 가지 못함: 길 없음(막는 것: 벽) · 지난 문 닫기 끊김 — 문이 열린 채일 수 있음",
            "WK9 / 구조 S2. a tail the body adds: out of the key, kept in the head the model reads");
    }

    // 실기 TPC 결함 1 (K:1188, K:5668): a goal inside a ring of walls; a workbench and a temple wall outside the ring, statues round the
    // core beside the start. Only the ring is between the reach and the goal — nothing else beside the reached ground is said; a wall
    // seen or remembered by whether its tile is in view now; the twelve tiles behind the ring one cause in the words too
    static void RingScene()
    {
        bool Ring((int x, int y) t) => (t.x == 17 || t.x == 23) && t.y >= 5 && t.y <= 11 || (t.y == 5 || t.y == 11) && t.x >= 17 && t.x <= 23;
        bool Inside((int x, int y) t) => t.x > 17 && t.x < 23 && t.y > 5 && t.y < 11;
        var bench = (26, 8); bool Temple((int x, int y) t) => t.x == 28 && t.y >= 2 && t.y <= 14; bool Statue((int x, int y) t) => Math.Abs(t.x) <= 1 && Math.Abs(t.y) <= 1;
        Func<(int x, int y), bool> open = t => t.x >= -12 && t.x <= 32 && t.y >= -4 && t.y <= 18 && !Ring(t) && t != bench && !Temple(t) && !Statue(t);
        (NoWayBlock, string, string) What((int x, int y) t, (int x, int y) me)
        {
            bool inView = Math.Abs(t.x - me.x) <= 15 && Math.Abs(t.y - me.y) <= 9;   // the view rectangle round the body
            if (Ring(t)) return inView ? (NoWayBlock.Wall, "WallDirtBlock", "보이는 벽, 체력 135, 지금 곡괭이로 약 2번 쳐야 부서짐: 한 번에 약 84 피해 중 벽이 1를 막음") : (NoWayBlock.Wall, "", "기억, 종류 모름");
            if (t == bench) return (NoWayBlock.Object, "WoodenWorkBench", "보이는 것");
            if (Temple(t)) return (NoWayBlock.Wall, "WallDesertTempleBlock2", "보이는 벽, 체력 988, 지금 곡괭이로는 쳐도 줄지 않음");
            if (Statue(t)) return (NoWayBlock.Object, "TheCore", "보이는 것");
            return (NoWayBlock.Other, "", "막힌 칸으로 기억, 까닭 모름");
        }
        // K:5668: the walk to (20,8) from (-8,8), the core's statues beside the start, the ring 25 tiles off
        var far = AINoWay.Facts(AINoWay.Explore((-8, 8), (20, 8), 0, open, 0f), (20, 8), 0.45f, open, t => What(t, (-8, 8)));
        bool onlyRing = far.Blocks.Count > 0 && far.BlockTiles.All(Ring);
        far.Reason("길 없음");
        Program.Check(onlyRing && far.KindWords == "벽" && far.VisibleHead == "길 없음(막는 것: 벽)" && far.Blocks.All(b => b.note == "기억, 종류 모름") && !far.Text().Contains("TheCore") && !far.Text().Contains("WoodenWorkBench") && !far.Text().Contains("Temple"),
            "NW10 / 실기 결함 1 (K:5668). only the ring between the reach and (20,8); the statues beside the start, the workbench and the temple wall outside are not said; the ring out of view is a remembered wall: " + far.Text());
        // K:1188: the hoe run's stands inside the ring, the body at (13,7) with the ring in view
        var inner = new[] { (18, 7), (18, 8), (18, 9), (19, 6), (19, 10), (20, 6), (20, 10), (21, 6), (21, 10), (22, 7), (22, 8), (22, 9) };
        var reach = AINoWay.Explore((13, 7), inner[0], 0, open, 0f);
        var tf = new TileFailures("일굴 칸");
        bool allRing = true; var heads = new HashSet<string>();
        foreach (var stand in inner)
        {
            var f = AINoWay.Facts(reach, stand, 0.45f, open, t => What(t, (13, 7)));
            f.Reason("길 없음");
            allRing &= f.Blocks.Count > 0 && f.BlockTiles.All(Ring);
            heads.Add(f.VisibleHead);
            tf.Add(stand.Item1, stand.Item2, "가지 못함: 길 없음", f.ShortText(), f.Reached > 1 ? f.Closest : f.Start, f.BlockTiles, "가지 못함: 길 없음[" + f.KeyKind + "]", f.KindWords);
        }
        string text = tf.Text();
        Program.Check(allRing && heads.Count == 1 && heads.First() == "길 없음(막는 것: 벽)" && tf.Summary() == "가지 못함: 길 없음(막는 것: 벽)" && Regex.Matches(text, "가지 못함: 길 없음").Count == 1
            && !text.Contains("WoodenWorkBench") && !text.Contains("Temple"),
            "NW11 / 실기 결함 1·2 (K:1188). the twelve tiles behind the ring: only the ring between, one cause in the words (막는 것: 벽) as in the key: " + text);
    }

    // I3 / 사소 6·10: the limits cut the less needed first, at a word boundary, never inside a tile, never leaving a clause without its negation
    static void Trims()
    {
        string walk = "선택 묶음 1번째 채집 실패: 다가가기 실패: 길 없음(막는 것: 벽) — " + string.Join(", ", Enumerable.Range(0, 40).Select(i => $"칸 ({i},-{i})"));
        var obs = new List<string> { "문 (3,4) 지나기 확인", "막힘 (5,6)에서 2초" };
        string r = AIFieldText.Result("채집", walk, obs);
        string oneLeft = "채집: " + walk + "; 앞선 관측 1건 생략; 막힘 (5,6)에서 2초", expected = oneLeft.Length <= AIFieldText.ResultChars ? oneLeft : "채집: " + walk + "; 앞선 관측 2건 생략";
        Program.Check(r == expected && !r.Contains("…") && ("채집: " + walk + "; 문 (3,4) 지나기 확인 / 막힘 (5,6)에서 2초").Length > AIFieldText.ResultChars,
            "TR1 / I3. the expedition's last result over its size: the walk reason whole, the oldest observations go whole (counted): " + r);
        string lifeSrc = "실패 이유: " + string.Join(" ", Enumerable.Range(0, 60).Select(i => $"({i},{-i})"));
        string life = AIReportObs.RenderLifeResult(new LifeResultFact("farm", "hoe", true, 1, 1, 0, 0, 1, "changed_tiles", AIReportObs.ClassifyLifeOutcome(true, 0, 1, false, lifeSrc), lifeSrc));
        Program.Check(lifeSrc.Length > 300 && life.EndsWith(lifeSrc) && !life.Contains("…"), $"TR2. a life reason is said whole ({lifeSrc.Length} chars, no cut): …" + life.Substring(Math.Max(0, life.Length - 20)));
    }

    static void Pending()
    {
        var p = new PendingReports();
        var f1 = new LifeRepeatFailureFact("가방 조작", "inventory", "take", "Wood#v1", "chest:1,2", "길 없음", 2, 7, 3);
        var f1Dup = new LifeRepeatFailureFact("가방 조작", "inventory", "take", "Wood#v9", "chest:1,2", "길 없음", 2, 9, 4);
        var f2 = new LifeRepeatFailureFact("가방 조작", "inventory", "store", "Wood", "chest:1,2", "상자 가득", 2, 7, 5);
        string first = AILifeWords.RepeatFailureText(f1);
        string second = AILifeWords.RepeatFailureText(f2);
        p.Add(null);
        p.Add(new LifeRepeatFailureFact("", "", "", "", "", "", 0, 7, 2));
        p.Add(new LifeRepeatFailureFact("가방 조작", "inventory", "take", "Wood", "", "길 없음", 0, 7, 2));
        p.Add(f1); p.Add(f1Dup); p.Add(f2);
        var t = p.TakeAll();
        Program.Check(t.Count == 2
            && t[0].GoalRev == 7 && t[0].Run == 3 && AILifeWords.RepeatFailureText(t[0]) == first
            && t[1].GoalRev == 7 && t[1].Run == 5 && AILifeWords.RepeatFailureText(t[1]) == second
            && p.TakeAll().Count == 0,
            "PR1. repeated failures retain the first run and goal revision, omit empty entries and drain once in order");
        // Alias (clear/clearout), rect normalization, empty-part omission, and tail separation in DisplayEquals
        var aliasA = new LifeRepeatFailureFact("요리", "cook", "clear", "", "pot:CookingPot@1,2", "솥 소실", 2, 3, 20);
        var aliasB = new LifeRepeatFailureFact("요리", "cook", "clearout", "", "pot:CookingPot@1,2", "솥 소실", 2, 4, 21);
        var rectA = new LifeRepeatFailureFact("밭 일구기", "farm", "hoe", "", "rect:5,9,1,2", "길 없음", 2, 3, 22);
        var rectB = new LifeRepeatFailureFact("밭 일구기", "farm", "hoe", "", "rect:1,2,5,9", "길 없음", 2, 3, 23);
        var bagA = new LifeRepeatFailureFact("가방 조작", "inventory", "store", "Wood", "chest:1,2", "실패 · 가방 변화 없음", 2, 3, 24);
        var bagB = new LifeRepeatFailureFact("가방 조작", "inventory", "store", "Wood", "chest:1,2", "실패 · 가방 Wood +1", 2, 3, 25);
        p.Add(aliasA); p.Add(aliasB); p.Add(rectA); p.Add(rectB);
        var aliasRows = p.TakeAll();
        p.Add(bagA); p.Add(bagB);
        var bagRows = p.TakeAll();
        Program.Check(aliasA.DisplayEquals(aliasB) && rectA.DisplayEquals(rectB) && !bagA.DisplayEquals(bagB)
            && aliasRows.Count == 2 && aliasRows[0].Run == 20 && aliasRows[0].GoalRev == 3 && aliasRows[1].Run == 22
            && bagRows.Count == 2 && bagRows[0].Run == 24 && bagRows[1].Run == 25,
            "PR1b. DisplayEquals collapses clear/clearout aliases and reversed rect bounds while preserving first attribution and separating bag tails");
        for (int i = 0; i < 6; i++)
            p.Add(new LifeRepeatFailureFact("제작", "craft", "", "Wood", "", "r" + i, 2, 8, 10 + i));
        var four = p.TakeAll();
        Program.Check(four.Count == 4
            && four[0].SameReason == "r2" && four[0].GoalRev == 8 && four[0].Run == 12
            && four[1].SameReason == "r3" && four[1].GoalRev == 8 && four[1].Run == 13
            && four[2].SameReason == "r4" && four[2].GoalRev == 8 && four[2].Run == 14
            && four[3].SameReason == "r5" && four[3].GoalRev == 8 && four[3].Run == 15,
            "PR2. at most four failures, oldest evicted first without changing attribution");
        var zeroFact = new LifeRepeatFailureFact("제작", "craft", "", "Wood", "", "작업대가 닿지 않음", 2, 0, 31);
        var queue = new EventQueue();
        queue.Add(EventRecord.ExecLifeRepeat(f1).WithTiming(100, f1.GoalRev));
        queue.Add(EventRecord.ExecLifeRepeat(zeroFact).WithReplanContext("llm:a#7", true).WithTiming(101, zeroFact.GoalRev));
        var sent0 = queue.Take();
        queue.Lost();
        var sent = queue.Take();
        var p0 = sent[0].Payload as LifeRepeatFailurePayload;
        var p1 = sent[1].Payload as LifeRepeatFailurePayload;
        string zeroText = AILifeWords.RepeatFailureText(zeroFact);
        Program.Check(sent.Count == 2
            && sent.All(e => e.Kind == EventKind.ExecutionObserved && e.SubKind == (int)ExecEventKind.General && e.ObsText == "")
            && sent[0].Seq == sent0[0].Seq && sent[1].Seq == sent0[1].Seq
            && sent[0].GoalRev == 7 && p0 != null && p0.Failure.GoalRev == 7 && p0.Failure.Run == 3 && !sent[0].Subject.Flag
            && sent[1].GoalRev == 0 && p1 != null && p1.Failure.GoalRev == 0 && p1.Failure.Run == 31 && sent[1].Subject.Flag && sent[1].CauseId == "llm:a#7"
            && AIReportEvents.EventsField(new ReportEventsFacts(sent, 0, 0), s => s)
                == $"\"events\":[\"실행 관측({first})\",\"실행 관측({zeroText})\"],"
            && AIReportEvents.BridgeJson(new ReportEventsFacts(sent, 0, 0), null, s => s)
                == "{\"v\":1,\"events\":[{\"answer_report\":0,\"ptr_pre\":\"\",\"ptr_post\":\"\"},{\"answer_report\":0,\"ptr_pre\":\"\",\"ptr_post\":\"\"}],\"chat\":[]}",
            "PR3. ExecLifeRepeat carries immutable LifeRepeatFailurePayload across WithReplanContext/WithTiming/Copy/WithSeq/Lost, preserves GoalRev 0 and Run, and renders byte-identical events and events_facts");
        // the empty farm step's words are EmptyFacts' own facts (the mode and range in words, why, the count); no list or entry words
        string farmSrc = Src("AIFarm.cs");
        int efAt = farmSrc.IndexOf("private static bool EmptyFacts(", StringComparison.Ordinal);
        string ef = efAt < 0 ? "" : farmSrc.Substring(efAt, Math.Max(0, farmSrc.IndexOf("private static List<SeedSlot> SeederSlots(", efAt, StringComparison.Ordinal) - efAt));
        string es = $"{AILifeWords.Mode("farm", "hoe")} · {AILifeWords.Where("rect:22,9,19,7")}: 범위 안 새로 일굴 칸 0";
        Program.Check(es == "일구기 · (19,7)~(22,9) 범위: 범위 안 새로 일굴 칸 0"
            && ef.Contains("text = $\"{AILifeWords.Mode(\"farm\", request.Mode)}{(string.IsNullOrEmpty(request.Item) ? \"\" : \" \" + request.Item)} · {(string.IsNullOrEmpty(request.Where) ? \"범위 정하지 않음\" : AILifeWords.Where(request.Where))}: {why}.")
            && ef.Contains("request.Mode == \"hoe\" ? \"범위 안 새로 일굴 칸 0\"")
            && !ef.Contains("생활 목록") && !ef.Contains("직접 후보") && !ef.Contains("입구") && !ef.Contains("행동 판단기"),
            "PR4 / 10-2 (라). the empty farm step's words are EmptyFacts' facts (mode and range in words, why), no list words: " + es);
        var mem = new AIWayMemory();
        IWayNow At(float s) => new FarmTestNow { T = s };
        mem.NoteFarmTile(At(0f), 1, 1, WayReason.FarmHold, "hoe", 255, "가지 못함: 길 없음(막는 것: 벽)", "가지 못함: 길 없음(막는 것: 벽): 사이를 막는 것 벽 WallDirtBlock(…)");
        mem.NoteFarmTile(At(0f), 1, 2, WayReason.FarmHold, "hoe", 255, "가지 못함: 길 없음(막는 것: 벽)", "가지 못함: 길 없음(막는 것: 벽): 사이를 막는 것 벽 WallDirtBlock(…)");
        mem.NoteFarmTile(At(0f), 2, 2, WayReason.NoStand, "hoe", 255, "옆에 설 칸 없음", "옆에 설 칸 없음", WayRing.Of(At(0f), new[] { (2, 2) }, 1, false));
        var held = new[] { (1, 1), (1, 2), (2, 2) };
        string ht = mem.FarmHeldText("hoe", held, At(20f));
        Program.Check(ht.StartsWith("가지 못함: 길 없음(막는 것: 벽) 2칸, 옆에 설 칸 없음 1칸; ") && ht.Contains("120초 뒤 다시 고름") && ht.Contains("둘레 지도가 바뀌면")
            && mem.FarmHeldText("hoe", held, At(25f)) == ht && mem.FarmHeldText("hoe", held, At(31f)).Contains("90초 뒤 다시 고름"),
            "PR5 / N1·사소 7. the held tiles by what blocked them, how long and when they come back — rounded up to 30 s, the words stay while nothing changes: " + ht);
    }

    static void Craft()
    {
        var P = CraftScriptParams.Default;
        CraftFacts F() => new CraftFacts { Step = GoalKind.Craft, Now = 1176.8f, StepKey = "12:craft CopperAnvil", Hp = 100, MaxHp = 100, Hunger = 80 };
        // t≈1176.8 (Grok, CopperAnvil): the workbench 4.1 tiles off, CopperBar 0/8, no where (the chests not counted)
        var f = F(); f.MaterialShort = true; f.ChestUnknown = true; f.ShortText = "CopperBar 0/8(가방 0개; 목표가 만들 곳 where를 정하지 않아 상자는 셈에 넣지 않음)";
        f.StationKnown = true; f.StationNote = "이 품목을 만드는 가장 가까운 제작대: station:CopperWorkbench@4,-7(막힌 때 내 위치에서 거리 4.1칸, 화면 안)";
        var d = new CraftScriptState(1).Decide(new List<CraftRow>(), f, P);
        Program.Check(d.Blocked && d.BlockedWhy == "막힌 때 재료 부족: CopperBar 0/8(가방 0개; 목표가 만들 곳 where를 정하지 않아 상자는 셈에 넣지 않음). 이 품목을 만드는 가장 가까운 제작대: station:CopperWorkbench@4,-7(막힌 때 내 위치에서 거리 4.1칸, 화면 안) — 제작대는 있었으나 그때 재료가 모자라 만들 수 없었음"
            && !d.BlockedWhy.Contains("제작대도 없") && !d.BlockedWhy.Contains("칸 앞"), "CB1 / I2. short materials first, said as of the block; a known station as known, its distance as a distance: " + d.BlockedWhy);
        var n = F(); n.MaterialShort = true; n.ChestUnknown = true; n.ShortText = "Wood 1/3(가방 1, 내 곁 상자 0)"; n.StationNote = "막힌 때 CopperAnvil을(를) 만드는 제작대를 보지도 기억하지도 않았음";
        var dn = new CraftScriptState(1).Decide(new List<CraftRow>(), n, P);
        Program.Check(dn.BlockedWhy == "막힌 때 재료 부족: Wood 1/3(가방 1, 내 곁 상자 0). 막힌 때 CopperAnvil을(를) 만드는 제작대를 보지도 기억하지도 않았음. 가방에 놓을 제작대도 없었음",
            "CB2. no station known: said so only then: " + dn.BlockedWhy);
        var dz = new CraftScriptState(1).Decide(new List<CraftRow>(), F(), P);
        Program.Check(dz.BlockedWhy == "막힌 때 고를 제작 실행이 없었음(이 품목을 만드는 선택지·제작대로 가기·제작대 놓기 모두 없음)", "CB3. nothing short and no row: no row to choose, no made-up cause: " + dz.BlockedWhy);
        var sure = F(); sure.MaterialShort = true; sure.ShortText = "CopperBar 1/2(가방 1, 제작대 곁 상자 0)"; sure.StationKnown = true; sure.StationNote = "목표가 정한 제작대: station:CopperAnvil@1,-10(막힌 때 내 위치에서 거리 87칸, 화면 밖이라 기억으로 앎)";
        Program.Check(new CraftScriptState(1).Decide(new List<CraftRow>(), sure, P).BlockedWhy.EndsWith("목표가 정한 제작대: station:CopperAnvil@1,-10(막힌 때 내 위치에서 거리 87칸, 화면 밖이라 기억으로 앎) — 제작대는 있었으나 그때 재료가 모자라 만들 수 없었음"),
            "CB4 / N3. short for sure (371) with a where: the station the where names (whose chests were counted), not the nearest");
        string cs = Src("AIBrain.CraftScript.cs"), craftCore = Src("Core/AICraftScript.cs");
        Program.Check(cs.Contains("CraftStationFacts(server, player, o, read, hand, where, memTile, memId, f);") && cs.Contains("const string named = \"목표가 정한 제작대\";") && cs.Contains("if (seen != null && seen.dist <= memDist)")
            && cs.Contains("AICraftShortage.Evaluate(") && craftCore.Contains("목표가 만들 곳 where를 정하지 않아 상자는 셈에 넣지 않음"),
            "CB5 / N3. wiring: a where names its own station (seen, else its remembered tile — the chests' station); no where: the nearer of the seen and the remembered");
    }

    static void Wiring()
    {
        string rep = Src("AIPlanReport.cs"), life = Src("AILife.cs"), nav = Src("AIWalkStep.cs"), farm = Src("AIFarm.cs"), farmSkills = Src("AIFarm.Skills.cs"), obsCore = Src("Core/AIReportObs.cs");
        Program.Check(!rep.Contains("\\\"life\\\":\\\"{Esc(AILife.Report())}\\\"") && !rep.Contains("AILife.Report()") && rep.Contains("AIReportObs.LifeField(obs.Life, Esc)") && life.Contains("internal static LifeObsFact PeekUpperObs()") && !life.Contains("public static string Report()") && !life.Contains("public static bool HasReport()")
            && Src("AIReportObsGather.cs").Contains("var life = AILife.PeekUpperObs();"),
            "RW1. goal_now has no life; AIPlanReport renders life_observation via AIReportObs.LifeField from the read-only PeekUpperObs result fact (no AILife.Report)");
        Program.Check(!life.Contains("목표 count=") && !life.Contains("현재 경로") && life.Contains("AIReportObs.RenderLifeResult(result)") && obsCore.Contains("AILifeWords.Result("), "RW2. the life report repeats none of the goal's fields and says its codes in words");
        var lifeRoot = RoslynRules.Parse("AILife.cs");
        var bagRoot = RoslynRules.Parse("AIInventoryMenu.cs");
        var handoff = RoslynRules.FindMethod(RoslynRules.Parse("AIExpedition.cs"), "ChoicesSent");
        Program.Check(RoslynRules.CountCalls(lifeRoot, "s.ExecutionFailures.Add") == 1
            && RoslynRules.HasCall(RoslynRules.FindMethod(lifeRoot, "Ended"), "s.ExecutionFailures.Add")
            && RoslynRules.CountCalls(lifeRoot, "Sync().ExecutionFailures.TakeAll") == 1
            && !RoslynRules.HasCall(lifeRoot, "AIPlanner.RequestReplan") && !RoslynRules.HasCall(bagRoot, "AIPlanner.RequestReplan"),
            "RW3. only an ended life execution queues a repeated failure on the member's state (one take); AILife itself never requests a replan");
        Program.Check(RoslynRules.CountCalls(handoff, "AILife.TakeExecutionFailures") == 1
            && RoslynRules.HasCall(handoff, "EventRecord.ExecLifeRepeat")
            && !RoslynRules.HasCall(handoff, "EventRecord.ExecObserved")
            && RoslynRules.HasCall(handoff, "AIPlanner.AddEventRecord")
            && RoslynRules.CountCalls(handoff, "AIPlanner.RequestReplan") == 1,
            "RW4. final choices drain the execution queue through ExecLifeRepeat, AddEventRecord and RequestReplan");
        Program.Check(nav.Contains("FailReason = NoWay.Reason(\"길 없음\", \"내 문을 지난 뒤에도 \");") && nav.Contains("FailReason = NoWay.Reason(\"길 없음\", _doorsPassed > 0 ? $\"문 {_doorsPassed}개를 지난 뒤에도 \" : \"\");")
            && nav.Contains("FailReason = NoWay.Reason(\"목적지로 이어지는 길을 찾지 못함\");") && nav.Contains("bool reused = AINoWay.Reusable(_noWayReach, (from.x, from.y), (Target.x, Target.y), rule, now);") && !nav.Contains("NoteNoWay") && nav.Contains("=> WalkFailWords.Of(lead, FailReason, NoWay?.KeyWords, NoWay?.VisibleHead, tail, NavFail, NoWay,") && nav.Contains("bool seen = AIVision.CanSee(pos, (float2)n);") && nav.Contains("switch (AITravel.MapWhy(n))") && nav.Contains("return AINoWay.Unread((from.x, from.y), (Target.x, Target.y));")
            && nav.Contains("placed = AIWayLayer.PlacedWallCloser(server, player);") && !nav.Contains("BasePlanMap"), "RW5 / I4·N1. the walk's no-way words carry the map's facts after the '길 없음' head (Q2: the tile A*'s own end keeps its head); the skill keeps the facts with its reason (FailWords); one reach per tile and rule, one wall reader (out of view: memory only); placed-wall closer from AIWayLayer");
        Program.Check(farmSkills.Contains("public partial class FarmSkill : AISkill, ILifeResult, IFarmGame, IFailureFacts") && farmSkills.Contains("WalkFail(t, \"가지 못함: 길 없음\", nw.ShortText(), facts ? (nw.Reached > 1 ? nw.Closest : nw.Start) : ((int, int)?)null, facts ? nw.BlockTiles : null, \"가지 못함: 길 없음[\" + nw.KeyKind + \"]\", facts ? nw.KindWords : \"\");")
            && !farm.Contains("아는 물") && !farmSkills.Contains("아는 물") && farmSkills.Contains("public bool PartlyFailed => _detail != null && _fails.Count > 0;") && !farmSkills.Contains("main inventory 확보 {ConfirmedReceived}개") && !farm.Contains("main inventory 확보 {ConfirmedReceived}개") && !farmSkills.Contains("미충족 {") && !farm.Contains("미충족 {"),
            "RW6. the farm skill gives its failed tiles as structure and its summary in the game's words");
    }
}
