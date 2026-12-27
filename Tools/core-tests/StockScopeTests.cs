using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// 보고 사실 층 상자 재료 (F1·F2): one chest stock snapshot, named scopes, one way record, one judge.
// STK-way / STK-plan: core rules + RoslynScene execution (BaseNote, AIChestWay.Check/Reaches, ErrandRoute, TakeIn)
// + RoslynRules AST invariants. Take failure & StoredRow execution are delegated to TakeScene (TK1·TK2, A1 ①).
public static class StockScopeTests
{
    static int Count(string s, string sub) { int n = 0, i = 0; while ((i = s.IndexOf(sub, i, StringComparison.Ordinal)) >= 0) { n++; i += sub.Length; } return n; }

    internal static StockChest Chest(int x, int y, string baseId, bool opened, params (string item, int n)[] items)
    {
        var c = new StockChest { Key = $"chest:InventoryChest@{x},{y}", X = x, Y = y, BaseId = baseId, FromTable = baseId != "", Opened = opened, Free = 10, Slots = 18 };
        foreach (var (item, n) in items) c.Items[item] = n;
        return c;
    }
    internal static readonly ChestWay NoWayRec = new ChestWay(true, 1700000000, true, 11, 16, "목표 쪽 도구 부족 벽 22개");

    // STK-1 · STK-2: the scopes over one list of chests
    public static void RunScopes()
    {
        var a = Chest(2, 3, "base", true, ("CopperBar", 3), ("CopperOre", 22));
        var b = Chest(9, 8, "base", true, ("CopperBar", 5)); b.Way = NoWayRec;
        var u = Chest(8, 6, "base", false);
        var o = Chest(-32, -1, "", true, ("Wood", 2));
        var ou = Chest(-40, -1, "", false);
        var all = new List<StockChest> { a, b, u, o, ou };
        var bas = AIStockScope.Part(AIStockScope.BaseKey("base"), AIStockScope.BaseLabel("base", true), all.FindAll(c => c.BaseId == "base"), true);
        var know = AIStockScope.Part(AIStockScope.KnowKey, AIStockScope.KnowLabel, all, true);
        var take = AIStockScope.Part(AIStockScope.TakeKey("base:main"), AIStockScope.TakeLabel("base:main"), new[] { a, b, u }, true);
        var near = AIStockScope.Part(AIStockScope.NearKey("station:Furnace@6,-7"), AIStockScope.NearLabel(AIStockScope.NearKind.Smelt), AIStockScope.Near(all, 6, 7), false);
        Program.Check(bas.Count("CopperBar") == 3 && bas.Summed == 1 && bas.NoWay.Count == 1 && bas.NoWay[0] == b && bas.Unseen.Count == 1 && bas.Unseen[0] == u && bas.Label == "본 기지 상자 합"
                      && know.Count("CopperBar") == 3 && know.Count("Wood") == 2 && know.Summed == 2 && know.Unseen.Count == 2 && know.NoWay.Count == 1
                      && take.Count("CopperBar") == 3 && take.NoWay.Count == 1 && take.Label == "꺼낼 상자(where base:main)",
            "STK-1 a chest with no way leaves base · know · take (listed in NoWay); a chest no one read is in no count (listed in Unseen)");
        var nc = AIStockScope.Count(near, "CopperBar");
        Program.Check(near.Count("CopperBar") == 8 && near.Summed == 2 && near.NoWay.Count == 0 && near.Unseen.Count == 1 && nc.N == 8 && nc.Label == "시설 10칸 안 상자"
                      && AIStockScope.UnseenWords(nc.Unseen) == "안을 모르는 상자 1개((8,6))" && !AIStockScope.UnseenWords(nc.Unseen).Contains(" 0개"),
            "STK-1 near (a recipe button draws without walking) counts the chest with no way; its unseen chest is said by place, no number for it");
        var bc = AIStockScope.Count(bas, "CopperBar");
        Program.Check(bc.N == 3 && bc.NoWay.Count == 1 && AIStockScope.NoWayCount(bc, "CopperBar") == 5 && AIStockScope.NoWayWords(bc.NoWay, "CopperBar") == "가는 길 없는 상자 (9,8)에 5"
                      && AIStockScope.Count(bas, "CopperOre").NoWay.Count == 0,
            "STK-1 one item's count: the no-way chests holding it (and only those) with their count");
        Program.Check(AIStockScope.TakeLabel("chest:31,16") == "꺼낼 상자(where chest:31,16)" && AIStockScope.BaseLabel("tile:40,2", false) == "전초기지 tile:40,2 상자 합"
                      && AIStockScope.NearLabel(AIStockScope.NearKind.Craft) == "제작대 10칸 안 상자" && AIStockScope.NearLabel(AIStockScope.NearKind.Hand) == "내 곁 10칸 안 상자",
            "STK-1 the scope names: a named chest's take stays on that chest; an outpost's sum; the craft / hand near");

        // STK-2: within 10 tiles, the 20 nearest — the constants are the craft button's
        var many = new List<StockChest>();
        for (int i = 0; i < 21; i++) many.Add(Chest(0, i % 2 == 0 ? i / 2 : -(i / 2) - 1, "base", true, ("Wood", 1)));
        many.Add(Chest(10, 1, "base", true, ("Wood", 100)));   // 10.05 tiles off
        var n20 = AIStockScope.Near(many, 0, 0);
        var craftRoot = RoslynRules.Parse("AICraft.cs");
        var rangeDecl = craftRoot.DescendantNodes().OfType<VariableDeclaratorSyntax>().FirstOrDefault(v => v.Identifier.ValueText == "CraftChestRange");
        var maxDecl = craftRoot.DescendantNodes().OfType<VariableDeclaratorSyntax>().FirstOrDefault(v => v.Identifier.ValueText == "CraftChestMax");
        bool craftRangeOk = rangeDecl?.Initializer?.Value != null && RoslynRules.HasMemberAccess(rangeDecl.Initializer.Value, "AISmeltRules.ChestRange");
        bool craftMaxOk = maxDecl?.Initializer?.Value is LiteralExpressionSyntax ml && ml.Token.Value is int mv && mv == 20;
        Program.Check(n20.Count == 20 && !n20.Contains(many[21]) && !n20.Contains(many[20]) && AIStockScope.Part("near:x", "n", n20, false).Count("Wood") == 20
                      && AIStockScope.NearRange == AISmeltRules.ChestRange && craftRangeOk && craftMaxOk && AIStockScope.NearMax == 20,
            "STK-2 near: within 10 tiles, the 20 nearest (the 21st and one at 10.05 tiles left out) — AICraft.CraftChestRange · CraftChestMax");

        // Active scope predicates, BuildKnow transitions, P2/C5 inactive outside skip, and AIChestStock cache behavior
        Program.Check(AIStockScope.IsActiveChest("base", false, false)
                      && AIStockScope.IsActiveChest("tile:100,0", false, false)
                      && AIStockScope.IsActiveChest("", true, false)
                      && AIStockScope.IsActiveChest("", false, true)
                      && !AIStockScope.IsActiveChest("", false, false)
                      && !AIStockScope.IsOutsideReportChest("base", true, true, true)
                      && AIStockScope.IsOutsideReportChest("", true, false, false)
                      && AIStockScope.IsOutsideReportChest("", false, true, false)
                      && AIStockScope.IsOutsideReportChest("", false, false, true)
                      && !AIStockScope.IsOutsideReportChest("", false, false, false),
            "Active scope: IsActiveChest and IsOutsideReportChest enforce active scope rules");
        var bkBase = Chest(2, 3, "base", true, ("Wood", 4));
        var bkOutVis = Chest(50, 0, "", true, ("Wood", 6));
        var bkOutLook = Chest(60, 0, "", true, ("Wood", 8));
        var bkAll = new List<StockChest> { bkBase, bkOutVis, bkOutLook };
        var bkNone = AIStockScope.BuildKnow(bkAll, (x, y) => false, (x, y) => false);
        var bkVis = AIStockScope.BuildKnow(bkAll, (x, y) => x == 50 && y == 0, (x, y) => false);
        var bkLook = AIStockScope.BuildKnow(bkAll, (x, y) => false, (x, y) => x == 60 && y == 0);
        Program.Check(bkNone.Count("Wood") == 4 && bkNone.Summed == 1
                      && bkVis.Count("Wood") == 10 && bkVis.Summed == 2
                      && bkLook.Count("Wood") == 12 && bkLook.Summed == 2,
            "Active scope: BuildKnow includes base + inView + justLooked and drops inactive outside chests on view leave / look expiry");
        var fillWorld = new PlanWorld();
        fillWorld.Chests.Add(new PlanChest { Key = "50,0", X = 50, Y = 0, Active = false, Items = { ["CopperBar"] = 5 } });
        fillWorld.Chests.Add(new PlanChest { Key = "2,3", X = 2, Y = 3, Active = true, Items = { ["TinBar"] = 5 } });
        var fillInactive = AIPlanMaterials.Fill(new[] { new PlanStep("give", "CopperBar", 3, "host") }, fillWorld);
        var fillActive = AIPlanMaterials.Fill(new[] { new PlanStep("give", "TinBar", 3, "host") }, fillWorld);
        Program.Check(!fillInactive.Inserted && fillInactive.Inserts.Count == 0
                      && fillActive.Inserted && fillActive.Inserts.Count == 1 && fillActive.Inserts[0].steps[0].Text == "take TinBar 3 chest:2,3",
            "Active scope: AIPlanMaterials.Fill skips inactive outside chests (Active=false) while keeping active chests");
        RunSnapForReportScene();
    }

