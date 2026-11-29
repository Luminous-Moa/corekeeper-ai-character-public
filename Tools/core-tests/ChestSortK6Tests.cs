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
    static ShareBoard WithView(ShareBoard b, IEnumerable<string> events, int main = 18)
    {
        var rows = ChestSortTests.Base18().GetRange(0, main);
        b.Sort = AIChestReport.View(rows, Roles18(rows), events);
        return b;
    }
    static TeamText On(int main = 18, int outposts = 0, IEnumerable<string> events = null, bool mine = false) =>
        ChestSortK6Scene.SceneTeam(true, b => WithView(b, events, main), main, outposts, mine, outposts > 0 ? Bases : MainOnly);
    static TeamText Off(int main = 18, int outposts = 0, bool mine = false) => ChestSortK6Scene.SceneTeam(true, null, main, outposts, mine, outposts > 0 ? Bases : MainOnly);
    static int TagChars(ChestTeamView v) { int n = 0; foreach (var kv in v.Tags) n += kv.Value.Length + 1; return n; }

    // ---- 8-1 39: the rule line — only on and Full; always '본 기지' (검수 F2), 'chest 앞 [ ]' (F1); the counts at its end (L1); host words
    static void Rule39()
    {
        string r = AIChestSort.RuleLine(true, true, false), rc = AIChestSort.RuleLine(true, true, false, true, "빈 상자 8"), rh = AIChestSort.RuleLine(true, true, true, true, "빈 상자 8");
        string ru = AIChestSort.RuleLine(true, true, true, true, "빈 상자 18 / 못 본 상자 3");
        Check(AIChestSort.RuleLine(false, true, true, true, "빈 상자 8") == "" && AIChestSort.RuleLine(true, false, true, true, "빈 상자 8") == "", "39 off or not Full: no rule line");
        Check(r == "상자 규칙: chest 앞 [ ]는 용도. 본 기지 넣기·정리는 코드가 용도 상자로(지목 무시). 정리·정비는 물건 옮기기, 상자 더 놓기 아님." && r.Length <= 85,
            $"39 검수 F1 · F2: one rule line — 'chest 앞 [ ]' (the base labels are no role), always '본 기지' (an outpost's / an outside chest stores as named): {r.Length} chars");
        Check(rc == r + " 빈 상자 8." && rh == rc + AIChestSort.RuleHost && rc.Length <= 95 && rh.Length <= 120 && ru.Length <= 135,
            $"39 L1: the counts at its end ({rc.Length} ≤ 95), the host words after them ({rh.Length} ≤ 120; with 못 본 상자 {ru.Length} ≤ 135): '{rh}'");
        Check(r.Contains("(지목 무시)") && !AIChestSort.RuleLine(true, true, false, false).Contains("지목 무시"), "39 the build has K5 — '(지목 무시)' is true and said (left out before K5)");
        var ev = new List<string> { "goal_done: gather Wood 10", "store: 지목 chest:-4,1([블록]) 대신 용도 상자에 넣음 — CopperOre 12→[광물] 2,-2" };
        bool none = AIChestReport.HostEvent(ev);
        ev.Add("share_place: 호스트 요청 — place InventoryChest 건너뜀 — 기지에 빈 상자 8개(-1,-3·-4,0·-5,-2·…). 정리는 물건 옮기기라 상자를 더 놓지 않음. 가방의 InventoryChest는 그대로 둠");
        bool place = AIChestReport.HostEvent(ev);
        bool craft = AIChestReport.HostEvent(new[] { "share_craft: 호스트 요청 — craft InventoryChest 건너뜀 — 못 본 상자 1개 — 먼저 열어 봄." });
        bool store = AIChestReport.HostEvent(new[] { "store: 호스트 요청 — CopperOre 12: 지목 chest:-4,1([블록]) → [광물] 2,-2에 넣음" });
        bool other = AIChestReport.HostEvent(new[] { "host_goal: 호스트 요청 — gather Wood", "plan_step_failed: store … 호스트 요청" });
        Check(!none && place && craft && store && !other && !AIChestReport.HostEvent(null),
            "39 N5: the host words only for a '호스트 요청' store: / share_place: / share_craft: line (not a code line of the LLM's own, not another kind)");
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
        var v = AIChestReport.View(b, t, null);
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
        var tm = On(18, 0, new[] { "goal_done: gather Wood 10" }); var tb = On(18, 3, ChestSortK6Scene.SceneEvents); var ts = On(3, 3, ChestSortK6Scene.SceneEvents); var t6 = On(6, 0);
        Console.WriteLine("    K6 example (18 chests, main base only):\n      " + string.Join("\n      ", tm.Base));
        Console.WriteLine("    K6 example (3 chests + an outpost kept, a host request event):\n      " + string.Join("\n      ", ts.Base));
        Console.WriteLine("    K6 example (6 chests):\n      " + string.Join("\n      ", t6.Base));
        string rule = AIChestSort.RuleLine(true, true, false, true, "빈 상자 8");
        string chestLine = tm.Base.Find(l => l.StartsWith("공용 상자 ", StringComparison.Ordinal)) ?? "";
        Check(tm.Base[0] == rule && !tm.Base.Exists(l => l.StartsWith("용도별", StringComparison.Ordinal)), $"one head line heads team.base (no roles line): '{tm.Base[0]}'");
        Check(chestLine.Contains("[광물] chest:InventoryChest@2,-2 빈 칸 14/18") && chestLine.Contains("[블록] chest:InventoryChest@-4,1 ") && chestLine.Contains(" · chest:InventoryChest@-1,-3 빈 칸 18/18"),
            "the main base's chest part: '[광물] chest:…' on a role chest, a spare as before");
        Check(tb.Base[0] == AIChestSort.RuleLine(true, true, true, true, "빈 상자 8"), $"a host request event → the host words: '{tb.Base[0]}'");
        string outLine = ts.Base.Find(l => l.StartsWith("[전초기지 tile:200,0] 공용 상자", StringComparison.Ordinal)) ?? "", mainLine = ts.Base.Find(l => l.StartsWith("[본 기지] 공용 상자", StringComparison.Ordinal)) ?? "";
        Check(outLine != "" && !outLine.Contains("] chest:") && mainLine.Contains("] chest:InventoryChest@-4,1") && ts.Base[0].StartsWith("상자 규칙: chest 앞 [ ]는 용도. 본 기지", StringComparison.Ordinal),
            "with an outpost kept: its row has no tags (no roles there); the main base's has; the rule says '본 기지' and 'chest 앞' beside the labels");
        // the view null (on, but the main base not Full / its table not Live / its roles not made): team.base off's bytes
        string viewNull = ChestSortK6Scene.SceneText(true, bb => { bb.Sort = null; return bb; });
        Check(viewNull == ChestSortK6Scene.SceneText(true) && AIChestReport.View(ChestSortTests.Base18(), new ChestRoleTable(), null) == null && AIChestReport.View(ChestSortTests.Base18(), null, null) == null && AIChestReport.View(null, Roles18(ChestSortTests.Base18()), null) == null,
            "no view (no roles / no rows) → team.base as off");
        // on − the head line − the tags = off, line for line — every base size, main alone and with the outpost, wherever FitTeam dropped the
        // same (검수 L2: near the budget on drops one step more — Budget below)
        bool same = true; var bad = new List<string>(); int compared = 0;
        for (int n = 1; n <= 18; n++)
            foreach (int o in new[] { 0, 3 })
            {
                var on = On(n, o); var off = Off(n, o); var v = WithView(new ShareBoard(), null, n).Sort;
                if (v == null || string.Join(",", on.Dropped) != string.Join(",", off.Dropped)) continue;
                compared++;
                var strip = on.Base.GetRange(1, on.Base.Count - 1).ConvertAll(l => { foreach (var kv in v.Tags) l = l.Replace(kv.Value + " " + kv.Key + " ", kv.Key + " "); return l; });
                if (string.Join("\n", strip) != string.Join("\n", off.Base) || on.Base[0] != AIChestSort.RuleLine(true, true, false, true, v.Counts)) { same = false; bad.Add($"{n}+{o}"); }
            }
        Check(same && compared >= 28, $"on − the head line − the tags = off, line for line ({compared} of 36 scenes with the same drops){(same ? "" : ": " + string.Join(",", bad))}");
    }

    // ---- 검수 L2 (HEAD: measure; keep the contents the same as off only within the 1,000 chars): the head line's chars stay taken off the
    // base budget. Measured over 72 scenes: where on cuts the contents to '든 것 합' and off does not, showing them as off would take team.base
    // past 1,000 (off + the head line + the tags) — so the cut stays, and the numbers go to impl-k6 11장
    static void Budget()
    {
        var diff = new List<string>(); bool needed = true; int worstAlt = 0;
        for (int n = 1; n <= 18; n++)
            foreach (int o in new[] { 0, 3 })
                foreach (bool mine in new[] { false, true })
                {
                    var on = On(n, o, null, mine); var off = Off(n, o, mine); var v = WithView(new ShareBoard(), null, n).Sort;
                    bool cutOn = on.Dropped.Contains("base.chest_items"), cutOff = off.Dropped.Contains("base.chest_items");
                    int tags = 0; if (v != null) foreach (var it in v.Tags) if (string.Join("\n", off.Base).Contains(it.Key)) tags += it.Value.Length + 1;
                    int alt = off.BaseChars + (v == null ? 0 : on.Base[0].Length + 3 + tags);   // the contents as off: off + the head line + the tags
                    if (cutOn && !cutOff) { diff.Add($"{n}+{o}{(mine ? "m" : "")} off {off.BaseChars} on {on.BaseChars} as-off {alt}"); needed &= alt > AIShareBoard.BaseBudget; worstAlt = Math.Max(worstAlt, alt); }
                    if (o == 0 && !mine) Console.WriteLine($"    L2 main {n,2}: off {off.BaseChars,4}{(cutOff ? " cut" : "    ")} on {on.BaseChars,4}{(cutOn ? " cut" : "    ")} (+{on.BaseChars - off.BaseChars}); contents as off: {alt}");
                }
        Console.WriteLine("    L2 on cut, off not: " + string.Join(" | ", diff));
        Check(needed && diff.Count > 0, $"L2: {diff.Count} scenes cut on and not off; each would go past {AIShareBoard.BaseBudget} with the contents shown (up to {worstAlt}) — the head line stays off the budget");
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
    const string BriefHash = "0707F7DB2FDD77BE0B0A2B95A5839F8BC1DEF7D162F64DD6EEF56AA636F1101A";   // 실패이유 보고 점검 (2026-11-29: recent_failures field line) (was 82971587…). 솥 공용 문구 (2026-11-28: the cook line — who took the dish out, a chest take only when it went to a chest or nobody known) (was F8CA3C4E…). 솥 공용 (2026-11-28 on 145536ef: places pot '(본 요리 솥, 모두 공용)', the cook line shared, the cook where words) (was 495F4FE1…). 상자공용 6 (2026-11-28: station "본 제작대, 모두 공용") (was CA75E715…). 상자공용 5 (2026-11-28 on f6ddfeb0: places — no "제작대는 내가 놓았는지") (was 50AE66AD…). 상자공용 4 (2026-11-28 on 04d39a46: chests — no placer, many chests all by area) (was 7E7D72A4…). 상자공용 (2026-11-28 on 04d39a46: places — "제작대는 내가 놓았는지", chests say no placer) (was DB2F5D74…). lasting state (2026-11-28 on 04d39a46: the section "오래 가는 것" before the memory section) (was 4604B397…). // 첫채집 (2026-11-27 on b42f8ee6: the trigger list's rare_find and the find_alert field line) (was 2FCDDEF4…). // 기지 선택 base 통일 (2026-11-26 on 74ccf6c7: base is the main base wherever I stand, unlike base:main a chest may be prepared) (was 195DA020…). 기지 선택 검수 고침 (basepick fix, 2026-11-26 on 74ccf6c7: base is the main base, the omitted where starts at the base I stand in, the role note on the main base) (was 88832B65…). 기지 선택 (basepick, 2026-11-26 on 6c59ec80: chest_ids base:main · base:tile:x,y, store/take in that base only, no chest prepared, the examples) (was 495358A6…). 분해대 되찾기 자동 검수 고침 (salvtake 하-2, restacked 2026-11-26 on 98d36065: which refusals take back, bag-room refusal keeps the goal, the program takes back the same way) (was 68B41C65…). 분해대 되찾기 자동 (salvtake, restacked 2026-11-26 on 98d36065: the salvage take-back sentence — the program takes the put item back under any goal) (was 1CA5F4C2…). hpeat3 (2026-11-26, on b7da77d9: line 5 — no hunger eat in a fight the combat rules hold) (was 3810740A…). 문구 BC 검수 고침 on afbb1b02 (2026-11-25: extra as the code takes it, salvage reclaim, idle work) (was F48FE32E…). 문구 L31 on afbb1b02 (2026-11-25: inventory_actions operations = the goal.do ones) (was 78EFC261…). 문구 BC 고침 on afbb1b02 (2026-11-25: L1 frame, L3 extra, L21 valuable, L25 hunger, L14 grave, L12 salvage, L20 avoid/extra/step shapes) (was 82CB6550…). crossfill2 X8 기본 켬 (2026-11-25: bag_storable "블록은 건너기용으로 200개까지 들고 다님", the goto line "기지 밖 물·구덩이는 … 메우며 건넌다") on 86976238 (was DD657E27…). 기억고침묶음 6 (the goal line "동사: …") on 611c8133 (merged brief.md; was 0721C939…). 기억고침묶음 3 (the when line "kind는 near의 사건 칸 이름(…)과 같다") on 611c8133 (merged brief.md; was 273C4309… on 611c8133). Complete brief text after 문구 고침 검수 (2026-11-24: I1 spare tools from the bag, S1·S2·S4; was 610210… after 문구 불일치 조사 A항목, the script-owned steps said as the rules do; was F85D3A13… after memsmallfix review 중-1, 2026-11-23: the index sentence without 상자; 2D3FFAC7… memsmallfix on 채팅-글자수, C42FD377… after 채팅-글자수) (UTF-8, LF, BOM excluded).
    static void Wiring42()
    {
        string cr = Src("AIShare.ChestReport.cs"), rep = Src("AIPlanReport.cs"), ab = Src("AIBase.cs"), board = Src("Core/AIShareBoard.cs"), share = Src("AIShare.WorldBoard.cs");
        string Body(string s, string head) { int at = s.IndexOf(head, StringComparison.Ordinal); return at < 0 ? "" : s.Substring(at, Math.Min(400, s.Length - at)); }
        Check(Body(cr, "public static void ChestSortTeamPrep(").Contains("{\n        if (!AITestSwitches.ChestSortActive) { if (Board.Sort != null) Board.Sort = null; return; }")
              && Body(cr, "public static string ChestRoleWord(").Contains("{\n        if (!AITestSwitches.ChestSortActive) return \"\";"),
            "42 both game entries return first when off (no fact read, Board.Sort null, the role word \"\")");
        int read = rep.IndexOf("AIBaseStockReader.ReadDue(server, \"report\")", StringComparison.Ordinal), prep = rep.IndexOf("AIShare.ChestSortTeamPrep(", StringComparison.Ordinal), team = rep.IndexOf("AIShare.TeamReport(", StringComparison.Ordinal);
        Check(read > 0 && prep > read && team > prep, "42 the report sets the view after the table read and before the team field (this report's events)");
        Check(ab.Contains("$\"{AIShare.ChestRoleWord(c.id, c.tile.x, c.tile.y)}{c.id} ({c.tile.x},{c.tile.y})"), "C'6 the on-site chest line's role word ahead (\"\" off)");
        int sets = 0; foreach (var path in Directory.GetFiles(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", SearchOption.AllDirectories)) { string s = File.ReadAllText(path); int i = 0; while ((i = s.IndexOf("Board.Sort = ", i, StringComparison.Ordinal)) >= 0) { sets++; i++; if (!path.EndsWith("AIShare.ChestReport.cs", StringComparison.Ordinal)) sets += 100; } }
        Check(sets == 4, $"42 Board.Sort is set only in AIShare.ChestReport.cs ({sets})");
        Check(board.Contains("if (sort == null) return FitTeam(members, BaseRows(b, mine, bases, fromX, fromY, ago, me, nowMs, stock), shared, mineOwed);")
              && board.Contains("parts.Add($\"{(i.Tag == \"\" ? \"\" : i.Tag + \" \")}{i.Key} {i.State}\")"),
            "42 BuildTeam with no view: the old call as it was; a part with no tag: the old words");
        Check(!share.Contains("AIChestSort.") && !share.Contains("AIChestReport.") && share.Contains("ms => AIMemory.Ago(ms / 1000), NowMs, AITestSwitches.BaseStock ? AIBaseStockReader.State : null);"),
            "42 AIShare.cs's team field as it was (TeamReport's BuildTeam line unchanged; the view comes on the board)");
        // 43 · N5: check the complete current brief text and keep chat wording out of the chest-report code
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")).Replace("\r\n", "\n");
        string unchanged = brief.Replace("코어 구역 귀환 지점(0,0). 코어 본체의 위치는 지도에서 따로 읽음", "코어(0,0)");
        string hash; using (var sha = System.Security.Cryptography.SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(unchanged))).Replace("-", "");
        Check(hash == BriefHash && !brief.Contains("상자 규칙") && !brief.Contains("chest 앞 [ ]"), $"43 complete brief.md matches the pinned hash (sha256 {hash})");
        string core = Src("Core/AIChestReport.cs");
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
