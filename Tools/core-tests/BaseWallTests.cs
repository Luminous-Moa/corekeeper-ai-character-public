// BWL: 기지 반경 안 놓인 벽 수 (basewall-20261114; Core/AIBaseWalls.cs, AIBrain.BaseWalls.cs). K3 실기 결함 k3n-noore t=1165:
// 원정 (-102,35)(비용 45, 걸음 28·벽 17)이 기지 (-80,33) 둘레 시험방 고리 벽을 뚫고 나감. 사실 칸과 기록 — 기지벽손(2026-11-15)부터
// 손 규칙 Q1 줄 bw가 BaseWalls > 0인 대상을 뺍니다(core-tests BWH). -1 · 0 · 자연 벽만은 예전 답 그대로.
//   count   어느 월드 기지든 StandRadius 안의 벽만, 놓인 벽 판별은 그 안의 벽에만 부름, 반경 경계, 전초기지·코어
//   way     RememberedWayJob이 고른(가장 싼) 길의 값을 GatherWayFact.BaseWalls에 싣고, 캐시 복사본에도 남음
//   record  SCRIPT-HAND q=Q1 facts의 bwall / bwallAny; -1 · 0 · 자연 벽만은 같은 답·같은 줄, 놓인 벽 2 → 아니오 줄 bw
//   wiring  K3 읽기(StepRememberedWay)와 손 규칙 배선(GatherHandFill 안)에서만 채움; 읽는 결정은 K3 거름과 손 규칙 줄 bw뿐
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class BaseWallTests
{
    const float R = 20f;   // AIBase.StandRadius = AIShareRules.BaseChestRadius
    static readonly (int x, int y) Base = (-80, 33);

    public static void Run() { Count(); Plan(); Clock(); Judge(); Way(); Record(); Wiring(); }

    // k3n-noore 꼴: 기지 (-80,33)에서 서쪽 (-102,35)까지. 고리 벽 두 겹 x=-88·-87(y=34), 그 뒤 자연 벽 x=-89..-101(y=35)
    static List<((int x, int y) p, bool placed)> K3nWay()
    {
        var l = new List<((int x, int y), bool)> { ((-87, 34), true), ((-88, 34), true) };
        for (int x = -89; x >= -101; x--) l.Add(((x, 35), false));
        return l;
    }

    static void Count()
    {
        Program.Check(Math.Abs(R - AIShareRules.BaseChestRadius) < 1e-6f, "BWL-count: the radius of these checks is the base chest radius (AIBase.StandRadius)");
        var way = K3nWay(); int asked = 0;
        var n = AIBaseWalls.Count(way, w => w.p, w => { asked++; return w.placed; }, new List<(int, int)> { Base }, R);
        // (-99,35): 19.1 in; (-100,35): 20.1 out → in: -87, -88, -89..-99 = 13
        Program.Check(n.Placed == 2 && n.Any == 13 && asked == 13,
            $"BWL-count: k3n-noore's way (15 walls) — placed walls within the base radius 2 (the ring), all walls within it 13, the placed-wall test asked only for those 13 ({n}, asked {asked})");
        var none = AIBaseWalls.Count(way, w => w.p, w => true, new List<(int, int)> { (0, 0) }, R);
        Program.Check(none.Placed == 0 && none.Any == 0, $"BWL-count: the same way far from every base (only the core (0,0)) counts 0 ({none})");
        var edge = AIBaseWalls.Count(new[] { (20, 0), (0, -20), (15, 14) }, w => w, w => true, new List<(int, int)> { (0, 0) }, R);   // 15,14: 20.5 out
        Program.Check(edge.Placed == 2 && edge.Any == 2, $"BWL-count: a wall exactly the radius away is in (as AIWorldBaseSet.InAnyBase), 20.5 is out ({edge})");
        var bases = new List<(int, int)> { (0, 0), (200, 50) };   // the main base (core) and an outpost
        var op = AIBaseWalls.Count(new[] { (205, 50), (100, 0), (3, 3) }, w => w, w => w.Item1 > 150, bases, R);
        Program.Check(op.Placed == 1 && op.Any == 2, $"BWL-count: any world base counts — an outpost's placed wall 1, the core's natural wall in Any only, a wall between them nowhere ({op})");
        var empty = AIBaseWalls.Count(way, w => w.p, w => true, new List<(int, int)>(), R);
        var nul = AIBaseWalls.Count<((int, int), bool)>(null, w => w.Item1, w => true, new List<(int, int)> { Base }, R);
        Program.Check(empty.Any == 0 && nul.Any == 0 && AIBaseWalls.Text(-1) == "-" && AIBaseWalls.Text(3) == "3", "BWL-count: no base or no walls → 0; the record writes -1 (not read) as '-'");
    }


    // 개정 1 (사용자 결정 2026-11-14): 어느 멤버든 AI 기지 둘레 계획(inside·gaps·door·놓은 벽)을 기지 지도로 — 재료 무관, 반경 무관.
    // k3n-noore의 방: 안쪽 (-86..-74, 26..38)(장면 removetilearea wall -86 26 -74 38), 고리 벽 x=-87(안쪽 둘레)·x=-88(바깥 둘레), 진흙.
    static BasePlanMap K3nRoom(bool withGap = false)
    {
        var ins = new List<(int, int)>(); for (int x = -86; x <= -74; x++) for (int y = 26; y <= 38; y++) ins.Add((x, y));
        return BasePlanMap.From(ins, withGap ? new[] { (-90, 40) } : null, new[] { (-95, 50) }, (-80, 39), "gemini");
    }
    // a straight way from (sx, y) to (tx, y) after the start: walls where wall(x)
    static List<(int x, int y, bool wall)> Line(int sx, int tx, int y, Func<int, bool> wall)
    {
        var l = new List<(int x, int y, bool wall)>(); int d = tx > sx ? 1 : -1;
        for (int x = sx + d; x != tx + d; x += d) l.Add((x, y, wall(x)));
        return l;
    }
    static List<(int x, int y, bool wall)> Col(int x, int sy, int ty, Func<int, bool> wall)
    {
        var l = new List<(int x, int y, bool wall)>(); int d = ty > sy ? 1 : -1;
        for (int y = sy + d; y != ty + d; y += d) l.Add((x, y, wall(y)));
        return l;
    }
    static void Plan()
    {
        var room = new List<BasePlanMap> { K3nRoom() };
        // k3n-noore: from (-80,33) in the room west through the double dirt ring (-87, -88) and rock to the ore (-102,33)
        var path = Line(-80, -102, 33, x => x <= -87);
        var walls = path.Where(t => t.wall).Select(t => (t.x, t.y)).ToList();
        var pw = BasePlanMap.PlanWalls(room, -80, 33, path);
        int asked = 0;
        var before = AIBaseWalls.Count(walls, w => w, w => false, new List<(int, int)> { Base }, R);
        var n = AIBaseWalls.Count(walls, w => w, w => { asked++; return false; }, new List<(int, int)> { Base }, R, pw);
        Program.Check(before.Placed == 0 && before.Any == 14 && pw.Count == 1 && pw.Contains((-87, 33)) && n.Placed == 1 && n.Plan == 1 && n.Any == 14 && n.By == "plan1.made0.mine0" && asked == 13,
            $"BWL-plan: k3n-noore's dirt ring — without a plan 0 placed ({before}); with the room's edge plan the way out crosses the edge and the inner ring wall (-87,33) counts (the outer ring is not on the plan's edge) — {n}, the placed test asked only for the 13 others ({asked})");
        // 개정 2 (review-2 N1): no crossing — a pillar in the room passed through, an ore in the room's wall face mined from inside
        var pillar = BasePlanMap.PlanWalls(room, -80, 33, Col(-80, 33, 27, y => y == 30));
        var face = BasePlanMap.PlanWalls(room, -78, 33, Col(-78, 33, 39, y => y == 39));
        var faceRow = Line(-80, -87, 30, x => x == -87);   // the room's west wall face, an ore at (-87,30) as the way's end
        var face2 = BasePlanMap.PlanWalls(room, -80, 30, faceRow);
        Program.Check(pillar.Count == 0 && face.Count == 0 && face2.Count == 0,
            $"BWL-plan (review-2 N1): a pillar in the room on the way inside → inside counts 0 ({pillar.Count}); an ore in the room's wall face mined from inside counts 0 ({face.Count}, {face2.Count})");
        // 개정 3 (review-3 G1): a workbench stood at (-86,33) when the plan was made (not in Inside), cleared since — the way out
        // passes that open spot and breaks the ring: still a crossing, the ring wall counts
        var insS = new List<(int, int)>(); for (int x = -86; x <= -74; x++) for (int y = 26; y <= 38; y++) if (!(x == -86 && y == 33)) insS.Add((x, y));
        var station = new List<BasePlanMap> { BasePlanMap.From(insS, null, null, (-80, 39), "gemini") };
        var cleared = BasePlanMap.PlanWalls(station, -80, 33, Line(-80, -102, 33, x => x <= -87));
        var stillPillar = BasePlanMap.PlanWalls(station, -80, 33, Col(-80, 33, 27, y => y == 30));
        Program.Check(cleared.Count == 1 && cleared.Contains((-87, 33)) && stillPillar.Count == 0 && !station[0].InSide(-80, 40) && station[0].InSide(-86, 33),
            $"BWL-plan (review-3 G1): a station spot cleared after the plan (-86,33) is the room's side — the way out through it breaks the ring: {string.Join(" ", cleared)} (1); a pillar still 0 ({stillPillar.Count}); a tile outside beside the door spot is not inside");
        // in from outside: through the rock and the ring into the room
        var inward = BasePlanMap.PlanWalls(room, -100, 33, Line(-100, -80, 33, x => x >= -99 && x <= -87));
        // the plan's own edge tiles count wherever: the door spot on a way out, a gap tile on a way that stays outside
        var door = BasePlanMap.PlanWalls(room, -80, 33, Col(-80, 33, 41, y => y == 39));
        var gap = BasePlanMap.PlanWalls(new List<BasePlanMap> { K3nRoom(true) }, -90, 42, Col(-90, 42, 38, y => y == 40));
        Program.Check(inward.Count == 1 && inward.Contains((-87, 33)) && door.Count == 1 && door.Contains((-80, 39)) && gap.Count == 1 && gap.Contains((-90, 40)),
            $"BWL-plan: a way in from outside crosses too ({string.Join(" ", inward)}); the plan's door spot ({string.Join(" ", door)}) and a gap tile ({string.Join(" ", gap)}) count on any way");
        var grok = BasePlanMap.From(new[] { (-95, 33) }, null, null, null, "grok");   // another member's one-tile room on the same way
        var two = BasePlanMap.PlanWalls(new List<BasePlanMap> { K3nRoom(), grok }, -80, 33, Line(-80, -102, 33, x => x <= -87 && x != -95));
        var none = BasePlanMap.PlanWalls(new List<BasePlanMap>(), -80, 33, path);
        var noneN = AIBaseWalls.Count(walls, w => w, w => false, new List<(int, int)> { Base }, R, none);
        Program.Check(two.Contains((-87, 33)) && two.Contains((-94, 33)) && two.Contains((-96, 33)) && none == null && noneN.Placed == 0 && noneN.Any == 14 && new BasePlanMap().Empty,
            $"BWL-plan: every member's plan counts ({string.Join(" ", two)}); no plan is the count as before ({noneN})");
        var mix = AIBaseWalls.Count(new[] { (-73, 30), (-90, 33), (-91, 33) }, w => w, w => w.Item1 == -90 ? AIBaseWalls.ByMade : w.Item1 == -91 ? AIBaseWalls.ByMine : 0, new List<(int, int)> { Base }, R, new HashSet<(int, int)> { (-73, 30) });
        var farOnly = AIBaseWalls.Count(new[] { (-300, 300) }, w => w, w => false, new List<(int, int)> { Base }, R, new HashSet<(int, int)> { (-300, 300) });
        Program.Check(mix.Placed == 3 && mix.By == "plan1.made1.mine1" && farOnly.Plan == 1 && farOnly.Any == 1,
            $"BWL-plan: the record's breakdown by reason — plan / made / mine ({mix}); a plan wall far from every base counts ({farOnly})");
    }

    // 개정 2 (review-2 N2): a saved plan file that failed to parse is tried again at the next look (not only when the file changes)
    static void Clock()
    {
        var c = new SavedPlanClock(); long t1 = 1000, t2 = 2000;
        bool a = c.Due(0f) && c.Changed(t1); c.Looked(0f);   // the parse fails: no ReadOk
        bool b = !c.Due(10f) && c.Due(30f) && c.Changed(t1); c.Looked(30f); c.ReadOk(t1);   // tried again 30 s later: ok
        bool d = c.Due(60f) && !c.Changed(t1) && c.Changed(t2);
        c.Reset();
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string bp = File.ReadAllText(Path.Combine(dir, "AIEdge.BasePlan.cs"));
        int parse = bp.IndexOf("JsonUtility.FromJson<AIMemory.Data>(", StringComparison.Ordinal), ok = bp.IndexOf("p.Clock.ReadOk(p.AheadMt);", StringComparison.Ordinal);   // mainfile B1: the parse on the read ahead (ParseMemory), the time after it is taken
        bool order = parse > 0 && ok > parse && !bp.Contains("p.Mtime") && !bp.Contains("Clock.Stamp =");
        Program.Check(a && b && d && c.Due(0f) && c.Changed(t1) && order,
            $"BWL-clock (review-2 N2): a failed read keeps the old time and is tried again at the next look 30 s later; the time is taken only after a good parse (SavedPlan: parse before ReadOk {order})");
    }

    // 검수 M1·S3 (review.md): the real judgment of a wall within a base's radius (AIBaseWalls.WhyPlaced as BaseWallsOf calls it),
    // the roots / objects left out (WallsToBreak), and the dig row's way (WayOf)
    static void Judge()
    {
        int named = 0;
        int Why(bool mine, bool made, string name) => AIBaseWalls.WhyPlaced(mine, made, () => { named++; return name; });
        bool snow = Why(false, true, "WallSnowBlock") == AIBaseWalls.NotPlaced && Why(false, true, "WallForestExplosiveBlock") == 0 && Why(false, true, "WallDesertExplosiveBlock") == 0;
        bool wood = Why(false, true, "WallWoodBlock") == AIBaseWalls.ByMade && Why(false, false, "WallDirtBlock") == AIBaseWalls.NotPlaced;
        int n0 = named;
        bool mine = Why(true, false, "WallDirtBlock") == AIBaseWalls.ByMine && Why(true, true, "WallSnowBlock") == AIBaseWalls.ByMine && named == n0;
        Program.Check(snow && wood && mine && n0 == 4,
            $"BWL-judge (검수 M1): a snow block / natural explosive wall that some workbench makes is not a placed wall; a wood wall is; a dirt wall is not (no recipe); a wall this character remembers placing is, whatever it is (the name asked only for a craftable wall: {n0})");
        var walls = new[] { ((-87, 34), "wall"), ((-88, 34), "root"), ((-89, 35), "object"), ((-90, 35), "wall") };
        var kept = AIBaseWalls.WallsToBreak(walls, w => w.Item2 != "wall").ToList();
        var n = AIBaseWalls.Count(AIBaseWalls.WallsToBreak(walls, w => w.Item2 != "wall"), w => w.Item1, w => true, new List<(int, int)> { Base }, R);
        Program.Check(kept.Count == 2 && n.Any == 2 && AIBaseWalls.WallsToBreak<int>(null, null).Count() == 0,
            $"BWL-judge (검수 S3): a big root or a natural object on the way is no wall — 4 cells, 2 walls counted ({n})");
        string own = "own", rnd = "round";
        Program.Check(AIBaseWalls.WayOf(own, rnd, true) == rnd && AIBaseWalls.WayOf(own, null, true) == own && AIBaseWalls.WayOf(own, rnd, false) == own && AIBaseWalls.WayOf<string>(null, null, true) == null,
            "BWL-judge (검수 S3): a dig offered on the way round explosive walls counts that way, else its own plan (as its Walk / Walls / Hits)");
    }
    static void Way()
    {
        var cands = new List<RememberedWayJob.Cand> { new RememberedWayJob.Cand { X = -102, Y = 35, Vein = 0, Seen = "9분 전" }, new RememberedWayJob.Cand { X = -60, Y = 10, Vein = 1, Seen = "1분 전" } };
        var job = new RememberedWayJob(cands, 300, 1f);
        job.Next(out var a); job.Feed(a, true, 28, 17, 40, "", new BaseWallCount(2, 13));
        job.Next(out var b); job.Feed(b, true, 50, 0, 0, "", new BaseWallCount(0, 0));   // dearer (50 > 45)
        var w = job.Result;
        var copy = w.Copy();
        Program.Check(w.Found && w.TileX == -102 && w.Cost == 45f && w.BaseWalls == 2 && w.BaseAnyWalls == 13 && copy.BaseWalls == 2 && copy.BaseAnyWalls == 13,
            $"BWL-way: the cheapest way's base walls ride on GatherWayFact (BaseWalls {w.BaseWalls}, BaseAnyWalls {w.BaseAnyWalls}; the cached copy {copy.BaseWalls}/{copy.BaseAnyWalls})");
        var job2 = new RememberedWayJob(cands, 300, 1f);
        job2.Next(out var a2); job2.Feed(a2, true, 60, 10, 20, "", new BaseWallCount(3, 5));
        job2.Next(out var b2); job2.Feed(b2, true, 30, 2, 4, "", new BaseWallCount(0, 1));   // cheaper: replaces the first
        var job3 = new RememberedWayJob(cands, 300, 1f);
        job3.Next(out var a3); job3.Feed(a3, true, 28, 17, 40, "");   // the old call (no count): 0
        Program.Check(job2.Result.BaseWalls == 0 && job2.Result.BaseAnyWalls == 1 && job3.Result.BaseWalls == 0 && job3.Result.BaseAnyWalls == 0 && new GatherWayFact().BaseWalls == 0,
            $"BWL-way: a cheaper way found later brings its own count ({job2.Result.BaseWalls}/{job2.Result.BaseAnyWalls}); Feed without a count and a fact never read give 0");
        // 기지벽손 (2026-11-15): K7 reads the way's base walls now (Q1 line bw; K3Rule.Final screens them first as 'basewall'),
        // BaseAnyWalls alone (natural walls within the radius) changes nothing
        var q = AIGatherHand.Q1Rule(w.Q1(100, 100), GatherScriptParams.Default, fromAbove: true);
        var w0 = w.Copy(); w0.BaseWalls = 0;
        var q0 = AIGatherHand.Q1Rule(w0.Q1(100, 100), GatherScriptParams.Default, fromAbove: true);
        var wn = w.Copy(); wn.BaseWalls = 0; wn.BaseAnyWalls = 0;
        var qn = AIGatherHand.Q1Rule(wn.Q1(100, 100), GatherScriptParams.Default, fromAbove: true);
        Program.Check(!q.Yes && q.Line == "bw" && q0.Yes && q0.Line == "C" && qn.Yes == q0.Yes && qn.Line == q0.Line,
            $"BWL-way: K7 (Q1Rule fromAbove) on k3n-noore's way — base walls 2: {q}; 0 with 13 walls in the radius: {q0}; none: {qn}");
    }

    static GatherRow Rem(int bw, int bwAny, int bwPlan = -1, string by = "") => new GatherRow { Kind = "dig", Key = "dig:-102,35", ExKey = "dig:-102,35", Progress = true, Remembered = true, HasPos = true,
        X = -102, Y = 35, Walk = 28, Walls = 17, Hits = 40, Dist = 22f, Seen = "9분_전", BaseWalls = bw, BaseAnyWalls = bwAny, BasePlanWalls = bwPlan, BaseWallBy = by };
    static GatherRow Exit() => new GatherRow { Kind = "explore", Key = "travel:area:1:-75,33", ExKey = "exit:-75,33", Dist = 5, X = -75, Y = 33, GateSteps = 5, Path = 10,
        ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = -70f, FY = 33f, Visits = 0, Rec = "미탐색" };
    static (GatherPick p, HandRecord r) Look(int seed, int bw, int bwAny, bool above, int bwPlan = -1, string by = "")
    {
        var st = new GatherScriptState((uint)seed);
        var f = new GatherFacts { Now = 10f, X = -80f, Y = 33f, Hp = 100, MaxHp = 100, Hunger = 80, PickDur = 300, PickSpare = 0, BagEmpty = 20, Hand = true, HandQ2 = false, GoalCount = 0, GoalLeft = 3, FromAbove = above };
        var p = st.Decide(new List<GatherRow> { Rem(bw, bwAny, bwPlan, by), Exit(), new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" } }, f, GatherScriptParams.Default);
        return (p, st.TakeHandRecords().FirstOrDefault(x => x.Q == "Q1"));
    }

    static void Record()
    {
        foreach (bool above in new[] { true, false })
        {
            var (p1, r1) = Look(301, 2, 13, above, 1, "plan1.made1.mine0");
            var (p0, r0) = Look(301, -1, -1, above);
            var (pz, rz) = Look(301, 0, 0, above);
            var (pa, ra) = Look(301, 0, 13, above);   // only natural walls within the radius: as with none
            // 기지벽손 (2026-11-15): -1 · 0 answer the same; 2 placed walls → no by line bw (the only target: no trip)
            // (own gather: new ground 5 steps away — line 3 'no' without base walls too; a K3 step: line C 'yes')
            bool same = r1 != null && r0 != null && rz != null && ra != null && p0.Rule == pz.Rule && p0.Rule == pa.Rule && r0.Ans == rz.Ans && r0.Ans == ra.Ans && r0.Line == rz.Line && r0.Line == ra.Line
                && r0.Line == (above ? "C" : "3") && r1.Ans == "no" && r1.Line == "bw" && p1.Rule != "R6b-기억한대상" && (!above || p0.Rule == "R6b-기억한대상");
            Program.Check(same && r1.Get("bwall") == "2" && r1.Get("bwallAny") == "13" && r0.Get("bwall") == "-" && r0.Get("bwallAny") == "-" && rz.Get("bwall") == "0" && r1.Text().Contains(" bwall=2 bwallAny=13 bwallPlan=1 bwallBy=plan1.made1.mine0 ") && r0.Get("bwallPlan") == "-" && r0.Get("bwallBy") == "-",
                $"BWL-record ({(above ? "K3 step" : "own gather")}): SCRIPT-HAND q=Q1 writes bwall / bwallAny; -1 / 0 / natural walls only answer as before, 2 placed walls no by line bw (rule {p1.Rule}/{p0.Rule}/{pz.Rule}/{pa.Rule}, line {r1?.Line}/{r0?.Line}/{rz?.Line}/{ra?.Line}) — {r1?.Text()}");
        }
    }

    static void Wiring()
    {
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string ways = File.ReadAllText(Path.Combine(dir, "AIBrain.GatherWays.cs")), hand = File.ReadAllText(Path.Combine(dir, "AIBrain.GatherHand.cs"));
        bool k3 = ways.Contains("job.Feed(c, plan != null, plan?.path.Count ?? -1, plan?.walls.Count ?? 0, plan?.totalHits ?? -1, why, plan != null ? BaseWallsOf(server, player, plan, BaseWallBases(), null, BaseWallReader(server)) : default);");   // 고침 5c (하1)
        // the fill is inside GatherHandFill (called only with gatherhand.on or at a K3 step — GHR-wiring checks that guard)
        int fill = hand.IndexOf("private static void GatherHandFill(", StringComparison.Ordinal), call = hand.IndexOf("GatherBaseWallFill(server, player, prepared, cands, rows, f);", StringComparison.Ordinal);   // G-1 (2026-11-16): the facts too (GatherFacts.AtOthersBase)
        int next = fill < 0 ? -1 : hand.IndexOf("\n    }", fill, StringComparison.Ordinal);
        bool inFill = fill >= 0 && call > fill && call < next;
        string bw = File.ReadAllText(Path.Combine(dir, "AIBrain.BaseWalls.cs"));
        bool judge = bw.Contains("AIBaseWalls.WhyPlaced(mine, ") && bw.Contains("AIBaseWalls.WallsToBreak(plan.walls, w => plan.breaks.ContainsKey(w.p))") && bw.Contains("AIBaseWalls.WayOf(own, rnd, t.digAvoidExplosive)") && bw.Contains("plans ?? AIEdge.BasePlans()") && bw.Contains("plans = AIEdge.BasePlans();") && bw.Contains("BasePlanMap.PlanWalls(plans, start.x, start.y, path, isWall)") && bw.Contains("var start = AIEdge.StandTile(server, AIBody.Pos(server, player));");
        // nothing that decides reads the count but the K3 screen and (기지벽손) the hand rules' Q1 line bw: only the record, the fact, the fill
        // and those name it
        var readers = new List<string>();
        foreach (var file in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(file);
            if (name == "AIBaseWalls.cs" || name == "AIBrain.BaseWalls.cs" || name == "AIEdge.BasePlan.cs") continue;
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string t = lines[i].Trim(); if (t.StartsWith("//", StringComparison.Ordinal)) continue;
                if (!(t.Contains("BaseWalls") || t.Contains("BaseAnyWalls") || t.Contains("BasePlanWalls") || t.Contains("BaseWallBy") || t.Contains("BasePlans(") || t.Contains("BaseWallsOf(") || t.Contains("GatherBaseWallFill(")
                    || t.Contains("BaseCell") || t.Contains("BaseTrapped") || t.Contains("f.InBase"))) continue;   // 개정 2 (review-2 N3): the new fields and the plan read too; G-1 (2026-11-16, 고침 3): the perimeter cells and the trapped fact too
                // 합본 ② (2026-11-17): 상자분류(42682bff)의 f.InBase는 상자 사실(ChestPlaceFacts·SortGateFacts)의 것 — 채집 사실의 InBase가 아님
                // 기지범위-판정-통일 (2026-11-26): the idle work's f.InBase (IdleFacts: the shared base judgement) is not the gather fact's either
                if ((name == "AIChestSort.cs" || name == "AIChestSortIdle.cs" || name == "AIBrain.CraftScript.cs" || name == "AIIdleWork.cs") && t.Contains("f.InBase") && !(t.Contains("BaseWalls") || t.Contains("BaseAnyWalls") || t.Contains("BasePlanWalls") || t.Contains("BaseWallBy") || t.Contains("BasePlans(") || t.Contains("BaseWallsOf(") || t.Contains("GatherBaseWallFill(") || t.Contains("BaseCell") || t.Contains("BaseTrapped"))) continue;
                bool ok = name == "AIGatherHand.cs" && (t.StartsWith("public int BaseWalls, BaseAnyWalls, BasePlanWalls;") || t.StartsWith("public string BaseWallBy = \"\";") || t.StartsWith("Result.BaseWalls = baseWalls.Placed;") || t.StartsWith("rec.Add(AIBaseWalls.FactKey, AIBaseWalls.Text(r.BaseWalls));")
                        // 기지벽손 (2026-11-15, HEAD 결정): the hand rules' Q1 line bw reads BaseWalls — the fact, the rule line, the K3 read's
                        // Q1 facts, the row test, HandAsk's facts and the words of its 'no' (core-tests BWH); nothing else decides on it
                        || t.StartsWith("public int BaseWalls = -1;") || t.StartsWith("if (f.BaseWalls > 0) return new HandAnswer(false, \"bw\");")
                        || t.StartsWith("public GatherQ1Facts Q1(int hp, int maxHp) => new GatherQ1Facts {") && t.Contains(", BaseWalls = BaseWalls };")
                        || t.StartsWith("static bool BaseWallOut(GatherRow r, GatherFacts f) => r.BaseWalls > 0 && !f.BaseTrapped;") || t.StartsWith("WalkNew = ng.Found ? ng.GateSteps : -1f, DigNew = -1f, BaseWalls = f.BaseTrapped ? -1 : r.BaseWalls };")
                        || t.StartsWith("$\"기억한 목표 대상 {n}곳: {(only1 > 0 ?")
                        // G-1 (채집이동합본실기 2026-11-16, 고침 3: 기지는 다 공용, 갇히면 파고 나감): line bw is not read while trapped (above); the
                        // visible targets read BaseWalls and the perimeter cells (BaseCell) — the row test, the record's clears, the record, the
                        // trapped fact; Q2 skips such a cell (core-tests GVB). Nothing asks upward
                        || t.StartsWith("internal static bool BaseCut(GatherRow r) => r.BaseWalls > 0 || r.BaseCell > 0;")   // 제작K3-기지벽 (2026-11-16): internal — K3Rule.PickSeen reads it too (core-tests K3BW)
                        || t.StartsWith("else if (r.BaseWalls == 0 || r.BaseCell == 0) h.Last.Remove(\"Q1-visible|\"")
                        || t.StartsWith("else if (rows[resume].BaseWalls == 0 || rows[resume].BaseCell == 0) h.Last.Remove(\"Q1-visible|\"")
                        || t.StartsWith("rec.Add(AIBaseWalls.FactKey, AIBaseWalls.Text(r.BaseWalls)); rec.Add(\"bcell\", AIBaseWalls.Text(r.BaseCell));")
                        || t.StartsWith("f.BaseTrapped = f.BaseTrapped || f.InBase && BasePlanMap.Trapped(f.BaseWayOut ?? \"\", h.DigOutHeld);") || t.StartsWith("h.DigOutHeld = f.BaseTrapped;")   // 고침 4: the held dig-out
                        || t.StartsWith("bool trapped = f.BaseTrapped;") || t.StartsWith("rec.Add(\"base\", trapped ? 0 : 1); rec.Add(\"trapped\", trapped ? 1 : 0); rec.Add(\"inbase\", f.InBase ? 1 : 0);")
                        || t.StartsWith("if (!r.OffOre || r.Kind != \"mine\" || r.Explosive || !r.HasPos || !usable(r) || !f.BaseTrapped && BaseCut(r)) continue;"))
                    || name == "AIGatherScript.cs" && (t.StartsWith("public int BaseWalls = -1, BaseAnyWalls = -1, BasePlanWalls = -1;") || t.StartsWith("public string BaseWallBy = \"\";")
                        || t.StartsWith("public int BaseCell = -1;") || t.StartsWith("public bool InBase, BaseTrapped; public string BaseWayOut = \"\";"))   // G-1
                    || name == "AIBrain.GatherWays.cs" && t.StartsWith("job.Feed(c, plan != null,")
                    || name == "AIBrain.GatherHand.cs" && t.StartsWith("try { GatherBaseWallFill(")
                    // 이동 문 고침 G15 (2026-11-16): the map verdict reads every member's plan (not the count) while the move rules walk — its
                    // dig crosses no other member's perimeter (core-tests MDF3)
                    // 이동기지벽 (2026-11-17): every member's plan, own too, and the base wall band's reader (not the count; core-tests MBW)
                    || name == "AIBrain.Candidates.Explore.cs" && t.StartsWith("if (AIBrain.WalkBandOn) { try { basePlans = AIEdge.BasePlans(); if (basePlans.Count > 0) bandWall = AIBrain.MoveWallReader(server); }")
                    || name == "AIBrain.MoveScript.cs" && t.StartsWith("int sig = MoveStepRules.JudgeKeyOthers(0, AIEdge.BasePlans(), \"\", true);")   // 이동기지벽 검수 2: the plans' snapshot only (the leave-out let go when one changed)
                    // 기지벽 파고메우기 7차 E2: an own placed wall on any band stays the band's — the plans read, not the count (core-tests DGF 7차)
                    || name == "AIBrain.MoveScript.cs" && t.StartsWith("try { var plans = AIEdge.BasePlans(); return plans.Count > 0 && BasePlanMap.InAnyBaseWall(plans, p.x, p.y, MoveWallReader(server)); }")
                    || name == "AIEdge.cs" && t.StartsWith("public static bool RememberedWall(int2 t) => S.walls.ContainsKey(t);")   // its comment names AIBrain.BaseWalls.cs
                    // 기지 설계 B8b: the base design's dig facts take the same 'natural yet craftable' wall list (no count read)
                    || name == "AIBasePlanFacts.cs" && t.StartsWith("public static bool MadeWall(string itemName, bool craftable) => craftable && !string.IsNullOrEmpty(itemName) && !AIBaseWalls.NaturalMadeWalls.Contains(itemName);")
                    // 검수 S1: the craft side reading GatherWayFact.BaseWalls (K3Rule.Final screening, the K3 record) is the planned next step — allowed ahead
                    || name.StartsWith("AICraftK3", StringComparison.Ordinal) || name.StartsWith("AIPlanner.CraftK3", StringComparison.Ordinal) || name.StartsWith("AIPlanner.CraftAsk", StringComparison.Ordinal);
                if (!ok) readers.Add(name + ":" + (i + 1));
            }
        }
        Program.Check(k3 && inFill && judge && readers.Count == 0,
            $"BWL-wiring: the K3 read feeds the chosen way's count (StepRememberedWay {k3}), the rows are filled inside GatherHandFill ({inFill}), BaseWallsOf judges by the tested Core rules and every member's edge plan ({judge}), and no other line reads the count ({string.Join(", ", readers)})");
    }
}
