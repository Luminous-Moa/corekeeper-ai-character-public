// 기지 공용 상자 분류 정리 K6 (2026-11-16, work/2026-11/2026-11-15-상자분류정리/design.md 6장 · 7-2 K6 · 8-1 39 ~ 43, 검수 review-k6 F1 · F2 · L1 ~
// L4): what the LLM sees — the one head line (the rule, the main base's chest counts, the host words), the chest tags, off = the bytes before.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

public static class ChestSortK6Tests
{
    static void Check(bool ok, string what) => Program.Check(ok, "SORT K6 " + what);
    const long T = ChestSortK6Scene.T;
    static string K(int x, int y) => ChestSortTests.K(x, y);
    static string Esc(string s) => ChestSortK6Scene.Esc(s);
    static List<ShareBase> Bases => ChestSortK6Scene.Bases;
    static readonly List<ShareBase> MainOnly = new List<ShareBase> { new ShareBase("base", true, 0, 0) };
    static string Golden => Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "sort-k6-off-report.txt");

    public static void Run()
    {
        Off43();
        Rule39();
        Counts40();
        Tags41();
        Team();
        Budget();
        HostSetM3();
        Wiring42();
    }

    static readonly Func<string, int> G = ChestSortTests.GroupOf, St = ChestSortTests.StackOf;
    static ChestRoleTable Roles18(List<SortChest> b) => AIChestSort.Assign(b, true, null, G, St);
    // the view of the first `main` chests of the 18-chest base (as the scene's board has them)
    static ShareBoard WithView(ShareBoard b, bool hostEvent, int main = 18)
    {
        var rows = ChestSortTests.Base18().GetRange(0, main);
        b.Sort = AIChestReport.View(rows, Roles18(rows), hostEvent);
        return b;
    }
    static TeamText On(int main = 18, int outposts = 0, bool hostEvent = false, bool mine = false) =>
        ChestSortK6Scene.SceneTeam(true, b => WithView(b, hostEvent, main), main, outposts, mine, outposts > 0 ? Bases : MainOnly);
    static TeamText Off(int main = 18, int outposts = 0, bool mine = false) => ChestSortK6Scene.SceneTeam(true, null, main, outposts, mine, outposts > 0 ? Bases : MainOnly);
    static int TagChars(ChestTeamView v) { int n = 0; foreach (var kv in v.Tags) n += kv.Value.Length + 1; return n; }

    // ---- 8-1 39: the head line — counts and host change signal only (rule prose lives in brief.md)
    static void Rule39()
    {
        var vNo = AIChestReport.View(ChestSortTests.Base18(), Roles18(ChestSortTests.Base18()), false);
        var vYes = AIChestReport.View(ChestSortTests.Base18(), Roles18(ChestSortTests.Base18()), true);
        var vUnseen = new ChestTeamView { Counts = "빈 상자 18 / 못 본 상자 3", HostEvent = true };
        Check(AIChestReport.Head(null) == "" && AIChestReport.Head(new ChestTeamView()) == "", "39 null or empty view: no head line");
        Check(AIChestReport.Head(vNo) == "본 기지 상자: 빈 상자 8" && !AIChestReport.Head(vNo).Contains("상자 규칙"),
            $"39 head line carries counts only (no rule prose): '{AIChestReport.Head(vNo)}'");
        Check(!vNo.HostEvent && vYes.HostEvent && AIChestReport.Head(vYes) == "본 기지 상자: 빈 상자 8 · 호스트 요청 변경 있음"
              && AIChestReport.Head(vUnseen) == "본 기지 상자: 빈 상자 18 / 못 본 상자 3 · 호스트 요청 변경 있음",
            $"39 host event flag appends signal without parsing event strings: '{AIChestReport.Head(vYes)}'");
    }

    // ---- 8-1 40 (검수 L1, HEAD 결정): no free slots per group — the counts only: empty chests (opened, not keep), chests not seen
    static void Counts40()
    {
        var b = ChestSortTests.Base18(); var t = Roles18(b);
        Check(AIChestReport.Counts(b, t) == "빈 상자 8", $"40 the 18-chest base: '{AIChestReport.Counts(b, t)}'");
        var b2 = ChestSortTests.Base18(); var t2 = Roles18(b2);
        string emptyKey = b2.Find(c => c.Empty && t2.Spare(c.Key)).Key;
        t2 = AIChestRoles.SetKeep(t2, b2, emptyKey, true, 0);
        b2.Find(c => t2.Rank(c.Key, 1) == 2).Opened = false;
        var b3 = ChestSortTests.Base18(); b3.Find(c => c.Empty).Opened = false;   // an empty one not seen is no empty chest
        Check(AIChestReport.Counts(b2, t2) == "빈 상자 7 / 못 본 상자 1" && AIChestReport.Counts(b3, Roles18(b3)) == "빈 상자 7 / 못 본 상자 1" && AIChestReport.Counts(null, t) == "",
            $"40 a keep chest is not counted; a chest not seen apart: '{AIChestReport.Counts(b2, t2)}'");
    }

    // ---- 8-1 41: the tags — role chests only, the second's number, [뺌], none on a spare; with the counts about 80 chars on the 18 chests (N4)
    static void Tags41()
    {
        var b = ChestSortTests.Base18(); var t = Roles18(b);
        var tags = AIChestReport.Tags(b, t);
        bool spareNone = true, roleAll = true;
        foreach (var c in b) { bool has = tags.ContainsKey(c.Key); if (t.Spare(c.Key)) spareNone &= !has; else roleAll &= has && tags[c.Key] == t.Label(c.Key); }
        var v = AIChestReport.View(b, t, false);
        int tagChars = TagChars(v), counts = v.Counts.Length + 2;   // " " + counts + "."
        Check(spareNone && roleAll && tags[K(2, -2)] == "[광물]" && tags[K(-4, 1)] == "[블록]",
            $"41 tags on the role chests only ({tags.Count} of 18; spares none): {string.Join(" ", new SortedDictionary<string, string>(tags).Values)}");
        Check(tagChars + counts <= 80, $"41 N4: the counts {counts} + the tags {tagChars} = {tagChars + counts} chars on the 18 chests (≤ 80; the rule line apart)");
        var t2 = AIChestRoles.SetKeep(Roles18(b), b, K(-5, 1), true, 0);
        Check(AIChestReport.Tag(t2, K(-5, 1)) == "[뺌]" && AIChestReport.Tag(t2, "chest:InventoryChest@99,99") == "" && AIChestReport.Tag(null, K(2, -2)) == "", "41 [뺌]; a chest the roles do not know, no roles: no tag");
        var t3 = Roles18(b); AIChestSort.TakeSpare(t3, K(-5, -2), ChestGroup.Mineral);
        Check(AIChestReport.Tag(t3, K(-5, -2)) == "[광물3]", $"41 a spare given 광물 is its next chest: {AIChestReport.Tag(t3, K(-5, -2))}");
        var three = new List<SortChest> { ChestSortTests.C(K(0, 0), 0, 0, ("CopperOre", 10)), ChestSortTests.C(K(1, 0), 1, 0, ("Mushroom", 5)), ChestSortTests.C(K(2, 0), 2, 0, ("TinSword", 1)) };
        Check(AIChestReport.Tag(Roles18(three), K(0, 0)) == "[광물·블록·재료]", "41 k < 6: a bundle chest's tag says its groups");
    }

    // ---- the team field: on — the head line first, the tags in the main base's chest part; an outpost's rows none; host words
    static void Team()
    {
        var tm = On(18, 0, false); var tb = On(18, 3, true); var ts = On(3, 3, true); var t6 = On(6, 0);
        Console.WriteLine("    K6 example (18 chests, main base only):\n      " + string.Join("\n      ", tm.Base));
        Console.WriteLine("    K6 example (3 chests + an outpost kept, a host request event):\n      " + string.Join("\n      ", ts.Base));
        Console.WriteLine("    K6 example (6 chests):\n      " + string.Join("\n      ", t6.Base));
        string head = "본 기지 상자: 빈 상자 8";
        string chestLine = tm.Base.Find(l => l.StartsWith("공용 상자 ", StringComparison.Ordinal)) ?? "";
        Check(tm.Base[0] == head && !tm.Base.Exists(l => l.StartsWith("용도별", StringComparison.Ordinal)), $"one head line heads team.base (no roles line): '{tm.Base[0]}'");
        Check(chestLine.Contains("[광물] chest:InventoryChest@2,-2 빈 칸 14/18") && chestLine.Contains("[블록] chest:InventoryChest@-4,1 ") && chestLine.Contains(" · chest:InventoryChest@-1,-3 빈 칸 18/18"),
            "the main base's chest part: '[광물] chest:…' on a role chest, a spare as before");
        Check(tb.Base[0] == "본 기지 상자: 빈 상자 8 · 호스트 요청 변경 있음", $"a host request event → the host signal: '{tb.Base[0]}'");
        string outLine = ts.Base.Find(l => l.StartsWith("[전초기지 tile:200,0] 공용 상자", StringComparison.Ordinal)) ?? "", mainLine = ts.Base.Find(l => l.StartsWith("[본 기지] 공용 상자", StringComparison.Ordinal)) ?? "";
        Check(outLine != "" && !outLine.Contains("] chest:") && mainLine.Contains("] chest:InventoryChest@-4,1") && ts.Base[0].StartsWith("본 기지 상자: ", StringComparison.Ordinal),
            "with an outpost kept: its row has no tags (no roles there); the main base's has; the head says '본 기지 상자:'");
        // the view null (on, but the main base not Full / its table not Live / its roles not made): team.base off's bytes
        string viewNull = ChestSortK6Scene.SceneText(true, bb => { bb.Sort = null; return bb; });
        Check(viewNull == ChestSortK6Scene.SceneText(true) && AIChestReport.View(ChestSortTests.Base18(), new ChestRoleTable(), false) == null && AIChestReport.View(ChestSortTests.Base18(), null, false) == null && AIChestReport.View(null, Roles18(ChestSortTests.Base18()), false) == null,
            "no view (no roles / no rows) → team.base as off");
        // on − the head line − the tags = off, line for line — every base size, main alone and with the outpost, wherever FitTeam dropped the
        // same (검수 L2: near the budget on drops one step more — Budget below)
        bool same = true; var bad = new List<string>(); int compared = 0;
        for (int n = 1; n <= 18; n++)
            foreach (int o in new[] { 0, 3 })
            {
                var on = On(n, o); var off = Off(n, o); var v = WithView(new ShareBoard(), false, n).Sort;
                if (v == null || string.Join(",", on.Dropped) != string.Join(",", off.Dropped)) continue;
                compared++;
                var strip = on.Base.GetRange(1, on.Base.Count - 1).ConvertAll(l => { foreach (var kv in v.Tags) l = l.Replace(kv.Value + " " + kv.Key + " ", kv.Key + " "); return l; });
                if (string.Join("\n", strip) != string.Join("\n", off.Base) || on.Base[0] != AIChestReport.Head(v)) { same = false; bad.Add($"{n}+{o}"); }
            }
        Check(same && compared >= 28, $"on − the head line − the tags = off, line for line ({compared} of 36 scenes with the same drops){(same ? "" : ": " + string.Join(",", bad))}");
    }

    // ---- 검수 L2: the head line's chars stay taken off the base budget. A table base's chest line is its sum part (본 기지 상자 합) whatever
    // the size, so neither on nor off cuts a table base's contents: over the 72 scenes no scene is cut on and not off
    static void Budget()
    {
        var diff = new List<string>(); bool needed = true; int worstAlt = 0;
        for (int n = 1; n <= 18; n++)
            foreach (int o in new[] { 0, 3 })
                foreach (bool mine in new[] { false, true })
                {
                    var on = On(n, o, false, mine); var off = Off(n, o, mine); var v = WithView(new ShareBoard(), false, n).Sort;
                    bool cutOn = on.Dropped.Contains("base.chest_items"), cutOff = off.Dropped.Contains("base.chest_items");
                    int tags = 0; if (v != null) foreach (var it in v.Tags) if (string.Join("\n", off.Base).Contains(it.Key)) tags += it.Value.Length + 1;
                    int alt = off.BaseChars + (v == null ? 0 : on.Base[0].Length + 3 + tags);   // the contents as off: off + the head line + the tags
                    if (cutOn && !cutOff) { diff.Add($"{n}+{o}{(mine ? "m" : "")} off {off.BaseChars} on {on.BaseChars} as-off {alt}"); needed &= alt > AIShareBoard.BaseBudget; worstAlt = Math.Max(worstAlt, alt); }
                    if (o == 0 && !mine) Console.WriteLine($"    L2 main {n,2}: off {off.BaseChars,4}{(cutOff ? " cut" : "    ")} on {on.BaseChars,4}{(cutOn ? " cut" : "    ")} (+{on.BaseChars - off.BaseChars}); contents as off: {alt}");
                }
        Console.WriteLine("    L2 on cut, off not: " + string.Join(" | ", diff));
        Check(needed && diff.Count == 0, $"L2: {diff.Count} scenes cut on and not off — a table base's line is its sum, never cut (the head line stays off the budget){(diff.Count > 0 ? ": " + string.Join(" | ", diff) : "")}");
    }

    // ---- review-k34 M3 (K6 shows the ranks): /ai 상자 용도 정함 packs the groups the chest leaves — [광물] first chest set to [블록] → [광물2] becomes [광물]
    static void HostSetM3()
    {
        var b = ChestSortTests.Base18(); var t = Roles18(b);
        AIChestSort.TakeSpare(t, K(-5, -2), ChestGroup.Mineral);   // one more 광물 chest
        string before = AIChestRoles.Text(t, b);
        t = AIChestRoles.HostSet(t, K(2, -2), ChestGroup.Block, 0);
        var ranks = new List<int>(); foreach (var c in b) if (t.Rank(c.Key, ChestGroup.Mineral) > 0) ranks.Add(t.Rank(c.Key, ChestGroup.Mineral));
        ranks.Sort(); bool packed = ranks.Count >= 1; for (int i = 0; i < ranks.Count; i++) packed &= ranks[i] == i + 1;
        Check(packed && t.Label(K(2, -2)) == "[블록]" && t.Label(K(-4, 1)) == "[블록2]",
            $"M3 정함 [광물] 2,-2 → [블록]: the 광물 chests left ranked 1..{ranks.Count} (a [광물] again), the old [블록] -4,1 → {t.Label(K(-4, 1))} — before {before} / after {AIChestRoles.Text(t, b)}");
    }

    // ---- 8-1 42: every K6 entry behind ChestSortActive; the report builders off as before; the brief untouched (43: its hash)
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    const string BriefHash = "4F8BBB670B17ED0712AEEF187193FA15A9C2B50873DE5019D44354AE58085214";   // sha256 of the complete brief.md (43)
    static void Wiring42()
    {
        string cr = Src("AIShare.ChestReport.cs"), rep = Src("AIReportGather.cs"), ab = Src("AIBase.cs"), board = Src("Core/AIShareBoard.cs"), share = Src("AIShare.WorldBoard.cs");
        string Body(string s, string head) { int at = s.IndexOf(head, StringComparison.Ordinal); return at < 0 ? "" : s.Substring(at, Math.Min(400, s.Length - at)); }
        Check(Body(cr, "public static void ChestSortTeamPrep(").Contains("{\n        if (!AITestSwitches.ChestSortActive) { if (Board.Sort != null) Board.Sort = null; return; }")
              && Body(cr, "public static string ChestRoleWord(").Contains("{\n        if (!AITestSwitches.ChestSortActive) return \"\";"),
            "42 both game entries return first when off (no fact read, Board.Sort null, the role word \"\")");
        int read = rep.IndexOf("AIBaseStockReader.ReadDue(server, \"report\")", StringComparison.Ordinal), prep = rep.IndexOf("AIShare.ChestSortTeamPrep(", StringComparison.Ordinal), team = rep.IndexOf("AIShare.TeamGather(", StringComparison.Ordinal);
        Check(read > 0 && prep > read && team > prep, "42 the report sets the view after the table read and before the team field (this report's events)");
        Check(ab.Contains("$\"{AIShare.ChestRoleWord(c.id, c.tile.x, c.tile.y)}{c.id} ({c.tile.x},{c.tile.y})"), "C'6 the on-site chest line's role word ahead (\"\" off)");
        int sets = 0; foreach (var path in Directory.GetFiles(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", SearchOption.AllDirectories)) { string s = File.ReadAllText(path); int i = 0; while ((i = s.IndexOf("Board.Sort = ", i, StringComparison.Ordinal)) >= 0) { sets++; i++; if (!path.EndsWith("AIShare.ChestReport.cs", StringComparison.Ordinal)) sets += 100; } }
        Check(sets == 4, $"42 Board.Sort is set only in AIShare.ChestReport.cs ({sets})");
        Check(board.Contains("if (sort == null) return FitTeam(members, BaseRows(b, mine, bases, fromX, fromY, ago, me, nowMs, stock, parts), shared, mineOwed);")
              && board.Contains("parts.Add($\"{(i.Tag == \"\" ? \"\" : i.Tag + \" \")}{i.Key} {i.State}\")"),
            "42 BuildTeam with no view: the old call as it was; a part with no tag: the old words");
        Check(!share.Contains("AIChestSort.") && !share.Contains("AIChestReport.") && share.Contains("ms => AIMemory.Ago(ms / 1000), NowMs, AIBaseStockReader.State, AIPlanner.StationBuildsFor, AIChestStock.Parts());"),
            "42 AIShare.cs's team field passes the base stock table and parts");
        // 43 · N5: check the complete current brief text and keep chat wording out of the chest-report code
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")).Replace("\r\n", "\n");
        string unchanged = brief.Replace("코어 구역 귀환 지점(0,0). 코어 본체의 위치는 지도에서 따로 읽음", "코어(0,0)");
        string hash; using (var sha = System.Security.Cryptography.SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(unchanged))).Replace("-", "");
        string core = Src("Core/AIChestReport.cs");
        Check(hash == BriefHash && brief.Contains("chest 앞 [ ]는 용도") && !core.Contains("상자 규칙:"), $"43 complete brief.md matches the pinned hash (sha256 {hash}) and carries chest sorting rules outside report code");
        Check(!core.Contains("AIPlayerSpikeMod.Reply") && !cr.Contains("AIPlayerSpikeMod.Reply") && !cr.Contains("Say(") && !core.Contains("Say("), "N5 the code says no chat words (the rule line tells the LLM to)");
    }

    // ---- 8-1 43 (검수 L4): the saved states' report text with the switch off, byte for byte as the build before K6 (5bd5291d) made it — the
    // fixture was written by ChestSortK6Scene.AllText on 5bd5291d's Core (impl-k6 11장): the outpost label path, a base near the budget, the
    // identifiers shown and the station snapshot (ShownIds / ShownByKind), the chars and drops of FitTeam
    static void Off43()
    {
        string now = ChestSortK6Scene.AllText();
        if (!File.Exists(Golden)) { File.WriteAllText(Golden, now, new UTF8Encoding(false)); Check(false, $"43 golden written ({Golden}) — run again"); return; }
        string old = File.ReadAllText(Golden, Encoding.UTF8).Replace("\r\n", "\n");   // a checkout may give the file CRLF (core.autocrlf)
        int at = 0; while (at < now.Length && at < old.Length && now[at] == old[at]) at++;
        Check(now == old, $"43 off: {now.Split('\n').Length - 1} lines of team · plan · events · ShownIds · drops, bytes as the build before K6 ({now.Length} chars{(now == old ? "" : $", differs at {at}: …{now.Substring(Math.Max(0, at - 40), Math.Min(80, now.Length - Math.Max(0, at - 40)))}")})");
    }
}