    // Executes real AIChestStock.Now, BuildKnow, and SnapForReport to verify cache reuse, dynamic know updates, boss reward refresh, and ChestRolesVer invalidation.
    static void RunSnapForReportScene()
    {
        string nowSrc = RoslynScene.Method("AIChestStock.cs", "AIChestStock", "Now", 0);
        string buildKnowSrc = RoslynScene.Method("AIChestStock.cs", "AIChestStock", "BuildKnow", 4);
        string snapSrc = RoslynScene.Method("AIChestStock.cs", "AIChestStock", "SnapForReport", 5);
        string driver = @"
using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace SnapReportSceneNS
{
    public sealed class World { }
    public enum ObjectID { InventoryChest = 1, Wood = 2 }
    public static class Time { public static float realtimeSinceStartup = 10f; }
    public sealed class AIAgent { public static AIAgent Cur = new AIAgent(); public string Name = ""Claude""; }
    public static class AIFrameProf
    {
        public struct Scope : IDisposable { public void Dispose() { } }
        public static Scope S(string name) => default;
    }
    public static class AIBaseArea { public static object ShareNow = new object(); }
    public static class AIBaseStockReader { public static readonly BaseStockState State = new BaseStockState(); }
    public static class AIBagLedger
    {
        public static bool BossRewardAt50;
        public static bool HasBossRewardAt(World server, int x, int y) => BossRewardAt50 && x == 50 && y == 0;
    }
    public static class AIChestWay
    {
        public static int Ver;
        public static float EarliestExpiry = 999f;
        public static ChestWay Of(int2 t) => default;
    }
    public static class AIPlaces { public static string ObjectId(string k, string id, int x, int y) => $""{k}:{id}@{x},{y}""; }
    public static class AIBase
    {
        public static int ChestVer;
        public sealed class ChestMem
        {
            public ObjectID id = ObjectID.InventoryChest;
            public int2 tile;
            public bool fromTable, tableStale, tableFresh;
            public long openedUnix = 100;
            public int free = 10, slots = 18;
            public Dictionary<ObjectID, int> items = new Dictionary<ObjectID, int>();
        }
        public static readonly List<ChestMem> Known = new List<ChestMem>();
        public static List<ChestMem> KnownChests() => Known;
    }
    public static class AIShare
    {
        public static int ChestRolesVer;
        public static int RoleCalls;
        public static ChestRoleFact NextRole = ChestRoleFact.None;
        public static List<ShareBase> SharedBases() => new List<ShareBase> { new ShareBase(""base"", true, 0, 0) };
        public static ChestRoleFact ChestRoleOf(ObjectID id, int x, int y) { RoleCalls++; return x == 2 && y == 3 ? NextRole : ChestRoleFact.None; }
    }
    public static class AIChestStock
    {
        sealed class Snap
        {
            public string Key = """"; public float Expiry;
            public readonly List<StockChest> Chests = new List<StockChest>();
            public readonly List<AIBase.ChestMem> Mems = new List<AIBase.ChestMem>();
            public readonly List<StockPart> Parts = new List<StockPart>();
        }
        internal sealed class ReportSnap
        {
            public List<StockChest> Chests;
            public List<AIBase.ChestMem> Mems;
            public List<StockPart> Parts;
        }
        static readonly Dictionary<string, Snap> _snaps = new Dictionary<string, Snap>(StringComparer.Ordinal);
        static string Who => AIAgent.Cur?.Name ?? """";
        " + nowSrc + @"
        " + buildKnowSrc + @"
        " + snapSrc + @"
        public static int CachedPartCount() => Now().Parts.Count;
        public static bool CacheHasKnow() => Now().Parts.Exists(p => p.Scope == AIStockScope.KnowKey);
    }
    public static class Harness
    {
        public static bool Run(out string detail)
        {
            AIBase.Known.Clear();
            AIBase.Known.Add(new AIBase.ChestMem { tile = new int2(2, 3), items = { [ObjectID.Wood] = 4 } });
            AIBase.Known.Add(new AIBase.ChestMem { tile = new int2(50, 0), items = { [ObjectID.Wood] = 6 } });
            AIShare.ChestRolesVer = 1;
            AIShare.RoleCalls = 0;
            AIShare.NextRole = ChestRoleFact.Group(ChestGroup.Mineral);
            AIBagLedger.BossRewardAt50 = true;

            var s1 = AIChestStock.SnapForReport(null, new HashSet<int2>(), new HashSet<int2>(), false, default);
            int callsAfterFirst = AIShare.RoleCalls;
            var s2 = AIChestStock.SnapForReport(null, new HashSet<int2> { new int2(50, 0) }, new HashSet<int2>(), false, default);
            AIBagLedger.BossRewardAt50 = false;
            var s3 = AIChestStock.SnapForReport(null, new HashSet<int2>(), new HashSet<int2>(), false, default);
            int callsOnCacheHits = AIShare.RoleCalls;

            AIShare.NextRole = ChestRoleFact.Group(ChestGroup.Block);
            AIShare.ChestRolesVer = 2;
            var s4 = AIChestStock.SnapForReport(null, new HashSet<int2>(), new HashSet<int2>(), true, new int2(50, 0));

            int KnowWood(AIChestStock.ReportSnap s) => s.Parts.Find(p => p.Scope == AIStockScope.KnowKey)?.Count(""Wood"") ?? -1;
            bool ok = !AIChestStock.CacheHasKnow()
                && AIChestStock.CachedPartCount() == 1
                && callsAfterFirst == 2 && callsOnCacheHits == 2
                && KnowWood(s1) == 4 && KnowWood(s2) == 10 && KnowWood(s3) == 4 && KnowWood(s4) == 10
                && s1.Chests[0].Role.Text == ""[광물]"" && s4.Chests[0].Role.Text == ""[블록]""
                && !s1.Chests[1].InView && s2.Chests[1].InView && !s3.Chests[1].InView && s4.Chests[1].JustLooked
                && !s1.Chests[0].BossReward && s1.Chests[1].BossReward && s2.Chests[1].BossReward && !s3.Chests[1].BossReward;
            detail = $""calls={callsAfterFirst}/{callsOnCacheHits}/{AIShare.RoleCalls} wood={KnowWood(s1)}/{KnowWood(s2)}/{KnowWood(s3)}/{KnowWood(s4)} role={s1.Chests[0].Role.Text}->{s4.Chests[0].Role.Text} boss={s1.Chests[1].BossReward}/{s3.Chests[1].BossReward}"";
            return ok;
        }
    }
}
";
        var asm = RoslynScene.Compile("SnapReportScene", driver);
        var mi = asm.GetType("SnapReportSceneNS.Harness").GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
        var args = new object[] { null };
        bool ok = (bool)mi.Invoke(null, args);
        Program.Check(ok, $"Active scope scene AIChestStock Now/BuildKnow/SnapForReport: cache reuse, view enter/leave, ChestRolesVer refresh ({args[0]})");
    }

    // STK-4: the judge table shared with the bridge (Tools/ai-bridge/test/stock.test.mjs)
    public static void RunJudge()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fixtures", "stock-judge-table.json");
        var t = (Dictionary<string, object>)AIMemRules.Js.Parse(File.ReadAllText(path));
        var rows = (List<object>)t["rows"]; var bad = new List<string>();
        foreach (Dictionary<string, object> r in rows)
        {
            var unseen = new List<StockChest>();
            foreach (List<object> at in (List<object>)r["unseen"]) unseen.Add(Chest(Convert.ToInt32(at[0]), Convert.ToInt32(at[1]), "", false));
            var v = AIStockJudge.Judge(Convert.ToInt32(r["need"]), Convert.ToInt32(r["bag"]), new StockCount(Convert.ToInt32(r["n"]), null, unseen, "x"));
            string kind = v.Kind == AIStockJudge.Kind.Met ? "met" : v.Kind == AIStockJudge.Kind.Take ? "take" : "short";
            if (kind != (string)r["verdict"] || v.Lack != Convert.ToInt32(r["lack"]) || v.Words != (string)r["words"]) bad.Add($"{r["need"]}/{r["bag"]}/{r["n"]}: {kind} {v.Lack} '{v.Words}'");
        }
        Program.Check(rows.Count >= 8 && bad.Count == 0, $"STK-4 every row of stock-judge-table.json ({rows.Count}) judged the same by AIStockJudge{(bad.Count > 0 ? ": " + string.Join(" | ", bad) : "")}");
        // the fields that judge a need against the bag and a scope's count ask this one judgement (2차 실행 대기 — A6)
        var pm = RoslynRules.Parse("Core/AIPlanMaterials.cs");
        var cs = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var prep = RoslynRules.Parse("AIBrain.Prep.cs");
        var gc = RoslynRules.Parse("Core/AIGearCompare.cs");
        var sm = RoslynRules.Parse("AISmelt.cs");
        var miss = new List<string>();
        if (RoslynRules.CountCalls(pm, "AIStockJudge.Short") < 3) miss.Add("plan check (craft · smelt put · take)");
        if (!RoslynRules.HasCall(cs, "AIStockJudge.Short")) miss.Add("craft block");
        if (!RoslynRules.HasCall(prep, "AIStockJudge.Judge")) miss.Add("craft_needed");
        if (!RoslynRules.HasCall(gc, "AIStockJudge.Judge")) miss.Add("maintain_options 충분");
        if (RoslynRules.CountCalls(sm, "AIStockJudge.Short") != 2) miss.Add("smelt put short");
        Program.Check(miss.Count == 0, "STK-4 the plan check, the craft block, craft_needed, the maintenance '충분' and the smelt put shortage ask AIStockJudge (the bridge's fact line asks the same table's judge)" + (miss.Count > 0 ? ": not " + string.Join(", ", miss) : ""));
    }

    // STK-5: one name, one scope — the names are AIStockScope's constants, distinct, each explained once in brief.md's scope list
    public static void RunNames()
    {
        var names = new[] { AIStockScope.BaseMainLabel, AIStockScope.KnowLabel, AIStockScope.NearSmeltLabel, AIStockScope.NearCraftLabel, AIStockScope.NearHandLabel,
            AIStockScope.MineLabel, AIStockScope.MineChestLabel, AIStockScope.OutsideLabel, AIStockScope.NoWayMark, AIStockScope.UnseenMark };
        var set = new HashSet<string>(names);
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")).Replace("\r\n", "\n");
        int at = brief.IndexOf("\n- 상자 수의 범위:", StringComparison.Ordinal);
        int end = at < 0 ? -1 : brief.IndexOf("\n- ", at + 2, StringComparison.Ordinal);
        string list = at < 0 ? "" : brief.Substring(at, (end < 0 ? brief.Length : end) - at);
        var heads = new List<string>();
        foreach (var line in list.Split('\n')) if (line.StartsWith("  - ", StringComparison.Ordinal)) { int c = line.IndexOf(": ", StringComparison.Ordinal); if (c > 0) foreach (var h in line.Substring(4, c - 4).Split(new[] { " / " }, StringSplitOptions.None)) heads.Add(h); }
        var missing = new List<string>();
        foreach (var n in names) { int k = heads.FindAll(h => h.StartsWith(n, StringComparison.Ordinal) && (h.Length == n.Length || h[n.Length] == '(')).Count; if (k != 1) missing.Add($"{n}×{k}"); }
        if (heads.FindAll(h => h.StartsWith(AIStockScope.TakeLabelHead.Trim(), StringComparison.Ordinal)).Count != 1) missing.Add("꺼낼 상자(where …)");
        if (heads.FindAll(h => h.StartsWith(AIStockScope.OutpostLabelHead + "tile:x,y" + AIStockScope.SumTail, StringComparison.Ordinal)).Count != 1) missing.Add("전초기지 tile:x,y 상자 합");
        Program.Check(set.Count == names.Length && Count(brief, "\n- 상자 수의 범위:") == 1 && missing.Count == 0 && list.Contains("'공용'은 모든 상자를 누구나 쓴다는 뜻"),
            $"STK-5 the scope names are distinct constants, each explained once in brief.md's '상자 수의 범위' (and what '공용' means){(missing.Count > 0 ? ": " + string.Join(", ", missing) : "")}");
        bool hasSharedN = RoslynRules.HasStringLiteralMatching(RoslynRules.Parse("Core/AIStockWords.cs"), s => Regex.IsMatch(s, "공용 $|공용 [0-9]"))
            || RoslynRules.HasStringLiteralMatching(RoslynRules.Parse("Core/AIStockScope.cs"), s => Regex.IsMatch(s, "공용 $|공용 [0-9]"));
        Program.Check(!hasSharedN, "STK-5 no string literal in AIStockWords/AIStockScope says '공용 n'");
    }

