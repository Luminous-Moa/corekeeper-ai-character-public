// AIBaseWalls — 기지 반경 안 놓인 벽 수 (basewall-20261114; K3 실기 결함 k3n-noore t=1165: 원정 길이 기지 근처 시험방 고리 벽을
// 뚫고 나감). 제작 쪽(dev-53)과 합의한 방향: 기지 경계 등록이 아니라 위치 기준 — 어느 월드 기지(본 기지, 정하지 않았으면 코어
// (0,0), 전초기지)든 그 StandRadius(AIBase.StandRadius = AIShareRules.BaseChestRadius) 안에 있는 길의 벽 가운데 '놓인 벽'의 수.
// 기지범위-판정-통일 (2026-11-26, 사용자 결정): '기지 안'은 공용 판정(AIShareBases.InBaseAt) — 본 기지에 Claude 기지범위가 있으면 그 범위
// (안쪽·가장자리·해자), 없거나 전초기지면 StandRadius.
// 사실 칸과 기록만입니다: 손 규칙(Q1)·원정 판단은 이 값을 읽지 않습니다. 제작 쪽 K3Rule.Final이 GatherWayFact.BaseWalls > 0을
// 거르는 것은 제작 쪽 몫입니다.
//   GatherWayFact.BaseWalls / BaseAnyWalls / BasePlanWalls   제작 쪽 K3 읽기(AIBrain.BeginRememberedWay / StepRememberedWay)의 결과
//   GatherRow.BaseWalls / BaseAnyWalls / BasePlanWalls       채집 스크립트의 파기 줄(손 규칙 배선이 채움, -1: 읽지 않음)
//   SCRIPT-HAND q=Q1… facts{… bwall=N bwallAny=M bwallPlan=K …}
// 게임의 칸 자료에는 '놓았음' 표시가 없습니다(진흙·돌 블록은 놓아도 자연 벽과 같은 Dirt:wall / Stone:wall 칸). 그래서 셉니다:
//   (1) 기지 반경 안의 벽 가운데 벽 아이템을 누군가 만들 수 있는 벽(AIDetonate.BuiltWall과 같은 규칙: 나무 벽·벽돌 벽·칠한 벽 등)
//   (2) 기지 반경 안의 벽 가운데 이 캐릭터가 놓았다고 기억하는 벽(AIEdge 기억)
//   (3) 개정 1 (사용자 결정 2026-11-14, '둘레 계획을 기지 지도로'): 어느 멤버든 AI 기지 둘레 계획(AIEdge: inside·gaps·door·놓은
//       벽)의 경계를 뚫는 벽 — 재료 무관(진흙·돌·자연 벽 포함), 반경과 무관. 경계 = 계획의 gap 칸·문 자리·놓은 벽, 안쪽 칸,
//       안쪽 칸의 4방 이웃 — 개정 2: 길이 안쪽과 바깥 사이를 넘을 때만(BasePlanMap.CrossingWalls). 판별은 부르는 쪽(AIBrain.BaseWalls.cs, AIEdge.BasePlan.cs)이 줍니다.
// Placed(BaseWalls) = (1)·(2)·(3) 가운데 하나라도 맞는 벽, Plan(BasePlanWalls) = (3)에 맞는 벽(어느 근거인지 기록용),
// Any(BaseAnyWalls) = 기지 반경 안이거나 (3)인 벽 전부(자연 벽 포함, 기록용).
using System;
using System.Collections.Generic;

public struct BaseWallCount
{
    public int Placed;   // 놓인 벽: (1)·(2) 반경 안 + (3) 둘레 계획 경계
    public int Any;      // 기지 반경 안이거나 둘레 계획 경계인 벽 전부(자연 벽 포함, 기록용)
    public int Plan;     // (3) 둘레 계획 경계를 뚫는 벽(근거 구분용)
    public int Made, Mine;   // 검수 반영: Placed의 나머지 근거 — (1) 만들 수 있는 벽 / (2) 이 캐릭터가 놓았다고 기억하는 벽 (Placed = Plan + Made + Mine)
    public BaseWallCount(int placed, int any, int plan = 0, int made = 0, int mine = 0) { Placed = placed; Any = any; Plan = plan; Made = made; Mine = mine; }
    // the record's breakdown: "plan1.made0.mine0"
    public string By => $"plan{Plan}.made{Made}.mine{Mine}";
    public override string ToString() => $"placed {Placed} any {Any} ({By})";
}

