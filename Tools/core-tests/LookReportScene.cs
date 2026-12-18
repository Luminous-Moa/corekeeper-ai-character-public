// look → the report's chest lines, on the product's own code (srccut/SrcCut.cs → obj/srccut.g.cs, namespace LookReportScene):
// AIBase.NoteLooked / JustLooked, the chest rows · outside lines · area lines of AIBase.StockFactsGather and the whole AIChestAreas as
// they are; Core's AIReportStock.ChestLines renders what they make. The stand-ins here are what the cut reads: the member's state, a
// remembered chest, the report facts.
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;

namespace LookReportScene
{
    public enum ObjectID { None = 0, Chest = 1, CopperOre = 2, Wood = 3 }
    public sealed class ChestMem
    {
        public ObjectID id = ObjectID.Chest; public int2 tile; public long seenUnix, openedUnix; public bool reread, tableLive, tableStale;
        public Dictionary<ObjectID, int> items = new Dictionary<ObjectID, int>();
    }
    public sealed class Facts { public long Unix; public ICollection<string> TeamShown; public ICollection<string> ChestFoodItems; public List<ChestPeerSealFact> ChestPeerSeals; public int MyPlannedDamage = -1; }
    public static partial class AIBase
    {
        sealed class State { public int2 lookedTile; public long lookedUnix; }
        static State S = new State();
        internal static void Reset() => S = new State();
    }

    internal static class Tests
    {
        const long T0 = 100000;
        const string LookedKey = "chest:Chest@118,-42";
        static void Check(bool ok, string what) => Program.Check(ok, "LOOKREPORT " + what);
        static string Esc(string s) => AIReportStock.Esc(s);
        static string Head => AIChestPointRules.JustLookedHead;

        // n remembered chests nearest first, as the snapshot hands them over: one at (118,-42) opened at T0 with its contents, the
        // others in a row (3,0), (6,0), … never opened. All are marked InView unless inactiveOutside is true.
        static List<(StockChest sc, ChestMem mem, float dist)> Known(int n, float3 pos, long unix, bool baseAll = false, bool inViewAll = true)
        {
            bool hasLooked = AIBase.JustLooked(unix, out int2 lookedTile);
            var l = new List<(StockChest sc, ChestMem mem, float dist)>();
            for (int i = 0; i < n; i++)
            {
                int x = i == 0 ? 118 : i * 3, y = i == 0 ? -42 : 0;
                var mem = new ChestMem { tile = new int2(x, y), seenUnix = 10 };
                var sc = new StockChest
                {
                    Key = $"chest:Chest@{x},{y}", X = x, Y = y,
                    BaseId = baseAll ? "base" : "",
                    InView = inViewAll,
                    JustLooked = hasLooked && x == lookedTile.x && y == lookedTile.y,
                };
                if (i == 0) { mem.openedUnix = T0; mem.items[ObjectID.CopperOre] = 12; mem.items[ObjectID.Wood] = 30; sc.Opened = true; sc.Free = 20; sc.Slots = 36; }
                l.Add((sc, mem, math.distance(pos.xz, new float2(x, y))));
            }
            l.Sort((a, b) => a.dist.CompareTo(b.dist));
            return l;
        }
        static ReportStockFacts Stock(int chests, long unix, params string[] teamShown)
        {
            var pos = new float3(0, 0, 0);
            var list = Known(chests, pos, unix);
            if (teamShown.Length > 0)
            {
                var shownSet = new HashSet<string>(teamShown);
                foreach (var p in list) if (shownSet.Contains(p.sc.Key)) p.sc.BaseId = "base";
            }
            return AIBase.ChestRows(new Facts { Unix = unix, TeamShown = teamShown.Length > 0 ? new HashSet<string>(teamShown) : null }, list, pos);
        }
        static StockChestRow LookedRow(ReportStockFacts s) => s.Chests.Find(r => r.JustLooked);
        static bool AreaLine(string l) => l.StartsWith("\"상자 묶음 area:", StringComparison.Ordinal);

