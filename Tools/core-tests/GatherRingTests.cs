// GMR: 고침 5 (채집이동합본실기 2026-11-16, investigate-gm-drop.md; HEAD 결정 11-16, 사용자 결정 '기지는 공용, 기지 범위 벽은 누구 것이든
// 파지 않음, 갇히면 파고 나감'). 합본 실기 g1-drop: Claude가 고리 밖 동쪽 (−58,25)에서 바깥 고리 칸 (−72,26) 하나만 깨는 길을 골랐고
// (#1: 둘레 칸은 방 바로 옆만, 넘음 0), 파들어가기 기술이 새로 세운 실행 길이 안쪽 고리 (−73,26)을 질러 방 안을 지났음(#2: 실행 길은
// 거름을 받지 않음). 이제
//   A  기지 벽 = 방 둘레 벽 칸에서 벽으로 이어진, 방에서 2칸 안의 벽(재질 무관) — BasePlanMap.BaseWallCell / InAnyBaseWall
//   B  채집이 시작한 파기의 실행 길은 그 칸을 닫힌 벽으로 다룸(갇힘이면 열어 둠) — BasePlanMap.WalkCloser
// 장면: 방 x −86..−74, y 26..38(기둥 (−80,32)), 흙 겹고리(안 −87..−73 × 25..39, 밖 −88..−72 × 24..40), 남쪽 틈 x −80 (y 22..25),
// 고리 동쪽 땅 x −71..−55 × 25..45, 남쪽 땅 x −110..−55 × 10..21, 두 땅을 잇는 통로 x −60..−55 × 22..24, 나머지는 바위.
//   out       #1: (−58,25)에서 바깥 고리 (−72,26) 하나 깨는 길 — 넘음 0이어도 대상 칸이 기지 벽, 보이는 대상에서 빠짐
//   gemini    Gemini 꼴(남쪽 밖 (−81.8,21.1), 길 37 + 부술 1, 자기 계획) — 빠짐
//   exec      #2: 고를 때 길(밖으로 도는 길, 넘음 0)과 실행 길이 다를 때 실행 길은 기지 벽을 닫고 세움 — 안쪽 고리를 파지 않음
//   noway     기지 벽을 빼면 길이 없음: 실행 길 없음(파기 실패)
//   trapped   갇힘: 닫지 않음, 고리를 파고 나감; 보이는 대상도 빼지 않음
//   rock      기지에서 떨어진 바위, 고리에 붙었어도 방에서 3칸인 바위: 기지 벽 아님 — 후보로 남음
//   cells     바깥 고리·모서리는 기지 벽, 기둥·안쪽·먼 칸은 아님; isWall 없이 부르면 예전(둘레 칸)과 같음; 캐시는 isWall 대리자마다
//   wiring    B: 파들어가기 기술이 시작할 때 한 번 묻고 이동 규칙의 닫힌 벽과 합침; 채집 거름이 켜졌을 때만, 갇힘·붙든 파나감이면 열어 둠
using System;
using System.Collections.Generic;
using System.Linq;

public static class GatherRingTests
{
    static readonly GatherScriptParams P = GatherScriptParams.Default;

    public static void Run() { Out(); Gemini(); Exec(); NoWay(); Trapped(); Rock(); Cells(); Wiring(); CornerTrap(); MidWay(); RememberedRing(); FailOut(); OffGate(); Pocket(); WalkWhyTests(); K3Remembered(); Door(); PillarRoom(); IslandRoom(); OpenField(); TwoBases(); }