// 개정 1: 한 멤버의 AI 기지 둘레 계획(AIEdge State 또는 저장된 memory.json의 edgeIn·edgePlan·edgeDoorAt·edgeWalls)을 칸 집합으로
public sealed class BasePlanMap
{
    public readonly HashSet<(int x, int y)> Inside = new HashSet<(int x, int y)>();
    public readonly HashSet<(int x, int y)> Edge = new HashSet<(int x, int y)>();   // gap 칸, 문 자리, 계획으로 놓은 벽
    public string Who = "";
    public static BasePlanMap From(IEnumerable<(int x, int y)> inside, IEnumerable<(int x, int y)> gaps, IEnumerable<(int x, int y)> walls, (int x, int y)? door, string who = "")
    {
        var m = new BasePlanMap { Who = who ?? "" };
        if (inside != null) foreach (var t in inside) m.Inside.Add(t);
        if (gaps != null) foreach (var t in gaps) m.Edge.Add(t);
        if (walls != null) foreach (var t in walls) m.Edge.Add(t);
        if (door.HasValue) m.Edge.Add(door.Value);
        return m;
    }
    public bool Empty => Inside.Count == 0 && Edge.Count == 0;
    // inside, or next to an inside tile
    public bool Near(int x, int y)
        => Inside.Contains((x, y)) || Inside.Contains((x + 1, y)) || Inside.Contains((x - 1, y)) || Inside.Contains((x, y + 1)) || Inside.Contains((x, y - 1));

