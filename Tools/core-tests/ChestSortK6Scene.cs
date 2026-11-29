// 기지 공용 상자 분류 정리 K6 시험 43 (design.md 8-1 43, 검수 review-k6 L4): the saved states whose report text with the switch off must stay
// byte for byte what the build before K6 made. Only APIs older than K6 are used here, so this file builds on 5bd5291d's Core as it is — the
// fixture (fixtures/sort-k6-off-report.txt) was written by it there (AllText), and SORT-K6 compares the text of today's Core with it.
using System;
using System.Collections.Generic;
using System.Text;

public static class ChestSortK6Scene
{
    internal const long T = 7_000_000_000;
    internal static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ");
    internal static readonly List<ShareBase> Bases = new List<ShareBase> { new ShareBase("base", true, 0, 0), new ShareBase("tile:200,0", false, 200, 0) };

    // one saved state: the first `main` chests of the 18-chest base (ChestSortTests.Base18; the first ten hold things, the last eight are
    // empty) read by the table (stock) or remembered (no stock), an outpost with `outposts` chests, two other members, a furnace and a
    // workbench, one shared item
    internal static ShareBoard SceneBoard(bool stock, out BaseStockState st, int main = 18, int outposts = 3)
    {
        var b = new ShareBoard(); st = stock ? new BaseStockState() : null;
        var mainC = new List<BoardChest>();
        var all = ChestSortTests.Base18();
        for (int i = 0; i < main && i < all.Count; i++)
        {
            var c = all[i];
            var bc = new BoardChest { Key = c.Key, X = c.X, Y = c.Y, Opened = true, Free = c.Free, Slots = c.Slots, SeenBy = "Gemini", SeenMs = T - 60_000, OpenedMs = T - 60_000 };
            foreach (var kv in c.Items) bc.Items[kv.Key] = kv.Value;
            mainC.Add(bc);
        }
        var outp = new List<BoardChest>();
        for (int i = 0; i < outposts; i++) { var oc = new BoardChest { Key = ChestSortTests.K(200 + i, 1), X = 200 + i, Y = 1, Opened = true, Free = 10 + i, Slots = 18, SeenBy = "Grok", SeenMs = T - 90_000, OpenedMs = T - 90_000 }; oc.Items["Coal"] = 5 + i; outp.Add(oc); }
        string Of(int x, int y) => AIBaseStock.BaseOf(Bases, null, x, y);
        if (stock) { AIBaseStock.Apply(b, st, "base", mainC, true, null, Of, T - 3_000); if (outposts > 0) AIBaseStock.Apply(b, st, "tile:200,0", outp, true, null, Of, T - 3_000); }
        else { foreach (var c in mainC) b.PutChest(c); foreach (var c in outp) b.PutChest(c); }
        b.PutStation(new BoardStation { Key = "station:Furnace@2,-1", Kind = "Furnace", X = 2, Y = -1, Process = true, StateKnown = true, StateMs = T - 5_000, SeenMs = T - 5_000, SeenBy = "Gemini", InputItem = "CopperOre", InputN = 8, OutputItem = "CopperBar", OutputN = 2, Coming = 8, Left = 53 });
        b.PutStation(new BoardStation { Key = "station:WoodenWorkBench@-1,2", Kind = "WoodenWorkBench", X = -1, Y = 2, SeenMs = T - 5_000, SeenBy = "Grok" });
        b.PutMember(new BoardMember { Name = "Gemini", Index = 1, Goal = "CopperBar 20", Now = "2/3 smelt CopperOre 20 station:Furnace@2,-1", Where = "base", Ms = T });
        b.PutMember(new BoardMember { Name = "Grok", Index = 2, Goal = "Wood 30", Now = "1/2 gather Wood 30", Where = "tile:200,0", Ms = T });
        return b;
    }
    internal static List<TeamSharedRow> SceneShared() => new List<TeamSharedRow> { new TeamSharedRow { Item = "CopperBar", Related = true, Text = "CopperBar — 지금 9(chest:InventoryChest@2,-2 9), 나올 것 8 | 내가 쓸 수 있는 수 지금 9·다 나오면 17" } };
    internal static readonly List<string> SceneEvents = new List<string>
    {
        "store: 호스트 요청 — CopperOre 12: 지목 chest:-4,1([블록]) → [광물] 2,-2에 넣음",
        "goal_done: gather Wood 10",
    };
    internal static AIPlanQueue ScenePlan()
    {
        var q = new AIPlanQueue();
        q.Set("llm:Claude#3", new List<PlanStep> { new PlanStep("store", "CopperOre", 12, "chest:InventoryChest@-4,1"), new PlanStep("gather", "Wood", 10) });
        return q;
    }
    // the members' own memory keys (the off rows say an identifier only for these; with stock every table chest is one)
    internal static HashSet<string> Mine(bool mine) => mine ? new HashSet<string>(StringComparer.Ordinal) { ChestSortTests.K(-4, 1), ChestSortTests.K(201, 1), "station:Furnace@2,-1" } : new HashSet<string>(StringComparer.Ordinal);
    internal static TeamText SceneTeam(bool stock, Func<ShareBoard, ShareBoard> prep = null, int main = 18, int outposts = 3, bool mine = false, IList<ShareBase> bases = null)
    {
        var b = SceneBoard(stock, out var st, main, outposts); if (prep != null) b = prep(b);
        return AIShareBoard.BuildTeam(b, "Claude", Mine(mine), bases ?? Bases, 0, 0, SceneShared(), "", ms => AIBaseStock.Ago(T, ms), T, st);
    }
    // the off text of the first scene: team (BuildTeam → TeamJson), plan, events — as the report carries them
    internal static string SceneText(bool stock, Func<ShareBoard, ShareBoard> prep = null)
    {
        var t = SceneTeam(stock, prep);
        var sb = new StringBuilder();
        sb.Append(AIShareBoard.TeamJson(t, Esc)).Append('\n');
        sb.Append("\"plan\":").Append(ScenePlan().ReportJson(Esc)).Append('\n');
        sb.Append($"\"events\":[{string.Join(",", SceneEvents.ConvertAll(e => $"\"{Esc(e)}\""))}]").Append('\n');
        return sb.ToString();
    }
    // 검수 L4: the team field and what FitTeam kept — the chars, the drops, the identifiers shown (places / chests leave them out) and the
    // station keys by kind (the place check's snapshot)
    internal static string TeamMeta(TeamText t)
    {
        var ids = new List<string>(t.ShownIds); ids.Sort(StringComparer.Ordinal);
        var kinds = new List<string>(); var ks = new List<string>(t.ShownByKind.Keys); ks.Sort(StringComparer.Ordinal);
        foreach (var k in ks) { var l = new List<string>(t.ShownByKind[k]); l.Sort(StringComparer.Ordinal); kinds.Add($"{k}=[{string.Join(",", l)}]"); }
        return $"chars base {t.BaseChars} members {t.MembersChars} shared {t.SharedChars} · dropped [{string.Join(",", t.Dropped)}] · shown [{string.Join(",", ids)}] · by kind {string.Join(" ", kinds)}\n";
    }
    // every scene: the first (18 + outpost 3: the outpost dropped by the budget) with plan and events; then the base label path (3 main chests +
    // an outpost, both kept), a base near the budget (10), a main base alone; each with the table (basestock.on) and without, with and without
    // memory keys
    internal static string AllText()
    {
        var sb = new StringBuilder();
        sb.Append("[basestock.on, chestsort off]\n").Append(SceneText(true)).Append("[basestock off]\n").Append(SceneText(false));
        foreach (var (main, outp) in new[] { (3, 3), (10, 0), (10, 3), (6, 0) })
            foreach (bool stock in new[] { true, false })
                foreach (bool mine in new[] { false, true })
                {
                    var t = SceneTeam(stock, null, main, outp, mine, outp > 0 ? Bases : new List<ShareBase> { Bases[0] });
                    sb.Append($"[main {main} outpost {outp} {(stock ? "basestock.on" : "basestock off")}{(mine ? " mine" : "")}]\n").Append(AIShareBoard.TeamJson(t, Esc)).Append('\n').Append(TeamMeta(t));
                }
        return sb.ToString();
    }
}