    // STK-shared: team.shared's '내가 쓸 수 있는 수' and the maintenance '상자 몫' are one count (AIShare.Usable over ReachStockOf: the
    // board's stock with the no-way chests left out); the recipe button's draw check counts the stock as it is (UsableNear)
    public static void RunShared()
    {
        const string Bar = "CopperBar", A = "chest:InventoryChest@2,3", B = "chest:InventoryAncientChest@31,16";
        Func<int, int, bool> inBase = (x, y) => true, noWay = (x, y) => x == 31 && y == 16;
        ShareBoard Board(int inA, int inB)
        {
            var b = new ShareBoard();
            var ca = new BoardChest { Key = A, X = 2, Y = 3, Opened = true, Free = 5, Slots = 18 }; if (inA > 0) ca.Items[Bar] = inA; b.Chests[A] = ca;
            var cb = new BoardChest { Key = B, X = 31, Y = 16, Opened = true, Free = 11, Slots = 18 }; if (inB > 0) cb.Items[Bar] = inB; b.Chests[B] = cb;
            return b;
        }
        // the S2 scene: CopperBar 5 only in the chest with no way
        var s2 = Board(0, 5);
        var reach = s2.StockOf(Bar, inBase, noWay); var all = s2.StockOf(Bar, inBase);
        var r0 = new ShareRegistry();
        var c0 = r0.Count("Claude", Bar, reach, 1000);
        Program.Check(reach.ChestNow == 0 && reach.NoWayN == 5 && reach.NoWayIn[B] == 5 && reach.InChest[B] == 0 && reach.Detail == $"{B} 5 · 가는 길 없음"
                      && all.ChestNow == 5 && all.NoWayN == 0 && all.Detail == $"{B} 5" && c0.MineNow == 0 && c0.MineChestNow == 0,
            "STK-shared the walking stock (noWay given) leaves the no-way chest out (InChest 0) and keeps what it holds in NoWayN; its detail part says '가는 길 없음'; null: the stock as before");
        string text = AIShareBoard.SharedText(Bar, c0, reach.Detail, "", 5, reach.NoWayN);
        Program.Check(text == $"CopperBar — 지금 5({B} 5 · 가는 길 없음) | 내가 쓸 수 있는 수 지금 0·다 나오면 0(가는 길 없는 상자 몫 5는 뺌) | 내 몫 5"
                      && AIShareBoard.SharedText(Bar, r0.Count("Claude", Bar, all, 1000), all.Detail, "", 5) == $"CopperBar — 지금 5({B} 5) | 내가 쓸 수 있는 수 지금 5·다 나오면 5 | 내 몫 5",
            "STK-shared team.shared (the S2 scene): '지금' counts every chest, '내가 쓸 수 있는 수' the walking share with the no-way share said; no no-way share: the line as before");
        Program.Check(AIStockWords.SharedNoWay(8) == "(가는 길 없는 상자 몫 8은 뺌)" && AIStockWords.SharedNoWay(5) == "(가는 길 없는 상자 몫 5는 뺌)" && AIStockWords.SharedNoWay(0) == "" && AIStockWords.SharedNoWay(10) == "(가는 길 없는 상자 몫 10은 뺌)",
            "STK-shared the left-out share's words (the particle after the number)");
        // (가) a reachable 5 + another's deposit of 5 in the no-way chest: the deposit goes once (DepositNow reads InChest 0)
        var sa = Board(5, 5); var ra = new ShareRegistry();
        ra.AddOwed("Grok", Bar, 5, "Gemini", B, "Gemini 몫", 1000); ra.StoreConfirmed("Grok", Bar, 5, B, true, 1100);
        var ca2 = ra.Count("Claude", Bar, sa.StockOf(Bar, inBase, noWay), 2000);
        Program.Check(ca2.StockNow == 5 && ca2.MineNow == 5 && ca2.OthersBacked == 0 && ra.Count("Claude", Bar, sa.StockOf(Bar, inBase), 2000).MineNow == 5,
            "STK-shared (가) reachable 5 + another's deposit 5 in the no-way chest → '내가 쓸 수 있는 수 지금 5' (the deposit is left out once, not twice)");
        // (나) my deposit in the no-way chest: no part of my chest share now
        var rb = new ShareRegistry();
        rb.AddOwed("Grok", Bar, 4, "Claude", B, "Claude 몫", 1000); rb.StoreConfirmed("Grok", Bar, 4, B, true, 1100);
        var cb2 = rb.Count("Claude", Bar, Board(0, 4).StockOf(Bar, inBase, noWay), 2000); var cb3 = rb.Count("Claude", Bar, Board(0, 4).StockOf(Bar, inBase), 2000);
        Program.Check(cb2.MyBackedChestNow == 0 && cb2.MineChestNow == 0 && cb3.MyBackedChestNow == 4 && cb3.MineChestNow == 4,
            "STK-shared (나) my deposit in the no-way chest is no part of '상자 몫' now (MyBackedChestNow 0); with a way it is (4)");
        // (다) the no-way chest beside the workbench holds 8, another holds 3, I need 5: the button's check (the stock as it is) presses,
        // the walking share is 0, the report's near scope says 8
        var sc = Board(0, 8); var rc = new ShareRegistry();
        rc.Publish(new SharePublish { Member = "Grok", Index = 0, Source = "g", ProgressSig = "s", Claims = new List<ShareClaim> { new ShareClaim { Item = Bar, Count = 3 } } }, 500);
        var near = rc.Count("Claude", Bar, sc.StockOf(Bar, inBase), 1000); var walk = rc.Count("Claude", Bar, sc.StockOf(Bar, inBase, noWay), 1000);
        var need = new DrawNeed { Item = Bar, Need = 5, Bag = 0, NearChests = 8, NearOutside = 0 };
        var bChest = Chest(31, 16, "base", true, (Bar, 8)); bChest.Way = NoWayRec;
        var nearPart = AIStockScope.Part("near:station:CopperWorkbench@30,15", AIStockScope.NearCraftLabel, AIStockScope.Near(new[] { bChest }, 30, 15), false);
        Program.Check(near.MineChestNow == 5 && AIShareRules.ChestDrawCheck(new List<DrawNeed> { need }, _ => near).Count == 0
                      && walk.MineChestNow == 0 && AIShareRules.ChestDrawCheck(new List<DrawNeed> { need }, _ => walk).Count == 1 && nearPart.Count(Bar) == 8,
            "STK-shared (다) a no-way chest beside the workbench (8, another's 3, need 5): the button's check on the stock as it is presses (5), the walking share is 0, near says 8");
        // (다) in the plan check: the craft beside the workbench draws from the Near pocket (the stock as it is) — 5 of the 8 less Grok's 3,
        // not short; a take walking to that chest spends the Now pocket (the walking stock) — 0
        var budget = rc.Budget("Claude", new[] { Bar }, it => sc.StockOf(it, inBase, noWay), 1000, null, it => sc.StockOf(it, inBase));
        const string Bench = "station:CopperWorkbench@30,15";
        PlanWorld PW()
        {
            var pw = new PlanWorld { Share = budget.Copy(), ShareHeld = it => it == Bar };
            pw.NearStation[Bench + "|" + Bar] = 8;
            pw.Craft = (item, where) => { var cc = new PlanCraftCost { OutPerCall = 1 }; cc.Costs.Add((Bar, 5)); return item == "CopperAnvil" ? cc : null; };
            return pw;
        }
        var craftWalk = AIPlanMaterials.Walk(new List<PlanStep> { new PlanStep("craft", "CopperAnvil", 1, Bench) }, PW());
        var takeWorld = PW(); takeWorld.Chests.Add(new PlanChest { Key = "31,16", X = 31, Y = 16, Items = { [Bar] = 8 } });
        var takeWalk = AIPlanMaterials.Walk(new List<PlanStep> { new PlanStep("take", Bar, 5, null) }, takeWorld);
        Program.Check(budget.Left(Bar, ShareSource.Near) == 5 && budget.Left(Bar, ShareSource.Now) == 0 && !craftWalk.Short && takeWalk.Short && takeWalk.Direct[0].Have == 0,
            "STK-shared (다) the plan check: a craft beside the workbench counts the Near pocket (5: not short, as the button), a take walking to the chest the Now pocket (0)");
        var nb = budget.Copy(); int drew = nb.Take(Bar, 5, ShareSource.Near);
        Program.Check(drew == 5 && nb.Left(Bar, ShareSource.Near) == 0 && nb.Left(Bar, ShareSource.Now) == 0 && new ShareBudget(new Dictionary<string, int> { [Bar] = 4 }, null).Left(Bar, ShareSource.Near) == 4,
            "STK-shared a Near draw spends the Near pocket (the walking ones only past the no-way part); no Near pocket given: the Now pocket");
        var sh = RoslynRules.Parse("AIShare.Shares.cs");
        var wb = RoslynRules.Parse("AIShare.WorldBoard.cs");
        var pm = RoslynRules.Parse("Core/AIPlanMaterials.cs");
        var pressAvail = RoslynRules.FindMethod(sh, "PressAvailable", "AIShare");
        var takeAllowed = RoslynRules.FindMethod(sh, "ChestTakeAllowed", "AIShare");
        var reachStock = RoslynRules.FindMethod(wb, "ReachStockOf", "AIShare");
        Program.Check(RoslynRules.HasCall(sh, "ReachStockOf") && RoslynRules.HasCall(sh, "Registry.Budget") && RoslynRules.HasMemberAccess(pm, "ShareSource.Near")
                      && RoslynRules.HasCall(sh, "AIShareRules.ChestDrawCheck") && RoslynRules.HasCall(pressAvail, "UsableNear")
                      && RoslynRules.HasCall(takeAllowed, "Usable") && !RoslynRules.HasCall(takeAllowed, "UsableNear")
                      && RoslynRules.HasCall(reachStock, "Board.StockOf") && RoslynRules.HasMemberAccess(wb, "AIChestStock.NoWayAt"),
            "STK-shared the walking count (Usable · Budget · ChestTakeAllowed) reads ReachStockOf; the button's checks (ChestDrawCheck · PressAvailable) read UsableNear (the stock as it is)");
    }

