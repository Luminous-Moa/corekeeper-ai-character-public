// BaseUnifyTests — 기지범위-판정-통일 (2026-11-26, 사용자 결정 "기지설계쪽에서 만든 클로드가 인식하는 기지범위로 봐야 해", "곳곳에 흩어져
// 있으면 한 곳으로 모으기까지"): every 'inside the base' test goes through the one shared judgement AIShareBases.InBase (hook Area =
// the game's AIBaseArea.ShareArea), and that judgement reads the base design's range — AIBaseAreaRules.Covers: inside, edge and the
// moat, a range with the 넓음 warning too; no range: the radius 20; an outpost: its radius. The four places that judged on their own
// before (the base walls' radius, the idle work's shape / 15 tiles, the places' '기지 안' on the base point only, the base design's
// InMain with StandingBase + Covers) now call it; the test-only radius overloads (AIShareBoard.BaseRows, AIShareClaims.DepositChest)
// are gone. The game side read from the sources.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

public static class BaseUnifyTests
{
    static string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }

    // a range at the main base (0,0): a hall x -30..30 · y -3..3 inside, its edge ring; a moat row at y 6..7 (x -10..10) past the wall
    static AreaRange Hall()
    {
        var r = new AreaRange();
        for (int x = -30; x <= 30; x++) for (int y = -3; y <= 3; y++) r.Inside.Add((x, y));
        for (int x = -31; x <= 31; x++) { r.Edge.Add((x, -4)); r.Edge.Add((x, 4)); }
        for (int y = -3; y <= 3; y++) { r.Edge.Add((-31, y)); r.Edge.Add((31, y)); }
        return r;
    }
    static AreaMoat Moat() { var m = new AreaMoat(); for (int x = -10; x <= 10; x++) { m.Tiles.Add((x, 6)); m.Tiles.Add((x, 7)); } return m; }
    static readonly AreaRange H = Hall();
    static readonly AreaMoat M = Moat();
    // the game's ShareArea in Core terms (AIBaseArea.ShareArea: the snapshot's point, Covers(range, moat, the tile rounded))
    static bool? Area(ShareBase b, float x, float y) => b.X == 0 && b.Y == 0 ? AIBaseAreaRules.Covers(H, M, (int)Math.Round(x), (int)Math.Round(y)) : (bool?)null;

    public static void Run()
    {
        try { Judgement(); MainAt(); Walls(); Game(); }
        finally { AIShareBases.Area = null; }
    }

    // the shared judgement with the base design's range: the moat in, beyond the radius in, inside the radius but out of the range out;
    // no range (no hook / null answer): the radius 20; an outpost: its radius
    static void Judgement()
    {
        var main = new ShareBase(AIWorldBaseSet.MainId, true, 0, 0);
        var outp = new ShareBase("tile:60,0", false, 60, 0);
        AIShareBases.Area = Area;
        bool moatIn = AIShareBases.InBase(main, 0, 6) && AIShareBases.InBase(main, 10, 7) && AIShareBases.InBaseAt(0, 0, 3, 7, 20f);
        bool moatEnd = !AIShareBases.InBase(main, 11, 7) && !AIShareBases.InBase(main, 0, 8);   // past the moat: out
        bool far = AIShareBases.InBase(main, 28, 0), nearOut = !AIShareBases.InBase(main, 0, 12);
        bool outR = AIShareBases.InBase(outp, 75, 0) && !AIShareBases.InBase(outp, 81, 0);
        AIShareBases.Area = null;
        bool noRange = AIShareBases.InBase(main, 20, 0) && !AIShareBases.InBase(main, 20.5f, 0) && AIShareBases.InBase(main, 0, 12) && !AIShareBases.InBase(main, 28, 0);
        AIShareBases.Area = (b, x, y) => null;   // the hook set, no range known (the snapshot null): the radius
        bool nullAnswer = AIShareBases.InBase(main, 20, 0) && !AIShareBases.InBase(main, 20.5f, 0);
        Program.Check(moatIn && moatEnd && far && nearOut && outR && noRange && nullAnswer,
            $"BUNI-judge. the shared judgement reads the base design's range (Covers): the moat tiles in {moatIn} (past them out {moatEnd}), in the hall beyond 20 {far}, inside 20 out of it out {nearOut}; an outpost its radius {outR}; no hook {noRange} / a null answer {nullAnswer}: the radius 20");
    }

    // AIShareBases.MainAt — the base design's InMain (AIBasePlanPlace.InMain), the places' '기지 안', BagPlaceable
    static void MainAt()
    {
        Program.Check(MainAtOk(out string why), "BUNI-mainat. " + why);
    }
    /// <summary>MainAt's rule (also read by BASEPLANSLOTS · BASEPLANV3 · FIRSTREPAIR, which tested the old AIBasePlanSlots.InMainBase).</summary>
    internal static bool MainAtOk(out string why)
    {
        var keep = AIShareBases.Area;
        try
        {
            var bases = new List<ShareBase> { new ShareBase(AIWorldBaseSet.MainId, true, 0, 0), new ShareBase("tile:25,0", false, 25, 0), new ShareBase("tile:0,30", false, 0, 30) };
            AIShareBases.Area = null;
            bool r20 = AIShareBases.MainAt(bases, 0, -20) && !AIShareBases.MainAt(bases, 0, -20.5f) && AIShareBases.MainAt(bases, -20, 0);
            bool nearerOut = !AIShareBases.MainAt(bases, 15, 0) && AIShareBases.MainAt(bases, 12, 0);   // no range: the outpost at 25 nearer (10 vs 15) takes it; on a 12/13 split the main
            bool none = !AIShareBases.MainAt(bases, -40, 0) && !AIShareBases.MainAt(null, 0, 0) && !AIShareBases.MainAt(new List<ShareBase>(), 0, 0);
            AIShareBases.Area = Area;
            bool range = AIShareBases.MainAt(bases, 28, 0) && AIShareBases.MainAt(bases, 15, 0);        // in the hall: the main, the outpost at 25 nearer or not (L7)
            bool moat = AIShareBases.MainAt(bases, 0, 7) && AIShareBases.MainAt(bases, -10, 6);          // the moat: the main's
            bool outRange = !AIShareBases.MainAt(bases, 0, 12) && !AIShareBases.MainAt(bases, 0, 22) && !AIShareBases.MainAt(bases, 32, 0);   // inside 20 out of the range: not the main (0,22: the outpost at 30)
            why = $"MainAt (the base design's InMain): no range — within 20 {r20}, an outpost nearer takes it {nearerOut}, none {none}; with the range — in the hall the main (beyond 20, outpost nearer) {range}, the moat the main's {moat}, inside 20 out of it not {outRange}";
            return r20 && nearerOut && none && range && moat && outRange;
        }
        finally { AIShareBases.Area = keep; }
    }

    // R1: the base walls count a wall inside the base by the shared judgement — the range (and moat) beyond 20 counted, inside 20 out of it
    // not; an outpost its radius; no hook: the radius as before
    static void Walls()
    {
        var bases = new List<(int, int)> { (0, 0), (60, 0) };
        var walls = new[] { (28, 0), (0, 12), (0, 7), (75, 0), (90, 0) };
        AIShareBases.Area = Area;
        var on = AIBaseWalls.Count(walls, w => w, w => true, bases, AIShareRules.BaseChestRadius);
        bool onIn = AIBaseWalls.InAny(28, 0, bases, AIShareRules.BaseChestRadius) && AIBaseWalls.InAny(0, 7, bases, AIShareRules.BaseChestRadius) && !AIBaseWalls.InAny(0, 12, bases, AIShareRules.BaseChestRadius);
        AIShareBases.Area = null;
        var off = AIBaseWalls.Count(walls, w => w, w => true, bases, AIShareRules.BaseChestRadius);
        Program.Check(on.Any == 3 && on.Made == 3 && onIn && off.Any == 3 && off.Made == 3 && !AIBaseWalls.InAny(28, 0, bases, AIShareRules.BaseChestRadius),
            $"BUNI-walls. the base walls by the shared judgement: with the range (28,0) and the moat (0,7) counted, (0,12) inside 20 out of it not, the outpost's (75,0) by its radius — any {on.Any} made {on.Made} {onIn}; no hook: the radius as before (0,12) · (0,7) · (75,0), not (28,0) — any {off.Any}");
    }

    static void Game()
    {
        string area = Src("AIBaseArea.cs"), rules = Src("Core/AIShareRules.cs"), walls = Src("Core/AIBaseWalls.cs"), place = Src("AIBasePlanPlace.cs"), places = Src("AIPlaces.cs"),
               cs = Src("AIBrain.CraftScript.cs"), slots = Src("Core/AIBasePlanSlots.cs"), board = Src("Core/AIShareBoard.cs"), claims = Src("Core/AIShareClaims.cs"),
               world = Src("Core/AIWorldBases.cs"), stock = Src("Core/AIBaseStock.cs"), arules = Src("Core/AIBaseAreaRules.cs");
        // the shared side's range = the base design's: Covers with the moat, no ShareUses gate, ShareCovers gone
        bool share = area.Contains("return AIBaseAreaRules.Covers(s.R, s.Moat, (int)math.round(x), (int)math.round(y));") && area.Contains("var moat = _shareRead ? null : MoatOf(rec, r);")
                     && !area.Contains("AIBaseAreaRules.ShareUses(") && !arules.Contains("ShareCovers") && area.Contains("public static bool? Covers(string baseId, int x, int y) { var r = Range(baseId); return r == null ? (bool?)null : AIBaseAreaRules.Covers(r, MoatOf(Live(baseId), r), x, y); }");
        // R1 · R3 · R6 · R7 call it
        bool r1 = walls.Contains("if (AIShareBases.InBaseAt(bases[i].x, bases[i].y, x, y, r)) return true;") && !walls.Contains("float r2 = r * r;");
        bool r3 = place.Contains("internal static bool InMain(int2 p) => AIShareBases.MainAt(AIShare.SharedBases(), p.x, p.y);") && !slots.Contains("public static bool InMainBase(")
                  && places.Contains("inBase = AIBasePlanPlace.InMain(AIBody.TileOf(AIBody.Pos(server, player)));") && !places.Contains("AIBasePlanSlots.InMainBase(");
        bool r6 = Regex.Matches(cs, @"f\.InBase = AIShare\.InMainBase\(o\.pos\.x, o\.pos\.z\);").Count == 1 && !cs.Contains("f.BaseShaped")
                  && Src("AIPlanner.StoreRoute.cs").Contains("if (!AtMainBaseForTidy(server, player))")
                  && Src("AIPlanner.Share.cs").Contains("return AIShare.InMainBase(p.x, p.z);");
        string worldFacts = Src("AIReportWorld.Facts.cs");
        bool r7 = worldFacts.Contains("bool AtBase(int2 t) => AIBasePlanPlace.InMain(t);") && !places.Contains("math.all(t == AIBase.BaseTile)") && !worldFacts.Contains("math.all(t == AIBase.BaseTile)");
        // the copies of IndexAt gone; the test-only radius overloads gone
        bool one = world.Contains("var b = l[Math.Max(0, AIShareBases.IndexAt(l, px, py, r))];") && !world.Contains("bool inMain = AIShareBases.InBase(mainB, px, py, r);")
                   && stock.Contains("int i = area == null ? AIShareBases.IndexAt(bases, x, y, r)") && !stock.Contains("bool inside = a ??");
        bool gone = !board.Contains("float bx, float by, float r, Func<long, string> ago") && !claims.Contains("float baseX, float baseY, float radius");
        // 2차 (관리 요청 11-26): the base tidy's nearest member and put-down tiles, the crossfill's base test call it too; ShareUses · WideIds ·
        // CoverTest · CoversAny · Known gone; the one AIBasePlan.Covers left is the widen's breach (the range's own shape, no radius when none)
        string tidy = Src("AIBaseTidyRun.cs"), fill = Src("AIFillCrossGame.cs"), widen = Src("AIBaseWidenRun.cs");
        bool second = tidy.Contains("if (!AIBasePlanPlace.InMain(AIBody.TileOf(me))) return false;") && tidy.Split(new[] { "AIBaseTidyRun.StandOk(server, tr, x, y) && AIBasePlanPlace.InMain(new int2(x, y))" }, StringSplitOptions.None).Length == 3
                      && !tidy.Contains("AIBasePlan.Covers(") && fill.Contains("return (x, y) => AIShareBases.IndexAt(bases, x, y, AIShareRules.TidyRadius) >= 0;") && !fill.Contains("AIBaseArea.CoverTest()")
                      && !arules.Contains("public static bool ShareUses(") && !arules.Contains("WideIds(AreaRecord") && !area.Contains("public static bool CoversAny(") && !area.Contains("CoverTest()") && widen.Contains("AIBasePlan.Covers(n.Item1, n.Item2) == true");
        // no Assets file keeps a judgement of its own (AIBasePlanSlots.InMainBase, a radius copy of the main base's StandingBase + Covers)
        var left = new List<string>();
        foreach (var f in Directory.GetFiles(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", SearchOption.AllDirectories))
        {
            string t = File.ReadAllText(f);
            if (t.Contains("AIBasePlanSlots.InMainBase(") || t.Contains("ShareCovers(")) left.Add(Path.GetFileName(f));
        }
        Program.Check(share && r1 && r3 && r6 && r7 && one && gone && second && left.Count == 0,
            $"BUNI-game. the shared range is the base design's (Covers + moat, no 넓음 gate, ShareCovers gone) {share}; the base walls {r1}, the base design's InMain and BagPlaceable {r3}, the idle work {r6}, the places' '기지 안' {r7} call it; StandingBase · BaseOf are IndexAt {one}; the test-only radius overloads gone {gone}; the base tidy · the crossfill call it, ShareUses · CoverTest · CoversAny gone {second}; no file judges on its own ({string.Join(", ", left)})");
    }
}