        internal static void Run()
        {
            string lookedAfter(string ago) => "\"" + Head + $"Chest (118,-42) 125칸: {ago}에 열었을 때 빈 칸 20/36, 든 것 CopperOre 12, Wood 30\"";

            // LR1. no look yet: 41 chests are area lines only (over AIChestAreas.SplitAbove), no row is marked
            AIBase.Reset();
            var none41 = Stock(41, T0 + 60);
            var noneLines = AIReportStock.ChestLines(none41, Esc);
            Check(AIChestAreas.SplitAbove == 40 && none41.Chests.Count == 41 && none41.ChestAreaLines != null && none41.ChestAreaLines.Count > 0 && LookedRow(none41) == null
                && noneLines.Count == none41.ChestAreaLines.Count && noneLines.All(AreaLine),
                $"LR1. 41 known chests, no look yet: the chests are {noneLines.Count} area lines, no chest row is marked, no '방금 열어 본 상자' line");

            // LR2. the look goal's success notes its chest (AIBase.NoteLooked): the report's facts mark that one row, and the area lines
            //      are followed by its line — the chest's place and what was read in it
            AIBase.NoteLooked(new int2(118, -42), T0);
            var s41 = Stock(41, T0 + 60);
            var l41 = AIReportStock.ChestLines(s41, Esc);
            var row = LookedRow(s41);
            Check(s41.Chests.Count(r => r.JustLooked) == 1 && row != null && row.X == 118 && row.Y == -42 && row.Key == LookedKey && s41.ChestAreaLines != null
                && l41.Count == noneLines.Count + 1 && l41.Take(noneLines.Count).SequenceEqual(noneLines) && l41[l41.Count - 1] == lookedAfter("1분 전"),
                $"LR2. after the look: the one row at (118,-42) is marked and the area lines are followed by its line: {l41[l41.Count - 1]}");

            // LR3. 40 chests are chest lines: the looked chest's own line is among them — no second line
            var s40 = Stock(40, T0 + 60);
            var l40 = AIReportStock.ChestLines(s40, Esc);
            Check(s40.ChestAreaLines == null && LookedRow(s40) != null && l40.Count == 40 && !l40.Exists(l => l.Contains(Head))
                && l40.Exists(l => l.StartsWith("\"Chest (118,-42) 125칸: 1분 전에 열었을 때 빈 칸 20/36", StringComparison.Ordinal)),
                "LR3. 40 known chests: chest lines, the looked chest's own line among them and no '방금 열어 본 상자' line beside it");

            // LR4. the team table shows the looked chest (ShownInTeam): its own chest line is left out, so its line comes as the
            //      just-looked line — in chest lines (40, and 41 of which 40 are left to list) and after the area lines (42)
            var shown40 = Stock(40, T0 + 60, LookedKey); var ls40 = AIReportStock.ChestLines(shown40, Esc);
            var shown41 = Stock(41, T0 + 60, LookedKey); var ls41 = AIReportStock.ChestLines(shown41, Esc);
            var shown42 = Stock(42, T0 + 60, LookedKey); var ls42 = AIReportStock.ChestLines(shown42, Esc);
            Check(LookedRow(shown40) != null && LookedRow(shown40).ShownInTeam && ls40.Count == 40 && ls40[39] == lookedAfter("1분 전") && ls40.Count(l => l.Contains("(118,-42)")) == 1
                && shown41.ChestAreaLines == null && shown41.ChestAreaLinesAll != null && ls41.Count == 41 && ls41[40] == lookedAfter("1분 전")
                && shown42.ChestAreaLines != null && ls42.Count == shown42.ChestAreaLines.Count + 1 && ls42.Take(ls42.Count - 1).All(AreaLine) && ls42[ls42.Count - 1] == lookedAfter("1분 전"),
                "LR4. a looked chest the team table shows: its chest line is hidden and it is said once as '방금 열어 본 상자' — after the chest lines (40 / 41 known) and after the area lines (42 known)");

            // LR5. ten minutes: the line is still there at 600 s and gone at 601 s (the chest row is no longer marked)
            var at600 = Stock(41, T0 + 600); var at601 = Stock(41, T0 + 601);
            var l600 = AIReportStock.ChestLines(at600, Esc); var l601 = AIReportStock.ChestLines(at601, Esc);
            Check(AIChestPointRules.JustLookedSeconds == 600 && LookedRow(at600) != null && l600[l600.Count - 1] == lookedAfter("10분 전")
                && LookedRow(at601) == null && l601.Count == l600.Count - 1 && l601.All(AreaLine),
                "LR5. the just-looked line stays ten minutes: at 600 s it is said ('10분 전에 열었을 때'), at 601 s the row is unmarked and only the area lines are left");

            // LR6. one at a time: the next look's chest replaces it
            AIBase.NoteLooked(new int2(3, 0), T0 + 100);
            var next = Stock(41, T0 + 160); var lNext = AIReportStock.ChestLines(next, Esc);
            Check(next.Chests.Count(r => r.JustLooked) == 1 && LookedRow(next).X == 3 && LookedRow(next).Y == 0 && lNext[lNext.Count - 1] == "\"" + Head + "Chest (3,0) 3칸: 안을 아직 못 봄\""
                && lNext.Count(l => l.Contains(Head)) == 1,
                $"LR6. the next look's chest takes the mark: one '방금 열어 본 상자' line, now of (3,0): {lNext[lNext.Count - 1]}");

            // LR7. 50 ShownInTeam base chests + 3 inactive outside chests: filtered before 40-chest area split so chests/outside_lines stay empty
            AIBase.Reset();
            var mixPos = new float3(0, 0, 0);
            var mixList = Known(50, mixPos, T0 + 60, baseAll: true, inViewAll: false);
            var allBaseShown = new HashSet<string>(mixList.Select(p => p.sc.Key));
            for (int i = 0; i < 3; i++)
            {
                int ox = 200 + i * 5;
                var om = new ChestMem { tile = new int2(ox, 0), seenUnix = 10, openedUnix = T0 };
                var osc = new StockChest { Key = $"chest:Chest@{ox},0", X = ox, Y = 0, BaseId = "", Opened = true, InView = false };
                mixList.Add((osc, om, ox));
            }
            var mixStock = AIBase.ChestRows(new Facts { Unix = T0 + 60, TeamShown = allBaseShown }, mixList, mixPos);
            var mixLines = AIReportStock.ChestLines(mixStock, Esc, includeTeamShown: false);
            var mixFailLines = AIReportStock.ChestLines(mixStock, Esc, includeTeamShown: true);
            Check(mixStock.ChestAreaLines == null && mixLines.Count == 0 && mixStock.OutsideLines.Count == 0
                && mixStock.ChestAreaLinesAll != null && mixFailLines.All(AreaLine),
                "LR7. 50 ShownInTeam base chests + 3 inactive outside chests produce 0 chest lines (no area split) while team-render failure recovers base area only");
            AIBase.Reset();
        }
    }
}
