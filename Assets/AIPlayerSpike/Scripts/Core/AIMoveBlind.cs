using System;
using System.Collections.Generic;

// 못 본 곳 파기 (사용자 결정 2026-11-15 "파고 들어가게 고치자", MoveRunParams.DigBlindMaxWalls): the order the build tries the
// remembered exploration ends in (AIBrain.DigOutSteps, its few route plans per build). A dest step: the end nearest its
// destination first (straight line); an exploration: the end that shows the most ground not seen yet first (AIMemory.Novelty:
// 4x4 cells not seen that come into view there — the side away from the seen ground); ties: the cheaper way (walk + hits).
// The watch's own way out (not these) keeps its order (the cheapest first). Unity-free (core-tests MVG 못 본 곳 파기).
public static class MoveBlindRules
{
    public static List<int> Order(IList<(int x, int y, int novelty, int cost)> ends, bool hasDest, float dx, float dy)
    {
        var idx = new List<int>(); for (int i = 0; i < ends.Count; i++) idx.Add(i);
        float D(int i) => (float)Math.Sqrt((ends[i].x - dx) * (ends[i].x - dx) + (ends[i].y - dy) * (ends[i].y - dy));
        idx.Sort((a, b) =>
        {
            int c = hasDest ? D(a).CompareTo(D(b)) : ends[b].novelty.CompareTo(ends[a].novelty);
            if (c == 0) c = ends[a].cost.CompareTo(ends[b].cost);
            return c != 0 ? c : a.CompareTo(b);
        });
        return idx;
    }
    // 검수 1 K1 (HEAD 결정): before any route plan (DigOutPlanTries a build) the ends no way within the limits can reach are left
    // out — the way steps four neighbours (AITunnel), so its tiles are at least the Manhattan distance body → end, and a way
    // offered has at most DigBlindMaxWalkTiles + DigBlindMaxWalls tiles; the ends within ClusterTiles of one avoided (refused by
    // the limits or failed lately: the build's memory, AIBrain.DigOutSteps) are left out too, so the plans do not go to one heap
    // of neighbouring ends. Then Order. The build also skips, within a build, the ends near one it just tried (NearAny).
    public const int ClusterTiles = 6;
    public const float RefusedSeconds = 60f, FailedSeconds = 90f;   // the build's memory of a refused / failed end (> the rules' 45 s leave-out, 검수 1 좋음 1)
    public static bool Reachable(int mx, int my, int ex, int ey, MoveRunParams P) => Math.Abs(ex - mx) + Math.Abs(ey - my) <= P.DigBlindMaxWalkTiles + P.DigBlindMaxWalls;
    public static bool NearAny(int x, int y, IList<(int x, int y)> pts)
    {
        if (pts != null) foreach (var q in pts) if (Math.Max(Math.Abs(q.x - x), Math.Abs(q.y - y)) <= ClusterTiles) return true;
        return false;
    }
    // 재검수 K2 (HEAD 결정): an avoided point carries how far it covers — an end refused by the walls / walked tiles limits covers
    // itself only (0: a neighbour nearer the body has fewer walls and steps as often as not), one with no way, through the base's
    // own edge, through a wall someone else made, or failed lately covers its neighbours within ClusterTiles (they are likely the same)
    public static int RefuseRadius(bool heap) => heap ? ClusterTiles : 0;
    public static bool Covered(int x, int y, IList<(int x, int y, int r)> pts)
    {
        if (pts != null) foreach (var q in pts) if (Math.Max(Math.Abs(q.x - x), Math.Abs(q.y - y)) <= q.r) return true;
        return false;
    }
    public static List<int> Pick(IList<(int x, int y, int novelty, int cost)> ends, int mx, int my, bool hasDest, float dx, float dy, MoveRunParams P, IList<(int x, int y)> avoid)
        => Pick(ends, mx, my, hasDest, dx, dy, P, avoid == null ? null : new List<(int x, int y)>(avoid).ConvertAll(a => (a.x, a.y, ClusterTiles)));
    // 호스트문채집 검수 1 M2 (HEAD 결정 (가): a dest step digs behind the body only within the fence): the fence of a dest step — the
    // farthest a chosen target may lie from the destination, the rules' own (MoveRunState.Fenced: past the nearest + DriftTiles
    // and past the body now is not picked); -1: no fence (DriftTiles off, no nearest yet). The build leaves the ends past it out of
    // both orders (Pick and NearOrder), so no route plan goes to an end the rules would not pick
    public static float FenceLine(float nearLine, float lineNow, MoveRunParams P) => P.DriftTiles <= 0f || nearLine < 0f ? -1f : Math.Max(nearLine + P.DriftTiles, lineNow);
    public static bool InFence(int x, int y, bool hasDest, float dx, float dy, float fence)
        => !hasDest || fence < 0f || Math.Sqrt((x - dx) * (x - dx) + (y - dy) * (y - dy)) <= fence;
    // (호스트문채집 검수 2 L2: only the ends in reach — one past the reach bound would not be planned without the fence either)
    public static int FencedOut(IList<(int x, int y, int novelty, int cost)> ends, int mx, int my, MoveRunParams P, bool hasDest, float dx, float dy, float fence)
    {
        int n = 0;
        for (int i = 0; i < ends.Count; i++) if (Reachable(mx, my, ends[i].x, ends[i].y, P) && !InFence(ends[i].x, ends[i].y, hasDest, dx, dy, fence)) n++;
        return n;
    }
    // 호스트문채집 검수 1 M2: the build's memory of refused ends (RefusedSeconds) lets go only after a whole round — a build whose
    // queue ran out (every end in reach and in the fence planned or skipped while the others were remembered). Before, one let go on
    // its own clock: with many ends toward the destination and slow builds the first refused came back to the front of the main
    // order before the last was tried, and an end behind them (the main order's last) was never planned. roundDone: the last
    // build's queue ran out. Returns how many were let go
    public static int ForgetRefused(List<(int x, int y, float until, int r)> mem, float now, bool roundDone)
        => mem == null || !roundDone ? 0 : mem.RemoveAll(a => a.until <= now);
    // 호스트문채집 검수 2 N1: a round closes at a build whose queue ran out or that offered a choice (only a build that offers nothing
    // holds the refusals: the scene of M2 — a build offering two the rules do not pick held them for ever). openSince: when the round
    // that offers nothing began (-1: none open)
    public static void RoundAfter(bool ranOut, int added, float now, ref bool closed, ref float openSince)
    {
        closed = ranOut || added > 0;
        if (closed) openSince = -1f; else if (openSince < 0f) openSince = now;
    }
    // 호스트문채집 검수 2 N1: the build's memory belongs to one goal and one world — true (and the stamps set) when either changed
    // since the last build: its refusals and round are then dropped (a W1 end hid W2's; an exploration's refusals hid a goto's)
    public static bool NewScope(int goalRev, string world, ref int atRev, ref string atWorld)
    {
        world = world ?? "";
        if (atRev == goalRev && string.Equals(atWorld, world, StringComparison.Ordinal)) return false;
        atRev = goalRev; atWorld = world;
        return true;
    }
    // 호스트문채집 검수 2 N2 (HEAD 결정): while a round runs with ends in the fence not seen yet, 'nothing to pick' is not said — the next
    // build is waited for, at most RoundWaitSeconds a round; past it it is said, with 'past the wait limit'. A closed round with no
    // choice in the fence: said at once (as before). openFor: MoveRunFacts.BlindRoundFor
    public const float RoundWaitSeconds = 150f;
    public static bool RoundWait(float openFor) => openFor >= 0f && openFor <= RoundWaitSeconds;
    public static bool RoundOver(float openFor) => openFor > RoundWaitSeconds;
    public static List<int> Pick(IList<(int x, int y, int novelty, int cost)> ends, int mx, int my, bool hasDest, float dx, float dy, MoveRunParams P, IList<(int x, int y, int r)> avoid, float fence = -1f)
    {
        var keep = new List<(int x, int y, int novelty, int cost)>(); var map = new List<int>();
        for (int i = 0; i < ends.Count; i++)
        {
            if (!Reachable(mx, my, ends[i].x, ends[i].y, P) || Covered(ends[i].x, ends[i].y, avoid) || !InFence(ends[i].x, ends[i].y, hasDest, dx, dy, fence)) continue;
            keep.Add(ends[i]); map.Add(i);
        }
        var res = new List<int>(); foreach (int j in Order(keep, hasDest, dx, dy)) res.Add(map[j]);
        return res;
    }
    // 재검수 K3 (HEAD 결정 "가림 규칙을 또 손보지 말고 근본으로") · 재검수 K4 (HEAD 결정): a build's route plans alternate between Pick's
    // order (toward the destination / the most not-seen ground) and the ends nearest the body (Manhattan, then the cheaper way; the
    // same reach and avoid filter) — main, near, main, near; an end in both is taken once, the next one stands in. The choices are
    // offered in plan order, so the first one offered is the main order's when it fits (the rules take the first). A near end that
    // fits is still planned at every build, whatever the size of a far band refused by the limits (K3). A dest step's near ends are
    // only those whose straight line to the destination is at most the body's own + NearDestSlackTiles (no digging away behind)
    public const float NearDestSlackTiles = 4f;
    public static List<int> NearOrder(IList<(int x, int y, int novelty, int cost)> ends, int mx, int my, MoveRunParams P, IList<(int x, int y, int r)> avoid, bool hasDest = false, float dx = 0f, float dy = 0f, float fence = -1f)
    {
        var idx = new List<int>();
        float bodyLine = (float)Math.Sqrt((mx - dx) * (mx - dx) + (my - dy) * (my - dy));
        bool Toward(int i) => !hasDest || Math.Sqrt((ends[i].x - dx) * (ends[i].x - dx) + (ends[i].y - dy) * (ends[i].y - dy)) <= bodyLine + NearDestSlackTiles;
        for (int i = 0; i < ends.Count; i++) if (Reachable(mx, my, ends[i].x, ends[i].y, P) && !Covered(ends[i].x, ends[i].y, avoid) && Toward(i) && InFence(ends[i].x, ends[i].y, hasDest, dx, dy, fence)) idx.Add(i);
        int M(int i) => Math.Abs(ends[i].x - mx) + Math.Abs(ends[i].y - my);
        idx.Sort((a, b) => { int c = M(a).CompareTo(M(b)); if (c == 0) c = ends[a].cost.CompareTo(ends[b].cost); return c != 0 ? c : a.CompareTo(b); });
        return idx;
    }
    public static Queue BuildQueue(IList<(int x, int y, int novelty, int cost)> ends, int mx, int my, MoveRunParams p,
        IList<(int x, int y, int r)> avoid, bool hasDest, float dx, float dy, float fence)
    {
        var near = NearOrder(ends, mx, my, p, avoid, hasDest, dx, dy, fence);
        var main = Pick(ends, mx, my, hasDest, dx, dy, p, avoid, fence);
        return new Queue(near, main) { Fenced = FencedOut(ends, mx, my, p, hasDest, dx, dy, fence) };
    }