    // STK-3 (basestock.on): team.base's sum and no-way line and body.stock come of the same StockPart — the same items, summed count and
    // no-way chests; the head counts every chest, the sum the chests summed; the no-way line's time is made from the record and now
    public static void RunTeam()
    {
        const long T = 7_000_000_000;
        var bases = new List<ShareBase> { new ShareBase("base", true, 0, 0) };
        string BaseOf(int x, int y) => AIBaseStock.BaseOf(bases, null, x, y);
        BoardChest BC(int x, int y, int free, params (string item, int n)[] items)
        { var c = new BoardChest { Key = $"chest:InventoryChest@{x},{y}", X = x, Y = y, Free = free, Slots = 18, Opened = true }; foreach (var (it, n) in items) c.Items[it] = n; return c; }
        var b = new ShareBoard(); var st = new BaseStockState();
        AIBaseStock.Apply(b, st, "base", new List<BoardChest> { BC(3, 4, 5, ("Wood", 9), ("CopperOre", 22)), BC(-5, 2, 18), BC(12, 16, 11, ("CopperBar", 5)) }, true, null, BaseOf, T - 1_000);
        // the snapshot's chests (as AIChestStock makes them): (12,16) with a no-way record 2 minutes before T
        var chests = new List<StockChest>();
        foreach (var c in b.Chests.Values)
        {
            var sc = new StockChest { Key = c.Key, X = c.X, Y = c.Y, BaseId = "base", FromTable = true, Opened = c.Opened, Free = c.Free, Slots = c.Slots };
            foreach (var kv in c.Items) sc.Items[kv.Key] = kv.Value;
            if (c.X == 12) sc.Way = new ChestWay(true, T / 1000 - 120, true, 11, 16, "목표 쪽 도구 부족 벽 22개");
            chests.Add(sc);
        }
        var part = AIStockScope.Part(AIStockScope.BaseKey("base"), AIStockScope.BaseLabel("base", true), chests, true);
        var head = st.Get("base"); part.Stale = head.Stale;   // as AIChestStock fills it
        var parts = new List<StockPart> { part, AIStockScope.Part(AIStockScope.KnowKey, AIStockScope.KnowLabel, chests, true) };
        var t = AIShareBoard.BuildTeam(b, "Claude", new HashSet<string>(), bases, 0, 0, new List<TeamSharedRow>(), null, ms => AIBaseStock.Ago(T, ms), T, st, null, parts);
        var tBase = AIShareBoard.RenderBaseLines(t);
        string line = tBase.Find(l => l.StartsWith("공용 상자", StringComparison.Ordinal)) ?? "", way = tBase.Find(l => l.StartsWith("가는 길 없는 상자", StringComparison.Ordinal)) ?? "";
        string json = AIStockWords.Json(parts, null);
        Program.Check(line == "공용 상자 3개(1초 전 읽음) · 남은 칸 23: 본 기지 상자 합(상자 2개) CopperOre 22·Wood 9"
                      && line.Contains(AIStockWords.SumPartItems(part)) && !line.Contains("CopperBar") && !line.Contains("@12,16"),
            $"STK-3 team.base's chest line: the head counts every chest (3) and opened free slots (23), the sum is the base part's (the no-way chest left out) — '{line}'");
        Program.Check(way == "가는 길 없는 상자 chest:InventoryChest@12,16 빈 칸 11/18: CopperBar 5 — 2분 전 (11,16)에서 길 못 찾음(목표 쪽 도구 부족 벽 22개)"
                      && t.HasShownId("chest:InventoryChest@12,16") && tBase.IndexOf(way) == tBase.IndexOf(line) + 1,
            $"STK-3 the no-way chest's own line after the base's line: its identifier (shown: chests / places leave it), contents, '2분 전' from the record, from where, the walk's words — '{way}'");
        Program.Check(json.Contains("\"base:base\":{\"label\":\"본 기지 상자 합\",\"summed\":2,\"stale\":false,\"items\":{\"CopperOre\":22,\"Wood\":9},\"unseen\":[],\"noway\":[{\"at\":[12,16],\"items\":{\"CopperBar\":5}}]}")
                      && json.Contains("\"know\":{\"label\":\"아는 상자 합(남의 몫 포함)\",\"summed\":2,"),
            "STK-3 body.stock's base:base is the same part: label, summed, items and the no-way chest as team.base says them" + (json.Contains("\"base:base\"") ? "" : ": " + json));
        // a table read without the part (parts null): the part is made of the board's chests (no way record known there)
        var t0 = AIShareBoard.BuildTeam(b, "Claude", new HashSet<string>(), bases, 0, 0, new List<TeamSharedRow>(), null, ms => AIBaseStock.Ago(T, ms), T, st);
        var t0Base = AIShareBoard.RenderBaseLines(t0);
        Program.Check((t0Base.Find(l => l.StartsWith("공용 상자", StringComparison.Ordinal)) ?? "").EndsWith("· 남은 칸 34: 본 기지 상자 합(상자 3개) CopperBar 5·CopperOre 22·Wood 9", StringComparison.Ordinal) && !t0Base.Exists(l => l.StartsWith("가는 길 없는 상자", StringComparison.Ordinal)),
            "STK-3 no parts given: the sum of every table chest of the base, no no-way line");
        // the chests field's tail of a chest with no way (outside the bases): when and from where, no walk words (team.base has them)
        Program.Check(AIStockWords.ChestNoWayTail(new ChestWay(true, 1000, true, 2, 5, "벽"), 1120) == " — 가는 길 없음(2분 전 (2,5)에서)" && AIStockWords.ChestNoWayTail(default(ChestWay), 1120) == ""
                      && AIStockWords.ChestNoWayTail(new ChestWay(true, 1000, false, 0, 0, ""), 1030) == " — 가는 길 없음(30초 전)",
            "STK-3 chests: a chest with no way ends ' — 가는 길 없음(2분 전 (2,5)에서)' (the time made at send)");
    }

    // STK-plan: the plan check's take counts the chests the executor takes from for that where (PlanWorld.TakeIn), named by its scope;
    // the smelt tail says the bag and the 10 tiles beside the station, and the base's sum when more lies past them. STK-time (part):
    // the craft block words carry no relative time
    public static void RunPlan()
    {
        PlanWorld W()
        {
            var w = new PlanWorld();
            w.Chests.Add(new PlanChest { Key = "2,3", X = 2, Y = 3, Items = { ["CopperBar"] = 2 } });     // a main-base chest
            w.Chests.Add(new PlanChest { Key = "200,1", X = 200, Y = 1, Items = { ["CopperBar"] = 6 } }); // an outpost's chest
            w.Chests.Add(new PlanChest { Key = "31,16", X = 31, Y = 16, Items = { ["CopperBar"] = 5 } }); // a main-base chest with no way
            w.ChestRoute = c => c.Key != "31,16";
            return w;
        }
        var steps = new List<PlanStep> { new PlanStep("take", "CopperBar", 8, "base:main") };
        var scoped = W(); scoped.TakeIn = (where, item) => c => c.Key != "200,1"; scoped.TakeLabel = where => AIStockScope.TakeLabel(where);
        var walk = AIPlanMaterials.Walk(steps, scoped); var old = AIPlanMaterials.Walk(steps, W());
        // GC1 (이동 재구축 3c-3): the chest found with no way lately counts too (after the chests with a way, said by place): 2 + 5 of 8
        Program.Check(walk.Short && walk.Direct[0].Have == 7 && walk.Direct[0].HaveText == "꺼낼 상자(where base:main); 가는 길 없는 상자 (31,16)에 CopperBar 5"
                      && old.Direct.Count == 0,
            $"STK-plan · GC1 take base:main counts the chests ChestWhere takes (2 + the no-way chest's 5 after it, not the outpost's 6), named '꺼낼 상자(where base:main)', the no-way chest said by place — '{(walk.Direct.Count > 0 ? walk.Direct[0].HaveText : "")}'; no TakeIn: every known chest as before");
        var text = AIPlanMaterials.ShortText(walk);
        Program.Check(text == "계획 재료 부족 예상: CopperBar 1 모자람(1단계 take CopperBar 8 base:main: 7/8 — 꺼낼 상자(where base:main); 가는 길 없는 상자 (31,16)에 CopperBar 5).",
            "STK-plan the plan check's words (2-6 (6)): " + text);
        // the smelt tail: the bag and the chests within 10 tiles of the station, then the base's sum when more of the ore lies past them
        var sw = W();
        sw.Smelt = (output, where) => output == "CopperBar" ? new PlanSmeltCost { Station = "station:Furnace@6,-7", Input = "CopperOre", Per = 1 } : null;
        sw.StationBaseSum = (station, item) => station == "station:Furnace@6,-7" && item == "CopperOre" ? "본 기지 상자 합 CopperOre 22" : "";
        sw.TakeIn = scoped.TakeIn; sw.TakeLabel = scoped.TakeLabel;
        var st = AIPlanMaterials.ShortText(AIPlanMaterials.Walk(steps, sw));
        Program.Check(st != null && st.Contains("CopperBar 제련 가능 0(가방·시설 10칸 안 상자의 CopperOre 0; 본 기지 상자 합 CopperOre 22)"),
            "STK-plan the smelt tail names the scope and the base's sum past it: " + st);
        var pmRoot = RoslynRules.Parse("AIPlanner.Materials.cs");
        Program.Check(RoslynRules.HasCall(pmRoot, "AIChestStock.TakeIn")
                      && RoslynRules.HasMemberAccess(pmRoot, "AIStockScope.KnowLabel")
                      && RoslynRules.HasCall(pmRoot, "AIStockScope.TakeLabel"),
            "STK-plan the game side: AIPlanner.Materials calls AIChestStock.TakeIn and AIStockScope.TakeLabel/KnowLabel");
        var f = new CraftFacts { ShortText = "CopperBar 5/8(가방 5, 제작대 10칸 안 상자 0; 본 기지 상자 합 0, 가는 길 없는 상자 (31,16)에 5)", StationNote = "목표가 정한 제작대: station:CopperWorkbench@-18,37", StationKnown = true };
        string words = CraftScriptState.CraftShortWords(f), dflt = CraftScriptState.CraftShortWords(new CraftFacts());
        Program.Check(words.StartsWith("막힌 때 재료 부족: CopperBar 5/8(가방 5, 제작대 10칸 안 상자 0; 본 기지 상자 합 0, 가는 길 없는 상자 (31,16)에 5)", StringComparison.Ordinal)
                      && dflt == "막힌 때 재료 부족: 가방과 제작대 10칸 안 상자를 합해도 모자람" && !Regex.IsMatch(words + dflt, "[0-9]+(초|분|시간) 전"),
            "STK-time the craft block words (why_ended) say the scope and carry no relative time");
        var csRoot = RoslynRules.Parse("AIBrain.CraftScript.cs");
        Program.Check(RoslynRules.HasCall(csRoot, "AIChestStock.BaseOfTile") && RoslynRules.HasCall(csRoot, "BaseNote"),
            "STK-plan C3 wiring: AIBrain.CraftScript passes BaseOfTile into BaseNote");
        RunBaseNoteScene();
    }

    // STK-gear (STK-5's '공용 n' for the maintenance fields): what a member has of an item is one form in me.gear, the station's build,
    // maintain_options and the new-gear cost — '가방 n·상자 몫 m·무덤 k' (상자 몫 = AIShare.Usable's chest part)
    public static void RunGear()
    {
        var c = new RepairCtx { ScrapBag = 2, ScrapShared = 11, StationKey = "", Build = { ("Wood", 5, 12, 9), ("CopperBar", 5, 5, 0) } };
        Program.Check(AIRepairFacts.Words(1, c) == "수리: 폐품 조각 1(가방 2·상자 몫 11) · 수리대 짓기 Wood 5(가방 12·상자 몫 9)·CopperBar 5(가방 5·상자 몫 0)"
                      && AIRepairFacts.Have(0, 4026, 0, true) == "가방 0·상자 몫 4026·무덤 0" && AIRepairFacts.Have(1, 0, 3) == "가방 1·상자 몫 0·무덤 3",
            "STK-gear me.gear's repair facts and the station's build say '가방 n·상자 몫 m' (2-6 (7)); maintain_options says the graves too");
        var g = new GearCase { Id = "CopperMiningPick", Place = "슬롯 14", Amount = 60, Max = 400, RepairScrap = 1, RepairByGame = true, RepairAt = "@-17,9" };
        string line = AIGearCompare.Line(g, new ScrapHave { Bag = 0, Shared = 4026, Graves = 0 }, new List<SalvageOption>(), "");
        Program.Check(line.Contains("· 가진 ScrapPart 가방 0·상자 몫 4026·무덤 0 → 충분"), "STK-gear maintain_options: " + line);
        var gearFiles = new[] { "Core/AIRepairFacts.cs", "Core/AIGearCompare.cs", "Core/AIReportGear.cs", "AIMaintenance.cs", "AIMaintenance.Facts.cs" };
        bool badGearLit = gearFiles.Any(gf => RoslynRules.HasStringLiteralMatching(RoslynRules.Parse(gf), s => Regex.IsMatch(s, "[+·]공용 |\\+내 무덤|가진 $")));
        var repGear = RoslynRules.Parse("Core/AIReportGear.cs");
        var maint = RoslynRules.Parse("AIMaintenance.cs");
        Program.Check(!badGearLit && RoslynRules.HasCall(repGear, "AIRepairFacts.Have") && RoslynRules.HasCall(maint, "AIShare.Usable"),
            "STK-gear no maintenance string literal says '공용 n' (one form through AIRepairFacts.Have; counts stay AIShare.Usable's)");
    }