    // 개정 2 (review-2 N1): the walls of a way that break this plan's edge. Not every wall next to an inside tile — a pillar in the
    // room or an ore in the room's wall face is no breach. The way is cut into runs of walls between open tiles; a run crosses
    // the edge when the side before it (the start tile, or the open tile before) and the side after it differ in being inside:
    // after it the next open tile (inside or not), or — a run that ends the way (the target in rock) — the target being near the
    // inside or not (k3n-noore: out of the room through the double ring and 15 rock walls to the ore: a crossing; a pillar or a
    // wall-face ore mined from inside: none). Of a crossing run the walls near the inside count (the ring next to the room: 1 for
    // the double ring — the outer ring is not on this plan's edge). The plan's own edge tiles (gaps, the door spot, its placed
    // walls) count wherever the way breaks them.
    // path: the way's tiles after the start in order, wall: an obstacle to break there (a wall, root or object)
    // 개정 3 (review-3 G1): the side of an open tile — inside, or next to the inside and not one of the plan's edge tiles (a station /
    // chest / object spot cleared after the plan was made is not in Inside, the plan's walkable-and-empty tiles, yet it is the room)
    public bool InSide(int x, int y) => Inside.Contains((x, y)) || Near(x, y) && !Edge.Contains((x, y));
    public void CrossingWalls(int sx, int sy, IList<(int x, int y, bool wall)> path, ISet<(int x, int y)> into)
    {
        if (path == null || into == null) return;
        bool side = InSide(sx, sy);
        int runFrom = -1;
        for (int i = 0; i < path.Count; i++)
        {
            var t = path[i];
            if (t.wall && Edge.Contains((t.x, t.y))) into.Add((t.x, t.y));
            if (t.wall) { if (runFrom < 0) runFrom = i; continue; }
            bool after = InSide(t.x, t.y);
            if (runFrom >= 0 && after != side) AddNear(path, runFrom, i, into, side ? runFrom : i - 1);
            side = after; runFrom = -1;
        }
        if (runFrom >= 0)
        {
            var end = path[path.Count - 1];
            if (Near(end.x, end.y) != side) AddNear(path, runFrom, path.Count, into, side ? runFrom : path.Count - 1);
        }
    }
    // 개정 3 (review-3 G1): plus the wall of the run that touches the inside-side open tile (leaving: the first, entering: the last)
    void AddNear(IList<(int x, int y, bool wall)> path, int from, int to, ISet<(int x, int y)> into, int touching)
    {
        for (int j = from; j < to; j++) if (Near(path[j].x, path[j].y)) into.Add((path[j].x, path[j].y));
        if (touching >= from && touching < to) into.Add((path[touching].x, path[touching].y));
    }
    // every plan's crossing walls of one way (null: no plans). 고침 5b (review-g1-5 중3, HEAD 결정: '이 칸을 깨는 후보' = the whole way):
    // with isWall, also every wall of the way on any plan's base wall band (BaseWallCell) — the target's own cell too
    public static HashSet<(int x, int y)> PlanWalls(IList<BasePlanMap> plans, int sx, int sy, IList<(int x, int y, bool wall)> path, Func<(int x, int y), bool> isWall = null)
    {
        if (plans == null || plans.Count == 0) return null;
        var s = new HashSet<(int x, int y)>();
        foreach (var p in plans) if (p != null && !p.Empty) p.CrossingWalls(sx, sy, path, s);
        if (isWall != null && path != null) foreach (var t in path) if (t.wall && InAnyBaseWall(plans, t.x, t.y, isWall)) s.Add((t.x, t.y));
        return s;
    }
    // G-1 고침 3 (2026-11-16, 사용자 결정 '기지는 다 공용 — 내 벽·네 벽 없음', '기지에서 나갈 길이 벽뿐이면 파고 나감'; 기지범위 S6):
    // a cell of this plan's perimeter — its edge tiles (gaps, the door spot, placed walls), or a cell next to the inside, not
    // inside, that the outside reaches without passing the inside (the ring around the room; both rings of a double ring's inner
    // one is). A pillar in the room (walled round by inside tiles) is next to the inside but no perimeter cell (HEAD 결정).
    // The outside: the cells not inside within the inside's box grown by 2, 4-way from its rim (made once per map; a map is not
    // changed after From)
    HashSet<(int x, int y)> _rim;
    public bool PerimeterCell(int x, int y)
    {
        if (Edge.Contains((x, y))) return true;
        if (Inside.Contains((x, y)) || !Near(x, y)) return false;
        if (_rim == null) _rim = OutsideReach();
        return _rim.Contains((x, y));
    }
    HashSet<(int x, int y)> OutsideReach()
    {
        var o = new HashSet<(int x, int y)>();
        if (Inside.Count == 0) return o;
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
        foreach (var t in Inside) { if (t.x < x0) x0 = t.x; if (t.y < y0) y0 = t.y; if (t.x > x1) x1 = t.x; if (t.y > y1) y1 = t.y; }
        x0 -= 2; y0 -= 2; x1 += 2; y1 += 2;
        var q = new Queue<(int x, int y)>();
        for (int x = x0; x <= x1; x++) { foreach (int y in new[] { y0, y1 }) if (!Inside.Contains((x, y)) && o.Add((x, y))) q.Enqueue((x, y)); }
        for (int y = y0; y <= y1; y++) { foreach (int x in new[] { x0, x1 }) if (!Inside.Contains((x, y)) && o.Add((x, y))) q.Enqueue((x, y)); }
        while (q.Count > 0)
        {
            var c = q.Dequeue();
            foreach (var n in new[] { (c.x + 1, c.y), (c.x - 1, c.y), (c.x, c.y + 1), (c.x, c.y - 1) })
                if (n.Item1 >= x0 && n.Item1 <= x1 && n.Item2 >= y0 && n.Item2 <= y1 && !Inside.Contains(n) && o.Add(n)) q.Enqueue(n);
        }
        return o;
    }
    // 고침 5 (2026-11-16, HEAD 결정 11-16, 사용자 결정 '기지는 공용, 기지 범위 벽은 누구 것이든 파지 않음, 갇히면 파고 나감';
    // investigate-gm-drop.md: Claude east of the ring broke one outer ring cell (−72,26) from outside — the perimeter was the ring
    // next to the room only, impl-g1.md 270 '바깥 고리 아님'). A base wall cell: a perimeter cell (PerimeterCell), or a wall joined
    // 4-way through walls to a perimeter wall cell (or a placed wall of the plan), every cell of the join within BaseWallReach of the
    // inside (8-way: a double ring's outer ring and its corners), not inside. Whatever its material (dirt, stone, a made wall). A
    // rock that touches no ring wall is not, nor the rock past 2; a pillar in the room is not (no perimeter wall joins it).
    // isWall: whether a cell is a wall now (Unity-free: the gather side reads AITileReader.HasWall, the move side may read its map).
    // Cost: the band is made once per map and isWall delegate (a flood over the cells within 2 of the inside, isWall asked there),
    // then a call is a set look-up. Cache: the last isWall delegate given, by reference — another delegate makes the band again
    // (the last one only: two callers taking turns each pay a flood). The tiles are read only then: a caller that wants walls dug or
    // placed since then passes a new delegate. 고침 5b (review-g1-5 하3): the cache is the map's, and the maps are shared
    // (AIEdge.BasePlans keeps each member's map while its plan is unchanged) — a gather fill (a new delegate each look) between two
    // plans of a walk makes the walk's next plan flood again with its own delegate, then read the tiles of that moment; with no
    // other caller between, the walk keeps the band of its start. A wall placed on the band while walking may be missed until then.
    // 이동 쪽 안내: asking cell by cell (a map verdict, a search), make ONE isWall delegate for the whole judgment and pass that same
    // object every call — a new lambda per call floods the band at every call (the cache is one reference). The trapped exception
    // is the caller's.
    public const int BaseWallReach = 2;
    // 고침 5b (review-g1-5 중2): the stop sentence a dig walk fails with when only base walls were left (AITunnel TunnelSkill); the gather
    // script leaves such a target out at once (GatherScriptState.HardFail), not after SameTargetTries
    public const string BaseClosedStop = "기지 벽(방 둘레에서 이어진 2칸 띠)을 닫고 세운 길 없음";
    HashSet<(int x, int y)> _near2;
    HashSet<(int x, int y)> _band; Func<(int x, int y), bool> _bandFor;
    // within BaseWallReach of an inside tile (8-way) and not inside (made once per map: Inside does not change after From)
    public bool WithinReach(int x, int y)
    {
        if (_near2 == null)
        {
            var s = new HashSet<(int x, int y)>();
            foreach (var t in Inside)
                for (int dx = -BaseWallReach; dx <= BaseWallReach; dx++)
                    for (int dy = -BaseWallReach; dy <= BaseWallReach; dy++)
                        s.Add((t.x + dx, t.y + dy));
            _near2 = s;
        }
        return _near2.Contains((x, y)) && !Inside.Contains((x, y));
    }
    public bool BaseWallCell(int x, int y, Func<(int x, int y), bool> isWall)
    {
        if (PerimeterCell(x, y)) return true;
        if (isWall == null || Inside.Count == 0 || !WithinReach(x, y) && !Edge.Contains((x, y))) return false;
        if (_band == null || !ReferenceEquals(_bandFor, isWall)) { _band = WallBand(isWall); _bandFor = isWall; }
        return _band.Contains((x, y));
    }
    HashSet<(int x, int y)> WallBand(Func<(int x, int y), bool> isWall)
    {
        var b = new HashSet<(int x, int y)>(); var q = new Queue<(int x, int y)>();
        WithinReach(0, 0);
        foreach (var c in _near2)
            if (!Inside.Contains(c) && PerimeterCell(c.x, c.y) && isWall(c) && b.Add(c)) q.Enqueue(c);
        foreach (var e in Edge)
            if (!Inside.Contains(e) && isWall(e) && b.Add(e)) q.Enqueue(e);   // a placed wall of the plan: perimeter wherever it is
        while (q.Count > 0)
        {
            var c = q.Dequeue();
            foreach (var n in new[] { (c.x + 1, c.y), (c.x - 1, c.y), (c.x, c.y + 1), (c.x, c.y - 1) })
                if (!b.Contains(n) && WithinReach(n.Item1, n.Item2) && isWall(n)) { b.Add(n); q.Enqueue(n); }
        }
        return b;
    }
    // 고침 5: a base wall cell of any member's plan — whose plan it is does not matter (a base is everyone's)
    public static bool InAnyBaseWall(IList<BasePlanMap> plans, int x, int y, Func<(int x, int y), bool> isWall)
    {
        if (plans == null) return false;
        foreach (var p in plans) if (p != null && !p.Empty && p.BaseWallCell(x, y, isWall)) return true;
        return false;
    }
    // 고침 5 B (investigate-gm-drop.md #2: the dig skill plans its own way at its start, the base filter read the row's): the walls a
    // gather dig's walk keeps closed in every plan of it (TunnelSkill.CloseWall: asked for walls only) — the base wall cells of every
    // plan. null (every wall as before): trapped in a base (it digs out), or no plan
    // 고침 5b (review-g1-5 하1 · 시험 빈틈 5): whether a walk started now closes the base walls — the gather script decides
    // and its base filter is on (the fill's scope: gatherhand on, or a K3 step), and the walk is
    // not a user's command (/ai dig: the user said so). A chest errand walk is closed (사용자 원칙: 기지 벽은 파지 않음)
    public static bool GatherWalkCloseOn(bool inCharge, bool handOrAbove, bool userCommand)
        => inCharge && handOrAbove && !userCommand;
    // 이동기지벽 (2026-11-17, 사용자 결정 '기지는 다 공통', '나갈 길이 벽뿐이면 파고 나감'): … or the move rules walk (AIBrain.MoveRulesWalk:
    // explore, goto, home, the grave, the gather walks they walk for) and the walk is not a user's command. The same closer and the
    // same trapped release as the gather walk (AIBrain.BaseWalls.cs GatherBaseCloseWall)
    public static bool MoveWalkCloseOn(bool rulesWalk, bool userCommand) => rulesWalk && !userCommand;
    // 이동기지벽 하5 (2026-11-17, HEAD 결정 — 사용자 "벽은 누구 것이든 안 팜"): every other walk too — a fight's dig, a walk with the move
    // script off, a craft / chest errand walk — whenever the gather script is not in charge (its walks keep their own gate, GatherWalkCloseOn,
    // unchanged) and no test holds the character. The same closer and trapped release as a move walk
    public static bool AnyWalkCloseOn(bool rulesWalk, bool gatherInCharge, bool testHeld) => rulesWalk || !gatherInCharge && !testHeld;
    // 이동기지벽 검수 1 중1 (review-1.md): a move walk that starts trapped digs out — but only out. Nothing is closed until the body
    // has stood once out of the reach of the bases it started in (bodyAt: the body's cell now, read once here for the start, then
    // at most once a frame by the caller); from then on every base wall band is closed again for the rest of that walk (no second
    // base dug into after getting out). 검수 2 (하): the bases of the start cell only — a base near by (its reach touching) does not
    // keep the walk open; no plan's reach at the start: all plans. onOut: told once, then. null: no plan (as WalkCloser)
    public static Func<(int x, int y), bool> TrappedWalkCloser(IList<BasePlanMap> plans, Func<(int x, int y), bool> isWall, Func<(int x, int y)?> bodyAt, Action onOut = null)
    {
        var close = WalkCloser(plans, isWall, false);
        if (close == null || bodyAt == null) return close == null ? null : (Func<(int x, int y), bool>)(c => false);
        var start = bodyAt(); var from = new List<BasePlanMap>();
        if (start.HasValue) foreach (var p in plans) if (p != null && !p.Empty && InAnyReach(new[] { p }, start.Value.x, start.Value.y)) from.Add(p);
        IList<BasePlanMap> by = from.Count > 0 ? (IList<BasePlanMap>)from : plans;
        bool gotOut = false;
        return c =>
        {
            if (!gotOut) { var b = bodyAt(); if (b.HasValue && !InAnyReach(by, b.Value.x, b.Value.y)) { gotOut = true; onOut?.Invoke(); } }
            return gotOut && close(c);
        };
    }
    public static Func<(int x, int y), bool> WalkCloser(IList<BasePlanMap> plans, Func<(int x, int y), bool> isWall, bool trapped)
    {
        if (trapped || plans == null || isWall == null) return null;
        var l = new List<BasePlanMap>(); foreach (var p in plans) if (p != null && !p.Empty) l.Add(p);
        if (l.Count == 0) return null;
        return c => InAnyBaseWall(l, c.x, c.y, isWall);
    }

