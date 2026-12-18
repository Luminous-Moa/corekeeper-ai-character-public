using System;
using System.Collections.Generic;
using System.IO;

// 기지 자원 동기화 K4 (2026-11-14, design.md 개정 1 5장 · 7장 K4, share-review.md R3 · R4 · R9): the report with the base stock table —
// team.base's chest line (the table's identifiers, one read time at the head, no per-chest opener nor 'not in my memory' tail), the cut
// with a sum line, net zero against the switch off, each chest in one place, the brief's words true either way.
public static class BaseStockReportTests
{
    static BoardChest C(int x, int y, int free, string seenBy, long ms, params (string item, int n)[] items)
    {
        var c = new BoardChest { Key = $"chest:Chest@{x},{y}", X = x, Y = y, Free = free, Slots = 18, Opened = true, SeenBy = seenBy, SeenMs = ms, OpenedMs = ms };
        foreach (var (it, n) in items) c.Items[it] = n;
        return c;
    }
    static string Src(string rel) { string p = Path.Combine(Repo.Root, rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }
    static int Sum(List<string> l) { int n = 0; foreach (var s in l) n += s.Length; return n; }

    public static void Run()
    {
        const long T = 7_000_000_000;
        var bases = new List<ShareBase> { new ShareBase("base", true, 0, 0) };
        string BaseOf(int x, int y) => AIBaseStock.BaseOf(bases, null, x, y);
        Func<long, string> ago = ms => AIBaseStock.Ago(T, ms);

        // one scene: two base chests (Gemini opened one, nobody in Claude's memory opened the other), read by the table 12 s ago
        ShareBoard Board(out BaseStockState st)
        {
            var b = new ShareBoard(); st = new BaseStockState();
            AIBaseStock.Apply(b, st, "base", new List<BoardChest> { C(3, 4, 5, "", 0, ("Wood", 4), ("CopperBar", 3)), C(-5, 2, 18, "", 0) }, true, null, BaseOf, T - 12_000);
            return b;
        }
        // BSTR-head: the table's 1-line summary chest line
        {
            var b = Board(out var st);
            var on = AIShareBoard.BuildTeam(b, "Claude", new HashSet<string>(), bases, 0, 0, new List<TeamSharedRow>(), null, ago, T, st);
            string line = AIShareBoard.RenderBaseLines(on).Find(l => l.StartsWith("공용 상자", StringComparison.Ordinal)) ?? "";
            Program.Check(line == "공용 상자 2개(12초 전 읽음) · 남은 칸 23: 본 기지 상자 합(상자 2개) CopperBar 3·Wood 4"
                && on.HasShownId("chest:Chest@3,4") && on.HasShownId("chest:Chest@-5,2") && !line.Contains("엶") && !line.Contains("내 기억엔 없음") && !line.Contains("chest:Chest@"),
                $"BSTR-head. team.base with the table: 1-line summary head with read time and total free slots, base sum, and every base chest kept in ShownIds — '{line}'");
        }

        // BSTR-stale / BSTR-seed: the head's other two words
        {
            var b = Board(out var st);
            AIBaseStock.Apply(b, st, "base", new List<BoardChest>(), false, null, BaseOf, T);   // the base far now
            var stale = AIShareBoard.RenderBaseLines(AIShareBoard.BuildTeam(b, "Claude", null, bases, 0, 0, null, null, ago, T + 25 * 60_000, st)).Find(l => l.StartsWith("공용 상자", StringComparison.Ordinal)) ?? "";
            var b2 = new ShareBoard(); var st2 = new BaseStockState();
            AIBaseStock.Seed(b2, st2, "base", new[] { C(3, 4, 5, "Gemini", T - 60_000, ("Wood", 1)) }, BaseOf);
            var seed = AIShareBoard.RenderBaseLines(AIShareBoard.BuildTeam(b2, "Claude", null, bases, 0, 0, null, null, ago, T, st2)).Find(l => l.StartsWith("공용 상자", StringComparison.Ordinal)) ?? "";
            Program.Check(stale.StartsWith("공용 상자 2개(25분 전 읽은 값 — 기지가 멀어 지금 못 읽음) · 남은 칸 23: ", StringComparison.Ordinal) && seed == "공용 상자 1개(기억 값 — 아직 못 읽음) · 남은 칸 5: 본 기지 상자 합(상자 1개) Wood 1",
                $"BSTR-stale · BSTR-seed. '{stale.Substring(0, Math.Min(60, stale.Length))}…' / '{seed}'");
        }

        // BSTR-old / BSTR-one (review-indep 4): (a) rows a read did not read (tile not loaded) keep older values — the head says how many and
        // how old, not just '읽음'; (b) a base never read in full but one of its chests read (ApplyOne) is not '기억 값 — 아직 못 읽음'
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            AIBaseStock.Apply(b, st, "base", new List<BoardChest> { C(3, 4, 5, "", 0, ("Wood", 4)), C(-5, 2, 18, "", 0) }, true, null, BaseOf, T - 300_000);
            AIBaseStock.Apply(b, st, "base", new List<BoardChest> { C(3, 4, 5, "", 0, ("Wood", 4)) }, true, (x, y) => !(x == -5 && y == 2), BaseOf, T - 12_000);
            string old = AIBaseStock.Head(2, st.Get("base"), T);
            var b2 = new ShareBoard(); var st2 = new BaseStockState();
            AIBaseStock.Seed(b2, st2, "base", new[] { C(3, 4, 5, "Gemini", T - 60_000, ("Wood", 1)), C(-5, 2, 18, "Gemini", T - 60_000) }, BaseOf);
            AIBaseStock.ApplyOne(b2, st2, C(3, 4, 4, "", 0, ("Wood", 2)), BaseOf, T - 30_000);
            string one = AIBaseStock.Head(2, st2.Get("base"), T);
            AIBaseStock.Apply(b, st, "base", new List<BoardChest> { C(3, 4, 5, "", 0, ("Wood", 4)), C(-5, 2, 18, "", 0) }, true, null, BaseOf, T - 1_000);
            Program.Check(old == "공용 상자 2개(12초 전 읽음 — 그중 1개는 5분 전까지의 값)" && one == "공용 상자 2개(일부만 30초 전 읽음, 나머지는 기억 값)" && AIBaseStock.Head(2, st.Get("base"), T) == "공용 상자 2개(1초 전 읽음)",
                $"BSTR-old · BSTR-one. a row left unread says its age ('{old}'); one chest read of a base never read in full ('{one}'); a full read again: plain");
        }

        // BSTR-cut: sixteen base chests keep every item's base count and ShownIds in 1-line summary with zero budget drops
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            var read = new List<BoardChest>();
            var want = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < 16; i++)
            {
                var c = C(i - 8, (i % 3) - 1, 2, "", 0, ("Wood", 40 + i), ("CopperBar", i), ("Stone", 100), ($"Mushroom{i % 4}", 7), ("ScrapPart", 3), ("Fiber", 11));
                read.Add(c);
                foreach (var kv in c.Items) if (kv.Value > 0) want[kv.Key] = (want.TryGetValue(kv.Key, out int n) ? n : 0) + kv.Value;
            }
            AIBaseStock.Apply(b, st, "base", read, true, null, BaseOf, T - 5_000);
            var t = AIShareBoard.BuildTeam(b, "Claude", null, bases, 0, 0, null, null, ago, out var tm, T, st);
            string line = AIShareBoard.RenderBaseLines(t).Find(l => l.StartsWith("공용 상자", StringComparison.Ordinal)) ?? "";
            bool every = true; foreach (var kv in want) if (!line.Contains($"{kv.Key} {kv.Value}")) every = false;
            bool ids = true; foreach (var c in read) if (!t.HasShownId(c.Key)) ids = false;
            ids &= !line.Contains("chest:Chest@") && !line.Contains("(든 것은 위 합)");
            Program.Check(t.Dropped.Count == 0 && line.StartsWith("공용 상자 16개(5초 전 읽음) · 남은 칸 32: 본 기지 상자 합(상자 16개) ", StringComparison.Ordinal) && every && ids && tm.BaseChars > 0,
                $"BSTR-cut. sixteen chests: 1-line base sum ({want.Count} items, total free 32) with all 16 chest ids kept in ShownIds and zero drops — {line}");
        }

        // BSTR-once: main base and outpost chests stay in team.base and ShownIds without BaseBudget outpost drops
        {
            var two = new List<ShareBase> { new ShareBase("base", true, 0, 0), new ShareBase("tile:200,0", false, 200, 0) };
            string Of2(int x, int y) => AIBaseStock.BaseOf(two, null, x, y);
            var b = new ShareBoard(); var st = new BaseStockState();
            var main = new List<BoardChest>(); var outp = new List<BoardChest>();
            for (int i = 0; i < 40; i++) main.Add(C(i % 20 - 10, i < 20 ? 3 : -3, 1, "", 0, ("Wood", 40 + i), ("Stone", 100 + i), ($"Item{i}", 1)));
            for (int i = 0; i < 6; i++) outp.Add(C(200 + i, 1, 4, "", 0, ("Coal", 10 + i)));
            AIBaseStock.Apply(b, st, "base", main, true, null, Of2, T); AIBaseStock.Apply(b, st, "tile:200,0", outp, true, null, Of2, T);
            var t = AIShareBoard.BuildTeam(b, "Claude", null, two, 0, 0, null, null, ago, T, st);
            bool mainShown = main.TrueForAll(c => t.HasShownId(c.Key));
            bool outpostShown = outp.TrueForAll(c => t.HasShownId(c.Key));
            Program.Check(mainShown && outpostShown && t.Dropped.Count == 0,
                $"BSTR-once. main base (40 chests) and outpost (6 chests) both stay in team.base and ShownIds without BaseBudget drops");
            var rows = new List<StockChestRow>();
            foreach (var c in main) rows.Add(new StockChestRow { Key = c.Key, Id = "Chest", X = c.X, Y = c.Y, BaseId = "base", Opened = true, ShownInTeam = t.HasShownId(c.Key) });
            foreach (var c in outp) rows.Add(new StockChestRow { Key = c.Key, Id = "Chest", X = c.X, Y = c.Y, BaseId = "tile:200,0", Opened = true, ShownInTeam = t.HasShownId(c.Key) });
            rows.Add(new StockChestRow { Key = "chest:Chest@50,50", Id = "Chest", X = 50, Y = 50, BaseId = "", Opened = true, InView = false, Items = { ["Wood"] = 5 } });
            rows.Add(new StockChestRow { Key = "chest:Chest@60,60", Id = "Chest", X = 60, Y = 60, BaseId = "", Opened = true, InView = true, Items = { ["Wood"] = 9 } });
            var stockFacts = new ReportStockFacts { AsOfUnix = T / 1000, Team = t, Chests = rows };
            var chestLines = AIReportStock.ChestLines(stockFacts, TestReportInputs.Esc, includeTeamShown: false);
            AIReportStock.RenderedChestSideIndices(stockFacts, false, out var outLines, out _);
            Program.Check(chestLines.Count == 1 && chestLines[0].Contains("(60,60)")
                && outLines.Count == 1 && outLines[0].X == 60 && outLines[0].Y == 60 && outLines[0].Line == 0 && outLines[0].Items["Wood"] == 9,
                "BSTR-once render. 46 ShownInTeam base chests and inactive outside chest are excluded while active outside chest renders at line 0");
        }

        // BSTR-brief: brief.md matches 1-line chest summary, read time + remaining free slots, role folding, recall, and active outside chest scope
        {
            string br = Src("Tools/ai-bridge/brief.md");
            Program.Check(br.Contains("team.base에 실린 기지 상자는 제외") && br.Contains("상자에 음식 있으면")
                && br.Contains("station:/chest: 식별자는 where 그대로 사용('(X가 봄, 내 기억엔 없음 — 가서 보면 씀)'은 확인 후 사용)")
                && br.Contains("본 기지 상자 합") && br.Contains("(상자 n개)=합산 상자 수")
                && br.Contains("상자 줄 괄호는 읽은 때·남은 칸, 뒤 합은 기지 상자 합(진행 중엔 1줄 접기, 평소엔 용도별 요약·접힌 [안 씀]·[블록]·[설치물]·[장비] 상세는 recall find/about/near 조회)")
                && br.Contains("시야 안·방금 열어 본·지목한 기지 밖 공용 상자") && br.Contains("멀어진 옛 상자는 recall 조회")
                && br.Contains("where 없는 take 대상 전체(기지 상자+시야 안·방금 본 기지 밖 열람")
                && br.Contains("seeds_in_chests 아는 상자(모두 공용)에 마지막으로 열거나 읽었을 때 든 씨앗(기지 상자+시야 안·방금 본 기지 밖)")
                && !br.Contains("식별자는 내 기억에 있어 where에") && !br.Contains("기지 상자(chests)·가방"),
                "BSTR-brief. brief.md specifies 1-line base chest summary, role folding, recall guidance, and active outside chest scope");
        }

        // FieldChars and the wiring of the report
        {
            string j = "\"team\":{\"members\":[],\"base\":[\"공용 상자 1개: a]b\",\"x\"],\"shared\":[]}";
            Program.Check(AIBaseStock.FieldChars(j, "\"base\":[") == "[\"공용 상자 1개: a]b\",\"x\"]".Length && AIBaseStock.FieldChars(j, "\"nope\":[") == 0 && AIBaseStock.FieldChars(null, "x") == 0,
                "BSTR-chars. the size log counts a JSON array field from [ to its ] (a ] inside a string skipped)");
            string sh = Src("Assets/AIPlayerSpike/Scripts/AIShare.WorldBoard.cs"), rep = Src("Assets/AIPlayerSpike/Scripts/AIPlanReport.cs");
            Program.Check(sh.Contains("ms0 => AIMemory.Ago(ms0 / 1000), out TeamBudgetMetrics metrics, ms, AIBaseStockReader.State, AIPlanner.StationBuildsFor, AIChestStock.Parts(), baseFurnaces, coop);")
                && sh.Contains("foreach (var r in BaseChestRows()) k.Add(r.Row.Key);")
                && rep.Contains("AIBaseStockReader.NoteReportSize(reportId, teamJson, baseFields);"),
                "BSTR-wiring. TeamReport passes the table state and stock parts; MyKeys takes the table's keys; Settle notes the report size");
        }
    }
}
