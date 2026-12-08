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

    public static void Run() { Count(); Judge(); Way(); Record(); Wiring(); }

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
        // Q1 no longer filters by BaseWalls (gather walks use unified 20-tile dig-fill in TunnelSkill).
        var q = AIGatherHand.Q1Rule(w.Q1(100, 100), GatherScriptParams.Default, fromAbove: true);
        var w0 = w.Copy(); w0.BaseWalls = 0;
        var q0 = AIGatherHand.Q1Rule(w0.Q1(100, 100), GatherScriptParams.Default, fromAbove: true);
        Program.Check(q.Yes && q.Line == "C" && q0.Yes && q0.Line == "C",
            $"BWL-way: K7 (Q1Rule fromAbove) does not reject on BaseWalls ({q} / {q0})");
    }

    static GatherRow Rem(int bw, int bwAny, int bwPlan = -1, string by = "") => new GatherRow { Kind = "dig", Key = "dig:-102,35", ExKey = "dig:-102,35", Progress = true, Remembered = true, HasPos = true,
        X = -102, Y = 35, Walk = 28, Walls = 17, Hits = 40, Dist = 22f, Seen = "9분_전", BaseWalls = bw, BaseAnyWalls = bwAny, BasePlanWalls = bwPlan, BaseWallBy = by };
    static GatherRow Exit() => new GatherRow { Kind = "explore", Key = "travel:area:1:-75,33", ExKey = "exit:-75,33", Dist = 5, X = -75, Y = 33, GateSteps = 5, Path = 10,
        ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = -70f, FY = 33f, Visits = 0, Rec = "미탐색" };
    static (GatherPick p, HandRecord r) Look(int seed, int bw, int bwAny, bool above, int bwPlan = -1, string by = "")
    {
        var st = new GatherScriptState((uint)seed);
        var f = new GatherFacts { Now = 10f, X = -80f, Y = 33f, Hp = 100, MaxHp = 100, Hunger = 80, PickDur = 300, PickSpare = 0, BagEmpty = 20, HandQ2 = false, GoalCount = 0, GoalLeft = 3, FromAbove = above };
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
            bool same = r1 != null && r0 != null && rz != null && ra != null && p0.Rule == pz.Rule && p0.Rule == pa.Rule && p1.Rule == p0.Rule && r0.Ans == rz.Ans && r0.Ans == ra.Ans && r1.Ans == r0.Ans && r0.Line == rz.Line && r0.Line == ra.Line && r1.Line == r0.Line
                && r0.Line == (above ? "C" : "3") && (!above || p1.Rule == "R6b-기억한대상");
            Program.Check(same && r1.Get("bwall") == "2" && r1.Get("bwallAny") == "13" && r0.Get("bwall") == "-" && r0.Get("bwallAny") == "-" && rz.Get("bwall") == "0" && r1.Text().Contains(" bwall=2 bwallAny=13 bwallPlan=1 bwallBy=plan1.made1.mine0 ") && r0.Get("bwallPlan") == "-" && r0.Get("bwallBy") == "-",
                $"BWL-record ({(above ? "K3 step" : "own gather")}): SCRIPT-HAND q=Q1 records bwall/bwallAny without bw rejection (rule {p1.Rule}/{p0.Rule}, line {r1?.Line}/{r0?.Line})");
        }
    }

    static void Wiring()
    {
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string ways = File.ReadAllText(Path.Combine(dir, "AIBrain.GatherWays.cs"));
        string bw = File.ReadAllText(Path.Combine(dir, "AIBrain.BaseWalls.cs"));
        bool k3 = ways.Contains("job.Feed(c, plan != null, plan?.path.Count ?? -1, plan?.walls.Count ?? 0, plan?.totalHits ?? -1, why, plan != null ? BaseWallsOf(server, player, plan, BaseWallBases()) : default);");
        bool judge = bw.Contains("AIWayLayer.ClassifyWall(server, player)") && bw.Contains("AIBaseWalls.WallsToBreak(plan.walls, x => plan.breaks.ContainsKey(x.p))");
        bool noBasePlanFile = !File.Exists(Path.Combine(dir, "AIEdge.BasePlan.cs"));
        Program.Check(k3 && judge && noBasePlanFile,
            $"BWL-wiring: K3 feeds BaseWallsOf ({k3}), BaseWallsOf uses AIWayLayer.ClassifyWall ({judge}), AIEdge.BasePlan.cs removed ({noBasePlanFile})");
    }
}