    // the build's plan order: Next gives the next end not given yet from the queue whose turn it is (main first, then near, …; that
    // queue empty: the other), -1 none left. Planned: a route plan was spent on the last one — the turn passes to the other queue
    // (an end skipped without a plan keeps the turn)
    public sealed class Queue
    {
        readonly List<int> _near, _main; readonly HashSet<int> _given = new HashSet<int>(); int _ni, _mi; bool _lastNear, _nearTurn;
        public int NearPlans { get; private set; }
        public int Fenced { get; set; }   // 호스트문채집 검수 1 M2: the ends past the dest step's fence, left out of both orders (for the build's note)
        public Queue(List<int> near, List<int> main) { _near = near ?? new List<int>(); _main = main ?? new List<int>(); }
        public int Next()
        {
            int i = _nearTurn ? Take(_near, ref _ni) : Take(_main, ref _mi);
            if (i >= 0) { _lastNear = _nearTurn; return i; }
            i = _nearTurn ? Take(_main, ref _mi) : Take(_near, ref _ni);
            _lastNear = !_nearTurn; return i;
        }
        public void Planned() { if (_lastNear) NearPlans++; _nearTurn = !_lastNear; }
        int Take(List<int> q, ref int at) { while (at < q.Count) { int i = q[at++]; if (_given.Add(i)) return i; } return -1; }
    }
    // a planned way is offered: within the walls and the walked tiles (path tiles that are not walls)
    public static string WayNo(int walls, int pathTiles, MoveRunParams P)
    {
        if (walls > P.DigBlindMaxWalls) return $"부술 벽 {walls}개(한도 {P.DigBlindMaxWalls})";
        int walk = pathTiles - walls;
        if (walk > P.DigBlindMaxWalkTiles) return $"걷는 길 {walk}칸(한도 {P.DigBlindMaxWalkTiles})";
        return null;
    }
}