    // ---- the scene
    sealed class World
    {
        public readonly HashSet<(int x, int y)> Open = new HashSet<(int x, int y)>();
        public int X0 = -112, X1 = -50, Y0 = 5, Y1 = 50;
        public bool In((int x, int y) c) => c.x >= X0 && c.x <= X1 && c.y >= Y0 && c.y <= Y1;
        public bool Wall((int x, int y) c) => In(c) && !Open.Contains(c);
        public void O(int x0, int x1, int y0, int y1) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) Open.Add((x, y)); }
        public void W(int x, int y) => Open.Remove((x, y));
    }
    static List<(int x, int y)> Room()
    {
        var ins = new List<(int x, int y)>();
        for (int x = -86; x <= -74; x++) for (int y = 26; y <= 38; y++) if (!(x == -80 && y == 32)) ins.Add((x, y));
        return ins;
    }
    static World Scene(bool gap = true)
    {
        var w = new World();
        foreach (var c in Room()) w.Open.Add(c);
        if (gap) w.O(-80, -80, 22, 25);
        w.O(-71, -55, 25, 45); w.O(-110, -55, 10, 21); w.O(-60, -55, 22, 24);
        return w;
    }
    static List<BasePlanMap> Plans(string who = "gemini", bool gap = true) => new List<BasePlanMap> { BasePlanMap.From(Room(), gap ? new[] { (-80, 25) } : null, null, null, who) };

    // the units under test (고침 5)
    static int Cell(IList<BasePlanMap> plans, int x, int y, Func<(int x, int y), bool> isWall) => BasePlanMap.PerimeterCount(new[] { (x, y) }, plans, isWall);
    static Func<(int x, int y), bool> Closer(IList<BasePlanMap> plans, Func<(int x, int y), bool> isWall, bool trapped) => BasePlanMap.WalkCloser(plans, isWall, trapped);

    // a small planner like AITunnel's cost search: a step 1, a wall to break 3 more, a closed wall no way; the target wall is broken
    // last (the way ends on it). The path is the tiles after the start, each a wall or not (BasePlanMap.CrossingWalls' form)
    static List<(int x, int y, bool wall)> Plan(World w, (int x, int y) s, (int x, int y) t, Func<(int x, int y), bool> closed)
    {
        var dist = new Dictionary<(int x, int y), int> { [s] = 0 }; var from = new Dictionary<(int x, int y), (int x, int y)>();
        var q = new SortedSet<(int d, int x, int y)> { (0, s.x, s.y) };
        while (q.Count > 0)
        {
            var m = q.Min; q.Remove(m); var c = (m.x, m.y);
            if (c == t) break;
            if (m.d > dist[c]) continue;
            foreach (var n in new[] { (c.Item1 + 1, c.Item2), (c.Item1 - 1, c.Item2), (c.Item1, c.Item2 + 1), (c.Item1, c.Item2 - 1) })
            {
                if (!w.In(n)) continue;
                bool wall = w.Wall(n);
                if (wall && closed != null && closed(n)) continue;
                int d = m.d + 1 + (wall ? 3 : 0);
                if (dist.TryGetValue(n, out int old) && old <= d) continue;
                dist[n] = d; from[n] = c; q.Add((d, n.Item1, n.Item2));
            }
        }
        if (!dist.ContainsKey(t)) return null;
        var path = new List<(int x, int y, bool wall)>();
        for (var c = t; c != s; c = from[c]) path.Add((c.x, c.y, w.Wall(c)));
        path.Reverse();
        return path;
    }
    static List<(int x, int y)> WallsOf(List<(int x, int y, bool wall)> p) => p == null ? new List<(int x, int y)>() : p.Where(t => t.wall).Select(t => (t.x, t.y)).ToList();

    static GatherRow Vis(int x, int y, int walk, int walls, int bw, int cell) => new GatherRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Progress = true, HasPos = true,
        X = x, Y = y, Walk = walk, Walls = walls, Hits = walls * 2, Dist = walk, BaseWalls = bw, BaseAnyWalls = bw, BasePlanWalls = bw, BaseWallBy = bw > 0 ? $"plan{bw}.made0.mine0" : "", BaseCell = cell };
    static GatherRow Ctl(string kind) => new GatherRow { Kind = kind, Key = kind, ExKey = kind };
    static GatherFacts F(float now, float x, float y, bool trapped = false) => new GatherFacts { Now = now, X = x, Y = y, Hp = 100, MaxHp = 100, Hunger = 80,
        PickDur = 400, PickSpare = 0, BagEmpty = 20, Hand = true, HandQ2 = true, InBase = trapped, BaseTrapped = trapped, BaseWayOut = trapped ? "none" : "", GoalLeft = 3 };

    // the target in view left out of the visible ones (picks: of 20 looks, the target's)
    static int Picks(GatherRow target, GatherFacts f0, uint seed)
    {
        var st = new GatherScriptState(seed); int n = 0;
        var far = Vis(-100, 14, 60, 1, 0, 0);
        for (int k = 0; k < 20; k++)
        {
            var f = F(f0.Now + k, f0.X, f0.Y, f0.BaseTrapped);
            var p = st.Decide(new List<GatherRow> { target, far, Ctl("wait") }, f, P);
            if (p.Index == 0) n++;
        }
        return n;
    }

    // ---- out (#1): Claude east of the ring breaks one outer ring cell
    static void Out()
    {
        var w = Scene(); var plans = Plans(); Func<(int x, int y), bool> isWall = w.Wall;
        var path = Plan(w, (-58, 25), (-72, 26), null);
        var cross = BasePlanMap.PlanWalls(plans, -58, 25, path);
        var walls = WallsOf(path);
        int cell = Cell(plans, -72, 26, isWall);
        int picks = Picks(Vis(-72, 26, path.Count - 1, walls.Count, cross.Count, cell), F(10f, -58.35f, 25.04f), 701);
        Program.Check(walls.Count == 1 && walls[0] == (-72, 26) && cross.Count == 0 && cell == 1 && picks == 0,
            $"GMR-out (#1): from (−58,25) the way breaks only the outer ring cell ({string.Join(" ", walls)}, crossing {cross.Count}) — the target is a base wall (BaseCell {cell}), picked {picks}/20");
    }

    // ---- gemini: south of the ring, its own plan, way 37 + 1 (N g1-drop-own #87)
    static void Gemini()
    {
        var w = Scene(); var plans = Plans("gemini"); Func<(int x, int y), bool> isWall = w.Wall;
        int cell = Cell(plans, -72, 26, isWall);
        int picks = Picks(Vis(-72, 26, 37, 1, 0, cell), F(10f, -81.8f, 21.1f), 702);
        Program.Check(cell == 1 && picks == 0, $"GMR-gemini: the outer ring cell from the south (way 37 + 1, its own plan) is a base wall ({cell}), picked {picks}/20");
    }

    // ---- exec (#2): the row's way went round (no crossing), the walk planned again from (−71,26) with (−72,26) open
    static void Exec()
    {
        var w = Scene(); var plans = Plans(); w.Open.Add((-72, 26)); w.W(-105, 14);
        Func<(int x, int y), bool> isWall = w.Wall;
        var row = Plan(w, (-71, 26), (-105, 14), c => c.x <= -72 && c.x >= -88 && c.y >= 24 && c.y <= 40);   // the row's way: round the base
        var rowCross = BasePlanMap.PlanWalls(plans, -71, 26, row);
        var open = Plan(w, (-71, 26), (-105, 14), null);   // as before: nothing closed
        var close = Closer(plans, isWall, false);
        var exec = Plan(w, (-71, 26), (-105, 14), close);
        bool Base((int x, int y) c) => BasePlanMap.InAnyBaseWall(plans, c.x, c.y, isWall);
        var openBase = WallsOf(open).Where(Base).ToList(); var execBase = WallsOf(exec).Where(Base).ToList();
        Program.Check(row != null && rowCross.Count == 0 && openBase.Contains((-73, 26)) && close != null && exec != null && execBase.Count == 0 && exec[exec.Count - 1].x == -105,
            $"GMR-exec (#2): the row's way round crosses nothing ({rowCross?.Count}); planned again with nothing closed it breaks {string.Join(" ", openBase)}; with the base walls closed it breaks none ({execBase.Count}, walls {string.Join(" ", WallsOf(exec))})");
    }

    // ---- noway: a target only past the ring (the room sealed, the target inside) — no way with the base walls closed
    static void NoWay()
    {
        var w = Scene(gap: false); var plans = Plans(gap: false);
        var close = Closer(plans, w.Wall, false);
        var exec = Plan(w, (-60, 30), (-78, 30), close);
        var before = Plan(w, (-60, 30), (-78, 30), null);
        Program.Check(close != null && exec == null && before != null && WallsOf(before).Count == 2,
            $"GMR-noway: the only way breaks the ring — none with the base walls closed ({(exec == null ? "none" : exec.Count.ToString())}; before: walls {string.Join(" ", WallsOf(before))})");
    }

    // ---- trapped: in the sealed room nothing is closed — it digs out; the visible target past the ring is not left out
    static void Trapped()
    {
        var w = Scene(gap: false); var plans = Plans(gap: false);
        var close = Closer(plans, w.Wall, true);
        var exec = Plan(w, (-78, 30), (-60, 30), close);
        int picks = Picks(Vis(-72, 30, 6, 2, 1, Cell(plans, -72, 30, w.Wall)), F(10f, -78f, 30f, trapped: true), 703);
        Program.Check(close == null && exec != null && WallsOf(exec).Contains((-73, 30)) && picks > 0,
            $"GMR-trapped: trapped nothing is closed ({(close == null ? "null" : "a closer")}), the walk digs out through {string.Join(" ", WallsOf(exec ?? new List<(int x, int y, bool wall)>()))}; the target past the ring picked {picks}/20");
    }

    // ---- rock: a rock off the base, a rock joined to the outer ring but 3 from the room — no base walls, still picked
    static void Rock()
    {
        var w = Scene(); var plans = Plans();
        foreach (var c in new[] { (-65, 35), (-64, 35), (-65, 36), (-64, 36) }) w.W(c.Item1, c.Item2);
        w.W(-71, 31); w.W(-70, 31);
        int lone = Cell(plans, -65, 35, w.Wall), joined = Cell(plans, -71, 31, w.Wall), joined2 = Cell(plans, -70, 31, w.Wall);
        int picks = Picks(Vis(-65, 35, 5, 1, 0, lone), F(10f, -62f, 35f), 704);
        var close = Closer(plans, w.Wall, false);
        bool closedRock = close != null && (close((-65, 35)) || close((-71, 31)));
        Program.Check(lone == 0 && joined == 0 && joined2 == 0 && picks > 0 && !closedRock,
            $"GMR-rock: a rock off the base ({lone}) and one joined to the outer ring 3 from the room ({joined}, {joined2}) are no base walls, not closed ({closedRock}); the lone rock picked {picks}/20");
        // a single ring (the outer ring open ground): a rock 2 from the room off the south gap, joined to no ring wall — not a base wall
        var s = Scene();
        for (int x = -88; x <= -72; x++) { s.Open.Add((x, 24)); s.Open.Add((x, 40)); }
        for (int y = 24; y <= 40; y++) { s.Open.Add((-88, y)); s.Open.Add((-72, y)); }
        s.W(-80, 24);
        int gapRock = Cell(plans, -80, 24, s.Wall), ring = Cell(plans, -81, 25, s.Wall);
        Program.Check(gapRock == 0 && ring == 1, $"GMR-rock (single ring): a rock 2 from the room before the gap, joined to no ring wall ({gapRock}); the ring beside the gap ({ring})");
    }


    // ======== 고침 5b (review-g1-5, HEAD 결정) ========
    // the units under test (5b): a row's base walls from its whole way (the fill: BaseWallsOf → PlanWalls with the wall read) and the
    // way out read with the band's reach
    static int RowWalls(IList<BasePlanMap> plans, (int x, int y) s, IList<(int x, int y, bool wall)> path, Func<(int x, int y), bool> isWall) => BasePlanMap.PlanWalls(plans, s.x, s.y, path, isWall).Count;
    static string StopText(string why) => BasePlanMap.BaseClosedStop + " — 기지 벽은 파지 않음: " + why;

    // the way-out read of the gather side (AIBrain.BaseWalls.cs GatherBaseTrapped): reached = a 4-way walk over open cells from the body
    static (string way, bool trapped, Func<(int x, int y), bool> close) Judge(World w, IList<BasePlanMap> plans, (int x, int y) me, bool held = false)
    {
        var seen = new HashSet<(int x, int y)> { me }; var q = new Queue<(int x, int y)>(); q.Enqueue(me);
        while (q.Count > 0) { var c = q.Dequeue(); foreach (var n in new[] { (c.x + 1, c.y), (c.x - 1, c.y), (c.x, c.y + 1), (c.x, c.y - 1) }) if (w.In(n) && !w.Wall(n) && seen.Add(n)) q.Enqueue(n); }
        string way = BasePlanMap.WayOut(plans, me.x, me.y, false, c => seen.Contains(c), c => w.In(c) && !w.Wall(c), null);
        bool inBase = way != "";
        bool trapped = inBase && BasePlanMap.Trapped(way, held);
        return (way, trapped, BasePlanMap.WalkCloser(plans, w.Wall, trapped));
    }
    // review-g1-5 중1's scene: a room 0..4 × 0..4 in a single ring (−1..5), rock all round; the ring cell (−1,0) and the corner (−1,−1) dug
    static World Corner(bool corridor)
    {
        var w = new World { X0 = -20, X1 = 20, Y0 = -20, Y1 = 20 };
        w.O(0, 4, 0, 4); w.Open.Add((-1, 0)); w.Open.Add((-1, -1));
        if (corridor) w.O(-14, -2, -1, -1);   // dug on west: (−2,−1) is 2 from the room, (−3,−1) on are out of the band's reach
        return w;
    }
    static List<BasePlanMap> CornerPlans() { var ins = new List<(int x, int y)>(); for (int x = 0; x <= 4; x++) for (int y = 0; y <= 4; y++) ins.Add((x, y)); return new List<BasePlanMap> { BasePlanMap.From(ins, null, null, null, "gemini") }; }

    // ---- 중1: the open corner — every cell reached lies in the band's reach: trapped, nothing closed, it digs out; with a way on foot
    // past the reach: not trapped, the walk goes out by it breaking no base wall. The real way-out read and the band together
    static void CornerTrap()
    {
        var plans = CornerPlans();
        var w = Corner(false);
        var inRoom = Judge(w, plans, (2, 2)); var inCorner = Judge(w, plans, (-1, -1));
        var dig = Plan(w, (2, 2), (-12, -1), inRoom.close);
        var w2 = Corner(true);
        var walk = Judge(w2, plans, (2, 2));
        var way = Plan(w2, (2, 2), (-12, -1), walk.close);
        bool Base((int x, int y) c) => BasePlanMap.InAnyBaseWall(plans, c.x, c.y, w2.Wall);
        Program.Check(inRoom.way == "none" && inRoom.trapped && inRoom.close == null && dig != null && inCorner.way == "none" && inCorner.trapped,
            $"GMR-corner (중1): the ring cell and its corner dug, every cell reached 2 from the room — trapped ({inRoom.way}, {inRoom.trapped}; standing in the corner {inCorner.way}, {inCorner.trapped}), nothing closed, the walk digs out ({(dig == null ? "no way" : string.Join(" ", WallsOf(dig)))})");
        Program.Check(walk.way == "walkout" && !walk.trapped && walk.close != null && way != null && WallsOf(way).Count == 0 && !way.Any(t => t.wall && Base((t.x, t.y))),
            $"GMR-corner (중1, a way on foot past the reach): not trapped ({walk.way}), base walls closed, the walk goes out on foot ({(way == null ? "no way" : "walls " + WallsOf(way).Count)})");
    }

    // ---- 중3: a row whose way breaks band walls on its way (the target itself not a base wall) is left out — visible and remembered
    static void MidWay()
    {
        var w = Scene(); var plans = Plans();
        var path = new List<(int x, int y, bool wall)>();
        for (int x = -72; x >= -80; x--) path.Add((x, 40, w.Wall((x, 40))));
        for (int y = 41; y <= 44; y++) path.Add((-80, y, w.Wall((-80, y))));
        var cross = BasePlanMap.PlanWalls(plans, -71, 40, path);
        int bw = RowWalls(plans, (-71, 40), path, w.Wall), cell = Cell(plans, -80, 44, w.Wall), walls = path.Count(t => t.wall);
        int vis = Picks(Vis(-80, 44, path.Count, walls, bw, cell), F(10f, -71f, 40f), 705);
        var st = new GatherScriptState(706); int rem = 0;
        for (int k = 0; k < 20; k++) { var p = st.Decide(new List<GatherRow> { Rem(-80, 44, path.Count, walls, bw), Ctl("wait") }, F(10f + k, -71f, 40f), P); if (p.Index == 0) rem++; }
        Program.Check(cross.Count == 0 && cell == 0 && bw > 0 && vis == 0 && rem == 0,
            $"GMR-midway (중3): along the outer ring to rock past it — no crossing ({cross.Count}), the target no base wall ({cell}), but {bw} band walls on the way: visible picked {vis}/20, remembered {rem}/20");
    }

    // ---- 중2: a remembered target on the band from outside (#1's cell out of view) — left out by line bw
    static void RememberedRing()
    {
        var w = Scene(); var plans = Plans();
        var path = Plan(w, (-58, 25), (-72, 26), null);
        int bw = RowWalls(plans, (-58, 25), path, w.Wall);
        var st = new GatherScriptState(707); int rem = 0;
        for (int k = 0; k < 20; k++) { var p = st.Decide(new List<GatherRow> { Rem(-72, 26, path.Count - 1, 1, bw), Ctl("wait") }, F(10f + k, -58.35f, 25.04f), P); if (p.Index == 0) rem++; }
        var stT = new GatherScriptState(708); var pt = stT.Decide(new List<GatherRow> { Rem(-72, 26, path.Count - 1, 1, bw), Ctl("wait") }, F(10f, -73f, 30f, trapped: true), P);
        Program.Check(bw == 1 && rem == 0 && pt.Index == 0, $"GMR-remembered (중2): the outer ring cell remembered from outside counts as a base wall on its way ({bw}) — picked {rem}/20; trapped it is taken ({pt.Rule})");
    }

    // ---- 중2: a walk that failed for the base walls closed is not taken again at once (no SameTargetTries retry)
    static void FailOut()
    {
        var st = new GatherScriptState(709); var t = Vis(-100, 30, 20, 2, 0, 0); var other = Vis(-100, 14, 60, 1, 0, 0);
        var p0 = st.Decide(new List<GatherRow> { t, other, Ctl("wait") }, F(10f, -95f, 30f), P);
        st.NoteEndBase(p0.Index == 0 ? t.Key : other.Key, 1, StopText("길 없음"), 11f, P);
        int again = 0;
        for (int k = 0; k < 10; k++) { var p = st.Decide(new List<GatherRow> { t, other, Ctl("wait") }, F(12f + k, -95f, 30f), P); if (p.Index == 0) again++; }
        var s2 = new GatherScriptState(710); var q0 = s2.Decide(new List<GatherRow> { t, other, Ctl("wait") }, F(10f, -95f, 30f), P);
        s2.NoteEndBase(t.Key, 1, "막힘", 11f, P); var q1 = s2.Decide(new List<GatherRow> { t, other, Ctl("wait") }, F(12f, -95f, 30f), P);
        Program.Check(p0.Index == 0 && again == 0 && q0.Index == 0 && q1.Index == 0,
            $"GMR-failout (중2): a dig refused for the base walls closed is left out at once ({again}/10 taken again in the next 10 looks); another failure is tried again as before ({q1.Rule})");
    }

    // ---- off and scope: the walk closes only while the gather script decides with its base filter on, never for a user's command
    static void OffGate()
    {
        bool on = BasePlanMap.GatherWalkCloseOn(true, true, false);
        bool off = !BasePlanMap.GatherWalkCloseOn(false, true, false) && !BasePlanMap.GatherWalkCloseOn(true, false, false)
            && !BasePlanMap.GatherWalkCloseOn(true, true, true);
        string bw = Src("AIBrain.BaseWalls.cs"), cmd = Src("AIBody.Commands.cs"), tn = Src("AITunnel.cs"), gh = Src("Core/AIGatherHand.cs"), gb = Src("AIBrain.StepScript.cs");
        bool wired = bw.Contains("if (!move && !BasePlanMap.GatherWalkCloseOn(GatherScriptInCharge, true, sk != null && sk.UserCommand)) return null;")
            && bw.Contains("PlanWallsOf(server, player, plan, plans ?? AIEdge.BasePlans(), isWall)") && bw.Contains("return BasePlanMap.PlanWalls(plans, start.x, start.y, path, isWall);")   // 중3: the band on the whole way, every reader of the count
            && cmd.Contains("StartSkill(server, player, new TunnelSkill(t, isWall, false, \"좌표\") { UserCommand = true }, now);")
            && tn.Contains("string BaseClosedWhy(World server, Entity player, string why) => BasePlanMap.ClosedWalkWhy(why, _baseClosed, _baseHits, () => AITunnel.Plan(server, player, _target, out _, -1, _allowEdge, false, WalkOnly, AvoidExplosive, _otherClose) != null);")   // 고침 5c (새중2)
            && gh.Contains("reason.Contains(BasePlanMap.BaseClosedStop)") && gb.Contains("Ended = GatherScriptEndedBase,") && Src("AIBrain.GatherHand.cs").IndexOf("k = st.BaseEndKey(s.Key); }", StringComparison.Ordinal) is int ke && ke > 0 && Src("AIBrain.GatherHand.cs").IndexOf("        GatherScriptEnded(s, now);", StringComparison.Ordinal) > ke && Src("AIBrain.GatherHand.cs").Contains("if (st.BaseEndOut(k, s.Status == SkillStatus.Failed ? 1 : 0, s.Reason, now,")
            && bw.Contains("catch (Exception e) { AIPlayerSpikeMod.LogError(\"base walls: the walk's closed base walls failed (none closed)\", e); return null; }");
        Program.Check(on && off && wired, $"GMR-off: closes only with the gather script deciding, its filter on, not a user's /ai dig ({on}, {off}); wired — the command marks its walk, the stop sentence is one constant the script reads as a hard failure, a failed read closes nothing ({wired})");
    }
    static GatherRow Rem(int x, int y, int walk, int walls, int bw) => new GatherRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Progress = true, Remembered = true, HasPos = true,
        X = x, Y = y, Walk = walk, Walls = walls, Hits = walls * 2, Dist = walk, Seen = "1분_전", BaseWalls = bw, BaseAnyWalls = bw, BasePlanWalls = bw, BaseWallBy = bw > 0 ? $"plan{bw}.made0.mine0" : "" };

    // ======== 고침 5c (review-g1-5b, HEAD 결정) ========
    // the units under test (5c): the way out read with the walls round the cells reached (a wall that is no base wall: a way out by
    // digging, not trapped), and the stop sentence only when the base walls closed were what left no way
    static string WayOutWalls(IList<BasePlanMap> plans, (int x, int y) me, HashSet<(int x, int y)> seen, World w) => BasePlanMap.WayOut(plans, me.x, me.y, false, c => seen.Contains(c), c => w.In(c) && !w.Wall(c), null, w.Wall);
    static string WalkWhy(string why, bool baseClosed, int hits, Func<bool> wayWithoutBase) => BasePlanMap.ClosedWalkWhy(why, baseClosed, hits, wayWithoutBase);
    static (string way, bool trapped, Func<(int x, int y), bool> close) Judge2(World w, IList<BasePlanMap> plans, (int x, int y) me, bool held = false)
    {
        var seen = new HashSet<(int x, int y)> { me }; var q = new Queue<(int x, int y)>(); q.Enqueue(me);
        while (q.Count > 0) { var c = q.Dequeue(); foreach (var n in new[] { (c.x + 1, c.y), (c.x - 1, c.y), (c.x, c.y + 1), (c.x, c.y - 1) }) if (w.In(n) && !w.Wall(n) && seen.Add(n)) q.Enqueue(n); }
        string way = WayOutWalls(plans, me, seen, w);
        bool trapped = way != "" && BasePlanMap.Trapped(way, held);
        return (way, trapped, BasePlanMap.WalkCloser(plans, w.Wall, trapped));
    }
    static List<(int x, int y)> SmallRoom() { var ins = new List<(int x, int y)>(); for (int x = 0; x <= 4; x++) for (int y = 0; y <= 4; y++) ins.Add((x, y)); return ins; }

    // ---- 새중1: a pocket 2 from the room (past the plan's gap, or outside the ring) touching a rock 3 from the room — not trapped: the
    // band stays closed and the walk digs out by that rock; the open corner (every wall round it a base wall) still trapped
    static void Pocket()
    {
        // (a) the plan's gap (−1,2) open, one cell (−2,2) past it, rock beyond; a target east (12,2)
        var plansGap = new List<BasePlanMap> { BasePlanMap.From(SmallRoom(), new[] { (-1, 2) }, null, null, "gemini") };
        var a = new World { X0 = -20, X1 = 20, Y0 = -20, Y1 = 20 }; a.O(0, 4, 0, 4); a.Open.Add((-1, 2)); a.Open.Add((-2, 2));
        var ja = Judge2(a, plansGap, (2, 2));
        var wayA = Plan(a, (2, 2), (12, 2), ja.close);
        bool BaseA((int x, int y) c) => BasePlanMap.InAnyBaseWall(plansGap, c.x, c.y, a.Wall);
        // (b) the ring whole, the body in a pocket (−2,2) dug outside it, rock round
        var plans = new List<BasePlanMap> { BasePlanMap.From(SmallRoom(), null, null, null, "gemini") };
        var b = new World { X0 = -20, X1 = 20, Y0 = -20, Y1 = 20 }; b.O(0, 4, 0, 4); b.Open.Add((-2, 2));
        var jb = Judge2(b, plans, (-2, 2));
        // (c) the open corner (review-g1-5 중1): trapped
        var c = Corner(false); var jc = Judge2(c, CornerPlans(), (2, 2));
        Program.Check(ja.way == "wallout" && !ja.trapped && ja.close != null && wayA != null && !wayA.Any(t => t.wall && BaseA((t.x, t.y))) && WallsOf(wayA).Contains((-3, 2)),
            $"GMR-pocket (새중1, past the gap): a cell past the gap with a rock 3 from the room — not trapped ({ja.way}, {ja.trapped}), base walls closed, the walk digs out by the rock ({(wayA == null ? "no way" : string.Join(" ", WallsOf(wayA).Take(4)))}…)");
        Program.Check(jb.way == "wallout" && !jb.trapped && jb.close != null && jc.way == "none" && jc.trapped,
            $"GMR-pocket (새중1, outside the ring): a pocket 2 from the room — not trapped ({jb.way}, {jb.trapped}); the open corner with only base walls round — trapped ({jc.way}, {jc.trapped})");
    }

    // ---- 새중2: the stop sentence only when the base walls closed left no way (planned again without them there is one) — a walk with
    // no way for another reason (an object on the only way, a target out of the map) keeps its own reason and is tried again as before
    static void WalkWhyTests()
    {
        var w = Scene(gap: false); var plans = Plans(gap: false); var close = Closer(plans, w.Wall, false);
        int hits = 0; Func<(int x, int y), bool> counted = c => { bool r = close(c); if (r) hits++; return r; };
        var withBase = Plan(w, (-60, 30), (-78, 30), counted);   // the room sealed: no way but the ring
        string whyBase = WalkWhy("길 없음", true, hits, () => Plan(w, (-60, 30), (-78, 30), null) != null);
        // another reason: an object walls in the target (a closed cell for both), the base walls closed too
        var o = Scene(); var plansO = Plans(); var closeO = Closer(plansO, o.Wall, false);
        Func<(int x, int y), bool> obj = c => c == (-65, 35);
        int hitsO = 0; Func<(int x, int y), bool> both = c => { bool r = closeO(c); if (r) hitsO++; return r || obj(c); };
        o.W(-65, 35);
        var objWay = Plan(o, (-60, 30), (-65, 35), both);
        string whyObj = WalkWhy("물체가 길을 막음", true, hitsO, () => Plan(o, (-60, 30), (-65, 35), obj) != null);
        string whyOff = WalkWhy("모르는 땅", false, 0, () => true);
        var st = new GatherScriptState(711); var t = Vis(-78, 30, 20, 2, 0, 0); var other = Vis(-100, 14, 60, 1, 0, 0);
        st.Decide(new List<GatherRow> { t, other, Ctl("wait") }, F(10f, -60f, 30f), P);
        st.NoteEndBase(t.Key, 1, whyObj, 11f, P);
        var again = st.Decide(new List<GatherRow> { t, other, Ctl("wait") }, F(12f, -60f, 30f), P);
        var s2 = new GatherScriptState(712);
        s2.Decide(new List<GatherRow> { t, other, Ctl("wait") }, F(10f, -60f, 30f), P);
        s2.NoteEndBase(t.Key, 1, whyBase, 11f, P);
        var outB = s2.Decide(new List<GatherRow> { t, other, Ctl("wait") }, F(12f, -60f, 30f), P);
        Program.Check(withBase == null && whyBase.StartsWith(BasePlanMap.BaseClosedStop, StringComparison.Ordinal) && objWay == null && whyObj == "물체가 길을 막음" && whyOff == "모르는 땅"
            && again.Index == 0 && outB.Index != 0,
            $"GMR-walkwhy (새중2): the base walls closed left no way — '{Cut(whyBase)}' (left out: {outB.Rule}); an object on the only way — '{whyObj}' (tried again: {again.Rule}); nothing closed — '{whyOff}'");
    }
    static string Cut(string s) => s == null ? "" : s.Length <= 50 ? s : s.Substring(0, 50) + "…";

    // ---- 하1: the craft side's K3 read of a remembered way counts the band using the observed walls
    static void K3Remembered()
    {
        string ways = Src("AIBrain.GatherWays.cs"), bw = Src("AIBrain.BaseWalls.cs");
        bool wired = ways.Contains("BaseWallsOf(server, player, plan, BaseWallBases(), null, BaseWallReader(server))")
            && bw.Contains("PlanWallsOf(server, player, plan, plans ?? AIEdge.BasePlans(), isWall)");
        // This path follows the band without crossing a room perimeter.
        var w = Scene(); var plans = Plans();
        var path = new List<(int x, int y, bool wall)>(); for (int x = -72; x >= -80; x--) path.Add((x, 40, w.Wall((x, 40))));
        int band = BasePlanMap.PlanWalls(plans, -71, 40, path, w.Wall).Count;
        Program.Check(wired && band == path.Count, $"GMR-k3 (하1): every one of the {path.Count} cells on K3's remembered way belongs to the wall band (wired {wired}, walls {band})");
    }

    // ---- 하3: a door is no tile wall — not in the band, never closed; a rock beyond a door joined to nothing else is no base wall
    static void Door()
    {
        var plans = new List<BasePlanMap> { BasePlanMap.From(SmallRoom(), null, null, null, "gemini") };
        var w = new World { X0 = -20, X1 = 20, Y0 = -20, Y1 = 20 }; w.O(0, 4, 0, 4); w.O(-12, -3, -10, 10); w.O(-2, -2, 0, 1); w.O(-2, -2, 3, 4);
        w.Open.Add((-1, 2));   // the door's cell: an object on an open tile (AITileReader.HasWall reads the wall layer only)
        bool beyond = BasePlanMap.InAnyBaseWall(plans, -2, 2, w.Wall);   // a rock past the door, joined to the ring only through the door
        var close = Closer(plans, w.Wall, false);
        var way = Plan(w, (2, 2), (-10, 2), close);
        Program.Check(!beyond && way != null && way.Any(t => t == (-1, 2, false)),
            $"GMR-door (하3): the door cell is no wall — the rock past it is no base wall ({beyond}); with the base walls closed the walk goes through the door ({(way == null ? "no way" : "walls " + WallsOf(way).Count)})");
    }

    // ======== 고침 5d (review-g1-5c 상1, HEAD 결정: 갇힘 = 띠 벽을 하나도 깨지 않고는 기지 범위 밖으로 나갈 수 없음) ========
    // every scene through the real way-out read (BasePlanMap.WayOut with the wall read) and the real closer

    // ---- 상1: the sealed room with the pillar (−80,32) of the live scene — trapped, digs out, and stays trapped at every look on the way
    // out until it walks out (the double ring: inner broken, still trapped; both broken: walked out)
    static void PillarRoom()
    {
        var w = Scene(gap: false); var plans = Plans(gap: false);
        var j = Judge2(w, plans, (-78, 30));
        var path = Plan(w, (-78, 30), (-60, 30), j.close);
        bool held = j.trapped; string seq = j.way; bool kept = true;
        if (path != null)
            foreach (var t in path)
            {
                if (t.wall) w.Open.Add((t.x, t.y));
                var jj = Judge2(w, plans, (t.x, t.y), held);
                seq += " " + jj.way;
                if (jj.way == "walkout" || jj.way == "") break;
                if (!jj.trapped) { kept = false; break; }
                held = jj.trapped;
            }
        Program.Check(j.way == "none" && j.trapped && j.close == null && path != null && kept && seq.EndsWith("walkout", StringComparison.Ordinal),
            $"GMR-pillar (상1): the sealed room with its pillar — trapped ({j.way}), nothing closed, it digs out ({(path == null ? "no way" : string.Join(" ", WallsOf(path)))}); the reads on the way: {seq}");
    }

    // ---- 상1: a rock island 2 from the ring inside the sealed room (not in the plan's inside, joined to no ring wall) — trapped
    static void IslandRoom()
    {
        var island = new[] { (-77, 35), (-76, 35), (-77, 36), (-76, 36) };
        var ins = Room().Where(c => !island.Contains(c)).ToList();
        var plans = new List<BasePlanMap> { BasePlanMap.From(ins, null, null, null, "gemini") };
        var w = Scene(gap: false); foreach (var c in island) w.W(c.Item1, c.Item2);
        bool notBand = !BasePlanMap.InAnyBaseWall(plans, -77, 35, w.Wall);
        var j = Judge2(w, plans, (-80, 30));
        Program.Check(notBand && j.way == "none" && j.trapped, $"GMR-island (상1): a rock island in the sealed room, no base wall ({notBand}) — digging it leads nowhere out: trapped ({j.way}, {j.trapped})");
    }

    // ---- the ring dug at one cell into an open field (39 walls round that are no base walls) — walked out
    static void OpenField()
    {
        var plans = new List<BasePlanMap> { BasePlanMap.From(SmallRoom(), null, null, null, "gemini") };
        var w = new World { X0 = -20, X1 = 20, Y0 = -20, Y1 = 20 }; w.O(-20, 20, -20, 20);
        for (int x = -1; x <= 5; x++) { w.W(x, -1); w.W(x, 5); } for (int y = -1; y <= 5; y++) { w.W(-1, y); w.W(5, y); }
        w.Open.Add((-1, 2));
        var j = Judge2(w, plans, (2, 2));
        Program.Check(j.way == "walkout" && !j.trapped && j.close != null, $"GMR-field: a ring cell dug into an open field — walked out ({j.way}), base walls closed");
    }

    // ---- two bases side by side: the only wall past the pocket is the other base's band — closed too: trapped (no other way out)
    static void TwoBases()
    {
        var a = SmallRoom(); var b = new List<(int x, int y)>(); for (int x = -9; x <= -5; x++) for (int y = 0; y <= 4; y++) b.Add((x, y));
        var plans = new List<BasePlanMap> { BasePlanMap.From(a, null, null, null, "gemini"), BasePlanMap.From(b, null, null, null, "claude") };
        var w = new World { X0 = -25, X1 = 20, Y0 = -20, Y1 = 20 }; w.O(0, 4, 0, 4); w.O(-9, -5, 0, 4); w.Open.Add((-2, 2));
        bool otherBand = BasePlanMap.InAnyBaseWall(plans, -3, 2, w.Wall);
        var j = Judge2(w, plans, (-2, 2));
        Program.Check(otherBand && j.way == "none" && j.trapped, $"GMR-twobases: the wall past the pocket is the other base's band ({otherBand}) — trapped ({j.way}, {j.trapped})");
    }

    // ---- wiring (B): the dig skill asks the gather side once at its start and joins it to the move rules' walls; the gather side
    // closes only while its base filter is on (the fill's scope), not trapped (held dig-out too)
    static string Src(string f) => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static void Wiring()
    {
        string tn = Src("AITunnel.cs"), bw = Src("AIBrain.BaseWalls.cs");
        int start = tn.IndexOf("public override bool Start(World server, Entity player, float now)", StringComparison.Ordinal);
        int cw = tn.IndexOf("if (CloseWall == null && CloseWallFor != null) CloseWall = CloseWallFor(server, player, this);", start, StringComparison.Ordinal);
        int bc = tn.IndexOf("var baseClose = _baseClosed ? null : BaseCloseFor?.Invoke(server, player, this);", start, StringComparison.Ordinal);
        int join = tn.IndexOf("if (baseClose != null) { var other = CloseWall; _otherClose = other; Func<int2, ObjectID, bool> counted = (p, o) => { bool c = baseClose(p, o); if (c) _baseHits++; return c; }; CloseWall = other == null ? counted : (p, o) => counted(p, o) || other(p, o); _baseClosed = true; }", start, StringComparison.Ordinal);
        int plan = tn.IndexOf("var plan = AITunnel.Plan(server, player, _target, out string why, -1, _allowEdge, false, WalkOnly, AvoidExplosive, CloseWall);", start, StringComparison.Ordinal);
        bool skill = start > 0 && cw > start && bc > cw && join > bc && plan > join
            // 기지벽 파고메우기 커밋 2: every replan goes through PlanWay (the same closed plan first, then the dig-fill verdict); a failure adds
            // the verdict's reason when it did not dig (FillWhyText: "" otherwise)
            && tn.Contains("if (!TryPlan(server, player, out plan, out string why)) return true;\n                if (plan == null) { Finish(SkillStatus.Failed, Summary(server, player, BaseClosedWhy(server, player, why) + FillWhyText)); return false; }");   // 모드성능 S5: via TryPlan → PlanWay
        bool gate = bw.Contains("private static bool GatherBaseCloseHook() { TunnelSkill.BaseCloseFor = GatherBaseCloseWall; return true; }")
            && bw.Contains("if (!move && !BasePlanMap.GatherWalkCloseOn(GatherScriptInCharge, true, sk != null && sk.UserCommand)) return null;")
            && bw.Contains("if (AITestSwitches.GatherHand || Goal.fromAbove) close = GatherBaseCloser(server, player, sk, move);")
            && bw.Contains("bool move = BasePlanMap.MoveWalkCloseOn(WalkBandOn, sk != null && sk.UserCommand);") && bw.Contains("if (!move && !BasePlanMap.GatherWalkCloseOn(") && bw.Contains("else if (move) close = GatherBaseCloser(server, player, sk, true);");   // 이동기지벽: the move rules' walks too
        bool trapped = bw.Contains("GatherBaseTrapped(server, player, plans, f);") && bw.Contains("bool held = _gsRuns.TryGetValue(AIAgent.Cur.Id ?? \"\", out var r) && r.St != null && r.St.DigOutHeld;")
            && bw.Contains("bool trapped = moveTrapped || escalated || f.InBase && BasePlanMap.Trapped(f.BaseWayOut ?? \"\", held);") && bw.Contains("bool moveTrapped = move && sk != null && _mcTrapped.Open(MbWho, sk.Key, UnityEngine.Time.realtimeSinceStartup);")
            && bw.Contains("else close = BasePlanMap.WalkCloser(plans, isWall, trapped);") && bw.Contains("GatherBaseTrapped(server, player, plans, f, isWall);");   // 이동기지벽 검수 1 중1: a gather walk as before (trapped: nothing closed); a trapped move walk: TrappedWalkCloser
        Program.Check(skill && gate && trapped,
            $"GMR-wiring (B): the dig skill asks BaseCloseFor once at Start after the move rules' CloseWallFor and plans every way with both ({skill}); the gather side only while the script decides with its base filter on ({gate}); trapped or a held dig-out: nothing closed ({trapped})");
    }
    // ---- cells: the band (Core/AIBaseWalls.cs BaseWallCell): outer ring and corners in, pillar / inside / far out; no isWall = PerimeterCell
    static void Cells()
    {
        var w = Scene(); var plans = Plans(); Func<(int x, int y), bool> isWall = w.Wall;
        int inner = Cell(plans, -73, 31, isWall), outer = Cell(plans, -72, 31, isWall), corner = Cell(plans, -73, 25, isWall), outerCorner = Cell(plans, -88, 40, isWall);
        int pillar = Cell(plans, -80, 32, isWall), inside = Cell(plans, -78, 31, isWall), far = Cell(plans, -60, 31, isWall), gapCell = Cell(plans, -80, 25, isWall);
        int oldOuter = BasePlanMap.PerimeterCount(new[] { (-72, 31) }, plans), oldInner = BasePlanMap.PerimeterCount(new[] { (-73, 31) }, plans);
        Program.Check(inner == 1 && outer == 1 && corner == 1 && outerCorner == 1 && pillar == 0 && inside == 0 && far == 0 && gapCell == 1 && oldOuter == 0 && oldInner == 1,
            $"GMR-cells: inner {inner}, outer {outer}, corner {corner}, outer corner {outerCorner} are base walls; pillar {pillar}, inside {inside}, far {far} not; the plan's gap {gapCell}; without isWall as before (outer {oldOuter}, inner {oldInner})");
        // cache: one band per map and isWall delegate — the same delegate after a dig reads the band it made; a new delegate reads again
        var m = BasePlanMap.From(Room(), null, null, null, "c"); var ws = new HashSet<(int x, int y)>(); for (int x = -88; x <= -72; x++) for (int y = 24; y <= 40; y++) ws.Add((x, y));
        foreach (var c in Room()) ws.Remove(c);
        Func<(int x, int y), bool> a = c => ws.Contains(c);
        bool before = m.BaseWallCell(-72, 31, a); ws.Remove((-72, 31));
        bool same = m.BaseWallCell(-72, 31, a); Func<(int x, int y), bool> b = c => ws.Contains(c); bool fresh = m.BaseWallCell(-72, 31, b);
        Program.Check(before && same && !fresh, $"GMR-cells (cache): band made once per isWall delegate — before {before}, same delegate after the dig {same}, a new delegate {fresh}");
    }
}
