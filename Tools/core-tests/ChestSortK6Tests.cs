// 기지 공용 상자 분류 정리 K6 (2026-11-16, work/2026-11/2026-11-15-상자분류정리/design.md 6장 · 7-2 K6 · 8-1 39 ~ 43, 검수 review-k6 F1 · F2 · L1 ~
// L4): what the LLM sees — the one head line (the rule, the main base's chest counts, the host words), the chest tags, off = the bytes before.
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
    static TeamFacts On(int main = 18, int outposts = 0, bool hostEvent = false, bool mine = false) =>
        ChestSortK6Scene.SceneTeam(true, b => WithView(b, hostEvent, main), main, outposts, mine, outposts > 0 ? Bases : MainOnly);
    static TeamFacts Off(int main = 18, int outposts = 0, bool mine = false) => ChestSortK6Scene.SceneTeam(true, null, main, outposts, mine, outposts > 0 ? Bases : MainOnly);
    static int TagChars(ChestTeamView v) { int n = 0; foreach (var kv in v.Tags) n += kv.Value.Length + 1; return n; }

    // ---- 8-1 39: the head line — counts and host change signal only (rule prose lives in brief.md)
    static void Rule39()
    {
        var vNo = AIChestReport.View(ChestSortTests.Base18(), Roles18(ChestSortTests.Base18()), false);
        var vYes = AIChestReport.View(ChestSortTests.Base18(), Roles18(ChestSortTests.Base18()), true);
        var vUnseen = new ChestTeamView { Counted = true, Empty = 18, Unseen = 3, HostEvent = true };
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
        var tmBase = AIShareBoard.RenderBaseLines(tm); var tbBase = AIShareBoard.RenderBaseLines(tb); var tsBase = AIShareBoard.RenderBaseLines(ts); var t6Base = AIShareBoard.RenderBaseLines(t6);
        Console.WriteLine("    K6 example (18 chests, main base only):\n      " + string.Join("\n      ", tmBase));
        Console.WriteLine("    K6 example (3 chests + an outpost kept, a host request event):\n      " + string.Join("\n      ", tsBase));
        Console.WriteLine("    K6 example (6 chests):\n      " + string.Join("\n      ", t6Base));
        string head = "본 기지 상자: 빈 상자 8";
        string chestLine = tmBase.Find(l => l.StartsWith("공용 상자 ", StringComparison.Ordinal)) ?? "";
        Check(tmBase[0] == head && !tmBase.Exists(l => l.StartsWith("용도별", StringComparison.Ordinal)), $"one head line heads team.base (no roles line): '{tmBase[0]}'");
        Check(chestLine.Contains("[광물] chest:InventoryChest@2,-2 빈 칸 14/18") && chestLine.Contains("[블록] chest:InventoryChest@-4,1 ") && chestLine.Contains(" · chest:InventoryChest@-1,-3 빈 칸 18/18"),
            "the main base's chest part: '[광물] chest:…' on a role chest, a spare as before");
        Check(tbBase[0] == "본 기지 상자: 빈 상자 8 · 호스트 요청 변경 있음", $"a host request event → the host signal: '{tbBase[0]}'");
        string outLine = tsBase.Find(l => l.StartsWith("[전초기지 tile:200,0] 공용 상자", StringComparison.Ordinal)) ?? "", mainLine = tsBase.Find(l => l.StartsWith("[본 기지] 공용 상자", StringComparison.Ordinal)) ?? "";
        Check(outLine != "" && !outLine.Contains("] chest:") && mainLine.Contains("] chest:InventoryChest@-4,1") && tsBase[0].StartsWith("본 기지 상자: ", StringComparison.Ordinal),
            "with an outpost kept: its row has no tags (no roles there); the main base's has; the head says '본 기지 상자:'");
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
                var strip = onBase.GetRange(1, onBase.Count - 1).ConvertAll(l => { foreach (var kv in v.Tags) l = l.Replace(kv.Value + " " + kv.Key + " ", kv.Key + " "); return l; });
                if (string.Join("\n", strip) != string.Join("\n", offBase) || onBase[0] != AIChestReport.Head(v)) { same = false; bad.Add($"{n}+{o}"); }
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
                    var onM = AIShareBoard.MeasureTeam(on); var offM = AIShareBoard.MeasureTeam(off);
                    var onBase = AIShareBoard.RenderBaseLines(on); var offBase = AIShareBoard.RenderBaseLines(off);
                    bool cutOn = on.Dropped.Contains("base.chest_items"), cutOff = off.Dropped.Contains("base.chest_items");
                    int tags = 0; if (v != null) foreach (var it in v.Tags) if (string.Join("\n", offBase).Contains(it.Key)) tags += it.Value.Length + 1;
                    int alt = offM.BaseChars + (v == null ? 0 : onBase[0].Length + 3 + tags);
                    if (cutOn && !cutOff) { diff.Add($"{n}+{o}{(mine ? "m" : "")} off {offM.BaseChars} on {onM.BaseChars} as-off {alt}"); needed &= alt > AIShareBoard.BaseBudget; worstAlt = Math.Max(worstAlt, alt); }
                    if (o == 0 && !mine) Console.WriteLine($"    L2 main {n,2}: off {offM.BaseChars,4}{(cutOff ? " cut" : "    ")} on {onM.BaseChars,4}{(cutOn ? " cut" : "    ")} (+{onM.BaseChars - offM.BaseChars}); contents as off: {alt}");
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
        Check(brief.Contains("chest 앞 [ ]는 용도") && !RoslynRules.HasStringLiteral(coreRoot, "상자 규칙:"),
            "43 brief.md carries chest sorting rules outside Core/AIChestReport.cs");
        Check(!RoslynRules.HasCall(coreRoot, "AIPlayerSpikeMod.Reply") && !RoslynRules.HasCall(crRoot, "AIPlayerSpikeMod.Reply")
              && !RoslynRules.HasCall(coreRoot, "Say") && !RoslynRules.HasCall(crRoot, "Say"),
            "N5 chest-report code makes no Reply/Say chat calls");
    }

    // 원문: AIShare.ChestReport.cs ChestSortTeamPrep·ChestRoleWord·ChestRoleOf, AIBase.cs ChestText / 드라이버: AITestSwitches·Board·SharedBases·RoledOn·BaseAt·_roledAt·AIPlayerSpikeMod·ChestMem 스텁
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

            detail = $""off='{offWord}', on='{onWord}', text='{onText.Substring(0, 26)}', errRecovery=1"";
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