    // STK-open: the craft rules have no 'open a chest to look' branch — a take with no chest errand row ends blocked at once, and brief.md's
    // take line says so. STK-time: the take block words (why_ended) carry no relative time; they name the scope, its no-way chests and
    // its chests no one read inside (2-6 (9))
    public static void RunOpen()
    {
        var coreRoot = RoslynRules.Parse("Core/AICraftScript.cs");
        var csRoot = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var f = new CraftFacts { Step = GoalKind.Take, Now = 0f, StepKey = "t", Hp = 100, MaxHp = 100, Hunger = 80, TakeMoved = 2, TakeCount = 8,
            ChestFailure = new ChestBlock(StepWhy.ChestNoWay, "꺼낼 상자(where base:main) — (31,16)에 CopperBar 5, 가는 길 없음", true) };
        var p = new CraftScriptState(1).Decide(new List<CraftRow>(), f, CraftScriptParams.Default);
        Program.Check(p.Blocked && p.BlockedWhy == "이번 단계에 2/8개는 꺼내 가방에 있음, 나머지 6개: 꺼낼 상자(where base:main) — (31,16)에 CopperBar 5, 가는 길 없음",
            "STK-open a take with no chest errand row ends blocked at once with the scope's facts (the S2 words): " + p.BlockedWhy);
        Program.Check(!RoslynRules.HasIdentifier(coreRoot, "OpenChest") && !RoslynRules.HasStringLiteral(coreRoot, "C6-상자열어보기")
                      && !RoslynRules.HasIdentifier(csRoot, "_csOpen") && !RoslynRules.HasMemberAccess(csRoot, "CraftRole.OpenChest")
                      && !RoslynRules.HasStringLiteral(csRoot, "지금 내용은 모름"),
            "STK-open no open-chest role, rule or loading left in the craft rules");
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")).Replace("\r\n", "\n");
        Program.Check(!brief.Contains("열어 본 적 없는 가장 가까운 기지 상자를 열어 보러 간다")
                      && brief.Contains("지목 chest:x,y는 실시간/기지 표 확정 부족 외엔 가서 확인, 다른 상자·제련 대체 안 함")
                      && brief.Contains("chest:x,y take로 열면 확인"),
            "STK-open brief.md's take line: direct-named take does not replace with other chests/smelt, unseen chest opened via named take");
        var blocked = new ChestBlocks();
        blocked.Note(2, 3, "Wood", 4, 0, 0, true, new ChestBlock(StepWhy.ShareShort, "내 몫 없음"));
        blocked.Note(-32, -1, "Wood", -1, -1, 0, false, ChestBlock.Unknown("내용 미확인"));
        var withUnseen = blocked.Summary(false, AIStockScope.KnowLabel, 1000);
        Program.Check(withUnseen.Kind == StepWhy.ShareShort && withUnseen.Words.Contains("(2,3) Wood 4개")
                      && withUnseen.Words.Contains("내 몫 0개") && withUnseen.Words.Contains("(-32,-1)") && withUnseen.Words.Contains("미확인")
                      && !Regex.IsMatch(p.BlockedWhy + withUnseen.Words, "[0-9]+(초|분|시간) 전"),
            "STK-time a live share cut and an unseen chest retain their own evidence: " + withUnseen.Words);
        var pickMethod = RoslynRules.FindMethod(csRoot, "CraftScriptPick", "AIBrain");
        var summary = RoslynRules.FindMethod(csRoot, "CandidateChestBlock", "AIBrain");
        Program.Check(RoslynRules.HasCall(pickMethod, "CandidateChestBlock") && RoslynRules.HasCall(summary, "blocks.Summary")
                      && !RoslynRules.HasCall(pickMethod, "AIChestStock.TakeIn") && !RoslynRules.HasCall(pickMethod, "AIChestWay.Check")
                      && !RoslynRules.HasCall(summary, "AIInventory.ErrandRoute"),
            "STK-open CraftScriptPick consumes the candidates' stock and route failures without probing again");
    }

    // STK-body (S9): the bridge's body carries stock beside report (never in it); the bridge reads the chests from it and no longer reads
    // team.base / chests text for a count
    public static void RunBody()
    {
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var plDel = RoslynRules.Parse("AIPlanner.Delivery.cs");
        var rp = RoslynRules.Parse("AIPlanReport.cs");
        var stock = RoslynRules.Parse("Core/AIReportStock.cs");
        string bridge = Path.Combine(Repo.Root, "Tools", "ai-bridge");
        string sr = File.ReadAllText(Path.Combine(bridge, "select-retrieve.mjs")), plan = File.ReadAllText(Path.Combine(bridge, "plan.mjs")), sel = File.ReadAllText(Path.Combine(bridge, "select.mjs"));
        Program.Check(RoslynRules.HasCall(plDel, "AIReportStock.BridgeJson")
                      && RoslynRules.HasAssignmentTo(rp, "Stock")
                      && !RoslynRules.HasMemberAccess(pl, "S.ReportStock") && !RoslynRules.HasMemberAccess(plDel, "S.ReportStock")
                      && RoslynRules.FindMethod(stock, "BridgeJson", "AIReportStock", 1) != null,
            "STK-body the body sent to the bridge: stock beside report via AIReportStock.BridgeJson(built.Stock), no S.ReportStock");
        Program.Check(!sr.Contains("TABLE_ROW") && !sr.Contains("tableChests") && !sr.Contains("든 것 합") && sr.Contains("import { readStock, inKnow, knowText, judge, stationsOf, placedOf } from './stock.mjs';")
                      && plan.Contains("const side = readSideBundle(body, report);") && sel.Contains("stock: readStock(b.stock)") && File.Exists(Path.Combine(bridge, "stock.mjs")),
            "STK-body the bridge reads body.stock (stock.mjs) and no team.base text for a count (no table row regex left)");
    }

    // the code review's small ones: a named take's scope name, a sum with no chest counted, the outside lines
    // (Take block chest count & Check loop are executed by TakeScene TK1-1~5, A1 ①)
    public static void RunReview()
    {
        var w = new PlanWorld { TakeLabel = AIStockScope.TakeLabel };
        w.Chests.Add(new PlanChest { Key = "31,16", X = 31, Y = 16, Items = { ["Wood"] = 2 } });
        var walk = AIPlanMaterials.Walk(new List<PlanStep> { new PlanStep("take", "Wood", 5, "chest:31,16") }, w);
        Program.Check(walk.Short && walk.Direct[0].HaveText == "꺼낼 상자(where chest:31,16)",
            "STK-review a take naming a chest says its scope's name, not '아는 상자': " + (walk.Direct.Count > 0 ? walk.Direct[0].HaveText : ""));
        var none = AIStockScope.Part("base:base", AIStockScope.BaseMainLabel, new[] { Chest(1, 1, "base", false) }, true);
        Program.Check(AIStockWords.SumPartItems(none) == "없음" && !AIStockWords.SumPartItems(none).Contains("비어 있음"),
            "STK-review a base sum with no chest counted says '없음', not '비어 있음' (모르면 모름)");
        string json = AIStockWords.Json(new List<StockPart>(), new List<(int x, int y, int line, Dictionary<string, int> items)> { (-32, -1, 3, new Dictionary<string, int> { ["Wood"] = 2 }) });
        Program.Check(json.EndsWith("\"outside_lines\":[{\"at\":[-32,-1],\"line\":3,\"items\":{\"Wood\":2}}]")
                      && !RoslynRules.HasCall(RoslynRules.Parse("AIBase.Facts.cs"), "stock.OutsideLines.Add")
                      && RoslynRules.HasCall(RoslynRules.Parse("Core/AIReportStock.cs"), "RenderedChestSideIndices"),
            "STK-review outside_lines are computed in one place via AIReportStock.RenderedChestSideIndices without duplicate CollectOutside or static NoteOutsideLines writes");
    }

    public static void RunWay()
    {
        // the record's rules (the member's failure memory: a way not found, PlanNone)
        var me = new GatherWayTests.Here(); var mem = new AIWayMemory(); me.M.T = 10f;
        mem.NotePlanNone(me, 31, 16, "목표 쪽 도구 부족 벽 22개", "chest:31,16", (11, 16), false, 1); long at0 = me.Unix;
        me.M.T = 10f + mem.P.PlanNoneSeconds - 0.5f; var w = mem.ChestWayAt(me, 31, 16);
        me.M.T = 10f + mem.P.PlanNoneSeconds; bool gone = !mem.ChestWayAt(me, 31, 16).NoWay;
        Program.Check(w.NoWay && w.AtUnix == at0 && w.HasFrom && w.FromX == 11 && w.FromY == 16 && w.Why == "목표 쪽 도구 부족 벽 22개" && gone,
            "STK-way: a record holds the time (unix), where the member stood and the walk's words, and lets go PlanNoneSeconds after the last write");

        RunChestWayScene();

        // C1-2: .partial member access is absent in owner 3 files (AIChestWay.Reaches is the single reader)
        var way = RoslynRules.Parse("AIChestWay.cs");
        var inv = RoslynRules.Parse("AIInventory.cs");
        var bas = RoslynRules.Parse("AIBase.cs");
        var share = RoslynRules.Parse("AIPlanner.Share.cs");
        Program.Check(!RoslynRules.HasMemberAccess(inv, ".partial") && !RoslynRules.HasMemberAccess(bas, ".partial") && !RoslynRules.HasMemberAccess(share, ".partial"),
            "STK-way: '.partial' is read in AIChestWay.Reaches alone (0 accesses in AIInventory/AIBase/AIPlanner.Share)");

        // Every AIChestWay.Found call outside AIChestWay.cs must be guarded by AIChestWay.Reaches, in-reach ErrandRoute, or NoteOpened
        var founds = new List<string>();
        foreach (var f in Directory.GetFiles(RoslynScene.ScriptsRoot, "*.cs", SearchOption.AllDirectories))
        {
            if (f.EndsWith("AIChestWay.cs", StringComparison.OrdinalIgnoreCase)) continue;
            var root = RoslynRules.ParseFullPath(f);
            foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(c => RoslynRules.MatchesCall(c, "AIChestWay.Found")))
            {
                var method = call.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                var enclosingIf = call.Ancestors().OfType<IfStatementSyntax>().FirstOrDefault();
                bool guardedByReaches = enclosingIf != null && RoslynRules.HasCall(enclosingIf.Condition, "AIChestWay.Reaches");
                bool inNoteOpened = method != null && method.Identifier.ValueText == "NoteOpened";
                bool inErrandReach = method != null && method.Identifier.ValueText == "ErrandRoute"
                    && enclosingIf != null && RoslynRules.HasMemberAccess(enclosingIf.Condition, "AIBase.ChestReach");
                if (!guardedByReaches && !inNoteOpened && !inErrandReach)
                    founds.Add($"{Path.GetFileName(f)}:{call.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
            }
        }
        var noteOpened = RoslynRules.FindMethod(bas, "NoteOpened", "AIBase");
        Program.Check(founds.Count == 0 && RoslynRules.HasCall(noteOpened, "AIChestWay.Found"),
            "STK-way: every AIChestWay.Found is an opened chest (NoteOpened), in-reach ErrandRoute, or guarded by AIChestWay.Reaches" + (founds.Count > 0 ? ": " + string.Join(" | ", founds) : ""));

        var ofMethod = RoslynRules.FindMethod(way, "Of", "AIChestWay");
        Program.Check(RoslynRules.HasCall(share, "AIChestWay.Check") && !RoslynRules.HasCall(share, "ErrandRoute")
                      && RoslynRules.HasCall(ofMethod, "AIWayLayer.Memory.ChestWayAt") && !RoslynRules.HasCall(way, "FirstCached"),
            "STK-way: AIPlanner.Share asks AIChestWay.Check (no direct ErrandRoute); AIChestWay.Of reads record only (no FirstCached)");

        // No route book symbols remain in Assets/AIPlayerSpike/Scripts
        var touch = new List<string>();
        foreach (var f in Directory.GetFiles(RoslynScene.ScriptsRoot, "*.cs", SearchOption.AllDirectories))
        {
            var r = RoslynRules.ParseFullPath(f);
            if (RoslynRules.HasIdentifier(r, "chestRoutes") || RoslynRules.HasIdentifier(r, "ChestRoutes") || RoslynRules.HasIdentifier(r, "ChestRouteBook"))
                touch.Add(Path.GetFileName(f));
        }
        Program.Check(touch.Count == 0 && RoslynRules.HasCall(RoslynRules.FindMethod(way, "Found", "AIChestWay"), "AIWayLayer.Memory.ChestFound")
                      && RoslynRules.HasCall(RoslynRules.FindMethod(way, "PlanFound", "AIChestWay"), "AIWayLayer.Memory.Planned")
                      && RoslynRules.HasCall(RoslynRules.FindMethod(way, "NotFound", "AIChestWay"), "AIWayLayer.Memory.NoteChestNoWay"),
            "STK-way: no route book symbol in mod; Found/PlanFound/NotFound delegate to AIWayLayer.Memory" + (touch.Count > 0 ? ": " + string.Join(", ", touch) : ""));

        // StoredRow execution is covered by TakeScene TK2-1~6 (A1 ①); verify AIBase and AIFarmSeedFetch call AIChestWay
        Program.Check(RoslynRules.HasCall(bas, "AIChestWay.NotFound") && RoslynRules.HasCall(bas, "AIChestWay.Found") && RoslynRules.HasCall(bas, "AIChestWay.PlanFound")
                      && RoslynRules.HasCall(RoslynRules.Parse("AIFarmSeedFetch.cs"), "AIChestWay.Of"),
            "STK-way: AIBase writers and AIFarmSeedFetch reader go through AIChestWay (StoredRow covered by TakeScene TK2)");
    }

