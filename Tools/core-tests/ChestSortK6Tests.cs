// 기지 공용 상자 분류 정리 K6 (2026-11-16, work/2026-11/2026-11-15-상자분류정리/design.md 6장 · 7-2 K6 · 8-1 39 ~ 43, 검수 review-k6 F1 · F2 · L1 ~
// L4): what the LLM sees — the one head line (how full the main base's chests are, the host words), the chest tags, off = the bytes before.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

public static class ChestSortK6Tests
{
    static void Check(bool ok, string what) => Program.Check(ok, "SORT K6 " + what);
    const long T = ChestSortK6Scene.T;
    static string K(int x, int y) => ChestSortTests.K(x, y);
    static string Esc(string s) => ChestSortK6Scene.Esc(s);
    static List<ShareBase> Bases => ChestSortK6Scene.Bases;
    static readonly List<ShareBase> MainOnly = new List<ShareBase> { new ShareBase("base", true, 0, 0) };

    public static void Run()
    {
        Off43();
        Rule39();
        Counts40();
        NoWayHead();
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
    // the head line of the first `main` chests of the 18-chest base
    static string HeadOf(int main = 18, bool hostEvent = false)
    {
        var rows = ChestSortTests.Base18().GetRange(0, main);
        return AIChestReport.HeadText(new TeamChestHeadFact { Fill = ChestFill.Of(ChestSortTests.OnBoard(rows), Roles18(rows)), HostEvent = hostEvent });
    }
    static TeamFacts On(int main = 18, int outposts = 0, bool hostEvent = false, bool mine = false) =>
        ChestSortK6Scene.SceneTeam(true, b => WithView(b, hostEvent, main), main, outposts, mine, outposts > 0 ? Bases : MainOnly);
    static TeamFacts Off(int main = 18, int outposts = 0, bool mine = false) => ChestSortK6Scene.SceneTeam(true, null, main, outposts, mine, outposts > 0 ? Bases : MainOnly);
    static int TagChars(ChestTeamView v) { int n = 0; foreach (var kv in v.Tags) n += kv.Value.Length + 1; return n; }

    // ---- 8-1 39: the head line — counts and host change signal only (rule prose lives in brief.md)
    static void Rule39()
    {
        var vNo = AIChestReport.View(ChestSortTests.Base18(), Roles18(ChestSortTests.Base18()), false);
        var vYes = AIChestReport.View(ChestSortTests.Base18(), Roles18(ChestSortTests.Base18()), true);
        var none = new Dictionary<string, BoardChest>();
        List<TeamChestHeadFact> Applied(ChestTeamView v) => AIChestReport.Apply(new List<TeamBaseRow>(), v, none);
        Check(AIChestReport.HeadText(null) == "" && Applied(null).Count == 0 && Applied(new ChestTeamView()).Count == 0, "39 null or empty view: no head line");
        string head = HeadOf(); var hostOnly = Applied(new ChestTeamView { HostEvent = true });
        Check(head.StartsWith("본 기지 상자 18개: 324칸 중 ", StringComparison.Ordinal) && head.EndsWith(" · 통째로 빈 상자 8개", StringComparison.Ordinal) && !head.Contains("상자 규칙"),
            $"39 the head line says how full the chests are (no rule prose): '{head}'");
        Check(!vNo.HostEvent && vYes.HostEvent && HeadOf(18, true) == head + " · 호스트 요청 변경 있음" && hostOnly.Count == 1 && AIChestReport.HeadText(hostOnly[0]) == "본 기지 상자: 호스트 요청 변경 있음",
            $"39 host event flag appends signal without parsing event strings: '{HeadOf(18, true)}'");
    }

    // ---- 8-1 40: how full — every seen chest's slots, the [안 씀] part said; whole empty chests without [안 씀] · [뺌]; chests not seen apart; a 0 part left out
    static void Counts40()
    {
        string Text(ChestRoleTable t, params SortChest[] rows) => ChestFill.Of(ChestSortTests.OnBoard(rows), t).Text;
        SortChest R(int x, int free, bool opened = true, params (string item, int n)[] items) { var c = ChestSortTests.C(K(x, 0), x, 0, items); c.Slots = 18; c.Free = free; c.Opened = opened; return c; }
        var was = ChestRoleTable.UnusedOn; ChestRoleTable.UnusedOn = true;
        try
        {
            var t = new ChestRoleTable { Assigned = true };
            t.Of(K(1, 0)).R[ChestGroup.Block] = 1; var u = t.Of(K(2, 0)); u.Keep = true; u.Unused = true; t.Of(K(3, 0)).Keep = true;
            string all = Text(t, R(1, 4, true, ("Wood", 1)), R(2, 18), R(3, 18), R(4, 18), R(5, 0, false));
            Check(all == "본 기지 상자 5개: 72칸 중 14칸 참(19%) · 빈칸 58([안 씀] 18 포함) · 통째로 빈 상자 1개 · 못 본 상자 1개", $"40 every part: '{all}'");
            string full = Text(t, R(1, 0, true, ("Wood", 1))), some = Text(t, R(1, 5, true, ("Wood", 1))), unseen = Text(t, R(5, 0, false));
            Check(full == "본 기지 상자 1개: 18칸 중 18칸 참(100%)" && some == "본 기지 상자 1개: 18칸 중 13칸 참(72%) · 빈칸 5" && unseen == "본 기지 상자 1개 · 못 본 상자 1개",
                $"40 the parts that are 0 are left out: '{full}' / '{some}' / '{unseen}'");
        }
        finally { ChestRoleTable.UnusedOn = was; }
    }

    // ---- the head line and the chest line's '남은 칸' are of the same chests: one with no way is in neither
    static void NoWayHead()
    {
        SortChest R(int x, int free, string item) { var c = ChestSortTests.C(K(x, 0), x, 0, (item, 10)); c.Slots = 18; c.Free = free; return c; }
        var rows = new List<SortChest> { R(1, 0, "CopperOre"), R(2, 5, "Mushroom"), R(3, 17, "TinSword") };
        (string head, string chests) Lines(bool wall)
        {
            var b = new ShareBoard(); foreach (var c in ChestSortTests.OnBoard(rows)) b.PutChest(c);
            b.Sort = AIChestReport.View(rows, Roles18(rows), false);
            var stock = new List<StockChest>();
            foreach (var c in rows)
            {
                var sc = new StockChest { Key = c.Key, X = c.X, Y = c.Y, BaseId = "base", FromTable = true, Opened = true, Free = c.Free, Slots = c.Slots };
                foreach (var kv in c.Items) sc.Items[kv.Key] = kv.Value;
                if (wall && c.X == 3) sc.Way = new ChestWay(true, T / 1000 - 60, false, 0, 0, "벽");
                stock.Add(sc);
            }
            var parts = new List<StockPart> { AIStockScope.Part(AIStockScope.BaseKey("base"), AIStockScope.BaseLabel("base", true), stock, true) };
            var lines = AIShareBoard.RenderBaseLines(AIShareBoard.BuildTeam(b, "Claude", new HashSet<string>(), MainOnly, 0, 0, new List<TeamSharedRow>(), null, ms => "", T, parts: parts));
            return (lines[0], lines.Find(l => l.StartsWith("공용 상자 ", StringComparison.Ordinal)) ?? "");
        }
        var open = Lines(false); var walled = Lines(true);
        Check(open.head == "본 기지 상자 3개: 54칸 중 32칸 참(59%) · 빈칸 22" && open.chests.Contains("· 남은 칸 22"), $"40 every chest with a way: '{open.head}' / '{open.chests}'");
        Check(walled.head == "본 기지 상자 2개: 36칸 중 31칸 참(86%) · 빈칸 5" && walled.chests.Contains("· 남은 칸 5"), $"40 a chest with no way is out of both lines: '{walled.head}' / '{walled.chests}'");
    }

    // ---- 8-1 41: the tags — role chests only, the second's number, [뺌], none on a spare
    static void Tags41()
    {
        var b = ChestSortTests.Base18(); var t = Roles18(b);
        var tags = AIChestReport.Tags(b, t);
        bool spareNone = true, roleAll = true;
        foreach (var c in b) { bool has = tags.ContainsKey(c.Key); if (t.Spare(c.Key)) spareNone &= !has; else roleAll &= has && tags[c.Key] == t.Label(c.Key); }
        var v = AIChestReport.View(b, t, false);
        int tagChars = TagChars(v);
        Check(spareNone && roleAll && tags[K(2, -2)] == "[광물]" && tags[K(-4, 1)] == "[블록]",
            $"41 tags on the role chests only ({tags.Count} of 18; spares none): {string.Join(" ", new SortedDictionary<string, string>(tags).Values)}");
        Check(tagChars <= 72, $"41 N4: the tags take {tagChars} chars on the 18 chests");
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
        var tmBase = AIShareBoard.RenderBaseLines(tm); var tbBase = AIShareBoard.RenderBaseLines(tb); var tsBase = AIShareBoard.RenderBaseLines(ts); var t6Base = AIShareBoard.RenderBaseLines(t6);
        Console.WriteLine("    K6 example (18 chests, main base only):\n      " + string.Join("\n      ", tmBase));
        Console.WriteLine("    K6 example (3 chests + an outpost kept, a host request event):\n      " + string.Join("\n      ", tsBase));
        Console.WriteLine("    K6 example (6 chests):\n      " + string.Join("\n      ", t6Base));
        string head = HeadOf();
        string chestLine = tmBase.Find(l => l.StartsWith("공용 상자 ", StringComparison.Ordinal)) ?? "";
        Check(head.StartsWith("본 기지 상자 18개: ", StringComparison.Ordinal) && tmBase[0] == head && !tmBase.Exists(l => l.StartsWith("용도별", StringComparison.Ordinal)), $"one head line heads team.base (no roles line): '{tmBase[0]}'");
        Check(chestLine.StartsWith("공용 상자 18개(3초 전 읽음) · 남은 칸 ", StringComparison.Ordinal) && chestLine.Contains(": 본 기지 상자 합(상자 18개)") && !chestLine.Contains("chest:InventoryChest@"),
            $"the main base's chest line is a 1-line summary with free slots and base sum (no per-chest listing): '{chestLine}'");
        Check(tbBase[0] == head + " · 호스트 요청 변경 있음", $"a host request event → the host signal: '{tbBase[0]}'");
        string outLine = tsBase.Find(l => l.StartsWith("[전초기지 tile:200,0] 공용 상자", StringComparison.Ordinal)) ?? "", mainLine = tsBase.Find(l => l.StartsWith("[본 기지] 공용 상자", StringComparison.Ordinal)) ?? "";
        Check(outLine.Contains("· 남은 칸 ") && outLine.Contains(": 전초기지 tile:200,0 상자 합(상자 3개)") && !outLine.Contains("] chest:")
              && mainLine.Contains("· 남은 칸 ") && mainLine.Contains(": 본 기지 상자 합(상자 3개)") && tsBase[0].StartsWith("본 기지 상자 3개", StringComparison.Ordinal),
            "with an outpost kept: both main and outpost chest lines use 1-line summaries; the head says '본 기지 상자 n개'");
        // NoWay chest rows still receive main-base role tags while outpost NoWay rows do not
        var nwRows = new List<TeamBaseRow>
        {
            new TeamBaseRow { Kind = "chest", Chest = true, Table = true, NoWay = true, Base = "본 기지", BaseId = "base", WayChest = new StockChest { Key = K(2, -2), X = 2, Y = -2, Way = new ChestWay(true, T / 1000 - 60, false, 0, 0, "벽") }, NowUnix = T / 1000, Items = { new TeamBaseItem { Key = K(2, -2), X = 2, Y = -2, Mine = true } } },
            new TeamBaseRow { Kind = "chest", Chest = true, Table = true, NoWay = true, Outpost = true, Base = "전초기지 tile:200,0", BaseId = "tile:200,0", WayChest = new StockChest { Key = K(200, 1), X = 200, Y = 1, Way = new ChestWay(true, T / 1000 - 60, false, 0, 0, "벽") }, NowUnix = T / 1000, Items = { new TeamBaseItem { Key = K(200, 1), X = 200, Y = 1, Mine = true } } },
        };
        AIChestReport.Apply(nwRows, WithView(new ShareBoard(), false, 18).Sort, new Dictionary<string, BoardChest>());
        Check(nwRows[0].Items[0].Tag == "[광물]" && nwRows[1].Items[0].Tag == "",
            $"Apply tags main-base NoWay chest rows ([광물]) and leaves outpost NoWay rows untagged");
        // the view null (on, but the main base not Full / its table not Live / its roles not made): team.base off's bytes
        string viewNull = ChestSortK6Scene.SceneText(true, bb => { bb.Sort = null; return bb; });
        Check(viewNull == ChestSortK6Scene.SceneText(true) && AIChestReport.View(ChestSortTests.Base18(), new ChestRoleTable(), false) == null && AIChestReport.View(ChestSortTests.Base18(), null, false) == null && AIChestReport.View(null, Roles18(ChestSortTests.Base18()), false) == null,
            "no view (no roles / no rows) → team.base as off");
        bool same = true; var bad = new List<string>(); int compared = 0;
        for (int n = 1; n <= 18; n++)
            foreach (int o in new[] { 0, 3 })
            {
                var on = On(n, o); var off = Off(n, o); var v = WithView(new ShareBoard(), false, n).Sort;
                if (v == null || string.Join(",", on.Dropped) != string.Join(",", off.Dropped)) continue;
                compared++;
                var onBase = AIShareBoard.RenderBaseLines(on); var offBase = AIShareBoard.RenderBaseLines(off);
                var body = onBase.GetRange(1, onBase.Count - 1);
                if (string.Join("\n", body) != string.Join("\n", offBase) || onBase[0] != HeadOf(n)) { same = false; bad.Add($"{n}+{o}"); }
            }
        Check(same && compared == 34, $"on − the head line = off, line for line across all 34 roled scenes ({compared}/34){(same ? "" : ": " + string.Join(",", bad))}");
    }

    // ---- BaseBudget removed: no scene is dropped on or off; on adds only the head line length to BaseChars
    static void Budget()
    {
        var diff = new List<string>();
        for (int n = 1; n <= 18; n++)
            foreach (int o in new[] { 0, 3 })
                foreach (bool mine in new[] { false, true })
                {
                    var on = On(n, o, false, mine); var off = Off(n, o, mine); var v = WithView(new ShareBoard(), false, n).Sort;
                    var onM = AIShareBoard.MeasureTeam(on); var offM = AIShareBoard.MeasureTeam(off);
                    var onBase = AIShareBoard.RenderBaseLines(on);
                    int expected = offM.BaseChars + (v == null ? 0 : onBase[0].Length + 3);
                    if (on.Dropped.Count != 0 || off.Dropped.Count != 0 || onM.BaseChars != expected)
                        diff.Add($"{n}+{o}{(mine ? "m" : "")} off={offM.BaseChars} on={onM.BaseChars} exp={expected} drop={on.Dropped.Count}/{off.Dropped.Count}");
                }
        Check(diff.Count == 0, $"L2: 0 drops across all 72 scenes and on adds only head line chars{(diff.Count > 0 ? ": " + string.Join(" | ", diff) : "")}");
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

    // ---- 8-1 42: every K6 entry behind ChestSortActive (RoslynScene execution) + AST ownership & no-chat guards.
    // Legacy BriefHash pin retired (A7: BriefRuleTests BR-3 already guards chest sorting rules in brief.md).
    static void Wiring42()
    {
        RunChestSortScene();

        // Board.Sort is assigned ONLY in AIShare.ChestReport.cs across Assets/AIPlayerSpike/Scripts/**/*.cs
        int inChestReport = 0, outside = 0;
        foreach (var path in Directory.GetFiles(RoslynScene.ScriptsRoot, "*.cs", SearchOption.AllDirectories))
        {
            int n = RoslynRules.CountAssignmentsTo(RoslynRules.ParseFullPath(path), "Board.Sort");
            if (n == 0) continue;
            if (path.EndsWith("AIShare.ChestReport.cs", StringComparison.OrdinalIgnoreCase)) inChestReport += n;
            else outside += n;
        }
        Check(inChestReport >= 1 && outside == 0, $"42 Board.Sort is assigned only in AIShare.ChestReport.cs (in={inChestReport}, outside={outside})");

        var boardRoot = RoslynRules.Parse("Core/AIShareBoard.cs");
        Check(RoslynRules.HasCall(boardRoot, "FitTeamFacts") && RoslynRules.HasCall(boardRoot, "BaseRows"),
            "42 BuildTeam keeps FitTeamFacts/BaseRows path when sort view is null");

        var shareRoot = RoslynRules.Parse("AIShare.WorldBoard.cs");
        Check(!RoslynRules.HasIdentifier(shareRoot, "AIChestSort") && !RoslynRules.HasIdentifier(shareRoot, "AIChestReport")
              && RoslynRules.HasCall(shareRoot, "AIChestStock.Parts"),
            "42 AIShare.WorldBoard.cs passes base stock parts without touching AIChestSort/AIChestReport");

        // N5: no chat calls or brief rule wording in chest-report code; brief.md still carries the chest [ ] rule
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")).Replace("\r\n", "\n");
        var coreRoot = RoslynRules.Parse("Core/AIChestReport.cs");
        var crRoot = RoslynRules.Parse("AIShare.ChestReport.cs");
        Check(brief.Contains("chest 앞 [ ]는 용도") && brief.Contains("[안 씀]=안 쓰는 장비 모음, 누구나 꺼내 씀") && !RoslynRules.HasStringLiteral(coreRoot, "상자 규칙:"),
            "43 brief.md carries chest sorting rules outside Core/AIChestReport.cs");
        Check(!RoslynRules.HasCall(coreRoot, "AIPlayerSpikeMod.Reply") && !RoslynRules.HasCall(crRoot, "AIPlayerSpikeMod.Reply")
              && !RoslynRules.HasCall(coreRoot, "Say") && !RoslynRules.HasCall(crRoot, "Say"),
            "N5 chest-report code makes no Reply/Say chat calls");
    }

    // 원문: AIShare.ChestReport.cs ChestSortTeamPrep·ChestRoleWord·ChestRoleOf, AIBase.cs ChestText / 드라이버: AITestSwitches·Board·AIPlanner·SharedBases·RoledOn·BaseAt·_roledAt·AIPlayerSpikeMod·ChestMem 스텁
    static void RunChestSortScene()
    {
        string prepSrc = RoslynScene.Method("AIShare.ChestReport.cs", "AIShare", "ChestSortTeamPrep", 2);
        string roleSrc = RoslynScene.Method("AIShare.ChestReport.cs", "AIShare", "ChestRoleWord", 3);
        string roleOfSrc = RoslynScene.Method("AIShare.ChestReport.cs", "AIShare", "ChestRoleOf", 3);
        string textSrc = RoslynScene.Method("AIBase.cs", "AIBase", "ChestText", 2);
        string driver = @"
using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace ChestSortSceneNS
{
    public class World { }
    public enum ObjectID { InventoryChest = 1 }
    public enum ChestSortScope { Off, Full, Lite }
    public static class AITestSwitches { public static bool ChestSortActive; }
    public static class AIPlayerSpikeMod
    {
        public static int LogErrorCount;
        public static void LogError(string msg, Exception e) { LogErrorCount++; }
    }
    public static class AIPlaces
    {
        public static string ObjectId(string kind, string name, int x, int y) => $""{kind}:{name}@{x},{y}"";
    }
    public static class AIChestSortBase
    {
        public static int BaseAtCalls;
        public static bool HasBase = true;
        public static ShareBase CurrentBase = new ShareBase(""base"", true, 0, 0);
        public static bool BaseAt(int x, int y, out ShareBase b) { BaseAtCalls++; b = CurrentBase; return HasBase; }
    }
    public class FakeBoard { public ChestTeamView Sort; }
    public static class AIPlanner { internal static Dictionary<string, int> UnusedGearByChest() => new Dictionary<string, int>(); }

    public static partial class AIShare
    {
        public static FakeBoard Board = new FakeBoard();
        public static int SharedBasesCalls, RoledOnCalls;
        public static bool ThrowInSharedBases;
        public static ChestSortScope CurrentScope = ChestSortScope.Full;
        public static List<SortChest> FakeRows = new List<SortChest>();
        public static ChestRoleTable FakeRoles;
        public class RoledEntry { public bool live; public ChestRoleTable roles; }
        public static readonly Dictionary<string, RoledEntry> _roledAt = new Dictionary<string, RoledEntry>(StringComparer.Ordinal);

        static List<ShareBase> SharedBases()
        {
            SharedBasesCalls++;
            if (ThrowInSharedBases) throw new InvalidOperationException(""injected"");
            return new List<ShareBase> { new ShareBase(""base"", true, 0, 0) };
        }
        static bool RoledOn(World server, ShareBase b, out List<SortChest> rows, out ChestRoleTable roles, bool fresh)
        {
            RoledOnCalls++;
            rows = FakeRows;
            roles = FakeRoles;
            return FakeRoles != null;
        }
        static ChestSortScope ScopeOfBase(ShareBase b) => CurrentScope;

        " + prepSrc + @"
        " + roleSrc + @"
        " + roleOfSrc + @"
    }

    public static class AIBase
    {
        public class ChestMem
        {
            public ObjectID id;
            public int2 tile;
            public long openedUnix;
            public int free, slots;
            public Dictionary<ObjectID, int> items = new Dictionary<ObjectID, int>();
        }
        static string ContentsWhen(ChestMem c) => ""방금"";
        static string ItemsText(Dictionary<ObjectID, int> d) => ""CopperOre 5"";

        " + textSrc + @"
    }

    public static class Harness
    {
        public static bool Run(out string detail)
        {
            // Build real ChestRoleTable via Core AIChestRoles with 1 mineral chest at (2,3)
            var key = AIPlaces.ObjectId(""chest"", ""InventoryChest"", 2, 3);
            var rows = new List<SortChest>
            {
                new SortChest { Key = key, X = 2, Y = 3, Opened = true, Free = 10, Slots = 18, Items = new Dictionary<string, int> { [""CopperOre""] = 5 } }
            };
            var roles = AIChestRoles.HostSet(new ChestRoleTable { Assigned = true }, key, ChestGroup.Mineral, 0);
            AIShare.FakeRows = rows;
            AIShare.FakeRoles = roles;
            AIShare._roledAt[""base""] = new AIShare.RoledEntry { live = true, roles = roles };
            var mem = new AIBase.ChestMem { id = ObjectID.InventoryChest, tile = new int2(2, 3), openedUnix = 100, free = 10, slots = 18 };

            // 1. Off: clears Board.Sort, returns empty role word, 0 fact calls, 0 LogError
            AITestSwitches.ChestSortActive = false;
            AIShare.Board.Sort = new ChestTeamView();
            AIShare.SharedBasesCalls = 0; AIShare.RoledOnCalls = 0; AIChestSortBase.BaseAtCalls = 0; AIPlayerSpikeMod.LogErrorCount = 0;
            AIShare.ChestSortTeamPrep(null, false);
            string offWord = AIShare.ChestRoleWord(ObjectID.InventoryChest, 2, 3);
            string offText = AIBase.ChestText(mem, float3.zero);
            if (AIShare.Board.Sort != null || offWord != """" || AIShare.SharedBasesCalls != 0 || AIShare.RoledOnCalls != 0
                || AIChestSortBase.BaseAtCalls != 0 || AIPlayerSpikeMod.LogErrorCount != 0 || !offText.StartsWith(""InventoryChest (2,3)""))
            {
                detail = $""off failed: sort={AIShare.Board.Sort != null} word='{offWord}' calls={AIShare.SharedBasesCalls}/{AIShare.RoledOnCalls}/{AIChestSortBase.BaseAtCalls} err={AIPlayerSpikeMod.LogErrorCount} text='{offText}'"";
                return false;
            }

            // 2. On (positive control): sets Board.Sort, returns '[광물] ' prefix, ChestText carries prefix, 0 LogError
            AITestSwitches.ChestSortActive = true;
            AIShare.CurrentScope = ChestSortScope.Full;
            AIShare.ChestSortTeamPrep(null, true);
            string onWord = AIShare.ChestRoleWord(ObjectID.InventoryChest, 2, 3);
            string onText = AIBase.ChestText(mem, float3.zero);
            if (AIShare.Board.Sort == null || onWord != ""[광물] "" || !onText.StartsWith(""[광물] InventoryChest (2,3)"") || AIPlayerSpikeMod.LogErrorCount != 0)
            {
                detail = $""on failed: sort={AIShare.Board.Sort != null} word='{onWord}' text='{onText}' err={AIPlayerSpikeMod.LogErrorCount}"";
                return false;
            }

            // 3. On + non-Full scope: returns empty word, 0 LogError
            AIShare.CurrentScope = ChestSortScope.Lite;
            string liteWord = AIShare.ChestRoleWord(ObjectID.InventoryChest, 2, 3);
            if (liteWord != """" || AIPlayerSpikeMod.LogErrorCount != 0)
            {
                detail = $""lite scope failed: word='{liteWord}' err={AIPlayerSpikeMod.LogErrorCount}"";
                return false;
            }

            // 4. On + exception injection: restores Board.Sort = null and logs 1 error
            AIShare.ThrowInSharedBases = true;
            AIShare.ChestSortTeamPrep(null, false);
            AIShare.ThrowInSharedBases = false;
            if (AIShare.Board.Sort != null || AIPlayerSpikeMod.LogErrorCount != 1)
            {
                detail = $""exception recovery failed: sort={AIShare.Board.Sort != null} err={AIPlayerSpikeMod.LogErrorCount}"";
                return false;
            }

            // 5. On + non-Live (!RoledOn) with hostEvent=true keeps host-change head line; hostEvent=false clears Board.Sort
            AIShare.FakeRoles = null;
            AIShare.ChestSortTeamPrep(null, false);
            bool nonLiveQuiet = AIShare.Board.Sort == null;
            AIShare.ChestSortTeamPrep(null, true);
            var nonLiveSort = AIShare.Board.Sort;
            var realBoard = new ShareBoard();
            realBoard.Sort = nonLiveSort;
            var nonLiveTeam = AIShareBoard.BuildTeam(realBoard, ""Claude"", new HashSet<string>(), new List<ShareBase> { new ShareBase(""base"", true, 0, 0) }, 0, 0, new List<TeamSharedRow>(), null, null, 10);
            var nonLiveBase = AIShareBoard.RenderBaseLines(nonLiveTeam);
            if (!nonLiveQuiet || nonLiveSort == null || nonLiveSort.Roles != null || !nonLiveSort.HostEvent
                || nonLiveBase.Count != 1 || nonLiveBase[0] != ""본 기지 상자: 호스트 요청 변경 있음"")
            {
                detail = $""non-Live hostEvent failed: quiet={nonLiveQuiet} sort={nonLiveSort != null} base='{string.Join(""|"", nonLiveBase)}'"";
                return false;
            }

            // 6. On + k=1 (Assigned=true, Roled=false -> View returns null) with hostEvent=true still emits host-change head line
            AIShare.FakeRoles = new ChestRoleTable { Assigned = true };
            AIShare.ChestSortTeamPrep(null, true);
            var k1Sort = AIShare.Board.Sort;
            realBoard.Sort = k1Sort;
            var k1Team = AIShareBoard.BuildTeam(realBoard, ""Claude"", new HashSet<string>(), new List<ShareBase> { new ShareBase(""base"", true, 0, 0) }, 0, 0, new List<TeamSharedRow>(), null, null, 10);
            var k1Base = AIShareBoard.RenderBaseLines(k1Team);
            AIShare.ChestSortTeamPrep(null, false);
            bool k1Quiet = AIShare.Board.Sort == null;
            if (k1Sort == null || k1Sort.Roles != null || !k1Sort.HostEvent || k1Base.Count != 1
                || k1Base[0] != ""본 기지 상자: 호스트 요청 변경 있음"" || !k1Quiet)
            {
                detail = $""k=1 hostEvent failed: sort={k1Sort != null} quiet={k1Quiet} base='{string.Join(""|"", k1Base)}'"";
                return false;
            }

            detail = $""off='{offWord}', on='{onWord}', text='{onText.Substring(0, 26)}', errRecovery=1, nonLiveHostEvent=ok, k1HostEvent=ok"";
            return true;
        }
    }
}
";
        var asm = RoslynScene.Compile("ChestSortK6Scene", driver);
        var mi = asm.GetType("ChestSortSceneNS.Harness").GetMethod("Run", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        var args = new object[] { null };
        bool ok = (bool)mi.Invoke(null, args);
        Check(ok, $"42 scene ChestSortTeamPrep/ChestRoleWord/ChestText: off/on/lite/exception ({args[0]})");
    }

    // ---- Off mode invariants across all saved scenes: 1-line chest summaries, no BaseBudget cuts, full ShownIds/ShownByKind
    static void Off43()
    {
        string now = ChestSortK6Scene.AllText();
        var t18 = ChestSortK6Scene.SceneTeam(true, null, 18, 3, true);
        var b18 = AIShareBoard.RenderBaseLines(t18);
        bool allMainShown = ChestSortTests.Base18().All(c => t18.HasShownId(c.Key));
        bool allOutShown = Enumerable.Range(0, 3).All(i => t18.HasShownId(K(200 + i, 1)));
        Check(now.Length > 0 && now.Contains("· 남은 칸 ") && now.Contains("본 기지 상자 합(상자 18개)") && now.Contains("전초기지 tile:200,0 상자 합(상자 3개)")
            && !now.Contains("좌표는 places") && !now.Contains("base.outpost:") && !now.Contains("base.chest_items")
            && t18.Dropped.Count == 0 && allMainShown && allOutShown
            && b18.Exists(l => l.StartsWith("[본 기지] 공용 상자 18개(", StringComparison.Ordinal) && !l.Contains("chest:InventoryChest@"))
            && b18.Exists(l => l.StartsWith("[전초기지 tile:200,0] 공용 상자 3개(", StringComparison.Ordinal) && !l.Contains("chest:InventoryChest@")),
            $"43 off: all scenes emit 1-line chest summaries with 0 drops and full ShownIds ({now.Length} chars)");
    }
}