    // 고침 3: the cells (a standing mine's tile, a gather group's members, a dig's target wall) on any member's perimeter — whose
    // plan it is does not matter (a base is everyone's). 고침 5: with isWall, on any member's base wall band (BaseWallCell); without,
    // the perimeter cell as before
    public static int PerimeterCount(IEnumerable<(int x, int y)> cells, IList<BasePlanMap> plans, Func<(int x, int y), bool> isWall = null)
    {
        if (cells == null || plans == null || plans.Count == 0) return 0;
        int n = 0;
        foreach (var c in cells)
            foreach (var p in plans)
                if (p != null && !p.Empty && (isWall == null ? p.PerimeterCell(c.x, c.y) : p.BaseWallCell(c.x, c.y, isWall))) { n++; break; }
        return n;
    }
    // 고침 3: the body in a base — inside any member's plan or next to its inside (BasePlanMap.Near; the same as the move side's
    // MoveStepRules.AtOthersPlan with no plan left out)
    public static bool InAnyBase(IList<BasePlanMap> plans, int x, int y)
    {
        if (plans == null) return false;
        foreach (var p in plans) if (p != null && !p.Empty && p.Near(x, y)) return true;
        return false;
    }
    // 고침 5b (review-g1-5 중1, HEAD 결정): in a base or within its wall band's reach (WithinReach: 2 of the inside, 8-way) — the base
    // the way-out read means, so it agrees with the walls a walk keeps closed (BaseWallCell lies within that reach)
    public static bool InAnyReach(IList<BasePlanMap> plans, int x, int y)
    {
        if (InAnyBase(plans, x, y)) return true;
        if (plans == null) return false;
        foreach (var p in plans) if (p != null && !p.Empty && p.WithinReach(x, y)) return true;
        return false;
    }
    // 고침 4 (review-g1-3 D1): a cell reached on foot that lies in no base — the walk goes out whatever the opening is (a ring cell
    // dug open that is no plan edge, a door that is not the plan's door spot, a plan gap). A broken inner ring cell is still in the
    // base (next to the inside): its far side a wall, no way out (D2). 고침 5b (중1): 'no base' is out of every plan's reach
    // (InAnyReach) — a cell 2 from the room (an open corner, a pocket by the ring) is no way out: every wall round it may be a base
    // wall the walk keeps closed. So the cells of each plan's box grown by BaseWallReach + 1 are asked
    public static bool WalkOut(IList<BasePlanMap> plans, Func<(int x, int y), bool> reached)
    {
        if (plans == null || reached == null) return false;
        int g = BaseWallReach + 1;
        foreach (var p in plans)
        {
            if (p == null || p.Empty || p.Inside.Count == 0) continue;
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
            foreach (var t in p.Inside) { if (t.x < x0) x0 = t.x; if (t.y < y0) y0 = t.y; if (t.x > x1) x1 = t.x; if (t.y > y1) y1 = t.y; }
            for (int x = x0 - g; x <= x1 + g; x++)
                for (int y = y0 - g; y <= y1 + g; y++)
                    if (!InAnyReach(plans, x, y) && reached((x, y))) return true;
        }
        return false;
    }
    // 고침 3 · 4: the way out of a base on foot, read from the move side's look — reached / open: its WalkSteps ≥ 0 / State 1,
    // walkNew: its new ground on foot, doors: the doors near the walk may pass (AIEdge.PassDoorTile). In order: "walkout" a cell out
    // of every base reached on foot (WalkOut), "door" a door on a perimeter whose far side is open and out of every base (the move
    // side's MoveStepRules.DoorOutOfOthersPlan with no plan left out: a door the map does not walk through), "walknew" new ground on
    // foot, else "none". Not in a base: "" (no way-out read). 고침 5b (중1): a body within a base's reach (InAnyReach) is in it
    // 고침 5c (review-g1-5b 새중1) · 5d (review-g1-5c 상1, HEAD 결정 — 사용자 결정 그대로의 정의: 갇힘 = 띠 벽을 하나도 깨지 않고는 기지
    // 범위 밖으로 나갈 수 없음): with isWall, after the walk / door / new ground reads, a search from the body's cell — an open cell is
    // walked, a wall that is no base wall is broken through, a base wall (BaseWallCell of any plan) is closed. A cell out of every
    // plan's reach (InAnyReach false) or out of the search box reached: "wallout" (not trapped: the walk digs out with the base walls
    // closed), else "none" (trapped). A pillar or a rock island in a sealed room is broken into and leads nowhere out; a pocket past a
    // gap reaches the rock 3 from the room; another base's band past it is closed too. Without isWall: as 5b ("none")
    public static string WayOut(IList<BasePlanMap> plans, int x, int y, bool walkNew, Func<(int x, int y), bool> reached, Func<(int x, int y), bool> open, IEnumerable<(int x, int y)> doors, Func<(int x, int y), bool> isWall = null)
    {
        if (!InAnyReach(plans, x, y)) return "";
        if (WalkOut(plans, reached)) return "walkout";
        if (MoveStepRules.DoorOutOfOthersPlan(plans, "", doors, reached, open)) return "door";
        if (walkNew) return "walknew";
        return isWall != null && WallOut(plans, x, y, isWall) ? "wallout" : "none";
    }
    // 고침 5d: the search box — each plan's inside box grown by WallOutGrow (a cell out of every such box counts as out). Cost bound:
    // the cells of the boxes, Σ (w + 8)(h + 8) over the plans (a 13×13 room: 441 cells; four 4-way steps a cell, each an isWall read
    // and a band look-up — the band made once per plan and isWall delegate)
    public const int WallOutGrow = BaseWallReach + 2;
    public static bool WallOut(IList<BasePlanMap> plans, int sx, int sy, Func<(int x, int y), bool> isWall)
    {
        if (plans == null || isWall == null) return false;
        var boxes = new List<(int x0, int y0, int x1, int y1)>();
        foreach (var p in plans)
        {
            if (p == null || p.Empty || p.Inside.Count == 0) continue;
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
            foreach (var t in p.Inside) { if (t.x < x0) x0 = t.x; if (t.y < y0) y0 = t.y; if (t.x > x1) x1 = t.x; if (t.y > y1) y1 = t.y; }
            boxes.Add((x0 - WallOutGrow, y0 - WallOutGrow, x1 + WallOutGrow, y1 + WallOutGrow));
        }
        bool InBox((int x, int y) c) { foreach (var b in boxes) if (c.x >= b.x0 && c.x <= b.x1 && c.y >= b.y0 && c.y <= b.y1) return true; return false; }
        var seen = new HashSet<(int x, int y)> { (sx, sy) }; var q = new Queue<(int x, int y)>(); q.Enqueue((sx, sy));
        while (q.Count > 0)
        {
            var c = q.Dequeue();
            if (!InBox(c) || !InAnyReach(plans, c.x, c.y)) return true;
            foreach (var n in new[] { (c.x + 1, c.y), (c.x - 1, c.y), (c.x, c.y + 1), (c.x, c.y - 1) })
            {
                if (seen.Contains(n)) continue;
                if (isWall(n) && InAnyBaseWall(plans, n.Item1, n.Item2, isWall)) continue;   // a base wall: closed
                seen.Add(n); q.Enqueue(n);
            }
        }
        return false;
    }
    // 고침 5c (review-g1-5b 새중2, HEAD 결정): a dig walk's reason when no way was found — the base wall stop sentence only when the base
    // walls it closed were what left no way: some closed wall was asked (hits > 0) and planned again without them there is a way
    // (wayWithoutBase, asked only then: one more plan on such a failure). Any other failure (an object, a target out of the map): its
    // own reason — the gather script tries it again as before (SameTargetTries)
    public static string ClosedWalkWhy(string why, bool baseClosed, int hits, Func<bool> wayWithoutBase)
        => baseClosed && hits > 0 && wayWithoutBase != null && wayWithoutBase() ? $"{BaseClosedStop} — 기지 벽은 파지 않음: {why}" : why;
    // 고침 3 · 4: trapped — in a base and no way out on foot ("none"). Once the member digs out trapped (held), it stays trapped while
    // it is in a base and no cell out of it is reached on foot nor a door out: new ground seen through the wall it broke is no way
    // out (review-g1-3 D2) — so it digs on until it stands out or walks out
    public static bool Trapped(string wayOut, bool held) => wayOut == "none" || held && (wayOut == "walknew");
    // a gather group's member cells from its resources ("Item@x,y"; a word of another form is skipped)
    public static List<(int x, int y)> GroupCells(string[] resources)
    {
        var l = new List<(int x, int y)>();
        if (resources == null) return l;
        foreach (var s in resources)
        {
            int at = s == null ? -1 : s.LastIndexOf('@'); if (at < 0) continue;
            var xy = s.Substring(at + 1).Split(',');
            if (xy.Length == 2 && int.TryParse(xy[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int x)
                && int.TryParse(xy[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int y)) l.Add((x, y));
        }
        return l;
    }
}

public static class AIBaseWalls
{
    public const string FactKey = "bwall", AnyKey = "bwallAny", PlanKey = "bwallPlan", ByKey = "bwallBy";   // SCRIPT-HAND facts의 이름

    // the reasons a wall within a base's radius is a placed wall (WhyPlaced)
    public const int NotPlaced = 0, ByMade = 1, ByMine = 2;
    // 검수 M1 (review.md): wall items some workbench makes whose tileset is also a natural wall — the snow block (Snow:wall, the
    // glacier's common wall; ChristmasWorkbench) and the two natural explosive walls (ExplosiveForest:wall, ExplosiveDesert:wall;
    // LaboratoryWorkbench). Not placed walls by (1). (AIDetonate.BuiltWall keeps them: there it is the careful side, left as is.)
    public static readonly HashSet<string> NaturalMadeWalls = new HashSet<string>(StringComparer.Ordinal) { "WallSnowBlock", "WallForestExplosiveBlock", "WallDesertExplosiveBlock" };
    // (2) remembered as placed by this character, else (1) its wall item is made by some recipe and not a natural wall's
    // (objName: the wall item's ObjectID name, asked only when craftable)
    public static int WhyPlaced(bool remembered, bool craftable, Func<string> objName)
    {
        if (remembered) return ByMine;
        if (!craftable) return NotPlaced;
        string n = objName?.Invoke() ?? "";
        return NaturalMadeWalls.Contains(n) ? NotPlaced : ByMade;
    }
    // the way's walls to break: a big root or a natural object on the way (TunnelPlan.breaks) is not a wall
    public static IEnumerable<T> WallsToBreak<T>(IEnumerable<T> walls, Func<T, bool> isBreak)
    {
        if (walls == null) yield break;
        foreach (var w in walls) if (isBreak == null || !isBreak(w)) yield return w;
    }
    // the way a dig row walks: the way round explosive walls when the dig is offered on it and that plan is there, else its own
    // (as the rows' Walk / Walls / Hits: AIBrain.GatherScript.cs, AIBrain.GatherHand.cs)
    public static T WayOf<T>(T planned, T round, bool avoidExplosive) where T : class => avoidExplosive && round != null ? round : planned;

    // walls: 길의 벽(부술 칸; 뿌리·물체는 WallsToBreak로 뺌). bases: 월드 기지들의 칸. r: 반경(그 값 이하면 안).
    // why: 기지 반경 안의 벽에만, 그리고 둘레 계획 경계가 아닌 벽에만 부릅니다(판별 자료를 처음 읽는 비용을 기지 근처 길에만 씀) —
    // NotPlaced / ByMade / ByMine. planWalls: 개정 1·2 — 멤버들의 둘레 계획 경계를 넘는 이 길의 벽(BasePlanMap.PlanWalls; null·빈: (3) 없음).
    public static BaseWallCount Count<T>(IEnumerable<T> walls, Func<T, (int x, int y)> at, Func<T, int> why, IList<(int x, int y)> bases, float r, ICollection<(int x, int y)> planWalls = null)
    {
        int any = 0, plan = 0, made = 0, mine = 0;
        bool hasBases = bases != null && bases.Count > 0, hasPlans = planWalls != null && planWalls.Count > 0;
        if (walls == null || !hasBases && !hasPlans) return new BaseWallCount(0, 0);
        foreach (var w in walls)
        {
            var t = at(w);
            bool onPlan = hasPlans && planWalls.Contains((t.x, t.y));
            bool inR = hasBases && InAny(t.x, t.y, bases, r);
            if (!onPlan && !inR) continue;
            any++;
            if (onPlan) { plan++; continue; }
            int y = why != null ? why(w) : NotPlaced;
            if (y == ByMade) made++; else if (y == ByMine) mine++;
        }
        return new BaseWallCount(plan + made + mine, any, plan, made, mine);
    }
    // a yes / no placed test (counted as made)
    public static BaseWallCount Count<T>(IEnumerable<T> walls, Func<T, (int x, int y)> at, Func<T, bool> placed, IList<(int x, int y)> bases, float r, ICollection<(int x, int y)> planWalls = null)
        => Count(walls, at, placed == null ? (Func<T, int>)null : w => placed(w) ? ByMade : NotPlaced, bases, r, planWalls);

    // 기지범위-판정-통일 (2026-11-26): 공용 기지 판정(AIShareBases.InBaseAt) — 본 기지는 Claude 기지범위(안쪽·가장자리·해자), 범위가 없거나
    // 전초기지면 반경 r(유클리드, 반경 포함). 전에는 여기서 반경만 따로 셌음(C8 뒤 AIWorldBaseSet.InAnyBase와 어긋남)
    public static bool InAny(int x, int y, IList<(int x, int y)> bases, float r)
    {
        for (int i = 0; i < bases.Count; i++)
            if (AIShareBases.InBaseAt(bases[i].x, bases[i].y, x, y, r)) return true;
        return false;
    }

    // 기록 값: -1(읽지 않음)은 "-"
    public static string Text(int n) => n >= 0 ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : "-";
}

// 개정 2 (review-2 N2): when a member's saved memory.json is read for its edge plan (AIEdge.BasePlan.cs SavedPlan). The file's
// time is looked at every CheckSeconds; the file is parsed when its time is not the one of the last GOOD read. A read that
// failed keeps the old time, so it is tried again at the next look (before: the time was taken before parsing — one failure
// left that member's plan out until the file changed, in practice for the rest of the world).
public sealed class SavedPlanClock
{
    public const float CheckSeconds = 30f;
    public long Stamp = long.MinValue;   // the file time of the last good read (MinValue: none)
    public float CheckAt = -1f;
    public bool Due(float now) => now >= CheckAt;
    public void Looked(float now) => CheckAt = now + CheckSeconds;
    public bool Changed(long stamp) => stamp != Stamp;
    public void ReadOk(long stamp) => Stamp = stamp;
    public void Reset() { Stamp = long.MinValue; CheckAt = -1f; }
}