    // 원문: AIBrain.CraftScript.cs BaseNote(StockPart, StockPart, string) / 드라이버: Core StockPart·StockChest·AIStockScope 실물 (스텁 0)
    static void RunBaseNoteScene()
    {
        string baseNoteSrc = RoslynScene.Method("AIBrain.CraftScript.cs", "AIBrain", "BaseNote", 3);
        string driver = @"
using System;
using System.Collections.Generic;

namespace BaseNoteSceneNS
{
    public static class AIBrain
    {
        " + baseNoteSrc + @"
        public static string Call(StockPart basePart, StockPart near, string item) => BaseNote(basePart, near, item);
    }
}
";
        var asm = RoslynScene.Compile("BaseNoteScene", driver);
        var call = (Func<StockPart, StockPart, string, string>)asm.GetType("BaseNoteSceneNS.AIBrain")
            .GetMethod("Call", BindingFlags.Public | BindingFlags.Static)
            .CreateDelegate(typeof(Func<StockPart, StockPart, string, string>));

        var okChest = Chest(2, 3, "base", true, ("CopperBar", 3));
        var nearNoWay = Chest(9, 8, "base", true, ("CopperBar", 4)); nearNoWay.Way = NoWayRec;
        var farNoWay = Chest(31, 16, "base", true, ("CopperBar", 5)); farNoWay.Way = NoWayRec;
        var basePart = AIStockScope.Part(AIStockScope.BaseKey("base"), AIStockScope.BaseMainLabel, new[] { okChest, nearNoWay, farNoWay }, true);
        var nearWithA = AIStockScope.Part("near:s", AIStockScope.NearCraftLabel, new[] { nearNoWay }, false);
        var nearWithBoth = AIStockScope.Part("near:s", AIStockScope.NearCraftLabel, new[] { nearNoWay, farNoWay }, false);

        string sNull = call(null, nearWithA, "CopperBar");
        string sDedup = call(basePart, nearWithA, "CopperBar");
        string sNoNear = call(basePart, null, "CopperBar");
        string sAllNear = call(basePart, nearWithBoth, "CopperBar");

        Program.Check(sNull == ""
                      && sDedup == "; 본 기지 상자 합 3, 가는 길 없는 상자 (31,16)에 5"
                      && sNoNear.Contains("(9,8)에 4") && sNoNear.Contains("(31,16)에 5")
                      && sAllNear == "; 본 기지 상자 합 3",
            $"STK-plan scene BaseNote: null='{sNull}', dedup='{sDedup}', noNear='{sNoNear}', allNear='{sAllNear}'");
    }

    // 원문: AIChestWay.Reaches·Check, AIInventory.ErrandRoute, AIApproach.FirstCached, AIWayLayer.Memory.PlanResult, AIChestStock.TakeIn
    // 드라이버: 발판 목록과 PlanC 결과, 상자 기억 저장소, 게임 관측을 대체한다.
    static void RunChestWayScene()
    {
        string reachesSrc = RoslynScene.Method("AIChestWay.cs", "AIChestWay", "Reaches", 1);
        string checkSrc = RoslynScene.Method("AIChestWay.cs", "AIChestWay", "Check", 4);
        string errandSrc = RoslynScene.Method("AIInventory.cs", "AIInventory", "ErrandRoute", 7);
        string firstSrc = RoslynScene.Method("AIApproach.cs", "AIApproach", "FirstCached", 7);
        string resultSrc = RoslynScene.Method("AIWayLayer.Targets.cs", "Memory", "PlanResult", 4);
        string takeInSrc = RoslynScene.Method("AIChestStock.cs", "AIChestStock", "TakeIn", 6);

        string driver = @"
using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace ChestWaySceneNS
{
    public class World { }
    public struct Entity { }
    public enum ObjectID { Wood = 1, CopperBar = 2 }
    public class TunnelPlan
    {
        public bool partial, ShutLeg, noCloser;
        public TunnelPlan edgeLeg;
        public string frontWords;
        public List<int2> path = new List<int2>();
    }
    public static class AITunnel
    {
        public sealed class MaterialPlans : IDisposable
        {
            public bool Closed;
            public void Dispose() => Closed = true;
        }
    }
    public class AIAgent { public static AIAgent InScope = new AIAgent(); public string Id = ""member""; }
    public static class AIPlaceGoal
    {
        public static List<string> Results = new List<string>();
        public static void LogChangedBy(string key, string value, string line) => Results.Add(value);
    }
    public class VisibleChest { public float dist; }

    public static class AIBase
    {
        public const float ChestReach = 2.5f;
        public class ChestMem { public int2 tile; public string baseId = """"; }
        public static List<ChestMem> KnownChests() => AIChestStock.Current.Mems;
        public static bool HasJustLooked;
        public static int2 JustLookedTile;
        public static bool JustLooked(long nowUnix, out int2 tile) { tile = JustLookedTile; return HasJustLooked; }
    }
    public static class AIBody
    {
        public static float3 PlayerPos = new float3(10, 0, 20);
        public static float3 Pos(World w, Entity p) => PlayerPos;
        public static int2 TileOf(float3 f) => new int2((int)f.x, (int)f.z);
    }
    public static class AIChestPair
    {
        public static VisibleChest NextVisible;
        public static VisibleChest Visible(World w, Entity p, AIBase.ChestMem m, bool own) => NextVisible;
    }
    public static class AIApproach
    {
        public static TunnelPlan NextPlan;
        public static string NextWhy = """";
        " + firstSrc + @"
    }
    public static class AIBrain
    {
        public sealed class SyncBatchScope : IDisposable
        {
            public static int Created, Disposed;
            public SyncBatchScope() { Created++; }
            public void Dispose() { Disposed++; }
        }
        public static List<(int x, AITunnel.MaterialPlans owner)> Calls = new List<(int, AITunnel.MaterialPlans)>();
        public static List<SyncBatchScope> SyncBatches = new List<SyncBatchScope>();
        public static Func<int2, TunnelPlan> Search;
        public static TunnelPlan PlanC(World w, Entity p, int2 tile, out string why, bool walkOnly, AITunnel.MaterialPlans materialPlans, SyncBatchScope syncBatch = null)
        {
            Calls.Add((tile.x, materialPlans));
            SyncBatches.Add(syncBatch);
            why = Search == null ? AIApproach.NextWhy : ""stand "" + tile.x;
            return Search == null ? AIApproach.NextPlan : Search(tile);
        }
    }
    public static class AIWayLayer
    {
        public static class Memory
        {
            public static Dictionary<int2, ChestWay> Records = new Dictionary<int2, ChestWay>();
            public static HashSet<int2> WalkFailed = new HashSet<int2>();
            public static int FoundCalls, PlanFoundCalls, NotFoundCalls;
            " + resultSrc + @"
        }
        public static class Facts
        {
            public static string ErrandRouteWords(World w, Entity p, int2 t, TunnelPlan plan) => $""route({plan.path.Count})"";
        }
    }

    public static class AIChestWay
    {
        public static ChestWay Of(int2 tile) => AIWayLayer.Memory.Records.TryGetValue(tile, out var w) ? w : default(ChestWay);
        public static void Found(int2 tile) { AIWayLayer.Memory.FoundCalls++; AIWayLayer.Memory.Records.Remove(tile); AIWayLayer.Memory.WalkFailed.Remove(tile); }
        public static void PlanFound(int2 tile) { AIWayLayer.Memory.PlanFoundCalls++; AIWayLayer.Memory.Records.Remove(tile); }
        public static void NotFound(int2 tile, int2? from, string why)
        {
            AIWayLayer.Memory.NotFoundCalls++;
            AIWayLayer.Memory.Records[tile] = new ChestWay(true, 1000, from.HasValue, from?.x ?? 0, from?.y ?? 0, why ?? """");
        }
        " + reachesSrc + @"
        " + checkSrc + @"
    }

    public static class AIInventory
    {
        public static int ErrandRouteCalls;
        public static List<int2> Stands;
        static List<int2> ChestStands(World w, Entity p, AIBase.ChestMem m, out bool wall) { wall = false; return Stands ?? new List<int2> { m.tile }; }
        public static bool ChestWhere(World w, Entity p, string where, AIBase.ChestMem m, ObjectID item, bool store = false, HashSet<int2> visibleTiles = null, long nowUnix = 0) => m.baseId == where;
        public static string ErrandRoute(World world, Entity player, AIBase.ChestMem memory, out int steps, out string noWayWhy, bool recordFound = true, AITunnel.MaterialPlans materialPlans = null)
        {
            ErrandRouteCalls++;
            return ErrandRouteCore(world, player, memory, out steps, out noWayWhy, recordFound, materialPlans);
        }
        " + errandSrc.Replace("internal static string ErrandRoute(", "static string ErrandRouteCore(") + @"
    }

    public static class AIChestStock
    {
        public class Snap { public List<StockChest> Chests = new List<StockChest>(); public List<AIBase.ChestMem> Mems = new List<AIBase.ChestMem>(); }
        public static Snap Current = new Snap();
        public static HashSet<int2> TestVisibleTiles = new HashSet<int2>();
        public static List<StockChest> Chests() => Current.Chests;
        public static HashSet<int2> VisibleChestTiles(World w, Entity p) => TestVisibleTiles;
        static Snap Now() => Current;
        static StockPart BuildKnow(IList<StockChest> chests, HashSet<int2> visibleTiles, bool hasLooked, int2 lookedTile)
            => AIStockScope.BuildKnow(chests, (x, y) => visibleTiles != null && visibleTiles.Contains(new int2(x, y)), (x, y) => hasLooked && x == lookedTile.x && y == lookedTile.y);
        " + takeInSrc + @"
    }

    public static class Harness
    {
        public static bool Run(out string detail)
        {
            var t1 = new int2(3, 4);
            var mem = new AIBase.ChestMem { tile = t1 };

            // 1. Reaches
            if (AIChestWay.Reaches(null) || AIChestWay.Reaches(new TunnelPlan { partial = true }) || !AIChestWay.Reaches(new TunnelPlan { partial = false }))
            { detail = ""Reaches failed""; return false; }

            // 2. ErrandRoute: in reach -> steps 0, Found called, NotFound 0; recordFound:false -> 0 Found calls
            AIWayLayer.Memory.FoundCalls = 0; AIWayLayer.Memory.PlanFoundCalls = 0; AIWayLayer.Memory.NotFoundCalls = 0; AIWayLayer.Memory.WalkFailed.Clear();
            AIChestPair.NextVisible = new VisibleChest { dist = 1.0f };
            string rReachRo = AIInventory.ErrandRoute(null, default, mem, out int sReachRo, out _, recordFound: false);
            if (sReachRo != 0 || rReachRo != ""상자가 손 닿는 곳에 있음"" || AIWayLayer.Memory.FoundCalls != 0 || AIWayLayer.Memory.PlanFoundCalls != 0 || AIWayLayer.Memory.NotFoundCalls != 0)
            { detail = $""ErrandRoute reach(ro) failed: s={sReachRo} found={AIWayLayer.Memory.FoundCalls}""; return false; }
            string rReach = AIInventory.ErrandRoute(null, default, mem, out int sReach, out string wReach);
            if (sReach != 0 || rReach != ""상자가 손 닿는 곳에 있음"" || AIWayLayer.Memory.FoundCalls != 1 || AIWayLayer.Memory.PlanFoundCalls != 0 || AIWayLayer.Memory.NotFoundCalls != 0)
            { detail = $""ErrandRoute reach failed: s={sReach} found={AIWayLayer.Memory.FoundCalls}""; return false; }

            // 3. ErrandRoute: full plan -> recordFound:false skips PlanFound; default calls PlanFound (preserving WalkFailed, never Found)
            AIChestPair.NextVisible = null;
            AIWayLayer.Memory.WalkFailed.Add(t1);
            AIApproach.NextPlan = new TunnelPlan { partial = false, path = new List<int2> { t1, t1 } };
            AIInventory.ErrandRoute(null, default, mem, out int sFullRo, out _, recordFound: false);
            if (sFullRo != 2 || AIWayLayer.Memory.FoundCalls != 1 || AIWayLayer.Memory.PlanFoundCalls != 0 || AIWayLayer.Memory.NotFoundCalls != 0)
            { detail = $""ErrandRoute full(ro) failed: s={sFullRo} found={AIWayLayer.Memory.FoundCalls} planFound={AIWayLayer.Memory.PlanFoundCalls}""; return false; }
            AIInventory.ErrandRoute(null, default, mem, out int sFull, out _);
            if (sFull != 2 || AIWayLayer.Memory.FoundCalls != 1 || AIWayLayer.Memory.PlanFoundCalls != 1 || !AIWayLayer.Memory.WalkFailed.Contains(t1) || AIWayLayer.Memory.NotFoundCalls != 0)
            { detail = $""ErrandRoute full failed: s={sFull} found={AIWayLayer.Memory.FoundCalls} planFound={AIWayLayer.Memory.PlanFoundCalls} walkFailedKept={AIWayLayer.Memory.WalkFailed.Contains(t1)}""; return false; }

            // 4. ErrandRoute: partial plan -> PlanFound NOT called
            AIApproach.NextPlan = new TunnelPlan { partial = true, path = new List<int2> { t1 } };
            AIInventory.ErrandRoute(null, default, mem, out int sPart, out _);
            if (sPart != 1 || AIWayLayer.Memory.FoundCalls != 1 || AIWayLayer.Memory.PlanFoundCalls != 1 || AIWayLayer.Memory.NotFoundCalls != 0)
            { detail = $""ErrandRoute partial failed: s={sPart} planFound={AIWayLayer.Memory.PlanFoundCalls}""; return false; }

            // 5. ErrandRoute: pocket WayPlanSays.None -> steps -1, no Found/NotFound
            AIApproach.NextPlan.ShutLeg = true;
            AIApproach.NextPlan.frontWords = ""막다른 구역"";
            string enclosed = AIWayMemory.EnclosedWords(AIApproach.NextPlan.frontWords);
            string rNone = AIInventory.ErrandRoute(null, default, mem, out int sNone, out string wNone);
            if (sNone != -1 || wNone != enclosed || rNone != $""아는 길 없음({enclosed})"" || AIWayLayer.Memory.NotFoundCalls != 0)
            { detail = $""ErrandRoute pocket failed: s={sNone} why='{wNone}' r='{rNone}'""; return false; }

            // 5b. ErrandRoute: partial noCloser -> steps -1, enclosed why, no Found/NotFound
            AIApproach.NextPlan = new TunnelPlan { partial = true, noCloser = true, frontWords = ""물 막힘"", path = new List<int2> { t1 } };
            string noCloserWhy = AIWayMemory.EnclosedWords(AIApproach.NextPlan.frontWords);
            string rNoCloser = AIInventory.ErrandRoute(null, default, mem, out int sNoCloser, out string wNoCloser);
            if (sNoCloser != -1 || wNoCloser != noCloserWhy || rNoCloser != $""아는 길 없음({noCloserWhy})"" || AIWayLayer.Memory.NotFoundCalls != 0)
            { detail = $""ErrandRoute noCloser failed: s={sNoCloser} why='{wNoCloser}' r='{rNoCloser}'""; return false; }
            AIApproach.NextPlan = new TunnelPlan { partial = true, ShutLeg = true, frontWords = ""막다른 구역"", path = new List<int2> { t1 } };

            // 6. Check: no record + ErrandRoute fails -> NotFound written with player tile and why
            AIWayLayer.Memory.Records.Clear();
            AIInventory.ErrandRouteCalls = 0;
            var cw1 = AIChestWay.Check(null, default, mem);
            if (!cw1.NoWay || cw1.FromX != 10 || cw1.FromY != 20 || cw1.Why != enclosed || AIWayLayer.Memory.NotFoundCalls != 1 || AIInventory.ErrandRouteCalls != 1)
            { detail = $""Check write failed: noway={cw1.NoWay} from=({cw1.FromX},{cw1.FromY}) calls={AIInventory.ErrandRouteCalls}""; return false; }

            // 7. Check: known.NoWay already set -> returns immediately without calling ErrandRoute
            var cw2 = AIChestWay.Check(null, default, mem);
            if (!cw2.NoWay || AIInventory.ErrandRouteCalls != 1)
            { detail = $""Check cache failed: calls={AIInventory.ErrandRouteCalls}""; return false; }

            // 8. TakeIn: null/empty builds active know (base + inView + justLooked); named where filters via ChestWhere
            var cA = new StockChest { Key = ""a"", X = 1, Y = 1, BaseId = ""base"", Opened = true, Items = { [""Wood""] = 5 } };
            var cB = new StockChest { Key = ""b"", X = 9, Y = 9, BaseId = """", Opened = true, Items = { [""Wood""] = 7 } };
            AIChestStock.Current = new AIChestStock.Snap
            {
                Chests = { cA, cB },
                Mems = { new AIBase.ChestMem { tile = new int2(1, 1), baseId = ""base:main"" }, new AIBase.ChestMem { tile = new int2(9, 9), baseId = ""outpost"" } }
            };
            AIChestStock.TestVisibleTiles.Clear();
            AIBase.HasJustLooked = false;
            var pKnowBaseOnly = AIChestStock.TakeIn(null, default, ""null"", ObjectID.Wood);
            AIChestStock.TestVisibleTiles.Add(new int2(9, 9));
            var pKnowVis = AIChestStock.TakeIn(null, default, ""null"", ObjectID.Wood);
            AIChestStock.TestVisibleTiles.Clear();
            AIBase.HasJustLooked = true; AIBase.JustLookedTile = new int2(9, 9);
            var pKnowLook = AIChestStock.TakeIn(null, default, ""null"", ObjectID.Wood);
            AIBase.HasJustLooked = false;
            var pMain = AIChestStock.TakeIn(null, default, ""base:main"", ObjectID.Wood);
            if (pKnowBaseOnly.Count(""Wood"") != 5 || pKnowVis.Count(""Wood"") != 12 || pKnowLook.Count(""Wood"") != 12 || pMain.Count(""Wood"") != 5 || pMain.Label != ""꺼낼 상자(where base:main)"")
            { detail = $""TakeIn failed: base={pKnowBaseOnly.Count(""Wood"")} vis={pKnowVis.Count(""Wood"")} look={pKnowLook.Count(""Wood"")} main={pMain.Count(""Wood"")}""; return false; }

            // 9. FirstCached(materialPlans): multi-stand shares 1 SyncBatchScope and disposes on return/exception; single-stand or materialPlans uses null.
            AIBrain.SyncBatchScope.Created = 0; AIBrain.SyncBatchScope.Disposed = 0; AIBrain.SyncBatches.Clear();
            var s3 = new List<int2> { new int2(1, 0), new int2(2, 0), new int2(3, 0) };
            AIBrain.Search = t => t.x == 3 ? new TunnelPlan { path = new List<int2> { t } } : null;
            var fp3 = AIApproach.FirstCached(null, default, s3, out int2 st3, out _, null);
            bool sameScope = fp3 != null && st3.x == 3 && AIBrain.SyncBatchScope.Created == 1 && AIBrain.SyncBatchScope.Disposed == 1
                && AIBrain.SyncBatches.Count == 3 && AIBrain.SyncBatches[0] != null
                && ReferenceEquals(AIBrain.SyncBatches[0], AIBrain.SyncBatches[1]) && ReferenceEquals(AIBrain.SyncBatches[0], AIBrain.SyncBatches[2]);
            AIBrain.SyncBatchScope.Created = 0; AIBrain.SyncBatchScope.Disposed = 0; AIBrain.SyncBatches.Clear();
            var fp1 = AIApproach.FirstCached(null, default, new List<int2> { new int2(3, 0) }, out _, out _, null);
            bool singleNoScope = fp1 != null && AIBrain.SyncBatchScope.Created == 0 && AIBrain.SyncBatchScope.Disposed == 0 && AIBrain.SyncBatches.Count == 1 && AIBrain.SyncBatches[0] == null;
            AIBrain.SyncBatchScope.Created = 0; AIBrain.SyncBatchScope.Disposed = 0; AIBrain.SyncBatches.Clear();
            using (var mp = new AITunnel.MaterialPlans())
                AIApproach.FirstCached(null, default, s3, out _, out _, mp);
            bool mpNoScope = AIBrain.SyncBatchScope.Created == 0 && AIBrain.SyncBatchScope.Disposed == 0 && AIBrain.SyncBatches.Count == 3 && AIBrain.SyncBatches[0] == null;
            AIBrain.SyncBatchScope.Created = 0; AIBrain.SyncBatchScope.Disposed = 0; AIBrain.SyncBatches.Clear();
            AIBrain.Search = t => { if (t.x == 2) throw new InvalidOperationException(""boom""); return null; };
            bool threw = false;
            try { AIApproach.FirstCached(null, default, s3, out _, out _, null); } catch (InvalidOperationException) { threw = true; }
            AIBrain.Search = null;
            bool excDisposed = threw && AIBrain.SyncBatchScope.Created == 1 && AIBrain.SyncBatchScope.Disposed == 1;
            if (!sameScope || !singleNoScope || !mpNoScope || !excDisposed)
            { detail = $""FirstCached SyncBatchScope failed: same={sameScope} single={singleNoScope} mp={mpNoScope} exc={excDisposed}""; return false; }

            detail = ""Reaches+ErrandRoute(reach/full/partial/pocket)+Check(miss/hit)+TakeIn(know/where)+FirstCached(SyncBatchScope)"";
            return true;
        }
    }
}
";
        var asm = RoslynScene.Compile("ChestWayScene", driver, MaterialRouteScene());
        var mi = asm.GetType("ChestWaySceneNS.Harness").GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
        var args = new object[] { null };
        bool ok = (bool)mi.Invoke(null, args);
        Program.Check(ok, $"STK-way scene AIChestWay.Check/Reaches · ErrandRoute · TakeIn ({args[0]})");
        var material = asm.GetType("ChestWaySceneNS.MaterialHarness").GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
        var run = (Action<Action<bool, string>>)material.CreateDelegate(typeof(Action<Action<bool, string>>));
        run((ok, name) => Program.Check(ok, "STK-way material: " + name));
    }

    static string MaterialRouteScene()
    {
        var world = RoslynRules.FindMethod(RoslynScene.Parse("AIPlanner.Materials.cs"), "PlanWorldNow", "AIPlanner", 4);
        string chests = string.Concat(world.Body.Statements.Where(s =>
            s is LocalDeclarationStatementSyntax local && local.Declaration.Variables.Any(v =>
                v.Identifier.ValueText == "visibleTiles" || v.Identifier.ValueText == "nowUnix"
                || v.Identifier.ValueText == "hasLooked" || v.Identifier.ValueText == "baseKeys")
            || s is ForEachStatementSyntax loop && RoslynRules.HasCall(loop.Expression, "AIChestStock.Chests")
            || s is ExpressionStatementSyntax && RoslynRules.HasCall(s, "ShareWorld")).Select(s => s.ToFullString()));
        string share = RoslynScene.Method("AIPlanner.Share.cs", "AIPlanner", "ShareWorld", 6);
        return @"
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;

namespace ChestWaySceneNS
{
    public static class Time { public static int frameCount; }
    public static class AITravel { public static int MapRev; }
    public static class AIBaseArea { public static object ShareNow = new object(); }
    public static class AIShare
    {
        public static object Bases = new object();
        public static object SharedBases() => Bases;
        public static ShareBudget Budget(HashSet<string> names, string source) => null;
        public static bool HeldByOthers(string item) => false;
        public static int OwedCount(string item) => 0;
        public static int NearShared(string item, int x, int y, int n) => n;
    }
    public static class AIPlayerSpikeMod
    {
        public static int Errors;
        public static void LogError(string message, Exception e) { Errors++; }
    }

    public static class MaterialHarness
    {
        static class S { public static AIPlanQueue Plan = new AIPlanQueue(); }
        static bool SharedPlace(string place) => true;
        " + share + @"
        static PlanWorld WorldFor(AITunnel.MaterialPlans materialPlans, params StockChest[] stock)
        {
            Reset();
            World server = null;
            Entity player = default;
            var w = new PlanWorld();
            var items = new HashSet<string> { ""Wood"" };
            AIChestStock.Current = new AIChestStock.Snap();
            foreach (var chest in stock)
            {
                AIChestStock.Current.Chests.Add(chest);
                AIChestStock.Current.Mems.Add(new AIBase.ChestMem { tile = new int2(chest.X, chest.Y) });
            }
            " + chests + @"
            return w;
        }
        static StockChest Chest(int x, string area = ""base"", int wood = 2, bool opened = true) =>
            new StockChest { X = x, Y = 1, BaseId = area, Opened = opened, Fresh = true, FromTable = true, Items = { [""Wood""] = wood } };
        static void Reset()
        {
            AIInventory.Stands = null;
            AIInventory.ErrandRouteCalls = AIWayLayer.Memory.FoundCalls = AIWayLayer.Memory.PlanFoundCalls = AIWayLayer.Memory.NotFoundCalls = AIPlayerSpikeMod.Errors = 0;
            AIBrain.Calls.Clear();
            AIPlaceGoal.Results.Clear();
            AIWayLayer.Memory.Records.Clear();
            AIBrain.Search = tile => new TunnelPlan { path = { tile } };
        }
        static string Order => string.Join("","", AIBrain.Calls.Select(c => c.x));
        static bool ReachWrites(int found, int failed) => AIWayLayer.Memory.FoundCalls == found && AIWayLayer.Memory.PlanFoundCalls == 0 && AIWayLayer.Memory.NotFoundCalls == failed;
        static bool Writes(int planFound, int failed) => AIWayLayer.Memory.FoundCalls == 0 && AIWayLayer.Memory.PlanFoundCalls == planFound && AIWayLayer.Memory.NotFoundCalls == failed;
        static bool Owners(params AITunnel.MaterialPlans[] expected) => AIBrain.Calls.Select(c => c.owner).SequenceEqual(expected);

        public static void Run(Action<bool, string> check)
        {
            Reset();
            var owner = new AITunnel.MaterialPlans();
            var mem = new AIBase.ChestMem { tile = new int2(60, 1) };
            ChestWay Ask() => AIChestWay.Check(null, default, mem, owner);
            AIChestPair.NextVisible = new VisibleChest { dist = 1 };
            check(!Ask().NoWay && ReachWrites(1, 0) && Order == """" && AIPlaceGoal.Results.Count == 0, ""in reach skips all stands"");
            AIChestPair.NextVisible = null;
            AIInventory.Stands = new List<int2>();
            var empty = Ask();
            check(empty.NoWay && empty.Why == ""설 수 있는 아는 칸이 없음"" && Ask().NoWay && AIInventory.ErrandRouteCalls == 2
                && Order == """" && ReachWrites(1, 1) && AIPlaceGoal.Results.SequenceEqual(new[] { ""none"" }),
                ""zero stands writes once, then failure memory skips the errand"");

            Reset();
            var stands = new List<int2> { new int2(61, 1), new int2(62, 1), new int2(63, 1), new int2(64, 1) };
            AIInventory.Stands = stands;
            AIBrain.Search = t => t.x == 61 ? null : new TunnelPlan { path = { t } };
            check(!Ask().NoWay && Order == ""61,62"" && Owners(owner, owner) && Writes(1, 0)
                && AIPlaceGoal.Results.SequenceEqual(new[] { ""found"" }), ""first successful stand stops the search"");
            Reset();
            AIInventory.Stands = stands;
            AIBrain.Search = t => t.x == 64 ? new TunnelPlan() : null;
            var failed = Ask();
            check(failed.NoWay && failed.Why == ""stand 63"" && Order == ""61,62,63"" && Owners(owner, owner, owner)
                && Writes(0, 1) && AIPlaceGoal.Results.Count == 1, ""three failures keep the last reason and never query the fourth stand"");

            foreach (bool edge in new[] { false, true })
            {
                Reset();
                AIInventory.Stands = stands;
                AIBrain.Search = t => new TunnelPlan { partial = true, ShutLeg = true, frontWords = ""벽"", edgeLeg = edge ? new TunnelPlan() : null, path = { t } };
                var result = Ask();
                check(result.NoWay == !edge && (edge || result.Why == AIWayMemory.EnclosedWords(""벽""))
                    && Order == ""61"" && Owners(owner) && Writes(0, edge ? 0 : 1)
                    && AIPlaceGoal.Results.SequenceEqual(new[] { edge ? ""leg"" : ""none1"" }),
                    $""a shut first leg stops stand selection before the verdict (edge={edge})"");
            }
            owner.Dispose();
            WorldChecks(check);
        }

        static void WorldChecks(Action<bool, string> check)
        {
            var a = Chest(60);
            var b = Chest(70, ""outpost"");
            var outside = Chest(80, """");
            var owner = new AITunnel.MaterialPlans();
            var w = WorldFor(owner, a, a, outside, Chest(90, wood: 0), Chest(100, opened: false));
            check(w.Chests.Count == 3 && w.ChestRoute(w.Chests[0]) && w.ChestRoute(w.Chests[1]) && w.ChestRoute(w.Chests[2])
                && Order == ""60,80"" && Owners(null, null) && Writes(2, 0),
                ""duplicate, outside, empty and unopened chests cannot enable sharing"");
            owner.Dispose();

            owner = new AITunnel.MaterialPlans();
            w = WorldFor(owner, a, b);
            var walk = AIPlanMaterials.Walk(new[] { new PlanStep(""take"", ""Wood"", 2) }, w);
            check(!walk.Short && walk.ShareWalk.StepTake(0, ""Wood"") == 2 && Order == ""60"" && Owners(owner) && Writes(1, 0),
                ""Walk stops when the first chest supplies enough"");
            owner.Dispose();
            check(w.ChestRoute(w.Chests[0]) && w.ChestRoute(w.Chests[1]) && Order == ""60,70"" && Owners(owner, null) && Writes(2, 0),
                ""a later walk retains the verdict and uses no disposed owner for a new key"");

            owner = new AITunnel.MaterialPlans();
            AIChestStock.TestVisibleTiles.Add(new int2(80, 1));
            w = WorldFor(owner, a, outside, b);
            AIChestStock.TestVisibleTiles.Clear();
            w.Smelt = (item, where) => item == ""CopperBar"" ? new PlanSmeltCost { Input = ""CopperOre"", Station = ""station:Furnace@0,0"" } : null;
            w.StationShare[""station:Furnace@0,0|CopperBar""] = 1;
            var fill = AIPlanMaterials.Fill(new[] { new PlanStep(""give"", ""CopperBar"", 1, ""host"") }, w);
            check(fill.Inserted && !fill.After.Short && fill.Inserts[0].steps.Count == 1 && fill.Inserts[0].steps[0].Do == ""smelt""
                && Order == """" && Writes(0, 0) && AIPlayerSpikeMod.Errors == 0,
                ""Fill skips ChestRoute checks when station stock already reduces need to zero"");
            owner.Dispose();

            owner = new AITunnel.MaterialPlans();
            AIChestStock.TestVisibleTiles.Add(new int2(80, 1));
            w = WorldFor(owner, a, outside, b);
            AIChestStock.TestVisibleTiles.Clear();
            var fillAll = AIPlanMaterials.Fill(new[] { new PlanStep(""give"", ""Wood"", 6, ""host"") }, w);
            check(fillAll.Inserted && !fillAll.After.Short
                && Order == ""60,80,70"" && Owners(owner, null, owner) && Writes(3, 0) && AIPlayerSpikeMod.Errors == 0,
                ""Fill checks every active candidate chest holding the needed item in order with shared MaterialPlans"");
            owner.Dispose();

            owner = new AITunnel.MaterialPlans();
            w = WorldFor(owner, Chest(85, """", wood: 5));
            var fillInactive = AIPlanMaterials.Fill(new[] { new PlanStep(""give"", ""Wood"", 3, ""host"") }, w);
            check(!fillInactive.Inserted && Order == """" && Writes(0, 0),
                ""Fill skips inactive outside chest without routing or inserting take"");
            owner.Dispose();

            foreach (var change in new[] { ""member"", ""frame"", ""map"", ""area"", ""bases"" })
            {
                owner = new AITunnel.MaterialPlans();
                w = WorldFor(owner, a, b);
                bool first = w.ChestRoute(w.Chests[0]);
                if (change == ""member"") AIAgent.InScope = new AIAgent();
                if (change == ""frame"") Time.frameCount++;
                if (change == ""map"") AITravel.MapRev++;
                if (change == ""area"") AIBaseArea.ShareNow = new object();
                if (change == ""bases"") AIShare.Bases = new object();
                check(first && w.ChestRoute(w.Chests[1]) && owner.Closed && Order == ""60,70"" && Owners(owner, null) && Writes(2, 0),
                    change + "" change closes the owner before the next search"");
            }
            AIAgent.InScope = null;
            owner = new AITunnel.MaterialPlans();
            w = WorldFor(owner, a, b);
            check(w.ChestRoute(w.Chests[0]) && owner.Closed && Owners((AITunnel.MaterialPlans)null), ""no member disables sharing"");
            AIAgent.InScope = new AIAgent();

            owner = new AITunnel.MaterialPlans();
            w = WorldFor(owner, a, b, Chest(90));
            AIBrain.Search = t => t.x == 70 ? throw new InvalidOperationException(""fixture"") : new TunnelPlan { path = { t } };
            check(w.ChestRoute(w.Chests[0]) && w.ChestRoute(w.Chests[1]) && owner.Closed && w.ChestRoute(w.Chests[1])
                && w.ChestRoute(w.Chests[2]) && Order == ""60,70,90"" && Owners(owner, owner, null) && AIPlayerSpikeMod.Errors == 1
                && Writes(2, 0) && AIPlaceGoal.Results.Count == 2,
                ""a thrown search closes sharing, keeps the first result and caches the exception without a failure record"");
        }
    }
}
";
    }
}
